using System;
using System.Collections.Generic;
using IndustrialRaft.Core;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Client.Presenters
{
    public sealed partial class RadarTerminalMfdPresenter
    {
        public const string CjkFontResource = "IndustrialRaft.Assets.cjk_font_12px.bin";

        private const int CjkGlyphW = 12;
        private const int CjkGlyphH = 12;

        private static readonly object CjkFontLock = new object();
        private static bool _cjkFontLoadAttempted;
        private static Dictionary<char, byte[]> _cjkGlyphs;

        private static void EnsureCjkFontLoaded()
        {
            if (_cjkFontLoadAttempted)
            {
                return;
            }

            lock (CjkFontLock)
            {
                if (_cjkFontLoadAttempted)
                {
                    return;
                }

                Dictionary<char, byte[]> table = new Dictionary<char, byte[]>();
                try
                {
                    byte[] data = AssetResourceLoader.ReadAllBytes(CjkFontResource);
                    if (data != null && data.Length >= 12
                        && data[0] == (byte)'C' && data[1] == (byte)'J'
                        && data[2] == (byte)'K' && data[3] == (byte)'F')
                    {
                        int gw = data[4] | (data[5] << 8);
                        int gh = data[6] | (data[7] << 8);
                        int count = data[8] | (data[9] << 8) | (data[10] << 16) | (data[11] << 24);
                        int bytesPerRow = (gw + 7) / 8;
                        int glyphBytes = gh * bytesPerRow;
                        int entrySize = 2 + glyphBytes;

                        if (gw == CjkGlyphW && gh == CjkGlyphH && glyphBytes == 24 && count > 0)
                        {
                            int pos = 12;
                            for (int i = 0; i < count && pos + entrySize <= data.Length; i++)
                            {
                                char cp = (char)(data[pos] | (data[pos + 1] << 8));
                                byte[] rows = new byte[24];
                                Buffer.BlockCopy(data, pos + 2, rows, 0, 24);
                                table[cp] = rows;
                                pos += entrySize;
                            }

                            if (IndustrialRaftPlugin.Log != null)
                            {
                                IndustrialRaftPlugin.Log.LogInfo(string.Format(
                                    "[IndustrialRaft] Loaded 12x12 CJK pixel font: {0} glyphs from {1}",
                                    table.Count, CjkFontResource));
                            }
                        }
                    }
                    else if (IndustrialRaftPlugin.Log != null)
                    {
                        IndustrialRaftPlugin.Log.LogWarning(
                            "[IndustrialRaft] CJK pixel font not found or invalid: " + CjkFontResource);
                    }
                }
                catch (Exception ex)
                {
                    if (IndustrialRaftPlugin.Log != null)
                    {
                        IndustrialRaftPlugin.Log.LogWarning(
                            "[IndustrialRaft] Failed to load CJK pixel font: " + ex.Message);
                    }
                }

                _cjkGlyphs = table;
                _cjkFontLoadAttempted = true;
            }
        }

        private static bool ContainsCjkGlyph(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            EnsureCjkFontLoaded();
            if (_cjkGlyphs == null || _cjkGlyphs.Count == 0) return false;
            for (int i = 0; i < text.Length; i++)
            {
                char ch = text[i];
                if (ch > 0x7F && _cjkGlyphs.ContainsKey(ch))
                {
                    return true;
                }
            }
            return false;
        }

        private static void SetPxSafe(Color32[] buf, int w, int h, int x, int y, Color32 col)
        {
            if (x >= 0 && x < w && y >= 0 && y < h) buf[y * w + x] = col;
        }

        private static void FillRect(Color32[] buf, int w, int h, int rx, int ry, int rw, int rh, Color32 col)
        {
            int x0 = Mathf.Max(0, rx);
            int y0 = Mathf.Max(0, ry);
            int x1 = Mathf.Min(w, rx + rw);
            int y1 = Mathf.Min(h, ry + rh);
            for (int y = y0; y < y1; y++)
            {
                int row = y * w;
                for (int x = x0; x < x1; x++) buf[row + x] = col;
            }
        }

        private static void DrawDot(Color32[] buf, int w, int h, int cx, int cy, int r, Color32 col)
        {
            int r2 = r * r;
            for (int dy = -r; dy <= r; dy++)
            {
                for (int dx = -r; dx <= r; dx++)
                {
                    if (dx * dx + dy * dy <= r2) SetPxSafe(buf, w, h, cx + dx, cy + dy, col);
                }
            }
        }

        private static void DrawDiamond(Color32[] buf, int w, int h, int cx, int cy, int r, Color32 col)
        {
            for (int dy = -r; dy <= r; dy++)
            {
                int rem = r - Mathf.Abs(dy);
                SetPxSafe(buf, w, h, cx - rem, cy + dy, col);
                SetPxSafe(buf, w, h, cx + rem, cy + dy, col);
            }
        }

        private static void DrawReticle(Color32[] buf, int w, int h, int cx, int cy, int r, Color32 col)
        {
            for (int d = -r; d <= r; d++)
            {
                if (Mathf.Abs(d) >= 3)
                {
                    SetPxSafe(buf, w, h, cx + d, cy, col);
                    SetPxSafe(buf, w, h, cx, cy + d, col);
                }
                SetPxSafe(buf, w, h, cx + d, cy - r, col);
                SetPxSafe(buf, w, h, cx + d, cy + r, col);
                SetPxSafe(buf, w, h, cx - r, cy + d, col);
                SetPxSafe(buf, w, h, cx + r, cy + d, col);
            }
        }

        private static int MeasureTextWidth(string text, int scale)
        {
            if (string.IsNullOrEmpty(text)) return 0;
            scale = Mathf.Max(1, scale);
            EnsureCjkFontLoaded();

            int width = 0;
            bool lastHadGap = false;
            for (int i = 0; i < text.Length; i++)
            {
                char ch = text[i];
                if (ch == ' ')
                {
                    width += 4 * scale;
                    lastHadGap = false;
                }
                else if (ch > 0x7F && _cjkGlyphs != null && _cjkGlyphs.ContainsKey(ch))
                {
                    width += 13 * scale;
                    lastHadGap = true;
                }
                else
                {
                    width += 6 * scale;
                    lastHadGap = true;
                }
            }
            if (lastHadGap && width >= scale)
            {
                width -= scale;
            }
            return width;
        }

        private static int MeasureTextHeight(string text, int scale)
        {
            scale = Mathf.Max(1, scale);
            return (ContainsCjkGlyph(text) ? CjkGlyphH : 7) * scale;
        }

        private static string TruncateTextToWidth(string text, int maxWidthPx, int scale)
        {
            if (string.IsNullOrEmpty(text) || maxWidthPx <= 0) return string.Empty;
            if (MeasureTextWidth(text, scale) <= maxWidthPx) return text;
            for (int len = text.Length - 1; len >= 1; len--)
            {
                string sub = text.Substring(0, len);
                if (MeasureTextWidth(sub, scale) <= maxWidthPx)
                {
                    return sub;
                }
            }
            return string.Empty;
        }

        // 混合 5x7 ASCII + 12x12 中文字库军用点阵渲染（在 3D 控制台 MFD 显示器上锐利清晰）
        private static void DrawText(Color32[] buf, int w, int h, int x, int y, string text, Color32 col, int scale)
        {
            if (string.IsNullOrEmpty(text)) return;
            scale = Mathf.Max(1, scale);
            EnsureCjkFontLoaded();

            bool hasCjk = ContainsCjkGlyph(text);
            int asciiYOffset = hasCjk ? (2 * scale) : 0;
            int cursor = x;

            for (int i = 0; i < text.Length; i++)
            {
                char ch = text[i];
                if (ch == ' ')
                {
                    cursor += 4 * scale;
                    continue;
                }

                byte[] cjkRows;
                if (ch > 0x7F && _cjkGlyphs != null && _cjkGlyphs.TryGetValue(ch, out cjkRows))
                {
                    for (int r = 0; r < CjkGlyphH; r++)
                    {
                        int rowOffset = r * 2;
                        int mask = cjkRows[rowOffset] | (cjkRows[rowOffset + 1] << 8);
                        if (mask == 0) continue;
                        int py = y + (CjkGlyphH - 1 - r) * scale;
                        for (int c = 0; c < CjkGlyphW; c++)
                        {
                            if ((mask & (1 << (CjkGlyphW - 1 - c))) != 0)
                            {
                                FillRect(buf, w, h, cursor + c * scale, py, scale, scale, col);
                            }
                        }
                    }
                    cursor += 13 * scale;
                }
                else
                {
                    byte[] rows = GetGlyph5x7(char.ToUpperInvariant(ch));
                    if (rows != null)
                    {
                        for (int r = 0; r < 7; r++)
                        {
                            byte bits = rows[r];
                            if (bits == 0) continue;
                            int py = y + asciiYOffset + (6 - r) * scale;
                            for (int c = 0; c < 5; c++)
                            {
                                if ((bits & (1 << (4 - c))) != 0)
                                {
                                    FillRect(buf, w, h, cursor + c * scale, py, scale, scale, col);
                                }
                            }
                        }
                    }
                    cursor += 6 * scale;
                }
            }
        }

        private static void DrawTextCentered(Color32[] buf, int w, int h, int centerX, int y, string text, Color32 col, int scale)
        {
            if (string.IsNullOrEmpty(text)) return;
            int tw = MeasureTextWidth(text, scale);
            DrawText(buf, w, h, centerX - tw / 2, y, text, col, scale);
        }

        private static void DrawTextRight(Color32[] buf, int w, int h, int rightX, int y, string text, Color32 col, int scale)
        {
            if (string.IsNullOrEmpty(text)) return;
            int tw = MeasureTextWidth(text, scale);
            DrawText(buf, w, h, rightX - tw, y, text, col, scale);
        }

        // =========================================================================
        // 3D 控制台实体键帽汉化图例纹理生成（支持自动缩放居中）
        // =========================================================================

        private static bool TryGetDeskKeycapSpec(string ctrlId, out string label, out int texW, out int texH)
        {
            label = null;
            texW = 72;
            texH = 36;
            switch (ctrlId)
            {
                case "TermPower":
                    label = LocalizationStore.Get("keycap.TermPower", "电源");
                    texW = 72; texH = 36;
                    return true;
                case "FreqPreset":
                    label = LocalizationStore.Get("keycap.FreqPreset", "频段");
                    texW = 80; texH = 36;
                    return true;
                case "TargetPrev":
                    label = LocalizationStore.Get("keycap.TargetPrev", "<");
                    texW = 36; texH = 36;
                    return true;
                case "TargetClear":
                    label = LocalizationStore.Get("keycap.TargetClear", "清除");
                    texW = 64; texH = 36;
                    return true;
                case "TargetNext":
                    label = LocalizationStore.Get("keycap.TargetNext", ">");
                    texW = 36; texH = 36;
                    return true;
                case "CannonSelect":
                    label = LocalizationStore.Get("keycap.CannonSelect", "选炮");
                    texW = 72; texH = 36;
                    return true;
                case "FireSingle":
                    label = LocalizationStore.Get("keycap.FireSingle", "单射");
                    texW = 72; texH = 44;
                    return true;
                case "FireSalvo":
                    label = LocalizationStore.Get("keycap.FireSalvo", "齐射");
                    texW = 72; texH = 44;
                    return true;
                default:
                    return false;
            }
        }

        private static Texture2D BuildKeycapLegendTexture(string ctrlId)
        {
            string label;
            int w;
            int h;
            if (!TryGetDeskKeycapSpec(ctrlId, out label, out w, out h))
            {
                return null;
            }

            Texture2D cached;
            if (KeycapLegendCache.TryGetValue(ctrlId, out cached) && cached != null)
            {
                return cached;
            }

            Color32[] px = new Color32[w * h];
            Color32 rimCol = new Color32(190, 196, 200, 255);
            Color32 innerShadow = new Color32(42, 46, 50, 255);
            Color32 bgCol = new Color32(78, 84, 88, 255);
            Color32 textCol = new Color32(255, 255, 255, 255);

            // 深色背光扩散底面 + 细微双层军用键帽内框线
            FillRect(px, w, h, 0, 0, w, h, innerShadow);
            FillRect(px, w, h, 1, 1, w - 2, h - 2, rimCol);
            FillRect(px, w, h, 3, 3, w - 6, h - 6, bgCol);
            // 上下高光细槽模拟透光聚碳酸酯键帽质感
            FillRect(px, w, h, 4, h - 5, w - 8, 1, new Color32(128, 134, 138, 255));
            FillRect(px, w, h, 4, 4, w - 8, 1, new Color32(56, 60, 64, 255));

            bool singleAscii = label.Length == 1 && !ContainsCjkGlyph(label);
            int scale = singleAscii ? 3 : 2;
            while (scale > 1 && (MeasureTextWidth(label, scale) > w - 8 || MeasureTextHeight(label, scale) > h - 8))
            {
                scale--;
            }

            int textW = MeasureTextWidth(label, scale);
            int textH = MeasureTextHeight(label, scale);
            int tx = (w - textW) / 2;
            int ty = (h - textH) / 2;
            DrawText(px, w, h, tx, ty, label, textCol, scale);

            Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Point;
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.SetPixels32(px);
            tex.Apply(false, true);
            KeycapLegendCache[ctrlId] = tex;
            return tex;
        }

        private static byte[] GetGlyph5x7(char ch)
        {
            switch (ch)
            {
                case '0': return new byte[] { 0x0E, 0x11, 0x13, 0x15, 0x19, 0x11, 0x0E };
                case '1': return new byte[] { 0x04, 0x0C, 0x04, 0x04, 0x04, 0x04, 0x0E };
                case '2': return new byte[] { 0x0E, 0x11, 0x01, 0x02, 0x04, 0x08, 0x1F };
                case '3': return new byte[] { 0x1E, 0x01, 0x01, 0x0E, 0x01, 0x01, 0x1E };
                case '4': return new byte[] { 0x02, 0x06, 0x0A, 0x12, 0x1F, 0x02, 0x02 };
                case '5': return new byte[] { 0x1F, 0x10, 0x1E, 0x01, 0x01, 0x11, 0x0E };
                case '6': return new byte[] { 0x06, 0x08, 0x10, 0x1E, 0x11, 0x11, 0x0E };
                case '7': return new byte[] { 0x1F, 0x01, 0x02, 0x04, 0x08, 0x08, 0x08 };
                case '8': return new byte[] { 0x0E, 0x11, 0x11, 0x0E, 0x11, 0x11, 0x0E };
                case '9': return new byte[] { 0x0E, 0x11, 0x11, 0x0F, 0x01, 0x02, 0x0C };
                case 'A': return new byte[] { 0x0E, 0x11, 0x11, 0x1F, 0x11, 0x11, 0x11 };
                case 'B': return new byte[] { 0x1E, 0x11, 0x11, 0x1E, 0x11, 0x11, 0x1E };
                case 'C': return new byte[] { 0x0E, 0x11, 0x10, 0x10, 0x10, 0x11, 0x0E };
                case 'D': return new byte[] { 0x1C, 0x12, 0x11, 0x11, 0x11, 0x12, 0x1C };
                case 'E': return new byte[] { 0x1F, 0x10, 0x10, 0x1E, 0x10, 0x10, 0x1F };
                case 'F': return new byte[] { 0x1F, 0x10, 0x10, 0x1E, 0x10, 0x10, 0x10 };
                case 'G': return new byte[] { 0x0E, 0x11, 0x10, 0x17, 0x11, 0x11, 0x0E };
                case 'H': return new byte[] { 0x11, 0x11, 0x11, 0x1F, 0x11, 0x11, 0x11 };
                case 'I': return new byte[] { 0x0E, 0x04, 0x04, 0x04, 0x04, 0x04, 0x0E };
                case 'J': return new byte[] { 0x07, 0x02, 0x02, 0x02, 0x12, 0x12, 0x0C };
                case 'K': return new byte[] { 0x11, 0x12, 0x14, 0x18, 0x14, 0x12, 0x11 };
                case 'L': return new byte[] { 0x10, 0x10, 0x10, 0x10, 0x10, 0x10, 0x1F };
                case 'M': return new byte[] { 0x11, 0x1B, 0x15, 0x15, 0x11, 0x11, 0x11 };
                case 'N': return new byte[] { 0x11, 0x19, 0x15, 0x13, 0x11, 0x11, 0x11 };
                case 'O': return new byte[] { 0x0E, 0x11, 0x11, 0x11, 0x11, 0x11, 0x0E };
                case 'P': return new byte[] { 0x1E, 0x11, 0x11, 0x1E, 0x10, 0x10, 0x10 };
                case 'Q': return new byte[] { 0x0E, 0x11, 0x11, 0x11, 0x15, 0x12, 0x0D };
                case 'R': return new byte[] { 0x1E, 0x11, 0x11, 0x1E, 0x14, 0x12, 0x11 };
                case 'S': return new byte[] { 0x0F, 0x10, 0x10, 0x0E, 0x01, 0x01, 0x1E };
                case 'T': return new byte[] { 0x1F, 0x04, 0x04, 0x04, 0x04, 0x04, 0x04 };
                case 'U': return new byte[] { 0x11, 0x11, 0x11, 0x11, 0x11, 0x11, 0x0E };
                case 'V': return new byte[] { 0x11, 0x11, 0x11, 0x11, 0x11, 0x0A, 0x04 };
                case 'W': return new byte[] { 0x11, 0x11, 0x11, 0x15, 0x15, 0x1B, 0x11 };
                case 'X': return new byte[] { 0x11, 0x11, 0x0A, 0x04, 0x0A, 0x11, 0x11 };
                case 'Y': return new byte[] { 0x11, 0x11, 0x0A, 0x04, 0x04, 0x04, 0x04 };
                case 'Z': return new byte[] { 0x1F, 0x01, 0x02, 0x04, 0x08, 0x10, 0x1F };
                case '#': return new byte[] { 0x0A, 0x0A, 0x1F, 0x0A, 0x1F, 0x0A, 0x0A };
                case ':': return new byte[] { 0x00, 0x04, 0x04, 0x00, 0x04, 0x04, 0x00 };
                case '/': return new byte[] { 0x01, 0x02, 0x02, 0x04, 0x08, 0x08, 0x10 };
                case '-': return new byte[] { 0x00, 0x00, 0x00, 0x1F, 0x00, 0x00, 0x00 };
                case '!': return new byte[] { 0x04, 0x04, 0x04, 0x04, 0x04, 0x00, 0x04 };
                case '*': return new byte[] { 0x00, 0x15, 0x0E, 0x1F, 0x0E, 0x15, 0x00 };
                case '%': return new byte[] { 0x19, 0x1A, 0x02, 0x04, 0x08, 0x0B, 0x13 };
                case '(': return new byte[] { 0x02, 0x04, 0x08, 0x08, 0x08, 0x04, 0x02 };
                case ')': return new byte[] { 0x08, 0x04, 0x02, 0x02, 0x02, 0x04, 0x08 };
                case '[': return new byte[] { 0x0E, 0x08, 0x08, 0x08, 0x08, 0x08, 0x0E };
                case ']': return new byte[] { 0x0E, 0x02, 0x02, 0x02, 0x02, 0x02, 0x0E };
                case '+': return new byte[] { 0x00, 0x04, 0x04, 0x1F, 0x04, 0x04, 0x00 };
                case '.': return new byte[] { 0x00, 0x00, 0x00, 0x00, 0x00, 0x0C, 0x0C };
                case ',': return new byte[] { 0x00, 0x00, 0x00, 0x00, 0x04, 0x04, 0x08 };
                case '?': return new byte[] { 0x0E, 0x11, 0x02, 0x04, 0x04, 0x00, 0x04 };
                case '=': return new byte[] { 0x00, 0x00, 0x1F, 0x00, 0x1F, 0x00, 0x00 };
                case '_': return new byte[] { 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x1F };
                case '|': return new byte[] { 0x04, 0x04, 0x04, 0x04, 0x04, 0x04, 0x04 };
                case '<': return new byte[] { 0x02, 0x04, 0x08, 0x10, 0x08, 0x04, 0x02 };
                case '>': return new byte[] { 0x08, 0x04, 0x02, 0x01, 0x02, 0x04, 0x08 };
                default: return null;
            }
        }
    }
}
