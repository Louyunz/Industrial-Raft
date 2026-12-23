using IndustrialRaft.Systems.Config;

namespace IndustrialRaft.Machines
{
    /// <summary>
    /// 电磁炉零 Unity 依赖纯逻辑层：
    /// 负责功率需求计算、通电无限燃料就绪判定与安装/拆卸状态机校验（纳入单元测试）。
    /// </summary>
    public static class InductionCookerLogic
    {
        public static float ActivePowerW
        {
            get
            {
                InductionCookerConfig cfg = GameConfigStore.GetInductionCookerConfig();
                return cfg != null ? cfg.ActivePowerW : 0f;
            }
        }

        public static float StandbyPowerW
        {
            get
            {
                InductionCookerConfig cfg = GameConfigStore.GetInductionCookerConfig();
                return cfg != null ? cfg.StandbyPowerW : 0f;
            }
        }

        /// <summary>
        /// 是否处于有效供电加热就绪态（已安装 + 电网供电 + 未跳闸）。
        /// 满足此条件时，烹饪锅燃料槽视为无限燃料。
        /// </summary>
        public static bool IsInfiniteFuelActive(bool isInstalled, bool isPowered, bool isGridTripped)
        {
            return isInstalled && isPowered && !isGridTripped;
        }

        /// <summary>
        /// 是否正在积极加热（已安装 + 供电正常 + 锅内有正在烹饪的配方）。
        /// </summary>
        public static bool IsActivelyHeating(bool isInstalled, bool isPowered, bool isGridTripped, bool isPotCooking)
        {
            return isInstalled && isPowered && !isGridTripped && isPotCooking;
        }

        /// <summary>
        /// 计算电磁炉向工业电网申报的实时功率需求：
        /// 未安装 = 0W；已安装且正在烹饪 = activePowerW；已安装待机 = standbyPowerW。
        /// </summary>
        public static float ComputeDemandPowerW(bool isInstalled, bool isPotCooking, float activePowerW, float standbyPowerW)
        {
            if (!isInstalled)
            {
                return 0f;
            }
            if (isPotCooking)
            {
                return activePowerW > 0f ? activePowerW : 0f;
            }
            return standbyPowerW > 0f ? standbyPowerW : 0f;
        }

        /// <summary>
        /// 计算写入原版 RGD_Fuel 存档/联机同步时的真实燃料数量：
        /// 已安装电磁炉时原版燃料槽由电磁炉占据，强制返回 0，避免把电磁炉提供的虚拟燃料 1 写入原版存档并在读档后变成幽灵木板。
        /// </summary>
        public static int ComputePersistedFuelCount(bool isInstalled, int realFuelCount)
        {
            if (isInstalled)
            {
                return 0;
            }
            return realFuelCount > 0 ? realFuelCount : 0;
        }
    }
}
