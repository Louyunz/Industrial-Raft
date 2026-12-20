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


def build_panel_mount_plate():
    """
    Reusable Modular Instrument Sub-Panel Mounting Plate
    Local Coordinates (meters, direct world scale = 1.0):
      - Origin (0, 0, 0): Back-center flush against host machine surface (Y = 0.00)
      - Protrudes toward -Y (front instrument mounting surface at Y = -0.016)
      - Default size: 0.48m (W) x 0.28m (H) x 0.018m (D) (can be scaled freely on X/Z)
    Material Slots:
      - Mat_PartDark : main beveled instrument mounting plate
      - Mat_PartIron : raised perimeter trim rail & 6 mounting hex bolts
    """
    clear_scene()

    mat_dark = make_preview_mat("Mat_PartDark", (0.16, 0.19, 0.23), metallic=0.38, roughness=0.58)
    mat_iron = make_preview_mat("Mat_PartIron", (0.24, 0.26, 0.29), metallic=0.56, roughness=0.55)

    # 1. Main Beveled Backing Plate (Mat_PartDark)
    bm_dark = bmesh.new()
    add_box(bm_dark, (0.0, -0.008, 0.0), (0.48, 0.016, 0.28))
    create_part_mesh("MountPlate_Body", bm_dark, mat_dark, smooth=False, bevel_width=0.004)

    # 2. Perimeter Frame Trim, Bottom Louver Slats & 6 Hex Bolts (Mat_PartIron)
    bm_iron = bmesh.new()
    # Thin raised border frame (Y: -0.020 .. -0.014)
    add_box(bm_iron, (0.0, -0.017,  0.130), (0.46, 0.006, 0.014))
    add_box(bm_iron, (0.0, -0.017, -0.130), (0.46, 0.006, 0.014))
    add_box(bm_iron, (-0.224, -0.017, 0.0), (0.014, 0.006, 0.266))
    add_box(bm_iron, ( 0.224, -0.017, 0.0), (0.014, 0.006, 0.266))
    # 6 perimeter mounting bolts
    for bx in (-0.215, 0.0, 0.215):
        for bz in (-0.122, 0.122):
            add_bolt(bm_iron, (bx, -0.022, bz), radius=0.007, height=0.006, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    create_part_mesh("MountPlate_Frame", bm_iron, mat_iron, smooth=False, bevel_width=0.0015)

    blend_path = os.path.join(SCRIPT_DIR, "panel_mount_plate.blend")
    obj_path = os.path.join(SCRIPT_DIR, "panel_mount_plate.obj")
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
    print(f"[CommonPart] Built panel_mount_plate.blend & .obj (tris={total_tris})")
    render_part_preview((0.46, -0.60, 0.22), (0.0, -0.01, 0.0), os.path.join(SCRIPT_DIR, "preview_panel_mount_plate.png"))


if __name__ == "__main__":
    build_panel_mount_plate()
