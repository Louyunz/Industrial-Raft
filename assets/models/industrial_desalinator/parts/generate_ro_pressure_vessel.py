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


def add_hollow_ring_x(bm, center, r_outer, r_inner, depth, segs=28):
    """Hollow ring whose axis is along X."""
    cx, cy, cz = center
    hx = depth * 0.5
    v_f_out, v_f_in, v_b_out, v_b_in = [], [], [], []
    for i in range(segs):
        a = 2.0 * math.pi * i / segs
        ca, sa = math.cos(a), math.sin(a)
        v_f_out.append(bm.verts.new((cx + hx, cy + r_outer * ca, cz + r_outer * sa)))
        v_f_in.append(bm.verts.new((cx + hx, cy + r_inner * ca, cz + r_inner * sa)))
        v_b_out.append(bm.verts.new((cx - hx, cy + r_outer * ca, cz + r_outer * sa)))
        v_b_in.append(bm.verts.new((cx - hx, cy + r_inner * ca, cz + r_inner * sa)))
    for i in range(segs):
        j = (i + 1) % segs
        bm.faces.new((v_f_out[i], v_f_out[j], v_f_in[j], v_f_in[i]))
        bm.faces.new((v_b_in[i], v_b_in[j], v_b_out[j], v_b_out[i]))
        bm.faces.new((v_b_out[i], v_b_out[j], v_f_out[j], v_f_out[i]))
        bm.faces.new((v_f_in[i], v_f_in[j], v_b_in[j], v_b_in[i]))


def build_ro_pressure_vessel():
    """
    High-Detail 8-Inch Industrial FRP Reverse Osmosis Membrane Pressure Vessel
    Local Coordinates (meters, direct world scale = 1.0):
      - Vessel centerline along X axis at (Y=0, Z=0), total length ~2.16m (X in [-1.08, +1.08])
      - Shell outer radius R = 0.165m; saddle foot bottoms at Z = -0.235m
      - Side feed/concentrate Victaulic ports at X = ±0.82m, facing -Z (downward)
      - End permeate ports at X = ±1.06m along X centerline
    Material Slots (auto-remapped on append):
      - Mat_PartVessel : filament-wound white FRP shell with reinforcing bands
      - Mat_PartHull   : center teal identification collar & spec band
      - Mat_PartIron   : forged U-bolt saddle cradles & base mounting plates
      - Mat_PartDark   : rubber isolator cushions, retaining rings, end-cap bearing plates
      - Mat_PartSteel  : Victaulic grooved side-port couplings, clamping rings, stainless hardware
      - Mat_PartBrass  : permeate union hex nuts, bleed petcocks, riveted spec nameplate, bolts
    """
    clear_scene()

    mat_vessel = make_preview_mat("Mat_PartVessel", (0.80, 0.83, 0.86), metallic=0.35, roughness=0.42)
    mat_hull = make_preview_mat("Mat_PartHull", (0.15, 0.42, 0.50), metallic=0.25, roughness=0.52)
    mat_iron = make_preview_mat("Mat_PartIron", (0.20, 0.22, 0.25), metallic=0.70, roughness=0.52)
    mat_dark = make_preview_mat("Mat_PartDark", (0.12, 0.14, 0.16), metallic=0.45, roughness=0.58)
    mat_steel = make_preview_mat("Mat_PartSteel", (0.58, 0.62, 0.66), metallic=0.82, roughness=0.34)
    mat_brass = make_preview_mat("Mat_PartBrass", (0.80, 0.62, 0.24), metallic=0.86, roughness=0.36)

    v_r = 0.165
    v_len = 1.96

    # 1. Filament-Wound FRP Shell + Stepped End-Bell Collars + Reinforcing Ribs
    bm_v = bmesh.new()
    add_cyl(bm_v, (0.0, 0.0, 0.0), v_r, v_r, v_len, segs=36, rot_euler=(0.0, math.pi * 0.5, 0.0))
    for sx in (-1.0, 1.0):
        add_cyl(bm_v, (sx * 0.86, 0.0, 0.0), v_r + 0.015, v_r + 0.015, 0.22, segs=36, rot_euler=(0.0, math.pi * 0.5, 0.0))
        add_cyl(bm_v, (sx * 0.735, 0.0, 0.0), v_r + 0.015, v_r, 0.032, segs=36, rot_euler=(0.0, math.pi * 0.5 * sx, 0.0))
    for rx in (-0.48, -0.24, 0.24, 0.48):
        add_cyl(bm_v, (rx, 0.0, 0.0), v_r + 0.005, v_r + 0.005, 0.022, segs=36, rot_euler=(0.0, math.pi * 0.5, 0.0))
    create_part_mesh("ROVessel_FRPShell", bm_v, mat_vessel, smooth=True, bevel_width=0.003)

    # 2. Center Marine-Teal Identification Band & Raised Trim Rings
    bm_h = bmesh.new()
    add_cyl(bm_h, (0.0, 0.0, 0.0), v_r + 0.006, v_r + 0.006, 0.16, segs=36, rot_euler=(0.0, math.pi * 0.5, 0.0))
    for sx in (-0.088, 0.088):
        add_cyl(bm_h, (sx, 0.0, 0.0), v_r + 0.011, v_r + 0.011, 0.014, segs=36, rot_euler=(0.0, math.pi * 0.5, 0.0))
    create_part_mesh("ROVessel_TealBand", bm_h, mat_hull, smooth=True, bevel_width=0.002)

    # 3. Recessed End-Cap Bearing Plates, Spiral Retaining Rings & Rubber Saddle Pads (Mat_PartDark)
    bm_d = bmesh.new()
    for sx in (-1.0, 1.0):
        ex = sx * (v_len * 0.5)
        add_hollow_ring_x(bm_d, (ex + sx * 0.012, 0.0, 0.0), v_r + 0.017, v_r - 0.018, 0.032, segs=32)
        add_cyl(bm_d, (ex + sx * 0.006, 0.0, 0.0), v_r - 0.014, v_r - 0.014, 0.028, segs=32, rot_euler=(0.0, math.pi * 0.5, 0.0))
        for k in range(6):
            a = k * math.pi / 3.0
            add_box(bm_d, (ex + sx * 0.022, math.cos(a) * 0.085, math.sin(a) * 0.085),
                    (0.014, 0.095, 0.016), rot_euler=(a, 0.0, 0.0))
        add_cyl(bm_d, (ex + sx * 0.032, 0.0, 0.0), 0.056, 0.050, 0.028, segs=24, rot_euler=(0.0, math.pi * 0.5, 0.0))

    for cx in (-0.64, 0.0, 0.64):
        add_cyl(bm_d, (cx, 0.0, 0.0), v_r + 0.012, v_r + 0.012, 0.068, segs=32, rot_euler=(0.0, math.pi * 0.5, 0.0))
    create_part_mesh("ROVessel_EndCapsAndPads", bm_d, mat_dark, smooth=False, bevel_width=0.003)

    # 4. Precision Stainless Steel Victaulic Couplings, Locking Segments & U-Straps (Mat_PartSteel)
    bm_s = bmesh.new()
    for sx in (-1.0, 1.0):
        ex = sx * (v_len * 0.5)
        add_hollow_ring_x(bm_s, (ex + sx * 0.026, 0.0, 0.0), v_r - 0.012, v_r - 0.036, 0.014, segs=32)
        for k in range(3):
            a = math.radians(k * 120.0 + 30.0)
            add_box(bm_s, (ex + sx * 0.032, math.cos(a) * 0.132, math.sin(a) * 0.132),
                    (0.014, 0.044, 0.028), rot_euler=(a, 0.0, 0.0))
        px = sx * 0.82
        add_cyl(bm_s, (px, 0.0, -(v_r + 0.028)), 0.046, 0.046, 0.056, segs=20)
        add_cyl(bm_s, (px, 0.0, -(v_r + 0.055)), 0.058, 0.058, 0.026, segs=20)
        for sy in (-1.0, 1.0):
            add_box(bm_s, (px, sy * 0.064, -(v_r + 0.055)), (0.032, 0.026, 0.028))
            add_bolt(bm_s, (px + 0.020, sy * 0.064, -(v_r + 0.055)), radius=0.008, height=0.012,
                     rot_euler=(0.0, math.pi * 0.5, 0.0))

    for cx in (-0.64, 0.0, 0.64):
        add_cyl(bm_s, (cx, 0.0, 0.0), v_r + 0.020, v_r + 0.020, 0.042, segs=32, rot_euler=(0.0, math.pi * 0.5, 0.0))
        for sy in (-1.0, 1.0):
            add_box(bm_s, (cx, sy * (v_r + 0.038), -0.055), (0.044, 0.038, 0.038))
    create_part_mesh("ROVessel_StainlessHardware", bm_s, mat_steel, smooth=False, bevel_width=0.0025)

    # 5. Cast-Iron Gusseted Saddle Cradles (3 per vessel, foot bottom Z = -0.235m)
    bm_i = bmesh.new()
    for cx in (-0.64, 0.0, 0.64):
        add_box(bm_i, (cx, 0.0, -0.195), (0.072, 0.24, 0.055))
        add_box(bm_i, (cx, 0.0, -0.225), (0.105, 0.29, 0.020))
        for gy in (-0.115, 0.115):
            add_box(bm_i, (cx, gy, -0.178), (0.064, 0.028, 0.078))
        for bx in (-0.036, 0.036):
            for by in (-0.125, 0.125):
                add_bolt(bm_i, (cx + bx, by, -0.208), radius=0.009, height=0.011)
    create_part_mesh("ROVessel_SaddleCradles", bm_i, mat_iron, smooth=False, bevel_width=0.003)

    # 6. Brass Permeate Unions, Radial End-Cap Bolts, Tension Studs & Spec Nameplate (Mat_PartBrass)
    bm_b = bmesh.new()
    for sx in (-1.0, 1.0):
        ex = sx * (v_len * 0.5)
        add_cyl(bm_b, (ex + sx * 0.062, 0.0, 0.0), 0.036, 0.036, 0.048, segs=18, rot_euler=(0.0, math.pi * 0.5, 0.0))
        add_cyl(bm_b, (ex + sx * 0.076, 0.0, 0.0), 0.048, 0.048, 0.024, segs=6, rot_euler=(0.0, math.pi * 0.5, 0.0))
        add_cyl(bm_b, (ex + sx * 0.102, 0.0, 0.0), 0.030, 0.030, 0.034, segs=16, rot_euler=(0.0, math.pi * 0.5, 0.0))
        for k in range(6):
            a = k * math.pi / 3.0 + math.pi / 6.0
            add_bolt(bm_b, (ex + sx * 0.036, math.cos(a) * 0.112, math.sin(a) * 0.112),
                     radius=0.010, height=0.014, rot_euler=(0.0, math.pi * 0.5, 0.0))
        add_cyl(bm_b, (sx * 0.88, 0.0, v_r + 0.028), 0.013, 0.013, 0.026, segs=6)
        add_box(bm_b, (sx * 0.88, 0.015, v_r + 0.042), (0.010, 0.036, 0.010))

    for cx in (-0.64, 0.0, 0.64):
        for sy in (-1.0, 1.0):
            add_cyl(bm_b, (cx, sy * (v_r + 0.042), -0.105), 0.009, 0.009, 0.115, segs=10)
            add_bolt(bm_b, (cx, sy * (v_r + 0.042), -0.028), radius=0.013, height=0.014)

    add_box(bm_b, (0.0, -(v_r + 0.010), 0.0), (0.11, 0.008, 0.056))
    create_part_mesh("ROVessel_BrassFittings", bm_b, mat_brass, smooth=False, bevel_width=0.002)

    blend_path = os.path.join(SCRIPT_DIR, "ro_pressure_vessel.blend")
    bpy.ops.wm.save_as_mainfile(filepath=blend_path)
    render_part_preview((1.65, -1.85, 0.75), (0.0, 0.0, -0.02), os.path.join(SCRIPT_DIR, "preview_ro_pressure_vessel.png"))
    print(f"[Part] Saved {blend_path}")


if __name__ == "__main__":
    build_ro_pressure_vessel()
