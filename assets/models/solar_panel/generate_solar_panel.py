import bpy
import bmesh
import math
import os
import time
from mathutils import Vector, Matrix, Euler

OUT_DIR = r"C:\Users\77578\.gemini\antigravity\scratch\Industrial Raft\assets\models\solar_panel"
os.makedirs(OUT_DIR, exist_ok=True)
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


def make_simple_mat(name, color, metallic=0.2, roughness=0.5, emission=None, emission_strength=0.0):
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


def make_bake_mat(name, color, metallic=0.35, roughness=0.45):
    mat = bpy.data.materials.new(name=name)
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()

    out = nt.nodes.new("ShaderNodeOutputMaterial")
    out.name = "MatOutput"
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    bsdf.name = "MainBSDF"
    bsdf.inputs["Base Color"].default_value = srgb_rgba(color)
    bsdf.inputs["Metallic"].default_value = metallic
    bsdf.inputs["Roughness"].default_value = roughness
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])

    geom = nt.nodes.new("ShaderNodeNewGeometry")
    sep = nt.nodes.new("ShaderNodeSeparateXYZ")
    nt.links.new(geom.outputs["Position"], sep.inputs["Vector"])

    ao = nt.nodes.new("ShaderNodeAmbientOcclusion")
    ao.samples = 16
    ao.inputs["Distance"].default_value = 0.30

    ao_map = nt.nodes.new("ShaderNodeMapRange")
    ao_map.inputs["From Min"].default_value = 0.16
    ao_map.inputs["From Max"].default_value = 0.94
    ao_map.inputs["To Min"].default_value = 0.0
    ao_map.inputs["To Max"].default_value = 1.0
    ao_map.clamp = True
    nt.links.new(ao.outputs["AO"], ao_map.inputs["Value"])

    z_map = nt.nodes.new("ShaderNodeMapRange")
    z_map.inputs["From Min"].default_value = 0.03
    z_map.inputs["From Max"].default_value = 0.70
    z_map.inputs["To Min"].default_value = 0.82
    z_map.inputs["To Max"].default_value = 1.00
    z_map.clamp = True
    nt.links.new(sep.outputs["Z"], z_map.inputs["Value"])

    ao_mul = nt.nodes.new("ShaderNodeMath")
    ao_mul.name = "OUT_AO"
    ao_mul.operation = 'MULTIPLY'
    nt.links.new(ao_map.outputs["Result"], ao_mul.inputs[0])
    nt.links.new(z_map.outputs["Result"], ao_mul.inputs[1])

    return mat


def add_box(bm, center, size, rot_euler=(0.0, 0.0, 0.0)):
    sx, sy, sz = size
    m = Matrix.Translation(Vector(center)) @ Euler(rot_euler, 'XYZ').to_matrix().to_4x4() @ Matrix.Diagonal((sx, sy, sz, 1.0))
    bmesh.ops.create_cube(bm, size=1.0, matrix=m)


def add_cyl(bm, center, r1, r2, height, segs=18, rot_euler=(0.0, 0.0, 0.0)):
    m = Matrix.Translation(Vector(center)) @ Euler(rot_euler, 'XYZ').to_matrix().to_4x4()
    bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=segs, radius1=r1, radius2=r2, depth=height, matrix=m)


def create_mesh_obj(name, bm, mat, smooth=False, bevel_width=0.0, bevel_segments=1):
    if bevel_width > 0.0:
        bmesh.ops.bevel(bm, geom=list(bm.edges), offset=bevel_width, segments=bevel_segments, affect='EDGES', clamp_overlap=True)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()

    uv_layer = mesh.uv_layers.new(name="UVMap")
    for poly in mesh.polygons:
        n = poly.normal
        ax, ay, az = abs(n.x), abs(n.y), abs(n.z)
        for li in poly.loop_indices:
            v = mesh.vertices[mesh.loops[li].vertex_index].co
            if az >= ax and az >= ay:
                uv_layer.data[li].uv = (v.x, v.y)
            elif ax >= ay and ax >= az:
                uv_layer.data[li].uv = (v.y, v.z)
            else:
                uv_layer.data[li].uv = (v.x, v.z)
        poly.use_smooth = smooth

    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.data.materials.append(mat)
    return obj


def bake_ao_map(bake_objs, source_mats, ao_filename):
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

    scene = bpy.context.scene
    scene.render.engine = 'CYCLES'
    scene.cycles.device = 'CPU'
    scene.cycles.samples = 14
    scene.cycles.use_adaptive_sampling = False
    scene.cycles.use_denoising = False
    scene.render.bake.margin = 4
    if hasattr(scene.render.bake, "margin_type"):
        scene.render.bake.margin_type = 'ADJACENT_FACES'
    scene.render.bake.use_clear = True
    scene.render.bake.use_selected_to_active = False

    img_ao = bpy.data.images.new("Bake_AO", width=BAKE_RES, height=BAKE_RES, alpha=False, float_buffer=False)
    img_ao.colorspace_settings.name = 'Non-Color'

    saved_links = []
    for mat in source_mats:
        nt = mat.node_tree
        tex = nt.nodes.new("ShaderNodeTexImage")
        tex.name = "BAKE_TARGET_IMG"
        tex.image = img_ao
        nt.nodes.active = tex

        out = nt.nodes.get("MatOutput")
        bsdf = nt.nodes.get("MainBSDF")
        out_ao = nt.nodes.get("OUT_AO")
        emit = nt.nodes.new("ShaderNodeEmission")
        emit.name = "TEMP_AO_EMIT"
        nt.links.new(out_ao.outputs["Value"], emit.inputs["Color"])
        nt.links.new(emit.outputs["Emission"], out.inputs["Surface"])
        saved_links.append((mat, bsdf, out, emit, tex))

    bpy.ops.object.bake(type='EMIT')

    ao_path = os.path.join(OUT_DIR, ao_filename)
    img_ao.filepath_raw = ao_path
    img_ao.file_format = 'PNG'
    img_ao.save()

    for mat, bsdf, out, emit, tex in saved_links:
        nt = mat.node_tree
        nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
        nt.nodes.remove(emit)
        nt.nodes.remove(tex)

    print(f"[SolarPanel] Baked {ao_filename} in {time.time() - t0:.1f}s")


def build_solar_panel():
    clear_scene()

    mat_iron = make_bake_mat("Mat_CastIron", (0.20, 0.22, 0.25), metallic=0.72, roughness=0.52)
    mat_steel = make_bake_mat("Mat_WeatheredSteel", (0.62, 0.66, 0.70), metallic=0.84, roughness=0.34)
    mat_pv = make_bake_mat("Mat_PvCell", (0.06, 0.14, 0.30), metallic=0.42, roughness=0.14)
    mat_bus = make_bake_mat("Mat_SilverBusbar", (0.84, 0.88, 0.92), metallic=0.90, roughness=0.18)
    mat_dark = make_bake_mat("Mat_DarkPanel", (0.13, 0.15, 0.18), metallic=0.34, roughness=0.54)
    mat_copper = make_bake_mat("Mat_CopperCoil", (0.82, 0.45, 0.20), metallic=0.88, roughness=0.28)

    mat_led = make_simple_mat("Mat_StatusLed", (0.18, 0.96, 0.44), metallic=0.08, roughness=0.14, emission=(0.18, 0.96, 0.44), emission_strength=3.5)
    mat_bar = make_simple_mat("Mat_OutputBar", (0.14, 0.16, 0.20), metallic=0.10, roughness=0.24)
    mat_red = make_simple_mat("Mat_RedTerminal", (0.86, 0.18, 0.15), metallic=0.40, roughness=0.38)
    mat_blue = make_simple_mat("Mat_BlueTerminal", (0.16, 0.44, 0.88), metallic=0.40, roughness=0.38)

    bake_objs = []

    # 1. Heavy deck mounting rails
    bm_base = bmesh.new()
    for sx in (-0.42, 0.42):
        add_box(bm_base, (sx, 0.0, 0.03), (0.09, 0.84, 0.06))
    add_box(bm_base, (0.0, -0.34, 0.03), (0.94, 0.08, 0.05))
    add_box(bm_base, (0.0, 0.34, 0.03), (0.94, 0.08, 0.05))
    bake_objs.append(create_mesh_obj("SP_BaseRails", bm_base, mat_iron, smooth=False, bevel_width=0.004))

    # 2. Galvanized steel A-frame legs & PV aluminum border frame
    tilt = math.radians(26.0)  # tilted down toward front (-Y)
    panel_center = Vector((0.0, 0.0, 0.56))
    panel_rot = Euler((tilt, 0.0, 0.0), 'XYZ').to_matrix().to_4x4()

    bm_frame = bmesh.new()
    # Front short legs & rear tall legs + diagonal braces
    for sx in (-0.42, 0.42):
        add_box(bm_frame, (sx, -0.30, 0.22), (0.045, 0.045, 0.38))
        add_box(bm_frame, (sx, 0.30, 0.36), (0.045, 0.045, 0.66))
        add_box(bm_frame, (sx, 0.0, 0.28), (0.035, 0.64, 0.035), rot_euler=(math.radians(24.0), 0.0, 0.0))
    # Crossbar
    add_box(bm_frame, (0.0, 0.28, 0.46), (0.86, 0.04, 0.04))

    # Aluminum outer frame around tilted PV module (1.14m wide x 0.86m deep)
    pw, pd, pt = 1.14, 0.86, 0.042
    frame_bars = [
        ((0.0, -pd * 0.5 + 0.02, 0.0), (pw, 0.04, pt)),
        ((0.0, pd * 0.5 - 0.02, 0.0), (pw, 0.04, pt)),
        ((-pw * 0.5 + 0.02, 0.0, 0.0), (0.04, pd, pt)),
        ((pw * 0.5 - 0.02, 0.0, 0.0), (0.04, pd, pt)),
        ((0.0, 0.0, -0.015), (pw - 0.04, pd - 0.04, 0.012)),  # backsheet
    ]
    for loc, sz in frame_bars:
        m = Matrix.Translation(panel_center) @ panel_rot @ Matrix.Translation(Vector(loc)) @ Matrix.Diagonal((sz[0], sz[1], sz[2], 1.0))
        bmesh.ops.create_cube(bm_frame, size=1.0, matrix=m)
    bake_objs.append(create_mesh_obj("SP_SupportAndFrame", bm_frame, mat_steel, smooth=False, bevel_width=0.003))

    # 3. Monocrystalline Dark-Blue PV Cell Surface
    bm_pv = bmesh.new()
    m_pv = Matrix.Translation(panel_center) @ panel_rot @ Matrix.Translation(Vector((0.0, 0.0, 0.008))) @ Matrix.Diagonal((pw - 0.08, pd - 0.08, 0.016, 1.0))
    bmesh.ops.create_cube(bm_pv, size=1.0, matrix=m_pv)
    bake_objs.append(create_mesh_obj("SP_PvCells", bm_pv, mat_pv, smooth=False))

    # 4. Crisp Silver Busbar Grid Lines (6 cols x 4 rows)
    bm_bus = bmesh.new()
    for ci in range(-2, 3):
        x = ci * 0.176
        m = Matrix.Translation(panel_center) @ panel_rot @ Matrix.Translation(Vector((x, 0.0, 0.018))) @ Matrix.Diagonal((0.010, pd - 0.08, 0.005, 1.0))
        bmesh.ops.create_cube(bm_bus, size=1.0, matrix=m)
    for ri in range(-1, 2):
        y = ri * 0.195
        m = Matrix.Translation(panel_center) @ panel_rot @ Matrix.Translation(Vector((0.0, y, 0.018))) @ Matrix.Diagonal((pw - 0.08, 0.010, 0.005, 1.0))
        bmesh.ops.create_cube(bm_bus, size=1.0, matrix=m)
    bake_objs.append(create_mesh_obj("SP_BusbarGrid", bm_bus, mat_bus, smooth=False))

    # 5. Front MPPT Inverter / Junction Box (Blender -Y = Unity +Z)
    bm_box = bmesh.new()
    add_box(bm_box, (0.0, -0.35, 0.21), (0.44, 0.16, 0.24))
    bake_objs.append(create_mesh_obj("SP_InverterBox", bm_box, mat_dark, smooth=False, bevel_width=0.004))

    bm_cop = bmesh.new()
    for fi in range(5):
        add_box(bm_cop, (-0.23, -0.35, 0.14 + fi * 0.032), (0.028, 0.13, 0.012))
        add_box(bm_cop, (0.23, -0.35, 0.14 + fi * 0.032), (0.028, 0.13, 0.012))
    bake_objs.append(create_mesh_obj("SP_HeatsinkFins", bm_cop, mat_copper, smooth=False))

    # 6. Unbaked LED, 5-Segment Output Bar (SP_OutBar_0..4), and Front Terminals (Unity X=+-0.08, Y=0.16, Z=+0.44)
    bm_led = bmesh.new()
    add_cyl(bm_led, (-0.16, -0.435, 0.27), 0.018, 0.018, 0.020, segs=14, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    create_mesh_obj("SP_StatusLed", bm_led, mat_led, smooth=True)

    for idx in range(5):
        bm_seg = bmesh.new()
        bx = 0.12 - idx * 0.052  # left-to-right in Unity (-X -> +X)
        add_box(bm_seg, (bx, -0.434, 0.27), (0.038, 0.012, 0.028))
        create_mesh_obj(f"SP_OutBar_{idx}", bm_seg, mat_bar, smooth=False)

    bm_red = bmesh.new()
    add_cyl(bm_red, (0.08, -0.450, 0.16), 0.022, 0.022, 0.044, segs=16, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    create_mesh_obj("SP_RedTerminal", bm_red, mat_red, smooth=True)

    bm_blue = bmesh.new()
    add_cyl(bm_blue, (-0.08, -0.450, 0.16), 0.022, 0.022, 0.044, segs=16, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    create_mesh_obj("SP_BlueTerminal", bm_blue, mat_blue, smooth=True)

    source_mats = [mat_iron, mat_steel, mat_pv, mat_bus, mat_dark, mat_copper]
    bake_ao_map(bake_objs, source_mats, "solar_panel_ao.png")

    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT_DIR, "solar_panel.blend"))
    bpy.ops.wm.obj_export(
        filepath=os.path.join(OUT_DIR, "solar_panel.obj"),
        export_selected_objects=False,
        export_materials=True,
        export_uv=True,
        export_normals=True,
        export_triangulated_mesh=True,
        forward_axis='NEGATIVE_Z',
        up_axis='Y',
    )
    print("[SolarPanel] Exported solar_panel.blend & solar_panel.obj successfully.")


if __name__ == "__main__":
    build_solar_panel()
