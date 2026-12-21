using System.Collections.Generic;
using IndustrialRaft.Compat;
using IndustrialRaft.Core;
using IndustrialRaft.Items;
using UnityEngine;

namespace IndustrialRaft.Systems.Logistics
{
    /// <summary>
    /// 为所有原版储物箱（Storage_Small：小/中/大储物箱）自动挂载四个侧面的专用 BlockQuad 吸附面：
    /// 1. 使用独立 SO_BlockQuadType，仅允许【工业漏斗 (StorageHopper)】吸附，绝不干扰任何原版或其它模组建筑的放置；
    /// 2. 动态读取每个箱子真实的 Block 碰撞体尺寸，确保小箱、中箱、大箱（含贴墙小箱）的四个侧面均严丝合缝贴齐；
    /// 3. 配合漏斗预制体的 forceRotationToQuadDirection=true 与 snapsToQuads=true，实现原生手感一键吸附到箱子侧面。
    /// </summary>
    public static class StorageHopperMountHelper
    {
        public const string MountContainerName = "IR_HopperMountQuads";

        private static SO_BlockQuadType _hopperQuadType;
        private static int _cachedBuildQuadLayer = -2;
        private static bool _cachedQuadIsTrigger;
        private static bool _probedVanillaQuad;

        public static SO_BlockQuadType GetOrCreateHopperQuadType()
        {
            if (_hopperQuadType == null)
            {
                _hopperQuadType = ScriptableObject.CreateInstance<SO_BlockQuadType>();
                _hopperQuadType.name = "IR_QuadType_StorageHopperSide";
                if (GameReflection.SOBlockQuadTypeAcceptableBlocks != null)
                {
                    GameReflection.SOBlockQuadTypeAcceptableBlocks.SetValue(_hopperQuadType, new List<Item_Base>());
                }
                UnityEngine.Object.DontDestroyOnLoad(_hopperQuadType);
            }

            Item_Base hopperItem = CustomItemRegistry.StorageHopperItem;
            if (hopperItem != null && GameReflection.SOBlockQuadTypeAcceptableBlocks != null)
            {
                List<Item_Base> list = GameReflection.SOBlockQuadTypeAcceptableBlocks.GetValue(_hopperQuadType) as List<Item_Base>;
                if (list == null)
                {
                    list = new List<Item_Base>();
                    GameReflection.SOBlockQuadTypeAcceptableBlocks.SetValue(_hopperQuadType, list);
                }
                if (!list.Contains(hopperItem))
                {
                    list.Add(hopperItem);
                }
            }

            return _hopperQuadType;
        }

        public static void EnsureMountQuads(Storage_Small storage)
        {
            if (storage == null || !storage.gameObject.activeInHierarchy)
            {
                return;
            }

            // 忽略 BlockCreator 幽灵预览箱子（未放置的箱子没有 inventoryReference）
            if (!storage.hasBeenPlaced && storage.GetInventoryReference() == null)
            {
                return;
            }

            SO_BlockQuadType quadType = GetOrCreateHopperQuadType();
            if (quadType == null)
            {
                return;
            }

            Transform existing = storage.transform.Find(MountContainerName);
            if (existing != null)
            {
                return;
            }

            int buildQuadLayer;
            bool quadIsTrigger;
            ResolveBuildQuadLayerAndTrigger(out buildQuadLayer, out quadIsTrigger);

            Bounds localBounds = ComputeChestLocalBounds(storage);

            // 选择木筏垂直朝上方向在箱子局部空间中的主轴，兼容地面箱子与贴墙小储物箱
            Vector3 localUp = Vector3.up;
            Transform pivot = RaftGameFacade.RaftLockedPivot;
            if (pivot != null)
            {
                Vector3 upInLocal = storage.transform.InverseTransformDirection(pivot.up);
                localUp = SnapToPrincipalAxis(upInLocal);
            }

            Vector3 axisA;
            Vector3 axisB;
            BuildOrthogonalHorizontalAxes(localUp, out axisA, out axisB);

            float extentUp = Mathf.Abs(Vector3.Dot(localBounds.extents, localUp));
            float centerUp = Vector3.Dot(localBounds.center, localUp);
            float minUp = centerUp - extentUp;
            float maxUp = centerUp + extentUp;
            float height = extentUp * 2f;

            // 大/中储物箱（顶面 >= 0.72m）滚筒承载面直接对齐标准传送带 0.65m 高度，实现水平零落差无缝直插；小箱居中挂载
            float mountUp;
            if (maxUp >= 0.72f)
            {
                float minSafe = minUp + 0.16f;
                float maxSafe = Mathf.Max(minSafe, maxUp - 0.32f);
                mountUp = Mathf.Clamp(IndustrialRaft.Utils.IndustrialItemVisuals.StandardConveyorSurfaceY, minSafe, maxSafe);
            }
            else
            {
                mountUp = Mathf.Clamp(centerUp, minUp + 0.14f, maxUp - 0.14f);
            }

            float extentA = Mathf.Abs(Vector3.Dot(localBounds.extents, axisA));
            float extentB = Mathf.Abs(Vector3.Dot(localBounds.extents, axisB));
            float centerA = Vector3.Dot(localBounds.center, axisA);
            float centerB = Vector3.Dot(localBounds.center, axisB);

            GameObject container = new GameObject(MountContainerName);
            container.transform.SetParent(storage.transform, false);
            container.transform.localPosition = Vector3.zero;
            container.transform.localRotation = Quaternion.identity;
            container.transform.localScale = Vector3.one;

            float faceH = Mathf.Clamp(height * 0.84f, 0.26f, 0.82f);
            float faceWA = Mathf.Clamp(extentB * 2f * 0.84f, 0.26f, 0.90f);
            float faceWB = Mathf.Clamp(extentA * 2f * 0.84f, 0.26f, 0.90f);

            CreateSideQuad(container.transform, "Side_PosA", storage, quadType, buildQuadLayer, quadIsTrigger,
                axisA * (centerA + extentA) + axisB * centerB + localUp * mountUp, axisA, localUp, faceWA, faceH);
            CreateSideQuad(container.transform, "Side_NegA", storage, quadType, buildQuadLayer, quadIsTrigger,
                axisA * (centerA - extentA) + axisB * centerB + localUp * mountUp, -axisA, localUp, faceWA, faceH);
            CreateSideQuad(container.transform, "Side_PosB", storage, quadType, buildQuadLayer, quadIsTrigger,
                axisA * centerA + axisB * (centerB + extentB) + localUp * mountUp, axisB, localUp, faceWB, faceH);
            CreateSideQuad(container.transform, "Side_NegB", storage, quadType, buildQuadLayer, quadIsTrigger,
                axisA * centerA + axisB * (centerB - extentB) + localUp * mountUp, -axisB, localUp, faceWB, faceH);
        }

        private static void CreateSideQuad(
            Transform parent,
            string name,
            Storage_Small storage,
            SO_BlockQuadType quadType,
            int buildQuadLayer,
            bool isTrigger,
            Vector3 localPos,
            Vector3 localOutward,
            Vector3 localUp,
            float faceWidth,
            float faceHeight)
        {
            GameObject qObj = new GameObject(name);
            qObj.SetActive(false);
            qObj.transform.SetParent(parent, false);
            qObj.transform.localPosition = localPos;
            qObj.transform.localRotation = Quaternion.LookRotation(localOutward, localUp);
            qObj.transform.localScale = Vector3.one;
            if (buildQuadLayer >= 0)
            {
                qObj.layer = buildQuadLayer;
            }

            BoxCollider box = qObj.AddComponent<BoxCollider>();
            box.isTrigger = isTrigger;
            box.center = new Vector3(0f, 0f, 0.012f);
            box.size = new Vector3(faceWidth, faceHeight, 0.028f);

            BlockQuad quad = qObj.AddComponent<BlockQuad>();
            quad.quadType = quadType;
            if (GameReflection.BlockQuadCollider != null)
            {
                GameReflection.BlockQuadCollider.SetValue(quad, box);
            }
            quad.snapToQuadPosition = true;
            quad.snapToQuadRotation = false;
            quad.acceptableBuildSides = new BlockSurface[]
            {
                new BlockSurface { surfaceType = SurfaceType.All, dpsType = DPS.Wall }
            };

            qObj.SetActive(true);
        }

        private static void ResolveBuildQuadLayerAndTrigger(out int layer, out bool isTrigger)
        {
            if (!_probedVanillaQuad)
            {
                _probedVanillaQuad = true;
                BlockQuad[] existing = UnityEngine.Object.FindObjectsOfType<BlockQuad>();
                if (existing != null)
                {
                    for (int i = 0; i < existing.Length; i++)
                    {
                        BlockQuad q = existing[i];
                        if (q == null) continue;
                        if (q.transform.parent != null && q.transform.parent.name == MountContainerName) continue;
                        BoxCollider qCol = GameReflection.BlockQuadCollider != null
                            ? (GameReflection.BlockQuadCollider.GetValue(q) as BoxCollider)
                            : q.GetComponent<BoxCollider>();
                        if (qCol == null) continue;
                        _cachedBuildQuadLayer = q.gameObject.layer;
                        _cachedQuadIsTrigger = qCol.isTrigger;
                        break;
                    }
                }
            }

            if (_cachedBuildQuadLayer < 0)
            {
                int maskVal = LayerMasks.MASK_BuildQuad.value;
                if (maskVal != 0)
                {
                    for (int bit = 0; bit < 32; bit++)
                    {
                        if ((maskVal & (1 << bit)) != 0)
                        {
                            _cachedBuildQuadLayer = bit;
                            break;
                        }
                    }
                }
                if (_cachedBuildQuadLayer < 0)
                {
                    _cachedBuildQuadLayer = LayerMask.NameToLayer("BuildQuad");
                }
                if (_cachedBuildQuadLayer < 0)
                {
                    _cachedBuildQuadLayer = 0;
                }
            }

            layer = _cachedBuildQuadLayer;
            isTrigger = _cachedQuadIsTrigger;
        }

        private static Bounds ComputeChestLocalBounds(Storage_Small storage)
        {
            bool hasBounds = false;
            Bounds bounds = new Bounds(Vector3.zero, Vector3.zero);
            Transform root = storage.transform;

            if (storage.blockColliders != null && storage.blockColliders.Length > 0)
            {
                for (int i = 0; i < storage.blockColliders.Length; i++)
                {
                    BoxCollider bc = storage.blockColliders[i];
                    if (bc == null || !bc.enabled) continue;
                    EncapsulateBoxInRootSpace(root, bc, ref bounds, ref hasBounds);
                }
            }

            if (!hasBounds)
            {
                int blockLayer = RaftGameFacade.BlockLayer;
                Collider[] cols = storage.GetComponentsInChildren<Collider>(false);
                if (cols != null)
                {
                    for (int i = 0; i < cols.Length; i++)
                    {
                        Collider c = cols[i];
                        if (c == null || c.isTrigger) continue;
                        if (blockLayer >= 0 && c.gameObject.layer != blockLayer) continue;
                        if (IsUnderMountContainer(c.transform, root)) continue;

                        BoxCollider bc = c as BoxCollider;
                        if (bc != null)
                        {
                            EncapsulateBoxInRootSpace(root, bc, ref bounds, ref hasBounds);
                        }
                        else
                        {
                            Bounds wb = c.bounds;
                            EncapsulateWorldBoundsInRootSpace(root, wb, ref bounds, ref hasBounds);
                        }
                    }
                }
            }

            if (!hasBounds && storage.activeColliderPrefab != null)
            {
                Collider[] activeCols = storage.activeColliderPrefab.GetComponentsInChildren<Collider>(false);
                if (activeCols != null)
                {
                    for (int i = 0; i < activeCols.Length; i++)
                    {
                        Collider c = activeCols[i];
                        if (c == null || c.isTrigger) continue;
                        BoxCollider bc = c as BoxCollider;
                        if (bc != null)
                        {
                            EncapsulateBoxInRootSpace(root, bc, ref bounds, ref hasBounds);
                        }
                        else
                        {
                            EncapsulateWorldBoundsInRootSpace(root, c.bounds, ref bounds, ref hasBounds);
                        }
                    }
                }
            }

            if (!hasBounds)
            {
                Renderer[] rends = storage.GetComponentsInChildren<Renderer>(false);
                if (rends != null)
                {
                    for (int i = 0; i < rends.Length; i++)
                    {
                        Renderer r = rends[i];
                        if (r == null || !r.enabled) continue;
                        if (IsUnderMountContainer(r.transform, root)) continue;
                        EncapsulateWorldBoundsInRootSpace(root, r.bounds, ref bounds, ref hasBounds);
                    }
                }
            }

            if (!hasBounds || bounds.size.x < 0.12f || bounds.size.y < 0.12f || bounds.size.z < 0.12f)
            {
                return new Bounds(new Vector3(0f, 0.34f, 0f), new Vector3(0.76f, 0.66f, 0.54f));
            }

            return bounds;
        }

        private static bool IsUnderMountContainer(Transform t, Transform root)
        {
            Transform cur = t;
            while (cur != null && cur != root)
            {
                if (cur.name == MountContainerName) return true;
                cur = cur.parent;
            }
            return false;
        }

        private static void EncapsulateBoxInRootSpace(Transform root, BoxCollider bc, ref Bounds acc, ref bool hasBounds)
        {
            Vector3 c = bc.center;
            Vector3 e = bc.size * 0.5f;
            Transform bt = bc.transform;

            for (int sx = -1; sx <= 1; sx += 2)
            {
                for (int sy = -1; sy <= 1; sy += 2)
                {
                    for (int sz = -1; sz <= 1; sz += 2)
                    {
                        Vector3 localPt = c + new Vector3(e.x * sx, e.y * sy, e.z * sz);
                        Vector3 worldPt = bt.TransformPoint(localPt);
                        Vector3 rootPt = root.InverseTransformPoint(worldPt);
                        if (!hasBounds)
                        {
                            acc = new Bounds(rootPt, Vector3.zero);
                            hasBounds = true;
                        }
                        else
                        {
                            acc.Encapsulate(rootPt);
                        }
                    }
                }
            }
        }

        private static void EncapsulateWorldBoundsInRootSpace(Transform root, Bounds wb, ref Bounds acc, ref bool hasBounds)
        {
            Vector3 c = wb.center;
            Vector3 e = wb.extents;
            for (int sx = -1; sx <= 1; sx += 2)
            {
                for (int sy = -1; sy <= 1; sy += 2)
                {
                    for (int sz = -1; sz <= 1; sz += 2)
                    {
                        Vector3 rootPt = root.InverseTransformPoint(c + new Vector3(e.x * sx, e.y * sy, e.z * sz));
                        if (!hasBounds)
                        {
                            acc = new Bounds(rootPt, Vector3.zero);
                            hasBounds = true;
                        }
                        else
                        {
                            acc.Encapsulate(rootPt);
                        }
                    }
                }
            }
        }

        private static Vector3 SnapToPrincipalAxis(Vector3 v)
        {
            float ax = Mathf.Abs(v.x);
            float ay = Mathf.Abs(v.y);
            float az = Mathf.Abs(v.z);
            if (ay >= ax && ay >= az) return v.y >= 0f ? Vector3.up : Vector3.down;
            if (ax >= az) return v.x >= 0f ? Vector3.right : Vector3.left;
            return v.z >= 0f ? Vector3.forward : Vector3.back;
        }

        private static void BuildOrthogonalHorizontalAxes(Vector3 localUp, out Vector3 axisA, out Vector3 axisB)
        {
            if (Mathf.Abs(localUp.y) > 0.5f)
            {
                axisA = Vector3.right;
                axisB = Vector3.forward;
            }
            else if (Mathf.Abs(localUp.x) > 0.5f)
            {
                axisA = Vector3.up;
                axisB = Vector3.forward;
            }
            else
            {
                axisA = Vector3.right;
                axisB = Vector3.up;
            }
        }

        /// <summary>
        /// 解析漏斗背后紧贴挂载的原版储物箱（优先按法线背后物理碰撞体精准命中，其次按最近箱体兜底）。
        /// </summary>
        public static Storage_Small FindAttachedStorage(Transform hopperTransform, List<Storage_Small> cachedStorages)
        {
            if (hopperTransform == null)
            {
                return null;
            }

            Vector3 probePoint = hopperTransform.position - hopperTransform.forward * 0.14f;
            int blockMask = LayerMasks.MASK_Block.value | LayerMasks.MASK_RaycastInteractable.value | (1 << 0);
            Collider[] hits = Physics.OverlapSphere(probePoint, 0.22f, blockMask, QueryTriggerInteraction.Collide);
            if (hits != null)
            {
                Storage_Small bestHit = null;
                float bestDistSq = float.MaxValue;
                for (int i = 0; i < hits.Length; i++)
                {
                    Collider col = hits[i];
                    if (col == null) continue;
                    Storage_Small st = col.GetComponentInParent<Storage_Small>();
                    if (st == null || !st.gameObject.activeInHierarchy) continue;
                    float dsq = (col.bounds.ClosestPoint(probePoint) - probePoint).sqrMagnitude;
                    if (dsq < bestDistSq)
                    {
                        bestDistSq = dsq;
                        bestHit = st;
                    }
                }
                if (bestHit != null)
                {
                    return bestHit;
                }
            }

            // 兜底：从缓存的原版储物箱列表中按位置与朝向匹配
            if (cachedStorages != null)
            {
                Storage_Small best = null;
                float bestScore = 1.15f * 1.15f;
                Vector3 backDir = -hopperTransform.forward;
                for (int i = 0; i < cachedStorages.Count; i++)
                {
                    Storage_Small st = cachedStorages[i];
                    if (st == null || !st.gameObject.activeInHierarchy) continue;
                    Vector3 delta = st.transform.position - hopperTransform.position;
                    float alongBack = Vector3.Dot(delta, backDir);
                    if (alongBack < -0.15f) continue;
                    float dsq = delta.sqrMagnitude;
                    if (dsq < bestScore)
                    {
                        bestScore = dsq;
                        best = st;
                    }
                }
                return best;
            }

            return null;
        }
    }
}
