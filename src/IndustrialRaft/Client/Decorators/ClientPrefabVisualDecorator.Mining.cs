using System;
using System.Collections.Generic;
using IndustrialRaft.Machines;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Client.Decorators
{
    /// <summary>
    /// 客户端视觉装饰器：浅海自动采矿平台（2×2 高精 OBJ + Cycles Contact AO）与深海自动采矿平台（3×3 中央镂空井架高精 OBJ + Cycles Contact AO）。
    /// </summary>
    public sealed partial class ClientPrefabVisualDecorator
    {
        private const string ShallowMiningObjResource = "IndustrialRaft.Assets.shallow_mining_platform.obj";
        private const string ShallowMiningAoResource = "IndustrialRaft.Assets.shallow_mining_platform_ao.png";

        private const string DeepMiningObjResource = "IndustrialRaft.Assets.deep_mining_platform.obj";
        private const string DeepMiningAoResource = "IndustrialRaft.Assets.deep_mining_platform_ao.png";

        private static void DecorateShallowMiningPlatform(GameObject prefabRoot)
        {
            if (prefabRoot == null)
            {
                return;
            }
            ShallowMiningPlatformNode node = prefabRoot.GetComponent<ShallowMiningPlatformNode>();
            Transform vr = EnsureVisualRoot(prefabRoot);
            vr.localPosition = Vector3.zero;
            vr.localRotation = Quaternion.identity;

            if (AssetResourceLoader.Exists(ShallowMiningObjResource))
            {
                DecorateShallowMiningFromObj(vr, node);
            }
            else
            {
                DecorateShallowMiningPlaceholder(vr, node);
            }
        }

        private static void DecorateShallowMiningFromObj(Transform vr, ShallowMiningPlatformNode node)
        {
            Texture2D aoOverlay = AssetResourceLoader.Exists(ShallowMiningAoResource)
                ? ProceduralAssetFactory.LoadBakedAoDetailTexture(ShallowMiningAoResource, "IR_ShallowMine_AO", 0.74f)
                : null;

            Material matIron = WrapOptionalAo(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_ShallowMine_CastIron", new Color(0.20f, 0.22f, 0.25f, 1f), 0.74f, 0.48f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.40f, 401, 1.15f),
                aoOverlay);
            Material matSteel = WrapOptionalAo(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_ShallowMine_Steel", new Color(0.48f, 0.52f, 0.56f, 1f), 0.82f, 0.62f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.26f, 403, 1.20f),
                aoOverlay);
            Material matHull = WrapOptionalAo(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_ShallowMine_MarineTeal", new Color(0.16f, 0.44f, 0.48f, 1f), 0.20f, 0.52f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.28f, 409, 1.15f),
                aoOverlay);
            Material matWood = WrapOptionalAo(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_ShallowMine_Driftwood", new Color(0.48f, 0.33f, 0.20f, 1f), 0.02f, 0.16f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredWood, 0.85f, 415, 1.20f),
                aoOverlay);
            Material matHazard = WrapOptionalAo(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_ShallowMine_Hazard", new Color(0.88f, 0.65f, 0.13f, 1f), 0.12f, 0.46f,
                    ProceduralAssetFactory.WeatheringStyle.HazardStripes, 0.28f, 419, 1.32f),
                aoOverlay);
            Material matRubber = WrapOptionalAo(
                ProceduralAssetFactory.CreateSolidMaterial(
                    "IR_ShallowMine_Rubber", new Color(0.13f, 0.14f, 0.16f, 1f), 0.04f, 0.22f, Color.black),
                aoOverlay);
            Material matDark = WrapOptionalAo(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_ShallowMine_DarkPanel", new Color(0.13f, 0.15f, 0.18f, 1f), 0.24f, 0.44f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.30f, 421, 1.15f),
                aoOverlay);
            Material matBrass = WrapOptionalAo(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_ShallowMine_Brass", new Color(0.80f, 0.60f, 0.22f, 1f), 0.88f, 0.68f,
                    ProceduralAssetFactory.WeatheringStyle.OxidizedCopper, 0.18f, 431, 1.30f),
                aoOverlay);
            Material matDial = WrapOptionalAo(
                ProceduralAssetFactory.CreateSolidMaterial(
                    "IR_ShallowMine_Dial", new Color(0.88f, 0.85f, 0.76f, 1f), 0.05f, 0.60f, Color.black),
                aoOverlay);
            Material matPaintRed = WrapOptionalAo(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_ShallowMine_PaintRed", new Color(0.72f, 0.18f, 0.14f, 1f), 0.14f, 0.54f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.20f, 433, 1.20f),
                aoOverlay);

            Material matMovingSteel = WrapOptionalAo(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_ShallowMine_MovingSteel", new Color(0.54f, 0.58f, 0.62f, 1f), 0.84f, 0.66f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.22f, 439, 1.25f),
                aoOverlay);
            Material matMovingIron = WrapOptionalAo(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_ShallowMine_MovingIron", new Color(0.22f, 0.24f, 0.28f, 1f), 0.76f, 0.50f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.36f, 443, 1.15f),
                aoOverlay);
            Material matMovingHazard = WrapOptionalAo(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_ShallowMine_MovingHazard", new Color(0.90f, 0.66f, 0.14f, 1f), 0.12f, 0.48f,
                    ProceduralAssetFactory.WeatheringStyle.HazardStripes, 0.24f, 449, 1.32f),
                aoOverlay);

            // 动态 / 未烘焙材质（禁止包裹 AO 叠层，确保屏幕 UV0 与自发光干净锐利）
            Material matScreen = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_ShallowMine_Screen", Color.black, 0.05f, 0.22f, Color.black);
            Material matLed = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_ShallowMine_Led", new Color(0.20f, 0.92f, 0.55f, 1f), 0.06f, 0.85f, new Color(0.18f, 0.88f, 0.52f, 1f));
            Material matTermRed = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_ShallowMine_RedTerminal", new Color(0.86f, 0.18f, 0.14f, 1f), 0.38f, 0.60f, Color.black);
            Material matTermBlue = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_ShallowMine_BlueTerminal", new Color(0.16f, 0.44f, 0.88f, 1f), 0.38f, 0.60f, Color.black);

            Dictionary<string, Material> matMap = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);
            matMap["Mat_CastIron"] = matIron;
            matMap["Mat_WeatheredSteel"] = matSteel;
            matMap["Mat_MarineTeal"] = matHull;
            matMap["Mat_Driftwood"] = matWood;
            matMap["Mat_HazardYellow"] = matHazard;
            matMap["Mat_RubberHose"] = matRubber;
            matMap["Mat_DarkPanel"] = matDark;
            matMap["Mat_Brass"] = matBrass;
            matMap["Mat_InstrumentDial"] = matDial;
            matMap["Mat_PaintRed"] = matPaintRed;
            matMap["Mat_MovingSteel"] = matMovingSteel;
            matMap["Mat_MovingIron"] = matMovingIron;
            matMap["Mat_MovingHazard"] = matMovingHazard;
            matMap["Mat_Screen"] = matScreen;
            matMap["Mat_StatusLed"] = matLed;
            matMap["Mat_RedTerminal"] = matTermRed;
            matMap["Mat_BlueTerminal"] = matTermBlue;

            Dictionary<string, Renderer> parts = ObjMeshLoader.InstantiateParts(
                ShallowMiningObjResource,
                vr,
                matMap,
                matIron,
                aoOverlay != null);

            Vector3 sonarPivotPos = new Vector3(-0.62f, 1.72f, -0.58f);
            Vector3 boomPivotPos = new Vector3(-0.62f, 1.05f, -1.05f);
            Vector3 impellerWorldPos = new Vector3(-0.62f, -0.55f, -2.00f);
            Vector3 drumPivotPos = new Vector3(0.55f, 1.48f, 0.25f);
            Vector3 flywheelPivotPos = new Vector3(1.18f, 0.54f, -0.42f);

            Transform sonarPivot = CreateMiningPivot(vr, "SonarHeadPivot", sonarPivotPos);
            Transform boomPivot = CreateMiningPivot(vr, "HarvestBoomPivot", boomPivotPos);
            Transform impellerPivot = CreateMiningPivot(boomPivot, "SuctionImpellerPivot", impellerWorldPos - boomPivotPos);
            Transform drumPivot = CreateMiningPivot(vr, "SeparatorDrumPivot", drumPivotPos);
            Transform flywheelPivot = CreateMiningPivot(vr, "PumpFlywheelPivot", flywheelPivotPos);

            Renderer rend;
            if (parts.TryGetValue("Shallow_SonarHead", out rend))
            {
                AttachMeshToPivot(rend, sonarPivot, sonarPivotPos);
            }
            if (parts.TryGetValue("Shallow_BoomArm", out rend))
            {
                AttachMeshToPivot(rend, boomPivot, boomPivotPos);
            }
            if (parts.TryGetValue("Shallow_SuctionImpeller", out rend))
            {
                AttachMeshToPivot(rend, impellerPivot, impellerWorldPos);
            }
            if (parts.TryGetValue("Shallow_SeparatorDrum", out rend))
            {
                AttachMeshToPivot(rend, drumPivot, drumPivotPos);
            }
            if (parts.TryGetValue("Shallow_PumpFlywheel", out rend))
            {
                AttachMeshToPivot(rend, flywheelPivot, flywheelPivotPos);
            }

            Renderer screenRend = null;
            Renderer ledRend = null;
            parts.TryGetValue("Shallow_ScreenQuad", out screenRend);
            parts.TryGetValue("Shallow_StatusLed", out ledRend);

            if (screenRend == null)
            {
                screenRend = CreateScreenQuad(
                    vr, "Shallow_ScreenQuad",
                    new Vector3(-0.62f, 1.14f, 1.11f), new Vector2(0.96f, 0.76f), matScreen);
            }

            if (node != null)
            {
                node.screenRenderer = screenRend;
                node.statusLedRenderer = ledRend;
                node.sonarHeadPivot = sonarPivot;
                node.harvestBoomPivot = boomPivot;
                node.separatorDrumPivot = drumPivot;
                node.pumpFlywheelPivot = flywheelPivot;
                node.suctionImpellerPivot = impellerPivot;
            }
        }

        private static void DecorateShallowMiningPlaceholder(Transform vr, ShallowMiningPlatformNode node)
        {
            Material matIron = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_ShallowMine_Iron", new Color(0.22f, 0.25f, 0.29f, 1f), 0.72f, 0.48f,
                ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.38f, 401, 1.1f);
            Material matHull = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_ShallowMine_Hull", new Color(0.18f, 0.46f, 0.52f, 1f), 0.18f, 0.52f,
                ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.28f, 409, 1.15f);
            Material matHazard = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_ShallowMine_Hazard", new Color(0.90f, 0.68f, 0.14f, 1f), 0.12f, 0.46f,
                ProceduralAssetFactory.WeatheringStyle.HazardStripes, 0.26f, 419, 1.3f);
            Material matDark = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_ShallowMine_Dark", new Color(0.11f, 0.13f, 0.16f, 1f), 0.18f, 0.42f, Color.black);
            Material matScreen = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_ShallowMine_Screen", Color.black, 0.05f, 0.22f, Color.black);
            Material matLed = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_ShallowMine_Led", new Color(0.20f, 0.90f, 0.55f, 1f), 0.05f, 0.50f, new Color(0.20f, 0.90f, 0.55f, 1f));

            AddMiningPrimitive(vr, "BaseDeck", PrimitiveType.Cube, new Vector3(0f, 0.24f, 0f), new Vector3(2.76f, 0.20f, 2.76f), Quaternion.identity, matIron);
            AddMiningPrimitive(vr, "HazardTrimFront", PrimitiveType.Cube, new Vector3(0f, 0.35f, 1.34f), new Vector3(2.70f, 0.08f, 0.10f), Quaternion.identity, matHazard);
            AddMiningPrimitive(vr, "PumpHousing", PrimitiveType.Cube, new Vector3(0.58f, 0.92f, -0.35f), new Vector3(1.18f, 1.16f, 1.50f), Quaternion.identity, matHull);
            AddMiningPrimitive(vr, "SeparatorDrum", PrimitiveType.Cylinder, new Vector3(0.58f, 1.62f, -0.35f), new Vector3(0.76f, 0.36f, 0.76f), Quaternion.identity, matIron);
            AddMiningPrimitive(vr, "OutPortalBase", PrimitiveType.Cube, new Vector3(0.55f, 0.56f, 1.24f), new Vector3(0.76f, 0.18f, 0.52f), Quaternion.identity, matIron);
            AddMiningPrimitive(vr, "OutPortalTop", PrimitiveType.Cube, new Vector3(0.55f, 1.22f, 1.24f), new Vector3(0.76f, 0.10f, 0.52f), Quaternion.identity, matHazard);
            AddMiningPrimitive(vr, "ConsolePedestal", PrimitiveType.Cube, new Vector3(-0.62f, 0.95f, 0.88f), new Vector3(1.12f, 1.24f, 0.44f), Quaternion.identity, matDark);
            AddMiningPrimitive(vr, "PowerSwitchBox", PrimitiveType.Cube, new Vector3(-1.24f, 1.10f, 0.88f), new Vector3(0.18f, 0.30f, 0.22f), Quaternion.identity, matHazard);
            GameObject screenObj = AddMiningPrimitive(vr, "ScreenQuad", PrimitiveType.Quad, new Vector3(-0.62f, 1.14f, 1.11f), new Vector3(0.96f, 0.76f, 1f), Quaternion.Euler(0f, 180f, 0f), matScreen);
            GameObject ledObj = AddMiningPrimitive(vr, "StatusLed", PrimitiveType.Sphere, new Vector3(-1.24f, 1.32f, 0.88f), new Vector3(0.14f, 0.14f, 0.14f), Quaternion.identity, matLed);

            Transform sonarPivot = CreateMiningPivot(vr, "SonarHeadPivot", new Vector3(-0.62f, 1.72f, -0.58f));
            AddMiningPrimitive(sonarPivot, "SonarMast", PrimitiveType.Cylinder, new Vector3(0f, 0.22f, 0f), new Vector3(0.14f, 0.26f, 0.14f), Quaternion.identity, matIron);
            AddMiningPrimitive(sonarPivot, "SonarBar", PrimitiveType.Cube, new Vector3(0f, 0.50f, 0f), new Vector3(0.78f, 0.12f, 0.14f), Quaternion.identity, matHazard);

            Transform boomPivot = CreateMiningPivot(vr, "HarvestBoomPivot", new Vector3(-0.62f, 1.05f, -1.05f));
            AddMiningPrimitive(boomPivot, "BoomArm", PrimitiveType.Cylinder, new Vector3(0f, -0.75f, -0.35f), new Vector3(0.20f, 0.95f, 0.20f), Quaternion.Euler(22f, 0f, 0f), matIron);
            AddMiningPrimitive(boomPivot, "SuctionHead", PrimitiveType.Cylinder, new Vector3(0f, -1.62f, -0.70f), new Vector3(0.42f, 0.18f, 0.42f), Quaternion.Euler(22f, 0f, 0f), matHazard);

            if (node != null)
            {
                node.screenRenderer = screenObj.GetComponent<Renderer>();
                node.statusLedRenderer = ledObj.GetComponent<Renderer>();
                node.sonarHeadPivot = sonarPivot;
                node.harvestBoomPivot = boomPivot;
            }
        }

        private static void DecorateDeepMiningPlatform(GameObject prefabRoot)
        {
            if (prefabRoot == null)
            {
                return;
            }
            DeepMiningPlatformNode node = prefabRoot.GetComponent<DeepMiningPlatformNode>();
            Transform vr = EnsureVisualRoot(prefabRoot);
            vr.localPosition = DeepMiningPlatformNode.CenterLocalOffset;
            vr.localRotation = Quaternion.identity;

            if (AssetResourceLoader.Exists(DeepMiningObjResource))
            {
                DecorateDeepMiningFromObj(vr, node);
            }
            else
            {
                DecorateDeepMiningPlaceholder(vr, node);
            }
        }

        private static void DecorateDeepMiningFromObj(Transform vr, DeepMiningPlatformNode node)
        {
            Texture2D aoOverlay = AssetResourceLoader.Exists(DeepMiningAoResource)
                ? ProceduralAssetFactory.LoadBakedAoDetailTexture(DeepMiningAoResource, "IR_DeepMine_AO", 0.74f)
                : null;

            Material matIron = WrapOptionalAo(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_DeepMine_CastIron", new Color(0.19f, 0.21f, 0.25f, 1f), 0.76f, 0.48f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.42f, 503, 1.15f),
                aoOverlay);
            Material matSteel = WrapOptionalAo(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_DeepMine_Steel", new Color(0.48f, 0.52f, 0.56f, 1f), 0.84f, 0.64f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.24f, 505, 1.20f),
                aoOverlay);
            Material matDerrick = WrapOptionalAo(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_DeepMine_DerrickHull", new Color(0.60f, 0.27f, 0.14f, 1f), 0.22f, 0.50f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.34f, 509, 1.15f),
                aoOverlay);
            Material matTank = WrapOptionalAo(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_DeepMine_TankSlate", new Color(0.20f, 0.34f, 0.42f, 1f), 0.28f, 0.52f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.30f, 513, 1.15f),
                aoOverlay);
            Material matWood = WrapOptionalAo(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_DeepMine_Driftwood", new Color(0.46f, 0.31f, 0.18f, 1f), 0.02f, 0.16f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredWood, 0.86f, 517, 1.20f),
                aoOverlay);
            Material matHazard = WrapOptionalAo(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_DeepMine_Hazard", new Color(0.90f, 0.67f, 0.13f, 1f), 0.12f, 0.46f,
                    ProceduralAssetFactory.WeatheringStyle.HazardStripes, 0.28f, 521, 1.32f),
                aoOverlay);
            Material matPipeBlue = WrapOptionalAo(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_DeepMine_PipeBlue", new Color(0.16f, 0.46f, 0.76f, 1f), 0.34f, 0.54f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.24f, 523, 1.20f),
                aoOverlay);
            Material matCopper = WrapOptionalAo(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_DeepMine_Copper", new Color(0.78f, 0.44f, 0.20f, 1f), 0.88f, 0.62f,
                    ProceduralAssetFactory.WeatheringStyle.OxidizedCopper, 0.22f, 527, 1.28f),
                aoOverlay);
            Material matBrass = WrapOptionalAo(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_DeepMine_Brass", new Color(0.80f, 0.62f, 0.24f, 1f), 0.88f, 0.68f,
                    ProceduralAssetFactory.WeatheringStyle.OxidizedCopper, 0.18f, 531, 1.30f),
                aoOverlay);
            Material matDark = WrapOptionalAo(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_DeepMine_DarkPanel", new Color(0.12f, 0.14f, 0.18f, 1f), 0.24f, 0.44f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.30f, 535, 1.15f),
                aoOverlay);
            Material matRubber = WrapOptionalAo(
                ProceduralAssetFactory.CreateSolidMaterial(
                    "IR_DeepMine_Rubber", new Color(0.12f, 0.13f, 0.15f, 1f), 0.04f, 0.22f, Color.black),
                aoOverlay);
            Material matDial = WrapOptionalAo(
                ProceduralAssetFactory.CreateSolidMaterial(
                    "IR_DeepMine_Dial", new Color(0.88f, 0.85f, 0.76f, 1f), 0.05f, 0.60f, Color.black),
                aoOverlay);
            Material matPaintRed = WrapOptionalAo(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_DeepMine_PaintRed", new Color(0.74f, 0.16f, 0.13f, 1f), 0.14f, 0.54f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.20f, 541, 1.20f),
                aoOverlay);

            Material matMovingSteel = WrapOptionalAo(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_DeepMine_MovingSteel", new Color(0.58f, 0.62f, 0.66f, 1f), 0.86f, 0.70f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.20f, 547, 1.25f),
                aoOverlay);
            Material matMovingIron = WrapOptionalAo(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_DeepMine_MovingIron", new Color(0.22f, 0.25f, 0.29f, 1f), 0.78f, 0.52f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.36f, 557, 1.15f),
                aoOverlay);
            Material matMovingHazard = WrapOptionalAo(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_DeepMine_MovingHazard", new Color(0.90f, 0.68f, 0.14f, 1f), 0.14f, 0.48f,
                    ProceduralAssetFactory.WeatheringStyle.HazardStripes, 0.24f, 563, 1.32f),
                aoOverlay);
            Material matCarbide = WrapOptionalAo(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_DeepMine_TungstenCarbide", new Color(0.34f, 0.36f, 0.40f, 1f), 0.92f, 0.72f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.18f, 569, 1.30f),
                aoOverlay);

            // 动态 / 透明 / 发光材质（严格不包裹 AO）
            Material matScreen = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_DeepMine_Screen", Color.black, 0.05f, 0.22f, Color.black);
            Material matLed = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_DeepMine_Led", new Color(0.20f, 0.92f, 0.55f, 1f), 0.06f, 0.85f, new Color(0.18f, 0.88f, 0.52f, 1f));
            Material matWater = ProceduralAssetFactory.CreateTransparentMaterial(
                "IR_DeepMine_Water", new Color(0.14f, 0.72f, 0.96f, 0.86f), 0.88f, new Color(0.05f, 0.28f, 0.42f, 1f));
            Material matGlass = ProceduralAssetFactory.CreateTransparentMaterial(
                "IR_DeepMine_Glass", new Color(0.76f, 0.93f, 0.99f, 0.22f), 0.94f, Color.black);
            Material matTermRed = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_DeepMine_RedTerminal", new Color(0.86f, 0.18f, 0.14f, 1f), 0.38f, 0.60f, Color.black);
            Material matTermBlue = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_DeepMine_BlueTerminal", new Color(0.16f, 0.44f, 0.88f, 1f), 0.38f, 0.60f, Color.black);

            Dictionary<string, Material> matMap = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);
            matMap["Mat_CastIron"] = matIron;
            matMap["Mat_WeatheredSteel"] = matSteel;
            matMap["Mat_DerrickHull"] = matDerrick;
            matMap["Mat_TankSlate"] = matTank;
            matMap["Mat_Driftwood"] = matWood;
            matMap["Mat_HazardYellow"] = matHazard;
            matMap["Mat_PipeBlue"] = matPipeBlue;
            matMap["Mat_Copper"] = matCopper;
            matMap["Mat_Brass"] = matBrass;
            matMap["Mat_DarkPanel"] = matDark;
            matMap["Mat_Rubber"] = matRubber;
            matMap["Mat_InstrumentDial"] = matDial;
            matMap["Mat_PaintRed"] = matPaintRed;
            matMap["Mat_MovingSteel"] = matMovingSteel;
            matMap["Mat_MovingIron"] = matMovingIron;
            matMap["Mat_MovingHazard"] = matMovingHazard;
            matMap["Mat_TungstenCarbide"] = matCarbide;
            matMap["Mat_Screen"] = matScreen;
            matMap["Mat_StatusLed"] = matLed;
            matMap["Mat_Water"] = matWater;
            matMap["Mat_Glass"] = matGlass;
            matMap["Mat_RedTerminal"] = matTermRed;
            matMap["Mat_BlueTerminal"] = matTermBlue;

            Dictionary<string, Renderer> parts = ObjMeshLoader.InstantiateParts(
                DeepMiningObjResource,
                vr,
                matMap,
                matIron,
                aoOverlay != null);

            Vector3 drillPivotPos = new Vector3(0f, 0.85f, 0f);
            Vector3 upperDrillPivotPos = new Vector3(0f, 2.15f, 0f);
            Vector3 travelingBlockPos = new Vector3(0f, 3.65f, 0f);
            Vector3 rotaryTablePos = new Vector3(0f, 0.38f, 0f);
            Vector3 crownSheavePos = new Vector3(0f, 4.56f, 0f);
            Vector3 coolantFanPos = new Vector3(1.95f, 1.12f, -1.25f);

            Transform drillPivot = CreateMiningPivot(vr, "DrillStringPivot", drillPivotPos);
            Transform upperDrillPivot = CreateMiningPivot(vr, "UpperDrillColumnPivot", upperDrillPivotPos);
            Transform travelingBlockPivot = CreateMiningPivot(vr, "TravelingBlockPivot", travelingBlockPos);
            Transform rotaryTablePivot = CreateMiningPivot(vr, "RotaryTablePivot", rotaryTablePos);
            Transform crownSheavePivot = CreateMiningPivot(vr, "CrownSheavePivot", crownSheavePos);
            Transform coolantFanPivot = CreateMiningPivot(vr, "CoolantFanPivot", coolantFanPos);

            Renderer rend;
            if (parts.TryGetValue("Deep_DrillPipe", out rend))
            {
                AttachMeshToPivot(rend, drillPivot, drillPivotPos);
            }
            if (parts.TryGetValue("Deep_DrillAuger", out rend))
            {
                AttachMeshToPivot(rend, drillPivot, drillPivotPos);
            }
            if (parts.TryGetValue("Deep_UpperDrillPipe", out rend))
            {
                AttachMeshToPivot(rend, upperDrillPivot, upperDrillPivotPos);
            }
            if (parts.TryGetValue("Deep_TravelingBlock", out rend))
            {
                AttachMeshToPivot(rend, travelingBlockPivot, travelingBlockPos);
            }
            if (parts.TryGetValue("Deep_RotaryTable", out rend))
            {
                AttachMeshToPivot(rend, rotaryTablePivot, rotaryTablePos);
            }
            if (parts.TryGetValue("Deep_CrownSheave", out rend))
            {
                AttachMeshToPivot(rend, crownSheavePivot, crownSheavePos);
            }
            if (parts.TryGetValue("Deep_CoolantFan", out rend))
            {
                AttachMeshToPivot(rend, coolantFanPivot, coolantFanPos);
            }

            Transform waterLevelTr = null;
            if (parts.TryGetValue("Deep_CoolantWaterLevel", out rend) && rend != null)
            {
                RepivotMeshToBottomCenter(rend);
                waterLevelTr = rend.transform;
            }

            Renderer screenRend = null;
            Renderer ledRend = null;
            parts.TryGetValue("Deep_ScreenQuad", out screenRend);
            parts.TryGetValue("Deep_StatusLed", out ledRend);

            if (screenRend == null)
            {
                screenRend = CreateScreenQuad(
                    vr, "Deep_ScreenQuad",
                    new Vector3(-1.38f, 1.24f, 1.86f), new Vector2(1.02f, 0.82f), matScreen);
            }

            if (node != null)
            {
                node.screenRenderer = screenRend;
                node.statusLedRenderer = ledRend;
                node.drillStringPivot = drillPivot;
                node.upperDrillColumnPivot = upperDrillPivot;
                node.travelingBlockPivot = travelingBlockPivot;
                node.rotaryTablePivot = rotaryTablePivot;
                node.crownSheavePivot = crownSheavePivot;
                node.coolantFanPivot = coolantFanPivot;
                node.waterLevelTransform = waterLevelTr;
            }
        }

        private static void DecorateDeepMiningPlaceholder(Transform vr, DeepMiningPlatformNode node)
        {
            Material matIron = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_DeepMine_Iron", new Color(0.20f, 0.22f, 0.26f, 1f), 0.75f, 0.48f,
                ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.42f, 503, 1.1f);
            Material matHull = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_DeepMine_Hull", new Color(0.56f, 0.28f, 0.16f, 1f), 0.20f, 0.50f,
                ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.32f, 509, 1.15f);
            Material matHazard = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_DeepMine_Hazard", new Color(0.92f, 0.70f, 0.14f, 1f), 0.12f, 0.46f,
                ProceduralAssetFactory.WeatheringStyle.HazardStripes, 0.26f, 521, 1.3f);
            Material matPipeBlue = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_DeepMine_PipeBlue", new Color(0.14f, 0.46f, 0.78f, 1f), 0.35f, 0.55f, Color.black);
            Material matWater = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_DeepMine_Water", new Color(0.16f, 0.68f, 0.96f, 0.85f), 0.05f, 0.85f, new Color(0.06f, 0.28f, 0.42f, 1f));
            Material matDark = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_DeepMine_Dark", new Color(0.11f, 0.13f, 0.16f, 1f), 0.18f, 0.42f, Color.black);
            Material matScreen = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_DeepMine_Screen", Color.black, 0.05f, 0.22f, Color.black);
            Material matLed = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_DeepMine_Led", new Color(0.20f, 0.90f, 0.55f, 1f), 0.05f, 0.50f, new Color(0.20f, 0.90f, 0.55f, 1f));

            AddMiningPrimitive(vr, "DeckNorth", PrimitiveType.Cube, new Vector3(0f, 0.26f, 1.48f), new Vector3(4.30f, 0.24f, 1.34f), Quaternion.identity, matIron);
            AddMiningPrimitive(vr, "DeckSouth", PrimitiveType.Cube, new Vector3(0f, 0.26f, -1.48f), new Vector3(4.30f, 0.24f, 1.34f), Quaternion.identity, matIron);
            AddMiningPrimitive(vr, "DeckWest", PrimitiveType.Cube, new Vector3(-1.48f, 0.26f, 0f), new Vector3(1.34f, 0.24f, 1.62f), Quaternion.identity, matIron);
            AddMiningPrimitive(vr, "DeckEast", PrimitiveType.Cube, new Vector3(1.48f, 0.26f, 0f), new Vector3(1.34f, 0.24f, 1.62f), Quaternion.identity, matIron);

            float legOff = 1.05f;
            AddMiningPrimitive(vr, "DerrickLegFL", PrimitiveType.Cube, new Vector3(-legOff, 2.35f, legOff), new Vector3(0.24f, 4.20f, 0.24f), Quaternion.identity, matHull);
            AddMiningPrimitive(vr, "DerrickLegFR", PrimitiveType.Cube, new Vector3(legOff, 2.35f, legOff), new Vector3(0.24f, 4.20f, 0.24f), Quaternion.identity, matHull);
            AddMiningPrimitive(vr, "DerrickLegBL", PrimitiveType.Cube, new Vector3(-legOff, 2.35f, -legOff), new Vector3(0.24f, 4.20f, 0.24f), Quaternion.identity, matHull);
            AddMiningPrimitive(vr, "DerrickLegBR", PrimitiveType.Cube, new Vector3(legOff, 2.35f, -legOff), new Vector3(0.24f, 4.20f, 0.24f), Quaternion.identity, matHull);
            AddMiningPrimitive(vr, "DerrickCrown", PrimitiveType.Cube, new Vector3(0f, 4.48f, 0f), new Vector3(2.45f, 0.28f, 2.45f), Quaternion.identity, matHazard);
            AddMiningPrimitive(vr, "RotaryDriveHead", PrimitiveType.Cylinder, new Vector3(0f, 3.85f, 0f), new Vector3(0.95f, 0.45f, 0.95f), Quaternion.identity, matIron);

            Transform drillPivot = CreateMiningPivot(vr, "DrillStringPivot", new Vector3(0f, 0.85f, 0f));
            AddMiningPrimitive(drillPivot, "DrillPipe", PrimitiveType.Cylinder, new Vector3(0f, 1.5f, 0f), new Vector3(0.24f, 4.4f, 0.24f), Quaternion.identity, matIron);
            AddMiningPrimitive(drillPivot, "DrillAugerFlange", PrimitiveType.Cylinder, new Vector3(0f, -2.7f, 0f), new Vector3(0.56f, 0.30f, 0.56f), Quaternion.identity, matHazard);

            AddMiningPrimitive(vr, "WaterInletFlange", PrimitiveType.Cylinder, new Vector3(0f, 0.14f, -2.18f), new Vector3(0.26f, 0.16f, 0.26f), Quaternion.Euler(90f, 0f, 0f), matPipeBlue);
            AddMiningPrimitive(vr, "CoolantTankFrame", PrimitiveType.Cube, new Vector3(1.48f, 1.12f, -1.25f), new Vector3(0.76f, 1.56f, 0.76f), Quaternion.identity, matIron);
            GameObject waterLevel = AddMiningPrimitive(vr, "CoolantWaterLevel", PrimitiveType.Cube, new Vector3(1.48f, 0.98f, -1.25f), new Vector3(0.56f, 1.18f, 0.80f), Quaternion.identity, matWater);

            AddMiningPrimitive(vr, "DrillBitBayBox", PrimitiveType.Cube, new Vector3(-1.85f, 0.82f, 0f), new Vector3(0.76f, 0.88f, 0.92f), Quaternion.identity, matHazard);
            AddMiningPrimitive(vr, "OutputPortalBase", PrimitiveType.Cube, new Vector3(0f, 0.56f, 1.98f), new Vector3(0.76f, 0.18f, 0.54f), Quaternion.identity, matIron);
            AddMiningPrimitive(vr, "OutputPortalTop", PrimitiveType.Cube, new Vector3(0f, 1.22f, 1.98f), new Vector3(0.76f, 0.10f, 0.54f), Quaternion.identity, matHazard);

            AddMiningPrimitive(vr, "SonarConsole", PrimitiveType.Cube, new Vector3(-1.38f, 1.05f, 1.62f), new Vector3(1.18f, 1.38f, 0.46f), Quaternion.identity, matDark);
            AddMiningPrimitive(vr, "PowerSwitchBox", PrimitiveType.Cube, new Vector3(1.48f, 1.05f, 1.62f), new Vector3(0.32f, 0.42f, 0.30f), Quaternion.identity, matHazard);
            GameObject screenObj = AddMiningPrimitive(vr, "ScreenQuad", PrimitiveType.Quad, new Vector3(-1.38f, 1.24f, 1.86f), new Vector3(1.02f, 0.82f, 1f), Quaternion.Euler(0f, 180f, 0f), matScreen);
            GameObject ledObj = AddMiningPrimitive(vr, "StatusLed", PrimitiveType.Sphere, new Vector3(1.48f, 1.42f, 1.62f), new Vector3(0.18f, 0.18f, 0.18f), Quaternion.identity, matLed);

            if (node != null)
            {
                node.screenRenderer = screenObj.GetComponent<Renderer>();
                node.statusLedRenderer = ledObj.GetComponent<Renderer>();
                node.drillStringPivot = drillPivot;
                node.waterLevelTransform = waterLevel.transform;
            }
        }

        private static Transform CreateMiningPivot(Transform parent, string pivotName, Vector3 pivotLocalPos)
        {
            GameObject pivotGo = new GameObject(pivotName);
            pivotGo.transform.SetParent(parent, false);
            pivotGo.transform.localPosition = pivotLocalPos;
            pivotGo.transform.localRotation = Quaternion.identity;
            pivotGo.transform.localScale = Vector3.one;
            return pivotGo.transform;
        }

        private static void AttachMeshToPivot(Renderer rend, Transform pivot, Vector3 visualRootPivotPos)
        {
            if (rend == null || pivot == null)
            {
                return;
            }
            rend.transform.SetParent(pivot, false);
            rend.transform.localPosition = -visualRootPivotPos;
            rend.transform.localRotation = Quaternion.identity;
            rend.transform.localScale = Vector3.one;
        }

        private static GameObject AddMiningPrimitive(
            Transform parent,
            string name,
            PrimitiveType type,
            Vector3 localPos,
            Vector3 localScale,
            Quaternion localRot,
            Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = localRot;
            go.transform.localScale = localScale;
            Collider c = go.GetComponent<Collider>();
            if (c != null)
            {
                UnityEngine.Object.DestroyImmediate(c);
            }
            Renderer r = go.GetComponent<Renderer>();
            if (r != null && mat != null)
            {
                r.sharedMaterial = mat;
            }
            return go;
        }
    }
}
