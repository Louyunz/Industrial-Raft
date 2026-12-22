import bpy
import bmesh
import math
import os
import time
from mathutils import Vector, Matrix, Euler

OUT_DIR = r"C:\Users\77578\.gemini\antigravity\scratch\Industrial Raft\assets\models\cable_connector"
VANILLA_REF_OBJ = os.path.join(os.environ.get("TEMP", r"C:\Temp"), "raft_vanilla_ref", "BatteryHolder_001.obj")
os.makedirs(OUT_DIR, exist_ok=True)

# =============================================================================
# Industrial Raft — Cable Connector (IR_CableConnector, 29004)
#   Mounted directly inside vanilla Raft Battery slots (ItemObjectEnabler)
#   Coordinate System (VisualRoot = Identity under vanilla Battery transform):
#     Blender (bx, by, bz) -> Unity (-bx, bz, -by)
#     Unity   (ux, uy, uz) -> Blender (-ux, -uz, uy)
#
#   Vanilla BatteryHolder.001 reference (in Unity Battery local space):
#     Cradle interior : ux in [-0.106, +0.106], uy in [-0.075, -0.020], uz in [-0.155, +0.155]
#     Front LED hood  : uz in [+0.160, +0.245]
#     Left wire rail  : ux = -0.0370, upright rear loop at uz = -0.160, uy = +0.014..+0.049
#     Right wire rail : ux = +0.0370, upright rear loop at uz = -0.160, uy = +0.014..+0.049
#
#   External PowerWireVisual terminal anchors (Unity Battery local space):
#     Red  (+) post   : (-0.048, +0.014, +0.025)
#     Blue (-) post   : (+0.048, +0.014, +0.025)
# =============================================================================
BAKE_RES = 1024


def u2b(ux, uy, uz):
    """Convert Unity Battery-local coordinates to Blender coordinates."""
    return Vector((-ux, -uz, uy))


def clear_scene():
    for obj in list(bpy.data.objects):
        bpy.data.objects.remove(obj, do_unlink=True)
    for mesh in list(bpy.data.meshes):
        bpy.data.meshes.remove(mesh, do_unlink=True)
    for mat in list(bpy.data.materials):
        bpy.data.materials.remove(mat, do_unlink=True)
    for img in list(bpy.data.images):
        bpy.data.images.remove(img, do_unlink=True)
    for light in list(bpy.data.lights):
        bpy.data.lights.remove(light, do_unlink=True)
    for cam in list(bpy.data.cameras):
        bpy.data.cameras.remove(cam, do_unlink=True)


def _s2l(c):
    c = max(0.0, min(1.0, float(c)))
    return c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4


def srgb_rgba(rgb, a=1.0):
    return (_s2l(rgb[0]), _s2l(rgb[1]), _s2l(rgb[2]), a)


def make_bake_mat(name, color, metallic=0.35, roughness=0.55):
    mat = bpy.data.materials.new(name=name)
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()

    out = nt.nodes.new("ShaderNodeOutputMaterial")
    out.location = (520, 0)
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    bsdf.location = (220, 120)
    bsdf.inputs["Base Color"].default_value = srgb_rgba(color)
    bsdf.inputs["Metallic"].default_value = metallic
    bsdf.inputs["Roughness"].default_value = roughness
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])

    # Cycles Contact AO output node for AO bake pass
    ao = nt.nodes.new("ShaderNodeAmbientOcclusion")
    ao.location = (-160, -180)
    ao.samples = 16
    ao.inputs["Distance"].default_value = 0.08
    ao.inputs["Color"].default_value = (1.0, 1.0, 1.0, 1.0)

    ramp = nt.nodes.new("ShaderNodeValToRGB")
    ramp.location = (40, -180)
    ramp.color_ramp.elements[0].position = 0.06
    ramp.color_ramp.elements[0].color = (0.34, 0.34, 0.34, 1.0)
    ramp.color_ramp.elements[1].position = 0.94
    ramp.color_ramp.elements[1].color = (1.0, 1.0, 1.0, 1.0)
    nt.links.new(ao.outputs["AO"], ramp.inputs["Fac"])

    ao_emit = nt.nodes.new("ShaderNodeEmission")
    ao_emit.location = (280, -180)
    ao_emit.name = "OUT_AO"
    ao_emit.inputs["Strength"].default_value = 1.0
    nt.links.new(ramp.outputs["Color"], ao_emit.inputs["Color"])

    return mat


def add_box(bm, center_b, size_b, bevel_w=0.0, bevel_segs=1, rot_euler=(0.0, 0.0, 0.0)):
    sx, sy, sz = size_b
    mat = Matrix.Translation(Vector(center_b)) @ Euler(rot_euler, 'XYZ').to_matrix().to_4x4() @ Matrix.Diagonal((sx, sy, sz, 1.0))
    ret = bmesh.ops.create_cube(bm, size=1.0, matrix=mat)
    verts = ret["verts"]
    if bevel_w > 0.0:
        edges = list({e for v in verts for e in v.link_edges})
        bmesh.ops.bevel(bm, geom=edges, offset=bevel_w, segments=bevel_segs, affect='EDGES', clamp_overlap=True)
    return verts


def add_cyl(bm, center_b, r1, r2, depth, segs=16, rot_euler=(0.0, 0.0, 0.0)):
    mat = Matrix.Translation(Vector(center_b)) @ Euler(rot_euler, 'XYZ').to_matrix().to_4x4()
    ret = bmesh.ops.create_cone(
        bm,
        cap_ends=True,
        cap_tris=False,
        segments=segs,
        radius1=r1,
        radius2=r2,
        depth=depth,
        matrix=mat,
    )
    return ret["verts"]


def add_tube_along_points(bm, pts_b, radius, radial_segs=12, cap_ends=True):
    """Sweep a smooth circular tube along a list of Blender Vector points."""
    if len(pts_b) < 2:
        return
    rings = []
    prev_tan = (pts_b[1] - pts_b[0]).normalized()
    up_ref = Vector((1.0, 0.0, 0.0)) if abs(prev_tan.dot(Vector((0.0, 0.0, 1.0)))) > 0.92 else Vector((0.0, 0.0, 1.0))
    normal = prev_tan.cross(up_ref).normalized()
    binormal = prev_tan.cross(normal).normalized()

    for i, p in enumerate(pts_b):
        if i == 0:
            tan = (pts_b[1] - pts_b[0]).normalized()
        elif i == len(pts_b) - 1:
            tan = (pts_b[-1] - pts_b[-2]).normalized()
        else:
            tan = (pts_b[i + 1] - pts_b[i - 1]).normalized()
        if tan.length < 1e-6:
            tan = prev_tan
        if i > 0:
            q = prev_tan.rotation_difference(tan)
            normal = (q @ normal).normalized()
            binormal = tan.cross(normal).normalized()
        prev_tan = tan

        ring = []
        for j in range(radial_segs):
            ang = 2.0 * math.pi * j / radial_segs
            offset = (math.cos(ang) * normal + math.sin(ang) * binormal) * radius
            ring.append(bm.verts.new(p + offset))
        rings.append(ring)

    for i in range(len(rings) - 1):
        r0 = rings[i]
        r1 = rings[i + 1]
        for j in range(radial_segs):
            jn = (j + 1) % radial_segs
            try:
                bm.faces.new((r0[j], r0[jn], r1[jn], r1[j]))
            except ValueError:
                pass

    if cap_ends:
        try:
            bm.faces.new(list(reversed(rings[0])))
        except ValueError:
            pass
        try:
            bm.faces.new(rings[-1])
        except ValueError:
            pass


def eval_cubic(p0, p1, p2, p3, steps):
    pts = []
    for i in range(steps + 1):
        t = i / steps
        u = 1.0 - t
        p = (u ** 3) * p0 + 3.0 * (u ** 2) * t * p1 + 3.0 * u * (t ** 2) * p2 + (t ** 3) * p3
        pts.append(p)
    return pts


def create_mesh_obj(name, bm, mat, smooth=True):
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.data.materials.append(mat)
    if smooth:
        for p in obj.data.polygons:
            p.use_smooth = True
    return obj


def bake_ao_map(bake_objs, source_mats):
    t0 = time.time()
    bpy.ops.object.select_all(action='DESELECT')
    for o in bake_objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = bake_objs[0]

    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(angle_limit=math.radians(66.0), island_margin=0.0, area_weight=0.0, correct_aspect=True, scale_to_bounds=False)
    bpy.ops.uv.average_islands_scale()
    bpy.ops.uv.pack_islands(shape_method='CONCAVE', scale=True, rotate=True, margin_method='FRACTION', margin=0.002)
    bpy.ops.object.mode_set(mode='OBJECT')

    ao_img = bpy.data.images.new("CableConnector_AO", width=BAKE_RES, height=BAKE_RES, alpha=False)
    ao_img.colorspace_settings.name = 'Non-Color'

    # Switch material outputs to OUT_AO and add target Image Texture node
    img_nodes = []
    for m in source_mats:
        nt = m.node_tree
        out = next((n for n in nt.nodes if n.type == 'OUTPUT_MATERIAL'), None)
        ao_emit = nt.nodes.get("OUT_AO")
        if out and ao_emit:
            nt.links.new(ao_emit.outputs["Emission"], out.inputs["Surface"])
        tex = nt.nodes.new("ShaderNodeTexImage")
        tex.image = ao_img
        nt.nodes.active = tex
        img_nodes.append((nt, tex))

    scene = bpy.context.scene
    scene.render.engine = 'CYCLES'
    scene.cycles.device = 'CPU'
    scene.cycles.samples = 24
    scene.cycles.use_denoising = False
    scene.render.bake.margin = 4
    scene.render.bake.use_clear = True

    bpy.ops.object.bake(type='EMIT')

    ao_path = os.path.join(OUT_DIR, "cable_connector_ao.png")
    ao_img.filepath_raw = ao_path
    ao_img.file_format = 'PNG'
    ao_img.save()

    # Restore Principled BSDF outputs & remove temporary bake image nodes
    for m in source_mats:
        nt = m.node_tree
        out = next((n for n in nt.nodes if n.type == 'OUTPUT_MATERIAL'), None)
        bsdf = next((n for n in nt.nodes if n.type == 'BSDF_PRINCIPLED'), None)
        if out and bsdf:
            nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
    for nt, tex in img_nodes:
        nt.nodes.remove(tex)

    print(f"[CableConnector] Baked Contact AO ({BAKE_RES}x{BAKE_RES}) in {time.time() - t0:.1f}s -> {ao_path}")


def load_vanilla_holder_preview_only():
    """Import vanilla BatteryHolder_001.obj in Unity Battery local space -> Blender space (preview only!)."""
    if not os.path.isfile(VANILLA_REF_OBJ):
        return None
    bm = bmesh.new()
    verts = []
    with open(VANILLA_REF_OBJ, 'r', encoding='utf-8') as f:
        for line in f:
            if line.startswith('v '):
                p = line.split()
                # Undo UnityPy X-flip -> apply Battery_Holder2 rot=(180 deg X) & pos=(0,0.0139,0) -> u2b
                ux = -float(p[1])
                uy = -float(p[2]) + 0.0139
                uz = -float(p[3])
                verts.append(bm.verts.new(u2b(ux, uy, uz)))
            elif line.startswith('f '):
                idxs = [int(tok.split('/')[0]) - 1 for tok in line.split()[1:]]
                try:
                    bm.faces.new([verts[i] for i in idxs])
                except ValueError:
                    pass
    mat_ref = bpy.data.materials.new("Ref_VanillaHolder")
    mat_ref.use_nodes = True
    bsdf = next((n for n in mat_ref.node_tree.nodes if n.type == 'BSDF_PRINCIPLED'), None)
    if bsdf:
        bsdf.inputs["Base Color"].default_value = srgb_rgba((0.28, 0.30, 0.33))
        bsdf.inputs["Metallic"].default_value = 0.55
        bsdf.inputs["Roughness"].default_value = 0.52
    return create_mesh_obj("TEMP_VanillaBatteryHolder", bm, mat_ref, smooth=False)


def render_preview(cam_loc, target_loc, out_path):
    scene = bpy.context.scene
    scene.render.engine = 'CYCLES'
    scene.cycles.device = 'CPU'
    scene.cycles.samples = 32
    scene.render.resolution_x = 960
    scene.render.resolution_y = 720
    scene.render.filepath = out_path
    scene.render.image_settings.file_format = 'PNG'
    scene.world.use_nodes = True
    bg = scene.world.node_tree.nodes.get("Background")
    if bg:
        bg.inputs["Color"].default_value = (0.14, 0.17, 0.21, 1.0)
        bg.inputs["Strength"].default_value = 0.7

    cam_data = bpy.data.cameras.new("PreviewCam")
    cam_data.lens = 42
    cam_obj = bpy.data.objects.new("PreviewCam", cam_data)
    bpy.context.collection.objects.link(cam_obj)
    cam_obj.location = Vector(cam_loc)
    direction = Vector(target_loc) - cam_obj.location
    cam_obj.rotation_euler = direction.to_track_quat('-Z', 'Y').to_euler()
    scene.camera = cam_obj
    bpy.ops.render.render(write_still=True)
    bpy.data.objects.remove(cam_obj, do_unlink=True)
    bpy.data.cameras.remove(cam_data, do_unlink=True)


def build_cable_connector():
    clear_scene()

    mat_wood = make_bake_mat("Mat_WoodBoard", (0.46, 0.31, 0.18), metallic=0.0, roughness=0.78)
    mat_iron = make_bake_mat("Mat_CastIron", (0.22, 0.24, 0.27), metallic=0.75, roughness=0.52)
    mat_ceramic = make_bake_mat("Mat_Ceramic", (0.86, 0.83, 0.76), metallic=0.04, roughness=0.30)
    mat_brass = make_bake_mat("Mat_Brass", (0.82, 0.64, 0.24), metallic=0.88, roughness=0.32)
    mat_copper = make_bake_mat("Mat_CopperWire", (0.84, 0.44, 0.20), metallic=0.90, roughness=0.30)
    mat_red = make_bake_mat("Mat_RedTerminal", (0.84, 0.16, 0.14), metallic=0.18, roughness=0.40)
    mat_blue = make_bake_mat("Mat_BlueTerminal", (0.14, 0.42, 0.86), metallic=0.18, roughness=0.40)

    source_mats = [mat_wood, mat_iron, mat_ceramic, mat_brass, mat_copper, mat_red, mat_blue]
    bake_objs = []

    # -------------------------------------------------------------------------
    # 1. Weathered Driftwood Mounting Board + Underside Cleats
    #    Unity: X in [-0.088, +0.088], Y in [-0.062, -0.034], Z in [-0.115, +0.125]
    # -------------------------------------------------------------------------
    bm_wood = bmesh.new()
    # Main beveled wooden board (width 0.176, length 0.240, thickness 0.028)
    add_box(bm_wood, u2b(0.0, -0.048, 0.005), (0.176, 0.240, 0.028), bevel_w=0.0035, bevel_segs=2)
    # Two underside cleats straddling the holder's bottom wires (wires sit at ux = +/-0.037)
    for sx in (-0.068, 0.068):
        add_box(bm_wood, u2b(sx, -0.068, 0.005), (0.024, 0.210, 0.012), bevel_w=0.002, bevel_segs=1)
    # Subtle transverse wooden batten strip on top rear to anchor wire staples
    add_box(bm_wood, u2b(0.0, -0.031, -0.078), (0.166, 0.032, 0.008), bevel_w=0.0018, bevel_segs=1)
    bake_objs.append(create_mesh_obj("Connector_WoodBoard", bm_wood, mat_wood, smooth=False))

    # -------------------------------------------------------------------------
    # 2. Ceramic Insulator Pads (nailed under Positive + and Negative - posts)
    #    Unity centers: ux = +/-0.048, uy = -0.034..-0.022, uz = +0.025
    # -------------------------------------------------------------------------
    bm_cer = bmesh.new()
    for sx in (-0.048, 0.048):
        # Main ceramic cylinder pad
        add_cyl(bm_cer, u2b(sx, -0.028, 0.025), 0.022, 0.020, 0.013, segs=16)
        # Rectangular mounting flange base with nail ears along Z
        add_box(bm_cer, u2b(sx, -0.031, 0.025), (0.036, 0.064, 0.007), bevel_w=0.0015, bevel_segs=1)
    bake_objs.append(create_mesh_obj("Connector_CeramicInsulators", bm_cer, mat_ceramic, smooth=True))

    # -------------------------------------------------------------------------
    # 3. Iron Nails, Corner Plates & Wire Staples ("上面钉住正负极")
    # -------------------------------------------------------------------------
    bm_iron = bmesh.new()
    # 4 corner nails on the wooden board
    for sx in (-0.074, 0.074):
        for sz in (-0.098, 0.108):
            add_cyl(bm_iron, u2b(sx, -0.0325, sz), 0.0055, 0.0055, 0.0035, segs=10)
            add_cyl(bm_iron, u2b(sx, -0.037, sz), 0.0022, 0.0022, 0.009, segs=8)
    # 4 terminal-fixing nails (2 per terminal ceramic flange, front & rear of each post)
    for sx in (-0.048, 0.048):
        for dz in (-0.024, 0.024):
            add_cyl(bm_iron, u2b(sx, -0.0255, 0.025 + dz), 0.0052, 0.0052, 0.0038, segs=10)
            add_cyl(bm_iron, u2b(sx, -0.030, 0.025 + dz), 0.0024, 0.0024, 0.010, segs=8)
    # 2 iron U-staples pinning the two copper leads onto the rear wooden batten
    for sx in (-0.043, 0.043):
        staple_pts = [
            u2b(sx - 0.011, -0.031, -0.078),
            u2b(sx - 0.011, -0.018, -0.078),
            u2b(sx - 0.006, -0.014, -0.078),
            u2b(sx + 0.006, -0.014, -0.078),
            u2b(sx + 0.011, -0.018, -0.078),
            u2b(sx + 0.011, -0.031, -0.078),
        ]
        add_tube_along_points(bm_iron, staple_pts, 0.0024, radial_segs=8, cap_ends=True)
    # 2 small front corner iron L-brackets for scrap-industrial silhouette
    for sx in (-0.084, 0.084):
        add_box(bm_iron, u2b(sx, -0.048, 0.121), (0.012, 0.012, 0.030), bevel_w=0.001, bevel_segs=1)
    bake_objs.append(create_mesh_obj("Connector_IronHardware", bm_iron, mat_iron, smooth=True))

    # -------------------------------------------------------------------------
    # 4. Positive (+) Red & Negative (-) Blue Collars + Polarity Markers
    # -------------------------------------------------------------------------
    bm_red = bmesh.new()
    # Red insulated collar around (+) post at ux = -0.048, uz = +0.025
    add_cyl(bm_red, u2b(-0.048, -0.016, 0.025), 0.0165, 0.0155, 0.012, segs=18)
    # Raised "+" polarity bar nailed on wooden board at uz = +0.082
    add_box(bm_red, u2b(-0.048, -0.032, 0.082), (0.024, 0.0065, 0.005), bevel_w=0.0008, bevel_segs=1)
    add_box(bm_red, u2b(-0.048, -0.032, 0.082), (0.0065, 0.024, 0.005), bevel_w=0.0008, bevel_segs=1)
    bake_objs.append(create_mesh_obj("Connector_RedTerminal", bm_red, mat_red, smooth=True))

    bm_blue = bmesh.new()
    # Blue insulated collar around (-) post at ux = +0.048, uz = +0.025
    add_cyl(bm_blue, u2b(0.048, -0.016, 0.025), 0.0165, 0.0155, 0.012, segs=18)
    # Raised "-" polarity bar nailed on wooden board at uz = +0.082
    add_box(bm_blue, u2b(0.048, -0.032, 0.082), (0.024, 0.0065, 0.005), bevel_w=0.0008, bevel_segs=1)
    bake_objs.append(create_mesh_obj("Connector_BlueTerminal", bm_blue, mat_blue, smooth=True))

    # -------------------------------------------------------------------------
    # 5. Brass Binding Posts, Hex Nuts & Knurled Thumbnuts (for external wire)
    #    External PowerWireVisual attaches at Unity (+/-0.048, +0.014, +0.025)
    # -------------------------------------------------------------------------
    bm_brass = bmesh.new()
    for sx in (-0.048, 0.048):
        # Threaded brass shaft
        add_cyl(bm_brass, u2b(sx, +0.003, 0.025), 0.0078, 0.0078, 0.046, segs=14)
        # Lower hex locknut (6-sided)
        add_cyl(bm_brass, u2b(sx, -0.006, 0.025), 0.0135, 0.0135, 0.007, segs=6)
        # Upper washer & knurled thumbnut cap (external cable clamps between hex nut & thumbnut!)
        add_cyl(bm_brass, u2b(sx, +0.018, 0.025), 0.0145, 0.0135, 0.010, segs=14)
        add_cyl(bm_brass, u2b(sx, +0.025, 0.025), 0.0095, 0.0070, 0.005, segs=12)
    bake_objs.append(create_mesh_obj("Connector_BrassTerminals", bm_brass, mat_brass, smooth=True))

    # -------------------------------------------------------------------------
    # 6. Copper Wires + Crimped Clamp Collars to Vanilla BatteryHolder Wires
    #    Vanilla BatteryHolder.001 upright rear charging rails:
    #      Left  wire: ux = -0.0370, uy = +0.014..+0.049, uz = -0.160 (diam ~0.019)
    #      Right wire: ux = +0.0370, uy = +0.014..+0.049, uz = -0.160 (diam ~0.019)
    # -------------------------------------------------------------------------
    bm_copper = bmesh.new()
    for side in (-1.0, 1.0):
        px = side * 0.048
        wx = side * 0.0370

        # Crimp ring lug around the brass terminal post base
        add_cyl(bm_copper, u2b(px, -0.019, 0.025), 0.0125, 0.0125, 0.0055, segs=16)

        # Segment A: terminal base -> rear iron staple on the wooden batten
        seg_a = eval_cubic(
            u2b(px, -0.019, 0.016),
            u2b(px, -0.019, -0.020),
            u2b(side * 0.044, -0.022, -0.052),
            u2b(side * 0.043, -0.022, -0.078),
            steps=10,
        )
        # Segment B: rear iron staple -> arch up & back to vanilla charging wire loop
        seg_b = eval_cubic(
            u2b(side * 0.043, -0.022, -0.078),
            u2b(side * 0.041, -0.016, -0.118),
            u2b(wx, +0.020, -0.132),
            u2b(wx, +0.032, -0.156),
            steps=14,
        )
        full_wire = seg_a + seg_b[1:]
        add_tube_along_points(bm_copper, full_wire, 0.0052, radial_segs=12, cap_ends=True)

        # Heavy crimped copper wrap/clamp collar gripping the vanilla upright wire at (wx, +0.033, -0.161)
        clamp_ring = []
        r_wrap = 0.0118
        for k in range(17):
            ang = 2.0 * math.pi * k / 16.0
            # Wrap around the near-vertical/slanted vanilla wire loop (around Y/Z axis)
            cx = wx + math.cos(ang) * r_wrap
            cy = 0.032 + math.sin(ang) * 0.004
            cz = -0.160 + math.sin(ang) * r_wrap
            clamp_ring.append(u2b(cx, cy, cz))
        add_tube_along_points(bm_copper, clamp_ring, 0.0040, radial_segs=10, cap_ends=False)

        # Secondary copper crimp sleeve just before the loop
        add_cyl(
            bm_copper,
            u2b(wx, +0.027, -0.146),
            0.0078,
            0.0078,
            0.014,
            segs=12,
            rot_euler=(math.radians(65.0), 0.0, 0.0),
        )
    bake_objs.append(create_mesh_obj("Connector_CopperWires", bm_copper, mat_copper, smooth=True))

    # -------------------------------------------------------------------------
    # 7. Cycles Contact AO Bake -> Save .blend -> Export .obj
    # -------------------------------------------------------------------------
    bake_ao_map(bake_objs, source_mats)

    blend_path = os.path.join(OUT_DIR, "cable_connector.blend")
    obj_path = os.path.join(OUT_DIR, "cable_connector.obj")
    bpy.ops.wm.save_as_mainfile(filepath=blend_path)

    bpy.ops.wm.obj_export(
        filepath=obj_path,
        export_selected_objects=False,
        export_materials=True,
        export_uv=True,
        export_normals=True,
        export_triangulated_mesh=True,
        forward_axis='NEGATIVE_Z',
        up_axis='Y',
    )

    mesh_objs = [o for o in bpy.context.scene.objects if o.type == 'MESH']
    total_tris = sum(sum(max(0, len(p.vertices) - 2) for p in o.data.polygons) for o in mesh_objs)
    usemtls = sorted({m.name for o in mesh_objs for m in o.data.materials if m})
    print(f"[CableConnector] Exported {obj_path} (parts={len(mesh_objs)}, total_tris={total_tris})")
    print(f"[CableConnector] usemtl slots ({len(usemtls)}): {', '.join(usemtls)}")

    # -------------------------------------------------------------------------
    # 8. Studio Previews: standalone + mounted inside vanilla BatteryHolder!
    # -------------------------------------------------------------------------
    for lname, lloc, lrot, energy, lcol in [
        ("KeySun", (1.8, -2.2, 2.5), (math.radians(48), 0.0, math.radians(38)), 3.5, (1.0, 0.96, 0.88)),
        ("FillSun", (-2.0, -1.2, 1.8), (math.radians(55), 0.0, math.radians(-50)), 1.5, (0.76, 0.88, 1.0)),
        ("RimSun", (0.0, 2.5, 2.0), (math.radians(130), 0.0, 0.0), 1.4, (0.95, 0.90, 0.85)),
    ]:
        ldata = bpy.data.lights.new(lname, type='SUN')
        ldata.energy = energy
        ldata.color = lcol
        lobj = bpy.data.objects.new(lname, ldata)
        bpy.context.collection.objects.link(lobj)
        lobj.location = Vector(lloc)
        lobj.rotation_euler = Euler(lrot, 'XYZ')

    render_preview((0.28, -0.34, 0.24), (0.0, 0.02, -0.02), os.path.join(OUT_DIR, "preview_hero.png"))

    # Load vanilla BatteryHolder_001.obj ONLY for visual alignment verification render
    ref_obj = load_vanilla_holder_preview_only()
    if ref_obj is not None:
        render_preview((0.32, -0.36, 0.26), (0.0, 0.01, -0.02), os.path.join(OUT_DIR, "preview_installed_front.png"))
        render_preview((-0.30, 0.38, 0.24), (0.0, 0.05, -0.01), os.path.join(OUT_DIR, "preview_installed_rear.png"))
        bpy.data.objects.remove(ref_obj, do_unlink=True)
        print("[CableConnector] Rendered preview_installed_front.png & preview_installed_rear.png with vanilla BatteryHolder!")


if __name__ == "__main__":
    build_cable_connector()
