using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace IndustrialRaft.Utils
{
    /// <summary>
    /// 轻量级客户端材质脏写与渲染辅助工具：
    /// 1. 缓存每个运行时材质实例的上次写入颜色与自发光色，状态未变时直接短路，避免每帧重复触发
    ///    EnableKeyword("_EMISSION") / SetColor("_EmissionColor") / mat.color 导致 Unity 材质脏标记与渲染线程开销；
    /// 2. 提供统一的距离剔除与动态生成小部件阴影关闭辅助。
    /// </summary>
    public static class MaterialVisualHelper
    {
        private struct CachedMaterialEntry
        {
            public bool EmissionEnabled;
            public bool HasColorProp;
            public bool HasEmissionProp;
            public Color LastBase;
            public Color LastEmission;
        }

        private const float ColorEpsilon = 0.004f;
        private const int MaxCacheEntries = 4096;

        private static readonly Dictionary<int, CachedMaterialEntry> Cache =
            new Dictionary<int, CachedMaterialEntry>(256);

        public static void ClearCache()
        {
            Cache.Clear();
        }

        public static void SetColorAndEmission(Material mat, Color baseCol, Color emisCol)
        {
            if (mat == null)
            {
                return;
            }

            if (Cache.Count > MaxCacheEntries)
            {
                Cache.Clear();
            }

            int id = mat.GetInstanceID();
            CachedMaterialEntry entry;
            bool exists = Cache.TryGetValue(id, out entry);

            if (exists
                && ColorsClose(entry.LastBase, baseCol)
                && ColorsClose(entry.LastEmission, emisCol))
            {
                return;
            }

            if (!exists)
            {
                entry.HasColorProp = mat.HasProperty("_Color");
                entry.HasEmissionProp = mat.HasProperty("_EmissionColor");
                if (entry.HasEmissionProp)
                {
                    mat.EnableKeyword("_EMISSION");
                    entry.EmissionEnabled = true;
                }
            }

            if (entry.HasColorProp && (!exists || !ColorsClose(entry.LastBase, baseCol)))
            {
                mat.color = baseCol;
            }

            if (entry.HasEmissionProp && (!exists || !ColorsClose(entry.LastEmission, emisCol)))
            {
                if (!entry.EmissionEnabled)
                {
                    mat.EnableKeyword("_EMISSION");
                    entry.EmissionEnabled = true;
                }
                mat.SetColor("_EmissionColor", emisCol);
            }

            entry.LastBase = baseCol;
            entry.LastEmission = emisCol;
            Cache[id] = entry;
        }

        public static void SetColorAndEmission(Material mat, Color baseCol, float emissionScale)
        {
            Color emis = emissionScale > 0.001f ? baseCol * emissionScale : Color.black;
            SetColorAndEmission(mat, baseCol, emis);
        }

        public static void SetShadowCastingOff(Renderer renderer)
        {
            if (renderer != null && renderer.shadowCastingMode != ShadowCastingMode.Off)
            {
                renderer.shadowCastingMode = ShadowCastingMode.Off;
            }
        }

        public static bool IsWithinCameraDistance(Vector3 worldPos, float maxDistSqr)
        {
            Camera cam = Helper.MainCamera;
            if (cam == null)
            {
                return true;
            }
            return (cam.transform.position - worldPos).sqrMagnitude <= maxDistSqr;
        }

        private static bool ColorsClose(Color a, Color b)
        {
            return Mathf.Abs(a.r - b.r) < ColorEpsilon
                && Mathf.Abs(a.g - b.g) < ColorEpsilon
                && Mathf.Abs(a.b - b.b) < ColorEpsilon
                && Mathf.Abs(a.a - b.a) < ColorEpsilon;
        }
    }
}
