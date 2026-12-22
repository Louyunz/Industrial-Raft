using System;
using System.Collections.Generic;
using IndustrialRaft.Machines;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Client.Decorators
{
    public sealed partial class ClientPrefabVisualDecorator
    {
        private static void DecorateOreWasher(GameObject rootObj, List<Item_Base> allItems)
        {
            IndustrialProcessorNode node = rootObj.GetComponent<IndustrialProcessorNode>();
            if (node == null) return;

            Transform visualRoot = EnsureVisualRoot(rootObj);
            visualRoot.localPosition = Vector3.zero;
            visualRoot.localRotation = Quaternion.identity;

            // 混合双 UV 架构（UV0 = 512+ px/m 分材质真实 PBR 平铺 + UV1 = Cycles 接触 AO 叠加）
            Texture2D washAoOverlay = ProceduralAssetFactory.LoadBakedAoDetailTexture(
                "IndustrialRaft.Assets.ore_washer_ao.png",
                "IR_Washer_ContactAO_Overlay",
                0.76f);

            Dictionary<string, Material> matMap = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);
            Material matIron = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Wash_CastIron", new Color(0.21f, 0.23f, 0.26f, 1f), 0.72f, 0.48f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.46f, 131, 1.05f),
                washAoOverlay);
            Material matSteel = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Wash_Steel", new Color(0.45f, 0.48f, 0.52f, 1f), 0.80f, 0.60f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.32f, 239, 1.15f),
                washAoOverlay);
            Material matTeal = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Wash_TealHull", new Color(0.16f, 0.38f, 0.43f, 1f), 0.16f, 0.52f,
                    ProceduralAssetFactory.WeatheringStyle.ChemicalTank, 0.30f, 347, 1.15f),
                washAoOverlay);
            Material matStainless = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Wash_StainlessDrum", new Color(0.76f, 0.80f, 0.85f, 1f), 0.90f, 0.74f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.14f, 449, 1.40f),
                washAoOverlay);
            Material matWood = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Wash_Wood", new Color(0.48f, 0.32f, 0.19f, 1f), 0.02f, 0.16f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredWood, 0.90f, 619, 1.20f),
                washAoOverlay);
            Material matCopper = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Wash_Copper", new Color(0.84f, 0.46f, 0.20f, 1f), 0.90f, 0.70f,
                    ProceduralAssetFactory.WeatheringStyle.OxidizedCopper, 0.16f, 709, 1.35f),
                washAoOverlay);
            Material matBrass = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Wash_Brass", new Color(0.82f, 0.64f, 0.24f, 1f), 0.90f, 0.70f,
                    ProceduralAssetFactory.WeatheringStyle.OxidizedCopper, 0.14f, 773, 1.35f),
                washAoOverlay);
            Material matCeramic = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateSolidMaterial("IR_Wash_Ceramic", new Color(0.86f, 0.84f, 0.78f, 1f), 0.04f, 0.74f, Color.black),
                washAoOverlay);
            Material matHazard = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Wash_Hazard", new Color(0.90f, 0.68f, 0.14f, 1f), 0.10f, 0.48f,
                    ProceduralAssetFactory.WeatheringStyle.HazardStripes, 0.30f, 829, 1.35f),
                washAoOverlay);
            Material matDark = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Wash_Dark", new Color(0.14f, 0.16f, 0.19f, 1f), 0.20f, 0.50f,
                    ProceduralAssetFactory.WeatheringStyle.DarkConsole, 0.28f, 911, 1.35f),
                washAoOverlay);
            Material matRubber = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateSolidMaterial("IR_Wash_Rubber", new Color(0.12f, 0.13f, 0.14f, 1f), 0.02f, 0.22f, Color.black),
                washAoOverlay);
            Material matValveRed = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Wash_ValveRed", new Color(0.66f, 0.16f, 0.13f, 1f), 0.18f, 0.54f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.24f, 941, 1.30f),
                washAoOverlay);
            Material matWaterBlue = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Wash_WaterPipeBlue", new Color(0.10f, 0.48f, 0.76f, 1f), 0.18f, 0.56f,
                    ProceduralAssetFactory.WeatheringStyle.ChemicalTank, 0.22f, 953, 1.30f),
                washAoOverlay);
            Material matSightGlass = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateSolidMaterial("IR_Wash_SightGlass", new Color(0.20f, 0.62f, 0.68f, 1f), 0.10f, 0.86f, Color.black),
                washAoOverlay);
            Material matInstRed = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateSolidMaterial("IR_Wash_InstRed", new Color(0.74f, 0.16f, 0.13f, 1f), 0.12f, 0.62f, Color.black),
                washAoOverlay);
            Material matInstGreen = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateSolidMaterial("IR_Wash_InstGreen", new Color(0.18f, 0.56f, 0.24f, 1f), 0.12f, 0.60f, Color.black),
                washAoOverlay);
            Material matInstYellow = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateSolidMaterial("IR_Wash_InstYellow", new Color(0.88f, 0.68f, 0.12f, 1f), 0.12f, 0.56f, Color.black),
                washAoOverlay);

            Material matWarnHV = ProceduralAssetFactory.CreateWarningDecalMaterial("IR_Wash_WarnHV", 0);
            Material matWarnHot = ProceduralAssetFactory.CreateWarningDecalMaterial("IR_Wash_WarnHot", 1);
            Material matMixSlurry = ProceduralAssetFactory.CreateSolidMaterial("IR_Wash_MixSlurry", new Color(0.12f, 0.32f, 0.36f, 1f), 0.10f, 0.82f, Color.black);
            Material matStream = ProceduralAssetFactory.CreateSolidMaterial("IR_Wash_SlurryStream", new Color(0.18f, 0.62f, 0.68f, 1f), 0.10f, 0.84f, new Color(0.14f, 0.52f, 0.60f, 1f));
            Material matBasinFill = ProceduralAssetFactory.CreateSolidMaterial("IR_Wash_BasinFill", new Color(0.20f, 0.34f, 0.38f, 1f), 0.14f, 0.76f, Color.black);
            Material matLed = ProceduralAssetFactory.CreateSolidMaterial("IR_Wash_Led", new Color(0.45f, 0.14f, 0.14f, 1f), 0.05f, 0.85f, Color.black);
            Material matBar = ProceduralAssetFactory.CreateSolidMaterial("IR_Wash_Bar", new Color(0.14f, 0.16f, 0.20f, 1f), 0.05f, 0.80f, Color.black);
            Material matRed = ProceduralAssetFactory.CreateSolidMaterial("IR_Wash_Red", new Color(0.86f, 0.18f, 0.15f, 1f), 0.38f, 0.60f, Color.black);
            Material matBlue = ProceduralAssetFactory.CreateSolidMaterial("IR_Wash_Blue", new Color(0.16f, 0.44f, 0.88f, 1f), 0.38f, 0.60f, Color.black);

            matMap["Mat_CastIron"] = matIron;
            matMap["Mat_WeatheredSteel"] = matSteel;
            matMap["Mat_TealHull"] = matTeal;
            matMap["Mat_StainlessDrum"] = matStainless;
            matMap["Mat_StainlessStatic"] = matStainless;
            matMap["Mat_WoodTrim"] = matWood;
            matMap["Mat_CopperCoil"] = matCopper;
            matMap["Mat_Brass"] = matBrass;
            matMap["Mat_Ceramic"] = matCeramic;
            matMap["Mat_HazardYellow"] = matHazard;
            matMap["Mat_HazardMov"] = matHazard;
            matMap["Mat_Rubber"] = matRubber;
            matMap["Mat_DarkPanel"] = matDark;
            matMap["Mat_ValveRed"] = matValveRed;
            matMap["Mat_WaterPipeBlue"] = matWaterBlue;
            matMap["Mat_SightGlass"] = matSightGlass;
            matMap["Mat_WarningHV"] = matWarnHV;
            matMap["Mat_WarningHot"] = matWarnHot;
            matMap["Mat_MixSlurry"] = matMixSlurry;
            matMap["Mat_SlurryStream"] = matStream;
            matMap["Mat_BasinSlurryFill"] = matBasinFill;
            matMap["Mat_StatusLed"] = matLed;
            matMap["Mat_ProgressBar"] = matBar;
            matMap["Mat_RedTerminal"] = matRed;
            matMap["Mat_BlueTerminal"] = matBlue;
            matMap["Mat_InstrumentRed"] = matInstRed;
            matMap["Mat_InstrumentGreen"] = matInstGreen;
            matMap["Mat_InstrumentYellow"] = matInstYellow;

            Dictionary<string, Renderer> parts = ObjMeshLoader.InstantiateParts(
                "IndustrialRaft.Assets.ore_washer.obj",
                visualRoot,
                matMap,
                matIron,
                true);

            Renderer tmpRend;

            GameObject agitatorPivot = new GameObject("WasherAgitatorPivot");
            agitatorPivot.transform.SetParent(visualRoot, false);
            agitatorPivot.transform.localPosition = new Vector3(-1.12f, 1.60f, 0.20f);
            agitatorPivot.transform.localRotation = Quaternion.identity;
            if (parts.TryGetValue("Washer_Agitator", out tmpRend) && tmpRend != null)
            {
                tmpRend.transform.SetParent(agitatorPivot.transform, false);
                tmpRend.transform.localPosition = new Vector3(1.12f, -1.60f, -0.20f);
            }

            GameObject drumPivot = new GameObject("WasherMagneticDrumPivot");
            drumPivot.transform.SetParent(visualRoot, false);
            drumPivot.transform.localPosition = new Vector3(0.10f, 1.88f, -0.32f);
            drumPivot.transform.localRotation = Quaternion.identity;
            if (parts.TryGetValue("Washer_MagneticDrum", out tmpRend) && tmpRend != null)
            {
                tmpRend.transform.SetParent(drumPivot.transform, false);
                tmpRend.transform.localPosition = new Vector3(-0.10f, -1.88f, 0.32f);
            }

            GameObject basinFillPivot = new GameObject("WasherBasinFillPivot");
            basinFillPivot.transform.SetParent(visualRoot, false);
            basinFillPivot.transform.localPosition = new Vector3(0.10f, 0.615f, 1.05f);
            basinFillPivot.transform.localRotation = Quaternion.identity;
            Renderer basinFillRend = null;
            if (parts.TryGetValue("Washer_BasinSlurryFill", out basinFillRend) && basinFillRend != null)
            {
                basinFillRend.transform.SetParent(basinFillPivot.transform, false);
                basinFillRend.transform.localPosition = new Vector3(-0.10f, -0.615f, -1.05f);
                basinFillRend.gameObject.SetActive(false);
            }

            GameObject scraperPivot = new GameObject("WasherScraperPivot");
            scraperPivot.transform.SetParent(visualRoot, false);
            scraperPivot.transform.localPosition = Vector3.zero;
            scraperPivot.transform.localRotation = Quaternion.identity;
            if (parts.TryGetValue("Washer_ScraperGate", out tmpRend) && tmpRend != null)
            {
                tmpRend.transform.SetParent(scraperPivot.transform, false);
                tmpRend.transform.localPosition = Vector3.zero;
            }

            Renderer slurryStreamRend = null;
            if (parts.TryGetValue("Washer_SlurryStream", out slurryStreamRend) && slurryStreamRend != null)
            {
                slurryStreamRend.gameObject.SetActive(false);
            }

            GameObject mixSlurryPivot = new GameObject("WasherMixSlurryPivot");
            mixSlurryPivot.transform.SetParent(visualRoot, false);
            mixSlurryPivot.transform.localPosition = new Vector3(-1.12f, 0.48f, 0.20f);
            mixSlurryPivot.transform.localRotation = Quaternion.identity;
            Renderer mixSlurryRend = null;
            if (parts.TryGetValue("Washer_MixSlurry", out mixSlurryRend) && mixSlurryRend != null)
            {
                mixSlurryRend.transform.SetParent(mixSlurryPivot.transform, false);
                mixSlurryRend.transform.localPosition = new Vector3(1.12f, -0.48f, -0.20f);
            }

            if (parts.TryGetValue("Washer_TankSightGlass", out tmpRend) && tmpRend != null)
            {
                tmpRend.gameObject.SetActive(false);
            }
            Transform washerGaugeLiquidPivot;
            Renderer washerGaugeLiquidRend;
            Transform washerGaugeMeniscusPivot;
            Renderer washerGaugeMeniscusRend;
            float washerGaugeBaseY;
            float washerGaugeUsableH;
            BuildVerticalSightGauge(
                visualRoot,
                "Washer_FluidSightGauge",
                new Vector3(-1.220f, 0.58f, 0.925f),
                new Vector3(-0.137f, 0f, 0.991f),
                0.72f,
                0.02f,
                0.68f,
                0.036f,
                0.028f,
                matBrass,
                matDark,
                new Color(0.14f, 0.64f, 0.80f, 0.90f),
                out washerGaugeLiquidPivot,
                out washerGaugeLiquidRend,
                out washerGaugeMeniscusPivot,
                out washerGaugeMeniscusRend,
                out washerGaugeBaseY,
                out washerGaugeUsableH);

            if (!parts.ContainsKey("Washer_RearWaterInlet"))
            {
                BuildRearWaterInletAssembly(
                    visualRoot,
                    false,
                    matIron,
                    matSteel,
                    matBrass,
                    matValveRed,
                    matWaterBlue);
            }

            MeshRenderer inputSlot = IndustrialItemVisuals.CreateSlotVisual(
                "WasherInputItemSlot",
                visualRoot,
                new Vector3(-1.12f, 1.12f, 0.20f),
                Quaternion.identity,
                1.65f);

            MeshRenderer[] stagingSlots = new MeshRenderer[6];
            for (int s = 0; s < stagingSlots.Length; s++)
            {
                float sx = 0.72f + s * 0.24f;
                stagingSlots[s] = IndustrialItemVisuals.CreateSlotVisual(
                    "WasherStagingSlot_" + s,
                    visualRoot,
                    new Vector3(sx, IndustrialItemVisuals.StandardConveyorSurfaceY, 1.05f),
                    Quaternion.identity,
                    1.0f);
            }

            ParticleSystem steamPS = CreateVanillaStyleWaterSpray(
                visualRoot,
                new Vector3(0.10f, 2.40f, -0.18f),
                allItems);

            Renderer[] progressBars = new Renderer[5];
            for (int i = 0; i < 5; i++)
            {
                if (parts.TryGetValue("Washer_Bar_" + i, out tmpRend))
                {
                    progressBars[i] = tmpRend;
                }
            }

            GameObject lightObj = new GameObject("WasherWorkLight");
            lightObj.transform.SetParent(rootObj.transform, false);
            lightObj.transform.localPosition = new Vector3(0.10f, 2.05f, 0.25f);
            Light workLight = lightObj.AddComponent<Light>();
            workLight.type = LightType.Point;
            workLight.color = new Color(0.18f, 0.86f, 1.00f, 1f);
            workLight.range = 8.5f;
            workLight.intensity = 0f;
            workLight.shadows = LightShadows.None;
            workLight.enabled = false;
            lightObj.SetActive(false);

            OreWasherVisualController vis = rootObj.AddComponent<OreWasherVisualController>();
            if (parts.TryGetValue("Washer_StatusLed", out tmpRend)) vis.statusLedRenderer = tmpRend;
            if (mixSlurryRend != null)
            {
                vis.chamberGlowRenderer = mixSlurryRend;
                vis.mixSlurryRenderer = mixSlurryRend;
            }
            vis.mixSlurryPivot = mixSlurryPivot.transform;
            vis.sightGaugeLiquidPivot = washerGaugeLiquidPivot;
            vis.sightGaugeLiquidRenderer = washerGaugeLiquidRend;
            vis.sightGaugeMeniscusPivot = washerGaugeMeniscusPivot;
            vis.sightGaugeMeniscusRenderer = washerGaugeMeniscusRend;
            vis.sightGaugeBaseY = washerGaugeBaseY;
            vis.sightGaugeUsableHeight = washerGaugeUsableH;
            vis.progressBarRenderers = progressBars;
            vis.workLight = workLight;
            vis.agitatorPivot = agitatorPivot.transform;
            vis.drumPivot = drumPivot.transform;
            vis.basinFillPivot = basinFillPivot.transform;
            vis.scraperPivot = scraperPivot.transform;
            vis.slurryStreamRenderer = slurryStreamRend;
            vis.basinFillRenderer = basinFillRend;
            vis.inputSlotRenderer = inputSlot;
            vis.stagingSlotRenderers = stagingSlots;
            vis.steamPS = steamPS;
            node.visualController = vis;

            IndustrialInstrumentAnimator instAnim = rootObj.AddComponent<IndustrialInstrumentAnimator>();
            instAnim.BindFromManifestResource(
                "IndustrialRaft.Assets.ore_washer_instruments.txt",
                visualRoot,
                parts,
                node);
            node.instrumentAnimator = instAnim;
        }

        private static void DecorateChemicalElectrolyzer(GameObject rootObj, List<Item_Base> allItems)
        {
            IndustrialProcessorNode node = rootObj.GetComponent<IndustrialProcessorNode>();
            if (node == null) return;

            Transform visualRoot = EnsureVisualRoot(rootObj);
            visualRoot.localPosition = Vector3.zero;
            visualRoot.localRotation = Quaternion.identity;

            Texture2D elecAoOverlay = ProceduralAssetFactory.LoadBakedAoDetailTexture(
                "IndustrialRaft.Assets.chemical_electrolyzer_ao.png",
                "IR_Elec_ContactAO_Overlay",
                0.76f);

            Dictionary<string, Material> matMap = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);
            Material matIron = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Elec_CastIron", new Color(0.20f, 0.22f, 0.26f, 1f), 0.72f, 0.48f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.46f, 149, 1.05f),
                elecAoOverlay);
            Material matSteel = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Elec_Steel", new Color(0.45f, 0.48f, 0.52f, 1f), 0.80f, 0.60f,
                    ProceduralAssetFactory.WeatheringStyle.ChemicalTank, 0.32f, 251, 1.15f),
                elecAoOverlay);
            Material matCobalt = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Elec_CobaltHull", new Color(0.18f, 0.26f, 0.42f, 1f), 0.16f, 0.52f,
                    ProceduralAssetFactory.WeatheringStyle.ChemicalTank, 0.30f, 353, 1.15f),
                elecAoOverlay);
            Material matStainless = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Elec_StainlessPlate", new Color(0.76f, 0.80f, 0.86f, 1f), 0.90f, 0.74f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.14f, 457, 1.40f),
                elecAoOverlay);
            Material matGraphite = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Elec_Graphite", new Color(0.15f, 0.16f, 0.19f, 1f), 0.38f, 0.48f,
                    ProceduralAssetFactory.WeatheringStyle.DarkConsole, 0.30f, 523, 1.25f),
                elecAoOverlay);
            Material matWood = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Elec_Wood", new Color(0.48f, 0.32f, 0.19f, 1f), 0.02f, 0.16f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredWood, 0.90f, 631, 1.20f),
                elecAoOverlay);
            Material matCopper = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Elec_Copper", new Color(0.84f, 0.45f, 0.20f, 1f), 0.90f, 0.70f,
                    ProceduralAssetFactory.WeatheringStyle.OxidizedCopper, 0.16f, 719, 1.35f),
                elecAoOverlay);
            Material matBrass = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Elec_Brass", new Color(0.82f, 0.64f, 0.24f, 1f), 0.90f, 0.70f,
                    ProceduralAssetFactory.WeatheringStyle.OxidizedCopper, 0.14f, 787, 1.35f),
                elecAoOverlay);
            Material matCeramic = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Elec_Ceramic", new Color(0.87f, 0.85f, 0.78f, 1f), 0.04f, 0.74f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredCeramic, 0.14f, 811, 1.50f),
                elecAoOverlay);
            Material matHazard = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Elec_Hazard", new Color(0.90f, 0.68f, 0.14f, 1f), 0.10f, 0.48f,
                    ProceduralAssetFactory.WeatheringStyle.HazardStripes, 0.30f, 839, 1.35f),
                elecAoOverlay);
            Material matDark = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Elec_Dark", new Color(0.14f, 0.16f, 0.19f, 1f), 0.20f, 0.50f,
                    ProceduralAssetFactory.WeatheringStyle.DarkConsole, 0.28f, 919, 1.35f),
                elecAoOverlay);
            Material matRubber = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateSolidMaterial("IR_Elec_Rubber", new Color(0.12f, 0.13f, 0.15f, 1f), 0.02f, 0.22f, Color.black),
                elecAoOverlay);
            Material matValveRed = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Elec_ValveRed", new Color(0.66f, 0.16f, 0.13f, 1f), 0.18f, 0.54f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.24f, 967, 1.30f),
                elecAoOverlay);
            Material matWaterBlue = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Elec_WaterPipeBlue", new Color(0.10f, 0.48f, 0.76f, 1f), 0.18f, 0.56f,
                    ProceduralAssetFactory.WeatheringStyle.ChemicalTank, 0.22f, 977, 1.30f),
                elecAoOverlay);
            Material matSightGlass = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateSolidMaterial("IR_Elec_SightGlass", new Color(0.34f, 0.28f, 0.64f, 1f), 0.10f, 0.86f, Color.black),
                elecAoOverlay);
            Material matInstRed = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateSolidMaterial("IR_Elec_InstRed", new Color(0.74f, 0.16f, 0.13f, 1f), 0.12f, 0.62f, Color.black),
                elecAoOverlay);
            Material matInstGreen = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateSolidMaterial("IR_Elec_InstGreen", new Color(0.18f, 0.56f, 0.24f, 1f), 0.12f, 0.60f, Color.black),
                elecAoOverlay);
            Material matInstYellow = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateSolidMaterial("IR_Elec_InstYellow", new Color(0.88f, 0.68f, 0.12f, 1f), 0.12f, 0.56f, Color.black),
                elecAoOverlay);

            Material matWarnHV = ProceduralAssetFactory.CreateWarningDecalMaterial("IR_Elec_WarnHV", 0);
            Material matWarnHot = ProceduralAssetFactory.CreateWarningDecalMaterial("IR_Elec_WarnHot", 1);
            Material matElectrolyte = ProceduralAssetFactory.CreateSolidMaterial("IR_Elec_Electrolyte", new Color(0.28f, 0.20f, 0.62f, 1f), 0.08f, 0.84f, Color.black);
            Material matCrystalDep = ProceduralAssetFactory.CreateSolidMaterial("IR_Elec_CrystalDeposit", new Color(0.78f, 0.86f, 0.96f, 1f), 0.86f, 0.78f, new Color(0.32f, 0.44f, 0.78f, 1f));
            Material matLed = ProceduralAssetFactory.CreateSolidMaterial("IR_Elec_Led", new Color(0.45f, 0.14f, 0.14f, 1f), 0.05f, 0.85f, Color.black);
            Material matBar = ProceduralAssetFactory.CreateSolidMaterial("IR_Elec_Bar", new Color(0.14f, 0.16f, 0.20f, 1f), 0.05f, 0.80f, Color.black);
            Material matRed = ProceduralAssetFactory.CreateSolidMaterial("IR_Elec_Red", new Color(0.86f, 0.18f, 0.15f, 1f), 0.38f, 0.60f, Color.black);
            Material matBlue = ProceduralAssetFactory.CreateSolidMaterial("IR_Elec_Blue", new Color(0.16f, 0.44f, 0.88f, 1f), 0.38f, 0.60f, Color.black);

            matMap["Mat_CastIron"] = matIron;
            matMap["Mat_CastIronMov"] = matIron;
            matMap["Mat_WeatheredSteel"] = matSteel;
            matMap["Mat_SteelMov"] = matSteel;
            matMap["Mat_CobaltHull"] = matCobalt;
            matMap["Mat_StainlessPlate"] = matStainless;
            matMap["Mat_StainlessStatic"] = matStainless;
            matMap["Mat_GraphiteAnode"] = matGraphite;
            matMap["Mat_WoodTrim"] = matWood;
            matMap["Mat_CopperBusbar"] = matCopper;
            matMap["Mat_CopperMov"] = matCopper;
            matMap["Mat_Brass"] = matBrass;
            matMap["Mat_Ceramic"] = matCeramic;
            matMap["Mat_HazardYellow"] = matHazard;
            matMap["Mat_HazardMov"] = matHazard;
            matMap["Mat_Rubber"] = matRubber;
            matMap["Mat_DarkPanel"] = matDark;
            matMap["Mat_ValveRed"] = matValveRed;
            matMap["Mat_WaterPipeBlue"] = matWaterBlue;
            matMap["Mat_SightGlass"] = matSightGlass;
            matMap["Mat_WarningHV"] = matWarnHV;
            matMap["Mat_WarningHot"] = matWarnHot;
            matMap["Mat_ElectrolyteBath"] = matElectrolyte;
            matMap["Mat_CrystalDeposit"] = matCrystalDep;
            matMap["Mat_StatusLed"] = matLed;
            matMap["Mat_ProgressBar"] = matBar;
            matMap["Mat_RedTerminal"] = matRed;
            matMap["Mat_BlueTerminal"] = matBlue;
            matMap["Mat_InstrumentRed"] = matInstRed;
            matMap["Mat_InstrumentGreen"] = matInstGreen;
            matMap["Mat_InstrumentYellow"] = matInstYellow;

            Dictionary<string, Renderer> parts = ObjMeshLoader.InstantiateParts(
                "IndustrialRaft.Assets.chemical_electrolyzer.obj",
                visualRoot,
                matMap,
                matIron,
                true);

            Renderer tmpRend;

            GameObject hoistTravelPivot = new GameObject("ElecHoistTravelPivot");
            hoistTravelPivot.transform.SetParent(visualRoot, false);
            hoistTravelPivot.transform.localPosition = Vector3.zero;
            hoistTravelPivot.transform.localRotation = Quaternion.identity;
            if (parts.TryGetValue("Elec_HoistCarriage", out tmpRend) && tmpRend != null)
            {
                tmpRend.transform.SetParent(hoistTravelPivot.transform, false);
                tmpRend.transform.localPosition = Vector3.zero;
            }

            GameObject cathodeLiftPivot = new GameObject("ElecCathodeLiftPivot");
            cathodeLiftPivot.transform.SetParent(hoistTravelPivot.transform, false);
            cathodeLiftPivot.transform.localPosition = Vector3.zero;
            cathodeLiftPivot.transform.localRotation = Quaternion.identity;
            if (parts.TryGetValue("Elec_CathodeRack", out tmpRend) && tmpRend != null)
            {
                tmpRend.transform.SetParent(cathodeLiftPivot.transform, false);
                tmpRend.transform.localPosition = Vector3.zero;
            }
            Renderer cathodeCrystalsRend = null;
            if (parts.TryGetValue("Elec_CathodeCrystals", out cathodeCrystalsRend) && cathodeCrystalsRend != null)
            {
                cathodeCrystalsRend.transform.SetParent(cathodeLiftPivot.transform, false);
                cathodeCrystalsRend.transform.localPosition = Vector3.zero;
                cathodeCrystalsRend.gameObject.SetActive(false);
            }

            GameObject stripperJawsPivot = new GameObject("ElecStripperJawsPivot");
            stripperJawsPivot.transform.SetParent(visualRoot, false);
            stripperJawsPivot.transform.localPosition = Vector3.zero;
            stripperJawsPivot.transform.localRotation = Quaternion.identity;
            if (parts.TryGetValue("Elec_StripperJaws", out tmpRend) && tmpRend != null)
            {
                tmpRend.transform.SetParent(stripperJawsPivot.transform, false);
                tmpRend.transform.localPosition = Vector3.zero;
            }

            GameObject bathLiquidPivot = new GameObject("ElecBathLiquidPivot");
            bathLiquidPivot.transform.SetParent(visualRoot, false);
            bathLiquidPivot.transform.localPosition = new Vector3(0.10f, 0.48f, -0.18f);
            bathLiquidPivot.transform.localRotation = Quaternion.identity;
            Renderer bathLiquidRend = null;
            if (parts.TryGetValue("Elec_ElectrolyteBath", out bathLiquidRend) && bathLiquidRend != null)
            {
                bathLiquidRend.transform.SetParent(bathLiquidPivot.transform, false);
                bathLiquidRend.transform.localPosition = new Vector3(-0.10f, -0.48f, 0.18f);
            }

            Material matWindowGlass = CreateFluidGlassMaterial("IR_Elec_BathWindowGlass");
            CreateVisualPart(
                "ElecBathWindowGlass",
                PrimitiveType.Cube,
                visualRoot,
                new Vector3(0.10f, 0.95f, 0.435f),
                new Vector3(0.84f, 0.46f, 0.012f),
                Quaternion.identity,
                matWindowGlass);

            Transform elecGaugeLiquidPivot;
            Renderer elecGaugeLiquidRend;
            Transform elecGaugeMeniscusPivot;
            Renderer elecGaugeMeniscusRend;
            float elecGaugeBaseY;
            float elecGaugeUsableH;
            BuildVerticalSightGauge(
                visualRoot,
                "Elec_LeachFluidSightGauge",
                new Vector3(-1.655f, 0.64f, 0.755f),
                new Vector3(-0.480f, 0f, 0.877f),
                0.60f,
                0.02f,
                0.56f,
                0.034f,
                0.026f,
                matBrass,
                matDark,
                new Color(0.16f, 0.64f, 0.88f, 0.90f),
                out elecGaugeLiquidPivot,
                out elecGaugeLiquidRend,
                out elecGaugeMeniscusPivot,
                out elecGaugeMeniscusRend,
                out elecGaugeBaseY,
                out elecGaugeUsableH);

            if (!parts.ContainsKey("Elec_RearWaterInlet"))
            {
                BuildRearWaterInletAssembly(
                    visualRoot,
                    true,
                    matIron,
                    matSteel,
                    matBrass,
                    matValveRed,
                    matWaterBlue);
            }

            Renderer[] progressBars = new Renderer[5];
            for (int i = 0; i < 5; i++)
            {
                if (parts.TryGetValue("Elec_Bar_" + i, out tmpRend))
                {
                    progressBars[i] = tmpRend;
                }
            }

            MeshRenderer inputSlot = IndustrialItemVisuals.CreateSlotVisual(
                "ElecInputItemSlot",
                visualRoot,
                new Vector3(-1.34f, 1.05f, 0.18f),
                Quaternion.identity,
                1.50f);

            MeshRenderer[] stagingSlots = new MeshRenderer[6];
            for (int s = 0; s < 6; s++)
            {
                float sx = 0.72f + s * 0.24f;
                stagingSlots[s] = IndustrialItemVisuals.CreateSlotVisual(
                    "ElecStagingSlot_" + s,
                    visualRoot,
                    new Vector3(sx, IndustrialItemVisuals.StandardConveyorSurfaceY, 1.08f),
                    Quaternion.identity,
                    1.0f);
            }

            GameObject lightObj = new GameObject("ElectrolyzerWorkLight");
            lightObj.transform.SetParent(rootObj.transform, false);
            lightObj.transform.localPosition = new Vector3(0.10f, 1.15f, 0.50f);
            Light workLight = lightObj.AddComponent<Light>();
            workLight.type = LightType.Point;
            workLight.color = new Color(0.68f, 0.36f, 1.00f, 1f);
            workLight.range = 6.2f;
            workLight.intensity = 0f;
            workLight.shadows = LightShadows.None;
            workLight.enabled = false;
            lightObj.SetActive(false);

            ParticleSystem mistPS = CreateVanillaStyleChimneySmoke(
                visualRoot,
                new Vector3(1.52f, 2.86f, -1.34f),
                allItems);

            ChemicalElectrolyzerVisualController vis = rootObj.AddComponent<ChemicalElectrolyzerVisualController>();
            if (parts.TryGetValue("Elec_StatusLed", out tmpRend)) vis.statusLedRenderer = tmpRend;
            if (bathLiquidRend != null)
            {
                vis.chamberGlowRenderer = bathLiquidRend;
                vis.bathLiquidRenderer = bathLiquidRend;
            }
            vis.bathLiquidPivot = bathLiquidPivot.transform;
            vis.sightGaugeLiquidPivot = elecGaugeLiquidPivot;
            vis.sightGaugeLiquidRenderer = elecGaugeLiquidRend;
            vis.sightGaugeMeniscusPivot = elecGaugeMeniscusPivot;
            vis.sightGaugeMeniscusRenderer = elecGaugeMeniscusRend;
            vis.sightGaugeBaseY = elecGaugeBaseY;
            vis.sightGaugeUsableHeight = elecGaugeUsableH;
            vis.progressBarRenderers = progressBars;
            vis.workLight = workLight;
            vis.hoistTravelPivot = hoistTravelPivot.transform;
            vis.cathodeLiftPivot = cathodeLiftPivot.transform;
            vis.stripperJawsPivot = stripperJawsPivot.transform;
            vis.cathodeCrystalsRenderer = cathodeCrystalsRend;
            vis.inputSlotRenderer = inputSlot;
            vis.stagingSlotRenderers = stagingSlots;
            vis.mistPS = mistPS;
            node.visualController = vis;

            IndustrialInstrumentAnimator instAnim = rootObj.AddComponent<IndustrialInstrumentAnimator>();
            instAnim.BindFromManifestResource(
                "IndustrialRaft.Assets.chemical_electrolyzer_instruments.txt",
                visualRoot,
                parts,
                node);
            node.instrumentAnimator = instAnim;
        }

        // =========================================================================
        // 湿法加工机共享 3D 后方中央入水口组件与高对比度玻璃液位计构建工具
        // =========================================================================

        private static Material CreateFluidGlassMaterial(string name)
        {
            Material mat = ProceduralAssetFactory.CreateTransparentMaterial(
                name,
                new Color(0.78f, 0.92f, 0.98f, 0.22f),
                0.95f,
                Color.black);
            mat.renderQueue = 3010;
            return mat;
        }

        private static void AddVisualPipeSegment(
            Transform parent,
            string name,
            Vector3 pA,
            Vector3 pB,
            float radius,
            Material mat)
        {
            Vector3 diff = pB - pA;
            float len = diff.magnitude;
            if (len < 0.002f)
            {
                return;
            }
            Quaternion rot = Quaternion.FromToRotation(Vector3.up, diff / len);
            CreateVisualPart(
                name,
                PrimitiveType.Cylinder,
                parent,
                (pA + pB) * 0.5f,
                new Vector3(radius * 2f, len * 0.5f, radius * 2f),
                rot,
                mat);
        }

        private static void BuildRearWaterInletAssembly(
            Transform visualRoot,
            bool isElectrolyzer,
            Material matIron,
            Material matSteel,
            Material matBrass,
            Material matValveRed,
            Material matWaterBlue)
        {
            GameObject root = new GameObject(isElectrolyzer ? "Elec_RearWaterInlet" : "Washer_RearWaterInlet");
            root.transform.SetParent(visualRoot, false);
            root.transform.localPosition = Vector3.zero;
            root.transform.localRotation = Quaternion.identity;

            Material matBoltDark = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_WaterInletBoltDark",
                new Color(0.11f, 0.12f, 0.14f, 1f),
                0.76f,
                0.42f,
                Color.black);

            Quaternion alongZ = Quaternion.Euler(90f, 0f, 0f);

            AddVisualPipeSegment(root.transform, "InletStub", new Vector3(0f, 0.14f, -1.78f), new Vector3(0f, 0.14f, -2.25f), 0.084f, matSteel);

            CreateVisualPart(
                "InletFlangeCollar",
                PrimitiveType.Cylinder,
                root.transform,
                new Vector3(0f, 0.14f, -2.25f),
                new Vector3(0.270f, 0.023f, 0.270f),
                alongZ,
                matIron);
            CreateVisualPart(
                "InletFlangeGasket",
                PrimitiveType.Cylinder,
                root.transform,
                new Vector3(0f, 0.14f, -2.275f),
                new Vector3(0.190f, 0.004f, 0.190f),
                alongZ,
                matBoltDark);
            for (int k = 0; k < 6; k++)
            {
                float ang = (k * 60f) * Mathf.Deg2Rad;
                float bx = Mathf.Cos(ang) * 0.112f;
                float by = 0.14f + Mathf.Sin(ang) * 0.112f;
                CreateVisualPart(
                    "InletFlangeBolt_" + k,
                    PrimitiveType.Cylinder,
                    root.transform,
                    new Vector3(bx, by, -2.272f),
                    new Vector3(0.024f, 0.010f, 0.024f),
                    alongZ,
                    matBoltDark);
            }

            CreateVisualPart(
                "InletBlueSleeve",
                PrimitiveType.Cylinder,
                root.transform,
                new Vector3(0f, 0.14f, -2.14f),
                new Vector3(0.204f, 0.0475f, 0.204f),
                alongZ,
                matWaterBlue);

            CreateVisualPart(
                "InletBrassUnion",
                PrimitiveType.Cylinder,
                root.transform,
                new Vector3(0f, 0.14f, -2.02f),
                new Vector3(0.216f, 0.030f, 0.216f),
                alongZ,
                matBrass);
            CreateVisualPart(
                "InletBrassRingFront",
                PrimitiveType.Cylinder,
                root.transform,
                new Vector3(0f, 0.14f, -1.992f),
                new Vector3(0.224f, 0.006f, 0.224f),
                alongZ,
                matBrass);
            CreateVisualPart(
                "InletBrassRingBack",
                PrimitiveType.Cylinder,
                root.transform,
                new Vector3(0f, 0.14f, -2.048f),
                new Vector3(0.224f, 0.006f, 0.224f),
                alongZ,
                matBrass);

            CreateVisualPart(
                "InletSkidSupport",
                PrimitiveType.Cube,
                root.transform,
                new Vector3(0f, 0.07f, -1.86f),
                new Vector3(0.22f, 0.14f, 0.18f),
                Quaternion.identity,
                matIron);
            CreateVisualPart(
                "InletLowerElbow",
                PrimitiveType.Sphere,
                root.transform,
                new Vector3(0f, 0.14f, -1.78f),
                Vector3.one * 0.188f,
                Quaternion.identity,
                matIron);
            AddVisualPipeSegment(root.transform, "InletRiserPipe", new Vector3(0f, 0.14f, -1.78f), new Vector3(0f, 0.52f, -1.78f), 0.072f, matSteel);
            CreateVisualPart(
                "InletUpperElbow",
                PrimitiveType.Sphere,
                root.transform,
                new Vector3(0f, 0.52f, -1.78f),
                Vector3.one * 0.182f,
                Quaternion.identity,
                matIron);

            CreateVisualPart(
                "ValveBonnetNut",
                PrimitiveType.Cylinder,
                root.transform,
                new Vector3(0f, 0.585f, -1.78f),
                new Vector3(0.080f, 0.018f, 0.080f),
                Quaternion.identity,
                matBrass);
            AddVisualPipeSegment(root.transform, "ValveStem", new Vector3(0f, 0.54f, -1.78f), new Vector3(0f, 0.665f, -1.78f), 0.016f, matBrass);
            CreateVisualPart(
                "ValveWheelHub",
                PrimitiveType.Cylinder,
                root.transform,
                new Vector3(0f, 0.66f, -1.78f),
                new Vector3(0.056f, 0.014f, 0.056f),
                Quaternion.identity,
                matValveRed);
            CreateVisualPart(
                "ValveSpokeA",
                PrimitiveType.Cube,
                root.transform,
                new Vector3(0f, 0.66f, -1.78f),
                new Vector3(0.186f, 0.016f, 0.018f),
                Quaternion.identity,
                matValveRed);
            CreateVisualPart(
                "ValveSpokeB",
                PrimitiveType.Cube,
                root.transform,
                new Vector3(0f, 0.66f, -1.78f),
                new Vector3(0.018f, 0.016f, 0.186f),
                Quaternion.identity,
                matValveRed);

            int rimSegs = 8;
            float wheelR = 0.095f;
            float segLen = 2f * wheelR * Mathf.Sin(Mathf.PI / rimSegs) * 1.12f;
            for (int r = 0; r < rimSegs; r++)
            {
                float aMid = (r + 0.5f) * (Mathf.PI * 2f / rimSegs);
                Vector3 rimPos = new Vector3(Mathf.Cos(aMid) * wheelR, 0.66f, -1.78f + Mathf.Sin(aMid) * wheelR);
                Quaternion rimRot = Quaternion.Euler(0f, -aMid * Mathf.Rad2Deg, 0f);
                CreateVisualPart(
                    "ValveRim_" + r,
                    PrimitiveType.Cube,
                    root.transform,
                    rimPos,
                    new Vector3(0.022f, 0.020f, segLen),
                    rimRot,
                    matValveRed);
            }

            if (!isElectrolyzer)
            {
                Vector3 pStart = new Vector3(0f, 0.52f, -1.78f);
                Vector3 pEnd = new Vector3(-0.68f, 0.52f, -1.42f);
                AddVisualPipeSegment(root.transform, "WasherFeedBranch", pStart, pEnd, 0.058f, matSteel);

                Vector3 dir = (pEnd - pStart).normalized;
                Quaternion dirRot = Quaternion.FromToRotation(Vector3.up, dir);
                CreateVisualPart(
                    "WasherFeedBlueBand",
                    PrimitiveType.Cylinder,
                    root.transform,
                    Vector3.Lerp(pStart, pEnd, 0.45f),
                    new Vector3(0.136f, 0.048f, 0.136f),
                    dirRot,
                    matWaterBlue);
                CreateVisualPart(
                    "WasherFeedEntryFlange",
                    PrimitiveType.Cylinder,
                    root.transform,
                    pEnd - dir * 0.06f,
                    new Vector3(0.184f, 0.020f, 0.184f),
                    dirRot,
                    matIron);
            }
            else
            {
                Vector3 pStart = new Vector3(0f, 0.52f, -1.78f);
                Vector3 pEnd = new Vector3(0f, 0.52f, -0.78f);
                AddVisualPipeSegment(root.transform, "ElecFeedBranch", pStart, pEnd, 0.058f, matSteel);
                CreateVisualPart(
                    "ElecFeedBlueBand",
                    PrimitiveType.Cylinder,
                    root.transform,
                    new Vector3(0f, 0.52f, -1.30f),
                    new Vector3(0.140f, 0.065f, 0.140f),
                    alongZ,
                    matWaterBlue);
                CreateVisualPart(
                    "ElecFeedDeckStanchion",
                    PrimitiveType.Cube,
                    root.transform,
                    new Vector3(0f, 0.43f, -1.30f),
                    new Vector3(0.060f, 0.18f, 0.060f),
                    Quaternion.identity,
                    matIron);
                CreateVisualPart(
                    "ElecFeedBathFlange",
                    PrimitiveType.Cylinder,
                    root.transform,
                    new Vector3(0f, 0.52f, -0.82f),
                    new Vector3(0.192f, 0.022f, 0.192f),
                    alongZ,
                    matIron);
            }
        }

        private static void BuildVerticalSightGauge(
            Transform visualRoot,
            string rootName,
            Vector3 bottomCenterLocalPos,
            Vector3 outwardDirXZ,
            float totalHeight,
            float liquidBaseOffsetY,
            float usableHeight,
            float outerGlassRadius,
            float innerLiquidRadius,
            Material matBrass,
            Material matDarkBacking,
            Color initialLiquidColor,
            out Transform liquidPivot,
            out Renderer liquidRenderer,
            out Transform meniscusPivot,
            out Renderer meniscusRenderer,
            out float outBaseY,
            out float outUsableHeight)
        {
            outBaseY = liquidBaseOffsetY;
            outUsableHeight = usableHeight;

            Vector3 flatDir = new Vector3(outwardDirXZ.x, 0f, outwardDirXZ.z);
            if (flatDir.sqrMagnitude < 0.0001f) flatDir = Vector3.forward;
            flatDir.Normalize();

            GameObject gaugeRoot = new GameObject(rootName);
            gaugeRoot.transform.SetParent(visualRoot, false);
            gaugeRoot.transform.localPosition = bottomCenterLocalPos;
            gaugeRoot.transform.localRotation = Quaternion.LookRotation(flatDir, Vector3.up);

            CreateVisualPart(
                "ScaleBackingBar",
                PrimitiveType.Cube,
                gaugeRoot.transform,
                new Vector3(0f, totalHeight * 0.5f, -(outerGlassRadius + 0.012f)),
                new Vector3(outerGlassRadius * 2.85f, totalHeight + 0.012f, 0.016f),
                Quaternion.identity,
                matDarkBacking);

            Material matTick = ProceduralAssetFactory.CreateSolidMaterial(
                rootName + "_TickMat",
                new Color(0.95f, 0.88f, 0.62f, 1f),
                0.25f,
                0.55f,
                new Color(0.16f, 0.14f, 0.08f, 1f));
            for (int t = 1; t <= 4; t++)
            {
                float frac = t * 0.25f;
                float tickY = liquidBaseOffsetY + usableHeight * frac;
                float tickW = (t == 2 || t == 4) ? (outerGlassRadius * 3.15f) : (outerGlassRadius * 2.75f);
                CreateVisualPart(
                    "ScaleTick_" + t,
                    PrimitiveType.Cube,
                    gaugeRoot.transform,
                    new Vector3(0f, tickY, -(outerGlassRadius + 0.003f)),
                    new Vector3(tickW, 0.009f, 0.007f),
                    Quaternion.identity,
                    matTick);
            }

            float capR = outerGlassRadius + 0.013f;
            float[] capYs = new float[] { 0.014f, totalHeight - 0.014f };
            for (int c = 0; c < capYs.Length; c++)
            {
                CreateVisualPart(
                    "BrassEndCap_" + c,
                    PrimitiveType.Cylinder,
                    gaugeRoot.transform,
                    new Vector3(0f, capYs[c], 0f),
                    new Vector3(capR * 2f, 0.022f, capR * 2f),
                    Quaternion.identity,
                    matBrass);
                AddVisualPipeSegment(
                    gaugeRoot.transform,
                    "BrassMountStub_" + c,
                    new Vector3(0f, capYs[c], 0f),
                    new Vector3(0f, capYs[c], -0.095f),
                    0.018f,
                    matBrass);
            }
            for (int s = -1; s <= 1; s += 2)
            {
                CreateVisualPart(
                    s < 0 ? "GuardRodL" : "GuardRodR",
                    PrimitiveType.Cylinder,
                    gaugeRoot.transform,
                    new Vector3(s * (outerGlassRadius + 0.011f), totalHeight * 0.5f, 0.004f),
                    new Vector3(0.010f, totalHeight * 0.48f, 0.010f),
                    Quaternion.identity,
                    matBrass);
            }

            Material matLiquid = ProceduralAssetFactory.CreateTransparentMaterial(
                rootName + "_LiquidMat",
                initialLiquidColor,
                0.88f,
                initialLiquidColor * 0.25f);
            matLiquid.renderQueue = 3000;

            GameObject liqPivotObj = new GameObject("LiquidColumnPivot");
            liqPivotObj.transform.SetParent(gaugeRoot.transform, false);
            liqPivotObj.transform.localPosition = new Vector3(0f, liquidBaseOffsetY, 0f);
            liqPivotObj.transform.localRotation = Quaternion.identity;
            liqPivotObj.transform.localScale = new Vector3(1f, 0.01f, 1f);

            GameObject liqColObj = CreateVisualPart(
                "LiquidColumnMesh",
                PrimitiveType.Cylinder,
                liqPivotObj.transform,
                new Vector3(0f, usableHeight * 0.5f, 0f),
                new Vector3(innerLiquidRadius * 2f, usableHeight * 0.5f, innerLiquidRadius * 2f),
                Quaternion.identity,
                matLiquid);

            Material matMeniscus = ProceduralAssetFactory.CreateTransparentMaterial(
                rootName + "_MeniscusMat",
                Color.Lerp(initialLiquidColor, Color.white, 0.50f),
                0.95f,
                initialLiquidColor * 0.55f);
            matMeniscus.renderQueue = 3004;

            GameObject meniscusObj = CreateVisualPart(
                "LiquidMeniscusRing",
                PrimitiveType.Cylinder,
                gaugeRoot.transform,
                new Vector3(0f, liquidBaseOffsetY, 0f),
                new Vector3(innerLiquidRadius * 2.08f, 0.006f, innerLiquidRadius * 2.08f),
                Quaternion.identity,
                matMeniscus);

            Material matGlass = CreateFluidGlassMaterial(rootName + "_BorosilicateGlass");
            CreateVisualPart(
                "OuterGlassTube",
                PrimitiveType.Cylinder,
                gaugeRoot.transform,
                new Vector3(0f, totalHeight * 0.5f, 0f),
                new Vector3(outerGlassRadius * 2f, (usableHeight + 0.016f) * 0.5f, outerGlassRadius * 2f),
                Quaternion.identity,
                matGlass);

            liquidPivot = liqPivotObj.transform;
            liquidRenderer = liqColObj.GetComponent<Renderer>();
            meniscusPivot = meniscusObj.transform;
            meniscusRenderer = meniscusObj.GetComponent<Renderer>();
        }
    }
}
