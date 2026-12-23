#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
Generate compact 12x12 monochrome CJK pixel bitmap font (`cjk_font_12px.bin`)
for Industrial Raft's 3D Phased Array Radar Terminal MFD screens and keycaps.

Binary format (little-endian):
  Header (12 bytes):
    4 bytes  magic    = b"CJKF"
    uint16   glyph_w  = 12
    uint16   glyph_h  = 12
    uint32   count    = number of glyphs
  Entries (sorted ascending by code_point, 26 bytes each):
    uint16   code_point  (UTF-16 / BMP code point, 0x0080..0xFFFF)
    12 x uint16 row_mask (top row 0 -> bottom row 11; bit (11 - col) is col 0..11)
"""

import os
import struct
import sys
from PIL import Image, ImageDraw, ImageFont

SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
REPO_ROOT = os.path.abspath(os.path.join(SCRIPT_DIR, "..", ".."))

SCAN_FILES = [
    os.path.join(SCRIPT_DIR, "zh_CN.txt"),
    os.path.join(REPO_ROOT, "src", "IndustrialRaft", "Machines", "Radar", "PhasedArrayRadarNode.cs"),
]

OUT_BIN = os.path.join(SCRIPT_DIR, "cjk_font_12px.bin")

GLYPH_W = 12
GLYPH_H = 12

EXTRA_CHARS = (
    "°⚡×→·—…【】（）:：，。！？、★"
    "东南西北米节秒分时高低开关左右上下前后中"
    "一二三四五六七八九十零"
)

# Crisp hand-tuned 12x12 pixel overrides for special symbols where TrueType hinting
# at 12px can look uneven or missing in SimSun.
MANUAL_GLYPHS = {
    "°": [
        "....xxxx....",
        "...xx..xx...",
        "...x....x...",
        "...xx..xx...",
        "....xxxx....",
        "............",
        "............",
        "............",
        "............",
        "............",
        "............",
        "............",
    ],
    "⚡": [
        "......xxxx..",
        ".....xxxx...",
        "....xxxx....",
        "...xxxx.....",
        "..xxxxxxxxx.",
        "..xxxxxxxx..",
        ".....xxxx...",
        "....xxxx....",
        "...xxxx.....",
        "..xxxx......",
        ".xxx........",
        ".xx.........",
    ],
}

FONT_CANDIDATES = [
    (r"C:\Windows\Fonts\simsun.ttc", 0, 12),
    (r"C:\Windows\Fonts\simhei.ttf", 0, 12),
    (r"C:\Windows\Fonts\msyh.ttc", 0, 12),
    (r"C:\Windows\Fonts\seguisym.ttf", 0, 12),
]


def load_fonts():
    fonts = []
    for path, idx, size in FONT_CANDIDATES:
        if os.path.isfile(path):
            try:
                fonts.append((os.path.basename(path), ImageFont.truetype(path, size=size, index=idx)))
            except Exception as ex:
                print(f"[WARN] Failed loading {path}: {ex}")
    if not fonts:
        raise RuntimeError("No usable Windows CJK fonts found in C:\\Windows\\Fonts")
    return fonts


def collect_chars():
    chars = set()
    # 1. Embed complete GB2312 standard (Level 1 + Level 2 Simplified Chinese + full-width symbols, ~7,445 glyphs)
    for b1 in range(0xA1, 0xF8):
        for b2 in range(0xA1, 0xFF):
            try:
                ch = bytes([b1, b2]).decode("gb2312")
            except UnicodeDecodeError:
                continue
            if len(ch) == 1:
                cp = ord(ch)
                if 0x0080 <= cp <= 0xFFFF and not ch.isspace() and cp != 0xFEFF:
                    chars.add(ch)

    # 2. Union with all characters in zh_CN.txt / scanned files & EXTRA_CHARS
    for path in SCAN_FILES:
        if not os.path.isfile(path):
            print(f"[WARN] Scan file not found: {path}")
            continue
        with open(path, "r", encoding="utf-8-sig") as f:
            text = f.read()
        for ch in text:
            cp = ord(ch)
            if 0x0080 <= cp <= 0xFFFF and not ch.isspace() and cp != 0xFEFF:
                chars.add(ch)
    for ch in EXTRA_CHARS:
        cp = ord(ch)
        if 0x0080 <= cp <= 0xFFFF and not ch.isspace():
            chars.add(ch)
    return sorted(chars, key=ord)


def pattern_to_rows(pattern):
    rows = []
    for r in range(GLYPH_H):
        line = pattern[r]
        mask = 0
        for c in range(GLYPH_W):
            if c < len(line) and line[c] != ".":
                mask |= 1 << (GLYPH_W - 1 - c)
        rows.append(mask)
    return rows


def render_glyph_with_font(ch, font, use_1bit=True):
    # Render onto a padded scratch canvas so glyphs with slight offsets never clip
    pad = 4
    canvas_w = 24
    canvas_h = 24
    if use_1bit:
        img = Image.new("1", (canvas_w, canvas_h), 0)
        draw = ImageDraw.Draw(img)
        draw.fontmode = "1"
        draw.text((pad, pad), ch, fill=1, font=font)
        px = img.load()
        on_pts = [(x, y) for y in range(canvas_h) for x in range(canvas_w) if px[x, y] != 0]
    else:
        img = Image.new("L", (canvas_w, canvas_h), 0)
        draw = ImageDraw.Draw(img)
        draw.text((pad, pad), ch, fill=255, font=font)
        px = img.load()
        on_pts = [(x, y) for y in range(canvas_h) for x in range(canvas_w) if px[x, y] >= 112]

    if not on_pts:
        return None

    min_x = min(p[0] for p in on_pts)
    max_x = max(p[0] for p in on_pts)
    min_y = min(p[1] for p in on_pts)
    max_y = max(p[1] for p in on_pts)
    gw = max_x - min_x + 1
    gh = max_y - min_y + 1

    # Prefer natural baseline placement at (pad, pad) when the glyph fits cleanly inside [pad, pad+12)
    if min_x >= pad and max_x < pad + GLYPH_W and min_y >= pad and max_y < pad + GLYPH_H:
        ox = pad
        oy = pad
    elif gw <= GLYPH_W and gh <= GLYPH_H:
        # Fit tightly while centering excess slack
        ox = min_x - (GLYPH_W - gw) // 2
        oy = min_y - (GLYPH_H - gh) // 2
    else:
        # Clamp oversized glyph to top-left of its ink bbox
        ox = min_x
        oy = min_y

    rows = []
    non_zero = 0
    for r in range(GLYPH_H):
        mask = 0
        sy = oy + r
        for c in range(GLYPH_W):
            sx = ox + c
            if 0 <= sx < canvas_w and 0 <= sy < canvas_h:
                val = px[sx, sy]
                if (use_1bit and val != 0) or (not use_1bit and val >= 112):
                    mask |= 1 << (GLYPH_W - 1 - c)
                    non_zero += 1
        rows.append(mask)

    return rows if non_zero > 0 else None


def rasterize_char(ch, fonts):
    if ch in MANUAL_GLYPHS:
        return pattern_to_rows(MANUAL_GLYPHS[ch]), "manual"

    # First pass: 1-bit embedded bitmap rendering (SimSun size 12 produces ultra-sharp Songti bitmaps)
    for fname, font in fonts:
        rows = render_glyph_with_font(ch, font, use_1bit=True)
        if rows is not None:
            return rows, f"{fname}(1bit)"

    # Second pass: antialiased threshold fallback
    for fname, font in fonts:
        rows = render_glyph_with_font(ch, font, use_1bit=False)
        if rows is not None:
            return rows, f"{fname}(AA)"

    return None, None


def preview_glyph(ch, rows):
    print(f"--- '{ch}' (U+{ord(ch):04X}) ---")
    for mask in rows:
        line = "".join("#" if (mask & (1 << (GLYPH_W - 1 - c))) else "." for c in range(GLYPH_W))
        print("  " + line)


def main():
    fonts = load_fonts()
    chars = collect_chars()
    print(f"Loaded {len(fonts)} fonts; collected {len(chars)} unique non-ASCII characters.")

    packed = []
    missing = []
    source_stats = {}

    for ch in chars:
        rows, src = rasterize_char(ch, fonts)
        if rows is None:
            missing.append(ch)
            continue
        packed.append((ord(ch), rows))
        source_stats[src] = source_stats.get(src, 0) + 1

    if missing:
        print(f"[ERROR] Failed to rasterize {len(missing)} characters: {''.join(missing)}")
        sys.exit(1)

    with open(OUT_BIN, "wb") as f:
        f.write(struct.pack("<4sHHI", b"CJKF", GLYPH_W, GLYPH_H, len(packed)))
        for cp, rows in packed:
            f.write(struct.pack("<H", cp))
            for mask in rows:
                f.write(struct.pack("<H", mask))

    size_bytes = os.path.getsize(OUT_BIN)
    print(f"Wrote {OUT_BIN}: {len(packed)} glyphs, {size_bytes} bytes ({size_bytes / 1024.0:.1f} KB)")
    print("Glyph sources:", source_stats)

    # Verify every single character in zh_CN.txt is present in the output binary
    packed_cps = {cp for cp, _ in packed}
    with open(SCAN_FILES[0], "r", encoding="utf-8-sig") as f:
        zh_text = f.read()
    zh_missing = [c for c in set(zh_text) if 0x0080 <= ord(c) <= 0xFFFF and not c.isspace() and ord(c) not in packed_cps]
    if zh_missing:
        print(f"[ERROR] Missing zh_CN.txt chars: {''.join(zh_missing)}")
        sys.exit(1)
    print("Verified: 100% of non-ASCII characters in zh_CN.txt are packed and non-blank.")

    # Print sample ASCII previews
    row_map = {cp: rows for cp, rows in packed}
    for sample in ["电", "源", "雷", "达", "火", "控", "齐", "射", "°", "⚡"]:
        if ord(sample) in row_map:
            preview_glyph(sample, row_map[ord(sample)])


if __name__ == "__main__":
    main()
