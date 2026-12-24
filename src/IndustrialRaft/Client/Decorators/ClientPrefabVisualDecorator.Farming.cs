using IndustrialRaft.Machines;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Client.Decorators
{
    public sealed partial class ClientPrefabVisualDecorator
    {
        private void DecorateFarmBotStation(GameObject prefabRoot)
        {
            Transform vr = EnsureVisualRoot(prefabRoot);
            FarmBotStationNode node = prefabRoot.GetComponent<FarmBotStationNode>();

            Material matFrame = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_Farm_Frame", new Color(0.24f, 0.27f, 0.30f, 1f), 0.72f, 0.50f,
                ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.34f, 2961, 1.15f);
            Material matAgro = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_Farm_AgroHull", new Color(0.24f, 0.46f, 0.32f, 1f), 0.24f, 0.54f,
                ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.28f, 2963, 1.20f);
            Material matSteel = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_Farm_Steel", new Color(0.58f, 0.62f, 0.66f, 1f), 0.84f, 0.64f,
                ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.18f, 2965, 1.22f);
            Material matHazard = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_Farm_Hazard", new Color(0.92f, 0.68f, 0.16f, 1f), 0.14f, 0.48f,
                ProceduralAssetFactory.WeatheringStyle.HazardStripes, 0.26f, 2967, 1.28f);
            Material matBtnPower = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_Farm_BtnPower", new Color(0.88f, 0.24f, 0.18f, 1f), 0.15f, 0.55f, new Color(0.20f, 0.04f, 0.02f, 1f));
            Material matBtnChannel = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_Farm_BtnChannel", new Color(0.18f, 0.86f, 1.0f, 1f), 0.10f, 0.75f, new Color(0.16f, 0.86f, 1.0f, 1f) * 1.1f);
            Material matFilterBox = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_Farm_FilterBox", new Color(0.14f, 0.52f, 0.62f, 1f), 0.28f, 0.60f, new Color(0.03f, 0.12f, 0.16f, 1f));
            Material matLed = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_Farm_StatusLed", new Color(0.16f, 0.96f, 0.58f, 1f), 0.05f, 0.85f, new Color(0.16f, 0.96f, 0.58f, 1f) * 1.2f);
            Material matFilterLed = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_Farm_FilterLed", new Color(0.16f, 0.86f, 1.0f, 1f), 0.05f, 0.80f, Color.black);

            // 底座与前方机器人充电停泊斜坡
            CreateVisualPart("BaseSkid", PrimitiveType.Cube, vr,
                new Vector3(0f, 0.18f, -0.06f), new Vector3(1.32f, 0.14f, 1.18f), Quaternion.identity, matFrame);
            CreateVisualPart("DockPad", PrimitiveType.Cube, vr,
                new Vector3(0f, 0.05f, 0.54f), new Vector3(0.86f, 0.06f, 0.34f), Quaternion.identity, matHazard);

            // 主机箱与顶部控制拱门
            CreateVisualPart("MainHousing", PrimitiveType.Cube, vr,
                new Vector3(0f, 0.66f, -0.14f), new Vector3(1.10f, 0.82f, 0.84f), Quaternion.identity, matAgro);
            CreateVisualPart("TopCap", PrimitiveType.Cube, vr,
                new Vector3(0f, 1.12f, -0.14f), new Vector3(1.18f, 0.12f, 0.92f), Quaternion.identity, matFrame);

            // 左侧 -X 种子输入导槽 & 右侧 +X 产物输出导槽（严格对齐 Y=0.65m 标准传送带宽度 0.76m）
            CreateVisualPart("SeedInChute", PrimitiveType.Cube, vr,
                new Vector3(-0.64f, 0.62f, 0f), new Vector3(0.26f, 0.22f, 0.76f), Quaternion.identity, matSteel);
            CreateVisualPart("HarvestOutChute", PrimitiveType.Cube, vr,
                new Vector3(0.64f, 0.62f, 0f), new Vector3(0.26f, 0.22f, 0.76f), Quaternion.identity, matSteel);

            // 前方左右实体仓盖（种子投取口 / 产物取料口）
            CreateVisualPart("SeedHatchBox", PrimitiveType.Cube, vr,
                new Vector3(-0.42f, 0.84f, 0.26f), new Vector3(0.32f, 0.30f, 0.18f), Quaternion.identity, matSteel);
            CreateVisualPart("OutputHatchBox", PrimitiveType.Cube, vr,
                new Vector3(0.42f, 0.84f, 0.26f), new Vector3(0.32f, 0.30f, 0.18f), Quaternion.identity, matSteel);

            // 电源开关按键 & 通道切换按键（同时作为通道色灯）
            CreateVisualPart("BtnPower", PrimitiveType.Cube, vr,
                new Vector3(-0.34f, 1.16f, 0.30f), new Vector3(0.16f, 0.12f, 0.14f), Quaternion.identity, matBtnPower);
            GameObject channelLed = CreateVisualPart("ChannelLed", PrimitiveType.Cube, vr,
                new Vector3(0.34f, 1.16f, 0.30f), new Vector3(0.16f, 0.12f, 0.14f), Quaternion.identity, matBtnChannel);

            // 顶部单种子过滤盒与状态灯
            CreateVisualPart("FilterBox", PrimitiveType.Cube, vr,
                new Vector3(0f, 1.28f, -0.18f), new Vector3(0.38f, 0.24f, 0.38f), Quaternion.identity, matFilterBox);
            GameObject filterLed = CreateVisualPart("FilterLed", PrimitiveType.Sphere, vr,
                new Vector3(0f, 1.42f, 0.02f), new Vector3(0.08f, 0.08f, 0.08f), Quaternion.identity, matFilterLed);
            GameObject statusLed = CreateVisualPart("StatusLed", PrimitiveType.Sphere, vr,
                new Vector3(0f, 1.18f, 0.33f), new Vector3(0.11f, 0.11f, 0.11f), Quaternion.identity, matLed);

            // 后部无线电天线（象征电子围栏调度链路）
            CreateVisualPart("AntennaMast", PrimitiveType.Cylinder, vr,
                new Vector3(0.44f, 1.46f, -0.44f), new Vector3(0.04f, 0.30f, 0.04f), Quaternion.identity, matSteel);

            if (node != null)
            {
                node.statusLedRenderer = statusLed.GetComponent<Renderer>();
                node.channelLedRenderer = channelLed.GetComponent<Renderer>();
                node.filterLedRenderer = filterLed.GetComponent<Renderer>();
            }
        }

        private void DecorateFarmFenceBeacon(GameObject prefabRoot)
        {
            Transform vr = EnsureVisualRoot(prefabRoot);
            FarmFenceBeaconNode node = prefabRoot.GetComponent<FarmFenceBeaconNode>();

            Material matBase = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_Fence_Base", new Color(0.24f, 0.27f, 0.30f, 1f), 0.72f, 0.50f,
                ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.30f, 2971, 1.15f);
            Material matMast = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_Fence_Mast", new Color(0.58f, 0.62f, 0.66f, 1f), 0.84f, 0.64f,
                ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.20f, 2973, 1.20f);
            Material matCrystal = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_Fence_Crystal", new Color(0.16f, 0.88f, 1.0f, 1f), 0.05f, 0.90f, new Color(0.16f, 0.88f, 1.0f, 1f) * 2.0f);
            Material matRing = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_Fence_Ring", new Color(0.16f, 0.88f, 1.0f, 1f), 0.10f, 0.80f, new Color(0.16f, 0.88f, 1.0f, 1f) * 1.2f);

            // 紧凑型工业界标底座与立杆
            CreateVisualPart("BeaconBase", PrimitiveType.Cylinder, vr,
                new Vector3(0f, 0.07f, 0f), new Vector3(0.32f, 0.07f, 0.32f), Quaternion.identity, matBase);
            CreateVisualPart("BeaconMast", PrimitiveType.Cylinder, vr,
                new Vector3(0f, 0.36f, 0f), new Vector3(0.09f, 0.28f, 0.09f), Quaternion.identity, matMast);
            GameObject ring = CreateVisualPart("BeaconRing", PrimitiveType.Cylinder, vr,
                new Vector3(0f, 0.64f, 0f), new Vector3(0.22f, 0.03f, 0.22f), Quaternion.identity, matRing);
            GameObject crystal = CreateVisualPart("BeaconCrystal", PrimitiveType.Sphere, vr,
                new Vector3(0f, 0.76f, 0f), new Vector3(0.16f, 0.20f, 0.16f), Quaternion.identity, matCrystal);

            if (node != null)
            {
                node.channelLedRenderer = crystal.GetComponent<Renderer>();
                node.beaconRingRenderer = ring.GetComponent<Renderer>();
            }
        }
    }
}
