using UnityEngine;
using IndustrialRaft.Core;

namespace IndustrialRaft.Utils
{
    public static partial class ProceduralAssetFactory
    {
        private static Shader _cachedLitShader;
        private static Shader _cachedWeatheredLitShader;
        private static bool _weatheredShaderLoadAttempted;
        private static AssetBundle _shaderAssetBundle;

        /// <summary>
        /// 获取支持 UV1 烘焙 AO 叠加（_DETAIL_MULX2 + _DetailAlbedoMap）的工业建筑专用 PBR Shader。
        /// Raft 原版编译的 Standard Shader 裁剪掉了全部 _DETAIL_MULX2 变体，导致 Blender 烘焙的 *_ao.png 接触阴影失效；
        /// 优先从外置/内嵌 AssetBundle 加载 IndustrialRaft/StandardUV1AO，缺失时自动回退到标准 Lit Shader。
        /// </summary>
        public static Shader GetWeatheredLitShader()
        {
            if (_cachedWeatheredLitShader != null)
            {
                return _cachedWeatheredLitShader;
            }

            if (!_weatheredShaderLoadAttempted)
            {
                _weatheredShaderLoadAttempted = true;
                try
                {
                    byte[] bundleBytes = AssetResourceLoader.ReadAllBytes("IndustrialRaft.Assets.industrialraft_shaders.bundle");
                    if (bundleBytes != null && bundleBytes.Length > 0)
                    {
                        _shaderAssetBundle = AssetBundle.LoadFromMemory(bundleBytes);
                        if (_shaderAssetBundle != null)
                        {
                            Shader custom = _shaderAssetBundle.LoadAsset<Shader>("Assets/Shaders/IndustrialRaftStandardUV1AO.shader");
                            if (custom == null)
                            {
                                custom = _shaderAssetBundle.LoadAsset<Shader>("IndustrialRaftStandardUV1AO");
                            }
                            if (custom != null && custom.isSupported)
                            {
                                _cachedWeatheredLitShader = custom;
                                ModLog.Info("[IndustrialRaft] Loaded custom PBR shader '" + custom.name + "' (UV1 Baked AO + Normal + Deferred/Forward enabled).");
                                return _cachedWeatheredLitShader;
                            }
                            ModLog.Warning("[IndustrialRaft] Custom shader asset missing or unsupported in industrialraft_shaders.bundle; falling back to Standard.");
                        }
                    }
                    else
                    {
                        ModLog.Warning("[IndustrialRaft] industrialraft_shaders.bundle not found; falling back to Standard.");
                    }
                }
                catch (System.Exception ex)
                {
                    ModLog.Warning("[IndustrialRaft] Failed to load industrialraft_shaders.bundle: " + ex.Message);
                }
            }

            return GetLitShader();
        }

        public static Shader GetLitShader()
        {
            if (_cachedLitShader != null)
            {
                return _cachedLitShader;
            }

            string[] candidates = new string[]
            {
                "Standard",
                "Universal Render Pipeline/Lit",
                "Legacy Shaders/Diffuse",
                "Sprites/Default"
            };

            for (int i = 0; i < candidates.Length; i++)
            {
                Shader s = Shader.Find(candidates[i]);
                if (s != null)
                {
                    _cachedLitShader = s;
                    return _cachedLitShader;
                }
            }

            // 兜底：从 Unity 内置临时球体提取默认材质的 Shader
            GameObject temp = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Renderer r = temp.GetComponent<Renderer>();
            if (r != null && r.sharedMaterial != null)
            {
                _cachedLitShader = r.sharedMaterial.shader;
            }
            Object.DestroyImmediate(temp);
            return _cachedLitShader;
        }

        public static Material CreateSolidMaterial(string name, Color color, float metallic, float smoothness, Color emission)
        {
            Shader shader = GetLitShader();
            Material mat = new Material(shader);
            mat.name = name;
            mat.color = color;

            if (mat.HasProperty("_Metallic"))
            {
                mat.SetFloat("_Metallic", metallic);
            }
            if (mat.HasProperty("_Glossiness"))
            {
                mat.SetFloat("_Glossiness", smoothness);
            }
            if (emission.maxColorComponent > 0.01f && mat.HasProperty("_EmissionColor"))
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", emission);
            }
            return mat;
        }

        public static Material CreateTransparentMaterial(string name, Color color, float smoothness, Color emission)
        {
            Material mat = CreateSolidMaterial(name, color, 0.05f, smoothness, emission);
            if (mat.HasProperty("_Mode"))
            {
                mat.SetFloat("_Mode", 3f); // Standard Transparent
            }
            if (mat.HasProperty("_SrcBlend"))
            {
                mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            }
            if (mat.HasProperty("_DstBlend"))
            {
                mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            }
            if (mat.HasProperty("_ZWrite"))
            {
                mat.SetInt("_ZWrite", 0);
            }
            mat.DisableKeyword("_ALPHATEST_ON");
            mat.EnableKeyword("_ALPHABLEND_ON");
            mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            mat.renderQueue = 3000;
            return mat;
        }

        public enum WeatheringStyle
        {
            WeatheredMetal = 0,
            RefractoryBrick = 1,
            WeatheredWood = 2,
            HazardStripes = 3,
            DarkConsole = 4,
            ChemicalTank = 5,
            OxidizedCopper = 6,
            WeatheredCeramic = 7
        }

        private static readonly System.Collections.Generic.Dictionary<string, Material> WeatheredMaterialCache =
            new System.Collections.Generic.Dictionary<string, Material>(System.StringComparer.OrdinalIgnoreCase);

        private const uint WeatheredCacheMagic = 0x54414D52u; // "RMAT"
        private const int WeatheredCacheVersion = 6;
        private const string WeatheredCacheStampFileName = "weathered_cache.stamp";
        private const string WeatheredCacheStampValue = "weathered_mat_v6_brushed_steel512";

        private static readonly object WeatheredCacheStampLock = new object();
        private static bool _weatheredCacheStampChecked;

        private static void EnsureWeatheredCacheFresh(string cacheDir)
        {
            if (_weatheredCacheStampChecked || string.IsNullOrEmpty(cacheDir))
            {
                return;
            }

            lock (WeatheredCacheStampLock)
            {
                if (_weatheredCacheStampChecked)
                {
                    return;
                }
                _weatheredCacheStampChecked = true;

                try
                {
                    string stampPath = System.IO.Path.Combine(cacheDir, WeatheredCacheStampFileName);
                    string existing = null;
                    if (System.IO.File.Exists(stampPath))
                    {
                        existing = System.IO.File.ReadAllText(stampPath).Trim();
                    }

                    if (!string.Equals(existing, WeatheredCacheStampValue, System.StringComparison.Ordinal))
                    {
                        int removed = 0;
                        if (System.IO.Directory.Exists(cacheDir))
                        {
                            string[] staleFiles = System.IO.Directory.GetFiles(cacheDir, "mat_*.irmat*");
                            for (int i = 0; i < staleFiles.Length; i++)
                            {
                                try
                                {
                                    System.IO.File.Delete(staleFiles[i]);
                                    removed++;
                                }
                                catch
                                {
                                }
                            }
                        }

                        System.IO.File.WriteAllText(stampPath, WeatheredCacheStampValue);
                        ModLog.Info("[IndustrialRaft] Weathered material cache stamp updated ('"
                            + (existing ?? "<missing>") + "' -> '" + WeatheredCacheStampValue
                            + "'), purged " + removed + " stale .irmat file(s).");
                    }
                }
                catch (System.Exception ex)
                {
                    ModLog.Warning("[IndustrialRaft] Failed to verify weathered cache stamp: " + ex.Message);
                }
            }
        }

        private static float GetWeatheredNormalStrength(WeatheringStyle style)
        {
            switch (style)
            {
                case WeatheringStyle.WeatheredMetal:
                    return 6.8f;
                case WeatheringStyle.ChemicalTank:
                    return 6.2f;
                case WeatheringStyle.HazardStripes:
                    return 6.0f;
                case WeatheringStyle.OxidizedCopper:
                    return 6.5f;
                case WeatheringStyle.DarkConsole:
                    return 5.0f;
                case WeatheringStyle.WeatheredCeramic:
                    return 2.6f;
                case WeatheringStyle.RefractoryBrick:
                    return 3.4f;
                case WeatheringStyle.WeatheredWood:
                    return 3.0f;
                default:
                    return 5.5f;
            }
        }

        private static float ComputeEffectiveBumpScale(WeatheringStyle style, float requestedBumpScale)
        {
            if (requestedBumpScale <= 0.001f)
            {
                return 0f;
            }

            switch (style)
            {
                case WeatheringStyle.RefractoryBrick:
                case WeatheringStyle.WeatheredWood:
                    return Mathf.Clamp(requestedBumpScale, 0.75f, 1.20f);
                case WeatheringStyle.WeatheredCeramic:
                    return Mathf.Clamp(0.28f + requestedBumpScale * 0.75f, 0.30f, 0.60f);
                default:
                    // 目标区间 0.55~0.90（已关闭 RaftAAA 二次放大），配合高频细拉丝法线呈现近景清晰的钢板微纹理
                    return Mathf.Clamp(0.45f + requestedBumpScale * 1.00f, 0.55f, 0.95f);
            }
        }

        public static long WeatheredMaterialTotalMs;
        public static int WeatheredMaterialCacheHits;
        public static int WeatheredMaterialCacheMisses;
        public static long AoLutTotalMs;
        public static int AoLutCount;

        public static void ResetStartupProfilingStats()
        {
            WeatheredMaterialTotalMs = 0;
            WeatheredMaterialCacheHits = 0;
            WeatheredMaterialCacheMisses = 0;
            AoLutTotalMs = 0;
            AoLutCount = 0;
        }

        private static byte FloatToByte(float v)
        {
            if (v <= 0f) return 0;
            if (v >= 1f) return 255;
            return (byte)(v * 255f + 0.5f);
        }

        private static ulong HashFloat(ulong hash, float value)
        {
            byte[] bytes = System.BitConverter.GetBytes(value);
            for (int i = 0; i < bytes.Length; i++)
            {
                hash ^= bytes[i];
                hash *= 1099511628211UL;
            }
            return hash;
        }

        private static ulong HashInt(ulong hash, int value)
        {
            hash ^= (uint)value & 0xFFu; hash *= 1099511628211UL;
            hash ^= ((uint)value >> 8) & 0xFFu; hash *= 1099511628211UL;
            hash ^= ((uint)value >> 16) & 0xFFu; hash *= 1099511628211UL;
            hash ^= ((uint)value >> 24) & 0xFFu; hash *= 1099511628211UL;
            return hash;
        }

        private static ulong ComputeWeatheredMaterialHash(
            int size, WeatheringStyle style, int seed, Color baseColor, float metallic, float smoothness)
        {
            ulong h = 14695981039346656037UL;
            h = HashInt(h, WeatheredCacheVersion);
            h = HashInt(h, size);
            h = HashInt(h, (int)style);
            h = HashInt(h, seed);
            h = HashFloat(h, baseColor.r);
            h = HashFloat(h, baseColor.g);
            h = HashFloat(h, baseColor.b);
            h = HashFloat(h, baseColor.a);
            h = HashFloat(h, metallic);
            h = HashFloat(h, smoothness);
            return h;
        }

        private static bool TryLoadWeatheredMaterialCache(
            string cachePath,
            int size,
            WeatheringStyle style,
            int seed,
            Color baseColor,
            float metallic,
            float smoothness,
            out Color32[] albedoPixels,
            out Color32[] metGlossPixels,
            out Color32[] occPixels,
            out Color32[] normalPixels)
        {
            albedoPixels = null;
            metGlossPixels = null;
            occPixels = null;
            normalPixels = null;

            if (string.IsNullOrEmpty(cachePath) || !System.IO.File.Exists(cachePath))
            {
                return false;
            }

            try
            {
                int total = size * size;
                int expectedPayloadBytes = total * 9;
                const int headerBytes = 44;

                byte[] raw = System.IO.File.ReadAllBytes(cachePath);
                if (raw == null || raw.Length != headerBytes + expectedPayloadBytes)
                {
                    return false;
                }

                using (System.IO.MemoryStream ms = new System.IO.MemoryStream(raw, 0, headerBytes, false))
                using (System.IO.BinaryReader br = new System.IO.BinaryReader(ms))
                {
                    if (br.ReadUInt32() != WeatheredCacheMagic) return false;
                    if (br.ReadInt32() != WeatheredCacheVersion) return false;
                    if (br.ReadInt32() != size) return false;
                    if (br.ReadInt32() != (int)style) return false;
                    if (br.ReadInt32() != seed) return false;
                    if (br.ReadSingle() != baseColor.r) return false;
                    if (br.ReadSingle() != baseColor.g) return false;
                    if (br.ReadSingle() != baseColor.b) return false;
                    if (br.ReadSingle() != baseColor.a) return false;
                    if (br.ReadSingle() != metallic) return false;
                    if (br.ReadSingle() != smoothness) return false;
                }

                albedoPixels = new Color32[total];
                metGlossPixels = new Color32[total];
                occPixels = new Color32[total];
                normalPixels = new Color32[total];

                int p = headerBytes;
                for (int i = 0; i < total; i++)
                {
                    albedoPixels[i] = new Color32(raw[p], raw[p + 1], raw[p + 2], 255);
                    byte mc = raw[p + 3];
                    byte sc = raw[p + 4];
                    metGlossPixels[i] = new Color32(mc, mc, mc, sc);
                    byte aoc = raw[p + 5];
                    occPixels[i] = new Color32(aoc, aoc, aoc, 255);
                    normalPixels[i] = new Color32(raw[p + 6], raw[p + 7], raw[p + 8], 255);
                    p += 9;
                }

                return true;
            }
            catch
            {
                albedoPixels = null;
                metGlossPixels = null;
                occPixels = null;
                normalPixels = null;
                return false;
            }
        }

        private static void SaveWeatheredMaterialCache(
            string cachePath,
            int size,
            WeatheringStyle style,
            int seed,
            Color baseColor,
            float metallic,
            float smoothness,
            Color32[] albedoPixels,
            Color32[] metGlossPixels,
            Color32[] occPixels,
            Color32[] normalPixels)
        {
            if (string.IsNullOrEmpty(cachePath))
            {
                return;
            }

            try
            {
                int total = size * size;
                const int headerBytes = 44;
                byte[] buffer = new byte[headerBytes + total * 9];

                using (System.IO.MemoryStream ms = new System.IO.MemoryStream(buffer, 0, headerBytes, true))
                using (System.IO.BinaryWriter bw = new System.IO.BinaryWriter(ms))
                {
                    bw.Write(WeatheredCacheMagic);
                    bw.Write(WeatheredCacheVersion);
                    bw.Write(size);
                    bw.Write((int)style);
                    bw.Write(seed);
                    bw.Write(baseColor.r);
                    bw.Write(baseColor.g);
                    bw.Write(baseColor.b);
                    bw.Write(baseColor.a);
                    bw.Write(metallic);
                    bw.Write(smoothness);
                }

                int p = headerBytes;
                for (int i = 0; i < total; i++)
                {
                    Color32 alb = albedoPixels[i];
                    Color32 mg = metGlossPixels[i];
                    Color32 occ = occPixels[i];
                    Color32 nrm = normalPixels[i];
                    buffer[p] = alb.r;
                    buffer[p + 1] = alb.g;
                    buffer[p + 2] = alb.b;
                    buffer[p + 3] = mg.r;
                    buffer[p + 4] = mg.a;
                    buffer[p + 5] = occ.r;
                    buffer[p + 6] = nrm.r;
                    buffer[p + 7] = nrm.g;
                    buffer[p + 8] = nrm.b;
                    p += 9;
                }

                string tmpPath = cachePath + ".tmp";
                System.IO.File.WriteAllBytes(tmpPath, buffer);
                if (System.IO.File.Exists(cachePath))
                {
                    System.IO.File.Delete(cachePath);
                }
                System.IO.File.Move(tmpPath, cachePath);
            }
            catch
            {
                // 缓存写入失败不影响正常运行
            }
        }

        /// <summary>
        /// 创建带 Raft 风格做旧反照率贴图 + 切线空间法线贴图（_BumpMap）+ 逐像素金属度/光滑度贴图（_MetallicGlossMap）+ 环境光遮蔽贴图（_OcclusionMap）的工业 PBR 材质：
        /// 包含铆钉钢板拼缝、手工锤击波纹、海盐结壳/锈斑垂流、酸蚀麻点、铜绿氧化与漆面剥落金属露底。
        /// 支持多核并行生成、磁盘二进制缓存（.irmat）与 Apply(true, true) 释放 CPU 贴图副本。
        /// </summary>
        public static Material CreateWeatheredMaterial(
            string name,
            Color baseColor,
            float metallic,
            float smoothness,
            WeatheringStyle style,
            float bumpScale = 0.85f,
            int seed = 101,
            float tiling = 1.0f)
        {
            Material cached;
            if (WeatheredMaterialCache.TryGetValue(name, out cached) && cached != null)
            {
                return cached;
            }

            System.Diagnostics.Stopwatch sw = System.Diagnostics.Stopwatch.StartNew();

            const int size = 512;
            const int total = size * size;
            string cacheDir = AssetResourceLoader.GetCacheDirectory();
            EnsureWeatheredCacheFresh(cacheDir);
            ulong cacheHash = ComputeWeatheredMaterialHash(size, style, seed, baseColor, metallic, smoothness);
            string cachePath = !string.IsNullOrEmpty(cacheDir)
                ? System.IO.Path.Combine(cacheDir, "mat_" + cacheHash.ToString("x16") + ".irmat")
                : null;

            Color32[] albedoPixels;
            Color32[] metGlossPixels;
            Color32[] occPixels;
            Color32[] normalPixels;

            if (TryLoadWeatheredMaterialCache(
                cachePath, size, style, seed, baseColor, metallic, smoothness,
                out albedoPixels, out metGlossPixels, out occPixels, out normalPixels))
            {
                WeatheredMaterialCacheHits++;
            }
            else
            {
                WeatheredMaterialCacheMisses++;

                float[] height = new float[total];
                albedoPixels = new Color32[total];
                metGlossPixels = new Color32[total];
                occPixels = new Color32[total];

                // 预生成少量微细擦痕（带两端渐隐与断续，避免生硬的“乱刀砍”直线）
                System.Random rng = new System.Random(seed);
                int scratchCount = (style == WeatheringStyle.WeatheredMetal || style == WeatheringStyle.ChemicalTank) ? 7
                    : ((style == WeatheringStyle.HazardStripes || style == WeatheringStyle.DarkConsole || style == WeatheringStyle.OxidizedCopper) ? 4 : 0);
                float[] sx0 = new float[scratchCount];
                float[] sy0 = new float[scratchCount];
                float[] sdx = new float[scratchCount];
                float[] sdy = new float[scratchCount];
                float[] slen = new float[scratchCount];
                float[] swid = new float[scratchCount];
                for (int i = 0; i < scratchCount; i++)
                {
                    sx0[i] = (float)rng.NextDouble();
                    sy0[i] = (float)rng.NextDouble();
                    float ang = (float)(rng.NextDouble() * System.Math.PI * 2.0);
                    sdx[i] = Mathf.Cos(ang);
                    sdy[i] = Mathf.Sin(ang);
                    slen[i] = 0.05f + (float)rng.NextDouble() * 0.14f;
                    swid[i] = 0.0042f + (float)rng.NextDouble() * 0.0042f;
                }

                Color32[] albDst = albedoPixels;
                Color32[] mgDst = metGlossPixels;
                Color32[] occDst = occPixels;
                float[] hDst = height;

                System.Threading.Tasks.Parallel.For(0, size, y =>
                {
                    float v = (float)y / size;
                    int rowOffset = y * size;
                    for (int x = 0; x < size; x++)
                    {
                        float u = (float)x / size;
                        float nLow = TileableFbm(u * 4f, v * 4f, 4, seed);
                        float nMid = TileableFbm(u * 10f, v * 10f, 10, seed + 17);
                        float nFine = TileableFbm(u * 24f, v * 24f, 24, seed + 53);
                        // 高频方向性轧制拉丝 + 细密喷砂微粒（替代低中频团块噪声，避免锡纸鼓包且近看有清晰金属肌理）
                        float rolledFine = TileableFbm(u * 88f, v * 14f, 88, seed + 149);
                        float microPore = TileableFbm(u * 112f, v * 112f, 112, seed + 193);
                        float streak = TileableFbm(u * 16f, v * 3f, 16, seed + 91);

                        Color col = baseColor;
                        float h = 0.50f + (nLow - 0.5f) * 0.025f + (nMid - 0.5f) * 0.02f + (nFine - 0.5f) * 0.015f;
                        float met = metallic;
                        // 保留健康工业缎面光泽 + 明显局部粗糙度反差，让阳光与天空反光在金属面上流动
                        float smo = Mathf.Clamp01(smoothness * 0.98f + (nMid - 0.5f) * 0.12f + (rolledFine - 0.5f) * 0.14f);
                        float ao = 0.98f + (nLow - 0.5f) * 0.03f;

                        if (style == WeatheringStyle.WeatheredMetal || style == WeatheringStyle.DarkConsole || style == WeatheringStyle.ChemicalTank)
                        {
                            bool isChem = (style == WeatheringStyle.ChemicalTank);
                            bool isDark = (style == WeatheringStyle.DarkConsole);

                            // 1. 干净漆面色差 + 清晰的高频方向性拉丝与极细喷砂肌理
                            float mottle = (nLow - 0.5f) * 0.06f + (nMid - 0.5f) * 0.03f + (rolledFine - 0.5f) * 0.035f;
                            col = OffsetColor(col, mottle);
                            h += (rolledFine - 0.5f) * (isDark ? 0.045f : 0.065f) + (microPore - 0.5f) * (isDark ? 0.025f : 0.04f);

                            // 2. 适度海盐氧化锈斑（仅在锈蚀局部形成哑光粗糙隆起）
                            float rustMask = Smooth01((nLow * 0.65f + nMid * 0.35f - 0.64f) * 3.8f);
                            if (isDark) rustMask *= 0.35f;
                            if (rustMask > 0.01f)
                            {
                                Color rustCol = new Color(0.38f, 0.19f, 0.09f, 1f);
                                col = Color.Lerp(col, rustCol, rustMask * 0.58f);
                                h += rustMask * (0.14f + (nFine - 0.5f) * 0.05f);
                                met = Mathf.Lerp(met, 0.08f, rustMask * 0.80f);
                                smo = Mathf.Lerp(smo, 0.10f, rustMask * 0.85f);
                                ao = Mathf.Lerp(ao, 0.82f, rustMask * 0.28f);
                            }

                            // 3. 轻度向下垂流油污与烟熏
                            float grimeMask = Smooth01((streak * 0.70f + nLow * 0.30f - 0.68f) * 3.4f);
                            if (grimeMask > 0.01f)
                            {
                                col = Color.Lerp(col, new Color(0.08f, 0.07f, 0.07f, 1f), grimeMask * 0.34f);
                                h -= grimeMask * 0.025f;
                                met = Mathf.Lerp(met, 0.18f, grimeMask * 0.50f);
                                ao = Mathf.Lerp(ao, 0.80f, grimeMask * 0.28f);
                            }

                            // 4. 化学槽极轻微碱盐水痕（仅高位柔和点缀，避免脏旧感）
                            if (isChem)
                            {
                                float saltMask = Smooth01((streak * 0.55f + nFine * 0.45f - 0.75f) * 4.2f);
                                if (saltMask > 0.01f)
                                {
                                    col = Color.Lerp(col, new Color(0.70f, 0.76f, 0.76f, 1f), saltMask * 0.20f);
                                    h += saltMask * 0.05f;
                                    smo = Mathf.Lerp(smo, 0.12f, saltMask * 0.60f);
                                }
                            }

                            // 5. 漆面自然小剥落（清晰的掉漆凹陷边缘 + 高反光露底钢）
                            float chipMask = Smooth01((nMid * 0.55f + nFine * 0.45f - 0.76f) * 5.6f);
                            if (chipMask > 0.01f)
                            {
                                Color bareSteel = new Color(0.60f, 0.63f, 0.67f, 1f);
                                col = Color.Lerp(col, bareSteel, chipMask * 0.42f);
                                h -= chipMask * 0.15f;
                                met = Mathf.Lerp(met, 0.88f, chipMask * 0.72f);
                                smo = Mathf.Lerp(smo, 0.66f, chipMask * 0.65f);
                            }
                        }
                        else if (style == WeatheringStyle.OxidizedCopper)
                        {
                            // 干净拉丝工业铜排/黄铜（细拉丝方向性轻凹凸 + 轻度氧化暗纹与铜绿）
                            float brush = TileableFbm(u * 26f, v * 4f, 26, seed + 41);
                            float fineBrush = TileableFbm(u * 64f, v * 10f, 64, seed + 137);
                            col = OffsetColor(col, (brush - 0.5f) * 0.09f + (nLow - 0.5f) * 0.08f);
                            h += (brush - 0.5f) * 0.05f + (fineBrush - 0.5f) * 0.035f;

                            float tarnish = Smooth01((nLow * 0.65f + nMid * 0.35f - 0.64f) * 3.0f);
                            col = Color.Lerp(col, new Color(0.36f, 0.22f, 0.12f, 1f), tarnish * 0.24f);
                            smo = Mathf.Lerp(smo, 0.40f, tarnish * 0.35f);

                            float patina = Smooth01((nLow * 0.55f + nMid * 0.45f - 0.78f) * 4.5f);
                            if (patina > 0.01f)
                            {
                                col = Color.Lerp(col, new Color(0.24f, 0.54f, 0.46f, 1f), patina * 0.22f);
                                h += patina * 0.06f;
                                met = Mathf.Lerp(met, 0.28f, patina * 0.45f);
                                smo = Mathf.Lerp(smo, 0.28f, patina * 0.45f);
                            }
                        }
                        else if (style == WeatheringStyle.WeatheredCeramic)
                        {
                            // 清爽高压绝缘瓷瓶（保持光滑釉面，不加高频噪点）
                            col = OffsetColor(col, (nLow - 0.5f) * 0.05f);
                            float grime = Smooth01((streak * 0.6f + nMid * 0.4f - 0.72f) * 3.2f);
                            col = Color.Lerp(col, new Color(0.56f, 0.52f, 0.46f, 1f), grime * 0.18f);
                            smo = Mathf.Lerp(smo, 0.46f, grime * 0.35f);
                        }
                        else if (style == WeatheringStyle.RefractoryBrick)
                        {
                            // 大块重型耐火砖（4行×2列错缝砌筑）+ 自然柔和灰缝倒角 + 砖角缺损剥落 + 砖面凹凸起伏 + 烟熏热斑
                            const int rows = 4;
                            const int cols = 2;

                            float warpU = (nMid - 0.5f) * 0.032f;
                            float warpV = (nLow - 0.5f) * 0.024f;
                            float gy = (v + warpV) * rows;
                            int rowIdx = Mathf.FloorToInt(gy);
                            float fy = gy - rowIdx;
                            int wrapRow = ((rowIdx % rows) + rows) % rows;

                            float gx = (u + warpU) * cols + ((wrapRow & 1) == 1 ? 0.5f : 0f);
                            int colIdx = Mathf.FloorToInt(gx);
                            float fx = gx - colIdx;
                            int wrapCol = ((colIdx % cols) + cols) % cols;

                            float edgeY = Mathf.Min(fy, 1f - fy);
                            float edgeX = Mathf.Min(fx, 1f - fx);
                            float bevelY = Smooth01((edgeY - 0.055f) / 0.075f);
                            float bevelX = Smooth01((edgeX - 0.032f) / 0.055f);
                            float brickMask = bevelX * bevelY;

                            float brickHash = Hash2D(wrapCol + wrapRow * 13, wrapRow * 7 + seed);
                            float brickHash2 = Hash2D(wrapCol * 17 + 3, wrapRow * 11 + seed + 29);

                            Color brickCol = OffsetColor(baseColor, (brickHash - 0.5f) * 0.15f + (nMid - 0.5f) * 0.09f);
                            float brickElev = 0.62f + (brickHash2 - 0.5f) * 0.14f + (nLow - 0.5f) * 0.08f + (nFine - 0.5f) * 0.12f;

                            float cornerProx = 1f - Mathf.Clamp01(Mathf.Min(edgeX * 2.1f, edgeY * 1.4f));
                            float chipNoise = nMid * 0.62f + nFine * 0.38f;
                            float cornerChip = Smooth01((chipNoise + cornerProx * 0.36f - 0.86f) * 5.0f);
                            float faceSpall = Smooth01((nLow * 0.45f + nMid * 0.55f - 0.77f) * 5.5f) * brickMask;
                            float totalDamage = Mathf.Clamp01(Mathf.Max(cornerChip, faceSpall * 0.85f));

                            if (totalDamage > 0.01f)
                            {
                                Color innerCore = new Color(0.28f, 0.22f, 0.18f, 1f);
                                brickCol = Color.Lerp(brickCol, innerCore, totalDamage * 0.72f);
                                brickElev -= totalDamage * 0.26f;
                            }

                            float soot = Smooth01((nLow - 0.54f) * 2.5f);
                            brickCol = Color.Lerp(brickCol, new Color(0.15f, 0.13f, 0.12f, 1f), soot * 0.48f);

                            Color mortarCol = new Color(0.22f, 0.20f, 0.18f, 1f);
                            float mortarH = 0.14f + nFine * 0.08f;

                            col = Color.Lerp(mortarCol, brickCol, brickMask);
                            h = Mathf.Lerp(mortarH, brickElev, brickMask);
                            ao = Mathf.Lerp(0.42f, 0.96f, brickMask);
                            smo = Mathf.Lerp(0.06f, smoothness, brickMask);
                        }
                        else if (style == WeatheringStyle.WeatheredWood)
                        {
                            // Raft 漂流木板条纹理 + 盐渍发白 + 柔和板缝凹陷与压暗
                            float plankDist = Mathf.Abs((v * 4f) - Mathf.Round(v * 4f));
                            float plankMask = Smooth01((plankDist - 0.020f) / 0.030f);
                            float grain = TileableFbm(u * 4f, v * 28f, 28, seed + 31);
                            Color woodCol = OffsetColor(baseColor, (grain - 0.5f) * 0.24f + (nLow - 0.5f) * 0.12f);
                            // 海水盐渍泛白
                            float saltBleach = Smooth01((nLow * 0.6f + grain * 0.4f - 0.64f) * 3.4f);
                            woodCol = Color.Lerp(woodCol, new Color(0.62f, 0.58f, 0.52f, 1f), saltBleach * 0.35f);
                            col = Color.Lerp(woodCol * 0.36f, woodCol, plankMask);
                            h = Mathf.Lerp(0.14f, 0.56f + (grain - 0.5f) * 0.24f, plankMask);
                            ao = Mathf.Lerp(0.38f, 0.95f, plankMask);
                            met = 0.02f;
                            smo = Mathf.Lerp(0.06f, smoothness, plankMask);
                        }
                        else if (style == WeatheringStyle.HazardStripes)
                        {
                            // 工业黑黄斜警示条纹 + 轻度掉漆与油渍 + 漆层边缘轻微厚度差
                            float stripePhase = (u * 4f + v * 4f);
                            float stripeFrac = stripePhase - Mathf.Floor(stripePhase);
                            bool isBlack = stripeFrac < 0.46f;
                            col = isBlack ? new Color(0.13f, 0.13f, 0.14f, 1f) : baseColor;
                            h += isBlack ? -0.02f : 0.02f;
                            float grime = Smooth01((nLow * 0.6f + nMid * 0.4f - 0.58f) * 2.8f);
                            col = Color.Lerp(col, new Color(0.18f, 0.14f, 0.10f, 1f), grime * 0.50f);
                            smo = Mathf.Lerp(smo, 0.18f, grime * 0.55f);
                            float chip = Smooth01((nFine - 0.74f) * 5.2f);
                            if (chip > 0.01f)
                            {
                                col = Color.Lerp(col, new Color(0.46f, 0.48f, 0.52f, 1f), chip * 0.50f);
                                h -= chip * 0.14f;
                                met = Mathf.Lerp(met, 0.80f, chip * 0.65f);
                                smo = Mathf.Lerp(smo, 0.58f, chip * 0.60f);
                            }
                        }

                        // 叠加柔和过渡、两端渐隐且带断续感的微细擦痕
                        if (scratchCount > 0)
                        {
                            float scratchHit = 0f;
                            for (int s = 0; s < scratchCount; s++)
                            {
                                float k = EvaluateSoftScratch(u, v, sx0[s], sy0[s], sdx[s], sdy[s], slen[s], swid[s], nFine);
                                if (k > scratchHit) scratchHit = k;
                            }
                            if (scratchHit > 0.01f)
                            {
                                Color scratchSteel = new Color(0.66f, 0.70f, 0.74f, 1f);
                                col = Color.Lerp(col, scratchSteel, scratchHit * 0.38f);
                                h -= scratchHit * 0.13f;
                                met = Mathf.Lerp(met, 0.92f, scratchHit * 0.75f);
                                smo = Mathf.Lerp(smo, 0.76f, scratchHit * 0.70f);
                            }
                        }

                        int idx = rowOffset + x;
                        albDst[idx] = new Color32(FloatToByte(col.r), FloatToByte(col.g), FloatToByte(col.b), 255);
                        hDst[idx] = Mathf.Clamp01(h);
                        byte mc = FloatToByte(met);
                        byte sc = FloatToByte(smo);
                        mgDst[idx] = new Color32(mc, mc, mc, sc);
                        byte aoc = FloatToByte(ao);
                        occDst[idx] = new Color32(aoc, aoc, aoc, 255);
                    }
                });

                // 不再对高频拉丝/喷砂金属高度图做 3x3 模糊，保留 512px 下的细腻金属拉丝法线
                float normalStrength = GetWeatheredNormalStrength(style);
                normalPixels = BuildNormalPixelsFromHeight(height, size, normalStrength);

                SaveWeatheredMaterialCache(
                    cachePath, size, style, seed, baseColor, metallic, smoothness,
                    albedoPixels, metGlossPixels, occPixels, normalPixels);
            }

            Texture2D albedoTex = new Texture2D(size, size, TextureFormat.RGBA32, true);
            albedoTex.name = name + "_Albedo";
            albedoTex.wrapMode = TextureWrapMode.Repeat;
            albedoTex.filterMode = FilterMode.Trilinear;
            albedoTex.anisoLevel = 8;
            albedoTex.SetPixels32(albedoPixels);
            albedoTex.Apply(true, true);

            Texture2D metGlossTex = new Texture2D(size, size, TextureFormat.RGBA32, true, true);
            metGlossTex.name = name + "_MetallicGloss";
            metGlossTex.wrapMode = TextureWrapMode.Repeat;
            metGlossTex.filterMode = FilterMode.Trilinear;
            metGlossTex.anisoLevel = 8;
            metGlossTex.SetPixels32(metGlossPixels);
            metGlossTex.Apply(true, true);

            Texture2D occTex = new Texture2D(size, size, TextureFormat.RGBA32, true, true);
            occTex.name = name + "_Occlusion";
            occTex.wrapMode = TextureWrapMode.Repeat;
            occTex.filterMode = FilterMode.Trilinear;
            occTex.anisoLevel = 8;
            occTex.SetPixels32(occPixels);
            occTex.Apply(true, true);

            Texture2D normalTex = new Texture2D(size, size, TextureFormat.RGBA32, true, true);
            normalTex.name = name + "_Normal";
            normalTex.wrapMode = TextureWrapMode.Repeat;
            normalTex.filterMode = FilterMode.Trilinear;
            normalTex.anisoLevel = 8;
            normalTex.SetPixels32(normalPixels);
            normalTex.Apply(true, true);

            Material mat = new Material(GetWeatheredLitShader());
            mat.name = name;
            mat.color = Color.white;
            if (mat.HasProperty("_Metallic"))
            {
                mat.SetFloat("_Metallic", metallic);
            }
            if (mat.HasProperty("_Glossiness"))
            {
                mat.SetFloat("_Glossiness", smoothness);
            }
            mat.mainTexture = albedoTex;
            mat.mainTextureScale = new Vector2(tiling, tiling);
            if (mat.HasProperty("_BumpMap"))
            {
                mat.EnableKeyword("_NORMALMAP");
                mat.SetTexture("_BumpMap", normalTex);
                mat.SetTextureScale("_BumpMap", new Vector2(tiling, tiling));
            }
            if (mat.HasProperty("_BumpScale"))
            {
                mat.SetFloat("_BumpScale", ComputeEffectiveBumpScale(style, bumpScale));
            }
            if (mat.HasProperty("_MetallicGlossMap"))
            {
                mat.EnableKeyword("_METALLICGLOSSMAP");
                mat.SetTexture("_MetallicGlossMap", metGlossTex);
                mat.SetTextureScale("_MetallicGlossMap", new Vector2(tiling, tiling));
                if (mat.HasProperty("_GlossMapScale"))
                {
                    mat.SetFloat("_GlossMapScale", 1.0f);
                }
            }
            if (mat.HasProperty("_OcclusionMap"))
            {
                mat.SetTexture("_OcclusionMap", occTex);
                mat.SetTextureScale("_OcclusionMap", new Vector2(tiling, tiling));
                if (mat.HasProperty("_OcclusionStrength"))
                {
                    mat.SetFloat("_OcclusionStrength", 0.34f);
                }
            }

            WeatheredMaterialCache[name] = mat;
            sw.Stop();
            WeatheredMaterialTotalMs += sw.ElapsedMilliseconds;
            return mat;
        }

        /// <summary>
        /// 创建手绘工业做旧警示牌材质（带缺角掉漆、四角铆钉、脏污与凹凸法线）：
        /// kind 0 = 高压电闪电三角警示牌；kind 1 = 高温危险火焰条纹警示牌。
        /// </summary>
        public static Material CreateWarningDecalMaterial(string name, int kind)
        {
            Material cached;
            if (WeatheredMaterialCache.TryGetValue(name, out cached) && cached != null)
            {
                return cached;
            }

            const int size = 256;
            Color[] pixels = new Color[size * size];
            float[] height = new float[size * size];

            Color plateYellow = kind == 0 ? new Color(0.92f, 0.74f, 0.14f, 1f) : new Color(0.90f, 0.58f, 0.12f, 1f);
            Color inkBlack = new Color(0.11f, 0.11f, 0.12f, 1f);
            Color bareIron = new Color(0.32f, 0.34f, 0.37f, 1f);
            Color rustCol = new Color(0.42f, 0.21f, 0.10f, 1f);

            for (int y = 0; y < size; y++)
            {
                float v = (float)y / (size - 1);
                for (int x = 0; x < size; x++)
                {
                    float u = (float)x / (size - 1);
                    float nLow = TileableFbm(u * 5f, v * 5f, 5, 701 + kind * 37);
                    float nFine = TileableFbm(u * 22f, v * 22f, 22, 743 + kind * 51);

                    Color col = plateYellow;
                    float h = 0.55f + (nFine - 0.5f) * 0.10f;

                    float edgeDist = Mathf.Min(Mathf.Min(u, 1f - u), Mathf.Min(v, 1f - v));

                    if (kind == 0)
                    {
                        // 外黑边框
                        if (edgeDist < 0.055f)
                        {
                            col = inkBlack;
                            h = 0.62f;
                        }
                        else
                        {
                            // 居中黑色警告三角形（底边 v=0.16, 顶点 (0.5, 0.86)）
                            float triBot = 0.16f;
                            float triTop = 0.86f;
                            if (v >= triBot && v <= triTop)
                            {
                                float t = (v - triBot) / (triTop - triBot);
                                float halfW = (1f - t) * 0.39f;
                                float dx = Mathf.Abs(u - 0.5f);
                                if (dx <= halfW)
                                {
                                    bool onTriBorder = (v < triBot + 0.055f) || ((halfW - dx) < 0.055f);
                                    if (onTriBorder)
                                    {
                                        col = inkBlack;
                                        h = 0.60f;
                                    }
                                    else
                                    {
                                        // 内部闪电折线符号
                                        bool bolt = false;
                                        if (v >= 0.48f && v <= 0.72f)
                                        {
                                            float cx = Mathf.Lerp(0.45f, 0.55f, (v - 0.48f) / 0.24f);
                                            if (Mathf.Abs(u - cx) < 0.048f) bolt = true;
                                        }
                                        if (v >= 0.45f && v <= 0.52f && u >= 0.42f && u <= 0.58f) bolt = true;
                                        if (v >= 0.25f && v <= 0.48f)
                                        {
                                            float cx = Mathf.Lerp(0.44f, 0.56f, (v - 0.25f) / 0.23f);
                                            float w = Mathf.Lerp(0.015f, 0.052f, (v - 0.25f) / 0.23f);
                                            if (Mathf.Abs(u - cx) < w) bolt = true;
                                        }
                                        if (bolt) col = inkBlack;
                                    }
                                }
                            }
                        }
                    }
                    else
                    {
                        // 高温警示牌：上下黑黄斜条纹 + 中央黑框 + 火焰/热浪图标
                        if (v < 0.18f || v > 0.82f)
                        {
                            float sp = (u * 8f + v * 8f);
                            col = (sp - Mathf.Floor(sp) < 0.48f) ? inkBlack : plateYellow;
                        }
                        else if (edgeDist < 0.05f)
                        {
                            col = inkBlack;
                        }
                        else
                        {
                            // 左侧警告三角 + 右侧三条高温波浪/警戒杠
                            float cx = 0.30f;
                            if (v >= 0.28f && v <= 0.72f)
                            {
                                float t = (v - 0.28f) / 0.44f;
                                float halfW = (1f - t) * 0.19f;
                                float dx = Mathf.Abs(u - cx);
                                if (dx <= halfW && ((v < 0.33f) || (halfW - dx < 0.04f)))
                                {
                                    col = inkBlack;
                                }
                                else if (dx < 0.025f && ((v > 0.42f && v < 0.60f) || (v > 0.35f && v < 0.39f)))
                                {
                                    col = inkBlack;
                                }
                            }
                            // 右侧粗警示文字块占位（三条模拟 "DANGER / HOT" 蚀刻条）
                            if (u >= 0.54f && u <= 0.88f)
                            {
                                if ((v > 0.58f && v < 0.69f) || (v > 0.42f && v < 0.51f) || (v > 0.29f && v < 0.36f && u < 0.78f))
                                {
                                    col = inkBlack;
                                }
                            }
                        }
                    }

                    // 四角锈迹铆钉凸起
                    float[] rx = new float[] { 0.08f, 0.92f, 0.08f, 0.92f };
                    float[] ry = new float[] { 0.08f, 0.08f, 0.92f, 0.92f };
                    for (int r = 0; r < 4; r++)
                    {
                        float rd = Mathf.Sqrt((u - rx[r]) * (u - rx[r]) + (v - ry[r]) * (v - ry[r]));
                        if (rd < 0.032f)
                        {
                            col = bareIron;
                            h = 0.88f;
                        }
                    }

                    // 边缘磨损掉漆、缺角感与锈斑脏污
                    float edgeWear = Mathf.Clamp01((0.10f - edgeDist) * 10f) * Mathf.Clamp01((nLow - 0.35f) * 2.2f);
                    if (edgeWear > 0.05f)
                    {
                        col = Color.Lerp(col, rustCol, edgeWear * 0.75f);
                        h -= edgeWear * 0.22f;
                    }
                    float grime = Mathf.Clamp01((nLow * 0.65f + nFine * 0.35f - 0.58f) * 3.2f);
                    col = Color.Lerp(col, new Color(0.16f, 0.13f, 0.10f, 1f), grime * 0.48f);

                    // 两条柔和断续的斜向微擦痕露出铁底（带两端渐隐，不生硬）
                    float sc1 = EvaluateSoftScratch(u, v, 0.15f, 0.20f, 0.85f, 0.52f, 0.34f, 0.011f, nFine);
                    float sc2 = EvaluateSoftScratch(u, v, 0.62f, 0.76f, 0.92f, -0.38f, 0.26f, 0.009f, nFine);
                    float sc = Mathf.Max(sc1, sc2);
                    if (sc > 0.01f)
                    {
                        col = Color.Lerp(col, new Color(0.58f, 0.61f, 0.64f, 1f), sc * 0.45f);
                        h -= sc * 0.11f;
                    }

                    col.a = 1f;
                    pixels[y * size + x] = col;
                    height[y * size + x] = Mathf.Clamp01(h);
                }
            }

            height = SmoothHeightField(height, size);

            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, true);
            tex.name = name + "_Albedo";
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            tex.SetPixels(pixels);
            tex.Apply(true);

            Texture2D normalTex = BuildNormalMapFromHeight(height, size, name + "_Normal", 1.8f);

            Material mat = CreateSolidMaterial(name, Color.white, 0.22f, 0.42f, Color.black);
            mat.mainTexture = tex;
            if (mat.HasProperty("_BumpMap"))
            {
                mat.EnableKeyword("_NORMALMAP");
                mat.SetTexture("_BumpMap", normalTex);
            }
            if (mat.HasProperty("_BumpScale"))
            {
                mat.SetFloat("_BumpScale", 0.65f);
            }

            WeatheredMaterialCache[name] = mat;
            return mat;
        }

        /// <summary>
        /// 创建舰载重型装备专用高清 256×256 喷涂标识/射频警示贴花材质：
        /// kind 0 = 舰炮编号 "01" 军用灰白铆钉铭牌；
        /// kind 1 = 相控阵雷达 "RF / RADAR HAZARD" 黄黑射频辐射警示牌。
        /// </summary>
        public static Material CreateNavalStencilDecalMaterial(string name, int kind)
        {
            Material cached;
            if (WeatheredMaterialCache.TryGetValue(name, out cached) && cached != null)
            {
                return cached;
            }

            const int size = 256;
            Color[] pixels = new Color[size * size];
            float[] height = new float[size * size];

            Color plateCol = kind == 0 ? new Color(0.80f, 0.83f, 0.86f, 1f) : new Color(0.92f, 0.72f, 0.14f, 1f);
            Color inkCol = kind == 0 ? new Color(0.11f, 0.21f, 0.34f, 1f) : new Color(0.10f, 0.11f, 0.12f, 1f);
            Color bareIron = new Color(0.36f, 0.38f, 0.42f, 1f);

            for (int y = 0; y < size; y++)
            {
                float v = (float)y / (size - 1);
                for (int x = 0; x < size; x++)
                {
                    float u = (float)x / (size - 1);
                    float nLow = TileableFbm(u * 5f, v * 5f, 5, 919 + kind * 41);
                    float nFine = TileableFbm(u * 20f, v * 20f, 20, 953 + kind * 59);
                    float edgeDist = Mathf.Min(Mathf.Min(u, 1f - u), Mathf.Min(v, 1f - v));

                    Color col = plateCol;
                    float h = 0.54f + (nFine - 0.5f) * 0.08f;

                    if (kind == 0)
                    {
                        // 舰炮 "01" 军用喷涂铭牌：深海军蓝边框 + 粗体 "0"（左侧）与 "1"（右侧）
                        if (edgeDist < 0.055f)
                        {
                            col = inkCol;
                            h = 0.60f;
                        }
                        else if (v >= 0.20f && v <= 0.80f)
                        {
                            // "0": 外框 u in [0.16, 0.46], 内空 u in [0.24, 0.38], v in [0.30, 0.70]
                            bool inZero = (u >= 0.16f && u <= 0.46f) &&
                                !(u >= 0.245f && u <= 0.375f && v >= 0.30f && v <= 0.70f);
                            // "1": 竖干 u in [0.64, 0.74] + 顶斜钩 + 底衬线
                            bool inOneStem = (u >= 0.64f && u <= 0.74f);
                            bool inOneFlag = (u >= 0.56f && u <= 0.66f && v >= 0.67f && v <= 0.76f);
                            bool inOneBase = (u >= 0.56f && u <= 0.82f && v >= 0.20f && v <= 0.29f);
                            if (inZero || inOneStem || inOneFlag || inOneBase)
                            {
                                col = inkCol;
                                h = 0.58f;
                            }
                        }
                    }
                    else
                    {
                        // 雷达射频警示牌：上下黑黄斜条纹 + 左侧射频扇形波图标 + 右侧粗体警告杠
                        if (v < 0.16f || v > 0.84f)
                        {
                            float sp = (u * 8f + v * 8f);
                            col = (sp - Mathf.Floor(sp) < 0.48f) ? inkCol : plateCol;
                        }
                        else if (edgeDist < 0.045f)
                        {
                            col = inkCol;
                        }
                        else
                        {
                            // 左侧中心发射点 + 3 圈射频辐射同心弧
                            float cx = 0.28f;
                            float cy = 0.48f;
                            float dx = u - cx;
                            float dy = v - cy;
                            float dist = Mathf.Sqrt(dx * dx + dy * dy);
                            bool inSector = Mathf.Abs(dy) < Mathf.Abs(dx) * 1.15f;
                            if (dist < 0.036f ||
                                (inSector && ((dist > 0.075f && dist < 0.105f) ||
                                              (dist > 0.135f && dist < 0.165f) ||
                                              (dist > 0.195f && dist < 0.220f))))
                            {
                                col = inkCol;
                                h = 0.59f;
                            }
                            // 底部天线底座
                            if (Mathf.Abs(dx) < 0.018f && v >= 0.24f && v <= 0.48f)
                            {
                                col = inkCol;
                            }
                            if (Mathf.Abs(dx) < 0.08f && v >= 0.22f && v <= 0.26f)
                            {
                                col = inkCol;
                            }
                            // 右侧 "RF / DANGER" 粗蚀刻条块
                            if (u >= 0.54f && u <= 0.90f)
                            {
                                if ((v > 0.62f && v < 0.72f) ||
                                    (v > 0.45f && v < 0.54f) ||
                                    (v > 0.28f && v < 0.36f && u < 0.80f))
                                {
                                    col = inkCol;
                                    h = 0.58f;
                                }
                            }
                        }
                    }

                    // 四角铆钉
                    float[] rx = new float[] { 0.08f, 0.92f, 0.08f, 0.92f };
                    float[] ry = new float[] { 0.08f, 0.08f, 0.92f, 0.92f };
                    for (int r = 0; r < 4; r++)
                    {
                        float rd = Mathf.Sqrt((u - rx[r]) * (u - rx[r]) + (v - ry[r]) * (v - ry[r]));
                        if (rd < 0.030f)
                        {
                            col = bareIron;
                            h = 0.86f;
                        }
                    }

                    // 轻微盐雾与使用磨痕
                    float grime = Smooth01((nLow * 0.65f + nFine * 0.35f - 0.60f) * 3.0f);
                    col = Color.Lerp(col, new Color(0.18f, 0.16f, 0.14f, 1f), grime * 0.26f);
                    col.a = 1f;
                    pixels[y * size + x] = col;
                    height[y * size + x] = Mathf.Clamp01(h);
                }
            }

            height = SmoothHeightField(height, size);
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, true);
            tex.name = name + "_Albedo";
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Trilinear;
            tex.anisoLevel = 8;
            tex.SetPixels(pixels);
            tex.Apply(true);

            Texture2D normalTex = BuildNormalMapFromHeight(height, size, name + "_Normal", 1.5f);

            Material mat = CreateSolidMaterial(name, Color.white, 0.16f, 0.44f, Color.black);
            mat.mainTexture = tex;
            if (mat.HasProperty("_BumpMap"))
            {
                mat.EnableKeyword("_NORMALMAP");
                mat.SetTexture("_BumpMap", normalTex);
            }
            if (mat.HasProperty("_BumpScale"))
            {
                mat.SetFloat("_BumpScale", 0.55f);
            }

            WeatheredMaterialCache[name] = mat;
            return mat;
        }

        /// <summary>
        /// 从嵌入式 PNG 资源加载 Blender 烘焙的统一 PBR 图集材质（Albedo + Tangent Normal + Metallic/Smoothness + Contact AO），
        /// 可选叠加基于 UV1（1m=1UV 世界尺度）的 Unity Standard Secondary Detail 高频平铺微纹理（兼顾烘焙立体感与贴脸锐度）。
        /// </summary>
        public static Material CreateBakedPbrMaterial(
            string name,
            string albedoResource,
            string normalResource,
            string metGlossResource,
            string aoResource,
            float bumpScale = 0.80f,
            float occlusionStrength = 0.30f,
            float detailTiling = 0f,
            float detailNormalScale = 0.45f)
        {
            Material cached;
            if (WeatheredMaterialCache.TryGetValue(name, out cached) && cached != null)
            {
                return cached;
            }

            Texture2D albedoTex = LoadEmbeddedPngTexture(albedoResource, name + "_Albedo", false, false);
            Texture2D normalTex = LoadEmbeddedPngTexture(normalResource, name + "_Normal", true, true);
            Texture2D metGlossTex = LoadEmbeddedPngTexture(metGlossResource, name + "_MetallicGloss", true, false);
            Texture2D aoTex = LoadEmbeddedPngTexture(aoResource, name + "_Occlusion", true, false);

            Material mat = CreateSolidMaterial(name, Color.white, 0.5f, 0.5f, Color.black);
            if (albedoTex != null)
            {
                mat.mainTexture = albedoTex;
            }
            if (normalTex != null && mat.HasProperty("_BumpMap"))
            {
                mat.EnableKeyword("_NORMALMAP");
                mat.SetTexture("_BumpMap", normalTex);
                if (mat.HasProperty("_BumpScale"))
                {
                    mat.SetFloat("_BumpScale", bumpScale);
                }
            }
            if (metGlossTex != null && mat.HasProperty("_MetallicGlossMap"))
            {
                mat.EnableKeyword("_METALLICGLOSSMAP");
                mat.SetTexture("_MetallicGlossMap", metGlossTex);
                if (mat.HasProperty("_GlossMapScale"))
                {
                    mat.SetFloat("_GlossMapScale", 1.0f);
                }
            }
            if (aoTex != null && mat.HasProperty("_OcclusionMap"))
            {
                mat.SetTexture("_OcclusionMap", aoTex);
                if (mat.HasProperty("_OcclusionStrength"))
                {
                    mat.SetFloat("_OcclusionStrength", occlusionStrength);
                }
            }

            if (detailTiling > 0.001f)
            {
                Texture2D detailAlbedo;
                Texture2D detailNormal;
                GetOrCreateIndustrialDetailMaps(out detailAlbedo, out detailNormal);

                // 基于烘焙 MetallicGloss 贴图里的逐像素粗糙度（Roughness = 1 - Smoothness）自动生成 _DetailMask：
                // 光滑亮金属/黄铜/仪表盘/漆面露铁（低粗糙度）保持光滑高光，不叠颗粒噪声；
                // 粗糙锈斑/风化铸铁（高粗糙度）才叠加高频细节，让金属像金属、锈面有粗糙颗粒！
                Texture2D detailMask = metGlossTex != null
                    ? BuildRoughnessDetailMask(metGlossTex, name + "_DetailMask")
                    : null;

                if (detailAlbedo != null && mat.HasProperty("_DetailAlbedoMap"))
                {
                    mat.EnableKeyword("_DETAIL_MULX2");
                    mat.SetTexture("_DetailAlbedoMap", detailAlbedo);
                    mat.SetTextureScale("_DetailAlbedoMap", new Vector2(detailTiling, detailTiling));
                    if (mat.HasProperty("_UVSec"))
                    {
                        mat.SetFloat("_UVSec", 1f);
                    }
                }
                if (detailNormal != null && mat.HasProperty("_DetailNormalMap"))
                {
                    mat.EnableKeyword("_DETAIL_MULX2");
                    mat.SetTexture("_DetailNormalMap", detailNormal);
                    mat.SetTextureScale("_DetailNormalMap", new Vector2(detailTiling, detailTiling));
                    if (mat.HasProperty("_DetailNormalMapScale"))
                    {
                        mat.SetFloat("_DetailNormalMapScale", detailNormalScale);
                    }
                }
                if (detailMask != null && mat.HasProperty("_DetailMask"))
                {
                    mat.SetTexture("_DetailMask", detailMask);
                }

                if (IndustrialRaft.Core.ModLog.IsInitialized)
                {
                    bool hasDetailKw = mat.shader != null && mat.shader.keywordSpace.FindKeyword("_DETAIL_MULX2").isValid;
                    bool hasNormalKw = mat.shader != null && mat.shader.keywordSpace.FindKeyword("_NORMALMAP").isValid;
                    IndustrialRaft.Core.ModLog.Info(string.Format(
                        "[IndustrialRaft] BakedPBR '{0}': shader={1}, _NORMALMAP={2}, _DETAIL_MULX2={3}, roughnessMask={4}, detailTiling={5:F2}, detailNormalScale={6:F2}",
                        name,
                        mat.shader != null ? mat.shader.name : "null",
                        hasNormalKw,
                        hasDetailKw,
                        detailMask != null,
                        detailTiling,
                        detailNormalScale));
                }
            }

            WeatheredMaterialCache[name] = mat;
            return mat;
        }

        /// <summary>
        /// 为已烘焙的木质部件（如木走道踏板）基于主烘焙材质派生木纹细节变体：
        /// 共享全部 UV0 烘焙贴图（保留接触 AO 与阴影），仅将 UV1 Detail 层替换为沿木板长度方向拉伸的纯木纤维纹理。
        /// </summary>
        public static Material CreateBakedWoodDetailVariant(
            string name,
            Material baseBakedMat,
            float woodDetailTilingX = 1.0f,
            float woodDetailTilingY = 2.6f,
            float woodDetailNormalScale = 0.55f)
        {
            if (baseBakedMat == null)
            {
                return null;
            }
            Material cached;
            if (WeatheredMaterialCache.TryGetValue(name, out cached) && cached != null)
            {
                return cached;
            }

            Material mat = new Material(baseBakedMat);
            mat.name = name;

            Texture2D woodAlb;
            Texture2D woodNrm;
            GetOrCreateWoodDetailMaps(out woodAlb, out woodNrm);

            if (woodAlb != null && mat.HasProperty("_DetailAlbedoMap"))
            {
                mat.EnableKeyword("_DETAIL_MULX2");
                mat.SetTexture("_DetailAlbedoMap", woodAlb);
                mat.SetTextureScale("_DetailAlbedoMap", new Vector2(woodDetailTilingX, woodDetailTilingY));
                if (mat.HasProperty("_UVSec"))
                {
                    mat.SetFloat("_UVSec", 1f);
                }
            }
            if (woodNrm != null && mat.HasProperty("_DetailNormalMap"))
            {
                mat.EnableKeyword("_DETAIL_MULX2");
                mat.SetTexture("_DetailNormalMap", woodNrm);
                mat.SetTextureScale("_DetailNormalMap", new Vector2(woodDetailTilingX, woodDetailTilingY));
                if (mat.HasProperty("_DetailNormalMapScale"))
                {
                    mat.SetFloat("_DetailNormalMapScale", woodDetailNormalScale);
                }
            }
            if (mat.HasProperty("_DetailMask"))
            {
                // 木板本身高粗糙度，直接移除金属粗糙度遮罩让全木面均匀呈现木纤维细节
                mat.SetTexture("_DetailMask", null);
            }

            WeatheredMaterialCache[name] = mat;
            return mat;
        }

        private static Texture2D BuildRoughnessDetailMask(Texture2D metGlossTex, string texName)
        {
            if (metGlossTex == null)
            {
                return null;
            }
            int w = metGlossTex.width;
            int h = metGlossTex.height;
            Color32[] src = metGlossTex.GetPixels32();
            Color32[] dst = new Color32[src.Length];

            for (int i = 0; i < src.Length; i++)
            {
                float metallic = src[i].r / 255f;
                float smoothness = src[i].a / 255f;
                float roughness = 1f - smoothness;

                // 依据粗糙度与金属度决定高频微细节权重：
                // - roughness <= 0.34（抛光黄铜/锰钢/表盘/露铁刮痕）-> 0.04（保持干净金属/光滑反光）
                // - roughness ~ 0.42~0.50（工业烤漆/半光铸铁）       -> 0.14 ~ 0.28（克制微质感，不糊不砂纸）
                // - roughness >= 0.72（锈斑/粗风化表面）            -> 0.65 ~ 0.90（明显粗糙锈蚀肌理）
                float roughFactor = Smooth01((roughness - 0.32f) / 0.46f);
                float mask = Mathf.Lerp(0.04f, 0.88f, roughFactor);

                // 高金属度光滑区域进一步压低细节噪声，避免金属高光被噪点打碎失去金属感
                if (metallic > 0.60f && roughness < 0.52f)
                {
                    mask *= 0.42f;
                }

                byte a = (byte)Mathf.RoundToInt(Mathf.Clamp01(mask) * 255f);
                dst[i] = new Color32(255, 255, 255, a);
            }

            Texture2D maskTex = new Texture2D(w, h, TextureFormat.RGBA32, true, true);
            maskTex.name = texName;
            maskTex.wrapMode = TextureWrapMode.Clamp;
            maskTex.filterMode = FilterMode.Bilinear;
            maskTex.anisoLevel = 4;
            maskTex.SetPixels32(dst);
            maskTex.Apply(true, true);
            return maskTex;
        }

        private static Texture2D _cachedIndustrialDetailAlbedo;
        private static Texture2D _cachedIndustrialDetailNormal;
        private static Texture2D _cachedWoodDetailAlbedo;
        private static Texture2D _cachedWoodDetailNormal;

        /// <summary>
        /// 生成并缓存一套 512x512 克制细腻的工业金属/锈蚀高频微纹理（配合 _DetailMask 仅在粗糙区强显、光滑金属保持纯净）：
        /// 严格以 sRGB 0.50 中性灰为均值 + DXT5nm 法线。
        /// </summary>
        private static void GetOrCreateIndustrialDetailMaps(out Texture2D detailAlbedo, out Texture2D detailNormal)
        {
            if (_cachedIndustrialDetailAlbedo != null && _cachedIndustrialDetailNormal != null)
            {
                detailAlbedo = _cachedIndustrialDetailAlbedo;
                detailNormal = _cachedIndustrialDetailNormal;
                return;
            }

            const int size = 512;
            const int total = size * size;
            float[] lum = new float[total];
            float[] height = new float[total];

            System.Random rng = new System.Random(2026);
            const int scratchCount = 14;
            float[] sx0 = new float[scratchCount];
            float[] sy0 = new float[scratchCount];
            float[] sdx = new float[scratchCount];
            float[] sdy = new float[scratchCount];
            float[] slen = new float[scratchCount];
            float[] swid = new float[scratchCount];
            for (int i = 0; i < scratchCount; i++)
            {
                sx0[i] = (float)rng.NextDouble();
                sy0[i] = (float)rng.NextDouble();
                float ang = (float)(rng.NextDouble() * System.Math.PI * 2.0);
                sdx[i] = Mathf.Cos(ang);
                sdy[i] = Mathf.Sin(ang);
                slen[i] = 0.04f + (float)rng.NextDouble() * 0.10f;
                swid[i] = 0.0018f + (float)rng.NextDouble() * 0.0020f;
            }

            double lumSum = 0.0;
            for (int y = 0; y < size; y++)
            {
                float v = (float)y / size;
                for (int x = 0; x < size; x++)
                {
                    float u = (float)x / size;
                    // 克制的细颗粒微纹理（去除粗砂砾噪点，保留细腻锤击/铸铁/锈蚀微凹凸）
                    float nMid = TileableFbm(u * 10f, v * 10f, 10, 401);
                    float nFine = TileableFbm(u * 26f, v * 26f, 26, 439);
                    float nMicro = TileableFbm(u * 52f, v * 52f, 52, 479);

                    float val = 0.50f
                        + (nMid - 0.5f) * 0.16f
                        + (nFine - 0.5f) * 0.20f
                        + (nMicro - 0.5f) * 0.14f;

                    float h = 0.50f
                        + (nMid - 0.5f) * 0.24f
                        + (nFine - 0.5f) * 0.34f
                        + (nMicro - 0.5f) * 0.22f;

                    float scratchHit = 0f;
                    for (int s = 0; s < scratchCount; s++)
                    {
                        float k = EvaluateSoftScratch(u, v, sx0[s], sy0[s], sdx[s], sdy[s], slen[s], swid[s], nFine);
                        if (k > scratchHit) scratchHit = k;
                    }
                    if (scratchHit > 0.01f)
                    {
                        val += scratchHit * 0.10f;
                        h -= scratchHit * 0.22f;
                    }

                    float pit = Smooth01((0.32f - (nFine * 0.55f + nMicro * 0.45f)) * 7.5f);
                    if (pit > 0.01f)
                    {
                        val -= pit * 0.11f;
                        h -= pit * 0.24f;
                    }

                    int idx = y * size + x;
                    lum[idx] = val;
                    height[idx] = Mathf.Clamp01(h);
                    lumSum += val;
                }
            }

            float bias = (float)(lumSum / total) - 0.50f;
            Color32[] albPixels = new Color32[total];
            for (int i = 0; i < total; i++)
            {
                float c = Mathf.Clamp(lum[i] - bias, 0.30f, 0.70f);
                byte b = (byte)Mathf.RoundToInt(c * 255f);
                albPixels[i] = new Color32(b, b, b, 255);
            }

            Texture2D albTex = new Texture2D(size, size, TextureFormat.RGBA32, true, false);
            albTex.name = "IR_Shared_IndustrialDetailAlbedo";
            albTex.wrapMode = TextureWrapMode.Repeat;
            albTex.filterMode = FilterMode.Trilinear;
            albTex.anisoLevel = 8;
            albTex.SetPixels32(albPixels);
            albTex.Apply(true, true);

            Color32[] nrmPixels = BuildDxt5nmFromHeight(height, size, 3.6f);

            Texture2D nrmTex = new Texture2D(size, size, TextureFormat.RGBA32, true, true);
            nrmTex.name = "IR_Shared_IndustrialDetailNormal";
            nrmTex.wrapMode = TextureWrapMode.Repeat;
            nrmTex.filterMode = FilterMode.Trilinear;
            nrmTex.anisoLevel = 8;
            nrmTex.SetPixels32(nrmPixels);
            nrmTex.Apply(true, true);

            _cachedIndustrialDetailAlbedo = albTex;
            _cachedIndustrialDetailNormal = nrmTex;
            detailAlbedo = albTex;
            detailNormal = nrmTex;
        }

        /// <summary>
        /// 生成并缓存一套 512x512 沿 U 方向拉伸的纯木纹纤维 Detail 贴图对（Albedo 均值 0.50 + DXT5nm 法线），
        /// 用于烘焙木踏板/木框架，杜绝木头表面出现金属颗粒噪点。
        /// </summary>
        private static void GetOrCreateWoodDetailMaps(out Texture2D detailAlbedo, out Texture2D detailNormal)
        {
            if (_cachedWoodDetailAlbedo != null && _cachedWoodDetailNormal != null)
            {
                detailAlbedo = _cachedWoodDetailAlbedo;
                detailNormal = _cachedWoodDetailNormal;
                return;
            }

            const int size = 512;
            const int total = size * size;
            float[] lum = new float[total];
            float[] height = new float[total];

            double lumSum = 0.0;
            for (int y = 0; y < size; y++)
            {
                float v = (float)y / size;
                for (int x = 0; x < size; x++)
                {
                    float u = (float)x / size;
                    // 沿 U 方向大幅拉伸的木纤维年轮与细长木导管槽
                    float warp = (TileableFbm(u * 2f, v * 6f, 6, 811) - 0.5f) * 0.08f;
                    float fiberCoarse = TileableFbm(u * 3f, (v + warp) * 24f, 24, 823);
                    float fiberFine = TileableFbm(u * 6f, (v + warp) * 56f, 56, 857);
                    float pore = Smooth01((0.30f - TileableFbm(u * 10f, (v + warp) * 72f, 72, 881)) * 7.0f);

                    float val = 0.50f
                        + (fiberCoarse - 0.5f) * 0.28f
                        + (fiberFine - 0.5f) * 0.22f
                        - pore * 0.14f;

                    float h = 0.50f
                        + (fiberCoarse - 0.5f) * 0.42f
                        + (fiberFine - 0.5f) * 0.34f
                        - pore * 0.28f;

                    int idx = y * size + x;
                    lum[idx] = val;
                    height[idx] = Mathf.Clamp01(h);
                    lumSum += val;
                }
            }

            float bias = (float)(lumSum / total) - 0.50f;
            Color32[] albPixels = new Color32[total];
            for (int i = 0; i < total; i++)
            {
                float c = Mathf.Clamp(lum[i] - bias, 0.28f, 0.72f);
                byte b = (byte)Mathf.RoundToInt(c * 255f);
                albPixels[i] = new Color32(b, b, b, 255);
            }

            Texture2D albTex = new Texture2D(size, size, TextureFormat.RGBA32, true, false);
            albTex.name = "IR_Shared_WoodDetailAlbedo";
            albTex.wrapMode = TextureWrapMode.Repeat;
            albTex.filterMode = FilterMode.Trilinear;
            albTex.anisoLevel = 8;
            albTex.SetPixels32(albPixels);
            albTex.Apply(true, true);

            Color32[] nrmPixels = BuildDxt5nmFromHeight(height, size, 4.0f);

            Texture2D nrmTex = new Texture2D(size, size, TextureFormat.RGBA32, true, true);
            nrmTex.name = "IR_Shared_WoodDetailNormal";
            nrmTex.wrapMode = TextureWrapMode.Repeat;
            nrmTex.filterMode = FilterMode.Trilinear;
            nrmTex.anisoLevel = 8;
            nrmTex.SetPixels32(nrmPixels);
            nrmTex.Apply(true, true);

            _cachedWoodDetailAlbedo = albTex;
            _cachedWoodDetailNormal = nrmTex;
            detailAlbedo = albTex;
            detailNormal = nrmTex;
        }

        private static Color32[] BuildDxt5nmFromHeight(float[] height, int size, float strength)
        {
            Color32[] nrmPixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                int ym = (y - 1 + size) % size;
                int yp = (y + 1) % size;
                for (int x = 0; x < size; x++)
                {
                    int xm = (x - 1 + size) % size;
                    int xp = (x + 1) % size;

                    float dx = (
                        (height[ym * size + xp] + 2f * height[y * size + xp] + height[yp * size + xp]) -
                        (height[ym * size + xm] + 2f * height[y * size + xm] + height[yp * size + xm])
                    ) * 0.25f * strength;
                    float dy = (
                        (height[yp * size + xm] + 2f * height[yp * size + x] + height[yp * size + xp]) -
                        (height[ym * size + xm] + 2f * height[ym * size + x] + height[ym * size + xp])
                    ) * 0.25f * strength;
                    Vector3 n = new Vector3(-dx, -dy, 1f).normalized;
                    byte nx = (byte)Mathf.RoundToInt((n.x * 0.5f + 0.5f) * 255f);
                    byte ny = (byte)Mathf.RoundToInt((n.y * 0.5f + 0.5f) * 255f);
                    nrmPixels[y * size + x] = new Color32(255, ny, 255, nx);
                }
            }
            return nrmPixels;
        }

        private static readonly System.Collections.Generic.Dictionary<string, Texture2D> BakedAoDetailCache =
            new System.Collections.Generic.Dictionary<string, Texture2D>(System.StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// 加载 Blender Cycles 烘焙的接触 AO / 垂直污垢图，并自动按当前颜色空间（Linear/Gamma）编码为
        /// Unity Standard `_DetailAlbedoMap` 乘算图（1.0 全亮处精确等于 1.0× 中性，缝隙处自然叠加暖棕色接触阴影），
        /// 配合 UV0 高清平铺材质 + UV1 整机 AO 图集，实现“512+ px/m 贴脸锐度 + 真实 Cycles 接触阴影立体感”。
        /// </summary>
        public static Texture2D LoadBakedAoDetailTexture(
            string aoResource,
            string texName,
            float aoStrength = 0.72f)
        {
            if (string.IsNullOrEmpty(aoResource))
            {
                return null;
            }
            string key = aoResource + "|" + aoStrength.ToString("F2", System.Globalization.CultureInfo.InvariantCulture);
            Texture2D cached;
            if (BakedAoDetailCache.TryGetValue(key, out cached) && cached != null)
            {
                return cached;
            }

            System.Diagnostics.Stopwatch sw = System.Diagnostics.Stopwatch.StartNew();

            byte[] data = AssetResourceLoader.ReadAllBytes(aoResource);
            if (data == null || data.Length == 0)
            {
                return null;
            }

            // 先按线性读出原始灰度 AO 值（0=深缝隙, 1=完全受光）
            Texture2D raw = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
            if (!ImageConversion.LoadImage(raw, data, false))
            {
                Object.DestroyImmediate(raw);
                return null;
            }

            int w = raw.width;
            int h = raw.height;
            Color32[] src = raw.GetPixels32();
            Object.DestroyImmediate(raw);

            bool isLinear = QualitySettings.activeColorSpace == ColorSpace.Linear;
            // Unity Standard Shader 中 DetailAlbedo 会乘以 unity_ColorSpaceDouble:
            //   Linear 空间: unity_ColorSpaceDouble = 4.5947938（对应 sRGB 0.50 解码后的倒数）
            //   Gamma  空间: unity_ColorSpaceDouble = 2.0
            const float linearDoubleInv = 1f / 4.5947938f;
            float s = Mathf.Clamp01(aoStrength);

            // 暖棕工业阴影底色（避免纯黑死暗，保留 Raft 温暖手工风）
            Color shadowTint = new Color(0.24f, 0.20f, 0.17f, 1f);

            // 预计算 256 项查找表（LUT）：
            // 对 Cycles 烘焙 AO 做更利落的阈值曲线（ao >= 0.63 的开放受光面归 1.0 无压暗，
            // 让红飞轮、蓝灰机身与原木色彩保持明快，同时只压暗 < 0.58 的真实缝隙与拐角）
            Color32[] lut = new Color32[256];
            for (int v = 0; v < 256; v++)
            {
                float ao = v / 255f;
                float shapedAo = Smooth01((ao - 0.05f) / 0.58f);
                float mr = Mathf.Lerp(shadowTint.r, 1f, shapedAo);
                float mg = Mathf.Lerp(shadowTint.g, 1f, shapedAo);
                float mb = Mathf.Lerp(shadowTint.b, 1f, shapedAo);

                mr = Mathf.Lerp(1f, mr, s);
                mg = Mathf.Lerp(1f, mg, s);
                mb = Mathf.Lerp(1f, mb, s);

                float sr, sg, sb;
                if (isLinear)
                {
                    sr = Mathf.LinearToGammaSpace(Mathf.Clamp01(mr * linearDoubleInv));
                    sg = Mathf.LinearToGammaSpace(Mathf.Clamp01(mg * linearDoubleInv));
                    sb = Mathf.LinearToGammaSpace(Mathf.Clamp01(mb * linearDoubleInv));
                }
                else
                {
                    sr = Mathf.Clamp01(mr * 0.5f);
                    sg = Mathf.Clamp01(mg * 0.5f);
                    sb = Mathf.Clamp01(mb * 0.5f);
                }

                lut[v] = new Color32(
                    (byte)Mathf.RoundToInt(sr * 255f),
                    (byte)Mathf.RoundToInt(sg * 255f),
                    (byte)Mathf.RoundToInt(sb * 255f),
                    255);
            }

            Color32[] dst = new Color32[src.Length];
            for (int i = 0; i < src.Length; i++)
            {
                dst[i] = lut[src[i].r];
            }

            Texture2D detailTex = new Texture2D(w, h, TextureFormat.RGBA32, true, false);
            detailTex.name = texName;
            detailTex.wrapMode = TextureWrapMode.Clamp;
            detailTex.filterMode = FilterMode.Bilinear;
            detailTex.anisoLevel = 4;
            detailTex.SetPixels32(dst);
            detailTex.Apply(true, true);

            BakedAoDetailCache[key] = detailTex;
            sw.Stop();
            AoLutTotalMs += sw.ElapsedMilliseconds;
            AoLutCount++;
            return detailTex;
        }

        /// <summary>
        /// 将 Cycles 烘焙的接触 AO 图集通过 UV1 `_DetailAlbedoMap` 叠加到任意分材质平铺 PBR 材质上。
        /// </summary>
        public static Material ApplyBakedAoOverlay(Material mat, Texture2D aoDetailTex)
        {
            if (mat == null || aoDetailTex == null)
            {
                return mat;
            }
            if (mat.HasProperty("_DetailAlbedoMap"))
            {
                mat.EnableKeyword("_DETAIL_MULX2");
                mat.SetTexture("_DetailAlbedoMap", aoDetailTex);
                mat.SetTextureScale("_DetailAlbedoMap", Vector2.one);
                mat.SetTextureOffset("_DetailAlbedoMap", Vector2.zero);
                if (mat.HasProperty("_UVSec"))
                {
                    mat.SetFloat("_UVSec", 1f);
                }
                if (mat.HasProperty("_DetailMask"))
                {
                    mat.SetTexture("_DetailMask", null);
                }
            }
            return mat;
        }

        private static Texture2D LoadEmbeddedPngTexture(string resourceName, string texName, bool linear, bool convertToUnityNormal)
        {
            if (string.IsNullOrEmpty(resourceName))
            {
                return null;
            }

            byte[] data = AssetResourceLoader.ReadAllBytes(resourceName);
            if (data == null || data.Length == 0)
            {
                return null;
            }

            Texture2D tex = new Texture2D(2, 2, TextureFormat.RGBA32, true, linear);
            tex.name = texName;
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Trilinear;
            tex.anisoLevel = 8;
            if (!ImageConversion.LoadImage(tex, data, false))
            {
                Object.DestroyImmediate(tex);
                return null;
            }

            // Unity DX11 Standard Shader UnpackNormal 默认按 DXT5nm 读取 (X=Alpha, Y=Green)
            if (convertToUnityNormal)
            {
                Color32[] pixels = tex.GetPixels32();
                for (int i = 0; i < pixels.Length; i++)
                {
                    byte nx = pixels[i].r;
                    byte ny = pixels[i].g;
                    pixels[i] = new Color32(255, ny, 255, nx);
                }
                tex.SetPixels32(pixels);
            }

            tex.Apply(true, false);
            return tex;
        }

        private static Color32[] BuildNormalPixelsFromHeight(float[] height, int size, float strength)
        {
            Color32[] np = new Color32[size * size];
            System.Threading.Tasks.Parallel.For(0, size, y =>
            {
                int ym = (y - 1 + size) % size;
                int yp = (y + 1) % size;
                int row = y * size;
                int rowM = ym * size;
                int rowP = yp * size;
                for (int x = 0; x < size; x++)
                {
                    int xm = (x - 1 + size) % size;
                    int xp = (x + 1) % size;

                    float dx = (height[row + xp] - height[row + xm]) * strength;
                    float dy = (height[rowP + x] - height[rowM + x]) * strength;
                    float invLen = 1f / Mathf.Sqrt(dx * dx + dy * dy + 1f);
                    float nx = -dx * invLen;
                    float ny = -dy * invLen;
                    float nz = invLen;
                    np[row + x] = new Color32(
                        FloatToByte(nx * 0.5f + 0.5f),
                        FloatToByte(ny * 0.5f + 0.5f),
                        FloatToByte(nz * 0.5f + 0.5f),
                        255);
                }
            });
            return np;
        }

        private static Texture2D BuildNormalMapFromHeight(float[] height, int size, string texName, float strength)
        {
            Texture2D normalTex = new Texture2D(size, size, TextureFormat.RGBA32, true, true);
            normalTex.name = texName;
            normalTex.wrapMode = TextureWrapMode.Repeat;
            normalTex.filterMode = FilterMode.Trilinear;
            normalTex.anisoLevel = 8;

            Color32[] np = BuildNormalPixelsFromHeight(height, size, strength);
            normalTex.SetPixels32(np);
            normalTex.Apply(true, true);
            return normalTex;
        }

        private static Color OffsetColor(Color c, float delta)
        {
            return new Color(
                Mathf.Clamp01(c.r + delta),
                Mathf.Clamp01(c.g + delta),
                Mathf.Clamp01(c.b + delta),
                c.a);
        }

        private static float Hash2D(int x, int y)
        {
            uint n = (uint)(x * 374761393 + y * 668265263);
            n = (n ^ (n >> 13)) * 1274126177u;
            return ((n ^ (n >> 16)) & 0xFFFFu) / 65535f;
        }

        private static float TileableValueNoise(float x, float y, int period, int seed)
        {
            int x0 = Mathf.FloorToInt(x);
            int y0 = Mathf.FloorToInt(y);
            float fx = x - x0;
            float fy = y - y0;
            float ux = fx * fx * (3f - 2f * fx);
            float uy = fy * fy * (3f - 2f * fy);

            int ix0 = ((x0 % period) + period) % period;
            int iy0 = ((y0 % period) + period) % period;
            int ix1 = (ix0 + 1) % period;
            int iy1 = (iy0 + 1) % period;

            float v00 = Hash2D(ix0 + seed * 19, iy0 + seed * 31);
            float v10 = Hash2D(ix1 + seed * 19, iy0 + seed * 31);
            float v01 = Hash2D(ix0 + seed * 19, iy1 + seed * 31);
            float v11 = Hash2D(ix1 + seed * 19, iy1 + seed * 31);

            float nx0 = Mathf.Lerp(v00, v10, ux);
            float nx1 = Mathf.Lerp(v01, v11, ux);
            return Mathf.Lerp(nx0, nx1, uy);
        }

        private static float TileableFbm(float x, float y, int basePeriod, int seed)
        {
            float sum = 0f;
            float amp = 0.55f;
            float norm = 0f;
            int p = Mathf.Max(2, basePeriod);
            for (int o = 0; o < 3; o++)
            {
                sum += TileableValueNoise(x, y, p, seed + o * 13) * amp;
                norm += amp;
                x *= 2f;
                y *= 2f;
                p *= 2;
                amp *= 0.5f;
            }
            return sum / norm;
        }

        private static float Smooth01(float x)
        {
            float t = Mathf.Clamp01(x);
            return t * t * (3f - 2f * t);
        }

        private static float[] SmoothHeightField(float[] src, int size)
        {
            float[] dst = new float[size * size];
            System.Threading.Tasks.Parallel.For(0, size, y =>
            {
                int ym = (y - 1 + size) % size;
                int yp = (y + 1) % size;
                int row = y * size;
                int rowM = ym * size;
                int rowP = yp * size;
                for (int x = 0; x < size; x++)
                {
                    int xm = (x - 1 + size) % size;
                    int xp = (x + 1) % size;
                    float sum =
                        src[row + x] * 4f +
                        (src[row + xm] + src[row + xp] + src[rowM + x] + src[rowP + x]) * 2f +
                        (src[rowM + xm] + src[rowM + xp] + src[rowP + xm] + src[rowP + xp]);
                    dst[row + x] = sum * 0.0625f;
                }
            });
            return dst;
        }

        /// <summary>
        /// 计算带两端自然渐隐、垂直柔边衰减与噪声断续感的微细磨损擦痕（避免硬直刀痕）。
        /// </summary>
        private static float EvaluateSoftScratch(float u, float v, float x0, float y0, float dx, float dy, float len, float halfWidth, float breakNoise)
        {
            float du = u - x0;
            if (du > 0.5f) du -= 1f;
            else if (du < -0.5f) du += 1f;

            float dv = v - y0;
            if (dv > 0.5f) dv -= 1f;
            else if (dv < -0.5f) dv += 1f;

            float proj = du * dx + dv * dy;
            if (proj <= 0f || proj >= len)
            {
                return 0f;
            }

            float px = du - dx * proj;
            float py = dv - dy * proj;
            float dist = Mathf.Sqrt(px * px + py * py);
            if (dist >= halfWidth)
            {
                return 0f;
            }

            // 垂直方向平滑钟形衰减
            float radial = Smooth01(1f - (dist / halfWidth));
            // 沿线段两端自然收尖渐隐
            float along = Mathf.Sin((proj / len) * Mathf.PI);
            // 叠加细微噪声使擦痕自然断续、不死板
            float breakup = Smooth01((breakNoise - 0.34f) * 2.4f);
            return radial * along * breakup;
        }

        private static float DistanceToWrappedSegment(float u, float v, float x0, float y0, float dx, float dy, float len)
        {
            float du = u - x0;
            if (du > 0.5f) du -= 1f;
            else if (du < -0.5f) du += 1f;

            float dv = v - y0;
            if (dv > 0.5f) dv -= 1f;
            else if (dv < -0.5f) dv += 1f;

            float proj = Mathf.Clamp(du * dx + dv * dy, 0f, len);
            float px = du - dx * proj;
            float py = dv - dy * proj;
            return Mathf.Sqrt(px * px + py * py);
        }

        public static void SetLayerRecursively(GameObject root, int layer)
        {
            if (root == null)
            {
                return;
            }
            root.layer = layer;
            Transform t = root.transform;
            for (int i = 0; i < t.childCount; i++)
            {
                SetLayerRecursively(t.GetChild(i).gameObject, layer);
            }
        }

        public static Material CreateLineMaterial(string name, Color color)
        {
            Shader shader = Shader.Find("Sprites/Default");
            if (shader == null)
            {
                shader = GetLitShader();
            }
            Material mat = new Material(shader);
            mat.name = name;
            mat.color = color;
            return mat;
        }
    }
}
