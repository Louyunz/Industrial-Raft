import bpy
import math
import os

bpy.ops.wm.read_factory_settings(use_empty=True)

def get_mat(name, color, metallic=0.2, roughness=0.5):
    mat = bpy.data.materials.get(name)
    if mat is None:
        mat = bpy.data.materials.new(name=name)
        mat.use_nodes = True
        bsdf = mat.node_tree.nodes.get("Principled BSDF")
        if bsdf:
            bsdf.inputs["Base Color"].default_value = (*color, 1.0)
            bsdf.inputs["Metallic"].default_value = metallic
            bsdf.inputs["Roughness"].default_value = roughness
    return mat

mat_iron      = get_mat("Mat_CastIron",     (0.20, 0.22, 0.25), 0.72, 0.48)
mat_teal      = get_mat("Mat_HousingTeal",  (0.11, 0.42, 0.48), 0.30, 0.45)
mat_wood      = get_mat("Mat_WoodBase",     (0.42, 0.27, 0.16), 0.05, 0.78)
mat_dark      = get_mat("Mat_DarkMetal",    (0.14, 0.16, 0.19), 0.65, 0.50)
mat_copper    = get_mat("Mat_Copper",       (0.82, 0.45, 0.20), 0.88, 0.26)
mat_brass     = get_mat("Mat_Brass",        (0.78, 0.60, 0.24), 0.85, 0.32)
mat_pad       = get_mat("Mat_ChargePad",    (0.10, 0.65, 0.75), 0.10, 0.25)
mat_led       = get_mat("Mat_StatusLed",    (0.15, 0.90, 0.85), 0.05, 0.20)
mat_bar       = get_mat("Mat_ChargeBar",    (0.12, 0.85, 0.95), 0.05, 0.20)
mat_red       = get_mat("Mat_RedTerminal",  (0.86, 0.18, 0.15), 0.40, 0.40)
mat_blue      = get_mat("Mat_BlueTerminal", (0.16, 0.44, 0.88), 0.40, 0.40)

def add_box(name, loc, size, mat, rot=(0, 0, 0), bevel=0.0):
    bpy.ops.mesh.primitive_cube_add(size=1.0, location=loc, rotation=rot)
    obj = bpy.context.active_object
    obj.name = name
    obj.scale = size
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    if bevel > 0.0:
        mod = obj.modifiers.new("Bevel", "BEVEL")
        mod.width = bevel
        mod.segments = 2
        bpy.ops.object.modifier_apply(modifier="Bevel")
    obj.data.materials.append(mat)
    return obj

def add_cyl(name, loc, radius, depth, mat, rot=(0, 0, 0), verts=16):
    bpy.ops.mesh.primitive_cylinder_add(vertices=verts, radius=radius, depth=depth, location=loc, rotation=rot)
    obj = bpy.context.active_object
    obj.name = name
    obj.data.materials.append(mat)
    return obj

# Front = -Y in Blender (which exports to +Z with forward_axis='NEGATIVE_Z', up_axis='Y')
# 1. Base plinth & rubber/iron feet (Z: 0.00 -> 0.08)
add_box("Station_BasePlinth", (0.0, 0.0, 0.04), (0.76, 0.56, 0.08), mat_iron, bevel=0.01)
for sx in (-0.34, 0.34):
    for sy in (-0.24, 0.24):
        add_box(f"Station_Foot_{sx:.1f}_{sy:.1f}", (sx, sy, 0.025), (0.10, 0.10, 0.05), mat_dark)

# 2. Main cabinet body (Z: 0.08 -> 0.66)
add_box("Station_Cabinet", (0.0, 0.02, 0.37), (0.68, 0.46, 0.58), mat_teal, bevel=0.012)
for sx in (-0.34, 0.34):
    for sy in (-0.21, 0.25):
        add_box(f"Station_Pillar_{sx:.1f}_{sy:.1f}", (sx, sy, 0.37), (0.055, 0.055, 0.59), mat_iron)

# Front recessed transformer louver
add_box("Station_FrontRecess", (0.0, -0.215, 0.38), (0.50, 0.03, 0.34), mat_dark)
for i in range(5):
    z = 0.26 + i * 0.06
    add_box(f"Station_Vent_{i}", (0.0, -0.232, z), (0.44, 0.016, 0.022), mat_iron)

# 3. Nautical hardwood workbench deck (Z: 0.66 -> 0.71)
add_box("Station_WoodDeck", (0.0, 0.0, 0.685), (0.78, 0.58, 0.05), mat_wood, bevel=0.008)

# 4. Magnetic induction charging cradle on top of deck (Z: 0.71 -> 0.86)
add_box("Station_CradleBase", (0.0, -0.05, 0.73), (0.56, 0.34, 0.04), mat_dark, bevel=0.006)
add_box("Station_ChargePad", (0.0, -0.05, 0.755), (0.46, 0.24, 0.016), mat_pad)
for sx in (-0.21, 0.21):
    add_cyl(f"Station_Coil_{sx:.1f}", (sx, -0.05, 0.775), 0.042, 0.055, mat_copper, verts=18)
    add_cyl(f"Station_CoilCap_{sx:.1f}", (sx, -0.05, 0.805), 0.026, 0.015, mat_brass, verts=16)

for sx in (-0.28, 0.28):
    add_box(f"Station_Bracket_{sx:.1f}", (sx, -0.05, 0.81), (0.035, 0.16, 0.12), mat_iron)
    add_box(f"Station_BracketArmF_{sx:.1f}", (sx, -0.12, 0.86), (0.035, 0.03, 0.06), mat_brass)
    add_box(f"Station_BracketArmB_{sx:.1f}", (sx,  0.02, 0.86), (0.035, 0.03, 0.06), mat_brass)

# 5. Back instrument console & status display (Y: +0.20, Z: 0.71 -> 1.06)
add_box("Station_BackPanel", (0.0, 0.20, 0.88), (0.64, 0.12, 0.34), mat_teal, bevel=0.01)
add_box("Station_DisplayBezel", (0.0, 0.135, 0.90), (0.52, 0.025, 0.18), mat_dark, bevel=0.005)

# 5-segment charge progress bars (Station_Bar_0 .. Station_Bar_4)
for i in range(5):
    bx = -0.18 + i * 0.09
    add_box(f"Station_Bar_{i}", (bx, 0.120, 0.90), (0.065, 0.016, 0.10), mat_bar)

# Top status indicator beacon
add_cyl("Station_BeaconBase", (0.0, 0.20, 1.065), 0.048, 0.03, mat_iron, verts=16)
add_cyl("Station_StatusLed",  (0.0, 0.20, 1.115), 0.036, 0.075, mat_led, verts=16)

# 6. Front waterproof junction box with Red (-X) and Blue (+X) wire terminals
add_box("Station_JunctionBox", (0.0, -0.245, 0.14), (0.20, 0.07, 0.11), mat_iron, bevel=0.005)
add_cyl("Station_RedTerminal",  (-0.05, -0.285, 0.14), 0.018, 0.036, mat_red,  rot=(math.pi / 2, 0, 0), verts=14)
add_cyl("Station_BlueTerminal", ( 0.05, -0.285, 0.14), 0.018, 0.036, mat_blue, rot=(math.pi / 2, 0, 0), verts=14)

out_dir = r"C:\Users\77578\.gemini\antigravity\scratch\Industrial Raft\assets\models\charging_station"
os.makedirs(out_dir, exist_ok=True)
out_obj = os.path.join(out_dir, "charging_station.obj")

bpy.ops.wm.obj_export(
    filepath=out_obj,
    export_selected_objects=False,
    export_uv=False,
    export_normals=True,
    export_materials=True,
    export_triangulated_mesh=True,
    forward_axis='NEGATIVE_Z',
    up_axis='Y',
)
print("Exported:", out_obj)
