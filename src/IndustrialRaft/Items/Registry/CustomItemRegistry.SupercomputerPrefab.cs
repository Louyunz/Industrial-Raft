using System.Collections.Generic;
using IndustrialRaft.Core;
using IndustrialRaft.Machines;
using IndustrialRaft.Systems.Fluids;
using IndustrialRaft.Systems.Logistics;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Items
{
    public static partial class CustomItemRegistry
    {
        private static Item_Base BuildSupercomputerItem(List<Item_Base> allItems)
        {
            Item_Base item = ScriptableObject.CreateInstance<Item_Base>();
            item.name = PluginInfo.ItemNameSupercomputer;
            item.Initialize(PluginInfo.ItemIndexSupercomputer, PluginInfo.ItemNameSupercomputer, 1);

            InitDefaultEmptySettings(item);

            Sprite icon = RuntimeServices.VisualDecorator.LoadItemIcon(PluginInfo.ItemNameSupercomputer);
            item.settings_Inventory = new ItemInstance_Inventory(icon, "IR/Item/Supercomputer", ResolveConfiguredStackSize(PluginInfo.ItemNameSupercomputer));
            item.settings_Inventory.DisplayName = LocalizationStore.T("item.supercomputer.name");
            item.settings_Inventory.Description = LocalizationStore.T("item.supercomputer.desc");

            Item_Base templateItem;
            Block template = FindCleanPlaceableTemplate(allItems, out templateItem);
            if (templateItem != null)
            {
                RegisterPlacementTemplate(item.UniqueIndex, templateItem);
            }
            Block customPrefab = CreateSupercomputerPrefab(template, item, allItems);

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

            item.settings_recipe = BuildConfiguredRecipe(allItems, PluginInfo.ItemNameSupercomputer);
            return item;
        }

        private static Item_Base BuildAdvancedChipItem(List<Item_Base> allItems)
        {
            Item_Base item = ScriptableObject.CreateInstance<Item_Base>();
            item.name = PluginInfo.ItemNameAdvancedChip;
            item.Initialize(PluginInfo.ItemIndexAdvancedChip, PluginInfo.ItemNameAdvancedChip, 1);

            InitDefaultEmptySettings(item);

            Sprite icon = RuntimeServices.VisualDecorator.LoadItemIcon(PluginInfo.ItemNameAdvancedChip);
            item.settings_Inventory = new ItemInstance_Inventory(
                icon,
                "IR/Item/AdvancedChip",
                ResolveConfiguredStackSize(PluginInfo.ItemNameAdvancedChip));
            item.settings_Inventory.DisplayName = LocalizationStore.T("item.advanced_chip.name");
            item.settings_Inventory.Description = LocalizationStore.T("item.advanced_chip.desc");
            item.settings_recipe = BuildConfiguredRecipe(allItems, PluginInfo.ItemNameAdvancedChip);
            return item;
        }

        private static Block CreateSupercomputerPrefab(Block template, Item_Base item, List<Item_Base> allItems)
        {
            PlaceableBlockPrefabContext ctx = CreateBasePlaceableBlockPrefab(
                template,
                item,
                "IR_Prefab_Supercomputer",
                DPS.Floor,
                true,
                false,
                Axis.Y,
                true);
            GameObject rootObj = ctx.RootObj;
            Block block = ctx.Block;
            block.snapsToQuads = true;

            // 2×2 超级计算机主体碰撞盒（底面抬高至 Y >= 0.14m，允许甲板电缆无碰撞共位；
            // 前缘收缩在 Z <= 0.65m 以内，确保前方屏幕与控制按键区完全裸露不被主碰撞体遮挡）
            BoxCollider rackCol = AddSolidBoxCollider(
                rootObj.transform,
                "SupercomputerRackCol",
                new Vector3(0f, 1.18f, -0.32f),
                new Vector3(2.48f, 2.08f, 1.84f));

            BoxCollider deskCol = AddSolidBoxCollider(
                rootObj.transform,
                "SupercomputerDeskCol",
                new Vector3(0f, 0.52f, 0.78f),
                new Vector3(2.40f, 0.76f, 0.56f));

            AddOverlapBox(
                rootObj.transform,
                "SupercomputerOverlapBox",
                ctx.OverlapLayer,
                new Vector3(0f, 1.16f, -0.05f),
                new Vector3(2.68f, 2.04f, 2.48f));

            SupercomputerNode node = rootObj.GetComponent<SupercomputerNode>();
            if (node == null)
            {
                node = rootObj.AddComponent<SupercomputerNode>();
            }

            // 预留标准传送带自动化输入端口（左侧 -X，承载面高度 Y = 0.65m，接收电路板 CircuitBoard）
            AutomationPortNode.AttachTo(
                rootObj.transform,
                "AutoPort_ChipIn",
                "main_in",
                AutomationPortDirection.Input,
                AutomationTransportMedium.SolidBelt,
                new Vector3(-1.35f, IndustrialItemVisuals.StandardConveyorSurfaceY, 0f),
                Vector3.left,
                0.75f);

            List<Collider> onOffCols = new List<Collider>();
            onOffCols.Add(rackCol);
            onOffCols.Add(deskCol);

            // 主科技树可点击大屏交互区（与主屏几何严格对齐：中心 (0.28, 1.56, 0.66)，宽 1.28m，高 0.80m，朝向 +Z）
            AddSupercomputerControlZone(
                rootObj.transform, node, "TechTreeScreen", "Zone_TechTreeScreen",
                new Vector3(0.28f, 1.56f, 0.68f), new Vector3(1.28f, 0.80f, 0.10f), onOffCols);

            // 实体操作台按键与功能口（位于控制台前缘 Y≈0.98m，彼此留隙防串键）
            AddSupercomputerControlZone(
                rootObj.transform, node, "PowerToggle", "Zone_PowerToggle",
                new Vector3(0.92f, 0.98f, 0.96f), new Vector3(0.20f, 0.14f, 0.22f), onOffCols);

            // 四向十字导航按键模块（中心 (+0.48, 0.98, +0.90)，控制主屏科技树上下左右平移）
            AddSupercomputerControlZone(
                rootObj.transform, node, "PanUp", "Zone_PanUp",
                new Vector3(0.48f, 0.98f, 0.78f), new Vector3(0.13f, 0.12f, 0.11f), onOffCols);

            AddSupercomputerControlZone(
                rootObj.transform, node, "PanDown", "Zone_PanDown",
                new Vector3(0.48f, 0.98f, 1.02f), new Vector3(0.13f, 0.12f, 0.11f), onOffCols);

            AddSupercomputerControlZone(
                rootObj.transform, node, "PanLeft", "Zone_PanLeft",
                new Vector3(0.62f, 0.98f, 0.90f), new Vector3(0.13f, 0.12f, 0.11f), onOffCols);

            AddSupercomputerControlZone(
                rootObj.transform, node, "PanRight", "Zone_PanRight",
                new Vector3(0.34f, 0.98f, 0.90f), new Vector3(0.13f, 0.12f, 0.11f), onOffCols);

            AddSupercomputerControlZone(
                rootObj.transform, node, "StartCancel", "Zone_StartCancel",
                new Vector3(-0.02f, 0.98f, 0.96f), new Vector3(0.30f, 0.16f, 0.24f), onOffCols);

            // 电路板手动投料仓（左前控制台）
            AddSupercomputerControlZone(
                rootObj.transform, node, "ChipBay", "Zone_ChipBay",
                new Vector3(-0.68f, 1.00f, 0.90f), new Vector3(0.56f, 0.34f, 0.38f), onOffCols);

            // 后置冷却水口手动加注交互区（对齐后置水管法兰 (+0.75, 0.14, -1.50)）
            AddSupercomputerControlZone(
                rootObj.transform, node, "WaterInlet", "Zone_WaterInlet",
                new Vector3(WaterInletGeometry.SupercomputerInletAnchorX, 0.42f, -1.28f),
                new Vector3(0.52f, 0.68f, 0.48f), onOffCols);

            RuntimeServices.VisualDecorator.DecoratePrefab(item.UniqueIndex, rootObj, allItems);

            FinalizePlaceableBlockPrefab(
                block,
                new BoxCollider[] { rackCol, deskCol },
                onOffCols.ToArray());

            return block;
        }

        private static void AddSupercomputerControlZone(
            Transform parent,
            SupercomputerNode owner,
            string controlId,
            string zoneName,
            Vector3 center,
            Vector3 size,
            List<Collider> onOffCols)
        {
            SupercomputerControlNode ctrl;
            GameObject zoneObj = CreateInteractZone<SupercomputerControlNode>(
                parent,
                zoneName,
                center,
                size,
                out ctrl);
            ctrl.ownerComputer = owner;
            ctrl.controlId = controlId;
            BoxCollider bc = zoneObj.GetComponent<BoxCollider>();
            if (bc != null)
            {
                onOffCols.Add(bc);
            }
        }
    }
}
