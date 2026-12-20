using UnityEngine;

namespace IndustrialRaft.Utils
{
    public static partial class ProceduralAssetFactory
    {
        private static Shader _cachedLitShader;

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

        /// <summary>
        /// 创建带 Raft 风格做旧反照率贴图 + 切线空间法线贴图（_BumpMap）+ 逐像素金属度/光滑度贴图（_MetallicGlossMap）+ 环境光遮蔽贴图（_OcclusionMap）的工业 PBR 材质：
        /// 包含铆钉钢板拼缝、手工锤击波纹、海盐结壳/锈斑垂流、酸蚀麻点、铜绿氧化与漆面剥落金属露底。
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

            const int size = 512;
            float[] height = new float[size * size];
            Color[] pixels = new Color[size * size];
            Color[] metGloss = new Color[size * size];
            Color[] occPixels = new Color[size * size];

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

            for (int y = 0; y < size; y++)
            {
                float v = (float)y / size;
                for (int x = 0; x < size; x++)
                {
                    float u = (float)x / size;
                    float nLow = TileableFbm(u * 4f, v * 4f, 4, seed);
                    float nMid = TileableFbm(u * 10f, v * 10f, 10, seed + 17);
                    float nFine = TileableFbm(u * 24f, v * 24f, 24, seed + 53);
                    float streak = TileableFbm(u * 16f, v * 3f, 16, seed + 91);

                    Color col = baseColor;
                    float h = 0.50f + (nLow - 0.5f) * 0.14f + (nMid - 0.5f) * 0.14f + (nFine - 0.5f) * 0.06f;
                    float met = metallic;
                    float smo = smoothness + (nMid - 0.5f) * 0.08f;
                    float ao = 0.96f + (nLow - 0.5f) * 0.06f;

                    if (style == WeatheringStyle.WeatheredMetal || style == WeatheringStyle.DarkConsole || style == WeatheringStyle.ChemicalTank)
                    {
                        bool isChem = (style == WeatheringStyle.ChemicalTank);
                        bool isDark = (style == WeatheringStyle.DarkConsole);

                        // 1. 柔和表面锤击与风化色斑（保持电弧熔炉同档干净块面感）
                        float mottle = (nLow - 0.5f) * 0.16f + (nMid - 0.5f) * 0.08f;
                        col = OffsetColor(col, mottle);

                        // 2. 适度海盐氧化锈斑（柔和渐变过渡 + 哑光粗糙微凸起）
                        float rustMask = Smooth01((nLow * 0.65f + nMid * 0.35f - 0.60f) * 3.4f);
                        if (isDark) rustMask *= 0.40f;
                        if (rustMask > 0.01f)
                        {
                            Color rustCol = new Color(0.38f, 0.19f, 0.09f, 1f);
                            col = Color.Lerp(col, rustCol, rustMask * 0.62f);
                            h += rustMask * 0.14f;
                            met = Mathf.Lerp(met, 0.12f, rustMask * 0.72f);
                            smo = Mathf.Lerp(smo, 0.16f, rustMask * 0.72f);
                            ao = Mathf.Lerp(ao, 0.80f, rustMask * 0.30f);
                        }

                        // 3. 轻度向下垂流油污与烟熏
                        float grimeMask = Smooth01((streak * 0.70f + nLow * 0.30f - 0.62f) * 3.2f);
                        if (grimeMask > 0.01f)
                        {
                            col = Color.Lerp(col, new Color(0.06f, 0.06f, 0.07f, 1f), grimeMask * 0.48f);
                            h -= grimeMask * 0.05f;
                            met = Mathf.Lerp(met, 0.22f, grimeMask * 0.50f);
                            ao = Mathf.Lerp(ao, 0.76f, grimeMask * 0.35f);
                        }

                        // 4. 化学槽极轻微碱盐水痕（仅高位柔和点缀，避免脏旧感）
                        if (isChem)
                        {
                            float saltMask = Smooth01((streak * 0.55f + nFine * 0.45f - 0.73f) * 4.2f);
                            if (saltMask > 0.01f)
                            {
                                col = Color.Lerp(col, new Color(0.70f, 0.76f, 0.76f, 1f), saltMask * 0.22f);
                                h += saltMask * 0.05f;
                                smo = Mathf.Lerp(smo, 0.16f, saltMask * 0.55f);
                            }
                        }

                        // 5. 漆面自然小剥落（柔和露金属边）
                        float chipMask = Smooth01((nMid * 0.55f + nFine * 0.45f - 0.75f) * 5.2f);
                        if (chipMask > 0.01f)
                        {
                            Color bareSteel = new Color(0.56f, 0.59f, 0.63f, 1f);
                            col = Color.Lerp(col, bareSteel, chipMask * 0.36f);
                            h -= chipMask * 0.10f;
                            met = Mathf.Lerp(met, 0.86f, chipMask * 0.65f);
                            smo = Mathf.Lerp(smo, 0.62f, chipMask * 0.55f);
                        }
                    }
                    else if (style == WeatheringStyle.OxidizedCopper)
                    {
                        // 干净拉丝工业铜排/黄铜（参照电弧熔炉鲜明铜色，仅留极轻氧化暗纹与细微铜绿）
                        float brush = TileableFbm(u * 26f, v * 4f, 26, seed + 41);
                        col = OffsetColor(col, (brush - 0.5f) * 0.09f + (nLow - 0.5f) * 0.08f);
                        h += (brush - 0.5f) * 0.06f;

                        float tarnish = Smooth01((nLow * 0.65f + nMid * 0.35f - 0.64f) * 3.0f);
                        col = Color.Lerp(col, new Color(0.36f, 0.22f, 0.12f, 1f), tarnish * 0.24f);
                        smo = Mathf.Lerp(smo, 0.40f, tarnish * 0.35f);

                        float patina = Smooth01((nLow * 0.55f + nMid * 0.45f - 0.78f) * 4.5f);
                        if (patina > 0.01f)
                        {
                            col = Color.Lerp(col, new Color(0.24f, 0.54f, 0.46f, 1f), patina * 0.22f);
                            met = Mathf.Lerp(met, 0.28f, patina * 0.45f);
                            smo = Mathf.Lerp(smo, 0.28f, patina * 0.45f);
                        }
                    }
                    else if (style == WeatheringStyle.WeatheredCeramic)
                    {
                        // 清爽高压绝缘瓷瓶（参照电弧熔炉米白瓷瓶，仅留极轻釉色变化与轻微阴影）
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
                        // 工业黑黄斜警示条纹 + 轻度掉漆与油渍
                        float stripePhase = (u * 4f + v * 4f);
                        float stripeFrac = stripePhase - Mathf.Floor(stripePhase);
                        bool isBlack = stripeFrac < 0.46f;
                        col = isBlack ? new Color(0.13f, 0.13f, 0.14f, 1f) : baseColor;
                        float grime = Smooth01((nLow * 0.6f + nMid * 0.4f - 0.58f) * 2.8f);
                        col = Color.Lerp(col, new Color(0.18f, 0.14f, 0.10f, 1f), grime * 0.50f);
                        smo = Mathf.Lerp(smo, 0.18f, grime * 0.55f);
                        float chip = Smooth01((nFine - 0.74f) * 5.2f);
                        if (chip > 0.01f)
                        {
                            col = Color.Lerp(col, new Color(0.46f, 0.48f, 0.52f, 1f), chip * 0.50f);
                            h -= chip * 0.12f;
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
                            Color scratchSteel = new Color(0.60f, 0.63f, 0.67f, 1f);
                            col = Color.Lerp(col, scratchSteel, scratchHit * 0.26f);
                            h -= scratchHit * 0.075f;
                            met = Mathf.Lerp(met, 0.86f, scratchHit * 0.65f);
                            smo = Mathf.Lerp(smo, 0.66f, scratchHit * 0.60f);
                        }
                    }

                    col.a = 1f;
                    int idx = y * size + x;
                    pixels[idx] = col;
                    height[idx] = Mathf.Clamp01(h);
                    float mc = Mathf.Clamp01(met);
                    float sc = Mathf.Clamp01(smo);
                    metGloss[idx] = new Color(mc, mc, mc, sc);
                    float aoc = Mathf.Clamp01(ao);
                    occPixels[idx] = new Color(aoc, aoc, aoc, 1f);
                }
            }

            // 对金属与警示条高度图做一次轻量 3x3 柔化滤波，使法线过渡更圆润自然
            if (style == WeatheringStyle.WeatheredMetal || style == WeatheringStyle.DarkConsole
                || style == WeatheringStyle.HazardStripes || style == WeatheringStyle.ChemicalTank
                || style == WeatheringStyle.OxidizedCopper)
            {
                height = SmoothHeightField(height, size);
            }

            Texture2D albedoTex = new Texture2D(size, size, TextureFormat.RGBA32, true);
            albedoTex.name = name + "_Albedo";
            albedoTex.wrapMode = TextureWrapMode.Repeat;
            albedoTex.filterMode = FilterMode.Bilinear;
            albedoTex.SetPixels(pixels);
            albedoTex.Apply(true);

            Texture2D metGlossTex = new Texture2D(size, size, TextureFormat.RGBA32, true, true);
            metGlossTex.name = name + "_MetallicGloss";
            metGlossTex.wrapMode = TextureWrapMode.Repeat;
            metGlossTex.filterMode = FilterMode.Bilinear;
            metGlossTex.SetPixels(metGloss);
            metGlossTex.Apply(true);

            Texture2D occTex = new Texture2D(size, size, TextureFormat.RGBA32, true, true);
            occTex.name = name + "_Occlusion";
            occTex.wrapMode = TextureWrapMode.Repeat;
            occTex.filterMode = FilterMode.Bilinear;
            occTex.SetPixels(occPixels);
            occTex.Apply(true);

            float normalStrength = (style == WeatheringStyle.RefractoryBrick) ? 2.75f : 1.75f;
            Texture2D normalTex = BuildNormalMapFromHeight(height, size, name + "_Normal", normalStrength);

            Material mat = CreateSolidMaterial(name, Color.white, metallic, smoothness, Color.black);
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
                mat.SetFloat("_BumpScale", bumpScale);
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
        /// 从嵌入式 PNG 资源加载 Blender 烘焙的统一 PBR 图集材质（Albedo + Tangent Normal + Metallic/Smoothness + Contact AO）。
        /// </summary>
        public static Material CreateBakedPbrMaterial(
            string name,
            string albedoResource,
            string normalResource,
            string metGlossResource,
            string aoResource,
            float bumpScale = 0.80f,
            float occlusionStrength = 0.30f)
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

            WeatheredMaterialCache[name] = mat;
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
            tex.filterMode = FilterMode.Bilinear;
            tex.anisoLevel = 4;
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

        private static Texture2D BuildNormalMapFromHeight(float[] height, int size, string texName, float strength)
        {
            Texture2D normalTex = new Texture2D(size, size, TextureFormat.RGBA32, true, true);
            normalTex.name = texName;
            normalTex.wrapMode = TextureWrapMode.Repeat;
            normalTex.filterMode = FilterMode.Bilinear;

            Color[] np = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                int ym = (y - 1 + size) % size;
                int yp = (y + 1) % size;
                for (int x = 0; x < size; x++)
                {
                    int xm = (x - 1 + size) % size;
                    int xp = (x + 1) % size;

                    float dx = (height[y * size + xp] - height[y * size + xm]) * strength;
                    float dy = (height[yp * size + x] - height[ym * size + x]) * strength;
                    Vector3 n = new Vector3(-dx, -dy, 1f).normalized;
                    np[y * size + x] = new Color(n.x * 0.5f + 0.5f, n.y * 0.5f + 0.5f, n.z * 0.5f + 0.5f, 1f);
                }
            }
            normalTex.SetPixels(np);
            normalTex.Apply(true);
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
            for (int y = 0; y < size; y++)
            {
                int ym = (y - 1 + size) % size;
                int yp = (y + 1) % size;
                for (int x = 0; x < size; x++)
                {
                    int xm = (x - 1 + size) % size;
                    int xp = (x + 1) % size;
                    float sum =
                        src[y * size + x] * 4f +
                        (src[y * size + xm] + src[y * size + xp] + src[ym * size + x] + src[yp * size + x]) * 2f +
                        (src[ym * size + xm] + src[ym * size + xp] + src[yp * size + xm] + src[yp * size + xp]);
                    dst[y * size + x] = sum / 16f;
                }
            }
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
