import bpy
import bmesh
import math
import os
from mathutils import Vector, Matrix, Euler

OUT_DIR = r"C:\Users\77578\.gemini\antigravity\scratch\Industrial Raft\assets\models\industrial_lamp"
os.makedirs(OUT_DIR, exist_ok=True)


def clear_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def make_material(name, base_color, metallic=0.0, roughness=0.5, emission_color=None, emission_strength=0.0, alpha=1.0):
    mat = bpy.data.materials.new(name=name)
    mat.use_nodes = True
    nodes = mat.node_tree.nodes
    links = mat.node_tree.links
    bsdf = next((n for n in nodes if n.type == "BSDF_PRINCIPLED"), None)
    if bsdf is None:
        bsdf = nodes.new("ShaderNodeBsdfPrincipled")
    bsdf.inputs["Base Color"].default_value = (*base_color, 1.0)
    bsdf.inputs["Metallic"].default_value = metallic
    bsdf.inputs["Roughness"].default_value = roughness
    if "Alpha" in bsdf.inputs:
        bsdf.inputs["Alpha"].default_value = alpha
    if emission_color is not None and emission_strength > 0.0:
        if "Emission Color" in bsdf.inputs:
            bsdf.inputs["Emission Color"].default_value = (*emission_color, 1.0)
        if "Emission Strength" in bsdf.inputs:
            bsdf.inputs["Emission Strength"].default_value = emission_strength
    return mat


def create_mesh_object(name, bm, mat, smooth=True, bevel_width=0.0, bevel_segments=1, flip_normals=False):
    if bevel_width > 0.0:
        bmesh.ops.bevel(
            bm,
            geom=list(bm.edges),
            offset=bevel_width,
            segments=bevel_segments,
            affect='EDGES',
            clamp_overlap=True,
        )
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    if flip_normals:
        bmesh.ops.reverse_faces(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()

    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    if mat is not None:
        obj.data.materials.append(mat)

    if smooth:
        for poly in mesh.polygons:
            poly.use_smooth = True
    else:
        for poly in mesh.polygons:
            poly.use_smooth = False

    # 生成基础盒投影 UV，确保导出 OBJ 带有完整 vt
    bm_uv = bmesh.new()
    bm_uv.from_mesh(mesh)
    uv_layer = bm_uv.loops.layers.uv.verify()
    for face in bm_uv.faces:
        n = face.normal
        ax, ay, az = abs(n.x), abs(n.y), abs(n.z)
        for loop in face.loops:
            co = loop.vert.co
            if az >= ax and az >= ay:
                u, v = co.x * 2.0, co.y * 2.0
            elif ax >= ay and ax >= az:
                u, v = co.y * 2.0, co.z * 2.0
            else:
                u, v = co.x * 2.0, co.z * 2.0
            loop[uv_layer].uv = (u, v)
    bm_uv.to_mesh(mesh)
    bm_uv.free()
    return obj


def add_box(bm, center, size, rot_euler=(0, 0, 0)):
    mat = Matrix.Translation(center) @ Euler(rot_euler, 'XYZ').to_matrix().to_4x4() @ Matrix.Diagonal((*size, 1.0))
    bmesh.ops.create_cube(bm, size=1.0, matrix=mat)


def add_cylinder(bm, center, radius1, radius2, depth, segments=16, rot_euler=(0, 0, 0), cap_ends=True):
    mat = Matrix.Translation(center) @ Euler(rot_euler, 'XYZ').to_matrix().to_4x4()
    bmesh.ops.create_cone(
        bm,
        cap_ends=cap_ends,
        cap_tris=False,
        segments=segments,
        radius1=radius1,
        radius2=radius2,
        depth=depth,
        matrix=mat,
    )


def add_lathe(bm, profile_rz, segments=20, center=Vector((0, 0, 0)), close_bottom=False, close_top=False):
    """围绕 Z 轴旋转二维轮廓 [(r, z), ...] 生成旋转体"""
    rings = []
    for r, z in profile_rz:
        ring = []
        for i in range(segments):
            ang = 2.0 * math.pi * i / segments
            x = center.x + r * math.cos(ang)
            y = center.y + r * math.sin(ang)
            ring.append(bm.verts.new((x, y, center.z + z)))
        rings.append(ring)

    for j in range(len(rings) - 1):
        r0 = rings[j]
        r1 = rings[j + 1]
        for i in range(segments):
            ni = (i + 1) % segments
            bm.faces.new((r0[i], r0[ni], r1[ni], r1[i]))

    if close_bottom and len(rings) > 0:
        bm.faces.new(list(reversed(rings[0])))
    if close_top and len(rings) > 0:
        bm.faces.new(rings[-1])


def add_tube_along_points(bm, points, radius, segments=10, cap_ends=True):
    """沿三维路径点生成平滑扫掠圆管"""
    n_pts = len(points)
    if n_pts < 2:
        return
    rings = []
    prev_up = Vector((0, 0, 1))

    for idx, pt in enumerate(points):
        if idx == 0:
            tangent = (points[1] - points[0]).normalized()
        elif idx == n_pts - 1:
            tangent = (points[-1] - points[-2]).normalized()
        else:
            t1 = (points[idx] - points[idx - 1]).normalized()
            t2 = (points[idx + 1] - points[idx]).normalized()
            tangent = (t1 + t2)
            if tangent.length < 1e-5:
                tangent = t2
            else:
                tangent.normalize()

        # 构造稳定正交标架
        ref = prev_up
        if abs(tangent.dot(ref)) > 0.95:
            ref = Vector((1, 0, 0))
            if abs(tangent.dot(ref)) > 0.95:
                ref = Vector((0, 1, 0))
        binorm = tangent.cross(ref).normalized()
        norm = binorm.cross(tangent).normalized()
        prev_up = norm

        r_cur = radius[idx] if isinstance(radius, (list, tuple)) else radius
        ring = []
        for s in range(segments):
            ang = 2.0 * math.pi * s / segments
            offset = (norm * math.cos(ang) + binorm * math.sin(ang)) * r_cur
            ring.append(bm.verts.new(pt + offset))
        rings.append(ring)

    for j in range(len(rings) - 1):
        r0 = rings[j]
        r1 = rings[j + 1]
        for s in range(segments):
            ns = (s + 1) % segments
            bm.faces.new((r0[s], r0[ns], r1[ns], r1[s]))

    if cap_ends:
        bm.faces.new(list(reversed(rings[0])))
        bm.faces.new(rings[-1])


def build_lamp():
    clear_scene()

    # 材质定义（Raft 航海废土工业配色）
    mat_wood = make_material("Mat_WoodBase", (0.42, 0.27, 0.16), metallic=0.05, roughness=0.78)
    mat_iron = make_material("Mat_CastIron", (0.20, 0.22, 0.25), metallic=0.72, roughness=0.52)
    mat_brass = make_material("Mat_Brass", (0.76, 0.56, 0.24), metallic=0.82, roughness=0.35)
    mat_enamel_out = make_material("Mat_EnamelOuter", (0.16, 0.44, 0.48), metallic=0.30, roughness=0.30)
    mat_enamel_in = make_material("Mat_EnamelInner", (0.93, 0.89, 0.78), metallic=0.05, roughness=0.25)
    mat_cage = make_material("Mat_SteelCage", (0.30, 0.32, 0.34), metallic=0.80, roughness=0.42)
    mat_glass = make_material("Mat_GlassBulb", (1.0, 0.94, 0.78), metallic=0.0, roughness=0.12,
                              emission_color=(1.0, 0.86, 0.52), emission_strength=1.2, alpha=0.52)
    mat_filament = make_material("Mat_Filament", (1.0, 0.82, 0.35), metallic=0.2, roughness=0.2,
                                 emission_color=(1.0, 0.78, 0.28), emission_strength=14.0)
    mat_led = make_material("Mat_IndicatorLed", (0.14, 0.96, 0.62), metallic=0.1, roughness=0.2,
                            emission_color=(0.14, 0.96, 0.62), emission_strength=4.0)
    mat_red = make_material("Mat_RedTerminal", (0.86, 0.18, 0.15), metallic=0.4, roughness=0.4)
    mat_blue = make_material("Mat_BlueTerminal", (0.16, 0.44, 0.88), metallic=0.4, roughness=0.4)

    # =========================================================
    # 1. 风化拼接木底座（3 块拼合浮木板，微微错落，带倒角）
    # =========================================================
    bm_wood = bmesh.new()
    plank_specs = [
        (Vector((-0.145, 0.002, 0.024)), (0.132, 0.42, 0.048), (0.0, 0.0, 0.012)),
        (Vector((0.000, -0.003, 0.025)), (0.140, 0.44, 0.050), (0.0, 0.0, -0.008)),
        (Vector((0.145, 0.004, 0.023)), (0.132, 0.41, 0.046), (0.0, 0.0, 0.015)),
    ]
    for pos, size, rot in plank_specs:
        add_box(bm_wood, pos, size, rot)
    # 底部两根横向加固木条（微微抬高木板离甲板一点层次）
    add_box(bm_wood, Vector((0.0, -0.15, 0.012)), (0.43, 0.055, 0.024))
    add_box(bm_wood, Vector((0.0, 0.15, 0.012)), (0.43, 0.055, 0.024))
    create_mesh_object("Lamp_WoodBase", bm_wood, mat_wood, smooth=False, bevel_width=0.006, bevel_segments=1)

    # =========================================================
    # 2. 铸铁底座法兰、包角铁片、主立柱与鹅颈弯管、接线盒、加强筋
    # =========================================================
    bm_iron = bmesh.new()

    # 四个手工铁皮包角
    for sx in (-1, 1):
        for sy in (-1, 1):
            add_box(bm_iron, Vector((sx * 0.195, sy * 0.195, 0.032)), (0.055, 0.055, 0.042))

    # 阶梯铸铁法兰底座（略微偏向 -Y，给鹅颈向前探出留重心平衡）
    pole_xy = Vector((0.0, -0.075, 0.0))
    flange_profile = [
        (0.115, 0.048),
        (0.115, 0.068),
        (0.088, 0.076),
        (0.078, 0.105),
        (0.050, 0.118),
        (0.034, 0.145),
    ]
    add_lathe(bm_iron, flange_profile, segments=16, center=pole_xy, close_bottom=True, close_top=True)

    # 下段粗立管（0.13m -> 0.86m）
    add_cylinder(bm_iron, pole_xy + Vector((0, 0, 0.495)), 0.028, 0.025, 0.73, segments=14)

    # 根部带弧度的三角加强筋（承托立柱）
    gusset_pts = [
        pole_xy + Vector((-0.010, 0.022, 0.068)),
        pole_xy + Vector((0.010, 0.022, 0.068)),
        pole_xy + Vector((0.010, 0.145, 0.068)),
        pole_xy + Vector((-0.010, 0.145, 0.068)),
        pole_xy + Vector((-0.010, 0.022, 0.270)),
        pole_xy + Vector((0.010, 0.022, 0.270)),
    ]
    gv = [bm_iron.verts.new(p) for p in gusset_pts]
    bm_iron.faces.new((gv[0], gv[3], gv[2], gv[1]))  # 底
    bm_iron.faces.new((gv[0], gv[1], gv[5], gv[4]))  # 竖背
    bm_iron.faces.new((gv[3], gv[4], gv[5], gv[2]))  # 斜边
    bm_iron.faces.new((gv[0], gv[4], gv[3]))         # 左三角
    bm_iron.faces.new((gv[1], gv[2], gv[5]))         # 右三角

    # 上段细立管 + 优雅 180° 鹅颈弯管（从 z=0.86 上升至 1.48，然后向前 +Y 弯过 0.28m 落到灯头中心 y=+0.205, z=1.40）
    goose_pts = []
    # 直线段 z: 0.86 -> 1.44
    for i in range(6):
        t = i / 5.0
        goose_pts.append(Vector((0.0, -0.075, 0.86 + t * 0.58)))
    # 弧形鹅颈弯管：圆心在 (0, +0.065, 1.44)，半径 0.14m，角度从 pi 到 0
    arc_center = Vector((0.0, 0.065, 1.44))
    arc_r = 0.140
    for i in range(1, 13):
        ang = math.pi * (1.0 - i / 12.0)
        y = arc_center.y - arc_r * math.cos(ang)
        z = arc_center.z + arc_r * math.sin(ang)
        goose_pts.append(Vector((0.0, y, z)))
    # 短垂直下探接灯座
    goose_pts.append(Vector((0.0, 0.205, 1.385)))
    add_tube_along_points(bm_iron, goose_pts, radius=0.0185, segments=12, cap_ends=True)

    # 底座前方工业接线盒（带防雨斜盖）
    jbox_center = Vector((0.0, 0.105, 0.092))
    add_box(bm_iron, jbox_center, (0.145, 0.115, 0.088))
    add_box(bm_iron, jbox_center + Vector((0, 0, 0.048)), (0.156, 0.126, 0.014))

    # 接线盒到立柱之间的短护线管
    add_cylinder(bm_iron, Vector((0.0, 0.015, 0.095)), 0.014, 0.014, 0.14, segments=10, rot_euler=(math.pi / 2.0, 0, 0))

    create_mesh_object("Lamp_CastIron", bm_iron, mat_iron, smooth=True, bevel_width=0.002, bevel_segments=1)

    # =========================================================
    # 3. 黄铜件：管箍、螺栓、拨动开关、灯头螺纹座、灯罩顶环
    # =========================================================
    bm_brass = bmesh.new()

    # 4 颗底座木板包角六角螺栓
    for sx in (-1, 1):
        for sy in (-1, 1):
            add_cylinder(bm_brass, Vector((sx * 0.195, sy * 0.195, 0.056)), 0.012, 0.012, 0.012, segments=6)

    # 4 颗法兰铆钉螺栓
    for i in range(4):
        ang = math.pi / 4.0 + i * math.pi / 2.0
        bx = pole_xy.x + 0.092 * math.cos(ang)
        by = pole_xy.y + 0.092 * math.sin(ang)
        add_cylinder(bm_brass, Vector((bx, by, 0.072)), 0.009, 0.009, 0.012, segments=6)

    # 中段黄铜变径管箍接头（z = 0.86）
    coupling_profile = [
        (0.032, 0.835),
        (0.038, 0.842),
        (0.038, 0.878),
        (0.030, 0.885),
        (0.024, 0.900),
    ]
    add_lathe(bm_brass, coupling_profile, segments=14, center=pole_xy, close_bottom=True, close_top=True)

    # 立柱中上部两个装饰铜抱箍
    for cz in (0.48, 1.18):
        add_cylinder(bm_brass, pole_xy + Vector((0, 0, cz)), 0.031 if cz < 0.8 else 0.023, 0.031 if cz < 0.8 else 0.023, 0.024, segments=14)

    # 接线盒上的工业拨动开关（金属基座 + 倾斜拨杆）
    sw_base = jbox_center + Vector((0.038, 0.060, 0.010))
    add_cylinder(bm_brass, sw_base, 0.015, 0.012, 0.018, segments=10, rot_euler=(math.pi / 2.0, 0, 0))
    add_cylinder(bm_brass, sw_base + Vector((0.0, 0.022, 0.012)), 0.0055, 0.0085, 0.038, segments=8, rot_euler=(math.pi / 2.0 - 0.45, 0, 0))

    # 顶部复古灯头座（挂在鹅颈末端 y=0.205, z=1.385 下方）
    lamp_center = Vector((0.0, 0.205, 0.0))
    socket_profile = [
        (0.024, 1.395),
        (0.034, 1.385),
        (0.038, 1.365),
        (0.048, 1.352),
        (0.048, 1.330),
        (0.036, 1.318),
        (0.036, 1.275),
        (0.030, 1.265),
    ]
    add_lathe(bm_brass, socket_profile, segments=16, center=lamp_center, close_bottom=True, close_top=True)

    # 灯头侧面经典黄铜旋转开关拧手（很有工业复古味）
    add_cylinder(bm_brass, lamp_center + Vector((0.048, 0.0, 1.300)), 0.007, 0.007, 0.026, segments=8, rot_euler=(0, math.pi / 2.0, 0))
    add_box(bm_brass, lamp_center + Vector((0.062, 0.0, 1.300)), (0.008, 0.026, 0.014))

    create_mesh_object("Lamp_BrassFittings", bm_brass, mat_brass, smooth=True)

    # =========================================================
    # 4. 复古搪瓷宽檐防眩灯罩（外层海风青绿 + 内层暖白反光面）
    # =========================================================
    # 外层轮廓（从顶颈 z=1.340 弧形张开至宽檐 z=1.225，再带经典卷边）
    bm_shade_out = bmesh.new()
    shade_out_profile = [
        (0.046, 1.345),
        (0.068, 1.335),
        (0.115, 1.308),
        (0.168, 1.272),
        (0.205, 1.240),
        (0.214, 1.226),
        (0.210, 1.216),  # 卷边下沿
        (0.200, 1.218),
    ]
    add_lathe(bm_shade_out, shade_out_profile, segments=24, center=lamp_center, close_bottom=False, close_top=False)
    create_mesh_object("Lamp_EnamelShadeOuter", bm_shade_out, mat_enamel_out, smooth=True)

    # 内层暖白反光面（略向内偏移 4mm，反转法线确保朝下/朝内，在 Unity 单面渲染下从下方清晰可见）
    bm_shade_in = bmesh.new()
    shade_in_profile = [
        (0.036, 1.332),
        (0.062, 1.326),
        (0.110, 1.300),
        (0.162, 1.266),
        (0.198, 1.236),
        (0.200, 1.218),
    ]
    add_lathe(bm_shade_in, shade_in_profile, segments=24, center=lamp_center, close_bottom=False, close_top=False)
    create_mesh_object("Lamp_EnamelShadeInner", bm_shade_in, mat_enamel_in, smooth=True, flip_normals=True)

    # =========================================================
    # 5. 航海防护铁丝网笼（6 根弧形筋 + 2 道水平加固圆环 + 底部收口环）
    # =========================================================
    bm_cage = bmesh.new()
    wire_r = 0.0045

    # 3 道水平护圈（z=1.245 顶部卡圈、z=1.165 中腰护圈、z=1.088 底部收口圈）
    ring_specs = [
        (0.072, 1.250),
        (0.090, 1.175),
        (0.062, 1.095),
        (0.022, 1.070),
    ]
    for rr, rz in ring_specs:
        ring_pts = []
        segs = 20
        for i in range(segs + 1):
            ang = 2.0 * math.pi * i / segs
            ring_pts.append(lamp_center + Vector((rr * math.cos(ang), rr * math.sin(ang), rz)))
        add_tube_along_points(bm_cage, ring_pts, radius=wire_r * 1.15, segments=6, cap_ends=False)

    # 6 根弧形纵向防护筋
    num_ribs = 6
    rib_profile = [
        (0.056, 1.270),
        (0.076, 1.245),
        (0.092, 1.200),
        (0.091, 1.155),
        (0.075, 1.115),
        (0.048, 1.084),
        (0.020, 1.070),
    ]
    for k in range(num_ribs):
        ang = 2.0 * math.pi * k / num_ribs + math.pi / 6.0
        ca, sa = math.cos(ang), math.sin(ang)
        pts = [lamp_center + Vector((r * ca, r * sa, z)) for r, z in rib_profile]
        add_tube_along_points(bm_cage, pts, radius=wire_r, segments=6, cap_ends=True)

    create_mesh_object("Lamp_SteelCage", bm_cage, mat_cage, smooth=True)

    # =========================================================
    # 6. 经典爱迪生梨形玻璃灯泡
    # =========================================================
    bm_bulb = bmesh.new()
    bulb_profile = [
        (0.024, 1.268),
        (0.027, 1.248),
        (0.038, 1.224),
        (0.054, 1.192),
        (0.060, 1.162),
        (0.054, 1.132),
        (0.038, 1.110),
        (0.016, 1.098),
        (0.002, 1.095),
    ]
    add_lathe(bm_bulb, bulb_profile, segments=18, center=lamp_center, close_bottom=True, close_top=True)
    create_mesh_object("Lamp_GlassBulb", bm_bulb, mat_glass, smooth=True)

    # =========================================================
    # 7. 内部发光钨丝（双 U 螺旋爱迪生灯丝）
    # =========================================================
    bm_fil = bmesh.new()
    fil_pts = [
        lamp_center + Vector((-0.012, 0.0, 1.252)),
        lamp_center + Vector((-0.016, 0.0, 1.200)),
        lamp_center + Vector((-0.018, 0.008, 1.162)),
        lamp_center + Vector((-0.006, -0.008, 1.148)),
        lamp_center + Vector((0.006, 0.008, 1.148)),
        lamp_center + Vector((0.018, -0.008, 1.162)),
        lamp_center + Vector((0.016, 0.0, 1.200)),
        lamp_center + Vector((0.012, 0.0, 1.252)),
    ]
    add_tube_along_points(bm_fil, fil_pts, radius=0.0042, segments=6, cap_ends=True)
    create_mesh_object("Lamp_Filament", bm_fil, mat_filament, smooth=True)

    # =========================================================
    # 8. 接线盒通电指示灯 + 红/蓝双极接线柱
    # =========================================================
    bm_led = bmesh.new()
    add_cylinder(bm_led, jbox_center + Vector((-0.038, 0.058, 0.012)), 0.012, 0.010, 0.012, segments=12, rot_euler=(math.pi / 2.0, 0, 0))
    create_mesh_object("Lamp_IndicatorLed", bm_led, mat_led, smooth=True)

    bm_red = bmesh.new()
    add_cylinder(bm_red, jbox_center + Vector((-0.036, 0.064, -0.022)), 0.009, 0.009, 0.022, segments=10, rot_euler=(math.pi / 2.0, 0, 0))
    create_mesh_object("Lamp_RedTerminal", bm_red, mat_red, smooth=True)

    bm_blue = bmesh.new()
    add_cylinder(bm_blue, jbox_center + Vector((0.036, 0.064, -0.022)), 0.009, 0.009, 0.022, segments=10, rot_euler=(math.pi / 2.0, 0, 0))
    create_mesh_object("Lamp_BlueTerminal", bm_blue, mat_blue, smooth=True)

    # =========================================================
    # 9. 保存 .blend 与导出 Unity 兼容的三角化 .obj
    # =========================================================
    blend_path = os.path.join(OUT_DIR, "industrial_lamp.blend")
    obj_path = os.path.join(OUT_DIR, "industrial_lamp.obj")

    bpy.ops.wm.save_as_mainfile(filepath=blend_path)

    # 导出 OBJ（Unity 左手系：forward='-Z', up='Y'，导出三角面与法线、材质名）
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

    # 统计面数
    total_tris = 0
    for obj in bpy.data.objects:
        if obj.type == 'MESH':
            obj.data.calc_loop_triangles()
            total_tris += len(obj.data.loop_triangles)
    print(f"[IndustrialLamp] Exported {obj_path} (total triangles: {total_tris})")

    # =========================================================
    # 10. 棚拍三点布光 + 灯泡暖光，渲染预览图用于视觉验收
    # =========================================================
    scene = bpy.context.scene
    scene.render.engine = 'CYCLES'
    scene.cycles.device = 'CPU'
    scene.cycles.samples = 32
    scene.render.resolution_x = 800
    scene.render.resolution_y = 900
    scene.render.film_transparent = False

    world = bpy.data.worlds.new("StudioWorld")
    scene.world = world
    world.use_nodes = True
    bg_node = world.node_tree.nodes.get("Background")
    if bg_node:
        bg_node.inputs[0].default_value = (0.04, 0.06, 0.09, 1.0)
        bg_node.inputs[1].default_value = 0.7

    # 模拟木筏甲板地面
    bm_floor = bmesh.new()
    add_box(bm_floor, Vector((0, 0, -0.02)), (4.0, 4.0, 0.04))
    mat_floor = make_material("StudioFloor", (0.26, 0.20, 0.14), metallic=0.0, roughness=0.85)
    create_mesh_object("Studio_Floor", bm_floor, mat_floor, smooth=False)

    # 灯泡内部真实暖黄点光源
    bulb_light_data = bpy.data.lights.new("BulbLight", type='POINT')
    bulb_light_data.energy = 85.0
    bulb_light_data.color = (1.0, 0.80, 0.45)
    bulb_light_data.shadow_soft_size = 0.08
    bulb_light = bpy.data.objects.new("BulbLight", bulb_light_data)
    bulb_light.location = Vector((0.0, 0.205, 1.15))
    bpy.context.collection.objects.link(bulb_light)

    # 主辅轮廓光
    key_data = bpy.data.lights.new("KeyLight", type='AREA')
    key_data.energy = 120.0
    key_data.size = 1.5
    key_data.color = (0.85, 0.92, 1.0)
    key_obj = bpy.data.objects.new("KeyLight", key_data)
    key_obj.location = Vector((1.6, 1.8, 2.0))
    key_obj.rotation_euler = (Vector((0, 0, 0.8)) - key_obj.location).to_track_quat('-Z', 'Y').to_euler()
    bpy.context.collection.objects.link(key_obj)

    rim_data = bpy.data.lights.new("RimLight", type='AREA')
    rim_data.energy = 70.0
    rim_data.size = 1.2
    rim_data.color = (0.45, 0.75, 1.0)
    rim_obj = bpy.data.objects.new("RimLight", rim_data)
    rim_obj.location = Vector((-1.6, -1.2, 1.6))
    rim_obj.rotation_euler = (Vector((0, 0, 0.85)) - rim_obj.location).to_track_quat('-Z', 'Y').to_euler()
    bpy.context.collection.objects.link(rim_obj)

    # 相机 3/4 视角展示整体剪影与细节
    cam_data = bpy.data.cameras.new("StudioCam")
    cam_data.lens = 48.0
    cam_obj = bpy.data.objects.new("StudioCam", cam_data)
    cam_obj.location = Vector((1.35, 1.55, 1.12))
    cam_obj.rotation_euler = (Vector((0.0, 0.04, 0.80)) - cam_obj.location).to_track_quat('-Z', 'Y').to_euler()
    bpy.context.collection.objects.link(cam_obj)
    scene.camera = cam_obj

    preview_path = os.path.join(OUT_DIR, "preview.png")
    scene.render.filepath = preview_path
    bpy.ops.render.render(write_still=True)
    print(f"[IndustrialLamp] Rendered preview to {preview_path}")


if __name__ == "__main__":
    build_lamp()
