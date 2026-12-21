"""
Blender batch headless 3D item icon renderer for Industrial Raft.
Invoked by scripts/icons/export_icons.py in a single Blender process:
  blender --background --python render_3d_icons.py -- <jobs_json_path>
"""

import json
import math
import os
import sys
import time
import bpy
from mathutils import Vector, Matrix, Euler


def srgb_to_linear_channel(c):
    c = max(0.0, min(1.0, float(c)))
    if c <= 0.04045:
        return c / 12.92
    return ((c + 0.055) / 1.055) ** 2.4


def srgb_tuple_to_linear(rgb):
    return (
        srgb_to_linear_channel(rgb[0]),
        srgb_to_linear_channel(rgb[1]),
        srgb_to_linear_channel(rgb[2]),
    )


def load_model(source_path):
    ext = os.path.splitext(source_path)[1].lower()
    if ext == ".blend":
        bpy.ops.wm.open_mainfile(filepath=source_path)
    else:
        bpy.ops.wm.read_factory_settings(use_empty=True)
        if ext == ".obj":
            bpy.ops.wm.obj_import(
                filepath=source_path,
                forward_axis="NEGATIVE_Z",
                up_axis="Y",
            )
        elif ext in (".glb", ".gltf"):
            bpy.ops.import_scene.gltf(filepath=source_path)
        elif ext == ".fbx":
            bpy.ops.import_scene.fbx(filepath=source_path)
        else:
            raise RuntimeError(f"Unsupported 3D model extension: {ext}")


def remove_existing_lights_and_cameras():
    to_remove = [o for o in bpy.data.objects if o.type in ("CAMERA", "LIGHT")]
    for o in to_remove:
        bpy.data.objects.remove(o, do_unlink=True)


def filter_target_meshes(collection_name=None, hide_objects=None):
    hide_set = set(hide_objects or [])
    target_meshes = []

    if collection_name:
        target_col = bpy.data.collections.get(collection_name)
        if target_col is None:
            raise RuntimeError(
                f"Collection '{collection_name}' not found. Available: {[c.name for c in bpy.data.collections]}"
            )
        allowed = set(target_col.all_objects)
        for obj in bpy.data.objects:
            if obj.type != "MESH":
                continue
            visible = (obj in allowed) and (obj.name not in hide_set)
            obj.hide_render = not visible
            obj.hide_viewport = not visible
            if visible:
                target_meshes.append(obj)
    else:
        for obj in bpy.data.objects:
            if obj.type != "MESH":
                continue
            visible = (obj.name not in hide_set) and (not obj.hide_render)
            obj.hide_render = not visible
            obj.hide_viewport = not visible
            if visible:
                target_meshes.append(obj)

    return target_meshes


def apply_material_adjustments(target_meshes, srgb_to_linear=False, overrides=None):
    overrides = overrides or {}
    used_mats = set()
    for obj in target_meshes:
        for slot in obj.material_slots:
            if slot.material is not None:
                used_mats.add(slot.material)

    for mat in used_mats:
        if not mat.use_nodes or mat.node_tree is None:
            continue
        bsdf = next((n for n in mat.node_tree.nodes if n.type == "BSDF_PRINCIPLED"), None)
        if bsdf is None:
            continue

        # Convert legacy un-corrected sRGB base colors to proper linear RGB
        if srgb_to_linear:
            bc_input = bsdf.inputs.get("Base Color")
            if bc_input is not None:
                if not bc_input.is_linked:
                    rgba = bc_input.default_value
                    lin = srgb_tuple_to_linear((rgba[0], rgba[1], rgba[2]))
                    bc_input.default_value = (lin[0], lin[1], lin[2], rgba[3])
                else:
                    # For procedural shader graphs (Mix / ColorRamp / RGB) authored with raw sRGB values,
                    # insert a Gamma 2.2 node before Base Color (skip Image Textures which already decode sRGB)
                    link = bc_input.links[0]
                    if link.from_node.type not in ("TEX_IMAGE", "GAMMA"):
                        from_sock = link.from_socket
                        nt = mat.node_tree
                        nt.links.remove(link)
                        gamma_node = nt.nodes.new("ShaderNodeGamma")
                        gamma_node.inputs["Gamma"].default_value = 2.2
                        nt.links.new(from_sock, gamma_node.inputs["Color"])
                        nt.links.new(gamma_node.outputs["Color"], bc_input)

        # Apply explicit material overrides from manifest
        ov = overrides.get(mat.name)
        if ov:
            if "base_color" in ov and "Base Color" in bsdf.inputs and not bsdf.inputs["Base Color"].is_linked:
                lin = srgb_tuple_to_linear(ov["base_color"])
                bsdf.inputs["Base Color"].default_value = (lin[0], lin[1], lin[2], 1.0)
            if "metallic" in ov and "Metallic" in bsdf.inputs:
                bsdf.inputs["Metallic"].default_value = float(ov["metallic"])
            if "roughness" in ov and "Roughness" in bsdf.inputs:
                bsdf.inputs["Roughness"].default_value = float(ov["roughness"])
            if "alpha" in ov and "Alpha" in bsdf.inputs:
                bsdf.inputs["Alpha"].default_value = float(ov["alpha"])
            if "emission" in ov and "Emission Color" in bsdf.inputs:
                lin_e = srgb_tuple_to_linear(ov["emission"])
                bsdf.inputs["Emission Color"].default_value = (lin_e[0], lin_e[1], lin_e[2], 1.0)
            if "emission_strength" in ov and "Emission Strength" in bsdf.inputs:
                bsdf.inputs["Emission Strength"].default_value = float(ov["emission_strength"])


def collect_world_vertices(target_meshes):
    depsgraph = bpy.context.evaluated_depsgraph_get()
    verts = []
    for obj in target_meshes:
        eval_obj = obj.evaluated_get(depsgraph)
        mesh = eval_obj.to_mesh()
        if mesh is None:
            continue
        mw = eval_obj.matrix_world
        # Sample vertices (if huge mesh, step to keep framing instant while preserving exact extremes)
        n = len(mesh.vertices)
        step = max(1, n // 4000)
        for i in range(0, n, step):
            verts.append(mw @ mesh.vertices[i].co)
        eval_obj.to_mesh_clear()

    if not verts:
        for obj in target_meshes:
            for c in obj.bound_box:
                verts.append(obj.matrix_world @ Vector(c))
    return verts


def setup_world_and_render(scene, render_size, engine_name, samples):
    eng = engine_name.lower()
    if eng == "eevee":
        # Blender 4.2..5.x uses BLENDER_EEVEE_NEXT or BLENDER_EEVEE
        available = [e.identifier for e in bpy.types.RenderSettings.bl_rna.properties["engine"].enum_items]
        if "BLENDER_EEVEE_NEXT" in available:
            scene.render.engine = "BLENDER_EEVEE_NEXT"
        elif "BLENDER_EEVEE" in available:
            scene.render.engine = "BLENDER_EEVEE"
        else:
            scene.render.engine = "CYCLES"
    else:
        scene.render.engine = "CYCLES"

    if scene.render.engine == "CYCLES":
        scene.cycles.device = "CPU"
        scene.cycles.samples = int(samples)
        scene.cycles.use_adaptive_sampling = True
        scene.cycles.adaptive_threshold = 0.02
        scene.cycles.use_denoising = True
        scene.cycles.max_bounces = 6
        scene.cycles.diffuse_bounces = 3
        scene.cycles.glossy_bounces = 3
        scene.cycles.transmission_bounces = 4
        scene.cycles.transparent_max_bounces = 6
    elif hasattr(scene, "eevee"):
        if hasattr(scene.eevee, "taa_render_samples"):
            scene.eevee.taa_render_samples = max(16, int(samples))

    scene.render.resolution_x = render_size
    scene.render.resolution_y = render_size
    scene.render.resolution_percentage = 100
    scene.render.film_transparent = True
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGBA"
    scene.render.image_settings.color_depth = "8"
    scene.render.image_settings.compression = 15

    # Clean, punchy color management suitable for game UI icons
    try:
        scene.view_settings.view_transform = "AgX"
        try:
            scene.view_settings.look = "AgX - Medium High Contrast"
        except Exception:
            scene.view_settings.look = "None"
    except Exception:
        scene.view_settings.view_transform = "Standard"
    scene.view_settings.exposure = 0.25
    scene.view_settings.gamma = 1.0

    # Neutral studio ambient world
    world = bpy.data.worlds.new("IconStudioWorld")
    scene.world = world
    world.use_nodes = True
    nt = world.node_tree
    nt.nodes.clear()
    bg = nt.nodes.new("ShaderNodeBackground")
    bg.inputs["Color"].default_value = (0.32, 0.37, 0.44, 1.0)
    bg.inputs["Strength"].default_value = 0.72
    out = nt.nodes.new("ShaderNodeOutputWorld")
    nt.links.new(bg.outputs["Background"], out.inputs["Surface"])


def build_camera_basis(azimuth_deg, elevation_deg, roll_deg=0.0):
    az = math.radians(azimuth_deg)
    el = math.radians(elevation_deg)
    # Direction FROM origin TO camera:
    # azimuth=0, elevation=0 -> (0, -1, 0) looking at front (-Y face)
    cam_dir = Vector((
        math.sin(az) * math.cos(el),
        -math.cos(az) * math.cos(el),
        math.sin(el),
    )).normalized()

    world_up = Vector((0.0, 0.0, 1.0))
    if abs(cam_dir.dot(world_up)) > 0.99:
        world_up = Vector((0.0, 1.0, 0.0))

    # Camera forward is -cam_dir (local -Z), right is +X, up is +Y
    cam_z = cam_dir
    cam_x = world_up.cross(cam_z).normalized()
    cam_y = cam_z.cross(cam_x).normalized()

    if abs(roll_deg) > 1e-4:
        roll_mat = Matrix.Rotation(math.radians(roll_deg), 3, cam_z)
        cam_x = (roll_mat @ cam_x).normalized()
        cam_y = (roll_mat @ cam_y).normalized()

    rot_mat = Matrix((
        (cam_x.x, cam_y.x, cam_z.x),
        (cam_x.y, cam_y.y, cam_z.y),
        (cam_x.z, cam_y.z, cam_z.z),
    ))
    return cam_x, cam_y, cam_z, rot_mat


def setup_camera_and_lights(scene, verts, job):
    azimuth = float(job.get("azimuth", 36.0))
    elevation = float(job.get("elevation", 24.0))
    roll = float(job.get("camera_roll", 0.0))
    padding = float(job.get("padding", 0.06))
    projection = str(job.get("projection", "PERSP")).upper()
    lens = float(job.get("lens", 52.0))
    sensor_width = 36.0

    cam_x, cam_y, cam_z, rot_mat = build_camera_basis(azimuth, elevation, roll)

    # Project all vertices into camera basis to find exact tight framing
    xs = [v.dot(cam_x) for v in verts]
    ys = [v.dot(cam_y) for v in verts]
    zs = [v.dot(cam_z) for v in verts]

    cx = 0.5 * (min(xs) + max(xs))
    cy = 0.5 * (min(ys) + max(ys))
    cz = 0.5 * (min(zs) + max(zs))

    span_x = max(1e-4, max(xs) - min(xs))
    span_y = max(1e-4, max(ys) - min(ys))
    span_z = max(1e-4, max(zs) - min(zs))
    max_span = max(span_x, span_y, span_z)

    center_world = cam_x * cx + cam_y * cy + cam_z * cz

    cam_data = bpy.data.cameras.new("IconCam")
    cam_data.sensor_width = sensor_width
    cam_data.sensor_fit = "AUTO"
    cam_obj = bpy.data.objects.new("IconCam", cam_data)
    scene.collection.objects.link(cam_obj)
    scene.camera = cam_obj

    fill_factor = max(0.2, 1.0 - 2.0 * padding)

    if projection == "ORTHO":
        cam_data.type = "ORTHO"
        cam_data.ortho_scale = max(span_x, span_y) / fill_factor
        dist = max_span * 2.5 + span_z
        cam_pos = center_world + cam_z * dist
    else:
        cam_data.type = "PERSP"
        cam_data.lens = lens
        half_fov_tan = (sensor_width * 0.5) / lens

        # Solve exact minimum camera distance so every projected vertex fits inside [-fill_factor, +fill_factor]
        # In camera coords: u = (v - cam_pos).dot(cam_x), depth = (cam_pos - v).dot(cam_z)
        # We want |u| / (depth * half_fov_tan) <= fill_factor  =>  depth >= |u| / (fill_factor * half_fov_tan)
        # With cam_pos = center_world + cam_z * D:
        #   depth = D + (cz - z_v)  =>  D >= (z_v - cz) + max(|x_v - cx|, |y_v - cy|) / (fill_factor * half_fov_tan)
        req_dist = 0.0
        for xv, yv, zv in zip(xs, ys, zs):
            d_req = (zv - cz) + max(abs(xv - cx), abs(yv - cy)) / (fill_factor * half_fov_tan)
            if d_req > req_dist:
                req_dist = d_req

        # Iterative refinement to recenter perspective projection perfectly (since closer vertices project wider)
        cam_pos = center_world + cam_z * req_dist
        for _ in range(3):
            ndc_x = []
            ndc_y = []
            for xv, yv, zv in zip(xs, ys, zs):
                depth = max(1e-4, (cam_pos - center_world).dot(cam_z) + (cz - zv))
                ndc_x.append((xv - cx) / (depth * half_fov_tan))
                ndc_y.append((yv - cy) / (depth * half_fov_tan))
            mid_nx = 0.5 * (min(ndc_x) + max(ndc_x))
            mid_ny = 0.5 * (min(ndc_y) + max(ndc_y))
            span_n = max(max(ndc_x) - min(ndc_x), max(ndc_y) - min(ndc_y))
            avg_depth = (cam_pos - center_world).dot(cam_z)
            # Shift camera slightly in X/Y to center silhouette and scale distance to match fill_factor
            cx += mid_nx * avg_depth * half_fov_tan * 0.7
            cy += mid_ny * avg_depth * half_fov_tan * 0.7
            center_world = cam_x * cx + cam_y * cy + cam_z * cz
            if span_n > 1e-4:
                scale_ratio = span_n / (2.0 * fill_factor)
                new_depth = max(span_z * 0.65, avg_depth * (0.3 + 0.7 * scale_ratio))
                cam_pos = center_world + cam_z * new_depth
        dist = (cam_pos - center_world).dot(cam_z)

    cam_obj.matrix_world = Matrix.Translation(cam_pos) @ rot_mat.to_4x4()
    cam_data.clip_start = max(0.01, dist * 0.02)
    cam_data.clip_end = max(100.0, dist * 12.0)

    # Studio 3-point lighting rig anchored to camera frame & model scale
    def add_area_light(name, offset_local, energy_scale, color, size_mult=1.1):
        ldata = bpy.data.lights.new(name=name, type="AREA")
        ldata.shape = "RECTANGLE"
        ldata.size = max_span * size_mult
        ldata.size_y = max_span * size_mult * 0.8
        ldata.color = color
        light_dist = offset_local.length * max_span
        # Scale radiant power with distance^2 so lighting stays identical for 0.4m tools and 14m cannons!
        ldata.energy = energy_scale * (light_dist ** 2)
        lobj = bpy.data.objects.new(name, ldata)
        scene.collection.objects.link(lobj)
        world_offset = (
            cam_x * (offset_local.x * max_span)
            + cam_y * (offset_local.y * max_span)
            + cam_z * (offset_local.z * max_span)
        )
        lobj.location = center_world + world_offset
        look_dir = (center_world - lobj.location).normalized()
        lobj.rotation_euler = look_dir.to_track_quat("-Z", "Y").to_euler()
        return lobj

    # Warm-white Key light (upper front-left)
    add_area_light("Studio_Key", Vector((-1.4, 1.5, 1.8)), 42.0, (1.00, 0.96, 0.90), 1.35)
    # Cool-sky Fill light (right-front)
    add_area_light("Studio_Fill", Vector((1.9, 0.5, 1.1)), 19.0, (0.80, 0.90, 1.00), 1.75)
    # Crisp Back Rim light (separates dark metal edges from dark Raft UI slots)
    add_area_light("Studio_Rim", Vector((0.3, 1.8, -1.7)), 38.0, (0.88, 0.95, 1.00), 1.45)
    # Soft under-bounce to prevent crushed blacks on dark chassis
    add_area_light("Studio_Bounce", Vector((0.0, -1.6, 1.0)), 7.5, (0.82, 0.88, 0.95), 2.0)


def run_batch(jobs_path):
    with open(jobs_path, "r", encoding="utf-8") as f:
        payload = json.load(f)

    jobs = payload.get("jobs", [])
    t_total = time.time()

    for idx, job in enumerate(jobs, 1):
        name = job["name"]
        source = job["source"]
        out_path = job["raw_output"]
        render_size = int(job["render_size"])
        engine = job.get("engine", "cycles")
        samples = int(job.get("samples", 32))

        t0 = time.time()
        load_model(source)
        remove_existing_lights_and_cameras()

        target_meshes = filter_target_meshes(
            collection_name=job.get("collection"),
            hide_objects=job.get("hide_objects"),
        )
        if not target_meshes:
            raise RuntimeError(f"No visible mesh objects found for '{name}' in {source}")

        apply_material_adjustments(
            target_meshes,
            srgb_to_linear=bool(job.get("srgb_to_linear_materials", False)),
            overrides=job.get("material_overrides"),
        )

        # Optional object-level rotation override
        model_rot = job.get("model_rotation_deg")
        if model_rot:
            rot_m = Euler([math.radians(a) for a in model_rot], "XYZ").to_matrix().to_4x4()
            for obj in target_meshes:
                obj.matrix_world = rot_m @ obj.matrix_world

        verts = collect_world_vertices(target_meshes)
        scene = bpy.context.scene
        setup_world_and_render(scene, render_size, engine, samples)
        setup_camera_and_lights(scene, verts, job)

        os.makedirs(os.path.dirname(out_path), exist_ok=True)
        scene.render.filepath = out_path
        bpy.ops.render.render(write_still=True)

        dt = time.time() - t0
        print(f"[3D Icon {idx}/{len(jobs)}] {name} -> {os.path.basename(out_path)} ({render_size}px, {dt:.2f}s)", flush=True)

    print(f"[3D Icons] Batch complete ({len(jobs)} items in {time.time() - t_total:.2f}s)", flush=True)


def main():
    argv = sys.argv
    if "--" not in argv:
        raise RuntimeError("Missing '-- <jobs_json_path>' argument")
    args = argv[argv.index("--") + 1:]
    if not args:
        raise RuntimeError("Missing jobs JSON file path")
    run_batch(args[0])


if __name__ == "__main__":
    main()
