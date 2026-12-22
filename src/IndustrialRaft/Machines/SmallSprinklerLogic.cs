using System;
using IndustrialRaft.Systems.Config;
using IndustrialRaft.Systems.Fluids;

namespace IndustrialRaft.Machines
{
    /// <summary>
    /// 零 Unity 依赖的小型洒水器纯逻辑（5x5 正方形覆盖、跨层高度过滤、功率需求计算与 1x1 后置入水口几何判定）。
    /// 所有数值均统一从 GameConfigStore（machines.json -> smallSprinkler）读取，缺失时返回 0，无硬编码回退。
    /// 纳入 tests/IndustrialRaft.Tests 单元测试覆盖。
    /// </summary>
    public static class SmallSprinklerLogic
    {
        public static float ActivePowerW
        {
            get
            {
                SmallSprinklerConfig cfg = GameConfigStore.GetSmallSprinklerConfig();
                return cfg != null ? cfg.ActivePowerW : 0f;
            }
        }

        public static float StandbyPowerW
        {
            get
            {
                SmallSprinklerConfig cfg = GameConfigStore.GetSmallSprinklerConfig();
                return cfg != null ? cfg.StandbyPowerW : 0f;
            }
        }

        public static float FreshWaterCapacity
        {
            get
            {
                SmallSprinklerConfig cfg = GameConfigStore.GetSmallSprinklerConfig();
                return cfg != null ? cfg.FreshWaterCapacity : 0f;
            }
        }

        public static float FreshWaterPerPlot
        {
            get
            {
                SmallSprinklerConfig cfg = GameConfigStore.GetSmallSprinklerConfig();
                return cfg != null ? cfg.FreshWaterPerPlot : 0f;
            }
        }

        public static float ScanIntervalSeconds
        {
            get
            {
                SmallSprinklerConfig cfg = GameConfigStore.GetSmallSprinklerConfig();
                return cfg != null ? cfg.ScanIntervalSeconds : 0f;
            }
        }

        /// <summary>5x5 正方形覆盖半宽（米，由 machines.json -> smallSprinkler.coverageHalfExtentMeters 配置）。</summary>
        public static float CoverageHalfExtentMeters
        {
            get
            {
                SmallSprinklerConfig cfg = GameConfigStore.GetSmallSprinklerConfig();
                return cfg != null ? cfg.CoverageHalfExtentMeters : 0f;
            }
        }

        /// <summary>同层高度过滤容差（米，由 machines.json -> smallSprinkler.verticalToleranceMeters 配置）。</summary>
        public static float VerticalToleranceMeters
        {
            get
            {
                SmallSprinklerConfig cfg = GameConfigStore.GetSmallSprinklerConfig();
                return cfg != null ? cfg.VerticalToleranceMeters : 0f;
            }
        }

        /// <summary>
        /// 判定目标种植箱（已转换至木筏锁定坐标系）是否位于洒水器 5x5 正方形同层覆盖范围内。
        /// 使用切比雪夫距离 max(|dx|, |dz|) <= halfExtent，确保四角 (2,2) 覆盖而第 6 格 (3,0) 严格排除。
        /// </summary>
        public static bool IsPlotInCoverageSquare(
            float sprinklerX,
            float sprinklerY,
            float sprinklerZ,
            float plotX,
            float plotY,
            float plotZ,
            float halfExtentMeters,
            float verticalToleranceMeters)
        {
            if (halfExtentMeters <= 0f || verticalToleranceMeters <= 0f)
            {
                return false;
            }

            float dy = Math.Abs(plotY - sprinklerY);
            if (dy > verticalToleranceMeters)
            {
                return false;
            }

            float dx = Math.Abs(plotX - sprinklerX);
            float dz = Math.Abs(plotZ - sprinklerZ);
            float chebyshev = dx > dz ? dx : dz;
            return chebyshev <= halfExtentMeters;
        }

        /// <summary>
        /// 根据开关与喷洒状态计算当前实时用电需求功率（W）。
        /// </summary>
        public static float ComputeDemandPowerW(
            bool switchOn,
            bool isSpraying,
            float activePowerW,
            float standbyPowerW)
        {
            if (!switchOn)
            {
                return 0f;
            }
            if (isSpraying)
            {
                return activePowerW > 0f ? activePowerW : 0f;
            }
            return standbyPowerW > 0f ? standbyPowerW : 0f;
        }

        /// <summary>
        /// 判断位于洒水器局部坐标的原版水管是否精准对接 1x1 后方 -Z 入水口 (0, 0.14, -1.50)。
        /// </summary>
        public static bool IsPipeAtSmallSprinklerInlet(float pipeLocalX, float pipeLocalY, float pipeLocalZ)
        {
            return WaterInletGeometry.IsPipeAtSmallSprinklerInlet(pipeLocalX, pipeLocalY, pipeLocalZ);
        }
    }
}
