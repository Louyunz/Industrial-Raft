import bpy
import bmesh
import math
import os
from mathutils import Vector, Matrix, Euler

OUT_DIR = r"C:\Users\77578\.gemini\antigravity\scratch\Industrial Raft\assets\models\ore_crusher"
os.makedirs(OUT_DIR, exist_ok=True)

# =============================================================================
# Industrial Raft Standardized Dimensions (meters, direct world scale = 1.0)
#   Raft 1 Foundation = 1.50m x 1.50m
#   Industrial Ore Crusher Footprint: 3x2 Foundations -> Base 3.96m (W) x 2.64m (D)
#   Unified Conveyor Interface Standard (shared across ALL machines & belts):
#     - Conveyor Channel Inner Width : 0.64m
#     - Conveyor Flange Outer Width  : 0.76m
#     - Portal Clearance Height      : 0.52m
#     - Ground-Level Belt Surface Z  : 0.65m (Unity Y = 0.65m)
#
#   Coordinate System (VisualRoot = Identity in Unity):
#     Blender (bx, by, bz) -> Unity (-bx, bz, -by)
#     Front = -Y (Blender) -> +Z (Unity)
#     Back  = +Y (Blender) -> -Z (Unity)
#     Player-Left  (Conveyor Outlet Portal) = -X (Blender) -> +X (Unity)
#     Player-Right (Conveyor Inlet Portal)  = +X (Blender) -> -X (Unity)
# =============================================================================
CONVEYOR_INNER_W = 0.64
CONVEYOR_OUTER_W = 0.76
CONVEYOR_CLEAR_H = 0.52
CONVEYOR_SURFACE_Z = 0.65


def clear_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def make_mat(name, color, metallic=0.2, roughness=0.5, emission=None, emission_strength=0.0,
             weathering="none", bump_strength=0.28):
    mat = bpy.data.materials.get(name)
    if mat is None:
        mat = bpy.data.materials.new(name=name)
        mat.use_nodes = True
        nt = mat.node_tree
        bsdf = nt.nodes.get("Principled BSDF")
        if bsdf:
            bsdf.inputs["Base Color"].default_value = (*color, 1.0)
            bsdf.inputs["Metallic"].default_value = metallic
            bsdf.inputs["Roughness"].default_value = roughness
            if emission is not None and "Emission Color" in bsdf.inputs:
                bsdf.inputs["Emission Color"].default_value = (*emission, 1.0)
                bsdf.inputs["Emission Strength"].default_value = emission_strength

            if weathering != "none":
                tex_coord = nt.nodes.new("ShaderNodeTexCoord")
                noise_macro = nt.nodes.new("ShaderNodeTexNoise")
                noise_macro.inputs["Scale"].default_value = 3.5 if weathering != "wood" else 8.0
                noise_macro.inputs["Detail"].default_value = 7.0
                noise_macro.inputs["Roughness"].default_value = 0.62
                nt.links.new(tex_coord.outputs["Object"], noise_macro.inputs["Vector"])

                noise_fine = nt.nodes.new("ShaderNodeTexNoise")
                noise_fine.inputs["Scale"].default_value = 20.0
                noise_fine.inputs["Detail"].default_value = 8.0
                noise_fine.inputs["Roughness"].default_value = 0.68
                nt.links.new(tex_coord.outputs["Object"], noise_fine.inputs["Vector"])

                ramp = nt.nodes.new("ShaderNodeValToRGB")
                ramp.color_ramp.elements[0].position = 0.58
                ramp.color_ramp.elements[0].color = (0.0, 0.0, 0.0, 1.0)
                ramp.color_ramp.elements[1].position = 0.80
                ramp.color_ramp.elements[1].color = (1.0, 1.0, 1.0, 1.0)
                nt.links.new(noise_macro.outputs["Fac"], ramp.inputs["Fac"])

                if weathering == "wood":
                    wear_col = (0.30, 0.21, 0.13, 1.0)
                else:
                    wear_col = (0.38, 0.19, 0.09, 1.0)

                fac_scale = nt.nodes.new("ShaderNodeMath")
                fac_scale.operation = 'MULTIPLY'
                fac_scale.inputs[1].default_value = 0.48
                nt.links.new(ramp.outputs["Color"], fac_scale.inputs[0])

                mix_col = nt.nodes.new("ShaderNodeMix")
                mix_col.data_type = 'RGBA'
                mix_col.inputs["A"].default_value = (*color, 1.0)
                mix_col.inputs["B"].default_value = wear_col
                nt.links.new(fac_scale.outputs["Value"], mix_col.inputs["Factor"])
                nt.links.new(mix_col.outputs["Result"], bsdf.inputs["Base Color"])

                rough_map = nt.nodes.new("ShaderNodeMapRange")
                rough_map.inputs["From Min"].default_value = 0.0
                rough_map.inputs["From Max"].default_value = 1.0
                rough_map.inputs["To Min"].default_value = max(0.18, roughness - 0.08)
                rough_map.inputs["To Max"].default_value = min(0.88, roughness + 0.18)
                nt.links.new(fac_scale.outputs["Value"], rough_map.inputs["Value"])
                nt.links.new(rough_map.outputs["Result"], bsdf.inputs["Roughness"])

                math_add = nt.nodes.new("ShaderNodeMath")
                math_add.operation = 'MULTIPLY_ADD'
                math_add.inputs[1].default_value = 0.50
                nt.links.new(noise_macro.outputs["Fac"], math_add.inputs[0])
                nt.links.new(noise_fine.outputs["Fac"], math_add.inputs[2])

                bump = nt.nodes.new("ShaderNodeBump")
                bump.inputs["Strength"].default_value = bump_strength * 0.55
                bump.inputs["Distance"].default_value = 0.008
                nt.links.new(math_add.outputs["Value"], bump.inputs["Height"])
                nt.links.new(bump.outputs["Normal"], bsdf.inputs["Normal"])
    return mat


def apply_box_uvs(mesh, scale=1.0):
    uv_layer = mesh.uv_layers.active
    if uv_layer is None:
        uv_layer = mesh.uv_layers.new(name="UVMap")
    for poly in mesh.polygons:
        n = poly.normal
        ax, ay, az = abs(n.x), abs(n.y), abs(n.z)
        for loop_idx in poly.loop_indices:
            v = mesh.vertices[mesh.loops[loop_idx].vertex_index].co
            if az >= ax and az >= ay:
                uv_layer.data[loop_idx].uv = (v.x * scale, v.y * scale)
            elif ax >= ay and ax >= az:
                uv_layer.data[loop_idx].uv = (v.y * scale, v.z * scale)
            else:
                uv_layer.data[loop_idx].uv = (v.x * scale, v.z * scale)


def create_decal_plate(name, center, width, height, thickness, rot_euler, mat):
    bm = bmesh.new()
    hw, hh, ht = width * 0.5, height * 0.5, thickness * 0.5
    v_f0 = bm.verts.new((-hw, -ht, -hh))
    v_f1 = bm.verts.new(( hw, -ht, -hh))
    v_f2 = bm.verts.new(( hw, -ht,  hh))
    v_f3 = bm.verts.new((-hw, -ht,  hh))
    v_b0 = bm.verts.new((-hw,  ht, -hh))
    v_b1 = bm.verts.new(( hw,  ht, -hh))
    v_b2 = bm.verts.new(( hw,  ht,  hh))
    v_b3 = bm.verts.new((-hw,  ht,  hh))

    f_front = bm.faces.new((v_f0, v_f1, v_f2, v_f3))
    bm.faces.new((v_b1, v_b0, v_b3, v_b2))
    bm.faces.new((v_f0, v_b0, v_b1, v_f1))
    bm.faces.new((v_f2, v_b2, v_b3, v_f3))
    bm.faces.new((v_f1, v_b1, v_b2, v_f2))
    bm.faces.new((v_b0, v_f0, v_f3, v_b3))

    uv_layer = bm.loops.layers.uv.new("UVMap")
    front_uvs = [(1.0, 0.0), (0.0, 0.0), (0.0, 1.0), (1.0, 1.0)]
    for face in bm.faces:
        if face == f_front:
            for loop, uv in zip(face.loops, front_uvs):
                loop[uv_layer].uv = uv
        else:
            for loop in face.loops:
                loop[uv_layer].uv = (0.02, 0.02)

    xf = Matrix.Translation(Vector(center)) @ Euler(rot_euler, 'XYZ').to_matrix().to_4x4()
    bmesh.ops.transform(bm, matrix=xf, verts=bm.verts)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.normal_update()

    mesh = bpy.data.meshes.new(name + "_Mesh")
    bm.to_mesh(mesh)
    bm.free()

    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.data.materials.append(mat)
    return obj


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
        bpy.context.view_layer.objects.active = obj
        bpy.ops.object.modifier_apply(modifier="Bevel")

    apply_box_uvs(obj.data, scale=1.0)

    if smooth:
        for poly in obj.data.polygons:
            poly.use_smooth = True

    return obj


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


def add_hollow_ring_y(bm, center, r_outer, r_inner, thickness, segs=32):
    """Hollow cylindrical ring whose axis is along Y (for vertical flywheel & belt sheaves)."""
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


def add_pipe_segment(bm, p0, p1, radius, segs=12):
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


def add_belt_strip(bm, p0, p1, width_y, thickness):
    v0, v1 = Vector(p0), Vector(p1)
    diff = v1 - v0
    length = diff.length
    if length < 1e-4:
        return
    mid = (v0 + v1) * 0.5
    ang_y = math.atan2(-diff.z, diff.x)
    add_box(bm, (mid.x, mid.y, mid.z), (length, width_y, thickness), rot_euler=(0.0, ang_y, 0.0))


def add_hollow_duct_x(bm, x_min, x_max, cy, z_floor, inner_w, clear_h, wall_t):
    length = x_max - x_min
    cx = (x_min + x_max) * 0.5
    add_box(bm, (cx, cy, z_floor - wall_t * 0.5), (length, inner_w + wall_t * 2.0, wall_t))
    add_box(bm, (cx, cy, z_floor + clear_h + wall_t * 0.5), (length, inner_w + wall_t * 2.0, wall_t))
    side_z = z_floor + clear_h * 0.5
    add_box(bm, (cx, cy - inner_w * 0.5 - wall_t * 0.5, side_z), (length, wall_t, clear_h))
    add_box(bm, (cx, cy + inner_w * 0.5 + wall_t * 0.5, side_z), (length, wall_t, clear_h))


def render_preview(cam_loc, target_loc, out_path):
    scene = bpy.context.scene
    scene.render.engine = 'BLENDER_EEVEE_NEXT'
    scene.render.resolution_x = 1280
    scene.render.resolution_y = 820
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = 'PNG'
    scene.render.filepath = out_path

    if scene.world is None:
        scene.world = bpy.data.worlds.new("PreviewWorld")
    scene.world.use_nodes = True
    bg = scene.world.node_tree.nodes.get("Background")
    if bg:
        bg.inputs[0].default_value = (0.09, 0.11, 0.14, 1.0)
        bg.inputs[1].default_value = 0.85

    cam_data = bpy.data.cameras.new("PreviewCam")
    cam_data.lens = 38.0
    cam_obj = bpy.data.objects.new("PreviewCam", cam_data)
    bpy.context.collection.objects.link(cam_obj)
    cam_obj.location = Vector(cam_loc)
    direction = Vector(target_loc) - cam_obj.location
    cam_obj.rotation_euler = direction.to_track_quat('-Z', 'Y').to_euler()
    scene.camera = cam_obj

    bpy.ops.render.render(write_still=True)

    bpy.data.objects.remove(cam_obj, do_unlink=True)
    bpy.data.cameras.remove(cam_data, do_unlink=True)


def build_ore_crusher():
    clear_scene()

    # Materials (mapped 1-to-1 to ProceduralAssetFactory weathered PBR materials in Unity)
    mat_iron = make_mat("Mat_CastIron", (0.20, 0.22, 0.25), metallic=0.70, roughness=0.55, weathering="metal", bump_strength=0.35)
    mat_steel = make_mat("Mat_WeatheredSteel", (0.40, 0.43, 0.47), metallic=0.72, roughness=0.46, weathering="metal", bump_strength=0.32)
    mat_hull = make_mat("Mat_CrusherHull", (0.24, 0.34, 0.38), metallic=0.46, roughness=0.50, weathering="metal", bump_strength=0.34)
    mat_manganese = make_mat("Mat_ManganeseJaw", (0.64, 0.67, 0.72), metallic=0.86, roughness=0.32, weathering="metal", bump_strength=0.26)
    mat_flywheel = make_mat("Mat_FlywheelRed", (0.56, 0.20, 0.15), metallic=0.42, roughness=0.48, weathering="metal", bump_strength=0.32)
    mat_wood = make_mat("Mat_WoodTrim", (0.46, 0.31, 0.19), metallic=0.04, roughness=0.82, weathering="wood", bump_strength=0.48)
    mat_hazard = make_mat("Mat_HazardYellow", (0.90, 0.68, 0.14), metallic=0.14, roughness=0.52, weathering="metal", bump_strength=0.32)
    mat_rubber = make_mat("Mat_RubberBelt", (0.11, 0.12, 0.13), metallic=0.08, roughness=0.72, weathering="none")
    mat_dark = make_mat("Mat_DarkPanel", (0.13, 0.14, 0.16), metallic=0.42, roughness=0.56, weathering="metal", bump_strength=0.25)
    mat_brass = make_mat("Mat_Brass", (0.80, 0.62, 0.24), metallic=0.82, roughness=0.36, weathering="none")
    mat_warn_hv = make_mat("Mat_WarningHV", (0.92, 0.74, 0.14), metallic=0.2, roughness=0.5)
    mat_warn_hot = make_mat("Mat_WarningHot", (0.90, 0.58, 0.12), metallic=0.2, roughness=0.5)
    mat_led = make_mat("Mat_StatusLed", (0.45, 0.14, 0.14), metallic=0.05, roughness=0.2,
                       emission=(0.8, 0.2, 0.2), emission_strength=0.6)
    mat_bar = make_mat("Mat_ProgressBar", (0.14, 0.16, 0.20), metallic=0.1, roughness=0.3)
    mat_red = make_mat("Mat_RedTerminal", (0.86, 0.18, 0.15), metallic=0.38, roughness=0.38)
    mat_blue = make_mat("Mat_BlueTerminal", (0.16, 0.44, 0.88), metallic=0.38, roughness=0.38)

    # =========================================================================
    # 1. 3x2 Heavy Stepped I-Beam Skid Base (3.96m x 2.64m) & Wood Catwalk
    # =========================================================================
    bm_base = bmesh.new()
    # Lower structural skid (Z: 0.00 .. 0.20)
    add_box(bm_base, (0.0, 0.0, 0.10), (3.96, 2.64, 0.20))
    # Side channel ribs (inset vertically so no coplanar overlap)
    for sy in (-1.33, 1.33):
        add_box(bm_base, (0.0, sy, 0.10), (3.82, 0.036, 0.14))
    for sx in (-1.99, 1.99):
        add_box(bm_base, (sx, 0.0, 0.10), (0.036, 2.50, 0.14))
    # Corner deck anchor lugs
    for sx in (-1.90, 1.90):
        for sy in (-1.24, 1.24):
            add_box(bm_base, (sx, sy, 0.23), (0.16, 0.16, 0.06))
    # Front waterproof electrical junction box (front face at by = -1.36, terminals at -1.355)
    add_box(bm_base, (0.0, -1.29, 0.26), (0.54, 0.14, 0.24))
    create_mesh_obj("Crusher_BaseSkid", bm_base, mat_iron, smooth=False, bevel_width=0.008)

    # Stepped upper deck plate (Z: 0.20 .. 0.28, inset 50mm on all sides -> zero Z-fighting)
    bm_deck = bmesh.new()
    add_box(bm_deck, (0.0, 0.0, 0.24), (3.86, 2.54, 0.08))
    create_mesh_obj("Crusher_DeckPlate", bm_deck, mat_steel, smooth=False, bevel_width=0.006)

    # Raft weathered wood operator walkway strips along front apron (Z: 0.28 .. 0.315)
    bm_wood = bmesh.new()
    for p in range(3):
        py = -0.94 - p * 0.115
        add_box(bm_wood, (0.18, py, 0.2975), (2.72, 0.098, 0.035))
    create_mesh_obj("Crusher_WoodWalkway", bm_wood, mat_wood, smooth=False, bevel_width=0.003)

    # Front black/yellow hazard safety trim
    bm_haz = bmesh.new()
    add_box(bm_haz, (-1.12, -1.315, 0.24), (1.36, 0.028, 0.075))
    add_box(bm_haz, ( 1.12, -1.315, 0.24), (1.36, 0.028, 0.075))
    create_mesh_obj("Crusher_HazardTrim", bm_haz, mat_hazard, smooth=False)

    # =========================================================================
    # 2. Stage 1: Right-Side Standardized Conveyor Inlet & Vibrating Grizzly Feeder
    #    Inlet Portal: bx = +1.98 (Unity X = -1.98), by = +0.08 (Unity Z = -0.08)
    #    100% collinear with the inclined feeder trough & central jaw hopper!
    #    Belt surface: bz = 0.65m (CONVEYOR_SURFACE_Z), Inner W = 0.64m, Clear H = 0.52m
    # =========================================================================
    inlet_y = 0.08
    bm_inlet = bmesh.new()
    # Real 4-sided hollow standardized conveyor inlet portal (bx: +1.62 .. +1.98)
    add_hollow_duct_x(bm_inlet, 1.62, 1.98, inlet_y, CONVEYOR_SURFACE_Z, CONVEYOR_INNER_W, CONVEYOR_CLEAR_H, 0.06)
    # Portal vertical support columns down to deck (Z: 0.28 .. 0.59)
    for sy in (inlet_y - 0.33, inlet_y + 0.33):
        add_box(bm_inlet, (1.80, sy, 0.435), (0.12, 0.08, 0.31))

    # Inclined vibrating grizzly feeder trough (100% aligned to inlet_y = +0.08!)
    # Rises smoothly from inlet portal floor (bx=+1.64, bz=0.65) into jaw hopper mouth (bx=+0.48, bz=1.50)
    feeder_ang = math.radians(34.0)
    # Feeder floor pan (flush width CONVEYOR_OUTER_W = 0.76m matching portal)
    add_box(bm_inlet, (1.06, inlet_y, 1.05), (1.42, CONVEYOR_OUTER_W - 0.04, 0.05), rot_euler=(0.0, feeder_ang, 0.0))
    # Feeder left & right side walls (exact same Y = inlet_y +/- 0.35m as portal side walls!)
    add_box(bm_inlet, (1.06, inlet_y - 0.35, 1.22), (1.42, 0.056, 0.34), rot_euler=(0.0, feeder_ang, 0.0))
    add_box(bm_inlet, (1.06, inlet_y + 0.35, 1.22), (1.42, 0.056, 0.34), rot_euler=(0.0, feeder_ang, 0.0))
    # 4 heavy steel coil-spring vibration mounts under feeder (centered cleanly under trough)
    for sx, sz in ((1.42, 0.78), (0.82, 1.18)):
        for sy in (inlet_y - 0.28, inlet_y + 0.28):
            add_cyl(bm_inlet, (sx, sy, sz - 0.14), 0.046, 0.046, 0.24, segs=12)
            add_box(bm_inlet, (sx, sy, (0.28 + sz - 0.26) * 0.5), (0.09, 0.09, max(0.08, sz - 0.54)))
    create_mesh_obj("Crusher_FeederAssembly", bm_inlet, mat_steel, smooth=False, bevel_width=0.005)

    # Inlet carrier rollers inside portal (top surface exactly at CONVEYOR_SURFACE_Z = 0.65m)
    bm_in_rol = bmesh.new()
    for rx in (1.70, 1.82, 1.93):
        add_cyl(bm_in_rol, (rx, inlet_y, CONVEYOR_SURFACE_Z - 0.032), 0.032, 0.032, CONVEYOR_INNER_W - 0.03,
                segs=14, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    # Grizzly bar ribs resting flush on inclined feeder pan (exact same inlet_y = +0.08)
    for g in range(5):
        t = (g - 2) * 0.24
        gx = 1.06 + t * math.cos(feeder_ang)
        gz = 1.09 - t * math.sin(feeder_ang)
        add_box(bm_in_rol, (gx, inlet_y, gz), (0.04, CONVEYOR_INNER_W - 0.04, 0.032), rot_euler=(0.0, feeder_ang, 0.0))
    create_mesh_obj("Crusher_InletRollers", bm_in_rol, mat_manganese, smooth=True)

    # =========================================================================
    # 3. Stage 2: Central Heavy-Duty Industrial Jaw Crusher
    #    Center: (bx = +0.02, by = +0.16), Z: 0.28 .. 2.26
    #    Open trapezoidal crushing cavity: bx: -0.38 .. +0.44, by: -0.22 .. +0.54
    # =========================================================================
    jc_x, jc_y = 0.02, 0.16

    bm_frame = bmesh.new()
    # Heavy base pedestals raising crusher above discharge chute (Z: 0.28 .. 0.80)
    add_box(bm_frame, (jc_x, -0.31, 0.54), (1.16, 0.16, 0.52))
    add_box(bm_frame, (jc_x,  0.63, 0.54), (1.16, 0.16, 0.52))
    # Upper main cast-iron side walls (front by=-0.31, back by=+0.63, Z: 0.80 .. 1.84)
    add_box(bm_frame, (jc_x, -0.31, 1.32), (1.18, 0.16, 1.04))
    add_box(bm_frame, (jc_x,  0.63, 1.32), (1.18, 0.16, 1.04))
    # Fixed-jaw right end-wall (+X side, bx = +0.52, Z: 0.80 .. 1.84)
    add_box(bm_frame, (0.52, jc_y, 1.32), (0.16, 0.78, 1.04))
    # Rear tension-beam end-wall (-X side, bx = -0.50, Z: 0.98 .. 1.56, leaving clean 0.33m discharge clearance above 0.65m rollers!)
    add_box(bm_frame, (-0.50, jc_y, 1.27), (0.14, 0.78, 0.58))
    # External vertical structural stiffener ribs on front & back side walls (protruding 35mm)
    for rx in (-0.42, -0.10, 0.22, 0.48):
        add_box(bm_frame, (rx, -0.405, 1.10), (0.075, 0.04, 1.48))
        add_box(bm_frame, (rx,  0.725, 1.10), (0.075, 0.04, 1.48))
    # Heavy bolted main eccentric bearing pillow blocks on top of side walls (at bx = -0.20, bz = 1.88)
    for sy in (-0.31, 0.63):
        add_box(bm_frame, (-0.20, sy, 1.92), (0.34, 0.20, 0.18))
        add_cyl(bm_frame, (-0.20, sy, 1.88), 0.135, 0.135, 0.22, segs=16, rot_euler=(math.pi * 0.5, 0.0, 0.0))

    # Top flared steel feed hopper above crushing cavity (Z: 1.84 .. 2.26)
    # Front wall, rear wall, and left (-X) wall full height; right (+X) wall notched for feeder entry!
    add_box(bm_frame, (0.10, -0.28, 2.06), (0.98, 0.06, 0.44), rot_euler=(math.radians(-12.0), 0.0, 0.0))
    add_box(bm_frame, (0.10,  0.60, 2.06), (0.98, 0.06, 0.44), rot_euler=(math.radians( 12.0), 0.0, 0.0))
    add_box(bm_frame, (-0.38, jc_y, 2.06), (0.06, 0.88, 0.44), rot_euler=(0.0, math.radians(-10.0), 0.0))
    # Right (+X) hopper top header bar bridging cleanly between front & back hopper walls
    add_box(bm_frame, (0.56, jc_y, 2.22), (0.06, 0.94, 0.12))
    create_mesh_obj("Crusher_MainFrame", bm_frame, mat_hull, smooth=False, bevel_width=0.006)

    # Fixed Corrugated Manganese-Steel Jaw Plate (mounted inside +X wall at bx = +0.41)
    bm_fixjaw = bmesh.new()
    add_box(bm_fixjaw, (0.41, jc_y, 1.28), (0.06, 0.72, 0.94))
    # 7 vertical triangular/trapezoidal crushing teeth ridges facing -X
    for t in range(7):
        ty = jc_y - 0.30 + t * 0.10
        add_box(bm_fixjaw, (0.365, ty, 1.28), (0.045, 0.048, 0.90))
    create_mesh_obj("Crusher_FixedJaw", bm_fixjaw, mat_manganese, smooth=False, bevel_width=0.004)

    # Animated Moving Swing Jaw / Pitman Assembly
    # Eccentric Pivot in Blender: (-0.20, +0.16, 1.88) -> Unity (+0.20, 1.88, -0.16)
    bm_movjaw = bmesh.new()
    # Heavy cast pitman head wrapping the eccentric shaft
    add_cyl(bm_movjaw, (-0.20, jc_y, 1.88), 0.145, 0.145, 0.70, segs=18, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    # Sloped moving jaw backing beam (tilted so bottom throat is narrow ~0.16m, top mouth is wide ~0.52m)
    jaw_tilt = math.radians(-15.0)
    add_box(bm_movjaw, (-0.06, jc_y, 1.32), (0.14, 0.70, 1.00), rot_euler=(0.0, jaw_tilt, 0.0))
    # Corrugated manganese-steel moving jaw teeth facing +X
    for t in range(7):
        ty = jc_y - 0.30 + t * 0.10
        add_box(bm_movjaw, (0.025, ty, 1.30), (0.045, 0.048, 0.90), rot_euler=(0.0, jaw_tilt, 0.0))
    create_mesh_obj("Crusher_MovingJaw", bm_movjaw, mat_manganese, smooth=False, bevel_width=0.004)

    # Rear Toggle Plate, Wedge Adjuster & Compression Spring (authentic jaw-crusher mechanism above discharge opening)
    bm_toggle = bmesh.new()
    add_box(bm_toggle, (-0.30, jc_y, 1.06), (0.36, 0.54, 0.055), rot_euler=(0.0, math.radians(10.0), 0.0))
    add_pipe_segment(bm_toggle, (-0.22, jc_y, 1.04), (-0.72, jc_y, 1.04), 0.026, segs=10)
    add_cyl(bm_toggle, (-0.64, jc_y, 1.04), 0.058, 0.058, 0.20, segs=14, rot_euler=(0.0, math.pi * 0.5, 0.0))
    create_mesh_obj("Crusher_ToggleMechanism", bm_toggle, mat_iron, smooth=True)

    # Heavy Eccentric Drive Shaft (runs through both pillow blocks from flywheel to rear sheave)
    bm_shaft = bmesh.new()
    add_cyl(bm_shaft, (-0.20, 0.22, 1.88), 0.075, 0.075, 1.64, segs=18, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    create_mesh_obj("Crusher_EccentricShaft", bm_shaft, mat_steel, smooth=True)

    # Iconic Heavy Spoked Cast-Iron Flywheel (front side at by = -0.50, pivot (-0.20, -0.50, 1.88))
    bm_fly = bmesh.new()
    fly_c = (-0.20, -0.50, 1.88)
    add_hollow_ring_y(bm_fly, fly_c, 0.50, 0.38, 0.13, segs=32)
    add_cyl(bm_fly, fly_c, 0.145, 0.145, 0.16, segs=18, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    # 6 heavy radial cast-iron spokes
    for k in range(6):
        ang = math.radians(k * 60.0)
        sx = fly_c[0] + math.cos(ang) * 0.24
        sz = fly_c[2] + math.sin(ang) * 0.24
        add_box(bm_fly, (sx, fly_c[1], sz), (0.28, 0.065, 0.072), rot_euler=(0.0, -ang, 0.0))
    # Eccentric counterweight crescent block inside lower half of rim
    add_box(bm_fly, (fly_c[0], fly_c[1], fly_c[2] - 0.34), (0.34, 0.11, 0.09))
    create_mesh_obj("Crusher_Flywheel", bm_fly, mat_flywheel, smooth=False, bevel_width=0.005)

    # Rear Grooved V-Belt Driven Sheave (rear side at by = +0.94, pivot (-0.20, +0.94, 1.88))
    bm_sheave = bmesh.new()
    sh_c = (-0.20, 0.94, 1.88)
    add_hollow_ring_y(bm_sheave, sh_c, 0.40, 0.30, 0.12, segs=28)
    add_cyl(bm_sheave, sh_c, 0.12, 0.12, 0.14, segs=16, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    for k in range(6):
        ang = math.radians(k * 60.0)
        sx = sh_c[0] + math.cos(ang) * 0.20
        sz = sh_c[2] + math.sin(ang) * 0.20
        add_box(bm_sheave, (sx, sh_c[1], sz), (0.22, 0.055, 0.060), rot_euler=(0.0, -ang, 0.0))
    create_mesh_obj("Crusher_RearSheave", bm_sheave, mat_iron, smooth=False, bevel_width=0.004)

    # Rear-Right Industrial Electric Drive Motor (centered bx=+1.06, by=+0.86, bz=0.92 — clear of aligned feeder)
    mot_x, mot_y, mot_z = 1.06, 0.86, 0.92
    bm_mot = bmesh.new()
    # Welded steel motor pedestal (Z: 0.28 .. 0.66)
    add_box(bm_mot, (mot_x, mot_y, 0.47), (0.64, 0.54, 0.38))
    add_box(bm_mot, (mot_x, mot_y, 0.68), (0.70, 0.58, 0.04))
    # Main TEFC ribbed cylindrical motor stator housing (axis along Y, length 0.40m -> by: +0.62 .. +1.02)
    add_cyl(bm_mot, (mot_x, mot_y - 0.04, mot_z), 0.23, 0.23, 0.40, segs=20, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    # 10 external longitudinal cooling fins around motor body
    for f in range(10):
        ang = 2.0 * math.pi * f / 10.0
        fx = mot_x + math.cos(ang) * 0.245
        fz = mot_z + math.sin(ang) * 0.245
        add_box(bm_mot, (fx, mot_y - 0.04, fz), (0.036, 0.34, 0.018), rot_euler=(0.0, -ang, 0.0))
    # Motor rear fan shroud + top conduit junction box + shaft
    add_cyl(bm_mot, (mot_x, mot_y - 0.28, mot_z), 0.21, 0.18, 0.08, segs=18, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    add_box(bm_mot, (mot_x, mot_y - 0.04, mot_z + 0.27), (0.18, 0.20, 0.14))
    add_cyl(bm_mot, (mot_x, mot_y + 0.16, mot_z), 0.045, 0.045, 0.22, segs=12, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    create_mesh_obj("Crusher_DriveMotor", bm_mot, mat_hull, smooth=True)

    # Motor Drive Pulley (pivot at (1.06, +0.94, 0.92) -> Unity (-1.06, 0.92, -0.94))
    bm_mpul = bmesh.new()
    add_cyl(bm_mpul, (mot_x, 0.94, mot_z), 0.14, 0.14, 0.12, segs=20, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    create_mesh_obj("Crusher_MotorPulley", bm_mpul, mat_iron, smooth=True)

    # Dual Rubber V-Belts connecting Motor Pulley (1.06, 0.94, 0.92) <-> Rear Sheave (-0.20, 0.94, 1.88)
    bm_belt = bmesh.new()
    for by_off in (-0.032, 0.032):
        add_belt_strip(bm_belt, (mot_x + 0.09, 0.94 + by_off, mot_z + 0.11),
                       (-0.20 + 0.24, 0.94 + by_off, 1.88 + 0.32), 0.024, 0.026)
        add_belt_strip(bm_belt, (mot_x - 0.09, 0.94 + by_off, mot_z - 0.11),
                       (-0.20 - 0.24, 0.94 + by_off, 1.88 - 0.32), 0.024, 0.026)
    create_mesh_obj("Crusher_VBelts", bm_belt, mat_rubber, smooth=False)

    # Industrial Yellow Safety Belt Guard Frame (rear face offset cleanly behind belts at by = +1.06)
    bm_guard = bmesh.new()
    add_box(bm_guard, (0.42, 1.06, 1.56), (1.62, 0.035, 0.08), rot_euler=(0.0, math.radians(37.0), 0.0))
    add_box(bm_guard, (0.42, 1.06, 1.18), (1.56, 0.035, 0.06), rot_euler=(0.0, math.radians(37.0), 0.0))
    add_box(bm_guard, (-0.24, 1.06, 1.16), (0.06, 0.06, 1.76))
    add_box(bm_guard, ( 1.08, 1.06, 0.66), (0.06, 0.06, 0.76))
    create_mesh_obj("Crusher_BeltGuard", bm_guard, mat_hazard, smooth=False, bevel_width=0.004)

    # =========================================================================
    # 4. Stage 3: Under-Jaw Discharge Hopper, Horizontal Staging Conveyor & Outlet Portal
    #    100% coaxial with central jaw crusher housing (out_y = jc_y = +0.16 -> Unity Z = -0.16)!
    #    Fits cleanly between the two base pedestals (by: -0.23 .. +0.55) with 10mm clearance per side.
    #    Outlet Portal: bx = -1.98 (Unity X = +1.98), by = +0.16 (Unity Z = -0.16)
    #    Belt surface: bz = 0.65m (CONVEYOR_SURFACE_Z), Inner W = 0.64m, Clear H = 0.52m
    # =========================================================================
    out_y = jc_y
    bm_out = bmesh.new()
    # Coaxial under-jaw sloped discharge chute funneling crushed powder from jaw throat (bx=+0.34, bz=0.80)
    # straight onto the first horizontal output roller (bx=-0.46, bz=0.63) along by = out_y = +0.16
    add_box(bm_out, (-0.06, out_y, 0.71), (0.82, CONVEYOR_INNER_W - 0.02, 0.045), rot_euler=(0.0, math.radians(-12.0), 0.0))
    # Chute side skirt walls tucked cleanly inside pedestals & aligned with conveyor inner rails
    add_box(bm_out, (-0.06, out_y - 0.30, 0.81), (0.80, 0.036, 0.20))
    add_box(bm_out, (-0.06, out_y + 0.30, 0.81), (0.80, 0.036, 0.20))
    # Rear chute deflector back-plate under fixed jaw (+X side)
    add_box(bm_out, (0.34, out_y, 0.86), (0.04, CONVEYOR_INNER_W - 0.02, 0.22))

    # Horizontal conveyor staging frame (bx: -0.44 .. -1.62, by = out_y, top deck below rollers at bz=0.58)
    add_box(bm_out, (-1.03, out_y, 0.55), (1.18, CONVEYOR_OUTER_W, 0.06))
    # Conveyor side guide rails (Z: 0.58 .. 0.76)
    add_box(bm_out, (-1.03, out_y - CONVEYOR_INNER_W * 0.5 - 0.03, 0.67), (1.18, 0.06, 0.18))
    add_box(bm_out, (-1.03, out_y + CONVEYOR_INNER_W * 0.5 + 0.03, 0.67), (1.18, 0.06, 0.18))
    # Support legs down to deck (Z: 0.28 .. 0.52)
    for lx in (-0.56, -1.16, -1.78):
        for sy in (out_y - 0.33, out_y + 0.33):
            add_box(bm_out, (lx, sy, 0.40), (0.09, 0.08, 0.24))

    # Real 4-sided hollow standardized conveyor outlet portal (bx: -1.98 .. -1.62)
    add_hollow_duct_x(bm_out, -1.98, -1.62, out_y, CONVEYOR_SURFACE_Z, CONVEYOR_INNER_W, CONVEYOR_CLEAR_H, 0.06)
    create_mesh_obj("Crusher_OutputBayAndPortal", bm_out, mat_steel, smooth=False, bevel_width=0.005)

    # 9 Output conveyor carrier rollers (top surface exactly at CONVEYOR_SURFACE_Z = 0.65m)
    bm_out_rol = bmesh.new()
    for i in range(9):
        rx = -0.52 - i * 0.175
        add_cyl(bm_out_rol, (rx, out_y, CONVEYOR_SURFACE_Z - 0.032), 0.032, 0.032, CONVEYOR_INNER_W - 0.03,
                segs=14, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    create_mesh_obj("Crusher_OutputRollers", bm_out_rol, mat_manganese, smooth=True)

    # =========================================================================
    # 5. Operator Control Pedestal, Gauges, Progress Bar & Power Terminals
    # =========================================================================
    ctrl_x, ctrl_y = -1.36, -1.04
    bm_ctrl = bmesh.new()
    add_box(bm_ctrl, (ctrl_x, ctrl_y, 0.68), (0.58, 0.34, 0.80))
    add_box(bm_ctrl, (ctrl_x, ctrl_y - 0.02, 1.15), (0.62, 0.40, 0.18), rot_euler=(math.radians(-18.0), 0.0, 0.0))
    create_mesh_obj("Crusher_ControlCabinet", bm_ctrl, mat_dark, smooth=False, bevel_width=0.005)

    bm_hw = bmesh.new()
    # 2 analog amp/pressure gauges + emergency stop button
    for gx in (ctrl_x - 0.16, ctrl_x + 0.02):
        add_cyl(bm_hw, (gx, ctrl_y - 0.185, 1.19), 0.055, 0.055, 0.03, segs=16, rot_euler=(math.radians(72.0), 0.0, 0.0))
    add_cyl(bm_hw, (ctrl_x + 0.19, ctrl_y - 0.19, 1.18), 0.042, 0.042, 0.05, segs=14, rot_euler=(math.radians(72.0), 0.0, 0.0))
    create_mesh_obj("Crusher_ConsoleHardware", bm_hw, mat_brass, smooth=True)

    # Status LED Beacon on top of control pedestal
    bm_led = bmesh.new()
    add_cyl(bm_led, (ctrl_x + 0.22, ctrl_y + 0.04, 1.32), 0.055, 0.048, 0.14, segs=14)
    create_mesh_obj("Crusher_StatusLed", bm_led, mat_led, smooth=True)

    # 5-Segment Progress LED Bars on front of control pedestal
    for i in range(5):
        bm_b = bmesh.new()
        bx_bar = ctrl_x - 0.18 + i * 0.09
        add_box(bm_b, (bx_bar, ctrl_y - 0.185, 0.96), (0.065, 0.024, 0.075))
        create_mesh_obj(f"Crusher_ProgressBar_{i}", bm_b, mat_bar, smooth=False)

    # Front Red / Blue Power Terminals (Unity (-0.15, 0.30, +1.355) & (+0.15, 0.30, +1.355))
    bm_red = bmesh.new()
    add_cyl(bm_red, (0.15, -1.355, 0.30), 0.034, 0.034, 0.07, segs=12, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    create_mesh_obj("Crusher_RedTerminal", bm_red, mat_red, smooth=True)

    bm_blue = bmesh.new()
    add_cyl(bm_blue, (-0.15, -1.355, 0.30), 0.034, 0.034, 0.07, segs=12, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    create_mesh_obj("Crusher_BlueTerminal", bm_blue, mat_blue, smooth=True)

    # Riveted Industrial Warning Plaques
    create_decal_plate("Crusher_Decal_HV", (ctrl_x, ctrl_y - 0.178, 0.66), 0.34, 0.24, 0.012,
                       (0.0, math.radians(-2.0), 0.0), mat_warn_hv)
    create_decal_plate("Crusher_Decal_Hot", (0.28, -0.432, 1.38), 0.34, 0.24, 0.012,
                       (0.0, math.radians(2.5), 0.0), mat_warn_hot)

    # =========================================================================
    # 6. Export .blend, .obj & Render Dual EEVEE Previews
    # =========================================================================
    blend_path = os.path.join(OUT_DIR, "ore_crusher.blend")
    obj_path = os.path.join(OUT_DIR, "ore_crusher.obj")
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

    total_tris = 0
    mesh_objs = [o for o in bpy.context.scene.objects if o.type == 'MESH']
    for o in sorted(mesh_objs, key=lambda x: x.name):
        tris = sum(max(0, len(p.vertices) - 2) for p in o.data.polygons)
        total_tris += tris
        if tris >= 200:
            print(f"  [Part] {o.name}: {len(o.data.vertices)} verts, {len(o.data.polygons)} polys, {tris} tris")
    print(f"[OreCrusher] Exported 3x2 Industrial Jaw Crusher {obj_path} (parts={len(mesh_objs)}, total triangles={total_tris})")

    # Studio 3-point lighting for previews
    for lname, lloc, lrot, energy, lcol in [
        ("KeySun", (4.5, -5.5, 6.0), (math.radians(48), 0.0, math.radians(38)), 3.2, (1.0, 0.96, 0.90)),
        ("FillArea", (-5.0, -3.0, 4.0), (math.radians(55), 0.0, math.radians(-55)), 1.6, (0.78, 0.88, 1.0)),
        ("RimSun", (0.0, 6.0, 4.5), (math.radians(130), 0.0, 0.0), 1.4, (0.95, 0.90, 0.85)),
    ]:
        ldata = bpy.data.lights.new(lname, type='SUN')
        ldata.energy = energy
        ldata.color = lcol
        lobj = bpy.data.objects.new(lname, ldata)
        bpy.context.collection.objects.link(lobj)
        lobj.location = Vector(lloc)
        lobj.rotation_euler = Euler(lrot, 'XYZ')

    render_preview((4.1, -5.2, 3.0), (0.0, 0.0, 1.05), os.path.join(OUT_DIR, "preview_hero.png"))
    render_preview((-4.0, 5.0, 3.1), (0.0, 0.0, 1.05), os.path.join(OUT_DIR, "preview_rear.png"))
    print("[OreCrusher] Rendered preview_hero.png and preview_rear.png")


if __name__ == "__main__":
    build_ore_crusher()
