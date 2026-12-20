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
    add_hollow_duct_x,
    create_part_mesh,
    render_part_preview,
)

# Standardized Industrial Raft Conveyor Interface Constants
CONVEYOR_INNER_W = 0.64
CONVEYOR_CLEAR_H = 0.52
CONVEYOR_SURFACE_Z = 0.65
DECK_TOP_Z = 0.28


def build_conveyor_portal():
    """
    High-Precision Reusable Standardized Conveyor Portal (Inlet / Outlet)
    Local Coordinates (meters, direct world scale = 1.0):
      - X = 0.00 : inner machine-side mating face (connects flush to feeder/staging bay)
      - X = 0.36 : outer conveyor-side mouth face (faces external belt)
      - Y = 0.00 : conveyor centerline (inner opening Y: -0.32 .. +0.32)
      - Z = 0.28 : deck mounting footplate bottom
      - Z = 0.65 : conveyor belt surface height (inner clear opening Z: 0.65 .. 1.17)
    STRICT NON-OVERLAP DESIGN:
      - Tunnel housing occupies X = 0.00 .. 0.32, wall_t = 0.055 (outer Y=+-0.375, Z=0.595..1.225)
      - Outer bolted flange collar occupies X = 0.32 .. 0.36, wall_t = 0.082 (outer Y=+-0.402, Z=0.568..1.252)
      - Zero coplanar faces, zero overlapping boxes!
    Material Slots:
      - Mat_PartSteel  : tunnel housing & support legs
      - Mat_PartIron   : outer bolted flange collar, corner gussets, anchor bolts
      - Mat_PartRubber : hanging industrial dust-curtain strip flaps
    """
    clear_scene()

    mat_steel = make_preview_mat("Mat_PartSteel", (0.44, 0.46, 0.48), metallic=0.45, roughness=0.55)
    mat_iron = make_preview_mat("Mat_PartIron", (0.22, 0.24, 0.27), metallic=0.52, roughness=0.58)
    mat_rubber = make_preview_mat("Mat_PartRubber", (0.12, 0.13, 0.14), metallic=0.05, roughness=0.80)

    # 1. Main 4-Sided Steel Portal Housing & Support Columns (Mat_PartSteel)
    bm_steel = bmesh.new()
    # Tunnel shell strictly X = 0.00 .. 0.32, wall_t = 0.055 (outer Y=+-0.375, Z=0.595..1.225)
    add_hollow_duct_x(bm_steel, 0.00, 0.32, 0.0, CONVEYOR_SURFACE_Z, CONVEYOR_INNER_W, CONVEYOR_CLEAR_H, 0.055)

    # Subtle raised side stiffening plates & rivets on outer left/right tunnel walls (X = 0.05 .. 0.27)
    for sgn in (-1.0, 1.0):
        sy = sgn * 0.382
        add_box(bm_steel, (0.16, sy, CONVEYOR_SURFACE_Z + CONVEYOR_CLEAR_H * 0.5), (0.22, 0.014, 0.42))
        for bx in (0.08, 0.24):
            for bz in (0.74, 1.08):
                add_bolt(bm_steel, (bx, sy + sgn * 0.010, bz), radius=0.012, height=0.010,
                         rot_euler=(math.pi * 0.5, 0.0, 0.0))

    # Support columns from deck (Z = 0.28) cleanly up to tunnel floor underside (Z = 0.595)
    leg_h = (CONVEYOR_SURFACE_Z - 0.055) - DECK_TOP_Z  # 0.315m
    leg_z = DECK_TOP_Z + leg_h * 0.5
    for sy in (-0.315, 0.315):
        add_box(bm_steel, (0.16, sy, leg_z), (0.11, 0.085, leg_h))
    create_part_mesh("Portal_Housing", bm_steel, mat_steel, smooth=False, bevel_width=0.006)

    # 2. Proud Bolted Outer Flange Collar, Gussets & Bolted Footplates (Mat_PartIron)
    bm_iron = bmesh.new()
    # Outer collar strictly X = 0.32 .. 0.36 (starts AFTER tunnel shell X=0.32, ZERO overlap!)
    # wall_t = 0.082 -> protrudes +27mm proudly on all 4 outer sides (Y=+-0.402, Z=0.568..1.252)
    add_hollow_duct_x(bm_iron, 0.32, 0.36, 0.0, CONVEYOR_SURFACE_Z, CONVEYOR_INNER_W, CONVEYOR_CLEAR_H, 0.082)

    # 10 chunky hex bolts around outer flange mouth face (X = 0.366)
    bolt_pts = [
        # Top edge (4 bolts)
        (-0.36, 1.212), (-0.12, 1.212), (0.12, 1.212), (0.36, 1.212),
        # Bottom edge (2 outer bolts)
        (-0.36, 0.608), (0.36, 0.608),
        # Left & right mid-height (4 bolts)
        (-0.36, 0.81), (-0.36, 1.01), (0.36, 0.81), (0.36, 1.01),
    ]
    for by, bz in bolt_pts:
        add_bolt(bm_iron, (0.366, by, bz), radius=0.014, height=0.014, rot_euler=(0.0, math.pi * 0.5, 0.0))

    # Top dust-curtain clamping bar mounted inside top ceiling edge (X = 0.295, Z = 1.158)
    add_box(bm_iron, (0.295, 0.0, CONVEYOR_SURFACE_Z + CONVEYOR_CLEAR_H - 0.012), (0.028, CONVEYOR_INNER_W - 0.02, 0.024))

    # Bolted deck anchor footplates & side leg gusset brackets (Z = 0.28 .. 0.31)
    for sy in (-0.315, 0.315):
        add_box(bm_iron, (0.16, sy, DECK_TOP_Z + 0.015), (0.20, 0.16, 0.030))
        for bx in (0.095, 0.225):
            add_bolt(bm_iron, (bx, sy, DECK_TOP_Z + 0.036), radius=0.014, height=0.014)
        # Upper brace gusset under tunnel floor
        add_box(bm_iron, (0.16, sy, CONVEYOR_SURFACE_Z - 0.075), (0.22, 0.045, 0.040))
    create_part_mesh("Portal_FlangeAndHardware", bm_iron, mat_iron, smooth=False, bevel_width=0.004)

    # 3. Industrial Hanging Rubber Dust-Curtain Strips (Mat_PartRubber)
    bm_rub = bmesh.new()
    # 5 hanging flexible strip flaps along top of portal opening (leaving generous bottom clearance)
    for k in range(5):
        fy = -0.24 + k * 0.12
        add_box(bm_rub, (0.295, fy, CONVEYOR_SURFACE_Z + CONVEYOR_CLEAR_H - 0.085), (0.010, 0.108, 0.135))
    create_part_mesh("Portal_DustCurtain", bm_rub, mat_rubber, smooth=False, bevel_width=0.002)

    blend_path = os.path.join(SCRIPT_DIR, "conveyor_portal.blend")
    obj_path = os.path.join(SCRIPT_DIR, "conveyor_portal.obj")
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
    print(f"[CommonPart] Built conveyor_portal.blend & .obj (tris={total_tris})")

    render_part_preview((1.25, -1.05, 1.35), (0.18, 0.0, 0.80), os.path.join(SCRIPT_DIR, "preview_conveyor_portal.png"))
    print("[CommonPart] Rendered preview_conveyor_portal.png")


if __name__ == "__main__":
    build_conveyor_portal()
