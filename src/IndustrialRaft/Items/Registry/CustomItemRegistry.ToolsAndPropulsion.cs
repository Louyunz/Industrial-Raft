using System;
using System.Collections.Generic;
using IndustrialRaft.Compat;
using IndustrialRaft.Core;
using IndustrialRaft.Machines;
using IndustrialRaft.Systems;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Items
{
    public static partial class CustomItemRegistry
    {
        private static Item_Base BuildWrenchItem(List<Item_Base> allItems)
        {
            Item_Base item = ScriptableObject.CreateInstance<Item_Base>();
            item.name = PluginInfo.ItemNameWrench;
            item.Initialize(PluginInfo.ItemIndexWrench, PluginInfo.ItemNameWrench, 1);

            InitDefaultEmptySettings(item);

            Sprite icon = ProceduralAssetFactory.LoadItemIcon(PluginInfo.ItemNameWrench);
            item.settings_Inventory = new ItemInstance_Inventory(icon, "IR/Item/IndustrialWrench", ResolveConfiguredStackSize(PluginInfo.ItemNameWrench));
            item.settings_Inventory.DisplayName = "工业扳手";
            item.settings_Inventory.Description = "工业化基础工具。手持后对准工业机器左键可切换转速挡位与启停。";

            item.settings_usable = new ItemInstance_Usable(
                "LMB",
                0.35f,
                0,
                true,
                false,
                PlayerAnimation.Index_4_HammerAxe,
                PlayerAnimation.Trigger_ItemHitTrigger,
                false,
                false,
                false,
                "ItemHitTrigger");

            item.settings_recipe = BuildConfiguredRecipe(allItems, PluginInfo.ItemNameWrench);

            return item;
        }


        private static Item_Base BuildCableConnectorItem(List<Item_Base> allItems)
        {
            Item_Base item = ScriptableObject.CreateInstance<Item_Base>();
            item.name = PluginInfo.ItemNameCableConnector;
            item.Initialize(PluginInfo.ItemIndexCableConnector, PluginInfo.ItemNameCableConnector, 1);

            InitDefaultEmptySettings(item);

            Sprite icon = ProceduralAssetFactory.LoadItemIcon(PluginInfo.ItemNameCableConnector);
            item.settings_Inventory = new ItemInstance_Inventory(icon, "IR/Item/CableConnector", ResolveConfiguredStackSize(PluginInfo.ItemNameCableConnector));
            item.settings_Inventory.DisplayName = "电缆连接头";
            item.settings_Inventory.Description = "末端双极接线头。手持后左键依次点击甲板电缆接线盒和附近的电池充电座即可接入供电，右键取消或拆除。";

            item.settings_usable = new ItemInstance_Usable(
                "LMB",
                0.25f,
                0,
                true,
                false,
                PlayerAnimation.Index_5_HoldItem,
                PlayerAnimation.None,
                false,
                false,
                false,
                string.Empty);

            item.settings_recipe = BuildConfiguredRecipe(allItems, PluginInfo.ItemNameCableConnector);

            return item;
        }


        private static Item_Base BuildElectricEngineItem(List<Item_Base> allItems)
        {
            Item_Base item = ScriptableObject.CreateInstance<Item_Base>();
            item.name = PluginInfo.ItemNameElectricEngine;
            item.Initialize(PluginInfo.ItemIndexElectricEngine, PluginInfo.ItemNameElectricEngine, 1);

            InitDefaultEmptySettings(item);

            Sprite icon = ProceduralAssetFactory.LoadItemIcon(PluginInfo.ItemNameElectricEngine);
            item.settings_Inventory = new ItemInstance_Inventory(icon, "IR/Item/ElectricEngine", ResolveConfiguredStackSize(PluginInfo.ItemNameElectricEngine));
            item.settings_Inventory.DisplayName = "重型电动推进引擎";
            item.settings_Inventory.Description = "3x3 甲板中央大明轮电动船用引擎（额定 180W，承重 250 地基）。接入电网后按 E 启停，按 R 或扳手左键切换前进/倒船，可与原版引擎叠加推力。";

            Item_Base templateItem;
            Block template = FindCleanPlaceableTemplate(allItems, out templateItem);
            if (templateItem != null)
            {
                RegisterPlacementTemplate(item.UniqueIndex, templateItem);
            }
            Block customPrefab = CreateElectricEnginePrefab(template, item);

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

            item.settings_recipe = BuildConfiguredRecipe(allItems, PluginInfo.ItemNameElectricEngine);

            return item;
        }

        private static Block CreateElectricEnginePrefab(Block template, Item_Base item)
        {
            GameObject rootObj;
            Block block;

            if (template != null)
            {
                rootObj = UnityEngine.Object.Instantiate(template.gameObject, _prefabVault.transform);
                rootObj.name = "IR_Prefab_ElectricEngine";
                block = rootObj.GetComponent<Block>();
                StripTemplateVisuals(rootObj);
            }
            else
            {
                rootObj = new GameObject("IR_Prefab_ElectricEngine");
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

            // Blender OBJ 导出 forward_axis='-Z'，绕 Y 旋转 180° 使引擎正面控制台与接线盒朝向 +Z；
            // 放置锚点位于左侧支撑甲板 (0,0,0)，整机向右偏移 CenterLocalOffset (+1.5m) 让中央大明轮悬伸入水池
            GameObject visualRoot = new GameObject("VisualRoot");
            visualRoot.transform.SetParent(rootObj.transform, false);
            visualRoot.transform.localPosition = ElectricEngineNode.CenterLocalOffset;
            visualRoot.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);

            // 混合双 UV 架构（UV0 = 512+ px/m 分材质真实 PBR 平铺 + UV1 = Cycles 接触 AO 叠加）
            Texture2D engineAoOverlay = ProceduralAssetFactory.LoadBakedAoDetailTexture(
                "IndustrialRaft.Assets.electric_engine_ao.png",
                "IR_EE_ContactAO_Overlay",
                0.74f);

            Dictionary<string, Material> matMap = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);
            Material matWoodFrame = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_EE_WoodFrame", new Color(0.42f, 0.27f, 0.16f, 1f), 0.00f, 0.22f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredWood, 0.90f, 163, 1.15f),
                engineAoOverlay);
            Material matWoodPaddle = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_EE_WoodPaddle", new Color(0.54f, 0.36f, 0.20f, 1f), 0.00f, 0.26f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredWood, 0.88f, 269, 1.25f),
                engineAoOverlay);
            Material matCastIron = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_EE_CastIron", new Color(0.19f, 0.21f, 0.24f, 1f), 0.72f, 0.46f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.46f, 373, 1.05f),
                engineAoOverlay);
            Material matSteel = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_EE_WeatheredSteel", new Color(0.42f, 0.46f, 0.50f, 1f), 0.80f, 0.60f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.34f, 479, 1.15f),
                engineAoOverlay);
            Material matTeal = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_EE_EnamelTeal", new Color(0.15f, 0.42f, 0.46f, 1f), 0.18f, 0.58f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.28f, 577, 1.15f),
                engineAoOverlay);
            Material matCopper = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_EE_CopperCoil", new Color(0.82f, 0.45f, 0.20f, 1f), 0.88f, 0.72f,
                    ProceduralAssetFactory.WeatheringStyle.OxidizedCopper, 0.16f, 683, 1.35f),
                engineAoOverlay);
            Material matBrass = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_EE_Brass", new Color(0.80f, 0.62f, 0.24f, 1f), 0.86f, 0.70f,
                    ProceduralAssetFactory.WeatheringStyle.OxidizedCopper, 0.16f, 787, 1.35f),
                engineAoOverlay);
            Material matCeramic = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_EE_Ceramic", new Color(0.86f, 0.84f, 0.78f, 1f), 0.04f, 0.72f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredCeramic, 0.14f, 883, 1.40f),
                engineAoOverlay);
            Material matHazard = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_EE_HazardYellow", new Color(0.92f, 0.70f, 0.14f, 1f), 0.12f, 0.48f,
                    ProceduralAssetFactory.WeatheringStyle.HazardStripes, 0.36f, 991, 1.40f),
                engineAoOverlay);
            Material matDark = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_EE_DarkPanel", new Color(0.13f, 0.15f, 0.18f, 1f), 0.32f, 0.46f,
                    ProceduralAssetFactory.WeatheringStyle.DarkConsole, 0.28f, 1093, 1.20f),
                engineAoOverlay);
            Material matRubber = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateSolidMaterial("IR_EE_Rubber", new Color(0.10f, 0.11f, 0.12f, 1f), 0.04f, 0.26f, Color.black),
                engineAoOverlay);
            Material matRed = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_EE_RedPaint", new Color(0.76f, 0.18f, 0.15f, 1f), 0.16f, 0.56f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.26f, 1193, 1.20f),
                engineAoOverlay);
            Material matBlue = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateSolidMaterial("IR_EE_BlueTerminal", new Color(0.16f, 0.44f, 0.88f, 1f), 0.35f, 0.60f, Color.black),
                engineAoOverlay);
            Material matGauge = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateSolidMaterial("IR_EE_GaugeDial", new Color(0.92f, 0.90f, 0.82f, 1f), 0.04f, 0.75f, Color.black),
                engineAoOverlay);

            // 动态指示灯与警示贴花材质不叠加 UV1 AO，保留原始 UV0
            Material matLed = ProceduralAssetFactory.CreateSolidMaterial("IR_EE_IndicatorLed", new Color(0.55f, 0.14f, 0.14f, 1f), 0.10f, 0.85f, new Color(0.16f, 0.04f, 0.04f, 1f));
            Material matWarnHv = ProceduralAssetFactory.CreateWarningDecalMaterial("IR_EE_WarnHV", 0);
            Material matWarnHot = ProceduralAssetFactory.CreateWarningDecalMaterial("IR_EE_WarnHot", 1);
            // 前甲板推力方向箭头为 Unity 原生 Cube（无 UV1），使用无 AO 叠加的纯警示黄材质
            Material matArrow = ProceduralAssetFactory.CreateSolidMaterial("IR_EE_ArrowYellow", new Color(0.94f, 0.72f, 0.14f, 1f), 0.16f, 0.50f, Color.black);

            matMap["Mat_WoodFrame"] = matWoodFrame;
            matMap["Mat_WoodPaddle"] = matWoodPaddle;
            matMap["Mat_CastIron"] = matCastIron;
            matMap["Mat_WeatheredSteel"] = matSteel;
            matMap["Mat_WeatheredSteel_Rot"] = matSteel;
            matMap["Mat_EnamelTeal"] = matTeal;
            matMap["Mat_CopperCoil"] = matCopper;
            matMap["Mat_Brass"] = matBrass;
            matMap["Mat_Brass_Rot"] = matBrass;
            matMap["Mat_Ceramic"] = matCeramic;
            matMap["Mat_HazardYellow"] = matHazard;
            matMap["Mat_DarkPanel"] = matDark;
            matMap["Mat_Rubber"] = matRubber;
            matMap["Mat_RedPaint"] = matRed;
            matMap["Mat_RedPaint_Rot"] = matRed;
            matMap["Mat_BlueTerminal"] = matBlue;
            matMap["Mat_GaugeDial"] = matGauge;
            matMap["Mat_IndicatorLed"] = matLed;
            matMap["Mat_WarningHV"] = matWarnHv;
            matMap["Mat_WarningHot"] = matWarnHot;

            Dictionary<string, Renderer> parts = ObjMeshLoader.InstantiateParts(
                "IndustrialRaft.Assets.electric_engine.obj",
                visualRoot.transform,
                matMap,
                matCastIron,
                true);

            // 为 OBJ 静态世界顶点创建动画枢轴（VisualRoot 本地空间中 Blender (X,Y,Z) -> (-X, Z, -Y)）
            GameObject paddlePivot = new GameObject("PaddleWheelPivot");
            paddlePivot.transform.SetParent(visualRoot.transform, false);
            paddlePivot.transform.localPosition = new Vector3(0f, 0.74f, 0f);
            paddlePivot.transform.localRotation = Quaternion.identity;

            Renderer tmpRend;
            if (parts.TryGetValue("Engine_PaddleWheel_Metal", out tmpRend) && tmpRend != null)
            {
                tmpRend.transform.SetParent(paddlePivot.transform, false);
                tmpRend.transform.localPosition = new Vector3(0f, -0.74f, 0f);
            }
            if (parts.TryGetValue("Engine_PaddleWheel_Blades", out tmpRend) && tmpRend != null)
            {
                tmpRend.transform.SetParent(paddlePivot.transform, false);
                tmpRend.transform.localPosition = new Vector3(0f, -0.74f, 0f);
            }
            if (parts.TryGetValue("Engine_BullGears", out tmpRend) && tmpRend != null)
            {
                tmpRend.transform.SetParent(paddlePivot.transform, false);
                tmpRend.transform.localPosition = new Vector3(0f, -0.74f, 0f);
            }

            // 小齿轮与水平驱动轴枢轴（Blender (0, -0.515, 0.74) -> VisualRoot (0, 0.74, +0.515)）
            GameObject pinionPivot = new GameObject("PinionGearPivot");
            pinionPivot.transform.SetParent(visualRoot.transform, false);
            pinionPivot.transform.localPosition = new Vector3(0f, 0.74f, 0.515f);
            pinionPivot.transform.localRotation = Quaternion.identity;
            if (parts.TryGetValue("Engine_PinionGears", out tmpRend) && tmpRend != null)
            {
                tmpRend.transform.SetParent(pinionPivot.transform, false);
                tmpRend.transform.localPosition = new Vector3(0f, -0.74f, -0.515f);
            }

            GameObject throttlePivot = new GameObject("ThrottleLeverPivot");
            throttlePivot.transform.SetParent(visualRoot.transform, false);
            throttlePivot.transform.localPosition = new Vector3(1.80f, 1.10f, -1.24f);
            throttlePivot.transform.localRotation = Quaternion.identity;
            if (parts.TryGetValue("Engine_ThrottleLever", out tmpRend) && tmpRend != null)
            {
                tmpRend.transform.SetParent(throttlePivot.transform, false);
                tmpRend.transform.localPosition = new Vector3(-1.80f, -1.10f, 1.24f);
            }

            GameObject dirPivot = new GameObject("DirectionLeverPivot");
            dirPivot.transform.SetParent(visualRoot.transform, false);
            dirPivot.transform.localPosition = new Vector3(1.36f, 1.10f, -1.24f);
            dirPivot.transform.localRotation = Quaternion.identity;
            if (parts.TryGetValue("Engine_DirectionLever", out tmpRend) && tmpRend != null)
            {
                tmpRend.transform.SetParent(dirPivot.transform, false);
                tmpRend.transform.localPosition = new Vector3(-1.36f, -1.10f, 1.24f);
            }

            // 正向推力方向指示箭头（位于前甲板桥面，严格指向 rootObj.transform.forward / +Z，放置预览与实机均可见）
            CreateEngineDirectionArrow(rootObj.transform, ElectricEngineNode.CenterLocalOffset + new Vector3(0f, 0.115f, 1.78f), matArrow);

            // 分段低干涉物理碰撞体（左/右电机舱、前/后甲板桥、中央明轮罩）
            GameObject bodyColObj = new GameObject("EngineBodyCollider");
            bodyColObj.transform.SetParent(rootObj.transform, false);
            bodyColObj.transform.localPosition = ElectricEngineNode.CenterLocalOffset;
            int blockLayer = LayerMask.NameToLayer("Block");
            if (blockLayer >= 0)
            {
                bodyColObj.layer = blockLayer;
            }

            BoxCollider leftPodCol = bodyColObj.AddComponent<BoxCollider>();
            leftPodCol.center = new Vector3(-1.62f, 0.56f, 0f);
            leftPodCol.size = new Vector3(1.06f, 1.12f, 4.30f);

            BoxCollider rightPodCol = bodyColObj.AddComponent<BoxCollider>();
            rightPodCol.center = new Vector3(1.62f, 0.56f, 0f);
            rightPodCol.size = new Vector3(1.06f, 1.12f, 4.30f);

            BoxCollider foreBridgeCol = bodyColObj.AddComponent<BoxCollider>();
            foreBridgeCol.center = new Vector3(0f, 0.14f, 1.72f);
            foreBridgeCol.size = new Vector3(2.20f, 0.28f, 0.96f);

            BoxCollider aftBridgeCol = bodyColObj.AddComponent<BoxCollider>();
            aftBridgeCol.center = new Vector3(0f, 0.14f, -1.72f);
            aftBridgeCol.size = new Vector3(2.20f, 0.28f, 0.96f);

            BoxCollider wheelGuardCol = bodyColObj.AddComponent<BoxCollider>();
            wheelGuardCol.center = new Vector3(0f, 0.88f, 0f);
            wheelGuardCol.size = new Vector3(1.96f, 1.30f, 1.96f);

            // 放置重叠检测盒（略内缩于 4.5m，允许相邻地块紧贴放置甲板电缆或墙体）
            GameObject overlapObj = new GameObject("EngineOverlapBox");
            overlapObj.transform.SetParent(rootObj.transform, false);
            overlapObj.transform.localPosition = ElectricEngineNode.CenterLocalOffset;
            overlapObj.layer = overlapLayer;
            BoxCollider overlapCol = overlapObj.AddComponent<BoxCollider>();
            overlapCol.isTrigger = true;
            overlapCol.center = new Vector3(0f, 0.55f, 0f);
            overlapCol.size = new Vector3(4.10f, 1.10f, 4.10f);
            overlapObj.AddComponent<AdvancedCollision>();

            ElectricEngineNode engineNode = rootObj.AddComponent<ElectricEngineNode>();
            engineNode.paddleWheelPivot = paddlePivot.transform;
            engineNode.pinionGearPivot = pinionPivot.transform;
            engineNode.throttleLeverPivot = throttlePivot.transform;
            engineNode.directionLeverPivot = dirPivot.transform;
            if (parts.TryGetValue("Engine_IndicatorLed", out tmpRend)) engineNode.indicatorRenderer = tmpRend;

            RaycastInteractable raycast = rootObj.GetComponent<RaycastInteractable>();
            if (raycast == null)
            {
                raycast = rootObj.AddComponent<RaycastInteractable>();
            }
            raycast.InitRaycastables();

            GameObject interactObj = new GameObject("EngineInteractTrigger");
            interactObj.transform.SetParent(rootObj.transform, false);
            interactObj.transform.localPosition = ElectricEngineNode.CenterLocalOffset;
            int interactLayer = LayerMask.NameToLayer("RaycastInteractable");
            if (interactLayer >= 0)
            {
                interactObj.layer = interactLayer;
            }
            BoxCollider interactCol = interactObj.AddComponent<BoxCollider>();
            interactCol.isTrigger = true;
            interactCol.center = new Vector3(0f, 0.85f, 0f);
            interactCol.size = new Vector3(4.35f, 1.70f, 4.35f);
            RaycastInteractable_Redirect redirect = interactObj.AddComponent<RaycastInteractable_Redirect>();
            redirect.SetRaycastInteractableTarget(raycast);
            engineNode.interactTriggerObject = interactObj;

            block.onoffColliders = new Collider[] { leftPodCol, rightPodCol, foreBridgeCol, aftBridgeCol, wheelGuardCol, interactCol };
            block.blockColliders = new BoxCollider[] { leftPodCol, rightPodCol, foreBridgeCol, aftBridgeCol, wheelGuardCol };

            OccupyingComponent occ = rootObj.GetComponent<OccupyingComponent>();
            if (occ != null)
            {
                occ.FindRenderers();
            }

            if (IndustrialRaftPlugin.Log != null)
            {
                IndustrialRaftPlugin.Log.LogInfo(string.Format(
                    "[IndustrialRaft] Built ElectricEngine prefab (template={0}, dpsType={1}, meshParts={2})",
                    template != null ? template.name : "none",
                    block.dpsType,
                    parts.Count));
            }

            return block;
        }

        private static void CreateEngineDirectionArrow(Transform parent, Vector3 localPos, Material arrowMat)
        {
            GameObject arrowRoot = new GameObject("ForwardDirectionArrow");
            arrowRoot.transform.SetParent(parent, false);
            arrowRoot.transform.localPosition = localPos;
            arrowRoot.transform.localRotation = Quaternion.identity;

            // 箭杆（沿 +Z 指向引擎正前方）
            GameObject shaft = GameObject.CreatePrimitive(PrimitiveType.Cube);
            shaft.name = "ArrowShaft";
            shaft.transform.SetParent(arrowRoot.transform, false);
            shaft.transform.localPosition = new Vector3(0f, 0f, -0.06f);
            shaft.transform.localScale = new Vector3(0.11f, 0.025f, 0.36f);
            UnityEngine.Object.Destroy(shaft.GetComponent<Collider>());
            Renderer shaftRend = shaft.GetComponent<Renderer>();
            if (shaftRend != null && arrowMat != null) shaftRend.sharedMaterial = arrowMat;

            // 左侧斜翼（汇合于 +Z 尖端）
            GameObject leftWing = GameObject.CreatePrimitive(PrimitiveType.Cube);
            leftWing.name = "ArrowWingLeft";
            leftWing.transform.SetParent(arrowRoot.transform, false);
            leftWing.transform.localPosition = new Vector3(-0.11f, 0f, 0.13f);
            leftWing.transform.localRotation = Quaternion.Euler(0f, 45f, 0f);
            leftWing.transform.localScale = new Vector3(0.095f, 0.025f, 0.30f);
            UnityEngine.Object.Destroy(leftWing.GetComponent<Collider>());
            Renderer leftRend = leftWing.GetComponent<Renderer>();
            if (leftRend != null && arrowMat != null) leftRend.sharedMaterial = arrowMat;

            // 右侧斜翼（汇合于 +Z 尖端）
            GameObject rightWing = GameObject.CreatePrimitive(PrimitiveType.Cube);
            rightWing.name = "ArrowWingRight";
            rightWing.transform.SetParent(arrowRoot.transform, false);
            rightWing.transform.localPosition = new Vector3(0.11f, 0f, 0.13f);
            rightWing.transform.localRotation = Quaternion.Euler(0f, -45f, 0f);
            rightWing.transform.localScale = new Vector3(0.095f, 0.025f, 0.30f);
            UnityEngine.Object.Destroy(rightWing.GetComponent<Collider>());
            Renderer rightRend = rightWing.GetComponent<Renderer>();
            if (rightRend != null && arrowMat != null) rightRend.sharedMaterial = arrowMat;
        }

        public static GameObject CreateWrenchVisualModel(Transform parent, Vector3 localPos, Quaternion localRot, int layer)
        {
            GameObject visualRoot = new GameObject("IR_WrenchVisual");
            visualRoot.transform.SetParent(parent, false);
            visualRoot.transform.localPosition = localPos;
            visualRoot.transform.localRotation = localRot;
            visualRoot.transform.localScale = Vector3.one;

            Material handleMat = ProceduralAssetFactory.CreateSolidMaterial("IR_Wrench_Handle", new Color(0.88f, 0.40f, 0.12f, 1f), 0.15f, 0.45f, Color.black);
            Material steelMat = ProceduralAssetFactory.CreateSolidMaterial("IR_Wrench_Steel", new Color(0.76f, 0.82f, 0.88f, 1f), 0.80f, 0.65f, Color.black);

            // 握把
            CreateVisualPart("Handle", PrimitiveType.Cube, visualRoot.transform,
                new Vector3(0f, -0.08f, 0f), new Vector3(0.045f, 0.24f, 0.032f), Quaternion.identity, handleMat);

            // 金属颈部
            CreateVisualPart("Shaft", PrimitiveType.Cube, visualRoot.transform,
                new Vector3(0f, 0.12f, 0f), new Vector3(0.036f, 0.22f, 0.022f), Quaternion.identity, steelMat);

            // C 型钳头（底梁 + 左右钳爪）
            CreateVisualPart("JawBase", PrimitiveType.Cube, visualRoot.transform,
                new Vector3(0f, 0.24f, 0f), new Vector3(0.12f, 0.04f, 0.028f), Quaternion.identity, steelMat);
            CreateVisualPart("JawLeft", PrimitiveType.Cube, visualRoot.transform,
                new Vector3(-0.045f, 0.29f, 0f), new Vector3(0.032f, 0.09f, 0.028f), Quaternion.identity, steelMat);
            CreateVisualPart("JawRight", PrimitiveType.Cube, visualRoot.transform,
                new Vector3(0.045f, 0.29f, 0f), new Vector3(0.032f, 0.09f, 0.028f), Quaternion.identity, steelMat);

            ProceduralAssetFactory.SetLayerRecursively(visualRoot, layer);
            visualRoot.SetActive(false);
            return visualRoot;
        }

        public static GameObject CreateWrenchHandObject(Transform parent, int layer, bool includeFallbackVisual)
        {
            GameObject root = new GameObject("IR_Hand_IndustrialWrench");
            root.transform.SetParent(parent, false);
            root.transform.localPosition = Vector3.zero;
            root.transform.localRotation = Quaternion.identity;
            root.transform.localScale = Vector3.one;

            IndustrialWrenchBehaviour behaviour = root.AddComponent<IndustrialWrenchBehaviour>();

            if (includeFallbackVisual)
            {
                GameObject visualRoot = CreateWrenchVisualModel(
                    root.transform,
                    new Vector3(0.32f, -0.26f, 0.58f),
                    Quaternion.Euler(14f, -22f, 18f),
                    layer);
                visualRoot.SetActive(true);
                behaviour.visualRoot = visualRoot.transform;
            }

            ProceduralAssetFactory.SetLayerRecursively(root, layer);
            root.SetActive(false);
            return root;
        }

        public static GameObject CreateWireVisualModel(Transform parent, Vector3 localPos, Quaternion localRot, int layer)
        {
            GameObject visualRoot = new GameObject("IR_WireVisual");
            visualRoot.transform.SetParent(parent, false);
            visualRoot.transform.localPosition = localPos;
            visualRoot.transform.localRotation = localRot;
            visualRoot.transform.localScale = Vector3.one;

            Material blackMat = ProceduralAssetFactory.CreateSolidMaterial("IR_WireHand_Black", new Color(0.10f, 0.11f, 0.13f, 1f), 0.15f, 0.35f, Color.black);
            Material copperMat = ProceduralAssetFactory.CreateSolidMaterial("IR_WireHand_Copper", new Color(0.88f, 0.50f, 0.22f, 1f), 0.85f, 0.70f, Color.black);
            Material redMat = ProceduralAssetFactory.CreateSolidMaterial("IR_WireHand_Red", new Color(0.92f, 0.18f, 0.18f, 1f), 0.10f, 0.45f, Color.black);
            Material blueMat = ProceduralAssetFactory.CreateSolidMaterial("IR_WireHand_Blue", new Color(0.18f, 0.48f, 0.96f, 1f), 0.10f, 0.45f, Color.black);

            // 线圈主体
            CreateVisualPart("SpoolCore", PrimitiveType.Cylinder, visualRoot.transform,
                Vector3.zero, new Vector3(0.12f, 0.04f, 0.12f), Quaternion.Euler(90f, 0f, 0f), blackMat);
            CreateVisualPart("CopperRing", PrimitiveType.Cylinder, visualRoot.transform,
                Vector3.zero, new Vector3(0.08f, 0.045f, 0.08f), Quaternion.Euler(90f, 0f, 0f), copperMat);

            // 伸出的红/蓝线头
            CreateVisualPart("RedLead", PrimitiveType.Cube, visualRoot.transform,
                new Vector3(-0.03f, 0.09f, 0f), new Vector3(0.016f, 0.10f, 0.016f), Quaternion.Euler(0f, 0f, 18f), redMat);
            CreateVisualPart("BlueLead", PrimitiveType.Cube, visualRoot.transform,
                new Vector3(0.03f, 0.09f, 0f), new Vector3(0.016f, 0.10f, 0.016f), Quaternion.Euler(0f, 0f, -18f), blueMat);

            ProceduralAssetFactory.SetLayerRecursively(visualRoot, layer);
            visualRoot.SetActive(false);
            return visualRoot;
        }

        public static GameObject CreateWireHandObject(Transform parent, int layer, bool includeFallbackVisual)
        {
            GameObject root = new GameObject("IR_Hand_CopperWire");
            root.transform.SetParent(parent, false);
            root.transform.localPosition = Vector3.zero;
            root.transform.localRotation = Quaternion.identity;
            root.transform.localScale = Vector3.one;

            root.AddComponent<WireToolBehaviour>();

            if (includeFallbackVisual)
            {
                GameObject visualRoot = CreateWireVisualModel(
                    root.transform,
                    new Vector3(0.28f, -0.22f, 0.50f),
                    Quaternion.Euler(10f, -15f, 0f),
                    layer);
                visualRoot.SetActive(true);
            }

            ProceduralAssetFactory.SetLayerRecursively(root, layer);
            root.SetActive(false);
            return root;
        }
    }
}
