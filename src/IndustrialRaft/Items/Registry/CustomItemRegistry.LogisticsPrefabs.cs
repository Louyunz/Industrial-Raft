using System;
using System.Collections.Generic;
using IndustrialRaft.Compat;
using IndustrialRaft.Core;
using IndustrialRaft.Machines;
using IndustrialRaft.Systems.Logistics;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Items
{
    public static partial class CustomItemRegistry
    {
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
            item.settings_Inventory.Description = "1×1 甲板模块化工业传送带（承载面高 0.65m，自动对齐 1.5m 地基网格）。相邻铺设自动识别并变形为直线/90°左弯/90°右弯，紧邻工业加工机、原型电机或原版储物箱时自动生成防尘对接滑槽与爬坡桥并实现全自动装卸。按 E 放上/取回物料（Shift 批量），按 R 暂停/启动，工业扳手左键切换 1x/2x 速率。";

            Item_Base templateItem;
            Block template = FindCleanPlaceableTemplate(allItems, out templateItem);
            if (templateItem != null)
            {
                RegisterPlacementTemplate(item.UniqueIndex, templateItem);
            }
            Block customPrefab = CreateConveyorBeltPrefab(template, item);

            item.settings_buildable = new ItemInstance_Buildable(customPrefab, true, true, false);
            item.settings_usable = new ItemInstance_Usable(
                "LMB",
                0.15f,
                0,
                true,
                false,
                PlayerAnimation.Index_1_Point,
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

        private static Block CreateConveyorBeltPrefab(Block template, Item_Base item)
        {
            GameObject rootObj;
            Block block;

            if (template != null)
            {
                rootObj = UnityEngine.Object.Instantiate(template.gameObject, _prefabVault.transform);
                rootObj.name = "IR_Prefab_ConveyorBelt";
                block = rootObj.GetComponent<Block>();
                StripTemplateVisuals(rootObj);
            }
            else
            {
                rootObj = new GameObject("IR_Prefab_ConveyorBelt");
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
                "IR_ConveyorBelt_Led",
                new Color(0.16f, 0.96f, 0.58f, 1f),
                0.05f,
                0.85f,
                new Color(0.16f, 0.96f, 0.58f, 1f) * 1.4f);

            Dictionary<string, Material> matMap = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);
            matMap["Mat_ConveyorBaked"] = matBaked;
            matMap["Mat_BeltTrack"] = matTrack;
            matMap["Mat_StatusLed"] = matLed;

            // 1. 直线形态（默认激活）
            GameObject straightRoot = new GameObject("Variant_Straight");
            straightRoot.transform.SetParent(rootObj.transform, false);
            Dictionary<string, Renderer> straightParts = ObjMeshLoader.InstantiateParts(
                "IndustrialRaft.Assets.conveyor_belt_straight.obj",
                straightRoot.transform,
                matMap,
                matBaked);

            Renderer tmpRend;
            // 头/尾端辊独立枢轴（Blender (0, -0.708, 0.606) -> Unity (0, 0.606, +0.708)）
            GameObject frontRollerPivot = new GameObject("FrontRollerPivot");
            frontRollerPivot.transform.SetParent(straightRoot.transform, false);
            frontRollerPivot.transform.localPosition = new Vector3(0f, 0.606f, 0.708f);
            if (straightParts.TryGetValue("Belt_RollerFront", out tmpRend) && tmpRend != null)
            {
                tmpRend.transform.SetParent(frontRollerPivot.transform, false);
                tmpRend.transform.localPosition = new Vector3(0f, -0.606f, -0.708f);
            }

            GameObject rearRollerPivot = new GameObject("RearRollerPivot");
            rearRollerPivot.transform.SetParent(straightRoot.transform, false);
            rearRollerPivot.transform.localPosition = new Vector3(0f, 0.606f, -0.708f);
            if (straightParts.TryGetValue("Belt_RollerRear", out tmpRend) && tmpRend != null)
            {
                tmpRend.transform.SetParent(rearRollerPivot.transform, false);
                tmpRend.transform.localPosition = new Vector3(0f, -0.606f, 0.708f);
            }

            // 2. 90° 左弯形态（默认隐藏，拓扑检测到左侧来料时自动激活）
            GameObject turnLeftRoot = new GameObject("Variant_TurnLeft");
            turnLeftRoot.transform.SetParent(rootObj.transform, false);
            Dictionary<string, Renderer> turnLeftParts = ObjMeshLoader.InstantiateParts(
                "IndustrialRaft.Assets.conveyor_belt_turn_left.obj",
                turnLeftRoot.transform,
                matMap,
                matBaked);
            turnLeftRoot.SetActive(false);

            // 3. 90° 右弯形态（默认隐藏）
            GameObject turnRightRoot = new GameObject("Variant_TurnRight");
            turnRightRoot.transform.SetParent(rootObj.transform, false);
            Dictionary<string, Renderer> turnRightParts = ObjMeshLoader.InstantiateParts(
                "IndustrialRaft.Assets.conveyor_belt_turn_right.obj",
                turnRightRoot.transform,
                matMap,
                matBaked);
            turnRightRoot.SetActive(false);

            // 4. 标准化对接防尘罩模板（默认隐藏，对接机器/箱子时动态实例化）
            GameObject dockHoodTemplate = new GameObject("DockHoodTemplate");
            dockHoodTemplate.transform.SetParent(rootObj.transform, false);
            ObjMeshLoader.InstantiateParts(
                "IndustrialRaft.Assets.conveyor_belt_dock.obj",
                dockHoodTemplate.transform,
                matMap,
                matBaked);
            dockHoodTemplate.SetActive(false);

            GameObject rearDockMount = new GameObject("RearDockMount");
            rearDockMount.transform.SetParent(rootObj.transform, false);
            GameObject frontDockMount = new GameObject("FrontDockMount");
            frontDockMount.transform.SetParent(rootObj.transform, false);

            // 5. 3 个独立 3D 物料展示槽位（复用 IndustrialItemVisuals 物料库）
            MeshRenderer[] itemSlots = new MeshRenderer[ConveyorLane.MaxSlots];
            for (int i = 0; i < ConveyorLane.MaxSlots; i++)
            {
                itemSlots[i] = IndustrialItemVisuals.CreateSlotVisual(
                    "BeltItemSlot_" + i,
                    rootObj.transform,
                    new Vector3(0f, IndustrialItemVisuals.StandardConveyorSurfaceY, 0f),
                    Quaternion.identity,
                    1.0f);
            }

            // 6. 紧贴机体的 Block 碰撞体 + Ignore Raycast 放置重叠盒（允许紧贴相邻格无干涉铺设）
            GameObject bodyColObj = new GameObject("ConveyorBodyCollider");
            bodyColObj.transform.SetParent(rootObj.transform, false);
            int blockLayer = LayerMask.NameToLayer("Block");
            if (blockLayer >= 0) bodyColObj.layer = blockLayer;

            BoxCollider colDeck = bodyColObj.AddComponent<BoxCollider>();
            colDeck.center = new Vector3(0f, 0.36f, 0f);
            colDeck.size = new Vector3(0.84f, 0.72f, 1.46f);

            GameObject overlapObj = new GameObject("ConveyorOverlapBox");
            overlapObj.transform.SetParent(rootObj.transform, false);
            overlapObj.layer = overlapLayer;
            BoxCollider overlapCol = overlapObj.AddComponent<BoxCollider>();
            overlapCol.isTrigger = true;
            overlapCol.center = new Vector3(0f, 0.36f, 0f);
            overlapCol.size = new Vector3(0.80f, 0.68f, 1.32f);
            overlapObj.AddComponent<AdvancedCollision>();

            // 7. 绑定逻辑节点与标准进/出物理物流端口
            ConveyorBeltNode beltNode = rootObj.AddComponent<ConveyorBeltNode>();
            beltNode.straightVariantRoot = straightRoot;
            beltNode.turnLeftVariantRoot = turnLeftRoot;
            beltNode.turnRightVariantRoot = turnRightRoot;
            beltNode.frontRollerPivot = frontRollerPivot.transform;
            beltNode.rearRollerPivot = rearRollerPivot.transform;
            beltNode.rearDockMount = rearDockMount.transform;
            beltNode.frontDockMount = frontDockMount.transform;
            beltNode.dockHoodTemplate = dockHoodTemplate;
            beltNode.itemSlotRenderers = itemSlots;

            if (straightParts.TryGetValue("Belt_Track", out tmpRend)) beltNode.straightTrackRenderer = tmpRend;
            if (turnLeftParts.TryGetValue("Belt_Track", out tmpRend)) beltNode.turnLeftTrackRenderer = tmpRend;
            if (turnRightParts.TryGetValue("Belt_Track", out tmpRend)) beltNode.turnRightTrackRenderer = tmpRend;
            if (straightParts.TryGetValue("Belt_StatusLed", out tmpRend)) beltNode.straightLedRenderer = tmpRend;
            if (turnLeftParts.TryGetValue("Belt_StatusLed", out tmpRend)) beltNode.turnLeftLedRenderer = tmpRend;
            if (turnRightParts.TryGetValue("Belt_StatusLed", out tmpRend)) beltNode.turnRightLedRenderer = tmpRend;

            AutomationPortNode.AttachTo(
                rootObj.transform,
                "AutoPort_BeltIn",
                "belt_in",
                AutomationPortDirection.Input,
                AutomationTransportMedium.SolidBelt,
                new Vector3(0f, IndustrialItemVisuals.StandardConveyorSurfaceY, -0.75f),
                Vector3.back,
                0.70f);
            AutomationPortNode.AttachTo(
                rootObj.transform,
                "AutoPort_BeltOut",
                "belt_out",
                AutomationPortDirection.Output,
                AutomationTransportMedium.SolidBelt,
                new Vector3(0f, IndustrialItemVisuals.StandardConveyorSurfaceY, 0.75f),
                Vector3.forward,
                0.70f);

            RaycastInteractable raycast = rootObj.GetComponent<RaycastInteractable>();
            if (raycast == null) raycast = rootObj.AddComponent<RaycastInteractable>();
            raycast.InitRaycastables();

            GameObject interactObj = new GameObject("ConveyorInteractTrigger");
            interactObj.transform.SetParent(rootObj.transform, false);
            int interactLayer = LayerMask.NameToLayer("RaycastInteractable");
            if (interactLayer >= 0) interactObj.layer = interactLayer;
            BoxCollider interactCol = interactObj.AddComponent<BoxCollider>();
            interactCol.isTrigger = true;
            interactCol.center = new Vector3(0f, 0.56f, 0f);
            interactCol.size = new Vector3(0.92f, 0.62f, 1.44f);
            RaycastInteractable_Redirect redirect = interactObj.AddComponent<RaycastInteractable_Redirect>();
            redirect.SetRaycastInteractableTarget(raycast);
            beltNode.interactTriggerObject = interactObj;

            block.onoffColliders = new Collider[] { colDeck, interactCol };
            block.blockColliders = new BoxCollider[] { colDeck };

            OccupyingComponent occ = rootObj.GetComponent<OccupyingComponent>();
            if (occ != null) occ.FindRenderers();

            if (IndustrialRaftPlugin.Log != null)
            {
                IndustrialRaftPlugin.Log.LogInfo(string.Format(
                    "[IndustrialRaft] Built ConveyorBelt prefab (straight={0}, turnL={1}, turnR={2})",
                    straightParts.Count, turnLeftParts.Count, turnRightParts.Count));
            }

            return block;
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
            item.settings_Inventory.Description = "1×1 工业三向分拣与均衡分流枢纽（后进，前/左/右三出）。默认对所有连通出口轮询均衡分流；对准左/右侧青色过滤箱手持任意物品按 E 即可设定该侧专属分拣过滤（空手按 E 清除），自动将沙子/黏土/爆炸粉末等副产物精准分流至侧方储物箱而不污染主产线。";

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
            // 机械气动拨板独立旋转枢轴（Blender (0, 0, 0.78) -> Unity (0, 0.78, 0)）
            GameObject diverterPivot = new GameObject("SplitterDiverterPivot");
            diverterPivot.transform.SetParent(visualRoot.transform, false);
            diverterPivot.transform.localPosition = new Vector3(0f, 0.78f, 0f);
            if (parts.TryGetValue("Splitter_DiverterArm", out tmpRend) && tmpRend != null)
            {
                tmpRend.transform.SetParent(diverterPivot.transform, false);
                tmpRend.transform.localPosition = new Vector3(0f, -0.78f, 0f);
            }

            // 1 个分拣室物料槽 + 左/右 2 个悬浮 3D 过滤图标预览槽
            MeshRenderer carriedSlot = IndustrialItemVisuals.CreateSlotVisual(
                "SplitterCarriedSlot", rootObj.transform, new Vector3(0f, IndustrialItemVisuals.StandardConveyorSurfaceY, 0f), Quaternion.identity, 1.0f);
            MeshRenderer leftFilterBadge = IndustrialItemVisuals.CreateSlotVisual(
                "LeftFilterBadge", rootObj.transform, new Vector3(-0.52f, 1.36f, 0f), Quaternion.identity, 0.56f);
            MeshRenderer rightFilterBadge = IndustrialItemVisuals.CreateSlotVisual(
                "RightFilterBadge", rootObj.transform, new Vector3(0.52f, 1.36f, 0f), Quaternion.identity, 0.56f);

            // 紧贴碰撞体 + Ignore Raycast 重叠盒
            GameObject bodyColObj = new GameObject("SplitterBodyCollider");
            bodyColObj.transform.SetParent(rootObj.transform, false);
            int blockLayer = LayerMask.NameToLayer("Block");
            if (blockLayer >= 0) bodyColObj.layer = blockLayer;
            BoxCollider colBody = bodyColObj.AddComponent<BoxCollider>();
            colBody.center = new Vector3(0f, 0.68f, 0f);
            colBody.size = new Vector3(1.12f, 1.36f, 1.12f);

            GameObject overlapObj = new GameObject("SplitterOverlapBox");
            overlapObj.transform.SetParent(rootObj.transform, false);
            overlapObj.layer = overlapLayer;
            BoxCollider overlapCol = overlapObj.AddComponent<BoxCollider>();
            overlapCol.isTrigger = true;
            overlapCol.center = new Vector3(0f, 0.68f, 0f);
            overlapCol.size = new Vector3(1.24f, 1.32f, 1.24f);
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

            // 4 个标准化物理物流端口（后进 + 前/左/右出）
            AutomationPortNode.AttachTo(rootObj.transform, "AutoPort_SplitIn", "split_in", AutomationPortDirection.Input, AutomationTransportMedium.SolidBelt,
                new Vector3(0f, IndustrialItemVisuals.StandardConveyorSurfaceY, -0.75f), Vector3.back, 0.70f);
            AutomationPortNode.AttachTo(rootObj.transform, "AutoPort_SplitStraight", "split_straight", AutomationPortDirection.Output, AutomationTransportMedium.SolidBelt,
                new Vector3(0f, IndustrialItemVisuals.StandardConveyorSurfaceY, 0.75f), Vector3.forward, 0.70f);
            AutomationPortNode.AttachTo(rootObj.transform, "AutoPort_SplitLeft", "split_left", AutomationPortDirection.Output, AutomationTransportMedium.SolidBelt,
                new Vector3(-0.75f, IndustrialItemVisuals.StandardConveyorSurfaceY, 0f), Vector3.left, 0.70f);
            AutomationPortNode.AttachTo(rootObj.transform, "AutoPort_SplitRight", "split_right", AutomationPortDirection.Output, AutomationTransportMedium.SolidBelt,
                new Vector3(0.75f, IndustrialItemVisuals.StandardConveyorSurfaceY, 0f), Vector3.right, 0.70f);

            int interactLayer = LayerMask.NameToLayer("RaycastInteractable");

            // 无重叠 3 分区纯实景交互区：左侧过滤箱 (-X)、右侧过滤箱 (+X) 与中央主体
            GameObject leftZoneObj = CreateSplitterZone(rootObj.transform, "SplitterInteractLeft", node, SplitterZoneMode.LeftFilter, interactLayer,
                new Vector3(-0.56f, 1.24f, 0f), new Vector3(0.32f, 0.42f, 0.56f));
            GameObject rightZoneObj = CreateSplitterZone(rootObj.transform, "SplitterInteractRight", node, SplitterZoneMode.RightFilter, interactLayer,
                new Vector3(0.56f, 1.24f, 0f), new Vector3(0.32f, 0.42f, 0.56f));
            GameObject mainZoneObj = CreateSplitterZone(rootObj.transform, "SplitterInteractMain", node, SplitterZoneMode.Main, interactLayer,
                new Vector3(0f, 0.74f, 0f), new Vector3(0.78f, 1.12f, 1.28f));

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

            if (IndustrialRaftPlugin.Log != null)
            {
                IndustrialRaftPlugin.Log.LogInfo(string.Format(
                    "[IndustrialRaft] Built ConveyorSplitter prefab (parts={0})",
                    parts.Count));
            }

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
    }
}
