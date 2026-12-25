import bpy
import bmesh
import math
import os
import sys
from mathutils import Vector, Matrix, Euler

OUT_DIR = os.path.dirname(os.path.abspath(__file__))
COMMON_DIR = os.path.normpath(os.path.join(OUT_DIR, "..", "common_parts"))
if COMMON_DIR not in sys.path:
    sys.path.insert(0, COMMON_DIR)

from parts_lib import (
    clear_scene,
    make_preview_mat,
    add_box,
    add_cyl,
    add_bolt,
    add_hollow_ring_y,
    add_hollow_ring_z,
    append_common_part,
    build_modular_control_console,
    write_instrument_manifest,
)

BAKE_RES = 1024
AO_SAMPLES = 16


def create_mesh_obj(name, bm, mat, smooth=False, edge_split_deg=35.0, unit_uv=False, origin=None):
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    if origin is not None:
        ox, oy, oz = origin
        bmesh.ops.translate(bm, verts=bm.verts, vec=(-ox, -oy, -oz))

    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()

    if unit_uv:
        uv_layer = mesh.uv_layers.new(name="UVMap")
        for poly in mesh.polygons:
            for li in poly.loop_indices:
                v = mesh.vertices[mesh.loops[li].vertex_index].co
                uv_layer.data[li].uv = (v.x * 0.5 + 0.5, v.z * 0.5 + 0.5)

    obj = bpy.data.objects.new(name, mesh)
    if origin is not None:
        obj.location = Vector(origin)
    bpy.context.collection.objects.link(obj)
    obj.data.materials.append(mat)

    if smooth:
        for p in mesh.polygons:
            p.use_smooth = True
        if edge_split_deg is not None:
            mod = obj.modifiers.new("EdgeSplit", 'EDGE_SPLIT')
            mod.split_angle = math.radians(edge_split_deg)
            bpy.context.view_layer.objects.active = obj
            bpy.ops.object.modifier_apply(modifier=mod.name)
    return obj


def add_uv_sphere(bm, center, radius, u_segs=20, v_segs=14):
    mat = Matrix.Translation(Vector(center))
    bmesh.ops.create_uvsphere(bm, u_segments=u_segs, v_segments=v_segs, radius=radius, matrix=mat)


def add_helix_tube(bm, center_xy, z0, z1, helix_r, tube_r, turns=5.5, steps=96, radial_segs=10):
    cx, cy = center_xy
    pts = []
    for i in range(steps + 1):
        t = float(i) / steps
        ang = t * turns * 2.0 * math.pi
        z = z0 + (z1 - z0) * t
        pts.append(Vector((cx + helix_r * math.cos(ang), cy + helix_r * math.sin(ang), z)))

    rings = []
    for i, p in enumerate(pts):
        if i == 0:
            tangent = (pts[1] - pts[0]).normalized()
        elif i == len(pts) - 1:
            tangent = (pts[-1] - pts[-2]).normalized()
        else:
            tangent = (pts[i + 1] - pts[i - 1]).normalized()
        up = Vector((0.0, 0.0, 1.0))
        if abs(tangent.dot(up)) > 0.95:
            up = Vector((1.0, 0.0, 0.0))
        side = tangent.cross(up).normalized()
        binorm = side.cross(tangent).normalized()
        ring = []
        for k in range(radial_segs):
            a = 2.0 * math.pi * k / radial_segs
            offset = (side * math.cos(a) + binorm * math.sin(a)) * tube_r
            ring.append(bm.verts.new(p + offset))
        rings.append(ring)

    for i in range(len(rings) - 1):
        r0 = rings[i]
        r1 = rings[i + 1]
        for k in range(radial_segs):
            n = (k + 1) % radial_segs
            bm.faces.new((r0[k], r0[n], r1[n], r1[k]))


def add_pipe_segment(bm, p0, p1, radius, segs=14):
    v0 = Vector(p0)
    v1 = Vector(p1)
    diff = v1 - v0
    length = diff.length
    if length < 1e-4:
        return
    mid = (v0 + v1) * 0.5
    q = Vector((0.0, 0.0, 1.0)).rotation_difference(diff.normalized())
    mat = Matrix.Translation(mid) @ q.to_matrix().to_4x4()
    bmesh.ops.create_cone(
        bm, cap_ends=True, cap_tris=False, segments=segs,
        radius1=radius, radius2=radius, depth=length, matrix=mat,
    )


def bake_ao_map(bake_objs, local_only_names):
    valid = [o for o in bake_objs if o and o.type == 'MESH' and len(o.data.polygons) > 0]
    if not valid:
        return

    bpy.ops.object.select_all(action='DESELECT')
    for o in valid:
        if not o.data.uv_layers:
            o.data.uv_layers.new(name="UVMap")
        o.select_set(True)
    bpy.context.view_layer.objects.active = valid[0]

    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(angle_limit=math.radians(66.0), island_margin=0.0, scale_to_bounds=False)
    bpy.ops.uv.average_islands_scale()
    bpy.ops.uv.pack_islands(
        rotate=True, rotate_method='ANY', scale=True, merge_overlap=False,
        margin_method='FRACTION', margin=0.0015, shape_method='CONCAVE',
    )
    bpy.ops.object.mode_set(mode='OBJECT')

    ao_img = bpy.data.images.new("BiofuelFactory_AO", width=BAKE_RES, height=BAKE_RES, alpha=False)
    ao_img.colorspace_settings.name = 'Non-Color'

    scene = bpy.context.scene
    scene.render.engine = 'CYCLES'
    scene.cycles.device = 'CPU'
    scene.cycles.samples = AO_SAMPLES
    scene.cycles.use_adaptive_sampling = False
    scene.cycles.use_denoising = False
    scene.render.bake.margin = 4
    scene.render.bake.margin_type = 'ADJACENT_FACES'
    scene.render.bake.use_clear = True

    saved_mats = {}
    ao_mat_global = bpy.data.materials.new("__AO_Bake_Global")
    ao_mat_global.use_nodes = True
    nt_g = ao_mat_global.node_tree
    nt_g.nodes.clear()
    out_g = nt_g.nodes.new('ShaderNodeOutputMaterial')
    emit_g = nt_g.nodes.new('ShaderNodeEmission')
    ao_g = nt_g.nodes.new('ShaderNodeAmbientOcclusion')
    ao_g.samples = 16
    ao_g.inputs['Distance'].default_value = 0.85
    ao_g.only_local = False
    tex_g = nt_g.nodes.new('ShaderNodeTexImage')
    tex_g.image = ao_img
    nt_g.links.new(ao_g.outputs['AO'], emit_g.inputs['Color'])
    nt_g.links.new(emit_g.outputs['Emission'], out_g.inputs['Surface'])
    nt_g.nodes.active = tex_g

    ao_mat_local = bpy.data.materials.new("__AO_Bake_Local")
    ao_mat_local.use_nodes = True
    nt_l = ao_mat_local.node_tree
    nt_l.nodes.clear()
    out_l = nt_l.nodes.new('ShaderNodeOutputMaterial')
    emit_l = nt_l.nodes.new('ShaderNodeEmission')
    ao_l = nt_l.nodes.new('ShaderNodeAmbientOcclusion')
    ao_l.samples = 16
    ao_l.inputs['Distance'].default_value = 0.60
    ao_l.only_local = True
    tex_l = nt_l.nodes.new('ShaderNodeTexImage')
    tex_l.image = ao_img
    nt_l.links.new(ao_l.outputs['AO'], emit_l.inputs['Color'])
    nt_l.links.new(emit_l.outputs['Emission'], out_l.inputs['Surface'])
    nt_l.nodes.active = tex_l

    for o in valid:
        saved_mats[o.name] = list(o.data.materials)
        o.data.materials.clear()
        o.data.materials.append(ao_mat_local if o.name in local_only_names else ao_mat_global)

    bpy.ops.object.select_all(action='DESELECT')
    for o in valid:
        o.select_set(True)
    bpy.context.view_layer.objects.active = valid[0]
    bpy.ops.object.bake(type='EMIT')

    ao_path = os.path.join(OUT_DIR, "biofuel_factory_ao.png")
    ao_img.filepath_raw = ao_path
    ao_img.file_format = 'PNG'
    ao_img.save()

    for o in valid:
        o.data.materials.clear()
        for m in saved_mats[o.name]:
            o.data.materials.append(m)

    bpy.data.materials.remove(ao_mat_global, do_unlink=True)
    bpy.data.materials.remove(ao_mat_local, do_unlink=True)


def build_biofuel_factory():
    clear_scene()

    # Materials (node lookup by type inside make_preview_mat)
    mat_iron = make_preview_mat("Mat_CastIron", (0.20, 0.22, 0.24), metallic=0.74, roughness=0.52)
    mat_steel = make_preview_mat("Mat_WeatheredSteel", (0.58, 0.62, 0.64), metallic=0.80, roughness=0.40)
    mat_hull = make_preview_mat("Mat_Hull", (0.30, 0.41, 0.26), metallic=0.16, roughness=0.50)
    mat_copper = make_preview_mat("Mat_Copper", (0.78, 0.46, 0.24), metallic=0.88, roughness=0.30)
    mat_brass = make_preview_mat("Mat_Brass", (0.82, 0.64, 0.24), metallic=0.86, roughness=0.30)
    mat_amber_pipe = make_preview_mat("Mat_FuelPipeAmber", (0.76, 0.46, 0.12), metallic=0.24, roughness=0.46)
    mat_wood = make_preview_mat("Mat_WoodTrim", (0.46, 0.31, 0.18), metallic=0.02, roughness=0.84)
    mat_dark = make_preview_mat("Mat_DarkHardware", (0.14, 0.15, 0.17), metallic=0.68, roughness=0.56)
    mat_red = make_preview_mat("Mat_PaintRed", (0.78, 0.16, 0.14), metallic=0.18, roughness=0.46)
    mat_green = make_preview_mat("Mat_PaintGreen", (0.18, 0.58, 0.26), metallic=0.18, roughness=0.46)
    mat_yellow = make_preview_mat("Mat_PaintYellow", (0.86, 0.66, 0.14), metallic=0.16, roughness=0.46)
    mat_dial = make_preview_mat("Mat_Dial", (0.90, 0.88, 0.82), metallic=0.05, roughness=0.38)

    mat_led = make_preview_mat("Mat_StatusLed", (0.18, 0.88, 0.34), metallic=0.08, roughness=0.14)
    mat_bio_fill = make_preview_mat("Mat_BiomassFill", (0.36, 0.56, 0.18), metallic=0.0, roughness=0.35)
    mat_honey_fill = make_preview_mat("Mat_HoneyFill", (0.94, 0.68, 0.10), metallic=0.0, roughness=0.18)
    mat_fuel_fill = make_preview_mat("Mat_FuelFill", (0.88, 0.42, 0.08), metallic=0.0, roughness=0.14)
    mat_glass = make_preview_mat("Mat_SightGlass", (0.84, 0.92, 0.94), metallic=0.0, roughness=0.08)
    mat_term_red = make_preview_mat("Mat_RedTerminal", (0.86, 0.18, 0.15), metallic=0.40, roughness=0.38)
    mat_term_blue = make_preview_mat("Mat_BlueTerminal", (0.16, 0.44, 0.88), metallic=0.40, roughness=0.38)

    unbaked_mats = {
        "Mat_StatusLed", "Mat_BiomassFill", "Mat_HoneyFill", "Mat_FuelFill",
        "Mat_SightGlass", "Mat_RedTerminal", "Mat_BlueTerminal",
    }

    part_mat_remap = {
        "Mat_CastIron": mat_iron,
        "Mat_Steel": mat_steel,
        "Mat_WeatheredSteel": mat_steel,
        "Mat_Hull": mat_hull,
        "Mat_HullTeal": mat_hull,
        "Mat_Copper": mat_copper,
        "Mat_Brass": mat_brass,
        "Mat_Wood": mat_wood,
        "Mat_WoodTrim": mat_wood,
        "Mat_DarkHardware": mat_dark,
        "Mat_Rubber": mat_dark,
        "Mat_PaintRed": mat_red,
        "Mat_PaintGreen": mat_green,
        "Mat_PaintYellow": mat_yellow,
        "Mat_HazardYellow": mat_yellow,
        "Mat_Dial": mat_dial,
        "Mat_StatusLed": mat_led,
        "Mat_RedTerminal": mat_term_red,
        "Mat_BlueTerminal": mat_term_blue,
    }

    bake_objs = []
    local_only_names = set()
    rig_entries = []

    # =========================================================================
    # 1. HEAVY 3x3 STEEL SKID FRAME + DRIFTWOOD DECKING (Blender X,Y in [-2.05, 2.05])
    # =========================================================================
    bm_skid = bmesh.new()
    # Outer perimeter I-beams
    add_box(bm_skid, (0.0, -1.96, 0.10), (4.06, 0.18, 0.20))
    add_box(bm_skid, (0.0,  1.96, 0.10), (4.06, 0.18, 0.20))
    add_box(bm_skid, (-1.96, 0.0, 0.10), (0.18, 3.74, 0.20))
    add_box(bm_skid, ( 1.96, 0.0, 0.10), (0.18, 3.74, 0.20))
    # Cross beams
    for cy in (-0.95, 0.0, 0.95):
        add_box(bm_skid, (0.0, cy, 0.10), (3.76, 0.14, 0.18))
    for cx in (-1.05, 0.15, 1.05):
        add_box(bm_skid, (cx, 0.0, 0.10), (0.14, 3.76, 0.18))
    # Corner mounting pads & bolts
    for cx in (-1.94, 1.94):
        for cy in (-1.94, 1.94):
            add_box(bm_skid, (cx, cy, 0.03), (0.30, 0.30, 0.06))
            add_bolt(bm_skid, (cx, cy, 0.21), 0.024, 0.020)
    bake_objs.append(create_mesh_obj("BioFac_SkidFrame", bm_skid, mat_iron))

    bm_deck = bmesh.new()
    # Slatted driftwood catwalk planks on top of skid
    for i in range(13):
        py = -1.80 + i * 0.30
        add_box(bm_deck, (0.0, py, 0.215), (3.72, 0.24, 0.035))
    bake_objs.append(create_mesh_obj("BioFac_WoodDeck", bm_deck, mat_wood))

    # =========================================================================
    # 2. PRIMARY HORIZONTAL FERMENTATION VESSEL (Olive Industrial Hull)
    #    Unity (-0.35, 1.32, -0.55) -> Blender (+0.35, +0.55, 1.28)
    # =========================================================================
    fx, fy, fz = 0.35, 0.55, 1.28
    bm_ferm = bmesh.new()
    # Main horizontal cylinder along X
    add_cyl(bm_ferm, (fx, fy, fz), 0.78, 0.78, 2.30, segs=32, rot_euler=(0.0, math.pi * 0.5, 0.0))
    # Dished end caps
    add_cyl(bm_ferm, (fx - 1.22, fy, fz), 0.76, 0.56, 0.18, segs=32, rot_euler=(0.0, math.pi * 0.5, 0.0))
    add_cyl(bm_ferm, (fx + 1.22, fy, fz), 0.56, 0.76, 0.18, segs=32, rot_euler=(0.0, math.pi * 0.5, 0.0))
    # Top inspection turret / agitator housing
    add_cyl(bm_ferm, (fx, fy, fz + 0.84), 0.34, 0.34, 0.32, segs=24)
    bake_objs.append(create_mesh_obj("BioFac_FermenterVessel", bm_ferm, mat_hull, smooth=True))

    # Fermenter steel cradle saddles, reinforcing bands & bolted hatches
    bm_ferm_hw = bmesh.new()
    for sx in (fx - 0.85, fx, fx + 0.85):
        # Reinforcing ring
        add_cyl(bm_ferm_hw, (sx, fy, fz), 0.815, 0.815, 0.075, segs=32, rot_euler=(0.0, math.pi * 0.5, 0.0))
        if sx != fx:
            # Heavy steel saddle legs down to deck
            add_box(bm_ferm_hw, (sx, fy, 0.56), (0.16, 1.28, 0.68))
            add_box(bm_ferm_hw, (sx, fy - 0.56, 0.25), (0.28, 0.24, 0.06))
            add_box(bm_ferm_hw, (sx, fy + 0.56, 0.25), (0.28, 0.24, 0.06))
    # Top turret flange + ring bolts
    add_cyl(bm_ferm_hw, (fx, fy, fz + 1.00), 0.40, 0.40, 0.05, segs=24)
    for k in range(10):
        a = 2.0 * math.pi * k / 10
        add_bolt(bm_ferm_hw, (fx + 0.35 * math.cos(a), fy + 0.35 * math.sin(a), fz + 1.035), 0.018, 0.018)
    # Dual intake hoppers/chutes connecting Left (+X=2.10, Y=0.75) & Right (-X=-2.10, Y=0.75) to fermenter
    add_box(bm_ferm_hw, (1.68, 0.72, 0.96), (0.48, 0.56, 0.52), rot_euler=(0.0, -0.35, 0.0))
    add_box(bm_ferm_hw, (-1.15, 0.72, 0.96), (0.86, 0.48, 0.42), rot_euler=(0.0, 0.24, 0.0))
    bake_objs.append(create_mesh_obj("BioFac_FermenterHardware", bm_ferm_hw, mat_iron))

    # Rotating Agitator Rotor (top vertical shaft + flywheel blades above turret)
    agit_origin = (fx, fy, fz + 1.16)
    bm_agit = bmesh.new()
    add_cyl(bm_agit, (fx, fy, fz + 1.18), 0.075, 0.075, 0.36, segs=18)
    add_hollow_ring_z(bm_agit, (fx, fy, fz + 1.24), 0.32, 0.25, 0.06, segs=24)
    for k in range(4):
        a = k * math.pi * 0.5
        add_box(bm_agit, (fx + 0.14 * math.cos(a), fy + 0.14 * math.sin(a), fz + 1.24), (0.28, 0.05, 0.045), rot_euler=(0.0, 0.0, a))
    agit_obj = create_mesh_obj("AgitatorRotor", bm_agit, mat_brass, smooth=True, origin=agit_origin)
    bake_objs.append(agit_obj)
    local_only_names.add("AgitatorRotor")

    # =========================================================================
    # 3. ELEVATED HONEY METERING TANK (Front-center-left above fermenter)
    #    Blender (-0.30, -0.58, 1.35)
    # =========================================================================
    hx, hy, hz = -0.30, -0.58, 1.48
    bm_honey_tank = bmesh.new()
    add_cyl(bm_honey_tank, (hx, hy, hz), 0.36, 0.36, 0.92, segs=24)
    add_cyl(bm_honey_tank, (hx, hy, hz - 0.56), 0.12, 0.36, 0.22, segs=24)
    add_cyl(bm_honey_tank, (hx, hy, hz + 0.52), 0.38, 0.28, 0.14, segs=24)
    bake_objs.append(create_mesh_obj("BioFac_HoneyTank", bm_honey_tank, mat_steel, smooth=True))

    bm_honey_frame = bmesh.new()
    for dx in (-0.32, 0.32):
        for dy in (-0.32, 0.32):
            add_box(bm_honey_frame, (hx + dx, hy + dy, 0.72), (0.065, 0.065, 1.04))
    add_box(bm_honey_frame, (hx, hy, 1.02), (0.76, 0.76, 0.06))
    bake_objs.append(create_mesh_obj("BioFac_HoneySupport", bm_honey_frame, mat_iron))

    # =========================================================================
    # 4. DISTILLATION COLUMN + HELICAL COPPER CONDENSER + EXHAUST STACK
    #    Unity (+1.25, Y, -0.95) -> Blender (-1.25, +0.95, Z)
    # =========================================================================
    dx, dy = -1.25, 0.95
    bm_col = bmesh.new()
    add_cyl(bm_col, (dx, dy, 1.38), 0.42, 0.42, 2.24, segs=28)
    add_cyl(bm_col, (dx, dy, 2.58), 0.42, 0.20, 0.22, segs=28)
    # Exhaust chimney
    add_cyl(bm_col, (dx, dy, 2.95), 0.13, 0.15, 0.62, segs=20)
    # Tier flange rings
    for tz in (0.65, 1.25, 1.85, 2.45):
        add_cyl(bm_col, (dx, dy, tz), 0.46, 0.46, 0.055, segs=28)
    bake_objs.append(create_mesh_obj("BioFac_DistillColumn", bm_col, mat_steel, smooth=True))

    bm_copper = bmesh.new()
    # Helical copper condenser coil wrapping the upper distillation tower
    add_helix_tube(bm_copper, (dx, dy), 1.30, 2.38, helix_r=0.49, tube_r=0.036, turns=4.5, steps=88, radial_segs=10)
    # Vapor bridge pipe from fermenter turret to distillation tower
    add_pipe_segment(bm_copper, (fx - 0.10, fy, fz + 0.92), (fx - 0.10, fy + 0.40, 2.35), 0.07)
    add_pipe_segment(bm_copper, (fx - 0.10, fy + 0.40, 2.35), (dx, dy, 2.35), 0.07)
    # Honey feed pipe from honey tank bottom into fermenter
    add_pipe_segment(bm_copper, (hx, hy, hz - 0.65), (hx, fy - 0.25, hz - 0.65), 0.045)
    add_pipe_segment(bm_copper, (hx, fy - 0.25, hz - 0.65), (hx, fy - 0.25, fz + 0.40), 0.045)
    # Liquid fuel transfer line from distillation column to front-left bottling bay
    add_pipe_segment(bm_copper, (dx, dy - 0.42, 0.62), (0.75, dy - 0.42, 0.62), 0.05)
    add_pipe_segment(bm_copper, (0.75, dy - 0.42, 0.62), (0.75, -1.15, 0.62), 0.05)
    bake_objs.append(create_mesh_obj("BioFac_CopperPiping", bm_copper, mat_copper, smooth=True))

    # =========================================================================
    # 5. REAR STANDARD FUEL PIPE FLANGE (Unity (0, 0.14, -2.25) -> Blender (0, +2.25, 0.14))
    # =========================================================================
    bm_fuel_pipe = bmesh.new()
    # Horizontal pipe run from distillation column bottom to rear centerline flange
    add_pipe_segment(bm_fuel_pipe, (dx, dy + 0.35, 0.38), (0.0, 1.55, 0.38), 0.062)
    add_pipe_segment(bm_fuel_pipe, (0.0, 1.55, 0.38), (0.0, 1.55, 0.14), 0.062)
    add_pipe_segment(bm_fuel_pipe, (0.0, 1.55, 0.14), (0.0, 2.25, 0.14), 0.066)
    # Standard flange face flush with rear boundary Y = +2.25
    add_cyl(bm_fuel_pipe, (0.0, 2.22, 0.14), 0.135, 0.135, 0.055, segs=20, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    for k in range(6):
        a = 2.0 * math.pi * k / 6
        add_bolt(bm_fuel_pipe, (0.105 * math.cos(a), 2.19, 0.14 + 0.105 * math.sin(a)), 0.014, 0.025, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    bake_objs.append(create_mesh_obj("BioFac_RearFuelFlange", bm_fuel_pipe, mat_amber_pipe, smooth=True))

    # =========================================================================
    # 6. FRONT-LEFT BOTTLING BAY & TRIPLE SIGHT-GLASS HOUSING
    #    Unity (-0.75, Y, +1.28) -> Blender (+0.75, -1.28, Z)
    # =========================================================================
    bx, by = 0.75, -1.25
    bm_bottle = bmesh.new()
    # Bottling manifold cabinet + dispensing arch over output belt
    add_box(bm_bottle, (bx, by, 0.68), (1.36, 0.88, 0.92))
    add_box(bm_bottle, (bx, by - 0.18, 1.28), (1.12, 0.52, 0.32))
    # Dispensing nozzle frame
    add_cyl(bm_bottle, (bx, by - 0.32, 1.05), 0.08, 0.05, 0.24, segs=16)
    # Sight-glass frame backing plate facing front (-Y)
    add_box(bm_bottle, (bx + 0.42, by - 0.45, 1.08), (0.64, 0.08, 0.96))
    # Top & bottom brass end-caps for the 3 sight-glass tubes
    for sx_off in (-0.20, 0.0, 0.20):
        tx = bx + 0.42 + sx_off
        ty = by - 0.52
        add_cyl(bm_bottle, (tx, ty, 0.64), 0.058, 0.058, 0.05, segs=18)
        add_cyl(bm_bottle, (tx, ty, 1.50), 0.058, 0.058, 0.05, segs=18)
    bake_objs.append(create_mesh_obj("BioFac_BottlingBay", bm_bottle, mat_dark))

    # =========================================================================
    # 7. REUSABLE COMMON PARTS (Conveyor Portals, Modular Console, Motor, Gauges, Power Block)
    # =========================================================================
    # 7a. Left Universal Intake Portal (Unity (-2.10, 0.65, -0.75) -X -> Blender (+2.10, +0.75, 0.65) +X)
    bake_objs.extend(append_common_part(
        "conveyor_portal.blend",
        "BioFac_Portal_IntakeLeft",
        location=(2.05, 0.75, 0.65),
        rotation_euler=(0.0, 0.0, math.pi * 0.5),
        scale=(1.0, 1.0, 1.0),
        material_remap=part_mat_remap,
        fallback_mat=mat_iron,
    ))
    # 7b. Right Universal Intake Portal (Unity (+2.10, 0.65, -0.75) +X -> Blender (-2.10, +0.75, 0.65) -X)
    bake_objs.extend(append_common_part(
        "conveyor_portal.blend",
        "BioFac_Portal_IntakeRight",
        location=(-2.05, 0.75, 0.65),
        rotation_euler=(0.0, 0.0, -math.pi * 0.5),
        scale=(1.0, 1.0, 1.0),
        material_remap=part_mat_remap,
        fallback_mat=mat_iron,
    ))
    # 7c. Front-Left Bottled Fuel Output Portal (Unity (-0.75, 0.65, +2.10) +Z -> Blender (+0.75, -2.10, 0.65) -Y)
    bake_objs.extend(append_common_part(
        "conveyor_portal.blend",
        "BioFac_Portal_FuelOut",
        location=(0.75, -2.05, 0.65),
        rotation_euler=(0.0, 0.0, 0.0),
        scale=(1.0, 1.0, 1.0),
        material_remap=part_mat_remap,
        fallback_mat=mat_iron,
    ))
    # 7d. Front-Right Modular Control Console (Unity (+1.25, 0, +1.48) -> Blender (-1.25, -1.48, 0.22))
    c_bake, _c_dyn = build_modular_control_console(
        "BioFac_Console",
        location=(-1.25, -1.48, 0.22),
        material_remap=part_mat_remap,
        fallback_mat=mat_iron,
        seed_base=29056,
        distort_scale=0.30,
        breaker_side="-x",
        include_beacon=False,
        include_led_bar=True,
        unbaked_mat_names=unbaked_mats,
        rig_out=rig_entries,
    )
    bake_objs.extend(c_bake)

    # 7e. Agitator Electric Drive Motor
    bake_objs.extend(append_common_part(
        "electric_motor.blend",
        "BioFac_DriveMotor",
        location=(fx + 0.58, fy - 0.52, 0.48),
        rotation_euler=(0.0, 0.0, math.pi * 0.5),
        scale=(0.90, 0.90, 0.90),
        material_remap=part_mat_remap,
        fallback_mat=mat_hull,
        distort=0.18,
        seed=29057,
    ))

    # 7f. Analog Pressure Gauges on Fermenter & Distillation Column
    for g_idx, g_loc in enumerate([
        (fx - 0.55, fy - 0.80, fz + 0.18),
        (dx, dy - 0.46, 1.62),
    ]):
        bake_objs.extend(append_common_part(
            "gauge_round_analog.blend",
            f"BioFac_Gauge_{g_idx}",
            location=g_loc,
            rotation_euler=(0.0, 0.0, 0.0),
            scale=(0.95, 0.95, 0.95),
            material_remap=part_mat_remap,
            fallback_mat=mat_brass,
            distort=0.15,
            seed=29060 + g_idx,
            rig_out=rig_entries,
        ))

    # 7g. Front-Right Power Terminal Block (Unity (+1.55, 0.27, +2.02) -> Blender (-1.55, -2.02, 0.24))
    term_objs = append_common_part(
        "terminal_power_block.blend",
        "BioFac_PowerTerm",
        location=(-1.55, -1.96, 0.24),
        rotation_euler=(0.0, 0.0, 0.0),
        scale=(0.68, 0.68, 0.68),
        material_remap=part_mat_remap,
        fallback_mat=mat_iron,
    )
    for o in term_objs:
        mat_names = {m.name for m in o.data.materials if m}
        if not (mat_names & unbaked_mats):
            bake_objs.append(o)

    # =========================================================================
    # 8. DYNAMIC PARTS (OUTSIDE AO PACKING — CLEAN UNIT UV0, BOTTOM PIVOT!)
    # =========================================================================
    # Three vertical sight-glass liquid columns: Biomass (left), Honey (mid), Biofuel (right)
    bar_specs = [
        ("BiomassLevelBar", bx + 0.42 - 0.20, mat_bio_fill),
        ("HoneyLevelBar",   bx + 0.42,        mat_honey_fill),
        ("FuelLevelBar",    bx + 0.42 + 0.20, mat_fuel_fill),
    ]
    bar_z0 = 0.66
    bar_h = 0.82
    ty = by - 0.52
    for b_name, tx, b_mat in bar_specs:
        bm_bar = bmesh.new()
        add_cyl(bm_bar, (tx, ty, bar_z0 + bar_h * 0.5), 0.036, 0.036, bar_h, segs=20)
        create_mesh_obj(b_name, bm_bar, b_mat, smooth=True, edge_split_deg=38.0, unit_uv=True, origin=(tx, ty, bar_z0))

        bm_gl = bmesh.new()
        add_cyl(bm_gl, (tx, ty, bar_z0 + bar_h * 0.5), 0.048, 0.048, bar_h + 0.04, segs=20)
        create_mesh_obj(b_name + "_Glass", bm_gl, mat_glass, smooth=True, edge_split_deg=38.0, unit_uv=True)

    # Status LED dome atop bottling cabinet
    bm_led = bmesh.new()
    add_uv_sphere(bm_led, (bx + 0.42, by - 0.42, 1.62), 0.055, u_segs=20, v_segs=14)
    create_mesh_obj("StatusLed", bm_led, mat_led, smooth=True, edge_split_deg=None, unit_uv=True)

    # =========================================================================
    # 9. BAKE AO -> SAVE .BLEND -> EXPORT .OBJ + INSTRUMENTS MANIFEST
    # =========================================================================
    bake_ao_map(bake_objs, local_only_names)

    blend_path = os.path.join(OUT_DIR, "biofuel_factory.blend")
    obj_path = os.path.join(OUT_DIR, "biofuel_factory.obj")
    bpy.ops.wm.save_as_mainfile(filepath=blend_path)

    bpy.ops.object.select_all(action='SELECT')
    bpy.ops.wm.obj_export(
        filepath=obj_path,
        export_selected_objects=True,
        export_uv=True,
        export_normals=True,
        export_materials=True,
        export_triangulated_mesh=True,
        forward_axis='NEGATIVE_Z',
        up_axis='Y',
    )

    manifest_path = os.path.join(OUT_DIR, "biofuel_factory_instruments.txt")
    write_instrument_manifest(manifest_path, rig_entries)

    total_tris = sum(len(o.data.polygons) for o in bpy.data.objects if o.type == 'MESH')
    print(f"[BiofuelFactory] Exported {obj_path} (parts={len(bpy.data.objects)}, total_tris={total_tris}, rigs={len(rig_entries)})")


if __name__ == "__main__":
    build_biofuel_factory()
