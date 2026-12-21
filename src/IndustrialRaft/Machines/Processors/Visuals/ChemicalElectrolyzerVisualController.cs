using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Machines
{
    /// <summary>
    /// 工业化学电解槽（3x3）专属视觉控制器与桁车剥片收获状态机。
    /// </summary>
    public sealed class ChemicalElectrolyzerVisualController : ProcessorVisualBase
    {
        private enum HarvestStage
        {
            Idle = 0,
            LiftingCathodes = 1,
            TranslatingToStripper = 2,
            StrippingCrystals = 3,
            ReturningCrane = 4
        }

        private const float LiftDuration = 1.05f;
        private const float TranslateDuration = 1.00f;
        private const float StripStepDuration = 0.50f;
        private const float ReturnDuration = 1.15f;
        private const float CathodeMaxLiftY = 0.96f;
        private const float CathodeStripY = 0.36f;
        private const float HoistTravelZ = 1.26f;
        private const float StripperStrokeY = -0.22f;

        public Transform hoistTravelPivot;
        public Transform cathodeLiftPivot;
        public Transform stripperJawsPivot;
        public Renderer cathodeCrystalsRenderer;
        public MeshRenderer inputSlotRenderer;
        public MeshRenderer[] stagingSlotRenderers;
        public ParticleSystem mistPS;

        private readonly BatchDischargeStepper _stepper = new BatchDischargeStepper();
        private HarvestStage _stage = HarvestStage.Idle;
        private float _stageTimer;
        private Material _cathodeCrystalsMat;

        public override bool IsDischargeBusy
        {
            get { return _stage != HarvestStage.Idle; }
        }

        protected override Color GetActiveChamberGlowColor()
        {
            return new Color(0.62f, 0.34f, 1.00f, 1f);
        }

        protected override void CacheMachineMaterials()
        {
            if (cathodeCrystalsRenderer != null)
            {
                _cathodeCrystalsMat = cathodeCrystalsRenderer.material;
            }
        }

        public override void OnBatchDischargeReady(IndustrialProcessorNode node)
        {
            if (node == null || node.MoltenCount <= 0 || node.MoltenItemIndex == 0)
            {
                return;
            }
            _stepper.Start(node.MoltenCount, 6);
            _stage = HarvestStage.LiftingCathodes;
            _stageTimer = 0f;
        }

        protected override void ApplyMachineVisuals(
            IndustrialProcessorNode node,
            float dt,
            bool active,
            bool impendingExplosion)
        {
            if (_stage == HarvestStage.Idle && node.MoltenCount > 0 && !node.CanProcessNextBatch)
            {
                OnBatchDischargeReady(node);
            }

            bool shouldMist = active || _stage == HarvestStage.LiftingCathodes;
            SetParticleEmission(mistPS, shouldMist, active ? 9.0f : 4.5f);

            AdvanceHarvestStateMachine(node, dt);
            UpdateCraneAndCrystals(node, active);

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

        private void AdvanceHarvestStateMachine(IndustrialProcessorNode node, float dt)
        {
            if (dt <= 0f || _stage == HarvestStage.Idle)
            {
                return;
            }

            _stageTimer += dt;
            if (_stage == HarvestStage.LiftingCathodes)
            {
                if (_stageTimer >= LiftDuration)
                {
                    _stage = HarvestStage.TranslatingToStripper;
                    _stageTimer = 0f;
                }
            }
            else if (_stage == HarvestStage.TranslatingToStripper)
            {
                if (_stageTimer >= TranslateDuration)
                {
                    _stage = HarvestStage.StrippingCrystals;
                    _stageTimer = 0f;
                }
            }
            else if (_stage == HarvestStage.StrippingCrystals)
            {
                float stepRatio = _stageTimer / StripStepDuration;
                if (stepRatio >= 0.65f && !_stepper.StepTriggered)
                {
                    int delta = _stepper.TriggerCurrentStep(node.MoltenCount);
                    if (delta > 0)
                    {
                        node.TransferMoltenToOutput(delta);
                    }
                }

                if (_stageTimer >= StripStepDuration)
                {
                    _stageTimer = 0f;
                    if (_stepper.CompleteCurrentStep(node.MoltenCount))
                    {
                        node.FlushAllMoltenToOutput();
                        _stepper.Reset();
                        _stage = HarvestStage.ReturningCrane;
                    }
                }
            }
            else if (_stage == HarvestStage.ReturningCrane)
            {
                if (_stageTimer >= ReturnDuration)
                {
                    _stage = HarvestStage.Idle;
                    _stageTimer = 0f;
                }
            }
        }

        private void UpdateCraneAndCrystals(IndustrialProcessorNode node, bool active)
        {
            float travelZ = 0f;
            float liftY = 0f;
            float jawOffsetY = 0f;
            bool showCrystals;

            if (_stage == HarvestStage.LiftingCathodes)
            {
                float t = Mathf.Clamp01(_stageTimer / LiftDuration);
                liftY = Mathf.SmoothStep(0f, CathodeMaxLiftY, t);
                showCrystals = true;
            }
            else if (_stage == HarvestStage.TranslatingToStripper)
            {
                float t = Mathf.Clamp01(_stageTimer / TranslateDuration);
                travelZ = Mathf.SmoothStep(0f, HoistTravelZ, t);
                liftY = CathodeMaxLiftY;
                showCrystals = true;
            }
            else if (_stage == HarvestStage.StrippingCrystals)
            {
                travelZ = HoistTravelZ;
                liftY = CathodeStripY;
                float st = Mathf.Clamp01(_stageTimer / StripStepDuration);
                jawOffsetY = st < 0.65f
                    ? Mathf.SmoothStep(0f, StripperStrokeY, st / 0.65f)
                    : Mathf.SmoothStep(StripperStrokeY, 0f, (st - 0.65f) / 0.35f);
                showCrystals = node.MoltenCount > 0;
            }
            else if (_stage == HarvestStage.ReturningCrane)
            {
                float t = Mathf.Clamp01(_stageTimer / ReturnDuration);
                if (t < 0.25f)
                {
                    travelZ = HoistTravelZ;
                    liftY = Mathf.SmoothStep(CathodeStripY, CathodeMaxLiftY, t / 0.25f);
                }
                else if (t < 0.70f)
                {
                    travelZ = Mathf.SmoothStep(HoistTravelZ, 0f, (t - 0.25f) / 0.45f);
                    liftY = CathodeMaxLiftY;
                }
                else
                {
                    travelZ = 0f;
                    liftY = Mathf.SmoothStep(CathodeMaxLiftY, 0f, (t - 0.70f) / 0.30f);
                }
                showCrystals = false;
            }
            else
            {
                showCrystals = node.MoltenCount > 0 || (active && node.ProgressRatio > 0.25f);
            }

            if (hoistTravelPivot != null) hoistTravelPivot.localPosition = new Vector3(0f, 0f, travelZ);
            if (cathodeLiftPivot != null) cathodeLiftPivot.localPosition = new Vector3(0f, liftY, 0f);
            if (stripperJawsPivot != null) stripperJawsPivot.localPosition = new Vector3(0f, jawOffsetY, 0f);

            if (cathodeCrystalsRenderer != null)
            {
                if (cathodeCrystalsRenderer.gameObject.activeSelf != showCrystals)
                {
                    cathodeCrystalsRenderer.gameObject.SetActive(showCrystals);
                }
                if (showCrystals && _cathodeCrystalsMat != null)
                {
                    float glow = active ? (0.45f + 0.25f * Mathf.Sin(Time.time * 14f)) : 0.22f;
                    Color baseCol = new Color(0.76f, 0.86f, 0.96f, 1f);
                    SetMatColor(_cathodeCrystalsMat, baseCol, new Color(0.42f, 0.56f, 0.95f, 1f) * glow);
                }
            }
        }
    }
}
