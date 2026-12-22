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

        public static bool TryGetSpec(string uniqueName, out FluidContainerSpec spec)
        {
            if (string.IsNullOrEmpty(uniqueName))
            {
                spec = null;
                return false;
            }
            return Specs.TryGetValue(uniqueName, out spec);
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
    /// 零 Unity 依赖的偶数格大建筑吸附与阳离子炮后方入水口几何判定。
    /// </summary>
    public static class WaterInletGeometry
    {
        public const float RaftTileSize = 1.5f;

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
        /// 判断一个原版水管节点（已转换到阳离子炮本地坐标系）是否位于后方入水口法兰 (0, 0.46, -4.55) 的直连判定区内。
        /// 仅接受紧贴后方入水口中央两格甲板地基中心 (±0.75, 0, -5.25) 附近同层的水管，拒绝侧边、前侧、角落及二楼水管。
        /// </summary>
        public static bool IsPipeAtCationCannonInlet(float localX, float localY, float localZ)
        {
            if (Math.Abs(localY) > 0.85f)
            {
                return false;
            }
            if (Math.Abs(localX) > 1.25f)
            {
                return false;
            }
            return localZ >= -6.00f && localZ <= -4.40f;
        }
    }
}
