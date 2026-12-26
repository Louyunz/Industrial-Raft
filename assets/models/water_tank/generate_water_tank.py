import bpy
import bmesh
import math
import os
import time
from mathutils import Vector, Matrix, Euler

OUT_DIR = r"C:\Users\77578\.gemini\antigravity\scratch\Industrial Raft\assets\models\water_tank"
os.makedirs(OUT_DIR, exist_ok=True)

# =============================================================================
# Industrial Raft — Industrial Water Tank (IR_Placeable_WaterTank)
#   Footprint       : 1.12m (W) x 1.12m (D) (1x1 1.5m foundation)
#   Total Height    : 2.12m (Z in [0.00, 2.12])
#   Coordinate System (VisualRoot = Identity in Unity):
#     Blender (bx, by, bz) -> Unity (-bx, bz, -by)
#     Front = -Y (Blender) -> +Z (Unity)
#     Rear  = +Y (Blender) -> -Z (Unity)
#   Dual Standard Blue Water Pipe Flanges:
#     Rear  -Z Unity (0.00, 0.14, -0.75) -> Blender (0.00, +0.75, 0.14)
#     Front +Z Unity (0.00, 0.14, +0.75) -> Blender (0.00, -0.75, 0.14)
#   Visual Sight-Glass Level Window (Front -Y):
#     WaterTank_WaterColumn Z in [0.42, 1.76] (1.34m tall, bottom-pivoted in Unity)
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


def make_stylized_bake_mat(name, color, metallic=0.35, roughness=0.55):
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
    noise.inputs["Scale"].default_value = 4.2
    noise.inputs["Detail"].default_value = 6.0
    noise.inputs["Roughness"].default_value = 0.60
    nt.links.new(geom.outputs["Position"], noise.inputs["Vector"])

    col_lin = (_s2l(color[0]), _s2l(color[1]), _s2l(color[2]))
    mix_col = nt.nodes.new("ShaderNodeMix")
    mix_col.data_type = 'RGBA'
    mix_col.inputs["A"].default_value = (col_lin[0] * 0.80, col_lin[1] * 0.82, col_lin[2] * 0.84, 1.0)
    mix_col.inputs["B"].default_value = (min(1.0, col_lin[0] * 1.15), min(1.0, col_lin[1] * 1.13), min(1.0, col_lin[2] * 1.11), 1.0)
    nt.links.new(noise.outputs["Fac"], mix_col.inputs["Factor"])

    ao = nt.nodes.new("ShaderNodeAmbientOcclusion")
    ao.samples = 16
    ao.only_local = False
    ao.inputs["Distance"].default_value = 0.34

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


def add_cyl(bm, center, r1, r2, depth, segs=28, rot_euler=None):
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


def add_uv_sphere(bm, center, radius, u_segs=24, v_segs=12, scale=(1.0, 1.0, 1.0)):
    mat = Matrix.Translation(Vector(center)) @ Matrix.Diagonal((scale[0], scale[1], scale[2], 1.0))
    bmesh.ops.create_uvsphere(bm, u_segments=u_segs, v_segments=v_segs, radius=radius, matrix=mat)


def add_pipe_segment(bm, p0, p1, radius, segs=18):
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

    print("[WaterTank] Baking Cycles Contact AO Atlas (1024x1024)...")
    bpy.ops.object.bake(type='EMIT')

    ao_path = os.path.join(OUT_DIR, "water_tank_ao.png")
    img_ao.filepath_raw = ao_path
    img_ao.file_format = 'PNG'
    img_ao.save()

    for mat in source_mats:
        nt = mat.node_tree
        out = nt.nodes.get("MatOutput")
        bsdf = nt.nodes.get("MainBSDF")
        if out is not None and bsdf is not None:
            nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])

    print(f"[WaterTank] Baked {ao_path} in {time.time() - t0:.1f}s")


def build_water_tank():
    clear_scene()

    mat_iron = make_stylized_bake_mat("Mat_CastIron", (0.20, 0.22, 0.25), metallic=0.68, roughness=0.55)
    mat_body = make_stylized_bake_mat("Mat_TankBody", (0.32, 0.46, 0.56), metallic=0.38, roughness=0.46)
    mat_trim = make_stylized_bake_mat("Mat_TrimSteel", (0.62, 0.66, 0.70), metallic=0.74, roughness=0.40)
    mat_dark = make_stylized_bake_mat("Mat_DarkHardware", (0.14, 0.16, 0.19), metallic=0.58, roughness=0.50)
    mat_pipe_blue = make_stylized_bake_mat("Mat_WaterInletBlue", (0.16, 0.46, 0.72), metallic=0.34, roughness=0.42)
    mat_brass = make_stylized_bake_mat("Mat_Brass", (0.80, 0.62, 0.24), metallic=0.84, roughness=0.32)
    mat_valve_red = make_stylized_bake_mat("Mat_ValveRed", (0.76, 0.16, 0.14), metallic=0.22, roughness=0.45)

    source_bake_mats = [mat_iron, mat_body, mat_trim, mat_dark, mat_pipe_blue, mat_brass, mat_valve_red]

    mat_water = make_simple_mat("Mat_WaterFill", (0.14, 0.74, 0.96), metallic=0.05, roughness=0.14, emission=(0.08, 0.60, 0.88), emission_strength=0.7)
    mat_glass = make_simple_mat("Mat_SightGlass", (0.84, 0.95, 0.99), metallic=0.05, roughness=0.08)

    bake_objs = []

    # 1. Heavy Cast-Iron Base Ring & 4 Support Legs
    bm_iron = bmesh.new()
    add_cyl(bm_iron, (0.0, 0.0, 0.04), 0.54, 0.56, 0.08, segs=24)
    for ang_deg in (45, 135, 225, 315):
        a = math.radians(ang_deg)
        lx, ly = 0.44 * math.cos(a), 0.44 * math.sin(a)
        add_box(bm_iron, (lx, ly, 0.26), (0.11, 0.11, 0.44), rot_euler=(0.0, 0.0, a))
        add_box(bm_iron, (lx * 1.12, ly * 1.12, 0.025), (0.16, 0.16, 0.05), rot_euler=(0.0, 0.0, a))
    # Horizontal cross-braces between legs
    add_box(bm_iron, (0.0, 0.0, 0.20), (0.76, 0.07, 0.06))
    bake_objs.append(create_mesh_obj("WaterTank_BaseSkid", bm_iron, mat_iron, smooth=False))

    # 2. Main Vertical Cylindrical Steel Tank Shell & Domed Heads
    bm_body = bmesh.new()
    add_cyl(bm_body, (0.0, 0.0, 1.09), 0.48, 0.48, 1.54, segs=36)
    add_uv_sphere(bm_body, (0.0, 0.0, 1.86), 0.48, u_segs=32, v_segs=14, scale=(1.0, 1.0, 0.34))
    add_uv_sphere(bm_body, (0.0, 0.0, 0.32), 0.48, u_segs=32, v_segs=14, scale=(1.0, 1.0, 0.28))
    bake_objs.append(create_mesh_obj("WaterTank_Shell", bm_body, mat_body, smooth=True))

    # 3. Circumferential Reinforcing Steel Bands, Top Hatch & Side Ladder Rails
    bm_trim = bmesh.new()
    for bz in (0.42, 0.88, 1.34, 1.78):
        add_cyl(bm_trim, (0.0, 0.0, bz), 0.498, 0.498, 0.045, segs=36)
    # Top inspection hatch neck & bolted cover
    add_cyl(bm_trim, (0.0, 0.0, 2.02), 0.18, 0.18, 0.10, segs=24)
    add_cyl(bm_trim, (0.0, 0.0, 2.08), 0.21, 0.21, 0.035, segs=24)
    # Side maintenance ladder on +X side
    for ly in (-0.12, 0.12):
        add_cyl(bm_trim, (0.525, ly, 1.12), 0.014, 0.014, 1.62, segs=10)
    for rz in (0.44, 0.70, 0.96, 1.22, 1.48, 1.74):
        add_pipe_segment(bm_trim, (0.525, -0.12, rz), (0.525, 0.12, rz), 0.011, segs=8)
    bake_objs.append(create_mesh_obj("WaterTank_TrimAndLadder", bm_trim, mat_trim, smooth=True))

    # 4. Large Front Vertical Sight-Glass Bezel & Graduation Scale Bars (-Y front face)
    bm_dark = bmesh.new()
    # Recessed dark backplate behind sight glass for crisp contrast
    add_box(bm_dark, (0.0, -0.495, 1.09), (0.16, 0.04, 1.40))
    # Left & right vertical bezel rails
    for sx in (-0.095, 0.095):
        add_box(bm_dark, (sx, -0.535, 1.09), (0.032, 0.085, 1.42))
    # Top & bottom end caps of sight glass housing
    add_box(bm_dark, (0.0, -0.535, 0.39), (0.22, 0.09, 0.05))
    add_box(bm_dark, (0.0, -0.535, 1.79), (0.22, 0.09, 0.05))
    # Horizontal graduation tick bars (25%, 50%, 75%)
    for tz in (0.755, 1.09, 1.425):
        add_box(bm_dark, (0.0, -0.578, tz), (0.19, 0.014, 0.016))
    bake_objs.append(create_mesh_obj("WaterTank_SightBezel", bm_dark, mat_dark, smooth=False))

    # 5. Dual Standard Blue Water Pipe Flanges (-Z and +Z in Unity = +Y and -Y in Blender)
    bm_blue = bmesh.new()
    # Continuous bottom manifold from +Y=+0.74 to -Y=-0.74 at Z=0.14
    add_pipe_segment(bm_blue, (0.0, -0.74, 0.14), (0.0, 0.74, 0.14), 0.052, segs=20)
    # Vertical sump riser connecting manifold to tank bottom
    add_pipe_segment(bm_blue, (0.0, 0.0, 0.14), (0.0, 0.0, 0.34), 0.068, segs=20)
    # Front (+Z Unity = -Y Blender) & Rear (-Z Unity = +Y Blender) bolted flange collars
    for fy in (-0.735, 0.735):
        add_cyl(bm_blue, (0.0, fy, 0.14), 0.092, 0.092, 0.034, segs=22, rot_euler=(math.radians(90.0), 0.0, 0.0))
    bake_objs.append(create_mesh_obj("WaterTank_PipeFlanges", bm_blue, mat_pipe_blue, smooth=True))

    # 6. Brass Vent Valve & Sight-Glass Isolation Valves
    bm_brass = bmesh.new()
    add_cyl(bm_brass, (0.14, 0.14, 1.98), 0.026, 0.026, 0.12, segs=14)
    add_cyl(bm_brass, (0.14, 0.14, 2.06), 0.055, 0.055, 0.022, segs=16)
    for vz in (0.39, 1.79):
        add_cyl(bm_brass, (0.12, -0.535, vz), 0.022, 0.022, 0.05, segs=12, rot_euler=(0.0, math.radians(90.0), 0.0))
    bake_objs.append(create_mesh_obj("WaterTank_BrassHardware", bm_brass, mat_brass, smooth=True))

    # 6b. Dedicated Front-Right Draw-Off Spout / Faucet Assembly (Blender bx=-0.28 -> Unity X=+0.28, Z=+0.37..+0.67)
    SX, SZ = -0.28, 1.04

    bm_spout_mount = bmesh.new()
    # Mounting boss anchored into curved shell wall (at bx=-0.28, shell wall is at by=-0.390)
    add_cyl(bm_spout_mount, (SX, -0.41, SZ), 0.072, 0.072, 0.08, segs=18, rot_euler=(math.radians(90.0), 0.0, 0.0))
    for ang_deg in (45, 135, 225, 315):
        a = math.radians(ang_deg)
        add_cyl(
            bm_spout_mount,
            (SX + 0.056 * math.cos(a), -0.454, SZ + 0.056 * math.sin(a)),
            0.009, 0.009, 0.014, segs=6, rot_euler=(math.radians(90.0), 0.0, 0.0),
        )
    # Dark grate ribs inside cup drip tray
    for gy in (-0.50, -0.54, -0.58, -0.62):
        add_box(bm_spout_mount, (SX, gy, 0.736), (0.165, 0.014, 0.008))
    # Two angled support struts welded into the shell below the 0.88 band
    add_pipe_segment(bm_spout_mount, (SX - 0.070, -0.38, 0.59), (SX - 0.070, -0.60, 0.71), 0.013, segs=10)
    add_pipe_segment(bm_spout_mount, (SX + 0.070, -0.38, 0.59), (SX + 0.070, -0.60, 0.71), 0.013, segs=10)
    bake_objs.append(create_mesh_obj("WaterTank_SpoutMount", bm_spout_mount, mat_dark, smooth=False))

    bm_spout_tray = bmesh.new()
    # Drip tray base plate cleanly below the 0.88 band (leaves ~16cm cup clearance under nozzle)
    add_box(bm_spout_tray, (SX, -0.54, 0.72), (0.20, 0.24, 0.024))
    # Raised outer lip rim (front spans full width; left/right stop flush behind front rail to avoid Z-fighting)
    add_box(bm_spout_tray, (SX, -0.652, 0.742), (0.20, 0.016, 0.022))
    add_box(bm_spout_tray, (SX - 0.092, -0.532, 0.742), (0.016, 0.224, 0.022))
    add_box(bm_spout_tray, (SX + 0.092, -0.532, 0.742), (0.016, 0.224, 0.022))
    bake_objs.append(create_mesh_obj("WaterTank_SpoutTray", bm_spout_tray, mat_trim, smooth=False))

    bm_spout_pipe = bmesh.new()
    add_pipe_segment(bm_spout_pipe, (SX, -0.38, SZ), (SX, -0.52, SZ), 0.032, segs=18)
    add_cyl(bm_spout_pipe, (SX, -0.46, SZ), 0.048, 0.048, 0.022, segs=18, rot_euler=(math.radians(90.0), 0.0, 0.0))
    bake_objs.append(create_mesh_obj("WaterTank_SpoutPipe", bm_spout_pipe, mat_pipe_blue, smooth=True))

    bm_spout_brass = bmesh.new()
    # Horizontal brass valve body & hex union nuts
    add_pipe_segment(bm_spout_brass, (SX, -0.51, SZ), (SX, -0.60, SZ), 0.040, segs=18)
    for ny in (-0.515, -0.595):
        add_cyl(bm_spout_brass, (SX, ny, SZ), 0.048, 0.048, 0.022, segs=6, rot_euler=(math.radians(90.0), 0.0, 0.0))
    # Vertical valve bonnet, stem & cap nut
    add_cyl(bm_spout_brass, (SX, -0.555, SZ + 0.055), 0.026, 0.018, 0.06, segs=14)
    add_cyl(bm_spout_brass, (SX, -0.555, SZ + 0.115), 0.013, 0.013, 0.08, segs=12)
    add_cyl(bm_spout_brass, (SX, -0.555, SZ + 0.155), 0.020, 0.020, 0.018, segs=6)
    # Angled/vertical downward spout nozzle & flared lip
    add_pipe_segment(bm_spout_brass, (SX, -0.595, SZ), (SX, -0.642, SZ - 0.022), 0.024, segs=16)
    add_uv_sphere(bm_spout_brass, (SX, -0.642, SZ - 0.022), 0.025, u_segs=14, v_segs=10)
    add_pipe_segment(bm_spout_brass, (SX, -0.642, SZ - 0.022), (SX, -0.642, 0.905), 0.022, segs=16)
    add_cyl(bm_spout_brass, (SX, -0.642, 0.900), 0.028, 0.024, 0.022, segs=18)
    bake_objs.append(create_mesh_obj("WaterTank_SpoutBrass", bm_spout_brass, mat_brass, smooth=True))

    bm_spout_wheel = bmesh.new()
    wheel_z = SZ + 0.135
    wheel_cy = -0.555
    wheel_r = 0.072
    wheel_segs = 20
    add_cyl(bm_spout_wheel, (SX, wheel_cy, wheel_z), 0.024, 0.024, 0.022, segs=14)
    for i in range(wheel_segs):
        a0 = 2.0 * math.pi * i / wheel_segs
        a1 = 2.0 * math.pi * (i + 1) / wheel_segs
        p0 = (SX + wheel_r * math.cos(a0), wheel_cy + wheel_r * math.sin(a0), wheel_z)
        p1 = (SX + wheel_r * math.cos(a1), wheel_cy + wheel_r * math.sin(a1), wheel_z)
        add_pipe_segment(bm_spout_wheel, p0, p1, 0.012, segs=10)
        add_uv_sphere(bm_spout_wheel, p0, 0.012, u_segs=8, v_segs=6)
    for ang_deg in (0, 90, 180, 270):
        a = math.radians(ang_deg)
        p_end = (SX + wheel_r * math.cos(a), wheel_cy + wheel_r * math.sin(a), wheel_z)
        add_pipe_segment(bm_spout_wheel, (SX, wheel_cy, wheel_z), p_end, 0.009, segs=10)
    bake_objs.append(create_mesh_obj("WaterTank_SpoutWheel", bm_spout_wheel, mat_valve_red, smooth=True))

    # 7. Dynamic Visual Sight-Glass Water Column & Glass Cover (OUTSIDE AO UV packing!)
    bm_water = bmesh.new()
    # Z in [0.42, 1.76] (height = 1.34m)
    add_box(bm_water, (0.0, -0.535, 1.09), (0.135, 0.042, 1.34))
    create_mesh_obj("WaterTank_WaterColumn", bm_water, mat_water, smooth=False, unit_uv=True)

    bm_glass = bmesh.new()
    add_box(bm_glass, (0.0, -0.568, 1.09), (0.155, 0.010, 1.36))
    create_mesh_obj("WaterTank_SightGlassCover", bm_glass, mat_glass, smooth=False, unit_uv=True)

    # 8. Cycles Contact AO Bake -> Save .blend -> Export .obj
    bake_ao_map(bake_objs, source_bake_mats)

    blend_path = os.path.join(OUT_DIR, "water_tank.blend")
    obj_path = os.path.join(OUT_DIR, "water_tank.obj")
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
    print(f"[WaterTank] Exported {obj_path} (parts={len(mesh_objs)}, total_tris={total_tris})")


if __name__ == "__main__":
    build_water_tank()
