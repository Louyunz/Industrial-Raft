import bpy
import bmesh
import math
import os
import sys
import time
from mathutils import Vector, Matrix, Euler

OUT_DIR = r"C:\Users\77578\.gemini\antigravity\scratch\Industrial Raft\assets\models\conveyor_belt"
os.makedirs(OUT_DIR, exist_ok=True)

# =============================================================================
# Industrial Raft Standardized Automated Conveyor Dimensions (meters, scale=1.0)
#   Raft 1 Foundation = 1.50m x 1.50m (X: -0.75..+0.75, Y: -0.75..+0.75)
#   Unified Conveyor Interface Standard (shared across ALL machines & belts):
#     - Conveyor Channel Inner Width : 0.64m
#     - Conveyor Flange Outer Width  : 0.76m
#     - Portal Clearance Height      : 0.52m
#     - Ground-Level Belt Surface Z  : 0.65m (Unity Y = 0.65m)
#
#   Coordinate System (VisualRoot = Identity in Unity):
#     Blender (bx, by, bz) -> Unity (-bx, bz, -by)
#     Flow Forward (+Z Unity) = -Y Blender (inlet at +Y=0.75, outlet at -Y=-0.75)
#     Player-Left  (-X Unity) = +X Blender
#     Player-Right (+X Unity) = -X Blender
# =============================================================================
TILE_SIZE = 1.50
HALF_TILE = 0.75
INNER_W = 0.64
OUTER_W = 0.76
BELT_W = 0.60
SURFACE_Z = 0.65
ROLLER_R = 0.044
BED_TOP_Z = SURFACE_Z - 0.012
BED_BOT_Z = SURFACE_Z - 0.115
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


def make_simple_mat(name, color, metallic=0.15, roughness=0.55, emission=None, emission_strength=0.0):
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


def make_belt_track_preview_mat(name="Mat_BeltTrack"):
    """Procedural ribbed chevron rubber material for Blender preview & icon render;
    at Unity runtime Mat_BeltTrack is bound to an animated UV-scrolling ribbed rubber shader."""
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

    # Chevron wave: fract(v * 2.5 - abs(u - 0.5) * 1.4)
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

    # Yellow center flow chevron accent
    center_mask = nt.nodes.new("ShaderNodeMapRange")
    center_mask.inputs["From Min"].default_value = 0.24
    center_mask.inputs["From Max"].default_value = 0.16
    center_mask.clamp = True
    nt.links.new(abs_u.outputs["Value"], center_mask.inputs["Value"])

    accent_mask = nt.nodes.new("ShaderNodeMath")
    accent_mask.operation = 'MULTIPLY'
    nt.links.new(rib.outputs["Result"], accent_mask.inputs[0])
    nt.links.new(center_mask.outputs["Result"], accent_mask.inputs[1])

    mix_rib = nt.nodes.new("ShaderNodeMix")
    mix_rib.data_type = 'RGBA'
    mix_rib.inputs["A"].default_value = srgb_rgba((0.10, 0.11, 0.12))
    mix_rib.inputs["B"].default_value = srgb_rgba((0.20, 0.22, 0.24))
    nt.links.new(rib.outputs["Result"], mix_rib.inputs["Factor"])

    mix_acc = nt.nodes.new("ShaderNodeMix")
    mix_acc.data_type = 'RGBA'
    mix_acc.inputs["B"].default_value = srgb_rgba((0.76, 0.56, 0.14))
    nt.links.new(accent_mask.outputs["Value"], mix_acc.inputs["Factor"])
    nt.links.new(mix_rib.outputs["Result"], mix_acc.inputs["A"])

    nt.links.new(mix_acc.outputs["Result"], bsdf.inputs["Base Color"])
    bsdf.inputs["Metallic"].default_value = 0.08
    bsdf.inputs["Roughness"].default_value = 0.74

    bump = nt.nodes.new("ShaderNodeBump")
    bump.inputs["Strength"].default_value = 0.35
    bump.inputs["Distance"].default_value = 0.01
    nt.links.new(rib.outputs["Result"], bump.inputs["Height"])
    nt.links.new(bump.outputs["Normal"], bsdf.inputs["Normal"])
    return mat


def make_stylized_bake_mat(
    name,
    color,
    metallic=0.35,
    roughness=0.55,
    style="metal",
    bump_strength=0.25,
    edge_wear_strength=0.72,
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
    noise_macro.inputs["Scale"].default_value = 3.2 if style != "wood" else 6.0
    noise_macro.inputs["Detail"].default_value = 6.0
    noise_macro.inputs["Roughness"].default_value = 0.62
    nt.links.new(geom.outputs["Position"], noise_macro.inputs["Vector"])

    noise_mid = nt.nodes.new("ShaderNodeTexNoise")
    noise_mid.inputs["Scale"].default_value = 11.0
    noise_mid.inputs["Detail"].default_value = 7.0
    noise_mid.inputs["Roughness"].default_value = 0.65
    nt.links.new(geom.outputs["Position"], noise_mid.inputs["Vector"])

    noise_fine = nt.nodes.new("ShaderNodeTexNoise")
    noise_fine.inputs["Scale"].default_value = 30.0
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
        add_yz = nt.nodes.new("ShaderNodeMath")
        add_yz.operation = 'ADD'
        nt.links.new(sep_pos.outputs["Y"], add_yz.inputs[0])
        nt.links.new(sep_pos.outputs["Z"], add_yz.inputs[1])

        mul_freq = nt.nodes.new("ShaderNodeMath")
        mul_freq.operation = 'MULTIPLY'
        mul_freq.inputs[1].default_value = 5.5
        nt.links.new(add_yz.outputs["Value"], mul_freq.inputs[0])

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

    # World-Z vertical gradient (deck Z=0 .. rail Z=0.80)
    z_grad = nt.nodes.new("ShaderNodeMapRange")
    z_grad.inputs["From Min"].default_value = 0.02
    z_grad.inputs["From Max"].default_value = 0.85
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

    # Rust & streaks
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

    # Bevel-normal curvature edge wear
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

    # Contact AO
    ao_node = nt.nodes.new("ShaderNodeAmbientOcclusion")
    ao_node.samples = 16
    ao_node.only_local = ao_only_local
    ao_node.inputs["Distance"].default_value = 0.35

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


def build_straight_belt_track(name, mat_belt):
    """Build straight conveyor rubber belt track with continuous arc-length V UVs:
       Inlet at +Y = +0.71, Outlet at -Y = -0.71 (wrapping around head/tail rollers).
       v increases from 0 at inlet (+Y) to 3.0 at outlet (-Y) so negative V-scroll moves forward!"""
    bm = bmesh.new()
    uv_layer = bm.loops.layers.uv.new("UVMap")
    hw = BELT_W * 0.5
    y_in = HALF_TILE - 0.042
    y_out = -HALF_TILE + 0.042
    z_top = SURFACE_Z
    z_bot = SURFACE_Z - ROLLER_R * 2.0 + 0.004

    # Top flat belt strip divided into 12 segments for crisp shading/UVs
    segs = 12
    prev_l = prev_r = None
    for i in range(segs + 1):
        t = i / float(segs)
        y = y_in + (y_out - y_in) * t
        v_coord = t * 3.0
        vl = bm.verts.new((-hw, y, z_top))
        vr = bm.verts.new((hw, y, z_top))
        if prev_l is not None:
            f = bm.faces.new((prev_l, prev_r, vr, vl))
            v0 = (i - 1) / float(segs) * 3.0
            uvs = [(0.0, v0), (1.0, v0), (1.0, v_coord), (0.0, v_coord)]
            for loop, uv in zip(f.loops, uvs):
                loop[uv_layer].uv = uv
        prev_l, prev_r = vl, vr

    # Wrap around outlet (-Y) and inlet (+Y) semicircles + underside return strip
    for end_y, start_ang, end_ang, base_v in [
        (y_out, 0.0, math.pi, 3.0),
        (y_in, math.pi, math.pi * 2.0, -0.35),
    ]:
        arc_segs = 8
        r_belt = ROLLER_R + 0.003
        cz = SURFACE_Z - r_belt
        pl = pr = None
        for k in range(arc_segs + 1):
            frac = k / float(arc_segs)
            ang = start_ang + (end_ang - start_ang) * frac
            py = end_y - math.sin(ang) * r_belt
            pz = cz + math.cos(ang) * r_belt
            vl = bm.verts.new((-hw, py, pz))
            vr = bm.verts.new((hw, py, pz))
            if pl is not None:
                f = bm.faces.new((pl, pr, vr, vl))
                va = base_v + ((k - 1) / float(arc_segs)) * 0.35
                vb = base_v + frac * 0.35
                for loop, uv in zip(f.loops, [(0.0, va), (1.0, va), (1.0, vb), (0.0, vb)]):
                    loop[uv_layer].uv = uv
            pl, pr = vl, vr

    # Underside return run
    ul0 = bm.verts.new((-hw, y_out, z_bot))
    ur0 = bm.verts.new((hw, y_out, z_bot))
    ul1 = bm.verts.new((-hw, y_in, z_bot))
    ur1 = bm.verts.new((hw, y_in, z_bot))
    f_bot = bm.faces.new((ul0, ur0, ur1, ul1))
    for loop, uv in zip(f_bot.loops, [(0.0, 0.0), (1.0, 0.0), (1.0, 3.0), (0.0, 3.0)]):
        loop[uv_layer].uv = uv

    return create_mesh_obj(name, bm, mat_belt, smooth=True, auto_box_uv=False)


def build_curved_belt_track(name, mat_belt, is_right_turn):
    """Build 90-deg curved rubber belt track with arc-length V UVs:
       - TurnLeft  (is_right_turn=False): inlet from +X (+0.75, 0) -> outlet to -Y (0, -0.75), center=(+0.75, -0.75), ang 90->180 deg
       - TurnRight (is_right_turn=True) : inlet from -X (-0.75, 0) -> outlet to -Y (0, -0.75), center=(-0.75, -0.75), ang 90->0 deg"""
    bm = bmesh.new()
    uv_layer = bm.loops.layers.uv.new("UVMap")
    cx = -HALF_TILE if is_right_turn else HALF_TILE
    cy = -HALF_TILE
    r_mid = HALF_TILE
    r_in = r_mid - BELT_W * 0.5
    r_out = r_mid + BELT_W * 0.5
    z_top = SURFACE_Z
    z_bot = SURFACE_Z - 0.022
    arc_len = (math.pi * 0.5) * r_mid
    v_total = arc_len / 0.50  # ~2.356 repeats matching straight belt linear speed!

    segs = 18
    ang0 = math.pi * 0.5
    ang1 = 0.0 if is_right_turn else math.pi

    top_in, top_out, bot_in, bot_out = [], [], [], []
    for i in range(segs + 1):
        t = i / float(segs)
        ang = ang0 + (ang1 - ang0) * t
        ca, sa = math.cos(ang), math.sin(ang)
        top_in.append(bm.verts.new((cx + r_in * ca, cy + r_in * sa, z_top)))
        top_out.append(bm.verts.new((cx + r_out * ca, cy + r_out * sa, z_top)))
        bot_in.append(bm.verts.new((cx + r_in * ca, cy + r_in * sa, z_bot)))
        bot_out.append(bm.verts.new((cx + r_out * ca, cy + r_out * sa, z_bot)))

    for i in range(segs):
        v0 = (i / float(segs)) * v_total
        v1 = ((i + 1) / float(segs)) * v_total
        if is_right_turn:
            # inner is on right (-X side), outer is on left (+X side)
            f_top = bm.faces.new((top_out[i], top_in[i], top_in[i + 1], top_out[i + 1]))
            uv_top = [(0.0, v0), (1.0, v0), (1.0, v1), (0.0, v1)]
            f_bot = bm.faces.new((bot_in[i], bot_out[i], bot_out[i + 1], bot_in[i + 1]))
            f_si = bm.faces.new((bot_in[i], top_in[i], top_in[i + 1], bot_in[i + 1]))
            f_so = bm.faces.new((top_out[i], bot_out[i], bot_out[i + 1], top_out[i + 1]))
        else:
            f_top = bm.faces.new((top_in[i], top_out[i], top_out[i + 1], top_in[i + 1]))
            uv_top = [(0.0, v0), (1.0, v0), (1.0, v1), (0.0, v1)]
            f_bot = bm.faces.new((bot_out[i], bot_in[i], bot_in[i + 1], bot_out[i + 1]))
            f_si = bm.faces.new((top_in[i], bot_in[i], bot_in[i + 1], top_in[i + 1]))
            f_so = bm.faces.new((bot_out[i], top_out[i], top_out[i + 1], bot_out[i + 1]))
        for loop, uv in zip(f_top.loops, uv_top):
            loop[uv_layer].uv = uv
        for f_side in (f_bot, f_si, f_so):
            for loop, uv in zip(f_side.loops, [(0.0, v0), (1.0, v0), (1.0, v1), (0.0, v1)]):
                loop[uv_layer].uv = uv

    return create_mesh_obj(name, bm, mat_belt, smooth=True, auto_box_uv=False)


def add_curved_rail(bm, cx, cy, r_inner, r_outer, z_bot, z_top, ang0, ang1, segs=18):
    """Add a solid curved side-frame rail / guardrail sweep."""
    p00, p01, p10, p11 = [], [], [], []
    for i in range(segs + 1):
        t = i / float(segs)
        ang = ang0 + (ang1 - ang0) * t
        ca, sa = math.cos(ang), math.sin(ang)
        p00.append(bm.verts.new((cx + r_inner * ca, cy + r_inner * sa, z_bot)))
        p01.append(bm.verts.new((cx + r_inner * ca, cy + r_inner * sa, z_top)))
        p10.append(bm.verts.new((cx + r_outer * ca, cy + r_outer * sa, z_bot)))
        p11.append(bm.verts.new((cx + r_outer * ca, cy + r_outer * sa, z_top)))

    ccw = ang1 > ang0
    for i in range(segs):
        if ccw:
            bm.faces.new((p01[i], p11[i], p11[i + 1], p01[i + 1]))  # top
            bm.faces.new((p10[i], p00[i], p00[i + 1], p10[i + 1]))  # bot
            bm.faces.new((p00[i], p01[i], p01[i + 1], p00[i + 1]))  # inner
            bm.faces.new((p11[i], p10[i], p10[i + 1], p11[i + 1]))  # outer
        else:
            bm.faces.new((p11[i], p01[i], p01[i + 1], p11[i + 1]))  # top
            bm.faces.new((p00[i], p10[i], p10[i + 1], p00[i + 1]))  # bot
            bm.faces.new((p01[i], p00[i], p00[i + 1], p01[i + 1]))  # inner
            bm.faces.new((p10[i], p11[i], p11[i + 1], p10[i + 1]))  # outer
    # End caps
    bm.faces.new((p00[0], p10[0], p11[0], p01[0]))
    bm.faces.new((p01[-1], p11[-1], p10[-1], p00[-1]))


def build_straight_variant(mats):
    """Build Straight 1.50m Automated Conveyor Belt (centered at 0,0,0)."""
    objs_baked = []
    objs_unbaked = []

    # 1. Weathered Steel Side Stringers, Guardrails & Bed Pan
    bm_steel = bmesh.new()
    # Under-belt slide pan
    add_box(bm_steel, (0.0, 0.0, SURFACE_Z - 0.068), (INNER_W + 0.02, TILE_SIZE - 0.14, 0.036))
    # Left & Right C-channel side stringers (full 1.50m span for zero-gap tiling!)
    for sx in (-1.0, 1.0):
        rx = sx * (INNER_W * 0.5 + 0.032)  # +-0.352 -> outer +-0.384 (~0.768m)
        # Main lower frame web
        add_box(bm_steel, (rx, 0.0, SURFACE_Z - 0.042), (0.060, TILE_SIZE, 0.120))
        # Upper flanged guide lip (keeps items visually cradled on belt)
        add_box(bm_steel, (sx * (INNER_W * 0.5 + 0.024), 0.0, SURFACE_Z + 0.056), (0.042, TILE_SIZE - 0.02, 0.072))
        # Top flare lip
        add_box(bm_steel, (sx * (INNER_W * 0.5 + 0.040), 0.0, SURFACE_Z + 0.098), (0.052, TILE_SIZE - 0.02, 0.018))
        # Raised side stiffener ribs along stringer
        for ry in (-0.54, 0.0, 0.54):
            add_box(bm_steel, (sx * 0.388, ry, SURFACE_Z - 0.040), (0.018, 0.055, 0.112))
            add_bolt(bm_steel, (sx * 0.400, ry, SURFACE_Z - 0.015), radius=0.011, height=0.010, rot_euler=(0.0, math.pi * 0.5, 0.0))
            add_bolt(bm_steel, (sx * 0.400, ry, SURFACE_Z - 0.068), radius=0.011, height=0.010, rot_euler=(0.0, math.pi * 0.5, 0.0))

    # Structural legs (4 corner posts from Z=0.048 up to Z=0.54)
    for ly in (-0.54, 0.54):
        for sx in (-1.0, 1.0):
            lx = sx * 0.335
            add_box(bm_steel, (lx, ly, 0.295), (0.068, 0.068, 0.495))
            # Gusset triangle bracket under stringer
            add_box(bm_steel, (lx, ly, 0.515), (0.088, 0.125, 0.060))
        # Transverse horizontal tie bar between left & right legs
        add_box(bm_steel, (0.0, ly, 0.165), (0.62, 0.044, 0.048))
        add_box(bm_steel, (0.0, ly, 0.485), (0.62, 0.044, 0.048))
        # Diagonal X-bracing between legs
        add_brace_beam(bm_steel, (-0.31, ly, 0.17), (0.31, ly, 0.48), 0.026, 0.026)
        add_brace_beam(bm_steel, (0.31, ly, 0.17), (-0.31, ly, 0.48), 0.026, 0.026)

    # Longitudinal lower tie rails
    for sx in (-1.0, 1.0):
        add_box(bm_steel, (sx * 0.335, 0.0, 0.165), (0.036, 1.04, 0.044))

    objs_baked.append(create_mesh_obj("Belt_FrameSteel", bm_steel, mats["steel"], smooth=False, bevel_width=0.004))

    # 2. Cast-Iron Anchor Footplates, Pillow-Block Bearings & End Coupling Flanges
    bm_iron = bmesh.new()
    for ly in (-0.54, 0.54):
        for sx in (-1.0, 1.0):
            lx = sx * 0.335
            # Heavy iron foot shoe sitting atop driftwood pad
            add_box(bm_iron, (lx, ly, 0.048), (0.135, 0.145, 0.024))
            for bx in (-0.042, 0.042):
                for by in (-0.046, 0.046):
                    add_bolt(bm_iron, (lx + bx, ly + by, 0.065), radius=0.011, height=0.012)
    # Bearing pillow blocks at head (-Y) and tail (+Y) rollers
    for ry in (-0.708, 0.708):
        for sx in (-1.0, 1.0):
            add_box(bm_iron, (sx * 0.378, ry, SURFACE_Z - ROLLER_R), (0.062, 0.072, 0.082))
            add_cyl(bm_iron, (sx * 0.412, ry, SURFACE_Z - ROLLER_R), 0.022, 0.022, 0.024, segs=12, rot_euler=(0.0, math.pi * 0.5, 0.0))
    # Compact side drive gearbox + ribbed motor housing mounted under right side (-X Blender = +X Unity)
    mx, my, mz = -0.35, -0.34, 0.39
    add_box(bm_iron, (mx - 0.04, my, mz), (0.14, 0.16, 0.15))  # Gearbox
    add_cyl(bm_iron, (mx - 0.04, my + 0.17, mz), 0.062, 0.062, 0.20, segs=16, rot_euler=(math.pi * 0.5, 0.0, 0.0))  # Motor barrel
    for k in range(6):
        fy = my + 0.095 + k * 0.028
        add_cyl(bm_iron, (mx - 0.04, fy, mz), 0.072, 0.072, 0.008, segs=16, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    # Belt drive guard cover connecting gearbox up to head roller
    add_box(bm_iron, (-0.415, -0.52, 0.50), (0.042, 0.42, 0.105), rot_euler=(math.radians(-26.0), 0.0, 0.0))
    # Status beacon socket on gearbox side
    add_cyl(bm_iron, (mx - 0.115, my, mz + 0.055), 0.026, 0.028, 0.024, segs=12, rot_euler=(0.0, math.pi * 0.5, 0.0))
    objs_baked.append(create_mesh_obj("Belt_CastIron", bm_iron, mats["iron"], smooth=False, bevel_width=0.004))

    # 3. Raft Driftwood Deck Cushion Pads (Z = 0.00 .. 0.036)
    bm_wood = bmesh.new()
    for ly in (-0.54, 0.54):
        for sx in (-1.0, 1.0):
            add_box(bm_wood, (sx * 0.335, ly, 0.018), (0.185, 0.195, 0.036))
    objs_baked.append(create_mesh_obj("Belt_WoodPads", bm_wood, mats["wood"], smooth=False, bevel_width=0.005))

    # 4. Nautical Teal Hull Accent Side Trim + Hazard Direction Chevron Plates
    bm_hull = bmesh.new()
    for sx in (-1.0, 1.0):
        # Recessed industrial teal panel band along each side stringer
        add_box(bm_hull, (sx * 0.382, 0.0, SURFACE_Z - 0.042), (0.010, 1.02, 0.068))
    objs_baked.append(create_mesh_obj("Belt_HullTrim", bm_hull, mats["hull"], smooth=False, bevel_width=0.003))

    bm_haz = bmesh.new()
    # Hazard yellow bumper stripes at inlet/outlet corners & directional chevron arrowheads on sides (pointing -Y)
    for sx in (-1.0, 1.0):
        # Forward-pointing chevron arrow on outer side rail (tip points toward -Y = Unity +Z)
        for ay in (-0.26, 0.26):
            add_box(bm_haz, (sx * 0.392, ay + 0.015, SURFACE_Z + 0.072), (0.014, 0.075, 0.018), rot_euler=(math.radians(-35.0), 0.0, 0.0))
            add_box(bm_haz, (sx * 0.392, ay + 0.015, SURFACE_Z + 0.036), (0.014, 0.075, 0.018), rot_euler=(math.radians(35.0), 0.0, 0.0))
        # End corner safety bumpers
        for ey in (-0.72, 0.72):
            add_box(bm_haz, (sx * 0.352, ey, SURFACE_Z + 0.056), (0.052, 0.055, 0.078))
    objs_baked.append(create_mesh_obj("Belt_HazardAccents", bm_haz, mats["hazard"], smooth=False, bevel_width=0.003))

    # 5. Head & Tail Drive Rollers (separate objects so Unity rotates them smoothly around their pivots!)
    for rname, ry in [("Belt_RollerFront", -0.708), ("Belt_RollerRear", 0.708)]:
        bm_r = bmesh.new()
        add_cyl(bm_r, (0.0, ry, SURFACE_Z - ROLLER_R), ROLLER_R, ROLLER_R, INNER_W + 0.04, segs=18, rot_euler=(0.0, math.pi * 0.5, 0.0))
        # End axle shaft stubs + grooved traction collars
        for cx in (-0.26, 0.0, 0.26):
            add_cyl(bm_r, (cx, ry, SURFACE_Z - ROLLER_R), ROLLER_R + 0.003, ROLLER_R + 0.003, 0.030, segs=18, rot_euler=(0.0, math.pi * 0.5, 0.0))
        objs_baked.append(create_mesh_obj(rname, bm_r, mats["roller"], smooth=True))

    # 6. Support Idler Rollers (visible underneath along return span)
    bm_idlers = bmesh.new()
    for ry in (-0.42, -0.14, 0.14, 0.42):
        add_cyl(bm_idlers, (0.0, ry, SURFACE_Z - 0.105), 0.024, 0.024, INNER_W, segs=12, rot_euler=(0.0, math.pi * 0.5, 0.0))
    objs_baked.append(create_mesh_obj("Belt_UnderIdlers", bm_idlers, mats["roller"], smooth=True))

    # 7. Unbaked dynamic parts: UV-scrollable Rubber Belt Track + Emissive Status LED
    objs_unbaked.append(build_straight_belt_track("Belt_Track", mats["belt_track"]))

    bm_led = bmesh.new()
    add_cyl(bm_led, (mx - 0.130, my, mz + 0.055), 0.019, 0.017, 0.018, segs=12, rot_euler=(0.0, math.pi * 0.5, 0.0))
    objs_unbaked.append(create_mesh_obj("Belt_StatusLed", bm_led, mats["led"], smooth=True))

    return objs_baked, objs_unbaked


def build_turn_variant(mats, is_right_turn):
    """Build 90-degree Curved Conveyor Belt (TurnLeft or TurnRight)."""
    prefix = "TurnR" if is_right_turn else "TurnL"
    cx = -HALF_TILE if is_right_turn else HALF_TILE
    cy = -HALF_TILE
    ang0 = math.pi * 0.5
    ang1 = 0.0 if is_right_turn else math.pi

    r_in_edge = HALF_TILE - INNER_W * 0.5   # 0.43m
    r_out_edge = HALF_TILE + INNER_W * 0.5  # 1.07m

    objs_baked = []
    objs_unbaked = []

    # 1. Curved Weathered Steel Side Frames, Guardrails, Bed Pan & Support Legs
    bm_steel = bmesh.new()
    # Curved under-bed support pan
    add_curved_rail(bm_steel, cx, cy, r_in_edge - 0.01, r_out_edge + 0.01, SURFACE_Z - 0.095, SURFACE_Z - 0.024, ang0, ang1, segs=16)
    # Inner & outer C-channel side frames + upper containment guardrails
    add_curved_rail(bm_steel, cx, cy, r_in_edge - 0.062, r_in_edge - 0.002, SURFACE_Z - 0.102, SURFACE_Z + 0.018, ang0, ang1, segs=18)
    add_curved_rail(bm_steel, cx, cy, r_in_edge - 0.048, r_in_edge - 0.006, SURFACE_Z + 0.018, SURFACE_Z + 0.094, ang0, ang1, segs=18)
    add_curved_rail(bm_steel, cx, cy, r_out_edge + 0.002, r_out_edge + 0.062, SURFACE_Z - 0.102, SURFACE_Z + 0.018, ang0, ang1, segs=18)
    add_curved_rail(bm_steel, cx, cy, r_out_edge + 0.006, r_out_edge + 0.048, SURFACE_Z + 0.018, SURFACE_Z + 0.094, ang0, ang1, segs=18)

    # 4 support legs positioned cleanly along arc (at 20% and 80% of turn, inner & outer)
    leg_pts = []
    for t in (0.18, 0.82):
        ang = ang0 + (ang1 - ang0) * t
        ca, sa = math.cos(ang), math.sin(ang)
        p_in = (cx + (r_in_edge - 0.032) * ca, cy + (r_in_edge - 0.032) * sa)
        p_out = (cx + (r_out_edge + 0.032) * ca, cy + (r_out_edge + 0.032) * sa)
        leg_pts.append((p_in, p_out, ang))
        for lx, ly in (p_in, p_out):
            add_box(bm_steel, (lx, ly, 0.295), (0.068, 0.068, 0.495), rot_euler=(0.0, 0.0, ang))
        # Radial cross tie & diagonal brace
        add_brace_beam(bm_steel, (p_in[0], p_in[1], 0.165), (p_out[0], p_out[1], 0.165), 0.040, 0.044)
        add_brace_beam(bm_steel, (p_in[0], p_in[1], 0.485), (p_out[0], p_out[1], 0.485), 0.040, 0.044)
        add_brace_beam(bm_steel, (p_in[0], p_in[1], 0.175), (p_out[0], p_out[1], 0.475), 0.025, 0.025)

    # Chord tie bars connecting the two leg pairs
    add_brace_beam(bm_steel, (leg_pts[0][0][0], leg_pts[0][0][1], 0.165), (leg_pts[1][0][0], leg_pts[1][0][1], 0.165), 0.034, 0.038)
    add_brace_beam(bm_steel, (leg_pts[0][1][0], leg_pts[0][1][1], 0.165), (leg_pts[1][1][0], leg_pts[1][1][1], 0.165), 0.034, 0.038)

    objs_baked.append(create_mesh_obj(f"{prefix}_FrameSteel", bm_steel, mats["steel"], smooth=False, bevel_width=0.004))

    # 2. Cast-Iron Footplates & Outer Guide Brackets
    bm_iron = bmesh.new()
    for p_in, p_out, ang in leg_pts:
        for lx, ly in (p_in, p_out):
            add_box(bm_iron, (lx, ly, 0.048), (0.135, 0.135, 0.024), rot_euler=(0.0, 0.0, ang))
            add_bolt(bm_iron, (lx, ly, 0.066), radius=0.013, height=0.012)
    # Compact under-curve drive hub
    mid_ang = (ang0 + ang1) * 0.5
    hx = cx + HALF_TILE * math.cos(mid_ang)
    hy = cy + HALF_TILE * math.sin(mid_ang)
    add_cyl(bm_iron, (hx, hy, 0.43), 0.095, 0.095, 0.15, segs=14)
    objs_baked.append(create_mesh_obj(f"{prefix}_CastIron", bm_iron, mats["iron"], smooth=False, bevel_width=0.004))

    # 3. Driftwood Deck Pads
    bm_wood = bmesh.new()
    for p_in, p_out, ang in leg_pts:
        for lx, ly in (p_in, p_out):
            add_box(bm_wood, (lx, ly, 0.018), (0.180, 0.180, 0.036), rot_euler=(0.0, 0.0, ang))
    objs_baked.append(create_mesh_obj(f"{prefix}_WoodPads", bm_wood, mats["wood"], smooth=False, bevel_width=0.005))

    # 4. Teal Outer Trim & Hazard Corner Bumpers
    bm_hull = bmesh.new()
    add_curved_rail(bm_hull, cx, cy, r_out_edge + 0.060, r_out_edge + 0.070, SURFACE_Z - 0.076, SURFACE_Z - 0.008, ang0, ang1, segs=16)
    objs_baked.append(create_mesh_obj(f"{prefix}_HullTrim", bm_hull, mats["hull"], smooth=False, bevel_width=0.002))

    bm_haz = bmesh.new()
    for t in (0.04, 0.96):
        ang = ang0 + (ang1 - ang0) * t
        ca, sa = math.cos(ang), math.sin(ang)
        for rr in (r_in_edge - 0.028, r_out_edge + 0.028):
            add_box(bm_haz, (cx + rr * ca, cy + rr * sa, SURFACE_Z + 0.056), (0.052, 0.055, 0.076), rot_euler=(0.0, 0.0, ang))
    objs_baked.append(create_mesh_obj(f"{prefix}_HazardAccents", bm_haz, mats["hazard"], smooth=False, bevel_width=0.003))

    # 5. Radial Tapered Rollers along the curve
    bm_rol = bmesh.new()
    for k in range(5):
        t = (k + 0.5) / 5.0
        ang = ang0 + (ang1 - ang0) * t
        ca, sa = math.cos(ang), math.sin(ang)
        rx = cx + HALF_TILE * ca
        ry = cy + HALF_TILE * sa
        # Cone axis along radial vector (ca, sa, 0)
        quat = Vector((0, 0, 1)).rotation_difference(Vector((ca, sa, 0.0)))
        mat = Matrix.Translation(Vector((rx, ry, SURFACE_Z - 0.036))) @ quat.to_matrix().to_4x4()
        bmesh.ops.create_cone(
            bm_rol, cap_ends=True, cap_tris=False, segments=14,
            radius1=0.022, radius2=0.034, depth=INNER_W, matrix=mat,
        )
    objs_baked.append(create_mesh_obj(f"{prefix}_RadialRollers", bm_rol, mats["roller"], smooth=True))

    # 6. Unbaked UV-scrollable Curved Belt Track + Status LED
    objs_unbaked.append(build_curved_belt_track("Belt_Track", mats["belt_track"], is_right_turn))

    bm_led = bmesh.new()
    lx = cx + (r_out_edge + 0.072) * math.cos(mid_ang)
    ly = cy + (r_out_edge + 0.072) * math.sin(mid_ang)
    add_cyl(bm_led, (lx, ly, SURFACE_Z - 0.042), 0.018, 0.016, 0.016, segs=12,
            rot_euler=(0.0, math.pi * 0.5, mid_ang))
    objs_unbaked.append(create_mesh_obj("Belt_StatusLed", bm_led, mats["led"], smooth=True))

    return objs_baked, objs_unbaked


def build_dock_hood_variant(mats):
    """Build Standardized Docking Collar Hood / Chest Loader Shroud (local origin at belt end Z=0.65, pointing -Y = Unity +Z).
       Used dynamically when a conveyor docks to an AutomationPortNode or vanilla Storage_Small chest."""
    objs_baked = []
    objs_unbaked = []

    # Centered horizontally at X=0, bottom of conveyor floor at Z=SURFACE_Z (0.65m), length Y = 0.00 .. -0.34
    bm_steel = bmesh.new()
    wall_t = 0.044
    clear_h = 0.44
    len_y = 0.30
    cy = -len_y * 0.5
    # 4-sided hollow docking shroud
    add_box(bm_steel, (0.0, cy, SURFACE_Z - wall_t * 0.5), (INNER_W + wall_t * 2.0, len_y, wall_t))
    add_box(bm_steel, (0.0, cy, SURFACE_Z + clear_h + wall_t * 0.5), (INNER_W + wall_t * 2.0, len_y, wall_t))
    for sx in (-1.0, 1.0):
        add_box(bm_steel, (sx * (INNER_W * 0.5 + wall_t * 0.5), cy, SURFACE_Z + clear_h * 0.5), (wall_t, len_y, clear_h))
    objs_baked.append(create_mesh_obj("Dock_Housing", bm_steel, mats["steel"], smooth=False, bevel_width=0.004))

    # Bolted outer flange collar at Y = -0.30 .. -0.34
    bm_iron = bmesh.new()
    flange_t = 0.070
    fy = -0.32
    add_box(bm_iron, (0.0, fy, SURFACE_Z - flange_t * 0.5), (INNER_W + flange_t * 2.0, 0.04, flange_t))
    add_box(bm_iron, (0.0, fy, SURFACE_Z + clear_h + flange_t * 0.5), (INNER_W + flange_t * 2.0, 0.04, flange_t))
    for sx in (-1.0, 1.0):
        add_box(bm_iron, (sx * (INNER_W * 0.5 + flange_t * 0.5), fy, SURFACE_Z + clear_h * 0.5), (flange_t, 0.04, clear_h))
    for bx in (-0.34, -0.11, 0.11, 0.34):
        add_bolt(bm_iron, (bx, -0.346, SURFACE_Z + clear_h + 0.036), radius=0.013, height=0.012, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    for sx in (-1.0, 1.0):
        for bz in (SURFACE_Z + 0.14, SURFACE_Z + 0.32):
            add_bolt(bm_iron, (sx * 0.355, -0.346, bz), radius=0.013, height=0.012, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    objs_baked.append(create_mesh_obj("Dock_Flange", bm_iron, mats["iron"], smooth=False, bevel_width=0.003))

    # Hazard top trim stripe
    bm_haz = bmesh.new()
    add_box(bm_haz, (0.0, -0.14, SURFACE_Z + clear_h + wall_t + 0.008), (INNER_W + 0.02, 0.12, 0.016))
    objs_baked.append(create_mesh_obj("Dock_Hazard", bm_haz, mats["hazard"], smooth=False, bevel_width=0.002))

    # 5 Hanging rubber dust curtain strips
    bm_curt = bmesh.new()
    for k in range(5):
        fx = -0.24 + k * 0.12
        add_box(bm_curt, (fx, -0.27, SURFACE_Z + clear_h - 0.075), (0.106, 0.010, 0.140))
    objs_baked.append(create_mesh_obj("Dock_DustCurtain", bm_curt, mats["rubber"], smooth=False, bevel_width=0.002))

    return objs_baked, objs_unbaked


def shift_objs(objs, dx):
    for o in objs:
        o.location.x += dx


def bake_shared_atlas(bake_objs, source_mats):
    t0 = time.time()
    print(f"[ConveyorBelt] Smart-UV packing {len(bake_objs)} parts into shared {BAKE_RES}x{BAKE_RES} atlas...")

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

    print("[ConveyorBelt] Baking Pass 1/5: Albedo...")
    img_alb = _bake_emit("OUT_ALBEDO", "Result", "Bake_Albedo", is_data=False)
    albedo_path = os.path.join(OUT_DIR, "conveyor_belt_albedo.png")
    img_alb.filepath_raw = albedo_path
    img_alb.file_format = 'PNG'
    img_alb.save()

    print("[ConveyorBelt] Baking Pass 2/5: Metallic...")
    img_met = _bake_emit("OUT_METALLIC", "Result", "Bake_Metallic", is_data=True)

    print("[ConveyorBelt] Baking Pass 3/5: Roughness...")
    img_rough = _bake_emit("OUT_ROUGHNESS", "Result", "Bake_Roughness", is_data=True)

    print("[ConveyorBelt] Baking Pass 4/5: AO...")
    img_ao = _bake_emit("OUT_AO", "Value", "Bake_AO", is_data=True)
    ao_path = os.path.join(OUT_DIR, "conveyor_belt_ao.png")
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
    metgloss_path = os.path.join(OUT_DIR, "conveyor_belt_metgloss.png")
    img_mg.filepath_raw = metgloss_path
    img_mg.file_format = 'PNG'
    img_mg.save()

    print("[ConveyorBelt] Baking Pass 5/5: Tangent-Space Normal...")
    for mat in source_mats:
        nt = mat.node_tree
        out = nt.nodes.get("MatOutput")
        bsdf = nt.nodes.get("MainBSDF")
        if out is not None and bsdf is not None:
            nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
    img_nrm = _prepare_target_image("Bake_Normal", is_data=True)
    bpy.ops.object.bake(type='NORMAL', normal_space='TANGENT')
    normal_path = os.path.join(OUT_DIR, "conveyor_belt_normal.png")
    img_nrm.filepath_raw = normal_path
    img_nrm.file_format = 'PNG'
    img_nrm.save()

    mat_baked = bpy.data.materials.new(name="Mat_ConveyorBaked")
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

    print(f"[ConveyorBelt] Baked 4 PBR atlas maps in {time.time() - t0:.1f}s")
    return mat_baked


def export_selected_obj(objs, filepath):
    bpy.ops.object.select_all(action='DESELECT')
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.wm.obj_export(
        filepath=filepath,
        export_selected_objects=True,
        export_materials=True,
        export_uv=True,
        export_normals=True,
        export_triangulated_mesh=True,
        forward_axis='NEGATIVE_Z',
        up_axis='Y',
    )
    tris = sum(sum(max(0, len(p.vertices) - 2) for p in o.data.polygons) for o in objs)
    print(f"[ConveyorBelt] Exported {os.path.basename(filepath)} (parts={len(objs)}, tris={tris})")


def render_preview(cam_loc, target_loc, out_path, res_x=1280, res_y=780):
    scene = bpy.context.scene
    scene.render.engine = 'BLENDER_EEVEE'
    scene.render.resolution_x = res_x
    scene.render.resolution_y = res_y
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


def build_all_conveyor_variants():
    clear_scene()

    mats = {
        "steel": make_stylized_bake_mat("Mat_WeatheredSteel", (0.44, 0.46, 0.48), metallic=0.44, roughness=0.58, style="metal", bump_strength=0.26, edge_wear_strength=0.78, rust_amount=0.38),
        "iron": make_stylized_bake_mat("Mat_CastIron", (0.21, 0.23, 0.26), metallic=0.48, roughness=0.62, style="metal", bump_strength=0.30, edge_wear_strength=0.78, rust_amount=0.36),
        "hull": make_stylized_bake_mat("Mat_ConveyorHull", (0.20, 0.40, 0.44), metallic=0.28, roughness=0.60, style="metal", bump_strength=0.24, edge_wear_strength=0.80, rust_amount=0.40),
        "wood": make_stylized_bake_mat("Mat_Driftwood", (0.46, 0.31, 0.19), metallic=0.04, roughness=0.82, style="wood", bump_strength=0.34, edge_wear_strength=0.45, rust_amount=0.28),
        "hazard": make_stylized_bake_mat("Mat_HazardYellow", (0.86, 0.64, 0.12), metallic=0.14, roughness=0.56, style="hazard", bump_strength=0.20, edge_wear_strength=0.70, rust_amount=0.28),
        "roller": make_stylized_bake_mat("Mat_RollerSteel", (0.64, 0.67, 0.71), metallic=0.76, roughness=0.40, style="metal", bump_strength=0.18, edge_wear_strength=0.60, rust_amount=0.16, ao_only_local=True),
        "rubber": make_stylized_bake_mat("Mat_RubberFlap", (0.12, 0.13, 0.14), metallic=0.05, roughness=0.82, style="metal", bump_strength=0.18, edge_wear_strength=0.20, rust_amount=0.10),
        "belt_track": make_belt_track_preview_mat("Mat_BeltTrack"),
        "led": make_simple_mat("Mat_StatusLed", (0.16, 0.94, 0.60), metallic=0.05, roughness=0.20, emission=(0.16, 0.94, 0.60), emission_strength=3.2),
    }
    source_bake_mats = [mats["steel"], mats["iron"], mats["hull"], mats["wood"], mats["hazard"], mats["roller"], mats["rubber"]]

    # Build all 4 variants at origin first, then separate in X for AO-clean shared atlas baking
    s_baked, s_unbaked = build_straight_variant(mats)
    tl_baked, tl_unbaked = build_turn_variant(mats, is_right_turn=False)
    tr_baked, tr_unbaked = build_turn_variant(mats, is_right_turn=True)
    dk_baked, dk_unbaked = build_dock_hood_variant(mats)

    shift_objs(tl_baked + tl_unbaked, 3.0)
    shift_objs(tr_baked + tr_unbaked, 6.0)
    shift_objs(dk_baked + dk_unbaked, 9.0)

    all_baked = s_baked + tl_baked + tr_baked + dk_baked
    bake_shared_atlas(all_baked, source_bake_mats)

    # Studio lights for previews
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

    # Render lineup preview showing all 4 modular variants side-by-side!
    render_preview((4.5, -6.2, 4.2), (4.3, 0.0, 0.55), os.path.join(OUT_DIR, "preview_variants.png"), 1440, 760)
    print("[ConveyorBelt] Rendered preview_variants.png")

    # Move every variant back to exact origin (0,0,0) and export individual OBJs
    shift_objs(tl_baked + tl_unbaked, -3.0)
    shift_objs(tr_baked + tr_unbaked, -6.0)
    shift_objs(dk_baked + dk_unbaked, -9.0)

    export_selected_obj(s_baked + s_unbaked, os.path.join(OUT_DIR, "conveyor_belt_straight.obj"))
    export_selected_obj(tl_baked + tl_unbaked, os.path.join(OUT_DIR, "conveyor_belt_turn_left.obj"))
    export_selected_obj(tr_baked + tr_unbaked, os.path.join(OUT_DIR, "conveyor_belt_turn_right.obj"))
    export_selected_obj(dk_baked + dk_unbaked, os.path.join(OUT_DIR, "conveyor_belt_dock.obj"))

    # Keep ONLY the Straight variant in conveyor_belt.blend for hero preview & 3D icon export!
    for o in tl_baked + tl_unbaked + tr_baked + tr_unbaked + dk_baked + dk_unbaked:
        bpy.data.objects.remove(o, do_unlink=True)

    blend_path = os.path.join(OUT_DIR, "conveyor_belt.blend")
    bpy.ops.wm.save_as_mainfile(filepath=blend_path)
    render_preview((1.75, -2.05, 1.45), (0.0, 0.0, 0.42), os.path.join(OUT_DIR, "preview_hero.png"), 1280, 820)
    print(f"[ConveyorBelt] Saved {blend_path} and rendered preview_hero.png")


if __name__ == "__main__":
    build_all_conveyor_variants()
