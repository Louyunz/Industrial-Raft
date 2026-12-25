using System;
using System.Collections.Generic;
using IndustrialRaft.Machines;
using IndustrialRaft.Machines.Biofuel;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Client.Decorators
{
    /// <summary>
    /// 工业生物燃料工厂（29056）客户端视觉装饰：
    /// 加载分材质双 UV PBR + 1024×1024 Cycles 接触 AO 网格、绑定三联视窗液柱（生物质/蜂蜜/液态燃料）、
    /// 搅拌转子、状态指示灯以及右前模块化控制面板仪表动画。
    /// </summary>
    public sealed partial class ClientPrefabVisualDecorator
    {
        private void DecorateBiofuelFactory(GameObject rootObj)
        {
            if (rootObj == null)
            {
                return;
            }

            BiofuelFactoryNode factoryNode = rootObj.GetComponent<BiofuelFactoryNode>();
            if (factoryNode == null)
            {
                return;
            }

            Transform visualRoot = EnsureVisualRoot(rootObj);
            visualRoot.localPosition = Vector3.zero;
            visualRoot.localRotation = Quaternion.identity;

            Texture2D aoOverlay = ProceduralAssetFactory.LoadBakedAoDetailTexture(
                "IndustrialRaft.Assets.biofuel_factory_ao.png",
                "IR_BiofuelFactory_ContactAO_Overlay",
                0.74f);

            Dictionary<string, Material> matMap = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);

            Material matCastIron = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_BioFac_CastIron", new Color(0.20f, 0.22f, 0.24f, 1f), 0.74f, 0.48f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.42f, 801, 1.15f),
                aoOverlay);
            Material matSteel = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_BioFac_Steel", new Color(0.58f, 0.62f, 0.64f, 1f), 0.80f, 0.60f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.28f, 809, 1.20f),
                aoOverlay);
            Material matHullOlive = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_BioFac_HullOlive", new Color(0.30f, 0.41f, 0.26f, 1f), 0.16f, 0.50f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.28f, 811, 1.15f),
                aoOverlay);
            Material matCopper = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_BioFac_Copper", new Color(0.78f, 0.46f, 0.24f, 1f), 0.88f, 0.70f,
                    ProceduralAssetFactory.WeatheringStyle.OxidizedCopper, 0.16f, 821, 1.25f),
                aoOverlay);
            Material matBrass = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_BioFac_Brass", new Color(0.82f, 0.64f, 0.24f, 1f), 0.86f, 0.70f,
                    ProceduralAssetFactory.WeatheringStyle.OxidizedCopper, 0.16f, 823, 1.25f),
                aoOverlay);
            Material matFuelPipeAmber = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_BioFac_FuelPipeAmber", new Color(0.76f, 0.46f, 0.12f, 1f), 0.24f, 0.54f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.24f, 827, 1.20f),
                aoOverlay);
            Material matWood = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_BioFac_Wood", new Color(0.46f, 0.31f, 0.18f, 1f), 0.02f, 0.16f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredWood, 0.88f, 829, 1.20f),
                aoOverlay);
            Material matDark = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_BioFac_DarkHardware", new Color(0.14f, 0.15f, 0.17f, 1f), 0.68f, 0.44f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.34f, 839, 1.20f),
                aoOverlay);
            Material matPaintRed = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_BioFac_PaintRed", new Color(0.78f, 0.16f, 0.14f, 1f), 0.18f, 0.54f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.18f, 853, 1.20f),
                aoOverlay);
            Material matPaintGreen = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_BioFac_PaintGreen", new Color(0.18f, 0.58f, 0.26f, 1f), 0.18f, 0.54f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.18f, 857, 1.20f),
                aoOverlay);
            Material matPaintYellow = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_BioFac_PaintYellow", new Color(0.86f, 0.66f, 0.14f, 1f), 0.16f, 0.54f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.22f, 859, 1.20f),
                aoOverlay);
            Material matDial = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateSolidMaterial(
                    "IR_BioFac_Dial", new Color(0.90f, 0.88f, 0.82f, 1f), 0.05f, 0.62f, Color.black),
                aoOverlay);

            // 非结构动态/透明材质（不叠加 AO，保留原始 UV0）
            Material matLed = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_BioFac_StatusLed", new Color(0.55f, 0.14f, 0.14f, 1f), 0.08f, 0.86f, new Color(0.20f, 0.04f, 0.04f, 1f));
            Material matBiomassFill = ProceduralAssetFactory.CreateTransparentMaterial(
                "IR_BioFac_BiomassFill", new Color(0.36f, 0.56f, 0.18f, 0.88f), 0.62f, new Color(0.08f, 0.14f, 0.03f, 1f));
            Material matHoneyFill = ProceduralAssetFactory.CreateTransparentMaterial(
                "IR_BioFac_HoneyFill", new Color(0.94f, 0.68f, 0.10f, 0.88f), 0.82f, new Color(0.28f, 0.18f, 0.02f, 1f));
            Material matFuelFill = ProceduralAssetFactory.CreateTransparentMaterial(
                "IR_BioFac_FuelFill", new Color(0.88f, 0.42f, 0.08f, 0.88f), 0.86f, new Color(0.32f, 0.14f, 0.02f, 1f));
            Material matGlass = ProceduralAssetFactory.CreateTransparentMaterial(
                "IR_BioFac_SightGlass", new Color(0.84f, 0.92f, 0.94f, 0.24f), 0.92f, Color.black);
            Material matTermRed = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_BioFac_RedTerminal", new Color(0.86f, 0.18f, 0.15f, 1f), 0.40f, 0.62f, Color.black);
            Material matTermBlue = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_BioFac_BlueTerminal", new Color(0.16f, 0.44f, 0.88f, 1f), 0.40f, 0.62f, Color.black);

            matMap["Mat_CastIron"] = matCastIron;
            matMap["Mat_WeatheredSteel"] = matSteel;
            matMap["Mat_Hull"] = matHullOlive;
            matMap["Mat_Copper"] = matCopper;
            matMap["Mat_Brass"] = matBrass;
            matMap["Mat_FuelPipeAmber"] = matFuelPipeAmber;
            matMap["Mat_WoodTrim"] = matWood;
            matMap["Mat_DarkHardware"] = matDark;
            matMap["Mat_PaintRed"] = matPaintRed;
            matMap["Mat_PaintGreen"] = matPaintGreen;
            matMap["Mat_PaintYellow"] = matPaintYellow;
            matMap["Mat_Dial"] = matDial;
            matMap["Mat_StatusLed"] = matLed;
            matMap["Mat_BiomassFill"] = matBiomassFill;
            matMap["Mat_HoneyFill"] = matHoneyFill;
            matMap["Mat_FuelFill"] = matFuelFill;
            matMap["Mat_SightGlass"] = matGlass;
            matMap["Mat_RedTerminal"] = matTermRed;
            matMap["Mat_BlueTerminal"] = matTermBlue;

            Dictionary<string, Renderer> parts = ObjMeshLoader.InstantiateParts(
                "IndustrialRaft.Assets.biofuel_factory.obj",
                visualRoot,
                matMap,
                matCastIron,
                true);

            Renderer r;
            if (parts.TryGetValue("AgitatorRotor", out r) && r != null)
            {
                factoryNode.agitatorRotorTransform = r.transform;
            }
            if (parts.TryGetValue("BiomassLevelBar", out r) && r != null)
            {
                factoryNode.biomassLevelTransform = r.transform;
            }
            if (parts.TryGetValue("HoneyLevelBar", out r) && r != null)
            {
                factoryNode.honeyLevelTransform = r.transform;
            }
            if (parts.TryGetValue("FuelLevelBar", out r) && r != null)
            {
                factoryNode.fuelLevelTransform = r.transform;
            }
            if (parts.TryGetValue("StatusLed", out r) && r != null)
            {
                factoryNode.statusLedRenderer = r;
            }

            IndustrialInstrumentAnimator instAnim = factoryNode.gameObject.GetComponent<IndustrialInstrumentAnimator>();
            if (instAnim == null)
            {
                instAnim = factoryNode.gameObject.AddComponent<IndustrialInstrumentAnimator>();
            }
            instAnim.BindFromManifestResource(
                "IndustrialRaft.Assets.biofuel_factory_instruments.txt",
                visualRoot,
                parts,
                factoryNode);
            factoryNode.instrumentAnimator = instAnim;
        }
    }
}
