using System;
using System.Collections.Generic;

namespace IndustrialRaft.Systems.Fluids
{
    public enum FluidRequirementKind
    {
        None = 0,
        AnyWater = 1,
        FreshWater = 2
    }

    public enum FluidKind
    {
        None = 0,
        SaltWater = 1,
        FreshWater = 2
    }

    public sealed class FluidContainerSpec
    {
        public readonly string ItemName;
        public readonly FluidKind Kind;
        public readonly float UnitsPerUse;
        public readonly string EmptyItemName;

        public FluidContainerSpec(string itemName, FluidKind kind, float unitsPerUse, string emptyItemName)
        {
            ItemName = itemName;
            Kind = kind;
            UnitsPerUse = unitsPerUse;
            EmptyItemName = emptyItemName;
        }
    }

    /// <summary>
    /// 零 Unity 依赖的原版流体容器映射表（淡水/海水杯、瓶、水壶）。
    /// 单位与原版 Raft Tank 一致：1 次饮用/倾倒 = 10 单位（水杯 10，水瓶 2×10，水壶 5×10）。
    /// </summary>
    public static class FluidContainerCatalog
    {
        private static readonly Dictionary<string, FluidContainerSpec> Specs =
            new Dictionary<string, FluidContainerSpec>(StringComparer.OrdinalIgnoreCase)
            {
                { "PlasticCup_Water", new FluidContainerSpec("PlasticCup_Water", FluidKind.FreshWater, 10f, "PlasticCup_Empty") },
                { "PlasticCup_SaltWater", new FluidContainerSpec("PlasticCup_SaltWater", FluidKind.SaltWater, 10f, "PlasticCup_Empty") },
                { "PlasticBottle_Water", new FluidContainerSpec("PlasticBottle_Water", FluidKind.FreshWater, 10f, "PlasticBottle_Empty") },
                { "PlasticBottle_SaltWater", new FluidContainerSpec("PlasticBottle_SaltWater", FluidKind.SaltWater, 10f, "PlasticBottle_Empty") },
                { "Canteen_Water", new FluidContainerSpec("Canteen_Water", FluidKind.FreshWater, 10f, "Canteen_Empty") },
                { "Canteen_SaltWater", new FluidContainerSpec("Canteen_SaltWater", FluidKind.SaltWater, 10f, "Canteen_Empty") }
            };

        private static readonly Dictionary<string, FluidContainerSpec> EmptyToFreshSpecs =
            new Dictionary<string, FluidContainerSpec>(StringComparer.OrdinalIgnoreCase)
            {
                { "PlasticCup_Empty", new FluidContainerSpec("PlasticCup_Water", FluidKind.FreshWater, 10f, "PlasticCup_Empty") },
                { "PlasticBottle_Empty", new FluidContainerSpec("PlasticBottle_Water", FluidKind.FreshWater, 10f, "PlasticBottle_Empty") },
                { "Canteen_Empty", new FluidContainerSpec("Canteen_Water", FluidKind.FreshWater, 10f, "Canteen_Empty") }
            };

        public static bool TryGetSpec(string uniqueName, out FluidContainerSpec spec)
        {
            if (string.IsNullOrEmpty(uniqueName))
            {
                spec = null;
                return false;
            }
            return Specs.TryGetValue(uniqueName, out spec);
        }

        /// <summary>
        /// 判断物品是否为可向其中灌装淡水的空容器或淡水容器（返回对应的淡水容器规格）。
        /// </summary>
        public static bool TryGetFreshWaterFillSpec(string uniqueName, out FluidContainerSpec freshSpec, out bool isEmptyContainer)
        {
            freshSpec = null;
            isEmptyContainer = false;
            if (string.IsNullOrEmpty(uniqueName))
            {
                return false;
            }
            if (EmptyToFreshSpecs.TryGetValue(uniqueName, out freshSpec))
            {
                isEmptyContainer = true;
                return true;
            }
            FluidContainerSpec existing;
            if (Specs.TryGetValue(uniqueName, out existing) && existing.Kind == FluidKind.FreshWater)
            {
                freshSpec = existing;
                isEmptyContainer = false;
                return true;
            }
            return false;
        }

        public static FluidRequirementKind ParseRequirement(string raw)
        {
            if (string.IsNullOrEmpty(raw))
            {
                return FluidRequirementKind.None;
            }
            if (string.Equals(raw, "AnyWater", StringComparison.OrdinalIgnoreCase))
            {
                return FluidRequirementKind.AnyWater;
            }
            if (string.Equals(raw, "FreshWater", StringComparison.OrdinalIgnoreCase))
            {
                return FluidRequirementKind.FreshWater;
            }
            return FluidRequirementKind.None;
        }
    }

    /// <summary>
    /// 零 Unity 依赖的机器内部流体储罐纯逻辑：
    /// 负责流体类型准入校验、容量上限裁剪、批次/单发消耗与归一化液位计算。
    /// </summary>
    public sealed class FluidTankLogic
    {
        private FluidRequirementKind _requirement;
        private float _capacity;
        private float _currentAmount;

        public FluidTankLogic(FluidRequirementKind requirement, float capacity)
        {
            Configure(requirement, capacity);
        }

        public FluidRequirementKind Requirement
        {
            get { return _requirement; }
        }

        public float Capacity
        {
            get { return _capacity; }
        }

        public float CurrentAmount
        {
            get { return _currentAmount; }
        }

        public float RemainingSpace
        {
            get { return _capacity > _currentAmount ? (_capacity - _currentAmount) : 0f; }
        }

        public bool IsEnabled
        {
            get { return _requirement != FluidRequirementKind.None && _capacity > 0.001f; }
        }

        public bool IsFull
        {
            get { return !IsEnabled || _currentAmount >= _capacity - 0.001f; }
        }

        public float FillRatio
        {
            get
            {
                if (!IsEnabled)
                {
                    return 1f;
                }
                float r = _currentAmount / _capacity;
                if (r < 0f) return 0f;
                if (r > 1f) return 1f;
                return r;
            }
        }

        public void Configure(FluidRequirementKind requirement, float capacity)
        {
            _requirement = requirement;
            _capacity = capacity > 0f ? capacity : 0f;
            if (_currentAmount > _capacity)
            {
                _currentAmount = _capacity;
            }
            if (_currentAmount < 0f)
            {
                _currentAmount = 0f;
            }
        }

        public bool Accepts(FluidKind kind)
        {
            if (!IsEnabled || kind == FluidKind.None)
            {
                return false;
            }
            if (_requirement == FluidRequirementKind.FreshWater)
            {
                return kind == FluidKind.FreshWater;
            }
            return kind == FluidKind.FreshWater || kind == FluidKind.SaltWater;
        }

        public bool HasEnough(float requiredAmount)
        {
            if (!IsEnabled || requiredAmount <= 0.0001f)
            {
                return true;
            }
            return _currentAmount + 0.001f >= requiredAmount;
        }

        public float TryAdd(FluidKind kind, float amount)
        {
            if (!Accepts(kind) || amount <= 0f)
            {
                return 0f;
            }
            float space = RemainingSpace;
            if (space <= 0.0001f)
            {
                return 0f;
            }
            float added = amount < space ? amount : space;
            _currentAmount += added;
            if (_currentAmount > _capacity)
            {
                _currentAmount = _capacity;
            }
            return added;
        }

        public bool TryConsume(float amount)
        {
            if (!IsEnabled || amount <= 0.0001f)
            {
                return true;
            }
            if (!HasEnough(amount))
            {
                return false;
            }
            _currentAmount -= amount;
            if (_currentAmount < 0.0001f)
            {
                _currentAmount = 0f;
            }
            return true;
        }

        public void SetAmount(float amount)
        {
            if (!IsEnabled)
            {
                _currentAmount = 0f;
                return;
            }
            if (amount < 0f) amount = 0f;
            if (amount > _capacity) amount = _capacity;
            _currentAmount = amount;
        }
    }

    /// <summary>
    /// 零 Unity 依赖的偶数格大建筑吸附与工业设备入水口精确网格判定。
    /// </summary>
    public static class WaterInletGeometry
    {
        public const float RaftTileSize = 1.5f;

        // 阳离子炮后方右中侧入水口（对应 4×6 炮座最末排右侧锚点 (+0.75, 0, -3.75)，朝 -Z 对接 (+0.75, 0.14, -5.25)）
        public const float CationCannonInletAnchorX = 0.75f;
        public const float CationCannonInletAnchorZ = -3.75f;
        public const float CationCannonInletFlangeY = 0.14f;
        public const float CationCannonInletFlangeZ = -4.50f;

        // 湿法处理器（高压洗矿机 / 工业电解槽）后方中央入水口（锚点 (0, 0, -1.50)，朝 -Z 对接 (0, 0.14, -3.00)）
        public const float WetProcessorInletAnchorX = 0f;
        public const float WetProcessorInletAnchorZ = -1.50f;
        public const float WetProcessorInletFlangeY = 0.14f;
        public const float WetProcessorInletFlangeZ = -2.25f;

        // 1×1 小型洒水器后方中央入水口（锚点 (0, 0, 0)，朝 -Z 对接 (0, 0.14, -1.50)）
        public const float SmallSprinklerInletAnchorX = 0f;
        public const float SmallSprinklerInletAnchorZ = 0f;
        public const float SmallSprinklerInletFlangeY = 0.14f;
        public const float SmallSprinklerInletFlangeZ = -0.75f;

        // 2×2 超级计算机后方右侧入水口（锚点 (+0.75, 0, -0.75)，朝 -Z 对接 (+0.75, 0.14, -2.25)）
        public const float SupercomputerInletAnchorX = 0.75f;
        public const float SupercomputerInletAnchorZ = -0.75f;
        public const float SupercomputerInletFlangeY = 0.14f;
        public const float SupercomputerInletFlangeZ = -1.50f;

        // 2×2 工业反渗透净水机后方右侧淡水出水口（锚点 (+0.75, 0, -0.75)，朝 -Z 对接 (+0.75, 0.14, -2.25)）
        public const float DesalinatorOutletAnchorX = 0.75f;
        public const float DesalinatorOutletAnchorZ = -0.75f;
        public const float DesalinatorOutletFlangeY = 0.14f;
        public const float DesalinatorOutletFlangeZ = -1.50f;

        // 1×1 工业储水罐前后双通接口（锚点 (0, 0, 0)，朝 -Z 与 +Z 分别对接 (0, 0.14, ∓1.50)）
        public const float WaterTankPortAnchorX = 0f;
        public const float WaterTankPortAnchorZ = 0f;
        public const float WaterTankPortFlangeY = 0.14f;
        public const float WaterTankPortNegZFlangeZ = -0.75f;
        public const float WaterTankPortPosZFlangeZ = 0.75f;

        /// <summary>
        /// Raft 地基中心位于 (n + 0.5) * 1.5m，地基边缘缝隙交点位于 n * 1.5m。
        /// 4×4 / 4×6 等偶数格宽/深建筑必须吸附到 n * 1.5m 缝隙交点，四边才会严丝合缝对齐整格地基。
        /// 使用 Floor(v / 1.5 + 0.5001) 而非银行家舍入 Math.Round，确保连续地基中心逐格一一映射，不跳过奇数倍 1.5m。
        /// </summary>
        public static float SnapEvenFootprintCoord(float localCoord)
        {
            return (float)Math.Floor((localCoord / (double)RaftTileSize) + 0.5001) * RaftTileSize;
        }

        /// <summary>
        /// 奇数格建筑（如 3×3 电动引擎）锚点必须对齐 Raft 地基中心 (n + 0.5) * 1.5m。
        /// </summary>
        public static float SnapFoundationCenterCoord(float localCoord)
        {
            return (float)Math.Floor(localCoord / (double)RaftTileSize) * RaftTileSize + (RaftTileSize * 0.5f);
        }

        /// <summary>
        /// 判断一个原版水管节点（已转换到阳离子炮本地坐标系）是否位于后方精确单口直连格 (+0.75, 0, -5.25)。
        /// 严格对齐原版网格步进：仅接受锚点 (+0.75, 0, -3.75) 沿 -Z 步进 1.5m 的同层水管。
        /// </summary>
        public static bool IsPipeAtCationCannonInlet(float localX, float localY, float localZ)
        {
            GridVec3 anchor = GridVec3.SnapToRaftPipeGrid(CationCannonInletAnchorX, 0f, CationCannonInletAnchorZ);
            GridVec3 pipePos = GridVec3.SnapToRaftPipeGrid(localX, localY, localZ);
            return WaterPipeNetworkSolver.IsPortConnectedToPipe(anchor, 0, -1, pipePos);
        }

        /// <summary>
        /// 判断一个原版水管节点（已转换到湿法处理器本地坐标系）是否位于后方精确单口直连格 (0, 0, -3.00)。
        /// 严格对齐原版网格步进：仅接受锚点 (0, 0, -1.50) 沿 -Z 步进 1.5m 的同层水管。
        /// </summary>
        public static bool IsPipeAtWetProcessorInlet(float localX, float localY, float localZ)
        {
            GridVec3 anchor = GridVec3.SnapToRaftPipeGrid(WetProcessorInletAnchorX, 0f, WetProcessorInletAnchorZ);
            GridVec3 pipePos = GridVec3.SnapToRaftPipeGrid(localX, localY, localZ);
            return WaterPipeNetworkSolver.IsPortConnectedToPipe(anchor, 0, -1, pipePos);
        }

        /// <summary>
        /// 判断一个原版水管节点（已转换到 1×1 小型洒水器本地坐标系）是否位于后方精确单口直连格 (0, 0.14, -1.50)。
        /// 严格对齐原版网格步进：仅接受锚点 (0, 0, 0) 沿 -Z 步进 1.5m 的同层水管。
        /// </summary>
        public static bool IsPipeAtSmallSprinklerInlet(float localX, float localY, float localZ)
        {
            GridVec3 anchor = GridVec3.SnapToRaftPipeGrid(SmallSprinklerInletAnchorX, 0f, SmallSprinklerInletAnchorZ);
            GridVec3 pipePos = GridVec3.SnapToRaftPipeGrid(localX, localY, localZ);
            return WaterPipeNetworkSolver.IsPortConnectedToPipe(anchor, 0, -1, pipePos);
        }

        /// <summary>
        /// 判断一个原版水管节点（已转换到 2×2 超级计算机本地坐标系）是否位于后方精确单口直连格 (+0.75, 0.14, -2.25)。
        /// 严格对齐原版网格步进：仅接受锚点 (+0.75, 0, -0.75) 沿 -Z 步进 1.5m 的同层水管。
        /// </summary>
        public static bool IsPipeAtSupercomputerInlet(float localX, float localY, float localZ)
        {
            GridVec3 anchor = GridVec3.SnapToRaftPipeGrid(SupercomputerInletAnchorX, 0f, SupercomputerInletAnchorZ);
            GridVec3 pipePos = GridVec3.SnapToRaftPipeGrid(localX, localY, localZ);
            return WaterPipeNetworkSolver.IsPortConnectedToPipe(anchor, 0, -1, pipePos);
        }

        public static bool IsPipeAtDesalinatorOutlet(float localX, float localY, float localZ)
        {
            GridVec3 anchor = GridVec3.SnapToRaftPipeGrid(DesalinatorOutletAnchorX, 0f, DesalinatorOutletAnchorZ);
            GridVec3 pipePos = GridVec3.SnapToRaftPipeGrid(localX, localY, localZ);
            return WaterPipeNetworkSolver.IsPortConnectedToPipe(anchor, 0, -1, pipePos);
        }

        public static bool IsPipeAtWaterTankNegZPort(float localX, float localY, float localZ)
        {
            GridVec3 anchor = GridVec3.SnapToRaftPipeGrid(WaterTankPortAnchorX, 0f, WaterTankPortAnchorZ);
            GridVec3 pipePos = GridVec3.SnapToRaftPipeGrid(localX, localY, localZ);
            return WaterPipeNetworkSolver.IsPortConnectedToPipe(anchor, 0, -1, pipePos);
        }

        public static bool IsPipeAtWaterTankPosZPort(float localX, float localY, float localZ)
        {
            GridVec3 anchor = GridVec3.SnapToRaftPipeGrid(WaterTankPortAnchorX, 0f, WaterTankPortAnchorZ);
            GridVec3 pipePos = GridVec3.SnapToRaftPipeGrid(localX, localY, localZ);
            return WaterPipeNetworkSolver.IsPortConnectedToPipe(anchor, 0, 1, pipePos);
        }
    }
}
