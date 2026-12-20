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


def build_switch_knife_breaker():
    """
    Reusable Heavy-Duty Industrial Breaker Throw Lever (Scrap-Tech Knife Switch)
    Local Coordinates (meters, direct world scale = 1.0):
      - Origin (0, 0, 0): Back-center flush against host machine/cabinet wall (Y = 0.00)
      - Protrudes toward -Y (handle grip at Y = -0.105, Z = +0.088)
      - Footprint: 0.11m (W) x 0.22m (H) x 0.12m (D)
    Material Slots:
      - Mat_PartIron  : slotted cast-iron switch housing, pivot axle, mounting bolts
      - Mat_PartSteel : twin forged throw arms & linkage collar
      - Mat_PartRed   : ribbed insulated red pull grip handle
    """
    clear_scene()

    mat_iron = make_preview_mat("Mat_PartIron", (0.20, 0.22, 0.25), metallic=0.58, roughness=0.56)
    mat_steel = make_preview_mat("Mat_PartSteel", (0.56, 0.60, 0.64), metallic=0.78, roughness=0.40)
    mat_red = make_preview_mat("Mat_PartRed", (0.76, 0.16, 0.12), metallic=0.14, roughness=0.46)

    # 1. Slotted Cast-Iron Switch Baseplate & Side Cheek Guards (Mat_PartIron)
    bm_iron = bmesh.new()
    # Heavy mounting backplate (Y: -0.016 .. 0.000)
    add_box(bm_iron, (0.0, -0.008, 0.0), (0.110, 0.016, 0.220))
    # Left & right raised pivot cheek brackets forming vertical lever slot
    for sx in (-0.036, 0.036):
        add_box(bm_iron, (sx, -0.032, 0.0), (0.018, 0.040, 0.155))
    # Transverse heavy pivot pin axle through both cheeks
    add_cyl(bm_iron, (0.0, -0.036, -0.010), 0.014, 0.014, 0.106, segs=16, rot_euler=(0.0, math.pi * 0.5, 0.0))
    # 4 corner hex anchor bolts
    for bx in (-0.042, 0.042):
        for bz in (-0.094, 0.094):
            add_bolt(bm_iron, (bx, -0.020, bz), radius=0.007, height=0.008, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    create_part_mesh("Breaker_BaseHousing", bm_iron, mat_iron, smooth=False, bevel_width=0.0025)

    # 2. Twin Steel Throw Lever Arms (angled upward at 38 deg "ENGAGED") (Mat_PartSteel)
    bm_steel = bmesh.new()
    pitch = math.radians(38.0)
    arm_len = 0.128
    # Pivot center at (0, -0.036, -0.010); direction (-Y, +Z) = (0, -cos(pitch), +sin(pitch))
    # In right-handed coords, rot_x = -pitch maps (0, -1, 0) -> (0, -cos(pitch), +sin(pitch))
    piv_y, piv_z = -0.036, -0.010
    cy = piv_y - math.cos(pitch) * (arm_len * 0.5)
    cz = piv_z + math.sin(pitch) * (arm_len * 0.5)
    for sx in (-0.022, 0.022):
        # Circular pivot collar wrapping the transverse axle
        add_cyl(bm_steel, (sx, piv_y, piv_z), 0.020, 0.020, 0.012, segs=16, rot_euler=(0.0, math.pi * 0.5, 0.0))
        # Lever arm connecting pivot collar straight into the red grip
        add_box(bm_steel, (sx, cy, cz), (0.010, arm_len, 0.018), rot_euler=(-pitch, 0.0, 0.0))
    create_part_mesh("Breaker_ThrowArms", bm_steel, mat_steel, smooth=False, bevel_width=0.0018)

    # 3. Insulated Red T-Bar Pull Grip with Anti-Slip Ribs (Mat_PartRed)
    bm_red = bmesh.new()
    gy = piv_y - math.cos(pitch) * arm_len
    gz = piv_z + math.sin(pitch) * arm_len
    # Main cylindrical insulated handle bar along X
    add_cyl(bm_red, (0.0, gy, gz), 0.016, 0.016, 0.116, segs=20, rot_euler=(0.0, math.pi * 0.5, 0.0))
    # End caps + 3 raised grip rings
    for rx in (-0.048, -0.022, 0.0, 0.022, 0.048):
        add_cyl(bm_red, (rx, gy, gz), 0.019, 0.019, 0.008, segs=20, rot_euler=(0.0, math.pi * 0.5, 0.0))
    create_part_mesh("Breaker_RedGrip", bm_red, mat_red, smooth=False, bevel_width=0.002)

    blend_path = os.path.join(SCRIPT_DIR, "switch_knife_breaker.blend")
    obj_path = os.path.join(SCRIPT_DIR, "switch_knife_breaker.obj")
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
    print(f"[CommonPart] Built switch_knife_breaker.blend & .obj (tris={total_tris})")
    render_part_preview((0.28, -0.34, 0.16), (0.0, -0.05, 0.02), os.path.join(SCRIPT_DIR, "preview_switch_knife_breaker.png"))


if __name__ == "__main__":
    build_switch_knife_breaker()
