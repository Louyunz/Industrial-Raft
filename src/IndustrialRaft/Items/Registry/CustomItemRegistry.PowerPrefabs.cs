using System.Collections.Generic;
using IndustrialRaft.Compat;
using IndustrialRaft.Core;
using IndustrialRaft.Machines;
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

            Sprite icon = RuntimeServices.VisualDecorator.LoadItemIcon(PluginInfo.ItemNamePrototypeGenerator);
            item.settings_Inventory = new ItemInstance_Inventory(icon, "IR/Item/PrototypeGenerator", ResolveConfiguredStackSize(PluginInfo.ItemNamePrototypeGenerator));
            item.settings_Inventory.DisplayName = "工业原型电机";
            item.settings_Inventory.Description = "带实时运转动画的测试用工业建筑。放置后自动运转，按 E 启停，用工业扳手左键调速。";

            Item_Base templateItem;
            Block template = FindCleanPlaceableTemplate(allItems, out templateItem);
            if (templateItem != null)
            {
                RegisterPlacementTemplate(item.UniqueIndex, templateItem);
            }
            Block customPrefab = CreatePrototypeGeneratorPrefab(template, item, allItems);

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

            Sprite icon = RuntimeServices.VisualDecorator.LoadItemIcon(PluginInfo.ItemNamePowerCable);
            item.settings_Inventory = new ItemInstance_Inventory(icon, "IR/Item/PowerCable", ResolveConfiguredStackSize(PluginInfo.ItemNamePowerCable));
            item.settings_Inventory.DisplayName = "甲板电缆";
            item.settings_Inventory.Description = "固定在木筏甲板或墙面上的低矮工业电缆。支持水平、垂直跨层与贴墙自动拼接，仅在首尾、分支及连接处显示接线盒。";

            Item_Base floorTemplateItem;
            Block floorTemplate = FindCleanPlaceableTemplate(allItems, out floorTemplateItem);
            if (floorTemplateItem != null)
            {
                RegisterPlacementTemplate(item.UniqueIndex, floorTemplateItem);
            }
            Block floorPrefab = CreateDeckCablePrefab(floorTemplate, item, DPS.Floor, allItems);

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
                Block wallPrefab = CreateDeckCablePrefab(wallTemplate, item, DPS.Wall, allItems);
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

            Sprite icon = RuntimeServices.VisualDecorator.LoadItemIcon(PluginInfo.ItemNameBatteryBank);
            item.settings_Inventory = new ItemInstance_Inventory(icon, "IR/Item/BatteryBank", ResolveConfiguredStackSize(PluginInfo.ItemNameBatteryBank));
            item.settings_Inventory.DisplayName = "工业储电模块";
            item.settings_Inventory.Description = "容量 3600Wh 的电网储能电池组。发电盈余时自动蓄电、发电不足时自动放电补足；储存电量会随时间少量自放电。紧邻甲板电缆自动并网，按 E 切换工作模式。";

            Item_Base templateItem;
            Block template = FindCleanPlaceableTemplate(allItems, out templateItem);
            if (templateItem != null)
            {
                RegisterPlacementTemplate(item.UniqueIndex, templateItem);
            }
            Block customPrefab = CreateBatteryBankPrefab(template, item, allItems);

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

        private static Block CreateBatteryBankPrefab(Block template, Item_Base item, List<Item_Base> allItems)
        {
            PlaceableBlockPrefabContext ctx = CreateBasePlaceableBlockPrefab(
                template,
                item,
                "IR_Prefab_BatteryBank",
                DPS.Floor,
                true,
                false,
                Axis.Y,
                true);
            GameObject rootObj = ctx.RootObj;
            Block block = ctx.Block;

            BoxCollider mainCollider = AddSolidBoxCollider(
                rootObj.transform,
                "BatteryBankBodyCollider",
                new Vector3(0f, 0.38f, 0f),
                new Vector3(0.92f, 0.76f, 0.78f));

            AddOverlapBox(
                rootObj.transform,
                "BatteryBankOverlapBox",
                ctx.OverlapLayer,
                new Vector3(0f, 0.38f, 0f),
                new Vector3(0.92f, 0.76f, 0.78f));

            BatteryBankNode bankNode = rootObj.AddComponent<BatteryBankNode>();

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

            RuntimeServices.VisualDecorator.DecoratePrefab(item.UniqueIndex, rootObj, allItems);

            FinalizePlaceableBlockPrefab(
                block,
                new BoxCollider[] { mainCollider },
                new Collider[] { mainCollider, interactCol });

            return block;
        }

        private static Item_Base BuildCapacitorBankItem(List<Item_Base> allItems)
        {
            Item_Base item = ScriptableObject.CreateInstance<Item_Base>();
            item.name = PluginInfo.ItemNameCapacitorBank;
            item.Initialize(PluginInfo.ItemIndexCapacitorBank, PluginInfo.ItemNameCapacitorBank, 1);

            InitDefaultEmptySettings(item);

            Sprite icon = RuntimeServices.VisualDecorator.LoadItemIcon(PluginInfo.ItemNameCapacitorBank);
            item.settings_Inventory = new ItemInstance_Inventory(icon, "IR/Item/CapacitorBank", ResolveConfiguredStackSize(PluginInfo.ItemNameCapacitorBank));

            Item_Base templateItem;
            Block template = FindCleanPlaceableTemplate(allItems, out templateItem);
            if (templateItem != null)
            {
                RegisterPlacementTemplate(item.UniqueIndex, templateItem);
            }
            Block customPrefab = CreateCapacitorBankPrefab(template, item, allItems);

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

            item.settings_recipe = BuildConfiguredRecipe(allItems, PluginInfo.ItemNameCapacitorBank);
            return item;
        }

        private static Block CreateCapacitorBankPrefab(Block template, Item_Base item, List<Item_Base> allItems)
        {
            PlaceableBlockPrefabContext ctx = CreateBasePlaceableBlockPrefab(
                template,
                item,
                "IR_Prefab_CapacitorBank",
                DPS.Floor,
                true,
                false,
                Axis.Y,
                true);
            GameObject rootObj = ctx.RootObj;
            Block block = ctx.Block;

            BoxCollider mainCollider = AddSolidBoxCollider(
                rootObj.transform,
                "CapacitorBankBodyCollider",
                new Vector3(0f, 0.48f, 0f),
                new Vector3(0.92f, 0.96f, 0.78f));

            AddOverlapBox(
                rootObj.transform,
                "CapacitorBankOverlapBox",
                ctx.OverlapLayer,
                new Vector3(0f, 0.48f, 0f),
                new Vector3(0.92f, 0.96f, 0.78f));

            CapacitorBankNode capNode = rootObj.AddComponent<CapacitorBankNode>();

            RaycastInteractable raycast = rootObj.GetComponent<RaycastInteractable>();
            if (raycast == null)
            {
                raycast = rootObj.AddComponent<RaycastInteractable>();
            }
            raycast.InitRaycastables();

            GameObject interactObj = new GameObject("CapacitorBankInteractTrigger");
            interactObj.transform.SetParent(rootObj.transform, false);
            interactObj.transform.localPosition = Vector3.zero;
            int interactLayer = LayerMask.NameToLayer("RaycastInteractable");
            if (interactLayer >= 0)
            {
                interactObj.layer = interactLayer;
            }
            BoxCollider interactCol = interactObj.AddComponent<BoxCollider>();
            interactCol.isTrigger = true;
            interactCol.center = new Vector3(0f, 0.49f, 0f);
            interactCol.size = new Vector3(0.98f, 1.00f, 0.84f);
            RaycastInteractable_Redirect redirect = interactObj.AddComponent<RaycastInteractable_Redirect>();
            redirect.SetRaycastInteractableTarget(raycast);
            capNode.interactTriggerObject = interactObj;

            RuntimeServices.VisualDecorator.DecoratePrefab(item.UniqueIndex, rootObj, allItems);

            FinalizePlaceableBlockPrefab(
                block,
                new BoxCollider[] { mainCollider },
                new Collider[] { mainCollider, interactCol });

            return block;
        }

        private static Item_Base BuildIndustrialLampItem(List<Item_Base> allItems)
        {
            Item_Base item = ScriptableObject.CreateInstance<Item_Base>();
            item.name = PluginInfo.ItemNameIndustrialLamp;
            item.Initialize(PluginInfo.ItemIndexIndustrialLamp, PluginInfo.ItemNameIndustrialLamp, 1);

            InitDefaultEmptySettings(item);

            Sprite icon = RuntimeServices.VisualDecorator.LoadItemIcon(PluginInfo.ItemNameIndustrialLamp);
            item.settings_Inventory = new ItemInstance_Inventory(icon, "IR/Item/IndustrialLamp", ResolveConfiguredStackSize(PluginInfo.ItemNameIndustrialLamp));
            item.settings_Inventory.DisplayName = "航海工业电灯";
            item.settings_Inventory.Description = "废土航海风鹅颈搪瓷铁笼立灯（额定 15W）。紧邻甲板电缆自动并网，也可使用电缆连接头接入底座红/蓝接线柱；按 E 开关照明。";

            Item_Base templateItem;
            Block template = FindCleanPlaceableTemplate(allItems, out templateItem);
            if (templateItem != null)
            {
                RegisterPlacementTemplate(item.UniqueIndex, templateItem);
            }
            Block customPrefab = CreateIndustrialLampPrefab(template, item, allItems);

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

        private static Block CreateIndustrialLampPrefab(Block template, Item_Base item, List<Item_Base> allItems)
        {
            PlaceableBlockPrefabContext ctx = CreateBasePlaceableBlockPrefab(
                template,
                item,
                "IR_Prefab_IndustrialLamp",
                DPS.Floor,
                true,
                false,
                Axis.Y,
                true);
            GameObject rootObj = ctx.RootObj;
            Block block = ctx.Block;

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

            AddOverlapBox(
                rootObj.transform,
                "LampOverlapBox",
                ctx.OverlapLayer,
                new Vector3(0f, 0.28f, 0f),
                new Vector3(0.42f, 0.56f, 0.42f));

            IndustrialLampNode lampNode = rootObj.AddComponent<IndustrialLampNode>();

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

            RuntimeServices.VisualDecorator.DecoratePrefab(item.UniqueIndex, rootObj, allItems);

            FinalizePlaceableBlockPrefab(
                block,
                new BoxCollider[] { baseCol, poleCol },
                new Collider[] { baseCol, poleCol, interactCol });

            return block;
        }

        private static Item_Base BuildToolChargingStationItem(List<Item_Base> allItems)
        {
            Item_Base item = ScriptableObject.CreateInstance<Item_Base>();
            item.name = PluginInfo.ItemNameToolChargingStation;
            item.Initialize(PluginInfo.ItemIndexToolChargingStation, PluginInfo.ItemNameToolChargingStation, 1);

            InitDefaultEmptySettings(item);

            Sprite icon = RuntimeServices.VisualDecorator.LoadItemIcon(PluginInfo.ItemNameToolChargingStation);
            item.settings_Inventory = new ItemInstance_Inventory(icon, "IR/Item/ToolChargingStation", ResolveConfiguredStackSize(PluginInfo.ItemNameToolChargingStation));
            item.settings_Inventory.DisplayName = "工具充电站";
            item.settings_Inventory.Description = "电动工具专用磁感应充电台（充电功率 60W，充满自动 0W 待机）。紧邻甲板电缆自动并网，也可使用电缆连接头接入正面红/蓝接线柱；手持电动工具按 E 放入或取回。";

            Item_Base templateItem;
            Block template = FindCleanPlaceableTemplate(allItems, out templateItem);
            if (templateItem != null)
            {
                RegisterPlacementTemplate(item.UniqueIndex, templateItem);
            }
            Block customPrefab = CreateToolChargingStationPrefab(template, item, allItems);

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

        private static Block CreateToolChargingStationPrefab(Block template, Item_Base item, List<Item_Base> allItems)
        {
            PlaceableBlockPrefabContext ctx = CreateBasePlaceableBlockPrefab(
                template,
                item,
                "IR_Prefab_ToolChargingStation",
                DPS.Floor,
                true,
                false,
                Axis.Y,
                true);
            GameObject rootObj = ctx.RootObj;
            Block block = ctx.Block;

            BoxCollider mainCollider = AddSolidBoxCollider(
                rootObj.transform,
                "StationBodyCollider",
                new Vector3(0f, 0.54f, 0f),
                new Vector3(0.78f, 1.08f, 0.60f));

            AddOverlapBox(
                rootObj.transform,
                "StationOverlapBox",
                ctx.OverlapLayer,
                new Vector3(0f, 0.45f, 0f),
                new Vector3(0.74f, 0.90f, 0.56f));

            ToolChargingStationNode stationNode = rootObj.AddComponent<ToolChargingStationNode>();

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

            RuntimeServices.VisualDecorator.DecoratePrefab(item.UniqueIndex, rootObj, allItems);

            FinalizePlaceableBlockPrefab(
                block,
                new BoxCollider[] { mainCollider },
                new Collider[] { mainCollider, interactCol });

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

        private static Block CreateDeckCablePrefab(Block template, Item_Base item, DPS targetDps, List<Item_Base> allItems)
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
            block.snapsToQuads = (targetDps == DPS.Floor);
            block.isRotateable = false;
            block.canRotateFreely = false;
            block.dpsType = targetDps;

            int overlapLayer;
            StripTemplateColliders(rootObj, block, out overlapLayer);

            GameObject surfaceFrame = new GameObject("SurfaceFrame");
            surfaceFrame.transform.SetParent(rootObj.transform, false);
            surfaceFrame.transform.localPosition = Vector3.zero;
            surfaceFrame.transform.localRotation = (targetDps == DPS.Wall)
                ? GetSurfaceUpRotationForAxis(block.perpendicularAxis)
                : Quaternion.identity;

            EnsureFallbackStability(rootObj, block, surfaceFrame.transform);
            block.colliderPrefab = null;

            BoxCollider mainCollider = AddSolidBoxCollider(
                surfaceFrame.transform,
                "CableBodyCollider",
                new Vector3(0f, 0.019f, 0f),
                new Vector3(0.20f, 0.038f, 0.20f));

            AddOverlapBox(
                surfaceFrame.transform,
                "CableOverlapBox",
                overlapLayer,
                new Vector3(0f, 0.020f, 0f),
                new Vector3(0.20f, 0.040f, 0.20f));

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

            DeckCableNode cableNode = rootObj.AddComponent<DeckCableNode>();
            cableNode.surfaceFrame = surfaceFrame.transform;
            cableNode.interactTriggerObject = interactObj;

            RaycastInteractable cableRaycast = rootObj.GetComponent<RaycastInteractable>();
            if (cableRaycast == null)
            {
                cableRaycast = rootObj.AddComponent<RaycastInteractable>();
            }
            cableRaycast.InitRaycastables();

            RaycastInteractable_Redirect cableRedirect = interactObj.AddComponent<RaycastInteractable_Redirect>();
            cableRedirect.SetRaycastInteractableTarget(cableRaycast);

            RuntimeServices.VisualDecorator.DecoratePrefab(item.UniqueIndex, rootObj, allItems);

            FinalizePlaceableBlockPrefab(
                block,
                new BoxCollider[] { mainCollider },
                new Collider[] { mainCollider, interactCol });

            return block;
        }

        private static Block CreatePrototypeGeneratorPrefab(Block template, Item_Base item, List<Item_Base> allItems)
        {
            PlaceableBlockPrefabContext ctx = CreateBasePlaceableBlockPrefab(
                template,
                item,
                "IR_Prefab_PrototypeGenerator",
                DPS.Floor,
                true,
                false,
                Axis.Y,
                true);
            GameObject rootObj = ctx.RootObj;
            Block block = ctx.Block;

            BoxCollider mainCollider = AddSolidBoxCollider(
                rootObj.transform,
                "GeneratorBodyCollider",
                new Vector3(0f, 0.62f, 0f),
                new Vector3(1.10f, 1.24f, 1.10f));

            AddOverlapBox(
                rootObj.transform,
                "GeneratorOverlapBox",
                ctx.OverlapLayer,
                new Vector3(0f, 0.62f, 0f),
                new Vector3(1.10f, 1.24f, 1.10f));

            PrototypeGeneratorAnimator animator = rootObj.GetComponent<PrototypeGeneratorAnimator>();
            if (animator == null)
            {
                animator = rootObj.AddComponent<PrototypeGeneratorAnimator>();
            }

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

            RuntimeServices.VisualDecorator.DecoratePrefab(item.UniqueIndex, rootObj, allItems);

            FinalizePlaceableBlockPrefab(
                block,
                new BoxCollider[] { mainCollider },
                new Collider[] { mainCollider, interactCol });

            return block;
        }

        private static Item_Base BuildWindTurbineItem(List<Item_Base> allItems)
        {
            Item_Base item = ScriptableObject.CreateInstance<Item_Base>();
            item.name = PluginInfo.ItemNameWindTurbine;
            item.Initialize(PluginInfo.ItemIndexWindTurbine, PluginInfo.ItemNameWindTurbine, 1);

            InitDefaultEmptySettings(item);

            Sprite icon = RuntimeServices.VisualDecorator.LoadItemIcon(PluginInfo.ItemNameWindTurbine);
            item.settings_Inventory = new ItemInstance_Inventory(icon, "IR/Item/WindTurbine", ResolveConfiguredStackSize(PluginInfo.ItemNameWindTurbine));

            Item_Base templateItem;
            Block template = FindCleanPlaceableTemplate(allItems, out templateItem);
            if (templateItem != null)
            {
                RegisterPlacementTemplate(item.UniqueIndex, templateItem);
            }
            Block customPrefab = CreateWindTurbinePrefab(template, item, allItems);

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

            item.settings_recipe = BuildConfiguredRecipe(allItems, PluginInfo.ItemNameWindTurbine);
            return item;
        }

        private static Block CreateWindTurbinePrefab(Block template, Item_Base item, List<Item_Base> allItems)
        {
            PlaceableBlockPrefabContext ctx = CreateBasePlaceableBlockPrefab(
                template,
                item,
                "IR_Prefab_WindTurbine",
                DPS.Floor,
                true,
                false,
                Axis.Y,
                true);
            GameObject rootObj = ctx.RootObj;
            Block block = ctx.Block;

            BoxCollider mainCollider = AddSolidBoxCollider(
                rootObj.transform,
                "WindTurbineBodyCollider",
                new Vector3(0f, 1.30f, 0f),
                new Vector3(0.86f, 2.60f, 0.86f));

            AddOverlapBox(
                rootObj.transform,
                "WindTurbineOverlapBox",
                ctx.OverlapLayer,
                new Vector3(0f, 1.30f, 0f),
                new Vector3(0.86f, 2.60f, 0.86f));

            WindTurbineNode wtNode = rootObj.AddComponent<WindTurbineNode>();

            RaycastInteractable raycast = rootObj.GetComponent<RaycastInteractable>();
            if (raycast == null)
            {
                raycast = rootObj.AddComponent<RaycastInteractable>();
            }
            raycast.InitRaycastables();

            GameObject interactObj = new GameObject("WindTurbineInteractTrigger");
            interactObj.transform.SetParent(rootObj.transform, false);
            interactObj.transform.localPosition = Vector3.zero;
            int interactLayer = LayerMask.NameToLayer("RaycastInteractable");
            if (interactLayer >= 0)
            {
                interactObj.layer = interactLayer;
            }
            BoxCollider interactCol = interactObj.AddComponent<BoxCollider>();
            interactCol.isTrigger = true;
            interactCol.center = new Vector3(0f, 0.90f, 0f);
            interactCol.size = new Vector3(0.94f, 1.80f, 0.94f);
            RaycastInteractable_Redirect redirect = interactObj.AddComponent<RaycastInteractable_Redirect>();
            redirect.SetRaycastInteractableTarget(raycast);
            wtNode.interactTriggerObject = interactObj;

            RuntimeServices.VisualDecorator.DecoratePrefab(item.UniqueIndex, rootObj, allItems);

            FinalizePlaceableBlockPrefab(
                block,
                new BoxCollider[] { mainCollider },
                new Collider[] { mainCollider, interactCol });

            return block;
        }

        private static Item_Base BuildSolarPanelItem(List<Item_Base> allItems)
        {
            Item_Base item = ScriptableObject.CreateInstance<Item_Base>();
            item.name = PluginInfo.ItemNameSolarPanel;
            item.Initialize(PluginInfo.ItemIndexSolarPanel, PluginInfo.ItemNameSolarPanel, 1);

            InitDefaultEmptySettings(item);

            Sprite icon = RuntimeServices.VisualDecorator.LoadItemIcon(PluginInfo.ItemNameSolarPanel);
            item.settings_Inventory = new ItemInstance_Inventory(icon, "IR/Item/SolarPanel", ResolveConfiguredStackSize(PluginInfo.ItemNameSolarPanel));

            Item_Base templateItem;
            Block template = FindCleanPlaceableTemplate(allItems, out templateItem);
            if (templateItem != null)
            {
                RegisterPlacementTemplate(item.UniqueIndex, templateItem);
            }
            Block customPrefab = CreateSolarPanelPrefab(template, item, allItems);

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

            item.settings_recipe = BuildConfiguredRecipe(allItems, PluginInfo.ItemNameSolarPanel);
            return item;
        }

        private static Block CreateSolarPanelPrefab(Block template, Item_Base item, List<Item_Base> allItems)
        {
            PlaceableBlockPrefabContext ctx = CreateBasePlaceableBlockPrefab(
                template,
                item,
                "IR_Prefab_SolarPanel",
                DPS.Floor,
                true,
                false,
                Axis.Y,
                true);
            GameObject rootObj = ctx.RootObj;
            Block block = ctx.Block;

            BoxCollider mainCollider = AddSolidBoxCollider(
                rootObj.transform,
                "SolarPanelBodyCollider",
                new Vector3(0f, 0.40f, 0f),
                new Vector3(4.24f, 0.80f, 2.74f));

            AddOverlapBox(
                rootObj.transform,
                "SolarPanelOverlapBox",
                ctx.OverlapLayer,
                new Vector3(0f, 1.15f, 0f),
                new Vector3(4.28f, 2.30f, 2.78f));

            SolarPanelNode spNode = rootObj.AddComponent<SolarPanelNode>();

            RaycastInteractable raycast = rootObj.GetComponent<RaycastInteractable>();
            if (raycast == null)
            {
                raycast = rootObj.AddComponent<RaycastInteractable>();
            }
            raycast.InitRaycastables();

            GameObject interactObj = new GameObject("SolarPanelInteractTrigger");
            interactObj.transform.SetParent(rootObj.transform, false);
            interactObj.transform.localPosition = Vector3.zero;
            int interactLayer = LayerMask.NameToLayer("RaycastInteractable");
            if (interactLayer >= 0)
            {
                interactObj.layer = interactLayer;
            }
            BoxCollider interactCol = interactObj.AddComponent<BoxCollider>();
            interactCol.isTrigger = true;
            interactCol.center = new Vector3(0f, 0.55f, 0.15f);
            interactCol.size = new Vector3(4.30f, 1.20f, 2.86f);
            RaycastInteractable_Redirect redirect = interactObj.AddComponent<RaycastInteractable_Redirect>();
            redirect.SetRaycastInteractableTarget(raycast);
            spNode.interactTriggerObject = interactObj;

            RuntimeServices.VisualDecorator.DecoratePrefab(item.UniqueIndex, rootObj, allItems);

            FinalizePlaceableBlockPrefab(
                block,
                new BoxCollider[] { mainCollider },
                new Collider[] { mainCollider, interactCol });

            return block;
        }

        private static Item_Base BuildBiofuelTurbineItem(List<Item_Base> allItems)
        {
            Item_Base item = ScriptableObject.CreateInstance<Item_Base>();
            item.name = PluginInfo.ItemNameBiofuelTurbine;
            item.Initialize(PluginInfo.ItemIndexBiofuelTurbine, PluginInfo.ItemNameBiofuelTurbine, 1);

            InitDefaultEmptySettings(item);

            Sprite icon = RuntimeServices.VisualDecorator.LoadItemIcon(PluginInfo.ItemNameBiofuelTurbine);
            item.settings_Inventory = new ItemInstance_Inventory(icon, "IR/Item/BiofuelTurbine", ResolveConfiguredStackSize(PluginInfo.ItemNameBiofuelTurbine));

            Item_Base templateItem;
            Block template = FindCleanPlaceableTemplate(allItems, out templateItem);
            if (templateItem != null)
            {
                RegisterPlacementTemplate(item.UniqueIndex, templateItem);
            }
            Block customPrefab = CreateBiofuelTurbinePrefab(template, item, allItems);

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

            item.settings_recipe = BuildConfiguredRecipe(allItems, PluginInfo.ItemNameBiofuelTurbine);
            return item;
        }

        private static Block CreateBiofuelTurbinePrefab(Block template, Item_Base item, List<Item_Base> allItems)
        {
            PlaceableBlockPrefabContext ctx = CreateBasePlaceableBlockPrefab(
                template,
                item,
                "IR_Prefab_BiofuelTurbine",
                DPS.Floor,
                true,
                false,
                Axis.Y,
                true);
            GameObject rootObj = ctx.RootObj;
            Block block = ctx.Block;

            BoxCollider mainCollider = AddSolidBoxCollider(
                rootObj.transform,
                "BiofuelTurbineBodyCollider",
                new Vector3(0f, 0.86f, 0f),
                new Vector3(4.24f, 1.72f, 2.74f));

            AddOverlapBox(
                rootObj.transform,
                "BiofuelTurbineOverlapBox",
                ctx.OverlapLayer,
                new Vector3(0f, 1.15f, 0f),
                new Vector3(4.28f, 2.30f, 2.78f));

            BiofuelTurbineNode btNode = rootObj.AddComponent<BiofuelTurbineNode>();

            AutomationPortNode.AttachTo(
                rootObj.transform,
                "AutoPort_FuelIn",
                "fuel_in",
                AutomationPortDirection.Input,
                AutomationTransportMedium.SolidBelt,
                new Vector3(-1.50f, IndustrialItemVisuals.StandardConveyorSurfaceY, -1.36f),
                Vector3.back);

            AutomationPortNode.AttachTo(
                rootObj.transform,
                "AutoPort_BiofuelPipeIn",
                "biofuel_pipe_in",
                AutomationPortDirection.Input,
                AutomationTransportMedium.FluidPipe,
                new Vector3(0f, 0.14f, -1.50f),
                Vector3.back);

            RaycastInteractable raycast = rootObj.GetComponent<RaycastInteractable>();
            if (raycast == null)
            {
                raycast = rootObj.AddComponent<RaycastInteractable>();
            }
            raycast.InitRaycastables();

            GameObject interactObj = new GameObject("BiofuelTurbineInteractTrigger");
            interactObj.transform.SetParent(rootObj.transform, false);
            interactObj.transform.localPosition = Vector3.zero;
            int interactLayer = LayerMask.NameToLayer("RaycastInteractable");
            if (interactLayer >= 0)
            {
                interactObj.layer = interactLayer;
            }
            BoxCollider interactCol = interactObj.AddComponent<BoxCollider>();
            interactCol.isTrigger = true;
            interactCol.center = new Vector3(0f, 0.90f, 0.10f);
            interactCol.size = new Vector3(4.30f, 1.85f, 2.86f);
            RaycastInteractable_Redirect redirect = interactObj.AddComponent<RaycastInteractable_Redirect>();
            redirect.SetRaycastInteractableTarget(raycast);
            btNode.interactTriggerObject = interactObj;

            RuntimeServices.VisualDecorator.DecoratePrefab(item.UniqueIndex, rootObj, allItems);

            FinalizePlaceableBlockPrefab(
                block,
                new BoxCollider[] { mainCollider },
                new Collider[] { mainCollider, interactCol });

            return block;
        }
    }
}
