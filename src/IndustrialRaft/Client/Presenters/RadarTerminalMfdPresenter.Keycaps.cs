using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Client.Presenters
{
    public sealed partial class RadarTerminalMfdPresenter
    {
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
                    label = LocalizationStore.T("keycap.TermPower");
                    texW = 72; texH = 36;
                    return true;
                case "FreqPreset":
                    label = LocalizationStore.T("keycap.FreqPreset");
                    texW = 80; texH = 36;
                    return true;
                case "TargetPrev":
                    label = LocalizationStore.T("keycap.TargetPrev");
                    texW = 36; texH = 36;
                    return true;
                case "TargetClear":
                    label = LocalizationStore.T("keycap.TargetClear");
                    texW = 64; texH = 36;
                    return true;
                case "TargetNext":
                    label = LocalizationStore.T("keycap.TargetNext");
                    texW = 36; texH = 36;
                    return true;
                case "CannonSelect":
                    label = LocalizationStore.T("keycap.CannonSelect");
                    texW = 72; texH = 36;
                    return true;
                case "FireSingle":
                    label = LocalizationStore.T("keycap.FireSingle");
                    texW = 72; texH = 44;
                    return true;
                case "FireSalvo":
                    label = LocalizationStore.T("keycap.FireSalvo");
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
            PixelCanvasRenderer.FillRect(px, w, h, 0, 0, w, h, innerShadow);
            PixelCanvasRenderer.FillRect(px, w, h, 1, 1, w - 2, h - 2, rimCol);
            PixelCanvasRenderer.FillRect(px, w, h, 3, 3, w - 6, h - 6, bgCol);
            // 上下高光细槽模拟透光聚碳酸酯键帽质感
            PixelCanvasRenderer.FillRect(px, w, h, 4, h - 5, w - 8, 1, new Color32(128, 134, 138, 255));
            PixelCanvasRenderer.FillRect(px, w, h, 4, 4, w - 8, 1, new Color32(56, 60, 64, 255));

            bool singleAscii = label.Length == 1 && !PixelCanvasRenderer.ContainsCjkGlyph(label);
            int scale = singleAscii ? 3 : 2;
            while (scale > 1 && (PixelCanvasRenderer.MeasureTextWidth(label, scale) > w - 8 || PixelCanvasRenderer.MeasureTextHeight(label, scale) > h - 8))
            {
                scale--;
            }

            int textW = PixelCanvasRenderer.MeasureTextWidth(label, scale);
            int textH = PixelCanvasRenderer.MeasureTextHeight(label, scale);
            int tx = (w - textW) / 2;
            int ty = (h - textH) / 2;
            PixelCanvasRenderer.DrawText(px, w, h, tx, ty, label, textCol, scale);

            Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Point;
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.SetPixels32(px);
            tex.Apply(false, true);
            KeycapLegendCache[ctrlId] = tex;
            return tex;
        }

    }
}
