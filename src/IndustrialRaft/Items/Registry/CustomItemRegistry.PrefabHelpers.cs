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
        private static void StripTemplateVisuals(GameObject rootObj)
        {
            // 移除根节点上原有 MeshRenderer / MeshFilter，保留 Block 与框架组件
            MeshRenderer rootMr = rootObj.GetComponent<MeshRenderer>();
            if (rootMr != null)
            {
                UnityEngine.Object.DestroyImmediate(rootMr);
            }
            MeshFilter rootMf = rootObj.GetComponent<MeshFilter>();
            if (rootMf != null)
            {
                UnityEngine.Object.DestroyImmediate(rootMf);
            }

            // 保留挂有 AdvancedCollision / StableComponent / GizmoBox 的子节点（稳定性检测依赖 GizmoBox），清理其余旧模型子节点
            List<GameObject> toDestroy = new List<GameObject>();
            for (int i = 0; i < rootObj.transform.childCount; i++)
            {
                Transform child = rootObj.transform.GetChild(i);
                bool keepChild = child.GetComponentInChildren<AdvancedCollision>(true) != null
                    || child.GetComponentInChildren<StableComponent>(true) != null
                    || child.GetComponentInChildren<GizmoBox>(true) != null;

                if (!keepChild)
                {
                    toDestroy.Add(child.gameObject);
                }
                else
                {
                    // 如果保留节点本身带有渲染器，移除渲染器但保留碰撞/稳定性组件
                    Renderer[] childRends = child.GetComponentsInChildren<Renderer>(true);
                    for (int r = 0; r < childRends.Length; r++)
                    {
                        UnityEngine.Object.DestroyImmediate(childRends[r]);
                    }
                    MeshFilter[] childFilters = child.GetComponentsInChildren<MeshFilter>(true);
                    for (int f = 0; f < childFilters.Length; f++)
                    {
                        UnityEngine.Object.DestroyImmediate(childFilters[f]);
                    }
                }
            }

            for (int i = 0; i < toDestroy.Count; i++)
            {
                UnityEngine.Object.DestroyImmediate(toDestroy[i]);
            }
        }

        /// <summary>
        /// 彻底清除原版模板（如小方桌）残留的所有 Collider 与 AdvancedCollision，
        /// 避免出现看不见的超高碰撞盒托起掉落物或误触发 X 移除提示。
        /// </summary>
        private static void StripTemplateColliders(GameObject rootObj, Block block, out int overlapLayer)
        {
            // 放置重叠检测盒（AdvancedCollision）必须放在 Ignore Raycast 层（Layer 2）：
            // AdvancedCollision.IsOverlapping 仅读取 BoxCollider 几何范围执行 OverlapBox，不依赖自身所在层；
            // 若放在 Block 层，其巨型 Trigger 会拦截 Raft 的交互射线，导致机器内部/凹陷处的所有控制台按钮无法触发。
            int ignoreRayLayer = LayerMask.NameToLayer("Ignore Raycast");
            overlapLayer = ignoreRayLayer >= 0 ? ignoreRayLayer : 2;

            AdvancedCollision[] oldOverlaps = rootObj.GetComponentsInChildren<AdvancedCollision>(true);
            for (int i = 0; i < oldOverlaps.Length; i++)
            {
                if (oldOverlaps[i] != null)
                {
                    UnityEngine.Object.DestroyImmediate(oldOverlaps[i]);
                }
            }

            Collider[] oldColliders = rootObj.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < oldColliders.Length; i++)
            {
                if (oldColliders[i] != null)
                {
                    UnityEngine.Object.DestroyImmediate(oldColliders[i]);
                }
            }

            if (block != null)
            {
                block.onoffColliders = new Collider[0];
                block.blockColliders = new BoxCollider[0];
            }
        }

        /// <summary>
        /// 若原版模板原本把 StableComponent 放在 colliderPrefab 里，置空 colliderPrefab 前补一个贴底 GizmoBox，
        /// 保证放置与拆地基时的稳定性检测依然正常。
        /// </summary>
        private static void EnsureFallbackStability(GameObject rootObj, Block block, Transform surfaceFrame)
        {
            if (rootObj == null || block == null)
            {
                return;
            }

            StableComponent existing = rootObj.GetComponentInChildren<StableComponent>(true);
            if (existing != null && existing.requiredGizmoColliders != null && existing.requiredGizmoColliders.Length > 0)
            {
                bool hasValidGizmo = false;
                for (int i = 0; i < existing.requiredGizmoColliders.Length; i++)
                {
                    if (existing.requiredGizmoColliders[i] != null)
                    {
                        hasValidGizmo = true;
                        break;
                    }
                }
                if (hasValidGizmo)
                {
                    block.stableComponent = existing;
                    return;
                }
            }

            if (existing == null)
            {
                existing = rootObj.AddComponent<StableComponent>();
            }

            GameObject gizmoObj = new GameObject("FallbackStableGizmo");
            gizmoObj.transform.SetParent(surfaceFrame != null ? surfaceFrame : rootObj.transform, false);
            gizmoObj.transform.localPosition = new Vector3(0f, -0.05f, 0f);
            gizmoObj.transform.localRotation = Quaternion.identity;

            GizmoBox gizmo = gizmoObj.AddComponent<GizmoBox>();
            gizmo.size = new Vector3(0.22f, 0.12f, 0.22f);

            existing.requireAll = true;
            existing.requiredHitCount = 1;
            existing.requiredGizmoColliders = new GizmoBox[] { gizmo };
            block.stableComponent = existing;
        }

        /// <summary>
        /// 标准化可放置建筑 Prefab 构建上下文，封装模板克隆/剥离、Block 通用参数、VisualRoot 与重叠层信息。
        /// </summary>
        internal struct PlaceableBlockPrefabContext
        {
            public GameObject RootObj;
            public Block Block;
            public GameObject VisualRoot;
            public int OverlapLayer;
        }

        /// <summary>
        /// 一键创建已清理原版残留视觉与碰撞体的可放置 Block 预制体骨架：
        /// 新建工业建筑时只需 ~15 行即可完成骨架、碰撞盒、稳定盒与交互区装配。
        /// </summary>
        internal static PlaceableBlockPrefabContext CreateBasePlaceableBlockPrefab(
            Block template,
            Item_Base item,
            string prefabName,
            DPS dpsType,
            bool isRotateable,
            bool forceRotationToQuadDirection,
            Axis perpendicularAxis,
            bool useFallbackFloorStability)
        {
            GameObject rootObj;
            Block block;

            if (template != null)
            {
                rootObj = UnityEngine.Object.Instantiate(template.gameObject, _prefabVault.transform);
                rootObj.name = prefabName;
                block = rootObj.GetComponent<Block>();
                StripTemplateVisuals(rootObj);
            }
            else
            {
                rootObj = new GameObject(prefabName);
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
            block.isRotateable = isRotateable;
            block.canRotateFreely = false;
            block.forceRotationToQuadDirection = forceRotationToQuadDirection;
            block.perpendicularAxis = perpendicularAxis;
            block.rotateAmount = 90f;
            block.snapRotateAmount = 90f;
            block.dpsType = dpsType;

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
            if (useFallbackFloorStability)
            {
                EnsureFallbackStability(rootObj, block, rootObj.transform);
            }
            block.colliderPrefab = null;

            GameObject visualRoot = new GameObject("VisualRoot");
            visualRoot.transform.SetParent(rootObj.transform, false);

            PlaceableBlockPrefabContext ctx;
            ctx.RootObj = rootObj;
            ctx.Block = block;
            ctx.VisualRoot = visualRoot;
            ctx.OverlapLayer = overlapLayer;
            return ctx;
        }

        internal static BoxCollider AddSolidBoxCollider(Transform parent, string name, Vector3 center, Vector3 size)
        {
            GameObject colObj = new GameObject(name);
            colObj.transform.SetParent(parent, false);
            int blockLayer = LayerMask.NameToLayer("Block");
            if (blockLayer >= 0) colObj.layer = blockLayer;
            BoxCollider col = colObj.AddComponent<BoxCollider>();
            col.center = center;
            col.size = size;
            return col;
        }

        internal static BoxCollider AddOverlapBox(Transform parent, string name, int overlapLayer, Vector3 center, Vector3 size)
        {
            GameObject overlapObj = new GameObject(name);
            overlapObj.transform.SetParent(parent, false);
            overlapObj.layer = overlapLayer;
            BoxCollider overlapCol = overlapObj.AddComponent<BoxCollider>();
            overlapCol.isTrigger = true;
            overlapCol.center = center;
            overlapCol.size = size;
            overlapObj.AddComponent<AdvancedCollision>();
            return overlapCol;
        }

        internal static void ConfigureStabilityGizmo(GameObject rootObj, Block block, string gizmoName, Vector3 localPos, Vector3 size)
        {
            if (rootObj == null || block == null) return;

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

            GameObject gizmoObj = new GameObject(gizmoName);
            gizmoObj.transform.SetParent(rootObj.transform, false);
            gizmoObj.transform.localPosition = localPos;
            gizmoObj.transform.localRotation = Quaternion.identity;

            GizmoBox gizmo = gizmoObj.AddComponent<GizmoBox>();
            gizmo.size = size;

            stable.requireAll = true;
            stable.requiredHitCount = 1;
            stable.requiredGizmoColliders = new GizmoBox[] { gizmo };
            block.stableComponent = stable;
        }

        internal static GameObject CreateInteractZone<T>(
            Transform parent,
            string name,
            Vector3 center,
            Vector3 size,
            out T zoneComponent)
            where T : MonoBehaviour, IRaycastable
        {
            GameObject zoneObj = new GameObject(name);
            zoneObj.transform.SetParent(parent, false);
            zoneObj.transform.localPosition = center;
            zoneObj.transform.localRotation = Quaternion.identity;
            int interactLayer = RaftGameFacade.InteractLayer;
            if (interactLayer >= 0) zoneObj.layer = interactLayer;

            zoneComponent = zoneObj.AddComponent<T>();

            RaycastInteractable rc = zoneObj.AddComponent<RaycastInteractable>();
            rc.InitRaycastables();

            BoxCollider col = zoneObj.AddComponent<BoxCollider>();
            col.isTrigger = true;
            col.center = Vector3.zero;
            col.size = size;
            return zoneObj;
        }

        internal static void FinalizePlaceableBlockPrefab(Block block, BoxCollider[] solidColliders, Collider[] onOffColliders)
        {
            if (block == null) return;
            block.blockColliders = solidColliders ?? new BoxCollider[0];
            block.onoffColliders = onOffColliders ?? new Collider[0];

            OccupyingComponent occ = block.GetComponent<OccupyingComponent>();
            if (occ != null) occ.FindRenderers();
        }
    }
}
