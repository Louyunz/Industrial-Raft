using IndustrialRaft.Machines;
using UnityEngine;

namespace IndustrialRaft.Client.Presenters
{
    /// <summary>
    /// 航海工业铁笼电灯的客户端表现组件：
    /// 负责点光源强度/开关、钨丝/灯泡/灯罩内壁/状态指示灯材质实例化与跳闸告警闪烁动画。
    /// 仅在客户端（ListenHost / ClientOnly）挂载，ServerOnly 下零初始化与零 Update 开销。
    /// </summary>
    public sealed class IndustrialLampVisualPresenter : MonoBehaviour, IClientPresenter
    {
        private IndustrialLampNode _node;
        private Light _pointLight;
        private Material _bulbMat;
        private Material _filamentMat;
        private Material _shadeInnerMat;
        private Material _indicatorMat;
        private bool _initialized;

        public void Bind(IndustrialLampNode node)
        {
            if (node == null)
            {
                return;
            }
            if (_initialized && _node == node)
            {
                RefreshImmediate();
                return;
            }

            if (_node != null)
            {
                _node.OnVisualStateChanged -= HandleStateChanged;
            }

            _node = node;
            _pointLight = node.pointLight != null ? node.pointLight : node.GetComponentInChildren<Light>(true);
            _bulbMat = node.bulbRenderer != null ? node.bulbRenderer.material : null;
            _filamentMat = node.filamentRenderer != null ? node.filamentRenderer.material : null;
            _shadeInnerMat = node.shadeInnerRenderer != null ? node.shadeInnerRenderer.material : null;
            _indicatorMat = node.indicatorRenderer != null ? node.indicatorRenderer.material : null;

            _node.OnVisualStateChanged += HandleStateChanged;
            _initialized = true;

            UpdateVisuals(0f);
        }

        public void RefreshImmediate()
        {
            if (_initialized && _node != null)
            {
                UpdateVisuals(Time.time);
            }
        }

        private void HandleStateChanged()
        {
            if (_initialized && _node != null)
            {
                UpdateVisuals(Time.time);
            }
        }

        private void Update()
        {
            if (_initialized && _node != null && _node.IsPlaced && _node.IsGridTripped)
            {
                UpdateVisuals(Time.time);
            }
        }

        private void OnDestroy()
        {
            if (_node != null)
            {
                _node.OnVisualStateChanged -= HandleStateChanged;
            }
        }

        private void UpdateVisuals(float time)
        {
            if (_node == null)
            {
                return;
            }

            bool lit = _node.IsLit;
            bool tripped = _node.IsGridTripped;
            bool powered = _node.IsPowered;
            bool switchOn = _node.IsSwitchOn;

            if (_pointLight != null)
            {
                // 同时同步 activeSelf、intensity 与 enabled，确保兼容 RaftAAALighting 的 CachedPointShadowManager
                if (_pointLight.gameObject.activeSelf != lit)
                {
                    _pointLight.gameObject.SetActive(lit);
                }
                _pointLight.intensity = lit ? IndustrialLampNode.LitLightIntensity : 0f;
                _pointLight.enabled = lit;
            }

            if (_filamentMat != null)
            {
                Color filColor = lit ? new Color(1.0f, 0.85f, 0.42f, 1f) : new Color(0.28f, 0.24f, 0.20f, 1f);
                _filamentMat.color = filColor;
                if (_filamentMat.HasProperty("_EmissionColor"))
                {
                    _filamentMat.EnableKeyword("_EMISSION");
                    _filamentMat.SetColor("_EmissionColor", lit ? new Color(1.0f, 0.78f, 0.28f, 1f) * 3.5f : Color.black);
                }
            }

            if (_bulbMat != null)
            {
                Color bulbColor = lit
                    ? new Color(1.0f, 0.92f, 0.72f, 0.65f)
                    : new Color(0.75f, 0.80f, 0.82f, 0.32f);
                _bulbMat.color = bulbColor;
                if (_bulbMat.HasProperty("_EmissionColor"))
                {
                    _bulbMat.EnableKeyword("_EMISSION");
                    _bulbMat.SetColor("_EmissionColor", lit ? new Color(1.0f, 0.80f, 0.42f, 1f) * 1.15f : Color.black);
                }
            }

            if (_shadeInnerMat != null)
            {
                if (_shadeInnerMat.HasProperty("_EmissionColor"))
                {
                    _shadeInnerMat.EnableKeyword("_EMISSION");
                    _shadeInnerMat.SetColor("_EmissionColor", lit ? new Color(1.0f, 0.84f, 0.54f, 1f) * 0.45f : Color.black);
                }
            }

            if (_indicatorMat != null)
            {
                Color ledColor;
                float emissionScale;

                if (tripped)
                {
                    bool flash = Mathf.Sin(time * 14f) > 0f;
                    ledColor = flash ? new Color(1.0f, 0.16f, 0.06f, 1f) : new Color(0.25f, 0.04f, 0.02f, 1f);
                    emissionScale = flash ? 2.2f : 0.2f;
                }
                else if (lit)
                {
                    ledColor = new Color(0.14f, 0.96f, 0.62f, 1f);
                    emissionScale = 1.6f;
                }
                else if (powered && !switchOn)
                {
                    ledColor = new Color(0.95f, 0.70f, 0.14f, 1f);
                    emissionScale = 0.75f;
                }
                else
                {
                    ledColor = new Color(0.55f, 0.14f, 0.14f, 1f);
                    emissionScale = 0.30f;
                }

                _indicatorMat.color = ledColor;
                if (_indicatorMat.HasProperty("_EmissionColor"))
                {
                    _indicatorMat.EnableKeyword("_EMISSION");
                    _indicatorMat.SetColor("_EmissionColor", ledColor * emissionScale);
                }
            }
        }
    }
}
