import bpy
import bmesh
import math
import os
from mathutils import Vector, Matrix, Euler

OUT_DIR = r"C:\Users\77578\.gemini\antigravity\scratch\Industrial Raft\assets\models\electric_engine"
os.makedirs(OUT_DIR, exist_ok=True)


def clear_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def make_material(name, base_color, metallic=0.0, roughness=0.5,
                  emission_color=None, emission_strength=0.0, alpha=1.0):
    mat = bpy.data.materials.new(name=name)
    mat.use_nodes = True
    nodes = mat.node_tree.nodes
    bsdf = nodes.get("Principled BSDF")
    if bsdf is None:
        bsdf = nodes.new("ShaderNodeBsdfPrincipled")
    bsdf.inputs["Base Color"].default_value = (*base_color, 1.0)
    bsdf.inputs["Metallic"].default_value = metallic
    bsdf.inputs["Roughness"].default_value = roughness
    if "Alpha" in bsdf.inputs:
        bsdf.inputs["Alpha"].default_value = alpha
    if emission_color is not None and emission_strength > 0.0:
        if "Emission Color" in bsdf.inputs:
            bsdf.inputs["Emission Color"].default_value = (*emission_color, 1.0)
        if "Emission Strength" in bsdf.inputs:
            bsdf.inputs["Emission Strength"].default_value = emission_strength
    return mat


def create_mesh_object(name, bm, mat, smooth=True, bevel_width=0.0, bevel_segments=1, origin=None):
    if bevel_width > 0.0:
        bmesh.ops.bevel(
            bm,
            geom=list(bm.edges),
            offset=bevel_width,
            segments=bevel_segments,
            affect='EDGES',
            clamp_overlap=True,
        )
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)

    if origin is not None:
        origin_vec = Vector(origin)
        bmesh.ops.translate(bm, verts=bm.verts, vec=-origin_vec)

    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()

    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    if origin is not None:
        obj.location = Vector(origin)
    if mat is not None:
        obj.data.materials.append(mat)

    for poly in mesh.polygons:
        poly.use_smooth = smooth

    # Box-projected UVs for clean OBJ export
    bm_uv = bmesh.new()
    bm_uv.from_mesh(mesh)
    uv_layer = bm_uv.loops.layers.uv.verify()
    for face in bm_uv.faces:
        n = face.normal
        ax, ay, az = abs(n.x), abs(n.y), abs(n.z)
        for loop in face.loops:
            co = loop.vert.co
            if az >= ax and az >= ay:
                u, v = co.x * 0.5, co.y * 0.5
            elif ax >= ay and ax >= az:
                u, v = co.y * 0.5, co.z * 0.5
            else:
                u, v = co.x * 0.5, co.z * 0.5
            loop[uv_layer].uv = (u, v)
    bm_uv.to_mesh(mesh)
    bm_uv.free()
    return obj


def add_box(bm, center, size, rot_euler=(0, 0, 0)):
    mat = Matrix.Translation(center) @ Euler(rot_euler, 'XYZ').to_matrix().to_4x4() @ Matrix.Diagonal((*size, 1.0))
    bmesh.ops.create_cube(bm, size=1.0, matrix=mat)


def add_cylinder(bm, center, r1, r2, depth, segments=16, rot_euler=(0, 0, 0), cap_ends=True):
    mat = Matrix.Translation(center) @ Euler(rot_euler, 'XYZ').to_matrix().to_4x4()
    bmesh.ops.create_cone(
        bm,
        cap_ends=cap_ends,
        cap_tris=False,
        segments=segments,
        radius1=r1,
        radius2=r2,
        depth=depth,
        matrix=mat,
    )


def add_ring_x(bm, center, radius, thickness_rad, width_x, segments=24):
    """Hollow ring aligned with X axis (for paddlewheel rims)."""
    cx, cy, cz = center
    r_out = radius
    r_in = radius - thickness_rad
    hx = width_x * 0.5

    outer_l, outer_r, inner_l, inner_r = [], [], [], []
    for i in range(segments):
        ang = 2.0 * math.pi * i / segments
        ca, sa = math.cos(ang), math.sin(ang)
        outer_l.append(bm.verts.new((cx - hx, cy + r_out * ca, cz + r_out * sa)))
        outer_r.append(bm.verts.new((cx + hx, cy + r_out * ca, cz + r_out * sa)))
        inner_l.append(bm.verts.new((cx - hx, cy + r_in * ca, cz + r_in * sa)))
        inner_r.append(bm.verts.new((cx + hx, cy + r_in * ca, cz + r_in * sa)))

    for i in range(segments):
        ni = (i + 1) % segments
        bm.faces.new((outer_l[i], outer_r[i], outer_r[ni], outer_l[ni]))
        bm.faces.new((inner_l[ni], inner_r[ni], inner_r[i], inner_l[i]))
        bm.faces.new((inner_l[i], outer_l[i], outer_l[ni], inner_l[ni]))
        bm.faces.new((outer_r[i], inner_r[i], inner_r[ni], outer_r[ni]))


def add_gear_x(bm, center, pitch_r, width_x, teeth=18, tooth_h=0.055):
    """Spur gear aligned with X axis."""
    cx, cy, cz = center
    add_cylinder(bm, Vector(center), pitch_r, pitch_r, width_x, segments=teeth * 2,
                 rot_euler=(0, math.pi / 2.0, 0))
    tooth_w = (2.0 * math.pi * pitch_r / teeth) * 0.48
    for i in range(teeth):
        ang = 2.0 * math.pi * i / teeth
        tc = Vector((cx, cy + (pitch_r + tooth_h * 0.42) * math.cos(ang),
                     cz + (pitch_r + tooth_h * 0.42) * math.sin(ang)))
        add_box(bm, tc, (width_x * 0.92, tooth_h, tooth_w), rot_euler=(ang, 0, 0))


def add_tube_along_points(bm, points, radius, segments=10, cap_ends=True):
    n_pts = len(points)
    if n_pts < 2:
        return
    rings = []
    prev_up = Vector((0, 0, 1))
    for idx, pt in enumerate(points):
        if idx == 0:
            tangent = (points[1] - points[0]).normalized()
        elif idx == n_pts - 1:
            tangent = (points[-1] - points[-2]).normalized()
        else:
            t1 = (points[idx] - points[idx - 1]).normalized()
            t2 = (points[idx + 1] - points[idx]).normalized()
            tangent = t1 + t2
            tangent = t2 if tangent.length < 1e-5 else tangent.normalized()

        ref = prev_up
        if abs(tangent.dot(ref)) > 0.95:
            ref = Vector((1, 0, 0))
            if abs(tangent.dot(ref)) > 0.95:
                ref = Vector((0, 1, 0))
        binorm = tangent.cross(ref).normalized()
        norm = binorm.cross(tangent).normalized()
        prev_up = norm

        ring = []
        for s in range(segments):
            ang = 2.0 * math.pi * s / segments
            offset = (norm * math.cos(ang) + binorm * math.sin(ang)) * radius
            ring.append(bm.verts.new(pt + offset))
        rings.append(ring)

    for j in range(len(rings) - 1):
        r0, r1 = rings[j], rings[j + 1]
        for s in range(segments):
            ns = (s + 1) % segments
            bm.faces.new((r0[s], r0[ns], r1[ns], r1[s]))
    if cap_ends:
        bm.faces.new(list(reversed(rings[0])))
        bm.faces.new(rings[-1])


def build_electric_engine():
    clear_scene()

    # Raft Nautical-Scrap Industrial Palette
    mat_wood = make_material("Mat_WoodFrame", (0.43, 0.28, 0.16), metallic=0.04, roughness=0.78)
    mat_wood_dark = make_material("Mat_WoodPaddle", (0.31, 0.19, 0.11), metallic=0.05, roughness=0.80)
    mat_iron = make_material("Mat_CastIron", (0.19, 0.21, 0.24), metallic=0.74, roughness=0.50)
    mat_steel = make_material("Mat_WeatheredSteel", (0.33, 0.36, 0.39), metallic=0.78, roughness=0.44)
    mat_teal = make_material("Mat_EnamelTeal", (0.14, 0.44, 0.47), metallic=0.28, roughness=0.34)
    mat_copper = make_material("Mat_CopperCoil", (0.76, 0.36, 0.16), metallic=0.88, roughness=0.30)
    mat_brass = make_material("Mat_Brass", (0.78, 0.58, 0.24), metallic=0.84, roughness=0.32)
    mat_yellow = make_material("Mat_HazardYellow", (0.82, 0.62, 0.14), metallic=0.18, roughness=0.46)
    mat_red = make_material("Mat_RedPaint", (0.82, 0.18, 0.14), metallic=0.35, roughness=0.38)
    mat_blue = make_material("Mat_BlueTerminal", (0.15, 0.45, 0.88), metallic=0.40, roughness=0.38)
    mat_dial = make_material("Mat_GaugeDial", (0.92, 0.90, 0.80), metallic=0.05, roughness=0.25,
                             emission_color=(0.95, 0.92, 0.78), emission_strength=0.45)
    mat_led = make_material("Mat_IndicatorLed", (0.14, 0.96, 0.65), metallic=0.1, roughness=0.2,
                            emission_color=(0.14, 0.96, 0.65), emission_strength=6.0)

    AXLE_Z = 0.74

    # 1. 3x3 Weathered Timber Deck Frame (4.36m x 4.36m around central moon-pool)
    bm_wood = bmesh.new()
    for sx in (-1, 1):
        for p in range(5):
            px = sx * (0.98 + p * 0.265)
            jitter_y = ((p % 2) - 0.5) * 0.03
            add_box(bm_wood, Vector((px, jitter_y, 0.055)), (0.245, 4.30, 0.095))
        for sy in (-1.85, -0.95, 0.0, 0.95, 1.85):
            add_box(bm_wood, Vector((sx * 1.51, sy, 0.020)), (1.34, 0.14, 0.045))

    for sy in (-1, 1):
        for p in range(3):
            py = sy * (1.58 + p * 0.235)
            add_box(bm_wood, Vector((0.0, py, 0.055)), (1.72, 0.215, 0.095))
        add_box(bm_wood, Vector((0.0, sy * 1.44, 0.085)), (1.92, 0.14, 0.15))

    for sx in (-1, 1):
        add_box(bm_wood, Vector((sx * 0.86, 0.0, 0.085)), (0.14, 3.02, 0.15))

    create_mesh_object("Engine_WoodDeckFrame", bm_wood, mat_wood, smooth=False, bevel_width=0.008, bevel_segments=1)

    # 2. Heavy Cast-Iron Chassis, A-Frame Bearing Towers & Guards
    bm_iron = bmesh.new()
    for sx in (-1, 1):
        add_box(bm_iron, Vector((sx * 2.16, 0.0, 0.09)), (0.09, 4.36, 0.14))
    for sy in (-1, 1):
        add_box(bm_iron, Vector((0.0, sy * 2.16, 0.09)), (4.36, 0.09, 0.14))
    for sx in (-1, 1):
        for sy in (-1, 1):
            add_box(bm_iron, Vector((sx * 2.04, sy * 2.04, 0.125)), (0.34, 0.34, 0.04))

    for sx in (-1, 1):
        px = sx * 0.98
        add_box(bm_iron, Vector((px, 0.0, 0.14)), (0.28, 1.56, 0.09))
        add_box(bm_iron, Vector((px, -0.34, 0.44)), (0.18, 0.14, 0.68), rot_euler=(-0.46, 0, 0))
        add_box(bm_iron, Vector((px, 0.34, 0.44)), (0.18, 0.14, 0.68), rot_euler=(0.46, 0, 0))
        add_box(bm_iron, Vector((px, 0.0, 0.42)), (0.14, 0.66, 0.10))
        add_box(bm_iron, Vector((px, 0.0, AXLE_Z)), (0.24, 0.34, 0.28))
        add_cylinder(bm_iron, Vector((px, 0.0, AXLE_Z)), 0.165, 0.165, 0.26, segments=16,
                     rot_euler=(0, math.pi / 2.0, 0))

    for sx in (-1, 1):
        add_box(bm_iron, Vector((sx * 1.58, -0.35, 0.14)), (0.98, 1.55, 0.09))
        for dy in (-0.42, 0.42):
            add_box(bm_iron, Vector((sx * 1.58, -0.35 + dy, 0.32)), (0.76, 0.14, 0.30))

    for sy in (-1, 1):
        for sx in (-0.84, 0.84):
            add_cylinder(bm_iron, Vector((sx, sy * 1.52, 0.44)), 0.036, 0.036, 0.68, segments=10)
        add_cylinder(bm_iron, Vector((0.0, sy * 1.52, 0.76)), 0.032, 0.032, 1.74, segments=10,
                     rot_euler=(0, math.pi / 2.0, 0))
        add_cylinder(bm_iron, Vector((0.0, sy * 1.52, 0.46)), 0.024, 0.024, 1.74, segments=10,
                     rot_euler=(0, math.pi / 2.0, 0))

    for sx in (-1, 1):
        add_box(bm_iron, Vector((sx * 1.58, -1.62, 0.14)), (0.86, 0.72, 0.08))
        add_cylinder(bm_iron, Vector((sx * 1.58, -1.62, 0.56)), 0.26, 0.26, 0.76, segments=16)
        add_cylinder(bm_iron, Vector((sx * 1.58, -1.62, 0.96)), 0.22, 0.18, 0.08, segments=16)

    for sy in (-0.95, 0.95):
        arch_pts = []
        for i in range(13):
            t = i / 12.0
            ang = math.pi * (1.0 - t)
            ax = 1.04 * math.cos(ang)
            az = 0.92 + 1.18 * math.sin(ang)
            arch_pts.append(Vector((ax, sy, az)))
        add_tube_along_points(bm_iron, arch_pts, radius=0.042, segments=10, cap_ends=True)
        for sx in (-1, 1):
            add_cylinder(bm_iron, Vector((sx * 1.04, sy, 0.51)), 0.046, 0.046, 0.84, segments=10)

    for ang_deg in (55, 90, 125):
        ang = math.radians(ang_deg)
        tx = 1.04 * math.cos(ang)
        tz = 0.92 + 1.18 * math.sin(ang)
        add_cylinder(bm_iron, Vector((tx, 0.0, tz)), 0.026, 0.026, 1.94, segments=8,
                     rot_euler=(math.pi / 2.0, 0, 0))

    create_mesh_object("Engine_IronChassis", bm_iron, mat_iron, smooth=True, bevel_width=0.004, bevel_segments=1)

    # 3. Central Massive Paddlewheel (independent animated rotor)
    bm_wheel_metal = bmesh.new()
    bm_wheel_wood = bmesh.new()

    add_cylinder(bm_wheel_metal, Vector((0.0, 0.0, AXLE_Z)), 0.115, 0.115, 2.52, segments=16,
                 rot_euler=(0, math.pi / 2.0, 0))
    for rx in (-0.64, 0.0, 0.64):
        add_cylinder(bm_wheel_metal, Vector((rx, 0.0, AXLE_Z)), 0.23, 0.23, 0.12, segments=16,
                     rot_euler=(0, math.pi / 2.0, 0))
        add_ring_x(bm_wheel_metal, (rx, 0.0, AXLE_Z), radius=1.14, thickness_rad=0.075, width_x=0.065, segments=24)
        add_ring_x(bm_wheel_metal, (rx, 0.0, AXLE_Z), radius=0.70, thickness_rad=0.055, width_x=0.055, segments=20)
        for s in range(8):
            ang = 2.0 * math.pi * s / 8.0
            sc = Vector((rx, 0.62 * math.cos(ang), AXLE_Z + 0.62 * math.sin(ang)))
            add_box(bm_wheel_metal, sc, (0.048, 0.98, 0.065), rot_euler=(ang, 0, 0))

    num_blades = 10
    for b in range(num_blades):
        ang = 2.0 * math.pi * b / num_blades
        ca, sa = math.cos(ang), math.sin(ang)
        bc = Vector((0.0, 1.17 * ca, AXLE_Z + 1.17 * sa))
        add_box(bm_wheel_wood, bc, (1.44, 0.30, 0.055), rot_euler=(ang, 0, 0))
        tip_c = Vector((0.0, 1.315 * ca, AXLE_Z + 1.315 * sa))
        add_box(bm_wheel_metal, tip_c, (1.46, 0.045, 0.068), rot_euler=(ang, 0, 0))
        for rx in (-0.64, 0.0, 0.64):
            brk_c = Vector((rx, 1.07 * ca, AXLE_Z + 1.07 * sa))
            add_box(bm_wheel_metal, brk_c, (0.095, 0.16, 0.095), rot_euler=(ang, 0, 0))

    create_mesh_object("Engine_PaddleWheel_Metal", bm_wheel_metal, mat_steel, smooth=True, origin=(0, 0, AXLE_Z))
    create_mesh_object("Engine_PaddleWheel_Blades", bm_wheel_wood, mat_wood_dark, smooth=False,
                       bevel_width=0.006, origin=(0, 0, AXLE_Z))

    # 4. Meshed Bull Gears, Pinions & Drive Couplings (split for independent animated rotation)
    bm_bull_gears = bmesh.new()
    bm_pinion_gears = bmesh.new()
    bm_gear_supports = bmesh.new()
    py = -0.515
    for sx in (-1, 1):
        gx = sx * 1.17
        # Bull gear (18 teeth) coaxial with main paddlewheel shaft
        add_gear_x(bm_bull_gears, (gx, 0.0, AXLE_Z), pitch_r=0.34, width_x=0.11, teeth=18, tooth_h=0.055)
        add_cylinder(bm_bull_gears, Vector((gx, 0.0, AXLE_Z)), 0.18, 0.18, 0.14, segments=16,
                     rot_euler=(0, math.pi / 2.0, 0))
        # Pinion gear (10 teeth) & horizontal drive coupling shaft (rotates opposite at 1.8x speed)
        add_gear_x(bm_pinion_gears, (gx, py, AXLE_Z), pitch_r=0.145, width_x=0.12, teeth=10, tooth_h=0.048)
        add_cylinder(bm_pinion_gears, Vector((sx * 1.36, py, AXLE_Z)), 0.068, 0.068, 0.42, segments=14,
                     rot_euler=(0, math.pi / 2.0, 0))
        # Static pinion bearing pedestal
        add_box(bm_gear_supports, Vector((sx * 1.24, py, 0.43)), (0.14, 0.24, 0.56))

    create_mesh_object("Engine_BullGears", bm_bull_gears, mat_steel, smooth=True, origin=(0, 0, AXLE_Z))
    create_mesh_object("Engine_PinionGears", bm_pinion_gears, mat_steel, smooth=True, origin=(0, py, AXLE_Z))
    create_mesh_object("Engine_GearSupports", bm_gear_supports, mat_steel, smooth=True)

    # 5. Twin Nautical-Teal Electric Traction Motors & Splash Cowls
    bm_teal = bmesh.new()
    for sx in (-1, 1):
        mx = sx * 1.62
        my = -0.35
        mz = 0.74
        add_cylinder(bm_teal, Vector((mx, my, mz)), 0.36, 0.36, 1.18, segments=22,
                     rot_euler=(math.pi / 2.0, 0, 0))
        add_cylinder(bm_teal, Vector((mx, my + 0.65, mz)), 0.34, 0.23, 0.16, segments=20,
                     rot_euler=(math.pi / 2.0, 0, 0))
        add_cylinder(bm_teal, Vector((mx, my - 0.65, mz)), 0.23, 0.34, 0.16, segments=20,
                     rot_euler=(math.pi / 2.0, 0, 0))
        for f in range(10):
            ang = 2.0 * math.pi * f / 10.0
            if abs(math.cos(ang)) > 0.75 and (math.cos(ang) * sx < 0):
                continue
            fc = Vector((mx + 0.385 * math.cos(ang), my, mz + 0.385 * math.sin(ang)))
            add_box(bm_teal, fc, (0.065, 1.02, 0.032), rot_euler=(0, -ang, 0))
        add_box(bm_teal, Vector((mx, my, mz + 0.40)), (0.28, 0.38, 0.14))

    for sy in (-1, 1):
        segs = 8
        for i in range(segs):
            a0 = math.radians(10 + i * 4.8)
            a1 = math.radians(10 + (i + 1) * 4.8)
            amid = 0.5 * (a0 + a1)
            r_hood = 1.46
            hy = sy * r_hood * math.cos(amid)
            hz = AXLE_Z + r_hood * math.sin(amid)
            seg_len = r_hood * (a1 - a0) + 0.015
            rot_x = -sy * (math.pi / 2.0 - amid)
            add_box(bm_teal, Vector((0.0, hy, hz)), (1.68, seg_len, 0.045), rot_euler=(rot_x, 0, 0))

    add_box(bm_teal, Vector((-1.58, 1.35, 0.56)), (0.76, 0.62, 0.92))
    add_box(bm_teal, Vector((-1.58, 1.38, 1.07)), (0.78, 0.66, 0.18), rot_euler=(-0.30, 0, 0))

    create_mesh_object("Engine_MotorHousings", bm_teal, mat_teal, smooth=True, bevel_width=0.004, bevel_segments=1)

    # 6. Exposed Copper Electromagnetic Windings & Overhead Busbar Arch
    bm_copper = bmesh.new()
    for sx in (-1, 1):
        mx = sx * 1.62
        my = -0.35
        mz = 0.74
        for cy_off in (-0.42, -0.25, -0.08, 0.08, 0.25, 0.42):
            add_cylinder(bm_copper, Vector((mx, my + cy_off, mz)), 0.375, 0.375, 0.075, segments=22,
                         rot_euler=(math.pi / 2.0, 0, 0))
        add_cylinder(bm_copper, Vector((mx, my + 0.74, mz)), 0.19, 0.19, 0.10, segments=18,
                     rot_euler=(math.pi / 2.0, 0, 0))
        bus_pts = [
            Vector((sx * 1.58, -1.62, 0.98)),
            Vector((sx * 1.58, -1.48, 1.24)),
            Vector((sx * 1.62, -0.92, 1.34)),
            Vector((sx * 1.62, -0.35, 1.18)),
        ]
        add_tube_along_points(bm_copper, bus_pts, radius=0.034, segments=10, cap_ends=True)

    for dy_off in (-0.08, 0.08):
        bridge_pts = [
            Vector((1.62, -0.35 + dy_off, 1.20)),
            Vector((1.55, -0.35 + dy_off, 1.68)),
            Vector((1.12, -0.35 + dy_off, 2.08)),
            Vector((0.0, -0.35 + dy_off, 2.22)),
            Vector((-1.12, -0.35 + dy_off, 2.08)),
            Vector((-1.55, -0.35 + dy_off, 1.68)),
            Vector((-1.62, -0.35 + dy_off, 1.20)),
        ]
        add_tube_along_points(bm_copper, bridge_pts, radius=0.028, segments=10, cap_ends=True)

    feed_pts = [
        Vector((1.58, 1.48, 0.78)),
        Vector((1.62, 1.15, 0.92)),
        Vector((1.62, 0.45, 1.18)),
        Vector((1.62, -0.25, 1.18)),
    ]
    add_tube_along_points(bm_copper, feed_pts, radius=0.032, segments=10, cap_ends=True)
    create_mesh_object("Engine_CopperWindings", bm_copper, mat_copper, smooth=True)

    # 7. Brass Fittings, Bolts, Gauges & Hazard Trim
    bm_brass = bmesh.new()
    for sx in (-1, 1):
        for sy in (-1, 1):
            for ox in (-0.09, 0.09):
                for oy in (-0.09, 0.09):
                    add_cylinder(bm_brass, Vector((sx * 2.04 + ox, sy * 2.04 + oy, 0.155)),
                                 0.022, 0.022, 0.025, segments=6)

    for sx in (-1, 1):
        add_cylinder(bm_brass, Vector((sx * 0.98, 0.0, AXLE_Z + 0.18)), 0.042, 0.034, 0.09, segments=12)
        for dy in (-0.12, 0.12):
            add_cylinder(bm_brass, Vector((sx * 0.98, dy, AXLE_Z + 0.15)), 0.020, 0.020, 0.03, segments=6)

    for sx in (-1, 1):
        for dy in (-0.54, 0.54):
            add_cylinder(bm_brass, Vector((sx * 1.62, -0.35 + dy, 0.74)), 0.378, 0.378, 0.045, segments=22,
                         rot_euler=(math.pi / 2.0, 0, 0))
        add_cylinder(bm_brass, Vector((sx * 1.58, -1.62, 1.04)), 0.055, 0.042, 0.11, segments=12)

    for gx in (-1.74, -1.42):
        add_cylinder(bm_brass, Vector((gx, 1.44, 1.18)), 0.105, 0.105, 0.045, segments=18,
                     rot_euler=(-0.30, 0, 0))
    create_mesh_object("Engine_BrassFittings", bm_brass, mat_brass, smooth=True)

    bm_dial = bmesh.new()
    for gx in (-1.74, -1.42):
        add_cylinder(bm_dial, Vector((gx, 1.445, 1.195)), 0.084, 0.084, 0.022, segments=18,
                     rot_euler=(-0.30, 0, 0))
    create_mesh_object("Engine_GaugeDials", bm_dial, mat_dial, smooth=True)

    bm_yellow = bmesh.new()
    for sy in (-1, 1):
        for sx_i in range(-3, 4, 2):
            add_box(bm_yellow, Vector((sx_i * 0.24, sy * 1.44, 0.165)), (0.18, 0.12, 0.022))
    add_box(bm_yellow, Vector((-1.58, 1.67, 0.74)), (0.52, 0.025, 0.14))
    create_mesh_object("Engine_HazardTrim", bm_yellow, mat_yellow, smooth=False)

    # 8. Independent Animated Levers (Throttle & Direction)
    bm_throt = bmesh.new()
    throt_pivot = Vector((-1.80, 1.24, 1.10))
    add_cylinder(bm_throt, throt_pivot, 0.045, 0.045, 0.09, segments=12, rot_euler=(0, math.pi / 2.0, 0))
    add_cylinder(bm_throt, throt_pivot + Vector((0, 0.06, 0.19)), 0.018, 0.018, 0.38, segments=10,
                 rot_euler=(-0.28, 0, 0))
    add_cylinder(bm_throt, throt_pivot + Vector((0, 0.11, 0.38)), 0.044, 0.044, 0.095, segments=14,
                 rot_euler=(0, math.pi / 2.0, 0))
    create_mesh_object("Engine_ThrottleLever", bm_throt, mat_red, smooth=True, origin=throt_pivot)

    bm_dir = bmesh.new()
    dir_pivot = Vector((-1.36, 1.24, 1.10))
    add_cylinder(bm_dir, dir_pivot, 0.045, 0.045, 0.09, segments=12, rot_euler=(0, math.pi / 2.0, 0))
    add_cylinder(bm_dir, dir_pivot + Vector((0, -0.05, 0.18)), 0.018, 0.018, 0.36, segments=10,
                 rot_euler=(0.24, 0, 0))
    add_cylinder(bm_dir, dir_pivot + Vector((0, -0.09, 0.36)), 0.036, 0.036, 0.11, segments=14,
                 rot_euler=(0, math.pi / 2.0, 0))
    create_mesh_object("Engine_DirectionLever", bm_dir, mat_brass, smooth=True, origin=dir_pivot)

    # 9. Front-Right Industrial Power Junction Box + Status LED + Red/Blue Terminals
    jbox = Vector((1.58, 1.56, 0.50))
    bm_jbox = bmesh.new()
    add_box(bm_jbox, Vector((1.58, 1.56, 0.24)), (0.34, 0.28, 0.28))
    add_box(bm_jbox, jbox, (0.54, 0.38, 0.48))
    add_box(bm_jbox, jbox + Vector((0, 0.02, 0.26)), (0.58, 0.44, 0.05), rot_euler=(-0.12, 0, 0))
    create_mesh_object("Engine_PowerJunction", bm_jbox, mat_iron, smooth=False, bevel_width=0.006)

    bm_led = bmesh.new()
    add_cylinder(bm_led, jbox + Vector((0.0, 0.20, 0.13)), 0.045, 0.038, 0.035, segments=14,
                 rot_euler=(math.pi / 2.0, 0, 0))
    add_cylinder(bm_led, Vector((-1.58, 1.54, 1.14)), 0.030, 0.026, 0.025, segments=12,
                 rot_euler=(-0.30, 0, 0))
    create_mesh_object("Engine_IndicatorLed", bm_led, mat_led, smooth=True)

    bm_red = bmesh.new()
    add_cylinder(bm_red, jbox + Vector((-0.14, 0.23, -0.08)), 0.038, 0.038, 0.095, segments=12,
                 rot_euler=(math.pi / 2.0, 0, 0))
    create_mesh_object("Engine_RedTerminal", bm_red, mat_red, smooth=True)

    bm_blue = bmesh.new()
    add_cylinder(bm_blue, jbox + Vector((0.14, 0.23, -0.08)), 0.038, 0.038, 0.095, segments=12,
                 rot_euler=(math.pi / 2.0, 0, 0))
    create_mesh_object("Engine_BlueTerminal", bm_blue, mat_blue, smooth=True)

    # 10. Save .blend & Export Unity-Ready Triangulated .obj
    blend_path = os.path.join(OUT_DIR, "electric_engine.blend")
    obj_path = os.path.join(OUT_DIR, "electric_engine.obj")
    bpy.ops.wm.save_as_mainfile(filepath=blend_path)

    bpy.ops.wm.obj_export(
        filepath=obj_path,
        export_selected_objects=False,
        export_triangulated_mesh=True,
        export_normals=True,
        export_uv=True,
        export_materials=True,
        forward_axis='NEGATIVE_Z',
        up_axis='Y',
    )

    total_tris = 0
    for obj in bpy.data.objects:
        if obj.type == 'MESH':
            obj.data.calc_loop_triangles()
            total_tris += len(obj.data.loop_triangles)
    print(f"[ElectricEngine] Exported {obj_path} (total triangles: {total_tris})")

    # 11. Studio Staging (3x3 Raft Deck Grid Reference + Ocean Water + 3-Point Lighting)
    scene = bpy.context.scene
    scene.render.engine = 'CYCLES'
    scene.cycles.device = 'CPU'
    scene.cycles.samples = 36
    scene.render.resolution_x = 1280
    scene.render.resolution_y = 800
    scene.render.film_transparent = False

    world = bpy.data.worlds.new("RaftOceanWorld")
    scene.world = world
    world.use_nodes = True
    bg_node = world.node_tree.nodes.get("Background")
    if bg_node:
        bg_node.inputs[0].default_value = (0.36, 0.62, 0.82, 1.0)
        bg_node.inputs[1].default_value = 0.85

    bm_deck = bmesh.new()
    mat_deck = make_material("Studio_RaftDeck", (0.54, 0.37, 0.21), metallic=0.0, roughness=0.84)
    for gx in range(-2, 3):
        for gy in range(-2, 3):
            if gx == 0 and abs(gy) <= 1:
                continue
            add_box(bm_deck, Vector((gx * 1.5, gy * 1.5, -0.05)), (1.46, 1.46, 0.10))
    create_mesh_object("Studio_RaftDeck", bm_deck, mat_deck, smooth=False, bevel_width=0.01)

    bm_water = bmesh.new()
    add_box(bm_water, Vector((0, 0, -0.32)), (36.0, 36.0, 0.10))
    mat_water = make_material("Studio_Ocean", (0.04, 0.34, 0.50), metallic=0.05, roughness=0.14)
    create_mesh_object("Studio_Ocean", bm_water, mat_water, smooth=True)

    sun_data = bpy.data.lights.new("SunLight", type='SUN')
    sun_data.energy = 3.8
    sun_data.color = (1.0, 0.94, 0.82)
    sun_obj = bpy.data.objects.new("SunLight", sun_data)
    sun_obj.rotation_euler = Euler((math.radians(48), math.radians(15), math.radians(38)), 'XYZ')
    bpy.context.collection.objects.link(sun_obj)

    fill_data = bpy.data.lights.new("FillLight", type='AREA')
    fill_data.energy = 350.0
    fill_data.size = 4.0
    fill_data.color = (0.72, 0.88, 1.0)
    fill_obj = bpy.data.objects.new("FillLight", fill_data)
    fill_obj.location = Vector((-4.5, 4.2, 4.0))
    fill_obj.rotation_euler = (Vector((0, 0, 0.9)) - fill_obj.location).to_track_quat('-Z', 'Y').to_euler()
    bpy.context.collection.objects.link(fill_obj)

    rim_data = bpy.data.lights.new("RimLight", type='AREA')
    rim_data.energy = 260.0
    rim_data.size = 3.5
    rim_data.color = (1.0, 0.85, 0.65)
    rim_obj = bpy.data.objects.new("RimLight", rim_data)
    rim_obj.location = Vector((4.8, -4.5, 3.6))
    rim_obj.rotation_euler = (Vector((0, 0, 0.9)) - rim_obj.location).to_track_quat('-Z', 'Y').to_euler()
    bpy.context.collection.objects.link(rim_obj)

    # Camera 1: Front-Right 3/4 Hero View
    cam_data = bpy.data.cameras.new("StudioCam")
    cam_data.lens = 38.0
    cam_obj = bpy.data.objects.new("StudioCam", cam_data)
    cam_obj.location = Vector((4.85, 5.25, 3.65))
    cam_obj.rotation_euler = (Vector((0.0, 0.0, 0.82)) - cam_obj.location).to_track_quat('-Z', 'Y').to_euler()
    bpy.context.collection.objects.link(cam_obj)
    scene.camera = cam_obj

    hero_path = os.path.join(OUT_DIR, "preview_hero.png")
    scene.render.filepath = hero_path
    bpy.ops.render.render(write_still=True)
    print(f"[ElectricEngine] Rendered hero preview to {hero_path}")

    # Camera 2: Rear-Left Elevated 3/4 View
    cam_obj.location = Vector((-4.95, -4.85, 4.25))
    cam_obj.rotation_euler = (Vector((0.0, 0.0, 0.78)) - cam_obj.location).to_track_quat('-Z', 'Y').to_euler()
    rear_path = os.path.join(OUT_DIR, "preview_rear.png")
    scene.render.filepath = rear_path
    bpy.ops.render.render(write_still=True)
    print(f"[ElectricEngine] Rendered rear preview to {rear_path}")


if __name__ == "__main__":
    build_electric_engine()
