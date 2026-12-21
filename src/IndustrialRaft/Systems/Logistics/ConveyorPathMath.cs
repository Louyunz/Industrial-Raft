using System;
using System.Collections.Generic;
using IndustrialRaft.Systems.Config;

namespace IndustrialRaft.Systems.Logistics
{
    public enum ConveyorRouteMode
    {
        StraightFirst = 0,
        ShortestPath = 1
    }

    public struct Vec3f
    {
        public float X;
        public float Y;
        public float Z;

        public Vec3f(float x, float y, float z)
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

        public Vec3f Normalized
        {
            get
            {
                float m = Magnitude;
                if (m < 1e-5f) return new Vec3f(0f, 0f, 1f);
                return new Vec3f(X / m, Y / m, Z / m);
            }
        }

        public static Vec3f operator +(Vec3f a, Vec3f b) { return new Vec3f(a.X + b.X, a.Y + b.Y, a.Z + b.Z); }
        public static Vec3f operator -(Vec3f a, Vec3f b) { return new Vec3f(a.X - b.X, a.Y - b.Y, a.Z - b.Z); }
        public static Vec3f operator *(Vec3f a, float s) { return new Vec3f(a.X * s, a.Y * s, a.Z * s); }

        public static float Dot(Vec3f a, Vec3f b)
        {
            return a.X * b.X + a.Y * b.Y + a.Z * b.Z;
        }

        public static Vec3f Lerp(Vec3f a, Vec3f b, float t)
        {
            if (t < 0f) t = 0f;
            if (t > 1f) t = 1f;
            return new Vec3f(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t, a.Z + (b.Z - a.Z) * t);
        }

        public static float Distance(Vec3f a, Vec3f b)
        {
            return (a - b).Magnitude;
        }
    }

    public struct ConveyorPathSample
    {
        public Vec3f Position;
        public Vec3f Tangent;
        public float Distance;
    }

    public sealed class ConveyorPathResult
    {
        public readonly List<ConveyorPathSample> Samples = new List<ConveyorPathSample>(64);
        public float TotalLength;
        public ConveyorRouteMode Mode;

        public void EvaluateAtDistance(float distMeters, out Vec3f pos, out Vec3f tangent)
        {
            if (Samples.Count == 0)
            {
                pos = new Vec3f(0f, 0f, 0f);
                tangent = new Vec3f(0f, 0f, 1f);
                return;
            }
            if (Samples.Count == 1 || distMeters <= 0f)
            {
                pos = Samples[0].Position;
                tangent = Samples[0].Tangent;
                return;
            }
            if (distMeters >= TotalLength)
            {
                ConveyorPathSample last = Samples[Samples.Count - 1];
                pos = last.Position;
                tangent = last.Tangent;
                return;
            }

            // 二分查找对应弧长段
            int lo = 0;
            int hi = Samples.Count - 1;
            while (lo + 1 < hi)
            {
                int mid = (lo + hi) >> 1;
                if (Samples[mid].Distance <= distMeters) lo = mid;
                else hi = mid;
            }

            ConveyorPathSample a = Samples[lo];
            ConveyorPathSample b = Samples[hi];
            float span = b.Distance - a.Distance;
            float t = span > 1e-5f ? (distMeters - a.Distance) / span : 0f;
            pos = Vec3f.Lerp(a.Position, b.Position, t);
            tangent = Vec3f.Lerp(a.Tangent, b.Tangent, t).Normalized;
        }
    }

    /// <summary>
    /// 零 Unity 依赖的连续传送带 3D 路径规划器（在木筏 lockedPivot 本地坐标系下运算）：
    /// - StraightFirst（优先直线连接）：沿起点/终点外法线垂直引出，按木筏正交轴构建规整工业直线段 + 平滑圆角过渡；
    /// - ShortestPath（优先最短路径）：最小长度 C1 连续三次 Hermite 曲线，尽量走最短连线节省传送带长度。
    /// 两种模式均自动平滑处理高低差（例如电弧炉 1.78m 高位进料口），并执行等弧长重采样以保证物料匀速传输。
    /// </summary>
    public static class ConveyorPathMath
    {
        public static float MaxSingleItemLengthMeters
        {
            get
            {
                ConveyorBeltConfig cfg = GameConfigStore.GetConveyorBeltConfig();
                return cfg != null ? cfg.MaxSingleItemLengthMeters : 0f;
            }
        }

        public static float MinBeltLengthMeters
        {
            get
            {
                ConveyorBeltConfig cfg = GameConfigStore.GetConveyorBeltConfig();
                return cfg != null ? cfg.MinBeltLengthMeters : 0f;
            }
        }

        public static ConveyorPathResult BuildPath(
            Vec3f startPos,
            Vec3f startDir,
            Vec3f endPos,
            Vec3f endDir,
            ConveyorRouteMode mode,
            float sampleStepMeters = 0.20f)
        {
            Vec3f sDir = FlattenOrFallback(startDir, endPos - startPos);
            Vec3f eDir = FlattenOrFallback(endDir, endPos - startPos);

            List<Vec3f> rawPoints;
            if (mode == ConveyorRouteMode.StraightFirst)
            {
                rawPoints = BuildStraightFirstPoints(startPos, sDir, endPos, eDir);
            }
            else
            {
                rawPoints = BuildShortestPathPoints(startPos, sDir, endPos, eDir);
            }

            return ResampleArcLength(rawPoints, mode, sampleStepMeters);
        }

        private static Vec3f FlattenOrFallback(Vec3f dir, Vec3f fallback)
        {
            Vec3f flat = new Vec3f(dir.X, 0f, dir.Z);
            if (flat.SqrMagnitude > 1e-4f) return flat.Normalized;
            Vec3f fb = new Vec3f(fallback.X, 0f, fallback.Z);
            if (fb.SqrMagnitude > 1e-4f) return fb.Normalized;
            return new Vec3f(0f, 0f, 1f);
        }

        private static List<Vec3f> BuildShortestPathPoints(Vec3f p0, Vec3f d0, Vec3f p1, Vec3f d1)
        {
            List<Vec3f> pts = new List<Vec3f>(48);
            Vec3f diff = p1 - p0;
            float dist = diff.Magnitude;
            if (dist < 0.05f)
            {
                pts.Add(p0);
                pts.Add(p1);
                return pts;
            }

            // 若起终点几乎共线且方向一致，直接走纯直线以达到绝对最短路径
            Vec3f chordFlat = new Vec3f(diff.X, 0f, diff.Z);
            float horizDist = chordFlat.Magnitude;
            if (horizDist > 0.05f)
            {
                Vec3f chordDir = chordFlat * (1f / horizDist);
                if (Vec3f.Dot(d0, chordDir) > 0.97f && Vec3f.Dot(d1, chordDir) > 0.97f)
                {
                    int straightSteps = Math.Max(8, (int)Math.Ceiling(dist / 0.25f));
                    for (int i = 0; i <= straightSteps; i++)
                    {
                        float t = i / (float)straightSteps;
                        float y = SmoothElevation(p0.Y, p1.Y, t);
                        pts.Add(new Vec3f(p0.X + diff.X * t, y, p0.Z + diff.Z * t));
                    }
                    return pts;
                }
            }

            // 紧凑 Hermite 切线长度：仅够保证平滑出入口，不绕大弯
            float tanLen = dist * 0.30f;
            if (tanLen < 0.24f) tanLen = 0.24f;
            if (tanLen > 1.35f) tanLen = 1.35f;

            Vec3f m0 = d0 * tanLen;
            Vec3f m1 = d1 * tanLen;

            int steps = Math.Max(16, (int)Math.Ceiling(dist / 0.16f));
            for (int i = 0; i <= steps; i++)
            {
                float t = i / (float)steps;
                float t2 = t * t;
                float t3 = t2 * t;
                float h00 = 2f * t3 - 3f * t2 + 1f;
                float h10 = t3 - 2f * t2 + t;
                float h01 = -2f * t3 + 3f * t2;
                float h11 = t3 - t2;

                float x = h00 * p0.X + h10 * m0.X + h01 * p1.X + h11 * m1.X;
                float z = h00 * p0.Z + h10 * m0.Z + h01 * p1.Z + h11 * m1.Z;
                float y = SmoothElevation(p0.Y, p1.Y, t);
                pts.Add(new Vec3f(x, y, z));
            }
            return pts;
        }

        private static List<Vec3f> BuildStraightFirstPoints(Vec3f p0, Vec3f d0, Vec3f p1, Vec3f d1)
        {
            Vec3f diff = p1 - p0;
            float horizDist = (float)Math.Sqrt(diff.X * diff.X + diff.Z * diff.Z);
            if (horizDist < 0.08f)
            {
                return BuildShortestPathPoints(p0, d0, p1, d1);
            }

            // 1. 构建水平平面（XZ）正交折线控制点：
            //    从起点沿 d0 引出 lead，从终点沿 -d1 退回 lead，中间严格优先走直线正交段
            float lead = Math.Min(0.42f, horizDist * 0.22f);
            if (lead < 0.12f) lead = 0.12f;

            Vec3f a0 = new Vec3f(p0.X, 0f, p0.Z);
            Vec3f a1 = new Vec3f(p0.X + d0.X * lead, 0f, p0.Z + d0.Z * lead);
            Vec3f b1 = new Vec3f(p1.X, 0f, p1.Z);
            Vec3f b0 = new Vec3f(p1.X - d1.X * lead, 0f, p1.Z - d1.Z * lead);

            List<Vec3f> ctrl = new List<Vec3f>(8);
            ctrl.Add(a0);
            AppendUnique(ctrl, a1);

            float dx = b0.X - a1.X;
            float dz = b0.Z - a1.Z;

            bool startAlongX = Math.Abs(d0.X) >= Math.Abs(d0.Z);
            bool endAlongX = Math.Abs(d1.X) >= Math.Abs(d1.Z);

            if (Math.Abs(dx) < 0.08f || Math.Abs(dz) < 0.08f)
            {
                // 几乎完全对齐，直接拉通一条直线（若反向折返则加一段侧移避免 180° 尖角）
                Vec3f deltaDir = new Vec3f(dx, 0f, dz);
                if (deltaDir.SqrMagnitude > 0.01f && Vec3f.Dot(deltaDir.Normalized, d0) < -0.5f)
                {
                    Vec3f side = new Vec3f(-d0.Z, 0f, d0.X);
                    float offset = 0.85f;
                    AppendUnique(ctrl, a1 + side * offset);
                    AppendUnique(ctrl, b0 + side * offset);
                }
            }
            else if (startAlongX && !endAlongX)
            {
                // 起点沿 X、终点沿 Z -> 标准单弯 L 形直连！
                bool forwardX = (dx * d0.X) >= -0.05f;
                bool forwardZ = (dz * d1.Z) >= -0.05f;
                if (forwardX && forwardZ)
                {
                    AppendUnique(ctrl, new Vec3f(b0.X, 0f, a1.Z));
                }
                else
                {
                    float midZ = (a1.Z + b0.Z) * 0.5f;
                    AppendUnique(ctrl, new Vec3f(a1.X, 0f, midZ));
                    AppendUnique(ctrl, new Vec3f(b0.X, 0f, midZ));
                }
            }
            else if (!startAlongX && endAlongX)
            {
                // 起点沿 Z、终点沿 X -> 标准单弯 L 形直连！
                bool forwardZ = (dz * d0.Z) >= -0.05f;
                bool forwardX = (dx * d1.X) >= -0.05f;
                if (forwardZ && forwardX)
                {
                    AppendUnique(ctrl, new Vec3f(a1.X, 0f, b0.Z));
                }
                else
                {
                    float midX = (a1.X + b0.X) * 0.5f;
                    AppendUnique(ctrl, new Vec3f(midX, 0f, a1.Z));
                    AppendUnique(ctrl, new Vec3f(midX, 0f, b0.Z));
                }
            }
            else if (startAlongX)
            {
                // 起终点均沿 X：同向走中分 Z 形（两直段+居中横移），反向走外绕 U 形
                bool sameForward = (dx * d0.X) >= 0f && (dx * d1.X) >= 0f;
                if (sameForward)
                {
                    float midX = (a1.X + b0.X) * 0.5f;
                    AppendUnique(ctrl, new Vec3f(midX, 0f, a1.Z));
                    AppendUnique(ctrl, new Vec3f(midX, 0f, b0.Z));
                }
                else
                {
                    float extX = (d0.X >= 0f) ? (Math.Max(a1.X, b0.X) + 0.55f) : (Math.Min(a1.X, b0.X) - 0.55f);
                    AppendUnique(ctrl, new Vec3f(extX, 0f, a1.Z));
                    AppendUnique(ctrl, new Vec3f(extX, 0f, b0.Z));
                }
            }
            else
            {
                // 起终点均沿 Z
                bool sameForward = (dz * d0.Z) >= 0f && (dz * d1.Z) >= 0f;
                if (sameForward)
                {
                    float midZ = (a1.Z + b0.Z) * 0.5f;
                    AppendUnique(ctrl, new Vec3f(a1.X, 0f, midZ));
                    AppendUnique(ctrl, new Vec3f(b0.X, 0f, midZ));
                }
                else
                {
                    float extZ = (d0.Z >= 0f) ? (Math.Max(a1.Z, b0.Z) + 0.55f) : (Math.Min(a1.Z, b0.Z) - 0.55f);
                    AppendUnique(ctrl, new Vec3f(a1.X, 0f, extZ));
                    AppendUnique(ctrl, new Vec3f(b0.X, 0f, extZ));
                }
            }

            AppendUnique(ctrl, b0);
            AppendUnique(ctrl, b1);

            // 合并共线冗余顶点，保持折线最简
            ctrl = SimplifyCollinear(ctrl);

            // 2. 在每个折角处插入光滑二次圆角过渡（filletRadius = 0.58m，自动受相邻边长限幅）
            List<Vec3f> filletedXZ = BuildFilletedPolyline(ctrl, 0.58f);

            // 3. 按水平累计弧长平滑赋予高度 Y（两端保持水平平接，中间 S 型平稳爬坡）
            float totalH = 0f;
            float[] cumH = new float[filletedXZ.Count];
            cumH[0] = 0f;
            for (int i = 1; i < filletedXZ.Count; i++)
            {
                totalH += Vec3f.Distance(filletedXZ[i - 1], filletedXZ[i]);
                cumH[i] = totalH;
            }

            List<Vec3f> pts3D = new List<Vec3f>(filletedXZ.Count);
            for (int i = 0; i < filletedXZ.Count; i++)
            {
                float u = totalH > 1e-4f ? (cumH[i] / totalH) : (i / (float)Math.Max(1, filletedXZ.Count - 1));
                float y = SmoothElevation(p0.Y, p1.Y, u);
                pts3D.Add(new Vec3f(filletedXZ[i].X, y, filletedXZ[i].Z));
            }
            return pts3D;
        }

        private static float SmoothElevation(float y0, float y1, float t)
        {
            if (Math.Abs(y1 - y0) < 0.002f) return y0;
            // 首尾各保留 12% 水平导入/导出段，确保机器接口处完全平接不歪斜
            float u = (t - 0.12f) / 0.76f;
            if (u <= 0f) return y0;
            if (u >= 1f) return y1;
            float s = u * u * (3f - 2f * u);
            return y0 + (y1 - y0) * s;
        }

        private static void AppendUnique(List<Vec3f> list, Vec3f pt)
        {
            if (list.Count == 0 || Vec3f.Distance(list[list.Count - 1], pt) > 0.04f)
            {
                list.Add(pt);
            }
        }

        private static List<Vec3f> SimplifyCollinear(List<Vec3f> pts)
        {
            if (pts.Count <= 2) return pts;
            List<Vec3f> result = new List<Vec3f>(pts.Count);
            result.Add(pts[0]);
            for (int i = 1; i < pts.Count - 1; i++)
            {
                Vec3f prev = result[result.Count - 1];
                Vec3f cur = pts[i];
                Vec3f next = pts[i + 1];
                Vec3f v1 = (cur - prev).Normalized;
                Vec3f v2 = (next - cur).Normalized;
                if (Vec3f.Dot(v1, v2) < 0.996f)
                {
                    result.Add(cur);
                }
            }
            result.Add(pts[pts.Count - 1]);
            return result;
        }

        private static List<Vec3f> BuildFilletedPolyline(List<Vec3f> ctrl, float targetRadius)
        {
            List<Vec3f> outPts = new List<Vec3f>(64);
            if (ctrl.Count <= 2)
            {
                outPts.AddRange(ctrl);
                return outPts;
            }

            outPts.Add(ctrl[0]);
            for (int i = 1; i < ctrl.Count - 1; i++)
            {
                Vec3f pPrev = ctrl[i - 1];
                Vec3f pCur = ctrl[i];
                Vec3f pNext = ctrl[i + 1];

                float lenA = Vec3f.Distance(pPrev, pCur);
                float lenB = Vec3f.Distance(pCur, pNext);
                float trim = Math.Min(targetRadius, Math.Min(lenA, lenB) * 0.46f);
                if (trim < 0.06f)
                {
                    AppendUnique(outPts, pCur);
                    continue;
                }

                Vec3f dirA = (pCur - pPrev).Normalized;
                Vec3f dirB = (pNext - pCur).Normalized;
                Vec3f enter = pCur - dirA * trim;
                Vec3f exit = pCur + dirB * trim;

                AppendUnique(outPts, enter);
                const int arcSteps = 8;
                for (int k = 1; k < arcSteps; k++)
                {
                    float t = k / (float)arcSteps;
                    float omt = 1f - t;
                    // 二次 Bézier 圆角平滑贴合两侧切线
                    Vec3f q = enter * (omt * omt) + pCur * (2f * omt * t) + exit * (t * t);
                    AppendUnique(outPts, q);
                }
                AppendUnique(outPts, exit);
            }
            AppendUnique(outPts, ctrl[ctrl.Count - 1]);
            return outPts;
        }

        private static ConveyorPathResult ResampleArcLength(List<Vec3f> raw, ConveyorRouteMode mode, float stepMeters)
        {
            ConveyorPathResult res = new ConveyorPathResult();
            res.Mode = mode;
            if (raw == null || raw.Count < 2)
            {
                res.TotalLength = 0f;
                return res;
            }

            float[] cum = new float[raw.Count];
            cum[0] = 0f;
            float total = 0f;
            for (int i = 1; i < raw.Count; i++)
            {
                total += Vec3f.Distance(raw[i - 1], raw[i]);
                cum[i] = total;
            }
            res.TotalLength = total;
            if (total < 1e-4f)
            {
                return res;
            }

            float step = stepMeters > 0.04f ? stepMeters : 0.20f;
            int count = Math.Max(4, (int)Math.Ceiling(total / step));

            int seg = 0;
            for (int i = 0; i <= count; i++)
            {
                float d = (i == count) ? total : (total * i / (float)count);
                while (seg < raw.Count - 2 && cum[seg + 1] < d)
                {
                    seg++;
                }
                float segLen = cum[seg + 1] - cum[seg];
                float t = segLen > 1e-5f ? (d - cum[seg]) / segLen : 0f;
                Vec3f pos = Vec3f.Lerp(raw[seg], raw[seg + 1], t);

                ConveyorPathSample s = new ConveyorPathSample();
                s.Position = pos;
                s.Distance = d;
                s.Tangent = (raw[seg + 1] - raw[seg]).Normalized;
                res.Samples.Add(s);
            }

            // 中心差分平滑切线，消除拐角网格扭折
            for (int i = 0; i < res.Samples.Count; i++)
            {
                int ia = Math.Max(0, i - 1);
                int ib = Math.Min(res.Samples.Count - 1, i + 1);
                ConveyorPathSample s = res.Samples[i];
                s.Tangent = (res.Samples[ib].Position - res.Samples[ia].Position).Normalized;
                res.Samples[i] = s;
            }

            return res;
        }
    }
}
