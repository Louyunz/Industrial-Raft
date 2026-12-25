import bpy
import bmesh
import math
import os
import time
from mathutils import Vector, Matrix, Euler

OUT_DIR = r"C:\Users\77578\.gemini\antigravity\scratch\Industrial Raft\assets\models\farm_fence_beacon"
os.makedirs(OUT_DIR, exist_ok=True)

# =============================================================================
# Industrial Raft — Compact Electronic Fence Transponder Beacon
#   (IR_Prefab_FarmFenceBeacon)
#   Collider : Center Unity (0, 0.44, 0), Size (0.32, 0.84, 0.32)
#   Visual   : Max diameter ~0.37m (radius <= 0.185m), total height ~0.92m
#   Coordinate System (VisualRoot = Identity in Unity):
#     Blender (bx, by, bz) -> Unity (-bx, bz, -by)
#
#   Animated / Dynamic Parts:
#     - Fence_EmitterRing   : Rotating 4-lens optical projector collar
#                             Pivot Unity (0, 0.62, 0) -> Blender (0, 0, 0.62)
#     - Fence_BeaconCrystal : Faceted glowing crystal transponder core (UNBAKED)
#                             Pivot Unity (0, 0.77, 0) -> Blender (0, 0, 0.77)
#     - Fence_BeaconRing    : Mid-mast glowing channel indicator ring (UNBAKED)
#                             Centered at Z = 0.51m
# =============================================================================
BAKE_RES = 1024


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


def make_simple_mat(name, color, metallic=0.1, roughness=0.2, emission=None, emission_strength=0.0):
    mat = bpy.data.materials.new(name=name)
    mat.use_nodes = True
    nt = mat.node_tree
    bsdf = next((n for n in nt.nodes if n.type == 'BSDF_PRINCIPLED'), None)
    if bsdf:
        bsdf.inputs["Base Color"].default_value = srgb_rgba(color)
        bsdf.inputs["Metallic"].default_value = metallic
        bsdf.inputs["Roughness"].default_value = roughness
        if emission is not None and "Emission Color" in bsdf.inputs:
            bsdf.inputs["Emission Color"].default_value = srgb_rgba(emission)
            bsdf.inputs["Emission Strength"].default_value = emission_strength
    return mat


def make_stylized_bake_mat(
    name,
    color,
    metallic=0.4,
    roughness=0.5,
    style="metal",
    ao_only_local=False,
):
    mat = bpy.data.materials.new(name=name)
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()

    out = nt.nodes.new("ShaderNodeOutputMaterial")
    out.name = "MatOutput"
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    bsdf.name = "MainBSDF"
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])

    geom = nt.nodes.new("ShaderNodeNewGeometry")
    sep_pos = nt.nodes.new("ShaderNodeSeparateXYZ")
    nt.links.new(geom.outputs["Position"], sep_pos.inputs["Vector"])

    noise_macro = nt.nodes.new("ShaderNodeTexNoise")
    noise_macro.inputs["Scale"].default_value = 5.5 if style != "wood" else 9.0
    noise_macro.inputs["Detail"].default_value = 6.0
    noise_macro.inputs["Roughness"].default_value = 0.62
    nt.links.new(geom.outputs["Position"], noise_macro.inputs["Vector"])

    col_lin = (_s2l(color[0]), _s2l(color[1]), _s2l(color[2]))

    if style == "hazard":
        add_xz = nt.nodes.new("ShaderNodeMath")
        add_xz.operation = 'ADD'
        nt.links.new(sep_pos.outputs["X"], add_xz.inputs[0])
        nt.links.new(sep_pos.outputs["Z"], add_xz.inputs[1])

        mul_freq = nt.nodes.new("ShaderNodeMath")
        mul_freq.operation = 'MULTIPLY'
        mul_freq.inputs[1].default_value = 9.0
        nt.links.new(add_xz.outputs["Value"], mul_freq.inputs[0])

        frac = nt.nodes.new("ShaderNodeMath")
        frac.operation = 'FRACT'
        nt.links.new(mul_freq.outputs["Value"], frac.inputs[0])

        stripe_mask = nt.nodes.new("ShaderNodeMapRange")
        stripe_mask.inputs["From Min"].default_value = 0.46
        stripe_mask.inputs["From Max"].default_value = 0.50
        stripe_mask.clamp = True
        nt.links.new(frac.outputs["Value"], stripe_mask.inputs["Value"])

        mix_base = nt.nodes.new("ShaderNodeMix")
        mix_base.data_type = 'RGBA'
        mix_base.inputs["A"].default_value = srgb_rgba((0.12, 0.12, 0.13))
        mix_base.inputs["B"].default_value = (*col_lin, 1.0)
        nt.links.new(stripe_mask.outputs["Result"], mix_base.inputs["Factor"])
        base_col_socket = mix_base.outputs["Result"]
    elif style == "wood":
        map_wood = nt.nodes.new("ShaderNodeMapping")
        map_wood.inputs["Scale"].default_value = (14.0, 14.0, 3.0)
        nt.links.new(geom.outputs["Position"], map_wood.inputs["Vector"])
        noise_wood = nt.nodes.new("ShaderNodeTexNoise")
        noise_wood.inputs["Scale"].default_value = 4.0
        noise_wood.inputs["Detail"].default_value = 8.0
        noise_wood.inputs["Distortion"].default_value = 0.6
        nt.links.new(map_wood.outputs["Vector"], noise_wood.inputs["Vector"])

        mix_base = nt.nodes.new("ShaderNodeMix")
        mix_base.data_type = 'RGBA'
        mix_base.inputs["A"].default_value = (col_lin[0] * 0.56, col_lin[1] * 0.49, col_lin[2] * 0.42, 1.0)
        mix_base.inputs["B"].default_value = (min(1.0, col_lin[0] * 1.26), min(1.0, col_lin[1] * 1.20), min(1.0, col_lin[2] * 1.14), 1.0)
        nt.links.new(noise_wood.outputs["Fac"], mix_base.inputs["Factor"])
        base_col_socket = mix_base.outputs["Result"]
    else:
        mix_base = nt.nodes.new("ShaderNodeMix")
        mix_base.data_type = 'RGBA'
        mix_base.inputs["A"].default_value = (col_lin[0] * 0.78, col_lin[1] * 0.80, col_lin[2] * 0.82, 1.0)
        mix_base.inputs["B"].default_value = (min(1.0, col_lin[0] * 1.18), min(1.0, col_lin[1] * 1.16), min(1.0, col_lin[2] * 1.14), 1.0)
        nt.links.new(noise_macro.outputs["Fac"], mix_base.inputs["Factor"])
        base_col_socket = mix_base.outputs["Result"]

    ao_node = nt.nodes.new("ShaderNodeAmbientOcclusion")
    ao_node.samples = 16
    ao_node.only_local = ao_only_local
    ao_node.inputs["Distance"].default_value = 0.24

    ao_contrast = nt.nodes.new("ShaderNodeMapRange")
    ao_contrast.inputs["From Min"].default_value = 0.16
    ao_contrast.inputs["From Max"].default_value = 0.94
    ao_contrast.inputs["To Min"].default_value = 0.0
    ao_contrast.inputs["To Max"].default_value = 1.0
    ao_contrast.clamp = True
    nt.links.new(ao_node.outputs["AO"], ao_contrast.inputs["Value"])

    ao_with_z = nt.nodes.new("ShaderNodeMath")
    ao_with_z.operation = 'MULTIPLY'
    nt.links.new(ao_contrast.outputs["Result"], ao_with_z.inputs[0])

    if ao_only_local:
        ao_with_z.inputs[1].default_value = 1.0
    else:
        z_ao_factor = nt.nodes.new("ShaderNodeMapRange")
        z_ao_factor.inputs["From Min"].default_value = 0.02
        z_ao_factor.inputs["From Max"].default_value = 0.70
        z_ao_factor.inputs["To Min"].default_value = 0.84
        z_ao_factor.inputs["To Max"].default_value = 1.00
        z_ao_factor.clamp = True
        nt.links.new(sep_pos.outputs["Z"], z_ao_factor.inputs["Value"])
        nt.links.new(z_ao_factor.outputs["Result"], ao_with_z.inputs[1])

    out_ao_reroute = nt.nodes.new("ShaderNodeMath")
    out_ao_reroute.name = "OUT_AO"
    out_ao_reroute.operation = 'MULTIPLY'
    out_ao_reroute.inputs[1].default_value = 1.0
    nt.links.new(ao_with_z.outputs["Value"], out_ao_reroute.inputs[0])

    ao_tint = nt.nodes.new("ShaderNodeMix")
    ao_tint.data_type = 'RGBA'
    ao_tint.inputs["A"].default_value = srgb_rgba((0.20, 0.16, 0.13))
    ao_tint.inputs["B"].default_value = (1.0, 1.0, 1.0, 1.0)
    nt.links.new(ao_contrast.outputs["Result"], ao_tint.inputs["Factor"])

    final_albedo = nt.nodes.new("ShaderNodeMix")
    final_albedo.data_type = 'RGBA'
    final_albedo.blend_type = 'MULTIPLY'
    final_albedo.inputs["Factor"].default_value = 0.72
    nt.links.new(base_col_socket, final_albedo.inputs["A"])
    nt.links.new(ao_tint.outputs["Result"], final_albedo.inputs["B"])

    nt.links.new(final_albedo.outputs["Result"], bsdf.inputs["Base Color"])
    bsdf.inputs["Metallic"].default_value = metallic
    bsdf.inputs["Roughness"].default_value = roughness
    return mat


def apply_box_uvs(mesh, scale=2.0):
    uv_layer = mesh.uv_layers.active
    if uv_layer is None:
        uv_layer = mesh.uv_layers.new(name="UVMap")
    for poly in mesh.polygons:
        n = poly.normal
        ax, ay, az = abs(n.x), abs(n.y), abs(n.z)
        for loop_idx in poly.loop_indices:
            v = mesh.vertices[mesh.loops[loop_idx].vertex_index].co
            if az >= ax and az >= ay:
                uv_layer.data[loop_idx].uv = (v.x * scale, v.y * scale)
            elif ax >= ay and ax >= az:
                uv_layer.data[loop_idx].uv = (v.y * scale, v.z * scale)
            else:
                uv_layer.data[loop_idx].uv = (v.x * scale, v.z * scale)


def create_mesh_obj(name, bm, mat, smooth=False, bevel_width=0.0, bevel_segments=1):
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.normal_update()

    mesh = bpy.data.meshes.new(name + "_Mesh")
    bm.to_mesh(mesh)
    bm.free()

    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.data.materials.append(mat)

    if bevel_width > 0.0:
        mod = obj.modifiers.new("Bevel", "BEVEL")
        mod.width = bevel_width
        mod.segments = bevel_segments
        mod.limit_method = 'ANGLE'
        mod.angle_limit = math.radians(32)
        mod.use_clamp_overlap = True
        bpy.context.view_layer.objects.active = obj
        bpy.ops.object.modifier_apply(modifier="Bevel")

    apply_box_uvs(obj.data, scale=2.0)

    if smooth:
        for poly in obj.data.polygons:
            poly.use_smooth = True

    return obj


def add_box(bm, center, size, rot_euler=(0, 0, 0)):
    sx, sy, sz = size
    mat = (
        Matrix.Translation(Vector(center))
        @ Euler(rot_euler, 'XYZ').to_matrix().to_4x4()
        @ Matrix.Diagonal((sx, sy, sz, 1.0))
    )
    bmesh.ops.create_cube(bm, size=1.0, matrix=mat)


def add_cyl(bm, center, r1, r2, depth, segs=16, rot_euler=(0, 0, 0)):
    mat = Matrix.Translation(Vector(center)) @ Euler(rot_euler, 'XYZ').to_matrix().to_4x4()
    bmesh.ops.create_cone(
        bm, cap_ends=True, cap_tris=False, segments=segs,
        radius1=r1, radius2=r2, depth=depth, matrix=mat,
    )


def add_bolt(bm, center, radius=0.011, height=0.010, rot_euler=(0, 0, 0)):
    add_cyl(bm, center, radius, radius * 0.90, height, segs=6, rot_euler=rot_euler)


def add_hollow_ring_z(bm, center, r_outer, r_inner, height, segs=24):
    cx, cy, cz = center
    z0, z1 = cz - height * 0.5, cz + height * 0.5
    o0, o1, i0, i1 = [], [], [], []
    for k in range(segs):
        ang = 2.0 * math.pi * k / segs
        ca, sa = math.cos(ang), math.sin(ang)
        o0.append(bm.verts.new((cx + r_outer * ca, cy + r_outer * sa, z0)))
        o1.append(bm.verts.new((cx + r_outer * ca, cy + r_outer * sa, z1)))
        i0.append(bm.verts.new((cx + r_inner * ca, cy + r_inner * sa, z0)))
        i1.append(bm.verts.new((cx + r_inner * ca, cy + r_inner * sa, z1)))
    for k in range(segs):
        n = (k + 1) % segs
        bm.faces.new((o0[k], o0[n], o1[n], o1[k]))
        bm.faces.new((i0[n], i0[k], i1[k], i1[n]))
        bm.faces.new((o1[k], o1[n], i1[n], i1[k]))
        bm.faces.new((i0[k], i0[n], o0[n], o0[k]))


def add_torus_z(bm, center, major_r, minor_r, segs_major=24, segs_minor=10):
    cx, cy, cz = center
    rings = []
    for i in range(segs_major):
        a = 2.0 * math.pi * i / segs_major
        ca, sa = math.cos(a), math.sin(a)
        ring = []
        for j in range(segs_minor):
            b = 2.0 * math.pi * j / segs_minor
            r = major_r + minor_r * math.cos(b)
            z = cz + minor_r * math.sin(b)
            ring.append(bm.verts.new((cx + r * ca, cy + r * sa, z)))
        rings.append(ring)
    for i in range(segs_major):
        ni = (i + 1) % segs_major
        for j in range(segs_minor):
            nj = (j + 1) % segs_minor
            bm.faces.new((rings[i][j], rings[ni][j], rings[ni][nj], rings[i][nj]))


def add_pipe_segment(bm, p0, p1, radius, segs=10):
    v0, v1 = Vector(p0), Vector(p1)
    diff = v1 - v0
    length = diff.length
    if length < 1e-4:
        return
    mid = (v0 + v1) * 0.5
    quat = Vector((0, 0, 1)).rotation_difference(diff.normalized())
    mat = Matrix.Translation(mid) @ quat.to_matrix().to_4x4()
    bmesh.ops.create_cone(
        bm, cap_ends=True, cap_tris=False, segments=segs,
        radius1=radius, radius2=radius, depth=length, matrix=mat,
    )


def add_faceted_crystal(bm, center, radius=0.062, half_body=0.036, tip_h=0.044, sides=6):
    """Build a crisp double-terminated hexagonal energy crystal centered at `center`."""
    cx, cy, cz = center
    v_top = bm.verts.new((cx, cy, cz + half_body + tip_h))
    v_bot = bm.verts.new((cx, cy, cz - half_body - tip_h))
    r_up = []
    r_lo = []
    for k in range(sides):
        a_u = 2.0 * math.pi * k / sides
        a_l = a_u + (math.pi / sides) * 0.18  # slight crystalline twist for richer light facets
        r_up.append(bm.verts.new((cx + radius * math.cos(a_u), cy + radius * math.sin(a_u), cz + half_body)))
        r_lo.append(bm.verts.new((cx + radius * 0.96 * math.cos(a_l), cy + radius * 0.96 * math.sin(a_l), cz - half_body)))
    for k in range(sides):
        n = (k + 1) % sides
        bm.faces.new((v_top, r_up[k], r_up[n]))
        bm.faces.new((v_bot, r_lo[n], r_lo[k]))
        bm.faces.new((r_up[k], r_lo[k], r_lo[n], r_up[n]))


def bake_ao_atlas(bake_objs, source_mats):
    t0 = time.time()
    print(f"[FarmFenceBeacon] Smart-UV packing {len(bake_objs)} parts into {BAKE_RES}x{BAKE_RES} AO atlas...")

    bpy.ops.object.select_all(action='DESELECT')
    for o in bake_objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = bake_objs[0]

    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(
        angle_limit=math.radians(66.0),
        island_margin=0.0,
        area_weight=0.0,
        correct_aspect=True,
        scale_to_bounds=False,
    )
    bpy.ops.uv.average_islands_scale()
    bpy.ops.uv.pack_islands(
        rotate=True,
        rotate_method='ANY',
        scale=True,
        merge_overlap=False,
        margin_method='FRACTION',
        margin=0.002,
        shape_method='CONCAVE',
    )
    bpy.ops.object.mode_set(mode='OBJECT')

    scene = bpy.context.scene
    scene.render.engine = 'CYCLES'
    scene.cycles.device = 'CPU'
    scene.cycles.samples = 16
    scene.cycles.use_adaptive_sampling = False
    scene.cycles.use_denoising = False
    scene.render.bake.margin = 4
    if hasattr(scene.render.bake, "margin_type"):
        scene.render.bake.margin_type = 'ADJACENT_FACES'
    scene.render.bake.use_clear = True
    scene.render.bake.use_selected_to_active = False

    img_ao = bpy.data.images.new("Bake_AO", width=BAKE_RES, height=BAKE_RES, alpha=False, float_buffer=False)
    img_ao.colorspace_settings.name = 'Non-Color'

    for mat in source_mats:
        nt = mat.node_tree
        tex_node = nt.nodes.get("BAKE_TARGET_IMG")
        if tex_node is None:
            tex_node = nt.nodes.new("ShaderNodeTexImage")
            tex_node.name = "BAKE_TARGET_IMG"
        tex_node.image = img_ao
        for n in nt.nodes:
            n.select = False
        tex_node.select = True
        nt.nodes.active = tex_node

        out = nt.nodes.get("MatOutput")
        src = nt.nodes.get("OUT_AO")
        emit = nt.nodes.get("BAKE_EMIT")
        if emit is None:
            emit = nt.nodes.new("ShaderNodeEmission")
            emit.name = "BAKE_EMIT"
        if src is not None and out is not None:
            nt.links.new(src.outputs["Value"], emit.inputs["Color"])
            nt.links.new(emit.outputs["Emission"], out.inputs["Surface"])

    print("[FarmFenceBeacon] Baking Cycles Contact AO + Vertical Grime Atlas (1024x1024)...")
    bpy.ops.object.bake(type='EMIT')

    ao_path = os.path.join(OUT_DIR, "farm_fence_beacon_ao.png")
    img_ao.filepath_raw = ao_path
    img_ao.file_format = 'PNG'
    img_ao.save()

    for mat in source_mats:
        nt = mat.node_tree
        out = nt.nodes.get("MatOutput")
        bsdf = nt.nodes.get("MainBSDF")
        if out is not None and bsdf is not None:
            nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])

    print(f"[FarmFenceBeacon] Baked Contact AO atlas in {time.time() - t0:.1f}s -> {ao_path}")


def render_preview(cam_loc, target_loc, out_path):
    scene = bpy.context.scene
    for eng in ('BLENDER_EEVEE_NEXT', 'BLENDER_EEVEE'):
        try:
            scene.render.engine = eng
            break
        except Exception:
            pass
    scene.render.resolution_x = 1024
    scene.render.resolution_y = 1024
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = 'PNG'
    scene.render.filepath = out_path

    if scene.world is None:
        scene.world = bpy.data.worlds.new("PreviewWorld")
    scene.world.use_nodes = True
    bg = next((n for n in scene.world.node_tree.nodes if n.type == 'BACKGROUND'), None)
    if bg:
        bg.inputs[0].default_value = (0.14, 0.22, 0.28, 1.0)
        bg.inputs[1].default_value = 0.95

    cam_data = bpy.data.cameras.new("PreviewCam")
    cam_data.lens = 48.0
    cam_obj = bpy.data.objects.new("PreviewCam", cam_data)
    bpy.context.collection.objects.link(cam_obj)
    cam_obj.location = Vector(cam_loc)
    direction = Vector(target_loc) - cam_obj.location
    cam_obj.rotation_euler = direction.to_track_quat('-Z', 'Y').to_euler()
    scene.camera = cam_obj

    bpy.ops.render.render(write_still=True)

    bpy.data.objects.remove(cam_obj, do_unlink=True)
    bpy.data.cameras.remove(cam_data, do_unlink=True)


def build_farm_fence_beacon():
    clear_scene()

    # =========================================================================
    # Materials
    # =========================================================================
    mat_iron = make_stylized_bake_mat("Mat_CastIron", (0.20, 0.22, 0.25), metallic=0.74, roughness=0.48)
    mat_steel = make_stylized_bake_mat("Mat_WeatheredSteel", (0.48, 0.52, 0.56), metallic=0.82, roughness=0.38)
    mat_brass = make_stylized_bake_mat("Mat_Brass", (0.82, 0.64, 0.24), metallic=0.90, roughness=0.28)
    mat_copper = make_stylized_bake_mat("Mat_Copper", (0.82, 0.44, 0.20), metallic=0.90, roughness=0.30)
    mat_wood = make_stylized_bake_mat("Mat_WoodTrim", (0.49, 0.33, 0.19), metallic=0.00, roughness=0.84, style="wood")
    mat_hazard = make_stylized_bake_mat("Mat_HazardYellow", (0.88, 0.66, 0.14), metallic=0.08, roughness=0.46, style="hazard")
    mat_dark = make_stylized_bake_mat("Mat_DarkPanel", (0.14, 0.16, 0.19), metallic=0.28, roughness=0.44)
    # Local-only AO for rotating optical emitter turret
    mat_emitter_rot = make_stylized_bake_mat("Mat_EmitterRot", (0.58, 0.62, 0.66), metallic=0.84, roughness=0.32, ao_only_local=True)

    source_bake_mats = [
        mat_iron, mat_steel, mat_brass, mat_copper, mat_wood, mat_hazard, mat_dark, mat_emitter_rot,
    ]

    # Dynamic / Unbaked Emissive Materials (excluded from AO atlas)
    mat_ring = make_simple_mat("Mat_BeaconRing", (0.16, 0.88, 1.00), metallic=0.08, roughness=0.20,
                               emission=(0.16, 0.88, 1.00), emission_strength=1.6)
    mat_crystal = make_simple_mat("Mat_BeaconCrystal", (0.16, 0.88, 1.00), metallic=0.05, roughness=0.14,
                                  emission=(0.16, 0.88, 1.00), emission_strength=2.4)

    bake_objs = []

    # =========================================================================
    # 1. Heavy Bolted Octagonal Cast-Iron Deck Flange Base (Z: 0.00 .. 0.105)
    #    & Warm Driftwood Deck Collar Ring
    # =========================================================================
    bm_base = bmesh.new()
    # Bottom heavy octagonal anchor flange (flush at Z = 0.00m, outer radius 0.185m)
    add_cyl(bm_base, (0.0, 0.0, 0.015), 0.185, 0.180, 0.030, segs=8)
    # Stepped cast-iron socket collar (Z: 0.030 .. 0.100)
    add_cyl(bm_base, (0.0, 0.0, 0.068), 0.125, 0.102, 0.070, segs=8)
    # 6 chunky hex anchor bolts around flange perimeter
    for k in range(6):
        ang = math.radians(k * 60.0 + 15.0)
        bx = math.cos(ang) * 0.152
        by = math.sin(ang) * 0.152
        add_bolt(bm_base, (bx, by, 0.035), radius=0.012, height=0.014)
    # 4 triangular gusset ribs bracing the socket collar to the flange
    for k in range(4):
        ang = math.radians(k * 90.0)
        gx = math.cos(ang) * 0.118
        gy = math.sin(ang) * 0.118
        add_box(bm_base, (gx, gy, 0.056), (0.055, 0.018, 0.052),
                rot_euler=(0.0, 0.0, ang))
    # Top weatherproof stepped cap dome & collar above guard cage (Z: 0.87 .. 0.905)
    add_cyl(bm_base, (0.0, 0.0, 0.882), 0.116, 0.088, 0.026, segs=18)
    add_cyl(bm_base, (0.0, 0.0, 0.900), 0.072, 0.042, 0.014, segs=16)
    bake_objs.append(create_mesh_obj("Fence_BaseAndCap", bm_base, mat_iron, smooth=False, bevel_width=0.003))

    # Raft Driftwood Octagonal Deck Collar Ring seated on base flange (Z: 0.030 .. 0.056)
    bm_wood = bmesh.new()
    add_hollow_ring_z(bm_wood, (0.0, 0.0, 0.043), 0.146, 0.116, 0.026, segs=8)
    bake_objs.append(create_mesh_obj("Fence_WoodCollar", bm_wood, mat_wood, smooth=False, bevel_width=0.003))

    # Subtle Industrial Hazard Collar Band at base of mast (Z: 0.102 .. 0.144)
    bm_haz = bmesh.new()
    add_cyl(bm_haz, (0.0, 0.0, 0.123), 0.098, 0.092, 0.042, segs=16)
    bake_objs.append(create_mesh_obj("Fence_HazardBand", bm_haz, mat_hazard, smooth=False, bevel_width=0.002))

    # =========================================================================
    # 2. Ribbed Weathered-Steel Vertical Stanchion Mast (Z: 0.14 .. 0.59)
    # =========================================================================
    bm_mast = bmesh.new()
    # Main cylindrical steel stanchion core
    add_cyl(bm_mast, (0.0, 0.0, 0.365), 0.056, 0.054, 0.450, segs=20)
    # 4 vertical external stiffening ribs running along upper & lower mast
    for k in range(4):
        ang = math.radians(k * 90.0 + 45.0)
        rx = math.cos(ang) * 0.058
        ry = math.sin(ang) * 0.058
        add_box(bm_mast, (rx, ry, 0.415), (0.016, 0.012, 0.155), rot_euler=(0.0, 0.0, ang))
    # Machined lower & upper bezel collars framing the glowing mid-mast Fence_BeaconRing (Z = 0.51)
    add_cyl(bm_mast, (0.0, 0.0, 0.484), 0.094, 0.094, 0.018, segs=24)
    add_cyl(bm_mast, (0.0, 0.0, 0.536), 0.094, 0.090, 0.018, segs=24)
    # Turret bearing neck connecting up to rotating Fence_EmitterRing (Z: 0.545 .. 0.595)
    add_cyl(bm_mast, (0.0, 0.0, 0.570), 0.068, 0.064, 0.052, segs=20)
    # Inner crystal pedestal socket resting inside the guard cage (Z: 0.65 .. 0.685)
    add_cyl(bm_mast, (0.0, 0.0, 0.668), 0.066, 0.052, 0.036, segs=18)
    bake_objs.append(create_mesh_obj("Fence_Mast", bm_mast, mat_steel, smooth=True))

    # =========================================================================
    # 3. Copper Inductive Coil Wraps (Z: 0.175 .. 0.335) & Side Switch Box
    # =========================================================================
    bm_copper = bmesh.new()
    for k in range(6):
        cz = 0.180 + k * 0.028
        add_torus_z(bm_copper, (0.0, 0.0, cz), major_r=0.068, minor_r=0.011, segs_major=24, segs_minor=10)
    # Vertical copper busbar feed strap running along rear of coil up to switch box
    add_box(bm_copper, (0.0, 0.074, 0.260), (0.016, 0.012, 0.190))
    bake_objs.append(create_mesh_obj("Fence_CopperCoils", bm_copper, mat_copper, smooth=True))

    # Side Channel-Switch Waterproof Junction Box mounted on mast at Blender (-0.072, -0.02, 0.39)
    bm_sw = bmesh.new()
    sw_x, sw_y, sw_z = -0.074, -0.015, 0.395
    add_box(bm_sw, (sw_x, sw_y, sw_z), (0.058, 0.078, 0.105))
    add_box(bm_sw, (sw_x - 0.030, sw_y, sw_z), (0.010, 0.064, 0.088))
    for sy_b in (sw_y - 0.022, sw_y + 0.022):
        for sz_b in (sw_z - 0.032, sw_z + 0.032):
            add_bolt(bm_sw, (sw_x - 0.036, sy_b, sz_b), radius=0.005, height=0.005,
                     rot_euler=(0.0, math.pi * 0.5, 0.0))
    # Armored mini conduit connecting switch box up into mast
    add_pipe_segment(bm_sw, (sw_x, sw_y, sw_z + 0.052), (-0.048, sw_y, 0.478), 0.009, segs=8)
    bake_objs.append(create_mesh_obj("Fence_SwitchBox", bm_sw, mat_dark, smooth=False, bevel_width=0.002))

    # =========================================================================
    # 4. Mid-Mast Glowing Channel Indicator Ring (Fence_BeaconRing, UNBAKED)
    #    Centered at Z = 0.510m, clearly visible 360 degrees around the bollard
    # =========================================================================
    bm_ring = bmesh.new()
    add_hollow_ring_z(bm_ring, (0.0, 0.0, 0.510), 0.088, 0.058, 0.034, segs=28)
    create_mesh_obj("Fence_BeaconRing", bm_ring, mat_ring, smooth=True)

    # =========================================================================
    # 5. Animated Rotating Laser-Fence Projector Collar (Fence_EmitterRing)
    #    Pivot at Blender (0, 0, 0.62) -> Unity (0, 0.62, 0)
    #    Machined turret drum + 4 protruding optical emitter lenses / fins at 90 deg
    # =========================================================================
    bm_emit = bmesh.new()
    ez = 0.620
    # Rotating central collar drum (Z: 0.588 .. 0.652)
    add_cyl(bm_emit, (0.0, 0.0, ez), 0.092, 0.092, 0.064, segs=24)
    add_hollow_ring_z(bm_emit, (0.0, 0.0, ez + 0.026), 0.100, 0.086, 0.012, segs=24)
    add_hollow_ring_z(bm_emit, (0.0, 0.0, ez - 0.026), 0.100, 0.086, 0.012, segs=24)

    # 4 protruding optical laser-fence emitter barrels & stabilizer fins at 90-degree intervals
    for k in range(4):
        ang = math.radians(k * 90.0)
        ca, sa = math.cos(ang), math.sin(ang)
        # Main emitter housing block protruding radially to r = 0.145
        add_box(bm_emit, (ca * 0.114, sa * 0.114, ez), (0.064, 0.042, 0.046), rot_euler=(0.0, 0.0, ang))
        # Protruding optical collimator lens barrel out to r = 0.158
        add_cyl(bm_emit, (ca * 0.144, sa * 0.144, ez), 0.017, 0.014, 0.028, segs=14,
                rot_euler=(0.0, math.pi * 0.5, ang))
        # Swept protective top/bottom emitter stabilizer fin
        add_box(bm_emit, (ca * 0.122, sa * 0.122, ez + 0.028), (0.048, 0.010, 0.016), rot_euler=(0.0, 0.0, ang))
        add_box(bm_emit, (ca * 0.122, sa * 0.122, ez - 0.028), (0.048, 0.010, 0.016), rot_euler=(0.0, 0.0, ang))
    bake_objs.append(create_mesh_obj("Fence_EmitterRing", bm_emit, mat_emitter_rot, smooth=False, bevel_width=0.002))

    # =========================================================================
    # 6. Upper Brass 3-Rib Protective Guard Cage, Switch Button & Cap Finial
    #    Spans Z: 0.665 .. 0.920 around the floating crystal core (Z: 0.69..0.85)
    # =========================================================================
    bm_brass = bmesh.new()
    # Lower & upper brass retaining rings framing the crystal cage
    add_hollow_ring_z(bm_brass, (0.0, 0.0, 0.672), 0.112, 0.094, 0.018, segs=24)
    add_hollow_ring_z(bm_brass, (0.0, 0.0, 0.868), 0.112, 0.094, 0.018, segs=24)
    # Intermediate thin tension ring around crystal waist (leaves huge open sightlines!)
    add_hollow_ring_z(bm_brass, (0.0, 0.0, 0.770), 0.116, 0.107, 0.009, segs=24)

    # 3 gracefully arched/ribbed brass protective struts spaced at 120 deg
    for k in range(3):
        ang = math.radians(k * 120.0 + 30.0)
        ca, sa = math.cos(ang), math.sin(ang)
        # Bowed 3-segment rib outward at waist (r = 0.114) and tucked at rings (r = 0.104)
        p0 = (ca * 0.104, sa * 0.104, 0.672)
        p1 = (ca * 0.116, sa * 0.116, 0.725)
        p2 = (ca * 0.116, sa * 0.116, 0.815)
        p3 = (ca * 0.104, sa * 0.104, 0.868)
        add_pipe_segment(bm_brass, p0, p1, 0.010, segs=10)
        add_pipe_segment(bm_brass, p1, p2, 0.010, segs=10)
        add_pipe_segment(bm_brass, p2, p3, 0.010, segs=10)
        # Decorative brass bolt caps at ring junctions
        add_bolt(bm_brass, (ca * 0.106, sa * 0.106, 0.672), radius=0.009, height=0.012,
                 rot_euler=(0.0, math.pi * 0.5, ang))
        add_bolt(bm_brass, (ca * 0.106, sa * 0.106, 0.868), radius=0.009, height=0.012,
                 rot_euler=(0.0, math.pi * 0.5, ang))

    # Raised brass channel-cycle push button on side switch box
    add_cyl(bm_brass, (sw_x - 0.040, sw_y, sw_z + 0.012), 0.015, 0.013, 0.016, segs=14,
            rot_euler=(0.0, math.pi * 0.5, 0.0))
    # Brass coil retaining clamps at top & bottom of copper winding
    add_hollow_ring_z(bm_brass, (0.0, 0.0, 0.162), 0.080, 0.056, 0.014, segs=20)
    add_hollow_ring_z(bm_brass, (0.0, 0.0, 0.342), 0.080, 0.056, 0.014, segs=20)
    # Top brass weatherproof finial spire tip (Z: 0.905 .. 0.922)
    add_cyl(bm_brass, (0.0, 0.0, 0.914), 0.014, 0.006, 0.018, segs=12)
    bmesh.ops.create_icosphere(bm_brass, subdivisions=2, radius=0.012,
                               matrix=Matrix.Translation(Vector((0.0, 0.0, 0.922))))
    bake_objs.append(create_mesh_obj("Fence_GuardCage", bm_brass, mat_brass, smooth=True))

    # =========================================================================
    # 7. Animated Faceted Glowing Crystal Core (Fence_BeaconCrystal, UNBAKED)
    #    Pivot at Blender (0, 0, 0.77) -> Unity (0, 0.77, 0)
    #    Spans Z: 0.692 .. 0.848 -> generous vertical margin for +-0.012m hover!
    # =========================================================================
    bm_crys = bmesh.new()
    add_faceted_crystal(bm_crys, (0.0, 0.0, 0.770), radius=0.060, half_body=0.036, tip_h=0.042, sides=6)
    create_mesh_obj("Fence_BeaconCrystal", bm_crys, mat_crystal, smooth=False)

    # =========================================================================
    # 8. Cycles Contact AO Bake -> Save .blend -> Export .obj -> Previews
    # =========================================================================
    bake_ao_atlas(bake_objs, source_bake_mats)

    blend_path = os.path.join(OUT_DIR, "farm_fence_beacon.blend")
    obj_path = os.path.join(OUT_DIR, "farm_fence_beacon.obj")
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

    min_v = Vector((1e9, 1e9, 1e9))
    max_v = Vector((-1e9, -1e9, -1e9))
    total_tris = 0
    mesh_objs = [o for o in bpy.context.scene.objects if o.type == 'MESH']
    for o in mesh_objs:
        tris = sum(max(0, len(p.vertices) - 2) for p in o.data.polygons)
        total_tris += tris
        for v in o.data.vertices:
            w = o.matrix_world @ v.co
            min_v.x = min(min_v.x, w.x)
            min_v.y = min(min_v.y, w.y)
            min_v.z = min(min_v.z, w.z)
            max_v.x = max(max_v.x, w.x)
            max_v.y = max(max_v.y, w.y)
            max_v.z = max(max_v.z, w.z)

    size_v = max_v - min_v
    print(f"[FarmFenceBeacon] Exported {obj_path} (parts={len(mesh_objs)}, total_tris={total_tris})")
    print(f"[FarmFenceBeacon] Blender BBox: X=[{min_v.x:.3f}, {max_v.x:.3f}] ({size_v.x:.3f}m), "
          f"Y=[{min_v.y:.3f}, {max_v.y:.3f}] ({size_v.y:.3f}m), "
          f"Z=[{min_v.z:.3f}, {max_v.z:.3f}] ({size_v.z:.3f}m)")

    # 3-point sunlit studio lighting for previews
    for lname, lloc, lrot, energy, lcol in [
        ("KeySun", (2.5, -3.0, 3.5), (math.radians(46), 0.0, math.radians(36)), 3.6, (1.0, 0.96, 0.88)),
        ("FillSun", (-3.0, -2.0, 2.5), (math.radians(54), 0.0, math.radians(-52)), 1.5, (0.76, 0.88, 1.0)),
        ("RimSun", (0.0, 3.5, 3.0), (math.radians(130), 0.0, 0.0), 1.4, (0.95, 0.92, 0.86)),
    ]:
        ldata = bpy.data.lights.new(lname, type='SUN')
        ldata.energy = energy
        ldata.color = lcol
        lobj = bpy.data.objects.new(lname, ldata)
        bpy.context.collection.objects.link(lobj)
        lobj.location = Vector(lloc)
        lobj.rotation_euler = Euler(lrot, 'XYZ')

    # Hero preview (Front-Right 3/4 view showing side switch box, copper coils, emitter fins, caged crystal)
    render_preview((-0.88, -1.05, 0.86), (0.0, 0.0, 0.46), os.path.join(OUT_DIR, "preview_hero.png"))
    # Rear preview (Rear-Left 3/4 view)
    render_preview((0.88, 1.05, 0.82), (0.0, 0.0, 0.46), os.path.join(OUT_DIR, "preview_rear.png"))
    print("[FarmFenceBeacon] Rendered preview_hero.png and preview_rear.png")


if __name__ == "__main__":
    build_farm_fence_beacon()
