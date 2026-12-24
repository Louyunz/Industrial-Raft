using IndustrialRaft.Machines;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Client.Decorators
{
    /// <summary>
    /// 客户端视觉装饰器：浅海自动采矿平台（2×2 占位精简工业模型）与深海自动采矿平台（3×3 中央镂空井架占位模型）。
    /// </summary>
    public sealed partial class ClientPrefabVisualDecorator
    {
        private static void DecorateShallowMiningPlatform(GameObject prefabRoot)
        {
            Transform vr = EnsureVisualRoot(prefabRoot);
            vr.localPosition = Vector3.zero;
            vr.localRotation = Quaternion.identity;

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

            // 2×2 钢架底座（底面抬高 0.14m 方便电缆穿过）
            AddMiningPrimitive(vr, "BaseDeck", PrimitiveType.Cube, new Vector3(0f, 0.24f, 0f), new Vector3(2.76f, 0.20f, 2.76f), Quaternion.identity, matIron);
            AddMiningPrimitive(vr, "HazardTrimFront", PrimitiveType.Cube, new Vector3(0f, 0.35f, 1.34f), new Vector3(2.70f, 0.08f, 0.10f), Quaternion.identity, matHazard);
            AddMiningPrimitive(vr, "PumpHousing", PrimitiveType.Cube, new Vector3(0.58f, 0.92f, -0.35f), new Vector3(1.18f, 1.16f, 1.50f), Quaternion.identity, matHull);
            AddMiningPrimitive(vr, "SeparatorDrum", PrimitiveType.Cylinder, new Vector3(0.58f, 1.62f, -0.35f), new Vector3(0.76f, 0.36f, 0.76f), Quaternion.identity, matIron);

            // 前置 +Z 传送带出料口框架（承载面 Y=0.65m）
            AddMiningPrimitive(vr, "OutPortalBase", PrimitiveType.Cube, new Vector3(0.55f, 0.56f, 1.24f), new Vector3(0.76f, 0.18f, 0.52f), Quaternion.identity, matIron);
            AddMiningPrimitive(vr, "OutPortalTop", PrimitiveType.Cube, new Vector3(0.55f, 1.22f, 1.24f), new Vector3(0.76f, 0.10f, 0.52f), Quaternion.identity, matHazard);

            // 左侧 3D 筛选终端机柜 + ScreenQuad（面向 +Z）
            AddMiningPrimitive(vr, "ConsolePedestal", PrimitiveType.Cube, new Vector3(-0.62f, 0.95f, 0.88f), new Vector3(1.12f, 1.24f, 0.44f), Quaternion.identity, matDark);
            AddMiningPrimitive(vr, "PowerSwitchBox", PrimitiveType.Cube, new Vector3(-1.24f, 1.10f, 0.88f), new Vector3(0.18f, 0.30f, 0.22f), Quaternion.identity, matHazard);
            GameObject screenObj = AddMiningPrimitive(vr, "ScreenQuad", PrimitiveType.Quad, new Vector3(-0.62f, 1.14f, 1.11f), new Vector3(0.96f, 0.76f, 1f), Quaternion.Euler(0f, 180f, 0f), matScreen);
            GameObject ledObj = AddMiningPrimitive(vr, "StatusLed", PrimitiveType.Sphere, new Vector3(-1.24f, 1.32f, 0.88f), new Vector3(0.14f, 0.14f, 0.14f), Quaternion.identity, matLed);

            // 声呐转头 + 水下采掘吸臂（占位动画骨架）
            GameObject sonarPivot = new GameObject("SonarHeadPivot");
            sonarPivot.transform.SetParent(vr, false);
            sonarPivot.transform.localPosition = new Vector3(-0.62f, 1.72f, -0.58f);
            AddMiningPrimitive(sonarPivot.transform, "SonarMast", PrimitiveType.Cylinder, new Vector3(0f, 0.22f, 0f), new Vector3(0.14f, 0.26f, 0.14f), Quaternion.identity, matIron);
            AddMiningPrimitive(sonarPivot.transform, "SonarBar", PrimitiveType.Cube, new Vector3(0f, 0.50f, 0f), new Vector3(0.78f, 0.12f, 0.14f), Quaternion.identity, matHazard);

            GameObject boomPivot = new GameObject("HarvestBoomPivot");
            boomPivot.transform.SetParent(vr, false);
            boomPivot.transform.localPosition = new Vector3(-0.62f, 1.05f, -1.05f);
            AddMiningPrimitive(boomPivot.transform, "BoomArm", PrimitiveType.Cylinder, new Vector3(0f, -0.75f, -0.35f), new Vector3(0.20f, 0.95f, 0.20f), Quaternion.Euler(22f, 0f, 0f), matIron);
            AddMiningPrimitive(boomPivot.transform, "SuctionHead", PrimitiveType.Cylinder, new Vector3(0f, -1.62f, -0.70f), new Vector3(0.42f, 0.18f, 0.42f), Quaternion.Euler(22f, 0f, 0f), matHazard);

            ShallowMiningPlatformNode node = prefabRoot.GetComponent<ShallowMiningPlatformNode>();
            if (node != null)
            {
                node.screenRenderer = screenObj.GetComponent<Renderer>();
                node.statusLedRenderer = ledObj.GetComponent<Renderer>();
                node.sonarHeadPivot = sonarPivot.transform;
                node.harvestBoomPivot = boomPivot.transform;
            }
        }

        private static void DecorateDeepMiningPlatform(GameObject prefabRoot)
        {
            Transform vr = EnsureVisualRoot(prefabRoot);
            vr.localPosition = DeepMiningPlatformNode.CenterLocalOffset;
            vr.localRotation = Quaternion.identity;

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

            // 3×3 环形甲板框架（中央 1.5m×1.5m 镂空钻井月池）
            AddMiningPrimitive(vr, "DeckNorth", PrimitiveType.Cube, new Vector3(0f, 0.26f, 1.48f), new Vector3(4.30f, 0.24f, 1.34f), Quaternion.identity, matIron);
            AddMiningPrimitive(vr, "DeckSouth", PrimitiveType.Cube, new Vector3(0f, 0.26f, -1.48f), new Vector3(4.30f, 0.24f, 1.34f), Quaternion.identity, matIron);
            AddMiningPrimitive(vr, "DeckWest", PrimitiveType.Cube, new Vector3(-1.48f, 0.26f, 0f), new Vector3(1.34f, 0.24f, 1.62f), Quaternion.identity, matIron);
            AddMiningPrimitive(vr, "DeckEast", PrimitiveType.Cube, new Vector3(1.48f, 0.26f, 0f), new Vector3(1.34f, 0.24f, 1.62f), Quaternion.identity, matIron);

            // 四角重型井架立柱 + 顶部天车横梁（高度 4.6m）
            float legOff = 1.05f;
            AddMiningPrimitive(vr, "DerrickLegFL", PrimitiveType.Cube, new Vector3(-legOff, 2.35f, legOff), new Vector3(0.24f, 4.20f, 0.24f), Quaternion.identity, matHull);
            AddMiningPrimitive(vr, "DerrickLegFR", PrimitiveType.Cube, new Vector3(legOff, 2.35f, legOff), new Vector3(0.24f, 4.20f, 0.24f), Quaternion.identity, matHull);
            AddMiningPrimitive(vr, "DerrickLegBL", PrimitiveType.Cube, new Vector3(-legOff, 2.35f, -legOff), new Vector3(0.24f, 4.20f, 0.24f), Quaternion.identity, matHull);
            AddMiningPrimitive(vr, "DerrickLegBR", PrimitiveType.Cube, new Vector3(legOff, 2.35f, -legOff), new Vector3(0.24f, 4.20f, 0.24f), Quaternion.identity, matHull);
            AddMiningPrimitive(vr, "DerrickCrown", PrimitiveType.Cube, new Vector3(0f, 4.48f, 0f), new Vector3(2.45f, 0.28f, 2.45f), Quaternion.identity, matHazard);
            AddMiningPrimitive(vr, "RotaryDriveHead", PrimitiveType.Cylinder, new Vector3(0f, 3.85f, 0f), new Vector3(0.95f, 0.45f, 0.95f), Quaternion.identity, matIron);

            // 中央可升降旋转钻杆（挂在 DrillStringPivot 下）
            GameObject drillPivot = new GameObject("DrillStringPivot");
            drillPivot.transform.SetParent(vr, false);
            drillPivot.transform.localPosition = new Vector3(0f, 0.85f, 0f);
            AddMiningPrimitive(drillPivot.transform, "DrillPipe", PrimitiveType.Cylinder, new Vector3(0f, 1.5f, 0f), new Vector3(0.24f, 4.4f, 0.24f), Quaternion.identity, matIron);
            AddMiningPrimitive(drillPivot.transform, "DrillAugerFlange", PrimitiveType.Cylinder, new Vector3(0f, -2.7f, 0f), new Vector3(0.56f, 0.30f, 0.56f), Quaternion.identity, matHazard);

            // 后置 -Z 淡水冷却法兰 + 液位视窗罐
            AddMiningPrimitive(vr, "WaterInletFlange", PrimitiveType.Cylinder, new Vector3(0f, 0.14f, -2.18f), new Vector3(0.26f, 0.16f, 0.26f), Quaternion.Euler(90f, 0f, 0f), matPipeBlue);
            AddMiningPrimitive(vr, "CoolantTankFrame", PrimitiveType.Cube, new Vector3(1.48f, 1.12f, -1.25f), new Vector3(0.76f, 1.56f, 0.76f), Quaternion.identity, matIron);
            GameObject waterLevel = AddMiningPrimitive(vr, "CoolantWaterLevel", PrimitiveType.Cube, new Vector3(1.48f, 0.98f, -1.25f), new Vector3(0.56f, 1.18f, 0.80f), Quaternion.identity, matWater);

            // 左侧 -X 钻头补给仓 + 前置 +Z 出料口
            AddMiningPrimitive(vr, "DrillBitBayBox", PrimitiveType.Cube, new Vector3(-1.85f, 0.82f, 0f), new Vector3(0.76f, 0.88f, 0.92f), Quaternion.identity, matHazard);
            AddMiningPrimitive(vr, "OutputPortalBase", PrimitiveType.Cube, new Vector3(0f, 0.56f, 1.98f), new Vector3(0.76f, 0.18f, 0.54f), Quaternion.identity, matIron);
            AddMiningPrimitive(vr, "OutputPortalTop", PrimitiveType.Cube, new Vector3(0f, 1.22f, 1.98f), new Vector3(0.76f, 0.10f, 0.54f), Quaternion.identity, matHazard);

            // 前左 3D 声呐终端（面向 +Z）
            AddMiningPrimitive(vr, "SonarConsole", PrimitiveType.Cube, new Vector3(-1.38f, 1.05f, 1.62f), new Vector3(1.18f, 1.38f, 0.46f), Quaternion.identity, matDark);
            AddMiningPrimitive(vr, "PowerSwitchBox", PrimitiveType.Cube, new Vector3(1.48f, 1.05f, 1.62f), new Vector3(0.32f, 0.42f, 0.30f), Quaternion.identity, matHazard);
            GameObject screenObj = AddMiningPrimitive(vr, "ScreenQuad", PrimitiveType.Quad, new Vector3(-1.38f, 1.24f, 1.86f), new Vector3(1.02f, 0.82f, 1f), Quaternion.Euler(0f, 180f, 0f), matScreen);
            GameObject ledObj = AddMiningPrimitive(vr, "StatusLed", PrimitiveType.Sphere, new Vector3(1.48f, 1.42f, 1.62f), new Vector3(0.18f, 0.18f, 0.18f), Quaternion.identity, matLed);

            DeepMiningPlatformNode node = prefabRoot.GetComponent<DeepMiningPlatformNode>();
            if (node != null)
            {
                node.screenRenderer = screenObj.GetComponent<Renderer>();
                node.statusLedRenderer = ledObj.GetComponent<Renderer>();
                node.drillStringPivot = drillPivot.transform;
                node.waterLevelTransform = waterLevel.transform;
            }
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
