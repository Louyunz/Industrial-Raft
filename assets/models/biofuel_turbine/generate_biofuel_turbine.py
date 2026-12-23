import bpy
import bmesh
import math
import os
import time
from mathutils import Vector, Matrix, Euler

OUT_DIR = r"C:\Users\77578\.gemini\antigravity\scratch\Industrial Raft\assets\models\biofuel_turbine"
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


def make_bake_mat(name, color, metallic=0.45, roughness=0.48, ao_only_local=False):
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
    ao.inputs["Distance"].default_value = 0.34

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
        z_map.inputs["From Max"].default_value = 1.00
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


def add_cyl(bm, center, r1, r2, height, segs=22, rot_euler=(0.0, 0.0, 0.0)):
    m = Matrix.Translation(Vector(center)) @ Euler(rot_euler, 'XYZ').to_matrix().to_4x4()
    bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=segs, radius1=r1, radius2=r2, depth=height, matrix=m)


def add_hollow_ring_y(bm, center, r_outer, r_inner, depth, segs=24):
    cx, cy, cz = center
    y0, y1 = cy - depth * 0.5, cy + depth * 0.5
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

    print(f"[BiofuelTurbine] Baked {ao_filename} in {time.time() - t0:.1f}s")


def build_biofuel_turbine():
    clear_scene()

    mat_iron = make_bake_mat("Mat_CastIron", (0.19, 0.21, 0.24), metallic=0.74, roughness=0.52)
    mat_steel = make_bake_mat("Mat_WeatheredSteel", (0.50, 0.54, 0.58), metallic=0.82, roughness=0.38)
    mat_hull = make_bake_mat("Mat_TurbineHull", (0.24, 0.36, 0.28), metallic=0.22, roughness=0.48)
    mat_copper = make_bake_mat("Mat_CopperCoil", (0.84, 0.46, 0.18), metallic=0.88, roughness=0.28)
    mat_brass = make_bake_mat("Mat_Brass", (0.82, 0.64, 0.24), metallic=0.86, roughness=0.30)
    mat_dark = make_bake_mat("Mat_DarkPanel", (0.12, 0.14, 0.17), metallic=0.34, roughness=0.54)
    mat_hazard = make_bake_mat("Mat_HazardYellow", (0.90, 0.68, 0.14), metallic=0.12, roughness=0.52)
    mat_rotor = make_bake_mat("Mat_RotorSteel", (0.76, 0.80, 0.84), metallic=0.90, roughness=0.22)
    mat_biopipe = make_bake_mat("Mat_BioPipe", (0.72, 0.56, 0.16), metallic=0.55, roughness=0.42)

    mat_rotor_local = make_bake_mat("Mat_Rotor_Local", (0.76, 0.80, 0.84), metallic=0.90, roughness=0.22, ao_only_local=True)
    mat_brass_local = make_bake_mat("Mat_Brass_Local", (0.82, 0.64, 0.24), metallic=0.86, roughness=0.30, ao_only_local=True)

    mat_led = make_simple_mat("Mat_StatusLed", (0.18, 0.96, 0.44), metallic=0.08, roughness=0.14, emission=(0.18, 0.96, 0.44), emission_strength=3.5)
    mat_bar = make_simple_mat("Mat_FuelBar", (0.14, 0.16, 0.18), metallic=0.10, roughness=0.24)
    mat_red = make_simple_mat("Mat_RedTerminal", (0.86, 0.18, 0.15), metallic=0.40, roughness=0.38)
    mat_blue = make_simple_mat("Mat_BlueTerminal", (0.16, 0.44, 0.88), metallic=0.40, roughness=0.38)

    bake_objs = []
    remap_pairs = []

    # 1. Heavy Industrial Skid Base (1.16m x 1.36m)
    bm_skid = bmesh.new()
    add_box(bm_skid, (0.0, 0.0, 0.065), (1.12, 1.32, 0.13))
    for sx in (-0.48, 0.48):
        add_box(bm_skid, (sx, 0.0, 0.18), (0.12, 1.24, 0.12))
    # Turbine cradles
    for cy in (-0.34, 0.06, 0.40):
        add_box(bm_skid, (0.0, cy, 0.26), (0.64, 0.10, 0.26))
    bake_objs.append(create_mesh_obj("BT_SkidBase", bm_skid, mat_iron, smooth=False, bevel_width=0.006))

    bm_haz = bmesh.new()
    add_box(bm_haz, (0.0, -0.665, 0.065), (1.06, 0.015, 0.09))
    add_box(bm_haz, (0.0, 0.665, 0.065), (1.06, 0.015, 0.09))
    bake_objs.append(create_mesh_obj("BT_HazardBumpers", bm_haz, mat_hazard, smooth=False))

    # 2. Main Ribbed Gas-Turbine Combustion Drum (center Z=0.62, Y=-0.48..+0.42)
    bm_hull = bmesh.new()
    add_cyl(bm_hull, (0.0, -0.02, 0.62), 0.31, 0.31, 0.88, segs=28, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    # Rear alternator housing
    add_box(bm_hull, (0.0, 0.34, 0.58), (0.68, 0.38, 0.56))
    bake_objs.append(create_mesh_obj("BT_TurbineHull", bm_hull, mat_hull, smooth=True))

    # Cooling ribs, intake shroud ring & exhaust stack
    bm_steel = bmesh.new()
    for ry in (-0.36, -0.22, -0.08, 0.06):
        add_cyl(bm_steel, (0.0, ry, 0.62), 0.345, 0.345, 0.032, segs=28, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    # Front intake shroud ring
    add_hollow_ring_y(bm_steel, (0.0, -0.52, 0.62), 0.33, 0.26, 0.14, segs=28)
    # Protective front cross-grille
    add_box(bm_steel, (0.0, -0.59, 0.62), (0.56, 0.018, 0.024))
    add_box(bm_steel, (0.0, -0.59, 0.62), (0.024, 0.018, 0.56))
    # Vertical exhaust stack (Z=0.90..1.32)
    add_cyl(bm_steel, (0.16, 0.10, 1.08), 0.095, 0.082, 0.44, segs=20)
    add_cyl(bm_steel, (0.16, 0.10, 1.31), 0.112, 0.105, 0.04, segs=20)
    # Rear solid biofuel conveyor hopper chute (Unity (0, 0.65, -0.58) -> Blender (0, +0.58, 0.65))
    add_box(bm_steel, (0.0, 0.56, 0.68), (0.36, 0.16, 0.24))
    bake_objs.append(create_mesh_obj("BT_RibsAndExhaust", bm_steel, mat_steel, smooth=False, bevel_width=0.003))

    # 3. Copper Alternator Coils & Brass Fuel Manifold
    bm_cop = bmesh.new()
    for cx in (-0.35, 0.35):
        add_cyl(bm_cop, (cx, 0.34, 0.58), 0.14, 0.14, 0.24, segs=20, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    bake_objs.append(create_mesh_obj("BT_AlternatorCoils", bm_cop, mat_copper, smooth=True))

    bm_brass = bmesh.new()
    add_cyl(bm_brass, (-0.34, -0.06, 0.78), 0.028, 0.028, 0.62, segs=14, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    add_cyl(bm_brass, (-0.34, -0.22, 0.68), 0.022, 0.022, 0.22, segs=12)
    add_cyl(bm_brass, (-0.34, 0.08, 0.68), 0.022, 0.022, 0.22, segs=12)
    bake_objs.append(create_mesh_obj("BT_FuelManifold", bm_brass, mat_brass, smooth=True))

    # 4. Pressurized Side Biofuel Tank & Rear Fluid Pipe Flange (Unity (0, 0.14, -0.75) -> Blender (0, +0.75, 0.14))
    bm_pipe = bmesh.new()
    # Side vertical pressurized biofuel tank (-X in Blender = +X right side in Unity)
    add_cyl(bm_pipe, (-0.42, -0.18, 0.54), 0.13, 0.13, 0.66, segs=20)
    # Rear fluid pipe stub & flange at (0, +0.75, 0.14)
    add_cyl(bm_pipe, (0.0, 0.68, 0.14), 0.055, 0.055, 0.16, segs=16, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    add_cyl(bm_pipe, (0.0, 0.75, 0.14), 0.088, 0.088, 0.032, segs=16, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    bake_objs.append(create_mesh_obj("BT_BiofuelTankAndPipe", bm_pipe, mat_biopipe, smooth=True))

    # 5. Front Electrical Control Box (Blender -Y = Unity +Z)
    bm_dark = bmesh.new()
    add_box(bm_dark, (0.0, -0.49, 0.22), (0.36, 0.14, 0.16))
    add_box(bm_dark, (-0.42, -0.32, 0.54), (0.14, 0.04, 0.44))  # sight-glass housing
    bake_objs.append(create_mesh_obj("BT_ControlPanel", bm_dark, mat_dark, smooth=False, bevel_width=0.004))

    # 6. Rotating Multi-Blade Turbine Impeller (Pivot Blender (0, -0.56, 0.62) -> Unity (0, 0.62, +0.56))
    ry, rz = -0.54, 0.62
    bm_rhub = bmesh.new()
    add_cyl(bm_rhub, (0.0, ry, rz), 0.075, 0.042, 0.10, segs=18, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    obj_rhub = create_mesh_obj("BT_RotorHub", bm_rhub, mat_brass_local, smooth=True)
    bake_objs.append(obj_rhub)
    remap_pairs.append((obj_rhub, mat_brass))

    bm_rblades = bmesh.new()
    for k in range(8):
        ang = math.radians(k * 45.0)
        rot_y = Matrix.Rotation(ang, 4, 'Y')
        pitch = Matrix.Rotation(math.radians(22.0), 4, 'Z')
        m_loc = Matrix.Translation(Vector((0.0, 0.0, 0.145))) @ pitch @ Matrix.Diagonal((0.058, 0.014, 0.17, 1.0))
        m_w = Matrix.Translation(Vector((0.0, ry, rz))) @ rot_y @ m_loc
        bmesh.ops.create_cube(bm_rblades, size=1.0, matrix=m_w)
    obj_rblades = create_mesh_obj("BT_RotorBlades", bm_rblades, mat_rotor_local, smooth=False, bevel_width=0.002)
    bake_objs.append(obj_rblades)
    remap_pairs.append((obj_rblades, mat_rotor))

    # 7. Unbaked LED, 5-Segment Fuel Sight-Glass Bar (BT_FuelBar_0..4), and Front Terminals (Unity X=+-0.10, Y=0.20, Z=+0.56)
    bm_led = bmesh.new()
    add_cyl(bm_led, (-0.14, -0.565, 0.25), 0.022, 0.022, 0.024, segs=16, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    create_mesh_obj("BT_StatusLed", bm_led, mat_led, smooth=True)

    for idx in range(5):
        bm_seg = bmesh.new()
        bz = 0.38 + idx * 0.078
        add_box(bm_seg, (-0.42, -0.345, bz), (0.09, 0.014, 0.056))
        create_mesh_obj(f"BT_FuelBar_{idx}", bm_seg, mat_bar, smooth=False)

    bm_red = bmesh.new()
    add_cyl(bm_red, (0.10, -0.575, 0.20), 0.024, 0.024, 0.048, segs=16, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    create_mesh_obj("BT_RedTerminal", bm_red, mat_red, smooth=True)

    bm_blue = bmesh.new()
    add_cyl(bm_blue, (-0.10, -0.575, 0.20), 0.024, 0.024, 0.048, segs=16, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    create_mesh_obj("BT_BlueTerminal", bm_blue, mat_blue, smooth=True)

    source_mats = [mat_iron, mat_steel, mat_hull, mat_copper, mat_brass, mat_dark, mat_hazard, mat_rotor, mat_biopipe,
                   mat_rotor_local, mat_brass_local]
    bake_ao_map(bake_objs, source_mats, "biofuel_turbine_ao.png")

    for obj, canon_mat in remap_pairs:
        obj.data.materials[0] = canon_mat
    for tmp_mat in (mat_rotor_local, mat_brass_local):
        bpy.data.materials.remove(tmp_mat, do_unlink=True)

    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT_DIR, "biofuel_turbine.blend"))
    bpy.ops.wm.obj_export(
        filepath=os.path.join(OUT_DIR, "biofuel_turbine.obj"),
        export_selected_objects=False,
        export_materials=True,
        export_uv=True,
        export_normals=True,
        export_triangulated_mesh=True,
        forward_axis='NEGATIVE_Z',
        up_axis='Y',
    )
    print("[BiofuelTurbine] Exported biofuel_turbine.blend & biofuel_turbine.obj successfully.")


if __name__ == "__main__":
    build_biofuel_turbine()
