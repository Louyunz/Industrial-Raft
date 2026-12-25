import bpy
import bmesh
import math
import os
import sys
import time
from mathutils import Vector, Matrix, Euler

OUT_DIR = r"C:\Users\77578\.gemini\antigravity\scratch\Industrial Raft\assets\models\farm_bot_station"
COMMON_PARTS_DIR = r"C:\Users\77578\.gemini\antigravity\scratch\Industrial Raft\assets\models\common_parts"
os.makedirs(OUT_DIR, exist_ok=True)
if COMMON_PARTS_DIR not in sys.path:
    sys.path.insert(0, COMMON_PARTS_DIR)
from parts_lib import append_common_part

# =============================================================================
# Industrial Raft — 1x1 Automated FarmBot Station (IR_Prefab_FarmBotStation)
#   Footprint : 1x1 Foundation (Unity X in [-0.75, +0.75], Z in [-0.75, +0.75])
#               Base feet flush at Z = 0.00m; under-skid cable corridor Z in [0.00, 0.14]
#   Coordinate System (VisualRoot = Identity in Unity):
#     Blender (bx, by, bz) -> Unity (-bx, bz, -by)
#     Unity   (ux, uy, uz) -> Blender (-ux, -uz, uy)
#     - Front (+Z Unity)  = -Y (Blender) [Charging Apron, Hatches, Controls, Status Beacon]
#     - Rear  (-Z Unity)  = +Y (Blender) [Power Terminal, Vent Fan, Telemetry Dish]
#     - Left  (-X Unity)  = +X (Blender) [Seed Input Conveyor Portal @ bx = +0.75, bz = 0.65]
#     - Right (+X Unity)  = -X (Blender) [Harvest Output Conveyor Portal @ bx = -0.75, bz = 0.65]
#
#   Exact Unity-space animated / dynamic sub-objects:
#     - Farm_AntennaDish   : Pivot Unity (+0.44, 1.52, -0.44) -> Blender (-0.44, +0.44, 1.52)
#     - Farm_VentFan       : Pivot Unity (-0.14, 0.72, -0.535) -> Blender (+0.14, +0.535, 0.72)
#     - Farm_ChargingPad   : Front inductive charging strips (UNBAKED emissive)
#     - Farm_StatusLed     : Caged warning beacon lens @ Unity (0, 1.23, +0.28) (UNBAKED)
#     - Farm_ChannelLed    : Channel button illuminated lens @ Unity (+0.34, 1.16, +0.30) (UNBAKED)
#     - Farm_FilterLed     : Filter indicator lamp @ Unity (0, 1.38, +0.02) (UNBAKED)
# =============================================================================
CONVEYOR_INNER_W = 0.64
CONVEYOR_OUTER_W = 0.76
CONVEYOR_SURFACE_Z = 0.65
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


def make_simple_mat(name, color, metallic=0.2, roughness=0.45, emission=None, emission_strength=0.0):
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
    roughness=0.52,
    style="metal",
    ao_only_local=False,
):
    """Stylized Raft PBR shader with OUT_AO socket for Cycles Contact AO + vertical grime baking."""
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
    sep_pos = nt.nodes.new("ShaderNodeSeparateXYZ")
    nt.links.new(geom.outputs["Position"], sep_pos.inputs["Vector"])

    noise_macro = nt.nodes.new("ShaderNodeTexNoise")
    noise_macro.inputs["Scale"].default_value = 3.0 if style != "wood" else 6.0
    noise_macro.inputs["Detail"].default_value = 6.0
    noise_macro.inputs["Roughness"].default_value = 0.62
    nt.links.new(geom.outputs["Position"], noise_macro.inputs["Vector"])

    col_lin = (_s2l(color[0]), _s2l(color[1]), _s2l(color[2]))

    if style == "hazard":
        add_xz = nt.nodes.new("ShaderNodeMath")
        add_xz.operation = 'ADD'
        nt.links.new(sep_pos.outputs["X"], add_xz.inputs[0])
        nt.links.new(sep_pos.outputs["Y"], add_xz.inputs[1])

        mul_freq = nt.nodes.new("ShaderNodeMath")
        mul_freq.operation = 'MULTIPLY'
        mul_freq.inputs[1].default_value = 5.5
        nt.links.new(add_xz.outputs["Value"], mul_freq.inputs[0])

        frac = nt.nodes.new("ShaderNodeMath")
        frac.operation = 'FRACT'
        nt.links.new(mul_freq.outputs["Value"], frac.inputs[0])

        stripe_mask = nt.nodes.new("ShaderNodeMapRange")
        stripe_mask.inputs["From Min"].default_value = 0.46
        stripe_mask.inputs["From Max"].default_value = 0.50
        stripe_mask.clamp = True
        nt.links.new(frac.outputs["Value"], stripe_mask.inputs["Value"])

        mix_base = nt.nodes.new("ShaderNodeMix")
        mix_base.data_type = 'RGBA'
        mix_base.inputs["A"].default_value = srgb_rgba((0.12, 0.12, 0.13))
        mix_base.inputs["B"].default_value = (*col_lin, 1.0)
        nt.links.new(stripe_mask.outputs["Result"], mix_base.inputs["Factor"])
        base_col_socket = mix_base.outputs["Result"]
    elif style == "wood":
        map_wood = nt.nodes.new("ShaderNodeMapping")
        map_wood.inputs["Scale"].default_value = (12.0, 2.0, 12.0)
        nt.links.new(geom.outputs["Position"], map_wood.inputs["Vector"])
        noise_wood = nt.nodes.new("ShaderNodeTexNoise")
        noise_wood.inputs["Scale"].default_value = 3.5
        noise_wood.inputs["Detail"].default_value = 8.0
        noise_wood.inputs["Distortion"].default_value = 0.6
        nt.links.new(map_wood.outputs["Vector"], noise_wood.inputs["Vector"])

        mix_base = nt.nodes.new("ShaderNodeMix")
        mix_base.data_type = 'RGBA'
        mix_base.inputs["A"].default_value = (col_lin[0] * 0.56, col_lin[1] * 0.49, col_lin[2] * 0.42, 1.0)
        mix_base.inputs["B"].default_value = (min(1.0, col_lin[0] * 1.26), min(1.0, col_lin[1] * 1.20), min(1.0, col_lin[2] * 1.14), 1.0)
        nt.links.new(noise_wood.outputs["Fac"], mix_base.inputs["Factor"])
        base_col_socket = mix_base.outputs["Result"]
    else:
        mix_base = nt.nodes.new("ShaderNodeMix")
        mix_base.data_type = 'RGBA'
        mix_base.inputs["A"].default_value = (col_lin[0] * 0.78, col_lin[1] * 0.80, col_lin[2] * 0.82, 1.0)
        mix_base.inputs["B"].default_value = (min(1.0, col_lin[0] * 1.18), min(1.0, col_lin[1] * 1.16), min(1.0, col_lin[2] * 1.14), 1.0)
        nt.links.new(noise_macro.outputs["Fac"], mix_base.inputs["Factor"])
        base_col_socket = mix_base.outputs["Result"]

    ao_node = nt.nodes.new("ShaderNodeAmbientOcclusion")
    ao_node.samples = 16
    ao_node.only_local = ao_only_local
    ao_node.inputs["Distance"].default_value = 0.42

    ao_contrast = nt.nodes.new("ShaderNodeMapRange")
    ao_contrast.inputs["From Min"].default_value = 0.16
    ao_contrast.inputs["From Max"].default_value = 0.94
    ao_contrast.inputs["To Min"].default_value = 0.0
    ao_contrast.inputs["To Max"].default_value = 1.0
    ao_contrast.clamp = True
    nt.links.new(ao_node.outputs["AO"], ao_contrast.inputs["Value"])

    ao_with_z = nt.nodes.new("ShaderNodeMath")
    ao_with_z.operation = 'MULTIPLY'
    nt.links.new(ao_contrast.outputs["Result"], ao_with_z.inputs[0])

    if ao_only_local:
        ao_with_z.inputs[1].default_value = 1.0
    else:
        z_ao_factor = nt.nodes.new("ShaderNodeMapRange")
        z_ao_factor.inputs["From Min"].default_value = 0.04
        z_ao_factor.inputs["From Max"].default_value = 1.15
        z_ao_factor.inputs["To Min"].default_value = 0.82
        z_ao_factor.inputs["To Max"].default_value = 1.00
        z_ao_factor.clamp = True
        nt.links.new(sep_pos.outputs["Z"], z_ao_factor.inputs["Value"])
        nt.links.new(z_ao_factor.outputs["Result"], ao_with_z.inputs[1])

    out_ao_reroute = nt.nodes.new("ShaderNodeMath")
    out_ao_reroute.name = "OUT_AO"
    out_ao_reroute.operation = 'MULTIPLY'
    out_ao_reroute.inputs[1].default_value = 1.0
    nt.links.new(ao_with_z.outputs["Value"], out_ao_reroute.inputs[0])

    ao_tint = nt.nodes.new("ShaderNodeMix")
    ao_tint.data_type = 'RGBA'
    ao_tint.inputs["A"].default_value = srgb_rgba((0.20, 0.16, 0.13))
    ao_tint.inputs["B"].default_value = (1.0, 1.0, 1.0, 1.0)
    nt.links.new(ao_contrast.outputs["Result"], ao_tint.inputs["Factor"])

    final_albedo = nt.nodes.new("ShaderNodeMix")
    final_albedo.data_type = 'RGBA'
    final_albedo.blend_type = 'MULTIPLY'
    final_albedo.inputs["Factor"].default_value = 0.72
    nt.links.new(base_col_socket, final_albedo.inputs["A"])
    nt.links.new(ao_tint.outputs["Result"], final_albedo.inputs["B"])

    nt.links.new(final_albedo.outputs["Result"], bsdf.inputs["Base Color"])
    bsdf.inputs["Metallic"].default_value = metallic
    bsdf.inputs["Roughness"].default_value = roughness
    return mat


def apply_box_uvs(mesh, scale=1.0):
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


def create_mesh_obj(name, bm, mat, smooth=False, bevel_width=0.0, bevel_segments=1):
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


def add_bolt(bm, center, radius=0.013, height=0.011, rot_euler=(0, 0, 0)):
    add_cyl(bm, center, radius, radius * 0.90, height, segs=6, rot_euler=rot_euler)


def add_hollow_ring_y(bm, center, r_outer, r_inner, thickness, segs=28):
    cx, cy, cz = center
    y0, y1 = cy - thickness * 0.5, cy + thickness * 0.5
    o0, o1, i0, i1 = [], [], [], []
    for k in range(segs):
        ang = 2.0 * math.pi * k / segs
        ca, sa = math.cos(ang), math.sin(ang)
        o0.append(bm.verts.new((cx + r_outer * ca, y0, cz + r_outer * sa)))
        o1.append(bm.verts.new((cx + r_outer * ca, y1, cz + r_outer * sa)))
        i0.append(bm.verts.new((cx + r_inner * ca, y0, cz + r_inner * sa)))
        i1.append(bm.verts.new((cx + r_inner * ca, y1, cz + r_inner * sa)))
    for k in range(segs):
        n = (k + 1) % segs
        bm.faces.new((o0[k], o0[n], o1[n], o1[k]))
        bm.faces.new((i0[n], i0[k], i1[k], i1[n]))
        bm.faces.new((o1[k], o1[n], i1[n], i1[k]))
        bm.faces.new((i0[k], i0[n], o0[n], o0[k]))


def add_hollow_ring_z(bm, center, r_outer, r_inner, height, segs=24):
    cx, cy, cz = center
    z0, z1 = cz - height * 0.5, cz + height * 0.5
    o0, o1, i0, i1 = [], [], [], []
    for k in range(segs):
        ang = 2.0 * math.pi * k / segs
        ca, sa = math.cos(ang), math.sin(ang)
        o0.append(bm.verts.new((cx + r_outer * ca, cy + r_outer * sa, z0)))
        o1.append(bm.verts.new((cx + r_outer * ca, cy + r_outer * sa, z1)))
        i0.append(bm.verts.new((cx + r_inner * ca, cy + r_inner * sa, z0)))
        i1.append(bm.verts.new((cx + r_inner * ca, cy + r_inner * sa, z1)))
    for k in range(segs):
        n = (k + 1) % segs
        bm.faces.new((o0[k], o0[n], o1[n], o1[k]))
        bm.faces.new((i0[n], i0[k], i1[k], i1[n]))
        bm.faces.new((o1[k], o1[n], i1[n], i1[k]))
        bm.faces.new((i0[k], i0[n], o0[n], o0[k]))


def add_pipe_segment(bm, p0, p1, radius, segs=10):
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


def add_pipe_polyline(bm, pts, radius, segs=10):
    for i in range(len(pts) - 1):
        add_pipe_segment(bm, pts[i], pts[i + 1], radius, segs=segs)
    for i in range(1, len(pts) - 1):
        bmesh.ops.create_icosphere(
            bm, subdivisions=2, radius=radius * 1.14,
            matrix=Matrix.Translation(Vector(pts[i])),
        )


def add_hollow_duct_x(bm, x_min, x_max, cy, z_floor, inner_w, clear_h, wall_t):
    length = x_max - x_min
    cx = (x_min + x_max) * 0.5
    add_box(bm, (cx, cy, z_floor - wall_t * 0.5), (length, inner_w + wall_t * 2.0, wall_t))
    add_box(bm, (cx, cy, z_floor + clear_h + wall_t * 0.5), (length, inner_w + wall_t * 2.0, wall_t))
    side_z = z_floor + clear_h * 0.5
    add_box(bm, (cx, cy - inner_w * 0.5 - wall_t * 0.5, side_z), (length, wall_t, clear_h))
    add_box(bm, (cx, cy + inner_w * 0.5 + wall_t * 0.5, side_z), (length, wall_t, clear_h))


def add_parabolic_dish(bm, center, radius=0.19, depth=0.055, thickness=0.014, segs=24, rings=5, rot_euler=(0, 0, 0)):
    """Build a solid waterproof parabolic dish facing -Y in local space before rot_euler."""
    xf = Matrix.Translation(Vector(center)) @ Euler(rot_euler, 'XYZ').to_matrix().to_4x4()

    # Front (concave, -Y side) and Back (convex, +Y side) rings
    front_rings = []
    back_rings = []
    # Apex vertices
    v_apex_f = bm.verts.new(xf @ Vector((0.0, 0.0, 0.0)))
    v_apex_b = bm.verts.new(xf @ Vector((0.0, thickness, 0.0)))

    for r_i in range(1, rings + 1):
        t = float(r_i) / float(rings)
        rad = radius * t
        y_f = -depth * (t * t)
        y_b = y_f + thickness * (1.0 - 0.15 * t)
        fr = []
        br = []
        for s_i in range(segs):
            ang = 2.0 * math.pi * s_i / segs
            x = math.cos(ang) * rad
            z = math.sin(ang) * rad
            fr.append(bm.verts.new(xf @ Vector((x, y_f, z))))
            br.append(bm.verts.new(xf @ Vector((x, y_b, z))))
        front_rings.append(fr)
        back_rings.append(br)

    # Center fan
    for s_i in range(segs):
        n = (s_i + 1) % segs
        bm.faces.new((v_apex_f, front_rings[0][s_i], front_rings[0][n]))
        bm.faces.new((v_apex_b, back_rings[0][n], back_rings[0][s_i]))

    # Concentric quads
    for r_i in range(rings - 1):
        for s_i in range(segs):
            n = (s_i + 1) % segs
            bm.faces.new((front_rings[r_i][s_i], front_rings[r_i + 1][s_i], front_rings[r_i + 1][n], front_rings[r_i][n]))
            bm.faces.new((back_rings[r_i][n], back_rings[r_i + 1][n], back_rings[r_i + 1][s_i], back_rings[r_i][s_i]))

    # Outer rim cap
    fr_out = front_rings[-1]
    br_out = back_rings[-1]
    for s_i in range(segs):
        n = (s_i + 1) % segs
        bm.faces.new((fr_out[s_i], br_out[s_i], br_out[n], fr_out[n]))


def bake_ao_atlas(bake_objs, source_mats):
    t0 = time.time()
    print(f"[FarmBotStation] Smart-UV packing {len(bake_objs)} parts into {BAKE_RES}x{BAKE_RES} AO atlas...")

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
        margin=0.002,
        shape_method='CONCAVE',
    )
    bpy.ops.object.mode_set(mode='OBJECT')

    scene = bpy.context.scene
    scene.render.engine = 'CYCLES'
    scene.cycles.device = 'CPU'
    scene.cycles.samples = 16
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
            nt.links.new(src.outputs["Value"], emit.inputs["Color"])
            nt.links.new(emit.outputs["Emission"], out.inputs["Surface"])

    print("[FarmBotStation] Baking Cycles Contact AO + Vertical Grime Atlas (1024x1024)...")
    bpy.ops.object.bake(type='EMIT')

    ao_path = os.path.join(OUT_DIR, "farm_bot_station_ao.png")
    img_ao.filepath_raw = ao_path
    img_ao.file_format = 'PNG'
    img_ao.save()

    for mat in source_mats:
        nt = mat.node_tree
        out = nt.nodes.get("MatOutput")
        bsdf = nt.nodes.get("MainBSDF")
        if out is not None and bsdf is not None:
            nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])

    print(f"[FarmBotStation] Baked Contact AO atlas in {time.time() - t0:.1f}s -> {ao_path}")


def render_preview(cam_loc, target_loc, out_path):
    scene = bpy.context.scene
    for eng in ('BLENDER_EEVEE_NEXT', 'BLENDER_EEVEE'):
        try:
            scene.render.engine = eng
            break
        except Exception:
            pass
    scene.render.resolution_x = 1280
    scene.render.resolution_y = 860
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = 'PNG'
    scene.render.filepath = out_path

    if scene.world is None:
        scene.world = bpy.data.worlds.new("PreviewWorld")
    scene.world.use_nodes = True
    bg = next((n for n in scene.world.node_tree.nodes if n.type == 'BACKGROUND'), None)
    if bg:
        bg.inputs[0].default_value = (0.14, 0.22, 0.28, 1.0)
        bg.inputs[1].default_value = 0.95

    cam_data = bpy.data.cameras.new("PreviewCam")
    cam_data.lens = 42.0
    cam_obj = bpy.data.objects.new("PreviewCam", cam_data)
    bpy.context.collection.objects.link(cam_obj)
    cam_obj.location = Vector(cam_loc)
    direction = Vector(target_loc) - cam_obj.location
    cam_obj.rotation_euler = direction.to_track_quat('-Z', 'Y').to_euler()
    scene.camera = cam_obj

    bpy.ops.render.render(write_still=True)

    bpy.data.objects.remove(cam_obj, do_unlink=True)
    bpy.data.cameras.remove(cam_data, do_unlink=True)


def build_farm_bot_station():
    clear_scene()

    # =========================================================================
    # Materials (Dual-UV PBR + Cycles Contact AO for static/moving parts;
    #            simple unbaked materials for dynamic emissive indicators)
    # =========================================================================
    mat_iron = make_stylized_bake_mat("Mat_CastIron", (0.20, 0.22, 0.25), metallic=0.72, roughness=0.48)
    mat_steel = make_stylized_bake_mat("Mat_WeatheredSteel", (0.48, 0.51, 0.55), metallic=0.80, roughness=0.38)
    mat_agro = make_stylized_bake_mat("Mat_AgroHull", (0.24, 0.43, 0.30), metallic=0.18, roughness=0.44)
    mat_agro_trim = make_stylized_bake_mat("Mat_AgroTeal", (0.16, 0.36, 0.38), metallic=0.20, roughness=0.42)
    mat_wood = make_stylized_bake_mat("Mat_WoodTrim", (0.50, 0.34, 0.20), metallic=0.00, roughness=0.84, style="wood")
    mat_hazard = make_stylized_bake_mat("Mat_HazardYellow", (0.88, 0.66, 0.14), metallic=0.08, roughness=0.46, style="hazard")
    mat_brass = make_stylized_bake_mat("Mat_Brass", (0.82, 0.64, 0.25), metallic=0.90, roughness=0.28)
    mat_dark = make_stylized_bake_mat("Mat_DarkPanel", (0.13, 0.15, 0.18), metallic=0.26, roughness=0.44)
    mat_rubber = make_stylized_bake_mat("Mat_Rubber", (0.11, 0.12, 0.13), metallic=0.00, roughness=0.82)
    mat_btn_red = make_stylized_bake_mat("Mat_PowerRed", (0.82, 0.18, 0.14), metallic=0.14, roughness=0.38)
    mat_dial = make_stylized_bake_mat("Mat_InstrumentDial", (0.88, 0.85, 0.76), metallic=0.00, roughness=0.24)
    # Local-only AO for animated moving parts so rotation carries zero baked neighbor shadows
    mat_dish_rot = make_stylized_bake_mat("Mat_DishRot", (0.64, 0.68, 0.70), metallic=0.58, roughness=0.36, ao_only_local=True)
    mat_fan_rot = make_stylized_bake_mat("Mat_FanRot", (0.76, 0.56, 0.20), metallic=0.82, roughness=0.34, ao_only_local=True)

    source_bake_mats = [
        mat_iron, mat_steel, mat_agro, mat_agro_trim, mat_wood, mat_hazard,
        mat_brass, mat_dark, mat_rubber, mat_btn_red, mat_dial, mat_dish_rot, mat_fan_rot,
    ]

    # Dynamic / Unbaked Materials (excluded from AO atlas)
    mat_status_led = make_simple_mat("Mat_StatusLed", (0.14, 0.96, 0.58), metallic=0.05, roughness=0.18,
                                     emission=(0.14, 0.96, 0.58), emission_strength=1.8)
    mat_channel_led = make_simple_mat("Mat_ChannelLed", (0.16, 0.88, 1.00), metallic=0.05, roughness=0.18,
                                      emission=(0.16, 0.88, 1.00), emission_strength=1.8)
    mat_filter_led = make_simple_mat("Mat_FilterLed", (0.16, 0.86, 1.00), metallic=0.05, roughness=0.20,
                                     emission=(0.16, 0.86, 1.00), emission_strength=1.4)
    mat_charging_pad = make_simple_mat("Mat_ChargingPad", (0.12, 0.95, 0.68), metallic=0.05, roughness=0.20,
                                       emission=(0.12, 0.95, 0.68), emission_strength=2.0)
    mat_red_term = make_simple_mat("Mat_RedTerminal", (0.86, 0.18, 0.15), metallic=0.38, roughness=0.38)
    mat_blue_term = make_simple_mat("Mat_BlueTerminal", (0.16, 0.44, 0.88), metallic=0.38, roughness=0.38)

    bake_objs = []
    unbaked_mat_names = {"Mat_StatusLed", "Mat_ChannelLed", "Mat_FilterLed", "Mat_ChargingPad", "Mat_RedTerminal", "Mat_BlueTerminal"}
    part_mat_remap = {
        "Mat_PartIron": mat_iron,
        "Mat_PartSteel": mat_steel,
        "Mat_PartDark": mat_dark,
        "Mat_PartBrass": mat_brass,
        "Mat_PartRubber": mat_rubber,
        "Mat_PartDial": mat_dial,
        "Mat_PartRed": mat_btn_red,
        "Mat_StatusLed": mat_status_led,
    }

    # =========================================================================
    # 1. Cast-Iron Skid Base with Corner Anchor Feet & Under-Skid Cable Corridor
    #    Footpads at Z: 0.00..0.14; Skid I-beam rails at Z: 0.14..0.24
    # =========================================================================
    bm_skid = bmesh.new()
    # 4 corner cast-iron footpads leaving wide under-skid cable channels in both X and Y
    foot_coords = [(-0.52, -0.22), (0.52, -0.22), (-0.52, 0.50), (0.52, 0.50)]
    for fx, fy in foot_coords:
        add_box(bm_skid, (fx, fy, 0.020), (0.22, 0.22, 0.040))
        add_box(bm_skid, (fx, fy, 0.090), (0.14, 0.14, 0.100))
        for bx in (fx - 0.075, fx + 0.075):
            for by in (fy - 0.075, fy + 0.075):
                add_bolt(bm_skid, (bx, by, 0.045), radius=0.011, height=0.010)

    # Skid longitudinal & cross I-beams (Z: 0.14 .. 0.23)
    for sx in (-0.54, 0.54):
        add_box(bm_skid, (sx, 0.14, 0.185), (0.055, 0.92, 0.090))
        add_box(bm_skid, (sx, 0.14, 0.148), (0.125, 0.94, 0.018))
        add_box(bm_skid, (sx, 0.14, 0.222), (0.125, 0.94, 0.018))
    for cy in (-0.26, 0.14, 0.54):
        add_box(bm_skid, (0.0, cy, 0.185), (1.10, 0.090, 0.090))

    # Front low-profile cast-iron docking apron base (Blender Y: -0.72 .. -0.26 -> Unity Z: +0.26 .. +0.72)
    # Main flat pad deck (Z: 0.00 .. 0.048)
    add_box(bm_skid, (0.0, -0.47, 0.024), (0.86, 0.42, 0.048))
    # Gentle sloped entry ramp lip at front edge (Y: -0.72 .. -0.66, bottom >= 0.000m)
    add_box(bm_skid, (0.0, -0.682, 0.024), (0.84, 0.088, 0.026), rot_euler=(math.radians(15.0), 0.0, 0.0))
    # Side bumper wheel guides flanking the docking pad
    for sx in (-0.43, 0.43):
        add_box(bm_skid, (sx, -0.49, 0.046), (0.075, 0.44, 0.088))
        for by in (-0.64, -0.36):
            add_bolt(bm_skid, (sx, by, 0.094), radius=0.011, height=0.010)
    # Recessed black cradle frame around inductive charging coils
    add_box(bm_skid, (0.0, -0.49, 0.050), (0.64, 0.30, 0.014))
    # Rear bumper stop rail where ButlerBot docks
    add_box(bm_skid, (0.0, -0.31, 0.082), (0.76, 0.055, 0.068))

    bake_objs.append(create_mesh_obj("Farm_SkidAndApron", bm_skid, mat_iron, smooth=False, bevel_width=0.005))

    # Driftwood Trim Planks along Skid Collar & Rear Service Step
    bm_wood = bmesh.new()
    for sx in (-0.54, 0.54):
        add_box(bm_wood, (sx, 0.14, 0.244), (0.115, 0.88, 0.028))
    add_box(bm_wood, (0.0, 0.56, 0.244), (0.98, 0.085, 0.028))
    add_box(bm_wood, (0.0, -0.27, 0.244), (0.98, 0.075, 0.028))
    bake_objs.append(create_mesh_obj("Farm_WoodTrim", bm_wood, mat_wood, smooth=False, bevel_width=0.004))

    # Hazard Yellow-Black Bumper Strips on Docking Wheel Guides & Skid Apron
    bm_hazard = bmesh.new()
    for sx in (-0.43, 0.43):
        add_box(bm_hazard, (sx, -0.49, 0.092), (0.068, 0.38, 0.014))
    add_box(bm_hazard, (0.0, -0.30, 0.238), (0.96, 0.022, 0.052))
    add_box(bm_hazard, (0.0,  0.585, 0.238), (0.96, 0.022, 0.052))
    bake_objs.append(create_mesh_obj("Farm_HazardTrim", bm_hazard, mat_hazard, smooth=False, bevel_width=0.003))

    # Dynamic Unbaked Inductive Charging Strips (Farm_ChargingPad) on Front Docking Apron
    bm_pad = bmesh.new()
    # 3 recessed glowing inductive coil bars + central forward chevron indicator
    for py in (-0.58, -0.49, -0.40):
        add_box(bm_pad, (0.0, py, 0.059), (0.54, 0.044, 0.012))
    # Twin side alignment guide LEDs
    for sx in (-0.34, 0.34):
        add_box(bm_pad, (sx, -0.49, 0.059), (0.024, 0.24, 0.012))
    create_mesh_obj("Farm_ChargingPad", bm_pad, mat_charging_pad, smooth=False)

    # =========================================================================
    # 2. Riveted Agro-Olive Weatherproof Bay Enclosure & Control Brow
    #    Housing footprint: X in [-0.49, +0.49], Y in [-0.26, +0.52], Z in [0.24, 1.12]
    # =========================================================================
    bm_hull = bmesh.new()
    # Main agro-green machine bay body
    add_box(bm_hull, (0.0, 0.13, 0.68), (0.98, 0.78, 0.88))
    # Stepped side service cheek ribs & bolted splice plates
    for sx, sgn in ((-0.498, -1.0), (0.498, 1.0)):
        add_box(bm_hull, (sx, 0.42, 0.68), (0.026, 0.16, 0.82))
        for bz in (0.36, 0.68, 1.00):
            add_bolt(bm_hull, (sx + sgn * 0.018, 0.42, bz), radius=0.011, height=0.009,
                     rot_euler=(0.0, math.pi * 0.5, 0.0))
    # Front corner vertical chamfer pilasters
    for sx in (-0.47, 0.47):
        add_box(bm_hull, (sx, -0.25, 0.68), (0.08, 0.07, 0.88))
    # Rear upper beveled access door panel (on -X / right rear half, leaving +X half for vent fan)
    add_box(bm_hull, (-0.23, 0.532, 0.72), (0.38, 0.028, 0.56))
    for bx in (-0.38, -0.08):
        for bz in (0.48, 0.96):
            add_bolt(bm_hull, (bx, 0.550, bz), radius=0.010, height=0.009,
                     rot_euler=(math.pi * 0.5, 0.0, 0.0))
    # Top sloped weatherproof crown collar
    add_box(bm_hull, (0.0, 0.14, 1.135), (1.02, 0.82, 0.06))
    bake_objs.append(create_mesh_obj("Farm_MainHousing", bm_hull, mat_agro, smooth=False, bevel_width=0.008))

    # Front Sloped Upper Control Brow & Fascia Bezel (Mat_DarkPanel)
    # Houses PowerToggle at (+0.34, -0.30, 1.16), StatusBeacon at (0, -0.28, 1.14), ChannelButton at (-0.34, -0.30, 1.16)
    bm_dark = bmesh.new()
    # Heavy overhanging front control brow (X: -0.50..+0.50, Y: -0.32..-0.10, Z: 1.08..1.20)
    add_box(bm_dark, (0.0, -0.21, 1.135), (1.00, 0.24, 0.115))
    # Angled instrument cheek panels at left (+X) & right (-X) control stations
    for sx in (-0.34, 0.34):
        add_box(bm_dark, (sx, -0.315, 1.155), (0.22, 0.055, 0.135), rot_euler=(math.radians(-14.0), 0.0, 0.0))
    # Front central recessed telemetry fascia strip between the two hatches
    add_box(bm_dark, (0.0, -0.268, 0.84), (0.24, 0.032, 0.40))
    # Lower front charging electronics bay grill
    add_box(bm_dark, (0.0, -0.268, 0.44), (0.78, 0.030, 0.24))
    for k in range(5):
        add_box(bm_dark, (0.0, -0.286, 0.36 + k * 0.040), (0.68, 0.016, 0.016))
    # Rear cooling fan cowling & recessed circular housing around Blender (+0.14, +0.535, 0.72)
    fan_x, fan_y, fan_z = 0.14, 0.535, 0.72
    add_box(bm_dark, (fan_x, 0.525, fan_z), (0.44, 0.040, 0.44))
    add_hollow_ring_y(bm_dark, (fan_x, 0.545, fan_z), 0.198, 0.168, 0.060, segs=28)
    for k in range(4):
        ang = math.radians(45.0 + k * 90.0)
        add_bolt(bm_dark, (fan_x + math.cos(ang) * 0.185, 0.580, fan_z + math.sin(ang) * 0.185),
                 radius=0.010, height=0.009, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    bake_objs.append(create_mesh_obj("Farm_ControlBrowAndPanels", bm_dark, mat_dark, smooth=False, bevel_width=0.005))

    # Protective Open Wire Guard Grille over Rear Cooling Fan (so spinning blades are super clear!)
    bm_guard = bmesh.new()
    add_hollow_ring_y(bm_guard, (fan_x, 0.576, fan_z), 0.174, 0.164, 0.012, segs=24)
    add_hollow_ring_y(bm_guard, (fan_x, 0.578, fan_z), 0.115, 0.106, 0.010, segs=24)
    add_hollow_ring_y(bm_guard, (fan_x, 0.580, fan_z), 0.056, 0.048, 0.010, segs=18)
    for k in range(4):
        ang = math.radians(k * 45.0)
        add_box(bm_guard, (fan_x, 0.578, fan_z), (0.340, 0.010, 0.010), rot_euler=(0.0, ang, 0.0))
    bake_objs.append(create_mesh_obj("Farm_VentFanGuard", bm_guard, mat_steel, smooth=False, bevel_width=0.0015))

    # =========================================================================
    # 3. Animated Cooling Impeller Fan (Farm_VentFan)
    #    Centered at Blender (+0.14, +0.535, 0.72) -> Unity (-0.14, 0.72, -0.535)
    #    Spins cleanly around local Z in Unity (Blender Y axis)
    # =========================================================================
    bm_fan = bmesh.new()
    add_cyl(bm_fan, (fan_x, fan_y + 0.006, fan_z), 0.042, 0.036, 0.044, segs=16,
            rot_euler=(math.pi * 0.5, 0.0, 0.0))
    # 6 pitched industrial impeller blades
    for k in range(6):
        ang = math.radians(k * 60.0)
        bx = fan_x + math.cos(ang) * 0.098
        bz = fan_z + math.sin(ang) * 0.098
        # Radial alignment around Y, then blade pitch 26 deg
        rot_m = (
            Matrix.Translation(Vector((bx, fan_y + 0.010, bz)))
            @ Euler((0.0, -ang, 0.0), 'XYZ').to_matrix().to_4x4()
            @ Euler((math.radians(26.0), 0.0, 0.0), 'XYZ').to_matrix().to_4x4()
            @ Matrix.Diagonal((0.115, 0.010, 0.046, 1.0))
        )
        bmesh.ops.create_cube(bm_fan, size=1.0, matrix=rot_m)
    bake_objs.append(create_mesh_obj("Farm_VentFan", bm_fan, mat_fan_rot, smooth=False, bevel_width=0.002))

    # =========================================================================
    # 4. Left (-X Unity = +X Blender) Seed Input & Right (+X Unity = -X Blender)
    #    Harvest Output Standardized Conveyor Portals (X in [-0.748, +0.748])
    #    Belt surface Z = 0.65m, inner width 0.64m (Y: -0.32..+0.32), outer 0.76m
    # =========================================================================
    bm_portals = bmesh.new()
    bm_flanges = bmesh.new()
    bm_curtains = bmesh.new()
    bm_rollers = bmesh.new()

    for sgn in (-1.0, 1.0):
        # Tunnel housing spans |X| = 0.48 .. 0.705, outer bolted flange spans 0.705 .. 0.742
        # Floor recessed to Z = 0.614 so steel feed rollers (r=0.018) sit proudly with top flush at Z = 0.650!
        portal_floor_z = CONVEYOR_SURFACE_Z - 0.036
        portal_clear_h = 0.436
        x0, x1 = (0.48, 0.705) if sgn > 0 else (-0.705, -0.48)
        fx0, fx1 = (0.705, 0.742) if sgn > 0 else (-0.742, -0.705)
        add_hollow_duct_x(bm_portals, x0, x1, 0.0, portal_floor_z, CONVEYOR_INNER_W, portal_clear_h, 0.048)
        add_hollow_duct_x(bm_flanges, fx0, fx1, 0.0, portal_floor_z, CONVEYOR_INNER_W, portal_clear_h, 0.062)

        # Support stanchions under portal floor down to skid rail (Z = 0.23)
        leg_x = sgn * 0.59
        leg_h = (portal_floor_z - 0.048) - 0.23
        for sy in (-0.28, 0.28):
            add_box(bm_portals, (leg_x, sy, 0.23 + leg_h * 0.5), (0.095, 0.075, leg_h))
            add_box(bm_flanges, (leg_x, sy, 0.242), (0.14, 0.12, 0.024))

        # 8 bolts around outer flange mouth (|X| = 0.745, strictly inside 0.75!)
        bx_bolt = sgn * 0.744
        for by, bz in [
            (-0.34, 1.08), (-0.11, 1.08), (0.11, 1.08), (0.34, 1.08),
            (-0.34, 0.585), (0.34, 0.585), (-0.34, 0.83), (0.34, 0.83),
        ]:
            add_bolt(bm_flanges, (bx_bolt, by, bz), radius=0.010, height=0.008,
                     rot_euler=(0.0, math.pi * 0.5, 0.0))

        # Steel feed rollers proudly visible with top flush at Z = 0.650m inside portal mouth
        for rx in (sgn * 0.55, sgn * 0.635, sgn * 0.715):
            add_cyl(bm_rollers, (rx, 0.0, CONVEYOR_SURFACE_Z - 0.018), 0.018, 0.018, CONVEYOR_INNER_W - 0.02,
                    segs=14, rot_euler=(math.pi * 0.5, 0.0, 0.0))

        # Hanging rubber dust curtain strips across top of portal mouth
        for k in range(5):
            fy = -0.24 + k * 0.12
            add_box(bm_curtains, (sgn * 0.69, fy, CONVEYOR_SURFACE_Z + 0.34), (0.010, 0.105, 0.115))

    bake_objs.append(create_mesh_obj("Farm_ConveyorPortals", bm_portals, mat_steel, smooth=False, bevel_width=0.005))
    bake_objs.append(create_mesh_obj("Farm_ConveyorFlanges", bm_flanges, mat_iron, smooth=False, bevel_width=0.003))
    bake_objs.append(create_mesh_obj("Farm_ConveyorRollers", bm_rollers, mat_steel, smooth=True))
    bake_objs.append(create_mesh_obj("Farm_ConveyorCurtains", bm_curtains, mat_rubber, smooth=False, bevel_width=0.002))

    # =========================================================================
    # 5. Front Manual Seed Hopper Hatch (+X Blender = -X Unity) &
    #    Harvest Output Catch Bin (-X Blender = +X Unity)
    #    SeedHatch zone: Unity (-0.46, 0.88, 0.24)
    #    OutputHatch zone: Unity (+0.46, 0.88, 0.24), Preview at (0.46, 0.88, 0.24)
    # =========================================================================
    bm_hatches = bmesh.new()
    # Left Front (+X Blender): Manual Seed Input Hopper Hatch centered at Blender (+0.34, -0.29, 0.84)
    sh_x, sh_y, sh_z = 0.32, -0.29, 0.84
    add_box(bm_hatches, (sh_x, sh_y, sh_z), (0.30, 0.09, 0.30))
    # Tilted seed pour hopper chute lip protruding forward
    add_box(bm_hatches, (sh_x, sh_y - 0.055, sh_z - 0.04), (0.25, 0.09, 0.18),
            rot_euler=(math.radians(24.0), 0.0, 0.0))
    # Top hinged dust lid & horizontal grab bar
    add_box(bm_hatches, (sh_x, sh_y - 0.035, sh_z + 0.12), (0.28, 0.11, 0.026),
            rot_euler=(math.radians(-16.0), 0.0, 0.0))

    # Right Front (-X Blender): Open-Front Harvest Output Catch Tray centered at Blender (-0.34, -0.29, 0.84)
    # Bottom tray sits cleanly below FarmStationOutputPreview (Unity 0.46, 0.88, 0.24)
    oh_x, oh_y, oh_z = -0.34, -0.29, 0.84
    # Recessed backplate & side cheeks
    add_box(bm_hatches, (oh_x, oh_y + 0.025, oh_z), (0.32, 0.04, 0.32))
    add_box(bm_hatches, (oh_x - 0.145, oh_y - 0.03, oh_z - 0.02), (0.032, 0.13, 0.28))
    add_box(bm_hatches, (oh_x + 0.145, oh_y - 0.03, oh_z - 0.02), (0.032, 0.13, 0.28))
    # Bottom catch tray floor & low front retaining lip
    add_box(bm_hatches, (oh_x, oh_y - 0.045, oh_z - 0.145), (0.32, 0.16, 0.032))
    add_box(bm_hatches, (oh_x, oh_y - 0.118, oh_z - 0.112), (0.32, 0.024, 0.068))
    # Top protective hood overhang
    add_box(bm_hatches, (oh_x, oh_y - 0.04, oh_z + 0.145), (0.32, 0.15, 0.032))

    bake_objs.append(create_mesh_obj("Farm_FrontHatches", bm_hatches, mat_steel, smooth=False, bevel_width=0.004))

    # Front Analog Pressure Gauge (reusable common part) between the two hatches
    bake_objs.extend(append_common_part(
        "gauge_round_analog.blend",
        "Farm_FrontGauge",
        location=(0.0, -0.286, 0.88),
        rotation_euler=(0.0, 0.0, 0.0),
        scale=(0.82, 0.82, 0.82),
        material_remap=part_mat_remap,
        fallback_mat=mat_brass,
        distort=0.20,
        seed=601,
        pin_plane="back",
    ))

    # =========================================================================
    # 6. Top Controls: PowerToggle (+0.34), ChannelButton (-0.34),
    #    StatusBeacon (0, -0.28, 1.14), and Top FilterBox Cradle (0, +0.18, 1.24)
    # =========================================================================
    # Heavy Industrial Red Power Switch at Blender (+0.34, -0.32, 1.16) -> Unity (-0.34, 1.16, +0.32)
    bm_pwr = bmesh.new()
    add_cyl(bm_pwr, (0.34, -0.345, 1.16), 0.056, 0.052, 0.048, segs=20,
            rot_euler=(math.pi * 0.5 - math.radians(14.0), 0.0, 0.0))
    add_cyl(bm_pwr, (0.34, -0.375, 1.168), 0.064, 0.058, 0.026, segs=20,
            rot_euler=(math.pi * 0.5 - math.radians(14.0), 0.0, 0.0))
    bake_objs.append(create_mesh_obj("Farm_PowerSwitch", bm_pwr, mat_btn_red, smooth=True))

    # Channel Selector Illuminated Button & Brass Bezel at Blender (-0.34, -0.32, 1.16) -> Unity (+0.34, 1.16, +0.32)
    bm_ch_led = bmesh.new()
    add_cyl(bm_ch_led, (-0.34, -0.355, 1.164), 0.054, 0.048, 0.036, segs=20,
            rot_euler=(math.pi * 0.5 - math.radians(14.0), 0.0, 0.0))
    create_mesh_obj("Farm_ChannelLed", bm_ch_led, mat_channel_led, smooth=True)

    # Top Single-Seed Filter Cradle at Blender (0.0, +0.18, 1.24) -> Unity (0.0, 1.24, -0.18)
    # Open-topped recessed dish so floating rotating FarmStationFilterPreview at Unity (0, 1.54, -0.18) is clear!
    bm_filter = bmesh.new()
    fx_c, fy_c, fz_c = 0.0, 0.18, 1.21
    # Heavy octagonal teal-painted pedestal plinth
    add_cyl(bm_filter, (fx_c, fy_c, fz_c), 0.215, 0.195, 0.11, segs=8)
    # Recessed inner dish collar (hollow ring around open seed bay)
    add_hollow_ring_z(bm_filter, (fx_c, fy_c, fz_c + 0.075), 0.195, 0.140, 0.055, segs=16)
    # 4 corner angled retaining prongs cradling the floating seed preview zone
    for k in range(4):
        ang = math.radians(45.0 + k * 90.0)
        px = fx_c + math.cos(ang) * 0.168
        py = fy_c + math.sin(ang) * 0.168
        add_box(bm_filter, (px, py, fz_c + 0.135), (0.036, 0.036, 0.095),
                rot_euler=(math.sin(ang) * math.radians(14.0), -math.cos(ang) * math.radians(14.0), ang))
    # Front filter lamp turret boss at Blender (0.0, -0.02, 1.32)
    add_cyl(bm_filter, (0.0, -0.02, 1.29), 0.042, 0.038, 0.11, segs=16)
    bake_objs.append(create_mesh_obj("Farm_FilterCradle", bm_filter, mat_agro_trim, smooth=False, bevel_width=0.004))

    # Dynamic Unbaked Filter Indicator Lamp (Farm_FilterLed) at Blender (0.0, -0.02, 1.38) -> Unity (0, 1.38, +0.02)
    bm_fled = bmesh.new()
    bmesh.ops.create_icosphere(bm_fled, subdivisions=2, radius=0.038,
                               matrix=Matrix.Translation(Vector((0.0, -0.02, 1.38))))
    create_mesh_obj("Farm_FilterLed", bm_fled, mat_filter_led, smooth=True)

    # Caged Warning Beacon at Top-Front Center: Blender (0.0, -0.26, 1.18) -> Lens at Unity (0, 1.27, +0.26)
    beacon_baked, beacon_dyn = append_common_part(
        "beacon_warning_light.blend",
        "Farm_Beacon",
        location=(0.0, -0.25, 1.185),
        scale=(0.86, 0.86, 0.86),
        material_remap=part_mat_remap,
        fallback_mat=mat_iron,
        distort=0.18,
        seed=602,
        pin_plane="bottom",
        unbaked_mat_names=unbaked_mat_names,
    )
    bake_objs.extend(beacon_baked)
    for dobj in beacon_dyn:
        if dobj.name.endswith("Beacon_Lens"):
            dobj.name = "Farm_StatusLed"

    # =========================================================================
    # 7. Brass Accents, Piping, Button Bezels, Hatch Handles & Telemetry Mast
    # =========================================================================
    bm_brass = bmesh.new()
    # Knurled brass collars around PowerToggle & ChannelButton
    for sx in (-0.34, 0.34):
        add_cyl(bm_brass, (sx, -0.335, 1.158), 0.072, 0.068, 0.026, segs=20,
                rot_euler=(math.pi * 0.5 - math.radians(14.0), 0.0, 0.0))
    # Brass rim inside FilterBox cradle
    add_hollow_ring_z(bm_brass, (fx_c, fy_c, fz_c + 0.105), 0.155, 0.135, 0.018, segs=16)
    # Brass grab handles & hinge pins on front hatches
    add_pipe_polyline(bm_brass, [
        (sh_x - 0.08, sh_y - 0.07, sh_z + 0.03),
        (sh_x - 0.08, sh_y - 0.115, sh_z + 0.03),
        (sh_x + 0.08, sh_y - 0.115, sh_z + 0.03),
        (sh_x + 0.08, sh_y - 0.07, sh_z + 0.03),
    ], 0.011, segs=10)
    add_pipe_polyline(bm_brass, [
        (oh_x - 0.11, oh_y - 0.125, oh_z - 0.11),
        (oh_x + 0.11, oh_y - 0.125, oh_z - 0.11),
    ], 0.011, segs=10)
    # Brass telemetry & pneumatic lines running from filter cradle down to rear mast & side bays
    add_pipe_polyline(bm_brass, [
        (-0.18, 0.24, 1.22), (-0.36, 0.36, 1.22), (-0.44, 0.44, 1.22),
    ], 0.016, segs=10)
    add_pipe_polyline(bm_brass, [
        (0.18, 0.18, 1.22), (0.44, 0.18, 1.22), (0.44, 0.18, 1.04),
    ], 0.015, segs=10)
    add_pipe_polyline(bm_brass, [
        (-0.46, 0.52, 0.36), (-0.46, 0.52, 0.52), (-0.34, 0.52, 0.52),
    ], 0.014, segs=10)
    # Stationary Ribbed Telemetry Mast at Blender (-0.44, +0.44, Z: 1.15..1.50) -> Unity (+0.44, 1.15..1.50, -0.44)
    mast_x, mast_y = -0.44, 0.44
    add_cyl(bm_brass, (mast_x, mast_y, 1.175), 0.082, 0.072, 0.045, segs=16)
    add_cyl(bm_brass, (mast_x, mast_y, 1.485), 0.048, 0.044, 0.036, segs=16)
    bake_objs.append(create_mesh_obj("Farm_BrassFittings", bm_brass, mat_brass, smooth=True))

    # Main Steel Telemetry Mast Column & Ribbed Collar
    bm_mast = bmesh.new()
    add_cyl(bm_mast, (mast_x, mast_y, 1.33), 0.032, 0.028, 0.31, segs=16)
    for k in range(3):
        add_hollow_ring_z(bm_mast, (mast_x, mast_y, 1.24 + k * 0.09), 0.044, 0.030, 0.016, segs=16)
    for k in range(4):
        ang = math.radians(45.0 + k * 90.0)
        add_bolt(bm_mast, (mast_x + math.cos(ang) * 0.064, mast_y + math.sin(ang) * 0.064, 1.20),
                 radius=0.008, height=0.008)
    bake_objs.append(create_mesh_obj("Farm_TelemetryMast", bm_mast, mat_steel, smooth=True))

    # =========================================================================
    # 8. Animated Rotating Wireless Telemetry Dish (Farm_AntennaDish)
    #    Pivot at Blender (-0.44, +0.44, 1.52) -> Unity (+0.44, 1.52, -0.44)
    #    At rest (yaw=0), parabolic face looks toward Blender -Y (= Unity +Z)
    # =========================================================================
    piv_x, piv_y, piv_z = -0.44, 0.44, 1.52
    bm_dish = bmesh.new()
    # Azimuth turntable servo hub & twin elevation yoke arms right on the pivot
    add_cyl(bm_dish, (piv_x, piv_y, piv_z + 0.018), 0.046, 0.044, 0.040, segs=16)
    for sx in (-0.042, 0.042):
        add_box(bm_dish, (piv_x + sx, piv_y, piv_z + 0.090), (0.016, 0.032, 0.125))
    # Rear counterweight electronics pod
    add_box(bm_dish, (piv_x, piv_y + 0.062, piv_z + 0.140), (0.090, 0.082, 0.082))
    # Parabolic reflector dish centered slightly forward/up of hub, tilted 14 deg upward
    dish_tilt = math.radians(-14.0)  # tilts -Y normal slightly upward toward +Z
    dish_center = Vector((piv_x, piv_y - 0.018, piv_z + 0.155))
    add_parabolic_dish(bm_dish, dish_center, radius=0.185, depth=0.056, thickness=0.014,
                       segs=24, rings=5, rot_euler=(dish_tilt, 0.0, 0.0))
    # Outer rolled stiffening rim & 4 radial rear dish ribs
    xf_dish = Matrix.Translation(dish_center) @ Euler((dish_tilt, 0.0, 0.0), 'XYZ').to_matrix().to_4x4()
    # Feed horn transceiver spike & 3 tripod struts extending from dish face toward -Y
    horn_tip = xf_dish @ Vector((0.0, -0.155, 0.0))
    horn_base = xf_dish @ Vector((0.0, 0.0, 0.0))
    add_pipe_segment(bm_dish, horn_base, horn_tip, 0.012, segs=10)
    bmesh.ops.create_icosphere(bm_dish, subdivisions=2, radius=0.024, matrix=Matrix.Translation(horn_tip))
    for k in range(3):
        ang = math.radians(90.0 + k * 120.0)
        rim_pt = xf_dish @ Vector((math.cos(ang) * 0.165, -0.048, math.sin(ang) * 0.165))
        add_pipe_segment(bm_dish, rim_pt, horn_tip, 0.006, segs=8)
    bake_objs.append(create_mesh_obj("Farm_AntennaDish", bm_dish, mat_dish_rot, smooth=True))

    # =========================================================================
    # 9. Rear-Right Waterproof Power Terminal Block
    #    Matches FarmBotStationNode.GetPowerTerminalPositions EXACTLY:
    #      posRed  = Unity (+0.40, 0.30, -0.56) -> Blender (-0.40, +0.56, 0.30)
    #      posBlue = Unity (+0.52, 0.30, -0.56) -> Blender (-0.52, +0.56, 0.30)
    #      posJunc = Unity (+0.46, 0.22, -0.64) -> Blender (-0.46, +0.64, 0.22)
    # =========================================================================
    bm_pbox = bmesh.new()
    # Cast-iron junction box mounted cleanly on rear wall
    add_box(bm_pbox, (-0.46, 0.535, 0.295), (0.24, 0.075, 0.155))
    add_box(bm_pbox, (-0.46, 0.574, 0.295), (0.20, 0.014, 0.125))
    for bx in (-0.54, -0.38):
        for bz in (0.245, 0.345):
            add_bolt(bm_pbox, (bx, 0.584, bz), radius=0.008, height=0.008, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    # Protective collars around Red & Blue lugs + downward junction conduit to posJunction (-0.46, +0.64, 0.22)
    for tx in (-0.40, -0.52):
        add_cyl(bm_pbox, (tx, 0.576, 0.30), 0.028, 0.026, 0.020, segs=14, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    add_pipe_polyline(bm_pbox, [
        (-0.46, 0.575, 0.24), (-0.46, 0.62, 0.22), (-0.46, 0.62, 0.14),
    ], 0.015, segs=10)
    bake_objs.append(create_mesh_obj("Farm_PowerTerminalBox", bm_pbox, mat_iron, smooth=False, bevel_width=0.003))

    # Independent Red & Blue insulated terminals (UNBAKED)
    bm_red_t = bmesh.new()
    add_cyl(bm_red_t, (-0.40, 0.585, 0.30), 0.019, 0.019, 0.044, segs=14, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    create_mesh_obj("Farm_RedTerminal", bm_red_t, mat_red_term, smooth=True)

    bm_blue_t = bmesh.new()
    add_cyl(bm_blue_t, (-0.52, 0.585, 0.30), 0.019, 0.019, 0.044, segs=14, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    create_mesh_obj("Farm_BlueTerminal", bm_blue_t, mat_blue_term, smooth=True)

    # =========================================================================
    # 10. Cycles Contact AO Bake -> Save .blend -> Export .obj -> Previews
    # =========================================================================
    bake_ao_atlas(bake_objs, source_bake_mats)

    blend_path = os.path.join(OUT_DIR, "farm_bot_station.blend")
    obj_path = os.path.join(OUT_DIR, "farm_bot_station.obj")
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

    min_v = Vector((1e9, 1e9, 1e9))
    max_v = Vector((-1e9, -1e9, -1e9))
    total_tris = 0
    mesh_objs = [o for o in bpy.context.scene.objects if o.type == 'MESH']
    for o in mesh_objs:
        tris = sum(max(0, len(p.vertices) - 2) for p in o.data.polygons)
        total_tris += tris
        for v in o.data.vertices:
            w = o.matrix_world @ v.co
            min_v.x = min(min_v.x, w.x)
            min_v.y = min(min_v.y, w.y)
            min_v.z = min(min_v.z, w.z)
            max_v.x = max(max_v.x, w.x)
            max_v.y = max(max_v.y, w.y)
            max_v.z = max(max_v.z, w.z)

    size_v = max_v - min_v
    print(f"[FarmBotStation] Exported {obj_path} (parts={len(mesh_objs)}, total_tris={total_tris})")
    print(f"[FarmBotStation] Blender BBox: X=[{min_v.x:.3f}, {max_v.x:.3f}] ({size_v.x:.3f}m), "
          f"Y=[{min_v.y:.3f}, {max_v.y:.3f}] ({size_v.y:.3f}m), "
          f"Z=[{min_v.z:.3f}, {max_v.z:.3f}] ({size_v.z:.3f}m)")

    # 3-point sunlit studio lighting for previews
    for lname, lloc, lrot, energy, lcol in [
        ("KeySun", (3.5, -4.5, 5.0), (math.radians(46), 0.0, math.radians(36)), 3.6, (1.0, 0.96, 0.88)),
        ("FillSun", (-4.0, -2.5, 3.5), (math.radians(54), 0.0, math.radians(-52)), 1.5, (0.76, 0.88, 1.0)),
        ("RimSun", (0.0, 4.5, 4.0), (math.radians(130), 0.0, 0.0), 1.4, (0.95, 0.92, 0.86)),
    ]:
        ldata = bpy.data.lights.new(lname, type='SUN')
        ldata.energy = energy
        ldata.color = lcol
        lobj = bpy.data.objects.new(lname, ldata)
        bpy.context.collection.objects.link(lobj)
        lobj.location = Vector(lloc)
        lobj.rotation_euler = Euler(lrot, 'XYZ')

    # Hero preview (Front-Right 3/4 view showing docking ramp, hatches, controls, beacon, full dish)
    render_preview((-2.65, -3.15, 2.05), (0.0, -0.02, 0.90), os.path.join(OUT_DIR, "preview_hero.png"))
    # Rear preview (Rear 3/4 view showing vent fan, power terminal block, full telemetry dish, side portal)
    render_preview((2.55, 3.15, 1.95), (0.0, 0.12, 0.90), os.path.join(OUT_DIR, "preview_rear.png"))
    print("[FarmBotStation] Rendered preview_hero.png and preview_rear.png")


if __name__ == "__main__":
    build_farm_bot_station()
