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

            // 共享枢轴直接挂在预制体骨架下（ServerOnly 无视觉装饰时也保留活动碰撞体与炮口世界坐标）
            GameObject turretYawPivot = new GameObject("TurretYawPivot");
            turretYawPivot.transform.SetParent(rootObj.transform, false);
            turretYawPivot.transform.localPosition = new Vector3(
                CationCannonTraverseLogic.TurretPivotX,
                CationCannonTraverseLogic.TurretPivotY,
                CationCannonTraverseLogic.TurretPivotZ);
            turretYawPivot.transform.localRotation = Quaternion.identity;

            GameObject barrelPitchPivot = new GameObject("BarrelPitchPivot");
            barrelPitchPivot.transform.SetParent(turretYawPivot.transform, false);
            barrelPitchPivot.transform.localPosition = new Vector3(
                CationCannonTraverseLogic.BarrelPivotRelX,
                CationCannonTraverseLogic.BarrelPivotRelY,
                CationCannonTraverseLogic.BarrelPivotRelZ);
            barrelPitchPivot.transform.localRotation = Quaternion.identity;

            GameObject muzzlePoint = new GameObject("MuzzlePoint");
            muzzlePoint.transform.SetParent(barrelPitchPivot.transform, false);
            muzzlePoint.transform.localPosition = new Vector3(
                CationCannonTraverseLogic.MuzzleRelX,
                CationCannonTraverseLogic.MuzzleRelY,
                CationCannonTraverseLogic.MuzzleRelZ);
            muzzlePoint.transform.localRotation = Quaternion.identity;

            // 静态底座精细碰撞箱（仅此组进入 block.blockColliders，供 BlockCollisionConsolidator 安全烘焙）
            GameObject baseColsRoot = new GameObject("BaseColliders");
            baseColsRoot.transform.SetParent(rootObj.transform, false);
            baseColsRoot.transform.localPosition = Vector3.zero;
            baseColsRoot.transform.localRotation = Quaternion.identity;

            CationCannonTraverseLogic.BoxSpec[] baseSpecs = CationCannonTraverseLogic.BaseColliderSpecs;
            BoxCollider[] staticBaseColliders = new BoxCollider[baseSpecs.Length];
            for (int i = 0; i < baseSpecs.Length; i++)
            {
                CationCannonTraverseLogic.BoxSpec spec = baseSpecs[i];
                staticBaseColliders[i] = AddSolidBoxCollider(
                    baseColsRoot.transform,
                    spec.Name,
                    new Vector3(spec.CenterX, spec.CenterY, spec.CenterZ),
                    new Vector3(spec.SizeX, spec.SizeY, spec.SizeZ));
            }

            // 活动炮塔精细碰撞箱（严禁进入 block.blockColliders，仅放 onoffColliders）
            GameObject turretColsRoot = new GameObject("TurretColliders");
            turretColsRoot.transform.SetParent(turretYawPivot.transform, false);
            turretColsRoot.transform.localPosition = Vector3.zero;
            turretColsRoot.transform.localRotation = Quaternion.identity;

            CationCannonTraverseLogic.BoxSpec[] turretSpecs = CationCannonTraverseLogic.TurretColliderSpecs;
            BoxCollider[] turretColliders = new BoxCollider[turretSpecs.Length];
            for (int i = 0; i < turretSpecs.Length; i++)
            {
                CationCannonTraverseLogic.BoxSpec spec = turretSpecs[i];
                turretColliders[i] = AddSolidBoxCollider(
                    turretColsRoot.transform,
                    spec.Name,
                    new Vector3(spec.CenterX, spec.CenterY, spec.CenterZ),
                    new Vector3(spec.SizeX, spec.SizeY, spec.SizeZ));
            }

            // 活动炮管精细碰撞箱（严禁进入 block.blockColliders，仅放 onoffColliders）
            GameObject barrelColsRoot = new GameObject("BarrelColliders");
            barrelColsRoot.transform.SetParent(barrelPitchPivot.transform, false);
            barrelColsRoot.transform.localPosition = Vector3.zero;
            barrelColsRoot.transform.localRotation = Quaternion.identity;

            CationCannonTraverseLogic.BoxSpec[] barrelSpecs = CationCannonTraverseLogic.BarrelColliderSpecs;
            BoxCollider[] barrelColliders = new BoxCollider[barrelSpecs.Length];
            for (int i = 0; i < barrelSpecs.Length; i++)
            {
                CationCannonTraverseLogic.BoxSpec spec = barrelSpecs[i];
                barrelColliders[i] = AddSolidBoxCollider(
                    barrelColsRoot.transform,
                    spec.Name,
                    new Vector3(spec.CenterX, spec.CenterY, spec.CenterZ),
                    new Vector3(spec.SizeX, spec.SizeY, spec.SizeZ));
            }

            AddOverlapBox(
                rootObj.transform,
                "CannonOverlapBox",
                ctx.OverlapLayer,
                new Vector3(0f, 1.65f, 0f),
                new Vector3(5.70f, 3.20f, 8.70f));

            CationCannonNode node = rootObj.GetComponent<CationCannonNode>();
            if (node == null)
            {
                node = rootObj.AddComponent<CationCannonNode>();
            }
            node.turretYawPivot = turretYawPivot.transform;
            node.barrelPitchPivot = barrelPitchPivot.transform;
            node.muzzlePoint = muzzlePoint.transform;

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
            interactCol.center = new Vector3(0f, 1.50f, 0f);
            interactCol.size = new Vector3(5.60f, 2.90f, 8.50f);
            RaycastInteractable_Redirect redirect = interactObj.AddComponent<RaycastInteractable_Redirect>();
            redirect.SetRaycastInteractableTarget(raycast);
            node.interactTriggerObject = interactObj;

            RuntimeServices.VisualDecorator.DecoratePrefab(item.UniqueIndex, rootObj, null);

            List<Collider> allOnOffColliders = new List<Collider>(staticBaseColliders.Length + turretColliders.Length + barrelColliders.Length + 1);
            for (int i = 0; i < staticBaseColliders.Length; i++) allOnOffColliders.Add(staticBaseColliders[i]);
            for (int i = 0; i < turretColliders.Length; i++) allOnOffColliders.Add(turretColliders[i]);
            for (int i = 0; i < barrelColliders.Length; i++) allOnOffColliders.Add(barrelColliders[i]);
            allOnOffColliders.Add(interactCol);

            FinalizePlaceableBlockPrefab(
                block,
                staticBaseColliders,
                allOnOffColliders.ToArray());

            return block;
        }
    }
}
