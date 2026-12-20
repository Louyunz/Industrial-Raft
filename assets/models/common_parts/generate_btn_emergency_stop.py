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


def build_btn_emergency_stop():
    """
    Reusable Industrial Mushroom-Head Emergency Stop Button
    Local Coordinates (meters, direct world scale = 1.0):
      - Origin (0, 0, 0): Back-center flush against host panel surface (Y = 0.00)
      - Protrudes toward -Y (mushroom cap front at Y = -0.068)
      - Overall footprint: 0.11m x 0.11m x 0.068m
    Material Slots:
      - Mat_PartYellow : safety-yellow octagonal legend base & protective shroud collar
      - Mat_PartIron   : threaded locking nut, guard bolts, stem collar
      - Mat_PartRed    : chunky red mushroom-head push cap
    """
    clear_scene()

    mat_yellow = make_preview_mat("Mat_PartYellow", (0.88, 0.68, 0.12), metallic=0.14, roughness=0.54)
    mat_iron = make_preview_mat("Mat_PartIron", (0.22, 0.24, 0.27), metallic=0.58, roughness=0.52)
    mat_red = make_preview_mat("Mat_PartRed", (0.80, 0.14, 0.11), metallic=0.16, roughness=0.42)

    # 1. Safety-Yellow Octagonal Legend Base & Partial Anti-Accidental Guard Shroud (Mat_PartYellow)
    bm_yel = bmesh.new()
    # Octagonal base plate (Y: -0.016 .. 0.000)
    add_cyl(bm_yel, (0.0, -0.008, 0.0), 0.056, 0.054, 0.016, segs=8, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    # Anti-accidental outer collar ring around button base (Y: -0.036 .. -0.014)
    add_hollow_ring_y(bm_yel, (0.0, -0.025, 0.0), 0.046, 0.038, 0.022, segs=24)
    create_part_mesh("EStop_YellowBase", bm_yel, mat_yellow, smooth=False, bevel_width=0.0025)

    # 2. Metal Locking Nut, Stem & 4 Corner Mounting Bolts (Mat_PartIron)
    bm_iron = bmesh.new()
    # Hexagonal locking nut ring at base of stem
    add_cyl(bm_iron, (0.0, -0.021, 0.0), 0.024, 0.024, 0.012, segs=6, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    # Inner steel plunger stem (Y: -0.044 .. -0.022)
    add_cyl(bm_iron, (0.0, -0.033, 0.0), 0.015, 0.015, 0.022, segs=16, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    # 4 corner mounting bolts on octagonal base
    for k in range(4):
        ang = math.radians(45.0 + k * 90.0)
        add_bolt(bm_iron, (math.cos(ang) * 0.046, -0.018, math.sin(ang) * 0.046),
                 radius=0.0045, height=0.005, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    create_part_mesh("EStop_Hardware", bm_iron, mat_iron, smooth=False, bevel_width=0.0015)

    # 3. Chunky Red Mushroom-Head Cap (Mat_PartRed)
    bm_red = bmesh.new()
    # Lower flared skirt of mushroom head (Y: -0.056 .. -0.042)
    add_cyl(bm_red, (0.0, -0.049, 0.0), 0.028, 0.035, 0.014, segs=24, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    # Main grip rim (Y: -0.064 .. -0.054)
    add_cyl(bm_red, (0.0, -0.059, 0.0), 0.035, 0.033, 0.010, segs=24, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    # Slightly domed palm-strike top cap (Y: -0.068 .. -0.062)
    add_cyl(bm_red, (0.0, -0.065, 0.0), 0.031, 0.024, 0.006, segs=24, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    create_part_mesh("EStop_MushroomCap", bm_red, mat_red, smooth=False, bevel_width=0.002)

    blend_path = os.path.join(SCRIPT_DIR, "btn_emergency_stop.blend")
    obj_path = os.path.join(SCRIPT_DIR, "btn_emergency_stop.obj")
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
    print(f"[CommonPart] Built btn_emergency_stop.blend & .obj (tris={total_tris})")
    render_part_preview((0.15, -0.22, 0.11), (0.0, -0.03, 0.0), os.path.join(SCRIPT_DIR, "preview_btn_emergency_stop.png"))


if __name__ == "__main__":
    build_btn_emergency_stop()
