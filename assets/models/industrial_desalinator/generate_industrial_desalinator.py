import bpy
import bmesh
import math
import os
import sys
import time
from mathutils import Vector, Matrix, Euler

OUT_DIR = r"C:\Users\77578\.gemini\antigravity\scratch\Industrial Raft\assets\models\industrial_desalinator"
PARTS_DIR = os.path.join(OUT_DIR, "parts")
COMMON_PARTS_DIR = r"C:\Users\77578\.gemini\antigravity\scratch\Industrial Raft\assets\models\common_parts"
os.makedirs(OUT_DIR, exist_ok=True)
if COMMON_PARTS_DIR not in sys.path:
    sys.path.insert(0, COMMON_PARTS_DIR)
from parts_lib import (
    append_common_part,
    build_modular_control_console,
    render_part_preview,
    write_instrument_manifest,
)

# =============================================================================
# Industrial Raft — 2x2 High-Detail Modular Industrial RO Desalinator (29045) v3
#   Modular Sub-Assembly Pipeline:
#     - 4x parts/ro_pressure_vessel.blend
#     - 1x parts/sand_media_filter.blend
#     - 1x parts/cartridge_security_filter.blend
#     - 1x parts/multistage_booster_pump.blend
#     - 1x parts/armored_sight_glass.blend
#     - 4x parts/gate_valve.blend
#     - common_parts: modular control console, electric_motor, 3x gauge_round_analog, terminal_power_block
#   Exact Unchanged Ports:
#     - Rear-Right Freshwater Outlet Flange: Unity (+0.75, 0.14, -1.50) <-> Blender (-0.75, +1.50, 0.14)
#     - Front-Right Power Terminal Block: Blender (-0.78, -1.24, 0.24), scale 0.68
# =============================================================================
BAKE_RES = 1024


def clear_scene():
    for obj in list(bpy.data.objects):
        bpy.data.objects.remove(obj, do_unlink=True)
    for mesh in list(bpy.data.meshes):
        bpy.data.meshes.remove(mesh, do_unlink=True)
    for mat in list(bpy.data.materials):
        bpy.data.materials.remove(mat, do_unlink=True)
    for img in list(bpy.data.images):
        bpy.data.images.remove(img, do_unlink=True)
    for light in list(bpy.data.lights):
        bpy.data.lights.remove(light, do_unlink=True)
    for cam in list(bpy.data.cameras):
        bpy.data.cameras.remove(cam, do_unlink=True)


def srgb_to_linear(c):
    c = max(0.0, min(1.0, float(c)))
    return c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4


def make_mat(name, base_color, metallic=0.2, roughness=0.55, emission=None, alpha=1.0):
    mat = bpy.data.materials.new(name=name)
    mat.use_nodes = True
    nt = mat.node_tree
    bsdf = next((n for n in nt.nodes if n.type == 'BSDF_PRINCIPLED'), None)
    if bsdf:
        bsdf.inputs["Base Color"].default_value = (
            srgb_to_linear(base_color[0]),
            srgb_to_linear(base_color[1]),
            srgb_to_linear(base_color[2]),
            1.0,
        )
        bsdf.inputs["Metallic"].default_value = metallic
        bsdf.inputs["Roughness"].default_value = roughness
        if "Alpha" in bsdf.inputs:
            bsdf.inputs["Alpha"].default_value = alpha
        if emission is not None and "Emission Color" in bsdf.inputs:
            bsdf.inputs["Emission Color"].default_value = (
                srgb_to_linear(emission[0]),
                srgb_to_linear(emission[1]),
                srgb_to_linear(emission[2]),
                1.0,
            )
            if "Emission Strength" in bsdf.inputs:
                bsdf.inputs["Emission Strength"].default_value = 2.0
    return mat


def make_ao_bake_mat(ao_image):
    mat = bpy.data.materials.new(name="__AO_BAKE_MAT__")
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    bsdf.inputs["Base Color"].default_value = (1.0, 1.0, 1.0, 1.0)
    bsdf.inputs["Roughness"].default_value = 1.0
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
    tex = nt.nodes.new("ShaderNodeTexImage")
    tex.image = ao_image
    nt.nodes.active = tex
    return mat


def add_box(bm, center, size, rot_euler=(0.0, 0.0, 0.0)):
    mat = (
        Matrix.Translation(Vector(center))
        @ Euler(rot_euler, 'XYZ').to_matrix().to_4x4()
        @ Matrix.Diagonal((size[0], size[1], size[2], 1.0))
    )
    bmesh.ops.create_cube(bm, size=1.0, matrix=mat)


def add_cyl(bm, center, r1, r2, depth, segs=24, rot_euler=(0.0, 0.0, 0.0), cap_ends=True):
    mat = (
        Matrix.Translation(Vector(center))
        @ Euler(rot_euler, 'XYZ').to_matrix().to_4x4()
    )
    bmesh.ops.create_cone(
        bm,
        cap_ends=cap_ends,
        cap_tris=False,
        segments=segs,
        radius1=r1,
        radius2=r2,
        depth=depth,
        matrix=mat,
    )


def add_bolt(bm, center, radius=0.010, height=0.012, rot_euler=(0.0, 0.0, 0.0)):
    add_cyl(bm, center, radius, radius, height, segs=6, rot_euler=rot_euler)


def add_uv_sphere(bm, center, radius, u_segs=24, v_segs=14, scale=(1.0, 1.0, 1.0)):
    mat = (
        Matrix.Translation(Vector(center))
        @ Matrix.Diagonal((scale[0], scale[1], scale[2], 1.0))
    )
    bmesh.ops.create_uvsphere(bm, u_segments=u_segs, v_segments=v_segs, radius=radius, matrix=mat)


def add_ibeam_x(bm, center, length, height=0.11, width=0.085, flange_t=0.016, web_t=0.018):
    """True structural H/I-beam running along X."""
    cx, cy, cz = center
    add_box(bm, (cx, cy, cz + height * 0.5 - flange_t * 0.5), (length, width, flange_t))
    add_box(bm, (cx, cy, cz - height * 0.5 + flange_t * 0.5), (length, width, flange_t))
    add_box(bm, (cx, cy, cz), (length, web_t, height - flange_t * 1.8))


def add_ibeam_y(bm, center, length, height=0.11, width=0.085, flange_t=0.016, web_t=0.018):
    """True structural H/I-beam running along Y."""
    cx, cy, cz = center
    add_box(bm, (cx, cy, cz + height * 0.5 - flange_t * 0.5), (width, length, flange_t))
    add_box(bm, (cx, cy, cz - height * 0.5 + flange_t * 0.5), (width, length, flange_t))
    add_box(bm, (cx, cy, cz), (web_t, length, height - flange_t * 1.8))


def add_hcolumn_z(bm, center, height, size=0.084, flange_t=0.015, web_t=0.016):
    """True structural H-section vertical column along Z."""
    cx, cy, cz = center
    add_box(bm, (cx - size * 0.5 + flange_t * 0.5, cy, cz), (flange_t, size, height))
    add_box(bm, (cx + size * 0.5 - flange_t * 0.5, cy, cz), (flange_t, size, height))
    add_box(bm, (cx, cy, cz), (size - flange_t * 1.8, web_t, height))


def add_pipe_segment(bm, p0, p1, radius, segs=18):
    v0 = Vector(p0)
    v1 = Vector(p1)
    dv = v1 - v0
    length = dv.length
    if length < 1e-5:
        return
    mid = (v0 + v1) * 0.5
    quat = Vector((0.0, 0.0, 1.0)).rotation_difference(dv.normalized())
    mat = Matrix.Translation(mid) @ quat.to_matrix().to_4x4()
    bmesh.ops.create_cone(
        bm,
        cap_ends=True,
        cap_tris=False,
        segments=segs,
        radius1=radius,
        radius2=radius,
        depth=length,
        matrix=mat,
    )


def add_swept_pipe_polyline(bm, pts, radius, segs=18, bend_radius=None, bend_steps=6, add_collars=True):
    """Build an industrial pipe run with smooth circular-arc swept elbows."""
    if len(pts) < 2:
        return
    if bend_radius is None:
        bend_radius = radius * 2.1

    vecs = [Vector(p) for p in pts]
    spine = [vecs[0]]

    for i in range(1, len(vecs) - 1):
        p_prev = vecs[i - 1]
        p_curr = vecs[i]
        p_next = vecs[i + 1]
        d_in = p_curr - p_prev
        d_out = p_next - p_curr
        len_in = d_in.length
        len_out = d_out.length
        if len_in < 1e-5 or len_out < 1e-5:
            continue
        u_in = d_in.normalized()
        u_out = d_out.normalized()
        dot = max(-0.999, min(0.999, u_in.dot(u_out)))
        if dot > 0.995:
            spine.append(p_curr)
            continue

        br = min(bend_radius, len_in * 0.42, len_out * 0.42)
        t_start = p_curr - u_in * br
        t_end = p_curr + u_out * br

        for s in range(bend_steps + 1):
            t = s / float(bend_steps)
            omt = 1.0 - t
            pt = (omt * omt) * t_start + (2.0 * omt * t) * p_curr + (t * t) * t_end
            spine.append(pt)

    spine.append(vecs[-1])

    rings = []
    prev_tangent = None
    prev_normal = None
    for idx in range(len(spine)):
        if idx == 0:
            tang = (spine[1] - spine[0]).normalized()
        elif idx == len(spine) - 1:
            tang = (spine[-1] - spine[-2]).normalized()
        else:
            d0 = (spine[idx] - spine[idx - 1]).normalized()
            d1 = (spine[idx + 1] - spine[idx]).normalized()
            tang = (d0 + d1)
            tang = tang.normalized() if tang.length > 1e-5 else d0

        if prev_normal is None:
            up = Vector((0.0, 0.0, 1.0)) if abs(tang.z) < 0.9 else Vector((1.0, 0.0, 0.0))
            norm = tang.cross(up).normalized()
        else:
            rot_q = prev_tangent.rotation_difference(tang)
            norm = (rot_q @ prev_normal)
            norm = (norm - tang * norm.dot(tang))
            if norm.length < 1e-5:
                up = Vector((0.0, 0.0, 1.0)) if abs(tang.z) < 0.9 else Vector((1.0, 0.0, 0.0))
                norm = tang.cross(up).normalized()
            else:
                norm.normalize()

        binorm = tang.cross(norm).normalized()
        ring_verts = []
        for s in range(segs):
            a = 2.0 * math.pi * s / segs
            v_pos = spine[idx] + (norm * math.cos(a) + binorm * math.sin(a)) * radius
            ring_verts.append(bm.verts.new(v_pos))
        rings.append(ring_verts)
        prev_tangent = tang
        prev_normal = norm

    for r_i in range(len(rings) - 1):
        r0 = rings[r_i]
        r1 = rings[r_i + 1]
        for s in range(segs):
            s_next = (s + 1) % segs
            bm.faces.new((r0[s], r0[s_next], r1[s_next], r1[s]))

    bm.faces.new(list(reversed(rings[0])))
    bm.faces.new(rings[-1])

    if add_collars:
        for i in range(1, len(vecs) - 1):
            p_prev, p_curr, p_next = vecs[i - 1], vecs[i], vecs[i + 1]
            d_in = p_curr - p_prev
            d_out = p_next - p_curr
            if d_in.length < 0.12 or d_out.length < 0.12:
                continue
            u_in = d_in.normalized()
            u_out = d_out.normalized()
            if u_in.dot(u_out) > 0.995:
                continue
            br = min(bend_radius, d_in.length * 0.42, d_out.length * 0.42)
            for p_col, dir_v in ((p_curr - u_in * (br + 0.012), u_in), (p_curr + u_out * (br + 0.012), u_out)):
                quat = Vector((0.0, 0.0, 1.0)).rotation_difference(dir_v)
                mat = Matrix.Translation(p_col) @ quat.to_matrix().to_4x4()
                bmesh.ops.create_cone(
                    bm,
                    cap_ends=True,
                    cap_tris=False,
                    segments=segs,
                    radius1=radius * 1.24,
                    radius2=radius * 1.24,
                    depth=0.022,
                    matrix=mat,
                )


def add_flange_ring(bm, center, radius, thickness=0.032, bolt_count=6, rot_euler=(0.0, 0.0, 0.0), bolt_r=0.010):
    add_cyl(bm, center, radius, radius, thickness, segs=24, rot_euler=rot_euler)
    rot_m = Euler(rot_euler, 'XYZ').to_matrix()
    c_vec = Vector(center)
    b_rad = radius * 0.78
    for i in range(bolt_count):
        a = 2.0 * math.pi * i / bolt_count
        local_p = Vector((b_rad * math.cos(a), b_rad * math.sin(a), thickness * 0.52))
        world_p = c_vec + rot_m @ local_p
        add_bolt(bm, tuple(world_p), radius=bolt_r, height=bolt_r * 1.2, rot_euler=rot_euler)


def append_local_part(blend_filename, prefix, location=(0.0, 0.0, 0.0), rotation_euler=(0.0, 0.0, 0.0),
                      scale=(1.0, 1.0, 1.0), material_remap=None, fallback_mat=None):
    """Append all mesh objects from a bespoke sub-assembly .blend in PARTS_DIR and bake transform into vertices."""
    blend_path = os.path.join(PARTS_DIR, blend_filename)
    if not os.path.isfile(blend_path):
        raise FileNotFoundError(f"Missing sub-assembly blend: {blend_path}")

    with bpy.data.libraries.load(blend_path, link=False) as (data_from, data_to):
        data_to.objects = list(data_from.objects)

    xf = (
        Matrix.Translation(Vector(location))
        @ Euler(rotation_euler, 'XYZ').to_matrix().to_4x4()
        @ Matrix.Diagonal((scale[0], scale[1], scale[2], 1.0))
    )

    appended = []
    for obj in data_to.objects:
        if obj is None or obj.type != 'MESH':
            if obj is not None:
                bpy.data.objects.remove(obj, do_unlink=True)
            continue

        bpy.context.collection.objects.link(obj)
        obj.name = f"{prefix}_{obj.name}"
        obj.data = obj.data.copy()
        obj.data.name = f"{obj.name}_Mesh"

        # Bake world transform into mesh data so OBJ export has clean Identity object transforms
        full_xf = xf @ obj.matrix_world
        obj.data.transform(full_xf)
        obj.matrix_world = Matrix.Identity(4)

        # Remap placeholder Mat_Part* materials to master machine materials
        if material_remap is not None:
            for slot_idx, mat in enumerate(obj.data.materials):
                if mat is None:
                    if fallback_mat is not None:
                        obj.data.materials[slot_idx] = fallback_mat
                    continue
                base_name = mat.name.split(".")[0]
                if base_name in material_remap:
                    obj.data.materials[slot_idx] = material_remap[base_name]
                elif fallback_mat is not None:
                    obj.data.materials[slot_idx] = fallback_mat

        appended.append(obj)

    return appended


def create_mesh_obj(name, bm, mat, smooth=True, bevel_width=0.0, bevel_segs=1, edge_split_deg=38.0, unit_uv=False):
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name + "_Mesh")
    bm.to_mesh(mesh)
    bm.free()

    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.data.materials.append(mat)

    if bevel_width > 0.0:
        bev = obj.modifiers.new(name="Bevel", type='BEVEL')
        bev.width = bevel_width
        bev.segments = bevel_segs
        bev.limit_method = 'ANGLE'
        bev.angle_limit = math.radians(32.0)
        bev.harden_normals = False
        bpy.context.view_layer.objects.active = obj
        bpy.ops.object.modifier_apply(modifier=bev.name)

    if smooth:
        for p in obj.data.polygons:
            p.use_smooth = True
        if edge_split_deg is not None:
            es = obj.modifiers.new(name="EdgeSplit", type='EDGE_SPLIT')
            es.use_edge_angle = True
            es.split_angle = math.radians(edge_split_deg)
            bpy.context.view_layer.objects.active = obj
            bpy.ops.object.modifier_apply(modifier=es.name)

    if unit_uv:
        uv_layer = obj.data.uv_layers.new(name="UVMap")
        for poly in obj.data.polygons:
            for li in poly.loop_indices:
                v = obj.data.vertices[obj.data.loops[li].vertex_index].co
                uv_layer.data[li].uv = (v.x * 0.5 + 0.5, v.z * 0.5 + 0.5)

    return obj


def bake_ao_map(bake_objs):
    scene = bpy.context.scene
    scene.render.engine = 'CYCLES'
    scene.cycles.device = 'CPU'
    scene.cycles.samples = 16
    scene.cycles.use_denoising = False
    scene.world.light_settings.distance = 1.65

    bpy.ops.object.select_all(action='DESELECT')
    for obj in bake_objs:
        obj.select_set(True)
    bpy.context.view_layer.objects.active = bake_objs[0]

    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(angle_limit=math.radians(66.0), island_margin=0.008, area_weight=0.0)
    bpy.ops.object.mode_set(mode='OBJECT')

    ao_img = bpy.data.images.new(name="IndustrialDesalinator_AO", width=BAKE_RES, height=BAKE_RES, alpha=False)
    ao_img.colorspace_settings.name = 'Non-Color'
    bake_mat = make_ao_bake_mat(ao_img)

    orig_mats = {}
    for obj in bake_objs:
        orig_mats[obj] = list(obj.data.materials)
        obj.data.materials.clear()
        obj.data.materials.append(bake_mat)

    print(f"[IndustrialDesalinator] Baking Cycles Contact AO Atlas ({BAKE_RES}x{BAKE_RES}) for {len(bake_objs)} objects...")
    t0 = time.time()
    bpy.ops.object.bake(type='AO', margin=6, use_clear=True)
    print(f"[IndustrialDesalinator] Baked AO in {time.time() - t0:.1f}s")

    ao_path = os.path.join(OUT_DIR, "industrial_desalinator_ao.png")
    ao_img.filepath_raw = ao_path
    ao_img.file_format = 'PNG'
    ao_img.save()

    for obj, mats in orig_mats.items():
        obj.data.materials.clear()
        for m in mats:
            obj.data.materials.append(m)


def build_industrial_desalinator():
    clear_scene()

    # Materials mapped 1:1 to ClientPrefabVisualDecorator.WaterLoop.cs
    mat_iron = make_mat("Mat_CastIron", (0.20, 0.22, 0.25), metallic=0.72, roughness=0.54)
    mat_vessel = make_mat("Mat_MembraneVessel", (0.76, 0.80, 0.84), metallic=0.56, roughness=0.38)
    mat_hull = make_mat("Mat_Hull", (0.15, 0.42, 0.50), metallic=0.24, roughness=0.46)
    mat_dark = make_mat("Mat_DarkHardware", (0.14, 0.16, 0.19), metallic=0.65, roughness=0.56)
    mat_pipe_blue = make_mat("Mat_WaterInletBlue", (0.18, 0.48, 0.68), metallic=0.26, roughness=0.42)
    mat_steel = make_mat("Mat_IntakeSteel", (0.46, 0.50, 0.54), metallic=0.78, roughness=0.44)
    mat_brass = make_mat("Mat_Brass", (0.80, 0.62, 0.24), metallic=0.86, roughness=0.30)
    mat_dial = make_mat("Mat_Dial", (0.90, 0.88, 0.82), metallic=0.05, roughness=0.38)
    mat_paint_red = make_mat("Mat_PaintRed", (0.78, 0.16, 0.14), metallic=0.18, roughness=0.44)
    mat_paint_green = make_mat("Mat_PaintGreen", (0.18, 0.58, 0.26), metallic=0.18, roughness=0.44)
    mat_paint_yellow = make_mat("Mat_PaintYellow", (0.86, 0.66, 0.14), metallic=0.16, roughness=0.46)
    mat_led = make_mat("Mat_StatusLed", (0.14, 0.90, 1.0), metallic=0.08, roughness=0.14, emission=(0.14, 0.90, 1.0))
    mat_water = make_mat("Mat_WaterFill", (0.16, 0.76, 0.96), metallic=0.05, roughness=0.14, emission=(0.04, 0.26, 0.38), alpha=0.84)
    mat_glass = make_mat("Mat_SightGlass", (0.82, 0.94, 0.98), metallic=0.05, roughness=0.08, alpha=0.22)
    mat_red_term = make_mat("Mat_RedTerminal", (0.86, 0.18, 0.15), metallic=0.40, roughness=0.38)
    mat_blue_term = make_mat("Mat_BlueTerminal", (0.16, 0.44, 0.88), metallic=0.40, roughness=0.38)

    bm_iron = bmesh.new()
    bm_dark = bmesh.new()
    bm_blue = bmesh.new()
    bm_steel = bmesh.new()
    bm_brass = bmesh.new()

    bake_objs = []

    # =========================================================================
    # 1. HEAVY STRUCTURAL H-BEAM SKID + GRATED WALKWAY + GUSSETED RO RACK TRUSS
    # =========================================================================
    # Outer H-beam perimeter frame (2.74m x 2.74m, Z in [0.04, 0.16])
    for sy in (-1.31, 1.31):
        add_ibeam_x(bm_iron, (0.0, sy, 0.10), 2.72, height=0.12, width=0.095, flange_t=0.018, web_t=0.020)
    for sx in (-1.31, 1.31):
        add_ibeam_y(bm_iron, (sx, 0.0, 0.10), 2.62, height=0.12, width=0.095, flange_t=0.018, web_t=0.020)
    # Interior cross I-beams under heavy tanks & pump skid
    for iy in (-0.72, -0.06, 0.40, 0.90):
        add_ibeam_x(bm_iron, (0.0, iy, 0.10), 2.54, height=0.105, width=0.075, flange_t=0.015, web_t=0.016)
    for ix in (-0.78, -0.18, 0.42, 0.86):
        add_ibeam_y(bm_iron, (ix, 0.0, 0.10), 2.54, height=0.095, width=0.068, flange_t=0.014, web_t=0.015)

    # 8 Heavy cast anchor feet with bolted leveling pads (Z in [0.00, 0.05])
    for fx in (-1.26, 0.0, 1.26):
        for fy in (-1.26, 0.0, 1.26):
            if fx == 0.0 and fy == 0.0:
                continue
            add_box(bm_iron, (fx, fy, 0.022), (0.20, 0.20, 0.044))
            for bx in (-0.068, 0.068):
                for by in (-0.068, 0.068):
                    add_bolt(bm_dark, (fx + bx, fy + by, 0.048), radius=0.010, height=0.012)

    # 4 Forged Corner Lifting Padeyes (Lugs) welded to perimeter corners
    for sx in (-1.0, 1.0):
        for sy in (-1.0, 1.0):
            add_box(bm_steel, (sx * 1.32, sy * 1.32, 0.195), (0.085, 0.024, 0.095),
                    rot_euler=(0.0, 0.0, math.radians(45.0 * sx * sy)))
            add_cyl(bm_dark, (sx * 1.32, sy * 1.32, 0.210), 0.022, 0.022, 0.032, segs=14,
                    rot_euler=(math.pi * 0.5, 0.0, math.radians(45.0 * sx * sy)))

    # Grated Industrial Deck Plate (Z = 0.165) with raised anti-slip bar grid
    add_box(bm_dark, (0.0, 0.0, 0.155), (2.52, 2.52, 0.016))
    for i in range(-10, 11):
        add_box(bm_dark, (i * 0.122, 0.0, 0.168), (0.014, 2.50, 0.014))
        add_box(bm_dark, (0.0, i * 0.122, 0.168), (2.50, 0.014, 0.014))

    # Rear Structural H-Column Membrane Rack Truss (Y in [0.22, 1.12], Z in [0.16, 2.04])
    rack_xs = (-1.04, 0.0, 1.04)
    rack_ys = (0.24, 1.08)
    for rx in rack_xs:
        for ry in rack_ys:
            add_hcolumn_z(bm_iron, (rx, ry, 1.10), 1.88, size=0.082, flange_t=0.015, web_t=0.016)
            # Heavy bolted base gusset flange at column foot
            add_box(bm_iron, (rx, ry, 0.185), (0.145, 0.145, 0.028))
            for bx in (-0.052, 0.052):
                for by in (-0.052, 0.052):
                    add_bolt(bm_dark, (rx + bx, ry + by, 0.204), radius=0.008, height=0.010)
        # Side transverse I-beams supporting vessel tiers (Z = 0.87 and Z = 1.45, plus top tie at 2.00)
        for rz in (0.87, 1.45, 2.00):
            add_ibeam_y(bm_iron, (rx, 0.66, rz), 0.90, height=0.078, width=0.064, flange_t=0.013, web_t=0.014)
        # Corner bolted gusset plates at tier joints
        for rz in (0.87, 1.45, 2.00):
            for ry_g in (0.32, 1.00):
                add_box(bm_iron, (rx, ry_g, rz - 0.06), (0.018, 0.11, 0.11))

    # Longitudinal H-beam rails tying the 3 frames together + top catwalk rail
    for ry in rack_ys:
        for rz in (0.87, 1.45, 2.00):
            add_ibeam_x(bm_iron, (0.0, ry, rz), 2.16, height=0.072, width=0.058, flange_t=0.012, web_t=0.013)

    # Diagonal X-Bracing Tension Rods with Center Hex Turnbuckles (rear & side bays)
    for x0, x1 in ((-1.04, 0.0), (0.0, 1.04)):
        add_pipe_segment(bm_steel, (x0, 1.08, 0.24), (x1, 1.08, 1.42), 0.011, segs=10)
        add_pipe_segment(bm_steel, (x1, 1.08, 0.24), (x0, 1.08, 1.42), 0.011, segs=10)
        # Hex turnbuckle sleeve at X-intersection
        add_cyl(bm_brass, ((x0 + x1) * 0.5, 1.08, 0.83), 0.022, 0.022, 0.068, segs=6, rot_euler=(0.0, math.pi * 0.25, 0.0))
    for rx in (-1.04, 1.04):
        add_pipe_segment(bm_steel, (rx, 0.24, 0.24), (rx, 1.08, 1.42), 0.010, segs=10)
        add_pipe_segment(bm_steel, (rx, 1.08, 0.24), (rx, 0.24, 1.42), 0.010, segs=10)

    # Vessel saddle support sub-beams directly under vessel tiers (vessel saddle bottom = vz - 0.235)
    # Tier 1 vz = 1.14 -> saddle bottom = 0.905 (rests on beam top Z=0.909)
    # Tier 2 vz = 1.72 -> saddle bottom = 1.485 (rests on beam top Z=1.489)
    for cx in (-0.64, 0.0, 0.64):
        for rz in (0.87, 1.45):
            add_ibeam_y(bm_iron, (cx, 0.66, rz), 0.88, height=0.076, width=0.062, flange_t=0.012, web_t=0.014)

    # =========================================================================
    # 2. HIGH-PRESSURE STAINLESS MANIFOLDS, BRINE LOOP & BLUE PERMEATE PIPING
    # =========================================================================
    vessel_specs = [
        (0.40, 1.14),
        (0.90, 1.14),
        (0.40, 1.72),
        (0.90, 1.72),
    ]

    # +X High-Pressure Feed Header (bx = +1.18)
    add_swept_pipe_polyline(bm_steel, [
        (0.55, 0.18, 0.34), (1.18, 0.18, 0.34), (1.18, 0.40, 0.34),
        (1.18, 0.40, 1.72), (1.18, 0.90, 1.72), (1.18, 0.90, 1.14)
    ], 0.038, segs=18)
    for vy, vz in vessel_specs:
        add_pipe_segment(bm_steel, (1.18, vy, vz), (1.06, vy, vz), 0.030, segs=16)
        add_flange_ring(bm_steel, (1.12, vy, vz), 0.056, thickness=0.022, bolt_count=4,
                        rot_euler=(0.0, math.radians(90.0), 0.0), bolt_r=0.008)
    # Bolted U-bolt pipe support brackets clamping +X header to rack
    for cz in (0.87, 1.45):
        add_box(bm_iron, (1.11, 0.40, cz), (0.14, 0.055, 0.042))
        add_cyl(bm_dark, (1.18, 0.40, cz), 0.048, 0.048, 0.036, segs=16)

    # -X Permeate (Freshwater) Collector Manifold (bx = -1.16) painted standard water-pipe blue
    add_swept_pipe_polyline(bm_blue, [
        (-1.16, 0.90, 1.72), (-1.16, 0.40, 1.72), (-1.16, 0.40, 0.88),
        (-1.16, -0.06, 0.88), (-0.92, -0.06, 0.88)
    ], 0.038, segs=18)
    add_swept_pipe_polyline(bm_blue, [
        (-1.16, 0.90, 1.72), (-1.16, 0.90, 1.14), (-1.16, 0.40, 1.14)
    ], 0.036, segs=16)
    for vy, vz in vessel_specs:
        add_pipe_segment(bm_blue, (-1.16, vy, vz), (-1.06, vy, vz), 0.030, segs=16)
        add_flange_ring(bm_blue, (-1.11, vy, vz), 0.054, thickness=0.022, bolt_count=4,
                        rot_euler=(0.0, math.radians(90.0), 0.0), bolt_r=0.008)
    for cz in (0.87, 1.45):
        add_box(bm_iron, (-1.10, 0.40, cz), (0.14, 0.055, 0.042))
        add_cyl(bm_dark, (-1.16, 0.40, cz), 0.048, 0.048, 0.036, segs=16)

    # Brine concentrate return line dropping cleanly into rear-left deck sump drain
    add_swept_pipe_polyline(bm_steel, [
        (-0.82, 0.90, 0.92), (-0.82, 1.20, 0.92), (-0.82, 1.20, 0.16)
    ], 0.028, segs=16)
    add_flange_ring(bm_iron, (-0.82, 1.20, 0.18), 0.078, thickness=0.028, bolt_count=6, bolt_r=0.009)

    # =========================================================================
    # 3. PRE-TREATMENT INTERCONNECT PIPING & SEAWATER SUCTION STRAINER
    # =========================================================================
    sf_x, sf_y = 0.86, -0.62
    cf_x, cf_y = 0.34, -0.82
    pm_x, pm_z = -0.18, 0.49

    # Sand Filter top 6-way valve outlet (-0.182, 0, 1.275 local -> world (0.678, -0.62, 1.445)) -> Cartridge Filter top flange (0.34, -0.82, 1.11)
    add_swept_pipe_polyline(bm_steel, [
        (sf_x - 0.18, sf_y, 1.445), (cf_x, sf_y, 1.445), (cf_x, cf_y, 1.445), (cf_x, cf_y, 1.11)
    ], 0.032, segs=16)
    # Cartridge Filter lower outlet (0.34 - 0.224, -0.82, 0.36) -> Booster Pump front suction (-0.18, -1.03, 0.49)
    add_swept_pipe_polyline(bm_steel, [
        (cf_x - 0.22, cf_y, 0.36), (pm_x, cf_y, 0.36), (pm_x, -1.10, 0.36), (pm_x, -1.10, pm_z), (pm_x, -1.02, pm_z)
    ], 0.034, segs=16)
    # Booster Pump top discharge flange (-0.18, -0.87, 0.685) -> +X High-Pressure Feed Header
    add_swept_pipe_polyline(bm_steel, [
        (pm_x, -0.87, 0.685), (pm_x, -0.87, 0.78), (pm_x, 0.18, 0.78), (0.55, 0.18, 0.78), (0.55, 0.18, 0.34)
    ], 0.036, segs=18)

    # Seawater Intake Suction Assembly (+X, +Y Rear-Left Unity) dropping down to Z = -0.34m
    in_x, in_y = 0.86, 0.84
    add_flange_ring(bm_iron, (in_x, in_y, 0.19), 0.145, thickness=0.042, bolt_count=8, bolt_r=0.012)
    add_cyl(bm_steel, (in_x, in_y, 0.12), 0.062, 0.062, 0.72, segs=22)
    add_cyl(bm_brass, (in_x, in_y, -0.24), 0.095, 0.088, 0.20, segs=22)
    for k in range(8):
        a = k * math.pi / 4.0
        add_box(bm_dark, (in_x + 0.092 * math.cos(a), in_y + 0.092 * math.sin(a), -0.24),
                (0.018, 0.018, 0.14), rot_euler=(0.0, 0.0, a))
    # Brass swing check-valve + suction run forward into Sand Filter rear inlet flange (0.86, -0.265, 0.54)
    add_cyl(bm_brass, (in_x, in_y, 0.50), 0.086, 0.086, 0.14, segs=18)
    add_swept_pipe_polyline(bm_steel, [
        (in_x, in_y, 0.54), (in_x, sf_y + 0.35, 0.54)
    ], 0.042, segs=18)

    # =========================================================================
    # 4. PUMP & MOTOR CAST-IRON SKID PEDESTAL + ROTATING COUPLING ROTOR
    # =========================================================================
    add_box(bm_iron, (pm_x, -0.56, 0.22), (0.48, 1.12, 0.095))
    for bx_o in (-0.20, 0.20):
        for by_o in (-0.50, 0.0, 0.50):
            add_bolt(bm_dark, (pm_x + bx_o, -0.56 + by_o, 0.274), radius=0.012, height=0.016)

    # Exposed Rotating Brass Jaw-Coupling (separate object: Desal_PumpRotor)
    bm_rotor = bmesh.new()
    add_cyl(bm_rotor, (pm_x, -0.57, pm_z), 0.076, 0.076, 0.13, segs=24, rot_euler=(math.radians(90.0), 0.0, 0.0))
    add_cyl(bm_rotor, (pm_x, -0.57, pm_z), 0.088, 0.088, 0.022, segs=24, rot_euler=(math.radians(90.0), 0.0, 0.0))
    for i in range(6):
        a = i * math.pi / 3.0
        add_box(
            bm_rotor,
            (pm_x + 0.082 * math.cos(a), -0.57, pm_z + 0.082 * math.sin(a)),
            (0.022, 0.105, 0.022),
            rot_euler=(0.0, -a, 0.0),
        )
    bake_objs.append(create_mesh_obj("Desal_PumpRotor", bm_rotor, mat_brass, smooth=True, bevel_width=0.0025, edge_split_deg=38.0))

    # =========================================================================
    # 5. EXACT REAR-RIGHT FRESHWATER OUTLET FLANGE
    #    Unity (+0.75, 0.14, -1.50) <-> Blender (-0.75, +1.50, 0.14)
    # =========================================================================
    st_x, st_y = -0.92, -0.06
    out_bx, out_by, out_bz = -0.75, 1.50, 0.14
    add_swept_pipe_polyline(bm_blue, [
        (st_x, st_y, 0.26), (out_bx, st_y, 0.26), (out_bx, 0.72, 0.26),
        (out_bx, 0.72, out_bz), (out_bx, out_by - 0.02, out_bz)
    ], 0.058, segs=22)
    add_box(bm_iron, (out_bx, 1.32, 0.09), (0.14, 0.06, 0.14))
    add_flange_ring(
        bm_blue,
        (out_bx, out_by - 0.018, out_bz),
        0.135,
        thickness=0.036,
        bolt_count=8,
        rot_euler=(math.radians(90.0), 0.0, 0.0),
        bolt_r=0.012,
    )
    add_cyl(bm_dark, (out_bx, out_by - 0.002, out_bz), 0.066, 0.066, 0.012, segs=22, rot_euler=(math.radians(90.0), 0.0, 0.0))

    # =========================================================================
    # 6. ARMORED POWER CONDUIT, BEACON CAGE & PRESSURE GAUGE STEMS
    # =========================================================================
    add_swept_pipe_polyline(bm_dark, [
        (-0.78, -1.16, 0.26), (-0.78, -1.04, 0.26), (-0.78, -0.96, 0.38)
    ], 0.022, segs=12, add_collars=False)

    bc_x, bc_y, bc_z = -0.62, -0.72, 1.13
    add_cyl(bm_dark, (bc_x, bc_y, bc_z + 0.025), 0.072, 0.082, 0.050, segs=22)
    for bi in range(4):
        a = math.radians(45.0 + bi * 90.0)
        add_swept_pipe_polyline(bm_brass, [
            (bc_x + 0.072 * math.cos(a), bc_y + 0.072 * math.sin(a), bc_z + 0.035),
            (bc_x + 0.072 * math.cos(a), bc_y + 0.072 * math.sin(a), bc_z + 0.165),
            (bc_x, bc_y, bc_z + 0.205),
        ], 0.0075, segs=8, add_collars=False)

    for gx, gy, gz_bot, gz_top in [
        (1.18, 0.40, 1.72, 1.85),
        (-1.16, 0.40, 1.72, 1.85),
        (sf_x - 0.10, sf_y - 0.06, 1.42, 1.56),
    ]:
        add_cyl(bm_brass, (gx, gy, (gz_bot + gz_top) * 0.5), 0.014, 0.014, gz_top - gz_bot, segs=12)
        add_cyl(bm_brass, (gx, gy, gz_bot + 0.025), 0.024, 0.024, 0.022, segs=6)

    # Materialize structural frame & manifolds
    bake_objs.append(create_mesh_obj("Desal_SkidAndRack", bm_iron, mat_iron, smooth=False, bevel_width=0.003, bevel_segs=1))
    bake_objs.append(create_mesh_obj("Desal_DarkHardware", bm_dark, mat_dark, smooth=False, bevel_width=0.0025, bevel_segs=1))
    bake_objs.append(create_mesh_obj("Desal_FreshWaterPiping", bm_blue, mat_pipe_blue, smooth=True, bevel_width=0.0, edge_split_deg=38.0))
    bake_objs.append(create_mesh_obj("Desal_HighPressureSteel", bm_steel, mat_steel, smooth=True, bevel_width=0.0, edge_split_deg=38.0))
    bake_objs.append(create_mesh_obj("Desal_BrassFittings", bm_brass, mat_brass, smooth=False, bevel_width=0.0015))

    # =========================================================================
    # 7. APPEND ALL BESPOKE MODULAR SUB-ASSEMBLIES + COMMON PARTS
    # =========================================================================
    part_mat_remap = {
        "Mat_PartVessel": mat_vessel,
        "Mat_PartBlue": mat_pipe_blue,
        "Mat_PartHull": mat_hull,
        "Mat_PartIron": mat_iron,
        "Mat_PartSteel": mat_steel,
        "Mat_PartDark": mat_dark,
        "Mat_PartBrass": mat_brass,
        "Mat_PartRubber": mat_dark,
        "Mat_PartDial": mat_dial,
        "Mat_PartRed": mat_paint_red,
        "Mat_PartGreen": mat_paint_green,
        "Mat_PartYellow": mat_paint_yellow,
        "Mat_StatusLed": mat_led,
        "Mat_ProgressBar": mat_pipe_blue,
        "Mat_RedTerminal": mat_red_term,
        "Mat_BlueTerminal": mat_blue_term,
    }
    unbaked_mats = {"Mat_StatusLed", "Mat_RedTerminal", "Mat_BlueTerminal"}
    rig_entries = []

    # 7a. 4x High-Detail 8-Inch Industrial FRP RO Pressure Vessels
    for idx, (vy, vz) in enumerate(vessel_specs):
        bake_objs.extend(append_local_part(
            "ro_pressure_vessel.blend",
            f"Desal_ROVessel_{idx}",
            location=(0.0, vy, vz),
            material_remap=part_mat_remap,
            fallback_mat=mat_vessel,
        ))

    # 7b. Multi-Media Sand Pre-Treatment Filter Tank
    bake_objs.extend(append_local_part(
        "sand_media_filter.blend",
        "Desal_SandFilter",
        location=(sf_x, sf_y, 0.17),
        material_remap=part_mat_remap,
        fallback_mat=mat_hull,
    ))

    # 7c. 5-Micron Stainless Security Cartridge Filter Housing
    bake_objs.extend(append_local_part(
        "cartridge_security_filter.blend",
        "Desal_CartridgeFilter",
        location=(cf_x, cf_y, 0.17),
        material_remap=part_mat_remap,
        fallback_mat=mat_steel,
    ))

    # 7d. High-Pressure 6-Stage Centrifugal Booster Pump + Arched Coupling Guard
    bake_objs.extend(append_local_part(
        "multistage_booster_pump.blend",
        "Desal_BoosterPump",
        location=(pm_x, -0.57, pm_z),
        material_remap=part_mat_remap,
        fallback_mat=mat_steel,
    ))

    # 7e. Permeate Surge Tank + Armored Tubular Sight-Glass Assembly
    bake_objs.extend(append_local_part(
        "armored_sight_glass.blend",
        "Desal_SurgeSightGlass",
        location=(st_x, st_y, 0.17),
        material_remap=part_mat_remap,
        fallback_mat=mat_steel,
    ))

    # 7f. 4x Flanged OS&Y Industrial Gate Valves on key manifolds
    valve_placements = [
        ("Desal_Valve_Suction", (in_x, 0.10, 0.54), (0.0, 0.0, 0.0), (0.92, 0.92, 0.92)),
        ("Desal_Valve_Feed", (1.18, 0.40, 0.68), (math.pi * 0.5, 0.0, -math.pi * 0.5), (0.88, 0.88, 0.88)),
        ("Desal_Valve_Brine", (-0.82, 1.20, 0.58), (math.pi * 0.5, 0.0, 0.0), (0.80, 0.80, 0.80)),
        ("Desal_Valve_Outlet", (out_bx, 1.06, out_bz), (0.0, 0.0, 0.0), (1.05, 1.05, 1.05)),
    ]
    for v_name, v_loc, v_rot, v_scl in valve_placements:
        bake_objs.extend(append_local_part(
            "gate_valve.blend",
            v_name,
            location=v_loc,
            rotation_euler=v_rot,
            scale=v_scl,
            material_remap=part_mat_remap,
            fallback_mat=mat_iron,
        ))

    # 7g. Full Modular Control Console Pedestal at (-0.78, -0.84, 0.17) with live instrument rigs
    c_bake, _c_dyn = build_modular_control_console(
        "Desal_Console",
        location=(-0.78, -0.84, 0.17),
        material_remap=part_mat_remap,
        fallback_mat=mat_iron,
        seed_base=29045,
        distort_scale=0.35,
        breaker_side="-x",
        include_beacon=False,
        include_led_bar=True,
        unbaked_mat_names=unbaked_mats,
        rig_out=rig_entries,
    )
    bake_objs.extend(c_bake)

    # 7h. Reusable Finned TEFC Electric Drive Motor
    bake_objs.extend(append_common_part(
        "electric_motor.blend",
        "Desal_BoosterMotor",
        location=(pm_x, -0.25, pm_z),
        rotation_euler=(0.0, 0.0, math.pi),
        scale=(0.86, 0.86, 0.86),
        material_remap=part_mat_remap,
        fallback_mat=mat_hull,
        distort=0.20,
        seed=29046,
    ))

    # 7i. High-Detail Analog Pressure Gauges on Feed Header, Permeate Header & Sand Filter
    for g_idx, g_loc in enumerate([
        (1.18, 0.40, 1.88),
        (-1.16, 0.40, 1.88),
        (sf_x - 0.10, sf_y - 0.06, 1.59),
    ]):
        bake_objs.extend(append_common_part(
            "gauge_round_analog.blend",
            f"Desal_Gauge_{g_idx}",
            location=g_loc,
            rotation_euler=(0.0, 0.0, 0.0),
            scale=(0.95, 0.95, 0.95),
            material_remap=part_mat_remap,
            fallback_mat=mat_brass,
            distort=0.15,
            seed=29050 + g_idx,
            rig_out=rig_entries,
        ))

    # 7j. Front-Right Power Terminal Block (EXACT unchanged position for PowerEndpoint.cs)
    term_objs = append_common_part(
        "terminal_power_block.blend",
        "Desal_PowerTerm",
        location=(-0.78, -1.24, 0.24),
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
    # 8. DYNAMIC PARTS (OUTSIDE AO UV PACKING — CLEAN UNIT UV0!)
    # =========================================================================
    sg_x, sg_y = -0.60, -0.26
    bm_water = bmesh.new()
    add_cyl(bm_water, (sg_x, sg_y, 0.73), 0.048, 0.048, 0.90, segs=24)
    create_mesh_obj("Desal_WaterColumn", bm_water, mat_water, smooth=True, edge_split_deg=38.0, unit_uv=True)

    bm_glass = bmesh.new()
    add_cyl(bm_glass, (sg_x, sg_y, 0.73), 0.060, 0.060, 0.94, segs=24)
    create_mesh_obj("Desal_SightGlassCover", bm_glass, mat_glass, smooth=True, edge_split_deg=38.0, unit_uv=True)

    bm_led = bmesh.new()
    add_uv_sphere(bm_led, (bc_x, bc_y, bc_z + 0.105), 0.052, u_segs=22, v_segs=14)
    create_mesh_obj("Desal_StatusLed", bm_led, mat_led, smooth=True, edge_split_deg=None, unit_uv=True)

    # =========================================================================
    # 9. CYCLES CONTACT AO BAKE -> SAVE .BLEND -> EXPORT .OBJ + INSTRUMENTS -> PREVIEWS
    # =========================================================================
    bake_ao_map(bake_objs)

    blend_path = os.path.join(OUT_DIR, "industrial_desalinator.blend")
    obj_path = os.path.join(OUT_DIR, "industrial_desalinator.obj")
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

    manifest_path = os.path.join(OUT_DIR, "industrial_desalinator_instruments.txt")
    write_instrument_manifest(manifest_path, rig_entries)

    total_tris = sum(len(o.data.polygons) for o in bpy.data.objects if o.type == 'MESH')
    print(f"[IndustrialDesalinator] Exported {obj_path} (parts={len(bpy.data.objects)}, total_tris={total_tris}, rigs={len(rig_entries)})")

    render_part_preview((3.1, -3.7, 2.3), (0.0, 0.0, 0.95), os.path.join(OUT_DIR, "preview_hero.png"))
    render_part_preview((-2.9, 3.5, 2.2), (0.0, 0.1, 0.95), os.path.join(OUT_DIR, "preview_rear.png"))


if __name__ == "__main__":
    build_industrial_desalinator()
