using System.Collections.Generic;
using IndustrialRaft.Core;
using IndustrialRaft.Systems;
using IndustrialRaft.Systems.Config;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Machines
{
    /// <summary>
    /// 航海工业铁笼电灯（90006）：
    /// 1. 使用 Blender 建模的 Raft 风格航海铁笼立灯模型（拼接木底座 + 铸铁鹅颈管 + 搪瓷灯罩 + 防护铁丝笼 + 梨形爱迪生灯泡）；
    /// 2. 额定功率 15W，开启并通电时消耗电网电力并点亮暖金色点光源与发光钨丝；
    /// 3. 支持紧邻甲板电缆自动并网，也支持电缆连接头接入底座红/蓝接线柱；
    /// 4. 对准按 E 开关电灯（电网跳闸时按 E 可直接合闸复位）。
    /// </summary>
    public class IndustrialLampNode : MonoBehaviour, IRaycastable, IStatefulMachine, IWrenchInteractable
    {
        public const string TypeId = "LAMP";

        public static float RatedPowerW
        {
            get
            {
                IndustrialLampConfig cfg = GameConfigStore.GetIndustrialLampConfig();
                return cfg != null ? cfg.RatedPowerW : 0f;
            }
        }

        public static float LitLightIntensity
        {
            get
            {
                IndustrialLampConfig cfg = GameConfigStore.GetIndustrialLampConfig();
                return cfg != null ? cfg.LitLightIntensity : 0f;
            }
        }

        public Light pointLight;
        public Renderer bulbRenderer;
        public Renderer filamentRenderer;
        public Renderer shadeInnerRenderer;
        public Renderer indicatorRenderer;
        public GameObject interactTriggerObject;

        private bool _isPlaced;
        private bool _switchOn = true;
        private bool _isPowered;
        private bool _isGridTripped;

        private Material _bulbMat;
        private Material _filamentMat;
        private Material _shadeInnerMat;
        private Material _indicatorMat;

        private bool _isHovered;
        private string _feedbackMessage;
        private float _feedbackTimer;

        public bool IsPlaced
        {
            get { return _isPlaced; }
        }

        public bool IsSwitchOn
        {
            get { return _switchOn; }
        }

        public bool IsDemandingPower
        {
            get { return _isPlaced && _switchOn; }
        }

        public bool IsLit
        {
            get { return _isPlaced && _switchOn && _isPowered && !_isGridTripped; }
        }

        public bool IsGridTripped
        {
            get { return _isGridTripped; }
        }

        public void OnBlockPlacedInterface()
        {
            ActivateLamp();
        }

        public void OnBlockPlaced()
        {
            ActivateLamp();
        }

        private void ActivateLamp()
        {
            if (_isPlaced)
            {
                return;
            }
            _isPlaced = true;

            if (pointLight == null)
            {
                pointLight = GetComponentInChildren<Light>(true);
            }
            if (bulbRenderer != null) _bulbMat = bulbRenderer.material;
            if (filamentRenderer != null) _filamentMat = filamentRenderer.material;
            if (shadeInnerRenderer != null) _shadeInnerMat = shadeInnerRenderer.material;
            if (indicatorRenderer != null) _indicatorMat = indicatorRenderer.material;

            EnsureInteractTriggerLayer();
            PowerGridManager.RegisterIndustrialLamp(this);
            MachineStateRegistry.Register(this);
            UpdateVisuals(0f);

            if (IndustrialRaftPlugin.Log != null)
            {
                IndustrialRaftPlugin.Log.LogInfo("[IndustrialRaft] IndustrialLamp placed.");
            }
        }

        private void OnDestroy()
        {
            if (_isPlaced)
            {
                MachineStateRegistry.Unregister(this);
                PowerGridManager.UnregisterIndustrialLamp(this);
            }
        }

        public void SetGridState(bool powered, bool tripped)
        {
            bool changed = (_isPowered != powered) || (_isGridTripped != tripped);
            _isPowered = powered;
            _isGridTripped = tripped;
            if (changed)
            {
                UpdateVisuals(Time.time);
            }
        }

        public void ToggleSwitch()
        {
            if (!_isPlaced)
            {
                return;
            }
            _switchOn = !_switchOn;
            PowerGridManager.RecalculatePowerGrid(0f);
            UpdateVisuals(Time.time);
        }

        public void RestoreState(bool switchOn)
        {
            _switchOn = switchOn;
            UpdateVisuals(Time.time);
        }

        public string MachineTypeId { get { return TypeId; } }

        public Transform MachineTransform { get { return transform; } }

        public void WriteState(Dictionary<string, string> data)
        {
            data["on"] = StateCodec.FormatBool(_switchOn);
        }

        public void ApplyState(Dictionary<string, string> data)
        {
            bool on = StateCodec.GetBool(data, "on", _switchOn);
            RestoreState(on);
        }

        public bool ExecuteHostCommand(string command, Dictionary<string, string> args, out string feedback)
        {
            feedback = string.Empty;
            if (command == "toggle")
            {
                ToggleSwitch();
                feedback = _switchOn
                    ? LocalizationStore.T("hud.lamp.turned_on")
                    : LocalizationStore.T("hud.lamp.turned_off");
                return true;
            }
            return false;
        }

        public string GetStatusLabel()
        {
            if (_isGridTripped)
            {
                return LocalizationStore.T("hud.lamp.status_tripped");
            }
            if (!_switchOn)
            {
                return LocalizationStore.T("hud.lamp.status_off");
            }
            if (_isPowered)
            {
                return LocalizationStore.T("hud.lamp.status_lit", RatedPowerW);
            }
            return LocalizationStore.T("hud.lamp.status_unpowered", RatedPowerW);
        }

        private void Update()
        {
            if (_feedbackTimer > 0f)
            {
                _feedbackTimer -= Time.deltaTime;
                if (_feedbackTimer <= 0f)
                {
                    _feedbackMessage = null;
                }
            }

            if (_isPlaced && _isGridTripped)
            {
                UpdateVisuals(Time.time);
            }
        }

        private void UpdateVisuals(float time)
        {
            bool lit = IsLit;

            if (pointLight != null)
            {
                // 同时同步 activeSelf、intensity 与 enabled，确保兼容 RaftAAALighting 的 CachedPointShadowManager（接管后会置 light.enabled=false 并仅检查 activeInHierarchy 与 intensity）
                if (pointLight.gameObject.activeSelf != lit)
                {
                    pointLight.gameObject.SetActive(lit);
                }
                pointLight.intensity = lit ? LitLightIntensity : 0f;
                pointLight.enabled = lit;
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

                if (_isGridTripped)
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
                else if (_isPowered && !_switchOn)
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

        private void EnsureInteractTriggerLayer()
        {
            if (interactTriggerObject == null)
            {
                return;
            }
            int mask = LayerMasks.MASK_RaycastInteractable.value;
            if (mask != 0)
            {
                for (int layer = 0; layer < 32; layer++)
                {
                    if ((mask & (1 << layer)) != 0)
                    {
                        interactTriggerObject.layer = layer;
                        return;
                    }
                }
            }
        }

        public void OnRayEnter()
        {
            _isHovered = true;
        }

        public void OnIsRayed()
        {
            if (!_isPlaced || CanvasHelper.ActiveMenu != MenuType.None)
            {
                return;
            }

            Network_Player localPlayer = ComponentManager<Network_Player>.Value;
            if (localPlayer == null || localPlayer.canvas == null || localPlayer.canvas.displayTextManager == null)
            {
                return;
            }

            if (localPlayer.PlayerItemManager != null && localPlayer.PlayerItemManager.useItemController != null)
            {
                Item_Base inHand = localPlayer.PlayerItemManager.useItemController.GetCurrentItemInHand();
                if (inHand != null && inHand.UniqueName == PluginInfo.ItemNameCableConnector)
                {
                    return;
                }
            }

            if (!string.IsNullOrEmpty(_feedbackMessage))
            {
                IndustrialRaft.Compat.RaftGameFacade.ShowPlainPrompt(_feedbackMessage, localPlayer);
            }
            else if (_isGridTripped)
            {
                string prompt = _switchOn
                    ? LocalizationStore.T("hud.lamp.prompt_tripped_off", GetStatusLabel())
                    : LocalizationStore.T("hud.lamp.prompt_tripped_on", GetStatusLabel());
                IndustrialRaft.Compat.RaftGameFacade.ShowInteractPrompt(prompt, localPlayer);
            }
            else
            {
                string prompt = _switchOn
                    ? LocalizationStore.T("hud.lamp.prompt_off", GetStatusLabel())
                    : LocalizationStore.T("hud.lamp.prompt_on", GetStatusLabel());
                IndustrialRaft.Compat.RaftGameFacade.ShowInteractPrompt(prompt, localPlayer);
            }

            if (MyInput.GetButtonDown("Interact"))
            {
                string fb;
                IndustrialNetworkSync.RequestMachineCommand(this, "toggle", null, out fb);
                _feedbackMessage = !string.IsNullOrEmpty(fb)
                    ? fb
                    : (_switchOn ? LocalizationStore.T("hud.lamp.request_off") : LocalizationStore.T("hud.lamp.request_on"));
                _feedbackTimer = 1.6f;
            }
        }

        public bool IsWrenchTargetActive
        {
            get { return _isPlaced; }
        }

        public bool HandleWrenchLeftClick(out string toastMessage)
        {
            string fb;
            IndustrialNetworkSync.RequestMachineCommand(this, "toggle", null, out fb);
            toastMessage = !string.IsNullOrEmpty(fb) ? fb : GetStatusLabel();
            return true;
        }

        public void OnRayExit()
        {
            if (!_isHovered)
            {
                return;
            }
            _isHovered = false;
            Network_Player localPlayer = ComponentManager<Network_Player>.Value;
            if (localPlayer != null && localPlayer.canvas != null && localPlayer.canvas.displayTextManager != null)
            {
                localPlayer.canvas.displayTextManager.HideDisplayTexts();
            }
        }
    }
}
