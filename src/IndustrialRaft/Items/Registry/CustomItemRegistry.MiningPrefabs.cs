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
        private static Item_Base BuildShallowMiningPlatformItem(List<Item_Base> allItems)
        {
            Item_Base item = ScriptableObject.CreateInstance<Item_Base>();
            item.name = PluginInfo.ItemNameShallowMiningPlatform;
            item.Initialize(PluginInfo.ItemIndexShallowMiningPlatform, PluginInfo.ItemNameShallowMiningPlatform, 1);

            InitDefaultEmptySettings(item);

            Sprite icon = RuntimeServices.VisualDecorator.LoadItemIcon(PluginInfo.ItemNameShallowMiningPlatform);
            item.settings_Inventory = new ItemInstance_Inventory(
                icon,
                "IR/Item/ShallowMiningPlatform",
                ResolveConfiguredStackSize(PluginInfo.ItemNameShallowMiningPlatform));
            item.settings_Inventory.DisplayName = LocalizationStore.T("item.shallow_mining_platform.name");
            item.settings_Inventory.Description = LocalizationStore.T("item.shallow_mining_platform.desc");

            Item_Base templateItem;
            Block template = FindCleanPlaceableTemplate(allItems, out templateItem);
            if (templateItem != null)
            {
                RegisterPlacementTemplate(item.UniqueIndex, templateItem);
            }
            Block customPrefab = CreateShallowMiningPlatformPrefab(template, item, allItems);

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

            item.settings_recipe = BuildConfiguredRecipe(allItems, PluginInfo.ItemNameShallowMiningPlatform);
            return item;
        }

        private static Block CreateShallowMiningPlatformPrefab(Block template, Item_Base item, List<Item_Base> allItems)
        {
            PlaceableBlockPrefabContext ctx = CreateBasePlaceableBlockPrefab(
                template,
                item,
                "IR_Prefab_ShallowMiningPlatform",
                DPS.Floor,
                true,
                false,
                Axis.Y,
                true);
            GameObject rootObj = ctx.RootObj;
            Block block = ctx.Block;
            block.snapsToQuads = true;

            // 2×2 (3.0m × 3.0m)，底面抬高至 Y >= 0.14m 允许甲板电缆无碰撞共位；
            // 上部主体碰撞盒前缘收缩至 Z <= 0.92m，确保前方终端屏、电源开关与出料仓完全裸露不被遮挡
            BoxCollider deckCol = AddSolidBoxCollider(
                rootObj.transform,
                "ShallowMineDeckCollider",
                new Vector3(0f, 0.30f, 0f),
                new Vector3(2.74f, 0.32f, 2.74f));

            BoxCollider bodyCol = AddSolidBoxCollider(
                rootObj.transform,
                "ShallowMineBodyCollider",
                new Vector3(0f, 1.10f, -0.22f),
                new Vector3(2.68f, 1.28f, 2.28f));

            AddOverlapBox(
                rootObj.transform,
                "ShallowMineOverlapBox",
                ctx.OverlapLayer,
                new Vector3(0f, 0.94f, 0f),
                new Vector3(2.80f, 1.60f, 2.80f));

            ShallowMiningPlatformNode node = rootObj.AddComponent<ShallowMiningPlatformNode>();

            // 前置 +Z 传送带输出端口（Y=0.65m）
            AutomationPortNode.AttachTo(
                rootObj.transform,
                "AutoPort_ShallowOut",
                "main_out",
                AutomationPortDirection.Output,
                AutomationTransportMedium.SolidBelt,
                new Vector3(0.55f, IndustrialItemVisuals.StandardConveyorSurfaceY, 1.50f),
                Vector3.forward,
                0.75f);

            ShallowMiningControlNode powerCtrl;
            GameObject powerZone = CreateInteractZone<ShallowMiningControlNode>(
                rootObj.transform,
                "ShallowMine_PowerToggle",
                new Vector3(-1.25f, 1.12f, 1.10f),
                new Vector3(0.24f, 0.36f, 0.24f),
                out powerCtrl);
            powerCtrl.controlId = "PowerToggle";
            powerCtrl.ownerPlatform = node;

            ShallowMiningControlNode screenCtrl;
            GameObject screenZone = CreateInteractZone<ShallowMiningControlNode>(
                rootObj.transform,
                "ShallowMine_FilterScreen",
                new Vector3(-0.62f, 1.14f, 1.12f),
                new Vector3(0.96f, 0.76f, 0.10f),
                out screenCtrl);
            screenCtrl.controlId = "FilterScreen";
            screenCtrl.ownerPlatform = node;

            ShallowMiningControlNode outputCtrl;
            GameObject outputZone = CreateInteractZone<ShallowMiningControlNode>(
                rootObj.transform,
                "ShallowMine_OutputBay",
                new Vector3(0.55f, 0.88f, 1.24f),
                new Vector3(0.84f, 0.76f, 0.62f),
                out outputCtrl);
            outputCtrl.controlId = "OutputBay";
            outputCtrl.ownerPlatform = node;

            RuntimeServices.VisualDecorator.DecoratePrefab(PluginInfo.ItemIndexShallowMiningPlatform, rootObj, allItems);

            FinalizePlaceableBlockPrefab(
                block,
                new BoxCollider[] { deckCol, bodyCol },
                new Collider[]
                {
                    deckCol,
                    bodyCol,
                    powerZone.GetComponent<BoxCollider>(),
                    screenZone.GetComponent<BoxCollider>(),
                    outputZone.GetComponent<BoxCollider>()
                });

            return block;
        }

        private static Item_Base BuildDeepMiningPlatformItem(List<Item_Base> allItems)
        {
            Item_Base item = ScriptableObject.CreateInstance<Item_Base>();
            item.name = PluginInfo.ItemNameDeepMiningPlatform;
            item.Initialize(PluginInfo.ItemIndexDeepMiningPlatform, PluginInfo.ItemNameDeepMiningPlatform, 1);

            InitDefaultEmptySettings(item);

            Sprite icon = RuntimeServices.VisualDecorator.LoadItemIcon(PluginInfo.ItemNameDeepMiningPlatform);
            item.settings_Inventory = new ItemInstance_Inventory(
                icon,
                "IR/Item/DeepMiningPlatform",
                ResolveConfiguredStackSize(PluginInfo.ItemNameDeepMiningPlatform));
            item.settings_Inventory.DisplayName = LocalizationStore.T("item.deep_mining_platform.name");
            item.settings_Inventory.Description = LocalizationStore.T("item.deep_mining_platform.desc");

            Item_Base templateItem;
            Block template = FindCleanPlaceableTemplate(allItems, out templateItem);
            if (templateItem != null)
            {
                RegisterPlacementTemplate(item.UniqueIndex, templateItem);
            }
            Block customPrefab = CreateDeepMiningPlatformPrefab(template, item, allItems);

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

            item.settings_recipe = BuildConfiguredRecipe(allItems, PluginInfo.ItemNameDeepMiningPlatform);
            return item;
        }

        private static Block CreateDeepMiningPlatformPrefab(Block template, Item_Base item, List<Item_Base> allItems)
        {
            PlaceableBlockPrefabContext ctx = CreateBasePlaceableBlockPrefab(
                template,
                item,
                "IR_Prefab_DeepMiningPlatform",
                DPS.Floor,
                true,
                false,
                Axis.Y,
                true);
            GameObject rootObj = ctx.RootObj;
            Block block = ctx.Block;
            block.snapsToQuads = true;

            // 放置锚点在后方支撑甲板（0,0,0），平台主体按 CenterLocalOffset (+Z 1.5m) 伸入中央镂空水井
            Vector3 c = DeepMiningPlatformNode.CenterLocalOffset;

            // 3×3 环形碰撞体（中央留空给钻杆入水，底面 >= Y=0.14m 允许电缆共位；
            // 北侧上部碰撞盒前缘收缩至 Z <= 1.64m，确保前方声呐屏、电源开关与出料仓完全裸露不被遮挡）
            BoxCollider colNorthDeck = AddSolidBoxCollider(rootObj.transform, "DeepMineColNorthDeck", c + new Vector3(0f, 0.30f, 1.48f), new Vector3(4.26f, 0.32f, 1.28f));
            BoxCollider colNorthUpper = AddSolidBoxCollider(rootObj.transform, "DeepMineColNorthUpper", c + new Vector3(0f, 1.16f, 1.24f), new Vector3(4.20f, 1.40f, 0.80f));
            BoxCollider colSouth = AddSolidBoxCollider(rootObj.transform, "DeepMineColSouth", c + new Vector3(0f, 1.00f, -1.48f), new Vector3(4.26f, 1.72f, 1.28f));
            BoxCollider colWest = AddSolidBoxCollider(rootObj.transform, "DeepMineColWest", c + new Vector3(-1.48f, 1.00f, 0f), new Vector3(1.28f, 1.72f, 1.68f));
            BoxCollider colEast = AddSolidBoxCollider(rootObj.transform, "DeepMineColEast", c + new Vector3(1.48f, 1.00f, 0f), new Vector3(1.28f, 1.72f, 1.68f));

            AddOverlapBox(
                rootObj.transform,
                "DeepMineOverlapBox",
                ctx.OverlapLayer,
                c + new Vector3(0f, 1.60f, 0f),
                new Vector3(4.28f, 2.90f, 4.28f));

            DeepMiningPlatformNode node = rootObj.AddComponent<DeepMiningPlatformNode>();

            // 左侧 -X 合金钻头传送带进料口（Y=0.65m）
            AutomationPortNode.AttachTo(
                rootObj.transform,
                "AutoPort_DeepDrillIn",
                "drill_in",
                AutomationPortDirection.Input,
                AutomationTransportMedium.SolidBelt,
                c + new Vector3(-2.25f, IndustrialItemVisuals.StandardConveyorSurfaceY, 0f),
                Vector3.left,
                0.75f);

            // 前置 +Z 矿石传送带输出口（Y=0.65m）
            AutomationPortNode.AttachTo(
                rootObj.transform,
                "AutoPort_DeepOut",
                "main_out",
                AutomationPortDirection.Output,
                AutomationTransportMedium.SolidBelt,
                c + new Vector3(0f, IndustrialItemVisuals.StandardConveyorSurfaceY, 2.25f),
                Vector3.forward,
                0.75f);

            DeepMiningControlNode powerCtrl;
            GameObject powerZone = CreateInteractZone<DeepMiningControlNode>(
                rootObj.transform,
                "DeepMine_PowerToggle",
                c + new Vector3(1.48f, 1.08f, 1.92f),
                new Vector3(0.36f, 0.48f, 0.30f),
                out powerCtrl);
            powerCtrl.controlId = "PowerToggle";
            powerCtrl.ownerPlatform = node;

            DeepMiningControlNode screenCtrl;
            GameObject screenZone = CreateInteractZone<DeepMiningControlNode>(
                rootObj.transform,
                "DeepMine_SonarScreen",
                c + new Vector3(-1.38f, 1.24f, 1.87f),
                new Vector3(1.02f, 0.82f, 0.10f),
                out screenCtrl);
            screenCtrl.controlId = "SonarScreen";
            screenCtrl.ownerPlatform = node;

            DeepMiningControlNode drillBayCtrl;
            GameObject drillBayZone = CreateInteractZone<DeepMiningControlNode>(
                rootObj.transform,
                "DeepMine_DrillBay",
                c + new Vector3(-1.85f, 0.86f, 0f),
                new Vector3(0.88f, 0.96f, 1.02f),
                out drillBayCtrl);
            drillBayCtrl.controlId = "DrillBay";
            drillBayCtrl.ownerPlatform = node;

            DeepMiningControlNode outputCtrl;
            GameObject outputZone = CreateInteractZone<DeepMiningControlNode>(
                rootObj.transform,
                "DeepMine_OutputBay",
                c + new Vector3(0f, 0.88f, 1.98f),
                new Vector3(0.86f, 0.78f, 0.64f),
                out outputCtrl);
            outputCtrl.controlId = "OutputBay";
            outputCtrl.ownerPlatform = node;

            RuntimeServices.VisualDecorator.DecoratePrefab(PluginInfo.ItemIndexDeepMiningPlatform, rootObj, allItems);

            FinalizePlaceableBlockPrefab(
                block,
                new BoxCollider[] { colNorthDeck, colNorthUpper, colSouth, colWest, colEast },
                new Collider[]
                {
                    colNorthDeck, colNorthUpper, colSouth, colWest, colEast,
                    powerZone.GetComponent<BoxCollider>(),
                    screenZone.GetComponent<BoxCollider>(),
                    drillBayZone.GetComponent<BoxCollider>(),
                    outputZone.GetComponent<BoxCollider>()
                });

            return block;
        }

        private static Item_Base BuildMiningDrillBitItem(List<Item_Base> allItems)
        {
            return BuildOreDustItem(
                allItems,
                PluginInfo.ItemIndexMiningDrillBit,
                PluginInfo.ItemNameMiningDrillBit,
                "IR/Item/MiningDrillBit",
                LocalizationStore.T("item.mining_drill_bit.name"),
                LocalizationStore.T("item.mining_drill_bit.desc"));
        }
    }
}
