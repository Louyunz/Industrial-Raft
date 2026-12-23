using System.Collections.Generic;
using IndustrialRaft.Core;
using IndustrialRaft.Machines;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Items
{
    public static partial class CustomItemRegistry
    {
        private static Item_Base BuildGeneEditorItem(List<Item_Base> allItems)
        {
            Item_Base item = ScriptableObject.CreateInstance<Item_Base>();
            item.name = PluginInfo.ItemNameGeneEditor;
            item.Initialize(PluginInfo.ItemIndexGeneEditor, PluginInfo.ItemNameGeneEditor, 1);

            InitDefaultEmptySettings(item);

            Sprite icon = RuntimeServices.VisualDecorator.LoadItemIcon(PluginInfo.ItemNameGeneEditor);
            item.settings_Inventory = new ItemInstance_Inventory(icon, "IR/Item/GeneEditor", ResolveConfiguredStackSize(PluginInfo.ItemNameGeneEditor));
            item.settings_Inventory.DisplayName = LocalizationStore.T("item.gene_editor.name");
            item.settings_Inventory.Description = LocalizationStore.T("item.gene_editor.desc");

            Item_Base templateItem;
            Block template = FindCleanPlaceableTemplate(allItems, out templateItem);
            if (templateItem != null)
            {
                RegisterPlacementTemplate(item.UniqueIndex, templateItem);
            }
            Block customPrefab = CreateGeneEditorPrefab(template, item, allItems);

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

            item.settings_recipe = BuildConfiguredRecipe(allItems, PluginInfo.ItemNameGeneEditor);
            return item;
        }

        private static Item_Base BuildGeneDataDiskItem(List<Item_Base> allItems)
        {
            Item_Base item = ScriptableObject.CreateInstance<Item_Base>();
            item.name = PluginInfo.ItemNameGeneDataDisk;
            // maxUses = 1：无耐久条，基因数据直接编码在 exclusiveString 中并在物品悬浮信息展示
            item.Initialize(PluginInfo.ItemIndexGeneDataDisk, PluginInfo.ItemNameGeneDataDisk, 1);

            InitDefaultEmptySettings(item);

            Sprite icon = RuntimeServices.VisualDecorator.LoadItemIcon(PluginInfo.ItemNameGeneDataDisk);
            item.settings_Inventory = new ItemInstance_Inventory(icon, "IR/Item/GeneDataDisk", ResolveConfiguredStackSize(PluginInfo.ItemNameGeneDataDisk));
            item.settings_Inventory.DisplayName = LocalizationStore.T("item.gene_data_disk.name");
            item.settings_Inventory.Description = LocalizationStore.T("item.gene_data_disk.desc");
            item.settings_recipe = BuildConfiguredRecipe(allItems, PluginInfo.ItemNameGeneDataDisk);
            return item;
        }

        private static Block CreateGeneEditorPrefab(Block template, Item_Base item, List<Item_Base> allItems)
        {
            PlaceableBlockPrefabContext ctx = CreateBasePlaceableBlockPrefab(
                template,
                item,
                "IR_Prefab_GeneEditor",
                DPS.Floor,
                true,
                false,
                Axis.Y,
                true);
            GameObject rootObj = ctx.RootObj;
            Block block = ctx.Block;
            block.snapsToQuads = true;

            // 工作台主体碰撞盒：底面抬高至 Y >= 0.14m，允许 0.04m 甲板电缆无碰撞穿过
            BoxCollider baseCol = AddSolidBoxCollider(
                rootObj.transform,
                "GeneEditorBaseCol",
                new Vector3(0f, 0.52f, 0f),
                new Vector3(2.04f, 0.76f, 0.88f));

            // 右侧终端背板碰撞盒：严格收缩在 Z <= 0.14 以内，绝不遮挡前方的 4 颗物理按键与磁盘插槽
            BoxCollider backCol = AddSolidBoxCollider(
                rootObj.transform,
                "GeneEditorTerminalBackCol",
                new Vector3(0.56f, 1.32f, -0.02f),
                new Vector3(0.64f, 0.80f, 0.28f));

            AddOverlapBox(
                rootObj.transform,
                "GeneEditorOverlapBox",
                ctx.OverlapLayer,
                new Vector3(0f, 0.95f, 0f),
                new Vector3(2.10f, 1.85f, 0.96f));

            GeneEditorNode node = rootObj.GetComponent<GeneEditorNode>();
            if (node == null)
            {
                node = rootObj.AddComponent<GeneEditorNode>();
            }

            // 左侧玻璃样本舱 3D 植物预览锚点（Blender (0.58, -0.02, 1.02) -> Unity (-0.58, 1.02, +0.02)）
            GameObject stageAnchorObj = new GameObject("SpecimenStageAnchor");
            stageAnchorObj.transform.SetParent(rootObj.transform, false);
            stageAnchorObj.transform.localPosition = new Vector3(-0.58f, 1.02f, 0.02f);
            stageAnchorObj.transform.localRotation = Quaternion.identity;
            node.specimenStageAnchor = stageAnchorObj.transform;

            List<Collider> onOffCols = new List<Collider>();
            onOffCols.Add(baseCol);
            onOffCols.Add(backCol);

            // 6 处独立物理交互区（完全裸露在主碰撞盒之外，按键判定箱贴合键帽斜台且彼此留隙不串键）
            AddGeneEditorZone(rootObj.transform, node, GeneEditorZoneKind.SpecimenChamber, "Zone_SpecimenChamber", new Vector3(-0.58f, 1.24f, 0.02f), new Vector3(0.56f, 0.68f, 0.56f), onOffCols);
            AddGeneEditorZone(rootObj.transform, node, GeneEditorZoneKind.DiskDrive,       "Zone_DiskDrive",       new Vector3(0.00f,  1.12f, 0.30f), new Vector3(0.36f, 0.28f, 0.28f), onOffCols);
            AddGeneEditorZone(rootObj.transform, node, GeneEditorZoneKind.BtnExtract,      "Zone_BtnExtract",      new Vector3(0.35f,  1.07f, 0.34f), new Vector3(0.125f, 0.085f, 0.16f), onOffCols);
            AddGeneEditorZone(rootObj.transform, node, GeneEditorZoneKind.BtnSplice,       "Zone_BtnSplice",       new Vector3(0.49f,  1.07f, 0.34f), new Vector3(0.125f, 0.085f, 0.16f), onOffCols);
            AddGeneEditorZone(rootObj.transform, node, GeneEditorZoneKind.BtnSelect,       "Zone_BtnSelect",       new Vector3(0.63f,  1.07f, 0.34f), new Vector3(0.125f, 0.085f, 0.16f), onOffCols);
            AddGeneEditorZone(rootObj.transform, node, GeneEditorZoneKind.BtnErase,        "Zone_BtnErase",        new Vector3(0.77f,  1.07f, 0.34f), new Vector3(0.125f, 0.085f, 0.16f), onOffCols);

            RuntimeServices.VisualDecorator.DecoratePrefab(item.UniqueIndex, rootObj, allItems);

            FinalizePlaceableBlockPrefab(
                block,
                new BoxCollider[] { baseCol, backCol },
                onOffCols.ToArray());

            return block;
        }

        private static void AddGeneEditorZone(
            Transform parent,
            GeneEditorNode owner,
            GeneEditorZoneKind kind,
            string zoneName,
            Vector3 center,
            Vector3 size,
            List<Collider> onOffCols)
        {
            GeneEditorInteractZone zone;
            GameObject zoneObj = CreateInteractZone<GeneEditorInteractZone>(
                parent,
                zoneName,
                center,
                size,
                out zone);
            zone.ownerNode = owner;
            zone.zoneKind = kind;
            BoxCollider col = zoneObj.GetComponent<BoxCollider>();
            if (col != null)
            {
                onOffCols.Add(col);
            }
        }
    }
}
