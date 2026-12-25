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
# Industrial Raft — Shallow Auto Mining Platform (ShallowMiningPlatform, 29053)
#   Footprint : 2x2 Foundations (Unity X,Z in [-1.50, +1.50])
#               Base footpads flush at Z = 0.00m; under-skid cable corridor Z in [0.00, 0.14]
#   Coordinate System (VisualRoot = Identity in Unity):
#     Blender (bx, by, bz) -> Unity (-bx, bz, -by)
#     Unity (ux, uy, uz)   -> Blender (-ux, -uz, uy)
#     Front (+Z Unity)     = -Y (Blender)
#     Rear  (-Z Unity)     = +Y (Blender)
#     Left  (+X Unity)     = -X (Blender)  [Pump / Flywheel / Trommel / Output]
#     Right (-X Unity)     = +X (Blender)  [Filter Screen / Power Switch / Sonar / Boom]
#
#   Exact Unity Contracts:
#     - Output Conveyor Portal : Unity (+0.55, 0.65, +1.50) -> Blender (-0.55, -1.50, 0.65)
#     - Filter Screen Quad     : Unity (-0.62, 1.14, +1.11), 0.96m x 0.76m -> Blender (+0.62, -1.11, 1.14)
#     - Power Switch Box       : Unity (-1.24, 1.10, +0.88) -> Blender (+1.24, -0.88, 1.10)
#     - Status Beacon LED      : Unity (-1.24, 1.36, +0.88) -> Blender (+1.24, -0.88, 1.36)
#     - Power Terminals        : Unity (+0.95..+1.13, 0.30, -1.25) -> Blender (-0.95..-1.13, +1.25, 0.30)
#     - SonarHeadPivot         : Unity (-0.62, 1.72, -0.58) -> Blender (+0.62, +0.58, 1.72)
#     - HarvestBoomPivot       : Unity (-0.62, 1.05, -1.05) -> Blender (+0.62, +1.05, 1.05)
#     - SuctionImpellerPivot   : Unity (-0.62, -0.55, -2.00) -> Blender (+0.62, +2.00, -0.55)
#     - SeparatorDrumPivot     : Unity (+0.55, 1.48, +0.25) -> Blender (-0.55, -0.25, 1.48)
#     - PumpFlywheelPivot      : Unity (+1.18, 0.54, -0.42) -> Blender (-1.18, +0.42, 0.54)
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
    noise_macro.inputs["Scale"].default_value = 3.0 if style != "wood" else 5.5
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
        mul_freq.inputs[1].default_value = 4.6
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
        z_ao.inputs["From Max"].default_value = 1.50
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
    print(f"[ShallowMining] Smart-UV packing {len(bake_objs)} parts into {BAKE_RES}x{BAKE_RES} AO atlas...")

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

    print("[ShallowMining] Baking Cycles Contact AO Atlas (1024x1024, samples=16)...")
    bpy.ops.object.bake(type='EMIT')

    ao_path = os.path.join(OUT_DIR, "shallow_mining_platform_ao.png")
    img_ao.filepath_raw = ao_path
    img_ao.file_format = 'PNG'
    img_ao.save()

    for mat in source_mats:
        nt = mat.node_tree
        out = nt.nodes.get("MatOutput")
        bsdf = nt.nodes.get("MainBSDF")
        if out is not None and bsdf is not None:
            nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])

    print(f"[ShallowMining] Baked Contact AO atlas in {time.time() - t0:.1f}s -> {ao_path}")


def render_preview(cam_loc, target_loc, out_path, res=(1200, 820)):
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
        scene.world = bpy.data.worlds.new("ShallowPreviewWorld")
    scene.world.use_nodes = True
    bg = next((n for n in scene.world.node_tree.nodes if n.type == 'BACKGROUND'), None)
    if bg:
        bg.inputs[0].default_value = (0.12, 0.21, 0.29, 1.0)
        bg.inputs[1].default_value = 0.92

    cam_data = bpy.data.cameras.new("PreviewCam")
    cam_data.lens = 38.0
    cam_obj = bpy.data.objects.new("PreviewCam", cam_data)
    bpy.context.collection.objects.link(cam_obj)
    cam_obj.location = Vector(cam_loc)
    cam_obj.rotation_euler = (Vector(target_loc) - cam_obj.location).to_track_quat('-Z', 'Y').to_euler()
    scene.camera = cam_obj

    bpy.ops.render.render(write_still=True)
    bpy.data.objects.remove(cam_obj, do_unlink=True)
    bpy.data.cameras.remove(cam_data, do_unlink=True)


def build_shallow_mining_platform():
    clear_scene()

    # =========================================================================
    # Materials
    # =========================================================================
    mat_iron = make_stylized_bake_mat("Mat_CastIron", (0.20, 0.22, 0.25), metallic=0.74, roughness=0.48, style="metal")
    mat_steel = make_stylized_bake_mat("Mat_WeatheredSteel", (0.48, 0.52, 0.56), metallic=0.82, roughness=0.36, style="metal")
    mat_hull = make_stylized_bake_mat("Mat_MarineTeal", (0.16, 0.44, 0.48), metallic=0.20, roughness=0.44, style="metal")
    mat_wood = make_stylized_bake_mat("Mat_Driftwood", (0.48, 0.33, 0.20), metallic=0.00, roughness=0.84, style="wood")
    mat_hazard = make_stylized_bake_mat("Mat_HazardYellow", (0.88, 0.65, 0.13), metallic=0.10, roughness=0.45, style="hazard")
    mat_rubber = make_stylized_bake_mat("Mat_RubberHose", (0.13, 0.14, 0.16), metallic=0.02, roughness=0.80, style="metal")
    mat_dark = make_stylized_bake_mat("Mat_DarkPanel", (0.13, 0.15, 0.18), metallic=0.24, roughness=0.44, style="metal")
    mat_brass = make_stylized_bake_mat("Mat_Brass", (0.80, 0.60, 0.22), metallic=0.88, roughness=0.30, style="metal")
    mat_dial = make_stylized_bake_mat("Mat_InstrumentDial", (0.88, 0.85, 0.76), metallic=0.00, roughness=0.25, style="metal")
    mat_red_paint = make_stylized_bake_mat("Mat_PaintRed", (0.72, 0.18, 0.14), metallic=0.14, roughness=0.40, style="metal")

    # Moving-part local-AO materials (no dark contact shadows baked from stationary neighbors!)
    mat_moving_steel = make_stylized_bake_mat("Mat_MovingSteel", (0.54, 0.58, 0.62), metallic=0.84, roughness=0.34, style="metal", ao_only_local=True)
    mat_moving_iron = make_stylized_bake_mat("Mat_MovingIron", (0.22, 0.24, 0.28), metallic=0.76, roughness=0.46, style="metal", ao_only_local=True)
    mat_moving_hazard = make_stylized_bake_mat("Mat_MovingHazard", (0.90, 0.66, 0.14), metallic=0.12, roughness=0.44, style="hazard", ao_only_local=True)

    source_bake_mats = [
        mat_iron, mat_steel, mat_hull, mat_wood, mat_hazard, mat_rubber,
        mat_dark, mat_brass, mat_dial, mat_red_paint,
        mat_moving_steel, mat_moving_iron, mat_moving_hazard,
    ]

    # Dynamic / unbaked materials
    mat_screen = make_simple_mat("Mat_Screen", (0.04, 0.20, 0.26), metallic=0.04, roughness=0.16,
                                 emission=(0.06, 0.58, 0.74), emission_strength=1.8)
    mat_led = make_simple_mat("Mat_StatusLed", (0.18, 0.94, 0.56), metallic=0.06, roughness=0.18,
                              emission=(0.18, 0.94, 0.56), emission_strength=2.4)
    mat_term_red = make_simple_mat("Mat_RedTerminal", (0.86, 0.18, 0.14), metallic=0.38, roughness=0.38)
    mat_term_blue = make_simple_mat("Mat_BlueTerminal", (0.16, 0.44, 0.88), metallic=0.38, roughness=0.38)

    bake_objs = []
    dynamic_objs = []

    part_mat_remap = {
        "Mat_PartHull": mat_hull,
        "Mat_PartIron": mat_iron,
        "Mat_PartSteel": mat_steel,
        "Mat_PartDark": mat_dark,
        "Mat_PartBrass": mat_brass,
        "Mat_PartRubber": mat_rubber,
        "Mat_PartDial": mat_dial,
        "Mat_PartRed": mat_red_paint,
        "Mat_PartGreen": mat_hull,
        "Mat_PartYellow": mat_hazard,
        "Mat_StatusLed": mat_led,
        "Mat_RedTerminal": mat_term_red,
        "Mat_BlueTerminal": mat_term_blue,
    }

    # =========================================================================
    # 1. 2x2 Heavy Cast-Iron Skid, Driftwood Planking, Hazard Bumper & Cleats
    #    Footpads Z: 0.00..0.14 (under-skid cable corridor clearance!)
    #    Deck structure Z: 0.14..0.28
    # =========================================================================
    bm_skid = bmesh.new()
    # 6 heavy cast-iron isolator footpads around perimeter (leaves clear center cable channel)
    for fx in (-1.22, 0.0, 1.22):
        for fy in (-1.22, 1.22):
            add_box(bm_skid, (fx, fy, 0.025), (0.30, 0.30, 0.05))
            add_box(bm_skid, (fx, fy, 0.095), (0.20, 0.20, 0.09))
            for bx in (fx - 0.10, fx + 0.10):
                for by in (fy - 0.10, fy + 0.10):
                    add_bolt(bm_skid, (bx, by, 0.056), radius=0.015, height=0.014)

    # Outer perimeter I-beam frame (X,Y in [-1.36, +1.36], Z in [0.14, 0.26])
    for sx in (-1.30, 1.30):
        add_box(bm_skid, (sx, 0.0, 0.20), (0.06, 2.70, 0.12))
        add_box(bm_skid, (sx, 0.0, 0.148), (0.16, 2.74, 0.022))
        add_box(bm_skid, (sx, 0.0, 0.252), (0.16, 2.74, 0.022))
        for ry in (-1.05, -0.52, 0.0, 0.52, 1.05):
            add_bolt(bm_skid, (sx + (0.088 if sx > 0 else -0.088), ry, 0.20),
                     radius=0.014, height=0.014, rot_euler=(0.0, math.pi * 0.5, 0.0))

    for sy in (-1.30, 1.30):
        add_box(bm_skid, (0.0, sy, 0.20), (2.66, 0.12, 0.12))
        add_box(bm_skid, (0.0, sy, 0.148), (2.74, 0.16, 0.022))
        add_box(bm_skid, (0.0, sy, 0.252), (2.74, 0.16, 0.022))

    # Internal transverse cross-bearers
    for cy in (-0.45, 0.45):
        add_box(bm_skid, (0.0, cy, 0.20), (2.52, 0.10, 0.11))

    # 4 corner marine tie-down cleats
    for cx in (-1.28, 1.28):
        for cy in (-1.28, 1.28):
            add_box(bm_skid, (cx, cy, 0.295), (0.18, 0.14, 0.03))
            add_cyl(bm_skid, (cx - 0.04, cy, 0.335), 0.018, 0.018, 0.06, segs=10)
            add_cyl(bm_skid, (cx + 0.04, cy, 0.335), 0.018, 0.018, 0.06, segs=10)
            add_box(bm_skid, (cx, cy, 0.368), (0.20, 0.042, 0.028))

    # Rear safety rail around stern edge (skipping boom trunnion opening around bx=+0.62)
    for px in (-1.28, -0.55, 0.05):
        add_cyl(bm_skid, (px, 1.32, 0.68), 0.024, 0.024, 0.80, segs=10)
    add_pipe_segment(bm_skid, (-1.28, 1.32, 1.06), (0.05, 1.32, 1.06), 0.022, segs=10)
    add_pipe_segment(bm_skid, (-1.28, 1.32, 0.68), (0.05, 1.32, 0.68), 0.018, segs=10)
    # Left (-X Unity = +X Blender) short stern corner rail
    add_cyl(bm_skid, (1.28, 1.32, 0.68), 0.024, 0.024, 0.80, segs=10)
    add_cyl(bm_skid, (1.28, 0.58, 0.68), 0.024, 0.024, 0.80, segs=10)
    add_pipe_segment(bm_skid, (1.28, 1.32, 1.06), (1.28, 0.58, 1.06), 0.022, segs=10)
    add_pipe_segment(bm_skid, (1.28, 1.32, 0.68), (1.28, 0.58, 0.68), 0.018, segs=10)

    bake_objs.append(create_mesh_obj("Shallow_SkidFrame", bm_skid, mat_iron, smooth=False))

    # Upper Steel Deck Plate (Z: 0.22..0.28)
    bm_deck = bmesh.new()
    add_box(bm_deck, (0.0, 0.0, 0.25), (2.72, 2.72, 0.06))
    for rx in (-0.95, 0.0, 0.95):
        add_box(bm_deck, (rx, 0.0, 0.283), (0.045, 2.60, 0.008))
    bake_objs.append(create_mesh_obj("Shallow_DeckPlate", bm_deck, mat_steel, smooth=False, bevel_width=0.006))

    # Raft Driftwood Planking Inlays on Front Operator Zone & Rear Service Strip
    bm_wood = bmesh.new()
    for p in range(6):
        py = -1.16 + p * 0.145
        add_box(bm_wood, (0.62, py, 0.296), (1.16, 0.126, 0.032))
    for p in range(4):
        px = -0.05 + p * 0.15
        add_box(bm_wood, (px, 0.62, 0.296), (0.132, 1.18, 0.032))
    bake_objs.append(create_mesh_obj("Shallow_WoodDeck", bm_wood, mat_wood, smooth=False, bevel_width=0.004))

    # Hazard Front Edge Bumper & Rear Stern Caution Strip
    bm_haz = bmesh.new()
    add_box(bm_haz, (0.58, -1.375, 0.24), (1.36, 0.045, 0.088))
    add_box(bm_haz, (-1.12, -1.375, 0.24), (0.42, 0.045, 0.088))
    add_box(bm_haz, (0.0, 1.375, 0.24), (2.56, 0.035, 0.082))
    bake_objs.append(create_mesh_obj("Shallow_HazardBumpers", bm_haz, mat_hazard, smooth=False, bevel_width=0.004))

    # =========================================================================
    # 2. Front +Z Standard Conveyor Output Portal & Discharge Hopper
    #    Unity (+0.55, 0.65, +1.50) -> Blender (-0.55, -1.50, 0.65)
    # =========================================================================
    bake_objs.extend(append_common_part(
        "conveyor_portal.blend",
        "Shallow_OutPortal",
        location=(-0.55, -1.136, 0.0),
        rotation_euler=(0.0, 0.0, -math.pi * 0.5),
        material_remap=part_mat_remap,
        fallback_mat=mat_steel,
    ))

    # Discharge Hopper & Rollers connecting Trommel Drum (-0.55, -0.25, 1.48) -> Output Portal (-0.55, -1.14, 0.65)
    bm_hopper = bmesh.new()
    # Lower horizontal discharge pan & side skirts (Y: -1.14 .. -0.68, Z = 0.65)
    add_box(bm_hopper, (-0.55, -0.92, 0.615), (0.72, 0.48, 0.07))
    for sx in (-0.55 - 0.345, -0.55 + 0.345):
        add_box(bm_hopper, (sx, -0.92, 0.88), (0.05, 0.48, 0.54))
    # Support legs under discharge hopper down to deck Z=0.28
    for sx in (-0.86, -0.24):
        for sy in (-1.08, -0.74):
            add_box(bm_hopper, (sx, sy, 0.445), (0.075, 0.075, 0.33))
            add_box(bm_hopper, (sx, sy, 0.295), (0.13, 0.13, 0.03))
    # Flared ore catch-funnel beneath front mouth of trommel drum (Y: -0.96 .. -0.35, Z: 0.90 .. 1.18)
    add_box(bm_hopper, (-0.55, -0.58, 0.96), (0.82, 0.64, 0.05), rot_euler=(math.radians(24.0), 0.0, 0.0))
    for sx in (-0.94, -0.16):
        add_box(bm_hopper, (sx, -0.60, 1.10), (0.045, 0.68, 0.34))
    # Rear drip tray under entire trommel drum
    add_box(bm_hopper, (-0.55, -0.18, 1.06), (0.84, 1.16, 0.045))
    add_box(bm_hopper, (-0.96, -0.18, 1.16), (0.045, 1.16, 0.20))
    add_box(bm_hopper, (-0.14, -0.18, 1.16), (0.045, 1.16, 0.20))
    bake_objs.append(create_mesh_obj("Shallow_DischargeHopper", bm_hopper, mat_steel, smooth=False, bevel_width=0.005))

    # Machined Discharge Rollers flush at Z = 0.65m inside output bay & portal
    bm_rol = bmesh.new()
    for ry in (-1.42, -1.29, -1.16, -1.03, -0.90, -0.77):
        add_cyl(bm_rol, (-0.55, ry, CONVEYOR_SURFACE_Z - 0.030), 0.030, 0.030, CONVEYOR_INNER_W - 0.03,
                segs=14, rot_euler=(0.0, math.pi * 0.5, 0.0))
    bake_objs.append(create_mesh_obj("Shallow_OutputRollers", bm_rol, mat_steel, smooth=True))

    # Hazard header bar on output portal top
    bm_outhaz = bmesh.new()
    add_box(bm_outhaz, (-0.55, -1.24, 1.245), (0.76, 0.24, 0.06))
    bake_objs.append(create_mesh_obj("Shallow_OutputHazard", bm_outhaz, mat_hazard, smooth=False, bevel_width=0.003))

    # =========================================================================
    # 3. Right-Side (+X Unity = -X Blender) Marine-Teal Slurry Pump, TEFC Motor,
    #    Spinning Flywheel (Shallow_PumpFlywheel) & Trommel Cradle + Drum (Shallow_SeparatorDrum)
    # =========================================================================
    bm_pump_hull = bmesh.new()
    bm_pump_iron = bmesh.new()
    bm_pump_brass = bmesh.new()
    bm_pipes = bmesh.new()

    # Slurry Pump Housing & Volute centered around Blender (-0.56, +0.42, 0.68)
    # Heavy cast-iron base pedestal
    add_box(bm_pump_iron, (-0.58, 0.42, 0.36), (0.98, 0.86, 0.16))
    # Marine-teal main slurry collector tank & pump volute casing
    add_box(bm_pump_hull, (-0.42, 0.46, 0.72), (0.62, 0.74, 0.58))
    add_cyl(bm_pump_hull, (-0.56, 0.42, 0.68), 0.28, 0.28, 0.26, segs=24, rot_euler=(0.0, math.pi * 0.5, 0.0))
    # Bolted pump face cover & suction manifold ring
    add_cyl(bm_pump_iron, (-0.56, 0.42, 0.68), 0.30, 0.30, 0.05, segs=24, rot_euler=(0.0, math.pi * 0.5, 0.0))
    for k in range(8):
        ang = 2.0 * math.pi * k / 8.0
        add_bolt(bm_pump_iron, (-0.695, 0.42 + 0.24 * math.cos(ang), 0.68 + 0.24 * math.sin(ang)),
                 radius=0.013, height=0.014, rot_euler=(0.0, math.pi * 0.5, 0.0))
    # Brass drain valve & sight pressure manifold on pump side
    add_cyl(bm_pump_brass, (-0.42, 0.85, 0.58), 0.036, 0.036, 0.08, segs=12, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    add_hollow_ring_y(bm_pump_brass, (-0.42, 0.90, 0.58), 0.075, 0.058, 0.016, segs=18)

    # Heavy A-Frame Support Stanchions holding the Trommel Separator Drum (Z: 0.28 .. 1.54)
    for sy in (-0.78, 0.32):
        for sx in (-0.98, -0.12):
            add_box(bm_pump_iron, (sx, sy, 0.88), (0.09, 0.09, 1.20))
            add_box(bm_pump_iron, (sx, sy, 0.30), (0.16, 0.16, 0.04))
        # Upper crossbar bearing pillow-block cradle
        add_box(bm_pump_iron, (-0.55, sy, 1.04), (0.94, 0.10, 0.08))
    # Front & rear trunnion bearing blocks at drum centerline (-0.55, -0.84 / +0.34, 1.48)
    for sy in (-0.84, 0.35):
        add_box(bm_pump_iron, (-0.55, sy, 1.26), (0.22, 0.10, 0.44))
        add_cyl(bm_pump_iron, (-0.55, sy, 1.48), 0.095, 0.095, 0.12, segs=18, rot_euler=(math.pi * 0.5, 0.0, 0.0))
        add_cyl(bm_pump_brass, (-0.55, sy, 1.48), 0.060, 0.060, 0.14, segs=16, rot_euler=(math.pi * 0.5, 0.0, 0.0))

    # Slurry Pipes: Rear dredge intake -> Pump -> Trommel Rear Inlet + Overhead Wash Spray Bar
    add_pipe_polyline(bm_pipes, [
        (0.50, 1.05, 0.96),
        (0.18, 1.05, 0.96),
        (0.18, 0.72, 0.68),
        (-0.22, 0.72, 0.68),
    ], radius=0.072, segs=14)
    # Flange collars on intake pipe
    add_cyl(bm_pump_iron, (0.18, 0.72, 0.68), 0.105, 0.105, 0.045, segs=16, rot_euler=(0.0, math.pi * 0.5, 0.0))
    add_cyl(bm_pump_iron, (-0.16, 0.72, 0.68), 0.105, 0.105, 0.045, segs=16, rot_euler=(0.0, math.pi * 0.5, 0.0))

    # Pump discharge riser up into rear trommel inlet (-0.55, +0.36, 1.48)
    add_pipe_polyline(bm_pipes, [
        (-0.55, 0.42, 0.94),
        (-0.55, 0.64, 0.94),
        (-0.55, 0.64, 1.48),
        (-0.55, 0.38, 1.48),
    ], radius=0.068, segs=14)
    add_cyl(bm_pump_iron, (-0.55, 0.64, 1.18), 0.098, 0.098, 0.042, segs=16)

    # Overhead brass wash-down spray pipe arching above trommel drum
    add_pipe_polyline(bm_pump_brass, [
        (-0.55, 0.64, 1.56),
        (-0.55, 0.64, 1.94),
        (-0.55, -0.78, 1.94),
        (-0.55, -0.78, 1.86),
    ], radius=0.024, segs=10)
    for ny in (-0.64, -0.38, -0.12, 0.14):
        add_cyl(bm_pump_brass, (-0.55, ny, 1.90), 0.016, 0.010, 0.055, segs=8)

    # Motor plinth on right edge (-X Blender) for TEFC drive motor
    add_box(bm_pump_iron, (-0.96, 0.42, 0.32), (0.48, 0.56, 0.08))

    # Upper driven pulley & right-angle gearbox shaft connecting V-belt (-1.18, 0.35, 1.48) to trommel rear hub (-0.55, 0.35, 1.48)
    add_box(bm_pump_iron, (-1.04, 0.35, 1.48), (0.14, 0.16, 0.16))
    add_cyl(bm_pump_iron, (-0.82, 0.35, 1.48), 0.036, 0.036, 0.54, segs=12, rot_euler=(0.0, math.pi * 0.5, 0.0))
    add_cyl(bm_pump_iron, (-1.18, 0.35, 1.48), 0.14, 0.14, 0.055, segs=18, rot_euler=(0.0, math.pi * 0.5, 0.0))

    # Stationary V-belt connecting Flywheel (-1.18, 0.42, 0.54) straight up to upper driven pulley (-1.18, 0.35, 1.48)
    bm_belt = bmesh.new()
    add_pipe_segment(bm_belt, (-1.18, 0.24, 0.54), (-1.18, 0.23, 1.48), 0.016, segs=8)
    add_pipe_segment(bm_belt, (-1.18, 0.60, 0.54), (-1.18, 0.47, 1.48), 0.016, segs=8)
    bake_objs.append(create_mesh_obj("Shallow_DriveBelt", bm_belt, mat_rubber, smooth=True))

    bake_objs.append(create_mesh_obj("Shallow_PumpHull", bm_pump_hull, mat_hull, smooth=True))
    bake_objs.append(create_mesh_obj("Shallow_PumpFrameIron", bm_pump_iron, mat_iron, smooth=False))
    bake_objs.append(create_mesh_obj("Shallow_PumpBrass", bm_pump_brass, mat_brass, smooth=True))
    bake_objs.append(create_mesh_obj("Shallow_SlurryPipes", bm_pipes, mat_steel, smooth=True))

    # Reusable TEFC Electric Drive Motor (shaft pointing -X Blender = +X Unity toward flywheel!)
    bake_objs.extend(append_common_part(
        "electric_motor.blend",
        "Shallow_DriveMotor",
        location=(-0.92, 0.42, 0.54),
        rotation_euler=(0.0, 0.0, math.pi * 0.5),
        scale=(0.74, 0.74, 0.74),
        material_remap=part_mat_remap,
        fallback_mat=mat_iron,
    ))

    # Analog Pressure Gauge on front of Slurry Pump housing
    bake_objs.extend(append_common_part(
        "gauge_round_analog.blend",
        "Shallow_PumpGauge",
        location=(-0.38, 0.08, 0.88),
        rotation_euler=(0.0, 0.0, 0.0),
        scale=(1.15, 1.15, 1.15),
        material_remap=part_mat_remap,
        fallback_mat=mat_brass,
    ))

    # ANIMATED PART 1: Shallow_PumpFlywheel (Pivot Blender (-1.18, 0.42, 0.54) -> Unity (+1.18, 0.54, -0.42))
    # Spins around X axis (Unity Vector3.right)!
    bm_fly = bmesh.new()
    fx_c, fy_c, fz_c = -1.18, 0.42, 0.54
    add_hollow_ring_x(bm_fly, (fx_c, fy_c, fz_c), 0.22, 0.165, 0.068, segs=28)
    add_cyl(bm_fly, (fx_c, fy_c, fz_c), 0.062, 0.062, 0.095, segs=18, rot_euler=(0.0, math.pi * 0.5, 0.0))
    for k in range(6):
        ang = 2.0 * math.pi * k / 6.0
        sy_p = fy_c + 0.11 * math.cos(ang)
        sz_p = fz_c + 0.11 * math.sin(ang)
        add_box(bm_fly, (fx_c, sy_p, sz_p), (0.036, 0.13, 0.030), rot_euler=(ang, 0.0, 0.0))
    # Prominent counterweight bolt & rim notch so rotation reads crisply at a glance!
    add_box(bm_fly, (fx_c - 0.032, fy_c + 0.185, fz_c), (0.024, 0.055, 0.055))
    add_bolt(bm_fly, (fx_c - 0.052, fy_c, fz_c), radius=0.024, height=0.022, rot_euler=(0.0, math.pi * 0.5, 0.0))
    bake_objs.append(create_mesh_obj("Shallow_PumpFlywheel", bm_fly, mat_moving_iron, smooth=True))

    # ANIMATED PART 2: Shallow_SeparatorDrum (Pivot Blender (-0.55, -0.25, 1.48) -> Unity (+0.55, 1.48, +0.25))
    # Spins around Blender Y axis (= Unity Z axis)!
    bm_drum = bmesh.new()
    dx_c, dy_c, dz_c = -0.55, -0.25, 1.48
    drum_len = 1.04
    drum_r = 0.34
    # Central axle shaft through drum
    add_cyl(bm_drum, (dx_c, dy_c, dz_c), 0.042, 0.042, drum_len + 0.22, segs=16, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    # Inner perforated trommel cylinder shell (solid watertight core with bold external ribs)
    add_cyl(bm_drum, (dx_c, dy_c, dz_c), drum_r - 0.025, drum_r - 0.025, drum_len, segs=24, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    # 4 heavy circumferential structural tire rings
    for ry_off in (-0.48, -0.16, 0.16, 0.48):
        add_hollow_ring_y(bm_drum, (dx_c, dy_c + ry_off, dz_c), drum_r + 0.028, drum_r - 0.020, 0.065, segs=24)
    # 8 chunky longitudinal external tumbling/lifter ribs (makes spin unmistakably readable!)
    for k in range(8):
        ang = 2.0 * math.pi * k / 8.0
        ca, sa = math.cos(ang), math.sin(ang)
        rx = dx_c + (drum_r + 0.008) * ca
        rz = dz_c + (drum_r + 0.008) * sa
        add_box(bm_drum, (rx, dy_c, rz), (0.042, drum_len - 0.04, 0.036), rot_euler=(0.0, -ang, 0.0))
    # Front spoked discharge spider ring
    for k in range(4):
        ang = math.radians(k * 90.0)
        add_box(bm_drum, (dx_c, dy_c - 0.49, dz_c), (drum_r * 1.9, 0.026, 0.038), rot_euler=(0.0, ang, 0.0))
    # Rear external V-belt driven pulley flange
    add_cyl(bm_drum, (dx_c, dy_c + 0.56, dz_c), 0.20, 0.20, 0.055, segs=20, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    bake_objs.append(create_mesh_obj("Shallow_SeparatorDrum", bm_drum, mat_moving_steel, smooth=True))

    # =========================================================================
    # 4. Front-Left 3D Filter Terminal Pedestal, ScreenQuad, Power Switch & Beacon
    #    Pedestal: Unity (-0.62, 0.95, +0.88) -> Blender (+0.62, -0.88, 0.95)
    #    Screen  : Unity (-0.62, 1.14, +1.11) -> Blender (+0.62, -1.11, 1.14), 0.96 x 0.76
    #    PowerSw : Unity (-1.24, 1.10, +0.88) -> Blender (+1.24, -0.88, 1.10)
    #    Status  : Unity (-1.24, 1.36, +0.88) -> Blender (+1.24, -0.88, 1.36)
    # =========================================================================
    bm_con_dark = bmesh.new()
    bm_con_hull = bmesh.new()
    bm_con_steel = bmesh.new()
    bm_con_haz = bmesh.new()

    cx, cy = 0.62, -0.88
    # Main pedestal base cabinet (Z: 0.28 .. 1.62, X: +0.06 .. +1.18, Y: -1.10 .. -0.66)
    add_box(bm_con_dark, (cx, cy, 0.94), (1.12, 0.44, 1.32))
    # Marine-teal side fairing plates & rear access door
    add_box(bm_con_hull, (cx - 0.568, cy, 0.92), (0.024, 0.36, 1.12))
    add_box(bm_con_hull, (cx, cy + 0.228, 0.92), (0.98, 0.024, 1.12))
    # Rear louvered cooling grille on back of pedestal
    for lv in range(6):
        add_box(bm_con_dark, (cx, cy + 0.244, 0.56 + lv * 0.095), (0.64, 0.016, 0.036))

    # Screen bezel frame strictly around Shallow_ScreenQuad (0.96m W x 0.76m H at Y = -1.11, Z = 1.14)
    # Backing face sits at Y = -1.100 so screen quad at Y = -1.110 is 10mm proud (zero Z-fighting!)
    sw, sh = 0.96, 0.76
    sz_c = 1.14
    bt = 0.044
    add_box(bm_con_steel, (cx, -1.112, sz_c + sh * 0.5 + bt * 0.5), (sw + bt * 2, 0.040, bt))
    add_box(bm_con_steel, (cx, -1.112, sz_c - sh * 0.5 - bt * 0.5), (sw + bt * 2, 0.040, bt))
    add_box(bm_con_steel, (cx - sw * 0.5 - bt * 0.5, -1.112, sz_c), (bt, 0.040, sh))
    add_box(bm_con_steel, (cx + sw * 0.5 + bt * 0.5, -1.112, sz_c), (bt, 0.040, sh))
    for bx in (cx - 0.50, cx + 0.50):
        for bz in (sz_c - 0.40, sz_c + 0.40):
            add_bolt(bm_con_steel, (bx, -1.135, bz), radius=0.011, height=0.010, rot_euler=(math.pi * 0.5, 0.0, 0.0))

    # Sloped marine weather-hood sun-visor above screen (clears screen completely!)
    add_box(bm_con_hull, (cx, -1.04, 1.62), (1.16, 0.52, 0.07))
    add_box(bm_con_haz, (cx, -1.29, 1.61), (1.14, 0.032, 0.056))
    # Lower front shelf & marine grab bar below screen (Z = 0.62)
    add_box(bm_con_steel, (cx, -1.15, 0.64), (1.06, 0.12, 0.045))
    add_pipe_segment(bm_con_steel, (cx - 0.44, -1.24, 0.64), (cx + 0.44, -1.24, 0.64), 0.016, segs=10)
    add_pipe_segment(bm_con_steel, (cx - 0.44, -1.15, 0.64), (cx - 0.44, -1.24, 0.64), 0.016, segs=10)
    add_pipe_segment(bm_con_steel, (cx + 0.44, -1.15, 0.64), (cx + 0.44, -1.24, 0.64), 0.016, segs=10)

    # Left-side Power Switch Box at Blender (+1.24, -0.88, 1.10) -> Unity (-1.24, 1.10, +0.88)
    ps_x, ps_y, ps_z = 1.24, -0.88, 1.10
    add_box(bm_con_dark, (ps_x, ps_y, ps_z), (0.18, 0.24, 0.34))
    add_box(bm_con_haz, (ps_x, ps_y, ps_z + 0.165), (0.19, 0.25, 0.032))
    add_box(bm_con_haz, (ps_x, ps_y, ps_z - 0.165), (0.19, 0.25, 0.032))
    # Armored conduit from power switch box down to deck
    add_pipe_polyline(bm_con_steel, [
        (ps_x, ps_y, ps_z - 0.17),
        (ps_x, ps_y, 0.28),
    ], radius=0.026, segs=10)

    # Caged Warning Beacon Housing atop Switch Box (base at Z = 1.27, lens centered at Z = 1.36)
    bc_z = 1.27
    add_cyl(bm_con_steel, (ps_x, ps_y, bc_z + 0.016), 0.072, 0.066, 0.032, segs=20)
    add_hollow_ring_z(bm_con_steel, (ps_x, ps_y, bc_z + 0.078), 0.066, 0.058, 0.010, segs=20)
    add_hollow_ring_z(bm_con_steel, (ps_x, ps_y, bc_z + 0.140), 0.058, 0.050, 0.010, segs=20)
    for k in range(4):
        ang = math.radians(k * 90.0)
        add_cyl(bm_con_steel, (ps_x + 0.060 * math.cos(ang), ps_y + 0.060 * math.sin(ang), bc_z + 0.092),
                0.006, 0.006, 0.135, segs=8)

    bake_objs.append(create_mesh_obj("Shallow_ConsoleBody", bm_con_dark, mat_dark, smooth=False, bevel_width=0.006))
    bake_objs.append(create_mesh_obj("Shallow_ConsoleHull", bm_con_hull, mat_hull, smooth=False, bevel_width=0.005))
    bake_objs.append(create_mesh_obj("Shallow_ConsoleSteel", bm_con_steel, mat_steel, smooth=False))
    bake_objs.append(create_mesh_obj("Shallow_ConsoleHazard", bm_con_haz, mat_hazard, smooth=False, bevel_width=0.003))

    # Heavy Knife Breaker Switch on front of Power Switch Box (facing -Y Blender = +Z Unity)
    bake_objs.extend(append_common_part(
        "switch_knife_breaker.blend",
        "Shallow_PowerBreaker",
        location=(ps_x, ps_y - 0.12, ps_z),
        rotation_euler=(0.0, 0.0, 0.0),
        scale=(1.15, 1.15, 1.15),
        material_remap=part_mat_remap,
        fallback_mat=mat_iron,
    ))

    # DYNAMIC PART: Exact Flat Vertical Screen Quad (Shallow_ScreenQuad, UNBAKED!)
    create_uv_screen_quad(
        "Shallow_ScreenQuad", 0.96, 0.76,
        Matrix.Translation((0.62, -1.110, 1.14)),
        mat_screen, dynamic_objs,
    )

    # DYNAMIC PART: Glowing Status Beacon Dome (Shallow_StatusLed, UNBAKED!)
    bm_led = bmesh.new()
    add_cyl(bm_led, (ps_x, ps_y, 1.355), 0.048, 0.044, 0.092, segs=18)
    bmesh.ops.create_uvsphere(bm_led, u_segments=16, v_segments=10, radius=0.044,
                              matrix=Matrix.Translation((ps_x, ps_y, 1.400)))
    dynamic_objs.append(create_mesh_obj("Shallow_StatusLed", bm_led, mat_led, smooth=True))

    # =========================================================================
    # 5. Rear-Right Power Terminal Block
    #    Unity (+0.95..+1.13, 0.30, -1.25) -> Blender (-0.95..-1.13, +1.25, 0.30)
    #    Note: rotated 180 deg around Z swaps local +/-X, so swap red/blue poles to match GetPowerTerminalPositions!
    # =========================================================================
    tb_remap = dict(part_mat_remap)
    tb_remap["Mat_RedTerminal"] = mat_term_blue
    tb_remap["Mat_BlueTerminal"] = mat_term_red
    tb_baked, tb_dyn = append_common_part(
        "terminal_power_block.blend",
        "Shallow_PowerTerminal",
        location=(-1.04, 1.19, 0.27),
        rotation_euler=(0.0, 0.0, math.pi),
        scale=(0.64, 0.85, 0.85),
        material_remap=tb_remap,
        fallback_mat=mat_iron,
        unbaked_mat_names={"Mat_RedTerminal", "Mat_BlueTerminal"},
    )
    bake_objs.extend(tb_baked)
    dynamic_objs.extend(tb_dyn)

    # =========================================================================
    # 6. Rear-Left Elevated Sonar Mast & Rotating Twin-Bar Sonar Array
    #    Pivot: Unity (-0.62, 1.72, -0.58) -> Blender (+0.62, +0.58, 1.72)
    # =========================================================================
    sx_m, sy_m, sz_p = 0.62, 0.58, 1.72
    bm_mast = bmesh.new()
    # Heavy bolted deck flange & tubular main column (Z: 0.28 .. 1.66)
    add_cyl(bm_mast, (sx_m, sy_m, 0.31), 0.20, 0.18, 0.06, segs=20)
    add_cyl(bm_mast, (sx_m, sy_m, 0.97), 0.075, 0.062, 1.38, segs=18)
    # 3 diagonal tripod stabilizer struts anchoring mast to deck
    for k in range(3):
        ang = math.radians(30.0 + k * 120.0)
        p_bot = (sx_m + 0.32 * math.cos(ang), sy_m + 0.32 * math.sin(ang), 0.28)
        p_top = (sx_m + 0.07 * math.cos(ang), sy_m + 0.07 * math.sin(ang), 0.96)
        add_pipe_segment(bm_mast, p_bot, p_top, 0.022, segs=10)
        add_box(bm_mast, (p_bot[0], p_bot[1], 0.30), (0.09, 0.09, 0.04))
    # Mid-mast waterproof sonar amplifier box
    add_box(bm_mast, (sx_m, sy_m - 0.11, 1.16), (0.24, 0.14, 0.28))
    # Top stationary bearing collar right under pivot (Z: 1.64 .. 1.72)
    add_cyl(bm_mast, (sx_m, sy_m, 1.68), 0.105, 0.095, 0.08, segs=20)
    bake_objs.append(create_mesh_obj("Shallow_SonarMast", bm_mast, mat_iron, smooth=True))

    # ANIMATED PART 3: Shallow_SonarHead (Pivot Blender (+0.62, +0.58, 1.72) -> Unity (-0.62, 1.72, -0.58))
    bm_sonar = bmesh.new()
    # Rotating turret gearbox pedestal (Z: 1.72 .. 2.02)
    add_cyl(bm_sonar, (sx_m, sy_m, 1.84), 0.088, 0.082, 0.24, segs=20)
    add_box(bm_sonar, (sx_m, sy_m, 1.98), (0.24, 0.18, 0.14))
    # Wide twin-bar marine sonar array (0.86m span along X)
    add_box(bm_sonar, (sx_m, sy_m - 0.04, 2.12), (0.86, 0.09, 0.11))
    add_box(bm_sonar, (sx_m, sy_m + 0.07, 2.09), (0.64, 0.07, 0.08))
    # Twin side acoustic transducer pods & tip caps
    for sgn in (-1.0, 1.0):
        add_cyl(bm_sonar, (sx_m + sgn * 0.43, sy_m - 0.04, 2.12), 0.056, 0.044, 0.08, segs=14,
                rot_euler=(0.0, math.pi * 0.5, 0.0))
        add_box(bm_sonar, (sx_m + sgn * 0.24, sy_m - 0.095, 2.12), (0.14, 0.03, 0.06))
    # Top brass beacon mast spire on sonar head
    add_cyl(bm_sonar, (sx_m, sy_m, 2.22), 0.022, 0.012, 0.14, segs=12)
    bake_objs.append(create_mesh_obj("Shallow_SonarHead", bm_sonar, mat_moving_hazard, smooth=False, bevel_width=0.004))

    # =========================================================================
    # 7. Rear-Left Articulated Underwater Suction Dredge Boom & Rotary Impeller
    #    HarvestBoomPivot     : Unity (-0.62, 1.05, -1.05) -> Blender (+0.62, +1.05, 1.05)
    #    SuctionImpellerPivot : Unity (-0.62, -0.55, -2.00) -> Blender (+0.62, +2.00, -0.55)
    # =========================================================================
    bx_p, by_p, bz_p = 0.62, 1.05, 1.05

    # Stationary heavy deck-mounted twin-cheek boom trunnion gantry (Z: 0.28 .. 1.16)
    bm_trun = bmesh.new()
    add_box(bm_trun, (bx_p, by_p, 0.32), (0.58, 0.48, 0.08))
    for sgn in (-1.0, 1.0):
        add_box(bm_trun, (bx_p + sgn * 0.22, by_p, 0.72), (0.085, 0.30, 0.80))
        # Diagonal forward brace strut
        add_pipe_segment(bm_trun, (bx_p + sgn * 0.22, by_p - 0.42, 0.30),
                         (bx_p + sgn * 0.22, by_p - 0.04, 0.98), 0.034, segs=10)
    # Heavy transverse pivot axle pin
    add_cyl(bm_trun, (bx_p, by_p, bz_p), 0.056, 0.056, 0.58, segs=18, rot_euler=(0.0, math.pi * 0.5, 0.0))
    # Rear hydraulic luffing cylinder base anchor
    add_cyl(bm_trun, (bx_p, by_p - 0.30, 0.62), 0.055, 0.055, 0.42, segs=14, rot_euler=(math.radians(-32.0), 0.0, 0.0))
    bake_objs.append(create_mesh_obj("Shallow_BoomTrunnion", bm_trun, mat_iron, smooth=False, bevel_width=0.005))

    # ANIMATED PART 4: Shallow_BoomArm (Gooseneck truss + ribbed suction hose + vertical intake bell)
    # Pivot at (+0.62, +1.05, 1.05); extends cleanly over stern (+Y) down to bell at (+0.62, +2.00, -0.55)
    bm_boom = bmesh.new()
    p_piv = Vector((bx_p, by_p, bz_p))
    p_knuckle = Vector((bx_p, by_p + 0.62, bz_p + 0.34))   # rises over stern edge cleanly!
    p_mid = Vector((bx_p, by_p + 0.95, bz_p - 0.55))
    p_bell_top = Vector((bx_p, 2.00, -0.22))
    p_bell_mouth = Vector((bx_p, 2.00, -0.55))

    # Twin forged side yoke cheeks around pivot
    for sgn in (-1.0, 1.0):
        add_box(bm_boom, (bx_p + sgn * 0.145, by_p + 0.10, bz_p + 0.04), (0.045, 0.34, 0.18),
                rot_euler=(math.radians(24.0), 0.0, 0.0))
        # Upper structural boom truss rails
        add_pipe_segment(bm_boom, (bx_p + sgn * 0.13, by_p, bz_p + 0.04),
                         (bx_p + sgn * 0.12, p_knuckle.y, p_knuckle.z + 0.08), 0.028, segs=10)
        add_pipe_segment(bm_boom, (bx_p + sgn * 0.12, p_knuckle.y, p_knuckle.z + 0.08),
                         (bx_p + sgn * 0.11, p_bell_top.y, p_bell_top.z + 0.05), 0.026, segs=10)

    # Cross-ties along boom truss
    for t in (0.28, 0.56, 0.82):
        pt = p_knuckle.lerp(p_bell_top, t)
        add_box(bm_boom, (bx_p, pt.y, pt.z + 0.06), (0.26, 0.05, 0.04))

    # Heavy central ribbed flexible suction dredge hose running inside truss down to bell
    hose_pts = [
        (bx_p, by_p, bz_p),
        (bx_p, by_p + 0.58, bz_p + 0.24),
        (bx_p, by_p + 0.88, bz_p - 0.45),
        (bx_p, 2.00, -0.24),
    ]
    add_pipe_polyline(bm_boom, hose_pts, radius=0.092, segs=16)
    # Molded rubber reinforcement hose ribs along the descending hose
    for i in range(len(hose_pts) - 1):
        a_v, b_v = Vector(hose_pts[i]), Vector(hose_pts[i + 1])
        dv = b_v - a_v
        q = Vector((0, 0, 1)).rotation_difference(dv.normalized())
        steps = 6 if i == 1 else 4
        for s in range(1, steps):
            c_v = a_v.lerp(b_v, s / float(steps))
            mat_r = Matrix.Translation(c_v) @ q.to_matrix().to_4x4()
            bmesh.ops.create_cone(bm_boom, cap_ends=True, cap_tris=False, segments=16,
                                  radius1=0.112, radius2=0.112, depth=0.032, matrix=mat_r)

    # Flared Heavy Hooded Underwater Suction Bell centered vertically at (+0.62, +2.00, -0.22 .. -0.56)
    add_cyl(bm_boom, (bx_p, 2.00, -0.28), 0.22, 0.13, 0.18, segs=22)
    add_hollow_ring_z(bm_boom, (bx_p, 2.00, -0.46), 0.27, 0.21, 0.20, segs=24)
    # Protective bottom stone-guard bumper ring + 4 intake bumper ribs
    add_hollow_ring_z(bm_boom, (bx_p, 2.00, -0.58), 0.295, 0.23, 0.045, segs=24)
    for k in range(4):
        ang = math.radians(45.0 + k * 90.0)
        add_box(bm_boom, (bx_p + 0.25 * math.cos(ang), 2.00 + 0.25 * math.sin(ang), -0.46),
                (0.032, 0.032, 0.22), rot_euler=(0.0, 0.0, ang))

    bake_objs.append(create_mesh_obj("Shallow_BoomArm", bm_boom, mat_moving_iron, smooth=True))

    # ANIMATED PART 5: Shallow_SuctionImpeller (child of HarvestBoomPivot at bell mouth (+0.62, +2.00, -0.55))
    # Spins rapidly around vertical Z axis (Unity Y axis)!
    bm_imp = bmesh.new()
    ix, iy, iz = bx_p, 2.00, -0.55
    add_cyl(bm_imp, (ix, iy, iz + 0.05), 0.065, 0.052, 0.20, segs=16)
    add_cyl(bm_imp, (ix, iy, iz - 0.06), 0.042, 0.014, 0.08, segs=12)
    # 6 pitched heavy-duty cutter impeller vanes sweeping inside the suction bell mouth
    for k in range(6):
        ang = 2.0 * math.pi * k / 6.0
        ca, sa = math.cos(ang), math.sin(ang)
        m = (
            Matrix.Translation((ix + 0.135 * ca, iy + 0.135 * sa, iz + 0.01))
            @ Matrix.Rotation(ang, 4, 'Z')
            @ Matrix.Rotation(math.radians(28.0), 4, 'X')
            @ Matrix.Diagonal((0.16, 0.055, 0.018, 1.0))
        )
        bmesh.ops.create_cube(bm_imp, size=1.0, matrix=m)
    bake_objs.append(create_mesh_obj("Shallow_SuctionImpeller", bm_imp, mat_moving_hazard, smooth=False, bevel_width=0.002))

    # =========================================================================
    # Bake Cycles Contact AO Atlas & Export .blend + .obj
    # =========================================================================
    bake_ao_atlas(bake_objs, source_bake_mats)

    blend_path = os.path.join(OUT_DIR, "shallow_mining_platform.blend")
    obj_path = os.path.join(OUT_DIR, "shallow_mining_platform.obj")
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
    print(f"[ShallowMining] Exported {obj_path} (parts={len(mesh_objs)}, total_tris={total_tris})")
    print(f"[ShallowMining] Blender BBox: min=({min_co.x:.3f}, {min_co.y:.3f}, {min_co.z:.3f}), max=({max_co.x:.3f}, {max_co.y:.3f}, {max_co.z:.3f})")

    # Three-point studio lighting for EEVEE previews
    for lname, lloc, lrot, energy, lcol in [
        ("KeySun", (4.5, -5.5, 6.0), (math.radians(46), 0.0, math.radians(34)), 3.2, (1.0, 0.96, 0.90)),
        ("FillSun", (-5.0, -3.5, 4.0), (math.radians(52), 0.0, math.radians(-54)), 1.5, (0.76, 0.88, 1.0)),
        ("RimSun", (0.0, 6.0, 4.5), (math.radians(130), 0.0, 0.0), 1.4, (0.95, 0.90, 0.85)),
    ]:
        ldata = bpy.data.lights.new(lname, type='SUN')
        ldata.energy = energy
        ldata.color = lcol
        lobj = bpy.data.objects.new(lname, ldata)
        bpy.context.collection.objects.link(lobj)
        lobj.location = Vector(lloc)
        lobj.rotation_euler = Euler(lrot, 'XYZ')

    render_preview((3.6, -4.4, 2.65), (0.0, 0.05, 0.95), os.path.join(OUT_DIR, "preview_hero.png"))
    render_preview((-3.8, 4.6, 2.55), (0.05, 0.25, 0.85), os.path.join(OUT_DIR, "preview_rear.png"))
    print("[ShallowMining] Rendered preview_hero.png & preview_rear.png")


if __name__ == "__main__":
    build_shallow_mining_platform()
