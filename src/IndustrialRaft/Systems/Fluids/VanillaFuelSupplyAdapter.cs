using System;
using System.Collections.Generic;
using IndustrialRaft.Client.Presenters;
using IndustrialRaft.Compat;
using IndustrialRaft.Core;
using UnityEngine;

namespace IndustrialRaft.Systems.Fluids
{
    /// <summary>
    /// 单台设备燃油入口的净室燃油管网拓扑求解快照：
    /// 包含连管状态、可达原版燃油源（生物燃料精炼机输出罐优先，燃油储罐兜底）及 6 向弯管视觉数据。
    /// </summary>
    public sealed class FuelInletConnectionStatus
    {
        public bool IsPipeConnected;
        public bool HasFuelSource;
        public Vector3 ConnectedPipeWorldPos;
        public int ConnectedPipeCount;
        internal List<FluidSourceHandle> ReachableSources;
        internal Block ConnectedPipeBlock;
        internal Mesh TargetPipeMesh;
        internal Vector3 TargetPipeLocalEuler;
        internal bool HasTargetPipeVisual;
        internal Transform QueryMachineTransform;
        internal Vector3 QueryAnchorTileLocalPos;
        internal Vector3 QueryOutwardDirLocal;
        internal Vector3 QueryFlangeProbeLocalPos;

        /// <summary>
        /// 房主权威：从与本设备燃油入口通过原版燃油管（Placeable_Pipe_Fuel）连通的原版生物燃料精炼机与燃油储罐抽取最多 maxNeeded 单位生物燃料。
        /// 1 单位原版 Tank 燃料 == 1 单位 BiofuelTurbine 燃料。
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
    }

    /// <summary>
    /// 原版 Raft 燃油管网运行时适配器（镜像 VanillaFluidSupplyAdapter 净室拓扑架构）：
    /// 1. 严格识别原版燃油管 Placeable_Pipe_Fuel、原版燃油储罐 Placeable_FuelTank 与生物燃料精炼机 Placeable_BiofuelExtractor；
    /// 2. 自动兼容原版引擎/充电器等 PipeSocket 视觉连接口，驱动相邻 Placeable_Pipe_Fuel 经 SO_TileBitmaskAsset_Pipe_Fuel 64 项表自动弯折接入工业涡轮机燃油法兰；
    /// 3. 提供房主权威按需抽油入口，支持多跳 3D 燃油管网与视线遮挡校验。
    /// </summary>
    public static class VanillaFuelSupplyAdapter
    {
        private const float SnapshotCacheTtlSeconds = 0.2f;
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
            public Transform Pivot;
            public readonly List<WaterPipeNode> PipeNodes = new List<WaterPipeNode>();
            public readonly List<Block> PipeBlocks = new List<Block>();
            public readonly List<WaterSourcePort> SourcePorts = new List<WaterSourcePort>();
            public readonly List<Transform> SourcePortTransforms = new List<Transform>();
            public readonly List<Vector3> SourcePortRayTargets = new List<Vector3>();
            public readonly List<FluidSourceHandle> SourcesById = new List<FluidSourceHandle>();
            public readonly List<WaterSourcePort> VisualPorts = new List<WaterSourcePort>();
            public readonly List<Vector3> VisualPortRayTargets = new List<Vector3>();
            public readonly List<Transform> VisualPortIgnoreTransforms = new List<Transform>();
        }

        private static readonly List<RegisteredFuelInlet> _registeredFuelInlets = new List<RegisteredFuelInlet>();
        private static RaftFuelNetworkSnapshot _cachedSnapshot;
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
            _cachedSnapshot = null;
            _registeredFuelInlets.Clear();
            FuelPipeVisualSyncer.ClearStaticCache();
        }

        public static void InvalidateSnapshot()
        {
            _cachedSnapshot = null;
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

            Transform pivot = RaftGameFacade.RaftLockedPivot;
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
                status.ReachableSources = new List<FluidSourceHandle>(topo.ReachableSourceIds.Count);
                for (int i = 0; i < topo.ReachableSourceIds.Count; i++)
                {
                    int srcId = topo.ReachableSourceIds[i];
                    if (srcId >= 0 && srcId < snap.SourcesById.Count)
                    {
                        FluidSourceHandle handle = snap.SourcesById[srcId];
                        if (handle.IsValid)
                        {
                            status.ReachableSources.Add(handle);
                        }
                    }
                }
                status.HasFuelSource = status.ReachableSources.Count > 0;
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
            float now = Time.unscaledTime;
            if (_cachedSnapshot != null
                && _cachedSnapshot.Pivot == pivot
                && (now - _cachedSnapshot.Timestamp) <= SnapshotCacheTtlSeconds)
            {
                return _cachedSnapshot;
            }

            _cachedSnapshot = BuildSnapshot(pivot, null);
            return _cachedSnapshot;
        }

        internal static RaftFuelNetworkSnapshot BuildSnapshot(Transform pivot, Transform excludingMachine)
        {
            RaftFuelNetworkSnapshot snap = new RaftFuelNetworkSnapshot();
            snap.Timestamp = Time.unscaledTime;
            snap.Pivot = pivot;
            bool buildVisualPorts = RuntimeServices.HasClient;

            List<Block> placedBlocks = BlockCreator.GetPlacedBlocks();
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
                            FluidSourceHandle handle = new FluidSourceHandle();
                            handle.VanillaTank = t;
                            handle.OwnerTransform = b.transform;
                            handle.Role = FluidSourceRole.Buffer;
                            snap.SourcesById.Add(handle);
                            AddSourcePort(snap, pivot, sourceId, FluidSourceRole.Buffer, b.transform, outputPortWorld, portDirWorld, outputPortWorld + upOffset);
                            AddSourcePort(snap, pivot, sourceId, FluidSourceRole.Buffer, b.transform, inputPortWorld, portDirWorld, inputPortWorld + upOffset);
                        }
                    }
                    else
                    {
                        Placeable_BiofuelExtractor extractor = b.GetComponent<Placeable_BiofuelExtractor>();
                        if (extractor != null)
                        {
                            Tank outTank = extractor.outputTank;
                            int sourceId = -1;
                            if (outTank != null)
                            {
                                sourceId = snap.SourcesById.Count;
                                FluidSourceHandle handle = new FluidSourceHandle();
                                handle.VanillaTank = outTank;
                                handle.OwnerTransform = b.transform;
                                handle.Role = FluidSourceRole.Producer;
                                snap.SourcesById.Add(handle);
                            }

                            AddVanillaFuelSocketPorts(snap, pivot, b.transform, sourceId, FluidSourceRole.Producer, buildVisualPorts);
                        }
                        else if (buildVisualPorts)
                        {
                            // 其他原版燃油用电器（如引擎 MotorWheel、充电器 BatteryCharger）：仅登记视觉端口，保持其原版弯管形态
                            AddVanillaFuelSocketPorts(snap, pivot, b.transform, -1, FluidSourceRole.Buffer, true);
                        }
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
                        if (buildVisualPorts)
                        {
                            AddVisualPort(snap, pivot, -1, portWorld, dirs[d], rayTarget, ownerTransform);
                        }
                    }
                }
            }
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
