using System;
using System.Collections.Generic;
using IndustrialRaft.Machines;
using IndustrialRaft.Systems.Logistics;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Client.Decorators
{
    /// <summary>
    /// 客户端视觉装饰器：工业垃圾压缩机（2×3 正式 Blender OBJ + Contact AO 资产）与无人机交易站（2×2）。
    /// </summary>
    public sealed partial class ClientPrefabVisualDecorator
    {
        private static void DecorateTrashCompactor(GameObject prefabRoot)
        {
            Transform vr = EnsureVisualRoot(prefabRoot);
            vr.localPosition = Vector3.zero;
            vr.localRotation = Quaternion.identity;

            Texture2D compactorAoOverlay = ProceduralAssetFactory.LoadBakedAoDetailTexture(
                "IndustrialRaft.Assets.trash_compactor_ao.png",
                "IR_Compactor_ContactAO_Overlay",
                0.76f);

            Dictionary<string, Material> matMap = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);

            Material matIron = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Compactor_CastIron", new Color(0.20f, 0.22f, 0.25f, 1f), 0.72f, 0.48f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.48f, 131, 1.05f),
                compactorAoOverlay);
            Material matSteel = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Compactor_Steel", new Color(0.46f, 0.49f, 0.53f, 1f), 0.80f, 0.58f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.34f, 239, 1.15f),
                compactorAoOverlay);
            Material matHull = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Compactor_Hull", new Color(0.21f, 0.38f, 0.34f, 1f), 0.18f, 0.52f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.32f, 349, 1.15f),
                compactorAoOverlay);
            Material matHydraulic = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Compactor_HydraulicRed", new Color(0.62f, 0.17f, 0.12f, 1f), 0.14f, 0.56f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.28f, 457, 1.20f),
                compactorAoOverlay);
            Material matChrome = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Compactor_ChromeRod", new Color(0.76f, 0.79f, 0.83f, 1f), 0.92f, 0.78f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.10f, 563, 1.40f),
                compactorAoOverlay);
            Material matRamIron = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Compactor_RamIron", new Color(0.22f, 0.24f, 0.27f, 1f), 0.75f, 0.52f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.40f, 659, 1.10f),
                compactorAoOverlay);
            Material matWood = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Compactor_Wood", new Color(0.49f, 0.33f, 0.19f, 1f), 0.02f, 0.16f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredWood, 0.90f, 761, 1.20f),
                compactorAoOverlay);
            Material matHazard = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Compactor_Hazard", new Color(0.90f, 0.68f, 0.14f, 1f), 0.10f, 0.48f,
                    ProceduralAssetFactory.WeatheringStyle.HazardStripes, 0.32f, 863, 1.35f),
                compactorAoOverlay);
            Material matDark = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Compactor_Dark", new Color(0.14f, 0.16f, 0.19f, 1f), 0.22f, 0.50f,
                    ProceduralAssetFactory.WeatheringStyle.DarkConsole, 0.28f, 967, 1.35f),
                compactorAoOverlay);
            Material matRubber = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateSolidMaterial(
                    "IR_Compactor_Rubber", new Color(0.11f, 0.12f, 0.13f, 1f), 0.02f, 0.20f, Color.black),
                compactorAoOverlay);
            Material matBrass = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Compactor_Brass", new Color(0.82f, 0.64f, 0.24f, 1f), 0.90f, 0.70f,
                    ProceduralAssetFactory.WeatheringStyle.OxidizedCopper, 0.14f, 1031, 1.35f),
                compactorAoOverlay);
            Material matDial = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateSolidMaterial(
                    "IR_Compactor_Dial", new Color(0.86f, 0.83f, 0.74f, 1f), 0.02f, 0.74f, Color.black),
                compactorAoOverlay);
            Material matInstRed = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateSolidMaterial(
                    "IR_Compactor_InstRed", new Color(0.74f, 0.16f, 0.13f, 1f), 0.12f, 0.62f, Color.black),
                compactorAoOverlay);
            Material matInstGreen = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateSolidMaterial(
                    "IR_Compactor_InstGreen", new Color(0.18f, 0.56f, 0.24f, 1f), 0.12f, 0.60f, Color.black),
                compactorAoOverlay);
            Material matInstYellow = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateSolidMaterial(
                    "IR_Compactor_InstYellow", new Color(0.88f, 0.68f, 0.12f, 1f), 0.12f, 0.56f, Color.black),
                compactorAoOverlay);

            // 动态与专属 UV0 材质（不叠加 Contact AO，避免开关/显隐残影）
            Material matTrashPile = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_Compactor_TrashPile", new Color(0.42f, 0.35f, 0.26f, 1f), 0.06f, 0.22f,
                ProceduralAssetFactory.WeatheringStyle.WeatheredWood, 0.75f, 1103, 1.30f);
            Material matTrashCube = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_Compactor_TrashCube", new Color(0.48f, 0.43f, 0.34f, 1f), 0.14f, 0.28f,
                ProceduralAssetFactory.WeatheringStyle.WeatheredWood, 0.65f, 1151, 1.40f);
            Material matCubeStrap = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_Compactor_CubeStrap", new Color(0.24f, 0.26f, 0.28f, 1f), 0.72f, 0.52f, Color.black);
            Material matWarnHV = ProceduralAssetFactory.CreateWarningDecalMaterial("IR_Compactor_WarnHV", 0);
            Material matWarnHot = ProceduralAssetFactory.CreateWarningDecalMaterial("IR_Compactor_WarnHot", 1);
            Material matLed = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_Compactor_Led", new Color(0.14f, 0.96f, 0.62f, 1f), 0.10f, 0.80f,
                new Color(0.14f, 0.96f, 0.62f, 1f));
            Material matProgress = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_Compactor_Progress", new Color(0.14f, 0.88f, 0.96f, 1f), 0.10f, 0.75f,
                new Color(0.10f, 0.62f, 0.72f, 1f));
            Material matRed = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_Compactor_RedTerminal", new Color(0.86f, 0.18f, 0.15f, 1f), 0.38f, 0.60f, Color.black);
            Material matBlue = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_Compactor_BlueTerminal", new Color(0.16f, 0.44f, 0.88f, 1f), 0.38f, 0.60f, Color.black);

            matMap["Mat_CastIron"] = matIron;
            matMap["Mat_WeatheredSteel"] = matSteel;
            matMap["Mat_CompactorHull"] = matHull;
            matMap["Mat_HydraulicRed"] = matHydraulic;
            matMap["Mat_ChromeRod"] = matChrome;
            matMap["Mat_RamIron"] = matRamIron;
            matMap["Mat_WoodTrim"] = matWood;
            matMap["Mat_HazardYellow"] = matHazard;
            matMap["Mat_DarkPanel"] = matDark;
            matMap["Mat_RubberBelt"] = matRubber;
            matMap["Mat_Brass"] = matBrass;
            matMap["Mat_InstrumentDial"] = matDial;
            matMap["Mat_InstrumentRed"] = matInstRed;
            matMap["Mat_InstrumentGreen"] = matInstGreen;
            matMap["Mat_InstrumentYellow"] = matInstYellow;
            matMap["Mat_TrashPile"] = matTrashPile;
            matMap["Mat_TrashCube"] = matTrashCube;
            matMap["Mat_CubeStrap"] = matCubeStrap;
            matMap["Mat_WarningHV"] = matWarnHV;
            matMap["Mat_WarningHot"] = matWarnHot;
            matMap["Mat_StatusLed"] = matLed;
            matMap["Mat_ProgressBar"] = matProgress;
            matMap["Mat_RedTerminal"] = matRed;
            matMap["Mat_BlueTerminal"] = matBlue;

            Dictionary<string, Renderer> parts = ObjMeshLoader.InstantiateParts(
                "IndustrialRaft.Assets.trash_compactor.obj",
                vr,
                matMap,
                matIron,
                true);

            Renderer tmpRend;

            // 1. 往复液压压头与双镀铬活塞杆枢轴
            GameObject pressRamPivot = new GameObject("PressRamPivot");
            pressRamPivot.transform.SetParent(vr, false);
            pressRamPivot.transform.localPosition = Vector3.zero;
            pressRamPivot.transform.localRotation = Quaternion.identity;
            if (parts.TryGetValue("Compactor_PressRam", out tmpRend) && tmpRend != null)
            {
                tmpRend.transform.SetParent(pressRamPivot.transform, false);
                tmpRend.transform.localPosition = Vector3.zero;
            }
            if (parts.TryGetValue("Compactor_PressRods", out tmpRend) && tmpRend != null)
            {
                tmpRend.transform.SetParent(pressRamPivot.transform, false);
                tmpRend.transform.localPosition = Vector3.zero;
            }

            // 2. 料斗内部动态垃圾填充层（枢轴置于料层底面 Y=0.70m，缩放 Y 时贴底平滑上升）
            GameObject hopperFillPivot = new GameObject("HopperFillPivot");
            hopperFillPivot.transform.SetParent(vr, false);
            hopperFillPivot.transform.localPosition = new Vector3(0f, 0.70f, -0.04f);
            hopperFillPivot.transform.localRotation = Quaternion.identity;
            if (parts.TryGetValue("Compactor_HopperFill", out tmpRend) && tmpRend != null)
            {
                tmpRend.transform.SetParent(hopperFillPivot.transform, false);
                tmpRend.transform.localPosition = new Vector3(0f, -0.70f, 0.04f);
            }
            hopperFillPivot.SetActive(false);

            // 3. 前面板进度条枢轴（置于条体中心 Unity (0, 1.56, +1.038)，由 localScale.x 驱动伸缩）
            GameObject progressBarPivot = new GameObject("ProgressBarPivot");
            progressBarPivot.transform.SetParent(vr, false);
            progressBarPivot.transform.localPosition = new Vector3(0f, 1.56f, 1.038f);
            progressBarPivot.transform.localRotation = Quaternion.identity;
            if (parts.TryGetValue("Compactor_ProgressBar", out tmpRend) && tmpRend != null)
            {
                tmpRend.transform.SetParent(progressBarPivot.transform, false);
                tmpRend.transform.localPosition = new Vector3(0f, -1.56f, -1.038f);
            }

            // 4. 前置出料平台 4 块成品垃圾块堆叠槽位
            GameObject[] cubeVisuals = new GameObject[4];
            for (int i = 0; i < 4; i++)
            {
                if (parts.TryGetValue("Compactor_OutputCube_" + i, out tmpRend) && tmpRend != null)
                {
                    cubeVisuals[i] = tmpRend.gameObject;
                    cubeVisuals[i].SetActive(false);
                }
            }

            // 5. 状态警示灯透镜
            Renderer statusLedRend = null;
            if (parts.TryGetValue("Compactor_StatusLed", out tmpRend))
            {
                statusLedRend = tmpRend;
            }

            TrashCompactorNode node = prefabRoot.GetComponent<TrashCompactorNode>();
            if (node != null)
            {
                node.pressRamTransform = pressRamPivot.transform;
                node.hopperFillTransform = hopperFillPivot.transform;
                node.progressBarTransform = progressBarPivot.transform;
                node.statusLedRenderer = statusLedRend;
                node.outputCubeVisuals = cubeVisuals;
            }
        }

        private const string DroneStationObjResource = "IndustrialRaft.Assets.drone_trading_station.obj";
        private const string DroneStationAoResource = "IndustrialRaft.Assets.drone_trading_station_ao.png";

        private static void DecorateDroneTradingStation(GameObject prefabRoot)
        {
            DroneTradingStationNode node = prefabRoot.GetComponent<DroneTradingStationNode>();
            Transform vr = EnsureVisualRoot(prefabRoot);
            vr.localPosition = Vector3.zero;
            vr.localRotation = Quaternion.identity;

            Texture2D aoOverlay = AssetResourceLoader.Exists(DroneStationAoResource)
                ? ProceduralAssetFactory.LoadBakedAoDetailTexture(DroneStationAoResource, "IR_DroneStation_AO", 0.76f)
                : null;

            // 10 套主站体结构件材质（叠加 1024×1024 Cycles Contact AO 至 UV1）
            Material matIron = WrapOptionalAo(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_DroneStation_CastIron", new Color(0.17f, 0.19f, 0.22f, 1f), 0.74f, 0.46f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.44f, 2101, 1.15f),
                aoOverlay);
            Material matSteel = WrapOptionalAo(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_DroneStation_Steel", new Color(0.56f, 0.60f, 0.64f, 1f), 0.84f, 0.62f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.26f, 2111, 1.24f),
                aoOverlay);
            Material matDeck = WrapOptionalAo(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_DroneStation_Deck", new Color(0.24f, 0.28f, 0.32f, 1f), 0.58f, 0.44f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.40f, 2113, 1.18f),
                aoOverlay);
            Material matConsoleHull = WrapOptionalAo(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_DroneStation_Console", new Color(0.18f, 0.34f, 0.42f, 1f), 0.30f, 0.48f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.32f, 2129, 1.20f),
                aoOverlay);
            Material matWood = WrapOptionalAo(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_DroneStation_Wood", new Color(0.45f, 0.30f, 0.18f, 1f), 0.02f, 0.22f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredWood, 0.82f, 2131, 1.22f),
                aoOverlay);
            Material matHazard = WrapOptionalAo(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_DroneStation_Hazard", new Color(0.88f, 0.64f, 0.12f, 1f), 0.14f, 0.40f,
                    ProceduralAssetFactory.WeatheringStyle.HazardStripes, 0.36f, 2137, 1.36f),
                aoOverlay);
            Material matBrass = WrapOptionalAo(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_DroneStation_Brass", new Color(0.76f, 0.58f, 0.22f, 1f), 0.84f, 0.58f,
                    ProceduralAssetFactory.WeatheringStyle.OxidizedCopper, 0.26f, 2141, 1.30f),
                aoOverlay);
            Material matRubber = WrapOptionalAo(
                ProceduralAssetFactory.CreateSolidMaterial(
                    "IR_DroneStation_Rubber", new Color(0.10f, 0.11f, 0.12f, 1f), 0.04f, 0.22f, Color.black),
                aoOverlay);
            Material matPostRed = WrapOptionalAo(
                ProceduralAssetFactory.CreateSolidMaterial(
                    "IR_DroneStation_PostRed", new Color(0.86f, 0.18f, 0.15f, 1f), 0.35f, 0.55f, Color.black),
                aoOverlay);
            Material matPostBlue = WrapOptionalAo(
                ProceduralAssetFactory.CreateSolidMaterial(
                    "IR_DroneStation_PostBlue", new Color(0.16f, 0.44f, 0.88f, 1f), 0.35f, 0.55f, Color.black),
                aoOverlay);

            // 非 AO 动态/发光/专属 UV0 屏幕与独立无人机材质（不启用 _DetailAlbedoMap，自动保护 Screen_TradeMfd 原始 UV0）
            Material matScreen = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_DroneStation_Screen", new Color(0.04f, 0.09f, 0.12f, 1f), 0.04f, 0.25f, Color.black);
            Material matStatusLed = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_DroneStation_Led", new Color(0.14f, 0.96f, 0.62f, 1f), 0.08f, 0.85f,
                new Color(0.14f, 0.96f, 0.62f, 1f));
            Material matBeacon = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_DroneStation_Beacon", new Color(1.0f, 0.56f, 0.08f, 1f), 0.08f, 0.85f,
                new Color(1.0f, 0.56f, 0.08f, 1f));
            Material matBtnNav = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_DroneStation_BtnNav", new Color(0.90f, 0.66f, 0.14f, 1f), 0.20f, 0.48f,
                ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.20f, 2143, 1.20f);
            Material matBtnPower = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_DroneStation_BtnPower", new Color(0.16f, 0.78f, 0.44f, 1f), 0.20f, 0.48f,
                ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.20f, 2153, 1.20f);
            Material matCargoCrate = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_DroneStation_CargoCrate", new Color(0.60f, 0.42f, 0.22f, 1f), 0.06f, 0.28f,
                ProceduralAssetFactory.WeatheringStyle.WeatheredWood, 0.68f, 2161, 1.22f);

            Material matDroneHull = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_Drone_Hull", new Color(0.82f, 0.85f, 0.88f, 1f), 0.24f, 0.58f,
                ProceduralAssetFactory.WeatheringStyle.WeatheredCeramic, 0.22f, 2179, 1.22f);
            Material matDroneFrame = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_Drone_Frame", new Color(0.16f, 0.19f, 0.22f, 1f), 0.74f, 0.52f,
                ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.30f, 2203, 1.18f);
            Material matDroneHazard = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_Drone_Hazard", new Color(0.92f, 0.64f, 0.10f, 1f), 0.16f, 0.46f,
                ProceduralAssetFactory.WeatheringStyle.HazardStripes, 0.28f, 2207, 1.32f);
            Material matDroneRotor = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_Drone_Rotor", new Color(0.12f, 0.14f, 0.16f, 1f), 0.62f, 0.55f, Color.black);
            Material matDroneNavLed = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_Drone_NavLed", new Color(0.16f, 0.88f, 1.0f, 1f), 0.08f, 0.85f,
                new Color(0.16f, 0.88f, 1.0f, 1f));

            Dictionary<string, Material> matMap = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);
            matMap["Mat_CastIron"] = matIron;
            matMap["Mat_WeatheredSteel"] = matSteel;
            matMap["Mat_DeckPlate"] = matDeck;
            matMap["Mat_ConsoleHull"] = matConsoleHull;
            matMap["Mat_WoodPlank"] = matWood;
            matMap["Mat_HazardYellow"] = matHazard;
            matMap["Mat_Brass"] = matBrass;
            matMap["Mat_Rubber"] = matRubber;
            matMap["Mat_RedTerminal"] = matPostRed;
            matMap["Mat_BlueTerminal"] = matPostBlue;
            matMap["Mat_TradeScreen"] = matScreen;
            matMap["Mat_StatusLed"] = matStatusLed;
            matMap["Mat_BeaconLed"] = matBeacon;
            matMap["Mat_BtnNav"] = matBtnNav;
            matMap["Mat_BtnPower"] = matBtnPower;
            matMap["Mat_CargoCrate"] = matCargoCrate;
            matMap["Mat_DroneHull"] = matDroneHull;
            matMap["Mat_DroneFrame"] = matDroneFrame;
            matMap["Mat_DroneHazard"] = matDroneHazard;
            matMap["Mat_DroneRotor"] = matDroneRotor;
            matMap["Mat_DroneNavLed"] = matDroneNavLed;

            Dictionary<string, Renderer> parts = ObjMeshLoader.InstantiateParts(
                DroneStationObjResource,
                vr,
                matMap,
                matIron,
                aoOverlay != null);

            // 独立四旋翼货运无人机根节点（原点位于停机坪中央顶面 (0, 0.58, -0.28)）
            Vector3 dronePadOrigin = new Vector3(0f, 0.58f, -0.28f);
            GameObject droneRoot = new GameObject("CargoDroneRoot");
            droneRoot.transform.SetParent(vr, false);
            droneRoot.transform.localPosition = dronePadOrigin;
            droneRoot.transform.localRotation = Quaternion.identity;

            Transform[] rotors = new Transform[4];
            Renderer screenRend = null;
            Renderer statusLedRend = null;
            Renderer mainBeaconRend = null;
            Renderer padBeaconRend = null;
            Transform outputCrateTf = null;
            Transform droneCargoTf = null;

            foreach (KeyValuePair<string, Renderer> kv in parts)
            {
                string pname = kv.Key;
                Renderer rend = kv.Value;
                if (rend == null) continue;

                if (string.Equals(pname, "Screen_TradeMfd", StringComparison.OrdinalIgnoreCase))
                {
                    screenRend = rend;
                }
                else if (string.Equals(pname, "Status_Led", StringComparison.OrdinalIgnoreCase))
                {
                    statusLedRend = rend;
                }
                else if (string.Equals(pname, "MainBeacon_Beacon_Lens", StringComparison.OrdinalIgnoreCase))
                {
                    mainBeaconRend = rend;
                }
                else if (string.Equals(pname, "PadBeacon_Lenses", StringComparison.OrdinalIgnoreCase))
                {
                    padBeaconRend = rend;
                }
                else if (string.Equals(pname, "Output_CargoCrate", StringComparison.OrdinalIgnoreCase))
                {
                    outputCrateTf = rend.transform;
                    outputCrateTf.gameObject.SetActive(false);
                }
                else if (pname.StartsWith("Drone_Rotor_", StringComparison.OrdinalIgnoreCase))
                {
                    // 将桨叶网格重定基至自身几何中心，使绕局部 Y 轴旋转零偏心
                    Vector3 rotorCenter = RebaseMeshToCenter(rend);
                    rend.transform.SetParent(droneRoot.transform, false);
                    rend.transform.localPosition = rotorCenter - dronePadOrigin;
                    rend.transform.localRotation = Quaternion.identity;

                    if (string.Equals(pname, "Drone_Rotor_FL", StringComparison.OrdinalIgnoreCase)) rotors[0] = rend.transform;
                    else if (string.Equals(pname, "Drone_Rotor_FR", StringComparison.OrdinalIgnoreCase)) rotors[1] = rend.transform;
                    else if (string.Equals(pname, "Drone_Rotor_RL", StringComparison.OrdinalIgnoreCase)) rotors[2] = rend.transform;
                    else if (string.Equals(pname, "Drone_Rotor_RR", StringComparison.OrdinalIgnoreCase)) rotors[3] = rend.transform;
                }
                else if (pname.StartsWith("Drone_", StringComparison.OrdinalIgnoreCase))
                {
                    // 挂入无人机根节点并补偿偏移，保持与停机坪 1-to-1 贴合
                    rend.transform.SetParent(droneRoot.transform, false);
                    rend.transform.localPosition = -dronePadOrigin;
                    rend.transform.localRotation = Quaternion.identity;

                    if (string.Equals(pname, "Drone_CargoBox", StringComparison.OrdinalIgnoreCase))
                    {
                        droneCargoTf = rend.transform;
                        droneCargoTf.gameObject.SetActive(false);
                    }
                }
            }

            if (node != null)
            {
                node.screenRenderer = screenRend;
                node.statusLedRenderer = statusLedRend;
                node.beaconLedRenderer = mainBeaconRend;
                node.padBeaconRenderer = padBeaconRend;
                node.droneTransform = droneRoot.transform;
                node.droneRotorTransforms = rotors;
                node.cargoCrateTransform = outputCrateTf;
                node.droneCargoTransform = droneCargoTf;
            }
        }

        private static Vector3 RebaseMeshToCenter(Renderer rend)
        {
            if (rend == null) return Vector3.zero;
            MeshFilter mf = rend.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) return Vector3.zero;

            Mesh src = mf.sharedMesh;
            Vector3 center = src.bounds.center;
            Vector3[] verts = src.vertices;
            if (verts == null || verts.Length == 0) return center;

            Mesh rebased = UnityEngine.Object.Instantiate(src);
            rebased.name = src.name + "_CenterPivot";
            for (int i = 0; i < verts.Length; i++)
            {
                verts[i] -= center;
            }
            rebased.vertices = verts;
            rebased.RecalculateBounds();
            mf.sharedMesh = rebased;
            return center;
        }
    }
}
