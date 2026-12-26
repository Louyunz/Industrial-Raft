using System;
using System.Collections.Generic;
using System.Text;
using IndustrialRaft.Systems.Config;

namespace IndustrialRaft.Machines.Mining
{
    public enum ShallowMiningScreenHitKind
    {
        None = 0,
        FilterToggle = 1,
        SelectAll = 2,
        ClearAll = 3,
        StartStop = 4
    }

    public enum ShallowMiningStatus
    {
        Idle = 0,
        Scanning = 1,
        Harvesting = 2,
        NoTarget = 3,
        OutputFull = 4,
        NeedAnchor = 5,
        NoPower = 6
    }

    /// <summary>
    /// 浅海自动采矿平台纯逻辑（零 Unity 依赖，纳入 tests/ 单元测试）：
    /// - 管理 8 类原版水下真实采集目标的终端筛选掩码；
    /// - 维护 320×256 筛选终端屏幕坐标命中测试；
    /// - 驱动采掘周期、功耗计算与混装 FIFO 出料缓冲仓（容量 32）。
    /// </summary>
    public sealed class ShallowMiningLogic
    {
        public const int ScreenW = 320;
        public const int ScreenH = 256;

        private static ShallowMiningPlatformConfig Cfg
        {
            get
            {
                MachinesConfigRoot r = GameConfigStore.Machines;
                return (r != null && r.IsLoaded) ? r.ShallowMiningPlatform : null;
            }
        }

        public static float ActivePowerW { get { ShallowMiningPlatformConfig c = Cfg; return (c != null && c.ActivePowerW > 0f) ? c.ActivePowerW : 200f; } }
        public static float StandbyPowerW { get { ShallowMiningPlatformConfig c = Cfg; return (c != null && c.StandbyPowerW >= 0f) ? c.StandbyPowerW : 15f; } }
        public static float ScanRadiusMeters { get { ShallowMiningPlatformConfig c = Cfg; return (c != null && c.ScanRadiusMeters > 0f) ? c.ScanRadiusMeters : 36f; } }
        public static float HarvestDurationSeconds { get { ShallowMiningPlatformConfig c = Cfg; return (c != null && c.HarvestDurationSeconds > 0f) ? c.HarvestDurationSeconds : 3.2f; } }
        public static int MaxOutputBuffer { get { ShallowMiningPlatformConfig c = Cfg; return (c != null && c.MaxOutputBuffer > 0) ? c.MaxOutputBuffer : 32; } }

        public static readonly string[] FilterItemNames = new string[]
        {
            "MetalOre",
            "CopperOre",
            "Sand",
            "Clay",
            "Scrap",
            "Stone",
            "SeaVine",
            "Placeable_GiantClam"
        };

        public const uint AllFiltersMask = (1u << 8) - 1u;

        private readonly List<string> _outputQueue = new List<string>(MaxOutputBuffer);
        private uint _filterMask = AllFiltersMask;
        private bool _isMiningEnabled = true;
        private float _harvestProgressSeconds;
        private ShallowMiningStatus _lastStatus = ShallowMiningStatus.Idle;
        private readonly int[] _nearbyCounts = new int[8];

        public uint FilterMask
        {
            get { return _filterMask; }
        }

        public bool IsMiningEnabled
        {
            get { return _isMiningEnabled; }
            set { _isMiningEnabled = value; }
        }

        public ShallowMiningStatus LastStatus
        {
            get { return _lastStatus; }
            set { _lastStatus = value; }
        }

        public float HarvestProgress01
        {
            get
            {
                float r = _harvestProgressSeconds / HarvestDurationSeconds;
                if (r < 0f) return 0f;
                if (r > 1f) return 1f;
                return r;
            }
        }

        public float HarvestProgressSeconds
        {
            get { return _harvestProgressSeconds; }
            set
            {
                if (value < 0f) value = 0f;
                if (value > HarvestDurationSeconds) value = HarvestDurationSeconds;
                _harvestProgressSeconds = value;
            }
        }

        public int OutputCount
        {
            get { return _outputQueue.Count; }
        }

        public int RemainingOutputCapacity
        {
            get { return Math.Max(0, MaxOutputBuffer - _outputQueue.Count); }
        }

        public bool IsOutputFull
        {
            get { return _outputQueue.Count >= MaxOutputBuffer; }
        }

        public static int GetFilterIndex(string itemUniqueName)
        {
            if (string.IsNullOrEmpty(itemUniqueName))
            {
                return -1;
            }
            for (int i = 0; i < FilterItemNames.Length; i++)
            {
                if (string.Equals(FilterItemNames[i], itemUniqueName, StringComparison.OrdinalIgnoreCase))
                {
                    return i;
                }
            }
            return -1;
        }

        public bool IsFilterEnabled(int slotIndex)
        {
            if (slotIndex < 0 || slotIndex >= FilterItemNames.Length)
            {
                return false;
            }
            return (_filterMask & (1u << slotIndex)) != 0u;
        }

        public bool IsItemAllowed(string itemUniqueName)
        {
            int idx = GetFilterIndex(itemUniqueName);
            if (idx < 0)
            {
                return false;
            }
            return IsFilterEnabled(idx);
        }

        public void ToggleFilter(int slotIndex)
        {
            if (slotIndex < 0 || slotIndex >= FilterItemNames.Length)
            {
                return;
            }
            _filterMask ^= (1u << slotIndex);
        }

        public void SetFilterMask(uint mask)
        {
            _filterMask = mask & AllFiltersMask;
        }

        public void SelectAllFilters()
        {
            _filterMask = AllFiltersMask;
        }

        public void ClearAllFilters()
        {
            _filterMask = 0u;
        }

        public int GetNearbyCount(int slotIndex)
        {
            if (slotIndex < 0 || slotIndex >= _nearbyCounts.Length)
            {
                return 0;
            }
            return _nearbyCounts[slotIndex];
        }

        public int GetTotalMatchingNearbyCount()
        {
            int sum = 0;
            for (int i = 0; i < _nearbyCounts.Length; i++)
            {
                if (IsFilterEnabled(i))
                {
                    sum += _nearbyCounts[i];
                }
            }
            return sum;
        }

        public void SetNearbyCounts(int[] counts)
        {
            for (int i = 0; i < _nearbyCounts.Length; i++)
            {
                _nearbyCounts[i] = (counts != null && i < counts.Length && counts[i] > 0) ? counts[i] : 0;
            }
        }

        public float ComputeDemandPowerW(bool isPlaced, bool switchOn)
        {
            if (!isPlaced || !switchOn)
            {
                return 0f;
            }
            if (_lastStatus == ShallowMiningStatus.Harvesting)
            {
                return ActivePowerW;
            }
            return StandbyPowerW;
        }

        public bool StepHarvest(float dt, bool powered, bool anchored, bool hasMatchingTarget)
        {
            if (dt < 0f) dt = 0f;
            if (!powered)
            {
                _lastStatus = ShallowMiningStatus.NoPower;
                _harvestProgressSeconds = 0f;
                return false;
            }
            if (!_isMiningEnabled)
            {
                _lastStatus = ShallowMiningStatus.Idle;
                _harvestProgressSeconds = 0f;
                return false;
            }
            if (!anchored)
            {
                _lastStatus = ShallowMiningStatus.NeedAnchor;
                _harvestProgressSeconds = 0f;
                return false;
            }
            if (IsOutputFull)
            {
                _lastStatus = ShallowMiningStatus.OutputFull;
                _harvestProgressSeconds = 0f;
                return false;
            }
            if (!hasMatchingTarget)
            {
                _lastStatus = ShallowMiningStatus.NoTarget;
                _harvestProgressSeconds = 0f;
                return false;
            }

            _lastStatus = ShallowMiningStatus.Harvesting;
            _harvestProgressSeconds += dt;
            if (_harvestProgressSeconds >= HarvestDurationSeconds)
            {
                _harvestProgressSeconds = 0f;
                return true;
            }
            return false;
        }

        public int TryEnqueueHarvested(string itemUniqueName, int amount)
        {
            if (string.IsNullOrEmpty(itemUniqueName) || amount <= 0)
            {
                return 0;
            }
            int added = 0;
            while (added < amount && _outputQueue.Count < MaxOutputBuffer)
            {
                _outputQueue.Add(itemUniqueName);
                added++;
            }
            return added;
        }

        public bool TryDequeueOutput(out string itemUniqueName)
        {
            if (_outputQueue.Count == 0)
            {
                itemUniqueName = string.Empty;
                return false;
            }
            itemUniqueName = _outputQueue[0];
            _outputQueue.RemoveAt(0);
            return true;
        }

        public string PeekOutputItem()
        {
            return _outputQueue.Count > 0 ? _outputQueue[0] : string.Empty;
        }

        public int PeekFrontSameItemCount()
        {
            if (_outputQueue.Count == 0)
            {
                return 0;
            }
            string first = _outputQueue[0];
            int count = 1;
            for (int i = 1; i < _outputQueue.Count; i++)
            {
                if (string.Equals(_outputQueue[i], first, StringComparison.OrdinalIgnoreCase))
                {
                    count++;
                }
                else
                {
                    break;
                }
            }
            return count;
        }

        public string SerializeOutputBuffer()
        {
            if (_outputQueue.Count == 0)
            {
                return string.Empty;
            }
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < _outputQueue.Count; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append(_outputQueue[i]);
            }
            return sb.ToString();
        }

        public void DeserializeOutputBuffer(string raw)
        {
            _outputQueue.Clear();
            if (string.IsNullOrEmpty(raw))
            {
                return;
            }
            string[] parts = raw.Split(',');
            for (int i = 0; i < parts.Length && _outputQueue.Count < MaxOutputBuffer; i++)
            {
                string item = parts[i].Trim();
                if (!string.IsNullOrEmpty(item))
                {
                    _outputQueue.Add(item);
                }
            }
        }

        // =========================================================================
        // 320×256 筛选终端屏幕布局与点击命中测试（左下角为 (0,0)）
        // =========================================================================

        public static void GetFilterCellRect(int slotIndex, out int x, out int y, out int w, out int h)
        {
            int col = slotIndex % 2;
            int row = slotIndex / 2; // 0..3 from top to bottom
            w = 146;
            h = 30;
            x = col == 0 ? 10 : 164;
            y = 186 - row * 34;
        }

        public static void GetSelectAllButtonRect(out int x, out int y, out int w, out int h)
        {
            x = 10;
            y = 48;
            w = 88;
            h = 26;
        }

        public static void GetClearAllButtonRect(out int x, out int y, out int w, out int h)
        {
            x = 104;
            y = 48;
            w = 88;
            h = 26;
        }

        public static void GetStartStopButtonRect(out int x, out int y, out int w, out int h)
        {
            x = 200;
            y = 48;
            w = 110;
            h = 26;
        }

        public bool TryHitTestScreen(float normX, float normY, out ShallowMiningScreenHitKind hitKind, out int hitSlot)
        {
            hitKind = ShallowMiningScreenHitKind.None;
            hitSlot = -1;
            if (normX < 0f || normX > 1f || normY < 0f || normY > 1f)
            {
                return false;
            }

            int px = (int)(normX * ScreenW);
            int py = (int)(normY * ScreenH);

            int bx, by, bw, bh;
            GetSelectAllButtonRect(out bx, out by, out bw, out bh);
            if (HitRect(px, py, bx, by, bw, bh))
            {
                hitKind = ShallowMiningScreenHitKind.SelectAll;
                return true;
            }

            GetClearAllButtonRect(out bx, out by, out bw, out bh);
            if (HitRect(px, py, bx, by, bw, bh))
            {
                hitKind = ShallowMiningScreenHitKind.ClearAll;
                return true;
            }

            GetStartStopButtonRect(out bx, out by, out bw, out bh);
            if (HitRect(px, py, bx, by, bw, bh))
            {
                hitKind = ShallowMiningScreenHitKind.StartStop;
                return true;
            }

            for (int i = 0; i < FilterItemNames.Length; i++)
            {
                GetFilterCellRect(i, out bx, out by, out bw, out bh);
                if (HitRect(px, py, bx, by, bw, bh))
                {
                    hitKind = ShallowMiningScreenHitKind.FilterToggle;
                    hitSlot = i;
                    return true;
                }
            }

            return false;
        }

        private static bool HitRect(int px, int py, int x, int y, int w, int h)
        {
            return px >= x && px < (x + w) && py >= y && py < (y + h);
        }
    }
}
