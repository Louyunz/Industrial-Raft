using System.Collections.Generic;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Machines
{
    /// <summary>
    /// 通用出料滚筒队列推进动画器（4 台工业加工机共享）：
    /// - 无传送带连接时：已有产物向出口平推、新产物从内侧滑入暂存排队；
    /// - 连接自动化传送带时：所有产出物料在机器内部 9 滚筒台上持续向传送带接口平滑滚动推进，
    ///   仅当最前端物料物理滚抵接口边缘（progress >= 0.98）时才开放提取，实现机器内部→接口→外部传送带零瞬移无缝衔接！
    /// </summary>
    public sealed class StagingConveyorAnimator
    {
        private const float ShiftDuration = 0.48f;
        private const float RollerFeedSpeedMetersPerSec = 0.78f;
        private const float MinRollerSpacing = 0.175f;

        private Vector3[] _restPositions;
        private Vector3 _entryPosition;
        private bool _layoutCached;

        // 传统手动暂存模式状态
        private int _trackedOutputCount = -1;
        private int _visibleCount;
        private int _pendingArrivals;
        private float _shiftProgress;

        // 传送带直连滚筒连续推进模式状态（0.0 = 滚筒台内端，1.0 = 传送带出口法兰中心）
        private readonly List<float> _rollerProgress = new List<float>(8);
        private bool _wasConveyorMode;
        private int _lastRollerItemIndex;

        public bool IsFrontItemAtPortal
        {
            get { return _rollerProgress.Count > 0 && _rollerProgress[0] >= 0.98f; }
        }

        public void ResetTracking()
        {
            _trackedOutputCount = -1;
            _rollerProgress.Clear();
            _wasConveyorMode = false;
        }

        /// <summary>
        /// 当外部传送带成功提取最前端滚抵接口的 1 件物料时由视觉控制器调用，
        /// 精确移除滚筒队列首位，后续物料无停顿继续向前滚向接口。
        /// </summary>
        public void NotifyFrontItemHandedOff()
        {
            if (_rollerProgress.Count > 0)
            {
                _rollerProgress.RemoveAt(0);
            }
        }

        public void Update(
            MeshRenderer[] slots,
            int outputItemIndex,
            int outputCount,
            float dt,
            float newestHeat)
        {
            Update(slots, outputItemIndex, outputCount, dt, newestHeat, false, Vector3.zero);
        }

        public void Update(
            MeshRenderer[] slots,
            int outputItemIndex,
            int outputCount,
            float dt,
            float newestHeat,
            bool hasConnectedConveyor,
            Vector3 portalLocalPos)
        {
            if (slots == null || slots.Length == 0)
            {
                return;
            }

            if (!_layoutCached || _restPositions == null || _restPositions.Length != slots.Length)
            {
                _restPositions = new Vector3[slots.Length];
                for (int i = 0; i < slots.Length; i++)
                {
                    _restPositions[i] = slots[i] != null ? slots[i].transform.localPosition : Vector3.zero;
                }
                Vector3 step = slots.Length >= 2
                    ? (_restPositions[1] - _restPositions[0])
                    : new Vector3(0.24f, 0f, 0f);
                _entryPosition = _restPositions[0] - step * 1.15f;
                _layoutCached = true;
            }

            int actualCount = (outputItemIndex != 0 && outputCount > 0) ? outputCount : 0;

            if (hasConnectedConveyor)
            {
                UpdateConnectedConveyorRoll(slots, outputItemIndex, actualCount, dt, newestHeat, portalLocalPos);
                return;
            }

            if (_wasConveyorMode)
            {
                _wasConveyorMode = false;
                _rollerProgress.Clear();
                _trackedOutputCount = -1;
            }

            UpdateManualStagingMode(slots, outputItemIndex, actualCount, dt, newestHeat);
        }

        private void UpdateConnectedConveyorRoll(
            MeshRenderer[] slots,
            int outputItemIndex,
            int actualCount,
            float dt,
            float newestHeat,
            Vector3 portalLocalPos)
        {
            Vector3 startPos = _restPositions[0];
            Vector3 endPos = portalLocalPos.sqrMagnitude > 0.01f
                ? portalLocalPos
                : _restPositions[_restPositions.Length - 1];
            float bayLen = Mathf.Max(0.45f, Vector3.Distance(startPos, endPos));

            if (!_wasConveyorMode)
            {
                _wasConveyorMode = true;
                _rollerProgress.Clear();
                _lastRollerItemIndex = outputItemIndex;
                // 若连接传送带时机器里已有存货，按当前槽位位置初始化并立即开始向接口滚动
                int initN = Mathf.Min(actualCount, slots.Length);
                for (int i = 0; i < initN; i++)
                {
                    float frac = (slots.Length > 1) ? (i / (float)slots.Length) : 0.1f;
                    _rollerProgress.Add(Mathf.Clamp01(frac));
                }
                _rollerProgress.Sort(CompareFloatDesc);
            }

            if (actualCount <= 0)
            {
                _rollerProgress.Clear();
                _lastRollerItemIndex = 0;
            }
            else
            {
                if (_lastRollerItemIndex != 0 && _lastRollerItemIndex != outputItemIndex)
                {
                    _lastRollerItemIndex = outputItemIndex;
                }

                // 若外部手动取走了物品导致库存少于滚筒队列数，同步裁剪尾部
                while (_rollerProgress.Count > actualCount)
                {
                    _rollerProgress.RemoveAt(_rollerProgress.Count - 1);
                }

                // 连续向接口方向推进（保持自然背压间距，到达 1.0 即抵达传送带接口口沿等待无缝转移）
                if (dt > 0f && _rollerProgress.Count > 0)
                {
                    float dProg = (RollerFeedSpeedMetersPerSec / bayLen) * dt;
                    for (int i = 0; i < _rollerProgress.Count; i++)
                    {
                        float limit = (i == 0) ? 1.0f : Mathf.Max(0f, _rollerProgress[i - 1] - MinRollerSpacing);
                        float next = Mathf.Min(limit, _rollerProgress[i] + dProg);
                        _rollerProgress[i] = next;
                    }
                }

                // 若机器还有更多待出料产物，且滚筒起点已腾出足够空位，平滑送入下一件
                if (_rollerProgress.Count < actualCount && _rollerProgress.Count < slots.Length)
                {
                    bool rearClear = (_rollerProgress.Count == 0)
                        || (_rollerProgress[_rollerProgress.Count - 1] >= MinRollerSpacing - 0.005f);
                    if (rearClear)
                    {
                        _rollerProgress.Add(0f);
                    }
                }
            }

            // 渲染滚筒台上每一件正在向传送带接口移动的物料
            for (int i = 0; i < slots.Length; i++)
            {
                MeshRenderer slot = slots[i];
                if (slot == null) continue;
                if (i < _rollerProgress.Count && actualCount > 0)
                {
                    float p = Mathf.Clamp01(_rollerProgress[i]);
                    slot.transform.localPosition = Vector3.Lerp(startPos, endPos, p);
                    float heat = (i == _rollerProgress.Count - 1) ? newestHeat * (1f - p) : 0f;
                    IndustrialItemVisuals.ApplyItemToSlot(slot, outputItemIndex, heat);
                }
                else
                {
                    slot.transform.localPosition = _restPositions[i];
                    IndustrialItemVisuals.ApplyItemToSlot(slot, 0, 0f);
                }
            }
        }

        private static int CompareFloatDesc(float a, float b)
        {
            return b.CompareTo(a);
        }

        private void UpdateManualStagingMode(
            MeshRenderer[] slots,
            int outputItemIndex,
            int actualCount,
            float dt,
            float newestHeat)
        {
            if (_trackedOutputCount < 0)
            {
                _trackedOutputCount = actualCount;
                _visibleCount = Mathf.Min(actualCount, slots.Length);
                _pendingArrivals = 0;
                _shiftProgress = 0f;
            }
            else if (actualCount == 0)
            {
                _trackedOutputCount = 0;
                _visibleCount = 0;
                _pendingArrivals = 0;
                _shiftProgress = 0f;
            }
            else if (actualCount > _trackedOutputCount)
            {
                int added = actualCount - _trackedOutputCount;
                _trackedOutputCount = actualCount;
                int maxNewOnBelt = Mathf.Max(0, slots.Length - _visibleCount);
                _pendingArrivals = Mathf.Min(_pendingArrivals + added, maxNewOnBelt);
            }
            else if (actualCount < _trackedOutputCount)
            {
                _trackedOutputCount = actualCount;
                int targetTotal = Mathf.Min(actualCount, slots.Length);
                if (_visibleCount + _pendingArrivals > targetTotal)
                {
                    int excess = (_visibleCount + _pendingArrivals) - targetTotal;
                    int trimPending = Mathf.Min(_pendingArrivals, excess);
                    _pendingArrivals -= trimPending;
                    excess -= trimPending;
                    if (excess > 0)
                    {
                        _visibleCount = Mathf.Max(0, _visibleCount - excess);
                    }
                    if (_pendingArrivals == 0)
                    {
                        _shiftProgress = 0f;
                    }
                }
            }

            if (_pendingArrivals > 0 && dt > 0f)
            {
                _shiftProgress += dt / ShiftDuration;
                while (_shiftProgress >= 1f && _pendingArrivals > 0)
                {
                    _shiftProgress -= 1f;
                    _visibleCount = Mathf.Min(slots.Length, _visibleCount + 1);
                    _pendingArrivals--;
                }
                if (_pendingArrivals <= 0)
                {
                    _shiftProgress = 0f;
                }
            }

            bool isShifting = _pendingArrivals > 0 && actualCount > 0;
            if (!isShifting)
            {
                for (int i = 0; i < slots.Length; i++)
                {
                    MeshRenderer slot = slots[i];
                    if (slot == null) continue;
                    slot.transform.localPosition = _restPositions[i];
                    int slotItem = (i < _visibleCount) ? outputItemIndex : 0;
                    float heat = (i == 0 && slotItem != 0) ? newestHeat : 0f;
                    IndustrialItemVisuals.ApplyItemToSlot(slot, slotItem, heat);
                }
                return;
            }

            float u = Mathf.Clamp01(_shiftProgress);
            float tExisting = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(u / 0.72f));
            float tNew = (_visibleCount == 0)
                ? Mathf.SmoothStep(0f, 1f, u)
                : Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((u - 0.22f) / 0.78f));
            bool showNew = (_visibleCount == 0) || (u >= 0.16f);

            if (slots[0] != null)
            {
                slots[0].transform.localPosition = Vector3.Lerp(_entryPosition, _restPositions[0], tNew);
                IndustrialItemVisuals.ApplyItemToSlot(slots[0], showNew ? outputItemIndex : 0, showNew ? newestHeat : 0f);
            }

            int movingExisting = Mathf.Min(_visibleCount, slots.Length - 1);
            for (int k = 0; k < movingExisting; k++)
            {
                int slotIdx = k + 1;
                MeshRenderer slot = slots[slotIdx];
                if (slot == null) continue;
                slot.transform.localPosition = Vector3.Lerp(_restPositions[k], _restPositions[slotIdx], tExisting);
                IndustrialItemVisuals.ApplyItemToSlot(slot, outputItemIndex, 0f);
            }

            for (int i = movingExisting + 1; i < slots.Length; i++)
            {
                MeshRenderer slot = slots[i];
                if (slot == null) continue;
                slot.transform.localPosition = _restPositions[i];
                IndustrialItemVisuals.ApplyItemToSlot(slot, 0, 0f);
            }
        }
    }
}
