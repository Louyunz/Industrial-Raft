"""
Blender 5.x headless generator for Industrial Raft's Gene Data Storage Disk (IR_Item_GeneDataDisk).
Retro-industrial 3.5-inch magneto-optical bio-gene cartridge:
  - Chamfered anti-static dark navy/slate polymer casing with beveled corner notch (write-key)
  - Brushed stainless-steel sliding shutter door with stamped alignment window
  - Recessed translucent bio-green DNA helix / optical platter inspection window
  - Brass write-protect tab, grip ribs, recessed label plate, and gold edge-connector contacts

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

OUT_BLEND = os.path.join(SCRIPT_DIR, "gene_data_disk.blend")
OUT_OBJ = os.path.join(SCRIPT_DIR, "gene_data_disk.obj")
OUT_AO = os.path.join(SCRIPT_DIR, "gene_data_disk_ao.png")
OUT_HERO = os.path.join(SCRIPT_DIR, "preview_hero.png")

BAKE_RES = 1024


def add_beveled_box(bm, center, size, bevel=0.0025):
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
        "shell": make_mat("Mat_DiskShell", (0.14, 0.20, 0.27), metallic=0.15, roughness=0.46),
        "shutter": make_mat("Mat_SteelBright", (0.76, 0.78, 0.80), metallic=0.88, roughness=0.26),
        "label": make_mat("Mat_LabelPlate", (0.86, 0.84, 0.76), metallic=0.05, roughness=0.62),
        "brass": make_mat("Mat_Brass", (0.78, 0.58, 0.22), metallic=0.86, roughness=0.30),
        "dark_trim": make_mat("Mat_CastIron", (0.12, 0.13, 0.15), metallic=0.72, roughness=0.52),
        "bio_glow": make_mat(
            "Mat_BioGlow",
            (0.16, 0.92, 0.54),
            metallic=0.10,
            roughness=0.22,
            emission=(0.14, 0.96, 0.54),
            emission_strength=3.2,
        ),
    }


def build_disk(mats, bake_objs, dyn_objs):
    # Scale: ~0.18m x 0.19m x 0.022m (readable in hand, world drop, and icon!)
    w, d, h = 0.180, 0.192, 0.022

    # 1. Main ruggedized magneto-optical shell
    bm = bmesh.new()
    add_beveled_box(bm, (0.0, 0.0, 0.0), (w, d, h), bevel=0.004)
    # Grip ribs on left and right edges
    for sx in (-1.0, 1.0):
        for i in range(5):
            yy = -0.055 + i * 0.018
            add_beveled_box(bm, (sx * (w * 0.5 + 0.0015), yy, 0.0), (0.005, 0.007, h * 0.72), bevel=0.001)
    # Reinforced perimeter bumper bars
    add_beveled_box(bm, (0.0, -d * 0.48, 0.0), (w * 0.86, 0.012, h * 1.08), bevel=0.002)
    create_mesh_obj("Disk_Shell", bm, mats["shell"], bake_objs)

    # 2. Brushed stainless sliding shutter on front-top (+Y side)
    bm = bmesh.new()
    add_beveled_box(bm, (-0.012, d * 0.29, 0.0), (0.088, 0.076, h + 0.004), bevel=0.002)
    # Shutter recess rail
    add_beveled_box(bm, (0.022, d * 0.29, h * 0.5 + 0.0022), (0.020, 0.056, 0.0025), bevel=0.0005)
    # Corner mounting rivets
    for sx in (-1.0, 1.0):
        for sy in (-1.0, 1.0):
            _lib_add_cyl(bm, (sx * (w * 0.43), sy * (d * 0.42), h * 0.5 + 0.001), 0.0035, 0.0035, 0.003, segs=10)
    create_mesh_obj("Disk_Shutter", bm, mats["shutter"], bake_objs)

    # 3. Recessed white-cream technical label plate on lower half (-Y side)
    bm = bmesh.new()
    add_beveled_box(bm, (0.0, -0.026, h * 0.5 + 0.0012), (0.132, 0.084, 0.0025), bevel=0.001)
    create_mesh_obj("Disk_LabelPlate", bm, mats["label"], bake_objs)

    # 4. Dark mechanical frame around optical bio-window & edge header
    bm = bmesh.new()
    add_beveled_box(bm, (0.0, -0.026, h * 0.5 + 0.0028), (0.118, 0.054, 0.003), bevel=0.0008)
    # Center spindle hub on underside
    _lib_add_cyl(bm, (0.0, 0.0, -h * 0.5 - 0.0015), 0.026, 0.026, 0.004, segs=20)
    create_mesh_obj("Disk_Frame", bm, mats["dark_trim"], bake_objs)

    # 5. Brass write-protect switch & gold contact pins
    bm = bmesh.new()
    add_beveled_box(bm, (w * 0.42, -d * 0.36, h * 0.5 + 0.002), (0.016, 0.012, 0.004), bevel=0.001)
    for i in range(6):
        xx = -0.030 + i * 0.012
        add_beveled_box(bm, (xx, d * 0.5 + 0.001, 0.0), (0.006, 0.004, h * 0.45), bevel=0.0005)
    create_mesh_obj("Disk_Contacts", bm, mats["brass"], bake_objs)

    # 6. Bio-luminescent green DNA helix bars inside label window (dynamic emission!)
    bm = bmesh.new()
    # Two stylized wave strands + 5 base-pair rungs
    for i in range(7):
        t = i / 6.0
        xx = -0.044 + t * 0.088
        dy = math.sin(t * math.pi * 2.0) * 0.014
        add_beveled_box(bm, (xx, -0.026 + dy, h * 0.5 + 0.0048), (0.009, 0.006, 0.003), bevel=0.0005)
        add_beveled_box(bm, (xx, -0.026 - dy, h * 0.5 + 0.0048), (0.009, 0.006, 0.003), bevel=0.0005)
        if i % 2 == 1:
            rung_h = max(0.006, abs(dy) * 1.9)
            add_beveled_box(bm, (xx, -0.026, h * 0.5 + 0.0044), (0.004, rung_h, 0.0025), bevel=0.0004)
    # Corner status LED dot
    add_beveled_box(bm, (-w * 0.38, -d * 0.36, h * 0.5 + 0.0025), (0.014, 0.010, 0.0035), bevel=0.0008)
    create_mesh_obj("Disk_BioHelixGlow", bm, mats["bio_glow"], dyn_objs)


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

    ao_img = bpy.data.images.new("GeneDataDiskAO", width=BAKE_RES, height=BAKE_RES, alpha=False)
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
    print(f"[GeneDataDisk] Contact AO baked in {time.time() - t0:.2f}s -> {OUT_AO}")


def main():
    clear_scene()
    mats = build_materials()
    bake_objs = []
    dyn_objs = []

    build_disk(mats, bake_objs, dyn_objs)
    bpy.ops.wm.save_as_mainfile(filepath=OUT_BLEND)
    bake_contact_ao(bake_objs, [mats["shell"], mats["shutter"], mats["label"], mats["brass"], mats["dark_trim"]])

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
        cam_loc=(-0.22, -0.26, 0.28),
        target_loc=(0.0, 0.0, 0.0),
        out_path=OUT_HERO,
        res=(720, 720),
    )
    print(f"[GeneDataDisk] Generation complete: {len(all_export)} parts -> {OUT_OBJ}")


if __name__ == "__main__":
    main()
