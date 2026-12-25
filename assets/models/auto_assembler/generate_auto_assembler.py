import bpy
import bmesh
import math
import os
import sys
import time
from mathutils import Vector, Matrix, Euler

OUT_DIR = r"C:\Users\77578\.gemini\antigravity\scratch\Industrial Raft\assets\models\auto_assembler"
COMMON_PARTS_DIR = r"C:\Users\77578\.gemini\antigravity\scratch\Industrial Raft\assets\models\common_parts"
os.makedirs(OUT_DIR, exist_ok=True)
if COMMON_PARTS_DIR not in sys.path:
    sys.path.insert(0, COMMON_PARTS_DIR)

from parts_lib import append_common_part

# =============================================================================
# Industrial Raft — 3x2 Industrial Auto Assembler (IR_Prefab_AutoAssembler)
#   Footprint: 3x2 Foundations (4.50m W x 3.00m D)
#     Unity X in [-2.25, +2.25], Z in [-1.50, +1.50]
#     Base footpads flush at Z = 0.00m; under-skid cable corridor Z in [0.00, 0.14]
#
#   Coordinate System (VisualRoot = Identity in Unity):
#     Blender (bx, by, bz) -> Unity (-bx, bz, -by)
#     Unity (ux, uy, uz)   -> Blender (-ux, -uz, uy)
#
#   Interface Contracts:
#     - -Z long side (Blender +Y): 4 standard conveyor inputs at Unity X = -1.50, -0.50, +0.50, +1.50
#       -> Blender bx = +1.50, +0.50, -0.50, -1.50, outer mouth at by = +1.486 (flush with +1.50), Z = 0.65m
#     - +Z long side (Blender -Y): 1 centered conveyor output at Unity (0, 0.65, +1.50)
#       -> Blender bx = 0.0, outer mouth at by = -1.486, Z = 0.65m
#     - +X Operator Console (Blender -X):
#       * Assm_RecipeScreen : Unity (2.06, 1.48, 0.0), 1.20m W (Z) x 0.96m H (Y), facing +X Unity (-X Blender)
#       * Assm_ProgressBar  : Unity (2.035, 2.08, 0.0), width 1.12m along Z
#       * Assm_StatusLed    : Caged beacon near Unity (2.04, 1.98, 0.76) -> Blender (-2.04, -0.76, 1.98)
#       * PowerToggle       : Unity (2.08, 1.04,  0.54) -> Blender (-2.08, -0.54, 1.04)
#       * ModeCycle         : Unity (2.08, 1.04,  0.24) -> Blender (-2.08, -0.24, 1.04)
#       * RecipePrev        : Unity (2.08, 1.04, -0.24) -> Blender (-2.08, +0.24, 1.04)
#       * RecipeNext        : Unity (2.08, 1.04, -0.54) -> Blender (-2.08, +0.54, 1.04)
#       * InputBay          : Unity (2.04, 0.92, -1.02) -> Blender (-2.04, +1.02, 0.92)
#       * OutputBay         : Unity (2.04, 0.92,  1.02) -> Blender (-2.04, -1.02, 0.92)
#       * Power Terminals   : Unity (2.14, 0.30, +-0.15) -> Blender (-2.14, -+0.15, 0.30)
#     - Animated Parts (ao_only_local=True or unbaked):
#       * Assm_GantryHead   : Pivot Unity (-0.22, 1.82, -0.08) -> Blender (+0.22, +0.08, 1.82)
#       * Assm_AssemblyArm  : Pivot Unity (-0.22, 1.54, -0.08) -> Blender (+0.22, +0.08, 1.54)
#       * Assm_ToolSpindle  : Pivot Unity (-0.22, 1.18, -0.08) -> Blender (+0.22, +0.08, 1.18)
#       * Assm_WorkTipGlow  : Unbaked glow tip on spindle bottom Unity (-0.22, 1.09, -0.08)
#       * Assm_DriveFlywheel: Pivot Unity (-1.94, 0.86, +0.46) -> Blender (+1.94, -0.46, 0.86), spins around Z
# =============================================================================
CONVEYOR_INNER_W = 0.64
CONVEYOR_OUTER_W = 0.76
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


def make_simple_mat(name, color, metallic=0.2, roughness=0.45, emission=None, emission_strength=0.0):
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
    roughness=0.52,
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
    noise_macro.inputs["Scale"].default_value = 2.6 if style != "wood" else 5.5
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
        mul_freq.inputs[1].default_value = 4.5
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
        map_wood.inputs["Scale"].default_value = (14.0, 1.8, 14.0)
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
    ao_node.inputs["Distance"].default_value = 0.44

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
        z_ao.inputs["From Max"].default_value = 1.45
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
    ao_tint.inputs["A"].default_value = srgb_rgba((0.20, 0.16, 0.14))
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


def create_uv_screen_quad(name, w, h, xform, mat):
    """Create crisp 0..1 UV-mapped display screen facing local -Y (transformed via xform)."""
    bm = bmesh.new()
    v0 = bm.verts.new((-w * 0.5, 0.0, -h * 0.5))
    v1 = bm.verts.new(( w * 0.5, 0.0, -h * 0.5))
    v2 = bm.verts.new(( w * 0.5, 0.0,  h * 0.5))
    v3 = bm.verts.new((-w * 0.5, 0.0,  h * 0.5))
    face = bm.faces.new((v0, v1, v2, v3))

    uv_layer = bm.loops.layers.uv.new("UVMap")
    uvs = [(0.0, 0.0), (1.0, 0.0), (1.0, 1.0), (0.0, 1.0)]
    for loop, uv in zip(face.loops, uvs):
        loop[uv_layer].uv = uv

    bmesh.ops.transform(bm, matrix=xform, verts=bm.verts)
    bm.normal_update()

    expected_out = (xform.to_3x3() @ Vector((0.0, -1.0, 0.0))).normalized()
    if face.normal.dot(expected_out) < 0.0:
        face.normal_flip()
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


def add_bolt(bm, center, radius=0.016, height=0.014, rot_euler=(0, 0, 0)):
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


def add_hollow_ring_y(bm, center, r_outer, r_inner, thickness, segs=24):
    cx, cy, cz = center
    y0, y1 = cy - thickness * 0.5, cy + thickness * 0.5
    o0, o1, i0, i1 = [], [], [], []
    for k in range(segs):
        ang = 2.0 * math.pi * k / segs
        ca, sa = math.cos(ang), math.sin(ang)
        o0.append(bm.verts.new((cx + r_outer * ca, y0, cz + r_outer * sa)))
        o1.append(bm.verts.new((cx + r_outer * ca, y1, cz + r_outer * sa)))
        i0.append(bm.verts.new((cx + r_inner * ca, y0, cz + r_inner * sa)))
        i1.append(bm.verts.new((cx + r_inner * ca, y1, cz + r_inner * sa)))
    for k in range(segs):
        n = (k + 1) % segs
        bm.faces.new((o0[k], o0[n], o1[n], o1[k]))
        bm.faces.new((i0[n], i0[k], i1[k], i1[n]))
        bm.faces.new((o1[k], o1[n], i1[n], i1[k]))
        bm.faces.new((i0[k], i0[n], o0[n], o0[k]))


def bake_ao_atlas(bake_objs, source_mats):
    t0 = time.time()
    print(f"[AutoAssembler] Smart-UV packing {len(bake_objs)} parts into {BAKE_RES}x{BAKE_RES} AO atlas...")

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

    print("[AutoAssembler] Baking Cycles Contact AO + Vertical Grime Atlas (1024x1024)...")
    bpy.ops.object.bake(type='EMIT')

    ao_path = os.path.join(OUT_DIR, "auto_assembler_ao.png")
    img_ao.filepath_raw = ao_path
    img_ao.file_format = 'PNG'
    img_ao.save()

    for mat in source_mats:
        nt = mat.node_tree
        out = nt.nodes.get("MatOutput")
        bsdf = nt.nodes.get("MainBSDF")
        if out is not None and bsdf is not None:
            nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])

    print(f"[AutoAssembler] Baked Contact AO atlas in {time.time() - t0:.1f}s -> {ao_path}")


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
        bg.inputs[0].default_value = (0.14, 0.21, 0.29, 1.0)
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


def build_auto_assembler():
    clear_scene()

    # =========================================================================
    # Materials
    # =========================================================================
    mat_iron = make_stylized_bake_mat("Mat_CastIron", (0.20, 0.22, 0.26), metallic=0.74, roughness=0.46, style="metal")
    mat_steel = make_stylized_bake_mat("Mat_WeatheredSteel", (0.50, 0.54, 0.58), metallic=0.82, roughness=0.36, style="metal")
    mat_hull = make_stylized_bake_mat("Mat_AssemblerHull", (0.18, 0.37, 0.42), metallic=0.22, roughness=0.44, style="metal")
    mat_accent = make_stylized_bake_mat("Mat_RustOrange", (0.68, 0.29, 0.14), metallic=0.16, roughness=0.44, style="metal")
    mat_wood = make_stylized_bake_mat("Mat_Driftwood", (0.48, 0.33, 0.19), metallic=0.00, roughness=0.82, style="wood")
    mat_hazard = make_stylized_bake_mat("Mat_HazardYellow", (0.88, 0.65, 0.12), metallic=0.10, roughness=0.46, style="hazard")
    mat_brass = make_stylized_bake_mat("Mat_Brass", (0.80, 0.62, 0.24), metallic=0.88, roughness=0.28, style="metal")
    mat_dark = make_stylized_bake_mat("Mat_DarkConsole", (0.13, 0.15, 0.18), metallic=0.24, roughness=0.44, style="metal")
    mat_rubber = make_stylized_bake_mat("Mat_Rubber", (0.11, 0.12, 0.13), metallic=0.02, roughness=0.84, style="metal")
    mat_dial = make_stylized_bake_mat("Mat_InstrumentDial", (0.86, 0.83, 0.74), metallic=0.00, roughness=0.26, style="metal")

    # Moving-part materials (ao_only_local=True so stationary neighbor shadows don't bake onto moving meshes)
    mat_mov_hazard = make_stylized_bake_mat("Mat_MovingHazard", (0.88, 0.65, 0.12), metallic=0.12, roughness=0.44, style="hazard", ao_only_local=True)
    mat_mov_chrome = make_stylized_bake_mat("Mat_ChromeRod", (0.76, 0.80, 0.85), metallic=0.92, roughness=0.18, style="metal", ao_only_local=True)
    mat_mov_iron = make_stylized_bake_mat("Mat_MovingIron", (0.22, 0.25, 0.29), metallic=0.76, roughness=0.42, style="metal", ao_only_local=True)
    mat_mov_flywheel = make_stylized_bake_mat("Mat_FlywheelRed", (0.64, 0.18, 0.14), metallic=0.22, roughness=0.42, style="metal", ao_only_local=True)

    source_bake_mats = [
        mat_iron, mat_steel, mat_hull, mat_accent, mat_wood, mat_hazard,
        mat_brass, mat_dark, mat_rubber, mat_dial,
        mat_mov_hazard, mat_mov_chrome, mat_mov_iron, mat_mov_flywheel,
    ]

    # Dynamic / Unbaked Materials (raw UV0 preserved in Unity!)
    mat_screen = make_simple_mat("Mat_RecipeScreen", (0.04, 0.14, 0.20), metallic=0.04, roughness=0.18,
                                 emission=(0.08, 0.42, 0.56), emission_strength=1.4)
    mat_progress = make_simple_mat("Mat_ProgressBar", (0.14, 0.88, 0.98), metallic=0.06, roughness=0.22,
                                   emission=(0.14, 0.88, 0.98), emission_strength=1.6)
    mat_led = make_simple_mat("Mat_StatusLed", (0.16, 0.96, 0.58), metallic=0.05, roughness=0.18,
                              emission=(0.16, 0.96, 0.58), emission_strength=1.8)
    mat_work_glow = make_simple_mat("Mat_WorkGlow", (0.24, 0.88, 1.00), metallic=0.05, roughness=0.15,
                                    emission=(0.24, 0.88, 1.00), emission_strength=2.4)
    mat_btn_power = make_simple_mat("Mat_BtnPower", (0.86, 0.22, 0.16), metallic=0.18, roughness=0.38,
                                    emission=(0.22, 0.03, 0.02), emission_strength=0.6)
    mat_btn_mode = make_simple_mat("Mat_BtnMode", (0.20, 0.68, 0.92), metallic=0.18, roughness=0.38,
                                   emission=(0.04, 0.16, 0.24), emission_strength=0.7)
    mat_btn_page = make_simple_mat("Mat_BtnPage", (0.76, 0.80, 0.84), metallic=0.45, roughness=0.32)
    mat_red = make_simple_mat("Mat_RedTerminal", (0.86, 0.18, 0.15), metallic=0.38, roughness=0.38)
    mat_blue = make_simple_mat("Mat_BlueTerminal", (0.16, 0.44, 0.88), metallic=0.38, roughness=0.38)

    unbaked_mat_names = {
        "Mat_StatusLed", "Mat_ProgressBar", "Mat_RedTerminal", "Mat_BlueTerminal",
    }
    part_mat_remap = {
        "Mat_PartHull": mat_hull,
        "Mat_PartIron": mat_iron,
        "Mat_PartSteel": mat_steel,
        "Mat_PartDark": mat_dark,
        "Mat_PartBrass": mat_brass,
        "Mat_PartRubber": mat_rubber,
        "Mat_PartDial": mat_dial,
        "Mat_PartRed": mat_accent,
        "Mat_PartGreen": mat_hull,
        "Mat_PartYellow": mat_hazard,
        "Mat_StatusLed": mat_led,
        "Mat_ProgressBar": mat_progress,
        "Mat_RedTerminal": mat_red,
        "Mat_BlueTerminal": mat_blue,
    }

    bake_objs = []

    # =========================================================================
    # 1. Heavy 3x2 Cast-Iron I-Beam Skid Base (Z: 0.00..0.28, cable clearance [0.00, 0.14])
    # =========================================================================
    bm_skid = bmesh.new()
    # 8 bolted cast-iron corner/mid footpads flush at Z = 0.00
    for fx in (-1.94, -0.65, 0.65, 1.94):
        for fy in (-1.22, 1.22):
            add_box(bm_skid, (fx, fy, 0.024), (0.30, 0.30, 0.048))
            add_box(bm_skid, (fx, fy, 0.094), (0.20, 0.20, 0.092))
            for bx in (fx - 0.105, fx + 0.105):
                for by in (fy - 0.105, fy + 0.105):
                    add_bolt(bm_skid, (bx, by, 0.055), radius=0.014, height=0.012)

    # Longitudinal front & rear I-beams along X (Y = +-1.24, X: -2.14 .. +2.14, Z: 0.14 .. 0.26)
    for sy in (-1.24, 1.24):
        add_box(bm_skid, (0.0, sy, 0.20), (4.26, 0.06, 0.12))
        add_box(bm_skid, (0.0, sy, 0.148), (4.30, 0.18, 0.024))
        add_box(bm_skid, (0.0, sy, 0.252), (4.30, 0.18, 0.024))
        for rx in (-1.80, -1.20, -0.60, 0.0, 0.60, 1.20, 1.80):
            add_bolt(bm_skid, (rx, sy + (0.095 if sy > 0 else -0.095), 0.20),
                     radius=0.015, height=0.014, rot_euler=(math.pi * 0.5, 0.0, 0.0))

    # Transverse cross I-beams along Y (X = -2.06, -1.00, 0.0, +1.00, +2.06)
    for cx in (-2.06, -1.00, 0.0, 1.00, 2.06):
        add_box(bm_skid, (cx, 0.0, 0.20), (0.12, 2.40, 0.12))
    # Outer side apron flanges
    for sx, sgn in ((-2.13, -1.0), (2.13, 1.0)):
        add_box(bm_skid, (sx, 0.0, 0.20), (0.06, 2.66, 0.12))
        for ry in (-1.00, -0.50, 0.0, 0.50, 1.00):
            add_bolt(bm_skid, (sx + sgn * 0.036, ry, 0.20), radius=0.015, height=0.014,
                     rot_euler=(0.0, math.pi * 0.5, 0.0))

    bake_objs.append(create_mesh_obj("Assm_SkidBase", bm_skid, mat_iron, smooth=False, bevel_width=0.007))

    # Ribbed Steel Deck Plate (Z: 0.23..0.28, matches conveyor_portal footplate Z=0.28!)
    bm_deck = bmesh.new()
    add_box(bm_deck, (0.0, 0.0, 0.255), (4.24, 2.58, 0.05))
    for rx in (-1.45, 0.0, 1.45):
        add_box(bm_deck, (rx, 0.0, 0.284), (0.055, 2.48, 0.010))
        for ry in (-0.95, 0.0, 0.95):
            add_bolt(bm_deck, (rx, ry, 0.292), radius=0.013, height=0.009)
    bake_objs.append(create_mesh_obj("Assm_DeckPlate", bm_deck, mat_steel, smooth=False, bevel_width=0.006))

    # Raft Driftwood Maintenance Planks on Front Apron (-Y) & Left Motor Service Deck (+X)
    bm_wood = bmesh.new()
    for p in range(3):
        py = -1.04 - p * 0.115
        add_box(bm_wood, (-1.05, py, 0.298), (1.16, 0.10, 0.034))
        add_box(bm_wood, ( 1.05, py, 0.298), (1.16, 0.10, 0.034))
    for p in range(2):
        px = 1.88 + p * 0.12
        add_box(bm_wood, (px, 0.15, 0.298), (0.105, 1.95, 0.034))
    bake_objs.append(create_mesh_obj("Assm_DriftwoodDeck", bm_wood, mat_wood, smooth=False, bevel_width=0.005))

    # Skid Side Hazard Bumper Trim
    bm_haz_skid = bmesh.new()
    add_box(bm_haz_skid, (-2.165, 0.0, 0.235), (0.026, 2.54, 0.072))
    add_box(bm_haz_skid, ( 2.165, 0.0, 0.235), (0.026, 2.54, 0.072))
    add_box(bm_haz_skid, (-1.20, -1.335, 0.235), (1.42, 0.026, 0.072))
    add_box(bm_haz_skid, ( 1.20, -1.335, 0.235), (1.42, 0.026, 0.072))
    bake_objs.append(create_mesh_obj("Assm_SkidHazard", bm_haz_skid, mat_hazard, smooth=False, bevel_width=0.003))

    # =========================================================================
    # 2. 4 Rear Conveyor Input Portals (+Y Blender = -Z Unity) + 1 Front Output (-Y Blender = +Z Unity)
    # =========================================================================
    # Rear 4 inputs at Unity X = -1.50, -0.50, +0.50, +1.50 -> Blender bx = +1.50, +0.50, -0.50, -1.50
    in_bxs = (1.50, 0.50, -0.50, -1.50)
    for idx, bx in enumerate(in_bxs):
        bake_objs.extend(append_common_part(
            "conveyor_portal.blend",
            f"Assm_InPort_{idx}",
            location=(bx, 1.126, 0.0),
            rotation_euler=(0.0, 0.0, math.pi * 0.5),
            material_remap=part_mat_remap,
            fallback_mat=mat_steel,
        ))

    # Front centered output at Unity (0, 0.65, +1.50) -> Blender (0, -1.126, 0)
    bake_objs.extend(append_common_part(
        "conveyor_portal.blend",
        "Assm_OutPort",
        location=(0.0, -1.126, 0.0),
        rotation_euler=(0.0, 0.0, -math.pi * 0.5),
        material_remap=part_mat_remap,
        fallback_mat=mat_steel,
    ))

    # =========================================================================
    # 3. Marine-Teal CNC Workbed, Precision Fixture Table & Feed/Discharge Chutes
    #    Spans Blender bx in [-1.62, +1.84], by in [-0.88, +1.12], bz in [0.28, 0.80]
    # =========================================================================
    bm_bed = bmesh.new()
    # Heavy bolted main machine bed cabinet (bx center +0.12, width 3.44 -> [-1.60, +1.84])
    add_box(bm_bed, (0.12, 0.14, 0.52), (3.42, 1.94, 0.48))
    # Rear intake bulkhead fairing tying all 4 input portals smoothly into the workbed
    add_box(bm_bed, (0.0, 1.06, 0.46), (3.62, 0.22, 0.36))
    # External vertical stiffener ribs along front & rear faces of bed
    for rx in (-1.40, -0.70, 0.70, 1.40):
        add_box(bm_bed, (rx, -0.84, 0.52), (0.075, 0.045, 0.44))
        for bz in (0.36, 0.68):
            add_bolt(bm_bed, (rx, -0.87, bz), radius=0.013, height=0.012, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    # Front recessed maintenance access louvers flanking the output chute
    for sx in (-1.05, 1.05):
        add_box(bm_bed, (sx, -0.835, 0.52), (0.58, 0.032, 0.34))
        for lv in range(4):
            add_box(bm_bed, (sx, -0.855, 0.41 + lv * 0.072), (0.46, 0.018, 0.028))
    # Protective low splash lip around workbed perimeter (open at front discharge and rear inputs)
    add_box(bm_bed, (1.80, 0.14, 0.82), (0.08, 1.92, 0.14))
    add_box(bm_bed, (-1.56, 0.14, 0.82), (0.08, 1.92, 0.14))
    add_box(bm_bed, (-1.04, -0.79, 0.82), (1.06, 0.08, 0.14))
    add_box(bm_bed, ( 1.12, -0.79, 0.82), (1.28, 0.08, 0.14))

    bake_objs.append(create_mesh_obj("Assm_WorkbedHull", bm_bed, mat_hull, smooth=False, bevel_width=0.008))

    # Machined Steel CNC T-Slot Workplate, Workpiece Clamps & Conveyor Roller Beds
    bm_table = bmesh.new()
    # Raised T-slot machined CNC platen right under gantry center (bx: -1.16..+1.52, by: -0.52..+0.68, bz: 0.76..0.82)
    add_box(bm_table, (0.20, 0.08, 0.79), (2.64, 1.18, 0.06))
    # 5 longitudinal machined T-slot guide ribs along X
    for gy in (-0.36, -0.14, 0.08, 0.30, 0.52):
        add_box(bm_table, (0.20, gy, 0.828), (2.54, 0.044, 0.018))
    # Twin pneumatic workpiece clamping jaws flanking the central assembly jig (bx = +0.22, by = +0.08)
    for sgn_y in (-1.0, 1.0):
        cy = 0.08 + sgn_y * 0.28
        add_box(bm_table, (0.22, cy, 0.875), (0.72, 0.085, 0.09))
        add_box(bm_table, (0.22, cy - sgn_y * 0.05, 0.865), (0.64, 0.032, 0.065))
        for cx in (-0.08, 0.52):
            add_cyl(bm_table, (cx, cy + sgn_y * 0.09, 0.875), 0.032, 0.032, 0.12, segs=12,
                    rot_euler=(math.pi * 0.5, 0.0, 0.0))

    # 4 Rear Input Feed Troughs connecting portals (by = +1.126) onto CNC workplate (by = +0.66)
    for bx in in_bxs:
        add_box(bm_table, (bx, 0.90, 0.625), (0.68, 0.48, 0.05))
        for sgn in (-1.0, 1.0):
            add_box(bm_table, (bx + sgn * 0.35, 0.90, 0.72), (0.048, 0.48, 0.16))
        # Input rollers flush at Z = 0.65m inside each portal
        for ry in (1.20, 1.32, 1.43):
            add_cyl(bm_table, (bx, ry, CONVEYOR_SURFACE_Z - 0.030), 0.030, 0.030, CONVEYOR_INNER_W - 0.03,
                    segs=14, rot_euler=(0.0, math.pi * 0.5, 0.0))
        for ry in (0.78, 0.96):
            add_cyl(bm_table, (bx, ry, 0.695), 0.026, 0.026, 0.60, segs=12,
                    rot_euler=(0.0, math.pi * 0.5, 0.0))

    # Front Centered Output Discharge Chute connecting CNC table (by = -0.52) to Output Portal (by = -1.126)
    # Clean top clearance at Unity (0, 0.72, +1.18) -> Blender (0, -1.18, 0.72) for AssemblerOutputPreview!
    add_box(bm_table, (0.0, -0.82, 0.595), (0.72, 0.64, 0.055))
    for sgn in (-1.0, 1.0):
        add_box(bm_table, (sgn * 0.365, -0.84, 0.70), (0.052, 0.62, 0.17))
    for ry in (-0.64, -0.78, -0.92, -1.05, -1.20, -1.32, -1.43):
        add_cyl(bm_table, (0.0, ry, CONVEYOR_SURFACE_Z - 0.030), 0.030, 0.030, CONVEYOR_INNER_W - 0.03,
                segs=14, rot_euler=(0.0, math.pi * 0.5, 0.0))

    bake_objs.append(create_mesh_obj("Assm_WorktableAndChutes", bm_table, mat_steel, smooth=False, bevel_width=0.005))

    # =========================================================================
    # 4. Twin Heavy-Duty Gantry Columns, Bridged Overhead Rail, Gear Rack & Drag Chain
    #    Columns at Blender bx = +1.76 (Unity -1.76) and bx = -1.32 (Unity +1.32), by = +0.08
    #    Span center = bx +0.22 (Unity -0.22), Overhead rail Z: 1.92 .. 2.18
    # =========================================================================
    g_y = 0.08
    bm_gantry = bmesh.new()
    for sx, sgn in ((-1.32, -1.0), (1.76, 1.0)):
        # Heavy H-beam column rising from deck Z=0.28 to Z=2.18
        add_box(bm_gantry, (sx, g_y, 1.23), (0.10, 0.32, 1.90))
        add_box(bm_gantry, (sx - 0.095, g_y, 1.23), (0.042, 0.38, 1.90))
        add_box(bm_gantry, (sx + 0.095, g_y, 1.23), (0.042, 0.38, 1.90))
        # Wide bolted footplate on workbed / deck
        add_box(bm_gantry, (sx, g_y, 0.31), (0.34, 0.52, 0.06))
        for by in (g_y - 0.18, g_y + 0.18):
            add_bolt(bm_gantry, (sx + sgn * 0.12, by, 0.35), radius=0.016, height=0.014)
        # Front & rear A-frame buttress legs leaning INWARD from workbed up into column
        for by_sgn in (-1.0, 1.0):
            add_box(bm_gantry, (sx, g_y + by_sgn * 0.28, 1.06), (0.12, 0.11, 0.56),
                    rot_euler=(by_sgn * math.radians(24.0), 0.0, 0.0))
        # Upper diagonal knee brace supporting bridge beam
        add_box(bm_gantry, (sx - sgn * 0.24, g_y, 1.82), (0.38, 0.16, 0.10),
                rot_euler=(0.0, sgn * math.radians(38.0), 0.0))

    # Bridged Twin-Web Overhead Gantry Beam (bx: -1.46 .. +1.90, length 3.36m, center +0.22)
    add_box(bm_gantry, (0.22, g_y - 0.15, 2.05), (3.36, 0.08, 0.24))
    add_box(bm_gantry, (0.22, g_y + 0.15, 2.05), (3.36, 0.08, 0.24))
    add_box(bm_gantry, (0.22, g_y, 2.18), (3.42, 0.42, 0.048))
    add_box(bm_gantry, (0.22, g_y, 1.92), (3.42, 0.42, 0.042))
    # Vertical rib webs & end-cap bolts along bridge beam
    for bx in (-1.20, -0.60, 0.0, 0.60, 1.20, 1.65):
        for sy_b in (g_y - 0.195, g_y + 0.195):
            add_bolt(bm_gantry, (bx, sy_b, 2.05), radius=0.016, height=0.014,
                     rot_euler=(math.pi * 0.5, 0.0, 0.0))
    # End-stop rubber bumpers inside rail ends
    for ex in (-1.14, 1.58):
        add_box(bm_gantry, (ex, g_y, 1.84), (0.06, 0.28, 0.10))

    bake_objs.append(create_mesh_obj("Assm_GantryFrame", bm_gantry, mat_iron, smooth=False, bevel_width=0.007))

    # Overhead Gantry Hazard Warning Bands
    bm_gan_haz = bmesh.new()
    add_box(bm_gan_haz, (0.22, g_y - 0.20, 2.05), (2.78, 0.020, 0.13))
    add_box(bm_gan_haz, (0.22, g_y + 0.20, 2.05), (2.78, 0.020, 0.13))
    bake_objs.append(create_mesh_obj("Assm_GantryHazard", bm_gan_haz, mat_hazard, smooth=False, bevel_width=0.003))

    # Precision Machined Linear Guide Rails + Brass Rack + Segmented Top Cable Drag Chain
    bm_rails = bmesh.new()
    for ry in (g_y - 0.14, g_y + 0.14):
        add_cyl(bm_rails, (0.22, ry, 1.875), 0.026, 0.026, 2.86, segs=16, rot_euler=(0.0, math.pi * 0.5, 0.0))
    bake_objs.append(create_mesh_obj("Assm_LinearRails", bm_rails, mat_steel, smooth=True))

    bm_rack = bmesh.new()
    add_box(bm_rack, (0.22, g_y, 1.895), (2.82, 0.055, 0.028))
    for k in range(32):
        tx = -1.14 + k * 0.088
        add_box(bm_rack, (tx, g_y, 1.876), (0.036, 0.058, 0.018))
    # Brass pneumatic lines running along rear gantry column down to workbed
    add_pipe_polyline(bm_rack, [
        (1.66, g_y + 0.22, 2.16), (1.66, g_y + 0.22, 0.84), (1.35, g_y + 0.22, 0.84),
    ], 0.018, segs=10)
    add_pipe_polyline(bm_rack, [
        (1.58, g_y + 0.22, 2.16), (1.58, g_y + 0.22, 0.78), (1.35, g_y + 0.22, 0.78),
    ], 0.016, segs=10)
    bake_objs.append(create_mesh_obj("Assm_BrassRackAndPipes", bm_rack, mat_brass, smooth=True))

    # Top Segmented Rubber Cable Drag Chain seated cleanly in a low-profile gantry trough
    bm_chain = bmesh.new()
    # Guide trough tray along top of gantry beam
    add_box(bm_chain, (0.22, g_y, 2.215), (2.72, 0.16, 0.022))
    for i in range(18):
        cx = -1.04 + i * 0.074
        add_box(bm_chain, (cx, g_y, 2.248), (0.052, 0.11, 0.044))
    # Compact U-bend loop & fixed upper junction mast anchored solidly onto the gantry top
    for i in range(6):
        ang = math.radians(i * 30.0)
        cx = 0.25 + math.sin(ang) * 0.085
        cz = 2.248 + (1.0 - math.cos(ang)) * 0.058
        add_box(bm_chain, (cx, g_y, cz), (0.046, 0.105, 0.038), rot_euler=(0.0, ang, 0.0))
    for i in range(9):
        cx = 0.22 - i * 0.072
        add_box(bm_chain, (cx, g_y, 2.362), (0.050, 0.105, 0.038))
    # Rear fixed anchor stanchion tying upper drag-chain end down to gantry beam
    add_box(bm_chain, (-0.42, g_y, 2.295), (0.08, 0.14, 0.16))
    bake_objs.append(create_mesh_obj("Assm_CableDragChain", bm_chain, mat_rubber, smooth=False, bevel_width=0.003))

    # =========================================================================
    # 5. Side TEFC Electric Drive Motor & Rotating Spoked Flywheel (+X Blender = -X Unity)
    # =========================================================================
    # Raised motor plinth on +X side (bx = 1.94, by = -0.84, bz: 0.28..0.68)
    bm_mbase = bmesh.new()
    add_box(bm_mbase, (1.94, -0.84, 0.48), (0.42, 0.56, 0.40))
    add_box(bm_mbase, (1.94, -0.84, 0.69), (0.46, 0.60, 0.032))
    # Drive belt housing connecting motor shaft up to side drive pulley / gearbox
    add_box(bm_mbase, (1.82, -0.46, 0.86), (0.12, 0.18, 0.22))
    add_cyl(bm_mbase, (1.86, -0.46, 0.86), 0.042, 0.042, 0.22, segs=14, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    # V-belt linking motor pulley (1.94, -0.56, 0.86) to upper tensioner pulley (1.82, -0.22, 1.24)
    add_box(bm_mbase, (1.94, -0.38, 1.05), (0.045, 0.52, 0.036), rot_euler=(math.radians(48.0), 0.0, 0.0))
    add_cyl(bm_mbase, (1.88, -0.20, 1.24), 0.095, 0.095, 0.065, segs=18, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    bake_objs.append(create_mesh_obj("Assm_MotorMount", bm_mbase, mat_dark, smooth=False, bevel_width=0.005))

    # Reusable TEFC Electric Motor seated on plinth (feet bottom Z=0.706 -> center Z=0.86)
    bake_objs.extend(append_common_part(
        "electric_motor.blend",
        "Assm_DriveMotor",
        location=(1.94, -0.84, 0.86),
        rotation_euler=(0.0, 0.0, 0.0),
        scale=(0.60, 0.60, 0.60),
        material_remap=part_mat_remap,
        fallback_mat=mat_accent,
        distort=0.15,
        seed=611,
        pin_plane="bottom",
    ))

    # Analog Load Gauge mounted on front face of left gantry column (+X Blender = -X Unity)
    bake_objs.extend(append_common_part(
        "gauge_round_analog.blend",
        "Assm_LoadGauge",
        location=(1.76, -0.14, 1.46),
        rotation_euler=(0.0, 0.0, 0.0),
        scale=(0.88, 0.88, 0.88),
        material_remap=part_mat_remap,
        fallback_mat=mat_brass,
        distort=0.20,
        seed=612,
        pin_plane="back",
    ))

    # Rotating Spoked Industrial Drive Flywheel (Assm_DriveFlywheel)
    # Exact Pivot: Blender (+1.94, -0.46, 0.86) -> Unity (-1.94, 0.86, +0.46), rotates around local Z (Blender Y)!
    fw_x, fw_y, fw_z = 1.94, -0.46, 0.86
    bm_fw = bmesh.new()
    add_hollow_ring_y(bm_fw, (fw_x, fw_y, fw_z), 0.24, 0.185, 0.075, segs=28)
    add_cyl(bm_fw, (fw_x, fw_y, fw_z), 0.068, 0.068, 0.095, segs=18, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    for sp in range(5):
        ang = sp * (2.0 * math.pi / 5.0)
        sx = fw_x + math.cos(ang) * 0.12
        sz = fw_z + math.sin(ang) * 0.12
        add_box(bm_fw, (sx, fw_y, sz), (0.14, 0.036, 0.042), rot_euler=(0.0, -ang, 0.0))
    # Balance bolts around rim so rotation is super legible!
    for b in range(5):
        ang = b * (2.0 * math.pi / 5.0) + 0.32
        add_bolt(bm_fw, (fw_x + math.cos(ang) * 0.212, fw_y - 0.042, fw_z + math.sin(ang) * 0.212),
                 radius=0.014, height=0.014, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    bake_objs.append(create_mesh_obj("Assm_DriveFlywheel", bm_fw, mat_mov_flywheel, smooth=True))

    # =========================================================================
    # 6. Animated Overhead CNC Gantry Head, Press Arm & Rotary Tool Spindle
    #    Home Center: Blender (+0.22, +0.08, Z) -> Unity (-0.22, Z, -0.08)
    # =========================================================================
    gh_x, gh_y, gh_z = 0.22, g_y, 1.82
    bm_gh = bmesh.new()
    # Heavy hazard-painted CNC saddle carriage hugging the twin rails
    add_box(bm_gh, (gh_x, gh_y, gh_z), (0.48, 0.44, 0.22))
    # 4 machined linear-bearing pillow blocks gripping the rails at gy +- 0.14
    for ox in (-0.18, 0.18):
        for oy in (-0.14, 0.14):
            add_box(bm_gh, (gh_x + ox, gh_y + oy, 1.875), (0.11, 0.095, 0.095))
    # Twin side servo canisters on carriage front/back
    for oy in (-0.24, 0.24):
        add_cyl(bm_gh, (gh_x + 0.12, gh_y + oy, gh_z + 0.02), 0.055, 0.055, 0.10, segs=16,
                rot_euler=(math.pi * 0.5, 0.0, 0.0))
    # Lower spindle guide collar
    add_cyl(bm_gh, (gh_x, gh_y, gh_z - 0.13), 0.115, 0.105, 0.07, segs=20)
    bake_objs.append(create_mesh_obj("Assm_GantryHead", bm_gh, mat_mov_hazard, smooth=False, bevel_width=0.006))

    # Vertical Hydraulic Press / CNC Assembly Arm (Assm_AssemblyArm)
    # Pivot: Blender (+0.22, +0.08, 1.54) -> Unity (-0.22, 1.54, -0.08)
    # Vertical stroke = -0.24m takes tip from bz=1.09 down to bz=0.85 (clears workplate bz=0.82!)
    bm_arm = bmesh.new()
    # Main central chrome hydraulic quill ram (bz: 1.24 .. 1.94 so top never pulls out of carriage!)
    add_cyl(bm_arm, (gh_x, gh_y, 1.59), 0.056, 0.056, 0.70, segs=20)
    # Twin auxiliary chrome guide rods flanking quill
    for ox in (-0.115, 0.115):
        add_cyl(bm_arm, (gh_x + ox, gh_y, 1.62), 0.022, 0.022, 0.62, segs=14)
    # Heavy lower press yoke & spindle bearing housing (bz: 1.24 .. 1.38)
    add_box(bm_arm, (gh_x, gh_y, 1.33), (0.30, 0.20, 0.11))
    add_cyl(bm_arm, (gh_x, gh_y, 1.255), 0.095, 0.082, 0.075, segs=20)
    # Twin side hydraulic actuator bumps
    for ox in (-0.115, 0.115):
        add_cyl(bm_arm, (gh_x + ox, gh_y, 1.39), 0.036, 0.036, 0.06, segs=12)
    bake_objs.append(create_mesh_obj("Assm_AssemblyArm", bm_arm, mat_mov_chrome, smooth=True))

    # Rotary Precision Tool Spindle / 3-Jaw Chuck (Assm_ToolSpindle)
    # Pivot: Blender (+0.22, +0.08, 1.18) -> Unity (-0.22, 1.18, -0.08), spins around local Y (Blender Z)!
    sp_z = 1.18
    bm_sp = bmesh.new()
    # Knurled chuck body + fluted collet cone
    add_cyl(bm_sp, (gh_x, gh_y, sp_z + 0.025), 0.072, 0.076, 0.055, segs=18)
    add_cyl(bm_sp, (gh_x, gh_y, sp_z - 0.028), 0.032, 0.064, 0.058, segs=12)
    # 3 distinct radial chuck jaws & angled welding/milling prongs so rotation is unmistakable!
    for k in range(3):
        ang = k * (2.0 * math.pi / 3.0)
        ca, sa = math.cos(ang), math.sin(ang)
        add_box(bm_sp, (gh_x + ca * 0.072, gh_y + sa * 0.072, sp_z + 0.015), (0.044, 0.022, 0.056),
                rot_euler=(0.0, 0.0, ang))
        add_box(bm_sp, (gh_x + ca * 0.042, gh_y + sa * 0.042, sp_z - 0.050), (0.022, 0.016, 0.062),
                rot_euler=(sa * math.radians(-22.0), ca * math.radians(22.0), ang))
    # Central machining tip shank
    add_cyl(bm_sp, (gh_x, gh_y, sp_z - 0.068), 0.012, 0.022, 0.046, segs=12)
    bake_objs.append(create_mesh_obj("Assm_ToolSpindle", bm_sp, mat_mov_iron, smooth=True))

    # Unbaked Emissive Work Tip Glow on spindle bottom (Blender (+0.22, +0.08, 1.092))
    bm_glow = bmesh.new()
    add_cyl(bm_glow, (gh_x, gh_y, 1.092), 0.008, 0.022, 0.026, segs=12)
    create_mesh_obj("Assm_WorkTipGlow", bm_glow, mat_work_glow, smooth=True)

    # =========================================================================
    # 7. +X Side Operator Console (Blender -X), 3D Recipe Screen, Buttons, Bins & Power Block
    # =========================================================================
    # Lower Side Console Pedestal Cabinet:
    # Full-width lower skirt (bz: 0.28..0.68) + center console core (by: -0.76..+0.76, bz: 0.68..0.98)
    # so the two manual bins at by = +-1.02 remain 100% open, hollow pockets with zero clipping!
    bm_con = bmesh.new()
    add_box(bm_con, (-1.84, 0.0, 0.48), (0.36, 2.52, 0.40))
    add_box(bm_con, (-1.84, 0.0, 0.83), (0.36, 1.52, 0.30))
    # Backing bulkheads strictly BEHIND the manual bins (bx in [-1.88, -1.66])
    for by_b in (-1.02, 1.02):
        add_box(bm_con, (-1.77, by_b, 0.88), (0.22, 0.50, 0.42))
    # Sloped upper button desk shelf protruding slightly to bx = -2.10 (bz: 0.96..1.02, by: -0.74..+0.74)
    add_box(bm_con, (-1.98, 0.0, 0.99), (0.28, 1.48, 0.065))
    # Heavy Monitor Backbox & Protective Sun-Visor Bezel (screen at bx = -2.060, bezel front at bx = -2.054)
    add_box(bm_con, (-1.965, 0.0, 1.48), (0.175, 1.36, 1.12))
    # Outer bezel frame ribs around screen opening (by in [-0.60, +0.60], bz in [1.00, 1.96])
    add_box(bm_con, (-2.055, 0.0, 2.005), (0.12, 1.38, 0.09))   # top sun visor brow
    add_box(bm_con, (-2.030, 0.0, 0.985), (0.07, 1.36, 0.055))  # bottom sill
    add_box(bm_con, (-2.040, -0.64, 1.48), (0.085, 0.08, 1.04)) # right cheek (+Z Unity)
    add_box(bm_con, (-2.040,  0.64, 1.48), (0.085, 0.08, 1.04)) # left cheek (-Z Unity)
    # Recessed Progress Bar Housing directly above monitor visor (bz = 2.09, by in [-0.62, +0.62])
    add_box(bm_con, (-1.99, 0.0, 2.09), (0.075, 1.24, 0.115))
    add_box(bm_con, (-2.03, 0.0, 2.140), (0.044, 1.24, 0.022))
    add_box(bm_con, (-2.03, 0.0, 2.040), (0.044, 1.24, 0.022))
    add_box(bm_con, (-2.03, -0.60, 2.09), (0.044, 0.04, 0.115))
    add_box(bm_con, (-2.03,  0.60, 2.09), (0.044, 0.04, 0.115))
    # Top right bracket shelf for Caged Status Beacon at Blender (-2.04, -0.76, 1.90)
    add_box(bm_con, (-2.01, -0.76, 1.88), (0.16, 0.16, 0.036))
    add_box(bm_con, (-1.96, -0.72, 1.82), (0.10, 0.08, 0.10), rot_euler=(math.radians(-30.0), 0.0, 0.0))
    # Heavy bolts along monitor cheeks
    for bz in (1.12, 1.48, 1.84):
        for by in (-0.64, 0.64):
            add_bolt(bm_con, (-2.086, by, bz), radius=0.011, height=0.010, rot_euler=(0.0, math.pi * 0.5, 0.0))
    # Armored conduit linking Power Terminal Block up into Console
    add_pipe_polyline(bm_con, [
        (-2.04, 0.0, 0.36), (-2.04, 0.0, 0.56), (-1.94, 0.0, 0.56),
    ], 0.022, segs=10)
    bake_objs.append(create_mesh_obj("Assm_OperatorConsole", bm_con, mat_dark, smooth=False, bevel_width=0.006))

    # Brushed Steel Control Deck Trim & Button Guards
    bm_bdeck = bmesh.new()
    add_box(bm_bdeck, (-2.06, 0.0, 1.022), (0.14, 1.38, 0.014))
    # Protective U-guard cheeks around Power button (-2.08, -0.54, 1.04)
    for oy in (-0.095, 0.095):
        add_box(bm_bdeck, (-2.08, -0.54 + oy, 1.055), (0.11, 0.018, 0.068))
    # Individual metallic collar sockets for Mode, Prev, Next buttons
    for by in (-0.24, 0.24, 0.54):
        add_box(bm_bdeck, (-2.08, by, 1.030), (0.11, 0.185, 0.022))
    bake_objs.append(create_mesh_obj("Assm_ButtonDeckTrim", bm_bdeck, mat_steel, smooth=False, bevel_width=0.003))

    # 4 Physical Operator Buttons (UNBAKED crisp colors, aligned 1:1 with CustomItemRegistry zones!)
    # PowerToggle: Unity (2.08, 1.04, +0.54) -> Blender (-2.08, -0.54, 1.04)
    bm_bp = bmesh.new()
    add_box(bm_bp, (-2.09, -0.54, 1.052), (0.095, 0.145, 0.058))
    create_mesh_obj("Assm_BtnPower", bm_bp, mat_btn_power, smooth=False, bevel_width=0.004)

    # ModeCycle: Unity (2.08, 1.04, +0.24) -> Blender (-2.08, -0.24, 1.04)
    bm_bm = bmesh.new()
    add_box(bm_bm, (-2.09, -0.24, 1.052), (0.095, 0.145, 0.056))
    create_mesh_obj("Assm_BtnMode", bm_bm, mat_btn_mode, smooth=False, bevel_width=0.004)

    # RecipePrev & RecipeNext: Unity (2.08, 1.04, -0.24 / -0.54) -> Blender (-2.08, +0.24 / +0.54, 1.04)
    bm_bpg = bmesh.new()
    add_box(bm_bpg, (-2.09, 0.24, 1.052), (0.095, 0.145, 0.052))
    add_box(bm_bpg, (-2.09, 0.54, 1.052), (0.095, 0.145, 0.052))
    create_mesh_obj("Assm_BtnRecipePage", bm_bpg, mat_btn_page, smooth=False, bevel_width=0.004)

    # Manual InputBay (-Z side -> Blender +Y = +1.02) & OutputBay (+Z side -> Blender -Y = -1.02)
    # Kept cleanly in bx in [-2.18, -1.90] so zero overlap with rear portal in_3 (bx >= -1.88)!
    bm_bins = bmesh.new()
    for by in (1.02, -1.02):
        # Bottom floor & rear wall
        add_box(bm_bins, (-2.04, by, 0.72), (0.28, 0.46, 0.06))
        add_box(bm_bins, (-1.92, by, 0.94), (0.05, 0.46, 0.42))
        # Left & right raised side cheeks forming a real open-top material bin
        add_box(bm_bins, (-2.04, by - 0.21, 0.92), (0.28, 0.044, 0.36))
        add_box(bm_bins, (-2.04, by + 0.21, 0.92), (0.28, 0.044, 0.36))
        # Sloped front lip
        add_box(bm_bins, (-2.165, by, 0.84), (0.044, 0.46, 0.22), rot_euler=(0.0, math.radians(-10.0), 0.0))
        # Support bracket underneath tying to console pedestal
        add_box(bm_bins, (-2.02, by, 0.63), (0.18, 0.32, 0.12))
    bake_objs.append(create_mesh_obj("Assm_ManualBins", bm_bins, mat_accent, smooth=False, bevel_width=0.006))

    # Hazard Lip Trim on Manual Input/Output Bins
    bm_bin_haz = bmesh.new()
    for by in (1.02, -1.02):
        add_box(bm_bin_haz, (-2.19, by, 0.94), (0.022, 0.44, 0.046))
    bake_objs.append(create_mesh_obj("Assm_BinHazardTrim", bm_bin_haz, mat_hazard, smooth=False, bevel_width=0.003))

    # 3D Recipe Screen Quad (UNBAKED, raw UV0)
    # Unity (2.06, 1.48, 0.0) -> Blender (-2.06, 0.0, 1.48), size 1.20m W x 0.96m H, facing +X Unity (-X Blender)
    screen_xf = Matrix.Translation((-2.060, 0.0, 1.48)) @ Euler((0.0, 0.0, -math.pi * 0.5), 'XYZ').to_matrix().to_4x4()
    create_uv_screen_quad("Assm_RecipeScreen", 1.20, 0.96, screen_xf, mat_screen)

    # Progress Bar (UNBAKED): 1.12m long along Blender Y (Unity Z), centered at (-2.035, 0.0, 2.09)
    bm_prog = bmesh.new()
    add_box(bm_prog, (-2.035, 0.0, 2.09), (0.028, 1.12, 0.056))
    create_mesh_obj("Assm_ProgressBar", bm_prog, mat_progress, smooth=False)

    # Reusable Caged Warning Beacon on upper right bezel shelf -> Assm_StatusLed
    beacon_baked, beacon_dyn = append_common_part(
        "beacon_warning_light.blend",
        "Assm_Beacon",
        location=(-2.04, -0.76, 1.90),
        scale=(0.82, 0.82, 0.82),
        material_remap=part_mat_remap,
        fallback_mat=mat_iron,
        distort=0.15,
        seed=613,
        pin_plane="bottom",
        unbaked_mat_names=unbaked_mat_names,
    )
    bake_objs.extend(beacon_baked)
    for dobj in beacon_dyn:
        if dobj.name.endswith("Beacon_Lens"):
            dobj.name = "Assm_StatusLed"

    # Dual-Pole Waterproof Power Terminal Block on +X base (Blender -X)
    # Aligns with GetPowerTerminalPositions Unity (2.14, 0.30, +-0.15)
    term_baked, term_dyn = append_common_part(
        "terminal_power_block.blend",
        "Assm_PowerBlock",
        location=(-2.05, 0.0, 0.27),
        rotation_euler=(0.0, 0.0, -math.pi * 0.5),
        scale=(0.82, 0.82, 0.82),
        material_remap=part_mat_remap,
        fallback_mat=mat_iron,
        distort=0.12,
        seed=614,
        pin_plane="bottom",
        unbaked_mat_names=unbaked_mat_names,
    )
    bake_objs.extend(term_baked)
    for dobj in term_dyn:
        if dobj.name.endswith("RedTerminal"):
            dobj.name = "Assm_RedTerminal"
        elif dobj.name.endswith("BlueTerminal"):
            dobj.name = "Assm_BlueTerminal"

    # =========================================================================
    # 8. Cycles Contact AO Bake -> Save .blend -> Export .obj -> Previews
    # =========================================================================
    bake_ao_atlas(bake_objs, source_bake_mats)

    blend_path = os.path.join(OUT_DIR, "auto_assembler.blend")
    obj_path = os.path.join(OUT_DIR, "auto_assembler.obj")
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
    print(f"[AutoAssembler] Exported {obj_path} (parts={len(mesh_objs)}, total_tris={total_tris})")
    print(f"[AutoAssembler] Blender BBox: X=[{min_v.x:.3f}, {max_v.x:.3f}] ({size_v.x:.3f}m), "
          f"Y=[{min_v.y:.3f}, {max_v.y:.3f}] ({size_v.y:.3f}m), "
          f"Z=[{min_v.z:.3f}, {max_v.z:.3f}] ({size_v.z:.3f}m)")

    # 3-point sunlit studio lighting for EEVEE previews
    for lname, lloc, lrot, energy, lcol in [
        ("KeySun", (-4.5, -5.5, 6.0), (math.radians(48), 0.0, math.radians(-38)), 3.6, (1.0, 0.96, 0.88)),
        ("FillSun", (5.0, -3.5, 4.5), (math.radians(55), 0.0, math.radians(55)), 1.6, (0.76, 0.88, 1.0)),
        ("RimSun", (0.0, 6.0, 5.0), (math.radians(130), 0.0, 0.0), 1.4, (0.95, 0.90, 0.85)),
    ]:
        ldata = bpy.data.lights.new(lname, type='SUN')
        ldata.energy = energy
        ldata.color = lcol
        lobj = bpy.data.objects.new(lname, ldata)
        bpy.context.collection.objects.link(lobj)
        lobj.location = Vector(lloc)
        lobj.rotation_euler = Euler(lrot, 'XYZ')

    # Hero preview: front + operator console (+X Unity = -X Blender, +Z Unity = -Y Blender)
    render_preview((-5.2, -4.4, 2.75), (-0.15, -0.05, 1.05), os.path.join(OUT_DIR, "preview_hero.png"))
    # Rear preview: 4 rear input portals + side motor & flywheel (+X Blender, +Y Blender)
    render_preview((4.8, 4.6, 2.85), (0.10, 0.10, 1.00), os.path.join(OUT_DIR, "preview_rear.png"))
    print("[AutoAssembler] Rendered preview_hero.png and preview_rear.png")


if __name__ == "__main__":
    build_auto_assembler()
