import bpy
import bmesh
import math
import os
import sys
import time
from mathutils import Vector, Matrix, Euler

OUT_DIR = r"C:\Users\77578\.gemini\antigravity\scratch\Industrial Raft\assets\models\chemical_electrolyzer"
COMMON_PARTS_DIR = r"C:\Users\77578\.gemini\antigravity\scratch\Industrial Raft\assets\models\common_parts"
os.makedirs(OUT_DIR, exist_ok=True)
if COMMON_PARTS_DIR not in sys.path:
    sys.path.insert(0, COMMON_PARTS_DIR)
from parts_lib import append_common_part, build_modular_control_console, write_instrument_manifest

# =============================================================================
# Industrial Raft Standardized Dimensions (meters, direct world scale = 1.0)
#   Raft 1 Foundation = 1.50m x 1.50m
#   Industrial Chemical Electrolyzer Footprint: 3x3 Foundations -> Base 4.20m x 4.20m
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
DECK_TOP_Z = 0.34
BAKE_RES = 2048


def clear_scene():
    """Clear all objects and data blocks without unloading built-in render engines (Cycles)."""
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


def make_simple_mat(name, color, metallic=0.2, roughness=0.5, emission=None, emission_strength=0.0):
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
    bump_strength=0.25,
    edge_wear_strength=0.72,
    rust_amount=0.32,
    salt_amount=0.0,
    ao_only_local=False,
):
    """
    Raft-authentic stylized PBR procedural shader for Cycles multi-pass baking:
      - Geometric Bevel-Normal curvature edge wear (bright scraped metal on beveled edges & bolts)
      - Contact Ambient Occlusion (warm crevice darkening; local-only for animated parts)
      - World-Z vertical weathering gradient (oily/damp base -> subtly sun-faded top)
      - Vertical chemical/rust drip streaks + optional acid-salt mineral patina
      - Hammered enamel / wood grain / 45-deg hazard stripes / brushed stainless / copper verdigris
    Exposes named output nodes: 'OUT_ALBEDO', 'OUT_METALLIC', 'OUT_ROUGHNESS', 'OUT_AO'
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

    sep_pos = nt.nodes.new("ShaderNodeSeparateXYZ")
    nt.links.new(geom.outputs["Position"], sep_pos.inputs["Vector"])

    noise_macro = nt.nodes.new("ShaderNodeTexNoise")
    noise_macro.inputs["Scale"].default_value = 2.2 if style != "wood" else 5.2
    noise_macro.inputs["Detail"].default_value = 6.0
    noise_macro.inputs["Roughness"].default_value = 0.62
    nt.links.new(geom.outputs["Position"], noise_macro.inputs["Vector"])

    noise_mid = nt.nodes.new("ShaderNodeTexNoise")
    noise_mid.inputs["Scale"].default_value = 9.0
    noise_mid.inputs["Detail"].default_value = 7.0
    noise_mid.inputs["Roughness"].default_value = 0.65
    nt.links.new(geom.outputs["Position"], noise_mid.inputs["Vector"])

    noise_fine = nt.nodes.new("ShaderNodeTexNoise")
    noise_fine.inputs["Scale"].default_value = 28.0
    noise_fine.inputs["Detail"].default_value = 6.0
    noise_fine.inputs["Roughness"].default_value = 0.68
    nt.links.new(geom.outputs["Position"], noise_fine.inputs["Vector"])

    map_drip = nt.nodes.new("ShaderNodeMapping")
    map_drip.inputs["Scale"].default_value = (8.5, 8.5, 1.5)
    nt.links.new(geom.outputs["Position"], map_drip.inputs["Vector"])
    noise_drip = nt.nodes.new("ShaderNodeTexNoise")
    noise_drip.inputs["Scale"].default_value = 1.6
    noise_drip.inputs["Detail"].default_value = 6.0
    noise_drip.inputs["Roughness"].default_value = 0.65
    nt.links.new(map_drip.outputs["Vector"], noise_drip.inputs["Vector"])

    col_lin = (_s2l(color[0]), _s2l(color[1]), _s2l(color[2]))

    # 1. Base Albedo Pattern
    if style == "hazard":
        add_xz = nt.nodes.new("ShaderNodeMath")
        add_xz.operation = 'ADD'
        nt.links.new(sep_pos.outputs["X"], add_xz.inputs[0])
        nt.links.new(sep_pos.outputs["Z"], add_xz.inputs[1])

        mul_freq = nt.nodes.new("ShaderNodeMath")
        mul_freq.operation = 'MULTIPLY'
        mul_freq.inputs[1].default_value = 4.2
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
        mix_base.inputs["A"].default_value = srgb_rgba((0.11, 0.12, 0.13))
        mix_base.inputs["B"].default_value = (*col_lin, 1.0)
        nt.links.new(stripe_mask.outputs["Result"], mix_base.inputs["Factor"])
        base_col_socket = mix_base.outputs["Result"]
    elif style == "wood":
        map_wood = nt.nodes.new("ShaderNodeMapping")
        map_wood.inputs["Scale"].default_value = (1.6, 15.0, 14.0)
        nt.links.new(geom.outputs["Position"], map_wood.inputs["Vector"])
        noise_wood = nt.nodes.new("ShaderNodeTexNoise")
        noise_wood.inputs["Scale"].default_value = 3.2
        noise_wood.inputs["Detail"].default_value = 8.0
        noise_wood.inputs["Distortion"].default_value = 0.65
        nt.links.new(map_wood.outputs["Vector"], noise_wood.inputs["Vector"])

        mix_base = nt.nodes.new("ShaderNodeMix")
        mix_base.data_type = 'RGBA'
        mix_base.inputs["A"].default_value = (col_lin[0] * 0.52, col_lin[1] * 0.48, col_lin[2] * 0.42, 1.0)
        mix_base.inputs["B"].default_value = (min(1.0, col_lin[0] * 1.28), min(1.0, col_lin[1] * 1.22), min(1.0, col_lin[2] * 1.14), 1.0)
        nt.links.new(noise_wood.outputs["Fac"], mix_base.inputs["Factor"])
        base_col_socket = mix_base.outputs["Result"]
    elif style == "brushed":
        map_brush = nt.nodes.new("ShaderNodeMapping")
        map_brush.inputs["Scale"].default_value = (20.0, 4.0, 4.0)
        nt.links.new(geom.outputs["Position"], map_brush.inputs["Vector"])
        noise_brush = nt.nodes.new("ShaderNodeTexNoise")
        noise_brush.inputs["Scale"].default_value = 4.5
        noise_brush.inputs["Detail"].default_value = 5.0
        nt.links.new(map_brush.outputs["Vector"], noise_brush.inputs["Vector"])

        mix_base = nt.nodes.new("ShaderNodeMix")
        mix_base.data_type = 'RGBA'
        mix_base.inputs["A"].default_value = (col_lin[0] * 0.82, col_lin[1] * 0.84, col_lin[2] * 0.87, 1.0)
        mix_base.inputs["B"].default_value = (min(1.0, col_lin[0] * 1.14), min(1.0, col_lin[1] * 1.14), min(1.0, col_lin[2] * 1.16), 1.0)
        nt.links.new(noise_brush.outputs["Fac"], mix_base.inputs["Factor"])
        base_col_socket = mix_base.outputs["Result"]
    else:
        mix_base = nt.nodes.new("ShaderNodeMix")
        mix_base.data_type = 'RGBA'
        mix_base.inputs["A"].default_value = (col_lin[0] * 0.74, col_lin[1] * 0.76, col_lin[2] * 0.78, 1.0)
        mix_base.inputs["B"].default_value = (min(1.0, col_lin[0] * 1.20), min(1.0, col_lin[1] * 1.18), min(1.0, col_lin[2] * 1.16), 1.0)
        nt.links.new(noise_macro.outputs["Fac"], mix_base.inputs["Factor"])
        base_col_socket = mix_base.outputs["Result"]

    # 2. World-Z Vertical Gradient (oily/damp base -> subtly sun-faded top)
    z_grad = nt.nodes.new("ShaderNodeMapRange")
    z_grad.inputs["From Min"].default_value = 0.14
    z_grad.inputs["From Max"].default_value = 2.65
    z_grad.clamp = True
    nt.links.new(sep_pos.outputs["Z"], z_grad.inputs["Value"])

    inv_z = nt.nodes.new("ShaderNodeMath")
    inv_z.operation = 'SUBTRACT'
    inv_z.inputs[0].default_value = 1.0
    nt.links.new(z_grad.outputs["Result"], inv_z.inputs[1])

    bot_grime = nt.nodes.new("ShaderNodeMath")
    bot_grime.operation = 'MULTIPLY'
    bot_grime.inputs[1].default_value = 0.34 if style not in ("wood", "brushed", "ceramic") else 0.15
    nt.links.new(inv_z.outputs["Value"], bot_grime.inputs[0])

    mix_z_dark = nt.nodes.new("ShaderNodeMix")
    mix_z_dark.data_type = 'RGBA'
    mix_z_dark.blend_type = 'MIX'
    mix_z_dark.inputs["B"].default_value = srgb_rgba((0.08, 0.09, 0.11))
    nt.links.new(bot_grime.outputs["Value"], mix_z_dark.inputs["Factor"])
    nt.links.new(base_col_socket, mix_z_dark.inputs["A"])

    top_fade = nt.nodes.new("ShaderNodeMath")
    top_fade.operation = 'MULTIPLY'
    top_fade.inputs[1].default_value = 0.08 if style != "ceramic" else 0.03
    nt.links.new(z_grad.outputs["Result"], top_fade.inputs[0])

    mix_z_top = nt.nodes.new("ShaderNodeMix")
    mix_z_top.data_type = 'RGBA'
    mix_z_top.blend_type = 'SCREEN'
    mix_z_top.inputs["B"].default_value = srgb_rgba((0.28, 0.30, 0.34))
    nt.links.new(top_fade.outputs["Value"], mix_z_top.inputs["Factor"])
    nt.links.new(mix_z_dark.outputs["Result"], mix_z_top.inputs["A"])

    # 3. Rust / Verdigris / Chemical Drip Streaks Mask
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

    if style == "wood":
        weather_col = srgb_rgba((0.56, 0.54, 0.49))
    elif style == "copper":
        weather_col = srgb_rgba((0.18, 0.48, 0.42))  # verdigris patina on copper busbars
    elif style == "graphite":
        weather_col = srgb_rgba((0.26, 0.27, 0.32))  # pale anode mineral crust
    else:
        weather_col = srgb_rgba((0.38, 0.18, 0.08))  # industrial acid/marine rust

    mix_rust = nt.nodes.new("ShaderNodeMix")
    mix_rust.data_type = 'RGBA'
    mix_rust.inputs["B"].default_value = weather_col
    nt.links.new(rust_mask.outputs["Value"], mix_rust.inputs["Factor"])
    nt.links.new(mix_z_top.outputs["Result"], mix_rust.inputs["A"])

    # 3B. Optional Subtle Acid-Salt / Mineral Efflorescence Deposit (for chemical tanks & scrubber)
    after_salt_socket = mix_rust.outputs["Result"]
    if salt_amount > 0.01:
        salt_raw = nt.nodes.new("ShaderNodeMapRange")
        salt_raw.inputs["From Min"].default_value = 0.67
        salt_raw.inputs["From Max"].default_value = 0.85
        salt_raw.clamp = True
        nt.links.new(noise_drip.outputs["Fac"], salt_raw.inputs["Value"])

        salt_fac = nt.nodes.new("ShaderNodeMath")
        salt_fac.operation = 'MULTIPLY'
        salt_fac.inputs[1].default_value = salt_amount
        nt.links.new(salt_raw.outputs["Result"], salt_fac.inputs[0])

        mix_salt = nt.nodes.new("ShaderNodeMix")
        mix_salt.data_type = 'RGBA'
        mix_salt.inputs["B"].default_value = srgb_rgba((0.68, 0.74, 0.80))
        nt.links.new(salt_fac.outputs["Value"], mix_salt.inputs["Factor"])
        nt.links.new(mix_rust.outputs["Result"], mix_salt.inputs["A"])
        after_salt_socket = mix_salt.outputs["Result"]

    # 4. Geometric Edge Wear via Bevel Normal Curvature (Cycles)
    bevel_node = nt.nodes.new("ShaderNodeBevel")
    bevel_node.samples = 4
    bevel_node.inputs["Radius"].default_value = 0.024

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
    edge_noise_bias.inputs["To Min"].default_value = 0.28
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

    if style == "wood":
        bare_col = srgb_rgba((0.68, 0.58, 0.44))
    elif style == "copper":
        bare_col = srgb_rgba((0.94, 0.64, 0.34))
    elif style == "ceramic":
        bare_col = srgb_rgba((0.93, 0.91, 0.86))
    elif style == "graphite":
        bare_col = srgb_rgba((0.34, 0.36, 0.40))
    else:
        bare_col = srgb_rgba((0.70, 0.74, 0.79))

    mix_edge = nt.nodes.new("ShaderNodeMix")
    mix_edge.data_type = 'RGBA'
    mix_edge.inputs["B"].default_value = bare_col
    nt.links.new(edge_mask.outputs["Value"], mix_edge.inputs["Factor"])
    nt.links.new(after_salt_socket, mix_edge.inputs["A"])

    # 5. Contact Ambient Occlusion
    ao_node = nt.nodes.new("ShaderNodeAmbientOcclusion")
    ao_node.samples = 12
    ao_node.only_local = ao_only_local
    ao_node.inputs["Distance"].default_value = 0.48

    ao_contrast = nt.nodes.new("ShaderNodeMapRange")
    ao_contrast.inputs["From Min"].default_value = 0.16
    ao_contrast.inputs["From Max"].default_value = 0.94
    ao_contrast.inputs["To Min"].default_value = 0.0
    ao_contrast.inputs["To Max"].default_value = 1.0
    ao_contrast.clamp = True
    nt.links.new(ao_node.outputs["AO"], ao_contrast.inputs["Value"])

    ao_tint = nt.nodes.new("ShaderNodeMix")
    ao_tint.data_type = 'RGBA'
    ao_tint.inputs["A"].default_value = srgb_rgba((0.16, 0.15, 0.16))
    ao_tint.inputs["B"].default_value = (1.0, 1.0, 1.0, 1.0)
    nt.links.new(ao_contrast.outputs["Result"], ao_tint.inputs["Factor"])

    final_albedo = nt.nodes.new("ShaderNodeMix")
    final_albedo.name = "OUT_ALBEDO"
    final_albedo.data_type = 'RGBA'
    final_albedo.blend_type = 'MULTIPLY'
    final_albedo.inputs["Factor"].default_value = 0.76
    nt.links.new(mix_edge.outputs["Result"], final_albedo.inputs["A"])
    nt.links.new(ao_tint.outputs["Result"], final_albedo.inputs["B"])

    # 6. Metallic Channel
    met_rust = nt.nodes.new("ShaderNodeMapRange")
    met_rust.inputs["From Min"].default_value = 0.0
    met_rust.inputs["From Max"].default_value = 1.0
    met_rust.inputs["To Min"].default_value = metallic
    met_rust.inputs["To Max"].default_value = max(0.04, metallic * 0.22)
    met_rust.clamp = True
    nt.links.new(rust_mask.outputs["Value"], met_rust.inputs["Value"])

    final_metallic = nt.nodes.new("ShaderNodeMix")
    final_metallic.name = "OUT_METALLIC"
    final_metallic.data_type = 'FLOAT'
    final_metallic.inputs["B"].default_value = 0.88 if style not in ("wood", "ceramic", "graphite") else (0.45 if style == "graphite" else 0.02)
    nt.links.new(edge_mask.outputs["Value"], final_metallic.inputs["Factor"])
    nt.links.new(met_rust.outputs["Result"], final_metallic.inputs["A"])

    # 7. Roughness Channel
    rough_base = nt.nodes.new("ShaderNodeMapRange")
    rough_base.inputs["From Min"].default_value = 0.0
    rough_base.inputs["From Max"].default_value = 1.0
    rough_base.inputs["To Min"].default_value = max(0.18, roughness - 0.08)
    rough_base.inputs["To Max"].default_value = min(0.92, roughness + 0.14)
    nt.links.new(noise_mid.outputs["Fac"], rough_base.inputs["Value"])

    rough_rust = nt.nodes.new("ShaderNodeMix")
    rough_rust.data_type = 'FLOAT'
    rough_rust.inputs["B"].default_value = 0.86
    nt.links.new(rust_mask.outputs["Value"], rough_rust.inputs["Factor"])
    nt.links.new(rough_base.outputs["Result"], rough_rust.inputs["A"])

    final_roughness = nt.nodes.new("ShaderNodeMix")
    final_roughness.name = "OUT_ROUGHNESS"
    final_roughness.data_type = 'FLOAT'
    final_roughness.inputs["B"].default_value = 0.24 if style not in ("wood", "ceramic") else (0.72 if style == "wood" else 0.20)
    nt.links.new(edge_mask.outputs["Value"], final_roughness.inputs["Factor"])
    nt.links.new(rough_rust.outputs["Result"], final_roughness.inputs["A"])

    out_ao_reroute = nt.nodes.new("ShaderNodeMath")
    out_ao_reroute.name = "OUT_AO"
    out_ao_reroute.operation = 'MULTIPLY'
    out_ao_reroute.inputs[1].default_value = 1.0
    nt.links.new(ao_contrast.outputs["Result"], out_ao_reroute.inputs[0])

    # 8. Micro-surface Bump
    bump_mix = nt.nodes.new("ShaderNodeMath")
    bump_mix.operation = 'MULTIPLY_ADD'
    bump_mix.inputs[1].default_value = 0.55
    nt.links.new(noise_mid.outputs["Fac"], bump_mix.inputs[0])
    nt.links.new(noise_fine.outputs["Fac"], bump_mix.inputs[2])

    bump_node = nt.nodes.new("ShaderNodeBump")
    bump_node.inputs["Strength"].default_value = bump_strength
    bump_node.inputs["Distance"].default_value = 0.008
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


def create_decal_plate(name, center, width, height, thickness, rot_euler, mat):
    """Thin riveted metal warning plaque with exact un-mirrored 0..1 UVs on front face."""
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


def create_mesh_obj(name, bm, mat, smooth=False, bevel_width=0.0, bevel_segments=1, split_angle_deg=38.0):
    """
    Create mesh object with clean 1-seg bevels and automatic EdgeSplit on smooth curved parts
    so cylindrical tanks, scrubbers, porcelain bushings, and rollers never suffer ballooned shading.
    """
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

    if smooth:
        for poly in obj.data.polygons:
            poly.use_smooth = True
        if split_angle_deg is not None and split_angle_deg > 0.0:
            es = obj.modifiers.new("EdgeSplit", "EDGE_SPLIT")
            es.use_edge_angle = True
            es.split_angle = math.radians(split_angle_deg)
            es.use_edge_sharp = False
            bpy.context.view_layer.objects.active = obj
            bpy.ops.object.modifier_apply(modifier="EdgeSplit")

    apply_box_uvs(obj.data, scale=1.0)
    return obj


def join_objects_into(target_name, objs):
    """Join a list of baked mesh objects (sharing the same baked material & UVMap) into one named object."""
    valid = [o for o in objs if o is not None and o.type == 'MESH']
    if not valid:
        return None
    bpy.ops.object.select_all(action='DESELECT')
    for o in valid:
        o.select_set(True)
    bpy.context.view_layer.objects.active = valid[0]
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    if len(valid) > 1:
        bpy.ops.object.join()
    joined = bpy.context.view_layer.objects.active
    joined.name = target_name
    if joined.data is not None:
        joined.data.name = target_name + "_Mesh"
    bpy.ops.object.select_all(action='DESELECT')
    return joined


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


def add_bolt(bm, center, radius=0.017, height=0.015, rot_euler=(0, 0, 0)):
    """Chunky 6-sided industrial hex bolt/rivet head."""
    add_cyl(bm, center, radius, radius * 0.92, height, segs=6, rot_euler=rot_euler)


def add_ibeam_z(bm, cx, cy, z_bot, z_top, width_x, depth_y, flange_t=0.026, web_t=0.024):
    """True vertical steel H/I-beam column along Z (flanges at +/-Y, web along Y)."""
    h = z_top - z_bot
    cz = (z_bot + z_top) * 0.5
    add_box(bm, (cx, cy - depth_y * 0.5 + flange_t * 0.5, cz), (width_x, flange_t, h))
    add_box(bm, (cx, cy + depth_y * 0.5 - flange_t * 0.5, cz), (width_x, flange_t, h))
    add_box(bm, (cx, cy, cz), (web_t, depth_y - flange_t * 1.9, h))


def add_ibeam_x(bm, x0, x1, cy, cz, depth_y, height_z, flange_t=0.024, web_t=0.022):
    """Horizontal I-beam spanning X (top & bottom flanges, center vertical web)."""
    length = x1 - x0
    cx = (x0 + x1) * 0.5
    add_box(bm, (cx, cy, cz + height_z * 0.5 - flange_t * 0.5), (length, depth_y, flange_t))
    add_box(bm, (cx, cy, cz - height_z * 0.5 + flange_t * 0.5), (length, depth_y, flange_t))
    add_box(bm, (cx, cy, cz), (length, web_t, height_z - flange_t * 1.9))


def add_ibeam_y(bm, cx, y0, y1, cz, width_x, height_z, flange_t=0.024, web_t=0.022):
    """Horizontal I-beam spanning Y (top & bottom flanges, center vertical web)."""
    length = y1 - y0
    cy = (y0 + y1) * 0.5
    add_box(bm, (cx, cy, cz + height_z * 0.5 - flange_t * 0.5), (width_x, length, flange_t))
    add_box(bm, (cx, cy, cz - height_z * 0.5 + flange_t * 0.5), (width_x, length, flange_t))
    add_box(bm, (cx, cy, cz), (web_t, length, height_z - flange_t * 1.9))


def add_gusset_xz(bm, corner, dx, dz, thickness_y):
    """Triangular structural steel corner gusset plate in the X-Z plane."""
    cx, cy, cz = corner
    hy = thickness_y * 0.5
    v0f = bm.verts.new((cx,      cy - hy, cz))
    v1f = bm.verts.new((cx + dx, cy - hy, cz))
    v2f = bm.verts.new((cx,      cy - hy, cz + dz))
    v0b = bm.verts.new((cx,      cy + hy, cz))
    v1b = bm.verts.new((cx + dx, cy + hy, cz))
    v2b = bm.verts.new((cx,      cy + hy, cz + dz))
    bm.faces.new((v0f, v1f, v2f))
    bm.faces.new((v0b, v2b, v1b))
    bm.faces.new((v0f, v0b, v1b, v1f))
    bm.faces.new((v1f, v1b, v2b, v2f))
    bm.faces.new((v2f, v2b, v0b, v0f))


def add_gusset_yz(bm, corner, dy, dz, thickness_x):
    """Triangular structural steel corner gusset plate in the Y-Z plane."""
    cx, cy, cz = corner
    hx = thickness_x * 0.5
    v0l = bm.verts.new((cx - hx, cy,      cz))
    v1l = bm.verts.new((cx - hx, cy + dy, cz))
    v2l = bm.verts.new((cx - hx, cy,      cz + dz))
    v0r = bm.verts.new((cx + hx, cy,      cz))
    v1r = bm.verts.new((cx + hx, cy + dy, cz))
    v2r = bm.verts.new((cx + hx, cy,      cz + dz))
    bm.faces.new((v0l, v1l, v2l))
    bm.faces.new((v0r, v2r, v1r))
    bm.faces.new((v0l, v0r, v1r, v1l))
    bm.faces.new((v1l, v1r, v2r, v2l))
    bm.faces.new((v2l, v2r, v0r, v0l))


def add_hollow_ring(bm, center, r_outer, r_inner, height, segs=32):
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


def add_arc_ring(bm, center, r_outer, r_inner, z_min, z_max, start_deg, end_deg, segs=24):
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


def add_pipe_flange(bm, pos, axis_dir, pipe_r, bolts=6):
    """Bolted industrial pipe flange pair perpendicular to axis_dir."""
    v = Vector(axis_dir)
    if v.length < 1e-5:
        v = Vector((0, 0, 1))
    v.normalize()
    quat = Vector((0, 0, 1)).rotation_difference(v)
    rot_m = quat.to_matrix().to_4x4()
    p = Vector(pos)
    fl_r = pipe_r * 1.56
    fl_t = max(0.022, pipe_r * 0.42)
    bmesh.ops.create_cone(
        bm, cap_ends=True, cap_tris=False, segments=14,
        radius1=fl_r, radius2=fl_r, depth=fl_t,
        matrix=Matrix.Translation(p) @ rot_m,
    )
    bmesh.ops.create_cone(
        bm, cap_ends=True, cap_tris=False, segments=14,
        radius1=fl_r * 0.92, radius2=fl_r * 0.92, depth=fl_t + 0.006,
        matrix=Matrix.Translation(p) @ rot_m,
    )
    if bolts > 0:
        bolt_r = pipe_r * 1.30
        head_r = max(0.008, pipe_r * 0.16)
        for k in range(bolts):
            ang = 2.0 * math.pi * k / bolts
            local_off = Vector((math.cos(ang) * bolt_r, math.sin(ang) * bolt_r, 0.0))
            bp = p + (quat @ local_off)
            bmesh.ops.create_cone(
                bm, cap_ends=True, cap_tris=False, segments=6,
                radius1=head_r, radius2=head_r * 0.94, depth=fl_t + 0.018,
                matrix=Matrix.Translation(bp) @ rot_m,
            )


def add_piping_run(bm, points, radius, segs=12, elbow_radius=None, add_flanges_at=(), add_end_flanges=False):
    """
    Build a continuous industrial pipe run through 3D waypoints with smooth curved elbows
    and optional bolted flange collars.
    """
    pts = [Vector(p) for p in points]
    if len(pts) < 2:
        return
    er = elbow_radius if elbow_radius is not None else radius * 1.85

    dense = [pts[0]]
    flange_specs = []
    for i in range(1, len(pts) - 1):
        p_prev, p_cur, p_next = pts[i - 1], pts[i], pts[i + 1]
        d1 = p_prev - p_cur
        d2 = p_next - p_cur
        l1, l2 = d1.length, d2.length
        if l1 < 1e-4 or l2 < 1e-4:
            continue
        u1 = d1 / l1
        u2 = d2 / l2
        dot = max(-0.999, min(0.999, u1.dot(u2)))
        ang = math.acos(dot)
        if ang > math.radians(172.0):
            dense.append(p_cur)
            continue
        trim = min(er / max(0.25, math.tan(ang * 0.5)), l1 * 0.42, l2 * 0.42)
        p_in = p_cur + u1 * trim
        p_out = p_cur + u2 * trim
        elbow_steps = 4
        for s in range(elbow_steps + 1):
            t = s / float(elbow_steps)
            omt = 1.0 - t
            q = (omt * omt) * p_in + (2.0 * omt * t) * p_cur + (t * t) * p_out
            dense.append(q)
        if i in add_flanges_at:
            flange_specs.append((p_in, -u1))
            flange_specs.append((p_out, u2))
    dense.append(pts[-1])

    rings = []
    t_prev = (dense[1] - dense[0]).normalized()
    ref = Vector((0, 0, 1)) if abs(t_prev.z) < 0.9 else Vector((1, 0, 0))
    n_vec = (ref - t_prev * ref.dot(t_prev)).normalized()
    b_vec = t_prev.cross(n_vec).normalized()

    for idx, p in enumerate(dense):
        if idx == 0:
            tang = (dense[1] - dense[0]).normalized()
        elif idx == len(dense) - 1:
            tang = (dense[-1] - dense[-2]).normalized()
        else:
            t_in = (dense[idx] - dense[idx - 1]).normalized()
            t_out = (dense[idx + 1] - dense[idx]).normalized()
            tang = t_in + t_out
            if tang.length < 1e-5:
                tang = t_in
            else:
                tang.normalize()
        if idx > 0:
            rot_q = t_prev.rotation_difference(tang)
            n_vec = (rot_q @ n_vec).normalized()
            b_vec = tang.cross(n_vec).normalized()
            t_prev = tang

        ring = []
        for k in range(segs):
            ang = 2.0 * math.pi * k / segs
            v_pos = p + (n_vec * math.cos(ang) + b_vec * math.sin(ang)) * radius
            ring.append(bm.verts.new(v_pos))
        rings.append(ring)

    for i in range(len(rings) - 1):
        r0, r1 = rings[i], rings[i + 1]
        for k in range(segs):
            kn = (k + 1) % segs
            bm.faces.new((r0[k], r0[kn], r1[kn], r1[k]))

    bm.faces.new(list(reversed(rings[0])))
    bm.faces.new(rings[-1])

    if add_end_flanges:
        add_pipe_flange(bm, pts[0], (pts[1] - pts[0]).normalized(), radius)
        add_pipe_flange(bm, pts[-1], (pts[-1] - pts[-2]).normalized(), radius)
    for f_pos, f_dir in flange_specs:
        add_pipe_flange(bm, f_pos, f_dir, radius)


def add_spoked_handwheel(bm_wheel, bm_stem, center, axis_euler, wheel_r=0.095, stem_len=0.075):
    """Industrial gate-valve handwheel with rim torus, 4 spokes, hub, and brass bonnet stem."""
    xf = Matrix.Translation(Vector(center)) @ Euler(axis_euler, 'XYZ').to_matrix().to_4x4()
    # Brass stem & hexagonal bonnet nut
    bmesh.ops.create_cone(
        bm_stem, cap_ends=True, cap_tris=False, segments=10,
        radius1=0.015, radius2=0.015, depth=stem_len,
        matrix=xf @ Matrix.Translation((0, 0, -stem_len * 0.5)),
    )
    bmesh.ops.create_cone(
        bm_stem, cap_ends=True, cap_tris=False, segments=6,
        radius1=0.032, radius2=0.032, depth=0.024,
        matrix=xf @ Matrix.Translation((0, 0, -stem_len + 0.014)),
    )
    # Hub & top retaining nut
    bmesh.ops.create_cone(
        bm_wheel, cap_ends=True, cap_tris=False, segments=12,
        radius1=0.024, radius2=0.022, depth=0.028, matrix=xf,
    )
    # Wheel rim ring (14 segs around, 6 cross-section segs)
    rim_r = 0.013
    ring_segs, tube_segs = 14, 6
    rings = []
    for i in range(ring_segs):
        a = 2.0 * math.pi * i / ring_segs
        ca, sa = math.cos(a), math.sin(a)
        ring = []
        for j in range(tube_segs):
            b = 2.0 * math.pi * j / tube_segs
            r_cur = wheel_r + rim_r * math.cos(b)
            z_cur = rim_r * math.sin(b)
            p_loc = Vector((r_cur * ca, r_cur * sa, z_cur))
            ring.append(bm_wheel.verts.new(xf @ p_loc))
        rings.append(ring)
    for i in range(ring_segs):
        inext = (i + 1) % ring_segs
        for j in range(tube_segs):
            jnext = (j + 1) % tube_segs
            bm_wheel.faces.new((rings[i][j], rings[inext][j], rings[inext][jnext], rings[i][jnext]))
    # 4 spokes
    for k in range(4):
        ang = k * math.pi * 0.5
        sp_xf = xf @ Matrix.Rotation(ang, 4, 'Z') @ Matrix.Translation((wheel_r * 0.5, 0, 0)) @ Matrix.Rotation(math.pi * 0.5, 4, 'Y')
        bmesh.ops.create_cone(
            bm_wheel, cap_ends=True, cap_tris=False, segments=8,
            radius1=0.009, radius2=0.009, depth=wheel_r, matrix=sp_xf,
        )


def add_ceramic_bushing(bm_cer, bm_brass, bm_iron, cx, cy, z_base, height=0.38):
    """High-voltage glazed porcelain transformer bushing with bolted iron flange, 5 rain sheds, and brass clamp lug."""
    # Bolted base mounting collar
    add_cyl(bm_iron, (cx, cy, z_base + 0.014), 0.072, 0.068, 0.028, segs=14)
    for k in range(4):
        ang = math.radians(k * 90.0 + 45.0)
        add_bolt(bm_iron, (cx + 0.056 * math.cos(ang), cy + 0.056 * math.sin(ang), z_base + 0.032), radius=0.008, height=0.008)
    # Tapered porcelain core
    add_cyl(bm_cer, (cx, cy, z_base + 0.028 + height * 0.45), 0.044, 0.030, height * 0.90, segs=16)
    # 5 crisp stepped rain sheds
    for s in range(5):
        fz = z_base + 0.068 + s * 0.062
        r_shed = 0.074 - s * 0.0045
        add_cyl(bm_cer, (cx, cy, fz), r_shed, r_shed * 0.68, 0.024, segs=16)
    # Brass top cap, hex lock-nuts, threaded stud & clamping cable lug
    add_cyl(bm_brass, (cx, cy, z_base + height + 0.014), 0.036, 0.034, 0.042, segs=12)
    add_bolt(bm_brass, (cx, cy, z_base + height + 0.044), radius=0.024, height=0.018)
    add_cyl(bm_brass, (cx, cy, z_base + height + 0.072), 0.014, 0.014, 0.058, segs=10)
    add_box(bm_brass, (cx, cy - 0.024, z_base + height + 0.062), (0.028, 0.046, 0.024))


def bake_atlas_maps(bake_objs, source_mats):
    """
    Pack all structural/mechanical objects into one shared non-overlapping UV atlas,
    then run Cycles multi-pass baking to produce:
      - chemical_electrolyzer_albedo.png   (sRGB, baked with AO + Edge Wear + Z-Gradient + Weathering)
      - chemical_electrolyzer_normal.png   (Non-Color tangent-space normal map)
      - chemical_electrolyzer_metgloss.png (Linear RGBA: R=G=B=Metallic, A=1-Roughness for Unity Standard)
      - chemical_electrolyzer_ao.png       (Linear grayscale baked contact AO)
    """
    t0 = time.time()
    print(f"[ChemicalElectrolyzer] Smart-UV packing {len(bake_objs)} parts into shared {BAKE_RES}x{BAKE_RES} atlas...")

    bpy.ops.object.select_all(action='DESELECT')
    for o in bake_objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = bake_objs[0]

    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(
        angle_limit=math.radians(66.0),
        island_margin=0.005,
        area_weight=0.0,
        correct_aspect=True,
        scale_to_bounds=True,
    )
    bpy.ops.object.mode_set(mode='OBJECT')

    scene = bpy.context.scene
    scene.render.engine = 'CYCLES'
    scene.cycles.device = 'CPU'
    scene.cycles.use_adaptive_sampling = False
    scene.cycles.use_denoising = False
    scene.render.bake.margin = 8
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

    def _bake_emit_channel(node_name, socket_name, img_name, is_data=False, samples=8):
        scene.cycles.samples = samples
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

    # Pass 1: Albedo (sRGB)
    print("[ChemicalElectrolyzer] Baking Pass 1/5: Stylized Albedo...")
    img_albedo = _bake_emit_channel("OUT_ALBEDO", "Result", "Bake_Albedo", is_data=False, samples=10)
    albedo_path = os.path.join(OUT_DIR, "chemical_electrolyzer_albedo.png")
    img_albedo.filepath_raw = albedo_path
    img_albedo.file_format = 'PNG'
    img_albedo.save()

    # Pass 2: Metallic (Linear)
    print("[ChemicalElectrolyzer] Baking Pass 2/5: Metallic...")
    img_met = _bake_emit_channel("OUT_METALLIC", "Result", "Bake_Metallic", is_data=True, samples=2)

    # Pass 3: Roughness (Linear)
    print("[ChemicalElectrolyzer] Baking Pass 3/5: Roughness...")
    img_rough = _bake_emit_channel("OUT_ROUGHNESS", "Result", "Bake_Roughness", is_data=True, samples=2)

    # Pass 4: Contact AO (Linear)
    print("[ChemicalElectrolyzer] Baking Pass 4/5: Ambient Occlusion...")
    img_ao = _bake_emit_channel("OUT_AO", "Value", "Bake_AO", is_data=True, samples=10)
    ao_path = os.path.join(OUT_DIR, "chemical_electrolyzer_ao.png")
    img_ao.filepath_raw = ao_path
    img_ao.file_format = 'PNG'
    img_ao.save()

    # Pack Metallic (RGB) + Smoothness (A = 1 - Roughness) for Unity Standard _MetallicGlossMap
    print("[ChemicalElectrolyzer] Packing Unity _MetallicGlossMap...")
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

    img_metgloss = bpy.data.images.new("Bake_MetGloss", width=BAKE_RES, height=BAKE_RES, alpha=True, float_buffer=False)
    img_metgloss.colorspace_settings.name = 'Non-Color'
    img_metgloss.pixels.foreach_set(packed)
    metgloss_path = os.path.join(OUT_DIR, "chemical_electrolyzer_metgloss.png")
    img_metgloss.filepath_raw = metgloss_path
    img_metgloss.file_format = 'PNG'
    img_metgloss.save()

    # Pass 5: Tangent-Space Normal Map
    print("[ChemicalElectrolyzer] Baking Pass 5/5: Tangent-Space Normal...")
    scene.cycles.samples = 2
    for mat in source_mats:
        nt = mat.node_tree
        out = nt.nodes.get("MatOutput")
        bsdf = nt.nodes.get("MainBSDF")
        if out is not None and bsdf is not None:
            nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
    img_norm = _prepare_target_image("Bake_Normal", is_data=True)
    bpy.ops.object.bake(type='NORMAL', normal_space='TANGENT')
    normal_path = os.path.join(OUT_DIR, "chemical_electrolyzer_normal.png")
    img_norm.filepath_raw = normal_path
    img_norm.file_format = 'PNG'
    img_norm.save()

    # Create final unified baked preview/export material
    mat_baked = bpy.data.materials.new(name="Mat_ElectrolyzerBaked")
    mat_baked.use_nodes = True
    nt = mat_baked.node_tree
    nt.nodes.clear()
    out_baked = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    nt.links.new(bsdf.outputs["BSDF"], out_baked.inputs["Surface"])

    tex_alb = nt.nodes.new("ShaderNodeTexImage")
    tex_alb.image = bpy.data.images.load(albedo_path)
    tex_alb.image.colorspace_settings.name = 'sRGB'
    nt.links.new(tex_alb.outputs["Color"], bsdf.inputs["Base Color"])

    tex_mg = nt.nodes.new("ShaderNodeTexImage")
    tex_mg.image = bpy.data.images.load(metgloss_path)
    tex_mg.image.colorspace_settings.name = 'Non-Color'
    nt.links.new(tex_mg.outputs["Color"], bsdf.inputs["Metallic"])

    inv_smooth = nt.nodes.new("ShaderNodeMath")
    inv_smooth.operation = 'SUBTRACT'
    inv_smooth.inputs[0].default_value = 1.0
    nt.links.new(tex_mg.outputs["Alpha"], inv_smooth.inputs[1])
    nt.links.new(inv_smooth.outputs["Value"], bsdf.inputs["Roughness"])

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

    print(f"[ChemicalElectrolyzer] Baked 4 atlas maps ({BAKE_RES}px) in {time.time() - t0:.1f}s -> {OUT_DIR}")
    return mat_baked


def render_preview(cam_loc, target_loc, out_path, res=(1280, 820), lens=38.0):
    scene = bpy.context.scene
    scene.render.engine = 'BLENDER_EEVEE'
    scene.render.resolution_x = res[0]
    scene.render.resolution_y = res[1]
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = 'PNG'
    scene.render.filepath = out_path

    if scene.world is None:
        scene.world = bpy.data.worlds.new("PreviewWorld")
    scene.world.use_nodes = True
    bg = next((n for n in scene.world.node_tree.nodes if n.type == 'BACKGROUND'), None)
    if bg:
        bg.inputs[0].default_value = (0.14, 0.21, 0.30, 1.0)
        bg.inputs[1].default_value = 0.95

    cam_data = bpy.data.cameras.new("PreviewCam")
    cam_data.lens = lens
    cam_obj = bpy.data.objects.new("PreviewCam", cam_data)
    bpy.context.collection.objects.link(cam_obj)
    cam_obj.location = Vector(cam_loc)
    direction = Vector(target_loc) - cam_obj.location
    cam_obj.rotation_euler = direction.to_track_quat('-Z', 'Y').to_euler()
    scene.camera = cam_obj

    bpy.ops.render.render(write_still=True)

    bpy.data.objects.remove(cam_obj, do_unlink=True)
    bpy.data.cameras.remove(cam_data, do_unlink=True)


def build_chemical_electrolyzer():
    clear_scene()

    # =========================================================================
    # Stylized Raft-Authentic Source Materials (sRGB -> Linear for Cycles Bake)
    # =========================================================================
    mat_iron = make_stylized_bake_mat("Mat_CastIron", (0.20, 0.22, 0.26), metallic=0.50, roughness=0.62,
                                      style="metal", bump_strength=0.28, edge_wear_strength=0.76, rust_amount=0.34)
    mat_iron_mov = make_stylized_bake_mat("Mat_CastIronMov", (0.21, 0.23, 0.27), metallic=0.52, roughness=0.60,
                                          style="metal", bump_strength=0.26, edge_wear_strength=0.74, rust_amount=0.28, ao_only_local=True)
    mat_steel = make_stylized_bake_mat("Mat_WeatheredSteel", (0.43, 0.47, 0.51), metallic=0.46, roughness=0.55,
                                       style="metal", bump_strength=0.24, edge_wear_strength=0.74, rust_amount=0.32, salt_amount=0.12)
    mat_steel_mov = make_stylized_bake_mat("Mat_SteelMov", (0.45, 0.49, 0.54), metallic=0.50, roughness=0.52,
                                           style="metal", bump_strength=0.22, edge_wear_strength=0.72, rust_amount=0.24, ao_only_local=True)
    mat_cobalt = make_stylized_bake_mat("Mat_CobaltHull", (0.18, 0.26, 0.42), metallic=0.30, roughness=0.58,
                                        style="metal", bump_strength=0.26, edge_wear_strength=0.82, rust_amount=0.34, salt_amount=0.18)
    mat_stainless_static = make_stylized_bake_mat("Mat_StainlessStatic", (0.70, 0.74, 0.80), metallic=0.80, roughness=0.34,
                                                  style="brushed", bump_strength=0.14, edge_wear_strength=0.48, rust_amount=0.12)
    mat_stainless_mov = make_stylized_bake_mat("Mat_StainlessPlate", (0.74, 0.78, 0.84), metallic=0.84, roughness=0.30,
                                               style="brushed", bump_strength=0.14, edge_wear_strength=0.46, rust_amount=0.10, ao_only_local=True)
    mat_graphite = make_stylized_bake_mat("Mat_GraphiteAnode", (0.14, 0.15, 0.18), metallic=0.36, roughness=0.52,
                                          style="graphite", bump_strength=0.24, edge_wear_strength=0.42, rust_amount=0.18)
    mat_wood = make_stylized_bake_mat("Mat_WoodTrim", (0.50, 0.33, 0.19), metallic=0.02, roughness=0.86,
                                      style="wood", bump_strength=0.44, edge_wear_strength=0.38, rust_amount=0.24)
    mat_copper = make_stylized_bake_mat("Mat_CopperBusbar", (0.82, 0.44, 0.18), metallic=0.86, roughness=0.34,
                                        style="copper", bump_strength=0.18, edge_wear_strength=0.58, rust_amount=0.24)
    mat_copper_mov = make_stylized_bake_mat("Mat_CopperMov", (0.82, 0.44, 0.18), metallic=0.86, roughness=0.34,
                                            style="copper", bump_strength=0.18, edge_wear_strength=0.55, rust_amount=0.20, ao_only_local=True)
    mat_brass = make_stylized_bake_mat("Mat_Brass", (0.78, 0.60, 0.22), metallic=0.82, roughness=0.36,
                                       style="metal", bump_strength=0.16, edge_wear_strength=0.52, rust_amount=0.16)
    mat_ceramic = make_stylized_bake_mat("Mat_Ceramic", (0.87, 0.85, 0.78), metallic=0.04, roughness=0.28,
                                         style="ceramic", bump_strength=0.06, edge_wear_strength=0.12, rust_amount=0.06)
    mat_hazard = make_stylized_bake_mat("Mat_HazardYellow", (0.88, 0.66, 0.13), metallic=0.12, roughness=0.60,
                                        style="hazard", bump_strength=0.22, edge_wear_strength=0.68, rust_amount=0.28)
    mat_hazard_mov = make_stylized_bake_mat("Mat_HazardMov", (0.88, 0.66, 0.13), metallic=0.12, roughness=0.60,
                                            style="hazard", bump_strength=0.22, edge_wear_strength=0.68, rust_amount=0.26, ao_only_local=True)
    mat_rubber = make_stylized_bake_mat("Mat_Rubber", (0.12, 0.13, 0.15), metallic=0.04, roughness=0.80,
                                        style="metal", bump_strength=0.18, edge_wear_strength=0.18, rust_amount=0.08)
    mat_dark = make_stylized_bake_mat("Mat_DarkPanel", (0.14, 0.16, 0.20), metallic=0.30, roughness=0.60,
                                      style="metal", bump_strength=0.22, edge_wear_strength=0.80, rust_amount=0.24)
    mat_valve_red = make_stylized_bake_mat("Mat_ValveRed", (0.66, 0.16, 0.13), metallic=0.24, roughness=0.50,
                                           style="metal", bump_strength=0.22, edge_wear_strength=0.72, rust_amount=0.24)
    mat_paint_red = make_stylized_bake_mat("Mat_InstrumentRed", (0.72, 0.16, 0.13), metallic=0.16, roughness=0.50,
                                           style="metal", bump_strength=0.14, edge_wear_strength=0.50, rust_amount=0.14, ao_only_local=True)
    mat_paint_green = make_stylized_bake_mat("Mat_InstrumentGreen", (0.18, 0.54, 0.24), metallic=0.16, roughness=0.52,
                                             style="metal", bump_strength=0.14, edge_wear_strength=0.45, rust_amount=0.14, ao_only_local=True)
    mat_paint_yellow = make_stylized_bake_mat("Mat_InstrumentYellow", (0.86, 0.66, 0.12), metallic=0.14, roughness=0.56,
                                              style="metal", bump_strength=0.18, edge_wear_strength=0.60, rust_amount=0.22)
    mat_sight_glass = make_stylized_bake_mat("Mat_SightGlass", (0.34, 0.28, 0.64), metallic=0.10, roughness=0.18,
                                             style="ceramic", bump_strength=0.04, edge_wear_strength=0.10, rust_amount=0.04)

    source_bake_mats = [
        mat_iron, mat_iron_mov, mat_steel, mat_steel_mov, mat_cobalt,
        mat_stainless_static, mat_stainless_mov, mat_graphite, mat_wood,
        mat_copper, mat_copper_mov, mat_brass, mat_ceramic, mat_hazard,
        mat_hazard_mov, mat_rubber, mat_dark, mat_valve_red, mat_paint_red,
        mat_paint_green, mat_paint_yellow, mat_sight_glass,
    ]

    # Runtime-dynamic & crisp decal materials (kept OUTSIDE baked atlas)
    mat_warn_hv = make_simple_mat("Mat_WarningHV", (0.88, 0.70, 0.14), metallic=0.2, roughness=0.52)
    mat_warn_hot = make_simple_mat("Mat_WarningHot", (0.86, 0.54, 0.12), metallic=0.2, roughness=0.52)
    mat_electrolyte = make_simple_mat("Mat_ElectrolyteBath", (0.32, 0.20, 0.72), metallic=0.08, roughness=0.16,
                                      emission=(0.50, 0.28, 0.98), emission_strength=1.5)
    mat_crystal_dep = make_simple_mat("Mat_CrystalDeposit", (0.76, 0.86, 0.98), metallic=0.86, roughness=0.20,
                                      emission=(0.38, 0.50, 0.88), emission_strength=0.65)
    mat_led = make_simple_mat("Mat_StatusLed", (0.66, 0.34, 0.96), metallic=0.05, roughness=0.18,
                              emission=(0.68, 0.36, 1.00), emission_strength=1.2)
    mat_bar = make_simple_mat("Mat_ProgressBar", (0.14, 0.16, 0.22), metallic=0.1, roughness=0.28)
    mat_red = make_simple_mat("Mat_RedTerminal", (0.84, 0.18, 0.15), metallic=0.38, roughness=0.38)
    mat_blue = make_simple_mat("Mat_BlueTerminal", (0.16, 0.44, 0.86), metallic=0.38, roughness=0.38)

    bake_objs = []
    instrument_rigs = []
    unbaked_mat_names = {"Mat_StatusLed", "Mat_ProgressBar", "Mat_RedTerminal", "Mat_BlueTerminal"}
    part_mat_remap = {
        "Mat_PartHull": mat_cobalt,
        "Mat_PartIron": mat_iron,
        "Mat_PartSteel": mat_steel,
        "Mat_PartDark": mat_dark,
        "Mat_PartBrass": mat_brass,
        "Mat_PartRubber": mat_rubber,
        "Mat_PartDial": mat_ceramic,
        "Mat_PartRed": mat_paint_red,
        "Mat_PartGreen": mat_paint_green,
        "Mat_PartYellow": mat_paint_yellow,
        "Mat_StatusLed": mat_led,
        "Mat_ProgressBar": mat_bar,
        "Mat_RedTerminal": mat_red,
        "Mat_BlueTerminal": mat_blue,
    }
    hoist_motor_remap = dict(part_mat_remap)
    hoist_motor_remap["Mat_PartHull"] = mat_steel_mov
    hoist_motor_remap["Mat_PartIron"] = mat_iron_mov
    hoist_motor_remap["Mat_PartSteel"] = mat_steel_mov
    hoist_motor_remap["Mat_PartDark"] = mat_iron_mov
    hoist_motor_remap["Mat_PartBrass"] = mat_copper_mov

    # Groups of baked sub-objects that will be cleanly joined AFTER baking into single animated Unity parts
    hoist_join_parts = []
    cathode_join_parts = []
    stripper_join_parts = []

    # =========================================================================
    # 1. 3x3 Heavy Stepped Marine Skid Platform (4.20m x 4.20m), Sump Bund & Deck
    # =========================================================================
    bm_base = bmesh.new()
    add_box(bm_base, (0.0, 0.0, 0.12), (4.20, 4.20, 0.24))
    # Perimeter C-channel bumper strips (upper & lower flange ribs along all 4 sides)
    for sy in (-2.115, 2.115):
        add_box(bm_base, (0.0, sy, 0.20), (4.08, 0.036, 0.045))
        add_box(bm_base, (0.0, sy, 0.04), (4.08, 0.036, 0.045))
    for sx in (-2.115, 2.115):
        add_box(bm_base, (sx, 0.0, 0.20), (0.036, 4.08, 0.045))
        add_box(bm_base, (sx, 0.0, 0.04), (0.036, 4.08, 0.045))
    # Side vertical stiffener ribs & perimeter hex bolts
    for pos in (-1.70, -1.12, -0.56, 0.56, 1.12, 1.70):
        for sy, sgn in ((-2.115, -1.0), (2.115, 1.0)):
            add_box(bm_base, (pos, sy, 0.12), (0.045, 0.030, 0.14))
            add_bolt(bm_base, (pos, sy + sgn * 0.020, 0.12), radius=0.017, height=0.016, rot_euler=(math.pi * 0.5, 0.0, 0.0))
        for sx, sgn in ((-2.115, -1.0), (2.115, 1.0)):
            add_box(bm_base, (sx, pos, 0.12), (0.030, 0.045, 0.14))
            add_bolt(bm_base, (sx + sgn * 0.020, pos, 0.12), radius=0.017, height=0.016, rot_euler=(0.0, math.pi * 0.5, 0.0))
    # 4 corner heavy lifting/tie-down anchor pads + oversized hex anchor bolts + shackle lugs
    for sx in (-2.01, 2.01):
        for sy in (-2.01, 2.01):
            add_box(bm_base, (sx, sy, 0.275), (0.22, 0.22, 0.07))
            add_bolt(bm_base, (sx, sy, 0.320), radius=0.034, height=0.028)
            add_box(bm_base, (sx * 1.03, sy * 1.03, 0.24), (0.08, 0.08, 0.06))
    bake_objs.append(create_mesh_obj("Elec_BaseSkid", bm_base, mat_iron, smooth=False, bevel_width=0.009))

    # Reusable Waterproof Power Terminal Block (front center, matching GetCableBaseWorldPosition)
    term_baked, term_dyn = append_common_part(
        "terminal_power_block.blend",
        "Elec_PowerBlock",
        location=(0.0, -2.07, 0.26),
        material_remap=part_mat_remap,
        fallback_mat=mat_iron,
        distort=0.28,
        seed=409,
        pin_plane="bottom",
        unbaked_mat_names=unbaked_mat_names,
    )
    bake_objs.extend(term_baked)
    for dobj in term_dyn:
        if dobj.name.endswith("RedTerminal"):
            dobj.name = "Elec_RedTerminal"
        elif dobj.name.endswith("BlueTerminal"):
            dobj.name = "Elec_BlueTerminal"

    # Upper stepped steel deck plate (4.08m x 4.08m, Z: 0.24 .. 0.34) with bolted seam ribs
    bm_deck = bmesh.new()
    add_box(bm_deck, (0.0, 0.0, 0.29), (4.08, 4.08, 0.10))
    for sx in (-1.04, 0.84):
        add_box(bm_deck, (sx, 0.08, 0.344), (0.056, 3.84, 0.010))
        for ry in (-1.50, -0.90, -0.30, 0.30, 0.90, 1.50):
            add_bolt(bm_deck, (sx, ry, 0.352), radius=0.014, height=0.010)
    for sy in (-0.64, 0.94):
        add_box(bm_deck, (0.0, sy, 0.344), (3.88, 0.056, 0.010))
        for rx in (-1.65, -0.55, 0.55, 1.65):
            add_bolt(bm_deck, (rx, sy, 0.352), radius=0.014, height=0.010)
    bake_objs.append(create_mesh_obj("Elec_DeckPlate", bm_deck, mat_steel, smooth=False, bevel_width=0.007))

    # Acid-Containment Slatted Drainage Bund Grate around Central Electrolytic Bath (Z: 0.34 .. 0.37)
    bm_sump = bmesh.new()
    add_box(bm_sump, (-0.10, 0.18, 0.350), (1.92, 1.46, 0.020))
    add_box(bm_sump, (-0.10, -0.54, 0.368), (1.96, 0.044, 0.040))
    add_box(bm_sump, (-0.10,  0.90, 0.368), (1.96, 0.044, 0.040))
    add_box(bm_sump, (-1.06,  0.18, 0.368), (0.044, 1.44, 0.040))
    add_box(bm_sump, ( 0.86,  0.18, 0.368), (0.044, 1.44, 0.040))
    for gx in range(15):
        bx_g = -0.94 + gx * 0.12
        add_box(bm_sump, (bx_g, 0.18, 0.362), (0.024, 1.36, 0.014))
    bake_objs.append(create_mesh_obj("Elec_AcidSumpGrate", bm_sump, mat_dark, smooth=False, bevel_width=0.003))

    # Raft-style weathered wood walkway planks on front & right operator zone (Z: 0.34 .. 0.376)
    bm_wood = bmesh.new()
    for p in range(4):
        py = -1.64 - p * 0.115
        add_box(bm_wood, (0.15, py, 0.358), (2.96, 0.098, 0.036))
    for p in range(3):
        px = 1.74 + p * 0.115
        add_box(bm_wood, (px, -1.16, 0.358), (0.098, 1.44, 0.036))
    bake_objs.append(create_mesh_obj("Elec_WoodWalkway", bm_wood, mat_wood, smooth=False, bevel_width=0.004))

    # Iron plank tie-down straps with bolts across wood walkway
    bm_wstrap = bmesh.new()
    for sx in (-1.05, 0.15, 1.35):
        add_box(bm_wstrap, (sx, -1.81, 0.378), (0.052, 0.48, 0.010))
        for py in (-1.98, -1.64):
            add_bolt(bm_wstrap, (sx, py, 0.386), radius=0.011, height=0.009)
    for sy in (-1.66, -0.66):
        add_box(bm_wstrap, (1.855, sy, 0.378), (0.36, 0.050, 0.010))
        for px in (1.74, 1.97):
            add_bolt(bm_wstrap, (px, sy, 0.386), radius=0.011, height=0.009)
    bake_objs.append(create_mesh_obj("Elec_WalkwayStraps", bm_wstrap, mat_iron, smooth=False, bevel_width=0.002))

    # Front black/yellow hazard safety trim flanking the power terminal block
    bm_haz = bmesh.new()
    add_box(bm_haz, (-1.18, -2.065, 0.295), (1.42, 0.032, 0.082))
    add_box(bm_haz, ( 1.18, -2.065, 0.295), (1.42, 0.032, 0.082))
    bake_objs.append(create_mesh_obj("Elec_HazardTrim", bm_haz, mat_hazard, smooth=False, bevel_width=0.004))

    # Armored Deck Power Conduit (Power Block -> Control Console -> Rear-Right Rectifier Cabinet)
    bm_cond = bmesh.new()
    add_piping_run(
        bm_cond,
        [(0.24, -1.96, 0.365), (0.62, -1.96, 0.365), (0.62, -1.52, 0.365), (1.04, -1.52, 0.365)],
        radius=0.022, segs=10, elbow_radius=0.06,
    )
    add_piping_run(
        bm_cond,
        [(1.52, -1.42, 0.365), (1.96, -1.42, 0.365), (1.96, 0.96, 0.365), (1.68, 0.96, 0.365)],
        radius=0.026, segs=10, elbow_radius=0.08,
    )
    # Saddle clamps anchoring conduit to steel deck
    for cx_c, cy_c, rot_z in [(0.45, -1.96, 0.0), (0.84, -1.52, 0.0), (1.96, -0.78, math.pi * 0.5), (1.96, 0.45, math.pi * 0.5)]:
        add_box(bm_cond, (cx_c, cy_c, 0.366), (0.042, 0.080, 0.046), rot_euler=(0.0, 0.0, rot_z))
    bake_objs.append(create_mesh_obj("Elec_DeckConduit", bm_cond, mat_iron, smooth=True, split_angle_deg=40.0))

    # Rear-left tubular safety guardrail around scrubber service corner
    bm_rail = bmesh.new()
    rail_posts = [(-1.98, 0.20), (-1.98, 1.08), (-1.98, 1.96), (-1.12, 1.96), (-0.28, 1.96)]
    for rx, ry in rail_posts:
        add_box(bm_rail, (rx, ry, 0.354), (0.10, 0.10, 0.028))
        add_cyl(bm_rail, (rx, ry, 0.72), 0.020, 0.020, 0.74, segs=12)
        for bx in (-0.032, 0.032):
            add_bolt(bm_rail, (rx + bx, ry, 0.372), radius=0.008, height=0.008)
    for hz in (0.74, 1.07):
        add_piping_run(bm_rail, [(-1.98, 0.20, hz), (-1.98, 1.96, hz), (-0.28, 1.96, hz)], 0.018, segs=10, elbow_radius=0.06)
    bake_objs.append(create_mesh_obj("Elec_SafetyGuardrail", bm_rail, mat_iron, smooth=True, split_angle_deg=42.0))

    # =========================================================================
    # 2. Stage 1: Right-Side Standardized Conveyor Inlet + Acid-Leach Prep Tank
    #    Tank center: (bx = +1.34, by = -0.18), r_out = 0.56, r_in = 0.48, Z: 0.34 .. 1.50
    #    Right Inlet Portal: bx = +1.74 .. +2.10, by = -0.18, z_floor = 0.65
    # =========================================================================
    leach_cx, leach_cy = 1.34, -0.18
    leach_ro, leach_ri = 0.56, 0.48

    # 2A. Reusable High-Precision Standardized Conveyor Inlet Portal (outer mouth at bx = +2.10)
    bake_objs.extend(append_common_part(
        "conveyor_portal.blend",
        "Elec_InletPortal",
        location=(1.74, leach_cy, 0.0),
        rotation_euler=(0.0, 0.0, 0.0),
        material_remap=part_mat_remap,
        fallback_mat=mat_steel,
    ))

    # 3 Stainless inlet rollers inside the right conveyor portal (top at exact 0.650m)
    bm_in_rol = bmesh.new()
    for rx in (1.82, 1.94, 2.05):
        add_cyl(bm_in_rol, (rx, leach_cy, CONVEYOR_SURFACE_Z - 0.032), 0.032, 0.032, CONVEYOR_INNER_W - 0.03,
                segs=14, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    bake_objs.append(create_mesh_obj("Elec_InletRollers", bm_in_rol, mat_stainless_static, smooth=True, split_angle_deg=40.0))

    # 2B. Acid-Leach Tank Cobalt Enamel Cylindrical Shell (crisp EdgeSplit, ZERO ballooning!)
    bm_leach = bmesh.new()
    add_cyl(bm_leach, (leach_cx, leach_cy, 0.39), 0.550, 0.550, 0.10, segs=32)
    add_hollow_ring(bm_leach, (leach_cx, leach_cy, 0.545), leach_ro, leach_ri, 0.21, segs=32)
    # Real manifold opening facing +X (0 deg +/- 34 deg) for 0.64m wide conveyor inlet
    add_arc_ring(bm_leach, (leach_cx, leach_cy), leach_ro, leach_ri, 0.65, 1.17, 34.0, 326.0, segs=28)
    add_hollow_ring(bm_leach, (leach_cx, leach_cy, 1.335), leach_ro, leach_ri, 0.33, segs=32)
    # 4 internal acid-leaching baffle ribs welded inside tank wall
    for b_deg in (72.0, 148.0, 222.0, 294.0):
        rad = math.radians(b_deg)
        bx_f = leach_cx + (leach_ri - 0.032) * math.cos(rad)
        by_f = leach_cy + (leach_ri - 0.032) * math.sin(rad)
        add_box(bm_leach, (bx_f, by_f, 0.94), (0.072, 0.020, 0.92), rot_euler=(0.0, 0.0, rad))
    # Flanged transition throat connecting tank opening to inlet portal (bx = 1.69 .. 1.75)
    add_box(bm_leach, (1.72, leach_cy, CONVEYOR_SURFACE_Z - 0.026), (0.08, CONVEYOR_INNER_W + 0.10, 0.052))
    add_box(bm_leach, (1.72, leach_cy, CONVEYOR_SURFACE_Z + CONVEYOR_CLEAR_H + 0.026), (0.08, CONVEYOR_INNER_W + 0.10, 0.052))
    for sy_t in (leach_cy - CONVEYOR_INNER_W * 0.5 - 0.026, leach_cy + CONVEYOR_INNER_W * 0.5 + 0.026):
        add_box(bm_leach, (1.72, sy_t, CONVEYOR_SURFACE_Z + CONVEYOR_CLEAR_H * 0.5), (0.08, 0.052, CONVEYOR_CLEAR_H))
    bake_objs.append(create_mesh_obj("Elec_LeachTank", bm_leach, mat_cobalt, smooth=True, split_angle_deg=34.0))

    # 2C. Leach Tank Steel Hoops, Bolted Anchor Ring, Seam Straps, Cleanout Hatch & Curved Feed Piping
    bm_inlet = bmesh.new()
    # Bolted deck collar pads around inlet portal legs
    for sy_p in (leach_cy - 0.315, leach_cy + 0.315):
        add_box(bm_inlet, (1.90, sy_p, DECK_TOP_Z + 0.016), (0.21, 0.165, 0.032))
        for bx_p in (1.83, 1.97):
            add_bolt(bm_inlet, (bx_p, sy_p, DECK_TOP_Z + 0.038), radius=0.013, height=0.012)
    # Bolted base anchor flange ring (12 bolts)
    add_hollow_ring(bm_inlet, (leach_cx, leach_cy, DECK_TOP_Z + 0.020), 0.625, 0.552, 0.040, segs=32)
    for k in range(12):
        ang = 2.0 * math.pi * k / 12
        add_bolt(bm_inlet, (leach_cx + 0.592 * math.cos(ang), leach_cy + 0.592 * math.sin(ang), DECK_TOP_Z + 0.048), radius=0.013, height=0.012)
    # Lower & upper reinforcing hoops + wide bolted top rim flange (16 bolts)
    add_hollow_ring(bm_inlet, (leach_cx, leach_cy, 0.53), 0.592, 0.556, 0.068, segs=32)
    add_hollow_ring(bm_inlet, (leach_cx, leach_cy, 1.32), 0.592, 0.556, 0.068, segs=32)
    add_hollow_ring(bm_inlet, (leach_cx, leach_cy, 1.515), 0.596, 0.472, 0.042, segs=32)
    for k in range(16):
        ang = 2.0 * math.pi * k / 16
        add_bolt(bm_inlet, (leach_cx + 0.574 * math.cos(ang), leach_cy + 0.574 * math.sin(ang), 1.542), radius=0.011, height=0.010)
    # Vertical riveted tank seam straps at 115 deg and 245 deg
    for s_deg in (115.0, 245.0):
        rad = math.radians(s_deg)
        sx = leach_cx + 0.568 * math.cos(rad)
        sy = leach_cy + 0.568 * math.sin(rad)
        add_box(bm_inlet, (sx, sy, 0.94), (0.024, 0.088, 1.06), rot_euler=(0.0, 0.0, rad))
        for rz in (0.64, 0.84, 1.04, 1.24):
            add_bolt(bm_inlet, (leach_cx + 0.585 * math.cos(rad), leach_cy + 0.585 * math.sin(rad), rz),
                     radius=0.010, height=0.009, rot_euler=(0.0, math.pi * 0.5, rad))
    # Bolted circular cleanout manhole hatch on front-left of leach tank (215 deg)
    mh_ang = math.radians(215.0)
    mh_r = 0.568
    mh_x, mh_y = leach_cx + mh_r * math.cos(mh_ang), leach_cy + mh_r * math.sin(mh_ang)
    mh_rot = (0.0, math.pi * 0.5, mh_ang)
    add_cyl(bm_inlet, (mh_x, mh_y, 0.88), 0.145, 0.145, 0.042, segs=16, rot_euler=mh_rot)
    add_cyl(bm_inlet, (leach_cx + (mh_r + 0.028) * math.cos(mh_ang), leach_cy + (mh_r + 0.028) * math.sin(mh_ang), 0.88),
            0.120, 0.114, 0.022, segs=16, rot_euler=mh_rot)
    for k in range(6):
        ba = 2.0 * math.pi * k / 6
        local = Euler((0.0, 0.0, mh_ang), 'XYZ').to_matrix() @ Vector((0.040, 0.128 * math.cos(ba), 0.128 * math.sin(ba)))
        add_bolt(bm_inlet, (mh_x + local.x, mh_y + local.y, 0.88 + local.z), radius=0.009, height=0.009, rot_euler=mh_rot)
    # Smooth curved flanged electrolyte feed pipe from Leach Tank into Main Electrolytic Bath
    add_piping_run(
        bm_inlet,
        [(1.02, 0.28, 0.72), (0.94, 0.52, 0.72), (0.94, 0.52, 1.18), (0.71, 0.52, 1.18)],
        radius=0.056, segs=14, elbow_radius=0.10, add_flanges_at=(1, 2), add_end_flanges=True,
    )
    # Pipe support clamp stanchion on deck
    add_box(bm_inlet, (0.94, 0.52, 0.52), (0.055, 0.055, 0.36))
    add_box(bm_inlet, (0.94, 0.52, DECK_TOP_Z + 0.016), (0.12, 0.12, 0.032))
    # Top-edge acid reagent dosing pipe looping down into leach tank rim
    add_piping_run(
        bm_inlet,
        [(1.22, 0.42, 0.36), (1.22, 0.42, 1.56), (1.26, 0.24, 1.56), (1.26, 0.24, 1.38)],
        radius=0.024, segs=10, elbow_radius=0.06, add_flanges_at=(1,),
    )
    bake_objs.append(create_mesh_obj("Elec_InletAndPiping", bm_inlet, mat_steel, smooth=True, split_angle_deg=36.0))

    # Front-Right Brass Acid Sight-Level Gauge Tube on Leach Tank (at -62 deg) + Spoked Red Valve on Feed Pipe
    bm_brass = bmesh.new()
    bm_sglass = bmesh.new()
    bm_vred = bmesh.new()

    sg_ang = math.radians(-62.0)
    sg_x = leach_cx + 0.625 * math.cos(sg_ang)
    sg_y = leach_cy + 0.625 * math.sin(sg_ang)
    add_cyl(bm_sglass, (sg_x, sg_y, 0.94), 0.020, 0.020, 0.52, segs=12)
    for gz in (0.68, 1.20):
        add_cyl(bm_brass, (sg_x, sg_y, gz), 0.030, 0.030, 0.044, segs=10)
        add_pipe_segment(bm_brass, (leach_cx + 0.53 * math.cos(sg_ang), leach_cy + 0.53 * math.sin(sg_ang), gz),
                         (sg_x, sg_y, gz), 0.016, segs=8)
    for g_off in (-0.028, 0.028):
        add_cyl(bm_brass, (sg_x - g_off * math.sin(sg_ang), sg_y + g_off * math.cos(sg_ang), 0.94), 0.005, 0.005, 0.54, segs=6)

    # Spoked Red Acid-Feed Isolation Gate Valve on leach-to-bath transfer riser
    add_spoked_handwheel(bm_vred, bm_brass, (0.94, 0.66, 0.95), (-math.pi * 0.5, 0.0, 0.0), wheel_r=0.088, stem_len=0.085)

    # =========================================================================
    # 3. Rear-Right High-Current DC Silicon Rectifier Transformer & Busbars
    #    Center: (bx = +1.22, by = +1.42)
    # =========================================================================
    tx_x, tx_y = 1.22, 1.42
    bm_tx = bmesh.new()
    # Heavy bolted channel base plinth (Z: 0.34 .. 0.45)
    add_box(bm_tx, (tx_x, tx_y, 0.395), (1.26, 0.98, 0.11))
    for bx_t in (tx_x - 0.56, tx_x, tx_x + 0.56):
        for by_t in (tx_y - 0.44, tx_y + 0.44):
            add_bolt(bm_tx, (bx_t, by_t, 0.458), radius=0.015, height=0.014)
    # Main oil-cooled rectifier cabinet (Z: 0.45 .. 1.48)
    add_box(bm_tx, (tx_x, tx_y, 0.965), (1.02, 0.78, 1.03))
    # Corner vertical angle-iron reinforcement strips
    for sx in (-0.505, 0.505):
        for sy in (-0.385, 0.385):
            add_box(bm_tx, (tx_x + sx, tx_y + sy, 0.965), (0.046, 0.046, 1.02))
    # 7 cooling radiator fin banks on front (-Y) and back (+Y) + upper/lower oil header manifolds!
    for sy_fin, sgn in ((tx_y - 0.445, -1.0), (tx_y + 0.445, 1.0)):
        # Upper & lower horizontal oil manifold pipes tying all 7 fins into tank
        add_cyl(bm_tx, (tx_x, sy_fin, 1.33), 0.026, 0.026, 0.94, segs=12, rot_euler=(0.0, math.pi * 0.5, 0.0))
        add_cyl(bm_tx, (tx_x, sy_fin, 0.59), 0.026, 0.026, 0.94, segs=12, rot_euler=(0.0, math.pi * 0.5, 0.0))
        for i in range(7):
            fx = tx_x - 0.42 + i * 0.14
            add_box(bm_tx, (fx, sy_fin, 0.96), (0.028, 0.11, 0.82))
            # Short top & bottom stub connections to tank wall
            add_box(bm_tx, (fx, tx_y + sgn * 0.405, 1.33), (0.024, 0.05, 0.045))
            add_box(bm_tx, (fx, tx_y + sgn * 0.405, 0.59), (0.024, 0.05, 0.045))
    # Right-side recessed access inspection door with hinges & latch handle
    add_box(bm_tx, (tx_x + 0.518, tx_y, 0.96), (0.022, 0.52, 0.66))
    for hz in (0.76, 1.16):
        add_cyl(bm_tx, (tx_x + 0.534, tx_y + 0.26, hz), 0.012, 0.012, 0.056, segs=8)
    add_box(bm_tx, (tx_x + 0.540, tx_y - 0.20, 0.96), (0.024, 0.032, 0.11))
    # Top bolted cover flange (Z: 1.48 .. 1.54) with 14 perimeter bolts
    add_box(bm_tx, (tx_x, tx_y, 1.51), (1.10, 0.86, 0.06))
    for k in range(5):
        bx_f = tx_x - 0.48 + k * 0.24
        for by_f in (tx_y - 0.39, tx_y + 0.39):
            add_bolt(bm_tx, (bx_f, by_f, 1.548), radius=0.012, height=0.011)
    for by_f in (tx_y - 0.14, tx_y + 0.14):
        for bx_f in (tx_x - 0.51, tx_x + 0.51):
            add_bolt(bm_tx, (bx_f, by_f, 1.548), radius=0.012, height=0.011)
    # Top horizontal oil conservator cylinder + bolted end caps + saddle brackets + Buchholz feed pipe
    add_cyl(bm_tx, (tx_x, tx_y + 0.22, 1.76), 0.155, 0.155, 0.76, segs=22, rot_euler=(0.0, math.pi * 0.5, 0.0))
    for ex in (tx_x - 0.385, tx_x + 0.385):
        add_cyl(bm_tx, (ex, tx_y + 0.22, 1.76), 0.168, 0.168, 0.028, segs=22, rot_euler=(0.0, math.pi * 0.5, 0.0))
    for sx in (tx_x - 0.22, tx_x + 0.22):
        add_box(bm_tx, (sx, tx_y + 0.22, 1.60), (0.048, 0.14, 0.16))
        add_box(bm_tx, (sx, tx_y + 0.22, 1.55), (0.10, 0.20, 0.024))
    # Buchholz relay pipe connecting conservator bottom to transformer lid
    add_piping_run(bm_tx, [(tx_x - 0.06, tx_y + 0.22, 1.62), (tx_x - 0.06, tx_y + 0.06, 1.62), (tx_x - 0.06, tx_y + 0.06, 1.53)],
                   radius=0.026, segs=10, elbow_radius=0.05)
    # Breather gooseneck pipe down right end of conservator
    add_piping_run(bm_tx, [(tx_x + 0.39, tx_y + 0.22, 1.76), (tx_x + 0.48, tx_y + 0.22, 1.76), (tx_x + 0.48, tx_y + 0.22, 1.48)],
                   radius=0.016, segs=8, elbow_radius=0.04)

    # Brass oil sight glass on conservator left end + silica-gel breather jar on right + bottom drain valve
    add_cyl(bm_sglass, (tx_x - 0.402, tx_y + 0.22, 1.76), 0.065, 0.065, 0.014, segs=16, rot_euler=(0.0, math.pi * 0.5, 0.0))
    add_cyl(bm_brass, (tx_x - 0.400, tx_y + 0.22, 1.76), 0.078, 0.078, 0.010, segs=16, rot_euler=(0.0, math.pi * 0.5, 0.0))
    add_cyl(bm_sglass, (tx_x + 0.48, tx_y + 0.22, 1.42), 0.036, 0.034, 0.11, segs=12)
    add_cyl(bm_brass, (tx_x + 0.48, tx_y + 0.22, 1.48), 0.040, 0.040, 0.024, segs=12)
    add_cyl(bm_brass, (tx_x + 0.48, tx_y + 0.22, 1.36), 0.040, 0.034, 0.024, segs=12)
    # Bottom oil drain spigot on right side
    add_cyl(bm_brass, (tx_x + 0.54, tx_y - 0.24, 0.54), 0.022, 0.022, 0.08, segs=10, rot_euler=(0.0, math.pi * 0.5, 0.0))
    add_cyl(bm_brass, (tx_x + 0.58, tx_y - 0.24, 0.58), 0.016, 0.016, 0.05, segs=8)

    # 3 Porcelain High-Voltage AC Bushings on top of rectifier + Busbar ceramic standoff insulators
    bm_cer = bmesh.new()
    for bx_b in (tx_x - 0.30, tx_x, tx_x + 0.30):
        add_ceramic_bushing(bm_cer, bm_brass, bm_tx, bx_b, tx_y - 0.18, 1.54, height=0.38)
    # Ribbed ceramic standoff insulators supporting the twin DC busbars along bath front & rear rims
    for ix in (-0.82, -0.34, 0.14, 0.62):
        for iy in (0.76, -0.40):
            add_cyl(bm_cer, (ix, iy, 1.385), 0.040, 0.034, 0.082, segs=14)
            add_cyl(bm_cer, (ix, iy, 1.375), 0.052, 0.048, 0.018, segs=14)
            add_cyl(bm_cer, (ix, iy, 1.402), 0.050, 0.046, 0.018, segs=14)
            add_cyl(bm_tx, (ix, iy, 1.345), 0.050, 0.050, 0.016, segs=12)
    # Extra ceramic support insulators seated squarely on bath right rim under elevated (-) DC busbar (bx = 0.68)
    for iy_sup in (0.64, 0.18, -0.22):
        add_cyl(bm_cer, (0.68, iy_sup, 1.475), 0.036, 0.032, 0.155, segs=14)
        add_cyl(bm_cer, (0.68, iy_sup, 1.455), 0.048, 0.048, 0.018, segs=14)
        add_cyl(bm_cer, (0.68, iy_sup, 1.495), 0.048, 0.048, 0.018, segs=14)
        add_cyl(bm_tx, (0.68, iy_sup, 1.365), 0.048, 0.048, 0.030, segs=12)
    # Ceramic pass-through insulator bushing on rectifier top lid for (-) DC busbar exit
    add_cyl(bm_cer, (0.88, 1.12, 1.545), 0.048, 0.042, 0.048, segs=14)
    bake_objs.append(create_mesh_obj("Elec_RectifierUnit", bm_tx, mat_iron, smooth=True, bevel_width=0.005, split_angle_deg=36.0))
    bake_objs.append(create_mesh_obj("Elec_CeramicInsulators", bm_cer, mat_ceramic, smooth=True, split_angle_deg=34.0))

    # Heavy Laminated Twin-Bar Copper DC Busbars (Rectifier -> Electrolytic Bath Anode/Cathode Collector Bars)
    # Routed cleanly along bath right wall (bx = 0.68) so it has generous clearance from Leach Tank rim!
    bm_bus = bmesh.new()
    # Positive (+) DC busbar: Rectifier -> Rear Anode Busbar (by = +0.76, bz = 1.45), twin laminated bars
    for off_z in (-0.022, 0.022):
        add_box(bm_bus, (0.58, 1.24, 1.45 + off_z), (0.30, 0.056, 0.028))
        add_box(bm_bus, (0.48, 1.00, 1.45 + off_z), (0.064, 0.54, 0.028))
        add_box(bm_bus, (-0.11, 0.76, 1.45 + off_z), (1.66, 0.064, 0.028))
    # Negative (-) DC busbar: Rectifier -> Elevated bridge along bath right rim (bx = 0.68) -> Front Cathode Bar (by = -0.40)
    for off_z in (-0.022, 0.022):
        add_box(bm_bus, (0.78, 1.12, 1.58 + off_z), (0.26, 0.058, 0.028))
        add_box(bm_bus, (0.68, 0.36, 1.58 + off_z), (0.064, 1.58, 0.028))
        add_box(bm_bus, (-0.11, -0.40, 1.45 + off_z), (1.66, 0.064, 0.028))
    # Vertical drop connecting elevated (-) bridge down to front cathode bar at (0.68, -0.40)
    for off_x in (-0.018, 0.018):
        add_box(bm_bus, (0.68 + off_x, -0.40, 1.515), (0.024, 0.064, 0.20))
    # Bolted busbar spacer blocks & brass splice clamps along collector bars
    for cx_b in (-0.82, -0.34, 0.14, 0.62):
        for cy_b in (0.76, -0.40):
            add_box(bm_brass, (cx_b, cy_b, 1.45), (0.062, 0.084, 0.088))
            add_bolt(bm_brass, (cx_b, cy_b, 1.500), radius=0.013, height=0.012)
    # Heavy bolted terminal clamp plates where busbars exit rectifier cabinet & turn corners
    add_box(bm_brass, (0.71, 1.24, 1.45), (0.055, 0.12, 0.12))
    add_box(bm_brass, (0.88, 1.12, 1.575), (0.075, 0.095, 0.095))
    add_box(bm_brass, (0.68, 1.12, 1.58), (0.095, 0.095, 0.092))
    add_box(bm_brass, (0.48, 0.76, 1.45), (0.095, 0.095, 0.092))
    add_box(bm_brass, (0.68, -0.40, 1.45), (0.095, 0.095, 0.092))
    # Flexible copper jumper straps linking the 3 HV bushings together at top (industrial 3-phase bridge)
    add_box(bm_bus, (tx_x, tx_y - 0.204, 1.98), (0.64, 0.014, 0.024))
    bake_objs.append(create_mesh_obj("Elec_CopperBusbars", bm_bus, mat_copper, smooth=False, bevel_width=0.003))

    # =========================================================================
    # 4. Stage 2: Main Multi-Cell Electrolytic Bath & Overhead Harvesting Crane
    #    Bath center: (bx = -0.10, by = +0.18), X: -0.96 .. +0.76, Y: -0.44 .. +0.80, Z: 0.34 .. 1.34
    # =========================================================================
    bath_cx, bath_cy = -0.10, 0.18

    # 4A. Open-Top Acid-Resistant Electrolytic Bath Tank with Reinforced Sight-Window
    bm_bath = bmesh.new()
    # Bottom floor slab (Z: 0.34 .. 0.48) + bolted base perimeter flange
    add_box(bm_bath, (bath_cx, bath_cy, 0.41), (1.72, 1.24, 0.14))
    add_box(bm_bath, (bath_cx, bath_cy, DECK_TOP_Z + 0.022), (1.84, 1.36, 0.044))
    for bx_a in (-0.98, -0.54, -0.10, 0.34, 0.78):
        for by_a in (-0.48, 0.84):
            add_bolt(bm_bath, (bx_a, by_a, DECK_TOP_Z + 0.050), radius=0.014, height=0.012)
    # Left & Right tank walls (Z: 0.48 .. 1.34)
    add_box(bm_bath, (-0.91, bath_cy, 0.91), (0.10, 1.24, 0.86))
    add_box(bm_bath, ( 0.71, bath_cy, 0.91), (0.10, 1.24, 0.86))
    # Rear tank wall (by = +0.75, Z: 0.48 .. 1.34)
    add_box(bm_bath, (bath_cx, 0.75, 0.91), (1.52, 0.10, 0.86))
    # Front tank wall with REAL open sight-window cutout (X: -0.52 .. +0.32, Z: 0.72 .. 1.18)
    add_box(bm_bath, (bath_cx, -0.39, 0.60), (1.52, 0.10, 0.24))
    add_box(bm_bath, (bath_cx, -0.39, 1.26), (1.52, 0.10, 0.16))
    add_box(bm_bath, (-0.70, -0.39, 0.95), (0.36, 0.10, 0.46))
    add_box(bm_bath, ( 0.50, -0.39, 0.95), (0.36, 0.10, 0.46))
    # Folded overhanging acid-drip lip around top of all 4 tank walls (Z: 1.32 .. 1.35)
    add_box(bm_bath, (bath_cx, -0.40, 1.335), (1.80, 0.15, 0.036))
    add_box(bm_bath, (bath_cx,  0.76, 1.335), (1.80, 0.15, 0.036))
    add_box(bm_bath, (-0.92, bath_cy, 1.335), (0.15, 1.30, 0.036))
    add_box(bm_bath, ( 0.72, bath_cy, 1.335), (0.15, 1.30, 0.036))
    # External vertical structural I-stiffener ribs along front & back walls + horizontal mid-belt
    for rx in (-0.90, -0.54, 0.34, 0.70):
        add_box(bm_bath, (rx, -0.462, 0.88), (0.068, 0.044, 0.88))
        add_box(bm_bath, (rx,  0.822, 0.88), (0.068, 0.044, 0.88))
    for ry in (-0.18, 0.18, 0.54):
        add_box(bm_bath, (-0.982, ry, 0.88), (0.044, 0.064, 0.88))
        add_box(bm_bath, ( 0.782, ry, 0.88), (0.044, 0.064, 0.88))
    # Heavy horizontal reinforcing girth band along rear & side walls
    add_box(bm_bath, (bath_cx, 0.818, 0.88), (1.76, 0.036, 0.065))
    add_box(bm_bath, (-0.978, bath_cy, 0.88), (0.036, 1.28, 0.065))
    add_box(bm_bath, ( 0.778, bath_cy, 0.88), (0.036, 1.28, 0.065))
    # Chunky hex rivets along top & bottom front tank rim
    for r_i in range(9):
        rx_r = -0.82 + r_i * 0.18
        add_bolt(bm_bath, (rx_r, -0.452, 1.285), radius=0.012, height=0.012, rot_euler=(math.pi * 0.5, 0.0, 0.0))
        add_bolt(bm_bath, (rx_r, -0.452, 0.535), radius=0.012, height=0.012, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    bake_objs.append(create_mesh_obj("Elec_ElectrolyticBath", bm_bath, mat_cobalt, smooth=False, bevel_width=0.005))

    # Bolted Stainless Sight-Window Bezel Frame, Protective Mullion Bars & Rubber Gasket Seal!
    bm_win_frame = bmesh.new()
    bm_win_gasket = bmesh.new()
    # Outer stainless frame flanking sight window (X: -0.52 .. +0.32, Z: 0.72 .. 1.18)
    add_box(bm_win_frame, (-0.10, -0.452, 1.205), (0.94, 0.034, 0.056))
    add_box(bm_win_frame, (-0.10, -0.452, 0.695), (0.94, 0.034, 0.056))
    add_box(bm_win_frame, (-0.545, -0.452, 0.95), (0.056, 0.034, 0.46))
    add_box(bm_win_frame, ( 0.345, -0.452, 0.95), (0.056, 0.034, 0.46))
    # 2 slim stainless protective guard bars across glass (so glowing purple liquid stays super visible!)
    for mx in (-0.24, 0.04):
        add_cyl(bm_win_frame, (mx, -0.456, 0.95), 0.011, 0.011, 0.46, segs=10)
    # 12 stainless hex flange bolts around sight-glass bezel
    for bx_w in (-0.545, -0.32, -0.10, 0.12, 0.345):
        add_bolt(bm_win_frame, (bx_w, -0.474, 1.205), radius=0.010, height=0.010, rot_euler=(math.pi * 0.5, 0.0, 0.0))
        add_bolt(bm_win_frame, (bx_w, -0.474, 0.695), radius=0.010, height=0.010, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    for bz_w in (0.85, 1.05):
        add_bolt(bm_win_frame, (-0.545, -0.474, bz_w), radius=0.010, height=0.010, rot_euler=(math.pi * 0.5, 0.0, 0.0))
        add_bolt(bm_win_frame, ( 0.345, -0.474, bz_w), radius=0.010, height=0.010, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    # Black vulcanized acid-proof rubber gasket lining inner window edge
    add_box(bm_win_gasket, (-0.10, -0.436, 1.182), (0.86, 0.042, 0.020))
    add_box(bm_win_gasket, (-0.10, -0.436, 0.718), (0.86, 0.042, 0.020))
    add_box(bm_win_gasket, (-0.522, -0.436, 0.95), (0.020, 0.042, 0.45))
    add_box(bm_win_gasket, ( 0.322, -0.436, 0.95), (0.020, 0.042, 0.45))
    bake_objs.append(create_mesh_obj("Elec_SightWindowFrame", bm_win_frame, mat_stainless_static, smooth=True, bevel_width=0.002, split_angle_deg=36.0))
    bake_objs.append(create_mesh_obj("Elec_SightWindowGasket", bm_win_gasket, mat_rubber, smooth=False, bevel_width=0.002))

    # 4B. Internal Glowing Electrolyte Liquid Volume (UNBAKED dynamic -> chamberGlowRenderer!)
    bm_liq = bmesh.new()
    add_box(bm_liq, (bath_cx, bath_cy, 0.85), (1.50, 1.06, 0.74))
    create_mesh_obj("Elec_ElectrolyteBath", bm_liq, mat_electrolyte, smooth=False)

    # 4C. 6 Stationary Graphite/Lead Anode Plates + Copper Hanger Bars resting on Rear (+) Busbar
    bm_anodes = bmesh.new()
    bm_anode_bars = bmesh.new()
    for a in range(6):
        ax = -0.72 + a * 0.248
        # Chamfered graphite anode slab with subtle electrolyte circulation notches
        add_box(bm_anodes, (ax, bath_cy + 0.02, 0.91), (0.038, 0.90, 0.78))
        add_box(bm_anodes, (ax, bath_cy + 0.02, 1.32), (0.048, 0.94, 0.045))
        # Copper anode hanger bar extending onto rear (+) busbar & insulated ceramic front seat
        add_box(bm_anode_bars, (ax, 0.24, 1.395), (0.030, 1.12, 0.036))
        add_box(bm_anode_bars, (ax, 0.76, 1.435), (0.048, 0.088, 0.045))
        add_bolt(bm_anode_bars, (ax, 0.76, 1.464), radius=0.010, height=0.010)
    bake_objs.append(create_mesh_obj("Elec_AnodePlates", bm_anodes, mat_graphite, smooth=False, bevel_width=0.003))
    bake_objs.append(create_mesh_obj("Elec_AnodeCopperBars", bm_anode_bars, mat_copper, smooth=False, bevel_width=0.002))

    # 4D. Heavy 4-Column Structural I-Beam Overhead Traveling Gantry Crane Frame
    bm_gantry = bmesh.new()
    bm_rails = bmesh.new()
    g_xs = (-1.04, 0.84)
    g_ys = (-1.34, 0.88)
    for gx in g_xs:
        for gy in g_ys:
            # True H/I-beam column (Z: 0.34 .. 2.72)
            add_ibeam_z(bm_gantry, gx, gy, DECK_TOP_Z + 0.036, 2.72, 0.145, 0.145, flange_t=0.024, web_t=0.022)
            # Bolted heavy deck baseplate + 4 anchor hex bolts + base gussets
            add_box(bm_gantry, (gx, gy, DECK_TOP_Z + 0.020), (0.26, 0.26, 0.040))
            for ox in (-0.095, 0.095):
                for oy in (-0.095, 0.095):
                    add_bolt(bm_gantry, (gx + ox, gy + oy, DECK_TOP_Z + 0.046), radius=0.013, height=0.012)
            # Column base gussets
            sgn_y = 1.0 if gy < 0 else -1.0
            add_gusset_yz(bm_gantry, (gx, gy + sgn_y * 0.072, DECK_TOP_Z + 0.040), sgn_y * 0.085, 0.16, 0.020)
        # Longitudinal crane I-beam runway girder along Y (Z = 2.78)
        add_ibeam_y(bm_gantry, gx, -1.44, 0.98, 2.78, 0.145, 0.16, flange_t=0.024, web_t=0.022)
        # Machined steel crane track rail sitting on top of runway girder (Z = 2.86 .. 2.89)
        add_box(bm_rails, (gx, -0.23, 2.875), (0.046, 2.38, 0.030))
        # End-of-travel steel bumper stops at front (-1.33) & rear (+0.87)
        for by_stop in (-1.36, 0.90):
            add_box(bm_gantry, (gx, by_stop, 2.91), (0.11, 0.06, 0.08))
        # Structural diagonal knee braces + triangular gusset plates at column tops
        add_box(bm_gantry, (gx, -1.14, 2.52), (0.068, 0.44, 0.068), rot_euler=(math.radians(45), 0.0, 0.0))
        add_box(bm_gantry, (gx,  0.68, 2.52), (0.068, 0.44, 0.068), rot_euler=(math.radians(-45), 0.0, 0.0))
        add_gusset_yz(bm_gantry, (gx, -1.27, 2.70), 0.24, -0.24, 0.022)
        add_gusset_yz(bm_gantry, (gx,  0.81, 2.70), -0.24, -0.24, 0.022)
    # Front & Back top I-beam cross-ties (Z = 2.86) + corner X-Z gussets
    for gy in g_ys:
        add_ibeam_x(bm_gantry, -1.11, 0.91, gy, 2.86, 0.12, 0.12, flange_t=0.022, web_t=0.020)
        add_gusset_xz(bm_gantry, (-0.97, gy, 2.80), 0.20, -0.20, 0.022)
        add_gusset_xz(bm_gantry, ( 0.77, gy, 2.80), -0.20, -0.20, 0.022)
    # Top beacon mounting pedestal plate on rear cross-tie at (bath_cx, 0.88, 2.92)
    add_box(bm_gantry, (bath_cx, 0.88, 2.928), (0.20, 0.20, 0.024))
    for ox in (-0.075, 0.075):
        for oy in (-0.075, 0.075):
            add_bolt(bm_gantry, (bath_cx + ox, 0.88 + oy, 2.944), radius=0.008, height=0.008)
    # Festoon power C-track along outer right runway girder (bx = +0.96, Z = 2.74)
    add_box(bm_gantry, (0.955, -0.23, 2.74), (0.044, 2.26, 0.044))
    for fy in (-1.20, -0.55, 0.10, 0.75):
        add_box(bm_gantry, (0.90, fy, 2.74), (0.10, 0.036, 0.036))
    bake_objs.append(create_mesh_obj("Elec_CraneGantry", bm_gantry, mat_iron, smooth=False, bevel_width=0.005))
    bake_objs.append(create_mesh_obj("Elec_CraneRails", bm_rails, mat_steel, smooth=False, bevel_width=0.003))

    # Looped rubber festoon power cable hanging along right runway girder
    bm_festoon = bmesh.new()
    festoon_pts = []
    for seg_i in range(4):
        y0 = 0.78 - seg_i * 0.42
        y1 = y0 - 0.42
        for k in range(7):
            t = k / 6.0
            yy = y0 + (y1 - y0) * t
            zz = 2.68 - 0.18 * math.sin(math.pi * t)
            if seg_i > 0 and k == 0:
                continue
            festoon_pts.append((0.965, yy, zz))
    add_piping_run(bm_festoon, festoon_pts, radius=0.015, segs=8, elbow_radius=0.03)
    bake_objs.append(create_mesh_obj("Elec_FestoonCable", bm_festoon, mat_rubber, smooth=True, split_angle_deg=45.0))

    # Reusable Top Warning Beacon Light mounted cleanly on rear cross-tie pedestal (Elec_StatusLed!)
    beac_baked, beac_dyn = append_common_part(
        "beacon_warning_light.blend",
        "Elec_Beacon",
        location=(bath_cx, 0.88, 2.94),
        scale=(1.08, 1.08, 1.08),
        material_remap=part_mat_remap,
        fallback_mat=mat_iron,
        distort=0.14,
        seed=412,
        pin_plane="bottom",
        unbaked_mat_names=unbaked_mat_names,
    )
    bake_objs.extend(beac_baked)
    for dobj in beac_dyn:
        if dobj.name.endswith("Lens") or dobj.name.endswith("StatusLed"):
            dobj.name = "Elec_StatusLed"

    # 4E. Animated Overhead Hoist Carriage (multi-material baked with ao_only_local=True -> joined into Elec_HoistCarriage!)
    bm_hoist_y = bmesh.new()
    # Twin-girder hazard-yellow bridge beams spanning X between crane rails at (by = bath_cy, bz = 2.66)
    for sy_g in (bath_cy - 0.125, bath_cy + 0.125):
        add_ibeam_x(bm_hoist_y, -1.00, 0.80, sy_g, 2.66, 0.088, 0.165, flange_t=0.022, web_t=0.020)
    # Cross-tie gusset plates linking the twin girders
    for gx_t in (-0.68, 0.48):
        add_box(bm_hoist_y, (gx_t, bath_cy, 2.68), (0.048, 0.24, 0.12))
    # Winch trolley side housing cheeks (yellow safety shroud)
    for wx_s in (bath_cx - 0.34, bath_cx + 0.34):
        add_box(bm_hoist_y, (wx_s, bath_cy, 2.52), (0.044, 0.34, 0.26))
    obj_hoist_y = create_mesh_obj("Elec_HoistCarriage", bm_hoist_y, mat_hazard_mov, smooth=False, bevel_width=0.004)
    bake_objs.append(obj_hoist_y)
    hoist_join_parts.append(obj_hoist_y)

    bm_hoist_i = bmesh.new()
    # End wheel bogie trucks riding cleanly on the twin rails (gx = -1.04, +0.84)
    for gx in g_xs:
        add_box(bm_hoist_i, (gx, bath_cy, 2.75), (0.21, 0.48, 0.12))
        add_box(bm_hoist_i, (gx, bath_cy, 2.66), (0.18, 0.36, 0.08))
        # Bogie side rail-sweep guards & 2 flanged steel crane wheels per bogie resting on Z=2.89 rail!
        for wy in (bath_cy - 0.16, bath_cy + 0.16):
            add_cyl(bm_hoist_i, (gx, wy, 2.93), 0.056, 0.056, 0.052, segs=16, rot_euler=(0.0, math.pi * 0.5, 0.0))
            # Wheel flanges
            for fx_w in (-0.032, 0.032):
                add_cyl(bm_hoist_i, (gx + fx_w, wy, 2.93), 0.068, 0.068, 0.012, segs=16, rot_euler=(0.0, math.pi * 0.5, 0.0))
            # Bogie wheel axle stub & bearing cap
            add_cyl(bm_hoist_i, (gx, wy, 2.93), 0.022, 0.022, 0.18, segs=10, rot_euler=(0.0, math.pi * 0.5, 0.0))
        # Bogie side plates enclosing wheels
        for fx_p in (-0.085, 0.085):
            add_box(bm_hoist_i, (gx + fx_p, bath_cy, 2.86), (0.024, 0.44, 0.17))
    # Winch reduction gearbox & magnetic brake drum next to cable drum
    add_box(bm_hoist_i, (bath_cx + 0.40, bath_cy, 2.52), (0.13, 0.24, 0.24))
    add_cyl(bm_hoist_i, (bath_cx - 0.40, bath_cy, 2.52), 0.095, 0.095, 0.11, segs=16, rot_euler=(0.0, math.pi * 0.5, 0.0))
    # Cable guide sheave blocks under winch drum (matching twin hoist rods at hx = -0.54, +0.34)
    for hx in (-0.54, 0.34):
        add_cyl(bm_hoist_i, (hx, bath_cy, 2.56), 0.064, 0.064, 0.038, segs=14, rot_euler=(math.pi * 0.5, 0.0, 0.0))
        add_box(bm_hoist_i, (hx, bath_cy, 2.60), (0.095, 0.10, 0.085))
    obj_hoist_i = create_mesh_obj("Elec_HoistBogies", bm_hoist_i, mat_iron_mov, smooth=True, bevel_width=0.003, split_angle_deg=36.0)
    bake_objs.append(obj_hoist_i)
    hoist_join_parts.append(obj_hoist_i)

    bm_hoist_drum = bmesh.new()
    # Grooved stainless steel hoist winch drum
    add_cyl(bm_hoist_drum, (bath_cx, bath_cy, 2.52), 0.115, 0.115, 0.62, segs=22, rot_euler=(0.0, math.pi * 0.5, 0.0))
    for dx_f in (-0.30, 0.30):
        add_cyl(bm_hoist_drum, (bath_cx + dx_f, bath_cy, 2.52), 0.148, 0.148, 0.024, segs=22, rot_euler=(0.0, math.pi * 0.5, 0.0))
    # Ribbed wire-rope wraps along drum surface
    for w_i in range(11):
        wx_r = bath_cx - 0.25 + w_i * 0.050
        add_cyl(bm_hoist_drum, (wx_r, bath_cy, 2.52), 0.123, 0.123, 0.022, segs=20, rot_euler=(0.0, math.pi * 0.5, 0.0))
    obj_hoist_d = create_mesh_obj("Elec_HoistDrum", bm_hoist_drum, mat_stainless_mov, smooth=True, split_angle_deg=36.0)
    bake_objs.append(obj_hoist_d)
    hoist_join_parts.append(obj_hoist_d)

    # Compact Reusable Electric Hoist Motor mounted on gearbox side (shaft pointing -X into gearbox)
    hm_parts = append_common_part(
        "electric_motor.blend",
        "Elec_HoistMotor",
        location=(bath_cx + 0.56, bath_cy, 2.52),
        rotation_euler=(0.0, 0.0, math.pi * 0.5),
        scale=(0.56, 0.56, 0.56),
        material_remap=hoist_motor_remap,
        fallback_mat=mat_steel_mov,
        distort=0.14,
        seed=420,
    )
    bake_objs.extend(hm_parts)
    hoist_join_parts.extend(hm_parts)

    # 4F. Animated Harvestable Cathode Rack (multi-material baked with ao_only_local=True -> joined into Elec_CathodeRack!)
    # Note: Cathode plate Y length = 0.68m so when translated to stripper (by = -1.08), it fits cleanly inside stripper walls!
    bm_cath_ss = bmesh.new()
    # Heavy machined stainless top lifting spreader I-beam at Z = 1.56
    add_ibeam_x(bm_cath_ss, -0.82, 0.62, bath_cy, 1.56, 0.11, 0.095, flange_t=0.018, web_t=0.018)
    # 5 interleaved stainless starter cathode plates (centered between the 6 stationary anodes)
    for c in range(5):
        cx_c = -0.596 + c * 0.248
        add_box(bm_cath_ss, (cx_c, bath_cy, 0.98), (0.022, 0.68, 0.80))
        # Reinforced stainless top hanger ears & side edge stiffener strips
        add_box(bm_cath_ss, (cx_c, bath_cy - 0.22, 1.44), (0.030, 0.10, 0.14))
        add_box(bm_cath_ss, (cx_c, bath_cy + 0.22, 1.44), (0.030, 0.10, 0.14))
        add_box(bm_cath_ss, (cx_c, bath_cy - 0.34, 0.98), (0.028, 0.018, 0.80))
        add_box(bm_cath_ss, (cx_c, bath_cy + 0.34, 0.98), (0.028, 0.018, 0.80))
    obj_cath_ss = create_mesh_obj("Elec_CathodeRack", bm_cath_ss, mat_stainless_mov, smooth=False, bevel_width=0.002)
    bake_objs.append(obj_cath_ss)
    cathode_join_parts.append(obj_cath_ss)

    bm_cath_cu = bmesh.new()
    # Copper cathode contact hanger bars spanning across bath onto front (-) cathode busbar (by = -0.40)
    for c in range(5):
        cx_c = -0.596 + c * 0.248
        add_box(bm_cath_cu, (cx_c, bath_cy - 0.10, 1.475), (0.034, 1.06, 0.034))
        # Bolted clevis hooks linking hanger bar up to lifting spreader beam
        add_box(bm_cath_cu, (cx_c, bath_cy, 1.515), (0.044, 0.14, 0.044))
    obj_cath_cu = create_mesh_obj("Elec_CathodeCopperBars", bm_cath_cu, mat_copper_mov, smooth=False, bevel_width=0.002)
    bake_objs.append(obj_cath_cu)
    cathode_join_parts.append(obj_cath_cu)

    bm_cath_rig = bmesh.new()
    # Twin vertical wire-rope hoist cables, forged lifting clevis shackles & bottom hook blocks
    for hx in (-0.54, 0.34):
        add_cyl(bm_cath_rig, (hx, bath_cy, 2.06), 0.014, 0.014, 0.88, segs=10)
        add_box(bm_cath_rig, (hx, bath_cy, 1.635), (0.092, 0.14, 0.072))
        add_cyl(bm_cath_rig, (hx, bath_cy, 1.65), 0.022, 0.022, 0.16, segs=10, rot_euler=(math.pi * 0.5, 0.0, 0.0))
        add_cyl(bm_cath_rig, (hx, bath_cy, 1.695), 0.028, 0.024, 0.055, segs=10)
    obj_cath_rig = create_mesh_obj("Elec_CathodeHoistRig", bm_cath_rig, mat_iron_mov, smooth=True, split_angle_deg=38.0)
    bake_objs.append(obj_cath_rig)
    cathode_join_parts.append(obj_cath_rig)

    # 4G. Animated Electrodeposited Crystalline Crusts on the 5 Cathode Plates (UNBAKED dynamic -> glowing dendritic facets!)
    bm_crys = bmesh.new()
    for c in range(5):
        cx_c = -0.596 + c * 0.248
        for side_sgn in (-1.0, 1.0):
            # Base crystalline deposit sheet
            add_box(bm_crys, (cx_c + side_sgn * 0.020, bath_cy, 0.90), (0.016, 0.58, 0.54))
            # Multi-faceted stepped dendritic crystal nodules protruding across plate face
            for row, rz in enumerate((0.72, 0.89, 1.06)):
                for col, ry in enumerate((-0.18, 0.0, 0.18)):
                    ang_x = math.radians(((c * 19 + row * 27 + col * 37) % 50) - 25)
                    ang_z = math.radians(side_sgn * (8.0 + ((c + row + col) % 3) * 5.0))
                    thick = 0.020 + ((c + row + col) % 2) * 0.010
                    add_box(
                        bm_crys,
                        (cx_c + side_sgn * (0.026 + thick * 0.3), bath_cy + ry + (row - 1) * 0.025, rz),
                        (thick, 0.11, 0.12),
                        rot_euler=(ang_x, 0.0, ang_z),
                    )
    create_mesh_obj("Elec_CathodeCrystals", bm_crys, mat_crystal_dep, smooth=False, bevel_width=0.003)

    # =========================================================================
    # 5. Rear-Left Acid-Mist Wet Packed-Bed Scrubber Tower & Fume Suction Duct
    #    Center: (bx = -1.52, by = +1.34), open top mouth exact Z = 2.86 for elecMistPS!
    # =========================================================================
    sc_cx, sc_cy = -1.52, 1.34

    # 5A. Main Cylindrical Scrubber Tower Shell & Tapered Exhaust Hood (crisp EdgeSplit!)
    bm_scrub = bmesh.new()
    # Lower bolted base skirt + main vertical body (Z: 0.44 .. 2.38, r_out=0.44, r_in=0.38)
    add_cyl(bm_scrub, (sc_cx, sc_cy, 0.40), 0.46, 0.46, 0.12, segs=32)
    add_hollow_ring(bm_scrub, (sc_cx, sc_cy, 1.41), 0.44, 0.38, 1.94, segs=32)
    # Tapered conical mist-eliminator reducer hood (Z: 2.38 .. 2.62)
    add_cyl(bm_scrub, (sc_cx, sc_cy, 2.50), 0.44, 0.185, 0.24, segs=28)
    # Open exhaust stack neck (Z: 2.62 .. 2.86, exact mouth at Z = 2.86!)
    add_hollow_ring(bm_scrub, (sc_cx, sc_cy, 2.74), 0.185, 0.145, 0.24, segs=24)
    # Bolted neck collar flange at reducer-to-stack junction (Z = 2.62) + rolled exhaust top rim flange
    add_hollow_ring(bm_scrub, (sc_cx, sc_cy, 2.625), 0.232, 0.180, 0.036, segs=24)
    for k in range(8):
        ang = 2.0 * math.pi * k / 8
        add_bolt(bm_scrub, (sc_cx + 0.212 * math.cos(ang), sc_cy + 0.212 * math.sin(ang), 2.648), radius=0.008, height=0.008)
    add_hollow_ring(bm_scrub, (sc_cx, sc_cy, 2.845), 0.226, 0.145, 0.034, segs=24)
    # 3 bolted flange stiffening rings around scrubber column + bolts
    for sz in (0.78, 1.44, 2.10, 2.38):
        add_hollow_ring(bm_scrub, (sc_cx, sc_cy, sz), 0.482, 0.438, 0.044, segs=32)
        for k in range(12):
            ang = 2.0 * math.pi * k / 12
            add_bolt(bm_scrub, (sc_cx + 0.464 * math.cos(ang), sc_cy + 0.464 * math.sin(ang), sz + 0.028), radius=0.009, height=0.009)
    # Vertical riveted seam strap on rear-left face
    sc_s_ang = math.radians(150.0)
    add_box(bm_scrub, (sc_cx + 0.448 * math.cos(sc_s_ang), sc_cy + 0.448 * math.sin(sc_s_ang), 1.42),
            (0.020, 0.076, 1.84), rot_euler=(0.0, 0.0, sc_s_ang))
    # Tapered Acid-Mist Fume Extraction Hood mounted along rear rim of electrolytic bath (by = +0.76)
    add_box(bm_scrub, (-0.42, 0.88, 1.24), (0.68, 0.20, 0.22))
    add_box(bm_scrub, (-0.42, 0.80, 1.26), (0.76, 0.06, 0.14))
    # Smooth curved, bolted-flange fume suction duct from bath hood into lower scrubber tower
    add_piping_run(
        bm_scrub,
        [(-0.42, 0.96, 1.24), (-0.42, 1.34, 1.24), (-1.10, 1.34, 1.24)],
        radius=0.092, segs=16, elbow_radius=0.18, add_flanges_at=(1,), add_end_flanges=True,
    )
    # Scrubber Side Recirculation Spray Loop (sump bottom -> circulation pump -> upper spray ring)
    add_piping_run(
        bm_scrub,
        [(-1.52, 0.90, 0.56), (-1.52, 0.72, 0.56), (-1.52, 0.72, 2.04), (-1.52, 0.92, 2.04)],
        radius=0.036, segs=12, elbow_radius=0.07, add_flanges_at=(1, 2), add_end_flanges=True,
    )
    # Inline recirculation centrifugal pump volute on scrubber front-bottom line
    add_cyl(bm_scrub, (-1.52, 0.72, 0.76), 0.088, 0.088, 0.068, segs=16, rot_euler=(0.0, math.pi * 0.5, 0.0))
    add_cyl(bm_scrub, (-1.62, 0.72, 0.76), 0.064, 0.064, 0.14, segs=14, rot_euler=(0.0, math.pi * 0.5, 0.0))
    # Structural tie-brace clamping scrubber tower to rear-left gantry column
    add_box(bm_scrub, (-1.22, 1.08, 2.10), (0.56, 0.064, 0.064), rot_euler=(0.0, 0.0, math.radians(-42.0)))
    bake_objs.append(create_mesh_obj("Elec_ScrubberTower", bm_scrub, mat_steel, smooth=True, split_angle_deg=34.0))

    # 5B. Scrubber Cast-Iron Base Skirt Flange, Cleanout Hatch, Sight Porthole & Cobalt Chemical Band
    bm_sc_iron = bmesh.new()
    add_hollow_ring(bm_sc_iron, (sc_cx, sc_cy, DECK_TOP_Z + 0.022), 0.525, 0.445, 0.044, segs=32)
    for k in range(12):
        ang = 2.0 * math.pi * k / 12
        add_bolt(bm_sc_iron, (sc_cx + 0.492 * math.cos(ang), sc_cy + 0.492 * math.sin(ang), DECK_TOP_Z + 0.050), radius=0.013, height=0.012)
    # Lower bolted inspection hatch facing -X/+Y (195 deg)
    sh_ang = math.radians(205.0)
    sh_x, sh_y = sc_cx + 0.446 * math.cos(sh_ang), sc_cy + 0.446 * math.sin(sh_ang)
    add_cyl(bm_sc_iron, (sh_x, sh_y, 0.62), 0.125, 0.125, 0.042, segs=14, rot_euler=(0.0, math.pi * 0.5, sh_ang))
    # Mid-height circular packed-bed inspection sight porthole facing front-left (-115 deg)
    sp_ang = math.radians(-115.0)
    sp_x, sp_y = sc_cx + 0.448 * math.cos(sp_ang), sc_cy + 0.448 * math.sin(sp_ang)
    add_cyl(bm_sc_iron, (sp_x, sp_y, 1.74), 0.105, 0.105, 0.044, segs=16, rot_euler=(0.0, math.pi * 0.5, sp_ang))
    add_cyl(bm_sglass, (sc_cx + 0.464 * math.cos(sp_ang), sc_cy + 0.464 * math.sin(sp_ang), 1.74),
            0.076, 0.076, 0.020, segs=16, rot_euler=(0.0, math.pi * 0.5, sp_ang))
    bake_objs.append(create_mesh_obj("Elec_ScrubberHardware", bm_sc_iron, mat_iron, smooth=True, split_angle_deg=36.0))

    # Cobalt chemical-enamel jacket sleeve around scrubber middle section (ties palette together!)
    bm_sc_band = bmesh.new()
    add_hollow_ring(bm_sc_band, (sc_cx, sc_cy, 1.11), 0.452, 0.436, 0.60, segs=32)
    bake_objs.append(create_mesh_obj("Elec_ScrubberCobaltBand", bm_sc_band, mat_cobalt, smooth=True, split_angle_deg=34.0))

    # Spoked red valve on scrubber recirculation riser
    add_spoked_handwheel(bm_vred, bm_brass, (-1.52, 0.60, 1.24), (math.pi * 0.5, 0.0, 0.0), wheel_r=0.078, stem_len=0.070)

    # Commit shared brass, sight-glass, and red valve handwheel meshes
    bake_objs.append(create_mesh_obj("Elec_BrassFittings", bm_brass, mat_brass, smooth=True, split_angle_deg=36.0))
    bake_objs.append(create_mesh_obj("Elec_SightGlass", bm_sglass, mat_sight_glass, smooth=True, split_angle_deg=40.0))
    bake_objs.append(create_mesh_obj("Elec_ValveHandwheels", bm_vred, mat_valve_red, smooth=True, split_angle_deg=40.0))

    # =========================================================================
    # 6. Stage 3: Front Cathode Stripping Station + 9-Roller Left Discharge Bed
    #    Line axis: by = -1.08, roller top surface = exact 0.650m (CONVEYOR_SURFACE_Z)
    # =========================================================================
    out_cy = -1.08

    # 6A. Stripping Station Frame, Hydraulic Cylinders, Roller C-Channel Bed & Deck Collars
    bm_out = bmesh.new()
    # Stripping station base tray (bx: -0.60 .. +0.40, Z: 0.34 .. 0.61)
    add_box(bm_out, (-0.10, out_cy, 0.475), (1.00, 0.80, 0.27))
    # Bolted deck anchor flange along stripping bay bottom
    add_box(bm_out, (-0.10, out_cy, DECK_TOP_Z + 0.018), (1.08, 0.88, 0.036))
    for bx_s in (-0.56, -0.10, 0.36):
        for by_s in (out_cy - 0.41, out_cy + 0.41):
            add_bolt(bm_out, (bx_s, by_s, DECK_TOP_Z + 0.042), radius=0.014, height=0.012)
    # Stripping station front/back/right splash walls (left bx=-0.60 OPEN onto 9-roller bed!)
    add_box(bm_out, (-0.10, out_cy - 0.37, 0.84), (1.00, 0.06, 0.46))
    add_box(bm_out, (-0.10, out_cy + 0.37, 0.84), (1.00, 0.06, 0.46))
    add_box(bm_out, ( 0.37, out_cy, 0.84), (0.06, 0.68, 0.46))
    # Folded overhanging top rim flanges on stripping bay walls
    add_box(bm_out, (-0.10, out_cy - 0.38, 1.072), (1.04, 0.090, 0.028))
    add_box(bm_out, (-0.10, out_cy + 0.38, 1.072), (1.04, 0.090, 0.028))
    add_box(bm_out, ( 0.38, out_cy, 1.072), (0.090, 0.76, 0.028))
    # Vertical stiffener ribs on front & back stripping walls (flanking recessed 5-bar LED display!)
    for bx_r in (-0.52, 0.32):
        add_box(bm_out, (bx_r, out_cy - 0.408, 0.74), (0.056, 0.026, 0.56))
        add_box(bm_out, (bx_r, out_cy + 0.408, 0.74), (0.056, 0.026, 0.56))
        for bz_r in (0.56, 0.96):
            add_bolt(bm_out, (bx_r, out_cy - 0.428, bz_r), radius=0.011, height=0.010, rot_euler=(math.pi * 0.5, 0.0, 0.0))
            add_bolt(bm_out, (bx_r, out_cy + 0.428, bz_r), radius=0.011, height=0.010, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    # Twin vertical hydraulic cylinder housings mounted on left (-0.56) & right (+0.36) stripping flanks!
    for hx_c in (-0.555, 0.355):
        # Outer hydraulic cylinder barrels seated on bay walls (Z: 0.66 .. 1.04)
        add_cyl(bm_out, (hx_c, out_cy - 0.38, 0.86), 0.044, 0.044, 0.38, segs=14)
        add_cyl(bm_out, (hx_c, out_cy + 0.38, 0.86), 0.044, 0.044, 0.38, segs=14)
        # Cylinder gland caps at top rim (Z = 1.08)
        add_cyl(bm_out, (hx_c, out_cy - 0.38, 1.08), 0.052, 0.052, 0.044, segs=14)
        add_cyl(bm_out, (hx_c, out_cy + 0.38, 1.08), 0.052, 0.052, 0.044, segs=14)
    # Left 9-Roller Staging Bed heavy C-channel side rails (bx: -0.60 .. -1.74, inner W=0.64, outer W=0.76)
    for sy, sgn in ((out_cy - 0.35, -1.0), (out_cy + 0.35, 1.0)):
        add_box(bm_out, (-1.17, sy, 0.63), (1.16, 0.062, 0.165))
        add_box(bm_out, (-1.17, sy + sgn * 0.015, 0.715), (1.16, 0.085, 0.024))
        add_box(bm_out, (-1.17, sy + sgn * 0.015, 0.545), (1.16, 0.085, 0.024))
    # Roller bed underside drip tray pan
    add_box(bm_out, (-1.17, out_cy, 0.545), (1.14, CONVEYOR_INNER_W + 0.02, 0.024))
    # Heavy bolted trestle support legs & cross-ties under roller bed (Z: 0.34 .. 0.54)
    for lx in (-0.76, -1.38):
        for sy in (out_cy - 0.32, out_cy + 0.32):
            add_box(bm_out, (lx, sy, 0.44), (0.088, 0.078, 0.20))
            add_box(bm_out, (lx, sy, DECK_TOP_Z + 0.016), (0.16, 0.15, 0.032))
            add_bolt(bm_out, (lx, sy, DECK_TOP_Z + 0.038), radius=0.013, height=0.012)
        add_box(bm_out, (lx, out_cy, 0.43), (0.048, 0.58, 0.052))
    # Bolted deck collar pads around left outlet portal legs
    for sy_p in (out_cy - 0.315, out_cy + 0.315):
        add_box(bm_out, (-1.90, sy_p, DECK_TOP_Z + 0.016), (0.21, 0.165, 0.032))
        for bx_p in (-1.97, -1.83):
            add_bolt(bm_out, (bx_p, sy_p, DECK_TOP_Z + 0.038), radius=0.013, height=0.012)
    bake_objs.append(create_mesh_obj("Elec_OutputBayAndFrame", bm_out, mat_steel, smooth=True, bevel_width=0.004, split_angle_deg=36.0))

    # Internal Stainless Crystal-Chute Ramp + 4 Vertical Chrome Hydraulic Guide Rods inside Stripping Bay
    bm_srods = bmesh.new()
    # Inclined stainless collection chute floor sloping gently toward left roller discharge
    add_box(bm_srods, (-0.12, out_cy, 0.635), (0.94, 0.64, 0.024), rot_euler=(0.0, math.radians(-4.0), 0.0))
    # 4 vertical chrome hydraulic guide posts rising from cylinder glands (Z: 1.08 .. 1.32)
    for hx_c in (-0.555, 0.355):
        for hy_c in (out_cy - 0.38, out_cy + 0.38):
            add_cyl(bm_srods, (hx_c, hy_c, 1.20), 0.018, 0.018, 0.26, segs=12)
            add_cyl(bm_srods, (hx_c, hy_c, 1.335), 0.028, 0.026, 0.024, segs=12)
    bake_objs.append(create_mesh_obj("Elec_StripperGuideRods", bm_srods, mat_stainless_static, smooth=True, split_angle_deg=38.0))

    # Reusable High-Precision Standardized Conveyor Outlet Portal (outer mouth at bx = -2.10)
    bake_objs.extend(append_common_part(
        "conveyor_portal.blend",
        "Elec_OutletPortal",
        location=(-1.74, out_cy, 0.0),
        rotation_euler=(0.0, 0.0, math.pi),
        material_remap=part_mat_remap,
        fallback_mat=mat_steel,
    ))

    # Reusable 5-Segment Recessed Progress LED Bar mounted on front face of Stripping Station!
    bar_baked, bar_dyn = append_common_part(
        "display_led_bar5.blend",
        "Elec_LedBar",
        location=(-0.10, out_cy - 0.402, 0.80),
        scale=(1.42, 1.25, 1.25),
        material_remap=part_mat_remap,
        fallback_mat=mat_iron,
        distort=0.16,
        seed=425,
        pin_plane="back",
        unbaked_mat_names=unbaked_mat_names,
    )
    bake_objs.extend(bar_baked)
    for dobj in bar_dyn:
        for i in range(5):
            if dobj.name.endswith(f"ProgressBar_{i}"):
                dobj.name = f"Elec_Bar_{i}"

    # 6B. 9 Stainless Steel Rollers (top surface = exact 0.650m = CONVEYOR_SURFACE_Z!) + outer iron bearing caps
    bm_rollers = bmesh.new()
    for i in range(9):
        rx = -0.68 - i * 0.16
        add_cyl(bm_rollers, (rx, out_cy, CONVEYOR_SURFACE_Z - 0.042), 0.042, 0.042, 0.625, segs=18, rot_euler=(math.pi * 0.5, 0.0, 0.0))
        add_cyl(bm_rollers, (rx, out_cy, CONVEYOR_SURFACE_Z - 0.042), 0.016, 0.016, 0.78, segs=12, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    bake_objs.append(create_mesh_obj("Elec_OutputRollers", bm_rollers, mat_stainless_static, smooth=True, split_angle_deg=36.0))

    bm_rbear = bmesh.new()
    for i in range(7):
        rx = -0.68 - i * 0.16
        for sy, sgn in ((out_cy - 0.388, -1.0), (out_cy + 0.388, 1.0)):
            add_cyl(bm_rbear, (rx, sy, CONVEYOR_SURFACE_Z - 0.042), 0.024, 0.022, 0.022, segs=12, rot_euler=(math.pi * 0.5, 0.0, 0.0))
            add_bolt(bm_rbear, (rx, sy + sgn * 0.014, CONVEYOR_SURFACE_Z - 0.042), radius=0.009, height=0.008,
                     rot_euler=(math.pi * 0.5, 0.0, 0.0))
    bake_objs.append(create_mesh_obj("Elec_RollerBearings", bm_rbear, mat_iron, smooth=True, split_angle_deg=38.0))

    # 6C. Animated Pneumatic/Hydraulic Cathode Stripping Jaws (multi-material baked -> joined into Elec_StripperJaws!)
    # Strokes vertically down -0.22m riding cleanly on the 4 chrome guide posts!
    bm_jaws_y = bmesh.new()
    # Heavy front & back hazard-yellow crosshead beams (at out_cy +/- 0.31)
    for sy_j in (out_cy - 0.31, out_cy + 0.31):
        add_box(bm_jaws_y, (-0.10, sy_j, 1.19), (0.98, 0.068, 0.088))
    # Left & right tie crossbars linking front & back jaws directly to the 4 guide post bushings
    for sx_j in (-0.555, 0.355):
        add_box(bm_jaws_y, (sx_j, out_cy, 1.19), (0.072, 0.80, 0.078))
    obj_jaws_y = create_mesh_obj("Elec_StripperJaws", bm_jaws_y, mat_hazard_mov, smooth=False, bevel_width=0.004)
    bake_objs.append(obj_jaws_y)
    stripper_join_parts.append(obj_jaws_y)

    bm_jaws_ss = bmesh.new()
    # 5 pairs of machined stainless comb/shearing scraper blades aligned with the 5 cathode plates!
    for c in range(5):
        cx_c = -0.596 + c * 0.248
        for side_sgn in (-1.0, 1.0):
            add_box(bm_jaws_ss, (cx_c + side_sgn * 0.036, out_cy, 1.165), (0.016, 0.56, 0.048),
                    rot_euler=(0.0, math.radians(side_sgn * 18.0), 0.0))
    obj_jaws_ss = create_mesh_obj("Elec_StripperBlades", bm_jaws_ss, mat_stainless_mov, smooth=False, bevel_width=0.002)
    bake_objs.append(obj_jaws_ss)
    stripper_join_parts.append(obj_jaws_ss)

    bm_jaws_i = bmesh.new()
    # 4 cast-iron linear guide sleeve bushings gripping the 4 vertical chrome hydraulic guide posts
    for hx_c in (-0.555, 0.355):
        for hy_c in (out_cy - 0.38, out_cy + 0.38):
            add_cyl(bm_jaws_i, (hx_c, hy_c, 1.19), 0.042, 0.042, 0.105, segs=14)
            add_bolt(bm_jaws_i, (hx_c, hy_c, 1.248), radius=0.010, height=0.010)
    obj_jaws_i = create_mesh_obj("Elec_StripperBushings", bm_jaws_i, mat_iron_mov, smooth=True, split_angle_deg=38.0)
    bake_objs.append(obj_jaws_i)
    stripper_join_parts.append(obj_jaws_i)

    # =========================================================================
    # 7. Front-Right Modular Control Console & 3 Riveted Warning Plaques
    # =========================================================================
    con_x, con_y, con_z = 1.32, -1.48, DECK_TOP_Z
    console_layout = {}
    con_baked, con_dyn = build_modular_control_console(
        "Elec",
        (con_x, con_y, con_z),
        material_remap=part_mat_remap,
        fallback_mat=mat_iron,
        rig_out=instrument_rigs,
        seed_base=431,
        breaker_side="-x",
        unbaked_mat_names=unbaked_mat_names,
        layout_out=console_layout,
    )
    bake_objs.extend(con_baked)

    rig_path = os.path.join(OUT_DIR, "chemical_electrolyzer_instruments.txt")
    write_instrument_manifest(rig_path, instrument_rigs)
    print(f"[ChemicalElectrolyzer] Wrote {len(instrument_rigs)} animated instrument rigs -> {rig_path}")

    # 3 Slightly-Crooked Riveted Metal Warning Plaques (kept outside baked atlas for razor-sharp graphics)
    create_decal_plate("Elec_Decal_HV", console_layout["decal_pos"], 0.25, 0.19, 0.012,
                       (0.0, math.radians(-2.5), 0.0), mat_warn_hv)
    create_decal_plate("Elec_Decal_Bath", (-0.72, -0.452, 0.95), 0.24, 0.21, 0.012,
                       (0.0, math.radians(-3.5), 0.0), mat_warn_hot)
    create_decal_plate("Elec_Decal_Outlet", (-1.90, -1.478, 0.91), 0.21, 0.21, 0.012,
                       (0.0, math.radians(4.5), 0.0), mat_warn_hv)

    # =========================================================================
    # 8. Multi-Pass Cycles PBR Atlas Baking -> Join Animated Multi-Material Assemblies
    # =========================================================================
    bake_atlas_maps(bake_objs, source_bake_mats)

    # Post-bake join of multi-material animated sub-assemblies into exact Unity part names!
    join_objects_into("Elec_HoistCarriage", hoist_join_parts)
    join_objects_into("Elec_CathodeRack", cathode_join_parts)
    join_objects_into("Elec_StripperJaws", stripper_join_parts)

    blend_path = os.path.join(OUT_DIR, "chemical_electrolyzer.blend")
    obj_path = os.path.join(OUT_DIR, "chemical_electrolyzer.obj")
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
    mesh_objs = [o for o in bpy.context.scene.objects if o.type == 'MESH']
    for o in sorted(mesh_objs, key=lambda x: x.name):
        tris = sum(max(0, len(p.vertices) - 2) for p in o.data.polygons)
        total_tris += tris
    print(f"[ChemicalElectrolyzer] Exported 3x3 Electrowinning Cell Bank {obj_path} (parts={len(mesh_objs)}, total triangles={total_tris})")

    # Studio 3-point sunlit lighting for previews (displaying actual baked PBR maps!)
    for lname, lloc, lrot, energy, lcol in [
        ("KeySun", (5.0, -6.0, 6.5), (math.radians(48), 0.0, math.radians(38)), 3.6, (1.0, 0.96, 0.88)),
        ("FillSun", (-5.5, -3.5, 4.5), (math.radians(55), 0.0, math.radians(-55)), 1.5, (0.76, 0.88, 1.0)),
        ("RimSun", (0.0, 6.5, 4.8), (math.radians(130), 0.0, 0.0), 1.4, (0.95, 0.90, 0.85)),
    ]:
        ldata = bpy.data.lights.new(lname, type='SUN')
        ldata.energy = energy
        ldata.color = lcol
        lobj = bpy.data.objects.new(lname, ldata)
        bpy.context.collection.objects.link(lobj)
        lobj.location = Vector(lloc)
        lobj.rotation_euler = Euler(lrot, 'XYZ')

    render_preview((5.1, -6.1, 3.6), (0.0, 0.0, 1.25), os.path.join(OUT_DIR, "preview_hero.png"))
    render_preview((-5.1, 6.0, 3.6), (0.0, 0.0, 1.25), os.path.join(OUT_DIR, "preview_rear.png"))
    render_preview((2.5, -3.5, 2.3), (0.10, -0.20, 1.25), os.path.join(OUT_DIR, "preview_detail.png"), lens=44.0)
    print("[ChemicalElectrolyzer] Rendered preview_hero.png, preview_rear.png, and preview_detail.png")


if __name__ == "__main__":
    build_chemical_electrolyzer()
