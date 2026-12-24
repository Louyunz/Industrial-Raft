import bpy
import bmesh
import math
import os
import time
from mathutils import Vector, Matrix, Euler

OUT_DIR = r"C:\Users\77578\.gemini\antigravity\scratch\Industrial Raft\assets\models\biofuel_turbine"
os.makedirs(OUT_DIR, exist_ok=True)
BAKE_RES = 1024

# Real-world offshore marine gas-turbine generator package (5x3 Raft deck: 7.50m x 4.50m, height 5.45m)
# Blender coords -> Unity coords (-bx, +bz, -by):
#   Length along X: [-3.55, +3.55] (7.10m skid inside 7.50m 5-tile footprint)
#   Width  along Y: [-2.08, +2.08] (4.16m skid inside 4.50m 3-tile footprint)
#   Shaft centerline: Y = -0.18 (Unity Z = +0.18), Z = 2.05 (Unity Y = 2.05m, above player head!)
SHAFT_Y = -0.18
SHAFT_Z = 2.05
SKID_TOP_Z = 0.36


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


def make_bake_mat(name, color, metallic=0.35, roughness=0.45, only_local=False, z_ground_ao=True):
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

    ao = nt.nodes.new("ShaderNodeAmbientOcclusion")
    ao.samples = 16
    ao.only_local = only_local
    ao.inputs["Distance"].default_value = 0.55

    ao_map = nt.nodes.new("ShaderNodeMapRange")
    ao_map.inputs["From Min"].default_value = 0.14
    ao_map.inputs["From Max"].default_value = 0.94
    ao_map.inputs["To Min"].default_value = 0.0
    ao_map.inputs["To Max"].default_value = 1.0
    ao_map.clamp = True
    nt.links.new(ao.outputs["AO"], ao_map.inputs["Value"])

    if z_ground_ao:
        geom = nt.nodes.new("ShaderNodeNewGeometry")
        sep = nt.nodes.new("ShaderNodeSeparateXYZ")
        nt.links.new(geom.outputs["Position"], sep.inputs["Vector"])

        z_map = nt.nodes.new("ShaderNodeMapRange")
        z_map.inputs["From Min"].default_value = 0.02
        z_map.inputs["From Max"].default_value = 1.25
        z_map.inputs["To Min"].default_value = 0.80
        z_map.inputs["To Max"].default_value = 1.00
        z_map.clamp = True
        nt.links.new(sep.outputs["Z"], z_map.inputs["Value"])

        ao_mul = nt.nodes.new("ShaderNodeMath")
        ao_mul.name = "OUT_AO"
        ao_mul.operation = 'MULTIPLY'
        nt.links.new(ao_map.outputs["Result"], ao_mul.inputs[0])
        nt.links.new(z_map.outputs["Result"], ao_mul.inputs[1])
    else:
        ao_mul = nt.nodes.new("ShaderNodeMath")
        ao_mul.name = "OUT_AO"
        ao_mul.operation = 'MULTIPLY'
        ao_mul.inputs[1].default_value = 1.0
        nt.links.new(ao_map.outputs["Result"], ao_mul.inputs[0])

    return mat


def add_box(bm, center, size, rot_euler=(0.0, 0.0, 0.0)):
    sx, sy, sz = size
    m = Matrix.Translation(Vector(center)) @ Euler(rot_euler, 'XYZ').to_matrix().to_4x4() @ Matrix.Diagonal((sx, sy, sz, 1.0))
    bmesh.ops.create_cube(bm, size=1.0, matrix=m)


def add_cyl(bm, center, r1, r2, height, segs=20, rot_euler=(0.0, 0.0, 0.0)):
    m = Matrix.Translation(Vector(center)) @ Euler(rot_euler, 'XYZ').to_matrix().to_4x4()
    bmesh.ops.create_cone(
        bm,
        cap_ends=True,
        cap_tris=False,
        segments=segs,
        radius1=r1,
        radius2=r2,
        depth=height,
        matrix=m,
    )


def add_cyl_between(bm, p1, p2, r1, r2=None, segs=12):
    if r2 is None:
        r2 = r1
    v1 = Vector(p1)
    v2 = Vector(p2)
    diff = v2 - v1
    dist = diff.length
    if dist < 1e-5:
        return
    mid = (v1 + v2) * 0.5
    q = Vector((0.0, 0.0, 1.0)).rotation_difference(diff.normalized())
    m = Matrix.Translation(mid) @ q.to_matrix().to_4x4()
    bmesh.ops.create_cone(
        bm,
        cap_ends=True,
        cap_tris=False,
        segments=segs,
        radius1=r1,
        radius2=r2,
        depth=dist,
        matrix=m,
    )


def add_ring_bolts(bm, center_x, cy, cz, radius, count=12, bolt_r=0.022, bolt_len=0.055):
    for i in range(count):
        ang = i * (2.0 * math.pi / count)
        by = cy + math.cos(ang) * radius
        bz = cz + math.sin(ang) * radius
        add_cyl(bm, (center_x, by, bz), bolt_r, bolt_r, bolt_len, segs=6, rot_euler=(0.0, math.pi * 0.5, 0.0))


def add_torus_pipe(bm, center_x, cy, cz, major_r, minor_r, segs=24):
    pts = []
    for i in range(segs):
        ang = i * (2.0 * math.pi / segs)
        pts.append((center_x, cy + math.cos(ang) * major_r, cz + math.sin(ang) * major_r))
    for i in range(segs):
        add_cyl_between(bm, pts[i], pts[(i + 1) % segs], minor_r, minor_r, segs=8)


def create_mesh_obj(name, bm, mat, smooth=False, bevel_width=0.0):
    if bevel_width > 0.0 and len(bm.edges) > 0:
        bmesh.ops.bevel(
            bm,
            geom=list(bm.edges),
            offset=bevel_width,
            segments=1,
            affect='EDGES',
            clamp_overlap=True,
        )
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name + "_Mesh")
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.data.materials.append(mat)
    if smooth:
        for poly in mesh.polygons:
            poly.use_smooth = True
    return obj


def bake_ao_map(bake_objs, source_mats, png_name):
    t0 = time.time()
    bpy.ops.object.select_all(action='DESELECT')
    for obj in bake_objs:
        obj.select_set(True)
    bpy.context.view_layer.objects.active = bake_objs[0]
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(angle_limit=math.radians(66.0), island_margin=0.012, area_weight=0.0)
    bpy.ops.object.mode_set(mode='OBJECT')

    scene = bpy.context.scene
    scene.render.engine = 'CYCLES'
    scene.cycles.device = 'CPU'
    scene.cycles.samples = 16
    scene.cycles.use_adaptive_sampling = False
    scene.cycles.use_denoising = False
    scene.render.bake.use_pass_direct = False
    scene.render.bake.use_pass_indirect = False
    scene.render.bake.use_pass_color = True
    scene.render.bake.margin = 4

    img = bpy.data.images.new(name="BakeAO_Img", width=BAKE_RES, height=BAKE_RES, alpha=False, float_buffer=False)
    img.colorspace_settings.name = 'Non-Color'
    bake_nodes = []
    for mat in source_mats:
        nt = mat.node_tree
        out = nt.nodes.get("MatOutput")
        ao_mul = nt.nodes.get("OUT_AO")
        if out is None or ao_mul is None:
            continue
        emit = nt.nodes.new("ShaderNodeEmission")
        emit.name = "TMP_Emit"
        nt.links.new(ao_mul.outputs["Value"], emit.inputs["Color"])
        nt.links.new(emit.outputs["Emission"], out.inputs["Surface"])

        tex = nt.nodes.new("ShaderNodeTexImage")
        tex.name = "TMP_BakeTex"
        tex.image = img
        nt.nodes.active = tex
        bake_nodes.append((mat, emit, tex))

    bpy.ops.object.bake(type='EMIT')

    out_path = os.path.join(OUT_DIR, png_name)
    img.filepath_raw = out_path
    img.file_format = 'PNG'
    img.save()

    for mat, emit, tex in bake_nodes:
        nt = mat.node_tree
        out = nt.nodes.get("MatOutput")
        bsdf = nt.nodes.get("MainBSDF")
        if out is not None and bsdf is not None:
            nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
        nt.nodes.remove(emit)
        nt.nodes.remove(tex)

    print(f"[BiofuelTurbine] Baked {png_name} ({BAKE_RES}px) in {time.time() - t0:.2f}s")


def build_biofuel_turbine():
    clear_scene()

    # Materials (100% matched to ClientPrefabVisualDecorator.Power.cs)
    mat_iron = make_bake_mat("Mat_CastIron", (0.19, 0.21, 0.24), metallic=0.74, roughness=0.50)
    mat_steel = make_bake_mat("Mat_WeatheredSteel", (0.50, 0.54, 0.58), metallic=0.82, roughness=0.38)
    mat_hull = make_bake_mat("Mat_TurbineHull", (0.24, 0.36, 0.28), metallic=0.22, roughness=0.48)
    mat_copper = make_bake_mat("Mat_CopperCoil", (0.84, 0.46, 0.18), metallic=0.88, roughness=0.28)
    mat_brass = make_bake_mat("Mat_Brass", (0.82, 0.64, 0.24), metallic=0.86, roughness=0.30)
    mat_dark = make_bake_mat("Mat_DarkPanel", (0.12, 0.14, 0.17), metallic=0.34, roughness=0.54)
    mat_hazard = make_bake_mat("Mat_HazardYellow", (0.90, 0.68, 0.14), metallic=0.14, roughness=0.52)
    mat_biopipe = make_bake_mat("Mat_BioPipe", (0.72, 0.56, 0.16), metallic=0.55, roughness=0.42)
    mat_ceramic = make_bake_mat("Mat_Ceramic", (0.88, 0.87, 0.82), metallic=0.04, roughness=0.24)
    mat_rotor = make_bake_mat("Mat_RotorSteel", (0.76, 0.80, 0.84), metallic=0.90, roughness=0.22, only_local=True, z_ground_ao=False)
    mat_rotor_hub = make_bake_mat("Mat_RotorBrass", (0.84, 0.66, 0.26), metallic=0.88, roughness=0.26, only_local=True, z_ground_ao=False)

    mat_led = make_simple_mat("Mat_StatusLed", (0.18, 0.96, 0.44), 0.08, 0.14, (0.18, 0.96, 0.44), 2.5)
    mat_fuelbar = make_simple_mat("Mat_FuelBar", (0.92, 0.62, 0.12), 0.10, 0.24, (0.92, 0.62, 0.12), 1.6)
    mat_red = make_simple_mat("Mat_RedTerminal", (0.86, 0.18, 0.15), 0.40, 0.38)
    mat_blue = make_simple_mat("Mat_BlueTerminal", (0.16, 0.44, 0.88), 0.40, 0.38)
    mat_warn = make_simple_mat("Mat_WarningHot", (0.90, 0.34, 0.08), 0.12, 0.44)

    bake_objs = []

    # =========================================================================
    # 1. HEAVY 5x3 OFFSHORE H-BEAM SKID, PEDESTALS & OVERHEAD GANTRY (Mat_CastIron)
    # =========================================================================
    bm_iron = bmesh.new()
    # Main longitudinal H-beams (7.10m long, 0.36m tall)
    for by in (-1.94, -0.96, 0.0, 0.96, 1.94):
        add_box(bm_iron, (0.0, by, 0.18), (7.10, 0.14, 0.36))
        add_box(bm_iron, (0.0, by, 0.03), (7.10, 0.26, 0.06))
        add_box(bm_iron, (0.0, by, 0.33), (7.10, 0.26, 0.06))
    # Cross beams (4.16m wide)
    for bx in (-3.44, -2.30, -1.15, 0.0, 1.15, 2.30, 3.44):
        add_box(bm_iron, (bx, 0.0, 0.18), (0.16, 4.16, 0.32))
    # Heavy deck anchor flange plates & corner lifting padeyes
    for bx in (-3.38, -1.70, 0.0, 1.70, 3.38):
        for by in (-2.04, 2.04):
            add_box(bm_iron, (bx, by, 0.035), (0.32, 0.16, 0.07))
            add_cyl(bm_iron, (bx - 0.08, by, 0.085), 0.022, 0.022, 0.05, segs=6)
            add_cyl(bm_iron, (bx + 0.08, by, 0.085), 0.022, 0.022, 0.05, segs=6)

    # Heavy turbine core support pedestals (elevating shaft to Z = 2.05m!)
    for px, pw, py_span in (
        (-2.35, 0.30, 1.55),  # Intake bellmouth cradle
        (-1.25, 0.34, 1.48),  # Compressor front pedestal
        (-0.55, 0.28, 1.40),  # Compressor/combustor pedestal
        (0.72, 0.32, 1.48),   # Power turbine pedestal
        (1.30, 0.42, 1.62),   # Exhaust collector base pedestal
        (2.18, 0.34, 1.56),   # Alternator front saddle
        (3.05, 0.34, 1.56),   # Alternator rear saddle
    ):
        add_box(bm_iron, (px, SHAFT_Y, 0.96), (pw, py_span, 1.20))
        add_box(bm_iron, (px, SHAFT_Y, 0.42), (pw + 0.16, py_span + 0.18, 0.12))
        # Diagonal structural gusset ribs on pedestals
        for sgn in (-1.0, 1.0):
            add_box(bm_iron, (px, SHAFT_Y + sgn * (py_span * 0.45), 1.42), (pw * 0.85, 0.22, 0.50))

    # Marine air-intake filter house twin A-frame support columns (X = -3.35, -1.95)
    for fx in (-3.32, -1.98):
        for fy in (SHAFT_Y - 0.88, SHAFT_Y + 0.88):
            add_box(bm_iron, (fx, fy, 1.58), (0.16, 0.16, 2.46))
            add_box(bm_iron, (fx, fy, 0.42), (0.28, 0.28, 0.12))
    # Cross-bracing under intake filter house
    add_cyl_between(bm_iron, (-3.32, SHAFT_Y - 0.88, 0.50), (-1.98, SHAFT_Y - 0.88, 2.60), 0.045, 0.045, segs=8)
    add_cyl_between(bm_iron, (-3.32, SHAFT_Y + 0.88, 0.50), (-1.98, SHAFT_Y + 0.88, 2.60), 0.045, 0.045, segs=8)

    # Overhead maintenance gantry frame spanning compressor/combustor/alternator (Z = 0.36 .. 3.58m)
    for gx in (-1.75, 0.15, 2.15, 3.35):
        for gy in (-1.42, 0.96):
            add_box(bm_iron, (gx, gy, 1.96), (0.13, 0.13, 3.20))
        # Top cross beam
        add_box(bm_iron, (gx, -0.23, 3.56), (0.13, 2.52, 0.14))
    # Longitudinal top tie rails
    for gy in (-1.42, 0.96):
        add_box(bm_iron, (0.80, gy, 3.56), (5.24, 0.12, 0.14))

    # Rear day-tank support cradles (3 heavy steel saddles)
    for tx in (-1.85, -0.45, 0.95):
        add_box(bm_iron, (tx, 1.46, 0.68), (0.18, 1.04, 0.64))
        add_box(bm_iron, (tx, 1.46, 0.40), (0.28, 1.18, 0.08))

    # Front access steps (left and right of control cabinet)
    for sx in (-1.45, 1.45):
        add_box(bm_iron, (sx, -2.06, 0.11), (0.72, 0.22, 0.05))
        add_box(bm_iron, (sx, -1.94, 0.24), (0.72, 0.22, 0.05))

    bake_objs.append(create_mesh_obj("BT_HeavySkid", bm_iron, mat_iron, smooth=False, bevel_width=0.006))

    # =========================================================================
    # 2. ANTI-SLIP CATWALK GRATING, LOUVERED INTAKE HOUSE, EXHAUST STACK & PIPES (Mat_WeatheredSteel)
    # =========================================================================
    bm_steel = bmesh.new()
    # Full skid deck anti-slip steel plating & front maintenance walkway slats
    add_box(bm_steel, (0.0, 0.0, 0.375), (6.92, 3.96, 0.03))
    for i in range(18):
        gx = -3.20 + i * 0.375
        add_box(bm_steel, (gx, -1.68, 0.398), (0.045, 0.56, 0.014))

    # Flared air-intake bellmouth & concentric FOD screen at X = -2.42 .. -1.86
    add_cyl(bm_steel, (-2.38, SHAFT_Y, SHAFT_Z), 0.72, 0.64, 0.36, segs=32, rot_euler=(0.0, math.pi * 0.5, 0.0))
    add_cyl(bm_steel, (-2.12, SHAFT_Y, SHAFT_Z), 0.64, 0.62, 0.26, segs=32, rot_euler=(0.0, math.pi * 0.5, 0.0))
    add_torus_pipe(bm_steel, -2.54, SHAFT_Y, SHAFT_Z, 0.72, 0.048, segs=32)
    add_torus_pipe(bm_steel, -2.52, SHAFT_Y, SHAFT_Z, 0.48, 0.018, segs=24)
    add_torus_pipe(bm_steel, -2.52, SHAFT_Y, SHAFT_Z, 0.28, 0.016, segs=20)
    # 6 radial intake struts
    for si in range(6):
        ang = si * (math.pi / 3.0)
        add_cyl_between(
            bm_steel,
            (-2.50, SHAFT_Y + math.cos(ang) * 0.16, SHAFT_Z + math.sin(ang) * 0.16),
            (-2.50, SHAFT_Y + math.cos(ang) * 0.71, SHAFT_Z + math.sin(ang) * 0.71),
            0.022, 0.022, segs=8,
        )

    # Overhead intake filter house rain-louver blades (facing -X) & vertical plenum transition duct
    add_box(bm_steel, (-2.66, SHAFT_Y, 2.78), (1.38, 1.88, 0.18))
    # Transition duct from filter house down into intake plenum
    add_box(bm_steel, (-2.85, SHAFT_Y, 2.38), (0.86, 1.38, 0.88))
    # Slanted rain-hood louvers on -X intake face (Z = 2.95 .. 4.50)
    for li in range(9):
        lz = 2.98 + li * 0.18
        add_box(bm_steel, (-3.48, SHAFT_Y, lz), (0.22, 1.66, 0.036), rot_euler=(0.0, math.radians(-26.0), 0.0))
    # Filter house roof overhang & corner ribs
    add_box(bm_steel, (-2.68, SHAFT_Y, 4.66), (1.72, 2.10, 0.08))
    # Side access hatch frame on intake filter house
    add_box(bm_steel, (-2.65, SHAFT_Y - 1.00, 3.68), (0.72, 0.05, 1.15))

    # Compressor split-case horizontal bolt flanges & stiffening rings
    for sgn in (-1.0, 1.0):
        add_box(bm_steel, (-1.22, SHAFT_Y + sgn * 0.60, SHAFT_Z), (1.32, 0.16, 0.11))
        for bi in range(8):
            bx = -1.78 + bi * 0.16
            add_cyl(bm_steel, (bx, SHAFT_Y + sgn * 0.64, SHAFT_Z), 0.020, 0.020, 0.16, segs=6)
    for rx, rr in ((-1.84, 0.67), (-1.45, 0.63), (-1.02, 0.59), (-0.62, 0.56)):
        add_cyl(bm_steel, (rx, SHAFT_Y, SHAFT_Z), rr, rr, 0.08, segs=28, rot_euler=(0.0, math.pi * 0.5, 0.0))
        add_ring_bolts(bm_steel, rx, SHAFT_Y, SHAFT_Z, rr - 0.03, count=14, bolt_r=0.018, bolt_len=0.11)

    # External bleed-air manifold pipes curving over compressor
    for by_off in (-0.36, 0.36):
        add_cyl_between(bm_steel, (-1.50, SHAFT_Y + by_off, SHAFT_Z + 0.54), (-1.50, SHAFT_Y + by_off, SHAFT_Z + 0.86), 0.065, 0.065, segs=12)
        add_cyl_between(bm_steel, (-1.50, SHAFT_Y + by_off, SHAFT_Z + 0.86), (-0.65, SHAFT_Y + by_off, SHAFT_Z + 0.86), 0.065, 0.065, segs=12)
        add_cyl_between(bm_steel, (-0.65, SHAFT_Y + by_off, SHAFT_Z + 0.86), (-0.65, SHAFT_Y + by_off, SHAFT_Z + 0.50), 0.065, 0.065, segs=12)

    # 8 radial combustor flame-cans (can-annular gas turbine combustor, X = -0.52 .. +0.62)
    for ci in range(8):
        ang = ci * (2.0 * math.pi / 8.0) + math.pi / 8.0
        cy = SHAFT_Y + math.cos(ang) * 0.54
        cz = SHAFT_Z + math.sin(ang) * 0.54
        add_cyl(bm_steel, (0.05, cy, cz), 0.145, 0.135, 1.04, segs=16, rot_euler=(0.0, math.pi * 0.5, 0.0))
        # End cap dome & front mounting collar
        add_cyl(bm_steel, (-0.48, cy, cz), 0.165, 0.165, 0.07, segs=16, rot_euler=(0.0, math.pi * 0.5, 0.0))
        add_cyl(bm_steel, (0.58, cy, cz), 0.155, 0.155, 0.07, segs=16, rot_euler=(0.0, math.pi * 0.5, 0.0))
        # Cross-fire interconnect tube to next can
        ang2 = (ci + 1) * (2.0 * math.pi / 8.0) + math.pi / 8.0
        add_cyl_between(
            bm_steel,
            (0.05, SHAFT_Y + math.cos(ang) * 0.54, SHAFT_Z + math.sin(ang) * 0.54),
            (0.05, SHAFT_Y + math.cos(ang2) * 0.54, SHAFT_Z + math.sin(ang2) * 0.54),
            0.036, 0.036, segs=8,
        )

    # =========================================================================
    # TOWERING 5.45m SILENCED EXHAUST DIFFUSER STACK (X = +1.30, Z = 1.40 .. 5.45m)
    # =========================================================================
    EX_X = 1.30
    # Lower exhaust volute collector box (connects turbine outlet upward)
    add_box(bm_steel, (EX_X, SHAFT_Y, 2.22), (1.06, 1.38, 1.56))
    # Corrugated thermal expansion bellows (Z = 3.04 .. 3.44)
    for bi in range(4):
        bz = 3.08 + bi * 0.10
        add_cyl(bm_steel, (EX_X, SHAFT_Y, bz), 0.56, 0.56, 0.055, segs=28)
        add_cyl(bm_steel, (EX_X, SHAFT_Y, bz + 0.05), 0.50, 0.50, 0.045, segs=28)
    # Main vertical acoustic silencer drum (Z = 3.46 .. 4.92)
    add_cyl(bm_steel, (EX_X, SHAFT_Y, 4.19), 0.52, 0.52, 1.48, segs=32)
    # Perforated heat-shield cage around silencer (12 vertical bars + 5 standoff rings)
    for ri in range(5):
        rz = 3.55 + ri * 0.32
        pts = [(EX_X + math.cos(a) * 0.62, SHAFT_Y + math.sin(a) * 0.62, rz) for a in [k * (2.0 * math.pi / 24.0) for k in range(24)]]
        for k in range(24):
            add_cyl_between(bm_steel, pts[k], pts[(k + 1) % 24], 0.020, 0.020, segs=6)
    for si in range(12):
        ang = si * (2.0 * math.pi / 12.0)
        sx = EX_X + math.cos(ang) * 0.62
        sy = SHAFT_Y + math.sin(ang) * 0.62
        add_cyl_between(bm_steel, (sx, sy, 3.52), (sx, sy, 4.86), 0.018, 0.018, segs=6)
    # Upper exhaust diffuser nozzle & counterweighted hinged rain-flapper cap (reaches Z = 5.45m!)
    add_cyl(bm_steel, (EX_X, SHAFT_Y, 5.14), 0.50, 0.44, 0.46, segs=28)
    add_cyl(bm_steel, (EX_X, SHAFT_Y, 5.38), 0.48, 0.48, 0.06, segs=28)
    # Hinged rain flapper tilted slightly open at 22 deg
    add_cyl(bm_steel, (EX_X + 0.04, SHAFT_Y, 5.45), 0.47, 0.47, 0.032, segs=24, rot_euler=(0.0, math.radians(-18.0), 0.0))
    add_box(bm_steel, (EX_X - 0.52, SHAFT_Y, 5.36), (0.16, 0.14, 0.12))  # Counterweight

    # Alternator end bells, cooling fins (20 axial ribs) & brushless exciter drum
    for fi in range(20):
        ang = fi * (2.0 * math.pi / 20.0)
        fy = SHAFT_Y + math.cos(ang) * 0.74
        fz = SHAFT_Z + math.sin(ang) * 0.74
        add_box(bm_steel, (2.60, fy, fz), (1.06, 0.032, 0.075), rot_euler=(ang, 0.0, 0.0))
    add_cyl(bm_steel, (2.02, SHAFT_Y, SHAFT_Z), 0.68, 0.52, 0.14, segs=28, rot_euler=(0.0, math.pi * 0.5, 0.0))
    add_cyl(bm_steel, (3.20, SHAFT_Y, SHAFT_Z), 0.68, 0.46, 0.18, segs=28, rot_euler=(0.0, math.pi * 0.5, 0.0))
    add_cyl(bm_steel, (3.38, SHAFT_Y, SHAFT_Z), 0.38, 0.36, 0.24, segs=24, rot_euler=(0.0, math.pi * 0.5, 0.0))

    # Rear-left solid biofuel conveyor intake chute: Blender (+1.50, +2.10, 0.36) -> Unity (-1.50, 0.36, -2.10)
    add_box(bm_steel, (1.50, 1.98, 0.66), (0.64, 0.44, 0.46))
    add_box(bm_steel, (1.50, 2.16, 0.50), (0.58, 0.18, 0.28), rot_euler=(math.radians(24.0), 0.0, 0.0))
    add_cyl_between(bm_steel, (1.50, 1.82, 0.82), (1.28, 1.54, 1.24), 0.14, 0.14, segs=14)

    # Rear day-tank side steel maintenance ladder (X = -2.38, Y = 1.46)
    for ly in (1.28, 1.64):
        add_cyl_between(bm_steel, (-2.38, ly, 0.38), (-2.38, ly, 2.18), 0.022, 0.022, segs=8)
    for rung in range(6):
        rz = 0.62 + rung * 0.28
        add_cyl_between(bm_steel, (-2.38, 1.28, rz), (-2.38, 1.64, rz), 0.016, 0.016, segs=8)

    bake_objs.append(create_mesh_obj("BT_SteelAssemblies", bm_steel, mat_steel, smooth=True))

    # =========================================================================
    # 3. INDUSTRIAL OLIVE-GREEN TURBINE HULL, FILTER HOUSE, ALTERNATOR & DAY-TANK (Mat_TurbineHull)
    # =========================================================================
    bm_hull = bmesh.new()
    # Overhead marine air-intake filter house main body (X = -3.38 .. -1.94, Z = 2.86 .. 4.62)
    add_box(bm_hull, (-2.66, SHAFT_Y, 3.74), (1.44, 1.94, 1.76))
    # Tapered axial compressor casing barrel (X = -1.86 .. -0.60)
    add_cyl(bm_hull, (-1.23, SHAFT_Y, SHAFT_Z), 0.62, 0.50, 1.26, segs=32, rot_euler=(0.0, math.pi * 0.5, 0.0))
    # Central combustor inner drum
    add_cyl(bm_hull, (0.05, SHAFT_Y, SHAFT_Z), 0.42, 0.44, 1.18, segs=24, rot_euler=(0.0, math.pi * 0.5, 0.0))
    # Power turbine expansion shroud (X = +0.64 .. +1.05)
    add_cyl(bm_hull, (0.84, SHAFT_Y, SHAFT_Z), 0.52, 0.62, 0.44, segs=28, rot_euler=(0.0, math.pi * 0.5, 0.0))
    # Massive synchronous AC alternator stator barrel (X = +2.06 .. +3.14, r = 0.71m)
    add_cyl(bm_hull, (2.60, SHAFT_Y, SHAFT_Z), 0.71, 0.71, 1.08, segs=32, rot_euler=(0.0, math.pi * 0.5, 0.0))
    # Alternator top air-to-air heat-exchanger box (Z = 2.74 .. 3.24)
    add_box(bm_hull, (2.60, SHAFT_Y, 2.98), (1.02, 1.06, 0.48))

    # Rear pressurized horizontal biofuel day-tank (X = -2.25 .. +1.45, Y = +1.46, Z = 1.38, r = 0.56m)
    add_cyl(bm_hull, (-0.40, 1.46, 1.38), 0.56, 0.56, 3.70, segs=28, rot_euler=(0.0, math.pi * 0.5, 0.0))
    # Domed dished tank end caps
    add_cyl(bm_hull, (-2.28, 1.46, 1.38), 0.54, 0.34, 0.14, segs=24, rot_euler=(0.0, -math.pi * 0.5, 0.0))
    add_cyl(bm_hull, (1.48, 1.46, 1.38), 0.54, 0.34, 0.14, segs=24, rot_euler=(0.0, math.pi * 0.5, 0.0))

    bake_objs.append(create_mesh_obj("BT_TurbineHull", bm_hull, mat_hull, smooth=True))

    # =========================================================================
    # 4. COPPER FUEL MANIFOLDS, HV BUSBARS & HEAT EXCHANGER COILS (Mat_CopperCoil)
    # =========================================================================
    bm_cop = bmesh.new()
    # Dual high-pressure copper fuel manifold rings around combustor
    add_torus_pipe(bm_cop, -0.34, SHAFT_Y, SHAFT_Z, 0.74, 0.032, segs=28)
    add_torus_pipe(bm_cop, 0.36, SHAFT_Y, SHAFT_Z, 0.74, 0.026, segs=28)
    # 8 copper injector pigtail lines from ring into each flame can
    for ci in range(8):
        ang = ci * (2.0 * math.pi / 8.0) + math.pi / 8.0
        p_ring = (-0.34, SHAFT_Y + math.cos(ang) * 0.74, SHAFT_Z + math.sin(ang) * 0.74)
        p_can = (-0.42, SHAFT_Y + math.cos(ang) * 0.56, SHAFT_Z + math.sin(ang) * 0.56)
        add_cyl_between(bm_cop, p_ring, p_can, 0.018, 0.018, segs=8)

    # Heavy copper HV busbars linking alternator HV insulators down to front switchgear
    for bi, bx in enumerate((2.34, 2.60, 2.86)):
        add_cyl_between(bm_cop, (bx, SHAFT_Y, 3.68), (bx, SHAFT_Y - 0.62, 3.68), 0.024, 0.024, segs=10)
        add_cyl_between(bm_cop, (bx, SHAFT_Y - 0.62, 3.68), (bx, SHAFT_Y - 0.62, 3.30), 0.024, 0.024, segs=10)
    # Main armored copper conduit running from alternator to front switchgear cabinet
    add_cyl_between(bm_cop, (2.60, SHAFT_Y - 0.58, 0.72), (0.48, -1.78, 0.72), 0.048, 0.048, segs=12)
    add_cyl_between(bm_cop, (2.60, SHAFT_Y - 0.58, 1.45), (2.60, SHAFT_Y - 0.58, 0.72), 0.048, 0.048, segs=12)

    bake_objs.append(create_mesh_obj("BT_CopperManifolds", bm_cop, mat_copper, smooth=True))

    # =========================================================================
    # 5. BRASS VALVES, INJECTOR NOZZLES, DAY-TANK FITTINGS & CERAMIC INSULATORS
    # =========================================================================
    bm_brass = bmesh.new()
    # 8 brass fuel injector bosses on flame cans
    for ci in range(8):
        ang = ci * (2.0 * math.pi / 8.0) + math.pi / 8.0
        add_cyl(
            bm_brass,
            (-0.52, SHAFT_Y + math.cos(ang) * 0.54, SHAFT_Z + math.sin(ang) * 0.54),
            0.052, 0.042, 0.11, segs=12, rot_euler=(0.0, math.pi * 0.5, 0.0),
        )
    # Day-tank top brass manway hatch, pressure relief valve & filler cap
    add_cyl(bm_brass, (-0.40, 1.46, 2.02), 0.24, 0.24, 0.14, segs=20)
    add_cyl(bm_brass, (-1.45, 1.46, 2.00), 0.12, 0.12, 0.16, segs=16)
    add_cyl(bm_brass, (0.65, 1.46, 2.04), 0.075, 0.075, 0.22, segs=12)
    # Brass tension straps around rear day-tank
    for sx in (-1.85, -0.90, 0.05, 0.95):
        add_torus_pipe(bm_brass, sx, 1.46, 1.38, 0.575, 0.022, segs=24)

    # Rear-center fuel inlet shutoff valve handwheel & inline Y-strainer near Blender (0.0, +2.05, 0.14)
    add_cyl(bm_brass, (0.0, 2.02, 0.14), 0.088, 0.088, 0.16, segs=14, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    add_cyl(bm_brass, (0.0, 2.02, 0.28), 0.022, 0.022, 0.16, segs=10)
    add_torus_pipe(bm_brass, 0.0, 2.02, 0.37, 0.095, 0.016, segs=16)

    bake_objs.append(create_mesh_obj("BT_BrassFittings", bm_brass, mat_brass, smooth=True))

    # 3 Tall ribbed porcelain HV standoff insulators on top of alternator cooler box
    bm_cer = bmesh.new()
    for bx in (2.34, 2.60, 2.86):
        add_cyl(bm_cer, (bx, SHAFT_Y, 3.44), 0.078, 0.068, 0.42, segs=16)
        for shed in range(4):
            add_cyl(bm_cer, (bx, SHAFT_Y, 3.30 + shed * 0.095), 0.125, 0.095, 0.036, segs=16)
    bake_objs.append(create_mesh_obj("BT_HvInsulators", bm_cer, mat_ceramic, smooth=True))

    # =========================================================================
    # 6. REAR-CENTER VANILLA FUEL PIPE INLET FLANGE & SUPPLY RISER (Mat_BioPipe)
    #    Exact Raft grid mate: Blender (0.0, +2.25, 0.14) -> Unity (0.0, 0.14, -2.25)
    # =========================================================================
    bm_pipe = bmesh.new()
    # Bolted inlet flange plate flush at Y = +2.25, Z = 0.14
    add_cyl(bm_pipe, (0.0, 2.23, 0.14), 0.135, 0.135, 0.045, segs=18, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    # Horizontal pipe stub inward from Y = 2.25 to Y = 1.46
    add_cyl_between(bm_pipe, (0.0, 2.25, 0.14), (0.0, 1.46, 0.14), 0.068, 0.068, segs=14)
    # Vertical riser up into bottom of rear biofuel day-tank
    add_cyl_between(bm_pipe, (0.0, 1.46, 0.14), (0.0, 1.46, 0.88), 0.068, 0.068, segs=14)
    # High-pressure fuel feed pipe from day-tank forward to combustor copper manifold ring
    add_cyl_between(bm_pipe, (-0.34, 1.46, 1.38), (-0.34, SHAFT_Y + 0.74, 1.38), 0.048, 0.048, segs=12)
    add_cyl_between(bm_pipe, (-0.34, SHAFT_Y + 0.74, 1.38), (-0.34, SHAFT_Y + 0.74, SHAFT_Z), 0.048, 0.048, segs=12)
    bake_objs.append(create_mesh_obj("BT_BiofuelPlumbing", bm_pipe, mat_biopipe, smooth=True))

    # =========================================================================
    # 7. HAZARD BUMPERS, SAFETY HANDRAILS, OVERHEAD CRANE MONORAIL & COUPLING GUARD (Mat_HazardYellow)
    # =========================================================================
    bm_haz = bmesh.new()
    # Perimeter skid hazard bumpers
    add_box(bm_haz, (0.0, -2.09, 0.18), (7.14, 0.06, 0.24))
    add_box(bm_haz, (0.0, 2.09, 0.18), (7.14, 0.06, 0.24))
    add_box(bm_haz, (-3.56, 0.0, 0.18), (0.06, 4.20, 0.24))
    add_box(bm_haz, (3.56, 0.0, 0.18), (0.06, 4.20, 0.24))

    # Yellow overhead maintenance crane monorail I-beam & hoist trolley (Z = 3.42m)
    add_box(bm_haz, (0.80, SHAFT_Y, 3.42), (5.16, 0.16, 0.20))
    add_box(bm_haz, (0.05, SHAFT_Y, 3.24), (0.42, 0.30, 0.22))  # Hoist trolley block

    # Yellow tubular safety handrails along front catwalk (with gap for center switchgear & steps)
    for rx1, rx2 in ((-3.40, -1.90), (1.90, 3.40)):
        add_cyl_between(bm_haz, (rx1, -1.96, 1.34), (rx2, -1.96, 1.34), 0.022, 0.022, segs=8)
        add_cyl_between(bm_haz, (rx1, -1.96, 0.86), (rx2, -1.96, 0.86), 0.018, 0.018, segs=8)
        for px in (rx1, (rx1 + rx2) * 0.5, rx2):
            add_cyl_between(bm_haz, (px, -1.96, 0.38), (px, -1.96, 1.36), 0.022, 0.022, segs=8)

    # Open safety guard arch over exposed high-speed coupling flywheel (X = +1.88)
    for ang_deg in range(-60, 241, 30):
        a1 = math.radians(ang_deg)
        a2 = math.radians(ang_deg + 30)
        p1 = (1.88, SHAFT_Y + math.cos(a1) * 0.52, SHAFT_Z + math.sin(a1) * 0.52)
        p2 = (1.88, SHAFT_Y + math.cos(a2) * 0.52, SHAFT_Z + math.sin(a2) * 0.52)
        add_cyl_between(bm_haz, p1, p2, 0.022, 0.022, segs=8)

    bake_objs.append(create_mesh_obj("BT_HazardSafety", bm_haz, mat_hazard, smooth=False, bevel_width=0.004))

    # =========================================================================
    # 8. FRONT WALK-UP INDUSTRIAL SWITCHGEAR & TELEMETRY CABINET (Mat_DarkPanel)
    #    Centered at X = 0.0, facing -Y (Unity +Z), human height Z = 0.36 .. 2.02m!
    # =========================================================================
    bm_cab = bmesh.new()
    # Main freestanding NEMA switchgear cabinet
    add_box(bm_cab, (0.0, -1.86, 1.19), (1.16, 0.48, 1.66))
    # Sloped upper rain-visor / meter hood
    add_box(bm_cab, (0.0, -2.02, 1.98), (1.22, 0.28, 0.14), rot_euler=(math.radians(14.0), 0.0, 0.0))
    # Recessed telemetry bezel panel (Z = 1.56m, eye level for player!)
    add_box(bm_cab, (0.0, -2.105, 1.56), (0.86, 0.024, 0.24))
    # Heavy 3-gear mechanical throttle quadrant & lever on left side of panel
    add_box(bm_cab, (-0.34, -2.115, 1.12), (0.18, 0.06, 0.32))
    add_cyl_between(bm_cab, (-0.34, -2.13, 1.12), (-0.34, -2.28, 1.28), 0.020, 0.020, segs=10)
    add_cyl(bm_cab, (-0.34, -2.28, 1.28), 0.032, 0.032, 0.12, segs=12, rot_euler=(0.0, math.pi * 0.5, 0.0))
    # Lower ventilation louvers
    for li in range(6):
        add_box(bm_cab, (0.24, -2.105, 0.62 + li * 0.075), (0.44, 0.022, 0.030))
    # Terminal junction shroud at bottom front
    add_box(bm_cab, (0.0, -2.08, 0.34), (0.44, 0.12, 0.22))
    bake_objs.append(create_mesh_obj("BT_ControlCabinet", bm_cab, mat_dark, smooth=False, bevel_width=0.005))

    # =========================================================================
    # 9. ROTATING HIGH-SPEED COMPRESSOR FAN & COUPLING FLYWHEEL
    #    Centered on shaft axis (Y = SHAFT_Y = -0.18, Z = SHAFT_Z = 2.05), spins around X!
    # =========================================================================
    bm_blades = bmesh.new()
    # 14 large twisted titanium axial compressor fan blades at intake (X = -2.35)
    num_blades = 14
    for bi in range(num_blades):
        ang = bi * (2.0 * math.pi / num_blades)
        m_blade = (
            Matrix.Translation(Vector((-2.35, SHAFT_Y, SHAFT_Z)))
            @ Euler((ang, 0.0, 0.0), 'XYZ').to_matrix().to_4x4()
            @ Matrix.Translation(Vector((0.0, 0.39, 0.0)))
            @ Euler((0.0, math.radians(30.0), 0.0), 'XYZ').to_matrix().to_4x4()
            @ Matrix.Diagonal((0.038, 0.48, 0.135, 1.0))
        )
        bmesh.ops.create_cube(bm_blades, size=1.0, matrix=m_blade)

    # Exposed high-speed toothed diaphragm coupling flywheel (X = +1.88)
    add_cyl(bm_blades, (1.88, SHAFT_Y, SHAFT_Z), 0.40, 0.40, 0.14, segs=28, rot_euler=(0.0, math.pi * 0.5, 0.0))
    for ti in range(16):
        ang = ti * (2.0 * math.pi / 16.0)
        add_box(
            bm_blades,
            (1.88, SHAFT_Y + math.cos(ang) * 0.42, SHAFT_Z + math.sin(ang) * 0.42),
            (0.12, 0.044, 0.036),
            rot_euler=(ang, 0.0, 0.0),
        )
    bake_objs.append(create_mesh_obj("BT_RotorBlades", bm_blades, mat_rotor, smooth=True))

    bm_hub = bmesh.new()
    # Machined central nose spinner cone at intake (X = -2.44)
    add_cyl(bm_hub, (-2.44, SHAFT_Y, SHAFT_Z), 0.19, 0.03, 0.34, segs=22, rot_euler=(0.0, -math.pi * 0.5, 0.0))
    # Central coupling shaft collar at X = +1.88
    add_cyl(bm_hub, (1.88, SHAFT_Y, SHAFT_Z), 0.18, 0.18, 0.22, segs=20, rot_euler=(0.0, math.pi * 0.5, 0.0))
    bake_objs.append(create_mesh_obj("BT_RotorHub", bm_hub, mat_rotor_hub, smooth=True))

    # =========================================================================
    # 10. UNBAKED LED, 5-SEGMENT FUEL BAR, WARNING DECAL & FRONT BINDING POSTS
    # =========================================================================
    bm_led = bmesh.new()
    add_cyl(bm_led, (0.32, -2.120, 1.56), 0.038, 0.038, 0.030, segs=18, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    create_mesh_obj("BT_StatusLed", bm_led, mat_led, smooth=True)

    for idx in range(5):
        bm_seg = bmesh.new()
        bx = 0.18 - idx * 0.105  # left-to-right in Unity (-X -> +X)
        add_box(bm_seg, (bx, -2.118, 1.56), (0.074, 0.020, 0.095))
        create_mesh_obj(f"BT_FuelBar_{idx}", bm_seg, mat_fuelbar, smooth=False)

    # Binding posts: Blender (+0.14, -2.14, 0.34) -> Unity (-0.14, 0.34, +2.14)
    bm_red = bmesh.new()
    add_cyl(bm_red, (0.14, -2.14, 0.34), 0.036, 0.036, 0.072, segs=16, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    create_mesh_obj("BT_RedTerminal", bm_red, mat_red, smooth=True)

    bm_blue = bmesh.new()
    add_cyl(bm_blue, (-0.14, -2.14, 0.34), 0.036, 0.036, 0.072, segs=16, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    create_mesh_obj("BT_BlueTerminal", bm_blue, mat_blue, smooth=True)

    # Hot exhaust warning plate on exhaust collector front face
    bm_warn = bmesh.new()
    add_box(bm_warn, (EX_X, SHAFT_Y - 0.70, 2.22), (0.42, 0.016, 0.28))
    create_mesh_obj("BT_WarningHot", bm_warn, mat_warn, smooth=False)

    # =========================================================================
    # 11. BAKE CONTACT AO & EXPORT OBJ + BLEND
    # =========================================================================
    source_mats = [
        mat_iron, mat_steel, mat_hull, mat_copper, mat_brass,
        mat_dark, mat_hazard, mat_biopipe, mat_ceramic,
        mat_rotor, mat_rotor_hub,
    ]
    bake_ao_map(bake_objs, source_mats, "biofuel_turbine_ao.png")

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
    print("[BiofuelTurbine] Exported real-scale 5x3 offshore gas-turbine biofuel_turbine.blend & biofuel_turbine.obj successfully.")


if __name__ == "__main__":
    build_biofuel_turbine()
