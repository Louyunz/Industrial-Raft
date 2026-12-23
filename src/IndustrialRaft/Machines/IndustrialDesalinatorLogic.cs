using IndustrialRaft.Systems.Config;
using IndustrialRaft.Systems.Fluids;

namespace IndustrialRaft.Machines
{
    /// <summary>
    /// 零 Unity 依赖的工业反渗透净水机纯逻辑（29045）：
    /// 所有数值参数统一从 GameConfigStore（machines.json -> industrialDesalinator）读取，缺失时返回 0。
    /// </summary>
    public static class IndustrialDesalinatorLogic
    {
        public static float ActivePowerW
        {
            get
            {
                IndustrialDesalinatorConfig cfg = GameConfigStore.GetIndustrialDesalinatorConfig();
                return cfg != null ? cfg.ActivePowerW : 0f;
            }
        }

        public static float StandbyPowerW
        {
            get
            {
                IndustrialDesalinatorConfig cfg = GameConfigStore.GetIndustrialDesalinatorConfig();
                return cfg != null ? cfg.StandbyPowerW : 0f;
            }
        }

        public static float FreshWaterCapacity
        {
            get
            {
                IndustrialDesalinatorConfig cfg = GameConfigStore.GetIndustrialDesalinatorConfig();
                return cfg != null ? cfg.FreshWaterCapacity : 0f;
            }
        }

        public static float SeawaterBufferCapacity
        {
            get
            {
                IndustrialDesalinatorConfig cfg = GameConfigStore.GetIndustrialDesalinatorConfig();
                return cfg != null ? cfg.SeawaterBufferCapacity : 0f;
            }
        }

        public static float ProductionRatePerSec
        {
            get
            {
                IndustrialDesalinatorConfig cfg = GameConfigStore.GetIndustrialDesalinatorConfig();
                return cfg != null ? cfg.ProductionRatePerSec : 0f;
            }
        }

        public static float SeawaterMaxDeckY
        {
            get
            {
                IndustrialDesalinatorConfig cfg = GameConfigStore.GetIndustrialDesalinatorConfig();
                return cfg != null ? cfg.SeawaterMaxDeckY : 0f;
            }
        }

        /// <summary>
        /// 计算当前电网需求功率：关闭 0W；产水中 activePowerW；待机（满罐或无海水）standbyPowerW。
        /// </summary>
        public static float ComputeDemandPowerW(bool switchOn, bool isProducing, float activeW, float standbyW)
        {
            if (!switchOn)
            {
                return 0f;
            }
            return isProducing ? activeW : standbyW;
        }

        /// <summary>
        /// 判定净水机当前是否具备产水条件（开关开启、有电未跳闸、淡水缓冲罐未满，且直连海面或手动海水缓存非空）。
        /// </summary>
        public static bool CanProduce(
            FluidTankLogic freshTank,
            FluidTankLogic seawaterBuffer,
            bool switchOn,
            bool isPowered,
            bool isGridTripped,
            bool hasOceanAccess)
        {
            if (!switchOn || !isPowered || isGridTripped)
            {
                return false;
            }
            if (freshTank == null || !freshTank.IsEnabled || freshTank.IsFull)
            {
                return false;
            }
            if (hasOceanAccess)
            {
                return true;
            }
            return seawaterBuffer != null && seawaterBuffer.IsEnabled && seawaterBuffer.CurrentAmount > 0.001f;
        }

        /// <summary>
        /// 按时间步长 dt 推进反渗透海水淡化：
        /// - 若具有海平面边缘/水口直连（hasOceanAccess），不消耗手动海水缓存，按 productionRatePerSec * dt 持续产淡水；
        /// - 否则按 1:1 消耗手动倒入的 seawaterBuffer 转化为淡水。
        /// 返回本步实际产出的淡水单位数。
        /// </summary>
        public static float StepProduction(
            FluidTankLogic freshTank,
            FluidTankLogic seawaterBuffer,
            bool switchOn,
            bool isPowered,
            bool isGridTripped,
            bool hasOceanAccess,
            float productionRatePerSec,
            float dt,
            out bool isActivelyProducing)
        {
            isActivelyProducing = false;
            if (dt <= 0f || productionRatePerSec <= 0.0001f)
            {
                return 0f;
            }
            if (!CanProduce(freshTank, seawaterBuffer, switchOn, isPowered, isGridTripped, hasOceanAccess))
            {
                return 0f;
            }

            float want = productionRatePerSec * dt;
            float space = freshTank.RemainingSpace;
            if (space <= 0.0001f)
            {
                return 0f;
            }

            float toProduce = want < space ? want : space;
            if (!hasOceanAccess)
            {
                float availSea = seawaterBuffer != null ? seawaterBuffer.CurrentAmount : 0f;
                if (availSea <= 0.0001f)
                {
                    return 0f;
                }
                if (toProduce > availSea)
                {
                    toProduce = availSea;
                }
                if (!seawaterBuffer.TryConsume(toProduce))
                {
                    return 0f;
                }
            }

            float added = freshTank.TryAdd(FluidKind.FreshWater, toProduce);
            isActivelyProducing = added > 0.0001f;
            return added;
        }

        public static bool IsPipeAtDesalinatorOutlet(float pipeLocalX, float pipeLocalY, float pipeLocalZ)
        {
            return WaterInletGeometry.IsPipeAtDesalinatorOutlet(pipeLocalX, pipeLocalY, pipeLocalZ);
        }
    }
}
