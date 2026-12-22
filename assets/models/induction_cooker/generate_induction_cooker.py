import bpy
import bmesh
import math
import os
import time
from mathutils import Vector, Matrix, Euler

OUT_DIR = r"C:\Users\77578\.gemini\antigravity\scratch\Industrial Raft\assets\models\induction_cooker"
os.makedirs(OUT_DIR, exist_ok=True)

# =============================================================================
# Industrial Raft — Induction Cooker (IR_InductionCooker)
#   Designed to sit cleanly inside the vanilla CookingTable_Pot fuel slot.
#   Dimensions : 0.48m (W) x 0.44m (D) x 0.135m (H)
#   Coordinate System (VisualRoot = Identity in Unity):
#     Blender (bx, by, bz) -> Unity (-bx, bz, -by)
#     Front = -Y (Blender) -> +Z (Unity)
#     Rear  = +Y (Blender) -> -Z (Unity)
#   Front-Right Terminal Posts (-Y front):
#     Blender Red  = (+0.155, -0.228, 0.056) -> Unity (-0.155, 0.056, +0.228)
#     Blender Blue = (+0.195, -0.228, 0.056) -> Unity (-0.195, 0.056, +0.228)
#   Dynamic Parts (OUTSIDE AO UV packing — clean unit UV0):
#     - Induction_CoilGlow  : concentric ceramic-glass glowing heating rings
#     - Induction_StatusLed : front status indicator dome
#     - Induction_PowerBar  : front power level LED strip
# =============================================================================
BAKE_RES = 1024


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


def srgb_rgba(rgb, a=1.0):
    return (_s2l(rgb[0]), _s2l(rgb[1]), _s2l(rgb[2]), a)


def make_simple_mat(name, color, metallic=0.15, roughness=0.35, emission=None, emission_strength=0.0):
    mat = bpy.data.materials.new(name=name)
    mat.use_nodes = True
    nt = mat.node_tree
    bsdf = next((n for n in nt.nodes if n.type == 'BSDF_PRINCIPLED'), None)
    if bsdf:
        bsdf.inputs["Base Color"].default_value = srgb_rgba(color)
        bsdf.inputs["Metallic"].default_value = metallic
        bsdf.inputs["Roughness"].default_value = roughness
        if emission is not None and "Emission Color" in bsdf.inputs:
            bsdf.inputs["Emission Color"].default_value = srgb_rgba(emission)
            bsdf.inputs["Emission Strength"].default_value = emission_strength
    return mat


def make_stylized_bake_mat(name, color, metallic=0.35, roughness=0.55):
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
    noise.inputs["Scale"].default_value = 6.0
    noise.inputs["Detail"].default_value = 6.0
    noise.inputs["Roughness"].default_value = 0.60
    nt.links.new(geom.outputs["Position"], noise.inputs["Vector"])

    col_lin = (_s2l(color[0]), _s2l(color[1]), _s2l(color[2]))
    mix_col = nt.nodes.new("ShaderNodeMix")
    mix_col.data_type = 'RGBA'
    mix_col.inputs["A"].default_value = (col_lin[0] * 0.82, col_lin[1] * 0.84, col_lin[2] * 0.86, 1.0)
    mix_col.inputs["B"].default_value = (min(1.0, col_lin[0] * 1.15), min(1.0, col_lin[1] * 1.14), min(1.0, col_lin[2] * 1.12), 1.0)
    nt.links.new(noise.outputs["Fac"], mix_col.inputs["Factor"])

    ao = nt.nodes.new("ShaderNodeAmbientOcclusion")
    ao.samples = 16
    ao.only_local = False
    ao.inputs["Distance"].default_value = 0.16

    ao_pow = nt.nodes.new("ShaderNodeMath")
    ao_pow.operation = 'POWER'
    ao_pow.inputs[1].default_value = 1.35
    nt.links.new(ao.outputs["AO"], ao_pow.inputs[0])

    ao_clamp = nt.nodes.new("ShaderNodeMapRange")
    ao_clamp.name = "OUT_AO"
    ao_clamp.inputs["From Min"].default_value = 0.0
    ao_clamp.inputs["From Max"].default_value = 1.0
    ao_clamp.inputs["To Min"].default_value = 0.24
    ao_clamp.inputs["To Max"].default_value = 1.0
    ao_clamp.clamp = True
    nt.links.new(ao_pow.outputs["Value"], ao_clamp.inputs["Value"])

    mix_ao = nt.nodes.new("ShaderNodeMix")
    mix_ao.data_type = 'RGBA'
    mix_ao.blend_type = 'MULTIPLY'
    mix_ao.inputs["Factor"].default_value = 0.85
    nt.links.new(mix_col.outputs["Result"], mix_ao.inputs["A"])
    nt.links.new(ao_clamp.outputs["Result"], mix_ao.inputs["B"])
    nt.links.new(mix_ao.outputs["Result"], bsdf.inputs["Base Color"])

    bsdf.inputs["Metallic"].default_value = metallic
    bsdf.inputs["Roughness"].default_value = roughness
    return mat


def apply_unit_uvs(mesh):
    uv_layer = mesh.uv_layers.active or mesh.uv_layers.new(name="UVMap")
    for poly in mesh.polygons:
        for li in poly.loop_indices:
            uv_layer.data[li].uv = (0.5, 0.5)


def create_mesh_obj(name, bm, mat, smooth=False, unit_uv=False):
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name + "_Mesh")
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.data.materials.append(mat)
    if smooth:
        for p in mesh.polygons:
            p.use_smooth = True
    if unit_uv:
        apply_unit_uvs(mesh)
    return obj


def add_box(bm, center, size, rot_euler=(0.0, 0.0, 0.0), bevel=0.0):
    m = Matrix.Translation(Vector(center)) @ Euler(rot_euler, 'XYZ').to_matrix().to_4x4() @ Matrix.Diagonal((size[0], size[1], size[2], 1.0))
    ret = bmesh.ops.create_cube(bm, size=1.0, matrix=m)
    if bevel > 0.0:
        verts = ret["verts"]
        edges = list({e for v in verts for e in v.link_edges})
        bmesh.ops.bevel(bm, geom=edges, offset=bevel, segments=2, affect='EDGES', clamp_overlap=True)
    return ret["verts"]


def add_cyl(bm, center, r_bot, r_top, depth, segs=24, rot_euler=(0.0, 0.0, 0.0)):
    m = Matrix.Translation(Vector(center)) @ Euler(rot_euler, 'XYZ').to_matrix().to_4x4()
    ret = bmesh.ops.create_cone(
        bm,
        cap_ends=True,
        cap_tris=False,
        segments=segs,
        radius1=r_bot,
        radius2=r_top,
        depth=depth,
        matrix=m,
    )
    return ret["verts"]


def add_torus_ring(bm, center, major_r, minor_r, major_segs=48, minor_segs=12):
    cx, cy, cz = center
    ring_verts = []
    for i in range(major_segs):
        theta = 2.0 * math.pi * i / major_segs
        ct, st = math.cos(theta), math.sin(theta)
        loop = []
        for j in range(minor_segs):
            phi = 2.0 * math.pi * j / minor_segs
            cp, sp = math.cos(phi), math.sin(phi)
            r = major_r + minor_r * cp
            x = cx + r * ct
            y = cy + r * st
            z = cz + minor_r * sp
            loop.append(bm.verts.new((x, y, z)))
        ring_verts.append(loop)
    for i in range(major_segs):
        ni = (i + 1) % major_segs
        for j in range(minor_segs):
            nj = (j + 1) % minor_segs
            bm.faces.new((ring_verts[i][j], ring_verts[ni][j], ring_verts[ni][nj], ring_verts[i][nj]))


def bake_ao_map(bake_objs, source_bake_mats):
    t0 = time.time()
    bpy.context.scene.render.engine = 'CYCLES'
    bpy.context.scene.cycles.device = 'CPU'
    bpy.context.scene.cycles.samples = 16
    bpy.context.scene.cycles.use_adaptive_sampling = False
    bpy.context.scene.render.bake.margin = 4
    bpy.context.scene.render.bake.margin_type = 'ADJACENT_FACES'
    bpy.context.scene.render.bake.use_clear = True

    bpy.ops.object.select_all(action='DESELECT')
    for o in bake_objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = bake_objs[0]

    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(angle_limit=math.radians(66.0), island_margin=0.0, scale_to_bounds=False)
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

    ao_img = bpy.data.images.new("induction_cooker_ao", width=BAKE_RES, height=BAKE_RES, alpha=False)
    ao_img.colorspace_settings.name = 'Non-Color'

    saved_links = []
    temp_nodes = []
    for mat in source_bake_mats:
        nt = mat.node_tree
        out = nt.nodes.get("MatOutput")
        ao_node = nt.nodes.get("OUT_AO")
        if out is None or ao_node is None:
            continue
        for link in list(out.inputs["Surface"].links):
            saved_links.append((nt, link.from_socket, out.inputs["Surface"]))
            nt.links.remove(link)
        emis = nt.nodes.new("ShaderNodeEmission")
        nt.links.new(ao_node.outputs["Result"], emis.inputs["Color"])
        nt.links.new(emis.outputs["Emission"], out.inputs["Surface"])

        tex = nt.nodes.new("ShaderNodeTexImage")
        tex.image = ao_img
        tex.select = True
        nt.nodes.active = tex
        temp_nodes.append((nt, emis, tex))

    bpy.ops.object.bake(type='EMIT')
    ao_path = os.path.join(OUT_DIR, "induction_cooker_ao.png")
    ao_img.filepath_raw = ao_path
    ao_img.file_format = 'PNG'
    ao_img.save()

    for nt, emis, tex in temp_nodes:
        nt.nodes.remove(emis)
        nt.nodes.remove(tex)
    for nt, from_sock, to_sock in saved_links:
        nt.links.new(from_sock, to_sock)

    print(f"[InductionCooker] Baked AO map ({BAKE_RES}x{BAKE_RES}) to {ao_path} in {time.time() - t0:.2f}s")


def render_preview(cam_loc, target_loc, out_path):
    scene = bpy.context.scene
    scene.render.engine = 'CYCLES'
    scene.cycles.device = 'CPU'
    scene.cycles.samples = 24
    scene.render.resolution_x = 640
    scene.render.resolution_y = 480
    scene.render.film_transparent = True

    cam_data = bpy.data.cameras.new("PreviewCam")
    cam_data.lens = 52
    cam_obj = bpy.data.objects.new("PreviewCam", cam_data)
    bpy.context.collection.objects.link(cam_obj)
    cam_obj.location = Vector(cam_loc)
    direction = Vector(target_loc) - cam_obj.location
    cam_obj.rotation_euler = direction.to_track_quat('-Z', 'Y').to_euler()
    scene.camera = cam_obj

    scene.render.filepath = out_path
    bpy.ops.render.render(write_still=True)

    bpy.data.objects.remove(cam_obj, do_unlink=True)
    bpy.data.cameras.remove(cam_data, do_unlink=True)


def build_induction_cooker():
    clear_scene()

    # Structural baked materials (multi-slot PBR + Cycles Contact AO)
    mat_cast_iron = make_stylized_bake_mat("Mat_CastIron", (0.20, 0.22, 0.25), metallic=0.75, roughness=0.52)
    mat_brushed_steel = make_stylized_bake_mat("Mat_BrushedSteel", (0.68, 0.71, 0.75), metallic=0.88, roughness=0.30)
    mat_ceramic_glass = make_stylized_bake_mat("Mat_CeramicGlass", (0.05, 0.055, 0.065), metallic=0.05, roughness=0.10)
    mat_copper_coil = make_stylized_bake_mat("Mat_CopperCoil", (0.78, 0.42, 0.20), metallic=0.90, roughness=0.28)
    mat_rubber_feet = make_stylized_bake_mat("Mat_RubberFeet", (0.11, 0.12, 0.13), metallic=0.02, roughness=0.80)
    mat_hazard = make_stylized_bake_mat("Mat_HazardYellow", (0.88, 0.64, 0.12), metallic=0.12, roughness=0.48)

    # Dynamic / emissive unbaked materials (clean unit UV0)
    mat_coil_glow = make_simple_mat("Mat_CoilGlow", (1.0, 0.28, 0.05), metallic=0.05, roughness=0.20, emission=(1.0, 0.28, 0.04), emission_strength=4.5)
    mat_status_led = make_simple_mat("Mat_StatusLed", (0.16, 0.96, 0.60), metallic=0.05, roughness=0.18, emission=(0.16, 0.96, 0.60), emission_strength=3.5)
    mat_power_bar = make_simple_mat("Mat_PowerBar", (0.18, 0.85, 1.0), metallic=0.05, roughness=0.18, emission=(0.18, 0.85, 1.0), emission_strength=2.8)
    mat_term_red = make_simple_mat("Mat_TerminalRed", (0.88, 0.16, 0.14), metallic=0.18, roughness=0.35)
    mat_term_blue = make_simple_mat("Mat_TerminalBlue", (0.16, 0.44, 0.90), metallic=0.18, roughness=0.35)

    source_bake_mats = [
        mat_cast_iron, mat_brushed_steel, mat_ceramic_glass,
        mat_copper_coil, mat_rubber_feet, mat_hazard
    ]
    bake_objs = []

    # 1. Four heavy rubber leveling feet (Z = 0.000 .. 0.020)
    bm_feet = bmesh.new()
    for sx in (-0.195, 0.195):
        for sy in (-0.175, 0.175):
            add_cyl(bm_feet, (sx, sy, 0.010), 0.028, 0.024, 0.020, segs=18)
    bake_objs.append(create_mesh_obj("Induction_RubberFeet", bm_feet, mat_rubber_feet, smooth=True))

    # 2. Main cast-iron industrial chassis body (Z = 0.018 .. 0.112)
    bm_chassis = bmesh.new()
    add_box(bm_chassis, (0.0, 0.0, 0.064), (0.460, 0.420, 0.092), bevel=0.008)
    # Recessed front control fascia housing (-Y front)
    add_box(bm_chassis, (-0.035, -0.208, 0.058), (0.295, 0.036, 0.058), rot_euler=(math.radians(-16.0), 0.0, 0.0), bevel=0.004)
    # Side cooling louver fins (+/- X)
    for sx in (-0.232, 0.232):
        for i in range(5):
            ly = -0.10 + i * 0.05
            add_box(bm_chassis, (sx, ly, 0.062), (0.012, 0.026, 0.044), bevel=0.002)
    # Rear exhaust grille block (+Y rear)
    add_box(bm_chassis, (0.0, 0.212, 0.064), (0.28, 0.014, 0.056), bevel=0.003)
    # Front-right miniature waterproof terminal junction housing
    add_box(bm_chassis, (0.175, -0.212, 0.056), (0.082, 0.032, 0.050), bevel=0.004)
    bake_objs.append(create_mesh_obj("Induction_Chassis", bm_chassis, mat_cast_iron, smooth=False))

    # 3. Brushed stainless-steel top bezel rim, corner bumpers, bolts & control knob
    bm_steel = bmesh.new()
    # Top stepped rim (Z = 0.110 .. 0.128)
    add_box(bm_steel, (0.0, 0.0, 0.118), (0.476, 0.436, 0.018), bevel=0.005)
    # Four raised corner pot-centering guard lugs
    for sx in (-0.210, 0.210):
        for sy in (-0.190, 0.190):
            add_box(bm_steel, (sx, sy, 0.130), (0.042, 0.042, 0.012), bevel=0.003)
            # Corner hex bolt heads
            add_cyl(bm_steel, (sx * 0.96, sy * 0.96, 0.138), 0.008, 0.008, 0.006, segs=6)
    # Rotary heat control dial on front fascia (-Y)
    add_cyl(bm_steel, (-0.125, -0.228, 0.058), 0.018, 0.016, 0.020, segs=20, rot_euler=(math.radians(74.0), 0.0, 0.0))
    # Terminal mounting washers
    add_cyl(bm_steel, (0.155, -0.226, 0.056), 0.010, 0.010, 0.006, segs=14, rot_euler=(math.radians(90.0), 0.0, 0.0))
    add_cyl(bm_steel, (0.195, -0.226, 0.056), 0.010, 0.010, 0.006, segs=14, rot_euler=(math.radians(90.0), 0.0, 0.0))
    bake_objs.append(create_mesh_obj("Induction_SteelTrim", bm_steel, mat_brushed_steel, smooth=True))

    # 4. Industrial hazard accent strips on left/right upper shoulders
    bm_hazard = bmesh.new()
    for sx in (-0.236, 0.236):
        add_box(bm_hazard, (sx, 0.0, 0.102), (0.008, 0.320, 0.014), bevel=0.001)
    bake_objs.append(create_mesh_obj("Induction_HazardTrim", bm_hazard, mat_hazard, smooth=False))

    # 5. Dark microcrystalline ceramic-glass cooktop plate (Z = 0.122 .. 0.131)
    bm_glass = bmesh.new()
    add_cyl(bm_glass, (0.0, 0.01, 0.127), 0.185, 0.182, 0.009, segs=48)
    bake_objs.append(create_mesh_obj("Induction_CeramicPlate", bm_glass, mat_ceramic_glass, smooth=True))

    # 6. Visible copper induction coil rings recessed slightly onto the glass surface
    bm_copper = bmesh.new()
    for r_coil in (0.055, 0.088, 0.120, 0.150):
        add_torus_ring(bm_copper, (0.0, 0.01, 0.131), r_coil, 0.0038, major_segs=44, minor_segs=10)
    bake_objs.append(create_mesh_obj("Induction_CopperCoil", bm_copper, mat_copper_coil, smooth=True))

    # 7. Dynamic Parts (OUTSIDE AO bake — clean unit UV0)
    # 7a. Glowing electromagnetic heating rings (between copper coils, slightly raised)
    bm_glow = bmesh.new()
    for r_glow in (0.072, 0.104, 0.135):
        add_torus_ring(bm_glow, (0.0, 0.01, 0.1325), r_glow, 0.0046, major_segs=48, minor_segs=10)
    create_mesh_obj("Induction_CoilGlow", bm_glow, mat_coil_glow, smooth=True, unit_uv=True)

    # 7b. Front status LED dome
    bm_led = bmesh.new()
    add_cyl(bm_led, (-0.068, -0.226, 0.060), 0.009, 0.007, 0.012, segs=16, rot_euler=(math.radians(74.0), 0.0, 0.0))
    create_mesh_obj("Induction_StatusLed", bm_led, mat_status_led, smooth=True, unit_uv=True)

    # 7c. Front digital power indicator bar
    bm_bar = bmesh.new()
    add_box(bm_bar, (0.025, -0.224, 0.060), (0.115, 0.008, 0.016), rot_euler=(math.radians(-16.0), 0.0, 0.0))
    create_mesh_obj("Induction_PowerBar", bm_bar, mat_power_bar, smooth=False, unit_uv=True)

    # 7d. Red (+) and Blue (-) binding posts
    bm_red = bmesh.new()
    add_cyl(bm_red, (0.155, -0.233, 0.056), 0.007, 0.006, 0.016, segs=14, rot_euler=(math.radians(90.0), 0.0, 0.0))
    create_mesh_obj("Induction_TerminalRed", bm_red, mat_term_red, smooth=True, unit_uv=True)

    bm_blue = bmesh.new()
    add_cyl(bm_blue, (0.195, -0.233, 0.056), 0.007, 0.006, 0.016, segs=14, rot_euler=(math.radians(90.0), 0.0, 0.0))
    create_mesh_obj("Induction_TerminalBlue", bm_blue, mat_term_blue, smooth=True, unit_uv=True)

    # 8. Bake Cycles Contact AO -> Save .blend -> Export .obj -> Previews
    bake_ao_map(bake_objs, source_bake_mats)

    blend_path = os.path.join(OUT_DIR, "induction_cooker.blend")
    obj_path = os.path.join(OUT_DIR, "induction_cooker.obj")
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
    usemtls = sorted({m.name for o in mesh_objs for m in o.data.materials if m})
    for o in sorted(mesh_objs, key=lambda x: x.name):
        total_tris += sum(max(0, len(p.vertices) - 2) for p in o.data.polygons)
    print(f"[InductionCooker] Exported {obj_path} (parts={len(mesh_objs)}, total_tris={total_tris})")
    print(f"[InductionCooker] usemtl slots ({len(usemtls)}): {', '.join(usemtls)}")

    # Studio 3-point lighting for previews
    for lname, lloc, lrot, energy, lcol in [
        ("KeySun", (2.0, -2.6, 2.8), (math.radians(48), 0.0, math.radians(36)), 3.6, (1.0, 0.96, 0.88)),
        ("FillSun", (-2.2, -1.6, 1.8), (math.radians(55), 0.0, math.radians(-52)), 1.5, (0.76, 0.88, 1.0)),
        ("RimSun", (0.0, 2.8, 2.2), (math.radians(130), 0.0, 0.0), 1.4, (0.95, 0.90, 0.85)),
    ]:
        ldata = bpy.data.lights.new(lname, type='SUN')
        ldata.energy = energy
        ldata.color = lcol
        lobj = bpy.data.objects.new(lname, ldata)
        bpy.context.collection.objects.link(lobj)
        lobj.location = Vector(lloc)
        lobj.rotation_euler = Euler(lrot, 'XYZ')

    render_preview((0.68, -0.78, 0.56), (0.0, 0.0, 0.065), os.path.join(OUT_DIR, "preview_hero.png"))
    render_preview((-0.68, 0.78, 0.52), (0.0, 0.0, 0.065), os.path.join(OUT_DIR, "preview_rear.png"))
    print("[InductionCooker] Rendered preview_hero.png and preview_rear.png")


if __name__ == "__main__":
    build_induction_cooker()
