import bpy
import bmesh
import math
import os
from mathutils import Vector, Matrix, Euler

OUT_DIR = r"C:\Users\77578\.gemini\antigravity\scratch\Industrial Raft\assets\models\electric_arc_furnace"
os.makedirs(OUT_DIR, exist_ok=True)

# =============================================================================
# Industrial Raft Standardized Dimensions (meters, direct world scale = 1.0!)
#   Raft 1 Foundation = 1.50m x 1.50m
#   Electric Arc Furnace Footprint: 3x2 Foundations -> Base 3.96m (W) x 2.64m (D)
#   Unified Conveyor Interface Standard (shared across ALL machines & belts!):
#     - Conveyor Channel Inner Width : 0.64m
#     - Conveyor Flange Outer Width  : 0.76m
#     - Portal Clearance Height      : 0.52m
#     - Ground-Level Belt Surface Z  : 0.65m (Unity Y = 0.65m)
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
    """Assign clean world-scale box-projected UVs to every loop so textures & normal maps never stretch."""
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


def apply_cylindrical_brick_uvs(mesh, cx, cy, r_inner, r_outer, tiles_around=5.0, z_scale=0.90):
    """
    Assign seamless polar/cylindrical UVs for the circular refractory brick drum:
      - Curved vertical walls: bricks wrap continuously 360 deg around the drum (zero 45-deg box-UV seam!)
      - Horizontal top/bottom rim: 1 neat radial ring of bricks encircling the furnace lip.
    """
    uv_layer = mesh.uv_layers.active
    if uv_layer is None:
        uv_layer = mesh.uv_layers.new(name="UVMap")
    r_span = max(0.05, r_outer - r_inner)
    two_pi = 2.0 * math.pi

    for poly in mesh.polygons:
        n = poly.normal
        loops = list(poly.loop_indices)
        verts = [mesh.vertices[mesh.loops[li].vertex_index].co for li in loops]
        # Compute continuous unwrapped angles per polygon so no face ever wraps across -pi/+pi
        angs = []
        ang0 = None
        for v in verts:
            a = math.atan2(v.y - cy, v.x - cx)
            if ang0 is None:
                ang0 = a
            else:
                while a - ang0 > math.pi:
                    a -= two_pi
                while a - ang0 < -math.pi:
                    a += two_pi
            angs.append(a)

        if abs(n.z) > 0.70:
            # Horizontal circular rim: radial bricks laid in a neat circle around the furnace
            for li, v, a in zip(loops, verts, angs):
                r = math.hypot(v.x - cx, v.y - cy)
                u = (a / two_pi) * tiles_around
                vv = ((r - r_inner) / r_span) * 0.25
                uv_layer.data[li].uv = (u, vv)
        else:
            ang_span = max(angs) - min(angs)
            if ang_span < 0.015:
                # Radial vertical cut face (taphole / inlet jamb)
                for li, v in zip(loops, verts):
                    r = math.hypot(v.x - cx, v.y - cy)
                    uv_layer.data[li].uv = ((r - r_inner) * 1.1, v.z * z_scale)
            else:
                # Curved inner/outer cylindrical brick wall
                for li, v, a in zip(loops, verts, angs):
                    u = (a / two_pi) * tiles_around
                    uv_layer.data[li].uv = (u, v.z * z_scale)


def create_decal_plate(name, center, width, height, thickness, rot_euler, mat):
    """Create a thin slightly-crooked riveted metal warning plaque with exact 0..1 UVs on its front face."""
    bm = bmesh.new()
    hw, hh, ht = width * 0.5, height * 0.5, thickness * 0.5
    # Local quad facing -Y (front in Blender -> +Z in Unity)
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
    # Note: ObjMeshLoader flips X, so U=1 on -hw and U=0 on +hw keeps text/icons un-mirrored in Unity!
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


def create_mesh_obj(name, bm, mat, smooth=False, bevel_width=0.0, bevel_segments=2):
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


def add_arc_ring(bm, center, r_outer, r_inner, z_min, z_max, start_deg, end_deg, segs=12):
    """Build a closed manifold hollow cylindrical arc from start_deg to end_deg."""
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


def add_crucible_wall_with_openings(bm, cx, cy, r_outer, r_inner, z_bot, z_top, segs=30):
    """
    Build manifold cylindrical crucible wall with TWO real open portals:
      1) Front taphole at -90 deg (+/- 13.5 deg), Z: 1.38 .. 1.74
      2) Right-side conveyor inlet opening at 0 deg (+/- 17 deg), Z: 1.42 .. 1.84
    """
    # Lower solid band: z_bot .. 1.38
    add_hollow_ring(bm, (cx, cy, (z_bot + 1.38) * 0.5), r_outer, r_inner, 1.38 - z_bot, segs=segs)
    # Band 1.38 .. 1.42: only front taphole (-90 +/- 13.5) is open
    add_arc_ring(bm, (cx, cy), r_outer, r_inner, 1.38, 1.42, -76.5, 256.5, segs=segs)
    # Band 1.42 .. 1.74: BOTH front taphole (-90 +/- 13.5) AND right inlet (0 +/- 17) are open
    add_arc_ring(bm, (cx, cy), r_outer, r_inner, 1.42, 1.74, -76.5, -17.0, segs=8)
    add_arc_ring(bm, (cx, cy), r_outer, r_inner, 1.42, 1.74,  17.0, 256.5, segs=22)
    # Band 1.74 .. 1.84: only right inlet (0 +/- 17) is open
    add_arc_ring(bm, (cx, cy), r_outer, r_inner, 1.74, 1.84,  17.0, 343.0, segs=segs)
    # Upper solid band: 1.84 .. z_top
    if z_top > 1.85:
        add_hollow_ring(bm, (cx, cy, (1.84 + z_top) * 0.5), r_outer, r_inner, z_top - 1.84, segs=segs)


def add_ceramic_bushing(bm_cer, bm_brass, cx, cy, z_base, height=0.38, tilt_y=0.0):
    """Realistic ribbed porcelain high-voltage transformer bushing with 4 umbrella sheds + brass stud."""
    rot = (0.0, tilt_y, 0.0)
    # Core insulator stalk
    add_cyl(bm_cer, (cx, cy, z_base + height * 0.46), 0.044, 0.034, height * 0.92, segs=14, rot_euler=rot)
    # 4 porcelain umbrella sheds
    for s in range(4):
        fz = z_base + 0.07 + s * 0.072
        r_shed = 0.076 - s * 0.005
        add_cyl(bm_cer, (cx, cy, fz), r_shed, r_shed * 0.72, 0.024, segs=14, rot_euler=rot)
    # Top brass terminal cap & clamping nut
    add_cyl(bm_brass, (cx, cy, z_base + height + 0.025), 0.036, 0.036, 0.055, segs=10, rot_euler=rot)
    add_cyl(bm_brass, (cx, cy, z_base + height + 0.075), 0.018, 0.018, 0.065, segs=8, rot_euler=rot)


def build_electric_arc_furnace():
    clear_scene()

    # =========================================================================
    # Coordinate System (VisualRoot = Identity in Unity):
    #   Blender (bx, by, bz) -> Unity (-bx, bz, -by)
    #   Front = -Y (Blender) -> +Z (Unity)
    #   Back  = +Y (Blender) -> -Z (Unity)
    #   Player-Left  (Conveyor Outlet Portal!) = -X (Blender) -> +X (Unity)
    #   Player-Right (Conveyor Inlet Chute!)   = +X (Blender) -> -X (Unity)
    #
    #   3x2 Layout (X: -1.98 .. +1.98 = 3.96m wide, Y: -1.32 .. +1.32 = 2.64m deep):
    #     - Crucible Drum Center : (bx = +0.52, by = +0.30), Outer R = 0.84m, Inner R = 0.64m
    #     - Front Casting Mold   : centered under spout at (bx = +0.56, by = -0.88), width 0.78m x depth 0.58m
    #     - Compact Guillotine Shear Cutter : straddling track at (bx = +0.06, by = -0.88)
    #     - Extended Cooling & Staging Roller Bay : bx = -0.10 down to -1.86 (length 1.76m), inner width 0.64m!
    #     - Standardized Conveyor Exit Portal     : bx = -1.94, by = -0.88, surface Z = 0.65m, inner W = 0.64m, clear H = 0.52m
    #     - Standardized Conveyor Inlet Chute     : bx = +1.94, by = +0.30, center Z = 1.78m, inner W = 0.64m, clear H = 0.52m
    #     - Realistic 3-Phase Oil-Immersed Furnace Transformer : rear-left deck (bx = -1.16, by = +0.46)
    # =========================================================================

    mat_iron      = make_mat("Mat_CastIron",       (0.20, 0.22, 0.25), metallic=0.72, roughness=0.50)
    mat_steel     = make_mat("Mat_WeatheredSteel", (0.36, 0.39, 0.43), metallic=0.75, roughness=0.45)
    mat_tx_paint  = make_mat("Mat_TransformerBody",(0.24, 0.30, 0.34), metallic=0.55, roughness=0.48)
    mat_brick     = make_mat("Mat_RefractoryBrick",(0.52, 0.45, 0.38), metallic=0.05, roughness=0.84)
    mat_lining    = make_mat("Mat_FurnaceLining",  (0.13, 0.11, 0.11), metallic=0.10, roughness=0.88)
    mat_wood      = make_mat("Mat_WoodTrim",       (0.45, 0.30, 0.18), metallic=0.04, roughness=0.78)
    mat_copper    = make_mat("Mat_CopperBusbar",   (0.84, 0.46, 0.20), metallic=0.88, roughness=0.28)
    mat_brass     = make_mat("Mat_Brass",          (0.80, 0.62, 0.24), metallic=0.85, roughness=0.32)
    mat_graphite  = make_mat("Mat_Graphite",       (0.16, 0.17, 0.20), metallic=0.42, roughness=0.42)
    mat_ceramic   = make_mat("Mat_Ceramic",        (0.86, 0.84, 0.78), metallic=0.05, roughness=0.28)
    mat_hazard    = make_mat("Mat_HazardYellow",   (0.92, 0.68, 0.14), metallic=0.12, roughness=0.48)
    mat_dark      = make_mat("Mat_DarkPanel",      (0.11, 0.12, 0.14), metallic=0.45, roughness=0.52)
    mat_blade     = make_mat("Mat_CutterBlade",    (0.72, 0.76, 0.82), metallic=0.90, roughness=0.22)
    mat_molten    = make_mat("Mat_MoltenPool",     (1.00, 0.42, 0.06), metallic=0.05, roughness=0.25,
                             emission=(1.00, 0.42, 0.06), emission_strength=2.2)
    mat_stream    = make_mat("Mat_MoltenStream",   (1.00, 0.58, 0.12), metallic=0.05, roughness=0.20,
                             emission=(1.00, 0.58, 0.12), emission_strength=3.0)
    mat_mold_fill = make_mat("Mat_MoldMoltenFill", (1.00, 0.46, 0.08), metallic=0.10, roughness=0.28,
                             emission=(1.00, 0.46, 0.08), emission_strength=2.4)
    mat_led       = make_mat("Mat_StatusLed",      (0.20, 0.90, 0.55), metallic=0.05, roughness=0.20)
    mat_bar       = make_mat("Mat_ProgressBar",    (0.16, 0.75, 0.92), metallic=0.05, roughness=0.25)
    mat_red       = make_mat("Mat_RedTerminal",    (0.86, 0.18, 0.15), metallic=0.38, roughness=0.40)
    mat_blue      = make_mat("Mat_BlueTerminal",   (0.16, 0.44, 0.88), metallic=0.38, roughness=0.40)
    mat_warn_hv   = make_mat("Mat_WarningHV",      (0.95, 0.75, 0.14), metallic=0.18, roughness=0.55)
    mat_warn_hot  = make_mat("Mat_WarningHot",     (0.92, 0.56, 0.12), metallic=0.18, roughness=0.55)

    drum_cx, drum_cy = 0.52, 0.30
    track_cy = -0.88  # Front casting mold + cutter + cooling staging bay centerline
    cutter_x = 0.06   # Compact hydraulic shear between mold (+0.16..+0.96) and rollers (-0.12..-1.82)

    # =========================================================================
    # 1. Heavy Riveted 3x2 Base Frame (3.96m W x 2.64m D, Z: 0.00 -> 0.40m)
    # =========================================================================
    bm_base = bmesh.new()
    add_box(bm_base, (0.0, 0.0, 0.29), (3.96, 2.64, 0.22))
    for sx in (-1.78, 0.0, 1.78):
        for sy in (-1.12, 1.12):
            add_box(bm_base, (sx, sy, 0.10), (0.34, 0.34, 0.20))
            add_box(bm_base, (sx, sy, 0.03), (0.40, 0.40, 0.06))
    add_box(bm_base, (-1.88, 0.0, 0.16), (0.12, 2.00, 0.16))
    add_box(bm_base, ( 1.88, 0.0, 0.16), (0.12, 2.00, 0.16))
    add_box(bm_base, (0.0,  1.22, 0.16), (3.40, 0.12, 0.16))
    add_box(bm_base, (0.0, -1.22, 0.16), (3.40, 0.12, 0.16))

    for rx in (-1.60, -1.10, -0.60, -0.10, 0.40, 0.90, 1.40):
        add_cyl(bm_base, (rx, -1.325, 0.31), 0.025, 0.025, 0.026, segs=8, rot_euler=(math.pi / 2, 0, 0))
    for ry in (-0.85, -0.30, 0.30, 0.85):
        add_cyl(bm_base, (-1.985, ry, 0.31), 0.025, 0.025, 0.026, segs=8, rot_euler=(0, math.pi / 2, 0))
        add_cyl(bm_base, ( 1.985, ry, 0.31), 0.025, 0.025, 0.026, segs=8, rot_euler=(0, math.pi / 2, 0))

    # Rear mast & gantry support column behind crucible (bx = +0.52, by = +1.10, Z: 0.40 -> 3.48)
    add_box(bm_base, (drum_cx, 1.10, 1.94), (0.50, 0.40, 3.08))
    for sx in (-0.28, 0.28):
        add_box(bm_base, (drum_cx + sx, 1.00, 1.12), (0.10, 0.38, 1.40))
    add_box(bm_base, (drum_cx, 1.10, 3.48), (0.64, 0.54, 0.14))

    # Front waterproof junction box at center-front of base (bx = 0.0, by = -1.27, Z = 0.30)
    add_box(bm_base, (0.0, -1.27, 0.30), (0.52, 0.16, 0.22))
    create_mesh_obj("Furnace_BaseFrame", bm_base, mat_iron, smooth=False, bevel_width=0.014)

    bm_wood = bmesh.new()
    add_box(bm_wood, (-1.99, 0.0, 0.29), (0.07, 1.75, 0.18))
    add_box(bm_wood, ( 1.99, 0.0, 0.29), (0.07, 1.75, 0.18))
    create_mesh_obj("Furnace_WoodTrim", bm_wood, mat_wood, smooth=False, bevel_width=0.010)

    # =========================================================================
    # 1B. Realistic 3-Phase Oil-Immersed Furnace Transformer (Rear-Left Deck)
    #     Centered at (tx_cx = -1.16, tx_cy = +0.44), sitting on base Z = 0.40m
    # =========================================================================
    tx_cx, tx_cy = -1.16, 0.44
    bm_tx = bmesh.new()
    # Two heavy steel I-beam mounting skids (Z: 0.40 -> 0.48)
    add_box(bm_tx, (tx_cx, tx_cy - 0.34, 0.44), (1.04, 0.12, 0.08))
    add_box(bm_tx, (tx_cx, tx_cy + 0.34, 0.44), (1.04, 0.12, 0.08))
    # Main oil-filled steel tank (0.94m W x 0.80m D x 0.90m H, Z: 0.48 -> 1.38)
    add_box(bm_tx, (tx_cx, tx_cy, 0.93), (0.94, 0.80, 0.90))
    # Bolted top cover flange rim (Z: 1.38 -> 1.43)
    add_box(bm_tx, (tx_cx, tx_cy, 1.405), (1.02, 0.88, 0.05))
    # Vertical tank wall stiffener ribs on front face (-Y)
    for rx in (-0.32, 0.0, 0.32):
        add_box(bm_tx, (tx_cx + rx, tx_cy - 0.415, 0.93), (0.045, 0.035, 0.84))
    # Front oil-drain valve & inspection junction box
    add_box(bm_tx, (tx_cx + 0.24, tx_cy - 0.44, 0.72), (0.24, 0.08, 0.28))
    add_cyl(bm_tx, (tx_cx - 0.30, tx_cy - 0.44, 0.58), 0.032, 0.032, 0.10, segs=10, rot_euler=(math.pi / 2, 0, 0))

    # Left-side Radiator Cooling Fin Bank (bx = -1.66 .. -1.84, upper & lower oil manifolds + 7 vertical fins)
    add_cyl(bm_tx, (-1.73, tx_cy, 1.24), 0.042, 0.042, 0.72, segs=12, rot_euler=(math.pi / 2, 0, 0))
    add_cyl(bm_tx, (-1.73, tx_cy, 0.62), 0.042, 0.042, 0.72, segs=12, rot_euler=(math.pi / 2, 0, 0))
    # Manifold neck pipes into tank
    for ny in (-0.24, 0.24):
        add_cyl(bm_tx, (-1.66, tx_cy + ny, 1.24), 0.036, 0.036, 0.12, segs=10, rot_euler=(0, math.pi / 2, 0))
        add_cyl(bm_tx, (-1.66, tx_cy + ny, 0.62), 0.036, 0.036, 0.12, segs=10, rot_euler=(0, math.pi / 2, 0))
    for fi in range(7):
        fy = (tx_cy - 0.30) + fi * 0.10
        add_box(bm_tx, (-1.76, fy, 0.93), (0.16, 0.022, 0.72))

    # Rear-side Radiator Cooling Fin Bank (by = +0.92 .. +1.08, upper & lower manifolds + 7 fins)
    add_cyl(bm_tx, (tx_cx, 0.94, 1.24), 0.042, 0.042, 0.76, segs=12, rot_euler=(0, math.pi / 2, 0))
    add_cyl(bm_tx, (tx_cx, 0.94, 0.62), 0.042, 0.042, 0.76, segs=12, rot_euler=(0, math.pi / 2, 0))
    for nx in (-0.26, 0.26):
        add_cyl(bm_tx, (tx_cx + nx, 0.87, 1.24), 0.036, 0.036, 0.12, segs=10, rot_euler=(math.pi / 2, 0, 0))
        add_cyl(bm_tx, (tx_cx + nx, 0.87, 0.62), 0.036, 0.036, 0.12, segs=10, rot_euler=(math.pi / 2, 0, 0))
    for fi in range(7):
        fx = (tx_cx - 0.33) + fi * 0.11
        add_box(bm_tx, (fx, 0.98, 0.93), (0.022, 0.16, 0.72))

    # Top Cylindrical Oil Conservator Tank (储油柜/油枕) on twin steel A-frame brackets
    cons_y = tx_cy + 0.22
    cons_z = 1.64
    add_cyl(bm_tx, (tx_cx, cons_y, cons_z), 0.145, 0.145, 0.80, segs=18, rot_euler=(0, math.pi / 2, 0))
    # Support brackets under conservator
    for sx in (-0.26, 0.26):
        add_box(bm_tx, (tx_cx + sx, cons_y, 1.50), (0.05, 0.18, 0.16))
    # Buchholz relay & curved oil pipe connecting conservator down to tank lid
    add_cyl(bm_tx, (tx_cx + 0.10, cons_y - 0.06, 1.50), 0.030, 0.030, 0.18, segs=10)
    # Explosion vent / silica-gel breather pipe rising on far-left corner
    add_cyl(bm_tx, (tx_cx - 0.40, cons_y - 0.10, 1.54), 0.025, 0.025, 0.26, segs=10)
    add_cyl(bm_tx, (tx_cx - 0.40, cons_y - 0.10, 1.69), 0.040, 0.036, 0.08, segs=10)

    # Busbar support bracket tower bridging transformer to rear mast (clear behind crucible!)
    add_box(bm_tx, (-0.36, 1.10, 1.32), (0.10, 0.34, 1.84))
    create_mesh_obj("Furnace_TransformerTank", bm_tx, mat_tx_paint, smooth=False, bevel_width=0.008)

    # Ceramic 3-Phase High-Voltage Bushings + Busbar Insulator Clamps
    bm_tx_cer = bmesh.new()
    bm_tx_brass = bmesh.new()
    bushing_xs = (tx_cx - 0.28, tx_cx, tx_cx + 0.28)
    bushing_y = tx_cy - 0.16
    for bx_pos in bushing_xs:
        add_ceramic_bushing(bm_tx_cer, bm_tx_brass, bx_pos, bushing_y, 1.43, height=0.38)
    # Oil-level sight glass bezel on front end of conservator
    add_cyl(bm_tx_brass, (tx_cx - 0.41, cons_y, cons_z), 0.080, 0.080, 0.03, segs=14, rot_euler=(0, math.pi / 2, 0))
    # Brass nameplate on front of transformer tank
    add_box(bm_tx_brass, (tx_cx - 0.06, tx_cy - 0.41, 1.06), (0.22, 0.015, 0.14))
    # Ceramic standoffs on elevated busbar bridge (supporting the 3 overhead busbars cleanly)
    bus_zs = (2.22, 2.14, 2.06)
    bus_ys = (1.02, 1.10, 1.18)
    for idx_b in range(3):
        add_cyl(bm_tx_cer, (-0.36, bus_ys[idx_b], bus_zs[idx_b] - 0.055), 0.036, 0.030, 0.08, segs=10)
    create_mesh_obj("Furnace_TransformerBushings", bm_tx_cer, mat_ceramic, smooth=True)
    create_mesh_obj("Furnace_TransformerBrass", bm_tx_brass, mat_brass, smooth=False)

    # 3-Phase Parallel Heavy Copper Busbars: rise UP above conservator (Z=2.06..2.22),
    # route cleanly over conservator to rear busbar plane (Y=1.02..1.18), then enter rear mast!
    bm_bus = bmesh.new()
    for i, bx_pos in enumerate(bushing_xs):
        bz = bus_zs[i]
        by_run = bus_ys[i]
        top_z = 1.87
        # Vertical riser cleanly above conservator tank
        add_box(bm_bus, (bx_pos, bushing_y, (top_z + bz) * 0.5), (0.042, 0.024, (bz - top_z) + 0.04))
        # Overhead depth feeder from bushing_y (+0.28) back to by_run (+1.02..+1.18), clearing conservator top (1.785)
        add_box(bm_bus, (bx_pos, (bushing_y + by_run) * 0.5, bz), (0.042, abs(by_run - bushing_y) + 0.04, 0.024))
        # Main horizontal heavy copper busbar cleanly into left face of rear mast (bx = +0.30, clearing crucible!)
        end_x = drum_cx - 0.22
        add_box(bm_bus, ((bx_pos + end_x) * 0.5, by_run, bz), (abs(end_x - bx_pos) + 0.04, 0.024, 0.050))
    create_mesh_obj("Furnace_TransformerBus", bm_bus, mat_copper, smooth=False, bevel_width=0.004)

    # =========================================================================
    # 2. Cylindrical Refractory Crucible Drum (Manifold with Taphole + Inlet Opening!)
    #    Uses polar/cylindrical UV mapping so bricks wrap radially around the drum!
    # =========================================================================
    bm_brick = bmesh.new()
    add_crucible_wall_with_openings(
        bm_brick, drum_cx, drum_cy,
        r_outer=0.84, r_inner=0.64,
        z_bot=0.42, z_top=2.02,
        segs=30,
    )
    obj_brick = create_mesh_obj("Furnace_RefractoryBody", bm_brick, mat_brick, smooth=False)
    apply_cylindrical_brick_uvs(obj_brick.data, drum_cx, drum_cy, r_inner=0.64, r_outer=0.84, tiles_around=5.0, z_scale=0.90)

    # Separate rectangular refractory brick plinth under the steel track (standard box UV)
    bm_plinth = bmesh.new()
    add_box(bm_plinth, (-0.43, track_cy, 0.475), (2.86, CONVEYOR_OUTER_W - 0.06, 0.15))
    create_mesh_obj("Furnace_TrackPlinth", bm_plinth, mat_brick, smooth=False)

    bm_lining = bmesh.new()
    add_crucible_wall_with_openings(
        bm_lining, drum_cx, drum_cy,
        r_outer=0.645, r_inner=0.60,
        z_bot=0.44, z_top=2.00,
        segs=30,
    )
    add_cyl(bm_lining, (drum_cx, drum_cy, 0.56), 0.635, 0.635, 0.22, segs=26)
    obj_lining = create_mesh_obj("Furnace_InnerLining", bm_lining, mat_lining, smooth=False)
    apply_cylindrical_brick_uvs(obj_lining.data, drum_cx, drum_cy, r_inner=0.60, r_outer=0.645, tiles_around=5.0, z_scale=0.90)

    # =========================================================================
    # 3. Steel Bands, Taphole Arch, Spout, Casting Mold & 1.76m Cooling Staging Bay
    # =========================================================================
    bm_shell = bmesh.new()
    for hz in (0.56, 1.24, 1.94):
        add_hollow_ring(bm_shell, (drum_cx, drum_cy, hz), r_outer=0.90, r_inner=0.83, height=0.13, segs=28)
    for i in range(8):
        ang = 2.0 * math.pi * i / 8.0 + math.pi / 8.0
        rx = drum_cx + 0.875 * math.cos(ang)
        ry = drum_cy + 0.875 * math.sin(ang)
        add_box(bm_shell, (rx, ry, 1.24), (0.09, 0.13, 1.54), rot_euler=(0, 0, ang))

    add_box(bm_shell, (drum_cx - 0.20, -0.56, 1.56), (0.07, 0.14, 0.42))
    add_box(bm_shell, (drum_cx + 0.20, -0.56, 1.56), (0.07, 0.14, 0.42))
    add_box(bm_shell, (drum_cx,        -0.56, 1.79), (0.47, 0.14, 0.08))

    # Inclined pouring spout
    add_box(bm_shell, (drum_cx, -0.71, 1.26), (0.36, 0.48, 0.07), rot_euler=(math.radians(26), 0, 0))
    add_box(bm_shell, (drum_cx - 0.16, -0.71, 1.32), (0.06, 0.48, 0.15), rot_euler=(math.radians(26), 0, 0))
    add_box(bm_shell, (drum_cx + 0.16, -0.71, 1.32), (0.06, 0.48, 0.15), rot_euler=(math.radians(26), 0, 0))

    # Continuous Mold + Cutter + Cooling Staging Bay (strictly non-overlapping with brick plinth & portal!)
    half_inner_y = CONVEYOR_INNER_W * 0.5  # 0.32m
    wall_t = (CONVEYOR_OUTER_W - CONVEYOR_INNER_W) * 0.5  # 0.06m

    # Track floor plate: X -1.875 .. +1.05 (len 2.925), Y width 0.75, Z 0.550 .. 0.605 (cleanly on top of brick plinth!)
    add_box(bm_shell, (-0.4125, track_cy, 0.5775), (2.925, CONVEYOR_OUTER_W - 0.01, 0.055))
    # Front & back steel side walls: X -1.875 .. +1.00 (len 2.875), stopping 5mm before portal (-1.88) & flush with right cap (+1.00)
    # Z 0.605 .. 0.840 (strictly ABOVE track floor, zero coplanar overlap!)
    add_box(bm_shell, (-0.4375, track_cy - half_inner_y - wall_t * 0.5, 0.7225), (2.875, wall_t, 0.235))
    add_box(bm_shell, (-0.4375, track_cy + half_inner_y + wall_t * 0.5, 0.7225), (2.875, wall_t, 0.235))
    # Right end cap: X +1.00 .. +1.05 (len 0.05), Z 0.605 .. 0.840
    add_box(bm_shell, (1.025, track_cy, 0.7225), (0.05, CONVEYOR_OUTER_W, 0.235))

    # 9 Heavy Steel Rollers along the Cooling & Staging Bay behind the cutter (bx: -0.14 -> -1.78, top = 0.65m)
    for r_i in range(9):
        rx = -0.14 - r_i * 0.205
        add_cyl(bm_shell, (rx, track_cy, CONVEYOR_SURFACE_Z - 0.042), 0.042, 0.042, CONVEYOR_INNER_W - 0.02,
                segs=12, rot_euler=(math.pi / 2, 0, 0))

    # Vertical electrode guide rails on rear mast
    for sx in (-0.16, 0.16):
        add_cyl(bm_shell, (drum_cx + sx, 0.88, 2.18), 0.044, 0.044, 2.54, segs=12)

    create_mesh_obj("Furnace_SteelShell", bm_shell, mat_steel, smooth=False, bevel_width=0.010)

    # =========================================================================
    # 3B. Compact Hydraulic Shear / Ingot Cutter Gate (bx = +0.06, by = -0.88)
    #     Straddles OUTSIDE the track walls (inner face +/-0.39 > track outer +/-0.38, ZERO Z-fighting!)
    # =========================================================================
    bm_cut_frame = bmesh.new()
    # Two compact side uprights flanking OUTSIDE the track walls (Z: 0.40 .. 1.22)
    add_box(bm_cut_frame, (cutter_x, track_cy - 0.435, 0.81), (0.16, 0.09, 0.82))
    add_box(bm_cut_frame, (cutter_x, track_cy + 0.435, 0.81), (0.16, 0.09, 0.82))
    # Top crosshead bridge resting cleanly on uprights (Z: 1.22 .. 1.34)
    add_box(bm_cut_frame, (cutter_x, track_cy, 1.28), (0.18, 0.96, 0.12))
    # Compact top hydraulic actuator cylinder
    add_cyl(bm_cut_frame, (cutter_x, track_cy, 1.46), 0.072, 0.072, 0.24, segs=14)
    add_cyl(bm_cut_frame, (cutter_x, track_cy, 1.59), 0.092, 0.092, 0.04, segs=14)
    # Lower anvil shear bar flush with roller bed (narrower than inner width to avoid wall overlap)
    add_box(bm_cut_frame, (cutter_x, track_cy, 0.628), (0.08, CONVEYOR_INNER_W - 0.02, 0.044))
    create_mesh_obj("Furnace_CutterFrame", bm_cut_frame, mat_iron, smooth=False, bevel_width=0.006)

    # Moving Guillotine Shear Blade (rests open at Z = 0.96..1.14, slams down -0.31m to Z = 0.65m!)
    bm_blade = bmesh.new()
    # Hydraulic piston rod + blade carrier bar
    add_cyl(bm_blade, (cutter_x, track_cy, 1.18), 0.032, 0.032, 0.24, segs=10)
    add_box(bm_blade, (cutter_x, track_cy, 1.07), (0.09, CONVEYOR_INNER_W - 0.02, 0.07))
    # Sharp steel shear blade
    add_box(bm_blade, (cutter_x, track_cy, 0.99), (0.032, CONVEYOR_INNER_W - 0.03, 0.13))
    create_mesh_obj("Furnace_CutterBlade", bm_blade, mat_blade, smooth=False, bevel_width=0.004)

    # =========================================================================
    # 4. Unified Standard Automation Interfaces (0.64m Inner W x 0.52m Clear H)
    # =========================================================================
    bm_auto = bmesh.new()
    inlet_x = 1.94
    inlet_z = 1.72
    # Hollow 4-walled inclined feeding chute (NO solid blocking cube! See-through right into crucible!)
    chute_cx = 1.60
    chute_cz = 1.67
    chute_len = 0.72
    chute_tilt = math.radians(10)
    chute_wall_t = 0.045
    chute_h = 0.44
    # Bottom floor plate
    add_box(bm_auto, (chute_cx, drum_cy, chute_cz - chute_h * 0.5 + chute_wall_t * 0.5),
            (chute_len, CONVEYOR_INNER_W + chute_wall_t * 2, chute_wall_t), rot_euler=(0, chute_tilt, 0))
    # Top roof plate
    add_box(bm_auto, (chute_cx, drum_cy, chute_cz + chute_h * 0.5 - chute_wall_t * 0.5),
            (chute_len, CONVEYOR_INNER_W + chute_wall_t * 2, chute_wall_t), rot_euler=(0, chute_tilt, 0))
    # Front (-Y) and Back (+Y) side walls
    add_box(bm_auto, (chute_cx, drum_cy - half_inner_y - chute_wall_t * 0.5, chute_cz),
            (chute_len, chute_wall_t, chute_h), rot_euler=(0, chute_tilt, 0))
    add_box(bm_auto, (chute_cx, drum_cy + half_inner_y + chute_wall_t * 0.5, chute_cz),
            (chute_len, chute_wall_t, chute_h), rot_euler=(0, chute_tilt, 0))

    # Standardized inlet flange frame
    add_box(bm_auto, (inlet_x, drum_cy - half_inner_y - 0.04, inlet_z), (0.12, 0.08, CONVEYOR_CLEAR_H + 0.14))
    add_box(bm_auto, (inlet_x, drum_cy + half_inner_y + 0.04, inlet_z), (0.12, 0.08, CONVEYOR_CLEAR_H + 0.14))
    add_box(bm_auto, (inlet_x, drum_cy, inlet_z + CONVEYOR_CLEAR_H * 0.5 + 0.04), (0.12, CONVEYOR_OUTER_W + 0.04, 0.08))
    add_box(bm_auto, (inlet_x, drum_cy, inlet_z - CONVEYOR_CLEAR_H * 0.5 - 0.04), (0.12, CONVEYOR_OUTER_W + 0.04, 0.08))

    portal_x = -1.94
    # Strictly non-overlapping portal frame beams: bottom Z 0.56..0.64, side posts Z 0.64..1.21, top Z 1.21..1.29
    add_box(bm_auto, (portal_x, track_cy, 0.60), (0.12, CONVEYOR_OUTER_W + 0.04, 0.08))
    add_box(bm_auto, (portal_x, track_cy - half_inner_y - 0.04, 0.925), (0.12, 0.08, 0.57))
    add_box(bm_auto, (portal_x, track_cy + half_inner_y + 0.04, 0.925), (0.12, 0.08, 0.57))
    add_box(bm_auto, (portal_x, track_cy, 1.25), (0.12, CONVEYOR_OUTER_W + 0.04, 0.08))
    create_mesh_obj("Furnace_AutoPorts", bm_auto, mat_iron, smooth=False, bevel_width=0.010)

    bm_haz = bmesh.new()
    add_box(bm_haz, (inlet_x - 0.01, drum_cy, inlet_z + CONVEYOR_CLEAR_H * 0.5 + 0.11), (0.11, CONVEYOR_OUTER_W + 0.02, 0.06))
    add_box(bm_haz, (portal_x + 0.01, track_cy, 1.32), (0.11, CONVEYOR_OUTER_W + 0.02, 0.06))
    # Compact hazard strip on cutter crosshead (Z: 1.34..1.38, cleanly above crosshead 1.22..1.34)
    add_box(bm_haz, (cutter_x, track_cy, 1.36), (0.16, 0.94, 0.04))
    create_mesh_obj("Furnace_HazardTrim", bm_haz, mat_hazard, smooth=False)

    # Crooked Raft-style riveted metal warning plaques (mounted 8mm proud of surfaces -> ZERO Z-fighting!)
    # 1. High-Voltage lightning sign slapped slightly crooked onto front of transformer tank
    create_decal_plate(
        "Furnace_WarningDecal_HV",
        center=(tx_cx - 0.14, tx_cy - 0.422, 0.96),
        width=0.34, height=0.34, thickness=0.012,
        rot_euler=(0.0, math.radians(-5.8), 0.0),
        mat=mat_warn_hv,
    )
    # 2. High-Temperature / Hot Surface sign slapped crooked onto front steel wall of cooling track
    create_decal_plate(
        "Furnace_WarningDecal_Hot",
        center=(-1.02, track_cy - half_inner_y - wall_t - 0.010, 0.72),
        width=0.30, height=0.20, thickness=0.010,
        rot_euler=(0.0, math.radians(4.6), 0.0),
        mat=mat_warn_hot,
    )
    # 3. Secondary High-Temp warning plaque slapped crooked onto front base frame right side
    create_decal_plate(
        "Furnace_WarningDecal_Base",
        center=(1.22, -1.334, 0.29),
        width=0.28, height=0.18, thickness=0.010,
        rot_euler=(0.0, math.radians(-3.9), 0.0),
        mat=mat_warn_hot,
    )

    # =========================================================================
    # 5. Molten Pool, Molten Pouring Stream & Casting Basin Billet Slab
    # =========================================================================
    bm_pool = bmesh.new()
    add_cyl(bm_pool, (drum_cx, drum_cy, 0.96), 0.59, 0.59, 0.10, segs=24)
    create_mesh_obj("Furnace_MoltenPool", bm_pool, mat_molten, smooth=True)

    bm_stream = bmesh.new()
    add_box(bm_stream, (drum_cx, -0.48, 1.44), (0.24, 0.24, 0.10))
    add_box(bm_stream, (drum_cx, -0.72, 1.32), (0.22, 0.46, 0.06), rot_euler=(math.radians(26), 0, 0))
    add_cyl(bm_stream, (drum_cx, track_cy, 0.96), 0.09, 0.055, 0.54, segs=12)
    create_mesh_obj("Furnace_MoltenStream", bm_stream, mat_stream, smooth=True)

    # Molten / Solidifying Metal Billet inside the Casting Basin (bx: +0.18..+0.94, by: -0.88, Z: 0.62..0.73)
    # In Unity VisualRoot, parented under FurnaceBilletPivot at (-0.56, 0.62, 0.88) for clean rise/feed/cut animation!
    bm_mfill = bmesh.new()
    add_box(bm_mfill, (0.56, track_cy, 0.675), (0.76, CONVEYOR_INNER_W - 0.10, 0.11))
    create_mesh_obj("Furnace_MoldMoltenFill", bm_mfill, mat_mold_fill, smooth=False, bevel_width=0.012)

    # =========================================================================
    # 6. Articulated Furnace Lid (Pivot in Blender: (+0.52, +1.08, 2.06))
    #    Built as a SINGLE clean manifold revolved solid, then cut with 3
    #    individual manifold U-slot cutters (ZERO self-intersection!).
    # =========================================================================
    electrode_offsets = [
        ( 0.00, -0.255),
        (-0.23,  0.160),
        ( 0.23,  0.160),
    ]

    # 6A. Build ONE single clean manifold revolved lid dome (Z: 2.005 .. 2.235, R: 0.87 -> 0.82 -> 0.58)
    bm_lid_disc = bmesh.new()
    lid_segs = 48
    # Rings: (radius, z)
    r0_bot, z0_bot = 0.87, 2.005
    r1_mid, z1_mid = 0.82, 2.135
    r2_top, z2_top = 0.58, 2.235
    ring_bot = []
    ring_mid = []
    ring_top = []
    for i in range(lid_segs):
        ang = 2.0 * math.pi * i / lid_segs
        ca, sa = math.cos(ang), math.sin(ang)
        ring_bot.append(bm_lid_disc.verts.new((drum_cx + r0_bot * ca, drum_cy + r0_bot * sa, z0_bot)))
        ring_mid.append(bm_lid_disc.verts.new((drum_cx + r1_mid * ca, drum_cy + r1_mid * sa, z1_mid)))
        ring_top.append(bm_lid_disc.verts.new((drum_cx + r2_top * ca, drum_cy + r2_top * sa, z2_top)))
    # Side conical bands
    for i in range(lid_segs):
        j = (i + 1) % lid_segs
        bm_lid_disc.faces.new((ring_bot[i], ring_bot[j], ring_mid[j], ring_mid[i]))
        bm_lid_disc.faces.new((ring_mid[i], ring_mid[j], ring_top[j], ring_top[i]))
    # Top & bottom caps
    bm_lid_disc.faces.new(ring_top)
    bm_lid_disc.faces.new(list(reversed(ring_bot)))
    obj_lid = create_mesh_obj("Furnace_LidBody", bm_lid_disc, mat_iron, smooth=False)

    # 6B. Cut 3 parallel forward-facing (-Y) U-slots from each electrode straight to the front rim!
    #     Because the lid hinges around the rear X-axis (by=+1.08), vertical electrodes sweep strictly
    #     along -Y at constant X as the lid opens/closes -> 3 parallel -Y slots guarantee ZERO clipping.
    slot_r = 0.088
    slot_z0, slot_z1 = 1.90, 2.40
    for s_idx, (ex, ey) in enumerate(electrode_offsets):
        ang = -math.pi * 0.5  # Straight toward front (-Y) edge
        ca, sa = 0.0, -1.0
        px, py = 1.0, 0.0
        cx0, cy0 = drum_cx + ex, drum_cy + ey

        # 2D U-slot contour: semicircle around back (+Y) of electrode + straight walls out to front (-Y) rim
        pts_2d = []
        arc_steps = 12
        for k in range(arc_steps + 1):
            # Semicircle from 0 deg (+X) over +90 deg (+Y back) to 180 deg (-X)
            a = math.pi * (k / arc_steps)
            pts_2d.append((cx0 + slot_r * math.cos(a), cy0 + slot_r * math.sin(a)))
        # Extend straight forward (-Y) past lid front rim
        front_y = drum_cy - 1.05
        pts_2d.append((cx0 - slot_r, front_y))
        pts_2d.append((cx0 + slot_r, front_y))

        bm_cut = bmesh.new()
        bot_v = [bm_cut.verts.new((x, y, slot_z0)) for (x, y) in pts_2d]
        top_v = [bm_cut.verts.new((x, y, slot_z1)) for (x, y) in pts_2d]
        n_pts = len(pts_2d)
        for k in range(n_pts):
            kn = (k + 1) % n_pts
            bm_cut.faces.new((bot_v[k], bot_v[kn], top_v[kn], top_v[k]))
        bm_cut.faces.new(top_v)
        bm_cut.faces.new(list(reversed(bot_v)))

        obj_cutter = create_mesh_obj(f"Tmp_LidSlotCutter_{s_idx}", bm_cut, mat_iron, smooth=False)
        bool_mod = obj_lid.modifiers.new(f"ElectrodeSlot_{s_idx}", "BOOLEAN")
        bool_mod.operation = 'DIFFERENCE'
        bool_mod.solver = 'EXACT'
        bool_mod.object = obj_cutter
        bpy.context.view_layer.objects.active = obj_lid
        bpy.ops.object.modifier_apply(modifier=f"ElectrodeSlot_{s_idx}")
        bpy.data.objects.remove(obj_cutter, do_unlink=True)

    assert len(obj_lid.data.polygons) > 60, f"Furnace_LidBody boolean failed! polygons={len(obj_lid.data.polygons)}"

    # 6C. Append underside ribs (strictly clear of the 3 front-going slots), hinge arms, hinge pin, side chimney & twin front handles
    bm_lid_extra = bmesh.new()
    bm_lid_extra.from_mesh(obj_lid.data)
    # 3 underside stiffening ribs on left (180 deg), right (0 deg), and rear (90 deg) solid sectors
    for rib_deg in (0.0, 90.0, 180.0):
        rad = math.radians(rib_deg)
        rcx = drum_cx + 0.56 * math.cos(rad)
        rcy = drum_cy + 0.56 * math.sin(rad)
        add_box(bm_lid_extra, (rcx, rcy, 1.988), (0.38, 0.070, 0.034), rot_euler=(0, 0, rad))
    # Continuous underside sealing lip C-arc from -62 deg around back to +242 deg (leaving front slot exit open)
    add_arc_ring(bm_lid_extra, (drum_cx, drum_cy), r_outer=0.84, r_inner=0.68, z_min=1.972, z_max=2.005, start_deg=-62.0, end_deg=242.0, segs=26)

    add_box(bm_lid_extra, (drum_cx - 0.24, 0.88, 2.09), (0.11, 0.54, 0.13))
    add_box(bm_lid_extra, (drum_cx + 0.24, 0.88, 2.09), (0.11, 0.54, 0.13))
    add_cyl(bm_lid_extra, (drum_cx, 1.08, 2.06), 0.078, 0.078, 0.68, segs=12, rot_euler=(0, math.pi / 2, 0))
    # Side chimney at (-0.56, -0.04) relative to drum center -> Blender (-0.04, +0.26), completely clear of left slot!
    chim_x, chim_y = drum_cx - 0.56, drum_cy - 0.04
    add_cyl(bm_lid_extra, (chim_x, chim_y, 2.35), 0.115, 0.10, 0.32, segs=14)
    add_cyl(bm_lid_extra, (chim_x, chim_y, 2.52), 0.140, 0.125, 0.06, segs=14)
    # Twin front lifting handles flanking the 3 parallel front slots (at -120 and -60 deg)
    for h_deg in (-120.0, -60.0):
        hrad = math.radians(h_deg)
        hx = drum_cx + 0.86 * math.cos(hrad)
        hy = drum_cy + 0.86 * math.sin(hrad)
        add_box(bm_lid_extra, (hx, hy, 2.09), (0.16, 0.09, 0.10), rot_euler=(0, 0, hrad + math.pi * 0.5))

    bmesh.ops.recalc_face_normals(bm_lid_extra, faces=bm_lid_extra.faces)
    bm_lid_extra.normal_update()
    bm_lid_extra.to_mesh(obj_lid.data)
    bm_lid_extra.free()
    apply_box_uvs(obj_lid.data, scale=1.0)
    print(f"[ElectricArcFurnace] Furnace_LidBody built cleanly: {len(obj_lid.data.vertices)} verts, {len(obj_lid.data.polygons)} polys")

    # 6D. Open C-shaped ceramic insulator collars hugging the back (+Y) of each electrode slot (opening forward toward -Y)
    bm_lid_cer = bmesh.new()
    for ex, ey in electrode_offsets:
        add_arc_ring(
            bm_lid_cer,
            (drum_cx + ex, drum_cy + ey),
            r_outer=0.114, r_inner=0.090,
            z_min=2.18, z_max=2.31,
            start_deg=-35.0,
            end_deg=215.0,
            segs=16,
        )
    create_mesh_obj("Furnace_LidInsulators", bm_lid_cer, mat_ceramic, smooth=True)

    # =========================================================================
    # 7. Articulated 3-Phase Graphite Electrode Assembly
    # =========================================================================
    bm_elec_bars = bmesh.new()
    for ex, ey in electrode_offsets:
        add_cyl(bm_elec_bars, (drum_cx + ex, drum_cy + ey, 1.98), 0.068, 0.068, 1.72, segs=14)
        add_cyl(bm_elec_bars, (drum_cx + ex, drum_cy + ey, 1.09), 0.034, 0.068, 0.085, segs=14)
    create_mesh_obj("Furnace_Electrodes", bm_elec_bars, mat_graphite, smooth=True)

    bm_elec_arm = bmesh.new()
    add_box(bm_elec_arm, (drum_cx, 0.92, 2.82), (0.58, 0.34, 0.28))
    add_box(bm_elec_arm, (drum_cx, 0.58, 2.84), (0.54, 0.72, 0.16))
    for ex, ey in electrode_offsets:
        add_cyl(bm_elec_arm, (drum_cx + ex, drum_cy + ey, 2.82), 0.105, 0.105, 0.18, segs=12)
        add_box(bm_elec_arm, (drum_cx + ex, (drum_cy + ey + 0.60) * 0.5, 2.84),
                (0.088, abs(0.60 - (drum_cy + ey)) + 0.14, 0.10))
    create_mesh_obj("Furnace_ElectrodeArm", bm_elec_arm, mat_copper, smooth=False, bevel_width=0.010)

    bm_elec_brass = bmesh.new()
    for ex, ey in electrode_offsets:
        add_cyl(bm_elec_brass, (drum_cx + ex, drum_cy + ey, 2.93), 0.082, 0.082, 0.06, segs=8)
    create_mesh_obj("Furnace_ElectrodeCaps", bm_elec_brass, mat_brass, smooth=False)

    # =========================================================================
    # 8. Detailed Industrial Control Console (Far-Right Front), Progress Bars, LED & Terminals
    # =========================================================================
    # Steel pedestal + angled operator desk housing
    con_x, con_y = 1.50, -0.84
    bm_con_body = bmesh.new()
    # Base flange + vertical pedestal column (Z: 0.40 -> 0.88)
    add_box(bm_con_body, (con_x, con_y, 0.43), (0.44, 0.34, 0.06))
    add_box(bm_con_body, (con_x, con_y + 0.02, 0.66), (0.34, 0.24, 0.44))
    # Angled upper control cabinet hood (sloped toward front-right operator)
    add_box(bm_con_body, (con_x, con_y - 0.01, 0.94), (0.56, 0.38, 0.26), rot_euler=(math.radians(24), 0, 0))
    # Side protective steel cheek guards on console desk
    add_box(bm_con_body, (con_x - 0.27, con_y - 0.01, 0.98), (0.04, 0.40, 0.26), rot_euler=(math.radians(24), 0, 0))
    add_box(bm_con_body, (con_x + 0.27, con_y - 0.01, 0.98), (0.04, 0.40, 0.26), rot_euler=(math.radians(24), 0, 0))
    create_mesh_obj("Furnace_ControlCabinet", bm_con_body, mat_steel, smooth=False, bevel_width=0.008)

    # Dark recessed instrument faceplate on sloped console top
    bm_panel = bmesh.new()
    add_box(bm_panel, (con_x, con_y - 0.03, 1.06), (0.48, 0.32, 0.03), rot_euler=(math.radians(24), 0, 0))
    create_mesh_obj("Furnace_ControlPanel", bm_panel, mat_dark, smooth=False, bevel_width=0.004)

    # Console instrument details: twin ceramic ammeter/voltmeter dials + brass rotary switches + red E-stop
    bm_con_dials = bmesh.new()
    for dx in (-0.13, 0.03):
        add_cyl(bm_con_dials, (con_x + dx, con_y + 0.04, 1.105), 0.058, 0.058, 0.024, segs=16, rot_euler=(math.radians(24), 0, 0))
    create_mesh_obj("Furnace_ConsoleDials", bm_con_dials, mat_ceramic, smooth=True)

    bm_con_brass = bmesh.new()
    for dx in (-0.13, 0.03):
        # Meter bezel rings (tilted 24 deg to sit flush around ceramic dials)
        add_cyl(bm_con_brass, (con_x + dx, con_y + 0.04, 1.098), 0.068, 0.068, 0.024, segs=16, rot_euler=(math.radians(24), 0, 0))
    # 3 rotary selector knobs + toggle lever on lower console row
    for kx in (-0.15, -0.05, 0.05):
        add_cyl(bm_con_brass, (con_x + kx, con_y - 0.09, 1.055), 0.024, 0.020, 0.040, segs=10, rot_euler=(math.radians(24), 0, 0))
    # Emergency stop yellow collar
    add_cyl(bm_con_brass, (con_x + 0.16, con_y - 0.06, 1.065), 0.040, 0.040, 0.025, segs=12, rot_euler=(math.radians(24), 0, 0))
    create_mesh_obj("Furnace_ConsoleHardware", bm_con_brass, mat_brass, smooth=False)

    # Red mushroom E-stop button + status push-buttons
    bm_con_red = bmesh.new()
    add_cyl(bm_con_red, (con_x + 0.16, con_y - 0.07, 1.090), 0.032, 0.026, 0.034, segs=12, rot_euler=(math.radians(24), 0, 0))
    add_cyl(bm_con_red, (con_x + 0.16, con_y + 0.05, 1.112), 0.022, 0.022, 0.024, segs=10, rot_euler=(math.radians(24), 0, 0))
    create_mesh_obj("Furnace_ConsoleButtons", bm_con_red, mat_red, smooth=True)

    for i in range(5):
        bx = 0.90 - i * 0.18
        bm_b = bmesh.new()
        add_box(bm_b, (bx, -1.275, 0.72), (0.12, 0.04, 0.10))
        create_mesh_obj(f"Furnace_Bar_{i}", bm_b, mat_bar, smooth=False)

    bm_led = bmesh.new()
    add_cyl(bm_led, (drum_cx, 1.10, 3.64), 0.105, 0.095, 0.18, segs=14)
    create_mesh_obj("Furnace_StatusLed", bm_led, mat_led, smooth=True)

    bm_red = bmesh.new()
    add_cyl(bm_red, ( 0.15, -1.355, 0.30), 0.042, 0.042, 0.10, segs=12, rot_euler=(math.pi / 2, 0, 0))
    create_mesh_obj("Furnace_RedTerminal", bm_red, mat_red, smooth=True)

    bm_blue = bmesh.new()
    add_cyl(bm_blue, (-0.15, -1.355, 0.30), 0.042, 0.042, 0.10, segs=12, rot_euler=(math.pi / 2, 0, 0))
    create_mesh_obj("Furnace_BlueTerminal", bm_blue, mat_blue, smooth=True)

    # =========================================================================
    # 9. Save .blend & Export Triangulated OBJ
    # =========================================================================
    blend_path = os.path.join(OUT_DIR, "electric_arc_furnace.blend")
    bpy.ops.wm.save_as_mainfile(filepath=blend_path)

    obj_path = os.path.join(OUT_DIR, "electric_arc_furnace.obj")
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
    print(f"[ElectricArcFurnace] Exported 3x2 + Cutter + Realistic Transformer {obj_path} (total triangles: {total_tris})")


if __name__ == "__main__":
    build_electric_arc_furnace()
