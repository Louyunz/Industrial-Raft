using System;

namespace IndustrialRaft.Machines
{
    /// <summary>
    /// 舰载阳离子炮对船体（主船 Ship 0 与 MultiRaft 客机船体 ShipId > 0）毁伤求解器（纯 C# 5，零 UnityEngine 依赖）：
    /// 1. 精确射线-OBB（Ray-OBB）相交检测，确定光束命中船体的首个方块与真实落点；
    /// 2. 点到 OBB 最短表面距离计算与爆轰溅射距离衰减；
    /// 3. 金属加固地基减伤倍率、零上限方块阈值处理、以及主船最后一块地基保护规则（客机船体允许完全击毁）。
    /// </summary>
    public static class CationCannonHullDamageLogic
    {
        public const float DefaultHullDirectDamage = 220f;
        public const float DefaultHullSplashDamage = 160f;
        public const float DefaultHullSplashRadiusMeters = 5.5f;
        public const float DefaultReinforcedHullDamageMultiplier = 0.40f;
        public const float DefaultSplashMinRatio = 0.25f;
        public const float DefaultSplashFalloffExponent = 1.3f;
        public const int DefaultFallbackBlockMaxHealth = 100;

        private const float RayParallelEps = 1e-6f;

        /// <summary>
        /// 精确 Slab 算法计算射线与 3D OBB 在 [minT, maxT] 内的相交距离。
        /// </summary>
        public static bool TryIntersectRayObb(
            CationCannonTraverseLogic.Vec3 origin,
            CationCannonTraverseLogic.Vec3 dirNormalized,
            float minT,
            float maxT,
            CationCannonTraverseLogic.Obb obb,
            out float hitT)
        {
            hitT = 0f;
            if (maxT < minT)
            {
                return false;
            }

            CationCannonTraverseLogic.Vec3 p = obb.Center - origin;
            float tNear = minT;
            float tFar = maxT;

            if (!IntersectRaySlab(
                CationCannonTraverseLogic.Vec3.Dot(obb.AxisX, p),
                CationCannonTraverseLogic.Vec3.Dot(obb.AxisX, dirNormalized),
                obb.HalfX,
                ref tNear,
                ref tFar))
            {
                return false;
            }

            if (!IntersectRaySlab(
                CationCannonTraverseLogic.Vec3.Dot(obb.AxisY, p),
                CationCannonTraverseLogic.Vec3.Dot(obb.AxisY, dirNormalized),
                obb.HalfY,
                ref tNear,
                ref tFar))
            {
                return false;
            }

            if (!IntersectRaySlab(
                CationCannonTraverseLogic.Vec3.Dot(obb.AxisZ, p),
                CationCannonTraverseLogic.Vec3.Dot(obb.AxisZ, dirNormalized),
                obb.HalfZ,
                ref tNear,
                ref tFar))
            {
                return false;
            }

            if (tNear > tFar || tFar < minT || tNear > maxT)
            {
                return false;
            }

            float candidate = tNear >= minT ? tNear : tFar;
            if (candidate < minT || candidate > maxT)
            {
                return false;
            }

            hitT = candidate;
            return true;
        }

        private static bool IntersectRaySlab(float projCenter, float projDir, float halfExtent, ref float tNear, ref float tFar)
        {
            if (Math.Abs(projDir) < RayParallelEps)
            {
                return Math.Abs(projCenter) <= halfExtent;
            }

            float invDir = 1f / projDir;
            float t1 = (projCenter - halfExtent) * invDir;
            float t2 = (projCenter + halfExtent) * invDir;
            if (t1 > t2)
            {
                float tmp = t1;
                t1 = t2;
                t2 = tmp;
            }

            if (t1 > tNear) tNear = t1;
            if (t2 < tFar) tFar = t2;
            return tNear <= tFar;
        }

        /// <summary>
        /// 计算空间点到 3D OBB 表面的最短欧氏距离（米）；点位于 OBB 内部时返回 0。
        /// </summary>
        public static float ComputePointToObbDistance(
            CationCannonTraverseLogic.Vec3 point,
            CationCannonTraverseLogic.Obb obb)
        {
            CationCannonTraverseLogic.Vec3 d = point - obb.Center;

            float qx = CationCannonTraverseLogic.Vec3.Dot(d, obb.AxisX);
            float qy = CationCannonTraverseLogic.Vec3.Dot(d, obb.AxisY);
            float qz = CationCannonTraverseLogic.Vec3.Dot(d, obb.AxisZ);

            float ex = ClampExcess(qx, obb.HalfX);
            float ey = ClampExcess(qy, obb.HalfY);
            float ez = ClampExcess(qz, obb.HalfZ);

            return (float)Math.Sqrt(ex * ex + ey * ey + ez * ez);
        }

        private static float ClampExcess(float coord, float halfExtent)
        {
            if (coord > halfExtent) return coord - halfExtent;
            if (coord < -halfExtent) return coord + halfExtent;
            return 0f;
        }

        /// <summary>
        /// 计算单块船体方块应承受的原始整数伤害（含直接命中、爆轰半径距离衰减与金属加固减伤）。
        /// </summary>
        public static int ComputeHullBlockDamage(
            float distanceMeters,
            float splashRadiusMeters,
            bool isDirectHit,
            float hullDirectDamage,
            float hullSplashDamage,
            bool isReinforced,
            float reinforcedMultiplier)
        {
            if (!isDirectHit && (splashRadiusMeters <= 0.001f || distanceMeters > splashRadiusMeters))
            {
                return 0;
            }

            float splash = 0f;
            if (splashRadiusMeters > 0.001f && distanceMeters <= splashRadiusMeters)
            {
                float d = distanceMeters > 0f ? distanceMeters : 0f;
                float u = d / splashRadiusMeters;
                if (u > 1f) u = 1f;
                float falloff = 1f - (1f - DefaultSplashMinRatio) * (float)Math.Pow(u, DefaultSplashFalloffExponent);
                splash = Math.Max(0f, hullSplashDamage) * falloff;
            }

            float raw = isDirectHit ? Math.Max(Math.Max(0f, hullDirectDamage), splash) : splash;
            if (isReinforced)
            {
                float mul = reinforcedMultiplier;
                if (mul < 0f) mul = 0f;
                if (mul > 1f) mul = 1f;
                raw *= mul;
            }

            int rounded = (int)Math.Round(raw);
            return rounded > 0 ? rounded : 0;
        }

        /// <summary>
        /// 根据方块当前血量、最大血量、所属船只与主船末块地基保护策略，解算实际应用的伤害与摧毁结果。
        /// 注意：MultiRaft 客机船体（shipId &gt; 0）不受 preserveLastHostFoundation 限制，允许彻底击毁。
        /// </summary>
        public static void ResolveAppliedDamage(
            int rawDamage,
            int currentHealth,
            int maxHealth,
            bool isFoundation,
            ushort shipId,
            bool preserveLastHostFoundation,
            int hostFoundationsRemaining,
            out int appliedDamage,
            out bool shouldDirectRemoveZeroMaxHealth,
            out bool willDestroy,
            out int nextHostFoundationsRemaining)
        {
            nextHostFoundationsRemaining = hostFoundationsRemaining;
            appliedDamage = 0;
            shouldDirectRemoveZeroMaxHealth = false;
            willDestroy = false;

            if (rawDamage <= 0)
            {
                return;
            }

            bool protectLastHost = preserveLastHostFoundation && shipId == 0 && isFoundation && hostFoundationsRemaining <= 1;

            if (maxHealth <= 0)
            {
                if (rawDamage >= DefaultFallbackBlockMaxHealth && !protectLastHost)
                {
                    shouldDirectRemoveZeroMaxHealth = true;
                    willDestroy = true;
                }
            }
            else
            {
                if (currentHealth <= 0)
                {
                    return;
                }

                if (protectLastHost && currentHealth - rawDamage <= 0)
                {
                    appliedDamage = currentHealth > 1 ? (currentHealth - 1) : 0;
                    willDestroy = false;
                }
                else
                {
                    appliedDamage = rawDamage;
                    willDestroy = (currentHealth - appliedDamage) <= 0;
                }
            }

            if (willDestroy && shipId == 0 && isFoundation && nextHostFoundationsRemaining > 0)
            {
                nextHostFoundationsRemaining--;
            }
        }
    }
}
