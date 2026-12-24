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
        private static Item_Base BuildAutoAssemblerItem(List<Item_Base> allItems)
        {
            Item_Base item = ScriptableObject.CreateInstance<Item_Base>();
            item.name = PluginInfo.ItemNameAutoAssembler;
            item.Initialize(PluginInfo.ItemIndexAutoAssembler, PluginInfo.ItemNameAutoAssembler, 1);

            InitDefaultEmptySettings(item);

            Sprite icon = RuntimeServices.VisualDecorator.LoadItemIcon(PluginInfo.ItemNameAutoAssembler);
            item.settings_Inventory = new ItemInstance_Inventory(
                icon,
                "IR/Item/AutoAssembler",
                ResolveConfiguredStackSize(PluginInfo.ItemNameAutoAssembler));
            item.settings_Inventory.DisplayName = LocalizationStore.T("item.auto_assembler.name");
            item.settings_Inventory.Description = LocalizationStore.T("item.auto_assembler.desc");

            Item_Base templateItem;
            Block template = FindCleanPlaceableTemplate(allItems, out templateItem);
            if (templateItem != null)
            {
                RegisterPlacementTemplate(item.UniqueIndex, templateItem);
            }
            Block customPrefab = CreateAutoAssemblerPrefab(template, item, allItems);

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

            item.settings_recipe = BuildConfiguredRecipe(allItems, PluginInfo.ItemNameAutoAssembler);
            return item;
        }

        private static Block CreateAutoAssemblerPrefab(Block template, Item_Base item, List<Item_Base> allItems)
        {
            PlaceableBlockPrefabContext ctx = CreateBasePlaceableBlockPrefab(
                template,
                item,
                "IR_Prefab_AutoAssembler",
                DPS.Floor,
                true,
                false,
                Axis.Y,
                true);
            GameObject rootObj = ctx.RootObj;
            Block block = ctx.Block;
            block.snapsToQuads = true;

            // 3×2 (宽 4.50m × 深 3.00m) 主体碰撞盒：底面 Y >= 0.14m 允许甲板电缆通过，右侧收缩避免遮挡 +X 侧面操作面板与屏幕
            BoxCollider mainCol = AddSolidBoxCollider(
                rootObj.transform,
                "AssemblerBodyCollider",
                new Vector3(-0.22f, 1.06f, 0f),
                new Vector3(3.80f, 1.84f, 2.74f));

            BoxCollider consoleCol = AddSolidBoxCollider(
                rootObj.transform,
                "AssemblerConsoleCollider",
                new Vector3(1.84f, 0.56f, 0f),
                new Vector3(0.36f, 0.84f, 2.60f));

            AddOverlapBox(
                rootObj.transform,
                "AssemblerOverlapBox",
                ctx.OverlapLayer,
                new Vector3(0f, 1.06f, 0f),
                new Vector3(4.24f, 1.84f, 2.76f));

            AutoAssemblerNode node = rootObj.AddComponent<AutoAssemblerNode>();

            // -Z 长边 4 路独立传送带进料口（Y=0.65m）
            float[] inX = new float[] { -1.50f, -0.50f, 0.50f, 1.50f };
            for (int i = 0; i < inX.Length; i++)
            {
                AutomationPortNode.AttachTo(
                    rootObj.transform,
                    "AutoPort_In_" + i,
                    "in_" + i,
                    AutomationPortDirection.Input,
                    AutomationTransportMedium.SolidBelt,
                    new Vector3(inX[i], IndustrialItemVisuals.StandardConveyorSurfaceY, -1.50f),
                    Vector3.back,
                    0.75f);
            }

            // 对侧 +Z 长边中央 1 路成品出料口（Y=0.65m），与 4 路进料直通
            AutomationPortNode.AttachTo(
                rootObj.transform,
                "AutoPort_MainOut",
                "main_out",
                AutomationPortDirection.Output,
                AutomationTransportMedium.SolidBelt,
                new Vector3(0f, IndustrialItemVisuals.StandardConveyorSurfaceY, 1.50f),
                Vector3.forward,
                0.75f);

            List<Collider> onOffCols = new List<Collider>();
            onOffCols.Add(mainCol);
            onOffCols.Add(consoleCol);

            // +X 侧面 3D 配方选择终端屏直点区（5:4 比例 宽 1.20m × 高 0.96m）
            AddAutoAssemblerControlZone(
                rootObj.transform, node, "RecipeScreen", "Zone_RecipeScreen",
                new Vector3(2.06f, 1.48f, 0f), new Vector3(0.10f, 0.96f, 1.20f), onOffCols);

            // +X 侧面独立实体按键（电源 / 模式 / 上一配方 / 下一配方）
            AddAutoAssemblerControlZone(
                rootObj.transform, node, "PowerToggle", "Zone_AssemblerPower",
                new Vector3(2.10f, 1.04f, 0.54f), new Vector3(0.18f, 0.18f, 0.22f), onOffCols);

            AddAutoAssemblerControlZone(
                rootObj.transform, node, "ModeCycle", "Zone_AssemblerMode",
                new Vector3(2.10f, 1.04f, 0.24f), new Vector3(0.18f, 0.18f, 0.22f), onOffCols);

            AddAutoAssemblerControlZone(
                rootObj.transform, node, "RecipePrev", "Zone_RecipePrev",
                new Vector3(2.10f, 1.04f, -0.24f), new Vector3(0.18f, 0.18f, 0.22f), onOffCols);

            AddAutoAssemblerControlZone(
                rootObj.transform, node, "RecipeNext", "Zone_RecipeNext",
                new Vector3(2.10f, 1.04f, -0.54f), new Vector3(0.18f, 0.18f, 0.22f), onOffCols);

            // +X 侧面左右手动投料仓（靠 -Z 进料侧）与成品取料仓（靠 +Z 出料侧）
            AddAutoAssemblerControlZone(
                rootObj.transform, node, "InputBay", "Zone_AssemblerInputBay",
                new Vector3(2.02f, 0.92f, -1.02f), new Vector3(0.42f, 0.54f, 0.54f), onOffCols);

            AddAutoAssemblerControlZone(
                rootObj.transform, node, "OutputBay", "Zone_AssemblerOutputBay",
                new Vector3(2.02f, 0.92f, 1.02f), new Vector3(0.42f, 0.54f, 0.54f), onOffCols);

            RuntimeServices.VisualDecorator.DecoratePrefab(item.UniqueIndex, rootObj, allItems);

            FinalizePlaceableBlockPrefab(
                block,
                new BoxCollider[] { mainCol, consoleCol },
                onOffCols.ToArray());

            return block;
        }

        private static void AddAutoAssemblerControlZone(
            Transform parent,
            AutoAssemblerNode owner,
            string controlId,
            string zoneName,
            Vector3 center,
            Vector3 size,
            List<Collider> onOffCols)
        {
            AutoAssemblerControlNode ctrl;
            GameObject zoneObj = CreateInteractZone<AutoAssemblerControlNode>(
                parent,
                zoneName,
                center,
                size,
                out ctrl);
            ctrl.ownerAssembler = owner;
            ctrl.controlId = controlId;
            BoxCollider bc = zoneObj.GetComponent<BoxCollider>();
            if (bc != null)
            {
                onOffCols.Add(bc);
            }
        }

        private static Item_Base BuildNetExtractorItem(List<Item_Base> allItems)
        {
            Item_Base item = ScriptableObject.CreateInstance<Item_Base>();
            item.name = PluginInfo.ItemNameNetExtractor;
            item.Initialize(PluginInfo.ItemIndexNetExtractor, PluginInfo.ItemNameNetExtractor, 1);

            InitDefaultEmptySettings(item);

            Sprite icon = RuntimeServices.VisualDecorator.LoadItemIcon(PluginInfo.ItemNameNetExtractor);
            item.settings_Inventory = new ItemInstance_Inventory(
                icon,
                "IR/Item/NetExtractor",
                ResolveConfiguredStackSize(PluginInfo.ItemNameNetExtractor));
            item.settings_Inventory.DisplayName = LocalizationStore.T("item.net_extractor.name");
            item.settings_Inventory.Description = LocalizationStore.T("item.net_extractor.desc");

            Item_Base templateItem;
            Block template = FindCleanPlaceableTemplate(allItems, out templateItem);
            if (templateItem != null)
            {
                RegisterPlacementTemplate(item.UniqueIndex, templateItem);
            }
            Block customPrefab = CreateNetExtractorPrefab(template, item, allItems);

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

            item.settings_recipe = BuildConfiguredRecipe(allItems, PluginInfo.ItemNameNetExtractor);
            return item;
        }

        private static Block CreateNetExtractorPrefab(Block template, Item_Base item, List<Item_Base> allItems)
        {
            PlaceableBlockPrefabContext ctx = CreateBasePlaceableBlockPrefab(
                template,
                item,
                "IR_Prefab_NetExtractor",
                DPS.Floor,
                true,
                false,
                Axis.Y,
                true);
            GameObject rootObj = ctx.RootObj;
            Block block = ctx.Block;
            block.snapsToQuads = true;

            // 1×1 (1.50m × 1.50m) 主体碰撞盒：底面 Y >= 0.14m 允许甲板电缆通过
            BoxCollider mainCol = AddSolidBoxCollider(
                rootObj.transform,
                "NetExtractorBodyCollider",
                new Vector3(0f, 0.64f, 0.05f),
                new Vector3(1.22f, 1.00f, 1.18f));

            AddOverlapBox(
                rootObj.transform,
                "NetExtractorOverlapBox",
                ctx.OverlapLayer,
                new Vector3(0f, 0.68f, 0f),
                new Vector3(1.28f, 1.08f, 1.28f));

            NetExtractorNode node = rootObj.AddComponent<NetExtractorNode>();

            // 前置 +Z 1 路标准传送带输出口（Y=0.65m）
            AutomationPortNode.AttachTo(
                rootObj.transform,
                "AutoPort_NetOut",
                "main_out",
                AutomationPortDirection.Output,
                AutomationTransportMedium.SolidBelt,
                new Vector3(0f, IndustrialItemVisuals.StandardConveyorSurfaceY, 0.75f),
                Vector3.forward,
                0.75f);

            List<Collider> onOffCols = new List<Collider>();
            onOffCols.Add(mainCol);

            // 右前独立电源开关区
            AddNetExtractorControlZone(
                rootObj.transform, node, "PowerToggle", "Zone_NetExtractorPower",
                new Vector3(0.48f, 0.98f, 0.56f), new Vector3(0.22f, 0.22f, 0.22f), onOffCols);

            // 顶部单物品过滤盒区
            AddNetExtractorControlZone(
                rootObj.transform, node, "FilterBox", "Zone_NetExtractorFilter",
                new Vector3(0f, 1.24f, 0.10f), new Vector3(0.42f, 0.34f, 0.42f), onOffCols);

            // 左前手动取料口区
            AddNetExtractorControlZone(
                rootObj.transform, node, "OutputHatch", "Zone_NetExtractorOutput",
                new Vector3(-0.42f, 0.92f, 0.54f), new Vector3(0.36f, 0.32f, 0.32f), onOffCols);

            RuntimeServices.VisualDecorator.DecoratePrefab(item.UniqueIndex, rootObj, allItems);

            FinalizePlaceableBlockPrefab(
                block,
                new BoxCollider[] { mainCol },
                onOffCols.ToArray());

            return block;
        }

        private static void AddNetExtractorControlZone(
            Transform parent,
            NetExtractorNode owner,
            string controlId,
            string zoneName,
            Vector3 center,
            Vector3 size,
            List<Collider> onOffCols)
        {
            NetExtractorControlNode ctrl;
            GameObject zoneObj = CreateInteractZone<NetExtractorControlNode>(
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
    }
}
