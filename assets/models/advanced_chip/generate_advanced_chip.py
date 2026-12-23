"""
Blender 5.x headless generator for Industrial Raft's Advanced Chip (IR_Item_AdvancedChip).
High-density industrial ceramic/PCB multi-core processor module:
  - Chamfered dark cobalt-blue multi-layer PCB substrate with gold corner alignment vias
  - Gold QFP perimeter contact pins along all 4 edges
  - Brushed titanium stepped integrated heatspreader (IHS) with corner mounting screws
  - Ceramic SMD capacitors & micro-resistor arrays along the substrate perimeter
  - Recessed glowing cyan high-speed bus traces & core status bar

Coordinate convention (ObjMeshLoader.cs):
  Blender (bx, by, bz) -> Unity (-bx, bz, -by)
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

OUT_BLEND = os.path.join(SCRIPT_DIR, "advanced_chip.blend")
OUT_OBJ = os.path.join(SCRIPT_DIR, "advanced_chip.obj")
OUT_AO = os.path.join(SCRIPT_DIR, "advanced_chip_ao.png")
OUT_HERO = os.path.join(SCRIPT_DIR, "preview_hero.png")

BAKE_RES = 1024


def add_beveled_box(bm, center, size, bevel=0.002):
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


def _srgb_to_lin(rgb):
    return tuple((c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4) for c in rgb)


def make_mat(name, base_color, metallic=0.2, roughness=0.55, emission=None, emission_strength=1.0):
    mat = bpy.data.materials.new(name=name)
    mat.use_nodes = True
    bsdf = next((n for n in mat.node_tree.nodes if n.type == "BSDF_PRINCIPLED"), None)
    if bsdf:
        bsdf.inputs["Base Color"].default_value = (*_srgb_to_lin(base_color), 1.0)
        bsdf.inputs["Metallic"].default_value = metallic
        bsdf.inputs["Roughness"].default_value = roughness
        if emission is not None:
            if "Emission Color" in bsdf.inputs:
                bsdf.inputs["Emission Color"].default_value = (*_srgb_to_lin(emission), 1.0)
            if "Emission Strength" in bsdf.inputs:
                bsdf.inputs["Emission Strength"].default_value = emission_strength
    return mat


def create_mesh_obj(name, bm, mat, bucket):
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.data.materials.append(mat)
    for p in obj.data.polygons:
        p.use_smooth = False
    bucket.append(obj)
    return obj


def build_materials():
    return {
        "pcb": make_mat("Mat_ChipPcb", (0.07, 0.17, 0.28), metallic=0.18, roughness=0.38),
        "ihs": make_mat("Mat_TitaniumIhs", (0.68, 0.72, 0.77), metallic=0.88, roughness=0.26),
        "gold": make_mat("Mat_GoldPins", (0.90, 0.68, 0.22), metallic=0.94, roughness=0.22),
        "ceramic": make_mat("Mat_SiliconDie", (0.12, 0.13, 0.16), metallic=0.55, roughness=0.34),
        "smd": make_mat("Mat_SmdBody", (0.58, 0.44, 0.26), metallic=0.12, roughness=0.48),
        "glow": make_mat(
            "Mat_ChipGlow",
            (0.14, 0.88, 1.00),
            metallic=0.08,
            roughness=0.20,
            emission=(0.14, 0.88, 1.00),
            emission_strength=3.6,
        ),
    }


def build_advanced_chip(mats, bake_objs, dyn_objs):
    # Scale: ~0.19m x 0.19m x 0.030m, bottom resting at Z=0 for conveyor belts!
    w, d, pcb_h = 0.176, 0.176, 0.014
    z0 = pcb_h * 0.5  # bottom of PCB at Z = 0

    # 1. Multi-layer dark cobalt PCB substrate
    bm = bmesh.new()
    add_beveled_box(bm, (0.0, 0.0, z0), (w, d, pcb_h), bevel=0.003)
    # Corner reinforcement tabs
    for sx in (-1.0, 1.0):
        for sy in (-1.0, 1.0):
            add_beveled_box(bm, (sx * (w * 0.45), sy * (d * 0.45), z0 + 0.001), (0.022, 0.022, pcb_h + 0.002), bevel=0.0015)
    create_mesh_obj("Chip_PcbSubstrate", bm, mats["pcb"], bake_objs)

    # 2. Dark silicon/ceramic interposer frame
    bm = bmesh.new()
    add_beveled_box(bm, (0.0, 0.0, pcb_h + 0.005), (0.118, 0.118, 0.010), bevel=0.002)
    create_mesh_obj("Chip_Interposer", bm, mats["ceramic"], bake_objs)

    # 3. Brushed titanium stepped heatspreader (IHS) lid
    bm = bmesh.new()
    add_beveled_box(bm, (0.0, 0.0, pcb_h + 0.013), (0.098, 0.098, 0.008), bevel=0.0025)
    # Recessed center emblem boss
    add_beveled_box(bm, (0.0, 0.0, pcb_h + 0.0175), (0.056, 0.056, 0.0035), bevel=0.0012)
    # Corner micro-bolts on IHS
    for sx in (-1.0, 1.0):
        for sy in (-1.0, 1.0):
            _lib_add_cyl(bm, (sx * 0.039, sy * 0.039, pcb_h + 0.0175), 0.0042, 0.0042, 0.003, segs=8)
    create_mesh_obj("Chip_Heatspreader", bm, mats["ihs"], bake_objs)

    # 4. Gold QFP perimeter pins on all 4 edges + pin-1 gold triangle marker
    bm = bmesh.new()
    pin_count = 8
    span = 0.126
    for i in range(pin_count):
        t = -span * 0.5 + (span / (pin_count - 1)) * i
        # +X and -X edges
        for sx in (-1.0, 1.0):
            add_beveled_box(bm, (sx * (w * 0.5 + 0.007), t, z0 - 0.001), (0.016, 0.0065, 0.005), bevel=0.0006)
        # +Y and -Y edges
        for sy in (-1.0, 1.0):
            add_beveled_box(bm, (t, sy * (d * 0.5 + 0.007), z0 - 0.001), (0.0065, 0.016, 0.005), bevel=0.0006)
    # Corner gold fiducial rings
    for sx in (-1.0, 1.0):
        for sy in (-1.0, 1.0):
            _lib_add_cyl(bm, (sx * 0.075, sy * 0.075, pcb_h + 0.0018), 0.006, 0.006, 0.0025, segs=12)
    # Pin-1 gold orientation indicator
    add_beveled_box(bm, (-0.068, -0.068, pcb_h + 0.0035), (0.014, 0.014, 0.003), bevel=0.0008)
    create_mesh_obj("Chip_GoldPins", bm, mats["gold"], bake_objs)

    # 5. Perimeter SMD capacitors
    bm = bmesh.new()
    for i in (-2, -1, 1, 2):
        offset = i * 0.018
        add_beveled_box(bm, (offset, 0.070, pcb_h + 0.0032), (0.009, 0.006, 0.0055), bevel=0.0006)
        add_beveled_box(bm, (offset, -0.070, pcb_h + 0.0032), (0.009, 0.006, 0.0055), bevel=0.0006)
        add_beveled_box(bm, (0.070, offset, pcb_h + 0.0032), (0.006, 0.009, 0.0055), bevel=0.0006)
        add_beveled_box(bm, (-0.070, offset, pcb_h + 0.0032), (0.006, 0.009, 0.0055), bevel=0.0006)
    create_mesh_obj("Chip_SmdArray", bm, mats["smd"], bake_objs)

    # 6. Glowing cyan high-speed bus traces & core indicator
    bm = bmesh.new()
    # Center core glowing ring frame
    add_beveled_box(bm, (0.0, 0.020, pcb_h + 0.0195), (0.036, 0.0045, 0.0022), bevel=0.0004)
    add_beveled_box(bm, (0.0, -0.020, pcb_h + 0.0195), (0.036, 0.0045, 0.0022), bevel=0.0004)
    add_beveled_box(bm, (0.020, 0.0, pcb_h + 0.0195), (0.0045, 0.036, 0.0022), bevel=0.0004)
    add_beveled_box(bm, (-0.020, 0.0, pcb_h + 0.0195), (0.0045, 0.036, 0.0022), bevel=0.0004)
    # Center die pulse core
    add_beveled_box(bm, (0.0, 0.0, pcb_h + 0.0198), (0.016, 0.016, 0.0026), bevel=0.0006)
    # 4 side bus trace strips on interposer collar
    for s in (-1.0, 1.0):
        add_beveled_box(bm, (s * 0.054, 0.0, pcb_h + 0.0108), (0.005, 0.044, 0.0022), bevel=0.0004)
        add_beveled_box(bm, (0.0, s * 0.054, pcb_h + 0.0108), (0.044, 0.005, 0.0022), bevel=0.0004)
    create_mesh_obj("Chip_CoreGlow", bm, mats["glow"], dyn_objs)


def bake_contact_ao(ao_objs, bake_mats):
    t0 = time.time()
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

    ao_img = bpy.data.images.new("AdvancedChipAO", width=BAKE_RES, height=BAKE_RES, alpha=False)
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
    print(f"[AdvancedChip] Contact AO baked in {time.time() - t0:.2f}s -> {OUT_AO}")


def main():
    clear_scene()
    mats = build_materials()
    bake_objs = []
    dyn_objs = []

    build_advanced_chip(mats, bake_objs, dyn_objs)
    bpy.ops.wm.save_as_mainfile(filepath=OUT_BLEND)
    bake_contact_ao(bake_objs, [mats["pcb"], mats["ihs"], mats["gold"], mats["ceramic"], mats["smd"]])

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
        cam_loc=(-0.22, -0.24, 0.28),
        target_loc=(0.0, 0.0, 0.015),
        out_path=OUT_HERO,
        res=(720, 720),
    )
    print(f"[AdvancedChip] Generation complete: {len(all_export)} parts -> {OUT_OBJ}")


if __name__ == "__main__":
    main()
