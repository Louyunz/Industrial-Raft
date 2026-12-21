using System;
using System.Collections.Generic;
using IndustrialRaft.Compat;
using IndustrialRaft.Core;
using IndustrialRaft.Machines;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Systems.Logistics
{
    public enum ConveyorBeltShape
    {
        Straight = 0,
        TurnLeft = 1,
        TurnRight = 2
    }

    /// <summary>
    /// 统一传送带/分拣器段接口，供 ConveyorNetworkManager 构建网格拓扑与流转物品。
    /// </summary>
    public interface IConveyorSegment
    {
        Transform SegmentTransform { get; }
        bool IsPlaced { get; }
        bool IsPaused { get; }
        Vector3 GetRaftLocalPos();
        Vector3 GetRaftLocalForward();
        bool CanAcceptFromWorldDir(Vector3 incomingFlowWorldDir);
        bool TryPushFromUpstream(int itemIndex, Vector3 incomingFlowWorldDir);
        void StepSimulation(float dt, bool isHostAuthority);
    }

    public struct ConveyorDockEndpoint
    {
        public AutomationPortNode MachinePort;
        public Storage_Small VanillaStorage;
        public VanillaStoragePortAdapter StorageAdapter;
        public Vector3 TargetWorldPos;
        public string DisplayName;

        public bool IsValid
        {
            get { return MachinePort != null || (VanillaStorage != null && StorageAdapter != null); }
        }

        public bool CanAccept(int itemIndex)
        {
            if (MachinePort != null) return MachinePort.CanAccept(itemIndex);
            if (StorageAdapter != null) return StorageAdapter.CanAccept(itemIndex);
            return false;
        }

        public int TryPush(int itemIndex, int maxCount)
        {
            if (MachinePort != null) return MachinePort.TryPush(itemIndex, maxCount);
            if (StorageAdapter != null) return StorageAdapter.TryPush(itemIndex, maxCount);
            return 0;
        }

        public int PeekAvailable(int filterItemIndex)
        {
            if (MachinePort != null) return MachinePort.PeekAvailableItem(filterItemIndex);
            if (StorageAdapter != null) return StorageAdapter.PeekAvailableItem(filterItemIndex);
            return 0;
        }

        public bool TryPull(int filterItemIndex, out int itemIndex, out int count)
        {
            itemIndex = 0;
            count = 0;
            if (MachinePort != null) return MachinePort.TryPull(filterItemIndex, out itemIndex, out count);
            if (StorageAdapter != null) return StorageAdapter.TryPull(filterItemIndex, out itemIndex, out count);
            return false;
        }
    }

    /// <summary>
    /// 自动化传送带与分拣物流网络总控（与 PowerGridManager 对称）：
    /// 1. 在木筏 lockedPivot 坐标系下自动扫描 1.50m 网格邻接，驱动直线/左转/右转动态变形；
    /// 2. 自动对接全部工业机器 AutomationPortNode（含电弧炉高位 1.78m 进料口自动搭桥）与原版储物箱 Storage_Small；
    /// 3. 统一驱动全局共享皮带 UV 滚动材质与房主权威物料流转 Tick。
    /// </summary>
    public static class ConveyorNetworkManager
    {
        private const float GridStep = 1.50f;
        private const float TopologyRefreshInterval = 0.85f;
        private const float StorageScanInterval = 2.0f;

        private static readonly List<ConveyorBeltNode> Belts = new List<ConveyorBeltNode>();
        private static readonly List<ConveyorSplitterNode> Splitters = new List<ConveyorSplitterNode>();
        private static readonly List<IConveyorSegment> AllSegments = new List<IConveyorSegment>();
        private static readonly List<Storage_Small> CachedStorages = new List<Storage_Small>();

        private static bool _topologyDirty;
        private static float _topologyTimer;
        private static float _storageScanTimer;

        // 3 档共享皮带履带材质（0=静止, 1=标准 1x, 2=高速 2x），实现零逐块实例化与零每帧 GC
        private static Material[] _sharedTrackMaterials;
        private static float _scrollPhase1x;
        private static float _scrollPhase2x;

        public static void RegisterBelt(ConveyorBeltNode belt)
        {
            if (belt == null) return;
            if (!Belts.Contains(belt)) Belts.Add(belt);
            if (!AllSegments.Contains(belt)) AllSegments.Add(belt);
            MarkTopologyDirty();
        }

        public static void UnregisterBelt(ConveyorBeltNode belt)
        {
            if (belt == null) return;
            Belts.Remove(belt);
            AllSegments.Remove(belt);
            MarkTopologyDirty();
        }

        public static void RegisterSplitter(ConveyorSplitterNode splitter)
        {
            if (splitter == null) return;
            if (!Splitters.Contains(splitter)) Splitters.Add(splitter);
            if (!AllSegments.Contains(splitter)) AllSegments.Add(splitter);
            MarkTopologyDirty();
        }

        public static void UnregisterSplitter(ConveyorSplitterNode splitter)
        {
            if (splitter == null) return;
            Splitters.Remove(splitter);
            AllSegments.Remove(splitter);
            MarkTopologyDirty();
        }

        public static void MarkTopologyDirty()
        {
            _topologyDirty = true;
        }

        public static void ClearAll()
        {
            Belts.Clear();
            Splitters.Clear();
            AllSegments.Clear();
            CachedStorages.Clear();
            _topologyDirty = false;
            _topologyTimer = 0f;
            _storageScanTimer = 0f;
        }

        /// <summary>
        /// 获取指定运行档位的共享人字纹工业橡胶传送带材质（0=暂停, 1=1x标准, 2=2x高速）。
        /// </summary>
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

                    // 2 个循环的人字形防滑筋，尖端指向 +V（前进方向）
                    float phase = (v * 2.0f + du * 1.40f) % 1.0f;
                    float rib = SmoothStep(0.70f, 0.80f, phase) * (1.0f - SmoothStep(0.88f, 0.96f, phase));

                    // 橡胶细颗粒噪点
                    float grain = (((x * 37 + y * 17) ^ (x * 13 - y * 29)) & 31) / 31.0f;
                    float baseLuma = 0.11f + (grain - 0.5f) * 0.025f;

                    Color col = new Color(baseLuma, baseLuma + 0.008f, baseLuma + 0.015f, 1f);
                    float h = 0.42f + (grain - 0.5f) * 0.06f;

                    // 凸起人字防滑条
                    if (rib > 0.01f)
                    {
                        col = Color.Lerp(col, new Color(0.22f, 0.24f, 0.26f, 1f), rib * 0.85f);
                        h += rib * 0.42f;

                        // 中央工业黄方向箭头标识（让流向一目了然）
                        if (du < 0.22f)
                        {
                            float centerFade = 1.0f - SmoothStep(0.15f, 0.22f, du);
                            col = Color.Lerp(col, new Color(0.82f, 0.60f, 0.14f, 1f), rib * centerFade * 0.88f);
                        }
                    }

                    // 两侧钢丝磨损护边条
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

            // 生成 DX11 DXT5nm 兼容法线贴图（与 ProceduralAssetFactory 一致）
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
                    float nr = n.x * 0.5f + 0.5f;
                    float ng = n.y * 0.5f + 0.5f;
                    // Unity DX11 DXT5nm layout: G -> G, R -> A
                    nCols[y * size + x] = new Color(1f, ng, 1f, nr);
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
            if (RaftGameFacade.InMenuScene || RaftGameFacade.IsGameLoading)
            {
                return;
            }

            PruneNullSegments();
            if (AllSegments.Count == 0)
            {
                return;
            }

            float dt = Mathf.Min(Time.deltaTime, 0.10f);

            // 1. 推进共享皮带材质 UV 滚动（UV 中 V=1 对应 0.50m 物理长度）
            if (_sharedTrackMaterials != null && _sharedTrackMaterials.Length == 3)
            {
                _scrollPhase1x = (_scrollPhase1x + (ConveyorBeltNode.Speed1xMetersPerSec / 0.50f) * dt) % 1000f;
                _scrollPhase2x = (_scrollPhase2x + (ConveyorBeltNode.Speed2xMetersPerSec / 0.50f) * dt) % 1000f;
                if (_sharedTrackMaterials[1] != null)
                {
                    Vector2 off1 = new Vector2(0f, -_scrollPhase1x);
                    _sharedTrackMaterials[1].mainTextureOffset = off1;
                    if (_sharedTrackMaterials[1].HasProperty("_BumpMap"))
                    {
                        _sharedTrackMaterials[1].SetTextureOffset("_BumpMap", off1);
                    }
                }
                if (_sharedTrackMaterials[2] != null)
                {
                    Vector2 off2 = new Vector2(0f, -_scrollPhase2x);
                    _sharedTrackMaterials[2].mainTextureOffset = off2;
                    if (_sharedTrackMaterials[2].HasProperty("_BumpMap"))
                    {
                        _sharedTrackMaterials[2].SetTextureOffset("_BumpMap", off2);
                    }
                }
            }

            // 2. 定期或按脏标记重建网格拓扑与机器/箱子端口对接
            _storageScanTimer += dt;
            _topologyTimer += dt;
            if (_topologyDirty || _topologyTimer >= TopologyRefreshInterval)
            {
                _topologyDirty = false;
                _topologyTimer = 0f;
                if (_storageScanTimer >= StorageScanInterval || CachedStorages.Count == 0)
                {
                    _storageScanTimer = 0f;
                    RefreshStorageCache();
                }
                RebuildTopology();
            }

            // 3. 推进所有传送带与分拣器的物料仿真（房主权威执行交接，客机执行平滑视觉推进）
            bool isHost = RaftGameFacade.IsHost;
            for (int i = 0; i < AllSegments.Count; i++)
            {
                IConveyorSegment seg = AllSegments[i];
                if (seg != null && seg.IsPlaced)
                {
                    seg.StepSimulation(dt, isHost);
                }
            }
        }

        private static void PruneNullSegments()
        {
            for (int i = Belts.Count - 1; i >= 0; i--)
            {
                if (Belts[i] == null) Belts.RemoveAt(i);
            }
            for (int i = Splitters.Count - 1; i >= 0; i--)
            {
                if (Splitters[i] == null) Splitters.RemoveAt(i);
            }
            for (int i = AllSegments.Count - 1; i >= 0; i--)
            {
                if (AllSegments[i] == null || AllSegments[i].SegmentTransform == null)
                {
                    AllSegments.RemoveAt(i);
                }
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
                Block blk = st.GetComponentInParent<Block>();
                if (blk != null && !blk.isActiveAndEnabled) continue;
                CachedStorages.Add(st);
            }
        }

        private static void RebuildTopology()
        {
            List<AutomationPortNode> allPorts = LogisticsManager.GetPortsSnapshot();

            // 清理现有传送带机器端口连接，随后按最新布局重新建立
            for (int i = 0; i < Belts.Count; i++)
            {
                Belts[i].ClearDockedPortsInternal();
            }
            for (int i = 0; i < Splitters.Count; i++)
            {
                Splitters[i].ClearDockedPortsInternal();
            }

            // 1. 重建普通传送带拓扑：检测上下游带、自动变形为直行/左转/右转、自动对接机器与原版储物箱
            for (int i = 0; i < Belts.Count; i++)
            {
                ConveyorBeltNode belt = Belts[i];
                if (belt == null || !belt.IsPlaced) continue;

                Vector3 myPos = belt.GetRaftLocalPos();
                Vector3 fwd = belt.GetRaftLocalForward();
                Vector3 right = new Vector3(fwd.z, 0f, -fwd.x); // Unity 左手系 Cross(Up, Fwd) = Right

                IConveyorSegment downstream = FindNeighborSegment(belt, myPos + fwd * GridStep, fwd, true);
                bool hasRearIn = HasUpstreamFeedingFrom(belt, myPos - fwd * GridStep, fwd);
                bool hasLeftIn = HasUpstreamFeedingFrom(belt, myPos - right * GridStep, right);
                bool hasRightIn = HasUpstreamFeedingFrom(belt, myPos + right * GridStep, -right);

                ConveyorBeltShape shape = ConveyorBeltShape.Straight;
                if (!hasRearIn && hasLeftIn && !hasRightIn)
                {
                    shape = ConveyorBeltShape.TurnLeft;
                }
                else if (!hasRearIn && !hasLeftIn && hasRightIn)
                {
                    shape = ConveyorBeltShape.TurnRight;
                }

                // 自动对接外部机器端口或原版储物箱（仅当该侧没有其他传送带/分拣器时）
                ConveyorDockEndpoint rearDock = default(ConveyorDockEndpoint);
                if (shape == ConveyorBeltShape.Straight && !hasRearIn)
                {
                    Vector3 rearMouthWorld = belt.transform.TransformPoint(new Vector3(0f, IndustrialItemVisuals.StandardConveyorSurfaceY, -0.75f));
                    rearDock = FindDockEndpoint(belt, rearMouthWorld, -belt.transform.forward, true, allPorts);
                    if (rearDock.MachinePort != null && belt.InputPort != null)
                    {
                        LogisticsManager.ConnectPorts(rearDock.MachinePort, belt.InputPort);
                    }
                }

                ConveyorDockEndpoint frontDock = default(ConveyorDockEndpoint);
                if (downstream == null)
                {
                    Vector3 frontMouthWorld = belt.transform.TransformPoint(new Vector3(0f, IndustrialItemVisuals.StandardConveyorSurfaceY, 0.75f));
                    frontDock = FindDockEndpoint(belt, frontMouthWorld, belt.transform.forward, false, allPorts);
                    if (frontDock.MachinePort != null && belt.OutputPort != null)
                    {
                        LogisticsManager.ConnectPorts(belt.OutputPort, frontDock.MachinePort);
                    }
                }

                belt.ApplyTopology(shape, downstream, rearDock, frontDock);
            }

            // 2. 重建分拣分流器拓扑：后方进料 + 前/左/右三向出料（均可接传送带、机器端口或原版箱子）
            for (int i = 0; i < Splitters.Count; i++)
            {
                ConveyorSplitterNode sp = Splitters[i];
                if (sp == null || !sp.IsPlaced) continue;

                Vector3 myPos = sp.GetRaftLocalPos();
                Vector3 fwd = sp.GetRaftLocalForward();
                Vector3 right = new Vector3(fwd.z, 0f, -fwd.x);

                bool hasRearIn = HasUpstreamFeedingFrom(sp, myPos - fwd * GridStep, fwd);
                IConveyorSegment outStraight = FindNeighborSegment(sp, myPos + fwd * GridStep, fwd, true);
                IConveyorSegment outLeft = FindNeighborSegment(sp, myPos - right * GridStep, -right, true);
                IConveyorSegment outRight = FindNeighborSegment(sp, myPos + right * GridStep, right, true);

                ConveyorDockEndpoint rearDock = default(ConveyorDockEndpoint);
                if (!hasRearIn)
                {
                    Vector3 rearWorld = sp.transform.TransformPoint(new Vector3(0f, IndustrialItemVisuals.StandardConveyorSurfaceY, -0.75f));
                    rearDock = FindDockEndpoint(sp, rearWorld, -sp.transform.forward, true, allPorts);
                    if (rearDock.MachinePort != null && sp.InputPort != null)
                    {
                        LogisticsManager.ConnectPorts(rearDock.MachinePort, sp.InputPort);
                    }
                }

                ConveyorDockEndpoint straightDock = default(ConveyorDockEndpoint);
                if (outStraight == null)
                {
                    Vector3 fwWorld = sp.transform.TransformPoint(new Vector3(0f, IndustrialItemVisuals.StandardConveyorSurfaceY, 0.75f));
                    straightDock = FindDockEndpoint(sp, fwWorld, sp.transform.forward, false, allPorts);
                    if (straightDock.MachinePort != null && sp.StraightOutPort != null)
                    {
                        LogisticsManager.ConnectPorts(sp.StraightOutPort, straightDock.MachinePort);
                    }
                }

                ConveyorDockEndpoint leftDock = default(ConveyorDockEndpoint);
                if (outLeft == null)
                {
                    Vector3 lwWorld = sp.transform.TransformPoint(new Vector3(-0.75f, IndustrialItemVisuals.StandardConveyorSurfaceY, 0f));
                    leftDock = FindDockEndpoint(sp, lwWorld, -sp.transform.right, false, allPorts);
                    if (leftDock.MachinePort != null && sp.LeftOutPort != null)
                    {
                        LogisticsManager.ConnectPorts(sp.LeftOutPort, leftDock.MachinePort);
                    }
                }

                ConveyorDockEndpoint rightDock = default(ConveyorDockEndpoint);
                if (outRight == null)
                {
                    Vector3 rwWorld = sp.transform.TransformPoint(new Vector3(0.75f, IndustrialItemVisuals.StandardConveyorSurfaceY, 0f));
                    rightDock = FindDockEndpoint(sp, rwWorld, sp.transform.right, false, allPorts);
                    if (rightDock.MachinePort != null && sp.RightOutPort != null)
                    {
                        LogisticsManager.ConnectPorts(sp.RightOutPort, rightDock.MachinePort);
                    }
                }

                sp.ApplyTopology(outStraight, outLeft, outRight, rearDock, straightDock, leftDock, rightDock);
            }
        }

        private static IConveyorSegment FindNeighborSegment(
            IConveyorSegment self,
            Vector3 expectedLocalPos,
            Vector3 flowLocalDir,
            bool requireCanAccept)
        {
            Transform pivot = RaftGameFacade.RaftLockedPivot;
            Vector3 flowWorld = pivot != null
                ? pivot.TransformDirection(flowLocalDir).normalized
                : flowLocalDir.normalized;

            IConveyorSegment best = null;
            float bestDistSq = 0.52f * 0.52f;

            for (int i = 0; i < AllSegments.Count; i++)
            {
                IConveyorSegment cand = AllSegments[i];
                if (cand == null || cand == self || !cand.IsPlaced) continue;
                Vector3 cPos = cand.GetRaftLocalPos();
                if (Mathf.Abs(cPos.y - expectedLocalPos.y) > 0.45f) continue;

                float dx = cPos.x - expectedLocalPos.x;
                float dz = cPos.z - expectedLocalPos.z;
                float dsq = dx * dx + dz * dz;
                if (dsq > bestDistSq) continue;

                if (requireCanAccept && !cand.CanAcceptFromWorldDir(flowWorld))
                {
                    continue;
                }

                bestDistSq = dsq;
                best = cand;
            }
            return best;
        }

        private static bool HasUpstreamFeedingFrom(
            IConveyorSegment receiver,
            Vector3 upstreamExpectedLocalPos,
            Vector3 requiredFlowLocalDir)
        {
            for (int i = 0; i < AllSegments.Count; i++)
            {
                IConveyorSegment cand = AllSegments[i];
                if (cand == null || cand == receiver || !cand.IsPlaced) continue;
                Vector3 cPos = cand.GetRaftLocalPos();
                if (Mathf.Abs(cPos.y - upstreamExpectedLocalPos.y) > 0.45f) continue;

                float dx = cPos.x - upstreamExpectedLocalPos.x;
                float dz = cPos.z - upstreamExpectedLocalPos.z;
                if (dx * dx + dz * dz > 0.52f * 0.52f) continue;

                // 普通传送带仅从其正前方 (+fwd) 吐料；分拣器可从前/左/右三向吐料
                ConveyorBeltNode upBelt = cand as ConveyorBeltNode;
                if (upBelt != null)
                {
                    if (Vector3.Dot(upBelt.GetRaftLocalForward(), requiredFlowLocalDir) > 0.72f)
                    {
                        return true;
                    }
                    continue;
                }

                ConveyorSplitterNode upSp = cand as ConveyorSplitterNode;
                if (upSp != null)
                {
                    Vector3 spFwd = upSp.GetRaftLocalForward();
                    // 分拣器的后方是入口，其余三个方向（前/左/右）均可向邻格吐料
                    if (Vector3.Dot(spFwd, requiredFlowLocalDir) > -0.65f)
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        /// <summary>
        /// 从传送带/分拣器的某个开放端口沿 outwardWorldDir 查找最近的工业机器 AutomationPortNode 或原版储物箱 Storage_Small。
        /// 支持跨越 0.15m~1.35m 间隙以及电弧炉 Y=1.78m 高位进料口（自动升坡搭桥）。
        /// </summary>
        private static ConveyorDockEndpoint FindDockEndpoint(
            Component ownerSelf,
            Vector3 mouthWorldPos,
            Vector3 outwardWorldDir,
            bool wantSourceOutput,
            List<AutomationPortNode> allPorts)
        {
            Vector3 dir = outwardWorldDir;
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.001f)
            {
                return default(ConveyorDockEndpoint);
            }
            dir.Normalize();

            // 1. 优先匹配工业机器标准化 AutomationPortNode（跳过传送带/分拣器自身挂载的端口）
            AutomationPortNode bestPort = null;
            float bestScore = float.MaxValue;

            if (allPorts != null)
            {
                for (int i = 0; i < allPorts.Count; i++)
                {
                    AutomationPortNode port = allPorts[i];
                    if (port == null || !port.IsActive || port.medium != AutomationTransportMedium.SolidBelt) continue;
                    if (port.OwnerMachine == null || port.OwnerMachine == ownerSelf) continue;
                    if (port.OwnerMachine is IConveyorSegment) continue;
                    if (wantSourceOutput && !port.ProvidesOutput) continue;
                    if (!wantSourceOutput && !port.AcceptsInput) continue;

                    // 机器端口外法线应与我方端口外法线大致相对（面向彼此）
                    Vector3 pDir = port.WorldOutwardDirection;
                    pDir.y = 0f;
                    if (pDir.sqrMagnitude > 0.01f)
                    {
                        pDir.Normalize();
                        if (Vector3.Dot(dir, pDir) > -0.45f)
                        {
                            continue;
                        }
                    }

                    Vector3 delta = port.WorldPosition - mouthWorldPos;
                    float dy = Mathf.Abs(delta.y);
                    float maxDy = wantSourceOutput ? 1.15f : 1.50f; // 允许电弧炉 1.78m 高位进料口（ΔY=1.13m）
                    if (dy > maxDy) continue;

                    Vector3 horiz = new Vector3(delta.x, 0f, delta.z);
                    float forwardDist = Vector3.Dot(horiz, dir);
                    if (forwardDist < -0.45f || forwardDist > 1.45f) continue;

                    float lateralDist = (horiz - dir * forwardDist).magnitude;
                    if (lateralDist > 0.92f) continue;

                    float score = Mathf.Abs(forwardDist) + lateralDist * 1.4f + dy * 0.55f;
                    if (score < bestScore)
                    {
                        bestScore = score;
                        bestPort = port;
                    }
                }
            }

            if (bestPort != null)
            {
                ConveyorDockEndpoint ep = new ConveyorDockEndpoint();
                ep.MachinePort = bestPort;
                ep.TargetWorldPos = bestPort.WorldPosition;
                ep.DisplayName = ResolvePortOwnerDisplayName(bestPort.OwnerMachine);
                return ep;
            }

            // 2. 若未匹配到机器端口，匹配紧邻的原版储物箱 Storage_Small
            Storage_Small bestStorage = null;
            float bestStorageScore = float.MaxValue;
            Vector3 bestStorageTargetPos = Vector3.zero;

            for (int i = 0; i < CachedStorages.Count; i++)
            {
                Storage_Small st = CachedStorages[i];
                if (st == null || !st.gameObject.activeInHierarchy) continue;

                Vector3 stPos = st.transform.position + Vector3.up * 0.45f;
                Vector3 delta = stPos - mouthWorldPos;
                float dy = Mathf.Abs(delta.y);
                if (dy > 0.95f) continue;

                Vector3 horiz = new Vector3(delta.x, 0f, delta.z);
                float forwardDist = Vector3.Dot(horiz, dir);
                if (forwardDist < 0.05f || forwardDist > 1.45f) continue;

                float lateralDist = (horiz - dir * forwardDist).magnitude;
                if (lateralDist > 0.78f) continue;

                float score = forwardDist + lateralDist * 1.6f + dy * 0.8f;
                if (score < bestStorageScore)
                {
                    bestStorageScore = score;
                    bestStorage = st;
                    bestStorageTargetPos = st.transform.position + Vector3.up * 0.42f;
                }
            }

            if (bestStorage != null)
            {
                VanillaStoragePortAdapter adapter = VanillaStoragePortAdapter.FromStorage(bestStorage);
                if (adapter != null)
                {
                    ConveyorDockEndpoint ep = new ConveyorDockEndpoint();
                    ep.VanillaStorage = bestStorage;
                    ep.StorageAdapter = adapter;
                    ep.TargetWorldPos = bestStorageTargetPos;
                    ep.DisplayName = "储物箱";
                    return ep;
                }
            }

            return default(ConveyorDockEndpoint);
        }

        private static string ResolvePortOwnerDisplayName(Component owner)
        {
            if (owner == null) return "工业设备";
            IndustrialProcessorNode proc = owner as IndustrialProcessorNode;
            if (proc != null && !string.IsNullOrEmpty(proc.displayName)) return proc.displayName;
            if (owner is PrototypeGeneratorAnimator) return "工业原型电机";
            return owner.gameObject != null ? owner.gameObject.name : "工业设备";
        }
    }
}
