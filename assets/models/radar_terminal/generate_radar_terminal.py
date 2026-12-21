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
    create_part_mesh,
    append_common_part,
    blender_to_unity_pos,
    blender_to_unity_dir,
)

# =============================================================================
# Naval CIC Phased Array Radar & Fire-Control Terminal Console (相控阵雷达终端, 29028)
# Diegetic Military Button-Operated Edition (Zero 2D Popup UI!)
# Coordinate System (Unity VisualRoot = Identity):
#   Blender (bx, by, bz) -> Unity (-bx, bz, -by)
#   Operator Front (+Z in Unity) = -Y (Blender)
#   Operator LEFT  (+X in Unity) = -X (Blender) -> Power, 4-Digit Freq Dials, Left Nav Screen
#   Operator CENTER              =  0 (Blender) -> Live PPI Scope + 8 MFD Bezel Keys + Trackball + Target Keys
#   Operator RIGHT (-X in Unity) = +X (Blender) -> Right Fire-Control Screen + Red Flip-Guard ARM + FIRE + SALVO
# =============================================================================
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
    bump_strength=0.16,
    edge_wear_strength=0.52,
    edge_wear_color=(0.56, 0.60, 0.65),
    edge_wear_metallic=None,
    rust_amount=0.12,
    soot_amount=0.24,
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
    noise_macro.inputs["Scale"].default_value = 3.2
    noise_macro.inputs["Detail"].default_value = 6.0
    noise_macro.inputs["Roughness"].default_value = 0.60
    nt.links.new(geom.outputs["Position"], noise_macro.inputs["Vector"])

    noise_mid = nt.nodes.new("ShaderNodeTexNoise")
    noise_mid.inputs["Scale"].default_value = 14.0
    noise_mid.inputs["Detail"].default_value = 5.0
    noise_mid.inputs["Roughness"].default_value = 0.62
    nt.links.new(geom.outputs["Position"], noise_mid.inputs["Vector"])

    col_lin = srgb_rgba(color)[:3]

    if style == "hazard":
        add_xy = nt.nodes.new("ShaderNodeMath")
        add_xy.operation = 'ADD'
        nt.links.new(sep_pos.outputs["X"], add_xy.inputs[0])
        nt.links.new(sep_pos.outputs["Y"], add_xy.inputs[1])

        mul_freq = nt.nodes.new("ShaderNodeMath")
        mul_freq.operation = 'MULTIPLY'
        mul_freq.inputs[1].default_value = 6.5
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
    else:
        mix_base = nt.nodes.new("ShaderNodeMix")
        mix_base.data_type = 'RGBA'
        lo_mul = 0.91 if style == "white_paint" else 0.86
        hi_mul = 1.04 if style == "white_paint" else 1.12
        mix_base.inputs["A"].default_value = (col_lin[0] * lo_mul, col_lin[1] * lo_mul, col_lin[2] * lo_mul, 1.0)
        mix_base.inputs["B"].default_value = (min(0.94, col_lin[0] * hi_mul), min(0.94, col_lin[1] * hi_mul), min(0.94, col_lin[2] * hi_mul), 1.0)
        nt.links.new(noise_macro.outputs["Fac"], mix_base.inputs["Factor"])
        base_col_socket = mix_base.outputs["Result"]

    ao_node = nt.nodes.new("ShaderNodeAmbientOcclusion")
    ao_node.samples = 8
    ao_node.inputs["Distance"].default_value = 0.34

    ao_pow = nt.nodes.new("ShaderNodeMath")
    ao_pow.name = "OUT_AO"
    ao_pow.operation = 'POWER'
    ao_pow.inputs[1].default_value = 1.35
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
    rust_fac.inputs[1].default_value = min(1.0, rust_amount * 1.25)
    nt.links.new(rust_noise.outputs["Value"], rust_fac.inputs[0])

    mix_rust = nt.nodes.new("ShaderNodeMix")
    mix_rust.data_type = 'RGBA'
    mix_rust.inputs["B"].default_value = srgb_rgba((0.34, 0.22, 0.12))
    nt.links.new(rust_fac.outputs["Value"], mix_rust.inputs["Factor"])
    nt.links.new(base_col_socket, mix_rust.inputs["A"])

    soot_fac = nt.nodes.new("ShaderNodeMath")
    soot_fac.operation = 'MULTIPLY'
    soot_fac.inputs[1].default_value = soot_amount
    nt.links.new(inv_ao.outputs["Value"], soot_fac.inputs[0])

    mix_soot = nt.nodes.new("ShaderNodeMix")
    mix_soot.data_type = 'RGBA'
    mix_soot.inputs["B"].default_value = srgb_rgba((0.09, 0.10, 0.12))
    nt.links.new(soot_fac.outputs["Value"], mix_soot.inputs["Factor"])
    nt.links.new(mix_rust.outputs["Result"], mix_soot.inputs["A"])

    bevel_node = nt.nodes.new("ShaderNodeBevel")
    bevel_node.samples = 4
    bevel_node.inputs["Radius"].default_value = 0.020

    dot_edge = nt.nodes.new("ShaderNodeVectorMath")
    dot_edge.operation = 'DOT_PRODUCT'
    nt.links.new(geom.outputs["Normal"], dot_edge.inputs[0])
    nt.links.new(bevel_node.outputs["Normal"], dot_edge.inputs[1])

    edge_raw = nt.nodes.new("ShaderNodeMapRange")
    edge_raw.inputs["From Min"].default_value = 0.86
    edge_raw.inputs["From Max"].default_value = 0.992
    edge_raw.inputs["To Min"].default_value = edge_wear_strength
    edge_raw.inputs["To Max"].default_value = 0.0
    edge_raw.clamp = True
    nt.links.new(dot_edge.outputs["Value"], edge_raw.inputs["Value"])

    chip_mod = nt.nodes.new("ShaderNodeMapRange")
    chip_mod.inputs["From Min"].default_value = 0.30
    chip_mod.inputs["From Max"].default_value = 0.72
    chip_mod.inputs["To Min"].default_value = 0.40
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

    met_wear_target = edge_wear_metallic if edge_wear_metallic is not None else min(0.95, metallic + 0.16)
    mix_met = nt.nodes.new("ShaderNodeMix")
    mix_met.name = "OUT_METALLIC"
    mix_met.data_type = 'FLOAT'
    mix_met.inputs["A"].default_value = metallic
    mix_met.inputs["B"].default_value = met_wear_target
    nt.links.new(edge_fac.outputs["Value"], mix_met.inputs["Factor"])
    nt.links.new(mix_met.outputs["Result"], bsdf.inputs["Metallic"])

    rough_var = nt.nodes.new("ShaderNodeMapRange")
    rough_var.inputs["From Min"].default_value = 0.2
    rough_var.inputs["From Max"].default_value = 0.8
    rough_var.inputs["To Min"].default_value = max(0.10, roughness - 0.08)
    rough_var.inputs["To Max"].default_value = min(0.95, roughness + 0.10)
    rough_var.clamp = True
    nt.links.new(noise_macro.outputs["Fac"], rough_var.inputs["Value"])

    mix_rough = nt.nodes.new("ShaderNodeMix")
    mix_rough.name = "OUT_ROUGHNESS"
    mix_rough.data_type = 'FLOAT'
    mix_rough.inputs["B"].default_value = max(0.16, roughness - 0.16)
    nt.links.new(edge_fac.outputs["Value"], mix_rough.inputs["Factor"])
    nt.links.new(rough_var.outputs["Result"], mix_rough.inputs["A"])
    nt.links.new(mix_rough.outputs["Result"], bsdf.inputs["Roughness"])

    bump = nt.nodes.new("ShaderNodeBump")
    bump.inputs["Strength"].default_value = bump_strength
    bump.inputs["Distance"].default_value = 0.008
    nt.links.new(noise_mid.outputs["Fac"], bump.inputs["Height"])
    nt.links.new(bevel_node.outputs["Normal"], bump.inputs["Normal"])
    nt.links.new(bump.outputs["Normal"], bsdf.inputs["Normal"])

    return mat


def create_uv_screen_quad(name, w, h, xform, mat, dynamic_objs):
    """Create a crisp 0..1 UV-mapped display screen surface strictly facing local -Y (outward toward operator).
    Bypasses bmesh.ops.recalc_face_normals so open single-quad screens can NEVER be flipped backward!
    """
    bm = bmesh.new()
    v0 = bm.verts.new((-w * 0.5, 0.0, -h * 0.5))
    v1 = bm.verts.new((w * 0.5, 0.0, -h * 0.5))
    v2 = bm.verts.new((w * 0.5, 0.0, h * 0.5))
    v3 = bm.verts.new((-w * 0.5, 0.0, h * 0.5))
    # In Blender right-handed coords, (v0 -> v1 -> v2 -> v3) has cross((+X), (+Z)) = (0, -1, 0) = outward toward operator!
    face = bm.faces.new((v0, v1, v2, v3))

    uv_layer = bm.loops.layers.uv.new("UVMap")
    uvs = [(0.0, 0.0), (1.0, 0.0), (1.0, 1.0), (0.0, 1.0)]
    for loop, uv in zip(face.loops, uvs):
        loop[uv_layer].uv = uv

    bmesh.ops.transform(bm, matrix=xform, verts=bm.verts)
    bm.normal_update()

    # Explicitly guarantee outward normal points toward operator (local -Y transformed by xform)
    expected_out = (xform.to_3x3() @ Vector((0.0, -1.0, 0.0))).normalized()
    if face.normal.dot(expected_out) < 0.0:
        face.normal_flip()
        bm.normal_update()

    mesh = bpy.data.meshes.new(name + "_Mesh")
    bm.to_mesh(mesh)
    bm.free()

    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.data.materials.append(mat)
    dynamic_objs.append(obj)
    return obj


def create_uv_desk_lens(name, w, h, thickness, xform, mat, dynamic_objs):
    """Create a crisp 3D backlit keycap diffuser lens in desk local space (facing +Z = desk_up).
    Top face gets exact 0..1 UVs (u: left->right, v: bottom->top for the operator) so Unity can
    draw razor-sharp backlit military legends (PWR, PRESET, FIRE, SALVO, etc.) without mirroring.
    Thin bevelled side walls map to the luminous border UV (0.04, 0.04) for realistic 3D depth.
    """
    bm = bmesh.new()
    hw, hh = w * 0.5, h * 0.5
    tw, th = w * 0.46, h * 0.46
    z0 = -thickness * 0.5
    z1 = thickness * 0.5

    # Bottom ring (slightly wider) and top ring (tapered chamfer)
    b0 = bm.verts.new((-hw, -hh, z0))
    b1 = bm.verts.new((hw, -hh, z0))
    b2 = bm.verts.new((hw, hh, z0))
    b3 = bm.verts.new((-hw, hh, z0))

    t0 = bm.verts.new((-tw, -th, z1))
    t1 = bm.verts.new((tw, -th, z1))
    t2 = bm.verts.new((tw, th, z1))
    t3 = bm.verts.new((-tw, th, z1))

    # Top face: operator left (-X) -> u=0, right (+X) -> u=1, bottom (-Y) -> v=0, top (+Y) -> v=1
    f_top = bm.faces.new((t0, t1, t2, t3))
    f_sides = [
        bm.faces.new((b0, b1, t1, t0)),
        bm.faces.new((b1, b2, t2, t1)),
        bm.faces.new((b2, b3, t3, t2)),
        bm.faces.new((b3, b0, t0, t3)),
    ]

    uv_layer = bm.loops.layers.uv.new("UVMap")
    top_uvs = [(0.0, 0.0), (1.0, 0.0), (1.0, 1.0), (0.0, 1.0)]
    for loop, uv in zip(f_top.loops, top_uvs):
        loop[uv_layer].uv = uv
    for fs in f_sides:
        for loop in fs.loops:
            loop[uv_layer].uv = (0.04, 0.04)

    bmesh.ops.transform(bm, matrix=xform, verts=bm.verts)
    bm.normal_update()

    expected_up = (xform.to_3x3() @ Vector((0.0, 0.0, 1.0))).normalized()
    if f_top.normal.dot(expected_up) < 0.0:
        bmesh.ops.reverse_faces(bm, faces=bm.faces)
        bm.normal_update()

    mesh = bpy.data.meshes.new(name + "_Mesh")
    bm.to_mesh(mesh)
    bm.free()

    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.data.materials.append(mat)
    dynamic_objs.append(obj)
    return obj


def build_base_and_rack_cabinets(
    mat_iron, mat_steel, mat_white, mat_blue, mat_rubber, mat_hazard, mat_rack_led, bake_objs, dynamic_objs
):
    bm_iron = bmesh.new()
    bm_steel = bmesh.new()
    bm_white = bmesh.new()
    bm_blue = bmesh.new()
    bm_rub = bmesh.new()
    bm_haz = bmesh.new()
    bm_led = bmesh.new()

    for fx in (-0.90, 0.0, 0.90):
        for fy in (-0.42, 0.42):
            add_cyl(bm_rub, (fx, fy, 0.03), 0.085, 0.095, 0.06, segs=14)
            add_cyl(bm_steel, (fx, fy, 0.065), 0.062, 0.062, 0.025, segs=12)

    add_box(bm_iron, (0.0, 0.02, 0.105), (2.04, 1.04, 0.09))
    add_box(bm_haz, (0.58, -0.505, 0.105), (0.82, 0.03, 0.075))
    add_box(bm_steel, (0.0, -0.18, 0.175), (0.64, 0.16, 0.045), rot_euler=(-0.22, 0.0, 0.0))

    for sx in (-1.0, 1.0):
        cx = sx * 0.66
        add_box(bm_iron, (cx, 0.04, 0.525), (0.64, 0.88, 0.75))
        add_box(bm_white, (cx + sx * 0.34, 0.04, 0.54), (0.08, 0.92, 0.78))
        add_box(bm_blue, (cx + sx * 0.38, 0.04, 0.52), (0.03, 0.74, 0.54))
        add_box(bm_steel, (cx + sx * 0.39, -0.34, 0.16), (0.06, 0.10, 0.08))
        add_box(bm_steel, (cx + sx * 0.39, 0.38, 0.16), (0.06, 0.10, 0.08))

        # Left bay (sx = -1) leaves lower slot for PowerBlock; Right bay (sx = +1) has 3 DSP drawers
        drawer_zs = [0.76, 0.55, 0.34] if sx > 0 else [0.76, 0.55]
        for dz in drawer_zs:
            add_box(bm_steel, (cx, -0.415, dz), (0.54, 0.035, 0.17))
            for lv in range(3):
                add_box(bm_iron, (cx - 0.05, -0.434, dz - 0.04 + lv * 0.04), (0.30, 0.015, 0.016))
            for hx in (-0.22, 0.22):
                add_box(bm_steel, (cx + hx, -0.455, dz), (0.022, 0.055, 0.11))
                add_box(bm_iron, (cx + hx, -0.438, dz), (0.018, 0.032, 0.072))
            add_box(bm_led, (cx + 0.14, -0.436, dz + 0.05), (0.045, 0.012, 0.014))

        if sx < 0:
            add_box(bm_blue, (cx, -0.41, 0.25), (0.56, 0.04, 0.18))

    add_box(bm_iron, (0.0, 0.36, 0.525), (0.76, 0.24, 0.75))
    add_box(bm_white, (0.0, 0.49, 0.525), (1.96, 0.05, 0.76))
    for rx in (-0.54, 0.54):
        add_box(bm_iron, (rx, 0.52, 0.62), (0.32, 0.04, 0.32))
        add_cyl(bm_steel, (rx, 0.53, 0.62), 0.11, 0.11, 0.03, segs=14, rot_euler=(math.pi * 0.5, 0.0, 0.0))

    bake_objs.append(create_part_mesh("Base_CabinetIron", bm_iron, mat_iron, bevel_width=0.008))
    bake_objs.append(create_part_mesh("Base_RackSteel", bm_steel, mat_steel, bevel_width=0.004))
    bake_objs.append(create_part_mesh("Base_ShroudWhite", bm_white, mat_white, bevel_width=0.010))
    bake_objs.append(create_part_mesh("Base_TrimBlue", bm_blue, mat_blue, bevel_width=0.006))
    bake_objs.append(create_part_mesh("Base_IsolatorRubber", bm_rub, mat_rubber, smooth=True))
    bake_objs.append(create_part_mesh("Base_HazardStrip", bm_haz, mat_hazard))
    dynamic_objs.append(create_part_mesh("Terminal_RackLeds", bm_led, mat_rack_led))


def build_ergonomic_control_desk(
    mat_iron, mat_steel, mat_white, mat_blue, mat_rubber, mat_hazard, mat_ivory,
    mat_btn_cyan, mat_btn_amber, mat_btn_green, mat_btn_red, mat_arm_cover,
    mat_ctrl_dark, mat_ctrl_steel,
    bake_objs, dynamic_objs, control_manifest
):
    """
    Build cantilevered military CIC operator desk with individually named MIL-SPEC physical controls!
    Operator LEFT  (Blender bx < 0 -> Unity ux > 0): Shrouded Power Key + 4 Knurled Frequency Dials + Preset Key
    Operator CENTER(Blender bx ~ 0 -> Unity ux ~ 0): Ruggedized Keyboard + Ivory Trackball + Prev/Clear/Next Keys
    Operator RIGHT (Blender bx > 0 -> Unity ux < 0): Hinged Red Safety Flip-Guard & Bat Toggle + GUN + FIRE + SALVO
    """
    bm_iron = bmesh.new()
    bm_steel = bmesh.new()
    bm_white = bmesh.new()
    bm_blue = bmesh.new()
    bm_rub = bmesh.new()
    bm_haz = bmesh.new()

    add_box(bm_iron, (0.0, -0.06, 0.96), (2.06, 1.06, 0.12))
    for sx in (-1.0, 1.0):
        add_box(bm_white, (sx * 1.01, -0.08, 1.00), (0.08, 1.08, 0.18))
        add_box(bm_blue, (sx * 1.04, -0.14, 1.00), (0.04, 0.88, 0.08))

    add_box(bm_rub, (0.0, -0.59, 0.995), (1.96, 0.10, 0.085))
    add_cyl(bm_rub, (0.0, -0.635, 0.995), 0.042, 0.042, 1.96, segs=12, rot_euler=(0.0, math.pi * 0.5, 0.0))

    # +14 deg around X tilts the operator desk surface OUTWARD toward the player (rear higher, front lower)
    desk_tilt = math.radians(14.0)
    desk_origin = Matrix.Translation((0.0, -0.26, 1.072)) @ Matrix.Rotation(desk_tilt, 4, 'X')
    desk_up = (desk_origin.to_3x3() @ Vector((0.0, 0.0, 1.0))).normalized()
    desk_right = (desk_origin.to_3x3() @ Vector((1.0, 0.0, 0.0))).normalized()

    def dbox(bm, loc, size, rot=(0.0, 0.0, 0.0)):
        m = desk_origin @ Matrix.Translation(loc) @ Euler(rot, 'XYZ').to_matrix().to_4x4() @ Matrix.Diagonal((*size, 1.0))
        bmesh.ops.create_cube(bm, size=1.0, matrix=m)

    def dcyl(bm, loc, r1, r2, depth, segs=14, rot=(0.0, 0.0, 0.0)):
        m = desk_origin @ Matrix.Translation(loc) @ Euler(rot, 'XYZ').to_matrix().to_4x4()
        bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=segs, radius1=r1, radius2=r2, depth=depth, matrix=m)

    def dbolt(bm, loc, r=0.0055, h=0.005):
        dcyl(bm, loc, r, r * 0.92, h, segs=6)

    def reg_ctrl(ctrl_id, part_name, local_pivot, axis_world, col_size_xyz):
        pw = desk_origin @ Vector(local_pivot)
        control_manifest.append({
            "id": ctrl_id,
            "part": part_name,
            "pivot": blender_to_unity_pos(pw),
            "axis": blender_to_unity_dir(axis_world),
            "size": col_size_xyz,
        })

    def make_desk_button(ctrl_id, part_name, loc, size, mat, col_size, guard_style="bezel", base_z=0.025):
        """Build a 3-layer MIL-SPEC backlit pushbutton:
        1. Static baked machined bezel collar / protective shroud on panel surface
        2. Moving sculpted dark-anodized cap body (CtrlBody_<part_name>)
        3. Moving UV-mapped illuminated diffuser lens inset into cap top (<part_name>)
        """
        lx, ly, lz = loc
        bw, bh, bd = size

        # 1. Static machined bezel collar / protective guard walls around button well
        collar_t = 0.008
        collar_h = 0.012
        collar_z = base_z + collar_h * 0.5
        # Recessed dark inner floor well
        dbox(bm_iron, (lx, ly, base_z + 0.002), (bw + 0.012, bh + 0.012, 0.004))
        # 4-sided raised steel collar frame surrounding the moving plunger
        dbox(bm_steel, (lx, ly + bh * 0.5 + collar_t * 0.5 + 0.002, collar_z), (bw + collar_t * 2.0 + 0.004, collar_t, collar_h))
        dbox(bm_steel, (lx, ly - bh * 0.5 - collar_t * 0.5 - 0.002, collar_z), (bw + collar_t * 2.0 + 0.004, collar_t, collar_h))
        dbox(bm_steel, (lx - bw * 0.5 - collar_t * 0.5 - 0.002, ly, collar_z), (collar_t, bh + 0.004, collar_h))
        dbox(bm_steel, (lx + bw * 0.5 + collar_t * 0.5 + 0.002, ly, collar_z), (collar_t, bh + 0.004, collar_h))

        if guard_style == "shroud":
            # Raised 3-sided protective shroud lip (front open slightly lower for thumb) to prevent accidental shutoff
            sh_h = 0.022
            sh_z = base_z + sh_h * 0.5
            dbox(bm_iron, (lx, ly + bh * 0.5 + 0.008, sh_z), (bw + 0.022, 0.007, sh_h))
            dbox(bm_iron, (lx - bw * 0.5 - 0.008, ly, sh_z), (0.007, bh + 0.016, sh_h))
            dbox(bm_iron, (lx + bw * 0.5 + 0.008, ly, sh_z), (0.007, bh + 0.016, sh_h))
        elif guard_style == "launch":
            # Heavy MIL-SPEC side guard rails flanking tactical FIRE / SALVO keys + corner bolts
            rail_h = 0.026
            rail_z = base_z + rail_h * 0.5
            for sx in (-1.0, 1.0):
                rx = lx + sx * (bw * 0.5 + 0.009)
                dbox(bm_steel, (rx, ly, rail_z), (0.009, bh + 0.020, rail_h))
                dbox(bm_iron, (rx, ly, base_z + rail_h + 0.002), (0.010, bh + 0.016, 0.004))
            dbox(bm_iron, (lx, ly + bh * 0.5 + 0.009, base_z + 0.009), (bw + 0.024, 0.008, 0.018))
            dbox(bm_iron, (lx, ly - bh * 0.5 - 0.009, base_z + 0.008), (bw + 0.024, 0.008, 0.016))

        # 2. Moving sculpted dark-metal/polymer switch cap body (presses down with lens)
        bm_body = bmesh.new()
        cap_bottom = lz - bd * 0.5
        cap_top = lz + bd * 0.5
        # Lower plunger skirt seated inside collar well
        dbox(bm_body, (lx, ly, cap_bottom + bd * 0.34), (bw * 0.98, bh * 0.98, bd * 0.68))
        # Upper stepped cap body framing the inset illuminated lens
        rim_z = cap_top - bd * 0.24
        dbox(bm_body, (lx, ly, rim_z), (bw * 0.92, bh * 0.92, bd * 0.48))
        # Raised chamfered dark lip framing all 4 edges of the lens window
        lip_t = max(0.005, min(bw, bh) * 0.10)
        lip_h = 0.0055
        lip_z = cap_top - lip_h * 0.35
        dbox(bm_body, (lx, ly + bh * 0.45 - lip_t * 0.5, lip_z), (bw * 0.90, lip_t, lip_h))
        dbox(bm_body, (lx, ly - bh * 0.45 + lip_t * 0.5, lip_z), (bw * 0.90, lip_t, lip_h))
        dbox(bm_body, (lx - bw * 0.45 + lip_t * 0.5, ly, lip_z), (lip_t, bh * 0.90 - lip_t * 1.6, lip_h))
        dbox(bm_body, (lx + bw * 0.45 - lip_t * 0.5, ly, lip_z), (lip_t, bh * 0.90 - lip_t * 1.6, lip_h))
        body_obj = create_part_mesh("CtrlBody_" + part_name, bm_body, mat_ctrl_dark, bevel_width=0.0018, bevel_segments=1)
        dynamic_objs.append(body_obj)

        # 3. Moving UV-mapped backlit diffuser lens neatly inset inside the dark rim
        lens_w = bw * 0.88 - lip_t * 1.9
        lens_h = bh * 0.88 - lip_t * 1.9
        lens_z = cap_top + 0.0018
        lens_xform = desk_origin @ Matrix.Translation((lx, ly, lens_z))
        lens_obj = create_uv_desk_lens(part_name, lens_w, lens_h, 0.0045, lens_xform, mat, dynamic_objs)

        reg_ctrl(ctrl_id, part_name, loc, -desk_up, col_size)
        return lens_obj

    # Desk top deck baseplate
    dbox(bm_iron, (0.0, 0.0, -0.025), (1.94, 0.52, 0.05))
    dbox(bm_steel, (0.0, 0.0, 0.002), (1.88, 0.46, 0.012))

    # =========================================================================
    # 1. OPERATOR LEFT PANEL (Blender bx in [-0.92 .. -0.44]):
    #    Terminal Power Key + 4 Knurled Frequency Rotary Dials + Story Preset Key
    # =========================================================================
    fq_x = -0.68
    dbox(bm_blue, (fq_x, 0.00, 0.014), (0.46, 0.36, 0.022))
    # Machined corner fasteners & horizontal divider bar on left panel
    for sx in (-0.21, 0.21):
        for sy in (-0.16, 0.16):
            dbolt(bm_steel, (fq_x + sx, sy, 0.027), r=0.006, h=0.005)
    dbox(bm_iron, (fq_x, -0.026, 0.026), (0.42, 0.008, 0.005))

    # 4 Knurled Frequency Rotary Dials (Left-to-Right: Digit 0, 1, 2, 3)
    for d in range(4):
        dx = -0.84 + d * 0.105
        dy = 0.055
        # Static machined escutcheon collar + 10 radial detent index studs (0..9)
        dcyl(bm_iron, (dx, dy, 0.028), 0.044, 0.041, 0.009, segs=20)
        dcyl(bm_steel, (dx, dy, 0.034), 0.036, 0.034, 0.007, segs=18)
        for tick in range(10):
            ang = math.radians(tick * 36.0)
            tx = dx + math.sin(ang) * 0.040
            ty = dy + math.cos(ang) * 0.040
            tick_r = 0.0032 if tick == 0 else 0.0022
            dcyl(bm_steel, (tx, ty, 0.0335), tick_r, tick_r * 0.85, 0.004, segs=6)

        # Moving knurled metallic rotary body (rotates together with illuminated pointer!)
        bm_knob_body = bmesh.new()
        dcyl(bm_knob_body, (dx, dy, 0.045), 0.032, 0.028, 0.022, segs=24)
        dcyl(bm_knob_body, (dx, dy, 0.059), 0.026, 0.023, 0.010, segs=24)
        # 12 physical vertical knurling flutes around grip skirt
        for fl in range(12):
            ang = (2.0 * math.pi * fl) / 12.0
            fx = dx + math.sin(ang) * 0.0295
            fy = dy + math.cos(ang) * 0.0295
            dbox(bm_knob_body, (fx, fy, 0.047), (0.0048, 0.0055, 0.020), rot=(0.0, 0.0, -ang))
        # Tapered finger-grip ridge across top of dial
        dbox(bm_knob_body, (dx, dy, 0.065), (0.013, 0.042, 0.008))
        part_name = f"Ctrl_FreqDial_{d}"
        dynamic_objs.append(create_part_mesh("CtrlBody_" + part_name, bm_knob_body, mat_ctrl_dark, bevel_width=0.0012, bevel_segments=1))

        # Moving illuminated cyan pointer index bar + center cap jewel (tinted by UpdateControlBacklight)
        bm_dial_led = bmesh.new()
        dbox(bm_dial_led, (dx, dy + 0.010, 0.0705), (0.0055, 0.022, 0.0045))
        dcyl(bm_dial_led, (dx, dy, 0.0695), 0.0055, 0.005, 0.004, segs=12)
        dynamic_objs.append(create_part_mesh(part_name, bm_dial_led, mat_btn_cyan, bevel_width=0.0008, bevel_segments=1))
        reg_ctrl(f"FreqDial_{d}", part_name, (dx, dy, 0.050), desk_up, (0.095, 0.10, 0.11))

    # Story Frequency Quick-Tune Preset Button (below dials, right side of left panel)
    make_desk_button(
        "FreqPreset", "Ctrl_FreqPresetBtn",
        loc=(-0.565, -0.096, 0.037), size=(0.155, 0.066, 0.022),
        mat=mat_btn_cyan, col_size=(0.18, 0.10, 0.10), guard_style="bezel", base_z=0.025,
    )
    # Terminal Main Power Toggle Button (below dials, left side of left panel, shrouded guard!)
    make_desk_button(
        "TermPower", "Ctrl_TermPowerBtn",
        loc=(-0.795, -0.096, 0.037), size=(0.145, 0.066, 0.022),
        mat=mat_btn_green, col_size=(0.17, 0.10, 0.10), guard_style="shroud", base_z=0.025,
    )

    # =========================================================================
    # 2. OPERATOR CENTER PANEL (Blender bx in [-0.40 .. +0.38]):
    #    Ruggedized Keyboard (Left-Center) + Ivory Trackball & Target Keys (Right-Center)
    # =========================================================================
    kb_x = -0.18
    dbox(bm_iron, (kb_x, -0.01, 0.013), (0.43, 0.255, 0.022))
    dbox(bm_steel, (kb_x, -0.01, 0.023), (0.405, 0.225, 0.005))
    for sx in (-0.195, 0.195):
        for sy in (-0.110, 0.105):
            dbolt(bm_steel, (kb_x + sx, sy, 0.026), r=0.0045, h=0.004)
    for row in range(4):
        ky = -0.075 + row * 0.044
        for col in range(9):
            kx = kb_x - 0.16 + col * 0.040
            dbox(bm_rub, (kx, ky, 0.030), (0.028, 0.029, 0.013))
    dbox(bm_rub, (kb_x, -0.114, 0.030), (0.16, 0.025, 0.013))

    # Precision Naval Trackball & Target Lock Controls (bx = +0.20)
    tb_x = 0.20
    dbox(bm_iron, (tb_x, 0.00, 0.014), (0.30, 0.34, 0.024))
    for sx in (-0.132, 0.132):
        for sy in (-0.152, 0.152):
            dbolt(bm_steel, (tb_x + sx, sy, 0.028), r=0.005, h=0.005)
    # Machined circular retaining bezel with 4 clamping bolts around trackball
    dcyl(bm_iron, (tb_x, 0.045, 0.030), 0.084, 0.080, 0.014, segs=24)
    dcyl(bm_steel, (tb_x, 0.045, 0.038), 0.074, 0.068, 0.014, segs=24)
    for ang_deg in (45.0, 135.0, 225.0, 315.0):
        ang = math.radians(ang_deg)
        dbolt(bm_steel, (tb_x + math.cos(ang) * 0.077, 0.045 + math.sin(ang) * 0.077, 0.038), r=0.0045, h=0.005)

    bm_tb = bmesh.new()
    bmesh.ops.create_uvsphere(
        bm_tb, u_segments=24, v_segments=16, radius=0.052,
        matrix=desk_origin @ Matrix.Translation((tb_x, 0.045, 0.060)),
    )
    dynamic_objs.append(create_part_mesh("Ctrl_Trackball", bm_tb, mat_ivory, smooth=True))
    reg_ctrl("Trackball", "Ctrl_Trackball", (tb_x, 0.045, 0.060), desk_up, (0.14, 0.12, 0.14))

    # 3 Physical MIL-SPEC Target Selection Buttons directly below Trackball: PREV (<) / CLR / NEXT (>)
    make_desk_button(
        "TargetPrev", "Ctrl_TargetPrevBtn",
        loc=(tb_x - 0.088, -0.095, 0.038), size=(0.066, 0.058, 0.022),
        mat=mat_btn_cyan, col_size=(0.085, 0.10, 0.095), guard_style="bezel", base_z=0.026,
    )
    make_desk_button(
        "TargetClear", "Ctrl_TargetClearBtn",
        loc=(tb_x, -0.095, 0.038), size=(0.066, 0.058, 0.022),
        mat=mat_btn_amber, col_size=(0.085, 0.10, 0.095), guard_style="bezel", base_z=0.026,
    )
    make_desk_button(
        "TargetNext", "Ctrl_TargetNextBtn",
        loc=(tb_x + 0.088, -0.095, 0.038), size=(0.066, 0.058, 0.022),
        mat=mat_btn_cyan, col_size=(0.085, 0.10, 0.095), guard_style="bezel", base_z=0.026,
    )

    # =========================================================================
    # 3. OPERATOR RIGHT FIRE-CONTROL LAUNCH PANEL (Blender bx in [+0.42 .. +0.92]):
    #    Hinged Red Safety Flip-Guard (SAFE/ARM) + Bat Toggle + GUN + FIRE + SALVO
    # =========================================================================
    fc_x = 0.67
    dbox(bm_iron, (fc_x, 0.00, 0.016), (0.49, 0.38, 0.026))
    # Framed hazard warning trim strips at front & rear edges
    dbox(bm_haz, (fc_x, -0.168, 0.030), (0.46, 0.036, 0.007))
    dbox(bm_haz, (fc_x, 0.168, 0.030), (0.46, 0.036, 0.007))
    # Machined vertical steel divider rib separating ARM/GUN bay from FIRE/SALVO bay + 4 corner bolts
    dbox(bm_steel, (fc_x - 0.018, 0.00, 0.032), (0.010, 0.285, 0.009))
    for sx in (-0.228, 0.228):
        for sy in (-0.172, 0.172):
            dbolt(bm_steel, (fc_x + sx, sy, 0.033), r=0.006, h=0.005)

    # Armed inner toggle switch base (revealed when red flip-guard opens UPWARD/BACKWARD!)
    arm_x = fc_x - 0.125
    arm_y = 0.028
    hinge_y = arm_y + 0.058
    hinge_z = 0.044

    # Brushed steel escutcheon mounting plate + 4 corner micro-bolts
    dbox(bm_steel, (arm_x, arm_y, 0.034), (0.096, 0.124, 0.012))
    for sx in (-0.038, 0.038):
        for sy in (-0.050, 0.044):
            dbolt(bm_iron, (arm_x + sx, arm_y + sy, 0.041), r=0.004, h=0.004)
    # Recessed switch socket & hex locking nut + threaded bushing
    dcyl(bm_iron, (arm_x, arm_y - 0.004, 0.042), 0.024, 0.022, 0.006, segs=16)
    dcyl(bm_steel, (arm_x, arm_y - 0.004, 0.047), 0.017, 0.017, 0.007, segs=6)
    dcyl(bm_iron, (arm_x, arm_y - 0.004, 0.053), 0.010, 0.009, 0.007, segs=12)
    # Static rear hinge clevis mounting ears flanking the hinge barrel
    for sx in (-0.042, 0.042):
        dbox(bm_steel, (arm_x + sx, hinge_y, hinge_z - 0.002), (0.014, 0.022, 0.022))

    # Moving chrome bat-handle toggle lever (pivots from SAFE down to ARMED up in sync with cover!)
    bm_lever = bmesh.new()
    dcyl(bm_lever, (arm_x, arm_y - 0.004, 0.052), 0.0075, 0.0075, 0.008, segs=12)
    dcyl(bm_lever, (arm_x, arm_y - 0.004, 0.066), 0.0042, 0.0072, 0.026, segs=12)
    bmesh.ops.create_uvsphere(
        bm_lever, u_segments=12, v_segments=8, radius=0.0075,
        matrix=desk_origin @ Matrix.Translation((arm_x, arm_y - 0.004, 0.079)),
    )
    dynamic_objs.append(create_part_mesh("Ctrl_ArmToggleLever", bm_lever, mat_ctrl_steel, smooth=True))
    reg_ctrl("ArmToggleLever", "Ctrl_ArmToggleLever", (arm_x, arm_y - 0.004, 0.052), desk_right, (0.06, 0.06, 0.06))

    # Moving metal hinge barrel & side hinge straps on the flip-cover (CtrlBody_Ctrl_ArmGuardCover)
    bm_cov_metal = bmesh.new()
    dcyl(bm_cov_metal, (arm_x, hinge_y, hinge_z), 0.008, 0.008, 0.074, segs=14, rot=(0.0, math.pi * 0.5, 0.0))
    for sx in (-0.032, 0.032):
        dbox(bm_cov_metal, (arm_x + sx, hinge_y - 0.012, hinge_z + 0.006), (0.009, 0.024, 0.012))
    dynamic_objs.append(create_part_mesh("CtrlBody_Ctrl_ArmGuardCover", bm_cov_metal, mat_ctrl_steel, bevel_width=0.001, bevel_segments=1))

    # Hinged Red Protective Aviation/Missile Safety Flip-Cover (hinged at rear edge hinge_y!)
    # Sculpted hollow hood with tapered nose, structural ribs, and curved front finger-lift lip
    bm_cov = bmesh.new()
    # Main top roof + stepped crown spine
    dbox(bm_cov, (arm_x, arm_y + 0.002, 0.088), (0.088, 0.114, 0.009))
    dbox(bm_cov, (arm_x, arm_y + 0.004, 0.094), (0.066, 0.096, 0.006))
    # 3 transverse tactile grip ribs along top of hood
    for ry in (-0.026, 0.004, 0.034):
        dbox(bm_cov, (arm_x, arm_y + ry, 0.0985), (0.056, 0.008, 0.004))
    # Left & right protective side walls
    dbox(bm_cov, (arm_x - 0.044, arm_y + 0.002, 0.066), (0.010, 0.114, 0.042))
    dbox(bm_cov, (arm_x + 0.044, arm_y + 0.002, 0.066), (0.010, 0.114, 0.042))
    # External side stiffening ribs
    dbox(bm_cov, (arm_x - 0.050, arm_y + 0.002, 0.064), (0.004, 0.086, 0.012))
    dbox(bm_cov, (arm_x + 0.050, arm_y + 0.002, 0.064), (0.004, 0.086, 0.012))
    # Angled front nose skirt + outward finger-lift lip tab
    dbox(bm_cov, (arm_x, arm_y - 0.054, 0.067), (0.088, 0.010, 0.040))
    dbox(bm_cov, (arm_x, arm_y - 0.063, 0.049), (0.068, 0.014, 0.007), rot=(math.radians(-18.0), 0.0, 0.0))
    dynamic_objs.append(create_part_mesh("Ctrl_ArmGuardCover", bm_cov, mat_arm_cover, bevel_width=0.0018, bevel_segments=1))
    # Pivot is at the rear hinge! In Unity (+98 deg around (-1,0,0)), front flips cleanly UPWARD & BACKWARD!
    reg_ctrl("ArmGuard", "Ctrl_ArmGuardCover", (arm_x, hinge_y, hinge_z), desk_right, (0.15, 0.16, 0.18))

    # Cannon Selector Key (below Arm Guard: Cycle ALL / Cannon #1 / #2...)
    make_desk_button(
        "CannonSelect", "Ctrl_CannonSelectBtn",
        loc=(arm_x, -0.096, 0.039), size=(0.122, 0.062, 0.022),
        mat=mat_btn_amber, col_size=(0.15, 0.10, 0.10), guard_style="bezel", base_z=0.029,
    )

    # Illuminated FIRE Single Strike Button (Upper-Right of launch bay, flanked by steel launch guard rails)
    make_desk_button(
        "FireSingle", "Ctrl_FireSingleBtn",
        loc=(fc_x + 0.112, 0.054, 0.042), size=(0.142, 0.080, 0.026),
        mat=mat_btn_amber, col_size=(0.185, 0.12, 0.125), guard_style="launch", base_z=0.029,
    )
    # Illuminated FULL SALVO Button (Lower-Right of launch bay, flanked by steel launch guard rails)
    make_desk_button(
        "FireSalvo", "Ctrl_FireSalvoBtn",
        loc=(fc_x + 0.112, -0.066, 0.044), size=(0.142, 0.080, 0.030),
        mat=mat_btn_red, col_size=(0.185, 0.12, 0.125), guard_style="launch", base_z=0.029,
    )

    bake_objs.append(create_part_mesh("Desk_ChassisIron", bm_iron, mat_iron, bevel_width=0.006, bevel_segments=1))
    bake_objs.append(create_part_mesh("Desk_PanelSteel", bm_steel, mat_steel, bevel_width=0.0025, bevel_segments=1))
    bake_objs.append(create_part_mesh("Desk_CheeksWhite", bm_white, mat_white, bevel_width=0.008))
    bake_objs.append(create_part_mesh("Desk_AccentBlue", bm_blue, mat_blue, bevel_width=0.005))
    bake_objs.append(create_part_mesh("Desk_BolsterRubber", bm_rub, mat_rubber, bevel_width=0.004))
    bake_objs.append(create_part_mesh("Desk_FireHazard", bm_haz, mat_hazard))


def build_triple_monitor_hood_and_screens(
    mat_iron, mat_steel, mat_white, mat_blue,
    mat_main_screen, mat_left_screen, mat_right_screen, mat_status_led,
    mat_btn_cyan, mat_btn_amber, mat_ctrl_dark,
    bake_objs, dynamic_objs, control_manifest
):
    """
    Build triple-display CIC hood with:
      - Center Primary Square PPI Radar Scope (directly clickable!) + 8 Interactive MFD Bezel Soft-Keys!
      - Operator LEFT Auxiliary Nav & Frequency Monitor (Blender -X -> Unity +X)
      - Operator RIGHT Auxiliary Bio-Track & Weapon Fire-Control Monitor (Blender +X -> Unity -X)
    """
    bm_iron = bmesh.new()
    bm_steel = bmesh.new()
    bm_white = bmesh.new()
    bm_blue = bmesh.new()
    bm_led = bmesh.new()

    add_box(bm_white, (0.0, 0.28, 1.44), (1.94, 0.40, 0.80))
    add_box(bm_blue, (0.0, 0.48, 1.44), (1.68, 0.04, 0.56))
    for k in range(8):
        add_box(bm_iron, (-0.56 + k * 0.16, 0.50, 1.44), (0.035, 0.04, 0.48))

    add_box(bm_white, (0.0, 0.06, 1.84), (2.02, 0.76, 0.09))
    add_box(bm_iron, (0.0, -0.26, 1.80), (1.96, 0.18, 0.05), rot_euler=(0.14, 0.0, 0.0))
    for sx in (-1.0, 1.0):
        add_box(bm_white, (sx * 0.99, 0.06, 1.46), (0.07, 0.68, 0.82))
        add_box(bm_blue, (sx * 1.025, 0.06, 1.46), (0.03, 0.50, 0.62))

        hx = sx * 1.02
        add_cyl(bm_steel, (hx, -0.32, 1.42), 0.018, 0.018, 0.54, segs=10)
        add_cyl(bm_steel, (hx, -0.26, 1.68), 0.018, 0.018, 0.14, segs=10, rot_euler=(math.pi * 0.5, 0.0, 0.0))
        add_cyl(bm_steel, (hx, -0.26, 1.16), 0.018, 0.018, 0.14, segs=10, rot_euler=(math.pi * 0.5, 0.0, 0.0))

    add_box(bm_iron, (0.0, -0.34, 1.845), (0.52, 0.08, 0.07))
    add_box(bm_led, (0.0, -0.382, 1.845), (0.44, 0.025, 0.040))

    # Encrypted UHF Data-Link Receiver Stub Antenna on Top-Right Roof (Blender +X -> Unity Right)
    add_cyl(bm_iron, (0.82, 0.22, 1.92), 0.065, 0.055, 0.10, segs=12)
    add_cyl(bm_steel, (0.82, 0.22, 2.08), 0.022, 0.014, 0.24, segs=10)
    add_cyl(bm_blue, (0.82, 0.22, 2.18), 0.032, 0.026, 0.06, segs=10)

    def add_mfd_monitor(screen_name, center, yaw_rad, tilt_rad, scr_w, scr_h, screen_mat, monitor_role="main"):
        m_xform = Matrix.Translation(center) @ Matrix.Rotation(yaw_rad, 4, 'Z') @ Matrix.Rotation(tilt_rad, 4, 'X')
        m_inward = (m_xform.to_3x3() @ Vector((0.0, 1.0, 0.0))).normalized()
        is_main = (monitor_role == "main")

        def mbox(bm, loc, size):
            m = m_xform @ Matrix.Translation(loc) @ Matrix.Diagonal((*size, 1.0))
            bmesh.ops.create_cube(bm, size=1.0, matrix=m)

        def add_bezel_btn(ctrl_id, part_name, loc, size, mat, col_size):
            lx, ly, lz = loc
            sw, sd, sh = size
            # Recessed static steel bezel socket around the MFD soft-key
            mbox(bm_steel, (lx, ly + sd * 0.30, lz), (sw + 0.010, sd * 0.55, sh + 0.010))
            # Moving dark tactile military key body
            bm_body = bmesh.new()
            mbox(bm_body, (lx, ly + 0.002, lz), (sw, sd * 0.88, sh))
            dynamic_objs.append(create_part_mesh("CtrlBody_" + part_name, bm_body, mat_ctrl_dark, bevel_width=0.0015, bevel_segments=1))
            # Moving illuminated LED bar/lens inset on front face of the bezel key
            bm_k = bmesh.new()
            mbox(bm_k, (lx, ly - sd * 0.42, lz), (sw * 0.70, sd * 0.28, sh * 0.58))
            dynamic_objs.append(create_part_mesh(part_name, bm_k, mat, bevel_width=0.001, bevel_segments=1))
            pw = m_xform @ Vector(loc)
            control_manifest.append({
                "id": ctrl_id, "part": part_name,
                "pivot": blender_to_unity_pos(pw),
                "axis": blender_to_unity_dir(m_inward),
                "size": col_size,
            })

        bw = 0.076 if is_main else 0.068
        bh = 0.064
        mbox(bm_iron, (0.0, 0.08, 0.0), (scr_w + bw * 2.0, 0.16, scr_h + bh * 2.0))
        mbox(bm_iron, (0.0, -0.015, scr_h * 0.5 + bh * 0.5), (scr_w + bw * 2.0, 0.05, bh))
        mbox(bm_iron, (0.0, -0.015, -scr_h * 0.5 - bh * 0.5), (scr_w + bw * 2.0, 0.05, bh))
        mbox(bm_iron, (-scr_w * 0.5 - bw * 0.5, -0.015, 0.0), (bw, 0.05, scr_h))
        mbox(bm_iron, (scr_w * 0.5 + bw * 0.5, -0.015, 0.0), (bw, 0.05, scr_h))

        if is_main:
            # 4 Interactive Mode Soft-Keys along Operator-LEFT bezel (Blender -X side of main screen)
            left_keys = [
                ("ModeCombined", "Ctrl_ModeBtn_Combined", mat_btn_cyan),
                ("ModeIsland", "Ctrl_ModeBtn_Island", mat_btn_cyan),
                ("ModeBio", "Ctrl_ModeBtn_Bio", mat_btn_cyan),
                ("ModeTerrain", "Ctrl_ModeBtn_Terrain", mat_btn_cyan),
            ]
            # 4 Interactive Range / Radar Soft-Keys along Operator-RIGHT bezel (Blender +X side of main screen)
            right_keys = [
                ("RangeCycle", "Ctrl_RangeBtn", mat_btn_cyan),
                ("RescanTerrain", "Ctrl_RescanBtn", mat_btn_cyan),
                ("NextRadar", "Ctrl_NextRadarBtn", mat_btn_amber),
                ("RemoteRadarPower", "Ctrl_RemoteRadarPwrBtn", mat_btn_amber),
            ]
            for k in range(4):
                kz = scr_h * 0.34 - (k / 3.0) * (scr_h * 0.68)
                cid_l, pname_l, pmat_l = left_keys[k]
                add_bezel_btn(cid_l, pname_l, (-scr_w * 0.5 - bw * 0.5, -0.048, kz), (0.044, 0.024, 0.052), pmat_l, (0.075, 0.088, 0.090))

                cid_r, pname_r, pmat_r = right_keys[k]
                add_bezel_btn(cid_r, pname_r, (scr_w * 0.5 + bw * 0.5, -0.048, kz), (0.044, 0.024, 0.052), pmat_r, (0.075, 0.088, 0.090))

            for k in range(5):
                kx = -scr_w * 0.36 + (k / 4.0) * (scr_w * 0.72)
                mbox(bm_steel, (kx, -0.044, -scr_h * 0.5 - bh * 0.5), (0.042, 0.016, 0.026))
        elif monitor_role == "left":
            # Operator LEFT Screen: 3 Interactive Page Soft-Keys on outer-left bezel (NAV / GRID / SHIP) + 2 Bottom Action Keys!
            page_keys = [
                ("LeftPageNav", "Ctrl_LeftPage_Nav", mat_btn_cyan),
                ("LeftPageGrid", "Ctrl_LeftPage_Grid", mat_btn_cyan),
                ("LeftPageShip", "Ctrl_LeftPage_Ship", mat_btn_cyan),
            ]
            for k in range(3):
                kz = scr_h * 0.28 - (k / 2.0) * (scr_h * 0.56)
                cid, pname, pmat = page_keys[k]
                add_bezel_btn(cid, pname, (-scr_w * 0.5 - bw * 0.5, -0.048, kz), (0.040, 0.024, 0.056), pmat, (0.085, 0.092, 0.095))
            # Decorative inner bezel studs
            for k in range(4):
                kz = -scr_h * 0.34 + (k / 3.0) * (scr_h * 0.68)
                mbox(bm_steel, (scr_w * 0.5 + bw * 0.5, -0.044, kz), (0.026, 0.016, 0.030))
            # 2 Bottom Page-Context Action Soft-Keys (e.g. Grid Reset / Lights Toggle / Engine Start / Reverse)
            add_bezel_btn("LeftActionA", "Ctrl_LeftAction_A", (-scr_w * 0.24, -0.048, -scr_h * 0.5 - bh * 0.5), (0.125, 0.024, 0.036), mat_btn_cyan, (0.145, 0.075, 0.095))
            add_bezel_btn("LeftActionB", "Ctrl_LeftAction_B", (scr_w * 0.24, -0.048, -scr_h * 0.5 - bh * 0.5), (0.125, 0.024, 0.036), mat_btn_amber, (0.145, 0.075, 0.095))
        elif monitor_role == "right":
            # Operator RIGHT Screen: 3 Interactive Page Soft-Keys on outer-right bezel (FIRE / BIO / GUNS) + 2 Bottom Action Keys!
            page_keys = [
                ("RightPageFire", "Ctrl_RightPage_Fire", mat_btn_amber),
                ("RightPageBio", "Ctrl_RightPage_Bio", mat_btn_amber),
                ("RightPageGuns", "Ctrl_RightPage_Guns", mat_btn_amber),
            ]
            for k in range(3):
                kz = scr_h * 0.28 - (k / 2.0) * (scr_h * 0.56)
                cid, pname, pmat = page_keys[k]
                add_bezel_btn(cid, pname, (scr_w * 0.5 + bw * 0.5, -0.048, kz), (0.040, 0.024, 0.056), pmat, (0.085, 0.092, 0.095))
            for k in range(4):
                kz = -scr_h * 0.34 + (k / 3.0) * (scr_h * 0.68)
                mbox(bm_steel, (-scr_w * 0.5 - bw * 0.5, -0.044, kz), (0.026, 0.016, 0.030))
            # 2 Bottom Page-Context Action Soft-Keys (Filter Bio / Lock Top Threat / Remote Gun Power / All Guns Power)
            add_bezel_btn("RightActionA", "Ctrl_RightAction_A", (-scr_w * 0.24, -0.048, -scr_h * 0.5 - bh * 0.5), (0.125, 0.024, 0.036), mat_btn_amber, (0.145, 0.075, 0.095))
            add_bezel_btn("RightActionB", "Ctrl_RightAction_B", (scr_w * 0.24, -0.048, -scr_h * 0.5 - bh * 0.5), (0.125, 0.024, 0.036), mat_btn_cyan, (0.145, 0.075, 0.095))

        create_uv_screen_quad(screen_name, scr_w, scr_h, m_xform @ Matrix.Translation((0.0, -0.012, 0.0)), screen_mat, dynamic_objs)

    screen_tilt = math.radians(-10.0)
    # Center Primary Square PPI Radar Scope (0.64m x 0.54m)
    add_mfd_monitor(
        "Terminal_MainScreen",
        center=Vector((0.0, 0.04, 1.46)),
        yaw_rad=0.0,
        tilt_rad=screen_tilt,
        scr_w=0.64,
        scr_h=0.54,
        screen_mat=mat_main_screen,
        monitor_role="main",
    )
    # Operator LEFT Auxiliary Ship/Grid/Nav Monitor
    add_mfd_monitor(
        "Terminal_LeftScreen",
        center=Vector((-0.68, -0.05, 1.46)),
        yaw_rad=math.radians(18.0),
        tilt_rad=screen_tilt,
        scr_w=0.40,
        scr_h=0.46,
        screen_mat=mat_left_screen,
        monitor_role="left",
    )
    # Operator RIGHT Auxiliary Fire/Bio/Guns Monitor
    add_mfd_monitor(
        "Terminal_RightScreen",
        center=Vector((0.68, -0.05, 1.46)),
        yaw_rad=math.radians(-18.0),
        tilt_rad=screen_tilt,
        scr_w=0.40,
        scr_h=0.46,
        screen_mat=mat_right_screen,
        monitor_role="right",
    )

    bake_objs.append(create_part_mesh("Hood_FrameIron", bm_iron, mat_iron, bevel_width=0.006))
    bake_objs.append(create_part_mesh("Hood_HardwareSteel", bm_steel, mat_steel, smooth=True))
    bake_objs.append(create_part_mesh("Hood_ShellWhite", bm_white, mat_white, bevel_width=0.010))
    bake_objs.append(create_part_mesh("Hood_TrimBlue", bm_blue, mat_blue, bevel_width=0.006))
    dynamic_objs.append(create_part_mesh("Terminal_StatusLed", bm_led, mat_status_led))


def bake_atlas_maps(bake_objs, source_mats):
    t0 = time.time()
    print(f"[RadarTerminal] Smart-UV packing {len(bake_objs)} parts into {BAKE_RES}x{BAKE_RES} atlas...")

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

    print("[RadarTerminal] Baking Pass 1/5: Albedo...")
    scene.cycles.samples = 8
    img_albedo = _bake_emit("OUT_ALBEDO", "Bake_Albedo", is_data=False)
    img_albedo.filepath_raw = os.path.join(OUT_DIR, "radar_terminal_albedo.png")
    img_albedo.file_format = 'PNG'
    img_albedo.save()

    print("[RadarTerminal] Baking Pass 2/5: Metallic...")
    scene.cycles.samples = 2
    img_met = _bake_emit("OUT_METALLIC", "Bake_Metallic", is_data=True)

    print("[RadarTerminal] Baking Pass 3/5: Roughness...")
    scene.cycles.samples = 2
    img_rough = _bake_emit("OUT_ROUGHNESS", "Bake_Roughness", is_data=True)

    print("[RadarTerminal] Baking Pass 4/5: Ambient Occlusion...")
    scene.cycles.samples = 8
    img_ao = _bake_emit("OUT_AO", "Bake_AO", is_data=True)
    img_ao.filepath_raw = os.path.join(OUT_DIR, "radar_terminal_ao.png")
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
    img_metgloss.filepath_raw = os.path.join(OUT_DIR, "radar_terminal_metgloss.png")
    img_metgloss.file_format = 'PNG'
    img_metgloss.save()

    print("[RadarTerminal] Baking Pass 5/5: Tangent Normal...")
    scene.cycles.samples = 2
    for mat in source_mats:
        nt = mat.node_tree
        out = nt.nodes.get("MatOutput")
        bsdf = nt.nodes.get("MainBSDF")
        if out and bsdf:
            nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
    img_normal = _prepare_target("Bake_Normal", is_data=True)
    bpy.ops.object.bake(type='NORMAL', normal_space='TANGENT')
    img_normal.filepath_raw = os.path.join(OUT_DIR, "radar_terminal_normal.png")
    img_normal.file_format = 'PNG'
    img_normal.save()

    baked_mat = bpy.data.materials.new(name="Mat_TerminalBaked")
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

    print(f"[RadarTerminal] Cycles 5-pass bake finished in {time.time() - t0:.1f}s")


def write_controls_manifest(out_path, manifest):
    """Write Unity-local control pivots/axes/collider sizes (embedded via *_instruments.txt pattern!)."""
    with open(out_path, "w", encoding="utf-8") as f:
        f.write("# RadarTerminal Physical Military Controls Manifest (Unity local space)\n")
        f.write("# format: ctrlId|partName|px,py,pz|ax,ay,az|sx,sy,sz\n")
        for e in manifest:
            p = e["pivot"]
            a = e["axis"]
            s = e["size"]
            f.write(
                f"{e['id']}|{e['part']}|"
                f"{p[0]:.4f},{p[1]:.4f},{p[2]:.4f}|"
                f"{a[0]:.4f},{a[1]:.4f},{a[2]:.4f}|"
                f"{s[0]:.4f},{s[1]:.4f},{s[2]:.4f}\n"
            )


def render_preview(cam_loc, target_loc, out_path, res=(1120, 780)):
    scene = bpy.context.scene
    try:
        scene.render.engine = 'BLENDER_EEVEE_NEXT'
    except Exception:
        scene.render.engine = 'BLENDER_EEVEE'
    scene.render.resolution_x = res[0]
    scene.render.resolution_y = res[1]
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = 'PNG'
    scene.render.filepath = out_path

    if scene.world is None:
        scene.world = bpy.data.worlds.new("TerminalPreviewWorld")
    scene.world.use_nodes = True
    bg = next((n for n in scene.world.node_tree.nodes if n.type == 'BACKGROUND'), None)
    if bg:
        bg.inputs[0].default_value = (0.12, 0.17, 0.22, 1.0)
        bg.inputs[1].default_value = 0.80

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


def build_radar_terminal():
    clear_scene()

    mat_white = make_stylized_bake_mat(
        "Bake_ConsoleWhite", (0.784, 0.816, 0.847),
        metallic=0.05, roughness=0.60, style="white_paint",
        bump_strength=0.12, edge_wear_strength=0.52, edge_wear_color=(0.18, 0.20, 0.23),
        edge_wear_metallic=0.80, rust_amount=0.10, soot_amount=0.22,
    )
    mat_blue = make_stylized_bake_mat(
        "Bake_ConsoleNavalBlue", (0.118, 0.247, 0.400),
        metallic=0.14, roughness=0.48, style="metal",
        bump_strength=0.14, edge_wear_strength=0.48, edge_wear_color=(0.58, 0.65, 0.72),
        edge_wear_metallic=0.78, rust_amount=0.08, soot_amount=0.22,
    )
    mat_iron = make_stylized_bake_mat(
        "Bake_ConsoleGunmetal", (0.135, 0.152, 0.182),
        metallic=0.84, roughness=0.44, style="metal",
        bump_strength=0.16, edge_wear_strength=0.44, edge_wear_color=(0.46, 0.50, 0.56),
        rust_amount=0.12, soot_amount=0.28,
    )
    mat_steel = make_stylized_bake_mat(
        "Bake_ConsoleSteel", (0.340, 0.372, 0.415),
        metallic=0.90, roughness=0.34, style="metal",
        bump_strength=0.12, edge_wear_strength=0.46, edge_wear_color=(0.66, 0.70, 0.75),
        rust_amount=0.06, soot_amount=0.18,
    )
    mat_rubber = make_stylized_bake_mat(
        "Bake_ConsoleRubber", (0.085, 0.092, 0.105),
        metallic=0.02, roughness=0.78, style="metal",
        bump_strength=0.18, edge_wear_strength=0.14, edge_wear_color=(0.18, 0.19, 0.21),
        edge_wear_metallic=0.04, rust_amount=0.02, soot_amount=0.15,
    )
    mat_hazard = make_stylized_bake_mat(
        "Bake_ConsoleHazard", (0.88, 0.64, 0.12),
        metallic=0.12, roughness=0.50, style="hazard",
        edge_wear_strength=0.34, edge_wear_color=(0.14, 0.15, 0.17), rust_amount=0.08, soot_amount=0.20,
    )
    mat_copper = make_stylized_bake_mat(
        "Bake_Copper", (0.76, 0.40, 0.18), metallic=0.92, roughness=0.34, rust_amount=0.10, soot_amount=0.18
    )

    source_bake_mats = [
        mat_white, mat_blue, mat_iron, mat_steel, mat_rubber, mat_hazard, mat_copper,
    ]

    # Dynamic Interactive Screens, Backlit Buttons, Dials, Trackball & Safety Guard Materials
    mat_main_screen = make_simple_mat("Mat_MainScopeScreen", (0.04, 0.28, 0.34), metallic=0.06, roughness=0.12, emission=(0.08, 0.72, 0.82), emission_strength=2.2)
    mat_left_screen = make_simple_mat("Mat_AuxScreenLeft", (0.05, 0.20, 0.32), metallic=0.06, roughness=0.14, emission=(0.12, 0.56, 0.84), emission_strength=1.9)
    mat_right_screen = make_simple_mat("Mat_AuxScreenRight", (0.14, 0.18, 0.26), metallic=0.06, roughness=0.14, emission=(0.86, 0.44, 0.16), emission_strength=1.9)
    mat_status_led = make_simple_mat("Mat_TerminalStatusLed", (0.16, 0.96, 0.78), metallic=0.08, roughness=0.16, emission=(0.14, 0.92, 0.74), emission_strength=3.2)
    mat_rack_led = make_simple_mat("Mat_TerminalRackLed", (0.16, 0.88, 0.96), metallic=0.08, roughness=0.18, emission=(0.12, 0.76, 0.92), emission_strength=2.6)
    mat_ivory = make_simple_mat("Mat_TrackballIvory", (0.88, 0.86, 0.80), metallic=0.05, roughness=0.22)
    mat_btn_cyan = make_simple_mat("Mat_CtrlBtnCyan", (0.18, 0.58, 0.72), metallic=0.28, roughness=0.34, emission=(0.10, 0.54, 0.72), emission_strength=1.4)
    mat_btn_amber = make_simple_mat("Mat_CtrlBtnAmber", (0.86, 0.52, 0.14), metallic=0.24, roughness=0.34, emission=(0.82, 0.44, 0.10), emission_strength=1.6)
    mat_btn_green = make_simple_mat("Mat_CtrlBtnGreen", (0.16, 0.72, 0.42), metallic=0.22, roughness=0.34, emission=(0.14, 0.68, 0.36), emission_strength=1.6)
    mat_btn_red = make_simple_mat("Mat_CtrlBtnRed", (0.90, 0.20, 0.14), metallic=0.22, roughness=0.34, emission=(0.92, 0.18, 0.10), emission_strength=2.0)
    mat_arm_cover = make_simple_mat("Mat_ArmGuardRed", (0.82, 0.12, 0.10), metallic=0.14, roughness=0.24)
    mat_ctrl_dark = make_simple_mat("Mat_CtrlDarkMetal", (0.11, 0.125, 0.15), metallic=0.58, roughness=0.40)
    mat_ctrl_steel = make_simple_mat("Mat_CtrlSteel", (0.58, 0.62, 0.68), metallic=0.88, roughness=0.26)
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
    control_manifest = []

    build_base_and_rack_cabinets(
        mat_iron, mat_steel, mat_white, mat_blue, mat_rubber, mat_hazard, mat_rack_led, bake_objs, dynamic_objs
    )

    tb_baked, tb_dyn = append_common_part(
        "terminal_power_block.blend",
        "PowerBlock",
        location=(-0.68, -0.45, 0.24),
        rotation_euler=(0.0, 0.0, 0.0),
        scale=(0.86, 0.86, 0.86),
        material_remap=mat_remap,
        fallback_mat=mat_iron,
        distort=0.08,
        seed=602,
        pin_plane="back",
        unbaked_mat_names={"Mat_RedTerminal", "Mat_BlueTerminal"},
    )
    bake_objs.extend(tb_baked)
    dynamic_objs.extend(tb_dyn)

    build_ergonomic_control_desk(
        mat_iron, mat_steel, mat_white, mat_blue, mat_rubber, mat_hazard, mat_ivory,
        mat_btn_cyan, mat_btn_amber, mat_btn_green, mat_btn_red, mat_arm_cover,
        mat_ctrl_dark, mat_ctrl_steel,
        bake_objs, dynamic_objs, control_manifest
    )

    build_triple_monitor_hood_and_screens(
        mat_iron, mat_steel, mat_white, mat_blue,
        mat_main_screen, mat_left_screen, mat_right_screen, mat_status_led,
        mat_btn_cyan, mat_btn_amber, mat_ctrl_dark,
        bake_objs, dynamic_objs, control_manifest
    )

    bake_atlas_maps(bake_objs, source_bake_mats)

    # Note: naming manifest *_instruments.txt lets scripts/build.ps1 auto-embed it with zero script edits!
    manifest_path = os.path.join(OUT_DIR, "radar_terminal_instruments.txt")
    write_controls_manifest(manifest_path, control_manifest)
    print(f"[RadarTerminal] Wrote {len(control_manifest)} physical controls to {manifest_path}")

    blend_path = os.path.join(OUT_DIR, "radar_terminal.blend")
    obj_path = os.path.join(OUT_DIR, "radar_terminal.obj")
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
    print(f"[RadarTerminal] Exported {obj_path} (parts={len(mesh_objs)}, total triangles={total_tris})")

    for lname, lloc, lrot, energy, lcol in [
        ("KeySun", (3.5, -4.5, 5.0), (math.radians(46), 0.0, math.radians(36)), 3.0, (1.0, 0.96, 0.90)),
        ("FillSun", (-4.0, -3.0, 3.2), (math.radians(52), 0.0, math.radians(-52)), 1.4, (0.76, 0.88, 1.0)),
        ("RimSun", (0.0, 5.0, 4.0), (math.radians(130), 0.0, 0.0), 1.3, (0.95, 0.90, 0.85)),
    ]:
        ldata = bpy.data.lights.new(lname, type='SUN')
        ldata.energy = energy
        ldata.color = lcol
        lobj = bpy.data.objects.new(lname, ldata)
        bpy.context.collection.objects.link(lobj)
        lobj.location = Vector(lloc)
        lobj.rotation_euler = Euler(lrot, 'XYZ')

    render_preview((2.4, -3.2, 2.00), (0.0, 0.0, 1.08), os.path.join(OUT_DIR, "preview_hero.png"))
    render_preview((0.0, -2.35, 1.58), (0.0, 0.0, 1.24), os.path.join(OUT_DIR, "preview_operator.png"))
    print("[RadarTerminal] Rendered upgraded preview_hero.png and preview_operator.png")

    # Render an in-memory verification closeup with ArmGuard flipped OPEN (+98 deg in Unity = -98 deg around Blender +X)
    # (Done strictly AFTER saving .blend and .obj so exported assets remain cleanly in closed default pose!)
    arm_entry = next((e for e in control_manifest if e["id"] == "ArmGuard"), None)
    lev_entry = next((e for e in control_manifest if e["id"] == "ArmToggleLever"), None)
    if arm_entry is not None:
        up = arm_entry["pivot"]
        bp = Vector((-up[0], -up[2], up[1]))
        rot_open = Matrix.Translation(bp) @ Matrix.Rotation(math.radians(-98.0), 4, 'X') @ Matrix.Translation(-bp)
        for oname in ("Ctrl_ArmGuardCover", "CtrlBody_Ctrl_ArmGuardCover"):
            obj = bpy.data.objects.get(oname)
            if obj is not None:
                obj.matrix_world = rot_open @ obj.matrix_world
    if lev_entry is not None:
        up = lev_entry["pivot"]
        bp = Vector((-up[0], -up[2], up[1]))
        rot_lev = Matrix.Translation(bp) @ Matrix.Rotation(math.radians(-24.0), 4, 'X') @ Matrix.Translation(-bp)
        obj = bpy.data.objects.get("Ctrl_ArmToggleLever")
        if obj is not None:
            obj.matrix_world = rot_lev @ obj.matrix_world
    render_preview((0.52, -1.35, 1.55), (0.58, -0.22, 1.12), os.path.join(OUT_DIR, "preview_desk_armed.png"), res=(960, 680))
    print("[RadarTerminal] Rendered armed-open verification preview_desk_armed.png")


if __name__ == "__main__":
    build_radar_terminal()
