import bpy
import bmesh
import math
import os
import sys
import time
from mathutils import Vector, Matrix, Euler

OUT_DIR = r"C:\Users\77578\.gemini\antigravity\scratch\Industrial Raft\assets\models\capacitor_bank"
COMMON_PARTS_DIR = r"C:\Users\77578\.gemini\antigravity\scratch\Industrial Raft\assets\models\common_parts"
os.makedirs(OUT_DIR, exist_ok=True)
if COMMON_PARTS_DIR not in sys.path:
    sys.path.insert(0, COMMON_PARTS_DIR)
from parts_lib import append_common_part, write_instrument_manifest

# =============================================================================
# Industrial Raft — Capacitor Bank (IR_Placeable_CapacitorBank, 电容模块)
#   Footprint : X in [-0.46, +0.46] (0.92m W), Y in [-0.39, +0.39] (0.78m D)
#   Height    : Z in [0.00, 0.99m]
#   Coordinate System (VisualRoot = Identity in Unity):
#     Blender (bx, by, bz) -> Unity (-bx, bz, -by)
#     Front = -Y (Blender) -> +Z (Unity)
#     Back  = +Y (Blender) -> -Z (Unity)
#   Wire Terminals (matching PowerEndpoint.cs):
#     Unity Red  (-0.08, 0.16, +0.42) -> Blender Red  (+0.08, -0.42, 0.16)
#     Unity Blue (+0.08, 0.16, +0.42) -> Blender Blue (-0.08, -0.42, 0.16)
# =============================================================================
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
    edge_wear_strength=0.68,
    rust_amount=0.32,
    ao_only_local=False,
):
    """
    Raft-authentic stylized PBR procedural shader with Cycles Contact AO output ('OUT_AO').
    Used both for high-quality EEVEE previews and for baking the 1024x1024 Contact AO map.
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
    noise_macro.inputs["Scale"].default_value = 3.8 if style != "wood" else 6.5
    noise_macro.inputs["Detail"].default_value = 6.0
    noise_macro.inputs["Roughness"].default_value = 0.62
    nt.links.new(geom.outputs["Position"], noise_macro.inputs["Vector"])

    noise_mid = nt.nodes.new("ShaderNodeTexNoise")
    noise_mid.inputs["Scale"].default_value = 12.0
    noise_mid.inputs["Detail"].default_value = 7.0
    noise_mid.inputs["Roughness"].default_value = 0.65
    nt.links.new(geom.outputs["Position"], noise_mid.inputs["Vector"])

    noise_fine = nt.nodes.new("ShaderNodeTexNoise")
    noise_fine.inputs["Scale"].default_value = 32.0
    noise_fine.inputs["Detail"].default_value = 6.0
    noise_fine.inputs["Roughness"].default_value = 0.68
    nt.links.new(geom.outputs["Position"], noise_fine.inputs["Vector"])

    map_drip = nt.nodes.new("ShaderNodeMapping")
    map_drip.inputs["Scale"].default_value = (11.0, 11.0, 2.2)
    nt.links.new(geom.outputs["Position"], map_drip.inputs["Vector"])
    noise_drip = nt.nodes.new("ShaderNodeTexNoise")
    noise_drip.inputs["Scale"].default_value = 1.8
    noise_drip.inputs["Detail"].default_value = 6.0
    noise_drip.inputs["Roughness"].default_value = 0.65
    nt.links.new(map_drip.outputs["Vector"], noise_drip.inputs["Vector"])

    col_lin = (_s2l(color[0]), _s2l(color[1]), _s2l(color[2]))

    if style == "hazard":
        add_xy = nt.nodes.new("ShaderNodeMath")
        add_xy.operation = 'ADD'
        nt.links.new(sep_pos.outputs["X"], add_xy.inputs[0])
        nt.links.new(sep_pos.outputs["Y"], add_xy.inputs[1])

        add_xz = nt.nodes.new("ShaderNodeMath")
        add_xz.operation = 'ADD'
        nt.links.new(add_xy.outputs["Value"], add_xz.inputs[0])
        nt.links.new(sep_pos.outputs["Z"], add_xz.inputs[1])

        mul_freq = nt.nodes.new("ShaderNodeMath")
        mul_freq.operation = 'MULTIPLY'
        mul_freq.inputs[1].default_value = 7.5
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
        mix_base.inputs["A"].default_value = srgb_rgba((0.11, 0.11, 0.12))
        mix_base.inputs["B"].default_value = (*col_lin, 1.0)
        nt.links.new(stripe_mask.outputs["Result"], mix_base.inputs["Factor"])
        base_col_socket = mix_base.outputs["Result"]
    elif style == "wood":
        map_wood = nt.nodes.new("ShaderNodeMapping")
        map_wood.inputs["Scale"].default_value = (14.0, 2.0, 16.0)
        nt.links.new(geom.outputs["Position"], map_wood.inputs["Vector"])
        noise_wood = nt.nodes.new("ShaderNodeTexNoise")
        noise_wood.inputs["Scale"].default_value = 3.6
        noise_wood.inputs["Detail"].default_value = 8.0
        noise_wood.inputs["Distortion"].default_value = 0.65
        nt.links.new(map_wood.outputs["Vector"], noise_wood.inputs["Vector"])

        mix_base = nt.nodes.new("ShaderNodeMix")
        mix_base.data_type = 'RGBA'
        mix_base.inputs["A"].default_value = (col_lin[0] * 0.54, col_lin[1] * 0.50, col_lin[2] * 0.44, 1.0)
        mix_base.inputs["B"].default_value = (min(1.0, col_lin[0] * 1.28), min(1.0, col_lin[1] * 1.22), min(1.0, col_lin[2] * 1.14), 1.0)
        nt.links.new(noise_wood.outputs["Fac"], mix_base.inputs["Factor"])
        base_col_socket = mix_base.outputs["Result"]
    elif style in ("ceramic", "dial"):
        mix_base = nt.nodes.new("ShaderNodeMix")
        mix_base.data_type = 'RGBA'
        mix_base.inputs["A"].default_value = (col_lin[0] * 0.92, col_lin[1] * 0.92, col_lin[2] * 0.90, 1.0)
        mix_base.inputs["B"].default_value = (min(1.0, col_lin[0] * 1.04), min(1.0, col_lin[1] * 1.04), min(1.0, col_lin[2] * 1.04), 1.0)
        nt.links.new(noise_macro.outputs["Fac"], mix_base.inputs["Factor"])
        base_col_socket = mix_base.outputs["Result"]
    else:
        mix_base = nt.nodes.new("ShaderNodeMix")
        mix_base.data_type = 'RGBA'
        mix_base.inputs["A"].default_value = (col_lin[0] * 0.76, col_lin[1] * 0.78, col_lin[2] * 0.80, 1.0)
        mix_base.inputs["B"].default_value = (min(1.0, col_lin[0] * 1.20), min(1.0, col_lin[1] * 1.18), min(1.0, col_lin[2] * 1.16), 1.0)
        nt.links.new(noise_macro.outputs["Fac"], mix_base.inputs["Factor"])
        base_col_socket = mix_base.outputs["Result"]

    # Vertical weathering gradient (0.04m .. 0.94m)
    z_grad = nt.nodes.new("ShaderNodeMapRange")
    z_grad.inputs["From Min"].default_value = 0.04
    z_grad.inputs["From Max"].default_value = 0.94
    z_grad.clamp = True
    nt.links.new(sep_pos.outputs["Z"], z_grad.inputs["Value"])

    inv_z = nt.nodes.new("ShaderNodeMath")
    inv_z.operation = 'SUBTRACT'
    inv_z.inputs[0].default_value = 1.0
    nt.links.new(z_grad.outputs["Result"], inv_z.inputs[1])

    bot_grime = nt.nodes.new("ShaderNodeMath")
    bot_grime.operation = 'MULTIPLY'
    bot_grime.inputs[1].default_value = 0.05 if style in ("ceramic", "dial") else (0.30 if style != "wood" else 0.20)
    nt.links.new(inv_z.outputs["Value"], bot_grime.inputs[0])

    mix_z_dark = nt.nodes.new("ShaderNodeMix")
    mix_z_dark.data_type = 'RGBA'
    mix_z_dark.inputs["B"].default_value = srgb_rgba((0.09, 0.08, 0.07))
    nt.links.new(bot_grime.outputs["Value"], mix_z_dark.inputs["Factor"])
    nt.links.new(base_col_socket, mix_z_dark.inputs["A"])

    # Rust & drip streaks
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

    # Geometric Bevel Edge Wear
    bevel_wear = nt.nodes.new("ShaderNodeBevel")
    bevel_wear.samples = 4
    bevel_wear.inputs["Radius"].default_value = 0.012

    bevel_nrm = nt.nodes.new("ShaderNodeBevel")
    bevel_nrm.samples = 4
    bevel_nrm.inputs["Radius"].default_value = 0.005

    vec_dist = nt.nodes.new("ShaderNodeVectorMath")
    vec_dist.operation = 'DISTANCE'
    nt.links.new(geom.outputs["Normal"], vec_dist.inputs[0])
    nt.links.new(bevel_wear.outputs["Normal"], vec_dist.inputs[1])

    edge_ramp = nt.nodes.new("ShaderNodeMapRange")
    edge_ramp.inputs["From Min"].default_value = 0.08
    edge_ramp.inputs["From Max"].default_value = 0.28
    edge_ramp.clamp = True
    nt.links.new(vec_dist.outputs["Value"], edge_ramp.inputs["Value"])

    edge_mask = nt.nodes.new("ShaderNodeMath")
    edge_mask.operation = 'MULTIPLY'
    edge_mask.inputs[1].default_value = edge_wear_strength
    nt.links.new(edge_ramp.outputs["Result"], edge_mask.inputs[0])

    bare_col = srgb_rgba((0.70, 0.73, 0.77)) if style != "wood" else srgb_rgba((0.68, 0.58, 0.44))
    mix_edge = nt.nodes.new("ShaderNodeMix")
    mix_edge.data_type = 'RGBA'
    mix_edge.inputs["B"].default_value = bare_col
    nt.links.new(edge_mask.outputs["Value"], mix_edge.inputs["Factor"])
    nt.links.new(mix_rust.outputs["Result"], mix_edge.inputs["A"])

    # Contact Ambient Occlusion
    ao_node = nt.nodes.new("ShaderNodeAmbientOcclusion")
    ao_node.samples = 14
    ao_node.only_local = ao_only_local
    ao_node.inputs["Distance"].default_value = 0.28

    ao_contrast = nt.nodes.new("ShaderNodeMapRange")
    ao_contrast.inputs["From Min"].default_value = 0.14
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

    # Metallic & Roughness
    met_rust = nt.nodes.new("ShaderNodeMapRange")
    met_rust.inputs["To Min"].default_value = metallic
    met_rust.inputs["To Max"].default_value = max(0.02, metallic * 0.20)
    met_rust.clamp = True
    nt.links.new(rust_mask.outputs["Value"], met_rust.inputs["Value"])

    final_metallic = nt.nodes.new("ShaderNodeMix")
    final_metallic.name = "OUT_METALLIC"
    final_metallic.data_type = 'FLOAT'
    final_metallic.inputs["B"].default_value = 0.88 if style not in ("wood", "ceramic", "dial", "rubber") else metallic
    nt.links.new(edge_mask.outputs["Value"], final_metallic.inputs["Factor"])
    nt.links.new(met_rust.outputs["Result"], final_metallic.inputs["A"])

    rough_base = nt.nodes.new("ShaderNodeMapRange")
    rough_base.inputs["To Min"].default_value = max(0.14, roughness - 0.06)
    rough_base.inputs["To Max"].default_value = min(0.92, roughness + 0.12)
    nt.links.new(noise_mid.outputs["Fac"], rough_base.inputs["Value"])

    final_roughness = nt.nodes.new("ShaderNodeMix")
    final_roughness.name = "OUT_ROUGHNESS"
    final_roughness.data_type = 'FLOAT'
    final_roughness.inputs["B"].default_value = 0.86
    nt.links.new(rust_mask.outputs["Value"], final_roughness.inputs["Factor"])
    nt.links.new(rough_base.outputs["Result"], final_roughness.inputs["A"])

    # Pure Contact AO + subtle vertical bottom-grime factor -> OUT_AO
    ao_with_z = nt.nodes.new("ShaderNodeMath")
    ao_with_z.operation = 'MULTIPLY'
    nt.links.new(ao_contrast.outputs["Result"], ao_with_z.inputs[0])
    if ao_only_local:
        ao_with_z.inputs[1].default_value = 1.0
    else:
        z_ao_factor = nt.nodes.new("ShaderNodeMapRange")
        z_ao_factor.inputs["From Min"].default_value = 0.03
        z_ao_factor.inputs["From Max"].default_value = 0.85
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

    # Surface normals
    if style in ("dial", "ceramic"):
        nt.links.new(bevel_nrm.outputs["Normal"], bsdf.inputs["Normal"])
    elif style == "wood":
        bump_node = nt.nodes.new("ShaderNodeBump")
        bump_node.inputs["Strength"].default_value = 0.42
        bump_node.inputs["Distance"].default_value = 0.008
        nt.links.new(noise_wood.outputs["Fac"], bump_node.inputs["Height"])
        nt.links.new(bevel_nrm.outputs["Normal"], bump_node.inputs["Normal"])
        nt.links.new(bump_node.outputs["Normal"], bsdf.inputs["Normal"])
    elif style == "machined":
        bump_node = nt.nodes.new("ShaderNodeBump")
        bump_node.inputs["Strength"].default_value = 0.06
        bump_node.inputs["Distance"].default_value = 0.003
        nt.links.new(noise_fine.outputs["Fac"], bump_node.inputs["Height"])
        nt.links.new(bevel_nrm.outputs["Normal"], bump_node.inputs["Normal"])
        nt.links.new(bump_node.outputs["Normal"], bsdf.inputs["Normal"])
    else:
        bump_node = nt.nodes.new("ShaderNodeBump")
        bump_node.inputs["Strength"].default_value = 0.24 if style == "cast_iron" else 0.14
        bump_node.inputs["Distance"].default_value = 0.006
        nt.links.new(noise_fine.outputs["Fac"], bump_node.inputs["Height"])
        nt.links.new(bevel_nrm.outputs["Normal"], bump_node.inputs["Normal"])
        nt.links.new(bump_node.outputs["Normal"], bsdf.inputs["Normal"])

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


def apply_unit_uvs(mesh):
    """Assign clean [0, 1] bounding-box UVs for unbaked dynamic indicators."""
    uv_layer = mesh.uv_layers.active
    if uv_layer is None:
        uv_layer = mesh.uv_layers.new(name="UVMap")
    if not mesh.vertices:
        return
    min_v = Vector((1e9, 1e9, 1e9))
    max_v = Vector((-1e9, -1e9, -1e9))
    for v in mesh.vertices:
        min_v.x = min(min_v.x, v.co.x)
        min_v.y = min(min_v.y, v.co.y)
        min_v.z = min(min_v.z, v.co.z)
        max_v.x = max(max_v.x, v.co.x)
        max_v.y = max(max_v.y, v.co.y)
        max_v.z = max(max_v.z, v.co.z)
    dx = max(max_v.x - min_v.x, 1e-4)
    dy = max(max_v.y - min_v.y, 1e-4)
    dz = max(max_v.z - min_v.z, 1e-4)
    for poly in mesh.polygons:
        n = poly.normal
        ax, ay, az = abs(n.x), abs(n.y), abs(n.z)
        for loop_idx in poly.loop_indices:
            v = mesh.vertices[mesh.loops[loop_idx].vertex_index].co
            if az >= ax and az >= ay:
                uv_layer.data[loop_idx].uv = ((v.x - min_v.x) / dx, (v.y - min_v.y) / dy)
            elif ax >= ay and ax >= az:
                uv_layer.data[loop_idx].uv = ((v.y - min_v.y) / dy, (v.z - min_v.z) / dz)
            else:
                uv_layer.data[loop_idx].uv = ((v.x - min_v.x) / dx, (v.z - min_v.z) / dz)


def create_decal_plate(name, center, width, height, thickness, rot_euler, mat):
    """Riveted warning plaque with exact [0, 1] UV0 (kept OUTSIDE AO packing)."""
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
    # Flip U horizontally because ObjMeshLoader mirrors X when loading into Unity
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


def add_cyl(bm, center, r1, r2, depth, segs=16, rot_euler=(0, 0, 0)):
    mat = Matrix.Translation(Vector(center)) @ Euler(rot_euler, 'XYZ').to_matrix().to_4x4()
    bmesh.ops.create_cone(
        bm, cap_ends=True, cap_tris=False, segments=segs,
        radius1=r1, radius2=r2, depth=depth, matrix=mat,
    )


def add_bolt(bm, center, radius=0.011, height=0.010, rot_euler=(0, 0, 0)):
    add_cyl(bm, center, radius, radius * 0.92, height, segs=6, rot_euler=rot_euler)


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


def add_ceramic_insulator(bm, center_xy, z_base, height=0.072, core_r=0.017, shed_r=0.034, sheds=3, segs=18):
    """Multi-shed glazed porcelain high-voltage insulator column."""
    cx, cy = center_xy
    add_cyl(bm, (cx, cy, z_base + height * 0.5), core_r, core_r * 0.92, height, segs=segs)
    add_cyl(bm, (cx, cy, z_base + 0.006), shed_r * 0.90, core_r * 1.15, 0.012, segs=segs)
    for s in range(sheds):
        t = (s + 0.55) / float(sheds)
        sz = z_base + 0.012 + t * (height - 0.022)
        sr = shed_r * (1.0 - 0.08 * s)
        add_cyl(bm, (cx, cy, sz), sr, sr * 0.72, 0.009, segs=segs)
        add_cyl(bm, (cx, cy, sz - 0.005), core_r * 1.05, sr, 0.005, segs=segs)


def bake_ao_map(bake_objs, source_mats):
    t0 = time.time()
    print(f"[CapacitorBank] Concave-UV packing {len(bake_objs)} structural parts into {BAKE_RES}x{BAKE_RES} AO atlas...")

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
            nt.links.new(src.outputs["Value"], emit.inputs["Color"])
            nt.links.new(emit.outputs["Emission"], out.inputs["Surface"])

    print("[CapacitorBank] Baking Cycles Contact AO Atlas (1024x1024, samples=14)...")
    bpy.ops.object.bake(type='EMIT')

    ao_path = os.path.join(OUT_DIR, "capacitor_bank_ao.png")
    img_ao.filepath_raw = ao_path
    img_ao.file_format = 'PNG'
    img_ao.save()

    # Restore Principled BSDF for EEVEE studio previews (per-material slots preserved!)
    for mat in source_mats:
        nt = mat.node_tree
        out = nt.nodes.get("MatOutput")
        bsdf = nt.nodes.get("MainBSDF")
        if out is not None and bsdf is not None:
            nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])

    print(f"[CapacitorBank] Baked Contact AO in {time.time() - t0:.1f}s -> {ao_path}")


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
        bg.inputs[0].default_value = (0.14, 0.21, 0.28, 1.0)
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


def build_capacitor_bank():
    clear_scene()

    # Structural AO-baked materials (ALL per-material usemtl slots preserved!)
    mat_iron = make_stylized_bake_mat("Mat_CastIron", (0.20, 0.22, 0.25), metallic=0.74, roughness=0.46, style="cast_iron", edge_wear_strength=0.72, rust_amount=0.32)
    mat_steel = make_stylized_bake_mat("Mat_WeatheredSteel", (0.50, 0.54, 0.58), metallic=0.82, roughness=0.36, style="metal", edge_wear_strength=0.70, rust_amount=0.24)
    # Distinct industrial cobalt-indigo hull (sets it apart from BatteryBank's slate-teal hull)
    mat_hull = make_stylized_bake_mat("Mat_CapHull", (0.16, 0.25, 0.44), metallic=0.20, roughness=0.42, style="metal", edge_wear_strength=0.76, rust_amount=0.26)
    # Brushed aluminum-cobalt high-voltage pulse capacitor cylinder cans
    mat_can = make_stylized_bake_mat("Mat_CapCylinder", (0.36, 0.46, 0.58), metallic=0.78, roughness=0.30, style="machined", edge_wear_strength=0.55, rust_amount=0.14)
    mat_dark = make_stylized_bake_mat("Mat_DarkPanel", (0.13, 0.15, 0.19), metallic=0.24, roughness=0.46, style="metal", edge_wear_strength=0.62, rust_amount=0.18)
    mat_wood = make_stylized_bake_mat("Mat_WoodTrim", (0.49, 0.32, 0.19), metallic=0.00, roughness=0.82, style="wood", edge_wear_strength=0.28, rust_amount=0.18)
    mat_hazard = make_stylized_bake_mat("Mat_HazardYellow", (0.86, 0.65, 0.12), metallic=0.08, roughness=0.46, style="hazard", edge_wear_strength=0.60, rust_amount=0.22)
    mat_rubber = make_stylized_bake_mat("Mat_Rubber", (0.11, 0.12, 0.13), metallic=0.00, roughness=0.82, style="rubber", edge_wear_strength=0.10, rust_amount=0.06)
    mat_copper = make_stylized_bake_mat("Mat_CopperCoil", (0.86, 0.48, 0.22), metallic=0.92, roughness=0.24, style="machined", edge_wear_strength=0.35, rust_amount=0.08)
    mat_ceramic = make_stylized_bake_mat("Mat_Ceramic", (0.90, 0.89, 0.85), metallic=0.00, roughness=0.16, style="ceramic", edge_wear_strength=0.06, rust_amount=0.04)
    mat_brass = make_stylized_bake_mat("Mat_Brass", (0.82, 0.64, 0.24), metallic=0.88, roughness=0.26, style="machined", edge_wear_strength=0.35, rust_amount=0.08)
    mat_dial = make_stylized_bake_mat("Mat_InstrumentDial", (0.86, 0.83, 0.74), metallic=0.00, roughness=0.24, style="dial", edge_wear_strength=0.04, rust_amount=0.04)
    mat_inst_red = make_stylized_bake_mat("Mat_InstrumentRed", (0.76, 0.16, 0.13), metallic=0.10, roughness=0.38, style="metal", edge_wear_strength=0.30, rust_amount=0.08, ao_only_local=True)

    source_bake_mats = [
        mat_iron, mat_steel, mat_hull, mat_can, mat_dark, mat_wood, mat_hazard,
        mat_rubber, mat_copper, mat_ceramic, mat_brass, mat_dial, mat_inst_red,
    ]

    # Dynamic & Decal materials (kept OUTSIDE AO UV packing, clean [0,1] UV0!)
    mat_charge_bar = make_simple_mat("Mat_ChargeBar", (0.12, 0.82, 0.98), metallic=0.05, roughness=0.20,
                                     emission=(0.10, 0.80, 0.98), emission_strength=1.25)
    mat_status_led = make_simple_mat("Mat_StatusLed", (0.14, 0.84, 0.98), metallic=0.05, roughness=0.18,
                                     emission=(0.12, 0.82, 0.98), emission_strength=1.35)
    mat_red = make_simple_mat("Mat_RedTerminal", (0.86, 0.18, 0.15), metallic=0.38, roughness=0.38)
    mat_blue = make_simple_mat("Mat_BlueTerminal", (0.16, 0.44, 0.88), metallic=0.38, roughness=0.38)
    mat_warn_hv = make_simple_mat("Mat_WarningHV", (0.86, 0.68, 0.14), metallic=0.18, roughness=0.52)

    bake_objs = []
    instrument_rigs = []
    unbaked_mat_names = {"Mat_StatusLed"}
    part_mat_remap = {
        "Mat_PartIron": mat_iron,
        "Mat_PartSteel": mat_steel,
        "Mat_PartBrass": mat_brass,
        "Mat_PartDial": mat_dial,
        "Mat_PartRed": mat_inst_red,
        "Mat_PartDark": mat_dark,
        "Mat_StatusLed": mat_status_led,
    }

    # =========================================================================
    # 1. Anti-Vibration Rubber Pads & Heavy Riveted Cast-Iron Skid Base
    #    Footprint: X in [-0.46, +0.46], Y in [-0.39, +0.39], Z: 0.00 .. 0.115
    # =========================================================================
    bm_rub = bmesh.new()
    for sx in (-0.37, 0.37):
        for sy in (-0.30, 0.30):
            add_box(bm_rub, (sx, sy, 0.015), (0.16, 0.16, 0.030))
    # Rubber bulkhead grommets where HV copper feeders descend into lower rectifier chassis
    for gx in (-0.24, 0.24):
        add_cyl(bm_rub, (gx, -0.275, 0.518), 0.025, 0.021, 0.018, segs=14)
    # Rubber seal gasket around front charge meter bezel
    add_box(bm_rub, (-0.10, -0.342, 0.370), (0.375, 0.010, 0.235))
    bake_objs.append(create_mesh_obj("Cap_RubberPadsAndSeals", bm_rub, mat_rubber, smooth=False, bevel_width=0.003))

    bm_skid = bmesh.new()
    add_box(bm_skid, (0.0, 0.0, 0.068), (0.90, 0.76, 0.076))
    add_box(bm_skid, (0.0, 0.0, 0.042), (0.92, 0.78, 0.024))
    add_box(bm_skid, (0.0, 0.0, 0.112), (0.84, 0.70, 0.018))
    for sx in (-0.415, 0.415):
        for sy in (-0.345, 0.345):
            add_box(bm_skid, (sx, sy, 0.114), (0.088, 0.088, 0.022))
            add_bolt(bm_skid, (sx, sy, 0.130), radius=0.013, height=0.012)
    for bx in (-0.32, -0.16, 0.16, 0.32):
        add_bolt(bm_skid, (bx, -0.386, 0.072), radius=0.009, height=0.009, rot_euler=(math.pi * 0.5, 0.0, 0.0))
        add_bolt(bm_skid, (bx,  0.386, 0.072), radius=0.009, height=0.009, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    for by in (-0.22, 0.0, 0.22):
        add_bolt(bm_skid, (-0.456, by, 0.072), radius=0.009, height=0.009, rot_euler=(0.0, math.pi * 0.5, 0.0))
        add_bolt(bm_skid, ( 0.456, by, 0.072), radius=0.009, height=0.009, rot_euler=(0.0, math.pi * 0.5, 0.0))
    bake_objs.append(create_mesh_obj("Cap_SkidBase", bm_skid, mat_iron, smooth=False, bevel_width=0.005))

    # Diagonal hazard yellow bottom trim
    bm_haz = bmesh.new()
    add_box(bm_haz, (-0.275, -0.384, 0.072), (0.25, 0.012, 0.044))
    add_box(bm_haz, ( 0.275, -0.384, 0.072), (0.25, 0.012, 0.044))
    add_box(bm_haz, ( 0.0,    0.384, 0.072), (0.72, 0.012, 0.044))
    add_box(bm_haz, (-0.454,  0.0,   0.072), (0.012, 0.58, 0.044))
    add_box(bm_haz, ( 0.454,  0.0,   0.072), (0.012, 0.58, 0.044))
    bake_objs.append(create_mesh_obj("Cap_HazardTrim", bm_haz, mat_hazard, smooth=False, bevel_width=0.002))

    # =========================================================================
    # 2. Lower Cobalt-Indigo Rectifier & Switching Pedestal Chassis
    #    Body: X in [-0.39, +0.39] (0.78m), Y in [-0.33, +0.33] (0.66m), Z: 0.12 .. 0.51
    # =========================================================================
    bm_hull = bmesh.new()
    add_box(bm_hull, (0.0, 0.0, 0.315), (0.78, 0.66, 0.39))
    # Upper overhanging deck lip / capacitor mounting plinth (Z: 0.495 .. 0.520)
    add_box(bm_hull, (0.0, 0.0, 0.506), (0.81, 0.69, 0.028))
    # Side cooling radiator fins on -X and +X faces (6 crisp vertical fins per side)
    for sx in (-0.402, 0.402):
        for i in range(6):
            fy = -0.175 + i * 0.070
            add_box(bm_hull, (sx, fy, 0.355), (0.026, 0.018, 0.23))
        add_box(bm_hull, (sx, 0.0, 0.470), (0.022, 0.42, 0.020))
        add_box(bm_hull, (sx, 0.0, 0.240), (0.022, 0.42, 0.020))
    # Rear bolted high-voltage inspection cover plate (+Y face)
    add_box(bm_hull, (0.0, 0.340, 0.320), (0.54, 0.024, 0.28))
    # Front horizontal reinforced mid-seam band
    add_box(bm_hull, (0.0, -0.334, 0.238), (0.76, 0.012, 0.018))
    bake_objs.append(create_mesh_obj("Cap_MainHull", bm_hull, mat_hull, smooth=False, bevel_width=0.006))

    # Driftwood nautical bumper slats along lower sides & rear
    bm_wood = bmesh.new()
    for sx in (-0.408, 0.408):
        add_box(bm_wood, (sx, 0.0, 0.175), (0.032, 0.54, 0.062))
        add_box(bm_wood, (sx, 0.0, 0.134), (0.028, 0.52, 0.022))
    add_box(bm_wood, (0.0, 0.352, 0.150), (0.64, 0.030, 0.052))
    bake_objs.append(create_mesh_obj("Cap_WoodBumpers", bm_wood, mat_wood, smooth=False, bevel_width=0.004))

    # =========================================================================
    # 3. 2x3 Array of 6 Tall Cylindrical High-Voltage Pulse Capacitor Cans
    #    Centered on the Z = 0.520 upper deck, rising to Z = 0.805
    # =========================================================================
    can_xs = (-0.24, 0.00, 0.24)
    can_ys = (-0.135, 0.135)
    can_coords = [(cx, cy) for cy in can_ys for cx in can_xs]

    bm_cans = bmesh.new()
    for cx, cy in can_coords:
        # Main brushed aluminum-cobalt pulse capacitor cylinder (Z: 0.524 .. 0.802)
        add_cyl(bm_cans, (cx, cy, 0.663), 0.086, 0.086, 0.278, segs=24)
        # Stepped base mounting collar ring
        add_cyl(bm_cans, (cx, cy, 0.530), 0.095, 0.092, 0.018, segs=24)
        # Three circumferential pressure/cooling bead rings
        for rz in (0.590, 0.663, 0.736):
            add_cyl(bm_cans, (cx, cy, rz), 0.091, 0.091, 0.012, segs=24)
        # Rolled upper crimp rim lid
        add_cyl(bm_cans, (cx, cy, 0.798), 0.092, 0.089, 0.016, segs=24)
    bake_objs.append(create_mesh_obj("Cap_CapacitorCans", bm_cans, mat_can, smooth=True))

    # =========================================================================
    # 4. Open Tubular Steel HV Protective Rack, Clamping Straps & Rear Louvers
    # =========================================================================
    bm_cage = bmesh.new()
    post_r = 0.019
    cx_p, cy_p = 0.422, 0.348
    z_bot, z_top = 0.115, 0.925

    # 4 tall vertical corner roll-cage posts + base collars + top corner knuckles
    for sx in (-cx_p, cx_p):
        for sy in (-cy_p, cy_p):
            add_pipe_segment(bm_cage, (sx, sy, z_bot), (sx, sy, z_top), post_r, segs=12)
            add_cyl(bm_cage, (sx, sy, z_bot + 0.016), post_r * 1.45, post_r * 1.35, 0.026, segs=12)
            add_cyl(bm_cage, (sx, sy, z_top), post_r * 1.15, post_r * 1.15, post_r * 2.0, segs=12)

    # Left & right longitudinal top rails, mid-height capacitor guard rails, and diagonal gussets
    for sx in (-cx_p, cx_p):
        add_pipe_segment(bm_cage, (sx, -cy_p, z_top), (sx, cy_p, z_top), post_r, segs=12)
        add_pipe_segment(bm_cage, (sx, -cy_p, 0.680), (sx, cy_p, 0.680), post_r * 0.75, segs=10)
        add_pipe_segment(bm_cage, (sx, -cy_p, z_top - 0.14), (sx, -cy_p + 0.14, z_top), post_r * 0.70, segs=10)
        add_pipe_segment(bm_cage, (sx,  cy_p, z_top - 0.14), (sx,  cy_p - 0.14, z_top), post_r * 0.70, segs=10)
        # Lower side bumper guard rail straddling wood slats
        add_pipe_segment(bm_cage, (sx, -cy_p, 0.175), (sx, cy_p, 0.175), post_r * 0.68, segs=10)

    # Rear top & mid horizontal protective bars (+Y)
    add_pipe_segment(bm_cage, (-cx_p, cy_p, z_top), (cx_p, cy_p, z_top), post_r, segs=12)
    add_pipe_segment(bm_cage, (-cx_p, cy_p, 0.680), (cx_p, cy_p, 0.680), post_r * 0.75, segs=10)

    # Front upper bridge bar dipping slightly at center to hold the top caged status beacon cleanly
    add_pipe_segment(bm_cage, (-cx_p, -cy_p, z_top), (-0.12, -cy_p, 0.855), post_r * 0.90, segs=12)
    add_pipe_segment(bm_cage, ( cx_p, -cy_p, z_top), ( 0.12, -cy_p, 0.855), post_r * 0.90, segs=12)
    add_pipe_segment(bm_cage, (-0.12, -cy_p, 0.855), ( 0.12, -cy_p, 0.855), post_r * 0.90, segs=12)
    # Bolted steel beacon mounting shelf welded at front-top center (Y = -0.320, Z = 0.855)
    add_box(bm_cage, (0.0, -0.320, 0.855), (0.14, 0.12, 0.018))

    # Central horizontal steel retaining frame clamping the 6 capacitor cans at mid-height (Z = 0.663)
    for cy_bar in (-0.232, 0.0, 0.232):
        add_box(bm_cage, (0.0, cy_bar, 0.663), (0.76, 0.016, 0.028))
    for cx_end in (-0.375, 0.375):
        add_box(bm_cage, (cx_end, 0.0, 0.663), (0.018, 0.48, 0.028))

    # Steel strap brackets clamping driftwood bumper slats
    for sx in (-0.422, 0.422):
        for sy in (-0.18, 0.18):
            add_box(bm_cage, (sx, sy, 0.175), (0.012, 0.036, 0.076))
            add_bolt(bm_cage, (sx + (-0.010 if sx < 0 else 0.010), sy, 0.194), radius=0.007, height=0.008, rot_euler=(0.0, math.pi * 0.5, 0.0))
            add_bolt(bm_cage, (sx + (-0.010 if sx < 0 else 0.010), sy, 0.156), radius=0.007, height=0.008, rot_euler=(0.0, math.pi * 0.5, 0.0))

    # Rear inspection hatch hinges, latch, bolts & louvers (+Y)
    for hz in (0.24, 0.40):
        add_cyl(bm_cage, (-0.275, 0.354, hz), 0.012, 0.012, 0.050, segs=10)
        add_box(bm_cage, (-0.245, 0.354, hz), (0.055, 0.012, 0.024))
    add_box(bm_cage, (0.22, 0.358, 0.320), (0.036, 0.016, 0.078))
    add_pipe_segment(bm_cage, (0.22, 0.376, 0.292), (0.22, 0.376, 0.348), 0.008, segs=8)
    for bx in (-0.23, -0.08, 0.08, 0.23):
        add_bolt(bm_cage, (bx, 0.355, 0.440), radius=0.008, height=0.008, rot_euler=(math.pi * 0.5, 0.0, 0.0))
        add_bolt(bm_cage, (bx, 0.355, 0.200), radius=0.008, height=0.008, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    for lv in range(4):
        lz = 0.255 + lv * 0.042
        add_box(bm_cage, (-0.02, 0.356, lz), (0.32, 0.014, 0.015), rot_euler=(math.radians(22.0), 0.0, 0.0))
    bake_objs.append(create_mesh_obj("Cap_RollCageAndHardware", bm_cage, mat_steel, smooth=False, bevel_width=0.003))

    # =========================================================================
    # 5. Recessed Deck Plate, Front Charge-Meter Bezel Housing & Rear Louver Cavity
    # =========================================================================
    bm_dark = bmesh.new()
    # Recessed dark steel plinth floor under the 6 capacitor cans
    add_box(bm_dark, (0.0, 0.0, 0.522), (0.72, 0.54, 0.012))

    # Front Charge-Meter Recessed Bezel Housing (X = -0.10, Z = 0.370, cleanly above junction box!)
    mx, my, mz = -0.10, -0.344, 0.370
    add_box(bm_dark, (mx, my, mz), (0.36, 0.018, 0.224))
    # Protective hood walls (top/bottom/left/right)
    add_box(bm_dark, (mx, my - 0.014, mz + 0.104), (0.36, 0.028, 0.018))
    add_box(bm_dark, (mx, my - 0.012, mz - 0.104), (0.36, 0.024, 0.018))
    add_box(bm_dark, (mx - 0.171, my - 0.012, mz), (0.018, 0.024, 0.200))
    add_box(bm_dark, (mx + 0.171, my - 0.012, mz), (0.018, 0.024, 0.200))
    # 4 horizontal divider slats separating the 5 glowing cyan charge bars
    for d in range(4):
        dz = 0.310 + d * 0.040
        add_box(bm_dark, (mx, my - 0.010, dz), (0.325, 0.018, 0.008))
    for bx in (mx - 0.165, mx + 0.165):
        for bz in (mz - 0.098, mz + 0.098):
            add_bolt(bm_dark, (bx, my - 0.028, bz), radius=0.0065, height=0.007, rot_euler=(math.pi * 0.5, 0.0, 0.0))

    # Rear louver recessed dark cavity
    add_box(bm_dark, (-0.02, 0.348, 0.320), (0.34, 0.010, 0.18))
    bake_objs.append(create_mesh_obj("Cap_DeckAndBezel", bm_dark, mat_dark, smooth=False, bevel_width=0.003))

    # =========================================================================
    # 6. Six Multi-Shed White Porcelain HV Insulators, Copper Busbars & Brass Hardware
    # =========================================================================
    bm_cer = bmesh.new()
    for cx, cy in can_coords:
        add_ceramic_insulator(bm_cer, (cx, cy), z_base=0.804, height=0.072, core_r=0.016, shed_r=0.034, sheds=3, segs=18)
    bake_objs.append(create_mesh_obj("Cap_CeramicInsulators", bm_cer, mat_ceramic, smooth=True))

    bm_cop = bmesh.new()
    # Two heavy flat gleaming copper collector busbars linking all 3 cans along front & rear rows
    for cy in can_ys:
        add_box(bm_cop, (0.0, cy, 0.884), (0.55, 0.032, 0.012))
    # Central copper shunt / equalization bridge linking front & rear busbars
    add_box(bm_cop, (0.0, 0.0, 0.874), (0.028, 0.28, 0.010))
    # Twin heavy curved copper HV feeder rods descending from outer front insulators into chassis grommets
    for bx in (-0.24, 0.24):
        add_pipe_segment(bm_cop, (bx, -0.135, 0.882), (bx, -0.235, 0.855), 0.011, segs=12)
        add_pipe_segment(bm_cop, (bx, -0.235, 0.855), (bx, -0.275, 0.800), 0.011, segs=12)
        add_pipe_segment(bm_cop, (bx, -0.275, 0.800), (bx, -0.275, 0.520), 0.011, segs=12)
    bake_objs.append(create_mesh_obj("Cap_CopperBusbars", bm_cop, mat_copper, smooth=False, bevel_width=0.002))

    bm_brass = bmesh.new()
    # Brass threaded studs, hex terminal nuts & washers atop all 6 porcelain insulators
    for cx, cy in can_coords:
        add_cyl(bm_brass, (cx, cy, 0.892), 0.014, 0.014, 0.018, segs=12)
        add_cyl(bm_brass, (cx, cy, 0.897), 0.016, 0.015, 0.012, segs=6)  # hex nut
        add_cyl(bm_brass, (cx, cy, 0.876), 0.020, 0.020, 0.005, segs=16)  # washer
    # Brass central shunt bolts
    for cy in can_ys:
        add_bolt(bm_brass, (0.0, cy, 0.896), radius=0.009, height=0.009)
    # Brass pressure-relief caps on the top rim of each capacitor can
    for cx, cy in can_coords:
        add_cyl(bm_brass, (cx + 0.052, cy, 0.808), 0.011, 0.010, 0.010, segs=12)
    # Brass cable glands & locknuts on front waterproof junction box
    for tx in (-0.08, 0.08):
        add_cyl(bm_brass, (tx, -0.398, 0.16), 0.024, 0.022, 0.016, segs=6, rot_euler=(math.pi * 0.5, 0.0, 0.0))
        add_cyl(bm_brass, (tx, -0.368, 0.102), 0.014, 0.014, 0.014, segs=6)
    # 4 corner brass rivets pinning the Cap_Decal_HV plaque
    for dx in (-0.060, 0.060):
        for dz in (-0.036, 0.036):
            add_bolt(bm_brass, (0.245 + dx, -0.346, 0.285 + dz), radius=0.0045, height=0.005, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    bake_objs.append(create_mesh_obj("Cap_BrassHardware", bm_brass, mat_brass, smooth=False, bevel_width=0.0012))

    # =========================================================================
    # 7. Front Waterproof Junction Box & Exact Wire Terminals
    #      Blender Red  = (+0.08, -0.42, 0.16) -> Unity (-0.08, 0.16, +0.42)
    #      Blender Blue = (-0.08, -0.42, 0.16) -> Unity (+0.08, 0.16, +0.42)
    # =========================================================================
    bm_jbox = bmesh.new()
    add_box(bm_jbox, (0.0, -0.362, 0.16), (0.28, 0.068, 0.128))
    add_box(bm_jbox, (0.0, -0.398, 0.16), (0.24, 0.012, 0.102))
    for tx in (-0.08, 0.08):
        add_cyl(bm_jbox, (tx, -0.402, 0.16), 0.029, 0.026, 0.020, segs=16, rot_euler=(math.pi * 0.5, 0.0, 0.0))
        add_pipe_segment(bm_jbox, (tx, -0.368, 0.096), (tx, -0.368, 0.065), 0.010, segs=10)
    for cx in (-0.106, 0.106):
        for cz in (0.118, 0.202):
            add_bolt(bm_jbox, (cx, -0.408, cz), radius=0.0065, height=0.007, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    bake_objs.append(create_mesh_obj("Cap_JunctionBox", bm_jbox, mat_iron, smooth=False, bevel_width=0.004))

    # Dynamic Red (+X) & Blue (-X) insulated wire terminal posts (OUTSIDE AO packing!)
    bm_red = bmesh.new()
    add_cyl(bm_red, (0.08, -0.420, 0.16), 0.017, 0.015, 0.044, segs=16, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    create_mesh_obj("Cap_RedTerminal", bm_red, mat_red, smooth=True, unit_uv=True)

    bm_blue = bmesh.new()
    add_cyl(bm_blue, (-0.08, -0.420, 0.16), 0.017, 0.015, 0.044, segs=16, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    create_mesh_obj("Cap_BlueTerminal", bm_blue, mat_blue, smooth=True, unit_uv=True)

    # =========================================================================
    # 8. Reusable Instruments: Caged Top Status Beacon
    # =========================================================================
    # Top Caged Status Beacon resting on front-top steel shelf (Z = 0.864 -> top at ~0.99m!)
    beacon_baked, beacon_dyn = append_common_part(
        "beacon_warning_light.blend",
        "Cap_Beacon",
        location=(0.0, -0.320, 0.864),
        rotation_euler=(0.0, 0.0, 0.0),
        scale=(0.64, 0.64, 0.64),
        material_remap=part_mat_remap,
        fallback_mat=mat_iron,
        distort=0.25,
        seed=402,
        pin_plane="bottom",
        unbaked_mat_names=unbaked_mat_names,
    )
    bake_objs.extend(beacon_baked)
    for dobj in beacon_dyn:
        if dobj.name.endswith("Beacon_Lens"):
            dobj.name = "Cap_StatusLed"
            apply_unit_uvs(dobj.data)

    # =========================================================================
    # 9. Dynamic 5-Segment Horizontal Charge Bars & Riveted HV Decal Plaque
    #    (All kept OUTSIDE AO UV packing with clean [0, 1] UV0!)
    # =========================================================================
    for i in range(5):
        bm_bar = bmesh.new()
        bz = 0.290 + i * 0.040  # Z: 0.290, 0.330, 0.370, 0.410, 0.450
        add_box(bm_bar, (mx, my - 0.011, bz), (0.312, 0.014, 0.025))
        create_mesh_obj(f"Cap_ChargeBar_{i}", bm_bar, mat_charge_bar, smooth=False, bevel_width=0.002, unit_uv=True)

    # Riveted High-Voltage Warning Plaque on front-right panel
    create_decal_plate(
        "Cap_Decal_HV",
        center=(0.245, -0.338, 0.365),
        width=0.144,
        height=0.092,
        thickness=0.010,
        rot_euler=(0.0, math.radians(-1.8), 0.0),
        mat=mat_warn_hv,
    )

    # =========================================================================
    # 10. Cycles Contact AO Bake -> Save .blend -> Export .obj -> Studio Previews
    # =========================================================================
    bake_ao_map(bake_objs, source_bake_mats)

    blend_path = os.path.join(OUT_DIR, "capacitor_bank.blend")
    obj_path = os.path.join(OUT_DIR, "capacitor_bank.obj")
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
    print(f"[CapacitorBank] Exported {obj_path} (parts={len(mesh_objs)}, total_tris={total_tris})")
    print(f"[CapacitorBank] usemtl slots ({len(usemtls)}): {', '.join(usemtls)}")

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

    render_preview((1.42, -1.78, 1.24), (0.0, 0.0, 0.48), os.path.join(OUT_DIR, "preview_hero.png"))
    render_preview((-1.42, 1.74, 1.22), (0.0, 0.0, 0.48), os.path.join(OUT_DIR, "preview_rear.png"))
    print("[CapacitorBank] Rendered preview_hero.png and preview_rear.png")


if __name__ == "__main__":
    build_capacitor_bank()
