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


def build_gauge_round_analog():
    """
    Reusable Round Industrial Pressure / Voltage / Temperature Analog Gauge
    Local Coordinates (meters, direct world scale = 1.0):
      - Origin (0, 0, 0): Back-center flush against host panel surface (Y = 0.00)
      - Protrudes toward -Y (front bezel rim at Y = -0.036)
      - Outer flange diameter: ~0.128m (bezel diameter 0.108m)
    Material Slots:
      - Mat_PartBrass : stepped brass bezel ring & mounting ears
      - Mat_PartIron  : rear barrel housing, mounting bolts, scale ticks
      - Mat_PartDial  : vintage off-white circular dial face
      - Mat_PartRed   : indicator needle & red danger zone ticks
    """
    clear_scene()

    mat_brass = make_preview_mat("Mat_PartBrass", (0.76, 0.58, 0.22), metallic=0.84, roughness=0.36)
    mat_iron = make_preview_mat("Mat_PartIron", (0.20, 0.22, 0.25), metallic=0.55, roughness=0.56)
    mat_dial = make_preview_mat("Mat_PartDial", (0.86, 0.83, 0.75), metallic=0.05, roughness=0.72)
    mat_red = make_preview_mat("Mat_PartRed", (0.76, 0.16, 0.12), metallic=0.18, roughness=0.48)

    # 1. Rear Barrel Housing, 3 Flange Mounting Bolts & Raised Scale Ticks (Mat_PartIron)
    bm_iron = bmesh.new()
    # Mounting flange disk flush at Y = 0.00
    add_cyl(bm_iron, (0.0, -0.004, 0.0), 0.064, 0.064, 0.008, segs=28, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    # Main cylindrical body (Y: -0.026 .. -0.004)
    add_cyl(bm_iron, (0.0, -0.015, 0.0), 0.052, 0.052, 0.022, segs=28, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    # 3 perimeter mounting bolts at 120 deg intervals
    for k in range(3):
        ang = math.radians(90.0 + k * 120.0)
        add_bolt(bm_iron, (math.cos(ang) * 0.057, -0.010, math.sin(ang) * 0.057),
                 radius=0.0048, height=0.005, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    # 9 scale tick marks around dial perimeter (from -135 deg to +135 deg)
    for k in range(9):
        ang = math.radians(-135.0 + k * 33.75)
        r_t = 0.036
        tx = math.sin(ang) * r_t
        tz = math.cos(ang) * r_t
        tlen = 0.0085 if (k % 2 == 0) else 0.0055
        add_box(bm_iron, (tx, -0.0268, tz), (0.0024, 0.0025, tlen), rot_euler=(0.0, ang, 0.0))
    # Center needle hub screw
    add_cyl(bm_iron, (0.0, -0.031, 0.0), 0.007, 0.006, 0.006, segs=12, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    create_part_mesh("RoundGauge_Housing", bm_iron, mat_iron, smooth=False, bevel_width=0.0015)

    # 2. Stepped Brass Front Bezel Ring (Mat_PartBrass)
    bm_brass = bmesh.new()
    add_hollow_ring_y(bm_brass, (0.0, -0.028, 0.0), 0.055, 0.044, 0.014, segs=32)
    add_hollow_ring_y(bm_brass, (0.0, -0.034, 0.0), 0.052, 0.045, 0.006, segs=32)
    create_part_mesh("RoundGauge_BrassBezel", bm_brass, mat_brass, smooth=False, bevel_width=0.0015)

    # 3. Circular Off-White Dial Face (Mat_PartDial)
    bm_dial = bmesh.new()
    add_cyl(bm_dial, (0.0, -0.025, 0.0), 0.045, 0.045, 0.003, segs=28, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    create_part_mesh("RoundGauge_DialFace", bm_dial, mat_dial, smooth=True)

    # 4A. Static Red Danger Zone Marks (Mat_PartRed)
    bm_zone = bmesh.new()
    for deg in (95.0, 118.0):
        a = math.radians(deg)
        add_box(bm_zone, (math.sin(a) * 0.036, -0.0272, math.cos(a) * 0.036),
                (0.0035, 0.0028, 0.009), rot_euler=(0.0, a, 0.0))
    create_part_mesh("RoundGauge_RedZone", bm_zone, mat_red, smooth=False)

    # 4B. Animated Pointer Needle (vertical neutral pose at 0 deg, pivot at (0, -0.0295, 0.0))
    bm_needle = bmesh.new()
    add_box(bm_needle, (0.0, -0.0295, 0.014), (0.0032, 0.0025, 0.042))
    create_part_mesh("RoundGauge_Needle", bm_needle, mat_red, smooth=False)

    blend_path = os.path.join(SCRIPT_DIR, "gauge_round_analog.blend")
    obj_path = os.path.join(SCRIPT_DIR, "gauge_round_analog.obj")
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
    print(f"[CommonPart] Built gauge_round_analog.blend & .obj (tris={total_tris})")
    render_part_preview((0.16, -0.24, 0.10), (0.0, -0.015, 0.0), os.path.join(SCRIPT_DIR, "preview_gauge_round_analog.png"))


if __name__ == "__main__":
    build_gauge_round_analog()
