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
        private static Item_Base BuildPrototypeGeneratorItem(List<Item_Base> allItems)
        {
            Item_Base item = ScriptableObject.CreateInstance<Item_Base>();
            item.name = PluginInfo.ItemNamePrototypeGenerator;
            item.Initialize(PluginInfo.ItemIndexPrototypeGenerator, PluginInfo.ItemNamePrototypeGenerator, 1);

            InitDefaultEmptySettings(item);

            Sprite icon = ProceduralAssetFactory.LoadItemIcon(PluginInfo.ItemNamePrototypeGenerator);
            item.settings_Inventory = new ItemInstance_Inventory(icon, "IR/Item/PrototypeGenerator", ResolveConfiguredStackSize(PluginInfo.ItemNamePrototypeGenerator));
            item.settings_Inventory.DisplayName = "工业原型电机";
            item.settings_Inventory.Description = "带实时运转动画的测试用工业建筑。放置后自动运转，按 E 启停，用工业扳手左键调速。";

            Item_Base templateItem;
            Block template = FindCleanPlaceableTemplate(allItems, out templateItem);
            if (templateItem != null)
            {
                RegisterPlacementTemplate(item.UniqueIndex, templateItem);
            }
            Block customPrefab = CreatePrototypeGeneratorPrefab(template, item);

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

            item.settings_recipe = BuildConfiguredRecipe(allItems, PluginInfo.ItemNamePrototypeGenerator);

            return item;
        }

        private static Item_Base BuildPowerCableItem(List<Item_Base> allItems)
        {
            Item_Base item = ScriptableObject.CreateInstance<Item_Base>();
            item.name = PluginInfo.ItemNamePowerCable;
            item.Initialize(PluginInfo.ItemIndexPowerCable, PluginInfo.ItemNamePowerCable, 1);

            InitDefaultEmptySettings(item);

            Sprite icon = ProceduralAssetFactory.LoadItemIcon(PluginInfo.ItemNamePowerCable);
            item.settings_Inventory = new ItemInstance_Inventory(icon, "IR/Item/PowerCable", ResolveConfiguredStackSize(PluginInfo.ItemNamePowerCable));
            item.settings_Inventory.DisplayName = "甲板电缆";
            item.settings_Inventory.Description = "固定在木筏甲板或墙面上的低矮工业电缆。支持水平、垂直跨层与贴墙自动拼接，仅在首尾、分支及连接处显示接线盒。";

            Item_Base floorTemplateItem;
            Block floorTemplate = FindCleanPlaceableTemplate(allItems, out floorTemplateItem);
            if (floorTemplateItem != null)
            {
                RegisterPlacementTemplate(item.UniqueIndex, floorTemplateItem);
            }
            Block floorPrefab = CreateDeckCablePrefab(floorTemplate, item, DPS.Floor);

            List<Block> cablePrefabs = new List<Block>();
            cablePrefabs.Add(floorPrefab);

            Item_Base wallTemplateItem;
            Block wallTemplate = FindWallPlaceableTemplate(allItems, out wallTemplateItem);
            if (wallTemplate != null)
            {
                if (wallTemplateItem != null)
                {
                    RegisterPlacementTemplate(item.UniqueIndex, wallTemplateItem);
                }
                Block wallPrefab = CreateDeckCablePrefab(wallTemplate, item, DPS.Wall);
                cablePrefabs.Add(wallPrefab);
            }

            item.settings_buildable = new ItemInstance_Buildable(floorPrefab, true, true, false);
            if (GameReflection.BuildableBlockPrefabs != null && cablePrefabs.Count > 1)
            {
                GameReflection.BuildableBlockPrefabs.SetValue(item.settings_buildable, cablePrefabs.ToArray());
            }

            item.settings_usable = new ItemInstance_Usable(
                "LMB",
                0.15f,
                0,
                true,
                false,
                PlayerAnimation.Index_1_Point,
                PlayerAnimation.None,
                false,
                false,
                false,
                string.Empty);

            item.settings_recipe = BuildConfiguredRecipe(allItems, PluginInfo.ItemNamePowerCable);

            return item;
        }


        private static Item_Base BuildBatteryBankItem(List<Item_Base> allItems)
        {
            Item_Base item = ScriptableObject.CreateInstance<Item_Base>();
            item.name = PluginInfo.ItemNameBatteryBank;
            item.Initialize(PluginInfo.ItemIndexBatteryBank, PluginInfo.ItemNameBatteryBank, 1);

            InitDefaultEmptySettings(item);

            Sprite icon = ProceduralAssetFactory.LoadItemIcon(PluginInfo.ItemNameBatteryBank);
            item.settings_Inventory = new ItemInstance_Inventory(icon, "IR/Item/BatteryBank", ResolveConfiguredStackSize(PluginInfo.ItemNameBatteryBank));
            item.settings_Inventory.DisplayName = "工业储电模块";
            item.settings_Inventory.Description = "容量 3600Wh 的电网储能电池组。发电盈余时自动蓄电、发电不足时自动放电补足；储存电量会随时间少量自放电。紧邻甲板电缆自动并网，按 E 切换工作模式。";

            Item_Base templateItem;
            Block template = FindCleanPlaceableTemplate(allItems, out templateItem);
            if (templateItem != null)
            {
                RegisterPlacementTemplate(item.UniqueIndex, templateItem);
            }
            Block customPrefab = CreateBatteryBankPrefab(template, item);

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

            item.settings_recipe = BuildConfiguredRecipe(allItems, PluginInfo.ItemNameBatteryBank);

            return item;
        }

        private static Block CreateBatteryBankPrefab(Block template, Item_Base item)
        {
            GameObject rootObj;
            Block block;

            if (template != null)
            {
                rootObj = UnityEngine.Object.Instantiate(template.gameObject, _prefabVault.transform);
                rootObj.name = "IR_Prefab_BatteryBank";
                block = rootObj.GetComponent<Block>();
                StripTemplateVisuals(rootObj);
            }
            else
            {
                rootObj = new GameObject("IR_Prefab_BatteryBank");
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
            block.rotateAmount = 90f;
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

            // 动态发光、端子与警示贴花材质不叠加 UV1 AO，保留原始 UV0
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
                visualRoot.transform,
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

            // 6. 与箱体严格贴合的物理碰撞体、重叠盒和交互触发器
            GameObject bodyColObj = new GameObject("BatteryBankBodyCollider");
            bodyColObj.transform.SetParent(rootObj.transform, false);
            bodyColObj.transform.localPosition = Vector3.zero;
            int blockLayer = LayerMask.NameToLayer("Block");
            if (blockLayer >= 0)
            {
                bodyColObj.layer = blockLayer;
            }
            BoxCollider mainCollider = bodyColObj.AddComponent<BoxCollider>();
            mainCollider.center = new Vector3(0f, 0.38f, 0f);
            mainCollider.size = new Vector3(0.92f, 0.76f, 0.78f);

            GameObject overlapObj = new GameObject("BatteryBankOverlapBox");
            overlapObj.transform.SetParent(rootObj.transform, false);
            overlapObj.transform.localPosition = Vector3.zero;
            overlapObj.layer = overlapLayer;
            BoxCollider overlapCol = overlapObj.AddComponent<BoxCollider>();
            overlapCol.isTrigger = true;
            overlapCol.center = new Vector3(0f, 0.38f, 0f);
            overlapCol.size = new Vector3(0.92f, 0.76f, 0.78f);
            overlapObj.AddComponent<AdvancedCollision>();

            BatteryBankNode bankNode = rootObj.AddComponent<BatteryBankNode>();
            bankNode.indicatorRenderer = statusLedRend;
            bankNode.chargeBarRenderers = chargeBarRenderers;

            RaycastInteractable raycast = rootObj.GetComponent<RaycastInteractable>();
            if (raycast == null)
            {
                raycast = rootObj.AddComponent<RaycastInteractable>();
            }
            raycast.InitRaycastables();

            GameObject interactObj = new GameObject("BatteryBankInteractTrigger");
            interactObj.transform.SetParent(rootObj.transform, false);
            interactObj.transform.localPosition = Vector3.zero;
            int interactLayer = LayerMask.NameToLayer("RaycastInteractable");
            if (interactLayer >= 0)
            {
                interactObj.layer = interactLayer;
            }
            BoxCollider interactCol = interactObj.AddComponent<BoxCollider>();
            interactCol.isTrigger = true;
            interactCol.center = new Vector3(0f, 0.40f, 0f);
            interactCol.size = new Vector3(0.98f, 0.82f, 0.84f);
            RaycastInteractable_Redirect redirect = interactObj.AddComponent<RaycastInteractable_Redirect>();
            redirect.SetRaycastInteractableTarget(raycast);
            bankNode.interactTriggerObject = interactObj;

            block.onoffColliders = new Collider[] { mainCollider, interactCol };
            block.blockColliders = new BoxCollider[] { mainCollider };

            OccupyingComponent occ = rootObj.GetComponent<OccupyingComponent>();
            if (occ != null)
            {
                occ.FindRenderers();
            }

            if (IndustrialRaftPlugin.Log != null)
            {
                IndustrialRaftPlugin.Log.LogInfo(string.Format(
                    "[IndustrialRaft] Built BatteryBank prefab (template={0}, dpsType={1})",
                    template != null ? template.name : "none",
                    block.dpsType));
            }

            return block;
        }

        private static Item_Base BuildIndustrialLampItem(List<Item_Base> allItems)
        {
            Item_Base item = ScriptableObject.CreateInstance<Item_Base>();
            item.name = PluginInfo.ItemNameIndustrialLamp;
            item.Initialize(PluginInfo.ItemIndexIndustrialLamp, PluginInfo.ItemNameIndustrialLamp, 1);

            InitDefaultEmptySettings(item);

            Sprite icon = ProceduralAssetFactory.LoadItemIcon(PluginInfo.ItemNameIndustrialLamp);
            item.settings_Inventory = new ItemInstance_Inventory(icon, "IR/Item/IndustrialLamp", ResolveConfiguredStackSize(PluginInfo.ItemNameIndustrialLamp));
            item.settings_Inventory.DisplayName = "航海工业电灯";
            item.settings_Inventory.Description = "废土航海风鹅颈搪瓷铁笼立灯（额定 15W）。紧邻甲板电缆自动并网，也可使用电缆连接头接入底座红/蓝接线柱；按 E 开关照明。";

            Item_Base templateItem;
            Block template = FindCleanPlaceableTemplate(allItems, out templateItem);
            if (templateItem != null)
            {
                RegisterPlacementTemplate(item.UniqueIndex, templateItem);
            }
            Block customPrefab = CreateIndustrialLampPrefab(template, item);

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

            item.settings_recipe = BuildConfiguredRecipe(allItems, PluginInfo.ItemNameIndustrialLamp);

            return item;
        }

        private static Block CreateIndustrialLampPrefab(Block template, Item_Base item)
        {
            GameObject rootObj;
            Block block;

            if (template != null)
            {
                rootObj = UnityEngine.Object.Instantiate(template.gameObject, _prefabVault.transform);
                rootObj.name = "IR_Prefab_IndustrialLamp";
                block = rootObj.GetComponent<Block>();
                StripTemplateVisuals(rootObj);
            }
            else
            {
                rootObj = new GameObject("IR_Prefab_IndustrialLamp");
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
            block.rotateAmount = 90f;
            block.dpsType = DPS.Floor;

            int overlapLayer;
            StripTemplateColliders(rootObj, block, out overlapLayer);
            EnsureFallbackStability(rootObj, block, rootObj.transform);
            block.colliderPrefab = null;

            // Blender OBJ 导出 forward_axis='-Z'，绕 Y 旋转 180° 使灯具正面、鹅颈与接线柱朝向 +Z
            GameObject visualRoot = new GameObject("VisualRoot");
            visualRoot.transform.SetParent(rootObj.transform, false);
            visualRoot.transform.localPosition = Vector3.zero;
            visualRoot.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);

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
                visualRoot.transform,
                matMap,
                matIron);

            // 暖金色爱迪生点光源（位于旋转后的灯泡中心 (0, 1.165, 0.205)）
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

            // 分段低干涉物理碰撞体（木底座 + 立柱），避免无形空气墙
            GameObject bodyColObj = new GameObject("LampBodyCollider");
            bodyColObj.transform.SetParent(rootObj.transform, false);
            bodyColObj.transform.localPosition = Vector3.zero;
            int blockLayer = LayerMask.NameToLayer("Block");
            if (blockLayer >= 0)
            {
                bodyColObj.layer = blockLayer;
            }
            BoxCollider baseCol = bodyColObj.AddComponent<BoxCollider>();
            baseCol.center = new Vector3(0f, 0.045f, 0f);
            baseCol.size = new Vector3(0.45f, 0.09f, 0.45f);

            BoxCollider poleCol = bodyColObj.AddComponent<BoxCollider>();
            poleCol.center = new Vector3(0f, 0.82f, -0.075f);
            poleCol.size = new Vector3(0.11f, 1.50f, 0.11f);

            GameObject overlapObj = new GameObject("LampOverlapBox");
            overlapObj.transform.SetParent(rootObj.transform, false);
            overlapObj.transform.localPosition = Vector3.zero;
            overlapObj.layer = overlapLayer;
            BoxCollider overlapCol = overlapObj.AddComponent<BoxCollider>();
            overlapCol.isTrigger = true;
            overlapCol.center = new Vector3(0f, 0.28f, 0f);
            overlapCol.size = new Vector3(0.42f, 0.56f, 0.42f);
            overlapObj.AddComponent<AdvancedCollision>();

            IndustrialLampNode lampNode = rootObj.AddComponent<IndustrialLampNode>();
            lampNode.pointLight = pointLight;
            Renderer tmpRend;
            if (parts.TryGetValue("Lamp_GlassBulb", out tmpRend)) lampNode.bulbRenderer = tmpRend;
            if (parts.TryGetValue("Lamp_Filament", out tmpRend)) lampNode.filamentRenderer = tmpRend;
            if (parts.TryGetValue("Lamp_EnamelShadeInner", out tmpRend)) lampNode.shadeInnerRenderer = tmpRend;
            if (parts.TryGetValue("Lamp_IndicatorLed", out tmpRend)) lampNode.indicatorRenderer = tmpRend;

            RaycastInteractable raycast = rootObj.GetComponent<RaycastInteractable>();
            if (raycast == null)
            {
                raycast = rootObj.AddComponent<RaycastInteractable>();
            }
            raycast.InitRaycastables();

            GameObject interactObj = new GameObject("LampInteractTrigger");
            interactObj.transform.SetParent(rootObj.transform, false);
            interactObj.transform.localPosition = Vector3.zero;
            int interactLayer = LayerMask.NameToLayer("RaycastInteractable");
            if (interactLayer >= 0)
            {
                interactObj.layer = interactLayer;
            }
            BoxCollider interactCol = interactObj.AddComponent<BoxCollider>();
            interactCol.isTrigger = true;
            interactCol.center = new Vector3(0f, 0.76f, 0.06f);
            interactCol.size = new Vector3(0.48f, 1.52f, 0.56f);
            RaycastInteractable_Redirect redirect = interactObj.AddComponent<RaycastInteractable_Redirect>();
            redirect.SetRaycastInteractableTarget(raycast);
            lampNode.interactTriggerObject = interactObj;

            block.onoffColliders = new Collider[] { baseCol, poleCol, interactCol };
            block.blockColliders = new BoxCollider[] { baseCol, poleCol };

            OccupyingComponent occ = rootObj.GetComponent<OccupyingComponent>();
            if (occ != null)
            {
                occ.FindRenderers();
            }

            if (IndustrialRaftPlugin.Log != null)
            {
                IndustrialRaftPlugin.Log.LogInfo(string.Format(
                    "[IndustrialRaft] Built IndustrialLamp prefab (template={0}, dpsType={1}, meshParts={2})",
                    template != null ? template.name : "none",
                    block.dpsType,
                    parts.Count));
            }

            return block;
        }

        private static Item_Base BuildToolChargingStationItem(List<Item_Base> allItems)
        {
            Item_Base item = ScriptableObject.CreateInstance<Item_Base>();
            item.name = PluginInfo.ItemNameToolChargingStation;
            item.Initialize(PluginInfo.ItemIndexToolChargingStation, PluginInfo.ItemNameToolChargingStation, 1);

            InitDefaultEmptySettings(item);

            Sprite icon = ProceduralAssetFactory.LoadItemIcon(PluginInfo.ItemNameToolChargingStation);
            item.settings_Inventory = new ItemInstance_Inventory(icon, "IR/Item/ToolChargingStation", ResolveConfiguredStackSize(PluginInfo.ItemNameToolChargingStation));
            item.settings_Inventory.DisplayName = "工具充电站";
            item.settings_Inventory.Description = "电动工具专用磁感应充电台（充电功率 60W，充满自动 0W 待机）。紧邻甲板电缆自动并网，也可使用电缆连接头接入正面红/蓝接线柱；手持电动工具按 E 放入或取回。";

            Item_Base templateItem;
            Block template = FindCleanPlaceableTemplate(allItems, out templateItem);
            if (templateItem != null)
            {
                RegisterPlacementTemplate(item.UniqueIndex, templateItem);
            }
            Block customPrefab = CreateToolChargingStationPrefab(template, item);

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

            item.settings_recipe = BuildConfiguredRecipe(allItems, PluginInfo.ItemNameToolChargingStation);

            return item;
        }

        private static Block CreateToolChargingStationPrefab(Block template, Item_Base item)
        {
            GameObject rootObj;
            Block block;

            if (template != null)
            {
                rootObj = UnityEngine.Object.Instantiate(template.gameObject, _prefabVault.transform);
                rootObj.name = "IR_Prefab_ToolChargingStation";
                block = rootObj.GetComponent<Block>();
                StripTemplateVisuals(rootObj);
            }
            else
            {
                rootObj = new GameObject("IR_Prefab_ToolChargingStation");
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
            block.rotateAmount = 90f;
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

            // 动态发光、端子与警示贴花材质不叠加 UV1 AO，保留原始 UV0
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
                visualRoot.transform,
                matMap,
                matIron,
                true);

            // 充电槽工具展示挂点（位于感应台面正上方）
            GameObject mountObj = new GameObject("DockedToolMount");
            mountObj.transform.SetParent(rootObj.transform, false);
            mountObj.transform.localPosition = new Vector3(0f, 0.86f, 0.05f);

            // 充电时的青色感应柔光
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

            GameObject bodyColObj = new GameObject("StationBodyCollider");
            bodyColObj.transform.SetParent(rootObj.transform, false);
            bodyColObj.transform.localPosition = Vector3.zero;
            int blockLayer = LayerMask.NameToLayer("Block");
            if (blockLayer >= 0)
            {
                bodyColObj.layer = blockLayer;
            }
            BoxCollider mainCollider = bodyColObj.AddComponent<BoxCollider>();
            mainCollider.center = new Vector3(0f, 0.54f, 0f);
            mainCollider.size = new Vector3(0.78f, 1.08f, 0.60f);

            GameObject overlapObj = new GameObject("StationOverlapBox");
            overlapObj.transform.SetParent(rootObj.transform, false);
            overlapObj.transform.localPosition = Vector3.zero;
            overlapObj.layer = overlapLayer;
            BoxCollider overlapCol = overlapObj.AddComponent<BoxCollider>();
            overlapCol.isTrigger = true;
            overlapCol.center = new Vector3(0f, 0.45f, 0f);
            overlapCol.size = new Vector3(0.74f, 0.90f, 0.56f);
            overlapObj.AddComponent<AdvancedCollision>();

            ToolChargingStationNode stationNode = rootObj.AddComponent<ToolChargingStationNode>();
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

            RaycastInteractable raycast = rootObj.GetComponent<RaycastInteractable>();
            if (raycast == null)
            {
                raycast = rootObj.AddComponent<RaycastInteractable>();
            }
            raycast.InitRaycastables();

            GameObject interactObj = new GameObject("StationInteractTrigger");
            interactObj.transform.SetParent(rootObj.transform, false);
            interactObj.transform.localPosition = Vector3.zero;
            int interactLayer = LayerMask.NameToLayer("RaycastInteractable");
            if (interactLayer >= 0)
            {
                interactObj.layer = interactLayer;
            }
            BoxCollider interactCol = interactObj.AddComponent<BoxCollider>();
            interactCol.isTrigger = true;
            interactCol.center = new Vector3(0f, 0.58f, 0.04f);
            interactCol.size = new Vector3(0.86f, 1.18f, 0.72f);
            RaycastInteractable_Redirect redirect = interactObj.AddComponent<RaycastInteractable_Redirect>();
            redirect.SetRaycastInteractableTarget(raycast);
            stationNode.interactTriggerObject = interactObj;

            block.onoffColliders = new Collider[] { mainCollider, interactCol };
            block.blockColliders = new BoxCollider[] { mainCollider };

            OccupyingComponent occ = rootObj.GetComponent<OccupyingComponent>();
            if (occ != null)
            {
                occ.FindRenderers();
            }

            if (IndustrialRaftPlugin.Log != null)
            {
                IndustrialRaftPlugin.Log.LogInfo(string.Format(
                    "[IndustrialRaft] Built ToolChargingStation prefab (template={0}, dpsType={1}, meshParts={2})",
                    template != null ? template.name : "none",
                    block.dpsType,
                    parts.Count));
            }

            return block;
        }

        private static Quaternion GetSurfaceUpRotationForAxis(Axis axis)
        {
            switch (axis)
            {
                case Axis.Y:
                    return Quaternion.identity;
                case Axis.NY:
                    return Quaternion.Euler(180f, 0f, 0f);
                case Axis.Z:
                    return Quaternion.FromToRotation(Vector3.up, Vector3.forward);
                case Axis.NZ:
                    return Quaternion.FromToRotation(Vector3.up, Vector3.back);
                case Axis.X:
                    return Quaternion.FromToRotation(Vector3.up, Vector3.right);
                case Axis.NX:
                    return Quaternion.FromToRotation(Vector3.up, Vector3.left);
                default:
                    return Quaternion.identity;
            }
        }

        private static Block CreateDeckCablePrefab(Block template, Item_Base item, DPS targetDps)
        {
            GameObject rootObj;
            Block block;

            if (template != null)
            {
                rootObj = UnityEngine.Object.Instantiate(template.gameObject, _prefabVault.transform);
                rootObj.name = targetDps == DPS.Wall ? "IR_Prefab_WallCable" : "IR_Prefab_DeckCable";
                block = rootObj.GetComponent<Block>();
                StripTemplateVisuals(rootObj);
            }
            else
            {
                rootObj = new GameObject(targetDps == DPS.Wall ? "IR_Prefab_WallCable" : "IR_Prefab_DeckCable");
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
            // 地板电缆吸附 1.5m 网格保持规整，墙面电缆保留自由定位便于沿墙走线
            block.snapsToQuads = (targetDps == DPS.Floor);
            block.isRotateable = false;
            block.canRotateFreely = false;
            block.dpsType = targetDps;

            int overlapLayer;
            StripTemplateColliders(rootObj, block, out overlapLayer);

            // 保持模板原有 perpendicularAxis（以免破坏 StableComponent / GizmoBox），用子级 SurfaceFrame 对齐表面法线
            GameObject surfaceFrame = new GameObject("SurfaceFrame");
            surfaceFrame.transform.SetParent(rootObj.transform, false);
            surfaceFrame.transform.localPosition = Vector3.zero;
            surfaceFrame.transform.localRotation = (targetDps == DPS.Wall)
                ? GetSurfaceUpRotationForAxis(block.perpendicularAxis)
                : Quaternion.identity;

            // 确保断绝原版小方桌 colliderPrefab 后依然保留有效稳定性检测
            EnsureFallbackStability(rootObj, block, surfaceFrame.transform);
            block.colliderPrefab = null;

            Material boxMat = ProceduralAssetFactory.CreateSolidMaterial("IR_DeckCable_Box", new Color(0.18f, 0.20f, 0.24f, 1f), 0.55f, 0.45f, Color.black);
            Material cableMat = ProceduralAssetFactory.CreateSolidMaterial("IR_DeckCable_Rubber", new Color(0.09f, 0.10f, 0.11f, 1f), 0.10f, 0.35f, Color.black);
            Material clampMat = ProceduralAssetFactory.CreateSolidMaterial("IR_DeckCable_Clamp", new Color(0.58f, 0.62f, 0.66f, 1f), 0.78f, 0.62f, Color.black);
            Material ledMat = ProceduralAssetFactory.CreateSolidMaterial("IR_DeckCable_Led", new Color(0.60f, 0.14f, 0.14f, 1f), 0.10f, 0.80f, new Color(0.25f, 0.05f, 0.05f, 1f));

            // 压低版接线盒（总高仅 3.8cm，紧贴表面，仅在首尾/分支/接有连接头时显示）
            GameObject junctionBoxRoot = new GameObject("JunctionBoxRoot");
            junctionBoxRoot.transform.SetParent(surfaceFrame.transform, false);
            junctionBoxRoot.transform.localPosition = Vector3.zero;

            CreateVisualPart("BaseFlange", PrimitiveType.Cube, junctionBoxRoot.transform,
                new Vector3(0f, 0.006f, 0f), new Vector3(0.21f, 0.012f, 0.21f), Quaternion.identity, clampMat);
            CreateVisualPart("JunctionBox", PrimitiveType.Cube, junctionBoxRoot.transform,
                new Vector3(0f, 0.022f, 0f), new Vector3(0.145f, 0.032f, 0.145f), Quaternion.identity, boxMat);
            CreateVisualPart("TopGland", PrimitiveType.Cylinder, junctionBoxRoot.transform,
                new Vector3(0f, 0.041f, 0f), new Vector3(0.046f, 0.008f, 0.046f), Quaternion.identity, cableMat);
            GameObject ledObj = CreateVisualPart("PowerIndicator", PrimitiveType.Cube, junctionBoxRoot.transform,
                new Vector3(0.042f, 0.040f, 0.042f), new Vector3(0.032f, 0.008f, 0.032f), Quaternion.identity, ledMat);

            // 90° 拐角紧凑圆角弯头（默认隐藏，在中间拐角处替代大方块接线盒）
            GameObject elbowJoint = CreateVisualPart("ElbowJoint", PrimitiveType.Sphere, surfaceFrame.transform,
                new Vector3(0f, DeckCableNode.CableCenterHeight, 0f),
                new Vector3(0.036f, 0.036f, 0.036f),
                Quaternion.identity,
                cableMat);
            elbowJoint.SetActive(false);

            // 1. 仅 3.8cm 高的 Block 层主碰撞体（精确控制 X 移除与物理高度，绝不把物品顶到半空）
            GameObject bodyColObj = new GameObject("CableBodyCollider");
            bodyColObj.transform.SetParent(surfaceFrame.transform, false);
            bodyColObj.transform.localPosition = Vector3.zero;
            int blockLayer = LayerMask.NameToLayer("Block");
            if (blockLayer >= 0)
            {
                bodyColObj.layer = blockLayer;
            }
            BoxCollider mainCollider = bodyColObj.AddComponent<BoxCollider>();
            mainCollider.center = new Vector3(0f, 0.019f, 0f);
            mainCollider.size = new Vector3(0.20f, 0.038f, 0.20f);

            // 2. 仅 4cm 高的放置重叠检测盒（替代模板原本近 1m 高的小方桌 AdvancedCollision）
            GameObject overlapObj = new GameObject("CableOverlapBox");
            overlapObj.transform.SetParent(surfaceFrame.transform, false);
            overlapObj.transform.localPosition = Vector3.zero;
            overlapObj.layer = overlapLayer;
            BoxCollider overlapCol = overlapObj.AddComponent<BoxCollider>();
            overlapCol.isTrigger = true;
            overlapCol.center = new Vector3(0f, 0.020f, 0f);
            overlapCol.size = new Vector3(0.20f, 0.040f, 0.20f);
            overlapObj.AddComponent<AdvancedCollision>();

            // 3. 仅 4.8cm 高的独立交互触发器（供电缆连接头射线瞄准）
            GameObject interactObj = new GameObject("CableInteractTrigger");
            interactObj.transform.SetParent(surfaceFrame.transform, false);
            interactObj.transform.localPosition = Vector3.zero;
            int interactLayer = LayerMask.NameToLayer("RaycastInteractable");
            if (interactLayer >= 0)
            {
                interactObj.layer = interactLayer;
            }
            BoxCollider interactCol = interactObj.AddComponent<BoxCollider>();
            interactCol.isTrigger = true;
            interactCol.center = new Vector3(0f, 0.024f, 0f);
            interactCol.size = new Vector3(0.24f, 0.048f, 0.24f);

            block.onoffColliders = new Collider[] { mainCollider, interactCol };
            block.blockColliders = new BoxCollider[] { mainCollider };

            DeckCableNode cableNode = rootObj.AddComponent<DeckCableNode>();
            cableNode.surfaceFrame = surfaceFrame.transform;
            cableNode.junctionBoxRoot = junctionBoxRoot;
            cableNode.elbowJoint = elbowJoint;
            cableNode.indicatorRenderer = ledObj.GetComponent<Renderer>();
            cableNode.interactTriggerObject = interactObj;

            RaycastInteractable cableRaycast = rootObj.GetComponent<RaycastInteractable>();
            if (cableRaycast == null)
            {
                cableRaycast = rootObj.AddComponent<RaycastInteractable>();
            }
            cableRaycast.InitRaycastables();

            RaycastInteractable_Redirect cableRedirect = interactObj.AddComponent<RaycastInteractable_Redirect>();
            cableRedirect.SetRaycastInteractableTarget(cableRaycast);

            OccupyingComponent occ = rootObj.GetComponent<OccupyingComponent>();
            if (occ != null)
            {
                occ.FindRenderers();
            }

            if (IndustrialRaftPlugin.Log != null)
            {
                IndustrialRaftPlugin.Log.LogInfo(string.Format(
                    "[IndustrialRaft] Built Cable prefab (dps={0}, template={1}, perpAxis={2})",
                    targetDps,
                    template != null ? template.name : "none",
                    block.perpendicularAxis));
            }

            return block;
        }

        private static Block CreatePrototypeGeneratorPrefab(Block template, Item_Base item)
        {
            GameObject rootObj;
            Block block;

            if (template != null)
            {
                rootObj = UnityEngine.Object.Instantiate(template.gameObject, _prefabVault.transform);
                rootObj.name = "IR_Prefab_PrototypeGenerator";
                block = rootObj.GetComponent<Block>();
                StripTemplateVisuals(rootObj);
            }
            else
            {
                rootObj = new GameObject("IR_Prefab_PrototypeGenerator");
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
            block.rotateAmount = 90f;
            // 必须设为 DPS.Floor，否则瞄准木筏地板/地基（DPS.Floor）时 GetBlockPrefab 会返回 null 导致虚影隐藏且无法放置
            block.dpsType = DPS.Floor;

            int genOverlapLayer;
            StripTemplateColliders(rootObj, block, out genOverlapLayer);
            EnsureFallbackStability(rootObj, block, rootObj.transform);
            block.colliderPrefab = null;

            // 构建工业原型电机多部件模型与动画节点
            GameObject visualRoot = new GameObject("VisualRoot");
            visualRoot.transform.SetParent(rootObj.transform, false);
            visualRoot.transform.localPosition = Vector3.zero;
            visualRoot.transform.localRotation = Quaternion.identity;

            // 混合双 UV 架构（UV0 = 512+ px/m 分材质真实 PBR 平铺 + UV1 = Cycles 接触 AO 叠加）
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

            // 动态指示灯、红蓝端子与高温警示牌不叠加 UV1 AO，保留原始 UV0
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
                visualRoot.transform,
                matMap,
                matIron,
                true);

            // 旋转飞轮枢轴（正面 +Z 处绕局部 Z 轴高速旋转）
            GameObject rotorPivot = new GameObject("RotorPivot");
            rotorPivot.transform.SetParent(visualRoot.transform, false);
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

            // 顶部往复活塞枢轴
            GameObject pistonPivot = new GameObject("PistonPivot");
            pistonPivot.transform.SetParent(visualRoot.transform, false);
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

            // 配置交互与主物理碰撞体（位于 Block 层，与电机本体尺寸一致）
            GameObject genBodyObj = new GameObject("GeneratorBodyCollider");
            genBodyObj.transform.SetParent(rootObj.transform, false);
            genBodyObj.transform.localPosition = Vector3.zero;
            int genBlockLayer = LayerMask.NameToLayer("Block");
            if (genBlockLayer >= 0)
            {
                genBodyObj.layer = genBlockLayer;
            }
            BoxCollider mainCollider = genBodyObj.AddComponent<BoxCollider>();
            mainCollider.center = new Vector3(0f, 0.62f, 0f);
            mainCollider.size = new Vector3(1.10f, 1.24f, 1.10f);

            GameObject genOverlapObj = new GameObject("GeneratorOverlapBox");
            genOverlapObj.transform.SetParent(rootObj.transform, false);
            genOverlapObj.transform.localPosition = Vector3.zero;
            genOverlapObj.layer = genOverlapLayer;
            BoxCollider genOverlapCol = genOverlapObj.AddComponent<BoxCollider>();
            genOverlapCol.isTrigger = true;
            genOverlapCol.center = new Vector3(0f, 0.62f, 0f);
            genOverlapCol.size = new Vector3(1.10f, 1.24f, 1.10f);
            genOverlapObj.AddComponent<AdvancedCollision>();

            // 挂载动画与射线交互组件
            PrototypeGeneratorAnimator animator = rootObj.GetComponent<PrototypeGeneratorAnimator>();
            if (animator == null)
            {
                animator = rootObj.AddComponent<PrototypeGeneratorAnimator>();
            }
            animator.rotorTransform = rotorPivot.transform;
            animator.pistonTransform = pistonPivot.transform;
            animator.indicatorRenderer = statusLedRend;

            AutomationPortNode.AttachTo(
                rootObj.transform,
                "AutoPort_FuelIn",
                "fuel_in",
                AutomationPortDirection.Input,
                AutomationTransportMedium.SolidBelt,
                new Vector3(0f, IndustrialItemVisuals.StandardConveyorSurfaceY, -0.58f),
                Vector3.back);

            RaycastInteractable raycast = rootObj.GetComponent<RaycastInteractable>();
            if (raycast == null)
            {
                raycast = rootObj.AddComponent<RaycastInteractable>();
            }
            raycast.InitRaycastables();

            // 创建位于 RaycastInteractable 层的独立交互碰撞体，确保 Helper.FindInteractable 能稳定命中
            GameObject interactObj = new GameObject("InteractTrigger");
            interactObj.transform.SetParent(rootObj.transform, false);
            interactObj.transform.localPosition = Vector3.zero;
            interactObj.transform.localRotation = Quaternion.identity;
            int interactLayer = LayerMask.NameToLayer("RaycastInteractable");
            if (interactLayer >= 0)
            {
                interactObj.layer = interactLayer;
            }
            BoxCollider interactCol = interactObj.AddComponent<BoxCollider>();
            interactCol.isTrigger = true;
            interactCol.center = new Vector3(0f, 0.62f, 0f);
            interactCol.size = new Vector3(1.16f, 1.30f, 1.16f);
            RaycastInteractable_Redirect redirect = interactObj.AddComponent<RaycastInteractable_Redirect>();
            redirect.SetRaycastInteractableTarget(raycast);
            animator.interactTriggerObject = interactObj;

            block.onoffColliders = new Collider[] { mainCollider, interactCol };
            block.blockColliders = new BoxCollider[] { mainCollider };

            OccupyingComponent occ = rootObj.GetComponent<OccupyingComponent>();
            if (occ != null)
            {
                occ.FindRenderers();
            }

            if (IndustrialRaftPlugin.Log != null)
            {
                IndustrialRaftPlugin.Log.LogInfo(string.Format(
                    "[IndustrialRaft] Built PrototypeGenerator prefab (template={0}, dpsType={1}, renderers={2})",
                    template != null ? template.name : "none",
                    block.dpsType,
                    occ != null && occ.renderers != null ? occ.renderers.Length : 0));
            }

            return block;
        }
    }
}
