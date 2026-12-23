"""
Blender 5.x headless generator for Industrial Raft's Player Ejection Seat (IR_Placeable_EjectionSeat).
Makeshift Raft scrapyard-salvage aesthetic ("凑合一下差不多能用"):
  - Weathered timber plank cribbing & bolted rusted iron corner straps (2x2 deck, base Y >= 0.14m for deck cables)
  - Salvaged cast-iron slew gear turntable + cobbled worm-drive motor + welded gusset plates
  - Twin welded steel trunnion stanchions with strapped high-voltage capacitor cans & counterweight scrap block
  - EXTRA-LONG 5.8m twin-girder electromagnetic acceleration rail (Blender Y: +1.05 to -4.75) with
    underslung lattice truss bracing, 12 pairs of rough hand-wound copper coils, ceramic insulators,
    8 sequential EM glow strips, and twin salvaged hydraulic elevation rams
  - Makeshift bolted angle-iron & wood-plank launch sled (runtime hosts cloned vanilla Placeable_Sofa!)
  - Timber-and-angle-iron makeshift control pedestal with riveted scrap-metal CRT monitor housing
    and 9 weathered industrial metal switches/buttons (screen Quad is mounted cleanly in Unity)

Coordinate convention (ObjMeshLoader.cs):
  Blender (bx, by, bz) -> Unity (-bx, bz, -by)
  Forward muzzle (+Z in Unity) = Blender -Y!
  Right (+X in Unity) = Blender -X!
"""

import math
import os
import random
import sys
import time
import bpy
import bmesh
from mathutils import Vector, Matrix

SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
MODELS_ROOT = os.path.dirname(SCRIPT_DIR)
if MODELS_ROOT not in sys.path:
    sys.path.insert(0, MODELS_ROOT)

from common_parts.parts_lib import (
    clear_scene,
    add_box,
    add_cyl as _lib_add_cyl,
    add_bolt,
    apply_stylized_distortion,
    append_common_part,
    render_part_preview,
)

OUT_BLEND = os.path.join(SCRIPT_DIR, "ejection_seat.blend")
OUT_OBJ = os.path.join(SCRIPT_DIR, "ejection_seat.obj")
OUT_AO = os.path.join(SCRIPT_DIR, "ejection_seat_ao.png")
OUT_HERO = os.path.join(SCRIPT_DIR, "preview_hero.png")
OUT_REAR = os.path.join(SCRIPT_DIR, "preview_rear.png")

BAKE_RES = 1024

# Pivot anchors in Blender coordinates:
#   YawPivot:      (0, 0, 0.42)  -> Unity (0, 0.42, 0)
#   PitchPivot:    (0, 0, 0.96)  -> Unity (0, 0.96, 0)
#   CarriagePivot: (0, 0.45, 1.09) -> Unity (0, 1.09, -0.45)  [launches 4.35m toward -Y / Unity +Z]
#   Terminal base: (-1.12, -0.92, 0.0) -> Unity (+1.12, 0.0, +0.92)
YAW_PIVOT = Vector((0.0, 0.0, 0.42))
PITCH_PIVOT = Vector((0.0, 0.0, 0.96))
TERM_POS = Vector((-1.12, -0.92, 0.0))


def add_cyl(bm, center, radius, depth, segs=16):
    return _lib_add_cyl(bm, center, radius, radius, depth, segs=segs)


def add_cyl_along_x(bm, center, radius, depth, segs=16):
    return _lib_add_cyl(bm, center, radius, radius, depth, segs=segs, rot_euler=(0.0, math.pi * 0.5, 0.0))


def add_cyl_along_y(bm, center, radius, depth, segs=16):
    return _lib_add_cyl(bm, center, radius, radius, depth, segs=segs, rot_euler=(math.pi * 0.5, 0.0, 0.0))


def add_beveled_box(bm, center, size, bevel=0.008):
    res = bmesh.ops.create_cube(bm, size=1.0)
    verts = res["verts"]
    mat = Matrix.Translation(Vector(center)) @ Matrix.Diagonal((size[0], size[1], size[2], 1.0))
    bmesh.ops.transform(bm, matrix=mat, verts=verts)
    if bevel > 0.0:
        vset = set(verts)
        edges = [e for e in bm.edges if e.verts[0] in vset and e.verts[1] in vset]
        if edges:
            bmesh.ops.bevel(bm, geom=edges, offset=bevel, segments=2, affect='EDGES', clamp_overlap=True)
    return verts


def add_angled_strut(bm, p0, p1, width=0.055, thick=0.055):
    v0 = Vector(p0)
    v1 = Vector(p1)
    diff = v1 - v0
    length = diff.length
    if length < 1e-4:
        return
    mid = (v0 + v1) * 0.5
    rot = diff.normalized().to_track_quat('Z', 'Y').to_matrix().to_4x4()
    res = bmesh.ops.create_cube(bm, size=1.0)
    mat = Matrix.Translation(mid) @ rot @ Matrix.Diagonal((width, thick, length, 1.0))
    bmesh.ops.transform(bm, matrix=mat, verts=res["verts"])


def make_mat(name, base_color, metallic=0.2, roughness=0.65, emission=None, emission_strength=1.0):
    mat = bpy.data.materials.new(name=name)
    mat.use_nodes = True
    bsdf = next((n for n in mat.node_tree.nodes if n.type == "BSDF_PRINCIPLED"), None)
    if bsdf:
        bsdf.inputs["Base Color"].default_value = (*base_color, 1.0)
        bsdf.inputs["Metallic"].default_value = metallic
        bsdf.inputs["Roughness"].default_value = roughness
        if emission is not None:
            if "Emission Color" in bsdf.inputs:
                bsdf.inputs["Emission Color"].default_value = (*emission, 1.0)
            if "Emission Strength" in bsdf.inputs:
                bsdf.inputs["Emission Strength"].default_value = emission_strength
    return mat


def create_mesh_obj(name, bm, mat, bucket_list, distort=0.0, seed=101):
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    if mat is not None:
        obj.data.materials.append(mat)
    if distort > 0.0:
        apply_stylized_distortion([obj], distort=min(0.6, distort * 32.0), seed=seed, pin_plane="bottom", roll_deg=0.0)
    bucket_list.append(obj)
    return obj


def build_materials():
    m = {}
    # Salvaged makeshift Raft palette (wood planks + rusted scrap + cast iron + oxidized copper + muted brass)
    m["wood"] = make_mat("Mat_WoodPlank", (0.42, 0.27, 0.14), metallic=0.0, roughness=0.82)
    m["wood_mov"] = make_mat("Mat_WoodPlank_Mov", (0.40, 0.25, 0.13), metallic=0.0, roughness=0.82)
    m["iron"] = make_mat("Mat_CastIron", (0.17, 0.17, 0.18), metallic=0.72, roughness=0.62)
    m["iron_mov"] = make_mat("Mat_CastIron_Mov", (0.17, 0.17, 0.18), metallic=0.72, roughness=0.62)
    m["steel"] = make_mat("Mat_WeatheredSteel", (0.34, 0.35, 0.36), metallic=0.78, roughness=0.52)
    m["steel_mov"] = make_mat("Mat_WeatheredSteel_Mov", (0.34, 0.35, 0.36), metallic=0.78, roughness=0.52)
    m["rust"] = make_mat("Mat_RustScrap", (0.42, 0.20, 0.11), metallic=0.48, roughness=0.78)
    m["rust_mov"] = make_mat("Mat_RustScrap_Mov", (0.42, 0.20, 0.11), metallic=0.48, roughness=0.78)
    m["console"] = make_mat("Mat_DarkConsole", (0.15, 0.16, 0.15), metallic=0.42, roughness=0.64)
    m["hazard"] = make_mat("Mat_HazardYellow", (0.68, 0.48, 0.12), metallic=0.14, roughness=0.68)
    m["hazard_mov"] = make_mat("Mat_HazardYellow_Mov", (0.68, 0.48, 0.12), metallic=0.14, roughness=0.68)
    m["copper"] = make_mat("Mat_CopperCoil", (0.72, 0.38, 0.17), metallic=0.86, roughness=0.40)
    m["copper_mov"] = make_mat("Mat_CopperCoil_Mov", (0.72, 0.38, 0.17), metallic=0.86, roughness=0.40)
    m["brass"] = make_mat("Mat_AgedBrass", (0.66, 0.50, 0.20), metallic=0.82, roughness=0.44)
    m["ceramic_mov"] = make_mat("Mat_Ceramic_Mov", (0.78, 0.74, 0.66), metallic=0.04, roughness=0.42)
    m["piston_mov"] = make_mat("Mat_PistonSteel_Mov", (0.68, 0.70, 0.72), metallic=0.90, roughness=0.26)

    # Weathered metal switches/buttons (muted industrial, NOT bright plastic!)
    m["btn_red"] = make_mat("Mat_BtnRed", (0.58, 0.14, 0.11), metallic=0.35, roughness=0.55)
    m["btn_brass"] = make_mat("Mat_BtnAmber", (0.64, 0.46, 0.16), metallic=0.72, roughness=0.44)
    m["btn_steel"] = make_mat("Mat_BtnCyan", (0.24, 0.38, 0.42), metallic=0.65, roughness=0.48)
    m["status_led"] = make_mat("Mat_StatusLed", (0.20, 0.85, 0.38), metallic=0.10, roughness=0.25, emission=(0.20, 0.85, 0.38), emission_strength=2.2)
    m["charge_bar"] = make_mat("Mat_ChargeBar", (0.24, 0.86, 0.96), metallic=0.10, roughness=0.20, emission=(0.18, 0.75, 0.90), emission_strength=2.4)
    m["rail_glow"] = make_mat("Mat_RailGlow", (0.24, 0.84, 0.98), metallic=0.10, roughness=0.20, emission=(0.18, 0.72, 0.92), emission_strength=2.6)
    m["term_red"] = make_mat("Mat_RedTerminal", (0.76, 0.16, 0.14), metallic=0.35, roughness=0.48)
    m["term_blue"] = make_mat("Mat_BlueTerminal", (0.16, 0.42, 0.78), metallic=0.35, roughness=0.48)
    m["sofa_placeholder"] = make_mat("Mat_SofaPlaceholder", (0.52, 0.24, 0.18), metallic=0.0, roughness=0.88)
    return m


def build_static_base_and_terminal(mats, bake_objs, dyn_objs):
    rng = random.Random(4207)

    # 1. Salvaged Timber Plank Cribbing Base (2x2 footprint ~2.56m, raised above deck for cable clearance)
    bm = bmesh.new()
    # 7 rough parallel heavy timber sleepers laid across the deck
    for i in range(7):
        py = -1.10 + i * 0.365
        jitter_x = rng.uniform(-0.025, 0.025)
        jitter_w = rng.uniform(-0.04, 0.04)
        add_beveled_box(bm, (jitter_x, py, 0.185), (2.48 + jitter_w, 0.28, 0.095), bevel=0.012)
    # 4 heavy cross-beams bolted over the sleepers
    for sx in (-1.04, -0.58, 0.58, 1.04):
        add_beveled_box(bm, (sx, 0.0, 0.245), (0.18, 2.44, 0.085), bevel=0.010)
    create_mesh_obj("Base_WoodCribbing", bm, mats["wood"], bake_objs, distort=0.014, seed=11)

    # 2. Bolted Rusted Iron Corner Straps, Anchor Cleats & Gusset Plates
    bm = bmesh.new()
    for sx in (-1.0, 1.0):
        for sy in (-1.0, 1.0):
            # L-shaped rusted corner iron brackets
            add_beveled_box(bm, (sx * 1.18, sy * 1.04, 0.23), (0.16, 0.42, 0.15), bevel=0.008)
            add_beveled_box(bm, (sx * 1.04, sy * 1.18, 0.23), (0.42, 0.16, 0.15), bevel=0.008)
            # Deck anchor bolts
            add_cyl(bm, (sx * 1.18, sy * 1.18, 0.315), 0.032, 0.04, segs=6)
    # Salvaged scrap steel plates bolted around the slew ring base
    for ang_deg in (30, 115, 210, 305):
        ang = math.radians(ang_deg)
        res = bmesh.ops.create_cube(bm, size=1.0)
        m = Matrix.Translation((math.cos(ang) * 0.86, math.sin(ang) * 0.86, 0.295)) @ Matrix.Rotation(ang, 4, 'Z') @ Matrix.Diagonal((0.32, 0.24, 0.035, 1.0))
        bmesh.ops.transform(bm, matrix=m, verts=res["verts"])
    create_mesh_obj("Base_RustStraps", bm, mats["rust"], bake_objs, distort=0.010, seed=23)

    # 3. Heavy Salvaged Cast-Iron Turntable Drum + Cobbled Worm-Drive Yaw Motor
    bm = bmesh.new()
    add_cyl(bm, (0.0, 0.0, 0.33), 0.82, 0.17, segs=24)
    # 4 welded radial buttresses tying drum to timber cribbing
    for ang_deg in (45, 135, 225, 315):
        ang = math.radians(ang_deg)
        res = bmesh.ops.create_cube(bm, size=1.0)
        m = Matrix.Translation((math.cos(ang) * 0.90, math.sin(ang) * 0.90, 0.33)) @ Matrix.Rotation(ang, 4, 'Z') @ Matrix.Diagonal((0.46, 0.10, 0.14, 1.0))
        bmesh.ops.transform(bm, matrix=m, verts=res["verts"])
    # Salvaged yaw drive motor bolted awkwardly onto the side
    add_cyl_along_x(bm, (0.94, 0.22, 0.36), 0.125, 0.34, segs=14)
    add_beveled_box(bm, (0.76, 0.22, 0.36), (0.14, 0.20, 0.20), bevel=0.01)
    # Hand-crank emergency backup wheel on motor rear
    add_cyl_along_x(bm, (1.14, 0.22, 0.36), 0.11, 0.025, segs=12)
    create_mesh_obj("Base_TurntableHousing", bm, mats["iron"], bake_objs, distort=0.008, seed=31)

    # 4. Exposed Steel Slew Ring Gear Teeth (28 coarse salvaged teeth)
    bm = bmesh.new()
    add_cyl(bm, (0.0, 0.0, 0.39), 0.73, 0.075, segs=28)
    for i in range(28):
        ang = (2.0 * math.pi * i) / 28.0
        tx = math.cos(ang) * 0.76
        ty = math.sin(ang) * 0.76
        res = bmesh.ops.create_cube(bm, size=1.0)
        m = Matrix.Translation((tx, ty, 0.39)) @ Matrix.Rotation(ang, 4, 'Z') @ Matrix.Diagonal((0.065, 0.048, 0.07, 1.0))
        bmesh.ops.transform(bm, matrix=m, verts=res["verts"])
    create_mesh_obj("Base_SlewGear", bm, mats["steel"], bake_objs)

    # 5. Rear Waterproof Dual-Pole Power Terminal Block
    mat_remap = {
        "Mat_CastIron": mats["iron"],
        "Mat_WeatheredSteel": mats["steel"],
        "Mat_DarkConsole": mats["console"],
        "Mat_Copper": mats["copper"],
        "Mat_Brass": mats["brass"],
        "Mat_RedTerminal": mats["term_red"],
        "Mat_BlueTerminal": mats["term_blue"],
    }
    tb_baked, tb_dyn = append_common_part(
        "terminal_power_block.blend",
        "PowerBlock",
        location=(0.0, 1.24, 0.26),
        rotation_euler=(0.0, 0.0, math.pi),
        scale=(1.05, 1.0, 1.05),
        material_remap=mat_remap,
        fallback_mat=mats["iron"],
        distort=0.08,
        seed=613,
        pin_plane="back",
        unbaked_mat_names={"Mat_RedTerminal", "Mat_BlueTerminal"},
    )
    bake_objs.extend(tb_baked)
    dyn_objs.extend(tb_dyn)

    # -------------------------------------------------------------------------
    # Attached Makeshift Timber & Salvaged Steel Launch Terminal (Blender X=-1.12, Y=-0.92)
    # -------------------------------------------------------------------------
    tx, ty = TERM_POS.x, TERM_POS.y

    # Timber pedestal legs + cross-slats (cobbled Raft workbench look!)
    bm = bmesh.new()
    for sx in (-0.17, 0.17):
        for sy in (-0.12, 0.12):
            add_beveled_box(bm, (tx + sx, ty + sy, 0.56), (0.075, 0.075, 0.78), bevel=0.008)
    # Wooden shelf & tabletop supporting the keypad & CRT monitor
    add_beveled_box(bm, (tx, ty - 0.05, 0.94), (0.64, 0.46, 0.055), bevel=0.010)
    add_beveled_box(bm, (tx, ty, 0.48), (0.44, 0.30, 0.045), bevel=0.008)
    # Diagonal wooden brace
    add_angled_strut(bm, (tx - 0.17, ty + 0.10, 0.22), (tx + 0.17, ty + 0.10, 0.86), 0.045, 0.035)
    create_mesh_obj("Terminal_WoodStand", bm, mats["wood"], bake_objs, distort=0.012, seed=41)

    # Salvaged riveted sheet-metal CRT monitor casing & sun-hood (behind Y = ty - 0.02)
    bm = bmesh.new()
    # Main CRT box behind screen plane (front face of box at ty - 0.02)
    add_beveled_box(bm, (tx, ty + 0.11, 1.21), (0.58, 0.26, 0.44), bevel=0.016)
    # Riveted side & top sun-hood visor sticking out to ty - 0.10
    for sx in (-0.285, 0.285):
        add_beveled_box(bm, (tx + sx, ty - 0.04, 1.21), (0.032, 0.14, 0.42), bevel=0.005)
    add_beveled_box(bm, (tx, ty - 0.04, 1.425), (0.60, 0.16, 0.032), bevel=0.006)
    # Sloped rusted metal switch-deck box sitting on the wood table (top surface z = 0.995)
    add_beveled_box(bm, (tx, ty - 0.14, 0.982), (0.58, 0.24, 0.036), bevel=0.006)
    create_mesh_obj("Terminal_MetalCasing", bm, mats["console"], bake_objs, distort=0.006, seed=47)

    # Rusted scrap patches, iron L-brackets & conduit pipe from terminal to base
    bm = bmesh.new()
    add_angled_strut(bm, (tx + 0.16, ty + 0.10, 0.26), (-0.52, -0.45, 0.26), 0.065, 0.055)
    # Corner reinforcement brackets on CRT box
    for sx in (-0.28, 0.28):
        add_beveled_box(bm, (tx + sx, ty + 0.16, 1.02), (0.05, 0.14, 0.08), bevel=0.005)
        add_beveled_box(bm, (tx + sx, ty - 0.14, 0.96), (0.05, 0.18, 0.05), bevel=0.005)
    # Salvaged rusted warning strip on front edge of switch desk
    add_beveled_box(bm, (tx, ty - 0.265, 0.965), (0.56, 0.025, 0.045), bevel=0.004)
    create_mesh_obj("Terminal_RustBrackets", bm, mats["rust"], bake_objs, distort=0.008, seed=53)

    # Thick copper conduit cable snaking from terminal down to the base
    bm = bmesh.new()
    add_cyl(bm, (tx + 0.24, ty + 0.14, 0.68), 0.022, 0.72, segs=10)
    add_angled_strut(bm, (tx + 0.24, ty + 0.14, 0.34), (-0.58, -0.52, 0.34), 0.042, 0.042)
    create_mesh_obj("Terminal_CopperConduit", bm, mats["copper"], bake_objs)

    # Physical 3D Industrial Toggle/Push Switches on the Switch Deck (z top ~1.035)
    # Layout (viewed by player standing at Unity +Z facing -Z: Left = Blender -X, Right = Blender +X):
    #   Far-left: Power toggle lever/mushroom cap (red cast metal)
    #   4 columns across X: Pitch (col0), Yaw (col1), Speed (col2), Timer (col3)
    #   Back row (y = ty - 0.09): '+' brass cap
    #   Front row (y = ty - 0.20): '-' steel-blue cap
    btn_specs = [
        ("Terminal_Btn_Power",     tx - 0.23, ty - 0.145, 1.022, (0.064, 0.105, 0.044), mats["btn_red"]),
        ("Terminal_Btn_PitchUp",   tx - 0.11, ty - 0.090, 1.018, (0.068, 0.064, 0.036), mats["btn_brass"]),
        ("Terminal_Btn_PitchDown", tx - 0.11, ty - 0.200, 1.018, (0.068, 0.064, 0.036), mats["btn_steel"]),
        ("Terminal_Btn_YawRight",  tx - 0.01, ty - 0.090, 1.018, (0.068, 0.064, 0.036), mats["btn_brass"]),
        ("Terminal_Btn_YawLeft",   tx - 0.01, ty - 0.200, 1.018, (0.068, 0.064, 0.036), mats["btn_steel"]),
        ("Terminal_Btn_SpeedUp",   tx + 0.09, ty - 0.090, 1.018, (0.068, 0.064, 0.036), mats["btn_brass"]),
        ("Terminal_Btn_SpeedDown", tx + 0.09, ty - 0.200, 1.018, (0.068, 0.064, 0.036), mats["btn_steel"]),
        ("Terminal_Btn_TimerUp",   tx + 0.19, ty - 0.090, 1.018, (0.068, 0.064, 0.036), mats["btn_brass"]),
        ("Terminal_Btn_TimerDown", tx + 0.19, ty - 0.200, 1.018, (0.068, 0.064, 0.036), mats["btn_steel"]),
    ]
    for bname, bx, by, bz, bsz, bmat in btn_specs:
        bm = bmesh.new()
        # Base bezel collar + raised switch cap
        add_beveled_box(bm, (bx, by, bz - 0.012), (bsz[0] + 0.012, bsz[1] + 0.012, 0.016), bevel=0.003)
        add_beveled_box(bm, (bx, by, bz + 0.004), bsz, bevel=0.006)
        create_mesh_obj(bname, bm, bmat, dyn_objs)

    # Caged Industrial Status Beacon Light on top of CRT box
    bm = bmesh.new()
    add_cyl(bm, (tx, ty + 0.08, 1.48), 0.042, 0.075, segs=12)
    create_mesh_obj("Terminal_StatusLed", bm, mats["status_led"], dyn_objs)


def build_yaw_turret(mats, bake_objs, dyn_objs):
    # 1. Rotating Cast-Iron Turntable Deck + Twin Welded Trunnion Stanchions + Rear Counterweight
    bm = bmesh.new()
    add_cyl(bm, (0.0, 0.0, 0.45), 0.68, 0.085, segs=22)
    # Heavy welded side trunnion stanchions holding PitchPivot at z = 0.96
    for sx in (-1.0, 1.0):
        add_beveled_box(bm, (sx * 0.57, 0.0, 0.72), (0.14, 0.44, 0.56), bevel=0.012)
        # Trunnion axle journal boss
        add_cyl_along_x(bm, (sx * 0.62, 0.0, 0.96), 0.13, 0.16, segs=14)
        # Angled steel gusset brace down to turntable
        add_angled_strut(bm, (sx * 0.57, 0.20, 0.88), (sx * 0.57, 0.56, 0.48), 0.09, 0.08)
        add_angled_strut(bm, (sx * 0.57, -0.20, 0.88), (sx * 0.57, -0.52, 0.48), 0.09, 0.08)
    # Crossbar linking stanchions under rail
    add_beveled_box(bm, (0.0, 0.24, 0.56), (1.06, 0.14, 0.16), bevel=0.01)
    # Heavy salvaged scrap-iron counterweight block at rear (+Y) to balance the 5.8m rail!
    add_beveled_box(bm, (0.0, 0.68, 0.60), (0.86, 0.34, 0.30), bevel=0.016)
    create_mesh_obj("Yaw_TrunnionFrame", bm, mats["iron_mov"], bake_objs, distort=0.008, seed=61)

    # 2. Salvaged Rusted Sheet-Metal Patches & Wooden Counterweight Crate
    bm = bmesh.new()
    for sx in (-1.0, 1.0):
        add_beveled_box(bm, (sx * 0.65, 0.0, 0.72), (0.03, 0.34, 0.40), bevel=0.005)
    add_beveled_box(bm, (0.0, 0.86, 0.60), (0.74, 0.04, 0.22), bevel=0.006)
    create_mesh_obj("Yaw_RustPlates", bm, mats["rust_mov"], bake_objs, distort=0.010, seed=67)

    # 3. Twin Strapped Pulse Capacitor Cans + Copper Busbars
    bm_st = bmesh.new()
    bm_cu = bmesh.new()
    for sx in (-1.0, 1.0):
        for dy in (-0.16, 0.18):
            add_cyl(bm_st, (sx * 0.76, dy, 0.65), 0.095, 0.36, segs=12)
            # Copper top lug + busbar jumper
            add_cyl(bm_cu, (sx * 0.76, dy, 0.85), 0.032, 0.06, segs=10)
        # Busbar bridging front & back capacitor
        add_beveled_box(bm_cu, (sx * 0.76, 0.01, 0.87), (0.04, 0.40, 0.03), bevel=0.004)
    create_mesh_obj("Yaw_CapacitorCans", bm_st, mats["steel_mov"], bake_objs)
    create_mesh_obj("Yaw_CopperBusbars", bm_cu, mats["copper_mov"], bake_objs)

    # 4. 4-Segment Vertical Charge Bar LEDs on rear of right stanchion
    for idx in range(4):
        bm = bmesh.new()
        lz = 0.56 + idx * 0.095
        add_box(bm, (0.58, 0.24, lz), (0.09, 0.03, 0.065))
        create_mesh_obj(f"Yaw_ChargeBar_{idx}", bm, mats["charge_bar"], dyn_objs)


def build_em_rail(mats, bake_objs, dyn_objs):
    """
    EXTRA-LONG 5.8-meter makeshift twin-girder electromagnetic rail!
    Blender Y from +1.05 (rear breech) to -4.75 (front muzzle) -> Unity Z from -1.05 to +4.75!
    Pivots around PITCH_PIVOT = (0, 0, 0.96).
    """
    pz = PITCH_PIVOT.z  # 0.96
    y_breech = 1.05
    y_muzzle = -4.75
    rail_len = y_breech - y_muzzle  # 5.80m!
    y_mid = (y_breech + y_muzzle) * 0.5  # -1.85

    # 1. Main Salvaged Steel Twin I-Beam Girders + Underslung Lattice Truss
    bm = bmesh.new()
    for sx in (-1.0, 1.0):
        # Upper & lower I-beam flanges + web
        add_beveled_box(bm, (sx * 0.46, y_mid, pz + 0.075), (0.14, rail_len, 0.035), bevel=0.005)
        add_beveled_box(bm, (sx * 0.46, y_mid, pz - 0.075), (0.14, rail_len, 0.035), bevel=0.005)
        add_beveled_box(bm, (sx * 0.46, y_mid, pz),         (0.055, rail_len, 0.13), bevel=0.004)

    # Heavy cross-ties every ~0.52m along the 5.8m rail
    tie_ys = [0.95, 0.42, -0.10, -0.62, -1.14, -1.66, -2.18, -2.70, -3.22, -3.74, -4.26, -4.68]
    for ry in tie_ys:
        add_beveled_box(bm, (0.0, ry, pz - 0.055), (0.90, 0.11, 0.07), bevel=0.007)

    # Central linear stator spine along full 5.8m
    add_beveled_box(bm, (0.0, y_mid, pz + 0.015), (0.24, rail_len - 0.16, 0.075), bevel=0.008)

    # Underslung Triangular Lattice Truss Girder (gives long 5.8m rail huge industrial silhouette!)
    truss_z = pz - 0.34
    # Lower spine chord from y = +0.55 to y = -4.20
    add_beveled_box(bm, (0.0, -1.825, truss_z), (0.16, 4.75, 0.075), bevel=0.008)
    # Diagonal & vertical truss struts connecting side rails down to lower chord
    truss_nodes = [0.55, -0.05, -0.65, -1.25, -1.85, -2.45, -3.05, -3.65, -4.20]
    for i, ny in enumerate(truss_nodes):
        for sx in (-1.0, 1.0):
            add_angled_strut(bm, (sx * 0.46, ny, pz - 0.08), (0.0, ny, truss_z), 0.045, 0.045)
            if i + 1 < len(truss_nodes):
                ny2 = truss_nodes[i + 1]
                add_angled_strut(bm, (sx * 0.46, ny, pz - 0.08), (0.0, ny2, truss_z), 0.038, 0.038)

    # Rear breech bumper block & front muzzle arrestor frame
    add_beveled_box(bm, (0.0, y_breech + 0.04, pz + 0.08), (1.06, 0.12, 0.28), bevel=0.012)
    for sx in (-1.0, 1.0):
        add_beveled_box(bm, (sx * 0.46, y_muzzle - 0.04, pz + 0.11), (0.16, 0.12, 0.30), bevel=0.010)
    add_beveled_box(bm, (0.0, y_muzzle - 0.05, pz - 0.04), (1.04, 0.10, 0.10), bevel=0.008)

    # Twin hydraulic cylinder barrels tucked under the rail
    for sx in (-1.0, 1.0):
        add_cyl(bm, (sx * 0.36, -0.35, pz - 0.24), 0.058, 0.42, segs=12)
    create_mesh_obj("Rail_SteelFrame", bm, mats["steel_mov"], bake_objs, distort=0.009, seed=71)

    # 2. Bright Steel Hydraulic Piston Rods
    bm = bmesh.new()
    for sx in (-1.0, 1.0):
        add_cyl(bm, (sx * 0.36, -0.35, pz - 0.48), 0.034, 0.34, segs=10)
    create_mesh_obj("Rail_HydraulicPistons", bm, mats["piston_mov"], bake_objs)

    # 3. Salvaged Rusted Scrap Side Guard Plates & Splice Brackets (makeshift welded feel!)
    bm = bmesh.new()
    splice_ys = [0.65, -0.45, -1.55, -2.65, -3.75, -4.45]
    for i, sy in enumerate(splice_ys):
        for sx in (-1.0, 1.0):
            h_jit = 0.14 + (i % 2) * 0.03
            add_beveled_box(bm, (sx * 0.545, sy, pz + 0.01), (0.032, 0.46, h_jit), bevel=0.005)
    create_mesh_obj("Rail_RustSplices", bm, mats["rust_mov"], bake_objs, distort=0.010, seed=79)

    # 4. Weathered Hazard Caution Plates at Muzzle & Breech
    bm = bmesh.new()
    for sx in (-1.0, 1.0):
        add_beveled_box(bm, (sx * 0.555, y_muzzle + 0.26, pz + 0.02), (0.028, 0.44, 0.13), bevel=0.004)
    add_beveled_box(bm, (0.0, y_breech + 0.105, pz + 0.14), (0.94, 0.025, 0.11), bevel=0.004)
    create_mesh_obj("Rail_HazardTrim", bm, mats["hazard_mov"], bake_objs, distort=0.006, seed=83)

    # 5. 12 Pairs of Rough Hand-Wound Copper EM Acceleration Coils + Ceramic Insulators + Side Copper Busbars!
    bm_cu = bmesh.new()
    bm_cer = bmesh.new()
    coil_ys = [0.68, 0.22, -0.24, -0.70, -1.16, -1.62, -2.08, -2.54, -3.00, -3.46, -3.92, -4.38]
    for cy in coil_ys:
        for sx in (-1.0, 1.0):
            # Thick wound copper solenoid collar around each I-beam
            add_beveled_box(bm_cu, (sx * 0.46, cy, pz + 0.005), (0.19, 0.17, 0.22), bevel=0.014)
            # Ceramic standoff insulators
            add_cyl(bm_cer, (sx * 0.575, cy, pz + 0.055), 0.024, 0.045, segs=8)
            add_cyl(bm_cer, (sx * 0.575, cy, pz - 0.045), 0.024, 0.045, segs=8)
        # Central stator coil winding
        add_beveled_box(bm_cu, (0.0, cy, pz + 0.022), (0.30, 0.14, 0.095), bevel=0.008)
    # Continuous twin heavy copper feed cables running along the outer rails
    for sx in (-1.0, 1.0):
        add_cyl_along_y(bm_cu, (sx * 0.59, y_mid, pz + 0.055), 0.018, rail_len - 0.55, segs=8)
        add_cyl_along_y(bm_cu, (sx * 0.59, y_mid, pz - 0.045), 0.018, rail_len - 0.55, segs=8)
    create_mesh_obj("Rail_CopperCoils", bm_cu, mats["copper_mov"], bake_objs, distort=0.006, seed=89)
    create_mesh_obj("Rail_CeramicInsulators", bm_cer, mats["ceramic_mov"], bake_objs)

    # 6. 8 Sequential Glowing EM Accelerator Strip Pairs along inner rail (ripple 0->7 during countdown & launch!)
    seg_ys = [0.45, -0.18, -0.81, -1.44, -2.07, -2.70, -3.33, -3.96]
    for idx, sy in enumerate(seg_ys):
        bm = bmesh.new()
        for sx in (-1.0, 1.0):
            add_box(bm, (sx * 0.365, sy, pz + 0.04), (0.024, 0.48, 0.048))
        add_box(bm, (0.0, sy, pz + 0.062), (0.11, 0.46, 0.016))
        create_mesh_obj(f"Rail_EmGlow_{idx}", bm, mats["rail_glow"], dyn_objs)


def build_seat_carriage(mats, bake_objs, dyn_objs):
    # Resting position at rear breech of 5.8m rail: y = +0.45 (Unity z = -0.45), z = 1.09
    cy = 0.45
    cz = PITCH_PIVOT.z + 0.13  # 1.09

    # 1. Makeshift Timber Plank Deck nailed onto Steel Sled Frame
    bm = bmesh.new()
    for i in range(4):
        py = cy - 0.30 + i * 0.20
        add_beveled_box(bm, (0.0, py, cz + 0.022), (0.94, 0.175, 0.042), bevel=0.008)
    create_mesh_obj("Carriage_WoodDeck", bm, mats["wood_mov"], bake_objs, distort=0.010, seed=97)

    # 2. Welded Cast-Iron Rail Bogie Clamps + Rear Scrap Rollbar Frame
    bm = bmesh.new()
    # Underlying steel frame rails
    for sx in (-1.0, 1.0):
        add_beveled_box(bm, (sx * 0.44, cy, cz - 0.02), (0.09, 0.88, 0.055), bevel=0.006)
        for dy in (-0.32, 0.32):
            add_beveled_box(bm, (sx * 0.46, cy + dy, cz - 0.08), (0.18, 0.18, 0.11), bevel=0.008)
        # Corner sofa tie-down iron straps
        for dy in (-0.38, 0.38):
            add_beveled_box(bm, (sx * 0.44, cy + dy, cz + 0.075), (0.06, 0.075, 0.085), bevel=0.005)
    # Salvaged rollbar pipes behind the sofa
    for sx in (-0.40, 0.40):
        add_cyl(bm, (sx, cy + 0.43, cz + 0.44), 0.028, 0.84, segs=10)
    add_cyl_along_x(bm, (0.0, cy + 0.43, cz + 0.85), 0.028, 0.82, segs=10)
    add_angled_strut(bm, (-0.38, cy + 0.43, cz + 0.12), (0.38, cy + 0.43, cz + 0.82), 0.036, 0.036)
    add_angled_strut(bm, (0.38, cy + 0.43, cz + 0.12), (-0.38, cy + 0.43, cz + 0.82), 0.036, 0.036)
    create_mesh_obj("Carriage_Sled", bm, mats["iron_mov"], bake_objs, distort=0.008, seed=103)

    # 3. Weathered Hazard Plate on Rollbar
    bm = bmesh.new()
    add_beveled_box(bm, (0.0, cy + 0.46, cz + 0.76), (0.74, 0.022, 0.13), bevel=0.004)
    create_mesh_obj("Carriage_HazardShield", bm, mats["hazard_mov"], bake_objs)

    # 4. Placeholder Vanilla Sofa Silhouette (Hidden at runtime when real Placeable_Sofa clones cleanly!)
    bm = bmesh.new()
    add_beveled_box(bm, (0.0, cy - 0.02, cz + 0.25), (0.74, 0.68, 0.22), bevel=0.04)
    add_beveled_box(bm, (0.0, cy + 0.26, cz + 0.57), (0.76, 0.20, 0.52), bevel=0.045)
    for sx in (-1.0, 1.0):
        add_beveled_box(bm, (sx * 0.38, cy + 0.02, cz + 0.39), (0.16, 0.72, 0.36), bevel=0.035)
    add_beveled_box(bm, (0.0, cy, cz + 0.10), (0.82, 0.74, 0.09), bevel=0.012)
    create_mesh_obj("Placeholder_Sofa", bm, mats["sofa_placeholder"], dyn_objs)


def bake_contact_ao(ao_objs, bake_mats):
    t0 = time.time()
    print(f"[EjectionSeat] Packing {len(ao_objs)} structural parts into {BAKE_RES}x{BAKE_RES} Contact AO atlas...")

    for o in ao_objs:
        uvs = o.data.uv_layers
        atlas_uv = uvs.get("AtlasUV")
        if atlas_uv is None:
            atlas_uv = uvs.new(name="AtlasUV")
        uvs.active = atlas_uv
        atlas_uv.active_render = True

    bpy.ops.object.select_all(action='DESELECT')
    for o in ao_objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = ao_objs[0]

    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(
        angle_limit=math.radians(66.0),
        island_margin=0.0,
        area_weight=0.0,
        correct_aspect=True,
        scale_to_bounds=False,
    )
    bpy.ops.uv.pack_islands(margin=0.008, rotate=True)
    bpy.ops.object.mode_set(mode='OBJECT')

    scene = bpy.context.scene
    scene.render.engine = 'CYCLES'
    scene.cycles.device = 'CPU'
    scene.cycles.samples = 32
    scene.cycles.use_denoising = False

    ao_img = bpy.data.images.new("EjectionSeatAO", width=BAKE_RES, height=BAKE_RES, alpha=False)
    ao_img.colorspace_settings.name = 'Non-Color'
    for mat in bake_mats:
        if not mat.use_nodes:
            mat.use_nodes = True
        nt = mat.node_tree
        tex_node = nt.nodes.new("ShaderNodeTexImage")
        tex_node.image = ao_img
        nt.nodes.active = tex_node

    bpy.ops.object.select_all(action='DESELECT')
    for o in ao_objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = ao_objs[0]

    bpy.ops.object.bake(type='AO', margin=6, use_clear=True)
    ao_img.filepath_raw = OUT_AO
    ao_img.file_format = 'PNG'
    ao_img.save()
    print(f"[EjectionSeat] Contact AO bake finished in {time.time() - t0:.2f}s -> {OUT_AO}")


def main():
    clear_scene()
    mats = build_materials()

    bake_objs = []
    dyn_objs = []

    build_static_base_and_terminal(mats, bake_objs, dyn_objs)
    build_yaw_turret(mats, bake_objs, dyn_objs)
    build_em_rail(mats, bake_objs, dyn_objs)
    build_seat_carriage(mats, bake_objs, dyn_objs)

    # Save blend file
    bpy.ops.wm.save_as_mainfile(filepath=OUT_BLEND)

    # Bake Contact AO for structural meshes
    bake_contact_ao(bake_objs, list(mats.values()))

    # Export OBJ with UVs preserved
    all_export = bake_objs + dyn_objs
    bpy.ops.object.select_all(action='DESELECT')
    for o in all_export:
        o.select_set(True)
    bpy.ops.wm.obj_export(
        filepath=OUT_OBJ,
        export_selected_objects=True,
        export_uv=True,
        export_normals=True,
        export_materials=True,
        export_triangulated_mesh=True,
        forward_axis='NEGATIVE_Z',
        up_axis='Y',
    )

    # Render hero & rear verification previews (pulled back to frame full 5.8m rail!)
    render_part_preview(
        cam_loc=(-5.2, -6.2, 3.6),
        target_loc=(0.0, -1.6, 1.0),
        out_path=OUT_HERO,
        res=(960, 720),
    )
    render_part_preview(
        cam_loc=(5.0, 3.8, 3.2),
        target_loc=(0.0, -1.2, 1.0),
        out_path=OUT_REAR,
        res=(960, 720),
    )

    print(f"[EjectionSeat] Generation complete: {len(all_export)} parts -> {OUT_OBJ}")


if __name__ == "__main__":
    main()
