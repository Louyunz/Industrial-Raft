import bpy
import bmesh
import math
import os
import sys
import time
from mathutils import Vector, Matrix, Euler

OUT_DIR = r"C:\Users\77578\.gemini\antigravity\scratch\Industrial Raft\assets\models\ore_washer"
COMMON_PARTS_DIR = r"C:\Users\77578\.gemini\antigravity\scratch\Industrial Raft\assets\models\common_parts"
os.makedirs(OUT_DIR, exist_ok=True)
if COMMON_PARTS_DIR not in sys.path:
    sys.path.insert(0, COMMON_PARTS_DIR)
from parts_lib import append_common_part, build_modular_control_console, write_instrument_manifest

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
    rust_amount=0.35,
    salt_amount=0.0,
    ao_only_local=False,
):
    """
    Rich Raft-authentic stylized PBR procedural shader for Cycles multi-pass baking:
      - Geometric Bevel-Normal curvature edge wear (bright scraped steel on beveled edges/bolts)
      - Contact Ambient Occlusion (warm maritime crevice darkening)
      - World-Z vertical weathering gradient (wet/oily base -> subtly sun-faded top)
      - Vertical water/rust drip streaks + optional sea-salt mineral crust for wet washer tanks
      - Hammered metal / wood grain / 45-deg hazard stripes / brushed stainless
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

    # World-space 3D Noise (macro, mid, fine, vertical streaks)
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
        # Circumferential/linear machined steel streaks
        map_brush = nt.nodes.new("ShaderNodeMapping")
        map_brush.inputs["Scale"].default_value = (24.0, 4.0, 4.0)
        nt.links.new(geom.outputs["Position"], map_brush.inputs["Vector"])
        noise_brush = nt.nodes.new("ShaderNodeTexNoise")
        noise_brush.inputs["Scale"].default_value = 4.5
        noise_brush.inputs["Detail"].default_value = 5.0
        nt.links.new(map_brush.outputs["Vector"], noise_brush.inputs["Vector"])

        mix_base = nt.nodes.new("ShaderNodeMix")
        mix_base.data_type = 'RGBA'
        mix_base.inputs["A"].default_value = (col_lin[0] * 0.82, col_lin[1] * 0.84, col_lin[2] * 0.86, 1.0)
        mix_base.inputs["B"].default_value = (min(1.0, col_lin[0] * 1.14), min(1.0, col_lin[1] * 1.14), min(1.0, col_lin[2] * 1.15), 1.0)
        nt.links.new(noise_brush.outputs["Fac"], mix_base.inputs["Factor"])
        base_col_socket = mix_base.outputs["Result"]
    else:
        mix_base = nt.nodes.new("ShaderNodeMix")
        mix_base.data_type = 'RGBA'
        mix_base.inputs["A"].default_value = (col_lin[0] * 0.74, col_lin[1] * 0.76, col_lin[2] * 0.78, 1.0)
        mix_base.inputs["B"].default_value = (min(1.0, col_lin[0] * 1.20), min(1.0, col_lin[1] * 1.18), min(1.0, col_lin[2] * 1.16), 1.0)
        nt.links.new(noise_macro.outputs["Fac"], mix_base.inputs["Factor"])
        base_col_socket = mix_base.outputs["Result"]

    # 2. World-Z Vertical Gradient (damp/oily lower base -> subtly sun-faded top)
    z_grad = nt.nodes.new("ShaderNodeMapRange")
    z_grad.inputs["From Min"].default_value = 0.14
    z_grad.inputs["From Max"].default_value = 2.45
    z_grad.clamp = True
    nt.links.new(sep_pos.outputs["Z"], z_grad.inputs["Value"])

    inv_z = nt.nodes.new("ShaderNodeMath")
    inv_z.operation = 'SUBTRACT'
    inv_z.inputs[0].default_value = 1.0
    nt.links.new(z_grad.outputs["Result"], inv_z.inputs[1])

    bot_grime = nt.nodes.new("ShaderNodeMath")
    bot_grime.operation = 'MULTIPLY'
    bot_grime.inputs[1].default_value = 0.34 if style not in ("wood", "brushed", "ceramic") else 0.16
    nt.links.new(inv_z.outputs["Value"], bot_grime.inputs[0])

    mix_z_dark = nt.nodes.new("ShaderNodeMix")
    mix_z_dark.data_type = 'RGBA'
    mix_z_dark.blend_type = 'MIX'
    mix_z_dark.inputs["B"].default_value = srgb_rgba((0.09, 0.10, 0.10))
    nt.links.new(bot_grime.outputs["Value"], mix_z_dark.inputs["Factor"])
    nt.links.new(base_col_socket, mix_z_dark.inputs["A"])

    top_fade = nt.nodes.new("ShaderNodeMath")
    top_fade.operation = 'MULTIPLY'
    top_fade.inputs[1].default_value = 0.08 if style != "ceramic" else 0.03
    nt.links.new(z_grad.outputs["Result"], top_fade.inputs[0])

    mix_z_top = nt.nodes.new("ShaderNodeMix")
    mix_z_top.data_type = 'RGBA'
    mix_z_top.blend_type = 'SCREEN'
    mix_z_top.inputs["B"].default_value = srgb_rgba((0.30, 0.32, 0.30))
    nt.links.new(top_fade.outputs["Value"], mix_z_top.inputs["Factor"])
    nt.links.new(mix_z_dark.outputs["Result"], mix_z_top.inputs["A"])

    # 3. Rust / Patina / Drip Streaks Mask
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
        weather_col = srgb_rgba((0.20, 0.46, 0.40))  # subtle maritime verdigris patina
    else:
        weather_col = srgb_rgba((0.36, 0.17, 0.08))

    mix_rust = nt.nodes.new("ShaderNodeMix")
    mix_rust.data_type = 'RGBA'
    mix_rust.inputs["B"].default_value = weather_col
    nt.links.new(rust_mask.outputs["Value"], mix_rust.inputs["Factor"])
    nt.links.new(mix_z_top.outputs["Result"], mix_rust.inputs["A"])

    # 3B. Optional Subtle Sea-Salt / Mineral Waterline Deposit (for wet washer hulls & tanks)
    after_salt_socket = mix_rust.outputs["Result"]
    if salt_amount > 0.01:
        salt_raw = nt.nodes.new("ShaderNodeMapRange")
        salt_raw.inputs["From Min"].default_value = 0.66
        salt_raw.inputs["From Max"].default_value = 0.84
        salt_raw.clamp = True
        nt.links.new(noise_drip.outputs["Fac"], salt_raw.inputs["Value"])

        salt_fac = nt.nodes.new("ShaderNodeMath")
        salt_fac.operation = 'MULTIPLY'
        salt_fac.inputs[1].default_value = salt_amount
        nt.links.new(salt_raw.outputs["Result"], salt_fac.inputs[0])

        mix_salt = nt.nodes.new("ShaderNodeMix")
        mix_salt.data_type = 'RGBA'
        mix_salt.inputs["B"].default_value = srgb_rgba((0.72, 0.78, 0.78))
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
        bare_col = srgb_rgba((0.92, 0.62, 0.34))
    elif style == "ceramic":
        bare_col = srgb_rgba((0.92, 0.90, 0.85))
    else:
        bare_col = srgb_rgba((0.70, 0.74, 0.78))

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
    ao_tint.inputs["A"].default_value = srgb_rgba((0.18, 0.15, 0.13))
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
    final_metallic.inputs["B"].default_value = 0.88 if style not in ("wood", "ceramic") else 0.02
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
    final_roughness.inputs["B"].default_value = 0.24 if style not in ("wood", "ceramic") else (0.72 if style == "wood" else 0.22)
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
    Create mesh object with clean bevels and automatic EdgeSplit on smooth curved parts
    so cylindrical tanks, drums, pipes, and coils NEVER suffer from ballooned shading across 90-deg caps.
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


def add_hollow_ring_x(bm, center, r_outer, r_inner, width_x, segs=32):
    """Hollow cylindrical ring aligned along X axis (for drum end flanges & coil bobbins)."""
    cx, cy, cz = center
    x0, x1 = cx - width_x * 0.5, cx + width_x * 0.5
    o0, o1, i0, i1 = [], [], [], []
    for k in range(segs):
        ang = 2.0 * math.pi * k / segs
        ca, sa = math.cos(ang), math.sin(ang)
        o0.append(bm.verts.new((x0, cy + r_outer * ca, cz + r_outer * sa)))
        o1.append(bm.verts.new((x1, cy + r_outer * ca, cz + r_outer * sa)))
        i0.append(bm.verts.new((x0, cy + r_inner * ca, cz + r_inner * sa)))
        i1.append(bm.verts.new((x1, cy + r_inner * ca, cz + r_inner * sa)))
    for k in range(segs):
        n = (k + 1) % segs
        bm.faces.new((o0[k], o0[n], o1[n], o1[k]))
        bm.faces.new((i0[n], i0[k], i1[k], i1[n]))
        bm.faces.new((o1[k], o1[n], i1[n], i1[k]))
        bm.faces.new((i0[k], i0[n], o0[n], o0[k]))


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


def add_pipe_flange(bm, pos, axis_dir, pipe_r, bolts=6):
    """Bolted industrial pipe flange pair perpendicular to axis_dir."""
    v = Vector(axis_dir)
    if v.length < 1e-5:
        v = Vector((0, 0, 1))
    v.normalize()
    quat = Vector((0, 0, 1)).rotation_difference(v)
    rot_m = quat.to_matrix().to_4x4()
    p = Vector(pos)
    fl_r = pipe_r * 1.58
    fl_t = max(0.022, pipe_r * 0.42)
    # Main double-flange collar
    bmesh.ops.create_cone(
        bm, cap_ends=True, cap_tris=False, segments=14,
        radius1=fl_r, radius2=fl_r, depth=fl_t,
        matrix=Matrix.Translation(p) @ rot_m,
    )
    # Recessed gasket groove ring
    bmesh.ops.create_cone(
        bm, cap_ends=True, cap_tris=False, segments=14,
        radius1=fl_r * 0.92, radius2=fl_r * 0.92, depth=fl_t + 0.006,
        matrix=Matrix.Translation(p) @ rot_m,
    )
    # Perimeter flange bolts
    if bolts > 0:
        bolt_r = pipe_r * 1.32
        head_r = max(0.008, pipe_r * 0.17)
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
    (zero jagged intersections!) and optional bolted flange collars.
    """
    pts = [Vector(p) for p in points]
    if len(pts) < 2:
        return
    er = elbow_radius if elbow_radius is not None else radius * 1.85

    # Build smooth polyline with rounded arcs at interior corners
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
        # Quadratic Bezier bend through corner (4 crisp elbow segments)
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

    # Sweep circular cross-section along dense polyline using parallel transport frames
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

    # Cap ends
    bm.faces.new(list(reversed(rings[0])))
    bm.faces.new(rings[-1])

    if add_end_flanges:
        add_pipe_flange(bm, pts[0], (pts[1] - pts[0]).normalized(), radius)
        add_pipe_flange(bm, pts[-1], (pts[-1] - pts[-2]).normalized(), radius)
    for f_pos, f_dir in flange_specs:
        add_pipe_flange(bm, f_pos, f_dir, radius)


def bake_atlas_maps(bake_objs, source_mats):
    """
    Pack all structural/mechanical objects into one shared non-overlapping UV atlas,
    then run Cycles multi-pass baking to produce:
      - ore_washer_albedo.png   (sRGB, baked with AO + Edge Wear + Z-Gradient + Weathering)
      - ore_washer_normal.png   (Non-Color tangent-space normal map)
      - ore_washer_metgloss.png (Linear RGBA: R=G=B=Metallic, A=1-Roughness for Unity Standard)
      - ore_washer_ao.png       (Linear grayscale baked contact AO)
    """
    t0 = time.time()
    print(f"[OreWasher] Smart-UV packing {len(bake_objs)} parts into shared {BAKE_RES}x{BAKE_RES} atlas...")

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
    print("[OreWasher] Baking Pass 1/5: Stylized Albedo...")
    img_albedo = _bake_emit_channel("OUT_ALBEDO", "Result", "Bake_Albedo", is_data=False, samples=10)
    albedo_path = os.path.join(OUT_DIR, "ore_washer_albedo.png")
    img_albedo.filepath_raw = albedo_path
    img_albedo.file_format = 'PNG'
    img_albedo.save()

    # Pass 2: Metallic (Linear)
    print("[OreWasher] Baking Pass 2/5: Metallic...")
    img_met = _bake_emit_channel("OUT_METALLIC", "Result", "Bake_Metallic", is_data=True, samples=2)

    # Pass 3: Roughness (Linear)
    print("[OreWasher] Baking Pass 3/5: Roughness...")
    img_rough = _bake_emit_channel("OUT_ROUGHNESS", "Result", "Bake_Roughness", is_data=True, samples=2)

    # Pass 4: Contact AO (Linear)
    print("[OreWasher] Baking Pass 4/5: Ambient Occlusion...")
    img_ao = _bake_emit_channel("OUT_AO", "Value", "Bake_AO", is_data=True, samples=10)
    ao_path = os.path.join(OUT_DIR, "ore_washer_ao.png")
    img_ao.filepath_raw = ao_path
    img_ao.file_format = 'PNG'
    img_ao.save()

    # Pack Metallic (RGB) + Smoothness (A = 1 - Roughness) for Unity Standard _MetallicGlossMap
    print("[OreWasher] Packing Unity _MetallicGlossMap...")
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
    metgloss_path = os.path.join(OUT_DIR, "ore_washer_metgloss.png")
    img_metgloss.filepath_raw = metgloss_path
    img_metgloss.file_format = 'PNG'
    img_metgloss.save()

    # Pass 5: Tangent-Space Normal Map
    print("[OreWasher] Baking Pass 5/5: Tangent-Space Normal...")
    scene.cycles.samples = 2
    for mat in source_mats:
        nt = mat.node_tree
        out = nt.nodes.get("MatOutput")
        bsdf = nt.nodes.get("MainBSDF")
        if out is not None and bsdf is not None:
            nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
    img_norm = _prepare_target_image("Bake_Normal", is_data=True)
    bpy.ops.object.bake(type='NORMAL', normal_space='TANGENT')
    normal_path = os.path.join(OUT_DIR, "ore_washer_normal.png")
    img_norm.filepath_raw = normal_path
    img_norm.file_format = 'PNG'
    img_norm.save()

    # Create final unified baked preview/export material
    mat_baked = bpy.data.materials.new(name="Mat_WasherBaked")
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

    print(f"[OreWasher] Baked 4 atlas maps ({BAKE_RES}px) in {time.time() - t0:.1f}s -> {OUT_DIR}")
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
        bg.inputs[0].default_value = (0.14, 0.22, 0.30, 1.0)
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


def build_ore_washer():
    clear_scene()

    # =========================================================================
    # Stylized Raft-Authentic Source Materials (sRGB -> Linear for Cycles Bake)
    # =========================================================================
    mat_iron = make_stylized_bake_mat("Mat_CastIron", (0.21, 0.23, 0.26), metallic=0.48, roughness=0.62,
                                      style="metal", bump_strength=0.28, edge_wear_strength=0.76, rust_amount=0.36)
    mat_steel = make_stylized_bake_mat("Mat_WeatheredSteel", (0.43, 0.46, 0.49), metallic=0.45, roughness=0.56,
                                       style="metal", bump_strength=0.24, edge_wear_strength=0.74, rust_amount=0.36, salt_amount=0.14)
    mat_teal = make_stylized_bake_mat("Mat_TealHull", (0.16, 0.38, 0.43), metallic=0.28, roughness=0.60,
                                      style="metal", bump_strength=0.26, edge_wear_strength=0.82, rust_amount=0.38, salt_amount=0.22)
    mat_stainless = make_stylized_bake_mat("Mat_StainlessDrum", (0.72, 0.76, 0.81), metallic=0.82, roughness=0.32,
                                           style="brushed", bump_strength=0.14, edge_wear_strength=0.45, rust_amount=0.10, ao_only_local=True)
    mat_stainless_static = make_stylized_bake_mat("Mat_StainlessStatic", (0.68, 0.72, 0.77), metallic=0.78, roughness=0.36,
                                                  style="brushed", bump_strength=0.16, edge_wear_strength=0.50, rust_amount=0.14)
    mat_wood = make_stylized_bake_mat("Mat_WoodTrim", (0.50, 0.33, 0.19), metallic=0.02, roughness=0.86,
                                      style="wood", bump_strength=0.44, edge_wear_strength=0.38, rust_amount=0.24)
    mat_copper = make_stylized_bake_mat("Mat_CopperCoil", (0.78, 0.42, 0.18), metallic=0.84, roughness=0.36,
                                        style="copper", bump_strength=0.20, edge_wear_strength=0.55, rust_amount=0.22)
    mat_brass = make_stylized_bake_mat("Mat_Brass", (0.76, 0.58, 0.22), metallic=0.80, roughness=0.38,
                                       style="metal", bump_strength=0.16, edge_wear_strength=0.52, rust_amount=0.18)
    mat_ceramic = make_stylized_bake_mat("Mat_Ceramic", (0.86, 0.84, 0.77), metallic=0.04, roughness=0.32,
                                         style="ceramic", bump_strength=0.06, edge_wear_strength=0.12, rust_amount=0.08)
    mat_hazard = make_stylized_bake_mat("Mat_HazardYellow", (0.86, 0.65, 0.13), metallic=0.12, roughness=0.62,
                                        style="hazard", bump_strength=0.22, edge_wear_strength=0.68, rust_amount=0.30)
    mat_hazard_mov = make_stylized_bake_mat("Mat_HazardMov", (0.86, 0.65, 0.13), metallic=0.12, roughness=0.62,
                                            style="hazard", bump_strength=0.22, edge_wear_strength=0.68, rust_amount=0.28, ao_only_local=True)
    mat_rubber = make_stylized_bake_mat("Mat_Rubber", (0.12, 0.13, 0.14), metallic=0.04, roughness=0.80,
                                        style="metal", bump_strength=0.18, edge_wear_strength=0.18, rust_amount=0.10)
    mat_dark = make_stylized_bake_mat("Mat_DarkPanel", (0.15, 0.17, 0.20), metallic=0.28, roughness=0.62,
                                      style="metal", bump_strength=0.22, edge_wear_strength=0.82, rust_amount=0.26)
    mat_valve_red = make_stylized_bake_mat("Mat_ValveRed", (0.64, 0.16, 0.13), metallic=0.24, roughness=0.52,
                                           style="metal", bump_strength=0.22, edge_wear_strength=0.72, rust_amount=0.25)
    mat_paint_red = make_stylized_bake_mat("Mat_InstrumentRed", (0.72, 0.16, 0.13), metallic=0.16, roughness=0.50,
                                           style="metal", bump_strength=0.14, edge_wear_strength=0.50, rust_amount=0.14, ao_only_local=True)
    mat_paint_green = make_stylized_bake_mat("Mat_InstrumentGreen", (0.18, 0.54, 0.24), metallic=0.16, roughness=0.52,
                                             style="metal", bump_strength=0.14, edge_wear_strength=0.45, rust_amount=0.14, ao_only_local=True)
    mat_paint_yellow = make_stylized_bake_mat("Mat_InstrumentYellow", (0.86, 0.66, 0.12), metallic=0.14, roughness=0.56,
                                              style="metal", bump_strength=0.18, edge_wear_strength=0.60, rust_amount=0.24)
    mat_sight_glass = make_stylized_bake_mat("Mat_SightGlass", (0.20, 0.62, 0.68), metallic=0.12, roughness=0.18,
                                             style="ceramic", bump_strength=0.04, edge_wear_strength=0.10, rust_amount=0.04)

    source_bake_mats = [
        mat_iron, mat_steel, mat_teal, mat_stainless, mat_stainless_static,
        mat_wood, mat_copper, mat_brass, mat_ceramic, mat_hazard, mat_hazard_mov,
        mat_rubber, mat_dark, mat_valve_red, mat_paint_red, mat_paint_green,
        mat_paint_yellow, mat_sight_glass,
    ]

    # Runtime-dynamic & crisp decal materials (kept OUTSIDE baked atlas)
    mat_warn_hv = make_simple_mat("Mat_WarningHV", (0.88, 0.70, 0.14), metallic=0.2, roughness=0.52)
    mat_warn_hot = make_simple_mat("Mat_WarningHot", (0.86, 0.54, 0.12), metallic=0.2, roughness=0.52)
    mat_slurry_mix = make_simple_mat("Mat_MixSlurry", (0.14, 0.48, 0.54), metallic=0.10, roughness=0.20)
    mat_slurry_stream = make_simple_mat("Mat_SlurryStream", (0.18, 0.66, 0.74), metallic=0.10, roughness=0.16,
                                        emission=(0.14, 0.58, 0.68), emission_strength=1.4)
    mat_basin_fill = make_simple_mat("Mat_BasinSlurryFill", (0.18, 0.36, 0.40), metallic=0.14, roughness=0.24)
    mat_led = make_simple_mat("Mat_StatusLed", (0.20, 0.85, 0.96), metallic=0.05, roughness=0.18,
                              emission=(0.18, 0.85, 0.98), emission_strength=1.1)
    mat_bar = make_simple_mat("Mat_ProgressBar", (0.14, 0.18, 0.22), metallic=0.1, roughness=0.28)
    mat_red = make_simple_mat("Mat_RedTerminal", (0.84, 0.18, 0.15), metallic=0.38, roughness=0.38)
    mat_blue = make_simple_mat("Mat_BlueTerminal", (0.16, 0.44, 0.86), metallic=0.38, roughness=0.38)

    bake_objs = []
    instrument_rigs = []
    unbaked_mat_names = {"Mat_StatusLed", "Mat_ProgressBar", "Mat_RedTerminal", "Mat_BlueTerminal"}
    part_mat_remap = {
        "Mat_PartHull": mat_teal,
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

    # =========================================================================
    # 1. 3x3 Heavy Stepped Marine Skid Platform (4.20m x 4.20m), Sump Grate & Deck
    # =========================================================================
    bm_base = bmesh.new()
    # Lower cast-iron skid (Z: 0.00 .. 0.24)
    add_box(bm_base, (0.0, 0.0, 0.12), (4.20, 4.20, 0.24))
    # Recessed perimeter C-channel bumper strips (upper & lower flange ribs along all 4 sides)
    for sy in (-2.115, 2.115):
        add_box(bm_base, (0.0, sy, 0.20), (4.08, 0.036, 0.045))
        add_box(bm_base, (0.0, sy, 0.04), (4.08, 0.036, 0.045))
    for sx in (-2.115, 2.115):
        add_box(bm_base, (sx, 0.0, 0.20), (0.036, 4.08, 0.045))
        add_box(bm_base, (sx, 0.0, 0.04), (0.036, 4.08, 0.045))
    # Side vertical stiffener ribs & chunky perimeter flange hex bolts
    for pos in (-1.70, -1.12, -0.56, 0.56, 1.12, 1.70):
        for sy, sgn in ((-2.115, -1.0), (2.115, 1.0)):
            add_box(bm_base, (pos, sy, 0.12), (0.045, 0.030, 0.14))
            add_bolt(bm_base, (pos, sy + sgn * 0.020, 0.12), radius=0.017, height=0.016, rot_euler=(math.pi * 0.5, 0.0, 0.0))
        for sx, sgn in ((-2.115, -1.0), (2.115, 1.0)):
            add_box(bm_base, (sx, pos, 0.12), (0.030, 0.045, 0.14))
            add_bolt(bm_base, (sx + sgn * 0.020, pos, 0.12), radius=0.017, height=0.016, rot_euler=(0.0, math.pi * 0.5, 0.0))
    # 4 corner heavy lifting/tie-down anchor pads + oversized hex anchor bolts
    for sx in (-2.01, 2.01):
        for sy in (-2.01, 2.01):
            add_box(bm_base, (sx, sy, 0.275), (0.22, 0.22, 0.07))
            add_bolt(bm_base, (sx, sy, 0.320), radius=0.034, height=0.028)
            # Corner crane shackle eyelet
            add_box(bm_base, (sx * 1.03, sy * 1.03, 0.24), (0.08, 0.08, 0.06))
    bake_objs.append(create_mesh_obj("Washer_BaseSkid", bm_base, mat_iron, smooth=False, bevel_width=0.009))

    # Reusable Waterproof Power Terminal Block (front center, matching GetCableBaseWorldPosition)
    term_baked, term_dyn = append_common_part(
        "terminal_power_block.blend",
        "Washer_PowerBlock",
        location=(0.0, -2.07, 0.26),
        material_remap=part_mat_remap,
        fallback_mat=mat_iron,
        distort=0.30,
        seed=308,
        pin_plane="bottom",
        unbaked_mat_names=unbaked_mat_names,
    )
    bake_objs.extend(term_baked)
    for dobj in term_dyn:
        if dobj.name.endswith("RedTerminal"):
            dobj.name = "Washer_RedTerminal"
        elif dobj.name.endswith("BlueTerminal"):
            dobj.name = "Washer_BlueTerminal"

    # Upper stepped steel deck plate (4.08m x 4.08m, Z: 0.24 .. 0.34) with spliced seam ribs & bolts
    bm_deck = bmesh.new()
    add_box(bm_deck, (0.0, 0.0, 0.29), (4.08, 4.08, 0.10))
    # Spliced steel deck plate seam ribs & bolts
    for sx in (-1.02, 0.82):
        add_box(bm_deck, (sx, 0.10, 0.344), (0.058, 3.84, 0.010))
        for ry in (-1.50, -0.90, -0.30, 0.30, 0.90, 1.50):
            add_bolt(bm_deck, (sx, ry, 0.352), radius=0.014, height=0.010)
    for sy in (-0.62, 0.95):
        add_box(bm_deck, (0.0, sy, 0.344), (3.88, 0.058, 0.010))
        for rx in (-1.65, -0.55, 0.55, 1.65):
            add_bolt(bm_deck, (rx, sy, 0.352), radius=0.014, height=0.010)
    bake_objs.append(create_mesh_obj("Washer_DeckPlate", bm_deck, mat_steel, smooth=False, bevel_width=0.007))

    # Wet Wash-Down Slatted Sump Grate Frame under the Central Magnetic Drum Zone (Z: 0.34 .. 0.365)
    bm_sump = bmesh.new()
    # Outer curbed drain frame
    add_box(bm_sump, (-0.10, 0.34, 0.352), (1.72, 1.28, 0.024))
    # Raised perimeter drain curb walls (slurry catch pan lip)
    add_box(bm_sump, (-0.10, -0.28, 0.370), (1.76, 0.045, 0.042))
    add_box(bm_sump, (-0.10,  0.96, 0.370), (1.76, 0.045, 0.042))
    add_box(bm_sump, (-0.96,  0.34, 0.370), (0.045, 1.24, 0.042))
    add_box(bm_sump, ( 0.76,  0.34, 0.370), (0.045, 1.24, 0.042))
    # Slatted floor grate bars inside catch pan
    for gx in range(13):
        bx_g = -0.82 + gx * 0.12
        add_box(bm_sump, (bx_g, 0.34, 0.366), (0.026, 1.18, 0.016))
    for gy in (-0.02, 0.34, 0.70):
        add_box(bm_sump, (-0.10, gy, 0.364), (1.62, 0.022, 0.014))
    bake_objs.append(create_mesh_obj("Washer_DrainSumpGrate", bm_sump, mat_dark, smooth=False, bevel_width=0.003))

    # Raft-style weathered wood walkway planks on front-center & front-right operator zone (Z: 0.34 .. 0.376)
    bm_wood = bmesh.new()
    for p in range(4):
        py = -1.60 - p * 0.115
        add_box(bm_wood, (0.20, py, 0.358), (2.96, 0.098, 0.036))
    for p in range(3):
        px = 1.70 + p * 0.115
        add_box(bm_wood, (px, -1.14, 0.358), (0.098, 1.48, 0.036))
    bake_objs.append(create_mesh_obj("Washer_WoodWalkway", bm_wood, mat_wood, smooth=False, bevel_width=0.004))

    # Iron plank tie-down straps with bolts across wood walkway
    bm_wstrap = bmesh.new()
    for sx in (-1.05, 0.20, 1.45):
        add_box(bm_wstrap, (sx, -1.77, 0.378), (0.052, 0.48, 0.010))
        for py in (-1.94, -1.60):
            add_bolt(bm_wstrap, (sx, py, 0.386), radius=0.011, height=0.009)
    for sy in (-1.65, -0.62):
        add_box(bm_wstrap, (1.815, sy, 0.378), (0.36, 0.050, 0.010))
        for px in (1.70, 1.93):
            add_bolt(bm_wstrap, (px, sy, 0.386), radius=0.011, height=0.009)
    bake_objs.append(create_mesh_obj("Washer_WalkwayStraps", bm_wstrap, mat_iron, smooth=False, bevel_width=0.002))

    # Front black/yellow hazard safety trim flanking the power terminal block
    bm_haz = bmesh.new()
    add_box(bm_haz, (-1.18, -2.065, 0.295), (1.42, 0.032, 0.082))
    add_box(bm_haz, ( 1.18, -2.065, 0.295), (1.42, 0.032, 0.082))
    bake_objs.append(create_mesh_obj("Washer_HazardTrim", bm_haz, mat_hazard, smooth=False, bevel_width=0.004))

    # Rear-left low industrial tubular safety guardrail around clarifier service corner
    bm_rail = bmesh.new()
    rail_posts = [(-1.98, 0.22), (-1.98, 1.05), (-1.98, 1.96), (-1.15, 1.96), (-0.30, 1.96)]
    for rx, ry in rail_posts:
        add_box(bm_rail, (rx, ry, 0.354), (0.10, 0.10, 0.028))
        add_cyl(bm_rail, (rx, ry, 0.72), 0.020, 0.020, 0.74, segs=12)
        for bx in (-0.032, 0.032):
            add_bolt(bm_rail, (rx + bx, ry, 0.372), radius=0.008, height=0.008)
    for hz in (0.74, 1.07):
        add_piping_run(bm_rail, [(-1.98, 0.22, hz), (-1.98, 1.96, hz), (-0.30, 1.96, hz)], 0.018, segs=12, elbow_radius=0.06)
    bake_objs.append(create_mesh_obj("Washer_SafetyGuardrail", bm_rail, mat_iron, smooth=True, split_angle_deg=42.0))

    # =========================================================================
    # 2. Stage 1: Right-Side Standardized Conveyor Inlet + Conditioning Slurry Tank
    #    Tank center: (bx = +1.12, by = -0.20), r_out = 0.66, r_in = 0.57, Z: 0.34 .. 1.56
    #    Right Inlet Portal: bx = +1.74 .. +2.10, by = -0.20, z_floor = 0.65
    # =========================================================================
    mix_cx, mix_cy = 1.12, -0.20
    mix_ro, mix_ri = 0.66, 0.57

    # 2A. Reusable High-Precision Standardized Conveyor Inlet Portal (outer mouth at bx = +2.10)
    bake_objs.extend(append_common_part(
        "conveyor_portal.blend",
        "Washer_InletPortal",
        location=(1.74, mix_cy, 0.0),
        rotation_euler=(0.0, 0.0, 0.0),
        material_remap=part_mat_remap,
        fallback_mat=mat_steel,
    ))

    # 3 Stainless inlet rollers inside the right conveyor portal (top at exact 0.650m)
    bm_in_rol = bmesh.new()
    for rx in (1.81, 1.93, 2.04):
        add_cyl(bm_in_rol, (rx, mix_cy, CONVEYOR_SURFACE_Z - 0.032), 0.032, 0.032, CONVEYOR_INNER_W - 0.03,
                segs=16, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    bake_objs.append(create_mesh_obj("Washer_InletRollers", bm_in_rol, mat_stainless_static, smooth=True, split_angle_deg=40.0))

    # 2B. Conditioning Tank Main Teal Steel Cylindrical Shell (with crisp EdgeSplit, ZERO ballooning!)
    bm_mix_tank = bmesh.new()
    # Tank floor plate
    add_cyl(bm_mix_tank, (mix_cx, mix_cy, 0.39), 0.648, 0.648, 0.10, segs=36)
    # Lower full ring (Z: 0.44 .. 0.65)
    add_hollow_ring(bm_mix_tank, (mix_cx, mix_cy, 0.545), mix_ro, mix_ri, 0.21, segs=36)
    # Middle arc ring with REAL open conveyor inlet portal facing +X (0 deg +/- 29 deg), Z: 0.65 .. 1.17
    add_arc_ring(bm_mix_tank, (mix_cx, mix_cy), mix_ro, mix_ri, 0.65, 1.17, 29.0, 331.0, segs=32)
    # Upper full ring (Z: 1.17 .. 1.56)
    add_hollow_ring(bm_mix_tank, (mix_cx, mix_cy, 1.365), mix_ro, mix_ri, 0.39, segs=36)
    # 4 internal vertical mixing baffle plates welded inside the tank wall (authentic mineral conditioner!)
    for b_deg in (75.0, 150.0, 225.0, 295.0):
        rad = math.radians(b_deg)
        bx_f = mix_cx + (mix_ri - 0.038) * math.cos(rad)
        by_f = mix_cy + (mix_ri - 0.038) * math.sin(rad)
        add_box(bm_mix_tank, (bx_f, by_f, 0.96), (0.085, 0.022, 0.96), rot_euler=(0.0, 0.0, rad))
    # Short flanged throat sleeve connecting tank wall seamlessly to inlet portal inner face (bx = 1.66 .. 1.74)
    add_box(bm_mix_tank, (1.70, mix_cy, CONVEYOR_SURFACE_Z - 0.028), (0.09, CONVEYOR_INNER_W + 0.11, 0.056))
    add_box(bm_mix_tank, (1.70, mix_cy, CONVEYOR_SURFACE_Z + CONVEYOR_CLEAR_H + 0.028), (0.09, CONVEYOR_INNER_W + 0.11, 0.056))
    for sy_t in (mix_cy - CONVEYOR_INNER_W * 0.5 - 0.028, mix_cy + CONVEYOR_INNER_W * 0.5 + 0.028):
        add_box(bm_mix_tank, (1.70, sy_t, CONVEYOR_SURFACE_Z + CONVEYOR_CLEAR_H * 0.5), (0.09, 0.056, CONVEYOR_CLEAR_H))
    bake_objs.append(create_mesh_obj("Washer_ConditioningTank", bm_mix_tank, mat_teal, smooth=True, split_angle_deg=35.0))

    # 2C. Tank Reinforcing Hoops, Riveted Seam Straps, Base Anchor Ring, Cleanout Hatch & Top Bridge
    bm_mix_hw = bmesh.new()
    # Heavy bolted deck anchor flange ring at tank base (Z: 0.34 .. 0.39)
    add_hollow_ring(bm_mix_hw, (mix_cx, mix_cy, 0.365), 0.725, 0.648, 0.050, segs=36)
    for k in range(12):
        ang = 2.0 * math.pi * k / 12
        add_bolt(bm_mix_hw, (mix_cx + 0.695 * math.cos(ang), mix_cy + 0.695 * math.sin(ang), 0.398), radius=0.016, height=0.016)
    # 2 Heavy stepped circumferential reinforcing hoops + rivets
    for hz in (0.53, 1.38):
        add_hollow_ring(bm_mix_hw, (mix_cx, mix_cy, hz), 0.696, 0.656, 0.068, segs=36)
        for k in range(12):
            ang = 2.0 * math.pi * k / 12 + 0.15
            rx = mix_cx + 0.704 * math.cos(ang)
            ry = mix_cy + 0.704 * math.sin(ang)
            add_bolt(bm_mix_hw, (rx, ry, hz), radius=0.013, height=0.012,
                     rot_euler=(0.0, math.pi * 0.5, ang))
    # Heavy bolted top rim flange (Z: 1.56 .. 1.605) + 16 perimeter flange bolts
    add_hollow_ring(bm_mix_hw, (mix_cx, mix_cy, 1.582), 0.715, 0.555, 0.045, segs=36)
    for k in range(16):
        ang = 2.0 * math.pi * k / 16
        add_bolt(bm_mix_hw, (mix_cx + 0.680 * math.cos(ang), mix_cy + 0.680 * math.sin(ang), 1.612), radius=0.013, height=0.012)
    # 4 vertical riveted steel seam straps around tank exterior (avoiding +X portal)
    for s_deg in (58.0, 142.0, 218.0, 302.0):
        rad = math.radians(s_deg)
        sx = mix_cx + 0.668 * math.cos(rad)
        sy = mix_cy + 0.668 * math.sin(rad)
        add_box(bm_mix_hw, (sx, sy, 0.96), (0.022, 0.065, 1.14), rot_euler=(0.0, 0.0, rad))
        for bz in (0.66, 0.88, 1.10, 1.30):
            add_bolt(bm_mix_hw, (mix_cx + 0.684 * math.cos(rad), mix_cy + 0.684 * math.sin(rad), bz),
                     radius=0.011, height=0.010, rot_euler=(0.0, math.pi * 0.5, rad))
    # Circular bolted maintenance cleanout manhole hatch on front-right face (-48 deg)
    mh_ang = math.radians(-48.0)
    mh_nx, mh_ny = math.cos(mh_ang), math.sin(mh_ang)
    mh_pos = (mix_cx + 0.665 * mh_nx, mix_cy + 0.665 * mh_ny, 0.82)
    mh_rot = (0.0, math.pi * 0.5, mh_ang)
    add_cyl(bm_mix_hw, mh_pos, 0.165, 0.165, 0.042, segs=20, rot_euler=mh_rot)
    add_cyl(bm_mix_hw, (mh_pos[0] + 0.022 * mh_nx, mh_pos[1] + 0.022 * mh_ny, 0.82), 0.125, 0.118, 0.022, segs=20, rot_euler=mh_rot)
    for k in range(6):
        ba = math.radians(k * 60.0)
        tang_x, tang_y = -mh_ny, mh_nx
        br = 0.142
        bx = mh_pos[0] + 0.024 * mh_nx + tang_x * (br * math.cos(ba))
        by = mh_pos[1] + 0.024 * mh_ny + tang_y * (br * math.cos(ba))
        bz = 0.82 + br * math.sin(ba)
        add_bolt(bm_mix_hw, (bx, by, bz), radius=0.011, height=0.012, rot_euler=mh_rot)
    # Bolted deck collar pads around inlet portal legs (clean transition onto Z=0.34 deck!)
    for sy_p in (mix_cy - 0.315, mix_cy + 0.315):
        add_box(bm_mix_hw, (1.90, sy_p, DECK_TOP_Z + 0.016), (0.21, 0.165, 0.032))
        for bx_p in (1.83, 1.97):
            add_bolt(bm_mix_hw, (bx_p, sy_p, DECK_TOP_Z + 0.038), radius=0.013, height=0.012)
    # Top twin-channel agitator drive bridge spanning Y across tank rim (Z: 1.60 .. 1.71)
    for bx_b in (mix_cx - 0.105, mix_cx + 0.105):
        add_ibeam_y(bm_mix_hw, bx_b, mix_cy - 0.72, mix_cy + 0.72, 1.655, 0.075, 0.105, flange_t=0.018, web_t=0.016)
    # Center gearbox mounting bedplate + side gussets
    add_box(bm_mix_hw, (mix_cx, mix_cy, 1.715), (0.36, 0.36, 0.028))
    for sy_g in (-0.64, 0.64):
        add_box(bm_mix_hw, (mix_cx, mix_cy + sy_g, 1.615), (0.30, 0.14, 0.028))
        for bx_b in (-0.11, 0.11):
            add_bolt(bm_mix_hw, (mix_cx + bx_b, mix_cy + sy_g, 1.635), radius=0.013, height=0.012)
    # Stepped cast-iron vertical helical reduction gearbox (Z: 1.73 .. 1.94)
    add_cyl(bm_mix_hw, (mix_cx, mix_cy, 1.79), 0.155, 0.145, 0.12, segs=22)
    add_cyl(bm_mix_hw, (mix_cx, mix_cy, 1.88), 0.168, 0.168, 0.045, segs=22)
    add_cyl(bm_mix_hw, (mix_cx, mix_cy, 1.925), 0.135, 0.135, 0.050, segs=20)
    for k in range(6):
        ang = math.radians(k * 60.0)
        add_bolt(bm_mix_hw, (mix_cx + 0.152 * math.cos(ang), mix_cy + 0.152 * math.sin(ang), 1.908), radius=0.011, height=0.012)
    bake_objs.append(create_mesh_obj("Washer_TankHardwareAndBridge", bm_mix_hw, mat_steel, smooth=True, split_angle_deg=36.0))

    # Reusable TEFC Electric Drive Motor mounted vertically on top of agitator gearbox!
    # electric_motor shaft extends +Y -> rotating -90 deg around X points shaft straight DOWN (-Z) into gearbox
    # and places the finned TEFC intake fan cowl cleanly on TOP!
    bake_objs.extend(append_common_part(
        "electric_motor.blend",
        "Washer_AgitatorMotor",
        location=(mix_cx, mix_cy, 2.105),
        rotation_euler=(-math.pi * 0.5, 0.0, 0.0),
        scale=(0.68, 0.66, 0.68),
        material_remap=part_mat_remap,
        fallback_mat=mat_teal,
    ))

    # Front Slurry Sight-Level Glass Gauge on Conditioning Tank (-82 deg, facing player-front!)
    sg_ang = math.radians(-82.0)
    sg_nx, sg_ny = math.cos(sg_ang), math.sin(sg_ang)
    sg_x = mix_cx + 0.715 * sg_nx
    sg_y = mix_cy + 0.715 * sg_ny
    bm_sglass = bmesh.new()
    add_cyl(bm_sglass, (sg_x, sg_y, 0.96), 0.020, 0.020, 0.66, segs=14)
    bake_objs.append(create_mesh_obj("Washer_TankSightGlass", bm_sglass, mat_sight_glass, smooth=True, split_angle_deg=40.0))

    # 2D. Animated Agitator Impeller (pivot in Unity at Blender (1.12, -0.20, 1.60), ao_only_local=True)
    bm_agit = bmesh.new()
    # Main vertical machined stainless shaft + flanged shaft coupling near bridge
    add_cyl(bm_agit, (mix_cx, mix_cy, 1.09), 0.040, 0.040, 1.18, segs=18)
    add_cyl(bm_agit, (mix_cx, mix_cy, 1.54), 0.072, 0.072, 0.065, segs=18)
    for k in range(4):
        ang = math.radians(k * 90.0)
        add_bolt(bm_agit, (mix_cx + 0.056 * math.cos(ang), mix_cy + 0.056 * math.sin(ang), 1.578), radius=0.008, height=0.010)
    for bz_tier in (0.72, 1.08):
        add_cyl(bm_agit, (mix_cx, mix_cy, bz_tier), 0.090, 0.090, 0.11, segs=18)
        for b in range(4):
            ang = b * (math.pi * 0.5) + (0.42 if bz_tier > 0.9 else 0.0)
            bx_b = mix_cx + 0.255 * math.cos(ang)
            by_b = mix_cy + 0.255 * math.sin(ang)
            # Pitched hydrofoil impeller blade
            add_box(bm_agit, (bx_b, by_b, bz_tier), (0.37, 0.022, 0.115), rot_euler=(math.radians(28), 0, ang))
            # Blade root gusset collar
            bx_r = mix_cx + 0.115 * math.cos(ang)
            by_r = mix_cy + 0.115 * math.sin(ang)
            add_box(bm_agit, (bx_r, by_r, bz_tier), (0.09, 0.038, 0.065), rot_euler=(0, 0, ang))
    bake_objs.append(create_mesh_obj("Washer_Agitator", bm_agit, mat_stainless, smooth=True, bevel_width=0.003, split_angle_deg=36.0))

    # 2E. Swirling Slurry Liquid Disk inside Conditioning Tank (UNBAKED dynamic)
    bm_mix_liq = bmesh.new()
    add_cyl(bm_mix_liq, (mix_cx, mix_cy, 0.79), 0.556, 0.556, 0.62, segs=32)
    # Sculpted concentric vortex ripple rings on slurry top surface (Z = 1.105)
    add_hollow_ring(bm_mix_liq, (mix_cx, mix_cy, 1.106), 0.44, 0.34, 0.022, segs=32)
    add_hollow_ring(bm_mix_liq, (mix_cx, mix_cy, 1.112), 0.24, 0.16, 0.020, segs=28)
    create_mesh_obj("Washer_MixSlurry", bm_mix_liq, mat_slurry_mix, smooth=True, split_angle_deg=45.0)

    # =========================================================================
    # 3. Rear-Right Seawater Centrifugal Pump, Pressure Filter & Flanged Piping
    # =========================================================================
    # 3A. Pump Skid Plinth, Centrifugal Pump Volute & Sea-Chest Intake
    bm_pump_iron = bmesh.new()
    # Heavy welded skid plinth (Z: 0.34 .. 0.44) + anchor bolts
    add_box(bm_pump_iron, (1.18, 1.42, 0.39), (1.38, 0.88, 0.10))
    for bx in (0.56, 1.80):
        for by in (1.04, 1.80):
            add_bolt(bm_pump_iron, (bx, by, 0.448), radius=0.016, height=0.014)
    # Raised motor bedplate pad on plinth right (top Z = 0.485 for scaled motor feet)
    add_box(bm_pump_iron, (1.56, 1.42, 0.462), (0.48, 0.44, 0.045))
    # Centrifugal Pump Volute Casing at (1.14, 1.42, 0.68)
    add_box(bm_pump_iron, (1.14, 1.42, 0.49), (0.24, 0.32, 0.10))
    add_cyl(bm_pump_iron, (1.14, 1.42, 0.68), 0.235, 0.235, 0.15, segs=26, rot_euler=(0, math.pi * 0.5, 0))
    add_cyl(bm_pump_iron, (1.05, 1.42, 0.68), 0.195, 0.195, 0.045, segs=24, rot_euler=(0, math.pi * 0.5, 0))
    # 8 perimeter volute casing bolts
    for k in range(8):
        ang = math.radians(k * 45.0 + 22.5)
        add_bolt(bm_pump_iron, (1.03, 1.42 + 0.205 * math.cos(ang), 0.68 + 0.205 * math.sin(ang)),
                 radius=0.012, height=0.014, rot_euler=(0.0, math.pi * 0.5, 0.0))
    # Shaft coupling guard cylinder between pump motor (1.56) and volute (1.14)
    add_cyl(bm_pump_iron, (1.30, 1.42, 0.68), 0.095, 0.095, 0.20, segs=18, rot_euler=(0, math.pi * 0.5, 0))
    # Sea-chest vertical suction standpipe under deck feeding pump intake
    add_cyl(bm_pump_iron, (0.98, 1.42, 0.56), 0.068, 0.068, 0.24, segs=16)
    add_pipe_flange(bm_pump_iron, (0.98, 1.42, 0.46), (0, 0, 1), 0.068, bolts=6)
    # Pump top vertical discharge throat with bolted flange
    add_cyl(bm_pump_iron, (1.14, 1.42, 0.89), 0.062, 0.062, 0.12, segs=16)
    add_pipe_flange(bm_pump_iron, (1.14, 1.42, 0.93), (0, 0, 1), 0.062, bolts=6)
    # Industrial gate valve body & bolted bonnet on pump -> filter line
    add_box(bm_pump_iron, (0.94, 1.42, 1.00), (0.12, 0.12, 0.14))
    add_cyl(bm_pump_iron, (0.94, 1.32, 1.00), 0.048, 0.036, 0.10, segs=14, rot_euler=(math.pi * 0.5, 0, 0))
    bake_objs.append(create_mesh_obj("Washer_PumpAssembly", bm_pump_iron, mat_iron, smooth=True, split_angle_deg=36.0))

    # Reusable Industrial Electric Motor driving the Centrifugal Pump!
    # electric_motor shaft along +Y -> rot Z = +90 deg points shaft along -X directly into the pump volute!
    bake_objs.extend(append_common_part(
        "electric_motor.blend",
        "Washer_PumpMotor",
        location=(1.58, 1.42, 0.68),
        rotation_euler=(0.0, 0.0, math.pi * 0.5),
        scale=(0.76, 0.74, 0.76),
        material_remap=part_mat_remap,
        fallback_mat=mat_teal,
    ))

    # 3B. Vertical Seawater Pressure Filter Vessel + Complete Flanged Piping Network
    bm_pipe = bmesh.new()
    # Filter vessel bolted base skirt & anchor bolts (bx=0.68, by=1.42, Z: 0.44..1.66)
    add_cyl(bm_pipe, (0.68, 1.42, 0.48), 0.30, 0.28, 0.08, segs=28)
    for k in range(6):
        ang = math.radians(k * 60.0)
        add_bolt(bm_pipe, (0.68 + 0.285 * math.cos(ang), 1.42 + 0.285 * math.sin(ang), 0.525), radius=0.013, height=0.012)
    # Main pressure cylinder + mid bolted clamp band
    add_cyl(bm_pipe, (0.68, 1.42, 1.00), 0.265, 0.265, 0.96, segs=28)
    add_hollow_ring(bm_pipe, (0.68, 1.42, 1.02), 0.288, 0.262, 0.055, segs=28)
    # Upper bolted blind-flange head collar + stepped pressure dome + 8 head bolts
    add_cyl(bm_pipe, (0.68, 1.42, 1.49), 0.295, 0.295, 0.055, segs=28)
    add_cyl(bm_pipe, (0.68, 1.42, 1.56), 0.255, 0.165, 0.095, segs=28)
    add_cyl(bm_pipe, (0.68, 1.42, 1.625), 0.165, 0.125, 0.045, segs=24)
    for k in range(8):
        ang = math.radians(k * 45.0)
        add_bolt(bm_pipe, (0.68 + 0.270 * math.cos(ang), 1.42 + 0.270 * math.sin(ang), 1.526), radius=0.012, height=0.014)

    # Pump -> Filter discharge pipe with curved elbow and flanges
    add_piping_run(bm_pipe, [(1.14, 1.42, 0.93), (1.14, 1.42, 1.00), (0.88, 1.42, 1.00)], 0.052, segs=12, elbow_radius=0.07)
    add_pipe_flange(bm_pipe, (0.87, 1.42, 1.00), (1, 0, 0), 0.052, bolts=6)
    add_pipe_flange(bm_pipe, (1.01, 1.42, 1.00), (1, 0, 0), 0.052, bolts=6)
    # Seawater Branch A: Filter top -> Conditioning Tank top spray wash inlet (smooth curved elbows!)
    add_piping_run(
        bm_pipe,
        [(0.68, 1.42, 1.64), (0.68, 1.42, 1.88), (1.12, 0.36, 1.88), (1.12, 0.36, 1.46)],
        radius=0.044, segs=12, elbow_radius=0.10, add_flanges_at=(1, 2), add_end_flanges=True,
    )
    # Seawater Branch B: Filter riser -> Overhead Magnetic Drum Spray Manifold (smooth curved elbows!)
    add_piping_run(
        bm_pipe,
        [(0.68, 1.42, 1.86), (0.68, 1.42, 2.54), (0.68, 0.18, 2.54), (-0.90, 0.18, 2.54)],
        radius=0.042, segs=12, elbow_radius=0.10, add_flanges_at=(1, 2),
    )
    # End cap flange on left end of spray manifold + 2 bolted hanger brackets up to top gantry beam
    add_pipe_flange(bm_pipe, (-0.90, 0.18, 2.54), (1, 0, 0), 0.042, bolts=6)
    for hx in (-0.64, 0.44):
        add_cyl(bm_pipe, (hx, 0.18, 2.54), 0.056, 0.056, 0.040, segs=14, rot_euler=(0, math.pi * 0.5, 0))
        add_box(bm_pipe, (hx, 0.18, 2.65), (0.036, 0.036, 0.18))
        add_box(bm_pipe, (hx, 0.01, 2.74), (0.055, 0.40, 0.028))
    # Heavy Slurry Transfer Pipe: Conditioning Tank back-bottom -> Upper Feed Distribution Box
    add_piping_run(
        bm_pipe,
        [(0.78, 0.36, 0.68), (0.78, 1.02, 0.68), (0.36, 1.24, 2.34), (0.36, 0.90, 2.34)],
        radius=0.068, segs=14, elbow_radius=0.14, add_flanges_at=(1, 2), add_end_flanges=True,
    )
    # Mid-span bolted flange on inclined slurry riser + support clamp strut to rear gantry post
    add_pipe_flange(bm_pipe, (0.57, 1.13, 1.51), (-0.42, 0.22, 1.66), 0.068, bolts=6)
    add_box(bm_pipe, (0.72, 1.00, 1.51), (0.28, 0.05, 0.05))
    # Dewatering Basin underside filtrate return drain pipe running back to deck sump
    add_piping_run(
        bm_pipe,
        [(-0.10, -0.66, 0.50), (-0.10, -0.26, 0.50), (-0.10, -0.26, 0.36)],
        radius=0.036, segs=12, elbow_radius=0.06, add_end_flanges=True,
    )
    # Armored electrical conduit from Control Console rear to Power Block along deck + 2 U-saddle clamps
    add_piping_run(
        bm_pipe,
        [(1.10, -1.52, 0.46), (0.94, -1.52, 0.46), (0.94, -1.96, 0.39), (0.26, -1.96, 0.39)],
        radius=0.022, segs=10, elbow_radius=0.05,
    )
    for cx_cl in (0.78, 0.46):
        add_box(bm_pipe, (cx_cl, -1.96, 0.395), (0.028, 0.072, 0.044))
        for sy_cl in (-1.995, -1.925):
            add_bolt(bm_pipe, (cx_cl, sy_cl, 0.382), radius=0.008, height=0.008)
    bake_objs.append(create_mesh_obj("Washer_FilterAndPiping", bm_pipe, mat_steel, smooth=True, split_angle_deg=38.0))

    # 3C. Brass Fittings: Sight-Glass Valves, Filter Gauge Bezel, 5 Threaded Spray Nozzles, Doctor-Blade Mount
    bm_brass = bmesh.new()
    # Sight-glass top & bottom brass elbow valves + slotted guard rods on Conditioning Tank
    for sz in (0.64, 1.28):
        add_cyl(bm_brass, (sg_x, sg_y, sz), 0.032, 0.032, 0.042, segs=14)
        add_pipe_segment(bm_brass, (mix_cx + 0.64 * sg_nx, mix_cy + 0.64 * sg_ny, sz), (sg_x, sg_y, sz), 0.018, segs=12)
        add_cyl(bm_brass, (sg_x + 0.032 * sg_nx, sg_y + 0.032 * sg_ny, sz), 0.022, 0.022, 0.016, segs=6,
                rot_euler=(0.0, math.pi * 0.5, sg_ang))
    for off_side in (-0.028, 0.028):
        tx, ty = -sg_ny * off_side, sg_nx * off_side
        add_cyl(bm_brass, (sg_x + tx, sg_y + ty, 0.96), 0.006, 0.006, 0.64, segs=8)
    # Pressure filter brass gauge bezel & stem
    add_cyl(bm_brass, (0.68, 1.11, 1.26), 0.082, 0.078, 0.045, segs=22, rot_euler=(math.pi * 0.5, 0, 0))
    add_pipe_segment(bm_brass, (0.68, 1.14, 1.26), (0.68, 1.26, 1.26), 0.022, segs=12)
    # 5 detailed threaded brass fan-spray nozzles along overhead spray manifold
    for n in range(5):
        nx = -0.68 + n * 0.30
        # Hex manifold boss
        add_cyl(bm_brass, (nx, 0.18, 2.49), 0.034, 0.034, 0.032, segs=6)
        # Tapered nozzle body + flat fan orifice tip
        add_cyl(bm_brass, (nx, 0.18, 2.445), 0.020, 0.030, 0.062, segs=14)
        add_box(bm_brass, (nx, 0.18, 2.408), (0.046, 0.018, 0.018))
    # Front magnetic drum concentrate doctor-blade brass scraper bar & mounting clamps
    add_box(bm_brass, (-0.10, -0.22, 1.72), (1.42, 0.038, 0.068), rot_euler=(math.radians(32), 0, 0))
    for cx_b in (-0.64, -0.10, 0.44):
        add_bolt(bm_brass, (cx_b, -0.242, 1.732), radius=0.013, height=0.014, rot_euler=(math.radians(58), 0, 0))
    # Brass grease fittings on drum pillow-block bearings & agitator gearbox oil plug
    for cx_g in (-1.06, 0.86):
        add_cyl(bm_brass, (cx_g, 0.32, 2.045), 0.014, 0.010, 0.036, segs=8)
    add_cyl(bm_brass, (mix_cx + 0.145, mix_cy - 0.06, 1.84), 0.018, 0.018, 0.028, segs=6, rot_euler=(0, math.pi * 0.5, 0))
    # Brass valve stem on red gate valve
    add_cyl(bm_brass, (0.94, 1.25, 1.00), 0.016, 0.016, 0.12, segs=12, rot_euler=(math.pi * 0.5, 0, 0))
    bake_objs.append(create_mesh_obj("Washer_BrassFittings", bm_brass, mat_brass, smooth=True, split_angle_deg=35.0))

    # Red Spoked Cast-Iron Gate Valve Handwheel (proper hollow ring + 4 spokes + center nut!)
    bm_valve = bmesh.new()
    vc = (0.94, 1.20, 1.00)
    # Hollow wheel rim along Y
    segs_w = 24
    r_o, r_i, th = 0.115, 0.088, 0.024
    o0, o1, i0, i1 = [], [], [], []
    for k in range(segs_w):
        ang = 2.0 * math.pi * k / segs_w
        ca, sa = math.cos(ang), math.sin(ang)
        o0.append(bm_valve.verts.new((vc[0] + r_o * ca, vc[1] - th * 0.5, vc[2] + r_o * sa)))
        o1.append(bm_valve.verts.new((vc[0] + r_o * ca, vc[1] + th * 0.5, vc[2] + r_o * sa)))
        i0.append(bm_valve.verts.new((vc[0] + r_i * ca, vc[1] - th * 0.5, vc[2] + r_i * sa)))
        i1.append(bm_valve.verts.new((vc[0] + r_i * ca, vc[1] + th * 0.5, vc[2] + r_i * sa)))
    for k in range(segs_w):
        n = (k + 1) % segs_w
        bm_valve.faces.new((o0[k], o0[n], o1[n], o1[k]))
        bm_valve.faces.new((i0[n], i0[k], i1[k], i1[n]))
        bm_valve.faces.new((o1[k], o1[n], i1[n], i1[k]))
        bm_valve.faces.new((i0[k], i0[n], o0[n], o0[k]))
    add_cyl(bm_valve, vc, 0.032, 0.032, 0.032, segs=14, rot_euler=(math.pi * 0.5, 0, 0))
    for k in range(4):
        ang = math.radians(k * 45.0)
        add_box(bm_valve, vc, (0.19, 0.018, 0.020), rot_euler=(0, ang, 0))
    bake_objs.append(create_mesh_obj("Washer_ValveWheel", bm_valve, mat_valve_red, smooth=True, split_angle_deg=38.0))

    # Filter pressure gauge white ceramic dial face
    bm_dial = bmesh.new()
    add_cyl(bm_dial, (0.68, 1.084, 1.26), 0.066, 0.066, 0.014, segs=20, rot_euler=(math.pi * 0.5, 0, 0))
    bake_objs.append(create_mesh_obj("Washer_FilterGaugeDial", bm_dial, mat_ceramic, smooth=True, split_angle_deg=35.0))

    # =========================================================================
    # 4. Stage 2: Elevated Wet Drum Magnetic Separator (center: -0.10, +0.32, 1.88)
    # =========================================================================
    drum_cx, drum_cy, drum_cz = -0.10, 0.32, 1.88
    col_xs = (-1.06, 0.86)
    col_ys = (-0.18, 0.88)

    # 4A. Heavy Structural I-Beam Gantry Frame, Gussets, Pillow-Block Bearings & Drum Gearmotor
    bm_gantry = bmesh.new()
    # 4 vertical I-beam columns (Z: 0.34 .. 2.74) + bolted baseplates + base gussets
    for cx in col_xs:
        for cy in col_ys:
            add_ibeam_z(bm_gantry, cx, cy, DECK_TOP_Z, 2.74, 0.145, 0.145, flange_t=0.026, web_t=0.026)
            # Bolted heavy base footplate
            add_box(bm_gantry, (cx, cy, DECK_TOP_Z + 0.025), (0.28, 0.28, 0.050))
            for bx_b in (-0.10, 0.10):
                for by_b in (-0.10, 0.10):
                    add_bolt(bm_gantry, (cx + bx_b, cy + by_b, DECK_TOP_Z + 0.058), radius=0.015, height=0.015)
            # Base triangular knee gussets
            dx_g = 0.11 if cx < 0 else -0.11
            add_gusset_xz(bm_gantry, (cx + (0.072 if dx_g > 0 else -0.072), cy, DECK_TOP_Z + 0.05), dx_g, 0.16, 0.022)
    # Side horizontal bearing I-beams supporting the magnetic drum (Z = 1.72)
    for cx in col_xs:
        add_ibeam_y(bm_gantry, cx, -0.26, 0.96, 1.72, 0.155, 0.145, flange_t=0.024, web_t=0.024)
        # Split cast-iron pillow-block bearing housing at (cx, drum_cy, drum_cz)
        add_box(bm_gantry, (cx, drum_cy, 1.83), (0.18, 0.34, 0.12))
        add_cyl(bm_gantry, (cx, drum_cy, drum_cz), 0.135, 0.135, 0.20, segs=22, rot_euler=(0, math.pi * 0.5, 0))
        add_box(bm_gantry, (cx, drum_cy, 1.98), (0.15, 0.26, 0.045))
        for by_b in (-0.125, 0.125):
            add_bolt(bm_gantry, (cx, drum_cy + by_b, 2.015), radius=0.017, height=0.018)
    # Top longitudinal & cross gantry I-beams (Z = 2.74) + bolted corner splice plates + diagonal knee gussets
    for cy in col_ys:
        add_ibeam_x(bm_gantry, -1.16, 0.96, cy, 2.74, 0.135, 0.135, flange_t=0.024, web_t=0.022)
        # Corner triangular knee gussets
        add_gusset_xz(bm_gantry, (-0.985, cy, 2.67),  0.22, -0.22, 0.022)
        add_gusset_xz(bm_gantry, ( 0.785, cy, 2.67), -0.22, -0.22, 0.022)
    for cx in col_xs:
        add_ibeam_y(bm_gantry, cx, -0.26, 0.96, 2.74, 0.135, 0.135, flange_t=0.024, web_t=0.022)
        add_gusset_yz(bm_gantry, (cx, -0.105, 2.67),  0.20, -0.20, 0.022)
        add_gusset_yz(bm_gantry, (cx,  0.805, 2.67), -0.20, -0.20, 0.022)
    # Corner bolted gusset splice plates at top 4 junctions
    for cx in col_xs:
        for cy in col_ys:
            add_box(bm_gantry, (cx, cy, 2.74), (0.175, 0.175, 0.165))
            for bz in (2.69, 2.79):
                add_bolt(bm_gantry, (cx, cy + (-0.095 if cy < 0 else 0.095), bz), radius=0.013, height=0.012,
                         rot_euler=(math.pi * 0.5, 0, 0))
    # Lower structural tie I-beams under separation tank (Z = 1.00)
    for cy in col_ys:
        add_ibeam_x(bm_gantry, -1.00, 0.80, cy, 1.00, 0.115, 0.125, flange_t=0.020, web_t=0.020)
    # Side Drum Drive Chain-Case & Compact Gearhead on left bearing side (bx = -1.19)
    add_box(bm_gantry, (-1.19, drum_cy + 0.08, 1.72), (0.11, 0.28, 0.48))
    add_cyl(bm_gantry, (-1.19, drum_cy, drum_cz), 0.125, 0.125, 0.12, segs=20, rot_euler=(0, math.pi * 0.5, 0))
    add_cyl(bm_gantry, (-1.19, drum_cy + 0.16, 1.54), 0.105, 0.105, 0.12, segs=20, rot_euler=(0, math.pi * 0.5, 0))
    add_cyl(bm_gantry, (-1.30, drum_cy + 0.16, 1.54), 0.095, 0.095, 0.16, segs=18, rot_euler=(0, math.pi * 0.5, 0))
    for k in range(6):
        ang = math.radians(k * 60.0)
        add_bolt(bm_gantry, (-1.252, drum_cy + 0.095 * math.cos(ang), drum_cz + 0.095 * math.sin(ang)),
                 radius=0.009, height=0.010, rot_euler=(0, math.pi * 0.5, 0))
    # Bolted beacon mounting plinth on top of rear gantry beam (-0.10, 0.88, 2.81)
    add_box(bm_gantry, (drum_cx, 0.88, 2.815), (0.19, 0.19, 0.024))
    bake_objs.append(create_mesh_obj("Washer_GantryFrame", bm_gantry, mat_iron, smooth=True, bevel_width=0.004, split_angle_deg=36.0))

    # Reusable Caged Warning Beacon on top gantry beam (Beacon_Lens -> Washer_StatusLed!)
    beacon_baked, beacon_dyn = append_common_part(
        "beacon_warning_light.blend",
        "Washer_Beacon",
        location=(drum_cx, 0.88, 2.827),
        scale=(1.15, 1.15, 1.15),
        material_remap=part_mat_remap,
        fallback_mat=mat_iron,
        distort=0.25,
        seed=304,
        pin_plane="bottom",
        unbaked_mat_names=unbaked_mat_names,
    )
    bake_objs.extend(beacon_baked)
    for dobj in beacon_dyn:
        if dobj.name.endswith("Beacon_Lens"):
            dobj.name = "Washer_StatusLed"

    # 4B. Semi-Countercurrent Wet Separation Tank, Upper Feed Box & Concentrate Launder
    bm_sep_tank = bmesh.new()
    # Tank floor + side walls
    add_box(bm_sep_tank, (drum_cx, 0.34, 1.10), (1.76, 1.24, 0.08))
    add_box(bm_sep_tank, (-0.95, 0.34, 1.40), (0.06, 1.24, 0.52))
    add_box(bm_sep_tank, ( 0.75, 0.34, 1.40), (0.06, 1.24, 0.52))
    # Front weir wall (lower lip for concentrate discharge) + horizontal stiffener lip
    add_box(bm_sep_tank, (drum_cx, -0.25, 1.34), (1.64, 0.06, 0.40))
    add_box(bm_sep_tank, (drum_cx, -0.285, 1.53), (1.72, 0.055, 0.036))
    # Exterior vertical stiffener ribs & rivets on front/back/side tank walls
    for rx in (-0.82, -0.46, -0.10, 0.26, 0.62):
        add_box(bm_sep_tank, (rx, -0.288, 1.33), (0.048, 0.028, 0.38))
        add_box(bm_sep_tank, (rx,  0.968, 1.36), (0.048, 0.028, 0.44))
        for bz in (1.20, 1.44):
            add_bolt(bm_sep_tank, (rx, -0.308, bz), radius=0.011, height=0.010, rot_euler=(math.pi * 0.5, 0, 0))
            add_bolt(bm_sep_tank, (rx,  0.988, bz), radius=0.011, height=0.010, rot_euler=(math.pi * 0.5, 0, 0))
    # Back weir wall (by = +0.93, with center tailings discharge notch)
    add_box(bm_sep_tank, (-0.64, 0.93, 1.38), (0.56, 0.06, 0.48))
    add_box(bm_sep_tank, ( 0.44, 0.93, 1.38), (0.56, 0.06, 0.48))
    add_box(bm_sep_tank, (drum_cx, 0.93, 1.24), (0.52, 0.06, 0.20))
    # Flanged tailings outlet box on back weir
    add_box(bm_sep_tank, (drum_cx, 1.00, 1.30), (0.48, 0.14, 0.20))
    # Curved splash cheek shields flanking the rotating drum ends
    for sx_c in (-0.91, 0.71):
        add_box(bm_sep_tank, (sx_c, 0.34, 1.92), (0.045, 0.98, 0.56))
        add_box(bm_sep_tank, (sx_c, 0.34, 2.21), (0.068, 1.02, 0.032))
    # Upper Feed Distribution Box behind top of drum + bolted top inspection lid & stiffeners
    add_box(bm_sep_tank, (drum_cx, 0.86, 2.24), (1.38, 0.28, 0.26))
    add_box(bm_sep_tank, (drum_cx, 0.86, 2.382), (1.44, 0.33, 0.028))
    for bx in (-0.68, -0.30, 0.10, 0.48):
        add_bolt(bm_sep_tank, (bx, 0.74, 2.404), radius=0.011, height=0.011)
        add_bolt(bm_sep_tank, (bx, 0.98, 2.404), radius=0.011, height=0.011)
    # Front Inclined Concentrate Launder Chute (3-sided open U-channel with folded lips & underside braces!)
    launder_rot = (math.radians(-42), 0, 0)
    add_box(bm_sep_tank, (drum_cx, -0.56, 1.29), (1.02, 0.94, 0.05), rot_euler=launder_rot)
    add_box(bm_sep_tank, (drum_cx - 0.50, -0.56, 1.37), (0.05, 0.94, 0.18), rot_euler=launder_rot)
    add_box(bm_sep_tank, (drum_cx + 0.50, -0.56, 1.37), (0.05, 0.94, 0.18), rot_euler=launder_rot)
    # Folded top lips on launder side walls
    add_box(bm_sep_tank, (drum_cx - 0.515, -0.51, 1.44), (0.08, 0.94, 0.028), rot_euler=launder_rot)
    add_box(bm_sep_tank, (drum_cx + 0.515, -0.51, 1.44), (0.08, 0.94, 0.028), rot_euler=launder_rot)
    # Underside steel support struts holding up the inclined launder
    for sx_l in (-0.48, 0.28):
        add_pipe_segment(bm_sep_tank, (sx_l, -0.22, 1.04), (sx_l, -0.66, 1.18), 0.028, segs=10)
    bake_objs.append(create_mesh_obj("Washer_SeparationTrough", bm_sep_tank, mat_teal, smooth=False, bevel_width=0.005))

    # 4C. Animated Horizontal Wet Magnetic Drum (pivot at (-0.10, +0.32, 1.88), ao_only_local=True, ZERO ballooning!)
    bm_drum = bmesh.new()
    # Main brushed stainless cylinder shell (32 segments, crisp EdgeSplit!)
    add_cyl(bm_drum, (drum_cx, drum_cy, drum_cz), 0.485, 0.485, 1.46, segs=32, rot_euler=(0, math.pi * 0.5, 0))
    # Central machined drive shaft extending through pillow block bearings
    add_cyl(bm_drum, (drum_cx, drum_cy, drum_cz), 0.072, 0.072, 2.26, segs=18, rot_euler=(0, math.pi * 0.5, 0))
    # Stepped bolted end retaining flanges & recessed inner hub caps + 12 bolts per end!
    for sx_e, sgn in ((drum_cx - 0.72, -1.0), (drum_cx + 0.72, 1.0)):
        add_cyl(bm_drum, (sx_e, drum_cy, drum_cz), 0.525, 0.525, 0.044, segs=32, rot_euler=(0, math.pi * 0.5, 0))
        add_hollow_ring_x(bm_drum, (sx_e + sgn * 0.022, drum_cy, drum_cz), 0.515, 0.36, 0.018, segs=32)
        add_cyl(bm_drum, (sx_e + sgn * 0.025, drum_cy, drum_cz), 0.165, 0.155, 0.032, segs=18, rot_euler=(0, math.pi * 0.5, 0))
        for k in range(12):
            ang = math.radians(k * 30.0)
            add_bolt(bm_drum, (sx_e + sgn * 0.032, drum_cy + 0.44 * math.cos(ang), drum_cz + 0.44 * math.sin(ang)),
                     radius=0.014, height=0.014, rot_euler=(0, math.pi * 0.5, 0))
    # 8 Chamfered Trapezoidal Axial Magnetic Pole Lifter Ribs + circumferential band grooves
    for r in range(8):
        ang = r * (math.pi * 0.25)
        ry = drum_cy + 0.492 * math.cos(ang)
        rz = drum_cz + 0.492 * math.sin(ang)
        add_box(bm_drum, (drum_cx, ry, rz), (1.40, 0.030, 0.044), rot_euler=(ang, 0, 0))
        # Raised rib clamp straps at thirds along the drum
        for bx_r in (drum_cx - 0.46, drum_cx, drum_cx + 0.46):
            ry2 = drum_cy + 0.506 * math.cos(ang)
            rz2 = drum_cz + 0.506 * math.sin(ang)
            add_box(bm_drum, (bx_r, ry2, rz2), (0.065, 0.022, 0.052), rot_euler=(ang, 0, 0))
    # 2 Subtle circumferential reinforcing weld bands on drum surface
    for bx_w in (drum_cx - 0.46, drum_cx + 0.46):
        add_cyl(bm_drum, (bx_w, drum_cy, drum_cz), 0.494, 0.494, 0.034, segs=32, rot_euler=(0, math.pi * 0.5, 0))
    bake_objs.append(create_mesh_obj("Washer_MagneticDrum", bm_drum, mat_stainless, smooth=True, bevel_width=0.0, split_angle_deg=34.0))

    # 4D. Twin Laminated Copper Electromagnetic Excitation Coils + Ceramic Insulator Standoffs
    bm_coils = bmesh.new()
    for sx in (drum_cx - 0.82, drum_cx + 0.82):
        # 5 stacked laminated copper winding rings per coil (crisp grooves, rich warm copper visibility!)
        for w in range(5):
            wx = sx - 0.056 + w * 0.028
            add_cyl(bm_coils, (wx, drum_cy, drum_cz), 0.432, 0.432, 0.021, segs=28, rot_euler=(0, math.pi * 0.5, 0))
        # Inner solid copper core sleeve
        add_cyl(bm_coils, (sx, drum_cy, drum_cz), 0.398, 0.398, 0.145, segs=24, rot_euler=(0, math.pi * 0.5, 0))
        # Heavy flat copper excitation busbar rising to top gantry
        add_box(bm_coils, (sx, drum_cy + 0.34, 2.34), (0.044, 0.028, 0.68))
        # Terminal lug block at coil top
        add_box(bm_coils, (sx, drum_cy + 0.32, 2.02), (0.075, 0.065, 0.075))
    # Top horizontal copper collector busbar linking both coils
    add_box(bm_coils, (drum_cx, drum_cy + 0.34, 2.66), (1.72, 0.036, 0.036))
    bake_objs.append(create_mesh_obj("Washer_MagnetCoils", bm_coils, mat_copper, smooth=True, split_angle_deg=34.0))

    # Cast-iron coil bobbin retaining cheek plates + ceramic stand-off insulators on top busbar
    bm_coil_hw = bmesh.new()
    for sx in (drum_cx - 0.82, drum_cx + 0.82):
        for off_x in (-0.075, 0.075):
            add_hollow_ring_x(bm_coil_hw, (sx + off_x, drum_cy, drum_cz), 0.448, 0.165, 0.016, segs=28)
    bake_objs.append(create_mesh_obj("Washer_CoilCheeks", bm_coil_hw, mat_iron, smooth=True, split_angle_deg=34.0))

    bm_ins = bmesh.new()
    for ix in (drum_cx - 0.55, drum_cx, drum_cx + 0.55):
        # Ribbed ceramic insulator standoffs suspending top copper collector bar from gantry beam
        add_cyl(bm_ins, (ix, drum_cy + 0.46, 2.66), 0.032, 0.032, 0.16, segs=14, rot_euler=(math.pi * 0.5, 0, 0))
        for ry in (0.41, 0.46, 0.51):
            add_cyl(bm_ins, (ix, drum_cy + ry, 2.66), 0.048, 0.048, 0.018, segs=14, rot_euler=(math.pi * 0.5, 0, 0))
    bake_objs.append(create_mesh_obj("Washer_BusbarInsulators", bm_ins, mat_ceramic, smooth=True, split_angle_deg=35.0))

    # 4E. Animated Concentrate Flow Ribbon down Front Inclined Launder (UNBAKED dynamic)
    bm_stream = bmesh.new()
    add_box(bm_stream, (drum_cx, -0.56, 1.328), (0.86, 0.90, 0.034), rot_euler=launder_rot)
    # Subtle longitudinal flow ripple ridges sitting snugly inside the launder
    for rx in (-0.30, -0.10, 0.10):
        add_box(bm_stream, (rx, -0.56, 1.345), (0.08, 0.86, 0.014), rot_euler=launder_rot)
    # Curved waterfall lip dropping cleanly from launder lower edge into the Front Dewatering Basin
    add_box(bm_stream, (drum_cx, -0.89, 0.91), (0.80, 0.052, 0.22))
    create_mesh_obj("Washer_SlurryStream", bm_stream, mat_slurry_stream, smooth=True, split_angle_deg=45.0)

    # =========================================================================
    # 5. Rear-Left Tailings Hydrocyclone & Clarifier Settling Tank (-1.48, +1.36)
    # =========================================================================
    clar_cx, clar_cy = -1.48, 1.36

    # 5A. Clarifier Teal Tank Shell + Conical Settling Hopper + Hydrocyclone Cone (crisp EdgeSplit!)
    bm_clar = bmesh.new()
    # Cylindrical upper clarifier tank (Z: 0.72 .. 1.62)
    add_hollow_ring(bm_clar, (clar_cx, clar_cy, 1.17), 0.50, 0.44, 0.90, segs=32)
    # Conical settling hopper bottom (Z: 0.46 .. 0.72)
    add_cyl(bm_clar, (clar_cx, clar_cy, 0.59), 0.12, 0.50, 0.26, segs=32)
    # Internal overflow weir trough collar inside top rim
    add_hollow_ring(bm_clar, (clar_cx, clar_cy, 1.50), 0.44, 0.36, 0.06, segs=32)
    # Hydrocyclone main tangential cylinder + tapered conical body
    hc_x, hc_y = -1.12, 1.10
    add_cyl(bm_clar, (hc_x, hc_y, 1.94), 0.165, 0.165, 0.26, segs=22)
    add_cyl(bm_clar, (hc_x, hc_y, 1.62), 0.048, 0.165, 0.38, segs=22)
    # Tangential involute inlet scroll box entering hydrocyclone side
    add_box(bm_clar, (hc_x + 0.14, hc_y - 0.07, 1.96), (0.18, 0.12, 0.14), rot_euler=(0, 0, math.radians(-18)))
    bake_objs.append(create_mesh_obj("Washer_TailingsClarifier", bm_clar, mat_teal, smooth=True, split_angle_deg=34.0))

    # 5B. Clarifier Steel Hoops, Cross-Braced Support Frame, Hydrocyclone Flanges & Tailings Pipe
    bm_clar_hw = bmesh.new()
    # Top rim flange + mid stiffening hoop + bolts
    add_hollow_ring(bm_clar_hw, (clar_cx, clar_cy, 1.63), 0.535, 0.435, 0.038, segs=32)
    add_hollow_ring(bm_clar_hw, (clar_cx, clar_cy, 1.16), 0.525, 0.496, 0.055, segs=32)
    add_hollow_ring(bm_clar_hw, (clar_cx, clar_cy, 0.75), 0.530, 0.496, 0.060, segs=32)
    for k in range(12):
        ang = 2.0 * math.pi * k / 12
        add_bolt(bm_clar_hw, (clar_cx + 0.510 * math.cos(ang), clar_cy + 0.510 * math.sin(ang), 1.656), radius=0.011, height=0.010)
    # 4 heavy steel legs with bolted baseplates & horizontal ring tie-bars
    leg_pts = []
    for l_ang in (45, 135, 225, 315):
        rad = math.radians(l_ang)
        lx = clar_cx + 0.44 * math.cos(rad)
        ly = clar_cy + 0.44 * math.sin(rad)
        leg_pts.append((lx, ly))
        add_box(bm_clar_hw, (lx, ly, 0.56), (0.075, 0.075, 0.44), rot_euler=(0, 0, rad))
        add_box(bm_clar_hw, (lx, ly, DECK_TOP_Z + 0.018), (0.145, 0.145, 0.036), rot_euler=(0, 0, rad))
        add_bolt(bm_clar_hw, (lx, ly, DECK_TOP_Z + 0.042), radius=0.013, height=0.012)
    for i in range(4):
        p0, p1 = leg_pts[i], leg_pts[(i + 1) % 4]
        add_pipe_segment(bm_clar_hw, (p0[0], p0[1], 0.50), (p1[0], p1[1], 0.50), 0.022, segs=10)
    # Bottom underflow discharge elbow + cleanout flange under settling cone
    add_piping_run(bm_clar_hw, [(clar_cx, clar_cy, 0.47), (clar_cx, clar_cy, 0.39), (clar_cx + 0.38, clar_cy, 0.39)],
                   radius=0.042, segs=14, elbow_radius=0.05, add_end_flanges=True)
    # Hydrocyclone bolted top vortex-finder flange, mid cone flange, apex nozzle & clamp bracket
    add_cyl(bm_clar_hw, (hc_x, hc_y, 2.08), 0.195, 0.195, 0.036, segs=22)
    add_cyl(bm_clar_hw, (hc_x, hc_y, 1.80), 0.192, 0.192, 0.034, segs=22)
    add_cyl(bm_clar_hw, (hc_x, hc_y, 1.41), 0.068, 0.056, 0.045, segs=16)
    for k in range(6):
        ang = math.radians(k * 60.0)
        add_bolt(bm_clar_hw, (hc_x + 0.175 * math.cos(ang), hc_y + 0.175 * math.sin(ang), 2.106), radius=0.010, height=0.010)
    # Curved overflow gooseneck pipe from hydrocyclone top vortex finder into clarifier center
    add_piping_run(bm_clar_hw, [(hc_x, hc_y, 2.09), (hc_x, hc_y, 2.28), (clar_cx, clar_cy, 2.28), (clar_cx, clar_cy, 1.68)],
                   radius=0.040, segs=14, elbow_radius=0.09, add_flanges_at=(1,))
    # Mounting bracket clamping hydrocyclone to clarifier rim
    add_box(bm_clar_hw, (-1.22, 1.18, 1.66), (0.28, 0.065, 0.065), rot_euler=(0, 0, math.radians(-38)))
    # Smooth curved tailings pipe from separation tank back weir to hydrocyclone tangential inlet
    add_piping_run(
        bm_clar_hw,
        [(drum_cx, 1.02, 1.30), (-0.42, 1.12, 1.30), (-0.72, 1.06, 1.96), (hc_x + 0.18, hc_y - 0.07, 1.96)],
        radius=0.056, segs=16, elbow_radius=0.11, add_flanges_at=(1, 2), add_end_flanges=True,
    )
    bake_objs.append(create_mesh_obj("Washer_ClarifierHardware", bm_clar_hw, mat_steel, smooth=True, split_angle_deg=36.0))

    # =========================================================================
    # 6. Stage 3: Front Dewatering Basin, Reciprocating Scraper Gate &
    #    9-Roller Left Discharge Bed -> Reusable Left Conveyor Outlet Portal
    #    Line axis: by = -1.05, roller top surface = 0.65m (CONVEYOR_SURFACE_Z)
    # =========================================================================
    out_cy = -1.05

    # 6A. Dewatering Basin + Roller Conveyor Frame + Pneumatic Scraper Actuator
    bm_out = bmesh.new()
    # Dewatering basin base plinth (bx: -0.58 .. +0.38, Z: 0.34 .. 0.61)
    add_box(bm_out, (-0.10, out_cy, 0.475), (0.96, 0.78, 0.27))
    # Bolted deck anchor flange along basin bottom
    add_box(bm_out, (-0.10, out_cy, DECK_TOP_Z + 0.018), (1.04, 0.86, 0.036))
    for bx in (-0.54, -0.10, 0.34):
        for by in (out_cy - 0.40, out_cy + 0.40):
            add_bolt(bm_out, (bx, by, DECK_TOP_Z + 0.042), radius=0.014, height=0.012)
    # Basin front/back/right walls (left side bx = -0.58 is OPEN onto the roller bed!)
    add_box(bm_out, (-0.10, out_cy - 0.36, 0.80), (0.96, 0.06, 0.38))
    add_box(bm_out, (-0.10, out_cy + 0.36, 0.80), (0.96, 0.06, 0.38))
    add_box(bm_out, ( 0.35, out_cy, 0.80), (0.06, 0.66, 0.38))
    # Folded top rim flanges on basin walls
    add_box(bm_out, (-0.10, out_cy - 0.37, 0.99), (1.00, 0.088, 0.028))
    add_box(bm_out, (-0.10, out_cy + 0.37, 0.99), (1.00, 0.088, 0.028))
    add_box(bm_out, ( 0.36, out_cy, 0.99), (0.088, 0.74, 0.028))
    # Vertical stiffener ribs on basin front/back ends (leaving center clear for 5-bar LED display!)
    for bx_r in (-0.50, 0.30):
        add_box(bm_out, (bx_r, out_cy - 0.398, 0.74), (0.055, 0.026, 0.48))
        add_box(bm_out, (bx_r, out_cy + 0.398, 0.74), (0.055, 0.026, 0.48))
        for bz_r in (0.56, 0.90):
            add_bolt(bm_out, (bx_r, out_cy - 0.418, bz_r), radius=0.011, height=0.010, rot_euler=(math.pi * 0.5, 0, 0))
            add_bolt(bm_out, (bx_r, out_cy + 0.418, bz_r), radius=0.011, height=0.010, rot_euler=(math.pi * 0.5, 0, 0))
    # Perforated/slatted stainless dewatering screen ribs on basin floor (Z = 0.612)
    for sx_sc in range(8):
        add_box(bm_out, (-0.48 + sx_sc * 0.11, out_cy, 0.614), (0.024, 0.62, 0.014))
    # Overhead guide rail stanchions & twin rail frame for reciprocating scraper
    for sy in (out_cy - 0.36, out_cy + 0.36):
        add_box(bm_out, ( 0.35, sy, 1.09), (0.075, 0.075, 0.22))
        add_box(bm_out, (-0.55, sy, 1.09), (0.075, 0.075, 0.22))
        # Upper guide rail bar
        add_box(bm_out, (-0.10, sy, 1.21), (1.04, 0.068, 0.045))
        # End-stop bolted caps
        add_box(bm_out, ( 0.41, sy, 1.18), (0.028, 0.085, 0.095))
        add_box(bm_out, (-0.61, sy, 1.18), (0.028, 0.085, 0.095))
    # Pneumatic/hydraulic actuator cylinder mounted on right end of scraper frame (+X side, braced to basin!)
    add_cyl(bm_out, (0.58, out_cy, 1.18), 0.054, 0.054, 0.34, segs=16, rot_euler=(0, math.pi * 0.5, 0))
    add_box(bm_out, (0.40, out_cy, 1.18), (0.036, 0.14, 0.14))
    add_box(bm_out, (0.76, out_cy, 1.18), (0.036, 0.13, 0.13))
    # Support bracket & gusset anchoring actuator underside cleanly to right basin rim
    add_box(bm_out, (0.56, out_cy, 1.10), (0.34, 0.06, 0.032))
    add_gusset_xz(bm_out, (0.38, out_cy, 1.09), 0.26, -0.16, 0.026)
    # Left 9-Roller Staging Bed heavy C-channel side rails (bx: -0.58 .. -1.74, inner W=0.64, outer W=0.76)
    for sy, sgn in ((out_cy - 0.35, -1.0), (out_cy + 0.35, 1.0)):
        add_box(bm_out, (-1.16, sy, 0.63), (1.18, 0.062, 0.165))
        # Folded top & bottom C-channel flange lips
        add_box(bm_out, (-1.16, sy + sgn * 0.015, 0.715), (1.18, 0.085, 0.024))
        add_box(bm_out, (-1.16, sy + sgn * 0.015, 0.545), (1.18, 0.085, 0.024))
    # Roller bed underside drip tray pan
    add_box(bm_out, (-1.16, out_cy, 0.545), (1.16, CONVEYOR_INNER_W + 0.02, 0.024))
    # Heavy bolted trestle support legs & cross-ties under roller bed (Z: 0.34 .. 0.54)
    for lx in (-0.74, -1.36):
        for sy in (out_cy - 0.32, out_cy + 0.32):
            add_box(bm_out, (lx, sy, 0.44), (0.088, 0.078, 0.20))
            add_box(bm_out, (lx, sy, DECK_TOP_Z + 0.016), (0.16, 0.15, 0.032))
            add_bolt(bm_out, (lx, sy, DECK_TOP_Z + 0.038), radius=0.013, height=0.012)
        add_box(bm_out, (lx, out_cy, 0.43), (0.048, 0.58, 0.052))
    # Bolted deck collar pads around left outlet portal legs (clean transition onto Z=0.34 deck!)
    for sy_p in (out_cy - 0.315, out_cy + 0.315):
        add_box(bm_out, (-1.90, sy_p, DECK_TOP_Z + 0.016), (0.21, 0.165, 0.032))
        for bx_p in (-1.97, -1.83):
            add_bolt(bm_out, (bx_p, sy_p, DECK_TOP_Z + 0.038), radius=0.013, height=0.012)
    bake_objs.append(create_mesh_obj("Washer_OutputBayAndFrame", bm_out, mat_steel, smooth=True, bevel_width=0.004, split_angle_deg=36.0))

    # Machined stainless twin linear guide rods for the scraper + pneumatic piston rod
    bm_srods = bmesh.new()
    for sy in (out_cy - 0.36, out_cy + 0.36):
        add_cyl(bm_srods, (-0.10, sy, 1.155), 0.018, 0.018, 0.98, segs=14, rot_euler=(0, math.pi * 0.5, 0))
    add_cyl(bm_srods, (0.35, out_cy, 1.18), 0.019, 0.019, 0.18, segs=14, rot_euler=(0, math.pi * 0.5, 0))
    bake_objs.append(create_mesh_obj("Washer_ScraperGuideRods", bm_srods, mat_stainless_static, smooth=True, split_angle_deg=38.0))

    # Reusable High-Precision Standardized Conveyor Outlet Portal (outer mouth at bx = -2.10)
    bake_objs.extend(append_common_part(
        "conveyor_portal.blend",
        "Washer_OutletPortal",
        location=(-1.74, out_cy, 0.0),
        rotation_euler=(0.0, 0.0, math.pi),
        material_remap=part_mat_remap,
        fallback_mat=mat_steel,
    ))

    # Reusable 5-Segment Recessed Progress LED Bar mounted on front face of Dewatering Basin!
    bar_baked, bar_dyn = append_common_part(
        "display_led_bar5.blend",
        "Washer_LedBar",
        location=(-0.10, out_cy - 0.390, 0.77),
        scale=(1.38, 1.25, 1.25),
        material_remap=part_mat_remap,
        fallback_mat=mat_iron,
        distort=0.18,
        seed=305,
        pin_plane="back",
        unbaked_mat_names=unbaked_mat_names,
    )
    bake_objs.extend(bar_baked)
    for dobj in bar_dyn:
        for i in range(5):
            if dobj.name.endswith(f"ProgressBar_{i}"):
                dobj.name = f"Washer_Bar_{i}"

    # 6B. 9 Stainless Steel Rollers (top surface = exact 0.650m = CONVEYOR_SURFACE_Z!) + side bearing caps
    bm_rollers = bmesh.new()
    for i in range(9):
        rx = -0.68 - i * 0.16
        add_cyl(bm_rollers, (rx, out_cy, CONVEYOR_SURFACE_Z - 0.042), 0.042, 0.042, 0.625, segs=18, rot_euler=(math.pi * 0.5, 0, 0))
        # Recessed end hub axle stubs protruding into C-channel rails
        add_cyl(bm_rollers, (rx, out_cy, CONVEYOR_SURFACE_Z - 0.042), 0.016, 0.016, 0.78, segs=12, rot_euler=(math.pi * 0.5, 0, 0))
    bake_objs.append(create_mesh_obj("Washer_OutputRollers", bm_rollers, mat_stainless_static, smooth=True, split_angle_deg=36.0))

    # Roller outer bearing bolt caps along side rails
    bm_rbear = bmesh.new()
    for i in range(7):
        rx = -0.68 - i * 0.16
        for sy, sgn in ((out_cy - 0.388, -1.0), (out_cy + 0.388, 1.0)):
            add_cyl(bm_rbear, (rx, sy, CONVEYOR_SURFACE_Z - 0.042), 0.024, 0.022, 0.022, segs=12, rot_euler=(math.pi * 0.5, 0, 0))
            add_bolt(bm_rbear, (rx, sy + sgn * 0.014, CONVEYOR_SURFACE_Z - 0.042), radius=0.009, height=0.008,
                     rot_euler=(math.pi * 0.5, 0, 0))
    bake_objs.append(create_mesh_obj("Washer_RollerBearings", bm_rbear, mat_iron, smooth=True, split_angle_deg=38.0))

    # 6C. Animated Dewatering Basin Slurry Fill (pivot at bottom center (-0.10, out_cy, 0.615), UNBAKED)
    bm_fill = bmesh.new()
    add_box(bm_fill, (-0.10, out_cy, 0.755), (0.80, 0.60, 0.27))
    create_mesh_obj("Washer_BasinSlurryFill", bm_fill, mat_basin_fill, smooth=False, bevel_width=0.010)

    # 6D. Animated Reciprocating Dewatering Scraper Gate (ao_only_local=True, strokes along -X Blender / +X Unity)
    bm_scraper = bmesh.new()
    # Reinforced vertical pusher blade inside basin at rest position bx = +0.26
    add_box(bm_scraper, (0.26, out_cy, 0.785), (0.042, 0.58, 0.24))
    # Rear stiffening ribs on pusher blade
    for sy_r in (out_cy - 0.20, out_cy, out_cy + 0.20):
        add_box(bm_scraper, (0.295, sy_r, 0.785), (0.036, 0.032, 0.22))
    # Bottom beveled wiper lip
    add_box(bm_scraper, (0.252, out_cy, 0.652), (0.056, 0.58, 0.032))
    # Top carriage crossbeam riding on overhead rails at Z = 1.18
    add_box(bm_scraper, (0.26, out_cy, 1.19), (0.13, 0.84, 0.085))
    # 4 Linear bearing sleeve blocks gripping the twin stainless guide rods
    for sy_b in (out_cy - 0.36, out_cy + 0.36):
        add_box(bm_scraper, (0.26, sy_b, 1.155), (0.16, 0.085, 0.072))
        for bx_b in (0.20, 0.32):
            add_bolt(bm_scraper, (bx_b, sy_b, 1.240), radius=0.011, height=0.010)
    # Twin vertical struts + diagonal bracing gussets
    for sy_s in (out_cy - 0.22, out_cy + 0.22):
        add_box(bm_scraper, (0.26, sy_s, 1.01), (0.050, 0.048, 0.28))
        add_gusset_xz(bm_scraper, (0.285, sy_s, 1.14), 0.07, -0.10, 0.022)
    bake_objs.append(create_mesh_obj("Washer_ScraperGate", bm_scraper, mat_hazard_mov, smooth=False, bevel_width=0.004))

    # =========================================================================
    # 7. Front-Right Modular Control Console & Riveted Warning Decals
    # =========================================================================
    con_x, con_y, con_z = 1.32, -1.46, DECK_TOP_Z
    console_layout = {}
    con_baked, con_dyn = build_modular_control_console(
        "Washer",
        (con_x, con_y, con_z),
        material_remap=part_mat_remap,
        fallback_mat=mat_iron,
        rig_out=instrument_rigs,
        seed_base=319,
        breaker_side="-x",
        unbaked_mat_names=unbaked_mat_names,
        layout_out=console_layout,
    )
    bake_objs.extend(con_baked)

    rig_path = os.path.join(OUT_DIR, "ore_washer_instruments.txt")
    write_instrument_manifest(rig_path, instrument_rigs)
    print(f"[OreWasher] Wrote {len(instrument_rigs)} animated instrument rigs -> {rig_path}")

    # 3 Slightly-Crooked Riveted Metal Warning Plaques (kept outside baked atlas for razor-sharp graphics)
    create_decal_plate("Washer_Decal_HV", console_layout["decal_pos"], 0.25, 0.19, 0.012,
                       (0.0, math.radians(-2.5), 0.0), mat_warn_hv)
    create_decal_plate("Washer_Decal_Drum", (-0.78, -0.312, 1.38), 0.25, 0.19, 0.012,
                       (0.0, math.radians(-3.5), 0.0), mat_warn_hot)
    create_decal_plate("Washer_Decal_Outlet", (-1.90, -1.448, 0.91), 0.21, 0.21, 0.012,
                       (0.0, math.radians(4.5), 0.0), mat_warn_hv)

    # =========================================================================
    # 8. Multi-Pass Cycles PBR Atlas Baking -> Export .blend/.obj & Previews
    # =========================================================================
    bake_atlas_maps(bake_objs, source_bake_mats)

    blend_path = os.path.join(OUT_DIR, "ore_washer.blend")
    obj_path = os.path.join(OUT_DIR, "ore_washer.obj")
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
    print(f"[OreWasher] Exported 3x3 Wet Magnetic Separator {obj_path} (parts={len(mesh_objs)}, total triangles={total_tris})")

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

    render_preview((5.1, -6.1, 3.5), (0.0, 0.0, 1.22), os.path.join(OUT_DIR, "preview_hero.png"))
    render_preview((-5.1, 6.0, 3.6), (0.0, 0.0, 1.22), os.path.join(OUT_DIR, "preview_rear.png"))
    render_preview((2.6, -3.4, 2.5), (0.25, -0.25, 1.35), os.path.join(OUT_DIR, "preview_detail.png"), lens=45.0)
    print("[OreWasher] Rendered preview_hero.png, preview_rear.png, and preview_detail.png")


if __name__ == "__main__":
    build_ore_washer()
