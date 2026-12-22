using System;

namespace IndustrialRaft.Machines
{
    /// <summary>
    /// 电磁弹射座椅纯逻辑内核（零 Unity 依赖，支持独立单元测试）：
    /// 负责弹射仰角（高度）、方位角（方向）、初速、倒计时参数步进与限幅、
    /// 基于 Raft 重力 (g = 20 m/s^2) 的弹道顶点高度与水平射程估算，
    /// 以及硬地面高速砸落时的真实动能追加伤害曲线（落水无伤，砸地生死有命）。
    /// </summary>
    public static class EjectionSeatLogic
    {
        public const float RaftGravityMps2 = 20.0f;

        public const float DefaultMinPitchDeg = 15.0f;
        public const float DefaultMaxPitchDeg = 80.0f;
        public const float DefaultPitchDeg = 45.0f;

        public const float DefaultMinSpeedMps = 15.0f;
        public const float DefaultMaxSpeedMps = 75.0f;
        public const float DefaultSpeedMps = 35.0f;

        public const int DefaultMinCountdownSec = 0;
        public const int DefaultMaxCountdownSec = 10;
        public const int DefaultCountdownSec = 3;

        public const float PitchStepNormalDeg = 5.0f;
        public const float PitchStepFastDeg = 15.0f;

        public const float YawStepNormalDeg = 15.0f;
        public const float YawStepFastDeg = 45.0f;

        public const float SpeedStepNormalMps = 5.0f;
        public const float SpeedStepFastMps = 15.0f;

        public const int CountdownStepNormalSec = 1;
        public const int CountdownStepFastSec = 3;

        public static float ClampPitch(float pitchDeg, float minPitchDeg, float maxPitchDeg)
        {
            if (float.IsNaN(pitchDeg) || float.IsInfinity(pitchDeg))
            {
                return DefaultPitchDeg;
            }
            if (pitchDeg < minPitchDeg) return minPitchDeg;
            if (pitchDeg > maxPitchDeg) return maxPitchDeg;
            return pitchDeg;
        }

        public static float StepPitch(float currentPitchDeg, int direction, bool fastStep, float minPitchDeg, float maxPitchDeg)
        {
            float step = fastStep ? PitchStepFastDeg : PitchStepNormalDeg;
            return ClampPitch(currentPitchDeg + direction * step, minPitchDeg, maxPitchDeg);
        }

        public static float NormalizeYaw(float yawDeg)
        {
            if (float.IsNaN(yawDeg) || float.IsInfinity(yawDeg))
            {
                return 0.0f;
            }
            float y = yawDeg % 360.0f;
            if (y < 0.0f)
            {
                y += 360.0f;
            }
            if (y >= 359.999f)
            {
                y = 0.0f;
            }
            return y;
        }

        public static float StepYaw(float currentYawDeg, int direction, bool fastStep)
        {
            float step = fastStep ? YawStepFastDeg : YawStepNormalDeg;
            return NormalizeYaw(currentYawDeg + direction * step);
        }

        public static float ClampSpeed(float speedMps, float minSpeedMps, float maxSpeedMps)
        {
            if (float.IsNaN(speedMps) || float.IsInfinity(speedMps))
            {
                return DefaultSpeedMps;
            }
            if (speedMps < minSpeedMps) return minSpeedMps;
            if (speedMps > maxSpeedMps) return maxSpeedMps;
            return speedMps;
        }

        public static float StepSpeed(float currentSpeedMps, int direction, bool fastStep, float minSpeedMps, float maxSpeedMps)
        {
            float step = fastStep ? SpeedStepFastMps : SpeedStepNormalMps;
            return ClampSpeed(currentSpeedMps + direction * step, minSpeedMps, maxSpeedMps);
        }

        public static int ClampCountdown(int seconds, int minSec, int maxSec)
        {
            if (seconds < minSec) return minSec;
            if (seconds > maxSec) return maxSec;
            return seconds;
        }

        public static int StepCountdown(int currentSec, int direction, bool fastStep, int minSec, int maxSec)
        {
            int step = fastStep ? CountdownStepFastSec : CountdownStepNormalSec;
            return ClampCountdown(currentSec + direction * step, minSec, maxSec);
        }

        /// <summary>
        /// 估算真空/微阻近似下的弹道最高点（相对起飞点高度，米）：H = (v * sin(theta))^2 / (2g)。
        /// </summary>
        public static float ComputeApexHeightMeters(float speedMps, float pitchDeg)
        {
            if (speedMps <= 0.0f) return 0.0f;
            double rad = pitchDeg * (Math.PI / 180.0);
            double vy = speedMps * Math.Sin(rad);
            if (vy <= 0.0) return 0.0f;
            return (float)((vy * vy) / (2.0 * RaftGravityMps2));
        }

        /// <summary>
        /// 估算近似水平射程（米）：R = v_x * (2 * v_y / g)。
        /// </summary>
        public static float ComputeHorizontalRangeMeters(float speedMps, float pitchDeg)
        {
            if (speedMps <= 0.0f) return 0.0f;
            double rad = pitchDeg * (Math.PI / 180.0);
            double vx = speedMps * Math.Cos(rad);
            double vy = speedMps * Math.Sin(rad);
            if (vy <= 0.0 || vx <= 0.0) return 0.0f;
            double flightTime = (2.0 * vy) / RaftGravityMps2;
            return (float)(vx * flightTime);
        }

        /// <summary>
        /// 估算滞空时间（秒）：T = 2 * v_y / g。
        /// </summary>
        public static float ComputeFlightTimeSeconds(float speedMps, float pitchDeg)
        {
            if (speedMps <= 0.0f) return 0.0f;
            double rad = pitchDeg * (Math.PI / 180.0);
            double vy = speedMps * Math.Sin(rad);
            if (vy <= 0.0) return 0.0f;
            return (float)((2.0 * vy) / RaftGravityMps2);
        }

        /// <summary>
        /// 计算玩家高速砸在硬地面（木筏/岛屿岩石）时的追加动能撞击伤害。
        /// 原版 Raft 的 HandleFalling 将坠落伤害封顶在 50 点；
        /// 当实际砸地合速度超过 24 m/s 时，按动能超额追加伤害（45 m/s 以上直接致死），落水时始终返回 0。
        /// </summary>
        public static float ComputeImpactExtraDamage(float impactSpeedMps, bool landedInWater)
        {
            if (landedInWater || float.IsNaN(impactSpeedMps) || impactSpeedMps < 24.0f)
            {
                return 0.0f;
            }
            float excess = impactSpeedMps - 24.0f;
            float extra = excess * 4.5f;
            if (extra > 120.0f) extra = 120.0f;
            return extra;
        }
    }
}
