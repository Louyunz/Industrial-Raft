using System;
using System.Collections.Generic;
using IndustrialRaft.Machines;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Client.Decorators
{
    public sealed partial class ClientPrefabVisualDecorator
    {
        private static void DecorateGeneEditor(GameObject rootObj)
        {
            GeneEditorNode node = rootObj.GetComponent<GeneEditorNode>();
            if (node == null)
            {
                return;
            }

            Transform visualRoot = EnsureVisualRoot(rootObj);
            visualRoot.localPosition = Vector3.zero;
            visualRoot.localRotation = Quaternion.identity;

            Texture2D aoOverlay = ProceduralAssetFactory.LoadBakedAoDetailTexture(
                "IndustrialRaft.Assets.gene_editor_ao.png",
                "IR_GeneEditor_AO",
                0.76f);

            // 11 套结构件材质（叠加 1024x1024 Contact AO）
            Material matIron = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Gene_CastIron", new Color(0.18f, 0.20f, 0.22f, 1f), 0.72f, 0.44f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.46f, 1601, 1.12f),
                aoOverlay);
            Material matHullTeal = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Gene_HullTeal", new Color(0.16f, 0.36f, 0.38f, 1f), 0.24f, 0.48f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.34f, 1607, 1.18f),
                aoOverlay);
            Material matCeramic = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Gene_LabCeramic", new Color(0.80f, 0.80f, 0.76f, 1f), 0.04f, 0.56f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredCeramic, 0.24f, 1613, 1.25f),
                aoOverlay);
            Material matWood = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Gene_WoodPlank", new Color(0.45f, 0.30f, 0.18f, 1f), 0.02f, 0.22f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredWood, 0.84f, 1619, 1.22f),
                aoOverlay);
            Material matSteel = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Gene_SteelBright", new Color(0.62f, 0.65f, 0.69f, 1f), 0.86f, 0.64f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.22f, 1627, 1.30f),
                aoOverlay);
            Material matCopper = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Gene_Copper", new Color(0.78f, 0.42f, 0.19f, 1f), 0.86f, 0.58f,
                    ProceduralAssetFactory.WeatheringStyle.OxidizedCopper, 0.28f, 1637, 1.32f),
                aoOverlay);
            Material matBrass = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Gene_Brass", new Color(0.72f, 0.55f, 0.24f, 1f), 0.82f, 0.56f,
                    ProceduralAssetFactory.WeatheringStyle.OxidizedCopper, 0.26f, 1657, 1.32f),
                aoOverlay);
            Material matRubber = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateSolidMaterial(
                    "IR_Gene_Rubber", new Color(0.11f, 0.12f, 0.13f, 1f), 0.02f, 0.22f, Color.black),
                aoOverlay);
            Material matHazard = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Gene_Hazard", new Color(0.84f, 0.60f, 0.14f, 1f), 0.12f, 0.38f,
                    ProceduralAssetFactory.WeatheringStyle.HazardStripes, 0.38f, 1663, 1.38f),
                aoOverlay);
            Material matPostRed = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateSolidMaterial(
                    "IR_Gene_PostRed", new Color(0.86f, 0.18f, 0.16f, 1f), 0.35f, 0.55f, Color.black),
                aoOverlay);
            Material matPostBlue = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateSolidMaterial(
                    "IR_Gene_PostBlue", new Color(0.16f, 0.46f, 0.90f, 1f), 0.35f, 0.55f, Color.black),
                aoOverlay);

            // 非 AO 动态/发光/透明/按钮材质
            Material matGlass = CreateTranslucentGlassMaterial("IR_Gene_ChamberGlass", new Color(0.72f, 0.95f, 0.92f, 0.22f));
            Material matScanLaser = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_Gene_ScanLaser", new Color(0.14f, 0.96f, 0.68f, 1f), 0.10f, 0.85f, new Color(0.12f, 0.86f, 0.58f, 1f));
            Material matReagent = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_Gene_ReagentGlow", new Color(0.18f, 0.88f, 0.64f, 1f), 0.06f, 0.78f, new Color(0.08f, 0.46f, 0.34f, 1f));
            Material matLed = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_Gene_Led", new Color(0.16f, 0.92f, 0.48f, 1f), 0.08f, 0.85f, new Color(0.12f, 0.72f, 0.36f, 1f));
            Material matScreenBg = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_Gene_ScreenBg", new Color(0.04f, 0.08f, 0.09f, 1f), 0.05f, 0.35f, Color.black);
            Material matDiskCart = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_Gene_DiskCart", new Color(0.18f, 0.44f, 0.46f, 1f), 0.28f, 0.52f,
                ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.22f, 1669, 1.25f);
            Material matBtnGreen = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_Gene_BtnGreen", new Color(0.16f, 0.64f, 0.34f, 1f), 0.32f, 0.42f,
                ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.28f, 1693, 1.20f);
            Material matBtnCyan = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_Gene_BtnCyan", new Color(0.16f, 0.58f, 0.66f, 1f), 0.32f, 0.42f,
                ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.28f, 1697, 1.20f);
            Material matBtnAmber = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_Gene_BtnAmber", new Color(0.76f, 0.54f, 0.16f, 1f), 0.42f, 0.44f,
                ProceduralAssetFactory.WeatheringStyle.OxidizedCopper, 0.28f, 1699, 1.20f);
            Material matBtnRed = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_Gene_BtnRed", new Color(0.68f, 0.18f, 0.15f, 1f), 0.34f, 0.38f,
                ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.32f, 1709, 1.20f);

            Dictionary<string, Material> matMap = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);
            matMap["Mat_CastIron"] = matIron;
            matMap["Mat_HullTeal"] = matHullTeal;
            matMap["Mat_LabCeramic"] = matCeramic;
            matMap["Mat_WoodPlank"] = matWood;
            matMap["Mat_SteelBright"] = matSteel;
            matMap["Mat_Copper"] = matCopper;
            matMap["Mat_Brass"] = matBrass;
            matMap["Mat_Rubber"] = matRubber;
            matMap["Mat_HazardYellow"] = matHazard;
            matMap["Mat_PostRed"] = matPostRed;
            matMap["Mat_PostBlue"] = matPostBlue;
            matMap["Mat_ChamberGlass"] = matGlass;
            matMap["Mat_ScanLaser"] = matScanLaser;
            matMap["Mat_ReagentGlow"] = matReagent;
            matMap["Mat_LedGreen"] = matLed;
            matMap["Mat_ScreenBg"] = matScreenBg;
            matMap["Mat_DiskCart"] = matDiskCart;
            matMap["Mat_BtnGreen"] = matBtnGreen;
            matMap["Mat_BtnCyan"] = matBtnCyan;
            matMap["Mat_BtnAmber"] = matBtnAmber;
            matMap["Mat_BtnRed"] = matBtnRed;

            Dictionary<string, Renderer> parts = ObjMeshLoader.InstantiateParts(
                "IndustrialRaft.Assets.gene_editor.obj",
                visualRoot,
                matMap,
                matIron,
                true);

            Renderer staticScreenQuad = null;
            foreach (KeyValuePair<string, Renderer> kv in parts)
            {
                string pname = kv.Key;
                Renderer rend = kv.Value;
                if (rend == null) continue;

                if (string.Equals(pname, "Chamber_ScanRing", StringComparison.OrdinalIgnoreCase))
                {
                    node.scanRingRenderer = rend;
                }
                else if (string.Equals(pname, "Status_Led", StringComparison.OrdinalIgnoreCase))
                {
                    node.statusLedRenderer = rend;
                }
                else if (string.Equals(pname, "Drive_Led", StringComparison.OrdinalIgnoreCase))
                {
                    node.diskLedRenderer = rend;
                }
                else if (string.Equals(pname, "Drive_DiskInserted", StringComparison.OrdinalIgnoreCase))
                {
                    node.diskInsertedTransform = rend.transform;
                }
                else if (string.Equals(pname, "Terminal_ScreenQuad", StringComparison.OrdinalIgnoreCase))
                {
                    staticScreenQuad = rend;
                }
            }

            if (staticScreenQuad != null)
            {
                staticScreenQuad.gameObject.SetActive(false);
            }

            // 独立挂载 Unity Quad 作为 3D 终端实时中文 LCD 屏（严格朝向 +Z 面向玩家）
            GameObject screenQuad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            screenQuad.name = "GeneEditor_LiveScreen";
            Collider qCol = screenQuad.GetComponent<Collider>();
            if (qCol != null) UnityEngine.Object.DestroyImmediate(qCol);
            screenQuad.transform.SetParent(visualRoot, false);
            screenQuad.transform.localPosition = new Vector3(0.56f, 1.385f, 0.168f);
            screenQuad.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            screenQuad.transform.localScale = new Vector3(0.46f, 0.32f, 1f);
            Renderer screenRend = screenQuad.GetComponent<Renderer>();
            if (screenRend != null)
            {
                Shader unlitShader = Shader.Find("Unlit/Texture");
                Material screenMat = unlitShader != null
                    ? new Material(unlitShader)
                    : ProceduralAssetFactory.CreateSolidMaterial("IR_Gene_LiveScreen", Color.white, 0f, 0.1f, Color.white);
                screenMat.name = "IR_Gene_LiveScreen";
                screenRend.sharedMaterial = screenMat;
                node.screenRenderer = screenRend;
            }
        }

        private static Material CreateTranslucentGlassMaterial(string name, Color tint)
        {
            Shader sh = Shader.Find("Standard");
            Material mat = sh != null ? new Material(sh) : ProceduralAssetFactory.CreateSolidMaterial(name, tint, 0f, 0.9f, Color.black);
            mat.name = name;
            mat.color = tint;
            if (sh != null)
            {
                mat.SetFloat("_Mode", 3f);
                mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                mat.SetInt("_ZWrite", 0);
                mat.DisableKeyword("_ALPHATEST_ON");
                mat.EnableKeyword("_ALPHABLEND_ON");
                mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
                mat.SetFloat("_Metallic", 0.05f);
                mat.SetFloat("_Glossiness", 0.92f);
                mat.renderQueue = 3000;
            }
            return mat;
        }
    }
}
