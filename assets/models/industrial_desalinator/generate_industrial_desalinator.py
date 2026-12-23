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
# Industrial Raft — 2x2 Ultra-Detailed Industrial RO Desalinator (29045)
#   Footprint       : 2x2 even foundation (3.00m x 3.00m), main skid 2.76m x 2.76m
#   Total Height    : 2.22m (Z in [0.00, 2.22], plus sea suction strainer down to -0.34m)
#   Coordinate System (VisualRoot = Identity in Unity):
#     Blender (bx, by, bz) -> Unity (-bx, bz, -by)
#     Front = -Y (Blender) -> +Z (Unity)
#     Rear  = +Y (Blender) -> -Z (Unity)
#   Rear-Right Freshwater Outlet Flange (-Z Unity = +Y Blender):
#     Unity (+0.75, 0.14, -1.50) -> Blender (-0.75, +1.50, 0.14)
#     Connects to vanilla pipe tile center at Unity (+0.75, 0.14, -2.25)
#   Front-Right Power Terminal Block (+Z Unity = -Y Blender):
#     terminal_power_block.blend at loc=(-0.78, -1.24, 0.24), scale=(0.68, 0.68, 0.68)
#     Unity Red = (+0.678, 0.267, +1.291), Blue = (+0.882, 0.267, +1.291)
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


def srgb_to_linear(c):
    c = max(0.0, min(1.0, float(c)))
    return c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4


def srgb_rgba(rgb, a=1.0):
    return (srgb_to_linear(rgb[0]), srgb_to_linear(rgb[1]), srgb_to_linear(rgb[2]), a)


def make_mat(name, color_srgb, metallic=0.45, roughness=0.50, alpha=1.0, emit=0.0):
    mat = bpy.data.materials.new(name=name)
    mat.use_nodes = True
    nt = mat.node_tree
    bsdf = next((n for n in nt.nodes if n.type == 'BSDF_PRINCIPLED'), None)
    if bsdf:
        bsdf.inputs["Base Color"].default_value = srgb_rgba(color_srgb, 1.0)
        bsdf.inputs["Metallic"].default_value = metallic
        bsdf.inputs["Roughness"].default_value = roughness
        if "Alpha" in bsdf.inputs:
            bsdf.inputs["Alpha"].default_value = alpha
        if emit > 0.0 and "Emission Color" in bsdf.inputs:
            bsdf.inputs["Emission Color"].default_value = srgb_rgba(color_srgb, 1.0)
            bsdf.inputs["Emission Strength"].default_value = emit
    return mat


def make_ao_bake_material(ao_img):
    mat = bpy.data.materials.new(name="Mat_Temp_AO_Bake")
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    emit = nt.nodes.new("ShaderNodeEmission")
    ao = nt.nodes.new("ShaderNodeAmbientOcclusion")
    ao.samples = 24
    ao.inputs["Distance"].default_value = 0.55
    tex = nt.nodes.new("ShaderNodeTexImage")
    tex.image = ao_img
    nt.nodes.active = tex
    nt.links.new(ao.outputs["AO"], emit.inputs["Color"])
    nt.links.new(emit.outputs["Emission"], out.inputs["Surface"])
    return mat


def add_box(bm, center, size, rot_euler=(0.0, 0.0, 0.0)):
    sx, sy, sz = size
    mat = (
        Matrix.Translation(Vector(center))
        @ Euler(rot_euler, 'XYZ').to_matrix().to_4x4()
        @ Matrix.Diagonal((sx, sy, sz, 1.0))
    )
    bmesh.ops.create_cube(bm, size=1.0, matrix=mat)


def add_cyl(bm, center, r1, r2, depth, segs=20, rot_euler=(0.0, 0.0, 0.0), cap_ends=True):
    mat = (
        Matrix.Translation(Vector(center))
        @ Euler(rot_euler, 'XYZ').to_matrix().to_4x4()
    )
    bmesh.ops.create_cone(
        bm,
        cap_ends=cap_ends,
        cap_tris=False,
        segments=segs,
        radius1=r1,
        radius2=r2,
        depth=depth,
        matrix=mat,
    )


def add_uv_sphere(bm, center, radius, u_segs=20, v_segs=12, scale=(1.0, 1.0, 1.0)):
    mat = (
        Matrix.Translation(Vector(center))
        @ Matrix.Diagonal((scale[0], scale[1], scale[2], 1.0))
    )
    bmesh.ops.create_uvsphere(bm, u_segments=u_segs, v_segments=v_segs, radius=radius, matrix=mat)


def add_pipe_segment(bm, p0, p1, radius, segs=16):
    v0 = Vector(p0)
    v1 = Vector(p1)
    dv = v1 - v0
    length = dv.length
    if length < 1e-5:
        return
    mid = (v0 + v1) * 0.5
    quat = Vector((0.0, 0.0, 1.0)).rotation_difference(dv.normalized())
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


def add_pipe_polyline(bm, pts, radius, segs=16, elbow_spheres=True):
    for i in range(len(pts) - 1):
        add_pipe_segment(bm, pts[i], pts[i + 1], radius, segs=segs)
    if elbow_spheres and len(pts) > 2:
        for i in range(1, len(pts) - 1):
            add_uv_sphere(bm, pts[i], radius * 1.12, u_segs=14, v_segs=10)


def add_flange_ring(bm, center, radius, thickness=0.028, bolt_count=6, rot_euler=(0.0, 0.0, 0.0), bolt_r=0.011):
    add_cyl(bm, center, radius, radius, thickness, segs=24, rot_euler=rot_euler)
    rot_m = Euler(rot_euler, 'XYZ').to_matrix()
    c_vec = Vector(center)
    bolt_ring_r = radius * 0.78
    for i in range(bolt_count):
        ang = (2.0 * math.pi * i) / bolt_count
        local_off = Vector((bolt_ring_r * math.cos(ang), bolt_ring_r * math.sin(ang), 0.0))
        world_pos = c_vec + (rot_m @ local_off)
        add_cyl(bm, world_pos, bolt_r, bolt_r, thickness * 1.65, segs=6, rot_euler=rot_euler)


def add_ibeam(bm, p0, p1, height=0.14, width=0.10, web_t=0.018, flange_t=0.020):
    v0 = Vector(p0)
    v1 = Vector(p1)
    dv = v1 - v0
    length = dv.length
    if length < 1e-4:
        return
    mid = (v0 + v1) * 0.5
    ang_z = math.atan2(dv.y, dv.x)
    rot = (0.0, 0.0, ang_z)
    # Web
    add_box(bm, mid, (length, web_t, height - 2.0 * flange_t), rot_euler=rot)
    # Top & bottom flanges
    add_box(bm, (mid.x, mid.y, mid.z + (height - flange_t) * 0.5), (length, width, flange_t), rot_euler=rot)
    add_box(bm, (mid.x, mid.y, mid.z - (height - flange_t) * 0.5), (length, width, flange_t), rot_euler=rot)


def add_handwheel(bm_wheel, bm_stem, center, radius=0.075, rot_euler=(0.0, 0.0, 0.0)):
    rot_m = Euler(rot_euler, 'XYZ').to_matrix()
    c_vec = Vector(center)
    # Stem + hub
    add_cyl(bm_stem, c_vec - (rot_m @ Vector((0.0, 0.0, 0.04))), 0.016, 0.016, 0.08, segs=12, rot_euler=rot_euler)
    add_cyl(bm_wheel, c_vec, 0.024, 0.024, 0.022, segs=14, rot_euler=rot_euler)
    # Rim polygon
    rim_segs = 14
    rim_pts = []
    for i in range(rim_segs):
        a = 2.0 * math.pi * i / rim_segs
        rim_pts.append(c_vec + (rot_m @ Vector((radius * math.cos(a), radius * math.sin(a), 0.0))))
    for i in range(rim_segs):
        add_pipe_segment(bm_wheel, rim_pts[i], rim_pts[(i + 1) % rim_segs], 0.011, segs=8)
    # 4 spokes
    for i in range(4):
        a = 0.5 * math.pi * i
        p_end = c_vec + (rot_m @ Vector((radius * math.cos(a), radius * math.sin(a), 0.0)))
        add_pipe_segment(bm_wheel, c_vec, p_end, 0.008, segs=8)


def add_pressure_gauge(bm_brass, bm_dark, center, face_dir='-Y', radius=0.052):
    c = Vector(center)
    if face_dir == '-Y':
        rot = (math.radians(90.0), 0.0, 0.0)
        off_stem = Vector((0.0, 0.0, -0.055))
        off_face = Vector((0.0, -0.018, 0.0))
    elif face_dir == '+X':
        rot = (0.0, math.radians(90.0), 0.0)
        off_stem = Vector((0.0, 0.0, -0.055))
        off_face = Vector((0.018, 0.0, 0.0))
    else:
        rot = (0.0, math.radians(-90.0), 0.0)
        off_stem = Vector((0.0, 0.0, -0.055))
        off_face = Vector((-0.018, 0.0, 0.0))
    # Stem & hex nut
    add_cyl(bm_brass, c + off_stem * 0.6, 0.012, 0.012, 0.065, segs=10)
    add_cyl(bm_brass, c + off_stem * 0.9, 0.019, 0.019, 0.018, segs=6)
    # Brass bezel housing
    add_cyl(bm_brass, c, radius, radius, 0.036, segs=20, rot_euler=rot)
    # Dark recessed dial face
    add_cyl(bm_dark, c + off_face, radius * 0.84, radius * 0.84, 0.006, segs=20, rot_euler=rot)


def assign_unit_uv(mesh):
    uv_layer = mesh.uv_layers.active
    if uv_layer is None:
        uv_layer = mesh.uv_layers.new(name="UVMap")
    for poly in mesh.polygons:
        for li in poly.loop_indices:
            uv_layer.data[li].uv = (0.5, 0.5)


def create_mesh_obj(name, bm, mat, smooth=False, unit_uv=False):
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name + "_Mesh")
    bm.to_mesh(mesh)
    bm.free()
    if smooth:
        mesh.polygons.foreach_set("use_smooth", [True] * len(mesh.polygons))
    if unit_uv:
        assign_unit_uv(mesh)
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    if mat is not None:
        obj.data.materials.append(mat)
    return obj


def bake_ao_map(bake_objs, source_mats):
    t0 = time.time()
    print(f"[IndustrialDesalinator] Baking Cycles Contact AO Atlas ({BAKE_RES}x{BAKE_RES}) for {len(bake_objs)} objects...")
    scene = bpy.context.scene
    scene.render.engine = 'CYCLES'
    scene.cycles.device = 'CPU'
    scene.cycles.samples = 24
    scene.cycles.use_adaptive_sampling = False
    scene.cycles.use_denoising = False

    ao_img = bpy.data.images.new(
        name="IndustrialDesalinator_AO",
        width=BAKE_RES,
        height=BAKE_RES,
        alpha=False,
        float_buffer=False,
    )
    ao_img.colorspace_settings.name = 'Non-Color'
    bake_mat = make_ao_bake_material(ao_img)

    bpy.ops.object.select_all(action='DESELECT')
    for obj in bake_objs:
        obj.select_set(True)
    bpy.context.view_layer.objects.active = bake_objs[0]

    # Smart UV Pack across all static baked parts into [0,1] atlas
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(angle_limit=math.radians(66.0), island_margin=0.008)
    bpy.ops.object.mode_set(mode='OBJECT')

    saved_slots = {}
    for obj in bake_objs:
        saved_slots[obj.name] = [m for m in obj.data.materials]
        obj.data.materials.clear()
        obj.data.materials.append(bake_mat)

    bpy.ops.object.bake(type='EMIT', margin=6, use_clear=True)

    ao_path = os.path.join(OUT_DIR, "industrial_desalinator_ao.png")
    ao_img.filepath_raw = ao_path
    ao_img.file_format = 'PNG'
    ao_img.save()

    for obj in bake_objs:
        obj.data.materials.clear()
        for m in saved_slots[obj.name]:
            obj.data.materials.append(m)

    bpy.data.materials.remove(bake_mat, do_unlink=True)
    print(f"[IndustrialDesalinator] Baked {ao_path} in {time.time() - t0:.1f}s")


def build_industrial_desalinator():
    clear_scene()

    # Materials (1:1 keys with ClientPrefabVisualDecorator.WaterLoop.cs)
    mat_iron = make_mat("Mat_CastIron", (0.20, 0.22, 0.25), metallic=0.72, roughness=0.52)
    mat_vessel = make_mat("Mat_MembraneVessel", (0.78, 0.82, 0.86), metallic=0.35, roughness=0.38)
    mat_hull = make_mat("Mat_Hull", (0.15, 0.42, 0.50), metallic=0.28, roughness=0.46)
    mat_dark = make_mat("Mat_DarkHardware", (0.14, 0.16, 0.19), metallic=0.65, roughness=0.54)
    mat_pipe_blue = make_mat("Mat_WaterInletBlue", (0.18, 0.48, 0.68), metallic=0.28, roughness=0.42)
    mat_steel = make_mat("Mat_IntakeSteel", (0.50, 0.54, 0.58), metallic=0.80, roughness=0.38)
    mat_brass = make_mat("Mat_Brass", (0.82, 0.64, 0.26), metallic=0.86, roughness=0.32)
    mat_red_term = make_mat("Mat_RedTerminal", (0.86, 0.18, 0.15), metallic=0.35, roughness=0.42)
    mat_blue_term = make_mat("Mat_BlueTerminal", (0.16, 0.44, 0.88), metallic=0.35, roughness=0.42)
    mat_led = make_mat("Mat_StatusLed", (0.65, 0.16, 0.14), metallic=0.10, roughness=0.20, emit=2.0)
    mat_water = make_mat("Mat_WaterFill", (0.16, 0.76, 0.96), metallic=0.05, roughness=0.12, alpha=0.85, emit=0.3)
    mat_glass = make_mat("Mat_SightGlass", (0.82, 0.94, 0.98), metallic=0.05, roughness=0.08, alpha=0.22)

    bake_objs = []
    bm_iron = bmesh.new()
    bm_vessel = bmesh.new()
    bm_hull = bmesh.new()
    bm_dark = bmesh.new()
    bm_blue = bmesh.new()
    bm_steel = bmesh.new()
    bm_brass = bmesh.new()

    # =========================================================================
    # 1. HEAVY 2x2 MARINE I-BEAM SKID BASE, GRATING & STRUCTURAL RACK
    #    Main skid spans X in [-1.38, +1.38], Y in [-1.38, +1.38], Z in [0.00, 0.18]
    # =========================================================================
    half = 1.32
    # Perimeter I-beams
    add_ibeam(bm_iron, (-half, -half, 0.08), (half, -half, 0.08), height=0.14, width=0.12)
    add_ibeam(bm_iron, (-half, half, 0.08), (half, half, 0.08), height=0.14, width=0.12)
    add_ibeam(bm_iron, (-half, -half, 0.08), (-half, half, 0.08), height=0.14, width=0.12)
    add_ibeam(bm_iron, (half, -half, 0.08), (half, half, 0.08), height=0.14, width=0.12)
    # Interior load-bearing cross I-beams
    for cy in (-0.56, 0.18, 0.86):
        add_ibeam(bm_iron, (-half, cy, 0.08), (half, cy, 0.08), height=0.12, width=0.09)
    for cx in (-0.75, 0.0, 0.75):
        add_ibeam(bm_iron, (cx, -half, 0.08), (cx, half, 0.08), height=0.12, width=0.09)

    # 4 corner heavy deck anchor pads + bolts + lifting lugs
    for sx in (-1.0, 1.0):
        for sy in (-1.0, 1.0):
            px, py = sx * 1.32, sy * 1.32
            add_box(bm_iron, (px, py, 0.02), (0.24, 0.24, 0.04))
            add_box(bm_dark, (px, py, 0.16), (0.14, 0.14, 0.04))
            for bx_o in (-0.08, 0.08):
                for by_o in (-0.08, 0.08):
                    add_cyl(bm_dark, (px + bx_o, py + by_o, 0.045), 0.015, 0.015, 0.032, segs=6)
            # Corner lifting pad-eye
            add_box(bm_iron, (sx * 1.39, sy * 1.24, 0.14), (0.04, 0.10, 0.14))
            add_cyl(bm_dark, (sx * 1.39, sy * 1.24, 0.18), 0.022, 0.022, 0.055, segs=12, rot_euler=(0.0, math.radians(90.0), 0.0))

    # Recessed steel deck plate + ribbed anti-slip grating slats
    add_box(bm_dark, (0.0, 0.0, 0.155), (2.56, 2.56, 0.025))
    for i in range(-10, 11):
        gx = i * 0.12
        add_box(bm_iron, (gx, 0.0, 0.174), (0.024, 2.52, 0.016))
    for j in range(-6, 7):
        gy = j * 0.20
        add_box(bm_iron, (0.0, gy, 0.172), (2.52, 0.018, 0.012))

    # Rear RO Membrane Rack Structural H-Frame (Y in [+0.16, +1.14], Z in [0.18, 2.12])
    rack_xs = (-0.98, 0.0, 0.98)
    rack_ys = (0.18, 1.12)
    for rx in rack_xs:
        for ry in rack_ys:
            add_box(bm_iron, (rx, ry, 1.14), (0.085, 0.085, 1.94))
            # Gusset foot plate
            add_box(bm_iron, (rx, ry, 0.22), (0.16, 0.16, 0.08))
    # Horizontal rack cross-bars at 3 tiers
    for rz in (0.86, 1.44, 2.08):
        for ry in rack_ys:
            add_box(bm_iron, (0.0, ry, rz), (2.06, 0.075, 0.075))
        for rx in rack_xs:
            add_box(bm_iron, (rx, 0.65, rz), (0.075, 1.02, 0.075))
    # Diagonal X-bracing on left & right rack ends
    for rx in (-0.98, 0.98):
        add_pipe_segment(bm_dark, (rx, 0.18, 0.24), (rx, 1.12, 0.84), 0.020, segs=10)
        add_pipe_segment(bm_dark, (rx, 1.12, 0.24), (rx, 0.18, 0.84), 0.020, segs=10)
        add_pipe_segment(bm_dark, (rx, 0.18, 1.44), (rx, 1.12, 2.06), 0.018, segs=10)
    # Top protective cable-tray & crane lift bar across rack
    add_box(bm_dark, (0.0, 0.65, 2.13), (1.92, 0.18, 0.03))

    # =========================================================================
    # 2. QUAD 2x2 HIGH-PRESSURE FRP RO MEMBRANE VESSEL ARRAY
    #    4 horizontal fiberglass pressure vessels (L=2.04m, R=0.19m)
    # =========================================================================
    vessel_specs = [
        (0.40, 1.14),  # Lower-Front
        (0.90, 1.14),  # Lower-Rear
        (0.40, 1.72),  # Upper-Front
        (0.90, 1.72),  # Upper-Rear
    ]
    v_len = 2.04
    v_r = 0.19
    for vy, vz in vessel_specs:
        # Main FRP cylindrical pressure shell
        add_cyl(bm_vessel, (0.0, vy, vz), v_r, v_r, v_len, segs=28, rot_euler=(0.0, math.radians(90.0), 0.0))
        # Stepped reinforcement ribs near ends
        for ex in (-0.88, 0.88):
            add_cyl(bm_vessel, (ex, vy, vz), v_r + 0.014, v_r + 0.014, 0.12, segs=28, rot_euler=(0.0, math.radians(90.0), 0.0))
        # Machined domed end-caps + Victaulic quick-lock clamp rings + center permeate boss
        for sx in (-1.0, 1.0):
            cap_x = sx * (v_len * 0.5)
            add_uv_sphere(bm_dark, (cap_x, vy, vz), v_r * 0.96, u_segs=22, v_segs=12, scale=(0.42, 1.0, 1.0))
            # Lock ring collar
            add_cyl(bm_steel, (cap_x - sx * 0.02, vy, vz), v_r + 0.020, v_r + 0.020, 0.045, segs=24, rot_euler=(0.0, math.radians(90.0), 0.0))
            # End permeate port fitting (brass)
            add_cyl(bm_brass, (cap_x + sx * 0.08, vy, vz), 0.036, 0.036, 0.075, segs=14, rot_euler=(0.0, math.radians(90.0), 0.0))
            # Side feed/concentrate boss pointing vertically down/up
            boss_x = sx * 0.82
            add_cyl(bm_steel, (boss_x, vy, vz - v_r - 0.03), 0.042, 0.042, 0.07, segs=14)
        # 3 heavy forged U-strap saddle clamps anchoring vessel to rack beams
        for cx in (-0.64, 0.0, 0.64):
            add_cyl(bm_dark, (cx, vy, vz), v_r + 0.016, v_r + 0.016, 0.048, segs=24, rot_euler=(0.0, math.radians(90.0), 0.0))
            # Saddle cradle block under vessel
            add_box(bm_iron, (cx, vy, vz - v_r - 0.045), (0.07, 0.24, 0.09))
            # Clamp tension ears & bolts
            for sy_e in (-1.0, 1.0):
                add_box(bm_dark, (cx, vy + sy_e * (v_r + 0.032), vz - 0.06), (0.048, 0.042, 0.048))
                add_cyl(bm_brass, (cx, vy + sy_e * (v_r + 0.045), vz - 0.06), 0.012, 0.012, 0.07, segs=6)

    # =========================================================================
    # 3. HIGH-PRESSURE STAINLESS MANIFOLDS, BRINE LOOP, VALVES & GAUGES
    # =========================================================================
    # +X High-Pressure Feed Header (bx = +1.18) feeding all 4 vessels
    add_pipe_polyline(bm_steel, [
        (0.84, 0.40, 0.26), (1.18, 0.40, 0.26), (1.18, 0.40, 1.72), (1.18, 0.90, 1.72), (1.18, 0.90, 1.14)
    ], 0.038, segs=16)
    for vy, vz in vessel_specs:
        add_pipe_segment(bm_steel, (1.18, vy, vz), (1.06, vy, vz), 0.030, segs=14)
        add_flange_ring(bm_steel, (1.12, vy, vz), 0.056, thickness=0.022, bolt_count=4, rot_euler=(0.0, math.radians(90.0), 0.0), bolt_r=0.008)
    # High-pressure brass isolation valve + gauge on feed header
    add_handwheel(bm_brass, bm_dark, (1.18, 0.26, 0.64), radius=0.075, rot_euler=(math.radians(90.0), 0.0, 0.0))
    add_pressure_gauge(bm_brass, bm_dark, (1.18, 0.40, 1.88), face_dir='-Y', radius=0.055)

    # -X Permeate (Freshwater) Collector Manifold (bx = -1.16) painted standard water-pipe blue!
    add_pipe_polyline(bm_blue, [
        (-1.16, 0.90, 1.72), (-1.16, 0.40, 1.72), (-1.16, 0.40, 1.14), (-1.16, 0.40, 0.72), (-0.86, -0.18, 0.72)
    ], 0.038, segs=16)
    add_pipe_segment(bm_blue, (-1.16, 0.90, 1.72), (-1.16, 0.90, 1.14), 0.038, segs=16)
    add_pipe_segment(bm_blue, (-1.16, 0.90, 1.14), (-1.16, 0.40, 1.14), 0.038, segs=16)
    for vy, vz in vessel_specs:
        add_pipe_segment(bm_blue, (-1.16, vy, vz), (-1.06, vy, vz), 0.030, segs=14)
        add_flange_ring(bm_blue, (-1.11, vy, vz), 0.054, thickness=0.022, bolt_count=4, rot_euler=(0.0, math.radians(90.0), 0.0), bolt_r=0.008)
    # Brine concentrate return line dropping cleanly into rear-left deck drain
    add_pipe_polyline(bm_steel, [
        (-0.82, 0.90, 0.92), (-0.82, 1.18, 0.92), (-0.82, 1.18, 0.16)
    ], 0.028, segs=14)
    add_handwheel(bm_brass, bm_dark, (-0.82, 1.28, 0.68), radius=0.065, rot_euler=(math.radians(90.0), 0.0, 0.0))
    add_pressure_gauge(bm_brass, bm_dark, (-1.16, 0.40, 1.88), face_dir='-Y', radius=0.055)

    # =========================================================================
    # 4. DUAL PRE-TREATMENT FILTRATION SKID (Front-Left Unity = +X, -Y Blender)
    #    - Multi-Media Sand Filter Tank at (+0.86, -0.62)
    #    - 5-Micron Cartridge Security Filter at (+0.32, -0.84)
    # =========================================================================
    # 4a. Multi-Media Sand Filter Tank (Marine Teal Hull)
    sf_x, sf_y = 0.86, -0.62
    add_cyl(bm_hull, (sf_x, sf_y, 0.78), 0.30, 0.30, 0.92, segs=28)
    add_uv_sphere(bm_hull, (sf_x, sf_y, 1.24), 0.30, u_segs=24, v_segs=12, scale=(1.0, 1.0, 0.48))
    add_uv_sphere(bm_hull, (sf_x, sf_y, 0.32), 0.30, u_segs=24, v_segs=12, scale=(1.0, 1.0, 0.42))
    # 3 steel skirt legs
    for i in range(3):
        a = math.radians(30.0 + i * 120.0)
        add_box(bm_iron, (sf_x + 0.25 * math.cos(a), sf_y + 0.25 * math.sin(a), 0.28), (0.06, 0.06, 0.22), rot_euler=(0.0, 0.0, a))
    # Bolted front inspection manway hatch
    add_flange_ring(bm_dark, (sf_x, sf_y - 0.30, 0.78), 0.13, thickness=0.036, bolt_count=8, rot_euler=(math.radians(90.0), 0.0, 0.0), bolt_r=0.010)
    # Top multi-port backwash valve head + brass pressure gauge
    add_cyl(bm_dark, (sf_x, sf_y, 1.44), 0.11, 0.13, 0.14, segs=18)
    add_box(bm_brass, (sf_x, sf_y - 0.08, 1.50), (0.04, 0.22, 0.03))
    add_pressure_gauge(bm_brass, bm_dark, (sf_x - 0.12, sf_y - 0.06, 1.56), face_dir='-Y', radius=0.046)

    # 4b. 5-Micron Stainless Cartridge Security Filter
    cf_x, cf_y = 0.32, -0.84
    add_cyl(bm_steel, (cf_x, cf_y, 0.64), 0.17, 0.17, 0.76, segs=24)
    add_uv_sphere(bm_steel, (cf_x, cf_y, 1.02), 0.17, u_segs=20, v_segs=10, scale=(1.0, 1.0, 0.40))
    add_flange_ring(bm_dark, (cf_x, cf_y, 0.98), 0.205, thickness=0.032, bolt_count=8, bolt_r=0.010)
    # 3 mounting legs
    for i in range(3):
        a = math.radians(60.0 + i * 120.0)
        add_cyl(bm_iron, (cf_x + 0.14 * math.cos(a), cf_y + 0.14 * math.sin(a), 0.24), 0.018, 0.018, 0.16, segs=10)
    # Top brass air-bleed vent valve
    add_cyl(bm_brass, (cf_x, cf_y, 1.12), 0.020, 0.020, 0.07, segs=10)
    add_box(bm_brass, (cf_x + 0.03, cf_y, 1.15), (0.06, 0.016, 0.016))

    # Interconnecting raw-water piping: Sand Filter -> Cartridge Filter -> Booster Pump -> RO Feed Header
    add_pipe_polyline(bm_steel, [
        (sf_x, sf_y, 1.44), (sf_x - 0.30, sf_y, 1.44), (cf_x, cf_y, 1.02)
    ], 0.032, segs=14)
    add_pipe_polyline(bm_steel, [
        (cf_x, cf_y, 0.34), (cf_x - 0.30, cf_y, 0.34), (-0.18, -0.92, 0.42)
    ], 0.034, segs=14)

    # =========================================================================
    # 5. SEAWATER INTAKE SUCTION ASSEMBLY (+X, +Y Rear-Left Unity)
    #    Drops down through deck collar to Z = -0.34m with slotted bronze strainer
    # =========================================================================
    in_x, in_y = 0.86, 0.84
    # Deck penetration bolted collar
    add_flange_ring(bm_iron, (in_x, in_y, 0.19), 0.14, thickness=0.04, bolt_count=8, bolt_r=0.012)
    # Vertical seawater suction standpipe descending below raft deck into ocean
    add_cyl(bm_steel, (in_x, in_y, 0.12), 0.062, 0.062, 0.72, segs=20)
    # Submerged cast-bronze slotted strainer basket (Z in [-0.34, -0.14])
    add_cyl(bm_brass, (in_x, in_y, -0.24), 0.095, 0.088, 0.20, segs=20)
    for k in range(8):
        a = k * math.pi / 4.0
        add_box(bm_dark, (in_x + 0.092 * math.cos(a), in_y + 0.092 * math.sin(a), -0.24), (0.018, 0.018, 0.14), rot_euler=(0.0, 0.0, a))
    # Brass swing check-valve + suction routing forward to sand filter
    add_cyl(bm_brass, (in_x, in_y, 0.50), 0.085, 0.085, 0.14, segs=16)
    add_pipe_polyline(bm_steel, [
        (in_x, in_y, 0.54), (in_x, 0.02, 0.54), (sf_x, sf_y, 0.54)
    ], 0.042, segs=16)
    add_handwheel(bm_brass, bm_dark, (in_x + 0.10, 0.02, 0.54), radius=0.072, rot_euler=(0.0, math.radians(90.0), 0.0))

    # =========================================================================
    # 6. MULTI-STAGE HIGH-PRESSURE BOOSTER PUMP & SPINNING COUPLING ROTOR
    #    Shaft aligned strictly along Blender Y -> spins cleanly on Unity local Z!
    # =========================================================================
    pm_x, pm_y, pm_z = -0.18, -0.52, 0.42
    # Heavy cast-iron pump & motor skid pedestal
    add_box(bm_iron, (pm_x, pm_y, 0.22), (0.44, 0.94, 0.09))
    # Rear TEFC Electric Motor (by in [-0.46, -0.04])
    add_cyl(bm_hull, (pm_x, -0.25, pm_z), 0.165, 0.165, 0.42, segs=24, rot_euler=(math.radians(90.0), 0.0, 0.0))
    # 14 radial cooling fins around motor housing
    for fi in range(14):
        a = 2.0 * math.pi * fi / 14.0
        add_box(
            bm_steel,
            (pm_x + 0.172 * math.cos(a), -0.25, pm_z + 0.172 * math.sin(a)),
            (0.014, 0.34, 0.028),
            rot_euler=(0.0, -a, 0.0),
        )
    # Motor rear fan shroud + top junction box
    add_cyl(bm_dark, (pm_x, -0.02, pm_z), 0.172, 0.155, 0.09, segs=24, rot_euler=(math.radians(90.0), 0.0, 0.0))
    add_box(bm_dark, (pm_x, -0.25, pm_z + 0.21), (0.14, 0.14, 0.09))
    # Front Multi-Stage Stacked Stainless Diffuser Pump Head (by in [-0.94, -0.68])
    for st in range(4):
        sy = -0.71 - st * 0.058
        add_cyl(bm_steel, (pm_x, sy, pm_z), 0.155, 0.155, 0.048, segs=24, rot_euler=(math.radians(90.0), 0.0, 0.0))
        add_cyl(bm_dark, (pm_x, sy - 0.028, pm_z), 0.162, 0.162, 0.010, segs=24, rot_euler=(math.radians(90.0), 0.0, 0.0))
    # Tie-bolts clamping diffuser stages
    for tb in range(4):
        a = math.radians(45.0 + tb * 90.0)
        add_cyl(bm_brass, (pm_x + 0.168 * math.cos(a), -0.81, pm_z + 0.168 * math.sin(a)), 0.010, 0.010, 0.28, segs=8, rot_euler=(math.radians(90.0), 0.0, 0.0))
    # High-pressure discharge pipe from booster pump top -> RO Feed Header (+X)
    add_pipe_polyline(bm_steel, [
        (pm_x, -0.80, pm_z + 0.15), (pm_x, -0.80, 0.72), (0.84, 0.40, 0.72), (0.84, 0.40, 0.26)
    ], 0.036, segs=16)

    # Exposed Rotating Pump Coupling (separate object: Desal_PumpRotor)
    bm_rotor = bmesh.new()
    add_cyl(bm_rotor, (pm_x, -0.57, pm_z), 0.082, 0.082, 0.14, segs=20, rot_euler=(math.radians(90.0), 0.0, 0.0))
    for i in range(6):
        a = i * math.pi / 3.0
        add_box(
            bm_rotor,
            (pm_x + 0.088 * math.cos(a), -0.57, pm_z + 0.088 * math.sin(a)),
            (0.026, 0.11, 0.026),
            rot_euler=(0.0, -a, 0.0),
        )
    bake_objs.append(create_mesh_obj("Desal_PumpRotor", bm_rotor, mat_brass, smooth=True))

    # =========================================================================
    # 7. PERMEATE SURGE TANK + ARMORED SIGHT-GLASS FRAME
    #    Surge drum at (-0.86, -0.18), Sight Glass mounted prominently at (-0.86, -0.54)
    # =========================================================================
    st_x, st_y = -0.86, -0.18
    add_cyl(bm_steel, (st_x, st_y, 0.76), 0.26, 0.26, 0.94, segs=28)
    add_uv_sphere(bm_steel, (st_x, st_y, 1.23), 0.26, u_segs=24, v_segs=12, scale=(1.0, 1.0, 0.42))
    add_uv_sphere(bm_steel, (st_x, st_y, 0.29), 0.26, u_segs=24, v_segs=12, scale=(1.0, 1.0, 0.36))
    # Blue freshwater identification bands around surge tank
    add_cyl(bm_blue, (st_x, st_y, 1.08), 0.266, 0.266, 0.08, segs=28)
    add_cyl(bm_blue, (st_x, st_y, 0.46), 0.266, 0.266, 0.08, segs=28)
    # 3 mounting feet
    for i in range(3):
        a = math.radians(30.0 + i * 120.0)
        add_box(bm_iron, (st_x + 0.21 * math.cos(a), st_y + 0.21 * math.sin(a), 0.25), (0.055, 0.055, 0.18), rot_euler=(0.0, 0.0, a))

    # Sight-Glass Armored Brass Glands, Tie-Rods & Scale Ticks at (-0.86, -0.54, Z in [0.22, 1.22])
    sg_x, sg_y = -0.86, -0.54
    for gz in (0.22, 1.22):
        add_cyl(bm_brass, (sg_x, sg_y, gz), 0.088, 0.088, 0.055, segs=18)
        add_pipe_segment(bm_brass, (sg_x, sg_y, gz), (st_x, st_y - 0.22, gz), 0.028, segs=12)
    # 2 side brass guard rods + 5 level scale tick bars
    for sx_r in (-0.082, 0.082):
        add_cyl(bm_brass, (sg_x + sx_r, sg_y, 0.72), 0.011, 0.011, 1.00, segs=10)
    for ti in range(5):
        tz = 0.32 + ti * 0.20
        add_box(bm_dark, (sg_x, sg_y - 0.072, tz), (0.14, 0.010, 0.012))

    # =========================================================================
    # 8. EXACT REAR-RIGHT FRESHWATER OUTLET FLANGE
    #    Unity (+0.75, 0.14, -1.50) <-> Blender (-0.75, +1.50, 0.14)
    # =========================================================================
    out_bx, out_by, out_bz = -0.75, 1.50, 0.14
    # Rigid blue freshwater outlet pipe from surge drum bottom -> exact rear flange
    add_pipe_polyline(bm_blue, [
        (st_x, st_y, 0.26), (out_bx, 0.14, 0.26), (out_bx, 0.88, 0.14), (out_bx, out_by - 0.02, out_bz)
    ], 0.058, segs=20)
    # Pipe support stanchion
    add_box(bm_iron, (out_bx, 1.18, 0.09), (0.14, 0.06, 0.14))
    # Upstream brass gate valve wheel on outlet line
    add_handwheel(bm_brass, bm_dark, (out_bx, 1.18, 0.32), radius=0.078, rot_euler=(0.0, 0.0, 0.0))
    # Standard Blue Bolted Outlet Flange flush at by = +1.50!
    add_flange_ring(
        bm_blue,
        (out_bx, out_by - 0.018, out_bz),
        0.135,
        thickness=0.036,
        bolt_count=8,
        rot_euler=(math.radians(90.0), 0.0, 0.0),
        bolt_r=0.012,
    )
    # Inner bore collar
    add_cyl(bm_dark, (out_bx, out_by - 0.002, out_bz), 0.066, 0.066, 0.012, segs=20, rot_euler=(math.radians(90.0), 0.0, 0.0))

    # =========================================================================
    # 9. INDUSTRIAL ELECTRICAL CONTROL CABINET & TOP STATUS BEACON CAGE
    #    Located at Blender (-0.78, -0.98) -> Unity Front-Right (+0.78, +0.98)
    # =========================================================================
    cb_x, cb_y = -0.78, -0.98
    # Twin tubular support legs + lower skirt
    for lx in (-0.22, 0.22):
        add_box(bm_iron, (cb_x + lx, cb_y, 0.34), (0.06, 0.26, 0.34))
    # Main NEMA marine enclosure (Z in [0.46, 1.28])
    add_box(bm_hull, (cb_x, cb_y, 0.87), (0.58, 0.40, 0.82))
    # Beveled front door panel + hinges + cam latches + cooling louvers
    add_box(bm_dark, (cb_x, cb_y - 0.205, 0.87), (0.52, 0.025, 0.74))
    add_box(bm_hull, (cb_x, cb_y - 0.218, 0.87), (0.48, 0.020, 0.70))
    for hz in (0.64, 1.10):
        add_cyl(bm_steel, (cb_x - 0.255, cb_y - 0.215, hz), 0.014, 0.014, 0.075, segs=10)
    add_box(bm_brass, (cb_x + 0.20, cb_y - 0.235, 0.87), (0.032, 0.026, 0.095))
    # Cooling louver slots on lower door
    for li in range(5):
        add_box(bm_dark, (cb_x, cb_y - 0.232, 0.58 + li * 0.036), (0.34, 0.016, 0.016))
    # Dual front analog volt/amp meters + push buttons
    add_pressure_gauge(bm_brass, bm_dark, (cb_x - 0.11, cb_y - 0.235, 1.08), face_dir='-Y', radius=0.052)
    add_pressure_gauge(bm_brass, bm_dark, (cb_x + 0.08, cb_y - 0.235, 1.08), face_dir='-Y', radius=0.052)
    # Protective brass beacon cage atop control cabinet (around Desal_StatusLed at Z=1.38)
    add_cyl(bm_dark, (cb_x, cb_y, 1.30), 0.078, 0.088, 0.055, segs=20)
    for bi in range(4):
        a = math.radians(45.0 + bi * 90.0)
        add_pipe_polyline(bm_brass, [
            (cb_x + 0.075 * math.cos(a), cb_y + 0.075 * math.sin(a), 1.31),
            (cb_x + 0.075 * math.cos(a), cb_y + 0.075 * math.sin(a), 1.44),
            (cb_x, cb_y, 1.48),
        ], 0.008, segs=8, elbow_spheres=False)

    # Create static baked mesh objects
    bake_objs.append(create_mesh_obj("Desal_SkidAndRack", bm_iron, mat_iron, smooth=False))
    bake_objs.append(create_mesh_obj("Desal_MembraneVessels", bm_vessel, mat_vessel, smooth=True))
    bake_objs.append(create_mesh_obj("Desal_HullEnclosures", bm_hull, mat_hull, smooth=True))
    bake_objs.append(create_mesh_obj("Desal_DarkHardware", bm_dark, mat_dark, smooth=False))
    bake_objs.append(create_mesh_obj("Desal_FreshWaterPiping", bm_blue, mat_pipe_blue, smooth=True))
    bake_objs.append(create_mesh_obj("Desal_HighPressureSteel", bm_steel, mat_steel, smooth=True))
    bake_objs.append(create_mesh_obj("Desal_BrassFittings", bm_brass, mat_brass, smooth=True))

    # =========================================================================
    # 10. FRONT POWER TERMINAL BLOCK (terminal_power_block.blend)
    #     Blender loc=(-0.78, -1.24, 0.24), scale=(0.68, 0.68, 0.68)
    #     Matches PowerEndpoint.cs Unity Red=(+0.678, 0.267, +1.291), Blue=(+0.882, 0.267, +1.291)
    # =========================================================================
    part_mat_remap = {
        "Mat_PartIron": mat_iron,
        "Mat_PartBrass": mat_brass,
        "Mat_RedTerminal": mat_red_term,
        "Mat_BlueTerminal": mat_blue_term,
    }
    term_objs = append_common_part(
        "terminal_power_block.blend",
        "Desal_PowerTerm",
        location=(-0.78, -1.24, 0.24),
        rotation_euler=(0.0, 0.0, 0.0),
        scale=(0.68, 0.68, 0.68),
        material_remap=part_mat_remap,
    )
    for o in term_objs:
        mat_names = {m.name for m in o.data.materials if m}
        if not (mat_names & {"Mat_RedTerminal", "Mat_BlueTerminal"}):
            bake_objs.append(o)

    # =========================================================================
    # 11. DYNAMIC PARTS (OUTSIDE AO UV PACKING — CLEAN UNIT UV0!)
    # =========================================================================
    bm_water = bmesh.new()
    add_cyl(bm_water, (sg_x, sg_y, 0.72), 0.056, 0.056, 0.96, segs=22)
    create_mesh_obj("Desal_WaterColumn", bm_water, mat_water, smooth=True, unit_uv=True)

    bm_glass = bmesh.new()
    add_cyl(bm_glass, (sg_x, sg_y, 0.72), 0.068, 0.068, 1.00, segs=24)
    create_mesh_obj("Desal_SightGlassCover", bm_glass, mat_glass, smooth=True, unit_uv=True)

    bm_led = bmesh.new()
    add_uv_sphere(bm_led, (cb_x, cb_y, 1.38), 0.054, u_segs=20, v_segs=12)
    create_mesh_obj("Desal_StatusLed", bm_led, mat_led, smooth=True, unit_uv=True)

    # =========================================================================
    # 12. CYCLES CONTACT AO BAKE -> SAVE .BLEND -> EXPORT .OBJ
    # =========================================================================
    bake_ao_map(bake_objs, None)

    blend_path = os.path.join(OUT_DIR, "industrial_desalinator.blend")
    obj_path = os.path.join(OUT_DIR, "industrial_desalinator.obj")
    bpy.ops.wm.save_as_mainfile(filepath=blend_path)

    bpy.ops.object.select_all(action='SELECT')
    bpy.ops.wm.obj_export(
        filepath=obj_path,
        export_selected_objects=True,
        export_uv=True,
        export_normals=True,
        export_materials=True,
        export_triangulated_mesh=True,
        forward_axis='NEGATIVE_Z',
        up_axis='Y',
    )

    total_tris = sum(len(o.data.polygons) for o in bpy.data.objects if o.type == 'MESH')
    print(f"[IndustrialDesalinator] Exported {obj_path} (parts={len(bpy.data.objects)}, total_tris={total_tris})")


if __name__ == "__main__":
    build_industrial_desalinator()
