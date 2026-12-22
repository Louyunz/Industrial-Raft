using System;
using System.Collections.Generic;
using IndustrialRaft.Machines;
using IndustrialRaft.Systems.Logistics;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Client.Decorators
{
    public sealed partial class ClientPrefabVisualDecorator
    {
        private static Texture2D _cachedWaterDropTex;
        private static Texture2D _cachedWaterMistTex;

        private static void DecorateConveyorSplitter(GameObject rootObj)
        {
            ConveyorSplitterNode node = rootObj.GetComponent<ConveyorSplitterNode>();
            if (node == null) return;

            Transform visualRoot = EnsureVisualRoot(rootObj);
            visualRoot.localPosition = Vector3.zero;
            visualRoot.localRotation = Quaternion.identity;

            Texture2D splitAoOverlay = ProceduralAssetFactory.LoadBakedAoDetailTexture(
                "IndustrialRaft.Assets.conveyor_splitter_ao.png",
                "IR_Splitter_ContactAO_Overlay",
                0.72f);

            Material matSteel = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Splitter_Steel", new Color(0.45f, 0.48f, 0.52f, 1f), 0.80f, 0.60f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.32f, 1601, 1.20f),
                splitAoOverlay);
            Material matIron = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Splitter_CastIron", new Color(0.21f, 0.23f, 0.26f, 1f), 0.72f, 0.48f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.44f, 1609, 1.10f),
                splitAoOverlay);
            Material matHull = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Splitter_Hull", new Color(0.18f, 0.38f, 0.43f, 1f), 0.16f, 0.52f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.28f, 1619, 1.20f),
                splitAoOverlay);
            Material matWood = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Splitter_Wood", new Color(0.46f, 0.31f, 0.19f, 1f), 0.02f, 0.16f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredWood, 0.88f, 1627, 1.20f),
                splitAoOverlay);
            Material matHazard = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Splitter_Hazard", new Color(0.90f, 0.66f, 0.13f, 1f), 0.10f, 0.48f,
                    ProceduralAssetFactory.WeatheringStyle.HazardStripes, 0.28f, 1637, 1.35f),
                splitAoOverlay);
            Material matBrass = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Splitter_Brass", new Color(0.82f, 0.64f, 0.24f, 1f), 0.90f, 0.70f,
                    ProceduralAssetFactory.WeatheringStyle.OxidizedCopper, 0.14f, 1657, 1.35f),
                splitAoOverlay);
            Material matRoller = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Splitter_Roller", new Color(0.68f, 0.71f, 0.75f, 1f), 0.90f, 0.72f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.14f, 1667, 1.40f),
                splitAoOverlay);

            Material matTrack = ConveyorNetworkManager.GetSharedTrackMaterial(1);
            Material matGlass = ProceduralAssetFactory.CreateTransparentMaterial("IR_Splitter_Glass", new Color(0.58f, 0.84f, 0.90f, 0.34f), 0.90f, Color.black);
            Material matLed = ProceduralAssetFactory.CreateSolidMaterial("IR_Splitter_Led", new Color(0.16f, 0.96f, 0.58f, 1f), 0.05f, 0.85f, new Color(0.16f, 0.96f, 0.58f, 1f) * 1.4f);
            Material matLeftLed = ProceduralAssetFactory.CreateSolidMaterial("IR_Splitter_LeftLed", new Color(0.24f, 0.30f, 0.34f, 1f), 0.05f, 0.85f, Color.black);
            Material matRightLed = ProceduralAssetFactory.CreateSolidMaterial("IR_Splitter_RightLed", new Color(0.24f, 0.30f, 0.34f, 1f), 0.05f, 0.85f, Color.black);

            Dictionary<string, Material> matMap = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);
            matMap["Mat_WeatheredSteel"] = matSteel;
            matMap["Mat_CastIron"] = matIron;
            matMap["Mat_SplitterHull"] = matHull;
            matMap["Mat_Driftwood"] = matWood;
            matMap["Mat_HazardYellow"] = matHazard;
            matMap["Mat_Brass"] = matBrass;
            matMap["Mat_RollerSteel"] = matRoller;
            matMap["Mat_BeltTrack"] = matTrack;
            matMap["Mat_GlassWindow"] = matGlass;
            matMap["Mat_StatusLed"] = matLed;
            matMap["Mat_LeftFilterLed"] = matLeftLed;
            matMap["Mat_RightFilterLed"] = matRightLed;

            Dictionary<string, Renderer> parts = ObjMeshLoader.InstantiateParts(
                "IndustrialRaft.Assets.conveyor_splitter.obj",
                visualRoot,
                matMap,
                matSteel,
                true);

            Renderer tmpRend;
            GameObject diverterPivot = new GameObject("SplitterDiverterPivot");
            diverterPivot.transform.SetParent(visualRoot, false);
            diverterPivot.transform.localPosition = new Vector3(0f, 0.78f, 0f);
            if (parts.TryGetValue("Splitter_DiverterArm", out tmpRend) && tmpRend != null)
            {
                tmpRend.transform.SetParent(diverterPivot.transform, false);
                tmpRend.transform.localPosition = new Vector3(0f, -0.78f, 0f);
            }

            MeshRenderer carriedSlot = IndustrialItemVisuals.CreateSlotVisual(
                "SplitterCarriedSlot", rootObj.transform, new Vector3(0f, IndustrialItemVisuals.StandardConveyorSurfaceY, 0f), Quaternion.identity, 1.0f);
            MeshRenderer leftFilterBadge = IndustrialItemVisuals.CreateSlotVisual(
                "LeftFilterBadge", rootObj.transform, new Vector3(-0.52f, 1.36f, 0f), Quaternion.identity, 0.56f);
            MeshRenderer rightFilterBadge = IndustrialItemVisuals.CreateSlotVisual(
                "RightFilterBadge", rootObj.transform, new Vector3(0.52f, 1.36f, 0f), Quaternion.identity, 0.56f);

            node.diverterPivot = diverterPivot.transform;
            node.itemVisualSlot = carriedSlot;
            node.leftFilterPreviewSlot = leftFilterBadge;
            node.rightFilterPreviewSlot = rightFilterBadge;
            if (parts.TryGetValue("Belt_Track", out tmpRend)) node.trackRenderer = tmpRend;
            if (parts.TryGetValue("Splitter_StatusLed", out tmpRend)) node.statusLedRenderer = tmpRend;
            if (parts.TryGetValue("Splitter_LeftLed", out tmpRend)) node.leftLedRenderer = tmpRend;
            if (parts.TryGetValue("Splitter_RightLed", out tmpRend)) node.rightLedRenderer = tmpRend;
        }

        private static void DecorateStorageHopper(GameObject rootObj)
        {
            StorageHopperNode node = rootObj.GetComponent<StorageHopperNode>();
            if (node == null) return;

            Transform visualRoot = EnsureVisualRoot(rootObj);
            visualRoot.localPosition = Vector3.zero;
            visualRoot.localRotation = Quaternion.identity;

            Texture2D hopperAoOverlay = ProceduralAssetFactory.LoadBakedAoDetailTexture(
                "IndustrialRaft.Assets.storage_hopper_ao.png",
                "IR_Hopper_ContactAO_Overlay",
                0.72f);

            Material matSteel = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Hopper_Steel", new Color(0.32f, 0.35f, 0.39f, 1f), 0.80f, 0.60f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.30f, 1709, 1.25f),
                hopperAoOverlay);
            Material matHull = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Hopper_HullTeal", new Color(0.16f, 0.44f, 0.48f, 1f), 0.16f, 0.52f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.28f, 1721, 1.25f),
                hopperAoOverlay);
            Material matIron = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Hopper_CastIron", new Color(0.17f, 0.19f, 0.22f, 1f), 0.74f, 0.48f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.42f, 1733, 1.15f),
                hopperAoOverlay);
            Material matBrass = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Hopper_Brass", new Color(0.82f, 0.62f, 0.24f, 1f), 0.90f, 0.70f,
                    ProceduralAssetFactory.WeatheringStyle.OxidizedCopper, 0.14f, 1747, 1.35f),
                hopperAoOverlay);
            Material matHazard = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Hopper_Hazard", new Color(0.90f, 0.66f, 0.13f, 1f), 0.10f, 0.48f,
                    ProceduralAssetFactory.WeatheringStyle.HazardStripes, 0.28f, 1759, 1.40f),
                hopperAoOverlay);
            Material matRoller = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Hopper_Roller", new Color(0.64f, 0.68f, 0.72f, 1f), 0.90f, 0.72f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.14f, 1777, 1.40f),
                hopperAoOverlay);

            Material matGlass = ProceduralAssetFactory.CreateTransparentMaterial(
                "IR_Hopper_Glass", new Color(0.58f, 0.84f, 0.90f, 0.34f), 0.90f, Color.black);
            Material matModeLed = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_Hopper_ModeLed", new Color(0.16f, 0.96f, 0.58f, 1f), 0.05f, 0.85f, new Color(0.16f, 0.96f, 0.58f, 1f) * 1.6f);
            Material matFilterLed = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_Hopper_FilterLed", new Color(0.24f, 0.30f, 0.34f, 1f), 0.05f, 0.85f, Color.black);

            Dictionary<string, Material> matMap = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);
            matMap["Src_Steel"] = matSteel;
            matMap["Src_HullTeal"] = matHull;
            matMap["Src_CastIron"] = matIron;
            matMap["Src_Brass"] = matBrass;
            matMap["Src_Hazard"] = matHazard;
            matMap["Src_Roller"] = matRoller;
            matMap["Mat_GlassWindow"] = matGlass;
            matMap["Mat_ModeLed"] = matModeLed;
            matMap["Mat_FilterLed"] = matFilterLed;

            Dictionary<string, Renderer> parts = ObjMeshLoader.InstantiateParts(
                "IndustrialRaft.Assets.storage_hopper.obj",
                visualRoot,
                matMap,
                matSteel,
                true);

            Renderer tmpRend;
            GameObject flapPivot = new GameObject("HopperGateFlapPivot");
            flapPivot.transform.SetParent(visualRoot, false);
            flapPivot.transform.localPosition = new Vector3(0f, 0.345f, 0.50f);
            if (parts.TryGetValue("Hopper_GateFlap", out tmpRend) && tmpRend != null)
            {
                tmpRend.transform.SetParent(flapPivot.transform, false);
                tmpRend.transform.localPosition = new Vector3(0f, -0.345f, -0.50f);
            }

            MeshRenderer carriedSlot = IndustrialItemVisuals.CreateSlotVisual(
                "HopperCarriedSlot", rootObj.transform, new Vector3(0f, 0.0f, 0.30f), Quaternion.identity, 1.0f);
            MeshRenderer filterBadge = IndustrialItemVisuals.CreateSlotVisual(
                "HopperFilterBadge", rootObj.transform, new Vector3(0f, 0.72f, 0.155f), Quaternion.identity, 0.52f);

            node.gateFlapPivot = flapPivot.transform;
            node.itemVisualSlot = carriedSlot;
            node.filterPreviewSlot = filterBadge;
            if (parts.TryGetValue("Hopper_ModeLed", out tmpRend)) node.modeLedRenderer = tmpRend;
            if (parts.TryGetValue("Hopper_FilterLed", out tmpRend)) node.filterLedRenderer = tmpRend;
        }

        private static void DecorateSmallSprinkler(GameObject rootObj)
        {
            SmallSprinklerNode sprinklerNode = rootObj.GetComponent<SmallSprinklerNode>();
            if (sprinklerNode == null) return;

            Transform visualRoot = EnsureVisualRoot(rootObj);
            visualRoot.localPosition = Vector3.zero;
            visualRoot.localRotation = Quaternion.identity;

            Texture2D sprinklerAoOverlay = ProceduralAssetFactory.LoadBakedAoDetailTexture(
                "IndustrialRaft.Assets.small_sprinkler_ao.png",
                "IR_Sprinkler_ContactAO_Overlay",
                0.74f);

            Dictionary<string, Material> matMap = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);

            Material matIron = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Sprinkler_CastIron", new Color(0.20f, 0.22f, 0.25f, 1f), 0.72f, 0.48f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.44f, 401, 1.15f),
                sprinklerAoOverlay);
            Material matWood = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Sprinkler_WoodTrim", new Color(0.45f, 0.30f, 0.18f, 1f), 0.00f, 0.22f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredWood, 0.85f, 419, 1.25f),
                sprinklerAoOverlay);
            Material matHull = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Sprinkler_Hull", new Color(0.18f, 0.42f, 0.47f, 1f), 0.20f, 0.56f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.30f, 431, 1.15f),
                sprinklerAoOverlay);
            Material matDark = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Sprinkler_DarkHardware", new Color(0.15f, 0.17f, 0.20f, 1f), 0.65f, 0.44f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.36f, 439, 1.20f),
                sprinklerAoOverlay);
            Material matPipeBlue = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Sprinkler_WaterInletBlue", new Color(0.18f, 0.48f, 0.68f, 1f), 0.24f, 0.56f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.28f, 443, 1.20f),
                sprinklerAoOverlay);
            Material matBrass = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Sprinkler_Brass", new Color(0.80f, 0.62f, 0.24f, 1f), 0.86f, 0.70f,
                    ProceduralAssetFactory.WeatheringStyle.OxidizedCopper, 0.16f, 449, 1.35f),
                sprinklerAoOverlay);
            Material matBrassMoving = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Sprinkler_BrassMoving", new Color(0.84f, 0.66f, 0.26f, 1f), 0.88f, 0.74f,
                    ProceduralAssetFactory.WeatheringStyle.OxidizedCopper, 0.12f, 457, 1.35f),
                sprinklerAoOverlay);

            Material matLed = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_Sprinkler_StatusLed", new Color(0.55f, 0.14f, 0.14f, 1f), 0.08f, 0.86f, new Color(0.20f, 0.04f, 0.04f, 1f));
            Material matWater = ProceduralAssetFactory.CreateTransparentMaterial(
                "IR_Sprinkler_WaterFill", new Color(0.16f, 0.72f, 0.94f, 0.82f), 0.84f, new Color(0.04f, 0.24f, 0.34f, 1f));
            Material matTermRed = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_Sprinkler_RedTerminal", new Color(0.86f, 0.18f, 0.15f, 1f), 0.40f, 0.62f, Color.black);
            Material matTermBlue = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_Sprinkler_BlueTerminal", new Color(0.16f, 0.44f, 0.88f, 1f), 0.40f, 0.62f, Color.black);

            matMap["Mat_CastIron"] = matIron;
            matMap["Mat_WoodTrim"] = matWood;
            matMap["Mat_Hull"] = matHull;
            matMap["Mat_DarkHardware"] = matDark;
            matMap["Mat_WaterInletBlue"] = matPipeBlue;
            matMap["Mat_Brass"] = matBrass;
            matMap["Mat_BrassMoving"] = matBrassMoving;
            matMap["Mat_StatusLed"] = matLed;
            matMap["Mat_SightGlass"] = matWater;
            matMap["Mat_RedTerminal"] = matTermRed;
            matMap["Mat_BlueTerminal"] = matTermBlue;

            Dictionary<string, Renderer> parts = ObjMeshLoader.InstantiateParts(
                "IndustrialRaft.Assets.small_sprinkler.obj",
                visualRoot,
                matMap,
                matIron,
                true);

            Transform sprayParent = rootObj.transform;
            Renderer tmpRend;
            if (parts.TryGetValue("Sprinkler_NozzleHead", out tmpRend) && tmpRend != null)
            {
                sprinklerNode.rotorTransform = tmpRend.transform;
                sprayParent = tmpRend.transform;
            }
            if (parts.TryGetValue("Sprinkler_StatusLed", out tmpRend) && tmpRend != null)
            {
                sprinklerNode.statusLedRenderer = tmpRend;
            }
            if (parts.TryGetValue("Sprinkler_WaterColumn", out tmpRend) && tmpRend != null)
            {
                RecenterMeshToLocalBounds(tmpRend);
                sprinklerNode.waterLevelTransform = tmpRend.transform;
            }

            ParticleSystem[] spraySystems = CreateSmallSprinklerSprayRig(sprayParent);
            sprinklerNode.sprayParticleSystems = spraySystems;
            sprinklerNode.waterParticles = spraySystems != null && spraySystems.Length > 0 ? spraySystems[0] : null;
        }

        private static void RecenterMeshToLocalBounds(Renderer rend)
        {
            if (rend == null) return;
            MeshFilter mf = rend.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) return;

            Mesh src = mf.sharedMesh;
            Vector3 center = src.bounds.center;
            Vector3[] verts = src.vertices;
            if (verts == null || verts.Length == 0) return;

            Mesh centered = UnityEngine.Object.Instantiate(src);
            centered.name = src.name + "_Centered";
            for (int i = 0; i < verts.Length; i++)
            {
                verts[i] -= center;
            }
            centered.vertices = verts;
            centered.RecalculateBounds();
            mf.sharedMesh = centered;
            rend.transform.localPosition = center;
        }

        private static Texture2D GetOrCreateWaterDropTexture()
        {
            if (_cachedWaterDropTex != null) return _cachedWaterDropTex;
            const int size = 32;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            float half = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - half) / half;
                    float ny = (y - half) / half;
                    float r = Mathf.Sqrt(nx * nx + ny * ny);
                    float d = Mathf.Clamp01(1f - r);
                    float alpha = d * d * (3f - 2f * d);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
                }
            }
            tex.Apply();
            _cachedWaterDropTex = tex;
            return tex;
        }

        private static Texture2D GetOrCreateWaterMistTexture()
        {
            if (_cachedWaterMistTex != null) return _cachedWaterMistTex;
            const int size = 64;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            float half = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - half) / half;
                    float ny = (y - half) / half;
                    float r = Mathf.Sqrt(nx * nx + ny * ny);
                    float d = Mathf.Clamp01(1f - r);
                    float alpha = d * d * d * 0.65f;
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
                }
            }
            tex.Apply();
            _cachedWaterMistTex = tex;
            return tex;
        }

        private static ParticleSystem[] CreateSmallSprinklerSprayRig(Transform nozzleHeadTransform)
        {
            Material jetMat = CreateAlphaBlendedParticleMaterial(
                "IR_SmallSprinklerJetMat",
                GetOrCreateWaterDropTexture(),
                Color.white);
            Material mistMat = CreateAlphaBlendedParticleMaterial(
                "IR_SmallSprinklerMistMat",
                GetOrCreateWaterMistTexture(),
                Color.white);

            List<ParticleSystem> systems = new List<ParticleSystem>(5);

            const float tipRadius = 0.235f;
            const float tipHeight = 1.370f;
            const float launchElevationDeg = 32f;

            for (int i = 0; i < 4; i++)
            {
                float rad = (i * 90f + 45f) * Mathf.Deg2Rad;
                float ca = Mathf.Cos(rad);
                float sa = Mathf.Sin(rad);
                Vector3 localPos = new Vector3(-ca * tipRadius, tipHeight, -sa * tipRadius);
                Vector3 outwardHoriz = new Vector3(-ca, 0f, -sa).normalized;
                float elevRad = launchElevationDeg * Mathf.Deg2Rad;
                Vector3 shootDir = (outwardHoriz * Mathf.Cos(elevRad) + Vector3.up * Mathf.Sin(elevRad)).normalized;

                GameObject jetObj = new GameObject("SmallSprinklerNozzleJet_" + i);
                jetObj.transform.SetParent(nozzleHeadTransform, false);
                jetObj.transform.localPosition = localPos;
                jetObj.transform.localRotation = Quaternion.LookRotation(shootDir, Vector3.up);
                jetObj.SetActive(true);

                ParticleSystem ps = jetObj.AddComponent<ParticleSystem>();
                var main = ps.main;
                main.playOnAwake = false;
                main.loop = true;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.62f, 0.84f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(4.1f, 5.1f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.065f, 0.115f);
                main.gravityModifier = 0.95f;
                main.startColor = new ParticleSystem.MinMaxGradient(
                    new Color(0.86f, 0.97f, 1.00f, 0.88f),
                    new Color(0.46f, 0.84f, 0.98f, 0.72f));
                main.maxParticles = 96;

                var emis = ps.emission;
                emis.enabled = true;
                emis.rateOverTime = 52f;

                var shape = ps.shape;
                shape.enabled = true;
                shape.shapeType = ParticleSystemShapeType.Cone;
                shape.radius = 0.015f;
                shape.angle = 7.5f;

                var colOverLife = ps.colorOverLifetime;
                colOverLife.enabled = true;
                Gradient grad = new Gradient();
                grad.SetKeys(
                    new GradientColorKey[]
                    {
                        new GradientColorKey(new Color(0.92f, 0.98f, 1.00f), 0f),
                        new GradientColorKey(new Color(0.56f, 0.88f, 1.00f), 1f)
                    },
                    new GradientAlphaKey[]
                    {
                        new GradientAlphaKey(0.92f, 0f),
                        new GradientAlphaKey(0.75f, 0.65f),
                        new GradientAlphaKey(0f, 1f)
                    });
                colOverLife.color = new ParticleSystem.MinMaxGradient(grad);

                var sizeOverLife = ps.sizeOverLifetime;
                sizeOverLife.enabled = true;
                AnimationCurve sizeCurve = new AnimationCurve();
                sizeCurve.AddKey(0f, 0.75f);
                sizeCurve.AddKey(0.35f, 1.0f);
                sizeCurve.AddKey(1f, 0.55f);
                sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, sizeCurve);

                ParticleSystemRenderer psr = jetObj.GetComponent<ParticleSystemRenderer>();
                if (psr != null)
                {
                    psr.renderMode = ParticleSystemRenderMode.Stretch;
                    psr.velocityScale = 0.055f;
                    psr.lengthScale = 1.65f;
                    psr.sharedMaterial = jetMat;
                }

                ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                systems.Add(ps);
            }

            GameObject mistObj = new GameObject("SmallSprinklerMistHalo");
            mistObj.transform.SetParent(nozzleHeadTransform, false);
            mistObj.transform.localPosition = new Vector3(0f, 1.40f, 0f);
            mistObj.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
            mistObj.SetActive(true);

            ParticleSystem mistPs = mistObj.AddComponent<ParticleSystem>();
            var mMain = mistPs.main;
            mMain.playOnAwake = false;
            mMain.loop = true;
            mMain.simulationSpace = ParticleSystemSimulationSpace.World;
            mMain.startLifetime = new ParticleSystem.MinMaxCurve(0.85f, 1.35f);
            mMain.startSpeed = new ParticleSystem.MinMaxCurve(1.4f, 2.6f);
            mMain.startSize = new ParticleSystem.MinMaxCurve(0.28f, 0.52f);
            mMain.gravityModifier = 0.28f;
            mMain.startColor = new ParticleSystem.MinMaxGradient(
                new Color(0.84f, 0.96f, 1.00f, 0.34f),
                new Color(0.62f, 0.90f, 0.98f, 0.20f));
            mMain.maxParticles = 64;

            var mEmis = mistPs.emission;
            mEmis.enabled = true;
            mEmis.rateOverTime = 24f;

            var mShape = mistPs.shape;
            mShape.enabled = true;
            mShape.shapeType = ParticleSystemShapeType.Cone;
            mShape.radius = 0.16f;
            mShape.angle = 78f;

            var mCol = mistPs.colorOverLifetime;
            mCol.enabled = true;
            Gradient mGrad = new Gradient();
            mGrad.SetKeys(
                new GradientColorKey[]
                {
                    new GradientColorKey(new Color(0.88f, 0.97f, 1.00f), 0f),
                    new GradientColorKey(new Color(0.70f, 0.92f, 1.00f), 1f)
                },
                new GradientAlphaKey[]
                {
                    new GradientAlphaKey(0f, 0f),
                    new GradientAlphaKey(0.42f, 0.22f),
                    new GradientAlphaKey(0.22f, 0.72f),
                    new GradientAlphaKey(0f, 1f)
                });
            mCol.color = new ParticleSystem.MinMaxGradient(mGrad);

            var mSize = mistPs.sizeOverLifetime;
            mSize.enabled = true;
            AnimationCurve mCurve = new AnimationCurve();
            mCurve.AddKey(0f, 0.65f);
            mCurve.AddKey(0.55f, 1.35f);
            mCurve.AddKey(1f, 1.95f);
            mSize.size = new ParticleSystem.MinMaxCurve(1f, mCurve);

            ParticleSystemRenderer mPsr = mistObj.GetComponent<ParticleSystemRenderer>();
            if (mPsr != null)
            {
                mPsr.renderMode = ParticleSystemRenderMode.Billboard;
                mPsr.sharedMaterial = mistMat;
            }

            mistPs.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            systems.Add(mistPs);
            return systems.ToArray();
        }
    }
}
