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
        private void ApplyElectricArcFurnaceVisuals(float dt, bool active, bool impendingExplosion)
        {
            if (dt > 0f && _conveyorSlideTimer > 0f)
            {
                _conveyorSlideTimer = Mathf.Max(0f, _conveyorSlideTimer - dt);
                if (_conveyorSlideTimer <= 0f)
                {
                    _slidingOutputItemIndex = 0;
                }
            }
            if (dt > 0f && _recentCutHeat > 0f)
            {
                _recentCutHeat = Mathf.Max(0f, _recentCutHeat - dt * 0.35f);
            }

            // 容错：若读档后发现炉内有未浇注的熔融金属且已无待加工原料，自动启动浇注切割流程
            if (_castStage == FurnaceCastStage.Idle && _moltenCount > 0 && !CanProcessNextBatch)
            {
                StartFurnaceCastSequence();
            }

            // 推进连铸连切 4 阶段状态机：Pouring -> Cooling -> FeedingAndCutting -> Idle
            float bladeOffsetY = 0f;
            float billetOffsetX = BilletStartX;
            float billetScaleX = 1f;
            float billetScaleY = 1f;
            float billetHeat = 0f;
            bool showBillet = false;

            if (_castStage != FurnaceCastStage.Idle)
            {
                if (dt > 0f)
                {
                    _castStageTimer += dt;
                }

                if (_castStage == FurnaceCastStage.Pouring)
                {
                    float pourT = Mathf.Clamp01(_castStageTimer / PourPhaseDuration);
                    showBillet = true;
                    billetOffsetX = BilletStartX;
                    billetScaleX = 1f;
                    billetScaleY = Mathf.Lerp(0.12f, 1.0f, pourT);
                    billetHeat = 1.0f;

                    if (_castStageTimer >= PourPhaseDuration)
                    {
                        _castStage = FurnaceCastStage.Cooling;
                        _castStageTimer = 0f;
                    }
                }
                else if (_castStage == FurnaceCastStage.Cooling)
                {
                    float coolT = Mathf.Clamp01(_castStageTimer / CoolPhaseDuration);
                    showBillet = true;
                    billetOffsetX = BilletStartX;
                    billetScaleX = 1f;
                    billetScaleY = 1f;
                    // 从炽热熔融橙红(1.0)平滑冷却至暗红余温金属坯(0.24)
                    billetHeat = Mathf.Lerp(1.0f, 0.24f, coolT);

                    if (_castStageTimer >= CoolPhaseDuration)
                    {
                        _castStage = FurnaceCastStage.FeedingAndCutting;
                        _castStageTimer = 0f;
                        _cutTriggeredThisStep = false;
                    }
                }
                else if (_castStage == FurnaceCastStage.FeedingAndCutting)
                {
                    float stepT = Mathf.Clamp01(_castStageTimer / CutStepDuration);
                    int totalSteps = Mathf.Max(1, _pendingCutVisualSteps);
                    float remainFracBefore = Mathf.Max(0.15f, 1f - ((float)_pendingCutVisualDone / totalSteps));
                    float remainFracAfter = Mathf.Max(0f, 1f - ((float)(_pendingCutVisualDone + 1) / totalSteps));

                    // 0.00 -> 0.52：冷却铸坯沿轨道向切割机（Unity X = -0.06）推进送坯
                    // 0.52 -> 0.72：液压剪切刀头快速下压切断铸坯
                    // 0.72 -> 1.00：刀头抬起复位，准备下一刀
                    if (stepT < 0.52f)
                    {
                        float feedT = stepT / 0.52f;
                        float smoothFeed = feedT * feedT * (3f - 2f * feedT);
                        showBillet = true;
                        billetScaleX = remainFracBefore;
                        // 铸坯前端（右缘）从浇注池平滑推送至穿过切割机刃口
                        float startX = BilletStartX + (1f - remainFracBefore) * 0.24f;
                        float targetX = CutterWorldLocalX - (0.38f * remainFracBefore) + 0.14f;
                        billetOffsetX = Mathf.Lerp(startX, targetX, smoothFeed);
                        billetHeat = 0.22f;
                        bladeOffsetY = 0f;
                    }
                    else if (stepT < 0.72f)
                    {
                        float cutT = (stepT - 0.52f) / 0.20f;
                        bladeOffsetY = Mathf.Lerp(0f, CutterBladeStrokeY, cutT);
                        showBillet = true;
                        billetScaleX = _cutTriggeredThisStep ? remainFracAfter : remainFracBefore;
                        billetOffsetX = CutterWorldLocalX - (0.38f * billetScaleX) + (_cutTriggeredThisStep ? -0.02f : 0.14f);
                        billetHeat = 0.20f;

                        // 刀头触底瞬间：真正切断 1 份产物 -> 飞溅切割火花 -> 暂存区出现独立金属锭！
                        if (!_cutTriggeredThisStep && cutT >= 0.75f)
                        {
                            _cutTriggeredThisStep = true;
                            TransferOneCutStepToOutput();
                            for (int sp = 0; sp < 5; sp++)
                            {
                                SpawnFurnaceSpark(2, false);
                            }
                        }
                    }
                    else
                    {
                        float retT = (stepT - 0.72f) / 0.28f;
                        bladeOffsetY = Mathf.Lerp(CutterBladeStrokeY, 0f, retT);
                        showBillet = remainFracAfter > 0.02f;
                        billetScaleX = remainFracAfter;
                        billetOffsetX = CutterWorldLocalX - (0.38f * remainFracAfter) - 0.02f;
                        billetHeat = 0.18f;
                    }

                    if (_castStageTimer >= CutStepDuration)
                    {
                        if (!_cutTriggeredThisStep)
                        {
                            _cutTriggeredThisStep = true;
                            TransferOneCutStepToOutput();
                        }
                        _pendingCutVisualDone++;
                        _castStageTimer = 0f;
                        _cutTriggeredThisStep = false;

                        if (_pendingCutVisualDone >= totalSteps || _moltenCount <= 0)
                        {
                            // 兜底转出任何剩余尾数，结束切割流程
                            FlushRemainingMoltenToOutput();
                            _castStage = FurnaceCastStage.Idle;
                            showBillet = false;
                            bladeOffsetY = 0f;
                        }
                    }
                }
            }

            bool isPouring = _castStage == FurnaceCastStage.Pouring;

            // A. 炉盖开合与三相电极升降时序联动（3x2 规模）：
            //    运行时（非浇注阶段）：炉盖先合拢至 0°，随后电极下插至 0.0m；
            //    整批完成后/待机时：电极先升起至 ElectrodeMaxLiftY 避让炉盖，随后炉盖向后掀开至 -68°。
            bool wantClosed = active && !isPouring;
            if (wantClosed)
            {
                _lidOpenAngle = Mathf.MoveTowards(_lidOpenAngle, 0f, (dt > 0f ? dt : 0.016f) * 185f);
                if (_lidOpenAngle > -16f)
                {
                    _electrodeLiftY = Mathf.MoveTowards(_electrodeLiftY, 0f, (dt > 0f ? dt : 0.016f) * 2.3f);
                }
            }
            else
            {
                _electrodeLiftY = Mathf.MoveTowards(_electrodeLiftY, ElectrodeMaxLiftY, (dt > 0f ? dt : 0.016f) * 2.8f);
                if (_electrodeLiftY > ElectrodeMaxLiftY * 0.58f)
                {
                    _lidOpenAngle = Mathf.MoveTowards(_lidOpenAngle, -68f, (dt > 0f ? dt : 0.016f) * 165f);
                }
            }

            if (furnaceLidPivot != null)
            {
                furnaceLidPivot.localRotation = Quaternion.Euler(_lidOpenAngle, 0f, 0f);
            }
            if (furnaceElectrodePivot != null)
            {
                Vector3 lp = furnaceElectrodePivot.localPosition;
                furnaceElectrodePivot.localPosition = new Vector3(lp.x, _electrodeLiftY, lp.z);
            }
            if (furnaceCutterBladePivot != null)
            {
                furnaceCutterBladePivot.localPosition = new Vector3(0f, bladeOffsetY, 0f);
            }

            // B. 炉膛内通用独立原料模型（待机开盖/装料时清晰可见，使用 IndustrialItemVisuals 统一模型库）
            if (furnaceInputSlotRenderer != null)
            {
                int inVisualIdx = (_inputCount > 0 && _inputItemIndex != 0) ? _inputItemIndex : 0;
                IndustrialItemVisuals.ApplyItemToSlot(furnaceInputSlotRenderer, inVisualIdx, 0f);
            }

            // C. 熔融金属液流（仅在整批完成后的浇注阶段从开口出铁口倾泻入浇注池）
            int activePourItemIdx = _lastPouredItemIndex != 0 ? _lastPouredItemIndex : (_moltenItemIndex != 0 ? _moltenItemIndex : _outputItemIndex);
            if (furnaceMoltenStreamRenderer != null)
            {
                if (furnaceMoltenStreamRenderer.gameObject.activeSelf != isPouring)
                {
                    furnaceMoltenStreamRenderer.gameObject.SetActive(isPouring);
                }
                if (isPouring && _moltenStreamMat != null)
                {
                    float pulse = 0.88f + 0.24f * Mathf.Sin(Time.time * 24f);
                    Color moltenCol = GetMoltenColorForItem(activePourItemIdx);
                    SetMatColor(_moltenStreamMat, moltenCol, moltenCol * (2.8f * pulse));
                }
            }

            // D. 浇注池内熔融/冷却/送坯金属铸坯（先浇注升满 -> 冷却变暗 -> 向切割机移动送坯并逐刀缩短）
            if (furnaceMoldFillRenderer != null)
            {
                if (furnaceMoldFillRenderer.gameObject.activeSelf != showBillet)
                {
                    furnaceMoldFillRenderer.gameObject.SetActive(showBillet);
                }
                if (showBillet)
                {
                    if (furnaceBilletPivot != null)
                    {
                        furnaceBilletPivot.localPosition = new Vector3(billetOffsetX, 0.62f, 0.88f);
                        furnaceBilletPivot.localScale = new Vector3(Mathf.Max(0.02f, billetScaleX), billetScaleY, 1f);
                    }
                    if (_moldFillMat != null)
                    {
                        Color cooledCol = GetOutputBaseColor(activePourItemIdx);
                        Color hotCol = GetMoltenColorForItem(activePourItemIdx);
                        Color curBase = Color.Lerp(cooledCol, hotCol, billetHeat * 0.90f);
                        Color curEmis = hotCol * (billetHeat * billetHeat * 2.8f);
                        SetMatColor(_moldFillMat, curBase, curEmis);
                    }
                }
            }

            // E. 切割机后方冷却暂存滚筒区：已有金属锭先向出口平推，刚切下的新锭带余温逐个滑上传送带
            UpdateStagingConveyorVisuals(furnaceStagingSlotRenderers, dt, _recentCutHeat);

            // F. 传送带输出滑出动画（接入传送带提取时，单块独立成品沿滚筒滑向标准化出口门）
            if (furnaceOutputSlidePivot != null)
            {
                float slideX = 0f;
                if (_conveyorSlideTimer > 0f)
                {
                    float st = 1f - (_conveyorSlideTimer / ConveyorSlideDuration);
                    slideX = Mathf.Lerp(0f, ConveyorSlideDistX, st * st * (3f - 2f * st));
                }
                furnaceOutputSlidePivot.localPosition = new Vector3(slideX, 0f, 0f);
            }
            if (furnaceSlidingSlotRenderer != null)
            {
                int slideIdx = _conveyorSlideTimer > 0f ? _slidingOutputItemIndex : 0;
                IndustrialItemVisuals.ApplyItemToSlot(furnaceSlidingSlotRenderer, slideIdx, 0f);
            }

            // G. 原版风格烟囱粒子烟雾 + 电弧/浇注/切割火花
            bool electrodesInserted = active && _electrodeLiftY < 0.18f;
            bool shouldSmoke = electrodesInserted || impendingExplosion;
            if (furnaceChimneySmokePS != null)
            {
                if (shouldSmoke)
                {
                    if (!furnaceChimneySmokePS.gameObject.activeSelf)
                    {
                        furnaceChimneySmokePS.gameObject.SetActive(true);
                    }
                    var emis = furnaceChimneySmokePS.emission;
                    emis.enabled = true;
                    emis.rateOverTimeMultiplier = impendingExplosion ? 22f : 7.5f;
                    if (!furnaceChimneySmokePS.isPlaying)
                    {
                        furnaceChimneySmokePS.Play(true);
                    }
                }
                else if (furnaceChimneySmokePS.isPlaying)
                {
                    furnaceChimneySmokePS.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                }
            }

            if (dt > 0f)
            {
                if (electrodesInserted || impendingExplosion)
                {
                    _sparkSpawnTimer -= dt;
                    if (_sparkSpawnTimer <= 0f)
                    {
                        _sparkSpawnTimer = impendingExplosion ? 0.03f : UnityEngine.Random.Range(0.06f, 0.14f);
                        SpawnFurnaceSpark(0, impendingExplosion);
                    }
                }
                else if (isPouring)
                {
                    _sparkSpawnTimer -= dt;
                    if (_sparkSpawnTimer <= 0f)
                    {
                        _sparkSpawnTimer = 0.08f;
                        SpawnFurnaceSpark(1, false);
                    }
                }

                UpdateFurnaceParticles(dt);
            }
        }

        private void TransferOneCutStepToOutput()
        {
            if (_moltenCount <= 0 || _moltenItemIndex == 0)
            {
                return;
            }
            int totalSteps = Mathf.Max(1, _pendingCutVisualSteps);
            int targetCumul = Mathf.RoundToInt((float)_pendingCutTotal * (_pendingCutVisualDone + 1) / totalSteps);
            int delta = Mathf.Clamp(targetCumul - _pendingCutTransferred, 1, _moltenCount);
            if (_pendingCutVisualDone + 1 >= totalSteps)
            {
                delta = _moltenCount;
            }

            _outputItemIndex = _moltenItemIndex;
            _outputCount = Mathf.Min(MaxOutputBuffer, _outputCount + delta);
            _moltenCount -= delta;
            _pendingCutTransferred += delta;
            _recentCutHeat = 0.35f;

            if (_moltenCount <= 0)
            {
                _moltenCount = 0;
                _moltenItemIndex = 0;
            }
        }

        private void FlushRemainingMoltenToOutput()
        {
            if (_moltenCount > 0 && _moltenItemIndex != 0)
            {
                _outputItemIndex = _moltenItemIndex;
                _outputCount = Mathf.Min(MaxOutputBuffer, _outputCount + _moltenCount);
                _moltenCount = 0;
                _moltenItemIndex = 0;
            }
        }

        private static bool IsGlassItem(int itemIndex)
        {
            if (itemIndex == 0) return false;
            Item_Base item = ItemManager.GetItemByIndex(itemIndex);
            return item != null && item.UniqueName == "Glass";
        }

        private static Color GetOutputBaseColor(int itemIndex)
        {
            Item_Base item = ItemManager.GetItemByIndex(itemIndex);
            string uname = item != null ? item.UniqueName : string.Empty;
            if (uname == "CopperIngot") return new Color(0.88f, 0.48f, 0.22f, 1f);
            if (uname == "TitaniumIngot") return new Color(0.82f, 0.87f, 0.94f, 1f);
            if (uname == "Glass") return new Color(0.56f, 0.86f, 0.96f, 0.86f);
            return new Color(0.72f, 0.76f, 0.80f, 1f); // MetalIngot
        }

        private static Color GetMoltenColorForItem(int itemIndex)
        {
            if (IsGlassItem(itemIndex))
            {
                return new Color(1.0f, 0.72f, 0.28f, 1f);
            }
            return new Color(1.0f, 0.50f, 0.10f, 1f);
        }

        /// <summary>
        /// 喷射电弧/浇注/切割火花：sourceType 0=炉盖缝电弧, 1=浇注池飞溅, 2=液压切割机刃口飞溅。
        /// </summary>
        private void SpawnFurnaceSpark(int sourceType, bool urgent)
        {
            if (_activeParticles.Count >= 40)
            {
                return;
            }

            if (_sharedSparkMat == null)
            {
                _sharedSparkMat = ProceduralAssetFactory.CreateSolidMaterial(
                    "IR_Furnace_ArcSpark",
                    new Color(1.0f, 0.86f, 0.32f, 1f),
                    0f, 0.2f,
                    new Color(1.0f, 0.72f, 0.16f, 1f) * 3.2f);
            }

            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "IR_FurnaceSpark";
            Destroy(go.GetComponent<Collider>());
            go.GetComponent<Renderer>().sharedMaterial = _sharedSparkMat;
            go.transform.SetParent(transform, false);

            FurnaceParticle p = new FurnaceParticle();
            p.Tr = go.transform;
            p.IsSpark = true;

            Vector3 origin;
            if (sourceType == 2)
            {
                origin = new Vector3(
                    CutterWorldLocalX + UnityEngine.Random.Range(-0.04f, 0.04f),
                    0.74f + UnityEngine.Random.Range(-0.04f, 0.06f),
                    0.88f + UnityEngine.Random.Range(-0.22f, 0.22f));
                p.Velocity = new Vector3(
                    UnityEngine.Random.Range(-1.4f, 2.2f),
                    UnityEngine.Random.Range(1.4f, 2.8f),
                    UnityEngine.Random.Range(-1.8f, 1.8f));
                p.MaxAge = UnityEngine.Random.Range(0.24f, 0.45f);
                p.StartScale = 0.042f;
                p.EndScale = 0.006f;
            }
            else if (sourceType == 1)
            {
                origin = new Vector3(
                    -0.52f + UnityEngine.Random.Range(-0.22f, 0.22f),
                    0.78f,
                    0.88f + UnityEngine.Random.Range(-0.18f, 0.18f));
                p.Velocity = new Vector3(
                    UnityEngine.Random.Range(-1.85f, 1.85f),
                    UnityEngine.Random.Range(1.90f, 3.20f),
                    UnityEngine.Random.Range(-1.85f, 1.85f));
                p.MaxAge = UnityEngine.Random.Range(0.32f, 0.62f);
                p.StartScale = 0.048f;
                p.EndScale = 0.008f;
            }
            else
            {
                origin = new Vector3(
                    -0.52f + UnityEngine.Random.Range(-0.45f, 0.45f),
                    2.12f,
                    -0.30f + UnityEngine.Random.Range(-0.45f, 0.45f));
                p.Velocity = new Vector3(
                    UnityEngine.Random.Range(-1.85f, 1.85f),
                    UnityEngine.Random.Range(1.90f, urgent ? 4.5f : 3.20f),
                    UnityEngine.Random.Range(-1.85f, 1.85f));
                p.MaxAge = UnityEngine.Random.Range(0.32f, 0.62f);
                p.StartScale = urgent ? 0.075f : 0.048f;
                p.EndScale = 0.008f;
            }

            p.Tr.localPosition = origin;
            p.Tr.localScale = Vector3.one * p.StartScale;
            _activeParticles.Add(p);
        }

        private void UpdateFurnaceParticles(float dt)
        {
            for (int i = _activeParticles.Count - 1; i >= 0; i--)
            {
                FurnaceParticle p = _activeParticles[i];
                if (p == null || p.Tr == null)
                {
                    _activeParticles.RemoveAt(i);
                    continue;
                }
                p.Age += dt;
                if (p.Age >= p.MaxAge)
                {
                    Destroy(p.Tr.gameObject);
                    _activeParticles.RemoveAt(i);
                    continue;
                }
                float t = p.Age / p.MaxAge;
                if (p.IsSpark)
                {
                    p.Velocity.y -= 6.8f * dt;
                    p.Tr.Rotate(new Vector3(420f, 360f, 280f) * dt, Space.Self);
                }
                else
                {
                    p.Velocity *= Mathf.Max(0f, 1f - 0.55f * dt);
                }
                p.Tr.localPosition += p.Velocity * dt;
                float s = p.IsSpark
                    ? Mathf.Lerp(p.StartScale, p.EndScale, t)
                    : (t < 0.72f
                        ? Mathf.Lerp(p.StartScale, p.EndScale, t / 0.72f)
                        : Mathf.Lerp(p.EndScale, 0.01f, (t - 0.72f) / 0.28f));
                p.Tr.localScale = Vector3.one * Mathf.Max(0.004f, s);
            }
        }

        private void ClearFurnaceParticles()
        {
            for (int i = 0; i < _activeParticles.Count; i++)
            {
                if (_activeParticles[i] != null && _activeParticles[i].Tr != null)
                {
                    Destroy(_activeParticles[i].Tr.gameObject);
                }
            }
            _activeParticles.Clear();
        }
    }
}
