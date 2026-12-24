using System.Collections.Generic;
using IndustrialRaft.Compat;
using IndustrialRaft.Core;
using IndustrialRaft.Machines;
using UnityEngine;

namespace IndustrialRaft.Items
{
    public static partial class CustomItemRegistry
    {
        private static Item_Base BuildIndustrialDesalinatorItem(List<Item_Base> allItems)
        {
            Item_Base item = ScriptableObject.CreateInstance<Item_Base>();
            item.name = PluginInfo.ItemNameIndustrialDesalinator;
            item.Initialize(PluginInfo.ItemIndexIndustrialDesalinator, PluginInfo.ItemNameIndustrialDesalinator, 1);

            InitDefaultEmptySettings(item);

            Sprite icon = RuntimeServices.VisualDecorator.LoadItemIcon(PluginInfo.ItemNameIndustrialDesalinator);
            item.settings_Inventory = new ItemInstance_Inventory(
                icon,
                "IR/Item/IndustrialDesalinator",
                ResolveConfiguredStackSize(PluginInfo.ItemNameIndustrialDesalinator));
            item.settings_Inventory.DisplayName = "工业反渗透净水机";
            item.settings_Inventory.Description = "T2/T3 高通量电动反渗透海水淡化设备。置于海平面木筏边缘或水口旁自动吸水（或手动倒入海水），通电后持续产出淡水并经后方水管法兰直供工业淡水管网。";

            Item_Base templateItem;
            Block template = FindCleanPlaceableTemplate(allItems, out templateItem);
            if (templateItem != null)
            {
                RegisterPlacementTemplate(item.UniqueIndex, templateItem);
            }
            Block customPrefab = CreateIndustrialDesalinatorPrefab(template, item, allItems);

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

            item.settings_recipe = BuildConfiguredRecipe(allItems, PluginInfo.ItemNameIndustrialDesalinator);
            return item;
        }

        private static Block CreateIndustrialDesalinatorPrefab(Block template, Item_Base item, List<Item_Base> allItems)
        {
            PlaceableBlockPrefabContext ctx = CreateBasePlaceableBlockPrefab(
                template,
                item,
                "IR_Prefab_IndustrialDesalinator",
                DPS.Floor,
                true,
                false,
                Axis.Y,
                true);

            // 贴合 3D 轮廓的 5 块复合碰撞箱（底部留出 Y >= 0.14m 甲板走线净空，前部低矮区不再存在 2.18m 空气墙）
            BoxCollider skidCol = AddSolidBoxCollider(
                ctx.RootObj.transform,
                "DesalinatorSkidCol",
                new Vector3(0f, 0.11f, 0f),
                new Vector3(2.68f, 0.18f, 2.68f));

            BoxCollider rackCol = AddSolidBoxCollider(
                ctx.RootObj.transform,
                "DesalinatorRackCol",
                new Vector3(0f, 1.15f, -0.68f),
                new Vector3(2.36f, 2.02f, 1.08f));

            BoxCollider filterCol = AddSolidBoxCollider(
                ctx.RootObj.transform,
                "DesalinatorFilterCol",
                new Vector3(-0.65f, 0.84f, 0.64f),
                new Vector3(1.10f, 1.40f, 0.88f));

            BoxCollider pumpCol = AddSolidBoxCollider(
                ctx.RootObj.transform,
                "DesalinatorPumpCol",
                new Vector3(0.17f, 0.46f, 0.53f),
                new Vector3(0.54f, 0.64f, 1.02f));

            BoxCollider consoleSurgeCol = AddSolidBoxCollider(
                ctx.RootObj.transform,
                "DesalinatorConsoleSurgeCol",
                new Vector3(0.82f, 0.79f, 0.57f),
                new Vector3(0.72f, 1.30f, 1.42f));

            AddOverlapBox(
                ctx.RootObj.transform,
                "DesalinatorOverlapBox",
                ctx.OverlapLayer,
                new Vector3(0f, 1.08f, -0.04f),
                new Vector3(2.68f, 1.96f, 2.64f));

            IndustrialDesalinatorNode desalNode = ctx.RootObj.AddComponent<IndustrialDesalinatorNode>();

            RaycastInteractable raycast = ctx.RootObj.GetComponent<RaycastInteractable>();
            if (raycast == null)
            {
                raycast = ctx.RootObj.AddComponent<RaycastInteractable>();
            }
            raycast.InitRaycastables();

            GameObject interactObj = new GameObject("DesalinatorInteractTrigger");
            interactObj.transform.SetParent(ctx.RootObj.transform, false);
            interactObj.transform.localPosition = Vector3.zero;
            int interactLayer = RaftGameFacade.InteractLayer;
            if (interactLayer >= 0)
            {
                interactObj.layer = interactLayer;
            }
            // 仅覆盖后部反渗透膜组与左前预过滤/视液镜区域，避开右前独立操作控制台（X > 0.36, Z > 0.35）以防遮挡面板零件射线
            BoxCollider interactRearCol = interactObj.AddComponent<BoxCollider>();
            interactRearCol.isTrigger = true;
            interactRearCol.center = new Vector3(0f, 1.05f, -0.45f);
            interactRearCol.size = new Vector3(2.46f, 1.90f, 1.48f);

            BoxCollider interactFrontLeftCol = interactObj.AddComponent<BoxCollider>();
            interactFrontLeftCol.isTrigger = true;
            interactFrontLeftCol.center = new Vector3(-0.42f, 0.80f, 0.72f);
            interactFrontLeftCol.size = new Vector3(1.56f, 1.42f, 0.98f);

            RaycastInteractable_Redirect redirect = interactObj.AddComponent<RaycastInteractable_Redirect>();
            redirect.SetRaycastInteractableTarget(raycast);
            desalNode.interactTriggerObject = interactObj;

            RuntimeServices.VisualDecorator.DecoratePrefab(item.UniqueIndex, ctx.RootObj, allItems);

            FinalizePlaceableBlockPrefab(
                ctx.Block,
                new BoxCollider[] { skidCol, rackCol, filterCol, pumpCol, consoleSurgeCol },
                new Collider[] { skidCol, rackCol, filterCol, pumpCol, consoleSurgeCol, interactRearCol, interactFrontLeftCol });

            return ctx.Block;
        }

        private static Item_Base BuildWaterTankItem(List<Item_Base> allItems)
        {
            Item_Base item = ScriptableObject.CreateInstance<Item_Base>();
            item.name = PluginInfo.ItemNameWaterTank;
            item.Initialize(PluginInfo.ItemIndexWaterTank, PluginInfo.ItemNameWaterTank, 1);

            InitDefaultEmptySettings(item);

            Sprite icon = RuntimeServices.VisualDecorator.LoadItemIcon(PluginInfo.ItemNameWaterTank);
            item.settings_Inventory = new ItemInstance_Inventory(
                icon,
                "IR/Item/WaterTank",
                ResolveConfiguredStackSize(PluginInfo.ItemNameWaterTank));
            item.settings_Inventory.DisplayName = "工业储水罐";
            item.settings_Inventory.Description = "T2 大容量无源淡水缓冲罐，前后双法兰直连工业淡水管网。自动储备净水机产出并在断电或停机时继续为超算水冷、洗矿机与洒水器平稳供水，罐体液位窗实时反映储量。";

            Item_Base templateItem;
            Block template = FindCleanPlaceableTemplate(allItems, out templateItem);
            if (templateItem != null)
            {
                RegisterPlacementTemplate(item.UniqueIndex, templateItem);
            }
            Block customPrefab = CreateWaterTankPrefab(template, item, allItems);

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

            item.settings_recipe = BuildConfiguredRecipe(allItems, PluginInfo.ItemNameWaterTank);
            return item;
        }

        private static Block CreateWaterTankPrefab(Block template, Item_Base item, List<Item_Base> allItems)
        {
            PlaceableBlockPrefabContext ctx = CreateBasePlaceableBlockPrefab(
                template,
                item,
                "IR_Prefab_WaterTank",
                DPS.Floor,
                true,
                false,
                Axis.Y,
                true);

            BoxCollider mainCollider = AddSolidBoxCollider(
                ctx.RootObj.transform,
                "WaterTankBodyCollider",
                new Vector3(0f, 1.05f, 0f),
                new Vector3(1.16f, 2.10f, 1.16f));

            AddOverlapBox(
                ctx.RootObj.transform,
                "WaterTankOverlapBox",
                ctx.OverlapLayer,
                new Vector3(0f, 1.02f, 0f),
                new Vector3(1.08f, 1.96f, 1.08f));

            IndustrialWaterTankNode tankNode = ctx.RootObj.AddComponent<IndustrialWaterTankNode>();

            RaycastInteractable raycast = ctx.RootObj.GetComponent<RaycastInteractable>();
            if (raycast == null)
            {
                raycast = ctx.RootObj.AddComponent<RaycastInteractable>();
            }
            raycast.InitRaycastables();

            GameObject interactObj = new GameObject("WaterTankInteractTrigger");
            interactObj.transform.SetParent(ctx.RootObj.transform, false);
            interactObj.transform.localPosition = Vector3.zero;
            int interactLayer = RaftGameFacade.InteractLayer;
            if (interactLayer >= 0)
            {
                interactObj.layer = interactLayer;
            }
            BoxCollider interactCol = interactObj.AddComponent<BoxCollider>();
            interactCol.isTrigger = true;
            interactCol.center = new Vector3(0f, 1.06f, 0f);
            interactCol.size = new Vector3(1.24f, 2.16f, 1.24f);
            RaycastInteractable_Redirect redirect = interactObj.AddComponent<RaycastInteractable_Redirect>();
            redirect.SetRaycastInteractableTarget(raycast);
            tankNode.interactTriggerObject = interactObj;

            RuntimeServices.VisualDecorator.DecoratePrefab(item.UniqueIndex, ctx.RootObj, allItems);

            FinalizePlaceableBlockPrefab(
                ctx.Block,
                new BoxCollider[] { mainCollider },
                new Collider[] { mainCollider, interactCol });

            return ctx.Block;
        }
    }
}
