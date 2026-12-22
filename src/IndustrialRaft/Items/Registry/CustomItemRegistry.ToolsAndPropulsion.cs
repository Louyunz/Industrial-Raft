using System.Collections.Generic;
using IndustrialRaft.Core;
using IndustrialRaft.Machines;
using UnityEngine;

namespace IndustrialRaft.Items
{
    public static partial class CustomItemRegistry
    {
        private static Item_Base BuildWrenchItem(List<Item_Base> allItems)
        {
            Item_Base item = ScriptableObject.CreateInstance<Item_Base>();
            item.name = PluginInfo.ItemNameWrench;
            item.Initialize(PluginInfo.ItemIndexWrench, PluginInfo.ItemNameWrench, 1);

            InitDefaultEmptySettings(item);

            Sprite icon = RuntimeServices.VisualDecorator.LoadItemIcon(PluginInfo.ItemNameWrench);
            item.settings_Inventory = new ItemInstance_Inventory(icon, "IR/Item/IndustrialWrench", ResolveConfiguredStackSize(PluginInfo.ItemNameWrench));
            item.settings_Inventory.DisplayName = "工业扳手";
            item.settings_Inventory.Description = "工业化基础工具。手持后对准工业机器左键可切换转速挡位与启停。";

            item.settings_usable = new ItemInstance_Usable(
                "LMB",
                0.35f,
                0,
                true,
                false,
                PlayerAnimation.Index_4_HammerAxe,
                PlayerAnimation.Trigger_ItemHitTrigger,
                false,
                false,
                false,
                "ItemHitTrigger");

            item.settings_recipe = BuildConfiguredRecipe(allItems, PluginInfo.ItemNameWrench);

            return item;
        }

        private static Item_Base BuildMultimeterItem(List<Item_Base> allItems)
        {
            Item_Base item = ScriptableObject.CreateInstance<Item_Base>();
            item.name = PluginInfo.ItemNameMultimeter;
            item.Initialize(PluginInfo.ItemIndexMultimeter, PluginInfo.ItemNameMultimeter, 1);

            InitDefaultEmptySettings(item);

            Sprite icon = RuntimeServices.VisualDecorator.LoadItemIcon(PluginInfo.ItemNameMultimeter);
            item.settings_Inventory = new ItemInstance_Inventory(icon, "IR/Item/Multimeter", ResolveConfiguredStackSize(PluginInfo.ItemNameMultimeter));
            item.settings_Inventory.DisplayName = "万用表";
            item.settings_Inventory.Description = "工业线路检测仪。手持对准电缆、飞线或供电设备按左键，即可查看当前线路的发电与负载情况。";

            item.settings_usable = new ItemInstance_Usable(
                "LMB",
                0.22f,
                0,
                true,
                false,
                PlayerAnimation.Index_32_MetalDetector,
                PlayerAnimation.None,
                false,
                false,
                false,
                string.Empty);

            item.settings_recipe = BuildConfiguredRecipe(allItems, PluginInfo.ItemNameMultimeter);

            return item;
        }

        private static Item_Base BuildCableConnectorItem(List<Item_Base> allItems)
        {
            Item_Base item = ScriptableObject.CreateInstance<Item_Base>();
            item.name = PluginInfo.ItemNameCableConnector;
            item.Initialize(PluginInfo.ItemIndexCableConnector, PluginInfo.ItemNameCableConnector, 1);

            InitDefaultEmptySettings(item);

            Sprite icon = RuntimeServices.VisualDecorator.LoadItemIcon(PluginInfo.ItemNameCableConnector);
            item.settings_Inventory = new ItemInstance_Inventory(icon, "IR/Item/CableConnector", ResolveConfiguredStackSize(PluginInfo.ItemNameCableConnector));
            item.settings_Inventory.DisplayName = "电缆连接头";
            item.settings_Inventory.Description = "按 E 放入原版设备电池槽即可就近并网，对准已安装的连接头按左键可直接拉线连接远处电缆。";

            item.settings_usable = new ItemInstance_Usable(
                "LMB",
                0.25f,
                0,
                true,
                false,
                PlayerAnimation.Index_5_HoldItem,
                PlayerAnimation.None,
                false,
                false,
                false,
                string.Empty);

            item.settings_recipe = BuildConfiguredRecipe(allItems, PluginInfo.ItemNameCableConnector);

            return item;
        }

        private static Item_Base BuildElectricEngineItem(List<Item_Base> allItems)
        {
            Item_Base item = ScriptableObject.CreateInstance<Item_Base>();
            item.name = PluginInfo.ItemNameElectricEngine;
            item.Initialize(PluginInfo.ItemIndexElectricEngine, PluginInfo.ItemNameElectricEngine, 1);

            InitDefaultEmptySettings(item);

            Sprite icon = RuntimeServices.VisualDecorator.LoadItemIcon(PluginInfo.ItemNameElectricEngine);
            item.settings_Inventory = new ItemInstance_Inventory(icon, "IR/Item/ElectricEngine", ResolveConfiguredStackSize(PluginInfo.ItemNameElectricEngine));
            item.settings_Inventory.DisplayName = "重型电动推进引擎";
            item.settings_Inventory.Description = "3x3 甲板中央大明轮电动船用引擎（额定 180W，承重 250 地基）。接入电网后按 E 启停，按 R 或扳手左键切换前进/倒船，可与原版引擎叠加推力。";

            Item_Base templateItem;
            Block template = FindCleanPlaceableTemplate(allItems, out templateItem);
            if (templateItem != null)
            {
                RegisterPlacementTemplate(item.UniqueIndex, templateItem);
            }
            Block customPrefab = CreateElectricEnginePrefab(template, item, allItems);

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

            item.settings_recipe = BuildConfiguredRecipe(allItems, PluginInfo.ItemNameElectricEngine);

            return item;
        }

        private static Block CreateElectricEnginePrefab(Block template, Item_Base item, List<Item_Base> allItems)
        {
            PlaceableBlockPrefabContext ctx = CreateBasePlaceableBlockPrefab(
                template,
                item,
                "IR_Prefab_ElectricEngine",
                DPS.Floor,
                true,
                false,
                Axis.Y,
                true);
            GameObject rootObj = ctx.RootObj;
            Block block = ctx.Block;

            // 分段低干涉物理碰撞体（左/右电机舱、前/后甲板桥、中央明轮罩）
            GameObject bodyColObj = new GameObject("EngineBodyCollider");
            bodyColObj.transform.SetParent(rootObj.transform, false);
            bodyColObj.transform.localPosition = ElectricEngineNode.CenterLocalOffset;
            int blockLayer = LayerMask.NameToLayer("Block");
            if (blockLayer >= 0)
            {
                bodyColObj.layer = blockLayer;
            }

            BoxCollider leftPodCol = bodyColObj.AddComponent<BoxCollider>();
            leftPodCol.center = new Vector3(-1.62f, 0.56f, 0f);
            leftPodCol.size = new Vector3(1.06f, 1.12f, 4.30f);

            BoxCollider rightPodCol = bodyColObj.AddComponent<BoxCollider>();
            rightPodCol.center = new Vector3(1.62f, 0.56f, 0f);
            rightPodCol.size = new Vector3(1.06f, 1.12f, 4.30f);

            BoxCollider foreBridgeCol = bodyColObj.AddComponent<BoxCollider>();
            foreBridgeCol.center = new Vector3(0f, 0.14f, 1.72f);
            foreBridgeCol.size = new Vector3(2.20f, 0.28f, 0.96f);

            BoxCollider aftBridgeCol = bodyColObj.AddComponent<BoxCollider>();
            aftBridgeCol.center = new Vector3(0f, 0.14f, -1.72f);
            aftBridgeCol.size = new Vector3(2.20f, 0.28f, 0.96f);

            BoxCollider wheelGuardCol = bodyColObj.AddComponent<BoxCollider>();
            wheelGuardCol.center = new Vector3(0f, 0.88f, 0f);
            wheelGuardCol.size = new Vector3(1.96f, 1.30f, 1.96f);

            GameObject overlapObj = new GameObject("EngineOverlapBox");
            overlapObj.transform.SetParent(rootObj.transform, false);
            overlapObj.transform.localPosition = ElectricEngineNode.CenterLocalOffset;
            overlapObj.layer = ctx.OverlapLayer;
            BoxCollider overlapCol = overlapObj.AddComponent<BoxCollider>();
            overlapCol.isTrigger = true;
            overlapCol.center = new Vector3(0f, 0.55f, 0f);
            overlapCol.size = new Vector3(4.10f, 1.10f, 4.10f);
            overlapObj.AddComponent<AdvancedCollision>();

            ElectricEngineNode engineNode = rootObj.AddComponent<ElectricEngineNode>();

            RaycastInteractable raycast = rootObj.GetComponent<RaycastInteractable>();
            if (raycast == null)
            {
                raycast = rootObj.AddComponent<RaycastInteractable>();
            }
            raycast.InitRaycastables();

            GameObject interactObj = new GameObject("EngineInteractTrigger");
            interactObj.transform.SetParent(rootObj.transform, false);
            interactObj.transform.localPosition = ElectricEngineNode.CenterLocalOffset;
            int interactLayer = LayerMask.NameToLayer("RaycastInteractable");
            if (interactLayer >= 0)
            {
                interactObj.layer = interactLayer;
            }
            BoxCollider interactCol = interactObj.AddComponent<BoxCollider>();
            interactCol.isTrigger = true;
            interactCol.center = new Vector3(0f, 0.85f, 0f);
            interactCol.size = new Vector3(4.35f, 1.70f, 4.35f);
            RaycastInteractable_Redirect redirect = interactObj.AddComponent<RaycastInteractable_Redirect>();
            redirect.SetRaycastInteractableTarget(raycast);
            engineNode.interactTriggerObject = interactObj;

            RuntimeServices.VisualDecorator.DecoratePrefab(item.UniqueIndex, rootObj, allItems);

            FinalizePlaceableBlockPrefab(
                block,
                new BoxCollider[] { leftPodCol, rightPodCol, foreBridgeCol, aftBridgeCol, wheelGuardCol },
                new Collider[] { leftPodCol, rightPodCol, foreBridgeCol, aftBridgeCol, wheelGuardCol, interactCol });

            return block;
        }
    }
}
