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


def add_uv_sphere(bm, center, radius, u_segs=28, v_segs=14, scale=(1.0, 1.0, 1.0)):
    mat = (
        Matrix.Translation(Vector(center))
        @ Matrix.Diagonal((scale[0], scale[1], scale[2], 1.0))
    )
    bmesh.ops.create_uvsphere(bm, u_segments=u_segs, v_segments=v_segs, radius=radius, matrix=mat)


def build_cartridge_security_filter():
    """
    High-Detail 5-Micron Stainless Steel Security Cartridge Filter Housing
    Local Coordinates (meters, direct world scale = 1.0):
      - Base anchor feet bottom at Z = 0.00m (seats on skid deck Z = 0.17m)
      - Main brushed stainless cylindrical housing R = 0.172m, Z in [0.10, 0.80]
      - Quick-opening Swing-Bolt Clamped Flange Lid at Z = 0.81m (6 hinged swing-eye T-bolts!)
      - Top inlet ANSI flange at Z = 0.94m, lower side outlet flange at Z = 0.19m
    Material Slots:
      - Mat_PartSteel : brushed stainless housing, domed cover, mating flanges, inlet/outlet bosses
      - Mat_PartIron  : cast-iron 3-leg skirt base ring, anchor pads, flange hinge block
      - Mat_PartDark  : EPDM flange gasket, swing-bolt clevis ears
      - Mat_PartBrass : 6 swing-bolt T-bar hand-nuts, top air-vent needle valve, drain plug, nameplate
    """
    clear_scene()

    mat_steel = make_preview_mat("Mat_PartSteel", (0.62, 0.66, 0.70), metallic=0.84, roughness=0.32)
    mat_iron = make_preview_mat("Mat_PartIron", (0.20, 0.22, 0.25), metallic=0.70, roughness=0.52)
    mat_dark = make_preview_mat("Mat_PartDark", (0.12, 0.14, 0.16), metallic=0.45, roughness=0.58)
    mat_brass = make_preview_mat("Mat_PartBrass", (0.80, 0.62, 0.24), metallic=0.86, roughness=0.36)

    r_body = 0.172

    # 1. Brushed Stainless Pressure Housing + Domed Quick-Open Cover + Flanges (Mat_PartSteel)
    bm_s = bmesh.new()
    add_cyl(bm_s, (0.0, 0.0, 0.45), r_body, r_body, 0.68, segs=32)
    add_uv_sphere(bm_s, (0.0, 0.0, 0.12), r_body, u_segs=28, v_segs=12, scale=(1.0, 1.0, 0.34))
    for rz in (0.28, 0.60):
        add_cyl(bm_s, (0.0, 0.0, rz), r_body + 0.006, r_body + 0.006, 0.018, segs=32)

    add_cyl(bm_s, (0.0, 0.0, 0.792), 0.214, 0.214, 0.024, segs=32)
    add_cyl(bm_s, (0.0, 0.0, 0.832), 0.214, 0.214, 0.024, segs=32)
    add_uv_sphere(bm_s, (0.0, 0.0, 0.844), r_body + 0.006, u_segs=28, v_segs=12, scale=(1.0, 1.0, 0.38))
    add_cyl(bm_s, (0.0, 0.0, 0.915), 0.056, 0.056, 0.048, segs=20)
    add_cyl(bm_s, (0.0, 0.0, 0.942), 0.082, 0.082, 0.018, segs=22)
    for k in range(4):
        a = math.radians(45.0 + k * 90.0)
        add_bolt(bm_s, (0.064 * math.cos(a), 0.064 * math.sin(a), 0.955), radius=0.007, height=0.009)

    add_box(bm_s, (0.0, -0.118, 0.912), (0.095, 0.014, 0.014))
    for gx in (-0.042, 0.042):
        add_box(bm_s, (gx, -0.118, 0.888), (0.014, 0.014, 0.044))

    add_cyl(bm_s, (-(r_body + 0.025), 0.0, 0.19), 0.042, 0.042, 0.062, segs=18, rot_euler=(0.0, math.pi * 0.5, 0.0))
    add_cyl(bm_s, (-(r_body + 0.052), 0.0, 0.19), 0.068, 0.068, 0.020, segs=20, rot_euler=(0.0, math.pi * 0.5, 0.0))
    for k in range(4):
        a = math.radians(45.0 + k * 90.0)
        add_bolt(bm_s, (-(r_body + 0.064), 0.052 * math.cos(a), 0.19 + 0.052 * math.sin(a)),
                 radius=0.007, height=0.009, rot_euler=(0.0, math.pi * 0.5, 0.0))
    create_part_mesh("CartridgeFilter_StainlessBody", bm_s, mat_steel, smooth=True, bevel_width=0.0025)

    # 2. Cast-Iron 3-Leg Support Skirt, Anchor Pads & Rear Cover Hinge (Mat_PartIron)
    bm_i = bmesh.new()
    add_cyl(bm_i, (0.0, 0.0, 0.14), r_body + 0.012, r_body + 0.012, 0.036, segs=30)
    for k in range(3):
        a = math.radians(60.0 + k * 120.0)
        ca, sa = math.cos(a), math.sin(a)
        add_box(bm_i, (0.162 * ca, 0.162 * sa, 0.085), (0.044, 0.044, 0.155), rot_euler=(0.0, 0.0, a))
        add_box(bm_i, (0.180 * ca, 0.180 * sa, 0.010), (0.088, 0.088, 0.020), rot_euler=(0.0, 0.0, a))
        add_bolt(bm_i, (0.198 * ca, 0.198 * sa, 0.025), radius=0.009, height=0.010)
    add_box(bm_i, (0.0, 0.222, 0.812), (0.058, 0.048, 0.072))
    create_part_mesh("CartridgeFilter_IronBase", bm_i, mat_iron, smooth=False, bevel_width=0.0025)

    # 3. EPDM Gasket Ring & 6 Swing-Bolt Clevis Ears (Mat_PartDark)
    bm_d = bmesh.new()
    add_cyl(bm_d, (0.0, 0.0, 0.812), 0.208, 0.208, 0.018, segs=32)
    for k in range(6):
        a = math.radians(k * 60.0 + 30.0)
        ca, sa = math.cos(a), math.sin(a)
        add_box(bm_d, (0.218 * ca, 0.218 * sa, 0.778), (0.032, 0.026, 0.028), rot_euler=(0.0, 0.0, a))
        add_box(bm_d, (0.218 * ca, 0.218 * sa, 0.844), (0.032, 0.026, 0.020), rot_euler=(0.0, 0.0, a))
    create_part_mesh("CartridgeFilter_DarkClamps", bm_d, mat_dark, smooth=False, bevel_width=0.002)

    # 4. 6 Brass Swing-Bolt Studs with T-Bar Hand-Nuts, Air-Bleed Valve & Nameplate (Mat_PartBrass)
    bm_b = bmesh.new()
    for k in range(6):
        a = math.radians(k * 60.0 + 30.0)
        ca, sa = math.cos(a), math.sin(a)
        add_cyl(bm_b, (0.224 * ca, 0.224 * sa, 0.822), 0.0085, 0.0085, 0.112, segs=10)
        add_cyl(bm_b, (0.224 * ca, 0.224 * sa, 0.862), 0.015, 0.015, 0.016, segs=6)
        add_cyl(bm_b, (0.224 * ca, 0.224 * sa, 0.876), 0.008, 0.008, 0.056, segs=10,
                rot_euler=(math.pi * 0.5, 0.0, a))

    add_cyl(bm_b, (0.115, 0.0, 0.905), 0.015, 0.015, 0.058, segs=6)
    add_box(bm_b, (0.135, 0.0, 0.935), (0.048, 0.012, 0.012))
    add_cyl(bm_b, (0.0, 0.0, 0.058), 0.020, 0.020, 0.032, segs=6)
    add_box(bm_b, (0.0, -(r_body + 0.006), 0.48), (0.092, 0.006, 0.054))
    create_part_mesh("CartridgeFilter_BrassHardware", bm_b, mat_brass, smooth=False, bevel_width=0.002)

    blend_path = os.path.join(SCRIPT_DIR, "cartridge_security_filter.blend")
    bpy.ops.wm.save_as_mainfile(filepath=blend_path)
    render_part_preview((0.95, -1.20, 0.88), (0.0, 0.0, 0.48), os.path.join(SCRIPT_DIR, "preview_cartridge_security_filter.png"))
    print(f"[Part] Saved {blend_path}")


if __name__ == "__main__":
    build_cartridge_security_filter()
