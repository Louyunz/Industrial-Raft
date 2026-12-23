import bpy
import bmesh
import math
import os
import time
from mathutils import Vector, Matrix, Euler

OUT_DIR = r"C:\Users\77578\.gemini\antigravity\scratch\Industrial Raft\assets\models\biofuel_turbine"
os.makedirs(OUT_DIR, exist_ok=True)
BAKE_RES = 1024

# Turbine main shaft centerline (Blender coords: X along turbine length, Y=-0.08 slightly toward front, Z=1.04)
# Unity coords: (-bx, bz, -by) => shaft axis is along Unity X at (Y=1.04, Z=+0.08)
SHAFT_Y = -0.08
SHAFT_Z = 1.04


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


def make_bake_mat(name, color, metallic=0.35, roughness=0.45, only_local=False, z_ground_ao=True):
    mat = bpy.data.materials.new(name=name)
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()

    out = nt.nodes.new("ShaderNodeOutputMaterial")
    out.name = "MatOutput"
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    bsdf.name = "MainBSDF"
    bsdf.inputs["Base Color"].default_value = srgb_rgba(color)
    bsdf.inputs["Metallic"].default_value = metallic
    bsdf.inputs["Roughness"].default_value = roughness
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])

    ao = nt.nodes.new("ShaderNodeAmbientOcclusion")
    ao.samples = 16
    ao.only_local = only_local
    ao.inputs["Distance"].default_value = 0.36

    ao_map = nt.nodes.new("ShaderNodeMapRange")
    ao_map.inputs["From Min"].default_value = 0.14
    ao_map.inputs["From Max"].default_value = 0.94
    ao_map.inputs["To Min"].default_value = 0.0
    ao_map.inputs["To Max"].default_value = 1.0
    ao_map.clamp = True
    nt.links.new(ao.outputs["AO"], ao_map.inputs["Value"])

    if z_ground_ao:
        geom = nt.nodes.new("ShaderNodeNewGeometry")
        sep = nt.nodes.new("ShaderNodeSeparateXYZ")
        nt.links.new(geom.outputs["Position"], sep.inputs["Vector"])

        z_map = nt.nodes.new("ShaderNodeMapRange")
        z_map.inputs["From Min"].default_value = 0.02
        z_map.inputs["From Max"].default_value = 0.72
        z_map.inputs["To Min"].default_value = 0.80
        z_map.inputs["To Max"].default_value = 1.00
        z_map.clamp = True
        nt.links.new(sep.outputs["Z"], z_map.inputs["Value"])

        ao_mul = nt.nodes.new("ShaderNodeMath")
        ao_mul.name = "OUT_AO"
        ao_mul.operation = 'MULTIPLY'
        nt.links.new(ao_map.outputs["Result"], ao_mul.inputs[0])
        nt.links.new(z_map.outputs["Result"], ao_mul.inputs[1])
    else:
        ao_mul = nt.nodes.new("ShaderNodeMath")
        ao_mul.name = "OUT_AO"
        ao_mul.operation = 'MULTIPLY'
        ao_mul.inputs[1].default_value = 1.0
        nt.links.new(ao_map.outputs["Result"], ao_mul.inputs[0])

    return mat


def add_box(bm, center, size, rot_euler=(0.0, 0.0, 0.0)):
    sx, sy, sz = size
    m = Matrix.Translation(Vector(center)) @ Euler(rot_euler, 'XYZ').to_matrix().to_4x4() @ Matrix.Diagonal((sx, sy, sz, 1.0))
    bmesh.ops.create_cube(bm, size=1.0, matrix=m)


def add_cyl(bm, center, r1, r2, height, segs=20, rot_euler=(0.0, 0.0, 0.0)):
    m = Matrix.Translation(Vector(center)) @ Euler(rot_euler, 'XYZ').to_matrix().to_4x4()
    bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=segs, radius1=r1, radius2=r2, depth=height, matrix=m)


def add_strut(bm, p1, p2, width, thickness=None):
    v1 = Vector(p1)
    v2 = Vector(p2)
    diff = v2 - v1
    length = diff.length
    if length < 1e-5:
        return
    if thickness is None:
        thickness = width
    mid = (v1 + v2) * 0.5
    q = diff.normalized().to_track_quat('Z', 'Y')
    m = Matrix.Translation(mid) @ q.to_matrix().to_4x4() @ Matrix.Diagonal((width, thickness, length, 1.0))
    bmesh.ops.create_cube(bm, size=1.0, matrix=m)


def add_cyl_between(bm, p1, p2, r1, r2=None, segs=14):
    v1 = Vector(p1)
    v2 = Vector(p2)
    diff = v2 - v1
    length = diff.length
    if length < 1e-5:
        return
    if r2 is None:
        r2 = r1
    mid = (v1 + v2) * 0.5
    q = diff.normalized().to_track_quat('Z', 'Y')
    m = Matrix.Translation(mid) @ q.to_matrix().to_4x4()
    bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=segs, radius1=r1, radius2=r2, depth=length, matrix=m)


def add_pipe_chain(bm, points, radius, segs=12):
    for i in range(len(points) - 1):
        add_cyl_between(bm, points[i], points[i + 1], radius, radius, segs=segs)
        if i > 0:
            # elbow sphere joint
            m = Matrix.Translation(Vector(points[i]))
            bmesh.ops.create_icosphere(bm, subdivisions=2, radius=radius * 1.18, matrix=m)


def add_ring_bolts(bm, center, radius, count, bolt_r, bolt_len, axis='X'):
    cx, cy, cz = center
    for i in range(count):
        ang = i * (2.0 * math.pi / count)
        ca, sa = math.cos(ang), math.sin(ang)
        if axis == 'X':
            add_cyl(bm, (cx, cy + ca * radius, cz + sa * radius), bolt_r, bolt_r, bolt_len, segs=6, rot_euler=(0.0, math.pi * 0.5, 0.0))
        elif axis == 'Y':
            add_cyl(bm, (cx + ca * radius, cy, cz + sa * radius), bolt_r, bolt_r, bolt_len, segs=6, rot_euler=(math.pi * 0.5, 0.0, 0.0))
        else:
            add_cyl(bm, (cx + ca * radius, cy + sa * radius, cz), bolt_r, bolt_r, bolt_len, segs=6)


def create_mesh_obj(name, bm, mat, smooth=False, bevel_width=0.0, bevel_segments=1):
    if bevel_width > 0.0:
        bmesh.ops.bevel(bm, geom=list(bm.edges), offset=bevel_width, segments=bevel_segments, affect='EDGES', clamp_overlap=True)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()

    uv_layer = mesh.uv_layers.new(name="UVMap")
    for poly in mesh.polygons:
        n = poly.normal
        ax, ay, az = abs(n.x), abs(n.y), abs(n.z)
        for li in poly.loop_indices:
            v = mesh.vertices[mesh.loops[li].vertex_index].co
            if az >= ax and az >= ay:
                uv_layer.data[li].uv = (v.x, v.y)
            elif ax >= ay and ax >= az:
                uv_layer.data[li].uv = (v.y, v.z)
            else:
                uv_layer.data[li].uv = (v.x, v.z)
        poly.use_smooth = smooth

    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.data.materials.append(mat)
    return obj


def bake_ao_map(bake_objs, source_mats, ao_filename):
    t0 = time.time()
    bpy.ops.object.select_all(action='DESELECT')
    for o in bake_objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = bake_objs[0]

    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(angle_limit=math.radians(66.0), island_margin=0.0, area_weight=0.0, correct_aspect=True, scale_to_bounds=False)
    bpy.ops.uv.average_islands_scale()
    bpy.ops.uv.pack_islands(rotate=True, rotate_method='ANY', scale=True, merge_overlap=False, margin_method='FRACTION', margin=0.0015, shape_method='CONCAVE')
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

    saved_links = []
    for mat in source_mats:
        nt = mat.node_tree
        tex = nt.nodes.new("ShaderNodeTexImage")
        tex.name = "BAKE_TARGET_IMG"
        tex.image = img_ao
        nt.nodes.active = tex

        out = nt.nodes.get("MatOutput")
        bsdf = nt.nodes.get("MainBSDF")
        out_ao = nt.nodes.get("OUT_AO")
        emit = nt.nodes.new("ShaderNodeEmission")
        emit.name = "TEMP_AO_EMIT"
        nt.links.new(out_ao.outputs["Value"], emit.inputs["Color"])
        nt.links.new(emit.outputs["Emission"], out.inputs["Surface"])
        saved_links.append((mat, bsdf, out, emit, tex))

    bpy.ops.object.bake(type='EMIT')

    ao_path = os.path.join(OUT_DIR, ao_filename)
    img_ao.filepath_raw = ao_path
    img_ao.file_format = 'PNG'
    img_ao.save()

    for mat, bsdf, out, emit, tex in saved_links:
        nt = mat.node_tree
        nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
        nt.nodes.remove(emit)
        nt.nodes.remove(tex)

    print(f"[BiofuelTurbine] Baked {ao_filename} in {time.time() - t0:.1f}s")


def build_biofuel_turbine():
    clear_scene()

    # Static baked materials
    mat_iron = make_bake_mat("Mat_CastIron", (0.19, 0.21, 0.24), metallic=0.76, roughness=0.48)
    mat_steel = make_bake_mat("Mat_WeatheredSteel", (0.56, 0.60, 0.65), metallic=0.84, roughness=0.34)
    mat_hull = make_bake_mat("Mat_TurbineHull", (0.22, 0.35, 0.27), metallic=0.24, roughness=0.46)
    mat_copper = make_bake_mat("Mat_CopperCoil", (0.84, 0.46, 0.18), metallic=0.88, roughness=0.28)
    mat_brass = make_bake_mat("Mat_Brass", (0.82, 0.64, 0.24), metallic=0.86, roughness=0.30)
    mat_dark = make_bake_mat("Mat_DarkPanel", (0.12, 0.14, 0.17), metallic=0.36, roughness=0.50)
    mat_hazard = make_bake_mat("Mat_HazardYellow", (0.90, 0.68, 0.14), metallic=0.14, roughness=0.46)
    mat_biopipe = make_bake_mat("Mat_BioPipe", (0.76, 0.58, 0.15), metallic=0.58, roughness=0.38)
    mat_ceramic = make_bake_mat("Mat_Ceramic", (0.88, 0.86, 0.80), metallic=0.05, roughness=0.26)

    # Rotating rotor materials (only_local=True so rotation never carries dark baked shadows)
    mat_rotor = make_bake_mat("Mat_RotorSteel", (0.78, 0.82, 0.86), metallic=0.92, roughness=0.22, only_local=True, z_ground_ao=False)
    mat_rotor_hub = make_bake_mat("Mat_RotorBrass", (0.84, 0.66, 0.24), metallic=0.88, roughness=0.26, only_local=True, z_ground_ao=False)

    # Unbaked emissive / indicator / decal materials
    mat_led = make_simple_mat("Mat_StatusLed", (0.18, 0.96, 0.44), metallic=0.08, roughness=0.14, emission=(0.18, 0.96, 0.44), emission_strength=3.5)
    mat_fuelbar = make_simple_mat("Mat_FuelBar", (0.14, 0.16, 0.18), metallic=0.10, roughness=0.24)
    mat_red = make_simple_mat("Mat_RedTerminal", (0.86, 0.18, 0.15), metallic=0.40, roughness=0.38)
    mat_blue = make_simple_mat("Mat_BlueTerminal", (0.16, 0.44, 0.88), metallic=0.40, roughness=0.38)
    mat_warn = make_simple_mat("Mat_WarningHot", (0.92, 0.56, 0.10), metallic=0.10, roughness=0.40)

    bake_objs = []

    # =========================================================================
    # 1. HEAVY 3x2 OFFSHORE SKID BASE, VIBRATION MOUNTS & CATWALK (4.24 x 2.74m)
    # =========================================================================
    bm_skid = bmesh.new()
    # Heavy perimeter I-beam skid frame
    for sy in (-1.24, 1.24):
        add_box(bm_skid, (0.0, sy, 0.025), (4.14, 0.18, 0.03))
        add_box(bm_skid, (0.0, sy, 0.080), (4.10, 0.065, 0.085))
        add_box(bm_skid, (0.0, sy, 0.130), (4.14, 0.17, 0.028))
    for sx in (-2.00, 2.00):
        add_box(bm_skid, (sx, 0.0, 0.025), (0.18, 2.60, 0.03))
        add_box(bm_skid, (sx, 0.0, 0.080), (0.065, 2.56, 0.085))
        add_box(bm_skid, (sx, 0.0, 0.130), (0.17, 2.60, 0.028))

    # 4 transverse heavy steel cross-bearers under turbine & day-tank
    for tx in (-1.30, -0.42, 0.46, 1.32):
        add_box(bm_skid, (tx, 0.0, 0.080), (0.14, 2.44, 0.12))

    # Steel deck sub-plate & ribbed walkway grating
    add_box(bm_skid, (0.0, 0.0, 0.145), (3.92, 2.38, 0.024))
    for gx in range(-18, 19):
        add_box(bm_skid, (gx * 0.105, -0.82, 0.162), (0.032, 0.62, 0.012))

    # 8 heavy deck anchor pads + 32 hex bolts + 4 corner lifting padeyes
    for fx, fy in [(-2.00, -1.24), (0.0, -1.24), (2.00, -1.24), (-2.00, 0.0), (2.00, 0.0), (-2.00, 1.24), (0.0, 1.24), (2.00, 1.24)]:
        add_box(bm_skid, (fx, fy, 0.014), (0.26, 0.26, 0.028))
        for bx in (-0.085, 0.085):
            for by in (-0.085, 0.085):
                add_cyl(bm_skid, (fx + bx, fy + by, 0.038), 0.018, 0.018, 0.024, segs=6)

    # Heavy cast-iron vibration-isolation cradles supporting turbine core & alternator
    for cx in (-1.22, -0.35, 0.42, 1.18):
        add_box(bm_skid, (cx, SHAFT_Y, 0.36), (0.22, 0.78, 0.42))
        add_box(bm_skid, (cx, SHAFT_Y - 0.34, 0.22), (0.28, 0.14, 0.14))
        add_box(bm_skid, (cx, SHAFT_Y + 0.34, 0.22), (0.28, 0.14, 0.14))
        # Structural diagonal side gussets
        add_strut(bm_skid, (cx, SHAFT_Y - 0.44, 0.16), (cx, SHAFT_Y - 0.24, 0.56), 0.12, 0.06)
        add_strut(bm_skid, (cx, SHAFT_Y + 0.44, 0.16), (cx, SHAFT_Y + 0.24, 0.56), 0.12, 0.06)

    # Exhaust collector scroll & lower vertical silencer base
    add_box(bm_skid, (0.36, 0.38, 1.04), (0.56, 0.52, 0.62))
    add_cyl(bm_skid, (0.36, 0.52, 1.66), 0.27, 0.25, 0.76, segs=22)
    # Twin exhaust stack risers + angled rain-cap tips (Z up to 2.38m)
    for ex in (0.20, 0.52):
        add_cyl(bm_skid, (ex, 0.52, 2.16), 0.105, 0.105, 0.44, segs=18)
        add_cyl(bm_skid, (ex, 0.54, 2.39), 0.112, 0.095, 0.12, segs=18, rot_euler=(math.radians(-22.0), 0.0, 0.0))
        add_box(bm_skid, (ex, 0.52, 2.47), (0.18, 0.18, 0.014), rot_euler=(math.radians(-18.0), 0.0, 0.0))
    # Exhaust brace struts anchored to rear skid
    add_strut(bm_skid, (0.12, 0.68, 1.88), (-0.18, 1.18, 0.16), 0.055, 0.055)
    add_strut(bm_skid, (0.60, 0.68, 1.88), (0.92, 1.18, 0.16), 0.055, 0.055)

    bake_objs.append(create_mesh_obj("BT_SkidAndExhaust", bm_skid, mat_iron, smooth=False, bevel_width=0.004))

    # =========================================================================
    # 2. INDUSTRIAL MARINE GAS-TURBINE & ALTERNATOR HULL (Mat_TurbineHull)
    #    Axis along Blender X: Intake (-1.52) -> Compressor -> Combustor -> Alternator (+1.55)
    # =========================================================================
    bm_hull = bmesh.new()
    # Left flared air-intake bellmouth shroud (X = -1.62 .. -1.16)
    add_cyl(bm_hull, (-1.42, SHAFT_Y, SHAFT_Z), 0.50, 0.44, 0.34, segs=28, rot_euler=(0.0, math.pi * 0.5, 0.0))
    # Axial compressor tapered main barrel (X = -1.24 .. -0.30)
    add_cyl(bm_hull, (-0.78, SHAFT_Y, SHAFT_Z), 0.42, 0.36, 0.94, segs=26, rot_euler=(0.0, math.pi * 0.5, 0.0))
    # Split-case horizontal bolt flanges along compressor
    add_box(bm_hull, (-0.78, SHAFT_Y, SHAFT_Z), (0.88, 0.90, 0.07))
    # Heavy synchronous AC alternator barrel (X = +0.58 .. +1.54)
    add_cyl(bm_hull, (1.06, SHAFT_Y, SHAFT_Z), 0.46, 0.46, 0.96, segs=26, rot_euler=(0.0, math.pi * 0.5, 0.0))
    # Alternator axial cooling fins (16 radial fins around alternator barrel)
    for fi in range(16):
        ang = fi * (2.0 * math.pi / 16.0)
        fy = SHAFT_Y + math.cos(ang) * 0.475
        fz = SHAFT_Z + math.sin(ang) * 0.475
        add_box(bm_hull, (1.06, fy, fz), (0.82, 0.048, 0.022), rot_euler=(ang, 0.0, 0.0))
    # Alternator rear exciter end-bell cap (X = +1.54 .. +1.76)
    add_cyl(bm_hull, (1.64, SHAFT_Y, SHAFT_Z), 0.38, 0.28, 0.22, segs=22, rot_euler=(0.0, math.pi * 0.5, 0.0))
    # Overhead cyclonic marine air-intake filter drum above compressor (X = -1.10, Z = 1.72)
    add_cyl(bm_hull, (-1.10, SHAFT_Y, 1.72), 0.28, 0.28, 0.84, segs=22, rot_euler=(0.0, math.pi * 0.5, 0.0))
    # Air duct transition from filter drum down into compressor intake
    add_box(bm_hull, (-1.18, SHAFT_Y, 1.40), (0.34, 0.38, 0.36))
    # Alternator top HV terminal box
    add_box(bm_hull, (1.06, SHAFT_Y, 1.58), (0.48, 0.44, 0.26))
    # Rear pressurized biofuel day-tank main drum (X = -0.58 .. +0.62, Y = +0.92, Z = 0.66)
    add_cyl(bm_hull, (0.02, 0.92, 0.66), 0.33, 0.33, 1.24, segs=24, rot_euler=(0.0, math.pi * 0.5, 0.0))

    bake_objs.append(create_mesh_obj("BT_TurbineHull", bm_hull, mat_hull, smooth=True))

    # =========================================================================
    # 3. STAINLESS STEEL COMBUSTOR SHROUD, RIBS, FLANGES, CHUTE & BOLTS
    # =========================================================================
    bm_steel = bmesh.new()
    # Annular combustion chamber thermal lagging barrel (X = -0.30 .. +0.46)
    add_cyl(bm_steel, (0.08, SHAFT_Y, SHAFT_Z), 0.44, 0.44, 0.76, segs=26, rot_euler=(0.0, math.pi * 0.5, 0.0))
    # 6 external radial flame-can combustor cylinders around combustor barrel
    for ci in range(6):
        ang = ci * (math.pi / 3.0) + math.pi / 6.0
        cy = SHAFT_Y + math.cos(ang) * 0.46
        cz = SHAFT_Z + math.sin(ang) * 0.46
        add_cyl(bm_steel, (0.06, cy, cz), 0.115, 0.105, 0.52, segs=16, rot_euler=(0.0, math.pi * 0.5, 0.0))
        add_cyl(bm_steel, (-0.21, cy, cz), 0.085, 0.065, 0.08, segs=14, rot_euler=(0.0, math.pi * 0.5, 0.0))

    # Circumferential stiffening rings & bolt circles along entire turbine axis
    for rx, rr in [(-1.58, 0.53), (-1.22, 0.45), (-0.82, 0.43), (-0.32, 0.47), (0.46, 0.48), (0.60, 0.49), (1.52, 0.49)]:
        add_cyl(bm_steel, (rx, SHAFT_Y, SHAFT_Z), rr, rr, 0.045, segs=26, rot_euler=(0.0, math.pi * 0.5, 0.0))
        add_ring_bolts(bm_steel, (rx, SHAFT_Y, SHAFT_Z), rr - 0.025, 12, 0.015, 0.068, axis='X')

    # Intake bellmouth protective concentric ring & radial spokes
    for r_ring in (0.42, 0.28):
        for seg in range(16):
            a0 = seg * (2.0 * math.pi / 16.0)
            a1 = (seg + 1) * (2.0 * math.pi / 16.0)
            p0 = (-1.60, SHAFT_Y + math.cos(a0) * r_ring, SHAFT_Z + math.sin(a0) * r_ring)
            p1 = (-1.60, SHAFT_Y + math.cos(a1) * r_ring, SHAFT_Z + math.sin(a1) * r_ring)
            add_cyl_between(bm_steel, p0, p1, 0.012, 0.012, segs=8)
    for sp in range(6):
        a = sp * (math.pi / 3.0)
        add_cyl_between(
            bm_steel,
            (-1.60, SHAFT_Y + math.cos(a) * 0.12, SHAFT_Z + math.sin(a) * 0.12),
            (-1.60, SHAFT_Y + math.cos(a) * 0.48, SHAFT_Z + math.sin(a) * 0.48),
            0.014, 0.014, segs=8)

    # Exposed coupling guard arch between combustor & alternator (X = +0.46 .. +0.60)
    add_box(bm_steel, (0.53, SHAFT_Y, SHAFT_Z + 0.36), (0.16, 0.56, 0.04))

    # Exhaust stack perforated stainless heat-shield ribs
    for hi in range(8):
        ang = hi * (math.pi / 4.0)
        add_cyl(bm_steel, (0.36 + math.cos(ang) * 0.31, 0.52 + math.sin(ang) * 0.31, 1.66), 0.014, 0.014, 0.72, segs=8)
    for hz in (1.34, 1.66, 1.98):
        add_cyl(bm_steel, (0.36, 0.52, hz), 0.32, 0.32, 0.026, segs=22)

    # Day-tank 3 bolted steel saddle straps & cradles
    for tx in (-0.42, 0.02, 0.46):
        add_cyl(bm_steel, (tx, 0.92, 0.66), 0.355, 0.355, 0.06, segs=24, rot_euler=(0.0, math.pi * 0.5, 0.0))
        add_box(bm_steel, (tx, 0.92, 0.30), (0.09, 0.56, 0.28))

    # Rear-Left Solid Biofuel Hopper Chute (Blender X=+1.50 -> Unity X=-1.50, rear edge Y=+1.34 -> Unity Z=-1.34)
    # Matches AutomationPortNode fuel_in at Unity (-1.50, 0.24, -1.36)
    add_box(bm_steel, (1.50, 1.18, 0.36), (0.52, 0.38, 0.40))
    # Angled upper intake funnel
    add_box(bm_steel, (1.50, 1.32, 0.56), (0.56, 0.28, 0.18), rot_euler=(math.radians(-22.0), 0.0, 0.0))
    # Chute frame lip at rear conveyor interface
    add_box(bm_steel, (1.50, 1.38, 0.28), (0.48, 0.06, 0.24))

    # Tubular steel safety handrail along left-rear service edge
    add_cyl_between(bm_steel, (-1.94, -1.16, 0.16), (-1.94, -1.16, 0.98), 0.022, 0.022, segs=10)
    add_cyl_between(bm_steel, (-1.94, 1.16, 0.16), (-1.94, 1.16, 0.98), 0.022, 0.022, segs=10)
    add_cyl_between(bm_steel, (-1.94, -1.16, 0.96), (-1.94, 1.16, 0.96), 0.022, 0.022, segs=10)
    add_cyl_between(bm_steel, (-1.94, -1.16, 0.58), (-1.94, 1.16, 0.58), 0.018, 0.018, segs=10)

    bake_objs.append(create_mesh_obj("BT_SteelDetails", bm_steel, mat_steel, smooth=True, bevel_width=0.002))

    # =========================================================================
    # 4. BIOFUEL FUEL PIPING, REAR STANDARD PIPE FLANGE & BRASS VALVES
    #    Rear Flange at Blender (0.0, +1.50, 0.14) -> Unity (0.0, 0.14, -1.50)
    # =========================================================================
    bm_bio = bmesh.new()
    # Rear-center standard vanilla fuel pipe flange collar & manifold pipe into day-tank
    add_cyl(bm_bio, (0.0, 1.48, 0.14), 0.135, 0.135, 0.055, segs=18, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    add_ring_bolts(bm_bio, (0.0, 1.47, 0.14), 0.105, 6, 0.014, 0.075, axis='Y')
    # Pipe from rear flange (0, 1.48, 0.14) into fuel strainer & up into bottom/rear of day-tank
    add_pipe_chain(bm_bio, [
        (0.0, 1.48, 0.14),
        (0.0, 1.18, 0.14),
        (0.0, 1.18, 0.42),
        (0.0, 0.92, 0.42),
    ], 0.052, segs=14)
    # Inline fuel filter canister on rear intake pipe
    add_cyl(bm_bio, (0.0, 1.18, 0.28), 0.088, 0.088, 0.20, segs=16)

    # Transfer pipe from solid biofuel chute (X=+1.50, Y=+1.18, Z=0.40) into right end of day-tank (X=+0.64, Y=+0.92, Z=0.66)
    add_pipe_chain(bm_bio, [
        (1.26, 1.12, 0.42),
        (0.92, 1.12, 0.42),
        (0.92, 0.92, 0.66),
        (0.62, 0.92, 0.66),
    ], 0.048, segs=12)

    # High-pressure biofuel feed line from day-tank to turbine combustor ring manifold
    add_pipe_chain(bm_bio, [
        (-0.58, 0.92, 0.66),
        (-0.72, 0.92, 0.66),
        (-0.72, 0.42, 0.66),
        (-0.34, 0.42, 1.04),
        (-0.24, SHAFT_Y + 0.40, 1.04),
    ], 0.040, segs=12)

    bake_objs.append(create_mesh_obj("BT_BiofuelPipes", bm_bio, mat_biopipe, smooth=True))

    # Brass valves, fuel cap, pressure gauges & injector fittings
    bm_brass = bmesh.new()
    # Day-tank top brass filler cap & breather vent
    add_cyl(bm_brass, (0.02, 0.92, 1.02), 0.085, 0.075, 0.08, segs=14)
    add_cyl(bm_brass, (-0.36, 0.92, 1.01), 0.042, 0.042, 0.06, segs=12)
    # Rear fuel shutoff valve wheel near flange
    add_cyl(bm_brass, (0.12, 1.24, 0.14), 0.065, 0.065, 0.025, segs=14, rot_euler=(0.0, math.pi * 0.5, 0.0))
    add_cyl_between(bm_brass, (0.0, 1.24, 0.14), (0.12, 1.24, 0.14), 0.018, 0.018, segs=10)
    # 6 brass fuel-injector nozzles feeding each combustor flame-can
    for ci in range(6):
        ang = ci * (math.pi / 3.0) + math.pi / 6.0
        cy = SHAFT_Y + math.cos(ang) * 0.46
        cz = SHAFT_Z + math.sin(ang) * 0.46
        add_cyl(bm_brass, (-0.27, cy, cz), 0.032, 0.026, 0.09, segs=10, rot_euler=(0.0, math.pi * 0.5, 0.0))
    # Pressure dial bezels on front cabinet
    for dx in (-0.28, -0.10):
        add_cyl(bm_brass, (dx, -1.365, 0.78), 0.058, 0.058, 0.026, segs=18, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    bake_objs.append(create_mesh_obj("BT_BrassFittings", bm_brass, mat_brass, smooth=True))

    # =========================================================================
    # 5. COPPER HV BUSBAR CONDUITS, CERAMIC INSULATORS & HAZARD BUMPERS
    # =========================================================================
    bm_cop = bmesh.new()
    # Twin heavy copper power feeder conduits from alternator top HV box down to front switchgear cabinet
    for cx_off in (-0.09, 0.09):
        add_pipe_chain(bm_cop, [
            (1.06 + cx_off, SHAFT_Y - 0.18, 1.56),
            (1.06 + cx_off, -0.78, 1.56),
            (1.06 + cx_off, -0.78, 0.56),
            (0.46, -0.78, 0.56),
            (0.46, -1.16, 0.56),
        ], 0.034, segs=12)
    # Radial copper injector fuel distribution ring around combustor
    for ci in range(6):
        a0 = ci * (math.pi / 3.0) + math.pi / 6.0
        a1 = ((ci + 1) % 6) * (math.pi / 3.0) + math.pi / 6.0
        p0 = (-0.30, SHAFT_Y + math.cos(a0) * 0.52, SHAFT_Z + math.sin(a0) * 0.52)
        p1 = (-0.30, SHAFT_Y + math.cos(a1) * 0.52, SHAFT_Z + math.sin(a1) * 0.52)
        add_cyl_between(bm_cop, p0, p1, 0.018, 0.018, segs=10)
    bake_objs.append(create_mesh_obj("BT_CopperPiping", bm_cop, mat_copper, smooth=True))

    # Ceramic HV standoff insulators on top of alternator terminal box
    bm_cer = bmesh.new()
    for ix in (0.94, 1.06, 1.18):
        add_cyl(bm_cer, (ix, SHAFT_Y, 1.79), 0.042, 0.036, 0.16, segs=14)
        for rz in (1.75, 1.79, 1.83):
            add_cyl(bm_cer, (ix, SHAFT_Y, rz), 0.056, 0.056, 0.018, segs=14)
    bake_objs.append(create_mesh_obj("BT_CeramicInsulators", bm_cer, mat_ceramic, smooth=True))

    # Yellow marine hazard safety bumpers & intake warning ring
    bm_haz = bmesh.new()
    for sx in (-1.0, 1.0):
        for sy in (-1.0, 1.0):
            add_box(bm_haz, (sx * 2.05, sy * 1.29, 0.085), (0.24, 0.09, 0.14))
            add_box(bm_haz, (sx * 2.09, sy * 1.23, 0.085), (0.09, 0.24, 0.14))
    # Yellow warning stripe band around rear fuel flange collar
    add_cyl(bm_haz, (0.0, 1.44, 0.14), 0.145, 0.145, 0.025, segs=18, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    bake_objs.append(create_mesh_obj("BT_HazardTrim", bm_haz, mat_hazard, smooth=False, bevel_width=0.004))

    # =========================================================================
    # 6. FRONT INDUSTRIAL SWITCHGEAR & TELEMETRY CABINET (Blender -Y = Unity +Z)
    # =========================================================================
    bm_cab = bmesh.new()
    # Main cabinet enclosure (X = -0.46 .. +0.46, Y = -1.20, Z = 0.16 .. 1.04)
    add_box(bm_cab, (0.0, -1.20, 0.60), (0.92, 0.30, 0.88))
    # Sloped top rain hood visor
    add_box(bm_cab, (0.0, -1.22, 1.06), (0.98, 0.36, 0.04), rot_euler=(math.radians(8.0), 0.0, 0.0))
    # Recessed front door & instrument bezel
    add_box(bm_cab, (0.0, -1.355, 0.60), (0.82, 0.024, 0.78))
    # Recessed LED & 5-bar fuel telemetry window
    add_box(bm_cab, (0.14, -1.368, 0.78), (0.48, 0.018, 0.14))
    # Heavy mechanical throttle/gear lever housing on lower-left front
    add_box(bm_cab, (-0.28, -1.375, 0.44), (0.14, 0.05, 0.24))
    add_cyl_between(bm_cab, (-0.28, -1.39, 0.44), (-0.28, -1.49, 0.56), 0.016, 0.016, segs=10)
    add_cyl(bm_cab, (-0.28, -1.49, 0.56), 0.026, 0.026, 0.09, segs=12, rot_euler=(0.0, math.pi * 0.5, 0.0))
    # Cooling louver slots on lower front right
    for li in range(5):
        add_box(bm_cab, (0.24, -1.368, 0.28 + li * 0.052), (0.26, 0.018, 0.022))
    bake_objs.append(create_mesh_obj("BT_ControlCabinet", bm_cab, mat_dark, smooth=False, bevel_width=0.004))

    # =========================================================================
    # 7. ROTATING HIGH-SPEED TURBINE COMPRESSOR FAN & FLYWHEEL COUPLING
    #    Centered on shaft axis (Y = SHAFT_Y, Z = SHAFT_Z), spins around X!
    # =========================================================================
    bm_blades = bmesh.new()
    # 12 twisted titanium axial compressor fan blades at intake (X = -1.46)
    num_blades = 12
    for bi in range(num_blades):
        ang = bi * (2.0 * math.pi / num_blades)
        m_blade = (
            Matrix.Translation(Vector((-1.46, SHAFT_Y, SHAFT_Z)))
            @ Euler((ang, 0.0, 0.0), 'XYZ').to_matrix().to_4x4()
            @ Matrix.Translation(Vector((0.0, 0.25, 0.0)))
            @ Euler((0.0, math.radians(28.0), 0.0), 'XYZ').to_matrix().to_4x4()
            @ Matrix.Diagonal((0.026, 0.30, 0.095, 1.0))
        )
        bmesh.ops.create_cube(bm_blades, size=1.0, matrix=m_blade)

    # Exposed toothed coupling flywheel between combustor and alternator (X = +0.53)
    add_cyl(bm_blades, (0.53, SHAFT_Y, SHAFT_Z), 0.32, 0.32, 0.09, segs=24, rot_euler=(0.0, math.pi * 0.5, 0.0))
    for ti in range(12):
        ang = ti * (2.0 * math.pi / 12.0)
        add_box(
            bm_blades,
            (0.53, SHAFT_Y + math.cos(ang) * 0.33, SHAFT_Z + math.sin(ang) * 0.33),
            (0.08, 0.036, 0.028),
            rot_euler=(ang, 0.0, 0.0),
        )
    bake_objs.append(create_mesh_obj("BT_RotorBlades", bm_blades, mat_rotor, smooth=True))

    bm_hub = bmesh.new()
    # Machined central nose spinner cone at intake (X = -1.52)
    add_cyl(bm_hub, (-1.52, SHAFT_Y, SHAFT_Z), 0.13, 0.02, 0.22, segs=18, rot_euler=(0.0, -math.pi * 0.5, 0.0))
    # Central coupling shaft collar at X = +0.53
    add_cyl(bm_hub, (0.53, SHAFT_Y, SHAFT_Z), 0.14, 0.14, 0.14, segs=18, rot_euler=(0.0, math.pi * 0.5, 0.0))
    bake_objs.append(create_mesh_obj("BT_RotorHub", bm_hub, mat_rotor_hub, smooth=True))

    # =========================================================================
    # 8. UNBAKED LED, 5-SEGMENT FUEL BAR, WARNING DECAL & FRONT BINDING POSTS
    # =========================================================================
    bm_led = bmesh.new()
    add_cyl(bm_led, (0.33, -1.380, 0.78), 0.026, 0.026, 0.024, segs=16, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    create_mesh_obj("BT_StatusLed", bm_led, mat_led, smooth=True)

    for idx in range(5):
        bm_seg = bmesh.new()
        bx = 0.23 - idx * 0.068  # left-to-right in Unity (-X -> +X)
        add_box(bm_seg, (bx, -1.379, 0.78), (0.048, 0.016, 0.056))
        create_mesh_obj(f"BT_FuelBar_{idx}", bm_seg, mat_fuelbar, smooth=False)

    # Binding posts: Blender (+0.12, -1.42, 0.28) -> Unity (-0.12, 0.28, +1.42)
    bm_red = bmesh.new()
    add_cyl(bm_red, (0.12, -1.40, 0.28), 0.028, 0.028, 0.056, segs=16, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    create_mesh_obj("BT_RedTerminal", bm_red, mat_red, smooth=True)

    bm_blue = bmesh.new()
    add_cyl(bm_blue, (-0.12, -1.40, 0.28), 0.028, 0.028, 0.056, segs=16, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    create_mesh_obj("BT_BlueTerminal", bm_blue, mat_blue, smooth=True)

    # Hot exhaust warning plate on combustor side
    bm_warn = bmesh.new()
    add_box(bm_warn, (0.08, SHAFT_Y - 0.45, SHAFT_Z), (0.24, 0.012, 0.16))
    create_mesh_obj("BT_WarningHot", bm_warn, mat_warn, smooth=False)

    # =========================================================================
    # 9. BAKE CONTACT AO & EXPORT OBJ + BLEND
    # =========================================================================
    source_mats = [
        mat_iron, mat_steel, mat_hull, mat_copper, mat_brass,
        mat_dark, mat_hazard, mat_biopipe, mat_ceramic,
        mat_rotor, mat_rotor_hub,
    ]
    bake_ao_map(bake_objs, source_mats, "biofuel_turbine_ao.png")

    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT_DIR, "biofuel_turbine.blend"))
    bpy.ops.wm.obj_export(
        filepath=os.path.join(OUT_DIR, "biofuel_turbine.obj"),
        export_selected_objects=False,
        export_materials=True,
        export_uv=True,
        export_normals=True,
        export_triangulated_mesh=True,
        forward_axis='NEGATIVE_Z',
        up_axis='Y',
    )
    print("[BiofuelTurbine] Exported ultra-detailed 3x2 biofuel_turbine.blend & biofuel_turbine.obj successfully.")


if __name__ == "__main__":
    build_biofuel_turbine()
