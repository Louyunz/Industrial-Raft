import bpy
import bmesh
import math
import os
import time
from mathutils import Vector, Matrix, Euler

OUT_DIR = r"C:\Users\77578\.gemini\antigravity\scratch\Industrial Raft\assets\models\electric_engine"
os.makedirs(OUT_DIR, exist_ok=True)

BAKE_RES = 1024
AXLE_Z = 0.74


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


def make_simple_mat(name, color, metallic=0.15, roughness=0.45, emission=None, emission_strength=0.0):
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
    roughness=0.50,
    style="metal",
    edge_wear_strength=0.68,
    rust_amount=0.32,
    ao_only_local=False,
):
    """
    Build a Raft-authentic stylized PBR procedural shader for Cycles Contact AO baking
    and rich Blender studio previews.
    Exposes 'OUT_AO' socket for 1024x1024 Cycles Contact AO + subtle bottom grime baking.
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
    noise_macro.inputs["Scale"].default_value = 2.6 if style != "wood" else 5.2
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

    map_drip = nt.nodes.new("ShaderNodeMapping")
    map_drip.inputs["Scale"].default_value = (9.0, 9.0, 1.8)
    nt.links.new(geom.outputs["Position"], map_drip.inputs["Vector"])
    noise_drip = nt.nodes.new("ShaderNodeTexNoise")
    noise_drip.inputs["Scale"].default_value = 1.6
    noise_drip.inputs["Detail"].default_value = 6.0
    noise_drip.inputs["Roughness"].default_value = 0.65
    nt.links.new(map_drip.outputs["Vector"], noise_drip.inputs["Vector"])

    col_lin = (_s2l(color[0]), _s2l(color[1]), _s2l(color[2]))

    # 1. Base Albedo Pattern
    if style == "hazard":
        add_xy = nt.nodes.new("ShaderNodeMath")
        add_xy.operation = 'ADD'
        nt.links.new(sep_pos.outputs["X"], add_xy.inputs[0])
        nt.links.new(sep_pos.outputs["Y"], add_xy.inputs[1])

        add_xyz = nt.nodes.new("ShaderNodeMath")
        add_xyz.operation = 'ADD'
        nt.links.new(add_xy.outputs["Value"], add_xyz.inputs[0])
        nt.links.new(sep_pos.outputs["Z"], add_xyz.inputs[1])

        mul_freq = nt.nodes.new("ShaderNodeMath")
        mul_freq.operation = 'MULTIPLY'
        mul_freq.inputs[1].default_value = 4.6
        nt.links.new(add_xyz.outputs["Value"], mul_freq.inputs[0])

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
        map_wood.inputs["Scale"].default_value = (14.0, 1.8, 12.0)
        nt.links.new(geom.outputs["Position"], map_wood.inputs["Vector"])
        noise_wood = nt.nodes.new("ShaderNodeTexNoise")
        noise_wood.inputs["Scale"].default_value = 3.2
        noise_wood.inputs["Detail"].default_value = 8.0
        noise_wood.inputs["Distortion"].default_value = 0.65
        nt.links.new(map_wood.outputs["Vector"], noise_wood.inputs["Vector"])

        mix_base = nt.nodes.new("ShaderNodeMix")
        mix_base.data_type = 'RGBA'
        mix_base.inputs["A"].default_value = (col_lin[0] * 0.54, col_lin[1] * 0.50, col_lin[2] * 0.44, 1.0)
        mix_base.inputs["B"].default_value = (min(1.0, col_lin[0] * 1.28), min(1.0, col_lin[1] * 1.22), min(1.0, col_lin[2] * 1.14), 1.0)
        nt.links.new(noise_wood.outputs["Fac"], mix_base.inputs["Factor"])
        base_col_socket = mix_base.outputs["Result"]
    else:
        mix_base = nt.nodes.new("ShaderNodeMix")
        mix_base.data_type = 'RGBA'
        mix_base.inputs["A"].default_value = (col_lin[0] * 0.78, col_lin[1] * 0.80, col_lin[2] * 0.82, 1.0)
        mix_base.inputs["B"].default_value = (min(1.0, col_lin[0] * 1.18), min(1.0, col_lin[1] * 1.16), min(1.0, col_lin[2] * 1.14), 1.0)
        nt.links.new(noise_macro.outputs["Fac"], mix_base.inputs["Factor"])
        base_col_socket = mix_base.outputs["Result"]

    # 2. World-Z Vertical Weathering
    z_grad = nt.nodes.new("ShaderNodeMapRange")
    z_grad.inputs["From Min"].default_value = 0.08
    z_grad.inputs["From Max"].default_value = 1.95
    z_grad.clamp = True
    nt.links.new(sep_pos.outputs["Z"], z_grad.inputs["Value"])

    inv_z = nt.nodes.new("ShaderNodeMath")
    inv_z.operation = 'SUBTRACT'
    inv_z.inputs[0].default_value = 1.0
    nt.links.new(z_grad.outputs["Result"], inv_z.inputs[1])

    bot_grime = nt.nodes.new("ShaderNodeMath")
    bot_grime.operation = 'MULTIPLY'
    bot_grime.inputs[1].default_value = 0.0 if ao_only_local else (0.30 if style not in ("wood", "ceramic", "dial") else 0.14)
    nt.links.new(inv_z.outputs["Value"], bot_grime.inputs[0])

    mix_z_dark = nt.nodes.new("ShaderNodeMix")
    mix_z_dark.data_type = 'RGBA'
    mix_z_dark.inputs["B"].default_value = srgb_rgba((0.09, 0.08, 0.07))
    nt.links.new(bot_grime.outputs["Value"], mix_z_dark.inputs["Factor"])
    nt.links.new(base_col_socket, mix_z_dark.inputs["A"])

    # 3. Rust & Salt-Spray Drip Mask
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
    mix_rust.inputs["B"].default_value = srgb_rgba((0.38, 0.17, 0.07)) if style != "wood" else srgb_rgba((0.58, 0.54, 0.48))
    nt.links.new(rust_mask.outputs["Value"], mix_rust.inputs["Factor"])
    nt.links.new(mix_z_dark.outputs["Result"], mix_rust.inputs["A"])

    # 4. Geometric Edge Wear
    bevel_wear = nt.nodes.new("ShaderNodeBevel")
    bevel_wear.samples = 4
    bevel_wear.inputs["Radius"].default_value = 0.018

    bevel_nrm = nt.nodes.new("ShaderNodeBevel")
    bevel_nrm.samples = 4
    bevel_nrm.inputs["Radius"].default_value = 0.007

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

    bare_col = srgb_rgba((0.68, 0.71, 0.75)) if style != "wood" else srgb_rgba((0.66, 0.56, 0.42))
    mix_edge = nt.nodes.new("ShaderNodeMix")
    mix_edge.data_type = 'RGBA'
    mix_edge.inputs["B"].default_value = bare_col
    nt.links.new(edge_mask.outputs["Value"], mix_edge.inputs["Factor"])
    nt.links.new(mix_rust.outputs["Result"], mix_edge.inputs["A"])

    # 5. Cycles Contact Ambient Occlusion
    ao_node = nt.nodes.new("ShaderNodeAmbientOcclusion")
    ao_node.samples = 14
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
    ao_tint.inputs["A"].default_value = srgb_rgba((0.20, 0.15, 0.12))
    ao_tint.inputs["B"].default_value = (1.0, 1.0, 1.0, 1.0)
    nt.links.new(ao_contrast.outputs["Result"], ao_tint.inputs["Factor"])

    final_albedo = nt.nodes.new("ShaderNodeMix")
    final_albedo.data_type = 'RGBA'
    final_albedo.blend_type = 'MULTIPLY'
    final_albedo.inputs["Factor"].default_value = 0.74
    nt.links.new(mix_edge.outputs["Result"], final_albedo.inputs["A"])
    nt.links.new(ao_tint.outputs["Result"], final_albedo.inputs["B"])

    # 6. OUT_AO Channel (Pure Contact AO + subtle vertical bottom grime; disabled for rotating parts)
    ao_with_z = nt.nodes.new("ShaderNodeMath")
    ao_with_z.operation = 'MULTIPLY'
    nt.links.new(ao_contrast.outputs["Result"], ao_with_z.inputs[0])

    if ao_only_local:
        ao_with_z.inputs[1].default_value = 1.0
    else:
        z_ao_factor = nt.nodes.new("ShaderNodeMapRange")
        z_ao_factor.inputs["From Min"].default_value = 0.04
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

    # 7. Preview Metallic, Roughness & Bump
    nt.links.new(final_albedo.outputs["Result"], bsdf.inputs["Base Color"])
    bsdf.inputs["Metallic"].default_value = metallic
    bsdf.inputs["Roughness"].default_value = roughness

    if style in ("dial", "ceramic"):
        nt.links.new(bevel_nrm.outputs["Normal"], bsdf.inputs["Normal"])
    elif style == "machined":
        bump = nt.nodes.new("ShaderNodeBump")
        bump.inputs["Strength"].default_value = 0.07
        bump.inputs["Distance"].default_value = 0.004
        nt.links.new(noise_fine.outputs["Fac"], bump.inputs["Height"])
        nt.links.new(bevel_nrm.outputs["Normal"], bump.inputs["Normal"])
        nt.links.new(bump.outputs["Normal"], bsdf.inputs["Normal"])
    elif style == "wood":
        bump = nt.nodes.new("ShaderNodeBump")
        bump.inputs["Strength"].default_value = 0.42
        bump.inputs["Distance"].default_value = 0.010
        nt.links.new(noise_wood.outputs["Fac"], bump.inputs["Height"])
        nt.links.new(bevel_nrm.outputs["Normal"], bump.inputs["Normal"])
        nt.links.new(bump.outputs["Normal"], bsdf.inputs["Normal"])
    elif style == "rubber":
        bump = nt.nodes.new("ShaderNodeBump")
        bump.inputs["Strength"].default_value = 0.14
        bump.inputs["Distance"].default_value = 0.004
        nt.links.new(noise_fine.outputs["Fac"], bump.inputs["Height"])
        nt.links.new(bevel_nrm.outputs["Normal"], bump.inputs["Normal"])
        nt.links.new(bump.outputs["Normal"], bsdf.inputs["Normal"])
    else:
        bump = nt.nodes.new("ShaderNodeBump")
        bump.inputs["Strength"].default_value = 0.28 if style == "cast_iron" else 0.18
        bump.inputs["Distance"].default_value = 0.008
        nt.links.new(noise_mid.outputs["Fac"], bump.inputs["Height"])
        nt.links.new(bevel_nrm.outputs["Normal"], bump.inputs["Normal"])
        nt.links.new(bump.outputs["Normal"], bsdf.inputs["Normal"])

    return mat


def apply_box_uvs(mesh, scale=0.5):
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


def create_mesh_object(name, bm, mat, smooth=False, bevel_width=0.0, bevel_segments=1, origin=None):
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.normal_update()

    if origin is not None:
        origin_vec = Vector(origin)
        bmesh.ops.translate(bm, verts=bm.verts, vec=-origin_vec)

    mesh = bpy.data.meshes.new(name + "_Mesh")
    bm.to_mesh(mesh)
    bm.free()

    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    if origin is not None:
        obj.location = Vector(origin)
    if mat is not None:
        obj.data.materials.append(mat)

    if bevel_width > 0.0:
        mod = obj.modifiers.new("Bevel", "BEVEL")
        mod.width = bevel_width
        mod.segments = bevel_segments
        mod.limit_method = 'ANGLE'
        mod.angle_limit = math.radians(32.0)
        mod.use_clamp_overlap = True
        bpy.context.view_layer.objects.active = obj
        bpy.ops.object.modifier_apply(modifier="Bevel")

    apply_box_uvs(obj.data, scale=0.5)

    if smooth:
        for poly in obj.data.polygons:
            poly.use_smooth = True

    return obj


def create_decal_plate(name, center, width, height, thickness, rot_euler, mat):
    """
    Create a crisp [0,1] UV0 riveted warning decal plate.
    Base local front face points toward -Y; rotate by (0, 0, pi) for ElectricEngine front (+Y)
    so VisualRoot's 180-deg Y rotation yields exact right-reading orientation in Unity.
    """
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


# =============================================================================
# Geometry Primitives
# =============================================================================

def add_box(bm, center, size, rot_euler=(0, 0, 0)):
    mat = Matrix.Translation(Vector(center)) @ Euler(rot_euler, 'XYZ').to_matrix().to_4x4() @ Matrix.Diagonal((*size, 1.0))
    bmesh.ops.create_cube(bm, size=1.0, matrix=mat)


def add_cylinder(bm, center, r1, r2, depth, segments=16, rot_euler=(0, 0, 0), cap_ends=True):
    mat = Matrix.Translation(Vector(center)) @ Euler(rot_euler, 'XYZ').to_matrix().to_4x4()
    bmesh.ops.create_cone(
        bm,
        cap_ends=cap_ends,
        cap_tris=False,
        segments=segments,
        radius1=r1,
        radius2=r2,
        depth=depth,
        matrix=mat,
    )


def add_bolt(bm, center, radius=0.018, height=0.016, rot_euler=(0, 0, 0)):
    """Chunky 6-sided industrial hex bolt/rivet head."""
    add_cylinder(bm, center, radius, radius * 0.90, height, segments=6, rot_euler=rot_euler)


def add_rivet(bm, center, radius=0.011, height=0.010, rot_euler=(0, 0, 0)):
    """Industrial domed rivet head."""
    add_cylinder(bm, center, radius, radius * 0.65, height, segments=8, rot_euler=rot_euler)


def add_ring_x(bm, center, radius, thickness_rad, width_x, segments=28):
    """Hollow ring aligned with X axis."""
    cx, cy, cz = center
    r_out = radius
    r_in = radius - thickness_rad
    hx = width_x * 0.5

    outer_l, outer_r, inner_l, inner_r = [], [], [], []
    for i in range(segments):
        ang = 2.0 * math.pi * i / segments
        ca, sa = math.cos(ang), math.sin(ang)
        outer_l.append(bm.verts.new((cx - hx, cy + r_out * ca, cz + r_out * sa)))
        outer_r.append(bm.verts.new((cx + hx, cy + r_out * ca, cz + r_out * sa)))
        inner_l.append(bm.verts.new((cx - hx, cy + r_in * ca, cz + r_in * sa)))
        inner_r.append(bm.verts.new((cx + hx, cy + r_in * ca, cz + r_in * sa)))

    for i in range(segments):
        ni = (i + 1) % segments
        bm.faces.new((outer_l[i], outer_r[i], outer_r[ni], outer_l[ni]))
        bm.faces.new((inner_l[ni], inner_r[ni], inner_r[i], inner_l[i]))
        bm.faces.new((inner_l[i], outer_l[i], outer_l[ni], inner_l[ni]))
        bm.faces.new((outer_r[i], inner_r[i], inner_r[ni], outer_r[ni]))


def add_ring_z(bm, center, r_outer, r_inner, height, segments=24):
    """Hollow ring aligned with Z axis."""
    cx, cy, cz = center
    z0, z1 = cz - height * 0.5, cz + height * 0.5
    o0, o1, i0, i1 = [], [], [], []
    for k in range(segments):
        ang = 2.0 * math.pi * k / segments
        ca, sa = math.cos(ang), math.sin(ang)
        o0.append(bm.verts.new((cx + r_outer * ca, cy + r_outer * sa, z0)))
        o1.append(bm.verts.new((cx + r_outer * ca, cy + r_outer * sa, z1)))
        i0.append(bm.verts.new((cx + r_inner * ca, cy + r_inner * sa, z0)))
        i1.append(bm.verts.new((cx + r_inner * ca, cy + r_inner * sa, z1)))
    for k in range(segments):
        n = (k + 1) % segments
        bm.faces.new((o0[k], o0[n], o1[n], o1[k]))
        bm.faces.new((i0[n], i0[k], i1[k], i1[n]))
        bm.faces.new((o1[k], o1[n], i1[n], i1[k]))
        bm.faces.new((i0[k], i0[n], o0[n], o0[k]))


def add_ring_euler(bm, center, r_outer, r_inner, thickness, segments=24, rot_euler=(0, 0, 0)):
    """Hollow ring created along Z then transformed by Euler rotation."""
    bm_tmp = bmesh.new()
    add_ring_z(bm_tmp, (0.0, 0.0, 0.0), r_outer, r_inner, thickness, segments=segments)
    xf = Matrix.Translation(Vector(center)) @ Euler(rot_euler, 'XYZ').to_matrix().to_4x4()
    bmesh.ops.transform(bm_tmp, matrix=xf, verts=bm_tmp.verts)
    vert_map = {}
    for v in bm_tmp.verts:
        vert_map[v] = bm.verts.new(v.co)
    for f in bm_tmp.faces:
        bm.faces.new([vert_map[v] for v in f.verts])
    bm_tmp.free()


def add_trapezoid_tooth_x(bm, cx, cy, cz, width_x, r_root, r_tip, w_root, w_tip, ang):
    """Crisp involute-style trapezoidal gear tooth radially aligned at angle `ang` in YZ plane."""
    hx = width_x * 0.5
    ca, sa = math.cos(ang), math.sin(ang)
    # Tangent vector in YZ plane: (-sa, ca)
    ty, tz = -sa, ca

    def pt(x_off, r, t_off):
        return (cx + x_off, cy + r * ca + t_off * ty, cz + r * sa + t_off * tz)

    v0 = bm.verts.new(pt(-hx, r_root, -w_root * 0.5))
    v1 = bm.verts.new(pt(-hx, r_root,  w_root * 0.5))
    v2 = bm.verts.new(pt(-hx, r_tip,   w_tip * 0.5))
    v3 = bm.verts.new(pt(-hx, r_tip,  -w_tip * 0.5))

    v4 = bm.verts.new(pt( hx, r_root, -w_root * 0.5))
    v5 = bm.verts.new(pt( hx, r_root,  w_root * 0.5))
    v6 = bm.verts.new(pt( hx, r_tip,   w_tip * 0.5))
    v7 = bm.verts.new(pt( hx, r_tip,  -w_tip * 0.5))

    bm.faces.new((v0, v1, v2, v3))
    bm.faces.new((v5, v4, v7, v6))
    bm.faces.new((v3, v2, v6, v7))  # tip
    bm.faces.new((v0, v4, v5, v1))  # root
    bm.faces.new((v1, v5, v6, v2))  # flank +
    bm.faces.new((v4, v0, v3, v7))  # flank -


def add_spoked_gear_x(bm, center, pitch_r, width_x, teeth=18, tooth_h=0.055, spoked=True):
    """Detailed industrial spur gear aligned with X axis (trapezoidal teeth + recessed web + bolted hub)."""
    cx, cy, cz = center
    r_root = pitch_r - tooth_h * 0.30
    r_tip = pitch_r + tooth_h * 0.72
    pitch_step = 2.0 * math.pi * pitch_r / teeth
    w_root = pitch_step * 0.58
    w_tip = pitch_step * 0.32

    if spoked:
        # Outer rim ring
        add_ring_x(bm, center, r_root + 0.008, 0.068, width_x, segments=max(24, teeth * 2))
        # Recessed web disc
        add_cylinder(bm, Vector(center), r_root - 0.045, r_root - 0.045, width_x * 0.42,
                     segments=24, rot_euler=(0, math.pi * 0.5, 0))
        # 6 strengthening radial spoke ribs
        for k in range(6):
            ang = 2.0 * math.pi * k / 6.0
            r_mid = r_root * 0.56
            sc = Vector((cx, cy + r_mid * math.cos(ang), cz + r_mid * math.sin(ang)))
            add_box(bm, sc, (width_x * 0.78, r_root * 0.58, 0.046), rot_euler=(ang, 0, 0))
        # Heavy hub collar + 6 hub bolts
        hub_r = min(0.165, r_root * 0.52)
        add_cylinder(bm, Vector(center), hub_r, hub_r, width_x * 1.38, segments=18,
                     rot_euler=(0, math.pi * 0.5, 0))
        for k in range(6):
            ang = math.radians(k * 60.0 + 30.0)
            br = hub_r * 0.72
            for sx_b in (-1, 1):
                add_bolt(bm, (cx + sx_b * (width_x * 0.71), cy + br * math.cos(ang), cz + br * math.sin(ang)),
                         radius=0.013, height=0.012, rot_euler=(0, math.pi * 0.5, 0))
    else:
        add_cylinder(bm, Vector(center), r_root + 0.006, r_root + 0.006, width_x,
                     segments=max(20, teeth * 2), rot_euler=(0, math.pi * 0.5, 0))
        add_cylinder(bm, Vector(center), r_root * 0.64, r_root * 0.64, width_x * 1.24,
                     segments=16, rot_euler=(0, math.pi * 0.5, 0))

    for i in range(teeth):
        ang = 2.0 * math.pi * i / teeth
        add_trapezoid_tooth_x(bm, cx, cy, cz, width_x * 0.96, r_root, r_tip, w_root, w_tip, ang)


def add_tube_along_points(bm, points, radius, segments=12, cap_ends=True):
    n_pts = len(points)
    if n_pts < 2:
        return
    rings = []
    prev_up = Vector((0, 0, 1))
    for idx, pt in enumerate(points):
        if idx == 0:
            tangent = (points[1] - points[0]).normalized()
        elif idx == n_pts - 1:
            tangent = (points[-1] - points[-2]).normalized()
        else:
            t1 = (points[idx] - points[idx - 1]).normalized()
            t2 = (points[idx + 1] - points[idx]).normalized()
            tangent = t1 + t2
            tangent = t2 if tangent.length < 1e-5 else tangent.normalized()

        ref = prev_up
        if abs(tangent.dot(ref)) > 0.95:
            ref = Vector((1, 0, 0))
            if abs(tangent.dot(ref)) > 0.95:
                ref = Vector((0, 1, 0))
        binorm = tangent.cross(ref).normalized()
        norm = binorm.cross(tangent).normalized()
        prev_up = norm

        ring = []
        for s in range(segments):
            ang = 2.0 * math.pi * s / segments
            offset = (norm * math.cos(ang) + binorm * math.sin(ang)) * radius
            ring.append(bm.verts.new(pt + offset))
        rings.append(ring)

    for j in range(len(rings) - 1):
        r0, r1 = rings[j], rings[j + 1]
        for s in range(segments):
            ns = (s + 1) % segments
            bm.faces.new((r0[s], r0[ns], r1[ns], r1[s]))
    if cap_ends:
        bm.faces.new(list(reversed(rings[0])))
        bm.faces.new(rings[-1])


def add_pipe_collar(bm, p0, p1, t, r_collar, length=0.045, segments=12):
    """Add a cylindrical union collar / flange sleeve along a segment from p0 to p1 at fraction t."""
    v0, v1 = Vector(p0), Vector(p1)
    diff = v1 - v0
    if diff.length < 1e-4:
        return
    pos = v0.lerp(v1, t)
    quat = Vector((0, 0, 1)).rotation_difference(diff.normalized())
    mat = Matrix.Translation(pos) @ quat.to_matrix().to_4x4()
    bmesh.ops.create_cone(
        bm, cap_ends=True, cap_tris=False, segments=segments,
        radius1=r_collar, radius2=r_collar, depth=length, matrix=mat,
    )


def add_curved_plate_x(bm, x_center, width_x, y_center, z_center, radius, thickness,
                       ang_start_deg, ang_end_deg, sy_sign=1.0, segs=12):
    """
    Smooth curved sheet-metal splash guard spanning X = [x_center - width_x/2, x_center + width_x/2].
    Angles measured up from horizontal (+Y if sy_sign=+1, -Y if sy_sign=-1).
    """
    hx = width_x * 0.5
    r_in = radius - thickness * 0.5
    r_out = radius + thickness * 0.5
    in_l, in_r, out_l, out_r = [], [], [], []
    for i in range(segs + 1):
        t = i / float(segs)
        ang = math.radians(ang_start_deg + t * (ang_end_deg - ang_start_deg))
        ca, sa = math.cos(ang), math.sin(ang)
        in_l.append(bm.verts.new((x_center - hx, y_center + sy_sign * r_in * ca, z_center + r_in * sa)))
        in_r.append(bm.verts.new((x_center + hx, y_center + sy_sign * r_in * ca, z_center + r_in * sa)))
        out_l.append(bm.verts.new((x_center - hx, y_center + sy_sign * r_out * ca, z_center + r_out * sa)))
        out_r.append(bm.verts.new((x_center + hx, y_center + sy_sign * r_out * ca, z_center + r_out * sa)))

    for i in range(segs):
        bm.faces.new((out_l[i], out_r[i], out_r[i + 1], out_l[i + 1]))
        bm.faces.new((in_r[i], in_l[i], in_l[i + 1], in_r[i + 1]))
        bm.faces.new((in_l[i], out_l[i], out_l[i + 1], in_l[i + 1]))
        bm.faces.new((out_r[i], in_r[i], in_r[i + 1], out_r[i + 1]))
    # End caps at start & end angles
    bm.faces.new((in_l[0], in_r[0], out_r[0], out_l[0]))
    bm.faces.new((out_l[-1], out_r[-1], in_r[-1], in_l[-1]))


# =============================================================================
# Cycles Contact AO Baking (Inverted Dual-UV Standard)
# =============================================================================

def bake_ao_atlas(bake_objs, source_mats):
    t0 = time.time()
    print(f"[ElectricEngine] Concave UV-packing {len(bake_objs)} structural parts into {BAKE_RES}x{BAKE_RES} AO atlas...")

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

    img_ao = bpy.data.images.new("Bake_ElectricEngine_AO", width=BAKE_RES, height=BAKE_RES, alpha=False, float_buffer=False)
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

    print("[ElectricEngine] Baking Cycles Contact AO Atlas (1024x1024, samples=14)...")
    bpy.ops.object.bake(type='EMIT')

    ao_path = os.path.join(OUT_DIR, "electric_engine_ao.png")
    img_ao.filepath_raw = ao_path
    img_ao.file_format = 'PNG'
    img_ao.save()

    # Restore Principled BSDF links for clean Blender previews while preserving every material slot
    for mat in source_mats:
        nt = mat.node_tree
        out = nt.nodes.get("MatOutput")
        bsdf = nt.nodes.get("MainBSDF")
        if out is not None and bsdf is not None:
            nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])

    print(f"[ElectricEngine] Baked Contact AO atlas in {time.time() - t0:.1f}s -> {ao_path}")


def render_preview(cam_loc, target_loc, out_path):
    scene = bpy.context.scene
    # Prefer EEVEE Next / EEVEE for clean crisp preview, fallback to Cycles
    try:
        scene.render.engine = 'BLENDER_EEVEE_NEXT'
    except TypeError:
        try:
            scene.render.engine = 'BLENDER_EEVEE'
        except TypeError:
            scene.render.engine = 'CYCLES'
            scene.cycles.samples = 32

    scene.render.resolution_x = 1280
    scene.render.resolution_y = 820
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = 'PNG'
    scene.render.filepath = out_path

    if scene.world is None:
        scene.world = bpy.data.worlds.new("EnginePreviewWorld")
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


# =============================================================================
# Flagship Heavy Electric Engine Builder
# =============================================================================

def build_electric_engine():
    clear_scene()

    # -------------------------------------------------------------------------
    # Materials (Full PBR Dual-UV Slot Preservation + ao_only_local on moving parts)
    # -------------------------------------------------------------------------
    mat_wood = make_stylized_bake_mat("Mat_WoodFrame", (0.48, 0.32, 0.18), metallic=0.02, roughness=0.82, style="wood", edge_wear_strength=0.30, rust_amount=0.18)
    mat_wood_paddle = make_stylized_bake_mat("Mat_WoodPaddle", (0.36, 0.22, 0.12), metallic=0.02, roughness=0.80, style="wood", edge_wear_strength=0.35, rust_amount=0.15, ao_only_local=True)
    mat_iron = make_stylized_bake_mat("Mat_CastIron", (0.20, 0.22, 0.25), metallic=0.72, roughness=0.48, style="cast_iron", edge_wear_strength=0.74, rust_amount=0.34)
    mat_steel = make_stylized_bake_mat("Mat_WeatheredSteel", (0.42, 0.45, 0.49), metallic=0.80, roughness=0.38, style="metal", edge_wear_strength=0.72, rust_amount=0.30)
    mat_steel_rot = make_stylized_bake_mat("Mat_WeatheredSteel_Rot", (0.46, 0.49, 0.53), metallic=0.82, roughness=0.34, style="machined", edge_wear_strength=0.65, rust_amount=0.22, ao_only_local=True)
    mat_teal = make_stylized_bake_mat("Mat_EnamelTeal", (0.16, 0.42, 0.45), metallic=0.16, roughness=0.42, style="metal", edge_wear_strength=0.82, rust_amount=0.34)
    mat_copper = make_stylized_bake_mat("Mat_CopperCoil", (0.80, 0.42, 0.18), metallic=0.90, roughness=0.28, style="machined", edge_wear_strength=0.35, rust_amount=0.12)
    mat_brass = make_stylized_bake_mat("Mat_Brass", (0.80, 0.62, 0.24), metallic=0.88, roughness=0.28, style="machined", edge_wear_strength=0.42, rust_amount=0.14)
    mat_brass_rot = make_stylized_bake_mat("Mat_Brass_Rot", (0.82, 0.64, 0.26), metallic=0.88, roughness=0.26, style="machined", edge_wear_strength=0.40, rust_amount=0.12, ao_only_local=True)
    mat_ceramic = make_stylized_bake_mat("Mat_Ceramic", (0.86, 0.85, 0.80), metallic=0.02, roughness=0.24, style="ceramic", edge_wear_strength=0.12, rust_amount=0.06)
    mat_yellow = make_stylized_bake_mat("Mat_HazardYellow", (0.86, 0.65, 0.13), metallic=0.10, roughness=0.46, style="hazard", edge_wear_strength=0.68, rust_amount=0.28)
    mat_dark = make_stylized_bake_mat("Mat_DarkPanel", (0.13, 0.15, 0.18), metallic=0.22, roughness=0.42, style="metal", edge_wear_strength=0.62, rust_amount=0.18)
    mat_rubber = make_stylized_bake_mat("Mat_Rubber", (0.11, 0.12, 0.13), metallic=0.00, roughness=0.82, style="rubber", edge_wear_strength=0.14, rust_amount=0.08)
    mat_red = make_stylized_bake_mat("Mat_RedPaint", (0.78, 0.17, 0.14), metallic=0.14, roughness=0.38, style="metal", edge_wear_strength=0.45, rust_amount=0.12)
    mat_red_rot = make_stylized_bake_mat("Mat_RedPaint_Rot", (0.80, 0.18, 0.14), metallic=0.16, roughness=0.36, style="metal", edge_wear_strength=0.45, rust_amount=0.10, ao_only_local=True)
    mat_blue = make_stylized_bake_mat("Mat_BlueTerminal", (0.15, 0.44, 0.86), metallic=0.18, roughness=0.36, style="metal", edge_wear_strength=0.35, rust_amount=0.10)
    mat_dial = make_stylized_bake_mat("Mat_GaugeDial", (0.90, 0.87, 0.77), metallic=0.00, roughness=0.22, style="dial", edge_wear_strength=0.04, rust_amount=0.04)

    source_bake_mats = [
        mat_wood, mat_wood_paddle, mat_iron, mat_steel, mat_steel_rot,
        mat_teal, mat_copper, mat_brass, mat_brass_rot, mat_ceramic,
        mat_yellow, mat_dark, mat_rubber, mat_red, mat_red_rot, mat_blue, mat_dial,
    ]

    # Non-AO Dedicated [0,1] UV0 / Dynamic Emissive Materials (skipped from AO packing!)
    mat_led = make_simple_mat("Mat_IndicatorLed", (0.14, 0.96, 0.65), metallic=0.08, roughness=0.18,
                              emission=(0.14, 0.96, 0.65), emission_strength=4.5)
    mat_warn_hv = make_simple_mat("Mat_WarningHV", (0.86, 0.68, 0.14), metallic=0.15, roughness=0.48)
    mat_warn_hot = make_simple_mat("Mat_WarningHot", (0.85, 0.50, 0.12), metallic=0.15, roughness=0.48)

    bake_objs = []

    # Shared structural accumulation meshes by material (for clean multi-slot OBJ & rich AO)
    bm_wood = bmesh.new()
    bm_iron = bmesh.new()
    bm_steel = bmesh.new()
    bm_teal = bmesh.new()
    bm_copper = bmesh.new()
    bm_brass = bmesh.new()
    bm_ceramic = bmesh.new()
    bm_yellow = bmesh.new()
    bm_dark = bmesh.new()
    bm_rubber = bmesh.new()
    bm_red_static = bmesh.new()
    bm_dial = bmesh.new()

    # =========================================================================
    # 1. HEAVY RIVETED I-BEAM CHASSIS, CORNER GUSSETS & DRIFTWOOD CATWALKS
    #    3x3 Deck Perimeter: 4.36m x 4.36m, Central Moon-Pool: 1.58m x 2.74m
    # =========================================================================
    # 1A. Beveled multi-plank driftwood walkways
    plank_offsets = (-0.002, 0.002, -0.001, 0.002, -0.002)
    for sx in (-1, 1):
        for p in range(5):
            px = sx * (0.98 + p * 0.265)
            jitter_y = ((p % 2) - 0.5) * 0.025
            pz = 0.055 + plank_offsets[p]
            # Split long side planks into 2 weathered boards with subtle seam
            add_box(bm_wood, (px, -1.07 + jitter_y, pz), (0.242, 2.09, 0.092))
            add_box(bm_wood, (px,  1.07 + jitter_y, pz), (0.242, 2.09, 0.092))
        # Under-deck timber cross-joists
        for sy in (-1.85, -0.95, 0.0, 0.95, 1.85):
            add_box(bm_wood, (sx * 1.51, sy, 0.018), (1.32, 0.13, 0.040))
            for p in (0, 2, 4):
                px = sx * (0.98 + p * 0.265)
                add_rivet(bm_iron, (px, sy, 0.104), radius=0.010, height=0.008)

    # Front & rear bridge catwalks (top surface strictly at Z = 0.102m for Unity direction arrow at (0, 1.78, 0.115))
    for sy in (-1, 1):
        for p in range(3):
            py = sy * (1.585 + p * 0.232)
            add_box(bm_wood, (0.0, py, 0.056), (1.70, 0.214, 0.092))
            for bx in (-0.68, 0.68):
                add_rivet(bm_iron, (bx, py, 0.104), radius=0.010, height=0.008)
        # Heavy chamfered timber moon-pool coaming curbs (front/rear)
        add_box(bm_wood, (0.0, sy * 1.44, 0.085), (1.92, 0.135, 0.148))
    # Side moon-pool timber coaming curbs
    for sx in (-1, 1):
        add_box(bm_wood, (sx * 0.855, 0.0, 0.085), (0.135, 3.00, 0.148))

    # 1B. True I-Beam Perimeter Frame (Top flange + recessed web + bottom flange + stiffener ribs)
    for sx in (-1, 1):
        rx = sx * 2.155
        add_box(bm_iron, (rx, 0.0, 0.146), (0.125, 4.38, 0.026))   # Top flange
        add_box(bm_iron, (rx, 0.0, 0.080), (0.050, 4.34, 0.112))   # Central web
        add_box(bm_iron, (rx, 0.0, 0.014), (0.125, 4.38, 0.028))   # Bottom flange
        for ry in (-1.65, -1.10, -0.55, 0.0, 0.55, 1.10, 1.65):
            add_box(bm_iron, (rx, ry, 0.080), (0.118, 0.026, 0.108))
            add_bolt(bm_steel, (rx + sx * 0.064, ry, 0.080), radius=0.014, height=0.014, rot_euler=(0, math.pi * 0.5, 0))

    for sy in (-1, 1):
        ry = sy * 2.155
        add_box(bm_iron, (0.0, ry, 0.146), (4.38, 0.125, 0.026))   # Top flange
        add_box(bm_iron, (0.0, ry, 0.080), (4.34, 0.050, 0.112))   # Central web
        add_box(bm_iron, (0.0, ry, 0.014), (4.38, 0.125, 0.028))   # Bottom flange
        for rx in (-1.65, -1.10, -0.55, 0.0, 0.55, 1.10, 1.65):
            add_box(bm_iron, (rx, ry, 0.080), (0.026, 0.118, 0.108))
            add_bolt(bm_steel, (rx, ry + sy * 0.064, 0.080), radius=0.014, height=0.014, rot_euler=(math.pi * 0.5, 0, 0))

    # Corner heavy gusset plates + 4 chunky brass hex anchor bolts per corner + outer lifting eyes
    for sx in (-1, 1):
        for sy in (-1, 1):
            gx, gy = sx * 1.98, sy * 1.98
            add_box(bm_iron, (gx, gy, 0.145), (0.38, 0.38, 0.036))
            add_box(bm_iron, (sx * 1.84, sy * 1.84, 0.165), (0.18, 0.04, 0.028), rot_euler=(0, 0, sx * sy * math.radians(-45.0)))
            for ox in (-0.11, 0.11):
                for oy in (-0.11, 0.11):
                    add_bolt(bm_brass, (gx + ox, gy + oy, 0.172), radius=0.022, height=0.020)

    # Inner moon-pool steel wear angles
    for sx in (-1, 1):
        add_box(bm_iron, (sx * 0.79, 0.0, 0.156), (0.038, 2.86, 0.024))
    for sy in (-1, 1):
        add_box(bm_iron, (0.0, sy * 1.38, 0.156), (1.62, 0.038, 0.024))

    # Hazard yellow safety edge trim along moon-pool front/rear curbs & front/rear outer I-beam bumpers
    for sy in (-1, 1):
        add_box(bm_yellow, (0.0, sy * 1.44, 0.166), (1.76, 0.115, 0.018))
        add_box(bm_yellow, (-1.18, sy * 2.222, 0.080), (1.16, 0.018, 0.082))
        add_box(bm_yellow, ( 1.18, sy * 2.222, 0.080), (1.16, 0.018, 0.082))

    # 1C. Sturdy Flanged Safety Handrails (Front & Rear of Water Well)
    for sy in (-1, 1):
        hy = sy * 1.515
        for sx_p in (-0.84, 0.0, 0.84):
            # Bolted circular deck flange
            add_cylinder(bm_iron, (sx_p, hy, 0.118), 0.075, 0.068, 0.026, segments=14)
            for k in range(4):
                ang = math.radians(45 + k * 90)
                add_bolt(bm_brass, (sx_p + math.cos(ang) * 0.052, hy + math.sin(ang) * 0.052, 0.135),
                         radius=0.009, height=0.009)
            # Stanchion vertical tube
            add_cylinder(bm_steel, (sx_p, hy, 0.46), 0.030, 0.030, 0.66, segments=12)
            # Collar joint rings
            add_cylinder(bm_brass, (sx_p, hy, 0.78), 0.042, 0.042, 0.052, segments=12)
            add_cylinder(bm_brass, (sx_p, hy, 0.48), 0.038, 0.038, 0.046, segments=12)
            add_cylinder(bm_brass, (sx_p, hy, 0.23), 0.036, 0.036, 0.038, segments=12)
        # Top, mid, and kick horizontal rails
        add_cylinder(bm_steel, (0.0, hy, 0.78), 0.028, 0.028, 1.72, segments=12, rot_euler=(0, math.pi * 0.5, 0))
        add_cylinder(bm_steel, (0.0, hy, 0.48), 0.022, 0.022, 1.70, segments=10, rot_euler=(0, math.pi * 0.5, 0))
        add_box(bm_steel, (0.0, hy, 0.23), (1.66, 0.018, 0.065))

    # 1D. Heavy Cast-Iron A-Frame Bearing Towers & Split Pillow Blocks (X = +-0.98, Y = 0.0, Z = AXLE_Z)
    for sx in (-1, 1):
        px = sx * 0.98
        # Thick bolted base plate + 6 anchor bolts
        add_box(bm_iron, (px, 0.0, 0.138), (0.34, 1.66, 0.072))
        for by in (-0.72, 0.0, 0.72):
            for bx_o in (-0.12, 0.12):
                add_bolt(bm_brass, (px + bx_o, by, 0.184), radius=0.019, height=0.018)
        # Twin angled I-profile A-frame legs with recessed webs
        for leg_s in (-1, 1):
            rot_x = leg_s * 0.44
            add_box(bm_iron, (px, leg_s * 0.34, 0.44), (0.16, 0.15, 0.68), rot_euler=(rot_x, 0, 0))
            add_box(bm_iron, (px, leg_s * 0.34, 0.44), (0.22, 0.055, 0.66), rot_euler=(rot_x, 0, 0))
            # Diagonal flange gusset web
            add_box(bm_iron, (px, leg_s * 0.52, 0.24), (0.07, 0.24, 0.16))
        # Horizontal cross-brace + center web plate
        add_box(bm_iron, (px, 0.0, 0.42), (0.15, 0.68, 0.11))
        add_box(bm_iron, (px, 0.0, 0.27), (0.08, 0.84, 0.20))
        # Massive split pillow-block bearing housing at AXLE_Z
        add_box(bm_iron, (px, 0.0, AXLE_Z - 0.04), (0.28, 0.42, 0.22))
        add_box(bm_iron, (px, 0.0, AXLE_Z + 0.08), (0.26, 0.38, 0.12))   # Upper split cap
        add_cylinder(bm_iron, (px, 0.0, AXLE_Z), 0.175, 0.175, 0.29, segments=20, rot_euler=(0, math.pi * 0.5, 0))
        add_cylinder(bm_brass, (px, 0.0, AXLE_Z), 0.145, 0.145, 0.31, segments=20, rot_euler=(0, math.pi * 0.5, 0))  # Bronze bushing collar
        # 4 heavy pillow-block hold-down studs + brass hex nuts + brass oil lubricator cup
        for dy in (-0.145, 0.145):
            for dx_o in (-0.075, 0.075):
                add_bolt(bm_brass, (px + dx_o, dy, AXLE_Z + 0.155), radius=0.020, height=0.024)
        add_cylinder(bm_brass, (px, 0.0, AXLE_Z + 0.195), 0.036, 0.044, 0.085, segments=14)
        add_cylinder(bm_brass, (px, 0.0, AXLE_Z + 0.245), 0.048, 0.036, 0.024, segments=14)

    # 1E. Heavy Overhead Arch Portal Frame (Y = +-0.96, X = +-1.04)
    for sy in (-0.96, 0.96):
        arch_pts = []
        for i in range(17):
            t = i / 16.0
            ang = math.pi * (1.0 - t)
            ax = 1.04 * math.cos(ang)
            az = 0.92 + 1.18 * math.sin(ang)
            arch_pts.append(Vector((ax, sy, az)))
        add_tube_along_points(bm_iron, arch_pts, radius=0.044, segments=12, cap_ends=True)
        for sx in (-1, 1):
            # Vertical pillar with bolted deck base & knee flange
            add_cylinder(bm_iron, (sx * 1.04, sy, 0.52), 0.048, 0.048, 0.82, segments=12)
            add_box(bm_iron, (sx * 1.04, sy, 0.125), (0.20, 0.20, 0.045))
            for ox in (-0.065, 0.065):
                for oy in (-0.065, 0.065):
                    add_bolt(bm_brass, (sx * 1.04 + ox, sy + oy, 0.155), radius=0.012, height=0.012)
            # Welded collar at arch springline
            add_cylinder(bm_steel, (sx * 1.04, sy, 0.92), 0.062, 0.062, 0.065, segments=12)

    # 3 Overhead cross-tie beams + riveted clamp brackets (at ang_deg = 52, 90, 128)
    tie_beam_coords = []
    for ang_deg in (52, 90, 128):
        ang = math.radians(ang_deg)
        tx = 1.04 * math.cos(ang)
        tz = 0.92 + 1.18 * math.sin(ang)
        tie_beam_coords.append((tx, tz))
        add_cylinder(bm_iron, (tx, 0.0, tz), 0.028, 0.028, 1.98, segments=10, rot_euler=(math.pi * 0.5, 0, 0))
        for sy_c in (-0.96, 0.96):
            add_box(bm_steel, (tx, sy_c, tz), (0.11, 0.11, 0.11))

    # =========================================================================
    # 2. TWIN HIGH-TORQUE TEFC TRACTION MOTORS & REDUCTION GEARBOX CRADLES
    #    Centered at X = +-1.62, Y = -0.35, Z = 0.74
    # =========================================================================
    for sx in (-1, 1):
        mx = sx * 1.62
        my = -0.35
        mz = AXLE_Z

        # 2A. Rubber vibration isolator pad + bolted cast-iron motor cradle & mounting feet
        add_box(bm_rubber, (mx, my, 0.115), (1.02, 1.56, 0.032))
        add_box(bm_iron, (mx, my, 0.155), (0.98, 1.52, 0.052))
        for bx_o in (-0.42, 0.42):
            for by_o in (-0.66, 0.0, 0.66):
                add_bolt(bm_brass, (mx + bx_o, my + by_o, 0.190), radius=0.018, height=0.018)

        # Wide flared cast-iron motor mounting saddles/feet
        for dy in (-0.42, 0.42):
            add_box(bm_iron, (mx, my + dy, 0.31), (0.82, 0.18, 0.27))
            add_box(bm_iron, (mx, my + dy, 0.195), (0.90, 0.24, 0.042))
            for bx_o in (-0.38, 0.38):
                add_bolt(bm_steel, (mx + bx_o, my + dy, 0.226), radius=0.017, height=0.016)

        # Reduction gearbox cradle pedestal supporting pinion shaft at Y = -0.515
        add_box(bm_iron, (sx * 1.25, -0.515, 0.43), (0.18, 0.30, 0.58))
        add_box(bm_iron, (sx * 1.25, -0.515, 0.19), (0.28, 0.42, 0.05))
        add_cylinder(bm_iron, (sx * 1.25, -0.515, AXLE_Z), 0.115, 0.115, 0.20, segments=16, rot_euler=(0, math.pi * 0.5, 0))
        add_cylinder(bm_brass, (sx * 1.25, -0.515, AXLE_Z), 0.095, 0.095, 0.22, segments=16, rot_euler=(0, math.pi * 0.5, 0))
        add_cylinder(bm_brass, (sx * 1.25, -0.515, AXLE_Z + 0.125), 0.022, 0.026, 0.050, segments=10)
        # Motor-side bevel gearbox transfer casing connecting stator inner flank to drive shaft
        add_box(bm_iron, (sx * 1.44, -0.515, AXLE_Z), (0.22, 0.32, 0.32))
        add_cylinder(bm_iron, (sx * 1.35, -0.515, AXLE_Z), 0.12, 0.12, 0.09, segments=16, rot_euler=(0, math.pi * 0.5, 0))
        for k in range(4):
            ang = math.radians(45 + k * 90)
            add_bolt(bm_steel, (sx * 1.44, -0.515 + math.cos(ang) * 0.11, AXLE_Z + math.sin(ang) * 0.11),
                     radius=0.012, height=0.012, rot_euler=(0, math.pi * 0.5, 0))

        # 2B. TEFC Enamel-Teal Motor Stator Core + 22 Deep Radial Cooling Fins
        add_cylinder(bm_teal, (mx, my, mz), 0.335, 0.335, 1.12, segments=22, rot_euler=(math.pi * 0.5, 0, 0))
        # 22 deep radial longitudinal TEFC cooling fins (skipping top junction hood & bottom feet)
        num_fins = 24
        for f in range(num_fins):
            ang = 2.0 * math.pi * f / num_fins
            ca, sa = math.cos(ang), math.sin(ang)
            if sa > 0.84:    # top terminal hood slot
                continue
            if sa < -0.78:   # bottom mounting saddle
                continue
            if ca * sx < -0.72 and abs(sa) < 0.45:  # inner gearbox transfer junction
                continue
            fc = Vector((mx + 0.368 * ca, my, mz + 0.368 * sa))
            add_box(bm_teal, fc, (0.072, 1.04, 0.018), rot_euler=(0, -ang, 0))

        # Exposed gleaming copper stator windings & collector bands visible between fin segments
        for cy_off in (-0.40, -0.24, -0.08, 0.08, 0.24, 0.40):
            add_cylinder(bm_copper, (mx, my + cy_off, mz), 0.354, 0.354, 0.056, segments=22, rot_euler=(math.pi * 0.5, 0, 0))
        # Twin machined brass stator clamping rings
        for dy in (-0.53, 0.53):
            add_cylinder(bm_brass, (mx, my + dy, mz), 0.366, 0.366, 0.044, segments=22, rot_euler=(math.pi * 0.5, 0, 0))

        # 2C. Riveted Cast-Iron End Bells (Front +Y and Rear Fan Cowl -Y)
        # Front end bell (+Y) with exposed copper commutator end cap
        add_cylinder(bm_iron, (mx, my + 0.62, mz), 0.355, 0.270, 0.14, segments=20, rot_euler=(math.pi * 0.5, 0, 0))
        add_cylinder(bm_iron, (mx, my + 0.56, mz), 0.376, 0.376, 0.036, segments=20, rot_euler=(math.pi * 0.5, 0, 0))
        add_cylinder(bm_copper, (mx, my + 0.71, mz), 0.185, 0.165, 0.075, segments=18, rot_euler=(math.pi * 0.5, 0, 0))
        add_cylinder(bm_brass, (mx, my + 0.755, mz), 0.095, 0.082, 0.035, segments=14, rot_euler=(math.pi * 0.5, 0, 0))
        # 10 hex flange bolts around front end bell
        for k in range(10):
            ang = 2.0 * math.pi * k / 10.0
            add_bolt(bm_steel, (mx + math.cos(ang) * 0.355, my + 0.585, mz + math.sin(ang) * 0.355),
                     radius=0.013, height=0.014, rot_euler=(math.pi * 0.5, 0, 0))

        # Rear TEFC cooling fan cowl (-Y) with radial ventilation grille ribs
        add_cylinder(bm_iron, (mx, my - 0.63, mz), 0.285, 0.355, 0.16, segments=20, rot_euler=(math.pi * 0.5, 0, 0))
        add_cylinder(bm_iron, (mx, my - 0.56, mz), 0.376, 0.376, 0.036, segments=20, rot_euler=(math.pi * 0.5, 0, 0))
        add_cylinder(bm_dark, (mx, my - 0.712, mz), 0.235, 0.235, 0.016, segments=18, rot_euler=(math.pi * 0.5, 0, 0))
        # Radial fan grille bars + concentric guard rings
        for k in range(6):
            ang = math.radians(k * 30.0)
            add_box(bm_steel, (mx, my - 0.725, mz), (0.45, 0.014, 0.018), rot_euler=(0, ang, 0))
        add_ring_euler(bm_steel, (mx, my - 0.726, mz), 0.24, 0.21, 0.018, segments=18, rot_euler=(math.pi * 0.5, 0, 0))
        add_ring_euler(bm_steel, (mx, my - 0.726, mz), 0.14, 0.12, 0.018, segments=14, rot_euler=(math.pi * 0.5, 0, 0))
        add_cylinder(bm_brass, (mx, my - 0.730, mz), 0.055, 0.048, 0.024, segments=12, rot_euler=(math.pi * 0.5, 0, 0))
        for k in range(10):
            ang = 2.0 * math.pi * k / 10.0
            add_bolt(bm_steel, (mx + math.cos(ang) * 0.355, my - 0.585, mz + math.sin(ang) * 0.355),
                     radius=0.013, height=0.014, rot_euler=(math.pi * 0.5, 0, 0))

        # 2D. Top Cast-Iron Terminal Junction Hood + Ceramic Insulator Feedthroughs + Rubber Glands
        add_box(bm_iron, (mx, my, mz + 0.39), (0.30, 0.42, 0.14))
        add_box(bm_teal, (mx, my, mz + 0.475), (0.33, 0.45, 0.036))
        for ox in (-0.13, 0.13):
            for oy in (-0.18, 0.18):
                add_bolt(bm_brass, (mx + ox, my + oy, mz + 0.500), radius=0.012, height=0.012)
        # Dual porcelain insulator bushings on top of terminal hood for busbar arch entry
        for dy_b in (-0.085, 0.085):
            add_cylinder(bm_ceramic, (mx, my + dy_b, mz + 0.530), 0.044, 0.040, 0.075, segments=14)
            add_cylinder(bm_ceramic, (mx, my + dy_b, mz + 0.515), 0.056, 0.056, 0.016, segments=14)
            add_cylinder(bm_ceramic, (mx, my + dy_b, mz + 0.548), 0.054, 0.054, 0.016, segments=14)
            add_cylinder(bm_brass, (mx, my + dy_b, mz + 0.578), 0.034, 0.034, 0.028, segments=6)
        # Rubber cable gland on rear of terminal hood (from capacitor)
        add_cylinder(bm_rubber, (mx, my - 0.225, mz + 0.40), 0.044, 0.036, 0.055, segments=12, rot_euler=(math.pi * 0.5, 0, 0))

    # =========================================================================
    # 3. INDUSTRIAL HIGH-VOLTAGE OIL-FILLED CAPACITOR BANKS (X = +-1.58, Y = -1.62)
    # =========================================================================
    for sx in (-1, 1):
        cx = sx * 1.58
        cy = -1.62

        # Rubber vibration mat + bolted cast-iron plinth
        add_box(bm_rubber, (cx, cy, 0.114), (0.88, 0.74, 0.028))
        add_box(bm_iron, (cx, cy, 0.152), (0.84, 0.70, 0.054))
        for ox in (-0.35, 0.35):
            for oy in (-0.28, 0.28):
                add_bolt(bm_brass, (cx + ox, cy + oy, 0.188), radius=0.018, height=0.018)

        # Bolted bottom circular tank flange (12 bolts)
        add_cylinder(bm_iron, (cx, cy, 0.205), 0.315, 0.315, 0.050, segments=24)
        for k in range(12):
            ang = 2.0 * math.pi * k / 12.0
            add_bolt(bm_steel, (cx + math.cos(ang) * 0.288, cy + math.sin(ang) * 0.288, 0.238),
                     radius=0.011, height=0.012)

        # Ribbed Enamel-Teal Pressure Vessel Barrel (Z: 0.23 .. 0.92)
        add_cylinder(bm_teal, (cx, cy, 0.575), 0.262, 0.262, 0.69, segments=24)
        # 8 external vertical cooling ribs around tank perimeter
        for k in range(8):
            ang = math.radians(k * 45.0 + 22.5)
            rx = cx + math.cos(ang) * 0.272
            ry = cy + math.sin(ang) * 0.272
            add_box(bm_teal, (rx, ry, 0.575), (0.036, 0.024, 0.62), rot_euler=(0, 0, ang))
        # 3 heavy cast-iron reinforcement hoop rings
        for hz in (0.36, 0.58, 0.80):
            add_cylinder(bm_iron, (cx, cy, hz), 0.282, 0.282, 0.034, segments=24)

        # Bolted top flange + domed pressure head
        add_cylinder(bm_iron, (cx, cy, 0.935), 0.305, 0.305, 0.044, segments=24)
        for k in range(12):
            ang = 2.0 * math.pi * k / 12.0
            add_bolt(bm_steel, (cx + math.cos(ang) * 0.278, cy + math.sin(ang) * 0.278, 0.964),
                     radius=0.011, height=0.012)
        add_cylinder(bm_iron, (cx, cy, 0.985), 0.255, 0.195, 0.060, segments=24)

        # Twin Multi-Shed White Porcelain HV Insulator Bushings + Brass Terminal Nuts
        for dx_b in (-0.095, 0.095):
            bx = cx + dx_b
            # Base mounting collar
            add_cylinder(bm_iron, (bx, cy, 1.028), 0.056, 0.050, 0.030, segments=14)
            # Porcelain core barrel
            add_cylinder(bm_ceramic, (bx, cy, 1.130), 0.038, 0.032, 0.180, segments=16)
            # 4 crisp overhanging ceramic weather sheds
            for sh in range(4):
                sz = 1.058 + sh * 0.042
                sr = 0.060 - sh * 0.003
                add_cylinder(bm_ceramic, (bx, cy, sz), sr, sr * 0.78, 0.018, segments=16)
            # Brass terminal stud + double hex nut + lug cap
            add_cylinder(bm_brass, (bx, cy, 1.242), 0.026, 0.026, 0.050, segments=6)
            add_cylinder(bm_brass, (bx, cy, 1.275), 0.036, 0.032, 0.026, segments=12)

        # Side brass pressure relief valve / oil gauge boss
        add_cylinder(bm_brass, (cx + sx * 0.275, cy, 0.68), 0.036, 0.036, 0.055, segments=12, rot_euler=(0, math.pi * 0.5, 0))

        # Flanged Copper Conduit Pipe from Capacitor HV Bushings -> Motor Terminal Hood
        # Busbar tie bridge between the two bushings
        add_box(bm_copper, (cx, cy, 1.275), (0.22, 0.034, 0.018))
        bus_pts = [
            Vector((cx, cy, 1.280)),
            Vector((cx, cy + 0.14, 1.38)),
            Vector((sx * 1.62, -1.04, 1.36)),
            Vector((sx * 1.62, -0.78, 1.18)),
            Vector((sx * 1.62, -0.56, 1.14)),
        ]
        add_tube_along_points(bm_copper, bus_pts, radius=0.030, segments=12, cap_ends=True)
        # Flanged brass pipe unions & intermediate support clamp
        add_pipe_collar(bm_brass, bus_pts[0], bus_pts[1], 0.35, 0.044, 0.042)
        add_pipe_collar(bm_brass, bus_pts[1], bus_pts[2], 0.50, 0.044, 0.042)
        add_pipe_collar(bm_brass, bus_pts[2], bus_pts[3], 0.50, 0.044, 0.042)
        add_pipe_collar(bm_brass, bus_pts[3], bus_pts[4], 0.72, 0.046, 0.042)

    # =========================================================================
    # 4. OVERHEAD HEAVY COPPER BUSBAR ARCHES + CERAMIC STANDOFF INSULATORS
    # =========================================================================
    for dy_off in (-0.085, 0.085):
        by = -0.35 + dy_off
        bridge_pts = [
            Vector(( 1.62, by, 1.31)),
            Vector(( 1.56, by, 1.72)),
            Vector(( 1.14, by, 2.12)),
            Vector(( 0.00, by, 2.26)),
            Vector((-1.14, by, 2.12)),
            Vector((-1.56, by, 1.72)),
            Vector((-1.62, by, 1.31)),
        ]
        add_tube_along_points(bm_copper, bridge_pts, radius=0.026, segments=12, cap_ends=True)
        for j in range(len(bridge_pts) - 1):
            add_pipe_collar(bm_brass, bridge_pts[j], bridge_pts[j + 1], 0.50, 0.037, 0.036)

    # Ceramic standoff insulators bolted DIRECTLY onto the 3 overhead cross-tie beams (zero floating!)
    # Compute exact busbar arch height at each cross-tie X via piecewise linear interpolation
    bus_x_profile = [(1.62, 1.31), (1.56, 1.72), (1.14, 2.12), (0.00, 2.26)]
    def interp_bus_z(ax_abs):
        for i in range(len(bus_x_profile) - 1):
            x0, z0 = bus_x_profile[i]
            x1, z1 = bus_x_profile[i + 1]
            if x1 <= ax_abs <= x0:
                t = (ax_abs - x1) / max(x0 - x1, 1e-5)
                return z1 + t * (z0 - z1)
        return 2.26

    for (tx, tz_beam) in tie_beam_coords:
        iz_bus = interp_bus_z(abs(tx))
        iz_base = tz_beam + 0.032
        # Cast-iron clamp saddle seated directly onto the overhead steel tie beam
        add_box(bm_iron, (tx, -0.35, tz_beam), (0.088, 0.28, 0.072))
        add_box(bm_iron, (tx, -0.35, iz_base + 0.014), (0.078, 0.27, 0.028))
        ins_h = max(0.06, iz_bus - iz_base - 0.032)
        ins_mid = iz_base + 0.026 + ins_h * 0.5
        for dy_off in (-0.085, 0.085):
            # Porcelain insulator column spanning from tie-beam saddle straight up to copper busbar
            add_cylinder(bm_ceramic, (tx, -0.35 + dy_off, ins_mid), 0.028, 0.024, ins_h, segments=12)
            for frac_s in (0.30, 0.65):
                sz_s = iz_base + 0.026 + ins_h * frac_s
                add_cylinder(bm_ceramic, (tx, -0.35 + dy_off, sz_s), 0.042, 0.038, 0.015, segments=12)
            add_box(bm_brass, (tx, -0.35 + dy_off, iz_bus), (0.050, 0.068, 0.044))

    # Main heavy copper power feed conduit: rises vertically out of Junction Box top gland -> Right Motor Hood
    feed_pts = [
        Vector((1.58, 1.50, 0.78)),
        Vector((1.58, 1.50, 0.92)),
        Vector((1.62, 1.16, 1.00)),
        Vector((1.62, 0.48, 1.14)),
        Vector((1.62, -0.14, 1.14)),
    ]
    add_tube_along_points(bm_copper, feed_pts, radius=0.030, segments=12, cap_ends=True)
    add_pipe_collar(bm_brass, feed_pts[1], feed_pts[2], 0.45, 0.044, 0.044)
    add_pipe_collar(bm_brass, feed_pts[2], feed_pts[3], 0.50, 0.044, 0.044)
    add_pipe_collar(bm_brass, feed_pts[3], feed_pts[4], 0.55, 0.044, 0.044)
    # Rubber waterproof gland where feed enters front of right motor terminal hood
    add_cylinder(bm_rubber, (1.62, -0.135, 1.14), 0.044, 0.036, 0.052, segments=12, rot_euler=(math.pi * 0.5, 0, 0))
    # Support bracket holding feed conduit down to right deck
    add_cylinder(bm_iron, (1.62, 0.78, 0.60), 0.022, 0.022, 0.96, segments=10)
    add_box(bm_iron, (1.62, 0.78, 0.118), (0.12, 0.12, 0.026))
    add_box(bm_brass, (1.62, 0.78, 1.08), (0.085, 0.065, 0.075))

    # =========================================================================
    # 5. CURVED RIVETED SPLASH GUARDS WITH ANGLE-IRON RIBS & RUBBER SKIRTS
    #    Clears spinning r = 1.34m paddle blades (hood at r = 1.46m) AND stays
    #    strictly outside the Y = +-0.96m overhead arch (ends at 44.5 deg -> |Y| = 1.04m)!
    # =========================================================================
    for sy in (-1, 1):
        # Smooth curved thick enamel-teal splash hood (11 deg .. 44.5 deg, zero arch intersection!)
        add_curved_plate_x(bm_teal, 0.0, 1.74, 0.0, AXLE_Z, radius=1.46, thickness=0.042,
                           ang_start_deg=11.0, ang_end_deg=44.5, sy_sign=sy, segs=10)

        # 4 Exterior curved steel angle-iron stiffening ribs + rivet rows
        for rx in (-0.84, -0.28, 0.28, 0.84):
            add_curved_plate_x(bm_steel, rx, 0.056, 0.0, AXLE_Z, radius=1.494, thickness=0.034,
                               ang_start_deg=10.5, ang_end_deg=45.0, sy_sign=sy, segs=10)
            for r_deg in (15.0, 23.0, 31.5, 40.0):
                ang = math.radians(r_deg)
                ry_r = sy * 1.516 * math.cos(ang)
                rz_r = AXLE_Z + 1.516 * math.sin(ang)
                rot_x = -sy * (math.pi * 0.5 - ang)
                add_rivet(bm_brass, (rx, ry_r, rz_r), radius=0.012, height=0.012, rot_euler=(rot_x, 0, 0))

        # Heavy top & bottom rolled edge stiffening flanges + horizontal rivet lines
        for e_deg in (11.5, 44.0):
            ang = math.radians(e_deg)
            ey = sy * 1.488 * math.cos(ang)
            ez = AXLE_Z + 1.488 * math.sin(ang)
            rot_x = -sy * (math.pi * 0.5 - ang)
            add_box(bm_iron, (0.0, ey, ez), (1.76, 0.056, 0.042), rot_euler=(rot_x, 0, 0))
            for rx_r in (-0.70, -0.42, -0.14, 0.14, 0.42, 0.70):
                add_rivet(bm_steel, (rx_r, sy * 1.510 * math.cos(ang), AXLE_Z + 1.510 * math.sin(ang)),
                          radius=0.011, height=0.010, rot_euler=(rot_x, 0, 0))

        # Heavy black industrial rubber splash skirt hanging from lower lip + steel clamp bar
        sk_ang = math.radians(10.5)
        sk_y = sy * 1.455 * math.cos(sk_ang)
        sk_z = AXLE_Z + 1.455 * math.sin(sk_ang)
        add_box(bm_rubber, (0.0, sk_y, sk_z - 0.105), (1.68, 0.022, 0.20))
        add_box(bm_steel, (0.0, sk_y + sy * 0.016, sk_z - 0.018), (1.70, 0.016, 0.036))

        # Bolted steel side support brackets connecting splash hood ends cleanly to overhead arch pillars
        for sx in (-1, 1):
            for b_deg, az_pillar, ax_pillar in ((18.0, 0.92, 1.04), (42.5, 1.62, 0.85)):
                ang = math.radians(b_deg)
                p_hood = Vector((sx * 0.87, sy * 1.46 * math.cos(ang), AXLE_Z + 1.46 * math.sin(ang)))
                p_arch = Vector((sx * ax_pillar, sy * 0.96, az_pillar))
                add_tube_along_points(bm_iron, [p_arch, p_hood], radius=0.024, segments=8, cap_ends=True)
                add_box(bm_iron, p_hood, (0.08, 0.09, 0.09))
                add_box(bm_steel, p_arch, (0.085, 0.085, 0.085))

    # =========================================================================
    # 6. FLAGSHIP NAUTICAL-INDUSTRIAL CONTROL CONSOLE (X = -1.58, Y = 1.35)
    #    EXACT Lever Pivots:
    #      Engine_ThrottleLever  -> (-1.80, 1.24, 1.10)
    #      Engine_DirectionLever -> (-1.36, 1.24, 1.10)
    # =========================================================================
    cx_c, cy_c = -1.58, 1.35

    # 6A. Rubber isolation mat + Heavy bolted cast-iron plinth + Hazard bumper
    add_box(bm_rubber, (cx_c, cy_c, 0.114), (0.86, 0.70, 0.026))
    add_box(bm_iron, (cx_c, cy_c, 0.165), (0.82, 0.66, 0.082))
    for ox in (-0.36, 0.36):
        for oy in (-0.28, 0.28):
            add_bolt(bm_brass, (cx_c + ox, cy_c + oy, 0.214), radius=0.016, height=0.016)
    add_box(bm_yellow, (cx_c, cy_c + 0.336, 0.168), (0.76, 0.020, 0.068))

    # 6B. Riveted Teal Pedestal Cabinet Body (Z: 0.20 .. 1.02)
    add_box(bm_teal, (cx_c, cy_c, 0.61), (0.76, 0.60, 0.82))
    # Corner vertical steel angle-iron trims + rivets
    for ox in (-0.382, 0.382):
        for oy in (-0.302, 0.302):
            add_box(bm_iron, (cx_c + ox, cy_c + oy, 0.61), (0.042, 0.042, 0.82))
            for rz in (0.30, 0.50, 0.70, 0.90):
                add_rivet(bm_steel, (cx_c + ox * 1.05, cy_c + oy * 1.05, rz), radius=0.009, height=0.008)

    # Front recessed access door frame (+Y face at Y = 1.65)
    add_box(bm_iron, (cx_c, cy_c + 0.305, 0.58), (0.62, 0.024, 0.62))
    add_box(bm_dark, (cx_c, cy_c + 0.314, 0.58), (0.54, 0.016, 0.54))
    # Side maintenance access door on outer -X wall with 2 brass hinges & T-handle
    add_box(bm_iron, (cx_c - 0.386, cy_c, 0.58), (0.024, 0.46, 0.56))
    for hz in (0.42, 0.74):
        add_cylinder(bm_brass, (cx_c - 0.402, cy_c - 0.22, hz), 0.014, 0.014, 0.075, segments=10)
    add_box(bm_brass, (cx_c - 0.415, cy_c + 0.16, 0.58), (0.032, 0.026, 0.026))
    add_box(bm_brass, (cx_c - 0.432, cy_c + 0.16, 0.58), (0.016, 0.024, 0.110))
    # Louvered side ventilation slats on +X wall
    for lz in (0.36, 0.43, 0.50, 0.57):
        add_box(bm_iron, (cx_c + 0.384, cy_c, lz), (0.026, 0.34, 0.028), rot_euler=(0, math.radians(-20.0), 0))

    # 6C. Upper Console Desk Hood + Recessed Angled Instrument Faceplate
    # Rear elevated bridge shelf (Y: 1.04 .. 1.32, Z: 1.02 .. 1.14) housing lever quadrants & top beacon
    add_box(bm_teal, (cx_c, 1.18, 1.075), (0.78, 0.28, 0.12))
    add_box(bm_iron, (cx_c, 1.18, 1.142), (0.80, 0.30, 0.022))

    # Sloped front instrument hood (Y: 1.32 .. 1.68, tilted down toward +Y operator by -24 deg)
    slope_ang = math.radians(-24.0)
    add_box(bm_teal, (cx_c, 1.49, 1.055), (0.78, 0.38, 0.13), rot_euler=(slope_ang, 0, 0))
    # Cast-iron outer instrument bezel border + recessed Mat_DarkPanel faceplate
    add_box(bm_iron, (cx_c, 1.505, 1.115), (0.72, 0.32, 0.026), rot_euler=(slope_ang, 0, 0))
    add_box(bm_dark, (cx_c, 1.508, 1.124), (0.64, 0.26, 0.016), rot_euler=(slope_ang, 0, 0))

    # 6D. Twin Detailed Brass-Bezel Analog Gauges on Angled Instrument Panel
    # Panel normal for rot_euler=(slope_ang, 0, 0) where slope_ang = -24 deg:
    # Local +Z points toward (0, -sin(-24), cos(-24)) = (0, +0.407, +0.914) -> facing front-up!
    n_panel = Vector((0.0, -math.sin(slope_ang), math.cos(slope_ang)))
    for g_idx, gx in enumerate((-1.73, -1.43)):
        g_base = Vector((gx, 1.515, 1.128))
        # Rear iron mounting flange + barrel housing
        add_cylinder(bm_iron, g_base + n_panel * 0.014, 0.106, 0.102, 0.028, segments=24, rot_euler=(slope_ang, 0, 0))
        # Double-stepped gleaming brass bezel ring
        add_ring_euler(bm_brass, g_base + n_panel * 0.030, 0.098, 0.078, 0.024, segments=28, rot_euler=(slope_ang, 0, 0))
        add_ring_euler(bm_brass, g_base + n_panel * 0.042, 0.092, 0.080, 0.012, segments=28, rot_euler=(slope_ang, 0, 0))
        # 3 bezel mounting bolts
        for k in range(3):
            a = math.radians(90 + k * 120)
            p_loc = Euler((slope_ang, 0, 0), 'XYZ').to_matrix() @ Vector((math.cos(a) * 0.096, math.sin(a) * 0.096, 0.024))
            add_bolt(bm_steel, g_base + p_loc, radius=0.008, height=0.009, rot_euler=(slope_ang, 0, 0))
        # Vintage cream analog dial face
        add_cylinder(bm_dial, g_base + n_panel * 0.024, 0.080, 0.080, 0.008, segments=24, rot_euler=(slope_ang, 0, 0))
        # Raised scale ticks, center needle hub & red pointer needle
        rot_m = Euler((slope_ang, 0, 0), 'XYZ').to_matrix()
        for t in range(9):
            ta = math.radians(-130.0 + t * 32.5)
            t_loc = rot_m @ Vector((math.sin(ta) * 0.062, math.cos(ta) * 0.062, 0.031))
            bm_t = bm_red_static if t >= 7 else bm_dark
            add_box(bm_t, g_base + t_loc, (0.005, 0.014, 0.005), rot_euler=(slope_ang, 0, -ta))
        # Pointer needle
        needle_a = math.radians(28.0 if g_idx == 0 else -35.0)
        n_loc = rot_m @ Vector((math.sin(needle_a) * 0.022, math.cos(needle_a) * 0.022, 0.034))
        add_box(bm_red_static, g_base + n_loc, (0.006, 0.056, 0.005), rot_euler=(slope_ang, 0, -needle_a))
        add_cylinder(bm_brass, g_base + n_panel * 0.036, 0.012, 0.010, 0.010, segments=12, rot_euler=(slope_ang, 0, 0))

    # 6E. Slotted Brass Lever Quadrants at EXACT Lever Pivot Positions
    throt_pivot = Vector((-1.80, 1.24, 1.10))
    dir_pivot = Vector((-1.36, 1.24, 1.10))
    for q_piv in (throt_pivot, dir_pivot):
        # Dark recessed slot base plate sitting on the rear console shelf
        add_box(bm_dark, (q_piv.x, q_piv.y, 1.152), (0.085, 0.24, 0.016))
        # Twin semicircular notched brass quadrant cheek plates flanking the lever slot (X = q_piv.x +- 0.028)
        for sx_q in (-1, 1):
            qx = q_piv.x + sx_q * 0.028
            for seg in range(7):
                a_deg = -55.0 + seg * (110.0 / 6.0)
                a = math.radians(a_deg)
                # Arc radius 0.115 around pivot (clears lever shaft!)
                qy = q_piv.y + 0.115 * math.sin(a)
                qz = q_piv.z + 0.115 * math.cos(a)
                add_box(bm_brass, (qx, qy, qz), (0.014, 0.032, 0.032), rot_euler=(-a, 0, 0))
            # Quadrant base mounting foot + bolts
            add_box(bm_brass, (qx, q_piv.y, 1.156), (0.022, 0.22, 0.014))
            for by_q in (-0.09, 0.09):
                add_bolt(bm_steel, (qx, q_piv.y + by_q, 1.168), radius=0.008, height=0.008)

    # 6F. Top Wire-Cage Status Beacon on Console Bridge Shelf (centered between levers at X = -1.58, Y = 1.14, Z = 1.15)
    bc_x, bc_y, bc_z = -1.58, 1.14, 1.153
    # Bolted cast-iron flanged base & socket collar
    add_cylinder(bm_iron, (bc_x, bc_y, bc_z + 0.010), 0.076, 0.070, 0.020, segments=20)
    for k in range(4):
        a = math.radians(45 + k * 90)
        add_bolt(bm_brass, (bc_x + math.cos(a) * 0.060, bc_y + math.sin(a) * 0.060, bc_z + 0.024), radius=0.007, height=0.008)
    add_cylinder(bm_iron, (bc_x, bc_y, bc_z + 0.036), 0.056, 0.052, 0.034, segments=20)
    # Protective wire guard cage rings & vertical ribs
    add_ring_z(bm_iron, (bc_x, bc_y, bc_z + 0.098), 0.062, 0.054, 0.010, segments=20)
    add_ring_z(bm_iron, (bc_x, bc_y, bc_z + 0.152), 0.058, 0.050, 0.010, segments=20)
    add_ring_z(bm_iron, (bc_x, bc_y, bc_z + 0.190), 0.040, 0.033, 0.009, segments=16)
    add_box(bm_iron, (bc_x, bc_y, bc_z + 0.196), (0.078, 0.009, 0.009))
    add_box(bm_iron, (bc_x, bc_y, bc_z + 0.196), (0.009, 0.078, 0.009))
    for k in range(4):
        a = math.radians(k * 90)
        add_box(bm_iron, (bc_x + math.cos(a) * 0.056, bc_y + math.sin(a) * 0.056, bc_z + 0.118),
                (0.010, 0.010, 0.138), rot_euler=(0, 0, a))

    # =========================================================================
    # 7. WATERPROOF POWER TERMINAL BOX (jbox = (1.58, 1.56, 0.50))
    #    EXACT Wire Terminal Posts (PowerEndpoint.cs:400-401):
    #      Red  -> (1.44, 1.79..1.84, 0.42)  (anchor at (1.44, 1.81, 0.42))
    #      Blue -> (1.72, 1.79..1.84, 0.42)  (anchor at (1.72, 1.81, 0.42))
    # =========================================================================
    jbox = Vector((1.58, 1.56, 0.50))

    # Rubber pad + bolted cast-iron pedestal stand
    add_box(bm_rubber, (jbox.x, jbox.y, 0.114), (0.48, 0.40, 0.026))
    add_box(bm_iron, (jbox.x, jbox.y, 0.145), (0.44, 0.36, 0.040))
    for ox in (-0.17, 0.17):
        for oy in (-0.13, 0.13):
            add_bolt(bm_brass, (jbox.x + ox, jbox.y + oy, 0.173), radius=0.014, height=0.014)
    add_box(bm_iron, (jbox.x, jbox.y, 0.245), (0.34, 0.28, 0.165))

    # Ribbed cast-iron waterproof enclosure body (Y: 1.37 .. 1.75, Z: 0.28 .. 0.74)
    add_box(bm_iron, jbox, (0.56, 0.38, 0.46))
    # Side cooling / reinforcement ribs
    for sx_j in (-1, 1):
        for rz in (0.37, 0.46, 0.55, 0.64):
            add_box(bm_iron, (jbox.x + sx_j * 0.29, jbox.y, rz), (0.026, 0.32, 0.024))
    # Sloped overhanging waterproof rain hood + gasket + 6 lid bolts
    add_box(bm_rubber, jbox + Vector((0.0, 0.0, 0.236)), (0.58, 0.40, 0.016))
    add_box(bm_iron, jbox + Vector((0.0, 0.015, 0.264)), (0.62, 0.45, 0.044), rot_euler=(-0.10, 0, 0))
    for ox in (-0.25, 0.0, 0.25):
        for oy in (-0.16, 0.18):
            add_bolt(bm_brass, jbox + Vector((ox, oy, 0.292 - oy * 0.10)), radius=0.012, height=0.012)

    # Recessed front terminal faceplate (+Y at Y = 1.755)
    add_box(bm_dark, (jbox.x, 1.755, jbox.z), (0.48, 0.016, 0.38))
    # Rubber top cable gland where main copper power feed exits
    add_cylinder(bm_rubber, (1.58, 1.50, 0.785), 0.052, 0.042, 0.060, segments=14)
    add_cylinder(bm_brass, (1.58, 1.50, 0.822), 0.046, 0.046, 0.024, segments=6)
    # Bottom waterproof deck cable gland (aligning with GetJunctionCableBasePosition)
    add_cylinder(bm_rubber, (1.58, 1.66, 0.26), 0.046, 0.040, 0.070, segments=12)

    # Status Lamp Stepped Brass Bezel on Junction Box Front (Y = 1.765, Z = 0.63)
    add_ring_euler(bm_brass, (jbox.x, 1.772, jbox.z + 0.13), 0.058, 0.040, 0.028, segments=18, rot_euler=(math.pi * 0.5, 0, 0))

    # White Ceramic Insulator Bushings & Protective Flanges around Red & Blue Terminal Posts
    for tx in (1.44, 1.72):
        add_cylinder(bm_iron, (tx, 1.762, 0.42), 0.062, 0.058, 0.024, segments=16, rot_euler=(math.pi * 0.5, 0, 0))
        add_cylinder(bm_ceramic, (tx, 1.778, 0.42), 0.050, 0.044, 0.028, segments=16, rot_euler=(math.pi * 0.5, 0, 0))

    # =========================================================================
    # CREATE ALL STATIC STRUCTURAL MESH OBJECTS (Added to bake_objs for AO)
    # =========================================================================
    bake_objs.append(create_mesh_object("Engine_WoodDeckFrame", bm_wood, mat_wood, smooth=False, bevel_width=0.005))
    bake_objs.append(create_mesh_object("Engine_IronChassis", bm_iron, mat_iron, smooth=False, bevel_width=0.0))
    bake_objs.append(create_mesh_object("Engine_SteelFittings", bm_steel, mat_steel, smooth=False, bevel_width=0.0))
    bake_objs.append(create_mesh_object("Engine_MotorHousings", bm_teal, mat_teal, smooth=False, bevel_width=0.0))
    bake_objs.append(create_mesh_object("Engine_CopperWindings", bm_copper, mat_copper, smooth=True))
    bake_objs.append(create_mesh_object("Engine_BrassFittings", bm_brass, mat_brass, smooth=True))
    bake_objs.append(create_mesh_object("Engine_CeramicInsulators", bm_ceramic, mat_ceramic, smooth=True))
    bake_objs.append(create_mesh_object("Engine_HazardTrim", bm_yellow, mat_yellow, smooth=False, bevel_width=0.003))
    bake_objs.append(create_mesh_object("Engine_DarkPanels", bm_dark, mat_dark, smooth=False, bevel_width=0.003))
    bake_objs.append(create_mesh_object("Engine_RubberParts", bm_rubber, mat_rubber, smooth=False, bevel_width=0.003))
    bake_objs.append(create_mesh_object("Engine_GaugeDials", bm_dial, mat_dial, smooth=True))

    # Static Red & Blue Power Terminal Posts (EXACT coordinates for PowerEndpoint.cs!)
    # Combine gauge red marks with red terminal post OR keep terminal posts clean separate objects
    bake_objs.append(create_mesh_object("Engine_GaugeRedAccents", bm_red_static, mat_red, smooth=False))

    bm_red_term = bmesh.new()
    add_cylinder(bm_red_term, (1.44, 1.805, 0.42), 0.038, 0.036, 0.068, segments=16, rot_euler=(math.pi * 0.5, 0, 0))
    add_cylinder(bm_red_term, (1.44, 1.838, 0.42), 0.044, 0.034, 0.022, segments=16, rot_euler=(math.pi * 0.5, 0, 0))
    add_cylinder(bm_red_term, (1.44, 1.852, 0.42), 0.022, 0.018, 0.016, segments=6, rot_euler=(math.pi * 0.5, 0, 0))
    bake_objs.append(create_mesh_object("Engine_RedTerminal", bm_red_term, mat_red, smooth=True))

    bm_blue_term = bmesh.new()
    add_cylinder(bm_blue_term, (1.72, 1.805, 0.42), 0.038, 0.036, 0.068, segments=16, rot_euler=(math.pi * 0.5, 0, 0))
    add_cylinder(bm_blue_term, (1.72, 1.838, 0.42), 0.044, 0.034, 0.022, segments=16, rot_euler=(math.pi * 0.5, 0, 0))
    add_cylinder(bm_blue_term, (1.72, 1.852, 0.42), 0.022, 0.018, 0.016, segments=6, rot_euler=(math.pi * 0.5, 0, 0))
    bake_objs.append(create_mesh_object("Engine_BlueTerminal", bm_blue_term, mat_blue, smooth=True))

    # =========================================================================
    # 8. ANIMATED PARTS (EXACT Names & Pivots, ao_only_local=True!)
    # =========================================================================
    # 8A. Central Massive Paddlewheel — Metal Hub, Gusseted Spokes, Rims & Clamps
    #     Pivot: (0.0, 0.0, 0.74)
    bm_wheel_metal = bmesh.new()
    bm_wheel_wood = bmesh.new()

    # Main heavy drive axle with bearing journal steps & key collars
    add_cylinder(bm_wheel_metal, (0.0, 0.0, AXLE_Z), 0.115, 0.115, 2.54, segments=20, rot_euler=(0, math.pi * 0.5, 0))
    for rx in (-0.64, 0.0, 0.64):
        # Heavy cast-iron split hub + side bolt flange + 8 radial hub bolts
        add_cylinder(bm_wheel_metal, (rx, 0.0, AXLE_Z), 0.235, 0.235, 0.135, segments=20, rot_euler=(0, math.pi * 0.5, 0))
        add_cylinder(bm_wheel_metal, (rx, 0.0, AXLE_Z), 0.265, 0.265, 0.045, segments=20, rot_euler=(0, math.pi * 0.5, 0))
        for b_i in range(8):
            ang = 2.0 * math.pi * b_i / 8.0
            for sx_b in (-1, 1):
                add_bolt(bm_wheel_metal, (rx + sx_b * 0.072, 0.185 * math.cos(ang), AXLE_Z + 0.185 * math.sin(ang)),
                         radius=0.015, height=0.014, rot_euler=(0, math.pi * 0.5, 0))

        # Twin concentric riveted wheel rims (outer r=1.14, inner r=0.70)
        add_ring_x(bm_wheel_metal, (rx, 0.0, AXLE_Z), radius=1.14, thickness_rad=0.080, width_x=0.072, segments=32)
        add_ring_x(bm_wheel_metal, (rx, 0.0, AXLE_Z), radius=0.70, thickness_rad=0.058, width_x=0.058, segments=24)

        # 8 Gusseted radial spoke arms (I-ribbed profile + hub & rim gussets)
        for s in range(8):
            ang = 2.0 * math.pi * s / 8.0
            ca, sa = math.cos(ang), math.sin(ang)
            add_box(bm_wheel_metal, (rx, 0.64 * ca, AXLE_Z + 0.64 * sa), (0.048, 0.94, 0.072), rot_euler=(ang, 0, 0))
            add_box(bm_wheel_metal, (rx, 0.64 * ca, AXLE_Z + 0.64 * sa), (0.076, 0.92, 0.026), rot_euler=(ang, 0, 0))
            # Rim gusset plate + rivet
            add_box(bm_wheel_metal, (rx, 1.04 * ca, AXLE_Z + 1.04 * sa), (0.086, 0.10, 0.115), rot_euler=(ang, 0, 0))

    # 10 Heavy Chamfered Hardwood Paddle Blades with Steel Clamp Straps, Bolts & Wear Shoes
    num_blades = 10
    for b in range(num_blades):
        ang = 2.0 * math.pi * b / num_blades
        ca, sa = math.cos(ang), math.sin(ang)
        # Split each hardwood blade into 2 thick chamfered oak planks for realistic seam
        for r_off in (-0.074, 0.074):
            r_p = 1.17 + r_off
            add_box(bm_wheel_wood, (0.0, r_p * ca, AXLE_Z + r_p * sa), (1.44, 0.138, 0.056), rot_euler=(ang, 0, 0))
        # Reinforced steel outer leading-edge wear shoe
        add_box(bm_wheel_metal, (0.0, 1.320 * ca, AXLE_Z + 1.320 * sa), (1.46, 0.042, 0.072), rot_euler=(ang, 0, 0))
        # 3 heavy bolted steel blade clamp straps & brackets per blade
        for rx in (-0.64, 0.0, 0.64):
            add_box(bm_wheel_metal, (rx, 1.16 * ca, AXLE_Z + 1.16 * sa), (0.092, 0.30, 0.086), rot_euler=(ang, 0, 0))
            for r_b in (1.09, 1.24):
                # Clamping bolts through blade strap
                ty, tz = -sa, ca
                for side_b in (-1, 1):
                    bp = Vector((rx, r_b * ca + side_b * 0.048 * ty, AXLE_Z + r_b * sa + side_b * 0.048 * tz))
                    add_bolt(bm_wheel_metal, bp, radius=0.014, height=0.014, rot_euler=(ang + math.pi * 0.5, 0, 0))

    bake_objs.append(create_mesh_object("Engine_PaddleWheel_Metal", bm_wheel_metal, mat_steel_rot,
                                        smooth=False, bevel_width=0.0, origin=(0.0, 0.0, AXLE_Z)))
    bake_objs.append(create_mesh_object("Engine_PaddleWheel_Blades", bm_wheel_wood, mat_wood_paddle,
                                        smooth=False, bevel_width=0.006, origin=(0.0, 0.0, AXLE_Z)))

    # 8B. Twin 18-Tooth Spoked Bull Gears (Pivot: (0.0, 0.0, 0.74))
    bm_bull = bmesh.new()
    for sx in (-1, 1):
        add_spoked_gear_x(bm_bull, (sx * 1.17, 0.0, AXLE_Z), pitch_r=0.34, width_x=0.115,
                          teeth=18, tooth_h=0.056, spoked=True)
    bake_objs.append(create_mesh_object("Engine_BullGears", bm_bull, mat_steel_rot,
                                        smooth=False, bevel_width=0.0, origin=(0.0, 0.0, AXLE_Z)))

    # 8C. Twin 10-Tooth Pinion Gears & Flanged Drive Couplings (Pivot: (0.0, -0.515, 0.74))
    py = -0.515
    bm_pinion = bmesh.new()
    for sx in (-1, 1):
        gx = sx * 1.17
        add_spoked_gear_x(bm_pinion, (gx, py, AXLE_Z), pitch_r=0.145, width_x=0.125,
                          teeth=10, tooth_h=0.048, spoked=False)
        # Stepped horizontal coupling shaft + bolted flexible coupling disc
        add_cylinder(bm_pinion, (sx * 1.34, py, AXLE_Z), 0.068, 0.068, 0.36, segments=16, rot_euler=(0, math.pi * 0.5, 0))
        add_cylinder(bm_pinion, (sx * 1.32, py, AXLE_Z), 0.112, 0.112, 0.048, segments=16, rot_euler=(0, math.pi * 0.5, 0))
        for k in range(6):
            ang = math.radians(k * 60.0)
            add_bolt(bm_pinion, (sx * 1.348, py + math.cos(ang) * 0.088, AXLE_Z + math.sin(ang) * 0.088),
                     radius=0.010, height=0.010, rot_euler=(0, math.pi * 0.5, 0))
    bake_objs.append(create_mesh_object("Engine_PinionGears", bm_pinion, mat_steel_rot,
                                        smooth=False, bevel_width=0.0, origin=(0.0, py, AXLE_Z)))

    # 8D. Ergonomic Knurled Throttle Lever (EXACT Pivot: (-1.80, 1.24, 1.10))
    bm_throt = bmesh.new()
    add_cylinder(bm_throt, throt_pivot, 0.046, 0.046, 0.082, segments=16, rot_euler=(0, math.pi * 0.5, 0))
    add_cylinder(bm_throt, throt_pivot, 0.028, 0.028, 0.106, segments=12, rot_euler=(0, math.pi * 0.5, 0))
    # Tapered forged shaft rising cleanly through the brass quadrant slot
    add_cylinder(bm_throt, throt_pivot + Vector((0, 0.055, 0.195)), 0.022, 0.015, 0.39, segments=12, rot_euler=(-0.27, 0, 0))
    # Detent collar midway along shaft
    add_cylinder(bm_throt, throt_pivot + Vector((0, 0.042, 0.150)), 0.028, 0.026, 0.045, segments=12, rot_euler=(-0.27, 0, 0))
    # Ergonomic knurled T-handle grip + flared end caps + squeeze trigger
    grip_t = throt_pivot + Vector((0, 0.105, 0.385))
    add_cylinder(bm_throt, grip_t, 0.036, 0.036, 0.112, segments=16, rot_euler=(0, math.pi * 0.5, 0))
    for sx_g in (-0.054, -0.024, 0.0, 0.024, 0.054):
        r_g = 0.044 if abs(sx_g) > 0.04 else 0.040
        add_cylinder(bm_throt, grip_t + Vector((sx_g, 0, 0)), r_g, r_g, 0.014, segments=16, rot_euler=(0, math.pi * 0.5, 0))
    add_box(bm_throt, grip_t + Vector((0, -0.028, -0.038)), (0.046, 0.014, 0.036), rot_euler=(-0.27, 0, 0))
    bake_objs.append(create_mesh_object("Engine_ThrottleLever", bm_throt, mat_red_rot,
                                        smooth=True, origin=throt_pivot))

    # 8E. Ergonomic Brass Direction Lever (EXACT Pivot: (-1.36, 1.24, 1.10))
    bm_dir = bmesh.new()
    add_cylinder(bm_dir, dir_pivot, 0.046, 0.046, 0.082, segments=16, rot_euler=(0, math.pi * 0.5, 0))
    add_cylinder(bm_dir, dir_pivot, 0.028, 0.028, 0.106, segments=12, rot_euler=(0, math.pi * 0.5, 0))
    add_cylinder(bm_dir, dir_pivot + Vector((0, -0.046, 0.185)), 0.022, 0.015, 0.37, segments=12, rot_euler=(0.24, 0, 0))
    add_cylinder(bm_dir, dir_pivot + Vector((0, -0.036, 0.145)), 0.028, 0.026, 0.045, segments=12, rot_euler=(0.24, 0, 0))
    # Nautical telegraph knurled brass cross-bar grip with chamfered end bosses
    grip_d = dir_pivot + Vector((0, -0.088, 0.365))
    add_cylinder(bm_dir, grip_d, 0.032, 0.032, 0.124, segments=16, rot_euler=(0, math.pi * 0.5, 0))
    for sx_g in (-0.060, -0.026, 0.0, 0.026, 0.060):
        r_g = 0.041 if abs(sx_g) > 0.04 else 0.036
        add_cylinder(bm_dir, grip_d + Vector((sx_g, 0, 0)), r_g, r_g, 0.014, segments=16, rot_euler=(0, math.pi * 0.5, 0))
    bake_objs.append(create_mesh_object("Engine_DirectionLever", bm_dir, mat_brass_rot,
                                        smooth=True, origin=dir_pivot))

    # =========================================================================
    # 9. NON-AO DYNAMIC & DECAL OBJECTS (EXCLUDED from AO UV packing!)
    # =========================================================================
    # 9A. Dynamic Status Indicator LEDs (Console Top Beacon Lens + Junction Box Status Lamp)
    bm_led = bmesh.new()
    # Top caged beacon dome lens on control console
    add_cylinder(bm_led, (bc_x, bc_y, bc_z + 0.108), 0.045, 0.041, 0.112, segments=20)
    add_cylinder(bm_led, (bc_x, bc_y, bc_z + 0.172), 0.041, 0.026, 0.020, segments=20)
    # Front status lamp lens on waterproof power junction box
    add_cylinder(bm_led, (jbox.x, 1.778, jbox.z + 0.13), 0.042, 0.034, 0.032, segments=16, rot_euler=(math.pi * 0.5, 0, 0))
    create_mesh_object("Engine_IndicatorLed", bm_led, mat_led, smooth=True)

    # 9B. Riveted Warning Decal Plaques (clean [0,1] UV0, facing +Y with rotZ = pi!)
    # High-Voltage plaque on front recessed console access door
    create_decal_plate("Engine_Decal_HV", (cx_c, cy_c + 0.326, 0.58), 0.36, 0.26, 0.012,
                       (0.0, math.radians(1.5), math.pi), mat_warn_hv)
    # Hot-Surface / Rotating-Machinery warning plaque centered on front splash guard face (28 deg)
    hot_ang = math.radians(28.0)
    hot_y = 1.492 * math.cos(hot_ang)
    hot_z = AXLE_Z + 1.492 * math.sin(hot_ang)
    # Tilt to lie flush on the front (+Y) curved splash guard at 28 deg elevation
    create_decal_plate("Engine_Decal_Hot", (0.0, hot_y, hot_z), 0.36, 0.24, 0.012,
                       (-hot_ang, 0.0, math.pi), mat_warn_hot)

    # =========================================================================
    # 10. BAKE 1024x1024 CYCLES CONTACT AO ATLAS & EXPORT .blend + .obj
    # =========================================================================
    bake_ao_atlas(bake_objs, source_bake_mats)

    blend_path = os.path.join(OUT_DIR, "electric_engine.blend")
    obj_path = os.path.join(OUT_DIR, "electric_engine.obj")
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
    mesh_objs = [o for o in bpy.data.objects if o.type == 'MESH']
    used_mats = set()
    for obj in sorted(mesh_objs, key=lambda x: x.name):
        obj.data.calc_loop_triangles()
        tris = len(obj.data.loop_triangles)
        total_tris += tris
        for m in obj.data.materials:
            if m:
                used_mats.add(m.name)
    print(f"[ElectricEngine] Exported {obj_path} (parts={len(mesh_objs)}, total triangles={total_tris})")
    print(f"[ElectricEngine] Exported materials ({len(used_mats)}): {sorted(used_mats)}")

    # =========================================================================
    # 11. CLEAN STUDIO PREVIEWS (Zero fake background raft floor tiles!)
    # =========================================================================
    for lname, lloc, lrot, energy, lcol in [
        ("KeySun",  (5.0,  5.5, 6.5), (math.radians(46), 0.0, math.radians(-142)), 3.6, (1.0, 0.96, 0.88)),
        ("FillSun", (-5.5, 4.0, 4.2), (math.radians(54), 0.0, math.radians(130)),  1.6, (0.76, 0.88, 1.0)),
        ("RimSun",  (0.0, -6.0, 4.5), (math.radians(52), 0.0, 0.0),                1.5, (0.98, 0.90, 0.82)),
    ]:
        ldata = bpy.data.lights.new(lname, type='SUN')
        ldata.energy = energy
        ldata.color = lcol
        lobj = bpy.data.objects.new(lname, ldata)
        bpy.context.collection.objects.link(lobj)
        lobj.location = Vector(lloc)
        lobj.rotation_euler = Euler(lrot, 'XYZ')

    hero_path = os.path.join(OUT_DIR, "preview_hero.png")
    rear_path = os.path.join(OUT_DIR, "preview_rear.png")
    render_preview((4.75, 5.10, 3.35), (0.0, 0.0, 0.88), hero_path)
    render_preview((-4.85, -4.85, 3.65), (0.0, 0.0, 0.88), rear_path)
    print(f"[ElectricEngine] Rendered {hero_path} and {rear_path}")


if __name__ == "__main__":
    build_electric_engine()
