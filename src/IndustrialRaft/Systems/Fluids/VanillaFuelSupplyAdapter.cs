using System;
using System.Collections.Generic;
using IndustrialRaft.Client.Presenters;
using IndustrialRaft.Compat;
using IndustrialRaft.Core;
using UnityEngine;

namespace IndustrialRaft.Systems.Fluids
{
    /// <summary>
    /// 通用工业生物燃料源管网接入接口：
    /// 任何实现本接口并向 VanillaFuelSupplyAdapter 注册的工业产油设备（如工业生物燃料工厂），
    /// 均可被管网内所有工业/原版用油设备自动发现并抽油，同时自动参与相邻原版燃油管的 6 向弯管视觉联动。
    /// </summary>
    public interface IFluidPipeBiofuelSource
    {
        Transform SourceTransform { get; }
        FluidSourceRole SourceRole { get; }
        float AvailableBiofuel { get; }
        float BiofuelCapacity { get; }
        float TryDrawBiofuelHost(float maxNeeded);
        void GetFuelPipePorts(List<FluidPipePortDescriptor> outPorts);
    }

    internal struct BiofuelSourceHandle
    {
        public Tank VanillaTank;
        public IFluidPipeBiofuelSource CustomSource;
        public Transform OwnerTransform;
        public FluidSourceRole Role;

        public bool IsValid
        {
            get { return VanillaTank != null || (CustomSource != null && OwnerTransform != null); }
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
                return CustomSource.TryDrawBiofuelHost(maxNeeded);
            }
            return 0f;
        }
    }

    internal struct VanillaFuelSinkHandle
    {
        public Tank VanillaTank;
        public Transform OwnerTransform;
        public int Priority;

        public bool IsValid
        {
            get { return VanillaTank != null && OwnerTransform != null; }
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
    /// 单台设备燃油入口的净室燃油管网拓扑求解快照：
    /// 包含连管状态、可达燃油源（产油设备优先，燃油储罐兜底）、可达原版受油目标及 6 向弯管视觉数据。
    /// </summary>
    public sealed class FuelInletConnectionStatus
    {
        public bool IsPipeConnected;
        public bool HasFuelSource;
        public bool HasVanillaFuelSink;
        public Vector3 ConnectedPipeWorldPos;
        public int ConnectedPipeCount;
        internal List<BiofuelSourceHandle> ReachableSources;
        internal List<VanillaFuelSinkHandle> ReachableVanillaSinks;
        internal Block ConnectedPipeBlock;
        internal Mesh TargetPipeMesh;
        internal Vector3 TargetPipeLocalEuler;
        internal bool HasTargetPipeVisual;
        internal Transform QueryMachineTransform;
        internal Vector3 QueryAnchorTileLocalPos;
        internal Vector3 QueryOutwardDirLocal;
        internal Vector3 QueryFlangeProbeLocalPos;

        /// <summary>
        /// 房主权威：从与本设备燃油入口通过原版燃油管（Placeable_Pipe_Fuel）连通的工业生物燃料工厂、原版精炼机与燃油储罐抽取最多 maxNeeded 单位生物燃料。
        /// 1 单位原版 Tank 燃料 == 1 单位工业生物燃料。
        /// </summary>
        public float TryDrawBiofuel(float maxNeeded)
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
                BiofuelSourceHandle src = ReachableSources[i];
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
        /// 房主权威：按优先级从高到低（原版用油设备优先于原版燃油储罐）向连通的原版受油目标推送最多 maxPushBudget 单位生物燃料。
        /// </summary>
        public float TryPushBiofuelToVanillaSinks(float maxPushBudget)
        {
            if (maxPushBudget <= 0.01f || !RaftGameFacade.IsHost || ReachableVanillaSinks == null || ReachableVanillaSinks.Count == 0)
            {
                return 0f;
            }

            float remaining = maxPushBudget;
            float pushed = 0f;
            for (int i = 0; i < ReachableVanillaSinks.Count && remaining > 0.01f; i++)
            {
                VanillaFuelSinkHandle sink = ReachableVanillaSinks[i];
                if (!sink.IsValid || sink.OwnerTransform == QueryMachineTransform)
                {
                    continue;
                }
                float give = sink.TryPushHost(remaining);
                if (give > 0.01f)
                {
                    pushed += give;
                    remaining -= give;
                }
            }
            return pushed;
        }
    }

    /// <summary>
    /// 原版 Raft 燃油管网运行时适配器（镜像 VanillaFluidSupplyAdapter 净室拓扑架构）：
    /// 1. 严格识别原版燃油管 Placeable_Pipe_Fuel、原版燃油储罐 Placeable_FuelTank 与生物燃料精炼机 Placeable_BiofuelExtractor；
    /// 2. 自动兼容原版引擎/充电器等 PipeSocket 视觉连接口，驱动相邻 Placeable_Pipe_Fuel 经 SO_TileBitmaskAsset_Pipe_Fuel 64 项表自动弯折接入工业涡轮机燃油法兰；
    /// 3. 提供房主权威按需抽油入口，支持多跳 3D 燃油管网与视线遮挡校验。
    /// </summary>
    public static class VanillaFuelSupplyAdapter
    {
        private const float SnapshotCacheTtlSeconds = 0.75f;
        private const float PipeCenterlineHeight = 0.14f;

        private sealed class RegisteredFuelInlet
        {
            public Transform MachineTransform;
            public Vector3 AnchorTileLocalPos;
            public Vector3 OutwardDirLocal;
            public Vector3 FlangeProbeLocalPos;
        }

        internal sealed class RaftFuelNetworkSnapshot
        {
            public float Timestamp;
            public int LastPlacedBlockCount;
            public Transform Pivot;
            public readonly List<WaterPipeNode> PipeNodes = new List<WaterPipeNode>();
            public readonly List<Block> PipeBlocks = new List<Block>();
            public readonly List<WaterSourcePort> SourcePorts = new List<WaterSourcePort>();
            public readonly List<Transform> SourcePortTransforms = new List<Transform>();
            public readonly List<Vector3> SourcePortRayTargets = new List<Vector3>();
            public readonly List<BiofuelSourceHandle> SourcesById = new List<BiofuelSourceHandle>();
            public readonly List<WaterSourcePort> VanillaSinkPorts = new List<WaterSourcePort>();
            public readonly List<Transform> VanillaSinkPortTransforms = new List<Transform>();
            public readonly List<Vector3> VanillaSinkPortRayTargets = new List<Vector3>();
            public readonly List<VanillaFuelSinkHandle> VanillaSinksById = new List<VanillaFuelSinkHandle>();
            public readonly List<WaterSourcePort> VisualPorts = new List<WaterSourcePort>();
            public readonly List<Vector3> VisualPortRayTargets = new List<Vector3>();
            public readonly List<Transform> VisualPortIgnoreTransforms = new List<Transform>();
        }

        private static readonly List<RegisteredFuelInlet> _registeredFuelInlets = new List<RegisteredFuelInlet>();
        private static readonly List<IFluidPipeBiofuelSource> _registeredBiofuelSources = new List<IFluidPipeBiofuelSource>();
        private static readonly List<FluidPipePortDescriptor> _scratchPortList = new List<FluidPipePortDescriptor>();
        private static readonly Dictionary<Transform, RaftFuelNetworkSnapshot> _cachedSnapshots =
            new Dictionary<Transform, RaftFuelNetworkSnapshot>();
        private static readonly Dictionary<int, byte> _vanillaItemFuelKindCache =
            new Dictionary<int, byte>();
        private static bool _cleanupHooked;

        private static void EnsureCleanupHooked()
        {
            if (_cleanupHooked)
            {
                return;
            }
            _cleanupHooked = true;
            RaftGameFacade.OnSessionCleanup += ClearRuntimeCaches;
        }

        public static void ClearRuntimeCaches()
        {
            _cachedSnapshots.Clear();
            _vanillaItemFuelKindCache.Clear();
            _registeredFuelInlets.Clear();
            _registeredBiofuelSources.Clear();
            FuelPipeVisualSyncer.ClearStaticCache();
        }

        public static void RegisterBiofuelSource(IFluidPipeBiofuelSource source)
        {
            EnsureCleanupHooked();
            if (source == null || _registeredBiofuelSources.Contains(source))
            {
                return;
            }
            _registeredBiofuelSources.Add(source);
            InvalidateSnapshot();
        }

        public static void UnregisterBiofuelSource(IFluidPipeBiofuelSource source)
        {
            if (source == null)
            {
                return;
            }
            if (_registeredBiofuelSources.Remove(source))
            {
                InvalidateSnapshot();
            }
        }

        public static void InvalidateSnapshot()
        {
            _cachedSnapshots.Clear();
        }

        public static void RegisterMachineFuelInlet(
            Transform machineTransform,
            Vector3 anchorTileLocalPos,
            Vector3 outwardDirLocal,
            Vector3 flangeProbeLocalPos)
        {
            EnsureCleanupHooked();
            if (machineTransform == null)
            {
                return;
            }

            for (int i = 0; i < _registeredFuelInlets.Count; i++)
            {
                if (_registeredFuelInlets[i].MachineTransform == machineTransform)
                {
                    _registeredFuelInlets[i].AnchorTileLocalPos = anchorTileLocalPos;
                    _registeredFuelInlets[i].OutwardDirLocal = outwardDirLocal;
                    _registeredFuelInlets[i].FlangeProbeLocalPos = flangeProbeLocalPos;
                    InvalidateSnapshot();
                    return;
                }
            }

            RegisteredFuelInlet entry = new RegisteredFuelInlet();
            entry.MachineTransform = machineTransform;
            entry.AnchorTileLocalPos = anchorTileLocalPos;
            entry.OutwardDirLocal = outwardDirLocal;
            entry.FlangeProbeLocalPos = flangeProbeLocalPos;
            _registeredFuelInlets.Add(entry);
            InvalidateSnapshot();
        }

        public static void UnregisterMachineFuelInlet(Transform machineTransform)
        {
            if (machineTransform == null)
            {
                return;
            }
            for (int i = _registeredFuelInlets.Count - 1; i >= 0; i--)
            {
                if (_registeredFuelInlets[i].MachineTransform == machineTransform || _registeredFuelInlets[i].MachineTransform == null)
                {
                    _registeredFuelInlets.RemoveAt(i);
                }
            }
            InvalidateSnapshot();
        }

        public static FuelInletConnectionStatus EvaluateFuelInletConnection(
            Transform machineTransform,
            Vector3 anchorTileLocalPos,
            Vector3 outwardDirLocal,
            Vector3 flangeProbeLocalPos)
        {
            EnsureCleanupHooked();
            FuelInletConnectionStatus status = new FuelInletConnectionStatus();
            status.QueryMachineTransform = machineTransform;
            status.QueryAnchorTileLocalPos = anchorTileLocalPos;
            status.QueryOutwardDirLocal = outwardDirLocal;
            status.QueryFlangeProbeLocalPos = flangeProbeLocalPos;

            if (machineTransform == null)
            {
                return status;
            }

            Transform pivot = RaftGameFacade.GetShipPivot(machineTransform);
            if (pivot == null)
            {
                return status;
            }

            RaftFuelNetworkSnapshot snap = GetOrBuildSnapshot(pivot);
            if (snap == null || snap.PipeNodes.Count == 0)
            {
                return status;
            }

            Vector3 anchorWorld = machineTransform.TransformPoint(anchorTileLocalPos);
            Vector3 outDirWorld = machineTransform.TransformDirection(outwardDirLocal);
            Vector3 flangeProbeWorld = machineTransform.TransformPoint(flangeProbeLocalPos);

            Vector3 anchorLocalToRaft = pivot.InverseTransformPoint(anchorWorld);
            Vector3 outDirLocalToRaft = pivot.InverseTransformDirection(outDirWorld);
            int outDirX;
            int outDirZ;
            if (!WaterPipeNetworkSolver.QuantizeCardinalXZ(outDirLocalToRaft.x, outDirLocalToRaft.z, out outDirX, out outDirZ))
            {
                return status;
            }

            GridVec3 anchorSnapped = GridVec3.SnapToRaftPipeGrid(anchorLocalToRaft.x, anchorLocalToRaft.y, anchorLocalToRaft.z);
            MachineWaterInletSpec inletSpec = new MachineWaterInletSpec(anchorSnapped, outDirX, outDirZ);

            WaterPipeTopologyResult topo = WaterPipeNetworkSolver.SolveInlet(
                inletSpec,
                snap.PipeNodes,
                snap.SourcePorts,
                delegate(int pipeIdxA, int pipeIdxB)
                {
                    return HasPipeToPipeLineOfSight(snap, pipeIdxA, pipeIdxB);
                },
                delegate(int entryPipeIdx)
                {
                    return HasInletToPipeLineOfSight(snap, entryPipeIdx, flangeProbeWorld, machineTransform);
                },
                delegate(int pipeIdx, int sourcePortIdx)
                {
                    return HasPipeToSourcePortLineOfSight(snap, pipeIdx, sourcePortIdx);
                });

            if (!topo.IsPipeConnected || topo.EntryPipeIndex < 0 || topo.EntryPipeIndex >= snap.PipeBlocks.Count)
            {
                return status;
            }

            status.IsPipeConnected = true;
            status.ConnectedPipeCount = topo.VisitedPipeCount;
            status.ConnectedPipeBlock = snap.PipeBlocks[topo.EntryPipeIndex];
            status.ConnectedPipeWorldPos = GetPipeCenterWorld(status.ConnectedPipeBlock);

            if (topo.ReachableSourceIds.Count > 0)
            {
                status.ReachableSources = new List<BiofuelSourceHandle>(topo.ReachableSourceIds.Count);
                for (int i = 0; i < topo.ReachableSourceIds.Count; i++)
                {
                    int srcId = topo.ReachableSourceIds[i];
                    if (srcId >= 0 && srcId < snap.SourcesById.Count)
                    {
                        BiofuelSourceHandle handle = snap.SourcesById[srcId];
                        if (handle.IsValid)
                        {
                            status.ReachableSources.Add(handle);
                        }
                    }
                }
                status.HasFuelSource = status.ReachableSources.Count > 0;
            }

            if (snap.VanillaSinkPorts.Count > 0)
            {
                WaterPipeTopologyResult sinkTopo = WaterPipeNetworkSolver.SolveInlet(
                    inletSpec,
                    snap.PipeNodes,
                    snap.VanillaSinkPorts,
                    delegate(int pipeIdxA, int pipeIdxB)
                    {
                        return HasPipeToPipeLineOfSight(snap, pipeIdxA, pipeIdxB);
                    },
                    delegate(int entryPipeIdx)
                    {
                        return HasInletToPipeLineOfSight(snap, entryPipeIdx, flangeProbeWorld, machineTransform);
                    },
                    delegate(int pipeIdx, int sinkPortIdx)
                    {
                        return HasPipeToVanillaSinkPortLineOfSight(snap, pipeIdx, sinkPortIdx);
                    });

                if (sinkTopo.ReachableSourceIds.Count > 0)
                {
                    status.ReachableVanillaSinks = new List<VanillaFuelSinkHandle>(sinkTopo.ReachableSourceIds.Count);
                    for (int i = 0; i < sinkTopo.ReachableSourceIds.Count; i++)
                    {
                        int sinkId = sinkTopo.ReachableSourceIds[i];
                        if (sinkId >= 0 && sinkId < snap.VanillaSinksById.Count)
                        {
                            VanillaFuelSinkHandle h = snap.VanillaSinksById[sinkId];
                            if (h.IsValid)
                            {
                                status.ReachableVanillaSinks.Add(h);
                            }
                        }
                    }
                    status.ReachableVanillaSinks.Sort(delegate(VanillaFuelSinkHandle a, VanillaFuelSinkHandle b)
                    {
                        return b.Priority.CompareTo(a.Priority);
                    });
                    status.HasVanillaFuelSink = status.ReachableVanillaSinks.Count > 0;
                }
            }

            WaterSourcePort selfVisualPort = new WaterSourcePort(-1, anchorSnapped, outDirX, outDirZ);
            FuelPipeVisualSyncer.PopulateTargetVisual(
                status,
                snap,
                topo.EntryPipeIndex,
                selfVisualPort,
                flangeProbeWorld,
                machineTransform);

            return status;
        }

        internal static RaftFuelNetworkSnapshot GetOrBuildSnapshot(Transform pivot)
        {
            if (pivot == null)
            {
                return null;
            }
            float now = Time.unscaledTime;
            List<Block> placed = BlockCreator.GetPlacedBlocks();
            int placedCount = placed != null ? placed.Count : 0;
            RaftFuelNetworkSnapshot cached;
            if (_cachedSnapshots.TryGetValue(pivot, out cached)
                && cached != null
                && cached.LastPlacedBlockCount == placedCount
                && (now - cached.Timestamp) <= SnapshotCacheTtlSeconds)
            {
                return cached;
            }

            RaftFuelNetworkSnapshot snap = BuildSnapshot(pivot, null);
            _cachedSnapshots[pivot] = snap;
            return snap;
        }

        internal static RaftFuelNetworkSnapshot BuildSnapshot(Transform pivot, Transform excludingMachine)
        {
            ushort targetShipId = RaftGameFacade.GetShipId(pivot);
            RaftFuelNetworkSnapshot snap = new RaftFuelNetworkSnapshot();
            snap.Timestamp = Time.unscaledTime;
            snap.Pivot = pivot;
            bool buildVisualPorts = RuntimeServices.HasClient;

            List<Block> placedBlocks = BlockCreator.GetPlacedBlocks();
            snap.LastPlacedBlockCount = placedBlocks != null ? placedBlocks.Count : 0;
            bool skipShipCheck = !ShipContextCompat.HasMultipleShips && targetShipId == 0;
            if (placedBlocks != null)
            {
                for (int i = 0; i < placedBlocks.Count; i++)
                {
                    Block b = placedBlocks[i];
                    if (b == null || b.transform == null || b.gameObject == null || !b.gameObject.activeInHierarchy || b.buildableItem == null)
                    {
                        continue;
                    }
                    if (excludingMachine != null && b.transform == excludingMachine)
                    {
                        continue;
                    }
                    if (!skipShipCheck && RaftGameFacade.GetShipId(b.transform) != targetShipId)
                    {
                        continue;
                    }

                    string uname = b.buildableItem.UniqueName;
                    if (WaterPipeNetworkSolver.IsVanillaFuelPipeItemName(uname))
                    {
                        Vector3 localPos = pivot.InverseTransformPoint(b.transform.position);
                        GridVec3 snapped = GridVec3.SnapToRaftPipeGrid(localPos.x, localPos.y, localPos.z);
                        int id = snap.PipeNodes.Count;
                        snap.PipeNodes.Add(new WaterPipeNode(id, snapped));
                        snap.PipeBlocks.Add(b);
                    }
                    else if (WaterPipeNetworkSolver.IsVanillaFuelTankItemName(uname))
                    {
                        // 原版燃油储罐双端接管几何与储水箱完全一致：(-1.5, 0, 0) 与 (0, 0, 0) 朝 +Z
                        Vector3 outputPortWorld = b.transform.TransformPoint(new Vector3(-1.5f, 0f, 0f));
                        Vector3 inputPortWorld = b.transform.TransformPoint(Vector3.zero);
                        Vector3 portDirWorld = b.transform.forward;
                        Vector3 upOffset = b.transform.up * PipeCenterlineHeight;

                        if (buildVisualPorts)
                        {
                            AddVisualPort(snap, pivot, -1, outputPortWorld, portDirWorld, outputPortWorld + upOffset, b.transform);
                            AddVisualPort(snap, pivot, -1, inputPortWorld, portDirWorld, inputPortWorld + upOffset, b.transform);
                        }

                        Placeable_Tank pt = b.GetComponent<Placeable_Tank>();
                        Tank t = pt != null ? pt.tank : b.GetComponentInChildren<Tank>();
                        if (t != null)
                        {
                            int sourceId = snap.SourcesById.Count;
                            BiofuelSourceHandle handle = new BiofuelSourceHandle();
                            handle.VanillaTank = t;
                            handle.OwnerTransform = b.transform;
                            handle.Role = FluidSourceRole.Buffer;
                            snap.SourcesById.Add(handle);
                            AddSourcePort(snap, pivot, sourceId, FluidSourceRole.Buffer, b.transform, outputPortWorld, portDirWorld, outputPortWorld + upOffset);
                            AddSourcePort(snap, pivot, sourceId, FluidSourceRole.Buffer, b.transform, inputPortWorld, portDirWorld, inputPortWorld + upOffset);

                            int sinkId = snap.VanillaSinksById.Count;
                            VanillaFuelSinkHandle sinkHandle = new VanillaFuelSinkHandle();
                            sinkHandle.VanillaTank = t;
                            sinkHandle.OwnerTransform = b.transform;
                            sinkHandle.Priority = 20;
                            snap.VanillaSinksById.Add(sinkHandle);
                            AddVanillaSinkPort(snap, pivot, sinkId, b.transform, outputPortWorld, portDirWorld, outputPortWorld + upOffset);
                            AddVanillaSinkPort(snap, pivot, sinkId, b.transform, inputPortWorld, portDirWorld, inputPortWorld + upOffset);
                        }
                    }
                    else
                    {
                        int itemIdx = b.buildableItem.UniqueIndex;
                        if (itemIdx >= 29000 || (!string.IsNullOrEmpty(uname) && uname.StartsWith("IR_", StringComparison.Ordinal)))
                        {
                            continue;
                        }
                        byte cachedKind;
                        if (_vanillaItemFuelKindCache.TryGetValue(itemIdx, out cachedKind))
                        {
                            if (cachedKind == 0)
                            {
                                continue;
                            }
                            if (cachedKind == 1)
                            {
                                Placeable_BiofuelExtractor cachedExt = b.GetComponent<Placeable_BiofuelExtractor>();
                                if (cachedExt != null)
                                {
                                    Tank outTank = cachedExt.outputTank;
                                    int sourceId = -1;
                                    if (outTank != null)
                                    {
                                        sourceId = snap.SourcesById.Count;
                                        BiofuelSourceHandle handle = new BiofuelSourceHandle();
                                        handle.VanillaTank = outTank;
                                        handle.OwnerTransform = b.transform;
                                        handle.Role = FluidSourceRole.Producer;
                                        snap.SourcesById.Add(handle);
                                    }
                                    AddVanillaFuelSocketPorts(snap, pivot, b.transform, sourceId, -1, FluidSourceRole.Producer, buildVisualPorts);
                                }
                                continue;
                            }
                        }

                        Placeable_BiofuelExtractor extractor = b.GetComponent<Placeable_BiofuelExtractor>();
                        if (extractor != null)
                        {
                            _vanillaItemFuelKindCache[itemIdx] = 1;
                            Tank outTank = extractor.outputTank;
                            int sourceId = -1;
                            if (outTank != null)
                            {
                                sourceId = snap.SourcesById.Count;
                                BiofuelSourceHandle handle = new BiofuelSourceHandle();
                                handle.VanillaTank = outTank;
                                handle.OwnerTransform = b.transform;
                                handle.Role = FluidSourceRole.Producer;
                                snap.SourcesById.Add(handle);
                            }

                            AddVanillaFuelSocketPorts(snap, pivot, b.transform, sourceId, -1, FluidSourceRole.Producer, buildVisualPorts);
                        }
                        else
                        {
                            // 其他原版燃油用电器（如引擎 MotorWheel、充电器 BatteryCharger）：登记受油目标与视觉端口
                            int sinkId = -1;
                            bool hasAnyFuelSocket = false;
                            PipeSocket[] checkSockets = b.GetComponentsInChildren<PipeSocket>(true);
                            if (checkSockets != null && checkSockets.Length > 0)
                            {
                                bool hasFuelInSocket = false;
                                for (int s = 0; s < checkSockets.Length; s++)
                                {
                                    PipeSocket cs = checkSockets[s];
                                    if (cs == null) continue;
                                    if (cs.socketType == PipeSocketType.Input_Fuel
                                        || cs.socketType == PipeSocketType.Output_Fuel
                                        || cs.socketType == PipeSocketType.InputOutput_Fuel)
                                    {
                                        hasAnyFuelSocket = true;
                                        if (cs.socketType == PipeSocketType.Input_Fuel
                                            || cs.socketType == PipeSocketType.InputOutput_Fuel)
                                        {
                                            hasFuelInSocket = true;
                                        }
                                    }
                                }
                                if (hasFuelInSocket)
                                {
                                    Tank consumerTank = b.GetComponentInChildren<Tank>();
                                    if (consumerTank != null)
                                    {
                                        sinkId = snap.VanillaSinksById.Count;
                                        VanillaFuelSinkHandle sinkHandle = new VanillaFuelSinkHandle();
                                        sinkHandle.VanillaTank = consumerTank;
                                        sinkHandle.OwnerTransform = b.transform;
                                        sinkHandle.Priority = 80;
                                        snap.VanillaSinksById.Add(sinkHandle);
                                    }
                                }
                            }
                            _vanillaItemFuelKindCache[itemIdx] = (byte)(hasAnyFuelSocket ? 2 : 0);
                            if (hasAnyFuelSocket)
                            {
                                AddVanillaFuelSocketPorts(snap, pivot, b.transform, -1, sinkId, FluidSourceRole.Buffer, buildVisualPorts);
                            }
                        }
                    }
                }
            }

            // 通用工业生物燃料源（实现 IFluidPipeBiofuelSource，例如工业生物燃料工厂）
            for (int i = _registeredBiofuelSources.Count - 1; i >= 0; i--)
            {
                IFluidPipeBiofuelSource src = _registeredBiofuelSources[i];
                if (src == null || src.SourceTransform == null)
                {
                    _registeredBiofuelSources.RemoveAt(i);
                    continue;
                }
                if (src.SourceTransform == excludingMachine)
                {
                    continue;
                }
                if (src.SourceTransform.gameObject == null || !src.SourceTransform.gameObject.activeInHierarchy)
                {
                    continue;
                }
                if (RaftGameFacade.GetShipId(src.SourceTransform) != targetShipId)
                {
                    continue;
                }

                _scratchPortList.Clear();
                src.GetFuelPipePorts(_scratchPortList);
                if (_scratchPortList.Count == 0)
                {
                    continue;
                }

                int sourceId = snap.SourcesById.Count;
                BiofuelSourceHandle handle = new BiofuelSourceHandle();
                handle.CustomSource = src;
                handle.OwnerTransform = src.SourceTransform;
                handle.Role = src.SourceRole;
                snap.SourcesById.Add(handle);

                for (int p = 0; p < _scratchPortList.Count; p++)
                {
                    FluidPipePortDescriptor port = _scratchPortList[p];
                    Vector3 anchorWorld = src.SourceTransform.TransformPoint(port.AnchorTileLocalPos);
                    Vector3 outDirWorld = src.SourceTransform.TransformDirection(port.OutwardDirLocal);
                    Vector3 flangeProbeWorld = src.SourceTransform.TransformPoint(port.FlangeProbeLocalPos);
                    AddSourcePort(snap, pivot, sourceId, src.SourceRole, src.SourceTransform, anchorWorld, outDirWorld, flangeProbeWorld);
                    if (buildVisualPorts)
                    {
                        AddVisualPort(snap, pivot, -1, anchorWorld, outDirWorld, flangeProbeWorld, src.SourceTransform);
                    }
                }
            }

            if (buildVisualPorts)
            {
                for (int i = _registeredFuelInlets.Count - 1; i >= 0; i--)
                {
                    RegisteredFuelInlet reg = _registeredFuelInlets[i];
                    if (reg == null || reg.MachineTransform == null)
                    {
                        _registeredFuelInlets.RemoveAt(i);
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

        private static void AddVanillaFuelSocketPorts(
            RaftFuelNetworkSnapshot snap,
            Transform pivot,
            Transform ownerTransform,
            int sourceId,
            int sinkId,
            FluidSourceRole role,
            bool buildVisualPorts)
        {
            PipeSocket[] sockets = ownerTransform.GetComponentsInChildren<PipeSocket>(true);
            if (sockets == null || sockets.Length == 0)
            {
                return;
            }

            Vector3 upOffset = ownerTransform.up * PipeCenterlineHeight;
            for (int s = 0; s < sockets.Length; s++)
            {
                PipeSocket sock = sockets[s];
                if (sock == null || sock.transform == null)
                {
                    continue;
                }
                if (sock.socketType != PipeSocketType.Input_Fuel
                    && sock.socketType != PipeSocketType.Output_Fuel
                    && sock.socketType != PipeSocketType.InputOutput_Fuel)
                {
                    continue;
                }

                Vector3 portWorld = sock.transform.position;
                Vector3 localPos = pivot.InverseTransformPoint(portWorld);
                float nearestFloorY = Mathf.Round(localPos.y / GridVec3.VerticalStep) * GridVec3.VerticalStep;
                Vector3 rayTarget = Mathf.Abs(localPos.y - nearestFloorY) < 0.05f
                    ? (portWorld + upOffset)
                    : portWorld;

                bool isSource = sourceId >= 0
                    && (sock.socketType == PipeSocketType.Output_Fuel
                        || sock.socketType == PipeSocketType.InputOutput_Fuel);
                bool isSink = sinkId >= 0
                    && (sock.socketType == PipeSocketType.Input_Fuel
                        || sock.socketType == PipeSocketType.InputOutput_Fuel);

                BitmaskTile bt = sock.GetComponent<BitmaskTile>();
                if (bt != null && bt.axisConnection != Axis.All && bt.axisConnection != Axis.None)
                {
                    Vector3 axisDir = Vector3.zero;
                    bool hasHorizontalDir = true;
                    switch (bt.axisConnection)
                    {
                        case Axis.X:
                            axisDir = sock.transform.right;
                            break;
                        case Axis.NX:
                            axisDir = -sock.transform.right;
                            break;
                        case Axis.Z:
                            axisDir = sock.transform.forward;
                            break;
                        case Axis.NZ:
                            axisDir = -sock.transform.forward;
                            break;
                        default:
                            hasHorizontalDir = false;
                            break;
                    }

                    if (hasHorizontalDir)
                    {
                        if (isSource)
                        {
                            AddSourcePort(snap, pivot, sourceId, role, ownerTransform, portWorld, axisDir, rayTarget);
                        }
                        if (isSink)
                        {
                            AddVanillaSinkPort(snap, pivot, sinkId, ownerTransform, portWorld, axisDir, rayTarget);
                        }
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
                        if (isSource)
                        {
                            AddSourcePort(snap, pivot, sourceId, role, ownerTransform, portWorld, dirs[d], rayTarget);
                        }
                        if (isSink)
                        {
                            AddVanillaSinkPort(snap, pivot, sinkId, ownerTransform, portWorld, dirs[d], rayTarget);
                        }
                        if (buildVisualPorts)
                        {
                            AddVisualPort(snap, pivot, -1, portWorld, dirs[d], rayTarget, ownerTransform);
                        }
                    }
                }
            }
        }

        private static void AddVanillaSinkPort(
            RaftFuelNetworkSnapshot snap,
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
            snap.VanillaSinkPorts.Add(new WaterSourcePort(sinkId, snapped, outDirX, outDirZ, FluidSourceRole.Buffer));
            snap.VanillaSinkPortTransforms.Add(sinkTransform);
            snap.VanillaSinkPortRayTargets.Add(rayTargetWorld);
        }

        private static void AddSourcePort(
            RaftFuelNetworkSnapshot snap,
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
            RaftFuelNetworkSnapshot snap,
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

        internal static int FindPipeBlockIndex(RaftFuelNetworkSnapshot snap, Block targetBlock)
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
            RaftFuelNetworkSnapshot snap,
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

            List<WaterSourcePort> ports = snap.VisualPorts;
            List<Vector3> rayTargets = snap.VisualPortRayTargets;
            List<Transform> ignoreTfs = snap.VisualPortIgnoreTransforms;

            if (hasExtraPort)
            {
                ports = new List<WaterSourcePort>(snap.VisualPorts.Count + 1);
                ports.AddRange(snap.VisualPorts);
                ports.Add(extraPort);

                rayTargets = new List<Vector3>(snap.VisualPortRayTargets.Count + 1);
                rayTargets.AddRange(snap.VisualPortRayTargets);
                rayTargets.Add(extraRayTargetWorld);

                ignoreTfs = new List<Transform>(snap.VisualPortIgnoreTransforms.Count + 1);
                ignoreTfs.AddRange(snap.VisualPortIgnoreTransforms);
                ignoreTfs.Add(extraIgnoreTransform);
            }

            return WaterPipeNetworkSolver.ComputePipeVisualBitmask(
                pipeIndex,
                snap.PipeNodes,
                ports,
                delegate(int a, int b)
                {
                    return HasPipeToPipeLineOfSight(snap, a, b);
                },
                delegate(int pIdx, int vpIdx)
                {
                    if (vpIdx < 0 || vpIdx >= rayTargets.Count)
                    {
                        return false;
                    }
                    return HasInletToPipeLineOfSight(snap, pIdx, rayTargets[vpIdx], ignoreTfs[vpIdx]);
                });
        }

        private static Vector3 GetPipeCenterWorld(Block pipeBlock)
        {
            if (pipeBlock == null || pipeBlock.transform == null)
            {
                return Vector3.zero;
            }
            return pipeBlock.transform.position;
        }

        private static bool HasPipeToPipeLineOfSight(RaftFuelNetworkSnapshot snap, int pipeIdxA, int pipeIdxB)
        {
            if (pipeIdxA < 0 || pipeIdxA >= snap.PipeBlocks.Count || pipeIdxB < 0 || pipeIdxB >= snap.PipeBlocks.Count)
            {
                return false;
            }
            Block a = snap.PipeBlocks[pipeIdxA];
            Block b = snap.PipeBlocks[pipeIdxB];
            return HasLineOfSight(GetPipeCenterWorld(a), GetPipeCenterWorld(b), a != null ? a.transform : null, b != null ? b.transform : null);
        }

        private static bool HasInletToPipeLineOfSight(
            RaftFuelNetworkSnapshot snap,
            int pipeIdx,
            Vector3 targetWorld,
            Transform ignoreTargetTransform)
        {
            if (pipeIdx < 0 || pipeIdx >= snap.PipeBlocks.Count)
            {
                return false;
            }
            Block pipeBlock = snap.PipeBlocks[pipeIdx];
            return HasLineOfSight(GetPipeCenterWorld(pipeBlock), targetWorld, pipeBlock != null ? pipeBlock.transform : null, ignoreTargetTransform);
        }

        private static bool HasPipeToSourcePortLineOfSight(RaftFuelNetworkSnapshot snap, int pipeIdx, int sourcePortIdx)
        {
            if (pipeIdx < 0 || pipeIdx >= snap.PipeBlocks.Count || sourcePortIdx < 0 || sourcePortIdx >= snap.SourcePortRayTargets.Count)
            {
                return false;
            }
            Block pipeBlock = snap.PipeBlocks[pipeIdx];
            return HasLineOfSight(
                GetPipeCenterWorld(pipeBlock),
                snap.SourcePortRayTargets[sourcePortIdx],
                pipeBlock != null ? pipeBlock.transform : null,
                snap.SourcePortTransforms[sourcePortIdx]);
        }

        private static bool HasPipeToVanillaSinkPortLineOfSight(RaftFuelNetworkSnapshot snap, int pipeIdx, int sinkPortIdx)
        {
            if (pipeIdx < 0 || pipeIdx >= snap.PipeBlocks.Count || sinkPortIdx < 0 || sinkPortIdx >= snap.VanillaSinkPortRayTargets.Count)
            {
                return false;
            }
            Block pipeBlock = snap.PipeBlocks[pipeIdx];
            return HasLineOfSight(
                GetPipeCenterWorld(pipeBlock),
                snap.VanillaSinkPortRayTargets[sinkPortIdx],
                pipeBlock != null ? pipeBlock.transform : null,
                snap.VanillaSinkPortTransforms[sinkPortIdx]);
        }

        private static bool HasLineOfSight(Vector3 fromWorld, Vector3 toWorld, Transform ignoreA, Transform ignoreB)
        {
            Vector3 diff = toWorld - fromWorld;
            float dist = diff.magnitude;
            if (dist < 0.05f)
            {
                return true;
            }

            Block blockA = ignoreA != null ? ignoreA.GetComponentInParent<Block>() : null;
            Block blockB = ignoreB != null ? ignoreB.GetComponentInParent<Block>() : null;

            RaycastHit[] hits = Physics.RaycastAll(
                fromWorld,
                diff / dist,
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
                if (IsTransformOrChildOf(hitTf, ignoreA) || IsTransformOrChildOf(hitTf, ignoreB))
                {
                    continue;
                }

                string hitTag = col.tag;
                if (string.Equals(hitTag, "Pipe", StringComparison.Ordinal)
                    || string.Equals(hitTag, "PipeSocket", StringComparison.Ordinal))
                {
                    continue;
                }

                // 竖向跨层管路允许穿过木筏地板/地基甲板（与原版管道跨层布管一致）
                if (Mathf.Abs(diff.y) > 0.5f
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
                if (hitBlock != null && hitBlock.buildableItem != null
                    && WaterPipeNetworkSolver.IsVanillaFuelPipeItemName(hitBlock.buildableItem.UniqueName))
                {
                    continue;
                }
                return false;
            }

            return true;
        }

        private static bool IsTransformOrChildOf(Transform candidate, Transform root)
        {
            if (candidate == null || root == null)
            {
                return false;
            }
            return candidate == root || candidate.IsChildOf(root);
        }
    }
}
