import bpy
import bmesh
import math
import os
import sys
from mathutils import Vector, Matrix, Euler

PARTS_DIR = os.path.dirname(os.path.abspath(__file__))
COMMON_PARTS_DIR = os.path.abspath(os.path.join(PARTS_DIR, "..", "..", "common_parts"))
if COMMON_PARTS_DIR not in sys.path:
    sys.path.insert(0, COMMON_PARTS_DIR)

from parts_lib import (
    clear_scene,
    make_preview_mat,
    add_box,
    add_cyl,
    add_bolt,
    add_hollow_ring_y,
    add_hollow_ring_z,
    create_part_mesh,
)


def add_pipe_segment(bm, p0, p1, radius, segs=12):
    """Add a smooth cylindrical pipe segment connecting 3D points p0 and p1."""
    v0 = Vector(p0)
    v1 = Vector(p1)
    diff = v1 - v0
    length = diff.length
    if length < 1e-5:
        return
    mid = (v0 + v1) * 0.5
    quat = Vector((0.0, 0.0, 1.0)).rotation_difference(diff.normalized())
    rot_eul = quat.to_euler('XYZ')
    add_cyl(bm, mid, radius, radius, length, segs=segs, rot_euler=rot_eul)


def add_uv_tube_segment(bm, uv_layer, p0, p1, radius, segs=16, caps=False):
    """
    Add a tube segment connecting p0 -> p1 with clean cylindrical UVs:
      u = 0..1 around circumference
      v = 0.0 at p0 (empty/bottom/rear) -> 1.0 at p1 (full/top/front)
    Used for transparent outer glass tubes and inner dynamic-fill liquid columns.
    """
    v0 = Vector(p0)
    v1 = Vector(p1)
    diff = v1 - v0
    length = diff.length
    if length < 1e-5:
        return
    quat = Vector((0.0, 0.0, 1.0)).rotation_difference(diff.normalized())
    mat = quat.to_matrix()

    ring0 = []
    ring1 = []
    for k in range(segs):
        ang = 2.0 * math.pi * k / segs
        local_dir = Vector((math.cos(ang), math.sin(ang), 0.0))
        world_dir = mat @ local_dir
        ring0.append(bm.verts.new(v0 + world_dir * radius))
        ring1.append(bm.verts.new(v1 + world_dir * radius))

    for k in range(segs):
        kn = (k + 1) % segs
        u0 = k / segs
        u1 = (k + 1) / segs
        f = bm.faces.new((ring0[k], ring0[kn], ring1[kn], ring1[k]))
        f.smooth = True
        uvs = [(u0, 0.0), (u1, 0.0), (u1, 1.0), (u0, 1.0)]
        for loop, uv in zip(f.loops, uvs):
            loop[uv_layer].uv = uv

    if caps:
        c0 = bm.verts.new(v0)
        c1 = bm.verts.new(v1)
        for k in range(segs):
            kn = (k + 1) % segs
            f0 = bm.faces.new((c0, ring0[kn], ring0[k]))
            for loop in f0.loops:
                loop[uv_layer].uv = (0.5, 0.02)
            f1 = bm.faces.new((c1, ring1[k], ring1[kn]))
            for loop in f1.loops:
                loop[uv_layer].uv = (0.5, 0.98)


def add_glass_and_liquid_segment(bm_glass, uv_glass, bm_liq, uv_liq, p0, p1, r_liquid, segs=18):
    """Add an outer transparent glass sleeve and a nested UV-mapped liquid column (v=0 at p0, v=1 at p1)."""
    r_glass = r_liquid * 1.24
    add_uv_tube_segment(bm_glass, uv_glass, p0, p1, r_glass, segs=segs, caps=False)
    add_uv_tube_segment(bm_liq, uv_liq, p0, p1, r_liquid, segs=segs, caps=True)


def add_pipe_elbow(bm, p, radius, segs=12):
    """Add a rounded elbow joint sphere at point p."""
    bmesh.ops.create_uvsphere(
        bm,
        u_segments=segs,
        v_segments=max(8, segs // 2),
        radius=radius * 1.18,
        matrix=Matrix.Translation(Vector(p)),
    )


def add_flange_between(bm, p0, p1, frac, r_outer, thickness=0.045, segs=14):
    """Add a bolted pipe flange collar along segment p0->p1 at fraction frac."""
    v0 = Vector(p0)
    v1 = Vector(p1)
    diff = v1 - v0
    if diff.length < 1e-5:
        return
    pos = v0.lerp(v1, frac)
    quat = Vector((0.0, 0.0, 1.0)).rotation_difference(diff.normalized())
    add_cyl(bm, pos, r_outer, r_outer, thickness, segs=segs, rot_euler=quat.to_euler('XYZ'))


def _make_coolant_preview_mats():
    mat_steel = make_preview_mat("Mat_WeatheredSteel", (0.227, 0.251, 0.290), metallic=0.90, roughness=0.38)
    mat_iron = make_preview_mat("Mat_CastIron", (0.141, 0.157, 0.188), metallic=0.88, roughness=0.45)
    mat_brass = make_preview_mat("Mat_CopperCoil", (0.76, 0.40, 0.18), metallic=0.92, roughness=0.34)
    mat_water_blue = make_preview_mat("Mat_WaterPipeBlue", (0.10, 0.46, 0.72), metallic=0.18, roughness=0.44)
    mat_valve_red = make_preview_mat("Mat_ValveRed", (0.74, 0.16, 0.14), metallic=0.22, roughness=0.46)
    mat_glass = make_preview_mat("Mat_CoolantGlass", (0.80, 0.92, 0.96), metallic=0.05, roughness=0.08)
    mat_water_liquid = make_preview_mat("Mat_CoolantWater", (0.10, 0.62, 0.90), metallic=0.02, roughness=0.10)
    return mat_steel, mat_iron, mat_brass, mat_water_blue, mat_valve_red, mat_glass, mat_water_liquid


def _finalize_uv_mesh(name, bm, mat, smooth=True):
    mesh = bpy.data.meshes.new(name + "_Mesh")
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.data.materials.append(mat)
    if smooth:
        for p in mesh.polygons:
            p.use_smooth = True
    return obj


def build_base_coolant_intake():
    """
    Sub-part 1/3: Static 4x6 Base Deck Water Pipe Intake Manifold & Buffer Tank (coolant_base_intake.blend).
    """
    clear_scene()
    mat_steel, mat_iron, mat_brass, mat_water_blue, mat_valve_red, mat_glass, mat_water_liquid = _make_coolant_preview_mats()

    bm_pipe = bmesh.new()
    bm_iron = bmesh.new()
    bm_brass = bmesh.new()
    bm_blue = bmesh.new()
    bm_valve = bmesh.new()

    bm_glass = bmesh.new()
    uv_glass = bm_glass.loops.layers.uv.new("UVMap")
    bm_liq = bmesh.new()
    uv_liq = bm_liq.loops.layers.uv.new("UVMap")

    # 1. Rear Grid-Aligned Water Pipe Intake Flange Port
    # Blender (-0.75, +4.50, +0.14) -> Unity (+0.75, 0.14, -4.50):
    # exact vanilla Placeable_Pipe_Water horizontal centerline (Y = 0.14m),
    # flush on rear 4x6 boundary (Z = -4.50m) and coaxial with adjacent pipe at (+0.75, 0.14, -5.25).
    inlet_x = -0.75
    add_pipe_segment(bm_pipe, (inlet_x, 4.10, 0.14), (inlet_x, 4.50, 0.14), 0.086, segs=16)
    add_hollow_ring_y(bm_iron, (inlet_x, 4.50, 0.14), 0.135, 0.080, 0.048, segs=18)
    for k in range(8):
        ang = 2.0 * math.pi * k / 8.0
        add_bolt(
            bm_iron,
            (inlet_x + math.cos(ang) * 0.110, 4.528, 0.14 + math.sin(ang) * 0.110),
            radius=0.014, height=0.022,
            rot_euler=(math.pi * 0.5, 0.0, 0.0),
        )
    # Visible water-blue collar between rear flange (y=4.50) and lower plinth wall (y=4.38)
    add_cyl(bm_blue, (inlet_x, 4.44, 0.14), 0.104, 0.104, 0.072, segs=16, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    # Brass hex bulkhead union nut seated flush at rear lower plinth wall (y=4.38)
    add_cyl(bm_brass, (inlet_x, 4.39, 0.14), 0.112, 0.112, 0.050, segs=6, rot_euler=(math.pi * 0.5, 0.0, 0.0))

    # Internal lower elbow + vertical riser up through rear deck into upper valve & buffer tank
    add_pipe_elbow(bm_iron, (inlet_x, 4.10, 0.14), 0.092, segs=12)
    add_pipe_segment(bm_pipe, (inlet_x, 4.10, 0.14), (inlet_x, 4.10, 0.84), 0.080, segs=14)
    add_pipe_elbow(bm_iron, (inlet_x, 4.10, 0.84), 0.088, segs=12)
    add_pipe_segment(bm_pipe, (inlet_x, 4.10, 0.84), (inlet_x, 3.42, 0.84), 0.080, segs=14)
    add_pipe_elbow(bm_iron, (inlet_x, 3.42, 0.84), 0.088, segs=12)
    add_pipe_segment(bm_pipe, (inlet_x, 3.42, 0.84), (-0.56, 3.42, 0.84), 0.080, segs=14)

    # 2. Industrial Red Handwheel Shutoff Valve
    add_cyl(bm_brass, (inlet_x, 4.10, 0.96), 0.042, 0.042, 0.18, segs=12)
    add_hollow_ring_z(bm_valve, (inlet_x, 4.10, 1.08), 0.165, 0.128, 0.036, segs=18)
    add_cyl(bm_valve, (inlet_x, 4.10, 1.08), 0.046, 0.046, 0.044, segs=12)
    for k in range(4):
        ang = k * math.pi * 0.5
        add_box(bm_valve, (inlet_x, 4.10, 1.08), (0.28, 0.028, 0.026), rot_euler=(0.0, 0.0, ang))

    # 3. Rear Deck Pressurized Water Buffer / Strainer Tank with Transparent Glass Window & Inner Liquid
    add_cyl(bm_iron, (-0.42, 3.42, 0.92), 0.22, 0.22, 0.38, segs=20, rot_euler=(0.0, math.pi * 0.5, 0.0))
    add_cyl(bm_iron, (0.42, 3.42, 0.92), 0.22, 0.22, 0.38, segs=20, rot_euler=(0.0, math.pi * 0.5, 0.0))
    for sx in (-0.58, 0.58):
        add_cyl(bm_iron, (sx, 3.42, 0.92), 0.245, 0.245, 0.07, segs=20, rot_euler=(0.0, math.pi * 0.5, 0.0))
        add_cyl(bm_blue, (sx * 0.72, 3.42, 0.92), 0.226, 0.226, 0.14, segs=20, rot_euler=(0.0, math.pi * 0.5, 0.0))
        add_box(bm_iron, (sx * 0.68, 3.42, 0.72), (0.14, 0.44, 0.18))
        for by in (3.24, 3.60):
            add_bolt(bm_iron, (sx * 0.68, by, 0.65), radius=0.022, height=0.022)
    # Central glass tank section + inner dynamic water column
    add_glass_and_liquid_segment(bm_glass, uv_glass, bm_liq, uv_liq, (-0.23, 3.42, 0.92), (0.23, 3.42, 0.92), r_liquid=0.18, segs=22)
    for k in range(6):
        ang = math.radians(k * 60.0 + 30.0)
        add_box(
            bm_iron,
            (0.0, 3.42 + math.cos(ang) * 0.242, 0.92 + math.sin(ang) * 0.242),
            (0.48, 0.024, 0.024),
            rot_euler=(ang, 0.0, 0.0),
        )

    # Compact brass pressure gauge on top of buffer tank
    add_cyl(bm_brass, (0.36, 3.42, 1.18), 0.022, 0.022, 0.14, segs=10)
    add_cyl(bm_brass, (0.36, 3.42, 1.29), 0.088, 0.088, 0.055, segs=16, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    add_cyl(bm_iron, (0.36, 3.42, 1.29), 0.096, 0.096, 0.036, segs=16, rot_euler=(math.pi * 0.5, 0.0, 0.0))

    # 4. Twin Feed & Return Coolant Mains into Slewing Ring Rotary Union
    for sx in (-0.34, 0.34):
        p0 = (sx, 3.22, 0.84)
        p1 = (sx, 2.24, 0.84)
        add_pipe_segment(bm_pipe, p0, p1, 0.068, segs=14)
        add_flange_between(bm_iron, p0, p1, 0.15, 0.102, 0.042)
        add_flange_between(bm_blue, p0, p1, 0.50, 0.082, 0.14)
        add_flange_between(bm_iron, p0, p1, 0.88, 0.104, 0.045)
        add_box(bm_iron, (sx, 2.72, 0.72), (0.18, 0.10, 0.16))
        add_pipe_elbow(bm_iron, p1, 0.072, segs=12)
        add_pipe_segment(bm_pipe, p1, (sx, 2.02, 0.78), 0.068, segs=12)

    create_part_mesh("PipesSteel", bm_pipe, mat_steel, smooth=True)
    create_part_mesh("FittingsIron", bm_iron, mat_iron, smooth=False)
    create_part_mesh("BrassFittings", bm_brass, mat_brass, smooth=True)
    create_part_mesh("WaterBands", bm_blue, mat_water_blue, smooth=True)
    create_part_mesh("ValveWheel", bm_valve, mat_valve_red, smooth=False)
    _finalize_uv_mesh("WaterGlass", bm_glass, mat_glass, smooth=True)
    _finalize_uv_mesh("WaterLiquid", bm_liq, mat_water_liquid, smooth=True)

    blend_path = os.path.join(PARTS_DIR, "coolant_base_intake.blend")
    bpy.ops.wm.save_as_mainfile(filepath=blend_path)
    print(f"[CoolantPipes] Saved glass+liquid {blend_path}")


def build_turret_coolant_pipes():
    """
    Sub-part 2/3: Turret-Mounted Water Cooling Loop & Transparent Glass Sight Columns (coolant_turret_pipes.blend).
    """
    clear_scene()
    mat_steel, mat_iron, mat_brass, mat_water_blue, mat_valve_red, mat_glass, mat_water_liquid = _make_coolant_preview_mats()

    bm_pipe = bmesh.new()
    bm_iron = bmesh.new()
    bm_brass = bmesh.new()
    bm_blue = bmesh.new()

    bm_glass = bmesh.new()
    uv_glass = bm_glass.loops.layers.uv.new("UVMap")
    bm_liq = bmesh.new()
    uv_liq = bm_liq.loops.layers.uv.new("UVMap")

    # Rear cross-over collector header behind the twin capacitors on the elongated bustle tray
    p_rear_l = (-1.28, 3.56, 0.78)
    p_rear_r = (1.28, 3.56, 0.78)
    add_pipe_segment(bm_pipe, p_rear_l, p_rear_r, 0.056, segs=12)
    add_flange_between(bm_blue, p_rear_l, p_rear_r, 0.50, 0.072, 0.16)
    for fx in (-0.64, 0.64):
        add_box(bm_iron, (fx, 3.56, 0.70), (0.10, 0.14, 0.14))

    for sx in (-1.0, 1.0):
        p0 = (sx * 1.28, 3.56, 0.78)
        p1 = (sx * 1.28, 2.22, 0.78)
        add_pipe_elbow(bm_iron, p0, 0.062, segs=12)
        add_pipe_segment(bm_pipe, p0, p1, 0.058, segs=12)
        add_flange_between(bm_blue, p0, p1, 0.45, 0.072, 0.14)
        add_box(bm_iron, (sx * 1.28, 2.90, 0.70), (0.14, 0.10, 0.14))
        add_pipe_elbow(bm_iron, p1, 0.068, segs=12)

        # Vertical Caged Glass Expansion Column (bottom z=0.92 -> top z=1.48)
        add_cyl(bm_iron, (sx * 1.28, 2.22, 0.85), 0.142, 0.142, 0.09, segs=16)
        add_cyl(bm_iron, (sx * 1.28, 2.22, 1.55), 0.142, 0.142, 0.09, segs=16)
        add_cyl(bm_brass, (sx * 1.28, 2.22, 0.91), 0.130, 0.130, 0.04, segs=16)
        add_cyl(bm_brass, (sx * 1.28, 2.22, 1.49), 0.130, 0.130, 0.04, segs=16)
        add_glass_and_liquid_segment(
            bm_glass, uv_glass, bm_liq, uv_liq,
            (sx * 1.28, 2.22, 0.92), (sx * 1.28, 2.22, 1.48),
            r_liquid=0.096, segs=20,
        )
        for k in range(4):
            ang = math.radians(k * 90.0 + 45.0)
            add_cyl(
                bm_iron,
                (sx * 1.28 + math.cos(ang) * 0.134, 2.22 + math.sin(ang) * 0.134, 1.20),
                0.014, 0.014, 0.66, segs=8,
            )

        # Upper Shoulder Coolant Pipe above Side Energy Grilles
        p_top = (sx * 1.28, 2.22, 1.62)
        p_out = (sx * 1.50, 2.02, 1.62)
        p_sight0 = (sx * 1.50, 1.62, 1.62)
        p_sight1 = (sx * 1.50, 0.66, 1.62)
        p_fwd = (sx * 1.50, -0.25, 1.62)

        add_pipe_elbow(bm_iron, p_top, 0.064, segs=12)
        add_pipe_segment(bm_pipe, p_top, p_out, 0.056, segs=12)
        add_pipe_elbow(bm_iron, p_out, 0.062, segs=12)
        add_pipe_segment(bm_pipe, p_out, p_sight0, 0.056, segs=12)

        # Horizontal Glass Sight-Tube above Side Energy Grille (v=0 at rear p_sight0 -> v=1 at front p_sight1)
        add_cyl(bm_brass, p_sight0, 0.082, 0.082, 0.055, segs=14, rot_euler=(math.pi * 0.5, 0.0, 0.0))
        add_cyl(bm_brass, p_sight1, 0.082, 0.082, 0.055, segs=14, rot_euler=(math.pi * 0.5, 0.0, 0.0))
        add_glass_and_liquid_segment(bm_glass, uv_glass, bm_liq, uv_liq, p_sight0, p_sight1, r_liquid=0.050, segs=18)
        for ang_deg in (-45.0, 45.0, 180.0):
            ang = math.radians(ang_deg)
            ox = sx * 1.50 + math.cos(ang) * 0.074
            oz = 1.62 + math.sin(ang) * 0.074
            add_pipe_segment(bm_iron, (ox, 1.62, oz), (ox, 0.66, oz), 0.010, segs=6)

        add_pipe_segment(bm_pipe, p_sight1, p_fwd, 0.056, segs=12)
        add_flange_between(bm_blue, p_sight1, p_fwd, 0.52, 0.070, 0.14)
        for by in (1.76, 0.52, -0.10):
            add_box(bm_iron, (sx * 1.40, by, 1.56), (0.24, 0.08, 0.12))

        p_trun_mid = (sx * 1.32, -0.25, 1.44)
        p_trun_in = (sx * 0.94, -0.25, 1.35)
        add_pipe_elbow(bm_iron, p_fwd, 0.064, segs=12)
        add_pipe_segment(bm_pipe, p_fwd, p_trun_mid, 0.052, segs=12)
        add_pipe_elbow(bm_iron, p_trun_mid, 0.058, segs=10)
        add_pipe_segment(bm_pipe, p_trun_mid, p_trun_in, 0.052, segs=12)
        for frac in (0.25, 0.50, 0.75):
            add_flange_between(bm_iron, p_trun_mid, p_trun_in, frac, 0.068, 0.026)
        add_cyl(bm_brass, p_trun_in, 0.085, 0.085, 0.075, segs=14, rot_euler=(0.0, math.pi * 0.5, 0.0))

    create_part_mesh("PipesSteel", bm_pipe, mat_steel, smooth=True)
    create_part_mesh("FittingsIron", bm_iron, mat_iron, smooth=False)
    create_part_mesh("BrassFittings", bm_brass, mat_brass, smooth=True)
    create_part_mesh("WaterBands", bm_blue, mat_water_blue, smooth=True)
    _finalize_uv_mesh("WaterGlass", bm_glass, mat_glass, smooth=True)
    _finalize_uv_mesh("WaterLiquid", bm_liq, mat_water_liquid, smooth=True)

    blend_path = os.path.join(PARTS_DIR, "coolant_turret_pipes.blend")
    bpy.ops.wm.save_as_mainfile(filepath=blend_path)
    print(f"[CoolantPipes] Saved glass+liquid {blend_path}")


def build_barrel_coolant_pipes():
    """
    Sub-part 3/3: Barrel-Mounted High-Pressure Water Coolant Lines & Glass Sight-Tubes (coolant_barrel_pipes.blend).
    """
    clear_scene()
    mat_steel, mat_iron, mat_brass, mat_water_blue, mat_valve_red, mat_glass, mat_water_liquid = _make_coolant_preview_mats()

    bm_pipe = bmesh.new()
    bm_iron = bmesh.new()
    bm_brass = bmesh.new()
    bm_blue = bmesh.new()

    bm_glass = bmesh.new()
    uv_glass = bm_glass.loops.layers.uv.new("UVMap")
    bm_liq = bmesh.new()
    uv_liq = bm_liq.loops.layers.uv.new("UVMap")

    # 1. Breech Water Distribution Manifold Ring around elongated breech (y = +0.96)
    add_hollow_ring_y(bm_iron, (0.0, 0.96, 0.0), 0.655, 0.565, 0.13, segs=24)
    add_hollow_ring_y(bm_blue, (0.0, 0.96, 0.0), 0.665, 0.635, 0.055, segs=24)
    for sx in (-1.0, 1.0):
        add_pipe_segment(bm_pipe, (sx * 0.60, 0.96, 0.0), (sx * 0.60, -0.25, 0.0), 0.052, segs=12)
        add_pipe_elbow(bm_iron, (sx * 0.60, 0.96, 0.0), 0.062, segs=12)
        add_cyl(bm_brass, (sx * 0.60, -0.25, 0.0), 0.072, 0.072, 0.08, segs=12, rot_euler=(0.0, math.pi * 0.5, 0.0))

    # 2. Three External Longitudinal Water Coolant Lines at 60, 180, 300 deg
    for deg in (60.0, 180.0, 300.0):
        ang = math.radians(deg)
        sx, sz = math.sin(ang), math.cos(ang)

        def pt(y_val):
            t = max(0.0, min(1.0, (0.96 - y_val) / 9.61))
            r = 0.585 - 0.078 * t
            return (sx * r, y_val, sz * r)

        p_breech = pt(0.96)
        p_s1a = pt(-0.65)
        p_s1b = pt(-2.25)
        p_mid = pt(-5.65)
        p_s2a = pt(-5.65)
        p_s2b = pt(-7.25)
        p_tip = pt(-8.65)

        add_pipe_elbow(bm_iron, p_breech, 0.056, segs=10)
        add_pipe_segment(bm_pipe, p_breech, p_s1a, 0.044, segs=12)
        add_flange_between(bm_blue, p_breech, p_s1a, 0.50, 0.056, 0.12)

        # Rear Glass Sight-Tube (v=0 at breech end -> v=1 at muzzle end)
        add_flange_between(bm_brass, p_s1a, p_s1b, 0.02, 0.068, 0.048)
        add_flange_between(bm_brass, p_s1a, p_s1b, 0.98, 0.068, 0.048)
        add_glass_and_liquid_segment(bm_glass, uv_glass, bm_liq, uv_liq, p_s1a, p_s1b, r_liquid=0.040, segs=16)

        add_pipe_segment(bm_pipe, p_s1b, p_mid, 0.044, segs=12)
        for frac in (0.25, 0.50, 0.75):
            add_flange_between(bm_iron, p_s1b, p_mid, frac, 0.062, 0.045)
        add_flange_between(bm_blue, p_s1b, p_mid, 0.50, 0.056, 0.14)

        # Front Glass Sight-Tube alongside the Front Transformer Cooling Fins
        add_flange_between(bm_brass, p_s2a, p_s2b, 0.02, 0.066, 0.046)
        add_flange_between(bm_brass, p_s2a, p_s2b, 0.98, 0.066, 0.046)
        add_glass_and_liquid_segment(bm_glass, uv_glass, bm_liq, uv_liq, p_s2a, p_s2b, r_liquid=0.038, segs=16)

        add_pipe_segment(bm_pipe, p_s2b, p_tip, 0.040, segs=12)
        add_flange_between(bm_iron, p_s2b, p_tip, 0.50, 0.058, 0.042)
        add_pipe_elbow(bm_iron, p_tip, 0.050, segs=10)
        p_in = (sx * 0.42, -8.65, sz * 0.42)
        add_pipe_segment(bm_pipe, p_tip, p_in, 0.036, segs=10)

        for cy in (-0.30, -2.45, -5.45, -7.45, -8.50):
            pc = pt(cy)
            add_box(bm_iron, (pc[0] * 0.92, cy, pc[2] * 0.92), (0.065, 0.075, 0.095), rot_euler=(0.0, ang, 0.0))

    create_part_mesh("PipesSteel", bm_pipe, mat_steel, smooth=True)
    create_part_mesh("FittingsIron", bm_iron, mat_iron, smooth=False)
    create_part_mesh("BrassFittings", bm_brass, mat_brass, smooth=True)
    create_part_mesh("WaterBands", bm_blue, mat_water_blue, smooth=True)
    _finalize_uv_mesh("WaterGlass", bm_glass, mat_glass, smooth=True)
    _finalize_uv_mesh("WaterLiquid", bm_liq, mat_water_liquid, smooth=True)

    blend_path = os.path.join(PARTS_DIR, "coolant_barrel_pipes.blend")
    bpy.ops.wm.save_as_mainfile(filepath=blend_path)
    print(f"[CoolantPipes] Saved glass+liquid {blend_path}")


if __name__ == "__main__":
    build_base_coolant_intake()
    build_turret_coolant_pipes()
    build_barrel_coolant_pipes()
