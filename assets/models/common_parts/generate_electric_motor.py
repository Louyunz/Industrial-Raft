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


def build_electric_motor():
    """
    High-Precision Reusable Industrial TEFC Electric Drive Motor
    Local Coordinates (meters, direct world scale = 1.0):
      - Shaft centerline: along Y axis at (X=0, Z=0), drive shaft extends toward +Y (Y = +0.18 .. +0.34)
      - Mounting feet bottom: Z = -0.26m (rests cleanly on pedestal top)
      - Overall footprint: ~0.50m (X) x 0.68m (Y) x 0.58m (Z)
    Material Slots (auto-remapped when appended into host machines):
      - Mat_PartHull  : main ribbed stator housing & terminal box
      - Mat_PartIron  : cast-iron end-bells, fan cowl, mounting feet, bolts
      - Mat_PartSteel : precision stepped drive shaft, keyway, lifting eyebolt
      - Mat_PartBrass : armored cable glands, spec nameplate, oilers
    """
    clear_scene()

    mat_hull = make_preview_mat("Mat_PartHull", (0.24, 0.36, 0.40), metallic=0.35, roughness=0.55)
    mat_iron = make_preview_mat("Mat_PartIron", (0.20, 0.22, 0.25), metallic=0.55, roughness=0.58)
    mat_steel = make_preview_mat("Mat_PartSteel", (0.58, 0.62, 0.66), metallic=0.82, roughness=0.35)
    mat_brass = make_preview_mat("Mat_PartBrass", (0.76, 0.58, 0.22), metallic=0.84, roughness=0.38)

    # 1. Main Ribbed Stator Barrel + Top Terminal Junction Box (Mat_PartHull)
    bm_hull = bmesh.new()
    # Core stator barrel (Y: -0.18 .. +0.18, radius 0.195)
    add_cyl(bm_hull, (0.0, 0.0, 0.0), 0.195, 0.195, 0.36, segs=28, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    # 24 dense longitudinal cooling fins around stator (skipping top junction box & bottom feet)
    fin_count = 24
    for i in range(fin_count):
        ang = 2.0 * math.pi * i / fin_count
        # Skip top ~50 deg (around +Z, ang=90deg) and bottom ~70 deg (around -Z, ang=270deg)
        deg = math.degrees(ang) % 360.0
        if 68.0 <= deg <= 112.0 or 235.0 <= deg <= 305.0:
            continue
        r_mid = 0.214
        fx = math.cos(ang) * r_mid
        fz = math.sin(ang) * r_mid
        add_box(bm_hull, (fx, 0.0, fz), (0.042, 0.32, 0.011), rot_euler=(0.0, -ang, 0.0))

    # Top terminal box neck & main housing
    add_box(bm_hull, (0.0, -0.02, 0.215), (0.14, 0.15, 0.06))
    add_box(bm_hull, (0.0, -0.02, 0.278), (0.19, 0.19, 0.095))
    # Chamfered top lid (slightly overhanging)
    add_box(bm_hull, (0.0, -0.02, 0.332), (0.205, 0.205, 0.024))
    create_part_mesh("Motor_StatorHousing", bm_hull, mat_hull, smooth=False, bevel_width=0.004)

    # 2. Cast-Iron Bearing End-Bells, Rear TEFC Fan Cowl, Mounting Feet & Hardware (Mat_PartIron)
    bm_iron = bmesh.new()
    # Front drive-end bearing shield (+Y side: Y = +0.18 .. +0.235)
    add_cyl(bm_iron, (0.0, 0.195, 0.0), 0.212, 0.205, 0.036, segs=28, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    add_cyl(bm_iron, (0.0, 0.222, 0.0), 0.165, 0.135, 0.028, segs=24, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    add_cyl(bm_iron, (0.0, 0.242, 0.0), 0.088, 0.078, 0.022, segs=20, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    # 6 perimeter tie-bolts on front end-bell
    for k in range(6):
        ang = math.radians(k * 60.0 + 30.0)
        add_bolt(bm_iron, (math.cos(ang) * 0.184, 0.218, math.sin(ang) * 0.184),
                 radius=0.011, height=0.014, rot_euler=(math.pi * 0.5, 0.0, 0.0))

    # Rear non-drive-end bearing flange (-Y side: Y = -0.18 .. -0.21)
    add_cyl(bm_iron, (0.0, -0.192, 0.0), 0.210, 0.210, 0.028, segs=28, rot_euler=(math.pi * 0.5, 0.0, 0.0))

    # Rear TEFC Fan Cowl (tapered cylindrical shroud Y: -0.20 .. -0.33)
    add_cyl(bm_iron, (0.0, -0.258, 0.0), 0.216, 0.204, 0.115, segs=28, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    # Rounded rear grille bezel ring + concentric intake rings + crossbars
    add_hollow_ring_y(bm_iron, (0.0, -0.320, 0.0), 0.204, 0.162, 0.022, segs=28)
    add_hollow_ring_y(bm_iron, (0.0, -0.322, 0.0), 0.130, 0.114, 0.016, segs=24)
    add_hollow_ring_y(bm_iron, (0.0, -0.322, 0.0), 0.082, 0.068, 0.016, segs=20)
    add_cyl(bm_iron, (0.0, -0.322, 0.0), 0.042, 0.036, 0.020, segs=16, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    for k in range(4):
        ang = math.radians(k * 45.0)
        add_box(bm_iron, (0.0, -0.318, 0.0), (0.33, 0.014, 0.014), rot_euler=(0.0, ang, 0.0))
    # 4 Fan cowl mounting bolts around seam
    for k in range(4):
        ang = math.radians(k * 90.0 + 45.0)
        add_bolt(bm_iron, (math.cos(ang) * 0.222, -0.205, math.sin(ang) * 0.222),
                 radius=0.010, height=0.014, rot_euler=(0.0, -ang + math.pi * 0.5, 0.0))

    # Heavy Cast Mounting Feet (reaching down to Z = -0.26) + stiffening gussets + 4 anchor bolts
    for sx in (-1.0, 1.0):
        # Horizontal foot pad (Z: -0.26 .. -0.228)
        add_box(bm_iron, (sx * 0.185, 0.0, -0.244), (0.125, 0.34, 0.032))
        # Vertical leg web connecting foot pad to stator barrel
        add_box(bm_iron, (sx * 0.145, 0.0, -0.190), (0.045, 0.29, 0.095))
        # Front & rear triangular-style stepped gusset ribs on each foot
        for gy in (-0.125, 0.125):
            add_box(bm_iron, (sx * 0.175, gy, -0.205), (0.085, 0.026, 0.055))
        # 2 heavy hex anchor bolts per foot
        for by in (-0.115, 0.115):
            add_cyl(bm_iron, (sx * 0.210, by, -0.225), 0.022, 0.022, 0.008, segs=12)
            add_bolt(bm_iron, (sx * 0.210, by, -0.214), radius=0.015, height=0.016)

    # 4 corner lid bolts on top terminal junction box
    for bx in (-0.082, 0.082):
        for by in (-0.102, 0.062):
            add_bolt(bm_iron, (bx, by, 0.348), radius=0.009, height=0.010)
    create_part_mesh("Motor_CastIronHardware", bm_iron, mat_iron, smooth=False, bevel_width=0.004)

    # 3. Precision Stepped Steel Drive Shaft, Keyway & Forged Lifting Eyebolt (Mat_PartSteel)
    bm_steel = bmesh.new()
    # Main stepped drive shaft extending toward +Y (Y: +0.23 .. +0.36)
    add_cyl(bm_steel, (0.0, 0.295, 0.0), 0.044, 0.044, 0.14, segs=20, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    # Machined keyway bar on top of shaft
    add_box(bm_steel, (0.0, 0.305, 0.045), (0.014, 0.095, 0.012))
    # Front forged lifting eyebolt (boss + ring at Y=+0.12, Z=+0.22)
    add_cyl(bm_steel, (0.0, 0.12, 0.205), 0.026, 0.022, 0.030, segs=12)
    add_hollow_ring_y(bm_steel, (0.0, 0.12, 0.262), 0.046, 0.026, 0.018, segs=20)
    create_part_mesh("Motor_SteelShaftAndEye", bm_steel, mat_steel, smooth=True)

    # 4. Brass Cable Glands, Conduit Fittings & Riveted Spec Nameplate (Mat_PartBrass)
    bm_brass = bmesh.new()
    # Dual brass armored cable glands exiting -X side of terminal box (facing crusher frame)
    for gy in (-0.055, 0.020):
        add_cyl(bm_brass, (-0.108, gy, 0.275), 0.019, 0.019, 0.028, segs=6, rot_euler=(0.0, math.pi * 0.5, 0.0))
        add_cyl(bm_brass, (-0.132, gy, 0.275), 0.015, 0.013, 0.024, segs=12, rot_euler=(0.0, math.pi * 0.5, 0.0))
    # Riveted brass spec nameplate on +X side of stator
    add_box(bm_brass, (0.238, 0.0, 0.02), (0.008, 0.14, 0.075))
    # Brass grease zerk nipple on front bearing housing
    add_cyl(bm_brass, (0.0, 0.222, 0.145), 0.009, 0.007, 0.024, segs=8)
    create_part_mesh("Motor_BrassFittings", bm_brass, mat_brass, smooth=False, bevel_width=0.002)

    blend_path = os.path.join(SCRIPT_DIR, "electric_motor.blend")
    obj_path = os.path.join(SCRIPT_DIR, "electric_motor.obj")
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
    print(f"[CommonPart] Built electric_motor.blend & .obj (tris={total_tris})")

    render_part_preview((0.92, -0.82, 0.58), (0.0, -0.02, 0.04), os.path.join(SCRIPT_DIR, "preview_electric_motor.png"))
    print("[CommonPart] Rendered preview_electric_motor.png")


if __name__ == "__main__":
    build_electric_motor()
