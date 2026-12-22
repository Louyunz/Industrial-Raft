import bpy
import bmesh
import math
import os
import sys
import time
from mathutils import Vector, Matrix, Euler

OUT_DIR = r"C:\Users\77578\.gemini\antigravity\scratch\Industrial Raft\assets\models\ore_crusher"
COMMON_PARTS_DIR = r"C:\Users\77578\.gemini\antigravity\scratch\Industrial Raft\assets\models\common_parts"
os.makedirs(OUT_DIR, exist_ok=True)
if COMMON_PARTS_DIR not in sys.path:
    sys.path.insert(0, COMMON_PARTS_DIR)
from parts_lib import append_common_part, write_instrument_manifest

# =============================================================================
# Industrial Raft Standardized Dimensions (meters, direct world scale = 1.0)
#   Raft 1 Foundation = 1.50m x 1.50m
#   Industrial Ore Crusher Footprint: 3x2 Foundations -> Base 3.96m (W) x 2.64m (D)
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
#     Player-Right (Conveyor Inlet Portal)  = +X (Blender) -> -X (Unity)
# =============================================================================
CONVEYOR_INNER_W = 0.64
CONVEYOR_OUTER_W = 0.76
CONVEYOR_CLEAR_H = 0.52
CONVEYOR_SURFACE_Z = 0.65
BAKE_RES = 1024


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
    rust_amount=0.38,
    ao_only_local=False,
):
    """
    Build a rich Raft-authentic stylized PBR procedural shader for Cycles baking:
      - Geometric Bevel-Normal curvature edge wear (bright scraped steel on beveled edges/bolts)
      - Contact Ambient Occlusion (warm rust-tinted crevice darkening)
      - World-Z vertical weathering gradient (oily/rusty base -> sun-faded top)
      - Vertical rain/oil drip streaks + hammered metal / wood grain / 45-deg hazard stripes
    Exposes named socket refs on the material via custom node names:
      'OUT_ALBEDO', 'OUT_METALLIC', 'OUT_ROUGHNESS', 'OUT_AO'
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
    tex_coord = nt.nodes.new("ShaderNodeTexCoord")

    # Separate World Position Z for top-to-bottom weathering gradient
    sep_pos = nt.nodes.new("ShaderNodeSeparateXYZ")
    nt.links.new(geom.outputs["Position"], sep_pos.inputs["Vector"])

    # World-space 3D Noise (macro, mid, fine, vertical streaks)
    noise_macro = nt.nodes.new("ShaderNodeTexNoise")
    noise_macro.inputs["Scale"].default_value = 2.6 if style != "wood" else 5.5
    noise_macro.inputs["Detail"].default_value = 6.0
    noise_macro.inputs["Roughness"].default_value = 0.62
    nt.links.new(geom.outputs["Position"], noise_macro.inputs["Vector"])

    noise_mid = nt.nodes.new("ShaderNodeTexNoise")
    noise_mid.inputs["Scale"].default_value = 9.5
    noise_mid.inputs["Detail"].default_value = 7.0
    noise_mid.inputs["Roughness"].default_value = 0.65
    nt.links.new(geom.outputs["Position"], noise_mid.inputs["Vector"])

    noise_fine = nt.nodes.new("ShaderNodeTexNoise")
    noise_fine.inputs["Scale"].default_value = 28.0
    noise_fine.inputs["Detail"].default_value = 6.0
    noise_fine.inputs["Roughness"].default_value = 0.68
    nt.links.new(geom.outputs["Position"], noise_fine.inputs["Vector"])

    # Stretched vertical drip noise (elongated along Z)
    map_drip = nt.nodes.new("ShaderNodeMapping")
    map_drip.inputs["Scale"].default_value = (9.0, 9.0, 1.8)
    nt.links.new(geom.outputs["Position"], map_drip.inputs["Vector"])
    noise_drip = nt.nodes.new("ShaderNodeTexNoise")
    noise_drip.inputs["Scale"].default_value = 1.6
    noise_drip.inputs["Detail"].default_value = 6.0
    noise_drip.inputs["Roughness"].default_value = 0.65
    nt.links.new(map_drip.outputs["Vector"], noise_drip.inputs["Vector"])

    # Convert sRGB input color to Blender linear space so baked sRGB PNG matches target hue/value
    col_lin = (_s2l(color[0]), _s2l(color[1]), _s2l(color[2]))

    # 1. Base Albedo Pattern (Metal / Wood / Hazard Stripes)
    if style == "hazard":
        # Crisp 45-degree diagonal yellow/black hazard stripes in world X+Z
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
        mix_base.inputs["A"].default_value = srgb_rgba((0.12, 0.12, 0.13))
        mix_base.inputs["B"].default_value = (*col_lin, 1.0)
        nt.links.new(stripe_mask.outputs["Result"], mix_base.inputs["Factor"])
        base_col_socket = mix_base.outputs["Result"]
    elif style == "wood":
        # Stretched wood grain along X
        map_wood = nt.nodes.new("ShaderNodeMapping")
        map_wood.inputs["Scale"].default_value = (1.6, 16.0, 14.0)
        nt.links.new(geom.outputs["Position"], map_wood.inputs["Vector"])
        noise_wood = nt.nodes.new("ShaderNodeTexNoise")
        noise_wood.inputs["Scale"].default_value = 3.2
        noise_wood.inputs["Detail"].default_value = 8.0
        noise_wood.inputs["Distortion"].default_value = 0.65
        nt.links.new(map_wood.outputs["Vector"], noise_wood.inputs["Vector"])

        mix_base = nt.nodes.new("ShaderNodeMix")
        mix_base.data_type = 'RGBA'
        mix_base.inputs["A"].default_value = (col_lin[0] * 0.52, col_lin[1] * 0.48, col_lin[2] * 0.42, 1.0)
        mix_base.inputs["B"].default_value = (min(1.0, col_lin[0] * 1.30), min(1.0, col_lin[1] * 1.24), min(1.0, col_lin[2] * 1.15), 1.0)
        nt.links.new(noise_wood.outputs["Fac"], mix_base.inputs["Factor"])
        base_col_socket = mix_base.outputs["Result"]
    else:
        # Subtle tonal variation across plates so nothing looks flat
        mix_base = nt.nodes.new("ShaderNodeMix")
        mix_base.data_type = 'RGBA'
        mix_base.inputs["A"].default_value = (col_lin[0] * 0.72, col_lin[1] * 0.74, col_lin[2] * 0.76, 1.0)
        mix_base.inputs["B"].default_value = (min(1.0, col_lin[0] * 1.22), min(1.0, col_lin[1] * 1.20), min(1.0, col_lin[2] * 1.18), 1.0)
        nt.links.new(noise_macro.outputs["Fac"], mix_base.inputs["Factor"])
        base_col_socket = mix_base.outputs["Result"]

    # 2. World-Z Vertical Gradient (grimy oily base -> subtle sun-faded upper surfaces)
    z_grad = nt.nodes.new("ShaderNodeMapRange")
    z_grad.inputs["From Min"].default_value = 0.12
    z_grad.inputs["From Max"].default_value = 1.95
    z_grad.clamp = True
    nt.links.new(sep_pos.outputs["Z"], z_grad.inputs["Value"])

    # Bottom grime mask (stronger near Z=0)
    inv_z = nt.nodes.new("ShaderNodeMath")
    inv_z.operation = 'SUBTRACT'
    inv_z.inputs[0].default_value = 1.0
    nt.links.new(z_grad.outputs["Result"], inv_z.inputs[1])

    bot_grime = nt.nodes.new("ShaderNodeMath")
    bot_grime.operation = 'MULTIPLY'
    bot_grime.inputs[1].default_value = 0.36 if style != "wood" else 0.22
    nt.links.new(inv_z.outputs["Value"], bot_grime.inputs[0])

    mix_z_dark = nt.nodes.new("ShaderNodeMix")
    mix_z_dark.data_type = 'RGBA'
    mix_z_dark.blend_type = 'MIX'
    mix_z_dark.inputs["B"].default_value = srgb_rgba((0.10, 0.085, 0.075))
    nt.links.new(bot_grime.outputs["Value"], mix_z_dark.inputs["Factor"])
    nt.links.new(base_col_socket, mix_z_dark.inputs["A"])

    # Subtle warm sun-fade lift on upper areas (kept gentle so colors stay rich)
    top_fade = nt.nodes.new("ShaderNodeMath")
    top_fade.operation = 'MULTIPLY'
    top_fade.inputs[1].default_value = 0.08
    nt.links.new(z_grad.outputs["Result"], top_fade.inputs[0])

    mix_z_top = nt.nodes.new("ShaderNodeMix")
    mix_z_top.data_type = 'RGBA'
    mix_z_top.blend_type = 'SCREEN'
    mix_z_top.inputs["B"].default_value = srgb_rgba((0.32, 0.30, 0.26))
    nt.links.new(top_fade.outputs["Value"], mix_z_top.inputs["Factor"])
    nt.links.new(mix_z_dark.outputs["Result"], mix_z_top.inputs["A"])

    # 3. Rust & Drip Streaks Mask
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
    rust_mask_raw.inputs["From Min"].default_value = 0.55
    rust_mask_raw.inputs["From Max"].default_value = 0.76
    rust_mask_raw.clamp = True
    nt.links.new(rust_blend.outputs["Value"], rust_mask_raw.inputs["Value"])

    rust_mask = nt.nodes.new("ShaderNodeMath")
    rust_mask.operation = 'MULTIPLY'
    rust_mask.inputs[1].default_value = rust_amount
    nt.links.new(rust_mask_raw.outputs["Result"], rust_mask.inputs[0])

    mix_rust = nt.nodes.new("ShaderNodeMix")
    mix_rust.data_type = 'RGBA'
    mix_rust.inputs["B"].default_value = srgb_rgba((0.38, 0.17, 0.07)) if style != "wood" else srgb_rgba((0.58, 0.54, 0.48))
    nt.links.new(rust_mask.outputs["Value"], mix_rust.inputs["Factor"])
    nt.links.new(mix_z_top.outputs["Result"], mix_rust.inputs["A"])

    # 4. Geometric Edge Wear via Bevel Normal Curvature (Cycles)
    bevel_wear = nt.nodes.new("ShaderNodeBevel")
    bevel_wear.samples = 4
    bevel_wear.inputs["Radius"].default_value = 0.020

    # Tighter physical bevel normal (8mm) for tangent normal map baking so thin sheet-metal plates never invert
    bevel_nrm = nt.nodes.new("ShaderNodeBevel")
    bevel_nrm.samples = 4
    bevel_nrm.inputs["Radius"].default_value = 0.008

    vec_dist = nt.nodes.new("ShaderNodeVectorMath")
    vec_dist.operation = 'DISTANCE'
    nt.links.new(geom.outputs["Normal"], vec_dist.inputs[0])
    nt.links.new(bevel_wear.outputs["Normal"], vec_dist.inputs[1])

    # Break up edge wear with mid+fine noise so it looks hand-chipped, not wireframe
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

    # Bare chipped steel color (or bleached splinter edge for wood)
    bare_col = srgb_rgba((0.68, 0.71, 0.75)) if style != "wood" else srgb_rgba((0.68, 0.58, 0.44))
    mix_edge = nt.nodes.new("ShaderNodeMix")
    mix_edge.data_type = 'RGBA'
    mix_edge.inputs["B"].default_value = bare_col
    nt.links.new(edge_mask.outputs["Value"], mix_edge.inputs["Factor"])
    nt.links.new(mix_rust.outputs["Result"], mix_edge.inputs["A"])

    # 5. Contact Ambient Occlusion (warm rust-brown cavity shadows)
    ao_node = nt.nodes.new("ShaderNodeAmbientOcclusion")
    ao_node.samples = 16
    ao_node.only_local = ao_only_local
    ao_node.inputs["Distance"].default_value = 0.45

    ao_contrast = nt.nodes.new("ShaderNodeMapRange")
    ao_contrast.inputs["From Min"].default_value = 0.16
    ao_contrast.inputs["From Max"].default_value = 0.94
    ao_contrast.inputs["To Min"].default_value = 0.0
    ao_contrast.inputs["To Max"].default_value = 1.0
    ao_contrast.clamp = True
    nt.links.new(ao_node.outputs["AO"], ao_contrast.inputs["Value"])

    # Warm shadow tint for AO multiply into Albedo (keeps stylized Raft warmth!)
    ao_tint = nt.nodes.new("ShaderNodeMix")
    ao_tint.data_type = 'RGBA'
    ao_tint.inputs["A"].default_value = srgb_rgba((0.20, 0.15, 0.12))
    ao_tint.inputs["B"].default_value = (1.0, 1.0, 1.0, 1.0)
    nt.links.new(ao_contrast.outputs["Result"], ao_tint.inputs["Factor"])

    final_albedo = nt.nodes.new("ShaderNodeMix")
    final_albedo.name = "OUT_ALBEDO"
    final_albedo.data_type = 'RGBA'
    final_albedo.blend_type = 'MULTIPLY'
    final_albedo.inputs["Factor"].default_value = 0.78
    nt.links.new(mix_edge.outputs["Result"], final_albedo.inputs["A"])
    nt.links.new(ao_tint.outputs["Result"], final_albedo.inputs["B"])

    # 6. Metallic Channel (rust/grime reduces metallic, chipped edge wear boosts metallic)
    met_rust = nt.nodes.new("ShaderNodeMapRange")
    met_rust.inputs["From Min"].default_value = 0.0
    met_rust.inputs["From Max"].default_value = 1.0
    met_rust.inputs["To Min"].default_value = metallic
    met_rust.inputs["To Max"].default_value = max(0.04, metallic * 0.20)
    met_rust.clamp = True
    nt.links.new(rust_mask.outputs["Value"], met_rust.inputs["Value"])

    final_metallic = nt.nodes.new("ShaderNodeMix")
    final_metallic.name = "OUT_METALLIC"
    final_metallic.data_type = 'FLOAT'
    final_metallic.inputs["B"].default_value = 0.88 if style != "wood" else 0.02
    nt.links.new(edge_mask.outputs["Value"], final_metallic.inputs["Factor"])
    nt.links.new(met_rust.outputs["Result"], final_metallic.inputs["A"])

    # 7. Roughness Channel (rust/grime -> matte 0.86, chipped edge -> shiny 0.28)
    rough_base = nt.nodes.new("ShaderNodeMapRange")
    rough_base.inputs["From Min"].default_value = 0.0
    rough_base.inputs["From Max"].default_value = 1.0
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
    final_roughness.inputs["B"].default_value = 0.26 if style != "wood" else 0.72
    nt.links.new(edge_mask.outputs["Value"], final_roughness.inputs["Factor"])
    nt.links.new(rough_rust.outputs["Result"], final_roughness.inputs["A"])

    # Pure Contact AO + subtle vertical bottom-grime factor for Unity UV1 _DetailAlbedoMap overlay
    # (1.0 = fully lit clean area, lower values = warm contact shadow in crevices & subtle oily base grime)
    ao_with_z = nt.nodes.new("ShaderNodeMath")
    ao_with_z.operation = 'MULTIPLY'
    nt.links.new(ao_contrast.outputs["Result"], ao_with_z.inputs[0])

    # Subtle vertical darkening near Z=0 (1.0 at top -> 0.80 near deck base; disabled for rotating parts)
    if ao_only_local:
        ao_with_z.inputs[1].default_value = 1.0
    else:
        z_ao_factor = nt.nodes.new("ShaderNodeMapRange")
        z_ao_factor.inputs["From Min"].default_value = 0.05
        z_ao_factor.inputs["From Max"].default_value = 1.35
        z_ao_factor.inputs["To Min"].default_value = 0.80
        z_ao_factor.inputs["To Max"].default_value = 1.00
        z_ao_factor.clamp = True
        nt.links.new(sep_pos.outputs["Z"], z_ao_factor.inputs["Value"])
        nt.links.new(z_ao_factor.outputs["Result"], ao_with_z.inputs[1])

    out_ao_reroute = nt.nodes.new("ShaderNodeMath")
    out_ao_reroute.name = "OUT_AO"
    out_ao_reroute.operation = 'MULTIPLY'
    out_ao_reroute.inputs[1].default_value = 1.0
    nt.links.new(ao_with_z.outputs["Value"], out_ao_reroute.inputs[0])

    # 8. Material- & Roughness-Aware Surface Normal:
    #    - Clean machined metal / brass / dials: smooth specular (bevel chamfer + negligible micro-grain)
    #    - Painted steel / hazard stripes: smooth enamel on intact paint; rough bump ONLY where rust or chipped paint edge occurs!
    #    - Sand-cast iron: subtle fine cast texture + rust bump
    #    - Wood: strictly elongated directional wood-fiber grooves along X, ZERO metal noise!
    if style == "dial":
        # Flat printed enamel gauge face: crisp rim bevel only, zero surface bump
        nt.links.new(bevel_nrm.outputs["Normal"], bsdf.inputs["Normal"])
    elif style == "wood":
        # Directional wood-fiber relief along plank length (X) + fine fiber ridges
        map_wood_fine = nt.nodes.new("ShaderNodeMapping")
        map_wood_fine.inputs["Scale"].default_value = (1.2, 34.0, 30.0)
        nt.links.new(geom.outputs["Position"], map_wood_fine.inputs["Vector"])
        noise_wood_fine = nt.nodes.new("ShaderNodeTexNoise")
        noise_wood_fine.inputs["Scale"].default_value = 4.5
        noise_wood_fine.inputs["Detail"].default_value = 6.0
        noise_wood_fine.inputs["Distortion"].default_value = 0.45
        nt.links.new(map_wood_fine.outputs["Vector"], noise_wood_fine.inputs["Vector"])

        wood_h = nt.nodes.new("ShaderNodeMath")
        wood_h.operation = 'MULTIPLY_ADD'
        wood_h.inputs[1].default_value = 0.65
        nt.links.new(noise_wood.outputs["Fac"], wood_h.inputs[0])
        nt.links.new(noise_wood_fine.outputs["Fac"], wood_h.inputs[2])

        bump_node = nt.nodes.new("ShaderNodeBump")
        bump_node.inputs["Strength"].default_value = 0.52
        bump_node.inputs["Distance"].default_value = 0.012
        nt.links.new(wood_h.outputs["Value"], bump_node.inputs["Height"])
        nt.links.new(bevel_nrm.outputs["Normal"], bump_node.inputs["Normal"])
        nt.links.new(bump_node.outputs["Normal"], bsdf.inputs["Normal"])
    elif style == "machined":
        # Sleek bare steel / manganese jaw / brass: preserve crisp metallic reflection, only subtle directional brush + bevel
        map_brush = nt.nodes.new("ShaderNodeMapping")
        map_brush.inputs["Scale"].default_value = (18.0, 2.5, 18.0)
        nt.links.new(geom.outputs["Position"], map_brush.inputs["Vector"])
        noise_brush = nt.nodes.new("ShaderNodeTexNoise")
        noise_brush.inputs["Scale"].default_value = 3.0
        noise_brush.inputs["Detail"].default_value = 4.0
        nt.links.new(map_brush.outputs["Vector"], noise_brush.inputs["Vector"])

        bump_node = nt.nodes.new("ShaderNodeBump")
        bump_node.inputs["Strength"].default_value = 0.08
        bump_node.inputs["Distance"].default_value = 0.004
        nt.links.new(noise_brush.outputs["Fac"], bump_node.inputs["Height"])
        nt.links.new(bevel_nrm.outputs["Normal"], bump_node.inputs["Normal"])
        nt.links.new(bump_node.outputs["Normal"], bsdf.inputs["Normal"])
    elif style == "rubber":
        # Matte industrial rubber: very gentle fine vulcanized grain, no rocky noise
        bump_node = nt.nodes.new("ShaderNodeBump")
        bump_node.inputs["Strength"].default_value = 0.14
        bump_node.inputs["Distance"].default_value = 0.004
        nt.links.new(noise_fine.outputs["Fac"], bump_node.inputs["Height"])
        nt.links.new(bevel_nrm.outputs["Normal"], bump_node.inputs["Normal"])
        nt.links.new(bump_node.outputs["Normal"], bsdf.inputs["Normal"])
    else:
        # Painted metal / hazard / brushed steel / sand-cast iron:
        # 1) Base surface undulation scaled by roughness (smooth paint/steel stays sleek; cast iron gets subtle fine cast grain)
        base_bump_gain = 0.24 if style == "cast_iron" else 0.07
        base_h = nt.nodes.new("ShaderNodeMath")
        base_h.operation = 'MULTIPLY'
        base_h.inputs[1].default_value = base_bump_gain
        nt.links.new(noise_macro.outputs["Fac"] if style != "cast_iron" else noise_fine.outputs["Fac"], base_h.inputs[0])

        # 2) Rough raised rust crust ONLY where rust actually exists (rust_mask * fine_noise)
        rust_grain = nt.nodes.new("ShaderNodeMath")
        rust_grain.operation = 'MULTIPLY'
        nt.links.new(rust_mask.outputs["Value"], rust_grain.inputs[0])
        nt.links.new(noise_fine.outputs["Fac"], rust_grain.inputs[1])

        h_plus_rust = nt.nodes.new("ShaderNodeMath")
        h_plus_rust.operation = 'MULTIPLY_ADD'
        h_plus_rust.inputs[1].default_value = 0.65
        nt.links.new(rust_grain.outputs["Value"], h_plus_rust.inputs[0])
        nt.links.new(base_h.outputs["Value"], h_plus_rust.inputs[2])

        # 3) Crisp paint-chip thickness step ONLY along chipped edge boundaries (-edge_mask)
        h_final = nt.nodes.new("ShaderNodeMath")
        h_final.operation = 'MULTIPLY_ADD'
        h_final.inputs[1].default_value = -0.35
        nt.links.new(edge_mask.outputs["Value"], h_final.inputs[0])
        nt.links.new(h_plus_rust.outputs["Value"], h_final.inputs[2])

        bump_node = nt.nodes.new("ShaderNodeBump")
        bump_node.inputs["Strength"].default_value = 0.42 if style == "cast_iron" else 0.36
        bump_node.inputs["Distance"].default_value = 0.010
        nt.links.new(h_final.outputs["Value"], bump_node.inputs["Height"])
        nt.links.new(bevel_nrm.outputs["Normal"], bump_node.inputs["Normal"])
        nt.links.new(bump_node.outputs["Normal"], bsdf.inputs["Normal"])

    # Wire Albedo, Metallic, Roughness into Principled BSDF
    nt.links.new(final_albedo.outputs["Result"], bsdf.inputs["Base Color"])
    nt.links.new(final_metallic.outputs["Result"], bsdf.inputs["Metallic"])
    nt.links.new(final_roughness.outputs["Result"], bsdf.inputs["Roughness"])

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


def add_bolt(bm, center, radius=0.018, height=0.016, rot_euler=(0, 0, 0)):
    """Chunky 6-sided industrial hex bolt/rivet head."""
    add_cyl(bm, center, radius, radius * 0.92, height, segs=6, rot_euler=rot_euler)


def add_hollow_ring_y(bm, center, r_outer, r_inner, thickness, segs=32):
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


def add_belt_strip(bm, p0, p1, width_y, thickness):
    v0, v1 = Vector(p0), Vector(p1)
    diff = v1 - v0
    length = diff.length
    if length < 1e-4:
        return
    mid = (v0 + v1) * 0.5
    ang_y = math.atan2(-diff.z, diff.x)
    add_box(bm, (mid.x, mid.y, mid.z), (length, width_y, thickness), rot_euler=(0.0, ang_y, 0.0))


def add_hollow_duct_x(bm, x_min, x_max, cy, z_floor, inner_w, clear_h, wall_t):
    length = x_max - x_min
    cx = (x_min + x_max) * 0.5
    add_box(bm, (cx, cy, z_floor - wall_t * 0.5), (length, inner_w + wall_t * 2.0, wall_t))
    add_box(bm, (cx, cy, z_floor + clear_h + wall_t * 0.5), (length, inner_w + wall_t * 2.0, wall_t))
    side_z = z_floor + clear_h * 0.5
    add_box(bm, (cx, cy - inner_w * 0.5 - wall_t * 0.5, side_z), (length, wall_t, clear_h))
    add_box(bm, (cx, cy + inner_w * 0.5 + wall_t * 0.5, side_z), (length, wall_t, clear_h))


def add_sloped_beam_x(bm, x0, x1, y_center, width_y, z0_bot, z0_top, z1_bot, z1_top):
    """Create a sloped hexahedral beam along X with exact vertical end faces at x0 and x1."""
    y0 = y_center - width_y * 0.5
    y1 = y_center + width_y * 0.5
    v000 = bm.verts.new((x0, y0, z0_bot))
    v010 = bm.verts.new((x0, y1, z0_bot))
    v011 = bm.verts.new((x0, y1, z0_top))
    v001 = bm.verts.new((x0, y0, z0_top))
    v100 = bm.verts.new((x1, y0, z1_bot))
    v110 = bm.verts.new((x1, y1, z1_bot))
    v111 = bm.verts.new((x1, y1, z1_top))
    v101 = bm.verts.new((x1, y0, z1_top))
    bm.faces.new((v000, v001, v011, v010))  # -X end
    bm.faces.new((v100, v110, v111, v101))  # +X end
    bm.faces.new((v000, v100, v101, v001))  # -Y side
    bm.faces.new((v010, v011, v111, v110))  # +Y side
    bm.faces.new((v001, v101, v111, v011))  # top
    bm.faces.new((v000, v010, v110, v100))  # bottom


def bake_atlas_maps(bake_objs, source_mats):
    """
    Hybrid AAA pipeline (UV0 Tileable Per-Material PBR + UV1 Cycles Contact AO Overlay):
      1. Pack all structural/mechanical objects into one shared high-utilization non-overlapping UV atlas
         (exported as OBJ `vt`, loaded into Unity UV1 for 1:1 Contact AO + bottom-grime overlay).
      2. Bake ONLY the lightweight 1024x1024 Cycles Contact AO + vertical grime map (`ore_crusher_ao.png`).
      3. PRESERVE every object's original per-material slot (`Mat_CastIron`, `Mat_CrusherHull`, `Mat_WoodTrim`,
         `Mat_HazardYellow`, `Mat_ManganeseJaw`, `Mat_Brass`, etc.) in the exported OBJ so Unity binds
         dedicated 512+ px/m tileable PBR materials on UV0 (metal looks like metal, wood looks like wood!).
    """
    t0 = time.time()
    print(f"[OreCrusher] Smart-UV packing {len(bake_objs)} parts into shared {BAKE_RES}x{BAKE_RES} AO atlas...")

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

    print("[OreCrusher] Baking Cycles Contact AO + Vertical Grime Atlas (1024x1024)...")
    bpy.ops.object.bake(type='EMIT')

    ao_path = os.path.join(OUT_DIR, "ore_crusher_ao.png")
    img_ao.filepath_raw = ao_path
    img_ao.file_format = 'PNG'
    img_ao.save()

    # Restore Principled BSDF surface links for clean Blender previews (keeping per-material slots intact!)
    for mat in source_mats:
        nt = mat.node_tree
        out = nt.nodes.get("MatOutput")
        bsdf = nt.nodes.get("MainBSDF")
        if out is not None and bsdf is not None:
            nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])

    # Clean up obsolete legacy 4-map atlas PNGs if present so build.ps1 won't ship unused 12MB files
    for legacy_name in ("ore_crusher_albedo.png", "ore_crusher_normal.png", "ore_crusher_metgloss.png"):
        legacy_path = os.path.join(OUT_DIR, legacy_name)
        if os.path.exists(legacy_path):
            try:
                os.remove(legacy_path)
            except OSError:
                pass

    print(f"[OreCrusher] Baked Contact AO atlas in {time.time() - t0:.1f}s -> {ao_path} (per-material slots preserved)")
    return None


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
        bg.inputs[1].default_value = 0.95

    cam_data = bpy.data.cameras.new("PreviewCam")
    cam_data.lens = 38.0
    cam_obj = bpy.data.objects.new("PreviewCam", cam_data)
    bpy.context.collection.objects.link(cam_obj)
    cam_obj.location = Vector(cam_loc)
    direction = Vector(target_loc) - cam_obj.location
    cam_obj.rotation_euler = direction.to_track_quat('-Z', 'Y').to_euler()
    scene.camera = cam_obj

    bpy.ops.render.render(write_still=True)

    bpy.data.objects.remove(cam_obj, do_unlink=True)
    bpy.data.cameras.remove(cam_data, do_unlink=True)


def build_ore_crusher():
    clear_scene()

    # Physically-grounded Raft stylized source materials (distinct Metallic/Roughness & material-specific normals!)
    mat_iron = make_stylized_bake_mat("Mat_CastIron", (0.22, 0.24, 0.27), metallic=0.72, roughness=0.48, style="cast_iron", bump_strength=0.25, edge_wear_strength=0.76, rust_amount=0.38)
    mat_steel = make_stylized_bake_mat("Mat_WeatheredSteel", (0.48, 0.51, 0.54), metallic=0.80, roughness=0.36, style="metal", bump_strength=0.20, edge_wear_strength=0.72, rust_amount=0.34)
    mat_hull = make_stylized_bake_mat("Mat_CrusherHull", (0.25, 0.37, 0.40), metallic=0.14, roughness=0.44, style="metal", bump_strength=0.20, edge_wear_strength=0.84, rust_amount=0.40)
    mat_manganese = make_stylized_bake_mat("Mat_ManganeseJaw", (0.66, 0.69, 0.74), metallic=0.90, roughness=0.26, style="machined", bump_strength=0.10, edge_wear_strength=0.55, rust_amount=0.12, ao_only_local=True)
    mat_flywheel = make_stylized_bake_mat("Mat_FlywheelRed", (0.58, 0.17, 0.13), metallic=0.12, roughness=0.42, style="metal", bump_strength=0.20, edge_wear_strength=0.85, rust_amount=0.32, ao_only_local=True)
    mat_iron_rot = make_stylized_bake_mat("Mat_CastIronRot", (0.22, 0.24, 0.27), metallic=0.72, roughness=0.48, style="cast_iron", bump_strength=0.25, edge_wear_strength=0.74, rust_amount=0.34, ao_only_local=True)
    mat_wood = make_stylized_bake_mat("Mat_WoodTrim", (0.50, 0.33, 0.19), metallic=0.00, roughness=0.84, style="wood", bump_strength=0.45, edge_wear_strength=0.32, rust_amount=0.20)
    mat_hazard = make_stylized_bake_mat("Mat_HazardYellow", (0.84, 0.63, 0.12), metallic=0.08, roughness=0.46, style="hazard", bump_strength=0.18, edge_wear_strength=0.70, rust_amount=0.32)
    mat_rubber = make_stylized_bake_mat("Mat_RubberBelt", (0.12, 0.13, 0.14), metallic=0.00, roughness=0.80, style="rubber", bump_strength=0.14, edge_wear_strength=0.16, rust_amount=0.10)
    mat_dark = make_stylized_bake_mat("Mat_DarkPanel", (0.15, 0.17, 0.20), metallic=0.18, roughness=0.44, style="metal", bump_strength=0.18, edge_wear_strength=0.82, rust_amount=0.26)
    mat_brass = make_stylized_bake_mat("Mat_Brass", (0.80, 0.62, 0.24), metallic=0.90, roughness=0.28, style="machined", bump_strength=0.08, edge_wear_strength=0.45, rust_amount=0.14)
    mat_dial = make_stylized_bake_mat("Mat_InstrumentDial", (0.86, 0.83, 0.74), metallic=0.00, roughness=0.24, style="dial", bump_strength=0.0, edge_wear_strength=0.05, rust_amount=0.05)
    mat_paint_red = make_stylized_bake_mat("Mat_InstrumentRed", (0.72, 0.16, 0.13), metallic=0.10, roughness=0.38, style="metal", bump_strength=0.10, edge_wear_strength=0.45, rust_amount=0.10, ao_only_local=True)
    mat_paint_green = make_stylized_bake_mat("Mat_InstrumentGreen", (0.18, 0.54, 0.24), metallic=0.10, roughness=0.40, style="metal", bump_strength=0.10, edge_wear_strength=0.40, rust_amount=0.10, ao_only_local=True)
    mat_paint_yellow = make_stylized_bake_mat("Mat_InstrumentYellow", (0.86, 0.66, 0.12), metallic=0.10, roughness=0.44, style="metal", bump_strength=0.12, edge_wear_strength=0.55, rust_amount=0.18)

    source_bake_mats = [
        mat_iron, mat_steel, mat_hull, mat_manganese, mat_flywheel,
        mat_iron_rot, mat_wood, mat_hazard, mat_rubber, mat_dark, mat_brass,
        mat_dial, mat_paint_red, mat_paint_green, mat_paint_yellow,
    ]

    # Separate runtime-dynamic & crisp decal materials (kept outside baked atlas)
    mat_warn_hv = make_simple_mat("Mat_WarningHV", (0.85, 0.68, 0.14), metallic=0.2, roughness=0.55)
    mat_warn_hot = make_simple_mat("Mat_WarningHot", (0.84, 0.52, 0.12), metallic=0.2, roughness=0.55)
    mat_led = make_simple_mat("Mat_StatusLed", (0.85, 0.68, 0.14), metallic=0.05, roughness=0.2,
                              emission=(0.95, 0.72, 0.15), emission_strength=0.9)
    mat_bar = make_simple_mat("Mat_ProgressBar", (0.14, 0.16, 0.20), metallic=0.1, roughness=0.3)
    mat_red = make_simple_mat("Mat_RedTerminal", (0.82, 0.18, 0.15), metallic=0.38, roughness=0.38)
    mat_blue = make_simple_mat("Mat_BlueTerminal", (0.16, 0.42, 0.84), metallic=0.38, roughness=0.38)

    bake_objs = []
    instrument_rigs = []
    unbaked_mat_names = {"Mat_StatusLed", "Mat_ProgressBar", "Mat_RedTerminal", "Mat_BlueTerminal"}
    part_mat_remap = {
        "Mat_PartHull": mat_hull,
        "Mat_PartIron": mat_iron,
        "Mat_PartSteel": mat_steel,
        "Mat_PartDark": mat_dark,
        "Mat_PartBrass": mat_brass,
        "Mat_PartRubber": mat_rubber,
        "Mat_PartDial": mat_dial,
        "Mat_PartRed": mat_paint_red,
        "Mat_PartGreen": mat_paint_green,
        "Mat_PartYellow": mat_paint_yellow,
        "Mat_StatusLed": mat_led,
        "Mat_ProgressBar": mat_bar,
        "Mat_RedTerminal": mat_red,
        "Mat_BlueTerminal": mat_blue,
    }

    # =========================================================================
    # 1. 3x2 Heavy Stepped I-Beam Skid Base (3.96m x 2.64m) & Wood Catwalk
    # =========================================================================
    bm_base = bmesh.new()
    # Lower structural skid (Z: 0.00 .. 0.20)
    add_box(bm_base, (0.0, 0.0, 0.10), (3.96, 2.64, 0.20))
    # Side channel ribs
    for sy in (-1.33, 1.33):
        add_box(bm_base, (0.0, sy, 0.10), (3.82, 0.036, 0.14))
    for sx in (-1.99, 1.99):
        add_box(bm_base, (sx, 0.0, 0.10), (0.036, 2.50, 0.14))
    # Corner deck anchor lugs + heavy anchor hex bolts
    for sx in (-1.90, 1.90):
        for sy in (-1.24, 1.24):
            add_box(bm_base, (sx, sy, 0.23), (0.18, 0.18, 0.06))
            add_bolt(bm_base, (sx, sy, 0.27), radius=0.032, height=0.026)
    # Perimeter skid flange bolts along front & back
    for bx in (-1.65, -1.10, -0.55, 0.55, 1.10, 1.65):
        add_bolt(bm_base, (bx, -1.352, 0.10), radius=0.018, height=0.016, rot_euler=(math.pi * 0.5, 0.0, 0.0))
        add_bolt(bm_base, (bx,  1.352, 0.10), radius=0.018, height=0.016, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    bake_objs.append(create_mesh_obj("Crusher_BaseSkid", bm_base, mat_iron, smooth=False, bevel_width=0.010))

    # Reusable waterproof power terminal junction block (replaces hand-built front junction box)
    term_baked, term_dyn = append_common_part(
        "terminal_power_block.blend",
        "Crusher_PowerBlock",
        location=(0.0, -1.29, 0.26),
        material_remap=part_mat_remap,
        fallback_mat=mat_iron,
        distort=0.35,
        seed=108,
        pin_plane="bottom",
        unbaked_mat_names=unbaked_mat_names,
    )
    bake_objs.extend(term_baked)
    for dobj in term_dyn:
        if dobj.name.endswith("RedTerminal"):
            dobj.name = "Crusher_RedTerminal"
        elif dobj.name.endswith("BlueTerminal"):
            dobj.name = "Crusher_BlueTerminal"

    # Stepped upper deck plate (Z: 0.20 .. 0.28) with spliced seam ribs & deck rivets
    bm_deck = bmesh.new()
    add_box(bm_deck, (0.0, 0.0, 0.24), (3.86, 2.54, 0.08))
    # Spliced deck plate cross-seam ribs
    for sx in (-0.88, 0.88):
        add_box(bm_deck, (sx, 0.10, 0.284), (0.055, 2.38, 0.010))
        for ry in (-0.95, -0.45, 0.05, 0.55, 1.05):
            add_bolt(bm_deck, (sx, ry, 0.292), radius=0.014, height=0.010)
    bake_objs.append(create_mesh_obj("Crusher_DeckPlate", bm_deck, mat_steel, smooth=False, bevel_width=0.008))

    # Raft weathered wood operator walkway strips along front apron (Z: 0.28 .. 0.315)
    bm_wood = bmesh.new()
    for p in range(3):
        py = -0.94 - p * 0.115
        add_box(bm_wood, (0.18, py, 0.2975), (2.72, 0.098, 0.036))
    bake_objs.append(create_mesh_obj("Crusher_WoodWalkway", bm_wood, mat_wood, smooth=False, bevel_width=0.005))

    # Front black/yellow hazard safety trim
    bm_haz = bmesh.new()
    add_box(bm_haz, (-1.12, -1.315, 0.24), (1.36, 0.028, 0.075))
    add_box(bm_haz, ( 1.12, -1.315, 0.24), (1.36, 0.028, 0.075))
    bake_objs.append(create_mesh_obj("Crusher_HazardTrim", bm_haz, mat_hazard, smooth=False, bevel_width=0.004))

    # =========================================================================
    # 2. Stage 1: Right-Side Standardized Conveyor Inlet & Vibrating Grizzly Feeder
    # =========================================================================
    inlet_y = 0.08
    # Reusable high-precision standardized conveyor inlet portal (X = 1.62 .. 1.98, ZERO overlap)
    bake_objs.extend(append_common_part(
        "conveyor_portal.blend",
        "Crusher_Inlet",
        location=(1.62, inlet_y, 0.0),
        rotation_euler=(0.0, 0.0, 0.0),
        material_remap=part_mat_remap,
        fallback_mat=mat_steel,
    ))

    bm_inlet = bmesh.new()
    feeder_ang = math.radians(34.0)
    cos_f, sin_f, tan_f = math.cos(feeder_ang), math.sin(feeder_ang), math.tan(feeder_ang)

    # Exact vertical-end sloped feeder geometry from crusher wall (x0=0.56) to inlet portal face (x1=1.62)
    fx0, fx1 = 0.56, 1.62
    z_floor_1 = CONVEYOR_SURFACE_Z  # 0.65m flush with inlet rollers
    z_floor_0 = z_floor_1 + (fx1 - fx0) * tan_f
    pan_t = 0.055  # matches reusable portal wall thickness (0.65 - 0.055 = 0.595m)
    wall_h = 0.42  # vertical wall height (top at x1 = 1.07m < portal ceiling 1.17m)

    # Feeder floor pan
    add_sloped_beam_x(bm_inlet, fx0, fx1, inlet_y, CONVEYOR_OUTER_W - 0.02,
                      z_floor_0 - pan_t, z_floor_0, z_floor_1 - pan_t, z_floor_1)
    # Feeder left & right side walls (flush with portal outer walls without protruding)
    for sy_w in (inlet_y - 0.35, inlet_y + 0.35):
        add_sloped_beam_x(bm_inlet, fx0, fx1, sy_w, 0.056,
                          z_floor_0 - pan_t, z_floor_0 + wall_h,
                          z_floor_1 - pan_t, z_floor_1 + wall_h)
    # Folded top lip rails (strictly spanning x=0.60..1.62 between crusher outer face & portal face!)
    lx0, lx1 = 0.60, 1.62
    lz0 = z_floor_1 + (fx1 - lx0) * tan_f + wall_h
    lz1 = z_floor_1 + (fx1 - lx1) * tan_f + wall_h
    for sy_l in (inlet_y - 0.362, inlet_y + 0.362):
        add_sloped_beam_x(bm_inlet, lx0, lx1, sy_l, 0.076,
                          lz0 - 0.014, lz0 + 0.028,
                          lz1 - 0.014, lz1 + 0.028)

    # Spliced steel panel stiffener straps & rivets strictly within x=0.78..1.44
    for rx in (0.82, 1.12, 1.42):
        rz_base = z_floor_1 + (fx1 - rx) * tan_f
        rz_mid = rz_base + (wall_h - pan_t) * 0.5
        for sy_s, sgn in ((inlet_y - 0.382, -1.0), (inlet_y + 0.382, 1.0)):
            add_box(bm_inlet, (rx, sy_s, rz_mid), (0.062, 0.022, wall_h * 0.80), rot_euler=(0.0, feeder_ang, 0.0))
            for dz_b in (-0.11, 0.0, 0.11):
                bx = rx + dz_b * sin_f
                bz = rz_mid + dz_b * cos_f
                add_bolt(bm_inlet, (bx, sy_s + sgn * 0.015, bz), radius=0.014, height=0.012, rot_euler=(math.pi * 0.5, 0.0, 0.0))

    # 4 heavy steel coil-spring vibration mounts connecting deck (Z=0.28) cleanly to feeder underside
    for sx in (1.38, 0.84):
        z_under = z_floor_1 + (fx1 - sx) * tan_f - pan_t
        col_h = max(0.12, z_under - 0.28)
        spring_h = min(0.22, col_h * 0.55)
        post_h = max(0.06, col_h - spring_h)
        for sy in (inlet_y - 0.28, inlet_y + 0.28):
            add_cyl(bm_inlet, (sx, sy, z_under - spring_h * 0.5 + 0.01), 0.046, 0.046, spring_h + 0.02, segs=12)
            add_box(bm_inlet, (sx, sy, 0.28 + post_h * 0.5), (0.09, 0.09, post_h + 0.02))
            add_box(bm_inlet, (sx, sy, 0.295), (0.16, 0.16, 0.03))
    bake_objs.append(create_mesh_obj("Crusher_FeederAssembly", bm_inlet, mat_steel, smooth=False, bevel_width=0.007))

    bm_in_rol = bmesh.new()
    for rx in (1.70, 1.82, 1.93):
        add_cyl(bm_in_rol, (rx, inlet_y, CONVEYOR_SURFACE_Z - 0.032), 0.032, 0.032, CONVEYOR_INNER_W - 0.03,
                segs=14, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    # Grizzly bar ribs resting flush on inclined feeder floor pan
    for gx in (0.76, 0.94, 1.12, 1.30, 1.48):
        gz = z_floor_1 + (fx1 - gx) * tan_f + 0.018
        add_box(bm_in_rol, (gx, inlet_y, gz), (0.04, CONVEYOR_INNER_W - 0.04, 0.032), rot_euler=(0.0, feeder_ang, 0.0))
    bake_objs.append(create_mesh_obj("Crusher_InletRollers", bm_in_rol, mat_manganese, smooth=True))

    # =========================================================================
    # 3. Stage 2: Central Heavy-Duty Industrial Jaw Crusher
    # =========================================================================
    jc_x, jc_y = 0.02, 0.16

    bm_frame = bmesh.new()
    add_box(bm_frame, (jc_x, -0.31, 0.54), (1.16, 0.16, 0.52))
    add_box(bm_frame, (jc_x,  0.63, 0.54), (1.16, 0.16, 0.52))
    add_box(bm_frame, (jc_x, -0.31, 1.32), (1.18, 0.16, 1.04))
    add_box(bm_frame, (jc_x,  0.63, 1.32), (1.18, 0.16, 1.04))
    add_box(bm_frame, (0.52, jc_y, 1.32), (0.16, 0.78, 1.04))
    add_box(bm_frame, (-0.50, jc_y, 1.27), (0.14, 0.78, 0.58))

    # Bolted base anchor flanges where crusher meets deck
    for sy_f in (-0.39, 0.71):
        add_box(bm_frame, (jc_x, sy_f, 0.305), (1.28, 0.14, 0.05))
        for bx in (-0.48, -0.15, 0.18, 0.50):
            add_bolt(bm_frame, (bx, sy_f + (-0.03 if sy_f < 0 else 0.03), 0.34), radius=0.020, height=0.018)

    # Vertical structural stiffener ribs + chunky bolts
    for rx in (-0.42, -0.10, 0.22, 0.48):
        add_box(bm_frame, (rx, -0.405, 1.10), (0.075, 0.04, 1.48))
        add_box(bm_frame, (rx,  0.725, 1.10), (0.075, 0.04, 1.48))
        for bz in (0.48, 0.88, 1.28, 1.68):
            add_bolt(bm_frame, (rx, -0.432, bz), radius=0.016, height=0.014, rot_euler=(math.pi * 0.5, 0.0, 0.0))
            add_bolt(bm_frame, (rx,  0.752, bz), radius=0.016, height=0.014, rot_euler=(math.pi * 0.5, 0.0, 0.0))

    # Horizontal spliced steel plate strap bands across front & back walls (adds rich scrap-plate read)
    for hz in (0.86, 1.48):
        add_box(bm_frame, (jc_x, -0.398, hz), (1.16, 0.028, 0.075))
        add_box(bm_frame, (jc_x,  0.718, hz), (1.16, 0.028, 0.075))

    # Heavy bolted main eccentric bearing pillow blocks on top of side walls
    for sy in (-0.31, 0.63):
        add_box(bm_frame, (-0.20, sy, 1.92), (0.36, 0.22, 0.18))
        add_cyl(bm_frame, (-0.20, sy, 1.88), 0.14, 0.14, 0.24, segs=16, rot_euler=(math.pi * 0.5, 0.0, 0.0))
        for bx in (-0.33, -0.07):
            add_bolt(bm_frame, (bx, sy, 2.02), radius=0.022, height=0.022)

    # Top flared steel feed hopper + top rim flange
    add_box(bm_frame, (0.10, -0.28, 2.06), (0.98, 0.06, 0.44), rot_euler=(math.radians(-12.0), 0.0, 0.0))
    add_box(bm_frame, (0.10,  0.60, 2.06), (0.98, 0.06, 0.44), rot_euler=(math.radians( 12.0), 0.0, 0.0))
    add_box(bm_frame, (-0.38, jc_y, 2.06), (0.06, 0.88, 0.44), rot_euler=(0.0, math.radians(-10.0), 0.0))
    add_box(bm_frame, (0.56, jc_y, 2.22), (0.06, 0.94, 0.12))
    # Top hopper folded lip
    add_box(bm_frame, (0.10, -0.33, 2.27), (1.04, 0.09, 0.04))
    add_box(bm_frame, (0.10,  0.65, 2.27), (1.04, 0.09, 0.04))
    bake_objs.append(create_mesh_obj("Crusher_MainFrame", bm_frame, mat_hull, smooth=False, bevel_width=0.009))

    bm_fixjaw = bmesh.new()
    add_box(bm_fixjaw, (0.41, jc_y, 1.28), (0.06, 0.72, 0.94))
    for t in range(7):
        ty = jc_y - 0.30 + t * 0.10
        add_box(bm_fixjaw, (0.365, ty, 1.28), (0.045, 0.048, 0.90))
    bake_objs.append(create_mesh_obj("Crusher_FixedJaw", bm_fixjaw, mat_manganese, smooth=False, bevel_width=0.005))

    bm_movjaw = bmesh.new()
    add_cyl(bm_movjaw, (-0.20, jc_y, 1.88), 0.145, 0.145, 0.70, segs=18, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    jaw_tilt = math.radians(-15.0)
    add_box(bm_movjaw, (-0.06, jc_y, 1.32), (0.14, 0.70, 1.00), rot_euler=(0.0, jaw_tilt, 0.0))
    for t in range(7):
        ty = jc_y - 0.30 + t * 0.10
        add_box(bm_movjaw, (0.025, ty, 1.30), (0.045, 0.048, 0.90), rot_euler=(0.0, jaw_tilt, 0.0))
    bake_objs.append(create_mesh_obj("Crusher_MovingJaw", bm_movjaw, mat_manganese, smooth=False, bevel_width=0.005))

    bm_toggle = bmesh.new()
    add_box(bm_toggle, (-0.30, jc_y, 1.06), (0.36, 0.54, 0.055), rot_euler=(0.0, math.radians(10.0), 0.0))
    add_pipe_segment(bm_toggle, (-0.22, jc_y, 1.04), (-0.72, jc_y, 1.04), 0.026, segs=10)
    add_cyl(bm_toggle, (-0.64, jc_y, 1.04), 0.058, 0.058, 0.20, segs=14, rot_euler=(0.0, math.pi * 0.5, 0.0))
    bake_objs.append(create_mesh_obj("Crusher_ToggleMechanism", bm_toggle, mat_iron, smooth=True))

    bm_shaft = bmesh.new()
    add_cyl(bm_shaft, (-0.20, 0.22, 1.88), 0.075, 0.075, 1.64, segs=18, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    bake_objs.append(create_mesh_obj("Crusher_EccentricShaft", bm_shaft, mat_steel, smooth=True))

    # Iconic Heavy Spoked Cast-Iron Flywheel with bolted hub flange & rim step
    bm_fly = bmesh.new()
    fly_c = (-0.20, -0.50, 1.88)
    add_hollow_ring_y(bm_fly, fly_c, 0.50, 0.38, 0.13, segs=32)
    # Recessed inner rim shoulder step
    add_hollow_ring_y(bm_fly, fly_c, 0.41, 0.35, 0.085, segs=32)
    add_cyl(bm_fly, fly_c, 0.15, 0.15, 0.16, segs=18, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    # Bolted front hub flange cap + 6 hex bolts
    add_cyl(bm_fly, (fly_c[0], fly_c[1] - 0.085, fly_c[2]), 0.125, 0.125, 0.024, segs=18, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    for k in range(6):
        ang = math.radians(k * 60.0 + 30.0)
        bx = fly_c[0] + math.cos(ang) * 0.092
        bz = fly_c[2] + math.sin(ang) * 0.092
        add_bolt(bm_fly, (bx, fly_c[1] - 0.102, bz), radius=0.015, height=0.016, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    for k in range(6):
        ang = math.radians(k * 60.0)
        sx = fly_c[0] + math.cos(ang) * 0.24
        sz = fly_c[2] + math.sin(ang) * 0.24
        add_box(bm_fly, (sx, fly_c[1], sz), (0.28, 0.068, 0.075), rot_euler=(0.0, -ang, 0.0))
    add_box(bm_fly, (fly_c[0], fly_c[1], fly_c[2] - 0.34), (0.34, 0.11, 0.09))
    bake_objs.append(create_mesh_obj("Crusher_Flywheel", bm_fly, mat_flywheel, smooth=False, bevel_width=0.008))

    bm_sheave = bmesh.new()
    sh_c = (-0.20, 0.94, 1.88)
    add_hollow_ring_y(bm_sheave, sh_c, 0.40, 0.30, 0.12, segs=28)
    add_cyl(bm_sheave, sh_c, 0.12, 0.12, 0.14, segs=16, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    for k in range(6):
        ang = math.radians(k * 60.0)
        sx = sh_c[0] + math.cos(ang) * 0.20
        sz = sh_c[2] + math.sin(ang) * 0.20
        add_box(bm_sheave, (sx, sh_c[1], sz), (0.22, 0.055, 0.060), rot_euler=(0.0, -ang, 0.0))
    bake_objs.append(create_mesh_obj("Crusher_RearSheave", bm_sheave, mat_iron_rot, smooth=False, bevel_width=0.006))

    mot_x, mot_y, mot_z = 1.06, 0.74, 0.92
    # Welded steel motor pedestal with bolted top mounting plate (top Z = 0.673m flush under motor feet)
    bm_ped = bmesh.new()
    add_box(bm_ped, (mot_x, mot_y, 0.46), (0.56, 0.42, 0.36))
    add_box(bm_ped, (mot_x, mot_y, 0.656), (0.62, 0.48, 0.034))
    add_box(bm_ped, (mot_x, mot_y, 0.295), (0.64, 0.50, 0.030))
    for bx in (mot_x - 0.27, mot_x + 0.27):
        for by in (mot_y - 0.20, mot_y + 0.20):
            add_bolt(bm_ped, (bx, by, 0.318), radius=0.014, height=0.014)
    bake_objs.append(create_mesh_obj("Crusher_MotorPedestal", bm_ped, mat_iron, smooth=False, bevel_width=0.006))

    # Reusable high-precision TEFC Industrial Electric Motor from common_parts/
    bake_objs.extend(append_common_part(
        "electric_motor.blend",
        "Crusher_DriveMotor",
        location=(mot_x, mot_y, mot_z),
        rotation_euler=(0.0, 0.0, 0.0),
        scale=(0.95, 0.76, 0.95),
        material_remap=part_mat_remap,
        fallback_mat=mat_hull,
    ))

    bm_mpul = bmesh.new()
    add_cyl(bm_mpul, (mot_x, 0.94, mot_z), 0.14, 0.14, 0.12, segs=20, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    bake_objs.append(create_mesh_obj("Crusher_MotorPulley", bm_mpul, mat_iron_rot, smooth=True))

    bm_belt = bmesh.new()
    for by_off in (-0.032, 0.032):
        add_belt_strip(bm_belt, (mot_x + 0.09, 0.94 + by_off, mot_z + 0.11),
                       (-0.20 + 0.24, 0.94 + by_off, 1.88 + 0.32), 0.024, 0.026)
        add_belt_strip(bm_belt, (mot_x - 0.09, 0.94 + by_off, mot_z - 0.11),
                       (-0.20 - 0.24, 0.94 + by_off, 1.88 - 0.32), 0.024, 0.026)
    bake_objs.append(create_mesh_obj("Crusher_VBelts", bm_belt, mat_rubber, smooth=False))

    bm_guard = bmesh.new()
    add_box(bm_guard, (0.42, 1.06, 1.56), (1.62, 0.035, 0.08), rot_euler=(0.0, math.radians(37.0), 0.0))
    add_box(bm_guard, (0.42, 1.06, 1.18), (1.56, 0.035, 0.06), rot_euler=(0.0, math.radians(37.0), 0.0))
    add_box(bm_guard, (-0.24, 1.06, 1.16), (0.06, 0.06, 1.76))
    add_box(bm_guard, ( 1.08, 1.06, 0.66), (0.06, 0.06, 0.76))
    bake_objs.append(create_mesh_obj("Crusher_BeltGuard", bm_guard, mat_hazard, smooth=False, bevel_width=0.005))

    # =========================================================================
    # 4. Stage 3: Under-Jaw Discharge Hopper, Horizontal Staging Conveyor & Outlet Portal
    # =========================================================================
    out_y = jc_y
    bm_out = bmesh.new()
    add_box(bm_out, (-0.06, out_y, 0.71), (0.82, CONVEYOR_INNER_W - 0.02, 0.045), rot_euler=(0.0, math.radians(-12.0), 0.0))
    add_box(bm_out, (-0.06, out_y - 0.30, 0.81), (0.80, 0.036, 0.20))
    add_box(bm_out, (-0.06, out_y + 0.30, 0.81), (0.80, 0.036, 0.20))
    add_box(bm_out, (0.34, out_y, 0.86), (0.04, CONVEYOR_INNER_W - 0.02, 0.22))

    add_box(bm_out, (-1.03, out_y, 0.55), (1.18, CONVEYOR_OUTER_W, 0.06))
    add_box(bm_out, (-1.03, out_y - CONVEYOR_INNER_W * 0.5 - 0.03, 0.67), (1.18, 0.06, 0.18))
    add_box(bm_out, (-1.03, out_y + CONVEYOR_INNER_W * 0.5 + 0.03, 0.67), (1.18, 0.06, 0.18))
    for lx in (-0.56, -1.16):
        for sy in (out_y - 0.33, out_y + 0.33):
            add_box(bm_out, (lx, sy, 0.40), (0.09, 0.08, 0.24))
            add_box(bm_out, (lx, sy, 0.295), (0.16, 0.15, 0.03))
    bake_objs.append(create_mesh_obj("Crusher_OutputBay", bm_out, mat_steel, smooth=False, bevel_width=0.007))

    # Reusable high-precision standardized conveyor outlet portal (X = -1.62 .. -1.98, ZERO overlap)
    bake_objs.extend(append_common_part(
        "conveyor_portal.blend",
        "Crusher_Outlet",
        location=(-1.62, out_y, 0.0),
        rotation_euler=(0.0, 0.0, math.pi),
        material_remap=part_mat_remap,
        fallback_mat=mat_steel,
    ))

    bm_out_rol = bmesh.new()
    for i in range(9):
        rx = -0.52 - i * 0.175
        add_cyl(bm_out_rol, (rx, out_y, CONVEYOR_SURFACE_Z - 0.032), 0.032, 0.032, CONVEYOR_INNER_W - 0.03,
                segs=14, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    bake_objs.append(create_mesh_obj("Crusher_OutputRollers", bm_out_rol, mat_manganese, smooth=True))

    # =========================================================================
    # 5. Modular Operator Control Console & Animated Industrial Instruments
    #    Built from common_parts/ with seeded Raft-style procedural distortion
    # =========================================================================
    ctrl_x, ctrl_y, ctrl_z = -1.36, -1.04, 0.28

    # 5A. Sloped Control Cabinet Pedestal (resting flush on deck Z=0.28)
    bake_objs.extend(append_common_part(
        "panel_console_pedestal.blend",
        "Crusher_Console",
        location=(ctrl_x, ctrl_y, ctrl_z),
        material_remap=part_mat_remap,
        fallback_mat=mat_dark,
        distort=0.45,
        seed=100,
        pin_plane="bottom",
    ))

    # 5B. Sloped Top Instrument Panel (-18 deg face center at y = ctrl_y - 0.210, z = ctrl_z + 0.932)
    slope_rot = (math.radians(-18.0), 0.0, 0.0)
    slope_y = ctrl_y - 0.208
    slope_z = ctrl_z + 0.930

    # Square Analog Power Meter (player-left on sloped console)
    bake_objs.extend(append_common_part(
        "meter_power_square.blend",
        "Crusher_PowerMeter",
        location=(ctrl_x - 0.175, slope_y, slope_z),
        rotation_euler=slope_rot,
        scale=(1.02, 1.02, 1.02),
        material_remap=part_mat_remap,
        fallback_mat=mat_iron,
        distort=0.55,
        seed=101,
        pin_plane="back",
        rig_out=instrument_rigs,
    ))

    # Round Analog Pressure/RPM Gauge (center on sloped console)
    bake_objs.extend(append_common_part(
        "gauge_round_analog.blend",
        "Crusher_PressureGauge",
        location=(ctrl_x + 0.005, slope_y, slope_z),
        rotation_euler=slope_rot,
        scale=(1.05, 1.05, 1.05),
        material_remap=part_mat_remap,
        fallback_mat=mat_brass,
        distort=0.50,
        seed=102,
        pin_plane="back",
        rig_out=instrument_rigs,
    ))

    # Mushroom-Head Emergency Stop Button (player-right on sloped console)
    bake_objs.extend(append_common_part(
        "btn_emergency_stop.blend",
        "Crusher_EStop",
        location=(ctrl_x + 0.180, slope_y, slope_z),
        rotation_euler=slope_rot,
        scale=(0.98, 0.98, 0.98),
        material_remap=part_mat_remap,
        fallback_mat=mat_iron,
        distort=0.45,
        seed=103,
        pin_plane="back",
        rig_out=instrument_rigs,
    ))

    # 5C. Top Caged Warning Beacon (resting on top flat shelf Z = ctrl_z + 0.96 = 1.24)
    beacon_baked, beacon_dyn = append_common_part(
        "beacon_warning_light.blend",
        "Crusher_Beacon",
        location=(ctrl_x + 0.19, ctrl_y + 0.08, ctrl_z + 0.96),
        material_remap=part_mat_remap,
        fallback_mat=mat_iron,
        distort=0.35,
        seed=104,
        pin_plane="bottom",
        unbaked_mat_names=unbaked_mat_names,
    )
    bake_objs.extend(beacon_baked)
    for dobj in beacon_dyn:
        if dobj.name.endswith("Beacon_Lens"):
            dobj.name = "Crusher_StatusLed"

    # 5D. Front Vertical Door Instruments (door recessed flat face at Y = ctrl_y - 0.170)
    door_y = ctrl_y - 0.170

    # 5-Segment Recessed Progress LED Bar (upper door)
    bar_baked, bar_dyn = append_common_part(
        "display_led_bar5.blend",
        "Crusher_LedBar",
        location=(ctrl_x, door_y, ctrl_z + 0.675),
        scale=(0.92, 1.0, 0.92),
        material_remap=part_mat_remap,
        fallback_mat=mat_iron,
        distort=0.30,
        seed=105,
        pin_plane="back",
        unbaked_mat_names=unbaked_mat_names,
    )
    bake_objs.extend(bar_baked)
    for dobj in bar_dyn:
        for i in range(5):
            if dobj.name.endswith(f"ProgressBar_{i}"):
                dobj.name = f"Crusher_ProgressBar_{i}"

    # Rotary Mode Selector Switch (mid-right on door)
    bake_objs.extend(append_common_part(
        "switch_rotary_selector.blend",
        "Crusher_ModeSwitch",
        location=(ctrl_x + 0.155, door_y, ctrl_z + 0.455),
        scale=(0.95, 0.95, 0.95),
        material_remap=part_mat_remap,
        fallback_mat=mat_steel,
        distort=0.50,
        seed=106,
        pin_plane="back",
        rig_out=instrument_rigs,
    ))

    # Start/Stop Dual Push-Button Station (lower-right on door)
    bake_objs.extend(append_common_part(
        "btn_push_pair.blend",
        "Crusher_StartStop",
        location=(ctrl_x + 0.155, door_y, ctrl_z + 0.255),
        scale=(0.95, 0.95, 0.95),
        material_remap=part_mat_remap,
        fallback_mat=mat_iron,
        distort=0.45,
        seed=107,
        pin_plane="back",
        rig_out=instrument_rigs,
    ))

    # 5E. Heavy Knife Breaker Throw Lever on +X side of pedestal (facing walkway & crusher!)
    bake_objs.extend(append_common_part(
        "switch_knife_breaker.blend",
        "Crusher_MainBreaker",
        location=(ctrl_x + 0.290, ctrl_y - 0.01, ctrl_z + 0.49),
        rotation_euler=(0.0, 0.0, math.pi * 0.5),
        scale=(1.05, 1.05, 1.05),
        material_remap=part_mat_remap,
        fallback_mat=mat_iron,
        distort=0.55,
        seed=109,
        pin_plane="back",
        rig_out=instrument_rigs,
    ))

    # Riveted Industrial Warning Plaques
    create_decal_plate("Crusher_Decal_HV", (ctrl_x - 0.055, door_y - 0.010, ctrl_z + 0.36), 0.27, 0.20, 0.012,
                       (0.0, math.radians(-2.2), 0.0), mat_warn_hv)
    create_decal_plate("Crusher_Decal_Hot", (0.28, -0.436, 1.32), 0.34, 0.24, 0.012,
                       (0.0, math.radians(2.5), 0.0), mat_warn_hot)

    # Export Unity instrument animation rig manifest
    rig_path = os.path.join(OUT_DIR, "ore_crusher_instruments.txt")
    write_instrument_manifest(rig_path, instrument_rigs)
    print(f"[OreCrusher] Wrote {len(instrument_rigs)} animated instrument rigs -> {rig_path}")

    # =========================================================================
    # 6. Multi-Pass Cycles Baking -> Unified Atlas -> Export .blend/.obj & Previews
    # =========================================================================
    bake_atlas_maps(bake_objs, source_bake_mats)

    blend_path = os.path.join(OUT_DIR, "ore_crusher.blend")
    obj_path = os.path.join(OUT_DIR, "ore_crusher.obj")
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
    for o in sorted(mesh_objs, key=lambda x: x.name):
        tris = sum(max(0, len(p.vertices) - 2) for p in o.data.polygons)
        total_tris += tris
    print(f"[OreCrusher] Exported {obj_path} (parts={len(mesh_objs)}, total triangles={total_tris})")

    # Studio 3-point sunlit lighting for previews (showing the ACTUAL baked textures!)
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

    render_preview((4.1, -5.2, 3.0), (0.0, 0.0, 1.05), os.path.join(OUT_DIR, "preview_hero.png"))
    render_preview((-4.0, 5.0, 3.1), (0.0, 0.0, 1.05), os.path.join(OUT_DIR, "preview_rear.png"))
    print("[OreCrusher] Rendered preview_hero.png and preview_rear.png")


if __name__ == "__main__":
    build_ore_crusher()
