using System.Collections.Generic;
using IndustrialRaft.Core;
using IndustrialRaft.Machines;
using UnityEngine;

namespace IndustrialRaft.Items
{
    public static partial class CustomItemRegistry
    {
        private static Item_Base BuildPhasedArrayRadarItem(List<Item_Base> allItems)
        {
            Item_Base item = ScriptableObject.CreateInstance<Item_Base>();
            item.name = PluginInfo.ItemNamePhasedArrayRadar;
            item.Initialize(PluginInfo.ItemIndexPhasedArrayRadar, PluginInfo.ItemNamePhasedArrayRadar, 1);

            InitDefaultEmptySettings(item);

            Sprite icon = RuntimeServices.VisualDecorator.LoadItemIcon(PluginInfo.ItemNamePhasedArrayRadar);
            item.settings_Inventory = new ItemInstance_Inventory(icon, "IR/Item/PhasedArrayRadar", ResolveConfiguredStackSize(PluginInfo.ItemNamePhasedArrayRadar));
            item.settings_Inventory.DisplayName = "相控阵雷达";
            item.settings_Inventory.Description = "4×4 甲板宽、3 层高的舰载四面有源相控阵雷达塔（额定 160W）。兼容原版天线与 4 位剧情频率调谐体系，可追踪周边岛屿、测绘周边地形并实时锁定 500m 内生物目标。需搭配独立部署的【相控阵雷达终端】进行操作与阳离子炮火控引导。按 E 开关雷达电源。";

            Item_Base templateItem;
            Block template = FindCleanPlaceableTemplate(allItems, out templateItem);
            if (templateItem != null)
            {
                RegisterPlacementTemplate(item.UniqueIndex, templateItem);
            }
            Block customPrefab = CreatePhasedArrayRadarPrefab(template, item);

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

            item.settings_recipe = BuildConfiguredRecipe(allItems, PluginInfo.ItemNamePhasedArrayRadar);
            return item;
        }

        private static Block CreatePhasedArrayRadarPrefab(Block template, Item_Base item)
        {
            PlaceableBlockPrefabContext ctx = CreateBasePlaceableBlockPrefab(
                template,
                item,
                "IR_Prefab_PhasedArrayRadar",
                DPS.Floor,
                true,
                false,
                Axis.Y,
                true);
            GameObject rootObj = ctx.RootObj;
            Block block = ctx.Block;
            block.snapsToQuads = true;

            GameObject bodyColObj = new GameObject("RadarBodyCollider");
            bodyColObj.transform.SetParent(rootObj.transform, false);
            bodyColObj.transform.localPosition = Vector3.zero;
            int blockLayer = LayerMask.NameToLayer("Block");
            if (blockLayer >= 0) bodyColObj.layer = blockLayer;

            BoxCollider baseCol = bodyColObj.AddComponent<BoxCollider>();
            baseCol.center = new Vector3(0f, 0.24f, 0f);
            baseCol.size = new Vector3(5.80f, 0.48f, 5.80f);

            BoxCollider shelterCol = bodyColObj.AddComponent<BoxCollider>();
            shelterCol.center = new Vector3(0f, 1.50f, 0f);
            shelterCol.size = new Vector3(3.72f, 2.04f, 3.72f);

            BoxCollider chillerLeftCol = bodyColObj.AddComponent<BoxCollider>();
            chillerLeftCol.center = new Vector3(-2.18f, 1.15f, -0.25f);
            chillerLeftCol.size = new Vector3(0.76f, 1.32f, 1.96f);

            BoxCollider chillerRightCol = bodyColObj.AddComponent<BoxCollider>();
            chillerRightCol.center = new Vector3(2.18f, 1.15f, -0.25f);
            chillerRightCol.size = new Vector3(0.76f, 1.32f, 1.96f);

            BoxCollider mastCol = bodyColObj.AddComponent<BoxCollider>();
            mastCol.center = new Vector3(0f, 4.18f, 0f);
            mastCol.size = new Vector3(3.12f, 3.30f, 3.12f);

            BoxCollider topCol = bodyColObj.AddComponent<BoxCollider>();
            topCol.center = new Vector3(0f, 6.46f, 0f);
            topCol.size = new Vector3(1.40f, 1.32f, 1.40f);

            AddOverlapBox(
                rootObj.transform,
                "RadarOverlapBox",
                ctx.OverlapLayer,
                new Vector3(0f, 3.60f, 0f),
                new Vector3(5.70f, 7.10f, 5.70f));

            PhasedArrayRadarNode node = rootObj.GetComponent<PhasedArrayRadarNode>();
            if (node == null)
            {
                node = rootObj.AddComponent<PhasedArrayRadarNode>();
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
            interactCol.center = new Vector3(0f, 1.75f, 0.35f);
            interactCol.size = new Vector3(4.50f, 3.30f, 4.50f);
            RaycastInteractable_Redirect redirect = interactObj.AddComponent<RaycastInteractable_Redirect>();
            redirect.SetRaycastInteractableTarget(raycast);
            node.interactTriggerObject = interactObj;

            RuntimeServices.VisualDecorator.DecoratePrefab(item.UniqueIndex, rootObj, null);

            FinalizePlaceableBlockPrefab(
                block,
                new BoxCollider[] { baseCol, shelterCol, chillerLeftCol, chillerRightCol, mastCol, topCol },
                new Collider[] { baseCol, shelterCol, chillerLeftCol, chillerRightCol, mastCol, topCol, interactCol });

            return block;
        }

        private static Item_Base BuildRadarTerminalItem(List<Item_Base> allItems)
        {
            Item_Base item = ScriptableObject.CreateInstance<Item_Base>();
            item.name = PluginInfo.ItemNameRadarTerminal;
            item.Initialize(PluginInfo.ItemIndexRadarTerminal, PluginInfo.ItemNameRadarTerminal, 1);

            InitDefaultEmptySettings(item);

            Sprite icon = RuntimeServices.VisualDecorator.LoadItemIcon(PluginInfo.ItemNameRadarTerminal);
            item.settings_Inventory = new ItemInstance_Inventory(icon, "IR/Item/RadarTerminal", ResolveConfiguredStackSize(PluginInfo.ItemNameRadarTerminal));
            item.settings_Inventory.DisplayName = "相控阵雷达终端";
            item.settings_Inventory.Description = "军用舰桥/CIC 三联屏实体按钮操控终端与阳离子炮火控台（约 2×1 甲板、1 层高，额定 40W，无弹窗纯实景交互）。三块屏幕实时渲染 PPI 扫描屏、4 位剧情频率导航屏与阳离子炮火控屏；直接瞄准台面 22 组实体按钮、4 位频率旋钮、轨迹球、红色武器保险护罩或主雷达屏按 E 即可完成全部雷达与火控操控！";

            Item_Base templateItem;
            Block template = FindCleanPlaceableTemplate(allItems, out templateItem);
            if (templateItem != null)
            {
                RegisterPlacementTemplate(item.UniqueIndex, templateItem);
            }
            Block customPrefab = CreateRadarTerminalPrefab(template, item);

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

            item.settings_recipe = BuildConfiguredRecipe(allItems, PluginInfo.ItemNameRadarTerminal);
            return item;
        }

        private static Block CreateRadarTerminalPrefab(Block template, Item_Base item)
        {
            PlaceableBlockPrefabContext ctx = CreateBasePlaceableBlockPrefab(
                template,
                item,
                "IR_Prefab_RadarTerminal",
                DPS.Floor,
                true,
                false,
                Axis.Y,
                true);
            GameObject rootObj = ctx.RootObj;
            Block block = ctx.Block;
            block.snapsToQuads = true;

            GameObject bodyColObj = new GameObject("TerminalBodyCollider");
            bodyColObj.transform.SetParent(rootObj.transform, false);
            bodyColObj.transform.localPosition = Vector3.zero;
            int blockLayer = LayerMask.NameToLayer("Block");
            if (blockLayer >= 0) bodyColObj.layer = blockLayer;

            BoxCollider baseCol = bodyColObj.AddComponent<BoxCollider>();
            baseCol.center = new Vector3(0f, 0.45f, -0.02f);
            baseCol.size = new Vector3(2.04f, 0.90f, 1.00f);

            BoxCollider deskCol = bodyColObj.AddComponent<BoxCollider>();
            deskCol.center = new Vector3(0f, 0.96f, 0.12f);
            deskCol.size = new Vector3(2.06f, 0.12f, 1.02f);

            BoxCollider hoodCol = bodyColObj.AddComponent<BoxCollider>();
            hoodCol.center = new Vector3(0f, 1.48f, -0.26f);
            hoodCol.size = new Vector3(2.02f, 0.82f, 0.44f);

            AddOverlapBox(
                rootObj.transform,
                "TerminalOverlapBox",
                ctx.OverlapLayer,
                new Vector3(0f, 0.98f, 0.02f),
                new Vector3(1.98f, 1.90f, 1.06f));

            RadarTerminalNode node = rootObj.GetComponent<RadarTerminalNode>();
            if (node == null)
            {
                node = rootObj.AddComponent<RadarTerminalNode>();
            }

            RaycastInteractable raycast = rootObj.GetComponent<RaycastInteractable>();
            if (raycast == null)
            {
                raycast = rootObj.AddComponent<RaycastInteractable>();
            }
            raycast.InitRaycastables();

            int interactLayer = LayerMask.NameToLayer("RaycastInteractable");

            GameObject interactObj = new GameObject("InteractTrigger");
            interactObj.transform.SetParent(rootObj.transform, false);
            interactObj.transform.localPosition = Vector3.zero;
            interactObj.transform.localRotation = Quaternion.identity;
            if (interactLayer >= 0) interactObj.layer = interactLayer;
            BoxCollider interactCol = interactObj.AddComponent<BoxCollider>();
            interactCol.isTrigger = true;
            interactCol.center = new Vector3(0f, 0.44f, -0.02f);
            interactCol.size = new Vector3(2.04f, 0.88f, 1.02f);
            RaycastInteractable_Redirect redirect = interactObj.AddComponent<RaycastInteractable_Redirect>();
            redirect.SetRaycastInteractableTarget(raycast);
            node.interactTriggerObject = interactObj;

            RuntimeServices.VisualDecorator.DecoratePrefab(item.UniqueIndex, rootObj, null);

            List<Collider> allOnoffColliders = new List<Collider>();
            allOnoffColliders.Add(baseCol);
            allOnoffColliders.Add(deskCol);
            allOnoffColliders.Add(hoodCol);
            allOnoffColliders.Add(interactCol);

            RadarTerminalControlNode[] controlNodes = rootObj.GetComponentsInChildren<RadarTerminalControlNode>(true);
            for (int i = 0; i < controlNodes.Length; i++)
            {
                if (controlNodes[i] == null) continue;
                Collider col = controlNodes[i].GetComponent<Collider>();
                if (col != null) allOnoffColliders.Add(col);
            }

            FinalizePlaceableBlockPrefab(
                block,
                new BoxCollider[] { baseCol, deskCol, hoodCol },
                allOnoffColliders.ToArray());

            return block;
        }
    }
}
