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


def build_panel_console_pedestal():
    """
    Reusable Industrial Sloped Control Console Pedestal
    Local Coordinates (meters, direct world scale = 1.0):
      - Origin (0, 0, 0): Bottom-center resting on machine deck (Z = 0.00)
      - Front faces -Y
      - Overall footprint: 0.64m (W) x 0.42m (D) x 0.96m (H)
      - Top sloped instrument mounting plane:
          Center ~(0.0, -0.155, 0.895), Normal tilted 18 deg upward (rot_euler=(rad(-18), 0, 0))
          Usable panel face: 0.54m (W) x 0.16m (H)
      - Front vertical door face: Y = -0.170, usable hatch area X: -0.22..+0.22, Z: 0.12..0.72
      - Top flat beacon shelf: Z = 0.960, Y: +0.02..+0.14
    Material Slots:
      - Mat_PartDark  : main cabinet shell, door frame, sloped hood
      - Mat_PartIron  : base anchor skirt, hinges, D-handle, corner bolts
    """
    clear_scene()

    mat_dark = make_preview_mat("Mat_PartDark", (0.16, 0.19, 0.23), metallic=0.35, roughness=0.58)
    mat_iron = make_preview_mat("Mat_PartIron", (0.24, 0.26, 0.29), metallic=0.55, roughness=0.56)

    # 1. Main Cabinet Body & Sloped Top Instrument Hood (Mat_PartDark)
    bm_dark = bmesh.new()
    # Main rectangular enclosure (Z: 0.04 .. 0.82)
    add_box(bm_dark, (0.0, 0.0, 0.43), (0.58, 0.34, 0.78))
    # Recessed front door panel frame (4 perimeter trim bars at Y = -0.176)
    add_box(bm_dark, (0.0, -0.176, 0.775), (0.54, 0.020, 0.032))
    add_box(bm_dark, (0.0, -0.176, 0.075), (0.54, 0.020, 0.032))
    add_box(bm_dark, (-0.255, -0.176, 0.425), (0.032, 0.020, 0.72))
    add_box(bm_dark, ( 0.255, -0.176, 0.425), (0.032, 0.020, 0.72))
    # Sloped top console hood (tilted -18 deg around X so front face looks slightly up at player)
    add_box(bm_dark, (0.0, -0.02, 0.87), (0.62, 0.40, 0.18), rot_euler=(math.radians(-18.0), 0.0, 0.0))
    # Rear flat top cap shelf for status beacon / cable entry (Z: 0.90 .. 0.96)
    add_box(bm_dark, (0.0, 0.08, 0.93), (0.60, 0.20, 0.06))
    # Side cooling louver ribs (4 recessed horizontal slats on left & right walls)
    for sx in (-0.294, 0.294):
        for lz in (0.24, 0.29, 0.34, 0.39):
            add_box(bm_dark, (sx, 0.02, lz), (0.014, 0.18, 0.016))
    create_part_mesh("Console_CabinetBody", bm_dark, mat_dark, smooth=False, bevel_width=0.007)

    # 2. Cast-Iron Base Anchor Skirt, Hinges, D-Handle, Latches & Bolts (Mat_PartIron)
    bm_iron = bmesh.new()
    # Heavy bolted base flange skirt (Z: 0.00 .. 0.044)
    add_box(bm_iron, (0.0, 0.0, 0.022), (0.64, 0.40, 0.044))
    for bx in (-0.285, 0.285):
        for by in (-0.165, 0.165):
            add_bolt(bm_iron, (bx, by, 0.050), radius=0.014, height=0.014)

    # 2 Heavy barrel hinges on +X side of door
    for hz in (0.20, 0.60):
        add_cyl(bm_iron, (0.285, -0.176, hz), 0.017, 0.017, 0.082, segs=12)
        add_box(bm_iron, (0.268, -0.176, hz), (0.030, 0.014, 0.055))

    # Industrial D-handle & keylock latch on -X side of door
    add_box(bm_iron, (-0.215, -0.208, 0.42), (0.018, 0.018, 0.13))
    add_box(bm_iron, (-0.215, -0.188, 0.476), (0.018, 0.032, 0.018))
    add_box(bm_iron, (-0.215, -0.188, 0.364), (0.018, 0.032, 0.018))
    add_cyl(bm_iron, (-0.215, -0.178, 0.56), 0.018, 0.018, 0.018, segs=12, rot_euler=(math.pi * 0.5, 0.0, 0.0))

    # Sloped hood side cheek bolts
    for sx, sgn in ((-0.314, -1.0), (0.314, 1.0)):
        for by, bz in ((-0.15, 0.86), (0.08, 0.90)):
            add_bolt(bm_iron, (sx, by, bz), radius=0.011, height=0.010, rot_euler=(0.0, math.pi * 0.5, 0.0))
    create_part_mesh("Console_Hardware", bm_iron, mat_iron, smooth=False, bevel_width=0.003)

    blend_path = os.path.join(SCRIPT_DIR, "panel_console_pedestal.blend")
    obj_path = os.path.join(SCRIPT_DIR, "panel_console_pedestal.obj")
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
    print(f"[CommonPart] Built panel_console_pedestal.blend & .obj (tris={total_tris})")
    render_part_preview((1.05, -1.35, 1.05), (0.0, 0.0, 0.48), os.path.join(SCRIPT_DIR, "preview_panel_console_pedestal.png"))


if __name__ == "__main__":
    build_panel_console_pedestal()
