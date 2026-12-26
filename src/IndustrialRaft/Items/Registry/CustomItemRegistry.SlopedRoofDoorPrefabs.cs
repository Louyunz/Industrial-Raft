using System.Collections.Generic;
using IndustrialRaft.Compat;
using IndustrialRaft.Core;
using IndustrialRaft.Machines.Architecture;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Items
{
    public static partial class CustomItemRegistry
    {
        private static bool _loggedRoofTemplateSummary;

        private static readonly string[] StraightRoofItemNames = new string[]
        {
            "Block_Roof_Straight_Wood",
            "Block_Roof_Straight_Thatch",
            "Block_Roof_Straight"
        };

        private static List<Block> FindWoodenRoofTemplatePrefabs(List<Item_Base> allItems, out Item_Base templateItem)
        {
            templateItem = null;
            List<Block> retained = new List<Block>();
            if (allItems == null)
            {
                return retained;
            }

            for (int i = 0; i < StraightRoofItemNames.Length; i++)
            {
                Item_Base candidate = FindVanillaItem(allItems, StraightRoofItemNames[i]);
                if (candidate != null && candidate.settings_buildable != null && candidate.settings_buildable.HasBuildablePrefabs)
                {
                    Block[] prefabs = candidate.settings_buildable.GetBlockPrefabs();
                    if (prefabs == null || prefabs.Length == 0)
                    {
                        continue;
                    }

                    templateItem = candidate;
                    Block firstValid = null;
                    List<string> logParts = new List<string>();
                    for (int p = 0; p < prefabs.Length; p++)
                    {
                        Block src = prefabs[p];
                        if (src == null)
                        {
                            continue;
                        }
                        if (firstValid == null)
                        {
                            firstValid = src;
                        }
                        logParts.Add(string.Format(
                            "{0}(dps={1},snaps={2},forceRot={3},axis={4},pivot={5},colPref={6},stable={7})",
                            src.name,
                            src.dpsType,
                            src.snapsToQuads,
                            src.forceRotationToQuadDirection,
                            src.perpendicularAxis,
                            src.pivotOffset,
                            src.colliderPrefab != null,
                            src.stableComponent != null));

                        if (src.dpsType != DPS.RoofStraight45 && src.dpsType != DPS.RoofStraight45Inv)
                        {
                            retained.Add(src);
                        }
                    }

                    if (retained.Count == 0 && firstValid != null)
                    {
                        retained.Add(firstValid);
                    }

                    if (!_loggedRoofTemplateSummary)
                    {
                        _loggedRoofTemplateSummary = true;
                        ModLog.Info(string.Format(
                            "[IndustrialRaft] Roof template '{0}' prefabs={1}, retained={2}: {3}",
                            candidate.UniqueName,
                            prefabs.Length,
                            retained.Count,
                            string.Join("; ", logParts.ToArray())));
                    }
                    break;
                }
            }

            return retained;
        }

        private static Item_Base BuildSlopedRoofDoorItem(List<Item_Base> allItems)
        {
            return BuildSlopedRoofDoorVariant(
                allItems,
                PluginInfo.ItemIndexSlopedRoofDoor,
                PluginInfo.ItemNameSlopedRoofDoor,
                false);
        }

        private static Item_Base BuildSlopedRoofDoorTallItem(List<Item_Base> allItems)
        {
            return BuildSlopedRoofDoorVariant(
                allItems,
                PluginInfo.ItemIndexSlopedRoofDoorTall,
                PluginInfo.ItemNameSlopedRoofDoorTall,
                true);
        }

        private static Item_Base BuildSlopedRoofDoorVariant(
            List<Item_Base> allItems,
            int uniqueIndex,
            string uniqueName,
            bool isTall)
        {
            Item_Base item = ScriptableObject.CreateInstance<Item_Base>();
            item.name = uniqueName;
            item.Initialize(uniqueIndex, uniqueName, 1);

            InitDefaultEmptySettings(item);

            Sprite icon = RuntimeServices.VisualDecorator.LoadItemIcon(uniqueName);
            item.settings_Inventory = new ItemInstance_Inventory(
                icon,
                isTall ? "IR/Block/SlopedRoofDoorTall" : "IR/Block/SlopedRoofDoor",
                ResolveConfiguredStackSize(uniqueName));
            item.settings_Inventory.DisplayName = isTall ? "斜甲板双开门" : "矮斜甲板双开门";
            item.settings_Inventory.Description = isTall
                ? "两块木质屋顶整层高度的斜甲板对开门，与原版木质屋顶斜率完全一致，一步封堵斜甲板船体缺口并可直立通行"
                : "单块木质屋顶高度的斜甲板对开门，与原版木质屋顶斜率完全一致，闭合时可无缝融入斜甲板并支持行走";

            for (int i = 0; i < StraightRoofItemNames.Length; i++)
            {
                Item_Base roofItem = FindVanillaItem(allItems, StraightRoofItemNames[i]);
                if (roofItem != null)
                {
                    RegisterPlacementTemplate(item.UniqueIndex, roofItem);
                }
            }

            Item_Base templateItem;
            List<Block> templatePrefabs = FindWoodenRoofTemplatePrefabs(allItems, out templateItem);
            if (templatePrefabs.Count == 0)
            {
                ModLog.Warning("[IndustrialRaft] Wooden roof template (Block_Roof_Straight_Wood) not found; sloped roof door '" + uniqueName + "' skipped prefab wiring.");
                item.settings_buildable = new ItemInstance_Buildable(null, false, false, false);
                item.settings_recipe = BuildHammerRecipe(allItems, uniqueName);
                return item;
            }

            List<Block> builtPrefabs = new List<Block>(templatePrefabs.Count);
            for (int i = 0; i < templatePrefabs.Count; i++)
            {
                builtPrefabs.Add(CreateSlopedRoofDoorPrefab(templatePrefabs[i], item, allItems, isTall));
            }

            // 建筑锤结构构件：placeable = false；保留所有非 45° DPS 变体预制体以匹配全部屋顶/甲板吸附面
            ItemInstance_Buildable buildable = new ItemInstance_Buildable(builtPrefabs[0], false, false, false);
            if (builtPrefabs.Count > 1 && GameReflection.BuildableBlockPrefabs != null)
            {
                GameReflection.BuildableBlockPrefabs.SetValue(buildable, builtPrefabs.ToArray());
            }
            item.settings_buildable = buildable;
            item.settings_recipe = BuildHammerRecipe(allItems, uniqueName);
            return item;
        }

        private static GameObject CreateTallRoofColliderPrefab(GameObject singleRoofColliderPrefab)
        {
            if (singleRoofColliderPrefab == null)
            {
                return null;
            }

            GameObject tallRoot = UnityEngine.Object.Instantiate(singleRoofColliderPrefab, _prefabVault.transform);
            tallRoot.name = "IR_ColliderPrefab_SlopedRoofDoorTall";
            tallRoot.SetActive(false);

            // 下半段：移除内部顶缝的 BlockQuad（z > 1.25 且居中）
            BlockQuad[] baseQuads = tallRoot.GetComponentsInChildren<BlockQuad>(true);
            for (int i = 0; i < baseQuads.Length; i++)
            {
                BlockQuad q = baseQuads[i];
                if (q == null) continue;
                Vector3 lp = tallRoot.transform.InverseTransformPoint(q.transform.position);
                if (lp.z > 1.25f && Mathf.Abs(lp.x) < 0.50f)
                {
                    UnityEngine.Object.DestroyImmediate(q.gameObject);
                }
            }

            // 上半段克隆并沿屋顶坡度平移 (0, +1.21, +1.50)，剥离稳定性组件与内部底缝 BlockQuad
            GameObject upperClone = UnityEngine.Object.Instantiate(singleRoofColliderPrefab, tallRoot.transform);
            upperClone.name = "UpperRoofQuads";
            upperClone.transform.localPosition = new Vector3(0f, SlopedRoofDoorLogic.SingleRiseY, SlopedRoofDoorLogic.SingleRunZ);
            upperClone.transform.localRotation = Quaternion.identity;
            upperClone.transform.localScale = Vector3.one;
            upperClone.SetActive(true);

            StableComponent[] upperStables = upperClone.GetComponentsInChildren<StableComponent>(true);
            for (int i = 0; i < upperStables.Length; i++)
            {
                if (upperStables[i] != null) UnityEngine.Object.DestroyImmediate(upperStables[i]);
            }
            GizmoBox[] upperGizmos = upperClone.GetComponentsInChildren<GizmoBox>(true);
            for (int i = 0; i < upperGizmos.Length; i++)
            {
                if (upperGizmos[i] != null) UnityEngine.Object.DestroyImmediate(upperGizmos[i]);
            }

            BlockQuad[] upperQuads = upperClone.GetComponentsInChildren<BlockQuad>(true);
            for (int i = 0; i < upperQuads.Length; i++)
            {
                BlockQuad q = upperQuads[i];
                if (q == null) continue;
                Vector3 lp = upperClone.transform.InverseTransformPoint(q.transform.position);
                if (lp.z < 0.25f && Mathf.Abs(lp.x) < 0.50f)
                {
                    UnityEngine.Object.DestroyImmediate(q.gameObject);
                }
            }

            return tallRoot;
        }

        private static Block CreateSlopedRoofDoorPrefab(
            Block templatePrefab,
            Item_Base item,
            List<Item_Base> allItems,
            bool isTall)
        {
            string prefabName = isTall ? "IR_Prefab_SlopedRoofDoorTall" : "IR_Prefab_SlopedRoofDoor";
            GameObject rootObj = UnityEngine.Object.Instantiate(templatePrefab.gameObject, _prefabVault.transform);
            rootObj.name = prefabName;
            Block block = rootObj.GetComponent<Block>();
            StripTemplateVisuals(rootObj);

            int overlapLayer;
            StripTemplateColliders(rootObj, block, out overlapLayer);

            RaycastInteractable[] oldRootRays = rootObj.GetComponents<RaycastInteractable>();
            for (int i = 0; i < oldRootRays.Length; i++)
            {
                if (oldRootRays[i] != null) UnityEngine.Object.DestroyImmediate(oldRootRays[i]);
            }
            RaycastInteractable_Redirect[] oldRootRedirs = rootObj.GetComponents<RaycastInteractable_Redirect>();
            for (int i = 0; i < oldRootRedirs.Length; i++)
            {
                if (oldRootRedirs[i] != null) UnityEngine.Object.DestroyImmediate(oldRootRedirs[i]);
            }

            // 保留原版木质屋顶结构建造属性与 DPS 类型（严禁覆盖为 DPS.Default）
            block.buildableItem = item;
            block.itemToReturnOnDestroy = null;
            block.networkType = NetworkType.None;
            block.networkedBehaviour = null;
            block.networkedIDBehaviour = null;
            block.dpsType = templatePrefab.dpsType;
            block.snapsToQuads = templatePrefab.snapsToQuads;
            block.isRotateable = templatePrefab.isRotateable;
            block.canRotateFreely = templatePrefab.canRotateFreely;
            block.forceRotationToQuadDirection = templatePrefab.forceRotationToQuadDirection;
            block.perpendicularAxis = templatePrefab.perpendicularAxis;
            block.rotateAmount = templatePrefab.rotateAmount;
            block.snapRotateAmount = templatePrefab.snapRotateAmount;
            block.pivotOffset = templatePrefab.pivotOffset;
            block.flipPivot = templatePrefab.flipPivot;
            block.blockCollisionMask = templatePrefab.blockCollisionMask;
            block.canBeRemoved = true;

            // ColliderPrefab（用于 BlockQuad 吸附邻居屋顶与稳定性检测）
            if (isTall)
            {
                block.colliderPrefab = CreateTallRoofColliderPrefab(templatePrefab.colliderPrefab);
            }
            else
            {
                block.colliderPrefab = templatePrefab.colliderPrefab;
            }

            float L = isTall ? SlopedRoofDoorLogic.TallRampLength : SlopedRoofDoorLogic.SingleRampLength;
            Quaternion slopeRot = Quaternion.LookRotation(
                new Vector3(0f, SlopedRoofDoorLogic.SingleRiseY, SlopedRoofDoorLogic.SingleRunZ),
                new Vector3(0f, SlopedRoofDoorLogic.SingleRunZ, -SlopedRoofDoorLogic.SingleRiseY));

            // 静态门框实体碰撞体（仅此 4 块进入 block.blockColliders，供 BlockCollisionConsolidator 安全烘焙）
            GameObject frameColRoot = new GameObject("FrameColliders");
            frameColRoot.transform.SetParent(rootObj.transform, false);
            frameColRoot.transform.localPosition = Vector3.zero;
            frameColRoot.transform.localRotation = slopeRot;

            BoxCollider leftRailCol = AddSolidBoxCollider(
                frameColRoot.transform, "FrameLeftRailCol",
                new Vector3(-0.705f, -0.01f, L * 0.5f),
                new Vector3(0.09f, 0.15f, L));
            BoxCollider rightRailCol = AddSolidBoxCollider(
                frameColRoot.transform, "FrameRightRailCol",
                new Vector3(0.705f, -0.01f, L * 0.5f),
                new Vector3(0.09f, 0.15f, L));
            BoxCollider botSillCol = AddSolidBoxCollider(
                frameColRoot.transform, "FrameBottomSillCol",
                new Vector3(0f, -0.01f, 0.035f),
                new Vector3(1.32f, 0.07f, 0.07f));
            BoxCollider topLintelCol = AddSolidBoxCollider(
                frameColRoot.transform, "FrameTopLintelCol",
                new Vector3(0f, -0.005f, L - 0.052f),
                new Vector3(1.32f, 0.13f, 0.105f));

            // 左右铰链枢轴与活动门扇碰撞体（严禁进入 block.blockColliders，仅放 onoffColliders！）
            float lhx, lhy, lhz, rhx, rhy, rhz;
            SlopedRoofDoorLogic.SlopedToLocal(-SlopedRoofDoorLogic.HingeX, 0f, SlopedRoofDoorLogic.HingeNormalOffset, out lhx, out lhy, out lhz);
            SlopedRoofDoorLogic.SlopedToLocal(SlopedRoofDoorLogic.HingeX, 0f, SlopedRoofDoorLogic.HingeNormalOffset, out rhx, out rhy, out rhz);

            GameObject leftPivot = new GameObject("LeftHingePivot");
            leftPivot.transform.SetParent(rootObj.transform, false);
            leftPivot.transform.localPosition = new Vector3(lhx, lhy, lhz);
            leftPivot.transform.localRotation = slopeRot;

            GameObject rightPivot = new GameObject("RightHingePivot");
            rightPivot.transform.SetParent(rootObj.transform, false);
            rightPivot.transform.localPosition = new Vector3(rhx, rhy, rhz);
            rightPivot.transform.localRotation = slopeRot;

            float leafColLen = L - 0.19f;
            float leafColCenterZ = 0.08f + leafColLen * 0.5f;
            BoxCollider leftLeafCol = AddSolidBoxCollider(
                leftPivot.transform, "LeftLeafCol",
                new Vector3(0.329f, -0.025f, leafColCenterZ),
                new Vector3(0.654f, 0.095f, leafColLen));
            BoxCollider rightLeafCol = AddSolidBoxCollider(
                rightPivot.transform, "RightLeafCol",
                new Vector3(-0.329f, -0.025f, leafColCenterZ),
                new Vector3(0.654f, 0.095f, leafColLen));

            // 放置重叠检测盒（Ignore Raycast 层 Trigger，内缩 15cm 防止与相邻屋顶/地基误冲突）
            GameObject overlapRoot = new GameObject("SlopedOverlapBoxes");
            overlapRoot.transform.SetParent(rootObj.transform, false);
            overlapRoot.transform.localPosition = Vector3.zero;
            overlapRoot.transform.localRotation = slopeRot;

            AddOverlapBox(
                overlapRoot.transform, "OverlapBox_Lower", overlapLayer,
                new Vector3(0f, 0.02f, 0.96f),
                new Vector3(1.18f, 0.08f, 1.54f));
            if (isTall)
            {
                AddOverlapBox(
                    overlapRoot.transform, "OverlapBox_Upper", overlapLayer,
                    new Vector3(0f, 0.02f, 2.89f),
                    new Vector3(1.18f, 0.08f, 1.54f));
            }

            // 视觉根节点
            GameObject visualRoot = new GameObject("VisualRoot");
            visualRoot.transform.SetParent(rootObj.transform, false);
            visualRoot.transform.localPosition = Vector3.zero;
            visualRoot.transform.localRotation = Quaternion.identity;

            // 运行时逻辑节点
            SlopedRoofDoorNode doorNode = rootObj.AddComponent<SlopedRoofDoorNode>();
            doorNode.isTallVariant = isTall;

            // 交互区（挂于斜坡容器中，按 E 开关）
            GameObject interactContainer = new GameObject("SlopedInteractRoot");
            interactContainer.transform.SetParent(rootObj.transform, false);
            interactContainer.transform.localPosition = Vector3.zero;
            interactContainer.transform.localRotation = slopeRot;

            SlopedRoofDoorInteractZone zone;
            GameObject zoneObj = CreateInteractZone<SlopedRoofDoorInteractZone>(
                interactContainer.transform,
                "SlopedRoofDoorInteractZone",
                new Vector3(0f, 0.02f, L * 0.5f),
                new Vector3(1.36f, 0.24f, L - 0.08f),
                out zone);
            zone.ownerNode = doorNode;

            // 先执行客户端视觉装饰（加载 OBJ/AO 并将 LeftLeaf_/RightLeaf_ 挂到铰链枢轴下），再收口 Block 碰撞数组与渲染器
            RuntimeServices.VisualDecorator.DecoratePrefab(item.UniqueIndex, rootObj, allItems);

            BoxCollider[] frameSolidCols = new BoxCollider[] { leftRailCol, rightRailCol, botSillCol, topLintelCol };
            Collider[] onOffCols = new Collider[]
            {
                leftRailCol, rightRailCol, botSillCol, topLintelCol,
                leftLeafCol, rightLeafCol,
                zoneObj.GetComponent<BoxCollider>()
            };
            FinalizePlaceableBlockPrefab(block, frameSolidCols, onOffCols);
            return block;
        }
    }
}
