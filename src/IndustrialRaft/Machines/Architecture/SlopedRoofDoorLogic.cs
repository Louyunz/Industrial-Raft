using System;

namespace IndustrialRaft.Machines.Architecture
{
    /// <summary>
    /// 斜甲板双开门纯数学运动学与状态编解码（零 Unity 依赖，可独立单测）。
    /// 几何参数与原版木质屋顶 Block_Roof_Wood_Straight 实测数据严格对齐：
    /// 宽 1.50m ([-0.75, +0.75])，单块水平 1.50m × 垂直 1.21m (坡度 atan(1.21/1.50) = 38.8895°)。
    /// </summary>
    public static class SlopedRoofDoorLogic
    {
        public const float BlockWidth = 1.50f;
        public const float SingleRunZ = 1.50f;
        public const float SingleRiseY = 1.21f;
        public const float TallRunZ = 3.00f;
        public const float TallRiseY = 2.42f;

        // sqrt(1.50^2 + 1.21^2) = 1.92720004...
        public const float SingleRampLength = 1.92720004f;
        public const float TallRampLength = 3.85440008f;

        // sin(theta) = 1.21 / 1.92720004, cos(theta) = 1.50 / 1.92720004
        public const float SlopeSin = 0.62785386f;
        public const float SlopeCos = 0.77833128f;

        public const float RailWidth = 0.09f;
        public const float HingeX = 0.66f;
        public const float LeafWidth = 0.656f;
        public const float HingeNormalOffset = 0.045f;

        public const float OpenAngleDeg = 95.0f;
        public const float AnimDurationSec = 0.28f;

        public static void SlopedToLocal(float x, float u, float n, out float ux, out float uy, out float uz)
        {
            ux = x;
            uy = u * SlopeSin + n * SlopeCos;
            uz = u * SlopeCos - n * SlopeSin;
        }

        public static float Clamp01(float value)
        {
            if (value < 0f) return 0f;
            if (value > 1f) return 1f;
            return value;
        }

        public static float StepProgress(float currentProgress, bool targetOpen, float deltaTime)
        {
            float current = Clamp01(currentProgress);
            if (deltaTime <= 0f || AnimDurationSec <= 0f)
            {
                return current;
            }

            float target = targetOpen ? 1f : 0f;
            float step = deltaTime / AnimDurationSec;
            if (current < target)
            {
                float next = current + step;
                return next > target ? target : next;
            }
            if (current > target)
            {
                float next = current - step;
                return next < target ? target : next;
            }
            return target;
        }

        public static float EvaluateSmoothAngleDeg(float progress01)
        {
            float t = Clamp01(progress01);
            float eased = t * t * (3f - 2f * t);
            return eased * OpenAngleDeg;
        }

        /// <summary>
        /// 计算门扇自由端（靠近中缝一侧，距铰链 LeafWidth 处）在绕斜坡轴旋转 angleDeg 后的 Unity 局部坐标。
        /// 门扇朝向甲板法线 +n 侧开启，保证全行程不与地基、水面或相邻屋顶穿模。
        /// </summary>
        public static void EvaluateLeafFreeEdgePosition(
            bool isLeftLeaf,
            float u,
            float angleDeg,
            out float ux,
            out float uy,
            out float uz)
        {
            double rad = angleDeg * Math.PI / 180.0;
            float c = (float)Math.Cos(rad);
            float s = (float)Math.Sin(rad);

            float hingeSideX = isLeftLeaf ? -HingeX : HingeX;
            float dx = isLeftLeaf ? (LeafWidth * c) : (-LeafWidth * c);
            float dn = LeafWidth * s;

            SlopedToLocal(hingeSideX + dx, u, HingeNormalOffset + dn, out ux, out uy, out uz);
        }

        public static string EncodeOpenState(bool isOpen)
        {
            return isOpen ? "1" : "0";
        }

        public static bool DecodeOpenState(string raw, bool fallback)
        {
            if (string.IsNullOrEmpty(raw))
            {
                return fallback;
            }
            string trimmed = raw.Trim();
            if (trimmed == "1" || string.Equals(trimmed, "true", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
            if (trimmed == "0" || string.Equals(trimmed, "false", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
            return fallback;
        }
    }
}
