import bpy
import bmesh
import math
import os
import time
from mathutils import Vector, Matrix, Euler

OUT_DIR = r"C:\Users\77578\.gemini\antigravity\scratch\Industrial Raft\assets\models\conveyor_splitter"
os.makedirs(OUT_DIR, exist_ok=True)

TILE_SIZE = 1.50
HALF_TILE = 0.75
INNER_W = 0.64
BELT_W = 0.60
SURFACE_Z = 0.65
CLEAR_H = 0.52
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


def make_simple_mat(name, color, metallic=0.15, roughness=0.55, emission=None, emission_strength=0.0, alpha=1.0):
    mat = bpy.data.materials.new(name=name)
    mat.use_nodes = True
    nt = mat.node_tree
    bsdf = next((n for n in nt.nodes if n.type == 'BSDF_PRINCIPLED'), None)
    if bsdf:
        bsdf.inputs["Base Color"].default_value = srgb_rgba(color)
        bsdf.inputs["Metallic"].default_value = metallic
        bsdf.inputs["Roughness"].default_value = roughness
        if "Alpha" in bsdf.inputs:
            bsdf.inputs["Alpha"].default_value = alpha
        if emission is not None and "Emission Color" in bsdf.inputs:
            bsdf.inputs["Emission Color"].default_value = srgb_rgba(emission)
            bsdf.inputs["Emission Strength"].default_value = emission_strength
    return mat


def make_belt_track_preview_mat(name="Mat_BeltTrack"):
    mat = bpy.data.materials.new(name=name)
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])

    tc = nt.nodes.new("ShaderNodeTexCoord")
    sep = nt.nodes.new("ShaderNodeSeparateXYZ")
    nt.links.new(tc.outputs["UV"], sep.inputs["Vector"])

    sub_u = nt.nodes.new("ShaderNodeMath")
    sub_u.operation = 'SUBTRACT'
    sub_u.inputs[1].default_value = 0.5
    nt.links.new(sep.outputs["X"], sub_u.inputs[0])

    abs_u = nt.nodes.new("ShaderNodeMath")
    abs_u.operation = 'ABSOLUTE'
    nt.links.new(sub_u.outputs["Value"], abs_u.inputs[0])

    mul_u = nt.nodes.new("ShaderNodeMath")
    mul_u.operation = 'MULTIPLY'
    mul_u.inputs[1].default_value = 1.4
    nt.links.new(abs_u.outputs["Value"], mul_u.inputs[0])

    mul_v = nt.nodes.new("ShaderNodeMath")
    mul_v.operation = 'MULTIPLY'
    mul_v.inputs[1].default_value = 2.0
    nt.links.new(sep.outputs["Y"], mul_v.inputs[0])

    comb = nt.nodes.new("ShaderNodeMath")
    comb.operation = 'ADD'
    nt.links.new(mul_v.outputs["Value"], comb.inputs[0])
    nt.links.new(mul_u.outputs["Value"], comb.inputs[1])

    frac = nt.nodes.new("ShaderNodeMath")
    frac.operation = 'FRACT'
    nt.links.new(comb.outputs["Value"], frac.inputs[0])

    rib = nt.nodes.new("ShaderNodeMapRange")
    rib.inputs["From Min"].default_value = 0.72
    rib.inputs["From Max"].default_value = 0.84
    rib.clamp = True
    nt.links.new(frac.outputs["Value"], rib.inputs["Value"])

    mix_rib = nt.nodes.new("ShaderNodeMix")
    mix_rib.data_type = 'RGBA'
    mix_rib.inputs["A"].default_value = srgb_rgba((0.10, 0.11, 0.12))
    mix_rib.inputs["B"].default_value = srgb_rgba((0.20, 0.22, 0.24))
    nt.links.new(rib.outputs["Result"], mix_rib.inputs["Factor"])

    nt.links.new(mix_rib.outputs["Result"], bsdf.inputs["Base Color"])
    bsdf.inputs["Metallic"].default_value = 0.08
    bsdf.inputs["Roughness"].default_value = 0.74
    return mat


def make_stylized_bake_mat(
    name,
    color,
    metallic=0.35,
    roughness=0.55,
    style="metal",
    bump_strength=0.25,
    edge_wear_strength=0.74,
    rust_amount=0.36,
    ao_only_local=False,
):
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

    noise_mid = nt.nodes.new("ShaderNodeTexNoise")
    noise_mid.inputs["Scale"].default_value = 10.5
    noise_mid.inputs["Detail"].default_value = 7.0
    noise_mid.inputs["Roughness"].default_value = 0.65
    nt.links.new(geom.outputs["Position"], noise_mid.inputs["Vector"])

    noise_fine = nt.nodes.new("ShaderNodeTexNoise")
    noise_fine.inputs["Scale"].default_value = 28.0
    noise_fine.inputs["Detail"].default_value = 6.0
    noise_fine.inputs["Roughness"].default_value = 0.68
    nt.links.new(geom.outputs["Position"], noise_fine.inputs["Vector"])

    map_drip = nt.nodes.new("ShaderNodeMapping")
    map_drip.inputs["Scale"].default_value = (9.0, 9.0, 2.0)
    nt.links.new(geom.outputs["Position"], map_drip.inputs["Vector"])
    noise_drip = nt.nodes.new("ShaderNodeTexNoise")
    noise_drip.inputs["Scale"].default_value = 1.8
    noise_drip.inputs["Detail"].default_value = 6.0
    noise_drip.inputs["Roughness"].default_value = 0.65
    nt.links.new(map_drip.outputs["Vector"], noise_drip.inputs["Vector"])

    col_lin = (_s2l(color[0]), _s2l(color[1]), _s2l(color[2]))

    if style == "hazard":
        add_xz = nt.nodes.new("ShaderNodeMath")
        add_xz.operation = 'ADD'
        nt.links.new(sep_pos.outputs["X"], add_xz.inputs[0])
        nt.links.new(sep_pos.outputs["Z"], add_xz.inputs[1])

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
        map_wood.inputs["Scale"].default_value = (14.0, 2.0, 14.0)
        nt.links.new(geom.outputs["Position"], map_wood.inputs["Vector"])
        noise_wood = nt.nodes.new("ShaderNodeTexNoise")
        noise_wood.inputs["Scale"].default_value = 3.2
        noise_wood.inputs["Detail"].default_value = 8.0
        noise_wood.inputs["Distortion"].default_value = 0.65
        nt.links.new(map_wood.outputs["Vector"], noise_wood.inputs["Vector"])

        mix_base = nt.nodes.new("ShaderNodeMix")
        mix_base.data_type = 'RGBA'
        mix_base.inputs["A"].default_value = (col_lin[0] * 0.54, col_lin[1] * 0.50, col_lin[2] * 0.44, 1.0)
        mix_base.inputs["B"].default_value = (min(1.0, col_lin[0] * 1.28), min(1.0, col_lin[1] * 1.22), min(1.0, col_lin[2] * 1.15), 1.0)
        nt.links.new(noise_wood.outputs["Fac"], mix_base.inputs["Factor"])
        base_col_socket = mix_base.outputs["Result"]
    else:
        mix_base = nt.nodes.new("ShaderNodeMix")
        mix_base.data_type = 'RGBA'
        mix_base.inputs["A"].default_value = (col_lin[0] * 0.74, col_lin[1] * 0.76, col_lin[2] * 0.78, 1.0)
        mix_base.inputs["B"].default_value = (min(1.0, col_lin[0] * 1.20), min(1.0, col_lin[1] * 1.18), min(1.0, col_lin[2] * 1.16), 1.0)
        nt.links.new(noise_macro.outputs["Fac"], mix_base.inputs["Factor"])
        base_col_socket = mix_base.outputs["Result"]

    z_grad = nt.nodes.new("ShaderNodeMapRange")
    z_grad.inputs["From Min"].default_value = 0.02
    z_grad.inputs["From Max"].default_value = 1.45
    z_grad.clamp = True
    nt.links.new(sep_pos.outputs["Z"], z_grad.inputs["Value"])

    inv_z = nt.nodes.new("ShaderNodeMath")
    inv_z.operation = 'SUBTRACT'
    inv_z.inputs[0].default_value = 1.0
    nt.links.new(z_grad.outputs["Result"], inv_z.inputs[1])

    bot_grime = nt.nodes.new("ShaderNodeMath")
    bot_grime.operation = 'MULTIPLY'
    bot_grime.inputs[1].default_value = 0.30 if style != "wood" else 0.18
    nt.links.new(inv_z.outputs["Value"], bot_grime.inputs[0])

    mix_z_dark = nt.nodes.new("ShaderNodeMix")
    mix_z_dark.data_type = 'RGBA'
    mix_z_dark.inputs["B"].default_value = srgb_rgba((0.10, 0.085, 0.075))
    nt.links.new(bot_grime.outputs["Value"], mix_z_dark.inputs["Factor"])
    nt.links.new(base_col_socket, mix_z_dark.inputs["A"])

    rust_blend = nt.nodes.new("ShaderNodeMath")
    rust_blend.operation = 'MULTIPLY_ADD'
    rust_blend.inputs[1].default_value = 0.62
    nt.links.new(noise_drip.outputs["Fac"], rust_blend.inputs[0])
    mul_macro_r = nt.nodes.new("ShaderNodeMath")
    mul_macro_r.operation = 'MULTIPLY'
    mul_macro_r.inputs[1].default_value = 0.38
    nt.links.new(noise_macro.outputs["Fac"], mul_macro_r.inputs[0])
    nt.links.new(mul_macro_r.outputs["Value"], rust_blend.inputs[2])

    rust_mask_raw = nt.nodes.new("ShaderNodeMapRange")
    rust_mask_raw.inputs["From Min"].default_value = 0.56
    rust_mask_raw.inputs["From Max"].default_value = 0.77
    rust_mask_raw.clamp = True
    nt.links.new(rust_blend.outputs["Value"], rust_mask_raw.inputs["Value"])

    rust_mask = nt.nodes.new("ShaderNodeMath")
    rust_mask.operation = 'MULTIPLY'
    rust_mask.inputs[1].default_value = rust_amount
    nt.links.new(rust_mask_raw.outputs["Result"], rust_mask.inputs[0])

    mix_rust = nt.nodes.new("ShaderNodeMix")
    mix_rust.data_type = 'RGBA'
    mix_rust.inputs["B"].default_value = srgb_rgba((0.38, 0.17, 0.07)) if style != "wood" else srgb_rgba((0.56, 0.52, 0.46))
    nt.links.new(rust_mask.outputs["Value"], mix_rust.inputs["Factor"])
    nt.links.new(mix_z_dark.outputs["Result"], mix_rust.inputs["A"])

    bevel_node = nt.nodes.new("ShaderNodeBevel")
    bevel_node.samples = 4
    bevel_node.inputs["Radius"].default_value = 0.020

    vec_dist = nt.nodes.new("ShaderNodeVectorMath")
    vec_dist.operation = 'DISTANCE'
    nt.links.new(geom.outputs["Normal"], vec_dist.inputs[0])
    nt.links.new(bevel_node.outputs["Normal"], vec_dist.inputs[1])

    edge_noise_mul = nt.nodes.new("ShaderNodeMath")
    edge_noise_mul.operation = 'MULTIPLY'
    nt.links.new(vec_dist.outputs["Value"], edge_noise_mul.inputs[0])

    edge_noise_bias = nt.nodes.new("ShaderNodeMapRange")
    edge_noise_bias.inputs["From Min"].default_value = 0.28
    edge_noise_bias.inputs["From Max"].default_value = 0.78
    edge_noise_bias.inputs["To Min"].default_value = 0.25
    edge_noise_bias.inputs["To Max"].default_value = 1.45
    edge_noise_bias.clamp = True
    nt.links.new(noise_mid.outputs["Fac"], edge_noise_bias.inputs["Value"])
    nt.links.new(edge_noise_bias.outputs["Result"], edge_noise_mul.inputs[1])

    edge_ramp = nt.nodes.new("ShaderNodeMapRange")
    edge_ramp.inputs["From Min"].default_value = 0.075
    edge_ramp.inputs["From Max"].default_value = 0.28
    edge_ramp.clamp = True
    nt.links.new(edge_noise_mul.outputs["Value"], edge_ramp.inputs["Value"])

    edge_mask = nt.nodes.new("ShaderNodeMath")
    edge_mask.operation = 'MULTIPLY'
    edge_mask.inputs[1].default_value = edge_wear_strength
    nt.links.new(edge_ramp.outputs["Result"], edge_mask.inputs[0])

    bare_col = srgb_rgba((0.68, 0.71, 0.75)) if style != "wood" else srgb_rgba((0.68, 0.58, 0.44))
    mix_edge = nt.nodes.new("ShaderNodeMix")
    mix_edge.data_type = 'RGBA'
    mix_edge.inputs["B"].default_value = bare_col
    nt.links.new(edge_mask.outputs["Value"], mix_edge.inputs["Factor"])
    nt.links.new(mix_rust.outputs["Result"], mix_edge.inputs["A"])

    ao_node = nt.nodes.new("ShaderNodeAmbientOcclusion")
    ao_node.samples = 16
    ao_node.only_local = ao_only_local
    ao_node.inputs["Distance"].default_value = 0.40

    ao_contrast = nt.nodes.new("ShaderNodeMapRange")
    ao_contrast.inputs["From Min"].default_value = 0.16
    ao_contrast.inputs["From Max"].default_value = 0.94
    ao_contrast.inputs["To Min"].default_value = 0.0
    ao_contrast.inputs["To Max"].default_value = 1.0
    ao_contrast.clamp = True
    nt.links.new(ao_node.outputs["AO"], ao_contrast.inputs["Value"])

    ao_tint = nt.nodes.new("ShaderNodeMix")
    ao_tint.data_type = 'RGBA'
    ao_tint.inputs["A"].default_value = srgb_rgba((0.20, 0.15, 0.12))
    ao_tint.inputs["B"].default_value = (1.0, 1.0, 1.0, 1.0)
    nt.links.new(ao_contrast.outputs["Result"], ao_tint.inputs["Factor"])

    final_albedo = nt.nodes.new("ShaderNodeMix")
    final_albedo.name = "OUT_ALBEDO"
    final_albedo.data_type = 'RGBA'
    final_albedo.blend_type = 'MULTIPLY'
    final_albedo.inputs["Factor"].default_value = 0.75
    nt.links.new(mix_edge.outputs["Result"], final_albedo.inputs["A"])
    nt.links.new(ao_tint.outputs["Result"], final_albedo.inputs["B"])

    met_rust = nt.nodes.new("ShaderNodeMapRange")
    met_rust.inputs["To Min"].default_value = metallic
    met_rust.inputs["To Max"].default_value = max(0.04, metallic * 0.20)
    met_rust.clamp = True
    nt.links.new(rust_mask.outputs["Value"], met_rust.inputs["Value"])

    final_metallic = nt.nodes.new("ShaderNodeMix")
    final_metallic.name = "OUT_METALLIC"
    final_metallic.data_type = 'FLOAT'
    final_metallic.inputs["B"].default_value = 0.86 if style != "wood" else 0.02
    nt.links.new(edge_mask.outputs["Value"], final_metallic.inputs["Factor"])
    nt.links.new(met_rust.outputs["Result"], final_metallic.inputs["A"])

    rough_base = nt.nodes.new("ShaderNodeMapRange")
    rough_base.inputs["To Min"].default_value = max(0.22, roughness - 0.08)
    rough_base.inputs["To Max"].default_value = min(0.92, roughness + 0.14)
    nt.links.new(noise_mid.outputs["Fac"], rough_base.inputs["Value"])

    rough_rust = nt.nodes.new("ShaderNodeMix")
    rough_rust.data_type = 'FLOAT'
    rough_rust.inputs["B"].default_value = 0.88
    nt.links.new(rust_mask.outputs["Value"], rough_rust.inputs["Factor"])
    nt.links.new(rough_base.outputs["Result"], rough_rust.inputs["A"])

    final_roughness = nt.nodes.new("ShaderNodeMix")
    final_roughness.name = "OUT_ROUGHNESS"
    final_roughness.data_type = 'FLOAT'
    final_roughness.inputs["B"].default_value = 0.28 if style != "wood" else 0.72
    nt.links.new(edge_mask.outputs["Value"], final_roughness.inputs["Factor"])
    nt.links.new(rough_rust.outputs["Result"], final_roughness.inputs["A"])

    out_ao = nt.nodes.new("ShaderNodeMath")
    out_ao.name = "OUT_AO"
    out_ao.operation = 'MULTIPLY'
    out_ao.inputs[1].default_value = 1.0
    nt.links.new(ao_contrast.outputs["Result"], out_ao.inputs[0])

    bump_mix = nt.nodes.new("ShaderNodeMath")
    bump_mix.operation = 'MULTIPLY_ADD'
    bump_mix.inputs[1].default_value = 0.55
    nt.links.new(noise_mid.outputs["Fac"], bump_mix.inputs[0])
    nt.links.new(noise_fine.outputs["Fac"], bump_mix.inputs[2])

    bump_node = nt.nodes.new("ShaderNodeBump")
    bump_node.inputs["Strength"].default_value = bump_strength
    bump_node.inputs["Distance"].default_value = 0.007
    nt.links.new(bump_mix.outputs["Value"], bump_node.inputs["Height"])

    nt.links.new(final_albedo.outputs["Result"], bsdf.inputs["Base Color"])
    nt.links.new(final_metallic.outputs["Result"], bsdf.inputs["Metallic"])
    nt.links.new(final_roughness.outputs["Result"], bsdf.inputs["Roughness"])
    nt.links.new(bump_node.outputs["Normal"], bsdf.inputs["Normal"])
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


def create_mesh_obj(name, bm, mat, smooth=False, bevel_width=0.0, bevel_segments=2, auto_box_uv=True):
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

    if auto_box_uv:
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


def add_bolt(bm, center, radius=0.013, height=0.012, rot_euler=(0, 0, 0)):
    add_cyl(bm, center, radius, radius * 0.92, height, segs=6, rot_euler=rot_euler)


def add_brace_beam(bm, p0, p1, width, thickness):
    v0, v1 = Vector(p0), Vector(p1)
    diff = v1 - v0
    length = diff.length
    if length < 1e-4:
        return
    mid = (v0 + v1) * 0.5
    quat = Vector((0, 0, 1)).rotation_difference(diff.normalized())
    mat = Matrix.Translation(mid) @ quat.to_matrix().to_4x4() @ Matrix.Diagonal((width, thickness, length, 1.0))
    bmesh.ops.create_cube(bm, size=1.0, matrix=mat)


def bake_atlas_maps(bake_objs, source_mats):
    t0 = time.time()
    print(f"[ConveyorSplitter] Smart-UV packing {len(bake_objs)} parts into {BAKE_RES}x{BAKE_RES} atlas...")

    bpy.ops.object.select_all(action='DESELECT')
    for o in bake_objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = bake_objs[0]

    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(
        angle_limit=math.radians(66.0),
        island_margin=0.008,
        area_weight=0.0,
        correct_aspect=True,
        scale_to_bounds=True,
    )
    bpy.ops.object.mode_set(mode='OBJECT')

    scene = bpy.context.scene
    scene.render.engine = 'CYCLES'
    scene.cycles.device = 'CPU'
    scene.cycles.samples = 16
    scene.cycles.use_adaptive_sampling = False
    scene.cycles.use_denoising = False
    scene.render.bake.margin = 6
    scene.render.bake.use_clear = True
    scene.render.bake.use_selected_to_active = False

    def _prepare_target_image(img_name, is_data=False):
        img = bpy.data.images.new(img_name, width=BAKE_RES, height=BAKE_RES, alpha=False, float_buffer=False)
        img.colorspace_settings.name = 'Non-Color' if is_data else 'sRGB'
        for mat in source_mats:
            nt = mat.node_tree
            tex_node = nt.nodes.get("BAKE_TARGET_IMG")
            if tex_node is None:
                tex_node = nt.nodes.new("ShaderNodeTexImage")
                tex_node.name = "BAKE_TARGET_IMG"
            tex_node.image = img
            for n in nt.nodes:
                n.select = False
            tex_node.select = True
            nt.nodes.active = tex_node
        return img

    def _bake_emit(node_name, socket_name, img_name, is_data=False):
        img = _prepare_target_image(img_name, is_data=is_data)
        for mat in source_mats:
            nt = mat.node_tree
            out = nt.nodes.get("MatOutput")
            src = nt.nodes.get(node_name)
            emit = nt.nodes.get("BAKE_EMIT")
            if emit is None:
                emit = nt.nodes.new("ShaderNodeEmission")
                emit.name = "BAKE_EMIT"
            if src is not None and out is not None:
                nt.links.new(src.outputs[socket_name], emit.inputs["Color"])
                nt.links.new(emit.outputs["Emission"], out.inputs["Surface"])
        bpy.ops.object.bake(type='EMIT')
        return img

    img_alb = _bake_emit("OUT_ALBEDO", "Result", "Bake_Albedo", is_data=False)
    albedo_path = os.path.join(OUT_DIR, "conveyor_splitter_albedo.png")
    img_alb.filepath_raw = albedo_path
    img_alb.file_format = 'PNG'
    img_alb.save()

    img_met = _bake_emit("OUT_METALLIC", "Result", "Bake_Metallic", is_data=True)
    img_rough = _bake_emit("OUT_ROUGHNESS", "Result", "Bake_Roughness", is_data=True)

    img_ao = _bake_emit("OUT_AO", "Value", "Bake_AO", is_data=True)
    ao_path = os.path.join(OUT_DIR, "conveyor_splitter_ao.png")
    img_ao.filepath_raw = ao_path
    img_ao.file_format = 'PNG'
    img_ao.save()

    met_px = list(img_met.pixels)
    rough_px = list(img_rough.pixels)
    total_px = BAKE_RES * BAKE_RES
    packed = [0.0] * (total_px * 4)
    for i in range(total_px):
        idx = i * 4
        m = max(0.0, min(1.0, met_px[idx]))
        s = max(0.0, min(1.0, 1.0 - rough_px[idx]))
        packed[idx] = m
        packed[idx + 1] = m
        packed[idx + 2] = m
        packed[idx + 3] = s
    img_mg = bpy.data.images.new("Bake_MetGloss", width=BAKE_RES, height=BAKE_RES, alpha=True, float_buffer=False)
    img_mg.colorspace_settings.name = 'Non-Color'
    img_mg.pixels.foreach_set(packed)
    metgloss_path = os.path.join(OUT_DIR, "conveyor_splitter_metgloss.png")
    img_mg.filepath_raw = metgloss_path
    img_mg.file_format = 'PNG'
    img_mg.save()

    for mat in source_mats:
        nt = mat.node_tree
        out = nt.nodes.get("MatOutput")
        bsdf = nt.nodes.get("MainBSDF")
        if out is not None and bsdf is not None:
            nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
    img_nrm = _prepare_target_image("Bake_Normal", is_data=True)
    bpy.ops.object.bake(type='NORMAL', normal_space='TANGENT')
    normal_path = os.path.join(OUT_DIR, "conveyor_splitter_normal.png")
    img_nrm.filepath_raw = normal_path
    img_nrm.file_format = 'PNG'
    img_nrm.save()

    mat_baked = bpy.data.materials.new(name="Mat_SplitterBaked")
    mat_baked.use_nodes = True
    nt = mat_baked.node_tree
    nt.nodes.clear()
    out_b = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    nt.links.new(bsdf.outputs["BSDF"], out_b.inputs["Surface"])

    tex_alb = nt.nodes.new("ShaderNodeTexImage")
    tex_alb.image = bpy.data.images.load(albedo_path)
    tex_alb.image.colorspace_settings.name = 'sRGB'
    nt.links.new(tex_alb.outputs["Color"], bsdf.inputs["Base Color"])

    tex_mg = nt.nodes.new("ShaderNodeTexImage")
    tex_mg.image = bpy.data.images.load(metgloss_path)
    tex_mg.image.colorspace_settings.name = 'Non-Color'
    nt.links.new(tex_mg.outputs["Color"], bsdf.inputs["Metallic"])

    inv_s = nt.nodes.new("ShaderNodeMath")
    inv_s.operation = 'SUBTRACT'
    inv_s.inputs[0].default_value = 1.0
    nt.links.new(tex_mg.outputs["Alpha"], inv_s.inputs[1])
    nt.links.new(inv_s.outputs["Value"], bsdf.inputs["Roughness"])

    tex_nrm = nt.nodes.new("ShaderNodeTexImage")
    tex_nrm.image = bpy.data.images.load(normal_path)
    tex_nrm.image.colorspace_settings.name = 'Non-Color'
    nrm_map = nt.nodes.new("ShaderNodeNormalMap")
    nrm_map.inputs["Strength"].default_value = 0.85
    nt.links.new(tex_nrm.outputs["Color"], nrm_map.inputs["Color"])
    nt.links.new(nrm_map.outputs["Normal"], bsdf.inputs["Normal"])

    for o in bake_objs:
        o.data.materials.clear()
        o.data.materials.append(mat_baked)

    print(f"[ConveyorSplitter] Baked 4 PBR atlas maps in {time.time() - t0:.1f}s")
    return mat_baked


def render_preview(cam_loc, target_loc, out_path):
    scene = bpy.context.scene
    scene.render.engine = 'BLENDER_EEVEE'
    scene.render.resolution_x = 1280
    scene.render.resolution_y = 820
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = 'PNG'
    scene.render.filepath = out_path

    if scene.world is None:
        scene.world = bpy.data.worlds.new("PreviewWorld")
    scene.world.use_nodes = True
    bg = next((n for n in scene.world.node_tree.nodes if n.type == 'BACKGROUND'), None)
    if bg:
        bg.inputs[0].default_value = (0.14, 0.22, 0.30, 1.0)
        bg.inputs[1].default_value = 1.0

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


def build_conveyor_splitter():
    clear_scene()

    mat_steel = make_stylized_bake_mat("Mat_WeatheredSteel", (0.44, 0.46, 0.48), metallic=0.44, roughness=0.58, style="metal", bump_strength=0.26, edge_wear_strength=0.78, rust_amount=0.36)
    mat_iron = make_stylized_bake_mat("Mat_CastIron", (0.21, 0.23, 0.26), metallic=0.48, roughness=0.62, style="metal", bump_strength=0.30, edge_wear_strength=0.78, rust_amount=0.36)
    mat_hull = make_stylized_bake_mat("Mat_SplitterHull", (0.18, 0.38, 0.43), metallic=0.28, roughness=0.58, style="metal", bump_strength=0.24, edge_wear_strength=0.82, rust_amount=0.38)
    mat_wood = make_stylized_bake_mat("Mat_Driftwood", (0.46, 0.31, 0.19), metallic=0.04, roughness=0.82, style="wood", bump_strength=0.34, edge_wear_strength=0.45, rust_amount=0.28)
    mat_hazard = make_stylized_bake_mat("Mat_HazardYellow", (0.86, 0.64, 0.12), metallic=0.14, roughness=0.56, style="hazard", bump_strength=0.20, edge_wear_strength=0.70, rust_amount=0.26)
    mat_brass = make_stylized_bake_mat("Mat_Brass", (0.78, 0.60, 0.22), metallic=0.80, roughness=0.38, style="metal", bump_strength=0.16, edge_wear_strength=0.55, rust_amount=0.18)
    mat_roller = make_stylized_bake_mat("Mat_RollerSteel", (0.64, 0.67, 0.71), metallic=0.76, roughness=0.40, style="metal", bump_strength=0.18, edge_wear_strength=0.60, rust_amount=0.16, ao_only_local=True)

    mat_belt = make_belt_track_preview_mat("Mat_BeltTrack")
    mat_glass = make_simple_mat("Mat_GlassWindow", (0.62, 0.84, 0.90), metallic=0.10, roughness=0.14, alpha=0.32)
    mat_led_main = make_simple_mat("Mat_StatusLed", (0.16, 0.94, 0.60), metallic=0.05, roughness=0.20, emission=(0.16, 0.94, 0.60), emission_strength=3.2)
    mat_led_left = make_simple_mat("Mat_LeftFilterLed", (0.20, 0.72, 1.0), metallic=0.05, roughness=0.20, emission=(0.20, 0.72, 1.0), emission_strength=2.8)
    mat_led_right = make_simple_mat("Mat_RightFilterLed", (1.0, 0.64, 0.16), metallic=0.05, roughness=0.20, emission=(1.0, 0.64, 0.16), emission_strength=2.8)

    source_bake_mats = [mat_steel, mat_iron, mat_hull, mat_wood, mat_hazard, mat_brass, mat_roller]
    bake_objs = []

    # 1. Heavy 4-Leg Steel Undercarriage + Cross-Shaped 4-Port Bed Deck (Z = 0.04 .. 0.64)
    bm_steel = bmesh.new()
    # Central square transfer table under-pan
    add_box(bm_steel, (0.0, 0.0, SURFACE_Z - 0.068), (0.82, 0.82, 0.092))
    # 4 Port extension aprons (reaching exact +-0.75m edges on +-X and +-Y!)
    add_box(bm_steel, (0.0, 0.56, SURFACE_Z - 0.062), (INNER_W + 0.12, 0.38, 0.080))   # Rear inlet (+Y)
    add_box(bm_steel, (0.0, -0.56, SURFACE_Z - 0.062), (INNER_W + 0.12, 0.38, 0.080))  # Front outlet (-Y)
    add_box(bm_steel, (0.56, 0.0, SURFACE_Z - 0.062), (0.38, INNER_W + 0.12, 0.080))   # Left outlet (+X Blender = -X Unity)
    add_box(bm_steel, (-0.56, 0.0, SURFACE_Z - 0.062), (0.38, INNER_W + 0.12, 0.080))  # Right outlet (-X Blender = +X Unity)

    # Low side guide lips on the 4 short apron entries
    for sy in (-0.56, 0.56):
        for sx in (-1.0, 1.0):
            add_box(bm_steel, (sx * 0.352, sy, SURFACE_Z + 0.048), (0.052, 0.36, 0.096))
    for sx in (-0.56, 0.56):
        for sy in (-1.0, 1.0):
            add_box(bm_steel, (sx, sy * 0.352, SURFACE_Z + 0.048), (0.36, 0.052, 0.096))

    # 4 heavy corner structural columns from Z=0.05 up to Z=1.24 (framing the 4 port arches cleanly!)
    for sx in (-1.0, 1.0):
        for sy in (-1.0, 1.0):
            cx, cy = sx * 0.42, sy * 0.42
            add_box(bm_steel, (cx, cy, 0.64), (0.11, 0.11, 1.18))
            # Lower diagonal knee gusset
            add_box(bm_steel, (cx, cy, 0.52), (0.14, 0.14, 0.06))
    # Lower perimeter tie rails & diagonal cross braces
    for sy in (-0.42, 0.42):
        add_box(bm_steel, (0.0, sy, 0.16), (0.78, 0.046, 0.048))
        add_brace_beam(bm_steel, (-0.39, sy, 0.17), (0.39, sy, 0.50), 0.026, 0.026)
    for sx in (-0.42, 0.42):
        add_box(bm_steel, (sx, 0.0, 0.16), (0.046, 0.78, 0.048))
        add_brace_beam(bm_steel, (sx, -0.39, 0.17), (sx, 0.39, 0.50), 0.026, 0.026)

    # Top open-windowed roof frame ring (Z = 1.18 .. 1.28, open center 0.48x0.48 for armored glass inspection window)
    add_box(bm_steel, (0.0, 0.35, 1.23), (0.94, 0.24, 0.10))
    add_box(bm_steel, (0.0, -0.35, 1.23), (0.94, 0.24, 0.10))
    add_box(bm_steel, (0.35, 0.0, 1.23), (0.24, 0.48, 0.10))
    add_box(bm_steel, (-0.35, 0.0, 1.23), (0.24, 0.48, 0.10))

    bake_objs.append(create_mesh_obj("Splitter_SteelFrame", bm_steel, mat_steel, smooth=False, bevel_width=0.004))

    # 2. Nautical Teal Industrial Sorter Hood Panels & Side Filter Badge Housings
    bm_hull = bmesh.new()
    # Upper header panels above all 4 conveyor portals (Z = 1.17 .. 1.32)
    for sy in (-0.43, 0.43):
        add_box(bm_hull, (0.0, sy, 1.24), (0.72, 0.07, 0.16))
    for sx in (-0.43, 0.43):
        add_box(bm_hull, (sx, 0.0, 1.24), (0.07, 0.72, 0.16))
    # Raised angled roof bevel crown around glass inspection window
    for sy in (-0.31, 0.31):
        add_box(bm_hull, (0.0, sy, 1.31), (0.82, 0.14, 0.055))
    for sx in (-0.31, 0.31):
        add_box(bm_hull, (sx, 0.0, 1.31), (0.14, 0.48, 0.055))
    # Compact side pneumatic filter controller boxes on left (+X) & right (-X) upper headers
    for sx in (-1.0, 1.0):
        add_box(bm_hull, (sx * 0.50, 0.0, 1.22), (0.09, 0.34, 0.18))
    bake_objs.append(create_mesh_obj("Splitter_HullHood", bm_hull, mat_hull, smooth=False, bevel_width=0.004))

    # 3. Cast-Iron Footplates, 4-Port Bolted Flanges, Actuator Cylinder & Bolts
    bm_iron = bmesh.new()
    for sx in (-1.0, 1.0):
        for sy in (-1.0, 1.0):
            cx, cy = sx * 0.42, sy * 0.42
            add_box(bm_iron, (cx, cy, 0.048), (0.16, 0.16, 0.024))
            for bx in (-0.05, 0.05):
                for by in (-0.05, 0.05):
                    add_bolt(bm_iron, (cx + bx, cy + by, 0.065), radius=0.011, height=0.012)
            # Corner bolts on upper hood
            add_bolt(bm_iron, (cx, cy, 1.305), radius=0.015, height=0.014)

    # Bolted portal arch collars around all 4 conveyor openings (leaving Z=0.65..1.17 completely clear!)
    for sy in (-0.465, 0.465):
        sgn = 1.0 if sy > 0 else -1.0
        add_box(bm_iron, (0.0, sy, 1.18), (0.76, 0.04, 0.055))
        for bx in (-0.32, -0.11, 0.11, 0.32):
            add_bolt(bm_iron, (bx, sy + sgn * 0.026, 1.18), radius=0.012, height=0.012, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    for sx in (-0.465, 0.465):
        sgn = 1.0 if sx > 0 else -1.0
        add_box(bm_iron, (sx, 0.0, 1.18), (0.04, 0.76, 0.055))
        for by in (-0.32, -0.11, 0.11, 0.32):
            add_bolt(bm_iron, (sx + sgn * 0.026, by, 1.18), radius=0.012, height=0.012, rot_euler=(0.0, math.pi * 0.5, 0.0))

    # Top-mounted pneumatic rotary actuator turret (sits at rear roof edge Y=+0.34 so inspection window stays clear!)
    add_cyl(bm_iron, (0.0, 0.34, 1.41), 0.095, 0.088, 0.16, segs=16)
    add_box(bm_iron, (0.0, 0.34, 1.50), (0.14, 0.14, 0.03))
    # Status beacon base
    add_cyl(bm_iron, (-0.30, -0.30, 1.36), 0.036, 0.040, 0.045, segs=12)
    # Protective window frame bars over glass
    add_box(bm_iron, (0.0, 0.0, 1.325), (0.50, 0.022, 0.016))
    add_box(bm_iron, (0.0, 0.0, 1.325), (0.022, 0.50, 0.016))
    bake_objs.append(create_mesh_obj("Splitter_CastIron", bm_iron, mat_iron, smooth=False, bevel_width=0.004))

    # 4. Brass Pneumatic Manifold Pipes & Filter Selector Dial Bezels
    bm_brass = bmesh.new()
    for sx in (-1.0, 1.0):
        add_cyl(bm_brass, (sx * 0.14, 0.34, 1.38), 0.014, 0.014, 0.24, segs=10, rot_euler=(0.0, math.pi * 0.5, 0.0))
        add_cyl(bm_brass, (sx * 0.26, 0.20, 1.36), 0.014, 0.014, 0.30, segs=10, rot_euler=(math.pi * 0.5, 0.0, 0.0))
        # Filter LED bezel rings on Left (+X) & Right (-X) boxes
        add_cyl(bm_brass, (sx * 0.552, 0.0, 1.22), 0.034, 0.034, 0.018, segs=14, rot_euler=(0.0, math.pi * 0.5, 0.0))
    bake_objs.append(create_mesh_obj("Splitter_BrassPneumatics", bm_brass, mat_brass, smooth=True))

    # 5. Raft Driftwood Deck Pads
    bm_wood = bmesh.new()
    for sx in (-1.0, 1.0):
        for sy in (-1.0, 1.0):
            add_box(bm_wood, (sx * 0.42, sy * 0.42, 0.018), (0.21, 0.21, 0.036))
    bake_objs.append(create_mesh_obj("Splitter_WoodPads", bm_wood, mat_wood, smooth=False, bevel_width=0.005))

    # 6. Hazard Yellow Chute Warning Strips (front/left/right outlet identification)
    bm_haz = bmesh.new()
    for sx in (-1.0, 1.0):
        add_box(bm_haz, (sx * 0.485, 0.0, 1.12), (0.016, 0.62, 0.052))
    add_box(bm_haz, (0.0, -0.485, 1.12), (0.62, 0.016, 0.052))
    bake_objs.append(create_mesh_obj("Splitter_HazardTrim", bm_haz, mat_hazard, smooth=False, bevel_width=0.002))

    # 7. Side Discharge Steel Rollers (left & right chutes) + End Rollers
    bm_rol = bmesh.new()
    for sx in (-1.0, 1.0):
        for k in range(3):
            rx = sx * (0.38 + k * 0.155)
            add_cyl(bm_rol, (rx, 0.0, SURFACE_Z - 0.028), 0.028, 0.028, INNER_W - 0.04, segs=14, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    for ry in (-0.70, 0.70):
        add_cyl(bm_rol, (0.0, ry, SURFACE_Z - 0.036), 0.036, 0.036, INNER_W - 0.02, segs=14, rot_euler=(0.0, math.pi * 0.5, 0.0))
    bake_objs.append(create_mesh_obj("Splitter_Rollers", bm_rol, mat_roller, smooth=True))

    # 8. Animated Mechanical Diverter Gate Arm (separate object pivoted at (0, 0, 0.72)!)
    bm_gate = bmesh.new()
    # Central vertical pivot shaft
    add_cyl(bm_gate, (0.0, 0.0, 0.84), 0.024, 0.024, 0.36, segs=12)
    # Deflector paddle vane extending along -Y (forward) with beveled tip
    add_box(bm_gate, (0.0, -0.14, 0.78), (0.028, 0.30, 0.18))
    add_box(bm_gate, (0.0, -0.28, 0.78), (0.038, 0.032, 0.19))
    bake_objs.append(create_mesh_obj("Splitter_DiverterArm", bm_gate, mat_hazard, smooth=False, bevel_width=0.003))

    # 9. Unbaked Dynamic Parts: Central Conveyor Belt Track, Glass Inspection Window & 3 Status LEDs
    bm_track = bmesh.new()
    uv_layer = bm_track.loops.layers.uv.new("UVMap")
    hw = BELT_W * 0.5
    segs = 8
    pl = pr = None
    for i in range(segs + 1):
        t = i / float(segs)
        y = 0.70 - 1.40 * t
        vl = bm_track.verts.new((-hw, y, SURFACE_Z))
        vr = bm_track.verts.new((hw, y, SURFACE_Z))
        if pl is not None:
            f = bm_track.faces.new((pl, pr, vr, vl))
            v0 = ((i - 1) / float(segs)) * 2.8
            v1 = t * 2.8
            for loop, uv in zip(f.loops, [(0.0, v0), (1.0, v0), (1.0, v1), (0.0, v1)]):
                loop[uv_layer].uv = uv
        pl, pr = vl, vr
    create_mesh_obj("Belt_Track", bm_track, mat_belt, smooth=False, auto_box_uv=False)

    bm_glass = bmesh.new()
    add_box(bm_glass, (0.0, 0.0, 1.30), (0.48, 0.48, 0.016))
    create_mesh_obj("Splitter_GlassWindow", bm_glass, mat_glass, smooth=False)

    bm_led = bmesh.new()
    add_cyl(bm_led, (-0.30, -0.30, 1.405), 0.026, 0.022, 0.055, segs=12)
    create_mesh_obj("Splitter_StatusLed", bm_led, mat_led_main, smooth=True)

    # Left (+X Blender = -X Unity) and Right (-X Blender = +X Unity) Filter Indicator LEDs
    bm_ll = bmesh.new()
    add_cyl(bm_ll, (0.562, 0.0, 1.22), 0.024, 0.022, 0.016, segs=12, rot_euler=(0.0, math.pi * 0.5, 0.0))
    create_mesh_obj("Splitter_LeftLed", bm_ll, mat_led_left, smooth=True)

    bm_rl = bmesh.new()
    add_cyl(bm_rl, (-0.562, 0.0, 1.22), 0.024, 0.022, 0.016, segs=12, rot_euler=(0.0, math.pi * 0.5, 0.0))
    create_mesh_obj("Splitter_RightLed", bm_rl, mat_led_right, smooth=True)

    # Bake 4-channel PBR atlas
    bake_atlas_maps(bake_objs, source_bake_mats)

    blend_path = os.path.join(OUT_DIR, "conveyor_splitter.blend")
    obj_path = os.path.join(OUT_DIR, "conveyor_splitter.obj")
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

    total_tris = sum(sum(max(0, len(p.vertices) - 2) for p in o.data.polygons) for o in bpy.context.scene.objects if o.type == 'MESH')
    print(f"[ConveyorSplitter] Exported {obj_path} (tris={total_tris})")

    for lname, lloc, lrot, energy, lcol in [
        ("KeySun", (4.5, -5.5, 6.0), (math.radians(48), 0.0, math.radians(38)), 3.6, (1.0, 0.96, 0.88)),
        ("FillSun", (-5.0, -3.0, 4.0), (math.radians(55), 0.0, math.radians(-55)), 1.5, (0.76, 0.88, 1.0)),
        ("RimSun", (0.0, 6.0, 4.5), (math.radians(130), 0.0, 0.0), 1.4, (0.95, 0.90, 0.85)),
    ]:
        ldata = bpy.data.lights.new(lname, type='SUN')
        ldata.energy = energy
        ldata.color = lcol
        lobj = bpy.data.objects.new(lname, ldata)
        bpy.context.collection.objects.link(lobj)
        lobj.location = Vector(lloc)
        lobj.rotation_euler = Euler(lrot, 'XYZ')

    render_preview((2.15, -2.55, 1.95), (0.0, 0.0, 0.72), os.path.join(OUT_DIR, "preview_hero.png"))
    print("[ConveyorSplitter] Rendered preview_hero.png")


if __name__ == "__main__":
    build_conveyor_splitter()
