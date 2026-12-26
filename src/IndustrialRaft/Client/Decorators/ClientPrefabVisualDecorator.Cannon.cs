using System;
using System.Collections.Generic;
using IndustrialRaft.Machines;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Client.Decorators
{
    public sealed partial class ClientPrefabVisualDecorator
    {
        private static void DecorateCationCannon(GameObject rootObj)
        {
            CationCannonNode node = rootObj.GetComponent<CationCannonNode>();
            if (node == null) return;

            Transform visualRoot = EnsureVisualRoot(rootObj);
            visualRoot.localPosition = Vector3.zero;
            visualRoot.localRotation = Quaternion.identity;

            Texture2D cannonAoOverlay = ProceduralAssetFactory.LoadBakedAoDetailTexture(
                "IndustrialRaft.Assets.cation_cannon_ao.png",
                "IR_Cannon_ContactAO_Overlay",
                0.76f);

            Material matWhiteMain = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Cannon_WhiteArmorMain", new Color(0.784f, 0.816f, 0.847f, 1f), 0.08f, 0.44f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredCeramic, 0.18f, 1009, 1.10f),
                cannonAoOverlay);
            Material matNavalBlue = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Cannon_NavalBlue", new Color(0.118f, 0.247f, 0.400f, 1f), 0.16f, 0.52f,
                    ProceduralAssetFactory.WeatheringStyle.ChemicalTank, 0.26f, 1019, 1.15f),
                cannonAoOverlay);
            Material matWhiteWarm = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Cannon_WhiteArmorWarm", new Color(0.831f, 0.824f, 0.792f, 1f), 0.06f, 0.42f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredCeramic, 0.18f, 1031, 1.10f),
                cannonAoOverlay);
            Material matIron = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Cannon_CastIron", new Color(0.15f, 0.17f, 0.20f, 1f), 0.78f, 0.50f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.42f, 1049, 1.05f),
                cannonAoOverlay);
            Material matSteel = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Cannon_Steel", new Color(0.28f, 0.31f, 0.36f, 1f), 0.84f, 0.62f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.28f, 1061, 1.20f),
                cannonAoOverlay);
            Material matCapGrey = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Cannon_CapDarkGrey", new Color(0.220f, 0.235f, 0.259f, 1f), 0.36f, 0.48f,
                    ProceduralAssetFactory.WeatheringStyle.DarkConsole, 0.24f, 1069, 1.25f),
                cannonAoOverlay);
            Material matHvOrange = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Cannon_HVOrange", new Color(0.851f, 0.467f, 0.141f, 1f), 0.12f, 0.50f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredCeramic, 0.18f, 1087, 1.20f),
                cannonAoOverlay);
            Material matCopper = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Cannon_Copper", new Color(0.82f, 0.44f, 0.20f, 1f), 0.90f, 0.70f,
                    ProceduralAssetFactory.WeatheringStyle.OxidizedCopper, 0.16f, 1097, 1.35f),
                cannonAoOverlay);
            Material matCeramic = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Cannon_Ceramic", new Color(0.86f, 0.82f, 0.74f, 1f), 0.04f, 0.72f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredCeramic, 0.12f, 1109, 1.40f),
                cannonAoOverlay);
            Material matWood = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Cannon_WoodDeck", new Color(0.46f, 0.31f, 0.19f, 1f), 0.02f, 0.16f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredWood, 0.88f, 1123, 1.20f),
                cannonAoOverlay);
            Material matHazard = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Cannon_Hazard", new Color(0.90f, 0.66f, 0.13f, 1f), 0.12f, 0.48f,
                    ProceduralAssetFactory.WeatheringStyle.HazardStripes, 0.28f, 1151, 1.35f),
                cannonAoOverlay);
            Material matWaterBlue = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Cannon_WaterPipeBlue", new Color(0.10f, 0.46f, 0.72f, 1f), 0.18f, 0.56f,
                    ProceduralAssetFactory.WeatheringStyle.ChemicalTank, 0.22f, 1163, 1.30f),
                cannonAoOverlay);
            Material matValveRed = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Cannon_ValveRed", new Color(0.74f, 0.16f, 0.14f, 1f), 0.20f, 0.54f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.24f, 1181, 1.30f),
                cannonAoOverlay);
            Material matDecal01 = ProceduralAssetFactory.CreateNavalStencilDecalMaterial("IR_Cannon_Decal01", 0);
            Material matDecalHV = ProceduralAssetFactory.CreateWarningDecalMaterial("IR_Cannon_DecalHV", 0);

            Material matPlasmaCore = ProceduralAssetFactory.CreateSolidMaterial("IR_Cannon_PlasmaCore", new Color(0.34f, 0.88f, 1.00f, 1f), 0.08f, 0.90f, new Color(0.26f, 0.82f, 1.00f, 1f));
            Material matCoilCore = ProceduralAssetFactory.CreateSolidMaterial("IR_Cannon_CoilGlowCore", new Color(1.00f, 0.94f, 0.74f, 1f), 0.05f, 0.88f, new Color(1.00f, 0.92f, 0.70f, 1f));
            Material matCoilMid = ProceduralAssetFactory.CreateSolidMaterial("IR_Cannon_CoilGlowMid", new Color(1.00f, 0.44f, 0.08f, 1f), 0.08f, 0.84f, new Color(0.95f, 0.38f, 0.06f, 1f));
            Material matCoilEdge = ProceduralAssetFactory.CreateSolidMaterial("IR_Cannon_CoilGlowEdge", new Color(0.68f, 0.10f, 0.04f, 1f), 0.12f, 0.78f, new Color(0.55f, 0.08f, 0.03f, 1f));
            Material matVentGlow = ProceduralAssetFactory.CreateSolidMaterial("IR_Cannon_VentGlow", new Color(0.98f, 0.42f, 0.12f, 1f), 0.10f, 0.80f, new Color(0.24f, 0.08f, 0.02f, 1f));
            Material matHeatFins = ProceduralAssetFactory.CreateSolidMaterial("IR_Cannon_HeatFins", new Color(0.20f, 0.22f, 0.26f, 1f), 0.86f, 0.60f, Color.black);
            Material matSideGrille = ProceduralAssetFactory.CreateSolidMaterial("IR_Cannon_SideEnergyGrille", new Color(0.04f, 0.05f, 0.06f, 1f), 0.15f, 0.82f, Color.black);
            Material matCoolantGlass = ProceduralAssetFactory.CreateTransparentMaterial("IR_Cannon_CoolantGlass", new Color(0.76f, 0.90f, 0.96f, 0.22f), 0.95f, Color.black);
            matCoolantGlass.renderQueue = 3010;
            Material matCoolantWater = ProceduralAssetFactory.CreateTransparentMaterial("IR_Cannon_CoolantWater", new Color(0.10f, 0.60f, 0.90f, 0.66f), 0.88f, new Color(0.04f, 0.22f, 0.36f, 1f));
            matCoolantWater.renderQueue = 3000;
            Material matLed = ProceduralAssetFactory.CreateSolidMaterial("IR_Cannon_Led", new Color(0.30f, 0.88f, 1.00f, 1f), 0.08f, 0.90f, new Color(0.14f, 0.55f, 0.70f, 1f));
            Material matChargeSeg = ProceduralAssetFactory.CreateSolidMaterial("IR_Cannon_ChargeSeg", new Color(0.30f, 0.86f, 1.00f, 1f), 0.10f, 0.86f, new Color(0.12f, 0.46f, 0.68f, 1f));
            Material matRed = ProceduralAssetFactory.CreateSolidMaterial("IR_Cannon_TermRed", new Color(0.86f, 0.18f, 0.16f, 1f), 0.35f, 0.56f, Color.black);
            Material matBlue = ProceduralAssetFactory.CreateSolidMaterial("IR_Cannon_TermBlue", new Color(0.16f, 0.46f, 0.90f, 1f), 0.35f, 0.56f, Color.black);

            Dictionary<string, Material> matMap = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);
            matMap["Bake_WhiteArmorMain"] = matWhiteMain;
            matMap["Bake_NavalBlueArmor"] = matNavalBlue;
            matMap["Bake_WhiteArmorWarm"] = matWhiteWarm;
            matMap["Bake_CastIron"] = matIron;
            matMap["Bake_WeatheredSteel"] = matSteel;
            matMap["Bake_CapacitorDarkGrey"] = matCapGrey;
            matMap["Bake_HVOrange"] = matHvOrange;
            matMap["Bake_CopperCoil"] = matCopper;
            matMap["Bake_CeramicInsulator"] = matCeramic;
            matMap["Bake_WoodDeck"] = matWood;
            matMap["Bake_HazardYellow"] = matHazard;
            matMap["Bake_WaterPipeBlue"] = matWaterBlue;
            matMap["Bake_ValveRed"] = matValveRed;
            matMap["Bake_Decal01"] = matDecal01;
            matMap["Bake_DecalHV"] = matDecalHV;
            matMap["Mat_PlasmaCore"] = matPlasmaCore;
            matMap["Mat_CoilGlowCore"] = matCoilCore;
            matMap["Mat_CoilGlowMid"] = matCoilMid;
            matMap["Mat_CoilGlowEdge"] = matCoilEdge;
            matMap["Mat_CoilGlow"] = matCoilMid;
            matMap["Mat_VentGlow"] = matVentGlow;
            matMap["Mat_HeatFinGlow"] = matHeatFins;
            matMap["Mat_SideEnergyGrille"] = matSideGrille;
            matMap["Mat_CoolantGlass"] = matCoolantGlass;
            matMap["Mat_CoolantWater"] = matCoolantWater;
            matMap["Mat_StatusLed"] = matLed;
            matMap["Mat_ChargeBar"] = matChargeSeg;
            matMap["Mat_RedTerminal"] = matRed;
            matMap["Mat_BlueTerminal"] = matBlue;

            Dictionary<string, Renderer> parts = ObjMeshLoader.InstantiateParts(
                "IndustrialRaft.Assets.cation_cannon.obj",
                visualRoot,
                matMap,
                matIron,
                true);

            Transform turretYawPivot = node.turretYawPivot != null ? node.turretYawPivot : rootObj.transform.Find("TurretYawPivot");
            if (turretYawPivot == null)
            {
                GameObject tpObj = new GameObject("TurretYawPivot");
                tpObj.transform.SetParent(visualRoot, false);
                tpObj.transform.localPosition = new Vector3(
                    CationCannonTraverseLogic.TurretPivotX,
                    CationCannonTraverseLogic.TurretPivotY,
                    CationCannonTraverseLogic.TurretPivotZ);
                tpObj.transform.localRotation = Quaternion.identity;
                turretYawPivot = tpObj.transform;
            }

            Transform barrelPitchPivot = node.barrelPitchPivot != null ? node.barrelPitchPivot : turretYawPivot.Find("BarrelPitchPivot");
            if (barrelPitchPivot == null)
            {
                GameObject bpObj = new GameObject("BarrelPitchPivot");
                bpObj.transform.SetParent(turretYawPivot, false);
                bpObj.transform.localPosition = new Vector3(
                    CationCannonTraverseLogic.BarrelPivotRelX,
                    CationCannonTraverseLogic.BarrelPivotRelY,
                    CationCannonTraverseLogic.BarrelPivotRelZ);
                bpObj.transform.localRotation = Quaternion.identity;
                barrelPitchPivot = bpObj.transform;
            }

            GameObject shroudTopPivot = new GameObject("VentFlapPivot_Top");
            shroudTopPivot.transform.SetParent(barrelPitchPivot, false);
            shroudTopPivot.transform.localPosition = new Vector3(0f, 0.575f, 2.60f);
            shroudTopPivot.transform.localRotation = Quaternion.Euler(0f, 0f, 0f);

            GameObject shroudBotLeftPivot = new GameObject("VentFlapPivot_BotLeft");
            shroudBotLeftPivot.transform.SetParent(barrelPitchPivot, false);
            shroudBotLeftPivot.transform.localPosition = new Vector3(-0.8660254f * 0.575f, -0.5f * 0.575f, 2.60f);
            shroudBotLeftPivot.transform.localRotation = Quaternion.Euler(0f, 0f, 120f);

            GameObject shroudBotRightPivot = new GameObject("VentFlapPivot_BotRight");
            shroudBotRightPivot.transform.SetParent(barrelPitchPivot, false);
            shroudBotRightPivot.transform.localPosition = new Vector3(0.8660254f * 0.575f, -0.5f * 0.575f, 2.60f);
            shroudBotRightPivot.transform.localRotation = Quaternion.Euler(0f, 0f, -120f);

            Renderer indicatorRend = null;
            Renderer muzzleGlowRend = null;
            Renderer coilGlowCoreRend = null;
            Renderer coilGlowMidRend = null;
            Renderer coilGlowEdgeRend = null;
            Renderer ionChannelRend = null;
            Renderer sideEnergyGrilleRend = null;
            Renderer[] chargeBars = new Renderer[5];
            List<Renderer> ventGlowList = new List<Renderer>();
            List<Renderer> frontHeatFinList = new List<Renderer>();
            List<Renderer> coolantWaterList = new List<Renderer>();

            Vector3 turretCompOffset = new Vector3(0f, -1.05f, 0.25f);
            Vector3 barrelCompOffset = new Vector3(0f, -2.40f, 0f);

            foreach (KeyValuePair<string, Renderer> kv in parts)
            {
                string partName = kv.Key;
                Renderer rend = kv.Value;
                if (rend == null) continue;

                if (partName.EndsWith("WaterLiquid", StringComparison.OrdinalIgnoreCase) ||
                    partName.EndsWith("WaterSight", StringComparison.OrdinalIgnoreCase))
                {
                    coolantWaterList.Add(rend);
                }

                if (partName.StartsWith("Turret_", StringComparison.OrdinalIgnoreCase))
                {
                    rend.transform.SetParent(turretYawPivot, false);
                    rend.transform.localPosition = turretCompOffset;
                    if (partName.EndsWith("SideEnergyGrille", StringComparison.OrdinalIgnoreCase))
                    {
                        sideEnergyGrilleRend = rend;
                    }
                    else if (partName.EndsWith("StatusLed", StringComparison.OrdinalIgnoreCase))
                    {
                        indicatorRend = rend;
                    }
                    else
                    {
                        for (int ci = 0; ci < 5; ci++)
                        {
                            if (partName.EndsWith("ChargeBar_" + ci, StringComparison.OrdinalIgnoreCase))
                            {
                                chargeBars[ci] = rend;
                                break;
                            }
                        }
                    }
                }
                else if (partName.StartsWith("BarrelCore_", StringComparison.OrdinalIgnoreCase))
                {
                    rend.transform.SetParent(barrelPitchPivot, false);
                    rend.transform.localPosition = barrelCompOffset;
                    if (partName.EndsWith("MuzzleGlow", StringComparison.OrdinalIgnoreCase))
                    {
                        muzzleGlowRend = rend;
                    }
                    else if (partName.EndsWith("CoilGlowCore", StringComparison.OrdinalIgnoreCase))
                    {
                        coilGlowCoreRend = rend;
                    }
                    else if (partName.EndsWith("CoilGlowMid", StringComparison.OrdinalIgnoreCase))
                    {
                        coilGlowMidRend = rend;
                    }
                    else if (partName.EndsWith("CoilGlowEdge", StringComparison.OrdinalIgnoreCase))
                    {
                        coilGlowEdgeRend = rend;
                    }
                    else if (partName.EndsWith("IonChannel", StringComparison.OrdinalIgnoreCase))
                    {
                        ionChannelRend = rend;
                    }
                }
                else if (partName.StartsWith("ShroudTop_", StringComparison.OrdinalIgnoreCase))
                {
                    rend.transform.SetParent(barrelPitchPivot, false);
                    rend.transform.localPosition = barrelCompOffset;
                    if (partName.EndsWith("VentFlap", StringComparison.OrdinalIgnoreCase))
                    {
                        rend.transform.SetParent(shroudTopPivot.transform, true);
                    }
                    else if (partName.EndsWith("VentGlow", StringComparison.OrdinalIgnoreCase))
                    {
                        ventGlowList.Add(rend);
                    }
                    else if (partName.EndsWith("FrontHeatFins", StringComparison.OrdinalIgnoreCase))
                    {
                        frontHeatFinList.Add(rend);
                    }
                }
                else if (partName.StartsWith("ShroudBotLeft_", StringComparison.OrdinalIgnoreCase))
                {
                    rend.transform.SetParent(barrelPitchPivot, false);
                    rend.transform.localPosition = barrelCompOffset;
                    if (partName.EndsWith("VentFlap", StringComparison.OrdinalIgnoreCase))
                    {
                        rend.transform.SetParent(shroudBotLeftPivot.transform, true);
                    }
                    else if (partName.EndsWith("VentGlow", StringComparison.OrdinalIgnoreCase))
                    {
                        ventGlowList.Add(rend);
                    }
                    else if (partName.EndsWith("FrontHeatFins", StringComparison.OrdinalIgnoreCase))
                    {
                        frontHeatFinList.Add(rend);
                    }
                }
                else if (partName.StartsWith("ShroudBotRight_", StringComparison.OrdinalIgnoreCase))
                {
                    rend.transform.SetParent(barrelPitchPivot, false);
                    rend.transform.localPosition = barrelCompOffset;
                    if (partName.EndsWith("VentFlap", StringComparison.OrdinalIgnoreCase))
                    {
                        rend.transform.SetParent(shroudBotRightPivot.transform, true);
                    }
                    else if (partName.EndsWith("VentGlow", StringComparison.OrdinalIgnoreCase))
                    {
                        ventGlowList.Add(rend);
                    }
                    else if (partName.EndsWith("FrontHeatFins", StringComparison.OrdinalIgnoreCase))
                    {
                        frontHeatFinList.Add(rend);
                    }
                }
            }

            Transform muzzlePoint = node.muzzlePoint != null ? node.muzzlePoint : barrelPitchPivot.Find("MuzzlePoint");
            if (muzzlePoint == null)
            {
                GameObject mpObj = new GameObject("MuzzlePoint");
                mpObj.transform.SetParent(barrelPitchPivot, false);
                mpObj.transform.localPosition = new Vector3(
                    CationCannonTraverseLogic.MuzzleRelX,
                    CationCannonTraverseLogic.MuzzleRelY,
                    CationCannonTraverseLogic.MuzzleRelZ);
                mpObj.transform.localRotation = Quaternion.identity;
                muzzlePoint = mpObj.transform;
            }

            ParticleSystem[] ventSteamSystems = new ParticleSystem[]
            {
                CreateCationVentSteamEmitter("SteamVent_Top", barrelPitchPivot, new Vector3(0f, 0.54f, 4.00f), new Vector3(0f, 1f, -0.20f)),
                CreateCationVentSteamEmitter("SteamVent_BotLeft", barrelPitchPivot, new Vector3(-0.468f, -0.27f, 4.00f), new Vector3(-0.866f, -0.5f, -0.20f)),
                CreateCationVentSteamEmitter("SteamVent_BotRight", barrelPitchPivot, new Vector3(0.468f, -0.27f, 4.00f), new Vector3(0.866f, -0.5f, -0.20f))
            };

            ParticleSystem[] blueSteamSystems = new ParticleSystem[]
            {
                CreateCationBlueEnergySteamEmitter("BlueEnergySteam_Left", turretYawPivot, new Vector3(1.84f, 1.00f, -1.14f), new Vector3(1f, 0.28f, 0f)),
                CreateCationBlueEnergySteamEmitter("BlueEnergySteam_Right", turretYawPivot, new Vector3(-1.84f, 1.00f, -1.14f), new Vector3(-1f, 0.28f, 0f))
            };

            node.turretYawPivot = turretYawPivot;
            node.barrelPitchPivot = barrelPitchPivot;
            node.muzzlePoint = muzzlePoint;
            node.shroudTopPivot = shroudTopPivot.transform;
            node.shroudBotLeftPivot = shroudBotLeftPivot.transform;
            node.shroudBotRightPivot = shroudBotRightPivot.transform;
            node.indicatorRenderer = indicatorRend;
            node.muzzleGlowRenderer = muzzleGlowRend;
            node.coilGlowCoreRenderer = coilGlowCoreRend;
            node.coilGlowMidRenderer = coilGlowMidRend;
            node.coilGlowEdgeRenderer = coilGlowEdgeRend;
            node.ionChannelRenderer = ionChannelRend;
            node.sideEnergyGrilleRenderer = sideEnergyGrilleRend;
            node.ventGlowRenderers = ventGlowList.ToArray();
            node.frontHeatFinRenderers = frontHeatFinList.ToArray();
            node.coolantWaterRenderers = coolantWaterList.ToArray();
            node.chargeBarRenderers = chargeBars;
            node.ventSteamSystems = ventSteamSystems;
            node.blueSteamSystems = blueSteamSystems;
        }

        private static ParticleSystem CreateCationVentSteamEmitter(string name, Transform parent, Vector3 localPos, Vector3 emitDirection)
        {
            GameObject psObj = new GameObject(name);
            psObj.transform.SetParent(parent, false);
            psObj.transform.localPosition = localPos;
            psObj.transform.localRotation = Quaternion.LookRotation(emitDirection.normalized, Vector3.forward);

            ParticleSystem ps = psObj.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.65f, 1.25f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(2.2f, 4.0f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.28f, 0.58f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = new Color(0.92f, 0.96f, 1.0f, 0.65f);
            main.gravityModifier = -0.18f;
            main.maxParticles = 96;

            var rotOverLifetime = ps.rotationOverLifetime;
            rotOverLifetime.enabled = true;
            rotOverLifetime.z = new ParticleSystem.MinMaxCurve(-0.9f, 0.9f);

            var emission = ps.emission;
            emission.enabled = false;
            emission.rateOverTime = 24f;

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(0.36f, 0.14f, 2.45f);

            var sizeOverLifetime = ps.sizeOverLifetime;
            sizeOverLifetime.enabled = true;
            AnimationCurve sizeCurve = new AnimationCurve();
            sizeCurve.AddKey(0f, 0.55f);
            sizeCurve.AddKey(0.45f, 1.25f);
            sizeCurve.AddKey(1f, 2.10f);
            sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, sizeCurve);

            var colorOverLifetime = ps.colorOverLifetime;
            colorOverLifetime.enabled = true;
            Gradient grad = new Gradient();
            grad.SetKeys(
                new GradientColorKey[]
                {
                    new GradientColorKey(new Color(0.95f, 0.97f, 1.0f), 0f),
                    new GradientColorKey(new Color(0.84f, 0.88f, 0.92f), 1f)
                },
                new GradientAlphaKey[]
                {
                    new GradientAlphaKey(0.0f, 0f),
                    new GradientAlphaKey(0.62f, 0.15f),
                    new GradientAlphaKey(0.0f, 1f)
                });
            colorOverLifetime.color = new ParticleSystem.MinMaxGradient(grad);

            ParticleSystemRenderer psr = psObj.GetComponent<ParticleSystemRenderer>();
            if (psr != null)
            {
                psr.sharedMaterial = CreateAlphaBlendedParticleMaterial(
                    "IR_Cannon_SteamMat",
                    CreateSoftSteamTexture(),
                    new Color(0.95f, 0.98f, 1.0f, 0.78f));
            }

            return ps;
        }

        private static ParticleSystem CreateCationBlueEnergySteamEmitter(string name, Transform parent, Vector3 localPos, Vector3 emitDirection)
        {
            GameObject psObj = new GameObject(name);
            psObj.transform.SetParent(parent, false);
            psObj.transform.localPosition = localPos;
            psObj.transform.localRotation = Quaternion.LookRotation(emitDirection.normalized, Vector3.up);

            ParticleSystem ps = psObj.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.10f, 1.85f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.55f, 1.15f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.26f, 0.52f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = new Color(0.24f, 0.80f, 1.0f, 0.58f);
            main.gravityModifier = -0.09f;
            main.maxParticles = 64;

            var rotOverLifetime = ps.rotationOverLifetime;
            rotOverLifetime.enabled = true;
            rotOverLifetime.z = new ParticleSystem.MinMaxCurve(-0.6f, 0.6f);

            var emission = ps.emission;
            emission.enabled = false;
            emission.rateOverTime = 14f;

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(1.15f, 0.48f, 0.08f);

            var sizeOverLifetime = ps.sizeOverLifetime;
            sizeOverLifetime.enabled = true;
            AnimationCurve sizeCurve = new AnimationCurve();
            sizeCurve.AddKey(0f, 0.50f);
            sizeCurve.AddKey(0.45f, 1.20f);
            sizeCurve.AddKey(1f, 2.00f);
            sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, sizeCurve);

            var colorOverLifetime = ps.colorOverLifetime;
            colorOverLifetime.enabled = true;
            Gradient grad = new Gradient();
            grad.SetKeys(
                new GradientColorKey[]
                {
                    new GradientColorKey(new Color(0.32f, 0.88f, 1.0f), 0f),
                    new GradientColorKey(new Color(0.14f, 0.52f, 0.96f), 1f)
                },
                new GradientAlphaKey[]
                {
                    new GradientAlphaKey(0.0f, 0f),
                    new GradientAlphaKey(0.56f, 0.20f),
                    new GradientAlphaKey(0.0f, 1f)
                });
            colorOverLifetime.color = new ParticleSystem.MinMaxGradient(grad);

            ParticleSystemRenderer psr = psObj.GetComponent<ParticleSystemRenderer>();
            if (psr != null)
            {
                psr.sharedMaterial = CreateAlphaBlendedParticleMaterial(
                    "IR_Cannon_BlueSteamMat",
                    CreateSoftSteamTexture(),
                    new Color(0.36f, 0.88f, 1.0f, 0.72f));
            }
            return ps;
        }
    }
}
