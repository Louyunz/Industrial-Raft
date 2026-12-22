using System;
using System.Collections.Generic;
using IndustrialRaft.Compat;
using IndustrialRaft.Core;
using IndustrialRaft.Machines;
using IndustrialRaft.Systems;
using IndustrialRaft.Systems.Logistics;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Items
{
    public static partial class CustomItemRegistry
    {
        private static Item_Base BuildOreWasherItem(List<Item_Base> allItems)
        {
            Item_Base item = ScriptableObject.CreateInstance<Item_Base>();
            item.name = PluginInfo.ItemNameOreWasher;
            item.Initialize(PluginInfo.ItemIndexOreWasher, PluginInfo.ItemNameOreWasher, 1);

            InitDefaultEmptySettings(item);

            Sprite icon = ProceduralAssetFactory.LoadItemIcon(PluginInfo.ItemNameOreWasher);
            item.settings_Inventory = new ItemInstance_Inventory(icon, "IR/Item/OreWasher", ResolveConfiguredStackSize(PluginInfo.ItemNameOreWasher));
            item.settings_Inventory.DisplayName = "工业洗矿磁选机";
            item.settings_Inventory.Description = "3×3 湿法调浆与永磁筒式磁选机组（工作负载 100W，空闲 0W 待机）。将 2 份矿粉经调浆、湿式磁选与脱水刮板洗选为 3 份湿法精矿浆（附带黏土/沙子/金属矿粉副产物，供化学电解槽提纯至 4 倍产出），也可将 2 份沙子水洗淘出 1 份黏土。对准右侧投料口按 E 投料（Shift+E 批量），对准左侧出料区按 E 领取成品。";

            Item_Base templateItem;
            Block template = FindCleanPlaceableTemplate(allItems, out templateItem);
            if (templateItem != null)
            {
                RegisterPlacementTemplate(item.UniqueIndex, templateItem);
            }
            Block customPrefab = CreateOreWasherPrefab(template, item, allItems);

            item.settings_buildable = new ItemInstance_Buildable(customPrefab, true, true, false);
            item.settings_usable = new ItemInstance_Usable(
                "LMB",
                0.2f,
                0,
                true,
                false,
                PlayerAnimation.Index_1_Point,
                PlayerAnimation.None,
                false,
                false,
                false,
                string.Empty);

            item.settings_recipe = BuildConfiguredRecipe(allItems, PluginInfo.ItemNameOreWasher);

            return item;
        }

        private static Block CreateOreWasherPrefab(Block template, Item_Base item, List<Item_Base> allItems)
        {
            GameObject rootObj;
            Block block;

            if (template != null)
            {
                rootObj = UnityEngine.Object.Instantiate(template.gameObject, _prefabVault.transform);
                rootObj.name = "IR_Prefab_OreWasher";
                block = rootObj.GetComponent<Block>();
                StripTemplateVisuals(rootObj);
            }
            else
            {
                rootObj = new GameObject("IR_Prefab_OreWasher");
                rootObj.transform.SetParent(_prefabVault.transform, false);
                rootObj.AddComponent<OccupyingComponent>();
                block = rootObj.AddComponent<Block>();
            }

            block.buildableItem = item;
            block.itemToReturnOnDestroy = item;
            block.networkType = NetworkType.None;
            block.networkedBehaviour = null;
            block.networkedIDBehaviour = null;
            block.canBeRemoved = true;
            block.isRotateable = true;
            block.canRotateFreely = false;
            block.perpendicularAxis = Axis.Y;
            block.forceRotationToQuadDirection = false;
            block.rotateAmount = 90f;
            block.snapRotateAmount = 90f;
            block.dpsType = DPS.Floor;

            int overlapLayer;
            StripTemplateColliders(rootObj, block, out overlapLayer);
            EnsureFallbackStability(rootObj, block, rootObj.transform);
            block.colliderPrefab = null;

            GameObject visualRoot = new GameObject("VisualRoot");
            visualRoot.transform.SetParent(rootObj.transform, false);
            visualRoot.transform.localPosition = Vector3.zero;
            visualRoot.transform.localRotation = Quaternion.identity;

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
                visualRoot.transform,
                matMap,
                matIron,
                true);

            Renderer tmpRend;

            // 1. 调浆搅拌桨枢轴（Blender (+1.12, -0.20, 1.60) -> Unity (-1.12, 1.60, +0.20)）
            GameObject agitatorPivot = new GameObject("WasherAgitatorPivot");
            agitatorPivot.transform.SetParent(visualRoot.transform, false);
            agitatorPivot.transform.localPosition = new Vector3(-1.12f, 1.60f, 0.20f);
            agitatorPivot.transform.localRotation = Quaternion.identity;
            if (parts.TryGetValue("Washer_Agitator", out tmpRend) && tmpRend != null)
            {
                tmpRend.transform.SetParent(agitatorPivot.transform, false);
                tmpRend.transform.localPosition = new Vector3(1.12f, -1.60f, -0.20f);
            }

            // 2. 湿式永磁筒式磁选转鼓枢轴（Blender (-0.10, +0.32, 1.88) -> Unity (+0.10, 1.88, -0.32)）
            GameObject drumPivot = new GameObject("WasherMagneticDrumPivot");
            drumPivot.transform.SetParent(visualRoot.transform, false);
            drumPivot.transform.localPosition = new Vector3(0.10f, 1.88f, -0.32f);
            drumPivot.transform.localRotation = Quaternion.identity;
            if (parts.TryGetValue("Washer_MagneticDrum", out tmpRend) && tmpRend != null)
            {
                tmpRend.transform.SetParent(drumPivot.transform, false);
                tmpRend.transform.localPosition = new Vector3(-0.10f, -1.88f, 0.32f);
            }

            // 3. 前置脱水池精矿液位缩放枢轴（Blender (-0.10, -1.05, 0.615) -> Unity (+0.10, 0.615, +1.05)）
            GameObject basinFillPivot = new GameObject("WasherBasinFillPivot");
            basinFillPivot.transform.SetParent(visualRoot.transform, false);
            basinFillPivot.transform.localPosition = new Vector3(0.10f, 0.615f, 1.05f);
            basinFillPivot.transform.localRotation = Quaternion.identity;
            Renderer basinFillRend = null;
            if (parts.TryGetValue("Washer_BasinSlurryFill", out basinFillRend) && basinFillRend != null)
            {
                basinFillRend.transform.SetParent(basinFillPivot.transform, false);
                basinFillRend.transform.localPosition = new Vector3(-0.10f, -0.615f, -1.05f);
                basinFillRend.gameObject.SetActive(false);
            }

            // 4. 往复脱水刮板推送枢轴（沿 Unity +X 向左侧 9 滚筒暂存区推进）
            GameObject scraperPivot = new GameObject("WasherScraperPivot");
            scraperPivot.transform.SetParent(visualRoot.transform, false);
            scraperPivot.transform.localPosition = Vector3.zero;
            scraperPivot.transform.localRotation = Quaternion.identity;
            if (parts.TryGetValue("Washer_ScraperGate", out tmpRend) && tmpRend != null)
            {
                tmpRend.transform.SetParent(scraperPivot.transform, false);
                tmpRend.transform.localPosition = Vector3.zero;
            }

            // 精矿斜槽液流（默认隐藏，仅 Separating 阶段显示）
            Renderer slurryStreamRend = null;
            if (parts.TryGetValue("Washer_SlurryStream", out slurryStreamRend) && slurryStreamRend != null)
            {
                slurryStreamRend.gameObject.SetActive(false);
            }

            // 5. 通用独立物料槽位（IndustrialItemVisuals）：调浆筒原料槽 + 左侧 9 滚筒暂存区 6 格平铺槽
            MeshRenderer inputSlot = IndustrialItemVisuals.CreateSlotVisual(
                "WasherInputItemSlot",
                visualRoot.transform,
                new Vector3(-1.12f, 1.12f, 0.20f),
                Quaternion.identity,
                1.65f);

            MeshRenderer[] stagingSlots = new MeshRenderer[6];
            for (int s = 0; s < stagingSlots.Length; s++)
            {
                float sx = 0.72f + s * 0.24f;
                stagingSlots[s] = IndustrialItemVisuals.CreateSlotVisual(
                    "WasherStagingSlot_" + s,
                    visualRoot.transform,
                    new Vector3(sx, IndustrialItemVisuals.StandardConveyorSurfaceY, 1.05f),
                    Quaternion.identity,
                    1.0f);
            }

            // 6. 原版风格高压喷淋水花粒子（克隆自原版 Sprinkler/MotorWheel，World 空间向下喷向磁选转鼓）
            ParticleSystem steamPS = CreateVanillaStyleWaterSpray(
                visualRoot.transform,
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

            // 运行时的青蓝色磁选水洗柔光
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

            // 精细化多盒组合碰撞体（9 盒贴合底座、调浆筒、右侧进料滑槽、后右泵组、中央磁选机架、后左澄清桶、脱水池、左侧滚筒台及出口、控制台）
            GameObject bodyColObj = new GameObject("WasherBodyColliders");
            bodyColObj.transform.SetParent(rootObj.transform, false);
            bodyColObj.transform.localPosition = Vector3.zero;
            int blockLayer = LayerMask.NameToLayer("Block");
            if (blockLayer >= 0)
            {
                bodyColObj.layer = blockLayer;
            }
            // 1. 3x3 底座平台
            BoxCollider colBase = bodyColObj.AddComponent<BoxCollider>();
            colBase.center = new Vector3(0f, 0.18f, 0f);
            colBase.size = new Vector3(4.20f, 0.36f, 4.20f);
            // 2. 右侧调浆搅拌筒与顶驱电机
            BoxCollider colMixTank = bodyColObj.AddComponent<BoxCollider>();
            colMixTank.center = new Vector3(-1.12f, 1.24f, 0.20f);
            colMixTank.size = new Vector3(1.38f, 1.82f, 1.38f);
            // 3. 右侧外伸标准化进料滑槽与法兰口
            BoxCollider colInletChute = bodyColObj.AddComponent<BoxCollider>();
            colInletChute.center = new Vector3(-1.92f, 0.91f, 0.20f);
            colInletChute.size = new Vector3(0.46f, 0.66f, 0.82f);
            // 4. 后右海水离心泵与压力滤筒
            BoxCollider colPump = bodyColObj.AddComponent<BoxCollider>();
            colPump.center = new Vector3(-1.16f, 0.98f, -1.38f);
            colPump.size = new Vector3(1.38f, 1.28f, 0.92f);
            // 5. 中央高位湿式永磁筒式磁选机架与槽体
            BoxCollider colDrumGantry = bodyColObj.AddComponent<BoxCollider>();
            colDrumGantry.center = new Vector3(0.10f, 1.56f, -0.34f);
            colDrumGantry.size = new Vector3(2.12f, 2.44f, 1.26f);
            // 6. 后左尾矿旋流澄清桶
            BoxCollider colClarifier = bodyColObj.AddComponent<BoxCollider>();
            colClarifier.center = new Vector3(1.42f, 1.18f, -1.30f);
            colClarifier.size = new Vector3(1.16f, 1.66f, 1.16f);
            // 7. 前置脱水浓缩池与刮板龙门
            BoxCollider colBasin = bodyColObj.AddComponent<BoxCollider>();
            colBasin.center = new Vector3(0.10f, 0.78f, 1.05f);
            colBasin.size = new Vector3(1.02f, 0.88f, 0.84f);
            // 8. 左侧 9 滚筒暂存出料台与标准化左出口法兰
            BoxCollider colOutletBed = bodyColObj.AddComponent<BoxCollider>();
            colOutletBed.center = new Vector3(1.36f, 0.82f, 1.05f);
            colOutletBed.size = new Vector3(1.56f, 0.92f, 0.82f);
            // 9. 右前控制台（紧凑贴合柜体，不遮挡仪表与拉闸交互区）
            BoxCollider colConsole = bodyColObj.AddComponent<BoxCollider>();
            colConsole.center = new Vector3(-1.32f, 0.78f, 1.46f);
            colConsole.size = new Vector3(0.56f, 0.88f, 0.34f);

            GameObject overlapObj = new GameObject("WasherOverlapBox");
            overlapObj.transform.SetParent(rootObj.transform, false);
            overlapObj.transform.localPosition = Vector3.zero;
            overlapObj.layer = overlapLayer;
            BoxCollider overlapCol = overlapObj.AddComponent<BoxCollider>();
            overlapCol.isTrigger = true;
            overlapCol.center = new Vector3(0f, 1.35f, 0f);
            overlapCol.size = new Vector3(4.08f, 2.70f, 4.08f);
            overlapObj.AddComponent<AdvancedCollision>();

            IndustrialProcessorNode node = rootObj.AddComponent<IndustrialProcessorNode>();
            node.machineKind = ProcessorMachineKind.OreWasher;
            node.machineTypeId = "WASH";
            node.displayName = "工业洗矿磁选机";

            OreWasherVisualController vis = rootObj.AddComponent<OreWasherVisualController>();
            if (parts.TryGetValue("Washer_StatusLed", out tmpRend)) vis.statusLedRenderer = tmpRend;
            if (parts.TryGetValue("Washer_MixSlurry", out tmpRend))
            {
                vis.chamberGlowRenderer = tmpRend;
                vis.mixSlurryRenderer = tmpRend;
            }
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

            AutomationPortNode.AttachTo(
                rootObj.transform,
                "AutoPort_MainIn",
                "main_in",
                AutomationPortDirection.Input,
                AutomationTransportMedium.SolidBelt,
                new Vector3(-2.10f, IndustrialItemVisuals.StandardConveyorSurfaceY, 0.20f),
                Vector3.left);
            AutomationPortNode.AttachTo(
                rootObj.transform,
                "AutoPort_MainOut",
                "main_out",
                AutomationPortDirection.Output,
                AutomationTransportMedium.SolidBelt,
                new Vector3(2.10f, IndustrialItemVisuals.StandardConveyorSurfaceY, 1.05f),
                Vector3.right);

            IndustrialInstrumentAnimator instAnim = rootObj.AddComponent<IndustrialInstrumentAnimator>();
            instAnim.BindFromManifestResource(
                "IndustrialRaft.Assets.ore_washer_instruments.txt",
                visualRoot.transform,
                parts,
                node);
            node.instrumentAnimator = instAnim;

            int interactLayer = LayerMask.NameToLayer("RaycastInteractable");

            // 交互分区 A（右侧调浆筒、进料滑槽与磁选转鼓区）—— 专司 E / Shift+E 投料（与取料区严格零重叠）
            GameObject inputZoneObj = new GameObject("WasherInputInteractZone");
            inputZoneObj.transform.SetParent(rootObj.transform, false);
            inputZoneObj.transform.localPosition = Vector3.zero;
            if (interactLayer >= 0)
            {
                inputZoneObj.layer = interactLayer;
            }
            FurnaceInteractZone inputZone = inputZoneObj.AddComponent<FurnaceInteractZone>();
            inputZone.ownerNode = node;
            inputZone.zoneMode = FurnaceInteractZoneMode.InputOnly;
            RaycastInteractable inputRaycast = inputZoneObj.AddComponent<RaycastInteractable>();
            inputRaycast.InitRaycastables();

            BoxCollider interactInputTank = inputZoneObj.AddComponent<BoxCollider>();
            interactInputTank.isTrigger = true;
            interactInputTank.center = new Vector3(-1.35f, 1.32f, -0.05f);
            interactInputTank.size = new Vector3(1.80f, 1.96f, 1.24f);

            BoxCollider interactInputDrum = inputZoneObj.AddComponent<BoxCollider>();
            interactInputDrum.isTrigger = true;
            interactInputDrum.center = new Vector3(0.10f, 1.92f, -0.35f);
            interactInputDrum.size = new Vector3(2.20f, 1.76f, 1.44f);

            // 交互分区 B（前置脱水浓缩池、刮板区与左侧 9 滚筒出料台）—— 专司 E 键领取成品（Z >= +0.62，与投料区零重叠）
            GameObject outputZoneObj = new GameObject("WasherOutputInteractZone");
            outputZoneObj.transform.SetParent(rootObj.transform, false);
            outputZoneObj.transform.localPosition = Vector3.zero;
            if (interactLayer >= 0)
            {
                outputZoneObj.layer = interactLayer;
            }
            FurnaceInteractZone outputZone = outputZoneObj.AddComponent<FurnaceInteractZone>();
            outputZone.ownerNode = node;
            outputZone.zoneMode = FurnaceInteractZoneMode.OutputOnly;
            RaycastInteractable outputRaycast = outputZoneObj.AddComponent<RaycastInteractable>();
            outputRaycast.InitRaycastables();

            BoxCollider interactOutputBay = outputZoneObj.AddComponent<BoxCollider>();
            interactOutputBay.isTrigger = true;
            interactOutputBay.center = new Vector3(0.88f, 0.90f, 1.14f);
            interactOutputBay.size = new Vector3(2.64f, 1.16f, 1.02f);

            node.interactTriggerObject = inputZoneObj;
            node.secondaryInteractTriggerObject = outputZoneObj;

            block.onoffColliders = new Collider[]
            {
                colBase, colMixTank, colInletChute, colPump, colDrumGantry, colClarifier, colBasin, colOutletBed, colConsole,
                interactInputTank, interactInputDrum, interactOutputBay
            };
            block.blockColliders = new BoxCollider[]
            {
                colBase, colMixTank, colInletChute, colPump, colDrumGantry, colClarifier, colBasin, colOutletBed, colConsole
            };

            OccupyingComponent occ = rootObj.GetComponent<OccupyingComponent>();
            if (occ != null)
            {
                occ.FindRenderers();
            }

            if (IndustrialRaftPlugin.Log != null)
            {
                IndustrialRaftPlugin.Log.LogInfo(string.Format(
                    "[IndustrialRaft] Built OreWasher 3x3 prefab (template={0}, dpsType={1}, meshParts={2})",
                    template != null ? template.name : "none",
                    block.dpsType,
                    parts.Count));
            }

            return block;
        }

        private static Item_Base BuildChemicalElectrolyzerItem(List<Item_Base> allItems)
        {
            Item_Base item = ScriptableObject.CreateInstance<Item_Base>();
            item.name = PluginInfo.ItemNameChemicalElectrolyzer;
            item.Initialize(PluginInfo.ItemIndexChemicalElectrolyzer, PluginInfo.ItemNameChemicalElectrolyzer, 1);

            InitDefaultEmptySettings(item);

            Sprite icon = ProceduralAssetFactory.LoadItemIcon(PluginInfo.ItemNameChemicalElectrolyzer);
            item.settings_Inventory = new ItemInstance_Inventory(icon, "IR/Item/ChemicalElectrolyzer", ResolveConfiguredStackSize(PluginInfo.ItemNameChemicalElectrolyzer));
            item.settings_Inventory.DisplayName = "工业化学电解槽";
            item.settings_Inventory.Description = "3×3 高功率直流电化学精炼与氯碱电解机组（工作负载 180W，空闲 0W 待机）。将 3 份湿法精矿浆经酸浸溶料、阴极电积、桁车吊运与液压剥片精炼为 4 份电解晶/海绵钛（实现 4 倍矿石产出并伴生爆炸粉末/金属矿粉），也可将 4 份沙子配合卤水电解制取爆炸粉末。对准右侧酸浸投料口按 E 投料（Shift+E 批量），对准左侧出料区按 E 领取成品。";

            Item_Base templateItem;
            Block template = FindCleanPlaceableTemplate(allItems, out templateItem);
            if (templateItem != null)
            {
                RegisterPlacementTemplate(item.UniqueIndex, templateItem);
            }
            Block customPrefab = CreateChemicalElectrolyzerPrefab(template, item, allItems);

            item.settings_buildable = new ItemInstance_Buildable(customPrefab, true, true, false);
            item.settings_usable = new ItemInstance_Usable(
                "LMB",
                0.2f,
                0,
                true,
                false,
                PlayerAnimation.Index_1_Point,
                PlayerAnimation.None,
                false,
                false,
                false,
                string.Empty);

            item.settings_recipe = BuildConfiguredRecipe(allItems, PluginInfo.ItemNameChemicalElectrolyzer);

            return item;
        }

        private static Block CreateChemicalElectrolyzerPrefab(Block template, Item_Base item, List<Item_Base> allItems)
        {
            GameObject rootObj;
            Block block;

            if (template != null)
            {
                rootObj = UnityEngine.Object.Instantiate(template.gameObject, _prefabVault.transform);
                rootObj.name = "IR_Prefab_ChemicalElectrolyzer";
                block = rootObj.GetComponent<Block>();
                StripTemplateVisuals(rootObj);
            }
            else
            {
                rootObj = new GameObject("IR_Prefab_ChemicalElectrolyzer");
                rootObj.transform.SetParent(_prefabVault.transform, false);
                rootObj.AddComponent<OccupyingComponent>();
                block = rootObj.AddComponent<Block>();
            }

            block.buildableItem = item;
            block.itemToReturnOnDestroy = item;
            block.networkType = NetworkType.None;
            block.networkedBehaviour = null;
            block.networkedIDBehaviour = null;
            block.canBeRemoved = true;
            block.isRotateable = true;
            block.canRotateFreely = false;
            block.perpendicularAxis = Axis.Y;
            block.forceRotationToQuadDirection = false;
            block.rotateAmount = 90f;
            block.snapRotateAmount = 90f;
            block.dpsType = DPS.Floor;

            int overlapLayer;
            StripTemplateColliders(rootObj, block, out overlapLayer);
            EnsureFallbackStability(rootObj, block, rootObj.transform);
            block.colliderPrefab = null;

            GameObject visualRoot = new GameObject("VisualRoot");
            visualRoot.transform.SetParent(rootObj.transform, false);
            visualRoot.transform.localPosition = Vector3.zero;
            visualRoot.transform.localRotation = Quaternion.identity;

            // 混合双 UV 架构（UV0 = 512+ px/m 分材质真实 PBR 平铺 + UV1 = Cycles 接触 AO 叠加）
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
                visualRoot.transform,
                matMap,
                matIron,
                true);

            Renderer tmpRend;

            // 1. 顶部龙门桁车平移枢轴（沿 Unity +Z 从电解槽移动 +1.26m 至前置剥片工位）
            GameObject hoistTravelPivot = new GameObject("ElecHoistTravelPivot");
            hoistTravelPivot.transform.SetParent(visualRoot.transform, false);
            hoistTravelPivot.transform.localPosition = Vector3.zero;
            hoistTravelPivot.transform.localRotation = Quaternion.identity;
            if (parts.TryGetValue("Elec_HoistCarriage", out tmpRend) && tmpRend != null)
            {
                tmpRend.transform.SetParent(hoistTravelPivot.transform, false);
                tmpRend.transform.localPosition = Vector3.zero;
            }

            // 2. 阴极板组垂直起吊枢轴（挂在桁车下，沿 Unity +Y 吊升 +0.96m 越过铜母排）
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

            // 3. 前置液压剥片钳枢轴（沿 Unity -Y 下压 -0.22m 刮落阴极电解晶）
            GameObject stripperJawsPivot = new GameObject("ElecStripperJawsPivot");
            stripperJawsPivot.transform.SetParent(visualRoot.transform, false);
            stripperJawsPivot.transform.localPosition = Vector3.zero;
            stripperJawsPivot.transform.localRotation = Quaternion.identity;
            if (parts.TryGetValue("Elec_StripperJaws", out tmpRend) && tmpRend != null)
            {
                tmpRend.transform.SetParent(stripperJawsPivot.transform, false);
                tmpRend.transform.localPosition = Vector3.zero;
            }

            // 4. 5 段前置加工进度灯条
            Renderer[] progressBars = new Renderer[5];
            for (int i = 0; i < 5; i++)
            {
                if (parts.TryGetValue("Elec_Bar_" + i, out tmpRend))
                {
                    progressBars[i] = tmpRend;
                }
            }

            // 5. 复用 IndustrialItemVisuals 独立通用物料槽（右侧酸浸溶料槽原料 + 左侧 9 滚筒暂存区 6 槽成品）
            MeshRenderer inputSlot = IndustrialItemVisuals.CreateSlotVisual(
                "ElecInputItemSlot",
                visualRoot.transform,
                new Vector3(-1.34f, 1.05f, 0.18f),
                Quaternion.identity,
                1.50f);

            MeshRenderer[] stagingSlots = new MeshRenderer[6];
            for (int s = 0; s < 6; s++)
            {
                float sx = 0.72f + s * 0.24f;
                stagingSlots[s] = IndustrialItemVisuals.CreateSlotVisual(
                    "ElecStagingSlot_" + s,
                    visualRoot.transform,
                    new Vector3(sx, IndustrialItemVisuals.StandardConveyorSurfaceY, 1.08f),
                    Quaternion.identity,
                    1.0f);
            }

            // 6. 电解运行时的电浆紫点光源 + 酸雾洗涤塔原版风格排气烟雾粒子（Blender (-1.52, +1.34, 2.86) -> Unity (+1.52, 2.86, -1.34)）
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
                visualRoot.transform,
                new Vector3(1.52f, 2.86f, -1.34f),
                allItems);

            // 7. 多盒紧贴物理碰撞体（覆盖底座、酸浸罐、右侧进料滑槽、整流变压器、电解主槽与龙门架、洗涤塔、剥片工位、9滚筒出料台、控制台）
            GameObject bodyColObj = new GameObject("ElectrolyzerBodyCollider");
            bodyColObj.transform.SetParent(rootObj.transform, false);
            bodyColObj.transform.localPosition = Vector3.zero;
            int blockLayer = LayerMask.NameToLayer("Block");
            if (blockLayer >= 0)
            {
                bodyColObj.layer = blockLayer;
            }
            BoxCollider colBase = bodyColObj.AddComponent<BoxCollider>();
            colBase.center = new Vector3(0f, 0.17f, 0f);
            colBase.size = new Vector3(4.20f, 0.34f, 4.20f);

            BoxCollider colLeachTank = bodyColObj.AddComponent<BoxCollider>();
            colLeachTank.center = new Vector3(-1.34f, 1.12f, 0.18f);
            colLeachTank.size = new Vector3(1.24f, 1.56f, 1.24f);

            BoxCollider colInletChute = bodyColObj.AddComponent<BoxCollider>();
            colInletChute.center = new Vector3(-1.98f, 0.92f, 0.18f);
            colInletChute.size = new Vector3(0.36f, 0.68f, 0.84f);

            BoxCollider colRectifier = bodyColObj.AddComponent<BoxCollider>();
            colRectifier.center = new Vector3(-1.22f, 1.12f, -1.42f);
            colRectifier.size = new Vector3(1.26f, 1.56f, 1.12f);

            BoxCollider colBathAndGantry = bodyColObj.AddComponent<BoxCollider>();
            colBathAndGantry.center = new Vector3(0.10f, 1.60f, -0.18f);
            colBathAndGantry.size = new Vector3(2.04f, 2.52f, 1.54f);

            BoxCollider colScrubber = bodyColObj.AddComponent<BoxCollider>();
            colScrubber.center = new Vector3(1.52f, 1.60f, -1.34f);
            colScrubber.size = new Vector3(1.02f, 2.52f, 1.02f);

            BoxCollider colStripper = bodyColObj.AddComponent<BoxCollider>();
            colStripper.center = new Vector3(0.10f, 0.84f, 1.08f);
            colStripper.size = new Vector3(1.08f, 0.98f, 0.88f);

            BoxCollider colOutletBed = bodyColObj.AddComponent<BoxCollider>();
            colOutletBed.center = new Vector3(1.36f, 0.86f, 1.08f);
            colOutletBed.size = new Vector3(1.54f, 0.92f, 0.86f);

            BoxCollider colConsole = bodyColObj.AddComponent<BoxCollider>();
            colConsole.center = new Vector3(-1.32f, 0.78f, 1.48f);
            colConsole.size = new Vector3(0.56f, 0.88f, 0.34f);

            GameObject overlapObj = new GameObject("ElectrolyzerOverlapBox");
            overlapObj.transform.SetParent(rootObj.transform, false);
            overlapObj.transform.localPosition = Vector3.zero;
            overlapObj.layer = overlapLayer;
            BoxCollider overlapCol = overlapObj.AddComponent<BoxCollider>();
            overlapCol.isTrigger = true;
            overlapCol.center = new Vector3(0f, 1.44f, 0f);
            overlapCol.size = new Vector3(4.08f, 2.88f, 4.08f);
            overlapObj.AddComponent<AdvancedCollision>();

            IndustrialProcessorNode node = rootObj.AddComponent<IndustrialProcessorNode>();
            node.machineKind = ProcessorMachineKind.ChemicalElectrolyzer;
            node.machineTypeId = "ELEC";
            node.displayName = "工业化学电解槽";

            ChemicalElectrolyzerVisualController vis = rootObj.AddComponent<ChemicalElectrolyzerVisualController>();
            if (parts.TryGetValue("Elec_StatusLed", out tmpRend)) vis.statusLedRenderer = tmpRend;
            if (parts.TryGetValue("Elec_ElectrolyteBath", out tmpRend)) vis.chamberGlowRenderer = tmpRend;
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

            AutomationPortNode.AttachTo(
                rootObj.transform,
                "AutoPort_MainIn",
                "main_in",
                AutomationPortDirection.Input,
                AutomationTransportMedium.SolidBelt,
                new Vector3(-2.10f, IndustrialItemVisuals.StandardConveyorSurfaceY, 0.18f),
                Vector3.left);
            AutomationPortNode.AttachTo(
                rootObj.transform,
                "AutoPort_MainOut",
                "main_out",
                AutomationPortDirection.Output,
                AutomationTransportMedium.SolidBelt,
                new Vector3(2.10f, IndustrialItemVisuals.StandardConveyorSurfaceY, 1.08f),
                Vector3.right);

            IndustrialInstrumentAnimator instAnim = rootObj.AddComponent<IndustrialInstrumentAnimator>();
            instAnim.BindFromManifestResource(
                "IndustrialRaft.Assets.chemical_electrolyzer_instruments.txt",
                visualRoot.transform,
                parts,
                node);
            node.instrumentAnimator = instAnim;

            int interactLayer = LayerMask.NameToLayer("RaycastInteractable");

            // 交互分区 A（右侧酸浸溶料槽、进料滑槽与中央电解主槽）—— 专司 E / Shift+E 投料（与取料区严格零重叠）
            GameObject inputZoneObj = new GameObject("ElecInputInteractZone");
            inputZoneObj.transform.SetParent(rootObj.transform, false);
            inputZoneObj.transform.localPosition = Vector3.zero;
            if (interactLayer >= 0)
            {
                inputZoneObj.layer = interactLayer;
            }
            FurnaceInteractZone inputZone = inputZoneObj.AddComponent<FurnaceInteractZone>();
            inputZone.ownerNode = node;
            inputZone.zoneMode = FurnaceInteractZoneMode.InputOnly;
            RaycastInteractable inputRaycast = inputZoneObj.AddComponent<RaycastInteractable>();
            inputRaycast.InitRaycastables();

            BoxCollider interactInputLeach = inputZoneObj.AddComponent<BoxCollider>();
            interactInputLeach.isTrigger = true;
            interactInputLeach.center = new Vector3(-1.38f, 1.24f, 0.08f);
            interactInputLeach.size = new Vector3(1.76f, 1.88f, 1.24f);

            BoxCollider interactInputBath = inputZoneObj.AddComponent<BoxCollider>();
            interactInputBath.isTrigger = true;
            interactInputBath.center = new Vector3(0.10f, 1.58f, -0.22f);
            interactInputBath.size = new Vector3(2.16f, 2.28f, 1.44f);

            // 交互分区 B（前置剥片工位与左侧 9 滚筒出料台）—— 专司 E 键领取成品（Z >= +0.63，与投料区零重叠）
            GameObject outputZoneObj = new GameObject("ElecOutputInteractZone");
            outputZoneObj.transform.SetParent(rootObj.transform, false);
            outputZoneObj.transform.localPosition = Vector3.zero;
            if (interactLayer >= 0)
            {
                outputZoneObj.layer = interactLayer;
            }
            FurnaceInteractZone outputZone = outputZoneObj.AddComponent<FurnaceInteractZone>();
            outputZone.ownerNode = node;
            outputZone.zoneMode = FurnaceInteractZoneMode.OutputOnly;
            RaycastInteractable outputRaycast = outputZoneObj.AddComponent<RaycastInteractable>();
            outputRaycast.InitRaycastables();

            BoxCollider interactOutputBay = outputZoneObj.AddComponent<BoxCollider>();
            interactOutputBay.isTrigger = true;
            interactOutputBay.center = new Vector3(0.86f, 0.92f, 1.12f);
            interactOutputBay.size = new Vector3(2.64f, 1.16f, 0.98f);

            node.interactTriggerObject = inputZoneObj;
            node.secondaryInteractTriggerObject = outputZoneObj;

            block.onoffColliders = new Collider[]
            {
                colBase, colLeachTank, colInletChute, colRectifier, colBathAndGantry, colScrubber, colStripper, colOutletBed, colConsole,
                interactInputLeach, interactInputBath, interactOutputBay
            };
            block.blockColliders = new BoxCollider[]
            {
                colBase, colLeachTank, colInletChute, colRectifier, colBathAndGantry, colScrubber, colStripper, colOutletBed, colConsole
            };

            OccupyingComponent occ = rootObj.GetComponent<OccupyingComponent>();
            if (occ != null)
            {
                occ.FindRenderers();
            }

            if (IndustrialRaftPlugin.Log != null)
            {
                IndustrialRaftPlugin.Log.LogInfo(string.Format(
                    "[IndustrialRaft] Built ChemicalElectrolyzer 3x3 prefab (template={0}, dpsType={1}, meshParts={2})",
                    template != null ? template.name : "none",
                    block.dpsType,
                    parts.Count));
            }

            return block;
        }
    }
}
