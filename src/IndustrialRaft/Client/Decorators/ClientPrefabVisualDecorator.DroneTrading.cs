using IndustrialRaft.Machines;
using IndustrialRaft.Systems.Logistics;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Client.Decorators
{
    /// <summary>
    /// 客户端占位视觉装饰器：工业垃圾压缩机（2×3）与无人机交易站（2×2）。
    /// 所有建模均使用程序化基元占位，待后续正式 Blender OBJ 资产就绪后可无痛替换。
    /// </summary>
    public sealed partial class ClientPrefabVisualDecorator
    {
        private static void DecorateTrashCompactor(GameObject prefabRoot)
        {
            Transform vr = EnsureVisualRoot(prefabRoot);

            Material matBase = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_Compactor_Base", new Color(0.18f, 0.20f, 0.23f, 1f), 0.72f, 0.42f, Color.black);
            Material matBody = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_Compactor_Body", new Color(0.22f, 0.38f, 0.34f, 1f), 0.35f, 0.48f, Color.black);
            Material matSteel = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_Compactor_Steel", new Color(0.56f, 0.60f, 0.64f, 1f), 0.80f, 0.58f, Color.black);
            Material matHazard = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_Compactor_Hazard", new Color(0.92f, 0.68f, 0.10f, 1f), 0.12f, 0.44f, Color.black);
            Material matTrash = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_Compactor_Trash", new Color(0.42f, 0.35f, 0.26f, 1f), 0.05f, 0.22f, Color.black);
            Material matCube = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_Compactor_Cube", new Color(0.48f, 0.44f, 0.36f, 1f), 0.12f, 0.28f, Color.black);
            Material matProgress = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_Compactor_Progress", new Color(0.14f, 0.88f, 0.96f, 1f), 0.10f, 0.75f,
                new Color(0.10f, 0.62f, 0.72f, 1f));
            Material matLed = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_Compactor_Led", new Color(0.14f, 0.96f, 0.62f, 1f), 0.10f, 0.80f,
                new Color(0.14f, 0.96f, 0.62f, 1f));

            // 四角支撑脚（抬高主体底面，保留甲板电缆通道）
            float[] legX = new float[] { -1.16f, 1.16f };
            float[] legZ = new float[] { -1.88f, 1.88f };
            for (int ix = 0; ix < legX.Length; ix++)
            {
                for (int iz = 0; iz < legZ.Length; iz++)
                {
                    CreateVisualPart("Leg_" + ix + "_" + iz, PrimitiveType.Cube, vr,
                        new Vector3(legX[ix], 0.16f, legZ[iz]),
                        new Vector3(0.32f, 0.32f, 0.32f), Quaternion.identity, matBase);
                }
            }

            // 主底盘与压缩腔体（2×3）
            CreateVisualPart("ChassisBase", PrimitiveType.Cube, vr,
                new Vector3(0f, 0.34f, 0f), new Vector3(2.64f, 0.32f, 4.10f), Quaternion.identity, matBase);
            CreateVisualPart("PressChamber", PrimitiveType.Cube, vr,
                new Vector3(0f, 1.05f, -0.35f), new Vector3(2.44f, 1.12f, 2.75f), Quaternion.identity, matBody);

            // 顶部进料漏斗边框
            CreateVisualPart("HopperRimFront", PrimitiveType.Cube, vr,
                new Vector3(0f, 1.82f, 0.85f), new Vector3(2.40f, 0.42f, 0.16f), Quaternion.identity, matHazard);
            CreateVisualPart("HopperRimBack", PrimitiveType.Cube, vr,
                new Vector3(0f, 1.82f, -1.55f), new Vector3(2.40f, 0.42f, 0.16f), Quaternion.identity, matHazard);
            CreateVisualPart("HopperRimLeft", PrimitiveType.Cube, vr,
                new Vector3(-1.12f, 1.82f, -0.35f), new Vector3(0.16f, 0.42f, 2.40f), Quaternion.identity, matSteel);
            CreateVisualPart("HopperRimRight", PrimitiveType.Cube, vr,
                new Vector3(1.12f, 1.82f, -0.35f), new Vector3(0.16f, 0.42f, 2.40f), Quaternion.identity, matSteel);

            // 动态垃圾料位占位块
            GameObject hopperFill = CreateVisualPart("HopperFillVisual", PrimitiveType.Cube, vr,
                new Vector3(0f, 1.62f, -0.35f), new Vector3(1.98f, 0.30f, 2.08f), Quaternion.identity, matTrash);
            hopperFill.SetActive(false);

            // 顶部龙门架与往复液压压头
            CreateVisualPart("GantryLeft", PrimitiveType.Cube, vr,
                new Vector3(-1.05f, 2.24f, -0.35f), new Vector3(0.22f, 0.90f, 0.32f), Quaternion.identity, matSteel);
            CreateVisualPart("GantryRight", PrimitiveType.Cube, vr,
                new Vector3(1.05f, 2.24f, -0.35f), new Vector3(0.22f, 0.90f, 0.32f), Quaternion.identity, matSteel);
            CreateVisualPart("GantryBeam", PrimitiveType.Cube, vr,
                new Vector3(0f, 2.66f, -0.35f), new Vector3(2.36f, 0.24f, 0.46f), Quaternion.identity, matHazard);

            GameObject pressRam = new GameObject("PressRamPivot");
            pressRam.transform.SetParent(vr, false);
            pressRam.transform.localPosition = new Vector3(0f, 2.18f, -0.35f);
            CreateVisualPart("HydraulicPiston", PrimitiveType.Cylinder, pressRam.transform,
                new Vector3(0f, 0.22f, 0f), new Vector3(0.24f, 0.32f, 0.24f), Quaternion.identity, matSteel);
            CreateVisualPart("PressPlate", PrimitiveType.Cube, pressRam.transform,
                new Vector3(0f, -0.06f, 0f), new Vector3(1.86f, 0.16f, 1.92f), Quaternion.identity, matBase);

            // 前置出料平台与成品垃圾块堆叠占位（最多显示 4 块）
            CreateVisualPart("OutputChuteBase", PrimitiveType.Cube, vr,
                new Vector3(0f, 0.62f, 1.56f), new Vector3(1.90f, 0.18f, 1.18f), Quaternion.identity, matSteel);

            GameObject[] cubeVisuals = new GameObject[4];
            Vector3[] cubeOffsets = new Vector3[]
            {
                new Vector3(-0.42f, 0.90f, 1.52f),
                new Vector3(0.42f, 0.90f, 1.52f),
                new Vector3(-0.42f, 1.28f, 1.52f),
                new Vector3(0.42f, 1.28f, 1.52f)
            };
            for (int i = 0; i < cubeOffsets.Length; i++)
            {
                cubeVisuals[i] = CreateVisualPart("OutputCube_" + i, PrimitiveType.Cube, vr,
                    cubeOffsets[i], new Vector3(0.36f, 0.36f, 0.36f), Quaternion.identity, matCube);
                cubeVisuals[i].SetActive(false);
            }

            // 前后传送带接口法兰（对齐 Y = 0.65m）
            CreateVisualPart("InletFlange", PrimitiveType.Cube, vr,
                new Vector3(0f, IndustrialItemVisuals.StandardConveyorSurfaceY, -2.14f),
                new Vector3(0.92f, 0.16f, 0.22f), Quaternion.identity, matHazard);
            CreateVisualPart("OutletFlange", PrimitiveType.Cube, vr,
                new Vector3(0f, IndustrialItemVisuals.StandardConveyorSurfaceY, 2.14f),
                new Vector3(0.92f, 0.16f, 0.22f), Quaternion.identity, matHazard);

            // 前面板进度条与电源按钮/指示灯
            CreateVisualPart("ControlBox", PrimitiveType.Cube, vr,
                new Vector3(1.10f, 1.22f, 2.04f), new Vector3(0.36f, 0.44f, 0.20f), Quaternion.identity, matBase);
            GameObject ledObj = CreateVisualPart("StatusLed", PrimitiveType.Sphere, vr,
                new Vector3(1.10f, 1.38f, 2.15f), new Vector3(0.10f, 0.10f, 0.10f), Quaternion.identity, matLed);
            CreateVisualPart("PowerButtonCap", PrimitiveType.Cube, vr,
                new Vector3(1.10f, 1.20f, 2.15f), new Vector3(0.16f, 0.12f, 0.08f), Quaternion.identity, matHazard);

            CreateVisualPart("ProgressFrame", PrimitiveType.Cube, vr,
                new Vector3(0f, 1.54f, 1.04f), new Vector3(1.70f, 0.14f, 0.08f), Quaternion.identity, matBase);
            GameObject progressBar = CreateVisualPart("ProgressBar", PrimitiveType.Cube, vr,
                new Vector3(0f, 1.54f, 1.09f), new Vector3(0.04f, 0.08f, 0.04f), Quaternion.identity, matProgress);

            TrashCompactorNode node = prefabRoot.GetComponent<TrashCompactorNode>();
            if (node != null)
            {
                node.pressRamTransform = pressRam.transform;
                node.hopperFillTransform = hopperFill.transform;
                node.progressBarTransform = progressBar.transform;
                node.statusLedRenderer = ledObj.GetComponent<Renderer>();
                node.outputCubeVisuals = cubeVisuals;
            }
        }

        private static void DecorateDroneTradingStation(GameObject prefabRoot)
        {
            Transform vr = EnsureVisualRoot(prefabRoot);

            Material matBase = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_DroneStation_Base", new Color(0.17f, 0.20f, 0.24f, 1f), 0.72f, 0.45f, Color.black);
            Material matDeck = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_DroneStation_Deck", new Color(0.24f, 0.28f, 0.33f, 1f), 0.55f, 0.40f, Color.black);
            Material matHazard = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_DroneStation_Hazard", new Color(0.94f, 0.68f, 0.12f, 1f), 0.14f, 0.48f, Color.black);
            Material matConsole = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_DroneStation_Console", new Color(0.18f, 0.34f, 0.42f, 1f), 0.32f, 0.50f, Color.black);
            Material matScreen = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_DroneStation_Screen", new Color(0.05f, 0.10f, 0.14f, 1f), 0.05f, 0.85f, Color.black);
            Material matLed = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_DroneStation_Led", new Color(0.14f, 0.96f, 0.62f, 1f), 0.10f, 0.85f,
                new Color(0.14f, 0.96f, 0.62f, 1f));
            Material matBeacon = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_DroneStation_Beacon", new Color(1.0f, 0.56f, 0.08f, 1f), 0.10f, 0.85f,
                new Color(1.0f, 0.56f, 0.08f, 1f));
            Material matDroneBody = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_Drone_Body", new Color(0.84f, 0.88f, 0.92f, 1f), 0.35f, 0.62f, Color.black);
            Material matRotor = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_Drone_Rotor", new Color(0.12f, 0.14f, 0.16f, 1f), 0.65f, 0.50f, Color.black);
            Material matCargo = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_Drone_Cargo", new Color(0.72f, 0.50f, 0.24f, 1f), 0.10f, 0.25f, Color.black);

            // 2×2 停机坪四角支腿 + 平台甲板（底面抬高至 Y >= 0.14m）
            float[] legPos = new float[] { -1.20f, 1.20f };
            for (int ix = 0; ix < legPos.Length; ix++)
            {
                for (int iz = 0; iz < legPos.Length; iz++)
                {
                    CreateVisualPart("PadLeg_" + ix + "_" + iz, PrimitiveType.Cube, vr,
                        new Vector3(legPos[ix], 0.16f, legPos[iz]),
                        new Vector3(0.28f, 0.32f, 0.28f), Quaternion.identity, matBase);
                }
            }

            CreateVisualPart("LandingPadDeck", PrimitiveType.Cube, vr,
                new Vector3(0f, 0.38f, -0.15f), new Vector3(2.74f, 0.36f, 2.46f), Quaternion.identity, matDeck);

            // 停机坪 "H" 黄色标线
            CreateVisualPart("HelipadMarkL", PrimitiveType.Cube, vr,
                new Vector3(-0.42f, 0.57f, -0.22f), new Vector3(0.12f, 0.02f, 1.06f), Quaternion.identity, matHazard);
            CreateVisualPart("HelipadMarkR", PrimitiveType.Cube, vr,
                new Vector3(0.42f, 0.57f, -0.22f), new Vector3(0.12f, 0.02f, 1.06f), Quaternion.identity, matHazard);
            CreateVisualPart("HelipadMarkMid", PrimitiveType.Cube, vr,
                new Vector3(0f, 0.57f, -0.22f), new Vector3(0.84f, 0.02f, 0.12f), Quaternion.identity, matHazard);

            // 左右传送带法兰（对齐 Y = 0.65m）
            CreateVisualPart("LeftInletFlange", PrimitiveType.Cube, vr,
                new Vector3(-1.40f, IndustrialItemVisuals.StandardConveyorSurfaceY, 0f),
                new Vector3(0.22f, 0.16f, 0.88f), Quaternion.identity, matHazard);
            CreateVisualPart("RightOutletFlange", PrimitiveType.Cube, vr,
                new Vector3(1.40f, IndustrialItemVisuals.StandardConveyorSurfaceY, 0f),
                new Vector3(0.22f, 0.16f, 0.88f), Quaternion.identity, matHazard);

            // 后置通信天线与导航信标灯
            CreateVisualPart("AntennaMast", PrimitiveType.Cylinder, vr,
                new Vector3(-1.12f, 1.48f, -1.16f), new Vector3(0.08f, 1.00f, 0.08f), Quaternion.identity, matBase);
            GameObject beaconObj = CreateVisualPart("BeaconLed", PrimitiveType.Sphere, vr,
                new Vector3(-1.12f, 2.52f, -1.16f), new Vector3(0.14f, 0.14f, 0.14f), Quaternion.identity, matBeacon);

            // 前方操作台 + 3D 终端显示屏 + 按键 + 左右料仓
            CreateVisualPart("ConsoleBase", PrimitiveType.Cube, vr,
                new Vector3(0f, 0.64f, 0.96f), new Vector3(2.44f, 0.72f, 0.48f), Quaternion.identity, matConsole);
            CreateVisualPart("ScreenBezel", PrimitiveType.Cube, vr,
                new Vector3(0f, 1.56f, 1.02f), new Vector3(1.26f, 1.02f, 0.14f), Quaternion.identity, matBase);

            // 3D MFD 屏幕平面（朝向 +Z 面对玩家，使用 Quad 旋转 180° 使正面法线朝 +Z）
            GameObject screenObj = CreateVisualPart("TradeMfdScreen", PrimitiveType.Quad, vr,
                new Vector3(0f, 1.56f, 1.10f), new Vector3(1.12f, 0.90f, 1f), Quaternion.Euler(0f, 180f, 0f), matScreen);

            GameObject statusLedObj = CreateVisualPart("StatusLed", PrimitiveType.Sphere, vr,
                new Vector3(0.54f, 1.98f, 1.10f), new Vector3(0.08f, 0.08f, 0.08f), Quaternion.identity, matLed);

            // 物理按键帽：上一商品 / 下一商品 / 电源开关
            CreateVisualPart("BtnPrevCap", PrimitiveType.Cube, vr,
                new Vector3(-0.14f, 1.02f, 1.18f), new Vector3(0.16f, 0.06f, 0.14f), Quaternion.identity, matHazard);
            CreateVisualPart("BtnNextCap", PrimitiveType.Cube, vr,
                new Vector3(0.14f, 1.02f, 1.18f), new Vector3(0.16f, 0.06f, 0.14f), Quaternion.identity, matHazard);
            CreateVisualPart("BtnPowerCap", PrimitiveType.Cube, vr,
                new Vector3(0.46f, 1.02f, 1.18f), new Vector3(0.16f, 0.06f, 0.14f), Quaternion.identity, matLed);

            // 左前垃圾块投料仓 & 右前货舱（含动态货物箱占位）
            CreateVisualPart("CurrencyBayFrame", PrimitiveType.Cube, vr,
                new Vector3(-0.92f, 0.88f, 1.04f), new Vector3(0.50f, 0.44f, 0.44f), Quaternion.identity, matBase);
            CreateVisualPart("OutputBayFrame", PrimitiveType.Cube, vr,
                new Vector3(0.92f, 0.84f, 1.04f), new Vector3(0.52f, 0.36f, 0.46f), Quaternion.identity, matBase);
            GameObject cargoCrate = CreateVisualPart("OutputCargoCrate", PrimitiveType.Cube, vr,
                new Vector3(0.92f, 1.10f, 1.04f), new Vector3(0.36f, 0.32f, 0.36f), Quaternion.identity, matCargo);
            cargoCrate.SetActive(false);

            // 占位四旋翼货运无人机（停泊在停机坪中央 (0, 0.78, -0.22)）
            GameObject droneRoot = new GameObject("PlaceholderDrone");
            droneRoot.transform.SetParent(vr, false);
            droneRoot.transform.localPosition = new Vector3(0f, 0.78f, -0.22f);

            CreateVisualPart("DroneHull", PrimitiveType.Cube, droneRoot.transform,
                Vector3.zero, new Vector3(0.54f, 0.18f, 0.62f), Quaternion.identity, matDroneBody);
            CreateVisualPart("DroneAccent", PrimitiveType.Cube, droneRoot.transform,
                new Vector3(0f, 0.10f, 0f), new Vector3(0.42f, 0.04f, 0.46f), Quaternion.identity, matHazard);
            CreateVisualPart("DroneCargoPod", PrimitiveType.Cube, droneRoot.transform,
                new Vector3(0f, -0.14f, 0f), new Vector3(0.34f, 0.14f, 0.36f), Quaternion.identity, matBase);

            Transform[] rotors = new Transform[4];
            Vector3[] armDirs = new Vector3[]
            {
                new Vector3(-0.48f, 0.06f, 0.48f),
                new Vector3(0.48f, 0.06f, 0.48f),
                new Vector3(-0.48f, 0.06f, -0.48f),
                new Vector3(0.48f, 0.06f, -0.48f)
            };
            for (int i = 0; i < armDirs.Length; i++)
            {
                Vector3 tip = armDirs[i];
                CreateVisualPart("DroneArm_" + i, PrimitiveType.Cube, droneRoot.transform,
                    tip * 0.5f, new Vector3(0.10f, 0.06f, 0.58f),
                    Quaternion.LookRotation(new Vector3(tip.x, 0f, tip.z).normalized, Vector3.up), matBase);

                GameObject rotorPivot = new GameObject("DroneRotor_" + i);
                rotorPivot.transform.SetParent(droneRoot.transform, false);
                rotorPivot.transform.localPosition = tip + new Vector3(0f, 0.06f, 0f);
                CreateVisualPart("BladeA", PrimitiveType.Cube, rotorPivot.transform,
                    Vector3.zero, new Vector3(0.44f, 0.02f, 0.06f), Quaternion.identity, matRotor);
                CreateVisualPart("BladeB", PrimitiveType.Cube, rotorPivot.transform,
                    Vector3.zero, new Vector3(0.06f, 0.02f, 0.44f), Quaternion.identity, matRotor);
                rotors[i] = rotorPivot.transform;
            }

            DroneTradingStationNode node = prefabRoot.GetComponent<DroneTradingStationNode>();
            if (node != null)
            {
                node.screenRenderer = screenObj.GetComponent<Renderer>();
                node.statusLedRenderer = statusLedObj.GetComponent<Renderer>();
                node.beaconLedRenderer = beaconObj.GetComponent<Renderer>();
                node.droneTransform = droneRoot.transform;
                node.droneRotorTransforms = rotors;
                node.cargoCrateTransform = cargoCrate.transform;
            }
        }
    }
}
