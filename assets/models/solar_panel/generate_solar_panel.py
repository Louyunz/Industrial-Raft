import bpy
import bmesh
import math
import os
import time
from mathutils import Vector, Matrix, Euler

OUT_DIR = r"C:\Users\77578\.gemini\antigravity\scratch\Industrial Raft\assets\models\solar_panel"
os.makedirs(OUT_DIR, exist_ok=True)
BAKE_RES = 1024

# Pivot heights (Blender Z = Unity Y)
YAW_PIVOT_Z = 1.50
TILT_PIVOT_Z = 1.96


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
    ao.inputs["Distance"].default_value = 0.35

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
        z_map.inputs["From Max"].default_value = 0.65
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


def add_cyl(bm, center, r1, r2, height, segs=18, rot_euler=(0.0, 0.0, 0.0)):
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

    print(f"[SolarPanel] Baked {ao_filename} in {time.time() - t0:.1f}s")


def build_solar_panel():
    clear_scene()

    # Static base materials (world AO + ground contact darkening)
    mat_iron = make_bake_mat("Mat_CastIron", (0.20, 0.22, 0.25), metallic=0.74, roughness=0.50, only_local=False, z_ground_ao=True)
    mat_steel = make_bake_mat("Mat_WeatheredSteel", (0.60, 0.64, 0.69), metallic=0.84, roughness=0.34, only_local=False, z_ground_ao=True)
    mat_dark = make_bake_mat("Mat_DarkPanel", (0.13, 0.15, 0.18), metallic=0.36, roughness=0.52, only_local=False, z_ground_ao=True)
    mat_copper = make_bake_mat("Mat_CopperCoil", (0.82, 0.45, 0.20), metallic=0.88, roughness=0.28, only_local=False, z_ground_ao=True)
    mat_hazard = make_bake_mat("Mat_HazardYellow", (0.90, 0.68, 0.14), metallic=0.14, roughness=0.46, only_local=False, z_ground_ao=True)

    # Moving tracker materials (only_local=True so rotation/tilt never carries baked static shadows)
    mat_iron_dyn = make_bake_mat("Mat_CastIron_Dyn", (0.20, 0.22, 0.25), metallic=0.74, roughness=0.50, only_local=True, z_ground_ao=False)
    mat_steel_dyn = make_bake_mat("Mat_WeatheredSteel_Dyn", (0.64, 0.68, 0.72), metallic=0.86, roughness=0.32, only_local=True, z_ground_ao=False)
    mat_copper_dyn = make_bake_mat("Mat_CopperCoil_Dyn", (0.82, 0.45, 0.20), metallic=0.88, roughness=0.28, only_local=True, z_ground_ao=False)
    mat_pv = make_bake_mat("Mat_PvCell", (0.05, 0.13, 0.29), metallic=0.44, roughness=0.12, only_local=True, z_ground_ao=False)
    mat_bus = make_bake_mat("Mat_SilverBusbar", (0.85, 0.89, 0.93), metallic=0.92, roughness=0.18, only_local=True, z_ground_ao=False)

    # Unbaked emissive / accent materials
    mat_led = make_simple_mat("Mat_StatusLed", (0.18, 0.96, 0.44), metallic=0.08, roughness=0.14, emission=(0.18, 0.96, 0.44), emission_strength=3.5)
    mat_bar = make_simple_mat("Mat_OutputBar", (0.14, 0.16, 0.20), metallic=0.10, roughness=0.24)
    mat_red = make_simple_mat("Mat_RedTerminal", (0.86, 0.18, 0.15), metallic=0.40, roughness=0.38)
    mat_blue = make_simple_mat("Mat_BlueTerminal", (0.16, 0.44, 0.88), metallic=0.40, roughness=0.38)
    mat_optic = make_simple_mat("Mat_SunOptic", (0.10, 0.62, 0.88), metallic=0.20, roughness=0.08, emission=(0.08, 0.48, 0.72), emission_strength=1.2)

    bake_objs = []

    # =========================================================================
    # 1. STATIC 3x2 DECK FOUNDATION FRAME (4.20m x 2.70m inside 4.50m x 3.00m)
    # =========================================================================
    bm_base = bmesh.new()
    # Perimeter I-beam style girders (bottom flange + web + top flange)
    for sy in (-1.22, 1.22):
        add_box(bm_base, (0.0, sy, 0.025), (4.06, 0.16, 0.03))
        add_box(bm_base, (0.0, sy, 0.065), (4.02, 0.06, 0.06))
        add_box(bm_base, (0.0, sy, 0.100), (4.06, 0.15, 0.025))
    for sx in (-1.96, 1.96):
        add_box(bm_base, (sx, 0.0, 0.025), (0.16, 2.56, 0.03))
        add_box(bm_base, (sx, 0.0, 0.065), (0.06, 2.52, 0.06))
        add_box(bm_base, (sx, 0.0, 0.100), (0.15, 2.56, 0.025))

    # Central heavy cruciform cross-beams supporting the pedestal
    add_box(bm_base, (0.0, 0.0, 0.060), (3.92, 0.24, 0.10))
    add_box(bm_base, (0.0, 0.0, 0.060), (0.24, 2.44, 0.10))

    # Diagonal structural corner braces
    for sx in (-1.0, 1.0):
        for sy in (-1.0, 1.0):
            add_strut(bm_base, (sx * 0.42, sy * 0.28, 0.065), (sx * 1.84, sy * 1.12, 0.065), 0.11, 0.08)

    # Central octagonal mounting plinth
    add_cyl(bm_base, (0.0, 0.0, 0.085), 0.62, 0.56, 0.13, segs=8)

    # 8 deck anchor footplates + 32 hex anchor bolts
    foot_coords = [
        (-1.96, -1.22), (0.0, -1.22), (1.96, -1.22),
        (-1.96, 0.0),                 (1.96, 0.0),
        (-1.96, 1.22),  (0.0, 1.22),  (1.96, 1.22),
    ]
    for fx, fy in foot_coords:
        add_box(bm_base, (fx, fy, 0.014), (0.26, 0.26, 0.028))
        for bx in (-0.085, 0.085):
            for by in (-0.085, 0.085):
                add_cyl(bm_base, (fx + bx, fy + by, 0.036), 0.018, 0.018, 0.022, segs=6)

    # Armored cable tray conduit from pedestal to front inverter cabinet
    add_box(bm_base, (0.0, -0.78, 0.115), (0.16, 0.72, 0.045))
    for cy in (-0.54, -0.74, -0.94):
        add_box(bm_base, (0.0, cy, 0.140), (0.20, 0.035, 0.020))

    bake_objs.append(create_mesh_obj("SP_BaseFrame", bm_base, mat_iron, smooth=False, bevel_width=0.004))

    # Yellow marine safety corner bumpers & pedestal hazard collar
    bm_haz = bmesh.new()
    for sx in (-1.0, 1.0):
        for sy in (-1.0, 1.0):
            add_box(bm_haz, (sx * 2.02, sy * 1.28, 0.070), (0.22, 0.10, 0.12))
            add_box(bm_haz, (sx * 2.06, sy * 1.22, 0.070), (0.10, 0.22, 0.12))
    add_cyl(bm_haz, (0.0, 0.0, 0.155), 0.52, 0.50, 0.032, segs=16)
    bake_objs.append(create_mesh_obj("SP_HazardBumpers", bm_haz, mat_hazard, smooth=False, bevel_width=0.004))

    # =========================================================================
    # 2. STATIC CENTRAL PEDESTAL TOWER & SLEW-BEARING RING (Z = 0.14 .. 1.50)
    # =========================================================================
    bm_ped = bmesh.new()
    # Main tapered tubular mast
    add_cyl(bm_ped, (0.0, 0.0, 0.76), 0.31, 0.24, 1.24, segs=20)
    # Mid-height reinforcement collar
    add_cyl(bm_ped, (0.0, 0.0, 0.74), 0.295, 0.295, 0.07, segs=20)
    # 8 radial structural gusset fins at base of mast
    for i in range(8):
        ang = i * (math.pi / 4.0)
        ca, sa = math.cos(ang), math.sin(ang)
        add_box(bm_ped, (ca * 0.36, sa * 0.36, 0.34), (0.24, 0.042, 0.40), rot_euler=(0.0, 0.0, ang))
    # Pedestal bolted inspection hatch on front (-Y)
    add_box(bm_ped, (0.0, -0.275, 0.56), (0.22, 0.045, 0.30))
    for bx in (-0.08, 0.08):
        for bz in (0.44, 0.68):
            add_cyl(bm_ped, (bx, -0.302, bz), 0.011, 0.011, 0.018, segs=6, rot_euler=(math.pi * 0.5, 0.0, 0.0))

    # Upper pedestal flange & geared slew-bearing ring (Z = 1.38 .. 1.50)
    add_cyl(bm_ped, (0.0, 0.0, 1.38), 0.34, 0.34, 0.05, segs=24)
    add_cyl(bm_ped, (0.0, 0.0, 1.45), 0.31, 0.31, 0.10, segs=24)
    # Slew gear teeth detail around perimeter
    for ti in range(24):
        ang = ti * (2.0 * math.pi / 24.0)
        add_box(bm_ped, (math.cos(ang) * 0.32, math.sin(ang) * 0.32, 1.45), (0.032, 0.026, 0.075), rot_euler=(0.0, 0.0, ang))

    bake_objs.append(create_mesh_obj("SP_PedestalTower", bm_ped, mat_steel, smooth=True, bevel_width=0.002))

    # =========================================================================
    # 3. FRONT MPPT INVERTER / COMBINER CABINET (Blender -Y = Unity +Z Front)
    # =========================================================================
    bm_cab = bmesh.new()
    # Main NEMA-4X weatherproof enclosure
    add_box(bm_cab, (0.0, -1.19, 0.42), (0.76, 0.30, 0.60))
    # Sloped top rain hood visor
    add_box(bm_cab, (0.0, -1.21, 0.735), (0.82, 0.36, 0.035), rot_euler=(math.radians(8.0), 0.0, 0.0))
    # Recessed front door panel trim & handle
    add_box(bm_cab, (0.0, -1.345, 0.42), (0.68, 0.022, 0.52))
    add_box(bm_cab, (-0.28, -1.365, 0.40), (0.030, 0.035, 0.12))  # door latch
    # Instrument bezel frame around LED + 5-bar output display
    add_box(bm_cab, (0.0, -1.356, 0.56), (0.62, 0.018, 0.12))
    # Rotary isolator switch housing on lower-left front
    add_cyl(bm_cab, (0.24, -1.362, 0.30), 0.048, 0.048, 0.028, segs=16, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    add_box(bm_cab, (0.24, -1.380, 0.30), (0.068, 0.022, 0.022))
    # Mounting legs connecting cabinet to front girder
    for sx in (-0.30, 0.30):
        add_box(bm_cab, (sx, -1.19, 0.11), (0.08, 0.24, 0.06))
    bake_objs.append(create_mesh_obj("SP_InverterCabinet", bm_cab, mat_dark, smooth=False, bevel_width=0.004))

    # Copper heatsink cooling fins & conduit glands
    bm_cop = bmesh.new()
    for fi in range(8):
        fz = 0.20 + fi * 0.060
        add_box(bm_cop, (-0.40, -1.19, fz), (0.045, 0.24, 0.016))
        add_box(bm_cop, (0.40, -1.19, fz), (0.045, 0.24, 0.016))
    # Armored copper cable conduit pipes entering rear of cabinet
    for sx in (-0.045, 0.045):
        add_cyl_between(bm_cop, (sx, -0.32, 0.145), (sx, -1.05, 0.145), 0.022, 0.022, segs=12)
        add_cyl(bm_cop, (sx, -1.04, 0.145), 0.030, 0.030, 0.04, segs=12, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    bake_objs.append(create_mesh_obj("SP_HeatsinkFins", bm_cop, mat_copper, smooth=False))

    # =========================================================================
    # 4. UNBAKED FRONT LED, 5-SEGMENT OUTPUT BAR & RED/BLUE BINDING POSTS
    # =========================================================================
    bm_led = bmesh.new()
    add_cyl(bm_led, (0.23, -1.368, 0.56), 0.024, 0.024, 0.022, segs=16, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    create_mesh_obj("SP_StatusLed", bm_led, mat_led, smooth=True)

    for idx in range(5):
        bm_seg = bmesh.new()
        bx = 0.12 - idx * 0.072  # left-to-right in Unity (-X -> +X)
        add_box(bm_seg, (bx, -1.367, 0.56), (0.052, 0.016, 0.044))
        create_mesh_obj(f"SP_OutBar_{idx}", bm_seg, mat_bar, smooth=False)

    # Binding posts: Blender (+0.10, -1.38, 0.28) -> Unity (-0.10, 0.28, +1.38)
    bm_red = bmesh.new()
    add_cyl(bm_red, (0.10, -1.380, 0.28), 0.026, 0.026, 0.052, segs=16, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    create_mesh_obj("SP_RedTerminal", bm_red, mat_red, smooth=True)

    bm_blue = bmesh.new()
    add_cyl(bm_blue, (-0.10, -1.380, 0.28), 0.026, 0.026, 0.052, segs=16, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    create_mesh_obj("SP_BlueTerminal", bm_blue, mat_blue, smooth=True)

    # =========================================================================
    # 5. AZIMUTH ROTATING HEAD / SLEW YOKE (YawPivot at Z = 1.50)
    # =========================================================================
    bm_yoke = bmesh.new()
    # Heavy rotating turntable plate
    add_cyl(bm_yoke, (0.0, 0.0, YAW_PIVOT_Z + 0.04), 0.34, 0.33, 0.08, segs=24)
    # Horizontal yoke bridge beam
    add_box(bm_yoke, (0.0, 0.0, YAW_PIVOT_Z + 0.13), (1.16, 0.28, 0.12))
    # Twin heavy angled U-yoke arms rising to TiltPivot (Z = 1.96)
    for sx in (-0.52, 0.52):
        add_box(bm_yoke, (sx, 0.0, YAW_PIVOT_Z + 0.30), (0.12, 0.24, 0.34))
        # Upper trunnion bearing ring housing (axis along X)
        add_cyl(bm_yoke, (sx, 0.0, TILT_PIVOT_Z), 0.125, 0.125, 0.15, segs=20, rot_euler=(0.0, math.pi * 0.5, 0.0))
        # Structural inner gusset
        add_strut(bm_yoke, (sx * 0.55, 0.0, YAW_PIVOT_Z + 0.16), (sx * 0.92, 0.0, YAW_PIVOT_Z + 0.36), 0.08, 0.14)
    bake_objs.append(create_mesh_obj("SP_YawYoke", bm_yoke, mat_steel_dyn, smooth=True, bevel_width=0.002))

    bm_yaw_hw = bmesh.new()
    # Azimuth worm-gear drive motor & finned housing
    add_cyl(bm_yaw_hw, (0.34, 0.18, YAW_PIVOT_Z + 0.06), 0.085, 0.085, 0.26, segs=16, rot_euler=(0.0, math.pi * 0.5, 0.0))
    add_box(bm_yaw_hw, (0.20, 0.18, YAW_PIVOT_Z + 0.05), (0.14, 0.14, 0.16))
    # Central rotary slip-ring drum
    add_cyl(bm_yaw_hw, (0.0, 0.0, YAW_PIVOT_Z + 0.24), 0.13, 0.12, 0.16, segs=18)
    # Twin hydraulic elevation actuator housings mounted on front/rear yoke ears
    for sx in (-0.36, 0.36):
        add_cyl_between(bm_yaw_hw, (sx, -0.14, YAW_PIVOT_Z + 0.16), (sx, -0.30, TILT_PIVOT_Z - 0.04), 0.046, 0.042, segs=14)
        add_cyl_between(bm_yaw_hw, (sx, 0.14, YAW_PIVOT_Z + 0.16), (sx, 0.30, TILT_PIVOT_Z - 0.04), 0.046, 0.042, segs=14)
    # Trunnion end caps
    for sx in (-0.61, 0.61):
        add_cyl(bm_yaw_hw, (sx, 0.0, TILT_PIVOT_Z), 0.075, 0.068, 0.05, segs=16, rot_euler=(0.0, math.pi * 0.5, 0.0))
    bake_objs.append(create_mesh_obj("SP_YawDriveHardware", bm_yaw_hw, mat_iron_dyn, smooth=True))

    bm_yaw_cop = bmesh.new()
    # Copper flexible jumper loops & hydraulic collars
    for sx in (-0.36, 0.36):
        add_cyl_between(bm_yaw_cop, (sx, -0.28, TILT_PIVOT_Z - 0.06), (sx, -0.34, TILT_PIVOT_Z + 0.03), 0.026, 0.026, segs=12)
        add_cyl_between(bm_yaw_cop, (sx, 0.28, TILT_PIVOT_Z - 0.06), (sx, 0.34, TILT_PIVOT_Z + 0.03), 0.026, 0.026, segs=12)
    add_cyl(bm_yaw_cop, (0.0, 0.0, YAW_PIVOT_Z + 0.24), 0.136, 0.136, 0.035, segs=18)
    bake_objs.append(create_mesh_obj("SP_YawCopperCoil", bm_yaw_cop, mat_copper_dyn, smooth=True))

    # =========================================================================
    # 6. ELEVATION TILTING 3x2 SOLAR ARRAY WING (TiltPivot at Z = 1.96, flat 0 deg)
    #    Wing dimensions: 3.96m wide (X) x 2.44m deep (Y), 6x3 = 18 PV modules
    # =========================================================================
    wing_w = 3.96
    wing_d = 2.44
    frame_z = TILT_PIVOT_Z + 0.15  # 2.11m

    # 6A. Heavy underside torque tube & space-frame purlin truss
    bm_truss = bmesh.new()
    # Main horizontal torque tube (along X)
    add_cyl(bm_truss, (0.0, 0.0, TILT_PIVOT_Z), 0.068, 0.068, 3.74, segs=18, rot_euler=(0.0, math.pi * 0.5, 0.0))
    # 5 longitudinal purlin ribs (along Y) + saddle clamps to torque tube
    purlin_xs = (-1.72, -0.86, 0.0, 0.86, 1.72)
    for px in purlin_xs:
        add_box(bm_truss, (px, 0.0, TILT_PIVOT_Z + 0.085), (0.065, 2.28, 0.060))
        add_box(bm_truss, (px, 0.0, TILT_PIVOT_Z + 0.030), (0.11, 0.15, 0.11))
        # Angled V-struts bracing outer edges of purlin to torque tube
        if abs(px) < 1.8:
            add_strut(bm_truss, (px, -0.05, TILT_PIVOT_Z - 0.02), (px, -0.78, TILT_PIVOT_Z + 0.08), 0.036, 0.036)
            add_strut(bm_truss, (px, 0.05, TILT_PIVOT_Z - 0.02), (px, 0.78, TILT_PIVOT_Z + 0.08), 0.036, 0.036)
    # 3 transverse sub-rails (along X)
    for py in (-0.92, 0.0, 0.92):
        add_box(bm_truss, (0.0, py, TILT_PIVOT_Z + 0.112), (3.82, 0.050, 0.036))
    # Underside DC combiner junction boxes
    for jx in (-0.98, 0.98):
        add_box(bm_truss, (jx, 0.34, TILT_PIVOT_Z + 0.075), (0.26, 0.22, 0.085))
    # Backsheet substrate plate
    add_box(bm_truss, (0.0, 0.0, frame_z - 0.022), (wing_w - 0.06, wing_d - 0.06, 0.016))
    wing_truss_obj = create_mesh_obj("SP_WingTruss", bm_truss, mat_iron_dyn, smooth=False, bevel_width=0.002)
    bake_objs.append(wing_truss_obj)

    # 6B. Anodized Aluminum Perimeter Frame, 6x3 Module Dividers, Clamps & Optical Sun Sensor Housing
    bm_wframe = bmesh.new()
    ft = 0.056  # frame height
    # Outer perimeter beams
    add_box(bm_wframe, (0.0, -wing_d * 0.5 + 0.028, frame_z), (wing_w, 0.056, ft))
    add_box(bm_wframe, (0.0, wing_d * 0.5 - 0.028, frame_z), (wing_w, 0.056, ft))
    add_box(bm_wframe, (-wing_w * 0.5 + 0.028, 0.0, frame_z), (0.056, wing_d, ft))
    add_box(bm_wframe, (wing_w * 0.5 - 0.028, 0.0, frame_z), (0.056, wing_d, ft))

    # Corner reinforcement brackets
    for sx in (-1.0, 1.0):
        for sy in (-1.0, 1.0):
            add_box(bm_wframe, (sx * (wing_w * 0.5 - 0.06), sy * (wing_d * 0.5 - 0.06), frame_z + 0.004), (0.14, 0.14, ft + 0.008))

    # 5 vertical mullion dividers (creating 6 columns) & 2 horizontal transoms (creating 3 rows)
    cols = 6
    rows = 3
    inner_w = wing_w - 0.112
    inner_d = wing_d - 0.112
    cell_w = inner_w / cols
    cell_d = inner_d / rows

    for c in range(1, cols):
        mx = -inner_w * 0.5 + c * cell_w
        add_box(bm_wframe, (mx, 0.0, frame_z + 0.002), (0.032, inner_d, ft - 0.004))
        # Mid-clamp fastener blocks along seams
        for cy in (-0.82, 0.0, 0.82):
            add_box(bm_wframe, (mx, cy, frame_z + 0.031), (0.052, 0.038, 0.012))

    for r in range(1, rows):
        my = -inner_d * 0.5 + r * cell_d
        add_box(bm_wframe, (0.0, my, frame_z + 0.002), (inner_w, 0.032, ft - 0.004))

    # Optical Sun-Tracking Sensor Housing mounted at front-center rim (-Y edge)
    add_box(bm_wframe, (0.0, -wing_d * 0.5 - 0.045, frame_z + 0.010), (0.12, 0.09, 0.05))
    add_cyl(bm_wframe, (0.0, -wing_d * 0.5 - 0.055, frame_z + 0.052), 0.044, 0.038, 0.048, segs=16)

    wing_frame_obj = create_mesh_obj("SP_WingFrame", bm_wframe, mat_steel_dyn, smooth=False, bevel_width=0.002)
    bake_objs.append(wing_frame_obj)

    # 6C. 18 Recessed Monocrystalline Silicon PV Cell Modules
    bm_pv = bmesh.new()
    for c in range(cols):
        cx = -inner_w * 0.5 + (c + 0.5) * cell_w
        for r in range(rows):
            cy = -inner_d * 0.5 + (r + 0.5) * cell_d
            add_box(bm_pv, (cx, cy, frame_z + 0.010), (cell_w - 0.034, cell_d - 0.034, 0.018))
    wing_pv_obj = create_mesh_obj("SP_WingPvCells", bm_pv, mat_pv, smooth=False)
    bake_objs.append(wing_pv_obj)

    # 6D. Fine Silver Busbars & Cell Wafer Seams across all 18 Modules
    bm_bus = bmesh.new()
    for c in range(cols):
        cx = -inner_w * 0.5 + (c + 0.5) * cell_w
        mod_w = cell_w - 0.038
        for r in range(rows):
            cy = -inner_d * 0.5 + (r + 0.5) * cell_d
            mod_d = cell_d - 0.038
            # 3 vertical busbars per module
            for bi in (-1, 0, 1):
                bx = cx + bi * (mod_w * 0.28)
                add_box(bm_bus, (bx, cy, frame_z + 0.021), (0.007, mod_d, 0.004))
            # 3 horizontal wafer seams per module
            for wi in (-1, 0, 1):
                wy = cy + wi * (mod_d * 0.25)
                add_box(bm_bus, (cx, wy, frame_z + 0.021), (mod_w, 0.007, 0.004))
    wing_bus_obj = create_mesh_obj("SP_WingBusbars", bm_bus, mat_bus, smooth=False)
    bake_objs.append(wing_bus_obj)

    # 6E. Unbaked Optical Sun-Sensor Dome (child of TiltPivot at runtime)
    bm_opt = bmesh.new()
    add_cyl(bm_opt, (0.0, -wing_d * 0.5 - 0.055, frame_z + 0.082), 0.030, 0.022, 0.024, segs=16)
    wing_opt_obj = create_mesh_obj("SP_WingSunSensor", bm_opt, mat_optic, smooth=True)

    # =========================================================================
    # 7. BAKE CONTACT AO & EXPORT OBJ (FLAT REST POSE FOR RUNTIME PIVOTS)
    # =========================================================================
    source_mats = [
        mat_iron, mat_steel, mat_dark, mat_copper, mat_hazard,
        mat_iron_dyn, mat_steel_dyn, mat_copper_dyn, mat_pv, mat_bus,
    ]
    bake_ao_map(bake_objs, source_mats, "solar_panel_ao.png")

    bpy.ops.wm.obj_export(
        filepath=os.path.join(OUT_DIR, "solar_panel.obj"),
        export_selected_objects=False,
        export_materials=True,
        export_uv=True,
        export_normals=True,
        export_triangulated_mesh=True,
        forward_axis='NEGATIVE_Z',
        up_axis='Y',
    )

    # Tilt wing parts by 24 deg around TiltPivot (0, 0, TILT_PIVOT_Z) for dramatic 3D icon preview in .blend
    wing_objs = [wing_truss_obj, wing_frame_obj, wing_pv_obj, wing_bus_obj, wing_opt_obj]
    pivot = Vector((0.0, 0.0, TILT_PIVOT_Z))
    rot_m = Matrix.Translation(pivot) @ Euler((math.radians(24.0), 0.0, 0.0), 'XYZ').to_matrix().to_4x4() @ Matrix.Translation(-pivot)
    for wo in wing_objs:
        wo.matrix_world = rot_m @ wo.matrix_world

    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT_DIR, "solar_panel.blend"))
    print("[SolarPanel] Exported 3x2 dual-axis solar_panel.obj & solar_panel.blend successfully.")


if __name__ == "__main__":
    build_solar_panel()
