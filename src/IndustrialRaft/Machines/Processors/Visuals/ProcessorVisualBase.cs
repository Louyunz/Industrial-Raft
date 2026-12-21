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
            UpdateChamberGlow(node, active, impendingExplosion);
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
