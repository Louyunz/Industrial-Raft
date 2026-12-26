using System;
using IndustrialRaft.Systems.Config;

namespace IndustrialRaft.Machines.Biofuel
{
    /// <summary>
    /// 工业生物燃料工厂纯逻辑核心（零 Unity 依赖，支持单元测试）：
    /// 1. 严格双料发酵精馏（生物质 + 蜂蜜），双通用进料口共享同一准入与分槽逻辑；
    /// 2. 支持三档工况（节能/标准/超频）速率与功耗缩放；
    /// 3. 液态生物燃料罐既可供燃油管网抽取/推送，又可在满足管网保留量前提下自动灌装为罐装 BioFuel 输出至传送带。
    /// </summary>
    public sealed class BiofuelFactoryLogic
    {
        private float _biomassUnits;
        private float _honeyUnits;
        private float _fuelTankUnits;
        private float _cycleProgress;
        private int _outputCanCount;

        public float BiomassUnits { get { return _biomassUnits; } }
        public float HoneyUnits { get { return _honeyUnits; } }
        public float FuelTankUnits { get { return _fuelTankUnits; } }
        public float CycleProgress { get { return _cycleProgress; } }
        public int OutputCanCount { get { return _outputCanCount; } }

        public float GetBiomassRatio(BiofuelFactoryConfig cfg)
        {
            if (cfg == null || cfg.BiomassCapacity <= 0.01f)
            {
                return 0f;
            }
            return Clamp01(_biomassUnits / cfg.BiomassCapacity);
        }

        public float GetHoneyRatio(BiofuelFactoryConfig cfg)
        {
            if (cfg == null || cfg.HoneyCapacity <= 0.01f)
            {
                return 0f;
            }
            return Clamp01(_honeyUnits / cfg.HoneyCapacity);
        }

        public float GetFuelTankRatio(BiofuelFactoryConfig cfg)
        {
            if (cfg == null || cfg.FuelTankCapacity <= 0.01f)
            {
                return 0f;
            }
            return Clamp01(_fuelTankUnits / cfg.FuelTankCapacity);
        }

        public static bool IsHoneyItem(string itemUniqueName, BiofuelFactoryConfig cfg)
        {
            if (string.IsNullOrEmpty(itemUniqueName) || cfg == null || string.IsNullOrEmpty(cfg.HoneyItemName))
            {
                return false;
            }
            return string.Equals(itemUniqueName, cfg.HoneyItemName, StringComparison.OrdinalIgnoreCase);
        }

        public static float GetBiomassValue(string itemUniqueName, BiofuelFactoryConfig cfg)
        {
            if (string.IsNullOrEmpty(itemUniqueName) || cfg == null || cfg.BiomassValues == null)
            {
                return 0f;
            }
            float val;
            if (cfg.BiomassValues.TryGetValue(itemUniqueName, out val) && val > 0f)
            {
                return val;
            }
            return 0f;
        }

        public static bool IsItemInProcessingScope(string itemUniqueName, BiofuelFactoryConfig cfg)
        {
            return cfg != null
                && !string.IsNullOrEmpty(itemUniqueName)
                && (IsHoneyItem(itemUniqueName, cfg) || GetBiomassValue(itemUniqueName, cfg) > 0f);
        }

        public bool CanAcceptInput(string itemUniqueName, BiofuelFactoryConfig cfg)
        {
            if (cfg == null || string.IsNullOrEmpty(itemUniqueName))
            {
                return false;
            }
            if (IsHoneyItem(itemUniqueName, cfg))
            {
                return _honeyUnits < cfg.HoneyCapacity - 0.01f;
            }
            float bioVal = GetBiomassValue(itemUniqueName, cfg);
            if (bioVal > 0f)
            {
                return _biomassUnits < cfg.BiomassCapacity - 0.01f;
            }
            return false;
        }

        public bool TryInsertInput(string itemUniqueName, BiofuelFactoryConfig cfg)
        {
            if (!CanAcceptInput(itemUniqueName, cfg))
            {
                return false;
            }
            if (IsHoneyItem(itemUniqueName, cfg))
            {
                _honeyUnits = Math.Min(cfg.HoneyCapacity, _honeyUnits + 1f);
                return true;
            }
            float bioVal = GetBiomassValue(itemUniqueName, cfg);
            if (bioVal > 0f)
            {
                _biomassUnits = Math.Min(cfg.BiomassCapacity, _biomassUnits + bioVal);
                return true;
            }
            return false;
        }

        public bool HasMaterialsForCycle(BiofuelFactoryConfig cfg)
        {
            if (cfg == null || cfg.BiomassPerCycle <= 0.01f || cfg.HoneyPerCycle <= 0.01f)
            {
                return false;
            }
            return _biomassUnits >= cfg.BiomassPerCycle - 0.001f
                && _honeyUnits >= cfg.HoneyPerCycle - 0.001f;
        }

        public bool HasFuelOutputRoom(BiofuelFactoryConfig cfg)
        {
            if (cfg == null || cfg.FuelPerCycle <= 0.01f)
            {
                return false;
            }
            return (cfg.FuelTankCapacity - _fuelTankUnits) >= cfg.FuelPerCycle - 0.01f;
        }

        public bool IsControlEnabled(bool isPlaced, bool switchOn, bool breakerClosed, bool eStopEngaged, bool manualPaused)
        {
            return isPlaced && switchOn && breakerClosed && !eStopEngaged && !manualPaused;
        }

        public bool CanRunRefining(
            bool isPlaced,
            bool switchOn,
            bool breakerClosed,
            bool eStopEngaged,
            bool manualPaused,
            BiofuelFactoryConfig cfg)
        {
            if (!IsControlEnabled(isPlaced, switchOn, breakerClosed, eStopEngaged, manualPaused))
            {
                return false;
            }
            return HasMaterialsForCycle(cfg) && HasFuelOutputRoom(cfg);
        }

        public float ComputeDemandPowerW(
            bool isPlaced,
            bool switchOn,
            bool breakerClosed,
            bool eStopEngaged,
            bool manualPaused,
            float modePowerMultiplier,
            BiofuelFactoryConfig cfg)
        {
            if (cfg == null || !IsControlEnabled(isPlaced, switchOn, breakerClosed, eStopEngaged, manualPaused))
            {
                return 0f;
            }
            if (HasMaterialsForCycle(cfg) && HasFuelOutputRoom(cfg))
            {
                float mult = modePowerMultiplier > 0.01f ? modePowerMultiplier : 1f;
                return cfg.ActivePowerW * mult;
            }
            return cfg.StandbyPowerW;
        }

        public bool StepHost(
            float dt,
            bool isPlaced,
            bool switchOn,
            bool breakerClosed,
            bool eStopEngaged,
            bool manualPaused,
            bool isPowered,
            bool isGridTripped,
            float modeSpeedMultiplier,
            bool isPipeConnected,
            BiofuelFactoryConfig cfg,
            out bool completedCycle,
            out bool bottledCan)
        {
            completedCycle = false;
            bottledCan = false;

            if (cfg == null || dt <= 0f || !isPlaced)
            {
                return false;
            }

            // 先尝试将富余液态燃料灌装到成品缓冲槽，以腾出液态油罐空间
            if (TryAutoBottleHost(isPipeConnected, cfg))
            {
                bottledCan = true;
            }

            bool canRun = isPowered && !isGridTripped
                && CanRunRefining(isPlaced, switchOn, breakerClosed, eStopEngaged, manualPaused, cfg);

            if (!canRun)
            {
                if (!HasMaterialsForCycle(cfg))
                {
                    _cycleProgress = 0f;
                }
                return false;
            }

            float duration = cfg.CycleDurationSeconds > 0.1f ? cfg.CycleDurationSeconds : 12f;
            float speed = modeSpeedMultiplier > 0.01f ? modeSpeedMultiplier : 1f;
            _cycleProgress += (dt * speed) / duration;

            if (_cycleProgress >= 1f)
            {
                _cycleProgress = 0f;
                _biomassUnits = Math.Max(0f, _biomassUnits - cfg.BiomassPerCycle);
                _honeyUnits = Math.Max(0f, _honeyUnits - cfg.HoneyPerCycle);
                _fuelTankUnits = Math.Min(cfg.FuelTankCapacity, _fuelTankUnits + cfg.FuelPerCycle);
                completedCycle = true;

                if (TryAutoBottleHost(isPipeConnected, cfg))
                {
                    bottledCan = true;
                }
            }

            return true;
        }

        public bool TryAutoBottleHost(bool isPipeConnected, BiofuelFactoryConfig cfg)
        {
            if (cfg == null || cfg.FuelPerBiofuelItem <= 0.01f || cfg.MaxOutputBuffer <= 0)
            {
                return false;
            }

            float reserve = isPipeConnected ? Math.Max(0f, cfg.PipeReserveFuelUnits) : 0f;
            bool bottledAny = false;
            while (_outputCanCount < cfg.MaxOutputBuffer && _fuelTankUnits >= reserve + cfg.FuelPerBiofuelItem - 0.001f)
            {
                _fuelTankUnits = Math.Max(0f, _fuelTankUnits - cfg.FuelPerBiofuelItem);
                _outputCanCount++;
                bottledAny = true;
            }
            return bottledAny;
        }

        public float TryDrawLiquidFuelHost(float maxNeeded)
        {
            if (maxNeeded <= 0.01f || _fuelTankUnits <= 0.01f)
            {
                return 0f;
            }
            float take = Math.Min(_fuelTankUnits, maxNeeded);
            _fuelTankUnits = Math.Max(0f, _fuelTankUnits - take);
            return take;
        }

        public bool TryTakeOutputCanHost()
        {
            if (_outputCanCount <= 0)
            {
                return false;
            }
            _outputCanCount--;
            return true;
        }

        public void SetState(
            float biomassUnits,
            float honeyUnits,
            float fuelTankUnits,
            float cycleProgress,
            int outputCanCount,
            BiofuelFactoryConfig cfg)
        {
            float maxBio = cfg != null && cfg.BiomassCapacity > 0f ? cfg.BiomassCapacity : 400f;
            float maxHoney = cfg != null && cfg.HoneyCapacity > 0f ? cfg.HoneyCapacity : 20f;
            float maxFuel = cfg != null && cfg.FuelTankCapacity > 0f ? cfg.FuelTankCapacity : 600f;
            int maxOut = cfg != null && cfg.MaxOutputBuffer > 0 ? cfg.MaxOutputBuffer : 12;

            _biomassUnits = Clamp(biomassUnits, 0f, maxBio);
            _honeyUnits = Clamp(honeyUnits, 0f, maxHoney);
            _fuelTankUnits = Clamp(fuelTankUnits, 0f, maxFuel);
            _cycleProgress = Clamp01(cycleProgress);
            _outputCanCount = Math.Max(0, Math.Min(maxOut, outputCanCount));
        }

        private static float Clamp01(float v)
        {
            if (v < 0f) return 0f;
            if (v > 1f) return 1f;
            return v;
        }

        private static float Clamp(float v, float min, float max)
        {
            if (v < min) return min;
            if (v > max) return max;
            return v;
        }
    }
}
