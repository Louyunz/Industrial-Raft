using System.Collections.Generic;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Machines
{
    /// <summary>
    /// 工业电弧炉（3x2）专属视觉控制器：
    /// 管理炉盖与三相电极时序联动、连铸连切 4 阶段状态机、出料滑轨以及电弧/切割火花粒子池。
    /// </summary>
    public sealed class ElectricArcFurnaceVisualController : ProcessorVisualBase
    {
        private enum CastStage
        {
            Idle = 0,
            Pouring = 1,
            Cooling = 2,
            FeedingAndCutting = 3
        }

        private class FurnaceParticle
        {
            public Transform Tr;
            public Vector3 Velocity;
            public float Age;
            public float MaxAge;
            public float StartScale;
            public float EndScale;
            public bool IsSpark;
        }

        private const float ElectrodeMaxLiftY = 0.85f;
        private const float ConveyorSlideDistX = 1.65f;
        private const float ConveyorSlideDuration = 0.90f;
        private const float BilletStartX = -0.56f;
        private const float CutterWorldLocalX = -0.06f;
        private const float CutterBladeStrokeY = -0.33f;
        private const float PourPhaseDuration = 1.40f;
        private const float CoolPhaseDuration = 1.55f;
        private const float CutStepDuration = 0.58f;

        public Transform lidPivot;
        public Transform electrodePivot;
        public Transform billetPivot;
        public Transform cutterBladePivot;
        public Transform outputSlidePivot;
        public Renderer moltenStreamRenderer;
        public Renderer moldFillRenderer;
        public MeshRenderer inputSlotRenderer;
        public MeshRenderer[] stagingSlotRenderers;
        public MeshRenderer slidingSlotRenderer;
        public ParticleSystem chimneySmokePS;

        private readonly BatchDischargeStepper _stepper = new BatchDischargeStepper();
        private readonly List<FurnaceParticle> _activeParticles = new List<FurnaceParticle>();
        private static Material _sharedSparkMat;

        private CastStage _castStage = CastStage.Idle;
        private float _castStageTimer;
        private int _lastPouredItemIndex;
        private float _lidOpenAngle = -68f;
        private float _electrodeLiftY = ElectrodeMaxLiftY;
        private float _recentCutHeat;
        private float _conveyorSlideTimer;
        private int _slidingOutputItemIndex;
        private float _sparkSpawnTimer;

        private Material _moltenStreamMat;
        private Material _moldFillMat;

        public override bool IsDischargeBusy
        {
            get { return _castStage != CastStage.Idle; }
        }

        protected override Color GetActiveChamberGlowColor()
        {
            return new Color(1.0f, 0.48f, 0.10f, 1f);
        }

        protected override void CacheMachineMaterials()
        {
            if (moltenStreamRenderer != null) _moltenStreamMat = moltenStreamRenderer.material;
            if (moldFillRenderer != null) _moldFillMat = moldFillRenderer.material;
        }

        public override void OnBatchDischargeReady(IndustrialProcessorNode node)
        {
            if (node == null || node.MoltenCount <= 0 || node.MoltenItemIndex == 0)
            {
                return;
            }
            _lastPouredItemIndex = node.MoltenItemIndex;
            _stepper.Start(node.MoltenCount, 6);
            _castStage = CastStage.Pouring;
            _castStageTimer = 0f;
        }

        public override void OnConveyorOutputSlide(int itemIndex)
        {
            base.OnConveyorOutputSlide(itemIndex);
            // 现由 StagingAnimator 直接把金属锭沿 9 滚筒平顺送抵传送带接口，无需额外重影滑块
            _slidingOutputItemIndex = 0;
            _conveyorSlideTimer = 0f;
        }

        public override void OnMachineDestroyed()
        {
            ClearParticles();
        }

        protected override void ApplyMachineVisuals(
            IndustrialProcessorNode node,
            float dt,
            bool active,
            bool impendingExplosion)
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

            if (_castStage == CastStage.Idle && node.MoltenCount > 0 && !node.CanProcessNextBatch)
            {
                OnBatchDischargeReady(node);
            }

            float bladeOffsetY = 0f;
            float billetOffsetX = BilletStartX;
            float billetScaleX = 1f;
            float billetScaleY = 1f;
            float billetHeat = 0f;
            bool showBillet = false;

            AdvanceCastStateMachine(
                node, dt,
                ref bladeOffsetY, ref billetOffsetX,
                ref billetScaleX, ref billetScaleY,
                ref billetHeat, ref showBillet);

            bool isPouring = _castStage == CastStage.Pouring;

            UpdateLidAndElectrodes(dt, active && !isPouring, bladeOffsetY);
            UpdateInputAndCastVisuals(node, isPouring, showBillet, billetOffsetX, billetScaleX, billetScaleY, billetHeat);
            int dispItem = (node.OutputCount > 0 && node.OutputItemIndex != 0) ? node.OutputItemIndex : node.ByproductItemIndex;
            int dispCount = (node.OutputCount > 0 && node.OutputItemIndex != 0) ? node.OutputCount : node.ByproductCount;
            StagingAnimator.Update(
                stagingSlotRenderers,
                dispItem,
                dispCount,
                dt,
                _recentCutHeat,
                node.HasConnectedOutputConveyor,
                node.AutoOutletLocalPosition);
            UpdateConveyorSlideVisuals();
            UpdateSmokeAndSparks(dt, active, isPouring, impendingExplosion);
        }

        private void AdvanceCastStateMachine(
            IndustrialProcessorNode node,
            float dt,
            ref float bladeOffsetY,
            ref float billetOffsetX,
            ref float billetScaleX,
            ref float billetScaleY,
            ref float billetHeat,
            ref bool showBillet)
        {
            if (_castStage == CastStage.Idle)
            {
                return;
            }
            if (dt > 0f)
            {
                _castStageTimer += dt;
            }

            if (_castStage == CastStage.Pouring)
            {
                float pourT = Mathf.Clamp01(_castStageTimer / PourPhaseDuration);
                showBillet = true;
                billetOffsetX = BilletStartX;
                billetScaleX = 1f;
                billetScaleY = Mathf.Lerp(0.12f, 1.0f, pourT);
                billetHeat = 1.0f;

                if (_castStageTimer >= PourPhaseDuration)
                {
                    _castStage = CastStage.Cooling;
                    _castStageTimer = 0f;
                }
            }
            else if (_castStage == CastStage.Cooling)
            {
                float coolT = Mathf.Clamp01(_castStageTimer / CoolPhaseDuration);
                showBillet = true;
                billetOffsetX = BilletStartX;
                billetScaleX = 1f;
                billetScaleY = 1f;
                billetHeat = Mathf.Lerp(1.0f, 0.24f, coolT);

                if (_castStageTimer >= CoolPhaseDuration)
                {
                    _castStage = CastStage.FeedingAndCutting;
                    _castStageTimer = 0f;
                }
            }
            else if (_castStage == CastStage.FeedingAndCutting)
            {
                float stepT = Mathf.Clamp01(_castStageTimer / CutStepDuration);
                float remainFracBefore = Mathf.Max(0.15f, _stepper.RemainingFractionBeforeCurrentStep);
                float remainFracAfter = _stepper.RemainingFractionAfterCurrentStep;

                if (stepT < 0.52f)
                {
                    float feedT = stepT / 0.52f;
                    float smoothFeed = feedT * feedT * (3f - 2f * feedT);
                    showBillet = true;
                    billetScaleX = remainFracBefore;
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
                    billetScaleX = _stepper.StepTriggered ? remainFracAfter : remainFracBefore;
                    billetOffsetX = CutterWorldLocalX - (0.38f * billetScaleX) + (_stepper.StepTriggered ? -0.02f : 0.14f);
                    billetHeat = 0.20f;

                    if (!_stepper.StepTriggered && cutT >= 0.75f)
                    {
                        TransferOneCutStep(node);
                        for (int sp = 0; sp < 5; sp++)
                        {
                            SpawnSpark(2, false);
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
                    if (!_stepper.StepTriggered)
                    {
                        TransferOneCutStep(node);
                    }
                    _castStageTimer = 0f;
                    if (_stepper.CompleteCurrentStep(node.MoltenCount))
                    {
                        node.FlushAllMoltenToOutput();
                        _stepper.Reset();
                        _castStage = CastStage.Idle;
                        showBillet = false;
                        bladeOffsetY = 0f;
                    }
                }
            }
        }

        private void TransferOneCutStep(IndustrialProcessorNode node)
        {
            int delta = _stepper.TriggerCurrentStep(node.MoltenCount);
            if (delta > 0)
            {
                node.TransferMoltenToOutput(delta);
                _recentCutHeat = 0.35f;
            }
        }

        private void UpdateLidAndElectrodes(float dt, bool wantClosed, float bladeOffsetY)
        {
            float stepDt = dt > 0f ? dt : 0.016f;
            if (wantClosed)
            {
                _lidOpenAngle = Mathf.MoveTowards(_lidOpenAngle, 0f, stepDt * 185f);
                if (_lidOpenAngle > -16f)
                {
                    _electrodeLiftY = Mathf.MoveTowards(_electrodeLiftY, 0f, stepDt * 2.3f);
                }
            }
            else
            {
                _electrodeLiftY = Mathf.MoveTowards(_electrodeLiftY, ElectrodeMaxLiftY, stepDt * 2.8f);
                if (_electrodeLiftY > ElectrodeMaxLiftY * 0.58f)
                {
                    _lidOpenAngle = Mathf.MoveTowards(_lidOpenAngle, -68f, stepDt * 165f);
                }
            }

            if (lidPivot != null)
            {
                lidPivot.localRotation = Quaternion.Euler(_lidOpenAngle, 0f, 0f);
            }
            if (electrodePivot != null)
            {
                Vector3 lp = electrodePivot.localPosition;
                electrodePivot.localPosition = new Vector3(lp.x, _electrodeLiftY, lp.z);
            }
            if (cutterBladePivot != null)
            {
                cutterBladePivot.localPosition = new Vector3(0f, bladeOffsetY, 0f);
            }
        }

        private void UpdateInputAndCastVisuals(
            IndustrialProcessorNode node,
            bool isPouring,
            bool showBillet,
            float billetOffsetX,
            float billetScaleX,
            float billetScaleY,
            float billetHeat)
        {
            if (inputSlotRenderer != null)
            {
                int inVisualIdx = (node.InputCount > 0 && node.InputItemIndex != 0) ? node.InputItemIndex : 0;
                IndustrialItemVisuals.ApplyItemToSlot(inputSlotRenderer, inVisualIdx, 0f);
            }

            int activePourItemIdx = _lastPouredItemIndex != 0
                ? _lastPouredItemIndex
                : (node.MoltenItemIndex != 0 ? node.MoltenItemIndex : node.OutputItemIndex);

            if (moltenStreamRenderer != null)
            {
                if (moltenStreamRenderer.gameObject.activeSelf != isPouring)
                {
                    moltenStreamRenderer.gameObject.SetActive(isPouring);
                }
                if (isPouring && _moltenStreamMat != null)
                {
                    float pulse = 0.88f + 0.24f * Mathf.Sin(Time.time * 24f);
                    Color moltenCol = GetMoltenColorForItem(activePourItemIdx);
                    SetMatColor(_moltenStreamMat, moltenCol, moltenCol * (2.8f * pulse));
                }
            }

            if (moldFillRenderer != null)
            {
                if (moldFillRenderer.gameObject.activeSelf != showBillet)
                {
                    moldFillRenderer.gameObject.SetActive(showBillet);
                }
                if (showBillet)
                {
                    if (billetPivot != null)
                    {
                        billetPivot.localPosition = new Vector3(billetOffsetX, 0.62f, 0.88f);
                        billetPivot.localScale = new Vector3(Mathf.Max(0.02f, billetScaleX), billetScaleY, 1f);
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
        }

        private void UpdateConveyorSlideVisuals()
        {
            if (outputSlidePivot != null)
            {
                float slideX = 0f;
                if (_conveyorSlideTimer > 0f)
                {
                    float st = 1f - (_conveyorSlideTimer / ConveyorSlideDuration);
                    slideX = Mathf.Lerp(0f, ConveyorSlideDistX, st * st * (3f - 2f * st));
                }
                outputSlidePivot.localPosition = new Vector3(slideX, 0f, 0f);
            }
            if (slidingSlotRenderer != null)
            {
                int slideIdx = _conveyorSlideTimer > 0f ? _slidingOutputItemIndex : 0;
                IndustrialItemVisuals.ApplyItemToSlot(slidingSlotRenderer, slideIdx, 0f);
            }
        }

        private void UpdateSmokeAndSparks(float dt, bool active, bool isPouring, bool impendingExplosion)
        {
            bool electrodesInserted = active && _electrodeLiftY < 0.18f;
            bool shouldSmoke = electrodesInserted || impendingExplosion;
            SetParticleEmission(chimneySmokePS, shouldSmoke, impendingExplosion ? 22f : 7.5f);

            if (dt <= 0f)
            {
                return;
            }
            if (electrodesInserted || impendingExplosion)
            {
                _sparkSpawnTimer -= dt;
                if (_sparkSpawnTimer <= 0f)
                {
                    _sparkSpawnTimer = impendingExplosion ? 0.03f : UnityEngine.Random.Range(0.06f, 0.14f);
                    SpawnSpark(0, impendingExplosion);
                }
            }
            else if (isPouring)
            {
                _sparkSpawnTimer -= dt;
                if (_sparkSpawnTimer <= 0f)
                {
                    _sparkSpawnTimer = 0.08f;
                    SpawnSpark(1, false);
                }
            }

            UpdateParticles(dt);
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
            return new Color(0.72f, 0.76f, 0.80f, 1f);
        }

        private static Color GetMoltenColorForItem(int itemIndex)
        {
            if (IsGlassItem(itemIndex))
            {
                return new Color(1.0f, 0.72f, 0.28f, 1f);
            }
            return new Color(1.0f, 0.50f, 0.10f, 1f);
        }

        private void SpawnSpark(int sourceType, bool urgent)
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
            Renderer sparkRend = go.GetComponent<Renderer>();
            if (sparkRend != null)
            {
                sparkRend.sharedMaterial = _sharedSparkMat;
                MaterialVisualHelper.SetShadowCastingOff(sparkRend);
            }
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

        private void UpdateParticles(float dt)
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

        private void ClearParticles()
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
