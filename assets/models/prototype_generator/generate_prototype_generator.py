import bpy
import bmesh
import math
import os
import sys
import time
from mathutils import Vector, Matrix, Euler

OUT_DIR = r"C:\Users\77578\.gemini\antigravity\scratch\Industrial Raft\assets\models\prototype_generator"
COMMON_PARTS_DIR = r"C:\Users\77578\.gemini\antigravity\scratch\Industrial Raft\assets\models\common_parts"
os.makedirs(OUT_DIR, exist_ok=True)
if COMMON_PARTS_DIR not in sys.path:
    sys.path.insert(0, COMMON_PARTS_DIR)
from parts_lib import append_common_part

# =============================================================================
# Industrial Raft Prototype Generator (IR_Placeable_PrototypeGenerator)
#   Footprint: fits cleanly on 1x1 Raft foundation (X in [-0.57, +0.57],
#              Y in [-0.57, +0.57], total neutral height ~1.33m)
#   Coordinate System (VisualRoot = Identity in Unity, OBJ forward=-Z, up=Y):
#     Blender (bx, by, bz) -> Unity (-bx, bz, -by)
#     Front (+Z Unity) = Blender -Y
#     Back  (-Z Unity) = Blender +Y
#     Left  (-X Unity) = Blender +X
#     Right (+X Unity) = Blender -X
#
#   Exact Anchors & Animated Pivots:
#     - Red Wire Terminal  : Blender (+0.08, -0.45, 0.14) -> Unity (-0.08, 0.14, +0.45)
#     - Blue Wire Terminal : Blender (-0.08, -0.45, 0.14) -> Unity (+0.08, 0.14, +0.45)
#     - Rear Fuel Inlet    : Blender ( 0.00, +0.56, 0.65) -> Unity ( 0.00, 0.65, -0.56)
#     - Rotor Pivot        : Blender ( 0.00, -0.48, 0.54) -> Unity ( 0.00, 0.54, +0.48)
#     - Piston Pivot       : Blender ( 0.00,  0.00, 1.02) -> Unity ( 0.00, 1.02,  0.00)
#     - Status Beacon LED  : Blender (-0.34, -0.32, 0.96) -> Unity (+0.34, 0.96, +0.32)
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
    rust_amount=0.34,
    ao_only_local=False,
):
    """
    Raft-authentic stylized PBR procedural shader for Cycles Contact AO baking & EEVEE previews.
    Exposes 'OUT_AO' for baking lightweight 1024x1024 UV1 Contact AO + subtle bottom-grime overlay.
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
    map_drip.inputs["Scale"].default_value = (10.0, 10.0, 2.0)
    nt.links.new(geom.outputs["Position"], map_drip.inputs["Vector"])
    noise_drip = nt.nodes.new("ShaderNodeTexNoise")
    noise_drip.inputs["Scale"].default_value = 1.8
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
        mul_freq.inputs[1].default_value = 6.0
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
        map_wood.inputs["Scale"].default_value = (14.0, 1.8, 14.0)
        nt.links.new(geom.outputs["Position"], map_wood.inputs["Vector"])
        noise_wood = nt.nodes.new("ShaderNodeTexNoise")
        noise_wood.inputs["Scale"].default_value = 3.5
        noise_wood.inputs["Detail"].default_value = 8.0
        noise_wood.inputs["Distortion"].default_value = 0.65
        nt.links.new(map_wood.outputs["Vector"], noise_wood.inputs["Vector"])

        mix_base = nt.nodes.new("ShaderNodeMix")
        mix_base.data_type = 'RGBA'
        mix_base.inputs["A"].default_value = (col_lin[0] * 0.54, col_lin[1] * 0.50, col_lin[2] * 0.44, 1.0)
        mix_base.inputs["B"].default_value = (min(1.0, col_lin[0] * 1.28), min(1.0, col_lin[1] * 1.22), min(1.0, col_lin[2] * 1.14), 1.0)
        nt.links.new(noise_wood.outputs["Fac"], mix_base.inputs["Factor"])
        base_col_socket = mix_base.outputs["Result"]
    elif style == "copper":
        # Fine axial winding striations across copper coils
        map_coil = nt.nodes.new("ShaderNodeMapping")
        map_coil.inputs["Scale"].default_value = (4.0, 65.0, 4.0)
        nt.links.new(geom.outputs["Position"], map_coil.inputs["Vector"])
        noise_coil = nt.nodes.new("ShaderNodeTexNoise")
        noise_coil.inputs["Scale"].default_value = 2.8
        noise_coil.inputs["Detail"].default_value = 5.0
        nt.links.new(map_coil.outputs["Vector"], noise_coil.inputs["Vector"])

        mix_base = nt.nodes.new("ShaderNodeMix")
        mix_base.data_type = 'RGBA'
        mix_base.inputs["A"].default_value = (col_lin[0] * 0.68, col_lin[1] * 0.60, col_lin[2] * 0.54, 1.0)
        mix_base.inputs["B"].default_value = (min(1.0, col_lin[0] * 1.24), min(1.0, col_lin[1] * 1.18), min(1.0, col_lin[2] * 1.12), 1.0)
        nt.links.new(noise_coil.outputs["Fac"], mix_base.inputs["Factor"])
        base_col_socket = mix_base.outputs["Result"]
    else:
        mix_base = nt.nodes.new("ShaderNodeMix")
        mix_base.data_type = 'RGBA'
        mix_base.inputs["A"].default_value = (col_lin[0] * 0.76, col_lin[1] * 0.78, col_lin[2] * 0.80, 1.0)
        mix_base.inputs["B"].default_value = (min(1.0, col_lin[0] * 1.18), min(1.0, col_lin[1] * 1.16), min(1.0, col_lin[2] * 1.15), 1.0)
        nt.links.new(noise_macro.outputs["Fac"], mix_base.inputs["Factor"])
        base_col_socket = mix_base.outputs["Result"]

    # 2. World-Z Vertical Weathering
    z_grad = nt.nodes.new("ShaderNodeMapRange")
    z_grad.inputs["From Min"].default_value = 0.06
    z_grad.inputs["From Max"].default_value = 1.25
    z_grad.clamp = True
    nt.links.new(sep_pos.outputs["Z"], z_grad.inputs["Value"])

    inv_z = nt.nodes.new("ShaderNodeMath")
    inv_z.operation = 'SUBTRACT'
    inv_z.inputs[0].default_value = 1.0
    nt.links.new(z_grad.outputs["Result"], inv_z.inputs[1])

    bot_grime = nt.nodes.new("ShaderNodeMath")
    bot_grime.operation = 'MULTIPLY'
    bot_grime.inputs[1].default_value = 0.30 if style not in ("wood", "ceramic", "machined") else 0.14
    nt.links.new(inv_z.outputs["Value"], bot_grime.inputs[0])

    mix_z_dark = nt.nodes.new("ShaderNodeMix")
    mix_z_dark.data_type = 'RGBA'
    mix_z_dark.inputs["B"].default_value = srgb_rgba((0.10, 0.085, 0.075))
    nt.links.new(bot_grime.outputs["Value"], mix_z_dark.inputs["Factor"])
    nt.links.new(base_col_socket, mix_z_dark.inputs["A"])

    # 3. Rust & Grime Streaks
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
    rust_mask_raw.inputs["From Max"].default_value = 0.78
    rust_mask_raw.clamp = True
    nt.links.new(rust_blend.outputs["Value"], rust_mask_raw.inputs["Value"])

    rust_mask = nt.nodes.new("ShaderNodeMath")
    rust_mask.operation = 'MULTIPLY'
    rust_mask.inputs[1].default_value = rust_amount
    nt.links.new(rust_mask_raw.outputs["Result"], rust_mask.inputs[0])

    mix_rust = nt.nodes.new("ShaderNodeMix")
    mix_rust.data_type = 'RGBA'
    rust_col = srgb_rgba((0.38, 0.17, 0.07))
    if style == "wood":
        rust_col = srgb_rgba((0.56, 0.52, 0.46))
    elif style == "copper":
        rust_col = srgb_rgba((0.24, 0.42, 0.34))  # subtle sea-air patina
    mix_rust.inputs["B"].default_value = rust_col
    nt.links.new(rust_mask.outputs["Value"], mix_rust.inputs["Factor"])
    nt.links.new(mix_z_dark.outputs["Result"], mix_rust.inputs["A"])

    # 4. Edge Wear (for EEVEE preview visual pop)
    bevel_wear = nt.nodes.new("ShaderNodeBevel")
    bevel_wear.samples = 4
    bevel_wear.inputs["Radius"].default_value = 0.015

    bevel_nrm = nt.nodes.new("ShaderNodeBevel")
    bevel_nrm.samples = 4
    bevel_nrm.inputs["Radius"].default_value = 0.006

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

    bare_col = srgb_rgba((0.68, 0.71, 0.75)) if style != "wood" else srgb_rgba((0.68, 0.58, 0.44))
    mix_edge = nt.nodes.new("ShaderNodeMix")
    mix_edge.data_type = 'RGBA'
    mix_edge.inputs["B"].default_value = bare_col
    nt.links.new(edge_mask.outputs["Value"], mix_edge.inputs["Factor"])
    nt.links.new(mix_rust.outputs["Result"], mix_edge.inputs["A"])

    # 5. Cycles Contact Ambient Occlusion (strictly local for rotating/sliding parts!)
    ao_node = nt.nodes.new("ShaderNodeAmbientOcclusion")
    ao_node.samples = 16
    ao_node.only_local = ao_only_local
    ao_node.inputs["Distance"].default_value = 0.34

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
    final_albedo.inputs["Factor"].default_value = 0.76
    nt.links.new(mix_edge.outputs["Result"], final_albedo.inputs["A"])
    nt.links.new(ao_tint.outputs["Result"], final_albedo.inputs["B"])

    # Pure Contact AO + subtle vertical bottom-grime factor for Unity UV1 _DetailAlbedoMap overlay
    ao_with_z = nt.nodes.new("ShaderNodeMath")
    ao_with_z.operation = 'MULTIPLY'
    nt.links.new(ao_contrast.outputs["Result"], ao_with_z.inputs[0])

    if ao_only_local:
        ao_with_z.inputs[1].default_value = 1.0
    else:
        z_ao_factor = nt.nodes.new("ShaderNodeMapRange")
        z_ao_factor.inputs["From Min"].default_value = 0.04
        z_ao_factor.inputs["From Max"].default_value = 0.95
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

    # 6. Metallic & Roughness for Preview BSDF
    bsdf.inputs["Metallic"].default_value = metallic
    bsdf.inputs["Roughness"].default_value = roughness
    nt.links.new(final_albedo.outputs["Result"], bsdf.inputs["Base Color"])

    if style == "ceramic":
        nt.links.new(bevel_nrm.outputs["Normal"], bsdf.inputs["Normal"])
    elif style == "wood":
        bump_node = nt.nodes.new("ShaderNodeBump")
        bump_node.inputs["Strength"].default_value = 0.48
        bump_node.inputs["Distance"].default_value = 0.010
        nt.links.new(noise_wood.outputs["Fac"], bump_node.inputs["Height"])
        nt.links.new(bevel_nrm.outputs["Normal"], bump_node.inputs["Normal"])
        nt.links.new(bump_node.outputs["Normal"], bsdf.inputs["Normal"])
    elif style == "copper":
        bump_node = nt.nodes.new("ShaderNodeBump")
        bump_node.inputs["Strength"].default_value = 0.28
        bump_node.inputs["Distance"].default_value = 0.005
        nt.links.new(noise_coil.outputs["Fac"], bump_node.inputs["Height"])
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
        bump_node.inputs["Strength"].default_value = 0.30 if style == "cast_iron" else 0.18
        bump_node.inputs["Distance"].default_value = 0.008
        nt.links.new(noise_mid.outputs["Fac"], bump_node.inputs["Height"])
        nt.links.new(bevel_nrm.outputs["Normal"], bump_node.inputs["Normal"])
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
    """Crisp single-face [0,1] UV0 warning decal plate (never included in AO UV packing)."""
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


def add_bolt(bm, center, radius=0.015, height=0.014, rot_euler=(0, 0, 0)):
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


def add_hollow_ring_z(bm, center, r_outer, r_inner, height, segs=32):
    cx, cy, cz = center
    z0, z1 = cz - height * 0.5, cz + height * 0.5
    o0, o1, i0, i1 = [], [], [], []
    for k in range(segs):
        ang = 2.0 * math.pi * k / segs
        ca, sa = math.cos(ang), math.sin(ang)
        o0.append(bm.verts.new((cx + r_outer * ca, cy + r_outer * sa, z0)))
        o1.append(bm.verts.new((cx + r_outer * ca, cy + r_outer * sa, z1)))
        i0.append(bm.verts.new((cx + r_inner * ca, cy + r_inner * sa, z0)))
        i1.append(bm.verts.new((cx + r_inner * ca, cy + r_inner * sa, z1)))
    for k in range(segs):
        n = (k + 1) % segs
        bm.faces.new((o0[k], o0[n], o1[n], o1[k]))
        bm.faces.new((i0[n], i0[k], i1[k], i1[n]))
        bm.faces.new((o1[k], o1[n], i1[n], i1[k]))
        bm.faces.new((i0[k], i0[n], o0[n], o0[k]))


def add_hollow_ring_x(bm, center, r_outer, r_inner, width, segs=24):
    cx, cy, cz = center
    x0, x1 = cx - width * 0.5, cx + width * 0.5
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


def add_pipe_chain(bm, points, radius, segs=12, joint_sphere=True):
    for i in range(len(points) - 1):
        add_pipe_segment(bm, points[i], points[i + 1], radius, segs=segs)
    if joint_sphere:
        for i in range(1, len(points) - 1):
            bmesh.ops.create_icosphere(
                bm, subdivisions=2, radius=radius * 1.12,
                matrix=Matrix.Translation(Vector(points[i])),
            )


def bake_ao_map(bake_objs, source_mats):
    """
    Inverted Dual-UV Standard:
      1. Smart-project + average_islands_scale + CONCAVE pack_islands (margin=0.0015)
         for all structural/mechanical objects into one shared 1024x1024 UV atlas.
      2. Bake ONLY 1024x1024 Cycles Contact AO + subtle vertical bottom-grime map
         (`prototype_generator_ao.png`, samples=14, margin=4, ADJACENT_FACES).
      3. Preserve ALL per-material `usemtl` slots for crisp Unity 512+ px/m tileable PBR!
    """
    t0 = time.time()
    print(f"[PrototypeGen] Concave-UV packing {len(bake_objs)} parts into {BAKE_RES}x{BAKE_RES} AO atlas...")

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

    print("[PrototypeGen] Baking Cycles Contact AO + Vertical Grime Atlas (1024x1024, samples=14)...")
    bpy.ops.object.bake(type='EMIT')

    ao_path = os.path.join(OUT_DIR, "prototype_generator_ao.png")
    img_ao.filepath_raw = ao_path
    img_ao.file_format = 'PNG'
    img_ao.save()

    # Restore Principled BSDF surface links for clean Blender EEVEE previews
    for mat in source_mats:
        nt = mat.node_tree
        out = nt.nodes.get("MatOutput")
        bsdf = nt.nodes.get("MainBSDF")
        if out is not None and bsdf is not None:
            nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])

    print(f"[PrototypeGen] Baked Contact AO atlas in {time.time() - t0:.1f}s -> {ao_path}")
    return ao_path


def render_preview(cam_loc, target_loc, out_path):
    scene = bpy.context.scene
    scene.render.engine = 'BLENDER_EEVEE'
    scene.render.resolution_x = 1280
    scene.render.resolution_y = 860
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = 'PNG'
    scene.render.filepath = out_path

    if scene.world is None:
        scene.world = bpy.data.worlds.new("PreviewWorld")
    scene.world.use_nodes = True
    bg = next((n for n in scene.world.node_tree.nodes if n.type == 'BACKGROUND'), None)
    if bg:
        bg.inputs[0].default_value = (0.14, 0.21, 0.29, 1.0)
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


def build_prototype_generator():
    clear_scene()

    # =========================================================================
    # Materials: 10 Baked Structural/Mechanical + 4 Unbaked Dynamic/Decal
    # Temporary `*_LocalAO` variants bake ao_only_local=True on moving parts,
    # then remap cleanly to the canonical `usemtl` names before OBJ export!
    # =========================================================================
    mat_iron = make_stylized_bake_mat("Mat_CastIron", (0.21, 0.23, 0.26), metallic=0.74, roughness=0.46, style="cast_iron", edge_wear_strength=0.74, rust_amount=0.34)
    mat_steel = make_stylized_bake_mat("Mat_WeatheredSteel", (0.48, 0.51, 0.55), metallic=0.80, roughness=0.36, style="metal", edge_wear_strength=0.70, rust_amount=0.32)
    mat_hull = make_stylized_bake_mat("Mat_GenHull", (0.20, 0.39, 0.46), metallic=0.14, roughness=0.44, style="metal", edge_wear_strength=0.80, rust_amount=0.36)
    mat_copper = make_stylized_bake_mat("Mat_CopperCoil", (0.82, 0.44, 0.23), metallic=0.88, roughness=0.28, style="copper", edge_wear_strength=0.40, rust_amount=0.18)
    mat_brass = make_stylized_bake_mat("Mat_Brass", (0.80, 0.62, 0.24), metallic=0.88, roughness=0.26, style="machined", edge_wear_strength=0.42, rust_amount=0.12)
    mat_ceramic = make_stylized_bake_mat("Mat_Ceramic", (0.88, 0.85, 0.78), metallic=0.02, roughness=0.22, style="ceramic", edge_wear_strength=0.06, rust_amount=0.04)
    mat_wood = make_stylized_bake_mat("Mat_WoodTrim", (0.50, 0.33, 0.19), metallic=0.00, roughness=0.84, style="wood", edge_wear_strength=0.28, rust_amount=0.18)
    mat_hazard = make_stylized_bake_mat("Mat_HazardYellow", (0.86, 0.65, 0.12), metallic=0.08, roughness=0.44, style="hazard", edge_wear_strength=0.65, rust_amount=0.26)
    mat_dark = make_stylized_bake_mat("Mat_DarkPanel", (0.14, 0.16, 0.19), metallic=0.22, roughness=0.44, style="metal", edge_wear_strength=0.68, rust_amount=0.22)
    mat_piston = make_stylized_bake_mat("Mat_PistonSteel", (0.76, 0.79, 0.84), metallic=0.92, roughness=0.20, style="machined", edge_wear_strength=0.35, rust_amount=0.05, ao_only_local=True)

    # Temporary moving-part local-AO bake shaders (remapped back to canonical names after baking)
    mat_iron_local = make_stylized_bake_mat("_Tmp_CastIron_LocalAO", (0.21, 0.23, 0.26), metallic=0.74, roughness=0.46, style="cast_iron", edge_wear_strength=0.74, rust_amount=0.30, ao_only_local=True)
    mat_brass_local = make_stylized_bake_mat("_Tmp_Brass_LocalAO", (0.80, 0.62, 0.24), metallic=0.88, roughness=0.26, style="machined", edge_wear_strength=0.42, rust_amount=0.10, ao_only_local=True)

    source_bake_mats = [
        mat_iron, mat_steel, mat_hull, mat_copper, mat_brass,
        mat_ceramic, mat_wood, mat_hazard, mat_dark, mat_piston,
        mat_iron_local, mat_brass_local,
    ]

    # Unbaked runtime-dynamic & crisp UV0 decal materials (kept outside AO UV packing!)
    mat_led = make_simple_mat("Mat_StatusLed", (0.18, 0.96, 0.44), metallic=0.05, roughness=0.16,
                              emission=(0.18, 0.96, 0.44), emission_strength=1.4)
    mat_red = make_simple_mat("Mat_RedTerminal", (0.86, 0.17, 0.14), metallic=0.32, roughness=0.36)
    mat_blue = make_simple_mat("Mat_BlueTerminal", (0.15, 0.44, 0.88), metallic=0.32, roughness=0.36)
    mat_warn_hot = make_simple_mat("Mat_WarningHot", (0.88, 0.52, 0.10), metallic=0.16, roughness=0.48)

    bake_objs = []
    local_ao_remap_pairs = []  # (obj, final_canonical_mat)

    # =========================================================================
    # 1. Heavy Riveted Cast-Iron I-Beam Base Skid (Z: 0.00 .. 0.14)
    #    Footprint X in [-0.56, +0.56], Y in [-0.54, +0.54]
    # =========================================================================
    bm_skid = bmesh.new()
    # Twin longitudinal I-beam rails at X = +/-0.45 (length 1.06m, Y in [-0.53, +0.53])
    for sx in (-0.45, 0.45):
        add_box(bm_skid, (sx, 0.0, 0.015), (0.14, 1.06, 0.030))   # bottom flange
        add_box(bm_skid, (sx, 0.0, 0.125), (0.14, 1.06, 0.030))   # top flange
        add_box(bm_skid, (sx, 0.0, 0.070), (0.056, 1.04, 0.082))  # recessed center web
        # Vertical web stiffener gussets
        for gy in (-0.32, 0.0, 0.32):
            add_box(bm_skid, (sx, gy, 0.070), (0.132, 0.024, 0.082))

    # Rear transverse I-beam cross-member at Y = +0.47 (full height Z: 0.00 .. 0.14)
    add_box(bm_skid, (0.0, 0.47, 0.015), (0.80, 0.12, 0.030))
    add_box(bm_skid, (0.0, 0.47, 0.125), (0.80, 0.12, 0.030))
    add_box(bm_skid, (0.0, 0.47, 0.070), (0.78, 0.050, 0.082))

    # Front transverse I-beam at Y = -0.47: stepped down in center (X in [-0.17, +0.17]) to seat waterproof junction box cleanly!
    add_box(bm_skid, (0.0, -0.47, 0.015), (0.80, 0.12, 0.030))
    add_box(bm_skid, (0.0, -0.47, 0.048), (0.34, 0.11, 0.048))  # recessed center cradle shelf (top Z = 0.072)
    for sx_fb in (-0.285, 0.285):
        add_box(bm_skid, (sx_fb, -0.47, 0.125), (0.23, 0.12, 0.030))
        add_box(bm_skid, (sx_fb, -0.47, 0.070), (0.22, 0.050, 0.082))

    # Solid inner sump floor pan (prevents seeing hollow under-chassis)
    add_box(bm_skid, (0.0, 0.0, 0.070), (0.80, 0.84, 0.10))

    # 4 heavy corner deck anchor lugs & oversized hex bolts
    for sx in (-0.495, 0.495):
        for sy in (-0.475, 0.475):
            add_box(bm_skid, (sx, sy, 0.155), (0.12, 0.12, 0.032))
            add_bolt(bm_skid, (sx, sy, 0.180), radius=0.022, height=0.020)

    # Rear skid perimeter bolts
    for bx in (-0.30, -0.10, 0.10, 0.30):
        add_bolt(bm_skid, (bx, 0.536, 0.070), radius=0.013, height=0.012, rot_euler=(math.pi * 0.5, 0.0, 0.0))

    # Cast-iron clamp straps bolting the driftwood side strips to the I-beam flanks
    for sx_s, sgn in ((-0.538, -1.0), (0.538, 1.0)):
        for sy_c in (-0.30, 0.0, 0.30):
            add_box(bm_skid, (sx_s, sy_c, 0.072), (0.042, 0.036, 0.118))
            add_bolt(bm_skid, (sx_s + sgn * 0.023, sy_c, 0.072), radius=0.010, height=0.009, rot_euler=(0.0, math.pi * 0.5, 0.0))

    bake_objs.append(create_mesh_obj("Gen_BaseSkid", bm_skid, mat_iron, smooth=False, bevel_width=0.005, bevel_segments=1))

    # Driftwood anti-slip side bumper strips along left & right skid flanks (X = +/-0.534)
    bm_wood = bmesh.new()
    for sx_w in (-0.534, 0.534):
        add_box(bm_wood, (sx_w, 0.0, 0.044), (0.034, 0.84, 0.046))
        add_box(bm_wood, (sx_w, 0.0, 0.098), (0.034, 0.84, 0.046))
    # Rear wooden operator toe-bumper plank on rear deck edge
    add_box(bm_wood, (0.0, 0.455, 0.182), (0.72, 0.078, 0.032))
    bake_objs.append(create_mesh_obj("Gen_WoodSideStrips", bm_wood, mat_wood, smooth=False, bevel_width=0.004, bevel_segments=1))

    # Stepped weathered-steel upper deck plate (Z: 0.14 .. 0.185) notched cleanly behind front junction box!
    bm_deck = bmesh.new()
    # Main rear/center deck (Y: -0.36 .. +0.46) leaving front pocket (-0.46 .. -0.36) wide open for junction box
    add_box(bm_deck, (0.0, 0.05, 0.162), (0.94, 0.82, 0.046))
    # Left & right front apron wings flanking the junction box (X in [-0.47..-0.175] and [+0.175..+0.47])
    for sx_w in (-0.322, 0.322):
        add_box(bm_deck, (sx_w, -0.41, 0.162), (0.295, 0.10, 0.046))
    for sx_r in (-0.36, 0.36):
        add_box(bm_deck, (sx_r, 0.0, 0.188), (0.038, 0.84, 0.008))
        for ry in (-0.34, -0.11, 0.11, 0.34):
            add_bolt(bm_deck, (sx_r, ry, 0.194), radius=0.010, height=0.008)
    bake_objs.append(create_mesh_obj("Gen_DeckPlate", bm_deck, mat_steel, smooth=False, bevel_width=0.004, bevel_segments=1))

    # Hazard yellow safety trim plates (front bumper flanking junction box + rear fuel chute lintel)
    bm_haz = bmesh.new()
    add_box(bm_haz, (-0.315, -0.534, 0.072), (0.24, 0.018, 0.088))
    add_box(bm_haz, ( 0.315, -0.534, 0.072), (0.24, 0.018, 0.088))
    # Rear fuel chute upper lintel safety stripe (flush with low-profile chute roof Z = 0.855)
    add_box(bm_haz, (0.0, 0.558, 0.858), (0.48, 0.016, 0.040))
    # Front-upper engine block shoulder warning strip
    add_box(bm_haz, (0.0, -0.378, 0.806), (0.34, 0.016, 0.036))
    bake_objs.append(create_mesh_obj("Gen_HazardTrim", bm_haz, mat_hazard, smooth=False, bevel_width=0.003, bevel_segments=1))

    # =========================================================================
    # 2. Main Industrial Slate-Blue/Teal Ribbed Engine Block & Firebox
    # =========================================================================
    bm_hull = bmesh.new()
    # Stepped lower crankcase skirt (Z: 0.185 .. 0.35)
    add_box(bm_hull, (0.0, 0.02, 0.268), (0.76, 0.76, 0.166))
    # Main ribbed engine block & fuel firebox (Z: 0.35 .. 0.79)
    add_box(bm_hull, (0.0, 0.02, 0.570), (0.70, 0.72, 0.440))
    # Top beveled crown deck shoulder (Z: 0.78 .. 0.83)
    add_box(bm_hull, (0.0, 0.01, 0.805), (0.74, 0.74, 0.052))

    # Horizontal cast cooling ribs on right (-X) and rear (+Y) & upper-left walls
    for rz in (0.42, 0.49, 0.56, 0.63, 0.70):
        add_box(bm_hull, (-0.358, 0.02, rz), (0.024, 0.62, 0.022))
        add_box(bm_hull, (0.0, 0.388, rz), (0.60, 0.024, 0.022))
    for rz in (0.68, 0.74):
        add_box(bm_hull, (0.358, 0.02, rz), (0.024, 0.60, 0.022))

    # Front-right beacon corner pedestal shelf (top flush at Z = 0.850 for beacon!)
    add_box(bm_hull, (-0.34, -0.32, 0.836), (0.16, 0.16, 0.028))
    # Front-left pressure gauge turret boss (flush back at Y = -0.375)
    add_box(bm_hull, (0.30, -0.325, 0.855), (0.16, 0.10, 0.13))
    bake_objs.append(create_mesh_obj("Gen_EngineHull", bm_hull, mat_hull, smooth=False, bevel_width=0.007))

    # =========================================================================
    # 3. Cast-Iron Frame Stanchions, Open Cylinder Head, Alternator Cage,
    #    Front Waterproof Junction Box, Exhaust Elbow & Flapper Cap
    # =========================================================================
    bm_iron = bmesh.new()

    # 4 heavy vertical structural corner columns framing engine block
    for sx in (-0.355, 0.355):
        for sy in (-0.345, 0.375):
            add_box(bm_iron, (sx, sy, 0.51), (0.068, 0.068, 0.65))
            for bz in (0.28, 0.46, 0.64, 0.78):
                sgn_x = -1.0 if sx < 0 else 1.0
                add_bolt(bm_iron, (sx + sgn_x * 0.038, sy, bz), radius=0.011, height=0.010, rot_euler=(0.0, math.pi * 0.5, 0.0))

    # Bolted front flywheel bearing pillow block (Y = -0.36 .. -0.432, centered at (0, -0.40, 0.54))
    add_cyl(bm_iron, (0.0, -0.388, 0.54), 0.155, 0.148, 0.056, segs=24, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    add_cyl(bm_iron, (0.0, -0.422, 0.54), 0.112, 0.104, 0.024, segs=24, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    for k in range(6):
        ang = math.radians(k * 60.0 + 30.0)
        add_bolt(bm_iron, (math.cos(ang) * 0.130, -0.420, 0.54 + math.sin(ang) * 0.130),
                 radius=0.012, height=0.012, rot_euler=(math.pi * 0.5, 0.0, 0.0))

    # --- Open Finned Cast-Iron Cylinder Head (Z: 0.80 .. 0.948, inner bore r=0.092) ---
    # Hollow cylinder barrel (r_outer=0.144, r_inner=0.092)
    add_hollow_ring_z(bm_iron, (0.0, 0.0, 0.874), 0.144, 0.092, 0.148, segs=32)
    # 5 stepped cooling fins around cylinder head
    for i, fz in enumerate((0.832, 0.856, 0.880, 0.904, 0.928)):
        r_fin = 0.205 if i < 4 else 0.192
        add_hollow_ring_z(bm_iron, (0.0, 0.0, fz), r_fin, 0.138, 0.013, segs=32)
    # Top cylinder head bolt flange collar (Z: 0.935 .. 0.948)
    add_hollow_ring_z(bm_iron, (0.0, 0.0, 0.942), 0.172, 0.092, 0.014, segs=32)
    # 8 cylinder head hex studs around perimeter (top Z = 0.958 < BDC piston cap bottom 0.970!)
    for k in range(8):
        ang = math.radians(k * 45.0 + 22.5)
        add_bolt(bm_iron, (math.cos(ang) * 0.148, math.sin(ang) * 0.148, 0.953), radius=0.012, height=0.011)
    # 4 base diagonal cast gussets anchoring cylinder head to engine top deck
    for k in range(4):
        ang = math.radians(k * 90.0 + 45.0)
        add_box(bm_iron, (math.cos(ang) * 0.175, math.sin(ang) * 0.175, 0.840),
                (0.080, 0.032, 0.056), rot_euler=(0.0, 0.0, ang))

    # --- Left-Side (+X) Exposed Alternator Stator End-Bells & Slatted Cage ---
    alt_x, alt_y, alt_z = 0.395, 0.02, 0.49
    # Front & rear cast-iron alternator end bells (Y = -0.20 and Y = +0.24)
    add_cyl(bm_iron, (alt_x, alt_y - 0.215, alt_z), 0.165, 0.155, 0.052, segs=24, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    add_cyl(bm_iron, (alt_x, alt_y + 0.215, alt_z), 0.165, 0.155, 0.052, segs=24, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    # Rear bearing boss cap on alternator
    add_cyl(bm_iron, (alt_x, alt_y + 0.255, alt_z), 0.068, 0.058, 0.032, segs=16, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    # Front pulley/coupling boss on alternator
    add_cyl(bm_iron, (alt_x, alt_y - 0.255, alt_z), 0.068, 0.058, 0.032, segs=16, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    # 6 longitudinal open-cage stator bars (wide open windows reveal copper coils!)
    for k in range(6):
        ang = math.radians(k * 60.0 + 30.0)
        bx = alt_x + math.cos(ang) * 0.156
        bz = alt_z + math.sin(ang) * 0.156
        add_box(bm_iron, (bx, alt_y, bz), (0.022, 0.41, 0.024), rot_euler=(0.0, -ang, 0.0))
    # Central stator banding ring
    add_hollow_ring_y(bm_iron, (alt_x, alt_y, alt_z), 0.164, 0.146, 0.026, segs=24)
    # Heavy alternator cradle feet resting cleanly on steel deck plate (Z = 0.185 .. 0.36)
    for ay_f in (alt_y - 0.15, alt_y + 0.15):
        add_box(bm_iron, (alt_x + 0.03, ay_f, 0.275), (0.14, 0.075, 0.18))
        add_box(bm_iron, (alt_x + 0.03, ay_f, 0.198), (0.18, 0.110, 0.026))
        add_bolt(bm_iron, (alt_x + 0.09, ay_f, 0.218), radius=0.011, height=0.010)
    # Upper insulator mounting crossbar bracket atop alternator (Z = 0.665 .. 0.695)
    add_box(bm_iron, (alt_x + 0.025, alt_y - 0.02, 0.678), (0.11, 0.36, 0.028))
    add_box(bm_iron, (alt_x - 0.020, alt_y - 0.02, 0.678), (0.06, 0.32, 0.044))

    # --- Front Waterproof Electrical Junction Box (Y: -0.36 .. -0.452, Z: 0.072 .. 0.208) ---
    # Sits proudly in the notched front deck pocket; exact terminal centers:
    #   Red (+0.08, -0.45, 0.14), Blue (-0.08, -0.45, 0.14)
    add_box(bm_iron, (0.0, -0.402, 0.140), (0.31, 0.096, 0.136))
    # Top rain-hood overhang lip on junction box (Z = 0.206, clears flywheel bottom Z=0.235!)
    add_box(bm_iron, (0.0, -0.425, 0.205), (0.324, 0.068, 0.014))
    # Cast-iron protective terminal collars around Red (+0.08) and Blue (-0.08)
    for tx in (-0.08, 0.08):
        add_cyl(bm_iron, (tx, -0.454, 0.140), 0.036, 0.033, 0.022, segs=18, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    # 4 junction box faceplate corner bolts
    for cx in (-0.122, 0.122):
        for cz in (0.098, 0.182):
            add_bolt(bm_iron, (cx, -0.458, cz), radius=0.009, height=0.008, rot_euler=(math.pi * 0.5, 0.0, 0.0))

    # --- Exhaust Manifold Cast Flange & Hinged Rain-Flapper Cap (Right-Rear, -X) ---
    ex_x, ex_y = -0.465, 0.265
    # Bolted exhaust flange on right engine wall
    add_box(bm_iron, (-0.365, ex_y, 0.72), (0.034, 0.15, 0.15))
    for dy_b in (-0.05, 0.05):
        for dz_b in (-0.05, 0.05):
            add_bolt(bm_iron, (-0.386, ex_y + dy_b, 0.72 + dz_b), radius=0.010, height=0.010, rot_euler=(0.0, math.pi * 0.5, 0.0))
    # 90-deg heavy cast exhaust elbow out to vertical stack
    add_pipe_chain(bm_iron, [(-0.36, ex_y, 0.72), (ex_x, ex_y, 0.72), (ex_x, ex_y, 0.65)], 0.048, segs=16)
    # Hinged rain-flapper cap atop exhaust stack (Z = 1.298, tilted 18 deg open!)
    add_box(bm_iron, (ex_x + 0.058, ex_y, 1.285), (0.028, 0.030, 0.032))  # hinge knuckle collar
    add_cyl(bm_iron, (ex_x - 0.006, ex_y, 1.312), 0.062, 0.058, 0.012, segs=20,
            rot_euler=(0.0, math.radians(-18.0), 0.0))
    # Counterweight arm extending past hinge
    add_box(bm_iron, (ex_x + 0.075, ex_y, 1.296), (0.085, 0.016, 0.014),
            rot_euler=(0.0, math.radians(-18.0), 0.0))
    add_cyl(bm_iron, (ex_x + 0.110, ex_y, 1.286), 0.016, 0.016, 0.024, segs=10,
            rot_euler=(math.pi * 0.5, 0.0, 0.0))

    # --- Rear Fuel Chute Cast-Iron Support Gussets & Hinge Brackets ---
    for sx_g in (-0.18, 0.18):
        # Clean diagonal support strut tying rear firebox wall (Y=0.39, Z=0.49) to chute underside (Y=0.52, Z=0.625)
        add_box(bm_iron, (sx_g, 0.455, 0.562), (0.030, 0.032, 0.185), rot_euler=(math.radians(-42.0), 0.0, 0.0))
        # Wall anchor pad for strut
        add_box(bm_iron, (sx_g, 0.396, 0.505), (0.052, 0.022, 0.056))
        # Hinge pivot knuckles at top of chute opening (Z = 0.824)
        add_cyl(bm_iron, (sx_g, 0.542, 0.824), 0.016, 0.016, 0.034, segs=12, rot_euler=(0.0, math.pi * 0.5, 0.0))
    # Hinge rod spanning across top of fuel chute
    add_cyl(bm_iron, (0.0, 0.542, 0.824), 0.009, 0.009, 0.46, segs=10, rot_euler=(0.0, math.pi * 0.5, 0.0))

    bake_objs.append(create_mesh_obj("Gen_FrameDetails", bm_iron, mat_iron, smooth=False, bevel_width=0.003, bevel_segments=1))

    # =========================================================================
    # 4. Exposed Copper Alternator Stator Coils & High-Current Busbar
    # =========================================================================
    bm_copper = bmesh.new()
    # Core drum inside alternator cage
    add_cyl(bm_copper, (alt_x, alt_y, alt_z), 0.126, 0.126, 0.38, segs=24, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    # 9 distinct wound copper stator coil bands along Y
    for i in range(9):
        cy = alt_y - 0.16 + i * 0.040
        add_cyl(bm_copper, (alt_x, cy, alt_z), 0.146, 0.146, 0.028, segs=28, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    # 6 axial copper field-coil lobes visible between the cast-iron cage ribs
    for k in range(6):
        ang = math.radians(k * 60.0)
        cx = alt_x + math.cos(ang) * 0.136
        cz = alt_z + math.sin(ang) * 0.136
        add_box(bm_copper, (cx, alt_y, cz), (0.028, 0.34, 0.048), rot_euler=(0.0, -ang, 0.0))

    # High-current copper busbar jumper: rear insulator -> front insulator -> down front-left into junction box!
    add_pipe_chain(bm_copper, [
        (alt_x + 0.025, alt_y + 0.09, 0.64),
        (alt_x + 0.025, alt_y + 0.09, 0.845),
        (alt_x + 0.025, alt_y - 0.13, 0.845),
        (alt_x + 0.025, -0.34, 0.845),
        (alt_x + 0.025, -0.38, 0.72),
        (alt_x + 0.025, -0.38, 0.25),
        (0.08, -0.395, 0.25),
    ], 0.013, segs=12)
    # Second return copper lead from alternator front bell to blue terminal bushing
    add_pipe_chain(bm_copper, [
        (alt_x - 0.01, -0.21, 0.38),
        (alt_x - 0.01, -0.365, 0.38),
        (alt_x - 0.01, -0.365, 0.255),
        (-0.08, -0.395, 0.255),
    ], 0.011, segs=10)
    bake_objs.append(create_mesh_obj("Gen_CopperAlternator", bm_copper, mat_copper, smooth=True))

    # =========================================================================
    # 5. Ribbed Porcelain Ceramic Standoff Insulators & Terminal Bushings
    # =========================================================================
    bm_cer = bmesh.new()
    # 2 heavy high-voltage ribbed porcelain standoff insulators atop alternator bracket
    for iy in (alt_y - 0.13, alt_y + 0.09):
        ix = alt_x + 0.025
        add_cyl(bm_cer, (ix, iy, 0.760), 0.022, 0.020, 0.135, segs=18)
        for sz in (0.715, 0.748, 0.781, 0.814):
            add_cyl(bm_cer, (ix, iy, sz), 0.044, 0.032, 0.018, segs=20)
    # 2 ceramic feed-through bushings entering top of front junction box
    for tx in (-0.08, 0.08):
        add_cyl(bm_cer, (tx, -0.395, 0.232), 0.022, 0.019, 0.042, segs=16)
        add_cyl(bm_cer, (tx, -0.395, 0.236), 0.029, 0.025, 0.012, segs=16)
    bake_objs.append(create_mesh_obj("Gen_CeramicInsulators", bm_cer, mat_ceramic, smooth=True))

    # =========================================================================
    # 6. Weathered-Steel Exhaust Stack, Rear Fuel Conveyor Chute & Hatches
    # =========================================================================
    bm_steel = bmesh.new()

    # --- Side Exhaust Stack & Silencer Drum (Right-Rear, X=-0.465, Y=+0.265) ---
    add_cyl(bm_steel, (ex_x, ex_y, 0.785), 0.046, 0.046, 0.18, segs=20)
    # Lower flared cone into muffler drum
    add_cyl(bm_steel, (ex_x, ex_y, 0.885), 0.046, 0.084, 0.045, segs=24)
    # Main cylindrical muffler drum (Z: 0.905 .. 1.115)
    add_cyl(bm_steel, (ex_x, ex_y, 1.010), 0.084, 0.084, 0.210, segs=24)
    # Upper flared cone out of muffler drum
    add_cyl(bm_steel, (ex_x, ex_y, 1.135), 0.084, 0.048, 0.045, segs=24)
    # Upper tailpipe rising to Z = 1.298
    add_cyl(bm_steel, (ex_x, ex_y, 1.225), 0.048, 0.050, 0.145, segs=20)
    # Top flared exhaust lip ring
    add_hollow_ring_z(bm_steel, (ex_x, ex_y, 1.294), 0.058, 0.044, 0.014, segs=20)
    # Exhaust bracing strut to engine block
    add_box(bm_steel, (-0.395, ex_y, 0.81), (0.14, 0.026, 0.036))

    # --- Rear Fuel Conveyor Inlet Chute (EXACT match to AutoPort_FuelIn: (0, +0.56, 0.65)) ---
    # Flush-height bolted rear mounting flange plate against firebox wall (Z: 0.58 .. 0.84, flush with engine deck!)
    add_box(bm_steel, (0.0, 0.392, 0.715), (0.54, 0.026, 0.28))
    for bx in (-0.23, -0.08, 0.08, 0.23):
        for bz in (0.60, 0.83):
            add_bolt(bm_steel, (bx, 0.409, bz), radius=0.010, height=0.009, rot_euler=(math.pi * 0.5, 0.0, 0.0))

    # Hollow rectangular steel fuel chute throat (Y: +0.40 .. +0.555, floor top flush at Z=0.65m!)
    chute_inner_w = 0.40
    chute_clear_h = 0.185
    chute_wall_t = 0.028
    chute_y_mid = 0.476
    chute_len = 0.156
    # Floor pan (top surface at EXACT Z = 0.650m!)
    add_box(bm_steel, (0.0, chute_y_mid, 0.650 - chute_wall_t * 0.5),
            (chute_inner_w + chute_wall_t * 2.0, chute_len, chute_wall_t))
    # Flared intake guide apron lip extending cleanly to Y = +0.562 at Z = 0.642
    add_box(bm_steel, (0.0, 0.554, 0.642), (chute_inner_w + 0.07, 0.026, 0.024),
            rot_euler=(math.radians(-10.0), 0.0, 0.0))
    # Top roof plate (Z = 0.835 .. 0.863, integrated smoothly with engine top deck Z = 0.83!)
    add_box(bm_steel, (0.0, chute_y_mid, 0.650 + chute_clear_h + chute_wall_t * 0.5),
            (chute_inner_w + chute_wall_t * 2.0, chute_len, chute_wall_t))
    # Left & right side chute walls
    for sx_w in (-chute_inner_w * 0.5 - chute_wall_t * 0.5, chute_inner_w * 0.5 + chute_wall_t * 0.5):
        add_box(bm_steel, (sx_w, chute_y_mid, 0.650 + chute_clear_h * 0.5),
                (chute_wall_t, chute_len, chute_clear_h))
    # Outer flanged collar rim at Y = +0.548
    add_box(bm_steel, (0.0, 0.548, 0.864), (0.49, 0.024, 0.032))
    for sx_c in (-0.230, 0.230):
        add_box(bm_steel, (sx_c, 0.548, 0.742), (0.034, 0.024, 0.245))

    # Hinged steel fuel intake flap hanging from top hinge (Z=0.824, Y=+0.542), angled 18 deg inward!
    flap_ang = math.radians(18.0)
    flap_h = 0.148
    flap_cy = 0.535 - math.sin(flap_ang) * (flap_h * 0.5)
    flap_cz = 0.824 - math.cos(flap_ang) * (flap_h * 0.5)
    add_box(bm_steel, (0.0, flap_cy, flap_cz), (0.375, 0.016, flap_h), rot_euler=(flap_ang, 0.0, 0.0))
    # Horizontal stiffening rib & lower weight bar on flap face
    add_box(bm_steel, (0.0, flap_cy + 0.011, flap_cz - 0.034), (0.35, 0.015, 0.022), rot_euler=(flap_ang, 0.0, 0.0))

    # --- Bolted Side & Rear Inspection Cover Plates ---
    # Right (-X) crankcase inspection cover (seats Gen_Decal_Hot cleanly at X = -0.390!)
    add_box(bm_steel, (-0.372, -0.04, 0.59), (0.022, 0.34, 0.28))
    for iy in (-0.18, 0.10):
        for iz in (0.48, 0.70):
            add_bolt(bm_steel, (-0.387, iy, iz), radius=0.010, height=0.010, rot_euler=(0.0, math.pi * 0.5, 0.0))
    # Rear lower firebox ash-cleanout service hatch
    add_box(bm_steel, (0.0, 0.392, 0.34), (0.40, 0.024, 0.22))
    for ix in (-0.16, 0.16):
        for iz in (0.26, 0.42):
            add_bolt(bm_steel, (ix, 0.408, iz), radius=0.010, height=0.010, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    # Service door latch bar
    add_box(bm_steel, (0.0, 0.412, 0.34), (0.14, 0.018, 0.028))

    bake_objs.append(create_mesh_obj("Gen_SteelExhaustAndChute", bm_steel, mat_steel, smooth=False, bevel_width=0.003, bevel_segments=1))

    # =========================================================================
    # 7. Brass Fuel Manifold, Regulator, Valve Handwheel, Pipe Unions & Clamps
    # =========================================================================
    bm_brass = bmesh.new()

    # Brass fuel supply manifold along right (-X) flank up to cylinder head injector (hugs deck at Z=0.838)
    add_pipe_chain(bm_brass, [
        (-0.36, 0.22, 0.36),
        (-0.425, 0.22, 0.36),
        (-0.425, -0.22, 0.36),
        (-0.425, -0.22, 0.838),
        (-0.15, -0.09, 0.845),
    ], 0.017, segs=12)
    # Hex pipe union fittings along fuel manifold
    for ux, uy, uz, urot in [
        (-0.425, 0.10, 0.36, (math.pi * 0.5, 0.0, 0.0)),
        (-0.425, -0.10, 0.36, (math.pi * 0.5, 0.0, 0.0)),
        (-0.425, -0.22, 0.62, (0.0, 0.0, 0.0)),
        (-0.24, -0.135, 0.855, (0.0, math.pi * 0.5, -0.45)),
    ]:
        add_cyl(bm_brass, (ux, uy, uz), 0.026, 0.026, 0.028, segs=6, rot_euler=urot)

    # Brass cylindrical fuel sediment bowl / pressure regulator
    add_cyl(bm_brass, (-0.425, -0.17, 0.425), 0.040, 0.036, 0.105, segs=18)
    add_cyl(bm_brass, (-0.425, -0.17, 0.484), 0.044, 0.044, 0.016, segs=6)

    # Classic spoked brass shutoff valve handwheel at (-0.47, 0.00, 0.36)
    vw_x, vw_y, vw_z = -0.478, 0.00, 0.36
    add_cyl(bm_brass, (-0.452, vw_y, vw_z), 0.014, 0.014, 0.056, segs=12, rot_euler=(0.0, math.pi * 0.5, 0.0))
    add_hollow_ring_x(bm_brass, (vw_x, vw_y, vw_z), 0.068, 0.052, 0.016, segs=22)
    for k in range(4):
        ang = math.radians(k * 90.0 + 45.0)
        add_box(bm_brass, (vw_x, vw_y + math.cos(ang) * 0.030, vw_z + math.sin(ang) * 0.030),
                (0.012, 0.056, 0.012), rot_euler=(ang, 0.0, 0.0))
    add_cyl(bm_brass, (vw_x - 0.010, vw_y, vw_z), 0.018, 0.015, 0.016, segs=6, rot_euler=(0.0, math.pi * 0.5, 0.0))

    # Brass terminal cap nuts atop the 2 ceramic standoff insulators
    for iy in (alt_y - 0.13, alt_y + 0.09):
        add_cyl(bm_brass, (alt_x + 0.025, iy, 0.842), 0.024, 0.022, 0.026, segs=6)
        add_cyl(bm_brass, (alt_x + 0.025, iy, 0.862), 0.014, 0.012, 0.018, segs=10)

    # Brass cable gland locknuts on top of front junction box
    for tx in (-0.08, 0.08):
        add_cyl(bm_brass, (tx, -0.395, 0.214), 0.026, 0.026, 0.014, segs=6)

    # Brass muffler mounting clamp bands
    for cz in (0.935, 1.085):
        add_hollow_ring_z(bm_brass, (ex_x, ex_y, cz), 0.091, 0.082, 0.022, segs=24)

    # Brass pressure gauge impulse tube from gauge turret down to cylinder block
    add_pipe_chain(bm_brass, [
        (0.30, -0.34, 0.78),
        (0.30, -0.34, 0.84),
        (0.18, -0.22, 0.84),
        (0.14, -0.10, 0.855),
    ], 0.010, segs=10)

    # Knurled brass oil filler cap on top-rear engine deck
    add_cyl(bm_brass, (0.22, 0.23, 0.848), 0.042, 0.040, 0.036, segs=16)
    add_cyl(bm_brass, (0.22, 0.23, 0.872), 0.024, 0.022, 0.016, segs=6)

    bake_objs.append(create_mesh_obj("Gen_BrassFittings", bm_brass, mat_brass, smooth=True))

    # =========================================================================
    # 8. Dark Recessed Panels, Cylinder Bore Liner, Firebox Throat & Heat Shield
    # =========================================================================
    bm_dark = bmesh.new()
    # Front waterproof junction box recessed faceplate
    add_box(bm_dark, (0.0, -0.451, 0.140), (0.268, 0.012, 0.104))
    # Dark interior cylinder bore sleeve & deep bottom plug (clean dark cavity around piston rod!)
    add_hollow_ring_z(bm_dark, (0.0, 0.0, 0.825), 0.094, 0.086, 0.22, segs=24)
    add_cyl(bm_dark, (0.0, 0.0, 0.68), 0.092, 0.092, 0.04, segs=20)
    # Dark recessed rear firebox throat backing behind hinged fuel chute flap
    add_box(bm_dark, (0.0, 0.408, 0.742), (0.39, 0.018, 0.180))
    # Front-upper engine intake louver panel & slats (above flywheel arc, Y = -0.358)
    add_box(bm_dark, (0.0, -0.355, 0.74), (0.30, 0.018, 0.11))
    for lz in (0.705, 0.730, 0.755, 0.780):
        add_box(bm_dark, (0.0, -0.365, lz), (0.28, 0.018, 0.010), rot_euler=(math.radians(22.0), 0.0, 0.0))
    # Exhaust muffler outer heat-shield wrap band (rear/outer half)
    add_hollow_ring_z(bm_dark, (ex_x, ex_y, 1.010), 0.096, 0.089, 0.125, segs=24)
    bake_objs.append(create_mesh_obj("Gen_DarkPanels", bm_dark, mat_dark, smooth=False, bevel_width=0.002, bevel_segments=1))

    # Machined steel drive axle stub protruding from bearing block into flywheel hub
    bm_axle = bmesh.new()
    add_cyl(bm_axle, (0.0, -0.442, 0.54), 0.046, 0.046, 0.095, segs=20, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    bake_objs.append(create_mesh_obj("Gen_ShaftStub", bm_axle, mat_piston, smooth=True))

    # =========================================================================
    # 9. Reusable Common Parts: Analog Pressure Gauge & Caged Status Beacon
    # =========================================================================
    part_mat_remap = {
        "Mat_PartIron": mat_iron,
        "Mat_PartDark": mat_dark,
        "Mat_PartBrass": mat_brass,
        "Mat_PartDial": mat_ceramic,
        "Mat_PartRed": mat_red,
        "Mat_StatusLed": mat_led,
    }

    # 9A. Analog Pressure Gauge on front-left shoulder facing forward (-Y)
    gauge_baked, _gauge_dyn = append_common_part(
        "gauge_round_analog.blend",
        "Gen_PressureGauge",
        location=(0.30, -0.375, 0.855),
        rotation_euler=(0.0, 0.0, 0.0),
        scale=(1.22, 1.22, 1.22),
        material_remap={
            "Mat_PartIron": mat_dark,
            "Mat_PartBrass": mat_brass,
            "Mat_PartDial": mat_ceramic,
            "Mat_PartRed": mat_red,
        },
        fallback_mat=mat_iron,
        distort=0.25,
        seed=204,
        pin_plane="back",
        unbaked_mat_names={"Mat_PartRed"},
    )
    bake_objs.extend(gauge_baked)

    # 9B. Caged Warning Beacon at (-0.34, -0.32, 0.85) -> Lens centered at (-0.34, -0.32, ~0.96)!
    beacon_baked, beacon_dyn = append_common_part(
        "beacon_warning_light.blend",
        "Gen_Beacon",
        location=(-0.34, -0.32, 0.850),
        rotation_euler=(0.0, 0.0, 0.0),
        scale=(1.0, 1.0, 1.0),
        material_remap=part_mat_remap,
        fallback_mat=mat_iron,
        distort=0.20,
        seed=205,
        pin_plane="bottom",
        unbaked_mat_names={"Mat_StatusLed"},
    )
    bake_objs.extend(beacon_baked)
    for dobj in beacon_dyn:
        if dobj.name.endswith("Beacon_Lens"):
            dobj.name = "Gen_StatusLed"

    # =========================================================================
    # 10. ANIMATED PART 1: Heavy 6-Spoke Cast-Iron Flywheel Rotor & Brass Hub
    #     Exact Pivot: Blender (0.0, -0.48, 0.54) -> Unity (0.0, 0.54, +0.48)
    #     Radius 0.305m -> Z_min = 0.235m > junction box top 0.215m (ZERO clipping!)
    # =========================================================================
    rot_c = (0.0, -0.48, 0.54)
    bm_rotor = bmesh.new()
    # Heavy outer cast-iron flywheel rim (R_out=0.305, R_in=0.235, depth=0.084)
    add_hollow_ring_y(bm_rotor, rot_c, 0.305, 0.235, 0.084, segs=36)
    # Stepped recessed inner rim shoulder (R_out=0.246, R_in=0.214, depth=0.056)
    add_hollow_ring_y(bm_rotor, rot_c, 0.246, 0.214, 0.056, segs=36)
    # 12 perimeter cooling/grip lugs around outer rim edge
    for k in range(12):
        ang = math.radians(k * 30.0)
        lx = rot_c[0] + math.cos(ang) * 0.304
        lz = rot_c[2] + math.sin(ang) * 0.304
        add_box(bm_rotor, (lx, rot_c[1], lz), (0.014, 0.072, 0.022), rot_euler=(0.0, -ang, 0.0))
    # Central cast-iron flywheel hub barrel
    add_cyl(bm_rotor, rot_c, 0.096, 0.096, 0.098, segs=24, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    # 6 heavy chamfered radial spokes (with subtle cooling-fan flange profile)
    for k in range(6):
        ang = math.radians(k * 60.0)
        sx = rot_c[0] + math.cos(ang) * 0.158
        sz = rot_c[2] + math.sin(ang) * 0.158
        add_box(bm_rotor, (sx, rot_c[1], sz), (0.165, 0.044, 0.048), rot_euler=(0.0, -ang, 0.0))
        # Center spine rib on each spoke
        add_box(bm_rotor, (sx, rot_c[1] - 0.022, sz), (0.145, 0.014, 0.022), rot_euler=(0.0, -ang, 0.0))
    # Asymmetric lower counterweight balance block (makes spinning motion super readable!)
    add_box(bm_rotor, (rot_c[0], rot_c[1], rot_c[2] - 0.200), (0.165, 0.068, 0.054))

    obj_rotor = create_mesh_obj("Gen_RotorAssembly", bm_rotor, mat_iron_local, smooth=False, bevel_width=0.004, bevel_segments=1)
    bake_objs.append(obj_rotor)
    local_ao_remap_pairs.append((obj_rotor, mat_iron))

    # Brass hub cap, spinner nut, hub bolts & 6 rim counterweight bolts (reparent together with Gen_RotorAssembly!)
    bm_rotor_brass = bmesh.new()
    # Stepped brass front hub cap (Y = -0.528 .. -0.548)
    add_cyl(bm_rotor_brass, (rot_c[0], rot_c[1] - 0.054, rot_c[2]), 0.076, 0.066, 0.024, segs=24, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    # Oversized central hex spinner nut
    add_cyl(bm_rotor_brass, (rot_c[0], rot_c[1] - 0.070, rot_c[2]), 0.034, 0.030, 0.020, segs=6, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    # 6 brass hub flange bolts
    for k in range(6):
        ang = math.radians(k * 60.0 + 30.0)
        bx = rot_c[0] + math.cos(ang) * 0.054
        bz = rot_c[2] + math.sin(ang) * 0.054
        add_bolt(bm_rotor_brass, (bx, rot_c[1] - 0.066, bz), radius=0.009, height=0.010, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    # 6 brass rim counterweight bolts around flywheel face
    for k in range(6):
        ang = math.radians(k * 60.0 + 30.0)
        bx = rot_c[0] + math.cos(ang) * 0.268
        bz = rot_c[2] + math.sin(ang) * 0.268
        add_bolt(bm_rotor_brass, (bx, rot_c[1] - 0.045, bz), radius=0.016, height=0.016, rot_euler=(math.pi * 0.5, 0.0, 0.0))
        add_bolt(bm_rotor_brass, (bx, rot_c[1] + 0.045, bz), radius=0.016, height=0.016, rot_euler=(math.pi * 0.5, 0.0, 0.0))

    obj_rotor_brass = create_mesh_obj("Gen_RotorHubBrass", bm_rotor_brass, mat_brass_local, smooth=False, bevel_width=0.002, bevel_segments=1)
    bake_objs.append(obj_rotor_brass)
    local_ao_remap_pairs.append((obj_rotor_brass, mat_brass))

    # =========================================================================
    # 11. ANIMATED PART 2: Gleaming Machined Steel Piston Rod + Ribbed Brass Crosshead Cap
    #     Exact Pivot: Blender (0.0, 0.0, 1.02) -> Unity (0.0, 1.02, 0.0)
    #     Stroke +/-0.14m along Z:
    #       - Rod Z in [0.72, 1.11]: at TDC (+0.14) bottom=0.86 (8.5cm inside bore Z=0.945!)
    #       - Cap Z in [1.11, 1.22]: at BDC (-0.14) bottom=0.97 > cylinder studs 0.958!
    #                                at TDC (+0.14) top=1.36m!
    # =========================================================================
    bm_piston = bmesh.new()
    # Gleaming machined steel piston rod (Z: 0.72 .. 1.11, radius 0.064 < bore 0.086!)
    add_cyl(bm_piston, (0.0, 0.0, 0.915), 0.064, 0.064, 0.390, segs=24)
    # 3 machined compression / scraper rings (radius 0.076 < bore 0.086!)
    for rz in (0.990, 1.026, 1.062):
        add_cyl(bm_piston, (0.0, 0.0, rz), 0.076, 0.076, 0.015, segs=24)
    # Upper stepped wrist-collar shoulder (Z: 1.088 .. 1.112)
    add_cyl(bm_piston, (0.0, 0.0, 1.100), 0.083, 0.083, 0.024, segs=24)
    obj_piston = create_mesh_obj("Gen_PistonAssembly", bm_piston, mat_piston, smooth=True)
    bake_objs.append(obj_piston)

    # Heavy ribbed brass crosshead hammer cap (reparent together with Gen_PistonAssembly!)
    bm_pcap = bmesh.new()
    # Lower stepped skirt flange (Z: 1.110 .. 1.132)
    add_cyl(bm_pcap, (0.0, 0.0, 1.121), 0.138, 0.148, 0.022, segs=24)
    # Main heavy ribbed hammer crown (Z: 1.132 .. 1.186)
    add_cyl(bm_pcap, (0.0, 0.0, 1.159), 0.156, 0.152, 0.054, segs=24)
    # 8 chunky radial stiffening ribs around hammer crown perimeter
    for k in range(8):
        ang = math.radians(k * 45.0)
        rx = math.cos(ang) * 0.154
        ry = math.sin(ang) * 0.154
        add_box(bm_pcap, (rx, ry, 1.159), (0.028, 0.022, 0.050), rot_euler=(0.0, 0.0, ang))
    # Upper stepped dome cap (Z: 1.186 .. 1.202)
    add_cyl(bm_pcap, (0.0, 0.0, 1.194), 0.108, 0.094, 0.016, segs=24)
    # Chunky central hex cap locknut & 4 perimeter flange bolts
    add_cyl(bm_pcap, (0.0, 0.0, 1.211), 0.038, 0.034, 0.020, segs=6)
    for k in range(4):
        ang = math.radians(k * 90.0 + 45.0)
        add_bolt(bm_pcap, (math.cos(ang) * 0.118, math.sin(ang) * 0.118, 1.192), radius=0.012, height=0.012)

    obj_pcap = create_mesh_obj("Gen_PistonCap", bm_pcap, mat_brass_local, smooth=False, bevel_width=0.003, bevel_segments=1)
    bake_objs.append(obj_pcap)
    local_ao_remap_pairs.append((obj_pcap, mat_brass))

    # =========================================================================
    # 12. Unbaked Front Electrical Terminal Posts & High-Temp Warning Decal
    #     Exact Wire Anchors:
    #       Red  : Blender (+0.08, -0.45, 0.14) -> Unity (-0.08, 0.14, +0.45)
    #       Blue : Blender (-0.08, -0.45, 0.14) -> Unity (+0.08, 0.14, +0.45)
    # =========================================================================
    bm_red = bmesh.new()
    add_cyl(bm_red, (0.08, -0.464, 0.14), 0.024, 0.024, 0.044, segs=18, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    add_cyl(bm_red, (0.08, -0.488, 0.14), 0.028, 0.024, 0.014, segs=12, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    create_mesh_obj("Gen_RedTerminal", bm_red, mat_red, smooth=True)

    bm_blue = bmesh.new()
    add_cyl(bm_blue, (-0.08, -0.464, 0.14), 0.024, 0.024, 0.044, segs=18, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    add_cyl(bm_blue, (-0.08, -0.488, 0.14), 0.028, 0.024, 0.014, segs=12, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    create_mesh_obj("Gen_BlueTerminal", bm_blue, mat_blue, smooth=True)

    # High-temperature warning decal plate mounted on right (-X) inspection cover (clean [0,1] UV0!)
    create_decal_plate(
        "Gen_Decal_Hot",
        center=(-0.389, -0.04, 0.59),
        width=0.24,
        height=0.18,
        thickness=0.010,
        rot_euler=(math.radians(2.0), 0.0, -math.pi * 0.5),
        mat=mat_warn_hot,
    )

    # =========================================================================
    # 13. Cycles Contact AO Bake -> Remap LocalAO Temp Mats -> Export .blend/.obj
    # =========================================================================
    bake_ao_map(bake_objs, source_bake_mats)

    # Remap temporary ao_only_local shaders back to exact canonical `usemtl` names before export!
    for obj, canonical_mat in local_ao_remap_pairs:
        obj.data.materials[0] = canonical_mat
    for tmp_mat in (mat_iron_local, mat_brass_local):
        bpy.data.materials.remove(tmp_mat, do_unlink=True)

    blend_path = os.path.join(OUT_DIR, "prototype_generator.blend")
    obj_path = os.path.join(OUT_DIR, "prototype_generator.obj")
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

    # Summary diagnostics: exact bounds, parts, materials, triangle count
    total_tris = 0
    mesh_objs = [o for o in bpy.context.scene.objects if o.type == 'MESH']
    min_b = Vector((1e9, 1e9, 1e9))
    max_b = Vector((-1e9, -1e9, -1e9))
    used_mats = set()
    print("=== Prototype Generator Export Summary ===")
    for o in sorted(mesh_objs, key=lambda x: x.name):
        tris = sum(max(0, len(p.vertices) - 2) for p in o.data.polygons)
        total_tris += tris
        mname = o.data.materials[0].name if len(o.data.materials) > 0 and o.data.materials[0] else "NONE"
        used_mats.add(mname)
        for v in o.data.vertices:
            co = o.matrix_world @ v.co
            min_b.x, min_b.y, min_b.z = min(min_b.x, co.x), min(min_b.y, co.y), min(min_b.z, co.z)
            max_b.x, max_b.y, max_b.z = max(max_b.x, co.x), max(max_b.y, co.y), max(max_b.z, co.z)
        print(f"  PART: {o.name:<34} | MAT: {mname:<20} | TRIS: {tris}")
    print(f"TOTAL PARTS: {len(mesh_objs)} | TOTAL TRIS: {total_tris}")
    print(f"BOUNDS (Blender): X=[{min_b.x:.3f}, {max_b.x:.3f}], Y=[{min_b.y:.3f}, {max_b.y:.3f}], Z=[{min_b.z:.3f}, {max_b.z:.3f}]")
    print(f"USED MATERIALS ({len(used_mats)}): {sorted(used_mats)}")

    # Studio 3-point sunlit lighting for crisp hero & rear previews
    for lname, lloc, lrot, energy, lcol in [
        ("KeySun", (3.5, -4.5, 5.0), (math.radians(48), 0.0, math.radians(38)), 3.6, (1.0, 0.96, 0.88)),
        ("FillSun", (-4.5, -2.5, 3.5), (math.radians(55), 0.0, math.radians(-55)), 1.6, (0.76, 0.88, 1.0)),
        ("RimSun", (0.0, 5.0, 4.0), (math.radians(130), 0.0, 0.0), 1.5, (0.95, 0.90, 0.85)),
    ]:
        ldata = bpy.data.lights.new(lname, type='SUN')
        ldata.energy = energy
        ldata.color = lcol
        lobj = bpy.data.objects.new(lname, ldata)
        bpy.context.collection.objects.link(lobj)
        lobj.location = Vector(lloc)
        lobj.rotation_euler = Euler(lrot, 'XYZ')

    # Hero preview: Front-Right 3/4 view showing flywheel, terminals, gauge, beacon, exhaust, brass manifold & decal
    render_preview((-1.85, -2.25, 1.48), (0.0, 0.0, 0.58), os.path.join(OUT_DIR, "preview_hero.png"))
    # Rear preview: Rear-Left 3/4 view showing rear fuel chute, copper alternator coils, ceramic insulators & piston
    render_preview((1.90, 2.25, 1.48), (0.0, 0.0, 0.58), os.path.join(OUT_DIR, "preview_rear.png"))
    print("[PrototypeGen] Rendered preview_hero.png and preview_rear.png")


if __name__ == "__main__":
    build_prototype_generator()
