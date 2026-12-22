using IndustrialRaft.Systems;
using UnityEngine;

namespace IndustrialRaft.Machines
{
    /// <summary>
    /// 工业加工机通用视觉控制器基类：
    /// 统一管理状态指示灯、反应腔发光、工作灯、5 格进度条、喷炉震颤以及 9 滚筒出料暂存队列动画。
    /// 各机型专属机械联动由子类覆写实现，彻底解耦业务逻辑与表现层。
    /// </summary>
    public abstract class ProcessorVisualBase : MonoBehaviour
    {
        public Renderer statusLedRenderer;
        public Renderer chamberGlowRenderer;
        public Renderer[] progressBarRenderers;
        public Transform rollerPivotA;
        public Transform rollerPivotB;
        public Light workLight;

        protected readonly StagingConveyorAnimator StagingAnimator = new StagingConveyorAnimator();

        private Transform _visualRoot;
        private Material _statusLedMat;
        private Material _chamberGlowMat;
        private Material[] _progressBarMats;
        private bool _materialsCached;

        private const int FluidTexWidth = 32;
        private const int FluidTexHeight = 64;
        private static readonly float[] FluidBubbleU = new float[] { 0.14f, 0.29f, 0.44f, 0.58f, 0.72f, 0.86f, 0.22f, 0.65f };
        private static readonly float[] FluidBubblePhase = new float[] { 0.05f, 0.37f, 0.71f, 0.19f, 0.54f, 0.88f, 0.42f, 0.79f };
        private static readonly float[] FluidBubbleSpeed = new float[] { 0.85f, 1.25f, 1.05f, 1.45f, 0.95f, 1.35f, 1.15f, 1.00f };

        private Texture2D _fluidAnimTex;
        private Color32[] _fluidAnimPixels;
        private float _fluidAnimTimer;
        private float _smoothedFluidFill;
        private bool _hasSmoothedFluidFill;

        /// <summary>
        /// 湿法加工机由子类结合实时液位自主控制反应槽液面材质时可覆写返回 false。
        /// </summary>
        protected virtual bool UseBaseChamberGlow
        {
            get { return true; }
        }

        /// <summary>
        /// 若当前正在播放顺序出料动画（浇注切割/刮板推料/桁车剥片），返回 true 以暂缓传送带提取。
        /// </summary>
        public virtual bool IsDischargeBusy
        {
            get { return false; }
        }

        public bool IsStagingFrontAtPortal
        {
            get { return StagingAnimator.IsFrontItemAtPortal; }
        }

        public void EnsureMaterialsCached()
        {
            if (_materialsCached)
            {
                return;
            }
            _materialsCached = true;

            if (_visualRoot == null)
            {
                _visualRoot = transform.Find("VisualRoot");
            }
            if (statusLedRenderer != null)
            {
                _statusLedMat = statusLedRenderer.material;
            }
            if (chamberGlowRenderer != null)
            {
                _chamberGlowMat = chamberGlowRenderer.material;
            }
            if (progressBarRenderers != null && progressBarRenderers.Length > 0)
            {
                _progressBarMats = new Material[progressBarRenderers.Length];
                for (int i = 0; i < progressBarRenderers.Length; i++)
                {
                    if (progressBarRenderers[i] != null)
                    {
                        _progressBarMats[i] = progressBarRenderers[i].material;
                    }
                }
            }

            CacheMachineMaterials();
        }

        protected virtual void CacheMachineMaterials()
        {
        }

        public virtual void OnBatchDischargeReady(IndustrialProcessorNode node)
        {
        }

        public virtual void OnConveyorOutputSlide(int itemIndex)
        {
            StagingAnimator.NotifyFrontItemHandedOff();
        }

        public virtual void OnStateApplied()
        {
            StagingAnimator.ResetTracking();
        }

        public virtual void OnMachineDestroyed()
        {
            if (_fluidAnimTex != null)
            {
                Destroy(_fluidAnimTex);
                _fluidAnimTex = null;
            }
            _fluidAnimPixels = null;
        }

        public void ApplyVisuals(IndustrialProcessorNode node, float dt)
        {
            if (node == null)
            {
                return;
            }
            EnsureMaterialsCached();

            bool active = node.IsActivelyProcessing;
            OreProcessingRecipe currentRecipe = active ? node.ActiveRecipe : null;
            bool impendingExplosion = active && currentRecipe != null && currentRecipe.ExplodesOnProcess;

            UpdateExplosionShake(node, impendingExplosion);
            UpdateGenericRollers(active, dt);
            UpdateStatusLed(node, active, impendingExplosion);
            if (UseBaseChamberGlow)
            {
                UpdateChamberGlow(node, active, impendingExplosion);
            }
            UpdateWorkLight(active, impendingExplosion);
            UpdateProgressBars(node, active);

            ApplyMachineVisuals(node, dt, active, impendingExplosion);
        }

        protected abstract void ApplyMachineVisuals(
            IndustrialProcessorNode node,
            float dt,
            bool active,
            bool impendingExplosion);

        private void UpdateExplosionShake(IndustrialProcessorNode node, bool impendingExplosion)
        {
            if (_visualRoot == null)
            {
                return;
            }
            if (impendingExplosion)
            {
                float amp = Mathf.Lerp(0.012f, 0.085f, node.ProgressRatio);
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

        private void UpdateGenericRollers(bool active, float dt)
        {
            if (!active || dt <= 0f)
            {
                return;
            }
            if (rollerPivotA != null)
            {
                rollerPivotA.Rotate(Vector3.right, 220f * dt, Space.Self);
            }
            if (rollerPivotB != null)
            {
                rollerPivotB.Rotate(Vector3.right, -220f * dt, Space.Self);
            }
        }

        private void UpdateStatusLed(IndustrialProcessorNode node, bool active, bool impendingExplosion)
        {
            if (_statusLedMat == null)
            {
                return;
            }
            Color ledCol;
            Color emisCol;
            if (node.IsGridTripped || impendingExplosion)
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
            else if (node.IsGridPowered)
            {
                ledCol = node.HasOutputReady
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

        private void UpdateChamberGlow(IndustrialProcessorNode node, bool active, bool impendingExplosion)
        {
            if (_chamberGlowMat == null)
            {
                return;
            }
            if (impendingExplosion)
            {
                float strobe = Mathf.PingPong(Time.time * 28f, 1f);
                Color baseCol = Color.Lerp(new Color(1.0f, 0.20f, 0.04f, 1f), new Color(1.0f, 0.96f, 0.78f, 1f), strobe);
                SetMatColor(_chamberGlowMat, baseCol, baseCol * (3.2f + node.ProgressRatio * 2.5f));
            }
            else if (active)
            {
                float pulse = 0.85f + 0.30f * Mathf.Sin(Time.time * 18f);
                Color baseCol = GetActiveChamberGlowColor();
                SetMatColor(_chamberGlowMat, baseCol, baseCol * (1.8f * pulse));
            }
            else
            {
                SetMatColor(_chamberGlowMat, new Color(0.16f, 0.14f, 0.14f, 1f), Color.black);
            }
        }

        protected virtual Color GetActiveChamberGlowColor()
        {
            return new Color(0.18f, 0.85f, 0.95f, 1f);
        }

        private void UpdateWorkLight(bool active, bool impendingExplosion)
        {
            if (workLight == null)
            {
                return;
            }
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

        private void UpdateProgressBars(IndustrialProcessorNode node, bool active)
        {
            if (_progressBarMats == null || _progressBarMats.Length == 0)
            {
                return;
            }
            float ratio = active ? node.ProgressRatio : (node.HasOutputReady ? 1f : 0f);
            int litCount = Mathf.RoundToInt(ratio * _progressBarMats.Length);
            for (int i = 0; i < _progressBarMats.Length; i++)
            {
                Material barMat = _progressBarMats[i];
                if (barMat == null) continue;
                if (i < litCount)
                {
                    Color col = node.HasOutputReady && !active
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

        protected float UpdateSmoothedFluidFill(float targetFill, float dt)
        {
            float clampedTarget = Mathf.Clamp01(targetFill);
            if (!_hasSmoothedFluidFill || dt <= 0f)
            {
                _smoothedFluidFill = clampedTarget;
                _hasSmoothedFluidFill = true;
                return _smoothedFluidFill;
            }
            float speed = Mathf.Max(0.45f, Mathf.Abs(clampedTarget - _smoothedFluidFill) * 3.5f);
            _smoothedFluidFill = Mathf.MoveTowards(_smoothedFluidFill, clampedTarget, speed * dt);
            return _smoothedFluidFill;
        }

        protected Texture2D UpdateAnimatedFluidTexture(
            float dt,
            bool active,
            bool lowWater,
            Color deepCol,
            Color brightCol,
            Color bubbleCol)
        {
            bool firstBuild = (_fluidAnimTex == null);
            if (firstBuild)
            {
                _fluidAnimTex = new Texture2D(FluidTexWidth, FluidTexHeight, TextureFormat.RGBA32, false);
                _fluidAnimTex.name = "IR_ProcessorFluidAnimTex";
                _fluidAnimTex.wrapMode = TextureWrapMode.Repeat;
                _fluidAnimTex.filterMode = FilterMode.Bilinear;
                _fluidAnimPixels = new Color32[FluidTexWidth * FluidTexHeight];
            }

            _fluidAnimTimer += (dt > 0f ? dt : 0f);
            if (!firstBuild && _fluidAnimTimer < 0.08f)
            {
                return _fluidAnimTex;
            }
            _fluidAnimTimer = 0f;

            float t = Time.time;
            float rippleSpeed = active ? 5.6f : 1.8f;
            float bubbleRate = active ? 0.52f : 0.14f;
            float bubbleStrength = active ? 0.85f : (lowWater ? 0.25f : 0.38f);

            int idx = 0;
            for (int y = 0; y < FluidTexHeight; y++)
            {
                float v = (float)y / (FluidTexHeight - 1);
                float waveBand = Mathf.Sin(v * 20f - t * rippleSpeed) * 0.5f + 0.5f;
                float topGlow = Mathf.SmoothStep(0.84f, 1.0f, v);

                for (int x = 0; x < FluidTexWidth; x++)
                {
                    float u = (float)x / FluidTexWidth;
                    float caustic = Mathf.Sin((u * 6.283185f) * 2f + v * 12f - t * rippleSpeed * 0.7f) * 0.5f + 0.5f;
                    float grad = Mathf.Clamp01(v * 0.75f + waveBand * 0.14f + caustic * 0.11f);
                    Color c = Color.Lerp(deepCol, brightCol, grad);

                    // 顶部液面弯月高光
                    if (topGlow > 0.01f)
                    {
                        c = Color.Lerp(c, bubbleCol, topGlow * 0.42f);
                    }

                    // 上升气泡粒子点缀
                    float bubbleHit = 0f;
                    for (int b = 0; b < FluidBubbleU.Length; b++)
                    {
                        float bv = Mathf.Repeat(FluidBubblePhase[b] + t * bubbleRate * FluidBubbleSpeed[b], 1f);
                        float bu = Mathf.Repeat(FluidBubbleU[b] + Mathf.Sin(t * 2.2f + b) * 0.04f, 1f);
                        float du = Mathf.Abs(u - bu);
                        if (du > 0.5f) du = 1f - du;
                        float dv = (v - bv) * 2.0f;
                        float d2 = du * du * 4.5f + dv * dv;
                        if (d2 < 0.0085f)
                        {
                            float intensity = 1f - (d2 / 0.0085f);
                            if (intensity > bubbleHit) bubbleHit = intensity;
                        }
                    }

                    if (bubbleHit > 0.01f)
                    {
                        c = Color.Lerp(c, bubbleCol, bubbleHit * bubbleStrength);
                    }

                    c.a = Mathf.Clamp01(Mathf.Lerp(0.86f, 0.96f, v) + bubbleHit * 0.08f);
                    _fluidAnimPixels[idx++] = (Color32)c;
                }
            }

            _fluidAnimTex.SetPixels32(_fluidAnimPixels);
            _fluidAnimTex.Apply(false, false);
            return _fluidAnimTex;
        }

        protected void UpdateVerticalSightGauge(
            Transform liquidPivot,
            Renderer liquidRenderer,
            Material liquidMat,
            Transform meniscusPivot,
            Renderer meniscusRenderer,
            Material meniscusMat,
            float baseY,
            float usableHeight,
            float fillRatio,
            bool active,
            bool lowWater,
            Texture2D animTex,
            Color idleCol,
            Color activeCol,
            Color lowCol)
        {
            bool visible = fillRatio > 0.005f;
            if (liquidRenderer != null && liquidRenderer.gameObject.activeSelf != visible)
            {
                liquidRenderer.gameObject.SetActive(visible);
            }
            if (meniscusRenderer != null && meniscusRenderer.gameObject.activeSelf != visible)
            {
                meniscusRenderer.gameObject.SetActive(visible);
            }
            if (!visible)
            {
                return;
            }

            float clamped = Mathf.Clamp(fillRatio, 0.03f, 1f);
            if (liquidPivot != null)
            {
                liquidPivot.localScale = new Vector3(1f, clamped, 1f);
            }

            if (meniscusPivot != null)
            {
                float waveAmp = active ? 0.0045f : 0.0015f;
                float waveFreq = active ? 8.5f : 2.4f;
                float wave = Mathf.Sin(Time.time * waveFreq) * waveAmp;
                Vector3 mp = meniscusPivot.localPosition;
                mp.y = baseY + Mathf.Clamp(usableHeight * clamped + wave, 0.008f, usableHeight);
                meniscusPivot.localPosition = mp;
            }

            Color targetCol;
            Color emisCol;
            if (active)
            {
                float pulse = 0.88f + 0.24f * Mathf.Sin(Time.time * 10f);
                targetCol = activeCol;
                emisCol = activeCol * (0.58f * pulse);
            }
            else if (lowWater)
            {
                float warnPulse = 0.45f + 0.55f * Mathf.PingPong(Time.time * 3.2f, 1f);
                targetCol = Color.Lerp(idleCol, lowCol, 0.65f);
                emisCol = lowCol * (0.55f * warnPulse);
            }
            else
            {
                targetCol = idleCol;
                emisCol = idleCol * 0.24f;
            }

            if (liquidMat != null)
            {
                if (animTex != null && liquidMat.mainTexture != animTex)
                {
                    liquidMat.mainTexture = animTex;
                }
                Color matBase = animTex != null
                    ? new Color(1f, 1f, 1f, targetCol.a)
                    : targetCol;
                SetMatColor(liquidMat, matBase, emisCol);
            }

            if (meniscusMat != null)
            {
                Color menCol = Color.Lerp(targetCol, Color.white, 0.48f);
                menCol.a = 0.96f;
                Color menEmis = active
                    ? (activeCol * 0.95f)
                    : (lowWater ? (lowCol * 0.85f) : (menCol * 0.45f));
                SetMatColor(meniscusMat, menCol, menEmis);
            }
        }

        protected static void SetMatColor(Material mat, Color baseCol, Color emisCol)
        {
            if (mat == null) return;
            if (mat.HasProperty("_Color")) mat.color = baseCol;
            if (mat.HasProperty("_EmissionColor"))
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", emisCol);
            }
        }

        protected static void SetParticleEmission(ParticleSystem ps, bool shouldPlay, float? rateOverride)
        {
            if (ps == null) return;
            if (shouldPlay)
            {
                if (!ps.gameObject.activeSelf)
                {
                    ps.gameObject.SetActive(true);
                }
                ParticleSystem.EmissionModule em = ps.emission;
                em.enabled = true;
                if (rateOverride.HasValue)
                {
                    em.rateOverTimeMultiplier = rateOverride.Value;
                }
                if (!ps.isPlaying)
                {
                    ps.Play(true);
                }
            }
            else if (ps.isPlaying)
            {
                ps.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            }
        }
    }
}
