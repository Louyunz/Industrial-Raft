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
        private static Item_Base BuildPhasedArrayRadarItem(List<Item_Base> allItems)
        {
            Item_Base item = ScriptableObject.CreateInstance<Item_Base>();
            item.name = PluginInfo.ItemNamePhasedArrayRadar;
            item.Initialize(PluginInfo.ItemIndexPhasedArrayRadar, PluginInfo.ItemNamePhasedArrayRadar, 1);

            InitDefaultEmptySettings(item);

            Sprite icon = ProceduralAssetFactory.LoadItemIcon(PluginInfo.ItemNamePhasedArrayRadar);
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
            GameObject rootObj;
            Block block;

            if (template != null)
            {
                rootObj = UnityEngine.Object.Instantiate(template.gameObject, _prefabVault.transform);
                rootObj.name = "IR_Prefab_PhasedArrayRadar";
                block = rootObj.GetComponent<Block>();
                StripTemplateVisuals(rootObj);
            }
            else
            {
                rootObj = new GameObject("IR_Prefab_PhasedArrayRadar");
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

            // 高精度嵌入式 OBJ + 4 通道 Cycles 烘焙 PBR 贴图（4×4 甲板 6.0m × 6.0m，3 层高 7.26m）
            GameObject visualRoot = new GameObject("VisualRoot");
            visualRoot.transform.SetParent(rootObj.transform, false);
            visualRoot.transform.localPosition = Vector3.zero;
            visualRoot.transform.localRotation = Quaternion.identity;

            // 混合双 UV 架构（UV0 = 512+ px/m 分材质真实 PBR 平铺 + UV1 = Cycles 接触 AO 叠加，RF 警示牌保持独立 256×256 UV0）
            Texture2D radarAoOverlay = ProceduralAssetFactory.LoadBakedAoDetailTexture(
                "IndustrialRaft.Assets.phased_array_radar_ao.png",
                "IR_Radar_ContactAO_Overlay",
                0.74f);

            Material matWhite = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Radar_WhiteHull", new Color(0.784f, 0.816f, 0.847f, 1f), 0.08f, 0.44f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredCeramic, 0.16f, 1201, 1.10f),
                radarAoOverlay);
            Material matWhiteWarm = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Radar_HatchWarm", new Color(0.831f, 0.824f, 0.792f, 1f), 0.06f, 0.42f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredCeramic, 0.16f, 1213, 1.10f),
                radarAoOverlay);
            Material matNavalBlue = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Radar_NavalBlue", new Color(0.118f, 0.247f, 0.400f, 1f), 0.16f, 0.52f,
                    ProceduralAssetFactory.WeatheringStyle.ChemicalTank, 0.24f, 1223, 1.15f),
                radarAoOverlay);
            Material matIron = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Radar_GunmetalIron", new Color(0.15f, 0.17f, 0.20f, 1f), 0.78f, 0.50f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.40f, 1237, 1.05f),
                radarAoOverlay);
            Material matSteel = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Radar_BareSteel", new Color(0.28f, 0.31f, 0.36f, 1f), 0.84f, 0.62f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.26f, 1249, 1.20f),
                radarAoOverlay);
            Material matRadome = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Radar_AesaRadome", new Color(0.545f, 0.576f, 0.604f, 1f), 0.06f, 0.54f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredCeramic, 0.14f, 1259, 1.30f),
                radarAoOverlay);
            Material matRadomeSeam = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Radar_AesaSeam", new Color(0.110f, 0.132f, 0.160f, 1f), 0.65f, 0.52f,
                    ProceduralAssetFactory.WeatheringStyle.DarkConsole, 0.20f, 1277, 1.30f),
                radarAoOverlay);
            Material matCopper = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Radar_Copper", new Color(0.82f, 0.44f, 0.20f, 1f), 0.90f, 0.70f,
                    ProceduralAssetFactory.WeatheringStyle.OxidizedCopper, 0.16f, 1289, 1.35f),
                radarAoOverlay);
            Material matWood = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Radar_Wood", new Color(0.46f, 0.31f, 0.19f, 1f), 0.02f, 0.16f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredWood, 0.88f, 1301, 1.20f),
                radarAoOverlay);
            Material matHazard = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Radar_Hazard", new Color(0.90f, 0.66f, 0.13f, 1f), 0.12f, 0.48f,
                    ProceduralAssetFactory.WeatheringStyle.HazardStripes, 0.28f, 1319, 1.35f),
                radarAoOverlay);
            Material matCoolantPipe = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Radar_CoolantPipe", new Color(0.10f, 0.46f, 0.72f, 1f), 0.18f, 0.56f,
                    ProceduralAssetFactory.WeatheringStyle.ChemicalTank, 0.22f, 1327, 1.30f),
                radarAoOverlay);
            Material matValveRed = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Radar_ValveRed", new Color(0.74f, 0.16f, 0.14f, 1f), 0.20f, 0.54f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.24f, 1361, 1.30f),
                radarAoOverlay);
            Material matDecalRF = ProceduralAssetFactory.CreateNavalStencilDecalMaterial("IR_Radar_DecalRF", 1);

            Material matArrayTrim = ProceduralAssetFactory.CreateSolidMaterial("IR_Radar_ArrayActiveTrim", new Color(0.14f, 0.88f, 0.96f, 1f), 0.10f, 0.88f, new Color(0.10f, 0.78f, 0.96f, 1f));
            Material matBeacon = ProceduralAssetFactory.CreateSolidMaterial("IR_Radar_StatusBeacon", new Color(0.16f, 0.94f, 0.76f, 1f), 0.08f, 0.90f, new Color(0.12f, 0.84f, 0.72f, 1f));
            Material matLocalLed = ProceduralAssetFactory.CreateSolidMaterial("IR_Radar_LocalLed", new Color(0.16f, 0.94f, 0.76f, 1f), 0.08f, 0.88f, new Color(0.12f, 0.84f, 0.72f, 1f));
            Material matRed = ProceduralAssetFactory.CreateSolidMaterial("IR_Radar_TermRed", new Color(0.86f, 0.18f, 0.16f, 1f), 0.35f, 0.56f, Color.black);
            Material matBlue = ProceduralAssetFactory.CreateSolidMaterial("IR_Radar_TermBlue", new Color(0.16f, 0.46f, 0.90f, 1f), 0.35f, 0.56f, Color.black);

            Dictionary<string, Material> matMap = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);
            matMap["Bake_WhiteHull"] = matWhite;
            matMap["Bake_HatchWarm"] = matWhiteWarm;
            matMap["Bake_NavalBlue"] = matNavalBlue;
            matMap["Bake_GunmetalIron"] = matIron;
            matMap["Bake_BareSteel"] = matSteel;
            matMap["Bake_AesaRadome"] = matRadome;
            matMap["Bake_AesaSeam"] = matRadomeSeam;
            matMap["Bake_Copper"] = matCopper;
            matMap["Bake_Wood"] = matWood;
            matMap["Bake_Hazard"] = matHazard;
            matMap["Bake_CoolantPipe"] = matCoolantPipe;
            matMap["Bake_ValveRed"] = matValveRed;
            matMap["Bake_DecalRF"] = matDecalRF;
            matMap["Mat_ArrayActiveTrim"] = matArrayTrim;
            matMap["Mat_RadarBeacon"] = matBeacon;
            matMap["Mat_RadarStatusLed"] = matLocalLed;
            matMap["Mat_RedTerminal"] = matRed;
            matMap["Mat_BlueTerminal"] = matBlue;

            Dictionary<string, Renderer> parts = ObjMeshLoader.InstantiateParts(
                "IndustrialRaft.Assets.phased_array_radar.obj",
                visualRoot.transform,
                matMap,
                matIron,
                true);

            // 顶部旋转辅助 IFF/导航扫描条枢轴（Blender (0, 0, 6.26) -> Unity (0, 6.26, 0)）
            GameObject topScannerPivot = new GameObject("TopScannerPivot");
            topScannerPivot.transform.SetParent(visualRoot.transform, false);
            topScannerPivot.transform.localPosition = new Vector3(0f, 6.26f, 0f);
            topScannerPivot.transform.localRotation = Quaternion.identity;

            Renderer beaconRend = null;
            Renderer localLedRend = null;
            Renderer arrayTrimRend = null;
            Vector3 scannerCompOffset = new Vector3(0f, -6.26f, 0f);

            foreach (KeyValuePair<string, Renderer> kv in parts)
            {
                string partName = kv.Key;
                Renderer rend = kv.Value;
                if (rend == null) continue;

                if (partName.StartsWith("TopScanner_", StringComparison.OrdinalIgnoreCase))
                {
                    rend.transform.SetParent(topScannerPivot.transform, false);
                    rend.transform.localPosition = scannerCompOffset;
                }
                else if (partName.Equals("Radar_StatusBeacon", StringComparison.OrdinalIgnoreCase))
                {
                    beaconRend = rend;
                }
                else if (partName.Equals("Radar_LocalStatusLed", StringComparison.OrdinalIgnoreCase))
                {
                    localLedRend = rend;
                }
                else if (partName.Equals("Radar_ArrayActiveTrim", StringComparison.OrdinalIgnoreCase))
                {
                    arrayTrimRend = rend;
                }
            }

            // 精细化多盒实体碰撞体（Block 层，精准贴合基座、设备舱、两侧液冷机组与斜角相控阵桅杆）
            GameObject bodyColObj = new GameObject("RadarBodyCollider");
            bodyColObj.transform.SetParent(rootObj.transform, false);
            bodyColObj.transform.localPosition = Vector3.zero;
            int blockLayer = LayerMask.NameToLayer("Block");
            if (blockLayer >= 0)
            {
                bodyColObj.layer = blockLayer;
            }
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

            // 重叠检测盒（必须位于 Ignore Raycast 层）
            GameObject overlapObj = new GameObject("RadarOverlapBox");
            overlapObj.transform.SetParent(rootObj.transform, false);
            overlapObj.transform.localPosition = Vector3.zero;
            overlapObj.layer = overlapLayer;
            BoxCollider overlapCol = overlapObj.AddComponent<BoxCollider>();
            overlapCol.isTrigger = true;
            overlapCol.center = new Vector3(0f, 3.60f, 0f);
            overlapCol.size = new Vector3(5.70f, 7.10f, 5.70f);
            overlapObj.AddComponent<AdvancedCollision>();

            // 挂载核心逻辑与交互组件
            PhasedArrayRadarNode node = rootObj.GetComponent<PhasedArrayRadarNode>();
            if (node == null)
            {
                node = rootObj.AddComponent<PhasedArrayRadarNode>();
            }
            node.topScannerPivot = topScannerPivot.transform;
            node.indicatorRenderer = beaconRend;
            node.localLedRenderer = localLedRend;
            node.arrayTrimRenderer = arrayTrimRend;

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
            if (interactLayer >= 0)
            {
                interactObj.layer = interactLayer;
            }
            BoxCollider interactCol = interactObj.AddComponent<BoxCollider>();
            interactCol.isTrigger = true;
            interactCol.center = new Vector3(0f, 1.75f, 0.35f);
            interactCol.size = new Vector3(4.50f, 3.30f, 4.50f);
            RaycastInteractable_Redirect redirect = interactObj.AddComponent<RaycastInteractable_Redirect>();
            redirect.SetRaycastInteractableTarget(raycast);
            node.interactTriggerObject = interactObj;

            block.onoffColliders = new Collider[] { baseCol, shelterCol, chillerLeftCol, chillerRightCol, mastCol, topCol, interactCol };
            block.blockColliders = new BoxCollider[] { baseCol, shelterCol, chillerLeftCol, chillerRightCol, mastCol, topCol };

            OccupyingComponent occ = rootObj.GetComponent<OccupyingComponent>();
            if (occ != null)
            {
                occ.FindRenderers();
            }

            if (IndustrialRaftPlugin.Log != null)
            {
                IndustrialRaftPlugin.Log.LogInfo(string.Format(
                    "[IndustrialRaft] Built PhasedArrayRadar 4x4x3 OBJ prefab (template={0}, parts={1}, renderers={2})",
                    template != null ? template.name : "none",
                    parts.Count,
                    occ != null && occ.renderers != null ? occ.renderers.Length : 0));
            }

            return block;
        }

        private static Item_Base BuildRadarTerminalItem(List<Item_Base> allItems)
        {
            Item_Base item = ScriptableObject.CreateInstance<Item_Base>();
            item.name = PluginInfo.ItemNameRadarTerminal;
            item.Initialize(PluginInfo.ItemIndexRadarTerminal, PluginInfo.ItemNameRadarTerminal, 1);

            InitDefaultEmptySettings(item);

            Sprite icon = ProceduralAssetFactory.LoadItemIcon(PluginInfo.ItemNameRadarTerminal);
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
            GameObject rootObj;
            Block block;

            if (template != null)
            {
                rootObj = UnityEngine.Object.Instantiate(template.gameObject, _prefabVault.transform);
                rootObj.name = "IR_Prefab_RadarTerminal";
                block = rootObj.GetComponent<Block>();
                StripTemplateVisuals(rootObj);
            }
            else
            {
                rootObj = new GameObject("IR_Prefab_RadarTerminal");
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

            // 高精度嵌入式 OBJ + 4 通道 Cycles 烘焙 PBR 贴图（舰桥 CIC 三联屏控制台：2.08m × 1.18m × 1.94m）
            GameObject visualRoot = new GameObject("VisualRoot");
            visualRoot.transform.SetParent(rootObj.transform, false);
            visualRoot.transform.localPosition = Vector3.zero;
            visualRoot.transform.localRotation = Quaternion.identity;

            // 混合双 UV 架构（UV0 = 512+ px/m 分材质真实 PBR 平铺 + UV1 = Cycles 接触 AO 叠加，三块屏幕保持独立 [0,1] UV0）
            Texture2D termAoOverlay = ProceduralAssetFactory.LoadBakedAoDetailTexture(
                "IndustrialRaft.Assets.radar_terminal_ao.png",
                "IR_Terminal_ContactAO_Overlay",
                0.70f);

            Material matConsoleWhite = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Terminal_ConsoleWhite", new Color(0.784f, 0.816f, 0.847f, 1f), 0.06f, 0.46f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredCeramic, 0.14f, 1409, 1.25f),
                termAoOverlay);
            Material matConsoleBlue = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Terminal_ConsoleBlue", new Color(0.118f, 0.247f, 0.400f, 1f), 0.16f, 0.54f,
                    ProceduralAssetFactory.WeatheringStyle.ChemicalTank, 0.20f, 1423, 1.30f),
                termAoOverlay);
            Material matConsoleIron = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Terminal_ConsoleGunmetal", new Color(0.14f, 0.16f, 0.19f, 1f), 0.78f, 0.54f,
                    ProceduralAssetFactory.WeatheringStyle.DarkConsole, 0.28f, 1433, 1.30f),
                termAoOverlay);
            Material matConsoleSteel = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Terminal_ConsoleSteel", new Color(0.38f, 0.41f, 0.46f, 1f), 0.88f, 0.68f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.18f, 1447, 1.40f),
                termAoOverlay);
            Material matConsoleRubber = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateSolidMaterial("IR_Terminal_ConsoleRubber", new Color(0.085f, 0.092f, 0.105f, 1f), 0.02f, 0.22f, Color.black),
                termAoOverlay);
            Material matConsoleHazard = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Terminal_ConsoleHazard", new Color(0.90f, 0.66f, 0.13f, 1f), 0.12f, 0.50f,
                    ProceduralAssetFactory.WeatheringStyle.HazardStripes, 0.24f, 1459, 1.45f),
                termAoOverlay);
            Material matConsoleCopper = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Terminal_Copper", new Color(0.82f, 0.44f, 0.20f, 1f), 0.90f, 0.70f,
                    ProceduralAssetFactory.WeatheringStyle.OxidizedCopper, 0.14f, 1471, 1.40f),
                termAoOverlay);

            Material matMainScreen = ProceduralAssetFactory.CreateSolidMaterial("IR_Terminal_MainScreen", Color.white, 0.04f, 0.88f, new Color(0.88f, 0.94f, 0.96f, 1f));
            Material matLeftScreen = ProceduralAssetFactory.CreateSolidMaterial("IR_Terminal_LeftScreen", Color.white, 0.04f, 0.86f, new Color(0.88f, 0.94f, 0.96f, 1f));
            Material matRightScreen = ProceduralAssetFactory.CreateSolidMaterial("IR_Terminal_RightScreen", Color.white, 0.04f, 0.86f, new Color(0.88f, 0.94f, 0.96f, 1f));
            Material matStatusLed = ProceduralAssetFactory.CreateSolidMaterial("IR_Terminal_StatusLed", new Color(0.14f, 0.96f, 0.80f, 1f), 0.08f, 0.90f, new Color(0.12f, 0.88f, 0.78f, 1f));
            Material matRackLed = ProceduralAssetFactory.CreateSolidMaterial("IR_Terminal_RackLed", new Color(0.14f, 0.88f, 0.96f, 1f), 0.08f, 0.86f, new Color(0.10f, 0.72f, 0.92f, 1f));
            Material matIvory = ProceduralAssetFactory.CreateSolidMaterial("IR_Terminal_Trackball", new Color(0.88f, 0.86f, 0.80f, 1f), 0.05f, 0.80f, Color.black);
            Material matBtnCyan = ProceduralAssetFactory.CreateSolidMaterial("IR_Terminal_BtnCyan", new Color(0.18f, 0.58f, 0.72f, 1f), 0.25f, 0.66f, new Color(0.08f, 0.36f, 0.48f, 1f));
            Material matBtnAmber = ProceduralAssetFactory.CreateSolidMaterial("IR_Terminal_BtnAmber", new Color(0.86f, 0.52f, 0.14f, 1f), 0.22f, 0.66f, new Color(0.42f, 0.24f, 0.06f, 1f));
            Material matBtnGreen = ProceduralAssetFactory.CreateSolidMaterial("IR_Terminal_BtnGreen", new Color(0.18f, 0.82f, 0.44f, 1f), 0.20f, 0.66f, new Color(0.12f, 0.64f, 0.32f, 1f));
            Material matBtnRed = ProceduralAssetFactory.CreateSolidMaterial("IR_Terminal_BtnRed", new Color(0.90f, 0.20f, 0.14f, 1f), 0.20f, 0.66f, new Color(0.42f, 0.08f, 0.06f, 1f));
            Material matArmCover = ProceduralAssetFactory.CreateSolidMaterial("IR_Terminal_ArmGuard", new Color(0.84f, 0.12f, 0.10f, 1f), 0.14f, 0.78f, Color.black);
            Material matCtrlDark = ProceduralAssetFactory.CreateSolidMaterial("IR_Terminal_CtrlDarkMetal", new Color(0.11f, 0.125f, 0.15f, 1f), 0.58f, 0.58f, Color.black);
            Material matCtrlSteel = ProceduralAssetFactory.CreateSolidMaterial("IR_Terminal_CtrlSteel", new Color(0.60f, 0.64f, 0.70f, 1f), 0.88f, 0.76f, Color.black);
            Material matRed = ProceduralAssetFactory.CreateSolidMaterial("IR_Terminal_TermRed", new Color(0.86f, 0.18f, 0.16f, 1f), 0.35f, 0.56f, Color.black);
            Material matBlue = ProceduralAssetFactory.CreateSolidMaterial("IR_Terminal_TermBlue", new Color(0.16f, 0.46f, 0.90f, 1f), 0.35f, 0.56f, Color.black);

            Dictionary<string, Material> matMap = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);
            matMap["Bake_ConsoleWhite"] = matConsoleWhite;
            matMap["Bake_ConsoleNavalBlue"] = matConsoleBlue;
            matMap["Bake_ConsoleGunmetal"] = matConsoleIron;
            matMap["Bake_ConsoleSteel"] = matConsoleSteel;
            matMap["Bake_ConsoleRubber"] = matConsoleRubber;
            matMap["Bake_ConsoleHazard"] = matConsoleHazard;
            matMap["Bake_Copper"] = matConsoleCopper;
            matMap["Mat_MainScopeScreen"] = matMainScreen;
            matMap["Mat_AuxScreenLeft"] = matLeftScreen;
            matMap["Mat_AuxScreenRight"] = matRightScreen;
            matMap["Mat_TerminalStatusLed"] = matStatusLed;
            matMap["Mat_TerminalRackLed"] = matRackLed;
            matMap["Mat_TrackballIvory"] = matIvory;
            matMap["Mat_CtrlBtnCyan"] = matBtnCyan;
            matMap["Mat_CtrlBtnAmber"] = matBtnAmber;
            matMap["Mat_CtrlBtnGreen"] = matBtnGreen;
            matMap["Mat_CtrlBtnRed"] = matBtnRed;
            matMap["Mat_ArmGuardRed"] = matArmCover;
            matMap["Mat_CtrlDarkMetal"] = matCtrlDark;
            matMap["Mat_CtrlSteel"] = matCtrlSteel;
            matMap["Mat_RedTerminal"] = matRed;
            matMap["Mat_BlueTerminal"] = matBlue;

            Dictionary<string, Renderer> parts = ObjMeshLoader.InstantiateParts(
                "IndustrialRaft.Assets.radar_terminal.obj",
                visualRoot.transform,
                matMap,
                matConsoleIron,
                true);

            Renderer mainScrRend = null;
            Renderer leftScrRend = null;
            Renderer rightScrRend = null;
            Renderer statusLedRend = null;
            Renderer rackLedRend = null;

            foreach (KeyValuePair<string, Renderer> kv in parts)
            {
                string partName = kv.Key;
                Renderer rend = kv.Value;
                if (rend == null) continue;

                if (partName.Equals("Terminal_MainScreen", StringComparison.OrdinalIgnoreCase)) mainScrRend = rend;
                else if (partName.Equals("Terminal_LeftScreen", StringComparison.OrdinalIgnoreCase)) leftScrRend = rend;
                else if (partName.Equals("Terminal_RightScreen", StringComparison.OrdinalIgnoreCase)) rightScrRend = rend;
                else if (partName.Equals("Terminal_StatusLed", StringComparison.OrdinalIgnoreCase)) statusLedRend = rend;
                else if (partName.Equals("Terminal_RackLeds", StringComparison.OrdinalIgnoreCase)) rackLedRend = rend;
            }

            // 精细化多盒实体碰撞体（Block 层：收紧退让按钮区与屏幕表面，绝不遮挡射线操控）
            GameObject bodyColObj = new GameObject("TerminalBodyCollider");
            bodyColObj.transform.SetParent(rootObj.transform, false);
            bodyColObj.transform.localPosition = Vector3.zero;
            int blockLayer = LayerMask.NameToLayer("Block");
            if (blockLayer >= 0)
            {
                bodyColObj.layer = blockLayer;
            }
            BoxCollider baseCol = bodyColObj.AddComponent<BoxCollider>();
            baseCol.center = new Vector3(0f, 0.45f, -0.02f);
            baseCol.size = new Vector3(2.04f, 0.90f, 1.00f);

            BoxCollider deskCol = bodyColObj.AddComponent<BoxCollider>();
            deskCol.center = new Vector3(0f, 0.96f, 0.12f);
            deskCol.size = new Vector3(2.06f, 0.12f, 1.02f);

            BoxCollider hoodCol = bodyColObj.AddComponent<BoxCollider>();
            hoodCol.center = new Vector3(0f, 1.48f, -0.26f);
            hoodCol.size = new Vector3(2.02f, 0.82f, 0.44f);

            // 重叠检测盒（必须位于 Ignore Raycast 层）
            GameObject overlapObj = new GameObject("TerminalOverlapBox");
            overlapObj.transform.SetParent(rootObj.transform, false);
            overlapObj.transform.localPosition = Vector3.zero;
            overlapObj.layer = overlapLayer;
            BoxCollider overlapCol = overlapObj.AddComponent<BoxCollider>();
            overlapCol.isTrigger = true;
            overlapCol.center = new Vector3(0f, 0.98f, 0.02f);
            overlapCol.size = new Vector3(1.98f, 1.90f, 1.06f);
            overlapObj.AddComponent<AdvancedCollision>();

            // 挂载核心逻辑组件
            RadarTerminalNode node = rootObj.GetComponent<RadarTerminalNode>();
            if (node == null)
            {
                node = rootObj.AddComponent<RadarTerminalNode>();
            }
            node.mainScreenRenderer = mainScrRend;
            node.leftScreenRenderer = leftScrRend;
            node.rightScreenRenderer = rightScrRend;
            node.statusLedRenderer = statusLedRend;
            node.rackLedsRenderer = rackLedRend;

            RaycastInteractable raycast = rootObj.GetComponent<RaycastInteractable>();
            if (raycast == null)
            {
                raycast = rootObj.AddComponent<RaycastInteractable>();
            }
            raycast.InitRaycastables();

            int interactLayer = LayerMask.NameToLayer("RaycastInteractable");

            // 仅在下部机柜区保留兜底状态提示区（避免吞噬上方 22 个实体按钮与主 PPI 屏的射线）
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

            List<Collider> allOnoffColliders = new List<Collider>();
            allOnoffColliders.Add(baseCol);
            allOnoffColliders.Add(deskCol);
            allOnoffColliders.Add(hoodCol);
            allOnoffColliders.Add(interactCol);

            // 按 radar_terminal_instruments.txt 为 22 组军用实体控件创建独立动画枢轴与无遮挡交互碰撞体
            List<RadarTerminalNode.ControlManifestEntry> manifest = RadarTerminalNode.ParseControlManifest();
            for (int i = 0; i < manifest.Count; i++)
            {
                RadarTerminalNode.ControlManifestEntry entry = manifest[i];

                GameObject pivotObj = new GameObject("CtrlPivot_" + entry.ControlId);
                pivotObj.transform.SetParent(visualRoot.transform, false);
                pivotObj.transform.localPosition = entry.LocalPivot;
                pivotObj.transform.localRotation = Quaternion.identity;

                Renderer partRend;
                if (parts.TryGetValue(entry.PartName, out partRend) && partRend != null)
                {
                    partRend.transform.SetParent(pivotObj.transform, false);
                    partRend.transform.localPosition = -entry.LocalPivot;
                    partRend.transform.localRotation = Quaternion.identity;
                }

                // 若该控件拥有独立的深色金属键帽壳体 / 旋钮滚花主体 / 护罩金属铰链，一并挂载至同一运动枢轴
                Renderer bodyRend;
                if (parts.TryGetValue("CtrlBody_" + entry.PartName, out bodyRend) && bodyRend != null)
                {
                    bodyRend.transform.SetParent(pivotObj.transform, false);
                    bodyRend.transform.localPosition = -entry.LocalPivot;
                    bodyRend.transform.localRotation = Quaternion.identity;
                }

                // 内部保险拨杆仅随武器保险护罩联动动画，不生成独立碰撞体以免遮挡 ArmGuard 交互
                if (entry.ControlId == "ArmToggleLever")
                {
                    continue;
                }

                // 独立射线交互盒（外推微凸，确保先于任何实体盒命中准星）
                GameObject ctrlHitObj = new GameObject("CtrlInteract_" + entry.ControlId);
                ctrlHitObj.transform.SetParent(rootObj.transform, false);
                Vector3 hitOffset = entry.LocalPivot.y < 1.20f
                    ? new Vector3(0f, 0.028f, 0.012f)
                    : (-entry.LocalAxis * 0.036f);
                // 武器保险护罩枢轴在后铰链，交互盒覆盖护罩闭合与向上掀开后的整个操控空间
                if (entry.ControlId == "ArmGuard")
                {
                    hitOffset = new Vector3(0f, 0.052f, 0.048f);
                }
                ctrlHitObj.transform.localPosition = entry.LocalPivot + hitOffset;
                ctrlHitObj.transform.localRotation = Quaternion.identity;
                if (interactLayer >= 0) ctrlHitObj.layer = interactLayer;

                BoxCollider cBox = ctrlHitObj.AddComponent<BoxCollider>();
                cBox.isTrigger = true;
                cBox.center = Vector3.zero;
                cBox.size = entry.ColliderSize;

                RadarTerminalControlNode ctrlNode = ctrlHitObj.AddComponent<RadarTerminalControlNode>();
                ctrlNode.controlId = entry.ControlId;
                ctrlNode.ownerTerminal = node;

                RaycastInteractable ctrlRay = ctrlHitObj.AddComponent<RaycastInteractable>();
                ctrlRay.InitRaycastables();

                allOnoffColliders.Add(cBox);
            }

            // 中央主 PPI 雷达显示屏直点交互盒（对准屏幕直接按 E 锁定生物光点或标记炮击坐标！）
            GameObject ppiHitObj = new GameObject("CtrlInteract_PpiScreen");
            ppiHitObj.transform.SetParent(rootObj.transform, false);
            ppiHitObj.transform.localPosition = new Vector3(0f, 1.46f, 0.004f);
            ppiHitObj.transform.localRotation = Quaternion.Euler(-10f, 0f, 0f);
            if (interactLayer >= 0) ppiHitObj.layer = interactLayer;

            BoxCollider ppiBox = ppiHitObj.AddComponent<BoxCollider>();
            ppiBox.isTrigger = true;
            ppiBox.center = Vector3.zero;
            ppiBox.size = new Vector3(0.62f, 0.52f, 0.065f);

            RadarTerminalControlNode ppiNode = ppiHitObj.AddComponent<RadarTerminalControlNode>();
            ppiNode.controlId = "PpiScreen";
            ppiNode.ownerTerminal = node;

            RaycastInteractable ppiRay = ppiHitObj.AddComponent<RaycastInteractable>();
            ppiRay.InitRaycastables();
            allOnoffColliders.Add(ppiBox);

            // 左副屏直点交互盒（按 E 快速轮换 NAV / GRID / SHIP 页面）
            GameObject leftScrHitObj = new GameObject("CtrlInteract_LeftScreen");
            leftScrHitObj.transform.SetParent(rootObj.transform, false);
            leftScrHitObj.transform.localPosition = new Vector3(0.670f, 1.46f, 0.080f);
            leftScrHitObj.transform.localRotation = Quaternion.Euler(-10f, -18f, 0f);
            if (interactLayer >= 0) leftScrHitObj.layer = interactLayer;

            BoxCollider leftScrBox = leftScrHitObj.AddComponent<BoxCollider>();
            leftScrBox.isTrigger = true;
            leftScrBox.center = Vector3.zero;
            leftScrBox.size = new Vector3(0.38f, 0.44f, 0.060f);

            RadarTerminalControlNode leftScrNode = leftScrHitObj.AddComponent<RadarTerminalControlNode>();
            leftScrNode.controlId = "LeftScreen";
            leftScrNode.ownerTerminal = node;

            RaycastInteractable leftScrRay = leftScrHitObj.AddComponent<RaycastInteractable>();
            leftScrRay.InitRaycastables();
            allOnoffColliders.Add(leftScrBox);

            // 右副屏直点交互盒（BIO 页直点某一行生物立即锁定，FIRE/GUNS 页直点某门阳离子炮选中/Shift+E 开关电源！）
            GameObject rightScrHitObj = new GameObject("CtrlInteract_RightScreen");
            rightScrHitObj.transform.SetParent(rootObj.transform, false);
            rightScrHitObj.transform.localPosition = new Vector3(-0.670f, 1.46f, 0.080f);
            rightScrHitObj.transform.localRotation = Quaternion.Euler(-10f, 18f, 0f);
            if (interactLayer >= 0) rightScrHitObj.layer = interactLayer;

            BoxCollider rightScrBox = rightScrHitObj.AddComponent<BoxCollider>();
            rightScrBox.isTrigger = true;
            rightScrBox.center = Vector3.zero;
            rightScrBox.size = new Vector3(0.38f, 0.44f, 0.060f);

            RadarTerminalControlNode rightScrNode = rightScrHitObj.AddComponent<RadarTerminalControlNode>();
            rightScrNode.controlId = "RightScreen";
            rightScrNode.ownerTerminal = node;

            RaycastInteractable rightScrRay = rightScrHitObj.AddComponent<RaycastInteractable>();
            rightScrRay.InitRaycastables();
            allOnoffColliders.Add(rightScrBox);

            block.onoffColliders = allOnoffColliders.ToArray();
            block.blockColliders = new BoxCollider[] { baseCol, deskCol, hoodCol };

            OccupyingComponent occ = rootObj.GetComponent<OccupyingComponent>();
            if (occ != null)
            {
                occ.FindRenderers();
            }

            if (IndustrialRaftPlugin.Log != null)
            {
                IndustrialRaftPlugin.Log.LogInfo(string.Format(
                    "[IndustrialRaft] Built RadarTerminal CIC console OBJ prefab (template={0}, parts={1}, renderers={2})",
                    template != null ? template.name : "none",
                    parts.Count,
                    occ != null && occ.renderers != null ? occ.renderers.Length : 0));
            }

            return block;
        }
    }
}
