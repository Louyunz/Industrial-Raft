import bpy
import bmesh
import math
import os
import sys
from mathutils import Vector, Matrix

SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
if SCRIPT_DIR not in sys.path:
    sys.path.insert(0, SCRIPT_DIR)

from parts_lib import (
    clear_scene,
    make_preview_mat,
    add_box,
    add_cyl,
    add_bolt,
    create_part_mesh,
    render_part_preview,
)


def add_pipe(bm, p0, p1, radius, segs=12):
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


def build_terminal_power_block():
    """
    Reusable Dual-Pole Waterproof Power Terminal Junction Block
    Local Coordinates (meters, direct world scale = 1.0):
      - Origin (0, 0, 0): Center of junction box back/base anchor (matches Crusher junction box at (0, -1.29, 0.26))
      - Front faceplate faces -Y (terminals at X=+/-0.15, Y=-0.075, Z=+0.04)
      - Overall size: 0.56m (W) x 0.18m (D) x 0.25m (H)
    Separate Objects for Unity Wire Connection Compatibility:
      - TerminalBlock_Housing (Mat_PartIron)    -> baked into host machine atlas
      - TerminalBlock_Glands  (Mat_PartBrass)   -> baked into host machine atlas
      - RedTerminal           (Mat_RedTerminal) -> independent red pole
      - BlueTerminal          (Mat_BlueTerminal)-> independent blue pole
    """
    clear_scene()

    mat_iron = make_preview_mat("Mat_PartIron", (0.20, 0.22, 0.25), metallic=0.56, roughness=0.56)
    mat_brass = make_preview_mat("Mat_PartBrass", (0.76, 0.58, 0.22), metallic=0.84, roughness=0.38)
    mat_red = make_preview_mat("Mat_RedTerminal", (0.86, 0.18, 0.15), metallic=0.38, roughness=0.38)
    mat_blue = make_preview_mat("Mat_BlueTerminal", (0.16, 0.44, 0.88), metallic=0.38, roughness=0.38)

    # 1. Waterproof Cast-Iron Junction Box, Bolted Faceplate & Conduits (Mat_PartIron)
    bm_iron = bmesh.new()
    add_box(bm_iron, (0.0, 0.0, 0.0), (0.56, 0.14, 0.25))
    add_box(bm_iron, (0.0, -0.072, 0.0), (0.48, 0.018, 0.19))
    for cx in (-0.21, 0.21):
        for cz in (-0.07, 0.07):
            add_bolt(bm_iron, (cx, -0.086, cz), radius=0.014, height=0.012, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    # Protective metal collars around terminals & downward deck cable conduits
    for tx in (-0.15, 0.15):
        add_cyl(bm_iron, (tx, -0.080, 0.04), 0.052, 0.048, 0.032, segs=18, rot_euler=(math.pi * 0.5, 0.0, 0.0))
        add_pipe(bm_iron, (tx, -0.085, 0.00), (tx, -0.105, -0.07), 0.016, segs=12)
        add_pipe(bm_iron, (tx, -0.105, -0.07), (tx, -0.060, -0.14), 0.016, segs=12)
    create_part_mesh("TerminalBlock_Housing", bm_iron, mat_iron, smooth=False, bevel_width=0.006)

    # 2. Brass Conduit Locknuts & Top Strain-Relief Bushings (Mat_PartBrass)
    bm_brass = bmesh.new()
    for tx in (-0.15, 0.15):
        add_cyl(bm_brass, (tx, -0.086, 0.00), 0.022, 0.022, 0.014, segs=6)
        add_cyl(bm_brass, (tx, 0.0, 0.132), 0.022, 0.020, 0.018, segs=6)
    create_part_mesh("TerminalBlock_Glands", bm_brass, mat_brass, smooth=False, bevel_width=0.0015)

    # 3. Independent Red (+X) & Blue (-X) Insulated Power Terminals
    bm_red = bmesh.new()
    add_cyl(bm_red, (0.15, -0.075, 0.04), 0.034, 0.034, 0.070, segs=16, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    create_part_mesh("RedTerminal", bm_red, mat_red, smooth=True)

    bm_blue = bmesh.new()
    add_cyl(bm_blue, (-0.15, -0.075, 0.04), 0.034, 0.034, 0.070, segs=16, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    create_part_mesh("BlueTerminal", bm_blue, mat_blue, smooth=True)

    blend_path = os.path.join(SCRIPT_DIR, "terminal_power_block.blend")
    obj_path = os.path.join(SCRIPT_DIR, "terminal_power_block.obj")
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

    total_tris = sum(
        sum(max(0, len(p.vertices) - 2) for p in o.data.polygons)
        for o in bpy.context.scene.objects if o.type == 'MESH'
    )
    print(f"[CommonPart] Built terminal_power_block.blend & .obj (tris={total_tris})")
    render_part_preview((0.52, -0.72, 0.30), (0.0, -0.04, 0.0), os.path.join(SCRIPT_DIR, "preview_terminal_power_block.png"))


if __name__ == "__main__":
    build_terminal_power_block()
