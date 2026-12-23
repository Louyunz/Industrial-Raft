import os
import math
import bpy
import bmesh
from mathutils import Vector, Euler

OUT_DIR = r"C:\Users\77578\.gemini\antigravity\scratch\Industrial Raft\assets\models\electric_tools"
os.makedirs(OUT_DIR, exist_ok=True)


def clear_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def make_mat(name, base_color, metallic=0.1, roughness=0.45, emission=None, emission_strength=0.0):
    if name in bpy.data.materials:
        return bpy.data.materials[name]
    mat = bpy.data.materials.new(name=name)
    mat.use_nodes = True
    bsdf = next((n for n in mat.node_tree.nodes if n.type == "BSDF_PRINCIPLED"), None)
    if bsdf:
        bsdf.inputs["Base Color"].default_value = (*base_color, 1.0)
        bsdf.inputs["Metallic"].default_value = metallic
        bsdf.inputs["Roughness"].default_value = roughness
        if emission is not None and emission_strength > 0.0:
            if "Emission Color" in bsdf.inputs:
                bsdf.inputs["Emission Color"].default_value = (*emission, 1.0)
            if "Emission Strength" in bsdf.inputs:
                bsdf.inputs["Emission Strength"].default_value = emission_strength
    return mat


def get_materials():
    return {
        "housing_red":  make_mat("Mat_HousingRed",  (0.76, 0.14, 0.11), metallic=0.12, roughness=0.38),
        "housing_teal": make_mat("Mat_HousingTeal", (0.11, 0.42, 0.48), metallic=0.22, roughness=0.40),
        "grip_dark":    make_mat("Mat_GripDark",    (0.11, 0.12, 0.14), metallic=0.05, roughness=0.72),
        "steel":        make_mat("Mat_Steel",       (0.66, 0.70, 0.74), metallic=0.88, roughness=0.28),
        "dark_metal":   make_mat("Mat_DarkMetal",   (0.24, 0.27, 0.30), metallic=0.80, roughness=0.38),
        "copper":       make_mat("Mat_Copper",      (0.80, 0.44, 0.20), metallic=0.90, roughness=0.26),
        "brass":        make_mat("Mat_Brass",       (0.82, 0.65, 0.24), metallic=0.88, roughness=0.30),
        "led_cyan":     make_mat("Mat_LedCyan",     (0.12, 0.94, 1.00), metallic=0.0,  roughness=0.15,
                                 emission=(0.12, 0.94, 1.00), emission_strength=4.5),
    }


def add_box(col, name, loc, size, rot=(0, 0, 0), mat=None, bevel=0.0):
    mesh = bpy.data.meshes.new(name + "_Mesh")
    obj = bpy.data.objects.new(name, mesh)
    col.objects.link(obj)
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.scale(bm, vec=Vector(size), verts=bm.verts)
    if bevel > 0.0:
        bmesh.ops.bevel(bm, geom=bm.edges[:], offset=bevel, segments=2, affect='EDGES', clamp_overlap=True)
    bm.to_mesh(mesh)
    bm.free()
    obj.location = Vector(loc)
    obj.rotation_euler = Euler(rot, 'XYZ')
    if mat:
        obj.data.materials.append(mat)
    return obj


def add_cyl(col, name, loc, radius, depth, rot=(0, 0, 0), segs=16, mat=None, r_top=None):
    mesh = bpy.data.meshes.new(name + "_Mesh")
    obj = bpy.data.objects.new(name, mesh)
    col.objects.link(obj)
    bm = bmesh.new()
    r2 = radius if r_top is None else r_top
    bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=segs, radius1=radius, radius2=r2, depth=depth)
    bm.to_mesh(mesh)
    bm.free()
    obj.location = Vector(loc)
    obj.rotation_euler = Euler(rot, 'XYZ')
    if mat:
        obj.data.materials.append(mat)
    return obj


def add_tube_segment(col, name, p0, p1, radius, segs=10, mat=None):
    v0, v1 = Vector(p0), Vector(p1)
    diff = v1 - v0
    length = diff.length
    if length < 1e-5:
        return None
    mid = (v0 + v1) * 0.5
    quat = diff.normalized().to_track_quat('Z', 'Y')
    obj = add_cyl(col, name, mid, radius, length, segs=segs, mat=mat)
    obj.rotation_euler = quat.to_euler('XYZ')
    return obj


def export_collection_obj(col, filepath):
    bpy.ops.object.select_all(action='DESELECT')
    for obj in col.objects:
        if obj.type == 'MESH':
            obj.select_set(True)
    bpy.ops.wm.obj_export(
        filepath=filepath,
        export_selected_objects=True,
        export_materials=True,
        export_triangulated_mesh=True,
        forward_axis='NEGATIVE_Z',
        up_axis='Y',
    )
    tris = sum(len(o.data.polygons) for o in col.objects if o.type == 'MESH')
    print(f"[BlenderTools] Exported {os.path.basename(filepath)} ({len(col.objects)} parts, ~{tris} polys)")


# 1. 电动高频刀 (Prototype: Bubba Lithium-Ion Cordless Electric Fillet Knife)
def build_electric_knife(mats):
    col = bpy.data.collections.new("ElectricKnife")
    bpy.context.scene.collection.children.link(col)

    add_box(col, "Knife_GripMain", (0, -0.02, 0.00), (0.044, 0.16, 0.056), rot=(0.06, 0, 0), mat=mats["housing_red"], bevel=0.010)
    add_box(col, "Knife_MotorNose", (0, 0.08, 0.004), (0.048, 0.09, 0.062), rot=(-0.05, 0, 0), mat=mats["housing_red"], bevel=0.010)
    for i in range(4):
        yy = -0.07 + i * 0.032
        add_box(col, f"Knife_GripBand_{i}", (0, yy, -0.002), (0.047, 0.014, 0.059), mat=mats["grip_dark"], bevel=0.003)

    add_box(col, "Knife_BatteryPack", (0, -0.125, -0.014), (0.050, 0.072, 0.068), rot=(0.12, 0, 0), mat=mats["grip_dark"], bevel=0.006)
    add_box(col, "Knife_BatteryLatch", (0, -0.160, -0.018), (0.036, 0.010, 0.026), mat=mats["dark_metal"], bevel=0.002)
    add_box(col, "Knife_LedStrip", (0, -0.115, 0.022), (0.032, 0.028, 0.006), mat=mats["led_cyan"])

    for side in (-1, 1):
        for k in range(4):
            add_box(col, f"Knife_Vent_{side}_{k}", (side * 0.024, 0.045 + k * 0.012, 0.012), (0.004, 0.005, 0.022), mat=mats["grip_dark"])

    add_box(col, "Knife_Trigger", (0, 0.058, -0.038), (0.016, 0.024, 0.026), rot=(0.25, 0, 0), mat=mats["grip_dark"], bevel=0.003)
    add_box(col, "Knife_GuardFront", (0, 0.095, -0.046), (0.024, 0.012, 0.042), rot=(-0.20, 0, 0), mat=mats["grip_dark"], bevel=0.002)
    add_box(col, "Knife_GuardBot", (0, 0.062, -0.062), (0.022, 0.072, 0.010), mat=mats["grip_dark"], bevel=0.002)
    add_box(col, "Knife_ThumbSwitch", (0, 0.095, 0.038), (0.022, 0.026, 0.012), rot=(-0.3, 0, 0), mat=mats["grip_dark"], bevel=0.002)

    add_cyl(col, "Knife_ChuckCollar", (0, 0.138, 0.006), 0.021, 0.034, rot=(math.pi / 2, 0, 0), segs=16, mat=mats["dark_metal"])
    add_cyl(col, "Knife_CopperCoil", (0, 0.156, 0.006), 0.018, 0.018, rot=(math.pi / 2, 0, 0), segs=16, mat=mats["copper"])

    add_box(col, "Knife_BladeSpine", (0, 0.290, 0.013), (0.006, 0.260, 0.010), mat=mats["steel"], bevel=0.001)
    add_box(col, "Knife_BladeBody", (0, 0.285, 0.003), (0.004, 0.255, 0.018), mat=mats["steel"])
    add_box(col, "Knife_BladeTip", (0, 0.422, 0.009), (0.0035, 0.042, 0.011), rot=(0.24, 0, 0), mat=mats["steel"])
    for ry in (0.178, 0.200):
        add_cyl(col, f"Knife_Rivet_{ry:.3f}", (0, ry, 0.006), 0.004, 0.008, rot=(0, math.pi / 2, 0), segs=10, mat=mats["brass"])
    for i in range(16):
        ty = 0.180 + i * 0.0145
        add_box(col, f"Knife_Tooth_{i}", (0, ty, -0.008), (0.003, 0.008, 0.008), rot=(math.pi / 4, 0, 0), mat=mats["steel"])

    return col


# 2. 电动链锯斧 (Prototype: Milwaukee M18 FUEL Hatchet Cordless Pruning Chainsaw)
def build_electric_axe(mats):
    col = bpy.data.collections.new("ElectricAxe")
    bpy.context.scene.collection.children.link(col)

    add_box(col, "Axe_Grip", (0, -0.05, 0.00), (0.046, 0.13, 0.050), rot=(0.18, 0, 0), mat=mats["grip_dark"], bevel=0.008)
    add_box(col, "Axe_RearHeel", (0, -0.125, -0.032), (0.068, 0.052, 0.095), mat=mats["housing_red"], bevel=0.008)
    add_box(col, "Axe_MainChassis", (0, 0.065, 0.018), (0.088, 0.145, 0.115), mat=mats["housing_red"], bevel=0.012)
    add_box(col, "Axe_TopCap", (0, 0.065, 0.085), (0.076, 0.105, 0.038), mat=mats["grip_dark"], bevel=0.008)

    add_box(col, "Axe_BatteryPack", (0, -0.075, -0.088), (0.078, 0.115, 0.062), mat=mats["grip_dark"], bevel=0.007)
    add_box(col, "Axe_BatteryRail", (0, -0.075, -0.055), (0.068, 0.105, 0.014), mat=mats["dark_metal"])
    add_box(col, "Axe_BatteryLed", (0, -0.133, -0.084), (0.042, 0.006, 0.012), mat=mats["led_cyan"])

    add_cyl(col, "Axe_MotorDrum", (-0.056, 0.065, 0.022), 0.044, 0.046, rot=(0, math.pi / 2, 0), segs=20, mat=mats["dark_metal"])
    add_cyl(col, "Axe_MotorCopperCore", (-0.078, 0.065, 0.022), 0.026, 0.010, rot=(0, math.pi / 2, 0), segs=16, mat=mats["copper"])
    add_box(col, "Axe_SprocketCover", (0.048, 0.085, 0.010), (0.022, 0.105, 0.082), mat=mats["dark_metal"], bevel=0.005)
    add_cyl(col, "Axe_BarNut", (0.060, 0.095, 0.010), 0.010, 0.012, rot=(0, math.pi / 2, 0), segs=6, mat=mats["steel"])
    add_cyl(col, "Axe_OilCap", (0.048, 0.020, 0.055), 0.014, 0.016, rot=(0, math.pi / 2, 0), segs=12, mat=mats["brass"])

    add_tube_segment(col, "Axe_GuardPost1", (0, 0.080, 0.095), (0, 0.125, 0.155), 0.011, segs=10, mat=mats["grip_dark"])
    add_tube_segment(col, "Axe_GuardTop",   (0, 0.125, 0.155), (0, 0.165, 0.130), 0.011, segs=10, mat=mats["grip_dark"])
    add_tube_segment(col, "Axe_GuardFront", (0, 0.165, 0.130), (0, 0.145, 0.050), 0.011, segs=10, mat=mats["grip_dark"])

    for sz in (-0.018, 0.006, 0.030):
        add_box(col, f"Axe_Spike_{sz:.3f}", (0.018, 0.145, sz), (0.008, 0.026, 0.012), rot=(0.45, 0, 0), mat=mats["steel"])

    bar_x = 0.022
    add_box(col, "Axe_GuideBar", (bar_x, 0.265, 0.010), (0.010, 0.255, 0.068), mat=mats["steel"], bevel=0.002)
    add_cyl(col, "Axe_GuideNose", (bar_x, 0.392, 0.010), 0.034, 0.010, rot=(0, math.pi / 2, 0), segs=18, mat=mats["steel"])
    add_cyl(col, "Axe_NoseSprocket", (bar_x, 0.392, 0.010), 0.014, 0.013, rot=(0, math.pi / 2, 0), segs=12, mat=mats["dark_metal"])
    add_box(col, "Axe_BarStripe", (bar_x, 0.265, 0.010), (0.012, 0.160, 0.014), mat=mats["housing_teal"])

    for i in range(9):
        ty = 0.155 + i * 0.028
        add_box(col, f"Axe_ToothTop_{i}", (bar_x, ty, 0.048), (0.014, 0.014, 0.012), rot=(0.35, 0, 0), mat=mats["dark_metal"])
        add_box(col, f"Axe_ToothBot_{i}", (bar_x, ty, -0.028), (0.014, 0.014, 0.012), rot=(-0.35, 0, 0), mat=mats["dark_metal"])
    for k in range(5):
        ang = -math.pi * 0.42 + k * (math.pi * 0.84 / 4.0)
        ny = 0.392 + 0.038 * math.cos(ang)
        nz = 0.010 + 0.038 * math.sin(ang)
        add_box(col, f"Axe_ToothNose_{k}", (bar_x, ny, nz), (0.014, 0.013, 0.013), rot=(ang, 0, 0), mat=mats["dark_metal"])

    return col


# 3. 电动震动铲 (Prototype: Makita / Bosch SDS-Max Cordless Breaker Clay Spade)
def build_electric_shovel(mats):
    col = bpy.data.collections.new("ElectricShovel")
    bpy.context.scene.collection.children.link(col)

    add_box(col, "Shovel_DHandleGrip", (0, -0.10, 0.00), (0.034, 0.034, 0.125), mat=mats["grip_dark"], bevel=0.006)
    add_box(col, "Shovel_DHandleTop",  (0, -0.04, 0.056), (0.036, 0.115, 0.028), mat=mats["housing_teal"], bevel=0.005)
    add_box(col, "Shovel_DHandleBot",  (0, -0.04, -0.056), (0.036, 0.115, 0.028), mat=mats["housing_teal"], bevel=0.005)
    add_box(col, "Shovel_Trigger",     (0, -0.072, 0.012), (0.016, 0.022, 0.042), mat=mats["housing_red"], bevel=0.002)

    add_box(col, "Shovel_BatteryPack", (0, -0.02, -0.105), (0.078, 0.108, 0.068), mat=mats["grip_dark"], bevel=0.007)
    add_box(col, "Shovel_BatteryLed",  (0, -0.075, -0.102), (0.042, 0.006, 0.012), mat=mats["led_cyan"])

    add_cyl(col, "Shovel_MotorBarrel", (0, 0.095, 0.00), 0.054, 0.185, rot=(math.pi / 2, 0, 0), segs=20, mat=mats["housing_teal"])
    add_cyl(col, "Shovel_GearHead",    (0, 0.215, 0.00), 0.048, 0.075, rot=(math.pi / 2, 0, 0), segs=18, mat=mats["steel"], r_top=0.036)
    for k in range(5):
        ry = 0.035 + k * 0.028
        add_cyl(col, f"Shovel_Rib_{k}", (0, ry, 0.00), 0.058, 0.010, rot=(math.pi / 2, 0, 0), segs=20, mat=mats["dark_metal"])

    add_cyl(col, "Shovel_SideClamp",  (0, 0.205, 0.00), 0.050, 0.028, rot=(math.pi / 2, 0, 0), segs=16, mat=mats["grip_dark"])
    add_cyl(col, "Shovel_SideHandle", (0.105, 0.205, 0.00), 0.018, 0.140, rot=(0, math.pi / 2, 0), segs=14, mat=mats["grip_dark"])
    add_cyl(col, "Shovel_SideCap",    (0.175, 0.205, 0.00), 0.020, 0.012, rot=(0, math.pi / 2, 0), segs=14, mat=mats["brass"])

    add_cyl(col, "Shovel_CopperCollar", (0, 0.262, 0.00), 0.036, 0.024, rot=(math.pi / 2, 0, 0), segs=16, mat=mats["copper"])
    add_cyl(col, "Shovel_SDSChuck",     (0, 0.300, 0.00), 0.030, 0.056, rot=(math.pi / 2, 0, 0), segs=16, mat=mats["dark_metal"], r_top=0.022)
    add_cyl(col, "Shovel_HexShaft",     (0, 0.460, 0.00), 0.015, 0.280, rot=(math.pi / 2, 0, 0), segs=6, mat=mats["steel"])

    add_box(col, "Shovel_SpadeBase",     (0, 0.650, 0.00), (0.135, 0.165, 0.012), mat=mats["steel"], bevel=0.003)
    add_box(col, "Shovel_SpadeTip",      (0, 0.742, 0.00), (0.122, 0.036, 0.008), mat=mats["steel"], bevel=0.002)
    add_cyl(col, "Shovel_SpadeSpine",    (0, 0.630, 0.008), 0.018, 0.135, rot=(math.pi / 2, 0, 0), segs=8, mat=mats["dark_metal"], r_top=0.005)
    add_box(col, "Shovel_SpadeShoulder", (0, 0.568, 0.004), (0.138, 0.016, 0.020), mat=mats["dark_metal"], bevel=0.002)

    return col


# 4. 电磁复合弓 (Prototype: Hoyt/Mathews CNC Compound Bow + Electromagnetic Rails)
def build_electric_bow(mats):
    col = bpy.data.collections.new("ElectricBow")
    bpy.context.scene.collection.children.link(col)

    add_box(col, "Bow_Grip", (0, 0.00, 0.00), (0.032, 0.044, 0.120), mat=mats["grip_dark"], bevel=0.007)
    add_tube_segment(col, "Bow_RiserUpper1", (0, 0.005, 0.055), (0, 0.042, 0.165), 0.016, segs=12, mat=mats["dark_metal"])
    add_tube_segment(col, "Bow_RiserUpper2", (0, 0.042, 0.165), (0, 0.012, 0.270), 0.015, segs=12, mat=mats["housing_teal"])
    add_tube_segment(col, "Bow_RiserLower1", (0, 0.005, -0.055), (0, 0.042, -0.165), 0.016, segs=12, mat=mats["dark_metal"])
    add_tube_segment(col, "Bow_RiserLower2", (0, 0.042, -0.165), (0, 0.012, -0.270), 0.015, segs=12, mat=mats["housing_teal"])
    add_tube_segment(col, "Bow_StrutUp", (0, 0.010, 0.085), (0, 0.015, 0.240), 0.008, segs=8, mat=mats["steel"])
    add_tube_segment(col, "Bow_StrutDn", (0, 0.010, -0.085), (0, 0.015, -0.240), 0.008, segs=8, mat=mats["steel"])

    add_box(col, "Bow_PocketUp", (0, 0.008, 0.272), (0.044, 0.052, 0.034), rot=(-0.22, 0, 0), mat=mats["brass"], bevel=0.004)
    add_box(col, "Bow_PocketDn", (0, 0.008, -0.272), (0.044, 0.052, 0.034), rot=(0.22, 0, 0), mat=mats["brass"], bevel=0.004)

    for side in (-1, 1):
        add_tube_segment(col, f"Bow_LimbUp_{side}", (side * 0.016, 0.002, 0.280), (side * 0.016, -0.165, 0.395), 0.009, segs=8, mat=mats["grip_dark"])
        add_tube_segment(col, f"Bow_LimbDn_{side}", (side * 0.016, 0.002, -0.280), (side * 0.016, -0.165, -0.395), 0.009, segs=8, mat=mats["grip_dark"])

    add_cyl(col, "Bow_CamUp", (0, -0.165, 0.395), 0.046, 0.014, rot=(0, math.pi / 2, 0), segs=18, mat=mats["housing_red"])
    add_cyl(col, "Bow_CamUpHub", (0, -0.165, 0.395), 0.018, 0.038, rot=(0, math.pi / 2, 0), segs=12, mat=mats["steel"])
    add_cyl(col, "Bow_CamDn", (0, -0.165, -0.395), 0.046, 0.014, rot=(0, math.pi / 2, 0), segs=18, mat=mats["housing_red"])
    add_cyl(col, "Bow_CamDnHub", (0, -0.165, -0.395), 0.018, 0.038, rot=(0, math.pi / 2, 0), segs=12, mat=mats["steel"])

    add_tube_segment(col, "Bow_String", (0, -0.205, 0.385), (0, -0.205, -0.385), 0.0028, segs=6, mat=mats["steel"])
    add_tube_segment(col, "Bow_Cable1", (0.010, -0.155, 0.375), (0.010, -0.145, -0.375), 0.0022, segs=6, mat=mats["dark_metal"])
    add_tube_segment(col, "Bow_Cable2", (-0.010, -0.145, 0.375), (-0.010, -0.155, -0.375), 0.0022, segs=6, mat=mats["dark_metal"])

    for side in (-1, 1):
        add_box(col, f"Bow_EMRail_{side}", (side * 0.022, 0.110, 0.068), (0.010, 0.145, 0.016), mat=mats["dark_metal"], bevel=0.002)
        for k in range(3):
            add_cyl(col, f"Bow_EMCoil_{side}_{k}", (side * 0.022, 0.068 + k * 0.042, 0.068), 0.012, 0.020, rot=(math.pi / 2, 0, 0), segs=12, mat=mats["copper"])
    add_box(col, "Bow_EMBridge", (0, 0.175, 0.068), (0.056, 0.016, 0.022), mat=mats["housing_teal"], bevel=0.002)
    add_box(col, "Bow_EMLed",    (0, 0.110, 0.080), (0.036, 0.085, 0.005), mat=mats["led_cyan"])

    add_cyl(col, "Bow_SightRing", (-0.036, 0.075, 0.125), 0.022, 0.026, rot=(math.pi / 2, 0, 0), segs=16, mat=mats["grip_dark"])
    add_tube_segment(col, "Bow_StabRod", (0, 0.035, -0.115), (0, 0.165, -0.115), 0.008, segs=10, mat=mats["steel"])
    add_cyl(col, "Bow_BatteryPod", (0, 0.145, -0.115), 0.022, 0.082, rot=(math.pi / 2, 0, 0), segs=16, mat=mats["grip_dark"])
    add_cyl(col, "Bow_BatteryCap", (0, 0.188, -0.115), 0.020, 0.010, rot=(math.pi / 2, 0, 0), segs=16, mat=mats["led_cyan"])

    return col


def render_showcase(cols):
    scene = bpy.context.scene
    scene.render.engine = 'BLENDER_EEVEE_NEXT' if 'BLENDER_EEVEE_NEXT' in bpy.types.RenderSettings.bl_rna.properties['engine'].enum_items else 'BLENDER_EEVEE'
    scene.render.resolution_x = 1600
    scene.render.resolution_y = 900
    scene.render.filepath = os.path.join(OUT_DIR, "preview_all_tools.png")

    world = bpy.data.worlds.new("StudioWorld")
    scene.world = world
    world.use_nodes = True
    bg = world.node_tree.nodes.get("Background")
    if bg:
        bg.inputs[0].default_value = (0.05, 0.07, 0.095, 1.0)
        bg.inputs[1].default_value = 0.8

    # Arrange 4 tools cleanly facing camera (-Y looking toward +Y)
    layout = [
        ("ElectricKnife",  Vector((-0.38, 0.0,  0.24)), Euler((0.0, 0.0, -math.pi / 2), 'XYZ'), 1.0),
        ("ElectricAxe",    Vector(( 0.24, 0.0,  0.24)), Euler((0.0, 0.0, -math.pi / 2), 'XYZ'), 1.0),
        ("ElectricShovel", Vector((-0.55, 0.0, -0.22)), Euler((0.0, 0.0, -math.pi / 2), 'XYZ'), 0.88),
        ("ElectricBow",    Vector(( 0.56, 0.0, -0.06)), Euler((0.0, 0.0, -math.pi / 2 + 0.25), 'XYZ'), 0.82),
    ]
    for name, off, rot, scl in layout:
        col = cols[name]
        parent = bpy.data.objects.new(name + "_DisplayRoot", None)
        bpy.context.scene.collection.objects.link(parent)
        parent.location = off
        parent.rotation_euler = rot
        parent.scale = Vector((scl, scl, scl))
        for obj in list(col.objects):
            obj.parent = parent

    cam_data = bpy.data.cameras.new("ShowcaseCam")
    cam_obj = bpy.data.objects.new("ShowcaseCam", cam_data)
    bpy.context.scene.collection.objects.link(cam_obj)
    cam_obj.location = Vector((0.05, -2.05, 0.04))
    cam_obj.rotation_euler = Euler((math.pi / 2, 0.0, 0.0), 'XYZ')
    cam_data.lens = 45
    scene.camera = cam_obj

    def add_light(name, ltype, loc, rot, energy, color=(1, 1, 1), size=2.0):
        ld = bpy.data.lights.new(name, type=ltype)
        ld.energy = energy
        ld.color = color
        if ltype == 'AREA':
            ld.size = size
        lo = bpy.data.objects.new(name, ld)
        bpy.context.scene.collection.objects.link(lo)
        lo.location = Vector(loc)
        lo.rotation_euler = Euler(rot, 'XYZ')

    add_light("KeyLight",  'AREA', (-1.4, -2.2,  1.8), (0.9, 0.0, -0.6), 260, (1.0, 0.96, 0.90), 2.2)
    add_light("FillLight", 'AREA', ( 1.8, -1.8,  0.6), (1.3, 0.0,  0.7), 140, (0.75, 0.88, 1.0), 2.5)
    add_light("RimLight",  'AREA', ( 0.0,  1.6,  1.5), (-0.9, 0.0, 0.0), 220, (0.55, 0.92, 1.0), 2.0)

    bpy.ops.render.render(write_still=True)
    print(f"[BlenderTools] Rendered showcase -> {scene.render.filepath}")


def main():
    clear_scene()
    mats = get_materials()

    c_knife  = build_electric_knife(mats)
    c_axe    = build_electric_axe(mats)
    c_shovel = build_electric_shovel(mats)
    c_bow    = build_electric_bow(mats)

    export_collection_obj(c_knife,  os.path.join(OUT_DIR, "electric_knife.obj"))
    export_collection_obj(c_axe,    os.path.join(OUT_DIR, "electric_axe.obj"))
    export_collection_obj(c_shovel, os.path.join(OUT_DIR, "electric_shovel.obj"))
    export_collection_obj(c_bow,    os.path.join(OUT_DIR, "electric_bow.obj"))

    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT_DIR, "electric_tools.blend"))

    render_showcase({
        "ElectricKnife": c_knife,
        "ElectricAxe": c_axe,
        "ElectricShovel": c_shovel,
        "ElectricBow": c_bow,
    })


if __name__ == "__main__":
    main()
