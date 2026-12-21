using System;
using System.Collections.Generic;
using IndustrialRaft.Core;
using UnityEngine;

namespace IndustrialRaft.Utils
{
    public static partial class ProceduralAssetFactory
    {
        private static readonly Dictionary<string, Sprite> ItemIconCache =
            new Dictionary<string, Sprite>(StringComparer.OrdinalIgnoreCase);

        private static Sprite _missingIconFallback;

        /// <summary>
        /// 统一按物品 UniqueName 加载离线导出的 3D 渲染 / SVG 光栅化 PNG 图标（外置 Assets/icons/ 优先，内嵌资源兜底）：
        /// 约定文件名：<c>icon_&lt;UniqueName&gt;.png</c>（兼容 <c>&lt;UniqueName&gt;.png</c>）。
        /// 后续新增任意物品时，只需将模型或 SVG 放入对应目录并运行 <c>.\scripts\export-icons.ps1</c>，
        /// 无需在代码中编写任何手绘像素逻辑。
        /// </summary>
        public static Sprite LoadItemIcon(string uniqueName)
        {
            if (string.IsNullOrEmpty(uniqueName))
            {
                return GetMissingIconFallback();
            }

            Sprite cached;
            if (ItemIconCache.TryGetValue(uniqueName, out cached) && cached != null)
            {
                return cached;
            }

            string[] candidateResources = new string[]
            {
                AssetResourceLoader.ResourcePrefix + "icon_" + uniqueName + ".png",
                AssetResourceLoader.ResourcePrefix + uniqueName + ".png"
            };

            for (int i = 0; i < candidateResources.Length; i++)
            {
                byte[] data = AssetResourceLoader.ReadAllBytes(candidateResources[i]);
                if (data == null || data.Length == 0)
                {
                    continue;
                }

                Texture2D tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                tex.name = "IR_Icon_" + uniqueName;
                tex.wrapMode = TextureWrapMode.Clamp;
                tex.filterMode = FilterMode.Bilinear;
                if (ImageConversion.LoadImage(tex, data, false))
                {
                    tex.Apply(false, true);
                    Sprite sprite = Sprite.Create(
                        tex,
                        new Rect(0f, 0f, tex.width, tex.height),
                        new Vector2(0.5f, 0.5f),
                        100f);
                    sprite.name = "IR_Sprite_" + uniqueName;
                    ItemIconCache[uniqueName] = sprite;
                    return sprite;
                }

                UnityEngine.Object.DestroyImmediate(tex);
            }

            if (IndustrialRaftPlugin.Log != null)
            {
                IndustrialRaftPlugin.Log.LogWarning(string.Format(
                    "[IndustrialRaft] Icon PNG not found for '{0}' (expected 'icon_{0}.png' under Assets/icons/). Run '.\\scripts\\export-icons.ps1' to generate it.",
                    uniqueName));
            }

            Sprite fallback = GetMissingIconFallback();
            ItemIconCache[uniqueName] = fallback;
            return fallback;
        }

        private static Sprite GetMissingIconFallback()
        {
            if (_missingIconFallback != null)
            {
                return _missingIconFallback;
            }

            const int size = 64;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.name = "IR_Icon_MissingFallback";
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;

            Color bg = new Color(0.14f, 0.17f, 0.21f, 0.92f);
            Color stripe = new Color(0.92f, 0.68f, 0.14f, 1f);
            Color dark = new Color(0.10f, 0.11f, 0.13f, 1f);

            Color[] pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    bool border = x < 4 || x >= size - 4 || y < 4 || y >= size - 4;
                    if (border)
                    {
                        pixels[y * size + x] = (((x + y) / 6) % 2 == 0) ? stripe : dark;
                    }
                    else
                    {
                        pixels[y * size + x] = bg;
                    }
                }
            }

            tex.SetPixels(pixels);
            tex.Apply(false, true);
            _missingIconFallback = Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f);
            return _missingIconFallback;
        }
    }
}
