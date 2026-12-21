using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Machines
{
    /// <summary>
    /// 工业粉碎机（3x2 颚式破碎机）专属视觉控制器。
    /// </summary>
    public sealed class OreCrusherVisualController : ProcessorVisualBase
    {
        public Transform flywheelPivot;
        public Transform rearSheavePivot;
        public Transform motorPulleyPivot;
        public Transform movingJawPivot;
        public MeshRenderer inputSlotRenderer;
        public MeshRenderer[] feedTravelRenderers;
        public MeshRenderer[] chamberOreRenderers;
        public MeshRenderer[] stagingSlotRenderers;
        public ParticleSystem dustPS;

        private float _jawPhase;

        protected override void ApplyMachineVisuals(
            IndustrialProcessorNode node,
            float dt,
            bool active,
            bool impendingExplosion)
        {
            CrusherProcessorPipeline pipeline = node.CrusherPipeline;
            int chamberCount = pipeline != null ? pipeline.ChamberCount : 0;
            int chamberItemIndex = pipeline != null ? pipeline.ChamberItemIndex : 0;
            int transitCount = pipeline != null ? pipeline.TransitCount : 0;
            int transitItemIndex = pipeline != null ? pipeline.TransitItemIndex : 0;
            float transitProgress = pipeline != null ? pipeline.TransitProgress : 0f;

            bool isCrushing = active && chamberCount > 0;
            bool isFeeding = active && transitCount > 0;

            if (isCrushing)
            {
                float flywheelSpeed = 420f;
                if (flywheelPivot != null) flywheelPivot.Rotate(Vector3.forward, flywheelSpeed * dt, Space.Self);
                if (rearSheavePivot != null) rearSheavePivot.Rotate(Vector3.forward, flywheelSpeed * dt, Space.Self);
                if (motorPulleyPivot != null) motorPulleyPivot.Rotate(Vector3.forward, flywheelSpeed * 2.85f * dt, Space.Self);
                if (movingJawPivot != null)
                {
                    _jawPhase += dt * 15.0f;
                    float swingDeg = Mathf.Sin(_jawPhase) * 5.2f;
                    movingJawPivot.localRotation = Quaternion.Euler(0f, 0f, swingDeg);
                }
            }
            else
            {
                if (isFeeding)
                {
                    float idleSpin = 90f;
                    if (flywheelPivot != null) flywheelPivot.Rotate(Vector3.forward, idleSpin * dt, Space.Self);
                    if (rearSheavePivot != null) rearSheavePivot.Rotate(Vector3.forward, idleSpin * dt, Space.Self);
                    if (motorPulleyPivot != null) motorPulleyPivot.Rotate(Vector3.forward, idleSpin * 2.85f * dt, Space.Self);
                }
                if (movingJawPivot != null)
                {
                    movingJawPivot.localRotation = Quaternion.Slerp(
                        movingJawPivot.localRotation,
                        Quaternion.identity,
                        Mathf.Clamp01(dt * 8f));
                }
            }

            SetParticleEmission(dustPS, isCrushing, null);

            if (inputSlotRenderer != null)
            {
                IndustrialItemVisuals.ApplyItemToSlot(
                    inputSlotRenderer,
                    (node.InputCount > 0 && node.InputItemIndex != 0) ? node.InputItemIndex : 0,
                    0f);
            }

            UpdateFeedTravelVisuals(active, transitCount, transitItemIndex, transitProgress);
            UpdateChamberOreVisuals(isCrushing, chamberCount, chamberItemIndex, node.ProgressRatio);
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

        private void UpdateFeedTravelVisuals(bool active, int transitCount, int transitItemIndex, float transitProgress)
        {
            if (feedTravelRenderers == null || feedTravelRenderers.Length == 0)
            {
                return;
            }
            bool showTransit = transitCount > 0 && transitItemIndex != 0;
            for (int f = 0; f < feedTravelRenderers.Length; f++)
            {
                MeshRenderer slot = feedTravelRenderers[f];
                if (slot == null) continue;
                if (f > 0 || !showTransit)
                {
                    IndustrialItemVisuals.ApplyItemToSlot(slot, 0, 0f);
                    continue;
                }

                float u = Mathf.Clamp01(transitProgress);
                Vector3 pos;
                float scale = 1.0f;
                if (u < 0.78f)
                {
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
                IndustrialItemVisuals.ApplyItemToSlot(slot, transitItemIndex, 0f);
            }
        }

        private void UpdateChamberOreVisuals(bool isCrushing, int chamberCount, int chamberItemIndex, float prog)
        {
            if (chamberOreRenderers == null || chamberOreRenderers.Length == 0)
            {
                return;
            }
            bool showChamberOre = chamberCount > 0 && chamberItemIndex != 0;
            float jawSin = isCrushing ? Mathf.Sin(_jawPhase) : 0f;
            float squeeze01 = Mathf.Clamp01(jawSin);
            for (int c = 0; c < chamberOreRenderers.Length; c++)
            {
                MeshRenderer slot = chamberOreRenderers[c];
                if (slot == null) continue;

                bool slotVisible = false;
                float baseScale = 1.0f;
                if (showChamberOre)
                {
                    if (prog < 0.35f)
                    {
                        slotVisible = (c == 1);
                        baseScale = 1.04f;
                    }
                    else if (prog < 0.70f)
                    {
                        slotVisible = (c == 0 || c == 2);
                        baseScale = 0.78f;
                    }
                    else
                    {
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
                float joltY = isCrushing ? (Mathf.Abs(Mathf.Sin(_jawPhase + phaseOffset)) * 0.06f) : 0f;
                float shiftX = isCrushing ? (-0.21f - squeeze01 * 0.045f + Mathf.Sin(_jawPhase * 0.5f + phaseOffset) * 0.015f) : -0.21f;
                float shiftZ = baseZ + (isCrushing ? Mathf.Cos(_jawPhase * 0.7f + phaseOffset) * 0.025f : 0f);

                slot.transform.localPosition = new Vector3(shiftX, baseY + joltY, shiftZ);
                float sx = baseScale * (1f - squeeze01 * 0.16f);
                float syz = baseScale * (1f + squeeze01 * 0.07f);
                slot.transform.localScale = new Vector3(sx, syz, syz);
                if (isCrushing)
                {
                    float tumble = _jawPhase * 28f + c * 110f;
                    slot.transform.localRotation = Quaternion.Euler(tumble * 0.8f, tumble * 1.1f, tumble * 0.6f);
                }
                IndustrialItemVisuals.ApplyItemToSlot(slot, chamberItemIndex, 0f);
            }
        }
    }
}
