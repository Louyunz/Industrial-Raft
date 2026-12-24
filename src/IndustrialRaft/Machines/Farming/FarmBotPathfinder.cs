using System;
using System.Collections.Generic;

namespace IndustrialRaft.Machines.Farming
{
    public struct FarmGridCell : IEquatable<FarmGridCell>
    {
        public int X;
        public int Z;

        public FarmGridCell(int x, int z)
        {
            X = x;
            Z = z;
        }

        public bool Equals(FarmGridCell other)
        {
            return X == other.X && Z == other.Z;
        }

        public override bool Equals(object obj)
        {
            return obj is FarmGridCell && Equals((FarmGridCell)obj);
        }

        public override int GetHashCode()
        {
            return (X * 73856093) ^ (Z * 19349663);
        }
    }

    /// <summary>
    /// Raft 本地 2D 半格栅格地图（默认 0.75m，与原版 1.5m 地基严格对齐，零 Unity 依赖）。
    /// </summary>
    public sealed class FarmGridMap
    {
        public const float DefaultCellSizeMeters = 0.75f;

        private readonly float _originX;
        private readonly float _originZ;
        private readonly float _cellSize;
        private readonly int _width;
        private readonly int _height;
        private readonly bool[] _walkable;

        public FarmGridMap(float minX, float minZ, float maxX, float maxZ, float cellSize = DefaultCellSizeMeters)
        {
            _cellSize = cellSize > 0.1f ? cellSize : DefaultCellSizeMeters;
            _originX = (float)Math.Floor(minX / _cellSize) * _cellSize;
            _originZ = (float)Math.Floor(minZ / _cellSize) * _cellSize;
            int w = (int)Math.Ceiling((maxX - _originX) / _cellSize) + 1;
            int h = (int)Math.Ceiling((maxZ - _originZ) / _cellSize) + 1;
            _width = Math.Max(2, Math.Min(96, w));
            _height = Math.Max(2, Math.Min(96, h));
            _walkable = new bool[_width * _height];
        }

        public float CellSize { get { return _cellSize; } }
        public int Width { get { return _width; } }
        public int Height { get { return _height; } }

        public bool InBounds(int gx, int gz)
        {
            return gx >= 0 && gx < _width && gz >= 0 && gz < _height;
        }

        public bool IsWalkable(int gx, int gz)
        {
            return InBounds(gx, gz) && _walkable[gz * _width + gx];
        }

        public void SetWalkable(int gx, int gz, bool walkable)
        {
            if (InBounds(gx, gz))
            {
                _walkable[gz * _width + gx] = walkable;
            }
        }

        public FarmGridCell PointToCell(float x, float z)
        {
            int gx = (int)Math.Floor((x - _originX) / _cellSize);
            int gz = (int)Math.Floor((z - _originZ) / _cellSize);
            if (gx < 0) gx = 0;
            else if (gx >= _width) gx = _width - 1;
            if (gz < 0) gz = 0;
            else if (gz >= _height) gz = _height - 1;
            return new FarmGridCell(gx, gz);
        }

        public FarmPoint2D CellToCenter(int gx, int gz)
        {
            return new FarmPoint2D(
                _originX + (gx + 0.5f) * _cellSize,
                _originZ + (gz + 0.5f) * _cellSize);
        }
    }

    /// <summary>
    /// 零 Unity 依赖的 8 方向 Octile A* 寻路器 + 拐角防切角 + 视线拉直路径抽稀。
    /// </summary>
    public static class FarmBotPathfinder
    {
        private static readonly int[] DirX = { 1, -1, 0, 0, 1, 1, -1, -1 };
        private static readonly int[] DirZ = { 0, 0, 1, -1, 1, -1, 1, -1 };
        private static readonly float[] DirCost = { 1f, 1f, 1f, 1f, 1.41421356f, 1.41421356f, 1.41421356f, 1.41421356f };

        /// <summary>
        /// 为目标种植箱寻找周围最近的可通行停靠格（停在箱边作业，不穿模踩进作物）。
        /// </summary>
        public static bool TryFindApproachCell(
            FarmGridMap grid,
            FarmPoint2D plotCenter,
            FarmPoint2D botPos,
            float maxApproachRadiusMeters,
            out FarmGridCell bestCell)
        {
            bestCell = default(FarmGridCell);
            if (grid == null)
            {
                return false;
            }

            FarmGridCell centerCell = grid.PointToCell(plotCenter.X, plotCenter.Z);
            int searchSteps = Math.Max(2, (int)Math.Ceiling(maxApproachRadiusMeters / grid.CellSize));
            float maxRadSq = maxApproachRadiusMeters * maxApproachRadiusMeters;

            bool found = false;
            float bestScore = float.MaxValue;

            for (int dz = -searchSteps; dz <= searchSteps; dz++)
            {
                for (int dx = -searchSteps; dx <= searchSteps; dx++)
                {
                    int gx = centerCell.X + dx;
                    int gz = centerCell.Z + dz;
                    if (!grid.IsWalkable(gx, gz))
                    {
                        continue;
                    }
                    FarmPoint2D cellPos = grid.CellToCenter(gx, gz);
                    float plotDistSq = cellPos.SqrDistanceTo(plotCenter);
                    if (plotDistSq > maxRadSq)
                    {
                        continue;
                    }
                    // 优先靠近种植箱同时尽量靠近机器人当前位置
                    float score = (float)Math.Sqrt(plotDistSq) * 1.4f + cellPos.DistanceTo(botPos) * 0.35f;
                    if (score < bestScore)
                    {
                        bestScore = score;
                        bestCell = new FarmGridCell(gx, gz);
                        found = true;
                    }
                }
            }
            return found;
        }

        public static bool FindPath(
            FarmGridMap grid,
            FarmGridCell start,
            FarmGridCell goal,
            List<FarmPoint2D> outWaypoints,
            int maxExpansions = 2048)
        {
            if (outWaypoints == null)
            {
                return false;
            }
            outWaypoints.Clear();
            if (grid == null || !grid.InBounds(start.X, start.Z) || !grid.InBounds(goal.X, goal.Z))
            {
                return false;
            }
            if (!grid.IsWalkable(goal.X, goal.Z))
            {
                return false;
            }
            if (start.Equals(goal))
            {
                outWaypoints.Add(grid.CellToCenter(goal.X, goal.Z));
                return true;
            }

            int total = grid.Width * grid.Height;
            int startIdx = start.Z * grid.Width + start.X;
            int goalIdx = goal.Z * grid.Width + goal.X;

            float[] gScore = new float[total];
            float[] fScore = new float[total];
            int[] cameFrom = new int[total];
            byte[] state = new byte[total]; // 0=unvisited, 1=open, 2=closed

            for (int i = 0; i < total; i++)
            {
                gScore[i] = float.MaxValue;
                fScore[i] = float.MaxValue;
                cameFrom[i] = -1;
            }

            List<int> open = new List<int>(64);
            gScore[startIdx] = 0f;
            fScore[startIdx] = OctileHeuristic(start.X, start.Z, goal.X, goal.Z);
            state[startIdx] = 1;
            open.Add(startIdx);

            int expansions = 0;
            bool reached = false;

            while (open.Count > 0 && expansions < maxExpansions)
            {
                int bestPos = 0;
                int current = open[0];
                float bestF = fScore[current];
                for (int i = 1; i < open.Count; i++)
                {
                    int cand = open[i];
                    if (fScore[cand] < bestF)
                    {
                        bestF = fScore[cand];
                        current = cand;
                        bestPos = i;
                    }
                }

                open[bestPos] = open[open.Count - 1];
                open.RemoveAt(open.Count - 1);
                state[current] = 2;
                expansions++;

                if (current == goalIdx)
                {
                    reached = true;
                    break;
                }

                int cx = current % grid.Width;
                int cz = current / grid.Width;

                for (int d = 0; d < 8; d++)
                {
                    int nx = cx + DirX[d];
                    int nz = cz + DirZ[d];
                    if (!grid.IsWalkable(nx, nz))
                    {
                        continue;
                    }
                    // 对角步防切角：两侧正交格均需可通行
                    if (d >= 4 && (!grid.IsWalkable(cx + DirX[d], cz) || !grid.IsWalkable(cx, cz + DirZ[d])))
                    {
                        continue;
                    }

                    int nIdx = nz * grid.Width + nx;
                    if (state[nIdx] == 2)
                    {
                        continue;
                    }

                    float tentativeG = gScore[current] + DirCost[d];
                    if (tentativeG < gScore[nIdx])
                    {
                        cameFrom[nIdx] = current;
                        gScore[nIdx] = tentativeG;
                        fScore[nIdx] = tentativeG + OctileHeuristic(nx, nz, goal.X, goal.Z);
                        if (state[nIdx] != 1)
                        {
                            state[nIdx] = 1;
                            open.Add(nIdx);
                        }
                    }
                }
            }

            if (!reached)
            {
                return false;
            }

            List<FarmGridCell> rawCells = new List<FarmGridCell>(32);
            int cur = goalIdx;
            while (cur != -1)
            {
                rawCells.Add(new FarmGridCell(cur % grid.Width, cur / grid.Width));
                if (cur == startIdx)
                {
                    break;
                }
                cur = cameFrom[cur];
            }
            rawCells.Reverse();

            // 视线拉直抽稀，消除锯齿抖动
            int anchor = 0;
            while (anchor < rawCells.Count - 1)
            {
                int furthest = anchor + 1;
                for (int probe = rawCells.Count - 1; probe > anchor + 1; probe--)
                {
                    if (HasLineOfSight(grid, rawCells[anchor], rawCells[probe]))
                    {
                        furthest = probe;
                        break;
                    }
                }
                FarmGridCell wp = rawCells[furthest];
                outWaypoints.Add(grid.CellToCenter(wp.X, wp.Z));
                anchor = furthest;
            }

            return outWaypoints.Count > 0;
        }

        private static float OctileHeuristic(int ax, int az, int bx, int bz)
        {
            int dx = Math.Abs(ax - bx);
            int dz = Math.Abs(az - bz);
            int min = dx < dz ? dx : dz;
            int max = dx > dz ? dx : dz;
            return (max - min) + 1.41421356f * min;
        }

        private static bool HasLineOfSight(FarmGridMap grid, FarmGridCell a, FarmGridCell b)
        {
            int x0 = a.X;
            int z0 = a.Z;
            int x1 = b.X;
            int z1 = b.Z;

            int dx = Math.Abs(x1 - x0);
            int dz = Math.Abs(z1 - z0);
            int sx = x0 < x1 ? 1 : -1;
            int sz = z0 < z1 ? 1 : -1;
            int err = dx - dz;

            while (true)
            {
                if (!grid.IsWalkable(x0, z0))
                {
                    return false;
                }
                if (x0 == x1 && z0 == z1)
                {
                    return true;
                }
                int e2 = err * 2;
                int nextX = x0;
                int nextZ = z0;
                if (e2 > -dz)
                {
                    err -= dz;
                    nextX += sx;
                }
                if (e2 < dx)
                {
                    err += dx;
                    nextZ += sz;
                }
                // 对角穿格同时检查两个相邻格
                if (nextX != x0 && nextZ != z0)
                {
                    if (!grid.IsWalkable(nextX, z0) || !grid.IsWalkable(x0, nextZ))
                    {
                        return false;
                    }
                }
                x0 = nextX;
                z0 = nextZ;
            }
        }
    }
}
