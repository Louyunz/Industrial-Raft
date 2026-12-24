using System;
using System.Collections.Generic;

namespace IndustrialRaft.Systems.Fluids
{
    /// <summary>
    /// 零 Unity 依赖的木筏水管离散网格坐标（基于 Raft lockedPivot 坐标系）。
    /// 水平步进 1.5m（吸附精度 0.75m，兼容地基中心与缝隙交点），垂直步进 1.21m（半层高）。
    /// </summary>
    public struct GridVec3 : IEquatable<GridVec3>
    {
        public const float HorizontalStep = 1.5f;
        public const float HorizontalSnap = 0.75f;
        public const float VerticalStep = 1.21f;
        public const float GridEpsilon = 0.06f;
        public const float VerticalNeighborEpsilon = 0.12f;

        public readonly float X;
        public readonly float Y;
        public readonly float Z;

        public GridVec3(float x, float y, float z)
        {
            X = NormalizeZero(x);
            Y = NormalizeZero(y);
            Z = NormalizeZero(z);
        }

        private static float NormalizeZero(float v)
        {
            return Math.Abs(v) < 0.0001f ? 0f : v;
        }

        /// <summary>
        /// 一位小数稳定取整（用于垂直半层高度与哈希键稳定化）。
        /// </summary>
        public static float KeySafeRound(float v)
        {
            float r = (float)(Math.Round(v * 10.0) / 10.0);
            return NormalizeZero(r);
        }

        /// <summary>
        /// 两位小数稳定取整（完整保留 0.75m 倍数的 .00/.25/.50/.75 精确坐标，避免 0.75 舍入为 0.8 破坏 1.5m 邻接判定）。
        /// </summary>
        private static float HorizontalSafeRound(float v)
        {
            float r = (float)(Math.Round(v * 100.0) / 100.0);
            return NormalizeZero(r);
        }

        /// <summary>
        /// 将 Raft lockedPivot 本地坐标吸附到标准原版水管拓扑网格：
        /// - 底层水管 localPos.y = 0.14f -> 0.0f（与机器及水箱 Y = 0.0f 同层对齐）
        /// - 二层/半层水管 localPos.y = 1.35f -> 1.2f（与 1.21f 吸附后的 1.2f 对齐）
        /// - XZ 精确吸附至 0.75m 增量
        /// </summary>
        public static GridVec3 SnapToRaftPipeGrid(float x, float y, float z)
        {
            float sx = HorizontalSafeRound((float)Math.Round(x / (double)HorizontalSnap) * HorizontalSnap);
            float sy = KeySafeRound((float)Math.Round(y / (double)VerticalStep) * VerticalStep);
            float sz = HorizontalSafeRound((float)Math.Round(z / (double)HorizontalSnap) * HorizontalSnap);
            return new GridVec3(sx, sy, sz);
        }

        public bool Equals(GridVec3 other)
        {
            return Math.Abs(X - other.X) <= 0.0001f
                && Math.Abs(Y - other.Y) <= 0.0001f
                && Math.Abs(Z - other.Z) <= 0.0001f;
        }

        public override bool Equals(object obj)
        {
            if (obj is GridVec3)
            {
                return Equals((GridVec3)obj);
            }
            return false;
        }

        public override int GetHashCode()
        {
            unchecked
            {
                int hx = ((int)Math.Round(X * 100.0)).GetHashCode();
                int hy = ((int)Math.Round(Y * 10.0)).GetHashCode();
                int hz = ((int)Math.Round(Z * 100.0)).GetHashCode();
                int hash = 17;
                hash = hash * 31 + hx;
                hash = hash * 31 + hy;
                hash = hash * 31 + hz;
                return hash;
            }
        }

        public override string ToString()
        {
            return string.Format("({0:F2}, {1:F1}, {2:F2})", X, Y, Z);
        }
    }

    /// <summary>
    /// 水管网络中的一个原版淡水管节点（Placeable_Pipe_Water）。
    /// </summary>
    public struct WaterPipeNode
    {
        public readonly int Id;
        public readonly GridVec3 SnappedPos;

        public WaterPipeNode(int id, GridVec3 snappedPos)
        {
            Id = id;
            SnappedPos = snappedPos;
        }
    }

    /// <summary>
    /// 管网淡水源角色分类：
    /// Producer（产水设备：反渗透净水机、原版电动净水器）优先供水；
    /// Buffer（缓冲储罐：工业储水罐、原版储水箱）在产水设备停机或断电时兜底供水。
    /// </summary>
    public enum FluidSourceRole
    {
        Producer = 0,
        Buffer = 1
    }

    /// <summary>
    /// 淡水管网下游受水目标（Sink）供水优先级（数值越大越优先供水）：
    /// CriticalConsumer（主动用水设备，如洒水器） > StandardConsumer（其他 Input_Water 用水机） > BufferTank（储水箱等缓冲罐）。
    /// </summary>
    public enum WaterSupplyPriority
    {
        BufferTank = 20,
        StandardConsumer = 60,
        CriticalConsumer = 100
    }

    /// <summary>
    /// 零 Unity 依赖的下游受水目标需求快照，用于按优先级分配可推送水量。
    /// </summary>
    public struct WaterSinkDemand
    {
        public readonly int SinkIndex;
        public readonly int Priority;
        public readonly bool IsBuffer;
        public readonly float CurrentAmount;
        public readonly float Capacity;

        public float RemainingCapacity
        {
            get
            {
                float rem = Capacity - CurrentAmount;
                return rem > 0f ? rem : 0f;
            }
        }

        public float FillRatio
        {
            get
            {
                if (Capacity <= 0.001f)
                {
                    return 1f;
                }
                float r = CurrentAmount / Capacity;
                if (r < 0f) return 0f;
                if (r > 1f) return 1f;
                return r;
            }
        }

        public WaterSinkDemand(int sinkIndex, int priority, bool isBuffer, float currentAmount, float capacity)
        {
            SinkIndex = sinkIndex;
            Priority = priority;
            IsBuffer = isBuffer;
            CurrentAmount = currentAmount;
            Capacity = capacity;
        }

        public WaterSinkDemand(int sinkIndex, WaterSupplyPriority priority, bool isBuffer, float currentAmount, float capacity)
            : this(sinkIndex, (int)priority, isBuffer, currentAmount, capacity)
        {
        }
    }

    /// <summary>
    /// 按优先级分配算法产出的单个目标供水额度。
    /// </summary>
    public struct WaterSinkAllocation
    {
        public readonly int SinkIndex;
        public readonly float Amount;

        public WaterSinkAllocation(int sinkIndex, float amount)
        {
            SinkIndex = sinkIndex;
            Amount = amount;
        }
    }

    /// <summary>
    /// 淡水源设备（原版储水箱、原版电动净水器、工业反渗透净水机或工业储水罐）的一个定向出水/连接端口。
    /// </summary>
    public struct WaterSourcePort
    {
        public readonly int SourceId;
        public readonly GridVec3 AnchorSnappedPos;
        public readonly int OutDirX;
        public readonly int OutDirZ;
        public readonly FluidSourceRole Role;

        public WaterSourcePort(int sourceId, GridVec3 anchorSnappedPos, int outDirX, int outDirZ)
            : this(sourceId, anchorSnappedPos, outDirX, outDirZ, FluidSourceRole.Producer)
        {
        }

        public WaterSourcePort(int sourceId, GridVec3 anchorSnappedPos, int outDirX, int outDirZ, FluidSourceRole role)
        {
            SourceId = sourceId;
            AnchorSnappedPos = anchorSnappedPos;
            OutDirX = outDirX;
            OutDirZ = outDirZ;
            Role = role;
        }
    }

    /// <summary>
    /// 工业设备的一个定向淡水入口规格（锚点格子 + 朝外法向）。
    /// </summary>
    public struct MachineWaterInletSpec
    {
        public readonly GridVec3 AnchorSnappedPos;
        public readonly int OutDirX;
        public readonly int OutDirZ;

        public MachineWaterInletSpec(GridVec3 anchorSnappedPos, int outDirX, int outDirZ)
        {
            AnchorSnappedPos = anchorSnappedPos;
            OutDirX = outDirX;
            OutDirZ = outDirZ;
        }
    }

    /// <summary>
    /// 净室水管拓扑求解结果。
    /// </summary>
    public sealed class WaterPipeTopologyResult
    {
        public bool IsPipeConnected;
        public int EntryPipeIndex;
        public int EntryPipeId;
        public int VisitedPipeCount;
        public readonly List<int> ReachableSourceIds;
        public readonly List<int> ReachableSinkIds;

        public WaterPipeTopologyResult()
        {
            EntryPipeIndex = -1;
            EntryPipeId = -1;
            ReachableSourceIds = new List<int>();
            ReachableSinkIds = new List<int>();
        }
    }

    /// <summary>
    /// 零 Unity 依赖、零原版 Pipe/Bitmask 代码依赖的淡水管网拓扑求解器。
    /// 严格按原版物品 UniqueName 白名单识别淡水管道与淡水源，并按 6 邻域正交规则 + 视线遮挡回调执行 BFS。
    /// </summary>
    public static class WaterPipeNetworkSolver
    {
        public const string VanillaWaterPipeItemName = "Placeable_Pipe_Water";
        public const string VanillaWaterTankItemName = "Placeable_WaterTank";
        public const string VanillaElectricPurifierItemName = "Placeable_Electric_Purifier";
        public const string VanillaSprinklerItemName = "Placeable_Sprinkler";

        public const string VanillaFuelPipeItemName = "Placeable_Pipe_Fuel";
        public const string VanillaFuelTankItemName = "Placeable_FuelTank";

        // Raft 原版 6 向水管邻接位掩码（与 SO_TileBitmaskAsset_Pipe_Water / Pipe_Fuel 64 项网格表一一对应）
        public const int BitPosZ = 1;  // +Z (1 << 0)
        public const int BitNegX = 2;  // -X (1 << 1)
        public const int BitPosX = 4;  // +X (1 << 2)
        public const int BitNegZ = 8;  // -Z (1 << 3)
        public const int BitPosY = 16; // +Y (1 << 4)
        public const int BitNegY = 32; // -Y (1 << 5)

        /// <summary>
        /// 严格白名单：仅允许原版淡水管道 Placeable_Pipe_Water（拒绝燃油管、自制管或任何子串模糊匹配）。
        /// </summary>
        public static bool IsVanillaWaterPipeItemName(string uniqueName)
        {
            return !string.IsNullOrEmpty(uniqueName)
                && string.Equals(uniqueName, VanillaWaterPipeItemName, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// 严格白名单：仅允许原版燃油管道 Placeable_Pipe_Fuel（拒绝淡水管、自制管或任何子串模糊匹配）。
        /// </summary>
        public static bool IsVanillaFuelPipeItemName(string uniqueName)
        {
            return !string.IsNullOrEmpty(uniqueName)
                && string.Equals(uniqueName, VanillaFuelPipeItemName, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// 严格白名单：仅匹配原版燃油储罐 Placeable_FuelTank。
        /// </summary>
        public static bool IsVanillaFuelTankItemName(string uniqueName)
        {
            return !string.IsNullOrEmpty(uniqueName)
                && string.Equals(uniqueName, VanillaFuelTankItemName, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// 严格白名单：仅匹配原版储水箱 Placeable_WaterTank。
        /// </summary>
        public static bool IsVanillaWaterTankItemName(string uniqueName)
        {
            return !string.IsNullOrEmpty(uniqueName)
                && string.Equals(uniqueName, VanillaWaterTankItemName, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// 严格白名单：仅匹配原版电动净水器 Placeable_Electric_Purifier。
        /// </summary>
        public static bool IsVanillaElectricPurifierItemName(string uniqueName)
        {
            return !string.IsNullOrEmpty(uniqueName)
                && string.Equals(uniqueName, VanillaElectricPurifierItemName, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// 严格白名单：仅匹配原版洒水器 Placeable_Sprinkler（仅用于视觉弯管位掩码，不作为水源）。
        /// </summary>
        public static bool IsVanillaSprinklerItemName(string uniqueName)
        {
            return !string.IsNullOrEmpty(uniqueName)
                && string.Equals(uniqueName, VanillaSprinklerItemName, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// 将木筏本地 XZ 平面方向向量量化为四向正交单位向量 (±1, 0) 或 (0, ±1)。
        /// </summary>
        public static bool QuantizeCardinalXZ(float dx, float dz, out int outDirX, out int outDirZ)
        {
            float absX = Math.Abs(dx);
            float absZ = Math.Abs(dz);
            if (absX < 0.001f && absZ < 0.001f)
            {
                outDirX = 0;
                outDirZ = 0;
                return false;
            }
            if (absX >= absZ)
            {
                outDirX = dx >= 0f ? 1 : -1;
                outDirZ = 0;
            }
            else
            {
                outDirX = 0;
                outDirZ = dz >= 0f ? 1 : -1;
            }
            return true;
        }

        /// <summary>
        /// 判断两个已吸附的水管节点是否为 6 邻域正交邻居（±1.5m X、±1.5m Z、±1.21m Y）。
        /// </summary>
        public static bool AreOrthogonalPipeNeighbors(GridVec3 a, GridVec3 b)
        {
            float absDx = Math.Abs(a.X - b.X);
            float absDy = Math.Abs(a.Y - b.Y);
            float absDz = Math.Abs(a.Z - b.Z);

            bool stepX = Math.Abs(absDx - GridVec3.HorizontalStep) <= GridVec3.GridEpsilon
                && absDy <= GridVec3.GridEpsilon
                && absDz <= GridVec3.GridEpsilon;
            if (stepX)
            {
                return true;
            }

            bool stepZ = Math.Abs(absDz - GridVec3.HorizontalStep) <= GridVec3.GridEpsilon
                && absDy <= GridVec3.GridEpsilon
                && absDx <= GridVec3.GridEpsilon;
            if (stepZ)
            {
                return true;
            }

            bool stepY = Math.Abs(absDy - GridVec3.VerticalStep) <= GridVec3.VerticalNeighborEpsilon
                && absDx <= GridVec3.GridEpsilon
                && absDz <= GridVec3.GridEpsilon;
            return stepY;
        }

        /// <summary>
        /// 判断指定定向端口（锚点 + 朝外四向单位向量）是否与给定水管节点严格正对直连。
        /// </summary>
        public static bool IsPortConnectedToPipe(GridVec3 portAnchor, int outDirX, int outDirZ, GridVec3 pipePos)
        {
            if (Math.Abs(outDirX) + Math.Abs(outDirZ) != 1)
            {
                return false;
            }

            float expectedDx = outDirX * GridVec3.HorizontalStep;
            float expectedDz = outDirZ * GridVec3.HorizontalStep;
            return Math.Abs((pipePos.X - portAnchor.X) - expectedDx) <= GridVec3.GridEpsilon
                && Math.Abs((pipePos.Z - portAnchor.Z) - expectedDz) <= GridVec3.GridEpsilon
                && Math.Abs(pipePos.Y - portAnchor.Y) <= GridVec3.GridEpsilon;
        }

        /// <summary>
        /// 计算从 from 网格点指向正交邻格 to 的 6 向位掩码位（+Z=1, -X=2, +X=4, -Z=8, +Y=16, -Y=32），非正交邻格返回 0。
        /// </summary>
        public static int GetCardinalBitFromDelta(GridVec3 from, GridVec3 to)
        {
            float dx = to.X - from.X;
            float dy = to.Y - from.Y;
            float dz = to.Z - from.Z;
            float absDx = Math.Abs(dx);
            float absDy = Math.Abs(dy);
            float absDz = Math.Abs(dz);

            if (absDx <= GridVec3.GridEpsilon && absDy <= GridVec3.GridEpsilon)
            {
                if (Math.Abs(dz - GridVec3.HorizontalStep) <= GridVec3.GridEpsilon)
                {
                    return BitPosZ;
                }
                if (Math.Abs(dz + GridVec3.HorizontalStep) <= GridVec3.GridEpsilon)
                {
                    return BitNegZ;
                }
            }

            if (absDz <= GridVec3.GridEpsilon && absDy <= GridVec3.GridEpsilon)
            {
                if (Math.Abs(dx + GridVec3.HorizontalStep) <= GridVec3.GridEpsilon)
                {
                    return BitNegX;
                }
                if (Math.Abs(dx - GridVec3.HorizontalStep) <= GridVec3.GridEpsilon)
                {
                    return BitPosX;
                }
            }

            if (absDx <= GridVec3.GridEpsilon && absDz <= GridVec3.GridEpsilon)
            {
                if (Math.Abs(dy - GridVec3.VerticalStep) <= GridVec3.VerticalNeighborEpsilon)
                {
                    return BitPosY;
                }
                if (Math.Abs((from.Y - to.Y) - GridVec3.VerticalStep) <= GridVec3.VerticalNeighborEpsilon)
                {
                    return BitNegY;
                }
            }

            return 0;
        }

        /// <summary>
        /// 计算指定原版淡水管节点的 6 向视觉连接位掩码（0..63），用于驱动相邻原版水管自动弯折/三通/十字/直通接入工业设备法兰。
        /// visualPorts 包含储水箱进出口、电动净水器出口、洒水器入口以及所有活跃的工业设备入水口。
        /// </summary>
        public static int ComputePipeVisualBitmask(
            int pipeIndex,
            IList<WaterPipeNode> pipes,
            IList<WaterSourcePort> visualPorts,
            Func<int, int, bool> pipeToPipeHasSight,
            Func<int, int, bool> pipeToPortHasSight)
        {
            if (pipes == null || pipeIndex < 0 || pipeIndex >= pipes.Count)
            {
                return 0;
            }

            int mask = 0;
            GridVec3 center = pipes[pipeIndex].SnappedPos;

            for (int j = 0; j < pipes.Count; j++)
            {
                if (j == pipeIndex)
                {
                    continue;
                }

                int bit = GetCardinalBitFromDelta(center, pipes[j].SnappedPos);
                if (bit != 0 && (mask & bit) == 0)
                {
                    if (pipeToPipeHasSight == null || pipeToPipeHasSight(pipeIndex, j))
                    {
                        mask |= bit;
                    }
                }
            }

            if (visualPorts != null && visualPorts.Count > 0)
            {
                for (int p = 0; p < visualPorts.Count; p++)
                {
                    WaterSourcePort port = visualPorts[p];
                    if (!IsPortConnectedToPipe(port.AnchorSnappedPos, port.OutDirX, port.OutDirZ, center))
                    {
                        continue;
                    }

                    int bit = GetCardinalBitFromDelta(center, port.AnchorSnappedPos);
                    if (bit != 0 && (mask & bit) == 0)
                    {
                        if (pipeToPortHasSight == null || pipeToPortHasSight(pipeIndex, p))
                        {
                            mask |= bit;
                        }
                    }
                }
            }

            return mask;
        }

        /// <summary>
        /// 从指定设备入水口出发，通过 6 邻域 BFS 搜索所有连通的淡水管及可达淡水源。
        /// 回调参数均为列表索引：
        /// - inletToPipeHasSight(pipeIndex)
        /// - pipeToPipeHasSight(fromPipeIndex, toPipeIndex)
        /// - pipeToSourceHasSight(pipeIndex, sourcePortIndex)
        /// </summary>
        public static WaterPipeTopologyResult SolveInlet(
            MachineWaterInletSpec inlet,
            IList<WaterPipeNode> pipes,
            IList<WaterSourcePort> sourcePorts,
            Func<int, int, bool> pipeToPipeHasSight,
            Func<int, bool> inletToPipeHasSight,
            Func<int, int, bool> pipeToSourceHasSight)
        {
            return SolveInlet(
                inlet,
                pipes,
                sourcePorts,
                null,
                pipeToPipeHasSight,
                inletToPipeHasSight,
                pipeToSourceHasSight,
                null);
        }

        /// <summary>
        /// 扩展求解入口：同一次 6 邻域 BFS 同时发现可达水源（sourcePorts）与可达原版受水目标（sinkPorts）。
        /// </summary>
        public static WaterPipeTopologyResult SolveInlet(
            MachineWaterInletSpec inlet,
            IList<WaterPipeNode> pipes,
            IList<WaterSourcePort> sourcePorts,
            IList<WaterSourcePort> sinkPorts,
            Func<int, int, bool> pipeToPipeHasSight,
            Func<int, bool> inletToPipeHasSight,
            Func<int, int, bool> pipeToSourceHasSight,
            Func<int, int, bool> pipeToSinkHasSight)
        {
            WaterPipeTopologyResult result = new WaterPipeTopologyResult();
            if (pipes == null || pipes.Count == 0)
            {
                return result;
            }
            if (Math.Abs(inlet.OutDirX) + Math.Abs(inlet.OutDirZ) != 1)
            {
                return result;
            }

            int entryIdx = -1;
            for (int i = 0; i < pipes.Count; i++)
            {
                if (!IsPortConnectedToPipe(inlet.AnchorSnappedPos, inlet.OutDirX, inlet.OutDirZ, pipes[i].SnappedPos))
                {
                    continue;
                }
                if (inletToPipeHasSight != null && !inletToPipeHasSight(i))
                {
                    continue;
                }
                entryIdx = i;
                break;
            }

            if (entryIdx < 0)
            {
                return result;
            }

            result.IsPipeConnected = true;
            result.EntryPipeIndex = entryIdx;
            result.EntryPipeId = pipes[entryIdx].Id;

            bool[] visited = new bool[pipes.Count];
            Queue<int> queue = new Queue<int>();
            HashSet<int> seenSources = new HashSet<int>();
            HashSet<int> seenSinks = new HashSet<int>();
            List<int> producerIds = new List<int>();
            List<int> bufferIds = new List<int>();

            visited[entryIdx] = true;
            queue.Enqueue(entryIdx);

            while (queue.Count > 0)
            {
                int cur = queue.Dequeue();
                result.VisitedPipeCount++;
                GridVec3 curPos = pipes[cur].SnappedPos;

                if (sourcePorts != null && sourcePorts.Count > 0)
                {
                    for (int s = 0; s < sourcePorts.Count; s++)
                    {
                        WaterSourcePort port = sourcePorts[s];
                        if (seenSources.Contains(port.SourceId))
                        {
                            continue;
                        }
                        if (!IsPortConnectedToPipe(port.AnchorSnappedPos, port.OutDirX, port.OutDirZ, curPos))
                        {
                            continue;
                        }
                        if (pipeToSourceHasSight != null && !pipeToSourceHasSight(cur, s))
                        {
                            continue;
                        }
                        seenSources.Add(port.SourceId);
                        if (port.Role == FluidSourceRole.Buffer)
                        {
                            bufferIds.Add(port.SourceId);
                        }
                        else
                        {
                            producerIds.Add(port.SourceId);
                        }
                    }
                }

                if (sinkPorts != null && sinkPorts.Count > 0)
                {
                    for (int k = 0; k < sinkPorts.Count; k++)
                    {
                        WaterSourcePort port = sinkPorts[k];
                        if (seenSinks.Contains(port.SourceId))
                        {
                            continue;
                        }
                        if (!IsPortConnectedToPipe(port.AnchorSnappedPos, port.OutDirX, port.OutDirZ, curPos))
                        {
                            continue;
                        }
                        if (pipeToSinkHasSight != null && !pipeToSinkHasSight(cur, k))
                        {
                            continue;
                        }
                        seenSinks.Add(port.SourceId);
                        result.ReachableSinkIds.Add(port.SourceId);
                    }
                }

                for (int next = 0; next < pipes.Count; next++)
                {
                    if (visited[next])
                    {
                        continue;
                    }
                    if (!AreOrthogonalPipeNeighbors(curPos, pipes[next].SnappedPos))
                    {
                        continue;
                    }
                    if (pipeToPipeHasSight != null && !pipeToPipeHasSight(cur, next))
                    {
                        continue;
                    }
                    visited[next] = true;
                    queue.Enqueue(next);
                }
            }

            // 优先产出端（Producer），后缓冲端（Buffer）：产水机运行时优先直供，停机/断电时无缝由储水罐兜底
            for (int i = 0; i < producerIds.Count; i++)
            {
                result.ReachableSourceIds.Add(producerIds[i]);
            }
            for (int i = 0; i < bufferIds.Count; i++)
            {
                result.ReachableSourceIds.Add(bufferIds[i]);
            }

            return result;
        }

        /// <summary>
        /// 按优先级从高到低分配淡水推送额度（零 Unity 依赖，便于纯逻辑单元测试）：
        /// 1. 严格按 Priority 降序分配（CriticalConsumer > StandardConsumer > BufferTank）；
        /// 2. 同优先级内按当前液位比升序分配（越缺水越先补）；
        /// 3. 产水端（sourceIsBuffer=false）对所有目标直接满额供水；
        ///    缓冲端（sourceIsBuffer=true）对用水机（IsBuffer=false）直接供水，对同级缓冲罐（IsBuffer=true）采用防振荡均衡（2% 死区 + 50% 半差收敛）。
        /// </summary>
        public static List<WaterSinkAllocation> AllocateWaterByPriority(
            float maxPushBudget,
            IList<WaterSinkDemand> demands,
            bool sourceIsBuffer,
            float sourceCurrentAmount,
            float sourceCapacity,
            float equalizationDeadbandRatio = 0.02f)
        {
            List<WaterSinkAllocation> allocations = new List<WaterSinkAllocation>();
            if (maxPushBudget <= 0.01f || demands == null || demands.Count == 0)
            {
                return allocations;
            }

            List<WaterSinkDemand> ordered = new List<WaterSinkDemand>(demands.Count);
            for (int i = 0; i < demands.Count; i++)
            {
                if (demands[i].RemainingCapacity > 0.01f)
                {
                    ordered.Add(demands[i]);
                }
            }
            if (ordered.Count == 0)
            {
                return allocations;
            }

            ordered.Sort(delegate(WaterSinkDemand a, WaterSinkDemand b)
            {
                int prioCmp = b.Priority.CompareTo(a.Priority);
                if (prioCmp != 0)
                {
                    return prioCmp;
                }
                int ratioCmp = a.FillRatio.CompareTo(b.FillRatio);
                if (ratioCmp != 0)
                {
                    return ratioCmp;
                }
                return a.SinkIndex.CompareTo(b.SinkIndex);
            });

            float remainingBudget = maxPushBudget;
            float runningSourceAmount = sourceCurrentAmount;

            for (int i = 0; i < ordered.Count && remainingBudget > 0.01f; i++)
            {
                WaterSinkDemand d = ordered[i];
                float space = d.RemainingCapacity;
                if (space <= 0.01f)
                {
                    continue;
                }

                float give;
                if (sourceIsBuffer && d.IsBuffer)
                {
                    give = ComputeBufferEqualizationStep(
                        runningSourceAmount,
                        sourceCapacity,
                        d.CurrentAmount,
                        d.Capacity,
                        remainingBudget,
                        equalizationDeadbandRatio);
                }
                else
                {
                    give = remainingBudget < space ? remainingBudget : space;
                    if (sourceIsBuffer && give > runningSourceAmount)
                    {
                        give = runningSourceAmount;
                    }
                }

                if (give > 0.01f)
                {
                    allocations.Add(new WaterSinkAllocation(d.SinkIndex, give));
                    remainingBudget -= give;
                    runningSourceAmount -= give;
                    if (runningSourceAmount < 0f)
                    {
                        runningSourceAmount = 0f;
                    }
                }
            }

            return allocations;
        }

        private static float ComputeBufferEqualizationStep(
            float srcAmount,
            float srcCapacity,
            float dstAmount,
            float dstCapacity,
            float maxStepTransfer,
            float deadbandRatio)
        {
            if (srcCapacity <= 0.001f || dstCapacity <= 0.001f || maxStepTransfer <= 0.001f || srcAmount <= 0.001f)
            {
                return 0f;
            }

            float srcRatio = srcAmount / srcCapacity;
            float dstRatio = dstAmount / dstCapacity;
            if (srcRatio <= dstRatio + deadbandRatio)
            {
                return 0f;
            }

            float totalCap = srcCapacity + dstCapacity;
            float targetDstAmount = ((srcAmount + dstAmount) / totalCap) * dstCapacity;
            float delta = targetDstAmount - dstAmount;
            if (delta <= 0.001f)
            {
                return 0f;
            }

            float step = delta * 0.5f;
            if (step > maxStepTransfer) step = maxStepTransfer;
            float dstSpace = dstCapacity - dstAmount;
            if (step > dstSpace) step = dstSpace;
            if (step > srcAmount) step = srcAmount;
            return step > 0.001f ? step : 0f;
        }
    }
}
