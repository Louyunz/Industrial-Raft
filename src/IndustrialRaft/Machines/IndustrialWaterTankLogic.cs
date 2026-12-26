using IndustrialRaft.Systems.Config;
using IndustrialRaft.Systems.Fluids;

namespace IndustrialRaft.Machines
{
    public enum WaterTankInteractZoneMode
    {
        PourOnly = 0,
        TakeOnly = 1
    }

    public enum WaterTankInteractAction
    {
        None = 0,
        Pour = 1,
        Take = 2
    }

    /// <summary>
    /// 零 Unity 依赖的工业储水罐纯逻辑（29046）：
    /// 所有数值参数统一从 GameConfigStore（machines.json -> industrialWaterTank）读取，缺失时返回 0。
    /// 提供储水罐间液位均衡传输纯数学算法（防振荡死区 + 半差收敛）与分区交互动作判定。
    /// </summary>
    public static class IndustrialWaterTankLogic
    {
        public const float EqualizationDeadbandRatio = 0.02f;

        public static WaterTankInteractAction ResolveZoneAction(
            WaterTankInteractZoneMode zoneMode,
            bool holdingWaterAndCanPour,
            bool holdingFillableAndCanTake)
        {
            if (zoneMode == WaterTankInteractZoneMode.TakeOnly)
            {
                return holdingFillableAndCanTake ? WaterTankInteractAction.Take : WaterTankInteractAction.None;
            }
            if (zoneMode == WaterTankInteractZoneMode.PourOnly)
            {
                return holdingWaterAndCanPour ? WaterTankInteractAction.Pour : WaterTankInteractAction.None;
            }
            return WaterTankInteractAction.None;
        }

        public static float FreshWaterCapacity
        {
            get
            {
                IndustrialWaterTankConfig cfg = GameConfigStore.GetIndustrialWaterTankConfig();
                return cfg != null ? cfg.FreshWaterCapacity : 0f;
            }
        }

        public static float MaxPipeTransferRatePerSec
        {
            get
            {
                IndustrialWaterTankConfig cfg = GameConfigStore.GetIndustrialWaterTankConfig();
                return cfg != null ? cfg.MaxPipeTransferRatePerSec : 0f;
            }
        }

        /// <summary>
        /// 计算两个缓冲储罐（源罐 src -> 目标罐 dst）在单次管网步进中应均衡转移的淡水上限，
        /// 严格保证转移后 dst 液位占比不超过平衡液位，避免双罐串联/并联时来回振荡。
        /// </summary>
        public static float ComputeEqualizationTransfer(
            float srcAmount,
            float srcCapacity,
            float dstAmount,
            float dstCapacity,
            float maxStepTransfer)
        {
            if (srcCapacity <= 0.001f || dstCapacity <= 0.001f || maxStepTransfer <= 0.001f)
            {
                return 0f;
            }
            if (srcAmount <= 0.001f)
            {
                return 0f;
            }

            float srcRatio = srcAmount / srcCapacity;
            float dstRatio = dstAmount / dstCapacity;
            if (srcRatio <= dstRatio + EqualizationDeadbandRatio)
            {
                return 0f;
            }

            // 均衡目标水位比 = (srcAmount + dstAmount) / (srcCapacity + dstCapacity)
            float totalCap = srcCapacity + dstCapacity;
            float targetRatio = (srcAmount + dstAmount) / totalCap;
            float targetDstAmount = targetRatio * dstCapacity;
            float delta = targetDstAmount - dstAmount;
            if (delta <= 0.001f)
            {
                return 0f;
            }

            // 每次步进收敛 50% 差额并受 maxStepTransfer 与剩余容量限制
            float step = delta * 0.5f;
            if (step > maxStepTransfer)
            {
                step = maxStepTransfer;
            }
            float dstSpace = dstCapacity - dstAmount;
            if (step > dstSpace)
            {
                step = dstSpace;
            }
            if (step > srcAmount)
            {
                step = srcAmount;
            }
            return step > 0.001f ? step : 0f;
        }

        public static bool IsPipeAtNegZPort(float pipeLocalX, float pipeLocalY, float pipeLocalZ)
        {
            return WaterInletGeometry.IsPipeAtWaterTankNegZPort(pipeLocalX, pipeLocalY, pipeLocalZ);
        }

        public static bool IsPipeAtPosZPort(float pipeLocalX, float pipeLocalY, float pipeLocalZ)
        {
            return WaterInletGeometry.IsPipeAtWaterTankPosZPort(pipeLocalX, pipeLocalY, pipeLocalZ);
        }
    }
}
