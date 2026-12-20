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
        private void ApplyOreCrusherVisuals(float dt, bool active)
        {
            bool isCrushing = active && _crusherChamberCount > 0;
            bool isFeeding = active && _crusherTransitCount > 0;

            // 1. 仅当矿石实际进入破碎腔（isCrushing）时全速运转并摆动动颚；仅上料爬坡时电机低速预转、动颚不空摆
            if (isCrushing)
            {
                float flywheelSpeed = 420f; // deg/s
                if (crusherFlywheelPivot != null)
                {
                    crusherFlywheelPivot.Rotate(Vector3.forward, flywheelSpeed * dt, Space.Self);
                }
                if (crusherRearSheavePivot != null)
                {
                    crusherRearSheavePivot.Rotate(Vector3.forward, flywheelSpeed * dt, Space.Self);
                }
                if (crusherMotorPulleyPivot != null)
                {
                    crusherMotorPulleyPivot.Rotate(Vector3.forward, flywheelSpeed * 2.85f * dt, Space.Self);
                }
                if (crusherMovingJawPivot != null)
                {
                    _crusherJawPhase += dt * 15.0f;
                    float swingDeg = Mathf.Sin(_crusherJawPhase) * 5.2f;
                    crusherMovingJawPivot.localRotation = Quaternion.Euler(0f, 0f, swingDeg);
                }
            }
            else
            {
                if (isFeeding)
                {
                    float idleSpin = 90f;
                    if (crusherFlywheelPivot != null) crusherFlywheelPivot.Rotate(Vector3.forward, idleSpin * dt, Space.Self);
                    if (crusherRearSheavePivot != null) crusherRearSheavePivot.Rotate(Vector3.forward, idleSpin * dt, Space.Self);
                    if (crusherMotorPulleyPivot != null) crusherMotorPulleyPivot.Rotate(Vector3.forward, idleSpin * 2.85f * dt, Space.Self);
                }
                if (crusherMovingJawPivot != null)
                {
                    crusherMovingJawPivot.localRotation = Quaternion.Slerp(
                        crusherMovingJawPivot.localRotation,
                        Quaternion.identity,
                        Mathf.Clamp01(dt * 8f));
                }
            }

            // 2. 破碎腔扬尘粒子：仅当破碎腔内有矿石正在破碎时开启
            if (crusherDustPS != null)
            {
                if (isCrushing)
                {
                    if (!crusherDustPS.gameObject.activeSelf) crusherDustPS.gameObject.SetActive(true);
                    ParticleSystem.EmissionModule em = crusherDustPS.emission;
                    em.enabled = true;
                    if (!crusherDustPS.isPlaying) crusherDustPS.Play();
                }
                else if (crusherDustPS.isPlaying)
                {
                    crusherDustPS.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                }
            }

            // 3. 进料口临时存储槽：仅反映临时进料仓（_inputCount）中剩余待上料的矿石
            if (crusherInputSlotRenderer != null)
            {
                IndustrialItemVisuals.ApplyItemToSlot(
                    crusherInputSlotRenderer,
                    (_inputCount > 0 && _inputItemIndex != 0) ? _inputItemIndex : 0,
                    0f);
            }

            // 4. 倾斜振动给料机传送槽：严格与 _crusherTransitCount / _crusherTransitProgress 绑定（绝不凭空循环刷矿）
            if (crusherFeedTravelRenderers != null && crusherFeedTravelRenderers.Length > 0)
            {
                bool showTransit = _crusherTransitCount > 0 && _crusherTransitItemIndex != 0;
                for (int f = 0; f < crusherFeedTravelRenderers.Length; f++)
                {
                    MeshRenderer slot = crusherFeedTravelRenderers[f];
                    if (slot == null) continue;
                    if (f > 0 || !showTransit)
                    {
                        IndustrialItemVisuals.ApplyItemToSlot(slot, 0, 0f);
                        continue;
                    }

                    float u = Mathf.Clamp01(_crusherTransitProgress);
                    Vector3 pos;
                    float scale = 1.0f;
                    if (u < 0.78f)
                    {
                        // 沿 34° 倾斜振动给料槽爬坡（Unity X: -1.82 -> -0.52, Y: 0.65 -> 1.48, Z: -0.08）
                        float t = u / 0.78f;
                        float vibeY = active ? (Mathf.Abs(Mathf.Sin(u * 26f * Mathf.PI)) * 0.018f) : 0f;
                        float vibeZ = active ? (Mathf.Sin(u * 13f * Mathf.PI) * 0.022f) : 0f;
                        pos = new Vector3(
                            Mathf.Lerp(-1.82f, -0.52f, t),
                            Mathf.Lerp(IndustrialItemVisuals.StandardConveyorSurfaceY, 1.48f, t) + vibeY,
                            -0.08f + vibeZ);
                        if (u < 0.08f)
                        {
                            scale = Mathf.Lerp(0.45f, 1.0f, u / 0.08f);
                        }
                        slot.transform.localRotation = Quaternion.Euler(
                            t * 140f,
                            t * 90f,
                            -34f + (active ? Mathf.Sin(u * 30f) * 7f : 0f));
                    }
                    else
                    {
                        // 越过上唇沿抛物线坠落进颚破破碎腔（Unity X: -0.52 -> -0.22, Z: -0.08 -> -0.15）
                        float p = (u - 0.78f) / 0.22f;
                        float arcY = 1.48f + 0.14f * Mathf.Sin(p * Mathf.PI) - 0.34f * p * p;
                        pos = new Vector3(
                            Mathf.Lerp(-0.52f, -0.22f, p),
                            arcY,
                            Mathf.Lerp(-0.08f, -0.15f, p));
                        scale = Mathf.Lerp(1.0f, 0.80f, p * p);
                        slot.transform.localRotation = Quaternion.Euler(
                            140f + p * 200f,
                            90f + p * 110f,
                            -34f - p * 150f);
                    }

                    slot.transform.localPosition = pos;
                    slot.transform.localScale = Vector3.one * scale;
                    IndustrialItemVisuals.ApplyItemToSlot(slot, _crusherTransitItemIndex, 0f);
                }
            }

            // 5. 颚破破碎腔内部待碎矿石：仅当 _crusherChamberCount > 0 时显示，并随破碎进度由整块逐步碎裂缩小
            if (crusherChamberOreRenderers != null && crusherChamberOreRenderers.Length > 0)
            {
                bool showChamberOre = _crusherChamberCount > 0 && _crusherChamberItemIndex != 0;
                float prog = ProgressRatio;
                float jawSin = isCrushing ? Mathf.Sin(_crusherJawPhase) : 0f;
                float squeeze01 = Mathf.Clamp01(jawSin);
                for (int c = 0; c < crusherChamberOreRenderers.Length; c++)
                {
                    MeshRenderer slot = crusherChamberOreRenderers[c];
                    if (slot == null) continue;

                    bool slotVisible = false;
                    float baseScale = 1.0f;
                    if (showChamberOre)
                    {
                        if (prog < 0.35f)
                        {
                            // 刚落入料斗：1 块完整原矿位于中心受压
                            slotVisible = (c == 1);
                            baseScale = 1.04f;
                        }
                        else if (prog < 0.70f)
                        {
                            // 破碎中段：裂解为 2 块中等碎矿翻滚挤压
                            slotVisible = (c == 0 || c == 2);
                            baseScale = 0.78f;
                        }
                        else
                        {
                            // 破碎尾声：碎成 3 块细小碎石并向下沉降排出
                            slotVisible = true;
                            float tailT = Mathf.Clamp01((prog - 0.70f) / 0.30f);
                            baseScale = Mathf.Lerp(0.64f, 0.42f, tailT);
                        }
                    }

                    if (!slotVisible)
                    {
                        IndustrialItemVisuals.ApplyItemToSlot(slot, 0, 0f);
                        continue;
                    }

                    float phaseOffset = c * 1.15f;
                    float baseZ = -0.32f + c * 0.16f;
                    float sinkY = Mathf.Lerp(0f, -0.14f, prog);
                    float baseY = ((c == 1) ? 1.40f : 1.32f) + sinkY;
                    float joltY = isCrushing ? (Mathf.Abs(Mathf.Sin(_crusherJawPhase + phaseOffset)) * 0.06f) : 0f;
                    float shiftX = isCrushing ? (-0.21f - squeeze01 * 0.045f + Mathf.Sin(_crusherJawPhase * 0.5f + phaseOffset) * 0.015f) : -0.21f;
                    float shiftZ = baseZ + (isCrushing ? Mathf.Cos(_crusherJawPhase * 0.7f + phaseOffset) * 0.025f : 0f);

                    slot.transform.localPosition = new Vector3(shiftX, baseY + joltY, shiftZ);
                    float sx = baseScale * (1f - squeeze01 * 0.16f);
                    float syz = baseScale * (1f + squeeze01 * 0.07f);
                    slot.transform.localScale = new Vector3(sx, syz, syz);
                    if (isCrushing)
                    {
                        float tumble = _crusherJawPhase * 28f + c * 110f;
                        slot.transform.localRotation = Quaternion.Euler(tumble * 0.8f, tumble * 1.1f, tumble * 0.6f);
                    }
                    IndustrialItemVisuals.ApplyItemToSlot(slot, _crusherChamberItemIndex, 0f);
                }
            }

            // 6. 左侧 9 滚筒出料暂存台队列推进动画（已有矿粉先向出口平推，新增矿粉逐个滚上传送带）
            UpdateStagingConveyorVisuals(crusherStagingSlotRenderers, dt, 0f);
        }
    }
}
