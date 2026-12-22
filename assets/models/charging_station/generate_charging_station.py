import bpy
import bmesh
import math
import os
import sys
import time
from mathutils import Vector, Matrix, Euler

OUT_DIR = r"C:\Users\77578\.gemini\antigravity\scratch\Industrial Raft\assets\models\charging_station"
COMMON_PARTS_DIR = r"C:\Users\77578\.gemini\antigravity\scratch\Industrial Raft\assets\models\common_parts"
os.makedirs(OUT_DIR, exist_ok=True)
if COMMON_PARTS_DIR not in sys.path:
    sys.path.insert(0, COMMON_PARTS_DIR)
from parts_lib import append_common_part, write_instrument_manifest

# =============================================================================
# Industrial Raft — Tool Charging Station (IR_Placeable_ToolChargingStation)
#   Footprint       : 0.78m (W) x 0.58m (D) (X in [-0.39, +0.39], Y in [-0.29, +0.29])
#   Workbench Top   : Z = 0.66 .. 0.71m
#   Magnetic Cradle : centered at Blender (0.0, -0.05, 0.71 .. 0.855)
#                     so docked tools at Unity (0, 0.86, +0.05) rest cleanly on pad!
#   Wire Terminals (PowerEndpoint.cs:411-412):
#     Unity Red (-0.05, 0.14, +0.30) -> Blender Red (+0.05, -0.30, 0.14)
#     Unity Blue (+0.05, 0.14, +0.30) -> Blender Blue (-0.05, -0.30, 0.14)
#   Coordinate System (VisualRoot = Identity in Unity):
#     Blender (bx, by, bz) -> Unity (-bx, bz, -by)
#     Front = -Y (Blender) -> +Z (Unity)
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
    noise_macro.inputs["Scale"].default_value = 3.5 if style != "wood" else 6.0
    noise_macro.inputs["Detail"].default_value = 6.0
    noise_macro.inputs["Roughness"].default_value = 0.62
    nt.links.new(geom.outputs["Position"], noise_macro.inputs["Vector"])

    noise_mid = nt.nodes.new("ShaderNodeTexNoise")
    noise_mid.inputs["Scale"].default_value = 11.5
    noise_mid.inputs["Detail"].default_value = 7.0
    noise_mid.inputs["Roughness"].default_value = 0.65
    nt.links.new(geom.outputs["Position"], noise_mid.inputs["Vector"])

    noise_fine = nt.nodes.new("ShaderNodeTexNoise")
    noise_fine.inputs["Scale"].default_value = 30.0
    noise_fine.inputs["Detail"].default_value = 6.0
    noise_fine.inputs["Roughness"].default_value = 0.68
    nt.links.new(geom.outputs["Position"], noise_fine.inputs["Vector"])

    map_drip = nt.nodes.new("ShaderNodeMapping")
    map_drip.inputs["Scale"].default_value = (10.0, 10.0, 2.0)
    nt.links.new(geom.outputs["Position"], map_drip.inputs["Vector"])
    noise_drip = nt.nodes.new("ShaderNodeTexNoise")
    noise_drip.inputs["Scale"].default_value = 1.7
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
        mul_freq.inputs[1].default_value = 7.8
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
        map_wood.inputs["Scale"].default_value = (1.8, 16.0, 14.0)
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

    # Vertical weathering gradient (0.04m .. 1.12m)
    z_grad = nt.nodes.new("ShaderNodeMapRange")
    z_grad.inputs["From Min"].default_value = 0.04
    z_grad.inputs["From Max"].default_value = 1.12
    z_grad.clamp = True
    nt.links.new(sep_pos.outputs["Z"], z_grad.inputs["Value"])

    inv_z = nt.nodes.new("ShaderNodeMath")
    inv_z.operation = 'SUBTRACT'
    inv_z.inputs[0].default_value = 1.0
    nt.links.new(z_grad.outputs["Result"], inv_z.inputs[1])

    bot_grime = nt.nodes.new("ShaderNodeMath")
    bot_grime.operation = 'MULTIPLY'
    bot_grime.inputs[1].default_value = 0.05 if style in ("ceramic", "dial") else (0.32 if style != "wood" else 0.18)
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
    ao_node.inputs["Distance"].default_value = 0.30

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

    # Pure Contact AO + subtle vertical bottom-grime -> OUT_AO
    ao_with_z = nt.nodes.new("ShaderNodeMath")
    ao_with_z.operation = 'MULTIPLY'
    nt.links.new(ao_contrast.outputs["Result"], ao_with_z.inputs[0])
    if ao_only_local:
        ao_with_z.inputs[1].default_value = 1.0
    else:
        z_ao_factor = nt.nodes.new("ShaderNodeMapRange")
        z_ao_factor.inputs["From Min"].default_value = 0.03
        z_ao_factor.inputs["From Max"].default_value = 1.00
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
        bump_node.inputs["Strength"].default_value = 0.44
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


def add_bolt(bm, center, radius=0.009, height=0.009, rot_euler=(0, 0, 0)):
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


def add_torus_z(bm, center, major_r, minor_r, major_segs=24, minor_segs=10):
    """Add a horizontal torus ring around Z axis (for wound copper induction coil turns)."""
    cx, cy, cz = center
    rings = []
    for i in range(major_segs):
        theta = 2.0 * math.pi * i / major_segs
        ct, st = math.cos(theta), math.sin(theta)
        ring = []
        for j in range(minor_segs):
            phi = 2.0 * math.pi * j / minor_segs
            cp, sp = math.cos(phi), math.sin(phi)
            r = major_r + minor_r * cp
            v = bm.verts.new((cx + r * ct, cy + r * st, cz + minor_r * sp))
            ring.append(v)
        rings.append(ring)
    for i in range(major_segs):
        ni = (i + 1) % major_segs
        for j in range(minor_segs):
            nj = (j + 1) % minor_segs
            bm.faces.new((rings[i][j], rings[ni][j], rings[ni][nj], rings[i][nj]))


def bake_ao_map(bake_objs, source_mats):
    t0 = time.time()
    print(f"[ChargingStation] Concave-UV packing {len(bake_objs)} structural parts into {BAKE_RES}x{BAKE_RES} AO atlas...")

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

    print("[ChargingStation] Baking Cycles Contact AO Atlas (1024x1024, samples=14)...")
    bpy.ops.object.bake(type='EMIT')

    ao_path = os.path.join(OUT_DIR, "charging_station_ao.png")
    img_ao.filepath_raw = ao_path
    img_ao.file_format = 'PNG'
    img_ao.save()

    for mat in source_mats:
        nt = mat.node_tree
        out = nt.nodes.get("MatOutput")
        bsdf = nt.nodes.get("MainBSDF")
        if out is not None and bsdf is not None:
            nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])

    print(f"[ChargingStation] Baked Contact AO in {time.time() - t0:.1f}s -> {ao_path}")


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


def build_charging_station():
    clear_scene()

    # Structural AO-baked materials (preserving existing PowerPrefabs.cs names + flagship additions!)
    mat_iron = make_stylized_bake_mat("Mat_CastIron", (0.20, 0.22, 0.25), metallic=0.72, roughness=0.48, style="cast_iron", edge_wear_strength=0.72, rust_amount=0.34)
    mat_steel = make_stylized_bake_mat("Mat_WeatheredSteel", (0.48, 0.51, 0.55), metallic=0.80, roughness=0.38, style="metal", edge_wear_strength=0.72, rust_amount=0.30)
    mat_teal = make_stylized_bake_mat("Mat_HousingTeal", (0.13, 0.41, 0.47), metallic=0.18, roughness=0.44, style="metal", edge_wear_strength=0.78, rust_amount=0.30)
    mat_wood = make_stylized_bake_mat("Mat_WoodBase", (0.47, 0.31, 0.18), metallic=0.00, roughness=0.82, style="wood", edge_wear_strength=0.30, rust_amount=0.18)
    mat_dark = make_stylized_bake_mat("Mat_DarkMetal", (0.14, 0.16, 0.19), metallic=0.48, roughness=0.48, style="metal", edge_wear_strength=0.64, rust_amount=0.22)
    mat_copper = make_stylized_bake_mat("Mat_Copper", (0.84, 0.46, 0.21), metallic=0.90, roughness=0.26, style="machined", edge_wear_strength=0.34, rust_amount=0.10)
    mat_brass = make_stylized_bake_mat("Mat_Brass", (0.80, 0.62, 0.24), metallic=0.88, roughness=0.28, style="machined", edge_wear_strength=0.34, rust_amount=0.10)
    mat_hazard = make_stylized_bake_mat("Mat_HazardYellow", (0.85, 0.64, 0.12), metallic=0.08, roughness=0.46, style="hazard", edge_wear_strength=0.60, rust_amount=0.24)
    mat_ceramic = make_stylized_bake_mat("Mat_Ceramic", (0.88, 0.87, 0.82), metallic=0.00, roughness=0.18, style="ceramic", edge_wear_strength=0.05, rust_amount=0.04)
    mat_rubber = make_stylized_bake_mat("Mat_Rubber", (0.11, 0.12, 0.13), metallic=0.00, roughness=0.82, style="rubber", edge_wear_strength=0.10, rust_amount=0.06)
    mat_dial = make_stylized_bake_mat("Mat_InstrumentDial", (0.86, 0.83, 0.74), metallic=0.00, roughness=0.24, style="dial", edge_wear_strength=0.04, rust_amount=0.04)
    mat_inst_red = make_stylized_bake_mat("Mat_InstrumentRed", (0.74, 0.16, 0.13), metallic=0.10, roughness=0.38, style="metal", edge_wear_strength=0.30, rust_amount=0.08, ao_only_local=True)

    source_bake_mats = [
        mat_iron, mat_steel, mat_teal, mat_wood, mat_dark, mat_copper,
        mat_brass, mat_hazard, mat_ceramic, mat_rubber, mat_dial, mat_inst_red,
    ]

    # Dynamic & Decal materials (kept OUTSIDE AO UV packing, clean [0,1] UV0!)
    mat_pad = make_simple_mat("Mat_ChargePad", (0.12, 0.66, 0.78), metallic=0.10, roughness=0.24,
                              emission=(0.10, 0.70, 0.82), emission_strength=0.9)
    mat_led = make_simple_mat("Mat_StatusLed", (0.16, 0.90, 0.84), metallic=0.05, roughness=0.18,
                              emission=(0.18, 0.92, 0.86), emission_strength=1.2)
    mat_bar = make_simple_mat("Mat_ChargeBar", (0.14, 0.86, 0.94), metallic=0.05, roughness=0.22,
                              emission=(0.14, 0.86, 0.94), emission_strength=1.1)
    mat_red = make_simple_mat("Mat_RedTerminal", (0.86, 0.18, 0.15), metallic=0.40, roughness=0.38)
    mat_blue = make_simple_mat("Mat_BlueTerminal", (0.16, 0.44, 0.88), metallic=0.40, roughness=0.38)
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
        "Mat_StatusLed": mat_status_led if False else mat_led,
    }

    # =========================================================================
    # 1. Anti-Vibration Rubber Feet & Beveled Riveted Cast-Iron Plinth (Z: 0.00 .. 0.095)
    #    Footprint: 0.78m (W) x 0.58m (D)
    # =========================================================================
    bm_rub = bmesh.new()
    for sx in (-0.32, 0.32):
        for sy in (-0.22, 0.22):
            add_box(bm_rub, (sx, sy, 0.014), (0.13, 0.13, 0.028))
    # Rubber grip pads on tool clamp forks
    for sx in (-0.278, 0.278):
        add_box(bm_rub, (sx, -0.05, 0.818), (0.012, 0.11, 0.018))
    # Cable bulkhead grommets on upper console base
    for gx in (-0.21, 0.21):
        add_cyl(bm_rub, (gx, 0.132, 0.755), 0.018, 0.016, 0.014, segs=12, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    bake_objs.append(create_mesh_obj("Station_RubberPads", bm_rub, mat_rubber, smooth=False, bevel_width=0.002))

    bm_plinth = bmesh.new()
    # Stepped cast-iron base plinth (Z: 0.024 .. 0.092)
    add_box(bm_plinth, (0.0, 0.0, 0.058), (0.76, 0.56, 0.068))
    add_box(bm_plinth, (0.0, 0.0, 0.036), (0.78, 0.58, 0.024))
    # Corner anchor lugs + hex anchor bolts
    for sx in (-0.345, 0.345):
        for sy in (-0.245, 0.245):
            add_box(bm_plinth, (sx, sy, 0.096), (0.078, 0.078, 0.018))
            add_bolt(bm_plinth, (sx, sy, 0.110), radius=0.011, height=0.010)
    # Perimeter plinth bolts
    for bx in (-0.24, 0.0, 0.24):
        add_bolt(bm_plinth, (bx, -0.284, 0.062), radius=0.008, height=0.008, rot_euler=(math.pi * 0.5, 0.0, 0.0))
        add_bolt(bm_plinth, (bx,  0.284, 0.062), radius=0.008, height=0.008, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    # Workbench iron edge-binding trim frame under & around wood deck (Z: 0.652 .. 0.688)
    add_box(bm_plinth, (0.0, -0.286, 0.678), (0.78, 0.014, 0.044))
    add_box(bm_plinth, (0.0,  0.286, 0.678), (0.78, 0.014, 0.044))
    add_box(bm_plinth, (-0.386, 0.0, 0.678), (0.014, 0.57, 0.044))
    add_box(bm_plinth, ( 0.386, 0.0, 0.678), (0.014, 0.57, 0.044))
    for bx in (-0.30, -0.10, 0.10, 0.30):
        add_bolt(bm_plinth, (bx, -0.296, 0.678), radius=0.006, height=0.006, rot_euler=(math.pi * 0.5, 0.0, 0.0))
        add_bolt(bm_plinth, (bx,  0.296, 0.678), radius=0.006, height=0.006, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    # Cradle upright clamp brackets on left & right of magnetic pad (X = +/-0.285)
    for sx in (-0.285, 0.285):
        add_box(bm_plinth, (sx, -0.05, 0.782), (0.030, 0.155, 0.095))
        # Base flange bolted into cradle tray
        add_box(bm_plinth, (sx, -0.05, 0.742), (0.052, 0.18, 0.016))
        for by in (-0.115, 0.015):
            add_bolt(bm_plinth, (sx, by, 0.754), radius=0.0065, height=0.006)
    bake_objs.append(create_mesh_obj("Station_CastIronFrame", bm_plinth, mat_iron, smooth=False, bevel_width=0.004))

    # Diagonal hazard yellow safety trim on front plinth skirt & cradle lip
    bm_haz = bmesh.new()
    add_box(bm_haz, (-0.215, -0.284, 0.062), (0.22, 0.010, 0.036))
    add_box(bm_haz, ( 0.215, -0.284, 0.062), (0.22, 0.010, 0.036))
    add_box(bm_haz, ( 0.0,    0.284, 0.062), (0.58, 0.010, 0.036))
    # Front lip of magnetic charging cradle
    add_box(bm_haz, (0.0, -0.222, 0.728), (0.50, 0.010, 0.024))
    bake_objs.append(create_mesh_obj("Station_HazardTrim", bm_haz, mat_hazard, smooth=False, bevel_width=0.002))

    # =========================================================================
    # 2. Main Teal Transformer Cabinet & Upper Instrument Console Housing
    # =========================================================================
    bm_teal = bmesh.new()
    # Lower transformer cabinet body (Z: 0.092 .. 0.660)
    add_box(bm_teal, (0.0, 0.015, 0.376), (0.68, 0.47, 0.568))
    # Side cooling fins on -X side (6 horizontal fins on upper left side)
    for f in range(5):
        fz = 0.25 + f * 0.068
        add_box(bm_teal, (-0.348, 0.02, fz), (0.018, 0.32, 0.018))
    # Upper instrument console housing (Y: +0.135 .. +0.265, Z: 0.710 .. 1.045)
    add_box(bm_teal, (0.0, 0.200, 0.878), (0.66, 0.132, 0.336))
    # Sloped protective top rain hood overhang over front instruments
    add_box(bm_teal, (0.0, 0.184, 1.048), (0.68, 0.172, 0.024), rot_euler=(math.radians(-6.0), 0.0, 0.0))
    # Top beacon mounting plinth boss on console roof
    add_box(bm_teal, (0.0, 0.200, 1.062), (0.14, 0.12, 0.018))
    bake_objs.append(create_mesh_obj("Station_TealHousing", bm_teal, mat_teal, smooth=False, bevel_width=0.006))

    # =========================================================================
    # 3. Heavy Corner Angle-Iron Posts, Bolted Louvers, Rear Service Hatch & Console Gussets
    # =========================================================================
    bm_steel = bmesh.new()
    # 4 heavy L-section corner angle-iron posts (Z: 0.092 .. 0.660)
    for sx, sgn_x in ((-0.342, -1.0), (0.342, 1.0)):
        for sy, sgn_y in ((-0.220, -1.0), (0.250, 1.0)):
            add_box(bm_steel, (sx, sy, 0.376), (0.044, 0.014, 0.568))
            add_box(bm_steel, (sx + sgn_x * 0.015, sy - sgn_y * 0.015, 0.376), (0.014, 0.044, 0.568))
            # Rivets running up each corner post
            for rz in (0.17, 0.31, 0.45, 0.59):
                add_bolt(bm_steel, (sx, sy + sgn_y * 0.010, rz), radius=0.0065, height=0.006, rot_euler=(math.pi * 0.5, 0.0, 0.0))
                add_bolt(bm_steel, (sx + sgn_x * 0.025, sy - sgn_y * 0.015, rz), radius=0.0065, height=0.006, rot_euler=(0.0, math.pi * 0.5, 0.0))

    # Front transformer louver bezel frame & 6 angled vent slats (above junction box, Z: 0.24 .. 0.58)
    add_box(bm_steel, (0.0, -0.225, 0.585), (0.52, 0.020, 0.022))
    add_box(bm_steel, (0.0, -0.225, 0.245), (0.52, 0.020, 0.022))
    add_box(bm_steel, (-0.250, -0.225, 0.415), (0.022, 0.020, 0.320))
    add_box(bm_steel, ( 0.250, -0.225, 0.415), (0.022, 0.020, 0.320))
    for i in range(6):
        lz = 0.285 + i * 0.052
        add_box(bm_steel, (0.0, -0.232, lz), (0.455, 0.018, 0.018), rot_euler=(math.radians(-24.0), 0.0, 0.0))
    for bx in (-0.246, 0.246):
        for bz in (0.250, 0.580):
            add_bolt(bm_steel, (bx, -0.238, bz), radius=0.0065, height=0.006, rot_euler=(math.pi * 0.5, 0.0, 0.0))

    # Upper console side structural gusset brackets anchoring console to wood workbench
    for sx in (-0.336, 0.336):
        # Flush vertical side reinforcement strap bolted along console wall
        add_box(bm_steel, (sx, 0.200, 0.875), (0.016, 0.132, 0.310))
        # Compact stepped front foot gusset bolted cleanly into wood deck
        add_box(bm_steel, (sx, 0.105, 0.722), (0.024, 0.070, 0.024))
        add_box(bm_steel, (sx, 0.118, 0.752), (0.018, 0.036, 0.058), rot_euler=(math.radians(-26.0), 0.0, 0.0))
        add_bolt(bm_steel, (sx, 0.088, 0.738), radius=0.006, height=0.006)
        for bz in (0.76, 0.88, 0.99):
            add_bolt(bm_steel, (sx + (-0.012 if sx < 0 else 0.012), 0.20, bz), radius=0.0065, height=0.006, rot_euler=(0.0, math.pi * 0.5, 0.0))

    # Rear bolted transformer service hatch (+Y face) with hinges, latch & heavy armored power conduit
    add_box(bm_steel, (0.0, 0.258, 0.38), (0.48, 0.018, 0.40))
    for hz in (0.26, 0.50):
        add_cyl(bm_steel, (-0.245, 0.268, hz), 0.011, 0.011, 0.052, segs=10)
    add_box(bm_steel, (0.195, 0.272, 0.38), (0.032, 0.016, 0.075))
    for bx in (-0.20, 0.0, 0.20):
        add_bolt(bm_steel, (bx, 0.270, 0.555), radius=0.007, height=0.007, rot_euler=(math.pi * 0.5, 0.0, 0.0))
        add_bolt(bm_steel, (bx, 0.270, 0.205), radius=0.007, height=0.007, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    # Rear armored steel conduit rising from cabinet into upper console
    for cx in (-0.18, 0.18):
        add_pipe_segment(bm_steel, (cx, 0.268, 0.58), (cx, 0.295, 0.62), 0.014, segs=12)
        add_pipe_segment(bm_steel, (cx, 0.295, 0.62), (cx, 0.295, 0.78), 0.014, segs=12)
        add_pipe_segment(bm_steel, (cx, 0.295, 0.78), (cx, 0.262, 0.82), 0.014, segs=12)
    bake_objs.append(create_mesh_obj("Station_SteelFrameAndHardware", bm_steel, mat_steel, smooth=False, bevel_width=0.003))

    # =========================================================================
    # 4. Planked Beveled Driftwood Workbench Deck (Z: 0.660 .. 0.710)
    # =========================================================================
    bm_wood = bmesh.new()
    # 4 distinct beveled hardwood planks with subtle shadow gaps along Y
    plank_ys = (-0.204, -0.068, 0.068, 0.204)
    for py in plank_ys:
        add_box(bm_wood, (0.0, py, 0.685), (0.758, 0.130, 0.050))
    bake_objs.append(create_mesh_obj("Station_WoodDeck", bm_wood, mat_wood, smooth=False, bevel_width=0.005))

    # =========================================================================
    # 5. Dark Metal Bay, Magnetic Cradle Tray & Upper Console Meter Bezel
    # =========================================================================
    bm_dark = bmesh.new()
    # Front transformer louver dark backing
    add_box(bm_dark, (0.0, -0.220, 0.415), (0.48, 0.014, 0.32))
    # Magnetic induction cradle recessed base tray (centered at (0, -0.05, 0.728))
    add_box(bm_dark, (0.0, -0.05, 0.728), (0.58, 0.34, 0.036))
    # Inner stepped tray rim around the glowing charge pad
    add_box(bm_dark, (0.0, -0.175, 0.750), (0.46, 0.018, 0.016))
    add_box(bm_dark, (0.0,  0.075, 0.750), (0.46, 0.018, 0.016))
    # Iron laminated cores inside the left & right copper induction coils
    for sx in (-0.215, 0.215):
        add_cyl(bm_dark, (sx, -0.05, 0.785), 0.024, 0.024, 0.078, segs=16)

    # Upper Console Recessed 5-Bar Meter Bezel (X = -0.08, Y = 0.132, Z = 0.905)
    bx_c, by_c, bz_c = -0.080, 0.132, 0.905
    add_box(bm_dark, (bx_c, by_c, bz_c), (0.370, 0.018, 0.150))
    # Hooded top/bottom/side bezel rims
    add_box(bm_dark, (bx_c, by_c - 0.012, bz_c + 0.068), (0.370, 0.026, 0.016))
    add_box(bm_dark, (bx_c, by_c - 0.010, bz_c - 0.068), (0.370, 0.022, 0.016))
    # 6 vertical dividers separating the 5 charge progress bars
    for d in range(6):
        dx = bx_c - 0.175 + d * 0.070
        w = 0.016 if (d == 0 or d == 5) else 0.011
        add_box(bm_dark, (dx, by_c - 0.010, bz_c), (w, 0.020, 0.128))
    # 4 corner bezel screws
    for sx in (bx_c - 0.172, bx_c + 0.172):
        for sz in (bz_c - 0.065, bz_c + 0.065):
            add_bolt(bm_dark, (sx, by_c - 0.024, sz), radius=0.005, height=0.005, rot_euler=(math.pi * 0.5, 0.0, 0.0))

    # Console lower fuse/switch sub-panel plate
    add_box(bm_dark, (-0.080, 0.130, 0.782), (0.36, 0.012, 0.058))
    bake_objs.append(create_mesh_obj("Station_DarkHardware", bm_dark, mat_dark, smooth=False, bevel_width=0.003))

    # =========================================================================
    # 6. Wound Copper Magnetic Induction Coils, Ceramic Collars & Brass Clamp Cradles
    # =========================================================================
    bm_cer = bmesh.new()
    # Multi-shed glazed ceramic insulator collars seating each copper induction coil
    for sx in (-0.215, 0.215):
        add_cyl(bm_cer, (sx, -0.05, 0.750), 0.050, 0.046, 0.014, segs=20)
        add_cyl(bm_cer, (sx, -0.05, 0.761), 0.044, 0.040, 0.010, segs=20)
        add_cyl(bm_cer, (sx, -0.05, 0.818), 0.044, 0.036, 0.012, segs=20)
    # 2 small ceramic fuse holders on lower console strip
    for fx in (-0.17, -0.09):
        add_cyl(bm_cer, (fx, 0.118, 0.782), 0.012, 0.011, 0.018, segs=12, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    bake_objs.append(create_mesh_obj("Station_CeramicInsulators", bm_cer, mat_ceramic, smooth=True))

    bm_cop = bmesh.new()
    # Twin multi-turn wound copper induction coils (5 stacked torus turns per coil!)
    for sx in (-0.215, 0.215):
        for turn in range(5):
            tz = 0.769 + turn * 0.0105
            add_torus_z(bm_cop, (sx, -0.05, tz), major_r=0.036, minor_r=0.0058, major_segs=24, minor_segs=10)
        # Heavy curved copper feeder busbar running from coil rear into upper console grommet
        add_pipe_segment(bm_cop, (sx, -0.012, 0.788), (sx, 0.070, 0.788), 0.0085, segs=10)
        add_pipe_segment(bm_cop, (sx, 0.070, 0.788), (sx, 0.128, 0.755), 0.0085, segs=10)
    bake_objs.append(create_mesh_obj("Station_InductionCoils", bm_cop, mat_copper, smooth=True))

    bm_brass = bmesh.new()
    # Stepped machined brass capacitor top caps & terminal binding nuts atop both coils
    for sx in (-0.215, 0.215):
        add_cyl(bm_brass, (sx, -0.05, 0.829), 0.030, 0.025, 0.012, segs=18)
        add_cyl(bm_brass, (sx, -0.05, 0.839), 0.014, 0.013, 0.010, segs=6)
    # Articulated brass Y-fork cradle clamp arms at X = +/-0.285 (top Z = 0.855, cleanly cradling Unity Y=0.86 tool!)
    for sx in (-0.285, 0.285):
        add_box(bm_brass, (sx, -0.118, 0.835), (0.028, 0.026, 0.050), rot_euler=(math.radians(14.0), 0.0, 0.0))
        add_box(bm_brass, (sx,  0.018, 0.835), (0.028, 0.026, 0.050), rot_euler=(math.radians(-14.0), 0.0, 0.0))
        add_box(bm_brass, (sx, -0.050, 0.812), (0.032, 0.140, 0.014))
    # Brass workbench coach bolt heads across plank ends
    for px in (-0.34, 0.34):
        for py in plank_ys:
            add_bolt(bm_brass, (px, py, 0.713), radius=0.007, height=0.006)
    # Brass toggle switches & fuse caps on lower console strip
    for fx in (-0.17, -0.09):
        add_cyl(bm_brass, (fx, 0.106, 0.782), 0.009, 0.008, 0.010, segs=12, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    for sw_x in (-0.01, 0.05):
        add_cyl(bm_brass, (sw_x, 0.120, 0.782), 0.010, 0.009, 0.010, segs=6, rot_euler=(math.pi * 0.5, 0.0, 0.0))
        add_pipe_segment(bm_brass, (sw_x, 0.118, 0.782), (sw_x, 0.096, 0.794), 0.004, segs=8)
    # Brass conduit glands on front waterproof junction box
    for tx in (-0.05, 0.05):
        add_cyl(bm_brass, (tx, -0.278, 0.14), 0.019, 0.017, 0.014, segs=6, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    # Brass roof vent cap beside top beacon
    add_cyl(bm_brass, (0.21, 0.20, 1.064), 0.022, 0.018, 0.026, segs=14)
    # 4 brass rivets pinning Station_Decal_HV on +X side panel
    for dy in (-0.068, 0.068):
        for dz in (-0.048, 0.048):
            add_bolt(bm_brass, (0.349, 0.015 + dy, 0.39 + dz), radius=0.0045, height=0.005, rot_euler=(0.0, math.pi * 0.5, 0.0))
    bake_objs.append(create_mesh_obj("Station_BrassHardware", bm_brass, mat_brass, smooth=False, bevel_width=0.0012))

    # =========================================================================
    # 7. Front Waterproof Junction Box & Exact Wire Terminals
    #    PowerEndpoint.cs:411-412:
    #      Blender Red  = (+0.05, -0.30, 0.14) -> Unity (-0.05, 0.14, +0.30)
    #      Blender Blue = (-0.05, -0.30, 0.14) -> Unity (+0.05, 0.14, +0.30)
    # =========================================================================
    bm_jbox = bmesh.new()
    add_box(bm_jbox, (0.0, -0.246, 0.14), (0.21, 0.064, 0.108))
    add_box(bm_jbox, (0.0, -0.278, 0.14), (0.18, 0.012, 0.086))
    for tx in (-0.05, 0.05):
        add_cyl(bm_jbox, (tx, -0.282, 0.14), 0.024, 0.022, 0.018, segs=16, rot_euler=(math.pi * 0.5, 0.0, 0.0))
        add_pipe_segment(bm_jbox, (tx, -0.250, 0.086), (tx, -0.250, 0.058), 0.009, segs=10)
    for cx in (-0.078, 0.078):
        for cz in (0.106, 0.174):
            add_bolt(bm_jbox, (cx, -0.287, cz), radius=0.0055, height=0.006, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    bake_objs.append(create_mesh_obj("Station_JunctionBox", bm_jbox, mat_iron, smooth=False, bevel_width=0.004))

    # Dynamic Red (+X) & Blue (-X) insulated power terminals (OUTSIDE AO packing!)
    bm_red = bmesh.new()
    add_cyl(bm_red, (0.05, -0.300, 0.14), 0.015, 0.013, 0.038, segs=16, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    create_mesh_obj("Station_RedTerminal", bm_red, mat_red, smooth=True, unit_uv=True)

    bm_blue = bmesh.new()
    add_cyl(bm_blue, (-0.05, -0.300, 0.14), 0.015, 0.013, 0.038, segs=16, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    create_mesh_obj("Station_BlueTerminal", bm_blue, mat_blue, smooth=True, unit_uv=True)

    # =========================================================================
    # 8. Reusable Instruments: Round Analog Ammeter & Caged Top Status Beacon
    # =========================================================================
    # Right side of upper console face: Round Analog Ammeter (X = +0.215, Y = 0.134, Z = 0.895)
    bake_objs.extend(append_common_part(
        "gauge_round_analog.blend",
        "Station_Ammeter",
        location=(0.215, 0.134, 0.895),
        rotation_euler=(0.0, 0.0, 0.0),
        scale=(0.94, 0.94, 0.94),
        material_remap=part_mat_remap,
        fallback_mat=mat_iron,
        distort=0.35,
        seed=401,
        pin_plane="back",
        rig_out=instrument_rigs,
    ))

    # Top Caged Warning Beacon on console roof (Z = 1.070 -> top Z = 1.20m)
    beacon_baked, beacon_dyn = append_common_part(
        "beacon_warning_light.blend",
        "Station_Beacon",
        location=(0.0, 0.200, 1.070),
        rotation_euler=(0.0, 0.0, 0.0),
        scale=(0.68, 0.68, 0.68),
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
            dobj.name = "Station_StatusLed"
            apply_unit_uvs(dobj.data)

    # =========================================================================
    # 9. Dynamic Parts: Station_ChargePad, Station_Bar_0..4 & Station_Decal_HV
    #    (ALL kept OUTSIDE AO UV packing with clean [0, 1] UV0!)
    # =========================================================================
    bm_pad = bmesh.new()
    add_box(bm_pad, (0.0, -0.05, 0.750), (0.31, 0.21, 0.016))
    create_mesh_obj("Station_ChargePad", bm_pad, mat_pad, smooth=False, bevel_width=0.002, unit_uv=True)

    # 5-segment charge progress bars (left-to-right in both Blender & Unity!)
    for i in range(5):
        bm_bar = bmesh.new()
        bar_x = bx_c - 0.140 + i * 0.070
        add_box(bm_bar, (bar_x, by_c - 0.011, bz_c), (0.052, 0.014, 0.106))
        create_mesh_obj(f"Station_Bar_{i}", bm_bar, mat_bar, smooth=False, bevel_width=0.002, unit_uv=True)

    # Riveted High-Voltage Warning Plaque on +X side panel (clearly visible in hero view!)
    create_decal_plate(
        "Station_Decal_HV",
        center=(0.344, 0.015, 0.39),
        width=0.165,
        height=0.120,
        thickness=0.010,
        rot_euler=(0.0, math.radians(-1.5), math.pi * 0.5),
        mat=mat_warn_hv,
    )

    # Export instrument animation manifest (for Ammeter needle)
    rig_path = os.path.join(OUT_DIR, "charging_station_instruments.txt")
    write_instrument_manifest(rig_path, instrument_rigs)
    print(f"[ChargingStation] Wrote {len(instrument_rigs)} instrument rigs -> {rig_path}")

    # =========================================================================
    # 10. Cycles Contact AO Bake -> Save .blend -> Export .obj -> Studio Previews
    # =========================================================================
    bake_ao_map(bake_objs, source_bake_mats)

    blend_path = os.path.join(OUT_DIR, "charging_station.blend")
    obj_path = os.path.join(OUT_DIR, "charging_station.obj")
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
    print(f"[ChargingStation] Exported {obj_path} (parts={len(mesh_objs)}, total_tris={total_tris})")
    print(f"[ChargingStation] usemtl slots ({len(usemtls)}): {', '.join(usemtls)}")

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

    render_preview((1.55, -2.02, 1.44), (0.0, 0.0, 0.60), os.path.join(OUT_DIR, "preview_hero.png"))
    render_preview((-1.55, 1.98, 1.42), (0.0, 0.0, 0.60), os.path.join(OUT_DIR, "preview_rear.png"))
    print("[ChargingStation] Rendered preview_hero.png and preview_rear.png")


if __name__ == "__main__":
    build_charging_station()
