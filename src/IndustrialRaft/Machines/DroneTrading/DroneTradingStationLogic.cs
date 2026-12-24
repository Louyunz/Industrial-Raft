using System;
using System.Collections.Generic;
using IndustrialRaft.Systems.Config;

namespace IndustrialRaft.Machines.DroneTrading
{
    public enum DroneTradingStatus
    {
        SwitchOff = 0,
        GridTripped = 1,
        NoPower = 2,
        Idle = 3,
        Flying = 4,
        NeedCurrency = 5,
        OutputFull = 6,
        OutputMismatch = 7
    }

    public struct DroneTradingTickResult
    {
        public bool LaunchedFlight;
        public bool DeliveredCargo;
        public string DeliveredItemName;
        public int DeliveredCount;
        public DroneTradingStatus Status;
    }

    /// <summary>
    /// 无人机交易站纯逻辑核心（零 Unity 依赖，纳入 tests/ 单元测试）：
    /// 1. 交易货币（默认原版 Trashcube）与商品清单完全由 assets/config/drone_trading.json 驱动；
    /// 2. 通电开机且满足垃圾块数量与货舱空间时自动扣除垃圾块并派遣无人机执行往返兑换；
    /// 3. 飞行途中若断电/关机/跳闸则安全暂停计时，恢复供电后继续完成交付，绝不吞单；
    /// 4. 提供 320×256 终端屏列表几何与点击命中测试（前后端共用同一套像素坐标）。
    /// </summary>
    public sealed class DroneTradingStationLogic
    {
        public const int ScreenW = 320;
        public const int ScreenH = 256;
        public const int ListTopMargin = 42;
        public const int ListBottomMargin = 54;
        public const int VisibleRows = 6;
        public const int RowHeight = 25;

        private readonly DroneTradingConfigRoot _overrideConfig;

        private int _currencyCount;
        private string _selectedOfferId = string.Empty;
        private bool _isFlightActive;
        private string _activeOfferId = string.Empty;
        private float _flightElapsedSeconds;
        private float _flightDurationSeconds;
        private string _outputItemName = string.Empty;
        private int _outputCount;
        private DroneTradingStatus _lastStatus = DroneTradingStatus.Idle;

        public DroneTradingStationLogic()
            : this(null)
        {
        }

        public DroneTradingStationLogic(DroneTradingConfigRoot overrideConfig)
        {
            _overrideConfig = overrideConfig;
            EnsureValidSelection();
        }

        public DroneTradingConfigRoot Config
        {
            get
            {
                return _overrideConfig != null ? _overrideConfig : GameConfigStore.GetDroneTradingConfig();
            }
        }

        public string CurrencyItemName
        {
            get
            {
                DroneTradingConfigRoot cfg = Config;
                return cfg != null && !string.IsNullOrEmpty(cfg.CurrencyItem) ? cfg.CurrencyItem : string.Empty;
            }
        }

        public int MaxCurrencyBuffer
        {
            get
            {
                DroneTradingConfigRoot cfg = Config;
                return cfg != null && cfg.MaxCurrencyBuffer > 0 ? cfg.MaxCurrencyBuffer : 0;
            }
        }

        public int MaxOutputBuffer
        {
            get
            {
                DroneTradingConfigRoot cfg = Config;
                return cfg != null && cfg.MaxOutputBuffer > 0 ? cfg.MaxOutputBuffer : 0;
            }
        }

        public float ActivePowerW
        {
            get
            {
                DroneTradingConfigRoot cfg = Config;
                return cfg != null && cfg.ActivePowerW > 0f ? cfg.ActivePowerW : 0f;
            }
        }

        public float StandbyPowerW
        {
            get
            {
                DroneTradingConfigRoot cfg = Config;
                return cfg != null && cfg.StandbyPowerW >= 0f ? cfg.StandbyPowerW : 0f;
            }
        }

        public int CurrencyCount { get { return _currencyCount; } }
        public string SelectedOfferId { get { EnsureValidSelection(); return _selectedOfferId; } }
        public bool IsFlightActive { get { return _isFlightActive; } }
        public string ActiveOfferId { get { return _activeOfferId; } }
        public float FlightElapsedSeconds { get { return _flightElapsedSeconds; } }
        public float FlightDurationSeconds { get { return _flightDurationSeconds; } }
        public string OutputItemName { get { return _outputItemName; } }
        public int OutputCount { get { return _outputCount; } }
        public DroneTradingStatus LastStatus { get { return _lastStatus; } }

        public float FlightProgress01
        {
            get
            {
                if (!_isFlightActive || _flightDurationSeconds <= 0.0001f)
                {
                    return 0f;
                }
                float p = _flightElapsedSeconds / _flightDurationSeconds;
                if (p < 0f) return 0f;
                if (p > 1f) return 1f;
                return p;
            }
        }

        public int OfferCount
        {
            get
            {
                DroneTradingConfigRoot cfg = Config;
                return cfg != null && cfg.Offers != null ? cfg.Offers.Count : 0;
            }
        }

        public DroneTradeOfferConfig GetOfferAt(int index)
        {
            DroneTradingConfigRoot cfg = Config;
            if (cfg == null || cfg.Offers == null || index < 0 || index >= cfg.Offers.Count)
            {
                return null;
            }
            return cfg.Offers[index];
        }

        public int IndexOfOffer(string offerId)
        {
            DroneTradingConfigRoot cfg = Config;
            if (cfg == null || cfg.Offers == null || string.IsNullOrEmpty(offerId))
            {
                return -1;
            }
            for (int i = 0; i < cfg.Offers.Count; i++)
            {
                if (string.Equals(cfg.Offers[i].Id, offerId, StringComparison.OrdinalIgnoreCase))
                {
                    return i;
                }
            }
            return -1;
        }

        public bool TryGetOffer(string offerId, out DroneTradeOfferConfig offer)
        {
            int idx = IndexOfOffer(offerId);
            if (idx >= 0)
            {
                offer = GetOfferAt(idx);
                return offer != null;
            }
            offer = null;
            return false;
        }

        public DroneTradeOfferConfig GetSelectedOffer()
        {
            EnsureValidSelection();
            DroneTradeOfferConfig offer;
            return TryGetOffer(_selectedOfferId, out offer) ? offer : null;
        }

        public void EnsureValidSelection()
        {
            DroneTradingConfigRoot cfg = Config;
            if (cfg == null || cfg.Offers == null || cfg.Offers.Count == 0)
            {
                return;
            }
            if (IndexOfOffer(_selectedOfferId) < 0)
            {
                _selectedOfferId = cfg.Offers[0].Id;
            }
        }

        public bool SelectOffer(string offerId)
        {
            DroneTradeOfferConfig offer;
            if (!TryGetOffer(offerId, out offer))
            {
                return false;
            }
            _selectedOfferId = offer.Id;
            return true;
        }

        public string StepOffer(int delta)
        {
            int count = OfferCount;
            if (count <= 0)
            {
                return _selectedOfferId;
            }
            EnsureValidSelection();
            int cur = IndexOfOffer(_selectedOfferId);
            if (cur < 0) cur = 0;
            int next = (cur + delta) % count;
            if (next < 0) next += count;
            DroneTradeOfferConfig offer = GetOfferAt(next);
            if (offer != null)
            {
                _selectedOfferId = offer.Id;
            }
            return _selectedOfferId;
        }

        public bool IsCurrencyItem(string itemUniqueName)
        {
            string cur = CurrencyItemName;
            return !string.IsNullOrEmpty(cur)
                && !string.IsNullOrEmpty(itemUniqueName)
                && string.Equals(cur, itemUniqueName, StringComparison.OrdinalIgnoreCase);
        }

        public bool CanAcceptCurrency(string itemUniqueName, int count)
        {
            if (count <= 0 || !IsCurrencyItem(itemUniqueName))
            {
                return false;
            }
            int maxBuf = MaxCurrencyBuffer;
            return maxBuf > 0 && _currencyCount + count <= maxBuf;
        }

        public int TryInsertCurrency(string itemUniqueName, int maxCount)
        {
            if (maxCount <= 0 || !IsCurrencyItem(itemUniqueName))
            {
                return 0;
            }
            int maxBuf = MaxCurrencyBuffer;
            int space = maxBuf - _currencyCount;
            if (space <= 0)
            {
                return 0;
            }
            int add = space < maxCount ? space : maxCount;
            _currencyCount += add;
            return add;
        }

        public int TryTakeCurrency(int maxCount)
        {
            if (maxCount <= 0 || _currencyCount <= 0)
            {
                return 0;
            }
            int take = maxCount < _currencyCount ? maxCount : _currencyCount;
            _currencyCount -= take;
            return take;
        }

        public int TryTakeOutput(int maxCount, out string itemUniqueName)
        {
            itemUniqueName = string.Empty;
            if (maxCount <= 0 || _outputCount <= 0 || string.IsNullOrEmpty(_outputItemName))
            {
                return 0;
            }
            itemUniqueName = _outputItemName;
            int take = maxCount < _outputCount ? maxCount : _outputCount;
            _outputCount -= take;
            if (_outputCount <= 0)
            {
                _outputCount = 0;
                _outputItemName = string.Empty;
            }
            return take;
        }

        public float ComputeDemandPowerW(bool isPlaced, bool switchOn)
        {
            if (!isPlaced || !switchOn)
            {
                return 0f;
            }
            if (_isFlightActive)
            {
                return ActivePowerW;
            }
            return CanStartSelectedFlight() ? ActivePowerW : StandbyPowerW;
        }

        public bool CanStartSelectedFlight()
        {
            DroneTradeOfferConfig offer = GetSelectedOffer();
            if (offer == null || _isFlightActive)
            {
                return false;
            }
            if (_currencyCount < offer.CostCubes)
            {
                return false;
            }
            return CanDeliverReward(offer.RewardItem, offer.RewardCount);
        }

        private bool CanDeliverReward(string rewardItem, int rewardCount)
        {
            int maxOut = MaxOutputBuffer;
            if (maxOut <= 0 || string.IsNullOrEmpty(rewardItem) || rewardCount <= 0)
            {
                return false;
            }
            if (_outputCount > 0 && !string.Equals(_outputItemName, rewardItem, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
            return _outputCount + rewardCount <= maxOut;
        }

        public DroneTradingTickResult Tick(float dt, bool switchOn, bool isGridPowered, bool isGridTripped)
        {
            EnsureValidSelection();
            DroneTradingTickResult res = new DroneTradingTickResult();

            if (!switchOn)
            {
                _lastStatus = DroneTradingStatus.SwitchOff;
                res.Status = _lastStatus;
                return res;
            }
            if (isGridTripped)
            {
                _lastStatus = DroneTradingStatus.GridTripped;
                res.Status = _lastStatus;
                return res;
            }
            if (!isGridPowered)
            {
                _lastStatus = DroneTradingStatus.NoPower;
                res.Status = _lastStatus;
                return res;
            }

            // 1. 若无人机未出动，尝试按当前选中商品自动派遣
            if (!_isFlightActive)
            {
                DroneTradeOfferConfig selected = GetSelectedOffer();
                if (selected == null)
                {
                    _lastStatus = DroneTradingStatus.Idle;
                    res.Status = _lastStatus;
                    return res;
                }
                if (_outputCount > 0 && !string.Equals(_outputItemName, selected.RewardItem, StringComparison.OrdinalIgnoreCase))
                {
                    _lastStatus = DroneTradingStatus.OutputMismatch;
                    res.Status = _lastStatus;
                    return res;
                }
                if (_outputCount + selected.RewardCount > MaxOutputBuffer)
                {
                    _lastStatus = DroneTradingStatus.OutputFull;
                    res.Status = _lastStatus;
                    return res;
                }
                if (_currencyCount < selected.CostCubes)
                {
                    _lastStatus = DroneTradingStatus.NeedCurrency;
                    res.Status = _lastStatus;
                    return res;
                }

                _currencyCount -= selected.CostCubes;
                _isFlightActive = true;
                _activeOfferId = selected.Id;
                _flightElapsedSeconds = 0f;
                _flightDurationSeconds = selected.FlightSeconds > 0f ? selected.FlightSeconds : 1f;
                res.LaunchedFlight = true;
            }

            // 2. 推进无人机往返飞行计时
            DroneTradeOfferConfig activeOffer;
            if (!TryGetOffer(_activeOfferId, out activeOffer))
            {
                _isFlightActive = false;
                _activeOfferId = string.Empty;
                _flightElapsedSeconds = 0f;
                _flightDurationSeconds = 0f;
                _lastStatus = DroneTradingStatus.Idle;
                res.Status = _lastStatus;
                return res;
            }

            if (dt > 0f)
            {
                _flightElapsedSeconds += dt;
            }

            if (_flightElapsedSeconds >= _flightDurationSeconds)
            {
                if (CanDeliverReward(activeOffer.RewardItem, activeOffer.RewardCount))
                {
                    _outputItemName = activeOffer.RewardItem;
                    _outputCount += activeOffer.RewardCount;
                    res.DeliveredCargo = true;
                    res.DeliveredItemName = activeOffer.RewardItem;
                    res.DeliveredCount = activeOffer.RewardCount;

                    _isFlightActive = false;
                    _activeOfferId = string.Empty;
                    _flightElapsedSeconds = 0f;
                    _flightDurationSeconds = 0f;
                    _lastStatus = DroneTradingStatus.Idle;
                    res.Status = _lastStatus;
                    return res;
                }

                // 货舱暂满或货物不匹配时，无人机悬停等待卸货（绝不丢单）
                _flightElapsedSeconds = _flightDurationSeconds;
                _lastStatus = (_outputCount > 0 && !string.Equals(_outputItemName, activeOffer.RewardItem, StringComparison.OrdinalIgnoreCase))
                    ? DroneTradingStatus.OutputMismatch
                    : DroneTradingStatus.OutputFull;
                res.Status = _lastStatus;
                return res;
            }

            _lastStatus = DroneTradingStatus.Flying;
            res.Status = _lastStatus;
            return res;
        }

        /// <summary>
        /// 计算当前滚动窗口的首条索引（确保当前选中商品始终可见）。
        /// </summary>
        public int GetScrollStartIndex()
        {
            int count = OfferCount;
            if (count <= VisibleRows)
            {
                return 0;
            }
            int sel = IndexOfOffer(_selectedOfferId);
            if (sel < 0) sel = 0;
            int start = sel - (VisibleRows / 2);
            if (start < 0) start = 0;
            int maxStart = count - VisibleRows;
            if (start > maxStart) start = maxStart;
            return start;
        }

        /// <summary>
        /// 计算第 rowSlot (0..VisibleRows-1) 行在 320×256 终端屏上的像素矩形（原点在左下角）。
        /// </summary>
        public static void GetOfferRowRect(int rowSlot, out int x, out int y, out int w, out int h)
        {
            x = 10;
            w = ScreenW - 20;
            h = RowHeight - 3;
            int topY = ScreenH - ListTopMargin - rowSlot * RowHeight;
            y = topY - h;
        }

        /// <summary>
        /// 将 3D 终端屏归一化坐标 (normX in [0..1] 左→右, normY in [0..1] 下→上) 映射到命中的商品索引。
        /// </summary>
        public bool TryHitTestOffer(float normX, float normY, out DroneTradeOfferConfig hitOffer)
        {
            hitOffer = null;
            int count = OfferCount;
            if (count <= 0)
            {
                return false;
            }
            int px = (int)Math.Round(normX * (ScreenW - 1));
            int py = (int)Math.Round(normY * (ScreenH - 1));
            int start = GetScrollStartIndex();
            int visible = count - start;
            if (visible > VisibleRows) visible = VisibleRows;

            for (int slot = 0; slot < visible; slot++)
            {
                int rx, ry, rw, rh;
                GetOfferRowRect(slot, out rx, out ry, out rw, out rh);
                if (px >= rx && px <= rx + rw && py >= ry && py <= ry + rh)
                {
                    hitOffer = GetOfferAt(start + slot);
                    return hitOffer != null;
                }
            }
            return false;
        }

        public void LoadPersistedState(
            int currencyCount,
            string selectedOfferId,
            bool isFlightActive,
            string activeOfferId,
            float flightElapsedSeconds,
            string outputItemName,
            int outputCount)
        {
            int maxCur = MaxCurrencyBuffer;
            if (currencyCount < 0) currencyCount = 0;
            if (maxCur > 0 && currencyCount > maxCur) currencyCount = maxCur;
            _currencyCount = currencyCount;

            if (!string.IsNullOrEmpty(selectedOfferId) && IndexOfOffer(selectedOfferId) >= 0)
            {
                _selectedOfferId = selectedOfferId;
            }
            EnsureValidSelection();

            DroneTradeOfferConfig activeOffer;
            if (isFlightActive && TryGetOffer(activeOfferId, out activeOffer))
            {
                _isFlightActive = true;
                _activeOfferId = activeOffer.Id;
                _flightDurationSeconds = activeOffer.FlightSeconds > 0f ? activeOffer.FlightSeconds : 1f;
                if (flightElapsedSeconds < 0f) flightElapsedSeconds = 0f;
                if (flightElapsedSeconds > _flightDurationSeconds) flightElapsedSeconds = _flightDurationSeconds;
                _flightElapsedSeconds = flightElapsedSeconds;
            }
            else
            {
                _isFlightActive = false;
                _activeOfferId = string.Empty;
                _flightElapsedSeconds = 0f;
                _flightDurationSeconds = 0f;
            }

            int maxOut = MaxOutputBuffer;
            if (outputCount <= 0 || string.IsNullOrEmpty(outputItemName))
            {
                _outputItemName = string.Empty;
                _outputCount = 0;
            }
            else
            {
                _outputItemName = outputItemName;
                _outputCount = (maxOut > 0 && outputCount > maxOut) ? maxOut : outputCount;
            }
        }
    }
}
