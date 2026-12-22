using System.Collections.Generic;
using IndustrialRaft.Core;
using IndustrialRaft.Machines;
using UnityEngine;

namespace IndustrialRaft.Items
{
    public static partial class CustomItemRegistry
    {
        private static Item_Base BuildCationCannonItem(List<Item_Base> allItems)
        {
            Item_Base item = ScriptableObject.CreateInstance<Item_Base>();
            item.name = PluginInfo.ItemNameCationCannon;
            item.Initialize(PluginInfo.ItemIndexCationCannon, PluginInfo.ItemNameCationCannon, 1);

            InitDefaultEmptySettings(item);

            Sprite icon = RuntimeServices.VisualDecorator.LoadItemIcon(PluginInfo.ItemNameCationCannon);
            item.settings_Inventory = new ItemInstance_Inventory(icon, "IR/Item/CationCannon", ResolveConfiguredStackSize(PluginInfo.ItemNameCationCannon));
            item.settings_Inventory.DisplayName = "舰载阳离子炮";
            item.settings_Inventory.Description = "4×6 甲板、2 层高的重型舰载高能阳离子炮塔（充能 320W / 满能待机 20W）。需配合相控阵雷达终端进行火控锁定与开火指令，射程 500m，对主目标造成 500 点高额直接伤害并对落点 12m 内敌对/野生生物造成 220 点等离子溅射伤害。按 E 开关机。";

            Item_Base templateItem;
            Block template = FindCleanPlaceableTemplate(allItems, out templateItem);
            if (templateItem != null)
            {
                RegisterPlacementTemplate(item.UniqueIndex, templateItem);
            }
            Block customPrefab = CreateCationCannonPrefab(template, item);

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

            item.settings_recipe = BuildConfiguredRecipe(allItems, PluginInfo.ItemNameCationCannon);
            return item;
        }

        private static Block CreateCationCannonPrefab(Block template, Item_Base item)
        {
            PlaceableBlockPrefabContext ctx = CreateBasePlaceableBlockPrefab(
                template,
                item,
                "IR_Prefab_CationCannon",
                DPS.Floor,
                true,
                false,
                Axis.Y,
                true);
            GameObject rootObj = ctx.RootObj;
            Block block = ctx.Block;
            block.snapsToQuads = true;

            GameObject bodyColObj = new GameObject("CannonBodyCollider");
            bodyColObj.transform.SetParent(rootObj.transform, false);
            bodyColObj.transform.localPosition = Vector3.zero;
            int blockLayer = LayerMask.NameToLayer("Block");
            if (blockLayer >= 0) bodyColObj.layer = blockLayer;

            BoxCollider baseCol = bodyColObj.AddComponent<BoxCollider>();
            baseCol.center = new Vector3(0f, 0.34f, 0f);
            baseCol.size = new Vector3(5.80f, 0.68f, 8.80f);

            BoxCollider turretCol = bodyColObj.AddComponent<BoxCollider>();
            turretCol.center = new Vector3(0f, 1.95f, -0.25f);
            turretCol.size = new Vector3(3.40f, 2.30f, 4.10f);

            AddOverlapBox(
                rootObj.transform,
                "CannonOverlapBox",
                ctx.OverlapLayer,
                new Vector3(0f, 2.40f, 0f),
                new Vector3(5.70f, 4.70f, 8.70f));

            CationCannonNode node = rootObj.GetComponent<CationCannonNode>();
            if (node == null)
            {
                node = rootObj.AddComponent<CationCannonNode>();
            }

            RaycastInteractable raycast = rootObj.GetComponent<RaycastInteractable>();
            if (raycast == null)
            {
                raycast = rootObj.AddComponent<RaycastInteractable>();
            }
            raycast.InitRaycastables();

            GameObject interactObj = new GameObject("InteractTrigger");
            interactObj.transform.SetParent(rootObj.transform, false);
            interactObj.transform.localPosition = Vector3.zero;
            interactObj.transform.localRotation = Quaternion.identity;
            int interactLayer = LayerMask.NameToLayer("RaycastInteractable");
            if (interactLayer >= 0) interactObj.layer = interactLayer;
            BoxCollider interactCol = interactObj.AddComponent<BoxCollider>();
            interactCol.isTrigger = true;
            interactCol.center = new Vector3(0f, 1.65f, 0.25f);
            interactCol.size = new Vector3(5.20f, 3.10f, 7.80f);
            RaycastInteractable_Redirect redirect = interactObj.AddComponent<RaycastInteractable_Redirect>();
            redirect.SetRaycastInteractableTarget(raycast);
            node.interactTriggerObject = interactObj;

            RuntimeServices.VisualDecorator.DecoratePrefab(item.UniqueIndex, rootObj, null);

            FinalizePlaceableBlockPrefab(
                block,
                new BoxCollider[] { baseCol, turretCol },
                new Collider[] { baseCol, turretCol, interactCol });

            return block;
        }
    }
}
