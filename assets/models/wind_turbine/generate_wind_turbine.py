import bpy
import bmesh
import math
import os
import time
from mathutils import Vector, Matrix, Euler

OUT_DIR = r"C:\Users\77578\.gemini\antigravity\scratch\Industrial Raft\assets\models\wind_turbine"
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


def make_bake_mat(name, color, metallic=0.35, roughness=0.52, ao_only_local=False):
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
    ao.only_local = ao_only_local
    ao.inputs["Distance"].default_value = 0.35

    ao_map = nt.nodes.new("ShaderNodeMapRange")
    ao_map.inputs["From Min"].default_value = 0.16
    ao_map.inputs["From Max"].default_value = 0.94
    ao_map.inputs["To Min"].default_value = 0.0
    ao_map.inputs["To Max"].default_value = 1.0
    ao_map.clamp = True
    nt.links.new(ao.outputs["AO"], ao_map.inputs["Value"])

    ao_mul = nt.nodes.new("ShaderNodeMath")
    ao_mul.name = "OUT_AO"
    ao_mul.operation = 'MULTIPLY'
    nt.links.new(ao_map.outputs["Result"], ao_mul.inputs[0])

    if ao_only_local:
        ao_mul.inputs[1].default_value = 1.0
    else:
        z_map = nt.nodes.new("ShaderNodeMapRange")
        z_map.inputs["From Min"].default_value = 0.04
        z_map.inputs["From Max"].default_value = 1.10
        z_map.inputs["To Min"].default_value = 0.80
        z_map.inputs["To Max"].default_value = 1.00
        z_map.clamp = True
        nt.links.new(sep.outputs["Z"], z_map.inputs["Value"])
        nt.links.new(z_map.outputs["Result"], ao_mul.inputs[1])

    return mat


def add_box(bm, center, size, rot_euler=(0.0, 0.0, 0.0)):
    sx, sy, sz = size
    m = Matrix.Translation(Vector(center)) @ Euler(rot_euler, 'XYZ').to_matrix().to_4x4() @ Matrix.Diagonal((sx, sy, sz, 1.0))
    bmesh.ops.create_cube(bm, size=1.0, matrix=m)


def add_cyl(bm, center, r1, r2, height, segs=20, rot_euler=(0.0, 0.0, 0.0)):
    m = Matrix.Translation(Vector(center)) @ Euler(rot_euler, 'XYZ').to_matrix().to_4x4()
    bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=segs, radius1=r1, radius2=r2, depth=height, matrix=m)


def add_bolt(bm, center, radius=0.014, height=0.014, rot_euler=(0.0, 0.0, 0.0)):
    add_cyl(bm, center, radius, radius, height, segs=6, rot_euler=rot_euler)


def create_mesh_obj(name, bm, mat, smooth=True, bevel_width=0.0, bevel_segments=1):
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

    print(f"[WindTurbine] Baked {ao_filename} in {time.time() - t0:.1f}s")


def build_wind_turbine():
    clear_scene()

    mat_iron = make_bake_mat("Mat_CastIron", (0.20, 0.22, 0.25), metallic=0.72, roughness=0.52)
    mat_steel = make_bake_mat("Mat_WeatheredSteel", (0.56, 0.60, 0.64), metallic=0.78, roughness=0.40)
    mat_tower = make_bake_mat("Mat_TowerPaint", (0.84, 0.85, 0.82), metallic=0.14, roughness=0.44)
    mat_blade = make_bake_mat("Mat_BladeWhite", (0.90, 0.91, 0.88), metallic=0.12, roughness=0.36)
    mat_accent = make_bake_mat("Mat_BladeAccent", (0.86, 0.34, 0.12), metallic=0.16, roughness=0.46)
    mat_copper = make_bake_mat("Mat_CopperCoil", (0.82, 0.45, 0.20), metallic=0.88, roughness=0.28)
    mat_dark = make_bake_mat("Mat_DarkPanel", (0.13, 0.15, 0.18), metallic=0.34, roughness=0.54)
    mat_hazard = make_bake_mat("Mat_HazardYellow", (0.90, 0.68, 0.14), metallic=0.12, roughness=0.52)

    # Local-AO temporary shaders for rotating rotor assembly
    mat_blade_local = make_bake_mat("Mat_BladeWhite_Local", (0.90, 0.91, 0.88), metallic=0.12, roughness=0.36, ao_only_local=True)
    mat_accent_local = make_bake_mat("Mat_BladeAccent_Local", (0.86, 0.34, 0.12), metallic=0.16, roughness=0.46, ao_only_local=True)
    mat_steel_local = make_bake_mat("Mat_Steel_Local", (0.56, 0.60, 0.64), metallic=0.78, roughness=0.40, ao_only_local=True)

    mat_led = make_simple_mat("Mat_StatusLed", (0.18, 0.96, 0.44), metallic=0.08, roughness=0.14, emission=(0.18, 0.96, 0.44), emission_strength=3.5)
    mat_red = make_simple_mat("Mat_RedTerminal", (0.86, 0.18, 0.15), metallic=0.40, roughness=0.38)
    mat_blue = make_simple_mat("Mat_BlueTerminal", (0.16, 0.44, 0.88), metallic=0.40, roughness=0.38)

    bake_objs = []
    remap_pairs = []

    # 1. Heavy bolted baseplate & 4 structural gussets
    bm_base = bmesh.new()
    add_cyl(bm_base, (0.0, 0.0, 0.035), 0.42, 0.40, 0.070, segs=8)
    add_cyl(bm_base, (0.0, 0.0, 0.105), 0.24, 0.21, 0.080, segs=16)
    for k in range(8):
        ang = math.radians(k * 45.0 + 22.5)
        add_bolt(bm_base, (math.cos(ang) * 0.34, math.sin(ang) * 0.34, 0.075), radius=0.018, height=0.018)
    for k in range(4):
        ang = math.radians(k * 90.0 + 45.0)
        add_box(bm_base, (math.cos(ang) * 0.23, math.sin(ang) * 0.23, 0.22), (0.18, 0.032, 0.30), rot_euler=(0.0, 0.0, ang))
    bake_objs.append(create_mesh_obj("WT_BasePlate", bm_base, mat_iron, smooth=False, bevel_width=0.004))

    # 2. Tapered tubular mast with mid-flanges & climbing rungs
    bm_tower = bmesh.new()
    add_cyl(bm_tower, (0.0, 0.0, 0.68), 0.155, 0.128, 1.12, segs=20)
    add_cyl(bm_tower, (0.0, 0.0, 1.72), 0.125, 0.095, 0.98, segs=20)
    bake_objs.append(create_mesh_obj("WT_TowerMast", bm_tower, mat_tower, smooth=True))

    bm_steel = bmesh.new()
    # Flange rings
    for zf, rf in [(0.16, 0.195), (1.24, 0.165), (2.18, 0.140)]:
        add_cyl(bm_steel, (0.0, 0.0, zf), rf, rf, 0.042, segs=20)
    # Climbing rungs on rear (+Y)
    for zr in [0.45, 0.72, 0.99, 1.26, 1.53, 1.80, 2.02]:
        add_box(bm_steel, (0.0, 0.165, zr), (0.15, 0.018, 0.018))
        add_box(bm_steel, (-0.072, 0.135, zr), (0.018, 0.065, 0.018))
        add_box(bm_steel, (0.072, 0.135, zr), (0.018, 0.065, 0.018))
    # Rear tail vane boom & vertical stabilizer fin
    add_cyl(bm_steel, (0.0, 0.56, 2.30), 0.022, 0.018, 0.44, segs=12, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    bake_objs.append(create_mesh_obj("WT_FlangesAndBoom", bm_steel, mat_steel, smooth=False, bevel_width=0.002))

    # Tail vane fin (accent orange)
    bm_vane = bmesh.new()
    add_box(bm_vane, (0.0, 0.76, 2.34), (0.016, 0.24, 0.34))
    bake_objs.append(create_mesh_obj("WT_TailVane", bm_vane, mat_accent, smooth=False, bevel_width=0.003))

    # 3. Top Nacelle & Copper Alternator Stator
    bm_nacelle = bmesh.new()
    add_box(bm_nacelle, (0.0, 0.08, 2.30), (0.28, 0.54, 0.28))
    add_cyl(bm_nacelle, (0.0, -0.14, 2.28), 0.135, 0.120, 0.14, segs=20, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    bake_objs.append(create_mesh_obj("WT_Nacelle", bm_nacelle, mat_tower, smooth=False, bevel_width=0.008))

    bm_copper = bmesh.new()
    add_cyl(bm_copper, (0.0, -0.02, 2.28), 0.155, 0.155, 0.16, segs=24, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    # Vertical armored power conduit down front of mast
    add_cyl(bm_copper, (0.0, -0.155, 1.48), 0.020, 0.020, 1.48, segs=12)
    bake_objs.append(create_mesh_obj("WT_AlternatorCoil", bm_copper, mat_copper, smooth=True))

    # 4. Front Electrical Control Cabinet (Blender -Y = Unity +Z)
    bm_panel = bmesh.new()
    add_box(bm_panel, (0.0, -0.32, 0.42), (0.34, 0.18, 0.48))
    add_box(bm_panel, (0.0, -0.41, 0.16), (0.26, 0.05, 0.10))
    bake_objs.append(create_mesh_obj("WT_ControlBox", bm_panel, mat_dark, smooth=False, bevel_width=0.005))

    bm_haz = bmesh.new()
    add_box(bm_haz, (0.0, -0.412, 0.26), (0.32, 0.012, 0.055))
    bake_objs.append(create_mesh_obj("WT_HazardStrip", bm_haz, mat_hazard, smooth=False))

    # 5. Rotating Rotor Hub & 3 Aerodynamic Blades (Pivot at Blender (0, -0.24, 2.28) -> Unity (0, 2.28, +0.24))
    hub_y = -0.24
    hub_z = 2.28

    bm_hub = bmesh.new()
    add_cyl(bm_hub, (0.0, hub_y, hub_z), 0.095, 0.085, 0.14, segs=20, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    for k in range(3):
        ang = math.radians(k * 120.0)
        bx = math.sin(ang) * 0.08
        bz = hub_z + math.cos(ang) * 0.08
        add_cyl(bm_hub, (bx, hub_y - 0.02, bz), 0.036, 0.030, 0.12, segs=12, rot_euler=(0.0, ang, 0.0))
    obj_hub = create_mesh_obj("WT_RotorHub", bm_hub, mat_steel_local, smooth=True)
    bake_objs.append(obj_hub)
    remap_pairs.append((obj_hub, mat_steel))

    bm_spin = bmesh.new()
    add_cyl(bm_spin, (0.0, hub_y - 0.12, hub_z), 0.025, 0.088, 0.14, segs=20, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    obj_spin = create_mesh_obj("WT_SpinnerCap", bm_spin, mat_accent_local, smooth=True)
    bake_objs.append(obj_spin)
    remap_pairs.append((obj_spin, mat_accent))

    bm_blades = bmesh.new()
    bm_tips = bmesh.new()
    for k in range(3):
        ang = math.radians(k * 120.0)
        rot_y = Matrix.Rotation(ang, 4, 'Y')
        pitch = Matrix.Rotation(math.radians(14.0), 4, 'Z')
        # Main blade span (r = 0.12 .. 0.78)
        for seg_i, (r0, r1, w0, t0) in enumerate([
            (0.12, 0.36, 0.105, 0.030),
            (0.36, 0.62, 0.088, 0.024),
            (0.62, 0.80, 0.068, 0.018),
        ]):
            rm = 0.5 * (r0 + r1)
            seg_len = (r1 - r0) + 0.01
            m_local = Matrix.Translation(Vector((0.0, -0.02, rm))) @ pitch @ Matrix.Diagonal((w0, t0, seg_len, 1.0))
            m_world = Matrix.Translation(Vector((0.0, hub_y, hub_z))) @ rot_y @ m_local
            bmesh.ops.create_cube(bm_blades, size=1.0, matrix=m_world)
        # Orange safety tip (r = 0.80 .. 0.94)
        m_tip = Matrix.Translation(Vector((0.0, -0.02, 0.87))) @ pitch @ Matrix.Diagonal((0.054, 0.014, 0.15, 1.0))
        m_tip_w = Matrix.Translation(Vector((0.0, hub_y, hub_z))) @ rot_y @ m_tip
        bmesh.ops.create_cube(bm_tips, size=1.0, matrix=m_tip_w)

    obj_blades = create_mesh_obj("WT_Blades", bm_blades, mat_blade_local, smooth=False, bevel_width=0.004)
    bake_objs.append(obj_blades)
    remap_pairs.append((obj_blades, mat_blade))

    obj_tips = create_mesh_obj("WT_BladeTips", bm_tips, mat_accent_local, smooth=False, bevel_width=0.003)
    bake_objs.append(obj_tips)
    remap_pairs.append((obj_tips, mat_accent))

    # 6. Unbaked LED & Front Wire Terminals (Exact Unity anchors: X=+-0.08, Y=0.16, Z=+0.42 -> Blender (+-0.08, -0.42, 0.16))
    bm_led = bmesh.new()
    add_cyl(bm_led, (-0.11, -0.415, 0.56), 0.024, 0.024, 0.026, segs=16, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    create_mesh_obj("WT_StatusLed", bm_led, mat_led, smooth=True)

    bm_red = bmesh.new()
    add_cyl(bm_red, (0.08, -0.435, 0.16), 0.022, 0.022, 0.044, segs=16, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    create_mesh_obj("WT_RedTerminal", bm_red, mat_red, smooth=True)

    bm_blue = bmesh.new()
    add_cyl(bm_blue, (-0.08, -0.435, 0.16), 0.022, 0.022, 0.044, segs=16, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    create_mesh_obj("WT_BlueTerminal", bm_blue, mat_blue, smooth=True)

    source_mats = [mat_iron, mat_steel, mat_tower, mat_blade, mat_accent, mat_copper, mat_dark, mat_hazard,
                   mat_blade_local, mat_accent_local, mat_steel_local]
    bake_ao_map(bake_objs, source_mats, "wind_turbine_ao.png")

    for obj, canon_mat in remap_pairs:
        obj.data.materials[0] = canon_mat
    for tmp_mat in (mat_blade_local, mat_accent_local, mat_steel_local):
        bpy.data.materials.remove(tmp_mat, do_unlink=True)

    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT_DIR, "wind_turbine.blend"))
    bpy.ops.wm.obj_export(
        filepath=os.path.join(OUT_DIR, "wind_turbine.obj"),
        export_selected_objects=False,
        export_materials=True,
        export_uv=True,
        export_normals=True,
        export_triangulated_mesh=True,
        forward_axis='NEGATIVE_Z',
        up_axis='Y',
    )
    print("[WindTurbine] Exported wind_turbine.blend & wind_turbine.obj successfully.")


if __name__ == "__main__":
    build_wind_turbine()
