using System;
using System.Collections.Generic;
using IndustrialRaft.Client.Presenters;
using IndustrialRaft.Compat;
using IndustrialRaft.Core;
using IndustrialRaft.Machines;
using IndustrialRaft.Systems.Config;
using UnityEngine;

namespace IndustrialRaft.Systems.Fluids
{
    /// <summary>
    /// 通用工业流体管网端口描述（用于所有产水机与缓冲储水罐，避免按机器类型硬编码）。
    /// </summary>
    public struct FluidPipePortDescriptor
    {
        public readonly Vector3 AnchorTileLocalPos;
        public readonly Vector3 OutwardDirLocal;
        public readonly Vector3 FlangeProbeLocalPos;

        public FluidPipePortDescriptor(Vector3 anchorTileLocalPos, Vector3 outwardDirLocal, Vector3 flangeProbeLocalPos)
        {
            AnchorTileLocalPos = anchorTileLocalPos;
            OutwardDirLocal = outwardDirLocal;
            FlangeProbeLocalPos = flangeProbeLocalPos;
        }
    }

    /// <summary>
    /// 通用工业淡水源/缓冲罐管网接入接口：
    /// 任何实现本接口并向 VanillaFluidSupplyAdapter 注册的工业设备，均可被管网内所有耗水设备（超算/洗矿机/电解槽/阳离子炮/洒水器/储水罐）自动发现并抽水，
    /// 同时自动参与相邻原版淡水管的 6 向弯管视觉联动。
    /// </summary>
    public interface IFluidPipeFreshWaterSource
    {
        Transform SourceTransform { get; }
        FluidSourceRole SourceRole { get; }
        float AvailableFreshWater { get; }
        float FreshWaterCapacity { get; }
        float TryDrawFreshWaterHost(float maxNeeded);
        void GetFluidPipePorts(List<FluidPipePortDescriptor> outPorts);
    }

    internal struct FluidSourceHandle
    {
        public Tank VanillaTank;
        public IFluidPipeFreshWaterSource CustomSource;
        public Transform OwnerTransform;
        public FluidSourceRole Role;

        public bool IsValid
        {
            get { return VanillaTank != null || (CustomSource != null && OwnerTransform != null); }
        }

        public float AvailableAmount
        {
            get
            {
                if (VanillaTank != null)
                {
                    return VanillaTank.CurrentTankAmount;
                }
                if (CustomSource != null)
                {
                    return CustomSource.AvailableFreshWater;
                }
                return 0f;
            }
        }

        public float Capacity
        {
            get
            {
                if (VanillaTank != null)
                {
                    return VanillaTank.maxCapacity;
                }
                if (CustomSource != null)
                {
                    return CustomSource.FreshWaterCapacity;
                }
                return 0f;
            }
        }

        public float TryDrawHost(float maxNeeded)
        {
            if (maxNeeded <= 0.01f)
            {
                return 0f;
            }
            if (VanillaTank != null)
            {
                float avail = VanillaTank.CurrentTankAmount;
                if (avail <= 0.01f)
                {
                    return 0f;
                }
                float take = Mathf.Min(avail, maxNeeded);
                if (take > 0.01f)
                {
                    VanillaTank.ModifyTankRPC(-take, null);
                    return take;
                }
                return 0f;
            }
            if (CustomSource != null)
            {
                return CustomSource.TryDrawFreshWaterHost(maxNeeded);
            }
            return 0f;
        }
    }

    internal struct VanillaWaterSinkHandle
    {
        public Tank VanillaTank;
        public Transform OwnerTransform;
        public int Priority;
        public bool IsBuffer;

        public bool IsValid
        {
            get { return VanillaTank != null && OwnerTransform != null; }
        }

        public float CurrentAmount
        {
            get { return VanillaTank != null ? VanillaTank.CurrentTankAmount : 0f; }
        }

        public float Capacity
        {
            get { return VanillaTank != null ? VanillaTank.maxCapacity : 0f; }
        }

        public float TryPushHost(float amount)
        {
            if (amount <= 0.01f || VanillaTank == null || !RaftGameFacade.IsHost)
            {
                return 0f;
            }
            float space = VanillaTank.maxCapacity - VanillaTank.CurrentTankAmount;
            if (space <= 0.01f)
            {
                return 0f;
            }
            float give = Mathf.Min(space, amount);
            if (give <= 0.01f)
            {
                return 0f;
            }
            VanillaTank.SetTankAmount(VanillaTank.CurrentTankAmount + give);
            VanillaTank.SendTankSetValueMessage(null);
            return give;
        }
    }

    /// <summary>
    /// 单台设备入水口的净室管网拓扑求解快照。
    /// 包含连管状态、可达淡水源列表（优先产水端、后缓冲储罐）与可达原版受水目标列表，并提供房主权威抽水、缓冲均衡与按优先级推水入口。
    /// </summary>
    public sealed class WaterInletConnectionStatus
    {
        public bool IsPipeConnected;
        public bool HasWaterSource;
        public bool HasVanillaWaterSink;
        public Vector3 ConnectedPipeWorldPos;
        public int ConnectedPipeCount;
        internal List<FluidSourceHandle> ReachableSources;
        internal List<VanillaWaterSinkHandle> ReachableVanillaSinks;
        internal Block ConnectedPipeBlock;
        internal Mesh TargetPipeMesh;
        internal Vector3 TargetPipeLocalEuler;
        internal bool HasTargetPipeVisual;
        internal Transform QueryMachineTransform;
        internal Vector3 QueryAnchorTileLocalPos;
        internal Vector3 QueryOutwardDirLocal;
        internal Vector3 QueryFlangeProbeLocalPos;

        /// <summary>
        /// 房主权威：按优先级从高到低（用水设备 CriticalConsumer > StandardConsumer > 原版储水箱 BufferTank）向可达原版受水目标推送最多 maxPushBudget 单位淡水。
        /// 若调用方为缓冲储罐（sourceIsBuffer=true），对原版储水箱采用防振荡均衡（2% 死区 + 半差收敛），对原版用水设备直接供水。
        /// </summary>
        public float TryPushFreshWaterToVanillaSinks(
            float maxPushBudget,
            bool sourceIsBuffer,
            float sourceCurrentAmount,
            float sourceCapacity)
        {
            if (maxPushBudget <= 0.01f || !RaftGameFacade.IsHost || ReachableVanillaSinks == null || ReachableVanillaSinks.Count == 0)
            {
                return 0f;
            }

            return VanillaFluidSupplyAdapter.PushToVanillaSinkListHost(
                ReachableVanillaSinks,
                QueryMachineTransform,
                maxPushBudget,
                sourceIsBuffer,
                sourceCurrentAmount,
                sourceCapacity);
        }

        /// <summary>
        /// 房主权威：从与本设备入水口通过原版淡水管连通的所有淡水源（原版净水器/水箱 + 工业反渗透净水机/储水罐）中抽取最多 maxNeeded 单位淡水。
        /// 优先抽取产水端（Producer），停机或断电时自动无缝由缓冲储水罐（Buffer）兜底供水。
        /// </summary>
        public float TryDrawFreshWater(float maxNeeded)
        {
            if (maxNeeded <= 0.01f || !RaftGameFacade.IsHost)
            {
                return 0f;
            }
            if (ReachableSources == null || ReachableSources.Count == 0)
            {
                return 0f;
            }

            float totalDrawn = 0f;
            for (int i = 0; i < ReachableSources.Count && totalDrawn < maxNeeded - 0.01f; i++)
            {
                FluidSourceHandle src = ReachableSources[i];
                if (!src.IsValid || src.OwnerTransform == QueryMachineTransform)
                {
                    continue;
                }

                float take = src.TryDrawHost(maxNeeded - totalDrawn);
                if (take > 0.01f)
                {
                    totalDrawn += take;
                }
            }

            return totalDrawn;
        }

        /// <summary>
        /// 房主权威（专供缓冲储水罐调用）：
        /// 1. 优先从可达的产水端（Producer：工业反渗透净水机、原版电动净水器）直接吸入淡水；
        /// 2. 剩余额度可从液位显著更高的其他缓冲储水罐按防振荡均衡算法补水。
        /// </summary>
        public float TryDrawFreshWaterForBuffer(float maxNeeded, float myCurrentAmount, float myCapacity)
        {
            if (maxNeeded <= 0.01f || !RaftGameFacade.IsHost)
            {
                return 0f;
            }
            if (ReachableSources == null || ReachableSources.Count == 0)
            {
                return 0f;
            }

            float totalDrawn = 0f;

            // Phase 1: 优先从产水端（Producer）直接抽水
            for (int i = 0; i < ReachableSources.Count && totalDrawn < maxNeeded - 0.01f; i++)
            {
                FluidSourceHandle src = ReachableSources[i];
                if (!src.IsValid || src.OwnerTransform == QueryMachineTransform || src.Role != FluidSourceRole.Producer)
                {
                    continue;
                }

                float take = src.TryDrawHost(maxNeeded - totalDrawn);
                if (take > 0.01f)
                {
                    totalDrawn += take;
                }
            }

            // Phase 2: 若仍有空间，按防振荡均衡算法从液位更高的其他缓冲罐补水
            for (int i = 0; i < ReachableSources.Count && totalDrawn < maxNeeded - 0.01f; i++)
            {
                FluidSourceHandle src = ReachableSources[i];
                if (!src.IsValid || src.OwnerTransform == QueryMachineTransform || src.Role != FluidSourceRole.Buffer)
                {
                    continue;
                }

                float eqAmount = IndustrialWaterTankLogic.ComputeEqualizationTransfer(
                    src.AvailableAmount,
                    src.Capacity,
                    myCurrentAmount + totalDrawn,
                    myCapacity,
                    maxNeeded - totalDrawn);
                if (eqAmount > 0.01f)
                {
                    float take = src.TryDrawHost(eqAmount);
                    if (take > 0.01f)
                    {
                        totalDrawn += take;
                    }
                }
            }

            return totalDrawn;
        }
    }

    /// <summary>
    /// 原版 Raft 流体管网与水容器运行时适配器：
    /// 1. 基于净室拓扑求解器 WaterPipeNetworkSolver 与 BlockCreator.GetPlacedBlocks() 扫描原版淡水管网与淡水源，
    ///    零编译期依赖原版 Pipe/Bitmask 类型；
    /// 2. 通过按需加载的 64 项原版水管道网格表驱动相邻 Placeable_Pipe_Water 自行弯折/三通/十字/直通接入工业设备法兰；
    /// 3. 支持玩家手持原版水杯/水瓶/水壶按 E 手动向设备注入淡水或海水，并自动返还空容器。
    /// </summary>
    public static class VanillaFluidSupplyAdapter
    {
        private const float SnapshotCacheTtlSeconds = 0.75f;
        private const float PipeCenterlineHeight = 0.14f;

        private sealed class RegisteredMachineInlet
        {
            public Transform MachineTransform;
            public Vector3 AnchorTileLocalPos;
            public Vector3 OutwardDirLocal;
            public Vector3 FlangeProbeLocalPos;
        }

        internal sealed class RaftWaterNetworkSnapshot
        {
            public float Timestamp;
            public int LastPlacedBlockCount;
            public Transform Pivot;
            public readonly List<WaterPipeNode> PipeNodes = new List<WaterPipeNode>();
            public readonly List<Block> PipeBlocks = new List<Block>();
            public readonly List<WaterSourcePort> SourcePorts = new List<WaterSourcePort>();
            public readonly List<Transform> SourcePortTransforms = new List<Transform>();
            public readonly List<Vector3> SourcePortRayTargets = new List<Vector3>();
            public readonly List<FluidSourceHandle> SourcesById = new List<FluidSourceHandle>();
            public readonly List<WaterSourcePort> SinkPorts = new List<WaterSourcePort>();
            public readonly List<Transform> SinkPortTransforms = new List<Transform>();
            public readonly List<Vector3> SinkPortRayTargets = new List<Vector3>();
            public readonly List<VanillaWaterSinkHandle> SinksById = new List<VanillaWaterSinkHandle>();
            public readonly List<WaterSourcePort> VisualPorts = new List<WaterSourcePort>();
            public readonly List<Vector3> VisualPortRayTargets = new List<Vector3>();
            public readonly List<Transform> VisualPortIgnoreTransforms = new List<Transform>();
        }

        private static readonly Dictionary<Transform, RaftWaterNetworkSnapshot> _cachedSnapshots =
            new Dictionary<Transform, RaftWaterNetworkSnapshot>();
        private static readonly Dictionary<int, bool> _vanillaItemHasWaterSinkSocket =
            new Dictionary<int, bool>();
        private static readonly List<RegisteredMachineInlet> _registeredMachineInlets = new List<RegisteredMachineInlet>();
        private static readonly List<IFluidPipeFreshWaterSource> _registeredFluidSources = new List<IFluidPipeFreshWaterSource>();

        static VanillaFluidSupplyAdapter()
        {
            RaftGameFacade.OnSessionCleanup += HandleSessionCleanup;
        }

        private static void HandleSessionCleanup()
        {
            _cachedSnapshots.Clear();
            _vanillaItemHasWaterSinkSocket.Clear();
            _registeredMachineInlets.Clear();
            _registeredFluidSources.Clear();
        }

        /// <summary>
        /// 注册一台工业淡水源或缓冲储水罐（自动接入管网供水与 6 向弯管视觉）。
        /// </summary>
        public static void RegisterFluidSource(IFluidPipeFreshWaterSource source)
        {
            if (source == null || source.SourceTransform == null)
            {
                return;
            }
            for (int i = _registeredFluidSources.Count - 1; i >= 0; i--)
            {
                IFluidPipeFreshWaterSource existing = _registeredFluidSources[i];
                if (existing == null || existing.SourceTransform == null)
                {
                    _registeredFluidSources.RemoveAt(i);
                    continue;
                }
                if (existing == source || existing.SourceTransform == source.SourceTransform)
                {
                    _registeredFluidSources[i] = source;
                    _cachedSnapshots.Clear();
                    return;
                }
            }
            _registeredFluidSources.Add(source);
            _cachedSnapshots.Clear();
        }

        /// <summary>
        /// 注销一台工业淡水源或缓冲储水罐并立即失效管网快照缓存。
        /// </summary>
        public static void UnregisterFluidSource(IFluidPipeFreshWaterSource source)
        {
            for (int i = _registeredFluidSources.Count - 1; i >= 0; i--)
            {
                IFluidPipeFreshWaterSource existing = _registeredFluidSources[i];
                if (existing == null || existing.SourceTransform == null || existing == source)
                {
                    _registeredFluidSources.RemoveAt(i);
                }
            }
            _cachedSnapshots.Clear();
        }

        internal static void InvalidateSnapshot()
        {
            _cachedSnapshots.Clear();
        }

        /// <summary>
        /// 注册一台活跃工业设备的入水口，使其参与相邻原版淡水管的 6 向弯管视觉位掩码计算。
        /// </summary>
        public static void RegisterMachineInlet(
            Transform machineTransform,
            Vector3 anchorTileLocalPos,
            Vector3 outwardDirLocal,
            Vector3 flangeProbeLocalPos)
        {
            if (machineTransform == null)
            {
                return;
            }

            for (int i = _registeredMachineInlets.Count - 1; i >= 0; i--)
            {
                RegisteredMachineInlet existing = _registeredMachineInlets[i];
                if (existing == null || existing.MachineTransform == null)
                {
                    _registeredMachineInlets.RemoveAt(i);
                    continue;
                }
                if (existing.MachineTransform == machineTransform)
                {
                    existing.AnchorTileLocalPos = anchorTileLocalPos;
                    existing.OutwardDirLocal = outwardDirLocal;
                    existing.FlangeProbeLocalPos = flangeProbeLocalPos;
                    _cachedSnapshots.Clear();
                    return;
                }
            }

            RegisteredMachineInlet entry = new RegisteredMachineInlet();
            entry.MachineTransform = machineTransform;
            entry.AnchorTileLocalPos = anchorTileLocalPos;
            entry.OutwardDirLocal = outwardDirLocal;
            entry.FlangeProbeLocalPos = flangeProbeLocalPos;
            _registeredMachineInlets.Add(entry);
            _cachedSnapshots.Clear();
        }

        /// <summary>
        /// 注销一台工业设备的入水口并立即使管网快照缓存失效。
        /// </summary>
        public static void UnregisterMachineInlet(Transform machineTransform)
        {
            for (int i = _registeredMachineInlets.Count - 1; i >= 0; i--)
            {
                RegisteredMachineInlet existing = _registeredMachineInlets[i];
                if (existing == null || existing.MachineTransform == null || existing.MachineTransform == machineTransform)
                {
                    _registeredMachineInlets.RemoveAt(i);
                }
            }
            _cachedSnapshots.Clear();
        }

        internal static RaftWaterNetworkSnapshot GetOrBuildSnapshot(Transform pivot)
        {
            if (pivot == null)
            {
                return null;
            }

            float now = Time.unscaledTime;
            List<Block> placed = BlockCreator.GetPlacedBlocks();
            int placedCount = placed != null ? placed.Count : 0;
            RaftWaterNetworkSnapshot cached;
            if (_cachedSnapshots.TryGetValue(pivot, out cached)
                && cached != null
                && cached.LastPlacedBlockCount == placedCount
                && (now - cached.Timestamp) <= SnapshotCacheTtlSeconds)
            {
                return cached;
            }

            RaftWaterNetworkSnapshot snap = BuildSnapshot(pivot, null);
            _cachedSnapshots[pivot] = snap;
            return snap;
        }

        internal static RaftWaterNetworkSnapshot BuildSnapshot(Transform pivot, Transform excludingMachine)
        {
            if (pivot == null)
            {
                return null;
            }

            ushort targetShipId = RaftGameFacade.GetShipId(pivot);
            bool buildVisualPorts = RuntimeServices.HasClient;
            WaterNetworkConfig waterCfg = GameConfigStore.GetWaterNetworkConfig();
            RaftWaterNetworkSnapshot snap = new RaftWaterNetworkSnapshot();
            snap.Timestamp = Time.unscaledTime;
            snap.Pivot = pivot;

            List<Block> placed = BlockCreator.GetPlacedBlocks();
            snap.LastPlacedBlockCount = placed != null ? placed.Count : 0;
            bool skipShipCheck = !ShipContextCompat.HasMultipleShips && targetShipId == 0;
            if (placed != null)
            {
                for (int i = 0; i < placed.Count; i++)
                {
                    Block b = placed[i];
                    if (b == null || b.gameObject == null || !b.gameObject.activeInHierarchy || b.buildableItem == null)
                    {
                        continue;
                    }
                    if (!skipShipCheck && RaftGameFacade.GetShipId(b.transform) != targetShipId)
                    {
                        continue;
                    }

                    string uname = b.buildableItem.UniqueName;
                    if (WaterPipeNetworkSolver.IsVanillaWaterPipeItemName(uname))
                    {
                        Vector3 localInPivot = pivot.InverseTransformPoint(b.transform.position);
                        GridVec3 snapped = GridVec3.SnapToRaftPipeGrid(localInPivot.x, localInPivot.y, localInPivot.z);
                        int id = snap.PipeNodes.Count;
                        snap.PipeNodes.Add(new WaterPipeNode(id, snapped));
                        snap.PipeBlocks.Add(b);
                    }
                    else if (WaterPipeNetworkSolver.IsVanillaWaterTankItemName(uname))
                    {
                        // 原版储水箱双端接管几何：Output 位于 (-1.5, 0, 0) 朝 +Z；Input 位于 (0, 0, 0) 朝 +Z
                        Vector3 outputPortWorld = b.transform.TransformPoint(new Vector3(-1.5f, 0f, 0f));
                        Vector3 inputPortWorld = b.transform.TransformPoint(Vector3.zero);
                        Vector3 portDirWorld = b.transform.forward;

                        if (buildVisualPorts)
                        {
                            Vector3 upOffset = b.transform.up * PipeCenterlineHeight;
                            AddVisualPort(snap, pivot, -1, outputPortWorld, portDirWorld, outputPortWorld + upOffset, b.transform);
                            AddVisualPort(snap, pivot, -1, inputPortWorld, portDirWorld, inputPortWorld + upOffset, b.transform);
                        }

                        Placeable_Tank pt = b.GetComponent<Placeable_Tank>();
                        Tank t = pt != null ? pt.tank : b.GetComponentInChildren<Tank>();
                        if (t != null)
                        {
                            Vector3 upOffset = b.transform.up * PipeCenterlineHeight;
                            int sourceId = snap.SourcesById.Count;
                            FluidSourceHandle handle = new FluidSourceHandle();
                            handle.VanillaTank = t;
                            handle.OwnerTransform = b.transform;
                            handle.Role = FluidSourceRole.Buffer;
                            snap.SourcesById.Add(handle);
                            AddSourcePort(snap, pivot, sourceId, FluidSourceRole.Buffer, b.transform, outputPortWorld, portDirWorld, outputPortWorld + upOffset);
                            AddSourcePort(snap, pivot, sourceId, FluidSourceRole.Buffer, b.transform, inputPortWorld, portDirWorld, inputPortWorld + upOffset);

                            int sinkId = snap.SinksById.Count;
                            VanillaWaterSinkHandle sinkHandle = new VanillaWaterSinkHandle();
                            sinkHandle.VanillaTank = t;
                            sinkHandle.OwnerTransform = b.transform;
                            sinkHandle.Priority = waterCfg != null ? waterCfg.ResolveSinkPriority(uname, true) : 0;
                            sinkHandle.IsBuffer = true;
                            snap.SinksById.Add(sinkHandle);
                            AddSinkPort(snap, pivot, sinkId, b.transform, inputPortWorld, portDirWorld, inputPortWorld + upOffset);
                            AddSinkPort(snap, pivot, sinkId, b.transform, outputPortWorld, portDirWorld, outputPortWorld + upOffset);
                        }
                    }
                    else if (WaterPipeNetworkSolver.IsVanillaElectricPurifierItemName(uname))
                    {
                        // 原版电动净水器出水口位于原点 (0, 0, 0) 朝 -X (-transform.right)
                        Vector3 outputPortWorld = b.transform.position;
                        Vector3 portDirWorld = -b.transform.right;

                        if (buildVisualPorts)
                        {
                            Vector3 upOffset = b.transform.up * PipeCenterlineHeight;
                            AddVisualPort(snap, pivot, -1, outputPortWorld, portDirWorld, outputPortWorld + upOffset, b.transform);
                        }

                        Electric_Purifier ep = b.GetComponent<Electric_Purifier>();
                        Tank t = ep != null ? ep.tank : b.GetComponentInChildren<Tank>();
                        if (t != null)
                        {
                            int sourceId = snap.SourcesById.Count;
                            FluidSourceHandle handle = new FluidSourceHandle();
                            handle.VanillaTank = t;
                            handle.OwnerTransform = b.transform;
                            handle.Role = FluidSourceRole.Producer;
                            snap.SourcesById.Add(handle);
                            Vector3 upOffset = b.transform.up * PipeCenterlineHeight;
                            AddSourcePort(snap, pivot, sourceId, FluidSourceRole.Producer, b.transform, outputPortWorld, portDirWorld, outputPortWorld + upOffset);
                        }
                    }
                    else if (WaterPipeNetworkSolver.IsVanillaSprinklerItemName(uname))
                    {
                        // 原版洒水器入水口位于原点 (0, 0, 0) 朝 -Z (-transform.forward)：既是视觉端口，也是高优先级原版受水目标
                        Vector3 inputPortWorld = b.transform.position;
                        Vector3 portDirWorld = -b.transform.forward;
                        Vector3 upOffset = b.transform.up * PipeCenterlineHeight;

                        if (buildVisualPorts)
                        {
                            AddVisualPort(snap, pivot, -1, inputPortWorld, portDirWorld, inputPortWorld + upOffset, b.transform);
                        }

                        Sprinkler sp = b.GetComponent<Sprinkler>();
                        Tank t = sp != null ? sp.waterTank : b.GetComponentInChildren<Tank>();
                        if (t != null)
                        {
                            int sinkId = snap.SinksById.Count;
                            VanillaWaterSinkHandle sinkHandle = new VanillaWaterSinkHandle();
                            sinkHandle.VanillaTank = t;
                            sinkHandle.OwnerTransform = b.transform;
                            sinkHandle.Priority = waterCfg != null ? waterCfg.ResolveSinkPriority(uname, false) : 0;
                            sinkHandle.IsBuffer = false;
                            snap.SinksById.Add(sinkHandle);
                            AddSinkPort(snap, pivot, sinkId, b.transform, inputPortWorld, portDirWorld, inputPortWorld + upOffset);
                        }
                    }
                    else
                    {
                        // 跳过 IndustrialRaft 自定义物品，并按原版 UniqueIndex 缓存是否含 PipeSocket_Tank，避免对 ~1000 个普通方块每帧 GetComponentsInChildren
                        int itemIdx = b.buildableItem.UniqueIndex;
                        if (itemIdx >= 29000 || (!string.IsNullOrEmpty(uname) && uname.StartsWith("IR_", StringComparison.Ordinal)))
                        {
                            continue;
                        }
                        bool mayHaveSocket;
                        if (_vanillaItemHasWaterSinkSocket.TryGetValue(itemIdx, out mayHaveSocket) && !mayHaveSocket)
                        {
                            continue;
                        }
                        bool foundAny = AddGenericVanillaWaterSinkSockets(snap, pivot, b.transform, uname, waterCfg, buildVisualPorts);
                        if (!_vanillaItemHasWaterSinkSocket.ContainsKey(itemIdx))
                        {
                            _vanillaItemHasWaterSinkSocket[itemIdx] = foundAny;
                        }
                    }
                }
            }

            // 将所有已注册的工业淡水源/缓冲储水罐加入 SourcePorts 与 VisualPorts（通用接口，零按机型特判）
            List<FluidPipePortDescriptor> portScratch = new List<FluidPipePortDescriptor>(4);
            for (int i = _registeredFluidSources.Count - 1; i >= 0; i--)
            {
                IFluidPipeFreshWaterSource src = _registeredFluidSources[i];
                if (src == null || src.SourceTransform == null)
                {
                    _registeredFluidSources.RemoveAt(i);
                    continue;
                }
                Transform srcTf = src.SourceTransform;
                if (srcTf == excludingMachine || srcTf.gameObject == null || !srcTf.gameObject.activeInHierarchy)
                {
                    continue;
                }
                if (RaftGameFacade.GetShipId(srcTf) != targetShipId)
                {
                    continue;
                }

                portScratch.Clear();
                src.GetFluidPipePorts(portScratch);
                if (portScratch.Count == 0)
                {
                    continue;
                }

                int sourceId = snap.SourcesById.Count;
                FluidSourceHandle handle = new FluidSourceHandle();
                handle.CustomSource = src;
                handle.OwnerTransform = srcTf;
                handle.Role = src.SourceRole;
                snap.SourcesById.Add(handle);

                for (int p = 0; p < portScratch.Count; p++)
                {
                    FluidPipePortDescriptor desc = portScratch[p];
                    Vector3 anchorWorld = srcTf.TransformPoint(desc.AnchorTileLocalPos);
                    Vector3 outDirWorld = srcTf.TransformDirection(desc.OutwardDirLocal);
                    Vector3 flangeProbeWorld = srcTf.TransformPoint(desc.FlangeProbeLocalPos);

                    AddSourcePort(snap, pivot, sourceId, src.SourceRole, srcTf, anchorWorld, outDirWorld, flangeProbeWorld);
                    if (buildVisualPorts)
                    {
                        AddVisualPort(snap, pivot, -1, anchorWorld, outDirWorld, flangeProbeWorld, srcTf);
                    }
                }
            }

            // 将所有活跃的工业设备入水口加入 VisualPorts（仅客户端弯管视觉需要，ServerOnly 跳过）
            if (buildVisualPorts)
            {
                for (int i = _registeredMachineInlets.Count - 1; i >= 0; i--)
                {
                    RegisteredMachineInlet reg = _registeredMachineInlets[i];
                    if (reg == null || reg.MachineTransform == null)
                    {
                        _registeredMachineInlets.RemoveAt(i);
                        continue;
                    }
                    if (reg.MachineTransform == excludingMachine)
                    {
                        continue;
                    }
                    if (reg.MachineTransform.gameObject == null || !reg.MachineTransform.gameObject.activeInHierarchy)
                    {
                        continue;
                    }
                    if (RaftGameFacade.GetShipId(reg.MachineTransform) != targetShipId)
                    {
                        continue;
                    }

                    Vector3 anchorWorld = reg.MachineTransform.TransformPoint(reg.AnchorTileLocalPos);
                    Vector3 outDirWorld = reg.MachineTransform.TransformDirection(reg.OutwardDirLocal);
                    Vector3 flangeProbeWorld = reg.MachineTransform.TransformPoint(reg.FlangeProbeLocalPos);
                    AddVisualPort(snap, pivot, -1, anchorWorld, outDirWorld, flangeProbeWorld, reg.MachineTransform);
                }
            }

            return snap;
        }

        private static void AddSinkPort(
            RaftWaterNetworkSnapshot snap,
            Transform pivot,
            int sinkId,
            Transform sinkTransform,
            Vector3 portWorldPos,
            Vector3 portOutDirWorld,
            Vector3 rayTargetWorld)
        {
            Vector3 localPos = pivot.InverseTransformPoint(portWorldPos);
            Vector3 localDir = pivot.InverseTransformDirection(portOutDirWorld);
            int outDirX;
            int outDirZ;
            if (!WaterPipeNetworkSolver.QuantizeCardinalXZ(localDir.x, localDir.z, out outDirX, out outDirZ))
            {
                return;
            }

            GridVec3 snapped = GridVec3.SnapToRaftPipeGrid(localPos.x, localPos.y, localPos.z);
            snap.SinkPorts.Add(new WaterSourcePort(sinkId, snapped, outDirX, outDirZ));
            snap.SinkPortTransforms.Add(sinkTransform);
            snap.SinkPortRayTargets.Add(rayTargetWorld);
        }

        private static bool AddGenericVanillaWaterSinkSockets(
            RaftWaterNetworkSnapshot snap,
            Transform pivot,
            Transform ownerTransform,
            string ownerUniqueName,
            WaterNetworkConfig waterCfg,
            bool buildVisualPorts)
        {
            PipeSocket_Tank[] sockets = ownerTransform.GetComponentsInChildren<PipeSocket_Tank>(true);
            if (sockets == null || sockets.Length == 0)
            {
                return false;
            }

            Vector3 upOffset = ownerTransform.up * PipeCenterlineHeight;
            for (int s = 0; s < sockets.Length; s++)
            {
                PipeSocket_Tank sock = sockets[s];
                if (sock == null || sock.transform == null || sock.connectedTank == null)
                {
                    continue;
                }
                if (sock.socketType != PipeSocketType.Input_Water)
                {
                    continue;
                }

                int sinkId = snap.SinksById.Count;
                VanillaWaterSinkHandle sinkHandle = new VanillaWaterSinkHandle();
                sinkHandle.VanillaTank = sock.connectedTank;
                sinkHandle.OwnerTransform = ownerTransform;
                sinkHandle.Priority = waterCfg != null ? waterCfg.ResolveSinkPriority(ownerUniqueName, false) : 0;
                sinkHandle.IsBuffer = false;
                snap.SinksById.Add(sinkHandle);

                Vector3 portWorld = sock.transform.position;
                Vector3 localPos = pivot.InverseTransformPoint(portWorld);
                float nearestFloorY = Mathf.Round(localPos.y / GridVec3.VerticalStep) * GridVec3.VerticalStep;
                Vector3 rayTarget = Mathf.Abs(localPos.y - nearestFloorY) < 0.05f
                    ? (portWorld + upOffset)
                    : portWorld;

                BitmaskTile bt = sock.GetComponent<BitmaskTile>();
                if (bt != null && bt.axisConnection != Axis.All && bt.axisConnection != Axis.None)
                {
                    Vector3 axisDir = Vector3.zero;
                    bool hasHorizontalDir = true;
                    switch (bt.axisConnection)
                    {
                        case Axis.X: axisDir = sock.transform.right; break;
                        case Axis.NX: axisDir = -sock.transform.right; break;
                        case Axis.Z: axisDir = sock.transform.forward; break;
                        case Axis.NZ: axisDir = -sock.transform.forward; break;
                        default: hasHorizontalDir = false; break;
                    }
                    if (hasHorizontalDir)
                    {
                        AddSinkPort(snap, pivot, sinkId, ownerTransform, portWorld, axisDir, rayTarget);
                        if (buildVisualPorts)
                        {
                            AddVisualPort(snap, pivot, -1, portWorld, axisDir, rayTarget, ownerTransform);
                        }
                    }
                }
                else
                {
                    Vector3[] dirs = new Vector3[]
                    {
                        sock.transform.forward,
                        -sock.transform.forward,
                        sock.transform.right,
                        -sock.transform.right
                    };
                    for (int d = 0; d < dirs.Length; d++)
                    {
                        AddSinkPort(snap, pivot, sinkId, ownerTransform, portWorld, dirs[d], rayTarget);
                        if (buildVisualPorts)
                        {
                            AddVisualPort(snap, pivot, -1, portWorld, dirs[d], rayTarget, ownerTransform);
                        }
                    }
                }
            }
            return true;
        }

        internal static float PushToVanillaSinkListHost(
            List<VanillaWaterSinkHandle> sinks,
            Transform excludingOwner,
            float maxPushBudget,
            bool sourceIsBuffer,
            float sourceCurrentAmount,
            float sourceCapacity)
        {
            if (maxPushBudget <= 0.01f || !RaftGameFacade.IsHost || sinks == null || sinks.Count == 0)
            {
                return 0f;
            }

            List<WaterSinkDemand> demands = new List<WaterSinkDemand>(sinks.Count);
            for (int i = 0; i < sinks.Count; i++)
            {
                VanillaWaterSinkHandle sink = sinks[i];
                if (!sink.IsValid || sink.OwnerTransform == excludingOwner)
                {
                    continue;
                }
                demands.Add(new WaterSinkDemand(
                    i,
                    sink.Priority,
                    sink.IsBuffer,
                    sink.CurrentAmount,
                    sink.Capacity));
            }

            WaterNetworkConfig waterCfg = GameConfigStore.GetWaterNetworkConfig();
            float deadband = waterCfg != null
                ? waterCfg.EqualizationDeadbandRatio
                : IndustrialWaterTankLogic.EqualizationDeadbandRatio;

            List<WaterSinkAllocation> allocations = WaterPipeNetworkSolver.AllocateWaterByPriority(
                maxPushBudget,
                demands,
                sourceIsBuffer,
                sourceCurrentAmount,
                sourceCapacity,
                deadband);

            float totalPushed = 0f;
            for (int i = 0; i < allocations.Count; i++)
            {
                WaterSinkAllocation alloc = allocations[i];
                if (alloc.SinkIndex < 0 || alloc.SinkIndex >= sinks.Count || alloc.Amount <= 0.01f)
                {
                    continue;
                }
                float pushed = sinks[alloc.SinkIndex].TryPushHost(alloc.Amount);
                if (pushed > 0.01f)
                {
                    totalPushed += pushed;
                }
            }
            return totalPushed;
        }

        /// <summary>
        /// 房主权威（多端口合并版，专供工业储水罐等双口设备）：
        /// 合并多个端口可达的原版受水目标并按 Tank 去重，在全局统一按优先级从高到低推水。
        /// </summary>
        public static float TryPushFreshWaterToVanillaSinksAcrossPorts(
            WaterInletConnectionStatus statusA,
            WaterInletConnectionStatus statusB,
            Transform excludingOwner,
            float maxPushBudget,
            bool sourceIsBuffer,
            float sourceCurrentAmount,
            float sourceCapacity)
        {
            if (maxPushBudget <= 0.01f || !RaftGameFacade.IsHost)
            {
                return 0f;
            }

            List<VanillaWaterSinkHandle> merged = new List<VanillaWaterSinkHandle>();
            HashSet<Tank> seenTanks = new HashSet<Tank>();
            WaterInletConnectionStatus[] statuses = new WaterInletConnectionStatus[] { statusA, statusB };
            for (int s = 0; s < statuses.Length; s++)
            {
                WaterInletConnectionStatus st = statuses[s];
                if (st == null || st.ReachableVanillaSinks == null)
                {
                    continue;
                }
                for (int i = 0; i < st.ReachableVanillaSinks.Count; i++)
                {
                    VanillaWaterSinkHandle h = st.ReachableVanillaSinks[i];
                    if (!h.IsValid || h.OwnerTransform == excludingOwner)
                    {
                        continue;
                    }
                    if (seenTanks.Add(h.VanillaTank))
                    {
                        merged.Add(h);
                    }
                }
            }

            if (merged.Count == 0)
            {
                return 0f;
            }

            return PushToVanillaSinkListHost(
                merged,
                excludingOwner,
                maxPushBudget,
                sourceIsBuffer,
                sourceCurrentAmount,
                sourceCapacity);
        }

        private static void AddSourcePort(
            RaftWaterNetworkSnapshot snap,
            Transform pivot,
            int sourceId,
            FluidSourceRole role,
            Transform sourceTransform,
            Vector3 portWorldPos,
            Vector3 portOutDirWorld,
            Vector3 rayTargetWorld)
        {
            Vector3 localPos = pivot.InverseTransformPoint(portWorldPos);
            Vector3 localDir = pivot.InverseTransformDirection(portOutDirWorld);
            int outDirX;
            int outDirZ;
            if (!WaterPipeNetworkSolver.QuantizeCardinalXZ(localDir.x, localDir.z, out outDirX, out outDirZ))
            {
                return;
            }

            GridVec3 snapped = GridVec3.SnapToRaftPipeGrid(localPos.x, localPos.y, localPos.z);
            snap.SourcePorts.Add(new WaterSourcePort(sourceId, snapped, outDirX, outDirZ, role));
            snap.SourcePortTransforms.Add(sourceTransform);
            snap.SourcePortRayTargets.Add(rayTargetWorld);
        }

        private static void AddVisualPort(
            RaftWaterNetworkSnapshot snap,
            Transform pivot,
            int portId,
            Vector3 portWorldPos,
            Vector3 portOutDirWorld,
            Vector3 rayTargetWorld,
            Transform ignoreTransform)
        {
            Vector3 localPos = pivot.InverseTransformPoint(portWorldPos);
            Vector3 localDir = pivot.InverseTransformDirection(portOutDirWorld);
            int outDirX;
            int outDirZ;
            if (!WaterPipeNetworkSolver.QuantizeCardinalXZ(localDir.x, localDir.z, out outDirX, out outDirZ))
            {
                return;
            }

            GridVec3 snapped = GridVec3.SnapToRaftPipeGrid(localPos.x, localPos.y, localPos.z);
            snap.VisualPorts.Add(new WaterSourcePort(portId, snapped, outDirX, outDirZ));
            snap.VisualPortRayTargets.Add(rayTargetWorld);
            snap.VisualPortIgnoreTransforms.Add(ignoreTransform);
        }

        internal static int FindPipeBlockIndex(RaftWaterNetworkSnapshot snap, Block targetBlock)
        {
            if (snap == null || targetBlock == null)
            {
                return -1;
            }
            for (int i = 0; i < snap.PipeBlocks.Count; i++)
            {
                if (snap.PipeBlocks[i] == targetBlock)
                {
                    return i;
                }
            }
            return -1;
        }

        internal static int ComputePipeVisualMaskInSnapshot(
            RaftWaterNetworkSnapshot snap,
            int pipeIndex,
            bool hasExtraPort,
            WaterSourcePort extraPort,
            Vector3 extraRayTargetWorld,
            Transform extraIgnoreTransform)
        {
            if (snap == null || pipeIndex < 0 || pipeIndex >= snap.PipeNodes.Count)
            {
                return 0;
            }

            IList<WaterSourcePort> ports = snap.VisualPorts;
            int baseCount = snap.VisualPorts.Count;

            if (hasExtraPort)
            {
                bool alreadyPresent = false;
                for (int i = 0; i < baseCount; i++)
                {
                    if (snap.VisualPortIgnoreTransforms[i] == extraIgnoreTransform
                        && snap.VisualPorts[i].AnchorSnappedPos.Equals(extraPort.AnchorSnappedPos)
                        && snap.VisualPorts[i].OutDirX == extraPort.OutDirX
                        && snap.VisualPorts[i].OutDirZ == extraPort.OutDirZ)
                    {
                        alreadyPresent = true;
                        break;
                    }
                }

                if (!alreadyPresent)
                {
                    List<WaterSourcePort> extended = new List<WaterSourcePort>(baseCount + 1);
                    for (int i = 0; i < baseCount; i++)
                    {
                        extended.Add(snap.VisualPorts[i]);
                    }
                    extended.Add(extraPort);
                    ports = extended;
                }
                else
                {
                    hasExtraPort = false;
                }
            }

            return WaterPipeNetworkSolver.ComputePipeVisualBitmask(
                pipeIndex,
                snap.PipeNodes,
                ports,
                delegate(int aIdx, int bIdx)
                {
                    Block ba = snap.PipeBlocks[aIdx];
                    Block bb = snap.PipeBlocks[bIdx];
                    if (ba == null || bb == null)
                    {
                        return false;
                    }
                    return HasLineOfSight(ba.transform.position, bb.transform.position, ba.transform, bb.transform);
                },
                delegate(int pIdx, int portIdx)
                {
                    Block bp = snap.PipeBlocks[pIdx];
                    if (bp == null)
                    {
                        return false;
                    }
                    if (hasExtraPort && portIdx == baseCount)
                    {
                        return HasLineOfSight(bp.transform.position, extraRayTargetWorld, bp.transform, extraIgnoreTransform);
                    }
                    if (portIdx < 0 || portIdx >= baseCount)
                    {
                        return false;
                    }
                    Transform ignoreTf = snap.VisualPortIgnoreTransforms[portIdx];
                    if (ignoreTf == null)
                    {
                        return false;
                    }
                    return HasLineOfSight(bp.transform.position, snap.VisualPortRayTargets[portIdx], bp.transform, ignoreTf);
                });
        }

        /// <summary>
        /// 评估一台工业设备指定入水口是否直连原版淡水管，并通过 6 邻域 BFS + 实体遮挡射线检测寻找所有可达原版淡水源。
        /// 客户端额外由 WaterPipeVisualSyncer 计算相邻原版淡水管的 6 向弯管视觉目标网格；ServerOnly 跳过一切弯管网格计算。
        /// </summary>
        public static WaterInletConnectionStatus EvaluateWaterInletConnection(
            Transform machineTransform,
            Vector3 anchorTileLocalPos,
            Vector3 outwardDirLocal,
            Vector3 flangeProbeLocalPos)
        {
            WaterInletConnectionStatus status = new WaterInletConnectionStatus();
            if (machineTransform == null)
            {
                return status;
            }

            Transform pivot = RaftGameFacade.GetShipPivot(machineTransform);
            if (pivot == null)
            {
                return status;
            }

            RaftWaterNetworkSnapshot snap = GetOrBuildSnapshot(pivot);
            if (snap == null || snap.PipeNodes.Count == 0)
            {
                return status;
            }

            Vector3 anchorWorld = machineTransform.TransformPoint(anchorTileLocalPos);
            Vector3 anchorPivot = pivot.InverseTransformPoint(anchorWorld);
            Vector3 outDirWorld = machineTransform.TransformDirection(outwardDirLocal);
            Vector3 outDirPivot = pivot.InverseTransformDirection(outDirWorld);

            int outDirX;
            int outDirZ;
            if (!WaterPipeNetworkSolver.QuantizeCardinalXZ(outDirPivot.x, outDirPivot.z, out outDirX, out outDirZ))
            {
                return status;
            }

            GridVec3 anchorSnapped = GridVec3.SnapToRaftPipeGrid(anchorPivot.x, anchorPivot.y, anchorPivot.z);
            MachineWaterInletSpec inletSpec = new MachineWaterInletSpec(anchorSnapped, outDirX, outDirZ);
            Vector3 flangeProbeWorld = machineTransform.TransformPoint(flangeProbeLocalPos);

            WaterPipeTopologyResult topo = WaterPipeNetworkSolver.SolveInlet(
                inletSpec,
                snap.PipeNodes,
                snap.SourcePorts,
                snap.SinkPorts,
                delegate(int aIdx, int bIdx)
                {
                    Block ba = snap.PipeBlocks[aIdx];
                    Block bb = snap.PipeBlocks[bIdx];
                    if (ba == null || bb == null)
                    {
                        return false;
                    }
                    return HasLineOfSight(ba.transform.position, bb.transform.position, ba.transform, bb.transform);
                },
                delegate(int pipeIdx)
                {
                    Block bp = snap.PipeBlocks[pipeIdx];
                    if (bp == null)
                    {
                        return false;
                    }
                    // 从开阔的管道中心射向设备外法兰探针，确保即使墙体紧贴设备边缘也能从外部可靠命中
                    return HasLineOfSight(bp.transform.position, flangeProbeWorld, bp.transform, machineTransform);
                },
                delegate(int pipeIdx, int portIdx)
                {
                    Block bp = snap.PipeBlocks[pipeIdx];
                    Transform srcTf = snap.SourcePortTransforms[portIdx];
                    if (bp == null || srcTf == null)
                    {
                        return false;
                    }
                    return HasLineOfSight(bp.transform.position, snap.SourcePortRayTargets[portIdx], bp.transform, srcTf);
                },
                delegate(int pipeIdx, int sinkPortIdx)
                {
                    Block bp = snap.PipeBlocks[pipeIdx];
                    Transform sinkTf = snap.SinkPortTransforms[sinkPortIdx];
                    if (bp == null || sinkTf == null)
                    {
                        return false;
                    }
                    return HasLineOfSight(bp.transform.position, snap.SinkPortRayTargets[sinkPortIdx], bp.transform, sinkTf);
                });

            if (!topo.IsPipeConnected || topo.EntryPipeIndex < 0 || topo.EntryPipeIndex >= snap.PipeBlocks.Count)
            {
                return status;
            }

            Block entryBlock = snap.PipeBlocks[topo.EntryPipeIndex];
            if (entryBlock == null)
            {
                return status;
            }

            status.IsPipeConnected = true;
            status.ConnectedPipeWorldPos = entryBlock.transform.position;
            status.ConnectedPipeCount = topo.VisitedPipeCount;
            status.ConnectedPipeBlock = entryBlock;
            status.QueryMachineTransform = machineTransform;
            status.QueryAnchorTileLocalPos = anchorTileLocalPos;
            status.QueryOutwardDirLocal = outwardDirLocal;
            status.QueryFlangeProbeLocalPos = flangeProbeLocalPos;

            if (RuntimeServices.HasClient)
            {
                WaterSourcePort selfVisualPort = new WaterSourcePort(-1, anchorSnapped, outDirX, outDirZ);
                WaterPipeVisualSyncer.PopulateTargetVisual(
                    status,
                    snap,
                    topo.EntryPipeIndex,
                    selfVisualPort,
                    flangeProbeWorld,
                    machineTransform);
            }

            if (topo.ReachableSourceIds.Count > 0)
            {
                status.ReachableSources = new List<FluidSourceHandle>(topo.ReachableSourceIds.Count);
                for (int i = 0; i < topo.ReachableSourceIds.Count; i++)
                {
                    int sid = topo.ReachableSourceIds[i];
                    if (sid >= 0 && sid < snap.SourcesById.Count)
                    {
                        FluidSourceHandle handle = snap.SourcesById[sid];
                        if (handle.IsValid && handle.OwnerTransform != machineTransform)
                        {
                            status.ReachableSources.Add(handle);
                        }
                    }
                }
                status.HasWaterSource = status.ReachableSources.Count > 0;
            }

            if (topo.ReachableSinkIds.Count > 0)
            {
                status.ReachableVanillaSinks = new List<VanillaWaterSinkHandle>(topo.ReachableSinkIds.Count);
                for (int i = 0; i < topo.ReachableSinkIds.Count; i++)
                {
                    int kid = topo.ReachableSinkIds[i];
                    if (kid >= 0 && kid < snap.SinksById.Count)
                    {
                        VanillaWaterSinkHandle handle = snap.SinksById[kid];
                        if (handle.IsValid && handle.OwnerTransform != machineTransform)
                        {
                            status.ReachableVanillaSinks.Add(handle);
                        }
                    }
                }
                status.HasVanillaWaterSink = status.ReachableVanillaSinks.Count > 0;
            }

            return status;
        }

        public static void ApplyPipeConnectionVisual(
            ref Block trackedPipeBlock,
            Transform machineTransform,
            WaterInletConnectionStatus status)
        {
            WaterPipeVisualSyncer.ApplyPipeConnectionVisual(ref trackedPipeBlock, machineTransform, status);
        }

        public static void EnsureConnectedPipeVisual(WaterInletConnectionStatus status)
        {
            WaterPipeVisualSyncer.EnsureConnectedPipeVisual(status);
        }

        public static void RestorePipeVisualOnDisconnect(Block previousPipeBlock, Transform excludingMachine)
        {
            WaterPipeVisualSyncer.RestorePipeVisualOnDisconnect(previousPipeBlock, excludingMachine);
        }

        private static bool HasLineOfSight(Vector3 worldA, Vector3 worldB, Transform ignoreRootA, Transform ignoreRootB)
        {
            Vector3 delta = worldB - worldA;
            float dist = delta.magnitude;
            if (dist < 0.05f)
            {
                return true;
            }

            Block blockA = ignoreRootA != null ? ignoreRootA.GetComponentInParent<Block>() : null;
            Block blockB = ignoreRootB != null ? ignoreRootB.GetComponentInParent<Block>() : null;

            RaycastHit[] hits = Physics.RaycastAll(
                worldA,
                delta / dist,
                dist * 0.98f,
                LayerMasks.MASK_Block.value,
                QueryTriggerInteraction.Ignore);

            if (hits == null || hits.Length == 0)
            {
                return true;
            }

            for (int i = 0; i < hits.Length; i++)
            {
                Collider col = hits[i].collider;
                if (col == null || col.isTrigger)
                {
                    continue;
                }

                Transform hitTf = col.transform;
                if (IsTransformUnder(hitTf, ignoreRootA) || IsTransformUnder(hitTf, ignoreRootB))
                {
                    continue;
                }

                string hitTag = col.tag;
                if (string.Equals(hitTag, "Pipe", StringComparison.Ordinal)
                    || string.Equals(hitTag, "PipeSocket", StringComparison.Ordinal))
                {
                    continue;
                }

                // 竖向跨层管路允许穿过木筏地板/地基甲板（与原版水管跨层布管一致）
                if (Mathf.Abs(delta.y) > 0.5f
                    && (string.Equals(hitTag, "Floor", StringComparison.Ordinal)
                        || string.Equals(hitTag, "Foundation", StringComparison.Ordinal)))
                {
                    continue;
                }

                Block hitBlock = col.gameObject.GetComponentInParent<Block>();
                if (hitBlock != null && (hitBlock == blockA || hitBlock == blockB))
                {
                    continue;
                }

                return false;
            }

            return true;
        }

        private static bool IsTransformUnder(Transform candidate, Transform root)
        {
            if (candidate == null || root == null)
            {
                return false;
            }
            return candidate == root || candidate.IsChildOf(root);
        }

        /// <summary>
        /// 检测玩家当前手持快捷栏物品是否为原版水容器，以及目标设备储罐是否接受该流体。
        /// </summary>
        public static bool InspectHeldWaterContainer(
            Network_Player player,
            FluidTankLogic tank,
            out FluidContainerSpec spec,
            out Slot heldSlot,
            out string displayName,
            out bool canPour,
            out bool rejectedSaltWater)
        {
            spec = null;
            heldSlot = null;
            displayName = string.Empty;
            canPour = false;
            rejectedSaltWater = false;

            if (player == null || player.Inventory == null || tank == null || !tank.IsEnabled)
            {
                return false;
            }

            heldSlot = player.Inventory.GetSelectedHotbarSlot();
            if (heldSlot == null || heldSlot.IsEmpty || heldSlot.itemInstance == null || !heldSlot.itemInstance.Valid || heldSlot.itemInstance.baseItem == null)
            {
                return false;
            }

            Item_Base baseItem = heldSlot.itemInstance.baseItem;
            if (!FluidContainerCatalog.TryGetSpec(baseItem.UniqueName, out spec))
            {
                return false;
            }

            displayName = (baseItem.settings_Inventory != null && !string.IsNullOrEmpty(baseItem.settings_Inventory.DisplayName))
                ? baseItem.settings_Inventory.DisplayName
                : baseItem.UniqueName;

            if (!tank.Accepts(spec.Kind))
            {
                rejectedSaltWater = (spec.Kind == FluidKind.SaltWater && tank.Requirement == FluidRequirementKind.FreshWater);
                return true;
            }

            canPour = !tank.IsFull;
            return true;
        }

        /// <summary>
        /// 从玩家当前手持的水容器中消耗 1 次（按住 Shift 消耗至满罐或容器耗尽）并返回实际倾倒的流体单位。
        /// 若容器次数耗尽，自动替换为对应的空杯/空瓶/空水壶。
        /// </summary>
        public static float ConsumeHeldWaterContainer(
            Network_Player player,
            FluidTankLogic tank,
            bool pourAll,
            out FluidKind pouredKind,
            out string containerDisplayName)
        {
            pouredKind = FluidKind.None;
            containerDisplayName = string.Empty;

            FluidContainerSpec spec;
            Slot heldSlot;
            bool canPour;
            bool rejectedSalt;
            if (!InspectHeldWaterContainer(player, tank, out spec, out heldSlot, out containerDisplayName, out canPour, out rejectedSalt)
                || !canPour
                || spec == null
                || heldSlot == null)
            {
                return 0f;
            }

            ItemInstance inst = heldSlot.itemInstance;
            int availUses = Mathf.Max(1, inst.Uses);
            int maxUsesForSpace = Mathf.Max(1, Mathf.CeilToInt(tank.RemainingSpace / spec.UnitsPerUse));
            int usesToConsume = pourAll ? Mathf.Min(availUses, maxUsesForSpace) : 1;
            float units = usesToConsume * spec.UnitsPerUse;
            pouredKind = spec.Kind;

            if (!Cheat.UseGodMode)
            {
                if (inst.Amount > 1)
                {
                    player.Inventory.RemoveItem(spec.ItemName, 1);
                    Item_Base emptyItem = ItemManager.GetItemByName(spec.EmptyItemName);
                    if (emptyItem != null)
                    {
                        player.Inventory.AddItem(emptyItem.UniqueName, 1);
                    }
                }
                else
                {
                    int remainingUses = inst.Uses - usesToConsume;
                    if (remainingUses > 0)
                    {
                        heldSlot.IncrementUses(-usesToConsume);
                    }
                    else
                    {
                        Item_Base emptyItem = ItemManager.GetItemByName(spec.EmptyItemName);
                        if (emptyItem != null)
                        {
                            heldSlot.SetItem(new ItemInstance(emptyItem, 1, emptyItem.MaxUses));
                        }
                        else
                        {
                            heldSlot.SetItem(null);
                        }
                        if (player.Inventory.hotbar != null)
                        {
                            player.Inventory.hotbar.ReselectCurrentSlot();
                        }
                    }
                }
            }

            return units;
        }

        /// <summary>
        /// 检测玩家当前手持快捷栏物品是否为空水杯/空水瓶/空水壶或未装满的淡水容器，以及目标储罐是否有足够淡水可供取水。
        /// </summary>
        public static bool InspectHeldFillableWaterContainer(
            Network_Player player,
            FluidTankLogic tank,
            out FluidContainerSpec freshSpec,
            out Slot heldSlot,
            out bool isEmptyContainer,
            out int missingUses,
            out bool canTake)
        {
            freshSpec = null;
            heldSlot = null;
            isEmptyContainer = false;
            missingUses = 0;
            canTake = false;

            if (player == null || player.Inventory == null || tank == null || !tank.IsEnabled)
            {
                return false;
            }

            heldSlot = player.Inventory.GetSelectedHotbarSlot();
            if (heldSlot == null || heldSlot.IsEmpty || heldSlot.itemInstance == null || !heldSlot.itemInstance.Valid || heldSlot.itemInstance.baseItem == null)
            {
                return false;
            }

            Item_Base baseItem = heldSlot.itemInstance.baseItem;
            if (!FluidContainerCatalog.TryGetFreshWaterFillSpec(baseItem.UniqueName, out freshSpec, out isEmptyContainer) || freshSpec == null)
            {
                return false;
            }

            Item_Base freshItem = ItemManager.GetItemByName(freshSpec.ItemName);
            int maxUses = freshItem != null && freshItem.MaxUses > 0 ? freshItem.MaxUses : 1;

            if (isEmptyContainer)
            {
                missingUses = maxUses;
            }
            else
            {
                int curUses = Mathf.Max(0, heldSlot.itemInstance.Uses);
                missingUses = Mathf.Max(0, maxUses - curUses);
            }

            if (missingUses <= 0)
            {
                return true;
            }

            canTake = tank.HasEnough(freshSpec.UnitsPerUse);
            return true;
        }

        /// <summary>
        /// 用目标储罐中的淡水为玩家当前手持的空容器或未满淡水容器灌装（按住 Shift 尽量装满，否则装 1 次），
        /// 返回应从储罐扣除的淡水单位数。
        /// </summary>
        public static float FillHeldWaterContainer(
            Network_Player player,
            FluidTankLogic tank,
            bool fillAll)
        {
            FluidContainerSpec freshSpec;
            Slot heldSlot;
            bool isEmptyContainer;
            int missingUses;
            bool canTake;
            if (!InspectHeldFillableWaterContainer(player, tank, out freshSpec, out heldSlot, out isEmptyContainer, out missingUses, out canTake)
                || !canTake
                || freshSpec == null
                || heldSlot == null)
            {
                return 0f;
            }

            Item_Base freshItem = ItemManager.GetItemByName(freshSpec.ItemName);
            if (freshItem == null)
            {
                return 0f;
            }

            int maxByTank = Mathf.FloorToInt((tank.CurrentAmount + 0.001f) / freshSpec.UnitsPerUse);
            if (maxByTank <= 0)
            {
                return 0f;
            }

            int usesToFill = fillAll ? Mathf.Min(missingUses, maxByTank) : 1;
            if (usesToFill <= 0)
            {
                return 0f;
            }

            ItemInstance inst = heldSlot.itemInstance;
            if (isEmptyContainer)
            {
                if (inst.Amount > 1)
                {
                    player.Inventory.RemoveItem(freshSpec.EmptyItemName, 1);
                    player.Inventory.AddItem(freshItem.UniqueName, 1);
                }
                else
                {
                    heldSlot.SetItem(new ItemInstance(freshItem, 1, usesToFill));
                    if (player.Inventory.hotbar != null)
                    {
                        player.Inventory.hotbar.ReselectCurrentSlot();
                    }
                }
            }
            else
            {
                heldSlot.IncrementUses(usesToFill);
            }

            return usesToFill * freshSpec.UnitsPerUse;
        }
    }
}
