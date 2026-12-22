using System;
using System.Collections.Generic;
using IndustrialRaft.Machines;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Client.Decorators
{
    public sealed partial class ClientPrefabVisualDecorator
    {
        private static void DecoratePhasedArrayRadar(GameObject rootObj)
        {
            PhasedArrayRadarNode node = rootObj.GetComponent<PhasedArrayRadarNode>();
            if (node == null) return;

            Transform visualRoot = EnsureVisualRoot(rootObj);
            visualRoot.localPosition = Vector3.zero;
            visualRoot.localRotation = Quaternion.identity;

            Texture2D radarAoOverlay = ProceduralAssetFactory.LoadBakedAoDetailTexture(
                "IndustrialRaft.Assets.phased_array_radar_ao.png",
                "IR_Radar_ContactAO_Overlay",
                0.74f);

            Material matWhite = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Radar_WhiteHull", new Color(0.784f, 0.816f, 0.847f, 1f), 0.08f, 0.44f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredCeramic, 0.16f, 1201, 1.10f),
                radarAoOverlay);
            Material matWhiteWarm = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Radar_HatchWarm", new Color(0.831f, 0.824f, 0.792f, 1f), 0.06f, 0.42f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredCeramic, 0.16f, 1213, 1.10f),
                radarAoOverlay);
            Material matNavalBlue = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Radar_NavalBlue", new Color(0.118f, 0.247f, 0.400f, 1f), 0.16f, 0.52f,
                    ProceduralAssetFactory.WeatheringStyle.ChemicalTank, 0.24f, 1223, 1.15f),
                radarAoOverlay);
            Material matIron = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Radar_GunmetalIron", new Color(0.15f, 0.17f, 0.20f, 1f), 0.78f, 0.50f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.40f, 1237, 1.05f),
                radarAoOverlay);
            Material matSteel = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Radar_BareSteel", new Color(0.28f, 0.31f, 0.36f, 1f), 0.84f, 0.62f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.26f, 1249, 1.20f),
                radarAoOverlay);
            Material matRadome = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Radar_AesaRadome", new Color(0.545f, 0.576f, 0.604f, 1f), 0.06f, 0.54f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredCeramic, 0.14f, 1259, 1.30f),
                radarAoOverlay);
            Material matRadomeSeam = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Radar_AesaSeam", new Color(0.110f, 0.132f, 0.160f, 1f), 0.65f, 0.52f,
                    ProceduralAssetFactory.WeatheringStyle.DarkConsole, 0.20f, 1277, 1.30f),
                radarAoOverlay);
            Material matCopper = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Radar_Copper", new Color(0.82f, 0.44f, 0.20f, 1f), 0.90f, 0.70f,
                    ProceduralAssetFactory.WeatheringStyle.OxidizedCopper, 0.16f, 1289, 1.35f),
                radarAoOverlay);
            Material matWood = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Radar_Wood", new Color(0.46f, 0.31f, 0.19f, 1f), 0.02f, 0.16f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredWood, 0.88f, 1301, 1.20f),
                radarAoOverlay);
            Material matHazard = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Radar_Hazard", new Color(0.90f, 0.66f, 0.13f, 1f), 0.12f, 0.48f,
                    ProceduralAssetFactory.WeatheringStyle.HazardStripes, 0.28f, 1319, 1.35f),
                radarAoOverlay);
            Material matCoolantPipe = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Radar_CoolantPipe", new Color(0.10f, 0.46f, 0.72f, 1f), 0.18f, 0.56f,
                    ProceduralAssetFactory.WeatheringStyle.ChemicalTank, 0.22f, 1327, 1.30f),
                radarAoOverlay);
            Material matValveRed = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Radar_ValveRed", new Color(0.74f, 0.16f, 0.14f, 1f), 0.20f, 0.54f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.24f, 1361, 1.30f),
                radarAoOverlay);
            Material matDecalRF = ProceduralAssetFactory.CreateNavalStencilDecalMaterial("IR_Radar_DecalRF", 1);

            Material matArrayTrim = ProceduralAssetFactory.CreateSolidMaterial("IR_Radar_ArrayActiveTrim", new Color(0.14f, 0.88f, 0.96f, 1f), 0.10f, 0.88f, new Color(0.10f, 0.78f, 0.96f, 1f));
            Material matBeacon = ProceduralAssetFactory.CreateSolidMaterial("IR_Radar_StatusBeacon", new Color(0.16f, 0.94f, 0.76f, 1f), 0.08f, 0.90f, new Color(0.12f, 0.84f, 0.72f, 1f));
            Material matLocalLed = ProceduralAssetFactory.CreateSolidMaterial("IR_Radar_LocalLed", new Color(0.16f, 0.94f, 0.76f, 1f), 0.08f, 0.88f, new Color(0.12f, 0.84f, 0.72f, 1f));
            Material matRed = ProceduralAssetFactory.CreateSolidMaterial("IR_Radar_TermRed", new Color(0.86f, 0.18f, 0.16f, 1f), 0.35f, 0.56f, Color.black);
            Material matBlue = ProceduralAssetFactory.CreateSolidMaterial("IR_Radar_TermBlue", new Color(0.16f, 0.46f, 0.90f, 1f), 0.35f, 0.56f, Color.black);

            Dictionary<string, Material> matMap = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);
            matMap["Bake_WhiteHull"] = matWhite;
            matMap["Bake_HatchWarm"] = matWhiteWarm;
            matMap["Bake_NavalBlue"] = matNavalBlue;
            matMap["Bake_GunmetalIron"] = matIron;
            matMap["Bake_BareSteel"] = matSteel;
            matMap["Bake_AesaRadome"] = matRadome;
            matMap["Bake_AesaSeam"] = matRadomeSeam;
            matMap["Bake_Copper"] = matCopper;
            matMap["Bake_Wood"] = matWood;
            matMap["Bake_Hazard"] = matHazard;
            matMap["Bake_CoolantPipe"] = matCoolantPipe;
            matMap["Bake_ValveRed"] = matValveRed;
            matMap["Bake_DecalRF"] = matDecalRF;
            matMap["Mat_ArrayActiveTrim"] = matArrayTrim;
            matMap["Mat_RadarBeacon"] = matBeacon;
            matMap["Mat_RadarStatusLed"] = matLocalLed;
            matMap["Mat_RedTerminal"] = matRed;
            matMap["Mat_BlueTerminal"] = matBlue;

            Dictionary<string, Renderer> parts = ObjMeshLoader.InstantiateParts(
                "IndustrialRaft.Assets.phased_array_radar.obj",
                visualRoot,
                matMap,
                matIron,
                true);

            GameObject topScannerPivot = new GameObject("TopScannerPivot");
            topScannerPivot.transform.SetParent(visualRoot, false);
            topScannerPivot.transform.localPosition = new Vector3(0f, 6.26f, 0f);
            topScannerPivot.transform.localRotation = Quaternion.identity;

            Renderer beaconRend = null;
            Renderer localLedRend = null;
            Renderer arrayTrimRend = null;
            Vector3 scannerCompOffset = new Vector3(0f, -6.26f, 0f);

            foreach (KeyValuePair<string, Renderer> kv in parts)
            {
                string partName = kv.Key;
                Renderer rend = kv.Value;
                if (rend == null) continue;

                if (partName.StartsWith("TopScanner_", StringComparison.OrdinalIgnoreCase))
                {
                    rend.transform.SetParent(topScannerPivot.transform, false);
                    rend.transform.localPosition = scannerCompOffset;
                }
                else if (partName.Equals("Radar_StatusBeacon", StringComparison.OrdinalIgnoreCase))
                {
                    beaconRend = rend;
                }
                else if (partName.Equals("Radar_LocalStatusLed", StringComparison.OrdinalIgnoreCase))
                {
                    localLedRend = rend;
                }
                else if (partName.Equals("Radar_ArrayActiveTrim", StringComparison.OrdinalIgnoreCase))
                {
                    arrayTrimRend = rend;
                }
            }

            node.topScannerPivot = topScannerPivot.transform;
            node.indicatorRenderer = beaconRend;
            node.localLedRenderer = localLedRend;
            node.arrayTrimRenderer = arrayTrimRend;
        }

        private static void DecorateRadarTerminal(GameObject rootObj)
        {
            RadarTerminalNode node = rootObj.GetComponent<RadarTerminalNode>();
            if (node == null) return;

            Transform visualRoot = EnsureVisualRoot(rootObj);
            visualRoot.localPosition = Vector3.zero;
            visualRoot.localRotation = Quaternion.identity;

            Texture2D termAoOverlay = ProceduralAssetFactory.LoadBakedAoDetailTexture(
                "IndustrialRaft.Assets.radar_terminal_ao.png",
                "IR_Terminal_ContactAO_Overlay",
                0.70f);

            Material matConsoleWhite = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Terminal_ConsoleWhite", new Color(0.784f, 0.816f, 0.847f, 1f), 0.06f, 0.46f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredCeramic, 0.14f, 1409, 1.25f),
                termAoOverlay);
            Material matConsoleBlue = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Terminal_ConsoleBlue", new Color(0.118f, 0.247f, 0.400f, 1f), 0.16f, 0.54f,
                    ProceduralAssetFactory.WeatheringStyle.ChemicalTank, 0.20f, 1423, 1.30f),
                termAoOverlay);
            Material matConsoleIron = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Terminal_ConsoleGunmetal", new Color(0.14f, 0.16f, 0.19f, 1f), 0.78f, 0.54f,
                    ProceduralAssetFactory.WeatheringStyle.DarkConsole, 0.28f, 1433, 1.30f),
                termAoOverlay);
            Material matConsoleSteel = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Terminal_ConsoleSteel", new Color(0.38f, 0.41f, 0.46f, 1f), 0.88f, 0.68f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.18f, 1447, 1.40f),
                termAoOverlay);
            Material matConsoleRubber = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateSolidMaterial("IR_Terminal_ConsoleRubber", new Color(0.085f, 0.092f, 0.105f, 1f), 0.02f, 0.22f, Color.black),
                termAoOverlay);
            Material matConsoleHazard = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Terminal_ConsoleHazard", new Color(0.90f, 0.66f, 0.13f, 1f), 0.12f, 0.50f,
                    ProceduralAssetFactory.WeatheringStyle.HazardStripes, 0.24f, 1459, 1.45f),
                termAoOverlay);
            Material matConsoleCopper = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Terminal_Copper", new Color(0.82f, 0.44f, 0.20f, 1f), 0.90f, 0.70f,
                    ProceduralAssetFactory.WeatheringStyle.OxidizedCopper, 0.14f, 1471, 1.40f),
                termAoOverlay);

            Material matMainScreen = ProceduralAssetFactory.CreateSolidMaterial("IR_Terminal_MainScreen", Color.white, 0.04f, 0.88f, new Color(0.88f, 0.94f, 0.96f, 1f));
            Material matLeftScreen = ProceduralAssetFactory.CreateSolidMaterial("IR_Terminal_LeftScreen", Color.white, 0.04f, 0.86f, new Color(0.88f, 0.94f, 0.96f, 1f));
            Material matRightScreen = ProceduralAssetFactory.CreateSolidMaterial("IR_Terminal_RightScreen", Color.white, 0.04f, 0.86f, new Color(0.88f, 0.94f, 0.96f, 1f));
            Material matStatusLed = ProceduralAssetFactory.CreateSolidMaterial("IR_Terminal_StatusLed", new Color(0.14f, 0.96f, 0.80f, 1f), 0.08f, 0.90f, new Color(0.12f, 0.88f, 0.78f, 1f));
            Material matRackLed = ProceduralAssetFactory.CreateSolidMaterial("IR_Terminal_RackLed", new Color(0.14f, 0.88f, 0.96f, 1f), 0.08f, 0.86f, new Color(0.10f, 0.72f, 0.92f, 1f));
            Material matIvory = ProceduralAssetFactory.CreateSolidMaterial("IR_Terminal_Trackball", new Color(0.88f, 0.86f, 0.80f, 1f), 0.05f, 0.80f, Color.black);
            Material matBtnCyan = ProceduralAssetFactory.CreateSolidMaterial("IR_Terminal_BtnCyan", new Color(0.18f, 0.58f, 0.72f, 1f), 0.25f, 0.66f, new Color(0.08f, 0.36f, 0.48f, 1f));
            Material matBtnAmber = ProceduralAssetFactory.CreateSolidMaterial("IR_Terminal_BtnAmber", new Color(0.86f, 0.52f, 0.14f, 1f), 0.22f, 0.66f, new Color(0.42f, 0.24f, 0.06f, 1f));
            Material matBtnGreen = ProceduralAssetFactory.CreateSolidMaterial("IR_Terminal_BtnGreen", new Color(0.18f, 0.82f, 0.44f, 1f), 0.20f, 0.66f, new Color(0.12f, 0.64f, 0.32f, 1f));
            Material matBtnRed = ProceduralAssetFactory.CreateSolidMaterial("IR_Terminal_BtnRed", new Color(0.90f, 0.20f, 0.14f, 1f), 0.20f, 0.66f, new Color(0.42f, 0.08f, 0.06f, 1f));
            Material matArmCover = ProceduralAssetFactory.CreateSolidMaterial("IR_Terminal_ArmGuard", new Color(0.84f, 0.12f, 0.10f, 1f), 0.14f, 0.78f, Color.black);
            Material matCtrlDark = ProceduralAssetFactory.CreateSolidMaterial("IR_Terminal_CtrlDarkMetal", new Color(0.11f, 0.125f, 0.15f, 1f), 0.58f, 0.58f, Color.black);
            Material matCtrlSteel = ProceduralAssetFactory.CreateSolidMaterial("IR_Terminal_CtrlSteel", new Color(0.60f, 0.64f, 0.70f, 1f), 0.88f, 0.76f, Color.black);
            Material matRed = ProceduralAssetFactory.CreateSolidMaterial("IR_Terminal_TermRed", new Color(0.86f, 0.18f, 0.16f, 1f), 0.35f, 0.56f, Color.black);
            Material matBlue = ProceduralAssetFactory.CreateSolidMaterial("IR_Terminal_TermBlue", new Color(0.16f, 0.46f, 0.90f, 1f), 0.35f, 0.56f, Color.black);

            Dictionary<string, Material> matMap = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);
            matMap["Bake_ConsoleWhite"] = matConsoleWhite;
            matMap["Bake_ConsoleNavalBlue"] = matConsoleBlue;
            matMap["Bake_ConsoleGunmetal"] = matConsoleIron;
            matMap["Bake_ConsoleSteel"] = matConsoleSteel;
            matMap["Bake_ConsoleRubber"] = matConsoleRubber;
            matMap["Bake_ConsoleHazard"] = matConsoleHazard;
            matMap["Bake_Copper"] = matConsoleCopper;
            matMap["Mat_MainScopeScreen"] = matMainScreen;
            matMap["Mat_AuxScreenLeft"] = matLeftScreen;
            matMap["Mat_AuxScreenRight"] = matRightScreen;
            matMap["Mat_TerminalStatusLed"] = matStatusLed;
            matMap["Mat_TerminalRackLed"] = matRackLed;
            matMap["Mat_TrackballIvory"] = matIvory;
            matMap["Mat_CtrlBtnCyan"] = matBtnCyan;
            matMap["Mat_CtrlBtnAmber"] = matBtnAmber;
            matMap["Mat_CtrlBtnGreen"] = matBtnGreen;
            matMap["Mat_CtrlBtnRed"] = matBtnRed;
            matMap["Mat_ArmGuardRed"] = matArmCover;
            matMap["Mat_CtrlDarkMetal"] = matCtrlDark;
            matMap["Mat_CtrlSteel"] = matCtrlSteel;
            matMap["Mat_RedTerminal"] = matRed;
            matMap["Mat_BlueTerminal"] = matBlue;

            Dictionary<string, Renderer> parts = ObjMeshLoader.InstantiateParts(
                "IndustrialRaft.Assets.radar_terminal.obj",
                visualRoot,
                matMap,
                matConsoleIron,
                true);

            Renderer mainScrRend = null;
            Renderer leftScrRend = null;
            Renderer rightScrRend = null;
            Renderer statusLedRend = null;
            Renderer rackLedRend = null;

            foreach (KeyValuePair<string, Renderer> kv in parts)
            {
                string partName = kv.Key;
                Renderer rend = kv.Value;
                if (rend == null) continue;

                if (partName.Equals("Terminal_MainScreen", StringComparison.OrdinalIgnoreCase)) mainScrRend = rend;
                else if (partName.Equals("Terminal_LeftScreen", StringComparison.OrdinalIgnoreCase)) leftScrRend = rend;
                else if (partName.Equals("Terminal_RightScreen", StringComparison.OrdinalIgnoreCase)) rightScrRend = rend;
                else if (partName.Equals("Terminal_StatusLed", StringComparison.OrdinalIgnoreCase)) statusLedRend = rend;
                else if (partName.Equals("Terminal_RackLeds", StringComparison.OrdinalIgnoreCase)) rackLedRend = rend;
            }

            node.mainScreenRenderer = mainScrRend;
            node.leftScreenRenderer = leftScrRend;
            node.rightScreenRenderer = rightScrRend;
            node.statusLedRenderer = statusLedRend;
            node.rackLedsRenderer = rackLedRend;

            int interactLayer = LayerMask.NameToLayer("RaycastInteractable");

            List<RadarTerminalNode.ControlManifestEntry> manifest = RadarTerminalNode.ParseControlManifest();
            for (int i = 0; i < manifest.Count; i++)
            {
                RadarTerminalNode.ControlManifestEntry entry = manifest[i];

                GameObject pivotObj = new GameObject("CtrlPivot_" + entry.ControlId);
                pivotObj.transform.SetParent(visualRoot, false);
                pivotObj.transform.localPosition = entry.LocalPivot;
                pivotObj.transform.localRotation = Quaternion.identity;

                Renderer partRend;
                if (parts.TryGetValue(entry.PartName, out partRend) && partRend != null)
                {
                    partRend.transform.SetParent(pivotObj.transform, false);
                    partRend.transform.localPosition = -entry.LocalPivot;
                    partRend.transform.localRotation = Quaternion.identity;
                }

                Renderer bodyRend;
                if (parts.TryGetValue("CtrlBody_" + entry.PartName, out bodyRend) && bodyRend != null)
                {
                    bodyRend.transform.SetParent(pivotObj.transform, false);
                    bodyRend.transform.localPosition = -entry.LocalPivot;
                    bodyRend.transform.localRotation = Quaternion.identity;
                }

                if (entry.ControlId == "ArmToggleLever")
                {
                    continue;
                }

                GameObject ctrlHitObj = new GameObject("CtrlInteract_" + entry.ControlId);
                ctrlHitObj.transform.SetParent(rootObj.transform, false);
                Vector3 hitOffset = entry.LocalPivot.y < 1.20f
                    ? new Vector3(0f, 0.028f, 0.012f)
                    : (-entry.LocalAxis * 0.036f);
                if (entry.ControlId == "ArmGuard")
                {
                    hitOffset = new Vector3(0f, 0.052f, 0.048f);
                }
                ctrlHitObj.transform.localPosition = entry.LocalPivot + hitOffset;
                ctrlHitObj.transform.localRotation = Quaternion.identity;
                if (interactLayer >= 0) ctrlHitObj.layer = interactLayer;

                BoxCollider cBox = ctrlHitObj.AddComponent<BoxCollider>();
                cBox.isTrigger = true;
                cBox.center = Vector3.zero;
                cBox.size = entry.ColliderSize;

                RadarTerminalControlNode ctrlNode = ctrlHitObj.AddComponent<RadarTerminalControlNode>();
                ctrlNode.controlId = entry.ControlId;
                ctrlNode.ownerTerminal = node;

                RaycastInteractable ctrlRay = ctrlHitObj.AddComponent<RaycastInteractable>();
                ctrlRay.InitRaycastables();
            }

            GameObject ppiHitObj = new GameObject("CtrlInteract_PpiScreen");
            ppiHitObj.transform.SetParent(rootObj.transform, false);
            ppiHitObj.transform.localPosition = new Vector3(0f, 1.46f, 0.004f);
            ppiHitObj.transform.localRotation = Quaternion.Euler(-10f, 0f, 0f);
            if (interactLayer >= 0) ppiHitObj.layer = interactLayer;

            BoxCollider ppiBox = ppiHitObj.AddComponent<BoxCollider>();
            ppiBox.isTrigger = true;
            ppiBox.center = Vector3.zero;
            ppiBox.size = new Vector3(0.62f, 0.52f, 0.065f);

            RadarTerminalControlNode ppiNode = ppiHitObj.AddComponent<RadarTerminalControlNode>();
            ppiNode.controlId = "PpiScreen";
            ppiNode.ownerTerminal = node;

            RaycastInteractable ppiRay = ppiHitObj.AddComponent<RaycastInteractable>();
            ppiRay.InitRaycastables();

            GameObject leftScrHitObj = new GameObject("CtrlInteract_LeftScreen");
            leftScrHitObj.transform.SetParent(rootObj.transform, false);
            leftScrHitObj.transform.localPosition = new Vector3(0.670f, 1.46f, 0.080f);
            leftScrHitObj.transform.localRotation = Quaternion.Euler(-10f, -18f, 0f);
            if (interactLayer >= 0) leftScrHitObj.layer = interactLayer;

            BoxCollider leftScrBox = leftScrHitObj.AddComponent<BoxCollider>();
            leftScrBox.isTrigger = true;
            leftScrBox.center = Vector3.zero;
            leftScrBox.size = new Vector3(0.38f, 0.44f, 0.060f);

            RadarTerminalControlNode leftScrNode = leftScrHitObj.AddComponent<RadarTerminalControlNode>();
            leftScrNode.controlId = "LeftScreen";
            leftScrNode.ownerTerminal = node;

            RaycastInteractable leftScrRay = leftScrHitObj.AddComponent<RaycastInteractable>();
            leftScrRay.InitRaycastables();

            GameObject rightScrHitObj = new GameObject("CtrlInteract_RightScreen");
            rightScrHitObj.transform.SetParent(rootObj.transform, false);
            rightScrHitObj.transform.localPosition = new Vector3(-0.670f, 1.46f, 0.080f);
            rightScrHitObj.transform.localRotation = Quaternion.Euler(-10f, 18f, 0f);
            if (interactLayer >= 0) rightScrHitObj.layer = interactLayer;

            BoxCollider rightScrBox = rightScrHitObj.AddComponent<BoxCollider>();
            rightScrBox.isTrigger = true;
            rightScrBox.center = Vector3.zero;
            rightScrBox.size = new Vector3(0.38f, 0.44f, 0.060f);

            RadarTerminalControlNode rightScrNode = rightScrHitObj.AddComponent<RadarTerminalControlNode>();
            rightScrNode.controlId = "RightScreen";
            rightScrNode.ownerTerminal = node;

            RaycastInteractable rightScrRay = rightScrHitObj.AddComponent<RaycastInteractable>();
            rightScrRay.InitRaycastables();
        }
    }
}
