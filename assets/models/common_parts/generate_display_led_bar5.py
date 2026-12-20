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
    add_bolt,
    create_part_mesh,
    render_part_preview,
)


def build_display_led_bar5():
    """
    Reusable 5-Segment Recessed Industrial Progress LED Bar
    Local Coordinates (meters, direct world scale = 1.0):
      - Origin (0, 0, 0): Back-center flush against host panel surface (Y = 0.00)
      - Protrudes toward -Y (bezel front at Y = -0.022)
      - Overall size: 0.48m (W) x 0.11m (H) x 0.022m (D)
    Separate Objects for Unity Runtime Progress Lighting:
      - LedBar_Housing  (Mat_PartIron)    -> baked into host machine atlas
      - ProgressBar_0..4 (Mat_ProgressBar) -> kept unbaked for runtime emissive progress updates!
    """
    clear_scene()

    mat_iron = make_preview_mat("Mat_PartIron", (0.18, 0.20, 0.23), metallic=0.55, roughness=0.56)
    mat_bar = make_preview_mat("Mat_ProgressBar", (0.16, 0.85, 0.45), metallic=0.05, roughness=0.25)

    # 1. Recessed Cast-Iron Housing, Divider Ribs & 4 Corner Screws (Mat_PartIron)
    bm_iron = bmesh.new()
    # Backing plate (Y: -0.008 .. 0.000)
    add_box(bm_iron, (0.0, -0.004, 0.0), (0.48, 0.008, 0.112))
    # Top & bottom hooded bezel bars (Y: -0.022 .. -0.006)
    add_box(bm_iron, (0.0, -0.014,  0.047), (0.47, 0.016, 0.016))
    add_box(bm_iron, (0.0, -0.014, -0.047), (0.47, 0.016, 0.016))
    # Left & right end caps + 4 inner cell dividers separating the 5 LED bars
    for dx in (-0.228, -0.135, -0.045, 0.045, 0.135, 0.228):
        w = 0.014 if abs(dx) > 0.20 else 0.012
        add_box(bm_iron, (dx, -0.014, 0.0), (w, 0.016, 0.086))
    # 4 corner bolts
    for bx in (-0.224, 0.224):
        for bz in (-0.046, 0.046):
            add_bolt(bm_iron, (bx, -0.024, bz), radius=0.005, height=0.004, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    create_part_mesh("LedBar_Housing", bm_iron, mat_iron, smooth=False, bevel_width=0.002)

    # 2. Five Independent Progress LED Cell Lenses (ProgressBar_0 .. ProgressBar_4)
    for i in range(5):
        bm_cell = bmesh.new()
        cx = -0.18 + i * 0.09
        add_box(bm_cell, (cx, -0.014, 0.0), (0.068, 0.014, 0.072))
        create_part_mesh(f"ProgressBar_{i}", bm_cell, mat_bar, smooth=False, bevel_width=0.002)

    blend_path = os.path.join(SCRIPT_DIR, "display_led_bar5.blend")
    obj_path = os.path.join(SCRIPT_DIR, "display_led_bar5.obj")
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
    print(f"[CommonPart] Built display_led_bar5.blend & .obj (tris={total_tris})")
    render_part_preview((0.40, -0.52, 0.20), (0.0, -0.01, 0.0), os.path.join(SCRIPT_DIR, "preview_display_led_bar5.png"))


if __name__ == "__main__":
    build_display_led_bar5()
