"""
Blender 5.x generator for Digital Storage Wireless AP (IR_Placeable_DigitalStorageWirelessAp / MEWAP).
1x1 RF transceiver tower matching Unity collider center=(0,0.66,0), size=(0.86,1.04,0.86).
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
    add_power_posts_u, finalize_obj, bake_contact_ao, export_blend_and_obj,
)

OUT_BLEND = os.path.join(SCRIPT_DIR, "digital_storage_wireless_ap.blend")
OUT_OBJ = os.path.join(SCRIPT_DIR, "digital_storage_wireless_ap.obj")
OUT_AO = os.path.join(SCRIPT_DIR, "digital_storage_wireless_ap_ao.png")


def main():
    clear_scene()

    mat_frame = make_mat("Mat_Frame", (0.15, 0.19, 0.24), metallic=0.72, roughness=0.45)
    mat_panel = make_mat("Mat_Panel", (0.24, 0.30, 0.36), metallic=0.55, roughness=0.46)
    mat_trim = make_mat("Mat_Trim", (0.56, 0.62, 0.68), metallic=0.86, roughness=0.28)
    mat_red = make_mat("Mat_PostRed", (0.86, 0.18, 0.16), metallic=0.15, roughness=0.44)
    mat_blue = make_mat("Mat_PostBlue", (0.16, 0.44, 0.88), metallic=0.15, roughness=0.44)
    mat_brass = make_mat("Mat_Brass", (0.86, 0.66, 0.24), metallic=0.88, roughness=0.28)
    mat_glow = make_mat("Mat_CoreGlow", (0.10, 0.88, 0.98), metallic=0.10, roughness=0.18,
                        emission=(0.08, 0.86, 1.00), emission_strength=3.8)
    mat_beacon = make_mat("Mat_BeaconLed", (0.14, 0.94, 1.00), metallic=0.06, roughness=0.14,
                          emission=(0.14, 0.92, 1.00), emission_strength=4.8)

    bake_objs = []
    dyn_objs = []

    dish_piv = (0.0, 1.72, 0.0)
    dish_rot = (14.0, 0.0, 0.0)

    # 1. Heavy raised feet & RF cooling fin housing
    bm_frame = bmesh.new()
    for sx in (-0.27, 0.27):
        for sz in (-0.27, 0.27):
            add_box_u(bm_frame, (sx, 0.02, sz), (0.17, 0.04, 0.17), bevel=0.005)
            add_box_u(bm_frame, (sx, 0.09, sz), (0.12, 0.10, 0.12), bevel=0.006)
    add_box_u(bm_frame, (0.0, 0.56, 0.0), (0.64, 0.64, 0.64), bevel=0.024)
    # Parabolic dish main backing shell
    add_cyl_u(bm_frame, (0.0, -0.02, 0.0), 0.30, 0.16, 0.06, segs=28, axis_u='Y', rot_u=dish_rot, pivot_u=dish_piv)
    finalize_obj("Ap_Housing", bm_frame, mat_frame, bake_objs)

    # 2. Corner armor ribs & cooling fins
    bm_panel = bmesh.new()
    for sx in (-0.31, 0.31):
        for sz in (-0.31, 0.31):
            add_box_u(bm_panel, (sx, 0.56, sz), (0.10, 0.66, 0.10), bevel=0.010)
    for fi in range(3):
        yy = 0.32 + fi * 0.24
        add_box_u(bm_panel, (0.0, yy, 0.0), (0.72, 0.036, 0.72), bevel=0.006)
    add_cyl_u(bm_panel, (0.0, 0.02, 0.0), 0.34, 0.30, 0.032, segs=28, axis_u='Y', rot_u=dish_rot, pivot_u=dish_piv)
    finalize_obj("Ap_Armor", bm_panel, mat_panel, bake_objs)

    # 3. Braced antenna mast, dish struts, pedestal & fiber collar
    bm_trim = bmesh.new()
    add_box_u(bm_trim, (0.0, 0.19, 0.0), (0.78, 0.10, 0.78), bevel=0.012)
    add_cyl_u(bm_trim, (0.0, 0.94, 0.0), 0.32, 0.26, 0.12, segs=24, axis_u='Y')
    for k in range(6):
        ang = k * math.pi / 3.0
        add_bolt_u(bm_trim, (math.cos(ang) * 0.24, 1.005, math.sin(ang) * 0.24), radius=0.014, depth=0.014, axis_u='Y')
    # Central mast + 3 diagonal brace legs
    add_cyl_u(bm_trim, (0.0, 1.48, 0.0), 0.048, 0.038, 1.00, segs=18, axis_u='Y')
    for k in range(3):
        ang = k * (2.0 * math.pi / 3.0)
        p0 = (math.cos(ang) * 0.22, 0.99, math.sin(ang) * 0.22)
        p1 = (math.cos(ang) * 0.055, 1.46, math.sin(ang) * 0.055)
        add_tube_u(bm_trim, [p0, p1], 0.016, segs=8)
    # Dish feed-horn tripod struts
    for k in range(3):
        ang = k * (2.0 * math.pi / 3.0) + math.pi / 6.0
        p0 = (math.cos(ang) * 0.27, 1.72, math.sin(ang) * 0.27)
        p1 = (0.0, 2.02, 0.0)
        add_tube_u(bm_trim, [p0, p1], 0.012, segs=8)
    add_cyl_u(bm_trim, (0.0, 0.04, 0.0), 0.18, 0.16, 0.025, segs=24, axis_u='Y', rot_u=dish_rot, pivot_u=dish_piv)
    add_cyl_u(bm_trim, (0.0, 1.05, -0.22), 0.07, 0.06, 0.06, segs=16, axis_u='Y')
    finalize_obj("Ap_MastAndDish", bm_trim, mat_trim, bake_objs)

    bm_red, bm_blue, bm_brass = bmesh.new(), bmesh.new(), bmesh.new()
    add_power_posts_u(bm_red, bm_blue, bm_brass, 0.24, 0.90, -0.24)
    finalize_obj("Ap_PostRed", bm_red, mat_red, bake_objs)
    finalize_obj("Ap_PostBlue", bm_blue, mat_blue, bake_objs)
    finalize_obj("Ap_PostBrass", bm_brass, mat_brass, bake_objs)

    # Dynamic WirelessApCoreGlow (exact presenter lookup name!)
    bm_glow = bmesh.new()
    add_cyl_u(bm_glow, (0.0, 0.44, 0.0), 0.37, 0.37, 0.042, segs=24, axis_u='Y')
    add_cyl_u(bm_glow, (0.0, 0.68, 0.0), 0.37, 0.37, 0.042, segs=24, axis_u='Y')
    add_cyl_u(bm_glow, (0.0, 1.48, 0.0), 0.15, 0.15, 0.032, segs=20, axis_u='Y')
    finalize_obj("WirelessApCoreGlow", bm_glow, mat_glow, dyn_objs)

    # Dynamic WirelessApBeaconLed top sphere
    bm_beacon = bmesh.new()
    add_sphere_u(bm_beacon, (0.0, 2.04, 0.0), 0.095, segs=20, rings=14)
    finalize_obj("WirelessApBeaconLed", bm_beacon, mat_beacon, dyn_objs, smooth=True)

    bake_contact_ao(bake_objs, [mat_frame, mat_panel, mat_trim, mat_red, mat_blue, mat_brass], OUT_AO, res=512, samples=16)
    export_blend_and_obj(OUT_BLEND, OUT_OBJ, bake_objs + dyn_objs)


if __name__ == "__main__":
    main()
