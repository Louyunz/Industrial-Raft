import bpy
import bmesh
import math
import os
from mathutils import Vector, Matrix, Euler

OUT_DIR = r"C:\Users\77578\.gemini\antigravity\scratch\Industrial Raft\assets\models\ore_washer"
os.makedirs(OUT_DIR, exist_ok=True)

# =============================================================================
# Industrial Raft Standardized Dimensions (meters, direct world scale = 1.0)
#   Raft 1 Foundation = 1.50m x 1.50m
#   Industrial Ore Washer Footprint: 3x3 Foundations -> Base 4.20m (W) x 4.20m (D)
#   Unified Conveyor Interface Standard (shared across ALL machines & belts):
#     - Conveyor Channel Inner Width : 0.64m
#     - Conveyor Flange Outer Width  : 0.76m
#     - Portal Clearance Height      : 0.52m
#     - Ground-Level Belt Surface Z  : 0.65m (Unity Y = 0.65m)
#
#   Coordinate System (VisualRoot = Identity in Unity):
#     Blender (bx, by, bz) -> Unity (-bx, bz, -by)
#     Front = -Y (Blender) -> +Z (Unity)
#     Back  = +Y (Blender) -> -Z (Unity)
#     Player-Left  (Conveyor Outlet Portal) = -X (Blender) -> +X (Unity)
#     Player-Right (Conveyor Inlet Chute)   = +X (Blender) -> -X (Unity)
# =============================================================================
CONVEYOR_INNER_W = 0.64
CONVEYOR_OUTER_W = 0.76
CONVEYOR_CLEAR_H = 0.52
CONVEYOR_SURFACE_Z = 0.65


def clear_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def make_mat(name, color, metallic=0.2, roughness=0.5, emission=None, emission_strength=0.0):
    mat = bpy.data.materials.get(name)
    if mat is None:
        mat = bpy.data.materials.new(name=name)
        mat.use_nodes = True
        bsdf = mat.node_tree.nodes.get("Principled BSDF")
        if bsdf:
            bsdf.inputs["Base Color"].default_value = (*color, 1.0)
            bsdf.inputs["Metallic"].default_value = metallic
            bsdf.inputs["Roughness"].default_value = roughness
            if emission is not None and "Emission Color" in bsdf.inputs:
                bsdf.inputs["Emission Color"].default_value = (*emission, 1.0)
                bsdf.inputs["Emission Strength"].default_value = emission_strength
    return mat


def apply_box_uvs(mesh, scale=1.0):
    """World-scale 1m = 1 UV box projection for planar/box industrial parts."""
    uv_layer = mesh.uv_layers.active
    if uv_layer is None:
        uv_layer = mesh.uv_layers.new(name="UVMap")
    for poly in mesh.polygons:
        n = poly.normal
        ax, ay, az = abs(n.x), abs(n.y), abs(n.z)
        for loop_idx in poly.loop_indices:
            v = mesh.vertices[mesh.loops[loop_idx].vertex_index].co
            if az >= ax and az >= ay:
                uv_layer.data[loop_idx].uv = (v.x * scale, v.y * scale)
            elif ax >= ay and ax >= az:
                uv_layer.data[loop_idx].uv = (v.y * scale, v.z * scale)
            else:
                uv_layer.data[loop_idx].uv = (v.x * scale, v.z * scale)


def apply_cylindrical_uvs(mesh, cx, cy, r_inner, r_outer, tiles_around=4.0, z_scale=1.0, axis='Z', cz=0.0):
    """Seamless polar/cylindrical UVs for vertical (Z) or horizontal (X) drums/tanks."""
    uv_layer = mesh.uv_layers.active
    if uv_layer is None:
        uv_layer = mesh.uv_layers.new(name="UVMap")
    r_span = max(0.05, r_outer - r_inner)
    two_pi = 2.0 * math.pi

    for poly in mesh.polygons:
        n = poly.normal
        loops = list(poly.loop_indices)
        verts = [mesh.vertices[mesh.loops[li].vertex_index].co for li in loops]
        angs = []
        ang0 = None
        for v in verts:
            if axis == 'Z':
                a = math.atan2(v.y - cy, v.x - cx)
            else:
                a = math.atan2(v.z - cz, v.y - cy)
            if ang0 is None:
                ang0 = a
            else:
                while a - ang0 > math.pi:
                    a -= two_pi
                while a - ang0 < -math.pi:
                    a += two_pi
            angs.append(a)

        cap_dot = abs(n.z) if axis == 'Z' else abs(n.x)
        if cap_dot > 0.72:
            for li, v, a in zip(loops, verts, angs):
                r = math.hypot(v.x - cx, v.y - cy) if axis == 'Z' else math.hypot(v.y - cy, v.z - cz)
                u = (a / two_pi) * tiles_around
                vv = ((r - r_inner) / r_span) * 0.35
                uv_layer.data[li].uv = (u, vv)
        else:
            for li, v, a in zip(loops, verts, angs):
                u = (a / two_pi) * tiles_around
                coord = v.z if axis == 'Z' else v.x
                uv_layer.data[li].uv = (u, coord * z_scale)


def create_decal_plate(name, center, width, height, thickness, rot_euler, mat):
    """Thin slightly-crooked riveted metal warning plaque with exact 0..1 UVs on front face."""
    bm = bmesh.new()
    hw, hh, ht = width * 0.5, height * 0.5, thickness * 0.5
    v_f0 = bm.verts.new((-hw, -ht, -hh))
    v_f1 = bm.verts.new(( hw, -ht, -hh))
    v_f2 = bm.verts.new(( hw, -ht,  hh))
    v_f3 = bm.verts.new((-hw, -ht,  hh))
    v_b0 = bm.verts.new((-hw,  ht, -hh))
    v_b1 = bm.verts.new(( hw,  ht, -hh))
    v_b2 = bm.verts.new(( hw,  ht,  hh))
    v_b3 = bm.verts.new((-hw,  ht,  hh))

    f_front = bm.faces.new((v_f0, v_f1, v_f2, v_f3))
    bm.faces.new((v_b1, v_b0, v_b3, v_b2))
    bm.faces.new((v_f0, v_b0, v_b1, v_f1))
    bm.faces.new((v_f2, v_b2, v_b3, v_f3))
    bm.faces.new((v_f1, v_b1, v_b2, v_f2))
    bm.faces.new((v_b0, v_f0, v_f3, v_b3))

    uv_layer = bm.loops.layers.uv.new("UVMap")
    # ObjMeshLoader flips X, so U=1 on -hw and U=0 on +hw keeps decals un-mirrored in Unity!
    front_uvs = [(1.0, 0.0), (0.0, 0.0), (0.0, 1.0), (1.0, 1.0)]
    for face in bm.faces:
        if face == f_front:
            for loop, uv in zip(face.loops, front_uvs):
                loop[uv_layer].uv = uv
        else:
            for loop in face.loops:
                loop[uv_layer].uv = (0.02, 0.02)

    xf = Matrix.Translation(Vector(center)) @ Euler(rot_euler, 'XYZ').to_matrix().to_4x4()
    bmesh.ops.transform(bm, matrix=xf, verts=bm.verts)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.normal_update()

    mesh = bpy.data.meshes.new(name + "_Mesh")
    bm.to_mesh(mesh)
    bm.free()

    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.data.materials.append(mat)
    return obj


def create_mesh_obj(name, bm, mat, smooth=False, bevel_width=0.0, bevel_segments=2, uv_mode="box"):
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.normal_update()

    mesh = bpy.data.meshes.new(name + "_Mesh")
    bm.to_mesh(mesh)
    bm.free()

    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.data.materials.append(mat)

    if bevel_width > 0.0:
        mod = obj.modifiers.new("Bevel", "BEVEL")
        mod.width = bevel_width
        mod.segments = bevel_segments
        mod.limit_method = 'ANGLE'
        mod.angle_limit = math.radians(32)
        bpy.context.view_layer.objects.active = obj
        bpy.ops.object.modifier_apply(modifier="Bevel")

    if uv_mode == "box":
        apply_box_uvs(obj.data, scale=1.0)

    if smooth:
        for poly in obj.data.polygons:
            poly.use_smooth = True

    return obj


def add_box(bm, center, size, rot_euler=(0, 0, 0)):
    sx, sy, sz = size
    mat = (
        Matrix.Translation(Vector(center))
        @ Euler(rot_euler, 'XYZ').to_matrix().to_4x4()
        @ Matrix.Diagonal((sx, sy, sz, 1.0))
    )
    bmesh.ops.create_cube(bm, size=1.0, matrix=mat)


def add_cyl(bm, center, r1, r2, depth, segs=16, rot_euler=(0, 0, 0)):
    mat = Matrix.Translation(Vector(center)) @ Euler(rot_euler, 'XYZ').to_matrix().to_4x4()
    bmesh.ops.create_cone(
        bm, cap_ends=True, cap_tris=False, segments=segs,
        radius1=r1, radius2=r2, depth=depth, matrix=mat,
    )


def add_hollow_ring(bm, center, r_outer, r_inner, height, segs=28):
    cx, cy, cz = center
    z_bot, z_top = cz - height * 0.5, cz + height * 0.5
    outer_bot, outer_top, inner_bot, inner_top = [], [], [], []
    for i in range(segs):
        ang = 2.0 * math.pi * i / segs
        ca, sa = math.cos(ang), math.sin(ang)
        outer_bot.append(bm.verts.new((cx + r_outer * ca, cy + r_outer * sa, z_bot)))
        outer_top.append(bm.verts.new((cx + r_outer * ca, cy + r_outer * sa, z_top)))
        inner_bot.append(bm.verts.new((cx + r_inner * ca, cy + r_inner * sa, z_bot)))
        inner_top.append(bm.verts.new((cx + r_inner * ca, cy + r_inner * sa, z_top)))
    for i in range(segs):
        j = (i + 1) % segs
        bm.faces.new((outer_bot[i], outer_bot[j], outer_top[j], outer_top[i]))
        bm.faces.new((inner_bot[j], inner_bot[i], inner_top[i], inner_top[j]))
        bm.faces.new((outer_top[i], outer_top[j], inner_top[j], inner_top[i]))
        bm.faces.new((inner_bot[i], inner_bot[j], outer_bot[j], outer_bot[i]))


def add_arc_ring(bm, center, r_outer, r_inner, z_min, z_max, start_deg, end_deg, segs=16):
    """Closed manifold hollow cylindrical arc from start_deg to end_deg."""
    cx, cy = center[0], center[1]
    start_ang = math.radians(start_deg)
    end_ang = math.radians(end_deg)
    outer_bot, outer_top, inner_bot, inner_top = [], [], [], []
    for i in range(segs + 1):
        ang = start_ang + (end_ang - start_ang) * (i / segs)
        ca, sa = math.cos(ang), math.sin(ang)
        outer_bot.append(bm.verts.new((cx + r_outer * ca, cy + r_outer * sa, z_min)))
        outer_top.append(bm.verts.new((cx + r_outer * ca, cy + r_outer * sa, z_max)))
        inner_bot.append(bm.verts.new((cx + r_inner * ca, cy + r_inner * sa, z_min)))
        inner_top.append(bm.verts.new((cx + r_inner * ca, cy + r_inner * sa, z_max)))
    for i in range(segs):
        j = i + 1
        bm.faces.new((outer_bot[i], outer_bot[j], outer_top[j], outer_top[i]))
        bm.faces.new((inner_bot[j], inner_bot[i], inner_top[i], inner_top[j]))
        bm.faces.new((outer_top[i], outer_top[j], inner_top[j], inner_top[i]))
        bm.faces.new((inner_bot[i], inner_bot[j], outer_bot[j], outer_bot[i]))
    bm.faces.new((inner_bot[0], outer_bot[0], outer_top[0], inner_top[0]))
    bm.faces.new((outer_bot[-1], inner_bot[-1], inner_top[-1], outer_top[-1]))


def add_pipe_segment(bm, p0, p1, radius, segs=12):
    v0, v1 = Vector(p0), Vector(p1)
    diff = v1 - v0
    length = diff.length
    if length < 1e-4:
        return
    mid = (v0 + v1) * 0.5
    quat = Vector((0, 0, 1)).rotation_difference(diff.normalized())
    mat = Matrix.Translation(mid) @ quat.to_matrix().to_4x4()
    bmesh.ops.create_cone(
        bm, cap_ends=True, cap_tris=False, segments=segs,
        radius1=radius, radius2=radius, depth=length, matrix=mat,
    )


def add_hollow_duct_x(bm, x_min, x_max, cy, z_floor, inner_w, clear_h, wall_t):
    """4-sided hollow horizontal conveyor duct along X axis with open portals at both ends."""
    length = x_max - x_min
    cx = (x_min + x_max) * 0.5
    # Bottom deck (top surface at z_floor)
    add_box(bm, (cx, cy, z_floor - wall_t * 0.5), (length, inner_w + wall_t * 2.0, wall_t))
    # Top roof (bottom surface at z_floor + clear_h)
    add_box(bm, (cx, cy, z_floor + clear_h + wall_t * 0.5), (length, inner_w + wall_t * 2.0, wall_t))
    # Side walls (between floor and roof, no overlap with top/bottom)
    side_z = z_floor + clear_h * 0.5
    add_box(bm, (cx, cy - inner_w * 0.5 - wall_t * 0.5, side_z), (length, wall_t, clear_h))
    add_box(bm, (cx, cy + inner_w * 0.5 + wall_t * 0.5, side_z), (length, wall_t, clear_h))


def build_ore_washer():
    clear_scene()

    # Materials (names mapped 1-to-1 to ProceduralAssetFactory weathered materials in Unity)
    mat_iron = make_mat("Mat_CastIron", (0.20, 0.22, 0.25), metallic=0.72, roughness=0.58)
    mat_steel = make_mat("Mat_WeatheredSteel", (0.42, 0.46, 0.50), metallic=0.75, roughness=0.45)
    mat_teal = make_mat("Mat_TealHull", (0.14, 0.36, 0.42), metallic=0.42, roughness=0.52)
    mat_stainless = make_mat("Mat_StainlessDrum", (0.76, 0.80, 0.85), metallic=0.88, roughness=0.28)
    mat_wood = make_mat("Mat_WoodTrim", (0.46, 0.31, 0.19), metallic=0.05, roughness=0.80)
    mat_copper = make_mat("Mat_CopperCoil", (0.84, 0.46, 0.20), metallic=0.86, roughness=0.34)
    mat_brass = make_mat("Mat_Brass", (0.80, 0.62, 0.24), metallic=0.82, roughness=0.36)
    mat_ceramic = make_mat("Mat_Ceramic", (0.86, 0.84, 0.78), metallic=0.05, roughness=0.28)
    mat_hazard = make_mat("Mat_HazardYellow", (0.90, 0.68, 0.14), metallic=0.15, roughness=0.55)
    mat_dark = make_mat("Mat_DarkPanel", (0.13, 0.14, 0.16), metallic=0.42, roughness=0.58)
    mat_warn_hv = make_mat("Mat_WarningHV", (0.92, 0.74, 0.14), metallic=0.2, roughness=0.5)
    mat_warn_hot = make_mat("Mat_WarningHot", (0.90, 0.58, 0.12), metallic=0.2, roughness=0.5)
    mat_slurry_mix = make_mat("Mat_MixSlurry", (0.14, 0.44, 0.50), metallic=0.10, roughness=0.22)
    mat_slurry_stream = make_mat("Mat_SlurryStream", (0.18, 0.58, 0.64), metallic=0.10, roughness=0.18,
                                 emission=(0.14, 0.55, 0.65), emission_strength=1.2)
    mat_basin_fill = make_mat("Mat_BasinSlurryFill", (0.20, 0.34, 0.38), metallic=0.14, roughness=0.26)
    mat_led = make_mat("Mat_StatusLed", (0.45, 0.14, 0.14), metallic=0.05, roughness=0.2,
                       emission=(0.8, 0.2, 0.2), emission_strength=0.6)
    mat_bar = make_mat("Mat_ProgressBar", (0.14, 0.16, 0.20), metallic=0.1, roughness=0.3)
    mat_red = make_mat("Mat_RedTerminal", (0.86, 0.18, 0.15), metallic=0.38, roughness=0.38)
    mat_blue = make_mat("Mat_BlueTerminal", (0.16, 0.44, 0.88), metallic=0.38, roughness=0.38)

    # =========================================================================
    # 1. 3x3 Heavy Stepped Base Skid Platform (4.20m x 4.20m) & Raft Wood Deck
    # =========================================================================
    bm_base = bmesh.new()
    # Lower cast-iron skid (Z: 0.00 .. 0.24)
    add_box(bm_base, (0.0, 0.0, 0.12), (4.20, 4.20, 0.24))
    # Perimeter steel channel bumpers (inset vertically Z: 0.03 .. 0.21, protruding 20mm outside)
    for sy in (-2.11, 2.11):
        add_box(bm_base, (0.0, sy, 0.12), (4.06, 0.04, 0.16))
    for sx in (-2.11, 2.11):
        add_box(bm_base, (sx, 0.0, 0.12), (0.04, 4.06, 0.16))
    # 4 corner lifting lugs / tie-down brackets
    for sx in (-2.04, 2.04):
        for sy in (-2.04, 2.04):
            add_box(bm_base, (sx, sy, 0.27), (0.18, 0.18, 0.06))
    # Front waterproof electrical junction box housing (front face at by = -2.18)
    add_box(bm_base, (0.0, -2.11, 0.22), (0.56, 0.14, 0.24))
    create_mesh_obj("Washer_BaseSkid", bm_base, mat_iron, smooth=False, bevel_width=0.008)

    # Upper stepped steel deck plate (4.10m x 4.10m, Z: 0.24 .. 0.34 -> 50mm inset from lower skid)
    bm_deck = bmesh.new()
    add_box(bm_deck, (0.0, 0.0, 0.29), (4.10, 4.10, 0.10))
    create_mesh_obj("Washer_DeckPlate", bm_deck, mat_steel, smooth=False, bevel_width=0.006)

    # Raft-style weathered wood walkway planks on front-center & front-right operator zone (Z: 0.34 .. 0.375)
    bm_wood = bmesh.new()
    for p in range(4):
        py = -1.62 - p * 0.115
        add_box(bm_wood, (0.20, py, 0.3575), (2.96, 0.098, 0.035))
    # Side operator timber curb along right front
    for p in range(3):
        px = 1.72 + p * 0.115
        add_box(bm_wood, (px, -1.15, 0.3575), (0.098, 1.48, 0.035))
    create_mesh_obj("Washer_WoodWalkway", bm_wood, mat_wood, smooth=False, bevel_width=0.003)

    # Hazard stripe trim bars along front edge (stepped 10mm above skid, Z: 0.245 .. 0.325)
    bm_haz = bmesh.new()
    add_box(bm_haz, (-1.18, -2.065, 0.285), (1.42, 0.03, 0.08))
    add_box(bm_haz, ( 1.18, -2.065, 0.285), (1.42, 0.03, 0.08))
    create_mesh_obj("Washer_HazardTrim", bm_haz, mat_hazard, smooth=False)

    # =========================================================================
    # 2. Stage 1: Right-Side Inlet Chute + Conditioning & Slurry Mixing Tank
    #    Tank center: (bx = +1.12, by = -0.20), r_out = 0.66, r_in = 0.57, Z: 0.34 .. 1.56
    #    Right Inlet Portal: bx = +2.10, by = -0.20, z_floor = 0.65 (CONVEYOR_SURFACE_Z)
    # =========================================================================
    mix_cx, mix_cy = 1.12, -0.20
    mix_ro, mix_ri = 0.66, 0.57

    # 2A. Conditioning Tank Cylindrical Wall with REAL manifold inlet opening at 0 deg (+/- 29 deg), Z: 0.65..1.17
    bm_mix_tank = bmesh.new()
    # Bottom floor disk (stepped 10mm inside r_out so zero Z-fighting with wall)
    add_cyl(bm_mix_tank, (mix_cx, mix_cy, 0.38), 0.645, 0.645, 0.08, segs=32)
    # Lower full ring: Z 0.42 .. 0.65
    add_hollow_ring(bm_mix_tank, (mix_cx, mix_cy, 0.535), mix_ro, mix_ri, 0.23, segs=32)
    # Middle arc ring with REAL open portal facing +X (0 deg +/- 29 deg): Z 0.65 .. 1.17
    add_arc_ring(bm_mix_tank, (mix_cx, mix_cy), mix_ro, mix_ri, 0.65, 1.17, 29.0, 331.0, segs=28)
    # Upper full ring: Z 1.17 .. 1.56
    add_hollow_ring(bm_mix_tank, (mix_cx, mix_cy, 1.365), mix_ro, mix_ri, 0.39, segs=32)
    obj_mix_tank = create_mesh_obj("Washer_ConditioningTank", bm_mix_tank, mat_teal, smooth=True, uv_mode="none")
    apply_cylindrical_uvs(obj_mix_tank.data, mix_cx, mix_cy, mix_ri, mix_ro, tiles_around=4.0, z_scale=0.85, axis='Z')

    # 2B. Tank hoops, top bridge, gearbox motor & 4-sided hollow Right Conveyor Inlet Chute
    bm_inlet = bmesh.new()
    # 2 reinforcing hoops (distinct Z bands, inner radius 0.662 clears outer tank wall cleanly)
    add_hollow_ring(bm_inlet, (mix_cx, mix_cy, 0.52), 0.695, 0.658, 0.075, segs=32)
    add_hollow_ring(bm_inlet, (mix_cx, mix_cy, 1.38), 0.695, 0.658, 0.075, segs=32)
    # Top lip rim flange
    add_hollow_ring(bm_inlet, (mix_cx, mix_cy, 1.58), 0.705, 0.560, 0.04, segs=32)
    # Top agitator motor bridge beam spanning Y across tank rim
    add_box(bm_inlet, (mix_cx, mix_cy, 1.64), (0.24, 1.44, 0.08))
    # Gearbox & finned vertical drive motor above bridge
    add_cyl(bm_inlet, (mix_cx, mix_cy, 1.78), 0.14, 0.12, 0.20, segs=16)
    add_cyl(bm_inlet, (mix_cx, mix_cy, 2.02), 0.15, 0.15, 0.28, segs=16)
    for f in range(8):
        ang = f * (math.pi / 4.0)
        fx = mix_cx + 0.155 * math.cos(ang)
        fy = mix_cy + 0.155 * math.sin(ang)
        add_box(bm_inlet, (fx, fy, 2.02), (0.025, 0.018, 0.24), rot_euler=(0, 0, ang))
    # Standardized 4-sided hollow Right Conveyor Inlet Chute (bx: 1.71 .. 2.10, inner W=0.64, clear H=0.52, z_floor=0.65)
    add_hollow_duct_x(bm_inlet, 1.71, 2.10, mix_cy, CONVEYOR_SURFACE_Z, CONVEYOR_INNER_W, CONVEYOR_CLEAR_H, 0.06)
    # Outer portal flange frame at bx = 2.07 .. 2.13 (stepped 20mm outside duct walls)
    add_box(bm_inlet, (2.10, mix_cy, CONVEYOR_SURFACE_Z - 0.07), (0.06, CONVEYOR_OUTER_W + 0.06, 0.04))
    add_box(bm_inlet, (2.10, mix_cy, CONVEYOR_SURFACE_Z + CONVEYOR_CLEAR_H + 0.07), (0.06, CONVEYOR_OUTER_W + 0.06, 0.04))
    add_box(bm_inlet, (2.10, mix_cy - CONVEYOR_OUTER_W * 0.5 - 0.015, CONVEYOR_SURFACE_Z + CONVEYOR_CLEAR_H * 0.5),
            (0.06, 0.03, CONVEYOR_CLEAR_H + 0.10))
    add_box(bm_inlet, (2.10, mix_cy + CONVEYOR_OUTER_W * 0.5 + 0.015, CONVEYOR_SURFACE_Z + CONVEYOR_CLEAR_H * 0.5),
            (0.06, 0.03, CONVEYOR_CLEAR_H + 0.10))
    # Support legs under inlet chute (Z: 0.34 .. 0.59)
    for ly in (mix_cy - 0.30, mix_cy + 0.30):
        add_box(bm_inlet, (1.96, ly, 0.465), (0.10, 0.08, 0.25))
    create_mesh_obj("Washer_InletAndMotor", bm_inlet, mat_steel, smooth=False, bevel_width=0.005)

    # 2C. Animated Agitator Impeller (separate mesh for Unity rotation pivot at (mix_cx, mix_cy, 1.60))
    bm_agit = bmesh.new()
    add_cyl(bm_agit, (mix_cx, mix_cy, 1.08), 0.042, 0.042, 1.14, segs=12)
    for bz_tier in (0.72, 1.06):
        add_cyl(bm_agit, (mix_cx, mix_cy, bz_tier), 0.085, 0.085, 0.10, segs=12)
        for b in range(4):
            ang = b * (math.pi * 0.5) + (0.4 if bz_tier > 0.9 else 0.0)
            bx_b = mix_cx + 0.25 * math.cos(ang)
            by_b = mix_cy + 0.25 * math.sin(ang)
            add_box(bm_agit, (bx_b, by_b, bz_tier), (0.36, 0.024, 0.11), rot_euler=(math.radians(24), 0, ang))
    create_mesh_obj("Washer_Agitator", bm_agit, mat_stainless, smooth=False, bevel_width=0.003)

    # 2D. Swirling Slurry Liquid Disk inside Conditioning Tank
    bm_mix_liq = bmesh.new()
    add_cyl(bm_mix_liq, (mix_cx, mix_cy, 0.80), 0.552, 0.552, 0.64, segs=28)
    create_mesh_obj("Washer_MixSlurry", bm_mix_liq, mat_slurry_mix, smooth=True)

    # =========================================================================
    # 3. Rear-Right Seawater Centrifugal Pump, Pressure Filter & Slurry Piping
    # =========================================================================
    bm_pump = bmesh.new()
    # Pump skid plinth (Z: 0.34 .. 0.44)
    add_box(bm_pump, (1.16, 1.38, 0.39), (1.36, 0.86, 0.10))
    # Centrifugal pump volute + finned drive motor
    add_cyl(bm_pump, (1.50, 1.42, 0.66), 0.19, 0.19, 0.38, segs=18, rot_euler=(0, math.pi * 0.5, 0))
    add_cyl(bm_pump, (1.16, 1.42, 0.66), 0.23, 0.23, 0.14, segs=18, rot_euler=(0, math.pi * 0.5, 0))
    for r in range(6):
        rx = 1.36 + r * 0.056
        add_cyl(bm_pump, (rx, 1.42, 0.66), 0.215, 0.215, 0.018, segs=18, rot_euler=(0, math.pi * 0.5, 0))
    # Vertical seawater pressure filter vessel (bx = 0.72, by = 1.42, Z: 0.44 .. 1.56)
    add_cyl(bm_pump, (0.72, 1.42, 0.96), 0.27, 0.27, 1.04, segs=24)
    add_cyl(bm_pump, (0.72, 1.42, 1.52), 0.27, 0.16, 0.10, segs=24)
    add_cyl(bm_pump, (0.72, 1.42, 1.60), 0.16, 0.16, 0.06, segs=18)
    # Pump -> Filter connecting pipe
    add_pipe_segment(bm_pump, (1.16, 1.42, 0.84), (0.72, 1.42, 0.84), 0.055, segs=12)
    # Seawater Branch A: Filter -> Conditioning Tank top spray
    add_pipe_segment(bm_pump, (0.72, 1.42, 1.62), (0.72, 1.42, 1.84), 0.048, segs=12)
    add_pipe_segment(bm_pump, (0.72, 1.42, 1.84), (1.12, 0.36, 1.84), 0.048, segs=12)
    add_pipe_segment(bm_pump, (1.12, 0.36, 1.84), (1.12, 0.36, 1.42), 0.048, segs=12)
    # Seawater Branch B: Filter -> Overhead Magnetic Drum Spray Bar (clears gantry & tank cleanly)
    add_pipe_segment(bm_pump, (0.72, 1.42, 1.84), (0.72, 1.42, 2.54), 0.045, segs=12)
    add_pipe_segment(bm_pump, (0.72, 1.42, 2.54), (0.72, 0.18, 2.54), 0.045, segs=12)
    add_pipe_segment(bm_pump, (0.72, 0.18, 2.54), (-0.92, 0.18, 2.54), 0.048, segs=12)
    # Slurry Transfer Pipe: Conditioning Tank back-bottom -> Upper Feed Distribution Box
    add_pipe_segment(bm_pump, (0.78, 0.38, 0.68), (0.78, 0.96, 0.68), 0.072, segs=14)
    add_pipe_segment(bm_pump, (0.78, 0.96, 0.68), (0.38, 1.18, 2.34), 0.072, segs=14)
    add_pipe_segment(bm_pump, (0.38, 1.18, 2.34), (0.38, 0.88, 2.34), 0.072, segs=14)
    # Pipe flange collars
    for fp in ((0.78, 0.96, 0.68), (0.58, 1.07, 1.51), (0.38, 1.18, 2.34)):
        add_cyl(bm_pump, fp, 0.105, 0.105, 0.045, segs=14)
    create_mesh_obj("Washer_PumpAndPiping", bm_pump, mat_steel, smooth=True)

    # Brass valve stems, pressure gauge bezel & 5 overhead spray nozzles
    bm_brass = bmesh.new()
    # Pressure gauge on filter vessel
    add_cyl(bm_brass, (0.72, 1.12, 1.28), 0.075, 0.075, 0.04, segs=16, rot_euler=(math.pi * 0.5, 0, 0))
    add_pipe_segment(bm_brass, (0.72, 1.15, 1.28), (0.72, 1.26, 1.28), 0.022, segs=10)
    # 5 downward brass spray nozzles along overhead spray bar (by = 0.18, bz = 2.54 -> 2.43)
    for n in range(5):
        nx = -0.70 + n * 0.30
        add_cyl(bm_brass, (nx, 0.18, 2.46), 0.024, 0.036, 0.10, segs=10)
    # Front concentrate scraper brass wear-strip
    add_box(bm_brass, (-0.10, -0.22, 1.72), (1.38, 0.04, 0.07), rot_euler=(math.radians(32), 0, 0))
    create_mesh_obj("Washer_BrassFittings", bm_brass, mat_brass, smooth=False)

    # Red valve handwheel on seawater pump outlet + gauge dial face
    bm_valve_red = bmesh.new()
    add_cyl(bm_valve_red, (0.94, 1.26, 0.84), 0.11, 0.11, 0.025, segs=16, rot_euler=(math.pi * 0.5, 0, 0))
    add_box(bm_valve_red, (0.94, 1.26, 0.84), (0.20, 0.02, 0.025))
    add_box(bm_valve_red, (0.94, 1.26, 0.84), (0.025, 0.02, 0.20))
    create_mesh_obj("Washer_ValveWheel", bm_valve_red, mat_red, smooth=True)

    # =========================================================================
    # 4. Stage 2: Elevated Wet Drum Magnetic Separator (center: bx=-0.10, by=+0.32, bz=1.88)
    # =========================================================================
    drum_cx, drum_cy, drum_cz = -0.10, 0.32, 1.88

    # 4A. Heavy Steel Gantry Frame & Bearing Pedestals
    bm_gantry = bmesh.new()
    # 4 vertical H-columns (Z: 0.34 .. 2.74)
    col_xs = (-1.06, 0.86)
    col_ys = (-0.18, 0.88)
    for cx in col_xs:
        for cy in col_ys:
            add_box(bm_gantry, (cx, cy, 1.54), (0.14, 0.14, 2.40))
            # Base mounting footplate (stepped 10mm above deck)
            add_box(bm_gantry, (cx, cy, 0.37), (0.24, 0.24, 0.06))
    # Side horizontal bearing beams supporting the magnetic drum at Z = 1.76
    for cx in col_xs:
        add_box(bm_gantry, (cx, 0.35, 1.72), (0.16, 1.24, 0.14))
        # Pillow block bearing housings at (cx, drum_cy, drum_cz)
        add_box(bm_gantry, (cx, drum_cy, drum_cz), (0.18, 0.28, 0.24))
    # Top longitudinal & cross gantry beams (Z = 2.74)
    for cy in col_ys:
        add_box(bm_gantry, (drum_cx, cy, 2.74), (2.10, 0.12, 0.12))
    for cx in col_xs:
        add_box(bm_gantry, (cx, 0.35, 2.74), (0.12, 1.18, 0.12))
    # Lower structural tie beams under separation tank (Z = 1.00)
    for cy in col_ys:
        add_box(bm_gantry, (drum_cx, cy, 1.00), (1.96, 0.10, 0.12))
    create_mesh_obj("Washer_GantryFrame", bm_gantry, mat_iron, smooth=False, bevel_width=0.006)

    # 4B. Semi-Countercurrent Wet Separation Tank, Upper Feed Box & Concentrate/Tailings Launders
    bm_sep_tank = bmesh.new()
    # Separation tank bottom & side walls (open top for magnetic drum!)
    # Floor (Z: 1.06 .. 1.14)
    add_box(bm_sep_tank, (drum_cx, 0.34, 1.10), (1.76, 1.24, 0.08))
    # Left & right end walls (bx = -0.95 / +0.75, Z: 1.14 .. 1.66)
    add_box(bm_sep_tank, (-0.95, 0.34, 1.40), (0.06, 1.24, 0.52))
    add_box(bm_sep_tank, ( 0.75, 0.34, 1.40), (0.06, 1.24, 0.52))
    # Front weir wall (by = -0.25, lower lip for concentrate discharge)
    add_box(bm_sep_tank, (drum_cx, -0.25, 1.34), (1.64, 0.06, 0.40))
    # Back weir wall (by = +0.93, with center tailings discharge notch)
    add_box(bm_sep_tank, (-0.64, 0.93, 1.38), (0.56, 0.06, 0.48))
    add_box(bm_sep_tank, ( 0.44, 0.93, 1.38), (0.56, 0.06, 0.48))
    add_box(bm_sep_tank, (drum_cx, 0.93, 1.24), (0.52, 0.06, 0.20))
    # Upper Feed Distribution Box behind top of drum (bx: -0.78 .. +0.58, by = +0.86, bz = 2.24)
    add_box(bm_sep_tank, (drum_cx, 0.86, 2.24), (1.36, 0.28, 0.26))
    # Front Inclined Concentrate Launder Chute (3-sided open U-channel from drum front down to front Dewatering Basin!)
    # Tilted at 42 deg around X, centered at (drum_cx, -0.54, 1.34)
    launder_rot = (math.radians(-42), 0, 0)
    add_box(bm_sep_tank, (drum_cx, -0.54, 1.31), (1.02, 0.86, 0.05), rot_euler=launder_rot)
    add_box(bm_sep_tank, (drum_cx - 0.50, -0.54, 1.39), (0.05, 0.86, 0.18), rot_euler=launder_rot)
    add_box(bm_sep_tank, (drum_cx + 0.50, -0.54, 1.39), (0.05, 0.86, 0.18), rot_euler=launder_rot)
    create_mesh_obj("Washer_SeparationTrough", bm_sep_tank, mat_teal, smooth=False, bevel_width=0.006)

    # 4C. Animated Horizontal Wet Magnetic Drum (separate mesh for rotation around X at (drum_cx, drum_cy, drum_cz))
    bm_drum = bmesh.new()
    # Main stainless drum cylinder along X (length 1.48m, radius 0.49m)
    add_cyl(bm_drum, (drum_cx, drum_cy, drum_cz), 0.49, 0.49, 1.48, segs=32, rot_euler=(0, math.pi * 0.5, 0))
    # Central steel drive shaft extending into pillow block bearings
    add_cyl(bm_drum, (drum_cx, drum_cy, drum_cz), 0.075, 0.075, 2.18, segs=16, rot_euler=(0, math.pi * 0.5, 0))
    # 8 raised axial magnetic pole ribs around drum circumference (gives unmistakable rotation feedback!)
    for r in range(8):
        ang = r * (math.pi * 0.25)
        ry = drum_cy + 0.495 * math.cos(ang)
        rz = drum_cz + 0.495 * math.sin(ang)
        add_box(bm_drum, (drum_cx, ry, rz), (1.42, 0.036, 0.048), rot_euler=(ang, 0, 0))
    # End retaining flanges
    add_cyl(bm_drum, (drum_cx - 0.72, drum_cy, drum_cz), 0.525, 0.525, 0.04, segs=32, rot_euler=(0, math.pi * 0.5, 0))
    add_cyl(bm_drum, (drum_cx + 0.72, drum_cy, drum_cz), 0.525, 0.525, 0.04, segs=32, rot_euler=(0, math.pi * 0.5, 0))
    obj_drum = create_mesh_obj("Washer_MagneticDrum", bm_drum, mat_stainless, smooth=True, uv_mode="none")
    apply_cylindrical_uvs(obj_drum.data, drum_cx, drum_cy, 0.08, 0.52, tiles_around=4.0, z_scale=0.9, axis='X', cz=drum_cz)

    # 4D. Twin Heavy Copper Electromagnetic Excitation Coils flanking the drum
    bm_coils = bmesh.new()
    for sx in (drum_cx - 0.82, drum_cx + 0.82):
        add_cyl(bm_coils, (sx, drum_cy, drum_cz), 0.42, 0.42, 0.14, segs=24, rot_euler=(0, math.pi * 0.5, 0))
        # Copper busbar lead running up to top gantry crossbeam
        add_box(bm_coils, (sx, drum_cy + 0.34, 2.34), (0.045, 0.035, 0.72))
    # Top copper collector bar linking both coils
    add_box(bm_coils, (drum_cx, drum_cy + 0.34, 2.66), (1.68, 0.04, 0.04))
    create_mesh_obj("Washer_MagnetCoils", bm_coils, mat_copper, smooth=True)

    # 4E. Animated Concentrate Flow Ribbon down the Front Inclined Launder (hidden when idle)
    bm_stream = bmesh.new()
    add_box(bm_stream, (drum_cx, -0.54, 1.36), (0.84, 0.82, 0.045), rot_euler=launder_rot)
    # Vertical waterfall lip dropping into the Front Dewatering Basin (by = -0.84, Z: 0.84 .. 1.08)
    add_box(bm_stream, (drum_cx, -0.84, 0.96), (0.78, 0.06, 0.28))
    create_mesh_obj("Washer_SlurryStream", bm_stream, mat_slurry_stream, smooth=False)

    # =========================================================================
    # 5. Rear-Left Tailings Hydrocyclone & Clarifier Tank (bx = -1.48, by = +1.36)
    # =========================================================================
    clar_cx, clar_cy = -1.48, 1.36
    bm_clar = bmesh.new()
    # Cylindrical upper clarifier tank (Z: 0.72 .. 1.62, r_out=0.50, r_in=0.44)
    add_hollow_ring(bm_clar, (clar_cx, clar_cy, 1.17), 0.50, 0.44, 0.90, segs=28)
    # Conical settling bottom (Z: 0.46 .. 0.72)
    add_cyl(bm_clar, (clar_cx, clar_cy, 0.59), 0.14, 0.50, 0.26, segs=28)
    # 4 steel support legs (Z: 0.34 .. 0.74)
    for l_ang in (45, 135, 225, 315):
        rad = math.radians(l_ang)
        add_box(bm_clar, (clar_cx + 0.42 * math.cos(rad), clar_cy + 0.42 * math.sin(rad), 0.54), (0.07, 0.07, 0.40))
    # Hydrocyclone cone mounted on inner-front rim of clarifier
    add_cyl(bm_clar, (-1.12, 1.10, 1.94), 0.16, 0.16, 0.26, segs=18)
    add_cyl(bm_clar, (-1.12, 1.10, 1.62), 0.05, 0.16, 0.38, segs=18)
    # Tailings launder pipe from separation tank back weir to hydrocyclone
    add_pipe_segment(bm_clar, (drum_cx, 0.96, 1.30), (-1.12, 1.10, 1.94), 0.062, segs=12)
    obj_clar = create_mesh_obj("Washer_TailingsClarifier", bm_clar, mat_teal, smooth=True, uv_mode="none")
    apply_cylindrical_uvs(obj_clar.data, clar_cx, clar_cy, 0.44, 0.50, tiles_around=3.0, z_scale=0.9, axis='Z')

    # =========================================================================
    # 6. Stage 3: Front Dewatering Basin, Reciprocating Scraper Gate &
    #    9-Roller Left Discharge Bed -> Standardized Left Conveyor Outlet Portal
    #    Line axis: by = -1.05, roller top surface = 0.65m (CONVEYOR_SURFACE_Z)
    # =========================================================================
    out_cy = -1.05

    # 6A. Dewatering Basin + Roller Conveyor Frame + Standardized Left Outlet Hood
    bm_out = bmesh.new()
    # Dewatering basin base plinth (bx: -0.58 .. +0.38, Z: 0.34 .. 0.61)
    add_box(bm_out, (-0.10, out_cy, 0.475), (0.96, 0.78, 0.27))
    # Basin front/back/right walls (left side bx = -0.58 is OPEN onto the roller bed!)
    add_box(bm_out, (-0.10, out_cy - 0.36, 0.80), (0.96, 0.06, 0.38))
    add_box(bm_out, (-0.10, out_cy + 0.36, 0.80), (0.96, 0.06, 0.38))
    add_box(bm_out, ( 0.35, out_cy, 0.80), (0.06, 0.66, 0.38))
    # Overhead guide rail frame for reciprocating scraper (bx: -0.60 .. +0.40, Z: 1.12 .. 1.20)
    for sy in (out_cy - 0.36, out_cy + 0.36):
        add_box(bm_out, ( 0.35, sy, 1.08), (0.07, 0.07, 0.20))
        add_box(bm_out, (-0.55, sy, 1.08), (0.07, 0.07, 0.20))
        add_box(bm_out, (-0.10, sy, 1.18), (1.02, 0.07, 0.07))

    # Left 9-Roller Staging Bed side rails (bx: -0.58 .. -1.86, inner W=0.64, outer W=0.76)
    for sy in (out_cy - 0.35, out_cy + 0.35):
        add_box(bm_out, (-1.22, sy, 0.63), (1.28, 0.06, 0.16))
    # Trestle support legs under roller bed (Z: 0.34 .. 0.55)
    for lx in (-0.72, -1.32, -1.92):
        for sy in (out_cy - 0.32, out_cy + 0.32):
            add_box(bm_out, (lx, sy, 0.445), (0.08, 0.07, 0.21))
    # Standardized 4-sided hollow Left Conveyor Outlet Portal (bx: -2.10 .. -1.84, inner W=0.64, clear H=0.52, z_floor=0.65)
    add_hollow_duct_x(bm_out, -2.10, -1.84, out_cy, CONVEYOR_SURFACE_Z, CONVEYOR_INNER_W, CONVEYOR_CLEAR_H, 0.06)
    # Outer portal flange frame at bx = -2.13 .. -2.07
    add_box(bm_out, (-2.10, out_cy, CONVEYOR_SURFACE_Z - 0.07), (0.06, CONVEYOR_OUTER_W + 0.06, 0.04))
    add_box(bm_out, (-2.10, out_cy, CONVEYOR_SURFACE_Z + CONVEYOR_CLEAR_H + 0.07), (0.06, CONVEYOR_OUTER_W + 0.06, 0.04))
    add_box(bm_out, (-2.10, out_cy - CONVEYOR_OUTER_W * 0.5 - 0.015, CONVEYOR_SURFACE_Z + CONVEYOR_CLEAR_H * 0.5),
            (0.06, 0.03, CONVEYOR_CLEAR_H + 0.10))
    add_box(bm_out, (-2.10, out_cy + CONVEYOR_OUTER_W * 0.5 + 0.015, CONVEYOR_SURFACE_Z + CONVEYOR_CLEAR_H * 0.5),
            (0.06, 0.03, CONVEYOR_CLEAR_H + 0.10))
    create_mesh_obj("Washer_OutputBayAndPortal", bm_out, mat_steel, smooth=False, bevel_width=0.005)

    # 6B. 9 Stainless Steel Rollers (top surface = exact 0.650m = CONVEYOR_SURFACE_Z!)
    bm_rollers = bmesh.new()
    for i in range(9):
        rx = -0.68 - i * 0.16
        add_cyl(bm_rollers, (rx, out_cy, CONVEYOR_SURFACE_Z - 0.042), 0.042, 0.042, 0.63, segs=14, rot_euler=(math.pi * 0.5, 0, 0))
    create_mesh_obj("Washer_OutputRollers", bm_rollers, mat_stainless, smooth=True)

    # 6C. Animated Dewatering Basin Slurry Fill (pivot at bottom center (-0.10, out_cy, 0.615))
    bm_fill = bmesh.new()
    add_box(bm_fill, (-0.10, out_cy, 0.765), (0.80, 0.60, 0.28))
    create_mesh_obj("Washer_BasinSlurryFill", bm_fill, mat_basin_fill, smooth=False, bevel_width=0.008)

    # 6D. Animated Reciprocating Dewatering Scraper Gate (strokes along -X in Blender / +X in Unity)
    bm_scraper = bmesh.new()
    # Pusher blade inside basin at rest position bx = +0.26
    add_box(bm_scraper, (0.26, out_cy, 0.78), (0.045, 0.58, 0.26))
    # Top carriage beam riding on the overhead guide rails at Z = 1.18
    add_box(bm_scraper, (0.26, out_cy, 1.18), (0.12, 0.80, 0.09))
    # Vertical connecting struts
    for sy in (out_cy - 0.22, out_cy + 0.22):
        add_box(bm_scraper, (0.26, sy, 1.00), (0.045, 0.045, 0.28))
    create_mesh_obj("Washer_ScraperGate", bm_scraper, mat_hazard, smooth=False, bevel_width=0.004)

    # =========================================================================
    # 7. Front-Right Detailed Control Console, Progress Bars, LED, Terminals & Decals
    # =========================================================================
    con_x, con_y = 1.32, -1.46
    bm_con = bmesh.new()
    add_box(bm_con, (con_x, con_y, 0.37), (0.48, 0.36, 0.06))
    add_box(bm_con, (con_x, con_y + 0.02, 0.64), (0.36, 0.26, 0.48))
    add_box(bm_con, (con_x, con_y - 0.01, 0.96), (0.58, 0.40, 0.26), rot_euler=(math.radians(24), 0, 0))
    add_box(bm_con, (con_x - 0.28, con_y - 0.01, 1.00), (0.04, 0.42, 0.26), rot_euler=(math.radians(24), 0, 0))
    add_box(bm_con, (con_x + 0.28, con_y - 0.01, 1.00), (0.04, 0.42, 0.26), rot_euler=(math.radians(24), 0, 0))
    create_mesh_obj("Washer_ControlCabinet", bm_con, mat_steel, smooth=False, bevel_width=0.007)

    bm_panel = bmesh.new()
    add_box(bm_panel, (con_x, con_y - 0.03, 1.08), (0.50, 0.34, 0.03), rot_euler=(math.radians(24), 0, 0))
    create_mesh_obj("Washer_ControlPanel", bm_panel, mat_dark, smooth=False, bevel_width=0.004)

    bm_dials = bmesh.new()
    for dx in (-0.13, 0.03):
        add_cyl(bm_dials, (con_x + dx, con_y + 0.04, 1.125), 0.058, 0.058, 0.024, segs=16, rot_euler=(math.radians(24), 0, 0))
    # Also white dial face on filter vessel pressure gauge
    add_cyl(bm_dials, (0.72, 1.095, 1.28), 0.062, 0.062, 0.016, segs=16, rot_euler=(math.pi * 0.5, 0, 0))
    create_mesh_obj("Washer_ConsoleDials", bm_dials, mat_ceramic, smooth=True)

    bm_con_hw = bmesh.new()
    for dx in (-0.13, 0.03):
        add_cyl(bm_con_hw, (con_x + dx, con_y + 0.04, 1.118), 0.068, 0.068, 0.024, segs=16, rot_euler=(math.radians(24), 0, 0))
    for kx in (-0.15, -0.05, 0.05):
        add_cyl(bm_con_hw, (con_x + kx, con_y - 0.09, 1.075), 0.024, 0.020, 0.040, segs=10, rot_euler=(math.radians(24), 0, 0))
    add_cyl(bm_con_hw, (con_x + 0.16, con_y - 0.06, 1.085), 0.040, 0.040, 0.025, segs=12, rot_euler=(math.radians(24), 0, 0))
    create_mesh_obj("Washer_ConsoleHardware", bm_con_hw, mat_brass, smooth=False)

    bm_con_btn = bmesh.new()
    add_cyl(bm_con_btn, (con_x + 0.16, con_y - 0.07, 1.110), 0.032, 0.026, 0.034, segs=12, rot_euler=(math.radians(24), 0, 0))
    add_cyl(bm_con_btn, (con_x + 0.16, con_y + 0.05, 1.132), 0.022, 0.022, 0.024, segs=10, rot_euler=(math.radians(24), 0, 0))
    create_mesh_obj("Washer_ConsoleButtons", bm_con_btn, mat_red, smooth=True)

    # 5 Front Progress Indicator Bars on the front face of the Dewatering Basin (by = -1.455)
    for i in range(5):
        bx_bar = 0.22 - i * 0.16
        bm_b = bmesh.new()
        add_box(bm_b, (bx_bar, -1.455, 0.78), (0.11, 0.03, 0.09))
        create_mesh_obj(f"Washer_Bar_{i}", bm_b, mat_bar, smooth=False)

    # Top Status Beacon LED
    bm_led = bmesh.new()
    add_cyl(bm_led, (drum_cx, 0.88, 2.89), 0.105, 0.095, 0.18, segs=14)
    create_mesh_obj("Washer_StatusLed", bm_led, mat_led, smooth=True)

    # Front Red (+X Blender -> -X Unity) & Blue (-X Blender -> +X Unity) Binding Posts
    bm_red = bmesh.new()
    add_cyl(bm_red, ( 0.15, -2.21, 0.24), 0.042, 0.042, 0.10, segs=12, rot_euler=(math.pi * 0.5, 0, 0))
    create_mesh_obj("Washer_RedTerminal", bm_red, mat_red, smooth=True)

    bm_blue = bmesh.new()
    add_cyl(bm_blue, (-0.15, -2.21, 0.24), 0.042, 0.042, 0.10, segs=12, rot_euler=(math.pi * 0.5, 0, 0))
    create_mesh_obj("Washer_BlueTerminal", bm_blue, mat_blue, smooth=True)

    # 3 Slightly-Crooked Riveted Metal Warning Plaques (protruding 9mm, +/-4.5 to 5.5 deg)
    create_decal_plate("Washer_Decal_HV", (con_x, con_y - 0.120, 0.64), 0.26, 0.24, 0.014,
                       (0.0, math.radians(5.0), 0.0), mat_warn_hv)
    create_decal_plate("Washer_Decal_Drum", (-0.76, -0.290, 1.35), 0.26, 0.20, 0.014,
                       (0.0, math.radians(-4.5), 0.0), mat_warn_hot)
    create_decal_plate("Washer_Decal_Outlet", (-1.97, -1.440, 0.92), 0.22, 0.22, 0.014,
                       (0.0, math.radians(5.5), 0.0), mat_warn_hv)

    # =========================================================================
    # 8. Save .blend & Export Triangulated OBJ with UVs & Normals
    # =========================================================================
    blend_path = os.path.join(OUT_DIR, "ore_washer.blend")
    bpy.ops.wm.save_as_mainfile(filepath=blend_path)

    obj_path = os.path.join(OUT_DIR, "ore_washer.obj")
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
    mesh_count = 0
    for obj in bpy.data.objects:
        if obj.type == 'MESH':
            mesh_count += 1
            obj.data.calc_loop_triangles()
            tris = len(obj.data.loop_triangles)
            total_tris += tris
            if tris >= 300:
                print(f"  [Part] {obj.name}: {len(obj.data.vertices)} verts, {len(obj.data.polygons)} polys, {tris} tris")
    print(f"[OreWasher] Exported 3x3 Wet Magnetic Separator {obj_path} (parts={mesh_count}, total triangles={total_tris})")


if __name__ == "__main__":
    build_ore_washer()
