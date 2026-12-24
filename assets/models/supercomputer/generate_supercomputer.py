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
    create_part_mesh,
    append_common_part,
    blender_to_unity_pos,
    blender_to_unity_dir,
)

# =============================================================================
# Industrial Raft — Scientific Research Supercomputer (超级计算机, 29039)
# Distinct Lab-Mainframe Silhouette (Asymmetric Dual-Screen Vertical Glass Wall
# + Purpose-Built 5-Control Research Desk + Front Coolant Sight-Glass + PCB Bay)
#
# Footprint: 2x2 Even-Footprint (Unity X/Z in [-1.50, +1.50], H = 2.24m < 2.42m)
# Coordinate System (ObjMeshLoader.cs / VisualRoot = Identity):
#   Blender (bx, by, bz) -> Unity (-bx, bz, -by)
#   Operator Front (+Z Unity)  = -Y (Blender)
#   Machine Rear   (-Z Unity)  = +Y (Blender)
#   Operator Left  (+X Unity)  = -X (Blender)
#   Operator Right (-X Unity)  = +X (Blender)
#
# 1-to-1 Contract with ClientPrefabVisualDecorator.Supercomputer.cs & SupercomputerPrefab.cs:
#   Screens (flat vertical facing +Z Unity, clean unit UV0, excluded from AO):
#     Screen_Main   : Unity (+0.28, 1.56, +0.65), size 1.28m x 0.80m (16:10, 512x320)
#     Screen_Detail : Unity (-0.76, 1.56, +0.65), size 0.64m x 0.80m (4:5 detail)
#   Dynamic Visual Parts (excluded from AO):
#     Status_Led    : Unity (+1.06, 1.88, +0.64)
#     Compute_Led   : Unity (+1.06, 1.66, +0.64) + upper compute bar
#     Coolant_Level : Unity (+1.12, 1.24, +0.42) inside front-left borosilicate sight-glass
#   Physical Research Desk Controls (aligned to CustomItemRegistry.SupercomputerPrefab.cs):
#     PowerToggle   : Unity (+0.92, 0.96, +0.96) -> Blender (-0.92, -0.96, 0.96)
#     NodePrev      : Unity (+0.56, 0.96, +0.96) -> Blender (-0.56, -0.96, 0.96)
#     NodeNext      : Unity (+0.30, 0.96, +0.96) -> Blender (-0.30, -0.96, 0.96)
#     StartCancel   : Unity (-0.02, 0.96, +0.96) -> Blender (+0.02, -0.96, 0.96)
#     ChipBay       : Unity (-0.68, 0.98, +0.90) -> Blender (+0.68, -0.90, 0.98)
#   External Ports:
#     AutoPort_ChipIn : Unity (-1.35, 0.65,  0.00) facing -X -> Blender (+1.35,  0.00, 0.65)
#     WaterInlet      : Unity (+0.75, 0.14, -1.50) facing -Z -> Blender (-0.75, +1.50, 0.14)
# =============================================================================
BAKE_RES = 1024
CONVEYOR_SURFACE_Z = 0.65
CONVEYOR_INNER_W = 0.64


def make_simple_mat(name, color, metallic=0.15, roughness=0.35, emission=None, emission_strength=0.0, alpha=1.0):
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
        if "Alpha" in bsdf.inputs:
            bsdf.inputs["Alpha"].default_value = alpha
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
    bump_strength=0.14,
    edge_wear_strength=0.45,
    edge_wear_color=(0.56, 0.60, 0.65),
    edge_wear_metallic=None,
    rust_amount=0.07,
    soot_amount=0.20,
    ao_only_local=False,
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
        lo_mul = 0.92 if style == "white_paint" else 0.87
        hi_mul = 1.04 if style == "white_paint" else 1.11
        mix_base.inputs["A"].default_value = (col_lin[0] * lo_mul, col_lin[1] * lo_mul, col_lin[2] * lo_mul, 1.0)
        mix_base.inputs["B"].default_value = (
            min(0.94, col_lin[0] * hi_mul),
            min(0.94, col_lin[1] * hi_mul),
            min(0.94, col_lin[2] * hi_mul),
            1.0,
        )
        nt.links.new(noise_macro.outputs["Fac"], mix_base.inputs["Factor"])
        base_col_socket = mix_base.outputs["Result"]

    ao_node = nt.nodes.new("ShaderNodeAmbientOcclusion")
    ao_node.samples = 10
    ao_node.only_local = ao_only_local
    ao_node.inputs["Distance"].default_value = 0.36

    ao_pow = nt.nodes.new("ShaderNodeMath")
    ao_pow.name = "OUT_AO"
    ao_pow.operation = 'POWER'
    ao_pow.inputs[1].default_value = 1.35
    nt.links.new(ao_node.outputs["AO"], ao_pow.inputs[0])

    inv_ao = nt.nodes.new("ShaderNodeMath")
    inv_ao.operation = 'SUBTRACT'
    inv_ao.inputs[0].default_value = 1.0
    nt.links.new(ao_pow.outputs["Value"], inv_ao.inputs[1])

    soot_fac = nt.nodes.new("ShaderNodeMath")
    soot_fac.operation = 'MULTIPLY'
    soot_fac.inputs[1].default_value = soot_amount
    nt.links.new(inv_ao.outputs["Value"], soot_fac.inputs[0])

    mix_soot = nt.nodes.new("ShaderNodeMix")
    mix_soot.data_type = 'RGBA'
    mix_soot.inputs["B"].default_value = srgb_rgba((0.09, 0.10, 0.12))
    nt.links.new(soot_fac.outputs["Value"], mix_soot.inputs["Factor"])
    nt.links.new(base_col_socket, mix_soot.inputs["A"])

    bevel_node = nt.nodes.new("ShaderNodeBevel")
    bevel_node.samples = 4
    bevel_node.inputs["Radius"].default_value = 0.018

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

    mix_edge = nt.nodes.new("ShaderNodeMix")
    mix_edge.name = "OUT_ALBEDO"
    mix_edge.data_type = 'RGBA'
    mix_edge.inputs["B"].default_value = srgb_rgba(edge_wear_color)
    nt.links.new(edge_raw.outputs["Result"], mix_edge.inputs["Factor"])
    nt.links.new(mix_soot.outputs["Result"], mix_edge.inputs["A"])
    nt.links.new(mix_edge.outputs["Result"], bsdf.inputs["Base Color"])

    met_wear_target = edge_wear_metallic if edge_wear_metallic is not None else min(0.95, metallic + 0.16)
    mix_met = nt.nodes.new("ShaderNodeMix")
    mix_met.name = "OUT_METALLIC"
    mix_met.data_type = 'FLOAT'
    mix_met.inputs["A"].default_value = metallic
    mix_met.inputs["B"].default_value = met_wear_target
    nt.links.new(edge_raw.outputs["Result"], mix_met.inputs["Factor"])
    nt.links.new(mix_met.outputs["Result"], bsdf.inputs["Metallic"])

    mix_rough = nt.nodes.new("ShaderNodeMix")
    mix_rough.name = "OUT_ROUGHNESS"
    mix_rough.data_type = 'FLOAT'
    mix_rough.inputs["A"].default_value = roughness
    mix_rough.inputs["B"].default_value = max(0.16, roughness - 0.16)
    nt.links.new(edge_raw.outputs["Result"], mix_rough.inputs["Factor"])
    nt.links.new(mix_rough.outputs["Result"], bsdf.inputs["Roughness"])

    bump = nt.nodes.new("ShaderNodeBump")
    bump.inputs["Strength"].default_value = bump_strength
    bump.inputs["Distance"].default_value = 0.008
    nt.links.new(noise_mid.outputs["Fac"], bump.inputs["Height"])
    nt.links.new(bevel_node.outputs["Normal"], bump.inputs["Normal"])
    nt.links.new(bump.outputs["Normal"], bsdf.inputs["Normal"])

    return mat


def add_pipe_segment(bm, p0, p1, radius, segs=16):
    v0 = Vector(p0)
    v1 = Vector(p1)
    dv = v1 - v0
    length = dv.length
    if length < 1e-5:
        return
    mid = (v0 + v1) * 0.5
    quat = dv.normalized().to_track_quat('Z', 'Y')
    mat = Matrix.Translation(mid) @ quat.to_matrix().to_4x4()
    bmesh.ops.create_cone(
        bm, cap_ends=True, cap_tris=False, segments=segs,
        radius1=radius, radius2=radius, depth=length, matrix=mat,
    )


def add_hollow_ring(bm, center, r_outer, r_inner, height, segs=24):
    cx, cy, cz = center
    hz = height * 0.5
    top_out, top_in, bot_out, bot_in = [], [], [], []
    for i in range(segs):
        a = (2.0 * math.pi * i) / segs
        ca, sa = math.cos(a), math.sin(a)
        top_out.append(bm.verts.new((cx + ca * r_outer, cy + sa * r_outer, cz + hz)))
        top_in.append(bm.verts.new((cx + ca * r_inner, cy + sa * r_inner, cz + hz)))
        bot_out.append(bm.verts.new((cx + ca * r_outer, cy + sa * r_outer, cz - hz)))
        bot_in.append(bm.verts.new((cx + ca * r_inner, cy + sa * r_inner, cz - hz)))
    for i in range(segs):
        j = (i + 1) % segs
        bm.faces.new((top_in[i], top_out[i], top_out[j], top_in[j]))
        bm.faces.new((bot_out[i], bot_in[i], bot_in[j], bot_out[j]))
        bm.faces.new((bot_out[i], bot_out[j], top_out[j], top_out[i]))
        bm.faces.new((top_in[i], top_in[j], bot_in[j], bot_in[i]))


def create_uv_screen_quad(name, w, h, xform, mat, dynamic_objs):
    """Create a crisp 0..1 UV-mapped display screen strictly facing local -Y (Unity +Z toward operator)."""
    bm = bmesh.new()
    v0 = bm.verts.new((-w * 0.5, 0.0, -h * 0.5))
    v1 = bm.verts.new((w * 0.5, 0.0, -h * 0.5))
    v2 = bm.verts.new((w * 0.5, 0.0, h * 0.5))
    v3 = bm.verts.new((-w * 0.5, 0.0, h * 0.5))
    face = bm.faces.new((v0, v1, v2, v3))

    uv_layer = bm.loops.layers.uv.new("UVMap")
    uvs = [(0.0, 0.0), (1.0, 0.0), (1.0, 1.0), (0.0, 1.0)]
    for loop, uv in zip(face.loops, uvs):
        loop[uv_layer].uv = uv

    bmesh.ops.transform(bm, matrix=xform, verts=bm.verts)
    bm.normal_update()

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


def build_mainframe_architecture(
    mat_iron, mat_hull, mat_ceramic, mat_steel, mat_copper, mat_hazard,
    mat_compute_led, bake_objs, dynamic_objs
):
    """
    Monolithic Laboratory Supercomputer Mainframe Architecture:
      - Elevated 6-foot plinth with >= 0.14m under-chassis cable corridor
      - Stepped Ceramic-White lab cowling + Cast-Iron server rack core + Slate-Blue hull panels
      - Rear high-density compute blade racks + copper busbars + dual top exhaust fans
    """
    bm_iron = bmesh.new()
    bm_hull = bmesh.new()
    bm_ceramic = bmesh.new()
    bm_steel = bmesh.new()
    bm_copper = bmesh.new()
    bm_haz = bmesh.new()

    # 1. Six heavy isolator feet + elevated base plinth (Z: 0.14 .. 0.24)
    for fx in (-1.04, 0.0, 1.04):
        for fy in (-0.92, 0.10, 1.04):
            add_cyl(bm_iron, (fx, fy, 0.045), 0.105, 0.095, 0.09, segs=16)
            add_cyl(bm_steel, (fx, fy, 0.115), 0.072, 0.072, 0.05, segs=14)

    add_box(bm_iron, (0.0, 0.08, 0.19), (2.40, 2.22, 0.10))
    add_box(bm_steel, (0.0, 0.08, 0.246), (2.32, 2.14, 0.016))
    # Subtle front recessed toe-kick & footbar
    add_box(bm_hull, (0.0, -1.03, 0.19), (2.26, 0.032, 0.08))

    # 2. Main Compute Tower Core (Blender bx: -1.16..+1.16, by: -0.56..+1.14, bz: 0.25..2.18)
    add_box(bm_iron, (0.0, 0.29, 1.21), (2.30, 1.66, 1.92))

    # Sculpted Lab-Ceramic White Outer Fairings (distinct clean lab aesthetic)
    # Left side (-X Blender = +X Unity): leaves a vertical recess bay at by=-0.42 for Front Coolant Sight-Glass!
    add_box(bm_ceramic, (-1.18, 0.44, 1.22), (0.08, 1.34, 1.88))
    add_box(bm_hull, (-1.225, 0.48, 1.24), (0.028, 1.04, 1.32))
    for lv in range(8):
        add_box(bm_iron, (-1.242, 0.48, 0.72 + lv * 0.145), (0.020, 0.62, 0.055))

    # Right side (+X Blender = -X Unity): clean split around Conveyor Portal at by=0.00 (bz=0.56..1.26, by=-0.42..+0.42)
    add_box(bm_ceramic, (1.18, 0.29, 1.74), (0.08, 1.68, 0.84))
    add_box(bm_ceramic, (1.18, 0.80, 0.78), (0.08, 0.66, 1.04))
    add_box(bm_ceramic, (1.18, -0.49, 0.78), (0.08, 0.16, 1.04))
    add_box(bm_hull, (1.225, 0.29, 1.74), (0.028, 1.34, 0.48))
    # Hazard header directly above conveyor portal mouth
    add_box(bm_haz, (1.20, 0.00, 1.31), (0.05, 0.84, 0.08))

    # Architectural Stepped Top Lab Canopy (bz: 2.16 .. 2.24)
    add_box(bm_ceramic, (0.0, 0.24, 2.20), (2.42, 1.80, 0.08))
    add_box(bm_steel, (0.0, -0.65, 2.18), (2.36, 0.055, 0.09))
    add_box(bm_hull, (0.0, 0.24, 2.155), (2.22, 1.60, 0.04))
    # Corner lifting shackles
    for lx in (-1.08, 1.08):
        for ly in (-0.54, 1.02):
            add_box(bm_steel, (lx, ly, 2.27), (0.065, 0.085, 0.065))

    # 3. Rear High-Density Mainframe Blade Racks & Copper Cooling Spine (by = +1.14)
    # Central copper-ribbed thermal spine (bx = 0.0)
    add_box(bm_steel, (0.0, 1.13, 1.22), (0.48, 0.07, 1.66))
    add_box(bm_iron, (0.0, 1.15, 1.22), (0.38, 0.06, 1.56))
    for rib in range(10):
        rz = 0.54 + rib * 0.15
        add_box(bm_copper, (0.0, 1.175, rz), (0.34, 0.030, 0.022))
        add_box(bm_steel, (0.0, 1.168, rz + 0.075), (0.42, 0.024, 0.018))

    # Rear-Right Server Blade Rack (Blender bx = +0.68, by = +1.13)
    add_box(bm_steel, (0.68, 1.13, 1.22), (0.72, 0.06, 1.66))
    for sl in range(8):
        sz = 0.52 + sl * 0.195
        add_box(bm_iron, (0.68, 1.16, sz), (0.64, 0.036, 0.155))
        add_box(bm_steel, (0.44, 1.182, sz), (0.022, 0.032, 0.11))
        add_box(bm_steel, (0.92, 1.182, sz), (0.022, 0.032, 0.11))
        for vx in (-0.12, 0.0, 0.12):
            add_box(bm_hull, (0.68 + vx, 1.180, sz), (0.07, 0.010, 0.085))

    # Heavy vertical copper power busbars flanking rear spine
    for sx in (-0.28, 0.28):
        add_cyl(bm_copper, (sx, 1.155, 1.22), 0.022, 0.022, 1.58, segs=12)
        for cz in (0.56, 1.00, 1.44, 1.88):
            add_box(bm_iron, (sx, 1.155, cz), (0.066, 0.052, 0.036))

    # 4. Dual Top Axial Exhaust Fans (flush recessed in roof canopy)
    for fx in (-0.48, 0.48):
        fy, fz = 0.36, 2.245
        add_hollow_ring(bm_iron, (fx, fy, fz), 0.34, 0.285, 0.088, segs=28)
        add_hollow_ring(bm_steel, (fx, fy, fz + 0.048), 0.35, 0.29, 0.018, segs=28)
        for g_ang in (0.0, math.pi * 0.25, math.pi * 0.5, math.pi * 0.75):
            add_box(bm_steel, (fx, fy, fz + 0.052), (0.60, 0.012, 0.012), rot_euler=(0.0, 0.0, g_ang))
        add_cyl(bm_iron, (fx, fy, fz + 0.052), 0.055, 0.055, 0.018, segs=16)
        # Impeller hub + 7 pitched blades
        add_cyl(bm_steel, (fx, fy, fz - 0.005), 0.065, 0.065, 0.044, segs=16)
        for b in range(7):
            ang = (2.0 * math.pi * b) / 7.0
            ca, sa = math.cos(ang), math.sin(ang)
            m = (
                Matrix.Translation((fx + ca * 0.165, fy + sa * 0.165, fz - 0.005))
                @ Matrix.Rotation(ang, 4, 'Z')
                @ Matrix.Rotation(math.radians(24.0), 4, 'X')
                @ Matrix.Diagonal((0.20, 0.065, 0.010, 1.0))
            )
            bmesh.ops.create_cube(bm_steel, size=1.0, matrix=m)

    bake_objs.append(create_part_mesh("Mainframe_CastIron", bm_iron, mat_iron, bevel_width=0.007))
    bake_objs.append(create_part_mesh("Mainframe_Hull", bm_hull, mat_hull, bevel_width=0.006))
    bake_objs.append(create_part_mesh("Mainframe_CeramicShell", bm_ceramic, mat_ceramic, bevel_width=0.010))
    bake_objs.append(create_part_mesh("Mainframe_SteelHardware", bm_steel, mat_steel, bevel_width=0.004))
    bake_objs.append(create_part_mesh("Mainframe_CopperBus", bm_copper, mat_copper, smooth=True))
    bake_objs.append(create_part_mesh("Mainframe_HazardTrim", bm_haz, mat_hazard))


def build_dual_screen_wall(
    mat_iron, mat_hull, mat_ceramic, mat_steel,
    mat_main_screen, mat_detail_screen, mat_status_led, mat_compute_led,
    bake_objs, dynamic_objs
):
    """
    Distinct Asymmetric Dual-Screen Vertical Scientific Display Wall (NO wraparound radar hood!):
      - Flat vertical facing -Y (Blender) = +Z (Unity) for pixel-accurate tech-tree clicking!
      - Screen_Main   : Blender (-0.28, -0.65, 1.56), size 1.28m W x 0.80m H (exact 16:10, 512x320)
      - Screen_Detail : Blender (+0.76, -0.65, 1.56), size 0.64m W x 0.80m H (vertical spec/telemetry)
      - Status_Led    : Blender (-1.06, -0.64, 1.88) -> Unity (+1.06, 1.88, +0.64)
      - Compute_Led   : Blender (-1.06, -0.64, 1.66) + upper brow compute activity strip
    """
    bm_iron = bmesh.new()
    bm_hull = bmesh.new()
    bm_ceramic = bmesh.new()
    bm_steel = bmesh.new()
    bm_status = bmesh.new()
    bm_compute = bmesh.new()

    # Recessed dark bezel backing wall spanning both screens (bx: -1.14 .. +1.14, bz: 1.08 .. 2.08)
    add_box(bm_iron, (0.0, -0.585, 1.58), (2.28, 0.11, 1.00))

    # Clean Ceramic-White Lab Frame Surround (top brow, bottom sill, outer cheeks — sleek & vertical!)
    add_box(bm_ceramic, (0.0, -0.635, 2.06), (2.34, 0.14, 0.12))
    add_box(bm_ceramic, (0.0, -0.625, 1.09), (2.34, 0.12, 0.10))
    add_box(bm_ceramic, (-1.155, -0.625, 1.58), (0.09, 0.12, 0.96))
    add_box(bm_ceramic, (1.155, -0.625, 1.58), (0.09, 0.12, 0.96))

    # Brushed-steel chamfered frame borders around Screen_Main (bx: -0.92 .. +0.36, bz: 1.16 .. 1.96)
    m_cx, m_w, m_h = -0.28, 1.28, 0.80
    bt = 0.032
    add_box(bm_steel, (m_cx, -0.645, 1.56 + m_h * 0.5 + bt * 0.5), (m_w + bt * 2, 0.042, bt))
    add_box(bm_steel, (m_cx, -0.645, 1.56 - m_h * 0.5 - bt * 0.5), (m_w + bt * 2, 0.042, bt))
    add_box(bm_steel, (m_cx - m_w * 0.5 - bt * 0.5, -0.645, 1.56), (bt, 0.042, m_h))
    add_box(bm_steel, (m_cx + m_w * 0.5 + bt * 0.5, -0.645, 1.56), (bt, 0.042, m_h))

    # Brushed-steel chamfered frame borders around Screen_Detail (bx: +0.44 .. +1.08, bz: 1.16 .. 1.96)
    d_cx, d_w, d_h = 0.76, 0.64, 0.80
    add_box(bm_steel, (d_cx, -0.645, 1.56 + d_h * 0.5 + bt * 0.5), (d_w + bt * 2, 0.042, bt))
    add_box(bm_steel, (d_cx, -0.645, 1.56 - d_h * 0.5 - bt * 0.5), (d_w + bt * 2, 0.042, bt))
    add_box(bm_steel, (d_cx - d_w * 0.5 - bt * 0.5, -0.645, 1.56), (bt, 0.042, d_h))
    add_box(bm_steel, (d_cx + d_w * 0.5 + bt * 0.5, -0.645, 1.56), (bt, 0.042, d_h))

    # Vertical inter-screen instrument spine (between Main and Detail screens at bx = +0.40)
    add_box(bm_hull, (0.40, -0.635, 1.56), (0.048, 0.055, 0.86))
    for bz in (1.24, 1.40, 1.56, 1.72, 1.88):
        add_bolt(bm_steel, (0.40, -0.666, bz), radius=0.008, height=0.008, rot_euler=(math.pi * 0.5, 0.0, 0.0))

    # Far-left vertical telemetry indicator strip (Blender bx = -1.035, bz = 1.20 .. 1.96)
    add_box(bm_hull, (-1.035, -0.635, 1.56), (0.11, 0.048, 0.84))
    # Status_Led housing + glowing vertical pill (Blender (-1.035, -0.658, 1.86) -> Unity (+1.035, 1.86, +0.658))
    add_box(bm_iron, (-1.035, -0.652, 1.86), (0.072, 0.022, 0.14))
    add_box(bm_status, (-1.035, -0.665, 1.86), (0.050, 0.016, 0.11))

    # Compute_Led housing + 4 stacked compute-pulse LED bars + top brow matrix
    add_box(bm_iron, (-1.035, -0.652, 1.60), (0.072, 0.022, 0.30))
    for k in range(4):
        add_box(bm_compute, (-1.035, -0.665, 1.70 - k * 0.068), (0.050, 0.016, 0.042))
    # Upper scientific brow compute activity LED array (10 crisp slots above MainScreen)
    add_box(bm_iron, (-0.28, -0.695, 2.06), (0.86, 0.032, 0.052))
    for k in range(10):
        kx = -0.64 + k * 0.08
        add_box(bm_compute, (kx, -0.712, 2.06), (0.048, 0.012, 0.024))

    # Subtle ventilation louver grille below Status/Compute column
    for lv in range(4):
        add_box(bm_iron, (-1.035, -0.656, 1.38 - lv * 0.048), (0.068, 0.014, 0.020))

    # Exact Flat Vertical UV Screen Quads (y = -0.650 -> Unity z = +0.650, zero tilt for exact click raycast!)
    create_uv_screen_quad(
        "Screen_Main", 1.28, 0.80,
        Matrix.Translation((-0.28, -0.650, 1.56)),
        mat_main_screen, dynamic_objs,
    )
    create_uv_screen_quad(
        "Screen_Detail", 0.64, 0.80,
        Matrix.Translation((0.76, -0.650, 1.56)),
        mat_detail_screen, dynamic_objs,
    )

    bake_objs.append(create_part_mesh("DisplayWall_CastIron", bm_iron, mat_iron, bevel_width=0.005))
    bake_objs.append(create_part_mesh("DisplayWall_Hull", bm_hull, mat_hull, bevel_width=0.005))
    bake_objs.append(create_part_mesh("DisplayWall_Ceramic", bm_ceramic, mat_ceramic, bevel_width=0.008))
    bake_objs.append(create_part_mesh("DisplayWall_SteelBezel", bm_steel, mat_steel, bevel_width=0.003))
    dynamic_objs.append(create_part_mesh("Status_Led", bm_status, mat_status_led))
    dynamic_objs.append(create_part_mesh("Compute_Led", bm_compute, mat_compute_led))


def build_research_desk_and_controls(
    mat_iron, mat_hull, mat_ceramic, mat_steel, mat_copper, mat_hazard, mat_glass,
    mat_status_led, mat_compute_led,
    bake_objs, dynamic_objs, control_manifest
):
    """
    Clean Scientific Research Workbench Desk (NO keyboard, NO trackball, NO radar clutter!):
    Contains ONLY the 5 real controls a research supercomputer needs, aligned 1-to-1 with SupercomputerPrefab.cs:
      1. PowerToggle  : Blender (-0.92, -0.96, 0.96) -> Unity (+0.92, 0.96, +0.96) — Heavy Main Power Switch
      2. NodePrev     : Blender (-0.56, -0.96, 0.96) -> Unity (+0.56, 0.96, +0.96) — Previous Tech Stepper
      3. NodeNext     : Blender (-0.30, -0.96, 0.96) -> Unity (+0.30, 0.96, +0.96) — Next Tech Stepper
      4. StartCancel  : Blender (+0.02, -0.96, 0.96) -> Unity (-0.02, 0.96, +0.96) — Wide Execute / Halt Bar
      5. ChipBay      : Blender (+0.68, -0.90, 0.98) -> Unity (-0.68, 0.98, +0.90) — Physical PCB Card Magazine Bay
    """
    bm_iron = bmesh.new()
    bm_hull = bmesh.new()
    bm_ceramic = bmesh.new()
    bm_steel = bmesh.new()
    bm_copper = bmesh.new()
    bm_haz = bmesh.new()
    bm_glass = bmesh.new()

    # 1. Clean Laboratory Workbench Structure (matches deskCol: center (0, 0.52, 0.78), size (2.40, 0.76, 0.56))
    # Twin side support legs with open operator legroom in center
    for sx in (-1.0, 1.0):
        add_box(bm_iron, (sx * 1.02, -0.82, 0.56), (0.28, 0.50, 0.64))
        add_box(bm_ceramic, (sx * 1.18, -0.82, 0.56), (0.06, 0.54, 0.68))
        add_box(bm_hull, (sx * 1.02, -1.075, 0.64), (0.22, 0.024, 0.42))

    # Horizontal cantilevered lab worktop slab (by: -1.10 .. -0.54, bz: 0.84 .. 0.92)
    add_box(bm_iron, (0.0, -0.82, 0.875), (2.36, 0.56, 0.085))
    add_box(bm_steel, (0.0, -0.82, 0.922), (2.28, 0.50, 0.014))
    # Crisp chamfered ceramic-white front lip trim
    add_box(bm_ceramic, (0.0, -1.105, 0.885), (2.40, 0.036, 0.095))
    # Angled control deck riser strip along front-left/center (bx: -1.06 .. +0.24, by: -1.08 .. -0.72)
    add_box(bm_hull, (-0.41, -0.90, 0.942), (1.32, 0.36, 0.036))
    add_box(bm_steel, (-0.41, -1.082, 0.942), (1.32, 0.010, 0.036))
    for bx in (-1.03, -0.74, -0.18, 0.21):
        for by in (-1.05, -0.75):
            add_bolt(bm_steel, (bx, by, 0.964), radius=0.006, height=0.006)

    def reg_ctrl(ctrl_id, part_name, b_pivot, b_axis, col_size):
        control_manifest.append({
            "id": ctrl_id,
            "part": part_name,
            "pivot": blender_to_unity_pos(Vector(b_pivot)),
            "axis": blender_to_unity_dir(Vector(b_axis)),
            "size": col_size,
        })

    # --- Control 1: PowerToggle — Refined Guarded Industrial Power Rocker Switch (-0.92, -0.96, 0.96) ---
    px, py, pz = -0.92, -0.96, 0.96
    add_box(bm_iron, (px, py, pz + 0.010), (0.185, 0.175, 0.022))
    add_box(bm_steel, (px, py, pz + 0.021), (0.162, 0.152, 0.008))
    for sx in (-1.0, 1.0):
        for sy in (-1.0, 1.0):
            add_bolt(bm_steel, (px + sx * 0.076, py + sy * 0.072, pz + 0.026), radius=0.0045, height=0.005)
    # Protective U-guard ears with rear hinge crossbar & pin
    for sx in (-1.0, 1.0):
        add_box(bm_steel, (px + sx * 0.076, py, pz + 0.038), (0.014, 0.140, 0.044))
        add_box(bm_iron, (px + sx * 0.076, py - 0.062, pz + 0.030), (0.018, 0.020, 0.028))
    add_cyl(bm_steel, (px, py + 0.060, pz + 0.052), 0.006, 0.006, 0.162, segs=12, rot_euler=(0.0, math.radians(90.0), 0.0))
    add_box(bm_haz, (px, py + 0.072, pz + 0.024), (0.140, 0.016, 0.008))
    # Recessed switch boot + sculpted ribbed rocker paddle
    add_box(bm_iron, (px, py, pz + 0.026), (0.124, 0.110, 0.012))
    bm_pwr = bmesh.new()
    add_box(bm_pwr, (px, py, pz + 0.036), (0.112, 0.096, 0.022), rot_euler=(math.radians(-10.0), 0.0, 0.0))
    add_box(bm_pwr, (px, py, pz + 0.046), (0.098, 0.082, 0.010), rot_euler=(math.radians(-10.0), 0.0, 0.0))
    for ry_off in (-0.022, 0.0, 0.022):
        add_box(bm_pwr, (px, py + ry_off, pz + 0.052 + ry_off * 0.176), (0.082, 0.008, 0.006), rot_euler=(math.radians(-10.0), 0.0, 0.0))
    dynamic_objs.append(create_part_mesh("Btn_PowerToggle", bm_pwr, mat_hazard, bevel_width=0.0025))
    reg_ctrl("PowerToggle", "Btn_PowerToggle", (px, py, pz + 0.036), (0.0, 0.0, -1.0), (0.20, 0.14, 0.22))

    # --- Controls 2..5: Refined 4-Way Industrial D-Pad Navigation Pod (-0.48, -0.90, 0.96) ---
    # Controls 512x320 Tech Tree Viewport Panning (Up / Down / Left / Right)
    dcx, dcy, dcz = -0.48, -0.90, 0.96
    # CNC-milled octagonal-bevel cast-iron pod base + machined stainless bezel frame
    add_box(bm_iron, (dcx, dcy, dcz + 0.010), (0.430, 0.355, 0.022))
    add_box(bm_steel, (dcx, dcy, dcz + 0.022), (0.402, 0.328, 0.009))
    add_box(bm_iron, (dcx, dcy, dcz + 0.025), (0.378, 0.304, 0.008))
    add_box(bm_haz, (dcx, dcy - 0.168, dcz + 0.016), (0.340, 0.014, 0.010))
    for sx in (-1.0, 1.0):
        for sy in (-1.0, 1.0):
            add_bolt(bm_steel, (dcx + sx * 0.192, dcy + sy * 0.156, dcz + 0.027), radius=0.005, height=0.006)
            # Corner diagonal guard bumpers framing the 4-way cross
            add_box(bm_hull, (dcx + sx * 0.145, dcy + sy * 0.118, dcz + 0.034), (0.072, 0.058, 0.014))
            add_box(bm_steel, (dcx + sx * 0.145, dcy + sy * 0.118, dcz + 0.042), (0.056, 0.042, 0.005))

    # Central circular machined pivot medallion with glowing cyan crosshair indicator
    add_hollow_ring(bm_steel, (dcx, dcy, dcz + 0.036), 0.050, 0.035, 0.018, segs=24)
    add_cyl(bm_iron, (dcx, dcy, dcz + 0.034), 0.035, 0.035, 0.014, segs=24)
    bm_dpad_hub = bmesh.new()
    add_box(bm_dpad_hub, (dcx, dcy, dcz + 0.043), (0.038, 0.006, 0.005))
    add_box(bm_dpad_hub, (dcx, dcy, dcz + 0.043), (0.006, 0.038, 0.005))
    add_cyl(bm_dpad_hub, (dcx, dcy, dcz + 0.043), 0.009, 0.009, 0.006, segs=14)
    dynamic_objs.append(create_part_mesh("Dpad_CenterHub", bm_dpad_hub, mat_compute_led))

    # 4 sculpted directional keycaps (each: steel switch collar + rubber boot + stepped dark hull plunger + glowing cyan directional arrow)
    dpad_specs = (
        # (control_id, part_name, bx, by, rot_z_rad)  rot_z aligns arrow pointing toward local +Y
        ("PanUp",    "Btn_PanUp",    dcx,        dcy + 0.12, 0.0),
        ("PanDown",  "Btn_PanDown",  dcx,        dcy - 0.12, math.pi),
        ("PanLeft",  "Btn_PanLeft",  dcx - 0.14, dcy,        math.pi * 0.5),
        ("PanRight", "Btn_PanRight", dcx + 0.14, dcy,       -math.pi * 0.5),
    )
    for cid, pname, bx, by, rz in dpad_specs:
        # Machined steel socket bezel & recessed cast-iron dust boot
        add_box(bm_steel, (bx, by, dcz + 0.030), (0.114, 0.094, 0.012))
        add_box(bm_iron, (bx, by, dcz + 0.035), (0.100, 0.080, 0.012))
        # Stepped dark industrial plunger body (baked with crisp bevels & AO)
        add_box(bm_hull, (bx, by, dcz + 0.045), (0.092, 0.072, 0.016))
        add_box(bm_ceramic, (bx, by, dcz + 0.055), (0.080, 0.062, 0.008))

        # Sculpted glowing cyan arrow inlay rotated cleanly toward the pan direction
        bm_arrow = bmesh.new()
        cos_a = math.cos(rz)
        sin_a = math.sin(rz)

        def _rot_xy(lx, ly):
            return (bx + lx * cos_a - ly * sin_a, by + lx * sin_a + ly * cos_a)

        # Arrow chevron wings (left & right angled bars meeting at tip) + short shaft
        p_left = _rot_xy(-0.013, 0.004)
        p_right = _rot_xy(0.013, 0.004)
        p_tip = _rot_xy(0.0, 0.016)
        p_stem = _rot_xy(0.0, -0.010)
        add_box(bm_arrow, (p_left[0], p_left[1], dcz + 0.061), (0.032, 0.010, 0.007), rot_euler=(0.0, 0.0, rz + math.radians(40.0)))
        add_box(bm_arrow, (p_right[0], p_right[1], dcz + 0.061), (0.032, 0.010, 0.007), rot_euler=(0.0, 0.0, rz - math.radians(40.0)))
        add_box(bm_arrow, (p_tip[0], p_tip[1], dcz + 0.061), (0.012, 0.012, 0.007), rot_euler=(0.0, 0.0, rz + math.radians(45.0)))
        add_box(bm_arrow, (p_stem[0], p_stem[1], dcz + 0.060), (0.011, 0.022, 0.006), rot_euler=(0.0, 0.0, rz))
        dynamic_objs.append(create_part_mesh(pname, bm_arrow, mat_compute_led, bevel_width=0.0015))
        reg_ctrl(cid, pname, (bx, by, dcz + 0.052), (0.0, 0.0, -1.0), (0.13, 0.12, 0.11))

    # --- Control 6: StartCancel (+0.02, -0.96, 0.96) — Refined Guarded Compute Execute / Halt Bar ---
    sx_c, sy_c, sz_c = 0.02, -0.96, 0.96
    add_box(bm_iron, (sx_c, sy_c, sz_c + 0.010), (0.320, 0.188, 0.024))
    add_box(bm_steel, (sx_c, sy_c, sz_c + 0.022), (0.296, 0.164, 0.008))
    for sgn_x in (-1.0, 1.0):
        for sgn_y in (-1.0, 1.0):
            add_bolt(bm_steel, (sx_c + sgn_x * 0.144, sy_c + sgn_y * 0.078, sz_c + 0.027), radius=0.0045, height=0.005)
    # Heavy machined steel side guard rails with stepped front/rear caps
    for sgn in (-1.0, 1.0):
        add_box(bm_steel, (sx_c + sgn * 0.146, sy_c, sz_c + 0.038), (0.018, 0.158, 0.048))
        add_box(bm_iron, (sx_c + sgn * 0.146, sy_c, sz_c + 0.062), (0.020, 0.130, 0.008))
    add_box(bm_haz, (sx_c, sy_c - 0.086, sz_c + 0.022), (0.270, 0.016, 0.010))
    # Recessed gasket collar + stepped illuminated execute bar with tactile ribs
    add_box(bm_iron, (sx_c, sy_c, sz_c + 0.029), (0.258, 0.136, 0.014))
    bm_go = bmesh.new()
    add_box(bm_go, (sx_c, sy_c, sz_c + 0.041), (0.244, 0.122, 0.024))
    add_box(bm_go, (sx_c, sy_c, sz_c + 0.054), (0.226, 0.104, 0.010))
    for gx_off in (-0.068, 0.0, 0.068):
        add_box(bm_go, (sx_c + gx_off, sy_c, sz_c + 0.060), (0.042, 0.010, 0.005))
    dynamic_objs.append(create_part_mesh("Btn_StartCancel", bm_go, mat_status_led, bevel_width=0.0025))
    reg_ctrl("StartCancel", "Btn_StartCancel", (sx_c, sy_c, sz_c + 0.042), (0.0, 0.0, -1.0), (0.30, 0.16, 0.24))

    # --- Control 5: ChipBay (+0.68, -0.90, 0.98) — Physical Circuit-Board Cartridge Magazine Bay ---
    cb_x, cb_y, cb_z = 0.68, -0.88, 0.93
    # Heavy recessed PCB card-cage housing (0.50m W x 0.30m D)
    add_box(bm_iron, (cb_x, cb_y, cb_z + 0.025), (0.50, 0.30, 0.05))
    # Raised left/right/rear walls creating a true recessed open-top cartridge well
    add_box(bm_hull, (cb_x - 0.23, cb_y, cb_z + 0.085), (0.045, 0.30, 0.11))
    add_box(bm_hull, (cb_x + 0.23, cb_y, cb_z + 0.085), (0.045, 0.30, 0.11))
    add_box(bm_hull, (cb_x, cb_y + 0.13, cb_z + 0.095), (0.50, 0.045, 0.13))
    add_box(bm_steel, (cb_x, cb_y - 0.135, cb_z + 0.062), (0.50, 0.032, 0.064))
    # Front hazard feed strip
    add_box(bm_haz, (cb_x, cb_y - 0.154, cb_z + 0.056), (0.42, 0.012, 0.030))
    # 5 precision copper-contact PCB card-guide slots inside the bay!
    for k in range(5):
        slot_x = cb_x - 0.15 + k * 0.075
        add_box(bm_steel, (slot_x, cb_y, cb_z + 0.068), (0.016, 0.21, 0.048))
        add_box(bm_copper, (slot_x, cb_y + 0.095, cb_z + 0.078), (0.026, 0.018, 0.040))
    # Angled borosilicate glass inspection dust-hood over rear half of PCB bay
    add_box(bm_glass, (cb_x, cb_y + 0.04, cb_z + 0.152), (0.44, 0.18, 0.012), rot_euler=(math.radians(16.0), 0.0, 0.0))
    reg_ctrl("ChipBay", "Desk_ChipBay", (cb_x, cb_y, cb_z + 0.07), (0.0, 0.0, -1.0), (0.56, 0.34, 0.38))

    bake_objs.append(create_part_mesh("Desk_CastIron", bm_iron, mat_iron, bevel_width=0.006))
    bake_objs.append(create_part_mesh("Desk_Hull", bm_hull, mat_hull, bevel_width=0.005))
    bake_objs.append(create_part_mesh("Desk_Ceramic", bm_ceramic, mat_ceramic, bevel_width=0.006))
    bake_objs.append(create_part_mesh("Desk_Steel", bm_steel, mat_steel, bevel_width=0.003))
    bake_objs.append(create_part_mesh("Desk_CopperContacts", bm_copper, mat_copper, bevel_width=0.002))
    bake_objs.append(create_part_mesh("Desk_HazardTrim", bm_haz, mat_hazard))
    dynamic_objs.append(create_part_mesh("Desk_ChipBayGlass", bm_glass, mat_glass))


def build_cooling_system_and_sight_glass(
    mat_iron, mat_steel, mat_copper, mat_pipe_blue, mat_coolant, mat_glass,
    bake_objs, dynamic_objs
):
    """
    Integrated Liquid-Cooling Loop:
      1. Front-Left Operator-Visible Borosilicate Sight-Glass Gauge at Blender (-1.12, -0.42, 1.24)
         -> Unity (+1.12, 1.24, +0.42), containing dynamic Coolant_Level (Mat_CoolantLiquid) + Mat_Glass outer tube!
      2. Rear-Right Standardized Water Pipe Inlet Flange at Blender (-0.75, +1.50, 0.14)
         -> Unity (+0.75, 0.14, -1.50) matching WaterInletGeometry.SupercomputerInlet*!
      3. Rear Copper Finned Heat-Exchanger Bank & Side Copper Manifold Pipes linking Rear Inlet <-> Front Sight-Glass.
    """
    bm_iron = bmesh.new()
    bm_steel = bmesh.new()
    bm_copper = bmesh.new()
    bm_blue = bmesh.new()
    bm_glass = bmesh.new()
    bm_coolant = bmesh.new()

    # 1. Front-Left Vertical Borosilicate Coolant Sight-Glass (Blender (-1.12, -0.42, 1.24) -> Unity (+1.12, 1.24, +0.42))
    sg_x, sg_y, sg_z = -1.14, -0.42, 1.38
    # Top & bottom machined manifolds + blue coolant identification collars
    add_cyl(bm_iron, (sg_x, sg_y, sg_z - 0.44), 0.125, 0.125, 0.08, segs=22)
    add_cyl(bm_blue, (sg_x, sg_y, sg_z - 0.38), 0.130, 0.130, 0.042, segs=22)
    add_cyl(bm_iron, (sg_x, sg_y, sg_z + 0.44), 0.125, 0.125, 0.08, segs=22)
    add_cyl(bm_blue, (sg_x, sg_y, sg_z + 0.38), 0.130, 0.130, 0.042, segs=22)
    # 3 protective vertical steel cage rods around sight glass
    for k in range(3):
        ang = math.radians(150.0 + k * 90.0)
        rx = sg_x + 0.118 * math.cos(ang)
        ry = sg_y + 0.118 * math.sin(ang)
        add_cyl(bm_steel, (rx, ry, sg_z), 0.012, 0.012, 0.84, segs=10)
    # Graduation rings
    for gz in (sg_z - 0.16, sg_z + 0.16):
        add_hollow_ring(bm_steel, (sg_x, sg_y, gz), 0.118, 0.104, 0.018, segs=22)

    # Outer translucent glass cylinder (Mat_Glass) + Inner dynamic Coolant_Level (Mat_CoolantLiquid)
    add_cyl(bm_glass, (sg_x, sg_y, sg_z), 0.100, 0.100, 0.72, segs=24)
    add_cyl(bm_coolant, (sg_x, sg_y, sg_z), 0.082, 0.082, 0.68, segs=22)

    # Copper feed & return pipes connecting Front Sight-Glass along left flank into Rear Cooling Plant
    add_pipe_segment(bm_copper, (sg_x, sg_y, sg_z + 0.48), (sg_x, sg_y, 2.02), 0.032, segs=12)
    add_pipe_segment(bm_copper, (sg_x, sg_y, 2.02), (-1.14, 1.16, 2.02), 0.032, segs=12)
    add_pipe_segment(bm_copper, (-1.14, 1.16, 2.02), (-0.75, 1.16, 2.02), 0.032, segs=12)
    add_pipe_segment(bm_copper, (sg_x, sg_y, sg_z - 0.48), (sg_x, sg_y, 0.44), 0.032, segs=12)
    add_pipe_segment(bm_copper, (sg_x, sg_y, 0.44), (-1.14, 1.16, 0.44), 0.032, segs=12)
    add_pipe_segment(bm_copper, (-1.14, 1.16, 0.44), (-0.75, 1.16, 0.44), 0.032, segs=12)

    # 2. Exact Rear Water Pipe Inlet Flange (Blender (-0.75, +1.50, 0.14) -> Unity (+0.75, 0.14, -1.50))
    inlet_x, flange_y, flange_z = -0.75, 1.50, 0.14
    add_pipe_segment(bm_steel, (inlet_x, 1.14, flange_z), (inlet_x, flange_y, flange_z), 0.082, segs=18)
    add_pipe_segment(bm_steel, (inlet_x, 1.14, flange_z), (inlet_x, 1.14, 0.56), 0.068, segs=16)

    # Bolted outer flange collar flush at by = +1.50
    add_cyl(bm_iron, (inlet_x, flange_y - 0.022, flange_z), 0.135, 0.135, 0.044, segs=22, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    for k in range(6):
        ang = math.radians(k * 60.0)
        add_bolt(
            bm_iron,
            (inlet_x + 0.110 * math.cos(ang), flange_y + 0.004, flange_z + 0.110 * math.sin(ang)),
            radius=0.012, height=0.018, rot_euler=(math.pi * 0.5, 0.0, 0.0),
        )
    add_box(bm_iron, (inlet_x, 1.20, 0.07), (0.22, 0.18, 0.14))
    add_cyl(bm_iron, (inlet_x, 1.14, flange_z), 0.092, 0.092, 0.13, segs=16)
    # Standard Blue Identification Sleeve (Mat_PipeBlue)
    add_cyl(bm_blue, (inlet_x, flange_y - 0.11, flange_z), 0.102, 0.102, 0.095, segs=20, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    # Copper hex union collar
    add_cyl(bm_copper, (inlet_x, flange_y - 0.22, flange_z), 0.106, 0.106, 0.058, segs=6, rot_euler=(math.pi * 0.5, 0.0, 0.0))

    # 3. Rear Liquid-Cooling Heat-Exchanger Pump & Copper Radiator Bank (bx = -0.75, by = +1.18, bz = 0.60..1.98)
    add_cyl(bm_iron, (inlet_x, 1.18, 0.68), 0.18, 0.18, 0.24, segs=22)
    add_cyl(bm_blue, (inlet_x, 1.18, 0.82), 0.185, 0.185, 0.055, segs=22)
    # Vertical copper heat-exchanger header & finned radiator core
    add_pipe_segment(bm_copper, (inlet_x, 1.18, 0.85), (inlet_x, 1.18, 2.02), 0.048, segs=16)
    add_pipe_segment(bm_copper, (inlet_x, 1.18, 1.88), (-0.28, 1.16, 1.88), 0.040, segs=14)
    add_pipe_segment(bm_copper, (inlet_x, 1.18, 1.02), (-0.28, 1.16, 1.02), 0.040, segs=14)
    for fin in range(14):
        fz = 1.08 + fin * 0.056
        add_box(bm_copper, (-0.54, 1.18, fz), (0.38, 0.11, 0.010))
    # Rear shutoff valve wheel on pump body
    add_cyl(bm_steel, (inlet_x, 1.32, 0.68), 0.016, 0.016, 0.14, segs=10, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    add_hollow_ring(bm_copper, (inlet_x, 1.38, 0.68), 0.095, 0.076, 0.018, segs=20)

    bake_objs.append(create_part_mesh("Cooling_CastIron", bm_iron, mat_iron, smooth=True))
    bake_objs.append(create_part_mesh("Cooling_SteelPipes", bm_steel, mat_steel, smooth=True))
    bake_objs.append(create_part_mesh("Cooling_CopperRadiator", bm_copper, mat_copper, smooth=True))
    bake_objs.append(create_part_mesh("Cooling_PipeBlue", bm_blue, mat_pipe_blue, smooth=True))
    dynamic_objs.append(create_part_mesh("Coolant_GlassTube", bm_glass, mat_glass, smooth=True))
    dynamic_objs.append(create_part_mesh("Coolant_Level", bm_coolant, mat_coolant, smooth=True))


def build_automation_conveyor_port(mat_steel, mat_hull, mat_remap, bake_objs):
    """
    Side Automated Circuit-Board Conveyor Inlet Portal (Unity -X = Blender +X):
      - Reuses standardized common_parts/conveyor_portal.blend (0.64m W x 0.52m H, belt Z = 0.65m)
      - Placed at Blender (0.99, 0.00, 0.0) -> outer mouth flush at bx = +1.35 (EXACT Unity (-1.35, 0.65, 0.00)!)
    """
    portal_parts = append_common_part(
        "conveyor_portal.blend",
        "AutoPort_ChipIn",
        location=(0.99, 0.00, 0.0),
        rotation_euler=(0.0, 0.0, 0.0),
        material_remap=mat_remap,
        fallback_mat=mat_steel,
    )
    if isinstance(portal_parts, tuple):
        bake_objs.extend(portal_parts[0])
    else:
        bake_objs.extend(portal_parts)

    # 3 machined stainless intake rollers inside the portal (top flush at exact 0.650m)
    bm_rol = bmesh.new()
    for rx in (1.06, 1.18, 1.29):
        add_cyl(
            bm_rol, (rx, 0.00, CONVEYOR_SURFACE_Z - 0.032),
            0.032, 0.032, CONVEYOR_INNER_W - 0.03,
            segs=16, rot_euler=(math.pi * 0.5, 0.0, 0.0),
        )
    bake_objs.append(create_part_mesh("AutoPort_Rollers", bm_rol, mat_steel, smooth=True))

    bm_col = bmesh.new()
    add_box(bm_col, (1.16, 0.00, 0.58), (0.06, 0.80, 0.05))
    add_box(bm_col, (1.16, 0.00, 1.24), (0.06, 0.80, 0.05))
    bake_objs.append(create_part_mesh("AutoPort_Collar", bm_col, mat_hull, bevel_width=0.004))


def bake_atlas_maps(bake_objs, source_mats):
    t0 = time.time()
    print(f"[Supercomputer] Concave-UV packing {len(bake_objs)} parts into {BAKE_RES}x{BAKE_RES} Contact AO atlas...")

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

    def _get_active_output(node):
        if node.type == 'MIX':
            if node.data_type == 'RGBA':
                return next(s for s in node.outputs if s.type == 'RGBA')
            if node.data_type == 'VECTOR':
                return next(s for s in node.outputs if s.type == 'VECTOR')
            return next(s for s in node.outputs if s.type == 'VALUE')
        return node.outputs[0]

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
            nt.links.new(_get_active_output(src), emit.inputs["Color"])
            nt.links.new(emit.outputs["Emission"], out.inputs["Surface"])

    print("[Supercomputer] Baking Cycles Contact AO Atlas (1024x1024, samples=14)...")
    bpy.ops.object.bake(type='EMIT')
    ao_path = os.path.join(OUT_DIR, "supercomputer_ao.png")
    img_ao.filepath_raw = ao_path
    img_ao.file_format = 'PNG'
    img_ao.save()

    for mat in source_mats:
        nt = mat.node_tree
        out = nt.nodes.get("MatOutput")
        bsdf = nt.nodes.get("MainBSDF")
        if out and bsdf:
            nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])

    print(f"[Supercomputer] Cycles Contact AO bake finished in {time.time() - t0:.1f}s -> {ao_path}")


def write_controls_manifest(out_path, manifest):
    with open(out_path, "w", encoding="utf-8") as f:
        f.write("# Supercomputer Scientific Research Terminal Controls Manifest (Unity local space)\n")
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
        scene.world = bpy.data.worlds.new("SupercomputerPreviewWorld")
    scene.world.use_nodes = True
    bg = next((n for n in scene.world.node_tree.nodes if n.type == 'BACKGROUND'), None)
    if bg:
        bg.inputs[0].default_value = (0.11, 0.16, 0.21, 1.0)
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


def build_supercomputer():
    clear_scene()

    # Exact Material Slot Names matching ClientPrefabVisualDecorator.Supercomputer.cs!
    mat_iron = make_stylized_bake_mat(
        "Mat_CastIron", (0.16, 0.19, 0.22),
        metallic=0.78, roughness=0.46, style="metal",
        bump_strength=0.15, edge_wear_strength=0.40, edge_wear_color=(0.46, 0.50, 0.56),
    )
    mat_hull = make_stylized_bake_mat(
        "Mat_Hull", (0.18, 0.24, 0.30),
        metallic=0.32, roughness=0.48, style="metal",
        bump_strength=0.14, edge_wear_strength=0.42, edge_wear_color=(0.56, 0.62, 0.68),
    )
    mat_ceramic = make_stylized_bake_mat(
        "Mat_LabCeramic", (0.76, 0.78, 0.78),
        metallic=0.06, roughness=0.52, style="white_paint",
        bump_strength=0.10, edge_wear_strength=0.44, edge_wear_color=(0.20, 0.22, 0.25),
        edge_wear_metallic=0.75,
    )
    mat_steel = make_stylized_bake_mat(
        "Mat_SteelBright", (0.64, 0.68, 0.72),
        metallic=0.88, roughness=0.30, style="metal",
        bump_strength=0.10, edge_wear_strength=0.40, edge_wear_color=(0.76, 0.80, 0.84),
    )
    mat_copper = make_stylized_bake_mat(
        "Mat_Copper", (0.78, 0.44, 0.20),
        metallic=0.88, roughness=0.34, style="metal",
    )
    mat_pipe_blue = make_stylized_bake_mat(
        "Mat_PipeBlue", (0.16, 0.44, 0.72),
        metallic=0.36, roughness=0.42, style="metal",
    )
    mat_hazard = make_stylized_bake_mat(
        "Mat_HazardYellow", (0.84, 0.62, 0.14),
        metallic=0.14, roughness=0.48, style="hazard",
    )

    source_bake_mats = [
        mat_iron, mat_hull, mat_ceramic, mat_steel, mat_copper, mat_pipe_blue, mat_hazard,
    ]

    # Exact Dynamic Material Slot Names (OUTSIDE AO packing -> crisp unit UV0!)
    mat_main_screen = make_simple_mat("Mat_MainScreen", (0.04, 0.22, 0.30), metallic=0.04, roughness=0.14, emission=(0.08, 0.64, 0.84), emission_strength=2.0)
    mat_detail_screen = make_simple_mat("Mat_DetailScreen", (0.04, 0.18, 0.26), metallic=0.04, roughness=0.14, emission=(0.10, 0.56, 0.78), emission_strength=1.8)
    mat_status_led = make_simple_mat("Mat_StatusLed", (0.18, 0.94, 0.56), metallic=0.08, roughness=0.16, emission=(0.14, 0.88, 0.48), emission_strength=2.8)
    mat_compute_led = make_simple_mat("Mat_ComputeLed", (0.18, 0.86, 1.00), metallic=0.08, roughness=0.16, emission=(0.14, 0.76, 0.96), emission_strength=2.6)
    mat_coolant = make_simple_mat("Mat_CoolantLiquid", (0.16, 0.72, 0.94), metallic=0.05, roughness=0.14, emission=(0.10, 0.56, 0.86), emission_strength=1.4)
    mat_glass = make_simple_mat("Mat_Glass", (0.70, 0.90, 0.96), metallic=0.05, roughness=0.10, alpha=0.26)

    mat_remap = {
        "Mat_PartIron": mat_iron,
        "Mat_PartSteel": mat_steel,
        "Mat_PartCopper": mat_copper,
        "Mat_PartRubber": mat_iron,
        "Mat_PartRed": mat_hazard,
        "Mat_PartBlue": mat_pipe_blue,
        "Mat_RedTerminal": mat_hazard,
        "Mat_BlueTerminal": mat_pipe_blue,
    }

    bake_objs = []
    dynamic_objs = []
    control_manifest = []

    build_mainframe_architecture(
        mat_iron, mat_hull, mat_ceramic, mat_steel, mat_copper, mat_hazard,
        mat_compute_led, bake_objs, dynamic_objs,
    )

    build_dual_screen_wall(
        mat_iron, mat_hull, mat_ceramic, mat_steel,
        mat_main_screen, mat_detail_screen, mat_status_led, mat_compute_led,
        bake_objs, dynamic_objs,
    )

    build_research_desk_and_controls(
        mat_iron, mat_hull, mat_ceramic, mat_steel, mat_copper, mat_hazard, mat_glass,
        mat_status_led, mat_compute_led,
        bake_objs, dynamic_objs, control_manifest,
    )

    build_cooling_system_and_sight_glass(
        mat_iron, mat_steel, mat_copper, mat_pipe_blue, mat_coolant, mat_glass,
        bake_objs, dynamic_objs,
    )

    build_automation_conveyor_port(mat_steel, mat_hull, mat_remap, bake_objs)

    # Power Grid Terminal Block on lower front-left pedestal leg (Blender (-1.02, -1.08, 0.30) -> Unity (+1.02, 0.30, +1.08))
    tb_baked, tb_dyn = append_common_part(
        "terminal_power_block.blend",
        "PowerBlock",
        location=(-1.02, -1.08, 0.30),
        rotation_euler=(0.0, 0.0, 0.0),
        scale=(0.82, 0.82, 0.82),
        material_remap=mat_remap,
        fallback_mat=mat_iron,
        distort=0.05,
        seed=719,
        pin_plane="back",
        unbaked_mat_names={"Mat_RedTerminal", "Mat_BlueTerminal"},
    )
    bake_objs.extend(tb_baked)
    dynamic_objs.extend(tb_dyn)

    bake_atlas_maps(bake_objs, source_bake_mats)

    manifest_path = os.path.join(OUT_DIR, "supercomputer_instruments.txt")
    write_controls_manifest(manifest_path, control_manifest)
    print(f"[Supercomputer] Wrote {len(control_manifest)} physical controls to {manifest_path}")

    blend_path = os.path.join(OUT_DIR, "supercomputer.blend")
    obj_path = os.path.join(OUT_DIR, "supercomputer.obj")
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
    print(f"[Supercomputer] Exported {obj_path} (parts={len(mesh_objs)}, total triangles={total_tris})")

    for lname, lloc, lrot, energy, lcol in [
        ("KeySun", (4.0, -5.0, 5.5), (math.radians(46), 0.0, math.radians(36)), 3.0, (1.0, 0.96, 0.90)),
        ("FillSun", (-4.5, -3.5, 3.6), (math.radians(52), 0.0, math.radians(-52)), 1.5, (0.76, 0.88, 1.0)),
        ("RimSun", (0.0, 5.5, 4.5), (math.radians(130), 0.0, 0.0), 1.4, (0.95, 0.90, 0.85)),
    ]:
        ldata = bpy.data.lights.new(lname, type='SUN')
        ldata.energy = energy
        ldata.color = lcol
        lobj = bpy.data.objects.new(lname, ldata)
        bpy.context.collection.objects.link(lobj)
        lobj.location = Vector(lloc)
        lobj.rotation_euler = Euler(lrot, 'XYZ')

    render_preview((3.2, -3.5, 2.25), (0.05, -0.10, 1.15), os.path.join(OUT_DIR, "preview_hero.png"))
    render_preview((0.0, -3.15, 1.55), (0.0, -0.60, 1.32), os.path.join(OUT_DIR, "preview_operator.png"))
    render_preview((-3.0, 3.5, 2.15), (-0.15, 0.45, 1.08), os.path.join(OUT_DIR, "preview_rear.png"))
    print("[Supercomputer] Rendered preview_hero.png, preview_operator.png, preview_rear.png")


if __name__ == "__main__":
    build_supercomputer()
