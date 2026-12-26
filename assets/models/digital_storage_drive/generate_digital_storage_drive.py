"""
Blender 5.x generator for Digital Storage Drive (IR_Placeable_DigitalStorageDrive / MEDRV).
Pure 6-bay industrial server disk rack matching Unity collider center=(0,1.04,-0.04), size=(1.12,1.80,0.88).
"""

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

OUT_BLEND = os.path.join(SCRIPT_DIR, "digital_storage_drive.blend")
OUT_OBJ = os.path.join(SCRIPT_DIR, "digital_storage_drive.obj")
OUT_AO = os.path.join(SCRIPT_DIR, "digital_storage_drive_ao.png")


def main():
    clear_scene()

    mat_frame = make_mat("Mat_Frame", (0.15, 0.19, 0.23), metallic=0.72, roughness=0.46)
    mat_panel = make_mat("Mat_Panel", (0.22, 0.27, 0.33), metallic=0.55, roughness=0.48)
    mat_cage = make_mat("Mat_Cage", (0.06, 0.08, 0.11), metallic=0.35, roughness=0.58)
    mat_trim = make_mat("Mat_Trim", (0.50, 0.56, 0.62), metallic=0.84, roughness=0.32)
    mat_red = make_mat("Mat_PostRed", (0.86, 0.18, 0.16), metallic=0.15, roughness=0.44)
    mat_blue = make_mat("Mat_PostBlue", (0.16, 0.44, 0.88), metallic=0.15, roughness=0.44)
    mat_brass = make_mat("Mat_Brass", (0.86, 0.66, 0.24), metallic=0.88, roughness=0.28)
    mat_cyan = make_mat("Mat_CyanGlow", (0.10, 0.88, 0.98), metallic=0.10, roughness=0.20,
                        emission=(0.08, 0.84, 0.98), emission_strength=3.6)

    # Tier-colored cartridge materials for rich 3D icon (runtime presenter tints per live tier)
    cart_colors = [
        (0.18, 0.82, 0.46),
        (0.12, 0.84, 0.96),
        (0.96, 0.66, 0.12),
        (0.12, 0.84, 0.96),
        (0.18, 0.82, 0.46),
        (0.96, 0.66, 0.12),
    ]
    led_colors = [
        (0.20, 0.96, 0.54),
        (0.20, 0.96, 0.54),
        (0.98, 0.76, 0.18),
        (0.14, 0.92, 1.00),
        (0.20, 0.96, 0.54),
        (0.98, 0.76, 0.18),
    ]

    bake_objs = []
    dyn_objs = []
    icon_objs = []

    # 1. Heavy raised feet (Y = 0..0.14m for deck/data cable pass-through)
    bm_frame = bmesh.new()
    for sx in (-0.41, 0.41):
        for sz in (-0.37, 0.29):
            add_box_u(bm_frame, (sx, 0.02, sz), (0.20, 0.04, 0.20), bevel=0.006)
            add_box_u(bm_frame, (sx, 0.09, sz), (0.14, 0.10, 0.14), bevel=0.008)

    # Main cabinet core (Z in [-0.47, +0.39], Y in [0.14, 1.94])
    add_box_u(bm_frame, (0.0, 1.04, -0.04), (1.02, 1.78, 0.84), bevel=0.016)
    # Recessed side panels & ventilation ribs
    for sx in (-1.0, 1.0):
        for i in range(6):
            yy = 0.42 + i * 0.18
            add_box_u(bm_frame, (sx * 0.515, yy, -0.04), (0.026, 0.06, 0.62), bevel=0.004)
    # Rear cooling fan housings
    for fy in (0.62, 1.38):
        add_cyl_u(bm_frame, (0.0, fy, -0.475), 0.24, 0.22, 0.05, segs=24, axis_u='Z')
    finalize_obj("Drive_Cabinet", bm_frame, mat_frame, bake_objs)

    # 2. Front/side armored plates & top/bottom caps
    bm_panel = bmesh.new()
    add_box_u(bm_panel, (0.0, 1.92, -0.04), (1.10, 0.08, 0.90), bevel=0.012)
    add_box_u(bm_panel, (0.0, 0.18, -0.04), (1.10, 0.08, 0.90), bevel=0.012)
    # Front lower radiator bezel
    add_box_u(bm_panel, (0.0, 0.35, 0.395), (0.88, 0.24, 0.036), bevel=0.006)
    # Upper LCD monitor hood around Unity (0, 1.56, 0.422)
    add_box_u(bm_panel, (0.0, 1.56, 0.392), (0.90, 0.48, 0.045), bevel=0.008)
    add_box_u(bm_panel, (0.0, 1.79, 0.422), (0.90, 0.04, 0.068), bevel=0.006)
    add_box_u(bm_panel, (0.0, 1.33, 0.422), (0.90, 0.04, 0.068), bevel=0.006)
    add_box_u(bm_panel, (-0.43, 1.56, 0.422), (0.045, 0.46, 0.068), bevel=0.006)
    add_box_u(bm_panel, (0.43, 1.56, 0.422), (0.045, 0.46, 0.068), bevel=0.006)
    finalize_obj("Drive_Panels", bm_panel, mat_panel, bake_objs)

    # 3. Recessed bay cage backing & louver interior
    bm_cage = bmesh.new()
    add_box_u(bm_cage, (0.0, 0.88, 0.378), (0.90, 0.78, 0.04), bevel=0.004)
    add_box_u(bm_cage, (0.0, 0.31, 0.412), (0.72, 0.11, 0.018), bevel=0.003)
    add_box_u(bm_cage, (0.0, 1.56, 0.412), (0.78, 0.40, 0.014), bevel=0.002)
    for sx in (-0.22, 0.22):
        for sy in (1.12, 0.88, 0.64):
            add_box_u(bm_cage, (sx, sy, 0.394), (0.37, 0.185, 0.022), bevel=0.004)
    finalize_obj("Drive_BayCage", bm_cage, mat_cage, bake_objs)

    # 4. Brushed steel corner rails, bay dividers, handles, hex bolts & top fiber socket
    bm_trim = bmesh.new()
    for sx in (-0.51, 0.51):
        for sz in (-0.45, 0.37):
            add_box_u(bm_trim, (sx, 1.04, sz), (0.085, 1.80, 0.085), bevel=0.010)
            for by in (0.28, 0.78, 1.30, 1.80):
                add_bolt_u(bm_trim, (sx, by, sz + (0.046 if sz > 0 else -0.046)), radius=0.016, depth=0.014, axis_u='Z')
    # Bay horizontal & vertical rails
    for ry in (1.26, 1.00, 0.76, 0.50):
        add_box_u(bm_trim, (0.0, ry, 0.404), (0.90, 0.032, 0.046), bevel=0.004)
    add_box_u(bm_trim, (0.0, 0.88, 0.404), (0.032, 0.78, 0.046), bevel=0.004)
    # Top side lift handles
    for sx in (-0.42, 0.42):
        add_box_u(bm_trim, (sx, 1.985, -0.02), (0.04, 0.055, 0.36), bevel=0.006)
    # Top optical fiber junction collar
    add_cyl_u(bm_trim, (0.0, 1.97, -0.10), 0.095, 0.080, 0.055, segs=20, axis_u='Y')
    for k in range(4):
        import math
        ang = k * math.pi * 0.5 + math.pi * 0.25
        add_bolt_u(bm_trim, (math.cos(ang) * 0.072, 1.995, -0.10 + math.sin(ang) * 0.072), radius=0.010, depth=0.012, axis_u='Y')
    finalize_obj("Drive_Trim", bm_trim, mat_trim, bake_objs)

    # 5. Dual power posts (rear top)
    bm_red, bm_blue, bm_brass = bmesh.new(), bmesh.new(), bmesh.new()
    add_power_posts_u(bm_red, bm_blue, bm_brass, 0.26, 1.95, -0.28)
    finalize_obj("Drive_PostRed", bm_red, mat_red, bake_objs)
    finalize_obj("Drive_PostBlue", bm_blue, mat_blue, bake_objs)
    finalize_obj("Drive_PostBrass", bm_brass, mat_brass, bake_objs)

    # 6. Dynamic glowing accent strips & fiber core
    bm_glow = bmesh.new()
    add_box_u(bm_glow, (0.0, 0.42, 0.415), (0.72, 0.036, 0.016), bevel=0.003)
    add_cyl_u(bm_glow, (0.0, 2.002, -0.10), 0.042, 0.042, 0.018, segs=16, axis_u='Y')
    finalize_obj("Drive_AccentGlow", bm_glow, mat_cyan, dyn_objs)

    # 7. Six separate single-material BayCartridge_0..5 and BayLed_0..5 (exact presenter names!)
    bay_xs = (-0.22, 0.22)
    bay_ys = (1.12, 0.88, 0.64)
    for i in range(6):
        bx = bay_xs[i % 2]
        by = bay_ys[i // 2]

        c_mat = make_mat(f"Mat_BayCart_{i}", cart_colors[i], metallic=0.22, roughness=0.34,
                         emission=cart_colors[i], emission_strength=0.95)
        bm_cart = bmesh.new()
        add_box_u(bm_cart, (bx - 0.025, by, 0.410), (0.275, 0.130, 0.036), bevel=0.006)
        # Beveled hot-swap pull tab / handle on left face
        add_box_u(bm_cart, (bx - 0.115, by, 0.432), (0.048, 0.092, 0.016), bevel=0.003)
        # Engraved twin slot bars on faceplate
        add_box_u(bm_cart, (bx + 0.022, by + 0.024, 0.429), (0.140, 0.018, 0.006), bevel=0.001)
        add_box_u(bm_cart, (bx + 0.022, by - 0.024, 0.429), (0.140, 0.018, 0.006), bevel=0.001)
        finalize_obj(f"BayCartridge_{i}", bm_cart, c_mat, dyn_objs)

        l_mat = make_mat(f"Mat_BayLed_{i}", led_colors[i], metallic=0.08, roughness=0.22,
                         emission=led_colors[i], emission_strength=3.0)
        bm_led = bmesh.new()
        add_box_u(bm_led, (bx + 0.145, by, 0.416), (0.042, 0.105, 0.022), bevel=0.004)
        finalize_obj(f"BayLed_{i}", bm_led, l_mat, dyn_objs)

    # 8. Icon-only glowing LCD display (saved in .blend for Cycles 3D icon, EXCLUDED from runtime .obj!)
    mat_iscr_bg = make_mat("Mat_IconScreenBg", (0.02, 0.10, 0.16), metallic=0.05, roughness=0.18,
                           emission=(0.04, 0.24, 0.36), emission_strength=0.9)
    bm_ibg = bmesh.new()
    add_box_u(bm_ibg, (0.0, 1.56, 0.422), (0.76, 0.38, 0.012), bevel=0.002)
    finalize_obj("Icon_DriveScreenBg", bm_ibg, mat_iscr_bg, icon_objs)

    bm_ibar = bmesh.new()
    add_box_u(bm_ibar, (-0.10, 1.67, 0.431), (0.46, 0.048, 0.008), bevel=0.001)
    add_box_u(bm_ibar, (-0.14, 1.57, 0.431), (0.38, 0.036, 0.008), bevel=0.001)
    add_box_u(bm_ibar, (-0.06, 1.47, 0.431), (0.54, 0.036, 0.008), bevel=0.001)
    finalize_obj("Icon_DriveScreenBars", bm_ibar, mat_cyan, icon_objs)

    bake_contact_ao(bake_objs, [mat_frame, mat_panel, mat_cage, mat_trim, mat_red, mat_blue, mat_brass], OUT_AO, res=512, samples=16)
    export_blend_and_obj(OUT_BLEND, OUT_OBJ, bake_objs + dyn_objs, icon_objs)


if __name__ == "__main__":
    main()
