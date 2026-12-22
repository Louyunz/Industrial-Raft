using System.Collections.Generic;
using IndustrialRaft.Compat;
using IndustrialRaft.Core;
using IndustrialRaft.Machines;
using UnityEngine;

namespace IndustrialRaft.Items
{
    public static partial class CustomItemRegistry
    {
        private static Item_Base BuildSmallSprinklerItem(List<Item_Base> allItems)
        {
            Item_Base item = ScriptableObject.CreateInstance<Item_Base>();
            item.name = PluginInfo.ItemNameSmallSprinkler;
            item.Initialize(PluginInfo.ItemIndexSmallSprinkler, PluginInfo.ItemNameSmallSprinkler, 1);

            InitDefaultEmptySettings(item);

            Sprite icon = RuntimeServices.VisualDecorator.LoadItemIcon(PluginInfo.ItemNameSmallSprinkler);
            item.settings_Inventory = new ItemInstance_Inventory(
                icon,
                "IR/Item/SmallSprinkler",
                ResolveConfiguredStackSize(PluginInfo.ItemNameSmallSprinkler));
            item.settings_Inventory.DisplayName = "小型洒水器";
            item.settings_Inventory.Description = "工业 5×5 正方形区域自动洒水器（水电双供：喷洒 30W / 待机 5W，仅限淡水）。支持后方 -Z 接入原版淡水管网或手持淡水容器按 E 灌水。";

            Item_Base templateItem;
            Block template = FindCleanPlaceableTemplate(allItems, out templateItem);
            if (templateItem != null)
            {
                RegisterPlacementTemplate(item.UniqueIndex, templateItem);
            }
            Block customPrefab = CreateSmallSprinklerPrefab(template, item, allItems);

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

            item.settings_recipe = BuildConfiguredRecipe(allItems, PluginInfo.ItemNameSmallSprinkler);
            return item;
        }

        private static Block CreateSmallSprinklerPrefab(Block template, Item_Base item, List<Item_Base> allItems)
        {
            PlaceableBlockPrefabContext ctx = CreateBasePlaceableBlockPrefab(
                template,
                item,
                "IR_Prefab_SmallSprinkler",
                DPS.Floor,
                true,
                false,
                Axis.Y,
                true);

            BoxCollider mainCollider = AddSolidBoxCollider(
                ctx.RootObj.transform,
                "SmallSprinklerBodyCollider",
                new Vector3(0f, 0.62f, 0f),
                new Vector3(0.62f, 0.96f, 0.62f));

            AddOverlapBox(
                ctx.RootObj.transform,
                "SmallSprinklerOverlapBox",
                ctx.OverlapLayer,
                new Vector3(0f, 0.56f, 0f),
                new Vector3(0.58f, 0.84f, 0.58f));

            SmallSprinklerNode sprinklerNode = ctx.RootObj.AddComponent<SmallSprinklerNode>();

            RaycastInteractable raycast = ctx.RootObj.GetComponent<RaycastInteractable>();
            if (raycast == null)
            {
                raycast = ctx.RootObj.AddComponent<RaycastInteractable>();
            }
            raycast.InitRaycastables();

            GameObject interactObj = new GameObject("SmallSprinklerInteractTrigger");
            interactObj.transform.SetParent(ctx.RootObj.transform, false);
            interactObj.transform.localPosition = Vector3.zero;
            int interactLayer = RaftGameFacade.InteractLayer;
            if (interactLayer >= 0)
            {
                interactObj.layer = interactLayer;
            }
            BoxCollider interactCol = interactObj.AddComponent<BoxCollider>();
            interactCol.isTrigger = true;
            interactCol.center = new Vector3(0f, 0.62f, 0f);
            interactCol.size = new Vector3(0.72f, 1.18f, 0.78f);
            RaycastInteractable_Redirect redirect = interactObj.AddComponent<RaycastInteractable_Redirect>();
            redirect.SetRaycastInteractableTarget(raycast);
            sprinklerNode.interactTriggerObject = interactObj;

            RuntimeServices.VisualDecorator.DecoratePrefab(item.UniqueIndex, ctx.RootObj, allItems);

            FinalizePlaceableBlockPrefab(
                ctx.Block,
                new BoxCollider[] { mainCollider },
                new Collider[] { mainCollider, interactCol });

            return ctx.Block;
        }
    }
}
