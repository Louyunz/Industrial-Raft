using System;
using System.Collections.Generic;
using IndustrialRaft.Machines;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Client.Decorators
{
    public sealed partial class ClientPrefabVisualDecorator
    {
        private static void DecorateOreCrusher(GameObject rootObj, List<Item_Base> allItems)
        {
            IndustrialProcessorNode node = rootObj.GetComponent<IndustrialProcessorNode>();
            if (node == null) return;

            Transform visualRoot = EnsureVisualRoot(rootObj);
            visualRoot.localPosition = Vector3.zero;
            visualRoot.localRotation = Quaternion.identity;

            Texture2D crusherAoOverlay = ProceduralAssetFactory.LoadBakedAoDetailTexture(
                "IndustrialRaft.Assets.ore_crusher_ao.png",
                "IR_Crusher_ContactAO_Overlay",
                0.76f);

            Dictionary<string, Material> matMap = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);
            Material matIron = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Crusher_CastIron", new Color(0.22f, 0.24f, 0.27f, 1f), 0.72f, 0.48f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.48f, 113, 1.05f),
                crusherAoOverlay);
            Material matSteel = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Crusher_Steel", new Color(0.46f, 0.49f, 0.53f, 1f), 0.80f, 0.60f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.34f, 223, 1.15f),
                crusherAoOverlay);
            Material matHull = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Crusher_Hull", new Color(0.25f, 0.37f, 0.40f, 1f), 0.16f, 0.52f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.32f, 331, 1.15f),
                crusherAoOverlay);
            Material matManganese = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Crusher_Manganese", new Color(0.68f, 0.71f, 0.76f, 1f), 0.90f, 0.72f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.14f, 439, 1.40f),
                crusherAoOverlay);
            Material matFlywheel = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Crusher_Flywheel", new Color(0.58f, 0.18f, 0.14f, 1f), 0.14f, 0.54f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.30f, 541, 1.20f),
                crusherAoOverlay);
            Material matWood = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Crusher_Wood", new Color(0.48f, 0.32f, 0.19f, 1f), 0.02f, 0.16f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredWood, 0.90f, 643, 1.20f),
                crusherAoOverlay);
            Material matHazard = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Crusher_Hazard", new Color(0.90f, 0.68f, 0.14f, 1f), 0.10f, 0.48f,
                    ProceduralAssetFactory.WeatheringStyle.HazardStripes, 0.32f, 751, 1.35f),
                crusherAoOverlay);
            Material matDark = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Crusher_Dark", new Color(0.14f, 0.16f, 0.19f, 1f), 0.20f, 0.50f,
                    ProceduralAssetFactory.WeatheringStyle.DarkConsole, 0.28f, 853, 1.35f),
                crusherAoOverlay);
            Material matRubber = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateSolidMaterial("IR_Crusher_Rubber", new Color(0.11f, 0.12f, 0.13f, 1f), 0.02f, 0.22f, Color.black),
                crusherAoOverlay);
            Material matBrass = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Crusher_Brass", new Color(0.82f, 0.64f, 0.24f, 1f), 0.90f, 0.70f,
                    ProceduralAssetFactory.WeatheringStyle.OxidizedCopper, 0.14f, 929, 1.35f),
                crusherAoOverlay);
            Material matDial = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateSolidMaterial("IR_Crusher_Dial", new Color(0.86f, 0.83f, 0.74f, 1f), 0.02f, 0.74f, Color.black),
                crusherAoOverlay);
            Material matInstRed = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateSolidMaterial("IR_Crusher_InstRed", new Color(0.74f, 0.16f, 0.13f, 1f), 0.12f, 0.62f, Color.black),
                crusherAoOverlay);
            Material matInstGreen = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateSolidMaterial("IR_Crusher_InstGreen", new Color(0.18f, 0.56f, 0.24f, 1f), 0.12f, 0.60f, Color.black),
                crusherAoOverlay);
            Material matInstYellow = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateSolidMaterial("IR_Crusher_InstYellow", new Color(0.88f, 0.68f, 0.12f, 1f), 0.12f, 0.56f, Color.black),
                crusherAoOverlay);

            Material matWarnHV = ProceduralAssetFactory.CreateWarningDecalMaterial("IR_Crusher_WarnHV", 0);
            Material matWarnHot = ProceduralAssetFactory.CreateWarningDecalMaterial("IR_Crusher_WarnHot", 1);
            Material matLed = ProceduralAssetFactory.CreateSolidMaterial("IR_Crusher_Led", new Color(0.45f, 0.14f, 0.14f, 1f), 0.05f, 0.85f, Color.black);
            Material matBar = ProceduralAssetFactory.CreateSolidMaterial("IR_Crusher_Bar", new Color(0.14f, 0.16f, 0.20f, 1f), 0.05f, 0.80f, Color.black);
            Material matRed = ProceduralAssetFactory.CreateSolidMaterial("IR_Crusher_Red", new Color(0.86f, 0.18f, 0.15f, 1f), 0.38f, 0.60f, Color.black);
            Material matBlue = ProceduralAssetFactory.CreateSolidMaterial("IR_Crusher_Blue", new Color(0.16f, 0.44f, 0.88f, 1f), 0.38f, 0.60f, Color.black);

            matMap["Mat_CastIron"] = matIron;
            matMap["Mat_CastIronRot"] = matIron;
            matMap["Mat_WeatheredSteel"] = matSteel;
            matMap["Mat_CrusherHull"] = matHull;
            matMap["Mat_ManganeseJaw"] = matManganese;
            matMap["Mat_FlywheelRed"] = matFlywheel;
            matMap["Mat_WoodTrim"] = matWood;
            matMap["Mat_HazardYellow"] = matHazard;
            matMap["Mat_RubberBelt"] = matRubber;
            matMap["Mat_DarkPanel"] = matDark;
            matMap["Mat_Brass"] = matBrass;
            matMap["Mat_InstrumentDial"] = matDial;
            matMap["Mat_InstrumentRed"] = matInstRed;
            matMap["Mat_InstrumentGreen"] = matInstGreen;
            matMap["Mat_InstrumentYellow"] = matInstYellow;
            matMap["Mat_WarningHV"] = matWarnHV;
            matMap["Mat_WarningHot"] = matWarnHot;
            matMap["Mat_StatusLed"] = matLed;
            matMap["Mat_ProgressBar"] = matBar;
            matMap["Mat_RedTerminal"] = matRed;
            matMap["Mat_BlueTerminal"] = matBlue;

            Dictionary<string, Renderer> parts = ObjMeshLoader.InstantiateParts(
                "IndustrialRaft.Assets.ore_crusher.obj",
                visualRoot,
                matMap,
                matIron,
                true);

            Renderer tmpRend;

            GameObject flywheelPivot = new GameObject("CrusherFlywheelPivot");
            flywheelPivot.transform.SetParent(visualRoot, false);
            flywheelPivot.transform.localPosition = new Vector3(0.20f, 1.88f, 0.50f);
            flywheelPivot.transform.localRotation = Quaternion.identity;
            if (parts.TryGetValue("Crusher_Flywheel", out tmpRend) && tmpRend != null)
            {
                tmpRend.transform.SetParent(flywheelPivot.transform, false);
                tmpRend.transform.localPosition = new Vector3(-0.20f, -1.88f, -0.50f);
            }

            GameObject rearSheavePivot = new GameObject("CrusherRearSheavePivot");
            rearSheavePivot.transform.SetParent(visualRoot, false);
            rearSheavePivot.transform.localPosition = new Vector3(0.20f, 1.88f, -0.94f);
            rearSheavePivot.transform.localRotation = Quaternion.identity;
            if (parts.TryGetValue("Crusher_RearSheave", out tmpRend) && tmpRend != null)
            {
                tmpRend.transform.SetParent(rearSheavePivot.transform, false);
                tmpRend.transform.localPosition = new Vector3(-0.20f, -1.88f, 0.94f);
            }

            GameObject motorPulleyPivot = new GameObject("CrusherMotorPulleyPivot");
            motorPulleyPivot.transform.SetParent(visualRoot, false);
            motorPulleyPivot.transform.localPosition = new Vector3(-1.06f, 0.92f, -0.94f);
            motorPulleyPivot.transform.localRotation = Quaternion.identity;
            if (parts.TryGetValue("Crusher_MotorPulley", out tmpRend) && tmpRend != null)
            {
                tmpRend.transform.SetParent(motorPulleyPivot.transform, false);
                tmpRend.transform.localPosition = new Vector3(1.06f, -0.92f, 0.94f);
            }

            GameObject movingJawPivot = new GameObject("CrusherMovingJawPivot");
            movingJawPivot.transform.SetParent(visualRoot, false);
            movingJawPivot.transform.localPosition = new Vector3(0.20f, 1.88f, -0.16f);
            movingJawPivot.transform.localRotation = Quaternion.identity;
            if (parts.TryGetValue("Crusher_MovingJaw", out tmpRend) && tmpRend != null)
            {
                tmpRend.transform.SetParent(movingJawPivot.transform, false);
                tmpRend.transform.localPosition = new Vector3(-0.20f, -1.88f, 0.16f);
            }

            Renderer[] progressBars = new Renderer[5];
            for (int i = 0; i < 5; i++)
            {
                if (parts.TryGetValue("Crusher_ProgressBar_" + i, out tmpRend) && tmpRend != null)
                {
                    progressBars[i] = tmpRend;
                }
            }

            MeshRenderer inputSlot = IndustrialItemVisuals.CreateSlotVisual(
                "CrusherInputSlot",
                visualRoot,
                new Vector3(-1.74f, IndustrialItemVisuals.StandardConveyorSurfaceY, -0.08f),
                Quaternion.identity,
                1.05f);

            MeshRenderer[] feedTravelSlots = new MeshRenderer[2];
            for (int f = 0; f < feedTravelSlots.Length; f++)
            {
                feedTravelSlots[f] = IndustrialItemVisuals.CreateSlotVisual(
                    "CrusherFeedTravelSlot_" + f,
                    visualRoot,
                    new Vector3(-1.74f, IndustrialItemVisuals.StandardConveyorSurfaceY, -0.08f),
                    Quaternion.identity,
                    1.00f);
            }

            MeshRenderer[] chamberOreSlots = new MeshRenderer[3];
            for (int c = 0; c < chamberOreSlots.Length; c++)
            {
                float cz = -0.32f + c * 0.16f;
                chamberOreSlots[c] = IndustrialItemVisuals.CreateSlotVisual(
                    "CrusherChamberOreSlot_" + c,
                    visualRoot,
                    new Vector3(-0.21f, 1.32f + (c == 1 ? 0.08f : 0f), cz),
                    Quaternion.identity,
                    0.96f);
            }

            MeshRenderer[] stagingSlots = new MeshRenderer[6];
            for (int s = 0; s < stagingSlots.Length; s++)
            {
                float sx = 0.62f + s * 0.23f;
                stagingSlots[s] = IndustrialItemVisuals.CreateSlotVisual(
                    "CrusherStagingSlot_" + s,
                    visualRoot,
                    new Vector3(sx, IndustrialItemVisuals.StandardConveyorSurfaceY, -0.16f),
                    Quaternion.identity,
                    1.0f);
            }

            ParticleSystem dustPS = CreateVanillaStyleChimneySmoke(
                visualRoot,
                new Vector3(-0.08f, 1.92f, -0.16f),
                allItems);

            OreCrusherVisualController vis = rootObj.AddComponent<OreCrusherVisualController>();
            if (parts.TryGetValue("Crusher_StatusLed", out tmpRend)) vis.statusLedRenderer = tmpRend;
            vis.progressBarRenderers = progressBars;
            vis.flywheelPivot = flywheelPivot.transform;
            vis.rearSheavePivot = rearSheavePivot.transform;
            vis.motorPulleyPivot = motorPulleyPivot.transform;
            vis.movingJawPivot = movingJawPivot.transform;
            vis.inputSlotRenderer = inputSlot;
            vis.feedTravelRenderers = feedTravelSlots;
            vis.chamberOreRenderers = chamberOreSlots;
            vis.stagingSlotRenderers = stagingSlots;
            vis.dustPS = dustPS;
            node.visualController = vis;

            IndustrialInstrumentAnimator instAnim = rootObj.AddComponent<IndustrialInstrumentAnimator>();
            instAnim.BindFromManifestResource(
                "IndustrialRaft.Assets.ore_crusher_instruments.txt",
                visualRoot,
                parts,
                node);
            node.instrumentAnimator = instAnim;
        }

        private static void DecorateElectricArcFurnace(GameObject rootObj, List<Item_Base> allItems)
        {
            IndustrialProcessorNode node = rootObj.GetComponent<IndustrialProcessorNode>();
            if (node == null) return;

            Transform visualRoot = EnsureVisualRoot(rootObj);
            visualRoot.localPosition = Vector3.zero;
            visualRoot.localRotation = Quaternion.identity;

            Dictionary<string, Material> matMap = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);
            Material matIron = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_EAF_CastIron", new Color(0.21f, 0.23f, 0.26f, 1f), 0.68f, 0.42f,
                ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.68f, 103, 0.90f);
            Material matSteel = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_EAF_Steel", new Color(0.38f, 0.41f, 0.45f, 1f), 0.72f, 0.48f,
                ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.62f, 211, 1.00f);
            Material matTxPaint = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_EAF_TxPaint", new Color(0.25f, 0.32f, 0.35f, 1f), 0.50f, 0.44f,
                ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.66f, 307, 1.10f);
            Material matBlade = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_EAF_Blade", new Color(0.74f, 0.78f, 0.84f, 1f), 0.88f, 0.72f,
                ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.38f, 409, 1.40f);
            Material matBrick = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_EAF_Brick", new Color(0.54f, 0.46f, 0.39f, 1f), 0.04f, 0.14f,
                ProceduralAssetFactory.WeatheringStyle.RefractoryBrick, 1.25f, 503, 1.00f);
            Material matLining = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_EAF_Lining", new Color(0.14f, 0.12f, 0.11f, 1f), 0.08f, 0.10f,
                ProceduralAssetFactory.WeatheringStyle.RefractoryBrick, 1.05f, 557, 1.00f);
            Material matWood = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_EAF_Wood", new Color(0.46f, 0.31f, 0.19f, 1f), 0.04f, 0.18f,
                ProceduralAssetFactory.WeatheringStyle.WeatheredWood, 1.00f, 613, 1.15f);
            Material matCopper = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_EAF_Copper", new Color(0.84f, 0.46f, 0.20f, 1f), 0.86f, 0.66f,
                ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.35f, 701, 1.30f);
            Material matBrass = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_EAF_Brass", new Color(0.80f, 0.62f, 0.24f, 1f), 0.82f, 0.62f,
                ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.32f, 769, 1.30f);
            Material matGraphite = ProceduralAssetFactory.CreateSolidMaterial("IR_EAF_Graphite", new Color(0.16f, 0.17f, 0.20f, 1f), 0.42f, 0.58f, Color.black);
            Material matCeramic = ProceduralAssetFactory.CreateSolidMaterial("IR_EAF_Ceramic", new Color(0.86f, 0.84f, 0.78f, 1f), 0.05f, 0.72f, Color.black);
            Material matHazard = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_EAF_Hazard", new Color(0.92f, 0.70f, 0.14f, 1f), 0.14f, 0.42f,
                ProceduralAssetFactory.WeatheringStyle.HazardStripes, 0.58f, 823, 1.25f);
            Material matDark = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_EAF_Dark", new Color(0.13f, 0.14f, 0.16f, 1f), 0.42f, 0.40f,
                ProceduralAssetFactory.WeatheringStyle.DarkConsole, 0.52f, 907, 1.35f);
            Material matWarnHV = ProceduralAssetFactory.CreateWarningDecalMaterial("IR_EAF_WarnHV", 0);
            Material matWarnHot = ProceduralAssetFactory.CreateWarningDecalMaterial("IR_EAF_WarnHot", 1);
            Material matMolten = ProceduralAssetFactory.CreateSolidMaterial("IR_EAF_MoltenPool", new Color(0.18f, 0.10f, 0.08f, 1f), 0.05f, 0.75f, Color.black);
            Material matStream = ProceduralAssetFactory.CreateSolidMaterial("IR_EAF_MoltenStream", new Color(1.00f, 0.50f, 0.10f, 1f), 0.05f, 0.80f, new Color(1.00f, 0.50f, 0.10f, 1f) * 2.5f);
            Material matMoldFill = ProceduralAssetFactory.CreateSolidMaterial("IR_EAF_MoldFill", new Color(1.00f, 0.46f, 0.08f, 1f), 0.15f, 0.72f, new Color(1.00f, 0.46f, 0.08f, 1f) * 2.2f);
            Material matLed = ProceduralAssetFactory.CreateSolidMaterial("IR_EAF_Led", new Color(0.45f, 0.14f, 0.14f, 1f), 0.05f, 0.85f, Color.black);
            Material matBar = ProceduralAssetFactory.CreateSolidMaterial("IR_EAF_Bar", new Color(0.14f, 0.16f, 0.20f, 1f), 0.05f, 0.80f, Color.black);
            Material matRed = ProceduralAssetFactory.CreateSolidMaterial("IR_EAF_Red", new Color(0.86f, 0.18f, 0.15f, 1f), 0.38f, 0.60f, Color.black);
            Material matBlue = ProceduralAssetFactory.CreateSolidMaterial("IR_EAF_Blue", new Color(0.16f, 0.44f, 0.88f, 1f), 0.38f, 0.60f, Color.black);
            Material matInstGreen = ProceduralAssetFactory.CreateSolidMaterial("IR_EAF_InstGreen", new Color(0.18f, 0.56f, 0.24f, 1f), 0.18f, 0.54f, Color.black);
            Material matInstYellow = ProceduralAssetFactory.CreateSolidMaterial("IR_EAF_InstYellow", new Color(0.88f, 0.68f, 0.12f, 1f), 0.16f, 0.48f, Color.black);

            matMap["Mat_CastIron"] = matIron;
            matMap["Mat_WeatheredSteel"] = matSteel;
            matMap["Mat_TransformerBody"] = matTxPaint;
            matMap["Mat_CutterBlade"] = matBlade;
            matMap["Mat_RefractoryBrick"] = matBrick;
            matMap["Mat_FurnaceLining"] = matLining;
            matMap["Mat_WoodTrim"] = matWood;
            matMap["Mat_CopperBusbar"] = matCopper;
            matMap["Mat_Brass"] = matBrass;
            matMap["Mat_Graphite"] = matGraphite;
            matMap["Mat_Ceramic"] = matCeramic;
            matMap["Mat_HazardYellow"] = matHazard;
            matMap["Mat_DarkPanel"] = matDark;
            matMap["Mat_WarningHV"] = matWarnHV;
            matMap["Mat_WarningHot"] = matWarnHot;
            matMap["Mat_MoltenPool"] = matMolten;
            matMap["Mat_MoltenStream"] = matStream;
            matMap["Mat_MoldMoltenFill"] = matMoldFill;
            matMap["Mat_StatusLed"] = matLed;
            matMap["Mat_ProgressBar"] = matBar;
            matMap["Mat_RedTerminal"] = matRed;
            matMap["Mat_BlueTerminal"] = matBlue;
            matMap["Mat_InstrumentGreen"] = matInstGreen;
            matMap["Mat_InstrumentYellow"] = matInstYellow;

            Dictionary<string, Renderer> parts = ObjMeshLoader.InstantiateParts(
                "IndustrialRaft.Assets.electric_arc_furnace.obj",
                visualRoot,
                matMap,
                matIron);

            GameObject lidPivot = new GameObject("FurnaceLidPivot");
            lidPivot.transform.SetParent(visualRoot, false);
            lidPivot.transform.localPosition = new Vector3(-0.52f, 2.06f, -1.08f);
            lidPivot.transform.localRotation = Quaternion.identity;

            Renderer tmpRend;
            if (parts.TryGetValue("Furnace_LidBody", out tmpRend) && tmpRend != null)
            {
                tmpRend.transform.SetParent(lidPivot.transform, false);
                tmpRend.transform.localPosition = new Vector3(0.52f, -2.06f, 1.08f);
            }
            if (parts.TryGetValue("Furnace_LidInsulators", out tmpRend) && tmpRend != null)
            {
                tmpRend.transform.SetParent(lidPivot.transform, false);
                tmpRend.transform.localPosition = new Vector3(0.52f, -2.06f, 1.08f);
            }

            GameObject electrodePivot = new GameObject("FurnaceElectrodePivot");
            electrodePivot.transform.SetParent(visualRoot, false);
            electrodePivot.transform.localPosition = Vector3.zero;
            electrodePivot.transform.localRotation = Quaternion.identity;

            string[] electrodePartNames = new string[] { "Furnace_Electrodes", "Furnace_ElectrodeArm", "Furnace_ElectrodeCaps" };
            for (int i = 0; i < electrodePartNames.Length; i++)
            {
                if (parts.TryGetValue(electrodePartNames[i], out tmpRend) && tmpRend != null)
                {
                    tmpRend.transform.SetParent(electrodePivot.transform, false);
                    tmpRend.transform.localPosition = Vector3.zero;
                }
            }

            MeshRenderer inputSlot = IndustrialItemVisuals.CreateSlotVisual(
                "FurnaceInputItemSlot",
                visualRoot,
                new Vector3(-0.52f, 1.01f, -0.30f),
                Quaternion.identity,
                2.15f);

            MeshRenderer[] stagingSlots = new MeshRenderer[6];
            for (int s = 0; s < stagingSlots.Length; s++)
            {
                float sx = 0.26f + s * 0.29f;
                stagingSlots[s] = IndustrialItemVisuals.CreateSlotVisual(
                    "FurnaceStagingSlot_" + s,
                    visualRoot,
                    new Vector3(sx, IndustrialItemVisuals.StandardConveyorSurfaceY, 0.88f),
                    Quaternion.identity,
                    1.0f);
            }

            GameObject billetPivot = new GameObject("FurnaceBilletPivot");
            billetPivot.transform.SetParent(visualRoot, false);
            billetPivot.transform.localPosition = new Vector3(-0.56f, 0.62f, 0.88f);
            billetPivot.transform.localRotation = Quaternion.identity;

            Renderer moldFillRend = null;
            if (parts.TryGetValue("Furnace_MoldMoltenFill", out moldFillRend) && moldFillRend != null)
            {
                moldFillRend.transform.SetParent(billetPivot.transform, false);
                moldFillRend.transform.localPosition = new Vector3(0.56f, -0.62f, -0.88f);
                moldFillRend.gameObject.SetActive(false);
            }

            GameObject cutterBladePivot = new GameObject("FurnaceCutterBladePivot");
            cutterBladePivot.transform.SetParent(visualRoot, false);
            cutterBladePivot.transform.localPosition = Vector3.zero;
            cutterBladePivot.transform.localRotation = Quaternion.identity;

            if (parts.TryGetValue("Furnace_CutterBlade", out tmpRend) && tmpRend != null)
            {
                tmpRend.transform.SetParent(cutterBladePivot.transform, false);
                tmpRend.transform.localPosition = Vector3.zero;
            }

            GameObject outputSlidePivot = new GameObject("FurnaceOutputSlidePivot");
            outputSlidePivot.transform.SetParent(visualRoot, false);
            outputSlidePivot.transform.localPosition = Vector3.zero;
            outputSlidePivot.transform.localRotation = Quaternion.identity;

            MeshRenderer slidingSlot = IndustrialItemVisuals.CreateSlotVisual(
                "FurnaceSlidingOutputSlot",
                outputSlidePivot.transform,
                new Vector3(0.28f, IndustrialItemVisuals.StandardConveyorSurfaceY, 0.88f),
                Quaternion.identity,
                1.0f);

            Renderer moltenStreamRend = null;
            if (parts.TryGetValue("Furnace_MoltenStream", out moltenStreamRend) && moltenStreamRend != null)
            {
                moltenStreamRend.gameObject.SetActive(false);
            }

            ParticleSystem chimneySmokePS = CreateVanillaStyleChimneySmoke(
                visualRoot,
                new Vector3(0.04f, 2.56f, -0.26f),
                allItems);

            Renderer[] progressBars = new Renderer[5];
            for (int i = 0; i < 5; i++)
            {
                if (parts.TryGetValue("Furnace_Bar_" + i, out tmpRend))
                {
                    progressBars[i] = tmpRend;
                }
            }

            GameObject lightObj = new GameObject("FurnaceArcLight");
            lightObj.transform.SetParent(rootObj.transform, false);
            lightObj.transform.localPosition = new Vector3(-0.52f, 1.75f, 0.72f);
            Light workLight = lightObj.AddComponent<Light>();
            workLight.type = LightType.Point;
            workLight.color = new Color(1.00f, 0.48f, 0.14f, 1f);
            workLight.range = 11.5f;
            workLight.intensity = 0f;
            workLight.shadows = LightShadows.None;
            workLight.enabled = false;
            lightObj.SetActive(false);

            ElectricArcFurnaceVisualController vis = rootObj.AddComponent<ElectricArcFurnaceVisualController>();
            if (parts.TryGetValue("Furnace_StatusLed", out tmpRend)) vis.statusLedRenderer = tmpRend;
            if (parts.TryGetValue("Furnace_MoltenPool", out tmpRend)) vis.chamberGlowRenderer = tmpRend;
            vis.progressBarRenderers = progressBars;
            vis.workLight = workLight;
            vis.lidPivot = lidPivot.transform;
            vis.electrodePivot = electrodePivot.transform;
            vis.billetPivot = billetPivot.transform;
            vis.cutterBladePivot = cutterBladePivot.transform;
            vis.outputSlidePivot = outputSlidePivot.transform;
            vis.moltenStreamRenderer = moltenStreamRend;
            vis.moldFillRenderer = moldFillRend;
            vis.inputSlotRenderer = inputSlot;
            vis.stagingSlotRenderers = stagingSlots;
            vis.slidingSlotRenderer = slidingSlot;
            vis.chimneySmokePS = chimneySmokePS;
            node.visualController = vis;

            IndustrialInstrumentAnimator instAnim = rootObj.AddComponent<IndustrialInstrumentAnimator>();
            instAnim.BindFromManifestResource(
                "IndustrialRaft.Assets.electric_arc_furnace_instruments.txt",
                visualRoot,
                parts,
                node);
            node.instrumentAnimator = instAnim;
        }
    }
}
