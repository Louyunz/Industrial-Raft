using System;
using System.Collections.Generic;
using IndustrialRaft.Machines;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Client.Decorators
{
    public sealed partial class ClientPrefabVisualDecorator
    {
        private static void DecoratePrototypeGenerator(GameObject rootObj)
        {
            PrototypeGeneratorAnimator animator = rootObj.GetComponent<PrototypeGeneratorAnimator>();
            if (animator == null) return;

            Transform visualRoot = EnsureVisualRoot(rootObj);
            visualRoot.localPosition = Vector3.zero;
            visualRoot.localRotation = Quaternion.identity;

            Texture2D genAoOverlay = ProceduralAssetFactory.LoadBakedAoDetailTexture(
                "IndustrialRaft.Assets.prototype_generator_ao.png",
                "IR_Gen_ContactAO_Overlay",
                0.74f);

            Dictionary<string, Material> matMap = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);
            Material matIron = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Gen_CastIron", new Color(0.20f, 0.22f, 0.25f, 1f), 0.72f, 0.48f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.46f, 151, 1.10f),
                genAoOverlay);
            Material matSteel = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Gen_Steel", new Color(0.46f, 0.49f, 0.53f, 1f), 0.80f, 0.60f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.34f, 257, 1.20f),
                genAoOverlay);
            Material matHull = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Gen_Hull", new Color(0.22f, 0.40f, 0.50f, 1f), 0.16f, 0.54f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.30f, 359, 1.15f),
                genAoOverlay);
            Material matCopper = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Gen_Copper", new Color(0.82f, 0.45f, 0.20f, 1f), 0.88f, 0.72f,
                    ProceduralAssetFactory.WeatheringStyle.OxidizedCopper, 0.16f, 463, 1.35f),
                genAoOverlay);
            Material matBrass = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Gen_Brass", new Color(0.80f, 0.62f, 0.24f, 1f), 0.86f, 0.70f,
                    ProceduralAssetFactory.WeatheringStyle.OxidizedCopper, 0.16f, 569, 1.35f),
                genAoOverlay);
            Material matCeramic = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Gen_Ceramic", new Color(0.88f, 0.86f, 0.80f, 1f), 0.04f, 0.74f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredCeramic, 0.14f, 673, 1.40f),
                genAoOverlay);
            Material matWood = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Gen_Wood", new Color(0.45f, 0.30f, 0.18f, 1f), 0.00f, 0.22f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredWood, 0.88f, 773, 1.25f),
                genAoOverlay);
            Material matHazard = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Gen_Hazard", new Color(0.90f, 0.68f, 0.14f, 1f), 0.12f, 0.46f,
                    ProceduralAssetFactory.WeatheringStyle.HazardStripes, 0.36f, 877, 1.50f),
                genAoOverlay);
            Material matDark = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Gen_DarkPanel", new Color(0.13f, 0.15f, 0.18f, 1f), 0.34f, 0.46f,
                    ProceduralAssetFactory.WeatheringStyle.DarkConsole, 0.28f, 977, 1.20f),
                genAoOverlay);
            Material matPiston = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Gen_PistonSteel", new Color(0.76f, 0.79f, 0.84f, 1f), 0.90f, 0.76f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.14f, 1087, 1.40f),
                genAoOverlay);

            Material ledMat = ProceduralAssetFactory.CreateSolidMaterial("IR_Gen_Led", new Color(0.18f, 0.96f, 0.44f, 1f), 0.08f, 0.86f, new Color(0.18f, 0.96f, 0.44f, 1f));
            Material redTermMat = ProceduralAssetFactory.CreateSolidMaterial("IR_Gen_RedTerm", new Color(0.86f, 0.18f, 0.15f, 1f), 0.40f, 0.62f, Color.black);
            Material blueTermMat = ProceduralAssetFactory.CreateSolidMaterial("IR_Gen_BlueTerm", new Color(0.16f, 0.44f, 0.88f, 1f), 0.40f, 0.62f, Color.black);
            Material warnHotMat = ProceduralAssetFactory.CreateWarningDecalMaterial("IR_Gen_WarnHot", 1);

            matMap["Mat_CastIron"] = matIron;
            matMap["Mat_WeatheredSteel"] = matSteel;
            matMap["Mat_GenHull"] = matHull;
            matMap["Mat_CopperCoil"] = matCopper;
            matMap["Mat_Brass"] = matBrass;
            matMap["Mat_Ceramic"] = matCeramic;
            matMap["Mat_WoodTrim"] = matWood;
            matMap["Mat_HazardYellow"] = matHazard;
            matMap["Mat_DarkPanel"] = matDark;
            matMap["Mat_PistonSteel"] = matPiston;
            matMap["Mat_StatusLed"] = ledMat;
            matMap["Mat_RedTerminal"] = redTermMat;
            matMap["Mat_BlueTerminal"] = blueTermMat;
            matMap["Mat_WarningHot"] = warnHotMat;

            Dictionary<string, Renderer> parts = ObjMeshLoader.InstantiateParts(
                "IndustrialRaft.Assets.prototype_generator.obj",
                visualRoot,
                matMap,
                matIron,
                true);

            GameObject rotorPivot = new GameObject("RotorPivot");
            rotorPivot.transform.SetParent(visualRoot, false);
            rotorPivot.transform.localPosition = new Vector3(0f, 0.54f, 0.48f);
            rotorPivot.transform.localRotation = Quaternion.identity;

            Renderer tmpRend;
            if (parts.TryGetValue("Gen_RotorAssembly", out tmpRend) && tmpRend != null)
            {
                tmpRend.transform.SetParent(rotorPivot.transform, false);
                tmpRend.transform.localPosition = new Vector3(0f, -0.54f, -0.48f);
            }
            if (parts.TryGetValue("Gen_RotorHubBrass", out tmpRend) && tmpRend != null)
            {
                tmpRend.transform.SetParent(rotorPivot.transform, false);
                tmpRend.transform.localPosition = new Vector3(0f, -0.54f, -0.48f);
            }

            GameObject pistonPivot = new GameObject("PistonPivot");
            pistonPivot.transform.SetParent(visualRoot, false);
            pistonPivot.transform.localPosition = new Vector3(0f, 1.02f, 0f);
            pistonPivot.transform.localRotation = Quaternion.identity;

            if (parts.TryGetValue("Gen_PistonAssembly", out tmpRend) && tmpRend != null)
            {
                tmpRend.transform.SetParent(pistonPivot.transform, false);
                tmpRend.transform.localPosition = new Vector3(0f, -1.02f, 0f);
            }
            if (parts.TryGetValue("Gen_PistonCap", out tmpRend) && tmpRend != null)
            {
                tmpRend.transform.SetParent(pistonPivot.transform, false);
                tmpRend.transform.localPosition = new Vector3(0f, -1.02f, 0f);
            }

            Renderer statusLedRend = null;
            parts.TryGetValue("Gen_StatusLed", out statusLedRend);

            animator.rotorTransform = rotorPivot.transform;
            animator.pistonTransform = pistonPivot.transform;
            animator.indicatorRenderer = statusLedRend;
        }

        private static void DecorateDeckCable(GameObject rootObj)
        {
            DeckCableNode cableNode = rootObj.GetComponent<DeckCableNode>();
            if (cableNode == null) return;

            Transform surfaceFrame = cableNode.surfaceFrame != null ? cableNode.surfaceFrame : rootObj.transform.Find("SurfaceFrame");
            if (surfaceFrame == null) surfaceFrame = rootObj.transform;

            Material boxMat = ProceduralAssetFactory.CreateSolidMaterial("IR_DeckCable_Box", new Color(0.18f, 0.20f, 0.24f, 1f), 0.55f, 0.45f, Color.black);
            Material cableMat = ProceduralAssetFactory.CreateSolidMaterial("IR_DeckCable_Rubber", new Color(0.09f, 0.10f, 0.11f, 1f), 0.10f, 0.35f, Color.black);
            Material clampMat = ProceduralAssetFactory.CreateSolidMaterial("IR_DeckCable_Clamp", new Color(0.58f, 0.62f, 0.66f, 1f), 0.78f, 0.62f, Color.black);
            Material ledMat = ProceduralAssetFactory.CreateSolidMaterial("IR_DeckCable_Led", new Color(0.60f, 0.14f, 0.14f, 1f), 0.10f, 0.80f, new Color(0.25f, 0.05f, 0.05f, 1f));

            GameObject junctionBoxRoot = new GameObject("JunctionBoxRoot");
            junctionBoxRoot.transform.SetParent(surfaceFrame, false);
            junctionBoxRoot.transform.localPosition = Vector3.zero;

            CreateVisualPart("BaseFlange", PrimitiveType.Cube, junctionBoxRoot.transform,
                new Vector3(0f, 0.006f, 0f), new Vector3(0.21f, 0.012f, 0.21f), Quaternion.identity, clampMat);
            CreateVisualPart("JunctionBox", PrimitiveType.Cube, junctionBoxRoot.transform,
                new Vector3(0f, 0.022f, 0f), new Vector3(0.145f, 0.032f, 0.145f), Quaternion.identity, boxMat);
            CreateVisualPart("TopGland", PrimitiveType.Cylinder, junctionBoxRoot.transform,
                new Vector3(0f, 0.041f, 0f), new Vector3(0.046f, 0.008f, 0.046f), Quaternion.identity, cableMat);
            GameObject ledObj = CreateVisualPart("PowerIndicator", PrimitiveType.Cube, junctionBoxRoot.transform,
                new Vector3(0.042f, 0.040f, 0.042f), new Vector3(0.032f, 0.008f, 0.032f), Quaternion.identity, ledMat);

            GameObject elbowJoint = CreateVisualPart("ElbowJoint", PrimitiveType.Sphere, surfaceFrame,
                new Vector3(0f, DeckCableNode.CableCenterHeight, 0f),
                new Vector3(0.036f, 0.036f, 0.036f),
                Quaternion.identity,
                cableMat);
            elbowJoint.SetActive(false);

            cableNode.junctionBoxRoot = junctionBoxRoot;
            cableNode.elbowJoint = elbowJoint;
            cableNode.indicatorRenderer = ledObj.GetComponent<Renderer>();
        }

        private static void DecorateBatteryBank(GameObject rootObj)
        {
            BatteryBankNode bankNode = rootObj.GetComponent<BatteryBankNode>();
            if (bankNode == null) return;

            Transform visualRoot = EnsureVisualRoot(rootObj);
            visualRoot.localPosition = Vector3.zero;
            visualRoot.localRotation = Quaternion.identity;

            Texture2D bankAoOverlay = ProceduralAssetFactory.LoadBakedAoDetailTexture(
                "IndustrialRaft.Assets.battery_bank_ao.png",
                "IR_Bank_ContactAO_Overlay",
                0.74f);

            Dictionary<string, Material> matMap = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);
            Material matIron = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Bank_CastIron", new Color(0.21f, 0.23f, 0.26f, 1f), 0.72f, 0.48f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.46f, 101, 1.10f),
                bankAoOverlay);
            Material matSteel = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Bank_Steel", new Color(0.45f, 0.48f, 0.52f, 1f), 0.80f, 0.60f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.34f, 211, 1.20f),
                bankAoOverlay);
            Material matHull = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Bank_Hull", new Color(0.22f, 0.34f, 0.42f, 1f), 0.18f, 0.54f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.30f, 307, 1.15f),
                bankAoOverlay);
            Material matDark = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Bank_DarkPanel", new Color(0.13f, 0.15f, 0.18f, 1f), 0.32f, 0.46f,
                    ProceduralAssetFactory.WeatheringStyle.DarkConsole, 0.28f, 409, 1.20f),
                bankAoOverlay);
            Material matCopper = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Bank_Copper", new Color(0.82f, 0.45f, 0.20f, 1f), 0.88f, 0.72f,
                    ProceduralAssetFactory.WeatheringStyle.OxidizedCopper, 0.16f, 503, 1.35f),
                bankAoOverlay);
            Material matBrass = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Bank_Brass", new Color(0.80f, 0.62f, 0.24f, 1f), 0.86f, 0.70f,
                    ProceduralAssetFactory.WeatheringStyle.OxidizedCopper, 0.16f, 607, 1.35f),
                bankAoOverlay);
            Material matCeramic = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Bank_Ceramic", new Color(0.86f, 0.84f, 0.78f, 1f), 0.04f, 0.72f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredCeramic, 0.14f, 701, 1.40f),
                bankAoOverlay);
            Material matWood = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Bank_Wood", new Color(0.46f, 0.31f, 0.19f, 1f), 0.00f, 0.22f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredWood, 0.88f, 809, 1.25f),
                bankAoOverlay);
            Material matHazard = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Bank_Hazard", new Color(0.90f, 0.68f, 0.14f, 1f), 0.12f, 0.46f,
                    ProceduralAssetFactory.WeatheringStyle.HazardStripes, 0.36f, 907, 1.50f),
                bankAoOverlay);
            Material matRubber = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateSolidMaterial("IR_Bank_Rubber", new Color(0.11f, 0.12f, 0.13f, 1f), 0.04f, 0.26f, Color.black),
                bankAoOverlay);
            Material matDial = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateSolidMaterial("IR_Bank_Dial", new Color(0.92f, 0.90f, 0.82f, 1f), 0.04f, 0.74f, Color.black),
                bankAoOverlay);
            Material matInstRed = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateSolidMaterial("IR_Bank_InstRed", new Color(0.84f, 0.18f, 0.14f, 1f), 0.15f, 0.56f, Color.black),
                bankAoOverlay);

            Material redTermMat = ProceduralAssetFactory.CreateSolidMaterial("IR_Bank_RedTerm", new Color(0.86f, 0.18f, 0.15f, 1f), 0.40f, 0.62f, Color.black);
            Material blueTermMat = ProceduralAssetFactory.CreateSolidMaterial("IR_Bank_BlueTerm", new Color(0.16f, 0.44f, 0.88f, 1f), 0.40f, 0.62f, Color.black);
            Material barOffMat = ProceduralAssetFactory.CreateSolidMaterial("IR_Bank_BarOff", new Color(0.16f, 0.18f, 0.22f, 1f), 0.10f, 0.76f, Color.black);
            Material ledMat = ProceduralAssetFactory.CreateSolidMaterial("IR_Bank_Led", new Color(0.55f, 0.14f, 0.14f, 1f), 0.08f, 0.86f, new Color(0.25f, 0.05f, 0.05f, 1f));
            Material warnHvMat = ProceduralAssetFactory.CreateWarningDecalMaterial("IR_Bank_WarnHV", 0);

            matMap["Mat_CastIron"] = matIron;
            matMap["Mat_WeatheredSteel"] = matSteel;
            matMap["Mat_BankHull"] = matHull;
            matMap["Mat_DarkPanel"] = matDark;
            matMap["Mat_CopperCoil"] = matCopper;
            matMap["Mat_Brass"] = matBrass;
            matMap["Mat_Ceramic"] = matCeramic;
            matMap["Mat_WoodTrim"] = matWood;
            matMap["Mat_HazardYellow"] = matHazard;
            matMap["Mat_Rubber"] = matRubber;
            matMap["Mat_InstrumentDial"] = matDial;
            matMap["Mat_InstrumentRed"] = matInstRed;
            matMap["Mat_RedTerminal"] = redTermMat;
            matMap["Mat_BlueTerminal"] = blueTermMat;
            matMap["Mat_ChargeBar"] = barOffMat;
            matMap["Mat_StatusLed"] = ledMat;
            matMap["Mat_WarningHV"] = warnHvMat;

            Dictionary<string, Renderer> parts = ObjMeshLoader.InstantiateParts(
                "IndustrialRaft.Assets.battery_bank.obj",
                visualRoot,
                matMap,
                matIron,
                true);

            Renderer[] chargeBarRenderers = new Renderer[5];
            Renderer tmpRend;
            for (int i = 0; i < 5; i++)
            {
                if (parts.TryGetValue("Bank_ChargeBar_" + i, out tmpRend))
                {
                    chargeBarRenderers[i] = tmpRend;
                }
            }
            Renderer statusLedRend = null;
            parts.TryGetValue("Bank_StatusLed", out statusLedRend);

            bankNode.indicatorRenderer = statusLedRend;
            bankNode.chargeBarRenderers = chargeBarRenderers;
        }

        private static void DecorateCapacitorBank(GameObject rootObj)
        {
            CapacitorBankNode capNode = rootObj.GetComponent<CapacitorBankNode>();
            if (capNode == null) return;

            Transform visualRoot = EnsureVisualRoot(rootObj);
            visualRoot.localPosition = Vector3.zero;
            visualRoot.localRotation = Quaternion.identity;

            Texture2D capAoOverlay = ProceduralAssetFactory.LoadBakedAoDetailTexture(
                "IndustrialRaft.Assets.capacitor_bank_ao.png",
                "IR_Cap_ContactAO_Overlay",
                0.74f);

            Dictionary<string, Material> matMap = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);
            Material matIron = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Cap_CastIron", new Color(0.20f, 0.22f, 0.25f, 1f), 0.74f, 0.50f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.44f, 1103, 1.10f),
                capAoOverlay);
            Material matSteel = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Cap_Steel", new Color(0.50f, 0.54f, 0.58f, 1f), 0.82f, 0.62f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.30f, 1213, 1.20f),
                capAoOverlay);
            Material matHull = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Cap_Hull", new Color(0.16f, 0.25f, 0.44f, 1f), 0.22f, 0.56f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.28f, 1307, 1.15f),
                capAoOverlay);
            Material matCan = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Cap_Cylinder", new Color(0.36f, 0.46f, 0.58f, 1f), 0.78f, 0.68f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.18f, 1409, 1.30f),
                capAoOverlay);
            Material matDark = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Cap_DarkPanel", new Color(0.13f, 0.15f, 0.19f, 1f), 0.30f, 0.48f,
                    ProceduralAssetFactory.WeatheringStyle.DarkConsole, 0.26f, 1511, 1.20f),
                capAoOverlay);
            Material matCopper = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Cap_Copper", new Color(0.86f, 0.48f, 0.22f, 1f), 0.90f, 0.74f,
                    ProceduralAssetFactory.WeatheringStyle.OxidizedCopper, 0.14f, 1607, 1.35f),
                capAoOverlay);
            Material matBrass = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Cap_Brass", new Color(0.82f, 0.64f, 0.24f, 1f), 0.86f, 0.72f,
                    ProceduralAssetFactory.WeatheringStyle.OxidizedCopper, 0.14f, 1709, 1.35f),
                capAoOverlay);
            Material matCeramic = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Cap_Ceramic", new Color(0.90f, 0.89f, 0.85f, 1f), 0.04f, 0.76f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredCeramic, 0.12f, 1801, 1.40f),
                capAoOverlay);
            Material matWood = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Cap_Wood", new Color(0.46f, 0.31f, 0.19f, 1f), 0.00f, 0.22f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredWood, 0.88f, 1907, 1.25f),
                capAoOverlay);
            Material matHazard = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Cap_Hazard", new Color(0.90f, 0.68f, 0.14f, 1f), 0.12f, 0.46f,
                    ProceduralAssetFactory.WeatheringStyle.HazardStripes, 0.36f, 2003, 1.50f),
                capAoOverlay);
            Material matRubber = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateSolidMaterial("IR_Cap_Rubber", new Color(0.11f, 0.12f, 0.13f, 1f), 0.04f, 0.26f, Color.black),
                capAoOverlay);

            Material redTermMat = ProceduralAssetFactory.CreateSolidMaterial("IR_Cap_RedTerm", new Color(0.86f, 0.18f, 0.15f, 1f), 0.40f, 0.62f, Color.black);
            Material blueTermMat = ProceduralAssetFactory.CreateSolidMaterial("IR_Cap_BlueTerm", new Color(0.16f, 0.44f, 0.88f, 1f), 0.40f, 0.62f, Color.black);
            Material barOffMat = ProceduralAssetFactory.CreateSolidMaterial("IR_Cap_BarOff", new Color(0.16f, 0.18f, 0.22f, 1f), 0.10f, 0.76f, Color.black);
            Material ledMat = ProceduralAssetFactory.CreateSolidMaterial("IR_Cap_Led", new Color(0.55f, 0.14f, 0.14f, 1f), 0.08f, 0.86f, new Color(0.25f, 0.05f, 0.05f, 1f));
            Material warnHvMat = ProceduralAssetFactory.CreateWarningDecalMaterial("IR_Cap_WarnHV", 0);

            matMap["Mat_CastIron"] = matIron;
            matMap["Mat_WeatheredSteel"] = matSteel;
            matMap["Mat_CapHull"] = matHull;
            matMap["Mat_CapCylinder"] = matCan;
            matMap["Mat_DarkPanel"] = matDark;
            matMap["Mat_CopperCoil"] = matCopper;
            matMap["Mat_Brass"] = matBrass;
            matMap["Mat_Ceramic"] = matCeramic;
            matMap["Mat_WoodTrim"] = matWood;
            matMap["Mat_HazardYellow"] = matHazard;
            matMap["Mat_Rubber"] = matRubber;
            matMap["Mat_RedTerminal"] = redTermMat;
            matMap["Mat_BlueTerminal"] = blueTermMat;
            matMap["Mat_ChargeBar"] = barOffMat;
            matMap["Mat_StatusLed"] = ledMat;
            matMap["Mat_WarningHV"] = warnHvMat;

            Dictionary<string, Renderer> parts = ObjMeshLoader.InstantiateParts(
                "IndustrialRaft.Assets.capacitor_bank.obj",
                visualRoot,
                matMap,
                matIron,
                true);

            Renderer[] chargeBarRenderers = new Renderer[5];
            Renderer tmpRend;
            for (int i = 0; i < 5; i++)
            {
                if (parts.TryGetValue("Cap_ChargeBar_" + i, out tmpRend))
                {
                    chargeBarRenderers[i] = tmpRend;
                }
            }
            Renderer statusLedRend = null;
            parts.TryGetValue("Cap_StatusLed", out statusLedRend);

            capNode.indicatorRenderer = statusLedRend;
            capNode.chargeBarRenderers = chargeBarRenderers;
        }

        private static void DecorateIndustrialLamp(GameObject rootObj)
        {
            IndustrialLampNode lampNode = rootObj.GetComponent<IndustrialLampNode>();
            if (lampNode == null) return;

            Transform visualRoot = EnsureVisualRoot(rootObj);
            visualRoot.localPosition = Vector3.zero;
            visualRoot.localRotation = Quaternion.Euler(0f, 180f, 0f);

            Dictionary<string, Material> matMap = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);
            Material matWood = ProceduralAssetFactory.CreateSolidMaterial("IR_Lamp_WoodBase", new Color(0.42f, 0.27f, 0.16f, 1f), 0.05f, 0.22f, Color.black);
            Material matIron = ProceduralAssetFactory.CreateSolidMaterial("IR_Lamp_CastIron", new Color(0.20f, 0.22f, 0.25f, 1f), 0.72f, 0.48f, Color.black);
            Material matBrass = ProceduralAssetFactory.CreateSolidMaterial("IR_Lamp_Brass", new Color(0.76f, 0.56f, 0.24f, 1f), 0.82f, 0.65f, Color.black);
            Material matEnamelOut = ProceduralAssetFactory.CreateSolidMaterial("IR_Lamp_EnamelOuter", new Color(0.16f, 0.44f, 0.48f, 1f), 0.30f, 0.70f, Color.black);
            Material matEnamelIn = ProceduralAssetFactory.CreateSolidMaterial("IR_Lamp_EnamelInner", new Color(0.93f, 0.89f, 0.78f, 1f), 0.05f, 0.75f, Color.black);
            Material matCage = ProceduralAssetFactory.CreateSolidMaterial("IR_Lamp_SteelCage", new Color(0.30f, 0.32f, 0.34f, 1f), 0.80f, 0.58f, Color.black);
            Material matGlass = ProceduralAssetFactory.CreateTransparentMaterial("IR_Lamp_GlassBulb", new Color(0.75f, 0.80f, 0.82f, 0.32f), 0.88f, Color.black);
            Material matFilament = ProceduralAssetFactory.CreateSolidMaterial("IR_Lamp_Filament", new Color(0.28f, 0.24f, 0.20f, 1f), 0.20f, 0.60f, Color.black);
            Material matLed = ProceduralAssetFactory.CreateSolidMaterial("IR_Lamp_IndicatorLed", new Color(0.55f, 0.14f, 0.14f, 1f), 0.10f, 0.85f, new Color(0.16f, 0.04f, 0.04f, 1f));
            Material matRed = ProceduralAssetFactory.CreateSolidMaterial("IR_Lamp_RedTerminal", new Color(0.86f, 0.18f, 0.15f, 1f), 0.40f, 0.60f, Color.black);
            Material matBlue = ProceduralAssetFactory.CreateSolidMaterial("IR_Lamp_BlueTerminal", new Color(0.16f, 0.44f, 0.88f, 1f), 0.40f, 0.60f, Color.black);

            matMap["Mat_WoodBase"] = matWood;
            matMap["Mat_CastIron"] = matIron;
            matMap["Mat_Brass"] = matBrass;
            matMap["Mat_EnamelOuter"] = matEnamelOut;
            matMap["Mat_EnamelInner"] = matEnamelIn;
            matMap["Mat_SteelCage"] = matCage;
            matMap["Mat_GlassBulb"] = matGlass;
            matMap["Mat_Filament"] = matFilament;
            matMap["Mat_IndicatorLed"] = matLed;
            matMap["Mat_RedTerminal"] = matRed;
            matMap["Mat_BlueTerminal"] = matBlue;

            Dictionary<string, Renderer> parts = ObjMeshLoader.InstantiateParts(
                "IndustrialRaft.Assets.industrial_lamp.obj",
                visualRoot,
                matMap,
                matIron);

            GameObject lightObj = new GameObject("LampPointLight");
            lightObj.transform.SetParent(rootObj.transform, false);
            lightObj.transform.localPosition = new Vector3(0f, 1.165f, 0.205f);
            Light pointLight = lightObj.AddComponent<Light>();
            pointLight.type = LightType.Point;
            pointLight.color = new Color(1.0f, 0.82f, 0.48f, 1f);
            pointLight.range = 14f;
            pointLight.intensity = 0f;
            pointLight.shadows = LightShadows.Soft;
            pointLight.enabled = false;
            lightObj.SetActive(false);

            lampNode.pointLight = pointLight;
            Renderer tmpRend;
            if (parts.TryGetValue("Lamp_GlassBulb", out tmpRend)) lampNode.bulbRenderer = tmpRend;
            if (parts.TryGetValue("Lamp_Filament", out tmpRend)) lampNode.filamentRenderer = tmpRend;
            if (parts.TryGetValue("Lamp_EnamelShadeInner", out tmpRend)) lampNode.shadeInnerRenderer = tmpRend;
            if (parts.TryGetValue("Lamp_IndicatorLed", out tmpRend)) lampNode.indicatorRenderer = tmpRend;
        }

        private static void DecorateToolChargingStation(GameObject rootObj)
        {
            ToolChargingStationNode stationNode = rootObj.GetComponent<ToolChargingStationNode>();
            if (stationNode == null) return;

            Transform visualRoot = EnsureVisualRoot(rootObj);
            visualRoot.localPosition = Vector3.zero;
            visualRoot.localRotation = Quaternion.identity;

            Texture2D stationAoOverlay = ProceduralAssetFactory.LoadBakedAoDetailTexture(
                "IndustrialRaft.Assets.charging_station_ao.png",
                "IR_Station_ContactAO_Overlay",
                0.74f);

            Dictionary<string, Material> matMap = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);
            Material matIron = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Station_CastIron", new Color(0.20f, 0.22f, 0.25f, 1f), 0.72f, 0.48f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.46f, 131, 1.10f),
                stationAoOverlay);
            Material matSteel = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Station_Steel", new Color(0.46f, 0.49f, 0.53f, 1f), 0.80f, 0.60f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.34f, 239, 1.20f),
                stationAoOverlay);
            Material matTeal = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Station_Teal", new Color(0.14f, 0.42f, 0.48f, 1f), 0.18f, 0.56f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.30f, 347, 1.15f),
                stationAoOverlay);
            Material matWood = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Station_Wood", new Color(0.44f, 0.29f, 0.17f, 1f), 0.00f, 0.22f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredWood, 0.88f, 449, 1.25f),
                stationAoOverlay);
            Material matDark = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Station_Dark", new Color(0.14f, 0.16f, 0.19f, 1f), 0.35f, 0.46f,
                    ProceduralAssetFactory.WeatheringStyle.DarkConsole, 0.28f, 557, 1.20f),
                stationAoOverlay);
            Material matCopper = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Station_Copper", new Color(0.82f, 0.45f, 0.20f, 1f), 0.88f, 0.74f,
                    ProceduralAssetFactory.WeatheringStyle.OxidizedCopper, 0.16f, 659, 1.35f),
                stationAoOverlay);
            Material matBrass = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Station_Brass", new Color(0.80f, 0.62f, 0.24f, 1f), 0.86f, 0.70f,
                    ProceduralAssetFactory.WeatheringStyle.OxidizedCopper, 0.16f, 761, 1.35f),
                stationAoOverlay);
            Material matCeramic = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Station_Ceramic", new Color(0.86f, 0.84f, 0.78f, 1f), 0.04f, 0.72f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredCeramic, 0.14f, 863, 1.40f),
                stationAoOverlay);
            Material matHazard = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Station_Hazard", new Color(0.90f, 0.68f, 0.14f, 1f), 0.12f, 0.46f,
                    ProceduralAssetFactory.WeatheringStyle.HazardStripes, 0.36f, 967, 1.50f),
                stationAoOverlay);
            Material matRubber = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateSolidMaterial("IR_Station_Rubber", new Color(0.11f, 0.12f, 0.13f, 1f), 0.04f, 0.26f, Color.black),
                stationAoOverlay);
            Material matDial = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateSolidMaterial("IR_Station_Dial", new Color(0.92f, 0.90f, 0.82f, 1f), 0.04f, 0.74f, Color.black),
                stationAoOverlay);
            Material matInstRed = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateSolidMaterial("IR_Station_InstRed", new Color(0.84f, 0.18f, 0.14f, 1f), 0.15f, 0.56f, Color.black),
                stationAoOverlay);

            Material matPad = ProceduralAssetFactory.CreateSolidMaterial("IR_Station_Pad", new Color(0.12f, 0.44f, 0.52f, 1f), 0.10f, 0.75f, Color.black);
            Material matLed = ProceduralAssetFactory.CreateSolidMaterial("IR_Station_Led", new Color(0.45f, 0.14f, 0.14f, 1f), 0.05f, 0.85f, Color.black);
            Material matBar = ProceduralAssetFactory.CreateSolidMaterial("IR_Station_Bar", new Color(0.14f, 0.16f, 0.20f, 1f), 0.05f, 0.80f, Color.black);
            Material matRed = ProceduralAssetFactory.CreateSolidMaterial("IR_Station_Red", new Color(0.86f, 0.18f, 0.15f, 1f), 0.40f, 0.60f, Color.black);
            Material matBlue = ProceduralAssetFactory.CreateSolidMaterial("IR_Station_Blue", new Color(0.16f, 0.44f, 0.88f, 1f), 0.40f, 0.60f, Color.black);
            Material matWarnHv = ProceduralAssetFactory.CreateWarningDecalMaterial("IR_Station_WarnHV", 0);

            matMap["Mat_CastIron"] = matIron;
            matMap["Mat_WeatheredSteel"] = matSteel;
            matMap["Mat_HousingTeal"] = matTeal;
            matMap["Mat_WoodBase"] = matWood;
            matMap["Mat_DarkMetal"] = matDark;
            matMap["Mat_Copper"] = matCopper;
            matMap["Mat_Brass"] = matBrass;
            matMap["Mat_Ceramic"] = matCeramic;
            matMap["Mat_HazardYellow"] = matHazard;
            matMap["Mat_Rubber"] = matRubber;
            matMap["Mat_InstrumentDial"] = matDial;
            matMap["Mat_InstrumentRed"] = matInstRed;
            matMap["Mat_ChargePad"] = matPad;
            matMap["Mat_StatusLed"] = matLed;
            matMap["Mat_ChargeBar"] = matBar;
            matMap["Mat_RedTerminal"] = matRed;
            matMap["Mat_BlueTerminal"] = matBlue;
            matMap["Mat_WarningHV"] = matWarnHv;

            Dictionary<string, Renderer> parts = ObjMeshLoader.InstantiateParts(
                "IndustrialRaft.Assets.charging_station.obj",
                visualRoot,
                matMap,
                matIron,
                true);

            GameObject mountObj = new GameObject("DockedToolMount");
            mountObj.transform.SetParent(rootObj.transform, false);
            mountObj.transform.localPosition = new Vector3(0f, 0.86f, 0.05f);

            GameObject lightObj = new GameObject("ChargingPointLight");
            lightObj.transform.SetParent(rootObj.transform, false);
            lightObj.transform.localPosition = new Vector3(0f, 0.98f, 0.05f);
            Light chargeLight = lightObj.AddComponent<Light>();
            chargeLight.type = LightType.Point;
            chargeLight.color = new Color(0.16f, 0.92f, 1.00f, 1f);
            chargeLight.range = 4.5f;
            chargeLight.intensity = 0f;
            chargeLight.shadows = LightShadows.None;
            chargeLight.enabled = false;
            lightObj.SetActive(false);

            stationNode.dockedToolMount = mountObj.transform;
            stationNode.chargingLight = chargeLight;

            Renderer tmpRend;
            if (parts.TryGetValue("Station_StatusLed", out tmpRend)) stationNode.statusLedRenderer = tmpRend;
            if (parts.TryGetValue("Station_ChargePad", out tmpRend)) stationNode.chargePadRenderer = tmpRend;
            Renderer[] bars = new Renderer[5];
            for (int i = 0; i < 5; i++)
            {
                if (parts.TryGetValue("Station_Bar_" + i, out tmpRend))
                {
                    bars[i] = tmpRend;
                }
            }
            stationNode.chargeBarRenderers = bars;
        }

        private static void DecorateElectricEngine(GameObject rootObj)
        {
            ElectricEngineNode engineNode = rootObj.GetComponent<ElectricEngineNode>();
            if (engineNode == null) return;

            Transform visualRoot = EnsureVisualRoot(rootObj);
            visualRoot.localPosition = ElectricEngineNode.CenterLocalOffset;
            visualRoot.localRotation = Quaternion.Euler(0f, 180f, 0f);

            Texture2D engineAoOverlay = ProceduralAssetFactory.LoadBakedAoDetailTexture(
                "IndustrialRaft.Assets.electric_engine_ao.png",
                "IR_EE_ContactAO_Overlay",
                0.74f);

            Dictionary<string, Material> matMap = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);
            Material matWoodFrame = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_EE_WoodFrame", new Color(0.42f, 0.27f, 0.16f, 1f), 0.00f, 0.22f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredWood, 0.90f, 163, 1.15f),
                engineAoOverlay);
            Material matWoodPaddle = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_EE_WoodPaddle", new Color(0.54f, 0.36f, 0.20f, 1f), 0.00f, 0.26f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredWood, 0.88f, 269, 1.25f),
                engineAoOverlay);
            Material matCastIron = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_EE_CastIron", new Color(0.19f, 0.21f, 0.24f, 1f), 0.72f, 0.46f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.46f, 373, 1.05f),
                engineAoOverlay);
            Material matSteel = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_EE_WeatheredSteel", new Color(0.42f, 0.46f, 0.50f, 1f), 0.80f, 0.60f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.34f, 479, 1.15f),
                engineAoOverlay);
            Material matTeal = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_EE_EnamelTeal", new Color(0.15f, 0.42f, 0.46f, 1f), 0.18f, 0.58f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.28f, 577, 1.15f),
                engineAoOverlay);
            Material matCopper = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_EE_CopperCoil", new Color(0.82f, 0.45f, 0.20f, 1f), 0.88f, 0.72f,
                    ProceduralAssetFactory.WeatheringStyle.OxidizedCopper, 0.16f, 683, 1.35f),
                engineAoOverlay);
            Material matBrass = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_EE_Brass", new Color(0.80f, 0.62f, 0.24f, 1f), 0.86f, 0.70f,
                    ProceduralAssetFactory.WeatheringStyle.OxidizedCopper, 0.16f, 787, 1.35f),
                engineAoOverlay);
            Material matCeramic = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_EE_Ceramic", new Color(0.86f, 0.84f, 0.78f, 1f), 0.04f, 0.72f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredCeramic, 0.14f, 883, 1.40f),
                engineAoOverlay);
            Material matHazard = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_EE_HazardYellow", new Color(0.92f, 0.70f, 0.14f, 1f), 0.12f, 0.48f,
                    ProceduralAssetFactory.WeatheringStyle.HazardStripes, 0.36f, 991, 1.40f),
                engineAoOverlay);
            Material matDark = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_EE_DarkPanel", new Color(0.13f, 0.15f, 0.18f, 1f), 0.32f, 0.46f,
                    ProceduralAssetFactory.WeatheringStyle.DarkConsole, 0.28f, 1093, 1.20f),
                engineAoOverlay);
            Material matRubber = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateSolidMaterial("IR_EE_Rubber", new Color(0.10f, 0.11f, 0.12f, 1f), 0.04f, 0.26f, Color.black),
                engineAoOverlay);
            Material matRed = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_EE_RedPaint", new Color(0.76f, 0.18f, 0.15f, 1f), 0.16f, 0.56f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.26f, 1193, 1.20f),
                engineAoOverlay);
            Material matBlue = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateSolidMaterial("IR_EE_BlueTerminal", new Color(0.16f, 0.44f, 0.88f, 1f), 0.35f, 0.60f, Color.black),
                engineAoOverlay);
            Material matGauge = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateSolidMaterial("IR_EE_GaugeDial", new Color(0.92f, 0.90f, 0.82f, 1f), 0.04f, 0.75f, Color.black),
                engineAoOverlay);

            Material matLed = ProceduralAssetFactory.CreateSolidMaterial("IR_EE_IndicatorLed", new Color(0.55f, 0.14f, 0.14f, 1f), 0.10f, 0.85f, new Color(0.16f, 0.04f, 0.04f, 1f));
            Material matWarnHv = ProceduralAssetFactory.CreateWarningDecalMaterial("IR_EE_WarnHV", 0);
            Material matWarnHot = ProceduralAssetFactory.CreateWarningDecalMaterial("IR_EE_WarnHot", 1);
            Material matArrow = ProceduralAssetFactory.CreateSolidMaterial("IR_EE_ArrowYellow", new Color(0.94f, 0.72f, 0.14f, 1f), 0.16f, 0.50f, Color.black);

            matMap["Mat_WoodFrame"] = matWoodFrame;
            matMap["Mat_WoodPaddle"] = matWoodPaddle;
            matMap["Mat_CastIron"] = matCastIron;
            matMap["Mat_WeatheredSteel"] = matSteel;
            matMap["Mat_WeatheredSteel_Rot"] = matSteel;
            matMap["Mat_EnamelTeal"] = matTeal;
            matMap["Mat_CopperCoil"] = matCopper;
            matMap["Mat_Brass"] = matBrass;
            matMap["Mat_Brass_Rot"] = matBrass;
            matMap["Mat_Ceramic"] = matCeramic;
            matMap["Mat_HazardYellow"] = matHazard;
            matMap["Mat_DarkPanel"] = matDark;
            matMap["Mat_Rubber"] = matRubber;
            matMap["Mat_RedPaint"] = matRed;
            matMap["Mat_RedPaint_Rot"] = matRed;
            matMap["Mat_BlueTerminal"] = matBlue;
            matMap["Mat_GaugeDial"] = matGauge;
            matMap["Mat_IndicatorLed"] = matLed;
            matMap["Mat_WarningHV"] = matWarnHv;
            matMap["Mat_WarningHot"] = matWarnHot;

            Dictionary<string, Renderer> parts = ObjMeshLoader.InstantiateParts(
                "IndustrialRaft.Assets.electric_engine.obj",
                visualRoot,
                matMap,
                matCastIron,
                true);

            GameObject paddlePivot = new GameObject("PaddleWheelPivot");
            paddlePivot.transform.SetParent(visualRoot, false);
            paddlePivot.transform.localPosition = new Vector3(0f, 0.74f, 0f);
            paddlePivot.transform.localRotation = Quaternion.identity;

            Renderer tmpRend;
            if (parts.TryGetValue("Engine_PaddleWheel_Metal", out tmpRend) && tmpRend != null)
            {
                tmpRend.transform.SetParent(paddlePivot.transform, false);
                tmpRend.transform.localPosition = new Vector3(0f, -0.74f, 0f);
            }
            if (parts.TryGetValue("Engine_PaddleWheel_Blades", out tmpRend) && tmpRend != null)
            {
                tmpRend.transform.SetParent(paddlePivot.transform, false);
                tmpRend.transform.localPosition = new Vector3(0f, -0.74f, 0f);
            }
            if (parts.TryGetValue("Engine_BullGears", out tmpRend) && tmpRend != null)
            {
                tmpRend.transform.SetParent(paddlePivot.transform, false);
                tmpRend.transform.localPosition = new Vector3(0f, -0.74f, 0f);
            }

            GameObject pinionPivot = new GameObject("PinionGearPivot");
            pinionPivot.transform.SetParent(visualRoot, false);
            pinionPivot.transform.localPosition = new Vector3(0f, 0.74f, 0.515f);
            pinionPivot.transform.localRotation = Quaternion.identity;
            if (parts.TryGetValue("Engine_PinionGears", out tmpRend) && tmpRend != null)
            {
                tmpRend.transform.SetParent(pinionPivot.transform, false);
                tmpRend.transform.localPosition = new Vector3(0f, -0.74f, -0.515f);
            }

            GameObject throttlePivot = new GameObject("ThrottleLeverPivot");
            throttlePivot.transform.SetParent(visualRoot, false);
            throttlePivot.transform.localPosition = new Vector3(1.80f, 1.10f, -1.24f);
            throttlePivot.transform.localRotation = Quaternion.identity;
            if (parts.TryGetValue("Engine_ThrottleLever", out tmpRend) && tmpRend != null)
            {
                tmpRend.transform.SetParent(throttlePivot.transform, false);
                tmpRend.transform.localPosition = new Vector3(-1.80f, -1.10f, 1.24f);
            }

            GameObject dirPivot = new GameObject("DirectionLeverPivot");
            dirPivot.transform.SetParent(visualRoot, false);
            dirPivot.transform.localPosition = new Vector3(1.36f, 1.10f, -1.24f);
            dirPivot.transform.localRotation = Quaternion.identity;
            if (parts.TryGetValue("Engine_DirectionLever", out tmpRend) && tmpRend != null)
            {
                tmpRend.transform.SetParent(dirPivot.transform, false);
                tmpRend.transform.localPosition = new Vector3(-1.36f, -1.10f, 1.24f);
            }

            CreateEngineDirectionArrow(rootObj.transform, ElectricEngineNode.CenterLocalOffset + new Vector3(0f, 0.115f, 1.78f), matArrow);

            engineNode.paddleWheelPivot = paddlePivot.transform;
            engineNode.pinionGearPivot = pinionPivot.transform;
            engineNode.throttleLeverPivot = throttlePivot.transform;
            engineNode.directionLeverPivot = dirPivot.transform;
            if (parts.TryGetValue("Engine_IndicatorLed", out tmpRend)) engineNode.indicatorRenderer = tmpRend;
        }

        private static Dictionary<string, Material> _cableConnectorMaterials;
        private static Material _cableConnectorFallbackMat;

        private static void EnsureCableConnectorMaterials()
        {
            if (_cableConnectorMaterials != null && _cableConnectorFallbackMat != null)
            {
                return;
            }

            Texture2D aoOverlay = ProceduralAssetFactory.LoadBakedAoDetailTexture(
                "IndustrialRaft.Assets.cable_connector_ao.png",
                "IR_CableConn_ContactAO_Overlay",
                0.76f);

            Material matWood = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_CableConn_WoodBoard", new Color(0.46f, 0.31f, 0.18f, 1f), 0.00f, 0.22f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredWood, 0.88f, 1601, 2.20f),
                aoOverlay);
            Material matIron = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_CableConn_CastIron", new Color(0.21f, 0.23f, 0.26f, 1f), 0.74f, 0.48f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.44f, 1607, 2.00f),
                aoOverlay);
            Material matCeramic = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_CableConn_Ceramic", new Color(0.87f, 0.84f, 0.78f, 1f), 0.04f, 0.72f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredCeramic, 0.14f, 1609, 2.00f),
                aoOverlay);
            Material matBrass = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_CableConn_Brass", new Color(0.82f, 0.64f, 0.24f, 1f), 0.86f, 0.70f,
                    ProceduralAssetFactory.WeatheringStyle.OxidizedCopper, 0.16f, 1613, 2.20f),
                aoOverlay);
            Material matCopper = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_CableConn_CopperWire", new Color(0.84f, 0.45f, 0.20f, 1f), 0.88f, 0.72f,
                    ProceduralAssetFactory.WeatheringStyle.OxidizedCopper, 0.16f, 1619, 2.20f),
                aoOverlay);
            Material matRed = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateSolidMaterial(
                    "IR_CableConn_RedTerminal", new Color(0.86f, 0.17f, 0.14f, 1f), 0.24f, 0.56f, Color.black),
                aoOverlay);
            Material matBlue = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateSolidMaterial(
                    "IR_CableConn_BlueTerminal", new Color(0.15f, 0.44f, 0.88f, 1f), 0.24f, 0.56f, Color.black),
                aoOverlay);

            _cableConnectorMaterials = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);
            _cableConnectorMaterials["Mat_WoodBoard"] = matWood;
            _cableConnectorMaterials["Mat_CastIron"] = matIron;
            _cableConnectorMaterials["Mat_Ceramic"] = matCeramic;
            _cableConnectorMaterials["Mat_Brass"] = matBrass;
            _cableConnectorMaterials["Mat_CopperWire"] = matCopper;
            _cableConnectorMaterials["Mat_RedTerminal"] = matRed;
            _cableConnectorMaterials["Mat_BlueTerminal"] = matBlue;
            _cableConnectorFallbackMat = matWood;
        }

        public void DecorateCableConnectorSlotModel(GameObject slotModelRoot)
        {
            if (slotModelRoot == null)
            {
                return;
            }
            EnsureCableConnectorMaterials();
            ObjMeshLoader.InstantiateParts(
                "IndustrialRaft.Assets.cable_connector.obj",
                slotModelRoot.transform,
                _cableConnectorMaterials,
                _cableConnectorFallbackMat,
                true);
        }

        private static void CreateEngineDirectionArrow(Transform parent, Vector3 localPos, Material arrowMat)
        {
            GameObject arrowRoot = new GameObject("ForwardDirectionArrow");
            arrowRoot.transform.SetParent(parent, false);
            arrowRoot.transform.localPosition = localPos;
            arrowRoot.transform.localRotation = Quaternion.identity;

            CreateVisualPart("ArrowShaft", PrimitiveType.Cube, arrowRoot.transform,
                new Vector3(0f, 0f, -0.06f), new Vector3(0.11f, 0.025f, 0.36f), Quaternion.identity, arrowMat);
            CreateVisualPart("ArrowWingLeft", PrimitiveType.Cube, arrowRoot.transform,
                new Vector3(-0.11f, 0f, 0.13f), new Vector3(0.095f, 0.025f, 0.30f), Quaternion.Euler(0f, 45f, 0f), arrowMat);
            CreateVisualPart("ArrowWingRight", PrimitiveType.Cube, arrowRoot.transform,
                new Vector3(0.11f, 0f, 0.13f), new Vector3(0.095f, 0.025f, 0.30f), Quaternion.Euler(0f, -45f, 0f), arrowMat);
        }

        private static void DecorateWindTurbine(GameObject rootObj)
        {
            WindTurbineNode wtNode = rootObj.GetComponent<WindTurbineNode>();
            if (wtNode == null) return;

            Transform visualRoot = EnsureVisualRoot(rootObj);
            visualRoot.localPosition = Vector3.zero;
            visualRoot.localRotation = Quaternion.identity;

            Texture2D aoOverlay = ProceduralAssetFactory.LoadBakedAoDetailTexture(
                "IndustrialRaft.Assets.wind_turbine_ao.png",
                "IR_WindTurbine_ContactAO_Overlay",
                0.72f);

            Dictionary<string, Material> matMap = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);
            Material matIron = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_WT_CastIron", new Color(0.20f, 0.22f, 0.25f, 1f), 0.72f, 0.48f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.42f, 4101, 1.15f),
                aoOverlay);
            Material matSteel = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_WT_Steel", new Color(0.56f, 0.60f, 0.64f, 1f), 0.78f, 0.60f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.28f, 4109, 1.25f),
                aoOverlay);
            Material matTowerPaint = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_WT_TowerPaint", new Color(0.84f, 0.85f, 0.82f, 1f), 0.14f, 0.56f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.24f, 4117, 1.20f),
                aoOverlay);
            Material matBlade = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_WT_Blade", new Color(0.90f, 0.91f, 0.88f, 1f), 0.12f, 0.64f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.16f, 4127, 1.30f),
                aoOverlay);
            Material matAccent = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_WT_Accent", new Color(0.86f, 0.34f, 0.12f, 1f), 0.16f, 0.52f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.24f, 4133, 1.25f),
                aoOverlay);
            Material matCopper = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_WT_Copper", new Color(0.82f, 0.45f, 0.20f, 1f), 0.88f, 0.72f,
                    ProceduralAssetFactory.WeatheringStyle.OxidizedCopper, 0.16f, 4139, 1.35f),
                aoOverlay);
            Material matDark = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_WT_DarkPanel", new Color(0.13f, 0.15f, 0.18f, 1f), 0.34f, 0.46f,
                    ProceduralAssetFactory.WeatheringStyle.DarkConsole, 0.28f, 4153, 1.20f),
                aoOverlay);
            Material matHazard = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_WT_Hazard", new Color(0.90f, 0.68f, 0.14f, 1f), 0.12f, 0.46f,
                    ProceduralAssetFactory.WeatheringStyle.HazardStripes, 0.36f, 4157, 1.50f),
                aoOverlay);

            Material ledMat = ProceduralAssetFactory.CreateSolidMaterial("IR_WT_Led", new Color(0.18f, 0.96f, 0.44f, 1f), 0.08f, 0.86f, new Color(0.18f, 0.96f, 0.44f, 1f));
            Material redTermMat = ProceduralAssetFactory.CreateSolidMaterial("IR_WT_RedTerm", new Color(0.86f, 0.18f, 0.15f, 1f), 0.40f, 0.62f, Color.black);
            Material blueTermMat = ProceduralAssetFactory.CreateSolidMaterial("IR_WT_BlueTerm", new Color(0.16f, 0.44f, 0.88f, 1f), 0.40f, 0.62f, Color.black);

            matMap["Mat_CastIron"] = matIron;
            matMap["Mat_WeatheredSteel"] = matSteel;
            matMap["Mat_TowerPaint"] = matTowerPaint;
            matMap["Mat_BladeWhite"] = matBlade;
            matMap["Mat_BladeAccent"] = matAccent;
            matMap["Mat_CopperCoil"] = matCopper;
            matMap["Mat_DarkPanel"] = matDark;
            matMap["Mat_HazardYellow"] = matHazard;
            matMap["Mat_StatusLed"] = ledMat;
            matMap["Mat_RedTerminal"] = redTermMat;
            matMap["Mat_BlueTerminal"] = blueTermMat;

            Dictionary<string, Renderer> parts = ObjMeshLoader.InstantiateParts(
                "IndustrialRaft.Assets.wind_turbine.obj",
                visualRoot,
                matMap,
                matIron,
                true);

            Vector3 hubCenter = new Vector3(0f, 2.28f, 0.24f);
            GameObject hubPivot = new GameObject("BladeHubPivot");
            hubPivot.transform.SetParent(visualRoot, false);
            hubPivot.transform.localPosition = hubCenter;
            hubPivot.transform.localRotation = Quaternion.identity;

            string[] rotorParts = new string[] { "WT_RotorHub", "WT_Blades", "WT_BladeTips", "WT_SpinnerCap" };
            for (int i = 0; i < rotorParts.Length; i++)
            {
                Renderer r;
                if (parts.TryGetValue(rotorParts[i], out r) && r != null)
                {
                    r.transform.SetParent(hubPivot.transform, false);
                    r.transform.localPosition = -hubCenter;
                }
            }

            Renderer ledRend = null;
            parts.TryGetValue("WT_StatusLed", out ledRend);

            wtNode.bladeHubTransform = hubPivot.transform;
            wtNode.indicatorRenderer = ledRend;
        }

        private static void DecorateSolarPanel(GameObject rootObj)
        {
            SolarPanelNode spNode = rootObj.GetComponent<SolarPanelNode>();
            if (spNode == null) return;

            Transform visualRoot = EnsureVisualRoot(rootObj);
            visualRoot.localPosition = Vector3.zero;
            visualRoot.localRotation = Quaternion.identity;

            Texture2D aoOverlay = ProceduralAssetFactory.LoadBakedAoDetailTexture(
                "IndustrialRaft.Assets.solar_panel_ao.png",
                "IR_SolarPanel_ContactAO_Overlay",
                0.72f);

            Dictionary<string, Material> matMap = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);
            Material matIron = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_SP_CastIron", new Color(0.20f, 0.22f, 0.25f, 1f), 0.72f, 0.48f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.40f, 4201, 1.15f),
                aoOverlay);
            Material matSteel = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_SP_GalvSteel", new Color(0.62f, 0.66f, 0.70f, 1f), 0.84f, 0.66f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.22f, 4211, 1.25f),
                aoOverlay);
            Material matPvCell = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateSolidMaterial(
                    "IR_SP_PvCell", new Color(0.06f, 0.14f, 0.30f, 1f), 0.42f, 0.88f, Color.black),
                aoOverlay);
            Material matBusbar = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateSolidMaterial(
                    "IR_SP_Busbar", new Color(0.84f, 0.88f, 0.92f, 1f), 0.90f, 0.82f, Color.black),
                aoOverlay);
            Material matDark = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_SP_DarkBox", new Color(0.13f, 0.15f, 0.18f, 1f), 0.34f, 0.46f,
                    ProceduralAssetFactory.WeatheringStyle.DarkConsole, 0.28f, 4219, 1.20f),
                aoOverlay);
            Material matCopper = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_SP_Copper", new Color(0.82f, 0.45f, 0.20f, 1f), 0.88f, 0.72f,
                    ProceduralAssetFactory.WeatheringStyle.OxidizedCopper, 0.16f, 4229, 1.35f),
                aoOverlay);
            Material matHazard = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_SP_Hazard", new Color(0.90f, 0.68f, 0.14f, 1f), 0.14f, 0.46f,
                    ProceduralAssetFactory.WeatheringStyle.HazardStripes, 0.34f, 4241, 1.50f),
                aoOverlay);

            Material ledMat = ProceduralAssetFactory.CreateSolidMaterial("IR_SP_Led", new Color(0.18f, 0.96f, 0.44f, 1f), 0.08f, 0.86f, new Color(0.18f, 0.96f, 0.44f, 1f));
            Material barOffMat = ProceduralAssetFactory.CreateSolidMaterial("IR_SP_BarOff", new Color(0.14f, 0.16f, 0.20f, 1f), 0.10f, 0.76f, Color.black);
            Material redTermMat = ProceduralAssetFactory.CreateSolidMaterial("IR_SP_RedTerm", new Color(0.86f, 0.18f, 0.15f, 1f), 0.40f, 0.62f, Color.black);
            Material blueTermMat = ProceduralAssetFactory.CreateSolidMaterial("IR_SP_BlueTerm", new Color(0.16f, 0.44f, 0.88f, 1f), 0.40f, 0.62f, Color.black);
            Material opticMat = ProceduralAssetFactory.CreateSolidMaterial("IR_SP_SunOptic", new Color(0.10f, 0.62f, 0.88f, 1f), 0.20f, 0.92f, new Color(0.06f, 0.34f, 0.52f, 1f));

            matMap["Mat_CastIron"] = matIron;
            matMap["Mat_CastIron_Dyn"] = matIron;
            matMap["Mat_WeatheredSteel"] = matSteel;
            matMap["Mat_WeatheredSteel_Dyn"] = matSteel;
            matMap["Mat_PvCell"] = matPvCell;
            matMap["Mat_SilverBusbar"] = matBusbar;
            matMap["Mat_DarkPanel"] = matDark;
            matMap["Mat_CopperCoil"] = matCopper;
            matMap["Mat_CopperCoil_Dyn"] = matCopper;
            matMap["Mat_HazardYellow"] = matHazard;
            matMap["Mat_StatusLed"] = ledMat;
            matMap["Mat_OutputBar"] = barOffMat;
            matMap["Mat_RedTerminal"] = redTermMat;
            matMap["Mat_BlueTerminal"] = blueTermMat;
            matMap["Mat_SunOptic"] = opticMat;

            Dictionary<string, Renderer> parts = ObjMeshLoader.InstantiateParts(
                "IndustrialRaft.Assets.solar_panel.obj",
                visualRoot,
                matMap,
                matIron,
                true);

            // 双轴追日层级：YawPivot (0, 1.50, 0) -> TiltPivot (0, 1.96, 0)
            Vector3 yawCenter = new Vector3(0f, 1.50f, 0f);
            GameObject yawPivot = new GameObject("SolarYawPivot");
            yawPivot.transform.SetParent(visualRoot, false);
            yawPivot.transform.localPosition = yawCenter;
            yawPivot.transform.localRotation = Quaternion.identity;

            string[] yawParts = new string[] { "SP_YawYoke", "SP_YawDriveHardware", "SP_YawCopperCoil" };
            for (int i = 0; i < yawParts.Length; i++)
            {
                Renderer r;
                if (parts.TryGetValue(yawParts[i], out r) && r != null)
                {
                    r.transform.SetParent(yawPivot.transform, false);
                    r.transform.localPosition = -yawCenter;
                }
            }

            Vector3 tiltCenterWorldLocal = new Vector3(0f, 1.96f, 0f);
            GameObject tiltPivot = new GameObject("SolarTiltPivot");
            tiltPivot.transform.SetParent(yawPivot.transform, false);
            tiltPivot.transform.localPosition = tiltCenterWorldLocal - yawCenter;
            tiltPivot.transform.localRotation = Quaternion.identity;

            string[] tiltParts = new string[] { "SP_WingTruss", "SP_WingFrame", "SP_WingPvCells", "SP_WingBusbars", "SP_WingSunSensor" };
            for (int i = 0; i < tiltParts.Length; i++)
            {
                Renderer r;
                if (parts.TryGetValue(tiltParts[i], out r) && r != null)
                {
                    r.transform.SetParent(tiltPivot.transform, false);
                    r.transform.localPosition = -tiltCenterWorldLocal;
                }
            }

            spNode.yawPivotTransform = yawPivot.transform;
            spNode.tiltPivotTransform = tiltPivot.transform;

            Renderer ledRend = null;
            parts.TryGetValue("SP_StatusLed", out ledRend);
            spNode.indicatorRenderer = ledRend;

            Renderer[] bars = new Renderer[5];
            for (int i = 0; i < 5; i++)
            {
                Renderer br;
                if (parts.TryGetValue("SP_OutBar_" + i, out br))
                {
                    bars[i] = br;
                }
            }
            spNode.outputBarRenderers = bars;
        }

        private static void DecorateBiofuelTurbine(GameObject rootObj)
        {
            BiofuelTurbineNode btNode = rootObj.GetComponent<BiofuelTurbineNode>();
            if (btNode == null) return;

            Transform visualRoot = EnsureVisualRoot(rootObj);
            visualRoot.localPosition = Vector3.zero;
            visualRoot.localRotation = Quaternion.identity;

            Texture2D aoOverlay = ProceduralAssetFactory.LoadBakedAoDetailTexture(
                "IndustrialRaft.Assets.biofuel_turbine_ao.png",
                "IR_BiofuelTurbine_ContactAO_Overlay",
                0.74f);

            Dictionary<string, Material> matMap = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);
            Material matIron = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_BT_CastIron", new Color(0.19f, 0.21f, 0.24f, 1f), 0.74f, 0.48f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.44f, 4301, 1.12f),
                aoOverlay);
            Material matSteel = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_BT_Steel", new Color(0.50f, 0.54f, 0.58f, 1f), 0.82f, 0.62f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.30f, 4313, 1.22f),
                aoOverlay);
            Material matHull = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_BT_Hull", new Color(0.24f, 0.36f, 0.28f, 1f), 0.22f, 0.52f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.32f, 4327, 1.18f),
                aoOverlay);
            Material matCopper = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_BT_Copper", new Color(0.84f, 0.46f, 0.18f, 1f), 0.88f, 0.72f,
                    ProceduralAssetFactory.WeatheringStyle.OxidizedCopper, 0.16f, 4337, 1.35f),
                aoOverlay);
            Material matBrass = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_BT_Brass", new Color(0.82f, 0.64f, 0.24f, 1f), 0.86f, 0.70f,
                    ProceduralAssetFactory.WeatheringStyle.OxidizedCopper, 0.16f, 4349, 1.35f),
                aoOverlay);
            Material matDark = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_BT_DarkPanel", new Color(0.12f, 0.14f, 0.17f, 1f), 0.34f, 0.46f,
                    ProceduralAssetFactory.WeatheringStyle.DarkConsole, 0.28f, 4357, 1.20f),
                aoOverlay);
            Material matHazard = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_BT_Hazard", new Color(0.90f, 0.68f, 0.14f, 1f), 0.12f, 0.46f,
                    ProceduralAssetFactory.WeatheringStyle.HazardStripes, 0.36f, 4363, 1.50f),
                aoOverlay);
            Material matRotor = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_BT_Rotor", new Color(0.76f, 0.80f, 0.84f, 1f), 0.90f, 0.78f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.12f, 4373, 1.40f),
                aoOverlay);
            Material matBioPipe = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_BT_BioPipe", new Color(0.72f, 0.56f, 0.16f, 1f), 0.55f, 0.58f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.22f, 4391, 1.25f),
                aoOverlay);
            Material matCeramic = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_BT_Ceramic", new Color(0.88f, 0.87f, 0.82f, 1f), 0.04f, 0.76f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredCeramic, 0.12f, 4397, 1.40f),
                aoOverlay);
            Material matRotorBrass = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_BT_RotorBrass", new Color(0.84f, 0.66f, 0.26f, 1f), 0.88f, 0.74f,
                    ProceduralAssetFactory.WeatheringStyle.OxidizedCopper, 0.14f, 4409, 1.38f),
                aoOverlay);

            Material ledMat = ProceduralAssetFactory.CreateSolidMaterial("IR_BT_Led", new Color(0.18f, 0.96f, 0.44f, 1f), 0.08f, 0.86f, new Color(0.18f, 0.96f, 0.44f, 1f));
            Material barOffMat = ProceduralAssetFactory.CreateSolidMaterial("IR_BT_BarOff", new Color(0.14f, 0.16f, 0.18f, 1f), 0.10f, 0.76f, Color.black);
            Material redTermMat = ProceduralAssetFactory.CreateSolidMaterial("IR_BT_RedTerm", new Color(0.86f, 0.18f, 0.15f, 1f), 0.40f, 0.62f, Color.black);
            Material blueTermMat = ProceduralAssetFactory.CreateSolidMaterial("IR_BT_BlueTerm", new Color(0.16f, 0.44f, 0.88f, 1f), 0.40f, 0.62f, Color.black);
            Material warnHotMat = ProceduralAssetFactory.CreateWarningDecalMaterial("IR_BT_WarnHot", 1);

            matMap["Mat_CastIron"] = matIron;
            matMap["Mat_WeatheredSteel"] = matSteel;
            matMap["Mat_TurbineHull"] = matHull;
            matMap["Mat_CopperCoil"] = matCopper;
            matMap["Mat_Brass"] = matBrass;
            matMap["Mat_DarkPanel"] = matDark;
            matMap["Mat_HazardYellow"] = matHazard;
            matMap["Mat_RotorSteel"] = matRotor;
            matMap["Mat_RotorBrass"] = matRotorBrass;
            matMap["Mat_BioPipe"] = matBioPipe;
            matMap["Mat_Ceramic"] = matCeramic;
            matMap["Mat_StatusLed"] = ledMat;
            matMap["Mat_FuelBar"] = barOffMat;
            matMap["Mat_RedTerminal"] = redTermMat;
            matMap["Mat_BlueTerminal"] = blueTermMat;
            matMap["Mat_WarningHot"] = warnHotMat;

            Dictionary<string, Renderer> parts = ObjMeshLoader.InstantiateParts(
                "IndustrialRaft.Assets.biofuel_turbine.obj",
                visualRoot,
                matMap,
                matIron,
                true);

            Vector3 rotorCenter = new Vector3(0f, 2.05f, 0.18f);
            GameObject rotorPivot = new GameObject("TurbineRotorPivot");
            rotorPivot.transform.SetParent(visualRoot, false);
            rotorPivot.transform.localPosition = rotorCenter;
            rotorPivot.transform.localRotation = Quaternion.identity;

            string[] rotorParts = new string[] { "BT_RotorBlades", "BT_RotorHub" };
            for (int i = 0; i < rotorParts.Length; i++)
            {
                Renderer r;
                if (parts.TryGetValue(rotorParts[i], out r) && r != null)
                {
                    r.transform.SetParent(rotorPivot.transform, false);
                    r.transform.localPosition = -rotorCenter;
                }
            }

            Renderer ledRend = null;
            parts.TryGetValue("BT_StatusLed", out ledRend);

            Renderer[] fuelBars = new Renderer[5];
            for (int i = 0; i < 5; i++)
            {
                Renderer br;
                if (parts.TryGetValue("BT_FuelBar_" + i, out br))
                {
                    fuelBars[i] = br;
                }
            }

            btNode.turbineRotorTransform = rotorPivot.transform;
            btNode.indicatorRenderer = ledRend;
            btNode.fuelBarRenderers = fuelBars;
        }
    }
}
