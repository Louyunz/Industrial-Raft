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
        private void ApplyChemicalElectrolyzerVisuals(float dt, bool active)
        {
            // 容错：若读档后发现阴极板上仍有待剥离电解晶且已无待加工原料，自动启动桁车吊运剥片流程
            if (_elecStage == ElectrolyzerHarvestStage.Idle && _moltenCount > 0 && !CanProcessNextBatch)
            {
                StartElectrolyzerHarvestSequence();
            }

            // 1. 酸雾洗涤塔排气粒子（电解进行或刚吊出阴极时持续排雾）
            bool shouldMist = active || _elecStage == ElectrolyzerHarvestStage.LiftingCathodes;
            if (elecMistPS != null)
            {
                if (shouldMist)
                {
                    if (!elecMistPS.gameObject.activeSelf)
                    {
                        elecMistPS.gameObject.SetActive(true);
                    }
                    var emis = elecMistPS.emission;
                    emis.enabled = true;
                    emis.rateOverTimeMultiplier = active ? 9.0f : 4.5f;
                    if (!elecMistPS.isPlaying)
                    {
                        elecMistPS.Play(true);
                    }
                }
                else if (elecMistPS.isPlaying)
                {
                    elecMistPS.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                }
            }

            // 2. 4 阶段顺序收获状态机：LiftingCathodes -> TranslatingToStripper -> StrippingCrystals -> ReturningCrane -> Idle
            if (dt > 0f && _elecStage != ElectrolyzerHarvestStage.Idle)
            {
                _elecStageTimer += dt;
                if (_elecStage == ElectrolyzerHarvestStage.LiftingCathodes)
                {
                    if (_elecStageTimer >= ElecLiftDuration)
                    {
                        _elecStage = ElectrolyzerHarvestStage.TranslatingToStripper;
                        _elecStageTimer = 0f;
                    }
                }
                else if (_elecStage == ElectrolyzerHarvestStage.TranslatingToStripper)
                {
                    if (_elecStageTimer >= ElecTranslateDuration)
                    {
                        _elecStage = ElectrolyzerHarvestStage.StrippingCrystals;
                        _elecStageTimer = 0f;
                        _elecStripTriggeredThisStep = false;
                    }
                }
                else if (_elecStage == ElectrolyzerHarvestStage.StrippingCrystals)
                {
                    float stepRatio = _elecStageTimer / ElecStripStepDuration;
                    if (stepRatio >= 0.65f && !_elecStripTriggeredThisStep)
                    {
                        _elecStripTriggeredThisStep = true;
                        int stepIdx = _elecPendingVisualDone + 1;
                        int targetTransferred = (stepIdx >= _elecPendingVisualSteps)
                            ? _elecPendingTotal
                            : Mathf.CeilToInt((float)_elecPendingTotal * stepIdx / _elecPendingVisualSteps);
                        int delta = Mathf.Clamp(targetTransferred - _elecPendingTransferred, 0, _moltenCount);
                        if (delta > 0 && _moltenItemIndex != 0)
                        {
                            _outputItemIndex = _moltenItemIndex;
                            _outputCount = Mathf.Min(MaxOutputBuffer, _outputCount + delta);
                            _moltenCount -= delta;
                            _elecPendingTransferred += delta;
                        }
                    }

                    if (_elecStageTimer >= ElecStripStepDuration)
                    {
                        _elecPendingVisualDone++;
                        _elecStageTimer = 0f;
                        _elecStripTriggeredThisStep = false;
                        if (_elecPendingVisualDone >= _elecPendingVisualSteps || _moltenCount <= 0)
                        {
                            if (_moltenCount > 0 && _moltenItemIndex != 0)
                            {
                                _outputItemIndex = _moltenItemIndex;
                                _outputCount = Mathf.Min(MaxOutputBuffer, _outputCount + _moltenCount);
                            }
                            _moltenCount = 0;
                            _moltenItemIndex = 0;
                            _elecStage = ElectrolyzerHarvestStage.ReturningCrane;
                            _elecStageTimer = 0f;
                        }
                    }
                }
                else if (_elecStage == ElectrolyzerHarvestStage.ReturningCrane)
                {
                    if (_elecStageTimer >= ElecReturnDuration)
                    {
                        _elecStage = ElectrolyzerHarvestStage.Idle;
                        _elecStageTimer = 0f;
                    }
                }
            }

            // 3. 桁车水平移动、阴极板组垂直起吊、液压剥片钳行程与阴极结晶层同步
            float travelZ = 0f;
            float liftY = 0f;
            float jawOffsetY = 0f;
            bool showCrystals = false;

            if (_elecStage == ElectrolyzerHarvestStage.LiftingCathodes)
            {
                float t = Mathf.Clamp01(_elecStageTimer / ElecLiftDuration);
                liftY = Mathf.SmoothStep(0f, ElecCathodeMaxLiftY, t);
                showCrystals = true;
            }
            else if (_elecStage == ElectrolyzerHarvestStage.TranslatingToStripper)
            {
                float t = Mathf.Clamp01(_elecStageTimer / ElecTranslateDuration);
                travelZ = Mathf.SmoothStep(0f, ElecHoistTravelZ, t);
                liftY = ElecCathodeMaxLiftY;
                showCrystals = true;
            }
            else if (_elecStage == ElectrolyzerHarvestStage.StrippingCrystals)
            {
                travelZ = ElecHoistTravelZ;
                liftY = ElecCathodeStripY;
                float st = Mathf.Clamp01(_elecStageTimer / ElecStripStepDuration);
                jawOffsetY = st < 0.65f
                    ? Mathf.SmoothStep(0f, ElecStripperStrokeY, st / 0.65f)
                    : Mathf.SmoothStep(ElecStripperStrokeY, 0f, (st - 0.65f) / 0.35f);
                showCrystals = _moltenCount > 0;
            }
            else if (_elecStage == ElectrolyzerHarvestStage.ReturningCrane)
            {
                float t = Mathf.Clamp01(_elecStageTimer / ElecReturnDuration);
                if (t < 0.25f)
                {
                    travelZ = ElecHoistTravelZ;
                    liftY = Mathf.SmoothStep(ElecCathodeStripY, ElecCathodeMaxLiftY, t / 0.25f);
                }
                else if (t < 0.70f)
                {
                    travelZ = Mathf.SmoothStep(ElecHoistTravelZ, 0f, (t - 0.25f) / 0.45f);
                    liftY = ElecCathodeMaxLiftY;
                }
                else
                {
                    travelZ = 0f;
                    liftY = Mathf.SmoothStep(ElecCathodeMaxLiftY, 0f, (t - 0.70f) / 0.30f);
                }
                showCrystals = false;
            }
            else
            {
                // 空闲或电解析出中：阴极板浸入电解液槽内，随电解进度或机内累积结晶逐渐显现
                showCrystals = _moltenCount > 0 || (active && ProgressRatio > 0.25f);
            }

            if (elecHoistTravelPivot != null)
            {
                elecHoistTravelPivot.localPosition = new Vector3(0f, 0f, travelZ);
            }
            if (elecCathodeLiftPivot != null)
            {
                elecCathodeLiftPivot.localPosition = new Vector3(0f, liftY, 0f);
            }
            if (elecStripperJawsPivot != null)
            {
                elecStripperJawsPivot.localPosition = new Vector3(0f, jawOffsetY, 0f);
            }

            if (elecCathodeCrystalsRenderer != null)
            {
                if (elecCathodeCrystalsRenderer.gameObject.activeSelf != showCrystals)
                {
                    elecCathodeCrystalsRenderer.gameObject.SetActive(showCrystals);
                }
                if (showCrystals && _elecCathodeCrystalsMat != null)
                {
                    float glow = active ? (0.45f + 0.25f * Mathf.Sin(Time.time * 14f)) : 0.22f;
                    Color baseCol = new Color(0.76f, 0.86f, 0.96f, 1f);
                    SetMatColor(_elecCathodeCrystalsMat, baseCol, new Color(0.42f, 0.56f, 0.95f, 1f) * glow);
                }
            }

            // 4. 通用独立物料模型刷新（酸浸溶料槽原料槽 + 左侧 9 滚筒暂存区成品队列推进动画）
            if (elecInputSlotRenderer != null)
            {
                IndustrialItemVisuals.ApplyItemToSlot(elecInputSlotRenderer, _inputCount > 0 ? _inputItemIndex : 0, 0f);
            }
            UpdateStagingConveyorVisuals(elecStagingSlotRenderers, dt, 0f);
        }
    }
}
