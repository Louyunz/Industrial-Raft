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


def build_gate_valve():
    """
    High-Detail Flanged Industrial OS&Y Rising-Stem Gate Valve
    Local Coordinates (meters, direct world scale = 1.0):
      - Pipe flow axis along Y (flange-to-flange face distance = 0.18m, Y in [-0.09, +0.09])
      - Pipe centerline at (X=0, Z=0)
      - Bonnet, yoke pillars & spoked red handwheel rise along +Z (handwheel at Z = +0.205m)
    Material Slots:
      - Mat_PartIron  : flanged cast-iron valve body, bolted oval bonnet, yoke arch
      - Mat_PartBrass : rising threaded stem, packing gland nut, bonnet stud nuts
      - Mat_PartRed   : 5-spoke cast-iron handwheel rim & spokes
    """
    clear_scene()

    mat_iron = make_preview_mat("Mat_PartIron", (0.20, 0.22, 0.25), metallic=0.70, roughness=0.52)
    mat_brass = make_preview_mat("Mat_PartBrass", (0.80, 0.62, 0.24), metallic=0.86, roughness=0.36)
    mat_red = make_preview_mat("Mat_PartRed", (0.78, 0.16, 0.14), metallic=0.22, roughness=0.46)

    # 1. Cast-Iron Flanged Gate Body, Bolted Bonnet & Twin Yoke Pillars (Mat_PartIron)
    bm_i = bmesh.new()
    # Main flow bore barrel along Y
    add_cyl(bm_i, (0.0, 0.0, 0.0), 0.048, 0.048, 0.175, segs=22, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    # Central wedge-gate pocket belly
    add_cyl(bm_i, (0.0, 0.0, 0.015), 0.056, 0.052, 0.115, segs=20)
    # Twin ANSI mating end-flanges at Y = ±0.082m with 4 hex bolts each
    for sy in (-1.0, 1.0):
        add_cyl(bm_i, (0.0, sy * 0.082, 0.0), 0.082, 0.082, 0.020, segs=24, rot_euler=(math.pi * 0.5, 0.0, 0.0))
        for k in range(4):
            a = math.radians(45.0 + k * 90.0)
            add_bolt(bm_i, (0.062 * math.cos(a), sy * 0.094, 0.062 * math.sin(a)),
                     radius=0.007, height=0.009, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    # Bolted oval bonnet flange at Z = +0.072m
    add_box(bm_i, (0.0, 0.0, 0.072), (0.118, 0.086, 0.022))
    add_cyl(bm_i, (0.0, 0.0, 0.105), 0.036, 0.028, 0.048, segs=18)
    # Twin OS&Y yoke pillars + top yoke nut boss (Z: 0.11 .. 0.19)
    for sx in (-0.042, 0.042):
        add_box(bm_i, (sx, 0.0, 0.145), (0.014, 0.018, 0.082))
    add_box(bm_i, (0.0, 0.0, 0.182), (0.098, 0.026, 0.022))
    create_part_mesh("GateValve_CastBody", bm_i, mat_iron, smooth=False, bevel_width=0.0025)

    # 2. Brass Rising Threaded Stem, Packing Gland & Bonnet Bolts (Mat_PartBrass)
    bm_b = bmesh.new()
    # Rising stem shaft extending through yoke up to Z = 0.235m
    add_cyl(bm_b, (0.0, 0.0, 0.172), 0.011, 0.011, 0.125, segs=14)
    # Hex packing gland follower & top retention nut
    add_cyl(bm_b, (0.0, 0.0, 0.132), 0.022, 0.022, 0.020, segs=6)
    add_cyl(bm_b, (0.0, 0.0, 0.218), 0.018, 0.018, 0.016, segs=6)
    # 4 brass bonnet bolts
    for bx in (-0.044, 0.044):
        for by in (-0.028, 0.028):
            add_bolt(bm_b, (bx, by, 0.088), radius=0.007, height=0.009)
    create_part_mesh("GateValve_BrassStem", bm_b, mat_brass, smooth=False, bevel_width=0.0015)

    # 3. 5-Spoke Cast Red Handwheel (at Z = 0.205m, R = 0.082m, Mat_PartRed)
    bm_r = bmesh.new()
    r_hw = 0.082
    hz = 0.205
    segs = 20
    for i in range(segs):
        a0 = 2.0 * math.pi * i / segs
        a1 = 2.0 * math.pi * (i + 1) / segs
        p0 = Vector((r_hw * math.cos(a0), r_hw * math.sin(a0), hz))
        p1 = Vector((r_hw * math.cos(a1), r_hw * math.sin(a1), hz))
        dv = p1 - p0
        mid = (p0 + p1) * 0.5
        quat = Vector((0.0, 0.0, 1.0)).rotation_difference(dv.normalized())
        bmesh.ops.create_cone(bm_r, cap_ends=True, cap_tris=False, segments=10,
                              radius1=0.0095, radius2=0.0095, depth=dv.length * 1.12,
                              matrix=Matrix.Translation(mid) @ quat.to_matrix().to_4x4())
    for k in range(5):
        a = 2.0 * math.pi * k / 5.0
        mid = Vector((r_hw * 0.5 * math.cos(a), r_hw * 0.5 * math.sin(a), hz))
        p_dir = Vector((math.cos(a), math.sin(a), 0.0))
        quat = Vector((0.0, 0.0, 1.0)).rotation_difference(p_dir)
        bmesh.ops.create_cone(bm_r, cap_ends=True, cap_tris=False, segments=8,
                              radius1=0.0075, radius2=0.0065, depth=r_hw,
                              matrix=Matrix.Translation(mid) @ quat.to_matrix().to_4x4())
    add_cyl(bm_r, (0.0, 0.0, hz), 0.022, 0.022, 0.020, segs=14)
    create_part_mesh("GateValve_RedHandwheel", bm_r, mat_red, smooth=False, bevel_width=0.002)

    blend_path = os.path.join(SCRIPT_DIR, "gate_valve.blend")
    bpy.ops.wm.save_as_mainfile(filepath=blend_path)
    render_part_preview((0.35, -0.40, 0.30), (0.0, 0.0, 0.08), os.path.join(SCRIPT_DIR, "preview_gate_valve.png"))
    print(f"[Part] Saved {blend_path}")


if __name__ == "__main__":
    build_gate_valve()
