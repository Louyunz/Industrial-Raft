"""
Blender 5.x generator for Digital Storage Terminal (IR_Placeable_DigitalStorageTerminal / METRM).
Pure 1x1 operator console matching Unity collider center=(0,0.90,-0.05), size=(1.00,1.52,0.72).
"""

import os
import sys
import bmesh

SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
MODELS_ROOT = os.path.dirname(SCRIPT_DIR)
if MODELS_ROOT not in sys.path:
    sys.path.insert(0, MODELS_ROOT)

from digital_storage_common import (
    clear_scene, make_mat, add_box_u, add_cyl_u, add_sphere_u, add_bolt_u, add_power_posts_u,
    finalize_obj, bake_contact_ao, export_blend_and_obj,
)

OUT_BLEND = os.path.join(SCRIPT_DIR, "digital_storage_terminal.blend")
OUT_OBJ = os.path.join(SCRIPT_DIR, "digital_storage_terminal.obj")
OUT_AO = os.path.join(SCRIPT_DIR, "digital_storage_terminal_ao.png")


def main():
    clear_scene()

    mat_frame = make_mat("Mat_Frame", (0.15, 0.19, 0.24), metallic=0.72, roughness=0.46)
    mat_panel = make_mat("Mat_Panel", (0.23, 0.29, 0.36), metallic=0.52, roughness=0.46)
    mat_trim = make_mat("Mat_Trim", (0.52, 0.58, 0.65), metallic=0.84, roughness=0.30)
    mat_cage = make_mat("Mat_Cage", (0.06, 0.08, 0.11), metallic=0.35, roughness=0.56)
    mat_red = make_mat("Mat_PostRed", (0.86, 0.18, 0.16), metallic=0.15, roughness=0.44)
    mat_blue = make_mat("Mat_PostBlue", (0.16, 0.44, 0.88), metallic=0.15, roughness=0.44)
    mat_brass = make_mat("Mat_Brass", (0.86, 0.66, 0.24), metallic=0.88, roughness=0.28)
    mat_led = make_mat("Mat_TerminalLed", (0.10, 0.90, 1.00), metallic=0.08, roughness=0.18,
                       emission=(0.08, 0.86, 1.00), emission_strength=3.8)
    mat_green = make_mat("Mat_IconGreen", (0.22, 0.96, 0.56), metallic=0.08, roughness=0.18,
                         emission=(0.18, 0.94, 0.52), emission_strength=3.4)

    bake_objs = []
    dyn_objs = []
    icon_objs = []

    screen_piv = (0.0, 1.32, 0.04)
    screen_rot = (-16.0, 0.0, 0.0)
    desk_piv = (0.0, 0.90, 0.20)
    desk_rot = (18.0, 0.0, 0.0)

    # 1. Raised heavy feet & armored pedestal
    bm_frame = bmesh.new()
    for sx in (-0.34, 0.34):
        for sz in (-0.28, 0.18):
            add_box_u(bm_frame, (sx, 0.02, sz), (0.18, 0.04, 0.18), bevel=0.005)
            add_box_u(bm_frame, (sx, 0.09, sz), (0.13, 0.10, 0.13), bevel=0.006)
    add_box_u(bm_frame, (0.0, 0.50, -0.08), (0.86, 0.72, 0.54), bevel=0.016)
    # Rear cooling vents
    for vy in (0.34, 0.48, 0.62):
        add_box_u(bm_frame, (0.0, vy, -0.356), (0.58, 0.06, 0.028), bevel=0.004)
    # Keyboard base chassis
    add_box_u(bm_frame, (0.0, -0.03, 0.0), (0.86, 0.08, 0.30), bevel=0.010, rot_u=desk_rot, pivot_u=desk_piv)
    finalize_obj("Terminal_Pedestal", bm_frame, mat_frame, bake_objs)

    # 2. Upper neck, side struts & monitor hood housing
    bm_panel = bmesh.new()
    add_box_u(bm_panel, (0.0, 0.99, -0.14), (0.76, 0.48, 0.40), bevel=0.014)
    for sx in (-0.43, 0.43):
        add_box_u(bm_panel, (sx, 0.72, -0.02), (0.075, 0.64, 0.46), bevel=0.010)
    # Monitor main shell
    add_box_u(bm_panel, (0.0, 0.0, -0.04), (0.98, 0.58, 0.14), bevel=0.016, rot_u=screen_rot, pivot_u=screen_piv)
    # Monitor sun-hood / top & side visor flaps
    add_box_u(bm_panel, (0.0, 0.27, 0.05), (0.98, 0.04, 0.10), bevel=0.006, rot_u=screen_rot, pivot_u=screen_piv)
    add_box_u(bm_panel, (-0.47, 0.0, 0.05), (0.045, 0.54, 0.09), bevel=0.006, rot_u=screen_rot, pivot_u=screen_piv)
    add_box_u(bm_panel, (0.47, 0.0, 0.05), (0.045, 0.54, 0.09), bevel=0.006, rot_u=screen_rot, pivot_u=screen_piv)
    finalize_obj("Terminal_Housing", bm_panel, mat_panel, bake_objs)

    # 3. Brushed steel trim, keyboard deck, trackball, rotary dial & fiber socket
    bm_trim = bmesh.new()
    add_box_u(bm_trim, (0.0, 0.015, 0.0), (0.90, 0.036, 0.34), bevel=0.006, rot_u=desk_rot, pivot_u=desk_piv)
    # Screen inner metallic bezel frame
    add_box_u(bm_trim, (0.0, 0.23, 0.036), (0.90, 0.036, 0.04), bevel=0.004, rot_u=screen_rot, pivot_u=screen_piv)
    add_box_u(bm_trim, (0.0, -0.23, 0.036), (0.90, 0.036, 0.04), bevel=0.004, rot_u=screen_rot, pivot_u=screen_piv)
    add_box_u(bm_trim, (-0.44, 0.0, 0.036), (0.036, 0.44, 0.04), bevel=0.004, rot_u=screen_rot, pivot_u=screen_piv)
    add_box_u(bm_trim, (0.44, 0.0, 0.036), (0.036, 0.44, 0.04), bevel=0.004, rot_u=screen_rot, pivot_u=screen_piv)
    # Rotary dial on right side of console desk
    add_cyl_u(bm_trim, (0.31, 0.050, 0.02), 0.042, 0.038, 0.036, segs=18, axis_u='Y', rot_u=desk_rot, pivot_u=desk_piv)
    # Fiber socket on top-rear neck
    add_cyl_u(bm_trim, (0.0, 1.56, -0.24), 0.09, 0.075, 0.06, segs=20, axis_u='Y')
    for sx in (-0.36, 0.36):
        add_bolt_u(bm_trim, (sx, 0.20, 0.20), radius=0.015, depth=0.014, axis_u='Z')
        add_bolt_u(bm_trim, (sx, 0.80, 0.20), radius=0.015, depth=0.014, axis_u='Z')
    finalize_obj("Terminal_Trim", bm_trim, mat_trim, bake_objs)

    # 4. Sculpted mechanical key rows & recessed screen backing
    bm_cage = bmesh.new()
    add_box_u(bm_cage, (0.0, 0.0, 0.034), (0.86, 0.44, 0.016), bevel=0.002, rot_u=screen_rot, pivot_u=screen_piv)
    # Keycaps (3 neat industrial rows)
    for row in range(3):
        kz = -0.06 + row * 0.065
        for col in range(8):
            kx = -0.34 + col * 0.070
            add_box_u(bm_cage, (kx, 0.045, kz), (0.052, 0.026, 0.046), bevel=0.004, rot_u=desk_rot, pivot_u=desk_piv)
    # Trackball socket
    add_cyl_u(bm_cage, (0.31, 0.040, -0.08), 0.048, 0.048, 0.024, segs=18, axis_u='Y', rot_u=desk_rot, pivot_u=desk_piv)
    finalize_obj("Terminal_Keys", bm_cage, mat_cage, bake_objs)

    # 5. Dual power posts (rear pedestal shelf)
    bm_red, bm_blue, bm_brass = bmesh.new(), bmesh.new(), bmesh.new()
    add_power_posts_u(bm_red, bm_blue, bm_brass, 0.22, 0.86, -0.32)
    finalize_obj("Terminal_PostRed", bm_red, mat_red, bake_objs)
    finalize_obj("Terminal_PostBlue", bm_blue, mat_blue, bake_objs)
    finalize_obj("Terminal_PostBrass", bm_brass, mat_brass, bake_objs)

    # 6. Dynamic TerminalStatusLed bar (exact presenter lookup name!) + glowing trackball
    bm_led = bmesh.new()
    add_box_u(bm_led, (0.34, 0.24, 0.060), (0.11, 0.032, 0.022), bevel=0.004, rot_u=screen_rot, pivot_u=screen_piv)
    add_sphere_u(bm_led, (0.31, 0.92, 0.14), 0.032, segs=14, rings=10)
    finalize_obj("TerminalStatusLed", bm_led, mat_led, dyn_objs)

    # 7. Icon-only glowing grid screen (saved in .blend for 3D icon render, EXCLUDED from runtime .obj!)
    mat_scr_bg = make_mat("Mat_IconTermBg", (0.02, 0.11, 0.17), metallic=0.04, roughness=0.16,
                          emission=(0.04, 0.26, 0.38), emission_strength=0.95)
    bm_ibg = bmesh.new()
    add_box_u(bm_ibg, (0.0, 0.0, 0.050), (0.82, 0.40, 0.012), bevel=0.002, rot_u=screen_rot, pivot_u=screen_piv)
    finalize_obj("Icon_TermScreenBg", bm_ibg, mat_scr_bg, icon_objs)

    bm_itiles = bmesh.new()
    for tx in (-0.28, -0.11, 0.06):
        for ty in (0.07, -0.07):
            add_box_u(bm_itiles, (tx, ty, 0.060), (0.13, 0.105, 0.008), bevel=0.002, rot_u=screen_rot, pivot_u=screen_piv)
    add_box_u(bm_itiles, (0.28, 0.08, 0.060), (0.16, 0.05, 0.008), bevel=0.001, rot_u=screen_rot, pivot_u=screen_piv)
    finalize_obj("Icon_TermScreenTiles", bm_itiles, mat_led, icon_objs)

    bm_igreen = bmesh.new()
    add_box_u(bm_igreen, (0.28, -0.04, 0.060), (0.16, 0.045, 0.008), bevel=0.001, rot_u=screen_rot, pivot_u=screen_piv)
    add_box_u(bm_igreen, (0.24, -0.12, 0.060), (0.09, 0.036, 0.008), bevel=0.001, rot_u=screen_rot, pivot_u=screen_piv)
    finalize_obj("Icon_TermScreenStatus", bm_igreen, mat_green, icon_objs)

    bake_contact_ao(bake_objs, [mat_frame, mat_panel, mat_trim, mat_cage, mat_red, mat_blue, mat_brass], OUT_AO, res=512, samples=16)
    export_blend_and_obj(OUT_BLEND, OUT_OBJ, bake_objs + dyn_objs, icon_objs)


if __name__ == "__main__":
    main()
