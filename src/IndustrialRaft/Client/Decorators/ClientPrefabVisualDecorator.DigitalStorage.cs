using System;
using System.Collections.Generic;
using IndustrialRaft.Client.Presenters;
using IndustrialRaft.Core;
using IndustrialRaft.Items;
using IndustrialRaft.Machines.DigitalStorage;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Client.Decorators
{
    public sealed partial class ClientPrefabVisualDecorator
    {
        private const string MeDriveObjRes = "IndustrialRaft.Assets.digital_storage_drive.obj";
        private const string MeDriveAoRes = "IndustrialRaft.Assets.digital_storage_drive_ao.png";
        private const string MeBusObjRes = "IndustrialRaft.Assets.digital_storage_bus.obj";
        private const string MeBusAoRes = "IndustrialRaft.Assets.digital_storage_bus_ao.png";
        private const string MeTerminalObjRes = "IndustrialRaft.Assets.digital_storage_terminal.obj";
        private const string MeTerminalAoRes = "IndustrialRaft.Assets.digital_storage_terminal_ao.png";
        private const string MeWirelessApObjRes = "IndustrialRaft.Assets.digital_storage_wireless_ap.obj";
        private const string MeWirelessApAoRes = "IndustrialRaft.Assets.digital_storage_wireless_ap_ao.png";
        private const string MeDataCableObjRes = "IndustrialRaft.Assets.digital_data_cable.obj";
        private const string MeDataCableAoRes = "IndustrialRaft.Assets.digital_data_cable_ao.png";
        private const string MeWirelessTermObjRes = "IndustrialRaft.Assets.wireless_storage_terminal.obj";
        private const string MeWirelessTermAoRes = "IndustrialRaft.Assets.wireless_storage_terminal_ao.png";
        private const string MeFiberToolObjRes = "IndustrialRaft.Assets.digital_fiber_connector.obj";
        private const string MeFiberToolAoRes = "IndustrialRaft.Assets.digital_fiber_connector_ao.png";

        // =========================================================================
        // 1. Digital Storage Drive (MEDRV): Pure 6-bay disk storage rack
        // =========================================================================
        private static void DecorateDigitalStorageDrive(GameObject prefabRoot)
        {
            Transform visualRoot = EnsureVisualRoot(prefabRoot);
            visualRoot.localPosition = Vector3.zero;
            visualRoot.localRotation = Quaternion.identity;

            if (AssetResourceLoader.Exists(MeDriveObjRes))
            {
                Texture2D ao = AssetResourceLoader.Exists(MeDriveAoRes)
                    ? ProceduralAssetFactory.LoadBakedAoDetailTexture(MeDriveAoRes, "IR_MEDRV_AO", 0.78f)
                    : null;

                Material matFrame = WrapOptionalAo(ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_MEDRV_Frame", new Color(0.15f, 0.19f, 0.23f, 1f), 0.72f, 0.48f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.26f, 4101, 1.20f), ao);
                Material matPanel = WrapOptionalAo(ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_MEDRV_Panel", new Color(0.22f, 0.27f, 0.33f, 1f), 0.56f, 0.52f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.20f, 4111, 1.15f), ao);
                Material matCage = WrapOptionalAo(ProceduralAssetFactory.CreateSolidMaterial(
                    "IR_MEDRV_Cage", new Color(0.06f, 0.08f, 0.11f, 1f), 0.35f, 0.38f, Color.black), ao);
                Material matTrim = WrapOptionalAo(ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_MEDRV_Trim", new Color(0.50f, 0.56f, 0.62f, 1f), 0.82f, 0.64f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.16f, 4127, 1.25f), ao);
                Material matPostRed = WrapOptionalAo(ProceduralAssetFactory.CreateSolidMaterial(
                    "IR_MEDRV_PostRed", new Color(0.86f, 0.18f, 0.16f, 1f), 0.18f, 0.48f, Color.black), ao);
                Material matPostBlue = WrapOptionalAo(ProceduralAssetFactory.CreateSolidMaterial(
                    "IR_MEDRV_PostBlue", new Color(0.16f, 0.44f, 0.88f, 1f), 0.18f, 0.48f, Color.black), ao);
                Material matBrass = WrapOptionalAo(ProceduralAssetFactory.CreateSolidMaterial(
                    "IR_MEDRV_Brass", new Color(0.86f, 0.66f, 0.24f, 1f), 0.88f, 0.70f, Color.black), ao);
                Material matCyan = ProceduralAssetFactory.CreateSolidMaterial(
                    "IR_MEDRV_CyanGlow", new Color(0.10f, 0.88f, 0.98f, 1f), 0.10f, 0.84f,
                    new Color(0.08f, 0.68f, 0.84f, 1f));

                Dictionary<string, Material> matMap = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);
                matMap["Mat_Frame"] = matFrame;
                matMap["Mat_Panel"] = matPanel;
                matMap["Mat_Cage"] = matCage;
                matMap["Mat_Trim"] = matTrim;
                matMap["Mat_PostRed"] = matPostRed;
                matMap["Mat_PostBlue"] = matPostBlue;
                matMap["Mat_Brass"] = matBrass;
                matMap["Mat_CyanGlow"] = matCyan;

                for (int i = 0; i < 6; i++)
                {
                    matMap["Mat_BayCart_" + i] = ProceduralAssetFactory.CreateSolidMaterial(
                        "IR_MEDRV_Cart_" + i, new Color(0.18f, 0.80f, 0.44f, 1f), 0.20f, 0.62f,
                        new Color(0.06f, 0.28f, 0.16f, 1f));
                    matMap["Mat_BayLed_" + i] = ProceduralAssetFactory.CreateSolidMaterial(
                        "IR_MEDRV_Led_" + i, new Color(0.08f, 0.10f, 0.12f, 1f), 0.05f, 0.80f, Color.black);
                }

                Dictionary<string, Renderer> parts = ObjMeshLoader.InstantiateParts(
                    MeDriveObjRes, visualRoot, matMap, matFrame, ao != null);

                for (int i = 0; i < 6; i++)
                {
                    Renderer cartRend;
                    if (parts.TryGetValue("BayCartridge_" + i, out cartRend) && cartRend != null)
                    {
                        cartRend.gameObject.SetActive(false);
                    }
                }

                Material matLcdInit = ProceduralAssetFactory.CreateSolidMaterial(
                    "IR_MEDRV_LcdInit", new Color(0.04f, 0.10f, 0.14f, 1f), 0.05f, 0.30f, Color.black);
                CreateLcdQuad(visualRoot, "DriveStatusLcd", new Vector3(0f, 1.56f, 0.422f), Quaternion.Euler(0f, 180f, 0f), new Vector3(0.76f, 0.38f, 1f), matLcdInit);

                if (RuntimeServices.HasClient && prefabRoot.GetComponent<DigitalStorageDrivePresenter>() == null)
                {
                    prefabRoot.AddComponent<DigitalStorageDrivePresenter>();
                }
                return;
            }

            DecorateDigitalStorageDriveFallback(prefabRoot, visualRoot);
        }

        private static void DecorateDigitalStorageDriveFallback(GameObject prefabRoot, Transform visualRoot)
        {
            Material matFrame = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_MEDRV_Frame", new Color(0.14f, 0.17f, 0.21f, 1f), 0.72f, 0.48f,
                ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.28f, 4101, 1.20f);
            Material matPanel = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_MEDRV_Panel", new Color(0.20f, 0.25f, 0.30f, 1f), 0.56f, 0.52f,
                ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.20f, 4111, 1.15f);
            Material matCage = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_MEDRV_Cage", new Color(0.06f, 0.08f, 0.10f, 1f), 0.35f, 0.35f, Color.black);
            Material matTrim = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_MEDRV_Trim", new Color(0.42f, 0.48f, 0.54f, 1f), 0.80f, 0.62f,
                ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.16f, 4127, 1.25f);
            Material matCyanStrip = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_MEDRV_CyanStrip", new Color(0.12f, 0.78f, 0.92f, 1f), 0.10f, 0.82f,
                new Color(0.08f, 0.58f, 0.72f, 1f));
            Material matLcdInit = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_MEDRV_LcdInit", new Color(0.04f, 0.10f, 0.14f, 1f), 0.05f, 0.30f, Color.black);
            Material matPostRed = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_MEDRV_PostRed", new Color(0.84f, 0.18f, 0.16f, 1f), 0.18f, 0.48f, Color.black);
            Material matPostBlue = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_MEDRV_PostBlue", new Color(0.16f, 0.44f, 0.84f, 1f), 0.18f, 0.48f, Color.black);
            Material matBrass = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_MEDRV_Brass", new Color(0.84f, 0.66f, 0.26f, 1f), 0.86f, 0.68f, Color.black);

            float[] footX = new float[] { -0.40f, 0.40f };
            float[] footZ = new float[] { -0.38f, 0.30f };
            for (int ix = 0; ix < 2; ix++)
            {
                for (int iz = 0; iz < 2; iz++)
                {
                    CreateVisualPart("Foot_" + ix + "_" + iz, PrimitiveType.Cube, visualRoot,
                        new Vector3(footX[ix], 0.07f, footZ[iz]),
                        new Vector3(0.16f, 0.14f, 0.16f), Quaternion.identity, matFrame);
                }
            }

            CreateVisualPart("Cabinet_Core", PrimitiveType.Cube, visualRoot,
                new Vector3(0f, 1.04f, -0.04f), new Vector3(1.04f, 1.80f, 0.86f), Quaternion.identity, matFrame);
            CreateVisualPart("Cap_Top", PrimitiveType.Cube, visualRoot,
                new Vector3(0f, 1.92f, -0.04f), new Vector3(1.10f, 0.08f, 0.90f), Quaternion.identity, matPanel);
            CreateVisualPart("Cap_Bottom", PrimitiveType.Cube, visualRoot,
                new Vector3(0f, 0.18f, -0.04f), new Vector3(1.08f, 0.08f, 0.88f), Quaternion.identity, matPanel);
            CreateVisualPart("Front_LowerGlow", PrimitiveType.Cube, visualRoot,
                new Vector3(0f, 0.42f, 0.413f), new Vector3(0.68f, 0.035f, 0.015f), Quaternion.identity, matCyanStrip);
            CreateVisualPart("BayCage_Backing", PrimitiveType.Cube, visualRoot,
                new Vector3(0f, 0.88f, 0.388f), new Vector3(0.88f, 0.78f, 0.03f), Quaternion.identity, matCage);

            float[] bayColX = new float[] { -0.22f, 0.22f };
            float[] bayRowY = new float[] { 1.12f, 0.88f, 0.64f };
            for (int i = 0; i < 6; i++)
            {
                float bx = bayColX[i % 2];
                float by = bayRowY[i / 2];
                CreateVisualPart("BaySlot_" + i, PrimitiveType.Cube, visualRoot,
                    new Vector3(bx, by, 0.394f), new Vector3(0.36f, 0.18f, 0.02f), Quaternion.identity, matFrame);
                Material cartMat = ProceduralAssetFactory.CreateSolidMaterial(
                    "IR_MEDRV_Cart_" + i, new Color(0.18f, 0.80f, 0.44f, 1f), 0.18f, 0.62f,
                    new Color(0.06f, 0.28f, 0.16f, 1f));
                GameObject cart = CreateVisualPart("BayCartridge_" + i, PrimitiveType.Cube, visualRoot,
                    new Vector3(bx - 0.024f, by, 0.410f), new Vector3(0.27f, 0.125f, 0.032f), Quaternion.identity, cartMat);
                cart.SetActive(false);
                Material ledMat = ProceduralAssetFactory.CreateSolidMaterial(
                    "IR_MEDRV_Led_" + i, new Color(0.08f, 0.10f, 0.12f, 1f), 0.05f, 0.80f, Color.black);
                CreateVisualPart("BayLed_" + i, PrimitiveType.Cube, visualRoot,
                    new Vector3(bx + 0.145f, by, 0.414f), new Vector3(0.038f, 0.095f, 0.02f), Quaternion.identity, ledMat);
            }

            CreateVisualPart("Lcd_Bezel", PrimitiveType.Cube, visualRoot,
                new Vector3(0f, 1.56f, 0.398f), new Vector3(0.86f, 0.46f, 0.04f), Quaternion.identity, matPanel);
            CreateLcdQuad(visualRoot, "DriveStatusLcd", new Vector3(0f, 1.56f, 0.422f), Quaternion.Euler(0f, 180f, 0f), new Vector3(0.76f, 0.38f, 1f), matLcdInit);
            CreatePowerPostProp(visualRoot, "PowerPost_Red", new Vector3(-0.26f, 1.96f, -0.28f), matPostRed, matBrass);
            CreatePowerPostProp(visualRoot, "PowerPost_Blue", new Vector3(0.26f, 1.96f, -0.28f), matPostBlue, matBrass);
            if (RuntimeServices.HasClient && prefabRoot.GetComponent<DigitalStorageDrivePresenter>() == null)
            {
                prefabRoot.AddComponent<DigitalStorageDrivePresenter>();
            }
        }

        // =========================================================================
        // 2. Digital Storage Bus (MEBUS): Pure flat-topped 4-side hopper IO hub
        // =========================================================================
        private static void DecorateDigitalStorageBus(GameObject prefabRoot)
        {
            Transform visualRoot = EnsureVisualRoot(prefabRoot);
            visualRoot.localPosition = Vector3.zero;
            visualRoot.localRotation = Quaternion.identity;

            if (AssetResourceLoader.Exists(MeBusObjRes))
            {
                Texture2D ao = AssetResourceLoader.Exists(MeBusAoRes)
                    ? ProceduralAssetFactory.LoadBakedAoDetailTexture(MeBusAoRes, "IR_MEBUS_AO", 0.78f)
                    : null;

                Material matFrame = WrapOptionalAo(ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_MEBUS_Frame", new Color(0.15f, 0.19f, 0.24f, 1f), 0.72f, 0.48f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.26f, 4201, 1.20f), ao);
                Material matPanel = WrapOptionalAo(ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_MEBUS_Panel", new Color(0.22f, 0.28f, 0.34f, 1f), 0.55f, 0.50f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.20f, 4209, 1.18f), ao);
                Material matCage = WrapOptionalAo(ProceduralAssetFactory.CreateSolidMaterial(
                    "IR_MEBUS_Cage", new Color(0.06f, 0.08f, 0.11f, 1f), 0.35f, 0.40f, Color.black), ao);
                Material matTrim = WrapOptionalAo(ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_MEBUS_Trim", new Color(0.50f, 0.56f, 0.64f, 1f), 0.82f, 0.64f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.16f, 4217, 1.22f), ao);
                Material matPostRed = WrapOptionalAo(ProceduralAssetFactory.CreateSolidMaterial(
                    "IR_MEBUS_PostRed", new Color(0.86f, 0.18f, 0.16f, 1f), 0.18f, 0.48f, Color.black), ao);
                Material matPostBlue = WrapOptionalAo(ProceduralAssetFactory.CreateSolidMaterial(
                    "IR_MEBUS_PostBlue", new Color(0.16f, 0.44f, 0.88f, 1f), 0.18f, 0.48f, Color.black), ao);
                Material matBrass = WrapOptionalAo(ProceduralAssetFactory.CreateSolidMaterial(
                    "IR_MEBUS_Brass", new Color(0.86f, 0.66f, 0.24f, 1f), 0.88f, 0.70f, Color.black), ao);
                Material matCoreGlow = ProceduralAssetFactory.CreateSolidMaterial(
                    "IR_MEBUS_CoreGlow", new Color(0.10f, 0.88f, 0.98f, 1f), 0.08f, 0.86f,
                    new Color(0.08f, 0.78f, 0.92f, 1f) * 1.25f);
                Material matBeaconLed = ProceduralAssetFactory.CreateSolidMaterial(
                    "IR_MEBUS_Beacon", new Color(0.12f, 0.90f, 1.00f, 1f), 0.08f, 0.90f,
                    new Color(0.10f, 0.84f, 0.96f, 1f) * 1.5f);

                Dictionary<string, Material> matMap = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);
                matMap["Mat_Frame"] = matFrame;
                matMap["Mat_Panel"] = matPanel;
                matMap["Mat_Cage"] = matCage;
                matMap["Mat_Trim"] = matTrim;
                matMap["Mat_PostRed"] = matPostRed;
                matMap["Mat_PostBlue"] = matPostBlue;
                matMap["Mat_Brass"] = matBrass;
                matMap["Mat_CoreGlow"] = matCoreGlow;
                matMap["Mat_BeaconLed"] = matBeaconLed;

                ObjMeshLoader.InstantiateParts(MeBusObjRes, visualRoot, matMap, matFrame, ao != null);

                if (RuntimeServices.HasClient && prefabRoot.GetComponent<DigitalStorageBusPresenter>() == null)
                {
                    prefabRoot.AddComponent<DigitalStorageBusPresenter>();
                }
                return;
            }

            DecorateDigitalStorageBusFallback(prefabRoot, visualRoot);
        }

        private static void DecorateDigitalStorageBusFallback(GameObject prefabRoot, Transform visualRoot)
        {
            Material matFrame = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_MEBUS_Frame", new Color(0.14f, 0.18f, 0.22f, 1f), 0.72f, 0.48f,
                ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.26f, 4201, 1.20f);
            Material matTrim = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_MEBUS_Trim", new Color(0.42f, 0.48f, 0.56f, 1f), 0.80f, 0.62f,
                ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.16f, 4217, 1.22f);
            Material matCoreGlow = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_MEBUS_CoreGlow", new Color(0.14f, 0.86f, 0.96f, 1f), 0.08f, 0.86f,
                new Color(0.12f, 0.78f, 0.92f, 1f) * 1.25f);
            Material matBeaconLed = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_MEBUS_Beacon", new Color(0.14f, 0.86f, 0.96f, 1f), 0.08f, 0.90f,
                new Color(0.12f, 0.84f, 0.96f, 1f) * 1.5f);

            CreateVisualPart("Bus_Body", PrimitiveType.Cube, visualRoot,
                new Vector3(0f, 0.61f, 0f), new Vector3(0.86f, 0.78f, 0.86f), Quaternion.identity, matFrame);
            GameObject coreGlowRoot = new GameObject("BusCoreGlow");
            coreGlowRoot.transform.SetParent(visualRoot, false);
            CreateVisualPart("CoreRing_Upper", PrimitiveType.Cube, coreGlowRoot.transform,
                new Vector3(0f, 0.88f, 0f), new Vector3(0.90f, 0.05f, 0.90f), Quaternion.identity, matCoreGlow);
            CreateVisualPart("BusStatusLed", PrimitiveType.Cylinder, visualRoot,
                new Vector3(0f, 1.16f, 0f), new Vector3(0.11f, 0.025f, 0.11f), Quaternion.identity, matBeaconLed);
            if (RuntimeServices.HasClient && prefabRoot.GetComponent<DigitalStorageBusPresenter>() == null)
            {
                prefabRoot.AddComponent<DigitalStorageBusPresenter>();
            }
        }

        // =========================================================================
        // 3. Digital Storage Terminal (METRM): Pure angled operator console
        // =========================================================================
        private static void DecorateDigitalStorageTerminal(GameObject prefabRoot)
        {
            Transform visualRoot = EnsureVisualRoot(prefabRoot);
            visualRoot.localPosition = Vector3.zero;
            visualRoot.localRotation = Quaternion.identity;

            if (AssetResourceLoader.Exists(MeTerminalObjRes))
            {
                Texture2D ao = AssetResourceLoader.Exists(MeTerminalAoRes)
                    ? ProceduralAssetFactory.LoadBakedAoDetailTexture(MeTerminalAoRes, "IR_METRM_AO", 0.78f)
                    : null;

                Material matFrame = WrapOptionalAo(ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_METRM_Frame", new Color(0.15f, 0.19f, 0.24f, 1f), 0.72f, 0.48f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.24f, 4301, 1.18f), ao);
                Material matPanel = WrapOptionalAo(ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_METRM_Panel", new Color(0.23f, 0.29f, 0.36f, 1f), 0.52f, 0.52f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.16f, 4313, 1.15f), ao);
                Material matTrim = WrapOptionalAo(ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_METRM_Trim", new Color(0.52f, 0.58f, 0.65f, 1f), 0.82f, 0.64f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.14f, 4327, 1.22f), ao);
                Material matCage = WrapOptionalAo(ProceduralAssetFactory.CreateSolidMaterial(
                    "IR_METRM_Cage", new Color(0.06f, 0.08f, 0.11f, 1f), 0.35f, 0.40f, Color.black), ao);
                Material matPostRed = WrapOptionalAo(ProceduralAssetFactory.CreateSolidMaterial(
                    "IR_METRM_PostRed", new Color(0.86f, 0.18f, 0.16f, 1f), 0.18f, 0.48f, Color.black), ao);
                Material matPostBlue = WrapOptionalAo(ProceduralAssetFactory.CreateSolidMaterial(
                    "IR_METRM_PostBlue", new Color(0.16f, 0.44f, 0.88f, 1f), 0.18f, 0.48f, Color.black), ao);
                Material matBrass = WrapOptionalAo(ProceduralAssetFactory.CreateSolidMaterial(
                    "IR_METRM_Brass", new Color(0.86f, 0.66f, 0.24f, 1f), 0.88f, 0.70f, Color.black), ao);
                Material matLed = ProceduralAssetFactory.CreateSolidMaterial(
                    "IR_METRM_Led", new Color(0.10f, 0.90f, 1.00f, 1f), 0.08f, 0.85f,
                    new Color(0.08f, 0.76f, 0.92f, 1f));

                Dictionary<string, Material> matMap = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);
                matMap["Mat_Frame"] = matFrame;
                matMap["Mat_Panel"] = matPanel;
                matMap["Mat_Trim"] = matTrim;
                matMap["Mat_Cage"] = matCage;
                matMap["Mat_PostRed"] = matPostRed;
                matMap["Mat_PostBlue"] = matPostBlue;
                matMap["Mat_Brass"] = matBrass;
                matMap["Mat_TerminalLed"] = matLed;

                ObjMeshLoader.InstantiateParts(MeTerminalObjRes, visualRoot, matMap, matFrame, ao != null);

                // Mount exact un-mirrored runtime LCD quad inside the -16 deg tilted bezel
                GameObject screenPivot = new GameObject("ScreenPivot");
                screenPivot.transform.SetParent(visualRoot, false);
                screenPivot.transform.localPosition = new Vector3(0f, 1.32f, 0.04f);
                screenPivot.transform.localRotation = Quaternion.Euler(-16f, 0f, 0f);

                Material matLcdInit = ProceduralAssetFactory.CreateSolidMaterial(
                    "IR_METRM_LcdInit", new Color(0.04f, 0.10f, 0.14f, 1f), 0.05f, 0.30f, Color.black);
                CreateLcdQuad(screenPivot.transform, "TerminalStatusLcd", new Vector3(0f, 0f, 0.052f), Quaternion.Euler(0f, 180f, 0f), new Vector3(0.84f, 0.42f, 1f), matLcdInit);

                if (RuntimeServices.HasClient && prefabRoot.GetComponent<DigitalStorageTerminalPresenter>() == null)
                {
                    prefabRoot.AddComponent<DigitalStorageTerminalPresenter>();
                }
                return;
            }

            DecorateDigitalStorageTerminalFallback(prefabRoot, visualRoot);
        }

        private static void DecorateDigitalStorageTerminalFallback(GameObject prefabRoot, Transform visualRoot)
        {
            Material matFrame = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_METRM_Frame", new Color(0.15f, 0.18f, 0.22f, 1f), 0.70f, 0.50f,
                ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.24f, 4301, 1.18f);
            Material matTrim = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_METRM_Trim", new Color(0.46f, 0.52f, 0.58f, 1f), 0.80f, 0.64f,
                ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.14f, 4327, 1.22f);
            Material matLcdInit = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_METRM_LcdInit", new Color(0.04f, 0.10f, 0.14f, 1f), 0.05f, 0.30f, Color.black);
            Material matLed = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_METRM_Led", new Color(0.14f, 0.86f, 0.96f, 1f), 0.08f, 0.85f,
                new Color(0.10f, 0.74f, 0.88f, 1f));

            CreateVisualPart("Console_Base", PrimitiveType.Cube, visualRoot,
                new Vector3(0f, 0.50f, -0.08f), new Vector3(0.86f, 0.72f, 0.56f), Quaternion.identity, matFrame);
            GameObject screenPivot = new GameObject("ScreenPivot");
            screenPivot.transform.SetParent(visualRoot, false);
            screenPivot.transform.localPosition = new Vector3(0f, 1.32f, 0.04f);
            screenPivot.transform.localRotation = Quaternion.Euler(-16f, 0f, 0f);
            CreateVisualPart("Monitor_Frame", PrimitiveType.Cube, screenPivot.transform,
                Vector3.zero, new Vector3(0.94f, 0.54f, 0.10f), Quaternion.identity, matTrim);
            CreateLcdQuad(screenPivot.transform, "TerminalStatusLcd", new Vector3(0f, 0f, 0.055f), Quaternion.Euler(0f, 180f, 0f), new Vector3(0.84f, 0.42f, 1f), matLcdInit);
            CreateVisualPart("TerminalStatusLed", PrimitiveType.Cube, screenPivot.transform,
                new Vector3(0.36f, 0.23f, 0.056f), new Vector3(0.08f, 0.03f, 0.02f), Quaternion.identity, matLed);

            if (RuntimeServices.HasClient && prefabRoot.GetComponent<DigitalStorageTerminalPresenter>() == null)
            {
                prefabRoot.AddComponent<DigitalStorageTerminalPresenter>();
            }
        }

        // =========================================================================
        // 4. Wireless Access Point (MEWAP): Transceiver tower + dish + pulsing beacon
        // =========================================================================
        private static void DecorateDigitalStorageWirelessAp(GameObject prefabRoot)
        {
            Transform visualRoot = EnsureVisualRoot(prefabRoot);
            visualRoot.localPosition = Vector3.zero;
            visualRoot.localRotation = Quaternion.identity;

            if (AssetResourceLoader.Exists(MeWirelessApObjRes))
            {
                Texture2D ao = AssetResourceLoader.Exists(MeWirelessApAoRes)
                    ? ProceduralAssetFactory.LoadBakedAoDetailTexture(MeWirelessApAoRes, "IR_MEWAP_AO", 0.78f)
                    : null;

                Material matFrame = WrapOptionalAo(ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_MEWAP_Frame", new Color(0.15f, 0.19f, 0.24f, 1f), 0.72f, 0.48f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.25f, 4401, 1.20f), ao);
                Material matPanel = WrapOptionalAo(ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_MEWAP_Panel", new Color(0.24f, 0.30f, 0.36f, 1f), 0.55f, 0.50f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.18f, 4409, 1.18f), ao);
                Material matTrim = WrapOptionalAo(ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_MEWAP_Trim", new Color(0.56f, 0.62f, 0.68f, 1f), 0.84f, 0.66f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.16f, 4417, 1.22f), ao);
                Material matPostRed = WrapOptionalAo(ProceduralAssetFactory.CreateSolidMaterial(
                    "IR_MEWAP_PostRed", new Color(0.86f, 0.18f, 0.16f, 1f), 0.18f, 0.48f, Color.black), ao);
                Material matPostBlue = WrapOptionalAo(ProceduralAssetFactory.CreateSolidMaterial(
                    "IR_MEWAP_PostBlue", new Color(0.16f, 0.44f, 0.88f, 1f), 0.18f, 0.48f, Color.black), ao);
                Material matBrass = WrapOptionalAo(ProceduralAssetFactory.CreateSolidMaterial(
                    "IR_MEWAP_Brass", new Color(0.86f, 0.66f, 0.24f, 1f), 0.88f, 0.70f, Color.black), ao);
                Material matCoreGlow = ProceduralAssetFactory.CreateSolidMaterial(
                    "IR_MEWAP_CoreGlow", new Color(0.10f, 0.88f, 0.98f, 1f), 0.08f, 0.86f,
                    new Color(0.08f, 0.78f, 0.92f, 1f) * 1.25f);
                Material matBeaconLed = ProceduralAssetFactory.CreateSolidMaterial(
                    "IR_MEWAP_Beacon", new Color(0.14f, 0.94f, 1.00f, 1f), 0.06f, 0.90f,
                    new Color(0.14f, 0.88f, 0.98f, 1f) * 1.6f);

                Dictionary<string, Material> matMap = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);
                matMap["Mat_Frame"] = matFrame;
                matMap["Mat_Panel"] = matPanel;
                matMap["Mat_Trim"] = matTrim;
                matMap["Mat_PostRed"] = matPostRed;
                matMap["Mat_PostBlue"] = matPostBlue;
                matMap["Mat_Brass"] = matBrass;
                matMap["Mat_CoreGlow"] = matCoreGlow;
                matMap["Mat_BeaconLed"] = matBeaconLed;

                ObjMeshLoader.InstantiateParts(MeWirelessApObjRes, visualRoot, matMap, matFrame, ao != null);

                if (RuntimeServices.HasClient && prefabRoot.GetComponent<DigitalStorageWirelessApPresenter>() == null)
                {
                    prefabRoot.AddComponent<DigitalStorageWirelessApPresenter>();
                }
                return;
            }

            DecorateDigitalStorageWirelessApFallback(prefabRoot, visualRoot);
        }

        private static void DecorateDigitalStorageWirelessApFallback(GameObject prefabRoot, Transform visualRoot)
        {
            Material matFrame = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_MEWAP_Frame", new Color(0.14f, 0.18f, 0.22f, 1f), 0.72f, 0.48f,
                ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.25f, 4401, 1.20f);
            Material matCoreGlow = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_MEWAP_CoreGlow", new Color(0.14f, 0.88f, 0.98f, 1f), 0.08f, 0.86f,
                new Color(0.12f, 0.78f, 0.92f, 1f) * 1.25f);
            Material matBeaconLed = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_MEWAP_Beacon", new Color(0.14f, 0.88f, 0.98f, 1f), 0.08f, 0.90f,
                new Color(0.12f, 0.84f, 0.96f, 1f) * 1.6f);

            CreateVisualPart("Ap_Housing", PrimitiveType.Cube, visualRoot,
                new Vector3(0f, 0.56f, 0f), new Vector3(0.66f, 0.64f, 0.66f), Quaternion.identity, matFrame);
            GameObject glowRoot = new GameObject("WirelessApCoreGlow");
            glowRoot.transform.SetParent(visualRoot, false);
            CreateVisualPart("GlowRing_1", PrimitiveType.Cylinder, glowRoot.transform,
                new Vector3(0f, 0.42f, 0f), new Vector3(0.72f, 0.028f, 0.72f), Quaternion.identity, matCoreGlow);
            CreateVisualPart("WirelessApBeaconLed", PrimitiveType.Sphere, visualRoot,
                new Vector3(0f, 2.04f, 0f), new Vector3(0.14f, 0.14f, 0.14f), Quaternion.identity, matBeaconLed);

            if (RuntimeServices.HasClient && prefabRoot.GetComponent<DigitalStorageWirelessApPresenter>() == null)
            {
                prefabRoot.AddComponent<DigitalStorageWirelessApPresenter>();
            }
        }

        // =========================================================================
        // 5. ME Data Cable (MECBL): Low-profile dark-slate conduit + cyan optical LED
        // =========================================================================
        private static void DecorateDigitalDataCable(GameObject prefabRoot)
        {
            DigitalDataCableNode cableNode = prefabRoot.GetComponent<DigitalDataCableNode>();
            Transform frame = (cableNode != null && cableNode.surfaceFrame != null)
                ? cableNode.surfaceFrame
                : prefabRoot.transform;

            if (AssetResourceLoader.Exists(MeDataCableObjRes))
            {
                Texture2D ao = AssetResourceLoader.Exists(MeDataCableAoRes)
                    ? ProceduralAssetFactory.LoadBakedAoDetailTexture(MeDataCableAoRes, "IR_MECBL_AO", 0.75f)
                    : null;

                Material matBox = WrapOptionalAo(ProceduralAssetFactory.CreateSolidMaterial(
                    "IR_MECBL_Box", new Color(0.14f, 0.18f, 0.23f, 1f), 0.65f, 0.50f, Color.black), ao);
                Material matTrim = WrapOptionalAo(ProceduralAssetFactory.CreateSolidMaterial(
                    "IR_MECBL_Trim", new Color(0.48f, 0.56f, 0.64f, 1f), 0.80f, 0.62f, Color.black), ao);
                Material matLed = ProceduralAssetFactory.CreateSolidMaterial(
                    "IR_MECBL_Led", new Color(0.10f, 0.90f, 1.00f, 1f), 0.10f, 0.80f, Color.black);

                Dictionary<string, Material> matMap = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);
                matMap["Mat_CableBox"] = matBox;
                matMap["Mat_CableTrim"] = matTrim;
                matMap["Mat_CableLed"] = matLed;

                Dictionary<string, Renderer> parts = ObjMeshLoader.InstantiateParts(
                    MeDataCableObjRes, frame, matMap, matBox, ao != null);

                GameObject junctionRoot = new GameObject("JunctionBoxRoot");
                junctionRoot.transform.SetParent(frame, false);
                junctionRoot.transform.localPosition = Vector3.zero;

                Renderer rBase;
                if (parts.TryGetValue("JunctionBoxBase", out rBase) && rBase != null) rBase.transform.SetParent(junctionRoot.transform, true);
                Renderer rRim;
                if (parts.TryGetValue("JunctionBoxRim", out rRim) && rRim != null) rRim.transform.SetParent(junctionRoot.transform, true);
                Renderer rLed;
                if (parts.TryGetValue("StatusLed", out rLed) && rLed != null) rLed.transform.SetParent(junctionRoot.transform, true);

                GameObject elbowObj = null;
                Renderer rElbow;
                if (parts.TryGetValue("ElbowJoint", out rElbow) && rElbow != null)
                {
                    elbowObj = rElbow.gameObject;
                    elbowObj.SetActive(false);
                }

                if (cableNode != null)
                {
                    cableNode.junctionBoxRoot = junctionRoot;
                    cableNode.elbowJoint = elbowObj;
                    cableNode.indicatorRenderer = rLed;
                }
                return;
            }

            Material fBox = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_MECBL_Box", new Color(0.12f, 0.16f, 0.21f, 1f), 0.36f, 0.48f, Color.black);
            Material fLed = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_MECBL_Led", new Color(0.14f, 0.30f, 0.36f, 1f), 0.10f, 0.72f, Color.black);

            GameObject fJunc = new GameObject("JunctionBoxRoot");
            fJunc.transform.SetParent(frame, false);
            CreateVisualPart("JunctionBase", PrimitiveType.Cube, fJunc.transform,
                new Vector3(0f, 0.018f, 0f), new Vector3(0.14f, 0.036f, 0.14f), Quaternion.identity, fBox);
            GameObject fLedObj = CreateVisualPart("StatusLed", PrimitiveType.Cube, fJunc.transform,
                new Vector3(0f, 0.041f, 0f), new Vector3(0.055f, 0.006f, 0.055f), Quaternion.identity, fLed);
            GameObject fElbow = CreateVisualPart("ElbowJoint", PrimitiveType.Sphere, frame,
                new Vector3(0f, DigitalDataCableNode.CableCenterHeight, 0f),
                new Vector3(0.042f, 0.038f, 0.042f), Quaternion.identity, fBox);
            fElbow.SetActive(false);
            if (cableNode != null)
            {
                cableNode.junctionBoxRoot = fJunc;
                cableNode.elbowJoint = fElbow;
                cableNode.indicatorRenderer = fLedObj.GetComponent<Renderer>();
            }
        }

        // =========================================================================
        // 6. Handheld tools: Wireless Terminal + ME Fiber Connector
        // =========================================================================
        internal static GameObject CreateWirelessTerminalVisualModel(
            Transform parent,
            Vector3 localPos,
            Quaternion localRot,
            int layer,
            out Renderer screenRenderer,
            out Renderer ledRenderer)
        {
            screenRenderer = null;
            ledRenderer = null;

            GameObject visualRoot = new GameObject("IR_WirelessTerminalVisual");
            visualRoot.transform.SetParent(parent, false);
            visualRoot.transform.localPosition = localPos;
            visualRoot.transform.localRotation = localRot;
            visualRoot.transform.localScale = Vector3.one;

            GameObject holder = new GameObject("WirelessTerminalModel");
            holder.transform.SetParent(visualRoot.transform, false);
            holder.transform.localPosition = new Vector3(0f, 0.04f, 0.02f);
            holder.transform.localRotation = Quaternion.Euler(14f, 174f, -4f);
            holder.transform.localScale = Vector3.one;

            Material matCasing = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_WTerm_Casing", new Color(0.14f, 0.18f, 0.22f, 1f), 0.36f, 0.48f, Color.black);
            Material matBumper = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_WTerm_Bumper", new Color(0.09f, 0.11f, 0.14f, 1f), 0.10f, 0.30f, Color.black);
            Material matTrim = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_WTerm_Trim", new Color(0.50f, 0.56f, 0.64f, 1f), 0.80f, 0.62f, Color.black);
            Material matScreen = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_WTerm_Screen", new Color(0.08f, 0.76f, 0.94f, 1f), 0.08f, 0.82f,
                new Color(0.08f, 0.62f, 0.78f, 1f));
            Material matLed = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_WTerm_Led", new Color(0.18f, 0.96f, 0.60f, 1f), 0.08f, 0.86f,
                new Color(0.14f, 0.84f, 0.52f, 1f));

            if (AssetResourceLoader.Exists(MeWirelessTermObjRes))
            {
                Texture2D ao = AssetResourceLoader.Exists(MeWirelessTermAoRes)
                    ? ProceduralAssetFactory.LoadBakedAoDetailTexture(MeWirelessTermAoRes, "IR_WTerm_AO", 0.75f)
                    : null;

                Dictionary<string, Material> matMap = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);
                matMap["Mat_Casing"] = WrapOptionalAo(matCasing, ao);
                matMap["Mat_Bumper"] = WrapOptionalAo(matBumper, ao);
                matMap["Mat_Trim"] = WrapOptionalAo(matTrim, ao);
                matMap["Mat_Screen"] = matScreen;
                matMap["Mat_StatusLed"] = matLed;

                Dictionary<string, Renderer> parts = ObjMeshLoader.InstantiateParts(
                    MeWirelessTermObjRes, holder.transform, matMap, matCasing, ao != null);
                parts.TryGetValue("Tablet_Screen", out screenRenderer);
                parts.TryGetValue("Tablet_StatusLed", out ledRenderer);
            }
            else
            {
                CreateVisualPart("Tablet_Body", PrimitiveType.Cube, holder.transform,
                    Vector3.zero, new Vector3(0.19f, 0.24f, 0.028f), Quaternion.identity, matCasing);
                GameObject screenObj = CreateVisualPart("Tablet_Screen", PrimitiveType.Cube, holder.transform,
                    new Vector3(0f, 0.022f, -0.015f), new Vector3(0.155f, 0.145f, 0.008f), Quaternion.identity, matScreen);
                screenRenderer = screenObj.GetComponent<Renderer>();
                GameObject ledObj = CreateVisualPart("Tablet_StatusLed", PrimitiveType.Sphere, holder.transform,
                    new Vector3(0.068f, 0.215f, 0f), new Vector3(0.022f, 0.022f, 0.022f), Quaternion.identity, matLed);
                ledRenderer = ledObj.GetComponent<Renderer>();
            }

            ProceduralAssetFactory.SetLayerRecursively(visualRoot, layer);
            visualRoot.SetActive(false);
            return visualRoot;
        }

        internal static GameObject CreateWirelessTerminalHandObject(
            Transform parent,
            int layer,
            bool includeFallbackVisual,
            List<Renderer> screenRenderers,
            List<Renderer> ledRenderers)
        {
            GameObject root = new GameObject("IR_Hand_WirelessStorageTerminal");
            root.transform.SetParent(parent, false);
            root.transform.localPosition = Vector3.zero;
            root.transform.localRotation = Quaternion.identity;
            root.transform.localScale = Vector3.one;

            WirelessStorageTerminalBehaviour behaviour = root.AddComponent<WirelessStorageTerminalBehaviour>();
            if (screenRenderers != null) behaviour.handScreenRenderers.AddRange(screenRenderers);
            if (ledRenderers != null) behaviour.handLedRenderers.AddRange(ledRenderers);

            if (includeFallbackVisual)
            {
                Renderer scr;
                Renderer led;
                GameObject fallback = CreateWirelessTerminalVisualModel(
                    root.transform,
                    new Vector3(0.28f, -0.22f, 0.48f),
                    Quaternion.Euler(12f, -14f, 8f),
                    layer,
                    out scr,
                    out led);
                fallback.SetActive(true);
                if (scr != null) behaviour.handScreenRenderers.Add(scr);
                if (led != null) behaviour.handLedRenderers.Add(led);
            }

            ProceduralAssetFactory.SetLayerRecursively(root, layer);
            root.SetActive(false);
            return root;
        }

        internal static GameObject CreateDigitalFiberToolVisualModel(
            Transform parent,
            Vector3 localPos,
            Quaternion localRot,
            int layer)
        {
            GameObject visualRoot = new GameObject("IR_FiberToolVisual");
            visualRoot.transform.SetParent(parent, false);
            visualRoot.transform.localPosition = localPos;
            visualRoot.transform.localRotation = localRot;
            visualRoot.transform.localScale = Vector3.one;

            Material matGrip = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_FiberTool_Grip", new Color(0.12f, 0.15f, 0.19f, 1f), 0.14f, 0.34f, Color.black);
            Material matSteel = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_FiberTool_Steel", new Color(0.58f, 0.64f, 0.70f, 1f), 0.86f, 0.70f, Color.black);
            Material matDark = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_FiberTool_Dark", new Color(0.20f, 0.25f, 0.30f, 1f), 0.72f, 0.56f, Color.black);
            Material matBrass = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_FiberTool_Brass", new Color(0.86f, 0.66f, 0.24f, 1f), 0.88f, 0.72f, Color.black);
            Material matCyan = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_FiberTool_Cyan", new Color(0.10f, 0.90f, 1.00f, 1f), 0.10f, 0.85f,
                new Color(0.08f, 0.76f, 0.94f, 1f) * 1.25f);

            if (AssetResourceLoader.Exists(MeFiberToolObjRes))
            {
                Texture2D ao = AssetResourceLoader.Exists(MeFiberToolAoRes)
                    ? ProceduralAssetFactory.LoadBakedAoDetailTexture(MeFiberToolAoRes, "IR_FiberTool_AO", 0.75f)
                    : null;

                Dictionary<string, Material> matMap = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);
                matMap["Mat_Grip"] = WrapOptionalAo(matGrip, ao);
                matMap["Mat_Steel"] = WrapOptionalAo(matSteel, ao);
                matMap["Mat_DarkMetal"] = WrapOptionalAo(matDark, ao);
                matMap["Mat_Brass"] = WrapOptionalAo(matBrass, ao);
                matMap["Mat_FiberCyan"] = matCyan;

                ObjMeshLoader.InstantiateParts(MeFiberToolObjRes, visualRoot.transform, matMap, matSteel, ao != null);
            }
            else
            {
                CreateVisualPart("Handle", PrimitiveType.Cube, visualRoot.transform,
                    new Vector3(0f, -0.02f, 0f), new Vector3(0.045f, 0.16f, 0.05f), Quaternion.identity, matGrip);
                CreateVisualPart("Head", PrimitiveType.Cube, visualRoot.transform,
                    new Vector3(0f, 0.08f, 0.02f), new Vector3(0.055f, 0.09f, 0.11f), Quaternion.identity, matSteel);
                CreateVisualPart("SpoolCore", PrimitiveType.Cylinder, visualRoot.transform,
                    new Vector3(0f, 0.09f, 0.09f), new Vector3(0.042f, 0.015f, 0.042f), Quaternion.Euler(90f, 0f, 0f), matCyan);
            }

            ProceduralAssetFactory.SetLayerRecursively(visualRoot, layer);
            visualRoot.SetActive(false);
            return visualRoot;
        }

        internal static GameObject CreateDigitalFiberToolHandObject(Transform parent, int layer, bool includeFallbackVisual)
        {
            GameObject root = new GameObject("IR_Hand_DigitalFiberConnector");
            root.transform.SetParent(parent, false);
            root.transform.localPosition = Vector3.zero;
            root.transform.localRotation = Quaternion.identity;
            root.transform.localScale = Vector3.one;

            root.AddComponent<DigitalFiberToolBehaviour>();
            if (includeFallbackVisual)
            {
                GameObject fallback = CreateDigitalFiberToolVisualModel(
                    root.transform,
                    new Vector3(0.28f, -0.22f, 0.45f),
                    Quaternion.Euler(10f, -12f, 6f),
                    layer);
                fallback.SetActive(true);
            }

            ProceduralAssetFactory.SetLayerRecursively(root, layer);
            root.SetActive(false);
            return root;
        }

        private static void CreateLcdQuad(
            Transform parent,
            string name,
            Vector3 localPos,
            Quaternion localRot,
            Vector3 localScale,
            Material mat)
        {
            GameObject lcdObj = GameObject.CreatePrimitive(PrimitiveType.Quad);
            lcdObj.name = name;
            lcdObj.transform.SetParent(parent, false);
            lcdObj.transform.localPosition = localPos;
            lcdObj.transform.localRotation = localRot;
            lcdObj.transform.localScale = localScale;
            Collider lcdCol = lcdObj.GetComponent<Collider>();
            if (lcdCol != null) UnityEngine.Object.DestroyImmediate(lcdCol);
            Renderer lcdRend = lcdObj.GetComponent<Renderer>();
            if (lcdRend != null) lcdRend.sharedMaterial = mat;
        }

        private static void CreatePowerPostProp(
            Transform parent,
            string name,
            Vector3 localPos,
            Material matInsulator,
            Material matBrass)
        {
            GameObject post = new GameObject(name);
            post.transform.SetParent(parent, false);
            post.transform.localPosition = localPos;

            CreateVisualPart("Insulator", PrimitiveType.Cylinder, post.transform,
                new Vector3(0f, 0.045f, 0f), new Vector3(0.09f, 0.045f, 0.09f), Quaternion.identity, matInsulator);
            CreateVisualPart("TerminalBolt", PrimitiveType.Cylinder, post.transform,
                new Vector3(0f, 0.11f, 0f), new Vector3(0.042f, 0.03f, 0.042f), Quaternion.identity, matBrass);
        }
    }
}
