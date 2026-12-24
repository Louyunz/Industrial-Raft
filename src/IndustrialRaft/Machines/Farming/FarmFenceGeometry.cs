using System;
using System.Collections.Generic;

namespace IndustrialRaft.Machines.Farming
{
    /// <summary>
    /// Raft 本地水平面（XZ）二维点（零 Unity 依赖，供围栏几何与 A* 寻路共用）。
    /// </summary>
    public struct FarmPoint2D : IEquatable<FarmPoint2D>
    {
        public float X;
        public float Z;

        public FarmPoint2D(float x, float z)
        {
            X = x;
            Z = z;
        }

        public float DistanceTo(FarmPoint2D other)
        {
            float dx = X - other.X;
            float dz = Z - other.Z;
            return (float)Math.Sqrt(dx * dx + dz * dz);
        }

        public float SqrDistanceTo(FarmPoint2D other)
        {
            float dx = X - other.X;
            float dz = Z - other.Z;
            return dx * dx + dz * dz;
        }

        public bool Equals(FarmPoint2D other)
        {
            return Math.Abs(X - other.X) < 0.0001f && Math.Abs(Z - other.Z) < 0.0001f;
        }
    }

    /// <summary>
    /// 电子围栏纯逻辑几何求解器（零 Unity 依赖）：
    /// - 少于 2 根信标桩：判定为无效围栏（强制基站停机待命并显示求助表情）；
    /// - 恰好 2 根信标桩：以两桩为对角线生成轴对齐矩形（AABB）活动区；
    /// - 3 根及以上信标桩：使用 Andrew 单调链计算逆时针 2D 凸包闭合多边形。
    /// </summary>
    public static class FarmFenceGeometry
    {
        public const float DefaultEdgeMarginMeters = 0.40f;
        public const float DefaultVerticalToleranceMeters = 1.21f;

        public static bool BuildFencePolygon(IList<FarmPoint2D> beacons, List<FarmPoint2D> outPolygon)
        {
            if (outPolygon == null)
            {
                return false;
            }
            outPolygon.Clear();
            if (beacons == null || beacons.Count < 2)
            {
                return false;
            }

            if (beacons.Count == 2)
            {
                float minX = Math.Min(beacons[0].X, beacons[1].X);
                float maxX = Math.Max(beacons[0].X, beacons[1].X);
                float minZ = Math.Min(beacons[0].Z, beacons[1].Z);
                float maxZ = Math.Max(beacons[0].Z, beacons[1].Z);

                if (maxX - minX < 0.25f && maxZ - minZ < 0.25f)
                {
                    return false;
                }
                if (maxX - minX < 0.50f)
                {
                    float cx = (minX + maxX) * 0.5f;
                    minX = cx - 0.50f;
                    maxX = cx + 0.50f;
                }
                if (maxZ - minZ < 0.50f)
                {
                    float cz = (minZ + maxZ) * 0.5f;
                    minZ = cz - 0.50f;
                    maxZ = cz + 0.50f;
                }

                // 逆时针顺序
                outPolygon.Add(new FarmPoint2D(minX, minZ));
                outPolygon.Add(new FarmPoint2D(maxX, minZ));
                outPolygon.Add(new FarmPoint2D(maxX, maxZ));
                outPolygon.Add(new FarmPoint2D(minX, maxZ));
                return true;
            }

            // 去重并排序构建 Andrew 单调链凸包
            List<FarmPoint2D> pts = new List<FarmPoint2D>(beacons.Count);
            for (int i = 0; i < beacons.Count; i++)
            {
                FarmPoint2D p = beacons[i];
                bool dup = false;
                for (int j = 0; j < pts.Count; j++)
                {
                    if (pts[j].SqrDistanceTo(p) < 0.01f)
                    {
                        dup = true;
                        break;
                    }
                }
                if (!dup)
                {
                    pts.Add(p);
                }
            }

            if (pts.Count < 2)
            {
                return false;
            }
            if (pts.Count == 2)
            {
                return BuildFencePolygon(pts, outPolygon);
            }

            pts.Sort(ComparePoints);

            List<FarmPoint2D> lower = new List<FarmPoint2D>(pts.Count);
            for (int i = 0; i < pts.Count; i++)
            {
                while (lower.Count >= 2 && Cross(lower[lower.Count - 2], lower[lower.Count - 1], pts[i]) <= 0.0001f)
                {
                    lower.RemoveAt(lower.Count - 1);
                }
                lower.Add(pts[i]);
            }

            List<FarmPoint2D> upper = new List<FarmPoint2D>(pts.Count);
            for (int i = pts.Count - 1; i >= 0; i--)
            {
                while (upper.Count >= 2 && Cross(upper[upper.Count - 2], upper[upper.Count - 1], pts[i]) <= 0.0001f)
                {
                    upper.RemoveAt(upper.Count - 1);
                }
                upper.Add(pts[i]);
            }

            lower.RemoveAt(lower.Count - 1);
            upper.RemoveAt(upper.Count - 1);

            for (int i = 0; i < lower.Count; i++) outPolygon.Add(lower[i]);
            for (int i = 0; i < upper.Count; i++) outPolygon.Add(upper[i]);

            // 若所有点共线（凸包退化为 2 点），回退为 AABB 矩形
            if (outPolygon.Count < 3)
            {
                float minX = pts[0].X;
                float maxX = pts[0].X;
                float minZ = pts[0].Z;
                float maxZ = pts[0].Z;
                for (int i = 1; i < pts.Count; i++)
                {
                    if (pts[i].X < minX) minX = pts[i].X;
                    if (pts[i].X > maxX) maxX = pts[i].X;
                    if (pts[i].Z < minZ) minZ = pts[i].Z;
                    if (pts[i].Z > maxZ) maxZ = pts[i].Z;
                }
                List<FarmPoint2D> diag = new List<FarmPoint2D>(2);
                diag.Add(new FarmPoint2D(minX, minZ));
                diag.Add(new FarmPoint2D(maxX, maxZ));
                return BuildFencePolygon(diag, outPolygon);
            }

            return true;
        }

        public static bool IsPointInsidePolygon(
            IList<FarmPoint2D> polygon,
            float x,
            float z,
            float marginMeters = DefaultEdgeMarginMeters)
        {
            if (polygon == null || polygon.Count < 3)
            {
                return false;
            }

            FarmPoint2D p = new FarmPoint2D(x, z);
            // 1. 射线法判断是否在多边形内部
            bool inside = false;
            int n = polygon.Count;
            for (int i = 0, j = n - 1; i < n; j = i++)
            {
                FarmPoint2D a = polygon[i];
                FarmPoint2D b = polygon[j];
                bool intersect = ((a.Z > z) != (b.Z > z))
                    && (x < (b.X - a.X) * (z - a.Z) / ((b.Z - a.Z) == 0f ? 1e-6f : (b.Z - a.Z)) + a.X);
                if (intersect)
                {
                    inside = !inside;
                }
            }
            if (inside)
            {
                return true;
            }

            // 2. 边缘容差判定（避免紧贴围栏线的种植箱中心因 10~35cm 偏移被误判出界）
            if (marginMeters > 0.0001f)
            {
                float marginSq = marginMeters * marginMeters;
                for (int i = 0; i < n; i++)
                {
                    FarmPoint2D a = polygon[i];
                    FarmPoint2D b = polygon[(i + 1) % n];
                    if (PointToSegmentSqrDist(p, a, b) <= marginSq)
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        public static void ComputeBounds(
            IList<FarmPoint2D> polygon,
            FarmPoint2D includePoint,
            float paddingMeters,
            out float minX,
            out float maxX,
            out float minZ,
            out float maxZ)
        {
            minX = includePoint.X;
            maxX = includePoint.X;
            minZ = includePoint.Z;
            maxZ = includePoint.Z;

            if (polygon != null)
            {
                for (int i = 0; i < polygon.Count; i++)
                {
                    FarmPoint2D p = polygon[i];
                    if (p.X < minX) minX = p.X;
                    if (p.X > maxX) maxX = p.X;
                    if (p.Z < minZ) minZ = p.Z;
                    if (p.Z > maxZ) maxZ = p.Z;
                }
            }

            minX -= paddingMeters;
            maxX += paddingMeters;
            minZ -= paddingMeters;
            maxZ += paddingMeters;
        }

        private static int ComparePoints(FarmPoint2D a, FarmPoint2D b)
        {
            int cmp = a.X.CompareTo(b.X);
            return cmp != 0 ? cmp : a.Z.CompareTo(b.Z);
        }

        private static float Cross(FarmPoint2D o, FarmPoint2D a, FarmPoint2D b)
        {
            return (a.X - o.X) * (b.Z - o.Z) - (a.Z - o.Z) * (b.X - o.X);
        }

        private static float PointToSegmentSqrDist(FarmPoint2D p, FarmPoint2D a, FarmPoint2D b)
        {
            float abx = b.X - a.X;
            float abz = b.Z - a.Z;
            float lenSq = abx * abx + abz * abz;
            if (lenSq < 1e-6f)
            {
                return p.SqrDistanceTo(a);
            }
            float t = ((p.X - a.X) * abx + (p.Z - a.Z) * abz) / lenSq;
            if (t < 0f) t = 0f;
            else if (t > 1f) t = 1f;
            float projX = a.X + t * abx;
            float projZ = a.Z + t * abz;
            float dx = p.X - projX;
            float dz = p.Z - projZ;
            return dx * dx + dz * dz;
        }
    }
}
