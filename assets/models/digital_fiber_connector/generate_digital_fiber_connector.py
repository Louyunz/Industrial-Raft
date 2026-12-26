"""
Blender 5.x generator for ME Fiber Connector tool (IR_Tool_DigitalFiberConnector, 29068).
Handheld industrial optical fiber splicer/crimper (~0.24m).
"""

import math
import os
import sys
import bmesh

SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
MODELS_ROOT = os.path.dirname(SCRIPT_DIR)
if MODELS_ROOT not in sys.path:
    sys.path.insert(0, MODELS_ROOT)

from digital_storage_common import (
    clear_scene, make_mat, add_box_u, add_cyl_u, add_sphere_u, add_bolt_u, add_tube_u,
    finalize_obj, bake_contact_ao, export_blend_and_obj,
)

OUT_BLEND = os.path.join(SCRIPT_DIR, "digital_fiber_connector.blend")
OUT_OBJ = os.path.join(SCRIPT_DIR, "digital_fiber_connector.obj")
OUT_AO = os.path.join(SCRIPT_DIR, "digital_fiber_connector_ao.png")


def main():
    clear_scene()

    mat_grip = make_mat("Mat_Grip", (0.12, 0.15, 0.19), metallic=0.14, roughness=0.68)
    mat_steel = make_mat("Mat_Steel", (0.58, 0.64, 0.70), metallic=0.88, roughness=0.28)
    mat_dark = make_mat("Mat_DarkMetal", (0.20, 0.25, 0.30), metallic=0.72, roughness=0.44)
    mat_brass = make_mat("Mat_Brass", (0.86, 0.66, 0.24), metallic=0.88, roughness=0.28)
    mat_cyan = make_mat("Mat_FiberCyan", (0.10, 0.90, 1.00), metallic=0.08, roughness=0.16,
                        emission=(0.08, 0.88, 1.00), emission_strength=4.5)

    bake_objs = []
    dyn_objs = []

    # 1. Ergonomic ribbed handle
    bm_grip = bmesh.new()
    add_box_u(bm_grip, (0.0, -0.055, -0.015), (0.044, 0.145, 0.054), bevel=0.010, rot_u=(10.0, 0.0, 0.0))
    for i in range(4):
        yy = -0.10 + i * 0.024
        add_box_u(bm_grip, (0.0, yy, -0.016), (0.050, 0.010, 0.058), bevel=0.003, rot_u=(10.0, 0.0, 0.0))
    # Rear battery cap bumper
    add_box_u(bm_grip, (0.0, -0.130, -0.028), (0.052, 0.022, 0.060), bevel=0.005, rot_u=(10.0, 0.0, 0.0))
    finalize_obj("FiberTool_Grip", bm_grip, mat_grip, bake_objs)

    # 2. Machined steel splicing head & precision clamping jaws
    bm_steel = bmesh.new()
    add_box_u(bm_steel, (0.0, 0.048, 0.028), (0.062, 0.072, 0.125), bevel=0.010)
    # Upper & lower twin splicing jaws protruding toward +Z
    add_box_u(bm_steel, (-0.019, 0.056, 0.118), (0.014, 0.036, 0.068), bevel=0.003)
    add_box_u(bm_steel, (0.019, 0.056, 0.118), (0.014, 0.036, 0.068), bevel=0.003)
    # Spool side bracket plates
    for sx in (-0.042, 0.042):
        add_cyl_u(bm_steel, (sx, 0.046, -0.022), 0.036, 0.036, 0.010, segs=20, axis_u='X')
    add_bolt_u(bm_steel, (0.049, 0.046, -0.022), radius=0.010, depth=0.010, axis_u='X')
    add_bolt_u(bm_steel, (-0.049, 0.046, -0.022), radius=0.010, depth=0.010, axis_u='X')
    finalize_obj("FiberTool_Head", bm_steel, mat_steel, bake_objs)

    # 3. Dark housing collar & trigger
    bm_dark = bmesh.new()
    add_box_u(bm_dark, (0.0, 0.012, 0.016), (0.056, 0.026, 0.095), bevel=0.005)
    add_box_u(bm_dark, (0.0, -0.008, 0.024), (0.020, 0.034, 0.022), bevel=0.004)
    # Top sight hood
    add_box_u(bm_dark, (0.0, 0.092, 0.032), (0.044, 0.024, 0.072), bevel=0.005)
    finalize_obj("FiberTool_Housing", bm_dark, mat_dark, bake_objs)

    # 4. Brass optical connector ferrule tip
    bm_brass = bmesh.new()
    add_cyl_u(bm_brass, (0.0, 0.056, 0.145), 0.014, 0.009, 0.036, segs=16, axis_u='Z')
    add_cyl_u(bm_brass, (0.0, 0.056, 0.104), 0.019, 0.019, 0.020, segs=16, axis_u='Z')
    finalize_obj("FiberTool_Ferrule", bm_brass, mat_brass, bake_objs)

    # 5. Dynamic glowing cyan optical fiber spool coil, guide arc & laser alignment sight
    bm_cyan = bmesh.new()
    add_cyl_u(bm_cyan, (0.0, 0.046, -0.022), 0.028, 0.028, 0.074, segs=22, axis_u='X')
    # Fiber tail arcing from spool to ferrule jaws
    pts = []
    for i in range(10):
        t = i / 9.0
        yy = 0.072 + math.sin(t * math.pi) * 0.034
        zz = -0.022 + t * 0.180
        pts.append((0.0, yy, zz))
    add_tube_u(bm_cyan, pts, 0.006, segs=8)
    # Front glowing emitter tip + alignment dot
    add_sphere_u(bm_cyan, (0.0, 0.056, 0.168), 0.011, segs=14, rings=10)
    add_box_u(bm_cyan, (0.0, 0.098, 0.070), (0.024, 0.012, 0.014), bevel=0.002)
    finalize_obj("FiberTool_Glow", bm_cyan, mat_cyan, dyn_objs)

    bake_contact_ao(bake_objs, [mat_grip, mat_steel, mat_dark, mat_brass], OUT_AO, res=512, samples=16)
    export_blend_and_obj(OUT_BLEND, OUT_OBJ, bake_objs + dyn_objs)


if __name__ == "__main__":
    main()
