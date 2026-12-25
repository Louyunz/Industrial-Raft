import bpy
import bmesh
import math
import os
import sys
import time
from mathutils import Vector, Matrix, Euler

OUT_DIR = r"C:\Users\77578\.gemini\antigravity\scratch\Industrial Raft\assets\models\net_extractor"
COMMON_PARTS_DIR = r"C:\Users\77578\.gemini\antigravity\scratch\Industrial Raft\assets\models\common_parts"
os.makedirs(OUT_DIR, exist_ok=True)
if COMMON_PARTS_DIR not in sys.path:
    sys.path.insert(0, COMMON_PARTS_DIR)

from parts_lib import append_common_part

# =============================================================================
# Industrial Raft — 1x1 Collection Net Auto-Extractor (IR_Prefab_NetExtractor)
#   Footprint: 1x1 Foundation (1.50m W x 1.50m D)
#     Unity X in [-0.75, +0.75], Z in [-0.75, +0.75] (rear crane boom overhangs -Z over 1x3 nets!)
#     Base footpads flush at Z = 0.00m; under-skid cable corridor Z in [0.00, 0.14]
#
#   Coordinate System (VisualRoot = Identity in Unity):
#     Blender (bx, by, bz) -> Unity (-bx, bz, -by)
#     Unity (ux, uy, uz)   -> Blender (-ux, -uz, uy)
#
#   Interface & Animation Pivot Contracts:
#     - +Z Front Conveyor Output Portal: Unity (0, 0.65, +0.75) -> Blender (0, -0.736, 0.65)
#       * NetExt_OutRoller_0/1/2 at by = -0.42, -0.54, -0.66, bz = 0.618 (top flush 0.65m)
#     - Top Filter Display Box: Unity (0, 1.20, 0.10) -> Blender (0, -0.10, 1.20)
#       * Filter preview rotates cleanly at Unity (0, 1.48, 0.10) -> Blender (0, -0.10, 1.48)
#       * NetExt_FilterLed at Unity (0.18, 1.26, 0.28) -> Blender (-0.18, -0.28, 1.26)
#     - Right-Front Power Switch: Unity (0.48, 0.98, 0.55) -> Blender (-0.48, -0.55, 0.98)
#     - Caged Status Beacon (NetExt_StatusLed): Unity (0.48, 1.18, 0.50) -> Blender (-0.48, -0.50, 1.18)
#     - Left-Front Output Hatch: Unity (-0.49, 0.92, 0.54) -> Blender (+0.49, -0.54, 0.92)
#     - Power Terminal Block: Unity (0.42..0.54, 0.30, 0.56) -> Blender (-0.48, -0.53, 0.28)
#     - Rear Slewing Salvage Crane Turret:
#       * SweepArmPivot  : Unity (0.00, 0.98, -0.44) -> Blender (0.00, +0.44, 0.98)
#         - NetExt_ArmTurret, NetExt_ArmBoom
#         - WinchDrumPivot : Unity (0.00, 1.16, -0.58) -> Blender (0.00, +0.58, 1.16) [NetExt_WinchDrum]
#         - GrabberHead    : Unity (0.00, 0.88, -1.02) -> Blender (0.00, +1.02, 0.88) [NetExt_GrabberShaft]
#           * ClawLeftPivot  : Unity (-0.075, 0.83, -1.02) -> Blender (+0.075, +1.02, 0.83) [NetExt_ClawLeft]
#           * ClawRightPivot : Unity (+0.075, 0.83, -1.02) -> Blender (-0.075, +1.02, 0.83) [NetExt_ClawRight]
# =============================================================================
CONVEYOR_INNER_W = 0.64
CONVEYOR_SURFACE_Z = 0.65
DECK_TOP_Z = 0.28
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


def make_simple_mat(name, color, metallic=0.2, roughness=0.42, emission=None, emission_strength=0.0, alpha=1.0):
    mat = bpy.data.materials.new(name=name)
    mat.use_nodes = True
    nt = mat.node_tree
    bsdf = next((n for n in nt.nodes if n.type == 'BSDF_PRINCIPLED'), None)
    if bsdf:
        bsdf.inputs["Base Color"].default_value = srgb_rgba(color)
        bsdf.inputs["Metallic"].default_value = metallic
        bsdf.inputs["Roughness"].default_value = roughness
        if "Alpha" in bsdf.inputs:
            bsdf.inputs["Alpha"].default_value = alpha
        if emission is not None and "Emission Color" in bsdf.inputs:
            bsdf.inputs["Emission Color"].default_value = srgb_rgba(emission)
            bsdf.inputs["Emission Strength"].default_value = emission_strength
    return mat


def make_stylized_bake_mat(name, color, metallic=0.35, roughness=0.52, style="metal", ao_only_local=False):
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
    noise_macro.inputs["Scale"].default_value = 3.0 if style != "wood" else 5.8
    noise_macro.inputs["Detail"].default_value = 6.0
    noise_macro.inputs["Roughness"].default_value = 0.62
    nt.links.new(geom.outputs["Position"], noise_macro.inputs["Vector"])

    col_lin = (_s2l(color[0]), _s2l(color[1]), _s2l(color[2]))

    if style == "hazard":
        add_xy = nt.nodes.new("ShaderNodeMath")
        add_xy.operation = 'ADD'
        nt.links.new(sep_pos.outputs["X"], add_xy.inputs[0])
        nt.links.new(sep_pos.outputs["Y"], add_xy.inputs[1])
        add_xyz = nt.nodes.new("ShaderNodeMath")
        add_xyz.operation = 'ADD'
        nt.links.new(add_xy.outputs["Value"], add_xyz.inputs[0])
        nt.links.new(sep_pos.outputs["Z"], add_xyz.inputs[1])

        mul_freq = nt.nodes.new("ShaderNodeMath")
        mul_freq.operation = 'MULTIPLY'
        mul_freq.inputs[1].default_value = 5.6
        nt.links.new(add_xyz.outputs["Value"], mul_freq.inputs[0])

        frac = nt.nodes.new("ShaderNodeMath")
        frac.operation = 'FRACT'
        nt.links.new(mul_freq.outputs["Value"], frac.inputs[0])

        stripe = nt.nodes.new("ShaderNodeMapRange")
        stripe.inputs["From Min"].default_value = 0.46
        stripe.inputs["From Max"].default_value = 0.50
        stripe.clamp = True
        nt.links.new(frac.outputs["Value"], stripe.inputs["Value"])

        mix_base = nt.nodes.new("ShaderNodeMix")
        mix_base.data_type = 'RGBA'
        mix_base.inputs["A"].default_value = srgb_rgba((0.11, 0.12, 0.13))
        mix_base.inputs["B"].default_value = (*col_lin, 1.0)
        nt.links.new(stripe.outputs["Result"], mix_base.inputs["Factor"])
        base_col_socket = mix_base.outputs["Result"]
    elif style == "wood":
        map_wood = nt.nodes.new("ShaderNodeMapping")
        map_wood.inputs["Scale"].default_value = (12.0, 2.0, 12.0)
        nt.links.new(geom.outputs["Position"], map_wood.inputs["Vector"])
        noise_wood = nt.nodes.new("ShaderNodeTexNoise")
        noise_wood.inputs["Scale"].default_value = 3.2
        noise_wood.inputs["Detail"].default_value = 8.0
        noise_wood.inputs["Distortion"].default_value = 0.65
        nt.links.new(map_wood.outputs["Vector"], noise_wood.inputs["Vector"])

        mix_base = nt.nodes.new("ShaderNodeMix")
        mix_base.data_type = 'RGBA'
        mix_base.inputs["A"].default_value = (col_lin[0] * 0.54, col_lin[1] * 0.48, col_lin[2] * 0.42, 1.0)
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
    ao_node.inputs["Distance"].default_value = 0.36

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
        z_ao = nt.nodes.new("ShaderNodeMapRange")
        z_ao.inputs["From Min"].default_value = 0.05
        z_ao.inputs["From Max"].default_value = 1.15
        z_ao.inputs["To Min"].default_value = 0.82
        z_ao.inputs["To Max"].default_value = 1.00
        z_ao.clamp = True
        nt.links.new(sep_pos.outputs["Z"], z_ao.inputs["Value"])
        nt.links.new(z_ao.outputs["Result"], ao_with_z.inputs[1])

    out_ao = nt.nodes.new("ShaderNodeMath")
    out_ao.name = "OUT_AO"
    out_ao.operation = 'MULTIPLY'
    out_ao.inputs[1].default_value = 1.0
    nt.links.new(ao_with_z.outputs["Value"], out_ao.inputs[0])

    ao_tint = nt.nodes.new("ShaderNodeMix")
    ao_tint.data_type = 'RGBA'
    ao_tint.inputs["A"].default_value = srgb_rgba((0.19, 0.16, 0.13))
    ao_tint.inputs["B"].default_value = (1.0, 1.0, 1.0, 1.0)
    nt.links.new(ao_contrast.outputs["Result"], ao_tint.inputs["Factor"])

    final_albedo = nt.nodes.new("ShaderNodeMix")
    final_albedo.data_type = 'RGBA'
    final_albedo.blend_type = 'MULTIPLY'
    final_albedo.inputs["Factor"].default_value = 0.68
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


def add_bolt(bm, center, radius=0.014, height=0.012, rot_euler=(0, 0, 0)):
    add_cyl(bm, center, radius, radius * 0.92, height, segs=6, rot_euler=rot_euler)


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


def bake_ao_atlas(bake_objs, source_mats):
    t0 = time.time()
    print(f"[NetExtractor] Smart-UV packing {len(bake_objs)} parts into {BAKE_RES}x{BAKE_RES} AO atlas...")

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

    print("[NetExtractor] Baking Cycles Contact AO + Vertical Grime Atlas (1024x1024)...")
    bpy.ops.object.bake(type='EMIT')

    ao_path = os.path.join(OUT_DIR, "net_extractor_ao.png")
    img_ao.filepath_raw = ao_path
    img_ao.file_format = 'PNG'
    img_ao.save()

    for mat in source_mats:
        nt = mat.node_tree
        out = nt.nodes.get("MatOutput")
        bsdf = nt.nodes.get("MainBSDF")
        if out is not None and bsdf is not None:
            nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])

    print(f"[NetExtractor] Baked Contact AO atlas in {time.time() - t0:.1f}s -> {ao_path}")


def render_preview(cam_loc, target_loc, out_path):
    scene = bpy.context.scene
    try:
        scene.render.engine = 'BLENDER_EEVEE_NEXT'
    except Exception:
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
    cam_data.lens = 40.0
    cam_obj = bpy.data.objects.new("PreviewCam", cam_data)
    bpy.context.collection.objects.link(cam_obj)
    cam_obj.location = Vector(cam_loc)
    direction = Vector(target_loc) - cam_obj.location
    cam_obj.rotation_euler = direction.to_track_quat('-Z', 'Y').to_euler()
    scene.camera = cam_obj

    bpy.ops.render.render(write_still=True)

    bpy.data.objects.remove(cam_obj, do_unlink=True)
    bpy.data.cameras.remove(cam_data, do_unlink=True)


def build_net_extractor():
    clear_scene()

    # =========================================================================
    # Materials
    # =========================================================================
    mat_iron = make_stylized_bake_mat("Mat_CastIron", (0.20, 0.22, 0.25), metallic=0.74, roughness=0.46, style="metal")
    mat_steel = make_stylized_bake_mat("Mat_WeatheredSteel", (0.50, 0.54, 0.58), metallic=0.82, roughness=0.36, style="metal")
    mat_hull = make_stylized_bake_mat("Mat_SalvageTeal", (0.16, 0.42, 0.46), metallic=0.22, roughness=0.44, style="metal")
    mat_rust = make_stylized_bake_mat("Mat_RustOrange", (0.68, 0.28, 0.14), metallic=0.16, roughness=0.44, style="metal")
    mat_wood = make_stylized_bake_mat("Mat_Driftwood", (0.48, 0.32, 0.19), metallic=0.00, roughness=0.82, style="wood")
    mat_hazard = make_stylized_bake_mat("Mat_HazardYellow", (0.88, 0.65, 0.12), metallic=0.10, roughness=0.46, style="hazard")
    mat_brass = make_stylized_bake_mat("Mat_Brass", (0.80, 0.62, 0.24), metallic=0.88, roughness=0.28, style="metal")
    mat_dark = make_stylized_bake_mat("Mat_DarkConsole", (0.13, 0.15, 0.18), metallic=0.24, roughness=0.44, style="metal")
    mat_rubber = make_stylized_bake_mat("Mat_Rubber", (0.12, 0.13, 0.14), metallic=0.02, roughness=0.84, style="metal")
    mat_dial = make_stylized_bake_mat("Mat_InstrumentDial", (0.86, 0.83, 0.74), metallic=0.00, roughness=0.26, style="metal")

    # Moving-part materials (ao_only_local=True so stationary neighbor shadows don't bake onto moving meshes)
    mat_mov_iron = make_stylized_bake_mat("Mat_CraneIron", (0.22, 0.25, 0.29), metallic=0.74, roughness=0.44, style="metal", ao_only_local=True)
    mat_mov_steel = make_stylized_bake_mat("Mat_CraneSteel", (0.56, 0.60, 0.65), metallic=0.84, roughness=0.34, style="metal", ao_only_local=True)
    mat_mov_hazard = make_stylized_bake_mat("Mat_ClawHazard", (0.88, 0.65, 0.12), metallic=0.14, roughness=0.44, style="hazard", ao_only_local=True)
    mat_mov_winch = make_stylized_bake_mat("Mat_WinchBrass", (0.76, 0.56, 0.22), metallic=0.82, roughness=0.34, style="metal", ao_only_local=True)

    source_bake_mats = [
        mat_iron, mat_steel, mat_hull, mat_rust, mat_wood, mat_hazard,
        mat_brass, mat_dark, mat_rubber, mat_dial,
        mat_mov_iron, mat_mov_steel, mat_mov_hazard, mat_mov_winch,
    ]

    # Dynamic / Unbaked Materials
    mat_status_led = make_simple_mat("Mat_StatusLed", (0.14, 0.96, 0.58), metallic=0.05, roughness=0.18,
                                     emission=(0.14, 0.96, 0.58), emission_strength=1.8)
    mat_filter_led = make_simple_mat("Mat_FilterLed", (0.16, 0.86, 1.00), metallic=0.05, roughness=0.18,
                                     emission=(0.16, 0.86, 1.00), emission_strength=1.5)
    mat_glass = make_simple_mat("Mat_FilterGlass", (0.68, 0.90, 0.96), metallic=0.04, roughness=0.10, alpha=0.22)
    mat_btn_power = make_simple_mat("Mat_BtnPower", (0.86, 0.22, 0.16), metallic=0.18, roughness=0.38,
                                    emission=(0.20, 0.03, 0.02), emission_strength=0.6)
    mat_red = make_simple_mat("Mat_RedTerminal", (0.86, 0.18, 0.15), metallic=0.38, roughness=0.38)
    mat_blue = make_simple_mat("Mat_BlueTerminal", (0.16, 0.44, 0.88), metallic=0.38, roughness=0.38)

    unbaked_mat_names = {"Mat_StatusLed", "Mat_RedTerminal", "Mat_BlueTerminal"}
    part_mat_remap = {
        "Mat_PartHull": mat_hull,
        "Mat_PartIron": mat_iron,
        "Mat_PartSteel": mat_steel,
        "Mat_PartDark": mat_dark,
        "Mat_PartBrass": mat_brass,
        "Mat_PartRubber": mat_rubber,
        "Mat_PartDial": mat_dial,
        "Mat_PartRed": mat_rust,
        "Mat_PartGreen": mat_hull,
        "Mat_PartYellow": mat_hazard,
        "Mat_StatusLed": mat_status_led,
        "Mat_RedTerminal": mat_red,
        "Mat_BlueTerminal": mat_blue,
    }

    bake_objs = []

    # =========================================================================
    # 1. 1x1 Heavy Cast-Iron Skid Base (Z: 0.00..0.28, under-skid cable corridor [0.00, 0.14])
    # =========================================================================
    bm_skid = bmesh.new()
    # 4 corner cast-iron floor footpads flush at Z = 0.00
    for fx in (-0.54, 0.54):
        for fy in (-0.54, 0.54):
            add_box(bm_skid, (fx, fy, 0.022), (0.24, 0.24, 0.044))
            add_box(bm_skid, (fx, fy, 0.092), (0.16, 0.16, 0.096))
            for bx in (fx - 0.08, fx + 0.08):
                for by in (fy - 0.08, fy + 0.08):
                    add_bolt(bm_skid, (bx, by, 0.050), radius=0.012, height=0.010)

    # Perimeter I-beam frame (Z: 0.14..0.26)
    for sx in (-0.58, 0.58):
        add_box(bm_skid, (sx, 0.0, 0.20), (0.055, 1.24, 0.12))
        add_box(bm_skid, (sx, 0.0, 0.148), (0.14, 1.28, 0.024))
        add_box(bm_skid, (sx, 0.0, 0.252), (0.14, 1.28, 0.024))
        for ry in (-0.36, 0.0, 0.36):
            add_bolt(bm_skid, (sx + (0.075 if sx > 0 else -0.075), ry, 0.20),
                     radius=0.013, height=0.012, rot_euler=(0.0, math.pi * 0.5, 0.0))

    for sy in (-0.58, 0.58):
        add_box(bm_skid, (0.0, sy, 0.20), (1.16, 0.12, 0.12))
    add_box(bm_skid, (0.0, 0.0, 0.20), (1.10, 0.10, 0.10))

    bake_objs.append(create_mesh_obj("NetExt_SkidBase", bm_skid, mat_iron, smooth=False, bevel_width=0.006))

    # Steel Deck Plate (Z: 0.23..0.28) + Raft Driftwood Side Step Planks
    bm_deck = bmesh.new()
    add_box(bm_deck, (0.0, 0.0, 0.255), (1.28, 1.28, 0.05))
    bake_objs.append(create_mesh_obj("NetExt_DeckPlate", bm_deck, mat_steel, smooth=False, bevel_width=0.005))

    bm_wood = bmesh.new()
    for sx in (-0.58, 0.58):
        add_box(bm_wood, (sx, 0.02, 0.296), (0.11, 1.10, 0.032))
    bake_objs.append(create_mesh_obj("NetExt_DriftwoodTrim", bm_wood, mat_wood, smooth=False, bevel_width=0.004))

    # Rear & Side Hazard Apron Strips
    bm_haz = bmesh.new()
    add_box(bm_haz, (0.0, 0.652, 0.235), (1.18, 0.024, 0.070))
    add_box(bm_haz, (-0.652, 0.0, 0.235), (0.024, 1.12, 0.065))
    add_box(bm_haz, ( 0.652, 0.0, 0.235), (0.024, 1.12, 0.065))
    bake_objs.append(create_mesh_obj("NetExt_BaseHazard", bm_haz, mat_hazard, smooth=False, bevel_width=0.003))

    # =========================================================================
    # 2. Front +Z Conveyor Output Portal (-Y Blender) & Rotating Discharge Rollers
    # =========================================================================
    # Outer mouth at by = -0.736 (bolt heads >= -0.749m, flush with Unity Z = +0.75m!)
    bake_objs.extend(append_common_part(
        "conveyor_portal.blend",
        "NetExt_OutPort",
        location=(0.0, -0.376, 0.0),
        rotation_euler=(0.0, 0.0, -math.pi * 0.5),
        material_remap=part_mat_remap,
        fallback_mat=mat_steel,
    ))

    # 3 Independent Rotating Ribbed Discharge Rollers (top flush at Z = 0.65m)
    # Pivots: by = -0.42, -0.54, -0.66; bz = 0.618 -> Unity (0, 0.618, +0.42/+0.54/+0.66)
    for ridx, ry in enumerate((-0.42, -0.54, -0.66)):
        bm_r = bmesh.new()
        add_cyl(bm_r, (0.0, ry, CONVEYOR_SURFACE_Z - 0.032), 0.032, 0.032, CONVEYOR_INNER_W - 0.03,
                segs=16, rot_euler=(0.0, math.pi * 0.5, 0.0))
        # 4 slim longitudinal traction splines along each roller so rotation reads clearly!
        for k in range(4):
            ang = k * math.pi * 0.5
            oy = math.cos(ang) * 0.030
            oz = math.sin(ang) * 0.030
            add_box(bm_r, (0.0, ry + oy, CONVEYOR_SURFACE_Z - 0.032 + oz), (CONVEYOR_INNER_W - 0.06, 0.008, 0.008),
                    rot_euler=(ang, 0.0, 0.0))
        # Brass axle journals protruding slightly at ends
        add_cyl(bm_r, (0.0, ry, CONVEYOR_SURFACE_Z - 0.032), 0.014, 0.014, CONVEYOR_INNER_W + 0.01,
                segs=10, rot_euler=(0.0, math.pi * 0.5, 0.0))
        bake_objs.append(create_mesh_obj(f"NetExt_OutRoller_{ridx}", bm_r, mat_mov_steel, smooth=True))

    # =========================================================================
    # 3. Main Marine-Teal Salvage Extractor Housing, Side Motor, Controls & Filter Box
    # =========================================================================
    bm_hull = bmesh.new()
    # Main lower chassis body (bx: -0.52..+0.52, by: -0.46..+0.54, bz: 0.28..0.60)
    add_box(bm_hull, (0.0, 0.04, 0.44), (1.04, 1.00, 0.32))
    # Mid/front upper machinery housing behind output chute (by: -0.26..+0.22, bz: 0.60..1.04)
    add_box(bm_hull, (0.0, -0.02, 0.82), (1.02, 0.48, 0.44))
    # Stepped rear crane mounting deck (by: +0.20..+0.54, bz: 0.60..0.90) so SlewRingSeat sits cleanly on top!
    add_box(bm_hull, (0.0, 0.37, 0.75), (1.02, 0.34, 0.30))
    # Twin front corner control cheek towers flanking the conveyor portal (bx: +-0.48, by: -0.52..-0.26, bz: 0.60..1.06)
    add_box(bm_hull, (-0.48, -0.40, 0.83), (0.20, 0.28, 0.46))  # Right-front (Power Switch + Beacon pedestal)
    add_box(bm_hull, ( 0.48, -0.40, 0.83), (0.20, 0.28, 0.46))  # Left-front (Output Hatch cheek)
    # Side stiffener ribs & bolts
    for sx, sgn in ((-0.525, -1.0), (0.525, 1.0)):
        for ry, rh, rz in ((-0.22, 0.72, 0.66), (0.14, 0.72, 0.66), (0.46, 0.58, 0.59)):
            add_box(bm_hull, (sx, ry, rz), (0.036, 0.055, rh))
            for bz in (0.40, rz + rh * 0.38):
                add_bolt(bm_hull, (sx + sgn * 0.022, ry, bz), radius=0.011, height=0.010,
                         rot_euler=(0.0, math.pi * 0.5, 0.0))
    # Recessed internal sorting chute connecting rear collector throat into front output portal
    add_box(bm_hull, (0.0, -0.32, 0.58), (0.68, 0.28, 0.08))
    # Cast-iron side motor bracket shelf on +X flank
    add_box(bm_hull, (0.56, 0.14, 0.37), (0.18, 0.28, 0.05))
    bake_objs.append(create_mesh_obj("NetExt_BodyHull", bm_hull, mat_hull, smooth=False, bevel_width=0.007))

    # Top Single-Item Filter Display Box at Unity (0, 1.20, 0.10) -> Blender (0.0, -0.10, 1.20)
    # Clean open-windowed showcase pedestal framing NetExtractorFilterPreview at (0, -0.10, 1.48)!
    fx_c, fy_c = 0.0, -0.10
    bm_fbox = bmesh.new()
    # Stepped marine-dark filter electronics pedestal (bz: 1.04..1.28)
    add_box(bm_fbox, (fx_c, fy_c, 1.14), (0.38, 0.38, 0.20))
    add_box(bm_fbox, (fx_c, fy_c, 1.265), (0.34, 0.34, 0.05))
    # Recessed black specimen turntable platter at bz = 1.30
    add_cyl(bm_fbox, (fx_c, fy_c, 1.30), 0.135, 0.145, 0.026, segs=24)
    # Corner bolts on filter box
    for ox in (-0.15, 0.15):
        for oy in (-0.15, 0.15):
            add_bolt(bm_fbox, (fx_c + ox, fy_c + oy, 1.298), radius=0.009, height=0.008)
    # Small indicator bezel on front-right face at Blender (-0.18, -0.28, 1.26)
    add_box(bm_fbox, (-0.17, -0.28, 1.24), (0.068, 0.032, 0.068))
    bake_objs.append(create_mesh_obj("NetExt_FilterPedestal", bm_fbox, mat_dark, smooth=False, bevel_width=0.005))

    # Brass Collar & Protective Showcase Cage around Rotating Filter Item Preview
    bm_fbrass = bmesh.new()
    add_hollow_ring_z(bm_fbrass, (fx_c, fy_c, 1.315), 0.158, 0.132, 0.032, segs=24)
    add_hollow_ring_z(bm_fbrass, (fx_c, fy_c, 1.60), 0.156, 0.136, 0.022, segs=24)
    for k in range(4):
        ang = math.radians(45.0 + k * 90.0)
        px = fx_c + math.cos(ang) * 0.148
        py = fy_c + math.sin(ang) * 0.148
        add_cyl(bm_fbrass, (px, py, 1.46), 0.010, 0.010, 0.28, segs=10)
    # Brass hydraulic lines visibly hugging exterior +X flank up to rear crane turret base
    add_pipe_polyline(bm_fbrass, [
        (0.56, 0.24, 0.54), (0.56, 0.44, 0.54), (0.56, 0.44, 0.92), (0.24, 0.44, 0.92),
    ], 0.016, segs=10)
    add_pipe_polyline(bm_fbrass, [
        (0.56, 0.28, 0.48), (0.56, 0.49, 0.48), (0.56, 0.49, 0.87), (0.24, 0.49, 0.87),
    ], 0.014, segs=10)
    bake_objs.append(create_mesh_obj("NetExt_BrassHardware", bm_fbrass, mat_brass, smooth=True))

    # Translucent Glass Showcase Cylinder (UNBAKED, Mat_FilterGlass)
    bm_fglass = bmesh.new()
    add_hollow_ring_z(bm_fglass, (fx_c, fy_c, 1.46), 0.138, 0.130, 0.27, segs=24)
    create_mesh_obj("NetExt_FilterGlass", bm_fglass, mat_glass, smooth=True)

    # Filter LED Gem (UNBAKED, Mat_FilterLed) at Unity (0.18, 1.26, 0.28) -> Blender (-0.18, -0.28, 1.26)
    bm_fled = bmesh.new()
    bmesh.ops.create_icosphere(bm_fled, subdivisions=2, radius=0.028, matrix=Matrix.Translation((-0.17, -0.295, 1.24)))
    create_mesh_obj("NetExt_FilterLed", bm_fled, mat_filter_led, smooth=True)

    # Right-Front Power Switch Housing & Guarded Red Button at Unity (0.48, 0.98, 0.55) -> Blender (-0.48, -0.55, 0.98)
    bm_ctrl = bmesh.new()
    # Power switch bezel plate + protective side ears
    add_box(bm_ctrl, (-0.48, -0.545, 0.96), (0.17, 0.04, 0.18))
    for ox in (-0.072, 0.072):
        add_box(bm_ctrl, (-0.48 + ox, -0.575, 0.96), (0.016, 0.05, 0.14))
    # Armored conduit from power terminal block cleanly into bottom of right-front power switch housing
    add_pipe_polyline(bm_ctrl, [
        (-0.48, -0.53, 0.36), (-0.48, -0.555, 0.36), (-0.48, -0.555, 0.865),
    ], 0.016, segs=10)
    # Left-Front Manual Output Hatch Door at Unity (-0.49, 0.92, 0.54) -> Blender (+0.49, -0.54, 0.92)
    # Cleanly outside conveyor portal wall (bx = +0.38) and inside Zone_NetExtractorOutput!
    add_box(bm_ctrl, (0.49, -0.545, 0.88), (0.20, 0.045, 0.24))
    add_box(bm_ctrl, (0.49, -0.578, 0.93), (0.14, 0.024, 0.028))  # steel pull handle
    add_box(bm_ctrl, (0.49, -0.562, 0.775), (0.18, 0.020, 0.026)) # bottom hinge bar
    bake_objs.append(create_mesh_obj("NetExt_FrontControls", bm_ctrl, mat_steel, smooth=False, bevel_width=0.004))

    # Red Power Toggle Paddle (UNBAKED)
    bm_pbtn = bmesh.new()
    add_box(bm_pbtn, (-0.48, -0.578, 0.96), (0.105, 0.048, 0.115), rot_euler=(math.radians(-10.0), 0.0, 0.0))
    create_mesh_obj("NetExt_PowerBtn", bm_pbtn, mat_btn_power, smooth=False, bevel_width=0.004)

    # Caged Warning Status Beacon on top of right-front tower -> NetExt_StatusLed
    # Base at (-0.48, -0.44, 1.06) -> lens centered right around Unity (0.48, 1.18, 0.44..0.50)
    beacon_baked, beacon_dyn = append_common_part(
        "beacon_warning_light.blend",
        "NetExt_Beacon",
        location=(-0.48, -0.44, 1.06),
        scale=(0.72, 0.72, 0.72),
        material_remap=part_mat_remap,
        fallback_mat=mat_iron,
        distort=0.15,
        seed=701,
        pin_plane="bottom",
        unbaked_mat_names=unbaked_mat_names,
    )
    bake_objs.extend(beacon_baked)
    for dobj in beacon_dyn:
        if dobj.name.endswith("Beacon_Lens"):
            dobj.name = "NetExt_StatusLed"

    # Dual-Pole Power Terminal Block on right-front lower apron (-X, -Y)
    # Matches GetPowerTerminalPositions Unity (0.42..0.54, 0.30, 0.56)
    term_baked, term_dyn = append_common_part(
        "terminal_power_block.blend",
        "NetExt_PowerBlock",
        location=(-0.48, -0.53, 0.27),
        rotation_euler=(0.0, 0.0, 0.0),
        scale=(0.56, 0.56, 0.56),
        material_remap=part_mat_remap,
        fallback_mat=mat_iron,
        distort=0.12,
        seed=702,
        pin_plane="bottom",
        unbaked_mat_names=unbaked_mat_names,
    )
    bake_objs.extend(term_baked)
    for dobj in term_dyn:
        if dobj.name.endswith("RedTerminal"):
            dobj.name = "NetExt_RedTerminal"
        elif dobj.name.endswith("BlueTerminal"):
            dobj.name = "NetExt_BlueTerminal"

    # Compact Side Salvage Winch Drive Motor seated cleanly on exterior +X bracket shelf
    bake_objs.extend(append_common_part(
        "electric_motor.blend",
        "NetExt_SideMotor",
        location=(0.57, 0.14, 0.50),
        rotation_euler=(0.0, 0.0, math.pi * 0.5),
        scale=(0.40, 0.40, 0.40),
        material_remap=part_mat_remap,
        fallback_mat=mat_rust,
        distort=0.15,
        seed=703,
        pin_plane="bottom",
    ))

    # Analog Pressure Gauge on -X Blender (+X Unity) side cheek
    bake_objs.extend(append_common_part(
        "gauge_round_analog.blend",
        "NetExt_SideGauge",
        location=(-0.545, 0.14, 0.78),
        rotation_euler=(0.0, 0.0, -math.pi * 0.5),
        scale=(0.72, 0.72, 0.72),
        material_remap=part_mat_remap,
        fallback_mat=mat_brass,
        distort=0.15,
        seed=704,
        pin_plane="back",
    ))

    # Fixed Rear Slewing Ring Bearing Seat at Blender (0.0, +0.44, 0.94)
    bm_ring = bmesh.new()
    add_cyl(bm_ring, (0.0, 0.44, 0.90), 0.24, 0.26, 0.08, segs=24)
    add_cyl(bm_ring, (0.0, 0.44, 0.955), 0.21, 0.21, 0.035, segs=24)
    for k in range(12):
        ang = k * (2.0 * math.pi / 12.0)
        add_bolt(bm_ring, (math.cos(ang) * 0.225, 0.44 + math.sin(ang) * 0.225, 0.945), radius=0.011, height=0.012)
    bake_objs.append(create_mesh_obj("NetExt_SlewRingSeat", bm_ring, mat_iron, smooth=True))

    # =========================================================================
    # 4. Animated Rear Slewing Salvage Crane Turret, Jib Boom, Winch & Articulated Claws
    #    SweepArmPivot: Unity (0.00, 0.98, -0.44) -> Blender (0.00, +0.44, 0.98)
    #    All moving crane parts use ao_only_local=True!
    # =========================================================================
    piv_y, piv_z = 0.44, 0.98

    # 4a. Slewing Turret Pedestal (NetExt_ArmTurret)
    bm_tur = bmesh.new()
    # Rotating turret base drum
    add_cyl(bm_tur, (0.0, piv_y, piv_z + 0.02), 0.185, 0.185, 0.09, segs=22)
    # Twin vertical steel winch/boom cheek plates rising on left & right of pivot
    for ox in (-0.11, 0.11):
        add_box(bm_tur, (ox, piv_y + 0.05, piv_z + 0.14), (0.036, 0.30, 0.22))
    # Rear counterweight ballast box on front (+Y side opposite boom? Wait: boom goes +Y, so counterweight is -Y!)
    add_box(bm_tur, (0.0, piv_y - 0.14, piv_z + 0.13), (0.28, 0.12, 0.16))
    # Lower hydraulic luffing strut anchoring boom to turret
    add_cyl(bm_tur, (0.0, piv_y + 0.20, piv_z + 0.02), 0.026, 0.026, 0.28, segs=12,
            rot_euler=(math.radians(62.0), 0.0, 0.0))
    bake_objs.append(create_mesh_obj("NetExt_ArmTurret", bm_tur, mat_mov_iron, smooth=False, bevel_width=0.005))

    # 4b. Tapered Salvage Jib Boom (NetExt_ArmBoom) extending from by=+0.44 to by=+1.06
    bm_boom = bmesh.new()
    # Twin side girder rails extending backward over the 1x3 collection nets
    for ox in (-0.072, 0.072):
        add_box(bm_boom, (ox, piv_y + 0.31, piv_z + 0.09), (0.032, 0.64, 0.095))
    # Top & bottom cross-bracing tie plates along boom
    for by_t in (piv_y + 0.18, piv_y + 0.36, piv_y + 0.54):
        add_box(bm_boom, (0.0, by_t, piv_z + 0.14), (0.175, 0.055, 0.024))
        add_box(bm_boom, (0.0, by_t, piv_z + 0.04), (0.175, 0.055, 0.024))
    # Boom nose head block + grooved hoist pulley sheave at by = +1.02 (directly above GrabberHead!)
    add_box(bm_boom, (0.0, 1.02, piv_z + 0.09), (0.18, 0.12, 0.12))
    add_cyl(bm_boom, (0.0, 1.02, piv_z + 0.11), 0.068, 0.068, 0.048, segs=18,
            rot_euler=(0.0, math.pi * 0.5, 0.0))
    # Hoist wire cable line spanning from winch drum (0, 0.58, 1.16) to boom nose pulley (0, 1.02, 1.14)
    add_pipe_segment(bm_boom, (0.0, 0.58, 1.18), (0.0, 1.02, 1.15), 0.011, segs=8)
    bake_objs.append(create_mesh_obj("NetExt_ArmBoom", bm_boom, mat_mov_steel, smooth=False, bevel_width=0.004))

    # 4c. Hoist Winch Drum (NetExt_WinchDrum)
    # Pivot: Blender (0.0, +0.58, 1.16) -> Unity (0.0, 1.16, -0.58), spins around horizontal X axis!
    wy, wz = 0.58, 1.16
    bm_winch = bmesh.new()
    # Central steel cable drum + end flange discs
    add_cyl(bm_winch, (0.0, wy, wz), 0.056, 0.056, 0.16, segs=18, rot_euler=(0.0, math.pi * 0.5, 0.0))
    for ox in (-0.082, 0.082):
        add_cyl(bm_winch, (ox, wy, wz), 0.088, 0.088, 0.016, segs=20, rot_euler=(0.0, math.pi * 0.5, 0.0))
    # Ribbed cable wraps + 4 radial flange spoke lugs so spinning is visually dramatic!
    for w_off in (-0.05, -0.025, 0.0, 0.025, 0.05):
        add_cyl(bm_winch, (w_off, wy, wz), 0.064, 0.064, 0.014, segs=16, rot_euler=(0.0, math.pi * 0.5, 0.0))
    for k in range(4):
        ang = k * math.pi * 0.5
        add_box(bm_winch, (0.095, wy + math.cos(ang) * 0.052, wz + math.sin(ang) * 0.052),
                (0.016, 0.022, 0.022), rot_euler=(ang, 0.0, 0.0))
    bake_objs.append(create_mesh_obj("NetExt_WinchDrum", bm_winch, mat_mov_winch, smooth=True))

    # 4d. Telescopic Vertical Grabber Shaft & Clevis Yoke (NetExt_GrabberShaft)
    # Centered under GrabberHead: Unity (0.0, 0.88, -1.02) -> Blender (0.0, +1.02, 0.88)
    gy, gz = 1.02, 0.88
    bm_shaft = bmesh.new()
    # Tall telescoping shaft extending up to bz = 1.18 so it never disconnects from boom during dip!
    add_cyl(bm_shaft, (0.0, gy, gz + 0.14), 0.036, 0.036, 0.34, segs=16)
    add_cyl(bm_shaft, (0.0, gy, gz + 0.02), 0.052, 0.052, 0.14, segs=16)
    # Heavy horizontal grapple jaw clevis yoke housing the two claw hinge pins at bx = +-0.075, bz = 0.83
    add_box(bm_shaft, (0.0, gy, gz - 0.045), (0.20, 0.10, 0.065))
    for ox in (-0.075, 0.075):
        add_cyl(bm_shaft, (ox, gy, gz - 0.05), 0.022, 0.022, 0.12, segs=12, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    bake_objs.append(create_mesh_obj("NetExt_GrabberShaft", bm_shaft, mat_mov_steel, smooth=True))

    # 4e. Articulated Left & Right Salvage Grapple Claws (NetExt_ClawLeft, NetExt_ClawRight)
    # ClawLeftPivot  : Unity (-0.075, 0.83, -1.02) -> Blender (+0.075, +1.02, 0.83)
    # ClawRightPivot : Unity (+0.075, 0.83, -1.02) -> Blender (-0.075, +1.02, 0.83)
    # Note: In Blender, bx > 0 is Unity -X (Left), bx < 0 is Unity +X (Right).
    def build_claw(name, hinge_bx, side_sign_bx):
        # side_sign_bx = +1 for ClawLeft (hinge at +0.075, curves outward +X then hooks inward -X toward 0)
        # side_sign_bx = -1 for ClawRight (hinge at -0.075, curves outward -X then hooks inward +X toward 0)
        bm_c = bmesh.new()
        hz = 0.83
        # Knuckle hub at hinge pin
        add_cyl(bm_c, (hinge_bx, gy, hz), 0.028, 0.028, 0.092, segs=14, rot_euler=(math.pi * 0.5, 0.0, 0.0))
        # Upper flared jaw arm angling outward & down
        add_box(bm_c, (hinge_bx + side_sign_bx * 0.042, gy, hz - 0.075), (0.036, 0.115, 0.14),
                rot_euler=(0.0, side_sign_bx * math.radians(-24.0), 0.0))
        # Lower inward-hooking scoop blade
        add_box(bm_c, (hinge_bx + side_sign_bx * 0.028, gy, hz - 0.185), (0.032, 0.135, 0.125),
                rot_euler=(0.0, side_sign_bx * math.radians(32.0), 0.0))
        # 3 interlocking serrated salvage teeth along the inner scoop edge
        for ty in (gy - 0.045, gy, gy + 0.045):
            add_box(bm_c, (hinge_bx - side_sign_bx * 0.014, ty, hz - 0.232), (0.036, 0.022, 0.024),
                    rot_euler=(0.0, side_sign_bx * math.radians(15.0), 0.0))
        bake_objs.append(create_mesh_obj(name, bm_c, mat_mov_hazard, smooth=False, bevel_width=0.004))

    build_claw("NetExt_ClawLeft",  +0.075, +1.0)  # Unity -X (Left)
    build_claw("NetExt_ClawRight", -0.075, -1.0)  # Unity +X (Right)

    # =========================================================================
    # 5. Cycles Contact AO Bake -> Save .blend -> Export .obj -> Previews
    # =========================================================================
    bake_ao_atlas(bake_objs, source_bake_mats)

    blend_path = os.path.join(OUT_DIR, "net_extractor.blend")
    obj_path = os.path.join(OUT_DIR, "net_extractor.obj")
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
        total_tris += sum(max(0, len(p.vertices) - 2) for p in o.data.polygons)
        for v in o.data.vertices:
            w = o.matrix_world @ v.co
            min_v.x = min(min_v.x, w.x)
            min_v.y = min(min_v.y, w.y)
            min_v.z = min(min_v.z, w.z)
            max_v.x = max(max_v.x, w.x)
            max_v.y = max(max_v.y, w.y)
            max_v.z = max(max_v.z, w.z)

    size_v = max_v - min_v
    print(f"[NetExtractor] Exported {obj_path} (parts={len(mesh_objs)}, total_tris={total_tris})")
    print(f"[NetExtractor] Blender BBox: X=[{min_v.x:.3f}, {max_v.x:.3f}] ({size_v.x:.3f}m), "
          f"Y=[{min_v.y:.3f}, {max_v.y:.3f}] ({size_v.y:.3f}m), "
          f"Z=[{min_v.z:.3f}, {max_v.z:.3f}] ({size_v.z:.3f}m)")

    for lname, lloc, lrot, energy, lcol in [
        ("KeySun", (-3.5, -4.5, 5.0), (math.radians(48), 0.0, math.radians(-38)), 3.6, (1.0, 0.96, 0.88)),
        ("FillSun", (4.0, -2.5, 3.8), (math.radians(55), 0.0, math.radians(55)), 1.6, (0.76, 0.88, 1.0)),
        ("RimSun", (0.0, 5.0, 4.2), (math.radians(130), 0.0, 0.0), 1.4, (0.95, 0.90, 0.85)),
    ]:
        ldata = bpy.data.lights.new(lname, type='SUN')
        ldata.energy = energy
        ldata.color = lcol
        lobj = bpy.data.objects.new(lname, ldata)
        bpy.context.collection.objects.link(lobj)
        lobj.location = Vector(lloc)
        lobj.rotation_euler = Euler(lrot, 'XYZ')

    # Hero preview: front-right (+X Unity = -X Blender, +Z Unity = -Y Blender) showing output portal, filter showcase, power switch & crane
    render_preview((-2.4, -2.6, 1.85), (0.0, 0.05, 0.78), os.path.join(OUT_DIR, "preview_hero.png"))
    # Rear preview: salvage crane boom, winch drum, telescopic grabber & articulated pincer claws (+X, +Y Blender)
    render_preview((2.5, 2.7, 1.85), (0.0, 0.35, 0.80), os.path.join(OUT_DIR, "preview_rear.png"))
    print("[NetExtractor] Rendered preview_hero.png and preview_rear.png")


if __name__ == "__main__":
    build_net_extractor()
