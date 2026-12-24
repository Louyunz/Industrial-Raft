using System;
using IndustrialRaft.Systems.Config;

namespace IndustrialRaft.Systems.Logistics
{
    public enum HopperTransferMode
    {
        Idle = 0,
        Extract = 1,
        Insert = 2
    }

    /// <summary>
    /// 零 Unity 依赖的箱侧工业漏斗核心仿真控制器：
    /// 1. 工作方向完全由接入的传送带（或直连相邻端口）自动决定，无需手动切换：
    ///    - Idle：未接入传送带/设备时待机（若流道残留单件物料则自动退回箱内）；
    ///    - Extract：接入出料传送带（箱子 -> 传送带）时自动提取；
    ///    - Insert：接入进料传送带（传送带 -> 箱子）时自动放入；
    /// 2. 支持单物品精确过滤（FilterItemIndex == 0 表示任意物品）与严格背压控制（满箱拒收，绝不丢件或复制）；
    /// 3. 内置 1 件可视流道缓冲与平滑进度推进（1x / 2x 两档速率），供单元测试与运行时共用。
    /// </summary>
    public sealed class StorageHopperLogic
    {
        public static float TransitDuration1xSec
        {
            get
            {
                StorageHopperConfig cfg = GameConfigStore.GetStorageHopperConfig();
                return cfg != null ? cfg.TransitDuration1xSec : 0f;
            }
        }

        public static float TransitDuration2xSec
        {
            get
            {
                StorageHopperConfig cfg = GameConfigStore.GetStorageHopperConfig();
                return cfg != null ? cfg.TransitDuration2xSec : 0f;
            }
        }

        public static float PostTransferCooldown1xSec
        {
            get
            {
                StorageHopperConfig cfg = GameConfigStore.GetStorageHopperConfig();
                return cfg != null ? cfg.PostTransferCooldown1xSec : 0f;
            }
        }

        public static float PostTransferCooldown2xSec
        {
            get
            {
                StorageHopperConfig cfg = GameConfigStore.GetStorageHopperConfig();
                return cfg != null ? cfg.PostTransferCooldown2xSec : 0f;
            }
        }

        public const float ReadyProgressThreshold = 0.95f;

        private HopperTransferMode _mode = HopperTransferMode.Idle;
        private bool _isPaused;
        private int _speedTier = 1;
        private int _filterItemIndex;
        private int _bufferedItemIndex;
        private string _bufferedExclusiveString;
        private float _transferProgress;
        private float _cooldownTimer;

        public HopperTransferMode Mode
        {
            get { return _mode; }
            set { _mode = value; }
        }

        public bool IsPaused
        {
            get { return _isPaused; }
            set { _isPaused = value; }
        }

        public int SpeedTier
        {
            get { return _speedTier; }
            set { _speedTier = value >= 2 ? 2 : 1; }
        }

        public int FilterItemIndex
        {
            get { return _filterItemIndex; }
            set { _filterItemIndex = value > 0 ? value : 0; }
        }

        public int BufferedItemIndex
        {
            get { return _bufferedItemIndex; }
            set
            {
                _bufferedItemIndex = value > 0 ? value : 0;
                if (_bufferedItemIndex == 0)
                {
                    _bufferedExclusiveString = null;
                    _transferProgress = 0f;
                }
            }
        }

        public string BufferedExclusiveString
        {
            get { return _bufferedExclusiveString; }
            set { _bufferedExclusiveString = string.IsNullOrEmpty(value) ? null : value; }
        }

        public float TransferProgress
        {
            get { return _transferProgress; }
            set
            {
                if (value < 0f) _transferProgress = 0f;
                else if (value > 1f) _transferProgress = 1f;
                else _transferProgress = value;
            }
        }

        public bool MatchesFilter(int itemIndex)
        {
            return itemIndex > 0 && (_filterItemIndex == 0 || _filterItemIndex == itemIndex);
        }

        public void SetModeSmooth(HopperTransferMode newMode)
        {
            if (_mode == newMode)
            {
                return;
            }
            bool flippedActive =
                (_mode == HopperTransferMode.Extract && newMode == HopperTransferMode.Insert)
                || (_mode == HopperTransferMode.Insert && newMode == HopperTransferMode.Extract);
            _mode = newMode;
            if (flippedActive && _bufferedItemIndex != 0)
            {
                _transferProgress = 1f - _transferProgress;
                if (_transferProgress < 0.02f) _transferProgress = 0.02f;
                if (_transferProgress > 0.98f) _transferProgress = 0.98f;
            }
            _cooldownTimer = 0f;
        }

        public bool CanAcceptExternalInput(int itemIndex, IItemPortHandler chestHandler)
        {
            return CanAcceptExternalInput(itemIndex, null, chestHandler);
        }

        public bool CanAcceptExternalInput(int itemIndex, string exclusiveString, IItemPortHandler chestHandler)
        {
            if (_mode != HopperTransferMode.Insert || _isPaused || _bufferedItemIndex != 0)
            {
                return false;
            }
            if (!MatchesFilter(itemIndex) || chestHandler == null)
            {
                return false;
            }
            return chestHandler.CanAccept(itemIndex, exclusiveString);
        }

        public int TryAcceptExternalInput(int itemIndex, int maxCount, IItemPortHandler chestHandler)
        {
            return TryAcceptExternalInput(itemIndex, maxCount, null, chestHandler);
        }

        public int TryAcceptExternalInput(int itemIndex, int maxCount, string exclusiveString, IItemPortHandler chestHandler)
        {
            if (maxCount <= 0 || !CanAcceptExternalInput(itemIndex, exclusiveString, chestHandler))
            {
                return 0;
            }
            _bufferedItemIndex = itemIndex;
            _bufferedExclusiveString = string.IsNullOrEmpty(exclusiveString) ? null : exclusiveString;
            _transferProgress = 0.02f;
            return 1;
        }

        public int PeekExternalOutput(int filterItemIndex)
        {
            if (_mode != HopperTransferMode.Extract || _isPaused || _bufferedItemIndex == 0)
            {
                return 0;
            }
            if (!MatchesFilter(_bufferedItemIndex))
            {
                return 0;
            }
            if (_transferProgress < ReadyProgressThreshold)
            {
                return 0;
            }
            if (filterItemIndex != 0 && filterItemIndex != _bufferedItemIndex)
            {
                return 0;
            }
            return _bufferedItemIndex;
        }

        public bool TryPullExternalOutput(int filterItemIndex, out int itemIndex, out int count)
        {
            string ignored;
            return TryPullExternalOutput(filterItemIndex, out itemIndex, out count, out ignored);
        }

        public bool TryPullExternalOutput(int filterItemIndex, out int itemIndex, out int count, out string exclusiveString)
        {
            itemIndex = 0;
            count = 0;
            exclusiveString = null;
            int ready = PeekExternalOutput(filterItemIndex);
            if (ready == 0)
            {
                return false;
            }
            itemIndex = ready;
            count = 1;
            exclusiveString = _bufferedExclusiveString;
            _bufferedItemIndex = 0;
            _bufferedExclusiveString = null;
            _transferProgress = 0f;
            _cooldownTimer = GetPostTransferCooldown();
            return true;
        }

        public int TakeBufferedItem()
        {
            int taken = _bufferedItemIndex;
            _bufferedItemIndex = 0;
            _bufferedExclusiveString = null;
            _transferProgress = 0f;
            _cooldownTimer = GetPostTransferCooldown();
            return taken;
        }

        /// <summary>
        /// 当提取模式下动态修改筛选条件且流道内已缓冲不匹配物料时，立即将其安全退回所附着储物箱，
        /// 防止旧物料泄漏到下游传送带或阻塞新筛选目标的提取。
        /// </summary>
        public bool TryReturnUnmatchedBufferedItem(IItemPortHandler chestHandler)
        {
            if (_mode != HopperTransferMode.Extract || _bufferedItemIndex == 0 || MatchesFilter(_bufferedItemIndex))
            {
                return false;
            }
            if (chestHandler != null
                && chestHandler.CanAccept(_bufferedItemIndex, _bufferedExclusiveString)
                && chestHandler.TryPush(_bufferedItemIndex, 1, _bufferedExclusiveString) > 0)
            {
                _bufferedItemIndex = 0;
                _bufferedExclusiveString = null;
                _transferProgress = 0f;
                _cooldownTimer = 0f;
                return true;
            }
            return false;
        }

        public bool Step(
            float dt,
            bool isHostAuthority,
            IItemPortHandler chestHandler,
            Func<int, bool> tryPushDownstream,
            IItemPortHandler upstreamExternalPort,
            out bool chestModified)
        {
            Func<int, string, bool> wrapped = tryPushDownstream != null
                ? (Func<int, string, bool>)delegate(int idx, string meta) { return tryPushDownstream(idx); }
                : null;
            return StepWithMetadata(dt, isHostAuthority, chestHandler, wrapped, upstreamExternalPort, out chestModified);
        }

        /// <summary>
        /// 推进一帧仿真（支持 exclusiveString 元数据透传）。返回 true 表示发生了离散物料移交事件。
        /// </summary>
        public bool StepWithMetadata(
            float dt,
            bool isHostAuthority,
            IItemPortHandler chestHandler,
            Func<int, string, bool> tryPushDownstream,
            IItemPortHandler upstreamExternalPort,
            out bool chestModified)
        {
            chestModified = false;
            if (_isPaused || dt <= 0f)
            {
                return false;
            }

            if (_cooldownTimer > 0f)
            {
                _cooldownTimer -= dt;
                if (_cooldownTimer < 0f) _cooldownTimer = 0f;
            }

            // 待机态：绝不主动从箱子抽料；若拆带后流道内恰有 1 件残余物料，自动安全退回箱内
            if (_mode == HopperTransferMode.Idle)
            {
                if (isHostAuthority && _bufferedItemIndex != 0 && chestHandler != null && _cooldownTimer <= 0f)
                {
                    if (chestHandler.CanAccept(_bufferedItemIndex, _bufferedExclusiveString)
                        && chestHandler.TryPush(_bufferedItemIndex, 1, _bufferedExclusiveString) > 0)
                    {
                        _bufferedItemIndex = 0;
                        _bufferedExclusiveString = null;
                        _transferProgress = 0f;
                        chestModified = true;
                        return true;
                    }
                    _cooldownTimer = 0.30f;
                }
                return false;
            }

            bool stateChanged = false;

            if (_bufferedItemIndex != 0)
            {
                float transitSec = _speedTier >= 2 ? TransitDuration2xSec : TransitDuration1xSec;

                // 提取模式下若筛选条件变更导致已缓冲物料不再匹配：严禁推向下游，改为安全退回储物箱
                if (_mode == HopperTransferMode.Extract && !MatchesFilter(_bufferedItemIndex))
                {
                    if (transitSec > 0.001f)
                    {
                        _transferProgress -= dt / transitSec;
                    }
                    if (_transferProgress < 0.05f) _transferProgress = 0.05f;

                    if (isHostAuthority && chestHandler != null && _cooldownTimer <= 0f)
                    {
                        if (TryReturnUnmatchedBufferedItem(chestHandler))
                        {
                            chestModified = true;
                            stateChanged = true;
                        }
                        else
                        {
                            _cooldownTimer = 0.25f;
                        }
                    }
                    return stateChanged;
                }

                if (transitSec > 0.001f)
                {
                    _transferProgress += dt / transitSec;
                }
                if (_transferProgress > 1f) _transferProgress = 1f;

                if (isHostAuthority && _transferProgress >= ReadyProgressThreshold)
                {
                    if (_mode == HopperTransferMode.Extract)
                    {
                        if (MatchesFilter(_bufferedItemIndex)
                            && tryPushDownstream != null
                            && tryPushDownstream(_bufferedItemIndex, _bufferedExclusiveString))
                        {
                            _bufferedItemIndex = 0;
                            _bufferedExclusiveString = null;
                            _transferProgress = 0f;
                            _cooldownTimer = GetPostTransferCooldown();
                            stateChanged = true;
                        }
                    }
                    else if (_mode == HopperTransferMode.Insert)
                    {
                        if (chestHandler != null && _cooldownTimer <= 0f)
                        {
                            if (chestHandler.CanAccept(_bufferedItemIndex, _bufferedExclusiveString)
                                && chestHandler.TryPush(_bufferedItemIndex, 1, _bufferedExclusiveString) > 0)
                            {
                                _bufferedItemIndex = 0;
                                _bufferedExclusiveString = null;
                                _transferProgress = 0f;
                                _cooldownTimer = GetPostTransferCooldown();
                                chestModified = true;
                                stateChanged = true;
                            }
                            else
                            {
                                _cooldownTimer = 0.25f;
                            }
                        }
                    }
                }
            }
            else if (isHostAuthority && _cooldownTimer <= 0f && chestHandler != null)
            {
                if (_mode == HopperTransferMode.Extract)
                {
                    int candidate = chestHandler.PeekAvailableItem(_filterItemIndex);
                    if (candidate != 0 && MatchesFilter(candidate))
                    {
                        int pulledIdx;
                        int pulledCount;
                        string pulledMeta;
                        if (chestHandler.TryPull(_filterItemIndex, out pulledIdx, out pulledCount, out pulledMeta) && pulledIdx != 0)
                        {
                            _bufferedItemIndex = pulledIdx;
                            _bufferedExclusiveString = string.IsNullOrEmpty(pulledMeta) ? null : pulledMeta;
                            _transferProgress = 0.02f;
                            chestModified = true;
                            stateChanged = true;
                        }
                        else
                        {
                            _cooldownTimer = 0.20f;
                        }
                    }
                    else
                    {
                        _cooldownTimer = 0.18f;
                    }
                }
                else if (_mode == HopperTransferMode.Insert && upstreamExternalPort != null)
                {
                    int candidate = upstreamExternalPort.PeekAvailableItem(_filterItemIndex);
                    if (candidate != 0 && MatchesFilter(candidate) && chestHandler.CanAccept(candidate))
                    {
                        int pulledIdx;
                        int pulledCount;
                        string pulledMeta;
                        if (upstreamExternalPort.TryPull(candidate, out pulledIdx, out pulledCount, out pulledMeta) && pulledIdx != 0)
                        {
                            _bufferedItemIndex = pulledIdx;
                            _bufferedExclusiveString = string.IsNullOrEmpty(pulledMeta) ? null : pulledMeta;
                            _transferProgress = 0.02f;
                            stateChanged = true;
                        }
                        else
                        {
                            _cooldownTimer = 0.16f;
                        }
                    }
                    else
                    {
                        _cooldownTimer = 0.16f;
                    }
                }
            }

            return stateChanged;
        }

        private float GetPostTransferCooldown()
        {
            return _speedTier >= 2 ? PostTransferCooldown2xSec : PostTransferCooldown1xSec;
        }
    }
}
