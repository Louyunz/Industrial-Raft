using System;
using IndustrialRaft.Systems.Config;

namespace IndustrialRaft.Systems
{
    /// <summary>
    /// 纯逻辑子网能量结算输入（零 Unity 依赖，可直接脱离游戏运行单元测试）。
    /// </summary>
    public struct PowerBalanceInput
    {
        public float GenerationW;
        public float DemandW;
        public float MaxStorageChargeW;
        public float MaxStorageDischargeW;
        public bool HasAnyGenerator;
        public bool WasTripped;
        public bool SuppressTrip;
    }

    /// <summary>
    /// 纯逻辑子网能量结算结果。
    /// </summary>
    public struct PowerBalanceResult
    {
        public bool IsTripped;
        public bool NewlyTripped;
        public bool IsPowered;
        public bool IsHighLoad;
        public float ConsumedW;
        public float StorageChargeW;
        public float StorageDischargeW;
        public float GeneratorLoadRatio;
        /// <summary>纯发电负载率（仅对比发电功率，不计入电池放电功率；纯电池放电时为 1.0）。</summary>
        public float LoadRatio;
        /// <summary>含储能放电能力的总供电容量占用率（用于评估跳闸裕度）。</summary>
        public float SupplyCapacityRatio;
    }

    /// <summary>
    /// 工业电网纯数值能量平衡与跳闸求解器（零 Unity 依赖）。
    /// </summary>
    public static class PowerBalanceSolver
    {
        public const float EpsilonW = 0.01f;

        public static float HighLoadThreshold
        {
            get
            {
                PowerGridConfig cfg = GameConfigStore.GetPowerGridConfig();
                return cfg != null ? cfg.HighLoadThreshold : 0f;
            }
        }

        public static PowerBalanceResult Solve(PowerBalanceInput input)
        {
            PowerBalanceResult result = new PowerBalanceResult();

            float genW = input.GenerationW > 0f ? input.GenerationW : 0f;
            float demandW = input.DemandW > 0f ? input.DemandW : 0f;
            float maxChargeW = input.MaxStorageChargeW > 0f ? input.MaxStorageChargeW : 0f;
            float maxDischargeW = input.MaxStorageDischargeW > 0f ? input.MaxStorageDischargeW : 0f;
            float totalAvailableSupplyW = genW + maxDischargeW;

            bool tripped = input.WasTripped;
            bool newlyTripped = false;

            if (!tripped
                && (input.HasAnyGenerator || maxDischargeW > EpsilonW)
                && demandW > EpsilonW
                && demandW > totalAvailableSupplyW + EpsilonW)
            {
                if (input.SuppressTrip)
                {
                    result.IsTripped = false;
                    result.NewlyTripped = false;
                    result.IsPowered = false;
                    result.IsHighLoad = false;
                    result.ConsumedW = 0f;
                    result.StorageChargeW = 0f;
                    result.StorageDischargeW = 0f;
                    result.GeneratorLoadRatio = 0f;
                    result.SupplyCapacityRatio = totalAvailableSupplyW > EpsilonW ? (demandW / totalAvailableSupplyW) : 9.99f;
                    result.LoadRatio = genW > EpsilonW ? (demandW / genW) : result.SupplyCapacityRatio;
                    return result;
                }

                tripped = true;
                newlyTripped = true;
            }

            result.IsTripped = tripped;
            result.NewlyTripped = newlyTripped;

            if (tripped)
            {
                result.IsPowered = false;
                result.IsHighLoad = false;
                result.ConsumedW = 0f;
                result.StorageChargeW = 0f;
                result.StorageDischargeW = 0f;
                result.GeneratorLoadRatio = 0f;
                result.SupplyCapacityRatio = totalAvailableSupplyW > EpsilonW ? (demandW / totalAvailableSupplyW) : 9.99f;
                result.LoadRatio = genW > EpsilonW ? (demandW / genW) : result.SupplyCapacityRatio;
                return result;
            }

            if (totalAvailableSupplyW <= EpsilonW)
            {
                result.IsPowered = false;
                result.IsHighLoad = false;
                result.ConsumedW = 0f;
                result.StorageChargeW = 0f;
                result.StorageDischargeW = 0f;
                result.GeneratorLoadRatio = 0f;
                result.LoadRatio = 0f;
                result.SupplyCapacityRatio = 0f;
                return result;
            }

            result.IsPowered = true;
            result.ConsumedW = demandW;

            if (genW >= demandW)
            {
                float surplusW = genW - demandW;
                float actualChargeW = surplusW < maxChargeW ? surplusW : maxChargeW;
                result.StorageChargeW = actualChargeW;
                result.StorageDischargeW = 0f;
                result.GeneratorLoadRatio = genW > EpsilonW ? Clamp01((demandW + actualChargeW) / genW) : 0f;
                result.LoadRatio = result.GeneratorLoadRatio;
                result.SupplyCapacityRatio = totalAvailableSupplyW > EpsilonW ? Clamp01((demandW + actualChargeW) / totalAvailableSupplyW) : 0f;
            }
            else
            {
                float deficitW = demandW - genW;
                float actualDischargeW = deficitW < maxDischargeW ? deficitW : maxDischargeW;
                result.StorageChargeW = 0f;
                result.StorageDischargeW = actualDischargeW;
                result.GeneratorLoadRatio = genW > EpsilonW ? 1f : 0f;
                result.SupplyCapacityRatio = Clamp01(demandW / totalAvailableSupplyW);
                result.LoadRatio = genW > EpsilonW ? (demandW / genW) : (actualDischargeW > EpsilonW ? 1f : 0f);
            }

            float threshold = HighLoadThreshold;
            result.IsHighLoad = threshold > 0f && result.LoadRatio >= threshold;
            return result;
        }

        private static float Clamp01(float value)
        {
            if (value < 0f) return 0f;
            if (value > 1f) return 1f;
            return value;
        }
    }

    /// <summary>
    /// 电网木筏本地坐标邻接几何判定（零 Unity 依赖，供拓扑构建与单元测试共用）。
    /// </summary>
    public static class PowerTopologyMath
    {
        public static bool AreRaftNeighbors(float dx, float dy, float dz, bool isGeneratorLink)
        {
            float ax = Math.Abs(dx);
            float ay = Math.Abs(dy);
            float az = Math.Abs(dz);
            float horizDist = (float)Math.Sqrt(ax * ax + az * az);

            // 同层水平相邻（标准 1.5m 网格）
            if (ay < 0.55f)
            {
                if ((ax > 0.70f && ax < 1.95f && az < 0.55f)
                    || (az > 0.70f && az < 1.95f && ax < 0.55f))
                {
                    return true;
                }
            }

            // 垂直跨层（半层 1.21m / 全层 2.42m）
            if (horizDist < 0.65f && ay > 0.55f && ay < 2.75f)
            {
                return true;
            }

            // 墙地折角
            if (!isGeneratorLink && horizDist > 0.35f && horizDist < 1.15f && ay > 0.20f && ay < 1.50f)
            {
                return true;
            }

            return false;
        }
    }
}
