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
        private static Item_Base BuildFarmBotStationItem(List<Item_Base> allItems)
        {
            Item_Base item = ScriptableObject.CreateInstance<Item_Base>();
            item.name = PluginInfo.ItemNameFarmBotStation;
            item.Initialize(PluginInfo.ItemIndexFarmBotStation, PluginInfo.ItemNameFarmBotStation, 1);

            InitDefaultEmptySettings(item);

            Sprite icon = RuntimeServices.VisualDecorator.LoadItemIcon(PluginInfo.ItemNameFarmBotStation);
            item.settings_Inventory = new ItemInstance_Inventory(
                icon,
                "IR/Item/FarmBotStation",
                ResolveConfiguredStackSize(PluginInfo.ItemNameFarmBotStation));
            item.settings_Inventory.DisplayName = "农田机器人基站";
            item.settings_Inventory.Description = "1×1 自动化农田机器人调度基站，需搭配至少 2 个同通道电子围栏信标划定作业区。接入电网后自动派遣汤伽罗瓦风格小机器人沿甲板寻路收割普通作物与大种植箱乔木、就地补种并返航提交，全链路无损兼容转基因作物。";

            Item_Base templateItem;
            Block template = FindCleanPlaceableTemplate(allItems, out templateItem);
            if (templateItem != null)
            {
                RegisterPlacementTemplate(item.UniqueIndex, templateItem);
            }
            Block customPrefab = CreateFarmBotStationPrefab(template, item, allItems);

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

            item.settings_recipe = BuildConfiguredRecipe(allItems, PluginInfo.ItemNameFarmBotStation);
            return item;
        }

        private static Block CreateFarmBotStationPrefab(Block template, Item_Base item, List<Item_Base> allItems)
        {
            PlaceableBlockPrefabContext ctx = CreateBasePlaceableBlockPrefab(
                template,
                item,
                "IR_Prefab_FarmBotStation",
                DPS.Floor,
                true,
                false,
                Axis.Y,
                true);
            GameObject rootObj = ctx.RootObj;
            Block block = ctx.Block;
            block.snapsToQuads = true;

            // 1×1 主体碰撞盒（底面 Y >= 0.14m 留出甲板电缆通道）
            BoxCollider mainCol = AddSolidBoxCollider(
                rootObj.transform,
                "FarmStationBodyCollider",
                new Vector3(0f, 0.66f, -0.10f),
                new Vector3(1.24f, 1.04f, 1.02f));

            AddOverlapBox(
                rootObj.transform,
                "FarmStationOverlapBox",
                ctx.OverlapLayer,
                new Vector3(0f, 0.68f, 0f),
                new Vector3(1.28f, 1.08f, 1.28f));

            FarmBotStationNode node = rootObj.AddComponent<FarmBotStationNode>();

            // 左侧 -X 标准传送带种子输入口（Y=0.65m）
            AutomationPortNode.AttachTo(
                rootObj.transform,
                "AutoPort_FarmSeedIn",
                "seed_in",
                AutomationPortDirection.Input,
                AutomationTransportMedium.SolidBelt,
                new Vector3(-0.75f, IndustrialItemVisuals.StandardConveyorSurfaceY, 0f),
                Vector3.left,
                0.75f);

            // 右侧 +X 标准传送带产物输出口（Y=0.65m）
            AutomationPortNode.AttachTo(
                rootObj.transform,
                "AutoPort_FarmHarvestOut",
                "harvest_out",
                AutomationPortDirection.Output,
                AutomationTransportMedium.SolidBelt,
                new Vector3(0.75f, IndustrialItemVisuals.StandardConveyorSurfaceY, 0f),
                Vector3.right,
                0.75f);

            List<Collider> onOffCols = new List<Collider>();
            onOffCols.Add(mainCol);

            // 电源开关按键
            AddFarmStationControlZone(
                rootObj.transform, node, "PowerToggle", "Zone_FarmPower",
                new Vector3(-0.34f, 1.16f, 0.34f), new Vector3(0.24f, 0.22f, 0.24f), onOffCols);

            // 围栏通道切换按键
            AddFarmStationControlZone(
                rootObj.transform, node, "ChannelButton", "Zone_FarmChannel",
                new Vector3(0.34f, 1.16f, 0.34f), new Vector3(0.24f, 0.22f, 0.24f), onOffCols);

            // 顶部单种子过滤盒
            AddFarmStationControlZone(
                rootObj.transform, node, "FilterBox", "Zone_FarmFilter",
                new Vector3(0f, 1.32f, -0.18f), new Vector3(0.42f, 0.34f, 0.42f), onOffCols);

            // 左侧手动投/取种子口
            AddFarmStationControlZone(
                rootObj.transform, node, "SeedHatch", "Zone_FarmSeedHatch",
                new Vector3(-0.46f, 0.88f, 0.24f), new Vector3(0.36f, 0.32f, 0.34f), onOffCols);

            // 右侧手动取产物口
            AddFarmStationControlZone(
                rootObj.transform, node, "OutputHatch", "Zone_FarmOutputHatch",
                new Vector3(0.46f, 0.88f, 0.24f), new Vector3(0.36f, 0.32f, 0.34f), onOffCols);

            RuntimeServices.VisualDecorator.DecoratePrefab(item.UniqueIndex, rootObj, allItems);

            FinalizePlaceableBlockPrefab(
                block,
                new BoxCollider[] { mainCol },
                onOffCols.ToArray());

            return block;
        }

        private static void AddFarmStationControlZone(
            Transform parent,
            FarmBotStationNode owner,
            string controlId,
            string zoneName,
            Vector3 center,
            Vector3 size,
            List<Collider> onOffCols)
        {
            FarmBotStationControlNode ctrl;
            GameObject zoneObj = CreateInteractZone<FarmBotStationControlNode>(
                parent,
                zoneName,
                center,
                size,
                out ctrl);
            ctrl.ownerNode = owner;
            ctrl.controlId = controlId;
            BoxCollider bc = zoneObj.GetComponent<BoxCollider>();
            if (bc != null)
            {
                onOffCols.Add(bc);
            }
        }

        private static Item_Base BuildFarmFenceBeaconItem(List<Item_Base> allItems)
        {
            Item_Base item = ScriptableObject.CreateInstance<Item_Base>();
            item.name = PluginInfo.ItemNameFarmFenceBeacon;
            item.Initialize(PluginInfo.ItemIndexFarmFenceBeacon, PluginInfo.ItemNameFarmFenceBeacon, 1);

            InitDefaultEmptySettings(item);

            Sprite icon = RuntimeServices.VisualDecorator.LoadItemIcon(PluginInfo.ItemNameFarmFenceBeacon);
            item.settings_Inventory = new ItemInstance_Inventory(
                icon,
                "IR/Item/FarmFenceBeacon",
                ResolveConfiguredStackSize(PluginInfo.ItemNameFarmFenceBeacon));
            item.settings_Inventory.DisplayName = "电子围栏信标";
            item.settings_Inventory.Description = "与农田机器人基站配套的电子围栏界标。放置 2 个同通道信标形成矩形区域，3 个及以上自动围合为多边形农田作业区；按 E 或扳手左键可切换 4 路颜色通道。";

            Item_Base templateItem;
            Block template = FindCleanPlaceableTemplate(allItems, out templateItem);
            if (templateItem != null)
            {
                RegisterPlacementTemplate(item.UniqueIndex, templateItem);
            }
            Block customPrefab = CreateFarmFenceBeaconPrefab(template, item, allItems);

            item.settings_buildable = new ItemInstance_Buildable(customPrefab, true, true, false);
            item.settings_usable = new ItemInstance_Usable(
                "LMB",
                0.18f,
                0,
                true,
                false,
                PlayerAnimation.Index_1_Point,
                PlayerAnimation.None,
                false,
                false,
                false,
                string.Empty);

            item.settings_recipe = BuildConfiguredRecipe(allItems, PluginInfo.ItemNameFarmFenceBeacon);
            return item;
        }

        private static Block CreateFarmFenceBeaconPrefab(Block template, Item_Base item, List<Item_Base> allItems)
        {
            PlaceableBlockPrefabContext ctx = CreateBasePlaceableBlockPrefab(
                template,
                item,
                "IR_Prefab_FarmFenceBeacon",
                DPS.Floor,
                true,
                false,
                Axis.Y,
                true);
            GameObject rootObj = ctx.RootObj;
            Block block = ctx.Block;
            block.snapsToQuads = true;

            BoxCollider mainCol = AddSolidBoxCollider(
                rootObj.transform,
                "FenceBeaconCollider",
                new Vector3(0f, 0.44f, 0f),
                new Vector3(0.32f, 0.84f, 0.32f));

            AddOverlapBox(
                rootObj.transform,
                "FenceBeaconOverlapBox",
                ctx.OverlapLayer,
                new Vector3(0f, 0.44f, 0f),
                new Vector3(0.36f, 0.86f, 0.36f));

            rootObj.AddComponent<FarmFenceBeaconNode>();
            RaycastInteractable rc = rootObj.GetComponent<RaycastInteractable>();
            if (rc == null)
            {
                rc = rootObj.AddComponent<RaycastInteractable>();
            }
            rc.InitRaycastables();

            int interactLayer = RaftGameFacade.InteractLayer;
            if (interactLayer >= 0)
            {
                mainCol.gameObject.layer = interactLayer;
            }

            RuntimeServices.VisualDecorator.DecoratePrefab(item.UniqueIndex, rootObj, allItems);

            FinalizePlaceableBlockPrefab(
                block,
                new BoxCollider[] { mainCol },
                new Collider[] { mainCol });

            return block;
        }
    }
}
