import bpy
import bmesh
import math
import os
import sys
import time
import random
from mathutils import Vector, Matrix, Euler

OUT_DIR = r"C:\Users\77578\.gemini\antigravity\scratch\Industrial Raft\assets\models\trash_compactor"
COMMON_PARTS_DIR = r"C:\Users\77578\.gemini\antigravity\scratch\Industrial Raft\assets\models\common_parts"
os.makedirs(OUT_DIR, exist_ok=True)
if COMMON_PARTS_DIR not in sys.path:
    sys.path.insert(0, COMMON_PARTS_DIR)
from parts_lib import append_common_part, write_instrument_manifest

# =============================================================================
# Industrial Raft — 2x3 Heavy Industrial Trash Compactor (IR_Placeable_TrashCompactor)
#   Footprint       : 2x3 Foundations (3.00m W x 4.50m D)
#                     Main skid within X in [-1.34, +1.34], Y in [-2.245, +2.245]
#                     Base footpads flush at Z = 0.00m, under-skid cable clearance Z in [0.00, 0.14]
#   Unified Conveyor Interface Standard:
#     - Conveyor Channel Inner Width : 0.64m
#     - Conveyor Flange Outer Width  : 0.76m
#     - Portal Clearance Height      : 0.52m
#     - Belt Surface Height          : Z = 0.65m (Unity Y = 0.65m)
#
#   Coordinate System (VisualRoot = Identity in Unity):
#     Blender (bx, by, bz) -> Unity (-bx, bz, -by)
#     Front (Outlet)  = -Y (Blender) -> +Z (Unity)   [AutoPort_CubeOut  at Unity (0, 0.65, +2.25)]
#     Rear  (Inlet)   = +Y (Blender) -> -Z (Unity)   [AutoPort_TrashIn  at Unity (0, 0.65, -2.25)]
#     Operator Right  = -X (Blender) -> +X (Unity)   [PowerTerminal & Control Box]
#     Hydraulic Left  = +X (Blender) -> -X (Unity)   [Hydraulic Power Pack]
# =============================================================================
CONVEYOR_INNER_W = 0.64
CONVEYOR_OUTER_W = 0.76
CONVEYOR_CLEAR_H = 0.52
CONVEYOR_SURFACE_Z = 0.65
DECK_TOP_Z = 0.28
BAKE_RES = 1024


def clear_scene():
    """Clear all objects and data blocks without unloading built-in render engines (Cycles)."""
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


def make_simple_mat(name, color, metallic=0.2, roughness=0.5, emission=None, emission_strength=0.0):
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
    metallic=0.35,
    roughness=0.55,
    style="metal",
    edge_wear_strength=0.72,
    rust_amount=0.38,
    ao_only_local=False,
):
    """
    Raft-authentic stylized PBR procedural shader for Blender previews & Cycles Contact AO baking.
    Exposes 'OUT_AO' for UV1 Contact AO + vertical bottom-grime atlas baking.
    """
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
    noise_macro.inputs["Scale"].default_value = 2.6 if style != "wood" else 5.5
    noise_macro.inputs["Detail"].default_value = 6.0
    noise_macro.inputs["Roughness"].default_value = 0.62
    nt.links.new(geom.outputs["Position"], noise_macro.inputs["Vector"])

    noise_mid = nt.nodes.new("ShaderNodeTexNoise")
    noise_mid.inputs["Scale"].default_value = 9.5
    noise_mid.inputs["Detail"].default_value = 7.0
    noise_mid.inputs["Roughness"].default_value = 0.65
    nt.links.new(geom.outputs["Position"], noise_mid.inputs["Vector"])

    col_lin = (_s2l(color[0]), _s2l(color[1]), _s2l(color[2]))

    if style == "hazard":
        add_xz = nt.nodes.new("ShaderNodeMath")
        add_xz.operation = 'ADD'
        nt.links.new(sep_pos.outputs["X"], add_xz.inputs[0])
        nt.links.new(sep_pos.outputs["Z"], add_xz.inputs[1])

        mul_freq = nt.nodes.new("ShaderNodeMath")
        mul_freq.operation = 'MULTIPLY'
        mul_freq.inputs[1].default_value = 4.2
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
        map_wood.inputs["Scale"].default_value = (14.0, 1.6, 14.0)
        nt.links.new(geom.outputs["Position"], map_wood.inputs["Vector"])
        noise_wood = nt.nodes.new("ShaderNodeTexNoise")
        noise_wood.inputs["Scale"].default_value = 3.2
        noise_wood.inputs["Detail"].default_value = 8.0
        noise_wood.inputs["Distortion"].default_value = 0.65
        nt.links.new(map_wood.outputs["Vector"], noise_wood.inputs["Vector"])

        mix_base = nt.nodes.new("ShaderNodeMix")
        mix_base.data_type = 'RGBA'
        mix_base.inputs["A"].default_value = (col_lin[0] * 0.54, col_lin[1] * 0.48, col_lin[2] * 0.42, 1.0)
        mix_base.inputs["B"].default_value = (min(1.0, col_lin[0] * 1.28), min(1.0, col_lin[1] * 1.22), min(1.0, col_lin[2] * 1.15), 1.0)
        nt.links.new(noise_wood.outputs["Fac"], mix_base.inputs["Factor"])
        base_col_socket = mix_base.outputs["Result"]
    else:
        mix_base = nt.nodes.new("ShaderNodeMix")
        mix_base.data_type = 'RGBA'
        mix_base.inputs["A"].default_value = (col_lin[0] * 0.76, col_lin[1] * 0.78, col_lin[2] * 0.80, 1.0)
        mix_base.inputs["B"].default_value = (min(1.0, col_lin[0] * 1.20), min(1.0, col_lin[1] * 1.18), min(1.0, col_lin[2] * 1.16), 1.0)
        nt.links.new(noise_macro.outputs["Fac"], mix_base.inputs["Factor"])
        base_col_socket = mix_base.outputs["Result"]

    # Contact Ambient Occlusion
    ao_node = nt.nodes.new("ShaderNodeAmbientOcclusion")
    ao_node.samples = 16
    ao_node.only_local = ao_only_local
    ao_node.inputs["Distance"].default_value = 0.48

    ao_contrast = nt.nodes.new("ShaderNodeMapRange")
    ao_contrast.inputs["From Min"].default_value = 0.16
    ao_contrast.inputs["From Max"].default_value = 0.94
    ao_contrast.inputs["To Min"].default_value = 0.0
    ao_contrast.inputs["To Max"].default_value = 1.0
    ao_contrast.clamp = True
    nt.links.new(ao_node.outputs["AO"], ao_contrast.inputs["Value"])

    # Pure Contact AO + subtle vertical bottom-grime factor for Unity UV1 _DetailAlbedoMap overlay
    ao_with_z = nt.nodes.new("ShaderNodeMath")
    ao_with_z.operation = 'MULTIPLY'
    nt.links.new(ao_contrast.outputs["Result"], ao_with_z.inputs[0])

    if ao_only_local:
        ao_with_z.inputs[1].default_value = 1.0
    else:
        z_ao_factor = nt.nodes.new("ShaderNodeMapRange")
        z_ao_factor.inputs["From Min"].default_value = 0.05
        z_ao_factor.inputs["From Max"].default_value = 1.45
        z_ao_factor.inputs["To Min"].default_value = 0.80
        z_ao_factor.inputs["To Max"].default_value = 1.00
        z_ao_factor.clamp = True
        nt.links.new(sep_pos.outputs["Z"], z_ao_factor.inputs["Value"])
        nt.links.new(z_ao_factor.outputs["Result"], ao_with_z.inputs[1])

    out_ao_reroute = nt.nodes.new("ShaderNodeMath")
    out_ao_reroute.name = "OUT_AO"
    out_ao_reroute.operation = 'MULTIPLY'
    out_ao_reroute.inputs[1].default_value = 1.0
    nt.links.new(ao_with_z.outputs["Value"], out_ao_reroute.inputs[0])

    # Preview shading (warm crevice multiply)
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


def apply_box_uvs(mesh, scale=1.0):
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

    apply_box_uvs(obj.data, scale=1.0)

    if smooth:
        for poly in obj.data.polygons:
            poly.use_smooth = True

    return obj


def create_decal_plate(name, center, width, height, thickness, rot_euler, mat):
    bm = bmesh.new()
    hw, hh, ht = width * 0.5, height * 0.5, thickness * 0.5
    v_f0 = bm.verts.new((-hw, -ht, -hh))
    v_f1 = bm.verts.new(( hw, -ht, -hh))
    v_f2 = bm.verts.new(( hw, -ht,  hh))
    v_f3 = bm.verts.new((-hw, -ht,  hh))
    v_b0 = bm.verts.new((-hw,  ht, -hh))
    v_b1 = bm.verts.new(( hw,  ht, -hh))
    v_b2 = bm.verts.new(( hw,  ht,  hh))
    v_b3 = bm.verts.new((-hw,  ht,  hh))

    f_front = bm.faces.new((v_f0, v_f1, v_f2, v_f3))
    bm.faces.new((v_b1, v_b0, v_b3, v_b2))
    bm.faces.new((v_f0, v_b0, v_b1, v_f1))
    bm.faces.new((v_f2, v_b2, v_b3, v_f3))
    bm.faces.new((v_f1, v_b1, v_b2, v_f2))
    bm.faces.new((v_b0, v_f0, v_f3, v_b3))

    uv_layer = bm.loops.layers.uv.new("UVMap")
    front_uvs = [(1.0, 0.0), (0.0, 0.0), (0.0, 1.0), (1.0, 1.0)]
    for face in bm.faces:
        if face == f_front:
            for loop, uv in zip(face.loops, front_uvs):
                loop[uv_layer].uv = uv
        else:
            for loop in face.loops:
                loop[uv_layer].uv = (0.02, 0.02)

    xf = Matrix.Translation(Vector(center)) @ Euler(rot_euler, 'XYZ').to_matrix().to_4x4()
    bmesh.ops.transform(bm, matrix=xf, verts=bm.verts)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.normal_update()

    mesh = bpy.data.meshes.new(name + "_Mesh")
    bm.to_mesh(mesh)
    bm.free()

    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.data.materials.append(mat)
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


def add_bolt(bm, center, radius=0.018, height=0.016, rot_euler=(0, 0, 0)):
    add_cyl(bm, center, radius, radius * 0.92, height, segs=6, rot_euler=rot_euler)


def add_pipe_segment(bm, p0, p1, radius, segs=12):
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


def add_pipe_polyline(bm, pts, radius, segs=12):
    for i in range(len(pts) - 1):
        add_pipe_segment(bm, pts[i], pts[i + 1], radius, segs=segs)
    for i in range(1, len(pts) - 1):
        bmesh.ops.create_icosphere(
            bm, subdivisions=2, radius=radius * 1.12,
            matrix=Matrix.Translation(Vector(pts[i])),
        )


def add_sloped_beam_y(bm, x_center, width_x, y0, y1, z0_bot, z0_top, z1_bot, z1_top):
    """Create a sloped hexahedral beam along Y with exact vertical end faces at y0 and y1."""
    x0 = x_center - width_x * 0.5
    x1 = x_center + width_x * 0.5
    v000 = bm.verts.new((x0, y0, z0_bot))
    v100 = bm.verts.new((x1, y0, z0_bot))
    v101 = bm.verts.new((x1, y0, z0_top))
    v001 = bm.verts.new((x0, y0, z0_top))
    v010 = bm.verts.new((x0, y1, z1_bot))
    v110 = bm.verts.new((x1, y1, z1_bot))
    v111 = bm.verts.new((x1, y1, z1_top))
    v011 = bm.verts.new((x0, y1, z1_top))
    bm.faces.new((v000, v100, v101, v001))  # y0 end
    bm.faces.new((v010, v011, v111, v110))  # y1 end
    bm.faces.new((v000, v001, v011, v010))  # -X side
    bm.faces.new((v100, v110, v111, v101))  # +X side
    bm.faces.new((v001, v101, v111, v011))  # top
    bm.faces.new((v000, v010, v110, v100))  # bottom


def bake_ao_atlas(bake_objs, source_mats):
    """
    Dual-UV PBR + Cycles Contact AO pipeline:
      - Smart-project & pack all structural/mechanical parts into one 1024x1024 UV1 atlas
      - Bake Cycles Contact AO + vertical bottom grime into trash_compactor_ao.png
      - Preserve per-material slots so Unity binds tileable 512px/m PBR materials on UV0
    """
    t0 = time.time()
    print(f"[TrashCompactor] Smart-UV packing {len(bake_objs)} parts into {BAKE_RES}x{BAKE_RES} AO atlas...")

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
        margin=0.0015,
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

    print("[TrashCompactor] Baking Cycles Contact AO + Vertical Grime Atlas (1024x1024)...")
    bpy.ops.object.bake(type='EMIT')

    ao_path = os.path.join(OUT_DIR, "trash_compactor_ao.png")
    img_ao.filepath_raw = ao_path
    img_ao.file_format = 'PNG'
    img_ao.save()

    # Restore Principled BSDF for Blender previews
    for mat in source_mats:
        nt = mat.node_tree
        out = nt.nodes.get("MatOutput")
        bsdf = nt.nodes.get("MainBSDF")
        if out is not None and bsdf is not None:
            nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])

    print(f"[TrashCompactor] Baked Contact AO atlas in {time.time() - t0:.1f}s -> {ao_path}")


def render_preview(cam_loc, target_loc, out_path):
    scene = bpy.context.scene
    scene.render.engine = 'BLENDER_EEVEE'
    scene.render.resolution_x = 1280
    scene.render.resolution_y = 820
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = 'PNG'
    scene.render.filepath = out_path

    if scene.world is None:
        scene.world = bpy.data.worlds.new("PreviewWorld")
    scene.world.use_nodes = True
    bg = next((n for n in scene.world.node_tree.nodes if n.type == 'BACKGROUND'), None)
    if bg:
        bg.inputs[0].default_value = (0.14, 0.22, 0.30, 1.0)
        bg.inputs[1].default_value = 0.95

    cam_data = bpy.data.cameras.new("PreviewCam")
    cam_data.lens = 38.0
    cam_obj = bpy.data.objects.new("PreviewCam", cam_data)
    bpy.context.collection.objects.link(cam_obj)
    cam_obj.location = Vector(cam_loc)
    direction = Vector(target_loc) - cam_obj.location
    cam_obj.rotation_euler = direction.to_track_quat('-Z', 'Y').to_euler()
    scene.camera = cam_obj

    bpy.ops.render.render(write_still=True)

    bpy.data.objects.remove(cam_obj, do_unlink=True)
    bpy.data.cameras.remove(cam_data, do_unlink=True)


def build_trash_compactor():
    clear_scene()

    # =========================================================================
    # Materials (per-slot preserved for Unity UV0 tileable PBR + UV1 Contact AO)
    # =========================================================================
    mat_iron = make_stylized_bake_mat("Mat_CastIron", (0.20, 0.22, 0.25), metallic=0.72, roughness=0.48, style="cast_iron")
    mat_steel = make_stylized_bake_mat("Mat_WeatheredSteel", (0.46, 0.49, 0.53), metallic=0.80, roughness=0.38, style="metal")
    mat_hull = make_stylized_bake_mat("Mat_CompactorHull", (0.21, 0.38, 0.34), metallic=0.18, roughness=0.44, style="metal")
    mat_hydraulic = make_stylized_bake_mat("Mat_HydraulicRed", (0.62, 0.17, 0.12), metallic=0.14, roughness=0.40, style="metal")
    mat_chrome = make_stylized_bake_mat("Mat_ChromeRod", (0.76, 0.79, 0.83), metallic=0.92, roughness=0.20, style="machined", ao_only_local=True)
    mat_ram_iron = make_stylized_bake_mat("Mat_RamIron", (0.22, 0.24, 0.27), metallic=0.75, roughness=0.44, style="cast_iron", ao_only_local=True)
    mat_wood = make_stylized_bake_mat("Mat_WoodTrim", (0.49, 0.33, 0.19), metallic=0.00, roughness=0.84, style="wood")
    mat_hazard = make_stylized_bake_mat("Mat_HazardYellow", (0.86, 0.64, 0.12), metallic=0.08, roughness=0.46, style="hazard")
    mat_rubber = make_stylized_bake_mat("Mat_RubberBelt", (0.12, 0.13, 0.14), metallic=0.00, roughness=0.82, style="rubber")
    mat_dark = make_stylized_bake_mat("Mat_DarkPanel", (0.14, 0.16, 0.19), metallic=0.22, roughness=0.44, style="metal")
    mat_brass = make_stylized_bake_mat("Mat_Brass", (0.80, 0.62, 0.24), metallic=0.90, roughness=0.28, style="machined")
    mat_dial = make_stylized_bake_mat("Mat_InstrumentDial", (0.86, 0.83, 0.74), metallic=0.00, roughness=0.24, style="dial")
    mat_paint_red = make_stylized_bake_mat("Mat_InstrumentRed", (0.72, 0.16, 0.13), metallic=0.10, roughness=0.38, style="metal", ao_only_local=True)
    mat_paint_green = make_stylized_bake_mat("Mat_InstrumentGreen", (0.18, 0.54, 0.24), metallic=0.10, roughness=0.40, style="metal", ao_only_local=True)
    mat_paint_yellow = make_stylized_bake_mat("Mat_InstrumentYellow", (0.86, 0.66, 0.12), metallic=0.10, roughness=0.44, style="metal")

    source_bake_mats = [
        mat_iron, mat_steel, mat_hull, mat_hydraulic, mat_chrome, mat_ram_iron,
        mat_wood, mat_hazard, mat_rubber, mat_dark, mat_brass,
        mat_dial, mat_paint_red, mat_paint_green, mat_paint_yellow,
    ]

    # Dynamic / unbaked materials (excluded from AO atlas so toggling/scaling stays artifact-free)
    mat_trash_pile = make_simple_mat("Mat_TrashPile", (0.40, 0.34, 0.26), metallic=0.06, roughness=0.82)
    mat_trash_cube = make_simple_mat("Mat_TrashCube", (0.48, 0.43, 0.34), metallic=0.12, roughness=0.72)
    mat_cube_strap = make_simple_mat("Mat_CubeStrap", (0.24, 0.26, 0.28), metallic=0.72, roughness=0.46)
    mat_warn_hv = make_simple_mat("Mat_WarningHV", (0.85, 0.68, 0.14), metallic=0.2, roughness=0.55)
    mat_warn_hot = make_simple_mat("Mat_WarningHot", (0.84, 0.52, 0.12), metallic=0.2, roughness=0.55)
    mat_led = make_simple_mat("Mat_StatusLed", (0.14, 0.96, 0.62), metallic=0.05, roughness=0.20,
                              emission=(0.14, 0.96, 0.62), emission_strength=1.2)
    mat_progress = make_simple_mat("Mat_ProgressBar", (0.14, 0.88, 0.96), metallic=0.08, roughness=0.22,
                                   emission=(0.12, 0.78, 0.88), emission_strength=1.4)
    mat_red = make_simple_mat("Mat_RedTerminal", (0.84, 0.18, 0.15), metallic=0.38, roughness=0.38)
    mat_blue = make_simple_mat("Mat_BlueTerminal", (0.16, 0.44, 0.88), metallic=0.38, roughness=0.38)

    bake_objs = []
    instrument_rigs = []
    unbaked_mat_names = {"Mat_StatusLed", "Mat_ProgressBar", "Mat_RedTerminal", "Mat_BlueTerminal"}
    part_mat_remap = {
        "Mat_PartHull": mat_hull,
        "Mat_PartIron": mat_iron,
        "Mat_PartSteel": mat_steel,
        "Mat_PartDark": mat_dark,
        "Mat_PartBrass": mat_brass,
        "Mat_PartRubber": mat_rubber,
        "Mat_PartDial": mat_dial,
        "Mat_PartRed": mat_paint_red,
        "Mat_PartGreen": mat_paint_green,
        "Mat_PartYellow": mat_paint_yellow,
        "Mat_StatusLed": mat_led,
        "Mat_ProgressBar": mat_progress,
        "Mat_RedTerminal": mat_red,
        "Mat_BlueTerminal": mat_blue,
    }

    # =========================================================================
    # 1. 2x3 Riveted I-Beam Skid Base (2.64m W x 4.10m D) & Cable Clearance
    #    Footpads flush on Z = 0.00m; under-skid channel Z in [0.00, 0.14]
    # =========================================================================
    bm_skid = bmesh.new()
    # 6 Heavy Cast-Iron Floor Footpads (Z: 0.00 .. 0.14) leaving full center & lateral cable passages
    for fx in (-1.16, 1.16):
        for fy in (-1.88, 0.0, 1.88):
            add_box(bm_skid, (fx, fy, 0.025), (0.32, 0.32, 0.05))
            add_box(bm_skid, (fx, fy, 0.095), (0.22, 0.22, 0.09))
            for bx in (fx - 0.11, fx + 0.11):
                for by in (fy - 0.11, fy + 0.11):
                    add_bolt(bm_skid, (bx, by, 0.058), radius=0.016, height=0.014)

    # Longitudinal Side I-Beams (X = +-1.22, Y: -2.02 .. +2.02, Z: 0.14 .. 0.26)
    for sx in (-1.22, 1.22):
        # Web
        add_box(bm_skid, (sx, 0.0, 0.20), (0.06, 4.04, 0.12))
        # Bottom & top flanges
        add_box(bm_skid, (sx, 0.0, 0.148), (0.18, 4.08, 0.024))
        add_box(bm_skid, (sx, 0.0, 0.252), (0.18, 4.08, 0.024))
        # Outer web rivets
        for ry in (-1.75, -1.25, -0.75, -0.25, 0.25, 0.75, 1.25, 1.75):
            add_bolt(bm_skid, (sx + (0.095 if sx > 0 else -0.095), ry, 0.20),
                     radius=0.015, height=0.014, rot_euler=(0.0, math.pi * 0.5, 0.0))

    # Transverse Cross-Beams (Y = -1.96, -1.00, +0.15, +1.05, +1.96, Z: 0.14 .. 0.26)
    for cy in (-1.96, -1.00, 0.15, 1.05, 1.96):
        add_box(bm_skid, (0.0, cy, 0.20), (2.36, 0.12, 0.12))

    # Corner tie-down gussets & bolts on front/rear skid aprons
    for sy in (-2.04, 2.04):
        for bx in (-0.95, -0.55, 0.55, 0.95):
            add_bolt(bm_skid, (bx, sy + (-0.008 if sy < 0 else 0.008), 0.20),
                     radius=0.016, height=0.014, rot_euler=(math.pi * 0.5, 0.0, 0.0))

    bake_objs.append(create_mesh_obj("Compactor_SkidBase", bm_skid, mat_iron, smooth=False, bevel_width=0.008))

    # Stepped Upper Steel Deck Plate (Z: 0.22 .. 0.28, matches conveyor_portal footplate Z=0.28!)
    bm_deck = bmesh.new()
    add_box(bm_deck, (0.0, 0.0, 0.25), (2.56, 4.04, 0.06))
    # Spliced steel seam ribs & deck rivets
    for sy in (-1.12, 1.12):
        add_box(bm_deck, (0.0, sy, 0.284), (2.46, 0.055, 0.010))
        for rx in (-1.00, -0.50, 0.0, 0.50, 1.00):
            add_bolt(bm_deck, (rx, sy, 0.292), radius=0.013, height=0.009)
    bake_objs.append(create_mesh_obj("Compactor_DeckPlate", bm_deck, mat_steel, smooth=False, bevel_width=0.007))

    # Raft Driftwood Maintenance Catwalk Planks along Operator Right Side (-X Blender = +X Unity)
    bm_wood = bmesh.new()
    for p in range(3):
        px = -0.90 - p * 0.125
        add_box(bm_wood, (px, -0.45, 0.298), (0.108, 2.72, 0.036))
    # Short rear service tread planks on +X side
    for p in range(2):
        px = 0.96 + p * 0.125
        add_box(bm_wood, (px, -1.45, 0.298), (0.108, 0.96, 0.036))
    bake_objs.append(create_mesh_obj("Compactor_WoodWalkway", bm_wood, mat_wood, smooth=False, bevel_width=0.005))

    # Front & Rear Black/Yellow Hazard Trim Bands on Skid Apron
    bm_haz_base = bmesh.new()
    for sy in (-2.03, 2.03):
        add_box(bm_haz_base, (-0.82, sy, 0.24), (0.78, 0.028, 0.072))
        add_box(bm_haz_base, ( 0.82, sy, 0.24), (0.78, 0.028, 0.072))
    bake_objs.append(create_mesh_obj("Compactor_BaseHazardTrim", bm_haz_base, mat_hazard, smooth=False, bevel_width=0.004))

    # =========================================================================
    # 2. Standardized Rear Conveyor Inlet (+Y) & Front Conveyor Outlet (-Y)
    #    Uses common_parts/conveyor_portal.blend aligned to Unity Z = -2.25 / +2.25
    # =========================================================================
    # Rear Inlet Portal: local +X -> world +Y, outer mouth at Y = +2.236 (bolt heads <= +2.249m)
    bake_objs.extend(append_common_part(
        "conveyor_portal.blend",
        "Compactor_Inlet",
        location=(0.0, 1.876, 0.0),
        rotation_euler=(0.0, 0.0, math.pi * 0.5),
        material_remap=part_mat_remap,
        fallback_mat=mat_steel,
    ))

    # Front Outlet Portal: local +X -> world -Y, outer mouth at Y = -2.236 (bolt heads >= -2.249m)
    bake_objs.extend(append_common_part(
        "conveyor_portal.blend",
        "Compactor_Outlet",
        location=(0.0, -1.876, 0.0),
        rotation_euler=(0.0, 0.0, -math.pi * 0.5),
        material_remap=part_mat_remap,
        fallback_mat=mat_steel,
    ))

    # Rear Sloped Inlet Feed Chute (connects inlet portal Y=1.876 cleanly into rear chamber wall Y=1.02)
    bm_inlet = bmesh.new()
    y_in_back = 1.876
    y_in_front = 1.02
    z_in_back = CONVEYOR_SURFACE_Z  # 0.65m flush with portal rollers
    z_in_front = 0.86               # gentle upward ramp into rear hopper throat
    pan_t = 0.055
    wall_h = 0.46

    add_sloped_beam_y(bm_inlet, 0.0, CONVEYOR_OUTER_W - 0.02, y_in_front, y_in_back,
                      z_in_front - pan_t, z_in_front, z_in_back - pan_t, z_in_back)
    for sx_w in (-0.35, 0.35):
        add_sloped_beam_y(bm_inlet, sx_w, 0.056, y_in_front, y_in_back,
                          z_in_front - pan_t, z_in_front + wall_h, z_in_back - pan_t, z_in_back + wall_h)
        # Top folded lip rail
        add_sloped_beam_y(bm_inlet, sx_w + (-0.012 if sx_w < 0 else 0.012), 0.078, y_in_front, y_in_back,
                          z_in_front + wall_h - 0.014, z_in_front + wall_h + 0.026,
                          z_in_back + wall_h - 0.014, z_in_back + wall_h + 0.026)

    # Support stanchions under inlet chute down to deck Z=0.28
    for sy_l in (1.28, 1.68):
        t = (sy_l - y_in_front) / (y_in_back - y_in_front)
        z_under = (z_in_front + t * (z_in_back - z_in_front)) - pan_t
        lh = z_under - DECK_TOP_Z
        for sx_l in (-0.31, 0.31):
            add_box(bm_inlet, (sx_l, sy_l, DECK_TOP_Z + lh * 0.5), (0.085, 0.095, lh + 0.01))
            add_box(bm_inlet, (sx_l, sy_l, DECK_TOP_Z + 0.015), (0.15, 0.16, 0.03))

    bake_objs.append(create_mesh_obj("Compactor_InletChute", bm_inlet, mat_steel, smooth=False, bevel_width=0.006))

    # Rear Inlet Rollers (resting flush at Z = 0.65m inside portal & ramp)
    bm_in_rol = bmesh.new()
    for ry in (1.96, 2.08, 2.19):
        add_cyl(bm_in_rol, (0.0, ry, CONVEYOR_SURFACE_Z - 0.032), 0.032, 0.032, CONVEYOR_INNER_W - 0.03,
                segs=14, rot_euler=(0.0, math.pi * 0.5, 0.0))
    for i in range(4):
        t = (i + 0.5) / 4.0
        ry = y_in_front + t * (y_in_back - y_in_front)
        rz = z_in_front + t * (z_in_back - z_in_front) + 0.014
        add_box(bm_in_rol, (0.0, ry, rz), (CONVEYOR_INNER_W - 0.04, 0.036, 0.024))
    bake_objs.append(create_mesh_obj("Compactor_InletRollers", bm_in_rol, mat_steel, smooth=True))

    # =========================================================================
    # 3. Heavy Compaction Chamber, Side Protective Grilles & Flared Top Hopper
    #    Chamber footprint: X in [-0.96, +0.96], Y in [-1.00, +1.05], Z in [0.28, 1.62]
    # =========================================================================
    bm_chamber = bmesh.new()
    # Solid lower chamber floor & sub-structure (Z: 0.28 .. 0.68)
    add_box(bm_chamber, (0.0, 0.025, 0.48), (1.92, 2.05, 0.40))

    # Rear solid wall (Y = +0.97, Z: 0.68 .. 1.60) with opening for inlet chute (X in [-0.34, +0.34], Z: 0.86..1.34)
    add_box(bm_chamber, (-0.65, 0.97, 1.14), (0.62, 0.16, 0.92))
    add_box(bm_chamber, ( 0.65, 0.97, 1.14), (0.62, 0.16, 0.92))
    add_box(bm_chamber, ( 0.00, 0.97, 0.77), (0.68, 0.16, 0.18))
    add_box(bm_chamber, ( 0.00, 0.97, 1.48), (0.68, 0.16, 0.24))

    # Front wall (Y = -0.92, Z: 0.68 .. 1.60) with wide discharge archway (X in [-0.56, +0.56], Z: 0.65..1.36)
    add_box(bm_chamber, (-0.76, -0.92, 1.14), (0.40, 0.16, 0.92))
    add_box(bm_chamber, ( 0.76, -0.92, 1.14), (0.40, 0.16, 0.92))
    add_box(bm_chamber, ( 0.00, -0.92, 1.49), (1.16, 0.16, 0.26))

    # Left & Right chamber walls with recessed observation window openings (Y in [-0.56, +0.52], Z in [0.90, 1.42])
    for sx in (-0.88, 0.88):
        # Lower side wall (Z: 0.68 .. 0.90)
        add_box(bm_chamber, (sx, 0.025, 0.79), (0.16, 2.05, 0.22))
        # Upper side header (Z: 1.42 .. 1.62)
        add_box(bm_chamber, (sx, 0.025, 1.52), (0.16, 2.05, 0.20))
        # Front & rear side pilasters flanking the window
        add_box(bm_chamber, (sx, -0.78, 1.16), (0.16, 0.44, 0.52))
        add_box(bm_chamber, (sx,  0.79, 1.16), (0.16, 0.52, 0.52))

    # External vertical structural stiffener ribs & chunky rivets on chamber walls
    for ry in (-0.90, -0.56, 0.52, 0.92):
        for sx, sgn in ((-0.975, -1.0), (0.975, 1.0)):
            add_box(bm_chamber, (sx, ry, 0.95), (0.045, 0.085, 1.32))
            for bz in (0.42, 0.76, 1.12, 1.48):
                add_bolt(bm_chamber, (sx + sgn * 0.030, ry, bz), radius=0.015, height=0.014,
                         rot_euler=(0.0, math.pi * 0.5, 0.0))

    # Horizontal bolted splice strap bands along lower & upper chamber exterior
    for sx in (-0.968, 0.968):
        add_box(bm_chamber, (sx, 0.025, 0.78), (0.026, 2.04, 0.072))
        add_box(bm_chamber, (sx, 0.025, 1.52), (0.026, 2.04, 0.072))

    # High-Mounted Wide-Mouth Flared Steel Trash Hopper (Z: 1.60 .. 2.04)
    # Rear sloped hopper backplate (tilted outward toward +Y to catch dropped trash)
    add_box(bm_chamber, (0.0, 1.16, 1.82), (1.94, 0.07, 0.48), rot_euler=(math.radians(22.0), 0.0, 0.0))
    # Front hopper lip wall (tilted slightly forward toward -Y)
    add_box(bm_chamber, (0.0, -1.04, 1.80), (1.94, 0.07, 0.44), rot_euler=(math.radians(-16.0), 0.0, 0.0))
    # Left & right flared hopper side wings
    add_box(bm_chamber, (-1.00, 0.06, 1.82), (0.07, 2.26, 0.46), rot_euler=(0.0, math.radians(-14.0), 0.0))
    add_box(bm_chamber, ( 1.00, 0.06, 1.82), (0.07, 2.26, 0.46), rot_euler=(0.0, math.radians( 14.0), 0.0))
    # Heavy folded top hopper collar rim
    add_box(bm_chamber, (0.0,  1.25, 2.04), (2.14, 0.09, 0.045))
    add_box(bm_chamber, (0.0, -1.10, 2.01), (2.14, 0.09, 0.045))
    add_box(bm_chamber, (-1.06, 0.075, 2.025), (0.09, 2.38, 0.045))
    add_box(bm_chamber, ( 1.06, 0.075, 2.025), (0.09, 2.38, 0.045))

    bake_objs.append(create_mesh_obj("Compactor_ChamberHull", bm_chamber, mat_hull, smooth=False, bevel_width=0.008))

    # Side Protective Grilles, Observation Frame & Front Discharge Arch Frame (Mat_WeatheredSteel)
    bm_grille = bmesh.new()
    for sx, sgn in ((-0.94, -1.0), (0.94, 1.0)):
        # Window surround frame
        add_box(bm_grille, (sx, -0.02, 0.90), (0.06, 1.12, 0.045))
        add_box(bm_grille, (sx, -0.02, 1.42), (0.06, 1.12, 0.045))
        add_box(bm_grille, (sx, -0.56, 1.16), (0.06, 0.045, 0.56))
        add_box(bm_grille, (sx,  0.52, 1.16), (0.06, 0.045, 0.56))
        # 7 vertical heavy protective steel bars + 1 horizontal cross-tie
        for k in range(7):
            by = -0.44 + k * 0.14
            add_cyl(bm_grille, (sx, by, 1.16), 0.014, 0.014, 0.50, segs=10)
        add_box(bm_grille, (sx + sgn * 0.012, -0.02, 1.16), (0.018, 1.06, 0.032))

    # Front discharge archway steel frame & sliding gate guide tracks
    add_box(bm_grille, (-0.58, -1.005, 1.01), (0.065, 0.055, 0.74))
    add_box(bm_grille, ( 0.58, -1.005, 1.01), (0.065, 0.055, 0.74))
    add_box(bm_grille, ( 0.00, -1.005, 1.37), (1.22, 0.065, 0.065))

    bake_objs.append(create_mesh_obj("Compactor_ProtectiveGrilles", bm_grille, mat_steel, smooth=False, bevel_width=0.004))

    # Hazard Warning Trim on Hopper Front/Rear Lip & Discharge Arch Lintel
    bm_haz_top = bmesh.new()
    add_box(bm_haz_top, (0.0, -1.11, 2.01), (2.16, 0.030, 0.058))
    add_box(bm_haz_top, (0.0,  1.26, 2.04), (2.16, 0.030, 0.058))
    add_box(bm_haz_top, (0.0, -1.032, 1.37), (1.20, 0.020, 0.058))
    bake_objs.append(create_mesh_obj("Compactor_HopperHazard", bm_haz_top, mat_hazard, smooth=False, bevel_width=0.003))

    # Recessed Dark Progress Bar Bezel on Front Upper Chamber Wall (Y = -1.015, Z = 1.56)
    bm_prog_bezel = bmesh.new()
    add_box(bm_prog_bezel, (0.0, -1.010, 1.56), (1.76, 0.055, 0.145))
    add_box(bm_prog_bezel, (0.0, -1.038, 1.622), (1.76, 0.025, 0.024))
    add_box(bm_prog_bezel, (0.0, -1.038, 1.498), (1.76, 0.025, 0.024))
    add_box(bm_prog_bezel, (-0.868, -1.038, 1.56), (0.026, 0.025, 0.145))
    add_box(bm_prog_bezel, ( 0.868, -1.038, 1.56), (0.026, 0.025, 0.145))
    for bx in (-0.80, -0.40, 0.0, 0.40, 0.80):
        add_bolt(bm_prog_bezel, (bx, -1.052, 1.622), radius=0.008, height=0.008, rot_euler=(math.pi * 0.5, 0.0, 0.0))
        add_bolt(bm_prog_bezel, (bx, -1.052, 1.498), radius=0.008, height=0.008, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    bake_objs.append(create_mesh_obj("Compactor_ProgressBezel", bm_prog_bezel, mat_dark, smooth=False, bevel_width=0.003))

    # Dynamic Progress Bar (1.00m wide centered at (0, -1.038, 1.56); scaled X in [0.02, 1.60] in Unity)
    bm_prog = bmesh.new()
    add_box(bm_prog, (0.0, -1.038, 1.56), (1.00, 0.024, 0.076))
    create_mesh_obj("Compactor_ProgressBar", bm_prog, mat_progress, smooth=False)

    # =========================================================================
    # 4. Heavy Twin-Column Overhead Hydraulic Gantry & Twin Hydraulic Cylinders
    #    Centered at Y = +0.12 (right over the compaction chamber!)
    # =========================================================================
    gantry_y = 0.12
    bm_gantry = bmesh.new()
    for sx, sgn in ((-1.08, -1.0), (1.08, 1.0)):
        # Main vertical H-beam column from deck Z=0.28 up to Z=2.66
        add_box(bm_gantry, (sx, gantry_y, 1.47), (0.08, 0.28, 2.38))
        add_box(bm_gantry, (sx - 0.085, gantry_y, 1.47), (0.036, 0.34, 2.38))
        add_box(bm_gantry, (sx + 0.085, gantry_y, 1.47), (0.036, 0.34, 2.38))
        # Base bolted footplate on deck Z=0.28
        add_box(bm_gantry, (sx, gantry_y, 0.305), (0.28, 0.44, 0.05))
        for by in (gantry_y - 0.16, gantry_y + 0.16):
            add_bolt(bm_gantry, (sx + sgn * 0.09, by, 0.34), radius=0.018, height=0.016)
        # Diagonal knee brace up to overhead cross-beam
        add_box(bm_gantry, (sx - sgn * 0.22, gantry_y, 2.28), (0.36, 0.18, 0.09),
                rot_euler=(0.0, sgn * math.radians(38.0), 0.0))

    # Massive Overhead Cross-Beam (X: -1.24 .. +1.24, Z: 2.42 .. 2.72)
    add_box(bm_gantry, (0.0, gantry_y, 2.57), (2.48, 0.42, 0.28))
    add_box(bm_gantry, (0.0, gantry_y, 2.72), (2.54, 0.48, 0.045))
    add_box(bm_gantry, (0.0, gantry_y, 2.42), (2.54, 0.48, 0.045))
    for bx in (-1.08, -0.60, 0.0, 0.60, 1.08):
        for sy_b in (gantry_y - 0.22, gantry_y + 0.22):
            add_bolt(bm_gantry, (bx, sy_b, 2.57), radius=0.020, height=0.018,
                     rot_euler=(math.pi * 0.5, 0.0, 0.0))

    bake_objs.append(create_mesh_obj("Compactor_GantryFrame", bm_gantry, mat_iron, smooth=False, bevel_width=0.008))

    # Gantry Cross-Beam Hazard Trim
    bm_gan_haz = bmesh.new()
    add_box(bm_gan_haz, (0.0, gantry_y - 0.215, 2.57), (2.06, 0.024, 0.16))
    add_box(bm_gan_haz, (0.0, gantry_y + 0.215, 2.57), (2.06, 0.024, 0.16))
    bake_objs.append(create_mesh_obj("Compactor_GantryHazard", bm_gan_haz, mat_hazard, smooth=False, bevel_width=0.003))

    # Twin Heavy Industrial Red Hydraulic Cylinder Barrels (X = +-0.42, Y = 0.12, Z: 2.02 .. 2.86)
    bm_hyd = bmesh.new()
    for cx in (-0.42, 0.42):
        # Main cylinder barrel
        add_cyl(bm_hyd, (cx, gantry_y, 2.46), 0.135, 0.135, 0.78, segs=24)
        # Top bolted end-cap & bottom gland flange
        add_cyl(bm_hyd, (cx, gantry_y, 2.86), 0.158, 0.152, 0.06, segs=24)
        add_cyl(bm_hyd, (cx, gantry_y, 2.05), 0.158, 0.158, 0.06, segs=24)
        # 4 external tie-rods around each hydraulic cylinder
        for k in range(4):
            a = math.radians(45.0 + k * 90.0)
            tx = cx + math.cos(a) * 0.145
            ty = gantry_y + math.sin(a) * 0.145
            add_cyl(bm_hyd, (tx, ty, 2.46), 0.013, 0.013, 0.84, segs=8)
    bake_objs.append(create_mesh_obj("Compactor_HydraulicCylinders", bm_hyd, mat_hydraulic, smooth=True, bevel_width=0.003))

    # Brass Hydraulic Fittings & High-Pressure Steel Piping to Rear-Left Power Pack
    bm_pipes = bmesh.new()
    for cx in (-0.42, 0.42):
        add_cyl(bm_pipes, (cx, gantry_y + 0.14, 2.74), 0.024, 0.024, 0.06, segs=8, rot_euler=(math.pi * 0.5, 0.0, 0.0))
        add_cyl(bm_pipes, (cx, gantry_y + 0.14, 2.16), 0.024, 0.024, 0.06, segs=8, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    # Supply & return manifold pipes running from cylinders -> +X gantry column -> hydraulic tank
    add_pipe_polyline(bm_pipes, [
        (-0.42, gantry_y + 0.17, 2.74), (0.42, gantry_y + 0.17, 2.74),
        (0.96, gantry_y + 0.17, 2.74), (0.96, gantry_y + 0.17, 1.18),
        (0.86, 1.24, 1.18), (0.86, 1.24, 0.92),
    ], 0.022, segs=12)
    add_pipe_polyline(bm_pipes, [
        (-0.42, gantry_y + 0.17, 2.16), (0.42, gantry_y + 0.17, 2.16),
        (1.02, gantry_y + 0.17, 2.16), (1.02, gantry_y + 0.17, 1.08),
        (0.94, 1.24, 1.08), (0.94, 1.24, 0.92),
    ], 0.020, segs=12)
    bake_objs.append(create_mesh_obj("Compactor_HydraulicPipes", bm_pipes, mat_brass, smooth=True))

    # =========================================================================
    # 5. Rear-Left Hydraulic Power Pack (+X, +Y) Reusing electric_motor.blend
    # =========================================================================
    hp_x, hp_y = 0.86, 1.44
    bm_hpack = bmesh.new()
    # Ribbed steel hydraulic oil reservoir tank (Z: 0.28 .. 0.90)
    add_box(bm_hpack, (hp_x, hp_y, 0.59), (0.58, 0.66, 0.62))
    # Cooling fins along outer +X side of oil tank
    for fi in range(6):
        fy = hp_y - 0.25 + fi * 0.10
        add_box(bm_hpack, (hp_x + 0.305, fy, 0.59), (0.036, 0.022, 0.52))
    # Top mounting plate & filler breather cap
    add_box(bm_hpack, (hp_x, hp_y, 0.915), (0.62, 0.70, 0.03))
    add_cyl(bm_hpack, (hp_x + 0.18, hp_y - 0.24, 0.96), 0.045, 0.045, 0.06, segs=14)
    bake_objs.append(create_mesh_obj("Compactor_HydraulicTank", bm_hpack, mat_dark, smooth=False, bevel_width=0.006))

    # Reusable TEFC Electric Motor seated atop hydraulic tank (feet at Z=-0.26*0.68=-0.177 -> center Z=0.93+0.177=1.107)
    bake_objs.extend(append_common_part(
        "electric_motor.blend",
        "Compactor_HydMotor",
        location=(hp_x - 0.04, hp_y + 0.04, 1.107),
        rotation_euler=(0.0, 0.0, math.pi),
        scale=(0.68, 0.68, 0.68),
        material_remap=part_mat_remap,
        fallback_mat=mat_hull,
        distort=0.25,
        seed=501,
        pin_plane="bottom",
    ))

    # Analog Hydraulic Pressure Gauge mounted on front-facing side of oil tank
    bake_objs.extend(append_common_part(
        "gauge_round_analog.blend",
        "Compactor_HydGauge",
        location=(hp_x, hp_y - 0.34, 0.78),
        rotation_euler=(0.0, 0.0, 0.0),
        scale=(0.95, 0.95, 0.95),
        material_remap=part_mat_remap,
        fallback_mat=mat_brass,
        distort=0.35,
        seed=502,
        pin_plane="back",
        rig_out=instrument_rigs,
    ))

    # =========================================================================
    # 6. Independent Reciprocating Hydraulic Press Ram (Compactor_PressRam & Rods)
    #    Rest position bottom at Z = 1.66m; full 0.42m stroke reaches Z = 1.24m
    # =========================================================================
    bm_ram = bmesh.new()
    # Heavy thick steel compression platen (X: -0.76..+0.76, Y: -0.74..+0.82, Z: 1.66..1.80)
    add_box(bm_ram, (0.0, 0.04, 1.73), (1.52, 1.56, 0.14))
    # Cross-ribbed heavy structural reinforcement web on top of platen
    for rx in (-0.56, 0.0, 0.56):
        add_box(bm_ram, (rx, 0.04, 1.84), (0.08, 1.48, 0.10))
    for ry in (-0.52, 0.12, 0.64):
        add_box(bm_ram, (0.0, ry, 1.84), (1.46, 0.08, 0.10))
    # Twin heavy bolted clevis bosses where chrome rods attach
    for cx in (-0.42, 0.42):
        add_cyl(bm_ram, (cx, gantry_y, 1.86), 0.115, 0.125, 0.12, segs=18)
        for k in range(6):
            a = math.radians(k * 60.0)
            add_bolt(bm_ram, (cx + math.cos(a) * 0.09, gantry_y + math.sin(a) * 0.09, 1.925),
                     radius=0.012, height=0.012)
    # Bottom textured waffle crusher teeth on underside of platen
    for tx in (-0.50, -0.25, 0.0, 0.25, 0.50):
        add_box(bm_ram, (tx, 0.04, 1.648), (0.08, 1.40, 0.024))
    bake_objs.append(create_mesh_obj("Compactor_PressRam", bm_ram, mat_ram_iron, smooth=False, bevel_width=0.006))

    # Twin Polished Chrome Hydraulic Piston Rods (Z: 1.88 .. 2.48 -> stay inside barrels across full 0.42m stroke!)
    bm_rods = bmesh.new()
    for cx in (-0.42, 0.42):
        add_cyl(bm_rods, (cx, gantry_y, 2.18), 0.068, 0.068, 0.62, segs=20)
    bake_objs.append(create_mesh_obj("Compactor_PressRods", bm_rods, mat_chrome, smooth=True))

    # =========================================================================
    # 7. Dynamic Hopper Trash Fill Layer (Compactor_HopperFill, UNBAKED)
    #    Bottom at Z = 0.70m, nominal height 1.00m (Unity scales Y in [0.05, 0.65] from pivot Y=0.70)
    # =========================================================================
    bm_trash = bmesh.new()
    rng = random.Random(29047)
    # Base compacted scrap bed (Z: 0.70 .. 1.48)
    add_box(bm_trash, (0.0, 0.04, 1.09), (1.42, 1.46, 0.78))
    # Sculpted irregular upper scrap/plank/bottle/metal chunks (Z: 1.40 .. 1.70)
    for _ in range(18):
        tx = rng.uniform(-0.56, 0.56)
        ty = rng.uniform(-0.56, 0.64)
        sx = rng.uniform(0.18, 0.38)
        sy = rng.uniform(0.18, 0.36)
        sz = rng.uniform(0.14, 0.26)
        tz = 1.56 - sz * 0.25 + rng.uniform(-0.04, 0.08)
        rot = (rng.uniform(-0.22, 0.22), rng.uniform(-0.22, 0.22), rng.uniform(0.0, math.pi))
        add_box(bm_trash, (tx, ty, tz), (sx, sy, sz), rot_euler=rot)
    create_mesh_obj("Compactor_HopperFill", bm_trash, mat_trash_pile, smooth=False, bevel_width=0.008)

    # =========================================================================
    # 8. Front Finished-Cube Discharge Platform, Roller Bed & 4 Stackable Cubes
    #    Y in [-1.885, -1.00], roller top flush at Z = 0.65m
    # =========================================================================
    bm_outbed = bmesh.new()
    # Heavy steel discharge bed frame
    add_box(bm_outbed, (0.0, -1.44, 0.555), (1.16, 0.90, 0.065))
    # Side guide rails flaring cleanly from chamber discharge archway (X=+-0.58) to outlet portal (X=+-0.35)
    for sgn in (-1.0, 1.0):
        add_box(bm_outbed, (sgn * 0.55, -1.36, 0.68), (0.065, 0.74, 0.18))
        # Tapered guide cheek toward outlet portal
        add_box(bm_outbed, (sgn * 0.44, -1.78, 0.68), (0.055, 0.26, 0.16),
                rot_euler=(0.0, 0.0, -sgn * math.radians(32.0)))
    # 4 sturdy support stanchions down to deck Z=0.28
    for lx in (-0.48, 0.48):
        for ly in (-1.14, -1.70):
            add_box(bm_outbed, (lx, ly, 0.405), (0.09, 0.09, 0.25))
            add_box(bm_outbed, (lx, ly, 0.295), (0.16, 0.16, 0.03))
    bake_objs.append(create_mesh_obj("Compactor_OutputPlatform", bm_outbed, mat_steel, smooth=False, bevel_width=0.006))

    # Discharge Bed Rollers (top flush at Z = 0.65m)
    bm_out_rol = bmesh.new()
    for i in range(6):
        ry = -1.08 - i * 0.155
        add_cyl(bm_out_rol, (0.0, ry, CONVEYOR_SURFACE_Z - 0.032), 0.032, 0.032, 0.98,
                segs=14, rot_euler=(0.0, math.pi * 0.5, 0.0))
    for ry in (-1.96, -2.08, -2.19):
        add_cyl(bm_out_rol, (0.0, ry, CONVEYOR_SURFACE_Z - 0.032), 0.032, 0.032, CONVEYOR_INNER_W - 0.03,
                segs=14, rot_euler=(0.0, math.pi * 0.5, 0.0))
    bake_objs.append(create_mesh_obj("Compactor_OutputRollers", bm_out_rol, mat_steel, smooth=True))

    # 4 Independent Compressed Trash Cubes (Compactor_OutputCube_0..3, UNBAKED)
    # 2x2 stacked grid on discharge bed: bottom row resting on Z=0.65, top row on Z=0.99
    cube_centers = [
        ( 0.24, -1.44, 0.82),  # Unity (-0.24, 0.82, +1.44)
        (-0.24, -1.44, 0.82),  # Unity (+0.24, 0.82, +1.44)
        ( 0.24, -1.44, 1.16),  # Unity (-0.24, 1.16, +1.44)
        (-0.24, -1.44, 1.16),  # Unity (+0.24, 1.16, +1.44)
    ]
    cube_yaws = [0.04, -0.05, -0.03, 0.06]
    for idx, (cx, cy, cz) in enumerate(cube_centers):
        bm_c = bmesh.new()
        yaw = cube_yaws[idx]
        # Main compressed bale block (0.33m cube)
        add_box(bm_c, (cx, cy, cz), (0.33, 0.33, 0.33), rot_euler=(0.0, 0.0, yaw))
        # Subtle protruding scrap chunks on faces so it reads as compressed trash, not a plain box
        add_box(bm_c, (cx + 0.06, cy - 0.04, cz + 0.05), (0.26, 0.345, 0.14), rot_euler=(0.0, 0.0, yaw))
        add_box(bm_c, (cx - 0.05, cy + 0.05, cz - 0.06), (0.345, 0.24, 0.13), rot_euler=(0.0, 0.0, yaw))
        # Twin compression metal strapping bands wrapping around bale
        add_box(bm_c, (cx, cy, cz), (0.348, 0.045, 0.346), rot_euler=(0.0, 0.0, yaw))
        add_box(bm_c, (cx, cy, cz), (0.045, 0.348, 0.346), rot_euler=(0.0, 0.0, yaw))
        create_mesh_obj(f"Compactor_OutputCube_{idx}", bm_c, mat_trash_cube, smooth=False, bevel_width=0.008)

    # =========================================================================
    # 9. Front-Right Control Module, Switch, Beacon & Power Terminal Block
    #    Operator Right = -X (Blender) -> +X (Unity)
    #    Front = -Y (Blender) -> +Z (Unity)
    # =========================================================================
    ctrl_x, ctrl_y = -1.08, -1.94

    # Sturdy Steel Control Pedestal Column (Z: 0.28 .. 1.42)
    bm_cpost = bmesh.new()
    add_box(bm_cpost, (ctrl_x, ctrl_y, 0.85), (0.28, 0.24, 1.14))
    add_box(bm_cpost, (ctrl_x, ctrl_y, 0.30), (0.36, 0.32, 0.04))
    add_box(bm_cpost, (ctrl_x, ctrl_y, 1.42), (0.32, 0.28, 0.036))
    for bx in (ctrl_x - 0.13, ctrl_x + 0.13):
        for by in (ctrl_y - 0.11, ctrl_y + 0.11):
            add_bolt(bm_cpost, (bx, by, 0.328), radius=0.012, height=0.012)
    # Conduit pipe linking power terminal block up into control column
    add_pipe_polyline(bm_cpost, [
        (-1.14, -1.92, 0.44), (-1.14, -1.92, 0.62), (ctrl_x, ctrl_y, 0.62),
    ], 0.022, segs=10)
    bake_objs.append(create_mesh_obj("Compactor_ControlColumn", bm_cpost, mat_iron, smooth=False, bevel_width=0.006))

    # Reusable Waterproof Wall-Mount Instrument Box on front face of column
    # Back at Y = -2.02 -> Front mounting face at Y = -2.02 - 0.155 = -2.175 (Unity Z = +2.175, inside Zone_CompactorPower!)
    bake_objs.extend(append_common_part(
        "panel_wall_box.blend",
        "Compactor_ControlBox",
        location=(ctrl_x, -2.02, 1.24),
        rotation_euler=(0.0, 0.0, 0.0),
        scale=(0.86, 0.86, 0.86),
        material_remap=part_mat_remap,
        fallback_mat=mat_dark,
        distort=0.30,
        seed=503,
        pin_plane="back",
    ))

    # Reusable Dual Push-Button Station (Start/Stop) centered on front face (Unity (+1.08, 1.24, +2.153))
    bake_objs.extend(append_common_part(
        "btn_push_pair.blend",
        "Compactor_PowerButtons",
        location=(ctrl_x, -2.153, 1.24),
        rotation_euler=(0.0, 0.0, 0.0),
        scale=(0.95, 0.95, 0.95),
        material_remap=part_mat_remap,
        fallback_mat=mat_iron,
        distort=0.35,
        seed=504,
        pin_plane="back",
        rig_out=instrument_rigs,
    ))

    # Reusable Heavy Knife Breaker Throw Lever on outer -X side of control column
    bake_objs.extend(append_common_part(
        "switch_knife_breaker.blend",
        "Compactor_SideBreaker",
        location=(ctrl_x - 0.145, ctrl_y, 0.92),
        rotation_euler=(0.0, 0.0, -math.pi * 0.5),
        scale=(0.90, 0.90, 0.90),
        material_remap=part_mat_remap,
        fallback_mat=mat_iron,
        distort=0.40,
        seed=505,
        pin_plane="back",
        rig_out=instrument_rigs,
    ))

    # Reusable Top Caged Warning Beacon on control column cap (Z = 1.438) -> Compactor_StatusLed
    beacon_baked, beacon_dyn = append_common_part(
        "beacon_warning_light.blend",
        "Compactor_Beacon",
        location=(ctrl_x, ctrl_y, 1.438),
        material_remap=part_mat_remap,
        fallback_mat=mat_iron,
        distort=0.30,
        seed=506,
        pin_plane="bottom",
        unbaked_mat_names=unbaked_mat_names,
    )
    bake_objs.extend(beacon_baked)
    for dobj in beacon_dyn:
        if dobj.name.endswith("Beacon_Lens"):
            dobj.name = "Compactor_StatusLed"

    # Reusable Dual-Pole Waterproof Power Terminal Block on right side of skid (-X Blender = +X Unity)
    # Local -Y rotated -90 deg around Z -> faces -X (Unity +X)
    # RedTerminal at Blender (-1.2325, -2.025, 0.338) -> Unity (+1.233, 0.338, +2.025)
    # BlueTerminal at Blender (-1.2325, -1.815, 0.338) -> Unity (+1.233, 0.338, +1.815)
    term_baked, term_dyn = append_common_part(
        "terminal_power_block.blend",
        "Compactor_PowerBlock",
        location=(-1.18, -1.92, 0.31),
        rotation_euler=(0.0, 0.0, -math.pi * 0.5),
        scale=(0.70, 0.70, 0.70),
        material_remap=part_mat_remap,
        fallback_mat=mat_iron,
        distort=0.25,
        seed=507,
        pin_plane="bottom",
        unbaked_mat_names=unbaked_mat_names,
    )
    bake_objs.extend(term_baked)
    for dobj in term_dyn:
        if dobj.name.endswith("RedTerminal"):
            dobj.name = "Compactor_RedTerminal"
        elif dobj.name.endswith("BlueTerminal"):
            dobj.name = "Compactor_BlueTerminal"

    # Riveted Industrial Warning Plaques (UNBAKED, preserving clean UV0)
    create_decal_plate("Compactor_Decal_HV", (ctrl_x, -2.065, 0.78), 0.22, 0.16, 0.010,
                       (0.0, math.radians(-2.0), 0.0), mat_warn_hv)
    create_decal_plate("Compactor_Decal_Crush", (-0.985, -0.78, 1.16), 0.26, 0.19, 0.010,
                       (0.0, math.radians(1.8), -math.pi * 0.5), mat_warn_hot)

    # Export Unity instrument animation rig manifest
    rig_path = os.path.join(OUT_DIR, "trash_compactor_instruments.txt")
    write_instrument_manifest(rig_path, instrument_rigs)
    print(f"[TrashCompactor] Wrote {len(instrument_rigs)} animated instrument rigs -> {rig_path}")

    # =========================================================================
    # 10. Cycles Contact AO Bake -> Save .blend -> Export .obj -> Previews
    # =========================================================================
    bake_ao_atlas(bake_objs, source_bake_mats)

    blend_path = os.path.join(OUT_DIR, "trash_compactor.blend")
    obj_path = os.path.join(OUT_DIR, "trash_compactor.obj")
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

    # Compute exact bounding box & triangle count for verification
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
    print(f"[TrashCompactor] Exported {obj_path} (parts={len(mesh_objs)}, total_tris={total_tris})")
    print(f"[TrashCompactor] Blender BBox: X=[{min_v.x:.3f}, {max_v.x:.3f}] ({size_v.x:.3f}m), "
          f"Y=[{min_v.y:.3f}, {max_v.y:.3f}] ({size_v.y:.3f}m), "
          f"Z=[{min_v.z:.3f}, {max_v.z:.3f}] ({size_v.z:.3f}m)")

    # Studio 3-point sunlit lighting for previews
    for lname, lloc, lrot, energy, lcol in [
        ("KeySun", (4.5, -6.0, 6.5), (math.radians(48), 0.0, math.radians(38)), 3.6, (1.0, 0.96, 0.88)),
        ("FillSun", (-5.0, -3.5, 4.5), (math.radians(55), 0.0, math.radians(-55)), 1.5, (0.76, 0.88, 1.0)),
        ("RimSun", (0.0, 6.0, 5.0), (math.radians(130), 0.0, 0.0), 1.4, (0.95, 0.90, 0.85)),
    ]:
        ldata = bpy.data.lights.new(lname, type='SUN')
        ldata.energy = energy
        ldata.color = lcol
        lobj = bpy.data.objects.new(lname, ldata)
        bpy.context.collection.objects.link(lobj)
        lobj.location = Vector(lloc)
        lobj.rotation_euler = Euler(lrot, 'XYZ')

    render_preview((-4.4, -5.6, 3.2), (0.0, 0.0, 1.15), os.path.join(OUT_DIR, "preview_hero.png"))
    render_preview((4.4, 5.6, 3.2), (0.0, 0.0, 1.15), os.path.join(OUT_DIR, "preview_rear.png"))
    print("[TrashCompactor] Rendered preview_hero.png and preview_rear.png")


if __name__ == "__main__":
    build_trash_compactor()
