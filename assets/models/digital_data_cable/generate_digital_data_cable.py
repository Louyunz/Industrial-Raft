"""
Blender 5.x generator for ME Data Cable (IR_Placeable_DigitalDataCable / MECBL).
Runtime .obj exports low-profile JunctionBoxBase, JunctionBoxRim, ElbowJoint, StatusLed (Y <= 0.042m).
.blend ALSO contains Icon_CableArms / Icon_CableClamps / Icon_CableCoreGlow for crisp 3-way 3D icon render.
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

OUT_BLEND = os.path.join(SCRIPT_DIR, "digital_data_cable.blend")
OUT_OBJ = os.path.join(SCRIPT_DIR, "digital_data_cable.obj")
OUT_AO = os.path.join(SCRIPT_DIR, "digital_data_cable_ao.png")


def main():
    clear_scene()

    mat_box = make_mat("Mat_CableBox", (0.14, 0.18, 0.23), metallic=0.68, roughness=0.46)
    mat_trim = make_mat("Mat_CableTrim", (0.48, 0.56, 0.64), metallic=0.84, roughness=0.30)
    mat_jacket = make_mat("Mat_CableJacket", (0.11, 0.15, 0.20), metallic=0.35, roughness=0.50)
    mat_led = make_mat("Mat_CableLed", (0.10, 0.90, 1.00), metallic=0.10, roughness=0.18,
                       emission=(0.08, 0.88, 1.00), emission_strength=4.2)

    bake_objs = []
    dyn_objs = []
    icon_objs = []

    # Runtime junction box (grouped as JunctionBoxBase & JunctionBoxRim -> parented under JunctionBoxRoot in C#)
    bm_box = bmesh.new()
    add_box_u(bm_box, (0.0, 0.017, 0.0), (0.150, 0.034, 0.150), bevel=0.006)
    finalize_obj("JunctionBoxBase", bm_box, mat_box, bake_objs)

    bm_rim = bmesh.new()
    add_box_u(bm_rim, (0.0, 0.035, 0.0), (0.122, 0.009, 0.122), bevel=0.003)
    for sx in (-0.056, 0.056):
        for sz in (-0.056, 0.056):
            add_bolt_u(bm_rim, (sx, 0.039, sz), radius=0.007, depth=0.006, axis_u='Y')
    finalize_obj("JunctionBoxRim", bm_rim, mat_trim, bake_objs)

    bm_elbow = bmesh.new()
    add_sphere_u(bm_elbow, (0.0, 0.017, 0.0), 0.022, segs=16, rings=10)
    finalize_obj("ElbowJoint", bm_elbow, mat_box, dyn_objs, smooth=True)

    bm_led = bmesh.new()
    add_box_u(bm_led, (0.0, 0.041, 0.0), (0.058, 0.007, 0.058), bevel=0.002)
    finalize_obj("StatusLed", bm_led, mat_led, dyn_objs)

    # Icon-only 3-way T-junction conduit arms (kept in .blend, excluded from runtime .obj!)
    bm_arms = bmesh.new()
    add_cyl_u(bm_arms, (0.0, 0.017, 0.0), 0.018, 0.018, 0.56, segs=16, axis_u='X')
    add_cyl_u(bm_arms, (0.0, 0.017, 0.16), 0.018, 0.018, 0.30, segs=16, axis_u='Z')
    finalize_obj("Icon_CableArms", bm_arms, mat_jacket, icon_objs, smooth=True)

    bm_clamps = bmesh.new()
    for cx in (-0.18, 0.18):
        add_cyl_u(bm_clamps, (cx, 0.017, 0.0), 0.027, 0.027, 0.032, segs=16, axis_u='X')
    add_cyl_u(bm_clamps, (0.0, 0.017, 0.18), 0.027, 0.027, 0.032, segs=16, axis_u='Z')
    finalize_obj("Icon_CableClamps", bm_clamps, mat_trim, icon_objs, smooth=True)

    bm_core = bmesh.new()
    add_box_u(bm_core, (0.0, 0.036, 0.0), (0.55, 0.009, 0.012), bevel=0.002)
    add_box_u(bm_core, (0.0, 0.036, 0.155), (0.012, 0.009, 0.29), bevel=0.002)
    finalize_obj("Icon_CableCoreGlow", bm_core, mat_led, icon_objs)

    bake_contact_ao(bake_objs, [mat_box, mat_trim], OUT_AO, res=512, samples=16)
    export_blend_and_obj(OUT_BLEND, OUT_OBJ, bake_objs + dyn_objs, icon_objs)


if __name__ == "__main__":
    main()
