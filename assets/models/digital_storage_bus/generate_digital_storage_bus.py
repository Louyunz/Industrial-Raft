"""
Blender 5.x generator for Digital Storage Bus (IR_Placeable_DigitalStorageBus / MEBUS).
Pure flat-topped 4-side Industrial Hopper IO hub matching Unity collider center=(0,0.62,0), size=(0.98,0.96,0.98).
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
    clear_scene, make_mat, add_box_u, add_cyl_u, add_bolt_u, add_power_posts_u,
    finalize_obj, bake_contact_ao, export_blend_and_obj,
)

OUT_BLEND = os.path.join(SCRIPT_DIR, "digital_storage_bus.blend")
OUT_OBJ = os.path.join(SCRIPT_DIR, "digital_storage_bus.obj")
OUT_AO = os.path.join(SCRIPT_DIR, "digital_storage_bus_ao.png")


def add_hopper_flange(bm_trim, bm_cage, center_u, rot_u):
    # Outer bolted docking collar + inner dark chute recess
    add_box_u(bm_trim, (0.0, 0.20, 0.0), (0.46, 0.052, 0.075), bevel=0.006, rot_u=rot_u, pivot_u=center_u)
    add_box_u(bm_trim, (0.0, -0.20, 0.0), (0.46, 0.052, 0.075), bevel=0.006, rot_u=rot_u, pivot_u=center_u)
    add_box_u(bm_trim, (-0.20, 0.0, 0.0), (0.052, 0.36, 0.075), bevel=0.006, rot_u=rot_u, pivot_u=center_u)
    add_box_u(bm_trim, (0.20, 0.0, 0.0), (0.052, 0.36, 0.075), bevel=0.006, rot_u=rot_u, pivot_u=center_u)
    for bx in (-0.19, 0.19):
        for by in (-0.19, 0.19):
            add_bolt_u(bm_trim, (bx, by, 0.042), radius=0.015, depth=0.016, axis_u='Z', rot_u=rot_u, pivot_u=center_u)
    add_box_u(bm_cage, (0.0, 0.0, -0.012), (0.34, 0.34, 0.040), bevel=0.003, rot_u=rot_u, pivot_u=center_u)


def main():
    clear_scene()

    mat_frame = make_mat("Mat_Frame", (0.15, 0.19, 0.24), metallic=0.72, roughness=0.46)
    mat_panel = make_mat("Mat_Panel", (0.22, 0.28, 0.34), metallic=0.55, roughness=0.48)
    mat_cage = make_mat("Mat_Cage", (0.06, 0.08, 0.11), metallic=0.35, roughness=0.58)
    mat_trim = make_mat("Mat_Trim", (0.50, 0.56, 0.64), metallic=0.84, roughness=0.30)
    mat_red = make_mat("Mat_PostRed", (0.86, 0.18, 0.16), metallic=0.15, roughness=0.44)
    mat_blue = make_mat("Mat_PostBlue", (0.16, 0.44, 0.88), metallic=0.15, roughness=0.44)
    mat_brass = make_mat("Mat_Brass", (0.86, 0.66, 0.24), metallic=0.88, roughness=0.28)
    mat_glow = make_mat("Mat_CoreGlow", (0.06, 0.78, 0.96), metallic=0.10, roughness=0.22,
                        emission=(0.04, 0.74, 0.96), emission_strength=2.2)
    mat_led = make_mat("Mat_BeaconLed", (0.08, 0.84, 0.98), metallic=0.08, roughness=0.18,
                       emission=(0.06, 0.80, 0.98), emission_strength=2.8)

    bake_objs = []
    dyn_objs = []

    bm_frame = bmesh.new()
    for sx in (-0.31, 0.31):
        for sz in (-0.31, 0.31):
            add_box_u(bm_frame, (sx, 0.02, sz), (0.18, 0.04, 0.18), bevel=0.005)
            add_box_u(bm_frame, (sx, 0.09, sz), (0.13, 0.10, 0.13), bevel=0.006)
    add_box_u(bm_frame, (0.0, 0.61, 0.0), (0.84, 0.78, 0.84), bevel=0.024)
    finalize_obj("Bus_Body", bm_frame, mat_frame, bake_objs)

    bm_panel = bmesh.new()
    add_box_u(bm_panel, (0.0, 0.185, 0.0), (0.94, 0.09, 0.94), bevel=0.012)
    add_box_u(bm_panel, (0.0, 1.045, 0.0), (0.94, 0.11, 0.94), bevel=0.014)
    # Recessed armored corner ribs
    for sx in (-0.42, 0.42):
        for sz in (-0.42, 0.42):
            add_box_u(bm_panel, (sx, 0.61, sz), (0.10, 0.78, 0.10), bevel=0.010)
    finalize_obj("Bus_Plates", bm_panel, mat_panel, bake_objs)

    bm_trim = bmesh.new()
    bm_cage = bmesh.new()
    # 4-side hopper flanges aligned to Y=0.65m
    flange_y = 0.65
    for cx, cz, ry in (
        (0.0, 0.455, 0.0),
        (0.0, -0.455, 180.0),
        (-0.455, 0.0, -90.0),
        (0.455, 0.0, 90.0),
    ):
        add_hopper_flange(bm_trim, bm_cage, (cx, flange_y, cz), (0.0, ry, 0.0))

    # Top flat optical fiber collar + bolts
    add_cyl_u(bm_trim, (0.0, 1.125, 0.0), 0.18, 0.15, 0.06, segs=24, axis_u='Y')
    for k in range(6):
        ang = k * math.pi / 3.0
        add_bolt_u(bm_trim, (math.cos(ang) * 0.135, 1.152, math.sin(ang) * 0.135), radius=0.013, depth=0.014, axis_u='Y')
    # Corner top tie-down bolts
    for sx in (-0.39, 0.39):
        for sz in (-0.39, 0.39):
            add_bolt_u(bm_trim, (sx, 1.105, sz), radius=0.018, depth=0.016, axis_u='Y')
    finalize_obj("Bus_FlangesAndTrim", bm_trim, mat_trim, bake_objs)
    finalize_obj("Bus_PortInterior", bm_cage, mat_cage, bake_objs)

    bm_red, bm_blue, bm_brass = bmesh.new(), bmesh.new(), bmesh.new()
    add_power_posts_u(bm_red, bm_blue, bm_brass, 0.28, 1.10, -0.28)
    finalize_obj("Bus_PostRed", bm_red, mat_red, bake_objs)
    finalize_obj("Bus_PostBlue", bm_blue, mat_blue, bake_objs)
    finalize_obj("Bus_PostBrass", bm_brass, mat_brass, bake_objs)

    # Single-material dynamic BusCoreGlow (matches DigitalStorageBusPresenter lookup!)
    bm_glow = bmesh.new()
    add_box_u(bm_glow, (0.0, 0.90, 0.0), (0.90, 0.048, 0.90), bevel=0.006)
    add_box_u(bm_glow, (0.0, 0.34, 0.0), (0.90, 0.048, 0.90), bevel=0.006)
    for sx in (-0.435, 0.435):
        for sz in (-0.435, 0.435):
            add_box_u(bm_glow, (sx, 0.62, sz), (0.048, 0.56, 0.048), bevel=0.006)
    finalize_obj("BusCoreGlow", bm_glow, mat_glow, dyn_objs)

    # Single-material dynamic BusStatusLed dome
    bm_led = bmesh.new()
    add_cyl_u(bm_led, (0.0, 1.168, 0.0), 0.088, 0.070, 0.036, segs=20, axis_u='Y')
    finalize_obj("BusStatusLed", bm_led, mat_led, dyn_objs)

    bake_contact_ao(bake_objs, [mat_frame, mat_panel, mat_trim, mat_cage, mat_red, mat_blue, mat_brass], OUT_AO, res=512, samples=16)
    export_blend_and_obj(OUT_BLEND, OUT_OBJ, bake_objs + dyn_objs)


if __name__ == "__main__":
    main()
