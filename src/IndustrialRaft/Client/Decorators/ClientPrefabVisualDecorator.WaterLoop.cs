using System;
using System.Collections.Generic;
using IndustrialRaft.Machines;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Client.Decorators
{
    /// <summary>
    /// 淡水与液体闭环包建筑客户端视觉装饰：
    /// 1. 工业反渗透净水机（29045）：反渗透膜压力罐、高压增压泵、进出水口、可视化液位窗与状态指示灯；
    /// 2. 工业储水罐（29046）：立式碳钢缓冲罐、前后双标准蓝色水管法兰与大尺寸可视化液位窗（底部轴心向上升降）。
    /// </summary>
    public sealed partial class ClientPrefabVisualDecorator
    {
        private void DecorateIndustrialDesalinator(GameObject rootObj)
        {
            if (rootObj == null)
            {
                return;
            }

            IndustrialDesalinatorNode desalNode = rootObj.GetComponent<IndustrialDesalinatorNode>();
            if (desalNode == null)
            {
                return;
            }

            Transform visualRoot = EnsureVisualRoot(rootObj);
            visualRoot.localPosition = Vector3.zero;
            visualRoot.localRotation = Quaternion.identity;

            Texture2D aoOverlay = ProceduralAssetFactory.LoadBakedAoDetailTexture(
                "IndustrialRaft.Assets.industrial_desalinator_ao.png",
                "IR_Desalinator_ContactAO_Overlay",
                0.72f);

            Dictionary<string, Material> matMap = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);

            Material matFrame = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Desal_CastIron", new Color(0.20f, 0.22f, 0.25f, 1f), 0.72f, 0.46f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.42f, 701, 1.15f),
                aoOverlay);
            Material matVessel = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Desal_MembraneVessel", new Color(0.76f, 0.80f, 0.84f, 1f), 0.56f, 0.62f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.22f, 709, 1.20f),
                aoOverlay);
            Material matHull = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Desal_HullTeal", new Color(0.15f, 0.42f, 0.50f, 1f), 0.24f, 0.54f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.28f, 719, 1.15f),
                aoOverlay);
            Material matDark = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Desal_DarkHardware", new Color(0.14f, 0.16f, 0.19f, 1f), 0.65f, 0.44f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.34f, 727, 1.20f),
                aoOverlay);
            Material matPipeBlue = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Desal_WaterPipeBlue", new Color(0.18f, 0.48f, 0.68f, 1f), 0.26f, 0.58f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.26f, 733, 1.20f),
                aoOverlay);
            Material matIntakeSteel = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Desal_IntakeSteel", new Color(0.46f, 0.50f, 0.54f, 1f), 0.78f, 0.56f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.30f, 739, 1.20f),
                aoOverlay);
            Material matBrass = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Desal_Brass", new Color(0.80f, 0.62f, 0.24f, 1f), 0.86f, 0.70f,
                    ProceduralAssetFactory.WeatheringStyle.OxidizedCopper, 0.16f, 743, 1.30f),
                aoOverlay);
            Material matDial = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateSolidMaterial(
                    "IR_Desal_Dial", new Color(0.90f, 0.88f, 0.82f, 1f), 0.05f, 0.62f, Color.black),
                aoOverlay);
            Material matPaintRed = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Desal_PaintRed", new Color(0.78f, 0.16f, 0.14f, 1f), 0.18f, 0.56f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.18f, 745, 1.20f),
                aoOverlay);
            Material matPaintGreen = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Desal_PaintGreen", new Color(0.18f, 0.58f, 0.26f, 1f), 0.18f, 0.56f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.18f, 747, 1.20f),
                aoOverlay);
            Material matPaintYellow = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Desal_PaintYellow", new Color(0.86f, 0.66f, 0.14f, 1f), 0.16f, 0.54f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.22f, 749, 1.20f),
                aoOverlay);

            Material matLed = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_Desal_StatusLed", new Color(0.55f, 0.14f, 0.14f, 1f), 0.08f, 0.86f, new Color(0.20f, 0.04f, 0.04f, 1f));
            Material matWater = ProceduralAssetFactory.CreateTransparentMaterial(
                "IR_Desal_WaterFill", new Color(0.16f, 0.76f, 0.96f, 0.84f), 0.86f, new Color(0.04f, 0.26f, 0.38f, 1f));
            Material matGlass = ProceduralAssetFactory.CreateTransparentMaterial(
                "IR_Desal_SightGlassCover", new Color(0.82f, 0.94f, 0.98f, 0.22f), 0.92f, Color.black);
            Material matTermRed = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_Desal_RedTerminal", new Color(0.86f, 0.18f, 0.15f, 1f), 0.40f, 0.62f, Color.black);
            Material matTermBlue = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_Desal_BlueTerminal", new Color(0.16f, 0.44f, 0.88f, 1f), 0.40f, 0.62f, Color.black);

            matMap["Mat_CastIron"] = matFrame;
            matMap["Mat_MembraneVessel"] = matVessel;
            matMap["Mat_Hull"] = matHull;
            matMap["Mat_DarkHardware"] = matDark;
            matMap["Mat_WaterInletBlue"] = matPipeBlue;
            matMap["Mat_IntakeSteel"] = matIntakeSteel;
            matMap["Mat_Brass"] = matBrass;
            matMap["Mat_Dial"] = matDial;
            matMap["Mat_PaintRed"] = matPaintRed;
            matMap["Mat_PaintGreen"] = matPaintGreen;
            matMap["Mat_PaintYellow"] = matPaintYellow;
            matMap["Mat_StatusLed"] = matLed;
            matMap["Mat_WaterFill"] = matWater;
            matMap["Mat_SightGlass"] = matGlass;
            matMap["Mat_RedTerminal"] = matTermRed;
            matMap["Mat_BlueTerminal"] = matTermBlue;

            Dictionary<string, Renderer> parts = ObjMeshLoader.InstantiateParts(
                "IndustrialRaft.Assets.industrial_desalinator.obj",
                visualRoot,
                matMap,
                matFrame,
                true);

            Renderer tmpRend;
            if (parts.TryGetValue("Desal_StatusLed", out tmpRend) && tmpRend != null)
            {
                desalNode.statusLedRenderer = tmpRend;
            }
            if (parts.TryGetValue("Desal_PumpRotor", out tmpRend) && tmpRend != null)
            {
                RecenterMeshToLocalBounds(tmpRend);
                desalNode.pumpRotorTransform = tmpRend.transform;
            }
            if (parts.TryGetValue("Desal_WaterColumn", out tmpRend) && tmpRend != null)
            {
                RepivotMeshToBottomCenter(tmpRend);
                desalNode.waterLevelTransform = tmpRend.transform;
            }

            IndustrialInstrumentAnimator instAnim = rootObj.AddComponent<IndustrialInstrumentAnimator>();
            instAnim.BindFromManifestResource(
                "IndustrialRaft.Assets.industrial_desalinator_instruments.txt",
                visualRoot,
                parts,
                desalNode);
            desalNode.instrumentAnimator = instAnim;
        }

        private void DecorateWaterTank(GameObject rootObj)
        {
            if (rootObj == null)
            {
                return;
            }

            IndustrialWaterTankNode tankNode = rootObj.GetComponent<IndustrialWaterTankNode>();
            if (tankNode == null)
            {
                return;
            }

            Transform visualRoot = EnsureVisualRoot(rootObj);
            visualRoot.localPosition = Vector3.zero;
            visualRoot.localRotation = Quaternion.identity;

            Texture2D aoOverlay = ProceduralAssetFactory.LoadBakedAoDetailTexture(
                "IndustrialRaft.Assets.water_tank_ao.png",
                "IR_WaterTank_ContactAO_Overlay",
                0.72f);

            Dictionary<string, Material> matMap = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);

            Material matIron = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_WTank_CastIron", new Color(0.20f, 0.22f, 0.25f, 1f), 0.72f, 0.46f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.44f, 751, 1.15f),
                aoOverlay);
            Material matTankSteel = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_WTank_TankBody", new Color(0.32f, 0.46f, 0.56f, 1f), 0.36f, 0.52f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.32f, 757, 1.15f),
                aoOverlay);
            Material matTrimSteel = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_WTank_TrimSteel", new Color(0.62f, 0.66f, 0.70f, 1f), 0.76f, 0.58f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.24f, 761, 1.20f),
                aoOverlay);
            Material matDark = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_WTank_DarkHardware", new Color(0.14f, 0.16f, 0.19f, 1f), 0.64f, 0.44f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.36f, 769, 1.20f),
                aoOverlay);
            Material matPipeBlue = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_WTank_WaterInletBlue", new Color(0.18f, 0.48f, 0.68f, 1f), 0.26f, 0.58f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.26f, 773, 1.20f),
                aoOverlay);
            Material matBrass = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_WTank_Brass", new Color(0.80f, 0.62f, 0.24f, 1f), 0.86f, 0.70f,
                    ProceduralAssetFactory.WeatheringStyle.OxidizedCopper, 0.16f, 787, 1.30f),
                aoOverlay);
            Material matValveRed = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_WTank_ValveRed", new Color(0.78f, 0.16f, 0.14f, 1f), 0.18f, 0.56f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.18f, 797, 1.20f),
                aoOverlay);

            Material matWater = ProceduralAssetFactory.CreateTransparentMaterial(
                "IR_WTank_WaterFill", new Color(0.14f, 0.74f, 0.96f, 0.86f), 0.88f, new Color(0.05f, 0.28f, 0.42f, 1f));
            Material matGlass = ProceduralAssetFactory.CreateTransparentMaterial(
                "IR_WTank_SightGlassCover", new Color(0.84f, 0.95f, 0.99f, 0.20f), 0.94f, Color.black);

            matMap["Mat_CastIron"] = matIron;
            matMap["Mat_TankBody"] = matTankSteel;
            matMap["Mat_TrimSteel"] = matTrimSteel;
            matMap["Mat_DarkHardware"] = matDark;
            matMap["Mat_WaterInletBlue"] = matPipeBlue;
            matMap["Mat_Brass"] = matBrass;
            matMap["Mat_ValveRed"] = matValveRed;
            matMap["Mat_WaterFill"] = matWater;
            matMap["Mat_SightGlass"] = matGlass;

            Dictionary<string, Renderer> parts = ObjMeshLoader.InstantiateParts(
                "IndustrialRaft.Assets.water_tank.obj",
                visualRoot,
                matMap,
                matIron,
                true);

            Renderer tmpRend;
            if (parts.TryGetValue("WaterTank_WaterColumn", out tmpRend) && tmpRend != null)
            {
                RepivotMeshToBottomCenter(tmpRend);
                tankNode.waterLevelTransform = tmpRend.transform;
            }
        }

        /// <summary>
        /// 将液位柱网格的局部原点平移至底面中心 (center.x, min.y, center.z)，
        /// 确保按 localScale.y 缩放时液面严格从液位窗底部向上平滑升降。
        /// </summary>
        private static void RepivotMeshToBottomCenter(Renderer rend)
        {
            if (rend == null)
            {
                return;
            }
            MeshFilter mf = rend.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null)
            {
                return;
            }

            Mesh src = mf.sharedMesh;
            Bounds b = src.bounds;
            Vector3 pivot = new Vector3(b.center.x, b.min.y, b.center.z);
            Vector3[] verts = src.vertices;
            if (verts == null || verts.Length == 0)
            {
                return;
            }

            Mesh repivoted = UnityEngine.Object.Instantiate(src);
            repivoted.name = src.name + "_BottomPivot";
            for (int i = 0; i < verts.Length; i++)
            {
                verts[i] -= pivot;
            }
            repivoted.vertices = verts;
            repivoted.RecalculateBounds();
            mf.sharedMesh = repivoted;
            rend.transform.localPosition = pivot;
        }
    }
}
