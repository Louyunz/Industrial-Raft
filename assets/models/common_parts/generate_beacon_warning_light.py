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
    add_hollow_ring_z,
    create_part_mesh,
    render_part_preview,
)


def build_beacon_warning_light():
    """
    Reusable Caged Industrial Warning Beacon Light
    Local Coordinates (meters, direct world scale = 1.0):
      - Origin (0, 0, 0): Bottom-center resting on cabinet/machine top (Z = 0.00)
      - Extends upward along +Z to Z = 0.195m
      - Base flange diameter: 0.145m
    Separate Objects for Runtime Lighting:
      - Beacon_CageAndBase (Mat_PartIron)  -> baked into host machine atlas
      - Beacon_Lens        (Mat_StatusLed) -> kept unbaked so Unity can dynamically glow/tint!
    """
    clear_scene()

    mat_iron = make_preview_mat("Mat_PartIron", (0.20, 0.22, 0.25), metallic=0.58, roughness=0.54)
    mat_led = make_preview_mat("Mat_StatusLed", (0.95, 0.72, 0.14), metallic=0.05, roughness=0.18)

    # 1. Cast-Iron Flanged Base & Protective Wire Guard Cage (Mat_PartIron)
    bm_iron = bmesh.new()
    # Base mounting flange (Z: 0.00 .. 0.018)
    add_cyl(bm_iron, (0.0, 0.0, 0.009), 0.074, 0.070, 0.018, segs=24)
    # 4 mounting bolts around base flange
    for k in range(4):
        ang = math.radians(45.0 + k * 90.0)
        add_bolt(bm_iron, (math.cos(ang) * 0.060, math.sin(ang) * 0.060, 0.022), radius=0.007, height=0.008)
    # Stepped cast-iron socket collar (Z: 0.018 .. 0.052)
    add_cyl(bm_iron, (0.0, 0.0, 0.035), 0.056, 0.052, 0.034, segs=24)

    # Horizontal protective guard rings around the glowing lens
    add_hollow_ring_z(bm_iron, (0.0, 0.0, 0.095), 0.060, 0.053, 0.009, segs=24)
    add_hollow_ring_z(bm_iron, (0.0, 0.0, 0.148), 0.056, 0.049, 0.009, segs=24)
    # Top cap ring + crossed protective bars over dome
    add_hollow_ring_z(bm_iron, (0.0, 0.0, 0.186), 0.040, 0.033, 0.009, segs=20)
    add_box(bm_iron, (0.0, 0.0, 0.192), (0.076, 0.008, 0.008))
    add_box(bm_iron, (0.0, 0.0, 0.192), (0.008, 0.076, 0.008))
    # 4 vertical cage ribs connecting socket collar to top cap
    for k in range(4):
        ang = math.radians(k * 90.0)
        rx = math.cos(ang) * 0.054
        ry = math.sin(ang) * 0.054
        add_box(bm_iron, (rx, ry, 0.112), (0.009, 0.009, 0.130), rot_euler=(0.0, 0.0, ang))
        # Angled upper shoulder strut inward to top ring
        sx = math.cos(ang) * 0.045
        sy = math.sin(ang) * 0.045
        tilt_x = -math.sin(ang) * math.radians(32.0)
        tilt_y = math.cos(ang) * math.radians(32.0)
        add_box(bm_iron, (sx, sy, 0.172), (0.009, 0.009, 0.036), rot_euler=(tilt_x, tilt_y, 0.0))
    create_part_mesh("Beacon_CageAndBase", bm_iron, mat_iron, smooth=False, bevel_width=0.0015)

    # 2. Inner Glowing Glass/Polycarbonate Beacon Lens (Mat_StatusLed - runtime dynamic)
    bm_led = bmesh.new()
    add_cyl(bm_led, (0.0, 0.0, 0.105), 0.045, 0.041, 0.110, segs=20)
    add_cyl(bm_led, (0.0, 0.0, 0.168), 0.041, 0.028, 0.018, segs=20)
    create_part_mesh("Beacon_Lens", bm_led, mat_led, smooth=True)

    blend_path = os.path.join(SCRIPT_DIR, "beacon_warning_light.blend")
    obj_path = os.path.join(SCRIPT_DIR, "beacon_warning_light.obj")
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
    print(f"[CommonPart] Built beacon_warning_light.blend & .obj (tris={total_tris})")
    render_part_preview((0.26, -0.32, 0.24), (0.0, 0.0, 0.095), os.path.join(SCRIPT_DIR, "preview_beacon_warning_light.png"))


if __name__ == "__main__":
    build_beacon_warning_light()
