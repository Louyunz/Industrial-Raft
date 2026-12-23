using System.Collections.Generic;
using IndustrialRaft.Core;
using IndustrialRaft.Machines;
using UnityEngine;

namespace IndustrialRaft.Items
{
    public static partial class CustomItemRegistry
    {
        private static Item_Base BuildEjectionSeatItem(List<Item_Base> allItems)
        {
            Item_Base item = ScriptableObject.CreateInstance<Item_Base>();
            item.name = PluginInfo.ItemNameEjectionSeat;
            item.Initialize(PluginInfo.ItemIndexEjectionSeat, PluginInfo.ItemNameEjectionSeat, 2);

            InitDefaultEmptySettings(item);

            Sprite icon = RuntimeServices.VisualDecorator.LoadItemIcon(PluginInfo.ItemNameEjectionSeat);
            item.settings_Inventory = new ItemInstance_Inventory(icon, "IR/Item/EjectionSeat", ResolveConfiguredStackSize(PluginInfo.ItemNameEjectionSeat));
            item.settings_Inventory.DisplayName = "电磁弹射座椅";
            item.settings_Inventory.Description = "2×2 甲板重型电磁线性弹射座椅。";

            Item_Base templateItem;
            Block template = FindCleanPlaceableTemplate(allItems, out templateItem);
            if (templateItem != null)
            {
                RegisterPlacementTemplate(item.UniqueIndex, templateItem);
            }
            Block customPrefab = CreateEjectionSeatPrefab(template, item, allItems);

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

            item.settings_recipe = BuildConfiguredRecipe(allItems, PluginInfo.ItemNameEjectionSeat);
            return item;
        }

        private static Block CreateEjectionSeatPrefab(Block template, Item_Base item, List<Item_Base> allItems)
        {
            PlaceableBlockPrefabContext ctx = CreateBasePlaceableBlockPrefab(
                template,
                item,
                "IR_Prefab_EjectionSeat",
                DPS.Floor,
                true,
                false,
                Axis.Y,
                true);
            GameObject rootObj = ctx.RootObj;
            Block block = ctx.Block;
            block.snapsToQuads = true;

            // 实体碰撞盒底面抬高至 Y >= 0.14m，允许 0.04m 甲板电缆无碰撞共位
            BoxCollider baseCol = AddSolidBoxCollider(
                rootObj.transform,
                "EjectionSeatBaseCol",
                new Vector3(0f, 0.28f, 0f),
                new Vector3(2.60f, 0.28f, 2.60f));

            // 终端底座与屏幕背后碰撞盒严格收缩在 Z <= 0.94 以内，绝不包裹/遮挡前方的 9 颗物理按键！
            BoxCollider termCol = AddSolidBoxCollider(
                rootObj.transform,
                "EjectionTerminalCol",
                new Vector3(1.12f, 0.78f, 0.80f),
                new Vector3(0.58f, 1.28f, 0.28f));

            AddOverlapBox(
                rootObj.transform,
                "EjectionSeatOverlapBox",
                ctx.OverlapLayer,
                new Vector3(0f, 1.15f, 0f),
                new Vector3(2.66f, 2.02f, 2.66f));

            EjectionSeatNode node = rootObj.GetComponent<EjectionSeatNode>();
            if (node == null)
            {
                node = rootObj.AddComponent<EjectionSeatNode>();
            }

            List<Collider> onOffCols = new List<Collider>();
            onOffCols.Add(baseCol);
            onOffCols.Add(termCol);

            // 9 颗附属终端物理 3D 按键的独立射线交互区（完全裸露在 termCol 之外，准星直接命中）
            // 坐标系：Blender (bx, by, bz) -> Unity (-bx, bz, -by)
            // 终端中心 Blender (-1.12, -0.92, 0) -> Unity (+1.12, 0, +0.92)
            float tx = 1.12f;
            float tz = 0.92f;
            AddTerminalButtonZone(rootObj.transform, node, "Power",     new Vector3(tx + 0.23f, 1.005f, tz + 0.145f), new Vector3(0.084f, 0.055f, 0.125f), onOffCols);
            AddTerminalButtonZone(rootObj.transform, node, "PitchUp",   new Vector3(tx + 0.11f, 1.005f, tz + 0.090f), new Vector3(0.084f, 0.055f, 0.084f), onOffCols);
            AddTerminalButtonZone(rootObj.transform, node, "PitchDown", new Vector3(tx + 0.11f, 1.005f, tz + 0.200f), new Vector3(0.084f, 0.055f, 0.084f), onOffCols);
            AddTerminalButtonZone(rootObj.transform, node, "YawRight",  new Vector3(tx + 0.01f, 1.005f, tz + 0.090f), new Vector3(0.084f, 0.055f, 0.084f), onOffCols);
            AddTerminalButtonZone(rootObj.transform, node, "YawLeft",   new Vector3(tx + 0.01f, 1.005f, tz + 0.200f), new Vector3(0.084f, 0.055f, 0.084f), onOffCols);
            AddTerminalButtonZone(rootObj.transform, node, "SpeedUp",   new Vector3(tx - 0.09f, 1.005f, tz + 0.090f), new Vector3(0.084f, 0.055f, 0.084f), onOffCols);
            AddTerminalButtonZone(rootObj.transform, node, "SpeedDown", new Vector3(tx - 0.09f, 1.005f, tz + 0.200f), new Vector3(0.084f, 0.055f, 0.084f), onOffCols);
            AddTerminalButtonZone(rootObj.transform, node, "TimerUp",   new Vector3(tx - 0.19f, 1.005f, tz + 0.090f), new Vector3(0.084f, 0.055f, 0.084f), onOffCols);
            AddTerminalButtonZone(rootObj.transform, node, "TimerDown", new Vector3(tx - 0.19f, 1.005f, tz + 0.200f), new Vector3(0.084f, 0.055f, 0.084f), onOffCols);

            // 视觉装配（含 YawPivot / PitchPivot / CarriagePivot + 克隆原版沙发）
            RuntimeServices.VisualDecorator.DecoratePrefab(item.UniqueIndex, rootObj, allItems);

            // 沙发座舱交互区挂在 CarriagePivot 上，随轨道转向与仰角同步运动
            Transform seatZoneParent = node.carriagePivot != null ? node.carriagePivot : rootObj.transform;
            Vector3 seatZoneCenter = node.carriagePivot != null ? new Vector3(0f, 0.45f, 0f) : new Vector3(0f, 1.45f, 0f);
            EjectionSeatInteractZone seatZone;
            GameObject seatZoneObj = CreateInteractZone<EjectionSeatInteractZone>(
                seatZoneParent,
                "EjectionSeatInteract",
                seatZoneCenter,
                new Vector3(1.15f, 1.05f, 1.15f),
                out seatZone);
            seatZone.ownerNode = node;
            BoxCollider seatZoneCol = seatZoneObj.GetComponent<BoxCollider>();
            if (seatZoneCol != null)
            {
                onOffCols.Add(seatZoneCol);
            }

            FinalizePlaceableBlockPrefab(
                block,
                new BoxCollider[] { baseCol, termCol },
                onOffCols.ToArray());

            return block;
        }

        private static void AddTerminalButtonZone(
            Transform parent,
            EjectionSeatNode owner,
            string controlId,
            Vector3 center,
            Vector3 size,
            List<Collider> onOffCols)
        {
            EjectionTerminalButtonNode btn;
            GameObject zoneObj = CreateInteractZone<EjectionTerminalButtonNode>(
                parent,
                "BtnZone_" + controlId,
                center,
                size,
                out btn);
            btn.controlId = controlId;
            btn.ownerNode = owner;
            BoxCollider col = zoneObj.GetComponent<BoxCollider>();
            if (col != null)
            {
                onOffCols.Add(col);
            }
        }
    }
}
