import bpy
import bmesh
import math
import os
from mathutils import Vector, Matrix, Euler

OUT_DIR = r"C:\Users\77578\.gemini\antigravity\scratch\Industrial Raft\assets\models\items"
os.makedirs(OUT_DIR, exist_ok=True)


def clear_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def make_mat(name, color, metallic=0.2, roughness=0.5):
    mat = bpy.data.materials.new(name=name)
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes.get("Principled BSDF")
    if bsdf:
        bsdf.inputs["Base Color"].default_value = (*color, 1.0)
        bsdf.inputs["Metallic"].default_value = metallic
        bsdf.inputs["Roughness"].default_value = roughness
    return mat


def finalize_and_export(name, bm, mat, filename, smooth=False, bevel_width=0.0):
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
        mod.segments = 2
        mod.limit_method = 'ANGLE'
        mod.angle_limit = math.radians(32)
        bpy.context.view_layer.objects.active = obj
        bpy.ops.object.modifier_apply(modifier="Bevel")

    if smooth:
        for poly in obj.data.polygons:
            poly.use_smooth = True

    out_path = os.path.join(OUT_DIR, filename)
    bpy.ops.wm.obj_export(
        filepath=out_path,
        export_selected_objects=False,
        export_triangulated_mesh=True,
        export_normals=True,
        export_uv=False,
        export_materials=True,
        forward_axis='NEGATIVE_Z',
        up_axis='Y',
    )
    obj.data.calc_loop_triangles()
    print(f"[IndustrialItems] Exported {filename} ({len(obj.data.loop_triangles)} tris)")


def add_trapezoid(bm, center, bottom_size, top_size, height):
    bx, by = bottom_size[0] * 0.5, bottom_size[1] * 0.5
    tx, ty = top_size[0] * 0.5, top_size[1] * 0.5
    hz = height * 0.5
    mat = Matrix.Translation(Vector(center))
    pts = [
        (-bx, -by, -hz), (bx, -by, -hz), (bx, by, -hz), (-bx, by, -hz),
        (-tx, -ty,  hz), (tx, -ty,  hz), (tx, ty,  hz), (-tx, ty,  hz),
    ]
    verts = [bm.verts.new(mat @ Vector(p)) for p in pts]
    for f in [(0, 3, 2, 1), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)]:
        bm.faces.new([verts[idx] for idx in f])


def add_box(bm, center, size, rot_euler=(0, 0, 0)):
    mat = (
        Matrix.Translation(Vector(center))
        @ Euler(rot_euler, 'XYZ').to_matrix().to_4x4()
        @ Matrix.Diagonal((size[0], size[1], size[2], 1.0))
    )
    bmesh.ops.create_cube(bm, size=1.0, matrix=mat)


def add_cyl(bm, center, r1, r2, depth, segs=14, rot_euler=(0, 0, 0)):
    mat = Matrix.Translation(Vector(center)) @ Euler(rot_euler, 'XYZ').to_matrix().to_4x4()
    bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=segs, radius1=r1, radius2=r2, depth=depth, matrix=mat)


def add_ico(bm, center, radius, subdiv=1, scale=(1, 1, 1), rot_euler=(0, 0, 0)):
    mat = (
        Matrix.Translation(Vector(center))
        @ Euler(rot_euler, 'XYZ').to_matrix().to_4x4()
        @ Matrix.Diagonal((scale[0], scale[1], scale[2], 1.0))
    )
    bmesh.ops.create_icosphere(bm, subdivisions=subdiv, radius=radius, matrix=mat)


def build_all_items():
    # 1. Standard Single Industrial Ingot (bottom at Z=0, fits 0.64m conveyor cleanly!)
    #    Dimensions: 0.22m (X) x 0.36m (Y) x 0.11m (Z)
    clear_scene()
    bm = bmesh.new()
    add_trapezoid(bm, (0, 0, 0.055), (0.21, 0.35), (0.15, 0.29), 0.11)
    # Recessed top stamp groove detail
    add_box(bm, (0, 0, 0.106), (0.09, 0.19, 0.012))
    finalize_and_export("Item_Ingot", bm, make_mat("Mat_Item", (0.76, 0.80, 0.85), 0.86, 0.26), "item_ingot.obj", smooth=False, bevel_width=0.008)

    # 2. Standard Single Glass Block / Pane Stack (bottom at Z=0)
    #    Dimensions: 0.26m x 0.26m x 0.10m
    clear_scene()
    bm = bmesh.new()
    add_box(bm, (0, 0, 0.050), (0.25, 0.25, 0.10))
    finalize_and_export("Item_Glass", bm, make_mat("Mat_Item", (0.58, 0.86, 0.94), 0.08, 0.12), "item_glass.obj", smooth=False, bevel_width=0.010)

    # 3. Standard Raw Ore Cluster (bottom at Z=0, footprint ~ 0.34m)
    clear_scene()
    bm = bmesh.new()
    add_ico(bm, (-0.06, -0.04, 0.095), 0.11, subdiv=1, scale=(1.15, 0.92, 0.86), rot_euler=(0.3, 0.5, 0.2))
    add_ico(bm, ( 0.08,  0.04, 0.085), 0.10, subdiv=1, scale=(0.95, 1.12, 0.82), rot_euler=(0.8, 0.2, 0.9))
    add_ico(bm, ( 0.01, -0.09, 0.075), 0.08, subdiv=1, scale=(1.05, 0.88, 0.92), rot_euler=(0.1, 1.1, 0.4))
    finalize_and_export("Item_Ore", bm, make_mat("Mat_Item", (0.48, 0.50, 0.54), 0.45, 0.65), "item_ore.obj", smooth=False)

    # 4. Standard Ore Dust / Sand Pile (bottom at Z=0, footprint ~ 0.36m)
    clear_scene()
    bm = bmesh.new()
    add_cyl(bm, (0, 0, 0.08), 0.19, 0.04, 0.16, segs=14)
    add_ico(bm, ( 0.05, -0.04, 0.07), 0.08, subdiv=1, scale=(1.25, 1.1, 0.65))
    add_ico(bm, (-0.06,  0.05, 0.06), 0.07, subdiv=1, scale=(1.2, 1.2, 0.60))
    finalize_and_export("Item_Dust", bm, make_mat("Mat_Item", (0.62, 0.58, 0.48), 0.20, 0.85), "item_dust.obj", smooth=False)

    # 5. Standard Wet Slurry Clump (bottom at Z=0, footprint ~ 0.36m)
    clear_scene()
    bm = bmesh.new()
    add_cyl(bm, (0, 0, 0.045), 0.19, 0.16, 0.09, segs=16)
    add_ico(bm, (-0.05,  0.03, 0.085), 0.085, subdiv=2, scale=(1.25, 1.0, 0.58))
    add_ico(bm, ( 0.06, -0.04, 0.080), 0.075, subdiv=2, scale=(1.1, 1.25, 0.52))
    finalize_and_export("Item_Slurry", bm, make_mat("Mat_Item", (0.26, 0.30, 0.34), 0.15, 0.22), "item_slurry.obj", smooth=True)

    # 6. Standard Electrolytic Crystal Cluster (bottom at Z=0, height ~ 0.26m)
    clear_scene()
    bm = bmesh.new()
    for pos, r1, r2, h, rot in [
        (( 0.00,  0.00, 0.12), 0.042, 0.014, 0.24, ( 0.08,  0.12, 0.2)),
        ((-0.07, -0.04, 0.09), 0.035, 0.012, 0.19, (-0.35, -0.22, 0.8)),
        (( 0.07, -0.03, 0.10), 0.036, 0.012, 0.20, ( 0.30, -0.28, 1.5)),
        (( 0.04,  0.07, 0.09), 0.032, 0.010, 0.18, (-0.25,  0.34, 2.2)),
        ((-0.06,  0.06, 0.08), 0.030, 0.010, 0.17, ( 0.22,  0.30, 0.5)),
    ]:
        add_cyl(bm, pos, r1, r2, h, segs=6, rot_euler=rot)
    finalize_and_export("Item_Crystal", bm, make_mat("Mat_Item", (0.78, 0.84, 0.92), 0.78, 0.20), "item_crystal.obj", smooth=False)

    print("[IndustrialItems] All 6 standalone item OBJs exported successfully.")


if __name__ == "__main__":
    build_all_items()
