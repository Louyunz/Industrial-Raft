import bpy
import bmesh
import math
import os
import sys
import time
from mathutils import Vector, Matrix, Euler

OUT_DIR = os.path.dirname(os.path.abspath(__file__))
COMMON_PARTS_DIR = os.path.abspath(os.path.join(OUT_DIR, "..", "common_parts"))
if COMMON_PARTS_DIR not in sys.path:
    sys.path.insert(0, COMMON_PARTS_DIR)

from parts_lib import (
    clear_scene,
    srgb_rgba,
    add_box,
    add_cyl as _parts_add_cyl,
    create_part_mesh,
    append_common_part,
)


def add_cyl(bm, center, radius, depth, segs=16):
    _parts_add_cyl(bm, center, radius, radius, depth, segs=segs)

# =============================================================================
# Electromagnetic Player Ejection Seat (电磁弹射座椅, 29036)
# Coordinate System (Unity VisualRoot = Identity):
#   Blender (bx, by, bz) -> Unity (-bx, bz, -by)
#   Launch Forward (+Z in Unity) = -Y (Blender)
#   Up             (+Y in Unity) = +Z (Blender)
#   Right          (+X in Unity) = -X (Blender)
#
# Pivot Hierarchy in Unity:
#   Base_* / Terminal_* / PowerBlock_* : Static on deck (2x2 footprint = 3.0m x 3.0m)
#   Yaw_*                              : Rotates around Y at Unity (0, 0.42, 0) / Blender (0, 0, 0.42)
#   Rail_*                             : Pitches around X at Unity (0, 0.96, 0) / Blender (0, 0, 0.96)
#   Carriage_* / Placeholder_Sofa      : Slides along Rail local +Z (Blender -Y)
# =============================================================================
BAKE_RES = 1024

YAW_PIVOT = Vector((0.0, 0.0, 0.42))
PITCH_PIVOT = Vector((0.0, 0.0, 0.96))
TERM_POS = Vector((-1.12, -0.92, 0.0))


def make_simple_mat(name, color, metallic=0.2, roughness=0.45, emission=None, emission_strength=0.0):
    mat = bpy.data.materials.get(name)
    if mat is None:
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


def make_ao_bake_mat(name, color, metallic=0.5, roughness=0.5, only_local=False):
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
    ao.samples = 12
    ao.only_local = only_local
    ao.inputs["Distance"].default_value = 0.42

    ao_pow = nt.nodes.new("ShaderNodeMath")
    ao_pow.name = "OUT_AO"
    ao_pow.operation = 'POWER'
    ao_pow.inputs[1].default_value = 1.35
    nt.links.new(ao.outputs["AO"], ao_pow.inputs[0])
    return mat


def add_beveled_box(bm, center, size, bevel=0.015):
    res = bmesh.ops.create_cube(bm, size=1.0)
    verts = res["verts"]
    mat_scale = Matrix.Diagonal((size[0], size[1], size[2], 1.0))
    mat_trans = Matrix.Translation(center)
    bmesh.ops.transform(bm, matrix=mat_trans @ mat_scale, verts=verts)
    if bevel > 0.0:
        edges = list({e for v in verts for e in v.link_edges})
        bmesh.ops.bevel(bm, geom=edges, offset=bevel, segments=2, affect='EDGES', clamp_overlap=True)
    return verts


def create_mesh_obj(name, bm, mat, target_list=None):
    obj = create_part_mesh(name, bm, mat)
    if target_list is not None:
        target_list.append(obj)
    return obj


def build_base_and_terminal(mats, bake_objs, dyn_objs):
    # 1. Heavy Octagonal/Square Industrial Deck Base (2x2 footprint = 2.74m outer, deck cable clearance corners)
    bm = bmesh.new()
    # Main steel plinth
    add_beveled_box(bm, (0.0, 0.0, 0.09), (2.56, 2.56, 0.14), bevel=0.025)
    # Recessed lower skirt (allows 0.04m cables around edges)
    add_box(bm, (0.0, 0.0, 0.015), (2.28, 2.28, 0.03))
    # 4 corner heavy anchor pads + hold-down bolts
    for sx in (-1.0, 1.0):
        for sy in (-1.0, 1.0):
            add_beveled_box(bm, (sx * 1.18, sy * 1.18, 0.06), (0.36, 0.36, 0.12), bevel=0.015)
            add_cyl(bm, (sx * 1.24, sy * 1.24, 0.13), 0.035, 0.06, segs=6)
    # Central pedestal ring housing
    add_cyl(bm, (0.0, 0.0, 0.23), 0.92, 0.16, segs=24)
    add_cyl(bm, (0.0, 0.0, 0.34), 0.80, 0.10, segs=24)
    # 4 diagonal gusset ribs bracing center pedestal
    for ang_deg in (45, 135, 225, 315):
        rad = math.radians(ang_deg)
        cx = math.cos(rad) * 0.98
        cy = math.sin(rad) * 0.98
        res = bmesh.ops.create_cube(bm, size=1.0)
        verts = res["verts"]
        m = Matrix.Translation((cx, cy, 0.21)) @ Matrix.Rotation(rad, 4, 'Z') @ Matrix.Diagonal((0.52, 0.10, 0.18, 1.0))
        bmesh.ops.transform(bm, matrix=m, verts=verts)
    create_mesh_obj("Base_MainFrame", bm, mats["iron"], bake_objs)

    # Armor deck plates (industrial grey-white)
    bm = bmesh.new()
    add_beveled_box(bm, (0.0, -0.96, 0.175), (1.72, 0.42, 0.05), bevel=0.01)
    add_beveled_box(bm, (0.0, 0.96, 0.175), (1.72, 0.42, 0.05), bevel=0.01)
    add_beveled_box(bm, (-0.96, 0.0, 0.175), (0.42, 1.50, 0.05), bevel=0.01)
    add_beveled_box(bm, (0.96, 0.0, 0.175), (0.42, 1.50, 0.05), bevel=0.01)
    create_mesh_obj("Base_ArmorPlates", bm, mats["armor"], bake_objs)

    # Hazard edge bumpers (front & back safety strips)
    bm = bmesh.new()
    add_beveled_box(bm, (0.0, -1.27, 0.12), (1.92, 0.08, 0.10), bevel=0.01)
    add_beveled_box(bm, (0.0, 1.27, 0.12), (1.92, 0.08, 0.10), bevel=0.01)
    add_beveled_box(bm, (1.27, 0.0, 0.12), (0.08, 1.92, 0.10), bevel=0.01)
    add_beveled_box(bm, (-1.27, 0.0, 0.12), (0.08, 1.92, 0.10), bevel=0.01)
    create_mesh_obj("Base_HazardBumpers", bm, mats["hazard"], bake_objs)

    # Slewing gear ring teeth
    bm = bmesh.new()
    add_cyl(bm, (0.0, 0.0, 0.39), 0.78, 0.07, segs=32)
    for i in range(24):
        ang = i * (2.0 * math.pi / 24.0)
        tx = math.cos(ang) * 0.79
        ty = math.sin(ang) * 0.79
        res = bmesh.ops.create_cube(bm, size=1.0)
        m = Matrix.Translation((tx, ty, 0.39)) @ Matrix.Rotation(ang, 4, 'Z') @ Matrix.Diagonal((0.06, 0.05, 0.065, 1.0))
        bmesh.ops.transform(bm, matrix=m, verts=res["verts"])
    create_mesh_obj("Base_SlewGear", bm, mats["steel"], bake_objs)

    # Rear waterproof dual-pole power terminal block
    mat_remap = {
        "Mat_CastIron": mats["iron"],
        "Mat_WeatheredSteel": mats["steel"],
        "Mat_DarkConsole": mats["console"],
        "Mat_Copper": mats["copper"],
        "Mat_Brass": mats["copper"],
        "Mat_RedTerminal": mats["term_red"],
        "Mat_BlueTerminal": mats["term_blue"],
    }
    tb_baked, tb_dyn = append_common_part(
        "terminal_power_block.blend",
        "PowerBlock",
        location=(0.0, 1.24, 0.26),
        rotation_euler=(0.0, 0.0, math.pi),
        scale=(1.05, 1.0, 1.05),
        material_remap=mat_remap,
        fallback_mat=mats["iron"],
        distort=0.08,
        seed=613,
        pin_plane="back",
        unbaked_mat_names={"Mat_RedTerminal", "Mat_BlueTerminal"},
    )
    bake_objs.extend(tb_baked)
    dyn_objs.extend(tb_dyn)

    # -------------------------------------------------------------------------
    # Attached Launch Control Terminal (Fixed at right-front corner: Blender X=-1.12, Y=-0.92)
    # -------------------------------------------------------------------------
    tx, ty, tz = TERM_POS.x, TERM_POS.y, TERM_POS.z

    # Armored cable conduit from terminal pedestal to center slew ring
    bm = bmesh.new()
    add_beveled_box(bm, (-0.72, -0.58, 0.19), (0.68, 0.12, 0.07), bevel=0.01)
    # Pedestal column
    add_beveled_box(bm, (tx, ty, 0.52), (0.34, 0.28, 0.76), bevel=0.018)
    # Upper head housing (holds tilted LCD + button deck)
    add_beveled_box(bm, (tx, ty + 0.04, 1.20), (0.58, 0.24, 0.44), bevel=0.018)
    # Sloped keypad desk projecting forward (-Y)
    add_beveled_box(bm, (tx, ty - 0.14, 0.93), (0.58, 0.28, 0.10), bevel=0.014)
    # Side guard rails on terminal head
    for sx in (-0.295, 0.295):
        add_beveled_box(bm, (tx + sx, ty - 0.05, 1.18), (0.035, 0.36, 0.42), bevel=0.008)
    create_mesh_obj("Terminal_Housing", bm, mats["console"], bake_objs)

    # Terminal accent trim plates
    bm = bmesh.new()
    add_beveled_box(bm, (tx, ty + 0.17, 1.20), (0.52, 0.03, 0.38), bevel=0.008)
    add_beveled_box(bm, (tx, ty, 0.18), (0.44, 0.38, 0.08), bevel=0.01)
    create_mesh_obj("Terminal_ArmorTrim", bm, mats["armor"], bake_objs)

    # Live 3D MFD Screen Quad (strict [0,1] UV0, facing -Y / Unity +Z, tilted back 16 deg)
    bm = bmesh.new()
    sw, sh = 0.48, 0.34
    tilt = math.radians(16.0)
    # Center of screen surface in front of upper housing
    sc = Vector((tx, ty - 0.095, 1.21))
    # Local quad corners before tilt: (-sw/2, 0, -sh/2) etc.
    # Remember Blender X -> Unity -X, so screen left in Unity (+X) is Blender -X!
    # Wait: when player stands at Unity +Z looking toward -Z (towards screen),
    # player's LEFT is Unity +X = Blender -X! Player's RIGHT is Unity -X = Blender +X!
    # So U=0 (left of texture) must be at Blender -sw/2 (more negative X), U=1 at +sw/2 (more positive X)!
    # Wait: let's double check!
    # Player faces -Z in Unity. Camera Right = -X in Unity = +X in Blender!
    # Camera Left = +X in Unity = -X in Blender!
    # Therefore:
    #   UV (0, 0) = Bottom-Left  = Blender (-sw/2, 0, -sh/2)
    #   UV (1, 0) = Bottom-Right = Blender (+sw/2, 0, -sh/2)
    #   UV (1, 1) = Top-Right    = Blender (+sw/2, 0, +sh/2)
    #   UV (0, 1) = Top-Left     = Blender (-sw/2, 0, +sh/2)
    # Normal faces -Y (towards player at Unity +Z).
    rot_m = Matrix.Rotation(tilt, 4, 'X')
    corners = [
        Vector((-sw * 0.5, 0.0, -sh * 0.5)),
        Vector(( sw * 0.5, 0.0, -sh * 0.5)),
        Vector(( sw * 0.5, 0.0,  sh * 0.5)),
        Vector((-sw * 0.5, 0.0,  sh * 0.5)),
    ]
    uvs = [(0.0, 0.0), (1.0, 0.0), (1.0, 1.0), (0.0, 1.0)]
    bverts = [bm.verts.new(sc + (rot_m @ c)) for c in corners]
    # Winding for -Y normal in Blender: v0 -> v1 -> v2 -> v3 gives normal (0, -1, 0)
    # Wait: (v1-v0) = (+X), (v3-v0) = (+Z), (+X) x (+Z) = (-Y)! Exact!
    face = bm.faces.new(bverts)
    uv_layer = bm.loops.layers.uv.new("ScreenUV")
    for loop, uv in zip(face.loops, uvs):
        loop[uv_layer].uv = uv
    create_mesh_obj("Terminal_Screen", bm, mats["screen"], dyn_objs)

    # Physical 3D Buttons on the Sloped Keypad Deck
    # Keypad deck top surface is around z = 0.99, y in [ty - 0.25, ty - 0.04]
    # Layout (viewed by player facing -Z in Unity: Left = Blender -X, Right = Blender +X):
    #   4 columns across X: Pitch (col0), Yaw (col1), Speed (col2), Timer (col3)
    #   Top row (closer to screen, y = ty - 0.10): '+' buttons (amber/cyan)
    #   Bot row (closer to player, y = ty - 0.20): '-' buttons (steel/blue)
    #   Far-left separate Power button (x = tx - 0.24, y = ty - 0.15)
    btn_specs = [
        ("Terminal_Btn_Power",     tx - 0.23, ty - 0.15, 0.995, (0.065, 0.095, 0.032), mats["btn_red"]),
        ("Terminal_Btn_PitchUp",   tx - 0.11, ty - 0.10, 0.995, (0.070, 0.060, 0.028), mats["btn_amber"]),
        ("Terminal_Btn_PitchDown", tx - 0.11, ty - 0.20, 0.995, (0.070, 0.060, 0.028), mats["btn_cyan"]),
        ("Terminal_Btn_YawRight",  tx - 0.01, ty - 0.10, 0.995, (0.070, 0.060, 0.028), mats["btn_amber"]),
        ("Terminal_Btn_YawLeft",   tx - 0.01, ty - 0.20, 0.995, (0.070, 0.060, 0.028), mats["btn_cyan"]),
        ("Terminal_Btn_SpeedUp",   tx + 0.09, ty - 0.10, 0.995, (0.070, 0.060, 0.028), mats["btn_amber"]),
        ("Terminal_Btn_SpeedDown", tx + 0.09, ty - 0.20, 0.995, (0.070, 0.060, 0.028), mats["btn_cyan"]),
        ("Terminal_Btn_TimerUp",   tx + 0.19, ty - 0.10, 0.995, (0.070, 0.060, 0.028), mats["btn_amber"]),
        ("Terminal_Btn_TimerDown", tx + 0.19, ty - 0.20, 0.995, (0.070, 0.060, 0.028), mats["btn_cyan"]),
    ]
    for bname, bx, by, bz, bsz, bmat in btn_specs:
        bm = bmesh.new()
        add_beveled_box(bm, (bx, by, bz), bsz, bevel=0.005)
        create_mesh_obj(bname, bm, bmat, dyn_objs)

    # Terminal Status Beacon LED on top of terminal head
    bm = bmesh.new()
    add_cyl(bm, (tx, ty + 0.04, 1.45), 0.042, 0.07, segs=12)
    create_mesh_obj("Terminal_StatusLed", bm, mats["status_led"], dyn_objs)


def build_yaw_turntable(mats, bake_objs, dyn_objs):
    # Rotates around YAW_PIVOT = (0, 0, 0.42)
    bm = bmesh.new()
    # Turntable disc
    add_cyl(bm, (0.0, 0.0, 0.48), 0.76, 0.12, segs=24)
    # Twin heavy trunnion yoke arms (left/right at x = +-0.58)
    for sx in (-1.0, 1.0):
        add_beveled_box(bm, (sx * 0.58, 0.0, 0.78), (0.14, 0.42, 0.52), bevel=0.015)
        # Trunnion bearing hub at PITCH_PIVOT z = 0.96
        res = bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=16, radius1=0.14, radius2=0.14, depth=0.18)
        m = Matrix.Translation((sx * 0.58, 0.0, 0.96)) @ Matrix.Rotation(math.pi * 0.5, 4, 'Y')
        bmesh.ops.transform(bm, matrix=m, verts=res["verts"])
    # Twin slew drive motor cylinders on turntable sides
    for sx in (-1.0, 1.0):
        add_cyl(bm, (sx * 0.68, 0.36, 0.58), 0.11, 0.24, segs=14)
    # Rear cross-brace supporting pulse capacitor bank
    add_beveled_box(bm, (0.0, 0.64, 0.58), (1.06, 0.48, 0.14), bevel=0.015)
    create_mesh_obj("Yaw_TurntableFrame", bm, mats["iron_mov"], bake_objs)

    # Armor cowling on yoke arms & rear capacitor housing
    bm = bmesh.new()
    for sx in (-1.0, 1.0):
        add_beveled_box(bm, (sx * 0.65, -0.02, 0.76), (0.05, 0.34, 0.40), bevel=0.008)
    # Pulse capacitor bank enclosure at rear (y = +0.72)
    add_beveled_box(bm, (0.0, 0.74, 0.80), (0.94, 0.36, 0.34), bevel=0.018)
    create_mesh_obj("Yaw_CapacitorArmor", bm, mats["armor_mov"], bake_objs)

    # Copper busbars from capacitor bank to trunnion hubs
    bm = bmesh.new()
    for sx in (-1.0, 1.0):
        add_beveled_box(bm, (sx * 0.42, 0.42, 0.78), (0.05, 0.56, 0.05), bevel=0.006)
        add_cyl(bm, (sx * 0.30, 0.74, 1.00), 0.045, 0.08, segs=12)
    create_mesh_obj("Yaw_CopperBusbars", bm, mats["copper_mov"], bake_objs)

    # 4 Glowing Charge Level Bars on the back of the capacitor bank
    for i in range(4):
        bm = bmesh.new()
        bx = -0.30 + i * 0.20
        add_box(bm, (bx, 0.93, 0.80), (0.14, 0.025, 0.16))
        create_mesh_obj(f"Yaw_ChargeBar_{i}", bm, mats["charge_bar"], dyn_objs)


def build_pitch_rail(mats, bake_objs, dyn_objs):
    # Pitches around PITCH_PIVOT = (0, 0, 0.96). Modeled horizontal along -Y (Unity +Z).
    # Rail spans y = +0.75 (rear breech) to y = -1.75 (front muzzle) -> 2.50m total length!
    pz = PITCH_PIVOT.z

    # 1. Twin Main Steel Accelerator Rail Beams + Cross Ties + Rear Breech Stop
    bm = bmesh.new()
    for sx in (-1.0, 1.0):
        # Main longitudinal I-beam spine
        add_beveled_box(bm, (sx * 0.46, -0.50, pz), (0.11, 2.50, 0.16), bevel=0.012)
        # Top guide track lip
        add_beveled_box(bm, (sx * 0.43, -0.50, pz + 0.095), (0.07, 2.48, 0.04), bevel=0.005)
        # Trunnion axle stub
        res = bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=14, radius1=0.075, radius2=0.075, depth=0.14)
        m = Matrix.Translation((sx * 0.54, 0.0, pz)) @ Matrix.Rotation(math.pi * 0.5, 4, 'Y')
        bmesh.ops.transform(bm, matrix=m, verts=res["verts"])
    # Cross-ties along the rail bed
    for ry in (0.68, 0.25, -0.18, -0.62, -1.06, -1.50):
        add_beveled_box(bm, (0.0, ry, pz - 0.04), (0.86, 0.12, 0.08), bevel=0.008)
    # Central linear motor stator spine
    add_beveled_box(bm, (0.0, -0.50, pz + 0.01), (0.28, 2.42, 0.09), bevel=0.01)
    # Rear breech shock-absorber block
    add_beveled_box(bm, (0.0, 0.76, pz + 0.06), (1.02, 0.12, 0.24), bevel=0.012)
    # Twin front muzzle arrestor bumpers
    for sx in (-1.0, 1.0):
        add_beveled_box(bm, (sx * 0.46, -1.76, pz + 0.08), (0.14, 0.10, 0.24), bevel=0.01)
    # Twin elevation hydraulic actuator rods tucked cleanly under the rail
    for sx in (-1.0, 1.0):
        add_cyl(bm, (sx * 0.34, -0.28, pz - 0.18), 0.045, 0.36, segs=12)
    create_mesh_obj("Rail_SteelFrame", bm, mats["steel_mov"], bake_objs)

    # 2. Outer Side Armor Cowlings (industrial grey-white)
    bm = bmesh.new()
    for sx in (-1.0, 1.0):
        add_beveled_box(bm, (sx * 0.54, -0.52, pz + 0.01), (0.055, 2.22, 0.14), bevel=0.008)
    create_mesh_obj("Rail_ArmorShroud", bm, mats["armor_mov"], bake_objs)

    # 3. Hazard Caution Caps at Muzzle & Breech
    bm = bmesh.new()
    for sx in (-1.0, 1.0):
        add_beveled_box(bm, (sx * 0.56, -1.56, pz + 0.02), (0.04, 0.32, 0.13), bevel=0.006)
    add_beveled_box(bm, (0.0, -1.76, pz - 0.04), (0.98, 0.08, 0.08), bevel=0.006)
    create_mesh_obj("Rail_HazardTrim", bm, mats["hazard_mov"], bake_objs)

    # 4. 8 Pairs of Wound Copper Electromagnetic Acceleration Coils along the rail!
    bm_cu = bmesh.new()
    bm_cer = bmesh.new()
    coil_ys = [0.46, 0.16, -0.14, -0.44, -0.74, -1.04, -1.34, -1.58]
    for cy in coil_ys:
        for sx in (-1.0, 1.0):
            # Copper solenoid wrap around side rail
            add_beveled_box(bm_cu, (sx * 0.46, cy, pz + 0.01), (0.165, 0.14, 0.21), bevel=0.012)
            # Ceramic standoff insulators flanking each coil
            add_cyl(bm_cer, (sx * 0.555, cy, pz + 0.06), 0.026, 0.045, segs=10)
            add_cyl(bm_cer, (sx * 0.555, cy, pz - 0.04), 0.026, 0.045, segs=10)
        # Central stator copper windings
        add_beveled_box(bm_cu, (0.0, cy, pz + 0.02), (0.34, 0.12, 0.10), bevel=0.008)
    create_mesh_obj("Rail_CopperCoils", bm_cu, mats["copper_mov"], bake_objs)
    create_mesh_obj("Rail_CeramicInsulators", bm_cer, mats["ceramic_mov"], bake_objs)

    # 5. 5 Sequential Glowing EM Accelerator Strip Pairs along inner rail (light up 0->4 during countdown & launch!)
    seg_ys = [0.35, -0.05, -0.45, -0.85, -1.30]
    for idx, sy in enumerate(seg_ys):
        bm = bmesh.new()
        for sx in (-1.0, 1.0):
            add_box(bm, (sx * 0.375, sy, pz + 0.04), (0.028, 0.34, 0.055))
        add_box(bm, (0.0, sy, pz + 0.065), (0.12, 0.32, 0.018))
        create_mesh_obj(f"Rail_EmGlow_{idx}", bm, mats["rail_glow"], dyn_objs)


def build_seat_carriage(mats, bake_objs, dyn_objs):
    # Resting position at rear of rail: y = +0.25 (Unity z = -0.25), z = 1.09 (just above rail top)
    cy = 0.25
    cz = PITCH_PIVOT.z + 0.13  # 1.09

    # 1. Steel Sled & 4 Linear-Bearing Rail Clamps
    bm = bmesh.new()
    # Main sled platform (0.94m wide x 0.88m deep)
    add_beveled_box(bm, (0.0, cy, cz), (0.94, 0.88, 0.07), bevel=0.01)
    # 4 clamping bogie shoes riding on the twin rails (x = +-0.46)
    for sx in (-1.0, 1.0):
        for dy in (-0.30, 0.30):
            add_beveled_box(bm, (sx * 0.46, cy + dy, cz - 0.07), (0.16, 0.18, 0.11), bevel=0.008)
    # Rear blast-shield rollbar / headrest frame behind sofa
    add_beveled_box(bm, (0.0, cy + 0.42, cz + 0.46), (0.86, 0.06, 0.86), bevel=0.012)
    # Corner sofa tie-down brackets
    for sx in (-1.0, 1.0):
        for dy in (-0.38, 0.38):
            add_beveled_box(bm, (sx * 0.44, cy + dy, cz + 0.07), (0.06, 0.08, 0.08), bevel=0.005)
    create_mesh_obj("Carriage_Sled", bm, mats["iron_mov"], bake_objs)

    # 2. Hazard Strip on Rear Blast Shield
    bm = bmesh.new()
    add_beveled_box(bm, (0.0, cy + 0.455, cz + 0.78), (0.76, 0.02, 0.14), bevel=0.004)
    create_mesh_obj("Carriage_HazardShield", bm, mats["hazard_mov"], bake_objs)

    # 3. Placeholder Vanilla Sofa Silhouette (Replaced at runtime in Unity by real cloned Placeable_Sofa!)
    #    Visible in Blender preview & icon render; hidden in Unity when vanilla Placeable_Sofa clones cleanly.
    bm = bmesh.new()
    # Seat cushion
    add_beveled_box(bm, (0.0, cy - 0.02, cz + 0.24), (0.74, 0.68, 0.22), bevel=0.04)
    # Backrest cushion
    add_beveled_box(bm, (0.0, cy + 0.26, cz + 0.56), (0.76, 0.20, 0.52), bevel=0.045)
    # Left & right armrests
    for sx in (-1.0, 1.0):
        add_beveled_box(bm, (sx * 0.38, cy + 0.02, cz + 0.38), (0.16, 0.72, 0.36), bevel=0.035)
    # Wooden sofa base plinth
    add_beveled_box(bm, (0.0, cy, cz + 0.09), (0.82, 0.74, 0.09), bevel=0.012)
    create_mesh_obj("Placeholder_Sofa", bm, mats["sofa_placeholder"], dyn_objs)


def bake_contact_ao(ao_objs, bake_mats):
    t0 = time.time()
    print(f"[EjectionSeat] Packing {len(ao_objs)} structural parts into {BAKE_RES}x{BAKE_RES} Contact AO atlas...")

    for o in ao_objs:
        uvs = o.data.uv_layers
        atlas_uv = uvs.get("AtlasUV")
        if atlas_uv is None:
            atlas_uv = uvs.new(name="AtlasUV")
        uvs.active = atlas_uv
        atlas_uv.active_render = True

    bpy.ops.object.select_all(action='DESELECT')
    for o in ao_objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = ao_objs[0]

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

    for mat in bake_mats:
        nt = mat.node_tree
        tex_node = nt.nodes.new("ShaderNodeTexImage")
        tex_node.name = "BAKE_TARGET_IMG"
        tex_node.image = img_ao
        for n in nt.nodes:
            n.select = False
        tex_node.select = True
        nt.nodes.active = tex_node

        out_node = nt.nodes.get("MatOutput")
        ao_node = nt.nodes.get("OUT_AO")
        if out_node and ao_node:
            emit = nt.nodes.new("ShaderNodeEmission")
            emit.name = "TMP_EMIT"
            nt.links.new(ao_node.outputs[0], emit.inputs["Color"])
            nt.links.new(emit.outputs["Emission"], out_node.inputs["Surface"])

    bpy.ops.object.bake(type='EMIT')

    ao_path = os.path.join(OUT_DIR, "ejection_seat_ao.png")
    img_ao.filepath_raw = ao_path
    img_ao.file_format = 'PNG'
    img_ao.save()

    # Restore BSDF links for clean preview renders
    for mat in bake_mats:
        nt = mat.node_tree
        out_node = nt.nodes.get("MatOutput")
        bsdf = nt.nodes.get("MainBSDF")
        tmp_emit = nt.nodes.get("TMP_EMIT")
        tex_node = nt.nodes.get("BAKE_TARGET_IMG")
        if out_node and bsdf:
            nt.links.new(bsdf.outputs["BSDF"], out_node.inputs["Surface"])
        if tmp_emit:
            nt.nodes.remove(tmp_emit)
        if tex_node:
            nt.nodes.remove(tex_node)

    print(f"[EjectionSeat] Baked Contact AO -> {ao_path} in {time.time() - t0:.1f}s")


def render_preview(cam_loc, target, out_path):
    scene = bpy.context.scene
    scene.render.engine = 'CYCLES'
    scene.cycles.device = 'CPU'
    scene.cycles.samples = 24
    scene.cycles.use_denoising = True
    scene.render.resolution_x = 900
    scene.render.resolution_y = 640
    scene.render.film_transparent = False
    if scene.world is None:
        scene.world = bpy.data.worlds.new("World")
    scene.world.use_nodes = True
    bg = scene.world.node_tree.nodes.get("Background")
    if bg:
        bg.inputs["Color"].default_value = (0.14, 0.18, 0.23, 1.0)
        bg.inputs["Strength"].default_value = 0.7

    cam_data = bpy.data.cameras.new("PreviewCam")
    cam_data.lens = 40.0
    cam_obj = bpy.data.objects.new("PreviewCam", cam_data)
    bpy.context.collection.objects.link(cam_obj)
    cam_obj.location = Vector(cam_loc)
    direction = Vector(target) - cam_obj.location
    cam_obj.rotation_euler = direction.to_track_quat('-Z', 'Y').to_euler()
    scene.camera = cam_obj
    scene.render.filepath = out_path
    bpy.ops.render.render(write_still=True)
    bpy.data.objects.remove(cam_obj, do_unlink=True)
    bpy.data.cameras.remove(cam_data, do_unlink=True)


def build_ejection_seat():
    clear_scene()

    mats = {
        "iron":             make_ao_bake_mat("Mat_CastIron",       (0.16, 0.18, 0.21), 0.76, 0.50, only_local=False),
        "steel":            make_ao_bake_mat("Mat_WeatheredSteel", (0.28, 0.31, 0.36), 0.84, 0.42, only_local=False),
        "armor":            make_ao_bake_mat("Mat_ArmorWhite",     (0.76, 0.79, 0.82), 0.10, 0.46, only_local=False),
        "console":          make_ao_bake_mat("Mat_DarkConsole",    (0.15, 0.17, 0.20), 0.32, 0.48, only_local=False),
        "hazard":           make_ao_bake_mat("Mat_HazardYellow",   (0.88, 0.64, 0.12), 0.14, 0.48, only_local=False),
        "copper":           make_ao_bake_mat("Mat_CopperCoil",     (0.82, 0.44, 0.20), 0.90, 0.32, only_local=False),
        # Moving parts use only_local=True so static shadows are not baked onto rotating/sliding assemblies
        "iron_mov":         make_ao_bake_mat("Mat_CastIron_Mov",       (0.16, 0.18, 0.21), 0.76, 0.50, only_local=True),
        "steel_mov":        make_ao_bake_mat("Mat_WeatheredSteel_Mov", (0.28, 0.31, 0.36), 0.84, 0.42, only_local=True),
        "armor_mov":        make_ao_bake_mat("Mat_ArmorWhite_Mov",     (0.76, 0.79, 0.82), 0.10, 0.46, only_local=True),
        "hazard_mov":       make_ao_bake_mat("Mat_HazardYellow_Mov",   (0.88, 0.64, 0.12), 0.14, 0.48, only_local=True),
        "copper_mov":       make_ao_bake_mat("Mat_CopperCoil_Mov",     (0.82, 0.44, 0.20), 0.90, 0.32, only_local=True),
        "ceramic_mov":      make_ao_bake_mat("Mat_Ceramic_Mov",        (0.86, 0.83, 0.76), 0.04, 0.30, only_local=True),
        # Dynamic / emissive / screen materials (excluded from AO UV pack)
        "screen":           make_simple_mat("Mat_TerminalScreen", (0.04, 0.14, 0.18), 0.05, 0.18, emission=(0.12, 0.68, 0.82), emission_strength=1.2),
        "btn_red":          make_simple_mat("Mat_BtnRed",         (0.82, 0.16, 0.14), 0.15, 0.38, emission=(0.70, 0.12, 0.10), emission_strength=0.6),
        "btn_amber":        make_simple_mat("Mat_BtnAmber",       (0.92, 0.62, 0.12), 0.15, 0.38, emission=(0.80, 0.50, 0.08), emission_strength=0.4),
        "btn_cyan":         make_simple_mat("Mat_BtnCyan",        (0.16, 0.62, 0.82), 0.15, 0.38, emission=(0.12, 0.52, 0.72), emission_strength=0.4),
        "status_led":       make_simple_mat("Mat_StatusLed",      (0.24, 0.90, 0.44), 0.10, 0.20, emission=(0.24, 0.92, 0.44), emission_strength=1.6),
        "charge_bar":       make_simple_mat("Mat_ChargeBar",      (0.20, 0.82, 0.98), 0.10, 0.22, emission=(0.18, 0.78, 0.98), emission_strength=1.4),
        "rail_glow":        make_simple_mat("Mat_RailGlow",       (0.26, 0.88, 1.00), 0.08, 0.20, emission=(0.24, 0.86, 1.00), emission_strength=1.8),
        "term_red":         make_simple_mat("Mat_RedTerminal",    (0.86, 0.18, 0.16), 0.35, 0.45),
        "term_blue":        make_simple_mat("Mat_BlueTerminal",   (0.16, 0.46, 0.90), 0.35, 0.45),
        "sofa_placeholder": make_simple_mat("Mat_SofaPlaceholder",(0.58, 0.26, 0.20), 0.02, 0.82),
    }

    bake_objs = []
    dyn_objs = []

    build_base_and_terminal(mats, bake_objs, dyn_objs)
    build_yaw_turntable(mats, bake_objs, dyn_objs)
    build_pitch_rail(mats, bake_objs, dyn_objs)
    build_seat_carriage(mats, bake_objs, dyn_objs)

    bake_mats = [
        mats["iron"], mats["steel"], mats["armor"], mats["console"], mats["hazard"], mats["copper"],
        mats["iron_mov"], mats["steel_mov"], mats["armor_mov"], mats["hazard_mov"], mats["copper_mov"], mats["ceramic_mov"],
    ]
    bake_contact_ao(bake_objs, bake_mats)

    blend_path = os.path.join(OUT_DIR, "ejection_seat.blend")
    obj_path = os.path.join(OUT_DIR, "ejection_seat.obj")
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
    print(f"[EjectionSeat] Exported {obj_path} (parts={len(mesh_objs)}, triangles={total_tris})")

    # Render preview shots (pitch rail up 35 deg for dramatic hero preview without altering saved files)
    for lname, lloc, lrot, energy, lcol in [
        ("KeySun",  (4.5, -6.0, 6.0), (math.radians(48), 0.0, math.radians(36)), 3.0, (1.0, 0.96, 0.90)),
        ("FillSun", (-5.5, -3.0, 4.0), (math.radians(58), 0.0, math.radians(-52)), 1.3, (0.76, 0.88, 1.0)),
        ("RimSun",  (0.0, 6.0, 5.0),  (math.radians(130), 0.0, 0.0), 1.2, (0.95, 0.90, 0.85)),
    ]:
        ldata = bpy.data.lights.new(lname, type='SUN')
        ldata.energy = energy
        ldata.color = lcol
        lobj = bpy.data.objects.new(lname, ldata)
        bpy.context.collection.objects.link(lobj)
        lobj.location = Vector(lloc)
        lobj.rotation_euler = Euler(lrot, 'XYZ')

    # Tilt rail & carriage +35 deg around PITCH_PIVOT for hero preview
    pitch_rot = Matrix.Translation(PITCH_PIVOT) @ Matrix.Rotation(math.radians(-35.0), 4, 'X') @ Matrix.Translation(-PITCH_PIVOT)
    for o in mesh_objs:
        if o.name.startswith("Rail_") or o.name.startswith("Carriage_") or o.name == "Placeholder_Sofa":
            o.matrix_world = pitch_rot @ o.matrix_world

    render_preview((-4.2, -4.6, 2.9), (0.0, -0.2, 1.15), os.path.join(OUT_DIR, "preview_hero.png"))
    render_preview((3.8, 3.8, 2.7), (0.0, 0.0, 1.0), os.path.join(OUT_DIR, "preview_rear.png"))
    print("[EjectionSeat] Rendered preview_hero.png and preview_rear.png")


if __name__ == "__main__":
    build_ejection_seat()
