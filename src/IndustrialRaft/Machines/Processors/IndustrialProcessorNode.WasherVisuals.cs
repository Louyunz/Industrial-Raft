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
        private void ApplyOreWasherVisuals(float dt, bool active)
        {
            // 容错：若读档后发现机内有未排出的洗选精矿且已无待加工原料，自动启动顺序出料流程
            if (_washerStage == WasherDischargeStage.Idle && _moltenCount > 0 && !CanProcessNextBatch)
            {
                StartWasherDischargeSequence();
            }

            // 1. 调浆搅拌桨与湿式永磁转鼓旋转联动
            bool drumSpinning = active || _washerStage == WasherDischargeStage.Separating;
            if (dt > 0f)
            {
                if (washerAgitatorPivot != null && active)
                {
                    washerAgitatorPivot.Rotate(Vector3.up, 340f * dt, Space.Self);
                }
                if (washerDrumPivot != null && drumSpinning)
                {
                    float rpmDeg = (_washerStage == WasherDischargeStage.Separating) ? 150f : 95f;
                    washerDrumPivot.Rotate(Vector3.right, rpmDeg * dt, Space.Self);
                }
            }

            // 2. 高压喷淋水花粒子（克隆自原版 Sprinkler/MotorWheel ParticleSystem，World 空间模拟）
            if (washerSteamPS != null)
            {
                if (drumSpinning)
                {
                    if (!washerSteamPS.gameObject.activeSelf)
                    {
                        washerSteamPS.gameObject.SetActive(true);
                    }
                    var emis = washerSteamPS.emission;
                    emis.enabled = true;
                    if (!washerSteamPS.isPlaying)
                    {
                        washerSteamPS.Play(true);
                    }
                }
                else if (washerSteamPS.isPlaying)
                {
                    washerSteamPS.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                }
            }

            // 3. 调浆筒液面视觉状态
            if (_washerMixSlurryMat != null)
            {
                if (active)
                {
                    float pulse = 0.85f + 0.25f * Mathf.Sin(Time.time * 12f);
                    Color c = new Color(0.16f, 0.56f, 0.62f, 1f);
                    SetMatColor(_washerMixSlurryMat, c, c * (0.45f * pulse));
                }
                else
                {
                    SetMatColor(_washerMixSlurryMat, new Color(0.12f, 0.30f, 0.34f, 1f), Color.black);
                }
            }

            // 4. 顺序出料 3 阶段状态机：Separating -> Dewatering -> ScrapingToRollers -> Idle
            if (dt > 0f && _washerStage != WasherDischargeStage.Idle)
            {
                _washerStageTimer += dt;
                if (_washerStage == WasherDischargeStage.Separating)
                {
                    if (_washerStageTimer >= WasherSeparateDuration)
                    {
                        _washerStage = WasherDischargeStage.Dewatering;
                        _washerStageTimer = 0f;
                    }
                }
                else if (_washerStage == WasherDischargeStage.Dewatering)
                {
                    if (_washerStageTimer >= WasherDewaterDuration)
                    {
                        _washerStage = WasherDischargeStage.ScrapingToRollers;
                        _washerStageTimer = 0f;
                        _washerScrapeTriggeredThisStep = false;
                    }
                }
                else if (_washerStage == WasherDischargeStage.ScrapingToRollers)
                {
                    float stepRatio = _washerStageTimer / WasherScrapeStepDuration;
                    if (stepRatio >= 0.65f && !_washerScrapeTriggeredThisStep)
                    {
                        _washerScrapeTriggeredThisStep = true;
                        int stepIdx = _washerPendingVisualDone + 1;
                        int targetTransferred = (stepIdx >= _washerPendingVisualSteps)
                            ? _washerPendingTotal
                            : Mathf.CeilToInt((float)_washerPendingTotal * stepIdx / _washerPendingVisualSteps);
                        int delta = Mathf.Clamp(targetTransferred - _washerPendingTransferred, 0, _moltenCount);
                        if (delta > 0 && _moltenItemIndex != 0)
                        {
                            _outputItemIndex = _moltenItemIndex;
                            _outputCount = Mathf.Min(MaxOutputBuffer, _outputCount + delta);
                            _moltenCount -= delta;
                            _washerPendingTransferred += delta;
                        }
                    }

                    if (_washerStageTimer >= WasherScrapeStepDuration)
                    {
                        _washerPendingVisualDone++;
                        _washerStageTimer = 0f;
                        _washerScrapeTriggeredThisStep = false;
                        if (_washerPendingVisualDone >= _washerPendingVisualSteps || _moltenCount <= 0)
                        {
                            if (_moltenCount > 0 && _moltenItemIndex != 0)
                            {
                                _outputItemIndex = _moltenItemIndex;
                                _outputCount = Mathf.Min(MaxOutputBuffer, _outputCount + _moltenCount);
                            }
                            _moltenCount = 0;
                            _moltenItemIndex = 0;
                            _washerStage = WasherDischargeStage.Idle;
                            _washerStageTimer = 0f;
                        }
                    }
                }
            }

            // 5. 精矿斜槽液流、脱水池液位与往复刮板位置同步
            bool showStream = (_washerStage == WasherDischargeStage.Separating);
            if (washerSlurryStreamRenderer != null && washerSlurryStreamRenderer.gameObject.activeSelf != showStream)
            {
                washerSlurryStreamRenderer.gameObject.SetActive(showStream);
            }
            if (showStream && _washerSlurryStreamMat != null)
            {
                float flowPulse = 0.85f + 0.30f * Mathf.Sin(Time.time * 16f);
                Color streamCol = new Color(0.18f, 0.62f, 0.68f, 1f);
                SetMatColor(_washerSlurryStreamMat, streamCol, streamCol * (0.95f * flowPulse));
            }

            bool showBasinFill = (_washerStage != WasherDischargeStage.Idle);
            if (washerBasinFillRenderer != null && washerBasinFillRenderer.gameObject.activeSelf != showBasinFill)
            {
                washerBasinFillRenderer.gameObject.SetActive(showBasinFill);
            }
            if (washerBasinFillPivot != null)
            {
                if (_washerStage == WasherDischargeStage.Separating)
                {
                    float t = Mathf.Clamp01(_washerStageTimer / WasherSeparateDuration);
                    washerBasinFillPivot.localPosition = new Vector3(0.10f, 0.615f, 1.05f);
                    washerBasinFillPivot.localScale = new Vector3(1f, Mathf.Lerp(0.08f, 1.0f, t), 1f);
                    if (_washerBasinFillMat != null)
                    {
                        Color wetCol = new Color(0.18f, 0.50f, 0.56f, 1f);
                        SetMatColor(_washerBasinFillMat, wetCol, wetCol * 0.35f);
                    }
                }
                else if (_washerStage == WasherDischargeStage.Dewatering)
                {
                    float t = Mathf.Clamp01(_washerStageTimer / WasherDewaterDuration);
                    float jx = Mathf.Sin(Time.time * 48f) * 0.008f;
                    float jz = Mathf.Cos(Time.time * 52f) * 0.006f;
                    washerBasinFillPivot.localPosition = new Vector3(0.10f + jx, 0.615f, 1.05f + jz);
                    washerBasinFillPivot.localScale = new Vector3(1f, Mathf.Lerp(1.0f, 0.82f, t), 1f);
                    if (_washerBasinFillMat != null)
                    {
                        Color c = Color.Lerp(new Color(0.18f, 0.50f, 0.56f, 1f), new Color(0.22f, 0.32f, 0.35f, 1f), t);
                        SetMatColor(_washerBasinFillMat, c, c * (0.30f * (1f - t)));
                    }
                }
                else if (_washerStage == WasherDischargeStage.ScrapingToRollers)
                {
                    float remFrac = _washerPendingVisualSteps > 0
                        ? Mathf.Clamp01(1f - (float)_washerPendingVisualDone / _washerPendingVisualSteps)
                        : 0f;
                    washerBasinFillPivot.localPosition = new Vector3(0.10f, 0.615f, 1.05f);
                    washerBasinFillPivot.localScale = new Vector3(1f, Mathf.Max(0.12f, remFrac * 0.82f), 1f);
                }
            }

            if (washerScraperPivot != null)
            {
                if (_washerStage == WasherDischargeStage.ScrapingToRollers)
                {
                    float st = Mathf.Clamp01(_washerStageTimer / WasherScrapeStepDuration);
                    float offsetX = st < 0.65f
                        ? Mathf.SmoothStep(0f, WasherScraperStrokeX, st / 0.65f)
                        : Mathf.SmoothStep(WasherScraperStrokeX, 0f, (st - 0.65f) / 0.35f);
                    washerScraperPivot.localPosition = new Vector3(offsetX, 0f, 0f);
                }
                else
                {
                    washerScraperPivot.localPosition = Vector3.zero;
                }
            }

            // 6. 通用独立物料模型刷新（调浆筒原料槽 + 左侧 9 滚筒暂存区成品队列推进动画）
            if (washerInputSlotRenderer != null)
            {
                IndustrialItemVisuals.ApplyItemToSlot(washerInputSlotRenderer, _inputCount > 0 ? _inputItemIndex : 0, 0f);
            }
            UpdateStagingConveyorVisuals(washerStagingSlotRenderers, dt, 0f);
        }
    }
}
