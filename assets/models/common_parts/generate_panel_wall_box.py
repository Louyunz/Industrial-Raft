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


def build_panel_wall_box():
    """
    Reusable Waterproof Wall-Mount Industrial Instrument Junction Box
    Local Coordinates (meters, direct world scale = 1.0):
      - Origin (0, 0, 0): Back-center flush against host machine wall (Y = 0.00)
      - Protrudes toward -Y (front mounting face at Y = -0.155)
      - Overall size: 0.42m (W) x 0.16m (D) x 0.34m (H)
      - Front usable instrument area: X: -0.16..+0.16, Z: -0.12..+0.12 at Y = -0.155
    Material Slots:
      - Mat_PartDark   : main waterproof enclosure & lid
      - Mat_PartIron   : mounting ears, latches, bolts
      - Mat_PartRubber : lid perimeter waterproof gasket
      - Mat_PartBrass  : bottom armored cable glands
    """
    clear_scene()

    mat_dark = make_preview_mat("Mat_PartDark", (0.16, 0.19, 0.23), metallic=0.35, roughness=0.58)
    mat_iron = make_preview_mat("Mat_PartIron", (0.24, 0.26, 0.29), metallic=0.55, roughness=0.56)
    mat_rubber = make_preview_mat("Mat_PartRubber", (0.10, 0.11, 0.12), metallic=0.04, roughness=0.82)
    mat_brass = make_preview_mat("Mat_PartBrass", (0.76, 0.58, 0.22), metallic=0.84, roughness=0.38)

    # 1. Main Box Body & Hinged Front Cover (Mat_PartDark)
    bm_dark = bmesh.new()
    # Rear body (Y: -0.120 .. 0.000)
    add_box(bm_dark, (0.0, -0.060, 0.0), (0.38, 0.120, 0.30))
    # Overhanging front lid (Y: -0.155 .. -0.128)
    add_box(bm_dark, (0.0, -0.1415, 0.0), (0.40, 0.027, 0.32))
    create_part_mesh("WallBox_Body", bm_dark, mat_dark, smooth=False, bevel_width=0.006)

    # 2. Waterproof Perimeter Gasket Seam (Mat_PartRubber)
    bm_rub = bmesh.new()
    add_box(bm_rub, (0.0, -0.124, 0.0), (0.388, 0.010, 0.308))
    create_part_mesh("WallBox_Gasket", bm_rub, mat_rubber, smooth=False, bevel_width=0.002)

    # 3. Corner Mounting Ears, Side Hinges, Clasp Latches & Lid Bolts (Mat_PartIron)
    bm_iron = bmesh.new()
    # 4 wall-mount bracket ears flush at Y = 0.00
    for sx in (-0.205, 0.205):
        for sz in (-0.115, 0.115):
            add_box(bm_iron, (sx, -0.012, sz), (0.042, 0.024, 0.050))
            add_bolt(bm_iron, (sx, -0.028, sz), radius=0.011, height=0.012, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    # 2 barrel hinges on +X side
    for sz in (-0.08, 0.08):
        add_cyl(bm_iron, (0.202, -0.124, sz), 0.012, 0.012, 0.052, segs=10)
    # 2 toggle clasp latches on -X side
    for sz in (-0.08, 0.08):
        add_box(bm_iron, (-0.200, -0.124, sz), (0.022, 0.044, 0.032))
    # 4 corner lid screws on front face
    for sx in (-0.176, 0.176):
        for sz in (-0.136, 0.136):
            add_bolt(bm_iron, (sx, -0.158, sz), radius=0.009, height=0.008, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    create_part_mesh("WallBox_Hardware", bm_iron, mat_iron, smooth=False, bevel_width=0.002)

    # 4. Dual Bottom Brass Armored Cable Glands (Mat_PartBrass)
    bm_brass = bmesh.new()
    for gx in (-0.075, 0.075):
        add_cyl(bm_brass, (gx, -0.060, -0.162), 0.020, 0.020, 0.024, segs=6)
        add_cyl(bm_brass, (gx, -0.060, -0.184), 0.015, 0.013, 0.022, segs=12)
    create_part_mesh("WallBox_CableGlands", bm_brass, mat_brass, smooth=False, bevel_width=0.002)

    blend_path = os.path.join(SCRIPT_DIR, "panel_wall_box.blend")
    obj_path = os.path.join(SCRIPT_DIR, "panel_wall_box.obj")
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
    print(f"[CommonPart] Built panel_wall_box.blend & .obj (tris={total_tris})")
    render_part_preview((0.55, -0.68, 0.30), (0.0, -0.08, -0.02), os.path.join(SCRIPT_DIR, "preview_panel_wall_box.png"))


if __name__ == "__main__":
    build_panel_wall_box()
