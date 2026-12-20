import bpy
import bmesh
import math
import os
import sys

SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
if SCRIPT_DIR not in sys.path:
    sys.path.insert(0, SCRIPT_DIR)

from parts_lib import (
    clear_scene,
    make_preview_mat,
    add_box,
    add_cyl,
    add_bolt,
    create_part_mesh,
    render_part_preview,
)


def build_switch_rotary_selector():
    """
    Reusable Industrial Wing-Knob Rotary Selector Switch
    Local Coordinates (meters, direct world scale = 1.0):
      - Origin (0, 0, 0): Back-center flush against host panel surface (Y = 0.00)
      - Protrudes toward -Y (knob tip at Y = -0.048)
      - Footprint: 0.072m (W) x 0.082m (H) x 0.048m (D)
    Material Slots:
      - Mat_PartSteel : stamped legend escutcheon plate with 3 position detents
      - Mat_PartBrass : threaded collar & hex locking nut
      - Mat_PartDark  : heavy bakelite/cast wing-grip selector knob
    """
    clear_scene()

    mat_steel = make_preview_mat("Mat_PartSteel", (0.50, 0.53, 0.56), metallic=0.68, roughness=0.46)
    mat_brass = make_preview_mat("Mat_PartBrass", (0.76, 0.58, 0.22), metallic=0.84, roughness=0.38)
    mat_dark = make_preview_mat("Mat_PartDark", (0.12, 0.13, 0.15), metallic=0.22, roughness=0.52)

    # 1. Stamped Legend Escutcheon Plate & 3 Raised Position Index Dots (Mat_PartSteel)
    bm_steel = bmesh.new()
    add_box(bm_steel, (0.0, -0.004, 0.004), (0.072, 0.008, 0.082))
    # 3 raised index detents at -45 deg, 0 deg, +45 deg around top arc
    for deg in (-45.0, 0.0, 45.0):
        ang = math.radians(deg)
        add_cyl(bm_steel, (math.sin(ang) * 0.028, -0.009, math.cos(ang) * 0.028),
                0.0038, 0.0032, 0.004, segs=10, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    # 4 corner mounting rivets
    for sx in (-0.028, 0.028):
        for sz in (-0.029, 0.037):
            add_bolt(bm_steel, (sx, -0.010, sz), radius=0.0035, height=0.004, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    create_part_mesh("RotarySwitch_Plate", bm_steel, mat_steel, smooth=False, bevel_width=0.0015)

    # 2. Brass Locking Hex Nut & Collar (Mat_PartBrass)
    bm_brass = bmesh.new()
    add_cyl(bm_brass, (0.0, -0.012, 0.0), 0.020, 0.020, 0.009, segs=6, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    add_cyl(bm_brass, (0.0, -0.019, 0.0), 0.015, 0.014, 0.008, segs=20, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    create_part_mesh("RotarySwitch_Nut", bm_brass, mat_brass, smooth=False, bevel_width=0.001)

    # 3. Industrial Wing-Grip Selector Knob (rotated to +45 deg "ON" position) (Mat_PartDark)
    bm_dark = bmesh.new()
    knob_ang = math.radians(45.0)
    # Cylindrical rotary skirt
    add_cyl(bm_dark, (0.0, -0.029, 0.0), 0.021, 0.019, 0.016, segs=24, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    # Sculpted wing handle bar across face
    add_box(bm_dark, (0.0, -0.040, 0.0), (0.011, 0.018, 0.048), rot_euler=(0.0, knob_ang, 0.0))
    # Pointed nose tip on the wing
    add_box(bm_dark, (math.sin(knob_ang) * 0.021, -0.036, math.cos(knob_ang) * 0.021),
            (0.006, 0.012, 0.014), rot_euler=(0.0, knob_ang, 0.0))
    create_part_mesh("RotarySwitch_Knob", bm_dark, mat_dark, smooth=False, bevel_width=0.002)

    blend_path = os.path.join(SCRIPT_DIR, "switch_rotary_selector.blend")
    obj_path = os.path.join(SCRIPT_DIR, "switch_rotary_selector.obj")
    bpy.ops.wm.save_as_mainfile(filepath=blend_path)
    bpy.ops.wm.obj_export(
        filepath=obj_path,
        export_selected_objects=False,
        export_materials=True,
        export_uv=True,
        export_normals=True,
        export_triangulated_mesh=True,
        forward_axis='NEGATIVE_Z',
        up_axis='Y',
    )

    total_tris = sum(
        sum(max(0, len(p.vertices) - 2) for p in o.data.polygons)
        for o in bpy.context.scene.objects if o.type == 'MESH'
    )
    print(f"[CommonPart] Built switch_rotary_selector.blend & .obj (tris={total_tris})")
    render_part_preview((0.12, -0.18, 0.09), (0.0, -0.02, 0.0), os.path.join(SCRIPT_DIR, "preview_switch_rotary_selector.png"))


if __name__ == "__main__":
    build_switch_rotary_selector()
