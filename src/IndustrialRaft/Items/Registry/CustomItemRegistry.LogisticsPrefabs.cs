using System;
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
        /// <summary>
        /// 连续点对点自动化传送带手持铺设物品（单件最多连接 10m，按 R 切换【优先直线连接 / 优先最短路径】）。
        /// 与电缆完全零碰撞，可自由跨过或叠加铺设在甲板电缆上方。
        /// </summary>
        private static Item_Base BuildConveyorBeltItem(
            List<Item_Base> allItems,
            Item_Base plank,
            Item_Base plastic,
            Item_Base copperIngot)
        {
            Item_Base item = ScriptableObject.CreateInstance<Item_Base>();
            item.name = PluginInfo.ItemNameConveyorBelt;
            item.Initialize(PluginInfo.ItemIndexConveyorBelt, PluginInfo.ItemNameConveyorBelt, 1);

            InitDefaultEmptySettings(item);

            Sprite icon = ProceduralAssetFactory.LoadItemIcon(PluginInfo.ItemNameConveyorBelt);
            item.settings_Inventory = new ItemInstance_Inventory(icon, "IR/Item/ConveyorBelt", 20);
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

            Item_Base scrap = FindVanillaItem(allItems, "Scrap");
            Item_Base metalIngot = FindVanillaItem(allItems, "MetalIngot");
            List<CostMultiple> costs = new List<CostMultiple>();
            if (scrap != null) costs.Add(new CostMultiple(new Item_Base[] { scrap }, 2));
            else if (metalIngot != null) costs.Add(new CostMultiple(new Item_Base[] { metalIngot }, 1));
            if (plastic != null) costs.Add(new CostMultiple(new Item_Base[] { plastic }, 2));
            if (plank != null) costs.Add(new CostMultiple(new Item_Base[] { plank }, 1));
            if (copperIngot != null) costs.Add(new CostMultiple(new Item_Base[] { copperIngot }, 1));

            ItemInstance_Recipe recipe = new ItemInstance_Recipe(CraftingCategory.Resources, true, true, string.Empty, 0);
            recipe.NewCost = costs.ToArray();
            item.settings_recipe = recipe;

            return item;
        }

        public static GameObject CreateConveyorToolHandObject(Transform parent, int layer, bool includeFallbackVisual)
        {
            GameObject handObj = new GameObject("IR_ConveyorTool_Logic");
            handObj.transform.SetParent(parent, false);
            handObj.layer = layer;
            handObj.SetActive(false);

            handObj.AddComponent<ConveyorToolBehaviour>();

            if (includeFallbackVisual)
            {
                CreateConveyorToolVisualModel(handObj.transform, new Vector3(0.18f, -0.14f, 0.36f), Quaternion.Euler(12f, -32f, 0f), layer);
            }
            return handObj;
        }

        public static GameObject CreateConveyorToolVisualModel(Transform parent, Vector3 localPos, Quaternion localRot, int layer)
        {
            GameObject root = new GameObject("IR_ConveyorTool_Visual");
            root.transform.SetParent(parent, false);
            root.transform.localPosition = localPos;
            root.transform.localRotation = localRot;
            root.layer = layer;

            GameObject miniRoot = new GameObject("MiniConveyor");
            miniRoot.transform.SetParent(root.transform, false);
            miniRoot.transform.localPosition = new Vector3(0f, -0.06f, 0.04f);
            miniRoot.transform.localRotation = Quaternion.Euler(18f, 35f, -10f);
            miniRoot.transform.localScale = Vector3.one * 0.20f;

            Material matBaked = ProceduralAssetFactory.CreateBakedPbrMaterial(
                "IR_ConveyorBelt_BakedAtlas",
                "IndustrialRaft.Assets.conveyor_belt_albedo.png",
                "IndustrialRaft.Assets.conveyor_belt_normal.png",
                "IndustrialRaft.Assets.conveyor_belt_metgloss.png",
                "IndustrialRaft.Assets.conveyor_belt_ao.png",
                0.80f,
                0.28f);
            Material matTrack = ConveyorNetworkManager.GetSharedTrackMaterial(1);
            Material matLed = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_ConveyorTool_Led",
                new Color(0.16f, 0.96f, 0.58f, 1f),
                0.05f, 0.85f,
                new Color(0.16f, 0.96f, 0.58f, 1f) * 1.4f);

            Dictionary<string, Material> matMap = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);
            matMap["Mat_ConveyorBaked"] = matBaked;
            matMap["Mat_BeltTrack"] = matTrack;
            matMap["Mat_StatusLed"] = matLed;

            ObjMeshLoader.InstantiateParts(
                "IndustrialRaft.Assets.conveyor_belt_straight.obj",
                miniRoot.transform,
                matMap,
                matBaked);

            SetLayerRecursiveLocal(root, layer);
            root.SetActive(false);
            return root;
        }

        private static void SetLayerRecursiveLocal(GameObject obj, int layer)
        {
            if (obj == null) return;
            obj.layer = layer;
            Transform tr = obj.transform;
            for (int i = 0; i < tr.childCount; i++)
            {
                SetLayerRecursiveLocal(tr.GetChild(i).gameObject, layer);
            }
        }

        private static Item_Base BuildConveyorSplitterItem(
            List<Item_Base> allItems,
            Item_Base plank,
            Item_Base plastic,
            Item_Base copperIngot,
            Item_Base glass)
        {
            Item_Base item = ScriptableObject.CreateInstance<Item_Base>();
            item.name = PluginInfo.ItemNameConveyorSplitter;
            item.Initialize(PluginInfo.ItemIndexConveyorSplitter, PluginInfo.ItemNameConveyorSplitter, 1);

            InitDefaultEmptySettings(item);

            Sprite icon = ProceduralAssetFactory.LoadItemIcon(PluginInfo.ItemNameConveyorSplitter);
            item.settings_Inventory = new ItemInstance_Inventory(icon, "IR/Item/ConveyorSplitter", 10);
            item.settings_Inventory.DisplayName = "智能分拣分流器";
            item.settings_Inventory.Description = "1×1 工业三向分拣与均衡分流枢纽（后进，前/左/右三出，底部留空允许甲板电缆无碰撞穿行）。使用连续传送带接入其后方与三向出口；默认轮询均衡分流，对准左/右侧青色过滤箱手持任意物品按 E 即可设定该侧专属分拣过滤（空手按 E 清除）。";

            Item_Base templateItem;
            Block template = FindCleanPlaceableTemplate(allItems, out templateItem);
            if (templateItem != null)
            {
                RegisterPlacementTemplate(item.UniqueIndex, templateItem);
            }
            Block customPrefab = CreateConveyorSplitterPrefab(template, item);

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

            Item_Base metalIngot = FindVanillaItem(allItems, "MetalIngot");
            Item_Base circuitBoard = FindVanillaItem(allItems, "CircuitBoard");
            List<CostMultiple> costs = new List<CostMultiple>();
            if (metalIngot != null) costs.Add(new CostMultiple(new Item_Base[] { metalIngot }, 2));
            else if (plank != null) costs.Add(new CostMultiple(new Item_Base[] { plank }, 4));
            if (copperIngot != null) costs.Add(new CostMultiple(new Item_Base[] { copperIngot }, 2));
            if (plastic != null) costs.Add(new CostMultiple(new Item_Base[] { plastic }, 2));
            if (circuitBoard != null) costs.Add(new CostMultiple(new Item_Base[] { circuitBoard }, 1));
            if (glass != null) costs.Add(new CostMultiple(new Item_Base[] { glass }, 1));

            ItemInstance_Recipe recipe = new ItemInstance_Recipe(CraftingCategory.Resources, true, true, string.Empty, 0);
            recipe.NewCost = costs.ToArray();
            item.settings_recipe = recipe;

            return item;
        }

        private static Block CreateConveyorSplitterPrefab(Block template, Item_Base item)
        {
            GameObject rootObj;
            Block block;

            if (template != null)
            {
                rootObj = UnityEngine.Object.Instantiate(template.gameObject, _prefabVault.transform);
                rootObj.name = "IR_Prefab_ConveyorSplitter";
                block = rootObj.GetComponent<Block>();
                StripTemplateVisuals(rootObj);
            }
            else
            {
                rootObj = new GameObject("IR_Prefab_ConveyorSplitter");
                rootObj.transform.SetParent(_prefabVault.transform, false);
                rootObj.AddComponent<OccupyingComponent>();
                block = rootObj.AddComponent<Block>();
            }

            block.buildableItem = item;
            block.itemToReturnOnDestroy = item;
            block.networkType = NetworkType.None;
            block.networkedBehaviour = null;
            block.networkedIDBehaviour = null;
            block.canBeRemoved = true;
            block.snapsToQuads = true;
            block.isRotateable = true;
            block.canRotateFreely = false;
            block.perpendicularAxis = Axis.Y;
            block.forceRotationToQuadDirection = false;
            block.rotateAmount = 90f;
            block.snapRotateAmount = 90f;
            block.dpsType = DPS.Floor;

            int overlapLayer;
            StripTemplateColliders(rootObj, block, out overlapLayer);
            EnsureFallbackStability(rootObj, block, rootObj.transform);
            block.colliderPrefab = null;

            GameObject visualRoot = new GameObject("VisualRoot");
            visualRoot.transform.SetParent(rootObj.transform, false);

            Material matBaked = ProceduralAssetFactory.CreateBakedPbrMaterial(
                "IR_ConveyorSplitter_BakedAtlas",
                "IndustrialRaft.Assets.conveyor_splitter_albedo.png",
                "IndustrialRaft.Assets.conveyor_splitter_normal.png",
                "IndustrialRaft.Assets.conveyor_splitter_metgloss.png",
                "IndustrialRaft.Assets.conveyor_splitter_ao.png",
                0.80f,
                0.28f);
            Material matTrack = ConveyorNetworkManager.GetSharedTrackMaterial(1);
            Material matGlass = ProceduralAssetFactory.CreateTransparentMaterial("IR_Splitter_Glass", new Color(0.58f, 0.84f, 0.90f, 0.34f), 0.90f, Color.black);
            Material matLed = ProceduralAssetFactory.CreateSolidMaterial("IR_Splitter_Led", new Color(0.16f, 0.96f, 0.58f, 1f), 0.05f, 0.85f, new Color(0.16f, 0.96f, 0.58f, 1f) * 1.4f);
            Material matLeftLed = ProceduralAssetFactory.CreateSolidMaterial("IR_Splitter_LeftLed", new Color(0.24f, 0.30f, 0.34f, 1f), 0.05f, 0.85f, Color.black);
            Material matRightLed = ProceduralAssetFactory.CreateSolidMaterial("IR_Splitter_RightLed", new Color(0.24f, 0.30f, 0.34f, 1f), 0.05f, 0.85f, Color.black);

            Dictionary<string, Material> matMap = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);
            matMap["Mat_SplitterBaked"] = matBaked;
            matMap["Mat_BeltTrack"] = matTrack;
            matMap["Mat_GlassWindow"] = matGlass;
            matMap["Mat_StatusLed"] = matLed;
            matMap["Mat_LeftFilterLed"] = matLeftLed;
            matMap["Mat_RightFilterLed"] = matRightLed;

            Dictionary<string, Renderer> parts = ObjMeshLoader.InstantiateParts(
                "IndustrialRaft.Assets.conveyor_splitter.obj",
                visualRoot.transform,
                matMap,
                matBaked);

            Renderer tmpRend;
            GameObject diverterPivot = new GameObject("SplitterDiverterPivot");
            diverterPivot.transform.SetParent(visualRoot.transform, false);
            diverterPivot.transform.localPosition = new Vector3(0f, 0.78f, 0f);
            if (parts.TryGetValue("Splitter_DiverterArm", out tmpRend) && tmpRend != null)
            {
                tmpRend.transform.SetParent(diverterPivot.transform, false);
                tmpRend.transform.localPosition = new Vector3(0f, -0.78f, 0f);
            }

            MeshRenderer carriedSlot = IndustrialItemVisuals.CreateSlotVisual(
                "SplitterCarriedSlot", rootObj.transform, new Vector3(0f, IndustrialItemVisuals.StandardConveyorSurfaceY, 0f), Quaternion.identity, 1.0f);
            MeshRenderer leftFilterBadge = IndustrialItemVisuals.CreateSlotVisual(
                "LeftFilterBadge", rootObj.transform, new Vector3(-0.52f, 1.36f, 0f), Quaternion.identity, 0.56f);
            MeshRenderer rightFilterBadge = IndustrialItemVisuals.CreateSlotVisual(
                "RightFilterBadge", rootObj.transform, new Vector3(0.52f, 1.36f, 0f), Quaternion.identity, 0.56f);

            // 碰撞体底部抬高至 Y=0.14m 以上，彻底避开甲板 4cm 电缆（Y=0..0.04m），实现电线与分拣器同格无碰撞共位！
            GameObject bodyColObj = new GameObject("SplitterBodyCollider");
            bodyColObj.transform.SetParent(rootObj.transform, false);
            int blockLayer = LayerMask.NameToLayer("Block");
            if (blockLayer >= 0) bodyColObj.layer = blockLayer;
            BoxCollider colBody = bodyColObj.AddComponent<BoxCollider>();
            colBody.center = new Vector3(0f, 0.75f, 0f);
            colBody.size = new Vector3(1.10f, 1.22f, 1.10f);

            GameObject overlapObj = new GameObject("SplitterOverlapBox");
            overlapObj.transform.SetParent(rootObj.transform, false);
            overlapObj.layer = overlapLayer;
            BoxCollider overlapCol = overlapObj.AddComponent<BoxCollider>();
            overlapCol.isTrigger = true;
            overlapCol.center = new Vector3(0f, 0.76f, 0f);
            overlapCol.size = new Vector3(1.16f, 1.20f, 1.16f);
            overlapObj.AddComponent<AdvancedCollision>();

            ConveyorSplitterNode node = rootObj.AddComponent<ConveyorSplitterNode>();
            node.diverterPivot = diverterPivot.transform;
            node.itemVisualSlot = carriedSlot;
            node.leftFilterPreviewSlot = leftFilterBadge;
            node.rightFilterPreviewSlot = rightFilterBadge;
            if (parts.TryGetValue("Belt_Track", out tmpRend)) node.trackRenderer = tmpRend;
            if (parts.TryGetValue("Splitter_StatusLed", out tmpRend)) node.statusLedRenderer = tmpRend;
            if (parts.TryGetValue("Splitter_LeftLed", out tmpRend)) node.leftLedRenderer = tmpRend;
            if (parts.TryGetValue("Splitter_RightLed", out tmpRend)) node.rightLedRenderer = tmpRend;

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

            BoxCollider cL = leftZoneObj.GetComponent<BoxCollider>();
            BoxCollider cR = rightZoneObj.GetComponent<BoxCollider>();
            BoxCollider cM = mainZoneObj.GetComponent<BoxCollider>();
            block.onoffColliders = new Collider[] { colBody, cL, cR, cM };
            block.blockColliders = new BoxCollider[] { colBody };

            OccupyingComponent occ = rootObj.GetComponent<OccupyingComponent>();
            if (occ != null) occ.FindRenderers();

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

        /// <summary>
        /// 箱侧工业自动化漏斗（仅可吸附安装在任意原版小/中/大储物箱的四个侧面）：
        /// 支持【提取模式】与【放入模式】双向切换、单物品过滤、传送带无缝接入、相邻机器直连以及玩家手动快捷存取。
        /// </summary>
        private static Item_Base BuildStorageHopperItem(
            List<Item_Base> allItems,
            Item_Base plank,
            Item_Base plastic,
            Item_Base copperIngot)
        {
            Item_Base item = ScriptableObject.CreateInstance<Item_Base>();
            item.name = PluginInfo.ItemNameStorageHopper;
            item.Initialize(PluginInfo.ItemIndexStorageHopper, PluginInfo.ItemNameStorageHopper, 1);

            InitDefaultEmptySettings(item);

            Sprite icon = ProceduralAssetFactory.LoadItemIcon(PluginInfo.ItemNameStorageHopper);
            item.settings_Inventory = new ItemInstance_Inventory(icon, "IR/Item/StorageHopper", 10);
            item.settings_Inventory.DisplayName = "工业漏斗";
            item.settings_Inventory.Description = "安装在原版小/中/大储物箱侧面的自动化装卸漏斗（尺寸与标准传送带 1:1 对齐）。对准箱子任意侧面即可吸附放置；接入出料传送带时自动从箱子提取物品，接入进料传送带时自动向箱子放入物品（无需手动切换方向），对准顶部过滤盒手持物品按 E 可设定专属物品筛选。";

            Item_Base wallTemplateItem;
            Block template = FindWallPlaceableTemplate(allItems, out wallTemplateItem);
            if (template == null)
            {
                Item_Base floorTemplateItem;
                template = FindCleanPlaceableTemplate(allItems, out floorTemplateItem);
            }
            // 不向通用墙面/地面模板注册，仅允许吸附到原版储物箱四侧的专用 BlockQuad（StorageHopperMountHelper）
            Block customPrefab = CreateStorageHopperPrefab(template, item);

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

            Item_Base metalIngot = FindVanillaItem(allItems, "MetalIngot");
            Item_Base scrap = FindVanillaItem(allItems, "Scrap");
            Item_Base hinge = FindVanillaItem(allItems, "Hinge");
            List<CostMultiple> costs = new List<CostMultiple>();
            if (metalIngot != null) costs.Add(new CostMultiple(new Item_Base[] { metalIngot }, 2));
            else if (plank != null) costs.Add(new CostMultiple(new Item_Base[] { plank }, 4));
            if (scrap != null) costs.Add(new CostMultiple(new Item_Base[] { scrap }, 2));
            if (plastic != null) costs.Add(new CostMultiple(new Item_Base[] { plastic }, 2));
            if (hinge != null) costs.Add(new CostMultiple(new Item_Base[] { hinge }, 1));
            else if (copperIngot != null) costs.Add(new CostMultiple(new Item_Base[] { copperIngot }, 1));

            ItemInstance_Recipe recipe = new ItemInstance_Recipe(CraftingCategory.Resources, true, true, string.Empty, 0);
            recipe.NewCost = costs.ToArray();
            item.settings_recipe = recipe;

            return item;
        }

        private static Block CreateStorageHopperPrefab(Block template, Item_Base item)
        {
            GameObject rootObj;
            Block block;

            if (template != null)
            {
                rootObj = UnityEngine.Object.Instantiate(template.gameObject, _prefabVault.transform);
                rootObj.name = "IR_Prefab_StorageHopper";
                block = rootObj.GetComponent<Block>();
                StripTemplateVisuals(rootObj);
            }
            else
            {
                rootObj = new GameObject("IR_Prefab_StorageHopper");
                rootObj.transform.SetParent(_prefabVault.transform, false);
                rootObj.AddComponent<OccupyingComponent>();
                block = rootObj.AddComponent<Block>();
            }

            block.buildableItem = item;
            block.itemToReturnOnDestroy = item;
            block.networkType = NetworkType.None;
            block.networkedBehaviour = null;
            block.networkedIDBehaviour = null;
            block.canBeRemoved = true;
            block.snapsToQuads = true;
            block.isRotateable = false;
            block.canRotateFreely = false;
            block.forceRotationToQuadDirection = true;
            block.perpendicularAxis = Axis.Z;
            block.rotateAmount = 90f;
            block.snapRotateAmount = 90f;
            block.dpsType = DPS.Wall;

            int overlapLayer;
            StripTemplateColliders(rootObj, block, out overlapLayer);
            ConfigureHopperChestStability(rootObj, block);
            block.colliderPrefab = null;

            GameObject visualRoot = new GameObject("VisualRoot");
            visualRoot.transform.SetParent(rootObj.transform, false);

            Material matBaked = ProceduralAssetFactory.CreateBakedPbrMaterial(
                "IR_StorageHopper_BakedAtlas",
                "IndustrialRaft.Assets.storage_hopper_albedo.png",
                "IndustrialRaft.Assets.storage_hopper_normal.png",
                "IndustrialRaft.Assets.storage_hopper_metgloss.png",
                "IndustrialRaft.Assets.storage_hopper_ao.png",
                0.80f,
                0.28f);
            Material matGlass = ProceduralAssetFactory.CreateTransparentMaterial(
                "IR_Hopper_Glass", new Color(0.58f, 0.84f, 0.90f, 0.34f), 0.90f, Color.black);
            Material matModeLed = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_Hopper_ModeLed", new Color(0.16f, 0.96f, 0.58f, 1f), 0.05f, 0.85f, new Color(0.16f, 0.96f, 0.58f, 1f) * 1.6f);
            Material matFilterLed = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_Hopper_FilterLed", new Color(0.24f, 0.30f, 0.34f, 1f), 0.05f, 0.85f, Color.black);

            Dictionary<string, Material> matMap = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);
            matMap["Mat_HopperBaked"] = matBaked;
            matMap["Mat_GlassWindow"] = matGlass;
            matMap["Mat_ModeLed"] = matModeLed;
            matMap["Mat_FilterLed"] = matFilterLed;

            Dictionary<string, Renderer> parts = ObjMeshLoader.InstantiateParts(
                "IndustrialRaft.Assets.storage_hopper.obj",
                visualRoot.transform,
                matMap,
                matBaked);

            Renderer tmpRend;
            GameObject flapPivot = new GameObject("HopperGateFlapPivot");
            flapPivot.transform.SetParent(visualRoot.transform, false);
            flapPivot.transform.localPosition = new Vector3(0f, 0.345f, 0.50f);
            if (parts.TryGetValue("Hopper_GateFlap", out tmpRend) && tmpRend != null)
            {
                tmpRend.transform.SetParent(flapPivot.transform, false);
                tmpRend.transform.localPosition = new Vector3(0f, -0.345f, -0.50f);
            }

            MeshRenderer carriedSlot = IndustrialItemVisuals.CreateSlotVisual(
                "HopperCarriedSlot", rootObj.transform, new Vector3(0f, 0.0f, 0.30f), Quaternion.identity, 1.0f);
            MeshRenderer filterBadge = IndustrialItemVisuals.CreateSlotVisual(
                "HopperFilterBadge", rootObj.transform, new Vector3(0f, 0.72f, 0.155f), Quaternion.identity, 0.52f);

            // 实体碰撞箱位于箱体外部（宽 0.82m，Z: 0.02..0.58，与 0.76m 标准传送带严丝合缝）
            GameObject bodyColObj = new GameObject("HopperBodyCollider");
            bodyColObj.transform.SetParent(rootObj.transform, false);
            int blockLayer = LayerMask.NameToLayer("Block");
            if (blockLayer >= 0) bodyColObj.layer = blockLayer;
            BoxCollider colBody = bodyColObj.AddComponent<BoxCollider>();
            colBody.center = new Vector3(0f, 0.16f, 0.30f);
            colBody.size = new Vector3(0.82f, 0.56f, 0.56f);

            // 重叠盒严格从 Z=+0.11 起向外延伸，避开所附着箱子自身碰撞体，同时防止同侧重复叠放漏斗或穿墙
            GameObject overlapObj = new GameObject("HopperOverlapBox");
            overlapObj.transform.SetParent(rootObj.transform, false);
            overlapObj.layer = overlapLayer;
            BoxCollider overlapCol = overlapObj.AddComponent<BoxCollider>();
            overlapCol.isTrigger = true;
            overlapCol.center = new Vector3(0f, 0.16f, 0.34f);
            overlapCol.size = new Vector3(0.76f, 0.50f, 0.46f);
            overlapObj.AddComponent<AdvancedCollision>();

            StorageHopperNode node = rootObj.AddComponent<StorageHopperNode>();
            node.gateFlapPivot = flapPivot.transform;
            node.itemVisualSlot = carriedSlot;
            node.filterPreviewSlot = filterBadge;
            if (parts.TryGetValue("Hopper_ModeLed", out tmpRend)) node.modeLedRenderer = tmpRend;
            if (parts.TryGetValue("Hopper_FilterLed", out tmpRend)) node.filterLedRenderer = tmpRend;

            // 外端标准化双向物流端口（Y=0.00 严格平齐标准传送带滚筒面，Z=0.58 精确对接传送带起终点）
            AutomationPortNode.AttachTo(
                rootObj.transform,
                "AutoPort_HopperIO",
                "hopper_io",
                AutomationPortDirection.Bidirectional,
                AutomationTransportMedium.SolidBelt,
                new Vector3(0f, 0.0f, 0.58f),
                Vector3.forward,
                0.70f);

            int interactLayer = LayerMask.NameToLayer("RaycastInteractable");
            GameObject filterZoneObj = CreateHopperZone(
                rootObj.transform, "HopperInteractFilter", node, HopperZoneMode.Filter, interactLayer,
                new Vector3(0f, 0.53f, 0.155f), new Vector3(0.42f, 0.22f, 0.26f));
            GameObject mainZoneObj = CreateHopperZone(
                rootObj.transform, "HopperInteractMain", node, HopperZoneMode.Main, interactLayer,
                new Vector3(0f, 0.14f, 0.31f), new Vector3(0.86f, 0.54f, 0.58f));

            node.filterInteractZoneObj = filterZoneObj;
            node.mainInteractZoneObj = mainZoneObj;

            BoxCollider cF = filterZoneObj.GetComponent<BoxCollider>();
            BoxCollider cM = mainZoneObj.GetComponent<BoxCollider>();
            block.onoffColliders = new Collider[] { colBody, cF, cM };
            block.blockColliders = new BoxCollider[] { colBody };

            OccupyingComponent occ = rootObj.GetComponent<OccupyingComponent>();
            if (occ != null) occ.FindRenderers();

            return block;
        }

        private static void ConfigureHopperChestStability(GameObject rootObj, Block block)
        {
            // 清理模板原有 GizmoBox，改为向后伸入箱子 Block 碰撞体 10cm 的专用稳定盒：
            // 贴在箱子侧面时稳定，拆掉箱子时自动触发原版稳定性回收返还漏斗！
            GizmoBox[] oldGizmos = rootObj.GetComponentsInChildren<GizmoBox>(true);
            for (int i = 0; i < oldGizmos.Length; i++)
            {
                if (oldGizmos[i] != null)
                {
                    UnityEngine.Object.DestroyImmediate(oldGizmos[i].gameObject);
                }
            }

            StableComponent stable = rootObj.GetComponent<StableComponent>();
            if (stable == null)
            {
                stable = rootObj.AddComponent<StableComponent>();
            }

            GameObject gizmoObj = new GameObject("HopperChestStableGizmo");
            gizmoObj.transform.SetParent(rootObj.transform, false);
            gizmoObj.transform.localPosition = new Vector3(0f, 0f, -0.10f);
            gizmoObj.transform.localRotation = Quaternion.identity;

            GizmoBox gizmo = gizmoObj.AddComponent<GizmoBox>();
            gizmo.size = new Vector3(0.20f, 0.20f, 0.22f);

            stable.requireAll = true;
            stable.requiredHitCount = 1;
            stable.requiredGizmoColliders = new GizmoBox[] { gizmo };
            block.stableComponent = stable;
        }

        private static GameObject CreateHopperZone(
            Transform parent,
            string name,
            StorageHopperNode owner,
            HopperZoneMode mode,
            int interactLayer,
            Vector3 center,
            Vector3 size)
        {
            GameObject zoneObj = new GameObject(name);
            zoneObj.transform.SetParent(parent, false);
            if (interactLayer >= 0) zoneObj.layer = interactLayer;

            HopperInteractZone zone = zoneObj.AddComponent<HopperInteractZone>();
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
    }
}
