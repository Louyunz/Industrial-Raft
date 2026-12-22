import bpy
import bmesh
import math
import os
import time
from mathutils import Vector, Matrix, Euler

OUT_DIR = r"C:\Users\77578\.gemini\antigravity\scratch\Industrial Raft\assets\models\multimeter"
os.makedirs(OUT_DIR, exist_ok=True)

# =============================================================================
# Industrial Raft — Digital Multimeter (IR_Multimeter, 29034)
#   Coordinate System (Unity local space):
#     Front face (LCD / dial / jacks) faces -Z (toward the player camera).
#     +Y = Up, +X = Right (in player view when screen -Z faces player).
#     Blender (bx, by, bz) -> Unity (-bx, bz, -by)
#     Unity   (ux, uy, uz) -> Blender (-ux, -uz, uy)
# =============================================================================
BAKE_RES = 1024


def u2b(ux, uy, uz):
    return Vector((-ux, -uz, uy))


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


def make_bake_mat(name, color, metallic=0.15, roughness=0.48, emission=None, emission_strength=0.0, ao_only_local=False):
    mat = bpy.data.materials.new(name=name)
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()

    out = nt.nodes.new("ShaderNodeOutputMaterial")
    out.location = (520, 0)
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    bsdf.location = (220, 120)
    bsdf.inputs["Base Color"].default_value = srgb_rgba(color)
    bsdf.inputs["Metallic"].default_value = metallic
    bsdf.inputs["Roughness"].default_value = roughness
    if emission is not None and emission_strength > 0.0:
        if "Emission Color" in bsdf.inputs:
            bsdf.inputs["Emission Color"].default_value = srgb_rgba(emission)
            bsdf.inputs["Emission Strength"].default_value = emission_strength
        elif "Emission" in bsdf.inputs:
            bsdf.inputs["Emission"].default_value = srgb_rgba(emission)
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])

    # Cycles Contact AO node for AO bake pass
    ao = nt.nodes.new("ShaderNodeAmbientOcclusion")
    ao.location = (-160, -180)
    ao.samples = 16
    ao.only_local = ao_only_local
    ao.inputs["Distance"].default_value = 0.05
    ao.inputs["Color"].default_value = (1.0, 1.0, 1.0, 1.0)

    ramp = nt.nodes.new("ShaderNodeValToRGB")
    ramp.location = (40, -180)
    ramp.color_ramp.elements[0].position = 0.05
    ramp.color_ramp.elements[0].color = (0.36, 0.36, 0.36, 1.0)
    ramp.color_ramp.elements[1].position = 0.94
    ramp.color_ramp.elements[1].color = (1.0, 1.0, 1.0, 1.0)
    nt.links.new(ao.outputs["AO"], ramp.inputs["Fac"])

    ao_emit = nt.nodes.new("ShaderNodeEmission")
    ao_emit.location = (280, -180)
    ao_emit.name = "OUT_AO"
    ao_emit.inputs["Strength"].default_value = 1.0
    nt.links.new(ramp.outputs["Color"], ao_emit.inputs["Color"])

    return mat


def add_box_u(bm, center_u, size_u, bevel_w=0.0, bevel_segs=2, rot_b=(0.0, 0.0, 0.0)):
    cb = u2b(*center_u)
    sb = (size_u[0], size_u[2], size_u[1])
    mat = Matrix.Translation(cb) @ Euler(rot_b, 'XYZ').to_matrix().to_4x4() @ Matrix.Diagonal((sb[0], sb[1], sb[2], 1.0))
    ret = bmesh.ops.create_cube(bm, size=1.0, matrix=mat)
    verts = ret["verts"]
    if bevel_w > 0.0:
        edges = list({e for v in verts for e in v.link_edges})
        bmesh.ops.bevel(bm, geom=edges, offset=bevel_w, segments=bevel_segs, affect='EDGES', clamp_overlap=True)
    return verts


def add_cyl_u(bm, center_u, r1, r2, depth, segs=24, rot_b=(0.0, 0.0, 0.0)):
    cb = u2b(*center_u)
    mat = Matrix.Translation(cb) @ Euler(rot_b, 'XYZ').to_matrix().to_4x4()
    ret = bmesh.ops.create_cone(
        bm,
        cap_ends=True,
        cap_tris=False,
        segments=segs,
        radius1=r1,
        radius2=r2,
        depth=depth,
        matrix=mat,
    )
    return ret["verts"]


def create_mesh_obj(name, bm, mat, smooth=True):
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.data.materials.append(mat)
    if smooth:
        for p in obj.data.polygons:
            p.use_smooth = True
    return obj


def bake_ao_map(bake_objs, source_mats):
    t0 = time.time()
    bpy.ops.object.select_all(action='DESELECT')
    for o in bake_objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = bake_objs[0]

    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(angle_limit=math.radians(66.0), island_margin=0.0, area_weight=0.0, correct_aspect=True, scale_to_bounds=False)
    bpy.ops.uv.average_islands_scale()
    bpy.ops.uv.pack_islands(rotate=True, rotate_method='ANY', scale=True, merge_overlap=False, margin_method='FRACTION', margin=0.0015, shape_method='CONCAVE')
    bpy.ops.object.mode_set(mode='OBJECT')

    ao_img = bpy.data.images.new("Multimeter_AO", width=BAKE_RES, height=BAKE_RES, alpha=False)
    ao_img.colorspace_settings.name = 'Non-Color'

    img_nodes = []
    for m in source_mats:
        nt = m.node_tree
        out = next((n for n in nt.nodes if n.type == 'OUTPUT_MATERIAL'), None)
        ao_emit = nt.nodes.get("OUT_AO")
        if out and ao_emit:
            nt.links.new(ao_emit.outputs["Emission"], out.inputs["Surface"])
        tex = nt.nodes.new("ShaderNodeTexImage")
        tex.image = ao_img
        nt.nodes.active = tex
        img_nodes.append((nt, tex))

    scene = bpy.context.scene
    scene.render.engine = 'CYCLES'
    scene.cycles.device = 'CPU'
    scene.cycles.samples = 16
    scene.cycles.use_denoising = False
    scene.render.bake.margin = 4
    if hasattr(scene.render.bake, "margin_type"):
        scene.render.bake.margin_type = 'ADJACENT_FACES'
    scene.render.bake.use_clear = True

    bpy.ops.object.bake(type='EMIT')

    ao_path = os.path.join(OUT_DIR, "multimeter_ao.png")
    ao_img.filepath_raw = ao_path
    ao_img.file_format = 'PNG'
    ao_img.save()

    for m in source_mats:
        nt = m.node_tree
        out = next((n for n in nt.nodes if n.type == 'OUTPUT_MATERIAL'), None)
        bsdf = next((n for n in nt.nodes if n.type == 'BSDF_PRINCIPLED'), None)
        if out and bsdf:
            nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
    for nt, tex in img_nodes:
        nt.nodes.remove(tex)

    print(f"[Multimeter] Baked Contact AO ({BAKE_RES}x{BAKE_RES}) in {time.time() - t0:.1f}s -> {ao_path}")


def render_preview(cam_loc, target_loc, out_path):
    scene = bpy.context.scene
    scene.render.engine = 'CYCLES'
    scene.cycles.device = 'CPU'
    scene.cycles.samples = 32
    scene.render.resolution_x = 800
    scene.render.resolution_y = 800
    scene.render.filepath = out_path
    scene.render.image_settings.file_format = 'PNG'
    scene.world.use_nodes = True
    bg = scene.world.node_tree.nodes.get("Background")
    if bg:
        bg.inputs["Color"].default_value = (0.12, 0.15, 0.19, 1.0)
        bg.inputs["Strength"].default_value = 0.75

    cam_data = bpy.data.cameras.new("PreviewCam")
    cam_data.lens = 50
    cam_obj = bpy.data.objects.new("PreviewCam", cam_data)
    bpy.context.collection.objects.link(cam_obj)
    cam_obj.location = Vector(cam_loc)
    direction = Vector(target_loc) - cam_obj.location
    cam_obj.rotation_euler = direction.to_track_quat('-Z', 'Y').to_euler()
    scene.camera = cam_obj
    bpy.ops.render.render(write_still=True)
    bpy.data.objects.remove(cam_obj, do_unlink=True)
    bpy.data.cameras.remove(cam_data, do_unlink=True)


def build_multimeter():
    clear_scene()

    mat_holster = make_bake_mat("Mat_HolsterYellow", (0.91, 0.62, 0.08), metallic=0.04, roughness=0.52)
    mat_body = make_bake_mat("Mat_DarkBody", (0.14, 0.17, 0.21), metallic=0.14, roughness=0.46)
    mat_bezel = make_bake_mat("Mat_BezelDark", (0.07, 0.09, 0.11), metallic=0.20, roughness=0.38)
    mat_dial = make_bake_mat("Mat_DialDark", (0.22, 0.26, 0.31), metallic=0.22, roughness=0.44, ao_only_local=True)
    mat_dial_pointer = make_bake_mat("Mat_DialPointer", (0.91, 0.62, 0.08), metallic=0.04, roughness=0.52, ao_only_local=True)
    mat_btn_accent = make_bake_mat("Mat_BtnAccent", (0.92, 0.56, 0.10), metallic=0.05, roughness=0.45)
    mat_btn_dark = make_bake_mat("Mat_BtnDark", (0.28, 0.33, 0.39), metallic=0.08, roughness=0.48)
    mat_red = make_bake_mat("Mat_RedProbe", (0.86, 0.16, 0.14), metallic=0.10, roughness=0.40)
    mat_black = make_bake_mat("Mat_BlackProbe", (0.09, 0.10, 0.12), metallic=0.10, roughness=0.46)
    mat_steel = make_bake_mat("Mat_Steel", (0.82, 0.86, 0.90), metallic=0.90, roughness=0.26)
    mat_brass = make_bake_mat("Mat_Brass", (0.84, 0.66, 0.22), metallic=0.88, roughness=0.30)
    mat_lcd = make_bake_mat("Mat_LcdScreen", (0.06, 0.22, 0.26), metallic=0.05, roughness=0.18,
                            emission=(0.14, 0.78, 0.72), emission_strength=1.6)
    mat_led = make_bake_mat("Mat_StatusLed", (0.16, 0.95, 0.54), metallic=0.05, roughness=0.22,
                            emission=(0.18, 0.96, 0.56), emission_strength=3.4)

    bake_mats = [
        mat_holster, mat_body, mat_bezel, mat_dial, mat_dial_pointer,
        mat_btn_accent, mat_btn_dark, mat_red, mat_black,
        mat_steel, mat_brass,
    ]
    objs = []

    # 1. Rugged yellow rubber holster with corner bumpers, side grip ribs, and top brow hood
    bm = bmesh.new()
    add_box_u(bm, (0.0, 0.0, 0.004), (0.120, 0.194, 0.036), bevel_w=0.008, bevel_segs=3)
    for sx in (-1.0, 1.0):
        for sy in (-1.0, 1.0):
            add_box_u(bm, (sx * 0.055, sy * 0.088, 0.002), (0.018, 0.026, 0.041), bevel_w=0.004, bevel_segs=2)
    for sx in (-1.0, 1.0):
        for i in range(6):
            ry = -0.050 + i * 0.018
            add_box_u(bm, (sx * 0.0615, ry, 0.003), (0.005, 0.009, 0.024), bevel_w=0.0012, bevel_segs=1)
    add_box_u(bm, (0.0, 0.095, -0.011), (0.098, 0.010, 0.016), bevel_w=0.002, bevel_segs=2)
    for sx in (-1.0, 1.0):
        add_box_u(bm, (sx * 0.064, 0.010, 0.005), (0.012, 0.026, 0.014), bevel_w=0.002, bevel_segs=1)
    objs.append(create_mesh_obj("Meter_Holster", bm, mat_holster))

    # 2. Inner dark charcoal ABS body & rear tilt stand
    bm = bmesh.new()
    add_box_u(bm, (0.0, 0.0, -0.003), (0.106, 0.178, 0.030), bevel_w=0.004, bevel_segs=2)
    add_box_u(bm, (0.0, 0.0, -0.0165), (0.102, 0.172, 0.004), bevel_w=0.0015, bevel_segs=1)
    add_box_u(bm, (0.0, -0.012, 0.0235), (0.072, 0.108, 0.005), bevel_w=0.002, bevel_segs=1)
    objs.append(create_mesh_obj("Meter_Body", bm, mat_body))

    # 3. Recessed LCD bezel frame + dial surround
    bm = bmesh.new()
    add_box_u(bm, (0.0, 0.085, -0.0185), (0.096, 0.007, 0.005), bevel_w=0.001, bevel_segs=1)
    add_box_u(bm, (0.0, -0.009, -0.0185), (0.096, 0.007, 0.005), bevel_w=0.001, bevel_segs=1)
    add_box_u(bm, (-0.0465, 0.038, -0.0185), (0.007, 0.096, 0.005), bevel_w=0.001, bevel_segs=1)
    add_box_u(bm, (0.0465, 0.038, -0.0185), (0.007, 0.096, 0.005), bevel_w=0.001, bevel_segs=1)
    add_box_u(bm, (0.0, 0.038, -0.0168), (0.088, 0.088, 0.002))
    add_cyl_u(bm, (0.0, -0.050, -0.0182), 0.0245, 0.0235, 0.004, segs=32, rot_b=(math.radians(90.0), 0.0, 0.0))
    objs.append(create_mesh_obj("Meter_Bezel", bm, mat_bezel))

    # 4. Static LCD Screen face (dynamic/emissive: kept OUTSIDE AO UV packing)
    bm = bmesh.new()
    add_box_u(bm, (0.0, 0.038, -0.0186), (0.086, 0.086, 0.0016))
    create_mesh_obj("Meter_LcdScreen", bm, mat_lcd, smooth=False)

    # 5. Status LED bar (dynamic/emissive: kept OUTSIDE AO UV packing)
    bm = bmesh.new()
    add_box_u(bm, (0.036, 0.085, -0.0205), (0.015, 0.0045, 0.003), bevel_w=0.0008, bevel_segs=1)
    create_mesh_obj("Meter_StatusLed", bm, mat_led, smooth=False)

    # 6. Function buttons row below LCD (uy = -0.020)
    bm_acc = bmesh.new()
    add_box_u(bm_acc, (-0.033, -0.020, -0.0195), (0.018, 0.0085, 0.0055), bevel_w=0.0015, bevel_segs=2)
    objs.append(create_mesh_obj("Meter_BtnAccent", bm_acc, mat_btn_accent))

    bm_btn = bmesh.new()
    for bx in (-0.011, 0.011, 0.033):
        add_box_u(bm_btn, (bx, -0.020, -0.0195), (0.018, 0.0085, 0.0055), bevel_w=0.0015, bevel_segs=2)
    objs.append(create_mesh_obj("Meter_BtnDark", bm_btn, mat_btn_dark))

    # 7. Rotary Dial Knob + yellow pointer (pivoted at Unity (0, -0.050, -0.0205))
    bm = bmesh.new()
    add_cyl_u(bm, (0.0, -0.050, -0.0205), 0.0195, 0.0180, 0.006, segs=32, rot_b=(math.radians(90.0), 0.0, 0.0))
    add_box_u(bm, (0.0, -0.050, -0.0245), (0.0085, 0.033, 0.007), bevel_w=0.0018, bevel_segs=2)
    objs.append(create_mesh_obj("Meter_DialKnob", bm, mat_dial))

    bm = bmesh.new()
    add_box_u(bm, (0.0, -0.038, -0.0282), (0.0045, 0.009, 0.0022), bevel_w=0.0005, bevel_segs=1)
    objs.append(create_mesh_obj("Meter_DialPointer", bm, mat_dial_pointer))

    bm = bmesh.new()
    for k in range(9):
        ang = math.radians(-120.0 + k * 30.0)
        tx = math.sin(ang) * 0.0275
        ty = -0.050 + math.cos(ang) * 0.0275
        add_box_u(bm, (tx, ty, -0.0186), (0.0022, 0.0045, 0.0016), rot_b=(0.0, ang, 0.0))
    objs.append(create_mesh_obj("Meter_DialTicks", bm, mat_steel, smooth=False))

    # 8. Bottom safety-shrouded banana jacks (10A red, COM black, V/W red)
    bm_jr = bmesh.new()
    for jx in (-0.030, 0.030):
        add_cyl_u(bm_jr, (jx, -0.079, -0.0195), 0.0082, 0.0076, 0.0055, segs=20, rot_b=(math.radians(90.0), 0.0, 0.0))
    objs.append(create_mesh_obj("Meter_JacksRed", bm_jr, mat_red))

    bm_jb = bmesh.new()
    add_cyl_u(bm_jb, (0.0, -0.079, -0.0195), 0.0082, 0.0076, 0.0055, segs=20, rot_b=(math.radians(90.0), 0.0, 0.0))
    objs.append(create_mesh_obj("Meter_JacksBlack", bm_jb, mat_black))

    bm_br = bmesh.new()
    for jx in (-0.030, 0.0, 0.030):
        add_cyl_u(bm_br, (jx, -0.079, -0.0212), 0.0042, 0.0042, 0.0032, segs=16, rot_b=(math.radians(90.0), 0.0, 0.0))
    objs.append(create_mesh_obj("Meter_JackContacts", bm_br, mat_brass))

    # 9. Side docked Red (+) and Black (-) ergonomic test probes with steel tips
    def add_probe_handle(bm_target, sx):
        px = sx * 0.068
        add_cyl_u(bm_target, (px, -0.034, 0.005), 0.0038, 0.0052, 0.016, segs=14)
        add_cyl_u(bm_target, (px, 0.008, 0.005), 0.0064, 0.0068, 0.070, segs=16)
        add_cyl_u(bm_target, (px, 0.045, 0.005), 0.0102, 0.0095, 0.007, segs=16)
        add_cyl_u(bm_target, (px, 0.056, 0.005), 0.0060, 0.0038, 0.016, segs=14)

    bm_pr = bmesh.new()
    add_probe_handle(bm_pr, 1.0)
    objs.append(create_mesh_obj("Meter_ProbeRed", bm_pr, mat_red))

    bm_pb = bmesh.new()
    add_probe_handle(bm_pb, -1.0)
    objs.append(create_mesh_obj("Meter_ProbeBlack", bm_pb, mat_black))

    bm_pt = bmesh.new()
    for sx in (-1.0, 1.0):
        px = sx * 0.068
        add_cyl_u(bm_pt, (px, 0.078, 0.005), 0.0020, 0.0014, 0.028, segs=12)
        add_cyl_u(bm_pt, (px, 0.095, 0.005), 0.0014, 0.0003, 0.007, segs=12)
    objs.append(create_mesh_obj("Meter_ProbeTips", bm_pt, mat_steel))

    # Bake Contact AO -> Save .blend -> Export .obj
    bake_ao_map(objs, bake_mats)

    blend_path = os.path.join(OUT_DIR, "multimeter.blend")
    obj_path = os.path.join(OUT_DIR, "multimeter.obj")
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

    mesh_objs = [o for o in bpy.context.scene.objects if o.type == 'MESH']
    total_tris = sum(sum(max(0, len(p.vertices) - 2) for p in o.data.polygons) for o in mesh_objs)
    usemtls = sorted({m.name for o in mesh_objs for m in o.data.materials if m})
    print(f"[Multimeter] Exported {obj_path} (parts={len(mesh_objs)}, total_tris={total_tris})")
    print(f"[Multimeter] usemtl slots ({len(usemtls)}): {', '.join(usemtls)}")

    # Studio preview render (front 3/4 hero view; front face is +Y in Blender since u2b(-0.02) -> +0.02)
    for lname, lloc, lrot, energy, lcol in [
        ("KeySun", (1.2, 2.0, 2.0), (math.radians(-45), 0.0, math.radians(145)), 3.2, (1.0, 0.96, 0.90)),
        ("FillSun", (-1.5, 1.5, 1.2), (math.radians(-55), 0.0, math.radians(-135)), 1.5, (0.78, 0.88, 1.0)),
    ]:
        ldata = bpy.data.lights.new(lname, type='SUN')
        ldata.energy = energy
        ldata.color = lcol
        lobj = bpy.data.objects.new(lname, ldata)
        bpy.context.collection.objects.link(lobj)
        lobj.location = Vector(lloc)
        lobj.rotation_euler = Euler(lrot, 'XYZ')

    render_preview((-0.14, 0.34, 0.10), (0.0, 0.0, 0.0), os.path.join(OUT_DIR, "preview_hero.png"))
    print("[Multimeter] Rendered preview_hero.png")


if __name__ == "__main__":
    build_multimeter()
