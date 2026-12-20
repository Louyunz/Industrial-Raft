import bpy
import bmesh
import math
import os
import random
from mathutils import Vector, Matrix, Euler, noise

COMMON_PARTS_DIR = os.path.dirname(os.path.abspath(__file__))


def clear_scene():
    """Clear all objects and data blocks without unloading built-in render engines (Cycles)."""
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


def _s2l(c):
    c = max(0.0, min(1.0, float(c)))
    return c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4


def srgb_rgba(rgb, a=1.0):
    return (_s2l(rgb[0]), _s2l(rgb[1]), _s2l(rgb[2]), a)


def make_preview_mat(name, color_srgb, metallic=0.4, roughness=0.5):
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
    return mat


def add_box(bm, center, size, rot_euler=(0, 0, 0)):
    sx, sy, sz = size
    mat = (
        Matrix.Translation(Vector(center))
        @ Euler(rot_euler, 'XYZ').to_matrix().to_4x4()
        @ Matrix.Diagonal((sx, sy, sz, 1.0))
    )
    bmesh.ops.create_cube(bm, size=1.0, matrix=mat)


def add_cyl(bm, center, r1, r2, depth, segs=16, rot_euler=(0, 0, 0)):
    mat = Matrix.Translation(Vector(center)) @ Euler(rot_euler, 'XYZ').to_matrix().to_4x4()
    bmesh.ops.create_cone(
        bm, cap_ends=True, cap_tris=False, segments=segs,
        radius1=r1, radius2=r2, depth=depth, matrix=mat,
    )


def add_bolt(bm, center, radius=0.016, height=0.014, rot_euler=(0, 0, 0)):
    """Chunky 6-sided industrial hex bolt/rivet head."""
    add_cyl(bm, center, radius, radius * 0.92, height, segs=6, rot_euler=rot_euler)


def add_hollow_ring_y(bm, center, r_outer, r_inner, thickness, segs=28):
    cx, cy, cz = center
    y0, y1 = cy - thickness * 0.5, cy + thickness * 0.5
    o0, o1, i0, i1 = [], [], [], []
    for k in range(segs):
        ang = 2.0 * math.pi * k / segs
        ca, sa = math.cos(ang), math.sin(ang)
        o0.append(bm.verts.new((cx + r_outer * ca, y0, cz + r_outer * sa)))
        o1.append(bm.verts.new((cx + r_outer * ca, y1, cz + r_outer * sa)))
        i0.append(bm.verts.new((cx + r_inner * ca, y0, cz + r_inner * sa)))
        i1.append(bm.verts.new((cx + r_inner * ca, y1, cz + r_inner * sa)))
    for k in range(segs):
        n = (k + 1) % segs
        bm.faces.new((o0[k], o0[n], o1[n], o1[k]))
        bm.faces.new((i0[n], i0[k], i1[k], i1[n]))
        bm.faces.new((o1[k], o1[n], i1[n], i1[k]))
        bm.faces.new((i0[k], i0[n], o0[n], o0[k]))


def add_hollow_ring_z(bm, center, r_outer, r_inner, height, segs=28):
    cx, cy, cz = center
    z0, z1 = cz - height * 0.5, cz + height * 0.5
    o0, o1, i0, i1 = [], [], [], []
    for k in range(segs):
        ang = 2.0 * math.pi * k / segs
        ca, sa = math.cos(ang), math.sin(ang)
        o0.append(bm.verts.new((cx + r_outer * ca, cy + r_outer * sa, z0)))
        o1.append(bm.verts.new((cx + r_outer * ca, cy + r_outer * sa, z1)))
        i0.append(bm.verts.new((cx + r_inner * ca, cy + r_inner * sa, z0)))
        i1.append(bm.verts.new((cx + r_inner * ca, cy + r_inner * sa, z1)))
    for k in range(segs):
        n = (k + 1) % segs
        bm.faces.new((o0[k], o0[n], o1[n], o1[k]))
        bm.faces.new((i0[n], i0[k], i1[k], i1[n]))
        bm.faces.new((o1[k], o1[n], i1[n], i1[k]))
        bm.faces.new((i0[k], i0[n], o0[n], o0[k]))


def add_hollow_duct_x(bm, x_min, x_max, cy, z_floor, inner_w, clear_h, wall_t):
    length = x_max - x_min
    cx = (x_min + x_max) * 0.5
    add_box(bm, (cx, cy, z_floor - wall_t * 0.5), (length, inner_w + wall_t * 2.0, wall_t))
    add_box(bm, (cx, cy, z_floor + clear_h + wall_t * 0.5), (length, inner_w + wall_t * 2.0, wall_t))
    side_z = z_floor + clear_h * 0.5
    add_box(bm, (cx, cy - inner_w * 0.5 - wall_t * 0.5, side_z), (length, wall_t, clear_h))
    add_box(bm, (cx, cy + inner_w * 0.5 + wall_t * 0.5, side_z), (length, wall_t, clear_h))


def create_part_mesh(name, bm, mat, smooth=False, bevel_width=0.0, bevel_segments=2):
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
        mod.segments = bevel_segments
        mod.limit_method = 'ANGLE'
        mod.angle_limit = math.radians(32)
        mod.use_clamp_overlap = True
        bpy.context.view_layer.objects.active = obj
        bpy.ops.object.modifier_apply(modifier="Bevel")

    if smooth:
        for poly in obj.data.polygons:
            poly.use_smooth = True

    return obj


def render_part_preview(cam_loc, target_loc, out_path, res=(960, 720)):
    scene = bpy.context.scene
    scene.render.engine = 'BLENDER_EEVEE'
    scene.render.resolution_x = res[0]
    scene.render.resolution_y = res[1]
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = 'PNG'
    scene.render.filepath = out_path

    if scene.world is None:
        scene.world = bpy.data.worlds.new("PartPreviewWorld")
    scene.world.use_nodes = True
    bg = next((n for n in scene.world.node_tree.nodes if n.type == 'BACKGROUND'), None)
    if bg:
        bg.inputs[0].default_value = (0.14, 0.20, 0.26, 1.0)
        bg.inputs[1].default_value = 0.90

    lights = []
    for lname, lloc, lrot, energy, lcol in [
        ("PartKey", (3.0, -3.5, 4.0), (math.radians(48), 0.0, math.radians(38)), 3.4, (1.0, 0.96, 0.90)),
        ("PartFill", (-3.5, -2.0, 2.5), (math.radians(55), 0.0, math.radians(-55)), 1.4, (0.76, 0.88, 1.0)),
        ("PartRim", (0.0, 4.0, 3.0), (math.radians(130), 0.0, 0.0), 1.3, (0.96, 0.92, 0.86)),
    ]:
        ldata = bpy.data.lights.new(lname, type='SUN')
        ldata.energy = energy
        ldata.color = lcol
        lobj = bpy.data.objects.new(lname, ldata)
        bpy.context.collection.objects.link(lobj)
        lobj.location = Vector(lloc)
        lobj.rotation_euler = Euler(lrot, 'XYZ')
        lights.append((lobj, ldata))

    cam_data = bpy.data.cameras.new("PartPreviewCam")
    cam_data.lens = 45.0
    cam_obj = bpy.data.objects.new("PartPreviewCam", cam_data)
    bpy.context.collection.objects.link(cam_obj)
    cam_obj.location = Vector(cam_loc)
    direction = Vector(target_loc) - cam_obj.location
    cam_obj.rotation_euler = direction.to_track_quat('-Z', 'Y').to_euler()
    scene.camera = cam_obj

    bpy.ops.render.render(write_still=True)

    bpy.data.objects.remove(cam_obj, do_unlink=True)
    bpy.data.cameras.remove(cam_data, do_unlink=True)
    for lobj, ldata in lights:
        bpy.data.objects.remove(lobj, do_unlink=True)
        bpy.data.lights.remove(ldata, do_unlink=True)


# Moving-part rig specifications for reusable instruments (in part local space)
# Each entry: (anim_kind, [sub_obj_names], local_pivot, local_axis)
INSTRUMENT_RIG_SPECS = {
    "meter_power_square.blend": [
        ("PowerNeedle", ["PowerMeter_Needle"], (0.0, -0.0175, -0.030), (0.0, -1.0, 0.0)),
    ],
    "gauge_round_analog.blend": [
        ("RoundNeedle", ["RoundGauge_Needle"], (0.0, -0.0295, 0.0), (0.0, -1.0, 0.0)),
    ],
    "switch_knife_breaker.blend": [
        ("KnifeBreaker", ["Breaker_ThrowArms", "Breaker_RedGrip"], (0.0, -0.036, -0.010), (-1.0, 0.0, 0.0)),
    ],
    "switch_rotary_selector.blend": [
        ("RotarySwitch", ["RotarySwitch_Knob"], (0.0, -0.029, 0.0), (0.0, -1.0, 0.0)),
    ],
    "btn_emergency_stop.blend": [
        ("EStopButton", ["EStop_MushroomCap"], (0.0, -0.055, 0.0), (0.0, 1.0, 0.0)),
    ],
    "btn_push_pair.blend": [
        ("StartButton", ["PushPair_StartGreen"], (0.0, -0.027, 0.030), (0.0, 1.0, 0.0)),
        ("StopButton", ["PushPair_StopRed"], (0.0, -0.030, -0.030), (0.0, 1.0, 0.0)),
    ],
}


def blender_to_unity_pos(v):
    """Blender (bx, by, bz) -> Unity (-bx, bz, -by) matching ObjMeshLoader."""
    return (-float(v.x), float(v.z), -float(v.y))


def blender_to_unity_dir(v):
    """Blender direction (dx, dy, dz) -> normalized Unity direction (-dx, dz, -dy)."""
    u = Vector((-float(v.x), float(v.z), -float(v.y)))
    if u.length > 1e-6:
        u.normalize()
    return (u.x, u.y, u.z)


def write_instrument_manifest(out_path, rig_entries):
    """
    Write lightweight line-based Unity instrument animation manifest:
      kind|partName1,partName2|px,py,pz|ax,ay,az
    """
    with open(out_path, "w", encoding="utf-8") as f:
        f.write("# IndustrialRaft Instrument Animation Manifest (Unity local space)\n")
        f.write("# format: kind|partNames|pivotX,pivotY,pivotZ|axisX,axisY,axisZ\n")
        for entry in rig_entries:
            kind = entry["kind"]
            parts_csv = ",".join(entry["parts"])
            p = entry["pivot"]
            a = entry["axis"]
            f.write(
                f"{kind}|{parts_csv}|{p[0]:.5f},{p[1]:.5f},{p[2]:.5f}|{a[0]:.5f},{a[1]:.5f},{a[2]:.5f}\n"
            )


def apply_stylized_distortion(
    objs,
    distort=0.6,
    seed=0,
    pin_plane="back",
    roll_deg=None,
    rigid_objs=None,
):
    """
    Apply coherent, deterministic Raft-style hand-crafted scrap-metal distortion
    to a group of mesh objects in their shared local coordinate space.
    Objects listed in `rigid_objs` receive ONLY the rigid mounting-plane roll_mat
    (no nonlinear warp) so moving needles/knobs/levers stay true to their pivot axis.
    Returns the applied 3x3 roll_mat so callers can transform local pivot/axis vectors.
    """
    if distort <= 1e-4 or not objs:
        return Matrix.Identity(3)

    rng = random.Random(int(seed) * 7919 + 131)
    rigid_set = set(rigid_objs) if rigid_objs else set()

    # 1. Compute combined bounding box of all sub-objects in local space
    min_v = Vector((1e9, 1e9, 1e9))
    max_v = Vector((-1e9, -1e9, -1e9))
    for obj in objs:
        for v in obj.data.vertices:
            co = v.co
            if co.x < min_v.x: min_v.x = co.x
            if co.y < min_v.y: min_v.y = co.y
            if co.z < min_v.z: min_v.z = co.z
            if co.x > max_v.x: max_v.x = co.x
            if co.y > max_v.y: max_v.y = co.y
            if co.z > max_v.z: max_v.z = co.z

    size = max_v - min_v
    span = max(size.x, size.y, size.z, 0.05)
    center = (min_v + max_v) * 0.5

    noise_off = Vector((
        rng.uniform(-40.0, 40.0),
        rng.uniform(-40.0, 40.0),
        rng.uniform(-40.0, 40.0),
    ))
    taper_x = rng.uniform(-0.045, 0.045) * distort
    taper_z = rng.uniform(-0.045, 0.045) * distort
    skew_xz = rng.uniform(-0.032, 0.032) * distort
    skew_zx = rng.uniform(-0.025, 0.025) * distort
    warp_amp = span * 0.018 * distort
    noise_freq = 2.4 / span

    if roll_deg is None:
        roll_rad = math.radians(rng.uniform(-2.2, 2.2) * distort)
    else:
        roll_rad = math.radians(roll_deg)

    if pin_plane == "back":
        roll_mat = Euler((0.0, roll_rad, 0.0), 'XYZ').to_matrix()
    elif pin_plane == "bottom":
        roll_mat = Euler((0.0, 0.0, roll_rad), 'XYZ').to_matrix()
    else:
        roll_mat = Euler((roll_rad * 0.5, roll_rad, roll_rad * 0.5), 'XYZ').to_matrix()

    for obj in objs:
        mesh = obj.data
        is_rigid = obj in rigid_set
        for v in mesh.vertices:
            p = v.co.copy()
            if not is_rigid:
                rel = p - center
                nx = rel.x / max(size.x * 0.5, 1e-4)
                nz = rel.z / max(size.z * 0.5, 1e-4)

                if pin_plane == "back":
                    pin_w = min(1.0, abs(p.y) / max(size.y * 0.25, 0.006))
                    p.x += rel.x * (nz * taper_x) + rel.z * skew_xz
                    p.z += rel.z * (nx * taper_z) + rel.x * skew_zx
                elif pin_plane == "bottom":
                    pin_w = min(1.0, max(0.0, p.z - min_v.z) / max(size.z * 0.20, 0.015))
                    p.x += (rel.x * (nz * taper_x) + rel.z * skew_xz) * pin_w
                    p.y += (rel.y * (nz * taper_z) + rel.z * skew_zx) * pin_w
                else:
                    pin_w = 1.0
                    p.x += rel.x * (nz * taper_x) + rel.z * skew_xz
                    p.z += rel.z * (nx * taper_z) + rel.x * skew_zx

                nv = noise.noise_vector(p * noise_freq + noise_off)
                if pin_plane == "back":
                    p.x += nv.x * warp_amp
                    p.y += nv.y * warp_amp * 0.65 * pin_w
                    p.z += nv.z * warp_amp
                elif pin_plane == "bottom":
                    p.x += nv.x * warp_amp * pin_w
                    p.y += nv.y * warp_amp * pin_w
                    p.z += nv.z * warp_amp * 0.65 * pin_w
                else:
                    p += nv * warp_amp

            p = roll_mat @ p
            v.co = p

        mesh.update()

    return roll_mat


def append_common_part(
    blend_filename,
    name_prefix,
    location=(0.0, 0.0, 0.0),
    rotation_euler=(0.0, 0.0, 0.0),
    scale=(1.0, 1.0, 1.0),
    material_remap=None,
    fallback_mat=None,
    distort=0.0,
    seed=0,
    pin_plane="back",
    rig_out=None,
    unbaked_mat_names=None,
):
    """
    Append all mesh objects from a reusable .blend asset in common_parts/,
    optionally apply seeded Raft-style procedural distortion in local space,
    bake their placement transform, remap material slots, and optionally record
    Unity-space animation rig pivots into `rig_out`.

    If `unbaked_mat_names` is provided (e.g. {'Mat_StatusLed', 'Mat_ProgressBar', ...}),
    returns `(bake_objs, dynamic_objs)` tuple; otherwise returns `imported` list.
    """
    blend_path = os.path.join(COMMON_PARTS_DIR, blend_filename)
    if not os.path.exists(blend_path):
        raise FileNotFoundError(f"Common part blend not found: {blend_path}")

    with bpy.data.libraries.load(blend_path, link=False) as (data_from, data_to):
        data_to.objects = list(data_from.objects)

    xf = (
        Matrix.Translation(Vector(location))
        @ Euler(rotation_euler, 'XYZ').to_matrix().to_4x4()
        @ Matrix.Diagonal((scale[0], scale[1], scale[2], 1.0))
    )

    rig_specs = INSTRUMENT_RIG_SPECS.get(blend_filename, [])
    moving_orig_names = set()
    for _, part_names, _, _ in rig_specs:
        for pn in part_names:
            moving_orig_names.add(pn)

    imported = []
    orig_name_map = {}
    rigid_objs = []
    for obj in data_to.objects:
        if obj is None or obj.type != 'MESH':
            if obj is not None:
                bpy.data.objects.remove(obj, do_unlink=True)
            continue

        bpy.context.collection.objects.link(obj)
        orig_name = obj.name.split(".")[0]
        obj.name = f"{name_prefix}_{orig_name}" if name_prefix else orig_name
        orig_name_map[orig_name] = obj

        if obj.matrix_world != Matrix.Identity(4):
            obj.data.transform(obj.matrix_world)
            obj.matrix_world = Matrix.Identity(4)

        if orig_name in moving_orig_names:
            rigid_objs.append(obj)

        imported.append(obj)

    roll_mat = Matrix.Identity(3)
    if distort > 1e-4 and imported:
        roll_mat = apply_stylized_distortion(
            imported, distort=distort, seed=seed, pin_plane=pin_plane, rigid_objs=rigid_objs
        )

    # Record Unity-space animation pivot & axis for any rigged sub-parts
    if rig_out is not None and rig_specs:
        xf_rot = xf.to_3x3()
        for kind, part_names, loc_piv, loc_axis in rig_specs:
            resolved_names = [orig_name_map[pn].name for pn in part_names if pn in orig_name_map]
            if not resolved_names:
                continue
            piv_world = xf @ (roll_mat @ Vector(loc_piv))
            axis_world = xf_rot @ (roll_mat @ Vector(loc_axis))
            rig_out.append({
                "kind": kind,
                "parts": resolved_names,
                "pivot": blender_to_unity_pos(piv_world),
                "axis": blender_to_unity_dir(axis_world),
            })

    bake_list = []
    dynamic_list = []
    unbaked_set = set(unbaked_mat_names) if unbaked_mat_names else None

    for obj in imported:
        obj.data.transform(xf)
        obj.matrix_world = Matrix.Identity(4)

        is_dynamic = False
        if material_remap:
            for slot_idx in range(len(obj.data.materials)):
                src_mat = obj.data.materials[slot_idx]
                src_name = src_mat.name.split(".")[0] if src_mat else ""
                if unbaked_set and src_name in unbaked_set:
                    is_dynamic = True
                if src_name in material_remap:
                    obj.data.materials[slot_idx] = material_remap[src_name]
                elif fallback_mat is not None:
                    obj.data.materials[slot_idx] = fallback_mat

        if unbaked_set is not None:
            if is_dynamic:
                dynamic_list.append(obj)
            else:
                bake_list.append(obj)

    if unbaked_set is not None:
        return bake_list, dynamic_list
    return imported
