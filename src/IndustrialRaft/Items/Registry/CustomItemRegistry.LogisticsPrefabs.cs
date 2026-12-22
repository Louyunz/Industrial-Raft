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
        private static Item_Base BuildConveyorBeltItem(List<Item_Base> allItems)
        {
            Item_Base item = ScriptableObject.CreateInstance<Item_Base>();
            item.name = PluginInfo.ItemNameConveyorBelt;
            item.Initialize(PluginInfo.ItemIndexConveyorBelt, PluginInfo.ItemNameConveyorBelt, 1);

            InitDefaultEmptySettings(item);

            Sprite icon = RuntimeServices.VisualDecorator.LoadItemIcon(PluginInfo.ItemNameConveyorBelt);
            item.settings_Inventory = new ItemInstance_Inventory(icon, "IR/Item/ConveyorBelt", ResolveConfiguredStackSize(PluginInfo.ItemNameConveyorBelt));
            item.settings_Inventory.DisplayName = "自动化传送带";
            item.settings_Inventory.Description = "连续点对点工业传送带（单件可连接最长 10m）。手持左键依次点击起点（机器出料口/储物箱/传送带末端/甲板）与终点即可自动生成连续传送带；按 R 切换【优先直线连接 / 优先最短路径】，右键取消或拆除回收；与甲板电线零碰撞可自由共位铺设。";

            item.settings_usable = new ItemInstance_Usable(
                "LMB",
                0.22f,
                0,
                true,
                false,
                PlayerAnimation.Index_5_HoldItem,
                PlayerAnimation.None,
                false,
                false,
                false,
                string.Empty);

            item.settings_recipe = BuildConfiguredRecipe(allItems, PluginInfo.ItemNameConveyorBelt);

            return item;
        }

        private static Item_Base BuildConveyorSplitterItem(List<Item_Base> allItems)
        {
            Item_Base item = ScriptableObject.CreateInstance<Item_Base>();
            item.name = PluginInfo.ItemNameConveyorSplitter;
            item.Initialize(PluginInfo.ItemIndexConveyorSplitter, PluginInfo.ItemNameConveyorSplitter, 1);

            InitDefaultEmptySettings(item);

            Sprite icon = RuntimeServices.VisualDecorator.LoadItemIcon(PluginInfo.ItemNameConveyorSplitter);
            item.settings_Inventory = new ItemInstance_Inventory(icon, "IR/Item/ConveyorSplitter", ResolveConfiguredStackSize(PluginInfo.ItemNameConveyorSplitter));
            item.settings_Inventory.DisplayName = "智能分拣分流器";
            item.settings_Inventory.Description = "1×1 工业三向分拣与均衡分流枢纽（后进，前/左/右三出，底部留空允许甲板电缆无碰撞穿行）。使用连续传送带接入其后方与三向出口；默认轮询均衡分流，对准左/右侧青色过滤箱手持任意物品按 E 即可设定该侧专属分拣过滤（空手按 E 清除）。";

            Item_Base templateItem;
            Block template = FindCleanPlaceableTemplate(allItems, out templateItem);
            if (templateItem != null)
            {
                RegisterPlacementTemplate(item.UniqueIndex, templateItem);
            }
            Block customPrefab = CreateConveyorSplitterPrefab(template, item, allItems);

            item.settings_buildable = new ItemInstance_Buildable(customPrefab, true, true, false);
            item.settings_usable = new ItemInstance_Usable(
                "LMB",
                0.20f,
                0,
                true,
                false,
                PlayerAnimation.Index_1_Point,
                PlayerAnimation.None,
                false,
                false,
                false,
                string.Empty);

            item.settings_recipe = BuildConfiguredRecipe(allItems, PluginInfo.ItemNameConveyorSplitter);

            return item;
        }

        private static Block CreateConveyorSplitterPrefab(Block template, Item_Base item, List<Item_Base> allItems)
        {
            PlaceableBlockPrefabContext ctx = CreateBasePlaceableBlockPrefab(
                template,
                item,
                "IR_Prefab_ConveyorSplitter",
                DPS.Floor,
                true,
                false,
                Axis.Y,
                true);
            GameObject rootObj = ctx.RootObj;
            Block block = ctx.Block;

            BoxCollider colBody = AddSolidBoxCollider(
                rootObj.transform,
                "SplitterBodyCollider",
                new Vector3(0f, 0.75f, 0f),
                new Vector3(1.10f, 1.22f, 1.10f));

            AddOverlapBox(
                rootObj.transform,
                "SplitterOverlapBox",
                ctx.OverlapLayer,
                new Vector3(0f, 0.76f, 0f),
                new Vector3(1.16f, 1.20f, 1.16f));

            ConveyorSplitterNode node = rootObj.AddComponent<ConveyorSplitterNode>();

            AutomationPortNode.AttachTo(rootObj.transform, "AutoPort_SplitIn", "split_in", AutomationPortDirection.Input, AutomationTransportMedium.SolidBelt,
                new Vector3(0f, IndustrialItemVisuals.StandardConveyorSurfaceY, -0.75f), Vector3.back, 0.70f);
            AutomationPortNode.AttachTo(rootObj.transform, "AutoPort_SplitStraight", "split_straight", AutomationPortDirection.Output, AutomationTransportMedium.SolidBelt,
                new Vector3(0f, IndustrialItemVisuals.StandardConveyorSurfaceY, 0.75f), Vector3.forward, 0.70f);
            AutomationPortNode.AttachTo(rootObj.transform, "AutoPort_SplitLeft", "split_left", AutomationPortDirection.Output, AutomationTransportMedium.SolidBelt,
                new Vector3(-0.75f, IndustrialItemVisuals.StandardConveyorSurfaceY, 0f), Vector3.left, 0.70f);
            AutomationPortNode.AttachTo(rootObj.transform, "AutoPort_SplitRight", "split_right", AutomationPortDirection.Output, AutomationTransportMedium.SolidBelt,
                new Vector3(0.75f, IndustrialItemVisuals.StandardConveyorSurfaceY, 0f), Vector3.right, 0.70f);

            int interactLayer = LayerMask.NameToLayer("RaycastInteractable");
            GameObject leftZoneObj = CreateSplitterZone(rootObj.transform, "SplitterInteractLeft", node, SplitterZoneMode.LeftFilter, interactLayer,
                new Vector3(-0.56f, 1.24f, 0f), new Vector3(0.32f, 0.42f, 0.56f));
            GameObject rightZoneObj = CreateSplitterZone(rootObj.transform, "SplitterInteractRight", node, SplitterZoneMode.RightFilter, interactLayer,
                new Vector3(0.56f, 1.24f, 0f), new Vector3(0.32f, 0.42f, 0.56f));
            GameObject mainZoneObj = CreateSplitterZone(rootObj.transform, "SplitterInteractMain", node, SplitterZoneMode.Main, interactLayer,
                new Vector3(0f, 0.76f, 0f), new Vector3(0.78f, 1.12f, 1.28f));

            node.leftInteractZoneObj = leftZoneObj;
            node.rightInteractZoneObj = rightZoneObj;
            node.mainInteractZoneObj = mainZoneObj;

            RuntimeServices.VisualDecorator.DecoratePrefab(item.UniqueIndex, rootObj, allItems);

            BoxCollider cL = leftZoneObj.GetComponent<BoxCollider>();
            BoxCollider cR = rightZoneObj.GetComponent<BoxCollider>();
            BoxCollider cM = mainZoneObj.GetComponent<BoxCollider>();
            FinalizePlaceableBlockPrefab(
                block,
                new BoxCollider[] { colBody },
                new Collider[] { colBody, cL, cR, cM });

            return block;
        }

        private static GameObject CreateSplitterZone(
            Transform parent,
            string name,
            ConveyorSplitterNode owner,
            SplitterZoneMode mode,
            int interactLayer,
            Vector3 center,
            Vector3 size)
        {
            GameObject zoneObj = new GameObject(name);
            zoneObj.transform.SetParent(parent, false);
            if (interactLayer >= 0) zoneObj.layer = interactLayer;

            SplitterInteractZone zone = zoneObj.AddComponent<SplitterInteractZone>();
            zone.ownerNode = owner;
            zone.zoneMode = mode;

            RaycastInteractable rc = zoneObj.AddComponent<RaycastInteractable>();
            rc.InitRaycastables();

            BoxCollider col = zoneObj.AddComponent<BoxCollider>();
            col.isTrigger = true;
            col.center = center;
            col.size = size;
            return zoneObj;
        }

        private static Item_Base BuildStorageHopperItem(List<Item_Base> allItems)
        {
            Item_Base item = ScriptableObject.CreateInstance<Item_Base>();
            item.name = PluginInfo.ItemNameStorageHopper;
            item.Initialize(PluginInfo.ItemIndexStorageHopper, PluginInfo.ItemNameStorageHopper, 1);

            InitDefaultEmptySettings(item);

            Sprite icon = RuntimeServices.VisualDecorator.LoadItemIcon(PluginInfo.ItemNameStorageHopper);
            item.settings_Inventory = new ItemInstance_Inventory(icon, "IR/Item/StorageHopper", ResolveConfiguredStackSize(PluginInfo.ItemNameStorageHopper));
            item.settings_Inventory.DisplayName = "工业漏斗";
            item.settings_Inventory.Description = "安装在原版小/中/大储物箱侧面的自动化装卸漏斗（尺寸与标准传送带 1:1 对齐）。对准箱子任意侧面即可吸附放置；接入出料传送带时自动从箱子提取物品，接入进料传送带时自动向箱子放入物品（无需手动切换方向），对准顶部过滤盒手持物品按 E 可设定专属物品筛选。";

            Item_Base wallTemplateItem;
            Block template = FindWallPlaceableTemplate(allItems, out wallTemplateItem);
            if (template == null)
            {
                Item_Base floorTemplateItem;
                template = FindCleanPlaceableTemplate(allItems, out floorTemplateItem);
            }
            Block customPrefab = CreateStorageHopperPrefab(template, item, allItems);

            item.settings_buildable = new ItemInstance_Buildable(customPrefab, true, true, false);
            item.settings_usable = new ItemInstance_Usable(
                "LMB",
                0.20f,
                0,
                true,
                false,
                PlayerAnimation.Index_1_Point,
                PlayerAnimation.None,
                false,
                false,
                false,
                string.Empty);

            item.settings_recipe = BuildConfiguredRecipe(allItems, PluginInfo.ItemNameStorageHopper);

            return item;
        }

        private static Block CreateStorageHopperPrefab(Block template, Item_Base item, List<Item_Base> allItems)
        {
            PlaceableBlockPrefabContext ctx = CreateBasePlaceableBlockPrefab(
                template,
                item,
                "IR_Prefab_StorageHopper",
                DPS.Wall,
                false,
                true,
                Axis.Z,
                false);
            GameObject rootObj = ctx.RootObj;
            Block block = ctx.Block;

            ConfigureStabilityGizmo(
                rootObj,
                block,
                "HopperChestStableGizmo",
                new Vector3(0f, 0f, -0.10f),
                new Vector3(0.20f, 0.20f, 0.22f));

            BoxCollider colBody = AddSolidBoxCollider(
                rootObj.transform, "HopperBodyCollider", new Vector3(0f, 0.145f, 0.30f), new Vector3(0.82f, 0.53f, 0.56f));

            AddOverlapBox(
                rootObj.transform, "HopperOverlapBox", ctx.OverlapLayer, new Vector3(0f, 0.16f, 0.34f), new Vector3(0.76f, 0.50f, 0.46f));

            StorageHopperNode node = rootObj.AddComponent<StorageHopperNode>();

            AutomationPortNode.AttachTo(
                rootObj.transform,
                "AutoPort_HopperIO",
                "hopper_io",
                AutomationPortDirection.Bidirectional,
                AutomationTransportMedium.SolidBelt,
                new Vector3(0f, 0.0f, 0.58f),
                Vector3.forward,
                0.70f);

            HopperInteractZone filterZone;
            GameObject filterZoneObj = CreateInteractZone<HopperInteractZone>(
                rootObj.transform, "HopperInteractFilter", new Vector3(0f, 0.63f, 0.22f), new Vector3(0.56f, 0.42f, 0.44f), out filterZone);
            filterZone.ownerNode = node;
            filterZone.zoneMode = HopperZoneMode.Filter;

            HopperInteractZone mainZone;
            GameObject mainZoneObj = CreateInteractZone<HopperInteractZone>(
                rootObj.transform, "HopperInteractMain", new Vector3(0f, 0.14f, 0.31f), new Vector3(0.86f, 0.56f, 0.60f), out mainZone);
            mainZone.ownerNode = node;
            mainZone.zoneMode = HopperZoneMode.Main;

            node.filterInteractZoneObj = filterZoneObj;
            node.mainInteractZoneObj = mainZoneObj;

            RuntimeServices.VisualDecorator.DecoratePrefab(item.UniqueIndex, rootObj, allItems);

            FinalizePlaceableBlockPrefab(
                block,
                new BoxCollider[] { colBody },
                new Collider[] { colBody, filterZoneObj.GetComponent<BoxCollider>(), mainZoneObj.GetComponent<BoxCollider>() });

            return block;
        }
    }
}
