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
        private static Item_Base BuildConveyorBeltItem(List<Item_Base> allItems)
        {
            Item_Base item = ScriptableObject.CreateInstance<Item_Base>();
            item.name = PluginInfo.ItemNameConveyorBelt;
            item.Initialize(PluginInfo.ItemIndexConveyorBelt, PluginInfo.ItemNameConveyorBelt, 1);

            InitDefaultEmptySettings(item);

            Sprite icon = ProceduralAssetFactory.LoadItemIcon(PluginInfo.ItemNameConveyorBelt);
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

            Texture2D beltAoOverlay = ProceduralAssetFactory.LoadBakedAoDetailTexture(
                "IndustrialRaft.Assets.conveyor_belt_ao.png",
                "IR_ConveyorBelt_ContactAO_Overlay",
                0.70f);
            Material matSteel = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Belt_Steel", new Color(0.45f, 0.48f, 0.52f, 1f), 0.80f, 0.60f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.32f, 1511, 1.20f),
                beltAoOverlay);
            Material matIron = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Belt_CastIron", new Color(0.21f, 0.23f, 0.26f, 1f), 0.72f, 0.48f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.44f, 1523, 1.10f),
                beltAoOverlay);
            Material matHull = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Belt_Hull", new Color(0.20f, 0.40f, 0.44f, 1f), 0.16f, 0.52f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.28f, 1531, 1.20f),
                beltAoOverlay);
            Material matWood = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Belt_Wood", new Color(0.46f, 0.31f, 0.19f, 1f), 0.02f, 0.16f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredWood, 0.88f, 1543, 1.20f),
                beltAoOverlay);
            Material matHazard = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Belt_Hazard", new Color(0.90f, 0.66f, 0.13f, 1f), 0.10f, 0.48f,
                    ProceduralAssetFactory.WeatheringStyle.HazardStripes, 0.28f, 1553, 1.35f),
                beltAoOverlay);
            Material matRoller = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Belt_Roller", new Color(0.68f, 0.71f, 0.75f, 1f), 0.90f, 0.72f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.14f, 1559, 1.40f),
                beltAoOverlay);
            Material matRubber = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateSolidMaterial("IR_Belt_RubberFlap", new Color(0.12f, 0.13f, 0.14f, 1f), 0.02f, 0.22f, Color.black),
                beltAoOverlay);
            Material matTrack = ConveyorNetworkManager.GetSharedTrackMaterial(1);
            Material matLed = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_ConveyorTool_Led",
                new Color(0.16f, 0.96f, 0.58f, 1f),
                0.05f, 0.85f,
                new Color(0.16f, 0.96f, 0.58f, 1f) * 1.4f);

            Dictionary<string, Material> matMap = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);
            matMap["Mat_WeatheredSteel"] = matSteel;
            matMap["Mat_CastIron"] = matIron;
            matMap["Mat_ConveyorHull"] = matHull;
            matMap["Mat_Driftwood"] = matWood;
            matMap["Mat_HazardYellow"] = matHazard;
            matMap["Mat_RollerSteel"] = matRoller;
            matMap["Mat_RubberFlap"] = matRubber;
            matMap["Mat_BeltTrack"] = matTrack;
            matMap["Mat_StatusLed"] = matLed;

            ObjMeshLoader.InstantiateParts(
                "IndustrialRaft.Assets.conveyor_belt_straight.obj",
                miniRoot.transform,
                matMap,
                matSteel,
                true);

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

        private static Item_Base BuildConveyorSplitterItem(List<Item_Base> allItems)
        {
            Item_Base item = ScriptableObject.CreateInstance<Item_Base>();
            item.name = PluginInfo.ItemNameConveyorSplitter;
            item.Initialize(PluginInfo.ItemIndexConveyorSplitter, PluginInfo.ItemNameConveyorSplitter, 1);

            InitDefaultEmptySettings(item);

            Sprite icon = ProceduralAssetFactory.LoadItemIcon(PluginInfo.ItemNameConveyorSplitter);
            item.settings_Inventory = new ItemInstance_Inventory(icon, "IR/Item/ConveyorSplitter", ResolveConfiguredStackSize(PluginInfo.ItemNameConveyorSplitter));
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

            item.settings_recipe = BuildConfiguredRecipe(allItems, PluginInfo.ItemNameConveyorSplitter);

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

            Texture2D splitAoOverlay = ProceduralAssetFactory.LoadBakedAoDetailTexture(
                "IndustrialRaft.Assets.conveyor_splitter_ao.png",
                "IR_Splitter_ContactAO_Overlay",
                0.72f);

            Material matSteel = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Splitter_Steel", new Color(0.45f, 0.48f, 0.52f, 1f), 0.80f, 0.60f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.32f, 1601, 1.20f),
                splitAoOverlay);
            Material matIron = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Splitter_CastIron", new Color(0.21f, 0.23f, 0.26f, 1f), 0.72f, 0.48f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.44f, 1609, 1.10f),
                splitAoOverlay);
            Material matHull = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Splitter_Hull", new Color(0.18f, 0.38f, 0.43f, 1f), 0.16f, 0.52f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.28f, 1619, 1.20f),
                splitAoOverlay);
            Material matWood = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Splitter_Wood", new Color(0.46f, 0.31f, 0.19f, 1f), 0.02f, 0.16f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredWood, 0.88f, 1627, 1.20f),
                splitAoOverlay);
            Material matHazard = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Splitter_Hazard", new Color(0.90f, 0.66f, 0.13f, 1f), 0.10f, 0.48f,
                    ProceduralAssetFactory.WeatheringStyle.HazardStripes, 0.28f, 1637, 1.35f),
                splitAoOverlay);
            Material matBrass = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Splitter_Brass", new Color(0.82f, 0.64f, 0.24f, 1f), 0.90f, 0.70f,
                    ProceduralAssetFactory.WeatheringStyle.OxidizedCopper, 0.14f, 1657, 1.35f),
                splitAoOverlay);
            Material matRoller = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Splitter_Roller", new Color(0.68f, 0.71f, 0.75f, 1f), 0.90f, 0.72f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.14f, 1667, 1.40f),
                splitAoOverlay);

            Material matTrack = ConveyorNetworkManager.GetSharedTrackMaterial(1);
            Material matGlass = ProceduralAssetFactory.CreateTransparentMaterial("IR_Splitter_Glass", new Color(0.58f, 0.84f, 0.90f, 0.34f), 0.90f, Color.black);
            Material matLed = ProceduralAssetFactory.CreateSolidMaterial("IR_Splitter_Led", new Color(0.16f, 0.96f, 0.58f, 1f), 0.05f, 0.85f, new Color(0.16f, 0.96f, 0.58f, 1f) * 1.4f);
            Material matLeftLed = ProceduralAssetFactory.CreateSolidMaterial("IR_Splitter_LeftLed", new Color(0.24f, 0.30f, 0.34f, 1f), 0.05f, 0.85f, Color.black);
            Material matRightLed = ProceduralAssetFactory.CreateSolidMaterial("IR_Splitter_RightLed", new Color(0.24f, 0.30f, 0.34f, 1f), 0.05f, 0.85f, Color.black);

            Dictionary<string, Material> matMap = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);
            matMap["Mat_WeatheredSteel"] = matSteel;
            matMap["Mat_CastIron"] = matIron;
            matMap["Mat_SplitterHull"] = matHull;
            matMap["Mat_Driftwood"] = matWood;
            matMap["Mat_HazardYellow"] = matHazard;
            matMap["Mat_Brass"] = matBrass;
            matMap["Mat_RollerSteel"] = matRoller;
            matMap["Mat_BeltTrack"] = matTrack;
            matMap["Mat_GlassWindow"] = matGlass;
            matMap["Mat_StatusLed"] = matLed;
            matMap["Mat_LeftFilterLed"] = matLeftLed;
            matMap["Mat_RightFilterLed"] = matRightLed;

            Dictionary<string, Renderer> parts = ObjMeshLoader.InstantiateParts(
                "IndustrialRaft.Assets.conveyor_splitter.obj",
                visualRoot.transform,
                matMap,
                matSteel,
                true);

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
        private static Item_Base BuildStorageHopperItem(List<Item_Base> allItems)
        {
            Item_Base item = ScriptableObject.CreateInstance<Item_Base>();
            item.name = PluginInfo.ItemNameStorageHopper;
            item.Initialize(PluginInfo.ItemIndexStorageHopper, PluginInfo.ItemNameStorageHopper, 1);

            InitDefaultEmptySettings(item);

            Sprite icon = ProceduralAssetFactory.LoadItemIcon(PluginInfo.ItemNameStorageHopper);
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

            item.settings_recipe = BuildConfiguredRecipe(allItems, PluginInfo.ItemNameStorageHopper);

            return item;
        }

        private static Block CreateStorageHopperPrefab(Block template, Item_Base item)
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
            GameObject visualRoot = ctx.VisualRoot;

            // 清理模板原有 GizmoBox，改为向后伸入箱子 Block 碰撞体 10cm 的专用稳定盒：
            // 贴在箱子侧面时稳定，拆掉箱子时自动触发原版稳定性回收返还漏斗！
            ConfigureStabilityGizmo(
                rootObj,
                block,
                "HopperChestStableGizmo",
                new Vector3(0f, 0f, -0.10f),
                new Vector3(0.20f, 0.20f, 0.22f));

            Texture2D hopperAoOverlay = ProceduralAssetFactory.LoadBakedAoDetailTexture(
                "IndustrialRaft.Assets.storage_hopper_ao.png",
                "IR_Hopper_ContactAO_Overlay",
                0.72f);

            Material matSteel = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Hopper_Steel", new Color(0.32f, 0.35f, 0.39f, 1f), 0.80f, 0.60f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.30f, 1709, 1.25f),
                hopperAoOverlay);
            Material matHull = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Hopper_HullTeal", new Color(0.16f, 0.44f, 0.48f, 1f), 0.16f, 0.52f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.28f, 1721, 1.25f),
                hopperAoOverlay);
            Material matIron = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Hopper_CastIron", new Color(0.17f, 0.19f, 0.22f, 1f), 0.74f, 0.48f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.42f, 1733, 1.15f),
                hopperAoOverlay);
            Material matBrass = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Hopper_Brass", new Color(0.82f, 0.62f, 0.24f, 1f), 0.90f, 0.70f,
                    ProceduralAssetFactory.WeatheringStyle.OxidizedCopper, 0.14f, 1747, 1.35f),
                hopperAoOverlay);
            Material matHazard = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Hopper_Hazard", new Color(0.90f, 0.66f, 0.13f, 1f), 0.10f, 0.48f,
                    ProceduralAssetFactory.WeatheringStyle.HazardStripes, 0.28f, 1759, 1.40f),
                hopperAoOverlay);
            Material matRoller = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Hopper_Roller", new Color(0.64f, 0.68f, 0.72f, 1f), 0.90f, 0.72f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.14f, 1777, 1.40f),
                hopperAoOverlay);

            Material matGlass = ProceduralAssetFactory.CreateTransparentMaterial(
                "IR_Hopper_Glass", new Color(0.58f, 0.84f, 0.90f, 0.34f), 0.90f, Color.black);
            Material matModeLed = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_Hopper_ModeLed", new Color(0.16f, 0.96f, 0.58f, 1f), 0.05f, 0.85f, new Color(0.16f, 0.96f, 0.58f, 1f) * 1.6f);
            Material matFilterLed = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_Hopper_FilterLed", new Color(0.24f, 0.30f, 0.34f, 1f), 0.05f, 0.85f, Color.black);

            Dictionary<string, Material> matMap = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);
            matMap["Src_Steel"] = matSteel;
            matMap["Src_HullTeal"] = matHull;
            matMap["Src_CastIron"] = matIron;
            matMap["Src_Brass"] = matBrass;
            matMap["Src_Hazard"] = matHazard;
            matMap["Src_Roller"] = matRoller;
            matMap["Mat_GlassWindow"] = matGlass;
            matMap["Mat_ModeLed"] = matModeLed;
            matMap["Mat_FilterLed"] = matFilterLed;

            Dictionary<string, Renderer> parts = ObjMeshLoader.InstantiateParts(
                "IndustrialRaft.Assets.storage_hopper.obj",
                visualRoot.transform,
                matMap,
                matSteel,
                true);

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

            // 实体碰撞箱位于箱体外部（宽 0.82m，Y: -0.12..+0.41，Z: 0.02..0.58，顶面严格低于主/过滤交互区避免遮挡射线）
            BoxCollider colBody = AddSolidBoxCollider(
                rootObj.transform, "HopperBodyCollider", new Vector3(0f, 0.145f, 0.30f), new Vector3(0.82f, 0.53f, 0.56f));

            // 重叠盒严格从 Z=+0.11 起向外延伸，避开所附着箱子自身碰撞体，同时防止同侧重复叠放漏斗或穿墙
            AddOverlapBox(
                rootObj.transform, "HopperOverlapBox", ctx.OverlapLayer, new Vector3(0f, 0.16f, 0.34f), new Vector3(0.76f, 0.50f, 0.46f));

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

            // 顶部过滤交互区（Y: +0.42..+0.84, Z: 0.00..+0.44）：完整覆盖顶部青色过滤盒、指示灯与 3D 旋转过滤图标，且完全位于实体碰撞箱上方防遮挡
            HopperInteractZone filterZone;
            GameObject filterZoneObj = CreateInteractZone<HopperInteractZone>(
                rootObj.transform, "HopperInteractFilter", new Vector3(0f, 0.63f, 0.22f), new Vector3(0.56f, 0.42f, 0.44f), out filterZone);
            filterZone.ownerNode = node;
            filterZone.zoneMode = HopperZoneMode.Filter;

            // 漏斗主体交互区（Y: -0.14..+0.42, Z: +0.01..+0.61）：外包实体碰撞箱四周与顶面，杜绝射线死区
            HopperInteractZone mainZone;
            GameObject mainZoneObj = CreateInteractZone<HopperInteractZone>(
                rootObj.transform, "HopperInteractMain", new Vector3(0f, 0.14f, 0.31f), new Vector3(0.86f, 0.56f, 0.60f), out mainZone);
            mainZone.ownerNode = node;
            mainZone.zoneMode = HopperZoneMode.Main;

            node.filterInteractZoneObj = filterZoneObj;
            node.mainInteractZoneObj = mainZoneObj;

            FinalizePlaceableBlockPrefab(
                block,
                new BoxCollider[] { colBody },
                new Collider[] { colBody, filterZoneObj.GetComponent<BoxCollider>(), mainZoneObj.GetComponent<BoxCollider>() });

            return block;
        }
    }
}
