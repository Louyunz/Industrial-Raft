"""
Blender 5.x headless procedural generator for Industrial Raft's Drone Trading Station
(IR_Placeable_DroneTradingStation, 29048, 2x2 even footprint: 3.00m x 3.00m).

Coordinate Convention (ObjMeshLoader.cs with VisualRoot.localRotation = Quaternion.identity):
  Blender (bx, by, bz) -> Unity (-bx, bz, -by)
  Unity   (ux, uy, uz) -> Blender (-ux, -uz, uy)
  - Operator Front (+Z Unity)  = Blender -Y
  - Machine Rear   (-Z Unity)  = Blender +Y
  - Left Inlet     (-X Unity)  = Blender +X (Trashcube conveyor input)
  - Right Outlet   (+X Unity)  = Blender -X (Reward cargo conveyor output)
  - Up             (+Y Unity)  = Blender +Z

1-to-1 Alignment Contract with C# Prefab & Node:
  - Footprint envelope: Unity X/Z in [-1.50, +1.50], base legs grounded at Y = 0.00,
    center under-deck cable clearance Y >= 0.16m.
  - AutoPort_CubeIn  : Unity (-1.50, 0.65, 0.00) -> common_parts/conveyor_portal.blend at Blender (+1.14, 0, 0)
  - AutoPort_CargoOut: Unity (+1.50, 0.65, 0.00) -> common_parts/conveyor_portal.blend at Blender (-1.14, 0, 0), rotZ=pi
  - Power Terminal   : Red (+0.88, 0.34, +1.18) / Blue (+1.10, 0.34, +1.18)
                       -> common_parts/terminal_power_block.blend at Blender (-0.99, -1.105, 0.30), scale=(0.74, 1, 1)
  - Trade MFD Screen : Screen_TradeMfd at Unity (0.00, 1.56, +1.10), size 1.12m x 0.90m (320x256, clean UV0, no AO)
  - Status LED       : Status_Led at Unity (+0.54, 1.98, +1.10)
  - Physical Buttons : OfferPrev (-0.14, 1.01, +1.21), OfferNext (+0.14, 1.01, +1.21), PowerToggle (+0.46, 1.01, +1.21)
  - Currency Bay     : Unity (-0.92, 0.90, +1.10)
  - Output Bay       : Unity (+0.92, 0.90, +1.10) + Output_CargoCrate (dynamic)
  - Main Beacon      : common_parts/beacon_warning_light.blend atop rear-left mast at Blender (+1.14, +1.18, 2.24)
  - Quadcopter Drone : Independent dynamic parts (Drone_Hull, Drone_Frame, Drone_HazardTrim, Drone_NavLed,
                       Drone_CargoHook, Drone_CargoBox, Drone_Rotor_FL/FR/RL/RR) parked flush on helipad (bz = 0.58)
                       at Unity (0.00, 0.58, -0.28) = Blender (0.00, +0.28, 0.58).
"""

import bpy
import bmesh
import math
import os
import sys
import time
from mathutils import Vector, Matrix, Euler

SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
MODELS_ROOT = os.path.dirname(SCRIPT_DIR)
COMMON_PARTS_DIR = os.path.join(MODELS_ROOT, "common_parts")
if MODELS_ROOT not in sys.path:
    sys.path.insert(0, MODELS_ROOT)
if COMMON_PARTS_DIR not in sys.path:
    sys.path.insert(0, COMMON_PARTS_DIR)

from common_parts.parts_lib import (
    clear_scene,
    srgb_rgba,
    add_box,
    add_cyl,
    add_bolt,
    add_hollow_ring_z,
    create_part_mesh,
    append_common_part,
    render_part_preview,
)

OUT_BLEND = os.path.join(SCRIPT_DIR, "drone_trading_station.blend")
OUT_OBJ = os.path.join(SCRIPT_DIR, "drone_trading_station.obj")
OUT_AO = os.path.join(SCRIPT_DIR, "drone_trading_station_ao.png")
OUT_HERO = os.path.join(SCRIPT_DIR, "preview_hero.png")
OUT_REAR = os.path.join(SCRIPT_DIR, "preview_rear.png")

BAKE_RES = 1024
CONVEYOR_SURFACE_Z = 0.65
CONVEYOR_INNER_W = 0.64

PAD_TOP_Z = 0.58
PAD_CENTER_Y = 0.28  # Unity Z = -0.28


def add_pipe(bm, p0, p1, radius, segs=12):
    v0, v1 = Vector(p0), Vector(p1)
    diff = v1 - v0
    length = diff.length
    if length < 1e-4:
        return
    mid = (v0 + v1) * 0.5
    quat = Vector((0.0, 0.0, 1.0)).rotation_difference(diff.normalized())
    mat = Matrix.Translation(mid) @ quat.to_matrix().to_4x4()
    bmesh.ops.create_cone(
        bm, cap_ends=True, cap_tris=False, segments=segs,
        radius1=radius, radius2=radius, depth=length, matrix=mat,
    )


def add_beveled_box(bm, center, size, bevel=0.006, rot_euler=(0.0, 0.0, 0.0)):
    res = bmesh.ops.create_cube(bm, size=1.0)
    verts = res["verts"]
    mat = (
        Matrix.Translation(Vector(center))
        @ Euler(rot_euler, 'XYZ').to_matrix().to_4x4()
        @ Matrix.Diagonal((size[0], size[1], size[2], 1.0))
    )
    bmesh.ops.transform(bm, matrix=mat, verts=verts)
    if bevel > 0.0:
        vset = set(verts)
        edges = [e for e in bm.edges if e.verts[0] in vset and e.verts[1] in vset]
        if edges:
            bmesh.ops.bevel(bm, geom=edges, offset=bevel, segments=2, affect='EDGES', clamp_overlap=True)
    return verts


def make_mat(name, color_srgb, metallic=0.25, roughness=0.52, emission=None, emission_strength=0.0):
    mat = bpy.data.materials.get(name)
    if mat is None:
        mat = bpy.data.materials.new(name=name)
    mat.use_nodes = True
    nt = mat.node_tree
    bsdf = next((n for n in nt.nodes if n.type == 'BSDF_PRINCIPLED'), None)
    if bsdf:
        bsdf.inputs["Base Color"].default_value = srgb_rgba(color_srgb)
        bsdf.inputs["Metallic"].default_value = metallic
        bsdf.inputs["Roughness"].default_value = roughness
        if emission is not None:
            if "Emission Color" in bsdf.inputs:
                bsdf.inputs["Emission Color"].default_value = srgb_rgba(emission)
            if "Emission Strength" in bsdf.inputs:
                bsdf.inputs["Emission Strength"].default_value = emission_strength
    return mat


def build_materials():
    return {
        # Structural baked-AO materials
        "cast_iron": make_mat("Mat_CastIron", (0.18, 0.20, 0.23), metallic=0.74, roughness=0.50),
        "steel": make_mat("Mat_WeatheredSteel", (0.54, 0.58, 0.62), metallic=0.82, roughness=0.38),
        "deck_plate": make_mat("Mat_DeckPlate", (0.25, 0.28, 0.32), metallic=0.58, roughness=0.48),
        "hull_blue": make_mat("Mat_ConsoleHull", (0.18, 0.33, 0.42), metallic=0.28, roughness=0.46),
        "wood": make_mat("Mat_WoodPlank", (0.46, 0.31, 0.19), metallic=0.02, roughness=0.78),
        "hazard": make_mat("Mat_HazardYellow", (0.88, 0.64, 0.12), metallic=0.14, roughness=0.44),
        "brass": make_mat("Mat_Brass", (0.76, 0.58, 0.22), metallic=0.84, roughness=0.36),
        "rubber": make_mat("Mat_Rubber", (0.10, 0.11, 0.12), metallic=0.04, roughness=0.82),
        "red_post": make_mat("Mat_RedTerminal", (0.84, 0.18, 0.15), metallic=0.35, roughness=0.38),
        "blue_post": make_mat("Mat_BlueTerminal", (0.16, 0.44, 0.88), metallic=0.35, roughness=0.38),
        # Dynamic / non-AO materials
        "screen": make_mat("Mat_TradeScreen", (0.04, 0.09, 0.12), metallic=0.04, roughness=0.22,
                           emission=(0.08, 0.28, 0.36), emission_strength=1.1),
        "status_led": make_mat("Mat_StatusLed", (0.14, 0.96, 0.62), metallic=0.08, roughness=0.18,
                               emission=(0.14, 0.96, 0.62), emission_strength=3.6),
        "beacon_led": make_mat("Mat_BeaconLed", (1.00, 0.58, 0.10), metallic=0.08, roughness=0.18,
                               emission=(1.00, 0.58, 0.10), emission_strength=4.0),
        "btn_nav": make_mat("Mat_BtnNav", (0.92, 0.70, 0.14), metallic=0.18, roughness=0.36),
        "btn_power": make_mat("Mat_BtnPower", (0.16, 0.84, 0.46), metallic=0.18, roughness=0.36),
        "cargo_crate": make_mat("Mat_CargoCrate", (0.64, 0.45, 0.24), metallic=0.08, roughness=0.68),
        # Independent drone materials (kept out of station AO so airborne drone stays crisp)
        "drone_hull": make_mat("Mat_DroneHull", (0.80, 0.84, 0.87), metallic=0.24, roughness=0.38),
        "drone_frame": make_mat("Mat_DroneFrame", (0.16, 0.19, 0.22), metallic=0.72, roughness=0.44),
        "drone_hazard": make_mat("Mat_DroneHazard", (0.92, 0.64, 0.10), metallic=0.16, roughness=0.40),
        "drone_rotor": make_mat("Mat_DroneRotor", (0.12, 0.14, 0.16), metallic=0.62, roughness=0.34),
        "drone_nav_led": make_mat("Mat_DroneNavLed", (0.16, 0.88, 1.00), metallic=0.08, roughness=0.18,
                                  emission=(0.16, 0.88, 1.00), emission_strength=3.2),
    }


def add_obj(name, bm, mat, bucket, smooth=False, bevel_width=0.0):
    obj = create_part_mesh(name, bm, mat, smooth=smooth, bevel_width=bevel_width)
    bucket.append(obj)
    return obj


def build_chassis_and_helipad(mats, bake_objs, dyn_objs):
    """2x2 heavy riveted steel frame, drift-wood non-slip deck, helipad 'H' and corner guide rails."""
    # 1. Cast-iron corner legs (grounded at Z = 0.00), under-deck I-beams (Z >= 0.16 for deck cables),
    #    and side support aprons (top Z = 0.28 matching conveyor_portal.blend footplates)
    bm_iron = bmesh.new()
    for sx in (-1.0, 1.0):
        for sy in (-1.0, 1.0):
            lx = sx * 1.22
            ly = sy * 1.22
            # Wide footpad flush at Z = 0
            add_beveled_box(bm_iron, (lx, ly, 0.035), (0.34, 0.34, 0.070), bevel=0.006)
            for bx in (-0.11, 0.11):
                for by in (-0.11, 0.11):
                    add_bolt(bm_iron, (lx + bx, ly + by, 0.075), radius=0.015, height=0.012)
            # Heavy corner leg column up to pad underside
            add_beveled_box(bm_iron, (lx, ly, 0.31), (0.22, 0.22, 0.48), bevel=0.006)

    # Perimeter lower tie beams (bottom at Z = 0.16 -> 16cm cable corridor!)
    add_beveled_box(bm_iron, (0.0, 1.22, 0.22), (2.44, 0.12, 0.12), bevel=0.005)
    add_beveled_box(bm_iron, (0.0, -1.22, 0.22), (2.44, 0.12, 0.12), bevel=0.005)
    for sx in (-1.0, 1.0):
        add_beveled_box(bm_iron, (sx * 1.22, 0.0, 0.22), (0.12, 2.44, 0.12), bevel=0.005)
        # Side conveyor portal support apron (Z: 0.16 .. 0.28, X: 1.12 .. 1.46)
        add_beveled_box(bm_iron, (sx * 1.28, 0.0, 0.22), (0.34, 0.88, 0.12), bevel=0.005)

    # Pad perimeter heavy rim girder (Z: 0.38 .. 0.56)
    add_beveled_box(bm_iron, (0.0, 1.32, 0.47), (2.74, 0.08, 0.18), bevel=0.005)
    add_beveled_box(bm_iron, (0.0, -0.74, 0.47), (2.74, 0.08, 0.18), bevel=0.005)
    for sx in (-1.0, 1.0):
        add_beveled_box(bm_iron, (sx * 1.33, 0.29, 0.47), (0.08, 2.12, 0.18), bevel=0.005)
        # Underside gusset ribs
        for gy in (-0.42, 0.28, 0.98):
            add_beveled_box(bm_iron, (sx * 1.26, gy, 0.33), (0.14, 0.05, 0.12), bevel=0.004)

    # Corner L-shaped guide rails around helipad corners (height 0.58..0.82, clear of center & portals)
    rail_corners = [
        (+1.26, +1.26, -1.0, -1.0),
        (-1.26, +1.26, +1.0, -1.0),
        (+1.26, -0.66, -1.0, +1.0),
        (-1.26, -0.66, +1.0, +1.0),
    ]
    for cx, cy, dx, dy in rail_corners:
        # Corner post
        add_cyl(bm_iron, (cx, cy, 0.70), 0.032, 0.032, 0.24, segs=12)
        # Two short horizontal guide bars per corner
        add_pipe(bm_iron, (cx, cy, 0.76), (cx + dx * 0.34, cy, 0.76), 0.020, segs=10)
        add_pipe(bm_iron, (cx, cy, 0.76), (cx, cy + dy * 0.30, 0.76), 0.020, segs=10)
        add_cyl(bm_iron, (cx + dx * 0.34, cy, 0.67), 0.022, 0.022, 0.18, segs=10)
        add_cyl(bm_iron, (cx, cy + dy * 0.30, 0.67), 0.022, 0.022, 0.18, segs=10)
        # Mini corner guide beacon socket & protective guard ring
        add_cyl(bm_iron, (cx, cy, 0.835), 0.042, 0.038, 0.030, segs=14)
        add_hollow_ring_z(bm_iron, (cx, cy, 0.895), 0.042, 0.036, 0.010, segs=14)

    add_obj("Station_IronFrame", bm_iron, mats["cast_iron"], bake_objs)

    # 2. Main steel landing pad deck slab (top at Z = 0.58)
    bm_deck = bmesh.new()
    add_beveled_box(bm_deck, (0.0, 0.29, 0.49), (2.58, 1.98, 0.18), bevel=0.008)
    # Recessed octagonal touch-down plate at pad center (0, +0.28, 0.58)
    add_cyl(bm_deck, (0.0, PAD_CENTER_Y, 0.576), 0.88, 0.86, 0.014, segs=8)
    # Anti-slip tread bars across landing zone
    for k in range(-3, 4):
        if k == 0:
            continue
        add_box(bm_deck, (k * 0.26, PAD_CENTER_Y, 0.583), (0.022, 1.24, 0.006))
    add_obj("Station_LandingDeck", bm_deck, mats["deck_plate"], bake_objs)

    # 3. Raft-style weathered driftwood anti-slip catwalk planks along front & rear pad edges
    bm_wood = bmesh.new()
    for i in range(7):
        px = -1.08 + i * 0.36
        # Rear maintenance catwalk planks
        add_beveled_box(bm_wood, (px, 1.15, 0.586), (0.33, 0.22, 0.022), bevel=0.003)
        # Front walkway planks behind console
        add_beveled_box(bm_wood, (px, -0.58, 0.586), (0.33, 0.20, 0.022), bevel=0.003)
    # Lower storage cross-planks inside frame (Z = 0.29)
    for i in range(5):
        py = -0.40 + i * 0.32
        add_beveled_box(bm_wood, (0.0, py, 0.295), (2.10, 0.26, 0.028), bevel=0.004)
    add_obj("Station_WoodPlanks", bm_wood, mats["wood"], bake_objs)

    # 4. Yellow/black hazard perimeter border & Helipad "H" marking
    bm_haz = bmesh.new()
    # Perimeter hazard edging strips along pad rim
    add_beveled_box(bm_haz, (0.0, 1.32, 0.575), (2.54, 0.075, 0.024), bevel=0.003)
    add_beveled_box(bm_haz, (0.0, -0.74, 0.575), (2.54, 0.075, 0.024), bevel=0.003)
    for sx in (-1.0, 1.0):
        add_beveled_box(bm_haz, (sx * 1.33, 0.29, 0.575), (0.075, 1.98, 0.024), bevel=0.003)
    # Helipad "H" marking centered at (0.0, PAD_CENTER_Y, 0.586)
    add_beveled_box(bm_haz, (-0.36, PAD_CENTER_Y, 0.586), (0.11, 0.92, 0.012), bevel=0.002)
    add_beveled_box(bm_haz, (+0.36, PAD_CENTER_Y, 0.586), (0.11, 0.92, 0.012), bevel=0.002)
    add_beveled_box(bm_haz, (0.00, PAD_CENTER_Y, 0.586), (0.72, 0.11, 0.012), bevel=0.002)
    # Outer corner chevron markers around landing pad
    for sx in (-1.0, 1.0):
        for sy in (-1.0, 1.0):
            add_box(bm_haz, (sx * 0.72, PAD_CENTER_Y + sy * 0.56, 0.585), (0.20, 0.055, 0.010))
            add_box(bm_haz, (sx * 0.79, PAD_CENTER_Y + sy * 0.49, 0.585), (0.055, 0.20, 0.010))
    add_obj("Station_HazardMarks", bm_haz, mats["hazard"], bake_objs)

    # 5. Four corner pad guide beacon lenses (dynamic glowing amber lenses)
    bm_plen = bmesh.new()
    for cx, cy, _, _ in rail_corners:
        add_cyl(bm_plen, (cx, cy, 0.885), 0.028, 0.024, 0.070, segs=14)
    add_obj("PadBeacon_Lenses", bm_plen, mats["beacon_led"], dyn_objs, smooth=True)


def build_antenna_and_main_beacon(mats, bake_objs, dyn_objs):
    """Rear-left radio telemetry lattice mast + dish + reused common_parts/beacon_warning_light.blend."""
    mx, my = 1.14, 1.18  # Unity (-1.14, Z, -1.18)

    bm_mast = bmesh.new()
    # Heavy bolted mast base flange on pad deck
    add_cyl(bm_mast, (mx, my, 0.61), 0.13, 0.12, 0.06, segs=16)
    # 3-leg triangular lattice tower from Z = 0.62 to Z = 2.24
    r_bot, r_top = 0.085, 0.048
    leg_pts_bot, leg_pts_top = [], []
    for k in range(3):
        ang = math.radians(30.0 + k * 120.0)
        p0 = (mx + math.cos(ang) * r_bot, my + math.sin(ang) * r_bot, 0.62)
        p1 = (mx + math.cos(ang) * r_top, my + math.sin(ang) * r_top, 2.24)
        leg_pts_bot.append(p0)
        leg_pts_top.append(p1)
        add_pipe(bm_mast, p0, p1, 0.015, segs=10)
    # Horizontal & diagonal lattice bracing rungs
    levels = 5
    for lv in range(levels):
        t0 = lv / levels
        t1 = (lv + 1) / levels
        for k in range(3):
            nk = (k + 1) % 3
            a0 = Vector(leg_pts_bot[k]).lerp(Vector(leg_pts_top[k]), t0)
            b0 = Vector(leg_pts_bot[nk]).lerp(Vector(leg_pts_top[nk]), t0)
            b1 = Vector(leg_pts_bot[nk]).lerp(Vector(leg_pts_top[nk]), t1)
            add_pipe(bm_mast, a0, b0, 0.009, segs=8)
            add_pipe(bm_mast, a0, b1, 0.008, segs=8)
    # Top beacon mounting plate at Z = 2.24
    add_cyl(bm_mast, (mx, my, 2.24), 0.092, 0.092, 0.024, segs=16)
    # Side dipole crossarm
    add_pipe(bm_mast, (mx - 0.24, my, 1.96), (mx + 0.24, my, 1.96), 0.010, segs=8)
    add_pipe(bm_mast, (mx - 0.22, my, 1.78), (mx - 0.22, my, 2.14), 0.008, segs=8)
    add_pipe(bm_mast, (mx + 0.22, my, 1.78), (mx + 0.22, my, 2.14), 0.008, segs=8)
    add_obj("Antenna_LatticeMast", bm_mast, mats["cast_iron"], bake_objs)

    # Compact telemetry microwave dish mounted at Z = 1.62 pointing upward-outward
    bm_dish = bmesh.new()
    dish_pos = (mx - 0.14, my - 0.06, 1.62)
    dish_rot = (math.radians(-42.0), math.radians(18.0), math.radians(24.0))
    add_cyl(bm_dish, dish_pos, 0.16, 0.05, 0.065, segs=20, rot_euler=dish_rot)
    add_cyl(bm_dish, (mx - 0.18, my - 0.14, 1.70), 0.018, 0.014, 0.14, segs=10, rot_euler=dish_rot)
    add_obj("Antenna_TelemetryDish", bm_dish, mats["steel"], bake_objs, smooth=True)

    # Reuse common_parts/beacon_warning_light.blend atop mast at Z = 2.25
    beacon_remap = {
        "Mat_PartIron": mats["cast_iron"],
        "Mat_StatusLed": mats["beacon_led"],
    }
    b_bake, b_dyn = append_common_part(
        "beacon_warning_light.blend",
        "MainBeacon",
        location=(mx, my, 2.25),
        rotation_euler=(0.0, 0.0, 0.0),
        scale=(1.0, 1.0, 1.0),
        material_remap=beacon_remap,
        fallback_mat=mats["cast_iron"],
        unbaked_mat_names={"Mat_StatusLed"},
    )
    bake_objs.extend(b_bake)
    dyn_objs.extend(b_dyn)


def build_conveyor_portals_and_power(mats, bake_objs, dyn_objs):
    """
    Mandatory reuse of common_parts/conveyor_portal.blend (left -X inlet & right +X outlet)
    and common_parts/terminal_power_block.blend (front-right power junction box).
    """
    portal_remap = {
        "Mat_PartSteel": mats["steel"],
        "Mat_PartIron": mats["cast_iron"],
        "Mat_PartRubber": mats["rubber"],
    }

    # 1. Left -X Trashcube Inlet Portal (Unity X = -1.50 -> Blender X = +1.50; bolts flush within 1.500m)
    in_parts = append_common_part(
        "conveyor_portal.blend",
        "AutoPort_CubeIn",
        location=(1.127, 0.0, 0.0),
        rotation_euler=(0.0, 0.0, 0.0),
        material_remap=portal_remap,
        fallback_mat=mats["steel"],
    )
    bake_objs.extend(in_parts)

    # 2. Right +X Cargo Outlet Portal (Unity X = +1.50 -> Blender X = -1.50; rotated 180 deg around Z)
    out_parts = append_common_part(
        "conveyor_portal.blend",
        "AutoPort_CargoOut",
        location=(-1.127, 0.0, 0.0),
        rotation_euler=(0.0, 0.0, math.pi),
        material_remap=portal_remap,
        fallback_mat=mats["steel"],
    )
    bake_objs.extend(out_parts)

    # Stainless steel transfer rollers inside both portals (top flush at exact Z = 0.650m)
    bm_rol = bmesh.new()
    for sx in (-1.0, 1.0):
        for dx in (1.20, 1.31, 1.42):
            add_cyl(
                bm_rol, (sx * dx, 0.0, CONVEYOR_SURFACE_Z - 0.032),
                0.032, 0.032, CONVEYOR_INNER_W - 0.03,
                segs=16, rot_euler=(math.pi * 0.5, 0.0, 0.0),
            )
    add_obj("Portals_TransferRollers", bm_rol, mats["steel"], bake_objs, smooth=True)

    # Internal armored transfer chutes linking portals to front CurrencyBay (+X) and OutputBay (-X)
    bm_chute = bmesh.new()
    # Left intake transfer housing (+X: 0.92..1.14, Y: -0.92..0.28)
    add_beveled_box(bm_chute, (1.02, -0.34, 0.72), (0.34, 1.12, 0.32), bevel=0.008)
    # Right output transfer housing (-X: -1.14..-0.92, Y: -0.92..0.28)
    add_beveled_box(bm_chute, (-1.02, -0.34, 0.72), (0.34, 1.12, 0.32), bevel=0.008)
    add_obj("Portals_InternalChutes", bm_chute, mats["hull_blue"], bake_objs)

    # 3. Power Junction Box reusing common_parts/terminal_power_block.blend
    #    Red post at Unity (+0.88, 0.34, +1.18) -> Blender (-0.88, -1.18, 0.34)
    #    Blue post at Unity (+1.10, 0.34, +1.18) -> Blender (-1.10, -1.18, 0.34)
    power_remap = {
        "Mat_PartIron": mats["cast_iron"],
        "Mat_PartBrass": mats["brass"],
        "Mat_RedTerminal": mats["red_post"],
        "Mat_BlueTerminal": mats["blue_post"],
    }
    pwr_parts = append_common_part(
        "terminal_power_block.blend",
        "PowerJunction",
        location=(-0.99, -1.105, 0.30),
        rotation_euler=(0.0, 0.0, 0.0),
        scale=(0.74, 1.0, 1.0),
        material_remap=power_remap,
        fallback_mat=mats["cast_iron"],
    )
    bake_objs.extend(pwr_parts)


def build_console_screen_and_bays(mats, bake_objs, dyn_objs):
    """
    Front waterproof sloped operator console:
      - Trade MFD Screen Quad (1.12m x 0.90m, center Unity (0, 1.56, 1.10) = Blender (0, -1.10, 1.56))
      - Physical buttons aligned to OfferPrev (-0.14), OfferNext (+0.14), PowerToggle (+0.46)
      - Left CurrencyBay (Trashcube hopper) & Right OutputBay (Cargo pickup rollers + dynamic Output_CargoCrate)
    """
    # 1. Main waterproof console cabinet (Blender X in [-1.20, +1.20], Y in [-1.18, -0.74], Z in [0.16, 0.96])
    bm_hull = bmesh.new()
    add_beveled_box(bm_hull, (0.0, -0.96, 0.56), (2.40, 0.44, 0.78), bevel=0.012)
    # Recessed lower front inspection doors
    for dx in (-0.36, 0.36):
        add_beveled_box(bm_hull, (dx, -1.185, 0.52), (0.60, 0.028, 0.46), bevel=0.005)
    # Sloped waterproof keyboard / button apron jutting slightly forward under screen (Z = 0.92..1.00)
    add_beveled_box(bm_hull, (-0.14, -1.18, 0.96), (1.16, 0.24, 0.085), bevel=0.008,
                    rot_euler=(math.radians(-14.0), 0.0, 0.0))
    # Rear waterproof electronics housing behind the 320x256 display (Y: -1.07 .. -0.84, Z: 1.04 .. 2.08)
    add_beveled_box(bm_hull, (0.0, -0.955, 1.56), (1.28, 0.23, 1.04), bevel=0.014)
    # Top angled rain-hood visor over screen (does NOT occlude front raycast at Y = -1.10)
    add_beveled_box(bm_hull, (0.0, -1.14, 2.09), (1.30, 0.22, 0.036), bevel=0.005,
                    rot_euler=(math.radians(10.0), 0.0, 0.0))
    # Left & right rain-shield side cheeks framing the screen
    for sx in (-1.0, 1.0):
        add_beveled_box(bm_hull, (sx * 0.635, -1.12, 1.56), (0.036, 0.14, 1.02), bevel=0.004)
    add_obj("Console_WaterproofHull", bm_hull, mats["hull_blue"], bake_objs)

    # 2. Cast-iron screen surround frame, diagonal rear struts, and recessed bay walls
    bm_iron = bmesh.new()
    # 4-sided frame tightly surrounding 1.12m x 0.90m screen aperture (inner clear: X=+-0.56, Z=1.11..2.01)
    # Kept behind Y = -1.095 so Screen_TradeMfd at Y = -1.10 sits cleanly proud with zero z-fighting
    add_beveled_box(bm_iron, (0.0, -1.08, 2.035), (1.24, 0.055, 0.055), bevel=0.005)
    add_beveled_box(bm_iron, (0.0, -1.08, 1.085), (1.24, 0.055, 0.055), bevel=0.005)
    add_beveled_box(bm_iron, (-0.59, -1.08, 1.56), (0.06, 0.055, 0.92), bevel=0.005)
    add_beveled_box(bm_iron, (+0.59, -1.08, 1.56), (0.06, 0.055, 0.92), bevel=0.005)

    # Heavy tubular side support struts anchoring monitor housing down to deck
    for sx in (-1.0, 1.0):
        add_pipe(bm_iron, (sx * 0.56, -0.86, 1.88), (sx * 0.62, -0.68, 0.58), 0.026, segs=12)
        add_pipe(bm_iron, (sx * 0.56, -0.86, 1.18), (sx * 0.60, -0.86, 0.94), 0.024, segs=12)

    # Status LED protective bezel ring at Unity (+0.54, 1.98, 1.10) -> Blender (-0.54, -1.10, 1.98)
    add_cyl(bm_iron, (-0.54, -1.085, 1.98), 0.046, 0.042, 0.036, segs=16, rot_euler=(math.pi * 0.5, 0.0, 0.0))

    # Button guard collars for OfferPrev (+0.14), OfferNext (-0.14), PowerToggle (-0.46)
    for bx in (0.14, -0.14, -0.46):
        add_beveled_box(bm_iron, (bx, -1.21, 0.995), (0.175, 0.145, 0.036), bevel=0.004,
                        rot_euler=(math.radians(-14.0), 0.0, 0.0))

    # Left-front CurrencyBay (Trashcube intake hopper) at Unity (-0.92, 0.90, 1.10) -> Blender (+0.92, -1.06, 0.90)
    cx_cur, cy_cur = 0.92, -1.04
    # Hopper bottom floor & 4 hollow walls forming a genuine open bin
    add_beveled_box(bm_iron, (cx_cur, cy_cur, 0.72), (0.50, 0.44, 0.045), bevel=0.004)
    add_beveled_box(bm_iron, (cx_cur, cy_cur - 0.21, 0.90), (0.52, 0.04, 0.34), bevel=0.004)
    add_beveled_box(bm_iron, (cx_cur, cy_cur + 0.21, 0.93), (0.52, 0.04, 0.40), bevel=0.004)
    add_beveled_box(bm_iron, (cx_cur - 0.24, cy_cur, 0.92), (0.04, 0.44, 0.38), bevel=0.004)
    add_beveled_box(bm_iron, (cx_cur + 0.24, cy_cur, 0.92), (0.04, 0.44, 0.38), bevel=0.004)

    # Right-front OutputBay (Cargo delivery bay) at Unity (+0.92, 0.90, 1.10) -> Blender (-0.92, -1.04, 0.90)
    cx_out, cy_out = -0.92, -1.04
    add_beveled_box(bm_iron, (cx_out, cy_out, 0.80), (0.52, 0.46, 0.05), bevel=0.005)
    # Low side & back retaining rails so delivered cargo crate is clearly visible
    add_beveled_box(bm_iron, (cx_out, cy_out + 0.21, 0.90), (0.52, 0.04, 0.16), bevel=0.004)
    add_beveled_box(bm_iron, (cx_out - 0.24, cy_out, 0.89), (0.04, 0.46, 0.14), bevel=0.004)
    add_beveled_box(bm_iron, (cx_out + 0.24, cy_out, 0.89), (0.04, 0.46, 0.14), bevel=0.004)
    add_obj("Console_IronFrame", bm_iron, mats["cast_iron"], bake_objs)

    # 3. Output bay stainless rollers & console stainless grab handles
    bm_steel = bmesh.new()
    for ry in (-1.18, -1.09, -1.00, -0.91):
        add_cyl(bm_steel, (cx_out, ry, 0.842), 0.022, 0.022, 0.42, segs=14, rot_euler=(0.0, math.pi * 0.5, 0.0))
    # Front protective handrail bar along console lower face
    add_pipe(bm_steel, (-0.64, -1.24, 0.82), (0.64, -1.24, 0.82), 0.016, segs=12)
    add_pipe(bm_steel, (-0.64, -1.24, 0.82), (-0.64, -1.16, 0.82), 0.016, segs=10)
    add_pipe(bm_steel, (0.64, -1.24, 0.82), (0.64, -1.16, 0.82), 0.016, segs=10)
    add_obj("Console_SteelTrim", bm_steel, mats["steel"], bake_objs, smooth=True)

    # 4. Hazard yellow trim on CurrencyBay lip & OutputBay front edge
    bm_haz = bmesh.new()
    add_beveled_box(bm_haz, (cx_cur, cy_cur - 0.21, 1.078), (0.54, 0.055, 0.028), bevel=0.003)
    add_beveled_box(bm_haz, (cx_out, cy_out - 0.23, 0.805), (0.54, 0.036, 0.055), bevel=0.003)
    add_obj("Console_HazardTrim", bm_haz, mats["hazard"], bake_objs)

    # 5. Clean-UV0 320x256 Trade MFD Screen Quad (UNBAKED - excluded from Contact AO!)
    #    Center: Blender (0.00, -1.10, 1.56) -> Unity (0.00, 1.56, +1.10)
    #    Size  : 1.12m (W) x 0.90m (H) (exact match to Zone_TradeScreen & 320x256 aspect)
    #    Facing: Blender -Y (Unity +Z toward player).
    #    UV mapping verified against DroneTradingControlNode.TryRaycastOffer:
    #      Viewer left  = Unity +X = Blender -X -> UV u = 0.0
    #      Viewer right = Unity -X = Blender +X -> UV u = 1.0
    #      Bottom = -Z -> UV v = 0.0, Top = +Z -> UV v = 1.0
    bm_scr = bmesh.new()
    sw, sh = 1.12, 0.90
    sy_plane = -1.102
    sz_center = 1.56
    quad_spec = [
        (Vector((-sw * 0.5, sy_plane, sz_center - sh * 0.5)), (0.0, 0.0)),  # viewer bottom-left
        (Vector((+sw * 0.5, sy_plane, sz_center - sh * 0.5)), (1.0, 0.0)),  # viewer bottom-right
        (Vector((+sw * 0.5, sy_plane, sz_center + sh * 0.5)), (1.0, 1.0)),  # viewer top-right
        (Vector((-sw * 0.5, sy_plane, sz_center + sh * 0.5)), (0.0, 1.0)),  # viewer top-left
    ]
    bverts = [bm_scr.verts.new(p) for p, _ in quad_spec]
    face = bm_scr.faces.new(bverts)
    uv_layer = bm_scr.loops.layers.uv.new("UVMap")
    for loop, (_, uv) in zip(face.loops, quad_spec):
        loop[uv_layer].uv = uv
    # Do NOT call recalc_face_normals blindly; verify normal points to -Y
    face.normal_update()
    if face.normal.y > 0.0:
        face.normal_flip()
    mesh_scr = bpy.data.meshes.new("Screen_TradeMfd_Mesh")
    bm_scr.to_mesh(mesh_scr)
    bm_scr.free()
    obj_scr = bpy.data.objects.new("Screen_TradeMfd", mesh_scr)
    bpy.context.collection.objects.link(obj_scr)
    obj_scr.data.materials.append(mats["screen"])
    dyn_objs.append(obj_scr)

    # 6. Status LED glowing lens (Unity (+0.54, 1.98, 1.10) -> Blender (-0.54, -1.105, 1.98))
    bm_led = bmesh.new()
    add_cyl(bm_led, (-0.54, -1.105, 1.98), 0.032, 0.026, 0.030, segs=16, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    add_obj("Status_Led", bm_led, mats["status_led"], dyn_objs, smooth=True)

    # 7. Tactile physical button caps (non-AO vivid industrial keycaps)
    bm_prev = bmesh.new()
    add_beveled_box(bm_prev, (0.14, -1.215, 1.022), (0.135, 0.105, 0.042), bevel=0.008,
                    rot_euler=(math.radians(-14.0), 0.0, 0.0))
    add_obj("Btn_OfferPrev", bm_prev, mats["btn_nav"], dyn_objs)

    bm_next = bmesh.new()
    add_beveled_box(bm_next, (-0.14, -1.215, 1.022), (0.135, 0.105, 0.042), bevel=0.008,
                    rot_euler=(math.radians(-14.0), 0.0, 0.0))
    add_obj("Btn_OfferNext", bm_next, mats["btn_nav"], dyn_objs)

    bm_pwr = bmesh.new()
    add_beveled_box(bm_pwr, (-0.46, -1.215, 1.024), (0.140, 0.105, 0.048), bevel=0.008,
                    rot_euler=(math.radians(-14.0), 0.0, 0.0))
    add_obj("Btn_PowerToggle", bm_pwr, mats["btn_power"], dyn_objs)

    # 8. Dynamic Output_CargoCrate sitting on OutputBay rollers (toggled by node.cargoCrateTransform)
    bm_crate = bmesh.new()
    crate_c = (cx_out, cy_out, 1.025)
    add_beveled_box(bm_crate, crate_c, (0.35, 0.34, 0.31), bevel=0.008)
    # Reinforcement wooden/steel slats around crate perimeter
    for sz in (-0.11, 0.11):
        add_beveled_box(bm_crate, (cx_out, cy_out, 1.025 + sz), (0.37, 0.36, 0.045), bevel=0.003)
    for sx in (-0.14, 0.14):
        add_beveled_box(bm_crate, (cx_out + sx, cy_out, 1.025), (0.045, 0.365, 0.325), bevel=0.003)
    add_obj("Output_CargoCrate", bm_crate, mats["cargo_crate"], dyn_objs)


def build_cargo_drone(mats, dyn_objs):
    """
    Heavy-lift Industrial Quadcopter Cargo Drone parked flush on helipad (Z = PAD_TOP_Z = 0.58)
    at Blender (0.0, PAD_CENTER_Y = +0.28, 0.58) -> Unity (0.0, 0.58, -0.28).

    All parts are independent dynamic objects (excluded from station AO so the airborne drone
    has zero dark pad-shadow baked onto its belly):
      - Drone_Hull       : armored central avionics fuselage + optical sensor nose
      - Drone_Frame      : X-frame arms, 4 protective propeller shroud rings, 4 motors, dual-skid landing gear
      - Drone_HazardTrim : high-visibility yellow/black industrial stripe accents
      - Drone_NavLed     : top status strobe & nose/tail nav lights
      - Drone_CargoHook  : underbelly 4-claw electromagnetic cargo grapple
      - Drone_CargoBox   : toggleable slung cargo crate (shown during return flight with cargo)
      - Drone_Rotor_FL / FR / RL / RR : 4 independent 3-blade rotor hubs for Unity Y-axis spin
    """
    dy = PAD_CENTER_Y  # +0.28
    z_pad = PAD_TOP_Z  # 0.58
    z_body = z_pad + 0.32  # 0.90 (ample belly clearance for slung cargo box)
    z_arm = z_body + 0.04  # 0.94
    z_rotor = z_arm + 0.055  # 0.995

    rotor_offsets = [
        ("Drone_Rotor_FL", +0.41, -0.41),  # Unity (-0.41, Z, +0.13)
        ("Drone_Rotor_FR", -0.41, -0.41),  # Unity (+0.41, Z, +0.13)
        ("Drone_Rotor_RL", +0.41, +0.41),  # Unity (-0.41, Z, -0.69)
        ("Drone_Rotor_RR", -0.41, +0.41),  # Unity (+0.41, Z, -0.69)
    ]

    # 1. Drone_Hull (rugged armored fuselage)
    bm_hull = bmesh.new()
    # Main octagonal/beveled fuselage shell
    add_beveled_box(bm_hull, (0.0, dy, z_body), (0.44, 0.54, 0.16), bevel=0.024)
    # Upper avionics dome / battery bay cover
    add_beveled_box(bm_hull, (0.0, dy + 0.02, z_body + 0.095), (0.32, 0.38, 0.065), bevel=0.015)
    # Forward dual-lens optical navigation sensor pod (facing -Y = Unity +Z)
    add_beveled_box(bm_hull, (0.0, dy - 0.275, z_body - 0.01), (0.22, 0.09, 0.095), bevel=0.012)
    # Rear cooling louver block
    add_beveled_box(bm_hull, (0.0, dy + 0.28, z_body), (0.26, 0.06, 0.10), bevel=0.008)
    add_obj("Drone_Hull", bm_hull, mats["drone_hull"], dyn_objs)

    # 2. Drone_Frame (X-arms, 4 protective propeller shroud rings, 4 brushless motors, dual-skid landing gear)
    bm_frame = bmesh.new()
    # Lower structural belly chassis plate
    add_beveled_box(bm_frame, (0.0, dy, z_body - 0.088), (0.38, 0.44, 0.032), bevel=0.006)
    # Twin forward optical sensor barrels
    for sx in (-0.055, 0.055):
        add_cyl(bm_frame, (sx, dy - 0.322, z_body - 0.01), 0.024, 0.022, 0.030, segs=14,
                rot_euler=(math.pi * 0.5, 0.0, 0.0))

    # Dual wide-stance tubular landing skids resting EXACTLY at z_pad = 0.580
    skid_r = 0.018
    skid_z = z_pad + skid_r
    for sx in (-0.28, 0.28):
        # Horizontal landing skid runner
        add_pipe(bm_frame, (sx, dy - 0.34, skid_z), (sx, dy + 0.34, skid_z), skid_r, segs=12)
        # Front & rear rubber skid end caps
        add_cyl(bm_frame, (sx, dy - 0.345, skid_z), 0.022, 0.018, 0.028, segs=12, rot_euler=(math.pi * 0.5, 0.0, 0.0))
        add_cyl(bm_frame, (sx, dy + 0.345, skid_z), 0.022, 0.018, 0.028, segs=12, rot_euler=(math.pi * 0.5, 0.0, 0.0))
        # Angled landing struts from skid up to belly frame
        add_pipe(bm_frame, (sx, dy - 0.20, skid_z), (sx * 0.55, dy - 0.15, z_body - 0.08), 0.016, segs=10)
        add_pipe(bm_frame, (sx, dy + 0.20, skid_z), (sx * 0.55, dy + 0.15, z_body - 0.08), 0.016, segs=10)

    # 4 diagonal boom arms, motor nacelles, and full 360-degree protective propeller guard rings
    for _, rx, ry_off in rotor_offsets:
        ry = dy + ry_off
        # Heavy tubular boom arm from fuselage to motor nacelle
        add_pipe(bm_frame, (rx * 0.30, dy + ry_off * 0.30, z_arm - 0.02), (rx, ry, z_arm), 0.024, segs=12)
        # Brushless motor housing cylinder & upper shaft
        add_cyl(bm_frame, (rx, ry, z_arm + 0.01), 0.056, 0.052, 0.072, segs=18)
        add_cyl(bm_frame, (rx, ry, z_arm + 0.055), 0.018, 0.016, 0.032, segs=12)
        # Protective propeller guard ring (inner R = 0.245, outer R = 0.275, height = 0.055)
        add_hollow_ring_z(bm_frame, (rx, ry, z_rotor - 0.005), 0.275, 0.248, 0.056, segs=28)
        # 3 radial guard struts linking motor base to shroud ring
        for k in range(3):
            ang = math.radians(k * 120.0 + 45.0)
            px = rx + math.cos(ang) * 0.258
            py = ry + math.sin(ang) * 0.258
            add_pipe(bm_frame, (rx, ry, z_arm - 0.015), (px, py, z_rotor - 0.025), 0.010, segs=8)

    add_obj("Drone_Frame", bm_frame, mats["drone_frame"], dyn_objs)

    # 3. Drone_HazardTrim (high-visibility top stripe & shroud bumper accents)
    bm_dhaz = bmesh.new()
    add_beveled_box(bm_dhaz, (0.0, dy + 0.02, z_body + 0.130), (0.28, 0.08, 0.014), bevel=0.003)
    for _, rx, ry_off in rotor_offsets:
        ry = dy + ry_off
        add_hollow_ring_z(bm_dhaz, (rx, ry, z_rotor + 0.024), 0.278, 0.246, 0.014, segs=28)
    add_obj("Drone_HazardTrim", bm_dhaz, mats["drone_hazard"], dyn_objs)

    # 4. Drone_NavLed (top center status dome + front/rear micro nav beacons)
    bm_nav = bmesh.new()
    add_cyl(bm_nav, (0.0, dy + 0.02, z_body + 0.155), 0.036, 0.026, 0.042, segs=16)
    add_cyl(bm_nav, (0.0, dy - 0.28, z_body + 0.055), 0.018, 0.018, 0.018, segs=12)
    add_cyl(bm_nav, (0.0, dy + 0.30, z_body + 0.055), 0.018, 0.018, 0.018, segs=12)
    add_obj("Drone_NavLed", bm_nav, mats["drone_nav_led"], dyn_objs, smooth=True)

    # 5. Drone_CargoHook (underbelly 4-claw magnetic grapple)
    bm_hook = bmesh.new()
    add_cyl(bm_hook, (0.0, dy, z_body - 0.12), 0.058, 0.048, 0.045, segs=14)
    for sx in (-1.0, 1.0):
        for sy in (-1.0, 1.0):
            add_pipe(bm_hook, (sx * 0.035, dy + sy * 0.035, z_body - 0.13),
                     (sx * 0.11, dy + sy * 0.11, z_body - 0.19), 0.011, segs=8)
    add_obj("Drone_CargoHook", bm_hook, mats["drone_frame"], dyn_objs)

    # 6. Drone_CargoBox (toggleable slung cargo container carried during delivery)
    bm_dbox = bmesh.new()
    box_z = z_pad + 0.105  # Z: 0.595 .. 0.775, safely above pad & right under grapple
    add_beveled_box(bm_dbox, (0.0, dy, box_z), (0.28, 0.30, 0.17), bevel=0.008)
    add_beveled_box(bm_dbox, (0.0, dy, box_z), (0.30, 0.05, 0.185), bevel=0.003)
    add_beveled_box(bm_dbox, (0.0, dy, box_z), (0.05, 0.32, 0.185), bevel=0.003)
    add_obj("Drone_CargoBox", bm_dbox, mats["cargo_crate"], dyn_objs)

    # 7. Four independent 3-blade rotor assemblies (centered cleanly on each motor shaft)
    for rname, rx, ry_off in rotor_offsets:
        ry = dy + ry_off
        bm_rot = bmesh.new()
        # Central spinner hub
        add_cyl(bm_rot, (rx, ry, z_rotor), 0.034, 0.022, 0.034, segs=14)
        # 3 pitched industrial propeller blades (radius 0.225m, fits cleanly inside R=0.248 shroud)
        for b in range(3):
            ang = math.radians(b * 120.0)
            bx = rx + math.cos(ang) * 0.118
            by = ry + math.sin(ang) * 0.118
            add_beveled_box(
                bm_rot,
                (bx, by, z_rotor),
                (0.215, 0.044, 0.009),
                bevel=0.002,
                rot_euler=(math.radians(9.0), 0.0, ang),
            )
        add_obj(rname, bm_rot, mats["drone_rotor"], dyn_objs)


def bake_contact_ao(ao_objs, bake_mats):
    t0 = time.time()
    print(f"[DroneStation] Packing {len(ao_objs)} structural parts into {BAKE_RES}x{BAKE_RES} Contact AO atlas...")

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
    scene.cycles.use_denoising = False

    ao_img = bpy.data.images.new("DroneTradingStationAO", width=BAKE_RES, height=BAKE_RES, alpha=False)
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

    bpy.ops.object.bake(type='AO', margin=4, margin_type='ADJACENT_FACES', use_clear=True)
    ao_img.filepath_raw = OUT_AO
    ao_img.file_format = 'PNG'
    ao_img.save()
    print(f"[DroneStation] Contact AO bake finished in {time.time() - t0:.2f}s -> {OUT_AO}")


def print_bounds_audit(objs):
    min_v = Vector((1e9, 1e9, 1e9))
    max_v = Vector((-1e9, -1e9, -1e9))
    total_tris = 0
    for o in objs:
        if o.type != 'MESH':
            continue
        for v in o.data.vertices:
            co = o.matrix_world @ v.co
            min_v.x = min(min_v.x, co.x)
            min_v.y = min(min_v.y, co.y)
            min_v.z = min(min_v.z, co.z)
            max_v.x = max(max_v.x, co.x)
            max_v.y = max(max_v.y, co.y)
            max_v.z = max(max_v.z, co.z)
        total_tris += sum(max(0, len(p.vertices) - 2) for p in o.data.polygons)
    print(f"[DroneStation] Bounds Blender X:[{min_v.x:.3f}, {max_v.x:.3f}] Y:[{min_v.y:.3f}, {max_v.y:.3f}] Z:[{min_v.z:.3f}, {max_v.z:.3f}]")
    print(f"[DroneStation] Bounds Unity   X:[{-max_v.x:.3f}, {-min_v.x:.3f}] Y:[{min_v.z:.3f}, {max_v.z:.3f}] Z:[{-max_v.y:.3f}, {-min_v.y:.3f}]")
    print(f"[DroneStation] Total parts: {len(objs)}, Total tris: {total_tris}")


def main():
    clear_scene()
    mats = build_materials()

    bake_objs = []
    dyn_objs = []

    build_chassis_and_helipad(mats, bake_objs, dyn_objs)
    build_antenna_and_main_beacon(mats, bake_objs, dyn_objs)
    build_conveyor_portals_and_power(mats, bake_objs, dyn_objs)
    build_console_screen_and_bays(mats, bake_objs, dyn_objs)
    build_cargo_drone(mats, dyn_objs)

    all_export = bake_objs + dyn_objs
    print_bounds_audit(all_export)

    bpy.ops.wm.save_as_mainfile(filepath=OUT_BLEND)

    bake_mats = [
        mats["cast_iron"],
        mats["steel"],
        mats["deck_plate"],
        mats["hull_blue"],
        mats["wood"],
        mats["hazard"],
        mats["brass"],
        mats["rubber"],
        mats["red_post"],
        mats["blue_post"],
    ]
    bake_contact_ao(bake_objs, bake_mats)

    # Save blend again after AO UV packing so .blend retains AtlasUV
    bpy.ops.wm.save_as_mainfile(filepath=OUT_BLEND)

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

    render_part_preview(
        cam_loc=(-2.9, -3.5, 2.55),
        target_loc=(0.0, 0.0, 0.95),
        out_path=OUT_HERO,
        res=(960, 720),
    )
    render_part_preview(
        cam_loc=(2.9, 3.3, 2.45),
        target_loc=(0.0, 0.0, 0.95),
        out_path=OUT_REAR,
        res=(960, 720),
    )

    print(f"[DroneStation] Generation complete: {len(all_export)} parts -> {OUT_OBJ}")


if __name__ == "__main__":
    main()
