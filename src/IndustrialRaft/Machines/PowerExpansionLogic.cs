using System;
using IndustrialRaft.Systems.Config;

namespace IndustrialRaft.Machines
{
    /// <summary>
    /// 发电与能源扩展包纯逻辑核心（零 Unity 依赖，供运行时节点与纯逻辑单元测试共用）：
    /// 1. WindTurbineLogic：工业风力发电机（基础发电 + 高度增益 + 航速增益 + 海风正弦微幅波动 + 叶片转速曲线）；
    /// 2. SolarPanelLogic：工业太阳能光伏板（基于原版昼夜时钟的平滑光照曲线，夜间严格 0W）；
    /// 3. BiofuelTurbineLogic：高功率生物燃料涡轮发电机（多挡位大功率输出、负载自适应耗油、液态燃料储罐与流体管道接口几何）。
    /// </summary>
    public static class WindTurbineLogic
    {
        public static float ComputeOutputW(
            bool isPlaced,
            bool isEnabled,
            bool isTripped,
            float heightAboveDeckMeters,
            float raftSpeedMps,
            float timeSeconds,
            WindTurbineConfig cfg)
        {
            if (!isPlaced || !isEnabled || isTripped || cfg == null || cfg.BaseOutputW <= 0f)
            {
                return 0f;
            }

            float heightFrac = 0f;
            if (cfg.HeightBonusMaxMeters > 0.01f && heightAboveDeckMeters > 0f)
            {
                heightFrac = heightAboveDeckMeters / cfg.HeightBonusMaxMeters;
                if (heightFrac > 1f) heightFrac = 1f;
            }
            float heightBonus = heightFrac * Math.Max(0f, cfg.HeightBonusMaxW);

            float clampedSpeed = raftSpeedMps > 0f ? raftSpeedMps : 0f;
            float speedBonus = clampedSpeed * Math.Max(0f, cfg.SpeedBonusPerMps);
            if (speedBonus > cfg.MaxSpeedBonusW)
            {
                speedBonus = Math.Max(0f, cfg.MaxSpeedBonusW);
            }

            float gust = 0f;
            if (cfg.GustPeriodSeconds > 0.1f && cfg.GustAmplitudeW > 0f)
            {
                double phase = (2.0 * Math.PI * (double)timeSeconds) / (double)cfg.GustPeriodSeconds;
                gust = (float)Math.Sin(phase) * cfg.GustAmplitudeW;
            }

            float raw = cfg.BaseOutputW + heightBonus + speedBonus + gust;
            float minW = cfg.MinOutputW > 0f ? cfg.MinOutputW : 0f;
            float maxW = cfg.MaxOutputW > minW ? cfg.MaxOutputW : Math.Max(minW, cfg.BaseOutputW);
            if (raw < minW) return minW;
            if (raw > maxW) return maxW;
            return raw;
        }

        public static float ComputeBladeDegPerSec(float currentOutputW, WindTurbineConfig cfg)
        {
            if (currentOutputW <= 0.01f || cfg == null || cfg.MaxOutputW <= 0.01f)
            {
                return 0f;
            }

            float ratio = currentOutputW / cfg.MaxOutputW;
            if (ratio < 0f) ratio = 0f;
            if (ratio > 1.25f) ratio = 1.25f;
            return 65f + 220f * ratio;
        }
    }

    public static class SolarPanelLogic
    {
        public static float NormalizeHour(float hourOfDay)
        {
            float h = hourOfDay % 24f;
            if (h < 0f) h += 24f;
            return h;
        }

        /// <summary>
        /// 计算原版昼夜曲线下的归一化光伏光照系数 [0, 1]：
        /// - 日出前与日落后严格返回 0；
        /// - 日间采用平滑 sin(pi * u)^1.25 钟形曲线，正午达到 1.0。
        /// </summary>
        public static float ComputeDaylightFactor(float hourOfDay, float sunriseHour, float sunsetHour)
        {
            if (sunsetHour <= sunriseHour + 0.01f)
            {
                return 0f;
            }

            float h = NormalizeHour(hourOfDay);
            if (h <= sunriseHour || h >= sunsetHour)
            {
                return 0f;
            }

            double u = (double)(h - sunriseHour) / (double)(sunsetHour - sunriseHour);
            double s = Math.Sin(Math.PI * u);
            if (s <= 0.0)
            {
                return 0f;
            }
            return (float)Math.Pow(s, 1.25);
        }

        public static float ComputeOutputW(
            bool isPlaced,
            bool isEnabled,
            bool isTripped,
            float hourOfDay,
            SolarPanelConfig cfg)
        {
            if (!isPlaced || !isEnabled || isTripped || cfg == null || cfg.PeakOutputW <= 0f)
            {
                return 0f;
            }

            float factor = ComputeDaylightFactor(hourOfDay, cfg.SunriseHour, cfg.SunsetHour);
            if (factor <= 0.0001f)
            {
                return 0f;
            }
            return cfg.PeakOutputW * factor;
        }
    }

    public sealed class BiofuelTurbineLogic
    {
        private float _fuelUnits;
        private int _speedGear = 1;

        public float FuelUnits { get { return _fuelUnits; } }
        public int SpeedGear { get { return _speedGear; } }
        public bool HasFuel { get { return _fuelUnits > 0.01f; } }

        public float GetFuelRatio(BiofuelTurbineConfig cfg)
        {
            if (cfg == null || cfg.MaxFuelUnits <= 0.01f)
            {
                return 0f;
            }
            float r = _fuelUnits / cfg.MaxFuelUnits;
            if (r < 0f) return 0f;
            if (r > 1f) return 1f;
            return r;
        }

        public float GetGearMultiplier(BiofuelTurbineConfig cfg)
        {
            if (cfg == null || cfg.GearMultipliers == null || cfg.GearMultipliers.Length == 0)
            {
                return 0f;
            }
            if (_speedGear < 0 || _speedGear >= cfg.GearMultipliers.Length)
            {
                return 0f;
            }
            return cfg.GearMultipliers[_speedGear];
        }

        public bool IsRunning(bool isPlaced, BiofuelTurbineConfig cfg)
        {
            return isPlaced && HasFuel && GetGearMultiplier(cfg) > 0.001f;
        }

        public float ComputeRatedOutputW(bool isPlaced, BiofuelTurbineConfig cfg)
        {
            if (!IsRunning(isPlaced, cfg) || cfg == null)
            {
                return 0f;
            }
            return Math.Max(0f, cfg.BaseOutputW) * GetGearMultiplier(cfg);
        }

        public float ComputeBurnRateUnitsPerSec(
            bool isPlaced,
            bool isConnectedToGrid,
            float gridLoadRatio,
            bool isTripped,
            BiofuelTurbineConfig cfg)
        {
            if (!IsRunning(isPlaced, cfg) || isTripped || cfg == null || cfg.BaseFuelBurnPerSec <= 0f)
            {
                return 0f;
            }

            float gearMult = GetGearMultiplier(cfg);
            float clampedLoad = gridLoadRatio < 0f ? 0f : (gridLoadRatio > 1f ? 1f : gridLoadRatio);
            float idleFrac = cfg.IdleBurnFraction;
            if (idleFrac < 0f) idleFrac = 0f;
            if (idleFrac > 1f) idleFrac = 1f;

            float burnFactor = isConnectedToGrid
                ? (idleFrac + (1f - idleFrac) * clampedLoad)
                : Math.Max(idleFrac, 0.25f);
            return cfg.BaseFuelBurnPerSec * gearMult * burnFactor;
        }

        public bool StepFuelBurn(
            float dt,
            bool isPlaced,
            bool isConnectedToGrid,
            float gridLoadRatio,
            bool isTripped,
            BiofuelTurbineConfig cfg)
        {
            if (dt <= 0f)
            {
                return false;
            }

            float rate = ComputeBurnRateUnitsPerSec(isPlaced, isConnectedToGrid, gridLoadRatio, isTripped, cfg);
            if (rate <= 0f)
            {
                return false;
            }

            bool hadFuel = HasFuel;
            _fuelUnits -= rate * dt;
            if (_fuelUnits <= 0f)
            {
                _fuelUnits = 0f;
                return hadFuel;
            }
            return false;
        }

        public float TryAddFuel(float amount, BiofuelTurbineConfig cfg)
        {
            if (amount <= 0f || cfg == null || cfg.MaxFuelUnits <= 0f)
            {
                return 0f;
            }

            float space = cfg.MaxFuelUnits - _fuelUnits;
            if (space <= 0.01f)
            {
                return 0f;
            }

            float added = amount < space ? amount : space;
            _fuelUnits += added;
            if (_speedGear == 0)
            {
                _speedGear = 1;
            }
            return added;
        }

        public int CycleGear(BiofuelTurbineConfig cfg)
        {
            if (cfg == null || cfg.GearMultipliers == null || cfg.GearMultipliers.Length == 0)
            {
                _speedGear = 0;
                return _speedGear;
            }
            _speedGear = (_speedGear + 1) % cfg.GearMultipliers.Length;
            return _speedGear;
        }

        public void RestoreState(float fuelUnits, int speedGear, BiofuelTurbineConfig cfg)
        {
            float maxFuel = (cfg != null && cfg.MaxFuelUnits > 0f) ? cfg.MaxFuelUnits : 600f;
            if (fuelUnits < 0f) fuelUnits = 0f;
            if (fuelUnits > maxFuel) fuelUnits = maxFuel;
            _fuelUnits = fuelUnits;

            int maxGear = (cfg != null && cfg.GearMultipliers != null && cfg.GearMultipliers.Length > 0)
                ? (cfg.GearMultipliers.Length - 1)
                : 3;
            if (speedGear < 0) speedGear = 0;
            if (speedGear > maxGear) speedGear = maxGear;
            _speedGear = speedGear;
        }

        /// <summary>
        /// 校验外部燃料管网是否对准生物燃料涡轮机后方（-Z）预留法兰口 (0, 0.14, -0.75)。
        /// </summary>
        public static bool IsPipeAtBiofuelInlet(float localX, float localY, float localZ)
        {
            return Math.Abs(localX) <= 0.45f
                && Math.Abs(localY - 0.14f) <= 0.35f
                && localZ <= -0.45f
                && localZ >= -1.25f;
        }
    }
}
