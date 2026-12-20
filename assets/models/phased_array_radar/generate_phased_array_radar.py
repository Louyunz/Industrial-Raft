import bpy
import bmesh
import math
import os
import sys
import time
from mathutils import Vector, Matrix, Euler

OUT_DIR = os.path.dirname(os.path.abspath(__file__))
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
# Shipborne 4-Face AESA Phased Array Radar Tower (相控阵雷达, 29026)
# Real-World Inspired: Type 346A/B ("Dragon Eye") + AN/SPY-6 AMDR / Aegis Mast
# Footprint: 4x4 Decks (6.0m W x 6.0m D) -> Visual Base 5.80m x 5.80m
# Height:    3 Floors (7.26m) -> Total Visual Height ~7.18m
# Coordinate System (Unity VisualRoot = Identity):
#   Blender (bx, by, bz) -> Unity (-bx, bz, -by)
#   Front (Power Terminal & Service Hatch) = -Y (Blender) -> +Z (Unity)
#   Top Rotating Scanner Pivot: Blender (0.0, 0.0, 6.26) -> Unity (0.0, 6.26, 0.0)
#   Power Terminal Block:       Blender (0.0, -2.90, 0.28) -> Unity (0.0, 0.28, +2.90)
# =============================================================================
SCANNER_PIVOT = Vector((0.0, 0.0, 6.26))
BAKE_RES = 1024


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
    bump_strength=0.20,
    edge_wear_strength=0.62,
    edge_wear_color=(0.56, 0.60, 0.65),
    edge_wear_metallic=None,
    rust_amount=0.26,
    soot_amount=0.32,
):
    """Unified Industrial-Raft naval PBR shader for Cycles 5-pass baking."""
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
    noise_macro.inputs["Scale"].default_value = 2.2 if style != "wood" else 4.8
    noise_macro.inputs["Detail"].default_value = 7.0
    noise_macro.inputs["Roughness"].default_value = 0.64
    nt.links.new(geom.outputs["Position"], noise_macro.inputs["Vector"])

    noise_mid = nt.nodes.new("ShaderNodeTexNoise")
    noise_mid.inputs["Scale"].default_value = 11.5
    noise_mid.inputs["Detail"].default_value = 6.0
    noise_mid.inputs["Roughness"].default_value = 0.66
    nt.links.new(geom.outputs["Position"], noise_mid.inputs["Vector"])

    col_lin = srgb_rgba(color)[:3]

    if style == "hazard":
        add_xy = nt.nodes.new("ShaderNodeMath")
        add_xy.operation = 'ADD'
        nt.links.new(sep_pos.outputs["X"], add_xy.inputs[0])
        nt.links.new(sep_pos.outputs["Y"], add_xy.inputs[1])

        mul_freq = nt.nodes.new("ShaderNodeMath")
        mul_freq.operation = 'MULTIPLY'
        mul_freq.inputs[1].default_value = 3.8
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
    elif style == "radome":
        # Dielectric composite micro-weave for phased array T/R tiles
        vor = nt.nodes.new("ShaderNodeTexVoronoi")
        vor.inputs["Scale"].default_value = 28.0
        vor.inputs["Randomness"].default_value = 0.05
        nt.links.new(geom.outputs["Position"], vor.inputs["Vector"])

        mix_base = nt.nodes.new("ShaderNodeMix")
        mix_base.data_type = 'RGBA'
        mix_base.inputs["A"].default_value = (col_lin[0] * 0.86, col_lin[1] * 0.88, col_lin[2] * 0.90, 1.0)
        mix_base.inputs["B"].default_value = (min(0.92, col_lin[0] * 1.08), min(0.92, col_lin[1] * 1.08), min(0.92, col_lin[2] * 1.08), 1.0)
        nt.links.new(vor.outputs["Distance"], mix_base.inputs["Factor"])
        base_col_socket = mix_base.outputs["Result"]
    else:
        mix_base = nt.nodes.new("ShaderNodeMix")
        mix_base.data_type = 'RGBA'
        lo_mul = 0.89 if style == "white_paint" else 0.82
        hi_mul = 1.04 if style == "white_paint" else 1.14
        mix_base.inputs["A"].default_value = (col_lin[0] * lo_mul, col_lin[1] * lo_mul, col_lin[2] * lo_mul, 1.0)
        mix_base.inputs["B"].default_value = (min(0.92, col_lin[0] * hi_mul), min(0.92, col_lin[1] * hi_mul), min(0.92, col_lin[2] * hi_mul), 1.0)
        nt.links.new(noise_macro.outputs["Fac"], mix_base.inputs["Factor"])
        base_col_socket = mix_base.outputs["Result"]

    ao_node = nt.nodes.new("ShaderNodeAmbientOcclusion")
    ao_node.samples = 8
    ao_node.inputs["Distance"].default_value = 0.56

    ao_pow = nt.nodes.new("ShaderNodeMath")
    ao_pow.name = "OUT_AO"
    ao_pow.operation = 'POWER'
    ao_pow.inputs[1].default_value = 1.40
    nt.links.new(ao_node.outputs["AO"], ao_pow.inputs[0])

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
    rust_fac.inputs[1].default_value = min(1.0, rust_amount * 1.40)
    nt.links.new(rust_noise.outputs["Value"], rust_fac.inputs[0])

    mix_rust = nt.nodes.new("ShaderNodeMix")
    mix_rust.data_type = 'RGBA'
    mix_rust.inputs["B"].default_value = srgb_rgba((0.36, 0.21, 0.11))
    nt.links.new(rust_fac.outputs["Value"], mix_rust.inputs["Factor"])
    nt.links.new(base_col_socket, mix_rust.inputs["A"])

    soot_fac = nt.nodes.new("ShaderNodeMath")
    soot_fac.operation = 'MULTIPLY'
    soot_fac.inputs[1].default_value = soot_amount
    nt.links.new(inv_ao.outputs["Value"], soot_fac.inputs[0])

    mix_soot = nt.nodes.new("ShaderNodeMix")
    mix_soot.data_type = 'RGBA'
    mix_soot.inputs["B"].default_value = srgb_rgba((0.10, 0.11, 0.12))
    nt.links.new(soot_fac.outputs["Value"], mix_soot.inputs["Factor"])
    nt.links.new(mix_rust.outputs["Result"], mix_soot.inputs["A"])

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

    chip_mod = nt.nodes.new("ShaderNodeMapRange")
    chip_mod.inputs["From Min"].default_value = 0.28
    chip_mod.inputs["From Max"].default_value = 0.72
    chip_mod.inputs["To Min"].default_value = 0.35
    chip_mod.inputs["To Max"].default_value = 1.0
    chip_mod.clamp = True
    nt.links.new(noise_mid.outputs["Fac"], chip_mod.inputs["Value"])

    edge_fac = nt.nodes.new("ShaderNodeMath")
    edge_fac.operation = 'MULTIPLY'
    nt.links.new(edge_raw.outputs["Result"], edge_fac.inputs[0])
    nt.links.new(chip_mod.outputs["Result"], edge_fac.inputs[1])

    mix_edge = nt.nodes.new("ShaderNodeMix")
    mix_edge.name = "OUT_ALBEDO"
    mix_edge.data_type = 'RGBA'
    mix_edge.inputs["B"].default_value = srgb_rgba(edge_wear_color)
    nt.links.new(edge_fac.outputs["Value"], mix_edge.inputs["Factor"])
    nt.links.new(mix_soot.outputs["Result"], mix_edge.inputs["A"])
    nt.links.new(mix_edge.outputs["Result"], bsdf.inputs["Base Color"])

    # Metallic
    met_wear_target = edge_wear_metallic if edge_wear_metallic is not None else min(0.95, metallic + 0.16)
    mix_met = nt.nodes.new("ShaderNodeMix")
    mix_met.name = "OUT_METALLIC"
    mix_met.data_type = 'FLOAT'
    mix_met.inputs["A"].default_value = metallic
    mix_met.inputs["B"].default_value = met_wear_target
    nt.links.new(edge_fac.outputs["Value"], mix_met.inputs["Factor"])
    nt.links.new(mix_met.outputs["Result"], bsdf.inputs["Metallic"])

    # Roughness
    rough_var = nt.nodes.new("ShaderNodeMapRange")
    rough_var.inputs["From Min"].default_value = 0.2
    rough_var.inputs["From Max"].default_value = 0.8
    rough_var.inputs["To Min"].default_value = max(0.10, roughness - 0.10)
    rough_var.inputs["To Max"].default_value = min(0.95, roughness + 0.12)
    rough_var.clamp = True
    nt.links.new(noise_macro.outputs["Fac"], rough_var.inputs["Value"])

    mix_rough = nt.nodes.new("ShaderNodeMix")
    mix_rough.name = "OUT_ROUGHNESS"
    mix_rough.data_type = 'FLOAT'
    mix_rough.inputs["B"].default_value = max(0.18, roughness - 0.18)
    nt.links.new(edge_fac.outputs["Value"], mix_rough.inputs["Factor"])
    nt.links.new(rough_var.outputs["Result"], mix_rough.inputs["A"])
    nt.links.new(mix_rough.outputs["Result"], bsdf.inputs["Roughness"])

    # Micro surface bump
    bump = nt.nodes.new("ShaderNodeBump")
    bump.inputs["Strength"].default_value = bump_strength
    bump.inputs["Distance"].default_value = 0.014
    nt.links.new(noise_mid.outputs["Fac"], bump.inputs["Height"])
    nt.links.new(bevel_node.outputs["Normal"], bump.inputs["Normal"])
    nt.links.new(bump.outputs["Normal"], bsdf.inputs["Normal"])

    return mat


def _make_rf_warning_decal_image():
    """Procedural RF RADIATION / AESA warning placard texture."""
    w, h = 256, 128
    img = bpy.data.images.new("Decal_RFWarn", width=w, height=h, alpha=False)
    px = [0.0] * (w * h * 4)

    def set_rect(x0, y0, x1, y1, rgb):
        for yy in range(max(0, y0), min(h, y1)):
            for xx in range(max(0, x0), min(w, x1)):
                idx = (yy * w + xx) * 4
                px[idx] = rgb[0]
                px[idx + 1] = rgb[1]
                px[idx + 2] = rgb[2]
                px[idx + 3] = 1.0

    # Background warm industrial grey-white
    set_rect(0, 0, w, h, (0.80, 0.82, 0.84))
    # Outer dark border
    set_rect(0, 0, w, 8, (0.10, 0.11, 0.13))
    set_rect(0, h - 8, w, h, (0.10, 0.11, 0.13))
    set_rect(0, 0, 8, h, (0.10, 0.11, 0.13))
    set_rect(w - 8, 0, w, h, (0.10, 0.11, 0.13))

    # Top safety yellow warning header band with diagonal hazard ticks
    set_rect(8, h - 42, w - 8, h - 8, (0.90, 0.66, 0.10))
    for yy in range(h - 42, h - 8):
        for xx in range(8, w - 8):
            if ((xx + yy) // 14) % 2 == 0 and (xx < 46 or xx > w - 46):
                idx = (yy * w + xx) * 4
                px[idx], px[idx + 1], px[idx + 2] = 0.09, 0.10, 0.11

    # Naval blue lower telemetry banner
    set_rect(14, 14, w - 14, 78, (0.12, 0.25, 0.40))
    # White RF radar wave arcs on left side of lower banner
    cx, cy = 60, 46
    for yy in range(18, 74):
        for xx in range(20, 102):
            d = math.hypot(xx - cx, yy - cy)
            if abs(d - 8) < 2.2 or (abs(d - 16) < 2.0 and xx > cx - 2) or (abs(d - 24) < 2.0 and xx > cx + 2):
                idx = (yy * w + xx) * 4
                px[idx], px[idx + 1], px[idx + 2] = 0.94, 0.82, 0.22

    # Crisp geometric stencil bars on right side ("SPY-04 / RF")
    set_rect(114, 56, 224, 66, (0.92, 0.94, 0.96))
    set_rect(114, 38, 198, 46, (0.86, 0.64, 0.14))
    set_rect(114, 24, 220, 30, (0.76, 0.82, 0.86))

    img.pixels.foreach_set(px)
    img.pack()
    return img


def make_decal_bake_mat(name, img):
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
    tex.name = "OUT_ALBEDO"
    tex.image = img
    nt.links.new(uv_node.outputs["UV"], tex.inputs["Vector"])
    nt.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])

    val_met = nt.nodes.new("ShaderNodeValue")
    val_met.name = "OUT_METALLIC"
    val_met.outputs[0].default_value = 0.08
    nt.links.new(val_met.outputs[0], bsdf.inputs["Metallic"])

    val_rough = nt.nodes.new("ShaderNodeValue")
    val_rough.name = "OUT_ROUGHNESS"
    val_rough.outputs[0].default_value = 0.56
    nt.links.new(val_rough.outputs[0], bsdf.inputs["Roughness"])

    ao_node = nt.nodes.new("ShaderNodeAmbientOcclusion")
    ao_node.name = "OUT_AO"
    ao_node.samples = 6
    ao_node.inputs["Distance"].default_value = 0.35

    return mat


def create_decal_plate(name, center, size_wh, rot_euler, mat, bake_objs):
    bm = bmesh.new()
    w, h = size_wh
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
    obj = create_part_mesh(name, bm, mat, smooth=False)
    bake_objs.append(obj)
    return obj


def add_octagonal_prism(bm, z_bot, z_top, half_w_bot, half_w_top, chamfer_bot, chamfer_top):
    """Create a clean manifold sloped octagonal prism (stealth naval mast / deckhouse)."""
    def ring_pts(hw, ch, z):
        c = hw - ch
        return [
            (-c, -hw, z),
            (c, -hw, z),
            (hw, -c, z),
            (hw, c, z),
            (c, hw, z),
            (-c, hw, z),
            (-hw, c, z),
            (-hw, -c, z),
        ]

    vb = [bm.verts.new(p) for p in ring_pts(half_w_bot, chamfer_bot, z_bot)]
    vt = [bm.verts.new(p) for p in ring_pts(half_w_top, chamfer_top, z_top)]

    for i in range(8):
        n = (i + 1) % 8
        bm.faces.new((vb[i], vb[n], vt[n], vt[i]))
    bm.faces.new(list(reversed(vb)))
    bm.faces.new(vt)


def add_octagonal_plate(bm, w, h, thick, chamfer, xform):
    """Create an octagonal clipped-corner plate in local XZ (thickness along Y), then transform."""
    hw, hh = w * 0.5, h * 0.5
    ht = thick * 0.5
    cw = min(chamfer, hw * 0.45)
    ch = min(chamfer, hh * 0.45)
    pts = [
        (-hw + cw, -hh),
        (hw - cw, -hh),
        (hw, -hh + ch),
        (hw, hh - ch),
        (hw - cw, hh),
        (-hw + cw, hh),
        (-hw, hh - ch),
        (-hw, -hh + ch),
    ]
    vf = [bm.verts.new(xform @ Vector((px, -ht, pz))) for px, pz in pts]
    vb = [bm.verts.new(xform @ Vector((px, ht, pz))) for px, pz in pts]
    for i in range(8):
        n = (i + 1) % 8
        bm.faces.new((vf[i], vf[n], vb[n], vb[i]))
    bm.faces.new(vf)
    bm.faces.new(list(reversed(vb)))


def add_octagonal_ring_frame(bm, w_out, h_out, cham_out, w_in, h_in, cham_in, thick, xform):
    """Create a true hollow octagonal bezel frame (for AESA phased array radome surround)."""
    ht = thick * 0.5

    def oct_pts(w, h, ch):
        hw, hh = w * 0.5, h * 0.5
        c = min(ch, hw * 0.45, hh * 0.45)
        return [
            (-hw + c, -hh),
            (hw - c, -hh),
            (hw, -hh + c),
            (hw, hh - c),
            (hw - c, hh),
            (-hw + c, hh),
            (-hw, hh - c),
            (-hw, -hh + c),
        ]

    po = oct_pts(w_out, h_out, cham_out)
    pi = oct_pts(w_in, h_in, cham_in)

    of = [bm.verts.new(xform @ Vector((x, -ht, z))) for x, z in po]
    ob = [bm.verts.new(xform @ Vector((x, ht, z))) for x, z in po]
    inf = [bm.verts.new(xform @ Vector((x, -ht, z))) for x, z in pi]
    inb = [bm.verts.new(xform @ Vector((x, ht, z))) for x, z in pi]

    for i in range(8):
        n = (i + 1) % 8
        # Outer rim
        bm.faces.new((of[i], of[n], ob[n], ob[i]))
        # Inner rim
        bm.faces.new((inb[i], inb[n], inf[n], inf[i]))
        # Front bezel face
        bm.faces.new((of[i], inf[i], inf[n], of[n]))
        # Back bezel face
        bm.faces.new((ob[n], inb[n], inb[i], ob[i]))


def build_base_deck_and_chillers(
    mat_iron, mat_steel, mat_white, mat_blue, mat_wood, mat_hazard, mat_copper, mat_water_blue, mat_valve_red, bake_objs
):
    """Build 4x4 (5.80m x 5.80m) heavy armored naval radar deck base, boardwalks, handrails, ladder & liquid chillers."""
    bm_iron = bmesh.new()
    bm_steel = bmesh.new()
    bm_white = bmesh.new()
    bm_blue = bmesh.new()
    bm_wood = bmesh.new()
    bm_haz = bmesh.new()
    bm_cop = bmesh.new()
    bm_pipe = bmesh.new()
    bm_valve = bmesh.new()

    # 1. Stepped Heavy Gunmetal Base Platform (5.80m x 5.80m, Z: 0.00 ~ 0.48m)
    add_box(bm_iron, (0.0, 0.0, 0.14), (5.80, 5.80, 0.28))
    add_box(bm_iron, (0.0, 0.0, 0.38), (5.56, 5.56, 0.20))

    # Corner tie-down anchor gussets & bolts
    for sx in (-1.0, 1.0):
        for sy in (-1.0, 1.0):
            add_box(bm_steel, (sx * 2.74, sy * 2.74, 0.30), (0.34, 0.34, 0.36))
            add_bolt(bm_steel, (sx * 2.74, sy * 2.74, 0.49), radius=0.048, height=0.04)

    # Naval blue side armor skirt strips on all 4 sides
    add_box(bm_blue, (-2.88, 0.0, 0.26), (0.09, 4.90, 0.22))
    add_box(bm_blue, (2.88, 0.0, 0.26), (0.09, 4.90, 0.22))
    add_box(bm_blue, (0.0, 2.88, 0.26), (4.90, 0.09, 0.22))
    add_box(bm_blue, (-1.62, -2.88, 0.26), (1.76, 0.09, 0.22))
    add_box(bm_blue, (1.62, -2.88, 0.26), (1.76, 0.09, 0.22))

    # Front & Rear Safety Hazard Bump Rails
    add_box(bm_haz, (-1.68, -2.84, 0.50), (1.92, 0.14, 0.10))
    add_box(bm_haz, (1.68, -2.84, 0.50), (1.92, 0.14, 0.10))
    add_box(bm_haz, (0.0, 2.84, 0.50), (5.30, 0.14, 0.10))

    # Raft Driftwood Maintenance Boardwalk Planks around perimeter (front, left, right)
    for px in (-2.42, 2.42):
        for k in range(10):
            py = -2.15 + k * 0.48
            add_box(bm_wood, (px, py, 0.505), (0.58, 0.41, 0.055))
    for k in range(8):
        px = -1.78 + k * 0.51
        add_box(bm_wood, (px, -2.38, 0.505), (0.44, 0.62, 0.055))
        add_box(bm_wood, (px, 2.38, 0.505), (0.44, 0.56, 0.055))

    # Deck perimeter safety handrails (Left, Right, Rear, and Front flanks leaving center entry gap)
    rail_z1 = 0.96
    rail_z2 = 1.42
    # Left & Right rails
    for sx in (-2.74, 2.74):
        for py in (-2.68, -1.60, -0.52, 0.56, 1.64, 2.68):
            add_cyl(bm_iron, (sx, py, 0.96), 0.026, 0.026, 0.96, segs=8)
        add_cyl(bm_iron, (sx, 0.0, rail_z1), 0.020, 0.020, 5.40, segs=8, rot_euler=(math.pi * 0.5, 0.0, 0.0))
        add_cyl(bm_iron, (sx, 0.0, rail_z2), 0.024, 0.024, 5.40, segs=8, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    # Rear rail
    for px in (-1.65, -0.55, 0.55, 1.65):
        add_cyl(bm_iron, (px, 2.68, 0.96), 0.026, 0.026, 0.96, segs=8)
    add_cyl(bm_iron, (0.0, 2.68, rail_z1), 0.020, 0.020, 5.48, segs=8, rot_euler=(0.0, math.pi * 0.5, 0.0))
    add_cyl(bm_iron, (0.0, 2.68, rail_z2), 0.024, 0.024, 5.48, segs=8, rot_euler=(0.0, math.pi * 0.5, 0.0))
    # Front flank rails (leave center walkway |x| < 1.05 open)
    for sx in (-1.0, 1.0):
        for px in (sx * 1.15, sx * 1.95):
            add_cyl(bm_iron, (px, -2.68, 0.96), 0.026, 0.026, 0.96, segs=8)
        add_cyl(bm_iron, (sx * 1.94, -2.68, rail_z1), 0.020, 0.020, 1.60, segs=8, rot_euler=(0.0, math.pi * 0.5, 0.0))
        add_cyl(bm_iron, (sx * 1.94, -2.68, rail_z2), 0.024, 0.024, 1.60, segs=8, rot_euler=(0.0, math.pi * 0.5, 0.0))

    # Heavy Copper Feeder Busbars running from Front Power Junction Block (y=-2.86) into Shelter (y=-1.90)
    add_box(bm_iron, (0.0, -2.42, 0.50), (0.64, 0.92, 0.08))
    add_cyl(bm_cop, (-0.11, -2.42, 0.56), 0.036, 0.036, 0.96, segs=10, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    add_cyl(bm_cop, (0.11, -2.42, 0.56), 0.036, 0.036, 0.96, segs=10, rot_euler=(math.pi * 0.5, 0.0, 0.0))

    # 2. Twin External AESA Liquid-Cooling Chiller Units (Left +X & Right -X of Lower Shelter)
    for sx in (-1.0, 1.0):
        cx = sx * 2.18
        cy = 0.25
        # Skid frame
        add_box(bm_iron, (cx, cy, 0.56), (0.76, 1.96, 0.16))
        # Main chiller cabinet
        add_box(bm_white, (cx, cy, 1.14), (0.68, 1.82, 1.02))
        add_box(bm_blue, (cx, cy, 0.72), (0.71, 1.86, 0.20))
        # Outer louvered intake fins
        for lz in range(6):
            add_box(bm_iron, (cx + sx * 0.355, cy, 0.88 + lz * 0.11), (0.05, 1.48, 0.045), rot_euler=(0.0, sx * 0.35, 0.0))
        # Twin top circular exhaust fan shrouds
        for fy in (cy - 0.46, cy + 0.46):
            add_hollow_ring_z(bm_iron, (cx, fy, 1.72), 0.30, 0.24, 0.16, segs=18)
            add_cyl(bm_steel, (cx, fy, 1.70), 0.08, 0.08, 0.10, segs=10)
            # Protective cross-bars
            add_box(bm_steel, (cx, fy, 1.79), (0.52, 0.025, 0.022))
            add_box(bm_steel, (cx, fy, 1.79), (0.025, 0.52, 0.022))
        # Blue coolant header pipes routing cleanly between chiller and shelter wall
        for py_off in (-0.36, 0.36):
            add_cyl(bm_pipe, (cx - sx * 0.24, cy + py_off, 1.56), 0.048, 0.048, 0.38, segs=12, rot_euler=(0.0, math.pi * 0.5, 0.0))
            add_cyl(bm_pipe, (cx - sx * 0.36, cy + py_off, 1.92), 0.048, 0.048, 0.78, segs=12)
            # Red handwheel shutoff valve clearly visible above chiller top-inner edge
            add_cyl(bm_valve, (cx - sx * 0.24, cy + py_off, 1.66), 0.022, 0.022, 0.14, segs=8)
            add_hollow_ring_z(bm_valve, (cx - sx * 0.24, cy + py_off, 1.74), 0.095, 0.068, 0.028, segs=12)

    # 3. Rear-Right Steel Maintenance Access Ladder leading up to Mid-Tier Catwalk (Z: 0.52 ~ 2.66m)
    lx = -1.62
    ly = 2.02
    for rx in (lx - 0.22, lx + 0.22):
        add_cyl(bm_steel, (rx, ly, 1.64), 0.024, 0.024, 2.26, segs=8)
    for rz in range(7):
        add_cyl(bm_steel, (lx, ly, 0.78 + rz * 0.28), 0.016, 0.016, 0.44, segs=8, rot_euler=(0.0, math.pi * 0.5, 0.0))
    # Rear safety hoops
    for hz in (1.58, 2.16):
        add_box(bm_iron, (lx, ly + 0.28, hz), (0.56, 0.03, 0.04))
        add_box(bm_iron, (lx - 0.27, ly + 0.14, hz), (0.03, 0.30, 0.04))
        add_box(bm_iron, (lx + 0.27, ly + 0.14, hz), (0.03, 0.30, 0.04))

    bake_objs.append(create_part_mesh("Base_DeckIron", bm_iron, mat_iron, bevel_width=0.012))
    bake_objs.append(create_part_mesh("Base_DeckSteel", bm_steel, mat_steel, bevel_width=0.008))
    bake_objs.append(create_part_mesh("Base_ChillerWhite", bm_white, mat_white, bevel_width=0.012))
    bake_objs.append(create_part_mesh("Base_DeckNavalBlue", bm_blue, mat_blue, bevel_width=0.010))
    bake_objs.append(create_part_mesh("Base_BoardwalkWood", bm_wood, mat_wood, bevel_width=0.006))
    bake_objs.append(create_part_mesh("Base_HazardRails", bm_haz, mat_hazard, bevel_width=0.008))
    bake_objs.append(create_part_mesh("Base_CopperBus", bm_cop, mat_copper, smooth=True))
    bake_objs.append(create_part_mesh("Base_CoolantPipes", bm_pipe, mat_water_blue, smooth=True))
    bake_objs.append(create_part_mesh("Base_CoolantValves", bm_valve, mat_valve_red, smooth=True))


def build_lower_shelter_and_catwalk(
    mat_white, mat_white_warm, mat_blue, mat_iron, mat_steel, mat_hazard, mat_led, bake_objs, dynamic_objs
):
    """Build lower octagonal transmitter/receiver equipment shelter (Z: 0.48~2.48m) & mid-level catwalk gallery."""
    bm_white = bmesh.new()
    bm_warm = bmesh.new()
    bm_blue = bmesh.new()
    bm_iron = bmesh.new()
    bm_steel = bmesh.new()
    bm_haz = bmesh.new()

    # Main Octagonal Armored Equipment Shelter (Z: 0.48 ~ 2.48m, half-width 1.88 -> 1.80)
    add_octagonal_prism(bm_white, 0.48, 2.48, 1.88, 1.80, 0.58, 0.56)
    # Naval-blue armored lower waist band (Z: 0.50 ~ 1.06m)
    add_octagonal_prism(bm_blue, 0.50, 1.06, 1.91, 1.89, 0.59, 0.58)
    # Upper collar cornice trim (Z: 2.30 ~ 2.48m)
    add_octagonal_prism(bm_iron, 2.30, 2.48, 1.85, 1.85, 0.56, 0.56)

    # Front (-Y) Watertight Armored Maintenance Hatch + Compact Local Breaker/Status Box (NOT a tactical terminal)
    add_box(bm_iron, (-0.42, -1.88, 1.46), (0.86, 0.08, 1.54))
    add_box(bm_warm, (-0.42, -1.91, 1.46), (0.76, 0.07, 1.44))
    # Hatch dog-latch wheel & hinges
    add_cyl(bm_steel, (-0.16, -1.97, 1.46), 0.10, 0.10, 0.04, segs=12, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    for hz in (1.02, 1.90):
        add_box(bm_iron, (-0.82, -1.93, hz), (0.10, 0.09, 0.14))

    # Compact Local Power Breaker & Diagnostic Box (Front-Right +X side of shelter face)
    add_box(bm_iron, (0.62, -1.90, 1.54), (0.56, 0.16, 0.68))
    add_box(bm_blue, (0.62, -1.97, 1.54), (0.48, 0.06, 0.60))
    add_box(bm_haz, (0.62, -1.99, 1.28), (0.44, 0.03, 0.08))
    # Small armored conduit rising from base copper bus to breaker box
    add_cyl(bm_steel, (0.62, -1.90, 0.88), 0.045, 0.045, 0.68, segs=10)

    # Dynamic Local Status LED on the Shelter Breaker Box
    bm_led = bmesh.new()
    add_box(bm_led, (0.76, -2.01, 1.74), (0.10, 0.04, 0.08))
    dynamic_objs.append(create_part_mesh("Radar_LocalStatusLed", bm_led, mat_led))

    # Rear (+Y) Heavy Exhaust Louver Bank & Access Hatch
    add_box(bm_iron, (0.0, 1.88, 1.54), (1.42, 0.10, 0.92))
    for k in range(7):
        add_box(bm_steel, (0.0, 1.93, 1.18 + k * 0.115), (1.30, 0.06, 0.042), rot_euler=(-0.35, 0.0, 0.0))

    # Waveguide Vertical Feeder Trunks on the 4 Diagonal Facets (outside diagonal wall radius ~2.22m!)
    for ang_deg in (45.0, 135.0, 225.0, 315.0):
        rad = math.radians(ang_deg)
        ca, sa = math.cos(rad), math.sin(rad)
        rx, ry = ca * 2.23, sa * 2.23
        add_box(bm_steel, (rx, ry, 1.56), (0.30, 0.18, 1.72), rot_euler=(0.0, 0.0, rad + math.pi * 0.5))
        # Bolted waveguide flanges
        for fz in (0.98, 1.56, 2.14):
            add_box(bm_iron, (rx, ry, fz), (0.36, 0.24, 0.06), rot_euler=(0.0, 0.0, rad + math.pi * 0.5))

    # Mid-Level Octagonal Maintenance Catwalk Gallery (Z = 2.48 ~ 2.56m)
    add_octagonal_prism(bm_iron, 2.46, 2.56, 2.22, 2.22, 0.72, 0.72)

    # Under-catwalk triangular steel support gussets (8 around perimeter)
    for k in range(8):
        ang = math.radians(k * 45.0)
        ca, sa = math.cos(ang), math.sin(ang)
        gx, gy = ca * 1.98, sa * 1.98
        add_box(bm_steel, (gx, gy, 2.32), (0.38, 0.08, 0.28), rot_euler=(0.0, 0.35, ang))

    # Mid-Level Catwalk Safety Handrails (octagonal perimeter, Z: 2.56 ~ 3.38m)
    hw_r = 2.14
    ch_r = 0.68
    c_r = hw_r - ch_r
    rail_corners = [
        (-c_r, -hw_r), (c_r, -hw_r),
        (hw_r, -c_r), (hw_r, c_r),
        (c_r, hw_r), (-c_r, hw_r),
        (-hw_r, c_r), (-hw_r, -c_r),
    ]
    for i in range(8):
        p0 = Vector((rail_corners[i][0], rail_corners[i][1], 0.0))
        p1 = Vector((rail_corners[(i + 1) % 8][0], rail_corners[(i + 1) % 8][1], 0.0))
        # Stanchion posts at corners
        add_cyl(bm_iron, (p0.x, p0.y, 2.96), 0.022, 0.022, 0.84, segs=8)
        # Skip the rear-right ladder entry gap on segment 4-5? Keep rail crisp on all sides except slight gap
        mid = (p0 + p1) * 0.5
        seg = p1 - p0
        seg_len = seg.length
        yaw = math.atan2(seg.y, seg.x)
        # Mid-post on cardinal spans
        if seg_len > 1.8:
            add_cyl(bm_iron, (mid.x, mid.y, 2.96), 0.020, 0.020, 0.84, segs=8)
        for rz in (2.96, 3.36):
            add_box(bm_iron, (mid.x, mid.y, rz), (seg_len, 0.036, 0.036), rot_euler=(0.0, 0.0, yaw))

    bake_objs.append(create_part_mesh("Shelter_HullWhite", bm_white, mat_white, bevel_width=0.014))
    bake_objs.append(create_part_mesh("Shelter_HatchWarm", bm_warm, mat_white_warm, bevel_width=0.008))
    bake_objs.append(create_part_mesh("Shelter_NavalBlue", bm_blue, mat_blue, bevel_width=0.010))
    bake_objs.append(create_part_mesh("Shelter_CatwalkIron", bm_iron, mat_iron, bevel_width=0.008))
    bake_objs.append(create_part_mesh("Shelter_DetailsSteel", bm_steel, mat_steel, bevel_width=0.006))
    bake_objs.append(create_part_mesh("Shelter_HazardTrim", bm_haz, mat_hazard))


def build_aesa_superstructure_and_arrays(
    mat_white, mat_blue, mat_iron, mat_steel, mat_radome, mat_radome_seam, mat_array_glow, bake_objs, dynamic_objs
):
    """
    Build sloped stealth octagonal AESA mast (Z: 2.54 ~ 5.68m) with:
      - 4 authentic octagonal beveled AESA Phased Array Faces (4x4 modular RMA T/R tile grid each!)
      - 4 diagonal secondary X-Band / ESM horizon-search sub-array panels & louver vents
      - Subtle dynamic active phase-lock emission trim strips on each AESA face
    """
    bm_white = bmesh.new()
    bm_blue = bmesh.new()
    bm_iron = bmesh.new()
    bm_steel = bmesh.new()
    bm_radome = bmesh.new()
    bm_seam = bmesh.new()
    bm_glow = bmesh.new()

    # 1. Sloped Stealth Octagonal Mast Core (Z: 2.54 -> 5.66m, tapers cleanly at ~12.5 deg)
    # Bottom half-width 1.76 -> Top half-width 1.08
    z_bot, z_top = 2.54, 5.66
    hw_bot, hw_top = 1.76, 1.08
    ch_bot, ch_top = 0.54, 0.34
    add_octagonal_prism(bm_white, z_bot, z_top, hw_bot, hw_top, ch_bot, ch_top)

    # Naval tactical blue lower apron & upper sensor collar bands around mast
    add_octagonal_prism(bm_blue, 2.54, 2.94, 1.79, 1.70, 0.55, 0.52)
    add_octagonal_prism(bm_blue, 5.26, 5.66, 1.19, 1.11, 0.37, 0.35)

    # Horizontal recessed dark-gunmetal expansion seam rings
    add_octagonal_prism(bm_iron, 5.66, 5.82, 1.14, 1.06, 0.36, 0.33)

    # Slope angle of cardinal faces: atan2(hw_bot - hw_top, z_top - z_bot)
    slope_rad = math.atan2(hw_bot - hw_top, z_top - z_bot)  # ~12.3 deg

    # Helper to compute surface radius at given Z
    def hw_at_z(z):
        t = (z - z_bot) / (z_top - z_bot)
        return hw_bot + (hw_top - hw_bot) * t

    # 2. Four Main Fixed AESA Phased Array Faces (Front -Y, Right -X, Back +Y, Left +X)
    # Mounted flush onto the sloped octagonal mast faces at Z = 4.08m!
    face_z = 4.08
    face_r = hw_at_z(face_z) + 0.055  # slightly proud of sloped hull

    for face_idx in range(4):
        yaw = face_idx * (math.pi * 0.5)
        # Base frame: local -Y points outward from face, local +Z runs upward along sloped face
        # When yaw = 0, face is at (0, -face_r, face_z) facing -Y, tilted upward (+slope_rad around X)
        rot_z = Matrix.Rotation(yaw, 4, 'Z')
        center_local = Vector((0.0, -face_r, face_z))
        center_world = rot_z @ center_local
        face_xform = Matrix.Translation(center_world) @ rot_z @ Matrix.Rotation(-slope_rad, 4, 'X')

        # Heavy Bolted Octagonal RF Bezel Frame (2.02m W x 2.06m H, clipped corners 0.50m — crisp separation from diagonal facets!)
        add_octagonal_ring_frame(
            bm_iron,
            w_out=2.02, h_out=2.06, cham_out=0.50,
            w_in=1.74, h_in=1.78, cham_in=0.42,
            thick=0.16,
            xform=face_xform,
        )
        # Outer naval-blue stepped armor surround collar behind bezel
        add_octagonal_ring_frame(
            bm_blue,
            w_out=2.14, h_out=2.18, cham_out=0.54,
            w_in=1.98, h_in=2.02, cham_in=0.48,
            thick=0.09,
            xform=face_xform @ Matrix.Translation((0.0, 0.045, 0.0)),
        )

        # Recessed Dark Conductive RF Backplane (creates crisp seam lines between modular T/R tiles!)
        add_octagonal_plate(
            bm_seam,
            w=1.78, h=1.82, thick=0.08, chamfer=0.43,
            xform=face_xform @ Matrix.Translation((0.0, 0.03, 0.0)),
        )

        # 4x4 Modular AESA Radar Modular Assembly (RMA) Sub-Array Tiles!
        tile_pitch = 0.410
        tile_w = 0.382
        tile_h = 0.388
        for row in range(4):
            for col in range(4):
                tx = (col - 1.5) * tile_pitch
                tz = (row - 1.5) * tile_pitch
                is_corner = (row in (0, 3)) and (col in (0, 3))
                if is_corner:
                    # Clip outer corner of corner tiles by using a smaller octagonal/chamfered sub-tile shifted slightly inward
                    sx_c = -1.0 if col == 0 else 1.0
                    sz_c = -1.0 if row == 0 else 1.0
                    add_octagonal_plate(
                        bm_radome,
                        w=tile_w * 0.80, h=tile_h * 0.80, thick=0.075, chamfer=0.12,
                        xform=face_xform @ Matrix.Translation((tx - sx_c * 0.045, -0.025, tz - sz_c * 0.045)),
                    )
                else:
                    # Standard RMA modular radome tile with subtle stepped inner patch
                    add_octagonal_plate(
                        bm_radome,
                        w=tile_w, h=tile_h, thick=0.082, chamfer=0.028,
                        xform=face_xform @ Matrix.Translation((tx, -0.028, tz)),
                    )
                    # Subtle micro-raised dielectric center sub-panel
                    add_octagonal_plate(
                        bm_radome,
                        w=tile_w * 0.72, h=tile_h * 0.72, thick=0.022, chamfer=0.018,
                        xform=face_xform @ Matrix.Translation((tx, -0.070, tz)),
                    )

        # Perimeter RF Clamp Latches & Hex Bolts around the Octagonal Bezel (16 bolts per face)
        bolt_pts = [
            (-0.42, -0.95), (0.0, -0.95), (0.42, -0.95),
            (-0.42, 0.95), (0.0, 0.95), (0.42, 0.95),
            (-0.93, -0.44), (-0.93, 0.0), (-0.93, 0.44),
            (0.93, -0.44), (0.93, 0.0), (0.93, 0.44),
            (-0.70, -0.71), (0.70, -0.71), (-0.70, 0.71), (0.70, 0.71),
        ]
        for bx, bz in bolt_pts:
            b_pos = face_xform @ Vector((bx, -0.09, bz))
            b_rot = (face_xform.to_3x3().to_euler('XYZ'))
            # Bolt cylinder along face outward normal (-Y in face space -> rotate +90 deg X)
            bm_tmp = bmesh.new()
            add_bolt(bm_tmp, (0.0, 0.0, 0.0), radius=0.026, height=0.032, rot_euler=(math.pi * 0.5, 0.0, 0.0))
            bmesh.ops.transform(bm_tmp, matrix=face_xform @ Matrix.Translation((bx, -0.09, bz)), verts=bm_tmp.verts)
            for v in bm_tmp.verts:
                pass
            # Copy directly via simple box/cyl transform helper
            bm_tmp.free()
            bmat = face_xform @ Matrix.Translation((bx, -0.088, bz)) @ Matrix.Rotation(math.pi * 0.5, 4, 'X')
            bmesh.ops.create_cone(
                bm_steel, cap_ends=True, cap_tris=False, segments=6,
                radius1=0.028, radius2=0.025, depth=0.036, matrix=bmat,
            )

        # 4 Corner RF Calibration Horns + Subtle Dynamic Active Phase-Lock Emitter Bars
        for cx_s, cz_s in ((-0.56, 0.89), (0.56, 0.89), (-0.56, -0.89), (0.56, -0.89)):
            gmat = face_xform @ Matrix.Translation((cx_s * 0.56, -0.084, cz_s * 0.995)) @ Matrix.Diagonal((0.24, 0.026, 0.032, 1.0))
            bmesh.ops.create_cube(bm_glow, size=1.0, matrix=gmat)

        # Small central phase calibration sensor jewel at dead center of the 4x4 grid intersection
        cmat = face_xform @ Matrix.Translation((0.0, -0.072, 0.0)) @ Matrix.Diagonal((0.06, 0.032, 0.06, 1.0))
        bmesh.ops.create_cube(bm_glow, size=1.0, matrix=cmat)

    # 3. Four Diagonal Corner Facets (45°, 135°, 225°, 315°):
    #    Secondary X-Band / Fire-Control Sub-Arrays + Thermal Exhaust Louvers + ECM Whip Pods
    for diag_idx in range(4):
        yaw = math.radians(45.0 + diag_idx * 90.0)
        rot_z = Matrix.Rotation(yaw, 4, 'Z')
        # Diagonal facet normal distance from origin for octagonal prism with half_w and chamfer:
        # Vertex is (hw - ch, hw) -> distance along 45 deg = (2*hw - ch) / sqrt(2)
        sub_z = 4.66
        t_sub = (sub_z - z_bot) / (z_top - z_bot)
        hw_s = hw_bot + (hw_top - hw_bot) * t_sub
        ch_s = ch_bot + (ch_top - ch_bot) * t_sub
        diag_r = (2.0 * hw_s - ch_s) / math.sqrt(2.0) + 0.045
        diag_slope = math.atan2(((2.0 * hw_bot - ch_bot) - (2.0 * hw_top - ch_top)) / math.sqrt(2.0), z_top - z_bot)

        sub_center = rot_z @ Vector((0.0, -diag_r, sub_z))
        sub_xform = Matrix.Translation(sub_center) @ rot_z @ Matrix.Rotation(-diag_slope, 4, 'X')

        # Secondary X-Band Horizon-Search / Fire-Control Sub-Array Panel (0.38m W x 0.64m H — clean fit on diagonal facet!)
        add_octagonal_ring_frame(
            bm_iron,
            w_out=0.38, h_out=0.64, cham_out=0.055,
            w_in=0.29, h_in=0.54, cham_in=0.04,
            thick=0.10,
            xform=sub_xform,
        )
        add_octagonal_plate(
            bm_radome,
            w=0.31, h=0.56, thick=0.06, chamfer=0.04,
            xform=sub_xform @ Matrix.Translation((0.0, -0.012, 0.0)),
        )
        # Small glowing link status bar below sub-array
        smat = sub_xform @ Matrix.Translation((0.0, -0.054, -0.36)) @ Matrix.Diagonal((0.18, 0.022, 0.026, 1.0))
        bmesh.ops.create_cube(bm_glow, size=1.0, matrix=smat)

        # Lower diagonal thermal exhaust louver grille (at Z = 3.45m)
        louv_z = 3.45
        t_l = (louv_z - z_bot) / (z_top - z_bot)
        hw_l = hw_bot + (hw_top - hw_bot) * t_l
        ch_l = ch_bot + (ch_top - ch_bot) * t_l
        louv_r = (2.0 * hw_l - ch_l) / math.sqrt(2.0) + 0.025
        louv_center = rot_z @ Vector((0.0, -louv_r, louv_z))
        louv_xform = Matrix.Translation(louv_center) @ rot_z @ Matrix.Rotation(-diag_slope, 4, 'X')
        for k in range(5):
            lmat = (
                louv_xform
                @ Matrix.Translation((0.0, -0.02, -0.22 + k * 0.11))
                @ Matrix.Rotation(0.32, 4, 'X')
                @ Matrix.Diagonal((0.46, 0.06, 0.04, 1.0))
            )
            bmesh.ops.create_cube(bm_steel, size=1.0, matrix=lmat)

    bake_objs.append(create_part_mesh("Mast_HullWhite", bm_white, mat_white, bevel_width=0.012))
    bake_objs.append(create_part_mesh("Mast_NavalBlue", bm_blue, mat_blue, bevel_width=0.010))
    bake_objs.append(create_part_mesh("Mast_BezelsIron", bm_iron, mat_iron, bevel_width=0.008))
    bake_objs.append(create_part_mesh("Mast_HardwareSteel", bm_steel, mat_steel, bevel_width=0.005))
    bake_objs.append(create_part_mesh("Mast_AesaRadomeTiles", bm_radome, mat_radome, bevel_width=0.006))
    bake_objs.append(create_part_mesh("Mast_AesaSeamBackplane", bm_seam, mat_radome_seam))
    dynamic_objs.append(create_part_mesh("Radar_ArrayActiveTrim", bm_glow, mat_array_glow))


def build_top_mast_and_rotating_scanner(
    mat_white, mat_blue, mat_iron, mat_steel, mat_hazard, mat_radome, mat_beacon, bake_objs, dynamic_objs
):
    """
    Build integrated mast roof equipment (SATCOM white radome pods, aviation beacon, UHF spire)
    plus the rotating TopScanner_* open-array slotted-waveguide & IFF scanner bar (total height ~7.18m).
    """
    # --- Static Mast Roof Equipment (Z: 5.80 ~ 6.26m) ---
    bm_iron = bmesh.new()
    bm_steel = bmesh.new()
    bm_white = bmesh.new()
    bm_blue = bmesh.new()

    # Central scanner pedestal collar
    add_cyl(bm_iron, (0.0, 0.0, 5.96), 0.56, 0.44, 0.30, segs=18)
    add_hollow_ring_z(bm_steel, (0.0, 0.0, 6.12), 0.46, 0.36, 0.08, segs=18)
    # 8 flange bolts on scanner pedestal ring
    for k in range(8):
        ang = k * (math.pi * 0.25)
        add_bolt(bm_steel, (math.cos(ang) * 0.41, math.sin(ang) * 0.41, 6.17), radius=0.022, height=0.024)

    # Twin White Hemispherical SATCOM / GPS Radome Pods on diagonal outriggers (classic modern warship detail!)
    for sx, sy in ((-0.92, 0.86), (0.92, 0.86)):
        # Outrigger bracket arm
        add_box(bm_iron, (sx * 0.82, sy * 0.82, 5.74), (0.48, 0.14, 0.10), rot_euler=(0.0, 0.0, math.atan2(sy, sx)))
        add_cyl(bm_steel, (sx, sy, 5.84), 0.14, 0.16, 0.16, segs=14)
        # White spherical SATCOM radome dome
        bmesh.ops.create_uvsphere(
            bm_white, u_segments=16, v_segments=10, radius=0.23,
            matrix=Matrix.Translation((sx, sy, 6.06)),
        )
        add_hollow_ring_z(bm_blue, (sx, sy, 5.95), 0.24, 0.20, 0.05, segs=16)

    # Front-Left & Front-Right Compact ESM / Data-Link Stubs + Aviation Warning Beacon Stanchion
    # Aviation Obstacle Warning Beacon (Front-Right at x=-0.88, y=-0.88, z=6.18)
    add_cyl(bm_iron, (-0.88, -0.88, 5.92), 0.05, 0.06, 0.34, segs=10)
    add_cyl(bm_steel, (-0.88, -0.88, 6.10), 0.09, 0.09, 0.05, segs=12)

    # VHF/UHF Data-Link Whip Mast (Front-Left at x=+0.88, y=-0.88, z: 5.82 ~ 6.95m — clears rotating bar at z=6.82!)
    add_cyl(bm_iron, (0.88, -0.88, 5.96), 0.055, 0.045, 0.32, segs=10)
    add_cyl(bm_steel, (0.88, -0.88, 6.32), 0.024, 0.016, 0.44, segs=8)

    # Dynamic Aviation/Status Beacon Dome on Mast Roof
    bm_bcn = bmesh.new()
    bmesh.ops.create_uvsphere(
        bm_bcn, u_segments=14, v_segments=8, radius=0.105,
        matrix=Matrix.Translation((-0.88, -0.88, 6.20)),
    )
    dynamic_objs.append(create_part_mesh("Radar_StatusBeacon", bm_bcn, mat_beacon, smooth=True))

    bake_objs.append(create_part_mesh("TopMast_Iron", bm_iron, mat_iron, bevel_width=0.008))
    bake_objs.append(create_part_mesh("TopMast_Steel", bm_steel, mat_steel, smooth=True))
    bake_objs.append(create_part_mesh("TopMast_SatcomWhite", bm_white, mat_white, smooth=True))
    bake_objs.append(create_part_mesh("TopMast_BlueTrim", bm_blue, mat_blue, smooth=True))

    # --- Rotating Top Auxiliary X-Band Slotted-Waveguide & IFF Scanner (TopScanner_*) ---
    # Built in world coordinates around SCANNER_PIVOT = (0, 0, 6.26); Unity parents to TopScannerPivot & offsets!
    pz = SCANNER_PIVOT.z
    bm_sc_white = bmesh.new()
    bm_sc_blue = bmesh.new()
    bm_sc_iron = bmesh.new()
    bm_sc_steel = bmesh.new()
    bm_sc_haz = bmesh.new()

    # Rotating Gearbox Pedestal Housing (Z: 6.18 ~ 6.66m)
    add_cyl(bm_sc_iron, (0.0, 0.0, pz + 0.14), 0.34, 0.30, 0.36, segs=18)
    add_box(bm_sc_blue, (0.0, 0.0, pz + 0.36), (0.64, 0.40, 0.20))
    # Rear counterweight box
    add_box(bm_sc_iron, (0.0, 0.24, pz + 0.38), (0.44, 0.22, 0.22))

    # Open-Array Slotted-Waveguide Scanner Bar (3.16m span, Z = 6.76m)
    bar_z = pz + 0.52
    add_box(bm_sc_white, (0.0, -0.02, bar_z), (3.08, 0.28, 0.22))
    # Front dielectric radiating slot face (slightly proud)
    add_box(bm_sc_blue, (0.0, -0.155, bar_z), (2.94, 0.04, 0.14))
    # Rear structural spine rib
    add_box(bm_sc_iron, (0.0, 0.13, bar_z), (2.68, 0.08, 0.14))
    # Safety-yellow aerodynamic wingtip fairings
    add_box(bm_sc_haz, (-1.58, -0.02, bar_z), (0.14, 0.32, 0.28))
    add_box(bm_sc_haz, (1.58, -0.02, bar_z), (0.14, 0.32, 0.28))

    # Top IFF Interrogator Dipole Array Rail (Z: 6.88 ~ 7.16m, iconic warship detail!)
    iff_z = bar_z + 0.18
    add_box(bm_sc_steel, (0.0, 0.02, iff_z), (2.36, 0.04, 0.04))
    for k in range(11):
        ix = -1.10 + k * 0.22
        add_cyl(bm_sc_steel, (ix, 0.02, iff_z + 0.06), 0.014, 0.012, 0.16, segs=8)
        # Small cross dipole vane
        add_box(bm_sc_steel, (ix, -0.02, iff_z + 0.12), (0.08, 0.02, 0.02))

    bake_objs.append(create_part_mesh("TopScanner_BarWhite", bm_sc_white, mat_white, bevel_width=0.010))
    bake_objs.append(create_part_mesh("TopScanner_BarBlue", bm_sc_blue, mat_blue, bevel_width=0.006))
    bake_objs.append(create_part_mesh("TopScanner_GearboxIron", bm_sc_iron, mat_iron, bevel_width=0.008))
    bake_objs.append(create_part_mesh("TopScanner_IffSteel", bm_sc_steel, mat_steel, smooth=True))
    bake_objs.append(create_part_mesh("TopScanner_TipsHazard", bm_sc_haz, mat_hazard, bevel_width=0.006))


def bake_atlas_maps(bake_objs, source_mats):
    """Smart-UV pack all structural/mechanical objects into 1024x1024 Cycles 5-pass PBR atlas."""
    t0 = time.time()
    print(f"[PhasedArrayRadar] Smart-UV packing {len(bake_objs)} parts into {BAKE_RES}x{BAKE_RES} atlas...")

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

    print("[PhasedArrayRadar] Baking Pass 1/5: Albedo...")
    scene.cycles.samples = 8
    img_albedo = _bake_emit("OUT_ALBEDO", "Bake_Albedo", is_data=False)
    img_albedo.filepath_raw = os.path.join(OUT_DIR, "phased_array_radar_albedo.png")
    img_albedo.file_format = 'PNG'
    img_albedo.save()

    print("[PhasedArrayRadar] Baking Pass 2/5: Metallic...")
    scene.cycles.samples = 2
    img_met = _bake_emit("OUT_METALLIC", "Bake_Metallic", is_data=True)

    print("[PhasedArrayRadar] Baking Pass 3/5: Roughness...")
    scene.cycles.samples = 2
    img_rough = _bake_emit("OUT_ROUGHNESS", "Bake_Roughness", is_data=True)

    print("[PhasedArrayRadar] Baking Pass 4/5: Ambient Occlusion...")
    scene.cycles.samples = 8
    img_ao = _bake_emit("OUT_AO", "Bake_AO", is_data=True)
    img_ao.filepath_raw = os.path.join(OUT_DIR, "phased_array_radar_ao.png")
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
    img_metgloss = bpy.data.images.new("Bake_MetGloss", width=BAKE_RES, height=BAKE_RES, alpha=True, float_buffer=False)
    img_metgloss.colorspace_settings.name = 'Non-Color'
    img_metgloss.pixels.foreach_set(packed)
    img_metgloss.filepath_raw = os.path.join(OUT_DIR, "phased_array_radar_metgloss.png")
    img_metgloss.file_format = 'PNG'
    img_metgloss.save()

    print("[PhasedArrayRadar] Baking Pass 5/5: Tangent Normal...")
    scene.cycles.samples = 2
    for mat in source_mats:
        nt = mat.node_tree
        out = nt.nodes.get("MatOutput")
        bsdf = nt.nodes.get("MainBSDF")
        if out and bsdf:
            nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
    img_normal = _prepare_target("Bake_Normal", is_data=True)
    bpy.ops.object.bake(type='NORMAL', normal_space='TANGENT')
    img_normal.filepath_raw = os.path.join(OUT_DIR, "phased_array_radar_normal.png")
    img_normal.file_format = 'PNG'
    img_normal.save()

    for o in bake_objs:
        duv = o.data.uv_layers.get("DecalUV")
        if duv is not None:
            o.data.uv_layers.remove(duv)

    baked_mat = bpy.data.materials.new(name="Mat_RadarBaked")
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

    print(f"[PhasedArrayRadar] Cycles 5-pass bake finished in {time.time() - t0:.1f}s")


def render_preview(cam_loc, target_loc, out_path, res=(1120, 820)):
    scene = bpy.context.scene
    scene.render.engine = 'BLENDER_EEVEE'
    scene.render.resolution_x = res[0]
    scene.render.resolution_y = res[1]
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = 'PNG'
    scene.render.filepath = out_path

    if scene.world is None:
        scene.world = bpy.data.worlds.new("RadarPreviewWorld")
    scene.world.use_nodes = True
    bg = next((n for n in scene.world.node_tree.nodes if n.type == 'BACKGROUND'), None)
    if bg:
        bg.inputs[0].default_value = (0.14, 0.21, 0.28, 1.0)
        bg.inputs[1].default_value = 0.85

    cam_data = bpy.data.cameras.new("PreviewCam")
    cam_data.lens = 40.0
    cam_obj = bpy.data.objects.new("PreviewCam", cam_data)
    bpy.context.collection.objects.link(cam_obj)
    cam_obj.location = Vector(cam_loc)
    cam_obj.rotation_euler = (Vector(target_loc) - cam_obj.location).to_track_quat('-Z', 'Y').to_euler()
    scene.camera = cam_obj

    bpy.ops.render.render(write_still=True)
    bpy.data.objects.remove(cam_obj, do_unlink=True)
    bpy.data.cameras.remove(cam_data, do_unlink=True)


def build_phased_array_radar():
    clear_scene()

    # Palette harmonized with Cation Cannon: Matte Industrial Grey-White + Naval Tactical Blue + Gunmetal + Ceramic AESA Radome
    mat_white = make_stylized_bake_mat(
        "Bake_WhiteHull",
        (0.784, 0.816, 0.847),
        metallic=0.05, roughness=0.64, style="white_paint",
        bump_strength=0.16, edge_wear_strength=0.72, edge_wear_color=(0.16, 0.18, 0.21),
        edge_wear_metallic=0.84, rust_amount=0.26, soot_amount=0.34,
    )
    mat_white_warm = make_stylized_bake_mat(
        "Bake_HatchWarm",
        (0.831, 0.824, 0.792),
        metallic=0.04, roughness=0.66, style="white_paint",
        bump_strength=0.16, edge_wear_strength=0.64, edge_wear_color=(0.16, 0.17, 0.19),
        edge_wear_metallic=0.80, rust_amount=0.24, soot_amount=0.30,
    )
    mat_blue = make_stylized_bake_mat(
        "Bake_NavalBlue",
        (0.118, 0.247, 0.400),
        metallic=0.14, roughness=0.52, style="metal",
        bump_strength=0.18, edge_wear_strength=0.62, edge_wear_color=(0.58, 0.65, 0.72),
        edge_wear_metallic=0.80, rust_amount=0.22, soot_amount=0.32,
    )
    mat_iron = make_stylized_bake_mat(
        "Bake_GunmetalIron",
        (0.141, 0.157, 0.188),
        metallic=0.88, roughness=0.46, style="metal",
        bump_strength=0.22, edge_wear_strength=0.52, edge_wear_color=(0.48, 0.52, 0.56),
        rust_amount=0.26, soot_amount=0.38,
    )
    mat_steel = make_stylized_bake_mat(
        "Bake_BareSteel",
        (0.240, 0.266, 0.306),
        metallic=0.90, roughness=0.38, style="metal",
        bump_strength=0.18, edge_wear_strength=0.56, edge_wear_color=(0.60, 0.64, 0.70),
        rust_amount=0.20, soot_amount=0.28,
    )
    # Real-World Ceramic Dielectric AESA Radome Composite (subtle warm slate-tan/grey like AN/SPY-6 & Type 346B!)
    mat_radome = make_stylized_bake_mat(
        "Bake_AesaRadome",
        (0.545, 0.576, 0.604),   # #8B939A Dielectric Ceramic Composite
        metallic=0.06, roughness=0.46, style="radome",
        bump_strength=0.14, edge_wear_strength=0.26, edge_wear_color=(0.40, 0.44, 0.48),
        edge_wear_metallic=0.12, rust_amount=0.08, soot_amount=0.22,
    )
    mat_radome_seam = make_stylized_bake_mat(
        "Bake_AesaSeam",
        (0.110, 0.132, 0.160),
        metallic=0.65, roughness=0.48, style="metal",
        bump_strength=0.12, edge_wear_strength=0.25, rust_amount=0.12, soot_amount=0.30,
    )
    mat_copper = make_stylized_bake_mat(
        "Bake_Copper", (0.76, 0.40, 0.18), metallic=0.92, roughness=0.34, rust_amount=0.16, soot_amount=0.24
    )
    mat_wood = make_stylized_bake_mat(
        "Bake_Wood", (0.42, 0.28, 0.16), metallic=0.04, roughness=0.72, style="wood",
        edge_wear_strength=0.12, rust_amount=0.18, soot_amount=0.26,
    )
    mat_hazard = make_stylized_bake_mat(
        "Bake_Hazard", (0.88, 0.64, 0.12), metallic=0.14, roughness=0.52, style="hazard",
        edge_wear_strength=0.40, edge_wear_color=(0.14, 0.15, 0.17), rust_amount=0.20, soot_amount=0.28,
    )
    mat_water_blue = make_stylized_bake_mat(
        "Bake_CoolantPipe", (0.10, 0.46, 0.72), metallic=0.18, roughness=0.44, style="metal",
        edge_wear_strength=0.44, edge_wear_color=(0.56, 0.66, 0.74), rust_amount=0.14, soot_amount=0.22,
    )
    mat_valve_red = make_stylized_bake_mat(
        "Bake_ValveRed", (0.74, 0.16, 0.14), metallic=0.22, roughness=0.46, style="metal",
        edge_wear_strength=0.48, edge_wear_color=(0.52, 0.54, 0.58), rust_amount=0.16, soot_amount=0.24,
    )

    decal_rf_img = _make_rf_warning_decal_image()
    mat_decal_rf = make_decal_bake_mat("Bake_DecalRF", decal_rf_img)

    source_bake_mats = [
        mat_white, mat_white_warm, mat_blue, mat_iron, mat_steel,
        mat_radome, mat_radome_seam, mat_copper, mat_wood, mat_hazard,
        mat_water_blue, mat_valve_red, mat_decal_rf,
    ]

    # Dynamic Emissive & Terminal Materials (controlled in real-time by Unity PhasedArrayRadarNode)
    mat_array_glow = make_simple_mat("Mat_ArrayActiveTrim", (0.14, 0.88, 0.96), metallic=0.10, roughness=0.18, emission=(0.12, 0.84, 0.96), emission_strength=3.2)
    mat_beacon = make_simple_mat("Mat_RadarBeacon", (0.16, 0.94, 0.76), metallic=0.08, roughness=0.16, emission=(0.14, 0.90, 0.72), emission_strength=3.6)
    mat_led = make_simple_mat("Mat_RadarStatusLed", (0.16, 0.94, 0.76), metallic=0.08, roughness=0.18, emission=(0.14, 0.90, 0.72), emission_strength=3.0)
    mat_red = make_simple_mat("Mat_RedTerminal", (0.86, 0.18, 0.16), metallic=0.35, roughness=0.48)
    mat_blue_term = make_simple_mat("Mat_BlueTerminal", (0.16, 0.46, 0.90), metallic=0.35, roughness=0.48)

    mat_remap = {
        "Mat_PartIron": mat_iron,
        "Mat_PartSteel": mat_steel,
        "Mat_PartCopper": mat_copper,
        "Mat_PartRed": mat_red,
        "Mat_PartBlue": mat_blue_term,
        "Mat_RedTerminal": mat_red,
        "Mat_BlueTerminal": mat_blue_term,
    }

    bake_objs = []
    dynamic_objs = []

    # 1. Base Deck, Boardwalks, Handrails, Ladder & Twin Liquid Chillers
    build_base_deck_and_chillers(
        mat_iron, mat_steel, mat_white, mat_blue, mat_wood, mat_hazard,
        mat_copper, mat_water_blue, mat_valve_red, bake_objs,
    )

    # 2. Front Waterproof Dual-Pole Power Terminal Block (aligned with PowerGridManager: Unity +-0.18, 0.30, +2.94)
    tb_baked, tb_dyn = append_common_part(
        "terminal_power_block.blend",
        "PowerBlock",
        location=(0.0, -2.90, 0.28),
        rotation_euler=(0.0, 0.0, 0.0),
        scale=(1.22, 1.10, 1.15),
        material_remap=mat_remap,
        fallback_mat=mat_iron,
        distort=0.12,
        seed=601,
        pin_plane="back",
        unbaked_mat_names={"Mat_RedTerminal", "Mat_BlueTerminal"},
    )
    bake_objs.extend(tb_baked)
    dynamic_objs.extend(tb_dyn)

    # 3. Lower Octagonal Equipment Shelter & Mid-Level Catwalk Gallery
    build_lower_shelter_and_catwalk(
        mat_white, mat_white_warm, mat_blue, mat_iron, mat_steel, mat_hazard, mat_led, bake_objs, dynamic_objs
    )

    # RF Radiation / AESA Warning Decals on Front & Side Shelter Walls
    create_decal_plate("Shelter_DecalRF_Front", (0.62, -1.875, 2.04), (0.58, 0.28), (0.0, 0.0, 0.0), mat_decal_rf, bake_objs)
    create_decal_plate("Shelter_DecalRF_Left", (1.875, -0.78, 1.96), (0.58, 0.28), (0.0, 0.0, math.radians(90.0)), mat_decal_rf, bake_objs)
    create_decal_plate("Shelter_DecalRF_Right", (-1.875, -0.78, 1.96), (0.58, 0.28), (0.0, 0.0, math.radians(-90.0)), mat_decal_rf, bake_objs)

    # 4. Sloped Octagonal Integrated Mast & 4-Face AESA Phased Array Panels
    build_aesa_superstructure_and_arrays(
        mat_white, mat_blue, mat_iron, mat_steel, mat_radome, mat_radome_seam, mat_array_glow, bake_objs, dynamic_objs
    )

    # 5. Top Mast Roof Pods & Rotating Auxiliary IFF/Navigation Scanner
    build_top_mast_and_rotating_scanner(
        mat_white, mat_blue, mat_iron, mat_steel, mat_hazard, mat_radome, mat_beacon, bake_objs, dynamic_objs
    )

    # 6. Cycles 5-Pass PBR Atlas Bake
    bake_atlas_maps(bake_objs, source_bake_mats)

    # 7. Save .blend & Export triangulated .obj
    blend_path = os.path.join(OUT_DIR, "phased_array_radar.blend")
    obj_path = os.path.join(OUT_DIR, "phased_array_radar.obj")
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
    print(f"[PhasedArrayRadar] Exported {obj_path} (parts={len(mesh_objs)}, total triangles={total_tris})")

    # 8. Studio Previews (Hero 3/4, Rear 3/4, AESA Face Close-up)
    for lname, lloc, lrot, energy, lcol in [
        ("KeySun", (7.0, -8.5, 10.0), (math.radians(48), 0.0, math.radians(38)), 3.2, (1.0, 0.96, 0.90)),
        ("FillSun", (-8.0, -4.5, 6.0), (math.radians(55), 0.0, math.radians(-55)), 1.4, (0.76, 0.88, 1.0)),
        ("RimSun", (0.0, 9.0, 8.0), (math.radians(130), 0.0, 0.0), 1.4, (0.95, 0.90, 0.85)),
    ]:
        ldata = bpy.data.lights.new(lname, type='SUN')
        ldata.energy = energy
        ldata.color = lcol
        lobj = bpy.data.objects.new(lname, ldata)
        bpy.context.collection.objects.link(lobj)
        lobj.location = Vector(lloc)
        lobj.rotation_euler = Euler(lrot, 'XYZ')

    render_preview((8.8, -10.4, 6.2), (0.0, 0.0, 3.4), os.path.join(OUT_DIR, "preview_hero.png"))
    render_preview((-8.2, 9.6, 5.8), (0.0, 0.0, 3.3), os.path.join(OUT_DIR, "preview_rear.png"))
    render_preview((3.2, -5.8, 5.1), (0.0, -1.2, 4.1), os.path.join(OUT_DIR, "preview_aesa_closeup.png"))
    print("[PhasedArrayRadar] Rendered preview_hero.png, preview_rear.png, preview_aesa_closeup.png")


if __name__ == "__main__":
    build_phased_array_radar()
