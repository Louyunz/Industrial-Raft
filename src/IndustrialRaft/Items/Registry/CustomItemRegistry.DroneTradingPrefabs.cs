using System.Collections.Generic;
using IndustrialRaft.Core;
using IndustrialRaft.Machines;
using IndustrialRaft.Systems.Logistics;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Items
{
    public static partial class CustomItemRegistry
    {
        private static Item_Base BuildTrashCompactorItem(List<Item_Base> allItems)
        {
            Item_Base item = ScriptableObject.CreateInstance<Item_Base>();
            item.name = PluginInfo.ItemNameTrashCompactor;
            item.Initialize(PluginInfo.ItemIndexTrashCompactor, PluginInfo.ItemNameTrashCompactor, 1);

            InitDefaultEmptySettings(item);

            Sprite icon = RuntimeServices.VisualDecorator.LoadItemIcon(PluginInfo.ItemNameTrashCompactor);
            item.settings_Inventory = new ItemInstance_Inventory(
                icon,
                "IR/Item/TrashCompactor",
                ResolveConfiguredStackSize(PluginInfo.ItemNameTrashCompactor));
            item.settings_Inventory.DisplayName = LocalizationStore.T("item.trash_compactor.name");
            item.settings_Inventory.Description = LocalizationStore.T("item.trash_compactor.desc");

            Item_Base templateItem;
            Block template = FindCleanPlaceableTemplate(allItems, out templateItem);
            if (templateItem != null)
            {
                RegisterPlacementTemplate(item.UniqueIndex, templateItem);
            }
            Block customPrefab = CreateTrashCompactorPrefab(template, item, allItems);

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

            item.settings_recipe = BuildConfiguredRecipe(allItems, PluginInfo.ItemNameTrashCompactor);
            return item;
        }

        private static Block CreateTrashCompactorPrefab(Block template, Item_Base item, List<Item_Base> allItems)
        {
            PlaceableBlockPrefabContext ctx = CreateBasePlaceableBlockPrefab(
                template,
                item,
                "IR_Prefab_TrashCompactor",
                DPS.Floor,
                true,
                false,
                Axis.Y,
                true);
            GameObject rootObj = ctx.RootObj;
            Block block = ctx.Block;
            block.snapsToQuads = true;

            // 2×3 (宽 3.0m × 深 4.5m) 主体碰撞盒：底面抬高至 Y >= 0.14m，允许 0.04m 甲板电缆无碰撞共位
            BoxCollider mainCol = AddSolidBoxCollider(
                rootObj.transform,
                "CompactorBodyCollider",
                new Vector3(0f, 1.14f, 0f),
                new Vector3(2.68f, 2.00f, 4.18f));

            AddOverlapBox(
                rootObj.transform,
                "CompactorOverlapBox",
                ctx.OverlapLayer,
                new Vector3(0f, 1.14f, 0f),
                new Vector3(2.74f, 2.00f, 4.24f));

            TrashCompactorNode node = rootObj.AddComponent<TrashCompactorNode>();

            // 后置 -Z 传送带输入端口（Y=0.65m）与前置 +Z 传送带输出端口（Y=0.65m）
            AutomationPortNode.AttachTo(
                rootObj.transform,
                "AutoPort_TrashIn",
                "main_in",
                AutomationPortDirection.Input,
                AutomationTransportMedium.SolidBelt,
                new Vector3(0f, IndustrialItemVisuals.StandardConveyorSurfaceY, -2.25f),
                Vector3.back,
                0.75f);

            AutomationPortNode.AttachTo(
                rootObj.transform,
                "AutoPort_CubeOut",
                "main_out",
                AutomationPortDirection.Output,
                AutomationTransportMedium.SolidBelt,
                new Vector3(0f, IndustrialItemVisuals.StandardConveyorSurfaceY, 2.25f),
                Vector3.forward,
                0.75f);

            List<Collider> onOffCols = new List<Collider>();
            onOffCols.Add(mainCol);

            // 主体投料/取料交互区
            AddTrashCompactorControlZone(
                rootObj.transform, node, "Hopper", "Zone_CompactorHopper",
                new Vector3(0f, 1.16f, 0f), new Vector3(2.76f, 2.06f, 4.26f), onOffCols);

            // 前右实体电源开关按键区
            AddTrashCompactorControlZone(
                rootObj.transform, node, "PowerToggle", "Zone_CompactorPower",
                new Vector3(1.10f, 1.25f, 2.16f), new Vector3(0.32f, 0.32f, 0.24f), onOffCols);

            RuntimeServices.VisualDecorator.DecoratePrefab(item.UniqueIndex, rootObj, allItems);

            FinalizePlaceableBlockPrefab(
                block,
                new BoxCollider[] { mainCol },
                onOffCols.ToArray());

            return block;
        }

        private static void AddTrashCompactorControlZone(
            Transform parent,
            TrashCompactorNode owner,
            string controlId,
            string zoneName,
            Vector3 center,
            Vector3 size,
            List<Collider> onOffCols)
        {
            TrashCompactorControlNode ctrl;
            GameObject zoneObj = CreateInteractZone<TrashCompactorControlNode>(
                parent,
                zoneName,
                center,
                size,
                out ctrl);
            ctrl.ownerCompactor = owner;
            ctrl.controlId = controlId;
            BoxCollider bc = zoneObj.GetComponent<BoxCollider>();
            if (bc != null)
            {
                onOffCols.Add(bc);
            }
        }

        private static Item_Base BuildDroneTradingStationItem(List<Item_Base> allItems)
        {
            Item_Base item = ScriptableObject.CreateInstance<Item_Base>();
            item.name = PluginInfo.ItemNameDroneTradingStation;
            item.Initialize(PluginInfo.ItemIndexDroneTradingStation, PluginInfo.ItemNameDroneTradingStation, 1);

            InitDefaultEmptySettings(item);

            Sprite icon = RuntimeServices.VisualDecorator.LoadItemIcon(PluginInfo.ItemNameDroneTradingStation);
            item.settings_Inventory = new ItemInstance_Inventory(
                icon,
                "IR/Item/DroneTradingStation",
                ResolveConfiguredStackSize(PluginInfo.ItemNameDroneTradingStation));
            item.settings_Inventory.DisplayName = LocalizationStore.T("item.drone_trading_station.name");
            item.settings_Inventory.Description = LocalizationStore.T("item.drone_trading_station.desc");

            Item_Base templateItem;
            Block template = FindCleanPlaceableTemplate(allItems, out templateItem);
            if (templateItem != null)
            {
                RegisterPlacementTemplate(item.UniqueIndex, templateItem);
            }
            Block customPrefab = CreateDroneTradingStationPrefab(template, item, allItems);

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

            item.settings_recipe = BuildConfiguredRecipe(allItems, PluginInfo.ItemNameDroneTradingStation);
            return item;
        }

        private static Block CreateDroneTradingStationPrefab(Block template, Item_Base item, List<Item_Base> allItems)
        {
            PlaceableBlockPrefabContext ctx = CreateBasePlaceableBlockPrefab(
                template,
                item,
                "IR_Prefab_DroneTradingStation",
                DPS.Floor,
                true,
                false,
                Axis.Y,
                true);
            GameObject rootObj = ctx.RootObj;
            Block block = ctx.Block;
            block.snapsToQuads = true;

            // 2×2 (3.0m × 3.0m) 底座平台碰撞盒（底面 Y >= 0.14m 允许甲板电缆通过，上方停机坪留空给无人机起降）
            BoxCollider padCol = AddSolidBoxCollider(
                rootObj.transform,
                "DronePadCollider",
                new Vector3(0f, 0.36f, -0.15f),
                new Vector3(2.74f, 0.44f, 2.46f));

            // 前方操作台实体碰撞盒（收缩于 Z <= 1.02m，确保屏幕与按键完全可点）
            BoxCollider consoleCol = AddSolidBoxCollider(
                rootObj.transform,
                "DroneConsoleCollider",
                new Vector3(0f, 0.72f, 0.96f),
                new Vector3(2.40f, 1.16f, 0.46f));

            AddOverlapBox(
                rootObj.transform,
                "DroneStationOverlapBox",
                ctx.OverlapLayer,
                new Vector3(0f, 1.06f, 0f),
                new Vector3(2.76f, 1.84f, 2.76f));

            DroneTradingStationNode node = rootObj.AddComponent<DroneTradingStationNode>();

            // 左侧 -X 垃圾块输入口（Y=0.65m）与右侧 +X 兑换材料输出口（Y=0.65m）
            AutomationPortNode.AttachTo(
                rootObj.transform,
                "AutoPort_CubeIn",
                "main_in",
                AutomationPortDirection.Input,
                AutomationTransportMedium.SolidBelt,
                new Vector3(-1.50f, IndustrialItemVisuals.StandardConveyorSurfaceY, 0f),
                Vector3.left,
                0.75f);

            AutomationPortNode.AttachTo(
                rootObj.transform,
                "AutoPort_CargoOut",
                "main_out",
                AutomationPortDirection.Output,
                AutomationTransportMedium.SolidBelt,
                new Vector3(1.50f, IndustrialItemVisuals.StandardConveyorSurfaceY, 0f),
                Vector3.right,
                0.75f);

            List<Collider> onOffCols = new List<Collider>();
            onOffCols.Add(padCol);
            onOffCols.Add(consoleCol);

            // 3D 交易清单终端屏直点交互区（对齐视觉屏中心 (0, 1.56, 1.10)，宽 1.12m，高 0.90m）
            AddDroneTradingControlZone(
                rootObj.transform, node, "TradeScreen", "Zone_TradeScreen",
                new Vector3(0f, 1.56f, 1.12f), new Vector3(1.12f, 0.90f, 0.10f), onOffCols);

            // 前置实体按键：电源开关 / 上一商品 / 下一商品
            AddDroneTradingControlZone(
                rootObj.transform, node, "PowerToggle", "Zone_DronePower",
                new Vector3(0.46f, 1.00f, 1.24f), new Vector3(0.22f, 0.16f, 0.22f), onOffCols);

            AddDroneTradingControlZone(
                rootObj.transform, node, "OfferPrev", "Zone_OfferPrev",
                new Vector3(-0.14f, 1.00f, 1.24f), new Vector3(0.22f, 0.16f, 0.22f), onOffCols);

            AddDroneTradingControlZone(
                rootObj.transform, node, "OfferNext", "Zone_OfferNext",
                new Vector3(0.14f, 1.00f, 1.24f), new Vector3(0.22f, 0.16f, 0.22f), onOffCols);

            // 左前垃圾块投料仓
            AddDroneTradingControlZone(
                rootObj.transform, node, "CurrencyBay", "Zone_CurrencyBay",
                new Vector3(-0.92f, 0.90f, 1.10f), new Vector3(0.56f, 0.56f, 0.50f), onOffCols);

            // 右前兑换货舱取料区
            AddDroneTradingControlZone(
                rootObj.transform, node, "OutputBay", "Zone_OutputBay",
                new Vector3(0.92f, 0.90f, 1.10f), new Vector3(0.56f, 0.56f, 0.50f), onOffCols);

            RuntimeServices.VisualDecorator.DecoratePrefab(item.UniqueIndex, rootObj, allItems);

            FinalizePlaceableBlockPrefab(
                block,
                new BoxCollider[] { padCol, consoleCol },
                onOffCols.ToArray());

            return block;
        }

        private static void AddDroneTradingControlZone(
            Transform parent,
            DroneTradingStationNode owner,
            string controlId,
            string zoneName,
            Vector3 center,
            Vector3 size,
            List<Collider> onOffCols)
        {
            DroneTradingControlNode ctrl;
            GameObject zoneObj = CreateInteractZone<DroneTradingControlNode>(
                parent,
                zoneName,
                center,
                size,
                out ctrl);
            ctrl.ownerStation = owner;
            ctrl.controlId = controlId;
            BoxCollider bc = zoneObj.GetComponent<BoxCollider>();
            if (bc != null)
            {
                onOffCols.Add(bc);
            }
        }
    }
}
