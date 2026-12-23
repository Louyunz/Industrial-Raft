import bpy
import bmesh
import math
import os
import sys
import time
from mathutils import Vector, Matrix, Euler

OUT_DIR = r"C:\Users\77578\.gemini\antigravity\scratch\Industrial Raft\assets\models\industrial_desalinator"
COMMON_PARTS_DIR = r"C:\Users\77578\.gemini\antigravity\scratch\Industrial Raft\assets\models\common_parts"
os.makedirs(OUT_DIR, exist_ok=True)
if COMMON_PARTS_DIR not in sys.path:
    sys.path.insert(0, COMMON_PARTS_DIR)
from parts_lib import append_common_part

# =============================================================================
# Industrial Raft — Industrial RO Desalinator (IR_Placeable_IndustrialDesalinator)
#   Footprint       : 1.12m (W) x 1.12m (D) (1x1 1.5m foundation)
#   Total Height    : 1.44m (Z in [0.00, 1.44])
#   Coordinate System (VisualRoot = Identity in Unity):
#     Blender (bx, by, bz) -> Unity (-bx, bz, -by)
#     Front = -Y (Blender) -> +Z (Unity)
#     Rear  = +Y (Blender) -> -Z (Unity)
#   Rear Freshwater Outlet Flange (-Z Unity = +Y Blender):
#     Unity (0.00, 0.14, -0.75) -> Blender (0.00, +0.75, 0.14)
#   Front Power Terminal Block (+Z Unity = -Y Blender):
#     terminal_power_block.blend at loc=(0.0, -0.46, 0.16), scale=(0.50, 0.56, 0.56)
#     Unity Red = (-0.075, 0.182, +0.502), Blue = (+0.075, 0.182, +0.502)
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


def make_simple_mat(name, color, metallic=0.15, roughness=0.35, emission=None, emission_strength=0.0):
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


def make_stylized_bake_mat(name, color, metallic=0.35, roughness=0.55, ao_only_local=False):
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
    noise = nt.nodes.new("ShaderNodeTexNoise")
    noise.inputs["Scale"].default_value = 4.5
    noise.inputs["Detail"].default_value = 6.0
    noise.inputs["Roughness"].default_value = 0.60
    nt.links.new(geom.outputs["Position"], noise.inputs["Vector"])

    col_lin = (_s2l(color[0]), _s2l(color[1]), _s2l(color[2]))
    mix_col = nt.nodes.new("ShaderNodeMix")
    mix_col.data_type = 'RGBA'
    mix_col.inputs["A"].default_value = (col_lin[0] * 0.82, col_lin[1] * 0.84, col_lin[2] * 0.86, 1.0)
    mix_col.inputs["B"].default_value = (min(1.0, col_lin[0] * 1.15), min(1.0, col_lin[1] * 1.13), min(1.0, col_lin[2] * 1.11), 1.0)
    nt.links.new(noise.outputs["Fac"], mix_col.inputs["Factor"])

    ao = nt.nodes.new("ShaderNodeAmbientOcclusion")
    ao.samples = 16
    ao.only_local = ao_only_local
    ao.inputs["Distance"].default_value = 0.30

    ao_pow = nt.nodes.new("ShaderNodeMath")
    ao_pow.operation = 'POWER'
    ao_pow.inputs[1].default_value = 1.35
    nt.links.new(ao.outputs["AO"], ao_pow.inputs[0])

    ao_clamp = nt.nodes.new("ShaderNodeMapRange")
    ao_clamp.name = "OUT_AO"
    ao_clamp.inputs["From Min"].default_value = 0.0
    ao_clamp.inputs["From Max"].default_value = 1.0
    ao_clamp.inputs["To Min"].default_value = 0.24
    ao_clamp.inputs["To Max"].default_value = 1.0
    ao_clamp.clamp = True
    nt.links.new(ao_pow.outputs["Value"], ao_clamp.inputs["Value"])

    mix_ao = nt.nodes.new("ShaderNodeMix")
    mix_ao.data_type = 'RGBA'
    mix_ao.blend_type = 'MULTIPLY'
    mix_ao.inputs["Factor"].default_value = 0.85
    nt.links.new(mix_col.outputs["Result"], mix_ao.inputs["A"])
    nt.links.new(ao_clamp.outputs["Result"], mix_ao.inputs["B"])
    nt.links.new(mix_ao.outputs["Result"], bsdf.inputs["Base Color"])

    bsdf.inputs["Metallic"].default_value = metallic
    bsdf.inputs["Roughness"].default_value = roughness
    return mat


def apply_box_uvs(mesh, scale=1.0):
    uv_layer = mesh.uv_layers.active or mesh.uv_layers.new(name="UVMap")
    for poly in mesh.polygons:
        n = poly.normal
        ax, ay, az = abs(n.x), abs(n.y), abs(n.z)
        for li in poly.loop_indices:
            co = mesh.vertices[mesh.loops[li].vertex_index].co
            if az >= ax and az >= ay:
                uv_layer.data[li].uv = (co.x * scale, co.y * scale)
            elif ax >= ay:
                uv_layer.data[li].uv = (co.y * scale, co.z * scale)
            else:
                uv_layer.data[li].uv = (co.x * scale, co.z * scale)


def apply_unit_uvs(mesh):
    uv_layer = mesh.uv_layers.active or mesh.uv_layers.new(name="UVMap")
    for poly in mesh.polygons:
        for li in poly.loop_indices:
            uv_layer.data[li].uv = (0.5, 0.5)


def create_mesh_obj(name, bm, mat, smooth=False, unit_uv=False):
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.normal_update()
    mesh = bpy.data.meshes.new(name + "_Mesh")
    bm.to_mesh(mesh)
    bm.free()

    if unit_uv:
        apply_unit_uvs(mesh)
    else:
        apply_box_uvs(mesh, scale=1.0)

    if smooth:
        for p in mesh.polygons:
            p.use_smooth = True

    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.data.materials.append(mat)
    return obj


def add_box(bm, center, size, rot_euler=None):
    mat = Matrix.Translation(Vector(center))
    if rot_euler is not None:
        mat = mat @ Euler(rot_euler, 'XYZ').to_matrix().to_4x4()
    mat = mat @ Matrix.Diagonal((size[0], size[1], size[2], 1.0))
    bmesh.ops.create_cube(bm, size=1.0, matrix=mat)


def add_cyl(bm, center, r1, r2, depth, segs=24, rot_euler=None):
    mat = Matrix.Translation(Vector(center))
    if rot_euler is not None:
        mat = mat @ Euler(rot_euler, 'XYZ').to_matrix().to_4x4()
    bmesh.ops.create_cone(
        bm,
        cap_ends=True,
        cap_tris=False,
        segments=segs,
        radius1=r1,
        radius2=r2,
        depth=depth,
        matrix=mat,
    )


def add_uv_sphere(bm, center, radius, u_segs=18, v_segs=10, scale=(1.0, 1.0, 1.0)):
    mat = Matrix.Translation(Vector(center)) @ Matrix.Diagonal((scale[0], scale[1], scale[2], 1.0))
    bmesh.ops.create_uvsphere(bm, u_segments=u_segs, v_segments=v_segs, radius=radius, matrix=mat)


def add_pipe_segment(bm, p0, p1, radius, segs=16):
    v0, v1 = Vector(p0), Vector(p1)
    diff = v1 - v0
    length = diff.length
    if length < 1e-5:
        return
    mid = (v0 + v1) * 0.5
    quat = Vector((0.0, 0.0, 1.0)).rotation_difference(diff.normalized())
    mat = Matrix.Translation(mid) @ quat.to_matrix().to_4x4()
    bmesh.ops.create_cone(
        bm,
        cap_ends=True,
        cap_tris=False,
        segments=segs,
        radius1=radius,
        radius2=radius,
        depth=length,
        matrix=mat,
    )


def bake_ao_map(bake_objs, source_mats):
    t0 = time.time()
    bpy.ops.object.select_all(action='DESELECT')
    for obj in bake_objs:
        obj.select_set(True)
    bpy.context.view_layer.objects.active = bake_objs[0]

    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(
        angle_limit=math.radians(66.0),
        island_margin=0.012,
        area_weight=0.0,
        correct_aspect=True,
        scale_to_bounds=True,
    )
    bpy.ops.object.mode_set(mode='OBJECT')

    scene = bpy.context.scene
    scene.render.engine = 'CYCLES'
    scene.cycles.device = 'CPU'
    scene.cycles.samples = 14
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
            nt.links.new(src.outputs[0], emit.inputs["Color"])
            nt.links.new(emit.outputs["Emission"], out.inputs["Surface"])

    print("[IndustrialDesalinator] Baking Cycles Contact AO Atlas (1024x1024)...")
    bpy.ops.object.bake(type='EMIT')

    ao_path = os.path.join(OUT_DIR, "industrial_desalinator_ao.png")
    img_ao.filepath_raw = ao_path
    img_ao.file_format = 'PNG'
    img_ao.save()

    for mat in source_mats:
        nt = mat.node_tree
        out = nt.nodes.get("MatOutput")
        bsdf = nt.nodes.get("MainBSDF")
        if out is not None and bsdf is not None:
            nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])

    print(f"[IndustrialDesalinator] Baked {ao_path} in {time.time() - t0:.1f}s")


def build_industrial_desalinator():
    clear_scene()

    mat_iron = make_stylized_bake_mat("Mat_CastIron", (0.20, 0.22, 0.25), metallic=0.68, roughness=0.55)
    mat_vessel = make_stylized_bake_mat("Mat_MembraneVessel", (0.76, 0.80, 0.84), metallic=0.54, roughness=0.38)
    mat_hull = make_stylized_bake_mat("Mat_Hull", (0.15, 0.42, 0.50), metallic=0.28, roughness=0.46)
    mat_dark = make_stylized_bake_mat("Mat_DarkHardware", (0.13, 0.15, 0.18), metallic=0.58, roughness=0.50)
    mat_pipe_blue = make_stylized_bake_mat("Mat_WaterInletBlue", (0.16, 0.46, 0.72), metallic=0.34, roughness=0.42)
    mat_intake = make_stylized_bake_mat("Mat_IntakeSteel", (0.46, 0.50, 0.54), metallic=0.76, roughness=0.44)
    mat_brass = make_stylized_bake_mat("Mat_Brass", (0.80, 0.62, 0.24), metallic=0.84, roughness=0.32)
    mat_rotor = make_stylized_bake_mat("Mat_DarkHardware", (0.18, 0.20, 0.24), metallic=0.72, roughness=0.40, ao_only_local=True)

    source_bake_mats = [mat_iron, mat_vessel, mat_hull, mat_dark, mat_pipe_blue, mat_intake, mat_brass, mat_rotor]

    mat_water = make_simple_mat("Mat_WaterFill", (0.16, 0.76, 0.96), metallic=0.05, roughness=0.14, emission=(0.10, 0.62, 0.90), emission_strength=0.6)
    mat_glass = make_simple_mat("Mat_SightGlass", (0.82, 0.94, 0.98), metallic=0.05, roughness=0.10)
    mat_led = make_simple_mat("Mat_StatusLed", (0.20, 0.92, 0.42), metallic=0.05, roughness=0.18, emission=(0.16, 0.88, 0.42), emission_strength=1.5)
    mat_red_term = make_simple_mat("Mat_RedTerminal", (0.86, 0.16, 0.12), metallic=0.18, roughness=0.32)
    mat_blue_term = make_simple_mat("Mat_BlueTerminal", (0.14, 0.42, 0.88), metallic=0.18, roughness=0.32)

    bake_objs = []

    # 1. Heavy Cast-Iron Skid Base & Vertical Frame Posts
    bm_iron = bmesh.new()
    add_box(bm_iron, (0.0, 0.0, 0.05), (1.06, 1.06, 0.10))
    for sx in (-0.48, 0.48):
        for sy in (-0.48, 0.48):
            add_box(bm_iron, (sx, sy, 0.025), (0.16, 0.16, 0.05))
            add_cyl(bm_iron, (sx, sy, 0.065), 0.018, 0.018, 0.03, segs=8)
    # 4 structural gantry uprights & upper crossbars for twin RO membrane vessels
    for sx in (-0.44, 0.44):
        for sy in (-0.36, 0.36):
            add_box(bm_iron, (sx, sy, 0.72), (0.075, 0.075, 1.24))
    for sy in (-0.36, 0.36):
        add_box(bm_iron, (0.0, sy, 0.64), (0.94, 0.07, 0.065))
        add_box(bm_iron, (0.0, sy, 1.32), (0.94, 0.07, 0.065))
    for sx in (-0.44, 0.44):
        add_box(bm_iron, (sx, 0.0, 0.64), (0.07, 0.78, 0.065))
        add_box(bm_iron, (sx, 0.0, 1.32), (0.07, 0.78, 0.065))
    # Membrane cradle saddles
    for bz in (0.76, 1.12):
        for sx in (-0.30, 0.30):
            add_box(bm_iron, (sx, 0.06, bz - 0.13), (0.06, 0.34, 0.06))
    bake_objs.append(create_mesh_obj("Desal_FrameSkid", bm_iron, mat_iron, smooth=False))

    # 2. Twin Horizontal RO Pressure Membrane Vessels (FRP/Stainless Cylinders)
    bm_vessel = bmesh.new()
    for bz in (0.80, 1.14):
        add_cyl(bm_vessel, (0.0, 0.06, bz), 0.145, 0.145, 0.86, segs=28, rot_euler=(0.0, math.radians(90.0), 0.0))
        for sx in (-0.43, 0.43):
            add_uv_sphere(bm_vessel, (sx, 0.06, bz), 0.142, u_segs=20, v_segs=10, scale=(0.45, 1.0, 1.0))
    # Rear freshwater collector cylinder
    add_cyl(bm_vessel, (-0.18, 0.30, 0.34), 0.16, 0.16, 0.48, segs=24)
    bake_objs.append(create_mesh_obj("Desal_MembraneVessels", bm_vessel, mat_vessel, smooth=True))

    # 3. High-Pressure Booster Pump Motor & Control Box (Teal Industrial Hull)
    bm_hull = bmesh.new()
    add_cyl(bm_hull, (0.14, -0.06, 0.30), 0.15, 0.15, 0.44, segs=24, rot_euler=(0.0, math.radians(90.0), 0.0))
    for fx in (-0.14, -0.07, 0.0, 0.07, 0.14, 0.21, 0.28):
        add_cyl(bm_hull, (fx, -0.06, 0.30), 0.168, 0.168, 0.018, segs=24, rot_euler=(0.0, math.radians(90.0), 0.0))
    # Front-left control junction box (holds Status LED)
    add_box(bm_hull, (-0.30, -0.34, 0.96), (0.24, 0.14, 0.28))
    bake_objs.append(create_mesh_obj("Desal_PumpAndControl", bm_hull, mat_hull, smooth=True))

    # 4. Dark Hardware: Membrane Clamps, End-Cap Bands, Sight-Glass Guard
    bm_dark = bmesh.new()
    for bz in (0.80, 1.14):
        for sx in (-0.34, 0.0, 0.34):
            add_cyl(bm_dark, (sx, 0.06, bz), 0.154, 0.154, 0.045, segs=24, rot_euler=(0.0, math.radians(90.0), 0.0))
        for sx in (-0.46, 0.46):
            add_cyl(bm_dark, (sx, 0.06, bz), 0.055, 0.055, 0.04, segs=16, rot_euler=(0.0, math.radians(90.0), 0.0))
    # Sight glass frame posts at front-right (x=+0.30, y=-0.38)
    add_cyl(bm_dark, (0.30, -0.38, 0.27), 0.062, 0.062, 0.05, segs=18)
    add_cyl(bm_dark, (0.30, -0.38, 0.99), 0.062, 0.062, 0.05, segs=18)
    for ang_deg in (30, 150, 210, 330):
        a = math.radians(ang_deg)
        add_cyl(bm_dark, (0.30 + 0.056 * math.cos(a), -0.38 + 0.056 * math.sin(a), 0.63), 0.009, 0.009, 0.70, segs=8)
    bake_objs.append(create_mesh_obj("Desal_DarkHardware", bm_dark, mat_dark, smooth=True))

    # 5. Rear Freshwater Outlet Pipe & Standard Blue Flange at Blender (0.0, +0.75, 0.14) -> Unity (0.0, 0.14, -0.75)
    bm_blue = bmesh.new()
    add_pipe_segment(bm_blue, (-0.18, 0.30, 0.14), (0.0, 0.30, 0.14), 0.048, segs=18)
    add_pipe_segment(bm_blue, (0.0, 0.30, 0.14), (0.0, 0.74, 0.14), 0.048, segs=18)
    # Bolted standard flange collar at +Y=+0.735
    add_cyl(bm_blue, (0.0, 0.735, 0.14), 0.088, 0.088, 0.032, segs=22, rot_euler=(math.radians(90.0), 0.0, 0.0))
    # Vertical permeate return pipe from upper vessels to rear collector
    add_pipe_segment(bm_blue, (-0.48, 0.06, 1.14), (-0.48, 0.06, 0.80), 0.028, segs=14)
    add_pipe_segment(bm_blue, (-0.48, 0.06, 0.80), (-0.48, 0.30, 0.44), 0.028, segs=14)
    add_pipe_segment(bm_blue, (-0.48, 0.30, 0.44), (-0.18, 0.30, 0.44), 0.028, segs=14)
    # Sight glass feed pipes
    add_pipe_segment(bm_blue, (0.30, -0.38, 0.27), (0.30, 0.30, 0.27), 0.022, segs=12)
    add_pipe_segment(bm_blue, (0.30, 0.30, 0.27), (-0.18, 0.30, 0.27), 0.022, segs=12)
    bake_objs.append(create_mesh_obj("Desal_WaterOutletBlue", bm_blue, mat_pipe_blue, smooth=True))

    # 6. Seawater Intake Pipe & Brine Reject Manifold (Intake Steel)
    bm_intake = bmesh.new()
    add_pipe_segment(bm_intake, (0.48, 0.24, 0.05), (0.48, 0.24, 0.30), 0.042, segs=16)
    add_cyl(bm_intake, (0.48, 0.24, 0.06), 0.072, 0.072, 0.04, segs=18)
    add_pipe_segment(bm_intake, (0.48, 0.24, 0.30), (0.36, -0.06, 0.30), 0.036, segs=14)
    # High-pressure feed riser from booster pump to both RO vessels
    add_pipe_segment(bm_intake, (0.36, -0.06, 0.30), (0.48, 0.06, 0.80), 0.032, segs=14)
    add_pipe_segment(bm_intake, (0.48, 0.06, 0.80), (0.48, 0.06, 1.14), 0.032, segs=14)
    bake_objs.append(create_mesh_obj("Desal_SeawaterIntake", bm_intake, mat_intake, smooth=True))

    # 7. Brass Pressure Gauges, Valves & Fittings
    bm_brass = bmesh.new()
    for gx, gy, gz in [(-0.22, -0.42, 1.02), (0.12, -0.22, 0.48), (0.0, 0.56, 0.21)]:
        add_cyl(bm_brass, (gx, gy, gz), 0.044, 0.044, 0.032, segs=18, rot_euler=(math.radians(90.0), 0.0, 0.0))
    # Top pressure relief valve on upper vessel
    add_cyl(bm_brass, (0.0, 0.06, 1.32), 0.028, 0.028, 0.09, segs=14)
    add_cyl(bm_brass, (0.0, 0.06, 1.38), 0.062, 0.062, 0.022, segs=16)
    bake_objs.append(create_mesh_obj("Desal_BrassFittings", bm_brass, mat_brass, smooth=True))

    # 8. Rotating Booster Pump Shaft Coupling (ao_only_local=True)
    bm_rotor = bmesh.new()
    add_cyl(bm_rotor, (-0.12, -0.06, 0.30), 0.068, 0.068, 0.09, segs=16, rot_euler=(0.0, math.radians(90.0), 0.0))
    for i in range(6):
        a = i * math.pi / 3.0
        add_box(bm_rotor, (-0.12, -0.06 + 0.068 * math.cos(a), 0.30 + 0.068 * math.sin(a)), (0.075, 0.022, 0.022))
    bake_objs.append(create_mesh_obj("Desal_PumpRotor", bm_rotor, mat_rotor, smooth=True))

    # 9. Front Power Terminal Block (+Z Unity = -Y Blender)
    part_mat_remap = {
        "Mat_PartIron": mat_iron,
        "Mat_PartBrass": mat_brass,
        "Mat_RedTerminal": mat_red_term,
        "Mat_BlueTerminal": mat_blue_term,
    }
    term_objs = append_common_part(
        "terminal_power_block.blend",
        "Desal_PowerTerm",
        location=(0.0, -0.46, 0.16),
        rotation_euler=(0.0, 0.0, 0.0),
        scale=(0.50, 0.56, 0.56),
        material_remap=part_mat_remap,
    )
    for o in term_objs:
        mat_names = {m.name for m in o.data.materials if m}
        if not (mat_names & {"Mat_RedTerminal", "Mat_BlueTerminal"}):
            bake_objs.append(o)

    # 10. Dynamic Parts (OUTSIDE AO UV packing — clean unit UV0!)
    bm_water = bmesh.new()
    add_cyl(bm_water, (0.30, -0.38, 0.63), 0.038, 0.038, 0.66, segs=20)
    create_mesh_obj("Desal_WaterColumn", bm_water, mat_water, smooth=True, unit_uv=True)

    bm_glass = bmesh.new()
    add_cyl(bm_glass, (0.30, -0.38, 0.63), 0.048, 0.048, 0.68, segs=22)
    create_mesh_obj("Desal_SightGlassCover", bm_glass, mat_glass, smooth=True, unit_uv=True)

    bm_led = bmesh.new()
    add_uv_sphere(bm_led, (-0.36, -0.415, 1.03), 0.028, u_segs=16, v_segs=10)
    create_mesh_obj("Desal_StatusLed", bm_led, mat_led, smooth=True, unit_uv=True)

    # 11. Cycles Contact AO Bake -> Save .blend -> Export .obj
    bake_ao_map(bake_objs, source_bake_mats)

    blend_path = os.path.join(OUT_DIR, "industrial_desalinator.blend")
    obj_path = os.path.join(OUT_DIR, "industrial_desalinator.obj")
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
    print(f"[IndustrialDesalinator] Exported {obj_path} (parts={len(mesh_objs)}, total_tris={total_tris})")


if __name__ == "__main__":
    build_industrial_desalinator()
