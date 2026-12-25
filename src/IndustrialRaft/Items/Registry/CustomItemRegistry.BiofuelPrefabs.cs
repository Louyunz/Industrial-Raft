using System.Collections.Generic;
using IndustrialRaft.Compat;
using IndustrialRaft.Core;
using IndustrialRaft.Machines.Biofuel;
using IndustrialRaft.Systems.Logistics;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Items
{
    public static partial class CustomItemRegistry
    {
        private static Item_Base BuildBiofuelFactoryItem(List<Item_Base> allItems)
        {
            Item_Base item = ScriptableObject.CreateInstance<Item_Base>();
            item.name = PluginInfo.ItemNameBiofuelFactory;
            item.Initialize(PluginInfo.ItemIndexBiofuelFactory, PluginInfo.ItemNameBiofuelFactory, 1);

            InitDefaultEmptySettings(item);

            Sprite icon = RuntimeServices.VisualDecorator.LoadItemIcon(PluginInfo.ItemNameBiofuelFactory);
            item.settings_Inventory = new ItemInstance_Inventory(
                icon,
                "IR/Item/BiofuelFactory",
                ResolveConfiguredStackSize(PluginInfo.ItemNameBiofuelFactory));
            item.settings_Inventory.DisplayName = "工业生物燃料工厂";
            item.settings_Inventory.Description = "3×3 自动化生物燃料精炼机组，左右双通用进料口可自动分拣生食生物质与蜂蜜，经发酵精馏产出生物燃料；支持后置燃油管道直供原版油箱与涡轮发电机，同时可自动灌装罐装生物燃料送上传送带";

            Item_Base templateItem;
            Block template = FindCleanPlaceableTemplate(allItems, out templateItem);
            if (templateItem != null)
            {
                RegisterPlacementTemplate(item.UniqueIndex, templateItem);
            }
            Block customPrefab = CreateBiofuelFactoryPrefab(template, item, allItems);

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

            item.settings_recipe = BuildConfiguredRecipe(allItems, PluginInfo.ItemNameBiofuelFactory);
            return item;
        }

        private static Block CreateBiofuelFactoryPrefab(Block template, Item_Base item, List<Item_Base> allItems)
        {
            PlaceableBlockPrefabContext ctx = CreateBasePlaceableBlockPrefab(
                template,
                item,
                "IR_Prefab_BiofuelFactory",
                DPS.Floor,
                true,
                false,
                Axis.Y,
                true);

            // 复合贴合实体碰撞盒（底面均抬高至 Y >= 0.14m 以允许甲板电缆共位穿行）
            BoxCollider skidCol = AddSolidBoxCollider(
                ctx.RootObj.transform,
                "BiofuelSkidCol",
                new Vector3(0f, 0.24f, 0f),
                new Vector3(4.06f, 0.20f, 4.06f));

            BoxCollider fermenterCol = AddSolidBoxCollider(
                ctx.RootObj.transform,
                "BiofuelFermenterCol",
                new Vector3(-0.35f, 1.32f, -0.55f),
                new Vector3(2.90f, 2.10f, 2.15f));

            BoxCollider columnCol = AddSolidBoxCollider(
                ctx.RootObj.transform,
                "BiofuelDistillColumnCol",
                new Vector3(1.25f, 1.65f, -0.95f),
                new Vector3(1.15f, 2.75f, 1.20f));

            BoxCollider bottlingCol = AddSolidBoxCollider(
                ctx.RootObj.transform,
                "BiofuelBottlingCol",
                new Vector3(-0.75f, 0.92f, 1.28f),
                new Vector3(1.85f, 1.38f, 1.25f));

            BoxCollider consoleCol = AddSolidBoxCollider(
                ctx.RootObj.transform,
                "BiofuelConsoleCol",
                new Vector3(1.25f, 0.86f, 1.48f),
                new Vector3(0.95f, 1.34f, 0.95f));

            AddOverlapBox(
                ctx.RootObj.transform,
                "BiofuelFactoryOverlapBox",
                ctx.OverlapLayer,
                new Vector3(0f, 1.34f, 0f),
                new Vector3(4.12f, 2.40f, 4.12f));

            BiofuelFactoryNode factoryNode = ctx.RootObj.AddComponent<BiofuelFactoryNode>();

            // 左右双通用传送带进料口（生食生物质与蜂蜜均可从任意一侧进入并自动分槽）
            AutomationPortNode.AttachTo(
                ctx.RootObj.transform,
                "AutoPort_IntakeLeft",
                "intake_left",
                AutomationPortDirection.Input,
                AutomationTransportMedium.SolidBelt,
                new Vector3(-2.10f, IndustrialItemVisuals.StandardConveyorSurfaceY, -0.75f),
                Vector3.left,
                0.76f);

            AutomationPortNode.AttachTo(
                ctx.RootObj.transform,
                "AutoPort_IntakeRight",
                "intake_right",
                AutomationPortDirection.Input,
                AutomationTransportMedium.SolidBelt,
                new Vector3(2.10f, IndustrialItemVisuals.StandardConveyorSurfaceY, -0.75f),
                Vector3.right,
                0.76f);

            // 左前成品罐装生物燃料出料口
            AutomationPortNode.AttachTo(
                ctx.RootObj.transform,
                "AutoPort_FuelOut",
                "fuel_out",
                AutomationPortDirection.Output,
                AutomationTransportMedium.SolidBelt,
                new Vector3(-0.75f, IndustrialItemVisuals.StandardConveyorSurfaceY, 2.10f),
                Vector3.forward,
                0.76f);

            RaycastInteractable raycast = ctx.RootObj.GetComponent<RaycastInteractable>();
            if (raycast == null)
            {
                raycast = ctx.RootObj.AddComponent<RaycastInteractable>();
            }
            raycast.InitRaycastables();

            GameObject interactObj = new GameObject("BiofuelFactoryInteractTrigger");
            interactObj.transform.SetParent(ctx.RootObj.transform, false);
            interactObj.transform.localPosition = Vector3.zero;
            int interactLayer = RaftGameFacade.InteractLayer;
            if (interactLayer >= 0)
            {
                interactObj.layer = interactLayer;
            }

            // 覆盖主发酵罐与左前灌装/视液镜区，严格避开右前模块化控制台（X > 0.70, Z > 0.90）
            BoxCollider interactMainCol = interactObj.AddComponent<BoxCollider>();
            interactMainCol.isTrigger = true;
            interactMainCol.center = new Vector3(-0.20f, 1.25f, -0.45f);
            interactMainCol.size = new Vector3(3.40f, 2.10f, 2.20f);

            BoxCollider interactFrontLeftCol = interactObj.AddComponent<BoxCollider>();
            interactFrontLeftCol.isTrigger = true;
            interactFrontLeftCol.center = new Vector3(-0.75f, 0.95f, 1.25f);
            interactFrontLeftCol.size = new Vector3(2.10f, 1.50f, 1.30f);

            RaycastInteractable_Redirect redirect = interactObj.AddComponent<RaycastInteractable_Redirect>();
            redirect.SetRaycastInteractableTarget(raycast);
            factoryNode.interactTriggerObject = interactObj;

            RuntimeServices.VisualDecorator.DecoratePrefab(item.UniqueIndex, ctx.RootObj, allItems);

            FinalizePlaceableBlockPrefab(
                ctx.Block,
                new BoxCollider[] { skidCol, fermenterCol, columnCol, bottlingCol, consoleCol },
                new Collider[] { skidCol, fermenterCol, columnCol, bottlingCol, consoleCol, interactMainCol, interactFrontLeftCol });

            return ctx.Block;
        }
    }
}
