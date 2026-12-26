using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Machines
{
    /// <summary>
    /// 工业洗矿磁选机（3x3）专属视觉控制器与顺序出料状态机。
    /// </summary>
    public sealed class OreWasherVisualController : ProcessorVisualBase
    {
        private enum DischargeStage
        {
            Idle = 0,
            Separating = 1,
            Dewatering = 2,
            ScrapingToRollers = 3
        }

        private const float SeparateDuration = 1.25f;
        private const float DewaterDuration = 1.30f;
        private const float ScrapeStepDuration = 0.52f;
        private const float ScraperStrokeX = 0.72f;

        public Transform agitatorPivot;
        public Transform drumPivot;
        public Transform basinFillPivot;
        public Transform scraperPivot;
        public Transform mixSlurryPivot;
        public Transform sightGaugeLiquidPivot;
        public Renderer sightGaugeLiquidRenderer;
        public Transform sightGaugeMeniscusPivot;
        public Renderer sightGaugeMeniscusRenderer;
        public float sightGaugeBaseY = 0.02f;
        public float sightGaugeUsableHeight = 0.68f;
        public Renderer mixSlurryRenderer;
        public Renderer slurryStreamRenderer;
        public Renderer basinFillRenderer;
        public MeshRenderer inputSlotRenderer;
        public MeshRenderer[] stagingSlotRenderers;
        public ParticleSystem steamPS;

        private readonly BatchDischargeStepper _stepper = new BatchDischargeStepper();
        private DischargeStage _stage = DischargeStage.Idle;
        private float _stageTimer;
        private Material _mixSlurryMat;
        private Material _slurryStreamMat;
        private Material _basinFillMat;
        private Material _sightGaugeLiquidMat;
        private Material _sightGaugeMeniscusMat;

        protected override bool UseBaseChamberGlow
        {
            get { return false; }
        }

        public override bool IsDischargeBusy
        {
            get { return _stage != DischargeStage.Idle; }
        }

        protected override void CacheMachineMaterials()
        {
            if (mixSlurryRenderer != null) _mixSlurryMat = mixSlurryRenderer.material;
            if (slurryStreamRenderer != null) _slurryStreamMat = slurryStreamRenderer.material;
            if (basinFillRenderer != null) _basinFillMat = basinFillRenderer.material;
            if (sightGaugeLiquidRenderer != null) _sightGaugeLiquidMat = sightGaugeLiquidRenderer.material;
            if (sightGaugeMeniscusRenderer != null) _sightGaugeMeniscusMat = sightGaugeMeniscusRenderer.material;
        }

        public override void OnBatchDischargeReady(IndustrialProcessorNode node)
        {
            if (node == null || node.MoltenCount <= 0 || node.MoltenItemIndex == 0)
            {
                return;
            }
            _stepper.Start(node.MoltenCount, 6);
            _stage = DischargeStage.Separating;
            _stageTimer = 0f;
        }

        protected override void ApplyMachineVisuals(
            IndustrialProcessorNode node,
            float dt,
            bool active,
            bool impendingExplosion)
        {
            if (_stage == DischargeStage.Idle && node.MoltenCount > 0 && !node.CanProcessNextBatch)
            {
                OnBatchDischargeReady(node);
            }

            bool drumSpinning = active || _stage == DischargeStage.Separating;
            if (dt > 0f)
            {
                if (agitatorPivot != null && active)
                {
                    agitatorPivot.Rotate(Vector3.up, 340f * dt, Space.Self);
                }
                if (drumPivot != null && drumSpinning)
                {
                    float rpmDeg = (_stage == DischargeStage.Separating) ? 150f : 95f;
                    drumPivot.Rotate(Vector3.right, rpmDeg * dt, Space.Self);
                }
            }

            SetParticleEmission(steamPS, drumSpinning, null);

            UpdateFluidLevelVisuals(node, dt, active, impendingExplosion);

            AdvanceDischargeStateMachine(node, dt);
            UpdateStreamAndBasinVisuals();

            if (inputSlotRenderer != null)
            {
                IndustrialItemVisuals.ApplyItemToSlot(inputSlotRenderer, node.InputCount > 0 ? node.InputItemIndex : 0, 0f);
            }
            int dispItem = (node.OutputCount > 0 && node.OutputItemIndex != 0) ? node.OutputItemIndex : node.ByproductItemIndex;
            int dispCount = (node.OutputCount > 0 && node.OutputItemIndex != 0) ? node.OutputCount : node.ByproductCount;
            StagingAnimator.Update(
                stagingSlotRenderers,
                dispItem,
                dispCount,
                dt,
                0f,
                node.HasConnectedOutputConveyor,
                node.AutoOutletLocalPosition);
        }

        private void UpdateFluidLevelVisuals(
            IndustrialProcessorNode node,
            float dt,
            bool active,
            bool impendingExplosion)
        {
            float fillRatio = UpdateSmoothedFluidFill(node.FluidFillRatio, dt);
            bool lowWater = node.RequiresFluid && !node.HasFluidForNextBatch;

            Color deepCol = active
                ? new Color(0.08f, 0.52f, 0.70f, 0.92f)
                : (lowWater ? new Color(0.42f, 0.38f, 0.16f, 0.88f) : new Color(0.07f, 0.42f, 0.58f, 0.88f));
            Color brightCol = active
                ? new Color(0.24f, 0.88f, 0.98f, 0.96f)
                : (lowWater ? new Color(0.76f, 0.62f, 0.22f, 0.92f) : new Color(0.20f, 0.74f, 0.86f, 0.94f));
            Color bubbleCol = active
                ? new Color(0.78f, 0.98f, 1.00f, 1f)
                : new Color(0.58f, 0.90f, 0.96f, 1f);

            Texture2D animTex = fillRatio > 0.005f
                ? UpdateAnimatedFluidTexture(dt, active, lowWater, deepCol, brightCol, bubbleCol)
                : null;

            UpdateVerticalSightGauge(
                sightGaugeLiquidPivot,
                sightGaugeLiquidRenderer,
                _sightGaugeLiquidMat,
                sightGaugeMeniscusPivot,
                sightGaugeMeniscusRenderer,
                _sightGaugeMeniscusMat,
                sightGaugeBaseY,
                sightGaugeUsableHeight,
                fillRatio,
                active,
                lowWater,
                animTex,
                new Color(0.14f, 0.64f, 0.80f, 0.90f),
                new Color(0.20f, 0.88f, 0.98f, 0.95f),
                new Color(0.92f, 0.62f, 0.16f, 0.90f));

            bool showSlurry = fillRatio > 0.005f;
            if (mixSlurryRenderer != null && mixSlurryRenderer.gameObject.activeSelf != showSlurry)
            {
                mixSlurryRenderer.gameObject.SetActive(showSlurry);
            }

            if (showSlurry)
            {
                if (mixSlurryPivot != null)
                {
                    float slurryScaleY = Mathf.Lerp(0.04f, 1.0f, fillRatio);
                    mixSlurryPivot.localScale = new Vector3(1f, slurryScaleY, 1f);
                }

                if (_mixSlurryMat != null)
                {
                    if (impendingExplosion)
                    {
                        float strobe = Mathf.PingPong(Time.time * 28f, 1f);
                        Color baseCol = Color.Lerp(new Color(1.0f, 0.20f, 0.04f, 1f), new Color(1.0f, 0.96f, 0.78f, 1f), strobe);
                        SetMatColor(_mixSlurryMat, baseCol, baseCol * (3.2f + node.ProgressRatio * 2.5f));
                    }
                    else if (active)
                    {
                        float pulse = 0.85f + 0.25f * Mathf.Sin(Time.time * 12f);
                        Color c = new Color(0.16f, 0.62f, 0.70f, 1f);
                        SetMatColor(_mixSlurryMat, c, c * (0.55f * pulse));
                    }
                    else if (lowWater)
                    {
                        float warn = 0.45f + 0.55f * Mathf.PingPong(Time.time * 3.0f, 1f);
                        Color c = new Color(0.26f, 0.36f, 0.32f, 1f);
                        SetMatColor(_mixSlurryMat, c, new Color(0.32f, 0.22f, 0.06f, 1f) * warn);
                    }
                    else
                    {
                        Color c = new Color(0.12f, 0.42f, 0.50f, 1f);
                        SetMatColor(_mixSlurryMat, c, new Color(0.03f, 0.14f, 0.18f, 1f));
                    }
                }
            }
        }

        private void AdvanceDischargeStateMachine(IndustrialProcessorNode node, float dt)
        {
            if (dt <= 0f || _stage == DischargeStage.Idle)
            {
                return;
            }

            _stageTimer += dt;
            if (_stage == DischargeStage.Separating)
            {
                if (_stageTimer >= SeparateDuration)
                {
                    _stage = DischargeStage.Dewatering;
                    _stageTimer = 0f;
                }
            }
            else if (_stage == DischargeStage.Dewatering)
            {
                if (_stageTimer >= DewaterDuration)
                {
                    _stage = DischargeStage.ScrapingToRollers;
                    _stageTimer = 0f;
                }
            }
            else if (_stage == DischargeStage.ScrapingToRollers)
            {
                float stepRatio = _stageTimer / ScrapeStepDuration;
                if (stepRatio >= 0.65f && !_stepper.StepTriggered)
                {
                    int delta = _stepper.TriggerCurrentStep(node.MoltenCount);
                    if (delta > 0)
                    {
                        node.TransferMoltenToOutput(delta);
                    }
                }

                if (_stageTimer >= ScrapeStepDuration)
                {
                    _stageTimer = 0f;
                    if (_stepper.CompleteCurrentStep(node.MoltenCount))
                    {
                        node.FlushAllMoltenToOutput();
                        _stepper.Reset();
                        _stage = DischargeStage.Idle;
                    }
                }
            }
        }

        private void UpdateStreamAndBasinVisuals()
        {
            bool showStream = (_stage == DischargeStage.Separating);
            if (slurryStreamRenderer != null && slurryStreamRenderer.gameObject.activeSelf != showStream)
            {
                slurryStreamRenderer.gameObject.SetActive(showStream);
            }
            if (showStream && _slurryStreamMat != null)
            {
                float flowPulse = 0.85f + 0.30f * Mathf.Sin(Time.time * 16f);
                Color streamCol = new Color(0.18f, 0.62f, 0.68f, 1f);
                SetMatColor(_slurryStreamMat, streamCol, streamCol * (0.95f * flowPulse));
            }

            bool showBasinFill = (_stage != DischargeStage.Idle);
            if (basinFillRenderer != null && basinFillRenderer.gameObject.activeSelf != showBasinFill)
            {
                basinFillRenderer.gameObject.SetActive(showBasinFill);
            }
            if (basinFillPivot != null)
            {
                if (_stage == DischargeStage.Separating)
                {
                    float t = Mathf.Clamp01(_stageTimer / SeparateDuration);
                    basinFillPivot.localPosition = new Vector3(0.10f, 0.615f, 1.05f);
                    basinFillPivot.localScale = new Vector3(1f, Mathf.Lerp(0.08f, 1.0f, t), 1f);
                    if (_basinFillMat != null)
                    {
                        Color wetCol = new Color(0.18f, 0.50f, 0.56f, 1f);
                        SetMatColor(_basinFillMat, wetCol, wetCol * 0.35f);
                    }
                }
                else if (_stage == DischargeStage.Dewatering)
                {
                    float t = Mathf.Clamp01(_stageTimer / DewaterDuration);
                    float jx = Mathf.Sin(Time.time * 48f) * 0.008f;
                    float jz = Mathf.Cos(Time.time * 52f) * 0.006f;
                    basinFillPivot.localPosition = new Vector3(0.10f + jx, 0.615f, 1.05f + jz);
                    basinFillPivot.localScale = new Vector3(1f, Mathf.Lerp(1.0f, 0.82f, t), 1f);
                    if (_basinFillMat != null)
                    {
                        Color c = Color.Lerp(new Color(0.18f, 0.50f, 0.56f, 1f), new Color(0.22f, 0.32f, 0.35f, 1f), t);
                        SetMatColor(_basinFillMat, c, c * (0.30f * (1f - t)));
                    }
                }
                else if (_stage == DischargeStage.ScrapingToRollers)
                {
                    float remFrac = _stepper.RemainingFractionBeforeCurrentStep;
                    basinFillPivot.localPosition = new Vector3(0.10f, 0.615f, 1.05f);
                    basinFillPivot.localScale = new Vector3(1f, Mathf.Max(0.12f, remFrac * 0.82f), 1f);
                }
            }

            if (scraperPivot != null)
            {
                if (_stage == DischargeStage.ScrapingToRollers)
                {
                    float st = Mathf.Clamp01(_stageTimer / ScrapeStepDuration);
                    float offsetX = st < 0.65f
                        ? Mathf.SmoothStep(0f, ScraperStrokeX, st / 0.65f)
                        : Mathf.SmoothStep(ScraperStrokeX, 0f, (st - 0.65f) / 0.35f);
                    scraperPivot.localPosition = new Vector3(offsetX, 0f, 0f);
                }
                else
                {
                    scraperPivot.localPosition = Vector3.zero;
                }
            }
        }
    }
}
