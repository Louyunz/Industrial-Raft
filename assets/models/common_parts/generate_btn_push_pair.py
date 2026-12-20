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
    add_hollow_ring_y,
    create_part_mesh,
    render_part_preview,
)


def build_btn_push_pair():
    """
    Reusable Industrial Start/Stop Dual Push-Button Station
    Local Coordinates (meters, direct world scale = 1.0):
      - Origin (0, 0, 0): Back-center flush against host panel surface (Y = 0.00)
      - Protrudes toward -Y (button face at Y = -0.036)
      - Footprint: 0.072m (W) x 0.132m (H) x 0.038m (D)
    Material Slots:
      - Mat_PartIron  : cast-iron button housing, protective button collars, corner bolts
      - Mat_PartGreen : recessed/shrouded green START button (top)
      - Mat_PartRed   : proud red STOP button (bottom)
    """
    clear_scene()

    mat_iron = make_preview_mat("Mat_PartIron", (0.20, 0.22, 0.25), metallic=0.56, roughness=0.55)
    mat_green = make_preview_mat("Mat_PartGreen", (0.18, 0.56, 0.24), metallic=0.14, roughness=0.45)
    mat_red = make_preview_mat("Mat_PartRed", (0.78, 0.16, 0.13), metallic=0.14, roughness=0.45)

    # 1. Cast-Iron Dual Button Enclosure & Protective Bezels (Mat_PartIron)
    bm_iron = bmesh.new()
    # Main rectangular housing (Y: -0.022 .. 0.000)
    add_box(bm_iron, (0.0, -0.011, 0.0), (0.072, 0.022, 0.132))
    # Shrouded collar ring around top START button (Z = +0.030) and bottom STOP button (Z = -0.030)
    add_hollow_ring_y(bm_iron, (0.0, -0.028,  0.030), 0.022, 0.016, 0.014, segs=24)
    add_hollow_ring_y(bm_iron, (0.0, -0.026, -0.030), 0.022, 0.016, 0.010, segs=24)
    # 4 corner mounting screws
    for sx in (-0.028, 0.028):
        for sz in (-0.056, 0.056):
            add_bolt(bm_iron, (sx, -0.024, sz), radius=0.004, height=0.004, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    create_part_mesh("PushPair_Housing", bm_iron, mat_iron, smooth=False, bevel_width=0.002)

    # 2. Shrouded Green START Plunger (flush inside collar to prevent accidental start) (Mat_PartGreen)
    bm_grn = bmesh.new()
    add_cyl(bm_grn, (0.0, -0.027, 0.030), 0.0145, 0.0138, 0.012, segs=22, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    create_part_mesh("PushPair_StartGreen", bm_grn, mat_green, smooth=False, bevel_width=0.0015)

    # 3. Proud Red STOP Plunger (protruding past collar for fast hit) (Mat_PartRed)
    bm_red = bmesh.new()
    add_cyl(bm_red, (0.0, -0.030, -0.030), 0.0148, 0.0140, 0.018, segs=22, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    create_part_mesh("PushPair_StopRed", bm_red, mat_red, smooth=False, bevel_width=0.0015)

    blend_path = os.path.join(SCRIPT_DIR, "btn_push_pair.blend")
    obj_path = os.path.join(SCRIPT_DIR, "btn_push_pair.obj")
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
    print(f"[CommonPart] Built btn_push_pair.blend & .obj (tris={total_tris})")
    render_part_preview((0.16, -0.22, 0.10), (0.0, -0.018, 0.0), os.path.join(SCRIPT_DIR, "preview_btn_push_pair.png"))


if __name__ == "__main__":
    build_btn_push_pair()
