import bpy
import bmesh
import math
import os
from mathutils import Vector, Matrix, Euler

OUT_DIR = r"C:\Users\77578\.gemini\antigravity\scratch\Industrial Raft\assets\models\chemical_electrolyzer"
os.makedirs(OUT_DIR, exist_ok=True)

# =============================================================================
# Industrial Raft Standardized Dimensions (meters, direct world scale = 1.0)
#   Raft 1 Foundation = 1.50m x 1.50m
#   Industrial Chemical Electrolyzer Footprint: 3x3 Foundations -> Base 4.20m x 4.20m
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
#     Player-Right (Conveyor Inlet Chute)   = +X (Blender) -> -X (Unity)
# =============================================================================
CONVEYOR_INNER_W = 0.64
CONVEYOR_OUTER_W = 0.76
CONVEYOR_CLEAR_H = 0.52
CONVEYOR_SURFACE_Z = 0.65


def clear_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def make_mat(name, color, metallic=0.2, roughness=0.5, emission=None, emission_strength=0.0,
             weathering="none", bump_strength=0.35):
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
                noise_macro.inputs["Detail"].default_value = 8.0
                noise_macro.inputs["Roughness"].default_value = 0.65
                nt.links.new(tex_coord.outputs["Object"], noise_macro.inputs["Vector"])

                noise_fine = nt.nodes.new("ShaderNodeTexNoise")
                noise_fine.inputs["Scale"].default_value = 22.0
                noise_fine.inputs["Detail"].default_value = 10.0
                noise_fine.inputs["Roughness"].default_value = 0.72
                nt.links.new(tex_coord.outputs["Object"], noise_fine.inputs["Vector"])

                # Weathering color mix (rust / salt crust / verdigris / grime)
                ramp = nt.nodes.new("ShaderNodeValToRGB")
                ramp.color_ramp.elements[0].position = 0.44
                ramp.color_ramp.elements[0].color = (0.0, 0.0, 0.0, 1.0)
                ramp.color_ramp.elements[1].position = 0.68
                ramp.color_ramp.elements[1].color = (1.0, 1.0, 1.0, 1.0)
                nt.links.new(noise_macro.outputs["Fac"], ramp.inputs["Fac"])

                if weathering == "copper":
                    wear_col = (0.19, 0.48, 0.42, 1.0)  # Verdigris patina
                elif weathering == "chemical":
                    wear_col = (0.44, 0.25, 0.12, 1.0)  # Rust + acid stain
                elif weathering == "wood":
                    wear_col = (0.28, 0.19, 0.11, 1.0)  # Dark driftwood grain
                elif weathering == "ceramic":
                    wear_col = (0.48, 0.44, 0.38, 1.0)  # Kiln grime
                else:
                    wear_col = (0.36, 0.18, 0.08, 1.0)  # Marine rust

                mix_col = nt.nodes.new("ShaderNodeMix")
                mix_col.data_type = 'RGBA'
                mix_col.inputs["A"].default_value = (*color, 1.0)
                mix_col.inputs["B"].default_value = wear_col
                nt.links.new(ramp.outputs["Color"], mix_col.inputs["Factor"])
                nt.links.new(mix_col.outputs["Result"], bsdf.inputs["Base Color"])

                # Per-pixel Roughness variation (matte on rust/salt, shinier on bare metal)
                rough_map = nt.nodes.new("ShaderNodeMapRange")
                rough_map.inputs["From Min"].default_value = 0.0
                rough_map.inputs["From Max"].default_value = 1.0
                rough_map.inputs["To Min"].default_value = max(0.15, roughness - 0.16)
                rough_map.inputs["To Max"].default_value = min(0.95, roughness + 0.36)
                nt.links.new(ramp.outputs["Color"], rough_map.inputs["Value"])
                nt.links.new(rough_map.outputs["Result"], bsdf.inputs["Roughness"])

                # Multi-scale Bump normal map
                math_add = nt.nodes.new("ShaderNodeMath")
                math_add.operation = 'MULTIPLY_ADD'
                math_add.inputs[1].default_value = 0.65
                nt.links.new(noise_macro.outputs["Fac"], math_add.inputs[0])
                nt.links.new(noise_fine.outputs["Fac"], math_add.inputs[2])

                bump = nt.nodes.new("ShaderNodeBump")
                bump.inputs["Strength"].default_value = bump_strength
                bump.inputs["Distance"].default_value = 0.015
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


def apply_cylindrical_uvs(mesh, cx, cy, r_inner, r_outer, tiles_around=4.0, z_scale=1.0):
    uv_layer = mesh.uv_layers.active
    if uv_layer is None:
        uv_layer = mesh.uv_layers.new(name="UVMap")
    r_span = max(0.05, r_outer - r_inner)
    two_pi = 2.0 * math.pi

    for poly in mesh.polygons:
        n = poly.normal
        loops = list(poly.loop_indices)
        verts = [mesh.vertices[mesh.loops[li].vertex_index].co for li in loops]
        angs = []
        ang0 = None
        for v in verts:
            a = math.atan2(v.y - cy, v.x - cx)
            if ang0 is None:
                ang0 = a
            else:
                while a - ang0 > math.pi:
                    a -= two_pi
                while a - ang0 < -math.pi:
                    a += two_pi
            angs.append(a)

        if abs(n.z) > 0.72:
            for li, v, a in zip(loops, verts, angs):
                r = math.hypot(v.x - cx, v.y - cy)
                u = (a / two_pi) * tiles_around
                vv = ((r - r_inner) / r_span) * 0.35
                uv_layer.data[li].uv = (u, vv)
        else:
            for li, v, a in zip(loops, verts, angs):
                u = (a / two_pi) * tiles_around
                uv_layer.data[li].uv = (u, v.z * z_scale)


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


def create_mesh_obj(name, bm, mat, smooth=False, bevel_width=0.0, bevel_segments=2, uv_mode="box"):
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

    if uv_mode == "box":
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


def add_hollow_ring(bm, center, r_outer, r_inner, height, segs=28):
    cx, cy, cz = center
    z_bot, z_top = cz - height * 0.5, cz + height * 0.5
    outer_bot, outer_top, inner_bot, inner_top = [], [], [], []
    for i in range(segs):
        ang = 2.0 * math.pi * i / segs
        ca, sa = math.cos(ang), math.sin(ang)
        outer_bot.append(bm.verts.new((cx + r_outer * ca, cy + r_outer * sa, z_bot)))
        outer_top.append(bm.verts.new((cx + r_outer * ca, cy + r_outer * sa, z_top)))
        inner_bot.append(bm.verts.new((cx + r_inner * ca, cy + r_inner * sa, z_bot)))
        inner_top.append(bm.verts.new((cx + r_inner * ca, cy + r_inner * sa, z_top)))
    for i in range(segs):
        j = (i + 1) % segs
        bm.faces.new((outer_bot[i], outer_bot[j], outer_top[j], outer_top[i]))
        bm.faces.new((inner_bot[j], inner_bot[i], inner_top[i], inner_top[j]))
        bm.faces.new((outer_top[i], outer_top[j], inner_top[j], inner_top[i]))
        bm.faces.new((inner_bot[i], inner_bot[j], outer_bot[j], outer_bot[i]))


def add_arc_ring(bm, center, r_outer, r_inner, z_min, z_max, start_deg, end_deg, segs=16):
    cx, cy = center[0], center[1]
    start_ang = math.radians(start_deg)
    end_ang = math.radians(end_deg)
    outer_bot, outer_top, inner_bot, inner_top = [], [], [], []
    for i in range(segs + 1):
        ang = start_ang + (end_ang - start_ang) * (i / segs)
        ca, sa = math.cos(ang), math.sin(ang)
        outer_bot.append(bm.verts.new((cx + r_outer * ca, cy + r_outer * sa, z_min)))
        outer_top.append(bm.verts.new((cx + r_outer * ca, cy + r_outer * sa, z_max)))
        inner_bot.append(bm.verts.new((cx + r_inner * ca, cy + r_inner * sa, z_min)))
        inner_top.append(bm.verts.new((cx + r_inner * ca, cy + r_inner * sa, z_max)))
    for i in range(segs):
        j = i + 1
        bm.faces.new((outer_bot[i], outer_bot[j], outer_top[j], outer_top[i]))
        bm.faces.new((inner_bot[j], inner_bot[i], inner_top[i], inner_top[j]))
        bm.faces.new((outer_top[i], outer_top[j], inner_top[j], inner_top[i]))
        bm.faces.new((inner_bot[i], inner_bot[j], outer_bot[j], outer_bot[i]))
    bm.faces.new((inner_bot[0], outer_bot[0], outer_top[0], inner_top[0]))
    bm.faces.new((outer_bot[-1], inner_bot[-1], inner_top[-1], outer_top[-1]))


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


def add_hollow_duct_x(bm, x_min, x_max, cy, z_floor, inner_w, clear_h, wall_t):
    length = x_max - x_min
    cx = (x_min + x_max) * 0.5
    add_box(bm, (cx, cy, z_floor - wall_t * 0.5), (length, inner_w + wall_t * 2.0, wall_t))
    add_box(bm, (cx, cy, z_floor + clear_h + wall_t * 0.5), (length, inner_w + wall_t * 2.0, wall_t))
    side_z = z_floor + clear_h * 0.5
    add_box(bm, (cx, cy - inner_w * 0.5 - wall_t * 0.5, side_z), (length, wall_t, clear_h))
    add_box(bm, (cx, cy + inner_w * 0.5 + wall_t * 0.5, side_z), (length, wall_t, clear_h))


def add_ceramic_bushing(bm_cer, bm_brass, cx, cy, z_base, height=0.34):
    add_cyl(bm_cer, (cx, cy, z_base + height * 0.46), 0.040, 0.030, height * 0.92, segs=14)
    for s in range(4):
        fz = z_base + 0.06 + s * 0.066
        r_shed = 0.068 - s * 0.004
        add_cyl(bm_cer, (cx, cy, fz), r_shed, r_shed * 0.72, 0.022, segs=14)
    add_cyl(bm_brass, (cx, cy, z_base + height + 0.022), 0.032, 0.032, 0.048, segs=10)
    add_cyl(bm_brass, (cx, cy, z_base + height + 0.066), 0.016, 0.016, 0.056, segs=8)


def render_preview(cam_loc, target_loc, out_path):
    scene = bpy.context.scene
    scene.render.engine = 'BLENDER_EEVEE_NEXT'
    scene.render.resolution_x = 1280
    scene.render.resolution_y = 820
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = 'PNG'
    scene.render.filepath = out_path

    # Clean dark-slate studio background
    if scene.world is None:
        scene.world = bpy.data.worlds.new("PreviewWorld")
    scene.world.use_nodes = True
    bg = scene.world.node_tree.nodes.get("Background")
    if bg:
        bg.inputs[0].default_value = (0.09, 0.11, 0.14, 1.0)
        bg.inputs[1].default_value = 0.85

    # Camera
    cam_data = bpy.data.cameras.new("PreviewCam")
    cam_data.lens = 38.0
    cam_obj = bpy.data.objects.new("PreviewCam", cam_data)
    bpy.context.collection.objects.link(cam_obj)
    cam_obj.location = Vector(cam_loc)
    direction = Vector(target_loc) - cam_obj.location
    cam_obj.rotation_euler = direction.to_track_quat('-Z', 'Y').to_euler()
    scene.camera = cam_obj

    bpy.ops.render.render(write_still=True)

    # Remove temporary camera so OBJ/blend stay clean
    bpy.data.objects.remove(cam_obj, do_unlink=True)
    bpy.data.cameras.remove(cam_data, do_unlink=True)


def build_chemical_electrolyzer():
    clear_scene()

    # Materials (mapped 1-to-1 to ProceduralAssetFactory weathered PBR materials in Unity)
    mat_iron = make_mat("Mat_CastIron", (0.19, 0.21, 0.25), metallic=0.72, roughness=0.56, weathering="metal", bump_strength=0.45)
    mat_steel = make_mat("Mat_WeatheredSteel", (0.40, 0.44, 0.49), metallic=0.74, roughness=0.48, weathering="chemical", bump_strength=0.42)
    mat_cobalt = make_mat("Mat_CobaltHull", (0.18, 0.23, 0.36), metallic=0.44, roughness=0.52, weathering="chemical", bump_strength=0.48)
    mat_stainless = make_mat("Mat_StainlessPlate", (0.76, 0.80, 0.86), metallic=0.88, roughness=0.28, weathering="metal", bump_strength=0.22)
    mat_graphite = make_mat("Mat_GraphiteAnode", (0.15, 0.16, 0.19), metallic=0.40, roughness=0.48, weathering="metal", bump_strength=0.32)
    mat_wood = make_mat("Mat_WoodTrim", (0.46, 0.31, 0.19), metallic=0.04, roughness=0.82, weathering="wood", bump_strength=0.55)
    mat_copper = make_mat("Mat_CopperBusbar", (0.84, 0.45, 0.20), metallic=0.86, roughness=0.34, weathering="copper", bump_strength=0.34)
    mat_brass = make_mat("Mat_Brass", (0.78, 0.60, 0.23), metallic=0.80, roughness=0.38, weathering="copper", bump_strength=0.30)
    mat_ceramic = make_mat("Mat_Ceramic", (0.84, 0.81, 0.74), metallic=0.05, roughness=0.32, weathering="ceramic", bump_strength=0.24)
    mat_hazard = make_mat("Mat_HazardYellow", (0.88, 0.65, 0.14), metallic=0.14, roughness=0.56, weathering="metal", bump_strength=0.38)
    mat_dark = make_mat("Mat_DarkPanel", (0.13, 0.14, 0.16), metallic=0.42, roughness=0.58, weathering="metal", bump_strength=0.30)
    mat_warn_hv = make_mat("Mat_WarningHV", (0.92, 0.74, 0.14), metallic=0.2, roughness=0.5)
    mat_warn_hot = make_mat("Mat_WarningHot", (0.90, 0.58, 0.12), metallic=0.2, roughness=0.5)
    mat_electrolyte = make_mat("Mat_ElectrolyteBath", (0.28, 0.20, 0.62), metallic=0.08, roughness=0.18,
                               emission=(0.48, 0.28, 0.96), emission_strength=1.4)
    mat_crystal_dep = make_mat("Mat_CrystalDeposit", (0.78, 0.86, 0.96), metallic=0.86, roughness=0.22,
                               emission=(0.35, 0.45, 0.75), emission_strength=0.4)
    mat_led = make_mat("Mat_StatusLed", (0.45, 0.14, 0.14), metallic=0.05, roughness=0.2,
                       emission=(0.8, 0.2, 0.2), emission_strength=0.6)
    mat_bar = make_mat("Mat_ProgressBar", (0.14, 0.16, 0.20), metallic=0.1, roughness=0.3)
    mat_red = make_mat("Mat_RedTerminal", (0.86, 0.18, 0.15), metallic=0.38, roughness=0.38)
    mat_blue = make_mat("Mat_BlueTerminal", (0.16, 0.44, 0.88), metallic=0.38, roughness=0.38)

    # =========================================================================
    # 1. 3x3 Heavy Stepped Base Skid Platform (4.20m x 4.20m) & Raft Wood Deck
    # =========================================================================
    bm_base = bmesh.new()
    add_box(bm_base, (0.0, 0.0, 0.12), (4.20, 4.20, 0.24))
    for sy in (-2.11, 2.11):
        add_box(bm_base, (0.0, sy, 0.12), (4.06, 0.04, 0.16))
    for sx in (-2.11, 2.11):
        add_box(bm_base, (sx, 0.0, 0.12), (0.04, 4.06, 0.16))
    for sx in (-2.04, 2.04):
        for sy in (-2.04, 2.04):
            add_box(bm_base, (sx, sy, 0.27), (0.18, 0.18, 0.06))
    # Front waterproof electrical junction box (front face at by = -2.18)
    add_box(bm_base, (0.0, -2.11, 0.22), (0.56, 0.14, 0.24))
    create_mesh_obj("Elec_BaseSkid", bm_base, mat_iron, smooth=False, bevel_width=0.008)

    bm_deck = bmesh.new()
    add_box(bm_deck, (0.0, 0.0, 0.29), (4.10, 4.10, 0.10))
    create_mesh_obj("Elec_DeckPlate", bm_deck, mat_steel, smooth=False, bevel_width=0.006)

    bm_wood = bmesh.new()
    for p in range(4):
        py = -1.64 - p * 0.115
        add_box(bm_wood, (0.15, py, 0.3575), (2.96, 0.098, 0.035))
    for p in range(3):
        px = 1.74 + p * 0.115
        add_box(bm_wood, (px, -1.16, 0.3575), (0.098, 1.44, 0.035))
    create_mesh_obj("Elec_WoodWalkway", bm_wood, mat_wood, smooth=False, bevel_width=0.003)

    bm_haz = bmesh.new()
    add_box(bm_haz, (-1.18, -2.065, 0.285), (1.42, 0.03, 0.08))
    add_box(bm_haz, ( 1.18, -2.065, 0.285), (1.42, 0.03, 0.08))
    create_mesh_obj("Elec_HazardTrim", bm_haz, mat_hazard, smooth=False)

    # =========================================================================
    # 2. Stage 1: Right-Side Inlet Chute + Acid-Leach Electrolyte Preparation Tank
    #    Tank center: (bx = +1.34, by = -0.18), r_out = 0.56, r_in = 0.48, Z: 0.34 .. 1.50
    #    Right Inlet Portal: bx = +2.10, by = -0.18, z_floor = 0.65 (CONVEYOR_SURFACE_Z)
    # =========================================================================
    leach_cx, leach_cy = 1.34, -0.18
    leach_ro, leach_ri = 0.56, 0.48

    bm_leach = bmesh.new()
    add_cyl(bm_leach, (leach_cx, leach_cy, 0.38), 0.545, 0.545, 0.08, segs=32)
    add_hollow_ring(bm_leach, (leach_cx, leach_cy, 0.535), leach_ro, leach_ri, 0.23, segs=32)
    # Real manifold opening facing +X (0 deg +/- 33 deg) for 0.64m wide conveyor inlet
    add_arc_ring(bm_leach, (leach_cx, leach_cy), leach_ro, leach_ri, 0.65, 1.17, 33.0, 327.0, segs=28)
    add_hollow_ring(bm_leach, (leach_cx, leach_cy, 1.335), leach_ro, leach_ri, 0.33, segs=32)
    obj_leach = create_mesh_obj("Elec_LeachTank", bm_leach, mat_cobalt, smooth=True, uv_mode="none")
    apply_cylindrical_uvs(obj_leach.data, leach_cx, leach_cy, leach_ri, leach_ro, tiles_around=4.0, z_scale=0.85)

    bm_inlet = bmesh.new()
    # Tank steel reinforcing hoops & top lip flange
    add_hollow_ring(bm_inlet, (leach_cx, leach_cy, 0.52), 0.592, 0.558, 0.07, segs=32)
    add_hollow_ring(bm_inlet, (leach_cx, leach_cy, 1.34), 0.592, 0.558, 0.07, segs=32)
    add_hollow_ring(bm_inlet, (leach_cx, leach_cy, 1.52), 0.602, 0.470, 0.04, segs=32)
    # Standardized 4-sided hollow Right Conveyor Inlet Chute (bx: 1.80 .. 2.10)
    add_hollow_duct_x(bm_inlet, 1.80, 2.10, leach_cy, CONVEYOR_SURFACE_Z, CONVEYOR_INNER_W, CONVEYOR_CLEAR_H, 0.06)
    # Outer portal flange frame at bx = 2.07 .. 2.13
    add_box(bm_inlet, (2.10, leach_cy, CONVEYOR_SURFACE_Z - 0.07), (0.06, CONVEYOR_OUTER_W + 0.06, 0.04))
    add_box(bm_inlet, (2.10, leach_cy, CONVEYOR_SURFACE_Z + CONVEYOR_CLEAR_H + 0.07), (0.06, CONVEYOR_OUTER_W + 0.06, 0.04))
    add_box(bm_inlet, (2.10, leach_cy - CONVEYOR_OUTER_W * 0.5 - 0.015, CONVEYOR_SURFACE_Z + CONVEYOR_CLEAR_H * 0.5),
            (0.06, 0.03, CONVEYOR_CLEAR_H + 0.10))
    add_box(bm_inlet, (2.10, leach_cy + CONVEYOR_OUTER_W * 0.5 + 0.015, CONVEYOR_SURFACE_Z + CONVEYOR_CLEAR_H * 0.5),
            (0.06, 0.03, CONVEYOR_CLEAR_H + 0.10))
    for ly in (leach_cy - 0.30, leach_cy + 0.30):
        add_box(bm_inlet, (1.98, ly, 0.465), (0.10, 0.08, 0.25))
    # Electrolyte feed pipe from Leach Tank into Main Electrolytic Bath (clears gantry & hoops)
    add_pipe_segment(bm_inlet, (1.02, 0.28, 0.72), (0.92, 0.48, 0.72), 0.058, segs=12)
    add_pipe_segment(bm_inlet, (0.92, 0.48, 0.72), (0.92, 0.48, 1.18), 0.058, segs=12)
    add_pipe_segment(bm_inlet, (0.92, 0.48, 1.18), (0.72, 0.48, 1.18), 0.058, segs=12)
    create_mesh_obj("Elec_InletAndPiping", bm_inlet, mat_steel, smooth=False, bevel_width=0.005)

    # =========================================================================
    # 3. Rear-Right High-Current DC Silicon Rectifier Transformer & Busbars
    #    Center: (bx = +1.22, by = +1.42)
    # =========================================================================
    tx_x, tx_y = 1.22, 1.42
    bm_tx = bmesh.new()
    # Channel base plinth (Z: 0.34 .. 0.44)
    add_box(bm_tx, (tx_x, tx_y, 0.39), (1.26, 0.96, 0.10))
    # Main oil-cooled rectifier cabinet (Z: 0.44 .. 1.48)
    add_box(bm_tx, (tx_x, tx_y, 0.96), (1.02, 0.78, 1.04))
    # 7 cooling radiator fins on front (-Y) and back (+Y) sides of rectifier
    for i in range(7):
        fx = tx_x - 0.42 + i * 0.14
        add_box(bm_tx, (fx, tx_y - 0.43, 0.94), (0.032, 0.08, 0.86))
        add_box(bm_tx, (fx, tx_y + 0.43, 0.94), (0.032, 0.08, 0.86))
    # Top stepped flange & horizontal oil conservator cylinder
    add_box(bm_tx, (tx_x, tx_y, 1.51), (1.08, 0.84, 0.06))
    add_cyl(bm_tx, (tx_x, tx_y + 0.22, 1.74), 0.16, 0.16, 0.74, segs=18, rot_euler=(0, math.pi * 0.5, 0))
    for sx in (tx_x - 0.22, tx_x + 0.22):
        add_box(bm_tx, (sx, tx_y + 0.22, 1.60), (0.05, 0.08, 0.16))
    create_mesh_obj("Elec_RectifierUnit", bm_tx, mat_iron, smooth=False, bevel_width=0.006)

    # 3 Porcelain High-Voltage AC Bushings on top of rectifier
    bm_cer = bmesh.new()
    bm_brass = bmesh.new()
    for bx_b in (tx_x - 0.30, tx_x, tx_x + 0.30):
        add_ceramic_bushing(bm_cer, bm_brass, bx_b, tx_y - 0.18, 1.54, height=0.34)
    # Ceramic insulators supporting the DC busbars along the bath rim
    for ix in (-0.82, -0.10, 0.62):
        add_cyl(bm_cer, (ix, 0.76, 1.38), 0.045, 0.038, 0.08, segs=12)
        add_cyl(bm_cer, (ix, -0.40, 1.38), 0.045, 0.038, 0.08, segs=12)
    create_mesh_obj("Elec_CeramicInsulators", bm_cer, mat_ceramic, smooth=True)

    # Heavy Laminated Copper DC Busbars (Rectifier -> Electrolytic Bath Anode/Cathode Collector Bars)
    bm_bus = bmesh.new()
    # Positive (+) DC busbar: Rectifier -> Rear Anode Busbar (by = +0.76, bz = 1.45)
    add_box(bm_bus, (0.58, 1.24, 1.45), (0.28, 0.06, 0.07))
    add_box(bm_bus, (0.48, 1.00, 1.45), (0.07, 0.54, 0.07))
    add_box(bm_bus, (-0.10, 0.76, 1.45), (1.76, 0.07, 0.07))
    # Negative (-) DC busbar: Rectifier -> Elevated bridge over right side -> Front Cathode Contact Bar (by = -0.40, bz = 1.45)
    add_box(bm_bus, (0.86, 1.06, 1.58), (0.07, 0.42, 0.07))
    add_box(bm_bus, (0.86, 0.24, 1.58), (0.07, 1.36, 0.07))
    add_box(bm_bus, (0.86, -0.40, 1.515), (0.07, 0.07, 0.20))
    add_box(bm_bus, (-0.10, -0.40, 1.45), (1.76, 0.07, 0.07))
    create_mesh_obj("Elec_CopperBusbars", bm_bus, mat_copper, smooth=False, bevel_width=0.004)

    # =========================================================================
    # 4. Stage 2: Main Multi-Cell Electrolytic Bath & Overhead Harvesting Crane
    #    Bath center: (bx = -0.10, by = +0.18), X: -0.96 .. +0.76, Y: -0.44 .. +0.80, Z: 0.34 .. 1.34
    # =========================================================================
    bath_cx, bath_cy = -0.10, 0.18

    # 4A. Open-Top Acid-Resistant Electrolytic Bath Tank with Front Sight-Window Recess
    bm_bath = bmesh.new()
    # Bottom floor slab (Z: 0.34 .. 0.48)
    add_box(bm_bath, (bath_cx, bath_cy, 0.41), (1.72, 1.24, 0.14))
    # Left & Right tank walls (Z: 0.48 .. 1.34)
    add_box(bm_bath, (-0.91, bath_cy, 0.91), (0.10, 1.24, 0.86))
    add_box(bm_bath, ( 0.71, bath_cy, 0.91), (0.10, 1.24, 0.86))
    # Rear tank wall (by = +0.75, Z: 0.48 .. 1.34)
    add_box(bm_bath, (bath_cx, 0.75, 0.91), (1.52, 0.10, 0.86))
    # Front tank wall with REAL open sight-window cutout (X: -0.52 .. +0.32, Z: 0.72 .. 1.18)
    add_box(bm_bath, (bath_cx, -0.39, 0.60), (1.52, 0.10, 0.24))
    add_box(bm_bath, (bath_cx, -0.39, 1.26), (1.52, 0.10, 0.16))
    add_box(bm_bath, (-0.70, -0.39, 0.95), (0.36, 0.10, 0.46))
    add_box(bm_bath, ( 0.50, -0.39, 0.95), (0.36, 0.10, 0.46))
    # External vertical structural stiffener ribs along tank sides (protruding 35mm)
    for rx in (-0.82, -0.46, 0.26, 0.62):
        add_box(bm_bath, (rx, -0.455, 0.88), (0.06, 0.03, 0.88))
        add_box(bm_bath, (rx,  0.815, 0.88), (0.06, 0.03, 0.88))
    # Visible rivet heads along top & bottom tank rim flange
    for r_i in range(9):
        rx_r = -0.82 + r_i * 0.18
        add_cyl(bm_bath, (rx_r, -0.448, 1.29), 0.014, 0.014, 0.018, segs=8, rot_euler=(math.pi * 0.5, 0, 0))
        add_cyl(bm_bath, (rx_r, -0.448, 0.53), 0.014, 0.014, 0.018, segs=8, rot_euler=(math.pi * 0.5, 0, 0))
    create_mesh_obj("Elec_ElectrolyticBath", bm_bath, mat_cobalt, smooth=False, bevel_width=0.006)

    # 4B. Internal Glowing Electrolyte Liquid Volume (visible from open top & front sight window!)
    bm_liq = bmesh.new()
    add_box(bm_liq, (bath_cx, bath_cy, 0.85), (1.50, 1.06, 0.74))
    create_mesh_obj("Elec_ElectrolyteBath", bm_liq, mat_electrolyte, smooth=False)

    # 4C. 6 Stationary Graphite/Lead Anode Plates submerged in bath
    bm_anodes = bmesh.new()
    for a in range(6):
        ax = -0.72 + a * 0.248
        add_box(bm_anodes, (ax, bath_cy + 0.02, 0.92), (0.038, 0.92, 0.78))
        # Anode hanger tab resting on rear positive busbar
        add_box(bm_anodes, (ax, 0.68, 1.38), (0.038, 0.26, 0.06))
    create_mesh_obj("Elec_AnodePlates", bm_anodes, mat_graphite, smooth=False, bevel_width=0.003)

    # 4D. Heavy 4-Column Overhead Traveling Gantry Crane Frame (spans bath AND front stripping station!)
    bm_gantry = bmesh.new()
    g_xs = (-1.04, 0.84)
    g_ys = (-1.34, 0.88)
    for gx in g_xs:
        for gy in g_ys:
            add_box(bm_gantry, (gx, gy, 1.60), (0.14, 0.14, 2.52))
            add_box(bm_gantry, (gx, gy, 0.37), (0.24, 0.24, 0.06))
        # Longitudinal crane I-beam rails along Y (Z = 2.78)
        add_box(bm_gantry, (gx, -0.23, 2.78), (0.14, 2.40, 0.16))
        # Diagonal knee braces
        add_box(bm_gantry, (gx, -1.16, 2.52), (0.08, 0.42, 0.08), rot_euler=(math.radians(45), 0, 0))
        add_box(bm_gantry, (gx,  0.70, 2.52), (0.08, 0.42, 0.08), rot_euler=(math.radians(-45), 0, 0))
    # Front & Back top cross-ties (Z = 2.84)
    for gy in g_ys:
        add_box(bm_gantry, (bath_cx, gy, 2.86), (2.02, 0.12, 0.10))
    create_mesh_obj("Elec_CraneGantry", bm_gantry, mat_iron, smooth=False, bevel_width=0.006)

    # 4E. Animated Overhead Hoist Carriage (travels along Y from bath by=+0.18 to stripper by=-1.08)
    bm_hoist = bmesh.new()
    # Bridge girder spanning X between crane rails at (by = bath_cy, bz = 2.66)
    add_box(bm_hoist, (bath_cx, bath_cy, 2.66), (1.92, 0.28, 0.16))
    # End wheel trucks riding on rails
    for gx in g_xs:
        add_box(bm_hoist, (gx, bath_cy, 2.78), (0.20, 0.46, 0.20))
    # Central electric winch hoist drum & motor
    add_cyl(bm_hoist, (bath_cx, bath_cy, 2.52), 0.12, 0.12, 0.62, segs=16, rot_euler=(0, math.pi * 0.5, 0))
    add_box(bm_hoist, (bath_cx + 0.46, bath_cy, 2.52), (0.24, 0.24, 0.24))
    create_mesh_obj("Elec_HoistCarriage", bm_hoist, mat_hazard, smooth=False, bevel_width=0.005)

    # 4F. Animated Harvestable Cathode Rack (5 stainless starter plates + lifting bar + cables)
    bm_cath = bmesh.new()
    # Heavy top lifting spreader beam at Z = 1.56
    add_box(bm_cath, (bath_cx, bath_cy, 1.56), (1.46, 0.12, 0.09))
    # Twin vertical hoist rods extending up toward winch carriage
    for hx in (-0.54, 0.34):
        add_cyl(bm_cath, (hx, bath_cy, 2.02), 0.018, 0.018, 0.94, segs=10)
        add_box(bm_cath, (hx, bath_cy, 1.62), (0.08, 0.16, 0.08))
    # 5 interleaved stainless cathode plates (centered between the 6 stationary anodes)
    for c in range(5):
        cx_c = -0.596 + c * 0.248
        add_box(bm_cath, (cx_c, bath_cy, 1.00), (0.024, 0.86, 0.82))
        add_box(bm_cath, (cx_c, bath_cy, 1.46), (0.036, 0.24, 0.14))
    create_mesh_obj("Elec_CathodeRack", bm_cath, mat_stainless, smooth=False, bevel_width=0.002)

    # 4G. Animated Electrodeposited Crystal Crusts on the 5 Cathode Plates (grows during electrolysis!)
    bm_crys = bmesh.new()
    for c in range(5):
        cx_c = -0.596 + c * 0.248
        for side in (-0.022, 0.022):
            add_box(bm_crys, (cx_c + side, bath_cy, 0.92), (0.018, 0.72, 0.56))
    create_mesh_obj("Elec_CathodeCrystals", bm_crys, mat_crystal_dep, smooth=False, bevel_width=0.004)

    # =========================================================================
    # 5. Rear-Left Chlorine / Acid-Mist Scrubber Tower & Suction Duct
    #    Center: (bx = -1.52, by = +1.34)
    # =========================================================================
    sc_cx, sc_cy = -1.52, 1.34
    bm_scrub = bmesh.new()
    # Main cylindrical scrubber tower (Z: 0.34 .. 2.38, r_out=0.44, r_in=0.38)
    add_cyl(bm_scrub, (sc_cx, sc_cy, 0.39), 0.46, 0.46, 0.10, segs=28)
    add_hollow_ring(bm_scrub, (sc_cx, sc_cy, 1.41), 0.44, 0.38, 1.94, segs=28)
    # Tapered top hood & exhaust stack (Z: 2.38 .. 2.86, open top for mist exhaust!)
    add_cyl(bm_scrub, (sc_cx, sc_cy, 2.50), 0.44, 0.18, 0.24, segs=24)
    add_hollow_ring(bm_scrub, (sc_cx, sc_cy, 2.74), 0.18, 0.14, 0.26, segs=20)
    # 3 steel reinforcing bands
    for sz in (0.76, 1.42, 2.08):
        add_hollow_ring(bm_scrub, (sc_cx, sc_cy, sz), 0.47, 0.442, 0.06, segs=28)
    # Acid-mist suction duct from rear lip of electrolytic bath into lower scrubber
    add_pipe_segment(bm_scrub, (-0.52, 0.80, 1.24), (-0.52, 1.34, 1.24), 0.085, segs=14)
    add_pipe_segment(bm_scrub, (-0.52, 1.34, 1.24), (-1.12, 1.34, 1.24), 0.085, segs=14)
    obj_scrub = create_mesh_obj("Elec_ScrubberTower", bm_scrub, mat_steel, smooth=True, uv_mode="none")
    apply_cylindrical_uvs(obj_scrub.data, sc_cx, sc_cy, 0.38, 0.44, tiles_around=3.5, z_scale=0.85)

    # =========================================================================
    # 6. Stage 3: Front Cathode Stripping Station + 9-Roller Left Discharge Bed
    #    Line axis: by = -1.08, roller top surface = exact 0.650m (CONVEYOR_SURFACE_Z)
    # =========================================================================
    out_cy = -1.08

    bm_out = bmesh.new()
    # Stripping station base tray (bx: -0.60 .. +0.40, Z: 0.34 .. 0.61)
    add_box(bm_out, (-0.10, out_cy, 0.475), (1.00, 0.80, 0.27))
    # Stripping station front/back/right splash walls (left bx=-0.60 OPEN onto 9-roller bed!)
    add_box(bm_out, (-0.10, out_cy - 0.37, 0.84), (1.00, 0.06, 0.46))
    add_box(bm_out, (-0.10, out_cy + 0.37, 0.84), (1.00, 0.06, 0.46))
    add_box(bm_out, ( 0.37, out_cy, 0.84), (0.06, 0.68, 0.46))
    # Left 9-Roller Staging Bed side rails (bx: -0.60 .. -1.86, inner W=0.64, outer W=0.76)
    for sy in (out_cy - 0.35, out_cy + 0.35):
        add_box(bm_out, (-1.23, sy, 0.63), (1.26, 0.06, 0.16))
    for lx in (-0.74, -1.32, -1.92):
        for sy in (out_cy - 0.32, out_cy + 0.32):
            add_box(bm_out, (lx, sy, 0.445), (0.08, 0.07, 0.21))
    # Standardized 4-sided hollow Left Conveyor Outlet Portal (bx: -2.10 .. -1.84)
    add_hollow_duct_x(bm_out, -2.10, -1.84, out_cy, CONVEYOR_SURFACE_Z, CONVEYOR_INNER_W, CONVEYOR_CLEAR_H, 0.06)
    add_box(bm_out, (-2.10, out_cy, CONVEYOR_SURFACE_Z - 0.07), (0.06, CONVEYOR_OUTER_W + 0.06, 0.04))
    add_box(bm_out, (-2.10, out_cy, CONVEYOR_SURFACE_Z + CONVEYOR_CLEAR_H + 0.07), (0.06, CONVEYOR_OUTER_W + 0.06, 0.04))
    add_box(bm_out, (-2.10, out_cy - CONVEYOR_OUTER_W * 0.5 - 0.015, CONVEYOR_SURFACE_Z + CONVEYOR_CLEAR_H * 0.5),
            (0.06, 0.03, CONVEYOR_CLEAR_H + 0.10))
    add_box(bm_out, (-2.10, out_cy + CONVEYOR_OUTER_W * 0.5 + 0.015, CONVEYOR_SURFACE_Z + CONVEYOR_CLEAR_H * 0.5),
            (0.06, 0.03, CONVEYOR_CLEAR_H + 0.10))
    create_mesh_obj("Elec_OutputBayAndPortal", bm_out, mat_steel, smooth=False, bevel_width=0.005)

    # 9 Stainless Steel Rollers (top surface = exact 0.650m = CONVEYOR_SURFACE_Z!)
    bm_rollers = bmesh.new()
    for i in range(9):
        rx = -0.68 - i * 0.16
        add_cyl(bm_rollers, (rx, out_cy, CONVEYOR_SURFACE_Z - 0.042), 0.042, 0.042, 0.63, segs=14, rot_euler=(math.pi * 0.5, 0, 0))
    create_mesh_obj("Elec_OutputRollers", bm_rollers, mat_stainless, smooth=True)

    # Animated Pneumatic Cathode Stripping Jaws (strokes vertically down -0.22m to shear crystals off cathodes)
    bm_jaws = bmesh.new()
    for sy in (out_cy - 0.24, out_cy + 0.24):
        add_box(bm_jaws, (-0.10, sy, 1.14), (0.86, 0.07, 0.08))
    for sx in (-0.48, 0.28):
        add_box(bm_jaws, (sx, out_cy, 1.16), (0.07, 0.56, 0.08))
    create_mesh_obj("Elec_StripperJaws", bm_jaws, mat_hazard, smooth=False, bevel_width=0.004)

    # =========================================================================
    # 7. Front-Right Control Console, Progress Bars, LED, Terminals & 3 Decals
    # =========================================================================
    con_x, con_y = 1.32, -1.48
    bm_con = bmesh.new()
    add_box(bm_con, (con_x, con_y, 0.37), (0.48, 0.36, 0.06))
    add_box(bm_con, (con_x, con_y + 0.02, 0.64), (0.36, 0.26, 0.48))
    add_box(bm_con, (con_x, con_y - 0.01, 0.96), (0.58, 0.40, 0.26), rot_euler=(math.radians(24), 0, 0))
    add_box(bm_con, (con_x - 0.28, con_y - 0.01, 1.00), (0.04, 0.42, 0.26), rot_euler=(math.radians(24), 0, 0))
    add_box(bm_con, (con_x + 0.28, con_y - 0.01, 1.00), (0.04, 0.42, 0.26), rot_euler=(math.radians(24), 0, 0))
    create_mesh_obj("Elec_ControlCabinet", bm_con, mat_steel, smooth=False, bevel_width=0.007)

    bm_panel = bmesh.new()
    add_box(bm_panel, (con_x, con_y - 0.03, 1.08), (0.50, 0.34, 0.03), rot_euler=(math.radians(24), 0, 0))
    create_mesh_obj("Elec_ControlPanel", bm_panel, mat_dark, smooth=False, bevel_width=0.004)

    bm_dials = bmesh.new()
    for dx in (-0.13, 0.03):
        add_cyl(bm_dials, (con_x + dx, con_y + 0.04, 1.125), 0.058, 0.058, 0.024, segs=16, rot_euler=(math.radians(24), 0, 0))
    create_mesh_obj("Elec_ConsoleDials", bm_dials, mat_ceramic, smooth=True)

    for dx in (-0.13, 0.03):
        add_cyl(bm_brass, (con_x + dx, con_y + 0.04, 1.118), 0.068, 0.068, 0.024, segs=16, rot_euler=(math.radians(24), 0, 0))
    for kx in (-0.15, -0.05, 0.05):
        add_cyl(bm_brass, (con_x + kx, con_y - 0.09, 1.075), 0.024, 0.020, 0.040, segs=10, rot_euler=(math.radians(24), 0, 0))
    add_cyl(bm_brass, (con_x + 0.16, con_y - 0.06, 1.085), 0.040, 0.040, 0.025, segs=12, rot_euler=(math.radians(24), 0, 0))
    create_mesh_obj("Elec_ConsoleHardware", bm_brass, mat_brass, smooth=False)

    bm_btn = bmesh.new()
    add_cyl(bm_btn, (con_x + 0.16, con_y - 0.07, 1.110), 0.032, 0.026, 0.034, segs=12, rot_euler=(math.radians(24), 0, 0))
    add_cyl(bm_btn, (con_x + 0.16, con_y + 0.05, 1.132), 0.022, 0.022, 0.024, segs=10, rot_euler=(math.radians(24), 0, 0))
    create_mesh_obj("Elec_ConsoleButtons", bm_btn, mat_red, smooth=True)

    # 5 Front Progress Indicator Bars on front face of Stripping Station (by = -1.495)
    for i in range(5):
        bx_bar = 0.22 - i * 0.16
        bm_b = bmesh.new()
        add_box(bm_b, (bx_bar, -1.495, 0.84), (0.11, 0.03, 0.09))
        create_mesh_obj(f"Elec_Bar_{i}", bm_b, mat_bar, smooth=False)

    # Top Status Beacon LED
    bm_led = bmesh.new()
    add_cyl(bm_led, (bath_cx, 0.88, 3.00), 0.105, 0.095, 0.18, segs=14)
    create_mesh_obj("Elec_StatusLed", bm_led, mat_led, smooth=True)

    # Front Red (+X Blender -> -X Unity) & Blue (-X Blender -> +X Unity) Binding Posts
    bm_red = bmesh.new()
    add_cyl(bm_red, ( 0.15, -2.21, 0.24), 0.042, 0.042, 0.10, segs=12, rot_euler=(math.pi * 0.5, 0, 0))
    create_mesh_obj("Elec_RedTerminal", bm_red, mat_red, smooth=True)

    bm_blue = bmesh.new()
    add_cyl(bm_blue, (-0.15, -2.21, 0.24), 0.042, 0.042, 0.10, segs=12, rot_euler=(math.pi * 0.5, 0, 0))
    create_mesh_obj("Elec_BlueTerminal", bm_blue, mat_blue, smooth=True)

    # 3 Slightly-Crooked Riveted Metal Warning Plaques (protruding 9mm, +/-4.5 to 5.5 deg)
    create_decal_plate("Elec_Decal_HV", (con_x, con_y - 0.120, 0.64), 0.26, 0.24, 0.014,
                       (0.0, math.radians(5.0), 0.0), mat_warn_hv)
    create_decal_plate("Elec_Decal_Bath", (-0.70, -0.450, 0.95), 0.24, 0.22, 0.014,
                       (0.0, math.radians(-4.5), 0.0), mat_warn_hot)
    create_decal_plate("Elec_Decal_Outlet", (-1.97, -1.470, 0.92), 0.22, 0.22, 0.014,
                       (0.0, math.radians(5.5), 0.0), mat_warn_hv)

    # =========================================================================
    # 8. Save .blend & Export Triangulated OBJ with UVs & Normals
    # =========================================================================
    blend_path = os.path.join(OUT_DIR, "chemical_electrolyzer.blend")
    bpy.ops.wm.save_as_mainfile(filepath=blend_path)

    obj_path = os.path.join(OUT_DIR, "chemical_electrolyzer.obj")
    bpy.ops.wm.obj_export(
        filepath=obj_path,
        export_selected_objects=False,
        export_triangulated_mesh=True,
        export_normals=True,
        export_uv=True,
        export_materials=True,
        forward_axis='NEGATIVE_Z',
        up_axis='Y',
    )

    total_tris = 0
    mesh_count = 0
    for obj in bpy.data.objects:
        if obj.type == 'MESH':
            mesh_count += 1
            obj.data.calc_loop_triangles()
            tris = len(obj.data.loop_triangles)
            total_tris += tris
            if tris >= 300:
                print(f"  [Part] {obj.name}: {len(obj.data.vertices)} verts, {len(obj.data.polygons)} polys, {tris} tris")
    print(f"[ChemicalElectrolyzer] Exported 3x3 Electrowinning Cell Bank {obj_path} (parts={mesh_count}, total triangles={total_tris})")

    # =========================================================================
    # 9. Render Studio Previews (Hero Front-3/4 & Rear-3/4)
    # =========================================================================
    key_light = bpy.data.lights.new("KeyLight", type='SUN')
    key_light.energy = 3.2
    key_obj = bpy.data.objects.new("KeyLight", key_light)
    bpy.context.collection.objects.link(key_obj)
    key_obj.rotation_euler = (math.radians(48), math.radians(12), math.radians(32))

    fill_light = bpy.data.lights.new("FillLight", type='AREA')
    fill_light.energy = 280.0
    fill_light.size = 5.0
    fill_obj = bpy.data.objects.new("FillLight", fill_light)
    bpy.context.collection.objects.link(fill_obj)
    fill_obj.location = (-4.5, -5.0, 4.2)
    fill_obj.rotation_euler = (Vector((0, 0, 1.2)) - fill_obj.location).to_track_quat('-Z', 'Y').to_euler()

    render_preview((4.8, -5.8, 3.6), (0.0, 0.0, 1.25), os.path.join(OUT_DIR, "preview_hero.png"))
    render_preview((-4.8, 5.8, 3.6), (0.0, 0.0, 1.25), os.path.join(OUT_DIR, "preview_rear.png"))
    print("[ChemicalElectrolyzer] Rendered preview_hero.png and preview_rear.png")


if __name__ == "__main__":
    build_chemical_electrolyzer()
