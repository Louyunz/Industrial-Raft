using System;
using System.Collections.Generic;

namespace IndustrialRaft.Machines
{
    /// <summary>
    /// 舰载阳离子炮精细碰撞箱规格与 3D OBB 射界受阻求解器（纯 C# 5，零 UnityEngine 依赖）：
    /// 1. 作为预制体底座/炮塔/炮管精细碰撞箱与枢轴坐标的单一事实来源；
    /// 2. 通过精确 15 轴分离轴定理（SAT）检测转动炮塔与俯仰炮管相对船体障碍物的真实穿透深度；
    /// 3. 提供带惯性制动、双轴解耦滑移、二分贴边驻停、绕行开阔射界以及受阻退出的伺服约束步进。
    /// </summary>
    public static class CationCannonTraverseLogic
    {
        // =========================================================================
        // 共享枢轴与伺服运动学常量（与 OBJ 模型及 Unity Prefab 完全一致）
        // =========================================================================
        public const float TurretPivotX = 0f;
        public const float TurretPivotY = 1.05f;
        public const float TurretPivotZ = -0.25f;

        public const float BarrelPivotRelX = 0f;
        public const float BarrelPivotRelY = 1.35f;
        public const float BarrelPivotRelZ = 0.25f;

        public const float MuzzleRelX = 0f;
        public const float MuzzleRelY = 0f;
        public const float MuzzleRelZ = 9.58f;

        public const float MinPitchDeg = -12f;
        public const float MaxPitchDeg = 65f;

        public const float MaxYawSpeedDegPerSec = 24f;
        public const float YawAccelDegPerSecSq = 26f;
        public const float YawDecelDegPerSecSq = 32f;

        public const float MaxPitchSpeedDegPerSec = 14f;
        public const float PitchAccelDegPerSecSq = 18f;
        public const float PitchDecelDegPerSecSq = 24f;

        // 运动学探测盒向内微缩 2.5cm，防止与紧贴齐平的相邻甲板产生误判摩擦
        public const float CollisionSkinShrinkMeters = 0.025f;

        public const float BroadPhaseBlockSearchRadiusMeters = 22f;
        public const float BroadPhaseSweepRadiusMeters = 10.6f;
        public const float BroadPhaseMinY = -0.6f;
        public const float BroadPhaseMaxY = 12.2f;

        private const float DegToRad = (float)(Math.PI / 180.0);
        private const float SubStepMaxAngleDeg = 0.75f;
        private const float ArcSampleStepYawDeg = 6f;
        private const float ArcDirectionSampleStepDeg = 12f;
        private const float SmallShortDeltaBypassDeg = 15f;
        private const float ArcSampleStepPitchDeg = 4f;
        private const float BlockedErrorThresholdDeg = 1.0f;
        private const float CrossAxisParallelEpsSq = 1e-8f;
        private const float UnstickMinImprovement = 1e-4f;

        public struct BoxSpec
        {
            public readonly string Name;
            public readonly float CenterX;
            public readonly float CenterY;
            public readonly float CenterZ;
            public readonly float SizeX;
            public readonly float SizeY;
            public readonly float SizeZ;

            public BoxSpec(string name, float cx, float cy, float cz, float sx, float sy, float sz)
            {
                Name = name;
                CenterX = cx;
                CenterY = cy;
                CenterZ = cz;
                SizeX = sx;
                SizeY = sy;
                SizeZ = sz;
            }
        }

        // 8 个静态底座碰撞箱（炮塔根节点局部坐标系），进入 Block.blockColliders
        public static readonly BoxSpec[] BaseColliderSpecs = new BoxSpec[]
        {
            new BoxSpec("BaseDeckCol", 0f, 0.33f, 0f, 5.80f, 0.66f, 8.80f),
            new BoxSpec("BaseSlewingPedestalCol", 0f, 0.84f, -0.25f, 4.00f, 0.44f, 4.00f),
            new BoxSpec("BaseHandrailLeftCol", -2.68f, 0.91f, 0f, 0.12f, 0.56f, 7.10f),
            new BoxSpec("BaseHandrailRightCol", 2.68f, 0.91f, 0f, 0.12f, 0.56f, 7.10f),
            new BoxSpec("BaseFrontApronCol", 0f, 0.74f, 4.10f, 3.80f, 0.24f, 0.56f),
            new BoxSpec("BaseRearCoolantCol", 0.16f, 0.88f, -3.86f, 1.50f, 0.52f, 1.30f),
            new BoxSpec("BaseServoMotorRightCol", -2.24f, 0.84f, 1.02f, 0.72f, 0.40f, 0.82f),
            new BoxSpec("BaseServoMotorLeftCol", 2.28f, 0.84f, 1.08f, 0.72f, 0.40f, 0.82f)
        };

        // 5 个活动炮塔碰撞箱（TurretYawPivot 局部坐标系），仅进入 Block.onoffColliders
        public static readonly BoxSpec[] TurretColliderSpecs = new BoxSpec[]
        {
            new BoxSpec("TurretRingCol", 0f, 0.14f, 0f, 3.40f, 0.28f, 3.40f),
            new BoxSpec("TurretMainHullCol", 0f, 1.12f, -0.60f, 3.76f, 1.68f, 2.94f),
            new BoxSpec("TurretFrontCol", 0f, 0.90f, 1.24f, 3.16f, 1.24f, 0.82f),
            new BoxSpec("TurretBustleTrayCol", 0f, 0.56f, -3.06f, 2.74f, 0.58f, 2.00f),
            new BoxSpec("TurretCapacitorCol", 0f, 1.40f, -2.80f, 2.32f, 1.12f, 1.74f)
        };

        // 3 个活动炮管碰撞箱（BarrelPitchPivot 局部坐标系），仅进入 Block.onoffColliders
        public static readonly BoxSpec[] BarrelColliderSpecs = new BoxSpec[]
        {
            new BoxSpec("BarrelRearSectionCol", 0f, 0.00f, 3.50f, 1.26f, 1.24f, 4.60f),
            new BoxSpec("BarrelFrontSectionCol", 0f, 0.04f, 7.475f, 1.34f, 1.26f, 3.35f),
            new BoxSpec("BarrelMuzzleCol", 0f, 0.00f, 9.455f, 0.92f, 0.90f, 0.61f)
        };

        public const int MovingObbCount = 8; // TurretColliderSpecs.Length (5) + BarrelColliderSpecs.Length (3)

        // =========================================================================
        // 3D 向量与 OBB 数学
        // =========================================================================
        public struct Vec3
        {
            public float X;
            public float Y;
            public float Z;

            public Vec3(float x, float y, float z)
            {
                X = x;
                Y = y;
                Z = z;
            }

            public float SqrMagnitude
            {
                get { return X * X + Y * Y + Z * Z; }
            }

            public float Magnitude
            {
                get { return (float)Math.Sqrt(X * X + Y * Y + Z * Z); }
            }

            public static Vec3 operator +(Vec3 a, Vec3 b)
            {
                return new Vec3(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
            }

            public static Vec3 operator -(Vec3 a, Vec3 b)
            {
                return new Vec3(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
            }

            public static Vec3 operator *(Vec3 a, float s)
            {
                return new Vec3(a.X * s, a.Y * s, a.Z * s);
            }

            public static float Dot(Vec3 a, Vec3 b)
            {
                return a.X * b.X + a.Y * b.Y + a.Z * b.Z;
            }

            public static Vec3 Cross(Vec3 a, Vec3 b)
            {
                return new Vec3(
                    a.Y * b.Z - a.Z * b.Y,
                    a.Z * b.X - a.X * b.Z,
                    a.X * b.Y - a.Y * b.X);
            }
        }

        public struct Obb
        {
            public Vec3 Center;
            public Vec3 AxisX;
            public Vec3 AxisY;
            public Vec3 AxisZ;
            public float HalfX;
            public float HalfY;
            public float HalfZ;
            public float Radius;

            public static Obb Create(Vec3 center, Vec3 axisX, Vec3 axisY, Vec3 axisZ, float halfX, float halfY, float halfZ)
            {
                Obb obb;
                obb.Center = center;
                obb.AxisX = NormalizeOrDefault(axisX, new Vec3(1f, 0f, 0f));
                obb.AxisY = NormalizeOrDefault(axisY, new Vec3(0f, 1f, 0f));
                obb.AxisZ = NormalizeOrDefault(axisZ, new Vec3(0f, 0f, 1f));
                obb.HalfX = halfX > 0f ? halfX : 0f;
                obb.HalfY = halfY > 0f ? halfY : 0f;
                obb.HalfZ = halfZ > 0f ? halfZ : 0f;
                obb.Radius = (float)Math.Sqrt(obb.HalfX * obb.HalfX + obb.HalfY * obb.HalfY + obb.HalfZ * obb.HalfZ);
                return obb;
            }

            public static Obb CreateAxisAligned(Vec3 min, Vec3 max)
            {
                Vec3 center = new Vec3(
                    (min.X + max.X) * 0.5f,
                    (min.Y + max.Y) * 0.5f,
                    (min.Z + max.Z) * 0.5f);
                float hx = Math.Max(0f, (max.X - min.X) * 0.5f);
                float hy = Math.Max(0f, (max.Y - min.Y) * 0.5f);
                float hz = Math.Max(0f, (max.Z - min.Z) * 0.5f);
                return Create(center, new Vec3(1f, 0f, 0f), new Vec3(0f, 1f, 0f), new Vec3(0f, 0f, 1f), hx, hy, hz);
            }

            public void GetYBounds(out float minY, out float maxY)
            {
                float extY = Math.Abs(AxisX.Y) * HalfX + Math.Abs(AxisY.Y) * HalfY + Math.Abs(AxisZ.Y) * HalfZ;
                minY = Center.Y - extY;
                maxY = Center.Y + extY;
            }

            private static Vec3 NormalizeOrDefault(Vec3 v, Vec3 fallback)
            {
                float sq = v.SqrMagnitude;
                if (sq < 1e-12f)
                {
                    return fallback;
                }
                float inv = 1f / (float)Math.Sqrt(sq);
                return new Vec3(v.X * inv, v.Y * inv, v.Z * inv);
            }
        }

        /// <summary>
        /// 精确 15 轴 SAT 计算两个 3D OBB 的最小穿透深度（米）。
        /// 分离时返回 0；相交时返回大于 0 的真实穿透距离。
        /// </summary>
        public static float ComputeObbPenetration(Obb a, Obb b)
        {
            Vec3 d = b.Center - a.Center;
            float rSum = a.Radius + b.Radius;
            if (d.SqrMagnitude > rSum * rSum)
            {
                return 0f;
            }

            float minPen = float.MaxValue;

            if (!TestSatAxis(a.AxisX, false, a, b, d, ref minPen)) return 0f;
            if (!TestSatAxis(a.AxisY, false, a, b, d, ref minPen)) return 0f;
            if (!TestSatAxis(a.AxisZ, false, a, b, d, ref minPen)) return 0f;

            if (!TestSatAxis(b.AxisX, false, a, b, d, ref minPen)) return 0f;
            if (!TestSatAxis(b.AxisY, false, a, b, d, ref minPen)) return 0f;
            if (!TestSatAxis(b.AxisZ, false, a, b, d, ref minPen)) return 0f;

            if (!TestSatAxis(Vec3.Cross(a.AxisX, b.AxisX), true, a, b, d, ref minPen)) return 0f;
            if (!TestSatAxis(Vec3.Cross(a.AxisX, b.AxisY), true, a, b, d, ref minPen)) return 0f;
            if (!TestSatAxis(Vec3.Cross(a.AxisX, b.AxisZ), true, a, b, d, ref minPen)) return 0f;

            if (!TestSatAxis(Vec3.Cross(a.AxisY, b.AxisX), true, a, b, d, ref minPen)) return 0f;
            if (!TestSatAxis(Vec3.Cross(a.AxisY, b.AxisY), true, a, b, d, ref minPen)) return 0f;
            if (!TestSatAxis(Vec3.Cross(a.AxisY, b.AxisZ), true, a, b, d, ref minPen)) return 0f;

            if (!TestSatAxis(Vec3.Cross(a.AxisZ, b.AxisX), true, a, b, d, ref minPen)) return 0f;
            if (!TestSatAxis(Vec3.Cross(a.AxisZ, b.AxisY), true, a, b, d, ref minPen)) return 0f;
            if (!TestSatAxis(Vec3.Cross(a.AxisZ, b.AxisZ), true, a, b, d, ref minPen)) return 0f;

            return minPen == float.MaxValue ? 0f : minPen;
        }

        private static bool TestSatAxis(Vec3 axis, bool needsNormalize, Obb a, Obb b, Vec3 d, ref float minPen)
        {
            float scale = 1f;
            if (needsNormalize)
            {
                float lenSq = axis.SqrMagnitude;
                if (lenSq < CrossAxisParallelEpsSq)
                {
                    return true;
                }
                scale = 1f / (float)Math.Sqrt(lenSq);
            }

            float ra =
                Math.Abs(Vec3.Dot(a.AxisX, axis)) * a.HalfX +
                Math.Abs(Vec3.Dot(a.AxisY, axis)) * a.HalfY +
                Math.Abs(Vec3.Dot(a.AxisZ, axis)) * a.HalfZ;
            float rb =
                Math.Abs(Vec3.Dot(b.AxisX, axis)) * b.HalfX +
                Math.Abs(Vec3.Dot(b.AxisY, axis)) * b.HalfY +
                Math.Abs(Vec3.Dot(b.AxisZ, axis)) * b.HalfZ;
            float dist = Math.Abs(Vec3.Dot(d, axis));
            float overlap = (ra + rb - dist) * scale;
            if (overlap <= 0f)
            {
                return false;
            }
            if (overlap < minPen)
            {
                minPen = overlap;
            }
            return true;
        }

        // =========================================================================
        // 角度与姿态 OBB 构建
        // =========================================================================
        public static float Clamp(float v, float min, float max)
        {
            if (v < min) return min;
            if (v > max) return max;
            return v;
        }

        public static float WrapAngle180(float deg)
        {
            float r = (deg + 180f) % 360f;
            if (r < 0f)
            {
                r += 360f;
            }
            return r - 180f;
        }

        public static float DeltaAngle(float current, float target)
        {
            return WrapAngle180(target - current);
        }

        /// <summary>
        /// 按 Unity 左手坐标系 Quaternion.Euler(0, yawDeg, 0) 与 Quaternion.Euler(-pitchDeg, 0, 0)
        /// 构建全部 8 个活动炮塔/炮管 OBB（位于炮塔根节点局部坐标系）。
        /// </summary>
        public static void BuildMovingPoseObbs(float yawDeg, float pitchDeg, Obb[] outBuf)
        {
            if (outBuf == null || outBuf.Length < MovingObbCount)
            {
                throw new ArgumentException("outBuf must have length >= " + MovingObbCount, "outBuf");
            }

            float yr = yawDeg * DegToRad;
            float cosY = (float)Math.Cos(yr);
            float sinY = (float)Math.Sin(yr);

            // TurretYawPivot basis in cannon root space (matches Quaternion.Euler(0, yawDeg, 0))
            Vec3 tx = new Vec3(cosY, 0f, -sinY);
            Vec3 ty = new Vec3(0f, 1f, 0f);
            Vec3 tz = new Vec3(sinY, 0f, cosY);
            Vec3 turretOrigin = new Vec3(TurretPivotX, TurretPivotY, TurretPivotZ);

            int idx = 0;
            for (int i = 0; i < TurretColliderSpecs.Length; i++)
            {
                BoxSpec s = TurretColliderSpecs[i];
                Vec3 center = turretOrigin + tx * s.CenterX + ty * s.CenterY + tz * s.CenterZ;
                float hx = Math.Max(0.02f, s.SizeX * 0.5f - CollisionSkinShrinkMeters);
                float hy = Math.Max(0.02f, s.SizeY * 0.5f - CollisionSkinShrinkMeters);
                float hz = Math.Max(0.02f, s.SizeZ * 0.5f - CollisionSkinShrinkMeters);
                outBuf[idx++] = Obb.Create(center, tx, ty, tz, hx, hy, hz);
            }

            float pr = pitchDeg * DegToRad;
            float cosP = (float)Math.Cos(pr);
            float sinP = (float)Math.Sin(pr);

            // BarrelPitchPivot basis in cannon root space (matches Quaternion.Euler(-pitchDeg, 0, 0) under turret)
            // Positive pitchDeg tilts +Z upward toward +Y.
            Vec3 bx = tx;
            Vec3 by = ty * cosP - tz * sinP;
            Vec3 bz = ty * sinP + tz * cosP;
            Vec3 barrelOrigin = turretOrigin + tx * BarrelPivotRelX + ty * BarrelPivotRelY + tz * BarrelPivotRelZ;

            for (int i = 0; i < BarrelColliderSpecs.Length; i++)
            {
                BoxSpec s = BarrelColliderSpecs[i];
                Vec3 center = barrelOrigin + bx * s.CenterX + by * s.CenterY + bz * s.CenterZ;
                float hx = Math.Max(0.02f, s.SizeX * 0.5f - CollisionSkinShrinkMeters);
                float hy = Math.Max(0.02f, s.SizeY * 0.5f - CollisionSkinShrinkMeters);
                float hz = Math.Max(0.02f, s.SizeZ * 0.5f - CollisionSkinShrinkMeters);
                outBuf[idx++] = Obb.Create(center, bx, by, bz, hx, hy, hz);
            }
        }

        public static float EvaluatePosePenetration(float yawDeg, float pitchDeg, IList<Obb> obstacles, Obb[] scratchBuf)
        {
            if (obstacles == null || obstacles.Count == 0)
            {
                return 0f;
            }
            BuildMovingPoseObbs(yawDeg, pitchDeg, scratchBuf);
            float total = 0f;
            for (int i = 0; i < MovingObbCount; i++)
            {
                Obb part = scratchBuf[i];
                for (int j = 0; j < obstacles.Count; j++)
                {
                    float pen = ComputeObbPenetration(part, obstacles[j]);
                    if (pen > 0f)
                    {
                        total += pen;
                    }
                }
            }
            return total;
        }

        public static bool IsPoseBlocked(float yawDeg, float pitchDeg, IList<Obb> obstacles, Obb[] scratchBuf)
        {
            if (obstacles == null || obstacles.Count == 0)
            {
                return false;
            }
            BuildMovingPoseObbs(yawDeg, pitchDeg, scratchBuf);
            for (int i = 0; i < MovingObbCount; i++)
            {
                Obb part = scratchBuf[i];
                for (int j = 0; j < obstacles.Count; j++)
                {
                    if (ComputeObbPenetration(part, obstacles[j]) > 0f)
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        // =========================================================================
        // 伺服惯性运动学与射界约束求解
        // =========================================================================
        public static float StepHeavyAxisByError(
            float signedErrorDeg,
            ref float velocity,
            float maxSpeed,
            float accel,
            float decel,
            float dt)
        {
            float absErr = Math.Abs(signedErrorDeg);
            if (absErr < 0.06f && Math.Abs(velocity) < 0.4f)
            {
                velocity = 0f;
                return signedErrorDeg;
            }

            float signErr = signedErrorDeg >= 0f ? 1f : -1f;
            float desiredSpeed = signErr * Math.Min(maxSpeed, (float)Math.Sqrt(2.0 * decel * absErr));
            bool accelerating = (velocity * desiredSpeed >= 0f) && (Math.Abs(desiredSpeed) > Math.Abs(velocity));
            float rate = accelerating ? accel : decel;
            velocity = MoveTowards(velocity, desiredSpeed, rate * dt);

            float step = velocity * dt;
            if (Math.Abs(step) >= absErr && (step * signedErrorDeg > 0f) && absErr < 1.5f)
            {
                velocity = 0f;
                return signedErrorDeg;
            }

            return step;
        }

        public static bool IsYawArcClear(
            float startYaw,
            float signedYawDelta,
            float pitchDeg,
            IList<Obb> obstacles,
            Obb[] scratchBuf,
            float sampleStepDeg = ArcSampleStepYawDeg)
        {
            if (obstacles == null || obstacles.Count == 0)
            {
                return true;
            }
            float clampedPitch = Clamp(pitchDeg, MinPitchDeg, MaxPitchDeg);
            float absDelta = Math.Abs(signedYawDelta);
            float step = sampleStepDeg > 0.1f ? sampleStepDeg : ArcSampleStepYawDeg;
            int samples = Math.Max(1, (int)Math.Ceiling(absDelta / step));
            for (int i = 0; i <= samples; i++)
            {
                float t = i / (float)samples;
                float y = WrapAngle180(startYaw + signedYawDelta * t);
                if (IsPoseBlocked(y, clampedPitch, obstacles, scratchBuf))
                {
                    return false;
                }
            }
            return true;
        }

        private static bool IsPitchArcClear(
            float yawDeg,
            float startPitch,
            float endPitch,
            IList<Obb> obstacles,
            Obb[] scratchBuf,
            float sampleStepDeg = ArcSampleStepPitchDeg)
        {
            if (obstacles == null || obstacles.Count == 0)
            {
                return true;
            }
            float absDelta = Math.Abs(endPitch - startPitch);
            float step = sampleStepDeg > 0.1f ? sampleStepDeg : ArcSampleStepPitchDeg;
            int samples = Math.Max(1, (int)Math.Ceiling(absDelta / step));
            for (int i = 0; i <= samples; i++)
            {
                float t = i / (float)samples;
                float p = startPitch + (endPitch - startPitch) * t;
                if (IsPoseBlocked(yawDeg, p, obstacles, scratchBuf))
                {
                    return false;
                }
            }
            return true;
        }

        public static float ChooseYawErrorAlongClearArc(
            float currentYaw,
            float currentPitch,
            float desiredYaw,
            float desiredPitch,
            IList<Obb> obstacles,
            Obb[] scratchBuf)
        {
            float shortDelta = DeltaAngle(currentYaw, desiredYaw);
            if (Math.Abs(shortDelta) < SmallShortDeltaBypassDeg || obstacles == null || obstacles.Count == 0)
            {
                return shortDelta;
            }

            if (IsYawArcClear(currentYaw, shortDelta, currentPitch, obstacles, scratchBuf, ArcDirectionSampleStepDeg))
            {
                return shortDelta;
            }

            float clampedDesiredPitch = Clamp(desiredPitch, MinPitchDeg, MaxPitchDeg);
            bool pitchDiffers = Math.Abs(clampedDesiredPitch - currentPitch) > 1f;
            if (pitchDiffers && IsYawArcClear(currentYaw, shortDelta, clampedDesiredPitch, obstacles, scratchBuf, ArcDirectionSampleStepDeg))
            {
                return shortDelta;
            }

            if (IsPoseBlocked(desiredYaw, clampedDesiredPitch, obstacles, scratchBuf))
            {
                return shortDelta;
            }

            float longDelta = shortDelta > 0f ? (shortDelta - 360f) : (shortDelta + 360f);
            if (IsYawArcClear(currentYaw, longDelta, currentPitch, obstacles, scratchBuf, ArcDirectionSampleStepDeg))
            {
                return longDelta;
            }
            if (pitchDiffers && IsYawArcClear(currentYaw, longDelta, clampedDesiredPitch, obstacles, scratchBuf, ArcDirectionSampleStepDeg))
            {
                return longDelta;
            }

            return shortDelta;
        }

        public static void StepConstrainedTurret(
            ref float currentYaw,
            ref float currentPitch,
            float desiredYaw,
            float desiredPitch,
            ref float yawVel,
            ref float pitchVel,
            float dt,
            IList<Obb> obstacles,
            Obb[] scratchBuf,
            out bool isYawBlocked,
            out bool isPitchBlocked,
            out bool isCurrentPoseColliding)
        {
            float clampedDesiredPitch = Clamp(desiredPitch, MinPitchDeg, MaxPitchDeg);
            float yawError = ChooseYawErrorAlongClearArc(currentYaw, currentPitch, desiredYaw, clampedDesiredPitch, obstacles, scratchBuf);
            float pitchError = clampedDesiredPitch - currentPitch;

            float stepYaw = StepHeavyAxisByError(yawError, ref yawVel, MaxYawSpeedDegPerSec, YawAccelDegPerSecSq, YawDecelDegPerSecSq, dt);
            float stepPitch = StepHeavyAxisByError(pitchError, ref pitchVel, MaxPitchSpeedDegPerSec, PitchAccelDegPerSecSq, PitchDecelDegPerSecSq, dt);

            float nextPitchClamped = Clamp(currentPitch + stepPitch, MinPitchDeg, MaxPitchDeg);
            stepPitch = nextPitchClamped - currentPitch;

            bool rawYawBlocked;
            bool rawPitchBlocked;
            IntegrateConstrainedSubsteps(
                ref currentYaw,
                ref currentPitch,
                stepYaw,
                stepPitch,
                ref yawVel,
                ref pitchVel,
                obstacles,
                scratchBuf,
                out rawYawBlocked,
                out rawPitchBlocked,
                out isCurrentPoseColliding);

            isYawBlocked = rawYawBlocked && Math.Abs(DeltaAngle(currentYaw, desiredYaw)) >= BlockedErrorThresholdDeg;
            isPitchBlocked = rawPitchBlocked && Math.Abs(clampedDesiredPitch - currentPitch) >= BlockedErrorThresholdDeg;
        }

        public static void StepConstrainedCoast(
            ref float currentYaw,
            ref float currentPitch,
            ref float yawVel,
            ref float pitchVel,
            float dt,
            IList<Obb> obstacles,
            Obb[] scratchBuf,
            out bool isCurrentPoseColliding)
        {
            yawVel = MoveTowards(yawVel, 0f, YawDecelDegPerSecSq * dt);
            pitchVel = MoveTowards(pitchVel, 0f, PitchDecelDegPerSecSq * dt);

            float stepYaw = yawVel * dt;
            float nextPitchClamped = Clamp(currentPitch + pitchVel * dt, MinPitchDeg, MaxPitchDeg);
            float stepPitch = nextPitchClamped - currentPitch;

            bool dummyYawBlocked;
            bool dummyPitchBlocked;
            IntegrateConstrainedSubsteps(
                ref currentYaw,
                ref currentPitch,
                stepYaw,
                stepPitch,
                ref yawVel,
                ref pitchVel,
                obstacles,
                scratchBuf,
                out dummyYawBlocked,
                out dummyPitchBlocked,
                out isCurrentPoseColliding);
        }

        public static bool CanReachTargetPose(
            float currentYaw,
            float currentPitch,
            float targetYaw,
            float targetPitch,
            IList<Obb> obstacles,
            Obb[] scratchBuf)
        {
            float clampedTargetPitch = Clamp(targetPitch, MinPitchDeg, MaxPitchDeg);
            if (obstacles == null || obstacles.Count == 0)
            {
                return true;
            }
            if (IsPoseBlocked(targetYaw, clampedTargetPitch, obstacles, scratchBuf))
            {
                return false;
            }

            float shortDelta = DeltaAngle(currentYaw, targetYaw);
            float longDelta = shortDelta > 0f ? (shortDelta - 360f) : (shortDelta + 360f);

            if (IsArcReachableByStrategies(currentYaw, currentPitch, shortDelta, clampedTargetPitch, obstacles, scratchBuf))
            {
                return true;
            }
            if (IsArcReachableByStrategies(currentYaw, currentPitch, longDelta, clampedTargetPitch, obstacles, scratchBuf))
            {
                return true;
            }
            return false;
        }

        private static bool IsArcReachableByStrategies(
            float startYaw,
            float startPitch,
            float yawDelta,
            float endPitch,
            IList<Obb> obstacles,
            Obb[] scratchBuf)
        {
            // 策略 A：水平与俯仰同步线性插值
            int yawSteps = (int)Math.Ceiling(Math.Abs(yawDelta) / ArcSampleStepYawDeg);
            int pitchSteps = (int)Math.Ceiling(Math.Abs(endPitch - startPitch) / ArcSampleStepPitchDeg);
            int samples = Math.Max(1, Math.Max(yawSteps, pitchSteps));
            bool stratA = true;
            for (int i = 0; i <= samples; i++)
            {
                float t = i / (float)samples;
                float y = WrapAngle180(startYaw + yawDelta * t);
                float p = startPitch + (endPitch - startPitch) * t;
                if (IsPoseBlocked(y, p, obstacles, scratchBuf))
                {
                    stratA = false;
                    break;
                }
            }
            if (stratA) return true;

            // 策略 B：先原地俯仰到目标仰角，再水平旋转
            if (IsPitchArcClear(startYaw, startPitch, endPitch, obstacles, scratchBuf) &&
                IsYawArcClear(startYaw, yawDelta, endPitch, obstacles, scratchBuf))
            {
                return true;
            }

            // 策略 C：先按当前仰角水平旋转，再俯仰到目标仰角
            float endYaw = WrapAngle180(startYaw + yawDelta);
            if (IsYawArcClear(startYaw, yawDelta, startPitch, obstacles, scratchBuf) &&
                IsPitchArcClear(endYaw, startPitch, endPitch, obstacles, scratchBuf))
            {
                return true;
            }

            return false;
        }

        private static bool IsCandidateAccepted(float curPen, float candPen)
        {
            if (curPen <= 0f)
            {
                return candPen <= 0f;
            }
            // 当前已陷入障碍物时，允许脱离或严格减小穿透深度，禁止继续深入
            return candPen <= 0f || candPen < curPen - UnstickMinImprovement;
        }

        private static void IntegrateConstrainedSubsteps(
            ref float currentYaw,
            ref float currentPitch,
            float stepYaw,
            float stepPitch,
            ref float yawVel,
            ref float pitchVel,
            IList<Obb> obstacles,
            Obb[] scratchBuf,
            out bool yawBlocked,
            out bool pitchBlocked,
            out bool isCurrentPoseColliding)
        {
            yawBlocked = false;
            pitchBlocked = false;

            if (obstacles == null || obstacles.Count == 0)
            {
                currentYaw = WrapAngle180(currentYaw + stepYaw);
                currentPitch = Clamp(currentPitch + stepPitch, MinPitchDeg, MaxPitchDeg);
                isCurrentPoseColliding = false;
                return;
            }

            float curPen = EvaluatePosePenetration(currentYaw, currentPitch, obstacles, scratchBuf);
            float maxAbsStep = Math.Max(Math.Abs(stepYaw), Math.Abs(stepPitch));
            if (maxAbsStep < 1e-6f)
            {
                isCurrentPoseColliding = curPen > 0f;
                return;
            }

            int subSteps = (int)Math.Ceiling(maxAbsStep / SubStepMaxAngleDeg);
            if (subSteps < 1) subSteps = 1;
            if (subSteps > 16) subSteps = 16;

            float dy = stepYaw / subSteps;
            float dp = stepPitch / subSteps;

            for (int i = 0; i < subSteps; i++)
            {
                float remY = yawBlocked ? 0f : dy;
                float remP = pitchBlocked ? 0f : dp;
                if (Math.Abs(remY) < 1e-6f && Math.Abs(remP) < 1e-6f)
                {
                    break;
                }

                float tryY = WrapAngle180(currentYaw + remY);
                float tryP = Clamp(currentPitch + remP, MinPitchDeg, MaxPitchDeg);
                float bothPen = EvaluatePosePenetration(tryY, tryP, obstacles, scratchBuf);
                if (IsCandidateAccepted(curPen, bothPen))
                {
                    currentYaw = tryY;
                    currentPitch = tryP;
                    curPen = bothPen;
                    continue;
                }

                // 双轴同时移动受阻，先尝试解耦：优先俯仰抬头/低头避障，再尝试水平转炮
                bool pitchMoved = false;
                if (!pitchBlocked && Math.Abs(remP) >= 1e-6f)
                {
                    float pOnlyPen = EvaluatePosePenetration(currentYaw, tryP, obstacles, scratchBuf);
                    if (IsCandidateAccepted(curPen, pOnlyPen))
                    {
                        currentPitch = tryP;
                        curPen = pOnlyPen;
                        pitchMoved = true;
                    }
                }

                if (pitchMoved)
                {
                    if (!yawBlocked && Math.Abs(remY) >= 1e-6f)
                    {
                        float yAfterPPen = EvaluatePosePenetration(tryY, currentPitch, obstacles, scratchBuf);
                        if (IsCandidateAccepted(curPen, yAfterPPen))
                        {
                            currentYaw = tryY;
                            curPen = yAfterPPen;
                        }
                        else
                        {
                            BinaryAdvanceYaw(ref currentYaw, currentPitch, remY, ref curPen, obstacles, scratchBuf);
                            yawBlocked = true;
                            yawVel = 0f;
                        }
                    }
                    continue;
                }

                // 俯仰单独移动也受阻：尝试先单独水平转炮，再尝试俯仰
                bool yawMoved = false;
                if (!yawBlocked && Math.Abs(remY) >= 1e-6f)
                {
                    float yOnlyPen = EvaluatePosePenetration(tryY, currentPitch, obstacles, scratchBuf);
                    if (IsCandidateAccepted(curPen, yOnlyPen))
                    {
                        currentYaw = tryY;
                        curPen = yOnlyPen;
                        yawMoved = true;
                    }
                }

                if (yawMoved)
                {
                    if (!pitchBlocked && Math.Abs(remP) >= 1e-6f)
                    {
                        float pAfterYPen = EvaluatePosePenetration(currentYaw, tryP, obstacles, scratchBuf);
                        if (IsCandidateAccepted(curPen, pAfterYPen))
                        {
                            currentPitch = tryP;
                            curPen = pAfterYPen;
                        }
                        else
                        {
                            BinaryAdvancePitch(currentYaw, ref currentPitch, remP, ref curPen, obstacles, scratchBuf);
                            pitchBlocked = true;
                            pitchVel = 0f;
                        }
                    }
                    continue;
                }

                // 双轴各自都受阻：二分逼近贴边停稳并归零受阻轴角速度
                if (!yawBlocked && Math.Abs(remY) >= 1e-6f)
                {
                    BinaryAdvanceYaw(ref currentYaw, currentPitch, remY, ref curPen, obstacles, scratchBuf);
                    yawBlocked = true;
                    yawVel = 0f;
                }
                if (!pitchBlocked && Math.Abs(remP) >= 1e-6f)
                {
                    BinaryAdvancePitch(currentYaw, ref currentPitch, remP, ref curPen, obstacles, scratchBuf);
                    pitchBlocked = true;
                    pitchVel = 0f;
                }
            }

            isCurrentPoseColliding = curPen > 0f;
        }

        private static void BinaryAdvanceYaw(
            ref float currentYaw,
            float currentPitch,
            float remY,
            ref float curPen,
            IList<Obb> obstacles,
            Obb[] scratchBuf)
        {
            float baseYaw = currentYaw;
            float bestYaw = currentYaw;
            float bestPen = curPen;
            float lo = 0f;
            float hi = 1f;
            for (int iter = 0; iter < 4; iter++)
            {
                float mid = (lo + hi) * 0.5f;
                float candY = WrapAngle180(baseYaw + remY * mid);
                float candPen = EvaluatePosePenetration(candY, currentPitch, obstacles, scratchBuf);
                if (IsCandidateAccepted(curPen, candPen))
                {
                    lo = mid;
                    bestYaw = candY;
                    bestPen = candPen;
                }
                else
                {
                    hi = mid;
                }
            }
            currentYaw = bestYaw;
            curPen = bestPen;
        }

        private static void BinaryAdvancePitch(
            float currentYaw,
            ref float currentPitch,
            float remP,
            ref float curPen,
            IList<Obb> obstacles,
            Obb[] scratchBuf)
        {
            float basePitch = currentPitch;
            float bestPitch = currentPitch;
            float bestPen = curPen;
            float lo = 0f;
            float hi = 1f;
            for (int iter = 0; iter < 4; iter++)
            {
                float mid = (lo + hi) * 0.5f;
                float candP = Clamp(basePitch + remP * mid, MinPitchDeg, MaxPitchDeg);
                float candPen = EvaluatePosePenetration(currentYaw, candP, obstacles, scratchBuf);
                if (IsCandidateAccepted(curPen, candPen))
                {
                    lo = mid;
                    bestPitch = candP;
                    bestPen = candPen;
                }
                else
                {
                    hi = mid;
                }
            }
            currentPitch = bestPitch;
            curPen = bestPen;
        }

        private static float MoveTowards(float current, float target, float maxDelta)
        {
            if (Math.Abs(target - current) <= maxDelta)
            {
                return target;
            }
            return current + (target > current ? maxDelta : -maxDelta);
        }
    }
}
