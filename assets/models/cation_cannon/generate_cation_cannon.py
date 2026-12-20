import bpy
import bmesh
import math
import os
import sys
import time
from mathutils import Vector, Matrix, Euler

OUT_DIR = os.path.dirname(os.path.abspath(__file__))
PARTS_DIR = os.path.join(OUT_DIR, "parts")
COMMON_PARTS_DIR = os.path.abspath(os.path.join(OUT_DIR, "..", "common_parts"))
if COMMON_PARTS_DIR not in sys.path:
    sys.path.insert(0, COMMON_PARTS_DIR)

from parts_lib import (
    clear_scene,
    srgb_rgba,
    add_box,
    add_cyl,
    add_bolt,
    add_hollow_ring_z,
    create_part_mesh,
    append_common_part,
)

# =============================================================================
# Ship-Mounted Cation Cannon (舰载阳离子炮, 29027) — v2 White Industrial Spec
# Footprint: 4x6 Decks (6.0m W x 9.0m D) -> Visual Base 5.80m x 8.80m
# Height:    2 Floors (4.84m)
# 60-30-10 Industrial Palette:
#   60% Matte Industrial Grey-White (#CFD5D9) + 5% Tonal Split (#C2C9CE) + Warm-White (#D6D4CC)
#   30% Dark Gunmetal / Charcoal Bare-Metal Skeleton (#2B2F36 ~ #3E434C) + Dark-Grey Capacitors (#383C42)
#   10% White-Gold->Orange->Crimson Gradient Coils + Ice-Blue Muzzle + Black/Yellow/Orange Industrial Decals
# Coordinate System (Unity VisualRoot = Identity):
#   Blender (bx, by, bz) -> Unity (-bx, bz, -by)
#   Front (Muzzle / Power Terminal) = -Y (Blender) -> +Z (Unity)
#   Back  (Turret Counterweight)    = +Y (Blender) -> -Z (Unity)
# Pivots:
#   Turret Yaw Pivot   : Blender (0.0, +0.25, 1.05) -> Unity (0.0, 1.05, -0.25)
#   Barrel Pitch Pivot : Blender (0.0,  0.00, 2.40) -> Unity (0.0, 2.40,  0.00)
# =============================================================================
TURRET_PIVOT = Vector((0.0, 0.25, 1.05))
BARREL_PIVOT = Vector((0.0, 0.00, 2.40))
BAKE_RES = 1024

UNBAKED_DYNAMIC_MATS = {
    "Mat_PlasmaCore",
    "Mat_CoilGlowCore",
    "Mat_CoilGlowMid",
    "Mat_CoilGlowEdge",
    "Mat_CoilGlow",
    "Mat_VentGlow",
    "Mat_HeatFinGlow",
    "Mat_SideEnergyGrille",
    "Mat_CoolantGlass",
    "Mat_CoolantWater",
    "Mat_ChargeBar",
    "Mat_StatusLed",
    "Mat_RedTerminal",
    "Mat_BlueTerminal",
}


def make_simple_mat(name, color, metallic=0.2, roughness=0.45, emission=None, emission_strength=0.0):
    mat = bpy.data.materials.get(name)
    if mat is None:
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
    bump_strength=0.22,
    edge_wear_strength=0.65,
    edge_wear_color=(0.56, 0.60, 0.65),
    edge_wear_metallic=None,
    rust_amount=0.32,
    soot_amount=0.36,
):
    """
    White-Industrial & Dark-Bare-Metal PBR shader for Cycles 5-pass baking.
    Supports:
      - High PBR contrast (matte white paint M=0.04/R=0.64 vs dark bare metal M=0.90/R=0.40)
      - Dark chipped edge wear on white painted armor (exposing dark bare metal underneath!)
      - Soot/grime + sea-salt rust concentrated in AO crevices & radiator vents
      - Micro-surface bump for eliminating smooth plastic look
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
    noise_macro.inputs["Scale"].default_value = 2.4 if style != "wood" else 4.8
    noise_macro.inputs["Detail"].default_value = 7.0
    noise_macro.inputs["Roughness"].default_value = 0.64
    nt.links.new(geom.outputs["Position"], noise_macro.inputs["Vector"])

    noise_mid = nt.nodes.new("ShaderNodeTexNoise")
    noise_mid.inputs["Scale"].default_value = 11.0
    noise_mid.inputs["Detail"].default_value = 6.0
    noise_mid.inputs["Roughness"].default_value = 0.68
    nt.links.new(geom.outputs["Position"], noise_mid.inputs["Vector"])

    col_lin = srgb_rgba(color)[:3]

    if style == "hazard":
        add_xy = nt.nodes.new("ShaderNodeMath")
        add_xy.operation = 'ADD'
        nt.links.new(sep_pos.outputs["X"], add_xy.inputs[0])
        nt.links.new(sep_pos.outputs["Y"], add_xy.inputs[1])

        mul_freq = nt.nodes.new("ShaderNodeMath")
        mul_freq.operation = 'MULTIPLY'
        mul_freq.inputs[1].default_value = 3.6
        nt.links.new(add_xy.outputs["Value"], mul_freq.inputs[0])

        frac = nt.nodes.new("ShaderNodeMath")
        frac.operation = 'FRACT'
        nt.links.new(mul_freq.outputs["Value"], frac.inputs[0])

        stripe = nt.nodes.new("ShaderNodeMapRange")
        stripe.inputs["From Min"].default_value = 0.46
        stripe.inputs["From Max"].default_value = 0.50
        stripe.clamp = True
        nt.links.new(frac.outputs["Value"], stripe.inputs["Value"])

        mix_base = nt.nodes.new("ShaderNodeMix")
        mix_base.data_type = 'RGBA'
        mix_base.inputs["A"].default_value = srgb_rgba((0.09, 0.10, 0.11))
        mix_base.inputs["B"].default_value = (*col_lin, 1.0)
        nt.links.new(stripe.outputs["Result"], mix_base.inputs["Factor"])
        base_col_socket = mix_base.outputs["Result"]
    elif style == "wood":
        map_w = nt.nodes.new("ShaderNodeMapping")
        map_w.inputs["Scale"].default_value = (1.6, 10.0, 2.5)
        nt.links.new(geom.outputs["Position"], map_w.inputs["Vector"])
        noise_w = nt.nodes.new("ShaderNodeTexNoise")
        noise_w.inputs["Scale"].default_value = 4.0
        noise_w.inputs["Detail"].default_value = 8.0
        nt.links.new(map_w.outputs["Vector"], noise_w.inputs["Vector"])

        mix_base = nt.nodes.new("ShaderNodeMix")
        mix_base.data_type = 'RGBA'
        mix_base.inputs["A"].default_value = (col_lin[0] * 0.72, col_lin[1] * 0.68, col_lin[2] * 0.64, 1.0)
        mix_base.inputs["B"].default_value = (min(1.0, col_lin[0] * 1.15), min(1.0, col_lin[1] * 1.12), min(1.0, col_lin[2] * 1.08), 1.0)
        nt.links.new(noise_w.outputs["Fac"], mix_base.inputs["Factor"])
        base_col_socket = mix_base.outputs["Result"]
    else:
        # Subtle weathering variation on matte paint or bare metal (never pure white!)
        mix_base = nt.nodes.new("ShaderNodeMix")
        mix_base.data_type = 'RGBA'
        lo_mul = 0.88 if style == "white_paint" else 0.82
        hi_mul = 1.04 if style == "white_paint" else 1.14
        mix_base.inputs["A"].default_value = (col_lin[0] * lo_mul, col_lin[1] * lo_mul, col_lin[2] * lo_mul, 1.0)
        mix_base.inputs["B"].default_value = (min(0.92, col_lin[0] * hi_mul), min(0.92, col_lin[1] * hi_mul), min(0.92, col_lin[2] * hi_mul), 1.0)
        nt.links.new(noise_macro.outputs["Fac"], mix_base.inputs["Factor"])
        base_col_socket = mix_base.outputs["Result"]

    # Ambient Occlusion for crevices, louvers, & panel seams
    ao_node = nt.nodes.new("ShaderNodeAmbientOcclusion")
    ao_node.samples = 8
    ao_node.inputs["Distance"].default_value = 0.58

    ao_pow = nt.nodes.new("ShaderNodeMath")
    ao_pow.name = "OUT_AO"
    ao_pow.operation = 'POWER'
    ao_pow.inputs[1].default_value = 1.45
    nt.links.new(ao_node.outputs["AO"], ao_pow.inputs[0])

    # Layer 1: Sea-Salt Rust in crevices (modulated by noise so it looks organic, not uniform)
    inv_ao = nt.nodes.new("ShaderNodeMath")
    inv_ao.operation = 'SUBTRACT'
    inv_ao.inputs[0].default_value = 1.0
    nt.links.new(ao_pow.outputs["Value"], inv_ao.inputs[1])

    rust_noise = nt.nodes.new("ShaderNodeMath")
    rust_noise.operation = 'MULTIPLY'
    nt.links.new(inv_ao.outputs["Value"], rust_noise.inputs[0])
    nt.links.new(noise_macro.outputs["Fac"], rust_noise.inputs[1])

    rust_fac = nt.nodes.new("ShaderNodeMath")
    rust_fac.operation = 'MULTIPLY'
    rust_fac.inputs[1].default_value = min(1.0, rust_amount * 1.45)
    nt.links.new(rust_noise.outputs["Value"], rust_fac.inputs[0])

    mix_rust = nt.nodes.new("ShaderNodeMix")
    mix_rust.data_type = 'RGBA'
    mix_rust.inputs["B"].default_value = srgb_rgba((0.36, 0.21, 0.11))
    nt.links.new(rust_fac.outputs["Value"], mix_rust.inputs["Factor"])
    nt.links.new(base_col_socket, mix_rust.inputs["A"])

    # Layer 2: Thermal Soot & Oil Grime in deep crevices / louvers / exhausts
    soot_fac = nt.nodes.new("ShaderNodeMath")
    soot_fac.operation = 'MULTIPLY'
    soot_fac.inputs[1].default_value = soot_amount
    nt.links.new(inv_ao.outputs["Value"], soot_fac.inputs[0])

    mix_soot = nt.nodes.new("ShaderNodeMix")
    mix_soot.data_type = 'RGBA'
    mix_soot.inputs["B"].default_value = srgb_rgba((0.10, 0.11, 0.12))
    nt.links.new(soot_fac.outputs["Value"], mix_soot.inputs["Factor"])
    nt.links.new(mix_rust.outputs["Result"], mix_soot.inputs["A"])

    # Layer 3: Geometric Curvature Edge Wear (Dark Chipped Metal on White Armor; Bright Steel on Dark Metal!)
    bevel_node = nt.nodes.new("ShaderNodeBevel")
    bevel_node.samples = 4
    bevel_node.inputs["Radius"].default_value = 0.036

    dot_edge = nt.nodes.new("ShaderNodeVectorMath")
    dot_edge.operation = 'DOT_PRODUCT'
    nt.links.new(geom.outputs["Normal"], dot_edge.inputs[0])
    nt.links.new(bevel_node.outputs["Normal"], dot_edge.inputs[1])

    edge_raw = nt.nodes.new("ShaderNodeMapRange")
    edge_raw.inputs["From Min"].default_value = 0.86
    edge_raw.inputs["From Max"].default_value = 0.990
    edge_raw.inputs["To Min"].default_value = edge_wear_strength
    edge_raw.inputs["To Max"].default_value = 0.0
    edge_raw.clamp = True
    nt.links.new(dot_edge.outputs["Value"], edge_raw.inputs["Value"])

    # Break up edge wear slightly with mid-frequency noise for authentic paint-chipping
    chip_mod = nt.nodes.new("ShaderNodeMapRange")
    chip_mod.inputs["From Min"].default_value = 0.28
    chip_mod.inputs["From Max"].default_value = 0.72
    chip_mod.inputs["To Min"].default_value = 0.35
    chip_mod.inputs["To Max"].default_value = 1.0
    chip_mod.clamp = True
    nt.links.new(noise_mid.outputs["Fac"], chip_mod.inputs["Value"])

    edge_final = nt.nodes.new("ShaderNodeMath")
    edge_final.operation = 'MULTIPLY'
    nt.links.new(edge_raw.outputs["Result"], edge_final.inputs[0])
    nt.links.new(chip_mod.outputs["Result"], edge_final.inputs[1])

    mix_edge = nt.nodes.new("ShaderNodeMix")
    mix_edge.data_type = 'RGBA'
    mix_edge.inputs["B"].default_value = srgb_rgba(edge_wear_color)
    nt.links.new(edge_final.outputs["Value"], mix_edge.inputs["Factor"])
    nt.links.new(mix_soot.outputs["Result"], mix_edge.inputs["A"])

    # Bake soft AO into Albedo for crisp Unity lighting contrast
    ao_tint = nt.nodes.new("ShaderNodeMix")
    ao_tint.data_type = 'RGBA'
    ao_tint.name = "OUT_ALBEDO"
    ao_tint.inputs["A"].default_value = srgb_rgba((0.07, 0.08, 0.09))
    nt.links.new(ao_pow.outputs["Value"], ao_tint.inputs["Factor"])
    nt.links.new(mix_edge.outputs["Result"], ao_tint.inputs["B"])

    # Metallic Map: if chipped edges on white paint expose bare metal, boost metallic on chipped edges!
    met_base = nt.nodes.new("ShaderNodeMapRange")
    met_base.inputs["From Min"].default_value = 0.0
    met_base.inputs["From Max"].default_value = 1.0
    met_base.inputs["To Min"].default_value = max(0.0, metallic - 0.04)
    met_base.inputs["To Max"].default_value = min(1.0, metallic + 0.04)
    met_base.clamp = True
    nt.links.new(noise_mid.outputs["Fac"], met_base.inputs["Value"])

    if edge_wear_metallic is not None:
        met_out = nt.nodes.new("ShaderNodeMix")
        met_out.data_type = 'FLOAT'
        met_out.name = "OUT_METALLIC"
        met_out.inputs["B"].default_value = edge_wear_metallic
        nt.links.new(edge_final.outputs["Value"], met_out.inputs["Factor"])
        nt.links.new(met_base.outputs["Result"], met_out.inputs["A"])
        met_socket = met_out.outputs["Result"]
    else:
        met_base.name = "OUT_METALLIC"
        met_socket = met_base.outputs["Result"]

    # Roughness Map: matte white paint stays matte (0.56~0.70), bare metal stays crisp (0.34~0.48)
    rough_out = nt.nodes.new("ShaderNodeMapRange")
    rough_out.name = "OUT_ROUGHNESS"
    rough_out.inputs["From Min"].default_value = 0.0
    rough_out.inputs["From Max"].default_value = 1.0
    rough_out.inputs["To Min"].default_value = max(0.14, roughness - 0.08)
    rough_out.inputs["To Max"].default_value = min(0.92, roughness + 0.08)
    rough_out.clamp = True
    nt.links.new(noise_mid.outputs["Fac"], rough_out.inputs["Value"])

    # Micro-Bump -> Tangent Normal
    bump = nt.nodes.new("ShaderNodeBump")
    bump.inputs["Strength"].default_value = bump_strength
    bump.inputs["Distance"].default_value = 0.010
    nt.links.new(noise_mid.outputs["Fac"], bump.inputs["Height"])

    nt.links.new(ao_tint.outputs["Result"], bsdf.inputs["Base Color"])
    nt.links.new(met_socket, bsdf.inputs["Metallic"])
    nt.links.new(rough_out.outputs["Result"], bsdf.inputs["Roughness"])
    nt.links.new(bump.outputs["Normal"], bsdf.inputs["Normal"])
    return mat


def _draw_rect(buf, w, h, x0, y0, x1, y1, rgba):
    ix0 = max(0, min(w, int(x0)))
    ix1 = max(0, min(w, int(x1)))
    iy0 = max(0, min(h, int(y0)))
    iy1 = max(0, min(h, int(y1)))
    for y in range(iy0, iy1):
        row = y * w
        for x in range(ix0, ix1):
            idx = (row + x) * 4
            buf[idx] = rgba[0]
            buf[idx + 1] = rgba[1]
            buf[idx + 2] = rgba[2]
            buf[idx + 3] = rgba[3]


def _make_decal_image_01():
    """Generate crisp industrial '01' stencil decal image (256x128) on Naval Blue backing for turret cheeks."""
    w, h = 256, 128
    bg = (0.118, 0.247, 0.400, 1.0)      # Naval Tactical Blue #1E3F66
    fg = (0.86, 0.89, 0.92, 1.0)         # Crisp off-white stencil numerals
    orange = (0.90, 0.48, 0.12, 1.0)     # High-voltage orange accent bar
    buf = [0.0] * (w * h * 4)
    _draw_rect(buf, w, h, 0, 0, w, h, bg)

    # Top & bottom industrial framing bars + orange accent stripe
    _draw_rect(buf, w, h, 10, 108, 246, 118, orange)
    _draw_rect(buf, w, h, 10, 10, 246, 18, fg)

    # Stencil "0" (left half: x=36..112, y=28..98)
    _draw_rect(buf, w, h, 36, 28, 112, 42, fg)   # bottom bar
    _draw_rect(buf, w, h, 36, 84, 112, 98, fg)   # top bar
    _draw_rect(buf, w, h, 36, 28, 54, 98, fg)    # left leg
    _draw_rect(buf, w, h, 94, 28, 112, 98, fg)   # right leg
    # Stencil bridge gaps
    _draw_rect(buf, w, h, 70, 26, 78, 44, bg)
    _draw_rect(buf, w, h, 70, 82, 78, 100, bg)

    # Stencil "1" (right half: x=144..208, y=28..98)
    _draw_rect(buf, w, h, 166, 28, 186, 98, fg)  # vertical stem
    _draw_rect(buf, w, h, 144, 78, 168, 94, fg)  # top serif
    _draw_rect(buf, w, h, 144, 28, 208, 42, fg)  # base serif

    # Small technical barcode ticks on far right
    for bx in (218, 224, 232, 238, 242):
        _draw_rect(buf, w, h, bx, 32, bx + 3, 94, fg)

    img = bpy.data.images.new("DecalImg_01", width=w, height=h, alpha=True, float_buffer=False)
    img.colorspace_settings.name = 'sRGB'
    img.pixels.foreach_set(buf)
    img.pack()
    return img


def _make_decal_image_hv():
    """Generate crisp industrial CAUTION / High-Voltage decal image (256x128)."""
    w, h = 256, 128
    yellow = (0.90, 0.68, 0.12, 1.0)
    dark = (0.10, 0.11, 0.12, 1.0)
    white = (0.82, 0.84, 0.85, 1.0)
    buf = [0.0] * (w * h * 4)
    _draw_rect(buf, w, h, 0, 0, w, h, dark)
    _draw_rect(buf, w, h, 8, 8, w - 8, h - 8, yellow)
    _draw_rect(buf, w, h, 16, 16, w - 16, h - 16, dark)

    # Diagonal hazard border along bottom strip (y=16..38)
    for y in range(16, 38):
        for x in range(16, w - 16):
            if ((x + y) // 16) % 2 == 0:
                idx = (y * w + x) * 4
                buf[idx], buf[idx + 1], buf[idx + 2], buf[idx + 3] = yellow

    # Yellow warning triangle + lightning bolt on left (x=28..96, y=46..108)
    for y in range(46, 108):
        t = (y - 46) / 62.0
        half_w = int((1.0 - t) * 34)
        cx = 62
        _draw_rect(buf, w, h, cx - half_w, y, cx + half_w, y + 1, yellow)
    # Dark lightning bolt inside triangle
    _draw_rect(buf, w, h, 59, 76, 67, 94, dark)
    _draw_rect(buf, w, h, 55, 68, 69, 76, dark)
    _draw_rect(buf, w, h, 58, 52, 65, 70, dark)

    # Stylized bold "HV / CAUTION" industrial block bars on right (x=108..232)
    _draw_rect(buf, w, h, 108, 80, 232, 104, yellow)
    _draw_rect(buf, w, h, 114, 86, 128, 98, dark)
    _draw_rect(buf, w, h, 134, 86, 152, 98, dark)
    _draw_rect(buf, w, h, 158, 86, 174, 98, dark)
    _draw_rect(buf, w, h, 180, 86, 200, 98, dark)
    _draw_rect(buf, w, h, 206, 86, 226, 98, dark)
    # Sub-bars
    _draw_rect(buf, w, h, 108, 58, 196, 68, white)
    _draw_rect(buf, w, h, 108, 46, 168, 53, white)

    img = bpy.data.images.new("DecalImg_HV", width=w, height=h, alpha=True, float_buffer=False)
    img.colorspace_settings.name = 'sRGB'
    img.pixels.foreach_set(buf)
    img.pack()
    return img


def make_decal_bake_mat(name, decal_img):
    """Cycles-bakeable material that reads a procedural decal image via UV layer 'DecalUV'."""
    mat = bpy.data.materials.new(name=name)
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()

    out = nt.nodes.new("ShaderNodeOutputMaterial")
    out.name = "MatOutput"
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    bsdf.name = "MainBSDF"
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])

    uv_node = nt.nodes.new("ShaderNodeUVMap")
    uv_node.uv_map = "DecalUV"

    tex = nt.nodes.new("ShaderNodeTexImage")
    tex.image = decal_img
    nt.links.new(uv_node.outputs["UV"], tex.inputs["Vector"])

    ao_node = nt.nodes.new("ShaderNodeAmbientOcclusion")
    ao_node.samples = 8
    ao_node.inputs["Distance"].default_value = 0.45

    ao_pow = nt.nodes.new("ShaderNodeMath")
    ao_pow.name = "OUT_AO"
    ao_pow.operation = 'POWER'
    ao_pow.inputs[1].default_value = 1.30
    nt.links.new(ao_node.outputs["AO"], ao_pow.inputs[0])

    ao_tint = nt.nodes.new("ShaderNodeMix")
    ao_tint.data_type = 'RGBA'
    ao_tint.name = "OUT_ALBEDO"
    ao_tint.inputs["A"].default_value = srgb_rgba((0.08, 0.09, 0.10))
    nt.links.new(ao_pow.outputs["Value"], ao_tint.inputs["Factor"])
    nt.links.new(tex.outputs["Color"], ao_tint.inputs["B"])

    met_val = nt.nodes.new("ShaderNodeValue")
    met_val.name = "OUT_METALLIC"
    met_val.outputs[0].default_value = 0.05

    rough_val = nt.nodes.new("ShaderNodeValue")
    rough_val.name = "OUT_ROUGHNESS"
    rough_val.outputs[0].default_value = 0.62

    nt.links.new(ao_tint.outputs["Result"], bsdf.inputs["Base Color"])
    nt.links.new(met_val.outputs[0], bsdf.inputs["Metallic"])
    nt.links.new(rough_val.outputs[0], bsdf.inputs["Roughness"])
    return mat


def create_decal_plate(name, center, size_wh, rot_euler, mat, bake_objs):
    """Create a thin UV-mapped industrial decal plaque whose DecalUV bakes cleanly into the main atlas."""
    w, h = size_wh
    bm = bmesh.new()
    v0 = bm.verts.new((-w * 0.5, 0.0, -h * 0.5))
    v1 = bm.verts.new((w * 0.5, 0.0, -h * 0.5))
    v2 = bm.verts.new((w * 0.5, 0.0, h * 0.5))
    v3 = bm.verts.new((-w * 0.5, 0.0, h * 0.5))
    face = bm.faces.new((v0, v1, v2, v3))

    uv_layer = bm.loops.layers.uv.new("DecalUV")
    uvs = [(0.0, 0.0), (1.0, 0.0), (1.0, 1.0), (0.0, 1.0)]
    for loop, uv in zip(face.loops, uvs):
        loop[uv_layer].uv = uv

    xform = Matrix.Translation(Vector(center)) @ Euler(rot_euler, 'XYZ').to_matrix().to_4x4()
    bmesh.ops.transform(bm, matrix=xform, verts=bm.verts)

    mesh = bpy.data.meshes.new(name + "_Mesh")
    bm.to_mesh(mesh)
    bm.free()
    # Add AtlasUV as active UV layer for Cycles atlas packing while keeping DecalUV intact for sampling!
    atlas_uv = mesh.uv_layers.new(name="AtlasUV")
    mesh.uv_layers.active = atlas_uv
    atlas_uv.active_render = True

    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.data.materials.append(mat)
    bake_objs.append(obj)
    return obj


def import_subpart_blend(blend_filename, prefix, location, rotation_euler, mat_remap, bake_objs, dynamic_objs):
    """
    Append all mesh objects from an independent sub-part .blend in parts/,
    transform & bake their world matrix into clean prefixed objects, and remap materials.
    """
    blend_path = os.path.join(PARTS_DIR, blend_filename)
    if not os.path.isfile(blend_path):
        raise FileNotFoundError(f"Missing sub-part blend: {blend_path}")

    with bpy.data.libraries.load(blend_path, link=False) as (data_from, data_to):
        data_to.objects = list(data_from.objects)

    rot_mat = Euler(rotation_euler, 'XYZ').to_matrix().to_4x4()
    xform = Matrix.Translation(Vector(location)) @ rot_mat

    imported = []
    for obj in data_to.objects:
        if obj is None or obj.type != 'MESH':
            if obj is not None:
                bpy.data.objects.remove(obj, do_unlink=True)
            continue

        bpy.context.collection.objects.link(obj)
        obj.name = f"{prefix}_{obj.name}"

        obj.data.transform(xform @ obj.matrix_world)
        obj.matrix_world = Matrix.Identity(4)

        is_dynamic = False
        for slot in obj.material_slots:
            if slot.material is None:
                continue
            base_mname = slot.material.name.split(".")[0]
            if base_mname in UNBAKED_DYNAMIC_MATS:
                is_dynamic = True
            if base_mname in mat_remap:
                slot.material = mat_remap[base_mname]

        if is_dynamic:
            dynamic_objs.append(obj)
        else:
            bake_objs.append(obj)
        imported.append(obj)

    return imported


def build_base_deck_and_ring(
    mat_iron,
    mat_steel,
    mat_white_alt,
    mat_wood,
    mat_hazard,
    mat_copper,
    bake_objs,
):
    """
    Build the 4x6 (5.80m x 8.80m) heavy dark-gunmetal naval deck platform,
    bolted panel seams, exposed 36-tooth slewing gear ring, & clean rear deck.
    """
    # 1. Heavy Dark Gunmetal Deck Chassis & Perimeter Frame (Base_DeckChassis — #2B2F36)
    bm_deck = bmesh.new()
    # Lower heavy steel foundation (5.76m x 8.76m x 0.34m)
    add_box(bm_deck, (0.0, 0.0, 0.17), (5.76, 8.76, 0.34))
    # Upper stepped armored deck slab (5.52m x 8.44m x 0.28m -> top at z = 0.62m)
    add_box(bm_deck, (0.0, 0.0, 0.48), (5.52, 8.44, 0.28))
    # 8 heavy perimeter deck anchor lugs & bolts + outer vertical stiffener ribs (panel seams)
    for sx in (-2.74, 2.74):
        for sy in (-3.95, -1.35, 1.35, 3.95):
            add_box(bm_deck, (sx, sy, 0.24), (0.28, 0.36, 0.44))
            add_bolt(bm_deck, (sx, sy, 0.48), radius=0.048, height=0.045)
        for ry in (-2.65, 0.0, 2.65):
            add_box(bm_deck, (sx * 1.045, ry, 0.34), (0.08, 0.12, 0.56))
    # Forward dark steel blast deflector apron
    add_box(bm_deck, (0.0, -4.10, 0.70), (3.80, 0.52, 0.20), rot_euler=(math.radians(16.0), 0.0, 0.0))
    bake_objs.append(create_part_mesh("Base_DeckChassis", bm_deck, mat_iron, smooth=False, bevel_width=0.008, bevel_segments=1))

    # 2. Bolted Deck Armor Panels, Rear Maintenance Hatches & Rivets (Base_DeckPanels — #3E434C)
    bm_panels = bmesh.new()
    # Segmented bolted steel deck plates with visible seam gaps around the slewing ring & rear deck
    for px in (-1.45, 0.0, 1.45):
        add_box(bm_panels, (px, 3.25, 0.64), (1.32, 1.55, 0.045))
        for bx in (-0.54, 0.54):
            for by in (-0.64, 0.64):
                add_bolt(bm_panels, (px + bx, 3.25 + by, 0.67), radius=0.022, height=0.020)
    # Front-left & front-right deck inspection panels
    for px in (-1.45, 1.45):
        add_box(bm_panels, (px, -2.55, 0.64), (1.28, 1.18, 0.045))
        for bx in (-0.52, 0.52):
            for by in (-0.48, 0.48):
                add_bolt(bm_panels, (px + bx, -2.55 + by, 0.67), radius=0.022, height=0.020)
    bake_objs.append(create_part_mesh("Base_DeckPanels", bm_panels, mat_steel, smooth=False, bevel_width=0.004, bevel_segments=1))

    # 3. White-Painted Low Armored Side Coamings (tie base visually into the 60% white turret!) (Base_WhiteCoaming)
    bm_coam = bmesh.new()
    for sx in (-2.72, 2.72):
        add_box(bm_coam, (sx, -2.65, 0.48), (0.14, 2.25, 0.28))
        add_box(bm_coam, (sx, 0.0, 0.48), (0.14, 2.40, 0.28))
        add_box(bm_coam, (sx, 2.65, 0.48), (0.14, 2.25, 0.28))
    bake_objs.append(create_part_mesh("Base_WhiteCoaming", bm_coam, mat_white_alt, smooth=False, bevel_width=0.005, bevel_segments=1))

    # 4. Prominent Exposed Slewing Bearing Pedestal & 36-Tooth Gear Ring (Base_SlewingRing)
    bm_ring = bmesh.new()
    tx, ty = TURRET_PIVOT.x, TURRET_PIVOT.y
    # Heavy circular barbette pedestal (z = 0.62 to 1.05)
    add_cyl(bm_ring, (tx, ty, 0.79), 2.20, 2.06, 0.34, segs=36)
    add_hollow_ring_z(bm_ring, (tx, ty, 0.99), 2.04, 1.72, 0.14, segs=36)
    # 36 chunky external gear teeth around the slewing ring (highly visible now!)
    for k in range(36):
        ang = 2.0 * math.pi * k / 36.0
        gx = tx + math.cos(ang) * 2.05
        gy = ty + math.sin(ang) * 2.05
        add_box(bm_ring, (gx, gy, 0.99), (0.10, 0.062, 0.13), rot_euler=(0.0, 0.0, ang))
    # 12 radial structural gusset ribs bracing the barbette to the deck
    for k in range(12):
        ang = 2.0 * math.pi * k / 12.0
        rx = tx + math.cos(ang) * 2.26
        ry = ty + math.sin(ang) * 2.26
        add_box(bm_ring, (rx, ry, 0.77), (0.38, 0.09, 0.28), rot_euler=(0.0, 0.0, ang))
    bake_objs.append(create_part_mesh("Base_SlewingRing", bm_ring, mat_iron, smooth=False, bevel_width=0.005, bevel_segments=1))

    # 5. Raft Driftwood Non-Slip Maintenance Walkways along Left/Right/Front edges (Base_WoodWalkway)
    bm_wood = bmesh.new()
    for sx in (-2.40, 2.40):
        for py in (-3.20, -2.55, -1.90, -1.25, -0.60, 0.05, 0.70, 1.35, 2.00, 2.65, 3.30):
            add_box(bm_wood, (sx, py, 0.648), (0.54, 0.54, 0.048))
    for px in (-1.50, -0.90, -0.30, 0.30, 0.90, 1.50):
        add_box(bm_wood, (px, -3.45, 0.648), (0.52, 0.56, 0.048))
    bake_objs.append(create_part_mesh("Base_WoodWalkway", bm_wood, mat_wood, smooth=False, bevel_width=0.004, bevel_segments=1))

    # 6. Heavy Industrial Safety Handrails & Rear Cable Bollards (Base_SteelTrim)
    bm_steel = bmesh.new()
    for sx in (-2.68, 2.68):
        add_cyl(bm_steel, (sx, 0.0, 1.16), 0.032, 0.032, 7.10, segs=8, rot_euler=(math.pi * 0.5, 0.0, 0.0))
        add_cyl(bm_steel, (sx, 0.0, 0.90), 0.022, 0.022, 7.10, segs=8, rot_euler=(math.pi * 0.5, 0.0, 0.0))
        for py in (-3.50, -1.75, 0.0, 1.75, 3.50):
            add_cyl(bm_steel, (sx, py, 0.90), 0.034, 0.034, 0.56, segs=8)
    bake_objs.append(create_part_mesh("Base_SteelTrim", bm_steel, mat_steel, smooth=False))

    # 7. Black-Yellow Hazard Bumpers at Front & Rear Deck Edges (Base_HazardBumpers)
    bm_haz = bmesh.new()
    add_box(bm_haz, (0.0, -4.35, 0.56), (5.68, 0.14, 0.14))
    add_box(bm_haz, (0.0, 4.35, 0.56), (5.68, 0.14, 0.14))
    bake_objs.append(create_part_mesh("Base_HazardBumpers", bm_haz, mat_hazard, smooth=False))

    # 8. Armored Copper HV Feeder Conduit from Front Terminal Block to Slewing Pedestal (Base_CopperBus)
    bm_cop = bmesh.new()
    add_cyl(bm_cop, (-0.12, -3.10, 0.42), 0.055, 0.055, 2.55, segs=12, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    add_cyl(bm_cop, (0.12, -3.10, 0.42), 0.055, 0.055, 2.55, segs=12, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    bake_objs.append(create_part_mesh("Base_CopperBus", bm_cop, mat_copper, smooth=True))


def bake_atlas_maps(bake_objs, source_mats):
    """Smart-UV pack all structural/mechanical objects into 1024x1024 Cycles 5-pass PBR atlas."""
    t0 = time.time()
    print(f"[CationCannon] Smart-UV packing {len(bake_objs)} parts into {BAKE_RES}x{BAKE_RES} atlas...")

    # Ensure every baked mesh has 'AtlasUV' as its active UV layer (preserving 'DecalUV' on decal plaques!)
    for o in bake_objs:
        uvs = o.data.uv_layers
        atlas_uv = uvs.get("AtlasUV")
        if atlas_uv is None:
            atlas_uv = uvs.new(name="AtlasUV")
        uvs.active = atlas_uv
        atlas_uv.active_render = True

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

    def _prepare_target(img_name, is_data=False):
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

    def _get_active_output(node):
        if node.type == 'MIX':
            if node.data_type == 'RGBA':
                return next(s for s in node.outputs if s.type == 'RGBA')
            if node.data_type == 'VECTOR':
                return next(s for s in node.outputs if s.type == 'VECTOR')
            return next(s for s in node.outputs if s.type == 'VALUE')
        return node.outputs[0]

    def _bake_emit(node_name, img_name, is_data=False):
        img = _prepare_target(img_name, is_data=is_data)
        for mat in source_mats:
            nt = mat.node_tree
            out = nt.nodes.get("MatOutput")
            src = nt.nodes.get(node_name)
            emit = nt.nodes.get("BAKE_EMIT")
            if emit is None:
                emit = nt.nodes.new("ShaderNodeEmission")
                emit.name = "BAKE_EMIT"
            if src is not None and out is not None:
                nt.links.new(_get_active_output(src), emit.inputs["Color"])
                nt.links.new(emit.outputs["Emission"], out.inputs["Surface"])
        bpy.ops.object.bake(type='EMIT')
        return img

    print("[CationCannon] Baking Pass 1/5: White-Industrial Stylized Albedo + Decals...")
    scene.cycles.samples = 8
    img_albedo = _bake_emit("OUT_ALBEDO", "Bake_Albedo", is_data=False)
    albedo_path = os.path.join(OUT_DIR, "cation_cannon_albedo.png")
    img_albedo.filepath_raw = albedo_path
    img_albedo.file_format = 'PNG'
    img_albedo.save()

    print("[CationCannon] Baking Pass 2/5: High-Contrast Metallic...")
    scene.cycles.samples = 2
    img_met = _bake_emit("OUT_METALLIC", "Bake_Metallic", is_data=True)

    print("[CationCannon] Baking Pass 3/5: Matte Paint vs Bare Metal Roughness...")
    scene.cycles.samples = 2
    img_rough = _bake_emit("OUT_ROUGHNESS", "Bake_Roughness", is_data=True)

    print("[CationCannon] Baking Pass 4/5: Ambient Occlusion...")
    scene.cycles.samples = 8
    img_ao = _bake_emit("OUT_AO", "Bake_AO", is_data=True)
    ao_path = os.path.join(OUT_DIR, "cation_cannon_ao.png")
    img_ao.filepath_raw = ao_path
    img_ao.file_format = 'PNG'
    img_ao.save()

    # Pack Metallic (RGB) + Smoothness (A = 1 - Roughness)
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
    metgloss_path = os.path.join(OUT_DIR, "cation_cannon_metgloss.png")
    img_metgloss.filepath_raw = metgloss_path
    img_metgloss.file_format = 'PNG'
    img_metgloss.save()

    print("[CationCannon] Baking Pass 5/5: Tangent Normal...")
    scene.cycles.samples = 2
    for mat in source_mats:
        nt = mat.node_tree
        out = nt.nodes.get("MatOutput")
        bsdf = nt.nodes.get("MainBSDF")
        if out and bsdf:
            nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
    img_normal = _prepare_target("Bake_Normal", is_data=True)
    bpy.ops.object.bake(type='NORMAL', normal_space='TANGENT')
    normal_path = os.path.join(OUT_DIR, "cation_cannon_normal.png")
    img_normal.filepath_raw = normal_path
    img_normal.file_format = 'PNG'
    img_normal.save()

    # Clean up temporary DecalUV layer so exported OBJ carries only unified AtlasUV
    for o in bake_objs:
        duv = o.data.uv_layers.get("DecalUV")
        if duv is not None:
            o.data.uv_layers.remove(duv)

    # Assign unified baked PBR material to all baked objects
    baked_mat = bpy.data.materials.new(name="Mat_CationCannonBaked")
    baked_mat.use_nodes = True
    nt = baked_mat.node_tree
    bsdf = next((n for n in nt.nodes if n.type == 'BSDF_PRINCIPLED'), None)
    if bsdf:
        tex_a = nt.nodes.new("ShaderNodeTexImage")
        tex_a.image = img_albedo
        nt.links.new(tex_a.outputs["Color"], bsdf.inputs["Base Color"])

        tex_m = nt.nodes.new("ShaderNodeTexImage")
        tex_m.image = img_met
        nt.links.new(tex_m.outputs["Color"], bsdf.inputs["Metallic"])

        tex_r = nt.nodes.new("ShaderNodeTexImage")
        tex_r.image = img_rough
        nt.links.new(tex_r.outputs["Color"], bsdf.inputs["Roughness"])

        tex_n = nt.nodes.new("ShaderNodeTexImage")
        tex_n.image = img_normal
        nmap = nt.nodes.new("ShaderNodeNormalMap")
        nt.links.new(tex_n.outputs["Color"], nmap.inputs["Color"])
        nt.links.new(nmap.outputs["Normal"], bsdf.inputs["Normal"])

    for o in bake_objs:
        o.data.materials.clear()
        o.data.materials.append(baked_mat)

    print(f"[CationCannon] Cycles 5-pass bake finished in {time.time() - t0:.1f}s")


def render_preview(cam_loc, target_loc, out_path, res=(1120, 760)):
    scene = bpy.context.scene
    scene.render.engine = 'BLENDER_EEVEE'
    scene.render.resolution_x = res[0]
    scene.render.resolution_y = res[1]
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = 'PNG'
    scene.render.filepath = out_path

    if scene.world is None:
        scene.world = bpy.data.worlds.new("CannonPreviewWorld")
    scene.world.use_nodes = True
    bg = next((n for n in scene.world.node_tree.nodes if n.type == 'BACKGROUND'), None)
    if bg:
        bg.inputs[0].default_value = (0.14, 0.21, 0.28, 1.0)
        bg.inputs[1].default_value = 0.85

    cam_data = bpy.data.cameras.new("PreviewCam")
    cam_data.lens = 42.0
    cam_obj = bpy.data.objects.new("PreviewCam", cam_data)
    bpy.context.collection.objects.link(cam_obj)
    cam_obj.location = Vector(cam_loc)
    cam_obj.rotation_euler = (Vector(target_loc) - cam_obj.location).to_track_quat('-Z', 'Y').to_euler()
    scene.camera = cam_obj

    bpy.ops.render.render(write_still=True)
    bpy.data.objects.remove(cam_obj, do_unlink=True)
    bpy.data.cameras.remove(cam_data, do_unlink=True)


def build_cation_cannon():
    clear_scene()

    # ~45% Primary Matte Industrial Grey-White Armor (M=0.05, R=0.64, Dark Chipped Edge Wear!)
    mat_white_main = make_stylized_bake_mat(
        "Bake_WhiteArmorMain",
        (0.784, 0.816, 0.847),   # #C8D0D8 Industrial Grey-White
        metallic=0.05,
        roughness=0.64,
        style="white_paint",
        bump_strength=0.18,
        edge_wear_strength=0.78,
        edge_wear_color=(0.15, 0.17, 0.20),
        edge_wear_metallic=0.86,
        rust_amount=0.32,
        soot_amount=0.40,
    )
    # ~30% Naval Tactical Blue Armor Panels (Turret Side Skirts, Barrel Trim Bands, Capacitor Cradles & Base Coaming!)
    mat_white_alt = make_stylized_bake_mat(
        "Bake_NavalBlueArmor",
        (0.118, 0.247, 0.400),   # #1E3F66 Naval Tactical Blue
        metallic=0.14,
        roughness=0.52,
        style="metal",
        bump_strength=0.20,
        edge_wear_strength=0.68,
        edge_wear_color=(0.60, 0.66, 0.72),
        edge_wear_metallic=0.82,
        rust_amount=0.26,
        soot_amount=0.36,
    )
    mat_white_warm = make_stylized_bake_mat(
        "Bake_WhiteArmorWarm",
        (0.831, 0.824, 0.792),   # Warm off-white #D4D2CA for bolted maintenance hatches
        metallic=0.04,
        roughness=0.66,
        style="white_paint",
        bump_strength=0.18,
        edge_wear_strength=0.68,
        edge_wear_color=(0.16, 0.17, 0.19),
        edge_wear_metallic=0.82,
        rust_amount=0.28,
        soot_amount=0.36,
    )

    # ~20% Dark Gunmetal / Charcoal Bare-Metal Skeleton (M=0.88~0.92, R=0.38~0.45)
    mat_iron = make_stylized_bake_mat(
        "Bake_CastIron",
        (0.141, 0.157, 0.188),   # #242830 Deep Gunmetal
        metallic=0.88,
        roughness=0.45,
        style="metal",
        bump_strength=0.24,
        edge_wear_strength=0.54,
        edge_wear_color=(0.48, 0.52, 0.56),
        rust_amount=0.28,
        soot_amount=0.40,
    )
    mat_steel = make_stylized_bake_mat(
        "Bake_WeatheredSteel",
        (0.227, 0.251, 0.290),   # #3A404A Bare Steel
        metallic=0.90,
        roughness=0.38,
        style="metal",
        bump_strength=0.20,
        edge_wear_strength=0.58,
        edge_wear_color=(0.58, 0.62, 0.68),
        rust_amount=0.22,
        soot_amount=0.32,
    )

    # Capacitor Banks (Overhauled: Matte Dark-Grey #383C42 + High-Voltage Orange #D97724)
    mat_cap_grey = make_stylized_bake_mat(
        "Bake_CapacitorDarkGrey",
        (0.220, 0.235, 0.259),   # #383C42
        metallic=0.34,
        roughness=0.62,
        style="metal",
        bump_strength=0.16,
        edge_wear_strength=0.45,
        edge_wear_color=(0.42, 0.45, 0.49),
        rust_amount=0.18,
        soot_amount=0.34,
    )
    mat_hv_orange = make_stylized_bake_mat(
        "Bake_HVOrange",
        (0.851, 0.467, 0.141),   # #D97724
        metallic=0.12,
        roughness=0.50,
        style="white_paint",
        bump_strength=0.14,
        edge_wear_strength=0.56,
        edge_wear_color=(0.16, 0.16, 0.18),
        edge_wear_metallic=0.80,
        rust_amount=0.20,
        soot_amount=0.28,
    )

    mat_copper = make_stylized_bake_mat(
        "Bake_CopperCoil",
        (0.76, 0.40, 0.18),
        metallic=0.92,
        roughness=0.34,
        rust_amount=0.16,
        soot_amount=0.26,
    )
    mat_ceramic = make_stylized_bake_mat(
        "Bake_CeramicInsulator",
        (0.84, 0.80, 0.72),
        metallic=0.05,
        roughness=0.28,
        edge_wear_strength=0.12,
        rust_amount=0.14,
        soot_amount=0.20,
    )
    mat_wood = make_stylized_bake_mat(
        "Bake_WoodDeck",
        (0.42, 0.28, 0.16),
        metallic=0.04,
        roughness=0.72,
        style="wood",
        edge_wear_strength=0.12,
        rust_amount=0.20,
        soot_amount=0.28,
    )
    mat_hazard = make_stylized_bake_mat(
        "Bake_HazardYellow",
        (0.88, 0.64, 0.12),
        metallic=0.14,
        roughness=0.52,
        style="hazard",
        edge_wear_strength=0.42,
        edge_wear_color=(0.14, 0.15, 0.17),
        rust_amount=0.24,
        soot_amount=0.32,
    )
    mat_water_blue = make_stylized_bake_mat(
        "Bake_WaterPipeBlue",
        (0.10, 0.46, 0.72),
        metallic=0.18,
        roughness=0.44,
        style="metal",
        edge_wear_strength=0.48,
        edge_wear_color=(0.56, 0.66, 0.74),
        rust_amount=0.16,
        soot_amount=0.24,
    )
    mat_valve_red = make_stylized_bake_mat(
        "Bake_ValveRed",
        (0.74, 0.16, 0.14),
        metallic=0.22,
        roughness=0.46,
        style="metal",
        edge_wear_strength=0.52,
        edge_wear_color=(0.52, 0.54, 0.58),
        rust_amount=0.18,
        soot_amount=0.26,
    )

    # Procedural Industrial Decals ("01" & "CAUTION / HV") baked cleanly into the main atlas
    decal_img_01 = _make_decal_image_01()
    decal_img_hv = _make_decal_image_hv()
    mat_decal_01 = make_decal_bake_mat("Bake_Decal01", decal_img_01)
    mat_decal_hv = make_decal_bake_mat("Bake_DecalHV", decal_img_hv)

    source_bake_mats = [
        mat_white_main,
        mat_white_alt,
        mat_white_warm,
        mat_iron,
        mat_steel,
        mat_cap_grey,
        mat_hv_orange,
        mat_copper,
        mat_ceramic,
        mat_wood,
        mat_hazard,
        mat_water_blue,
        mat_valve_red,
        mat_decal_01,
        mat_decal_hv,
    ]

    # 10% Dynamic Emissive & Terminal Materials (controlled in real-time by Unity CationCannonNode)
    # 3-Tier Gradient Coil Glow: Bright White-Gold Core -> Hot Incandescent Orange -> Deep Crimson Edge!
    mat_coil_core = make_simple_mat("Mat_CoilGlowCore", (1.00, 0.94, 0.74), metallic=0.05, roughness=0.16, emission=(1.00, 0.94, 0.74), emission_strength=4.5)
    mat_coil_mid = make_simple_mat("Mat_CoilGlowMid", (1.00, 0.44, 0.08), metallic=0.08, roughness=0.20, emission=(1.00, 0.44, 0.08), emission_strength=3.2)
    mat_coil_edge = make_simple_mat("Mat_CoilGlowEdge", (0.68, 0.10, 0.04), metallic=0.12, roughness=0.26, emission=(0.68, 0.10, 0.04), emission_strength=2.0)

    # Ice-Blue Muzzle Core, Ion Channel, Front Heat Fins & Side Energy Grilles
    mat_plasma = make_simple_mat("Mat_PlasmaCore", (0.34, 0.88, 1.00), metallic=0.08, roughness=0.16, emission=(0.34, 0.88, 1.00), emission_strength=3.8)
    mat_vent_glow = make_simple_mat("Mat_VentGlow", (0.98, 0.42, 0.12), metallic=0.10, roughness=0.24, emission=(0.98, 0.42, 0.12), emission_strength=2.4)
    mat_heat_fins = make_simple_mat("Mat_HeatFinGlow", (0.20, 0.22, 0.26), metallic=0.86, roughness=0.40)
    mat_side_grille = make_simple_mat("Mat_SideEnergyGrille", (0.14, 0.68, 1.00), metallic=0.12, roughness=0.20, emission=(0.14, 0.72, 1.00), emission_strength=2.6)
    mat_coolant_glass = make_simple_mat("Mat_CoolantGlass", (0.80, 0.92, 0.96), metallic=0.05, roughness=0.08)
    mat_coolant_water = make_simple_mat("Mat_CoolantWater", (0.10, 0.62, 0.90), metallic=0.02, roughness=0.10)
    mat_charge = make_simple_mat("Mat_ChargeBar", (0.30, 0.86, 1.00), metallic=0.08, roughness=0.18, emission=(0.30, 0.86, 1.00), emission_strength=2.6)
    mat_led = make_simple_mat("Mat_StatusLed", (0.30, 0.88, 1.00), metallic=0.08, roughness=0.18, emission=(0.30, 0.88, 1.00), emission_strength=2.8)
    mat_red = make_simple_mat("Mat_RedTerminal", (0.86, 0.18, 0.16), metallic=0.35, roughness=0.48)
    mat_blue = make_simple_mat("Mat_BlueTerminal", (0.16, 0.46, 0.90), metallic=0.35, roughness=0.48)

    mat_remap = {
        "Mat_WhiteArmorMain": mat_white_main,
        "Mat_WhiteArmorAlt": mat_white_alt,
        "Mat_WhiteArmorWarm": mat_white_warm,
        "Mat_TurretArmor": mat_white_main,
        "Mat_CastIron": mat_iron,
        "Mat_RailSteel": mat_steel,
        "Mat_WeatheredSteel": mat_steel,
        "Mat_CapacitorDarkGrey": mat_cap_grey,
        "Mat_HVOrange": mat_hv_orange,
        "Mat_CopperCoil": mat_copper,
        "Mat_CeramicInsulator": mat_ceramic,
        "Mat_HazardYellow": mat_hazard,
        "Mat_PlasmaCore": mat_plasma,
        "Mat_CoilGlowCore": mat_coil_core,
        "Mat_CoilGlowMid": mat_coil_mid,
        "Mat_CoilGlowEdge": mat_coil_edge,
        "Mat_CoilGlow": mat_coil_mid,
        "Mat_VentGlow": mat_vent_glow,
        "Mat_HeatFinGlow": mat_heat_fins,
        "Mat_SideEnergyGrille": mat_side_grille,
        "Mat_CoolantGlass": mat_coolant_glass,
        "Mat_CoolantWater": mat_coolant_water,
        "Mat_WaterPipeBlue": mat_water_blue,
        "Mat_ValveRed": mat_valve_red,
        "Mat_ChargeBar": mat_charge,
        "Mat_StatusLed": mat_led,
        "Mat_RedTerminal": mat_red,
        "Mat_BlueTerminal": mat_blue,
        "Mat_PartIron": mat_iron,
        "Mat_PartSteel": mat_steel,
        "Mat_PartCopper": mat_copper,
        "Mat_PartRed": mat_red,
        "Mat_PartBlue": mat_blue,
    }

    bake_objs = []
    dynamic_objs = []

    # 1. Build 4x6 Heavy Dark-Gunmetal Naval Deck Platform & Exposed 36-Tooth Slewing Ring
    build_base_deck_and_ring(mat_iron, mat_steel, mat_white_alt, mat_wood, mat_hazard, mat_copper, bake_objs)

    # 2. Import Turret Slewing Servo Motors from common_parts/ (electric_motor.blend x2)
    for prefix, mx, rot_z in [("ServoMotorL", -2.26, math.radians(-30.0)), ("ServoMotorR", 2.26, math.radians(210.0))]:
        bake_objs.extend(append_common_part(
            "electric_motor.blend",
            prefix,
            location=(mx, -1.05, 0.62),
            rotation_euler=(0.0, 0.0, rot_z),
            scale=(1.15, 1.15, 1.15),
            material_remap=mat_remap,
            fallback_mat=mat_iron,
            distort=0.35,
            seed=501 if mx < 0 else 502,
            pin_plane="bottom",
        ))

    # 3. Import Front Waterproof Dual-Pole Power Terminal Block (aligned with PowerGridManager: Unity +-0.18, 0.30, +4.44)
    tb_baked, tb_dyn = append_common_part(
        "terminal_power_block.blend",
        "PowerBlock",
        location=(0.0, -4.40, 0.28),
        rotation_euler=(0.0, 0.0, 0.0),
        scale=(1.22, 1.10, 1.15),
        material_remap=mat_remap,
        fallback_mat=mat_iron,
        distort=0.15,
        seed=503,
        pin_plane="back",
        unbaked_mat_names={"Mat_RedTerminal", "Mat_BlueTerminal"},
    )
    bake_objs.extend(tb_baked)
    dynamic_objs.extend(tb_dyn)

    # 4. Import Heavy Naval Turret Housing (turret_housing.blend) at TURRET_PIVOT
    import_subpart_blend("turret_housing.blend", "Turret", TURRET_PIVOT, (0.0, 0.0, 0.0), mat_remap, bake_objs, dynamic_objs)

    # 5. Mount Frameless Twin Pulse Capacitor Banks Down Low on the Elongated Recessed Rear Bustle Tray!
    #    Prefixed with "Turret_CapLeft" / "Turret_CapRight" so Unity automatically slews them with the turret!
    cap_left_loc = TURRET_PIVOT + Vector((-0.64, 2.90, 0.64))
    cap_right_loc = TURRET_PIVOT + Vector((0.64, 2.90, 0.64))
    import_subpart_blend("capacitor_reactor.blend", "Turret_CapLeft", cap_left_loc, (0.0, 0.0, 0.0), mat_remap, bake_objs, dynamic_objs)
    import_subpart_blend("capacitor_reactor.blend", "Turret_CapRight", cap_right_loc, (0.0, 0.0, 0.0), mat_remap, bake_objs, dynamic_objs)

    # 6. Add Crisp Industrial Decals ("01" on Front Turret Cheeks ahead of Side Energy Grilles, "CAUTION / HV" below)
    create_decal_plate(
        "Turret_Decal01_L",
        TURRET_PIVOT + Vector((-1.735, -0.54, 1.14)),
        (0.46, 0.24),
        (math.radians(14.0), 0.0, math.radians(-90.0)),
        mat_decal_01,
        bake_objs,
    )
    create_decal_plate(
        "Turret_Decal01_R",
        TURRET_PIVOT + Vector((1.735, -0.54, 1.14)),
        (0.46, 0.24),
        (math.radians(14.0), 0.0, math.radians(90.0)),
        mat_decal_01,
        bake_objs,
    )
    create_decal_plate(
        "Turret_DecalHV_L",
        TURRET_PIVOT + Vector((-1.815, -0.54, 0.78)),
        (0.42, 0.20),
        (math.radians(14.0), 0.0, math.radians(-90.0)),
        mat_decal_hv,
        bake_objs,
    )
    create_decal_plate(
        "Turret_DecalHV_R",
        TURRET_PIVOT + Vector((1.815, -0.54, 0.78)),
        (0.42, 0.20),
        (math.radians(14.0), 0.0, math.radians(90.0)),
        mat_decal_hv,
        bake_objs,
    )
    create_decal_plate(
        "Base_DecalHV_Front",
        Vector((0.0, -4.18, 0.80)),
        (0.66, 0.32),
        (math.radians(16.0), 0.0, 0.0),
        mat_decal_hv,
        bake_objs,
    )

    # 7. Import Barrel Internal Core (barrel_core.blend: slatted dark-metal cages + 3-tier gradient EM coils + ice-blue rails)
    import_subpart_blend("barrel_core.blend", "BarrelCore", BARREL_PIVOT, (0.0, 0.0, 0.0), mat_remap, bake_objs, dynamic_objs)

    # 8. Import 3x 120-degree Movable White-Industrial Armor Shrouds with Dark Radiator Louvers
    shroud_groups = {}
    for prefix, deg in [("ShroudTop", 0.0), ("ShroudBotLeft", 120.0), ("ShroudBotRight", -120.0)]:
        objs = import_subpart_blend(
            "barrel_armor_shroud.blend",
            prefix,
            BARREL_PIVOT,
            (0.0, math.radians(deg), 0.0),
            mat_remap,
            bake_objs,
            dynamic_objs,
        )
        shroud_groups[prefix] = (deg, objs)

    # 8b. Import Water-Cooling Piping System (Base Intake Port + Turret Sight Columns + Barrel Coolant Lines)
    import_subpart_blend("coolant_base_intake.blend", "Base_Coolant", (0.0, 0.0, 0.0), (0.0, 0.0, 0.0), mat_remap, bake_objs, dynamic_objs)
    import_subpart_blend("coolant_turret_pipes.blend", "Turret_Coolant", TURRET_PIVOT, (0.0, 0.0, 0.0), mat_remap, bake_objs, dynamic_objs)
    import_subpart_blend("coolant_barrel_pipes.blend", "BarrelCore_Coolant", BARREL_PIVOT, (0.0, 0.0, 0.0), mat_remap, bake_objs, dynamic_objs)

    # 9. Multi-Pass Cycles Bake -> 1024x1024 Unified PBR Atlas
    bake_atlas_maps(bake_objs, source_bake_mats)

    # 10. Save Closed-State Master .blend & Export .obj for Unity
    blend_path = os.path.join(OUT_DIR, "cation_cannon.blend")
    obj_path = os.path.join(OUT_DIR, "cation_cannon.obj")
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

    mesh_objs = [o for o in bpy.context.scene.objects if o.type == 'MESH']
    total_tris = sum(sum(max(0, len(p.vertices) - 2) for p in o.data.polygons) for o in mesh_objs)
    print(f"[CationCannon] Exported v2 {obj_path} (parts={len(mesh_objs)}, total triangles={total_tris})")

    # 11. Render Studio Previews (Closed Hero, Rear Counterweight View, and Open-Vents Close-up!)
    for lname, lloc, lrot, energy, lcol in [
        ("KeySun", (6.0, -7.5, 8.0), (math.radians(48), 0.0, math.radians(38)), 3.2, (1.0, 0.96, 0.90)),
        ("FillSun", (-7.0, -4.0, 5.0), (math.radians(55), 0.0, math.radians(-55)), 1.4, (0.76, 0.88, 1.0)),
        ("RimSun", (0.0, 8.0, 6.0), (math.radians(130), 0.0, 0.0), 1.4, (0.95, 0.90, 0.85)),
    ]:
        ldata = bpy.data.lights.new(lname, type='SUN')
        ldata.energy = energy
        ldata.color = lcol
        lobj = bpy.data.objects.new(lname, ldata)
        bpy.context.collection.objects.link(lobj)
        lobj.location = Vector(lloc)
        lobj.rotation_euler = Euler(lrot, 'XYZ')

    render_preview((9.6, -11.5, 5.4), (0.0, -2.2, 2.0), os.path.join(OUT_DIR, "preview_hero.png"))
    render_preview((-7.4, 8.8, 4.6), (0.0, 0.4, 1.7), os.path.join(OUT_DIR, "preview_rear.png"))

    # Temporarily swing the 3 hinged armor vent flaps open (+48 deg around rear hinge) while keeping barrel shrouds closed!
    for prefix, (deg, objs) in shroud_groups.items():
        rad = math.radians(deg)
        hinge_local = Vector((math.sin(rad) * 0.575, -2.60, math.cos(rad) * 0.575))
        hinge_world = BARREL_PIVOT + hinge_local
        rot_axis = Vector((math.cos(rad), 0.0, -math.sin(rad)))
        flap_rot = Matrix.Rotation(math.radians(-48.0), 4, rot_axis)
        pivot_xform = Matrix.Translation(hinge_world) @ flap_rot @ Matrix.Translation(-hinge_world)
        for o in objs:
            if o.name.endswith("VentFlap"):
                o.matrix_world = pivot_xform @ o.matrix_world

    render_preview((4.6, -9.2, 4.0), (0.0, -4.6, 2.35), os.path.join(OUT_DIR, "preview_vents_open.png"))
    print("[CationCannon] Rendered v2 preview_hero.png, preview_rear.png, and preview_vents_open.png")


if __name__ == "__main__":
    build_cation_cannon()
