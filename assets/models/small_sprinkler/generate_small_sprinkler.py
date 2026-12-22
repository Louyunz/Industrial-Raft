import bpy
import bmesh
import math
import os
import sys
import time
from mathutils import Vector, Matrix, Euler

OUT_DIR = r"C:\Users\77578\.gemini\antigravity\scratch\Industrial Raft\assets\models\small_sprinkler"
COMMON_PARTS_DIR = r"C:\Users\77578\.gemini\antigravity\scratch\Industrial Raft\assets\models\common_parts"
os.makedirs(OUT_DIR, exist_ok=True)
if COMMON_PARTS_DIR not in sys.path:
    sys.path.insert(0, COMMON_PARTS_DIR)
from parts_lib import append_common_part

# =============================================================================
# Industrial Raft — Small Sprinkler (IR_Placeable_SmallSprinkler)
#   Footprint       : 0.86m (W) x 0.86m (D) (X in [-0.43, +0.43], Y in [-0.43, +0.43])
#   Total Height    : 1.42m (Z in [0.00, 1.42]) — fits inside 2.42m deck cabin & clears crops
#   Coordinate System (VisualRoot = Identity in Unity):
#     Blender (bx, by, bz) -> Unity (-bx, bz, -by)
#     Front = -Y (Blender) -> +Z (Unity)
#     Rear  = +Y (Blender) -> -Z (Unity)
#   Rear Water Inlet Flange (-Z Unity = +Y Blender):
#     Unity (0.00, 0.14, -0.75) -> Blender (0.00, +0.75, 0.14)
#   Front Power Terminal Block (+Z Unity = -Y Blender):
#     terminal_power_block.blend at loc=(0.0, -0.38, 0.16), scale=(0.50, 0.56, 0.56)
#     Blender Red  = (+0.075, -0.422, 0.1824) -> Unity Red  = (-0.075, 0.1824, +0.422)
#     Blender Blue = (-0.075, -0.422, 0.1824) -> Unity Blue = (+0.075, 0.1824, +0.422)
#   Top Rotating Nozzle Head Pivot:
#     Blender (0.0, 0.0, 1.26) -> Unity (0.0, 1.26, 0.0) [only_local = True AO]
#   Front Sight-Glass Water Column (Dynamic, OUTSIDE AO packing):
#     Blender (0.0, -0.275, 0.34 .. 0.86) -> Unity bottom pivot (0.0, 0.34, +0.275)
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


def _s2l(c):
    c = max(0.0, min(1.0, float(c)))
    return c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4


def srgb_rgba(rgb, a=1.0):
    return (_s2l(rgb[0]), _s2l(rgb[1]), _s2l(rgb[2]), a)


def make_simple_mat(name, color, metallic=0.15, roughness=0.35, emission=None, emission_strength=0.0):
    mat = bpy.data.materials.new(name=name)
    mat.use_nodes = True
    nt = mat.node_tree
    bsdf = next((n for n in nt.nodes if n.type == 'BSDF_PRINCIPLED'), None)
    if bsdf:
        bsdf.inputs["Base Color"].default_value = srgb_rgba(color)
        bsdf.inputs["Metallic"].default_value = metallic
        bsdf.inputs["Roughness"].default_value = roughness
        if emission is not None and "Emission Color" in bsdf.inputs:
            bsdf.inputs["Emission Color"].default_value = srgb_rgba(emission)
            bsdf.inputs["Emission Strength"].default_value = emission_strength
    return mat


def make_stylized_bake_mat(
    name,
    color,
    metallic=0.35,
    roughness=0.55,
    style="metal",
    ao_only_local=False,
):
    """
    Raft-authentic stylized PBR material with Cycles Contact AO output ('OUT_AO').
    Moving parts (e.g. rotating nozzle head) MUST set ao_only_local=True.
    """
    mat = bpy.data.materials.new(name=name)
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()

    out = nt.nodes.new("ShaderNodeOutputMaterial")
    out.name = "MatOutput"
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    bsdf.name = "MainBSDF"
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])

    geom = nt.nodes.new("ShaderNodeNewGeometry")
    noise = nt.nodes.new("ShaderNodeTexNoise")
    noise.inputs["Scale"].default_value = 4.5 if style != "wood" else 8.0
    noise.inputs["Detail"].default_value = 6.0
    noise.inputs["Roughness"].default_value = 0.62
    nt.links.new(geom.outputs["Position"], noise.inputs["Vector"])

    col_lin = (_s2l(color[0]), _s2l(color[1]), _s2l(color[2]))
    mix_col = nt.nodes.new("ShaderNodeMix")
    mix_col.data_type = 'RGBA'
    if style == "wood":
        mix_col.inputs["A"].default_value = (col_lin[0] * 0.62, col_lin[1] * 0.56, col_lin[2] * 0.48, 1.0)
        mix_col.inputs["B"].default_value = (min(1.0, col_lin[0] * 1.24), min(1.0, col_lin[1] * 1.18), min(1.0, col_lin[2] * 1.12), 1.0)
    else:
        mix_col.inputs["A"].default_value = (col_lin[0] * 0.80, col_lin[1] * 0.82, col_lin[2] * 0.84, 1.0)
        mix_col.inputs["B"].default_value = (min(1.0, col_lin[0] * 1.16), min(1.0, col_lin[1] * 1.14), min(1.0, col_lin[2] * 1.12), 1.0)
    nt.links.new(noise.outputs["Fac"], mix_col.inputs["Factor"])

    # Cycles Contact AO node
    ao = nt.nodes.new("ShaderNodeAmbientOcclusion")
    ao.samples = 16
    ao.only_local = ao_only_local
    ao.inputs["Distance"].default_value = 0.28

    ao_pow = nt.nodes.new("ShaderNodeMath")
    ao_pow.operation = 'POWER'
    ao_pow.inputs[1].default_value = 1.35
    nt.links.new(ao.outputs["AO"], ao_pow.inputs[0])

    ao_clamp = nt.nodes.new("ShaderNodeMapRange")
    ao_clamp.name = "OUT_AO"
    ao_clamp.inputs["From Min"].default_value = 0.0
    ao_clamp.inputs["From Max"].default_value = 1.0
    ao_clamp.inputs["To Min"].default_value = 0.22
    ao_clamp.inputs["To Max"].default_value = 1.0
    ao_clamp.clamp = True
    nt.links.new(ao_pow.outputs["Value"], ao_clamp.inputs["Value"])

    # Preview Base Color multiplied by AO
    mix_ao = nt.nodes.new("ShaderNodeMix")
    mix_ao.data_type = 'RGBA'
    mix_ao.blend_type = 'MULTIPLY'
    mix_ao.inputs["Factor"].default_value = 0.85
    nt.links.new(mix_col.outputs["Result"], mix_ao.inputs["A"])
    nt.links.new(ao_clamp.outputs["Result"], mix_ao.inputs["B"])
    nt.links.new(mix_ao.outputs["Result"], bsdf.inputs["Base Color"])

    bsdf.inputs["Metallic"].default_value = metallic
    bsdf.inputs["Roughness"].default_value = roughness
    return mat


def apply_box_uvs(mesh, scale=1.0):
    uv_layer = mesh.uv_layers.active or mesh.uv_layers.new(name="UVMap")
    for poly in mesh.polygons:
        n = poly.normal
        ax, ay, az = abs(n.x), abs(n.y), abs(n.z)
        for li in poly.loop_indices:
            co = mesh.vertices[mesh.loops[li].vertex_index].co
            if az >= ax and az >= ay:
                uv_layer.data[li].uv = (co.x * scale, co.y * scale)
            elif ax >= ay:
                uv_layer.data[li].uv = (co.y * scale, co.z * scale)
            else:
                uv_layer.data[li].uv = (co.x * scale, co.z * scale)


def apply_unit_uvs(mesh):
    uv_layer = mesh.uv_layers.active or mesh.uv_layers.new(name="UVMap")
    for poly in mesh.polygons:
        for li in poly.loop_indices:
            uv_layer.data[li].uv = (0.5, 0.5)


def create_mesh_obj(name, bm, mat, smooth=False, bevel_width=0.0, bevel_segments=2, unit_uv=False):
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
        mod.use_clamp_overlap = True
        bpy.context.view_layer.objects.active = obj
        bpy.ops.object.modifier_apply(modifier="Bevel")

    if unit_uv:
        apply_unit_uvs(obj.data)
    else:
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


def add_cyl(bm, center, r1, r2, depth, segs=20, rot_euler=(0, 0, 0)):
    mat = Matrix.Translation(Vector(center)) @ Euler(rot_euler, 'XYZ').to_matrix().to_4x4()
    bmesh.ops.create_cone(
        bm, cap_ends=True, cap_tris=False, segments=segs,
        radius1=r1, radius2=r2, depth=depth, matrix=mat,
    )


def add_bolt(bm, center, radius=0.009, height=0.009, rot_euler=(0, 0, 0)):
    add_cyl(bm, center, radius, radius * 0.92, height, segs=6, rot_euler=rot_euler)


def add_pipe_segment(bm, p0, p1, radius, segs=16):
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


def add_uv_sphere(bm, center, radius, u_segs=20, v_segs=12, scale=(1, 1, 1)):
    mat = (
        Matrix.Translation(Vector(center))
        @ Matrix.Diagonal((scale[0], scale[1], scale[2], 1.0))
    )
    bmesh.ops.create_uvsphere(bm, u_segments=u_segs, v_segments=v_segs, radius=radius, matrix=mat)


def add_torus_z(bm, center, major_r, minor_r, major_segs=28, minor_segs=10):
    cx, cy, cz = center
    rings = []
    for i in range(major_segs):
        theta = 2.0 * math.pi * i / major_segs
        ct, st = math.cos(theta), math.sin(theta)
        ring = []
        for j in range(minor_segs):
            phi = 2.0 * math.pi * j / minor_segs
            cp, sp = math.cos(phi), math.sin(phi)
            r = major_r + minor_r * cp
            v = bm.verts.new((cx + r * ct, cy + r * st, cz + minor_r * sp))
            ring.append(v)
        rings.append(ring)
    for i in range(major_segs):
        ni = (i + 1) % major_segs
        for j in range(minor_segs):
            nj = (j + 1) % minor_segs
            bm.faces.new((rings[i][j], rings[ni][j], rings[ni][nj], rings[i][nj]))


def bake_ao_map(bake_objs, source_mats):
    t0 = time.time()
    print(f"[SmallSprinkler] Concave-UV packing {len(bake_objs)} structural parts into {BAKE_RES}x{BAKE_RES} AO atlas...")

    bpy.ops.object.select_all(action='DESELECT')
    for o in bake_objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = bake_objs[0]

    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(
        angle_limit=math.radians(66.0),
        island_margin=0.0,
        area_weight=0.0,
        correct_aspect=True,
        scale_to_bounds=False,
    )
    bpy.ops.uv.average_islands_scale()
    bpy.ops.uv.pack_islands(
        rotate=True,
        rotate_method='ANY',
        scale=True,
        merge_overlap=False,
        margin_method='FRACTION',
        margin=0.0015,
        shape_method='CONCAVE',
    )
    bpy.ops.object.mode_set(mode='OBJECT')

    scene = bpy.context.scene
    scene.render.engine = 'CYCLES'
    scene.cycles.device = 'CPU'
    scene.cycles.samples = 14
    scene.cycles.use_adaptive_sampling = False
    scene.cycles.use_denoising = False
    scene.render.bake.margin = 4
    if hasattr(scene.render.bake, "margin_type"):
        scene.render.bake.margin_type = 'ADJACENT_FACES'
    scene.render.bake.use_clear = True
    scene.render.bake.use_selected_to_active = False

    img_ao = bpy.data.images.new("Bake_AO", width=BAKE_RES, height=BAKE_RES, alpha=False, float_buffer=False)
    img_ao.colorspace_settings.name = 'Non-Color'

    for mat in source_mats:
        nt = mat.node_tree
        tex_node = nt.nodes.get("BAKE_TARGET_IMG")
        if tex_node is None:
            tex_node = nt.nodes.new("ShaderNodeTexImage")
            tex_node.name = "BAKE_TARGET_IMG"
        tex_node.image = img_ao
        for n in nt.nodes:
            n.select = False
        tex_node.select = True
        nt.nodes.active = tex_node

        out = nt.nodes.get("MatOutput")
        src = nt.nodes.get("OUT_AO")
        emit = nt.nodes.get("BAKE_EMIT")
        if emit is None:
            emit = nt.nodes.new("ShaderNodeEmission")
            emit.name = "BAKE_EMIT"
        if src is not None and out is not None:
            nt.links.new(src.outputs[0], emit.inputs["Color"])
            nt.links.new(emit.outputs["Emission"], out.inputs["Surface"])

    print("[SmallSprinkler] Baking Cycles Contact AO Atlas (1024x1024, samples=14)...")
    bpy.ops.object.bake(type='EMIT')

    ao_path = os.path.join(OUT_DIR, "small_sprinkler_ao.png")
    img_ao.filepath_raw = ao_path
    img_ao.file_format = 'PNG'
    img_ao.save()

    for mat in source_mats:
        nt = mat.node_tree
        out = nt.nodes.get("MatOutput")
        bsdf = nt.nodes.get("MainBSDF")
        if out is not None and bsdf is not None:
            nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])

    print(f"[SmallSprinkler] Baked {ao_path} in {time.time() - t0:.1f}s")


def render_preview(cam_loc, target, out_path):
    scene = bpy.context.scene
    scene.render.engine = 'CYCLES'
    scene.cycles.device = 'CPU'
    scene.cycles.samples = 28
    scene.cycles.use_denoising = False
    scene.render.resolution_x = 960
    scene.render.resolution_y = 960
    scene.render.film_transparent = False

    if scene.world is None:
        scene.world = bpy.data.worlds.new("PreviewWorld")
    scene.world.use_nodes = True
    bg = next((n for n in scene.world.node_tree.nodes if n.type == 'BACKGROUND'), None)
    if bg:
        bg.inputs["Color"].default_value = (0.14, 0.17, 0.21, 1.0)
        bg.inputs["Strength"].default_value = 0.85

    cam_data = bpy.data.cameras.new("PreviewCam")
    cam_data.lens = 45.0
    cam_obj = bpy.data.objects.new("PreviewCam", cam_data)
    bpy.context.collection.objects.link(cam_obj)
    cam_obj.location = Vector(cam_loc)
    direction = Vector(target) - cam_obj.location
    cam_obj.rotation_euler = direction.to_track_quat('-Z', 'Y').to_euler()
    scene.camera = cam_obj

    scene.render.filepath = out_path
    bpy.ops.render.render(write_still=True)
    bpy.data.objects.remove(cam_obj, do_unlink=True)
    bpy.data.cameras.remove(cam_data, do_unlink=True)


def build_small_sprinkler():
    clear_scene()

    # Structural materials (Baked into 1024x1024 Contact AO Atlas)
    mat_cast_iron = make_stylized_bake_mat("Mat_CastIron", (0.20, 0.22, 0.24), metallic=0.65, roughness=0.58)
    mat_hull = make_stylized_bake_mat("Mat_Hull", (0.26, 0.44, 0.50), metallic=0.32, roughness=0.48)
    mat_brass = make_stylized_bake_mat("Mat_Brass", (0.76, 0.58, 0.24), metallic=0.82, roughness=0.34)
    mat_brass_moving = make_stylized_bake_mat(
        "Mat_BrassMoving", (0.80, 0.62, 0.26), metallic=0.84, roughness=0.30, ao_only_local=True
    )
    mat_wood = make_stylized_bake_mat("Mat_WoodTrim", (0.50, 0.36, 0.23), metallic=0.04, roughness=0.72, style="wood")
    mat_water_blue = make_stylized_bake_mat("Mat_WaterInletBlue", (0.16, 0.46, 0.78), metallic=0.38, roughness=0.40)
    mat_dark = make_stylized_bake_mat("Mat_DarkHardware", (0.11, 0.12, 0.14), metallic=0.55, roughness=0.52)

    source_bake_mats = [
        mat_cast_iron,
        mat_hull,
        mat_brass,
        mat_brass_moving,
        mat_wood,
        mat_water_blue,
        mat_dark,
    ]

    # Dynamic materials (OUTSIDE AO UV packing — clean unit UV0, never ApplyBakedAoOverlay in Unity!)
    mat_sight_glass = make_simple_mat(
        "Mat_SightGlass", (0.18, 0.74, 0.96), metallic=0.05, roughness=0.14,
        emission=(0.12, 0.62, 0.90), emission_strength=0.45
    )
    mat_red_term = make_simple_mat("Mat_RedTerminal", (0.86, 0.16, 0.12), metallic=0.18, roughness=0.32)
    mat_blue_term = make_simple_mat("Mat_BlueTerminal", (0.14, 0.42, 0.88), metallic=0.18, roughness=0.32)
    mat_status_led = make_simple_mat(
        "Mat_StatusLed", (0.20, 0.92, 0.42), metallic=0.05, roughness=0.18,
        emission=(0.15, 0.85, 0.38), emission_strength=1.2
    )

    part_mat_remap = {
        "Mat_PartIron": mat_cast_iron,
        "Mat_PartBrass": mat_brass,
        "Mat_RedTerminal": mat_red_term,
        "Mat_BlueTerminal": mat_blue_term,
    }
    unbaked_mat_names = {"Mat_RedTerminal", "Mat_BlueTerminal"}

    bake_objs = []

    # =========================================================================
    # 1. Cast-Iron Base, 4 Corner Bolted Feet & Elevated Chassis (0.86m x 0.86m)
    # =========================================================================
    bm_iron = bmesh.new()
    # 4 corner heavy cast-iron feet (touching deck at Z=0, rising to Z=0.09)
    for sx in (-0.34, 0.34):
        for sy in (-0.34, 0.34):
            add_box(bm_iron, (sx, sy, 0.020), (0.16, 0.16, 0.040))
            add_box(bm_iron, (sx * 0.96, sy * 0.96, 0.068), (0.11, 0.11, 0.058))
            # Corner anchor bolts on foot pads
            for bx in (-0.052, 0.052):
                for by in (-0.052, 0.052):
                    if abs(sx + bx) > 0.32 or abs(sy + by) > 0.32:
                        add_bolt(bm_iron, (sx + bx, sy + by, 0.044), radius=0.009, height=0.010)
    # Main cast-iron structural deck plate (Z = 0.09 .. 0.14, leaving 9cm clearance underneath for cables!)
    add_box(bm_iron, (0.0, 0.0, 0.115), (0.78, 0.78, 0.050))
    # Central circular saddle plinth supporting the vertical pressure tank (Z = 0.14 .. 0.21)
    add_cyl(bm_iron, (0.0, 0.0, 0.178), 0.31, 0.285, 0.076, segs=28)
    # 4 heavy gusset ribs bracing the tank plinth to the 4 corners
    for ang_deg in (45, 135, 225, 315):
        rad = math.radians(ang_deg)
        gx = math.cos(rad) * 0.305
        gy = math.sin(rad) * 0.305
        add_box(bm_iron, (gx, gy, 0.20), (0.14, 0.036, 0.10), rot_euler=(0.0, 0.0, rad))
    # Top pump/valve mounting collar on tank dome (Z = 1.04 .. 1.12)
    add_cyl(bm_iron, (0.0, 0.0, 1.078), 0.115, 0.095, 0.072, segs=24)
    # Support bracket holding the rear water pipe at Y = +0.56
    add_box(bm_iron, (0.0, 0.56, 0.070), (0.08, 0.045, 0.14))
    add_cyl(bm_iron, (0.0, 0.56, 0.14), 0.072, 0.072, 0.042, segs=20, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    # Status LED housing collar on front-left shoulder of tank top
    add_cyl(bm_iron, (0.145, -0.225, 0.985), 0.034, 0.030, 0.042, segs=16)

    bake_objs.append(create_mesh_obj("Sprinkler_CastIronBase", bm_iron, mat_cast_iron, smooth=False, bevel_width=0.004))

    # =========================================================================
    # 2. Driftwood Anti-Slip Border Planks (0.86m x 0.86m outer perimeter, Z = 0.135 .. 0.175)
    # =========================================================================
    bm_wood = bmesh.new()
    # Front & rear horizontal planks (X = 0.86, Y = 0.11)
    add_box(bm_wood, (0.0, -0.375, 0.156), (0.856, 0.106, 0.038))
    add_box(bm_wood, (0.0,  0.375, 0.156), (0.856, 0.106, 0.038))
    # Left & right side planks (X = 0.11, Y = 0.64)
    add_box(bm_wood, (-0.375, 0.0, 0.156), (0.106, 0.636, 0.038))
    add_box(bm_wood, ( 0.375, 0.0, 0.156), (0.106, 0.636, 0.038))
    bake_objs.append(create_mesh_obj("Sprinkler_WoodBorder", bm_wood, mat_wood, smooth=False, bevel_width=0.005))

    # =========================================================================
    # 3. Vertical Pressurized Freshwater Tank (Mat_Hull)
    # =========================================================================
    bm_hull = bmesh.new()
    # Main cylindrical pressure vessel (Z = 0.22 .. 0.96, r = 0.255m)
    add_cyl(bm_hull, (0.0, 0.0, 0.59), 0.255, 0.255, 0.74, segs=32)
    # Domed top cap (Z = 0.96 .. 1.055)
    add_uv_sphere(bm_hull, (0.0, 0.0, 0.96), 0.255, u_segs=32, v_segs=14, scale=(1.0, 1.0, 0.38))
    # Rivet bands near top & bottom seams
    for rz in (0.255, 0.925):
        for i in range(16):
            a = 2.0 * math.pi * i / 16
            add_bolt(
                bm_hull,
                (math.cos(a) * 0.258, math.sin(a) * 0.258, rz),
                radius=0.008, height=0.009,
                rot_euler=(0.0, math.pi * 0.5, a),
            )
    bake_objs.append(create_mesh_obj("Sprinkler_TankHull", bm_hull, mat_hull, smooth=True))

    # =========================================================================
    # 4. Brass Hoops, Sight-Glass Guard Frame, Riser Collar & Valve Hardware
    # =========================================================================
    bm_brass = bmesh.new()
    # 3 heavy brass reinforcement hoops around tank
    for hz in (0.34, 0.60, 0.86):
        add_cyl(bm_brass, (0.0, 0.0, hz), 0.268, 0.268, 0.032, segs=32)
        # Side clamping lugs on each hoop
        for sx in (-0.272, 0.272):
            add_box(bm_brass, (sx, 0.0, hz), (0.032, 0.044, 0.036))
    # 4 brass corner protector L-brackets on the driftwood border
    for sx in (-0.422, 0.422):
        for sy in (-0.422, 0.422):
            add_box(bm_brass, (sx, sy, 0.158), (0.036, 0.036, 0.044))
            add_bolt(bm_brass, (sx * 0.92, sy * 0.92, 0.181), radius=0.008, height=0.007)

    # Front sight-glass brass top & bottom manifolds (Y = -0.275, Z = 0.32 & Z = 0.88)
    for sz in (0.32, 0.88):
        add_cyl(bm_brass, (0.0, -0.275, sz), 0.040, 0.040, 0.042, segs=18)
        add_pipe_segment(bm_brass, (0.0, -0.275, sz), (0.0, -0.235, sz), 0.026, segs=14)
    # 2 thin brass vertical guard rods flanking the sight-glass water column
    for gx in (-0.042, 0.042):
        add_pipe_segment(bm_brass, (gx, -0.288, 0.33), (gx, -0.288, 0.87), 0.006, segs=10)
    # Horizontal brass graduation rings at 25%, 50%, 75% along sight glass
    for frac in (0.25, 0.50, 0.75):
        gz = 0.34 + 0.52 * frac
        add_box(bm_brass, (0.0, -0.295, gz), (0.088, 0.006, 0.007))

    # Top stationary riser pipe & swivel gland (Z = 1.11 .. 1.24)
    add_cyl(bm_brass, (0.0, 0.0, 1.165), 0.056, 0.050, 0.115, segs=22)
    add_cyl(bm_brass, (0.0, 0.0, 1.225), 0.068, 0.064, 0.030, segs=6)

    # Rear water inlet flange perimeter brass bolts (at Y = +0.735, Z = 0.14)
    for i in range(6):
        a = 2.0 * math.pi * i / 6
        add_bolt(
            bm_brass,
            (math.cos(a) * 0.084, 0.734, 0.14 + math.sin(a) * 0.084),
            radius=0.009, height=0.016,
            rot_euler=(math.pi * 0.5, 0.0, 0.0),
        )
    # Small brass inline shutoff handwheel on rear water pipe (Y = +0.48, Z = 0.14)
    add_pipe_segment(bm_brass, (0.0, 0.48, 0.18), (0.0, 0.48, 0.265), 0.014, segs=12)
    add_torus_z(bm_brass, (0.0, 0.48, 0.265), major_r=0.056, minor_r=0.009, major_segs=20, minor_segs=8)
    for i in range(4):
        a = math.pi * 0.5 * i
        add_pipe_segment(
            bm_brass,
            (0.0, 0.48, 0.265),
            (math.cos(a) * 0.056, 0.48 + math.sin(a) * 0.056, 0.265),
            0.006, segs=8,
        )

    # Side pressure gauge dial housing on +X side of tank (Blender X=+0.28, Y=-0.06, Z=0.72)
    add_pipe_segment(bm_brass, (0.24, -0.06, 0.72), (0.295, -0.06, 0.72), 0.016, segs=12)
    add_cyl(bm_brass, (0.305, -0.06, 0.72), 0.056, 0.056, 0.032, segs=20, rot_euler=(0.0, math.pi * 0.5, 0.0))

    bake_objs.append(create_mesh_obj("Sprinkler_BrassHardware", bm_brass, mat_brass, smooth=False, bevel_width=0.0015))

    # =========================================================================
    # 5. Dark Recessed Backing behind Sight Glass & Pressure Gauge Face
    # =========================================================================
    bm_dark = bmesh.new()
    # Dark backing channel behind sight-glass column so cyan water level stands out
    add_box(bm_dark, (0.0, -0.252, 0.60), (0.082, 0.014, 0.53))
    # Pressure gauge dark face
    add_cyl(bm_dark, (0.320, -0.06, 0.72), 0.044, 0.044, 0.008, segs=20, rot_euler=(0.0, math.pi * 0.5, 0.0))
    bake_objs.append(create_mesh_obj("Sprinkler_DarkHardware", bm_dark, mat_dark, smooth=False))

    # =========================================================================
    # 6. Rear (-Z Unity = +Y Blender) Blue Standard Water Inlet Flange
    #    EXACT Unity local: (0.0, 0.14, -0.75) -> Blender: (0.0, +0.75, 0.14)
    #    Outer flange face flush at Blender Y = +0.75!
    # =========================================================================
    bm_water = bmesh.new()
    # Lower manifold tapping from tank rear (0, +0.23, 0.26) down to pipe centerline (0, +0.34, 0.14)
    add_pipe_segment(bm_water, (0.0, 0.22, 0.25), (0.0, 0.34, 0.25), 0.055, segs=20)
    add_uv_sphere(bm_water, (0.0, 0.34, 0.25), 0.058, u_segs=18, v_segs=12)
    add_pipe_segment(bm_water, (0.0, 0.34, 0.25), (0.0, 0.34, 0.14), 0.055, segs=20)
    add_uv_sphere(bm_water, (0.0, 0.34, 0.14), 0.058, u_segs=18, v_segs=12)
    # Horizontal blue water pipe running straight out to Y = +0.725 at Z = 0.14
    add_pipe_segment(bm_water, (0.0, 0.34, 0.14), (0.0, 0.725, 0.14), 0.055, segs=22)
    # Standard blue flange disc: thickness 0.025m centered at Y = +0.7375 -> flush at Y = +0.750!
    add_cyl(bm_water, (0.0, 0.7375, 0.14), 0.105, 0.105, 0.025, segs=24, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    bake_objs.append(create_mesh_obj("Sprinkler_WaterInletFlange", bm_water, mat_water_blue, smooth=True))

    # =========================================================================
    # 7. Front (+Z Unity = -Y Blender) Waterproof Dual-Pole Power Junction Box
    #    Imported from common_parts/terminal_power_block.blend
    #    loc=(0.0, -0.38, 0.16), scale=(0.50, 0.56, 0.56):
    #      Red  Blender = (+0.075, -0.422, 0.1824) -> Unity (-0.075, 0.1824, +0.422)
    #      Blue Blender = (-0.075, -0.422, 0.1824) -> Unity (+0.075, 0.1824, +0.422)
    # =========================================================================
    pb_baked, pb_dyn = append_common_part(
        "terminal_power_block.blend",
        "Sprinkler_PowerBox",
        location=(0.0, -0.38, 0.16),
        rotation_euler=(0.0, 0.0, 0.0),
        scale=(0.50, 0.56, 0.56),
        material_remap=part_mat_remap,
        fallback_mat=mat_cast_iron,
        distort=0.0,
        seed=501,
        unbaked_mat_names=unbaked_mat_names,
    )
    bake_objs.extend(pb_baked)
    for dobj in pb_dyn:
        apply_unit_uvs(dobj.data)

    # =========================================================================
    # 8. Top Rotating Sprinkler Nozzle Head (Independent named part!)
    #    Pivot: Blender (0.0, 0.0, 1.26) -> Unity (0.0, 1.26, 0.0)
    #    Uses mat_brass_moving with ao_only_local = True!
    # =========================================================================
    bm_nozzle = bmesh.new()
    # Central rotating swivel body (Z = 1.24 .. 1.38)
    add_cyl(bm_nozzle, (0.0, 0.0, 1.31), 0.052, 0.044, 0.14, segs=22)
    # Top decorative pressure dome cap (total height = 1.42m!)
    add_uv_sphere(bm_nozzle, (0.0, 0.0, 1.38), 0.044, u_segs=20, v_segs=10, scale=(1.0, 1.0, 0.90))
    # 4 radial angled spray arms (0, 90, 180, 270 deg) with flared brass nozzles
    for i in range(4):
        ang = math.radians(i * 90.0 + 45.0)
        ca, sa = math.cos(ang), math.sin(ang)
        p_start = (ca * 0.042, sa * 0.042, 1.315)
        p_mid = (ca * 0.195, sa * 0.195, 1.345)
        p_tip = (ca * 0.235, sa * 0.235, 1.370)
        add_pipe_segment(bm_nozzle, p_start, p_mid, 0.015, segs=12)
        add_pipe_segment(bm_nozzle, p_mid, p_tip, 0.022, segs=14)
        # Small reinforcing collar at arm root
        add_uv_sphere(bm_nozzle, p_start, 0.022, u_segs=12, v_segs=8)
    bake_objs.append(create_mesh_obj("Sprinkler_NozzleHead", bm_nozzle, mat_brass_moving, smooth=True))

    # =========================================================================
    # 9. Dynamic Parts (OUTSIDE AO UV packing — clean unit UV0!)
    #    - Sprinkler_WaterColumn: Z in [0.34, 0.86] (height 0.52m, centered at Z=0.60)
    #    - Sprinkler_StatusLed  : glowing dome at (0.145, -0.225, 1.015)
    # =========================================================================
    bm_col = bmesh.new()
    add_cyl(bm_col, (0.0, -0.275, 0.60), 0.026, 0.026, 0.52, segs=20)
    create_mesh_obj("Sprinkler_WaterColumn", bm_col, mat_sight_glass, smooth=True, unit_uv=True)

    bm_led = bmesh.new()
    add_uv_sphere(bm_led, (0.145, -0.225, 1.012), 0.024, u_segs=16, v_segs=10)
    create_mesh_obj("Sprinkler_StatusLed", bm_led, mat_status_led, smooth=True, unit_uv=True)

    # =========================================================================
    # 10. Cycles Contact AO Bake -> Save .blend -> Export .obj -> Previews
    # =========================================================================
    bake_ao_map(bake_objs, source_bake_mats)

    blend_path = os.path.join(OUT_DIR, "small_sprinkler.blend")
    obj_path = os.path.join(OUT_DIR, "small_sprinkler.obj")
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

    total_tris = 0
    mesh_objs = [o for o in bpy.context.scene.objects if o.type == 'MESH']
    usemtls = sorted({m.name for o in mesh_objs for m in o.data.materials if m})
    for o in sorted(mesh_objs, key=lambda x: x.name):
        tris = sum(max(0, len(p.vertices) - 2) for p in o.data.polygons)
        total_tris += tris
    print(f"[SmallSprinkler] Exported {obj_path} (parts={len(mesh_objs)}, total_tris={total_tris})")
    print(f"[SmallSprinkler] usemtl slots ({len(usemtls)}): {', '.join(usemtls)}")

    # Studio 3-point lighting for previews
    for lname, lloc, lrot, energy, lcol in [
        ("KeySun", (3.2, -3.8, 4.2), (math.radians(48), 0.0, math.radians(36)), 3.6, (1.0, 0.96, 0.88)),
        ("FillSun", (-3.5, -2.2, 2.8), (math.radians(55), 0.0, math.radians(-52)), 1.5, (0.76, 0.88, 1.0)),
        ("RimSun", (0.0, 4.2, 3.2), (math.radians(130), 0.0, 0.0), 1.4, (0.95, 0.90, 0.85)),
    ]:
        ldata = bpy.data.lights.new(lname, type='SUN')
        ldata.energy = energy
        ldata.color = lcol
        lobj = bpy.data.objects.new(lname, ldata)
        bpy.context.collection.objects.link(lobj)
        lobj.location = Vector(lloc)
        lobj.rotation_euler = Euler(lrot, 'XYZ')

    render_preview((1.55, -2.05, 1.52), (0.0, 0.0, 0.68), os.path.join(OUT_DIR, "preview_hero.png"))
    render_preview((-1.55, 2.10, 1.48), (0.0, 0.0, 0.62), os.path.join(OUT_DIR, "preview_rear.png"))
    print("[SmallSprinkler] Rendered preview_hero.png and preview_rear.png")


if __name__ == "__main__":
    build_small_sprinkler()
