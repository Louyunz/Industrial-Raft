import bpy
import bmesh
import math
import os
import sys
from mathutils import Vector, Matrix, Euler

SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
COMMON_PARTS_DIR = os.path.abspath(os.path.join(SCRIPT_DIR, "..", "..", "common_parts"))
if COMMON_PARTS_DIR not in sys.path:
    sys.path.insert(0, COMMON_PARTS_DIR)

from parts_lib import (
    clear_scene,
    make_preview_mat,
    add_box,
    add_cyl,
    add_bolt,
    create_part_mesh,
    render_part_preview,
)


def add_uv_sphere(bm, center, radius, u_segs=28, v_segs=14, scale=(1.0, 1.0, 1.0)):
    mat = (
        Matrix.Translation(Vector(center))
        @ Matrix.Diagonal((scale[0], scale[1], scale[2], 1.0))
    )
    bmesh.ops.create_uvsphere(bm, u_segments=u_segs, v_segments=v_segs, radius=radius, matrix=mat)


def add_mini_handwheel(bm_wheel, bm_stem, center, radius=0.034, rot_euler=(0.0, 0.0, 0.0)):
    rot_m = Euler(rot_euler, 'XYZ').to_matrix()
    c_vec = Vector(center)
    segs = 14
    for i in range(segs):
        a0 = 2.0 * math.pi * i / segs
        a1 = 2.0 * math.pi * (i + 1) / segs
        p0 = c_vec + rot_m @ Vector((radius * math.cos(a0), radius * math.sin(a0), 0.0))
        p1 = c_vec + rot_m @ Vector((radius * math.cos(a1), radius * math.sin(a1), 0.0))
        dv = p1 - p0
        mid = (p0 + p1) * 0.5
        quat = Vector((0.0, 0.0, 1.0)).rotation_difference(dv.normalized())
        mat = Matrix.Translation(mid) @ quat.to_matrix().to_4x4()
        bmesh.ops.create_cone(bm_wheel, cap_ends=True, cap_tris=False, segments=8,
                              radius1=0.0055, radius2=0.0055, depth=dv.length * 1.12, matrix=mat)
    for k in range(4):
        a = k * math.pi * 0.5
        p_mid = c_vec + rot_m @ Vector((radius * 0.5 * math.cos(a), radius * 0.5 * math.sin(a), 0.0))
        p_dir = rot_m @ Vector((math.cos(a), math.sin(a), 0.0))
        quat = Vector((0.0, 0.0, 1.0)).rotation_difference(p_dir.normalized())
        mat = Matrix.Translation(p_mid) @ quat.to_matrix().to_4x4()
        bmesh.ops.create_cone(bm_wheel, cap_ends=True, cap_tris=False, segments=8,
                              radius1=0.0045, radius2=0.0045, depth=radius, matrix=mat)
    add_cyl(bm_stem, center, 0.011, 0.011, 0.018, segs=10, rot_euler=rot_euler)


def build_armored_sight_glass():
    """
    High-Detail Industrial Permeate Surge Tank + Armored Tubular Level Gauge Assembly
    Local Coordinates (meters, direct world scale = 1.0):
      - Base anchor feet bottom at Z = 0.00m (seats on skid deck Z = 0.17m)
      - Surge drum centered at (0, 0), R = 0.26m, Z in [0.14, 1.06]
      - Armored sight-glass centerline at local (+0.32, -0.20), Z in [0.07, 1.05]
        -> When placed at (-0.92, -0.06, 0.17), sight glass sits at exact world (-0.60, -0.26, Z in [0.24, 1.22])!
        -> Leaves clean open center bore (R = 0.072m) for dynamic Desal_WaterColumn & Desal_SightGlassCover!
    Material Slots:
      - Mat_PartSteel : brushed stainless surge drum, welded seams, slotted gauge protective shroud
      - Mat_PartBlue  : freshwater identification bands around surge drum
      - Mat_PartIron  : 3 gusseted tripod legs, flanged mounting bosses, anchor pads
      - Mat_PartBrass : cast-bronze top/bottom offset shutoff cock valves, hex packing glands, relief valve, drain petcock
      - Mat_PartDark  : precision graduated scale plate & bezel trim strips
      - Mat_PartRed   : miniature cast shutoff valve handwheels
    """
    clear_scene()

    mat_steel = make_preview_mat("Mat_PartSteel", (0.64, 0.68, 0.72), metallic=0.84, roughness=0.32)
    mat_blue = make_preview_mat("Mat_PartBlue", (0.18, 0.48, 0.68), metallic=0.26, roughness=0.50)
    mat_iron = make_preview_mat("Mat_PartIron", (0.20, 0.22, 0.25), metallic=0.70, roughness=0.52)
    mat_brass = make_preview_mat("Mat_PartBrass", (0.80, 0.62, 0.24), metallic=0.86, roughness=0.36)
    mat_dark = make_preview_mat("Mat_PartDark", (0.12, 0.14, 0.16), metallic=0.45, roughness=0.58)
    mat_red = make_preview_mat("Mat_PartRed", (0.78, 0.16, 0.14), metallic=0.18, roughness=0.48)

    r_drum = 0.26
    sg_x, sg_y = 0.32, -0.20

    # 1. Brushed Stainless Surge Drum + Armored 3-Sided Slotted Gauge Shroud (Mat_PartSteel)
    bm_s = bmesh.new()
    add_cyl(bm_s, (0.0, 0.0, 0.59), r_drum, r_drum, 0.90, segs=36)
    add_uv_sphere(bm_s, (0.0, 0.0, 1.04), r_drum, u_segs=32, v_segs=14, scale=(1.0, 1.0, 0.42))
    add_uv_sphere(bm_s, (0.0, 0.0, 0.14), r_drum, u_segs=32, v_segs=14, scale=(1.0, 1.0, 0.36))
    # Machined weld seam collars
    add_cyl(bm_s, (0.0, 0.0, 1.035), r_drum + 0.008, r_drum + 0.008, 0.020, segs=36)
    add_cyl(bm_s, (0.0, 0.0, 0.145), r_drum + 0.008, r_drum + 0.008, 0.020, segs=36)
    # Top pressure relief valve boss collar
    add_cyl(bm_s, (0.0, 0.0, 1.155), 0.048, 0.044, 0.032, segs=18)

    # Armored Gauge Protective C-Channel Back & Side Shroud (open toward -Y front for crystal-clear water column!)
    # Back reflector plate (+Y side of glass tube at sg_y + 0.076)
    add_box(bm_s, (sg_x, sg_y + 0.078, 0.56), (0.156, 0.014, 0.94))
    # Left & Right chamfered armor side wings framing the glass tube
    for sx in (-1.0, 1.0):
        add_box(bm_s, (sg_x + sx * 0.078, sg_y + 0.015, 0.56), (0.016, 0.135, 0.94))
        # Narrow front retaining lip on outer edges (leaves wide 11.6cm unobstructed viewing window!)
        add_box(bm_s, (sg_x + sx * 0.068, sg_y - 0.055, 0.56), (0.022, 0.016, 0.94))
    # 3 slim stainless cross-brace clamps at 25%, 50%, 75% height (recessed flush with front lip, not floating bricks!)
    for cz in (0.31, 0.56, 0.81):
        add_box(bm_s, (sg_x, sg_y - 0.074, cz), (0.158, 0.010, 0.014))
        for sx in (-1.0, 1.0):
            add_bolt(bm_s, (sg_x + sx * 0.068, sg_y - 0.082, cz), radius=0.006, height=0.008,
                     rot_euler=(math.pi * 0.5, 0.0, 0.0))
    create_part_mesh("SurgeGlass_StainlessBody", bm_s, mat_steel, smooth=True, bevel_width=0.002)

    # 2. Blue Freshwater Identification Bands (Mat_PartBlue)
    bm_bl = bmesh.new()
    add_cyl(bm_bl, (0.0, 0.0, 0.88), r_drum + 0.006, r_drum + 0.006, 0.082, segs=36)
    add_cyl(bm_bl, (0.0, 0.0, 0.28), r_drum + 0.006, r_drum + 0.006, 0.082, segs=36)
    create_part_mesh("SurgeGlass_BlueBands", bm_bl, mat_blue, smooth=True, bevel_width=0.0015)

    # 3. Cast-Iron 3-Leg Gusseted Tripod Base & Gauge Mounting Flanges (Mat_PartIron)
    bm_i = bmesh.new()
    for k in range(3):
        a = math.radians(30.0 + k * 120.0)
        ca, sa = math.cos(a), math.sin(a)
        add_box(bm_i, (0.215 * ca, 0.215 * sa, 0.11), (0.056, 0.056, 0.20), rot_euler=(0.0, 0.0, a))
        add_box(bm_i, (0.185 * ca, 0.185 * sa, 0.15), (0.095, 0.022, 0.12), rot_euler=(0.0, 0.0, a))
        add_box(bm_i, (0.232 * ca, 0.232 * sa, 0.010), (0.105, 0.105, 0.020), rot_euler=(0.0, 0.0, a))
        add_bolt(bm_i, (0.255 * ca, 0.255 * sa, 0.025), radius=0.009, height=0.011)
    # Bolted tank-wall isolation flange bosses for upper & lower gauge lines
    for gz in (0.07, 1.05):
        # Direction from drum center to sight glass
        ang = math.atan2(sg_y, sg_x)
        fx, fy = (r_drum - 0.01) * math.cos(ang), (r_drum - 0.01) * math.sin(ang)
        add_cyl(bm_i, (fx, fy, gz), 0.048, 0.048, 0.036, segs=18,
                rot_euler=(0.0, math.pi * 0.5, ang))
    create_part_mesh("SurgeGlass_IronBase", bm_i, mat_iron, smooth=False, bevel_width=0.0025)

    # 4. Cast-Bronze Offset Shutoff Cock Valves, Hex Packing Glands, Relief Valve & Drain Petcock (Mat_PartBrass)
    bm_b = bmesh.new()
    ang = math.atan2(sg_y, sg_x)
    for gz in (0.07, 1.05):
        # Heavy machined bronze valve block at top & bottom of sight glass
        add_box(bm_b, (sg_x, sg_y, gz), (0.112, 0.112, 0.068))
        # Large hex packing gland nut clamping glass tube
        gland_z = gz + (0.046 if gz < 0.5 else -0.046)
        add_cyl(bm_b, (sg_x, sg_y, gland_z), 0.084, 0.084, 0.032, segs=6)
        # Union pipe + hex union nut linking drum boss to gauge shutoff valve
        p0 = Vector((r_drum * math.cos(ang), r_drum * math.sin(ang), gz))
        p1 = Vector((sg_x, sg_y, gz))
        dv = p1 - p0
        mid = (p0 + p1) * 0.5
        quat = Vector((0.0, 0.0, 1.0)).rotation_difference(dv.normalized())
        bmesh.ops.create_cone(bm_b, cap_ends=True, cap_tris=False, segments=16,
                              radius1=0.024, radius2=0.024, depth=dv.length,
                              matrix=Matrix.Translation(mid) @ quat.to_matrix().to_4x4())
        bmesh.ops.create_cone(bm_b, cap_ends=True, cap_tris=False, segments=6,
                              radius1=0.036, radius2=0.036, depth=0.026,
                              matrix=Matrix.Translation(mid) @ quat.to_matrix().to_4x4())
        # Horizontal shutoff valve bonnet + stem pointing +X (outboard side of gauge)
        add_cyl(bm_b, (sg_x + 0.072, sg_y, gz), 0.022, 0.018, 0.042, segs=6, rot_euler=(0.0, math.pi * 0.5, 0.0))
        add_cyl(bm_b, (sg_x + 0.105, sg_y, gz), 0.009, 0.009, 0.042, segs=10, rot_euler=(0.0, math.pi * 0.5, 0.0))

    # Bottom brass drain petcock under lower shutoff block + top vent cap
    add_cyl(bm_b, (sg_x, sg_y, 0.018), 0.018, 0.014, 0.040, segs=6)
    add_cyl(bm_b, (sg_x, sg_y, 1.102), 0.024, 0.024, 0.028, segs=6)

    # 2 Brass vertical guard tie-rods outside the shroud edges
    for sx in (-0.095, 0.095):
        add_cyl(bm_b, (sg_x + sx, sg_y - 0.025, 0.56), 0.008, 0.008, 0.98, segs=10)

    # Top Spring-Loaded Brass Pressure Relief Valve on Surge Drum (Z: 1.17 .. 1.32)
    add_cyl(bm_b, (0.0, 0.0, 1.21), 0.028, 0.028, 0.068, segs=6)
    add_cyl(bm_b, (0.0, 0.0, 1.27), 0.022, 0.018, 0.058, segs=14)
    add_cyl(bm_b, (0.032, 0.0, 1.21), 0.018, 0.018, 0.044, segs=12, rot_euler=(0.0, math.pi * 0.5, 0.0))
    add_box(bm_b, (-0.022, 0.0, 1.305), (0.046, 0.010, 0.010))
    create_part_mesh("SurgeGlass_BrassValves", bm_b, mat_brass, smooth=False, bevel_width=0.0018)

    # 5. Precision Graduated Level Scale Plate (recessed along +X front lip of shroud, Mat_PartDark)
    bm_d = bmesh.new()
    # Clean vertical scale strip on right bezel with 9 fine graduation ticks (0%..100%)
    add_box(bm_d, (sg_x + 0.068, sg_y - 0.064, 0.56), (0.018, 0.006, 0.88))
    for i in range(9):
        tz = 0.16 + i * 0.10
        tw = 0.016 if (i % 2 == 0) else 0.010
        add_box(bm_d, (sg_x + 0.066, sg_y - 0.069, tz), (tw, 0.005, 0.006))
    create_part_mesh("SurgeGlass_ScalePlate", bm_d, mat_dark, smooth=False, bevel_width=0.001)

    # 6. Miniature Red Shutoff Valve Handwheels (top & bottom cocks, Mat_PartRed)
    bm_r = bmesh.new()
    for gz in (0.07, 1.05):
        add_mini_handwheel(bm_r, bm_r, (sg_x + 0.125, sg_y, gz), radius=0.034, rot_euler=(0.0, math.pi * 0.5, 0.0))
    create_part_mesh("SurgeGlass_RedHandwheels", bm_r, mat_red, smooth=False, bevel_width=0.0015)

    blend_path = os.path.join(SCRIPT_DIR, "armored_sight_glass.blend")
    bpy.ops.wm.save_as_mainfile(filepath=blend_path)
    render_part_preview((1.05, -1.55, 0.92), (0.12, -0.08, 0.58), os.path.join(SCRIPT_DIR, "preview_armored_sight_glass.png"))
    print(f"[Part] Saved {blend_path}")


if __name__ == "__main__":
    build_armored_sight_glass()
