using System;
using System.Collections.Generic;
using IndustrialRaft.Compat;
using IndustrialRaft.Core;
using IndustrialRaft.Machines;
using IndustrialRaft.Systems;
using IndustrialRaft.Systems.Logistics;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Items
{
    public static partial class CustomItemRegistry
    {
        private static Item_Base BuildOreCrusherItem(List<Item_Base> allItems)
        {
            Item_Base item = ScriptableObject.CreateInstance<Item_Base>();
            item.name = PluginInfo.ItemNameOreCrusher;
            item.Initialize(PluginInfo.ItemIndexOreCrusher, PluginInfo.ItemNameOreCrusher, 1);

            InitDefaultEmptySettings(item);

            Sprite icon = ProceduralAssetFactory.LoadItemIcon(PluginInfo.ItemNameOreCrusher);
            item.settings_Inventory = new ItemInstance_Inventory(icon, "IR/Item/OreCrusher", ResolveConfiguredStackSize(PluginInfo.ItemNameOreCrusher));
            item.settings_Inventory.DisplayName = "工业粉碎机";
            item.settings_Inventory.Description = "3×2 重型颚式工业矿石粉碎机（工作负载 80W，空闲 0W 待机）。可将金属/铜/钛原矿粉碎为双倍矿粉（25% 伴生沙子），也可将石头粉碎为沙子或从废料回收金属矿粉。对准右侧进料槽或破碎主机按 E 投料（Shift+E 批量），对准左侧出料滚筒台按 E 领取产物。";

            Item_Base templateItem;
            Block template = FindCleanPlaceableTemplate(allItems, out templateItem);
            if (templateItem != null)
            {
                RegisterPlacementTemplate(item.UniqueIndex, templateItem);
            }
            Block customPrefab = CreateOreCrusherPrefab(template, item, allItems);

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

            item.settings_recipe = BuildConfiguredRecipe(allItems, PluginInfo.ItemNameOreCrusher);

            return item;
        }

        private static Block CreateOreCrusherPrefab(Block template, Item_Base item, List<Item_Base> allItems)
        {
            GameObject rootObj;
            Block block;

            if (template != null)
            {
                rootObj = UnityEngine.Object.Instantiate(template.gameObject, _prefabVault.transform);
                rootObj.name = "IR_Prefab_OreCrusher";
                block = rootObj.GetComponent<Block>();
                StripTemplateVisuals(rootObj);
            }
            else
            {
                rootObj = new GameObject("IR_Prefab_OreCrusher");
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
            visualRoot.transform.localPosition = Vector3.zero;
            visualRoot.transform.localRotation = Quaternion.identity;

            // 混合双 UV 架构（UV0 = 512+ px/m 分材质真实 PBR 平铺 + UV1 = Cycles 烘焙接触 AO 与底部污垢叠加）：
            // - 亮金属/黄铜/烤漆/铸铁/木头/警示条各自拥有匹配的金属度、粗糙度与法线（金属像金属、木头像木头，贴脸绝对锐利）
            // - 同时全部叠加整机 Cycles 烘焙接触 AO，保留丰富的缝隙阴影与体积立体感
            Texture2D crusherAoOverlay = ProceduralAssetFactory.LoadBakedAoDetailTexture(
                "IndustrialRaft.Assets.ore_crusher_ao.png",
                "IR_Crusher_ContactAO_Overlay",
                0.76f);

            Dictionary<string, Material> matMap = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);
            // 铸铁底座：重型铸铁（适度铸铁肌理 + 明显金属感）
            Material matIron = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Crusher_CastIron", new Color(0.22f, 0.24f, 0.27f, 1f), 0.72f, 0.48f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.48f, 113, 1.05f),
                crusherAoOverlay);
            // 结构钢板：干净工业钢（清晰金属光泽，克制凹凸避免砂纸感）
            Material matSteel = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Crusher_Steel", new Color(0.46f, 0.49f, 0.53f, 1f), 0.80f, 0.60f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.34f, 223, 1.15f),
                crusherAoOverlay);
            // 蓝绿工业烤漆机壳：平滑半光工业漆（低金属度 + 干净漆面）
            Material matHull = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Crusher_Hull", new Color(0.25f, 0.37f, 0.40f, 1f), 0.16f, 0.52f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.32f, 331, 1.15f),
                crusherAoOverlay);
            // 机加工锰钢颚板：高亮金属光泽，极轻拉丝法线
            Material matManganese = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Crusher_Manganese", new Color(0.68f, 0.71f, 0.76f, 1f), 0.90f, 0.72f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.14f, 439, 1.40f),
                crusherAoOverlay);
            // 红色飞轮漆面：平滑工业红漆 + 轻度做旧
            Material matFlywheel = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Crusher_Flywheel", new Color(0.58f, 0.18f, 0.14f, 1f), 0.14f, 0.54f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.30f, 541, 1.20f),
                crusherAoOverlay);
            // 漂流木走道：纯木板纹理与木纹凹凸（0 金属度，哑光木质）
            Material matWood = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Crusher_Wood", new Color(0.48f, 0.32f, 0.19f, 1f), 0.02f, 0.16f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredWood, 0.90f, 643, 1.20f),
                crusherAoOverlay);
            // 黄黑警示斜条纹：512 px/m 锐利斜条纹
            Material matHazard = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Crusher_Hazard", new Color(0.90f, 0.68f, 0.14f, 1f), 0.10f, 0.48f,
                    ProceduralAssetFactory.WeatheringStyle.HazardStripes, 0.32f, 751, 1.35f),
                crusherAoOverlay);
            // 深色控制台壳体：平滑深灰烤漆
            Material matDark = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Crusher_Dark", new Color(0.14f, 0.16f, 0.19f, 1f), 0.20f, 0.50f,
                    ProceduralAssetFactory.WeatheringStyle.DarkConsole, 0.28f, 853, 1.35f),
                crusherAoOverlay);
            // 橡胶传动带：纯哑光橡胶，无金属噪声
            Material matRubber = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateSolidMaterial("IR_Crusher_Rubber", new Color(0.11f, 0.12f, 0.13f, 1f), 0.02f, 0.22f, Color.black),
                crusherAoOverlay);
            // 抛光工业黄铜：高金属度 + 极轻拉丝，保持黄铜光泽
            Material matBrass = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Crusher_Brass", new Color(0.82f, 0.64f, 0.24f, 1f), 0.90f, 0.70f,
                    ProceduralAssetFactory.WeatheringStyle.OxidizedCopper, 0.14f, 929, 1.35f),
                crusherAoOverlay);
            // 仪表白盘与红/绿/黄按钮：干净漆面，无粗糙噪声
            Material matDial = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateSolidMaterial("IR_Crusher_Dial", new Color(0.86f, 0.83f, 0.74f, 1f), 0.02f, 0.74f, Color.black),
                crusherAoOverlay);
            Material matInstRed = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateSolidMaterial("IR_Crusher_InstRed", new Color(0.74f, 0.16f, 0.13f, 1f), 0.12f, 0.62f, Color.black),
                crusherAoOverlay);
            Material matInstGreen = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateSolidMaterial("IR_Crusher_InstGreen", new Color(0.18f, 0.56f, 0.24f, 1f), 0.12f, 0.60f, Color.black),
                crusherAoOverlay);
            Material matInstYellow = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateSolidMaterial("IR_Crusher_InstYellow", new Color(0.88f, 0.68f, 0.12f, 1f), 0.12f, 0.56f, Color.black),
                crusherAoOverlay);

            Material matWarnHV = ProceduralAssetFactory.CreateWarningDecalMaterial("IR_Crusher_WarnHV", 0);
            Material matWarnHot = ProceduralAssetFactory.CreateWarningDecalMaterial("IR_Crusher_WarnHot", 1);
            Material matLed = ProceduralAssetFactory.CreateSolidMaterial("IR_Crusher_Led", new Color(0.45f, 0.14f, 0.14f, 1f), 0.05f, 0.85f, Color.black);
            Material matBar = ProceduralAssetFactory.CreateSolidMaterial("IR_Crusher_Bar", new Color(0.14f, 0.16f, 0.20f, 1f), 0.05f, 0.80f, Color.black);
            Material matRed = ProceduralAssetFactory.CreateSolidMaterial("IR_Crusher_Red", new Color(0.86f, 0.18f, 0.15f, 1f), 0.38f, 0.60f, Color.black);
            Material matBlue = ProceduralAssetFactory.CreateSolidMaterial("IR_Crusher_Blue", new Color(0.16f, 0.44f, 0.88f, 1f), 0.38f, 0.60f, Color.black);

            matMap["Mat_CastIron"] = matIron;
            matMap["Mat_CastIronRot"] = matIron;
            matMap["Mat_WeatheredSteel"] = matSteel;
            matMap["Mat_CrusherHull"] = matHull;
            matMap["Mat_ManganeseJaw"] = matManganese;
            matMap["Mat_FlywheelRed"] = matFlywheel;
            matMap["Mat_WoodTrim"] = matWood;
            matMap["Mat_HazardYellow"] = matHazard;
            matMap["Mat_RubberBelt"] = matRubber;
            matMap["Mat_DarkPanel"] = matDark;
            matMap["Mat_Brass"] = matBrass;
            matMap["Mat_InstrumentDial"] = matDial;
            matMap["Mat_InstrumentRed"] = matInstRed;
            matMap["Mat_InstrumentGreen"] = matInstGreen;
            matMap["Mat_InstrumentYellow"] = matInstYellow;
            matMap["Mat_WarningHV"] = matWarnHV;
            matMap["Mat_WarningHot"] = matWarnHot;
            matMap["Mat_StatusLed"] = matLed;
            matMap["Mat_ProgressBar"] = matBar;
            matMap["Mat_RedTerminal"] = matRed;
            matMap["Mat_BlueTerminal"] = matBlue;

            Dictionary<string, Renderer> parts = ObjMeshLoader.InstantiateParts(
                "IndustrialRaft.Assets.ore_crusher.obj",
                visualRoot.transform,
                matMap,
                matIron,
                true);

            Renderer tmpRend;

            // 1. 重型飞轮旋转枢轴（Blender (-0.20, -0.50, 1.88) -> Unity (+0.20, 1.88, +0.50)）
            GameObject flywheelPivot = new GameObject("CrusherFlywheelPivot");
            flywheelPivot.transform.SetParent(visualRoot.transform, false);
            flywheelPivot.transform.localPosition = new Vector3(0.20f, 1.88f, 0.50f);
            flywheelPivot.transform.localRotation = Quaternion.identity;
            if (parts.TryGetValue("Crusher_Flywheel", out tmpRend) && tmpRend != null)
            {
                tmpRend.transform.SetParent(flywheelPivot.transform, false);
                tmpRend.transform.localPosition = new Vector3(-0.20f, -1.88f, -0.50f);
            }

            // 2. 后置皮带从动轮枢轴（Blender (-0.20, +0.94, 1.88) -> Unity (+0.20, 1.88, -0.94)）
            GameObject rearSheavePivot = new GameObject("CrusherRearSheavePivot");
            rearSheavePivot.transform.SetParent(visualRoot.transform, false);
            rearSheavePivot.transform.localPosition = new Vector3(0.20f, 1.88f, -0.94f);
            rearSheavePivot.transform.localRotation = Quaternion.identity;
            if (parts.TryGetValue("Crusher_RearSheave", out tmpRend) && tmpRend != null)
            {
                tmpRend.transform.SetParent(rearSheavePivot.transform, false);
                tmpRend.transform.localPosition = new Vector3(-0.20f, -1.88f, 0.94f);
            }

            // 3. 驱动电机主动皮带轮枢轴（Blender (+1.06, +0.94, 0.92) -> Unity (-1.06, 0.92, -0.94)）
            GameObject motorPulleyPivot = new GameObject("CrusherMotorPulleyPivot");
            motorPulleyPivot.transform.SetParent(visualRoot.transform, false);
            motorPulleyPivot.transform.localPosition = new Vector3(-1.06f, 0.92f, -0.94f);
            motorPulleyPivot.transform.localRotation = Quaternion.identity;
            if (parts.TryGetValue("Crusher_MotorPulley", out tmpRend) && tmpRend != null)
            {
                tmpRend.transform.SetParent(motorPulleyPivot.transform, false);
                tmpRend.transform.localPosition = new Vector3(1.06f, -0.92f, 0.94f);
            }

            // 4. 动颚偏心摆动枢轴（Blender (-0.20, +0.16, 1.88) -> Unity (+0.20, 1.88, -0.16)）
            GameObject movingJawPivot = new GameObject("CrusherMovingJawPivot");
            movingJawPivot.transform.SetParent(visualRoot.transform, false);
            movingJawPivot.transform.localPosition = new Vector3(0.20f, 1.88f, -0.16f);
            movingJawPivot.transform.localRotation = Quaternion.identity;
            if (parts.TryGetValue("Crusher_MovingJaw", out tmpRend) && tmpRend != null)
            {
                tmpRend.transform.SetParent(movingJawPivot.transform, false);
                tmpRend.transform.localPosition = new Vector3(-0.20f, -1.88f, 0.16f);
            }

            // 5. 5 段进度灯条
            Renderer[] progressBars = new Renderer[5];
            for (int i = 0; i < 5; i++)
            {
                if (parts.TryGetValue("Crusher_ProgressBar_" + i, out tmpRend) && tmpRend != null)
                {
                    progressBars[i] = tmpRend;
                }
            }

            // 6. 独立 3D 物料展示槽位（全部复用 IndustrialItemVisuals 物料库）
            // 进料口待机槽（与对齐后的进料门/给料槽同轴 Z=-0.08）
            MeshRenderer inputSlot = IndustrialItemVisuals.CreateSlotVisual(
                "CrusherInputSlot",
                visualRoot.transform,
                new Vector3(-1.74f, IndustrialItemVisuals.StandardConveyorSurfaceY, -0.08f),
                Quaternion.identity,
                1.05f);

            // 倾斜振动给料机爬坡+落斗动画槽（2 组交替沿 34° 斜槽爬升并抛落进颚破斗）
            MeshRenderer[] feedTravelSlots = new MeshRenderer[2];
            for (int f = 0; f < feedTravelSlots.Length; f++)
            {
                feedTravelSlots[f] = IndustrialItemVisuals.CreateSlotVisual(
                    "CrusherFeedTravelSlot_" + f,
                    visualRoot.transform,
                    new Vector3(-1.74f, IndustrialItemVisuals.StandardConveyorSurfaceY, -0.08f),
                    Quaternion.identity,
                    1.00f);
            }

            // 颚破破碎腔内部待碎矿石槽（3 组位于定颚与动颚齿板之间，随动颚摆动翻滚挤压）
            MeshRenderer[] chamberOreSlots = new MeshRenderer[3];
            for (int c = 0; c < chamberOreSlots.Length; c++)
            {
                float cz = -0.32f + c * 0.16f;
                chamberOreSlots[c] = IndustrialItemVisuals.CreateSlotVisual(
                    "CrusherChamberOreSlot_" + c,
                    visualRoot.transform,
                    new Vector3(-0.21f, 1.32f + (c == 1 ? 0.08f : 0f), cz),
                    Quaternion.identity,
                    0.96f);
            }

            MeshRenderer[] stagingSlots = new MeshRenderer[6];
            for (int s = 0; s < stagingSlots.Length; s++)
            {
                float sx = 0.62f + s * 0.23f;
                stagingSlots[s] = IndustrialItemVisuals.CreateSlotVisual(
                    "CrusherStagingSlot_" + s,
                    visualRoot.transform,
                    new Vector3(sx, IndustrialItemVisuals.StandardConveyorSurfaceY, -0.16f),
                    Quaternion.identity,
                    1.0f);
            }

            // 7. 破碎腔扬尘粒子（克隆原版 World 空间烟尘 ParticleSystem，置于破碎口正上方）
            ParticleSystem dustPS = CreateVanillaStyleChimneySmoke(
                visualRoot.transform,
                new Vector3(-0.08f, 1.92f, -0.16f),
                allItems);

            // 8. 多盒紧贴 Block 层物理碰撞体（覆盖底座、进料门/振动给料机、中央颚破主机与飞轮、驱动电机、左侧出料滚筒台、控制台）
            GameObject bodyColObj = new GameObject("CrusherBodyCollider");
            bodyColObj.transform.SetParent(rootObj.transform, false);
            bodyColObj.transform.localPosition = Vector3.zero;
            int blockLayer = LayerMask.NameToLayer("Block");
            if (blockLayer >= 0)
            {
                bodyColObj.layer = blockLayer;
            }
            BoxCollider colBase = bodyColObj.AddComponent<BoxCollider>();
            colBase.center = new Vector3(0f, 0.14f, 0f);
            colBase.size = new Vector3(3.96f, 0.28f, 2.64f);

            BoxCollider colInletFeeder = bodyColObj.AddComponent<BoxCollider>();
            colInletFeeder.center = new Vector3(-1.32f, 0.96f, -0.08f);
            colInletFeeder.size = new Vector3(1.36f, 1.32f, 0.88f);

            BoxCollider colMainCrusher = bodyColObj.AddComponent<BoxCollider>();
            colMainCrusher.center = new Vector3(-0.02f, 1.28f, -0.16f);
            colMainCrusher.size = new Vector3(1.36f, 2.00f, 1.28f);

            BoxCollider colFlywheel = bodyColObj.AddComponent<BoxCollider>();
            colFlywheel.center = new Vector3(0.20f, 1.88f, 0.50f);
            colFlywheel.size = new Vector3(1.04f, 1.04f, 0.22f);

            BoxCollider colMotor = bodyColObj.AddComponent<BoxCollider>();
            colMotor.center = new Vector3(-1.06f, 0.78f, -0.86f);
            colMotor.size = new Vector3(0.84f, 1.00f, 0.84f);

            BoxCollider colOutletBed = bodyColObj.AddComponent<BoxCollider>();
            colOutletBed.center = new Vector3(1.24f, 0.80f, -0.16f);
            colOutletBed.size = new Vector3(1.52f, 0.96f, 0.84f);

            BoxCollider colConsole = bodyColObj.AddComponent<BoxCollider>();
            colConsole.center = new Vector3(1.36f, 0.72f, 1.04f);
            colConsole.size = new Vector3(0.56f, 0.88f, 0.34f);

            GameObject overlapObj = new GameObject("CrusherOverlapBox");
            overlapObj.transform.SetParent(rootObj.transform, false);
            overlapObj.transform.localPosition = Vector3.zero;
            overlapObj.layer = overlapLayer;
            BoxCollider overlapCol = overlapObj.AddComponent<BoxCollider>();
            overlapCol.isTrigger = true;
            overlapCol.center = new Vector3(0f, 1.14f, 0f);
            overlapCol.size = new Vector3(3.84f, 2.28f, 2.52f);
            overlapObj.AddComponent<AdvancedCollision>();

            IndustrialProcessorNode node = rootObj.AddComponent<IndustrialProcessorNode>();
            node.machineKind = ProcessorMachineKind.OreCrusher;
            node.machineTypeId = "CRSH";
            node.displayName = "工业粉碎机";

            OreCrusherVisualController vis = rootObj.AddComponent<OreCrusherVisualController>();
            if (parts.TryGetValue("Crusher_StatusLed", out tmpRend)) vis.statusLedRenderer = tmpRend;
            vis.progressBarRenderers = progressBars;
            vis.flywheelPivot = flywheelPivot.transform;
            vis.rearSheavePivot = rearSheavePivot.transform;
            vis.motorPulleyPivot = motorPulleyPivot.transform;
            vis.movingJawPivot = movingJawPivot.transform;
            vis.inputSlotRenderer = inputSlot;
            vis.feedTravelRenderers = feedTravelSlots;
            vis.chamberOreRenderers = chamberOreSlots;
            vis.stagingSlotRenderers = stagingSlots;
            vis.dustPS = dustPS;
            node.visualController = vis;

            AutomationPortNode.AttachTo(
                rootObj.transform,
                "AutoPort_MainIn",
                "main_in",
                AutomationPortDirection.Input,
                AutomationTransportMedium.SolidBelt,
                new Vector3(-1.98f, IndustrialItemVisuals.StandardConveyorSurfaceY, -0.08f),
                Vector3.left);
            AutomationPortNode.AttachTo(
                rootObj.transform,
                "AutoPort_MainOut",
                "main_out",
                AutomationPortDirection.Output,
                AutomationTransportMedium.SolidBelt,
                new Vector3(1.98f, IndustrialItemVisuals.StandardConveyorSurfaceY, -0.16f),
                Vector3.right);

            IndustrialInstrumentAnimator instAnim = rootObj.AddComponent<IndustrialInstrumentAnimator>();
            instAnim.BindFromManifestResource(
                "IndustrialRaft.Assets.ore_crusher_instruments.txt",
                visualRoot.transform,
                parts,
                node);
            node.instrumentAnimator = instAnim;

            int interactLayer = LayerMask.NameToLayer("RaycastInteractable");

            // 交互分区 A（右侧进料口、振动给料机与中央颚破主机）—— 专司 E / Shift+E 投料（X <= +0.58，与取料区严格零重叠）
            GameObject inputZoneObj = new GameObject("CrusherInputInteractZone");
            inputZoneObj.transform.SetParent(rootObj.transform, false);
            inputZoneObj.transform.localPosition = Vector3.zero;
            if (interactLayer >= 0)
            {
                inputZoneObj.layer = interactLayer;
            }
            FurnaceInteractZone inputZone = inputZoneObj.AddComponent<FurnaceInteractZone>();
            inputZone.ownerNode = node;
            inputZone.zoneMode = FurnaceInteractZoneMode.InputOnly;
            RaycastInteractable inputRaycast = inputZoneObj.AddComponent<RaycastInteractable>();
            inputRaycast.InitRaycastables();

            BoxCollider interactInputFeeder = inputZoneObj.AddComponent<BoxCollider>();
            interactInputFeeder.isTrigger = true;
            interactInputFeeder.center = new Vector3(-1.38f, 1.06f, -0.08f);
            interactInputFeeder.size = new Vector3(1.32f, 1.48f, 1.00f);

            BoxCollider interactInputJaw = inputZoneObj.AddComponent<BoxCollider>();
            interactInputJaw.isTrigger = true;
            interactInputJaw.center = new Vector3(-0.08f, 1.32f, -0.12f);
            interactInputJaw.size = new Vector3(1.32f, 2.12f, 1.34f);

            // 交互分区 B（左侧 9 滚筒出料暂存台与出料口）—— 专司 E 键领取成品（X >= +0.64，与投料区零重叠）
            GameObject outputZoneObj = new GameObject("CrusherOutputInteractZone");
            outputZoneObj.transform.SetParent(rootObj.transform, false);
            outputZoneObj.transform.localPosition = Vector3.zero;
            if (interactLayer >= 0)
            {
                outputZoneObj.layer = interactLayer;
            }
            FurnaceInteractZone outputZone = outputZoneObj.AddComponent<FurnaceInteractZone>();
            outputZone.ownerNode = node;
            outputZone.zoneMode = FurnaceInteractZoneMode.OutputOnly;
            RaycastInteractable outputRaycast = outputZoneObj.AddComponent<RaycastInteractable>();
            outputRaycast.InitRaycastables();

            BoxCollider interactOutputBay = outputZoneObj.AddComponent<BoxCollider>();
            interactOutputBay.isTrigger = true;
            interactOutputBay.center = new Vector3(1.35f, 0.84f, -0.16f);
            interactOutputBay.size = new Vector3(1.42f, 1.12f, 0.96f);

            node.interactTriggerObject = inputZoneObj;
            node.secondaryInteractTriggerObject = outputZoneObj;

            block.onoffColliders = new Collider[]
            {
                colBase, colInletFeeder, colMainCrusher, colFlywheel, colMotor, colOutletBed, colConsole,
                interactInputFeeder, interactInputJaw, interactOutputBay
            };
            block.blockColliders = new BoxCollider[]
            {
                colBase, colInletFeeder, colMainCrusher, colFlywheel, colMotor, colOutletBed, colConsole
            };

            OccupyingComponent occ = rootObj.GetComponent<OccupyingComponent>();
            if (occ != null)
            {
                occ.FindRenderers();
            }

            if (IndustrialRaftPlugin.Log != null)
            {
                IndustrialRaftPlugin.Log.LogInfo(string.Format(
                    "[IndustrialRaft] Built OreCrusher 3x2 prefab (template={0}, dpsType={1}, meshParts={2})",
                    template != null ? template.name : "none",
                    block.dpsType,
                    parts.Count));
            }

            return block;
        }

        private static Item_Base BuildElectricArcFurnaceItem(List<Item_Base> allItems)
        {
            Item_Base item = ScriptableObject.CreateInstance<Item_Base>();
            item.name = PluginInfo.ItemNameElectricArcFurnace;
            item.Initialize(PluginInfo.ItemIndexElectricArcFurnace, PluginInfo.ItemNameElectricArcFurnace, 1);

            InitDefaultEmptySettings(item);

            Sprite icon = ProceduralAssetFactory.LoadItemIcon(PluginInfo.ItemNameElectricArcFurnace);
            item.settings_Inventory = new ItemInstance_Inventory(icon, "IR/Item/ElectricArcFurnace", ResolveConfiguredStackSize(PluginInfo.ItemNameElectricArcFurnace));
            item.settings_Inventory.DisplayName = "工业电弧炉";
            item.settings_Inventory.Description = "三相石墨电极高温电弧冶炼炉（工作负载 140W，空闲 0W 待机）。无需木板燃料，可高速冶炼金属/铜/钛矿粉或原矿为金属锭，并可快速将沙子烧制成玻璃。对准炉体按 E 投料（Shift+E 批量），对准下方取料区按 E 领取产物。";

            Item_Base templateItem;
            Block template = FindCleanPlaceableTemplate(allItems, out templateItem);
            if (templateItem != null)
            {
                RegisterPlacementTemplate(item.UniqueIndex, templateItem);
            }
            Block customPrefab = CreateElectricArcFurnacePrefab(template, item, allItems);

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

            item.settings_recipe = BuildConfiguredRecipe(allItems, PluginInfo.ItemNameElectricArcFurnace);

            return item;
        }

        private static Block CreateElectricArcFurnacePrefab(Block template, Item_Base item, List<Item_Base> allItems)
        {
            GameObject rootObj;
            Block block;

            if (template != null)
            {
                rootObj = UnityEngine.Object.Instantiate(template.gameObject, _prefabVault.transform);
                rootObj.name = "IR_Prefab_ElectricArcFurnace";
                block = rootObj.GetComponent<Block>();
                StripTemplateVisuals(rootObj);
            }
            else
            {
                rootObj = new GameObject("IR_Prefab_ElectricArcFurnace");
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
            visualRoot.transform.localPosition = Vector3.zero;
            visualRoot.transform.localRotation = Quaternion.identity;

            Dictionary<string, Material> matMap = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);
            Material matIron = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_EAF_CastIron", new Color(0.21f, 0.23f, 0.26f, 1f), 0.68f, 0.42f,
                ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.68f, 103, 0.90f);
            Material matSteel = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_EAF_Steel", new Color(0.38f, 0.41f, 0.45f, 1f), 0.72f, 0.48f,
                ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.62f, 211, 1.00f);
            Material matTxPaint = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_EAF_TxPaint", new Color(0.25f, 0.32f, 0.35f, 1f), 0.50f, 0.44f,
                ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.66f, 307, 1.10f);
            Material matBlade = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_EAF_Blade", new Color(0.74f, 0.78f, 0.84f, 1f), 0.88f, 0.72f,
                ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.38f, 409, 1.40f);
            Material matBrick = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_EAF_Brick", new Color(0.54f, 0.46f, 0.39f, 1f), 0.04f, 0.14f,
                ProceduralAssetFactory.WeatheringStyle.RefractoryBrick, 1.25f, 503, 1.00f);
            Material matLining = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_EAF_Lining", new Color(0.14f, 0.12f, 0.11f, 1f), 0.08f, 0.10f,
                ProceduralAssetFactory.WeatheringStyle.RefractoryBrick, 1.05f, 557, 1.00f);
            Material matWood = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_EAF_Wood", new Color(0.46f, 0.31f, 0.19f, 1f), 0.04f, 0.18f,
                ProceduralAssetFactory.WeatheringStyle.WeatheredWood, 1.00f, 613, 1.15f);
            Material matCopper = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_EAF_Copper", new Color(0.84f, 0.46f, 0.20f, 1f), 0.86f, 0.66f,
                ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.35f, 701, 1.30f);
            Material matBrass = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_EAF_Brass", new Color(0.80f, 0.62f, 0.24f, 1f), 0.82f, 0.62f,
                ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.32f, 769, 1.30f);
            Material matGraphite = ProceduralAssetFactory.CreateSolidMaterial("IR_EAF_Graphite", new Color(0.16f, 0.17f, 0.20f, 1f), 0.42f, 0.58f, Color.black);
            Material matCeramic = ProceduralAssetFactory.CreateSolidMaterial("IR_EAF_Ceramic", new Color(0.86f, 0.84f, 0.78f, 1f), 0.05f, 0.72f, Color.black);
            Material matHazard = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_EAF_Hazard", new Color(0.92f, 0.70f, 0.14f, 1f), 0.14f, 0.42f,
                ProceduralAssetFactory.WeatheringStyle.HazardStripes, 0.58f, 823, 1.25f);
            Material matDark = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_EAF_Dark", new Color(0.13f, 0.14f, 0.16f, 1f), 0.42f, 0.40f,
                ProceduralAssetFactory.WeatheringStyle.DarkConsole, 0.52f, 907, 1.35f);
            Material matWarnHV = ProceduralAssetFactory.CreateWarningDecalMaterial("IR_EAF_WarnHV", 0);
            Material matWarnHot = ProceduralAssetFactory.CreateWarningDecalMaterial("IR_EAF_WarnHot", 1);
            Material matMolten = ProceduralAssetFactory.CreateSolidMaterial("IR_EAF_MoltenPool", new Color(0.18f, 0.10f, 0.08f, 1f), 0.05f, 0.75f, Color.black);
            Material matStream = ProceduralAssetFactory.CreateSolidMaterial("IR_EAF_MoltenStream", new Color(1.00f, 0.50f, 0.10f, 1f), 0.05f, 0.80f, new Color(1.00f, 0.50f, 0.10f, 1f) * 2.5f);
            Material matMoldFill = ProceduralAssetFactory.CreateSolidMaterial("IR_EAF_MoldFill", new Color(1.00f, 0.46f, 0.08f, 1f), 0.15f, 0.72f, new Color(1.00f, 0.46f, 0.08f, 1f) * 2.2f);
            Material matLed = ProceduralAssetFactory.CreateSolidMaterial("IR_EAF_Led", new Color(0.45f, 0.14f, 0.14f, 1f), 0.05f, 0.85f, Color.black);
            Material matBar = ProceduralAssetFactory.CreateSolidMaterial("IR_EAF_Bar", new Color(0.14f, 0.16f, 0.20f, 1f), 0.05f, 0.80f, Color.black);
            Material matRed = ProceduralAssetFactory.CreateSolidMaterial("IR_EAF_Red", new Color(0.86f, 0.18f, 0.15f, 1f), 0.38f, 0.60f, Color.black);
            Material matBlue = ProceduralAssetFactory.CreateSolidMaterial("IR_EAF_Blue", new Color(0.16f, 0.44f, 0.88f, 1f), 0.38f, 0.60f, Color.black);
            Material matInstGreen = ProceduralAssetFactory.CreateSolidMaterial("IR_EAF_InstGreen", new Color(0.18f, 0.56f, 0.24f, 1f), 0.18f, 0.54f, Color.black);
            Material matInstYellow = ProceduralAssetFactory.CreateSolidMaterial("IR_EAF_InstYellow", new Color(0.88f, 0.68f, 0.12f, 1f), 0.16f, 0.48f, Color.black);

            matMap["Mat_CastIron"] = matIron;
            matMap["Mat_WeatheredSteel"] = matSteel;
            matMap["Mat_TransformerBody"] = matTxPaint;
            matMap["Mat_CutterBlade"] = matBlade;
            matMap["Mat_RefractoryBrick"] = matBrick;
            matMap["Mat_FurnaceLining"] = matLining;
            matMap["Mat_WoodTrim"] = matWood;
            matMap["Mat_CopperBusbar"] = matCopper;
            matMap["Mat_Brass"] = matBrass;
            matMap["Mat_Graphite"] = matGraphite;
            matMap["Mat_Ceramic"] = matCeramic;
            matMap["Mat_HazardYellow"] = matHazard;
            matMap["Mat_DarkPanel"] = matDark;
            matMap["Mat_WarningHV"] = matWarnHV;
            matMap["Mat_WarningHot"] = matWarnHot;
            matMap["Mat_MoltenPool"] = matMolten;
            matMap["Mat_MoltenStream"] = matStream;
            matMap["Mat_MoldMoltenFill"] = matMoldFill;
            matMap["Mat_StatusLed"] = matLed;
            matMap["Mat_ProgressBar"] = matBar;
            matMap["Mat_RedTerminal"] = matRed;
            matMap["Mat_BlueTerminal"] = matBlue;
            matMap["Mat_InstrumentGreen"] = matInstGreen;
            matMap["Mat_InstrumentYellow"] = matInstYellow;

            Dictionary<string, Renderer> parts = ObjMeshLoader.InstantiateParts(
                "IndustrialRaft.Assets.electric_arc_furnace.obj",
                visualRoot.transform,
                matMap,
                matIron);

            // 1. 炉盖后置铰链枢轴（3x2：Blender (+0.52, +1.08, 2.06) -> Unity (-0.52, 2.06, -1.08)）
            GameObject lidPivot = new GameObject("FurnaceLidPivot");
            lidPivot.transform.SetParent(visualRoot.transform, false);
            lidPivot.transform.localPosition = new Vector3(-0.52f, 2.06f, -1.08f);
            lidPivot.transform.localRotation = Quaternion.identity;

            Renderer tmpRend;
            if (parts.TryGetValue("Furnace_LidBody", out tmpRend) && tmpRend != null)
            {
                tmpRend.transform.SetParent(lidPivot.transform, false);
                tmpRend.transform.localPosition = new Vector3(0.52f, -2.06f, 1.08f);
            }
            if (parts.TryGetValue("Furnace_LidInsulators", out tmpRend) && tmpRend != null)
            {
                tmpRend.transform.SetParent(lidPivot.transform, false);
                tmpRend.transform.localPosition = new Vector3(0.52f, -2.06f, 1.08f);
            }

            // 2. 三相石墨电极升降枢轴（沿 Y 轴在 0.0m ~ +0.85m 之间平滑滑动）
            GameObject electrodePivot = new GameObject("FurnaceElectrodePivot");
            electrodePivot.transform.SetParent(visualRoot.transform, false);
            electrodePivot.transform.localPosition = Vector3.zero;
            electrodePivot.transform.localRotation = Quaternion.identity;

            string[] electrodePartNames = new string[] { "Furnace_Electrodes", "Furnace_ElectrodeArm", "Furnace_ElectrodeCaps" };
            for (int i = 0; i < electrodePartNames.Length; i++)
            {
                if (parts.TryGetValue(electrodePartNames[i], out tmpRend) && tmpRend != null)
                {
                    tmpRend.transform.SetParent(electrodePivot.transform, false);
                    tmpRend.transform.localPosition = Vector3.zero;
                }
            }

            // 3. 通用独立物料槽位：炉膛原料槽 + 切割机后方冷却暂存区 6 格平铺槽 + 传送带滑出槽（使用 IndustrialItemVisuals 统一模型库）
            MeshRenderer inputSlot = IndustrialItemVisuals.CreateSlotVisual(
                "FurnaceInputItemSlot",
                visualRoot.transform,
                new Vector3(-0.52f, 1.01f, -0.30f),
                Quaternion.identity,
                2.15f);

            MeshRenderer[] stagingSlots = new MeshRenderer[6];
            for (int s = 0; s < stagingSlots.Length; s++)
            {
                // 沿切割机（X=-0.06）后方 9 滚筒冷却暂存区一字平铺（Unity +X 从 +0.26m 到 +1.71m，滚筒顶面 Y=0.65m，绝不堆叠！）
                float sx = 0.26f + s * 0.29f;
                stagingSlots[s] = IndustrialItemVisuals.CreateSlotVisual(
                    "FurnaceStagingSlot_" + s,
                    visualRoot.transform,
                    new Vector3(sx, IndustrialItemVisuals.StandardConveyorSurfaceY, 0.88f),
                    Quaternion.identity,
                    1.0f);
            }

            // 4. 铸坯平移缩放枢轴（位于浇注池底面中心 Unity (-0.56, 0.62, 0.88)，驱动浇注升液 -> 冷却 -> 向切割机送坯缩短）
            GameObject billetPivot = new GameObject("FurnaceBilletPivot");
            billetPivot.transform.SetParent(visualRoot.transform, false);
            billetPivot.transform.localPosition = new Vector3(-0.56f, 0.62f, 0.88f);
            billetPivot.transform.localRotation = Quaternion.identity;

            Renderer moldFillRend = null;
            if (parts.TryGetValue("Furnace_MoldMoltenFill", out moldFillRend) && moldFillRend != null)
            {
                moldFillRend.transform.SetParent(billetPivot.transform, false);
                moldFillRend.transform.localPosition = new Vector3(0.56f, -0.62f, -0.88f);
                moldFillRend.gameObject.SetActive(false);
            }

            // 5. 紧凑液压剪切切割机刀头升降枢轴（沿 Y 轴下压 -0.33m 切断冷却铸坯）
            GameObject cutterBladePivot = new GameObject("FurnaceCutterBladePivot");
            cutterBladePivot.transform.SetParent(visualRoot.transform, false);
            cutterBladePivot.transform.localPosition = Vector3.zero;
            cutterBladePivot.transform.localRotation = Quaternion.identity;

            if (parts.TryGetValue("Furnace_CutterBlade", out tmpRend) && tmpRend != null)
            {
                tmpRend.transform.SetParent(cutterBladePivot.transform, false);
                tmpRend.transform.localPosition = Vector3.zero;
            }

            GameObject outputSlidePivot = new GameObject("FurnaceOutputSlidePivot");
            outputSlidePivot.transform.SetParent(visualRoot.transform, false);
            outputSlidePivot.transform.localPosition = Vector3.zero;
            outputSlidePivot.transform.localRotation = Quaternion.identity;

            MeshRenderer slidingSlot = IndustrialItemVisuals.CreateSlotVisual(
                "FurnaceSlidingOutputSlot",
                outputSlidePivot.transform,
                new Vector3(0.28f, IndustrialItemVisuals.StandardConveyorSurfaceY, 0.88f),
                Quaternion.identity,
                1.0f);

            // 浇注液流（默认隐藏）
            Renderer moltenStreamRend = null;
            if (parts.TryGetValue("Furnace_MoltenStream", out moltenStreamRend) && moltenStreamRend != null)
            {
                moltenStreamRend.gameObject.SetActive(false);
            }

            // 6. 原版风格烟囱烟雾粒子（优先克隆原版 Smelter 烟雾 ParticleSystem，挂于炉顶烟囱口 (+0.04, 2.56, -0.26)）
            ParticleSystem chimneySmokePS = CreateVanillaStyleChimneySmoke(
                visualRoot.transform,
                new Vector3(0.04f, 2.56f, -0.26f),
                allItems);

            Renderer[] progressBars = new Renderer[5];
            for (int i = 0; i < 5; i++)
            {
                if (parts.TryGetValue("Furnace_Bar_" + i, out tmpRend))
                {
                    progressBars[i] = tmpRend;
                }
            }

            // 电弧冶炼时的暖橙点光源（3x2 规模，位于炉膛与浇注池上方）
            GameObject lightObj = new GameObject("FurnaceArcLight");
            lightObj.transform.SetParent(rootObj.transform, false);
            lightObj.transform.localPosition = new Vector3(-0.52f, 1.75f, 0.72f);
            Light workLight = lightObj.AddComponent<Light>();
            workLight.type = LightType.Point;
            workLight.color = new Color(1.00f, 0.48f, 0.14f, 1f);
            workLight.range = 11.5f;
            workLight.intensity = 0f;
            workLight.shadows = LightShadows.None;
            workLight.enabled = false;
            lightObj.SetActive(false);

            // 精细化多盒组合碰撞体（彻底消除大正方形空气墙，贴合底座、炉膛、龙门立柱、油浸变压器、浇注滚筒台、切割机与控制台）
            GameObject bodyColObj = new GameObject("FurnaceBodyColliders");
            bodyColObj.transform.SetParent(rootObj.transform, false);
            bodyColObj.transform.localPosition = Vector3.zero;
            int blockLayer = LayerMask.NameToLayer("Block");
            if (blockLayer >= 0)
            {
                bodyColObj.layer = blockLayer;
            }
            // 1. 底座平台
            BoxCollider colBase = bodyColObj.AddComponent<BoxCollider>();
            colBase.center = new Vector3(0f, 0.21f, 0f);
            colBase.size = new Vector3(3.96f, 0.42f, 2.64f);
            // 2. 圆形耐火炉膛主体
            BoxCollider colDrum = bodyColObj.AddComponent<BoxCollider>();
            colDrum.center = new Vector3(-0.52f, 1.24f, -0.30f);
            colDrum.size = new Vector3(1.76f, 1.66f, 1.76f);
            // 3. 后部电极龙门立柱与顶架
            BoxCollider colMast = bodyColObj.AddComponent<BoxCollider>();
            colMast.center = new Vector3(-0.52f, 2.02f, -1.04f);
            colMast.size = new Vector3(0.76f, 3.24f, 0.64f);
            // 4. 后左三相油浸式变压器与储油柜
            BoxCollider colTransformer = bodyColObj.AddComponent<BoxCollider>();
            colTransformer.center = new Vector3(1.18f, 1.12f, -0.46f);
            colTransformer.size = new Vector3(1.30f, 1.44f, 1.20f);
            // 5. 前置浇注池与冷却暂存滚筒台
            BoxCollider colTrack = bodyColObj.AddComponent<BoxCollider>();
            colTrack.center = new Vector3(0.435f, 0.64f, 0.88f);
            colTrack.size = new Vector3(2.98f, 0.48f, 0.78f);
            // 6. 紧凑液压剪切切割机龙门架
            BoxCollider colCutter = bodyColObj.AddComponent<BoxCollider>();
            colCutter.center = new Vector3(-0.06f, 1.06f, 0.88f);
            colCutter.size = new Vector3(0.24f, 0.96f, 0.88f);
            // 7. 右前控制台（紧凑贴合柜体，不遮挡正面/顶部/侧面仪表与拉闸交互区）
            BoxCollider colConsole = bodyColObj.AddComponent<BoxCollider>();
            colConsole.center = new Vector3(-1.50f, 0.84f, 0.86f);
            colConsole.size = new Vector3(0.56f, 0.88f, 0.34f);
            // 8. 右侧自动化进料滑槽与法兰口
            BoxCollider colInlet = bodyColObj.AddComponent<BoxCollider>();
            colInlet.center = new Vector3(-1.62f, 1.72f, -0.30f);
            colInlet.size = new Vector3(0.78f, 0.70f, 0.82f);

            GameObject overlapObj = new GameObject("FurnaceOverlapBox");
            overlapObj.transform.SetParent(rootObj.transform, false);
            overlapObj.transform.localPosition = Vector3.zero;
            overlapObj.layer = overlapLayer;
            BoxCollider overlapCol = overlapObj.AddComponent<BoxCollider>();
            overlapCol.isTrigger = true;
            overlapCol.center = new Vector3(0f, 1.25f, 0f);
            overlapCol.size = new Vector3(3.84f, 2.50f, 2.52f);
            overlapObj.AddComponent<AdvancedCollision>();

            IndustrialProcessorNode node = rootObj.AddComponent<IndustrialProcessorNode>();
            node.machineKind = ProcessorMachineKind.ElectricArcFurnace;
            node.machineTypeId = "EFRC";
            node.displayName = "工业电弧炉";

            ElectricArcFurnaceVisualController vis = rootObj.AddComponent<ElectricArcFurnaceVisualController>();
            if (parts.TryGetValue("Furnace_StatusLed", out tmpRend)) vis.statusLedRenderer = tmpRend;
            if (parts.TryGetValue("Furnace_MoltenPool", out tmpRend)) vis.chamberGlowRenderer = tmpRend;
            vis.progressBarRenderers = progressBars;
            vis.workLight = workLight;
            vis.lidPivot = lidPivot.transform;
            vis.electrodePivot = electrodePivot.transform;
            vis.billetPivot = billetPivot.transform;
            vis.cutterBladePivot = cutterBladePivot.transform;
            vis.outputSlidePivot = outputSlidePivot.transform;
            vis.moltenStreamRenderer = moltenStreamRend;
            vis.moldFillRenderer = moldFillRend;
            vis.inputSlotRenderer = inputSlot;
            vis.stagingSlotRenderers = stagingSlots;
            vis.slidingSlotRenderer = slidingSlot;
            vis.chimneySmokePS = chimneySmokePS;
            node.visualController = vis;

            AutomationPortNode.AttachTo(
                rootObj.transform,
                "AutoPort_MainIn",
                "main_in",
                AutomationPortDirection.Input,
                AutomationTransportMedium.SolidBelt,
                new Vector3(-1.94f, 1.78f, -0.30f),
                Vector3.left);
            AutomationPortNode.AttachTo(
                rootObj.transform,
                "AutoPort_MainOut",
                "main_out",
                AutomationPortDirection.Output,
                AutomationTransportMedium.SolidBelt,
                new Vector3(1.94f, IndustrialItemVisuals.StandardConveyorSurfaceY, 0.88f),
                Vector3.right);

            IndustrialInstrumentAnimator instAnim = rootObj.AddComponent<IndustrialInstrumentAnimator>();
            instAnim.BindFromManifestResource(
                "IndustrialRaft.Assets.electric_arc_furnace_instruments.txt",
                visualRoot.transform,
                parts,
                node);
            node.instrumentAnimator = instAnim;

            int interactLayer = LayerMask.NameToLayer("RaycastInteractable");

            // 交互分区 A（熔炉部分：炉膛、炉口、右侧进料滑槽及上方区域）—— 专司投入原料 / 退回原料（大幅扩大交互面）
            GameObject inputZoneObj = new GameObject("FurnaceInputInteractZone");
            inputZoneObj.transform.SetParent(rootObj.transform, false);
            inputZoneObj.transform.localPosition = Vector3.zero;
            if (interactLayer >= 0)
            {
                inputZoneObj.layer = interactLayer;
            }
            FurnaceInteractZone inputZone = inputZoneObj.AddComponent<FurnaceInteractZone>();
            inputZone.ownerNode = node;
            inputZone.zoneMode = FurnaceInteractZoneMode.InputOnly;
            RaycastInteractable inputRaycast = inputZoneObj.AddComponent<RaycastInteractable>();
            inputRaycast.InitRaycastables();

            BoxCollider interactInputDrum = inputZoneObj.AddComponent<BoxCollider>();
            interactInputDrum.isTrigger = true;
            interactInputDrum.center = new Vector3(-0.56f, 1.72f, -0.36f);
            interactInputDrum.size = new Vector3(2.44f, 2.56f, 1.60f);

            BoxCollider interactInputChute = inputZoneObj.AddComponent<BoxCollider>();
            interactInputChute.isTrigger = true;
            interactInputChute.center = new Vector3(-1.72f, 1.56f, -0.26f);
            interactInputChute.size = new Vector3(1.16f, 1.72f, 1.32f);

            // 交互分区 B（下方部分：前置浇注池、切割机、冷却暂存滚筒区与出口）—— 专司领取成品（大幅扩大交互面，与上方投料区零重叠）
            GameObject outputZoneObj = new GameObject("FurnaceOutputInteractZone");
            outputZoneObj.transform.SetParent(rootObj.transform, false);
            outputZoneObj.transform.localPosition = Vector3.zero;
            if (interactLayer >= 0)
            {
                outputZoneObj.layer = interactLayer;
            }
            FurnaceInteractZone outputZone = outputZoneObj.AddComponent<FurnaceInteractZone>();
            outputZone.ownerNode = node;
            outputZone.zoneMode = FurnaceInteractZoneMode.OutputOnly;
            RaycastInteractable outputRaycast = outputZoneObj.AddComponent<RaycastInteractable>();
            outputRaycast.InitRaycastables();

            BoxCollider interactOutputBay = outputZoneObj.AddComponent<BoxCollider>();
            interactOutputBay.isTrigger = true;
            // 严格覆盖浇注池/切割机/滚筒暂存区 (X: -0.77..+1.89, Z: 0.48..1.32)，彻底避开右前控制台与侧拉闸 (X=-1.17)
            interactOutputBay.center = new Vector3(0.56f, 0.72f, 0.90f);
            interactOutputBay.size = new Vector3(2.66f, 1.04f, 0.84f);

            node.interactTriggerObject = inputZoneObj;
            node.secondaryInteractTriggerObject = outputZoneObj;

            block.onoffColliders = new Collider[]
            {
                colBase, colDrum, colMast, colTransformer, colTrack, colCutter, colConsole, colInlet,
                interactInputDrum, interactInputChute, interactOutputBay
            };
            block.blockColliders = new BoxCollider[]
            {
                colBase, colDrum, colMast, colTransformer, colTrack, colCutter, colConsole, colInlet
            };

            OccupyingComponent occ = rootObj.GetComponent<OccupyingComponent>();
            if (occ != null)
            {
                occ.FindRenderers();
            }

            if (IndustrialRaftPlugin.Log != null)
            {
                IndustrialRaftPlugin.Log.LogInfo(string.Format(
                    "[IndustrialRaft] Built ElectricArcFurnace prefab (template={0}, dpsType={1}, meshParts={2})",
                    template != null ? template.name : "none",
                    block.dpsType,
                    parts.Count));
            }

            return block;
        }
    }
}
