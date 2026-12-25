using System;
using System.Collections.Generic;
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
            vr.localPosition = Vector3.zero;
            vr.localRotation = Quaternion.identity;

            FarmBotStationNode node = prefabRoot.GetComponent<FarmBotStationNode>();

            Texture2D stationAoOverlay = ProceduralAssetFactory.LoadBakedAoDetailTexture(
                "IndustrialRaft.Assets.farm_bot_station_ao.png",
                "IR_FarmStation_ContactAO_Overlay",
                0.74f);

            Material matIron = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Farm_CastIron", new Color(0.20f, 0.22f, 0.25f, 1f), 0.72f, 0.48f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.40f, 2961, 1.10f),
                stationAoOverlay);
            Material matSteel = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Farm_Steel", new Color(0.48f, 0.51f, 0.55f, 1f), 0.80f, 0.60f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.26f, 2965, 1.20f),
                stationAoOverlay);
            Material matAgro = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Farm_AgroHull", new Color(0.24f, 0.43f, 0.30f, 1f), 0.18f, 0.54f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.28f, 2963, 1.18f),
                stationAoOverlay);
            Material matAgroTeal = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Farm_AgroTeal", new Color(0.16f, 0.36f, 0.38f, 1f), 0.20f, 0.54f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.26f, 2964, 1.20f),
                stationAoOverlay);
            Material matWood = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Farm_Wood", new Color(0.50f, 0.34f, 0.20f, 1f), 0.02f, 0.16f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredWood, 0.88f, 2966, 1.20f),
                stationAoOverlay);
            Material matHazard = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Farm_Hazard", new Color(0.88f, 0.66f, 0.14f, 1f), 0.10f, 0.48f,
                    ProceduralAssetFactory.WeatheringStyle.HazardStripes, 0.28f, 2967, 1.32f),
                stationAoOverlay);
            Material matBrass = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Farm_Brass", new Color(0.82f, 0.64f, 0.25f, 1f), 0.90f, 0.70f,
                    ProceduralAssetFactory.WeatheringStyle.OxidizedCopper, 0.16f, 2968, 1.35f),
                stationAoOverlay);
            Material matDark = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Farm_Dark", new Color(0.13f, 0.15f, 0.18f, 1f), 0.24f, 0.52f,
                    ProceduralAssetFactory.WeatheringStyle.DarkConsole, 0.24f, 2969, 1.30f),
                stationAoOverlay);
            Material matRubber = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateSolidMaterial(
                    "IR_Farm_Rubber", new Color(0.11f, 0.12f, 0.13f, 1f), 0.02f, 0.22f, Color.black),
                stationAoOverlay);
            Material matPowerRed = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateSolidMaterial(
                    "IR_Farm_PowerRed", new Color(0.82f, 0.18f, 0.14f, 1f), 0.14f, 0.62f, Color.black),
                stationAoOverlay);
            Material matDial = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateSolidMaterial(
                    "IR_Farm_Dial", new Color(0.88f, 0.85f, 0.76f, 1f), 0.02f, 0.74f, Color.black),
                stationAoOverlay);
            Material matDishRot = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Farm_DishRot", new Color(0.64f, 0.68f, 0.70f, 1f), 0.58f, 0.64f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.18f, 2970, 1.25f),
                stationAoOverlay);
            Material matFanRot = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Farm_FanRot", new Color(0.76f, 0.56f, 0.20f, 1f), 0.82f, 0.64f,
                    ProceduralAssetFactory.WeatheringStyle.OxidizedCopper, 0.16f, 2972, 1.30f),
                stationAoOverlay);

            // Dynamic / unbaked emissive & terminal materials (raw UV0 preserved)
            Material matStatusLed = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_Farm_StatusLed", new Color(0.14f, 0.96f, 0.58f, 1f), 0.05f, 0.85f, new Color(0.14f, 0.96f, 0.58f, 1f) * 1.2f);
            Material matChannelLed = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_Farm_ChannelLed", new Color(0.16f, 0.88f, 1.0f, 1f), 0.08f, 0.82f, new Color(0.16f, 0.88f, 1.0f, 1f) * 1.4f);
            Material matFilterLed = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_Farm_FilterLed", new Color(0.16f, 0.86f, 1.0f, 1f), 0.05f, 0.80f, Color.black);
            Material matChargingPad = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_Farm_ChargingPad", new Color(0.12f, 0.95f, 0.68f, 1f), 0.05f, 0.82f, new Color(0.12f, 0.95f, 0.68f, 1f) * 1.1f);
            Material matRedTerm = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_Farm_RedTerm", new Color(0.86f, 0.18f, 0.15f, 1f), 0.38f, 0.60f, Color.black);
            Material matBlueTerm = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_Farm_BlueTerm", new Color(0.16f, 0.44f, 0.88f, 1f), 0.38f, 0.60f, Color.black);

            Dictionary<string, Material> matMap = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);
            matMap["Mat_CastIron"] = matIron;
            matMap["Mat_WeatheredSteel"] = matSteel;
            matMap["Mat_AgroHull"] = matAgro;
            matMap["Mat_AgroTeal"] = matAgroTeal;
            matMap["Mat_WoodTrim"] = matWood;
            matMap["Mat_HazardYellow"] = matHazard;
            matMap["Mat_Brass"] = matBrass;
            matMap["Mat_DarkPanel"] = matDark;
            matMap["Mat_Rubber"] = matRubber;
            matMap["Mat_PowerRed"] = matPowerRed;
            matMap["Mat_InstrumentDial"] = matDial;
            matMap["Mat_DishRot"] = matDishRot;
            matMap["Mat_FanRot"] = matFanRot;
            matMap["Mat_StatusLed"] = matStatusLed;
            matMap["Mat_ChannelLed"] = matChannelLed;
            matMap["Mat_FilterLed"] = matFilterLed;
            matMap["Mat_ChargingPad"] = matChargingPad;
            matMap["Mat_RedTerminal"] = matRedTerm;
            matMap["Mat_BlueTerminal"] = matBlueTerm;

            Dictionary<string, Renderer> parts = ObjMeshLoader.InstantiateParts(
                "IndustrialRaft.Assets.farm_bot_station.obj",
                vr,
                matMap,
                matIron,
                true);

            Renderer tmpRend;

            // Animated Telemetry Dish Pivot @ Unity (+0.44, 1.52, -0.44)
            GameObject antennaDishPivot = new GameObject("FarmAntennaDishPivot");
            antennaDishPivot.transform.SetParent(vr, false);
            antennaDishPivot.transform.localPosition = new Vector3(0.44f, 1.52f, -0.44f);
            antennaDishPivot.transform.localRotation = Quaternion.identity;
            if (parts.TryGetValue("Farm_AntennaDish", out tmpRend) && tmpRend != null)
            {
                tmpRend.transform.SetParent(antennaDishPivot.transform, false);
                tmpRend.transform.localPosition = new Vector3(-0.44f, -1.52f, 0.44f);
            }

            // Animated Rear Cooling Impeller Fan Pivot @ Unity (-0.14, 0.72, -0.535)
            GameObject ventFanPivot = new GameObject("FarmVentFanPivot");
            ventFanPivot.transform.SetParent(vr, false);
            ventFanPivot.transform.localPosition = new Vector3(-0.14f, 0.72f, -0.535f);
            ventFanPivot.transform.localRotation = Quaternion.identity;
            if (parts.TryGetValue("Farm_VentFan", out tmpRend) && tmpRend != null)
            {
                tmpRend.transform.SetParent(ventFanPivot.transform, false);
                tmpRend.transform.localPosition = new Vector3(0.14f, -0.72f, 0.535f);
            }

            if (node != null)
            {
                if (parts.TryGetValue("Farm_StatusLed", out tmpRend)) node.statusLedRenderer = tmpRend;
                if (parts.TryGetValue("Farm_ChannelLed", out tmpRend)) node.channelLedRenderer = tmpRend;
                if (parts.TryGetValue("Farm_FilterLed", out tmpRend)) node.filterLedRenderer = tmpRend;
                if (parts.TryGetValue("Farm_ChargingPad", out tmpRend)) node.chargingPadRenderer = tmpRend;
                node.antennaDishPivot = antennaDishPivot.transform;
                node.ventFanPivot = ventFanPivot.transform;
            }
        }

        private void DecorateFarmFenceBeacon(GameObject prefabRoot)
        {
            Transform vr = EnsureVisualRoot(prefabRoot);
            vr.localPosition = Vector3.zero;
            vr.localRotation = Quaternion.identity;

            FarmFenceBeaconNode node = prefabRoot.GetComponent<FarmFenceBeaconNode>();

            Texture2D beaconAoOverlay = ProceduralAssetFactory.LoadBakedAoDetailTexture(
                "IndustrialRaft.Assets.farm_fence_beacon_ao.png",
                "IR_FenceBeacon_ContactAO_Overlay",
                0.72f);

            Material matIron = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Fence_CastIron", new Color(0.20f, 0.22f, 0.25f, 1f), 0.74f, 0.48f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.36f, 2971, 1.15f),
                beaconAoOverlay);
            Material matSteel = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Fence_Steel", new Color(0.48f, 0.52f, 0.56f, 1f), 0.82f, 0.62f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.22f, 2973, 1.20f),
                beaconAoOverlay);
            Material matBrass = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Fence_Brass", new Color(0.82f, 0.64f, 0.24f, 1f), 0.90f, 0.70f,
                    ProceduralAssetFactory.WeatheringStyle.OxidizedCopper, 0.16f, 2974, 1.35f),
                beaconAoOverlay);
            Material matCopper = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Fence_Copper", new Color(0.82f, 0.44f, 0.20f, 1f), 0.90f, 0.68f,
                    ProceduralAssetFactory.WeatheringStyle.OxidizedCopper, 0.18f, 2975, 1.35f),
                beaconAoOverlay);
            Material matWood = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Fence_Wood", new Color(0.49f, 0.33f, 0.19f, 1f), 0.02f, 0.16f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredWood, 0.88f, 2976, 1.20f),
                beaconAoOverlay);
            Material matHazard = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Fence_Hazard", new Color(0.88f, 0.66f, 0.14f, 1f), 0.10f, 0.48f,
                    ProceduralAssetFactory.WeatheringStyle.HazardStripes, 0.26f, 2977, 1.35f),
                beaconAoOverlay);
            Material matDark = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Fence_Dark", new Color(0.14f, 0.16f, 0.19f, 1f), 0.28f, 0.52f,
                    ProceduralAssetFactory.WeatheringStyle.DarkConsole, 0.24f, 2978, 1.30f),
                beaconAoOverlay);
            Material matEmitterRot = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Fence_EmitterRot", new Color(0.58f, 0.62f, 0.66f, 1f), 0.84f, 0.66f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.18f, 2979, 1.25f),
                beaconAoOverlay);

            // Dynamic / unbaked emissive materials (raw UV0 preserved)
            Material matCrystal = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_Fence_Crystal", new Color(0.16f, 0.88f, 1.0f, 1f), 0.05f, 0.90f, new Color(0.16f, 0.88f, 1.0f, 1f) * 2.0f);
            Material matRing = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_Fence_Ring", new Color(0.16f, 0.88f, 1.0f, 1f), 0.10f, 0.80f, new Color(0.16f, 0.88f, 1.0f, 1f) * 1.2f);

            Dictionary<string, Material> matMap = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);
            matMap["Mat_CastIron"] = matIron;
            matMap["Mat_WeatheredSteel"] = matSteel;
            matMap["Mat_Brass"] = matBrass;
            matMap["Mat_Copper"] = matCopper;
            matMap["Mat_WoodTrim"] = matWood;
            matMap["Mat_HazardYellow"] = matHazard;
            matMap["Mat_DarkPanel"] = matDark;
            matMap["Mat_EmitterRot"] = matEmitterRot;
            matMap["Mat_BeaconCrystal"] = matCrystal;
            matMap["Mat_BeaconRing"] = matRing;

            Dictionary<string, Renderer> parts = ObjMeshLoader.InstantiateParts(
                "IndustrialRaft.Assets.farm_fence_beacon.obj",
                vr,
                matMap,
                matIron,
                true);

            Renderer tmpRend;

            // Rotating Laser-Fence Projector Collar Pivot @ Unity (0, 0.62, 0)
            GameObject emitterRingPivot = new GameObject("FenceEmitterRingPivot");
            emitterRingPivot.transform.SetParent(vr, false);
            emitterRingPivot.transform.localPosition = new Vector3(0f, 0.62f, 0f);
            emitterRingPivot.transform.localRotation = Quaternion.identity;
            if (parts.TryGetValue("Fence_EmitterRing", out tmpRend) && tmpRend != null)
            {
                tmpRend.transform.SetParent(emitterRingPivot.transform, false);
                tmpRend.transform.localPosition = new Vector3(0f, -0.62f, 0f);
            }

            // Hovering & Counter-Rotating Faceted Crystal Core Pivot @ Unity (0, 0.77, 0)
            GameObject crystalPivot = new GameObject("FenceCrystalPivot");
            crystalPivot.transform.SetParent(vr, false);
            crystalPivot.transform.localPosition = new Vector3(0f, 0.77f, 0f);
            crystalPivot.transform.localRotation = Quaternion.identity;
            Renderer crystalRend = null;
            if (parts.TryGetValue("Fence_BeaconCrystal", out tmpRend) && tmpRend != null)
            {
                crystalRend = tmpRend;
                tmpRend.transform.SetParent(crystalPivot.transform, false);
                tmpRend.transform.localPosition = new Vector3(0f, -0.77f, 0f);
            }

            if (node != null)
            {
                node.channelLedRenderer = crystalRend;
                if (parts.TryGetValue("Fence_BeaconRing", out tmpRend)) node.beaconRingRenderer = tmpRend;
                node.emitterRingPivot = emitterRingPivot.transform;
                node.crystalPivot = crystalPivot.transform;
            }
        }
    }
}
