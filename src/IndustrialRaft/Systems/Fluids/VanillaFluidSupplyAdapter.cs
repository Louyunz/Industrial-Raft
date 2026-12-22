using System;
using System.Collections.Generic;
using IndustrialRaft.Client.Presenters;
using IndustrialRaft.Compat;
using IndustrialRaft.Core;
using UnityEngine;

namespace IndustrialRaft.Systems.Fluids
{
    /// <summary>
    /// 单台设备入水口的净室管网拓扑求解快照。
    /// 包含连管状态、可达淡水源储罐列表、相邻原版水管目标视觉网格，并提供房主权威抽水入口。
    /// </summary>
    public sealed class WaterInletConnectionStatus
    {
        public bool IsPipeConnected;
        public bool HasWaterSource;
        public Vector3 ConnectedPipeWorldPos;
        public int ConnectedPipeCount;
        internal List<Tank> ReachableSourceTanks;
        internal Block ConnectedPipeBlock;
        internal Mesh TargetPipeMesh;
        internal Vector3 TargetPipeLocalEuler;
        internal bool HasTargetPipeVisual;
        internal Transform QueryMachineTransform;
        internal Vector3 QueryAnchorTileLocalPos;
        internal Vector3 QueryOutwardDirLocal;
        internal Vector3 QueryFlangeProbeLocalPos;

        /// <summary>
        /// 房主权威：从与本设备入水口通过原版淡水管连通的原版淡水储罐中抽取最多 maxNeeded 单位淡水。
        /// </summary>
        public float TryDrawFreshWater(float maxNeeded)
        {
            if (maxNeeded <= 0.01f || !RaftGameFacade.IsHost)
            {
                return 0f;
            }
            if (ReachableSourceTanks == null || ReachableSourceTanks.Count == 0)
            {
                return 0f;
            }

            float totalDrawn = 0f;
            for (int i = 0; i < ReachableSourceTanks.Count && totalDrawn < maxNeeded - 0.01f; i++)
            {
                Tank srcTank = ReachableSourceTanks[i];
                if (srcTank == null)
                {
                    continue;
                }

                float avail = srcTank.CurrentTankAmount;
                if (avail <= 0.01f)
                {
                    continue;
                }

                float take = Mathf.Min(avail, maxNeeded - totalDrawn);
                if (take > 0.01f)
                {
                    srcTank.ModifyTankRPC(-take, null);
                    totalDrawn += take;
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
        private const float SnapshotCacheTtlSeconds = 0.2f;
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
            public Transform Pivot;
            public readonly List<WaterPipeNode> PipeNodes = new List<WaterPipeNode>();
            public readonly List<Block> PipeBlocks = new List<Block>();
            public readonly List<WaterSourcePort> SourcePorts = new List<WaterSourcePort>();
            public readonly List<Block> SourcePortBlocks = new List<Block>();
            public readonly List<Vector3> SourcePortWorldPositions = new List<Vector3>();
            public readonly List<Tank> SourceTanksById = new List<Tank>();
            public readonly List<WaterSourcePort> VisualPorts = new List<WaterSourcePort>();
            public readonly List<Vector3> VisualPortRayTargets = new List<Vector3>();
            public readonly List<Transform> VisualPortIgnoreTransforms = new List<Transform>();
        }

        private static RaftWaterNetworkSnapshot _cachedSnapshot;
        private static readonly List<RegisteredMachineInlet> _registeredMachineInlets = new List<RegisteredMachineInlet>();

        static VanillaFluidSupplyAdapter()
        {
            RaftGameFacade.OnSessionCleanup += HandleSessionCleanup;
        }

        private static void HandleSessionCleanup()
        {
            _cachedSnapshot = null;
            _registeredMachineInlets.Clear();
        }

        internal static void InvalidateSnapshot()
        {
            _cachedSnapshot = null;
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
                    _cachedSnapshot = null;
                    return;
                }
            }

            RegisteredMachineInlet entry = new RegisteredMachineInlet();
            entry.MachineTransform = machineTransform;
            entry.AnchorTileLocalPos = anchorTileLocalPos;
            entry.OutwardDirLocal = outwardDirLocal;
            entry.FlangeProbeLocalPos = flangeProbeLocalPos;
            _registeredMachineInlets.Add(entry);
            _cachedSnapshot = null;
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
            _cachedSnapshot = null;
        }

        internal static RaftWaterNetworkSnapshot GetOrBuildSnapshot(Transform pivot)
        {
            if (pivot == null)
            {
                return null;
            }

            float now = Time.unscaledTime;
            if (_cachedSnapshot != null
                && _cachedSnapshot.Pivot == pivot
                && (now - _cachedSnapshot.Timestamp) <= SnapshotCacheTtlSeconds)
            {
                return _cachedSnapshot;
            }

            RaftWaterNetworkSnapshot snap = BuildSnapshot(pivot, null);
            _cachedSnapshot = snap;
            return snap;
        }

        internal static RaftWaterNetworkSnapshot BuildSnapshot(Transform pivot, Transform excludingMachine)
        {
            if (pivot == null)
            {
                return null;
            }

            bool buildVisualPorts = RuntimeServices.HasClient;
            RaftWaterNetworkSnapshot snap = new RaftWaterNetworkSnapshot();
            snap.Timestamp = Time.unscaledTime;
            snap.Pivot = pivot;

            List<Block> placed = BlockCreator.GetPlacedBlocks();
            if (placed != null)
            {
                for (int i = 0; i < placed.Count; i++)
                {
                    Block b = placed[i];
                    if (b == null || b.gameObject == null || !b.gameObject.activeInHierarchy || b.buildableItem == null)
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
                            int sourceId = snap.SourceTanksById.Count;
                            snap.SourceTanksById.Add(t);
                            AddSourcePort(snap, pivot, sourceId, b, outputPortWorld, portDirWorld);
                            AddSourcePort(snap, pivot, sourceId, b, inputPortWorld, portDirWorld);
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
                            int sourceId = snap.SourceTanksById.Count;
                            snap.SourceTanksById.Add(t);
                            AddSourcePort(snap, pivot, sourceId, b, outputPortWorld, portDirWorld);
                        }
                    }
                    else if (buildVisualPorts && WaterPipeNetworkSolver.IsVanillaSprinklerItemName(uname))
                    {
                        // 原版洒水器入水口位于原点 (0, 0, 0) 朝 -Z (-transform.forward)，仅加入视觉端口，不作为水源
                        Vector3 inputPortWorld = b.transform.position;
                        Vector3 portDirWorld = -b.transform.forward;
                        Vector3 upOffset = b.transform.up * PipeCenterlineHeight;

                        AddVisualPort(snap, pivot, -1, inputPortWorld, portDirWorld, inputPortWorld + upOffset, b.transform);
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

                    Vector3 anchorWorld = reg.MachineTransform.TransformPoint(reg.AnchorTileLocalPos);
                    Vector3 outDirWorld = reg.MachineTransform.TransformDirection(reg.OutwardDirLocal);
                    Vector3 flangeProbeWorld = reg.MachineTransform.TransformPoint(reg.FlangeProbeLocalPos);
                    AddVisualPort(snap, pivot, -1, anchorWorld, outDirWorld, flangeProbeWorld, reg.MachineTransform);
                }
            }

            return snap;
        }

        private static void AddSourcePort(
            RaftWaterNetworkSnapshot snap,
            Transform pivot,
            int sourceId,
            Block sourceBlock,
            Vector3 portWorldPos,
            Vector3 portOutDirWorld)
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
            snap.SourcePorts.Add(new WaterSourcePort(sourceId, snapped, outDirX, outDirZ));
            snap.SourcePortBlocks.Add(sourceBlock);
            snap.SourcePortWorldPositions.Add(portWorldPos);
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

            Transform pivot = RaftGameFacade.RaftLockedPivot;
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
                    Block bs = snap.SourcePortBlocks[portIdx];
                    if (bp == null || bs == null)
                    {
                        return false;
                    }
                    Vector3 portRayTarget = snap.SourcePortWorldPositions[portIdx] + bs.transform.up * PipeCenterlineHeight;
                    return HasLineOfSight(bp.transform.position, portRayTarget, bp.transform, bs.transform);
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
                status.ReachableSourceTanks = new List<Tank>(topo.ReachableSourceIds.Count);
                for (int i = 0; i < topo.ReachableSourceIds.Count; i++)
                {
                    int sid = topo.ReachableSourceIds[i];
                    if (sid >= 0 && sid < snap.SourceTanksById.Count)
                    {
                        Tank t = snap.SourceTanksById[sid];
                        if (t != null)
                        {
                            status.ReachableSourceTanks.Add(t);
                        }
                    }
                }
                status.HasWaterSource = status.ReachableSourceTanks.Count > 0;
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
    }
}
