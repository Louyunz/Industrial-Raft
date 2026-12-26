"""
Shared Blender 5.x modeling, material, Contact AO bake, and OBJ export helpers
for Industrial Raft's Digital Storage (ME) 3D assets.

Coordinate convention (ObjMeshLoader.cs + obj_export NEGATIVE_Z/Y):
  Blender (bx, by, bz) -> Unity (-bx, bz, -by)
  Unity   (ux, uy, uz) -> Blender (-ux, -uz, uy)
"""

import math
import os
import time
import bpy
import bmesh
from mathutils import Vector, Matrix, Euler


def u2b(ux, uy, uz):
    """Convert Unity local position (x, y, z) to Blender (x, y, z)."""
    return Vector((-float(ux), -float(uz), float(uy)))


def usize_to_b(sx, sy, sz):
    """Convert Unity box extents (sx, sy, sz) to Blender (bx, by, bz)."""
    return (float(sx), float(sz), float(sy))


def clear_scene():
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


def srgb_to_lin_ch(c):
    c = max(0.0, min(1.0, float(c)))
    return c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4


def srgb_rgba(rgb, a=1.0):
    return (srgb_to_lin_ch(rgb[0]), srgb_to_lin_ch(rgb[1]), srgb_to_lin_ch(rgb[2]), float(a))


def make_mat(name, base_color, metallic=0.35, roughness=0.45, emission=None, emission_strength=0.0, alpha=1.0):
    existing = bpy.data.materials.get(name)
    if existing is not None:
        return existing
    mat = bpy.data.materials.new(name=name)
    mat.use_nodes = True
    bsdf = next((n for n in mat.node_tree.nodes if n.type == "BSDF_PRINCIPLED"), None)
    if bsdf is not None:
        bsdf.inputs["Base Color"].default_value = srgb_rgba(base_color, alpha)
        bsdf.inputs["Metallic"].default_value = float(metallic)
        bsdf.inputs["Roughness"].default_value = float(roughness)
        if "Alpha" in bsdf.inputs:
            bsdf.inputs["Alpha"].default_value = float(alpha)
        if emission is not None and "Emission Color" in bsdf.inputs:
            bsdf.inputs["Emission Color"].default_value = srgb_rgba(emission, 1.0)
            if "Emission Strength" in bsdf.inputs:
                bsdf.inputs["Emission Strength"].default_value = float(emission_strength)
    return mat


def unity_rot_matrix_b(ux_deg=0.0, uy_deg=0.0, uz_deg=0.0):
    """Build a 4x4 Blender rotation matrix equivalent to Unity Euler(ux, uy, uz)."""
    # Unity left-handed -> Blender right-handed basis change P maps (ux,uy,uz) -> (-ux,-uz,uy)
    P = Matrix((
        (-1.0,  0.0,  0.0, 0.0),
        ( 0.0,  0.0, -1.0, 0.0),
        ( 0.0,  1.0,  0.0, 0.0),
        ( 0.0,  0.0,  0.0, 1.0),
    ))
    rx = Matrix.Rotation(math.radians(ux_deg), 4, 'X')
    ry = Matrix.Rotation(math.radians(uy_deg), 4, 'Y')
    rz = Matrix.Rotation(math.radians(uz_deg), 4, 'Z')
    # Unity applies Z, then X, then Y (Y*X*Z in column-vector math, with LH sign flip for matrix)
    u_rot = ry @ rx @ rz
    return P @ u_rot @ P.transposed()


def add_box_u(bm, center_u, size_u, bevel=0.008, bevel_segs=2, rot_u=(0.0, 0.0, 0.0), pivot_u=None):
    res = bmesh.ops.create_cube(bm, size=1.0)
    verts = res["verts"]
    sb = usize_to_b(*size_u)
    scale_m = Matrix.Diagonal((sb[0], sb[1], sb[2], 1.0))
    if pivot_u is not None:
        rel_b = u2b(center_u[0], center_u[1], center_u[2])
        piv_b = u2b(*pivot_u)
        rot_m = unity_rot_matrix_b(*rot_u)
        mat = Matrix.Translation(piv_b) @ rot_m @ Matrix.Translation(rel_b) @ scale_m
    else:
        rot_m = unity_rot_matrix_b(*rot_u)
        mat = Matrix.Translation(u2b(*center_u)) @ rot_m @ scale_m
    bmesh.ops.transform(bm, matrix=mat, verts=verts)
    if bevel > 0.0:
        vset = set(verts)
        edges = [e for e in bm.edges if e.verts[0] in vset and e.verts[1] in vset]
        if edges:
            bmesh.ops.bevel(bm, geom=edges, offset=bevel, segments=bevel_segs, affect='EDGES', clamp_overlap=True)
    return verts


def add_cyl_u(bm, center_u, r1, r2, height, segs=20, axis_u='Y', rot_u=(0.0, 0.0, 0.0), pivot_u=None):
    """Add cylinder centered at center_u with cylinder axis along Unity X, Y, or Z."""
    axis_rot = Matrix.Identity(4)
    if axis_u == 'X':
        axis_rot = Matrix.Rotation(math.pi * 0.5, 4, 'Y')
    elif axis_u == 'Z':
        axis_rot = Matrix.Rotation(math.pi * 0.5, 4, 'X')

    if pivot_u is not None:
        mat = Matrix.Translation(u2b(*pivot_u)) @ unity_rot_matrix_b(*rot_u) @ Matrix.Translation(u2b(center_u[0], center_u[1], center_u[2])) @ axis_rot
    else:
        mat = Matrix.Translation(u2b(*center_u)) @ unity_rot_matrix_b(*rot_u) @ axis_rot

    res = bmesh.ops.create_cone(
        bm,
        cap_ends=True,
        cap_tris=False,
        segments=segs,
        radius1=float(r1),
        radius2=float(r2),
        depth=float(height),
        matrix=mat,
    )
    return res["verts"]


def add_sphere_u(bm, center_u, radius, segs=18, rings=12):
    mat = Matrix.Translation(u2b(*center_u))
    res = bmesh.ops.create_uvsphere(bm, u_segments=segs, v_segments=rings, radius=float(radius), matrix=mat)
    return res["verts"]


def add_tube_u(bm, pts_u, radius, segs=10):
    if len(pts_u) < 2:
        return
    pts = [u2b(*p) for p in pts_u]
    rings = []
    prev_tan = (pts[1] - pts[0]).normalized()
    up_ref = Vector((1.0, 0.0, 0.0)) if abs(prev_tan.dot(Vector((0.0, 0.0, 1.0)))) > 0.92 else Vector((0.0, 0.0, 1.0))
    normal = prev_tan.cross(up_ref).normalized()
    binormal = prev_tan.cross(normal).normalized()

    for i, p in enumerate(pts):
        if i == 0:
            tan = (pts[1] - pts[0]).normalized()
        elif i == len(pts) - 1:
            tan = (pts[-1] - pts[-2]).normalized()
        else:
            tan = (pts[i + 1] - pts[i - 1]).normalized()
        if tan.length < 1e-6:
            tan = prev_tan
        if i > 0:
            q = prev_tan.rotation_difference(tan)
            normal = (q @ normal).normalized()
            binormal = tan.cross(normal).normalized()
        prev_tan = tan

        ring = []
        for j in range(segs):
            ang = 2.0 * math.pi * j / segs
            offset = (math.cos(ang) * normal + math.sin(ang) * binormal) * radius
            ring.append(bm.verts.new(p + offset))
        rings.append(ring)

    for i in range(len(rings) - 1):
        r0 = rings[i]
        r1 = rings[i + 1]
        for j in range(segs):
            jn = (j + 1) % segs
            bm.faces.new((r0[j], r1[j], r1[jn], r0[jn]))
    bm.faces.new(list(reversed(rings[0])))
    bm.faces.new(rings[-1])


def add_bolt_u(bm, center_u, radius=0.014, depth=0.016, axis_u='Z', rot_u=(0.0, 0.0, 0.0), pivot_u=None):
    return add_cyl_u(bm, center_u, radius, radius, depth, segs=6, axis_u=axis_u, rot_u=rot_u, pivot_u=pivot_u)


def add_power_posts_u(bm_red, bm_blue, bm_brass, x_offset, y_base, z_pos):
    for sx, bm_ins in ((-1.0, bm_red), (1.0, bm_blue)):
        px = sx * x_offset
        add_cyl_u(bm_ins, (px, y_base + 0.042, z_pos), 0.044, 0.038, 0.084, segs=16, axis_u='Y')
        add_cyl_u(bm_ins, (px, y_base + 0.018, z_pos), 0.052, 0.052, 0.030, segs=16, axis_u='Y')
        add_cyl_u(bm_brass, (px, y_base + 0.105, z_pos), 0.022, 0.022, 0.048, segs=6, axis_u='Y')
        add_cyl_u(bm_brass, (px, y_base + 0.132, z_pos), 0.030, 0.030, 0.016, segs=12, axis_u='Y')


def finalize_obj(name, bm, mat, bucket, smooth=False):
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.data.materials.append(mat)
    for p in obj.data.polygons:
        p.use_smooth = bool(smooth)
    bucket.append(obj)
    return obj


def bake_contact_ao(ao_objs, bake_mats, out_ao_path, res=512, samples=16):
    if not ao_objs:
        return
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
        margin=0.002,
        shape_method='CONCAVE',
    )
    bpy.ops.object.mode_set(mode='OBJECT')

    scene = bpy.context.scene
    scene.render.engine = 'CYCLES'
    scene.cycles.device = 'CPU'
    scene.cycles.samples = int(samples)
    scene.cycles.use_denoising = False

    ao_img = bpy.data.images.new(os.path.splitext(os.path.basename(out_ao_path))[0], width=res, height=res, alpha=False)
    ao_img.colorspace_settings.name = 'Non-Color'
    temp_nodes = []
    for mat in bake_mats:
        if mat is None:
            continue
        if not mat.use_nodes:
            mat.use_nodes = True
        nt = mat.node_tree
        tex_node = nt.nodes.new("ShaderNodeTexImage")
        tex_node.image = ao_img
        nt.nodes.active = tex_node
        temp_nodes.append((nt, tex_node))

    bpy.ops.object.select_all(action='DESELECT')
    for o in ao_objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = ao_objs[0]

    bpy.ops.object.bake(type='AO', margin=4, margin_type='ADJACENT_FACES', use_clear=True)
    ao_img.filepath_raw = out_ao_path
    ao_img.file_format = 'PNG'
    ao_img.save()

    for nt, tn in temp_nodes:
        nt.nodes.remove(tn)
    print(f"[ME AO] Baked {res}px AO in {time.time() - t0:.2f}s -> {out_ao_path}")


def export_blend_and_obj(out_blend, out_obj, runtime_objs, icon_only_objs=None):
    bpy.ops.wm.save_as_mainfile(filepath=out_blend)

    bpy.ops.object.select_all(action='DESELECT')
    for o in runtime_objs:
        if o is not None:
            o.select_set(True)
    bpy.ops.wm.obj_export(
        filepath=out_obj,
        export_selected_objects=True,
        export_uv=True,
        export_normals=True,
        export_materials=True,
        export_triangulated_mesh=True,
        forward_axis='NEGATIVE_Z',
        up_axis='Y',
    )
    print(f"[ME Export] {len(runtime_objs)} runtime parts -> {out_obj} (icon_only={len(icon_only_objs or [])})")
