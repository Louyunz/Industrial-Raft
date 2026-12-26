import bpy
import bmesh
import math
import os
import time
from mathutils import Vector, Matrix, Euler

REPO_ROOT = r"C:\Users\77578\.gemini\antigravity\scratch\Industrial Raft"
OUT_SHORT = os.path.join(REPO_ROOT, "assets", "models", "sloped_roof_door")
OUT_TALL = os.path.join(REPO_ROOT, "assets", "models", "sloped_roof_door_tall")
os.makedirs(OUT_SHORT, exist_ok=True)
os.makedirs(OUT_TALL, exist_ok=True)

# =============================================================================
# Verified vanilla Raft Wooden Roof (Block_Roof_Wood_Straight) dimensions
#   Width (Unity X)       : [-0.750m, +0.750m] (1.500m)
#   Side rails |ux|       : [0.660m, 0.750m] (0.090m wide)
#   Inner clear span ux   : [-0.660m, +0.660m] (1.320m)
#   Single bay rise/run   : Y=1.21m, Z=1.50m (L1 = 1.92720004m, theta = 38.8895 deg)
#   Tall (2-bay) rise/run : Y=2.42m, Z=3.00m (L2 = 3.85440008m)
#   Blender -> Unity      : (bx, by, bz) -> (-bx, bz, -by)
#   Inverse               : (ux, uy, uz) -> (-ux, -uz, uy)
#   Hinge axis offset     : (ux = +-0.660, n = +0.045)
# =============================================================================
SINGLE_RISE_Y = 1.21
SINGLE_RUN_Z = 1.50
SINGLE_LEN = math.hypot(SINGLE_RISE_Y, SINGLE_RUN_Z)  # 1.92720004
SIN_T = SINGLE_RISE_Y / SINGLE_LEN
COS_T = SINGLE_RUN_Z / SINGLE_LEN
SLOPE_ANGLE = math.atan2(SINGLE_RISE_Y, SINGLE_RUN_Z)
BAKE_RES = 1024


def sloped_pt(ux, u, n):
    uy = u * SIN_T + n * COS_T
    uz = u * COS_T - n * SIN_T
    return Vector((-ux, -uz, uy))


def sloped_frame_matrix(ux, u, n):
    """4x4 matrix in Blender space with local X=+ux, local Y=+u, local Z=+n."""
    pos = sloped_pt(ux, u, n)
    ex = Vector((-1.0, 0.0, 0.0))
    ey = Vector((0.0, -COS_T, SIN_T))
    ez = Vector((0.0, SIN_T, COS_T))
    # Right-handed check: ex x ey = (-1,0,0) x (0,-cos,sin) = (0, sin, cos) = ez!
    m = Matrix((
        (ex.x, ey.x, ez.x, pos.x),
        (ex.y, ey.y, ez.y, pos.y),
        (ex.z, ey.z, ez.z, pos.z),
        (0.0, 0.0, 0.0, 1.0),
    ))
    return m


def add_sloped_box(bm, ux0, ux1, u0, u1, n0, n1):
    cx = 0.5 * (ux0 + ux1)
    cu = 0.5 * (u0 + u1)
    cn = 0.5 * (n0 + n1)
    sx = abs(ux1 - ux0)
    su = abs(u1 - u0)
    sn = abs(n1 - n0)
    mat = sloped_frame_matrix(cx, cu, cn) @ Matrix.Diagonal((sx, su, sn, 1.0))
    bmesh.ops.create_cube(bm, size=1.0, matrix=mat)


def add_sloped_shingle(bm, ux0, ux1, u0, u1, n_bot_lo, n_top_lo, n_bot_hi, n_top_hi):
    """Overlapping tapered roof shingle plank in sloped coords (x, u, n)."""
    verts = [
        bm.verts.new(sloped_pt(ux0, u0, n_bot_lo)),
        bm.verts.new(sloped_pt(ux1, u0, n_bot_lo)),
        bm.verts.new(sloped_pt(ux1, u1, n_bot_hi)),
        bm.verts.new(sloped_pt(ux0, u1, n_bot_hi)),
        bm.verts.new(sloped_pt(ux0, u0, n_top_lo)),
        bm.verts.new(sloped_pt(ux1, u0, n_top_lo)),
        bm.verts.new(sloped_pt(ux1, u1, n_top_hi)),
        bm.verts.new(sloped_pt(ux0, u1, n_top_hi)),
    ]
    faces = [
        (0, 3, 2, 1),  # bottom (-n)
        (4, 5, 6, 7),  # top (+n)
        (0, 1, 5, 4),  # lower lip (-u)
        (2, 3, 7, 6),  # upper edge (+u)
        (0, 4, 7, 3),  # side x0
        (1, 2, 6, 5),  # side x1
    ]
    for f in faces:
        bm.faces.new([verts[i] for i in f])


def add_sloped_cyl_axis_u(bm, ux, u_center, n, r1, r2, length, segs=16):
    """Cylinder aligned with slope direction +u (e.g., hinge barrel knuckles)."""
    base = sloped_frame_matrix(ux, u_center, n)
    # Cone default axis is local +Z; rotate -90 deg around X to align +Z with +Y (u)
    rot = Euler((-math.pi * 0.5, 0.0, 0.0), 'XYZ').to_matrix().to_4x4()
    bmesh.ops.create_cone(
        bm, cap_ends=True, cap_tris=False, segments=segs,
        radius1=r1, radius2=r2, depth=length, matrix=base @ rot,
    )


def add_sloped_cyl_axis_n(bm, ux, u, n_center, r1, r2, thickness, segs=12):
    """Cylinder aligned with surface normal +n (bolts, rivets, lock rosette)."""
    base = sloped_frame_matrix(ux, u, n_center)
    bmesh.ops.create_cone(
        bm, cap_ends=True, cap_tris=False, segments=segs,
        radius1=r1, radius2=r2, depth=thickness, matrix=base,
    )


def add_sloped_brace(bm, ux0, u0, ux1, u1, n0, n1, width=0.068):
    """Diagonal timber Z-brace lying flat inside [n0, n1]."""
    dux = ux1 - ux0
    du = u1 - u0
    length = math.hypot(dux, du)
    if length < 1e-4:
        return
    ang = math.atan2(du, dux)
    cx = 0.5 * (ux0 + ux1)
    cu = 0.5 * (u0 + u1)
    cn = 0.5 * (n0 + n1)
    thick = abs(n1 - n0)
    base = sloped_frame_matrix(cx, cu, cn)
    rot = Euler((0.0, 0.0, ang), 'XYZ').to_matrix().to_4x4()
    scale = Matrix.Diagonal((length, width, thick, 1.0))
    bmesh.ops.create_cube(bm, size=1.0, matrix=base @ rot @ scale)


def add_sloped_pipe(bm, p0, p1, radius, segs=10):
    v0 = sloped_pt(p0[0], p0[1], p0[2])
    v1 = sloped_pt(p1[0], p1[1], p1[2])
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


def add_pull_handle(bm, ux_center, u_center, n_surface, outward_sign):
    """Marine brass D-ring pull handle + backing plate + latch stud on either +n or -n face."""
    ns = outward_sign
    # Escutcheon backing plate
    add_sloped_box(
        bm,
        ux_center - 0.026, ux_center + 0.026,
        u_center - 0.125, u_center + 0.125,
        n_surface if ns > 0 else n_surface - 0.010,
        n_surface + 0.010 if ns > 0 else n_surface,
    )
    # 4 corner brass screws
    for dx in (-0.016, 0.016):
        for du in (-0.105, 0.105):
            add_sloped_cyl_axis_n(
                bm, ux_center + dx, u_center + du, n_surface + ns * 0.012,
                0.006, 0.005, 0.008, segs=6,
            )
    # Standoffs & curved grip bar
    n_base = n_surface + ns * 0.010
    n_grip = n_surface + ns * 0.056
    for du in (-0.072, 0.072):
        add_sloped_pipe(bm, (ux_center, u_center + du, n_base), (ux_center, u_center + du, n_grip), 0.011, segs=10)
        add_sloped_cyl_axis_n(bm, ux_center, u_center + du, n_grip, 0.014, 0.014, 0.014, segs=10)
    add_sloped_pipe(bm, (ux_center, u_center - 0.072, n_grip), (ux_center, u_center + 0.072, n_grip), 0.013, segs=12)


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


def _s2l(c):
    c = max(0.0, min(1.0, float(c)))
    return c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4


def make_stylized_bake_mat(name, color, metallic=0.1, roughness=0.7, style="wood", ao_only_local=False):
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
    noise = nt.nodes.new("ShaderNodeTexNoise")
    noise.inputs["Scale"].default_value = 9.0 if style == "wood" else 5.0
    noise.inputs["Detail"].default_value = 6.0
    noise.inputs["Roughness"].default_value = 0.62
    nt.links.new(geom.outputs["Position"], noise.inputs["Vector"])

    col_lin = (_s2l(color[0]), _s2l(color[1]), _s2l(color[2]))
    mix_col = nt.nodes.new("ShaderNodeMix")
    mix_col.data_type = 'RGBA'
    if style == "wood":
        mix_col.inputs["A"].default_value = (col_lin[0] * 0.72, col_lin[1] * 0.66, col_lin[2] * 0.58, 1.0)
        mix_col.inputs["B"].default_value = (min(1.0, col_lin[0] * 1.18), min(1.0, col_lin[1] * 1.14), min(1.0, col_lin[2] * 1.08), 1.0)
    else:
        mix_col.inputs["A"].default_value = (col_lin[0] * 0.80, col_lin[1] * 0.82, col_lin[2] * 0.84, 1.0)
        mix_col.inputs["B"].default_value = (min(1.0, col_lin[0] * 1.16), min(1.0, col_lin[1] * 1.14), min(1.0, col_lin[2] * 1.10), 1.0)
    nt.links.new(noise.outputs["Fac"], mix_col.inputs["Factor"])

    ao = nt.nodes.new("ShaderNodeAmbientOcclusion")
    ao.samples = 16
    ao.only_local = ao_only_local
    ao.inputs["Distance"].default_value = 0.24

    ao_pow = nt.nodes.new("ShaderNodeMath")
    ao_pow.operation = 'POWER'
    ao_pow.inputs[1].default_value = 1.30
    nt.links.new(ao.outputs["AO"], ao_pow.inputs[0])

    ao_clamp = nt.nodes.new("ShaderNodeMapRange")
    ao_clamp.name = "OUT_AO"
    ao_clamp.inputs["From Min"].default_value = 0.0
    ao_clamp.inputs["From Max"].default_value = 1.0
    ao_clamp.inputs["To Min"].default_value = 0.26
    ao_clamp.inputs["To Max"].default_value = 1.0
    ao_clamp.clamp = True
    nt.links.new(ao_pow.outputs["Value"], ao_clamp.inputs["Value"])

    mix_ao = nt.nodes.new("ShaderNodeMix")
    mix_ao.data_type = 'RGBA'
    mix_ao.blend_type = 'MULTIPLY'
    mix_ao.inputs["Factor"].default_value = 0.82
    nt.links.new(mix_col.outputs["Result"], mix_ao.inputs["A"])
    nt.links.new(ao_clamp.outputs["Result"], mix_ao.inputs["B"])
    nt.links.new(mix_ao.outputs["Result"], bsdf.inputs["Base Color"])

    bsdf.inputs["Metallic"].default_value = metallic
    bsdf.inputs["Roughness"].default_value = roughness
    return mat


def apply_box_uvs(mesh, scale=1.0):
    uv_layer = mesh.uv_layers.active or mesh.uv_layers.new(name="UVMap")
    for poly in mesh.polygons:
        n = poly.normal
        ax, ay, az = abs(n.x), abs(n.y), abs(n.z)
        for li in poly.loop_indices:
            co = mesh.vertices[mesh.loops[li].vertex_index].co
            if az >= ax and az >= ay:
                uv_layer.data[li].uv = (co.x * scale, co.y * scale)
            elif ax >= ay:
                uv_layer.data[li].uv = (co.y * scale, co.z * scale)
            else:
                uv_layer.data[li].uv = (co.x * scale, co.z * scale)


def create_mesh_obj(name, bm, mat, smooth=False, bevel_width=0.0, bevel_segments=2):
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

    apply_box_uvs(obj.data, scale=1.0)
    if smooth:
        for poly in obj.data.polygons:
            poly.use_smooth = True
    return obj


def bake_ao_map(bake_objs, source_mats, out_ao_path, label):
    t0 = time.time()
    print(f"[{label}] Concave-UV packing {len(bake_objs)} parts into {BAKE_RES}x{BAKE_RES} AO atlas...")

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
    scene.cycles.samples = 16
    scene.cycles.use_adaptive_sampling = False
    scene.cycles.use_denoising = False
    scene.render.bake.margin = 4
    if hasattr(scene.render.bake, "margin_type"):
        scene.render.bake.margin_type = 'ADJACENT_FACES'
    scene.render.bake.use_clear = True
    scene.render.bake.use_selected_to_active = False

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
            nt.links.new(src.outputs[0], emit.inputs["Color"])
            nt.links.new(emit.outputs["Emission"], out.inputs["Surface"])

    bpy.ops.object.bake(type='EMIT')
    img_ao.filepath_raw = out_ao_path
    img_ao.file_format = 'PNG'
    img_ao.save()

    for mat in source_mats:
        nt = mat.node_tree
        out = nt.nodes.get("MatOutput")
        bsdf = nt.nodes.get("MainBSDF")
        if out is not None and bsdf is not None:
            nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])

    print(f"[{label}] Baked {out_ao_path} in {time.time() - t0:.1f}s")


def render_preview(cam_loc, target, out_path):
    scene = bpy.context.scene
    scene.render.engine = 'CYCLES'
    scene.cycles.device = 'CPU'
    scene.cycles.samples = 28
    scene.cycles.use_denoising = False
    scene.render.resolution_x = 960
    scene.render.resolution_y = 960
    scene.render.film_transparent = False

    if scene.world is None:
        scene.world = bpy.data.worlds.new("PreviewWorld")
    scene.world.use_nodes = True
    bg = next((n for n in scene.world.node_tree.nodes if n.type == 'BACKGROUND'), None)
    if bg:
        bg.inputs["Color"].default_value = (0.14, 0.18, 0.23, 1.0)
        bg.inputs["Strength"].default_value = 0.90

    cam_data = bpy.data.cameras.new("PreviewCam")
    cam_data.lens = 42.0
    cam_obj = bpy.data.objects.new("PreviewCam", cam_data)
    bpy.context.collection.objects.link(cam_obj)
    cam_obj.location = Vector(cam_loc)
    direction = Vector(target) - cam_obj.location
    cam_obj.rotation_euler = direction.to_track_quat('-Z', 'Y').to_euler()
    scene.camera = cam_obj

    scene.render.filepath = out_path
    bpy.ops.render.render(write_still=True)
    bpy.data.objects.remove(cam_obj, do_unlink=True)
    bpy.data.cameras.remove(cam_data, do_unlink=True)


def build_leaf(
    prefix,
    is_left_leaf,
    num_bays,
    L,
    u_bot,
    u_top,
    hinge_us,
    handle_u,
    mat_shingle,
    mat_base_plank,
    mat_trim,
    mat_iron,
    mat_brass,
):
    objs = []
    # Unity leaf bounds: left ux in [-0.658, -0.004], right ux in [+0.004, +0.658]
    if is_left_leaf:
        ux_outer = -0.658
        ux_inner = -0.004
        ux_min, ux_max = ux_outer, ux_inner
        sign_in = 1.0  # from hinge toward center seam (+ux)
    else:
        ux_outer = 0.658
        ux_inner = 0.004
        ux_min, ux_max = ux_inner, ux_outer
        sign_in = -1.0  # from hinge toward center seam (-ux)

    # 1. Shingles + solid backing board (Mat_WoodShingle_Leaf)
    bm_shingle = bmesh.new()
    # Continuous thin backing board prevents light leaks between planks
    add_sloped_box(bm_shingle, ux_min + 0.008, ux_max - 0.008, u_bot + 0.008, u_top - 0.008, -0.022, 0.022)

    bm_base = bmesh.new()

    num_planks = 3  # 3 planks per leaf => 6 across full 1.5m roof width matching vanilla Raft
    gap = 0.009
    usable_w = (ux_max - ux_min) - 0.040
    x_start = ux_min + 0.020
    plank_w = (usable_w - gap * (num_planks - 1)) / num_planks

    for bay in range(num_bays):
        bay_lo = bay * SINGLE_LEN
        bay_hi = (bay + 1) * SINGLE_LEN
        clip_lo = max(u_bot + 0.004, bay_lo)
        clip_hi = min(u_top - 0.004, bay_hi)
        if clip_hi <= clip_lo + 0.05:
            continue

        # Divide each 1.927m bay into:
        #   Course 0 (0.00..0.24): darker weathered base plank course (matching Raft roof bottom band)
        #   Courses 1, 2, 3 (0.24..0.50, 0.50..0.75, 0.75..1.00): overlapping warm shingle courses
        courses = [
            (0.00, 0.24, True),
            (0.24, 0.50, False),
            (0.50, 0.75, False),
            (0.75, 1.00, False),
        ]
        for f0, f1, is_base_band in courses:
            cu0 = max(clip_lo, bay_lo + f0 * SINGLE_LEN)
            cu1 = min(clip_hi, bay_lo + f1 * SINGLE_LEN)
            if cu1 <= cu0 + 0.03:
                continue
            target_bm = bm_base if is_base_band else bm_shingle
            # Slightly proud overlap at lower edge (+0.015m) tapering flush at upper edge
            n_top_lo = 0.068 if not is_base_band else 0.054
            n_top_hi = 0.048 if not is_base_band else 0.040
            for pi in range(num_planks):
                px0 = x_start + pi * (plank_w + gap)
                px1 = px0 + plank_w
                # Slight organic stagger (+/- 2mm) so planks read individually crafted
                stagger = ((pi * 7 + bay * 3) % 3 - 1) * 0.0022
                add_sloped_shingle(
                    target_bm,
                    px0, px1,
                    cu0, cu1,
                    0.012, n_top_lo + stagger,
                    0.012, n_top_hi + stagger,
                )

    objs.append(create_mesh_obj(f"{prefix}_Shingles", bm_shingle, mat_shingle, smooth=False, bevel_width=0.003, bevel_segments=1))
    objs.append(create_mesh_obj(f"{prefix}_BasePlank", bm_base, mat_base_plank, smooth=False, bevel_width=0.003, bevel_segments=1))

    # 2. Perimeter trim stiles/rails, center astragal, & underside Z-bracing (Mat_WoodTrim_Leaf)
    bm_trim = bmesh.new()
    # Outer & inner vertical stiles
    add_sloped_box(bm_trim, ux_min, ux_min + 0.022, u_bot, u_top, -0.028, 0.062)
    add_sloped_box(bm_trim, ux_max - 0.022, ux_max, u_bot, u_top, -0.028, 0.062)
    # Bottom & top horizontal rails on underside
    add_sloped_box(bm_trim, ux_min + 0.018, ux_max - 0.018, u_bot, u_bot + 0.085, -0.062, 0.056)
    add_sloped_box(bm_trim, ux_min + 0.018, ux_max - 0.018, u_top - 0.085, u_top, -0.062, 0.056)

    # Center mid-rail(s) and diagonal Z-bracing on underside (-n: -0.060 .. -0.020)
    if num_bays == 1:
        add_sloped_brace(bm_trim, ux_outer + sign_in * 0.055, u_bot + 0.075, ux_inner - sign_in * 0.055, u_top - 0.075, -0.058, -0.020, width=0.074)
    else:
        u_mid = 0.5 * (u_bot + u_top)
        add_sloped_box(bm_trim, ux_min + 0.018, ux_max - 0.018, u_mid - 0.042, u_mid + 0.042, -0.062, -0.020)
        # Lower bay diagonal brace (rising outward toward hinge like traditional barn/ship door bracing)
        add_sloped_brace(bm_trim, ux_outer + sign_in * 0.055, u_bot + 0.075, ux_inner - sign_in * 0.055, u_mid - 0.038, -0.058, -0.020, width=0.074)
        # Upper bay diagonal brace
        add_sloped_brace(bm_trim, ux_outer + sign_in * 0.055, u_mid + 0.038, ux_inner - sign_in * 0.055, u_top - 0.075, -0.058, -0.020, width=0.074)

    # Center astragal weatherstrip mounted on LEFT leaf covering center seam on deck side
    if is_left_leaf:
        add_sloped_box(bm_trim, -0.028, +0.024, u_bot + 0.012, u_top - 0.012, 0.066, 0.084)

    objs.append(create_mesh_obj(f"{prefix}_TrimAndBrace", bm_trim, mat_trim, smooth=False, bevel_width=0.003, bevel_segments=1))

    # 3. Forged wrought-iron strap hinges & corner plates (Mat_CastIron_Leaf)
    bm_iron = bmesh.new()
    for hu in hinge_us:
        # Hinge barrel knuckle mounted to leaf edge (rotates with leaf)
        add_sloped_cyl_axis_u(bm_iron, ux_outer - sign_in * 0.002, hu, 0.045, 0.022, 0.022, 0.060, segs=14)
        # Tapered strap extending across outer face (+n)
        strap_len = 0.44
        x_hinge = ux_outer
        x_tip = ux_outer + sign_in * strap_len
        s_x0, s_x1 = min(x_hinge, x_tip), max(x_hinge, x_tip)
        add_sloped_box(bm_iron, s_x0, s_x1, hu - 0.032, hu + 0.032, 0.066, 0.084)
        # Spear-tip diamond cap
        tip_x0 = x_tip - sign_in * 0.025
        tip_x1 = x_tip + sign_in * 0.028
        add_sloped_box(bm_iron, min(tip_x0, tip_x1), max(tip_x0, tip_x1), hu - 0.022, hu + 0.022, 0.066, 0.083)
        # Square-headed iron carriage bolts along strap
        for frac in (0.14, 0.40, 0.68, 0.90):
            bx = x_hinge + sign_in * (strap_len * frac)
            add_sloped_cyl_axis_n(bm_iron, bx, hu, 0.087, 0.011, 0.009, 0.010, segs=4)

        # Short underside iron reinforcement strap matching hinge height
        us_x0, us_x1 = min(x_hinge, x_hinge + sign_in * 0.22), max(x_hinge, x_hinge + sign_in * 0.22)
        add_sloped_box(bm_iron, us_x0, us_x1, hu - 0.026, hu + 0.026, -0.072, -0.058)
        for frac in (0.25, 0.72):
            bx = x_hinge + sign_in * (0.22 * frac)
            add_sloped_cyl_axis_n(bm_iron, bx, hu, -0.074, 0.009, 0.008, 0.008, segs=4)

    # Bottom corner underside L-plates
    for cu in (u_bot + 0.045, u_top - 0.045):
        cx0, cx1 = min(ux_inner, ux_inner - sign_in * 0.09), max(ux_inner, ux_inner - sign_in * 0.09)
        add_sloped_box(bm_iron, cx0, cx1, cu - 0.032, cu + 0.032, -0.070, -0.060)

    objs.append(create_mesh_obj(f"{prefix}_IronHardware", bm_iron, mat_iron, smooth=False, bevel_width=0.002, bevel_segments=1))

    # 4. Marine brass D-ring pull handles on BOTH deck (+n) & hull (-n) sides
    bm_brass = bmesh.new()
    handle_ux = ux_inner - sign_in * 0.088
    add_pull_handle(bm_brass, handle_ux, handle_u, 0.072, +1.0)
    add_pull_handle(bm_brass, handle_ux, handle_u, -0.024, -1.0)
    # Small brass drop-latch bar on left leaf deck side
    if is_left_leaf:
        add_sloped_box(bm_brass, -0.062, +0.048, handle_u + 0.145, handle_u + 0.175, 0.076, 0.092)
        add_sloped_cyl_axis_n(bm_brass, -0.040, handle_u + 0.160, 0.096, 0.011, 0.010, 0.012, segs=10)
    objs.append(create_mesh_obj(f"{prefix}_BrassHandles", bm_brass, mat_brass, smooth=True))

    return objs


def build_variant(out_dir, base_name, num_bays):
    clear_scene()
    L = num_bays * SINGLE_LEN
    u_bot = 0.080
    u_top = L - 0.110
    if num_bays == 1:
        hinge_us = [0.38, L - 0.42]
        handle_u = 0.95
    else:
        hinge_us = [0.46, 0.5 * L, L - 0.48]
        handle_u = 1.48

    label = base_name
    print(f"\n[{label}] Building {num_bays}-bay sloped roof double door (L={L:.4f}m, theta={math.degrees(SLOPE_ANGLE):.3f} deg)...")

    # Static frame materials (ao_only_local=False)
    mat_wood_trim = make_stylized_bake_mat("Mat_WoodTrim", (0.40, 0.25, 0.13), metallic=0.02, roughness=0.78, style="wood")
    mat_iron = make_stylized_bake_mat("Mat_CastIron", (0.19, 0.20, 0.22), metallic=0.74, roughness=0.52, style="metal")

    # Moving leaf materials (ao_only_local=True so frame AO isn't baked onto swinging leaves!)
    mat_shingle_leaf = make_stylized_bake_mat(
        "Mat_WoodShingle_Leaf", (0.58, 0.40, 0.20), metallic=0.02, roughness=0.74, style="wood", ao_only_local=True
    )
    mat_base_plank_leaf = make_stylized_bake_mat(
        "Mat_WoodBasePlank_Leaf", (0.46, 0.37, 0.21), metallic=0.02, roughness=0.80, style="wood", ao_only_local=True
    )
    mat_trim_leaf = make_stylized_bake_mat(
        "Mat_WoodTrim_Leaf", (0.40, 0.25, 0.13), metallic=0.02, roughness=0.78, style="wood", ao_only_local=True
    )
    mat_iron_leaf = make_stylized_bake_mat(
        "Mat_CastIron_Leaf", (0.19, 0.20, 0.22), metallic=0.74, roughness=0.52, style="metal", ao_only_local=True
    )
    mat_brass_leaf = make_stylized_bake_mat(
        "Mat_Brass_Leaf", (0.80, 0.62, 0.26), metallic=0.86, roughness=0.30, style="metal", ao_only_local=True
    )

    all_bake_mats = [
        mat_wood_trim,
        mat_iron,
        mat_shingle_leaf,
        mat_base_plank_leaf,
        mat_trim_leaf,
        mat_iron_leaf,
        mat_brass_leaf,
    ]
    bake_objs = []

    # =========================================================================
    # 1. Static Frame: Side jamb rails, beveled bottom threshold, top lintel
    # =========================================================================
    bm_frame_wood = bmesh.new()
    # Left & right darker timber side rails matching vanilla Raft roof rail profile
    add_sloped_box(bm_frame_wood, -0.752, -0.660, -0.028, L + 0.012, -0.092, 0.068)
    add_sloped_box(bm_frame_wood, +0.660, +0.752, -0.028, L + 0.012, -0.092, 0.068)
    # Beveled low flush bottom sill (minimal trip hazard when walking onto deck)
    add_sloped_box(bm_frame_wood, -0.662, +0.662, -0.008, 0.075, -0.045, 0.028)
    # Top lintel header supporting upper roof course
    add_sloped_box(bm_frame_wood, -0.662, +0.662, L - 0.105, L + 0.006, -0.065, 0.066)
    bake_objs.append(create_mesh_obj("Frame_WoodRails", bm_frame_wood, mat_wood_trim, smooth=False, bevel_width=0.004, bevel_segments=1))

    # Static frame wrought-iron hardware (hinge jamb plates, barrel knuckles, corner brackets, top striker)
    bm_frame_iron = bmesh.new()
    for sx in (-1.0, 1.0):
        # Hinge backing plates & fixed barrel knuckles along hinge axis (ux = +-0.66, n = +0.045)
        for hu in hinge_us:
            px0 = min(sx * 0.662, sx * 0.728)
            px1 = max(sx * 0.662, sx * 0.728)
            add_sloped_box(bm_frame_iron, px0, px1, hu - 0.088, hu + 0.088, 0.064, 0.080)
            for du in (-0.062, 0.062):
                add_sloped_cyl_axis_n(bm_frame_iron, sx * 0.695, hu + du, 0.083, 0.009, 0.008, 0.008, segs=6)
                # Fixed upper/lower knuckles flanking the moving leaf knuckle
                add_sloped_cyl_axis_u(bm_frame_iron, sx * 0.660, hu + du, 0.045, 0.022, 0.022, 0.048, segs=14)
        # Corner reinforcement brackets at bottom & top
        for cu in (0.040, L - 0.050):
            bx0 = min(sx * 0.660, sx * 0.745)
            bx1 = max(sx * 0.660, sx * 0.745)
            add_sloped_box(bm_frame_iron, bx0, bx1, cu - 0.038, cu + 0.038, 0.065, 0.078)
            add_sloped_box(bm_frame_iron, bx0, bx1, cu - 0.038, cu + 0.038, -0.098, -0.088)
    # Center striker plate on top header
    add_sloped_box(bm_frame_iron, -0.065, +0.065, L - 0.108, L - 0.055, 0.064, 0.079)
    bake_objs.append(create_mesh_obj("Frame_IronHardware", bm_frame_iron, mat_iron, smooth=False, bevel_width=0.002, bevel_segments=1))

    # =========================================================================
    # 2. Moving Left Leaf & Right Leaf (exact prefixes for Unity hinge reparenting)
    # =========================================================================
    bake_objs.extend(build_leaf(
        "LeftLeaf", True, num_bays, L, u_bot, u_top, hinge_us, handle_u,
        mat_shingle_leaf, mat_base_plank_leaf, mat_trim_leaf, mat_iron_leaf, mat_brass_leaf,
    ))
    bake_objs.extend(build_leaf(
        "RightLeaf", False, num_bays, L, u_bot, u_top, hinge_us, handle_u,
        mat_shingle_leaf, mat_base_plank_leaf, mat_trim_leaf, mat_iron_leaf, mat_brass_leaf,
    ))

    # =========================================================================
    # 3. Bake 1024x1024 Contact AO -> Save .blend -> Export .obj -> Previews
    # =========================================================================
    ao_path = os.path.join(out_dir, f"{base_name}_ao.png")
    bake_ao_map(bake_objs, all_bake_mats, ao_path, label)

    blend_path = os.path.join(out_dir, f"{base_name}.blend")
    obj_path = os.path.join(out_dir, f"{base_name}.obj")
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

    total_tris = sum(sum(max(0, len(p.vertices) - 2) for p in o.data.polygons) for o in bake_objs)
    usemtls = sorted({m.name for o in bake_objs for m in o.data.materials if m})
    print(f"[{label}] Exported {obj_path} (parts={len(bake_objs)}, total_tris={total_tris})")
    print(f"[{label}] usemtl ({len(usemtls)}): {', '.join(usemtls)}")

    # Studio 3-point lighting for previews
    for lname, lrot, energy, lcol in [
        ("KeySun", (math.radians(42), 0.0, math.radians(-30)), 3.6, (1.0, 0.95, 0.86)),
        ("FillSun", (math.radians(52), 0.0, math.radians(55)), 1.6, (0.76, 0.88, 1.0)),
        ("BackSun", (math.radians(125), 0.0, math.radians(150)), 2.2, (0.98, 0.92, 0.84)),
    ]:
        ldata = bpy.data.lights.new(lname, type='SUN')
        ldata.energy = energy
        ldata.color = lcol
        lobj = bpy.data.objects.new(lname, ldata)
        bpy.context.collection.objects.link(lobj)
        lobj.rotation_euler = Euler(lrot, 'XYZ')

    mid = sloped_pt(0.0, 0.5 * L, 0.0)
    dist = 2.6 if num_bays == 1 else 4.8
    # Hero: deck/top face (+n side -> Blender +Y, +Z)
    hero_cam = mid + Vector((-dist * 0.55, dist * 0.80, dist * 0.65))
    # Rear: underside/hull face (-n side -> Blender -Y, -Z slight)
    rear_cam = mid + Vector((dist * 0.55, -dist * 0.85, -dist * 0.25))
    render_preview(hero_cam, mid, os.path.join(out_dir, "preview_hero.png"))
    render_preview(rear_cam, mid, os.path.join(out_dir, "preview_rear.png"))
    print(f"[{label}] Rendered preview_hero.png and preview_rear.png")


if __name__ == "__main__":
    build_variant(OUT_SHORT, "sloped_roof_door", 1)
    build_variant(OUT_TALL, "sloped_roof_door_tall", 2)
