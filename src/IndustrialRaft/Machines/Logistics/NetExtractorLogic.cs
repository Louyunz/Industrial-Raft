using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using IndustrialRaft.Systems.Config;

namespace IndustrialRaft.Machines.Logistics
{
    /// <summary>
    /// 收集网自动抽料器纯逻辑层（零 Unity 依赖）：
    /// - 覆盖抽料器后方 -Z 1.5m 处及左右相邻共 (2 * halfWidth + 1) 格（默认 1×3 = 3 张收集网）；
    /// - 维护 16 格 FIFO 缓冲、单物品过滤、木桶背压阈值（剩余空位 >= 6 才拆解木桶）、1x/2x 调速与功率计算。
    /// </summary>
    public sealed class NetExtractorLogic
    {
        public const float FoundationCellSize = 1.5f;
        public const float CoverageTolerance = 0.72f;

        private readonly List<int> _buffer = new List<int>();
        private int _filterItemIndex;
        private int _speedTier = 1;
        private float _extractCooldown;

        public int FilterItemIndex { get { return _filterItemIndex; } }
        public int SpeedTier { get { return _speedTier; } }
        public int BufferCount { get { return _buffer.Count; } }

        public int BufferCapacity
        {
            get
            {
                NetExtractorConfig cfg = GameConfigStore.GetNetExtractorConfig();
                return cfg != null && cfg.BufferCapacity > 0 ? cfg.BufferCapacity : 16;
            }
        }

        public int BarrelMinFreeSlots
        {
            get
            {
                NetExtractorConfig cfg = GameConfigStore.GetNetExtractorConfig();
                return cfg != null && cfg.BarrelMinFreeSlots > 0 ? cfg.BarrelMinFreeSlots : 6;
            }
        }

        public int FreeSlots
        {
            get
            {
                int free = BufferCapacity - _buffer.Count;
                return free > 0 ? free : 0;
            }
        }

        public float ExtractIntervalSeconds
        {
            get
            {
                NetExtractorConfig cfg = GameConfigStore.GetNetExtractorConfig();
                if (cfg != null)
                {
                    if (_speedTier >= 2 && cfg.Interval2xSec > 0f) return cfg.Interval2xSec;
                    if (cfg.Interval1xSec > 0f) return cfg.Interval1xSec;
                }
                return _speedTier >= 2 ? 0.60f : 1.20f;
            }
        }

        public static bool IsCollectorInCoverage(
            float localX,
            float localY,
            float localZ,
            float rearOffsetMeters,
            int halfWidthCells)
        {
            if (Math.Abs(localY) > 1.35f)
            {
                return false;
            }
            float targetZ = -Math.Abs(rearOffsetMeters > 0f ? rearOffsetMeters : FoundationCellSize);
            if (Math.Abs(localZ - targetZ) > CoverageTolerance)
            {
                return false;
            }
            float maxAbsX = (halfWidthCells >= 0 ? halfWidthCells : 1) * FoundationCellSize + CoverageTolerance;
            return Math.Abs(localX) <= maxAbsX;
        }

        public bool IsCollectorInConfiguredCoverage(float localX, float localY, float localZ)
        {
            NetExtractorConfig cfg = GameConfigStore.GetNetExtractorConfig();
            float rearOffset = cfg != null && cfg.RearOffsetMeters > 0f ? cfg.RearOffsetMeters : FoundationCellSize;
            int halfWidth = cfg != null && cfg.CoverageHalfWidthCells >= 0 ? cfg.CoverageHalfWidthCells : 1;
            return IsCollectorInCoverage(localX, localY, localZ, rearOffset, halfWidth);
        }

        public bool CanExtractBarrel()
        {
            if (_filterItemIndex > 0)
            {
                return false;
            }
            return FreeSlots >= BarrelMinFreeSlots;
        }

        public bool MatchesFilter(int itemIndex)
        {
            if (itemIndex <= 0)
            {
                return false;
            }
            return _filterItemIndex <= 0 || _filterItemIndex == itemIndex;
        }

        public void SetFilter(int itemIndex)
        {
            _filterItemIndex = itemIndex > 0 ? itemIndex : 0;
        }

        public int CycleSpeedTier()
        {
            _speedTier = _speedTier >= 2 ? 1 : 2;
            return _speedTier;
        }

        public bool TryEnqueueItem(int itemIndex)
        {
            if (itemIndex <= 0 || _buffer.Count >= BufferCapacity)
            {
                return false;
            }
            _buffer.Add(itemIndex);
            return true;
        }

        public int PeekOutputItem()
        {
            return _buffer.Count > 0 ? _buffer[0] : 0;
        }

        public int TryDequeueOutput(out int itemIndex)
        {
            if (_buffer.Count <= 0)
            {
                itemIndex = 0;
                return 0;
            }
            itemIndex = _buffer[0];
            _buffer.RemoveAt(0);
            return 1;
        }

        public bool TickCooldown(float dt)
        {
            if (dt <= 0f)
            {
                return false;
            }
            _extractCooldown -= dt;
            if (_extractCooldown <= 0f)
            {
                _extractCooldown = ExtractIntervalSeconds;
                return true;
            }
            return false;
        }

        public float ComputeDemandPowerW(bool isPlaced, bool switchOn, bool hasAvailableWork)
        {
            if (!isPlaced || !switchOn)
            {
                return 0f;
            }
            NetExtractorConfig cfg = GameConfigStore.GetNetExtractorConfig();
            if (cfg == null)
            {
                return 0f;
            }
            return hasAvailableWork ? cfg.ActivePowerW : cfg.StandbyPowerW;
        }

        public void WriteState(Dictionary<string, string> data)
        {
            if (data == null)
            {
                return;
            }
            data["flt"] = _filterItemIndex.ToString(CultureInfo.InvariantCulture);
            data["spd"] = _speedTier.ToString(CultureInfo.InvariantCulture);
            if (_buffer.Count > 0)
            {
                StringBuilder sb = new StringBuilder();
                for (int i = 0; i < _buffer.Count; i++)
                {
                    if (i > 0) sb.Append(',');
                    sb.Append(_buffer[i].ToString(CultureInfo.InvariantCulture));
                }
                data["buf"] = sb.ToString();
            }
            else
            {
                data["buf"] = string.Empty;
            }
        }

        public void ApplyState(Dictionary<string, string> data)
        {
            if (data == null)
            {
                return;
            }
            string raw;
            int val;
            if (data.TryGetValue("flt", out raw) && int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out val))
            {
                _filterItemIndex = val > 0 ? val : 0;
            }
            if (data.TryGetValue("spd", out raw) && int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out val))
            {
                _speedTier = val >= 2 ? 2 : 1;
            }
            _buffer.Clear();
            if (data.TryGetValue("buf", out raw) && !string.IsNullOrEmpty(raw))
            {
                string[] parts = raw.Split(',');
                int cap = BufferCapacity;
                for (int i = 0; i < parts.Length && _buffer.Count < cap; i++)
                {
                    int idx;
                    if (int.TryParse(parts[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out idx) && idx > 0)
                    {
                        _buffer.Add(idx);
                    }
                }
            }
        }
    }
}
