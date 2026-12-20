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
    add_hollow_ring_z,
    create_part_mesh,
    render_part_preview,
)


def build_turret_housing():
    """
    Independent high-detail sub-part: Heavy Naval Armored Turret House & Elongated Bustle (v5 Side Energy Grille Spec).
    Local origin (0, 0, 0) = Turret Yaw Pivot center.
    Barrel trunnion pitch pivot is at local (0.0, -0.25, +1.35).
    Key v5 upgrades:
      - Elongated rear turret breech & lowered counterweight bustle tray (extending out to y = +3.95) to balance the 2x barrel!
      - Removed top Status LED & 5-segment Charge Bar from turret roof for a clean battleship profile.
      - Added prominent SIDE ENERGY GRILLES on both turret cheeks (`Turret_SideEnergyGrille`):
        matte black when standby, glowing bright blue + venting blue energy steam when fully charged!
    """
    clear_scene()

    mat_white_main = make_preview_mat("Mat_WhiteArmorMain", (0.784, 0.816, 0.847), metallic=0.05, roughness=0.64)
    mat_white_alt = make_preview_mat("Mat_WhiteArmorAlt", (0.118, 0.247, 0.400), metallic=0.14, roughness=0.52)
    mat_white_warm = make_preview_mat("Mat_WhiteArmorWarm", (0.831, 0.824, 0.792), metallic=0.04, roughness=0.66)
    mat_iron = make_preview_mat("Mat_CastIron", (0.141, 0.157, 0.188), metallic=0.88, roughness=0.45)
    mat_steel = make_preview_mat("Mat_WeatheredSteel", (0.227, 0.251, 0.290), metallic=0.90, roughness=0.38)
    mat_copper = make_preview_mat("Mat_CopperCoil", (0.76, 0.40, 0.18), metallic=0.92, roughness=0.34)
    mat_hazard = make_preview_mat("Mat_HazardYellow", (0.851, 0.467, 0.141), metallic=0.16, roughness=0.50)
    mat_side_grille = make_preview_mat("Mat_SideEnergyGrille", (0.06, 0.08, 0.10), metallic=0.15, roughness=0.22)

    # 1. Primary Matte Grey-White Turret Armor Shell (Turret_ArmorMain)
    bm_main = bmesh.new()
    for sx in (-1.22, 1.22):
        # Elongated main cheek hull (extends back to y = +1.95 to enclose elongated breech!)
        add_box(bm_main, (sx, 0.60, 1.02), (0.82, 2.74, 1.32))
        # Sloped front glacis cheek armor
        add_box(
            bm_main,
            (sx, -1.04, 1.12),
            (0.80, 0.62, 1.08),
            rot_euler=(math.radians(24.0), 0.0, 0.0),
        )
        # Curved trunnion pivot armor shield
        add_cyl(bm_main, (sx * 0.90, -0.25, 1.35), 0.48, 0.45, 0.36, segs=16, rot_euler=(0.0, math.pi * 0.5, 0.0))

    # Elongated rear low-profile armored counterweight deck (extends back to y = +3.92!)
    add_box(bm_main, (0.0, 2.40, 0.48), (2.74, 3.04, 0.30))
    # Rear bulkhead wall separating elongated breech from lowered capacitor bay (at y = +1.68)
    add_box(bm_main, (0.0, 1.68, 1.06), (2.56, 0.28, 1.12))

    # Clean top armored bridge roof over the central breech (no top LED / charge bar clutter!)
    add_box(bm_main, (0.0, 0.72, 1.72), (2.30, 1.66, 0.16))
    create_part_mesh("Turret_ArmorMain", bm_main, mat_white_main, smooth=False, bevel_width=0.008, bevel_segments=1)

    # 2. Naval-Blue Sloped Side-Skirt Plates, Stiffening Ribs & Elongated Counterweight Tray (Turret_ArmorAlt)
    bm_alt = bmesh.new()
    for sx in (-1.0, 1.0):
        # Front cheek panel (y = -0.88 to +0.26)
        add_box(
            bm_alt,
            (sx * 1.66, -0.30, 0.96),
            (0.20, 1.14, 1.06),
            rot_euler=(0.0, math.radians(-14.0 if sx < 0 else 14.0), 0.0),
        )
        # Rear elongated cheek panel (y = +0.30 to +1.96)
        add_box(
            bm_alt,
            (sx * 1.66, 1.14, 0.96),
            (0.20, 1.66, 1.06),
            rot_euler=(0.0, math.radians(-14.0 if sx < 0 else 14.0), 0.0),
        )
        # External vertical structural stiffening ribs
        for ry in (-0.82, -0.25, 0.32, 1.92):
            add_box(
                bm_alt,
                (sx * 1.76, ry, 0.98),
                (0.065, 0.095, 0.96),
                rot_euler=(0.0, math.radians(-14.0 if sx < 0 else 14.0), 0.0),
            )
    # Elongated lowered rear counterweight tray top plate (top at z = 0.64, y = +1.76 to +3.96!)
    add_box(bm_alt, (0.0, 2.86, 0.58), (2.68, 2.22, 0.12))
    # Twin side buttress gussets bracing the elongated rear bustle
    for sx in (-1.22, 1.22):
        add_box(bm_alt, (sx, 2.86, 0.36), (0.24, 2.10, 0.24))
    create_part_mesh("Turret_ArmorAlt", bm_alt, mat_white_alt, smooth=False, bevel_width=0.006, bevel_segments=1)

    # 3. Warm-White Bolted Top Roof Maintenance Hatches (Turret_AccessHatches)
    bm_warm = bmesh.new()
    for sx in (-1.0, 1.0):
        add_box(bm_warm, (sx * 1.18, 0.72, 1.71), (0.54, 0.74, 0.06))
    add_box(bm_warm, (0.0, 0.80, 1.82), (0.86, 0.96, 0.05))
    create_part_mesh("Turret_AccessHatches", bm_warm, mat_white_warm, smooth=False, bevel_width=0.005, bevel_segments=1)

    # 4. Dark Gunmetal Bare-Metal Skeleton, Elevation Rams, & Side Energy Grille Slats (Turret_Mechanism)
    bm_mech = bmesh.new()
    add_cyl(bm_mech, (0.0, 0.0, 0.16), 1.84, 1.76, 0.32, segs=28)
    add_box(bm_mech, (0.0, -0.62, 0.36), (1.42, 1.38, 0.28))

    for sx in (-0.78, 0.78):
        add_cyl(bm_mech, (sx, -0.25, 1.35), 0.36, 0.36, 0.32, segs=20, rot_euler=(0.0, math.pi * 0.5, 0.0))
        add_cyl(bm_mech, (sx * 1.28, -0.25, 1.35), 0.22, 0.22, 0.22, segs=16, rot_euler=(0.0, math.pi * 0.5, 0.0))

        # Thick exposed twin hydraulic elevation rams under the barrel
        add_cyl(
            bm_mech,
            (sx * 0.68, -0.96, 0.72),
            0.135, 0.135, 1.10, segs=16,
            rot_euler=(math.radians(-30.0), 0.0, 0.0),
        )
        add_box(bm_mech, (sx * 0.68, -0.72, 0.34), (0.24, 0.26, 0.22))

    # Prominent SIDE ENERGY GRILLE frames & horizontal slats on BOTH turret cheeks (y = +0.52 to +1.76, z = 0.70..1.28)
    for sx in (-1.0, 1.0):
        rot_cheek = (0.0, math.radians(-14.0 if sx < 0 else 14.0), 0.0)
        # Outer dark gunmetal grille bezel rails (top/bottom/front/rear)
        add_box(bm_mech, (sx * 1.71, 1.14, 1.30), (0.09, 1.34, 0.055), rot_euler=rot_cheek)
        add_box(bm_mech, (sx * 1.85, 1.14, 0.70), (0.09, 1.34, 0.055), rot_euler=rot_cheek)
        add_box(bm_mech, (sx * 1.78, 0.49, 1.00), (0.09, 0.055, 0.64), rot_euler=rot_cheek)
        add_box(bm_mech, (sx * 1.78, 1.79, 1.00), (0.09, 0.055, 0.64), rot_euler=rot_cheek)
        # 5 horizontal dark-metal slatted grille bars shielding the glowing blue energy core!
        for k in range(5):
            gz = 0.79 + k * 0.105
            gx = sx * (1.845 - (gz - 0.70) * math.tan(math.radians(14.0)))
            add_box(bm_mech, (gx, 1.14, gz), (0.055, 1.24, 0.026), rot_euler=rot_cheek)
        # 3 vertical divider ribs across the energy grille
        for gy in (0.82, 1.14, 1.46):
            add_box(bm_mech, (sx * 1.79, gy, 1.00), (0.045, 0.036, 0.56), rot_euler=rot_cheek)

    # Low-profile rear cooling exhaust louver bank on elongated counterweight tail (y = +3.98)
    add_box(bm_mech, (0.0, 3.98, 0.48), (2.16, 0.08, 0.26))
    for gz in (0.42, 0.48, 0.54):
        add_box(bm_mech, (0.0, 4.03, gz), (2.02, 0.06, 0.032), rot_euler=(math.radians(24.0), 0.0, 0.0))

    # Optical fire-control rangefinder pod on right roof
    add_box(bm_mech, (0.88, 0.28, 1.88), (0.38, 0.46, 0.28))
    add_cyl(bm_mech, (0.88, -0.02, 1.90), 0.085, 0.095, 0.24, segs=14, rot_euler=(math.pi * 0.5, 0.0, 0.0))

    create_part_mesh("Turret_Mechanism", bm_mech, mat_iron, smooth=False, bevel_width=0.004, bevel_segments=1)

    # 5. Polished Dark Steel Hydraulic Piston Rods & Handrails (Turret_TrimSteel)
    bm_trim = bmesh.new()
    for sx in (-0.68, 0.68):
        add_cyl(
            bm_trim,
            (sx, -1.24, 1.12),
            0.078, 0.078, 0.72, segs=14,
            rot_euler=(math.radians(-30.0), 0.0, 0.0),
        )
    for sx in (-1.38, 1.38):
        add_cyl(bm_trim, (sx, 0.40, 1.84), 0.026, 0.026, 2.30, segs=8, rot_euler=(math.pi * 0.5, 0.0, 0.0))
        for py in (-0.70, 0.40, 1.50):
            add_cyl(bm_trim, (sx, py, 1.72), 0.026, 0.026, 0.24, segs=8)
    create_part_mesh("Turret_TrimSteel", bm_trim, mat_steel, smooth=False)

    # 6. Heavy Copper HV Feed Conduits routing from Lowered Rear Capacitors into Elongated Breech (Turret_CopperFeeds)
    bm_cop = bmesh.new()
    for sx in (-0.64, 0.64):
        add_cyl(bm_cop, (sx, 1.98, 1.56), 0.058, 0.058, 0.85, segs=12, rot_euler=(math.pi * 0.5, 0.0, 0.0))
        add_hollow_ring_z(bm_cop, (sx, 1.76, 1.56), 0.095, 0.060, 0.06, segs=14)
    create_part_mesh("Turret_CopperFeeds", bm_cop, mat_copper, smooth=True)

    # 7. Black-Yellow Industrial Hazard Accent Bands along Lower Turret Skirt (Turret_HazardTrim)
    bm_haz = bmesh.new()
    add_box(bm_haz, (-1.68, 0.54, 0.42), (0.055, 2.86, 0.13))
    add_box(bm_haz, (1.68, 0.54, 0.42), (0.055, 2.86, 0.13))
    create_part_mesh("Turret_HazardTrim", bm_haz, mat_hazard, smooth=False)

    # 8. Side Energy Grille Emissive Core Panels (Turret_SideEnergyGrille — Black in standby, Glowing Blue when charged!)
    bm_egrille = bmesh.new()
    for sx in (-1.0, 1.0):
        rot_cheek = (0.0, math.radians(-14.0 if sx < 0 else 14.0), 0.0)
        add_box(bm_egrille, (sx * 1.755, 1.14, 1.00), (0.04, 1.24, 0.54), rot_euler=rot_cheek)
    create_part_mesh("Turret_SideEnergyGrille", bm_egrille, mat_side_grille, smooth=False)

    blend_path = os.path.join(PARTS_DIR, "turret_housing.blend")
    bpy.ops.wm.save_as_mainfile(filepath=blend_path)
    print(f"[TurretHousing] Saved v5 (elongated bustle + side energy grilles) {blend_path}")

    render_part_preview((4.6, -4.6, 3.2), (0.0, 0.85, 1.05), os.path.join(PARTS_DIR, "preview_turret_housing.png"))


if __name__ == "__main__":
    build_turret_housing()
