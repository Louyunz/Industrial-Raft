using System;
using System.Collections.Generic;
using IndustrialRaft.Machines.Architecture;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Client.Decorators
{
    /// <summary>
    /// 建筑结构件（矮斜甲板双开门 / 斜甲板双开门）客户端视觉装饰：
    /// 1. 缓存原版木门 FMOD 音效；
    /// 2. 加载分材质双 UV PBR + 1024×1024 Cycles 接触 AO 网格（使用无盐渍泛白、无假板缝的原版木质屋顶校色木纹）；
    /// 3. 将 LeftLeaf_* 与 RightLeaf_* 活动门扇子网格重挂至对应铰链枢轴。
    /// </summary>
    public sealed partial class ClientPrefabVisualDecorator
    {
        private static readonly Dictionary<string, Texture2D> RoofWoodTextureCache =
            new Dictionary<string, Texture2D>(StringComparer.OrdinalIgnoreCase);

        private static readonly Dictionary<string, Material> RoofWoodMaterialCache =
            new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);

        private void DecorateSlopedRoofDoor(GameObject rootObj, List<Item_Base> allItems, bool isTall)
        {
            if (rootObj == null)
            {
                return;
            }

            SlopedRoofDoorNode.CacheVanillaDoorSounds(allItems);

            Transform visualRoot = EnsureVisualRoot(rootObj);
            visualRoot.localPosition = Vector3.zero;
            visualRoot.localRotation = Quaternion.identity;

            string objResource = isTall
                ? "IndustrialRaft.Assets.sloped_roof_door_tall.obj"
                : "IndustrialRaft.Assets.sloped_roof_door.obj";
            string aoResource = isTall
                ? "IndustrialRaft.Assets.sloped_roof_door_tall_ao.png"
                : "IndustrialRaft.Assets.sloped_roof_door_ao.png";
            string aoTexName = isTall ? "IR_SlopedRoofDoorTall_AO" : "IR_SlopedRoofDoor_AO";

            Texture2D aoOverlay = ProceduralAssetFactory.LoadBakedAoDetailTexture(aoResource, aoTexName, 0.45f);

            // 直接按同光照下原版木质屋顶像素校色：禁用 WeatheredWood 的 saltBleach 泛白灰渍与假板缝线条
            Material matWoodTrim = CreateVanillaMatchedRoofWoodMaterial(
                "IR_SlopedDoor_WoodTrim",
                new Color(0.56f, 0.32f, 0.12f, 1f),
                0.08f,
                911,
                aoOverlay);
            Material matWoodShingle = CreateVanillaMatchedRoofWoodMaterial(
                "IR_SlopedDoor_WoodShingle",
                new Color(0.75f, 0.50f, 0.16f, 1f),
                0.09f,
                919,
                aoOverlay);
            Material matWoodBase = CreateVanillaMatchedRoofWoodMaterial(
                "IR_SlopedDoor_WoodBasePlank",
                new Color(0.45f, 0.36f, 0.15f, 1f),
                0.08f,
                929,
                aoOverlay);
            Material matCastIron = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_SlopedDoor_CastIron", new Color(0.19f, 0.20f, 0.22f, 1f), 0.76f, 0.48f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.38f, 937, 1.25f),
                aoOverlay);
            Material matBrass = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_SlopedDoor_Brass", new Color(0.82f, 0.64f, 0.26f, 1f), 0.88f, 0.72f,
                    ProceduralAssetFactory.WeatheringStyle.OxidizedCopper, 0.16f, 941, 1.25f),
                aoOverlay);

            Dictionary<string, Material> matMap = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);
            matMap["Mat_WoodTrim"] = matWoodTrim;
            matMap["Mat_WoodTrim_Leaf"] = matWoodTrim;
            matMap["Mat_WoodShingle_Leaf"] = matWoodShingle;
            matMap["Mat_WoodBasePlank_Leaf"] = matWoodBase;
            matMap["Mat_CastIron"] = matCastIron;
            matMap["Mat_CastIron_Leaf"] = matCastIron;
            matMap["Mat_Brass_Leaf"] = matBrass;

            Dictionary<string, Renderer> parts = ObjMeshLoader.InstantiateParts(
                objResource, visualRoot, matMap, matWoodTrim, true);

            Transform leftPivot = rootObj.transform.Find("LeftHingePivot");
            Transform rightPivot = rootObj.transform.Find("RightHingePivot");

            foreach (KeyValuePair<string, Renderer> kv in parts)
            {
                if (kv.Value == null) continue;
                string partName = kv.Key ?? string.Empty;
                if (leftPivot != null && partName.StartsWith("LeftLeaf_", StringComparison.OrdinalIgnoreCase))
                {
                    kv.Value.transform.SetParent(leftPivot, true);
                }
                else if (rightPivot != null && partName.StartsWith("RightLeaf_", StringComparison.OrdinalIgnoreCase))
                {
                    kv.Value.transform.SetParent(rightPivot, true);
                }
            }
        }

        private static Material CreateVanillaMatchedRoofWoodMaterial(
            string name,
            Color baseColor,
            float grainContrast,
            int seed,
            Texture2D aoOverlay)
        {
            string aoKey = aoOverlay != null ? aoOverlay.name : "none";
            string matKey = name + "|" + aoKey;
            Material cachedMat;
            if (RoofWoodMaterialCache.TryGetValue(matKey, out cachedMat) && cachedMat != null)
            {
                return cachedMat;
            }

            Texture2D woodTex;
            if (!RoofWoodTextureCache.TryGetValue(name, out woodTex) || woodTex == null)
            {
                const int size = 256;
                Color32[] pixels = new Color32[size * size];
                float phaseA = (seed % 97) * 0.0647f;
                float phaseB = ((seed * 7) % 131) * 0.0480f;

                for (int y = 0; y < size; y++)
                {
                    float v = y / (float)size;
                    float warp = Mathf.Sin(v * Mathf.PI * 2f + phaseA) * 0.16f
                               + Mathf.Sin(v * Mathf.PI * 6f + phaseB) * 0.05f;
                    for (int x = 0; x < size; x++)
                    {
                        float u = x / (float)size;
                        float fine = TileableGrainWave(u + warp * 0.15f, v, 8f, 2f, seed + 13);
                        float mid = TileableGrainWave(u + warp * 0.25f, v, 3f, 1f, seed + 37);
                        float coarse = TileableGrainWave(u, v, 1f, 1f, seed + 71);
                        float streak = (fine * 0.45f + mid * 0.35f + coarse * 0.20f) - 0.5f;

                        // 纯同色相暖木纹明暗起伏（不混入灰白盐渍，不降低 R/B 饱和比）
                        float shade = 1.0f + streak * grainContrast * 2.0f;
                        float r = Mathf.Clamp01(baseColor.r * shade);
                        float g = Mathf.Clamp01(baseColor.g * (shade - (shade < 1f ? (1f - shade) * 0.10f : 0f)));
                        float b = Mathf.Clamp01(baseColor.b * (shade - (shade < 1f ? (1f - shade) * 0.18f : 0f)));

                        pixels[y * size + x] = new Color32(
                            (byte)Mathf.RoundToInt(r * 255f),
                            (byte)Mathf.RoundToInt(g * 255f),
                            (byte)Mathf.RoundToInt(b * 255f),
                            255);
                    }
                }

                woodTex = new Texture2D(size, size, TextureFormat.RGBA32, true);
                woodTex.name = name + "_Albedo";
                woodTex.wrapMode = TextureWrapMode.Repeat;
                woodTex.filterMode = FilterMode.Trilinear;
                woodTex.anisoLevel = 8;
                woodTex.SetPixels32(pixels);
                woodTex.Apply(true, true);
                RoofWoodTextureCache[name] = woodTex;
            }

            Material mat = new Material(ProceduralAssetFactory.GetWeatheredLitShader());
            mat.name = name + "_" + aoKey;
            mat.color = Color.white;
            if (mat.HasProperty("_Metallic"))
            {
                mat.SetFloat("_Metallic", 0.0f);
            }
            if (mat.HasProperty("_Glossiness"))
            {
                mat.SetFloat("_Glossiness", 0.14f);
            }
            mat.mainTexture = woodTex;
            mat.mainTextureScale = new Vector2(1.15f, 1.15f);

            ProceduralAssetFactory.ApplyBakedAoOverlay(mat, aoOverlay);
            RoofWoodMaterialCache[matKey] = mat;
            return mat;
        }

        private static float TileableGrainWave(float u, float v, float freqU, float freqV, int seed)
        {
            float p1 = (seed % 53) * 0.118f;
            float p2 = ((seed * 11) % 89) * 0.0706f;
            float a = Mathf.Sin((u * freqU * Mathf.PI * 2f) + p1 + Mathf.Sin(v * freqV * Mathf.PI * 2f + p2) * 0.85f);
            float b = Mathf.Cos((u * freqU * 2f * Mathf.PI * 2f) + p2) * 0.35f;
            return Mathf.Clamp01(0.5f + (a * 0.38f + b * 0.20f));
        }
    }
}
