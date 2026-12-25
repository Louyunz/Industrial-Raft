import bpy
import bmesh
import math
import os
import sys
import time
from mathutils import Vector, Matrix, Euler

OUT_DIR = os.path.dirname(os.path.abspath(__file__))
COMMON_PARTS_DIR = os.path.abspath(os.path.join(OUT_DIR, "..", "common_parts"))
os.makedirs(OUT_DIR, exist_ok=True)
if COMMON_PARTS_DIR not in sys.path:
    sys.path.insert(0, COMMON_PARTS_DIR)

from parts_lib import (
    clear_scene,
    srgb_rgba,
    add_box,
    add_cyl,
    add_bolt,
    add_hollow_ring_y,
    add_hollow_ring_z,
    append_common_part,
)

# =============================================================================
# Industrial Raft — Deep Sea Auto Mining Platform (DeepMiningPlatform, 29054)
#   VisualRoot is placed at DeepMiningPlatformNode.CenterLocalOffset = (0, 0, 1.5).
#   All model coordinates are centered at (0, 0, 0) in VisualRoot space!
#   Footprint : 3x3 Hollow Square (Unity X,Z in [-2.25, +2.25]), central 1.5m x 1.5m moonpool
#               Base footpads flush at Z = 0.00m; under-skid cable corridor Z in [0.00, 0.14]
#   Coordinate System (VisualRoot = Identity rotation in Unity):
#     Blender (bx, by, bz) -> Unity (-bx, bz, -by)
#     Unity (ux, uy, uz)   -> Blender (-ux, -uz, uy)
#
#   Exact Unity Contracts (relative to VisualRoot center):
#     - Rear -Z Water Inlet Flange : Unity ( 0.00, 0.14, -2.18) -> Blender ( 0.00, +2.18, 0.14)
#     - Coolant Buffer Tank        : Unity (+1.48, 1.12, -1.25) -> Blender (-1.48, +1.25, 1.12)
#     - Coolant Radiator Fan       : Unity (+1.95, 1.12, -1.25) -> Blender (-1.95, +1.25, 1.12)
#     - Left -X Drill-Bit Portal   : Unity (-2.25, 0.65,  0.00) -> Blender (+2.25,  0.00, 0.65)
#     - Front +Z Ore Output Portal : Unity ( 0.00, 0.65, +2.25) -> Blender ( 0.00, -2.25, 0.65)
#     - Sonar Screen Quad          : Unity (-1.38, 1.24, +1.86), 1.02x0.82 -> Blender (+1.38, -1.86, 1.24)
#     - Power Breaker Pedestal     : Unity (+1.48, 1.05, +1.62) -> Blender (-1.48, -1.62, 1.05)
#     - Warning Beacon LED         : Unity (+1.48, 1.48, +1.62) -> Blender (-1.48, -1.62, 1.48)
#     - Power Terminals            : Unity (+1.55..+1.75, 0.30, -2.02) -> Blender (-1.55..-1.75, +2.02, 0.30)
#     - DrillStringPivot           : Unity (0, 0.85, 0)         -> Blender (0, 0, 0.85)
#     - UpperDrillColumnPivot      : Unity (0, 2.15, 0)         -> Blender (0, 0, 2.15)
#     - TravelingBlockPivot        : Unity (0, 3.65, 0)         -> Blender (0, 0, 3.65)
#     - RotaryTablePivot           : Unity (0, 0.38, 0)         -> Blender (0, 0, 0.38)
#     - CrownSheavePivot           : Unity (0, 4.56, 0)         -> Blender (0, 0, 4.56)
# =============================================================================
CONVEYOR_INNER_W = 0.64
CONVEYOR_SURFACE_Z = 0.65
DECK_TOP_Z = 0.28
BAKE_RES = 1024


def make_simple_mat(name, color, metallic=0.15, roughness=0.40, emission=None, emission_strength=0.0, alpha=1.0):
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
    noise_macro.inputs["Scale"].default_value = 2.6 if style != "wood" else 5.2
    noise_macro.inputs["Detail"].default_value = 6.0
    noise_macro.inputs["Roughness"].default_value = 0.62
    nt.links.new(geom.outputs["Position"], noise_macro.inputs["Vector"])

    col_lin = srgb_rgba(color)[:3]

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
        map_wood.inputs["Scale"].default_value = (12.0, 1.8, 12.0)
        nt.links.new(geom.outputs["Position"], map_wood.inputs["Vector"])
        noise_wood = nt.nodes.new("ShaderNodeTexNoise")
        noise_wood.inputs["Scale"].default_value = 3.2
        noise_wood.inputs["Detail"].default_value = 7.0
        noise_wood.inputs["Distortion"].default_value = 0.60
        nt.links.new(map_wood.outputs["Vector"], noise_wood.inputs["Vector"])

        mix_base = nt.nodes.new("ShaderNodeMix")
        mix_base.data_type = 'RGBA'
        mix_base.inputs["A"].default_value = (col_lin[0] * 0.56, col_lin[1] * 0.50, col_lin[2] * 0.44, 1.0)
        mix_base.inputs["B"].default_value = (min(1.0, col_lin[0] * 1.24), min(1.0, col_lin[1] * 1.18), min(1.0, col_lin[2] * 1.12), 1.0)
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
    ao_node.inputs["Distance"].default_value = 0.50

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
        z_ao.inputs["From Max"].default_value = 2.00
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
    ao_tint.inputs["A"].default_value = srgb_rgba((0.20, 0.17, 0.14))
    ao_tint.inputs["B"].default_value = (1.0, 1.0, 1.0, 1.0)
    nt.links.new(ao_contrast.outputs["Result"], ao_tint.inputs["Factor"])

    final_albedo = nt.nodes.new("ShaderNodeMix")
    final_albedo.data_type = 'RGBA'
    final_albedo.blend_type = 'MULTIPLY'
    final_albedo.inputs["Factor"].default_value = 0.70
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


def add_beam_segment(bm, p0, p1, width, thickness):
    v0, v1 = Vector(p0), Vector(p1)
    diff = v1 - v0
    length = diff.length
    if length < 1e-4:
        return
    mid = (v0 + v1) * 0.5
    quat = Vector((0, 0, 1)).rotation_difference(diff.normalized())
    mat = Matrix.Translation(mid) @ quat.to_matrix().to_4x4() @ Matrix.Diagonal((width, thickness, length, 1.0))
    bmesh.ops.create_cube(bm, size=1.0, matrix=mat)


def add_pipe_segment(bm, p0, p1, radius, segs=14):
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
            bm, subdivisions=1, radius=radius * 1.12,
            matrix=Matrix.Translation(Vector(pts[i])),
        )


def add_hollow_ring_x(bm, center, r_outer, r_inner, thickness, segs=24):
    cx, cy, cz = center
    x0, x1 = cx - thickness * 0.5, cx + thickness * 0.5
    o0, o1, i0, i1 = [], [], [], []
    for k in range(segs):
        ang = 2.0 * math.pi * k / segs
        ca, sa = math.cos(ang), math.sin(ang)
        o0.append(bm.verts.new((x0, cy + r_outer * ca, cz + r_outer * sa)))
        o1.append(bm.verts.new((x1, cy + r_outer * ca, cz + r_outer * sa)))
        i0.append(bm.verts.new((x0, cy + r_inner * ca, cz + r_inner * sa)))
        i1.append(bm.verts.new((x1, cy + r_inner * ca, cz + r_inner * sa)))
    for k in range(segs):
        n = (k + 1) % segs
        bm.faces.new((o0[k], o0[n], o1[n], o1[k]))
        bm.faces.new((i0[n], i0[k], i1[k], i1[n]))
        bm.faces.new((o1[k], o1[n], i1[n], i1[k]))
        bm.faces.new((i0[k], i0[n], o0[n], o0[k]))


def create_uv_screen_quad(name, w, h, xform, mat, dynamic_objs):
    """Flat vertical screen quad strictly facing local -Y (Unity +Z toward player)."""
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
    dynamic_objs.append(obj)
    return obj


def bake_ao_atlas(bake_objs, source_mats):
    t0 = time.time()
    print(f"[DeepMining] Smart-UV packing {len(bake_objs)} parts into {BAKE_RES}x{BAKE_RES} AO atlas...")

    for o in bake_objs:
        uvs = o.data.uv_layers
        atlas_uv = uvs.get("AtlasUV")
        if atlas_uv is None:
            atlas_uv = uvs.new(name="AtlasUV")
        uvs.active = atlas_uv
        atlas_uv.active_render = True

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

    print("[DeepMining] Baking Cycles Contact AO Atlas (1024x1024, samples=16)...")
    bpy.ops.object.bake(type='EMIT')

    ao_path = os.path.join(OUT_DIR, "deep_mining_platform_ao.png")
    img_ao.filepath_raw = ao_path
    img_ao.file_format = 'PNG'
    img_ao.save()

    for mat in source_mats:
        nt = mat.node_tree
        out = nt.nodes.get("MatOutput")
        bsdf = nt.nodes.get("MainBSDF")
        if out is not None and bsdf is not None:
            nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])

    print(f"[DeepMining] Baked Contact AO atlas in {time.time() - t0:.1f}s -> {ao_path}")


def render_preview(cam_loc, target_loc, out_path, res=(1200, 920)):
    scene = bpy.context.scene
    try:
        scene.render.engine = 'BLENDER_EEVEE_NEXT'
    except Exception:
        scene.render.engine = 'BLENDER_EEVEE'
    scene.render.resolution_x = res[0]
    scene.render.resolution_y = res[1]
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = 'PNG'
    scene.render.filepath = out_path

    if scene.world is None:
        scene.world = bpy.data.worlds.new("DeepPreviewWorld")
    scene.world.use_nodes = True
    bg = next((n for n in scene.world.node_tree.nodes if n.type == 'BACKGROUND'), None)
    if bg:
        bg.inputs[0].default_value = (0.11, 0.19, 0.27, 1.0)
        bg.inputs[1].default_value = 0.92

    cam_data = bpy.data.cameras.new("PreviewCam")
    cam_data.lens = 34.0
    cam_obj = bpy.data.objects.new("PreviewCam", cam_data)
    bpy.context.collection.objects.link(cam_obj)
    cam_obj.location = Vector(cam_loc)
    cam_obj.rotation_euler = (Vector(target_loc) - cam_obj.location).to_track_quat('-Z', 'Y').to_euler()
    scene.camera = cam_obj

    bpy.ops.render.render(write_still=True)
    bpy.data.objects.remove(cam_obj, do_unlink=True)
    bpy.data.cameras.remove(cam_data, do_unlink=True)


def build_deep_mining_platform():
    clear_scene()

    # =========================================================================
    # Materials
    # =========================================================================
    mat_iron = make_stylized_bake_mat("Mat_CastIron", (0.19, 0.21, 0.25), metallic=0.76, roughness=0.48, style="metal")
    mat_steel = make_stylized_bake_mat("Mat_WeatheredSteel", (0.48, 0.52, 0.56), metallic=0.84, roughness=0.36, style="metal")
    mat_derrick = make_stylized_bake_mat("Mat_DerrickHull", (0.60, 0.27, 0.14), metallic=0.22, roughness=0.46, style="metal")
    mat_tank = make_stylized_bake_mat("Mat_TankSlate", (0.20, 0.34, 0.42), metallic=0.28, roughness=0.46, style="metal")
    mat_wood = make_stylized_bake_mat("Mat_Driftwood", (0.46, 0.31, 0.18), metallic=0.00, roughness=0.84, style="wood")
    mat_hazard = make_stylized_bake_mat("Mat_HazardYellow", (0.90, 0.67, 0.13), metallic=0.10, roughness=0.45, style="hazard")
    mat_pipe_blue = make_stylized_bake_mat("Mat_PipeBlue", (0.16, 0.46, 0.76), metallic=0.34, roughness=0.44, style="metal")
    mat_copper = make_stylized_bake_mat("Mat_Copper", (0.78, 0.44, 0.20), metallic=0.88, roughness=0.34, style="metal")
    mat_brass = make_stylized_bake_mat("Mat_Brass", (0.80, 0.62, 0.24), metallic=0.88, roughness=0.30, style="metal")
    mat_dark = make_stylized_bake_mat("Mat_DarkPanel", (0.12, 0.14, 0.18), metallic=0.24, roughness=0.44, style="metal")
    mat_rubber = make_stylized_bake_mat("Mat_Rubber", (0.12, 0.13, 0.15), metallic=0.02, roughness=0.82, style="metal")
    mat_dial = make_stylized_bake_mat("Mat_InstrumentDial", (0.88, 0.85, 0.76), metallic=0.00, roughness=0.25, style="metal")
    mat_red_paint = make_stylized_bake_mat("Mat_PaintRed", (0.74, 0.16, 0.13), metallic=0.14, roughness=0.40, style="metal")

    # Moving-part local-AO materials
    mat_moving_steel = make_stylized_bake_mat("Mat_MovingSteel", (0.58, 0.62, 0.66), metallic=0.86, roughness=0.30, style="metal", ao_only_local=True)
    mat_moving_iron = make_stylized_bake_mat("Mat_MovingIron", (0.22, 0.25, 0.29), metallic=0.78, roughness=0.44, style="metal", ao_only_local=True)
    mat_moving_hazard = make_stylized_bake_mat("Mat_MovingHazard", (0.90, 0.68, 0.14), metallic=0.14, roughness=0.42, style="hazard", ao_only_local=True)
    mat_carbide = make_stylized_bake_mat("Mat_TungstenCarbide", (0.34, 0.36, 0.40), metallic=0.92, roughness=0.26, style="metal", ao_only_local=True)

    source_bake_mats = [
        mat_iron, mat_steel, mat_derrick, mat_tank, mat_wood, mat_hazard,
        mat_pipe_blue, mat_copper, mat_brass, mat_dark, mat_rubber, mat_dial, mat_red_paint,
        mat_moving_steel, mat_moving_iron, mat_moving_hazard, mat_carbide,
    ]

    # Dynamic / unbaked materials
    mat_screen = make_simple_mat("Mat_Screen", (0.04, 0.20, 0.28), metallic=0.04, roughness=0.16,
                                 emission=(0.06, 0.58, 0.78), emission_strength=1.8)
    mat_led = make_simple_mat("Mat_StatusLed", (0.18, 0.94, 0.56), metallic=0.06, roughness=0.18,
                              emission=(0.18, 0.94, 0.56), emission_strength=2.4)
    mat_water = make_simple_mat("Mat_Water", (0.14, 0.72, 0.96), metallic=0.04, roughness=0.14,
                                emission=(0.06, 0.36, 0.54), emission_strength=1.2, alpha=0.88)
    mat_glass = make_simple_mat("Mat_Glass", (0.74, 0.92, 0.98), metallic=0.04, roughness=0.08, alpha=0.24)
    mat_term_red = make_simple_mat("Mat_RedTerminal", (0.86, 0.18, 0.14), metallic=0.38, roughness=0.38)
    mat_term_blue = make_simple_mat("Mat_BlueTerminal", (0.16, 0.44, 0.88), metallic=0.38, roughness=0.38)

    bake_objs = []
    dynamic_objs = []

    part_mat_remap = {
        "Mat_PartHull": mat_tank,
        "Mat_PartIron": mat_iron,
        "Mat_PartSteel": mat_steel,
        "Mat_PartDark": mat_dark,
        "Mat_PartBrass": mat_brass,
        "Mat_PartRubber": mat_rubber,
        "Mat_PartDial": mat_dial,
        "Mat_PartRed": mat_red_paint,
        "Mat_PartGreen": mat_tank,
        "Mat_PartYellow": mat_hazard,
        "Mat_StatusLed": mat_led,
        "Mat_RedTerminal": mat_term_red,
        "Mat_BlueTerminal": mat_term_blue,
    }

    # =========================================================================
    # 1. 3x3 Hollow Square Marine-Steel Deck Frame around 1.5m x 1.5m Moonpool
    #    Outer X,Y in [-2.14, +2.14]; Inner Moonpool opening [-0.78, +0.78]
    #    Footpads Z: 0.00..0.14 (under-skid cable corridor clearance!)
    # =========================================================================
    bm_skid = bmesh.new()
    # 12 perimeter heavy cast-iron isolator footpads (strictly outside central moonpool!)
    foot_coords = [
        (-1.92, -1.92), (-0.75, -1.92), (0.75, -1.92), (1.92, -1.92),
        (-1.92,  1.92), (-0.75,  1.92), (0.75,  1.92), (1.92,  1.92),
        (-1.92, -0.72), (-1.92,  0.72), (1.92, -0.72), (1.92,  0.72),
    ]
    for fx, fy in foot_coords:
        add_box(bm_skid, (fx, fy, 0.025), (0.34, 0.34, 0.05))
        add_box(bm_skid, (fx, fy, 0.095), (0.22, 0.22, 0.09))
        for bx in (fx - 0.11, fx + 0.11):
            for by in (fy - 0.11, fy + 0.11):
                add_bolt(bm_skid, (bx, by, 0.056), radius=0.015, height=0.014)

    # Outer perimeter I-beam ring (Z: 0.14..0.26)
    for sx in (-2.08, 2.08):
        add_box(bm_skid, (sx, 0.0, 0.20), (0.07, 4.24, 0.12))
        add_box(bm_skid, (sx, 0.0, 0.148), (0.18, 4.28, 0.024))
        add_box(bm_skid, (sx, 0.0, 0.252), (0.18, 4.28, 0.024))
        for ry in (-1.65, -1.10, -0.55, 0.0, 0.55, 1.10, 1.65):
            add_bolt(bm_skid, (sx + (0.098 if sx > 0 else -0.098), ry, 0.20),
                     radius=0.015, height=0.014, rot_euler=(0.0, math.pi * 0.5, 0.0))

    for sy in (-2.08, 2.08):
        add_box(bm_skid, (0.0, sy, 0.20), (4.20, 0.12, 0.12))
        add_box(bm_skid, (0.0, sy, 0.148), (4.28, 0.18, 0.024))
        add_box(bm_skid, (0.0, sy, 0.252), (4.28, 0.18, 0.024))

    # Inner moonpool structural box girders (around [-0.82, +0.82])
    for sx in (-0.84, 0.84):
        add_box(bm_skid, (sx, 0.0, 0.20), (0.14, 4.04, 0.13))
    for sy in (-0.84, 0.84):
        add_box(bm_skid, (0.0, sy, 0.20), (4.04, 0.14, 0.13))

    # Moonpool coaming curb & rotary table mud-guard housing (leaving open central bore r=0.73m!)
    for sx in (-0.82, 0.82):
        add_box(bm_skid, (sx, 0.0, 0.34), (0.12, 1.76, 0.12))
    for sy in (-0.82, 0.82):
        add_box(bm_skid, (0.0, sy, 0.34), (1.76, 0.12, 0.12))

    # 4 Corner heavy mooring bollards
    for cx in (-2.00, 2.00):
        for cy in (-2.00, 2.00):
            add_box(bm_skid, (cx, cy, 0.30), (0.24, 0.24, 0.04))
            add_cyl(bm_skid, (cx, cy, 0.42), 0.062, 0.056, 0.20, segs=14)
            add_cyl(bm_skid, (cx, cy, 0.525), 0.082, 0.075, 0.032, segs=14)

    # Perimeter Safety Handrails on Rear & Right Edges (clear of conveyor portals & terminals!)
    # Rear edge +Y (split around central water inlet)
    for x0, x1 in ((-1.95, -0.45), (0.45, 1.95)):
        for px in (x0, (x0 + x1) * 0.5, x1):
            add_cyl(bm_skid, (px, 2.06, 0.70), 0.024, 0.024, 0.84, segs=10)
        add_pipe_segment(bm_skid, (x0, 2.06, 1.10), (x1, 2.06, 1.10), 0.022, segs=10)
        add_pipe_segment(bm_skid, (x0, 2.06, 0.72), (x1, 2.06, 0.72), 0.018, segs=10)
    # Right edge (-X Blender = +X Unity) from breaker pedestal up to coolant radiator (leaving radiator fan unobstructed!)
    for py in (-0.95, -0.15, 0.62):
        add_cyl(bm_skid, (-2.06, py, 0.70), 0.024, 0.024, 0.84, segs=10)
    add_pipe_segment(bm_skid, (-2.06, -0.95, 1.10), (-2.06, 0.62, 1.10), 0.022, segs=10)
    add_pipe_segment(bm_skid, (-2.06, -0.95, 0.72), (-2.06, 0.62, 0.72), 0.018, segs=10)
    # Left edge (+X Blender = -X Unity) rear section behind drill-bit portal
    for py in (0.65, 1.35, 1.95):
        add_cyl(bm_skid, (2.06, py, 0.70), 0.024, 0.024, 0.84, segs=10)
    add_pipe_segment(bm_skid, (2.06, 0.65, 1.10), (2.06, 1.95, 1.10), 0.022, segs=10)
    add_pipe_segment(bm_skid, (2.06, 0.65, 0.72), (2.06, 1.95, 0.72), 0.018, segs=10)

    bake_objs.append(create_mesh_obj("Deep_SkidFrame", bm_skid, mat_iron, smooth=False))

    # 4-Quadrant Hollow Steel Deck Plate (Z: 0.22..0.28, leaving central [-0.78,+0.78] open!)
    bm_deck = bmesh.new()
    add_box(bm_deck, (0.0, -1.46, 0.25), (4.24, 1.36, 0.06))  # Front (-Y)
    add_box(bm_deck, (0.0,  1.46, 0.25), (4.24, 1.36, 0.06))  # Rear  (+Y)
    add_box(bm_deck, (-1.46, 0.0, 0.25), (1.36, 1.56, 0.06))  # Right (-X)
    add_box(bm_deck, ( 1.46, 0.0, 0.25), (1.36, 1.56, 0.06))  # Left  (+X)
    bake_objs.append(create_mesh_obj("Deep_DeckPlate", bm_deck, mat_steel, smooth=False, bevel_width=0.006))

    # Driftwood Service Walkways on Front & Right Deck Aprons
    bm_wood = bmesh.new()
    for p in range(4):
        px = -1.78 + p * 0.145
        add_box(bm_wood, (px, -0.35, 0.296), (0.125, 1.85, 0.032))
    for p in range(4):
        py = 1.18 + p * 0.145
        add_box(bm_wood, (1.18, py, 0.296), (1.28, 0.125, 0.032))
    bake_objs.append(create_mesh_obj("Deep_WoodCatwalk", bm_wood, mat_wood, smooth=False, bevel_width=0.004))

    # Hazard Trim Bands around Moonpool Coaming & Front Apron
    bm_haz = bmesh.new()
    for sy in (-0.885, 0.885):
        add_box(bm_haz, (0.0, sy, 0.35), (1.68, 0.024, 0.095))
    for sx in (-0.885, 0.885):
        add_box(bm_haz, (sx, 0.0, 0.35), (0.024, 1.68, 0.095))
    add_box(bm_haz, (-1.38, -2.155, 0.24), (1.24, 0.038, 0.088))
    add_box(bm_haz, ( 1.38, -2.155, 0.24), (1.24, 0.038, 0.088))
    bake_objs.append(create_mesh_obj("Deep_DeckHazard", bm_haz, mat_hazard, smooth=False, bevel_width=0.004))

    # =========================================================================
    # 2. Iconic 4.6m Offshore Latticed Drilling Derrick, Guide Rails & Crown Block
    # =========================================================================
    bm_derrick = bmesh.new()
    bm_derrick_iron = bmesh.new()
    bm_derrick_steel = bmesh.new()
    bm_crown_haz = bmesh.new()

    z_bot, z_top = 0.28, 4.38
    leg_bot, leg_top = 1.05, 0.68

    def leg_pt(sx, sy, z):
        t = (z - z_bot) / (z_top - z_bot)
        r = leg_bot + t * (leg_top - leg_bot)
        return Vector((sx * r, sy * r, z))

    # 4 Main Heavy Tapered Derrick Legs + Bolted Deck Foot Gussets
    for sx in (-1.0, 1.0):
        for sy in (-1.0, 1.0):
            p0 = leg_pt(sx, sy, z_bot)
            p1 = leg_pt(sx, sy, z_top)
            add_beam_segment(bm_derrick, p0, p1, 0.165, 0.165)
            # Heavy corner foot gusset shoe on deck
            add_box(bm_derrick_iron, (p0.x, p0.y, 0.33), (0.34, 0.34, 0.10))
            for bx in (-0.11, 0.11):
                for by in (-0.11, 0.11):
                    add_bolt(bm_derrick_iron, (p0.x + bx, p0.y + by, 0.39), radius=0.016, height=0.015)

    # 4 Horizontal Girt Tiers + X-Brace Cross-Struts on all 4 Faces
    tier_zs = [0.28, 1.38, 2.40, 3.40, 4.34]
    sides = [
        ((-1, -1), ( 1, -1)),  # Front (-Y)
        (( 1, -1), ( 1,  1)),  # Left  (+X)
        (( 1,  1), (-1,  1)),  # Rear  (+Y)
        ((-1,  1), (-1, -1)),  # Right (-X)
    ]
    for ti in range(1, len(tier_zs)):
        z_hi = tier_zs[ti]
        z_lo = tier_zs[ti - 1]
        for (ax, ay), (bx, by) in sides:
            pa_hi = leg_pt(ax, ay, z_hi)
            pb_hi = leg_pt(bx, by, z_hi)
            pa_lo = leg_pt(ax, ay, z_lo)
            pb_lo = leg_pt(bx, by, z_lo)
            # Horizontal tier girt beam (skip lowest front & left bars at z=1.38? keep at 1.38 so head clearance!)
            add_beam_segment(bm_derrick, pa_hi, pb_hi, 0.088, 0.088)
            # Corner gusset collars at joints
            add_box(bm_derrick_iron, pa_hi, (0.20, 0.20, 0.12))
            # Diagonal X-bracing (skip bottom tier front -Y and left +X so ore chute & drill bay stay open!)
            is_open_portal = (ti == 1) and ((ay == -1 and by == -1) or (ax == 1 and bx == 1))
            if not is_open_portal:
                add_beam_segment(bm_derrick_iron, pa_lo, pb_hi, 0.056, 0.056)
                add_beam_segment(bm_derrick_iron, pb_lo, pa_hi, 0.056, 0.056)
            else:
                # Knee corner gussets on open portal faces
                mid_a = pa_lo.lerp(pa_hi, 0.65)
                mid_top_a = pa_hi.lerp(pb_hi, 0.26)
                mid_b = pb_lo.lerp(pb_hi, 0.65)
                mid_top_b = pb_hi.lerp(pa_hi, 0.26)
                add_beam_segment(bm_derrick_iron, mid_a, mid_top_a, 0.056, 0.056)
                add_beam_segment(bm_derrick_iron, mid_b, mid_top_b, 0.056, 0.056)

    # Vertical Machined Steel Traveling-Block Guide Rails inside Derrick (X = +-0.56, Y = 0.0, Z: 0.38..4.36)
    for sx in (-0.56, 0.56):
        add_box(bm_derrick_steel, (sx, 0.0, 2.37), (0.068, 0.095, 3.98))
        # Horizontal tie brackets anchoring guide rails to derrick sides at each tier
        for tz in (1.38, 2.40, 3.40):
            r_side = leg_bot + ((tz - z_bot) / (z_top - z_bot)) * (leg_top - leg_bot)
            x_outer = math.copysign(r_side, sx)
            add_beam_segment(bm_derrick_iron, (sx, 0.0, tz), (x_outer, 0.0, tz), 0.065, 0.065)

    # Rear-Left Steel Maintenance Ladder climbing derrick (+X, +Y rear-left side)
    lx_base, ly_base = 0.88, 1.12
    for sgn in (-0.18, 0.18):
        p_l0 = (lx_base + sgn, ly_base, 0.28)
        p_l1 = (0.58 + sgn, 0.80, 4.38)
        add_pipe_segment(bm_derrick_steel, p_l0, p_l1, 0.018, segs=8)
    for rung in range(13):
        t = (rung + 0.5) / 13.0
        rz = 0.28 + t * 4.10
        rx = lx_base + t * (0.58 - lx_base)
        ry = ly_base + t * (0.80 - ly_base)
        add_pipe_segment(bm_derrick_steel, (rx - 0.18, ry, rz), (rx + 0.18, ry, rz), 0.012, segs=8)

    # Heavy Hazard-Striped Crown Block Platform (Z = 4.38..4.56) + Twin Hoist Pillow Blocks
    add_box(bm_derrick_iron, (0.0, 0.0, 4.44), (1.64, 1.64, 0.12))
    add_box(bm_crown_haz, (0.0, -0.83, 4.44), (1.66, 0.04, 0.13))
    add_box(bm_crown_haz, (0.0,  0.83, 4.44), (1.66, 0.04, 0.13))
    add_box(bm_crown_haz, (-0.83, 0.0, 4.44), (0.04, 1.66, 0.13))
    add_box(bm_crown_haz, ( 0.83, 0.0, 4.44), (0.04, 1.66, 0.13))
    # Crown block bearing A-frames supporting Deep_CrownSheave at Z = 4.56
    for sx in (-0.42, 0.0, 0.42):
        add_box(bm_derrick_iron, (sx, 0.0, 4.56), (0.09, 0.44, 0.22))
    # Crown walkway perimeter safety rail
    for cx in (-0.78, 0.78):
        for cy in (-0.78, 0.78):
            add_cyl(bm_derrick_steel, (cx, cy, 4.78), 0.018, 0.018, 0.56, segs=8)
    add_pipe_segment(bm_derrick_steel, (-0.78, -0.78, 5.04), ( 0.78, -0.78, 5.04), 0.016, segs=8)
    add_pipe_segment(bm_derrick_steel, ( 0.78, -0.78, 5.04), ( 0.78,  0.78, 5.04), 0.016, segs=8)
    add_pipe_segment(bm_derrick_steel, ( 0.78,  0.78, 5.04), (-0.78,  0.78, 5.04), 0.016, segs=8)
    add_pipe_segment(bm_derrick_steel, (-0.78,  0.78, 5.04), (-0.78, -0.78, 5.04), 0.016, segs=8)
    # Twin vertical static steel hoist wire ropes dropping from crown sheaves into derrick
    for sx in (-0.22, 0.22):
        for sy in (-0.18, 0.18):
            add_cyl(bm_derrick_steel, (sx, sy, 4.05), 0.014, 0.014, 0.92, segs=8)

    # Rear Mud/Coolant Standpipe climbing derrick right-rear leg into rotary swivel hose
    add_pipe_polyline(bm_derrick_steel, [
        (-1.05, 1.05, 0.30),
        (-0.88, 0.88, 2.25),
        (-0.74, 0.74, 3.65),
        (-0.48, 0.48, 3.88),
    ], radius=0.052, segs=12)

    bake_objs.append(create_mesh_obj("Deep_DerrickStructure", bm_derrick, mat_derrick, smooth=False, bevel_width=0.005))
    bake_objs.append(create_mesh_obj("Deep_DerrickIron", bm_derrick_iron, mat_iron, smooth=False))
    bake_objs.append(create_mesh_obj("Deep_DerrickSteel", bm_derrick_steel, mat_steel, smooth=True))
    bake_objs.append(create_mesh_obj("Deep_CrownHazard", bm_crown_haz, mat_hazard, smooth=False, bevel_width=0.003))

    # =========================================================================
    # 3. Animated Derrick & Drilling Mechanical Parts (ao_only_local=True!)
    # =========================================================================

    # ANIMATED PART 1: Deep_CrownSheave (Pivot Unity (0, 4.56, 0) -> Blender (0, 0, 4.56))
    # Twin grooved hoist sheave wheels spinning around X axis!
    bm_shv = bmesh.new()
    add_cyl(bm_shv, (0.0, 0.0, 4.56), 0.045, 0.045, 0.92, segs=16, rot_euler=(0.0, math.pi * 0.5, 0.0))
    for sx in (-0.22, 0.22):
        add_hollow_ring_x(bm_shv, (sx, 0.0, 4.56), 0.24, 0.15, 0.078, segs=24)
        add_cyl(bm_shv, (sx, 0.0, 4.56), 0.09, 0.09, 0.09, segs=16, rot_euler=(0.0, math.pi * 0.5, 0.0))
        for k in range(4):
            ang = math.radians(k * 90.0)
            add_box(bm_shv, (sx, 0.12 * math.cos(ang), 4.56 + 0.12 * math.sin(ang)),
                    (0.036, 0.15, 0.036), rot_euler=(ang, 0.0, 0.0))
    bake_objs.append(create_mesh_obj("Deep_CrownSheave", bm_shv, mat_moving_hazard, smooth=True))

    # ANIMATED PART 2: Deep_RotaryTable (Pivot Unity (0, 0.38, 0) -> Blender (0, 0, 0.38))
    # Deck-level rotary spur-gear table circling the central moonpool bore, spinning around Y (Blender Z)!
    bm_rot = bmesh.new()
    add_hollow_ring_z(bm_rot, (0.0, 0.0, 0.38), 0.68, 0.24, 0.13, segs=28)
    add_hollow_ring_z(bm_rot, (0.0, 0.0, 0.46), 0.34, 0.22, 0.06, segs=24)
    # 24 chunky external spur gear teeth around rotary table rim
    for k in range(24):
        ang = 2.0 * math.pi * k / 24.0
        tx = 0.70 * math.cos(ang)
        ty = 0.70 * math.sin(ang)
        add_box(bm_rot, (tx, ty, 0.38), (0.065, 0.048, 0.11), rot_euler=(0.0, 0.0, ang))
    # 4 heavy kelly-drive clamping dogs & indicator lugs on top surface
    for k in range(4):
        ang = math.radians(45.0 + k * 90.0)
        add_box(bm_rot, (0.46 * math.cos(ang), 0.46 * math.sin(ang), 0.475),
                (0.18, 0.09, 0.06), rot_euler=(0.0, 0.0, ang))
    bake_objs.append(create_mesh_obj("Deep_RotaryTable", bm_rot, mat_moving_iron, smooth=False))

    # ANIMATED PART 3: Deep_TravelingBlock (Pivot Unity (0, 3.65, 0) -> Blender (0, 0, 3.65))
    # Sliding top-drive gearbox & traveling block riding the vertical guide rails at X = +-0.56!
    bm_tb = bmesh.new()
    tz_c = 3.65
    # Main heavy top-drive rotary gearbox housing
    add_box(bm_tb, (0.0, 0.0, tz_c), (0.72, 0.62, 0.48))
    # Twin side guide-rail shoes clasping the vertical steel rails at X = +-0.56
    for sx in (-0.54, 0.54):
        add_box(bm_tb, (sx, 0.0, tz_c), (0.18, 0.22, 0.54))
        add_box(bm_tb, (sx * 0.76, 0.0, tz_c), (0.28, 0.18, 0.32))
    # Side hydraulic top-drive motor cylinder pod
    add_cyl(bm_tb, (-0.34, 0.24, tz_c + 0.08), 0.14, 0.14, 0.42, segs=18)
    # Upper bail yoke & twin hoist sheave block hooks
    add_box(bm_tb, (0.0, 0.0, tz_c + 0.34), (0.58, 0.38, 0.22))
    for sx in (-0.22, 0.22):
        add_cyl(bm_tb, (sx, 0.0, tz_c + 0.48), 0.065, 0.065, 0.12, segs=14, rot_euler=(0.0, math.pi * 0.5, 0.0))
    # Lower drill-swivel thrust collar
    add_cyl(bm_tb, (0.0, 0.0, tz_c - 0.32), 0.24, 0.19, 0.18, segs=20)
    bake_objs.append(create_mesh_obj("Deep_TravelingBlock", bm_tb, mat_moving_hazard, smooth=False, bevel_width=0.006))

    # ANIMATED PART 4: Deep_UpperDrillPipe (Pivot Unity (0, 2.15, 0) -> Blender (0, 0, 2.15))
    # Continuous hexagonal kelly bar spanning Z in [0.25, 4.10] inside derrick!
    bm_upipe = bmesh.new()
    add_cyl(bm_upipe, (0.0, 0.0, 2.175), 0.122, 0.122, 3.85, segs=6)  # crisp hexagonal kelly shaft!
    for cz in (0.45, 1.15, 1.85, 2.55, 3.25, 3.95):
        add_cyl(bm_upipe, (0.0, 0.0, cz), 0.152, 0.152, 0.12, segs=12)
    bake_objs.append(create_mesh_obj("Deep_UpperDrillPipe", bm_upipe, mat_moving_steel, smooth=False))

    # ANIMATED PART 5A: Deep_DrillPipe (child of DrillStringPivot at Unity (0, 0.85, 0) -> Blender (0, 0, 0.85))
    # Stowed mesh span Z in [-0.70, +4.05] (localY in [-1.55, +3.20]), r=0.092m nests inside hex kelly!
    bm_dpipe = bmesh.new()
    add_cyl(bm_dpipe, (0.0, 0.0, 1.675), 0.092, 0.092, 4.75, segs=16)
    for cz in (-0.45, 0.20, 0.85, 1.50, 2.15, 2.80, 3.45, 4.00):
        add_cyl(bm_dpipe, (0.0, 0.0, cz), 0.114, 0.114, 0.10, segs=16)
    bake_objs.append(create_mesh_obj("Deep_DrillPipe", bm_dpipe, mat_moving_steel, smooth=True))

    # ANIMATED PART 5B: Deep_DrillAuger (child of DrillStringPivot at Unity (0, 0.85, 0))
    # Helical auger flutes (Z: -0.75 .. +0.35) + fierce tri-cone tungsten-carbide roller-cone bit (Z: -1.15 .. -0.72)
    bm_auger = bmesh.new()
    # Heavy stabilizer collar above drill head
    add_cyl(bm_auger, (0.0, 0.0, -0.58), 0.165, 0.145, 0.34, segs=18)
    # Double-helix sculpted auger blades (18 stepped spiral flight paddles on 2 opposing helices)
    steps = 16
    for h_idx in range(2):
        base_ang = h_idx * math.pi
        for s in range(steps):
            t = s / float(steps - 1)
            az = -0.68 + t * 0.96
            ang = base_ang + t * math.pi * 2.6
            r_mid = 0.185
            m = (
                Matrix.Translation((r_mid * math.cos(ang), r_mid * math.sin(ang), az))
                @ Matrix.Rotation(ang, 4, 'Z')
                @ Matrix.Rotation(math.radians(26.0), 4, 'X')
                @ Matrix.Diagonal((0.15, 0.12, 0.028, 1.0))
            )
            bmesh.ops.create_cube(bm_auger, size=1.0, matrix=m)
    # Tri-cone heavy tungsten-carbide roller-cone bit body (Z: -0.72 .. -1.15)
    add_cyl(bm_auger, (0.0, 0.0, -0.78), 0.25, 0.20, 0.16, segs=18)
    for k in range(3):
        ang = 2.0 * math.pi * k / 3.0
        ca, sa = math.cos(ang), math.sin(ang)
        # Bit leg yoke
        add_box(bm_auger, (0.16 * ca, 0.16 * sa, -0.88), (0.10, 0.085, 0.18), rot_euler=(0.0, 0.0, ang))
        # Angled toothed roller-cone cutter pointing inward & downward
        cone_mat = (
            Matrix.Translation((0.115 * ca, 0.115 * sa, -1.00))
            @ Matrix.Rotation(ang, 4, 'Z')
            @ Matrix.Rotation(math.radians(-42.0), 4, 'Y')
        )
        bmesh.ops.create_cone(
            bm_auger, cap_ends=True, cap_tris=False, segments=12,
            radius1=0.105, radius2=0.022, depth=0.22, matrix=cone_mat,
        )
    # Central pilot chisel point at Z = -1.14
    add_cyl(bm_auger, (0.0, 0.0, -1.07), 0.055, 0.012, 0.16, segs=8)
    bake_objs.append(create_mesh_obj("Deep_DrillAuger", bm_auger, mat_carbide, smooth=False))

    # =========================================================================
    # 4. Rear -Z Freshwater Cooling Inlet, Coolant Buffer Tank, Glass Window,
    #    Water Level (Deep_CoolantWaterLevel) & Spinning Radiator Fan (Deep_CoolantFan)
    # =========================================================================
    bm_pipe_blue = bmesh.new()
    bm_cool_iron = bmesh.new()
    bm_cool_tank = bmesh.new()
    bm_cool_brass = bmesh.new()
    bm_cool_copper = bmesh.new()
    bm_cool_steel = bmesh.new()

    # Rear -Z Water Inlet Flange at Unity (0, 0.14, -2.18) -> Blender (0, +2.18, 0.14), face at +2.24
    add_pipe_segment(bm_cool_steel, (0.0, 1.72, 0.14), (0.0, 2.24, 0.14), 0.082, segs=18)
    add_cyl(bm_cool_iron, (0.0, 2.22, 0.14), 0.145, 0.145, 0.044, segs=22, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    for k in range(6):
        ang = math.radians(k * 60.0)
        add_bolt(bm_cool_iron, (0.116 * math.cos(ang), 2.246, 0.14 + 0.116 * math.sin(ang)),
                 radius=0.013, height=0.016, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    # Standard Blue Identification Collar
    add_cyl(bm_pipe_blue, (0.0, 2.11, 0.14), 0.105, 0.105, 0.12, segs=20, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    # Brass hex union + shutoff valve wheel + riser pipe routing to coolant tank (-1.48, +1.25)
    add_cyl(bm_cool_brass, (0.0, 1.98, 0.14), 0.108, 0.108, 0.06, segs=6, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    add_pipe_polyline(bm_cool_steel, [
        (0.0, 1.78, 0.14),
        (0.0, 1.78, 0.52),
        (-1.48, 1.78, 0.52),
        (-1.48, 1.48, 0.52),
    ], radius=0.065, segs=14)
    # Valve wheel atop inlet elbow
    add_cyl(bm_cool_brass, (0.0, 1.78, 0.64), 0.018, 0.018, 0.16, segs=10)
    add_hollow_ring_z(bm_cool_brass, (0.0, 1.78, 0.72), 0.11, 0.088, 0.022, segs=18)

    # Right-Rear Coolant Buffer Tank at Unity (+1.48, 1.12, -1.25) -> Blender (-1.48, +1.25, 1.12)
    tx, ty = -1.48, 1.25
    # Heavy cast-iron base cradle & top cap ring
    add_box(bm_cool_iron, (tx, ty, 0.36), (0.88, 0.88, 0.16))
    add_cyl(bm_cool_tank, (tx, ty + 0.06, 1.12), 0.40, 0.40, 1.38, segs=24)
    add_cyl(bm_cool_iron, (tx, ty + 0.06, 1.84), 0.43, 0.36, 0.12, segs=24)
    for hz in (0.62, 1.12, 1.62):
        add_hollow_ring_z(bm_cool_iron, (tx, ty + 0.06, hz), 0.43, 0.39, 0.045, segs=24)
    # Coolant feed line from tank top to derrick mud standpipe (-1.05, 1.05)
    add_pipe_polyline(bm_cool_brass, [
        (tx, ty + 0.06, 1.90),
        (tx, ty + 0.06, 2.08),
        (-1.05, 1.05, 2.08),
        (-1.05, 1.05, 1.88),
    ], radius=0.040, segs=12)

    # Prominent Front-Facing Vertical Borosilicate Sight-Glass Housing (Blender (-1.48, +0.86, 1.12))
    sg_x, sg_y, sg_z = tx, ty - 0.38, 1.12
    add_cyl(bm_cool_iron, (sg_x, sg_y, 0.50), 0.21, 0.21, 0.10, segs=22)
    add_cyl(bm_pipe_blue, (sg_x, sg_y, 0.56), 0.215, 0.215, 0.04, segs=22)
    add_cyl(bm_cool_iron, (sg_x, sg_y, 1.74), 0.21, 0.21, 0.10, segs=22)
    add_cyl(bm_pipe_blue, (sg_x, sg_y, 1.68), 0.215, 0.215, 0.04, segs=22)
    # Connecting bridge elbows between main tank & sight column
    add_pipe_segment(bm_cool_iron, (tx, ty - 0.10, 0.52), (sg_x, sg_y, 0.52), 0.065, segs=12)
    add_pipe_segment(bm_cool_iron, (tx, ty - 0.10, 1.72), (sg_x, sg_y, 1.72), 0.065, segs=12)
    # 3 protective vertical steel cage rods around sight glass
    for k in range(3):
        ang = math.radians(-150.0 + k * 60.0)
        add_cyl(bm_cool_steel, (sg_x + 0.205 * math.cos(ang), sg_y + 0.205 * math.sin(ang), sg_z),
                0.014, 0.014, 1.24, segs=10)
    for gz in (0.86, 1.12, 1.38):
        add_hollow_ring_z(bm_cool_steel, (sg_x, sg_y, gz), 0.202, 0.186, 0.018, segs=22)

    # Side Heat-Exchanger Copper Radiator & Shroud on outer -X flank (Blender (-1.92, +1.25, 1.12))
    rx_f, ry_f, rz_f = -1.90, ty, 1.12
    add_box(bm_cool_iron, (rx_f + 0.06, ry_f, rz_f), (0.16, 0.64, 0.72))
    for fin in range(11):
        fz = rz_f - 0.28 + fin * 0.056
        add_box(bm_cool_copper, (rx_f + 0.02, ry_f, fz), (0.09, 0.56, 0.012))
    # Circular cast-iron fan shroud facing -X Blender (+X Unity)
    add_hollow_ring_x(bm_cool_iron, (rx_f - 0.05, ry_f, rz_f), 0.29, 0.245, 0.12, segs=24)
    # Crossed protective safety bars over fan shroud
    for g_ang in (0.0, math.pi * 0.25, math.pi * 0.5, math.pi * 0.75):
        add_box(bm_cool_steel, (rx_f - 0.115, ry_f, rz_f), (0.012, 0.52, 0.012), rot_euler=(g_ang, 0.0, 0.0))

    bake_objs.append(create_mesh_obj("Deep_PipeBlue", bm_pipe_blue, mat_pipe_blue, smooth=True))
    bake_objs.append(create_mesh_obj("Deep_CoolantIron", bm_cool_iron, mat_iron, smooth=True))
    bake_objs.append(create_mesh_obj("Deep_CoolantTankBody", bm_cool_tank, mat_tank, smooth=True))
    bake_objs.append(create_mesh_obj("Deep_CoolantBrass", bm_cool_brass, mat_brass, smooth=True))
    bake_objs.append(create_mesh_obj("Deep_CoolantCopper", bm_cool_copper, mat_copper, smooth=False))
    bake_objs.append(create_mesh_obj("Deep_CoolantSteel", bm_cool_steel, mat_steel, smooth=True))

    # Analog pressure gauge on top-front of coolant tank
    bake_objs.extend(append_common_part(
        "gauge_round_analog.blend",
        "Deep_CoolantGauge",
        location=(tx + 0.26, ty - 0.30, 1.56),
        rotation_euler=(0.0, 0.0, 0.0),
        scale=(1.15, 1.15, 1.15),
        material_remap=part_mat_remap,
        fallback_mat=mat_brass,
    ))

    # DYNAMIC UNBAKED: Translucent Sight-Glass Cylinder (Deep_CoolantGlass) + Water Column (Deep_CoolantWaterLevel)
    bm_glass = bmesh.new()
    add_cyl(bm_glass, (sg_x, sg_y, sg_z), 0.184, 0.184, 1.14, segs=24)
    dynamic_objs.append(create_mesh_obj("Deep_CoolantGlass", bm_glass, mat_glass, smooth=True))

    bm_water = bmesh.new()
    add_cyl(bm_water, (sg_x, sg_y, sg_z), 0.158, 0.158, 1.10, segs=22)
    dynamic_objs.append(create_mesh_obj("Deep_CoolantWaterLevel", bm_water, mat_water, smooth=True))

    # ANIMATED PART 6: Deep_CoolantFan (Pivot Unity (+1.95, 1.12, -1.25) -> Blender (-1.95, +1.25, 1.12))
    # 6-blade industrial radiator fan spinning around X axis!
    bm_fan = bmesh.new()
    fx_c, fy_c, fz_c = -1.95, ty, rz_f
    add_cyl(bm_fan, (fx_c, fy_c, fz_c), 0.058, 0.058, 0.08, segs=16, rot_euler=(0.0, math.pi * 0.5, 0.0))
    for k in range(6):
        ang = 2.0 * math.pi * k / 6.0
        ca, sa = math.cos(ang), math.sin(ang)
        m = (
            Matrix.Translation((fx_c, fy_c + 0.135 * ca, fz_c + 0.135 * sa))
            @ Matrix.Rotation(ang, 4, 'X')
            @ Matrix.Rotation(math.radians(28.0), 4, 'Y')
            @ Matrix.Diagonal((0.014, 0.175, 0.068, 1.0))
        )
        bmesh.ops.create_cube(bm_fan, size=1.0, matrix=m)
    bake_objs.append(create_mesh_obj("Deep_CoolantFan", bm_fan, mat_moving_hazard, smooth=False, bevel_width=0.002))

    # =========================================================================
    # 5. Left -X Drill-Bit Supply Bay & Conveyor Input Portal
    #    Portal : Unity (-2.25, 0.65, 0.0) -> Blender (+2.25, 0.0, 0.65)
    #    Bay    : Unity (-1.85, 0.86, 0.0) -> Blender (+1.85, 0.0, 0.86)
    # =========================================================================
    bake_objs.extend(append_common_part(
        "conveyor_portal.blend",
        "Deep_DrillInPortal",
        location=(1.886, 0.0, 0.0),
        rotation_euler=(0.0, 0.0, 0.0),
        material_remap=part_mat_remap,
        fallback_mat=mat_steel,
    ))

    bm_bay = bmesh.new()
    bm_bay_haz = bmesh.new()
    bm_spare_bits = bmesh.new()
    # Heavy drill-bit magazine cradle & auto-loader chute (X: 1.15 .. 1.89, Y: -0.46 .. +0.46)
    add_box(bm_bay, (1.52, 0.0, 0.45), (0.74, 0.86, 0.34))
    add_box(bm_bay, (1.52, -0.40, 0.92), (0.74, 0.06, 0.62))
    add_box(bm_bay, (1.52,  0.40, 0.92), (0.74, 0.06, 0.62))
    # Rear magazine hood bar & hazard trim
    add_box(bm_bay_haz, (1.92, 0.0, 1.25), (0.28, 0.78, 0.065))
    add_box(bm_bay_haz, (1.52, -0.44, 0.72), (0.68, 0.024, 0.08))
    add_box(bm_bay_haz, (1.52,  0.44, 0.72), (0.68, 0.024, 0.08))
    # Rollers flush at Z = 0.65m inside drill-in portal
    for rx in (1.96, 2.08, 2.20):
        add_cyl(bm_bay, (rx, 0.0, CONVEYOR_SURFACE_Z - 0.030), 0.030, 0.030, CONVEYOR_INNER_W - 0.03,
                segs=12, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    # 3 visible spare alloy drill bits racked neatly inside the open-top magazine bay!
    for idx, by_b in enumerate((-0.22, 0.0, 0.22)):
        add_cyl(bm_spare_bits, (1.50, by_b, 0.84), 0.042, 0.042, 0.36, segs=6, rot_euler=(0.0, math.pi * 0.5, 0.0))
        add_cyl(bm_spare_bits, (1.28, by_b, 0.84), 0.082, 0.018, 0.16, segs=12, rot_euler=(0.0, -math.pi * 0.5, 0.0))
        add_cyl(bm_spare_bits, (1.68, by_b, 0.84), 0.062, 0.062, 0.06, segs=12, rot_euler=(0.0, math.pi * 0.5, 0.0))

    bake_objs.append(create_mesh_obj("Deep_DrillBitBay", bm_bay, mat_steel, smooth=False))
    bake_objs.append(create_mesh_obj("Deep_DrillBayHazard", bm_bay_haz, mat_hazard, smooth=False, bevel_width=0.003))
    bake_objs.append(create_mesh_obj("Deep_SpareDrillBits", bm_spare_bits, mat_brass, smooth=False))

    # =========================================================================
    # 6. Front +Z Ore Output Portal & Discharge Shale-Shaker Chute
    #    Portal : Unity (0.0, 0.65, +2.25) -> Blender (0.0, -2.25, 0.65)
    #    Bay    : Unity (0.0, 0.88, +1.98) -> Blender (0.0, -1.98, 0.88)
    # =========================================================================
    bake_objs.extend(append_common_part(
        "conveyor_portal.blend",
        "Deep_OreOutPortal",
        location=(0.0, -1.886, 0.0),
        rotation_euler=(0.0, 0.0, -math.pi * 0.5),
        material_remap=part_mat_remap,
        fallback_mat=mat_steel,
    ))

    bm_out = bmesh.new()
    bm_out_haz = bmesh.new()
    # Sloped ore discharge trough connecting moonpool collar (Y=-0.88, Z=0.80) -> portal (Y=-1.89, Z=0.65)
    add_box(bm_out, (0.0, -1.38, 0.70), (0.72, 1.04, 0.065), rot_euler=(math.radians(8.5), 0.0, 0.0))
    for sx in (-0.345, 0.345):
        add_box(bm_out, (sx, -1.38, 0.96), (0.055, 1.04, 0.50), rot_euler=(math.radians(8.5), 0.0, 0.0))
        add_box(bm_out, (sx, -1.16, 0.48), (0.08, 0.08, 0.40))
        add_box(bm_out, (sx, -1.64, 0.46), (0.08, 0.08, 0.36))
    # Rollers flush at Z = 0.65m inside output portal
    for ry in (-2.20, -2.07, -1.94, -1.80):
        add_cyl(bm_out, (0.0, ry, CONVEYOR_SURFACE_Z - 0.030), 0.030, 0.030, CONVEYOR_INNER_W - 0.03,
                segs=12, rot_euler=(0.0, math.pi * 0.5, 0.0))
    add_box(bm_out_haz, (0.0, -1.98, 1.25), (0.78, 0.28, 0.065))

    bake_objs.append(create_mesh_obj("Deep_OutputChute", bm_out, mat_steel, smooth=False))
    bake_objs.append(create_mesh_obj("Deep_OutputHazard", bm_out_haz, mat_hazard, smooth=False, bevel_width=0.003))

    # =========================================================================
    # 7. Front-Left 3D Seabed Sonar Terminal & Front-Right Power Breaker + Beacon
    #    Sonar Pedestal : Unity (-1.38, 1.05, +1.62) -> Blender (+1.38, -1.62, 1.05)
    #    ScreenQuad     : Unity (-1.38, 1.24, +1.86) -> Blender (+1.38, -1.86, 1.24), 1.02 x 0.82
    #    Power Breaker  : Unity (+1.48, 1.05, +1.62) -> Blender (-1.48, -1.62, 1.05)
    #    Status Beacon  : Unity (+1.48, 1.48, +1.62) -> Blender (-1.48, -1.62, 1.48)
    # =========================================================================
    bm_term_dark = bmesh.new()
    bm_term_hull = bmesh.new()
    bm_term_steel = bmesh.new()
    bm_term_haz = bmesh.new()

    scx, scy = 1.38, -1.62
    # Main rugged offshore sonar console cabinet (Z: 0.28 .. 1.76, Y: -1.85 .. -1.39; width 1.12m clears corner bollard!)
    add_box(bm_term_dark, (scx, scy, 1.02), (1.12, 0.46, 1.48))
    add_box(bm_term_hull, (scx - 0.57, scy, 1.00), (0.026, 0.38, 1.28))
    add_box(bm_term_hull, (scx + 0.57, scy, 1.00), (0.026, 0.38, 1.28))
    add_box(bm_term_hull, (scx, scy + 0.24, 1.00), (0.98, 0.028, 1.28))
    for lv in range(6):
        add_box(bm_term_dark, (scx, scy + 0.256, 0.58 + lv * 0.11), (0.68, 0.018, 0.04))

    # Brushed steel bezel strictly framing Deep_ScreenQuad (1.02m W x 0.82m H at Y = -1.86, Z = 1.24)
    # Backing face sits at Y = -1.850 so screen quad at Y = -1.860 is 10mm proud (zero Z-fighting!)
    sw, sh, sz_c = 1.02, 0.82, 1.24
    bt = 0.048
    add_box(bm_term_steel, (scx, -1.862, sz_c + sh * 0.5 + bt * 0.5), (sw + bt * 2, 0.044, bt))
    add_box(bm_term_steel, (scx, -1.862, sz_c - sh * 0.5 - bt * 0.5), (sw + bt * 2, 0.044, bt))
    add_box(bm_term_steel, (scx - sw * 0.5 - bt * 0.5, -1.862, sz_c), (bt, 0.044, sh))
    add_box(bm_term_steel, (scx + sw * 0.5 + bt * 0.5, -1.862, sz_c), (bt, 0.044, sh))
    for bx in (scx - 0.53, scx + 0.53):
        for bz in (sz_c - 0.43, sz_c + 0.43):
            add_bolt(bm_term_steel, (bx, -1.886, bz), radius=0.012, height=0.010, rot_euler=(math.pi * 0.5, 0.0, 0.0))

    # Overhead offshore storm visor & hazard brow
    add_box(bm_term_hull, (scx, -1.78, 1.76), (1.24, 0.58, 0.075))
    add_box(bm_term_haz, (scx, -2.06, 1.75), (1.22, 0.032, 0.062))
    # Lower operator shelf & grab bar
    add_box(bm_term_steel, (scx, -1.91, 0.68), (1.10, 0.14, 0.048))
    add_pipe_segment(bm_term_steel, (scx - 0.48, -2.00, 0.68), (scx + 0.48, -2.00, 0.68), 0.018, segs=10)
    add_pipe_segment(bm_term_steel, (scx - 0.48, -1.91, 0.68), (scx - 0.48, -2.00, 0.68), 0.018, segs=10)
    add_pipe_segment(bm_term_steel, (scx + 0.48, -1.91, 0.68), (scx + 0.48, -2.00, 0.68), 0.018, segs=10)

    # Front-Right Heavy Power Breaker Pedestal at Blender (-1.48, -1.62, 1.05) -> Unity (+1.48, 1.05, +1.62)
    pb_x, pb_y = -1.48, -1.62
    add_box(bm_term_dark, (pb_x, pb_y, 0.84), (0.44, 0.36, 1.12))
    add_box(bm_term_steel, (pb_x, pb_y, 0.32), (0.54, 0.46, 0.08))
    add_box(bm_term_haz, (pb_x, pb_y - 0.185, 1.32), (0.42, 0.022, 0.08))
    add_box(bm_term_haz, (pb_x, pb_y - 0.185, 0.56), (0.42, 0.022, 0.08))

    # Caged Warning Beacon Housing atop Breaker Pedestal (base at Z = 1.40, lens centered at Z = 1.48)
    bc_z = 1.40
    add_cyl(bm_term_steel, (pb_x, pb_y, bc_z + 0.018), 0.088, 0.080, 0.036, segs=22)
    add_hollow_ring_z(bm_term_steel, (pb_x, pb_y, bc_z + 0.085), 0.080, 0.070, 0.012, segs=22)
    add_hollow_ring_z(bm_term_steel, (pb_x, pb_y, bc_z + 0.155), 0.070, 0.060, 0.012, segs=22)
    for k in range(4):
        ang = math.radians(k * 90.0)
        add_cyl(bm_term_steel, (pb_x + 0.074 * math.cos(ang), pb_y + 0.074 * math.sin(ang), bc_z + 0.10),
                0.008, 0.008, 0.155, segs=8)

    bake_objs.append(create_mesh_obj("Deep_TerminalDark", bm_term_dark, mat_dark, smooth=False, bevel_width=0.006))
    bake_objs.append(create_mesh_obj("Deep_TerminalHull", bm_term_hull, mat_derrick, smooth=False, bevel_width=0.005))
    bake_objs.append(create_mesh_obj("Deep_TerminalSteel", bm_term_steel, mat_steel, smooth=False))
    bake_objs.append(create_mesh_obj("Deep_TerminalHazard", bm_term_haz, mat_hazard, smooth=False, bevel_width=0.003))

    # Heavy Knife Breaker Throw Switch on front of Power Breaker Pedestal
    bake_objs.extend(append_common_part(
        "switch_knife_breaker.blend",
        "Deep_PowerBreaker",
        location=(pb_x, pb_y - 0.18, 1.06),
        rotation_euler=(0.0, 0.0, 0.0),
        scale=(1.35, 1.35, 1.35),
        material_remap=part_mat_remap,
        fallback_mat=mat_iron,
    ))

    # DYNAMIC UNBAKED: Exact Flat Vertical Sonar Screen Quad (Deep_ScreenQuad)
    create_uv_screen_quad(
        "Deep_ScreenQuad", 1.02, 0.82,
        Matrix.Translation((1.38, -1.860, 1.24)),
        mat_screen, dynamic_objs,
    )

    # DYNAMIC UNBAKED: Glowing Warning Beacon Dome (Deep_StatusLed) at Blender (-1.48, -1.62, 1.48)
    bm_led = bmesh.new()
    add_cyl(bm_led, (pb_x, pb_y, 1.49), 0.058, 0.052, 0.105, segs=18)
    bmesh.ops.create_uvsphere(bm_led, u_segments=16, v_segments=10, radius=0.052,
                              matrix=Matrix.Translation((pb_x, pb_y, 1.542)))
    dynamic_objs.append(create_mesh_obj("Deep_StatusLed", bm_led, mat_led, smooth=True))

    # =========================================================================
    # 8. Rear-Right Power Terminal Block
    #    Unity (+1.55..+1.75, 0.30, -2.02) -> Blender (-1.55..-1.75, +2.02, 0.30)
    #    Note: rotated 180 deg around Z swaps local +/-X, so swap red/blue poles to match GetPowerTerminalPositions!
    # =========================================================================
    tb_remap = dict(part_mat_remap)
    tb_remap["Mat_RedTerminal"] = mat_term_blue
    tb_remap["Mat_BlueTerminal"] = mat_term_red
    tb_baked, tb_dyn = append_common_part(
        "terminal_power_block.blend",
        "Deep_PowerTerminal",
        location=(-1.65, 1.96, 0.27),
        rotation_euler=(0.0, 0.0, math.pi),
        scale=(0.68, 0.85, 0.85),
        material_remap=tb_remap,
        fallback_mat=mat_iron,
        unbaked_mat_names={"Mat_RedTerminal", "Mat_BlueTerminal"},
    )
    bake_objs.extend(tb_baked)
    dynamic_objs.extend(tb_dyn)

    # =========================================================================
    # Bake Cycles Contact AO Atlas & Export .blend + .obj
    # =========================================================================
    bake_ao_atlas(bake_objs, source_bake_mats)

    blend_path = os.path.join(OUT_DIR, "deep_mining_platform.blend")
    obj_path = os.path.join(OUT_DIR, "deep_mining_platform.obj")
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
    min_co = Vector((1e9, 1e9, 1e9))
    max_co = Vector((-1e9, -1e9, -1e9))
    for o in mesh_objs:
        for v in o.data.vertices:
            p = o.matrix_world @ v.co
            for i in range(3):
                if p[i] < min_co[i]: min_co[i] = p[i]
                if p[i] > max_co[i]: max_co[i] = p[i]
    print(f"[DeepMining] Exported {obj_path} (parts={len(mesh_objs)}, total_tris={total_tris})")
    print(f"[DeepMining] Blender BBox: min=({min_co.x:.3f}, {min_co.y:.3f}, {min_co.z:.3f}), max=({max_co.x:.3f}, {max_co.y:.3f}, {max_co.z:.3f})")

    # Three-point studio lighting for EEVEE previews
    for lname, lloc, lrot, energy, lcol in [
        ("KeySun", (6.0, -7.0, 8.0), (math.radians(46), 0.0, math.radians(36)), 3.2, (1.0, 0.96, 0.90)),
        ("FillSun", (-6.5, -4.5, 5.0), (math.radians(52), 0.0, math.radians(-52)), 1.5, (0.76, 0.88, 1.0)),
        ("RimSun", (0.0, 7.5, 6.0), (math.radians(130), 0.0, 0.0), 1.4, (0.95, 0.90, 0.85)),
    ]:
        ldata = bpy.data.lights.new(lname, type='SUN')
        ldata.energy = energy
        ldata.color = lcol
        lobj = bpy.data.objects.new(lname, ldata)
        bpy.context.collection.objects.link(lobj)
        lobj.location = Vector(lloc)
        lobj.rotation_euler = Euler(lrot, 'XYZ')

    render_preview((6.4, -7.2, 4.4), (0.0, 0.0, 1.95), os.path.join(OUT_DIR, "preview_hero.png"))
    render_preview((-6.4, 7.2, 4.2), (0.0, 0.0, 1.95), os.path.join(OUT_DIR, "preview_rear.png"))
    print("[DeepMining] Rendered preview_hero.png & preview_rear.png")


if __name__ == "__main__":
    build_deep_mining_platform()
