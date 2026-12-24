using System;
using System.Collections.Generic;
using IndustrialRaft.Compat;
using IndustrialRaft.Core;
using IndustrialRaft.Machines;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Systems.Logistics
{
    /// <summary>
    /// 连续点对点自动化传送带与分拣器网络总控：
    /// 1. 统一管理所有连续传送带段（ConveyorBeltSpan）与智能分拣分流器（ConveyorSplitterNode）；
    /// 2. 动态解析起终点锚点至工业机器 AutomationPortNode、原版 Storage_Small 储物箱或下一段接力传送带；
    /// 3. 提供与 PowerGridPersistence / IndustrialNetworkSync 互通的快照序列化、精确同步与房主权威 Tick。
    /// </summary>
    public static class ConveyorNetworkManager
    {
        private const float BindingRefreshInterval = 0.75f;
        private const float StorageScanInterval = 2.0f;

        private static readonly List<ConveyorBeltSpan> Spans = new List<ConveyorBeltSpan>();
        private static readonly List<ConveyorSplitterNode> Splitters = new List<ConveyorSplitterNode>();
        private static readonly List<StorageHopperNode> Hoppers = new List<StorageHopperNode>();
        private static readonly List<Storage_Small> CachedStorages = new List<Storage_Small>();
        private static readonly Collider[] OverlapBuffer = new Collider[128];
        private static readonly List<ConveyorObstacleRect> ObstacleBuffer = new List<ConveyorObstacleRect>(64);

        private const float PlacementEndpointClearanceMeters = 0.48f;
        private const float PlacementCollisionHalfWidth = 0.30f;
        private const float PlacementCollisionHalfHeight = 0.16f;
        private const float ObstacleSearchPaddingXZ = 4.25f;

        private static bool _bindingsDirty;
        private static float _bindingTimer;
        private static float _storageScanTimer;

        // 3 档共享人字纹工业橡胶皮带材质（0=静止, 1=1x标准, 2=2x高速）
        private static Material[] _sharedTrackMaterials;
        private static float _scrollPhase1x;
        private static float _scrollPhase2x;

        public static List<ConveyorBeltSpan> GetSpansSnapshot()
        {
            PruneNulls();
            return new List<ConveyorBeltSpan>(Spans);
        }

        public static ConveyorBeltSpan FindSpanById(string spanId)
        {
            if (string.IsNullOrEmpty(spanId)) return null;
            PruneNulls();
            for (int i = 0; i < Spans.Count; i++)
            {
                if (string.Equals(Spans[i].SpanId, spanId, StringComparison.Ordinal))
                {
                    return Spans[i];
                }
            }
            return null;
        }

        public static void RegisterSplitter(ConveyorSplitterNode splitter)
        {
            if (splitter == null) return;
            if (!Splitters.Contains(splitter)) Splitters.Add(splitter);
            MarkBindingsDirty();
        }

        public static void UnregisterSplitter(ConveyorSplitterNode splitter)
        {
            if (splitter == null) return;
            Splitters.Remove(splitter);
            MarkBindingsDirty();
        }

        public static void RegisterHopper(StorageHopperNode hopper)
        {
            if (hopper == null) return;
            if (!Hoppers.Contains(hopper)) Hoppers.Add(hopper);
            MarkBindingsDirty();
        }

        public static void UnregisterHopper(StorageHopperNode hopper)
        {
            if (hopper == null) return;
            Hoppers.Remove(hopper);
            MarkBindingsDirty();
        }

        public static void EnsureAllStorageMountQuads()
        {
            RefreshStorageCache();
        }

        public static StorageHopperNode FindHopperOnStorageSide(Storage_Small storage, Vector3 raftLocalSideDir)
        {
            if (storage == null) return null;
            PruneNulls();
            Transform pivot = RaftGameFacade.RaftLockedPivot;
            if (pivot == null) return null;

            Vector3 normDir = raftLocalSideDir;
            normDir.y = 0f;
            if (normDir.sqrMagnitude < 0.001f) return null;
            normDir.Normalize();

            for (int i = 0; i < Hoppers.Count; i++)
            {
                StorageHopperNode hp = Hoppers[i];
                if (hp == null || !hp.IsPlaced || hp.AttachedStorage != storage) continue;
                Vector3 hpDir = pivot.InverseTransformDirection(hp.transform.forward);
                hpDir.y = 0f;
                if (hpDir.sqrMagnitude < 0.001f) continue;
                if (Vector3.Dot(hpDir.normalized, normDir) > 0.65f)
                {
                    return hp;
                }
            }
            return null;
        }

        public static void MarkBindingsDirty()
        {
            _bindingsDirty = true;
        }

        public static void ClearAll()
        {
            for (int i = 0; i < Spans.Count; i++)
            {
                if (Spans[i] != null && Spans[i].gameObject != null)
                {
                    UnityEngine.Object.Destroy(Spans[i].gameObject);
                }
            }
            Spans.Clear();
            Splitters.Clear();
            Hoppers.Clear();
            CachedStorages.Clear();
            _bindingsDirty = false;
            _bindingTimer = 0f;
            _storageScanTimer = 0f;
        }

        public static bool IsPortOccupied(AutomationPortNode port)
        {
            if (port == null || !port.IsActive) return true;
            if (port.IsConnected) return true;

            StorageHopperNode hopper = port.OwnerMachine as StorageHopperNode;
            if (hopper != null && hopper.HasActiveConnection)
            {
                return true;
            }

            PruneNulls();
            for (int i = 0; i < Spans.Count; i++)
            {
                ConveyorBeltSpan sp = Spans[i];
                if (sp == null) continue;
                if (sp.SourceMachinePort == port || sp.TargetMachinePort == port)
                {
                    return true;
                }
            }
            return false;
        }

        public static bool IsSpanEndpointChained(ConveyorBeltSpan span, bool checkEnd)
        {
            if (span == null) return true;
            PruneNulls();
            Vector3 targetPos = checkEnd ? span.EndRaftLocalPos : span.StartRaftLocalPos;
            const float threshSq = 0.45f * 0.45f;
            for (int i = 0; i < Spans.Count; i++)
            {
                ConveyorBeltSpan other = Spans[i];
                if (other == null || other == span) continue;
                Vector3 otherPos = checkEnd ? other.StartRaftLocalPos : other.EndRaftLocalPos;
                if ((otherPos - targetPos).sqrMagnitude < threshSq)
                {
                    return true;
                }
            }
            return false;
        }

        public static bool ValidatePlacement(
            ConveyorAnchorSpec startSpec,
            ConveyorAnchorSpec endSpec,
            ConveyorRouteMode routeMode,
            out ConveyorPathResult path,
            out string message)
        {
            path = null;
            message = string.Empty;

            if (!startSpec.IsValid || !endSpec.IsValid)
            {
                return false;
            }

            if (Vector3.Distance(startSpec.RaftLocalPos, endSpec.RaftLocalPos) < ConveyorPathMath.MinBeltLengthMeters)
            {
                return false;
            }

            List<AutomationPortNode> allPorts = LogisticsManager.GetPortsSnapshot();
            CollectPathObstacles(startSpec, endSpec, ObstacleBuffer);

            path = ConveyorPathMath.BuildPath(
                new Vec3f(startSpec.RaftLocalPos.x, startSpec.RaftLocalPos.y, startSpec.RaftLocalPos.z),
                new Vec3f(startSpec.RaftLocalDir.x, startSpec.RaftLocalDir.y, startSpec.RaftLocalDir.z),
                new Vec3f(endSpec.RaftLocalPos.x, endSpec.RaftLocalPos.y, endSpec.RaftLocalPos.z),
                new Vec3f(endSpec.RaftLocalDir.x, endSpec.RaftLocalDir.y, endSpec.RaftLocalDir.z),
                routeMode,
                ObstacleBuffer,
                0.22f);

            if (path.TotalLength < ConveyorPathMath.MinBeltLengthMeters
                || path.TotalLength > ConveyorPathMath.MaxSingleItemLengthMeters + 0.05f)
            {
                return false;
            }

            // 检查起终点端口 / 箱侧工业漏斗是否已被现有传送带或直连设备占用
            if (IsAnchorPortOccupied(startSpec, true, allPorts) || IsAnchorPortOccupied(endSpec, false, allPorts))
            {
                return false;
            }

            // 若 A* 绕障后仍与现有机器/建筑发生实体碰撞，则判定不可放置
            if (ConveyorPathMath.HasPathCollision(
                path,
                ObstacleBuffer,
                PlacementCollisionHalfWidth,
                PlacementCollisionHalfHeight,
                PlacementEndpointClearanceMeters))
            {
                return false;
            }

            return true;
        }

        public static void CollectPathObstacles(
            ConveyorAnchorSpec startSpec,
            ConveyorAnchorSpec endSpec,
            List<ConveyorObstacleRect> outObstacles)
        {
            outObstacles.Clear();
            Transform pivot = RaftGameFacade.RaftLockedPivot;
            if (pivot == null)
            {
                return;
            }

            Vector3 s = startSpec.RaftLocalPos;
            Vector3 e = endSpec.RaftLocalPos;
            float minX = Mathf.Min(s.x, e.x) - ObstacleSearchPaddingXZ;
            float maxX = Mathf.Max(s.x, e.x) + ObstacleSearchPaddingXZ;
            float minZ = Mathf.Min(s.z, e.z) - ObstacleSearchPaddingXZ;
            float maxZ = Mathf.Max(s.z, e.z) + ObstacleSearchPaddingXZ;
            float minY = Mathf.Min(s.y, e.y) - 0.35f;
            float maxY = Mathf.Max(s.y, e.y) + 0.35f;

            Vector3 centerLocal = new Vector3((minX + maxX) * 0.5f, (minY + maxY) * 0.5f, (minZ + maxZ) * 0.5f);
            Vector3 halfExtents = new Vector3((maxX - minX) * 0.5f, (maxY - minY) * 0.5f, (maxZ - minZ) * 0.5f);

            int mask = LayerMasks.MASK_Block.value
                | (1 << 0)
                | LayerMasks.MASK_GroundMask_Raft.value;

            int hitCount = Physics.OverlapBoxNonAlloc(
                pivot.TransformPoint(centerLocal),
                halfExtents,
                OverlapBuffer,
                pivot.rotation,
                mask,
                QueryTriggerInteraction.Ignore);

            for (int i = 0; i < hitCount; i++)
            {
                Collider col = OverlapBuffer[i];
                if (!IsBlockingMachineCollider(col)) continue;

                ConveyorObstacleRect rect;
                if (TryBuildLocalObstacleRect(col, pivot, out rect))
                {
                    // 仅保留与当前传送带高度范围相交的障碍物
                    if (rect.OverlapsY(minY, maxY))
                    {
                        outObstacles.Add(rect);
                    }
                }
            }
        }

        private static bool TryBuildLocalObstacleRect(Collider col, Transform pivot, out ConveyorObstacleRect rect)
        {
            rect = default(ConveyorObstacleRect);
            if (col == null || pivot == null) return false;

            float minX = float.MaxValue, maxX = float.MinValue;
            float minY = float.MaxValue, maxY = float.MinValue;
            float minZ = float.MaxValue, maxZ = float.MinValue;

            BoxCollider box = col as BoxCollider;
            if (box != null)
            {
                Vector3 c = box.center;
                Vector3 h = box.size * 0.5f;
                Transform bt = box.transform;
                for (int sx = -1; sx <= 1; sx += 2)
                {
                    for (int sy = -1; sy <= 1; sy += 2)
                    {
                        for (int sz = -1; sz <= 1; sz += 2)
                        {
                            Vector3 lp = pivot.InverseTransformPoint(
                                bt.TransformPoint(new Vector3(c.x + h.x * sx, c.y + h.y * sy, c.z + h.z * sz)));
                            if (lp.x < minX) minX = lp.x;
                            if (lp.x > maxX) maxX = lp.x;
                            if (lp.y < minY) minY = lp.y;
                            if (lp.y > maxY) maxY = lp.y;
                            if (lp.z < minZ) minZ = lp.z;
                            if (lp.z > maxZ) maxZ = lp.z;
                        }
                    }
                }
            }
            else
            {
                Bounds b = col.bounds;
                Vector3 c = b.center;
                Vector3 h = b.extents;
                for (int sx = -1; sx <= 1; sx += 2)
                {
                    for (int sy = -1; sy <= 1; sy += 2)
                    {
                        for (int sz = -1; sz <= 1; sz += 2)
                        {
                            Vector3 lp = pivot.InverseTransformPoint(
                                new Vector3(c.x + h.x * sx, c.y + h.y * sy, c.z + h.z * sz));
                            if (lp.x < minX) minX = lp.x;
                            if (lp.x > maxX) maxX = lp.x;
                            if (lp.y < minY) minY = lp.y;
                            if (lp.y > maxY) maxY = lp.y;
                            if (lp.z < minZ) minZ = lp.z;
                            if (lp.z > maxZ) maxZ = lp.z;
                        }
                    }
                }
            }

            rect = new ConveyorObstacleRect(minX, maxX, minY, maxY, minZ, maxZ);
            return maxX > minX && maxZ > minZ;
        }

        private static bool IsAnchorPortOccupied(ConveyorAnchorSpec spec, bool isStart, List<AutomationPortNode> allPorts)
        {
            if (spec.Kind == ConveyorAnchorKind.MachinePort)
            {
                AutomationPortNode port = ResolveMachinePort(spec, isStart, allPorts);
                if (port != null && IsPortOccupied(port))
                {
                    return true;
                }
            }
            else if (spec.Kind == ConveyorAnchorKind.VanillaStorage)
            {
                Storage_Small st = ResolveStorage(spec);
                if (st != null)
                {
                    Vector3 sideDir = isStart ? spec.RaftLocalDir : -spec.RaftLocalDir;
                    StorageHopperNode sideHopper = FindHopperOnStorageSide(st, sideDir);
                    if (sideHopper != null && (sideHopper.HasActiveConnection || IsPortOccupied(sideHopper.IoPort)))
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        private static bool IsBlockingMachineCollider(Collider col)
        {
            if (col == null || !col.enabled || col.isTrigger) return false;
            if (col.GetComponentInParent<Network_Player>() != null) return false;
            if (col.GetComponentInParent<DeckCableNode>() != null) return false;
            if (col.GetComponent<AdvancedCollision>() != null) return false;
            if (col.GetComponentInParent<ConveyorBeltSpan>() != null) return false;
            if (col.GetComponent<BlockQuad>() != null) return false;

            Block blk = col.GetComponentInParent<Block>();
            if (blk != null)
            {
                // 未放置的虚影建筑不产生碰撞
                return blk.hasBeenPlaced;
            }

            if (col.GetComponentInParent<IStatefulMachine>() != null) return true;
            if (col.GetComponentInParent<AutomationPortNode>() != null) return true;
            if (col.GetComponentInParent<Storage_Small>() != null) return true;
            return false;
        }

        public static bool TryCreateSpan(
            string explicitSpanId,
            ConveyorAnchorSpec startSpec,
            ConveyorAnchorSpec endSpec,
            ConveyorRouteMode routeMode,
            out ConveyorBeltSpan created,
            out string message,
            bool validatePlacement = true)
        {
            created = null;
            message = string.Empty;

            if (!startSpec.IsValid || !endSpec.IsValid)
            {
                return false;
            }

            // 避免重复创建同 ID 或完全重合的传送带
            if (!string.IsNullOrEmpty(explicitSpanId))
            {
                ConveyorBeltSpan existing = FindSpanById(explicitSpanId);
                if (existing != null)
                {
                    created = existing;
                    return true;
                }
            }

            ConveyorPathResult builtPath = null;
            if (validatePlacement)
            {
                if (!ValidatePlacement(startSpec, endSpec, routeMode, out builtPath, out message))
                {
                    return false;
                }
            }
            else
            {
                if (Vector3.Distance(startSpec.RaftLocalPos, endSpec.RaftLocalPos) < ConveyorPathMath.MinBeltLengthMeters)
                {
                    return false;
                }

                CollectPathObstacles(startSpec, endSpec, ObstacleBuffer);
                builtPath = ConveyorPathMath.BuildPath(
                    new Vec3f(startSpec.RaftLocalPos.x, startSpec.RaftLocalPos.y, startSpec.RaftLocalPos.z),
                    new Vec3f(startSpec.RaftLocalDir.x, startSpec.RaftLocalDir.y, startSpec.RaftLocalDir.z),
                    new Vec3f(endSpec.RaftLocalPos.x, endSpec.RaftLocalPos.y, endSpec.RaftLocalPos.z),
                    new Vec3f(endSpec.RaftLocalDir.x, endSpec.RaftLocalDir.y, endSpec.RaftLocalDir.z),
                    routeMode,
                    ObstacleBuffer,
                    0.20f);

                if (builtPath.TotalLength > ConveyorPathMath.MaxSingleItemLengthMeters + 0.05f)
                {
                    return false;
                }
            }

            Transform pivot = RaftGameFacade.RaftLockedPivot;
            if (pivot == null)
            {
                return false;
            }

            created = ConveyorBeltSpan.Create(pivot, explicitSpanId, startSpec, endSpec, routeMode, builtPath);
            Spans.Add(created);
            RefreshStorageCache();
            RebuildAllBindings();
            return true;
        }

        public static bool RemoveSpan(string spanId, List<int> outRefundedItems)
        {
            ConveyorBeltSpan span = FindSpanById(spanId);
            if (span == null) return false;
            if (outRefundedItems != null)
            {
                span.DrainAllItemsForRefund(outRefundedItems);
            }
            Spans.Remove(span);
            UnityEngine.Object.Destroy(span.gameObject);
            RebuildAllBindings();
            return true;
        }

        public static void PruneSpansNotIn(HashSet<string> validSpanIds)
        {
            bool removedAny = false;
            for (int i = Spans.Count - 1; i >= 0; i--)
            {
                ConveyorBeltSpan sp = Spans[i];
                if (sp == null)
                {
                    Spans.RemoveAt(i);
                    continue;
                }
                if (validSpanIds == null || !validSpanIds.Contains(sp.SpanId))
                {
                    Spans.RemoveAt(i);
                    UnityEngine.Object.Destroy(sp.gameObject);
                    removedAny = true;
                }
            }
            if (removedAny)
            {
                MarkBindingsDirty();
            }
        }

        public static Material GetSharedTrackMaterial(int speedTier)
        {
            EnsureSharedTrackMaterials();
            int idx = Mathf.Clamp(speedTier, 0, 2);
            return _sharedTrackMaterials[idx];
        }

        private static void EnsureSharedTrackMaterials()
        {
            if (_sharedTrackMaterials != null && _sharedTrackMaterials.Length == 3 && _sharedTrackMaterials[0] != null)
            {
                return;
            }

            Texture2D albedoTex;
            Texture2D bumpTex;
            BuildChevronBeltTextures(out albedoTex, out bumpTex);

            _sharedTrackMaterials = new Material[3];
            string[] names = new string[] { "IR_BeltTrack_Paused", "IR_BeltTrack_1x", "IR_BeltTrack_2x" };
            for (int i = 0; i < 3; i++)
            {
                Material mat = ProceduralAssetFactory.CreateSolidMaterial(names[i], Color.white, 0.08f, 0.28f, Color.black);
                mat.mainTexture = albedoTex;
                if (bumpTex != null && mat.HasProperty("_BumpMap"))
                {
                    mat.EnableKeyword("_NORMALMAP");
                    mat.SetTexture("_BumpMap", bumpTex);
                    if (mat.HasProperty("_BumpScale"))
                    {
                        mat.SetFloat("_BumpScale", 0.75f);
                    }
                }
                _sharedTrackMaterials[i] = mat;
            }
        }

        private static void BuildChevronBeltTextures(out Texture2D albedoTex, out Texture2D bumpTex)
        {
            const int size = 256;
            albedoTex = new Texture2D(size, size, TextureFormat.RGBA32, true);
            albedoTex.wrapMode = TextureWrapMode.Repeat;
            albedoTex.filterMode = FilterMode.Bilinear;
            albedoTex.anisoLevel = 4;

            float[] height = new float[size * size];
            Color[] cols = new Color[size * size];

            for (int y = 0; y < size; y++)
            {
                float v = (float)y / size;
                for (int x = 0; x < size; x++)
                {
                    float u = (float)x / size;
                    float du = Mathf.Abs(u - 0.5f);

                    float phase = (v * 2.0f + du * 1.40f) % 1.0f;
                    float rib = SmoothStep(0.70f, 0.80f, phase) * (1.0f - SmoothStep(0.88f, 0.96f, phase));

                    float grain = (((x * 37 + y * 17) ^ (x * 13 - y * 29)) & 31) / 31.0f;
                    float baseLuma = 0.11f + (grain - 0.5f) * 0.025f;

                    Color col = new Color(baseLuma, baseLuma + 0.008f, baseLuma + 0.015f, 1f);
                    float h = 0.42f + (grain - 0.5f) * 0.06f;

                    if (rib > 0.01f)
                    {
                        col = Color.Lerp(col, new Color(0.22f, 0.24f, 0.26f, 1f), rib * 0.85f);
                        h += rib * 0.42f;

                        if (du < 0.22f)
                        {
                            float centerFade = 1.0f - SmoothStep(0.15f, 0.22f, du);
                            col = Color.Lerp(col, new Color(0.82f, 0.60f, 0.14f, 1f), rib * centerFade * 0.88f);
                        }
                    }

                    if (du > 0.44f)
                    {
                        float edgeT = SmoothStep(0.44f, 0.48f, du);
                        col = Color.Lerp(col, new Color(0.26f, 0.28f, 0.30f, 1f), edgeT * 0.65f);
                        h += edgeT * 0.12f;
                    }

                    cols[y * size + x] = col;
                    height[y * size + x] = h;
                }
            }

            albedoTex.SetPixels(cols);
            albedoTex.Apply(true, false);

            bumpTex = new Texture2D(size, size, TextureFormat.RGBA32, true, true);
            bumpTex.wrapMode = TextureWrapMode.Repeat;
            bumpTex.filterMode = FilterMode.Bilinear;
            Color[] nCols = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                int ym = (y - 1 + size) % size;
                int yp = (y + 1) % size;
                for (int x = 0; x < size; x++)
                {
                    int xm = (x - 1 + size) % size;
                    int xp = (x + 1) % size;
                    float dx = (height[y * size + xp] - height[y * size + xm]) * 2.2f;
                    float dy = (height[yp * size + x] - height[ym * size + x]) * 2.2f;
                    Vector3 n = new Vector3(-dx, -dy, 1.0f).normalized;
                    nCols[y * size + x] = new Color(1f, n.y * 0.5f + 0.5f, 1f, n.x * 0.5f + 0.5f);
                }
            }
            bumpTex.SetPixels(nCols);
            bumpTex.Apply(true, false);
        }

        private static float SmoothStep(float e0, float e1, float x)
        {
            float t = Mathf.Clamp01((x - e0) / Mathf.Max(0.0001f, e1 - e0));
            return t * t * (3f - 2f * t);
        }

        public static void Tick()
        {
            float dt = Time.deltaTime;
            if (RuntimeServices.HasClient)
            {
                TickClientVisuals(dt);
            }
            if (RaftGameFacade.IsHost)
            {
                TickServer(dt);
            }
            else
            {
                TickClientInterpolation(dt);
            }
        }

        /// <summary>
        /// 客户端共享传送带材质 UV 滚动（ServerOnly 不调用）。
        /// </summary>
        public static void TickClientVisuals(float rawDt)
        {
            if (rawDt <= 0f || RaftGameFacade.InMenuScene || RaftGameFacade.IsGameLoading)
            {
                return;
            }
            if (_sharedTrackMaterials == null || _sharedTrackMaterials.Length != 3 || Spans.Count == 0)
            {
                return;
            }

            float dt = Mathf.Min(rawDt, 0.10f);
            _scrollPhase1x = (_scrollPhase1x + (ConveyorBeltSpan.Speed1xMetersPerSec / 0.50f) * dt) % 1000f;
            _scrollPhase2x = (_scrollPhase2x + (ConveyorBeltSpan.Speed2xMetersPerSec / 0.50f) * dt) % 1000f;
            if (_sharedTrackMaterials[1] != null)
            {
                Vector2 o1 = new Vector2(0f, -_scrollPhase1x);
                _sharedTrackMaterials[1].mainTextureOffset = o1;
                if (_sharedTrackMaterials[1].HasProperty("_BumpMap")) _sharedTrackMaterials[1].SetTextureOffset("_BumpMap", o1);
            }
            if (_sharedTrackMaterials[2] != null)
            {
                Vector2 o2 = new Vector2(0f, -_scrollPhase2x);
                _sharedTrackMaterials[2].mainTextureOffset = o2;
                if (_sharedTrackMaterials[2].HasProperty("_BumpMap")) _sharedTrackMaterials[2].SetTextureOffset("_BumpMap", o2);
            }
        }

        /// <summary>
        /// 服务端/主机权威传送带与分拣器仿真步进。
        /// </summary>
        public static void TickServer(float rawDt)
        {
            TickSimulationInternal(rawDt, true);
        }

        /// <summary>
        /// 联机客机端非权威传送带平滑插值与本地绑定刷新。
        /// </summary>
        public static void TickClientInterpolation(float rawDt)
        {
            TickSimulationInternal(rawDt, false);
        }

        private static void TickSimulationInternal(float rawDt, bool isHost)
        {
            if (rawDt <= 0f || RaftGameFacade.InMenuScene || RaftGameFacade.IsGameLoading)
            {
                return;
            }

            PruneNulls();
            if (Spans.Count == 0 && Splitters.Count == 0 && Hoppers.Count == 0)
            {
                return;
            }

            float dt = Mathf.Min(rawDt, 0.10f);

            // 1. 定期或按脏标记重新解析起终点锚点与端口绑定
            _storageScanTimer += dt;
            _bindingTimer += dt;
            if (_bindingsDirty || _bindingTimer >= BindingRefreshInterval)
            {
                _bindingsDirty = false;
                _bindingTimer = 0f;
                if (_storageScanTimer >= StorageScanInterval || CachedStorages.Count == 0)
                {
                    _storageScanTimer = 0f;
                    RefreshStorageCache();
                }
                RebuildAllBindings();
            }

            // 2. 推进所有连续传送带与分拣器仿真
            for (int i = 0; i < Spans.Count; i++)
            {
                ConveyorBeltSpan sp = Spans[i];
                if (sp != null)
                {
                    bool changed = sp.StepSimulation(dt, isHost);
                    if (changed && isHost)
                    {
                        IndustrialNetworkSync.BroadcastConveyorSpanState(sp);
                    }
                }
            }

            for (int i = 0; i < Splitters.Count; i++)
            {
                ConveyorSplitterNode node = Splitters[i];
                if (node != null && node.IsPlaced)
                {
                    node.StepSimulation(dt, isHost);
                }
            }

            for (int i = 0; i < Hoppers.Count; i++)
            {
                StorageHopperNode hopper = Hoppers[i];
                if (hopper != null && hopper.IsPlaced)
                {
                    hopper.StepSimulation(dt, isHost);
                }
            }
        }

        private static void PruneNulls()
        {
            for (int i = Spans.Count - 1; i >= 0; i--)
            {
                if (Spans[i] == null) Spans.RemoveAt(i);
            }
            for (int i = Splitters.Count - 1; i >= 0; i--)
            {
                if (Splitters[i] == null) Splitters.RemoveAt(i);
            }
            for (int i = Hoppers.Count - 1; i >= 0; i--)
            {
                if (Hoppers[i] == null) Hoppers.RemoveAt(i);
            }
        }

        private static void RefreshStorageCache()
        {
            CachedStorages.Clear();
            Storage_Small[] all = UnityEngine.Object.FindObjectsOfType<Storage_Small>();
            if (all == null) return;
            for (int i = 0; i < all.Length; i++)
            {
                Storage_Small st = all[i];
                if (st == null || !st.gameObject.activeInHierarchy) continue;
                CachedStorages.Add(st);
                StorageHopperMountHelper.EnsureMountQuads(st);
            }
        }

        public static void RebuildAllBindings()
        {
            List<AutomationPortNode> allPorts = LogisticsManager.GetPortsSnapshot();

            // 优先刷新所有工业漏斗所附着的储物箱引用，确保下方解析 VanillaStorage 传送带时能准确识别同侧已安装的漏斗
            for (int i = 0; i < Hoppers.Count; i++)
            {
                StorageHopperNode hp = Hoppers[i];
                if (hp != null && hp.IsPlaced)
                {
                    hp.RefreshAttachedStorage(CachedStorages);
                }
            }

            for (int i = 0; i < Spans.Count; i++)
            {
                if (Spans[i] != null) Spans[i].ClearBindingsInternal();
            }

            // 严格保证每个物理端口（尤其是双向工业漏斗端口）同一时间仅绑定一条传送带，杜绝重复抢占
            HashSet<AutomationPortNode> claimedPorts = new HashSet<AutomationPortNode>();

            for (int i = 0; i < Spans.Count; i++)
            {
                ConveyorBeltSpan span = Spans[i];
                if (span == null) continue;

                AutomationPortNode srcPort = null;
                Storage_Small srcStorage = null;
                string srcLabel = string.Empty;

                if (span.StartSpec.Kind == ConveyorAnchorKind.MachinePort)
                {
                    srcPort = ResolveMachinePort(span.StartSpec, true, allPorts);
                    if (srcPort != null && !claimedPorts.Add(srcPort))
                    {
                        srcPort = null;
                    }
                    srcLabel = srcPort != null ? ResolvePortOwnerDisplayName(srcPort.OwnerMachine) : string.Empty;
                }
                else if (span.StartSpec.Kind == ConveyorAnchorKind.VanillaStorage)
                {
                    srcStorage = ResolveStorage(span.StartSpec);
                    // 若该储物箱同侧已安装工业漏斗，强制经由漏斗端口提取，防止先铺带后装漏斗时绕开漏斗及其筛选规则！
                    if (srcStorage != null)
                    {
                        StorageHopperNode sideHopper = FindHopperOnStorageSide(srcStorage, span.StartSpec.RaftLocalDir);
                        if (sideHopper != null && sideHopper.IoPort != null && sideHopper.IoPort.IsActive)
                        {
                            if (claimedPorts.Add(sideHopper.IoPort))
                            {
                                srcPort = sideHopper.IoPort;
                                srcLabel = ResolvePortOwnerDisplayName(sideHopper);
                            }
                            srcStorage = null;
                        }
                        else
                        {
                            srcLabel = string.Empty;
                        }
                    }
                    else
                    {
                        srcLabel = string.Empty;
                    }
                }

                AutomationPortNode dstPort = null;
                Storage_Small dstStorage = null;
                ConveyorBeltSpan downstreamSpan = null;
                string dstLabel = string.Empty;

                if (span.EndSpec.Kind == ConveyorAnchorKind.MachinePort)
                {
                    dstPort = ResolveMachinePort(span.EndSpec, false, allPorts);
                    if (dstPort != null && !claimedPorts.Add(dstPort))
                    {
                        dstPort = null;
                    }
                    dstLabel = dstPort != null ? ResolvePortOwnerDisplayName(dstPort.OwnerMachine) : string.Empty;
                }
                else if (span.EndSpec.Kind == ConveyorAnchorKind.VanillaStorage)
                {
                    dstStorage = ResolveStorage(span.EndSpec);
                    // 若该储物箱同侧已安装工业漏斗，强制经由漏斗端口放入，确保漏斗筛选对先铺好的传送带同样生效！
                    if (dstStorage != null)
                    {
                        StorageHopperNode sideHopper = FindHopperOnStorageSide(dstStorage, -span.EndSpec.RaftLocalDir);
                        if (sideHopper != null && sideHopper.IoPort != null && sideHopper.IoPort.IsActive)
                        {
                            if (claimedPorts.Add(sideHopper.IoPort))
                            {
                                dstPort = sideHopper.IoPort;
                                dstLabel = ResolvePortOwnerDisplayName(sideHopper);
                            }
                            dstStorage = null;
                        }
                        else
                        {
                            dstLabel = string.Empty;
                        }
                    }
                    else
                    {
                        dstLabel = string.Empty;
                    }
                }
                else if (span.EndSpec.Kind == ConveyorAnchorKind.DeckPoint)
                {
                    downstreamSpan = FindChainedDownstreamSpan(span);
                    if (downstreamSpan != null) dstLabel = string.Empty;
                }

                span.ApplyResolvedBindings(srcPort, srcStorage, srcLabel, dstPort, dstStorage, downstreamSpan, dstLabel);
            }

            // 刷新分拣器与连续传送带的直连关系
            for (int i = 0; i < Splitters.Count; i++)
            {
                ConveyorSplitterNode sp = Splitters[i];
                if (sp != null && sp.IsPlaced)
                {
                    sp.RefreshConnectedSpans();
                }
            }

            // 刷新箱侧工业漏斗与储物箱、连续传送带及相邻端口的直连关系
            for (int i = 0; i < Hoppers.Count; i++)
            {
                StorageHopperNode hp = Hoppers[i];
                if (hp != null && hp.IsPlaced)
                {
                    hp.RefreshBindings(CachedStorages, Spans, allPorts);
                }
            }
        }

        private static ConveyorBeltSpan FindChainedDownstreamSpan(ConveyorBeltSpan upstream)
        {
            Vector3 endPos = upstream.EndRaftLocalPos;
            ConveyorBeltSpan best = null;
            float bestDistSq = 0.45f * 0.45f;
            for (int i = 0; i < Spans.Count; i++)
            {
                ConveyorBeltSpan cand = Spans[i];
                if (cand == null || cand == upstream) continue;
                float dsq = (cand.StartRaftLocalPos - endPos).sqrMagnitude;
                if (dsq < bestDistSq)
                {
                    bestDistSq = dsq;
                    best = cand;
                }
            }
            return best;
        }

        private static AutomationPortNode ResolveMachinePort(ConveyorAnchorSpec spec, bool wantOutput, List<AutomationPortNode> allPorts)
        {
            if (allPorts == null) return null;

            AutomationPortNode best = null;
            float bestDistSq = 0.75f * 0.75f;

            for (int i = 0; i < allPorts.Count; i++)
            {
                AutomationPortNode port = allPorts[i];
                if (port == null || !port.IsActive || port.OwnerMachine == null) continue;
                if (port.OwnerMachine is ConveyorBeltSpan) continue;
                if (port.medium != AutomationTransportMedium.SolidBelt) continue;
                if (wantOutput && !port.ProvidesOutput) continue;
                if (!wantOutput && !port.AcceptsInput) continue;

                // 优先按 Block.ObjectIndex + portTag 精准命中
                if (spec.BlockObjectIndex != 0u)
                {
                    uint ownerObjIdx = MachineStateRegistry.GetBlockObjectIndex(port.OwnerMachine.transform);
                    if (ownerObjIdx == spec.BlockObjectIndex
                        && (string.IsNullOrEmpty(spec.PortTag) || string.Equals(port.portTag, spec.PortTag, StringComparison.OrdinalIgnoreCase)))
                    {
                        return port;
                    }
                }

                // 坐标兜底匹配
                Vector3 pLocal = RaftGameFacade.WorldToRaftLocal(port.WorldPosition);
                float dsq = (pLocal - spec.RaftLocalPos).sqrMagnitude;
                if (dsq < bestDistSq)
                {
                    if (!string.IsNullOrEmpty(spec.PortTag) && !string.Equals(port.portTag, spec.PortTag, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }
                    bestDistSq = dsq;
                    best = port;
                }
            }

            return best;
        }

        private static Storage_Small ResolveStorage(ConveyorAnchorSpec spec)
        {
            Storage_Small best = null;
            float bestDistSq = 1.10f * 1.10f;

            for (int i = 0; i < CachedStorages.Count; i++)
            {
                Storage_Small st = CachedStorages[i];
                if (st == null || !st.gameObject.activeInHierarchy) continue;

                if (spec.BlockObjectIndex != 0u)
                {
                    uint objIdx = MachineStateRegistry.GetBlockObjectIndex(st.transform);
                    if (objIdx == spec.BlockObjectIndex)
                    {
                        return st;
                    }
                }

                Vector3 stLocal = RaftGameFacade.WorldToRaftLocal(st.transform.position);
                float dx = stLocal.x - spec.RaftLocalPos.x;
                float dz = stLocal.z - spec.RaftLocalPos.z;
                float dy = stLocal.y - spec.RaftLocalPos.y;
                float dsq = dx * dx + dz * dz + dy * dy * 0.4f;
                if (dsq < bestDistSq)
                {
                    bestDistSq = dsq;
                    best = st;
                }
            }
            return best;
        }

        public static string ResolvePortOwnerDisplayName(Component owner)
        {
            if (owner == null) return string.Empty;
            IMachineDisplayName named = owner as IMachineDisplayName;
            if (named != null && !string.IsNullOrEmpty(named.MachineDisplayName))
            {
                return named.MachineDisplayName;
            }
            IndustrialProcessorNode proc = owner as IndustrialProcessorNode;
            if (proc != null && !string.IsNullOrEmpty(proc.displayName)) return proc.displayName;
            if (owner is PrototypeGeneratorAnimator) return LocalizationStore.T("item.generator.name");
            if (owner is ConveyorSplitterNode) return LocalizationStore.T("item.conveyor_splitter.name");
            if (owner is StorageHopperNode) return LocalizationStore.T("item.storage_hopper.name");
            return owner.gameObject != null ? owner.gameObject.name : string.Empty;
        }
    }
}
