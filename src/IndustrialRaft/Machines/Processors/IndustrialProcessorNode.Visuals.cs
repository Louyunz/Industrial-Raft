using System;
using System.Collections.Generic;
using IndustrialRaft.Core;
using IndustrialRaft.Systems;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Machines
{
    public partial class IndustrialProcessorNode
    {
        private void ApplyVisuals(float dt)
        {
            bool active = IsActivelyProcessing;
            OreProcessingRecipe currentRecipe = active ? ActiveRecipe : null;
            bool impendingExplosion = active && currentRecipe != null && currentRecipe.ExplodesOnProcess;

            // 0. 喷炉爆沸前剧烈震颤
            if (_visualRoot != null)
            {
                if (impendingExplosion)
                {
                    float amp = Mathf.Lerp(0.012f, 0.085f, ProgressRatio);
                    _visualRoot.localPosition = new Vector3(
                        UnityEngine.Random.Range(-amp, amp),
                        UnityEngine.Random.Range(0f, amp * 0.8f),
                        UnityEngine.Random.Range(-amp, amp));
                }
                else if (_visualRoot.localPosition.sqrMagnitude > 0.00001f)
                {
                    _visualRoot.localPosition = Vector3.zero;
                }
            }

            // 1. 粉碎机双滚筒反向旋转动画
            if (active && dt > 0f)
            {
                if (rollerPivotA != null)
                {
                    rollerPivotA.Rotate(Vector3.right, 220f * dt, Space.Self);
                }
                if (rollerPivotB != null)
                {
                    rollerPivotB.Rotate(Vector3.right, -220f * dt, Space.Self);
                }
            }

            // 2. 状态指示灯
            if (_statusLedMat != null)
            {
                Color ledCol;
                Color emisCol;
                if (_isGridTripped || impendingExplosion)
                {
                    float flash = Mathf.PingPong(Time.time * (impendingExplosion ? 18f : 6f), 1f) > 0.45f ? 1f : 0.15f;
                    ledCol = new Color(1.0f, 0.12f, 0.05f, 1f);
                    emisCol = ledCol * (2.2f * flash);
                }
                else if (active)
                {
                    ledCol = new Color(0.14f, 0.96f, 0.65f, 1f);
                    emisCol = ledCol * 1.25f;
                }
                else if (_isGridPowered)
                {
                    ledCol = HasOutputReady
                        ? new Color(0.22f, 0.78f, 1.0f, 1f)
                        : new Color(0.95f, 0.72f, 0.18f, 1f);
                    emisCol = ledCol * 0.65f;
                }
                else
                {
                    ledCol = new Color(0.55f, 0.14f, 0.14f, 1f);
                    emisCol = ledCol * 0.25f;
                }
                SetMatColor(_statusLedMat, ledCol, emisCol);
            }

            // 3. 电弧炉熔池 / 洗矿水窗 / 电解槽反应腔发光与闪烁灯光
            if (_chamberGlowMat != null)
            {
                if (impendingExplosion)
                {
                    float strobe = Mathf.PingPong(Time.time * 28f, 1f);
                    Color baseCol = Color.Lerp(new Color(1.0f, 0.20f, 0.04f, 1f), new Color(1.0f, 0.96f, 0.78f, 1f), strobe);
                    SetMatColor(_chamberGlowMat, baseCol, baseCol * (3.2f + ProgressRatio * 2.5f));
                }
                else if (active)
                {
                    float pulse = 0.85f + 0.30f * Mathf.Sin(Time.time * 18f);
                    Color baseCol;
                    if (machineKind == ProcessorMachineKind.ElectricArcFurnace)
                    {
                        baseCol = new Color(1.0f, 0.48f, 0.10f, 1f);
                    }
                    else if (machineKind == ProcessorMachineKind.ChemicalElectrolyzer)
                    {
                        baseCol = new Color(0.62f, 0.34f, 1.00f, 1f);
                    }
                    else
                    {
                        baseCol = new Color(0.18f, 0.85f, 0.95f, 1f);
                    }
                    SetMatColor(_chamberGlowMat, baseCol, baseCol * (1.8f * pulse));
                }
                else
                {
                    Color idleCol = new Color(0.16f, 0.14f, 0.14f, 1f);
                    SetMatColor(_chamberGlowMat, idleCol, Color.black);
                }
            }

            if (workLight != null)
            {
                if (workLight.gameObject.activeSelf != active)
                {
                    workLight.gameObject.SetActive(active);
                }
                workLight.enabled = active;
                if (impendingExplosion)
                {
                    workLight.intensity = 3.2f + 2.4f * Mathf.PingPong(Time.time * 26f, 1f);
                }
                else
                {
                    workLight.intensity = active
                        ? (1.4f + 0.35f * Mathf.Sin(Time.time * 22f))
                        : 0f;
                }
            }

            // 4. 5 格加工进度条
            if (_progressBarMats != null && _progressBarMats.Length > 0)
            {
                float ratio = active ? ProgressRatio : (HasOutputReady ? 1f : 0f);
                int litCount = Mathf.RoundToInt(ratio * _progressBarMats.Length);
                for (int i = 0; i < _progressBarMats.Length; i++)
                {
                    Material barMat = _progressBarMats[i];
                    if (barMat == null) continue;
                    if (i < litCount)
                    {
                        Color col = HasOutputReady && !active
                            ? new Color(0.18f, 0.85f, 1.0f, 1f)
                            : new Color(0.20f, 0.96f, 0.52f, 1f);
                        SetMatColor(barMat, col, col * 1.1f);
                    }
                    else
                    {
                        SetMatColor(barMat, new Color(0.14f, 0.16f, 0.18f, 1f), Color.black);
                    }
                }
            }

            // 5. 工业电弧炉 / 工业洗矿磁选机 / 工业化学电解槽 / 工业粉碎机专属机械联动
            if (machineKind == ProcessorMachineKind.ElectricArcFurnace)
            {
                ApplyElectricArcFurnaceVisuals(dt, active, impendingExplosion);
            }
            else if (machineKind == ProcessorMachineKind.OreWasher)
            {
                ApplyOreWasherVisuals(dt, active);
            }
            else if (machineKind == ProcessorMachineKind.ChemicalElectrolyzer)
            {
                ApplyChemicalElectrolyzerVisuals(dt, active);
            }
            else if (machineKind == ProcessorMachineKind.OreCrusher)
            {
                ApplyOreCrusherVisuals(dt, active);
            }
        }

        private float _crusherJawPhase;

        // 通用出料滚筒队列推进动画状态（所有 4 台加工设备共享：已有产物先向出口平推，新增产物再逐个滚上传送带）
        private Vector3[] _stagingRestPositions;
        private Vector3 _stagingEntryPosition;
        private bool _stagingLayoutCached;
        private int _stagedTrackedOutputCount = -1;
        private int _stagedVisibleCount;
        private int _stagedPendingArrivals;
        private float _stagedShiftProgress;
        private const float StagingShiftDuration = 0.48f;

        private void UpdateStagingConveyorVisuals(MeshRenderer[] slots, float dt, float newestHeat)
        {
            if (slots == null || slots.Length == 0)
            {
                return;
            }

            // 首次缓存各暂存槽静止本地坐标与内侧出料口起点（从 slot[0] 向内反推 1.15 个槽距）
            if (!_stagingLayoutCached || _stagingRestPositions == null || _stagingRestPositions.Length != slots.Length)
            {
                _stagingRestPositions = new Vector3[slots.Length];
                for (int i = 0; i < slots.Length; i++)
                {
                    _stagingRestPositions[i] = slots[i] != null ? slots[i].transform.localPosition : Vector3.zero;
                }
                Vector3 step = slots.Length >= 2
                    ? (_stagingRestPositions[1] - _stagingRestPositions[0])
                    : new Vector3(0.24f, 0f, 0f);
                _stagingEntryPosition = _stagingRestPositions[0] - step * 1.15f;
                _stagingLayoutCached = true;
            }

            int actualCount = (_outputItemIndex != 0 && _outputCount > 0) ? _outputCount : 0;

            // 1. 同步目标成品数量：首次/读档直接对齐，运行时新增则逐个入队平推
            if (_stagedTrackedOutputCount < 0)
            {
                _stagedTrackedOutputCount = actualCount;
                _stagedVisibleCount = Mathf.Min(actualCount, slots.Length);
                _stagedPendingArrivals = 0;
                _stagedShiftProgress = 0f;
            }
            else if (actualCount == 0)
            {
                _stagedTrackedOutputCount = 0;
                _stagedVisibleCount = 0;
                _stagedPendingArrivals = 0;
                _stagedShiftProgress = 0f;
            }
            else if (actualCount > _stagedTrackedOutputCount)
            {
                int added = actualCount - _stagedTrackedOutputCount;
                _stagedTrackedOutputCount = actualCount;
                int maxNewOnBelt = Mathf.Max(0, slots.Length - _stagedVisibleCount);
                _stagedPendingArrivals = Mathf.Min(_stagedPendingArrivals + added, maxNewOnBelt);
            }
            else if (actualCount < _stagedTrackedOutputCount)
            {
                _stagedTrackedOutputCount = actualCount;
                int targetTotal = Mathf.Min(actualCount, slots.Length);
                if (_stagedVisibleCount + _stagedPendingArrivals > targetTotal)
                {
                    int excess = (_stagedVisibleCount + _stagedPendingArrivals) - targetTotal;
                    int trimPending = Mathf.Min(_stagedPendingArrivals, excess);
                    _stagedPendingArrivals -= trimPending;
                    excess -= trimPending;
                    if (excess > 0)
                    {
                        _stagedVisibleCount = Mathf.Max(0, _stagedVisibleCount - excess);
                    }
                    if (_stagedPendingArrivals == 0)
                    {
                        _stagedShiftProgress = 0f;
                    }
                }
            }

            // 2. 推进单件出料动画：已有产物先向出口移动（0..0.72），随后新产物从落料口滑上 slot[0]（0.22..1.0）
            if (_stagedPendingArrivals > 0 && dt > 0f)
            {
                _stagedShiftProgress += dt / StagingShiftDuration;
                while (_stagedShiftProgress >= 1f && _stagedPendingArrivals > 0)
                {
                    _stagedShiftProgress -= 1f;
                    _stagedVisibleCount = Mathf.Min(slots.Length, _stagedVisibleCount + 1);
                    _stagedPendingArrivals--;
                }
                if (_stagedPendingArrivals <= 0)
                {
                    _stagedShiftProgress = 0f;
                }
            }

            // 3. 刷新每个槽位的模型、位置与余温
            bool isShifting = _stagedPendingArrivals > 0 && actualCount > 0;
            if (!isShifting)
            {
                for (int i = 0; i < slots.Length; i++)
                {
                    MeshRenderer slot = slots[i];
                    if (slot == null) continue;
                    slot.transform.localPosition = _stagingRestPositions[i];
                    int slotItem = (i < _stagedVisibleCount) ? _outputItemIndex : 0;
                    float heat = (i == 0 && slotItem != 0) ? newestHeat : 0f;
                    IndustrialItemVisuals.ApplyItemToSlot(slot, slotItem, heat);
                }
                return;
            }

            float u = Mathf.Clamp01(_stagedShiftProgress);
            // 已有产物领先启动向出口滑动；若传送带原本为空，新产物直接从落料口滑出
            float tExisting = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(u / 0.72f));
            float tNew = (_stagedVisibleCount == 0)
                ? Mathf.SmoothStep(0f, 1f, u)
                : Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((u - 0.22f) / 0.78f));
            bool showNew = (_stagedVisibleCount == 0) || (u >= 0.16f);

            // slot[0] 负责承载新出炉/新落料的产品，从 _stagingEntryPosition 平滑滚向 _stagingRestPositions[0]
            if (slots[0] != null)
            {
                slots[0].transform.localPosition = Vector3.Lerp(_stagingEntryPosition, _stagingRestPositions[0], tNew);
                IndustrialItemVisuals.ApplyItemToSlot(slots[0], showNew ? _outputItemIndex : 0, showNew ? newestHeat : 0f);
            }

            // slot[k+1] 承载原本停在 pos[k] 的已有产物，先向前（出口方向）平推至 pos[k+1]
            int movingExisting = Mathf.Min(_stagedVisibleCount, slots.Length - 1);
            for (int k = 0; k < movingExisting; k++)
            {
                int slotIdx = k + 1;
                MeshRenderer slot = slots[slotIdx];
                if (slot == null) continue;
                slot.transform.localPosition = Vector3.Lerp(_stagingRestPositions[k], _stagingRestPositions[slotIdx], tExisting);
                IndustrialItemVisuals.ApplyItemToSlot(slot, _outputItemIndex, 0f);
            }

            for (int i = movingExisting + 1; i < slots.Length; i++)
            {
                MeshRenderer slot = slots[i];
                if (slot == null) continue;
                slot.transform.localPosition = _stagingRestPositions[i];
                IndustrialItemVisuals.ApplyItemToSlot(slot, 0, 0f);
            }
        }

        private static void SetMatColor(Material mat, Color baseCol, Color emisCol)
        {
            if (mat == null) return;
            if (mat.HasProperty("_Color")) mat.color = baseCol;
            if (mat.HasProperty("_EmissionColor"))
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", emisCol);
            }
        }
    }
}
