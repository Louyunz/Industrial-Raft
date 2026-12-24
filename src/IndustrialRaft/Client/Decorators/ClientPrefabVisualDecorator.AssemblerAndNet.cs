using IndustrialRaft.Machines;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Client.Decorators
{
    public sealed partial class ClientPrefabVisualDecorator
    {
        private void DecorateAutoAssembler(GameObject prefabRoot)
        {
            Transform vr = EnsureVisualRoot(prefabRoot);
            AutoAssemblerNode node = prefabRoot.GetComponent<AutoAssemblerNode>();

            Material matFrame = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_Assm_Frame", new Color(0.24f, 0.27f, 0.31f, 1f), 0.72f, 0.50f,
                ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.36f, 2949, 1.15f);
            Material matHull = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_Assm_Hull", new Color(0.21f, 0.38f, 0.44f, 1f), 0.26f, 0.52f,
                ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.30f, 2951, 1.20f);
            Material matSteel = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_Assm_Steel", new Color(0.56f, 0.60f, 0.65f, 1f), 0.84f, 0.64f,
                ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.20f, 2953, 1.25f);
            Material matHazard = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_Assm_Hazard", new Color(0.90f, 0.66f, 0.14f, 1f), 0.12f, 0.48f,
                ProceduralAssetFactory.WeatheringStyle.HazardStripes, 0.28f, 2957, 1.30f);
            Material matBtnPower = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_Assm_BtnPower", new Color(0.86f, 0.24f, 0.18f, 1f), 0.15f, 0.55f, new Color(0.18f, 0.03f, 0.02f, 1f));
            Material matBtnMode = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_Assm_BtnMode", new Color(0.22f, 0.68f, 0.90f, 1f), 0.15f, 0.55f, new Color(0.03f, 0.12f, 0.18f, 1f));
            Material matBtnPage = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_Assm_BtnPage", new Color(0.76f, 0.78f, 0.82f, 1f), 0.20f, 0.50f, Color.black);
            Material matLed = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_Assm_StatusLed", new Color(0.16f, 0.96f, 0.58f, 1f), 0.05f, 0.85f, new Color(0.16f, 0.96f, 0.58f, 1f) * 1.15f);
            Material matProgress = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_Assm_Progress", new Color(0.14f, 0.88f, 1.0f, 1f), 0.05f, 0.80f, new Color(0.14f, 0.88f, 1.0f, 1f) * 1.2f);
            Material matScreen = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_Assm_Screen", new Color(0.05f, 0.08f, 0.11f, 1f), 0.05f, 0.30f, Color.black);

            // 3×2 主底座与装配工作台
            CreateVisualPart("BaseSkid", PrimitiveType.Cube, vr,
                new Vector3(0f, 0.14f, 0f), new Vector3(4.30f, 0.24f, 2.84f), Quaternion.identity, matFrame);
            CreateVisualPart("MainBed", PrimitiveType.Cube, vr,
                new Vector3(-0.22f, 0.54f, 0f), new Vector3(3.68f, 0.56f, 2.50f), Quaternion.identity, matHull);
            CreateVisualPart("HazardTrimSide", PrimitiveType.Cube, vr,
                new Vector3(2.12f, 0.26f, 0f), new Vector3(0.08f, 0.10f, 2.74f), Quaternion.identity, matHazard);

            // 龙门立柱与顶部滑轨
            CreateVisualPart("GantryPillarL", PrimitiveType.Cube, vr,
                new Vector3(-1.86f, 1.32f, 0f), new Vector3(0.24f, 1.36f, 0.32f), Quaternion.identity, matFrame);
            CreateVisualPart("GantryPillarR", PrimitiveType.Cube, vr,
                new Vector3(1.42f, 1.32f, 0f), new Vector3(0.24f, 1.36f, 0.32f), Quaternion.identity, matFrame);
            CreateVisualPart("GantryBeam", PrimitiveType.Cube, vr,
                new Vector3(-0.22f, 1.94f, 0f), new Vector3(3.52f, 0.20f, 0.28f), Quaternion.identity, matSteel);

            // 运动龙门滑块与冲压装配臂（由 AutoAssemblerNode 驱动工作动画）
            GameObject gantryHead = CreateVisualPart("GantryHead", PrimitiveType.Cube, vr,
                new Vector3(-0.22f, 1.76f, 0f), new Vector3(0.46f, 0.24f, 0.38f), Quaternion.identity, matHazard);
            GameObject arm = CreateVisualPart("AssemblyArm", PrimitiveType.Cylinder, gantryHead.transform,
                new Vector3(0f, -0.34f, 0f), new Vector3(0.14f, 0.34f, 0.14f), Quaternion.identity, matSteel);

            // -Z 长边 4 路独立进料导槽（对齐 in_0..in_3）
            float[] inX = new float[] { -1.50f, -0.50f, 0.50f, 1.50f };
            for (int i = 0; i < inX.Length; i++)
            {
                CreateVisualPart("InPortChute_" + i, PrimitiveType.Cube, vr,
                    new Vector3(inX[i], 0.62f, -1.36f), new Vector3(0.76f, 0.22f, 0.30f), Quaternion.identity, matSteel);
            }

            // 对侧 +Z 长边中央成品出料导槽（对齐 main_out）
            CreateVisualPart("OutPortChute", PrimitiveType.Cube, vr,
                new Vector3(0f, 0.62f, 1.36f), new Vector3(0.76f, 0.22f, 0.30f), Quaternion.identity, matSteel);

            // +X 侧面控制台与 320×256 配方终端屏（朝向 +X 面向玩家）
            CreateVisualPart("SideConsole", PrimitiveType.Cube, vr,
                new Vector3(1.84f, 0.62f, 0f), new Vector3(0.36f, 0.72f, 2.66f), Quaternion.identity, matFrame);
            CreateVisualPart("ScreenBezel", PrimitiveType.Cube, vr,
                new Vector3(2.01f, 1.48f, 0f), new Vector3(0.08f, 1.06f, 1.30f), Quaternion.identity, matFrame);
            GameObject screenQuad = CreateVisualPart("RecipeScreenQuad", PrimitiveType.Quad, vr,
                new Vector3(2.06f, 1.48f, 0f), new Vector3(1.20f, 0.96f, 1f), Quaternion.Euler(0f, -90f, 0f), matScreen);

            // 进度条（旋转 -90° 保证 localScale.x 沿屏幕水平宽方向伸缩）与状态灯
            GameObject progressBar = CreateVisualPart("ProgressBar", PrimitiveType.Cube, vr,
                new Vector3(2.01f, 2.08f, 0f), new Vector3(1.16f, 0.06f, 0.06f), Quaternion.Euler(0f, -90f, 0f), matProgress);
            GameObject statusLed = CreateVisualPart("StatusLed", PrimitiveType.Sphere, vr,
                new Vector3(2.04f, 1.92f, 0.76f), new Vector3(0.11f, 0.11f, 0.11f), Quaternion.identity, matLed);

            // +X 侧面实体按键与左右投取料仓（与独立碰撞盒 1:1 对齐）
            CreateVisualPart("BtnPower", PrimitiveType.Cube, vr,
                new Vector3(2.08f, 1.04f, 0.54f), new Vector3(0.10f, 0.12f, 0.16f), Quaternion.identity, matBtnPower);
            CreateVisualPart("BtnMode", PrimitiveType.Cube, vr,
                new Vector3(2.08f, 1.04f, 0.24f), new Vector3(0.10f, 0.12f, 0.16f), Quaternion.identity, matBtnMode);
            CreateVisualPart("BtnPrev", PrimitiveType.Cube, vr,
                new Vector3(2.08f, 1.04f, -0.24f), new Vector3(0.10f, 0.12f, 0.16f), Quaternion.identity, matBtnPage);
            CreateVisualPart("BtnNext", PrimitiveType.Cube, vr,
                new Vector3(2.08f, 1.04f, -0.54f), new Vector3(0.10f, 0.12f, 0.16f), Quaternion.identity, matBtnPage);

            CreateVisualPart("InputBayBox", PrimitiveType.Cube, vr,
                new Vector3(1.98f, 0.92f, -1.02f), new Vector3(0.34f, 0.44f, 0.48f), Quaternion.identity, matHull);
            CreateVisualPart("OutputBayBox", PrimitiveType.Cube, vr,
                new Vector3(1.98f, 0.92f, 1.02f), new Vector3(0.34f, 0.44f, 0.48f), Quaternion.identity, matHull);

            if (node != null)
            {
                node.screenRenderer = screenQuad.GetComponent<Renderer>();
                node.statusLedRenderer = statusLed.GetComponent<Renderer>();
                node.gantryHeadTransform = gantryHead.transform;
                node.assemblyArmTransform = arm.transform;
                node.progressBarTransform = progressBar.transform;
            }
        }

        private void DecorateNetExtractor(GameObject prefabRoot)
        {
            Transform vr = EnsureVisualRoot(prefabRoot);
            NetExtractorNode node = prefabRoot.GetComponent<NetExtractorNode>();

            Material matFrame = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_NetExt_Frame", new Color(0.24f, 0.27f, 0.31f, 1f), 0.72f, 0.50f,
                ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.36f, 2961, 1.15f);
            Material matHull = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_NetExt_Hull", new Color(0.18f, 0.44f, 0.48f, 1f), 0.24f, 0.54f,
                ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.28f, 2963, 1.20f);
            Material matSteel = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_NetExt_Steel", new Color(0.60f, 0.64f, 0.68f, 1f), 0.85f, 0.65f,
                ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.18f, 2969, 1.25f);
            Material matHazard = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_NetExt_Hazard", new Color(0.90f, 0.66f, 0.14f, 1f), 0.12f, 0.48f,
                ProceduralAssetFactory.WeatheringStyle.HazardStripes, 0.28f, 2971, 1.30f);
            Material matFilter = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_NetExt_FilterBox", new Color(0.14f, 0.62f, 0.74f, 1f), 0.25f, 0.60f, new Color(0.02f, 0.10f, 0.14f, 1f));
            Material matBtnPower = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_NetExt_BtnPower", new Color(0.86f, 0.24f, 0.18f, 1f), 0.15f, 0.55f, new Color(0.18f, 0.03f, 0.02f, 1f));
            Material matLed = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_NetExt_StatusLed", new Color(0.14f, 0.96f, 0.58f, 1f), 0.05f, 0.85f, new Color(0.14f, 0.96f, 0.58f, 1f) * 1.2f);
            Material matFilterLed = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_NetExt_FilterLed", new Color(0.16f, 0.22f, 0.26f, 1f), 0.05f, 0.80f, Color.black);

            // 1×1 主底座与机身
            CreateVisualPart("BaseSkid", PrimitiveType.Cube, vr,
                new Vector3(0f, 0.14f, 0f), new Vector3(1.26f, 0.22f, 1.24f), Quaternion.identity, matFrame);
            CreateVisualPart("BodyHull", PrimitiveType.Cube, vr,
                new Vector3(0f, 0.66f, 0.05f), new Vector3(1.12f, 0.84f, 1.04f), Quaternion.identity, matHull);
            CreateVisualPart("HazardStripeRear", PrimitiveType.Cube, vr,
                new Vector3(0f, 0.28f, -0.50f), new Vector3(1.16f, 0.10f, 0.08f), Quaternion.identity, matHazard);

            // 前置 +Z 传送带出料导槽（对齐 main_out Y=0.65m）
            CreateVisualPart("OutPortChute", PrimitiveType.Cube, vr,
                new Vector3(0f, 0.62f, 0.64f), new Vector3(0.76f, 0.22f, 0.24f), Quaternion.identity, matSteel);

            // 顶部单物品过滤盒与过滤灯
            CreateVisualPart("FilterBoxVisual", PrimitiveType.Cube, vr,
                new Vector3(0f, 1.20f, 0.10f), new Vector3(0.38f, 0.24f, 0.38f), Quaternion.identity, matFilter);
            GameObject filterLed = CreateVisualPart("FilterLed", PrimitiveType.Sphere, vr,
                new Vector3(0.18f, 1.26f, 0.28f), new Vector3(0.07f, 0.07f, 0.07f), Quaternion.identity, matFilterLed);

            // 独立电源键、状态灯与左前取料口盖
            CreateVisualPart("PowerBtnVisual", PrimitiveType.Cube, vr,
                new Vector3(0.48f, 0.98f, 0.55f), new Vector3(0.16f, 0.16f, 0.10f), Quaternion.identity, matBtnPower);
            GameObject statusLed = CreateVisualPart("StatusLed", PrimitiveType.Sphere, vr,
                new Vector3(0.48f, 1.14f, 0.52f), new Vector3(0.09f, 0.09f, 0.09f), Quaternion.identity, matLed);
            CreateVisualPart("OutputHatchVisual", PrimitiveType.Cube, vr,
                new Vector3(-0.42f, 0.92f, 0.54f), new Vector3(0.30f, 0.24f, 0.12f), Quaternion.identity, matSteel);

            // 后伸式扫掠抓取臂（朝向 -Z 伸向后方 1×3 收集网，由 NetExtractorNode 驱动扫掠动画）
            GameObject pivotObj = new GameObject("SweepArmPivot");
            pivotObj.transform.SetParent(vr, false);
            pivotObj.transform.localPosition = new Vector3(0f, 0.98f, -0.44f);
            pivotObj.transform.localRotation = Quaternion.identity;

            CreateVisualPart("ArmTurret", PrimitiveType.Cylinder, pivotObj.transform,
                Vector3.zero, new Vector3(0.24f, 0.14f, 0.24f), Quaternion.identity, matFrame);
            CreateVisualPart("ArmBoom", PrimitiveType.Cube, pivotObj.transform,
                new Vector3(0f, 0.04f, -0.34f), new Vector3(0.14f, 0.12f, 0.68f), Quaternion.identity, matSteel);

            GameObject headObj = new GameObject("GrabberHead");
            headObj.transform.SetParent(pivotObj.transform, false);
            headObj.transform.localPosition = new Vector3(0f, -0.10f, -0.58f);
            headObj.transform.localRotation = Quaternion.identity;

            CreateVisualPart("GrabberShaft", PrimitiveType.Cylinder, headObj.transform,
                new Vector3(0f, 0.04f, 0f), new Vector3(0.09f, 0.14f, 0.09f), Quaternion.identity, matSteel);
            CreateVisualPart("GrabberClawL", PrimitiveType.Cube, headObj.transform,
                new Vector3(-0.10f, -0.10f, 0f), new Vector3(0.05f, 0.18f, 0.14f), Quaternion.Euler(0f, 0f, -18f), matHazard);
            CreateVisualPart("GrabberClawR", PrimitiveType.Cube, headObj.transform,
                new Vector3(0.10f, -0.10f, 0f), new Vector3(0.05f, 0.18f, 0.14f), Quaternion.Euler(0f, 0f, 18f), matHazard);

            if (node != null)
            {
                node.sweepArmPivot = pivotObj.transform;
                node.grabberHead = headObj.transform;
                node.statusLedRenderer = statusLed.GetComponent<Renderer>();
                node.filterLedRenderer = filterLed.GetComponent<Renderer>();
            }
        }
    }
}
