using System;
using System.Collections.Generic;
using IndustrialRaft.Machines;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Client.Decorators
{
    public sealed partial class ClientPrefabVisualDecorator
    {
        private const string AutoAssemblerObjResource = "IndustrialRaft.Assets.auto_assembler.obj";
        private const string AutoAssemblerAoResource = "IndustrialRaft.Assets.auto_assembler_ao.png";

        private const string NetExtractorObjResource = "IndustrialRaft.Assets.net_extractor.obj";
        private const string NetExtractorAoResource = "IndustrialRaft.Assets.net_extractor_ao.png";

        // =========================================================================
        // 工业自动组装机 (AutoAssembler, 3×2)
        // =========================================================================
        private void DecorateAutoAssembler(GameObject prefabRoot)
        {
            Transform vr = EnsureVisualRoot(prefabRoot);
            vr.localPosition = Vector3.zero;
            vr.localRotation = Quaternion.identity;

            AutoAssemblerNode node = prefabRoot.GetComponent<AutoAssemblerNode>();
            if (AssetResourceLoader.Exists(AutoAssemblerObjResource))
            {
                DecorateAutoAssemblerFromObj(vr, node);
            }
            else
            {
                DecorateAutoAssemblerPlaceholder(vr, node);
            }
        }

        private static void DecorateAutoAssemblerFromObj(Transform vr, AutoAssemblerNode node)
        {
            Texture2D aoOverlay = AssetResourceLoader.Exists(AutoAssemblerAoResource)
                ? ProceduralAssetFactory.LoadBakedAoDetailTexture(AutoAssemblerAoResource, "IR_AutoAssembler_AO", 0.74f)
                : null;

            // Baked Contact AO materials (ObjMeshLoader builds TileableUv0Mesh: UV0 = world box, UV1 = AO atlas)
            Material matIron = WrapOptionalAo(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Assm_CastIron", new Color(0.20f, 0.22f, 0.26f, 1f), 0.74f, 0.48f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.40f, 2949, 1.15f),
                aoOverlay);
            Material matSteel = WrapOptionalAo(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Assm_Steel", new Color(0.50f, 0.54f, 0.58f, 1f), 0.82f, 0.62f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.24f, 2953, 1.25f),
                aoOverlay);
            Material matHull = WrapOptionalAo(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Assm_Hull", new Color(0.18f, 0.37f, 0.42f, 1f), 0.22f, 0.54f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.28f, 2951, 1.20f),
                aoOverlay);
            Material matAccent = WrapOptionalAo(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Assm_RustOrange", new Color(0.68f, 0.29f, 0.14f, 1f), 0.16f, 0.52f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.32f, 2955, 1.20f),
                aoOverlay);
            Material matWood = WrapOptionalAo(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Assm_Driftwood", new Color(0.48f, 0.33f, 0.19f, 1f), 0.02f, 0.18f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredWood, 0.86f, 2959, 1.20f),
                aoOverlay);
            Material matHazard = WrapOptionalAo(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Assm_Hazard", new Color(0.88f, 0.65f, 0.12f, 1f), 0.12f, 0.48f,
                    ProceduralAssetFactory.WeatheringStyle.HazardStripes, 0.28f, 2957, 1.35f),
                aoOverlay);
            Material matBrass = WrapOptionalAo(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Assm_Brass", new Color(0.80f, 0.62f, 0.24f, 1f), 0.88f, 0.70f,
                    ProceduralAssetFactory.WeatheringStyle.OxidizedCopper, 0.16f, 2963, 1.35f),
                aoOverlay);
            Material matDark = WrapOptionalAo(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Assm_DarkConsole", new Color(0.13f, 0.15f, 0.18f, 1f), 0.24f, 0.50f,
                    ProceduralAssetFactory.WeatheringStyle.DarkConsole, 0.26f, 2965, 1.30f),
                aoOverlay);
            Material matRubber = WrapOptionalAo(
                ProceduralAssetFactory.CreateSolidMaterial(
                    "IR_Assm_Rubber", new Color(0.11f, 0.12f, 0.13f, 1f), 0.02f, 0.20f, Color.black),
                aoOverlay);
            Material matDial = WrapOptionalAo(
                ProceduralAssetFactory.CreateSolidMaterial(
                    "IR_Assm_Dial", new Color(0.86f, 0.83f, 0.74f, 1f), 0.02f, 0.74f, Color.black),
                aoOverlay);
            Material matChrome = WrapOptionalAo(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Assm_Chrome", new Color(0.76f, 0.80f, 0.85f, 1f), 0.92f, 0.78f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.10f, 2967, 1.40f),
                aoOverlay);
            Material matFlywheel = WrapOptionalAo(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Assm_FlywheelRed", new Color(0.64f, 0.18f, 0.14f, 1f), 0.20f, 0.54f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.28f, 2969, 1.25f),
                aoOverlay);

            // Unbaked / Dynamic materials (NO AO overlay -> preserves raw OBJ UV0!)
            Material matScreen = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_Assm_Screen", new Color(0.05f, 0.08f, 0.11f, 1f), 0.04f, 0.30f, Color.black);
            Material matProgress = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_Assm_Progress", new Color(0.14f, 0.88f, 1.0f, 1f), 0.05f, 0.80f, new Color(0.14f, 0.88f, 1.0f, 1f) * 1.2f);
            Material matLed = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_Assm_StatusLed", new Color(0.16f, 0.96f, 0.58f, 1f), 0.05f, 0.85f, new Color(0.16f, 0.96f, 0.58f, 1f) * 1.15f);
            Material matWorkGlow = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_Assm_WorkGlow", new Color(0.14f, 0.22f, 0.26f, 1f), 0.05f, 0.85f, Color.black);
            Material matBtnPower = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_Assm_BtnPower", new Color(0.86f, 0.22f, 0.16f, 1f), 0.18f, 0.58f, new Color(0.18f, 0.03f, 0.02f, 1f));
            Material matBtnMode = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_Assm_BtnMode", new Color(0.20f, 0.68f, 0.92f, 1f), 0.18f, 0.58f, new Color(0.03f, 0.12f, 0.18f, 1f));
            Material matBtnPage = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_Assm_BtnPage", new Color(0.76f, 0.80f, 0.84f, 1f), 0.42f, 0.62f, Color.black);
            Material matRed = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_Assm_RedTerm", new Color(0.86f, 0.18f, 0.15f, 1f), 0.38f, 0.60f, Color.black);
            Material matBlue = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_Assm_BlueTerm", new Color(0.16f, 0.44f, 0.88f, 1f), 0.38f, 0.60f, Color.black);

            Dictionary<string, Material> matMap = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);
            matMap["Mat_CastIron"] = matIron;
            matMap["Mat_MovingIron"] = matIron;
            matMap["Mat_WeatheredSteel"] = matSteel;
            matMap["Mat_AssemblerHull"] = matHull;
            matMap["Mat_RustOrange"] = matAccent;
            matMap["Mat_Driftwood"] = matWood;
            matMap["Mat_HazardYellow"] = matHazard;
            matMap["Mat_MovingHazard"] = matHazard;
            matMap["Mat_Brass"] = matBrass;
            matMap["Mat_DarkConsole"] = matDark;
            matMap["Mat_Rubber"] = matRubber;
            matMap["Mat_InstrumentDial"] = matDial;
            matMap["Mat_ChromeRod"] = matChrome;
            matMap["Mat_FlywheelRed"] = matFlywheel;
            matMap["Mat_RecipeScreen"] = matScreen;
            matMap["Mat_ProgressBar"] = matProgress;
            matMap["Mat_StatusLed"] = matLed;
            matMap["Mat_WorkGlow"] = matWorkGlow;
            matMap["Mat_BtnPower"] = matBtnPower;
            matMap["Mat_BtnMode"] = matBtnMode;
            matMap["Mat_BtnPage"] = matBtnPage;
            matMap["Mat_RedTerminal"] = matRed;
            matMap["Mat_BlueTerminal"] = matBlue;

            Dictionary<string, Renderer> parts = ObjMeshLoader.InstantiateParts(
                AutoAssemblerObjResource,
                vr,
                matMap,
                matIron,
                aoOverlay != null);

            Renderer tmpRend;

            // 1. 龙门滑块枢轴 (GantryHeadPivot) at Unity (-0.22, 1.82, -0.08)
            GameObject gantryPivot = new GameObject("GantryHeadPivot");
            gantryPivot.transform.SetParent(vr, false);
            gantryPivot.transform.localPosition = new Vector3(-0.22f, 1.82f, -0.08f);
            gantryPivot.transform.localRotation = Quaternion.identity;
            if (parts.TryGetValue("Assm_GantryHead", out tmpRend) && tmpRend != null)
            {
                tmpRend.transform.SetParent(gantryPivot.transform, false);
                tmpRend.transform.localPosition = new Vector3(0.22f, -1.82f, 0.08f);
            }

            // 2. 垂直冲压/装配臂枢轴 (AssemblyArmPivot) under GantryHeadPivot -> Unity (-0.22, 1.54, -0.08)
            GameObject armPivot = new GameObject("AssemblyArmPivot");
            armPivot.transform.SetParent(gantryPivot.transform, false);
            armPivot.transform.localPosition = new Vector3(0f, -0.28f, 0f);
            armPivot.transform.localRotation = Quaternion.identity;
            if (parts.TryGetValue("Assm_AssemblyArm", out tmpRend) && tmpRend != null)
            {
                tmpRend.transform.SetParent(armPivot.transform, false);
                tmpRend.transform.localPosition = new Vector3(0.22f, -1.54f, 0.08f);
            }

            // 3. 高速旋转加工主轴枢轴 (ToolSpindlePivot) under AssemblyArmPivot -> Unity (-0.22, 1.18, -0.08)
            GameObject spindlePivot = new GameObject("ToolSpindlePivot");
            spindlePivot.transform.SetParent(armPivot.transform, false);
            spindlePivot.transform.localPosition = new Vector3(0f, -0.36f, 0f);
            spindlePivot.transform.localRotation = Quaternion.identity;
            if (parts.TryGetValue("Assm_ToolSpindle", out tmpRend) && tmpRend != null)
            {
                tmpRend.transform.SetParent(spindlePivot.transform, false);
                tmpRend.transform.localPosition = new Vector3(0.22f, -1.18f, 0.08f);
            }
            Renderer workTipRend = null;
            if (parts.TryGetValue("Assm_WorkTipGlow", out tmpRend) && tmpRend != null)
            {
                tmpRend.transform.SetParent(spindlePivot.transform, false);
                tmpRend.transform.localPosition = new Vector3(0.22f, -1.18f, 0.08f);
                workTipRend = tmpRend;
            }

            // 4. 冲压/焊接加工火花点光源 (挂载在 AssemblyArmPivot 下方，空闲关闭，无阴影)
            GameObject sparkLightObj = new GameObject("WorkSparkLight");
            sparkLightObj.transform.SetParent(armPivot.transform, false);
            sparkLightObj.transform.localPosition = new Vector3(0f, -0.50f, 0f);
            Light workLight = sparkLightObj.AddComponent<Light>();
            workLight.type = LightType.Point;
            workLight.range = 3.2f;
            workLight.intensity = 0f;
            workLight.color = new Color(0.32f, 0.88f, 1.0f);
            workLight.shadows = LightShadows.None;
            workLight.enabled = false;

            // 5. 侧置电机皮带驱动飞轮枢轴 (DriveFlywheelPivot) at Unity (-1.94, 0.86, +0.46)
            GameObject flywheelPivot = new GameObject("DriveFlywheelPivot");
            flywheelPivot.transform.SetParent(vr, false);
            flywheelPivot.transform.localPosition = new Vector3(-1.94f, 0.86f, 0.46f);
            flywheelPivot.transform.localRotation = Quaternion.identity;
            if (parts.TryGetValue("Assm_DriveFlywheel", out tmpRend) && tmpRend != null)
            {
                tmpRend.transform.SetParent(flywheelPivot.transform, false);
                tmpRend.transform.localPosition = new Vector3(1.94f, -0.86f, -0.46f);
            }

            // 6. 左侧锚点进度条枢轴 (ProgressBarPivot): 锚定屏幕左端 (-Z)，localScale.x 沿屏幕水平宽从左向右伸缩
            GameObject progPivot = new GameObject("ProgressBarPivot");
            progPivot.transform.SetParent(vr, false);
            progPivot.transform.localPosition = new Vector3(2.035f, 2.09f, -0.56f);
            progPivot.transform.localRotation = Quaternion.Euler(0f, -90f, 0f);
            if (parts.TryGetValue("Assm_ProgressBar", out tmpRend) && tmpRend != null)
            {
                tmpRend.transform.SetParent(progPivot.transform, false);
                tmpRend.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
                tmpRend.transform.localPosition = new Vector3(0.56f, -2.09f, 2.035f);
            }

            // 7. 绑定节点视觉引用
            Renderer screenRend = null;
            parts.TryGetValue("Assm_RecipeScreen", out screenRend);
            if (screenRend == null)
            {
                GameObject fallbackQuad = CreateVisualPart("RecipeScreenQuad", PrimitiveType.Quad, vr,
                    new Vector3(2.06f, 1.48f, 0f), new Vector3(1.20f, 0.96f, 1f), Quaternion.Euler(0f, -90f, 0f), matScreen);
                screenRend = fallbackQuad.GetComponent<Renderer>();
            }

            Renderer statusLedRend = null;
            parts.TryGetValue("Assm_StatusLed", out statusLedRend);

            if (node != null)
            {
                node.screenRenderer = screenRend;
                node.statusLedRenderer = statusLedRend;
                node.gantryHeadTransform = gantryPivot.transform;
                node.assemblyArmTransform = armPivot.transform;
                node.toolSpindleTransform = spindlePivot.transform;
                node.driveFlywheelTransform = flywheelPivot.transform;
                node.progressBarTransform = progPivot.transform;
                node.workTipGlowRenderer = workTipRend;
                node.workLight = workLight;
            }
        }

        private static void DecorateAutoAssemblerPlaceholder(Transform vr, AutoAssemblerNode node)
        {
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

            CreateVisualPart("BaseSkid", PrimitiveType.Cube, vr,
                new Vector3(0f, 0.14f, 0f), new Vector3(4.30f, 0.24f, 2.84f), Quaternion.identity, matFrame);
            CreateVisualPart("MainBed", PrimitiveType.Cube, vr,
                new Vector3(-0.22f, 0.54f, 0f), new Vector3(3.68f, 0.56f, 2.50f), Quaternion.identity, matHull);
            CreateVisualPart("GantryPillarL", PrimitiveType.Cube, vr,
                new Vector3(-1.86f, 1.32f, 0f), new Vector3(0.24f, 1.36f, 0.32f), Quaternion.identity, matFrame);
            CreateVisualPart("GantryPillarR", PrimitiveType.Cube, vr,
                new Vector3(1.42f, 1.32f, 0f), new Vector3(0.24f, 1.36f, 0.32f), Quaternion.identity, matFrame);
            CreateVisualPart("GantryBeam", PrimitiveType.Cube, vr,
                new Vector3(-0.22f, 1.94f, 0f), new Vector3(3.52f, 0.20f, 0.28f), Quaternion.identity, matSteel);

            GameObject gantryHead = CreateVisualPart("GantryHead", PrimitiveType.Cube, vr,
                new Vector3(-0.22f, 1.76f, 0f), new Vector3(0.46f, 0.24f, 0.38f), Quaternion.identity, matHazard);
            GameObject arm = CreateVisualPart("AssemblyArm", PrimitiveType.Cylinder, gantryHead.transform,
                new Vector3(0f, -0.34f, 0f), new Vector3(0.14f, 0.34f, 0.14f), Quaternion.identity, matSteel);

            GameObject screenQuad = CreateVisualPart("RecipeScreenQuad", PrimitiveType.Quad, vr,
                new Vector3(2.06f, 1.48f, 0f), new Vector3(1.20f, 0.96f, 1f), Quaternion.Euler(0f, -90f, 0f), matScreen);
            GameObject progressBar = CreateVisualPart("ProgressBar", PrimitiveType.Cube, vr,
                new Vector3(2.01f, 2.08f, 0f), new Vector3(1.16f, 0.06f, 0.06f), Quaternion.Euler(0f, -90f, 0f), matProgress);
            GameObject statusLed = CreateVisualPart("StatusLed", PrimitiveType.Sphere, vr,
                new Vector3(2.04f, 1.92f, 0.76f), new Vector3(0.11f, 0.11f, 0.11f), Quaternion.identity, matLed);

            CreateVisualPart("BtnPower", PrimitiveType.Cube, vr,
                new Vector3(2.08f, 1.04f, 0.54f), new Vector3(0.10f, 0.12f, 0.16f), Quaternion.identity, matBtnPower);
            CreateVisualPart("BtnMode", PrimitiveType.Cube, vr,
                new Vector3(2.08f, 1.04f, 0.24f), new Vector3(0.10f, 0.12f, 0.16f), Quaternion.identity, matBtnMode);
            CreateVisualPart("BtnPrev", PrimitiveType.Cube, vr,
                new Vector3(2.08f, 1.04f, -0.24f), new Vector3(0.10f, 0.12f, 0.16f), Quaternion.identity, matBtnPage);
            CreateVisualPart("BtnNext", PrimitiveType.Cube, vr,
                new Vector3(2.08f, 1.04f, -0.54f), new Vector3(0.10f, 0.12f, 0.16f), Quaternion.identity, matBtnPage);

            if (node != null)
            {
                node.screenRenderer = screenQuad.GetComponent<Renderer>();
                node.statusLedRenderer = statusLed.GetComponent<Renderer>();
                node.gantryHeadTransform = gantryHead.transform;
                node.assemblyArmTransform = arm.transform;
                node.progressBarTransform = progressBar.transform;
            }
        }

        // =========================================================================
        // 收集网自动抽料器 (NetExtractor, 1×1)
        // =========================================================================
        private void DecorateNetExtractor(GameObject prefabRoot)
        {
            Transform vr = EnsureVisualRoot(prefabRoot);
            vr.localPosition = Vector3.zero;
            vr.localRotation = Quaternion.identity;

            NetExtractorNode node = prefabRoot.GetComponent<NetExtractorNode>();
            if (AssetResourceLoader.Exists(NetExtractorObjResource))
            {
                DecorateNetExtractorFromObj(vr, node);
            }
            else
            {
                DecorateNetExtractorPlaceholder(vr, node);
            }
        }

        private static void DecorateNetExtractorFromObj(Transform vr, NetExtractorNode node)
        {
            Texture2D aoOverlay = AssetResourceLoader.Exists(NetExtractorAoResource)
                ? ProceduralAssetFactory.LoadBakedAoDetailTexture(NetExtractorAoResource, "IR_NetExtractor_AO", 0.74f)
                : null;

            // Baked Contact AO materials
            Material matIron = WrapOptionalAo(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_NetExt_CastIron", new Color(0.20f, 0.22f, 0.25f, 1f), 0.74f, 0.48f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.40f, 2961, 1.15f),
                aoOverlay);
            Material matSteel = WrapOptionalAo(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_NetExt_Steel", new Color(0.50f, 0.54f, 0.58f, 1f), 0.82f, 0.64f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.22f, 2969, 1.25f),
                aoOverlay);
            Material matHull = WrapOptionalAo(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_NetExt_Hull", new Color(0.16f, 0.42f, 0.46f, 1f), 0.22f, 0.54f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.28f, 2963, 1.20f),
                aoOverlay);
            Material matRust = WrapOptionalAo(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_NetExt_Rust", new Color(0.68f, 0.28f, 0.14f, 1f), 0.16f, 0.52f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.30f, 2965, 1.20f),
                aoOverlay);
            Material matWood = WrapOptionalAo(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_NetExt_Wood", new Color(0.48f, 0.32f, 0.19f, 1f), 0.02f, 0.18f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredWood, 0.86f, 2967, 1.20f),
                aoOverlay);
            Material matHazard = WrapOptionalAo(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_NetExt_Hazard", new Color(0.88f, 0.65f, 0.12f, 1f), 0.12f, 0.48f,
                    ProceduralAssetFactory.WeatheringStyle.HazardStripes, 0.28f, 2971, 1.35f),
                aoOverlay);
            Material matBrass = WrapOptionalAo(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_NetExt_Brass", new Color(0.80f, 0.62f, 0.24f, 1f), 0.88f, 0.70f,
                    ProceduralAssetFactory.WeatheringStyle.OxidizedCopper, 0.16f, 2973, 1.35f),
                aoOverlay);
            Material matDark = WrapOptionalAo(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_NetExt_Dark", new Color(0.13f, 0.15f, 0.18f, 1f), 0.24f, 0.50f,
                    ProceduralAssetFactory.WeatheringStyle.DarkConsole, 0.26f, 2975, 1.30f),
                aoOverlay);
            Material matRubber = WrapOptionalAo(
                ProceduralAssetFactory.CreateSolidMaterial(
                    "IR_NetExt_Rubber", new Color(0.12f, 0.13f, 0.14f, 1f), 0.02f, 0.20f, Color.black),
                aoOverlay);
            Material matDial = WrapOptionalAo(
                ProceduralAssetFactory.CreateSolidMaterial(
                    "IR_NetExt_Dial", new Color(0.86f, 0.83f, 0.74f, 1f), 0.02f, 0.74f, Color.black),
                aoOverlay);

            // Unbaked / Dynamic materials (NO AO overlay)
            Material matLed = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_NetExt_StatusLed", new Color(0.14f, 0.96f, 0.58f, 1f), 0.05f, 0.85f, new Color(0.14f, 0.96f, 0.58f, 1f) * 1.2f);
            Material matFilterLed = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_NetExt_FilterLed", new Color(0.16f, 0.22f, 0.26f, 1f), 0.05f, 0.80f, Color.black);
            Material matGlass = ProceduralAssetFactory.CreateTransparentMaterial(
                "IR_NetExt_FilterGlass", new Color(0.68f, 0.90f, 0.96f, 0.22f), 0.92f, Color.black);
            Material matBtnPower = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_NetExt_BtnPower", new Color(0.86f, 0.22f, 0.16f, 1f), 0.18f, 0.58f, new Color(0.18f, 0.03f, 0.02f, 1f));
            Material matRed = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_NetExt_RedTerm", new Color(0.86f, 0.18f, 0.15f, 1f), 0.38f, 0.60f, Color.black);
            Material matBlue = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_NetExt_BlueTerm", new Color(0.16f, 0.44f, 0.88f, 1f), 0.38f, 0.60f, Color.black);

            Dictionary<string, Material> matMap = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);
            matMap["Mat_CastIron"] = matIron;
            matMap["Mat_CraneIron"] = matIron;
            matMap["Mat_WeatheredSteel"] = matSteel;
            matMap["Mat_CraneSteel"] = matSteel;
            matMap["Mat_SalvageTeal"] = matHull;
            matMap["Mat_RustOrange"] = matRust;
            matMap["Mat_Driftwood"] = matWood;
            matMap["Mat_HazardYellow"] = matHazard;
            matMap["Mat_ClawHazard"] = matHazard;
            matMap["Mat_Brass"] = matBrass;
            matMap["Mat_WinchBrass"] = matBrass;
            matMap["Mat_DarkConsole"] = matDark;
            matMap["Mat_Rubber"] = matRubber;
            matMap["Mat_InstrumentDial"] = matDial;
            matMap["Mat_StatusLed"] = matLed;
            matMap["Mat_FilterLed"] = matFilterLed;
            matMap["Mat_FilterGlass"] = matGlass;
            matMap["Mat_BtnPower"] = matBtnPower;
            matMap["Mat_RedTerminal"] = matRed;
            matMap["Mat_BlueTerminal"] = matBlue;

            Dictionary<string, Renderer> parts = ObjMeshLoader.InstantiateParts(
                NetExtractorObjResource,
                vr,
                matMap,
                matIron,
                aoOverlay != null);

            Renderer tmpRend;

            // 1. 后置回转打捞吊臂枢轴 (SweepArmPivot) at Unity (0, 0.98, -0.44)
            GameObject sweepPivot = new GameObject("SweepArmPivot");
            sweepPivot.transform.SetParent(vr, false);
            sweepPivot.transform.localPosition = new Vector3(0f, 0.98f, -0.44f);
            sweepPivot.transform.localRotation = Quaternion.identity;

            if (parts.TryGetValue("NetExt_ArmTurret", out tmpRend) && tmpRend != null)
            {
                tmpRend.transform.SetParent(sweepPivot.transform, false);
                tmpRend.transform.localPosition = new Vector3(0f, -0.98f, 0.44f);
            }
            if (parts.TryGetValue("NetExt_ArmBoom", out tmpRend) && tmpRend != null)
            {
                tmpRend.transform.SetParent(sweepPivot.transform, false);
                tmpRend.transform.localPosition = new Vector3(0f, -0.98f, 0.44f);
            }

            // 2. 绞盘卷筒枢轴 (WinchDrumPivot) under SweepArmPivot -> Unity (0, 1.16, -0.58)
            GameObject winchPivot = new GameObject("WinchDrumPivot");
            winchPivot.transform.SetParent(sweepPivot.transform, false);
            winchPivot.transform.localPosition = new Vector3(0f, 0.18f, -0.14f);
            winchPivot.transform.localRotation = Quaternion.identity;
            if (parts.TryGetValue("NetExt_WinchDrum", out tmpRend) && tmpRend != null)
            {
                tmpRend.transform.SetParent(winchPivot.transform, false);
                tmpRend.transform.localPosition = new Vector3(0f, -1.16f, 0.58f);
            }

            // 3. 伸缩抓取头枢轴 (GrabberHead) under SweepArmPivot -> local (0, -0.10, -0.58) = Unity (0, 0.88, -1.02)
            GameObject headObj = new GameObject("GrabberHead");
            headObj.transform.SetParent(sweepPivot.transform, false);
            headObj.transform.localPosition = new Vector3(0f, -0.10f, -0.58f);
            headObj.transform.localRotation = Quaternion.identity;
            if (parts.TryGetValue("NetExt_GrabberShaft", out tmpRend) && tmpRend != null)
            {
                tmpRend.transform.SetParent(headObj.transform, false);
                tmpRend.transform.localPosition = new Vector3(0f, -0.88f, 1.02f);
            }

            // 4. 铰接左右打捞抓爪枢轴 (ClawLeftPivot / ClawRightPivot) under GrabberHead
            GameObject clawLeftPivot = new GameObject("ClawLeftPivot");
            clawLeftPivot.transform.SetParent(headObj.transform, false);
            clawLeftPivot.transform.localPosition = new Vector3(-0.075f, -0.05f, 0f);
            clawLeftPivot.transform.localRotation = Quaternion.identity;
            if (parts.TryGetValue("NetExt_ClawLeft", out tmpRend) && tmpRend != null)
            {
                tmpRend.transform.SetParent(clawLeftPivot.transform, false);
                tmpRend.transform.localPosition = new Vector3(0.075f, -0.83f, 1.02f);
            }

            GameObject clawRightPivot = new GameObject("ClawRightPivot");
            clawRightPivot.transform.SetParent(headObj.transform, false);
            clawRightPivot.transform.localPosition = new Vector3(0.075f, -0.05f, 0f);
            clawRightPivot.transform.localRotation = Quaternion.identity;
            if (parts.TryGetValue("NetExt_ClawRight", out tmpRend) && tmpRend != null)
            {
                tmpRend.transform.SetParent(clawRightPivot.transform, false);
                tmpRend.transform.localPosition = new Vector3(-0.075f, -0.83f, 1.02f);
            }

            // 5. 前置 3 根出料动力滚筒枢轴 (OutRollerPivot_0..2) at Unity (0, 0.618, 0.42 / 0.54 / 0.66)
            float[] rollerZ = new float[] { 0.42f, 0.54f, 0.66f };
            Transform primaryRollerPivot = null;
            for (int i = 0; i < rollerZ.Length; i++)
            {
                GameObject rPivot = new GameObject("OutRollerPivot_" + i);
                rPivot.transform.SetParent(vr, false);
                rPivot.transform.localPosition = new Vector3(0f, 0.618f, rollerZ[i]);
                rPivot.transform.localRotation = Quaternion.identity;
                if (parts.TryGetValue("NetExt_OutRoller_" + i, out tmpRend) && tmpRend != null)
                {
                    tmpRend.transform.SetParent(rPivot.transform, false);
                    tmpRend.transform.localPosition = new Vector3(0f, -0.618f, -rollerZ[i]);
                }
                if (i == 1)
                {
                    primaryRollerPivot = rPivot.transform;
                }
            }

            Renderer statusLedRend = null;
            Renderer filterLedRend = null;
            parts.TryGetValue("NetExt_StatusLed", out statusLedRend);
            parts.TryGetValue("NetExt_FilterLed", out filterLedRend);

            if (node != null)
            {
                node.sweepArmPivot = sweepPivot.transform;
                node.grabberHead = headObj.transform;
                node.clawLeftPivot = clawLeftPivot.transform;
                node.clawRightPivot = clawRightPivot.transform;
                node.winchDrumTransform = winchPivot.transform;
                node.outputRollerTransform = primaryRollerPivot;
                node.statusLedRenderer = statusLedRend;
                node.filterLedRenderer = filterLedRend;
            }
        }

        private static void DecorateNetExtractorPlaceholder(Transform vr, NetExtractorNode node)
        {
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

            CreateVisualPart("BaseSkid", PrimitiveType.Cube, vr,
                new Vector3(0f, 0.14f, 0f), new Vector3(1.26f, 0.22f, 1.24f), Quaternion.identity, matFrame);
            CreateVisualPart("BodyHull", PrimitiveType.Cube, vr,
                new Vector3(0f, 0.66f, 0.05f), new Vector3(1.12f, 0.84f, 1.04f), Quaternion.identity, matHull);
            CreateVisualPart("OutPortChute", PrimitiveType.Cube, vr,
                new Vector3(0f, 0.62f, 0.64f), new Vector3(0.76f, 0.22f, 0.24f), Quaternion.identity, matSteel);
            CreateVisualPart("FilterBoxVisual", PrimitiveType.Cube, vr,
                new Vector3(0f, 1.20f, 0.10f), new Vector3(0.38f, 0.24f, 0.38f), Quaternion.identity, matFilter);
            GameObject filterLed = CreateVisualPart("FilterLed", PrimitiveType.Sphere, vr,
                new Vector3(0.18f, 1.26f, 0.28f), new Vector3(0.07f, 0.07f, 0.07f), Quaternion.identity, matFilterLed);
            CreateVisualPart("PowerBtnVisual", PrimitiveType.Cube, vr,
                new Vector3(0.48f, 0.98f, 0.55f), new Vector3(0.16f, 0.16f, 0.10f), Quaternion.identity, matBtnPower);
            GameObject statusLed = CreateVisualPart("StatusLed", PrimitiveType.Sphere, vr,
                new Vector3(0.48f, 1.14f, 0.52f), new Vector3(0.09f, 0.09f, 0.09f), Quaternion.identity, matLed);

            GameObject pivotObj = new GameObject("SweepArmPivot");
            pivotObj.transform.SetParent(vr, false);
            pivotObj.transform.localPosition = new Vector3(0f, 0.98f, -0.44f);
            CreateVisualPart("ArmTurret", PrimitiveType.Cylinder, pivotObj.transform,
                Vector3.zero, new Vector3(0.24f, 0.14f, 0.24f), Quaternion.identity, matFrame);
            CreateVisualPart("ArmBoom", PrimitiveType.Cube, pivotObj.transform,
                new Vector3(0f, 0.04f, -0.34f), new Vector3(0.14f, 0.12f, 0.68f), Quaternion.identity, matSteel);

            GameObject headObj = new GameObject("GrabberHead");
            headObj.transform.SetParent(pivotObj.transform, false);
            headObj.transform.localPosition = new Vector3(0f, -0.10f, -0.58f);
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
