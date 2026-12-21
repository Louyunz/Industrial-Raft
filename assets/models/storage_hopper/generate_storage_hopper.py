import bpy
import bmesh
import math
import os
import time
from mathutils import Vector, Matrix, Euler

OUT_DIR = r"C:\Users\77578\.gemini\antigravity\scratch\Industrial Raft\assets\models\storage_hopper"
os.makedirs(OUT_DIR, exist_ok=True)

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


def make_stylized_bake_mat(
    name,
    color,
    metallic=0.35,
    roughness=0.55,
    style="metal",
    bump_strength=0.25,
    edge_wear_strength=0.74,
    rust_amount=0.34,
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
    noise_macro.inputs["Scale"].default_value = 3.5
    noise_macro.inputs["Detail"].default_value = 6.0
    noise_macro.inputs["Roughness"].default_value = 0.62
    nt.links.new(geom.outputs["Position"], noise_macro.inputs["Vector"])

    noise_mid = nt.nodes.new("ShaderNodeTexNoise")
    noise_mid.inputs["Scale"].default_value = 11.0
    noise_mid.inputs["Detail"].default_value = 7.0
    noise_mid.inputs["Roughness"].default_value = 0.65
    nt.links.new(geom.outputs["Position"], noise_mid.inputs["Vector"])

    noise_fine = nt.nodes.new("ShaderNodeTexNoise")
    noise_fine.inputs["Scale"].default_value = 28.0
    noise_fine.inputs["Detail"].default_value = 6.0
    noise_fine.inputs["Roughness"].default_value = 0.68
    nt.links.new(geom.outputs["Position"], noise_fine.inputs["Vector"])

    map_drip = nt.nodes.new("ShaderNodeMapping")
    map_drip.inputs["Scale"].default_value = (10.0, 10.0, 2.2)
    nt.links.new(geom.outputs["Position"], map_drip.inputs["Vector"])
    noise_drip = nt.nodes.new("ShaderNodeTexNoise")
    noise_drip.inputs["Scale"].default_value = 2.0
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
        mul_freq.inputs[1].default_value = 7.0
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
    else:
        mix_base = nt.nodes.new("ShaderNodeMix")
        mix_base.data_type = 'RGBA'
        mix_base.inputs["A"].default_value = (col_lin[0] * 0.74, col_lin[1] * 0.76, col_lin[2] * 0.78, 1.0)
        mix_base.inputs["B"].default_value = (min(1.0, col_lin[0] * 1.20), min(1.0, col_lin[1] * 1.18), min(1.0, col_lin[2] * 1.16), 1.0)
        nt.links.new(noise_macro.outputs["Fac"], mix_base.inputs["Factor"])
        base_col_socket = mix_base.outputs["Result"]

    z_grad = nt.nodes.new("ShaderNodeMapRange")
    z_grad.inputs["From Min"].default_value = -0.18
    z_grad.inputs["From Max"].default_value = 0.62
    z_grad.clamp = True
    nt.links.new(sep_pos.outputs["Z"], z_grad.inputs["Value"])

    inv_z = nt.nodes.new("ShaderNodeMath")
    inv_z.operation = 'SUBTRACT'
    inv_z.inputs[0].default_value = 1.0
    nt.links.new(z_grad.outputs["Result"], inv_z.inputs[1])

    bot_grime = nt.nodes.new("ShaderNodeMath")
    bot_grime.operation = 'MULTIPLY'
    bot_grime.inputs[1].default_value = 0.26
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
    mix_rust.inputs["B"].default_value = srgb_rgba((0.38, 0.17, 0.07))
    nt.links.new(rust_mask.outputs["Value"], mix_rust.inputs["Factor"])
    nt.links.new(mix_z_dark.outputs["Result"], mix_rust.inputs["A"])

    bevel_node = nt.nodes.new("ShaderNodeBevel")
    bevel_node.samples = 4
    bevel_node.inputs["Radius"].default_value = 0.016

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

    bare_col = srgb_rgba((0.68, 0.71, 0.75))
    mix_edge = nt.nodes.new("ShaderNodeMix")
    mix_edge.data_type = 'RGBA'
    mix_edge.inputs["B"].default_value = bare_col
    nt.links.new(edge_mask.outputs["Value"], mix_edge.inputs["Factor"])
    nt.links.new(mix_rust.outputs["Result"], mix_edge.inputs["A"])

    ao_node = nt.nodes.new("ShaderNodeAmbientOcclusion")
    ao_node.samples = 16
    ao_node.only_local = ao_only_local
    ao_node.inputs["Distance"].default_value = 0.32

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
    final_metallic.inputs["B"].default_value = 0.86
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
    final_roughness.inputs["B"].default_value = 0.28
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
    bump_node.inputs["Distance"].default_value = 0.006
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


def add_bolt(bm, center, radius=0.015, height=0.014, rot_euler=(0, 0, 0)):
    add_cyl(bm, center, radius, radius * 0.92, height, segs=6, rot_euler=rot_euler)


def add_tapered_panel(bm, y_back, y_front, x_b0, x_b1, z_b0, z_b1, x_f0, x_f1, z_f0, z_f1):
    v0 = bm.verts.new((x_b0, y_back, z_b0))
    v1 = bm.verts.new((x_b1, y_back, z_b0))
    v2 = bm.verts.new((x_b1, y_back, z_b1))
    v3 = bm.verts.new((x_b0, y_back, z_b1))

    v4 = bm.verts.new((x_f0, y_front, z_f0))
    v5 = bm.verts.new((x_f1, y_front, z_f0))
    v6 = bm.verts.new((x_f1, y_front, z_f1))
    v7 = bm.verts.new((x_f0, y_front, z_f1))

    bm.faces.new((v0, v1, v2, v3))
    bm.faces.new((v7, v6, v5, v4))
    bm.faces.new((v0, v4, v5, v1))
    bm.faces.new((v2, v6, v7, v3))
    bm.faces.new((v0, v3, v7, v4))
    bm.faces.new((v1, v5, v6, v2))


def bake_atlas_maps(bake_objs, source_mats):
    t0 = time.time()
    print(f"[StorageHopper] Smart-UV packing {len(bake_objs)} parts into {BAKE_RES}x{BAKE_RES} atlas...")

    bpy.ops.object.select_all(action='DESELECT')
    for o in bake_objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = bake_objs[0]

    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(
        angle_limit=math.radians(66.0),
        island_margin=0.010,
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
    albedo_path = os.path.join(OUT_DIR, "storage_hopper_albedo.png")
    img_alb.filepath_raw = albedo_path
    img_alb.file_format = 'PNG'
    img_alb.save()

    img_met = _bake_emit("OUT_METALLIC", "Result", "Bake_Metallic", is_data=True)
    img_rough = _bake_emit("OUT_ROUGHNESS", "Result", "Bake_Roughness", is_data=True)

    img_ao = _bake_emit("OUT_AO", "Value", "Bake_AO", is_data=True)
    ao_path = os.path.join(OUT_DIR, "storage_hopper_ao.png")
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
    metgloss_path = os.path.join(OUT_DIR, "storage_hopper_metgloss.png")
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
    normal_path = os.path.join(OUT_DIR, "storage_hopper_normal.png")
    img_nrm.filepath_raw = normal_path
    img_nrm.file_format = 'PNG'
    img_nrm.save()

    mat_baked = bpy.data.materials.new(name="Mat_HopperBaked")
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

    print(f"[StorageHopper] Baked 4 PBR maps in {time.time() - t0:.1f}s")
    return mat_baked


def render_preview(cam_loc, target_loc, out_path):
    scene = bpy.context.scene
    scene.render.engine = 'CYCLES'
    scene.cycles.device = 'CPU'
    scene.cycles.samples = 32
    scene.render.resolution_x = 960
    scene.render.resolution_y = 720
    scene.render.film_transparent = False

    world = bpy.data.worlds.new("PreviewWorld")
    scene.world = world
    world.use_nodes = True
    bg = world.node_tree.nodes.get("Background")
    if bg:
        bg.inputs[0].default_value = (0.08, 0.11, 0.15, 1.0)
        bg.inputs[1].default_value = 0.7

    cam_data = bpy.data.cameras.new("PreviewCam")
    cam_data.lens = 48
    cam_obj = bpy.data.objects.new("PreviewCam", cam_data)
    bpy.context.collection.objects.link(cam_obj)
    cam_obj.location = Vector(cam_loc)
    direction = Vector(target_loc) - cam_obj.location
    cam_obj.rotation_euler = direction.to_track_quat('-Z', 'Y').to_euler()
    scene.camera = cam_obj

    scene.render.filepath = out_path
    bpy.ops.render.render(write_still=True)


def build_storage_hopper():
    clear_scene()

    # Exact Industrial Raft Conveyor Belt Standard Cross-Section:
    #   Conveyor inner width = 0.64m (±0.32m), outer frame = 0.76m (±0.38m)
    #   Conveyor belt surface = Z = 0.00m (mounted at Y = 0.65m on Large/Medium chests!)
    #   Conveyor trough bottom = Z = -0.105m, side rail top = Z = +0.095m
    # Coordinate convention (OBJ export: forward_axis='NEGATIVE_Z', up_axis='Y'):
    #   Blender Y =  0.00 -> Chest side wall mount plane (Unity Z =  0.00)
    #   Blender Y >  0.00 -> Inside chest seating collar (Unity Z <  0.00)
    #   Blender Y = -0.58 -> Outer conveyor port mouth   (Unity Z = +0.58)
    #   Blender Z =  0.00 -> Conveyor belt surface level (Unity Y =  0.00)

    mat_steel = make_stylized_bake_mat("Src_Steel", (0.28, 0.31, 0.35), metallic=0.68, roughness=0.44, rust_amount=0.34)
    mat_hull = make_stylized_bake_mat("Src_HullTeal", (0.16, 0.44, 0.48), metallic=0.34, roughness=0.50, rust_amount=0.26)
    mat_iron = make_stylized_bake_mat("Src_CastIron", (0.15, 0.16, 0.18), metallic=0.72, roughness=0.52, rust_amount=0.40)
    mat_brass = make_stylized_bake_mat("Src_Brass", (0.76, 0.56, 0.22), metallic=0.86, roughness=0.34, rust_amount=0.14)
    mat_hazard = make_stylized_bake_mat("Src_Hazard", (0.86, 0.62, 0.12), metallic=0.22, roughness=0.50, style="hazard", rust_amount=0.20)
    mat_roller = make_stylized_bake_mat("Src_Roller", (0.58, 0.62, 0.66), metallic=0.86, roughness=0.28, rust_amount=0.08)

    source_bake_mats = [mat_steel, mat_hull, mat_iron, mat_brass, mat_hazard, mat_roller]
    bake_objs = []

    mat_glass = make_simple_mat("Mat_GlassWindow", (0.58, 0.84, 0.90), metallic=0.05, roughness=0.12, alpha=0.34)
    mat_led_mode = make_simple_mat("Mat_ModeLed", (0.16, 0.96, 0.58), metallic=0.05, roughness=0.20, emission=(0.16, 0.96, 0.58), emission_strength=2.8)
    mat_led_filter = make_simple_mat("Mat_FilterLed", (0.24, 0.30, 0.34), metallic=0.05, roughness=0.20, emission=(0.18, 0.84, 1.0), emission_strength=0.4)

    # 1. Heavy Cast-Iron Chest-Side Bolted Flange (0.88m wide x 0.62m tall) & Front Conveyor Portal Collar (0.80m wide!)
    bm_iron = bmesh.new()
    # Recessed throat collar extending slightly into chest (y = +0.04 .. -0.02) so zero air gap on beveled chests
    add_box(bm_iron, (0.0, 0.010, 0.16), (0.76, 0.060, 0.50))
    # Main bolted flange plate flush against chest side (y = 0.00 .. -0.044, x = ±0.44, z = -0.14 .. +0.48)
    add_box(bm_iron, (0.0, -0.022, 0.17), (0.88, 0.044, 0.62))
    # 10 perimeter hex mounting bolts
    for bx in (-0.39, -0.195, 0.0, 0.195, 0.39):
        for bz in (-0.095, 0.435):
            add_bolt(bm_iron, (bx, -0.050, bz), radius=0.018, height=0.018, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    for bz in (0.08, 0.26):
        for bx in (-0.39, 0.39):
            add_bolt(bm_iron, (bx, -0.050, bz), radius=0.018, height=0.018, rot_euler=(math.pi * 0.5, 0.0, 0.0))

    # Front outer conveyor-interface portal collar at y = -0.575 (outer width 0.80m, inner clear width 0.66m, clear height Z=0..+0.36m!)
    add_box(bm_iron, (0.0, -0.575, 0.390), (0.80, 0.050, 0.060))       # Top lintel (Z = 0.36..0.42)
    add_box(bm_iron, (0.0, -0.575, -0.080), (0.80, 0.050, 0.060))      # Bottom sill (Z = -0.11..-0.05, aligns with belt trough bottom!)
    add_box(bm_iron, (-0.365, -0.575, 0.155), (0.070, 0.050, 0.410))   # Right jamb (inner edge at -0.33)
    add_box(bm_iron, (0.365, -0.575, 0.155), (0.070, 0.050, 0.410))    # Left jamb  (inner edge at +0.33)
    for bx in (-0.365, 0.365):
        for bz in (-0.080, 0.390):
            add_bolt(bm_iron, (bx, -0.605, bz), radius=0.015, height=0.014, rot_euler=(math.pi * 0.5, 0.0, 0.0))

    # Rear dark interior chest bulkhead plate (closes off chest interior cleanly behind the chute)
    add_box(bm_iron, (0.0, -0.040, 0.16), (0.68, 0.016, 0.42))
    # Lower heavy support gusset brackets under chute bed back to flange
    for sx in (-0.28, 0.28):
        add_tapered_panel(bm_iron, -0.040, -0.44, sx - 0.025, sx + 0.025, -0.145, -0.080, sx - 0.022, sx + 0.022, -0.115, -0.075)

    bake_objs.append(create_mesh_obj("Hopper_CastIron", bm_iron, mat_iron, smooth=False, bevel_width=0.004))

    # 2. Tapered Heavy Steel Chute Body (matches 0.76m conveyor frame & 0.64m inner track!)
    bm_steel = bmesh.new()
    # Bottom structural steel floor pan (y = -0.04 .. -0.56, Z = -0.11 .. -0.045, roller tops sit at Z = 0.00!)
    add_tapered_panel(bm_steel, -0.040, -0.555, -0.405, 0.405, -0.115, -0.045, -0.375, 0.375, -0.108, -0.045)
    # Left & Right tapered steel side walls (inner clearance >= 0.66m all the way!)
    add_tapered_panel(bm_steel, -0.040, -0.555, 0.345, 0.405, -0.105, 0.435, 0.330, 0.380, -0.100, 0.385)
    add_tapered_panel(bm_steel, -0.040, -0.555, -0.405, -0.345, -0.105, 0.435, -0.380, -0.330, -0.100, 0.385)
    # Mid structural reinforcement rib ring
    add_box(bm_steel, (0.0, -0.30, -0.112), (0.78, 0.045, 0.036))
    for sx in (-1.0, 1.0):
        add_box(bm_steel, (sx * 0.395, -0.30, 0.16), (0.032, 0.048, 0.44))
    # Rear upper hood bridge (y = -0.04 .. -0.22)
    add_tapered_panel(bm_steel, -0.040, -0.220, -0.405, 0.405, 0.395, 0.455, -0.392, 0.392, 0.378, 0.432)
    # Front upper visor bridge (y = -0.47 .. -0.56)
    add_tapered_panel(bm_steel, -0.470, -0.555, -0.384, 0.384, 0.348, 0.396, -0.378, 0.378, 0.342, 0.390)
    # Top glass inspection window side rails (y = -0.22 .. -0.47)
    for sx in (-1.0, 1.0):
        x_b0 = 0.285 if sx > 0 else -0.392
        x_b1 = 0.392 if sx > 0 else -0.285
        x_f0 = 0.275 if sx > 0 else -0.384
        x_f1 = 0.384 if sx > 0 else -0.275
        add_tapered_panel(bm_steel, -0.220, -0.470, x_b0, x_b1, 0.378, 0.432, x_f0, x_f1, 0.348, 0.396)

    bake_objs.append(create_mesh_obj("Hopper_SteelBody", bm_steel, mat_steel, smooth=False, bevel_width=0.004))

    # 3. Nautical Teal Industrial Armor Cowl & Top Filter Control Box
    bm_hull = bmesh.new()
    for sx in (-1.0, 1.0):
        x0_b = 0.402 if sx > 0 else -0.438
        x1_b = 0.438 if sx > 0 else -0.402
        x0_f = 0.378 if sx > 0 else -0.410
        x1_f = 0.410 if sx > 0 else -0.378
        add_tapered_panel(bm_hull, -0.060, -0.50, x0_b, x1_b, -0.04, 0.35, x0_f, x1_f, -0.04, 0.31)
    # Top filter controller module (y = -0.06 .. -0.26, z = 0.435 .. 0.565)
    add_box(bm_hull, (0.0, -0.155, 0.500), (0.36, 0.20, 0.125))
    add_box(bm_hull, (0.0, -0.155, 0.572), (0.30, 0.16, 0.028))
    bake_objs.append(create_mesh_obj("Hopper_HullTeal", bm_hull, mat_hull, smooth=False, bevel_width=0.004))

    # 4. Brass Pneumatic Feed Pipes, Top Filter Bezel & Side Mode LED Bezels
    bm_brass = bmesh.new()
    for sx in (-1.0, 1.0):
        add_cyl(bm_brass, (sx * 0.25, -0.155, 0.51), 0.016, 0.016, 0.15, segs=12, rot_euler=(0.0, math.pi * 0.5, 0.0))
        add_cyl(bm_brass, (sx * 0.33, -0.155, 0.44), 0.016, 0.016, 0.15, segs=12)
        add_cyl(bm_brass, (sx * 0.405, -0.29, 0.345), 0.015, 0.015, 0.34, segs=12, rot_euler=(math.pi * 0.5 + 0.08, 0.0, 0.0))
        # Side LED bezel frame
        add_box(bm_brass, (sx * 0.422, -0.28, 0.16), (0.020, 0.24, 0.068))
    # Top filter LED bezel ring
    add_cyl(bm_brass, (0.0, -0.155, 0.594), 0.056, 0.060, 0.018, segs=16)
    bake_objs.append(create_mesh_obj("Hopper_Brass", bm_brass, mat_brass, smooth=True))

    # 5. Hazard Yellow-Black Warning Trim around Portal Mouth
    bm_haz = bmesh.new()
    add_box(bm_haz, (0.0, -0.578, 0.432), (0.72, 0.032, 0.032))
    for sx in (-1.0, 1.0):
        add_box(bm_haz, (sx * 0.404, -0.555, 0.155), (0.020, 0.050, 0.36))
    bake_objs.append(create_mesh_obj("Hopper_HazardTrim", bm_haz, mat_hazard, smooth=False, bevel_width=0.002))

    # 6. Stainless Internal Transfer Rollers (top surface right at Z = -0.004m, flush with belt Y = 0.00!)
    bm_rol = bmesh.new()
    for ry in (-0.12, -0.24, -0.36, -0.48):
        add_cyl(bm_rol, (0.0, ry, -0.030), 0.026, 0.026, 0.64, segs=14, rot_euler=(0.0, math.pi * 0.5, 0.0))
    bake_objs.append(create_mesh_obj("Hopper_Rollers", bm_rol, mat_roller, smooth=True))

    # 7. Animated Mechanical Direction Baffle Flap (pivoted near top of portal at y = -0.50, z = +0.345)
    bm_flap = bmesh.new()
    add_cyl(bm_flap, (0.0, -0.50, 0.345), 0.014, 0.014, 0.64, segs=12, rot_euler=(0.0, math.pi * 0.5, 0.0))
    add_box(bm_flap, (0.0, -0.50, 0.285), (0.60, 0.018, 0.115))
    bake_objs.append(create_mesh_obj("Hopper_GateFlap", bm_flap, mat_hazard, smooth=False, bevel_width=0.002))

    # 8. Unbaked Dynamic Parts: Armored Glass Inspection Window, Mode Indicator LEDs, Filter Status LED
    bm_glass = bmesh.new()
    add_tapered_panel(bm_glass, -0.215, -0.475, -0.290, 0.290, 0.392, 0.408, -0.280, 0.280, 0.362, 0.378)
    create_mesh_obj("Hopper_GlassWindow", bm_glass, mat_glass, smooth=False)

    bm_mode_led = bmesh.new()
    for sx in (-1.0, 1.0):
        add_box(bm_mode_led, (sx * 0.432, -0.28, 0.16), (0.016, 0.205, 0.042))
    add_box(bm_mode_led, (0.0, -0.262, 0.500), (0.22, 0.018, 0.040))
    create_mesh_obj("Hopper_ModeLed", bm_mode_led, mat_led_mode, smooth=False)

    bm_filter_led = bmesh.new()
    add_cyl(bm_filter_led, (0.0, -0.155, 0.605), 0.040, 0.036, 0.016, segs=16)
    create_mesh_obj("Hopper_FilterLed", bm_filter_led, mat_led_filter, smooth=True)

    bake_atlas_maps(bake_objs, source_bake_mats)

    blend_path = os.path.join(OUT_DIR, "storage_hopper.blend")
    obj_path = os.path.join(OUT_DIR, "storage_hopper.obj")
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
    print(f"[StorageHopper] Exported {obj_path} (tris={total_tris})")

    for lname, lloc, lrot, energy, lcol in [
        ("KeySun", (3.5, -4.5, 4.5), (math.radians(48), 0.0, math.radians(38)), 3.6, (1.0, 0.96, 0.88)),
        ("FillSun", (-4.0, -2.5, 3.0), (math.radians(55), 0.0, math.radians(-55)), 1.5, (0.76, 0.88, 1.0)),
        ("RimSun", (0.0, 5.0, 3.5), (math.radians(130), 0.0, 0.0), 1.4, (0.95, 0.90, 0.85)),
    ]:
        ldata = bpy.data.lights.new(lname, type='SUN')
        ldata.energy = energy
        ldata.color = lcol
        lobj = bpy.data.objects.new(lname, ldata)
        bpy.context.collection.objects.link(lobj)
        lobj.location = Vector(lloc)
        lobj.rotation_euler = Euler(lrot, 'XYZ')

    render_preview((1.25, -1.65, 1.05), (0.0, -0.28, 0.22), os.path.join(OUT_DIR, "preview_hero.png"))
    print("[StorageHopper] Rendered preview_hero.png")


if __name__ == "__main__":
    build_storage_hopper()
