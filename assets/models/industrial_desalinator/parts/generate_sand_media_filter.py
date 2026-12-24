import bpy
import bmesh
import math
import os
import sys
from mathutils import Vector, Matrix, Euler

SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
COMMON_PARTS_DIR = os.path.abspath(os.path.join(SCRIPT_DIR, "..", "..", "common_parts"))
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


def add_uv_sphere(bm, center, radius, u_segs=32, v_segs=16, scale=(1.0, 1.0, 1.0)):
    mat = (
        Matrix.Translation(Vector(center))
        @ Matrix.Diagonal((scale[0], scale[1], scale[2], 1.0))
    )
    bmesh.ops.create_uvsphere(bm, u_segments=u_segs, v_segments=v_segs, radius=radius, matrix=mat)


def add_flange_disk(bm, center, radius, thickness=0.028, bolt_count=8, rot_euler=(0.0, 0.0, 0.0), bolt_r=0.010):
    add_cyl(bm, center, radius, radius, thickness, segs=28, rot_euler=rot_euler)
    rot_m = Euler(rot_euler, 'XYZ').to_matrix()
    c_vec = Vector(center)
    b_rad = radius * 0.78
    for i in range(bolt_count):
        a = 2.0 * math.pi * i / bolt_count
        local_p = Vector((b_rad * math.cos(a), b_rad * math.sin(a), thickness * 0.55))
        world_p = c_vec + rot_m @ local_p
        add_bolt(bm, tuple(world_p), radius=bolt_r, height=bolt_r * 1.15, rot_euler=rot_euler)


def build_sand_media_filter():
    """
    High-Detail Multi-Media Sand Pre-Treatment Pressure Filter Tank
    Local Coordinates (meters, direct world scale = 1.0):
      - Base anchor feet bottom at Z = 0.00m (seats directly on skid deck Z = 0.17m)
      - Main cylindrical shell radius = 0.30m, Z in [0.18, 1.08], dished heads to Z = 1.22m
      - Front bolted inspection manway with davit hinge arm facing -Y at Z = 0.62m
      - Top 6-way multi-port backwash valve head at Z in [1.22, 1.44] (side outlet boss at Z = 1.275m)
    Material Slots:
      - Mat_PartHull   : painted marine-teal pressure vessel body & dished heads
      - Mat_PartIron   : cast-iron manway flange, davit arm, 3 gusseted tripod legs, valve body
      - Mat_PartSteel  : welded girth seam rings, top lifting padeyes, port flanges, cover plate
      - Mat_PartDark   : rubber gasket rings, valve bonnet, handle hub, sight port bezel
      - Mat_PartBrass  : spec nameplate, backwash lever shaft, drain ball valve, test petcock, studs
      - Mat_PartRed    : ergonomic lever grip knob & drain valve handle
    """
    clear_scene()

    mat_hull = make_preview_mat("Mat_PartHull", (0.15, 0.42, 0.50), metallic=0.25, roughness=0.52)
    mat_iron = make_preview_mat("Mat_PartIron", (0.20, 0.22, 0.25), metallic=0.70, roughness=0.52)
    mat_steel = make_preview_mat("Mat_PartSteel", (0.58, 0.62, 0.66), metallic=0.82, roughness=0.35)
    mat_dark = make_preview_mat("Mat_PartDark", (0.12, 0.14, 0.16), metallic=0.45, roughness=0.58)
    mat_brass = make_preview_mat("Mat_PartBrass", (0.80, 0.62, 0.24), metallic=0.86, roughness=0.36)
    mat_red = make_preview_mat("Mat_PartRed", (0.78, 0.16, 0.14), metallic=0.18, roughness=0.48)

    r_tank = 0.30

    # 1. Main Pressure Vessel Shell & Dished Elliptical Heads (Mat_PartHull)
    bm_h = bmesh.new()
    add_cyl(bm_h, (0.0, 0.0, 0.62), r_tank, r_tank, 0.88, segs=36)
    add_uv_sphere(bm_h, (0.0, 0.0, 1.06), r_tank, u_segs=32, v_segs=14, scale=(1.0, 1.0, 0.45))
    add_uv_sphere(bm_h, (0.0, 0.0, 0.18), r_tank, u_segs=32, v_segs=14, scale=(1.0, 1.0, 0.38))
    add_cyl(bm_h, (0.0, 0.0, 0.84), r_tank + 0.008, r_tank + 0.008, 0.036, segs=36)
    add_cyl(bm_h, (0.0, 0.0, 0.38), r_tank + 0.008, r_tank + 0.008, 0.036, segs=36)
    create_part_mesh("SandFilter_VesselBody", bm_h, mat_hull, smooth=True, bevel_width=0.003)

    # 2. Welded Girth Seam Rings, Lifting Padeyes, Manway Cover & Side Port Flanges (Mat_PartSteel)
    bm_s = bmesh.new()
    add_cyl(bm_s, (0.0, 0.0, 1.055), r_tank + 0.009, r_tank + 0.009, 0.022, segs=36)
    add_cyl(bm_s, (0.0, 0.0, 0.185), r_tank + 0.009, r_tank + 0.009, 0.022, segs=36)
    for sx in (-1.0, 1.0):
        add_box(bm_s, (sx * 0.22, 0.0, 1.15), (0.075, 0.024, 0.085), rot_euler=(0.0, sx * 0.38, 0.0))
        add_cyl(bm_s, (sx * 0.24, 0.0, 1.175), 0.020, 0.020, 0.028, segs=16, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    mw_y = -(r_tank + 0.056)
    mw_z = 0.62
    add_cyl(bm_s, (0.0, mw_y, mw_z), 0.125, 0.118, 0.024, segs=28, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    add_cyl(bm_s, (0.0, mw_y - 0.015, mw_z), 0.082, 0.074, 0.016, segs=24, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    add_box(bm_s, (0.0, mw_y - 0.044, mw_z), (0.095, 0.014, 0.014))
    for gx in (-0.042, 0.042):
        add_box(bm_s, (gx, mw_y - 0.028, mw_z), (0.014, 0.032, 0.014))
    add_flange_disk(bm_s, (0.0, 0.0, 1.215), 0.148, thickness=0.028, bolt_count=8, bolt_r=0.010)
    add_cyl(bm_s, (0.0, r_tank + 0.028, 0.37), 0.056, 0.056, 0.068, segs=20, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    add_flange_disk(bm_s, (0.0, r_tank + 0.055, 0.37), 0.088, thickness=0.024, bolt_count=6,
                    rot_euler=(math.pi * 0.5, 0.0, 0.0), bolt_r=0.008)
    create_part_mesh("SandFilter_SteelTrim", bm_s, mat_steel, smooth=False, bevel_width=0.0025)

    # 3. Cast-Iron Manway Neck/Flange, Davit Swing-Arm, 3 Gusseted Tripod Legs & 6-Way Valve Body (Mat_PartIron)
    bm_i = bmesh.new()
    add_cyl(bm_i, (0.0, -(r_tank - 0.005), mw_z), 0.132, 0.132, 0.095, segs=28, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    add_flange_disk(bm_i, (0.0, -(r_tank + 0.035), mw_z), 0.165, thickness=0.030, bolt_count=10,
                    rot_euler=(math.pi * 0.5, 0.0, 0.0), bolt_r=0.010)
    add_box(bm_i, (0.185, -(r_tank + 0.005), mw_z), (0.042, 0.065, 0.105))
    add_cyl(bm_i, (0.185, -(r_tank + 0.035), mw_z), 0.022, 0.022, 0.115, segs=16)
    add_box(bm_i, (0.115, mw_y - 0.026, mw_z + 0.032), (0.155, 0.022, 0.024))
    add_box(bm_i, (0.115, mw_y - 0.026, mw_z - 0.032), (0.155, 0.022, 0.024))
    add_box(bm_i, (0.185, mw_y - 0.012, mw_z), (0.026, 0.052, 0.088))

    for k in range(3):
        a = math.radians(30.0 + k * 120.0)
        ca, sa = math.cos(a), math.sin(a)
        lx, ly = 0.255 * ca, 0.255 * sa
        add_box(bm_i, (lx, ly, 0.14), (0.066, 0.066, 0.26), rot_euler=(0.0, 0.0, a))
        add_box(bm_i, (0.215 * ca, 0.215 * sa, 0.19), (0.11, 0.024, 0.16), rot_euler=(0.0, 0.0, a))
        add_box(bm_i, (0.275 * ca, 0.275 * sa, 0.011), (0.125, 0.125, 0.022), rot_euler=(0.0, 0.0, a))
        for fb in (-0.040, 0.040):
            bx = 0.285 * ca - fb * sa
            by = 0.285 * sa + fb * ca
            add_bolt(bm_i, (bx, by, 0.028), radius=0.010, height=0.012)

    add_cyl(bm_i, (0.0, 0.0, 1.305), 0.122, 0.118, 0.145, segs=24)
    for k in range(6):
        a = k * math.pi / 3.0
        add_box(bm_i, (0.118 * math.cos(a), 0.118 * math.sin(a), 1.305), (0.024, 0.016, 0.115), rot_euler=(0.0, 0.0, a))
    add_cyl(bm_i, (-0.145, 0.0, 1.275), 0.044, 0.044, 0.085, segs=18, rot_euler=(0.0, math.pi * 0.5, 0.0))
    add_flange_disk(bm_i, (-0.182, 0.0, 1.275), 0.068, thickness=0.022, bolt_count=4,
                    rot_euler=(0.0, math.pi * 0.5, 0.0), bolt_r=0.008)
    add_cyl(bm_i, (0.145, 0.0, 1.295), 0.036, 0.036, 0.065, segs=16, rot_euler=(0.0, math.pi * 0.5, 0.0))
    create_part_mesh("SandFilter_CastIronHardware", bm_i, mat_iron, smooth=False, bevel_width=0.003)

    # 4. Multi-Port Valve Bonnet Cap & Waste Sight Dome (Mat_PartDark)
    bm_d = bmesh.new()
    add_cyl(bm_d, (0.0, 0.0, 1.392), 0.132, 0.112, 0.032, segs=24)
    add_cyl(bm_d, (0.0, 0.0, 1.422), 0.056, 0.046, 0.034, segs=20)
    for k in range(6):
        a = k * math.pi / 3.0
        add_bolt(bm_d, (0.108 * math.cos(a), 0.108 * math.sin(a), 1.408), radius=0.008, height=0.010)
    add_cyl(bm_d, (0.182, 0.0, 1.295), 0.032, 0.028, 0.028, segs=16, rot_euler=(0.0, math.pi * 0.5, 0.0))
    create_part_mesh("SandFilter_DarkValveBonnet", bm_d, mat_dark, smooth=False, bevel_width=0.0025)

    # 5. Brass Spec Nameplate, Selector Lever Shaft, Bottom Drain Valve & Pivot Pin (Mat_PartBrass)
    bm_b = bmesh.new()
    add_cyl(bm_b, (0.0, 0.0, 1.452), 0.022, 0.022, 0.034, segs=14)
    add_box(bm_b, (0.0, -0.095, 1.462), (0.024, 0.20, 0.018))
    add_cyl(bm_b, (0.185, -(r_tank + 0.035), mw_z + 0.062), 0.015, 0.015, 0.018, segs=6)
    add_cyl(bm_b, (0.185, -(r_tank + 0.035), mw_z - 0.062), 0.015, 0.015, 0.018, segs=6)
    add_box(bm_b, (0.155, -0.268, 0.94), (0.115, 0.008, 0.068), rot_euler=(0.0, 0.0, 0.52))
    add_cyl(bm_b, (0.0, 0.0, 0.075), 0.034, 0.026, 0.055, segs=14)
    add_cyl(bm_b, (0.0, -0.085, 0.075), 0.020, 0.020, 0.16, segs=12, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    add_cyl(bm_b, (0.0, -0.135, 0.075), 0.028, 0.028, 0.036, segs=6, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    add_cyl(bm_b, (-0.10, -0.06, 1.24), 0.022, 0.022, 0.044, segs=6)
    create_part_mesh("SandFilter_BrassFittings", bm_b, mat_brass, smooth=False, bevel_width=0.002)

    # 6. Red Ergonomic Selector Lever Grip & Drain Ball-Valve Handle (Mat_PartRed)
    bm_r = bmesh.new()
    add_cyl(bm_r, (0.0, -0.205, 1.462), 0.022, 0.018, 0.085, segs=16, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    add_box(bm_r, (0.042, -0.135, 0.105), (0.088, 0.016, 0.012))
    create_part_mesh("SandFilter_RedGrips", bm_r, mat_red, smooth=False, bevel_width=0.0025)

    blend_path = os.path.join(SCRIPT_DIR, "sand_media_filter.blend")
    bpy.ops.wm.save_as_mainfile(filepath=blend_path)
    render_part_preview((1.25, -1.65, 1.15), (0.0, 0.0, 0.72), os.path.join(SCRIPT_DIR, "preview_sand_media_filter.png"))
    print(f"[Part] Saved {blend_path}")


if __name__ == "__main__":
    build_sand_media_filter()
