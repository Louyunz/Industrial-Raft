"""
Blender 5.x headless generator for Industrial Raft's Transgenic Gene Editor (IR_Placeable_GeneEditor).
2x1 deck bio-engineering salvage workbench (approx 2.16m W x 1.12m D x 1.72m H, bottom clearance >= 0.16m):
  - Heavy riveted I-beam & timber-cribbed lab bench with 4 cast-iron feet and under-deck cable corridor
  - Left bay (Unity -X = Blender +X = +0.58): Cylindrical borosilicate glass Specimen Extraction Chamber
    with machined stainless rotating specimen stage, overhead 3-head laser sequencer gantry, and animated ScanRing
  - Center bay (Unity X = 0.00 = Blender X = 0.00): Ruggedized 3.5" Magneto-Optical Gene Disk Drive
    with brushed-steel bezel, insertion slot, status LED, and animated DiskInserted cartridge
  - Right bay (Unity +X = Blender -X = -0.58): Angled bio-lab CRT terminal hood with clean UV0 ScreenQuad
    and 4 guarded tactile mechanical push-buttons (Extract / Splice / Select / Erase)
  - Rear equipment deck: Twin glass nutrient/reagent buffer jars, copper cooling coils, micro-centrifuge motor,
    power junction box with red/blue binding posts on Unity -X side, and top beacon status LED

Coordinate convention (ObjMeshLoader.cs):
  Blender (bx, by, bz) -> Unity (-bx, bz, -by)
  Operator front (+Z in Unity) = Blender -Y
  Right (+X in Unity)          = Blender -X
  Up (+Y in Unity)             = Blender +Z
"""

import math
import os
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
    add_cyl as _lib_add_cyl,
    render_part_preview,
)

OUT_BLEND = os.path.join(SCRIPT_DIR, "gene_editor.blend")
OUT_OBJ = os.path.join(SCRIPT_DIR, "gene_editor.obj")
OUT_AO = os.path.join(SCRIPT_DIR, "gene_editor_ao.png")
OUT_HERO = os.path.join(SCRIPT_DIR, "preview_hero.png")
OUT_REAR = os.path.join(SCRIPT_DIR, "preview_rear.png")

BAKE_RES = 1024

# Key Blender-space anchors (Unity = (-bx, bz, -by)):
#   Specimen stage center: (0.58, -0.02, 1.02) -> Unity (-0.58, 1.02, +0.02)
#   Disk drive slot:       (0.00, -0.34, 1.12) -> Unity ( 0.00, 1.12, +0.34)
#   Screen center:         (-0.56, -0.14, 1.38) -> Unity (+0.56, 1.38, +0.14)
#   Cable junction box:    (0.98, 0.00, 0.24)  -> Unity (-0.98, 0.24,  0.00)
CHAMBER_X = 0.58
CHAMBER_Y = -0.02
DRIVE_X = 0.00
TERM_X = -0.56


def add_cyl(bm, center, radius, depth, segs=18):
    return _lib_add_cyl(bm, center, radius, radius, depth, segs=segs)


def add_cyl_x(bm, center, radius, depth, segs=14):
    return _lib_add_cyl(bm, center, radius, radius, depth, segs=segs, rot_euler=(0.0, math.pi * 0.5, 0.0))


def add_cyl_y(bm, center, radius, depth, segs=14):
    return _lib_add_cyl(bm, center, radius, radius, depth, segs=segs, rot_euler=(math.pi * 0.5, 0.0, 0.0))


def add_beveled_box(bm, center, size, bevel=0.007, rot_euler=None):
    res = bmesh.ops.create_cube(bm, size=1.0)
    verts = res["verts"]
    mat = Matrix.Translation(Vector(center))
    if rot_euler is not None:
        rx, ry, rz = rot_euler
        rot = Matrix.Rotation(rz, 4, 'Z') @ Matrix.Rotation(ry, 4, 'Y') @ Matrix.Rotation(rx, 4, 'X')
        mat = mat @ rot
    mat = mat @ Matrix.Diagonal((size[0], size[1], size[2], 1.0))
    bmesh.ops.transform(bm, matrix=mat, verts=verts)
    if bevel > 0.0:
        vset = set(verts)
        edges = [e for e in bm.edges if e.verts[0] in vset and e.verts[1] in vset]
        if edges:
            bmesh.ops.bevel(bm, geom=edges, offset=bevel, segments=2, affect='EDGES', clamp_overlap=True)
    return verts


def add_ring(bm, center, r_outer, r_inner, height, segs=24):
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


def _srgb_to_lin(rgb):
    return tuple((c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4) for c in rgb)


def make_mat(name, base_color, metallic=0.2, roughness=0.55, emission=None, emission_strength=1.0, alpha=1.0):
    mat = bpy.data.materials.new(name=name)
    mat.use_nodes = True
    bsdf = next((n for n in mat.node_tree.nodes if n.type == "BSDF_PRINCIPLED"), None)
    if bsdf:
        bsdf.inputs["Base Color"].default_value = (*_srgb_to_lin(base_color), 1.0)
        bsdf.inputs["Metallic"].default_value = metallic
        bsdf.inputs["Roughness"].default_value = roughness
        if "Alpha" in bsdf.inputs:
            bsdf.inputs["Alpha"].default_value = alpha
        if emission is not None:
            if "Emission Color" in bsdf.inputs:
                bsdf.inputs["Emission Color"].default_value = (*_srgb_to_lin(emission), 1.0)
            if "Emission Strength" in bsdf.inputs:
                bsdf.inputs["Emission Strength"].default_value = emission_strength
    return mat


def create_mesh_obj(name, bm, mat, bucket, smooth=False):
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.data.materials.append(mat)
    for p in obj.data.polygons:
        p.use_smooth = smooth
    bucket.append(obj)
    return obj


def build_materials():
    return {
        "cast_iron": make_mat("Mat_CastIron", (0.18, 0.20, 0.23), metallic=0.76, roughness=0.50),
        "hull_teal": make_mat("Mat_HullTeal", (0.20, 0.42, 0.40), metallic=0.16, roughness=0.46),
        "ceramic_white": make_mat("Mat_LabCeramic", (0.76, 0.78, 0.74), metallic=0.08, roughness=0.42),
        "wood": make_mat("Mat_WoodPlank", (0.46, 0.31, 0.19), metallic=0.02, roughness=0.80),
        "steel": make_mat("Mat_SteelBright", (0.74, 0.77, 0.80), metallic=0.88, roughness=0.26),
        "copper": make_mat("Mat_Copper", (0.78, 0.44, 0.24), metallic=0.88, roughness=0.30),
        "brass": make_mat("Mat_Brass", (0.78, 0.60, 0.24), metallic=0.86, roughness=0.32),
        "rubber": make_mat("Mat_Rubber", (0.10, 0.11, 0.12), metallic=0.02, roughness=0.85),
        "hazard": make_mat("Mat_HazardYellow", (0.86, 0.64, 0.12), metallic=0.14, roughness=0.46),
        "disk_shell": make_mat("Mat_DiskShell", (0.14, 0.22, 0.30), metallic=0.18, roughness=0.44),
        # Dynamic / non-AO materials
        "bio_glass": make_mat("Mat_BioGlass", (0.58, 0.90, 0.84), metallic=0.05, roughness=0.08, alpha=0.26),
        "reagent_green": make_mat(
            "Mat_ReagentGreen",
            (0.14, 0.78, 0.44),
            metallic=0.05,
            roughness=0.18,
            emission=(0.10, 0.68, 0.38),
            emission_strength=1.4,
        ),
        "scan_glow": make_mat(
            "Mat_ScanGlow",
            (0.18, 0.96, 0.56),
            metallic=0.10,
            roughness=0.20,
            emission=(0.18, 0.96, 0.56),
            emission_strength=3.4,
        ),
        "screen": make_mat(
            "Mat_Screen",
            (0.06, 0.16, 0.14),
            metallic=0.05,
            roughness=0.22,
            emission=(0.12, 0.58, 0.44),
            emission_strength=1.6,
        ),
        "status_led": make_mat(
            "Mat_StatusLed",
            (0.16, 0.96, 0.56),
            metallic=0.10,
            roughness=0.20,
            emission=(0.16, 0.96, 0.56),
            emission_strength=4.0,
        ),
        "disk_led": make_mat(
            "Mat_DiskLed",
            (0.20, 0.82, 1.00),
            metallic=0.10,
            roughness=0.20,
            emission=(0.20, 0.82, 1.00),
            emission_strength=3.5,
        ),
        "btn_extract": make_mat("Mat_BtnExtract", (0.18, 0.78, 0.38), metallic=0.12, roughness=0.38),
        "btn_splice": make_mat("Mat_BtnSplice", (0.18, 0.62, 0.92), metallic=0.12, roughness=0.38),
        "btn_select": make_mat("Mat_BtnSelect", (0.90, 0.72, 0.16), metallic=0.12, roughness=0.38),
        "btn_erase": make_mat("Mat_BtnErase", (0.86, 0.22, 0.18), metallic=0.12, roughness=0.38),
        "post_red": make_mat("Mat_PostRed", (0.78, 0.16, 0.14), metallic=0.20, roughness=0.40),
        "post_blue": make_mat("Mat_PostBlue", (0.16, 0.42, 0.82), metallic=0.20, roughness=0.40),
    }


def build_base_workbench(mats, bake_objs):
    # 1. Heavy cast-iron frame, 4 corner legs (leave 0.16m bottom cable pass-through under center)
    bm = bmesh.new()
    for sx in (-1.0, 1.0):
        for sy in (-1.0, 1.0):
            # Foot pad
            add_beveled_box(bm, (sx * 0.96, sy * 0.46, 0.03), (0.18, 0.16, 0.06), bevel=0.006)
            # Vertical steel leg column
            add_beveled_box(bm, (sx * 0.96, sy * 0.46, 0.47), (0.09, 0.09, 0.84), bevel=0.005)
    # Lower horizontal tie beams (Y >= 0.18m so deck cables pass cleanly below!)
    add_beveled_box(bm, (0.0, -0.46, 0.22), (1.92, 0.07, 0.07), bevel=0.004)
    add_beveled_box(bm, (0.0, 0.46, 0.22), (1.92, 0.07, 0.07), bevel=0.004)
    for sx in (-1.0, 1.0):
        add_beveled_box(bm, (sx * 0.96, 0.0, 0.22), (0.07, 0.92, 0.07), bevel=0.004)
    # Upper workbench frame rim
    add_beveled_box(bm, (0.0, 0.0, 0.88), (2.12, 1.08, 0.07), bevel=0.008)
    # Side power junction box (Blender +X = Unity -X)
    add_beveled_box(bm, (1.03, 0.0, 0.24), (0.10, 0.22, 0.16), bevel=0.006)
    create_mesh_obj("Bench_IronFrame", bm, mats["cast_iron"], bake_objs)

    # 2. Timber workbench deck slats & lower shelf planks
    bm = bmesh.new()
    for i in range(6):
        yy = -0.42 + i * 0.168
        add_beveled_box(bm, (0.0, yy, 0.925), (2.04, 0.155, 0.032), bevel=0.004)
    for i in range(4):
        yy = -0.30 + i * 0.20
        add_beveled_box(bm, (0.0, yy, 0.265), (1.82, 0.18, 0.028), bevel=0.004)
    create_mesh_obj("Bench_WoodDeck", bm, mats["wood"], bake_objs)

    # 3. Bio-teal painted lower equipment cabinet & side panels
    bm = bmesh.new()
    add_beveled_box(bm, (0.0, 0.04, 0.58), (1.86, 0.88, 0.54), bevel=0.010)
    # Front access doors with recessed seams
    for xx in (-0.58, 0.0, 0.58):
        add_beveled_box(bm, (xx, -0.41, 0.58), (0.52, 0.035, 0.44), bevel=0.005)
    create_mesh_obj("Bench_TealCabinet", bm, mats["hull_teal"], bake_objs)

    # 4. Hazard bumper stripes along front bench lip
    bm = bmesh.new()
    add_beveled_box(bm, (0.0, -0.54, 0.88), (2.06, 0.025, 0.055), bevel=0.003)
    create_mesh_obj("Bench_HazardTrim", bm, mats["hazard"], bake_objs)

    # 5. Power binding posts on junction box (red/blue)
    bm_r = bmesh.new()
    add_cyl_x(bm_r, (1.10, -0.055, 0.24), 0.018, 0.05, segs=12)
    create_mesh_obj("PowerPost_Red", bm_r, mats["post_red"], bake_objs)

    bm_b = bmesh.new()
    add_cyl_x(bm_b, (1.10, 0.055, 0.24), 0.018, 0.05, segs=12)
    create_mesh_obj("PowerPost_Blue", bm_b, mats["post_blue"], bake_objs)


def build_specimen_chamber(mats, bake_objs, dyn_objs):
    # Left bay: Borosilicate glass cylinder + cast-iron base/top flanges + 3 laser arms
    cx, cy = CHAMBER_X, CHAMBER_Y

    # 1. Cast-iron chamber base flange, top cap, and 3 vertical tie-rods
    bm = bmesh.new()
    add_cyl(bm, (cx, cy, 0.97), 0.30, 0.06, segs=24)
    add_ring(bm, (cx, cy, 1.01), 0.28, 0.23, 0.035, segs=24)
    add_cyl(bm, (cx, cy, 1.62), 0.30, 0.07, segs=24)
    add_cyl(bm, (cx, cy, 1.675), 0.16, 0.05, segs=18)
    for k in range(3):
        ang = math.radians(30.0 + k * 120.0)
        rx = cx + math.cos(ang) * 0.275
        ry = cy + math.sin(ang) * 0.275
        add_cyl(bm, (rx, ry, 1.30), 0.018, 0.62, segs=10)
    create_mesh_obj("Chamber_Flanges", bm, mats["cast_iron"], bake_objs)

    # 2. Machined stainless specimen turntable & overhead laser sequencer emitters
    bm = bmesh.new()
    add_cyl(bm, (cx, cy, 1.02), 0.18, 0.035, segs=24)
    add_cyl(bm, (cx, cy, 1.045), 0.12, 0.018, segs=20)
    # 3 downward-angled micro-laser heads inside top cap
    for k in range(3):
        ang = math.radians(90.0 + k * 120.0)
        lx = cx + math.cos(ang) * 0.12
        ly = cy + math.sin(ang) * 0.12
        add_cyl(bm, (lx, ly, 1.56), 0.022, 0.07, segs=12)
    create_mesh_obj("Chamber_StageSteel", bm, mats["steel"], bake_objs)

    # 3. Brass pressure gauges & valves on chamber collar
    bm = bmesh.new()
    add_cyl_y(bm, (cx - 0.22, cy - 0.22, 1.02), 0.035, 0.03, segs=14)
    add_cyl_x(bm, (cx + 0.28, cy, 1.00), 0.024, 0.08, segs=12)
    create_mesh_obj("Chamber_BrassFittings", bm, mats["brass"], bake_objs)

    # 4. Transparent borosilicate glass cylinder (non-AO dynamic part)
    bm = bmesh.new()
    add_ring(bm, (cx, cy, 1.30), 0.245, 0.232, 0.56, segs=28)
    create_mesh_obj("Chamber_Glass", bm, mats["bio_glass"], dyn_objs, smooth=True)

    # 5. Animated laser scan ring inside chamber (moves vertically & changes color during Extract/Splice!)
    bm = bmesh.new()
    add_ring(bm, (cx, cy, 1.24), 0.215, 0.192, 0.022, segs=24)
    create_mesh_obj("Chamber_ScanRing", bm, mats["scan_glow"], dyn_objs, smooth=True)


def build_disk_drive_and_reagents(mats, bake_objs, dyn_objs):
    # Center bay: Ruggedized 3.5" Gene Disk Drive + Rear Reagent Jars & Copper Coils
    dx = DRIVE_X

    # 1. Lab-ceramic drive housing & rear centrifuge block
    bm = bmesh.new()
    add_beveled_box(bm, (dx, -0.10, 1.12), (0.38, 0.52, 0.34), bevel=0.012)
    # Recessed front bezel surround
    add_beveled_box(bm, (dx, -0.365, 1.12), (0.34, 0.04, 0.28), bevel=0.006)
    create_mesh_obj("Drive_Housing", bm, mats["ceramic_white"], bake_objs)

    # 2. Dark slot face & internal slot recess
    bm = bmesh.new()
    add_beveled_box(bm, (dx, -0.382, 1.12), (0.28, 0.02, 0.16), bevel=0.003)
    # Horizontal disk insertion lip
    add_beveled_box(bm, (dx, -0.394, 1.09), (0.23, 0.035, 0.018), bevel=0.002)
    create_mesh_obj("Drive_SlotBezel", bm, mats["rubber"], bake_objs)

    # 3. Brushed steel eject lever & cooling fins on top of drive
    bm = bmesh.new()
    for i in range(6):
        xx = dx - 0.125 + i * 0.05
        add_beveled_box(bm, (xx, -0.06, 1.305), (0.012, 0.36, 0.035), bevel=0.002)
    add_beveled_box(bm, (dx + 0.11, -0.395, 1.16), (0.042, 0.024, 0.022), bevel=0.002)
    create_mesh_obj("Drive_SteelTrim", bm, mats["steel"], bake_objs)

    # 4. Rear copper cooling tubes connecting Chamber -> Drive -> Reagent Jars
    bm = bmesh.new()
    add_cyl_x(bm, (0.28, 0.26, 1.14), 0.020, 0.58, segs=12)
    add_cyl_x(bm, (0.28, 0.26, 1.26), 0.018, 0.58, segs=12)
    # Twin reagent bottle caps
    for rx in (-0.14, 0.14):
        add_cyl(bm, (rx, 0.34, 1.34), 0.055, 0.04, segs=16)
        add_cyl(bm, (rx, 0.34, 0.965), 0.095, 0.04, segs=16)
    create_mesh_obj("Rear_CopperPipes", bm, mats["copper"], bake_objs)

    # 5. Twin green bio-reagent buffer jars behind drive (non-AO)
    bm = bmesh.new()
    for rx in (-0.14, 0.14):
        add_cyl(bm, (rx, 0.34, 1.15), 0.072, 0.30, segs=18)
    create_mesh_obj("Rear_ReagentGlow", bm, mats["reagent_green"], dyn_objs, smooth=True)

    # 6. Disk drive activity LED (non-AO)
    bm = bmesh.new()
    add_beveled_box(bm, (dx - 0.10, -0.395, 1.175), (0.028, 0.016, 0.016), bevel=0.002)
    create_mesh_obj("Drive_Led", bm, mats["disk_led"], dyn_objs)

    # 7. Inserted Gene Disk cartridge (toggled & animated in Unity when a disk is inserted!)
    bm = bmesh.new()
    add_beveled_box(bm, (dx, -0.43, 1.115), (0.175, 0.13, 0.022), bevel=0.003)
    create_mesh_obj("Drive_DiskInserted", bm, mats["disk_shell"], dyn_objs)


def build_terminal_and_buttons(mats, bake_objs, dyn_objs):
    # Right bay (Unity +X = Blender -X = -0.56): Slanted bio-CRT terminal + 4 tactile physical buttons
    tx = TERM_X

    # 1. Terminal pedestal & slanted CRT monitor hood
    bm = bmesh.new()
    # Base console wedge
    add_beveled_box(bm, (tx, -0.10, 1.04), (0.68, 0.64, 0.18), bevel=0.010)
    # Monitor casing tilted back ~20 deg toward operator (-Y)
    add_beveled_box(bm, (tx, 0.04, 1.38), (0.64, 0.38, 0.46), bevel=0.014, rot_euler=(math.radians(-18.0), 0.0, 0.0))
    # Anti-glare hood visor
    add_beveled_box(bm, (tx, -0.14, 1.59), (0.64, 0.16, 0.035), bevel=0.005, rot_euler=(math.radians(-18.0), 0.0, 0.0))
    create_mesh_obj("Terminal_Housing", bm, mats["ceramic_white"], bake_objs)

    # 2. Dark rubber monitor bezel & button deck plate
    bm = bmesh.new()
    add_beveled_box(bm, (tx, -0.13, 1.38), (0.58, 0.05, 0.40), bevel=0.006, rot_euler=(math.radians(-18.0), 0.0, 0.0))
    add_beveled_box(bm, (tx, -0.34, 1.09), (0.62, 0.22, 0.04), bevel=0.005, rot_euler=(math.radians(-22.0), 0.0, 0.0))
    create_mesh_obj("Terminal_Bezel", bm, mats["rubber"], bake_objs)

    # 3. Top power status beacon pedestal + glowing LED
    bm = bmesh.new()
    add_cyl(bm, (tx - 0.24, 0.12, 1.66), 0.038, 0.05, segs=14)
    create_mesh_obj("Terminal_BeaconBase", bm, mats["cast_iron"], bake_objs)

    bm = bmesh.new()
    add_cyl(bm, (tx - 0.24, 0.12, 1.71), 0.030, 0.06, segs=14)
    create_mesh_obj("Status_Led", bm, mats["status_led"], dyn_objs, smooth=True)

    # 4. Clean UV0 ScreenQuad facing operator (-Y, tilted -18 deg around X)
    bm = bmesh.new()
    sw, sh = 0.50, 0.34
    tilt = math.radians(-18.0)
    center = Vector((tx, -0.162, 1.385))
    rot = Matrix.Rotation(tilt, 4, 'X')
    # Local quad corners in XZ plane facing -Y
    # Note ObjMeshLoader mirrors X: Blender +X -> Unity -X.
    # For Unity UV0 (0,0)=bottom-left, (1,1)=top-right when viewing from Unity +Z (Blender -Y):
    # Viewer's left is Unity -X = Blender +X; Viewer's right is Unity +X = Blender -X!
    corners_local = [
        (Vector((+sw * 0.5, 0.0, -sh * 0.5)), (0.0, 0.0)),  # bottom-left from front
        (Vector((-sw * 0.5, 0.0, -sh * 0.5)), (1.0, 0.0)),  # bottom-right from front
        (Vector((-sw * 0.5, 0.0, +sh * 0.5)), (1.0, 1.0)),  # top-right from front
        (Vector((+sw * 0.5, 0.0, +sh * 0.5)), (0.0, 1.0)),  # top-left from front
    ]
    bverts = []
    for p, _ in corners_local:
        wp = center + (rot @ p)
        bverts.append(bm.verts.new(wp))
    face = bm.faces.new(bverts)
    uv_layer = bm.loops.layers.uv.new("UVMap")
    for loop, (_, uv) in zip(face.loops, corners_local):
        loop[uv_layer].uv = uv
    create_mesh_obj("Terminal_ScreenQuad", bm, mats["screen"], dyn_objs)

    # 5. Four physical mechanical push-buttons along angled front keyboard deck
    # Left-to-right from operator's view (Unity -X -> +X = Blender +X -> -X):
    #   Btn_Extract (green), Btn_Splice (cyan-blue), Btn_Select (yellow), Btn_Erase (red)
    btn_specs = [
        ("Btn_Extract", tx + 0.21, "btn_extract"),
        ("Btn_Splice",  tx + 0.07, "btn_splice"),
        ("Btn_Select",  tx - 0.07, "btn_select"),
        ("Btn_Erase",   tx - 0.21, "btn_erase"),
    ]
    for name, bx, mat_key in btn_specs:
        bm = bmesh.new()
        add_beveled_box(
            bm,
            (bx, -0.355, 1.122),
            (0.095, 0.095, 0.042),
            bevel=0.008,
            rot_euler=(math.radians(-22.0), 0.0, 0.0),
        )
        create_mesh_obj(name, bm, mats[mat_key], dyn_objs)


def bake_contact_ao(ao_objs, bake_mats):
    t0 = time.time()
    print(f"[GeneEditor] Packing {len(ao_objs)} structural parts into {BAKE_RES}x{BAKE_RES} Contact AO atlas...")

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

    ao_img = bpy.data.images.new("GeneEditorAO", width=BAKE_RES, height=BAKE_RES, alpha=False)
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
    print(f"[GeneEditor] Contact AO bake finished in {time.time() - t0:.2f}s -> {OUT_AO}")


def main():
    clear_scene()
    mats = build_materials()

    bake_objs = []
    dyn_objs = []

    build_base_workbench(mats, bake_objs)
    build_specimen_chamber(mats, bake_objs, dyn_objs)
    build_disk_drive_and_reagents(mats, bake_objs, dyn_objs)
    build_terminal_and_buttons(mats, bake_objs, dyn_objs)

    bpy.ops.wm.save_as_mainfile(filepath=OUT_BLEND)

    bake_mats = [
        mats["cast_iron"],
        mats["hull_teal"],
        mats["ceramic_white"],
        mats["wood"],
        mats["steel"],
        mats["copper"],
        mats["brass"],
        mats["rubber"],
        mats["hazard"],
        mats["post_red"],
        mats["post_blue"],
    ]
    bake_contact_ao(bake_objs, bake_mats)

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

    render_part_preview(
        cam_loc=(-1.9, -2.6, 2.0),
        target_loc=(0.0, 0.0, 0.95),
        out_path=OUT_HERO,
        res=(960, 720),
    )
    render_part_preview(
        cam_loc=(2.0, 2.4, 1.9),
        target_loc=(0.0, 0.0, 0.95),
        out_path=OUT_REAR,
        res=(960, 720),
    )

    print(f"[GeneEditor] Generation complete: {len(all_export)} parts -> {OUT_OBJ}")


if __name__ == "__main__":
    main()
