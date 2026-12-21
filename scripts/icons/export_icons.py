#!/usr/bin/env python3
"""
Industrial Raft Unified Icon Export Pipeline.

Exports 256x256 transparent RGBA PNG icons for all custom items:
  - 3D models (.blend / .obj / .glb / .fbx) via a single headless Blender batch
  - Hand-drawn SVGs (.svg) via headless Chrome/Edge (or resvg/inkscape fallback)
  - Automatic discovery for newly added items (SVGs in assets/textures/icons/svg/
    or 3D models under assets/models/<snake_name>/ matching PluginInfo.ItemName*)
  - Incremental build cache (skip unchanged items unless --force)
  - Optional visual contact sheet (_preview_contact_sheet.png)
"""

import argparse
import concurrent.futures
import hashlib
import json
import math
import os
import re
import shutil
import subprocess
import sys
import tempfile
import time
from pathlib import Path

from PIL import Image, ImageDraw, ImageFilter


SCRIPT_DIR = Path(__file__).resolve().parent
REPO_ROOT = SCRIPT_DIR.parent.parent
ICONS_DIR = REPO_ROOT / "assets" / "textures" / "icons"
SVG_DIR = ICONS_DIR / "svg"
MANIFEST_PATH = ICONS_DIR / "icons.manifest.json"
CACHE_PATH = ICONS_DIR / ".export_cache.json"
PLUGIN_INFO_PATH = REPO_ROOT / "src" / "IndustrialRaft" / "Core" / "PluginInfo.cs"
MODELS_DIR = REPO_ROOT / "assets" / "models"


def find_blender(explicit_path=None):
    if explicit_path and Path(explicit_path).is_file():
        return str(Path(explicit_path))

    env_path = os.environ.get("BLENDER_PATH") or os.environ.get("BLENDER_EXE")
    if env_path and Path(env_path).is_file():
        return env_path

    which = shutil.which("blender")
    if which:
        return which

    candidates = [
        r"D:\Program Files (x86)\Steam\steamapps\common\Blender\blender.exe",
        r"C:\Program Files (x86)\Steam\steamapps\common\Blender\blender.exe",
        r"D:\SteamLibrary\steamapps\common\Blender\blender.exe",
        r"C:\Program Files\Blender Foundation",
        r"D:\Program Files\Blender Foundation",
    ]
    for c in candidates:
        p = Path(c)
        if p.is_file():
            return str(p)
        if p.is_dir():
            found = sorted(p.rglob("blender.exe"), reverse=True)
            if found:
                return str(found[0])

    return None


def find_svg_renderer(explicit_browser=None):
    if explicit_browser and Path(explicit_browser).is_file():
        return ("browser", str(Path(explicit_browser)))

    for tool in ("resvg", "inkscape"):
        found = shutil.which(tool)
        if found:
            return (tool, found)

    browsers = [
        r"C:\Program Files\Google\Chrome\Application\chrome.exe",
        r"C:\Program Files (x86)\Google\Chrome\Application\chrome.exe",
        r"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe",
        r"C:\Program Files\Microsoft\Edge\Application\msedge.exe",
    ]
    for b in browsers:
        if Path(b).is_file():
            return ("browser", b)

    for cmd in ("chrome", "google-chrome", "msedge", "chromium"):
        found = shutil.which(cmd)
        if found:
            return ("browser", found)

    return (None, None)


def pascal_to_snake(name):
    s = re.sub(r"(.)([A-Z][a-z]+)", r"\1_\2", name)
    s = re.sub(r"([a-z0-9])([A-Z])", r"\1_\2", s)
    return s.lower()


def parse_plugin_info_item_names():
    if not PLUGIN_INFO_PATH.is_file():
        return []
    text = PLUGIN_INFO_PATH.read_text(encoding="utf-8")
    pattern = re.compile(r'public\s+const\s+string\s+ItemName\w+\s*=\s*"([^"]+)"\s*;')
    return pattern.findall(text)


def auto_find_model_for_item(unique_name):
    # Strip IR_Placeable_ / IR_Tool_ / IR_Item_ / IR_
    stripped = re.sub(r"^IR_(?:Placeable|Tool|Item)_", "", unique_name)
    stripped = re.sub(r"^IR_", "", stripped)
    snake = pascal_to_snake(stripped)

    # 1. Exact directory match: assets/models/<snake>/<snake>.blend or .obj
    candidate_dir = MODELS_DIR / snake
    if candidate_dir.is_dir():
        for ext in (".blend", ".glb", ".gltf", ".fbx", ".obj"):
            exact = candidate_dir / f"{snake}{ext}"
            if exact.is_file():
                return exact
        for ext in (".blend", ".glb", ".gltf", ".fbx", ".obj"):
            any_file = sorted(candidate_dir.glob(f"*{ext}"))
            if any_file:
                return any_file[0]

    # 2. Direct file match anywhere under assets/models (excluding common_parts & items)
    for ext in (".blend", ".obj"):
        for p in MODELS_DIR.rglob(f"{snake}{ext}"):
            if "common_parts" in p.parts:
                continue
            return p

    return None


def build_item_registry():
    if not MANIFEST_PATH.is_file():
        raise FileNotFoundError(f"Icon manifest not found: {MANIFEST_PATH}")

    manifest = json.loads(MANIFEST_PATH.read_text(encoding="utf-8"))
    defaults = manifest.get("defaults", {})
    items = {}

    # 1. Manifest entries (highest priority)
    for name, cfg in manifest.get("items", {}).items():
        merged = dict(defaults)
        merged.update(cfg)
        merged["name"] = name
        merged["discovered"] = "manifest"
        items[name] = merged

    # 2. Auto-discover any SVG dropped into assets/textures/icons/svg/<UniqueName>.svg
    if SVG_DIR.is_dir():
        for svg_path in sorted(SVG_DIR.glob("*.svg")):
            item_name = svg_path.stem
            if item_name.startswith("_"):
                continue
            if item_name not in items:
                merged = dict(defaults)
                merged.update({
                    "name": item_name,
                    "mode": "svg",
                    "source": str(svg_path.relative_to(REPO_ROOT)).replace("\\", "/"),
                    "discovered": "auto-svg",
                })
                items[item_name] = merged

    # 3. Auto-discover any new PluginInfo.ItemName* with matching 3D model
    missing_items = []
    for item_name in parse_plugin_info_item_names():
        if item_name in items:
            continue
        model_path = auto_find_model_for_item(item_name)
        if model_path is not None:
            merged = dict(defaults)
            merged.update({
                "name": item_name,
                "mode": "3d",
                "source": str(model_path.relative_to(REPO_ROOT)).replace("\\", "/"),
                "discovered": "auto-3d",
            })
            items[item_name] = merged
        else:
            missing_items.append(item_name)

    return defaults, items, missing_items


def compute_fingerprint(item_cfg, source_abs_path, final_size, engine, samples):
    h = hashlib.sha256()
    # Config parameters
    key_cfg = dict(item_cfg)
    key_cfg["_final_size"] = final_size
    key_cfg["_engine"] = engine
    key_cfg["_samples"] = samples
    h.update(json.dumps(key_cfg, sort_keys=True).encode("utf-8"))

    # Source file stat + companion files (.mtl / baked textures / renderer script)
    related_files = [source_abs_path]
    if source_abs_path.suffix.lower() == ".obj":
        mtl = source_abs_path.with_suffix(".mtl")
        if mtl.is_file():
            related_files.append(mtl)
    if item_cfg.get("mode") == "3d":
        related_files.append(SCRIPT_DIR / "render_3d_icons.py")

    for rf in related_files:
        if rf.is_file():
            st = rf.stat()
            h.update(f"{rf.name}:{st.st_size}:{int(st.st_mtime)}".encode("utf-8"))

    return h.hexdigest()


def postprocess_3d_icon(raw_png_path, out_png_path, target_size, padding=0.06, add_shadow=True):
    """
    Trims transparent margin from supersampled Blender render, centers silhouette cleanly
    inside target_size x target_size with consistent padding, and adds a subtle dark drop
    shadow so icons stay crisp and readable over Raft's inventory slots.
    """
    im = Image.open(raw_png_path).convert("RGBA")
    alpha = im.getchannel("A")
    bbox = alpha.getbbox()
    if bbox is None:
        im.resize((target_size, target_size), Image.Resampling.LANCZOS).save(out_png_path, optimize=True)
        return

    cropped = im.crop(bbox)
    cw, ch = cropped.size
    usable = max(16, int(round(target_size * (1.0 - 2.0 * padding))))
    scale = min(usable / float(cw), usable / float(ch))
    new_w = max(1, int(round(cw * scale)))
    new_h = max(1, int(round(ch * scale)))

    resized = cropped.resize((new_w, new_h), Image.Resampling.LANCZOS)
    ox = (target_size - new_w) // 2
    oy = (target_size - new_h) // 2

    canvas = Image.new("RGBA", (target_size, target_size), (0, 0, 0, 0))

    if add_shadow:
        shadow_alpha = resized.getchannel("A").point(lambda a: int(a * 0.48))
        shadow_layer = Image.new("RGBA", (target_size, target_size), (0, 0, 0, 0))
        shadow_fill = Image.new("RGBA", (new_w, new_h), (4, 9, 16, 255))
        shadow_fill.putalpha(shadow_alpha)
        shadow_offset_y = max(2, int(round(target_size * 0.022)))
        shadow_layer.paste(shadow_fill, (ox, min(target_size - new_h, oy + shadow_offset_y)))
        blur_radius = max(1.5, target_size * 0.018)
        shadow_layer = shadow_layer.filter(ImageFilter.GaussianBlur(radius=blur_radius))
        canvas = Image.alpha_composite(canvas, shadow_layer)

    fg_layer = Image.new("RGBA", (target_size, target_size), (0, 0, 0, 0))
    fg_layer.paste(resized, (ox, oy))
    canvas = Image.alpha_composite(canvas, fg_layer)

    out_png_path.parent.mkdir(parents=True, exist_ok=True)
    canvas.save(out_png_path, "PNG", optimize=True)


def render_single_svg(renderer_kind, renderer_exe, svg_path, out_png_path, target_size):
    out_png_path.parent.mkdir(parents=True, exist_ok=True)

    if renderer_kind == "resvg":
        cmd = [renderer_exe, "-w", str(target_size), "-h", str(target_size), str(svg_path), str(out_png_path)]
        res = subprocess.run(cmd, capture_output=True, text=True)
        if res.returncode != 0:
            raise RuntimeError(f"resvg failed on {svg_path.name}: {res.stderr}")
        return

    if renderer_kind == "inkscape":
        cmd = [renderer_exe, str(svg_path), "--export-type=png", f"--export-filename={out_png_path}",
               f"--export-width={target_size}", f"--export-height={target_size}"]
        res = subprocess.run(cmd, capture_output=True, text=True)
        if res.returncode != 0:
            raise RuntimeError(f"inkscape failed on {svg_path.name}: {res.stderr}")
        return

    # Headless Chrome/Edge with transparent background
    # Render at 2x if target_size <= 256 for ultra-clean antialiasing, then LANCZOS downsample
    render_scale = 2 if target_size <= 256 else 1
    render_px = target_size * render_scale
    file_url = svg_path.resolve().as_uri()

    with tempfile.TemporaryDirectory(prefix="ir_svg_") as tmp_dir:
        tmp_png = Path(tmp_dir) / "out.png"
        # Wrap SVG in a zero-margin HTML page so SVG always scales to exact render_px
        wrapper_html = Path(tmp_dir) / "wrap.html"
        wrapper_html.write_text(
            f'<!DOCTYPE html><html><head><style>'
            f'html,body{{margin:0;padding:0;width:{render_px}px;height:{render_px}px;overflow:hidden;background:transparent;}}'
            f'img{{display:block;width:{render_px}px;height:{render_px}px;}}'
            f'</style></head><body><img src="{file_url}"/></body></html>',
            encoding="utf-8",
        )
        profile_dir = Path(tmp_dir) / "profile"
        cmd = [
            renderer_exe,
            "--headless",
            "--disable-gpu",
            "--no-first-run",
            "--no-default-browser-check",
            "--disable-extensions",
            "--hide-scrollbars",
            "--default-background-color=00000000",
            "--force-device-scale-factor=1",
            f"--user-data-dir={profile_dir}",
            f"--window-size={render_px},{render_px}",
            f"--screenshot={tmp_png}",
            wrapper_html.as_uri(),
        ]
        res = subprocess.run(cmd, capture_output=True, text=True)
        if not tmp_png.is_file():
            raise RuntimeError(
                f"Browser SVG screenshot failed for {svg_path.name} (code {res.returncode}): {res.stderr.strip()}"
            )

        im = Image.open(tmp_png).convert("RGBA")
        if im.size != (target_size, target_size):
            im = im.resize((target_size, target_size), Image.Resampling.LANCZOS)
        im.save(out_png_path, "PNG", optimize=True)


def generate_contact_sheet(all_items, out_path, thumb_size=144):
    names = list(all_items.keys())
    if not names:
        return
    cols = 7
    rows = int(math.ceil(len(names) / float(cols)))
    cell_w = thumb_size + 28
    cell_h = thumb_size + 46
    margin = 20

    sheet_w = margin * 2 + cols * cell_w
    sheet_h = margin * 2 + rows * cell_h
    sheet = Image.new("RGBA", (sheet_w, sheet_h), (24, 30, 38, 255))
    draw = ImageDraw.Draw(sheet)

    for idx, name in enumerate(names):
        r = idx // cols
        c = idx % cols
        x0 = margin + c * cell_w
        y0 = margin + r * cell_h

        # Raft-like dark inventory slot card
        slot_box = [x0 + 6, y0 + 6, x0 + cell_w - 6, y0 + thumb_size + 18]
        draw.rounded_rectangle(slot_box, radius=10, fill=(38, 47, 58, 255), outline=(66, 82, 98, 255), width=2)

        icon_path = ICONS_DIR / f"icon_{name}.png"
        if icon_path.is_file():
            im = Image.open(icon_path).convert("RGBA")
            im = im.resize((thumb_size, thumb_size), Image.Resampling.LANCZOS)
            sheet.alpha_composite(im, (x0 + 14, y0 + 12))

        mode_tag = all_items[name].get("mode", "?").upper()
        short_name = re.sub(r"^IR_(?:Placeable|Tool|Item)_", "", name)
        short_name = re.sub(r"^IR_", "", short_name)
        label = f"[{mode_tag}] {short_name}"
        if len(label) > 22:
            label = label[:21] + "…"
        draw.text((x0 + 8, y0 + thumb_size + 24), label, fill=(216, 228, 240, 255))

    sheet.save(out_path, "PNG", optimize=True)
    print(f"[Icons] Contact sheet written -> {out_path}")


def main():
    parser = argparse.ArgumentParser(description="Export all Industrial Raft 3D & SVG item icons to PNG.")
    parser.add_argument("--item", action="append", default=[], help="Filter item(s) by substring (repeatable)")
    parser.add_argument("--only-3d", action="store_true", help="Only export 3D model icons")
    parser.add_argument("--only-svg", action="store_true", help="Only export SVG icons")
    parser.add_argument("--force", action="store_true", help="Ignore cache and re-export all selected icons")
    parser.add_argument("--size", type=int, default=None, help="Output PNG square resolution (default from manifest: 256)")
    parser.add_argument("--engine", choices=["cycles", "eevee"], default=None, help="Blender render engine")
    parser.add_argument("--samples", type=int, default=None, help="Blender render samples")
    parser.add_argument("--blender", default=None, help="Explicit path to blender.exe")
    parser.add_argument("--browser", default=None, help="Explicit path to chrome.exe or msedge.exe")
    parser.add_argument("--contact-sheet", action="store_true", help="Generate _preview_contact_sheet.png")
    args = parser.parse_args()

    t_start = time.time()
    defaults, all_items, missing_items = build_item_registry()

    if missing_items:
        print(f"[Icons] WARNING: {len(missing_items)} PluginInfo item(s) have no manifest entry, SVG, or matching 3D model:")
        for m in missing_items:
            print(f"        - {m} (add SVG at assets/textures/icons/svg/{m}.svg or entry in icons.manifest.json)")

    final_size = args.size or int(defaults.get("size", 256))
    engine = args.engine or str(defaults.get("engine", "cycles"))
    samples = args.samples or int(defaults.get("samples", 32))

    # Filter selected items
    selected = []
    for name, cfg in all_items.items():
        mode = cfg.get("mode", "3d").lower()
        if args.only_3d and mode != "3d":
            continue
        if args.only_svg and mode != "svg":
            continue
        if args.item:
            if not any(f.lower() in name.lower() for f in args.item):
                continue
        selected.append((name, cfg))

    if not selected:
        print("[Icons] No matching items to export.")
        return 0

    # Load incremental cache
    cache = {}
    if CACHE_PATH.is_file() and not args.force:
        try:
            cache = json.loads(CACHE_PATH.read_text(encoding="utf-8"))
        except Exception:
            cache = {}

    ICONS_DIR.mkdir(parents=True, exist_ok=True)
    jobs_3d = []
    jobs_svg = []
    skipped = 0

    for name, cfg in selected:
        src_abs = (REPO_ROOT / cfg["source"]).resolve()
        if not src_abs.is_file():
            raise FileNotFoundError(f"Source asset missing for '{name}': {src_abs}")

        out_png = ICONS_DIR / f"icon_{name}.png"
        fp = compute_fingerprint(cfg, src_abs, final_size, engine, samples)

        if not args.force and out_png.is_file() and cache.get(name) == fp:
            skipped += 1
            continue

        entry = {
            "name": name,
            "cfg": cfg,
            "source": str(src_abs),
            "output": out_png,
            "fingerprint": fp,
        }
        if cfg.get("mode", "3d").lower() == "svg":
            jobs_svg.append(entry)
        else:
            jobs_3d.append(entry)

    print(
        f"[Icons] Plan: {len(jobs_3d)} 3D render(s), {len(jobs_svg)} SVG raster(s), "
        f"{skipped} up-to-date (total registered: {len(all_items)}, size={final_size}px)"
    )

    # 1. Batch render all 3D models in ONE Blender process
    if jobs_3d:
        blender_exe = find_blender(args.blender)
        if not blender_exe:
            raise RuntimeError(
                "Blender not found! Install Blender or pass --blender <path_to_blender.exe> / set BLENDER_PATH."
            )
        print(f"[Icons] Using Blender: {blender_exe} (engine={engine}, samples={samples})")

        with tempfile.TemporaryDirectory(prefix="ir_icons_3d_") as tmp_dir:
            blender_payload = {"jobs": []}
            for item in jobs_3d:
                cfg = item["cfg"]
                ss = int(cfg.get("supersample", defaults.get("supersample", 2)))
                render_px = final_size * max(1, ss)
                raw_out = str(Path(tmp_dir) / f"{item['name']}_raw.png")
                item["raw_output"] = raw_out

                job_dict = dict(cfg)
                job_dict["name"] = item["name"]
                job_dict["source"] = item["source"]
                job_dict["raw_output"] = raw_out
                job_dict["render_size"] = render_px
                job_dict["engine"] = engine
                job_dict["samples"] = samples
                blender_payload["jobs"].append(job_dict)

            jobs_json = Path(tmp_dir) / "jobs.json"
            jobs_json.write_text(json.dumps(blender_payload, indent=2), encoding="utf-8")

            cmd = [
                blender_exe,
                "--background",
                "--factory-startup",
                "--python",
                str(SCRIPT_DIR / "render_3d_icons.py"),
                "--",
                str(jobs_json),
            ]
            proc = subprocess.Popen(cmd, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True, encoding="utf-8", errors="replace")
            for line in proc.stdout:
                if line.startswith("[3D ") or "Error" in line or "Traceback" in line:
                    print(line, end="")
            rc = proc.wait()
            if rc != 0:
                raise RuntimeError(f"Blender batch render failed with exit code {rc}")

            # Post-process (alpha-tight recentering + subtle drop shadow + LANCZOS downsample)
            for item in jobs_3d:
                cfg = item["cfg"]
                postprocess_3d_icon(
                    raw_png_path=item["raw_output"],
                    out_png_path=item["output"],
                    target_size=final_size,
                    padding=float(cfg.get("padding", defaults.get("padding", 0.06))),
                    add_shadow=bool(cfg.get("drop_shadow", defaults.get("drop_shadow", True))),
                )
                cache[item["name"]] = item["fingerprint"]

    # 2. Render all SVGs in parallel
    if jobs_svg:
        r_kind, r_exe = find_svg_renderer(args.browser)
        if not r_exe:
            raise RuntimeError(
                "No SVG renderer found! Need Google Chrome, Microsoft Edge, resvg, or Inkscape."
            )
        print(f"[Icons] Using SVG renderer ({r_kind}): {r_exe}")

        def _do_svg(item):
            t0 = time.time()
            render_single_svg(r_kind, r_exe, Path(item["source"]), item["output"], final_size)
            return item["name"], item["output"].name, time.time() - t0, item["fingerprint"]

        max_workers = min(4, len(jobs_svg))
        with concurrent.futures.ThreadPoolExecutor(max_workers=max_workers) as pool:
            futs = [pool.submit(_do_svg, it) for it in jobs_svg]
            for idx, fut in enumerate(concurrent.futures.as_completed(futs), 1):
                name, out_name, dt, fp = fut.result()
                cache[name] = fp
                print(f"[SVG Icon {idx}/{len(jobs_svg)}] {name} -> {out_name} ({final_size}px, {dt:.2f}s)")

    # Save cache
    CACHE_PATH.write_text(json.dumps(cache, indent=2, sort_keys=True), encoding="utf-8")

    # Optional preview contact sheet
    if args.contact_sheet:
        generate_contact_sheet(all_items, ICONS_DIR / "_preview_contact_sheet.png")

    print(f"[Icons] Done in {time.time() - t_start:.2f}s -> {ICONS_DIR}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
