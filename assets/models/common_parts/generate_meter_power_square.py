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


def build_meter_power_square():
    """
    Reusable Industrial Square Analog Power / Ammeter Panel Gauge
    Local Coordinates (meters, direct world scale = 1.0):
      - Origin (0, 0, 0): Back-center flush against host panel surface (Y = 0.00)
      - Protrudes toward -Y (front bezel face at Y = -0.028)
      - Standard size: 0.13m (W) x 0.13m (H) x 0.032m (D)
    Material Slots:
      - Mat_PartIron   : outer cast bezel frame, corner screws, zero-adjust screw, scale ticks
      - Mat_PartDial   : warm off-white vintage instrument dial faceplate
      - Mat_PartRed    : indicator needle & overload red zone arc
      - Mat_PartBrass  : center pivot cap & zero-adjuster collar
    """
    clear_scene()

    mat_iron = make_preview_mat("Mat_PartIron", (0.18, 0.20, 0.23), metallic=0.52, roughness=0.56)
    mat_dial = make_preview_mat("Mat_PartDial", (0.86, 0.83, 0.75), metallic=0.05, roughness=0.72)
    mat_red = make_preview_mat("Mat_PartRed", (0.76, 0.16, 0.12), metallic=0.18, roughness=0.48)
    mat_brass = make_preview_mat("Mat_PartBrass", (0.76, 0.58, 0.22), metallic=0.84, roughness=0.36)

    # 1. Outer Square Bezel Frame, Corner Screws, Raised Scale Ticks & Zero-Adjuster (Mat_PartIron)
    bm_iron = bmesh.new()
    # Backing flange plate (Y: -0.010 .. 0.000)
    add_box(bm_iron, (0.0, -0.005, 0.0), (0.132, 0.010, 0.132))
    # Raised 4-bar window bezel forming a recessed viewing well (Y: -0.026 .. -0.008)
    add_box(bm_iron, (0.0, -0.017,  0.056), (0.126, 0.018, 0.016))
    add_box(bm_iron, (0.0, -0.017, -0.052), (0.126, 0.018, 0.024))
    add_box(bm_iron, (-0.055, -0.017, 0.002), (0.016, 0.018, 0.104))
    add_box(bm_iron, ( 0.055, -0.017, 0.002), (0.016, 0.018, 0.104))
    # 4 corner mounting screws
    for sx in (-0.054, 0.054):
        for sz in (-0.054, 0.054):
            add_bolt(bm_iron, (sx, -0.028, sz), radius=0.0055, height=0.005, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    # Raised metallic tick marks along top arc inside dial (centered at bottom pivot z=-0.032)
    piv_z = -0.030
    for k in range(7):
        ang = math.radians(42.0 + k * 16.0)  # 42 deg to 138 deg
        r_tick = 0.068
        tx = -math.cos(ang) * r_tick
        tz = piv_z + math.sin(ang) * r_tick
        tick_len = 0.011 if (k % 2 == 0) else 0.007
        add_box(bm_iron, (tx, -0.0135, tz), (0.0028, 0.003, tick_len), rot_euler=(0.0, -(ang - math.pi * 0.5), 0.0))
    create_part_mesh("PowerMeter_Bezel", bm_iron, mat_iron, smooth=False, bevel_width=0.002)

    # 2. Vintage Off-White Recessed Dial Faceplate (Mat_PartDial)
    bm_dial = bmesh.new()
    add_box(bm_dial, (0.0, -0.011, 0.004), (0.098, 0.004, 0.094))
    create_part_mesh("PowerMeter_DialFace", bm_dial, mat_dial, smooth=False)

    # 3A. Static Red Overload Zone Arc (Mat_PartRed)
    bm_zone = bmesh.new()
    for deg in (50.0, 62.0):
        ang = math.radians(deg)
        rx = math.cos(ang) * 0.066
        rz = piv_z + math.sin(ang) * 0.066
        add_box(bm_zone, (rx, -0.0138, rz), (0.012, 0.003, 0.0045), rot_euler=(0.0, math.pi * 0.5 - ang, 0.0))
    create_part_mesh("PowerMeter_RedZone", bm_zone, mat_red, smooth=False)

    # 3B. Animated Indicator Needle (vertical neutral pose at 0 deg, pivot at (0, -0.0175, -0.030))
    bm_needle = bmesh.new()
    add_box(bm_needle, (0.0, -0.0175, piv_z + 0.032), (0.0038, 0.003, 0.064))
    create_part_mesh("PowerMeter_Needle", bm_needle, mat_red, smooth=False)

    # 4. Brass Pivot Cap & Bottom Mechanical Zero-Adjust Screw (Mat_PartBrass)
    bm_brass = bmesh.new()
    add_cyl(bm_brass, (0.0, -0.019, piv_z), 0.009, 0.007, 0.007, segs=14, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    # Bottom mechanical zero-adjuster screw on lower bezel
    add_cyl(bm_brass, (0.0, -0.028, -0.052), 0.0075, 0.0075, 0.008, segs=12, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    create_part_mesh("PowerMeter_BrassCaps", bm_brass, mat_brass, smooth=True)

    blend_path = os.path.join(SCRIPT_DIR, "meter_power_square.blend")
    obj_path = os.path.join(SCRIPT_DIR, "meter_power_square.obj")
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
    print(f"[CommonPart] Built meter_power_square.blend & .obj (tris={total_tris})")
    render_part_preview((0.18, -0.26, 0.11), (0.0, -0.01, 0.0), os.path.join(SCRIPT_DIR, "preview_meter_power_square.png"))


if __name__ == "__main__":
    build_meter_power_square()
