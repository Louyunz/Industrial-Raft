using System;
using System.Collections.Generic;
using IndustrialRaft.Compat;
using IndustrialRaft.Core;
using IndustrialRaft.Items;
using IndustrialRaft.Systems.Logistics;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Client.Decorators
{
    /// <summary>
    /// 客户端 Prefab 视觉装饰器（核心分发 + 图标加载 + 手持工具模型 + 通用粒子/基元辅助）：
    /// 承接所有 OBJ 网格解析、PBR/风化/AO 材质、灯光、粒子系统、仪表盘与交互子件装配；
    /// ServerOnly 模式下由 NullPrefabVisualDecorator 取代，本类及其全部 partial 均零调用。
    /// </summary>
    public sealed partial class ClientPrefabVisualDecorator : IPrefabVisualDecorator
    {
        private static Texture2D _cachedSteamTex;

        public Sprite LoadItemIcon(string uniqueName)
        {
            return ProceduralAssetFactory.LoadItemIcon(uniqueName);
        }

        public void DecoratePrefab(int itemIndex, GameObject prefabRoot, List<Item_Base> allItems)
        {
            if (prefabRoot == null)
            {
                return;
            }
            //狗屎
            switch (itemIndex)
            {
                case PluginInfo.ItemIndexPrototypeGenerator:
                    DecoratePrototypeGenerator(prefabRoot);
                    break;
                case PluginInfo.ItemIndexPowerCable:
                    DecorateDeckCable(prefabRoot);
                    break;
                case PluginInfo.ItemIndexBatteryBank:
                    DecorateBatteryBank(prefabRoot);
                    break;
                case PluginInfo.ItemIndexCapacitorBank:
                    DecorateCapacitorBank(prefabRoot);
                    break;
                case PluginInfo.ItemIndexIndustrialLamp:
                    DecorateIndustrialLamp(prefabRoot);
                    break;
                case PluginInfo.ItemIndexElectricEngine:
                    DecorateElectricEngine(prefabRoot);
                    break;
                case PluginInfo.ItemIndexToolChargingStation:
                    DecorateToolChargingStation(prefabRoot);
                    break;
                case PluginInfo.ItemIndexOreCrusher:
                    DecorateOreCrusher(prefabRoot, allItems);
                    break;
                case PluginInfo.ItemIndexElectricArcFurnace:
                    DecorateElectricArcFurnace(prefabRoot, allItems);
                    break;
                case PluginInfo.ItemIndexOreWasher:
                    DecorateOreWasher(prefabRoot, allItems);
                    break;
                case PluginInfo.ItemIndexChemicalElectrolyzer:
                    DecorateChemicalElectrolyzer(prefabRoot, allItems);
                    break;
                case PluginInfo.ItemIndexPhasedArrayRadar:
                    DecoratePhasedArrayRadar(prefabRoot);
                    break;
                case PluginInfo.ItemIndexCationCannon:
                    DecorateCationCannon(prefabRoot);
                    break;
                case PluginInfo.ItemIndexRadarTerminal:
                    DecorateRadarTerminal(prefabRoot);
                    break;
                case PluginInfo.ItemIndexConveyorSplitter:
                    DecorateConveyorSplitter(prefabRoot);
                    break;
                case PluginInfo.ItemIndexStorageHopper:
                    DecorateStorageHopper(prefabRoot);
                    break;
                case PluginInfo.ItemIndexSmallSprinkler:
                    DecorateSmallSprinkler(prefabRoot);
                    break;
                case PluginInfo.ItemIndexEjectionSeat:
                    DecorateEjectionSeat(prefabRoot, allItems);
                    break;
                case PluginInfo.ItemIndexGeneEditor:
                    DecorateGeneEditor(prefabRoot);
                    break;
                case PluginInfo.ItemIndexSupercomputer:
                    DecorateSupercomputer(prefabRoot);
                    break;
                case PluginInfo.ItemIndexIndustrialDesalinator:
                    DecorateIndustrialDesalinator(prefabRoot);
                    break;
                case PluginInfo.ItemIndexWaterTank:
                    DecorateWaterTank(prefabRoot);
                    break;
                case PluginInfo.ItemIndexWindTurbine:
                    DecorateWindTurbine(prefabRoot);
                    break;
                case PluginInfo.ItemIndexSolarPanel:
                    DecorateSolarPanel(prefabRoot);
                    break;
                case PluginInfo.ItemIndexBiofuelTurbine:
                    DecorateBiofuelTurbine(prefabRoot);
                    break;
                case PluginInfo.ItemIndexTrashCompactor:
                    DecorateTrashCompactor(prefabRoot);
                    break;
                case PluginInfo.ItemIndexDroneTradingStation:
                    DecorateDroneTradingStation(prefabRoot);
                    break;
                case PluginInfo.ItemIndexAutoAssembler:
                    DecorateAutoAssembler(prefabRoot);
                    break;
                case PluginInfo.ItemIndexNetExtractor:
                    DecorateNetExtractor(prefabRoot);
                    break;
                case PluginInfo.ItemIndexFarmBotStation:
                    DecorateFarmBotStation(prefabRoot);
                    break;
                case PluginInfo.ItemIndexFarmFenceBeacon:
                    DecorateFarmFenceBeacon(prefabRoot);
                    break;
                case PluginInfo.ItemIndexShallowMiningPlatform:
                    DecorateShallowMiningPlatform(prefabRoot);
                    break;
                case PluginInfo.ItemIndexDeepMiningPlatform:
                    DecorateDeepMiningPlatform(prefabRoot);
                    break;
                case PluginInfo.ItemIndexBiofuelFactory:
                    DecorateBiofuelFactory(prefabRoot);
                    break;
                case PluginInfo.ItemIndexSlopedRoofDoor:
                    DecorateSlopedRoofDoor(prefabRoot, allItems, false);
                    break;
                case PluginInfo.ItemIndexSlopedRoofDoorTall:
                    DecorateSlopedRoofDoor(prefabRoot, allItems, true);
                    break;
                case PluginInfo.ItemIndexDigitalStorageDrive:
                    DecorateDigitalStorageDrive(prefabRoot);
                    break;
                case PluginInfo.ItemIndexDigitalStorageBus:
                    DecorateDigitalStorageBus(prefabRoot);
                    break;
                case PluginInfo.ItemIndexDigitalStorageTerminal:
                    DecorateDigitalStorageTerminal(prefabRoot);
                    break;
                case PluginInfo.ItemIndexDigitalStorageWirelessAp:
                    DecorateDigitalStorageWirelessAp(prefabRoot);
                    break;
                case PluginInfo.ItemIndexDigitalDataCable:
                    DecorateDigitalDataCable(prefabRoot);
                    break;
            }

            PrefabVisualBatchOptimizer.OptimizeBuildingPrefab(prefabRoot);
        }

        public void AttachHeldToolVisual(UseItemController controller, Transform handBone)
        {
            if (controller == null || GameReflection.UseItemControllerConnections == null)
            {
                return;
            }

            Dictionary<string, ItemConnection> dict =
                GameReflection.UseItemControllerConnections.GetValue(controller) as Dictionary<string, ItemConnection>;
            if (dict == null)
            {
                return;
            }

            Transform logicParent = handBone != null ? handBone : controller.transform;
            int fallbackLayer = controller.gameObject.layer;
            ItemConnection hammerConn = null;
            ItemConnection metalDetectorConn = null;

            // 查找 Hammer（或 Axe）以及 MetalDetector 的连接，以复用角色手部骨骼上的工具挂点（objs）
            if (controller.allConnections != null)
            {
                for (int i = 0; i < controller.allConnections.Count; i++)
                {
                    ItemConnection existing = controller.allConnections[i];
                    if (existing != null && existing.obj != null)
                    {
                        if (handBone == null)
                        {
                            logicParent = existing.obj.transform.parent != null ? existing.obj.transform.parent : controller.transform;
                        }
                        fallbackLayer = existing.obj.layer;
                        if (existing.inventoryItem != null && existing.inventoryItem.UniqueName == "Hammer")
                        {
                            hammerConn = existing;
                        }
                        else if (hammerConn == null && existing.inventoryItem != null && existing.inventoryItem.UniqueName == "Axe")
                        {
                            hammerConn = existing;
                        }
                        if (existing.inventoryItem != null && existing.inventoryItem.UniqueName == "MetalDetector")
                        {
                            metalDetectorConn = existing;
                        }
                    }
                }
            }

            // 1. 注册工业扳手手持连接
            Item_Base wrench = CustomItemRegistry.WrenchItem;
            if (wrench != null && !dict.ContainsKey(wrench.UniqueName))
            {
                List<GameObject> attachedVisuals = new List<GameObject>();
                if (hammerConn != null && hammerConn.objs != null && hammerConn.objs.Count > 0)
                {
                    for (int i = 0; i < hammerConn.objs.Count; i++)
                    {
                        GameObject refVisual = hammerConn.objs[i];
                        if (refVisual != null && refVisual.transform.parent != null)
                        {
                            GameObject wrenchVisual = CreateWrenchVisualModel(
                                refVisual.transform.parent,
                                refVisual.transform.localPosition,
                                refVisual.transform.localRotation,
                                refVisual.layer);
                            attachedVisuals.Add(wrenchVisual);
                        }
                    }
                }

                bool needFallbackVisual = attachedVisuals.Count == 0;
                GameObject handObj = CreateWrenchHandObject(logicParent, fallbackLayer, needFallbackVisual);
                ItemConnection conn = new ItemConnection();
                conn.name = wrench.UniqueName;
                conn.inventoryItem = wrench;
                conn.obj = handObj;
                conn.objs = attachedVisuals;

                controller.allConnections.Add(conn);
                dict[wrench.UniqueName] = conn;

                ModLog.Info("[IndustrialRaft] Registered IndustrialWrench hand connection on UseItemController.");
            }

            // 2. 注册末端电缆连接头手持连接
            Item_Base connector = CustomItemRegistry.CableConnectorItem;
            if (connector != null && !dict.ContainsKey(connector.UniqueName))
            {
                List<GameObject> wireVisuals = new List<GameObject>();
                if (hammerConn != null && hammerConn.objs != null && hammerConn.objs.Count > 0)
                {
                    for (int i = 0; i < hammerConn.objs.Count; i++)
                    {
                        GameObject refVisual = hammerConn.objs[i];
                        if (refVisual != null && refVisual.transform.parent != null)
                        {
                            GameObject wireVisual = CreateWireVisualModel(
                                refVisual.transform.parent,
                                refVisual.transform.localPosition,
                                refVisual.transform.localRotation,
                                refVisual.layer);
                            wireVisuals.Add(wireVisual);
                        }
                    }
                }

                bool needFallbackWireVisual = wireVisuals.Count == 0;
                GameObject wireHandObj = CreateWireHandObject(logicParent, fallbackLayer, needFallbackWireVisual);
                ItemConnection wireConn = new ItemConnection();
                wireConn.name = connector.UniqueName;
                wireConn.inventoryItem = connector;
                wireConn.obj = wireHandObj;
                wireConn.objs = wireVisuals;

                controller.allConnections.Add(wireConn);
                dict[connector.UniqueName] = wireConn;

                ModLog.Info("[IndustrialRaft] Registered CableConnector hand connection on UseItemController.");
            }

            // 3. 注册连续自动化传送带手持铺设工具
            Item_Base conveyorTool = CustomItemRegistry.ConveyorBeltItem;
            if (conveyorTool != null && !dict.ContainsKey(conveyorTool.UniqueName))
            {
                List<GameObject> convVisuals = new List<GameObject>();
                if (hammerConn != null && hammerConn.objs != null && hammerConn.objs.Count > 0)
                {
                    for (int i = 0; i < hammerConn.objs.Count; i++)
                    {
                        GameObject refVisual = hammerConn.objs[i];
                        if (refVisual != null && refVisual.transform.parent != null)
                        {
                            GameObject convVisual = CreateConveyorToolVisualModel(
                                refVisual.transform.parent,
                                refVisual.transform.localPosition,
                                refVisual.transform.localRotation,
                                refVisual.layer);
                            convVisuals.Add(convVisual);
                        }
                    }
                }

                bool needFallbackConvVisual = convVisuals.Count == 0;
                GameObject convHandObj = CreateConveyorToolHandObject(logicParent, fallbackLayer, needFallbackConvVisual);
                ItemConnection convConn = new ItemConnection();
                convConn.name = conveyorTool.UniqueName;
                convConn.inventoryItem = conveyorTool;
                convConn.obj = convHandObj;
                convConn.objs = convVisuals;

                controller.allConnections.Add(convConn);
                dict[conveyorTool.UniqueName] = convConn;

                ModLog.Info("[IndustrialRaft] Registered ConveyorBelt hand tool connection on UseItemController.");
            }

            // 4. 注册工业万用表手持连接（优先复用原版 MetalDetector 手部挂点与 Index_32_MetalDetector 动画）
            Item_Base multimeter = CustomItemRegistry.MultimeterItem;
            if (multimeter != null && !dict.ContainsKey(multimeter.UniqueName))
            {
                List<GameObject> meterVisuals = new List<GameObject>();
                List<Transform> meterHolders = new List<Transform>();
                List<Renderer> lcdRenderers = new List<Renderer>();
                List<Renderer> ledRenderers = new List<Renderer>();
                List<Transform> dialTransforms = new List<Transform>();

                ItemConnection meterTemplateConn = metalDetectorConn != null ? metalDetectorConn : hammerConn;
                if (meterTemplateConn != null && meterTemplateConn.objs != null && meterTemplateConn.objs.Count > 0)
                {
                    for (int i = 0; i < meterTemplateConn.objs.Count; i++)
                    {
                        GameObject refVisual = meterTemplateConn.objs[i];
                        if (refVisual != null && refVisual.transform.parent != null)
                        {
                            Transform holderTr;
                            Renderer lcdRend;
                            Renderer ledRend;
                            Transform dialTr;
                            GameObject meterVisual = CreateMultimeterVisualModel(
                                refVisual.transform.parent,
                                refVisual.transform.localPosition,
                                refVisual.transform.localRotation,
                                refVisual.layer,
                                out holderTr,
                                out lcdRend,
                                out ledRend,
                                out dialTr);
                            meterVisuals.Add(meterVisual);
                            if (holderTr != null) meterHolders.Add(holderTr);
                            if (lcdRend != null) lcdRenderers.Add(lcdRend);
                            if (ledRend != null) ledRenderers.Add(ledRend);
                            if (dialTr != null) dialTransforms.Add(dialTr);
                        }
                    }
                }

                if (meterVisuals.Count == 0 && meterTemplateConn != null && meterTemplateConn.obj != null && meterTemplateConn.obj.transform.parent != null)
                {
                    Transform holderTr;
                    Renderer lcdRend;
                    Renderer ledRend;
                    Transform dialTr;
                    GameObject meterVisual = CreateMultimeterVisualModel(
                        meterTemplateConn.obj.transform.parent,
                        meterTemplateConn.obj.transform.localPosition,
                        meterTemplateConn.obj.transform.localRotation,
                        meterTemplateConn.obj.layer,
                        out holderTr,
                        out lcdRend,
                        out ledRend,
                        out dialTr);
                    meterVisuals.Add(meterVisual);
                    if (holderTr != null) meterHolders.Add(holderTr);
                    if (lcdRend != null) lcdRenderers.Add(lcdRend);
                    if (ledRend != null) ledRenderers.Add(ledRend);
                    if (dialTr != null) dialTransforms.Add(dialTr);
                }

                bool needFallbackMeterVisual = meterVisuals.Count == 0;
                GameObject meterHandObj = CreateMultimeterHandObject(
                    logicParent,
                    fallbackLayer,
                    needFallbackMeterVisual,
                    meterVisuals,
                    meterHolders,
                    lcdRenderers,
                    ledRenderers,
                    dialTransforms);
                ItemConnection meterConn = new ItemConnection();
                meterConn.name = multimeter.UniqueName;
                meterConn.inventoryItem = multimeter;
                meterConn.obj = meterHandObj;
                meterConn.objs = meterVisuals;

                controller.allConnections.Add(meterConn);
                dict[multimeter.UniqueName] = meterConn;

                ModLog.Info("[IndustrialRaft] Registered Multimeter hand connection on UseItemController (template=" + (metalDetectorConn != null ? "MetalDetector" : "Hammer") + ", visuals=" + meterVisuals.Count + ").");
            }

            // 5. 注册无线存储终端手持连接（复用 MetalDetector 手部挂点）
            Item_Base wirelessTerminal = CustomItemRegistry.WirelessStorageTerminalItem;
            if (wirelessTerminal != null && !dict.ContainsKey(wirelessTerminal.UniqueName))
            {
                List<GameObject> termVisuals = new List<GameObject>();
                List<Renderer> termScreenRends = new List<Renderer>();
                List<Renderer> termLedRends = new List<Renderer>();

                ItemConnection termTemplateConn = metalDetectorConn != null ? metalDetectorConn : hammerConn;
                if (termTemplateConn != null && termTemplateConn.objs != null && termTemplateConn.objs.Count > 0)
                {
                    for (int i = 0; i < termTemplateConn.objs.Count; i++)
                    {
                        GameObject refVisual = termTemplateConn.objs[i];
                        if (refVisual != null && refVisual.transform.parent != null)
                        {
                            Renderer scrRend;
                            Renderer ledRend;
                            GameObject termVisual = CreateWirelessTerminalVisualModel(
                                refVisual.transform.parent,
                                refVisual.transform.localPosition,
                                refVisual.transform.localRotation,
                                refVisual.layer,
                                out scrRend,
                                out ledRend);
                            termVisuals.Add(termVisual);
                            if (scrRend != null) termScreenRends.Add(scrRend);
                            if (ledRend != null) termLedRends.Add(ledRend);
                        }
                    }
                }

                if (termVisuals.Count == 0 && termTemplateConn != null && termTemplateConn.obj != null && termTemplateConn.obj.transform.parent != null)
                {
                    Renderer scrRend;
                    Renderer ledRend;
                    GameObject termVisual = CreateWirelessTerminalVisualModel(
                        termTemplateConn.obj.transform.parent,
                        termTemplateConn.obj.transform.localPosition,
                        termTemplateConn.obj.transform.localRotation,
                        termTemplateConn.obj.layer,
                        out scrRend,
                        out ledRend);
                    termVisuals.Add(termVisual);
                    if (scrRend != null) termScreenRends.Add(scrRend);
                    if (ledRend != null) termLedRends.Add(ledRend);
                }

                bool needFallbackTermVisual = termVisuals.Count == 0;
                GameObject termHandObj = CreateWirelessTerminalHandObject(
                    logicParent,
                    fallbackLayer,
                    needFallbackTermVisual,
                    termScreenRends,
                    termLedRends);
                ItemConnection termConn = new ItemConnection();
                termConn.name = wirelessTerminal.UniqueName;
                termConn.inventoryItem = wirelessTerminal;
                termConn.obj = termHandObj;
                termConn.objs = termVisuals;

                controller.allConnections.Add(termConn);
                dict[wirelessTerminal.UniqueName] = termConn;

                ModLog.Info("[IndustrialRaft] Registered WirelessStorageTerminal hand connection on UseItemController (template=" + (metalDetectorConn != null ? "MetalDetector" : "Hammer") + ", visuals=" + termVisuals.Count + ").");
            }

            // 5.5. 注册 ME 光纤连线器（必须紧跟无线终端之后、ElectricToolSystem 之前，与 NullServices 顺序严格一致）
            Item_Base fiberTool = CustomItemRegistry.DigitalFiberConnectorItem;
            if (fiberTool != null && !dict.ContainsKey(fiberTool.UniqueName))
            {
                List<GameObject> fiberVisuals = new List<GameObject>();
                ItemConnection fiberTemplate = metalDetectorConn != null ? metalDetectorConn : hammerConn;
                if (fiberTemplate != null && fiberTemplate.objs != null && fiberTemplate.objs.Count > 0)
                {
                    for (int i = 0; i < fiberTemplate.objs.Count; i++)
                    {
                        GameObject src = fiberTemplate.objs[i];
                        if (src != null && src.transform.parent != null)
                        {
                            GameObject fv = CreateDigitalFiberToolVisualModel(
                                src.transform.parent,
                                src.transform.localPosition,
                                src.transform.localRotation,
                                src.layer);
                            fiberVisuals.Add(fv);
                        }
                    }
                }
                if (fiberVisuals.Count == 0 && fiberTemplate != null && fiberTemplate.obj != null && fiberTemplate.obj.transform.parent != null)
                {
                    GameObject fv = CreateDigitalFiberToolVisualModel(
                        fiberTemplate.obj.transform.parent,
                        fiberTemplate.obj.transform.localPosition,
                        fiberTemplate.obj.transform.localRotation,
                        fiberTemplate.obj.layer);
                    fiberVisuals.Add(fv);
                }

                GameObject fiberHandObj = CreateDigitalFiberToolHandObject(logicParent, fallbackLayer, fiberVisuals.Count == 0);
                ItemConnection fiberConn = new ItemConnection();
                fiberConn.name = fiberTool.UniqueName;
                fiberConn.inventoryItem = fiberTool;
                fiberConn.obj = fiberHandObj;
                fiberConn.objs = fiberVisuals;

                controller.allConnections.Add(fiberConn);
                dict[fiberTool.UniqueName] = fiberConn;
                ModLog.Info("[IndustrialRaft] Registered DigitalFiberConnector hand connection on UseItemController (visuals=" + fiberVisuals.Count + ").");
            }

            // 6. 注册电动工具套装（电动刀、电动弓、电动斧、电动铲）
            ElectricToolSystem.RegisterElectricToolsOnController(controller, dict);
        }

        // =========================================================================
        // 手持工具 3D 模型与逻辑挂点构建（仅客户端调用）
        // =========================================================================

        internal static GameObject CreateWrenchVisualModel(Transform parent, Vector3 localPos, Quaternion localRot, int layer)
        {
            GameObject visualRoot = new GameObject("IR_WrenchVisual");
            visualRoot.transform.SetParent(parent, false);
            visualRoot.transform.localPosition = localPos;
            visualRoot.transform.localRotation = localRot;
            visualRoot.transform.localScale = Vector3.one;

            Material handleMat = ProceduralAssetFactory.CreateSolidMaterial("IR_Wrench_Handle", new Color(0.88f, 0.40f, 0.12f, 1f), 0.15f, 0.45f, Color.black);
            Material steelMat = ProceduralAssetFactory.CreateSolidMaterial("IR_Wrench_Steel", new Color(0.76f, 0.82f, 0.88f, 1f), 0.80f, 0.65f, Color.black);

            CreateVisualPart("Handle", PrimitiveType.Cube, visualRoot.transform,
                new Vector3(0f, -0.08f, 0f), new Vector3(0.045f, 0.24f, 0.032f), Quaternion.identity, handleMat);
            CreateVisualPart("Shaft", PrimitiveType.Cube, visualRoot.transform,
                new Vector3(0f, 0.12f, 0f), new Vector3(0.036f, 0.22f, 0.022f), Quaternion.identity, steelMat);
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

        internal static GameObject CreateWrenchHandObject(Transform parent, int layer, bool includeFallbackVisual)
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

        internal static GameObject CreateMultimeterVisualModel(
            Transform parent,
            Vector3 localPos,
            Quaternion localRot,
            int layer,
            out Transform holderTransform,
            out Renderer lcdRenderer,
            out Renderer ledRenderer,
            out Transform dialTransform)
        {
            GameObject visualRoot = new GameObject("IR_MultimeterVisual");
            visualRoot.transform.SetParent(parent, false);
            visualRoot.transform.localPosition = localPos;
            visualRoot.transform.localRotation = localRot;
            visualRoot.transform.localScale = Vector3.one;

            GameObject holder = new GameObject("MultimeterHandModel");
            holder.transform.SetParent(visualRoot.transform, false);
            holder.transform.localPosition = new Vector3(0f, 0.05f, 0.02f);
            holder.transform.localRotation = Quaternion.Euler(12f, 172f, -4f);
            holder.transform.localScale = Vector3.one * 1.12f;
            holderTransform = holder.transform;

            MultimeterBehaviour.BuildMultimeterBody(
                holder.transform,
                layer,
                false,
                out lcdRenderer,
                out ledRenderer,
                out dialTransform);

            ProceduralAssetFactory.SetLayerRecursively(visualRoot, layer);
            visualRoot.SetActive(false);
            return visualRoot;
        }

        internal static GameObject CreateMultimeterHandObject(
            Transform parent,
            int layer,
            bool includeFallbackVisual,
            List<GameObject> handVisuals,
            List<Transform> handModelHolders,
            List<Renderer> lcdRenderers,
            List<Renderer> ledRenderers,
            List<Transform> dialTransforms)
        {
            GameObject root = new GameObject("IR_Hand_Multimeter");
            root.transform.SetParent(parent, false);
            root.transform.localPosition = Vector3.zero;
            root.transform.localRotation = Quaternion.identity;
            root.transform.localScale = Vector3.one;

            MultimeterBehaviour behaviour = root.AddComponent<MultimeterBehaviour>();

            if (handVisuals != null)
            {
                behaviour.handVisuals.AddRange(handVisuals);
            }
            if (handModelHolders != null)
            {
                behaviour.handModelHolders.AddRange(handModelHolders);
            }
            if (lcdRenderers != null)
            {
                behaviour.handLcdRenderers.AddRange(lcdRenderers);
            }
            if (ledRenderers != null)
            {
                behaviour.handLedRenderers.AddRange(ledRenderers);
            }
            if (dialTransforms != null)
            {
                behaviour.handDialTransforms.AddRange(dialTransforms);
            }

            if (includeFallbackVisual)
            {
                Transform holderTr;
                Renderer lcdRend;
                Renderer ledRend;
                Transform dialTr;
                GameObject fallbackVisual = CreateMultimeterVisualModel(
                    root.transform,
                    new Vector3(0.28f, -0.22f, 0.48f),
                    Quaternion.Euler(12f, -14f, 8f),
                    layer,
                    out holderTr,
                    out lcdRend,
                    out ledRend,
                    out dialTr);
                fallbackVisual.SetActive(true);
                behaviour.handVisuals.Add(fallbackVisual);
                if (holderTr != null) behaviour.handModelHolders.Add(holderTr);
                if (lcdRend != null) behaviour.handLcdRenderers.Add(lcdRend);
                if (ledRend != null) behaviour.handLedRenderers.Add(ledRend);
                if (dialTr != null) behaviour.handDialTransforms.Add(dialTr);
            }

            ProceduralAssetFactory.SetLayerRecursively(root, layer);
            root.SetActive(false);
            return root;
        }

        internal static GameObject CreateWireVisualModel(Transform parent, Vector3 localPos, Quaternion localRot, int layer)
        {
            GameObject visualRoot = new GameObject("IR_WireVisual");
            visualRoot.transform.SetParent(parent, false);
            visualRoot.transform.localPosition = localPos;
            visualRoot.transform.localRotation = localRot;
            visualRoot.transform.localScale = Vector3.one;

            GameObject modelHolder = new GameObject("ConnectorHandModel");
            modelHolder.transform.SetParent(visualRoot.transform, false);
            modelHolder.transform.localPosition = new Vector3(0f, 0.04f, 0.02f);
            modelHolder.transform.localRotation = Quaternion.Euler(22f, 160f, -12f);
            modelHolder.transform.localScale = Vector3.one * 0.92f;

            EnsureCableConnectorMaterials();
            ObjMeshLoader.InstantiateParts(
                "IndustrialRaft.Assets.cable_connector.obj",
                modelHolder.transform,
                _cableConnectorMaterials,
                _cableConnectorFallbackMat,
                true);

            ProceduralAssetFactory.SetLayerRecursively(visualRoot, layer);
            visualRoot.SetActive(false);
            return visualRoot;
        }

        internal static GameObject CreateWireHandObject(Transform parent, int layer, bool includeFallbackVisual)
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

        internal static GameObject CreateConveyorToolHandObject(Transform parent, int layer, bool includeFallbackVisual)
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

        internal static GameObject CreateConveyorToolVisualModel(Transform parent, Vector3 localPos, Quaternion localRot, int layer)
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

            ProceduralAssetFactory.SetLayerRecursively(root, layer);
            root.SetActive(false);
            return root;
        }

        // =========================================================================
        // 共享客户端视觉与粒子辅助工具
        // =========================================================================

        private static Transform EnsureVisualRoot(GameObject prefabRoot)
        {
            Transform vr = prefabRoot.transform.Find("VisualRoot");
            if (vr == null)
            {
                GameObject go = new GameObject("VisualRoot");
                go.transform.SetParent(prefabRoot.transform, false);
                vr = go.transform;
            }
            return vr;
        }

        private static GameObject CreateVisualPart(
            string name,
            PrimitiveType primitiveType,
            Transform parent,
            Vector3 localPos,
            Vector3 localScale,
            Quaternion localRot,
            Material material)
        {
            GameObject part = GameObject.CreatePrimitive(primitiveType);
            part.name = name;
            part.transform.SetParent(parent, false);
            part.transform.localPosition = localPos;
            part.transform.localRotation = localRot;
            part.transform.localScale = localScale;

            Collider col = part.GetComponent<Collider>();
            if (col != null)
            {
                UnityEngine.Object.DestroyImmediate(col);
            }

            Renderer rend = part.GetComponent<Renderer>();
            if (rend != null && material != null)
            {
                rend.sharedMaterial = material;
            }
            return part;
        }

        private static Material CreateAlphaBlendedParticleMaterial(string matName, Texture2D tex, Color tint)
        {
            Shader sh = Shader.Find("Sprites/Default")
                ?? Shader.Find("Legacy Shaders/Particles/Alpha Blended")
                ?? Shader.Find("UI/Default");
            Material mat = new Material(sh);
            mat.name = matName;
            mat.mainTexture = tex;
            mat.color = tint;
            mat.renderQueue = 3000;
            return mat;
        }

        private static Texture2D CreateSoftSteamTexture()
        {
            if (_cachedSteamTex != null)
            {
                return _cachedSteamTex;
            }
            const int size = 128;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            float half = (size - 1) * 0.5f;

            float[] cx = { 0.00f,  0.22f, -0.24f,  0.14f, -0.16f,  0.02f };
            float[] cy = { 0.00f,  0.14f,  0.10f, -0.20f, -0.16f,  0.26f };
            float[] cr = { 0.62f,  0.42f,  0.44f,  0.40f,  0.38f,  0.36f };
            float[] cw = { 0.85f,  0.55f,  0.52f,  0.48f,  0.46f,  0.44f };

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - half) / half;
                    float ny = (y - half) / half;
                    float rOuter = Mathf.Sqrt(nx * nx + ny * ny);
                    if (rOuter >= 0.94f)
                    {
                        tex.SetPixel(x, y, new Color(1f, 1f, 1f, 0f));
                        continue;
                    }

                    float puff = 0f;
                    for (int k = 0; k < cx.Length; k++)
                    {
                        float dx = nx - cx[k];
                        float dy = ny - cy[k];
                        float d = Mathf.Sqrt(dx * dx + dy * dy) / cr[k];
                        if (d < 1f)
                        {
                            float s = 1f - d;
                            puff += cw[k] * (s * s * (3f - 2f * s));
                        }
                    }

                    float edgeFade = Mathf.Clamp01((0.94f - rOuter) / 0.24f);
                    edgeFade = edgeFade * edgeFade * (3f - 2f * edgeFade);
                    float a = Mathf.Clamp01(puff * 0.72f) * edgeFade;
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }
            tex.Apply();
            _cachedSteamTex = tex;
            return tex;
        }

        private static ParticleSystem CreateVanillaStyleChimneySmoke(Transform parent, Vector3 localPos, List<Item_Base> allItems)
        {
            ParticleSystem templateSmoke = null;
            if (allItems != null)
            {
                string[] preferredNames = new string[]
                {
                    "Placeable_Smelter",
                    "Placeable_Electric_Smelter",
                    "Placeable_CookingPot",
                    "Placeable_CookingStand_Smelter",
                    "Placeable_MotorWheel"
                };

                for (int p = 0; p < preferredNames.Length && templateSmoke == null; p++)
                {
                    for (int i = 0; i < allItems.Count; i++)
                    {
                        Item_Base it = allItems[i];
                        if (it == null || it.settings_buildable == null) continue;
                        if (!string.Equals(it.UniqueName, preferredNames[p], StringComparison.OrdinalIgnoreCase)) continue;
                        Block bp = it.settings_buildable.GetBlockPrefab(0);
                        if (bp == null) continue;
                        ParticleSystem[] systems = bp.GetComponentsInChildren<ParticleSystem>(true);
                        for (int s = 0; s < systems.Length; s++)
                        {
                            ParticleSystem ps = systems[s];
                            if (ps == null) continue;
                            string n = ps.name != null ? ps.name.ToLowerInvariant() : string.Empty;
                            if (n.Contains("smoke"))
                            {
                                templateSmoke = ps;
                                break;
                            }
                        }
                        if (templateSmoke == null && systems.Length > 0)
                        {
                            templateSmoke = systems[0];
                        }
                        if (templateSmoke != null) break;
                    }
                }
            }

            if (templateSmoke != null)
            {
                GameObject cloneObj = UnityEngine.Object.Instantiate(templateSmoke.gameObject, parent, false);
                cloneObj.name = "FurnaceChimneySmoke_VanillaClone";
                cloneObj.SetActive(true);
                cloneObj.transform.localPosition = localPos;
                cloneObj.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
                cloneObj.transform.localScale = Vector3.one * 1.15f;

                ParticleSystem[] allPs = cloneObj.GetComponentsInChildren<ParticleSystem>(true);
                for (int i = 0; i < allPs.Length; i++)
                {
                    allPs[i].gameObject.SetActive(true);
                    var main = allPs[i].main;
                    main.playOnAwake = false;
                    main.loop = true;
                    main.simulationSpace = ParticleSystemSimulationSpace.World;
                    var emis = allPs[i].emission;
                    emis.enabled = true;
                    if (emis.rateOverTimeMultiplier < 1f)
                    {
                        emis.rateOverTimeMultiplier = 7.5f;
                    }
                    ParticleSystemRenderer r = allPs[i].GetComponent<ParticleSystemRenderer>();
                    if (r != null) r.enabled = true;
                    allPs[i].Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                }

                ParticleSystem rootPs = cloneObj.GetComponent<ParticleSystem>();
                if (rootPs != null)
                {
                    ModLog.Info("[IndustrialRaft] Cloned vanilla smoke ParticleSystem from: " + templateSmoke.name);
                    return rootPs;
                }
            }

            GameObject smokeObj = new GameObject("FurnaceChimneySmoke_Fallback");
            smokeObj.transform.SetParent(parent, false);
            smokeObj.transform.localPosition = localPos;
            smokeObj.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);

            ParticleSystem psFallback = smokeObj.AddComponent<ParticleSystem>();
            var fbMain = psFallback.main;
            fbMain.playOnAwake = false;
            fbMain.loop = true;
            fbMain.simulationSpace = ParticleSystemSimulationSpace.World;
            fbMain.startLifetime = new ParticleSystem.MinMaxCurve(2.2f, 3.2f);
            fbMain.startSpeed = new ParticleSystem.MinMaxCurve(0.65f, 1.15f);
            fbMain.startSize = new ParticleSystem.MinMaxCurve(0.28f, 0.44f);
            fbMain.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            fbMain.startColor = new ParticleSystem.MinMaxGradient(
                new Color(0.76f, 0.78f, 0.80f, 0.52f),
                new Color(0.58f, 0.60f, 0.63f, 0.42f));
            fbMain.maxParticles = 48;

            var fbEmis = psFallback.emission;
            fbEmis.rateOverTime = 7.5f;

            var fbShape = psFallback.shape;
            fbShape.shapeType = ParticleSystemShapeType.Cone;
            fbShape.radius = 0.09f;
            fbShape.angle = 12f;

            var fbSize = psFallback.sizeOverLifetime;
            fbSize.enabled = true;
            AnimationCurve sizeCurve = new AnimationCurve();
            sizeCurve.AddKey(0f, 0.55f);
            sizeCurve.AddKey(0.45f, 1.35f);
            sizeCurve.AddKey(1f, 2.35f);
            fbSize.size = new ParticleSystem.MinMaxCurve(1f, sizeCurve);

            var fbCol = psFallback.colorOverLifetime;
            fbCol.enabled = true;
            Gradient grad = new Gradient();
            grad.SetKeys(
                new GradientColorKey[] {
                    new GradientColorKey(new Color(0.75f, 0.77f, 0.80f), 0f),
                    new GradientColorKey(new Color(0.86f, 0.88f, 0.90f), 1f)
                },
                new GradientAlphaKey[] {
                    new GradientAlphaKey(0f, 0f),
                    new GradientAlphaKey(0.55f, 0.16f),
                    new GradientAlphaKey(0.32f, 0.72f),
                    new GradientAlphaKey(0f, 1f)
                });
            fbCol.color = new ParticleSystem.MinMaxGradient(grad);

            ParticleSystemRenderer psr = smokeObj.GetComponent<ParticleSystemRenderer>();
            if (psr != null)
            {
                psr.sharedMaterial = CreateAlphaBlendedParticleMaterial("IR_SmokeFallbackMat", CreateSoftSteamTexture(), Color.white);
            }

            psFallback.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            return psFallback;
        }

        private static ParticleSystem CreateVanillaStyleWaterSpray(Transform parent, Vector3 localPos, List<Item_Base> allItems)
        {
            ParticleSystem templateWater = null;
            string sourceLabel = "none";

            if (allItems != null)
            {
                for (int i = 0; i < allItems.Count && templateWater == null; i++)
                {
                    Item_Base it = allItems[i];
                    if (it == null || it.settings_buildable == null) continue;
                    Block bp = it.settings_buildable.GetBlockPrefab(0);
                    if (bp == null) continue;

                    Sprinkler spr = bp.GetComponentInChildren<Sprinkler>(true);
                    if (spr != null)
                    {
                        ParticleSystem[] psArr = bp.GetComponentsInChildren<ParticleSystem>(true);
                        if (psArr != null && psArr.Length > 0)
                        {
                            templateWater = psArr[0];
                            sourceLabel = it.UniqueName + "/" + templateWater.name;
                            break;
                        }
                    }
                }

                for (int i = 0; i < allItems.Count && templateWater == null; i++)
                {
                    Item_Base it = allItems[i];
                    if (it == null || it.settings_buildable == null) continue;
                    Block bp = it.settings_buildable.GetBlockPrefab(0);
                    if (bp == null) continue;

                    MotorWheel mw = bp.GetComponentInChildren<MotorWheel>(true);
                    if (mw != null)
                    {
                        ParticleSystem[] psArr = bp.GetComponentsInChildren<ParticleSystem>(true);
                        for (int s = 0; s < psArr.Length; s++)
                        {
                            if (psArr[s] == null) continue;
                            string n = psArr[s].name != null ? psArr[s].name.ToLowerInvariant() : string.Empty;
                            if (n.Contains("water") || n.Contains("splash") || n.Contains("foam"))
                            {
                                templateWater = psArr[s];
                                sourceLabel = it.UniqueName + "/" + templateWater.name;
                                break;
                            }
                        }
                    }
                }
            }

            if (templateWater != null)
            {
                GameObject cloneObj = UnityEngine.Object.Instantiate(templateWater.gameObject, parent, false);
                cloneObj.name = "WasherWaterSpray_VanillaClone";
                cloneObj.SetActive(true);
                cloneObj.transform.localPosition = localPos;
                cloneObj.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                cloneObj.transform.localScale = Vector3.one;

                ParticleSystem[] allPs = cloneObj.GetComponentsInChildren<ParticleSystem>(true);
                for (int i = 0; i < allPs.Length; i++)
                {
                    allPs[i].gameObject.SetActive(true);
                    var main = allPs[i].main;
                    main.playOnAwake = false;
                    main.loop = true;
                    main.simulationSpace = ParticleSystemSimulationSpace.World;
                    main.startLifetime = new ParticleSystem.MinMaxCurve(0.42f, 0.72f);
                    main.startSpeed = new ParticleSystem.MinMaxCurve(1.4f, 2.4f);
                    main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.16f);
                    main.gravityModifier = 0.65f;
                    main.maxParticles = 96;

                    var emis = allPs[i].emission;
                    emis.enabled = true;
                    emis.rateOverTime = 30f;

                    var shape = allPs[i].shape;
                    shape.enabled = true;
                    shape.shapeType = ParticleSystemShapeType.Box;
                    shape.scale = new Vector3(1.22f, 0.08f, 0.06f);

                    ParticleSystemRenderer r = allPs[i].GetComponent<ParticleSystemRenderer>();
                    if (r != null) r.enabled = true;
                    allPs[i].Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                }

                ParticleSystem rootPs = cloneObj.GetComponent<ParticleSystem>();
                if (rootPs != null)
                {
                    ModLog.Info("[IndustrialRaft] Cloned vanilla water spray ParticleSystem from: " + sourceLabel);
                    return rootPs;
                }
            }

            GameObject sprayObj = new GameObject("WasherWaterSpray_Fallback");
            sprayObj.transform.SetParent(parent, false);
            sprayObj.transform.localPosition = localPos;
            sprayObj.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            sprayObj.SetActive(true);

            ParticleSystem psFb = sprayObj.AddComponent<ParticleSystem>();
            var fbMain = psFb.main;
            fbMain.playOnAwake = false;
            fbMain.loop = true;
            fbMain.simulationSpace = ParticleSystemSimulationSpace.World;
            fbMain.startLifetime = new ParticleSystem.MinMaxCurve(0.42f, 0.72f);
            fbMain.startSpeed = new ParticleSystem.MinMaxCurve(1.4f, 2.4f);
            fbMain.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.16f);
            fbMain.gravityModifier = 0.65f;
            fbMain.startColor = new ParticleSystem.MinMaxGradient(
                new Color(0.76f, 0.94f, 1.00f, 0.75f),
                new Color(0.55f, 0.86f, 0.96f, 0.55f));
            fbMain.maxParticles = 96;

            var fbEmis = psFb.emission;
            fbEmis.enabled = true;
            fbEmis.rateOverTime = 30f;

            var fbShape = psFb.shape;
            fbShape.enabled = true;
            fbShape.shapeType = ParticleSystemShapeType.Box;
            fbShape.scale = new Vector3(1.22f, 0.08f, 0.06f);

            ParticleSystemRenderer psr = sprayObj.GetComponent<ParticleSystemRenderer>();
            if (psr != null)
            {
                Texture2D dropTex = new Texture2D(32, 32, TextureFormat.RGBA32, false);
                for (int y = 0; y < 32; y++)
                {
                    for (int x = 0; x < 32; x++)
                    {
                        float nx = (x - 15.5f) / 15.5f;
                        float ny = (y - 15.5f) / 15.5f;
                        float d = Mathf.Clamp01(1f - Mathf.Sqrt(nx * nx + ny * ny));
                        dropTex.SetPixel(x, y, new Color(1f, 1f, 1f, d * d));
                    }
                }
                dropTex.Apply();

                psr.sharedMaterial = CreateAlphaBlendedParticleMaterial("IR_WaterDropFallbackMat", dropTex, Color.white);
            }

            psFb.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            return psFb;
        }
    }
}
