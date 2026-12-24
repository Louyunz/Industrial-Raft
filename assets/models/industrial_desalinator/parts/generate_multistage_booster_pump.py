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
    add_hollow_ring_y,
    create_part_mesh,
    render_part_preview,
)


def add_curved_arch_guard(bm, center, r_inner, r_outer, length_y, start_deg=20.0, end_deg=160.0, segs=18):
    """Build a true arched sheet-metal coupling safety shroud along Y."""
    cx, cy, cz = center
    hy = length_y * 0.5
    pts_in_f, pts_out_f, pts_in_b, pts_out_b = [], [], [], []
    for i in range(segs + 1):
        a = math.radians(start_deg + (end_deg - start_deg) * (i / float(segs)))
        ca, sa = math.cos(a), math.sin(a)
        pts_in_f.append(bm.verts.new((cx + r_inner * ca, cy - hy, cz + r_inner * sa)))
        pts_out_f.append(bm.verts.new((cx + r_outer * ca, cy - hy, cz + r_outer * sa)))
        pts_in_b.append(bm.verts.new((cx + r_inner * ca, cy + hy, cz + r_inner * sa)))
        pts_out_b.append(bm.verts.new((cx + r_outer * ca, cy + hy, cz + r_outer * sa)))
    for i in range(segs):
        bm.faces.new((pts_out_f[i], pts_out_f[i + 1], pts_out_b[i + 1], pts_out_b[i]))
        bm.faces.new((pts_in_b[i], pts_in_b[i + 1], pts_in_f[i + 1], pts_in_f[i]))
        bm.faces.new((pts_in_f[i], pts_out_f[i], pts_out_f[i + 1], pts_in_f[i + 1]))
        bm.faces.new((pts_out_b[i], pts_in_b[i], pts_in_b[i + 1], pts_out_b[i + 1]))
    # Cap left & right edges
    bm.faces.new((pts_in_f[0], pts_in_b[0], pts_out_b[0], pts_out_f[0]))
    bm.faces.new((pts_out_f[-1], pts_out_b[-1], pts_in_b[-1], pts_in_f[-1]))


def build_multistage_booster_pump():
    """
    High-Detail Multi-Stage High-Pressure RO Centrifugal Booster Pump Head + Coupling Guard
    Local Coordinates (meters, direct world scale = 1.0):
      - Shaft centerline along Y axis at (X=0, Z=0) (aligns directly with electric_motor.blend!)
      - Mounting foot bottom at Z = -0.223m (flush on pump pedestal top Z = 0.267m when placed at Z = 0.49m)
      - Pump stack spans Y in [-0.46, -0.10]; coupling guard spans Y in [-0.10, +0.06]
      - Front suction inlet flange at Y = -0.46m; top high-pressure discharge flange at (X=0, Y=-0.30, Z=+0.195m)
    Material Slots:
      - Mat_PartSteel  : 6 machined stainless diffuser stage rings, top discharge nozzle & ANSI flange
      - Mat_PartIron   : cast-iron suction/discharge volute heads, ribbed bearing housing, mounting feet
      - Mat_PartDark   : inter-stage O-ring seal bands, mechanical seal gland, bearing end-caps
      - Mat_PartBrass  : 4 heavy tie-rod studs with double hex nuts, oil-level sight cup, grease zerk, drain plug
      - Mat_PartYellow : sculpted curved sheet-metal safety coupling guard with folded mounting flanges
    """
    clear_scene()

    mat_steel = make_preview_mat("Mat_PartSteel", (0.62, 0.66, 0.70), metallic=0.84, roughness=0.32)
    mat_iron = make_preview_mat("Mat_PartIron", (0.20, 0.22, 0.25), metallic=0.70, roughness=0.52)
    mat_dark = make_preview_mat("Mat_PartDark", (0.12, 0.14, 0.16), metallic=0.45, roughness=0.58)
    mat_brass = make_preview_mat("Mat_PartBrass", (0.80, 0.62, 0.24), metallic=0.86, roughness=0.36)
    mat_yellow = make_preview_mat("Mat_PartYellow", (0.86, 0.66, 0.14), metallic=0.18, roughness=0.48)

    # 1. Precision 6-Stage Machined Stainless Diffuser Stack + Top Discharge ANSI Flange (Mat_PartSteel)
    bm_s = bmesh.new()
    for st in range(6):
        sy = -0.175 - st * 0.042
        add_cyl(bm_s, (0.0, sy, 0.0), 0.146, 0.146, 0.033, segs=32, rot_euler=(math.pi * 0.5, 0.0, 0.0))
        # Subtle machined cooling lip at each stage seam
        add_cyl(bm_s, (0.0, sy, 0.0), 0.153, 0.153, 0.008, segs=32, rot_euler=(math.pi * 0.5, 0.0, 0.0))

    # Top high-pressure discharge riser + 4-bolt ANSI flange (at Y = -0.30, Z = +0.185)
    add_cyl(bm_s, (0.0, -0.30, 0.152), 0.052, 0.048, 0.068, segs=22)
    add_cyl(bm_s, (0.0, -0.30, 0.192), 0.086, 0.086, 0.022, segs=24)
    for k in range(4):
        a = math.radians(45.0 + k * 90.0)
        add_bolt(bm_s, (0.066 * math.cos(a), -0.30 + 0.066 * math.sin(a), 0.207), radius=0.008, height=0.011)

    # Front suction ANSI flange boss (at Y = -0.455)
    add_cyl(bm_s, (0.0, -0.448, 0.0), 0.082, 0.082, 0.022, segs=24, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    for k in range(4):
        a = math.radians(45.0 + k * 90.0)
        add_bolt(bm_s, (0.062 * math.cos(a), -0.462, 0.062 * math.sin(a)), radius=0.008, height=0.010,
                 rot_euler=(math.pi * 0.5, 0.0, 0.0))
    create_part_mesh("BoosterPump_DiffuserStack", bm_s, mat_steel, smooth=True, bevel_width=0.002)

    # 2. Cast-Iron Volute End-Casings, Ribbed Bearing Pedestal & Gusseted Mounting Feet (Mat_PartIron)
    bm_i = bmesh.new()
    # Front Suction End-Volute Casing (Y: -0.44 .. -0.395)
    add_cyl(bm_i, (0.0, -0.415, 0.0), 0.168, 0.158, 0.046, segs=32, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    # Rear Discharge/Seal End-Casing (Y: -0.155 .. -0.115)
    add_cyl(bm_i, (0.0, -0.135, 0.0), 0.168, 0.162, 0.042, segs=32, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    # 4 corner cast tie-rod ears on both end-casings
    for ey in (-0.415, -0.135):
        for tb in range(4):
            a = math.radians(45.0 + tb * 90.0)
            add_cyl(bm_i, (0.168 * math.cos(a), ey, 0.168 * math.sin(a)), 0.024, 0.024, 0.044, segs=16,
                    rot_euler=(math.pi * 0.5, 0.0, 0.0))
    # 6 radial cast stiffening ribs on front volute face
    for k in range(6):
        a = k * math.pi / 3.0
        add_box(bm_i, (0.112 * math.cos(a), -0.432, 0.112 * math.sin(a)), (0.072, 0.016, 0.014), rot_euler=(0.0, -a, 0.0))

    # Rear Bearing Housing & Mechanical Seal Lantern (Y: -0.115 .. -0.055)
    add_cyl(bm_i, (0.0, -0.088, 0.0), 0.095, 0.082, 0.056, segs=24, rot_euler=(math.pi * 0.5, 0.0, 0.0))

    # Heavy Gusseted Cast-Iron Mounting Feet (foot bottoms at Z = -0.223m!)
    for fy in (-0.415, -0.135):
        # Vertical saddle web from casing down to foot pad
        add_box(bm_i, (0.0, fy, -0.168), (0.26, 0.046, 0.095))
        # Wide bolted footpad (Z: -0.223 .. -0.199)
        add_box(bm_i, (0.0, fy, -0.211), (0.34, 0.082, 0.024))
        # Triangular-style side stiffening gussets + 2 hex anchor bolts per side
        for sx in (-1.0, 1.0):
            add_box(bm_i, (sx * 0.132, fy, -0.165), (0.024, 0.068, 0.082))
            add_bolt(bm_i, (sx * 0.145, fy, -0.193), radius=0.011, height=0.013)
    create_part_mesh("BoosterPump_CastIronCasings", bm_i, mat_iron, smooth=False, bevel_width=0.003)

    # 3. Inter-Stage Elastomer Seal Rings & Mechanical Seal Gland (Mat_PartDark)
    bm_d = bmesh.new()
    for st in range(5):
        sy = -0.196 - st * 0.042
        add_cyl(bm_d, (0.0, sy, 0.0), 0.149, 0.149, 0.010, segs=32, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    add_hollow_ring_y(bm_d, (0.0, -0.056, 0.0), 0.078, 0.046, 0.018, segs=22)
    create_part_mesh("BoosterPump_SealsAndGlands", bm_d, mat_dark, smooth=False, bevel_width=0.002)

    # 4. 4 Heavy Brass Tie-Rods with Double Hex Locknuts, Oil Sight Cup & Drain Plug (Mat_PartBrass)
    bm_b = bmesh.new()
    for tb in range(4):
        a = math.radians(45.0 + tb * 90.0)
        tx, tz = 0.168 * math.cos(a), 0.168 * math.sin(a)
        add_cyl(bm_b, (tx, -0.275, tz), 0.0105, 0.0105, 0.345, segs=12, rot_euler=(math.pi * 0.5, 0.0, 0.0))
        for ny in (-0.445, -0.105):
            add_cyl(bm_b, (tx, ny, tz), 0.018, 0.018, 0.016, segs=6, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    # Brass bearing oil-level sight cup (+X side of bearing housing) & top grease nipple
    add_cyl(bm_b, (0.105, -0.088, -0.02), 0.014, 0.014, 0.036, segs=12, rot_euler=(0.0, math.pi * 0.5, 0.0))
    add_cyl(bm_b, (0.118, -0.088, 0.002), 0.015, 0.015, 0.032, segs=14)
    add_cyl(bm_b, (0.0, -0.088, 0.098), 0.009, 0.007, 0.022, segs=8)
    # Bottom brass casing drain hex plug
    add_cyl(bm_b, (0.0, -0.415, -0.165), 0.015, 0.015, 0.024, segs=6)
    create_part_mesh("BoosterPump_BrassHardware", bm_b, mat_brass, smooth=False, bevel_width=0.0018)

    # 5. Sculpted Arched Sheet-Metal Safety Coupling Guard (Mat_PartYellow)
    #    Spans Y in [-0.05, +0.06], cleanly arches over Desal_PumpRotor (R=0.092m) without hiding it!
    bm_y = bmesh.new()
    # Two arched safety bands with an open inspection window in the middle so the spinning brass coupling stays visible!
    add_curved_arch_guard(bm_y, (0.0, -0.032, 0.0), 0.118, 0.128, 0.042, start_deg=0.0, end_deg=180.0, segs=20)
    add_curved_arch_guard(bm_y, (0.0, +0.042, 0.0), 0.118, 0.128, 0.042, start_deg=0.0, end_deg=180.0, segs=20)
    # 3 longitudinal guard bars connecting front & rear arches (protective cage effect)
    for deg in (25.0, 90.0, 155.0):
        a = math.radians(deg)
        add_box(bm_y, (0.123 * math.cos(a), 0.005, 0.123 * math.sin(a)), (0.012, 0.116, 0.012), rot_euler=(0.0, -a, 0.0))
    # Vertical side legs + folded bolted mounting tabs seated flush at Z = -0.223m
    for sx in (-1.0, 1.0):
        add_box(bm_y, (sx * 0.123, 0.005, -0.105), (0.012, 0.116, 0.215))
        add_box(bm_y, (sx * 0.145, 0.005, -0.217), (0.046, 0.116, 0.012))
        for by in (-0.032, 0.042):
            add_bolt(bm_y, (sx * 0.152, by, -0.207), radius=0.007, height=0.008)
    create_part_mesh("BoosterPump_SafetyGuard", bm_y, mat_yellow, smooth=False, bevel_width=0.002)

    blend_path = os.path.join(SCRIPT_DIR, "multistage_booster_pump.blend")
    bpy.ops.wm.save_as_mainfile(filepath=blend_path)
    render_part_preview((0.72, -0.88, 0.42), (0.0, -0.22, -0.02), os.path.join(SCRIPT_DIR, "preview_multistage_booster_pump.png"))
    print(f"[Part] Saved {blend_path}")


if __name__ == "__main__":
    build_multistage_booster_pump()
