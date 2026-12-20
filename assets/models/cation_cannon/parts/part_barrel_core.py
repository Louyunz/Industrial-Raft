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
    add_hollow_ring_y,
    create_part_mesh,
    render_part_preview,
)


def add_rail_profile_y(bm, y_start, y_end, angle_rad, r_base, width, height):
    """Add an axial plasma accelerator rail along -Y at radial angle `angle_rad` (0 = +Z)."""
    length = abs(y_end - y_start)
    y_mid = (y_start + y_end) * 0.5
    rx = math.sin(angle_rad)
    rz = math.cos(angle_rad)
    add_box(bm, (rx * r_base, y_mid, rz * r_base), (width, length, height), rot_euler=(0.0, angle_rad, 0.0))


def build_barrel_core():
    """
    Independent high-detail sub-part: Cation Cannon Internal Barrel Core (v3 2x-Length Naval Railgun).
    Local origin (0, 0, 0) = Barrel Trunnion Pitch Pivot.
    Barrel axis runs along -Y (Unity +Z), from breech (y=+0.82) to muzzle (y=-9.60) (~2x length!).
    - 16 equidistant series EM accelerator coils with 3-tier gradient glow (white-gold -> hot orange -> dark crimson).
    - Heavy dark-metal slatted radiator cages & axial clamping bars occluding the coils for deep mechanical layering.
    - Full-length continuous axial plasma rails & ice-blue muzzle convergence core.
    """
    clear_scene()

    mat_iron = make_preview_mat("Mat_CastIron", (0.141, 0.157, 0.188), metallic=0.88, roughness=0.45)
    mat_steel = make_preview_mat("Mat_RailSteel", (0.227, 0.251, 0.290), metallic=0.90, roughness=0.38)
    mat_copper = make_preview_mat("Mat_CopperCoil", (0.76, 0.40, 0.18), metallic=0.92, roughness=0.34)
    mat_ceramic = make_preview_mat("Mat_CeramicInsulator", (0.82, 0.79, 0.72), metallic=0.05, roughness=0.30)
    mat_coil_core = make_preview_mat("Mat_CoilGlowCore", (1.00, 0.94, 0.74), metallic=0.05, roughness=0.16)
    mat_coil_mid = make_preview_mat("Mat_CoilGlowMid", (1.00, 0.44, 0.08), metallic=0.08, roughness=0.20)
    mat_coil_edge = make_preview_mat("Mat_CoilGlowEdge", (0.68, 0.10, 0.04), metallic=0.12, roughness=0.26)
    mat_plasma = make_preview_mat("Mat_PlasmaCore", (0.34, 0.88, 1.00), metallic=0.08, roughness=0.16)

    # 1. Heavy Elongated Gunmetal Breech Block & Internal Structural Spine (Core_SpineFrame)
    bm_spine = bmesh.new()
    # Elongated heavy breech cylinder extending cleanly backward to y = +1.85
    add_cyl(bm_spine, (0.0, 0.62, 0.0), 0.52, 0.56, 1.95, segs=24, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    add_cyl(bm_spine, (0.0, 1.72, 0.0), 0.38, 0.50, 0.32, segs=20, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    add_hollow_ring_y(bm_spine, (0.0, 1.15, 0.0), 0.60, 0.50, 0.14, segs=24)
    add_hollow_ring_y(bm_spine, (0.0, 1.52, 0.0), 0.58, 0.48, 0.12, segs=24)
    for sx in (-0.44, 0.44):
        for sz in (-0.28, 0.28):
            add_cyl(bm_spine, (sx, 0.68, sz), 0.098, 0.098, 2.15, segs=12, rot_euler=(math.pi * 0.5, 0.0, 0.0))
            add_bolt(bm_spine, (sx, 1.78, sz), radius=0.048, height=0.045, rot_euler=(math.pi * 0.5, 0.0, 0.0))

    add_hollow_ring_y(bm_spine, (0.0, -0.34, 0.0), 0.58, 0.34, 0.14, segs=24)

    # 3 longitudinal coolant manifolds at 60, 180, 300 deg running full 9.1m length
    for deg in (60.0, 180.0, 300.0):
        ang = math.radians(deg)
        rx, rz = math.sin(ang), math.cos(ang)
        add_cyl(bm_spine, (rx * 0.44, -4.85, rz * 0.44), 0.046, 0.046, 9.10, segs=12, rot_euler=(math.pi * 0.5, 0.0, 0.0))

    for i in range(18):
        yi = -0.45 - i * 0.51
        add_hollow_ring_y(bm_spine, (0.0, yi, 0.0), 0.22, 0.16, 0.09, segs=18)

    create_part_mesh("Core_SpineFrame", bm_spine, mat_iron, smooth=False, bevel_width=0.005, bevel_segments=1)

    # 2. Axial Continuous Plasma Accelerator Rails + Outer Clamping Guide Bars (Core_PlasmaRails)
    bm_rails = bmesh.new()
    for deg in (0.0, 120.0, 240.0):
        ang = math.radians(deg)
        # Main thick conductor rail beam
        add_rail_profile_y(bm_rails, -0.32, -9.42, ang, r_base=0.255, width=0.115, height=0.090)
        # Inner stepped plasma contact lip
        add_rail_profile_y(bm_rails, -0.32, -9.42, ang, r_base=0.195, width=0.058, height=0.055)
        # Heavy outer dark-metal clamping rail bar OVER the coils (mechanical occlusion slots!)
        add_rail_profile_y(bm_rails, -0.38, -9.30, ang, r_base=0.455, width=0.088, height=0.052)
        for d_off in (-22.0, 22.0):
            ang2 = math.radians(deg + d_off)
            add_rail_profile_y(bm_rails, -0.42, -9.26, ang2, r_base=0.442, width=0.042, height=0.040)

    for deg in (60.0, 180.0, 300.0):
        ang = math.radians(deg)
        add_rail_profile_y(bm_rails, -0.35, -9.36, ang, r_base=0.230, width=0.052, height=0.060)

    create_part_mesh("Core_PlasmaRails", bm_rails, mat_steel, smooth=False, bevel_width=0.004, bevel_segments=1)

    # 3. Equidistant Series EM Accelerator Coils (16 stages along 2x barrel!)
    coil_ys = [-0.68 - i * 0.55 for i in range(16)]

    bm_yokes = bmesh.new()
    bm_copper = bmesh.new()
    bm_ceramic = bmesh.new()
    bm_glow_core = bmesh.new()
    bm_glow_mid = bmesh.new()
    bm_glow_edge = bmesh.new()

    for idx, yc in enumerate(coil_ys):
        t = idx / 15.0
        r_outer = 0.460 - 0.052 * t
        r_mid = 0.394 - 0.040 * t
        r_inner = 0.305 - 0.024 * t

        # Front & rear dark cast-iron magnetic yoke flanges
        add_hollow_ring_y(bm_yokes, (0.0, yc + 0.115, 0.0), r_outer, r_inner - 0.01, 0.046, segs=20)
        add_hollow_ring_y(bm_yokes, (0.0, yc - 0.115, 0.0), r_outer, r_inner - 0.01, 0.046, segs=20)

        # Outer dark-metal slatted radiator cage (12 radial dark steel bars shielding the glowing coil!)
        for k in range(12):
            ang = math.radians(k * 30.0 + 15.0)
            rx, rz = math.sin(ang), math.cos(ang)
            add_box(
                bm_yokes,
                (rx * (r_outer - 0.012), yc, rz * (r_outer - 0.012)),
                (0.044, 0.25, 0.038),
                rot_euler=(0.0, ang, 0.0),
            )

        # Central horizontal fin ring splitting the glowing slot
        add_hollow_ring_y(bm_yokes, (0.0, yc, 0.0), r_outer - 0.008, r_mid + 0.012, 0.026, segs=20)

        # Copper solenoid coil windings nested inside the yokes
        for dy in (-0.068, 0.068):
            add_hollow_ring_y(bm_copper, (0.0, yc + dy, 0.0), r_mid + 0.028, r_inner + 0.012, 0.034, segs=20)

        # Ceramic high-voltage bus insulators at 60, 180, 300 deg
        for deg in (60.0, 180.0, 300.0):
            ang = math.radians(deg)
            rx, rz = math.sin(ang), math.cos(ang)
            add_box(
                bm_ceramic,
                (rx * (r_outer + 0.008), yc, rz * (r_outer + 0.008)),
                (0.064, 0.090, 0.042),
                rot_euler=(0.0, ang, 0.0),
            )

        # 3-tier gradient coil glow (White-Gold inner core -> Hot Orange mid -> Deep Crimson outer edge)
        add_hollow_ring_y(bm_glow_core, (0.0, yc, 0.0), r_inner + 0.016, r_inner - 0.022, 0.064, segs=18)
        for dy in (-0.034, 0.034):
            add_hollow_ring_y(bm_glow_mid, (0.0, yc + dy, 0.0), r_mid + 0.006, r_inner + 0.010, 0.036, segs=18)
        for dy in (-0.076, 0.076):
            add_hollow_ring_y(bm_glow_edge, (0.0, yc + dy, 0.0), r_outer - 0.028, r_mid - 0.015, 0.028, segs=18)

    create_part_mesh("Core_CoilYokes", bm_yokes, mat_iron, smooth=False)
    create_part_mesh("Core_CoilWindings", bm_copper, mat_copper, smooth=True)
    create_part_mesh("Core_CeramicInsulators", bm_ceramic, mat_ceramic, smooth=False)
    create_part_mesh("Core_CoilGlowCore", bm_glow_core, mat_coil_core, smooth=True)
    create_part_mesh("Core_CoilGlowMid", bm_glow_mid, mat_coil_mid, smooth=True)
    create_part_mesh("Core_CoilGlowEdge", bm_glow_edge, mat_coil_edge, smooth=True)

    # 4. Central Continuous Ice-Blue Ion Channel Core (Core_IonChannel)
    bm_ion = bmesh.new()
    add_cyl(bm_ion, (0.0, -4.92, 0.0), 0.120, 0.095, 9.15, segs=16, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    create_part_mesh("Core_IonChannel", bm_ion, mat_plasma, smooth=True)

    # 5. Heavy Dark Gunmetal Muzzle Focusing Crown at y = -9.55 (Core_MuzzleCrown)
    bm_muzzle = bmesh.new()
    add_hollow_ring_y(bm_muzzle, (0.0, -9.28, 0.0), 0.45, 0.21, 0.22, segs=24)
    add_hollow_ring_y(bm_muzzle, (0.0, -9.52, 0.0), 0.40, 0.23, 0.18, segs=24)
    for deg in (60.0, 180.0, 300.0):
        ang = math.radians(deg)
        rx, rz = math.sin(ang), math.cos(ang)
        add_box(
            bm_muzzle,
            (rx * 0.35, -9.48, rz * 0.35),
            (0.095, 0.56, 0.105),
            rot_euler=(0.0, ang, 0.0),
        )
    create_part_mesh("Core_MuzzleCrown", bm_muzzle, mat_iron, smooth=False, bevel_width=0.005, bevel_segments=1)

    # 6. Ice-Blue Muzzle Plasma Orb at y = -9.55 (Core_MuzzleGlow)
    bm_mglow = bmesh.new()
    bmesh.ops.create_uvsphere(
        bm_mglow, u_segments=16, v_segments=12, radius=0.17,
        matrix=Matrix.Translation((0.0, -9.55, 0.0)),
    )
    create_part_mesh("Core_MuzzleGlow", bm_mglow, mat_plasma, smooth=True)

    blend_path = os.path.join(PARTS_DIR, "barrel_core.blend")
    bpy.ops.wm.save_as_mainfile(filepath=blend_path)
    print(f"[BarrelCore] Saved v3 (2x length) {blend_path}")

    render_part_preview((4.2, -9.5, 3.0), (0.0, -4.8, 0.0), os.path.join(PARTS_DIR, "preview_barrel_core.png"))


if __name__ == "__main__":
    build_barrel_core()
