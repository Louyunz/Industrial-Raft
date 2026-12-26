"""
Blender 5.x generator for all 3 ME Storage Disk tiers:
  - assets/models/storage_disk_1k/storage_disk_1k.{blend,obj} + _ao.png
  - assets/models/storage_disk_4k/storage_disk_4k.{blend,obj} + _ao.png
  - assets/models/storage_disk_16k/storage_disk_16k.{blend,obj} + _ao.png

Each tier has distinct industrial geometry & glowing core color so 3D icons read unmistakably.
"""

import os
import sys
import bmesh

SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
MODELS_ROOT = os.path.dirname(SCRIPT_DIR)
if MODELS_ROOT not in sys.path:
    sys.path.insert(0, MODELS_ROOT)

from digital_storage_common import (
    clear_scene, make_mat, add_box_u, add_cyl_u, add_bolt_u,
    finalize_obj, bake_contact_ao, export_blend_and_obj,
)


def build_disk_tier(tier_name, out_dir, shell_rgb, shutter_rgb, pin_rgb, glow_rgb, bar_count, has_fins, has_armor):
    os.makedirs(out_dir, exist_ok=True)
    clear_scene()

    mat_shell = make_mat("Mat_DiskShell", shell_rgb, metallic=0.30, roughness=0.44)
    mat_shutter = make_mat("Mat_DiskShutter", shutter_rgb, metallic=0.88, roughness=0.26)
    mat_dark = make_mat("Mat_DiskFrame", (0.09, 0.11, 0.14), metallic=0.68, roughness=0.48)
    mat_label = make_mat("Mat_DiskLabel", (0.86, 0.87, 0.84), metallic=0.06, roughness=0.58)
    mat_pin = make_mat("Mat_DiskPins", pin_rgb, metallic=0.90, roughness=0.26)
    mat_glow = make_mat("Mat_DiskGlow", glow_rgb, metallic=0.08, roughness=0.18,
                        emission=glow_rgb, emission_strength=4.0)

    bake_objs = []
    dyn_objs = []

    w, d, h = 0.184, 0.196, 0.024

    # 1. Main cartridge shell + side grip ribs + optional tier heatsink fins/armor guards
    bm_shell = bmesh.new()
    add_box_u(bm_shell, (0.0, 0.0, 0.0), (w, h, d), bevel=0.004)
    for sx in (-1.0, 1.0):
        for i in range(5):
            zz = -0.056 + i * 0.018
            add_box_u(bm_shell, (sx * (w * 0.5 + 0.0015), 0.0, zz), (0.006, h * 0.72, 0.008), bevel=0.001)
    # Front bumper ridge
    add_box_u(bm_shell, (0.0, 0.0, d * 0.48), (w * 0.86, h * 1.12, 0.014), bevel=0.002)
    finalize_obj("Disk_Shell", bm_shell, mat_shell, bake_objs)

    # 2. Sliding metal shutter door + optional twin heatsink fins or heavy armor corner guards
    bm_shut = bmesh.new()
    add_box_u(bm_shut, (0.010, 0.0, -d * 0.30), (0.092, h + 0.005, 0.074), bevel=0.002)
    add_box_u(bm_shut, (-0.022, h * 0.5 + 0.0028, -d * 0.30), (0.020, 0.003, 0.054), bevel=0.0005)
    for sx in (-1.0, 1.0):
        for sz in (-1.0, 1.0):
            add_bolt_u(bm_shut, (sx * (w * 0.42), h * 0.5 + 0.002, sz * (d * 0.41)), radius=0.004, depth=0.003, axis_u='Y')
    if has_fins:
        for i in range(3):
            xx = -0.068 + i * 0.014
            add_box_u(bm_shut, (xx, h * 0.5 + 0.0045, -d * 0.30), (0.006, 0.006, 0.060), bevel=0.001)
    if has_armor:
        for sx in (-1.0, 1.0):
            for sz in (-1.0, 1.0):
                add_box_u(bm_shut, (sx * (w * 0.46), 0.0, sz * (d * 0.45)), (0.026, h + 0.008, 0.026), bevel=0.003)
    finalize_obj("Disk_Shutter", bm_shut, mat_shutter, bake_objs)

    # 3. Label plate & recessed optical bay frame
    bm_label = bmesh.new()
    add_box_u(bm_label, (0.0, h * 0.5 + 0.0015, 0.028), (0.136, 0.003, 0.088), bevel=0.001)
    finalize_obj("Disk_LabelPlate", bm_label, mat_label, bake_objs)

    bm_dark = bmesh.new()
    add_box_u(bm_dark, (0.0, h * 0.5 + 0.0034, 0.028), (0.118, 0.004, 0.060), bevel=0.001)
    add_cyl_u(bm_dark, (0.0, -h * 0.5 - 0.002, 0.0), 0.028, 0.028, 0.005, segs=20, axis_u='Y')
    finalize_obj("Disk_Frame", bm_dark, mat_dark, bake_objs)

    # 4. Edge-connector contact pins & write-protect latch
    bm_pins = bmesh.new()
    add_box_u(bm_pins, (-w * 0.41, h * 0.5 + 0.003, d * 0.36), (0.018, 0.005, 0.014), bevel=0.001)
    for i in range(6):
        xx = -0.032 + i * 0.0128
        add_box_u(bm_pins, (xx, 0.0, -d * 0.5 - 0.001), (0.007, h * 0.46, 0.005), bevel=0.0005)
    finalize_obj("Disk_Contacts", bm_pins, mat_pin, bake_objs)

    # 5. Dynamic glowing tier core bars + capacity LED pips
    bm_glow = bmesh.new()
    if bar_count == 1:
        add_box_u(bm_glow, (0.0, h * 0.5 + 0.006, 0.028), (0.094, 0.004, 0.024), bevel=0.001)
    elif bar_count == 2:
        add_box_u(bm_glow, (0.0, h * 0.5 + 0.006, 0.016), (0.096, 0.004, 0.015), bevel=0.001)
        add_box_u(bm_glow, (0.0, h * 0.5 + 0.006, 0.040), (0.096, 0.004, 0.015), bevel=0.001)
    else:
        for i in range(3):
            zz = 0.010 + i * 0.018
            add_box_u(bm_glow, (0.0, h * 0.5 + 0.006, zz), (0.098, 0.004, 0.011), bevel=0.001)
    # Tier LED pips along bottom-left corner
    pip_count = 1 if bar_count == 1 else (2 if bar_count == 2 else 4)
    for i in range(pip_count):
        px = w * 0.38 - i * 0.016
        add_box_u(bm_glow, (px, h * 0.5 + 0.0035, d * 0.36), (0.011, 0.004, 0.011), bevel=0.001)
    finalize_obj("Disk_CoreGlow", bm_glow, mat_glow, dyn_objs)

    out_blend = os.path.join(out_dir, f"{tier_name}.blend")
    out_obj = os.path.join(out_dir, f"{tier_name}.obj")
    out_ao = os.path.join(out_dir, f"{tier_name}_ao.png")
    bake_contact_ao(bake_objs, [mat_shell, mat_shutter, mat_dark, mat_label, mat_pin], out_ao, res=512, samples=16)
    export_blend_and_obj(out_blend, out_obj, bake_objs + dyn_objs)


def main():
    build_disk_tier(
        "storage_disk_1k",
        os.path.join(MODELS_ROOT, "storage_disk_1k"),
        shell_rgb=(0.17, 0.22, 0.26),
        shutter_rgb=(0.74, 0.77, 0.80),
        pin_rgb=(0.82, 0.48, 0.24),
        glow_rgb=(0.16, 0.90, 0.48),
        bar_count=1,
        has_fins=False,
        has_armor=False,
    )
    build_disk_tier(
        "storage_disk_4k",
        os.path.join(MODELS_ROOT, "storage_disk_4k"),
        shell_rgb=(0.14, 0.24, 0.34),
        shutter_rgb=(0.78, 0.82, 0.86),
        pin_rgb=(0.84, 0.68, 0.28),
        glow_rgb=(0.10, 0.88, 1.00),
        bar_count=2,
        has_fins=True,
        has_armor=False,
    )
    build_disk_tier(
        "storage_disk_16k",
        os.path.join(MODELS_ROOT, "storage_disk_16k"),
        shell_rgb=(0.15, 0.14, 0.22),
        shutter_rgb=(0.88, 0.72, 0.30),
        pin_rgb=(0.94, 0.76, 0.26),
        glow_rgb=(1.00, 0.68, 0.12),
        bar_count=3,
        has_fins=True,
        has_armor=True,
    )


if __name__ == "__main__":
    main()
