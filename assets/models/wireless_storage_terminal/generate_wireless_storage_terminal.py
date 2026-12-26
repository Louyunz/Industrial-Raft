"""
Blender 5.x generator for Wireless Storage Terminal (IR_Tool_WirelessStorageTerminal, 29064).
Rugged industrial handheld wireless tablet (~0.20m x 0.25m).
Dynamic single-material objects: Tablet_Screen, Tablet_StatusLed (exact match to decorator lookup).
"""

import os
import sys
import bmesh

SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
MODELS_ROOT = os.path.dirname(SCRIPT_DIR)
if MODELS_ROOT not in sys.path:
    sys.path.insert(0, MODELS_ROOT)

from digital_storage_common import (
    clear_scene, make_mat, add_box_u, add_cyl_u, add_sphere_u, add_bolt_u,
    finalize_obj, bake_contact_ao, export_blend_and_obj,
)

OUT_BLEND = os.path.join(SCRIPT_DIR, "wireless_storage_terminal.blend")
OUT_OBJ = os.path.join(SCRIPT_DIR, "wireless_storage_terminal.obj")
OUT_AO = os.path.join(SCRIPT_DIR, "wireless_storage_terminal_ao.png")


def main():
    clear_scene()

    mat_casing = make_mat("Mat_Casing", (0.14, 0.18, 0.22), metallic=0.38, roughness=0.50)
    mat_bumper = make_mat("Mat_Bumper", (0.09, 0.11, 0.14), metallic=0.10, roughness=0.72)
    mat_trim = make_mat("Mat_Trim", (0.50, 0.56, 0.64), metallic=0.84, roughness=0.28)
    mat_screen = make_mat("Mat_Screen", (0.08, 0.76, 0.94), metallic=0.06, roughness=0.18,
                          emission=(0.08, 0.72, 0.92), emission_strength=2.8)
    mat_led = make_mat("Mat_StatusLed", (0.18, 0.96, 0.60), metallic=0.06, roughness=0.18,
                       emission=(0.16, 0.94, 0.56), emission_strength=4.5)

    bake_objs = []
    dyn_objs = []

    # 1. Main ruggedized tablet chassis (front faces -Z in Unity to match MetalDetector hand mount orientation!)
    bm_casing = bmesh.new()
    add_box_u(bm_casing, (0.0, 0.0, 0.0), (0.194, 0.246, 0.030), bevel=0.008)
    # Rear battery pack ridge
    add_box_u(bm_casing, (0.0, -0.02, 0.018), (0.145, 0.160, 0.016), bevel=0.005)
    finalize_obj("Tablet_Body", bm_casing, mat_casing, bake_objs)

    # 2. Corner rubberized impact bumpers & side grips
    bm_bump = bmesh.new()
    add_box_u(bm_bump, (0.0, 0.124, 0.0), (0.208, 0.022, 0.038), bevel=0.005)
    add_box_u(bm_bump, (0.0, -0.124, 0.0), (0.208, 0.022, 0.038), bevel=0.005)
    for sx in (-0.098, 0.098):
        add_box_u(bm_bump, (sx, 0.0, 0.0), (0.018, 0.180, 0.036), bevel=0.004)
    # Tactile keypad rows on front lower half (-Z)
    for row in range(2):
        for col in range(4):
            kx = -0.056 + col * 0.032
            ky = -0.066 - row * 0.026
            add_box_u(bm_bump, (kx, ky, -0.018), (0.022, 0.018, 0.008), bevel=0.002)
    # Right-side D-pad cross
    add_box_u(bm_bump, (0.056, -0.079, -0.018), (0.034, 0.012, 0.008), bevel=0.002)
    add_box_u(bm_bump, (0.056, -0.079, -0.018), (0.012, 0.034, 0.008), bevel=0.002)
    finalize_obj("Tablet_Bumpers", bm_bump, mat_bumper, bake_objs)

    # 3. Brushed metal bezel, screws & folding antenna mast
    bm_trim = bmesh.new()
    add_box_u(bm_trim, (0.0, 0.098, -0.015), (0.168, 0.012, 0.010), bevel=0.002)
    add_box_u(bm_trim, (0.0, -0.044, -0.015), (0.168, 0.012, 0.010), bevel=0.002)
    add_box_u(bm_trim, (-0.080, 0.027, -0.015), (0.012, 0.138, 0.010), bevel=0.002)
    add_box_u(bm_trim, (0.080, 0.027, -0.015), (0.012, 0.138, 0.010), bevel=0.002)
    # Folding RF antenna on top-right
    add_cyl_u(bm_trim, (0.068, 0.145, 0.0), 0.014, 0.011, 0.038, segs=14, axis_u='Y')
    add_cyl_u(bm_trim, (0.068, 0.188, 0.0), 0.009, 0.007, 0.062, segs=14, axis_u='Y')
    for sx in (-0.082, 0.082):
        for sy in (-0.106, 0.106):
            add_bolt_u(bm_trim, (sx, sy, -0.016), radius=0.005, depth=0.006, axis_u='Z')
    finalize_obj("Tablet_Trim", bm_trim, mat_trim, bake_objs)

    # 4. Single-material dynamic Tablet_Screen (faces -Z Unity!)
    bm_scr = bmesh.new()
    add_box_u(bm_scr, (0.0, 0.027, -0.016), (0.150, 0.132, 0.008), bevel=0.002)
    finalize_obj("Tablet_Screen", bm_scr, mat_screen, dyn_objs)

    # 5. Single-material dynamic Tablet_StatusLed tip on antenna
    bm_led = bmesh.new()
    add_sphere_u(bm_led, (0.068, 0.226, 0.0), 0.014, segs=16, rings=10)
    finalize_obj("Tablet_StatusLed", bm_led, mat_led, dyn_objs, smooth=True)

    bake_contact_ao(bake_objs, [mat_casing, mat_bumper, mat_trim], OUT_AO, res=512, samples=16)
    export_blend_and_obj(OUT_BLEND, OUT_OBJ, bake_objs + dyn_objs)


if __name__ == "__main__":
    main()
