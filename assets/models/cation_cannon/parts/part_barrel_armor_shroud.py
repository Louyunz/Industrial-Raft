import bpy
import bmesh
import math
import os
import sys
from mathutils import Vector, Matrix, Euler

PARTS_DIR = os.path.dirname(os.path.abspath(__file__))
COMMON_PARTS_DIR = os.path.abspath(os.path.join(PARTS_DIR, "..", "..", "common_parts"))
if COMMON_PARTS_DIR not in sys.path:
    sys.path.insert(0, COMMON_PARTS_DIR)

from parts_lib import (
    clear_scene,
    make_preview_mat,
    add_box,
    add_cyl,
    add_bolt,
    create_part_mesh,
    render_part_preview,
)


def add_curved_shroud_shell(bm, y_start, y_end, r_in_start, r_out_start, r_in_end, r_out_end, half_arc_deg=50.0, segs=8):
    """Create a thick curved armored petal shell centered on +Z (angle = 0 deg) running from y_start to y_end."""
    angles = [math.radians(-half_arc_deg + (2.0 * half_arc_deg) * k / segs) for k in range(segs + 1)]
    v_in_0, v_out_0, v_in_1, v_out_1 = [], [], [], []
    for ang in angles:
        sa, ca = math.sin(ang), math.cos(ang)
        v_in_0.append(bm.verts.new((sa * r_in_start, y_start, ca * r_in_start)))
        v_out_0.append(bm.verts.new((sa * r_out_start, y_start, ca * r_out_start)))
        v_in_1.append(bm.verts.new((sa * r_in_end, y_end, ca * r_in_end)))
        v_out_1.append(bm.verts.new((sa * r_out_end, y_end, ca * r_out_end)))

    for k in range(segs):
        bm.faces.new((v_out_0[k], v_out_0[k + 1], v_out_1[k + 1], v_out_1[k]))
        bm.faces.new((v_in_0[k + 1], v_in_0[k], v_in_1[k], v_in_1[k + 1]))
        bm.faces.new((v_in_0[k], v_out_0[k], v_out_0[k + 1], v_in_0[k + 1]))
        bm.faces.new((v_out_1[k], v_in_1[k], v_in_1[k + 1], v_out_1[k + 1]))

    bm.faces.new((v_in_0[0], v_in_1[0], v_out_1[0], v_out_0[0]))
    bm.faces.new((v_out_0[-1], v_out_1[-1], v_in_1[-1], v_in_0[-1]))


def build_barrel_armor_shroud():
    """
    Independent high-detail sub-part: One 120-degree Fixed Outer Armor Shroud Petal (v4 Hinged Vent Flap Spec).
    - Barrel shroud itself stays FIXED/CLOSED on the 2x-length barrel (y = -0.38 to -9.35).
    - ONLY ONE clean radiator vent bay per armor plate (y = -2.60 to -5.40), with NO bulky outer bezel frame!
    - Only 7 well-spaced chunky dark-gunmetal radiator louvers inside the recessed bay (not overly dense).
    - Covered by a separate articulated hinged armor flap mesh (`Shroud_VentFlap`) hinged at y = -2.60, z = +0.575
      that swings open ~48 deg outward after firing to vent high-pressure cooling steam!
    """
    clear_scene()

    mat_white_main = make_preview_mat("Mat_WhiteArmorMain", (0.784, 0.816, 0.847), metallic=0.05, roughness=0.64)
    mat_white_alt = make_preview_mat("Mat_WhiteArmorAlt", (0.118, 0.247, 0.400), metallic=0.14, roughness=0.52)
    mat_dark_iron = make_preview_mat("Mat_CastIron", (0.141, 0.157, 0.188), metallic=0.88, roughness=0.45)
    mat_steel = make_preview_mat("Mat_WeatheredSteel", (0.227, 0.251, 0.290), metallic=0.90, roughness=0.38)
    mat_hazard = make_preview_mat("Mat_HazardYellow", (0.851, 0.467, 0.141), metallic=0.15, roughness=0.52)
    mat_vent_glow = make_preview_mat("Mat_VentGlow", (1.00, 0.40, 0.08), metallic=0.08, roughness=0.22)
    mat_heat_fins = make_preview_mat("Mat_HeatFinGlow", (0.20, 0.22, 0.26), metallic=0.86, roughness=0.40)

    # Single recessed radiator vent bay per 120-deg armor plate:
    bay_y0 = -2.60   # Rear hinge line
    bay_y1 = -5.40   # Front opening lip
    bay_mid = (bay_y0 + bay_y1) * 0.5   # -4.00
    bay_len = abs(bay_y1 - bay_y0)      # 2.80m

    # 1. Primary Matte Grey-White Fixed Armor Shell (Shroud_ArmorMain)
    bm_main = bmesh.new()
    # Rear solid armor section (-0.38 to -2.56)
    add_curved_shroud_shell(bm_main, -0.38, -2.56, 0.500, 0.600, 0.490, 0.590, half_arc_deg=50.0, segs=8)
    # Forward solid armor section (-5.44 to -7.45)
    add_curved_shroud_shell(bm_main, -5.44, -7.45, 0.478, 0.576, 0.466, 0.562, half_arc_deg=49.5, segs=8)
    # Front muzzle armor cuff (-7.88 to -9.35)
    add_curved_shroud_shell(bm_main, -7.88, -9.35, 0.462, 0.556, 0.438, 0.520, half_arc_deg=48.0, segs=8)

    # Left & Right longitudinal armored side cheek beams flanking the single vent bay (-2.56 to -5.44)
    for side in (-1.0, 1.0):
        ang_center = math.radians(side * 37.5)
        sa, ca = math.sin(ang_center), math.cos(ang_center)
        add_box(bm_main, (sa * 0.538, bay_mid, ca * 0.538), (0.24, bay_len + 0.08, 0.105), rot_euler=(0.0, ang_center, 0.0))

    create_part_mesh("Shroud_ArmorMain", bm_main, mat_white_main, smooth=False, bevel_width=0.006, bevel_segments=1)

    # 2. Naval-Blue Structural Armor Collars & Spine Accent Panels (Shroud_ArmorAlt)
    bm_alt = bmesh.new()
    # Rear Naval-Blue structural band (-1.25 to -1.70)
    add_curved_shroud_shell(bm_alt, -1.25, -1.70, 0.496, 0.610, 0.494, 0.608, half_arc_deg=50.5, segs=8)
    # Forward Naval-Blue collar bridge (-7.48 to -7.85)
    add_curved_shroud_shell(bm_alt, -7.48, -7.85, 0.465, 0.574, 0.462, 0.570, half_arc_deg=50.0, segs=8)
    # Raised Naval-Blue bolted spine access plate on rear solid section (front two plates replaced by transformer cooling fins!)
    add_box(bm_alt, (0.0, -0.82, 0.616), (0.36, 0.64, 0.048))
    create_part_mesh("Shroud_ArmorAlt", bm_alt, mat_white_alt, smooth=False, bevel_width=0.005, bevel_segments=1)

    # 2b. Front Transformer-Style Cooling Radiator Fins (Shroud_FrontHeatFins — glows red-hot after firing!)
    bm_fins = bmesh.new()
    # Bank 1 (mid-front: y = -5.85 to -7.15, 13 thin tall transformer cooling fins + header rails)
    add_box(bm_fins, (-0.16, -6.50, 0.585), (0.028, 1.32, 0.032))
    add_box(bm_fins, (0.16, -6.50, 0.585), (0.028, 1.32, 0.032))
    for k in range(13):
        yk = -5.88 - k * 0.104
        add_box(bm_fins, (0.0, yk, 0.625), (0.36, 0.022, 0.115))
    # Bank 2 (muzzle-front: y = -8.28 to -9.06, 9 thin tall transformer cooling fins + header rails)
    add_box(bm_fins, (-0.15, -8.67, 0.556), (0.026, 0.80, 0.030))
    add_box(bm_fins, (0.15, -8.67, 0.556), (0.026, 0.80, 0.030))
    for k in range(9):
        yk = -8.31 - k * 0.090
        add_box(bm_fins, (0.0, yk, 0.594), (0.34, 0.022, 0.105))
    create_part_mesh("Shroud_FrontHeatFins", bm_fins, mat_heat_fins, smooth=False)

    # 3. Clean Frameless Recessed Radiator Louvers (7 wide well-spaced fins, NO outer bezel frame!) (Shroud_RadiatorLouvers)
    bm_louvers = bmesh.new()
    bay_w = 0.46
    z_louver = 0.522
    fin_count = 7
    step = (bay_len - 0.36) / max(1, fin_count - 1)
    for k in range(fin_count):
        yk = bay_y0 - 0.18 - k * step
        add_box(
            bm_louvers,
            (0.0, yk, z_louver),
            (bay_w, 0.145, 0.024),
            rot_euler=(math.radians(-28.0), 0.0, 0.0),
        )

    # Twin recessed steam vent nozzles inside the bay
    for sy in (-3.35, -4.65):
        for sx in (-0.16, 0.16):
            add_cyl(
                bm_louvers,
                (sx, sy, 0.485),
                0.046, 0.036, 0.075, segs=10,
                rot_euler=(math.radians(-20.0), 0.0, 0.0),
            )

    # Twin dark-gunmetal hinge knuckles at rear of the vent bay (y = -2.58, z = 0.575)
    for sx in (-0.18, 0.18):
        add_cyl(bm_louvers, (sx, bay_y0 + 0.02, 0.575), 0.034, 0.034, 0.08, segs=12, rot_euler=(0.0, math.pi * 0.5, 0.0))

    # Dark steel rivets along side cheeks spanning the full 9m barrel
    for side in (-1.0, 1.0):
        ang_center = math.radians(side * 37.5)
        sa, ca = math.sin(ang_center), math.cos(ang_center)
        for r_idx in range(16):
            t = r_idx / 15.0
            yr = -0.60 - r_idx * 0.56
            rr = 0.598 - 0.034 * t
            add_bolt(bm_louvers, (sa * rr, yr, ca * rr), radius=0.019, height=0.019, rot_euler=(0.0, ang_center, 0.0))

    create_part_mesh("Shroud_RadiatorLouvers", bm_louvers, mat_dark_iron, smooth=False)

    # 4. Articulated Hinged Armor Flap / Shutter Door covering the single vent bay (Shroud_VentFlap)
    #    Hinged at (0.0, -2.60, 0.575); swings open ~48 deg outward after firing to release steam!
    bm_flap = bmesh.new()
    # Curved sleek Naval-Blue armor door sitting flush over the vent bay (-2.58 to -5.42)
    add_curved_shroud_shell(bm_flap, bay_y0 + 0.02, bay_y1 - 0.02, 0.542, 0.596, 0.534, 0.588, half_arc_deg=26.0, segs=6)
    # Central stiffening spine rib & corner bolts on the armor flap
    add_box(bm_flap, (0.0, bay_mid, 0.604), (0.12, bay_len - 0.24, 0.028))
    for sx in (-0.18, 0.18):
        for sy in (-2.85, -4.00, -5.15):
            add_bolt(bm_flap, (sx, sy, 0.598), radius=0.018, height=0.016)
    create_part_mesh("Shroud_VentFlap", bm_flap, mat_white_alt, smooth=False, bevel_width=0.005, bevel_segments=1)

    # 5. High-Visibility Orange/Hazard Thermal Accent Band near Muzzle Cuff (Shroud_HazardBand)
    bm_haz = bmesh.new()
    add_box(bm_haz, (0.0, -9.15, 0.564), (0.36, 0.11, 0.028))
    create_part_mesh("Shroud_HazardBand", bm_haz, mat_hazard, smooth=False)

    # 6. Internal Thermal Radiator Glowing Core Strip behind the single vent bay (Shroud_VentGlow)
    bm_glow = bmesh.new()
    add_box(bm_glow, (0.0, bay_mid, 0.486), (0.42, bay_len - 0.18, 0.028))
    create_part_mesh("Shroud_VentGlow", bm_glow, mat_vent_glow, smooth=False)

    blend_path = os.path.join(PARTS_DIR, "barrel_armor_shroud.blend")
    bpy.ops.wm.save_as_mainfile(filepath=blend_path)
    print(f"[BarrelArmorShroud] Saved v4 (single vent bay + hinged armor flap) {blend_path}")

    render_part_preview((4.2, -9.5, 3.4), (0.0, -4.8, 0.55), os.path.join(PARTS_DIR, "preview_barrel_shroud.png"))


if __name__ == "__main__":
    build_barrel_armor_shroud()
