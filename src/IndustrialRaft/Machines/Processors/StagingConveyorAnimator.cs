using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Machines
{
    /// <summary>
    /// 通用出料滚筒队列推进动画器（4 台工业加工机共享）：
    /// 已有产物先向出口平推，新增产物再逐个从落料口滑上传送带槽位。
    /// </summary>
    public sealed class StagingConveyorAnimator
    {
        private const float ShiftDuration = 0.48f;

        private Vector3[] _restPositions;
        private Vector3 _entryPosition;
        private bool _layoutCached;
        private int _trackedOutputCount = -1;
        private int _visibleCount;
        private int _pendingArrivals;
        private float _shiftProgress;

        public void ResetTracking()
        {
            _trackedOutputCount = -1;
        }

        public void Update(MeshRenderer[] slots, int outputItemIndex, int outputCount, float dt, float newestHeat)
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
