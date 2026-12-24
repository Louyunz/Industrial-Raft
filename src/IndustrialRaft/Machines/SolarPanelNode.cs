using System.Collections.Generic;
using System.Globalization;
using IndustrialRaft.Compat;
using IndustrialRaft.Core;
using IndustrialRaft.Systems;
using IndustrialRaft.Systems.Config;
using IndustrialRaft.Utils;
using UnityEngine;
using UnityEngine.AzureSky;

namespace IndustrialRaft.Machines
{
    /// <summary>
    /// 工业太阳能光伏板（T2 日间零耗材电源，ID 29042）：
    /// 1. 读取原版 AzureSkyController 昼夜时钟动态计算光照发电功率；
    /// 2. 夜间严格输出 0W，鼓励搭配工业储电模块实现昼蓄夜用；
    /// 3. 通过 5 段光伏输出灯条与状态 LED 直观呈现当前光照与输出状态；
    /// 4. 极简操作 HUD：仅显示 开启 / 关闭 / 合闸。
    /// </summary>
    public sealed class SolarPanelNode : MonoBehaviour, IRaycastable, IStatefulMachine, IWrenchInteractable, IMachineDisplayName, IPowerGeneratorNode
    {
        public PowerEndpointKind PowerKind { get { return PowerEndpointKind.SolarPanel; } }
        public bool IsPowerNodePlaced { get { return IsPlaced; } }
        public Transform PowerNodeTransform { get { return transform; } }
        public bool CanResetPowerBreaker { get { return true; } }
        public bool HasDualPowerLeads { get { return true; } }
        public Vector3 GetPowerWorldCenter() { return transform.position + Vector3.up * 0.22f; }
        public Vector3 GetPowerCableBaseWorldPosition() { return GetCableBaseWorldPosition(); }
        public void GetPowerTerminalPositions(Vector3 towardWorldPoint, out Vector3 posRed, out Vector3 posBlue, out Vector3 posJunction, out Vector3 exitDir)
        {
            Transform t = transform;
            Vector3 baseOrigin = t.position + t.up * 0.28f + t.forward * 1.38f;
            posRed = baseOrigin - t.right * 0.10f;
            posBlue = baseOrigin + t.right * 0.10f;
            posJunction = baseOrigin + t.forward * 0.10f - t.up * 0.03f;
            exitDir = (t.forward - t.up * 0.20f).normalized;
        }
        public float GetGeneratorOutputW(out float ratedMaxW)
        {
            ratedMaxW = PeakOutputW;
            return (IsPlaced && IsEnabled) ? CurrentAvailableOutputW : 0f;
        }

        public const string TypeId = "SOLAR";

        public Renderer indicatorRenderer;
        public Renderer[] outputBarRenderers;
        public Transform yawPivotTransform;
        public Transform tiltPivotTransform;
        public GameObject interactTriggerObject;

        private bool _isPlaced;
        private bool _isEnabled = true;
        private bool _isConnectedToGrid;
        private float _assignedOutputW;
        private float _gridLoadRatio;
        private bool _gridTripped;
        private float _cachedOutputW;
        private float _cachedDaylightFactor;
        private bool _hasAuthoritativeOutput;
        private Material _indicatorMatInstance;
        private Material[] _barMatInstances;
        private bool _isHovered;
        private bool _hasSyncedAudioOnce;
        private float _currentYawDeg;
        private float _currentPitchDeg;

        public bool IsPlaced { get { return _isPlaced; } }
        public bool IsEnabled { get { return _isEnabled; } }
        public bool IsGridTripped { get { return _gridTripped; } }
        public float CurrentAvailableOutputW { get { return _cachedOutputW; } }
        public float CurrentDaylightFactor { get { return _cachedDaylightFactor; } }
        public float CurrentOutputW { get { return (_isPlaced && _isEnabled && !_gridTripped) ? _assignedOutputW : 0f; } }

        public string MachineTypeId { get { return TypeId; } }
        public Transform MachineTransform { get { return transform; } }
        public string MachineDisplayName { get { return LocalizationStore.T("item.solar_panel.name"); } }
        public bool IsWrenchTargetActive { get { return _isPlaced; } }

        public float PeakOutputW
        {
            get
            {
                SolarPanelConfig cfg = GameConfigStore.GetSolarPanelConfig();
                return cfg != null ? cfg.PeakOutputW : 0f;
            }
        }

        public Vector3 GetCableBaseWorldPosition()
        {
            return transform.TransformPoint(new Vector3(0f, DeckCableNode.CableCenterHeight, 1.38f));
        }

        public void SetGridLoadTelemetry(bool connectedToGrid, float assignedOutputW, float loadRatio, bool isTripped)
        {
            _isConnectedToGrid = connectedToGrid;
            _assignedOutputW = assignedOutputW;
            _gridLoadRatio = Mathf.Clamp01(loadRatio);
            _gridTripped = isTripped;
        }

        private void Start()
        {
            Block blk = GetComponent<Block>();
            if (!_isPlaced && blk != null && blk.hasBeenPlaced)
            {
                ActivateMachine();
            }
        }

        public void OnBlockPlacedInterface()
        {
            ActivateMachine();
        }

        public void OnBlockPlaced()
        {
            ActivateMachine();
        }

        private void ActivateMachine()
        {
            if (_isPlaced)
            {
                return;
            }
            _isPlaced = true;

            if (indicatorRenderer != null)
            {
                _indicatorMatInstance = indicatorRenderer.material;
            }
            if (outputBarRenderers != null && outputBarRenderers.Length > 0)
            {
                _barMatInstances = new Material[outputBarRenderers.Length];
                for (int i = 0; i < outputBarRenderers.Length; i++)
                {
                    if (outputBarRenderers[i] != null)
                    {
                        _barMatInstances[i] = outputBarRenderers[i].material;
                    }
                }
            }

            if (interactTriggerObject != null)
            {
                int layer = LayerMask.NameToLayer("RaycastInteractable");
                if (layer >= 0) interactTriggerObject.layer = layer;
            }

            RecomputeCurrentOutput();
            PowerGridManager.RegisterNode(this);
            MachineStateRegistry.Register(this);
            UpdateVisuals(Time.time);
        }

        private void OnDestroy()
        {
            RuntimeServices.Audio.ReleaseMachineAudio(this);
            MachineStateRegistry.Unregister(this);
            PowerGridManager.UnregisterNode(this);
        }

        public void WriteState(Dictionary<string, string> data)
        {
            data["on"] = _isEnabled ? "1" : "0";
            data["out"] = StateCodec.FormatFloat(_cachedOutputW);
            data["day"] = StateCodec.FormatFloat(_cachedDaylightFactor);
        }

        public void ApplyState(Dictionary<string, string> data)
        {
            string raw;
            if (data.TryGetValue("on", out raw))
            {
                _isEnabled = raw == "1";
            }
            if (!IndustrialNetworkSync.IsHostAuthority)
            {
                string rawOut;
                if (data.TryGetValue("out", out rawOut))
                {
                    float parsedOut;
                    if (float.TryParse(rawOut, NumberStyles.Float, CultureInfo.InvariantCulture, out parsedOut))
                    {
                        _cachedOutputW = Mathf.Max(0f, parsedOut);
                        _hasAuthoritativeOutput = true;
                    }
                }
                string rawDay;
                if (data.TryGetValue("day", out rawDay))
                {
                    float parsedDay;
                    if (float.TryParse(rawDay, NumberStyles.Float, CultureInfo.InvariantCulture, out parsedDay))
                    {
                        _cachedDaylightFactor = Mathf.Clamp01(parsedDay);
                    }
                }
            }
            RecomputeCurrentOutput();
            UpdateVisuals(Time.time);
            PowerGridManager.RecalculatePowerGrid();
        }

        public bool ExecuteHostCommand(string command, Dictionary<string, string> args, out string feedback)
        {
            feedback = string.Empty;
            if (command == "toggle")
            {
                _isEnabled = !_isEnabled;
                RecomputeCurrentOutput();
                UpdateVisuals(Time.time);
                PowerGridManager.RecalculatePowerGrid();
                return true;
            }
            return false;
        }

        public bool HandleWrenchLeftClick(out string toastMessage)
        {
            toastMessage = null;
            string fb;
            IndustrialNetworkSync.RequestMachineCommand(this, "toggle", null, out fb);
            return true;
        }

        private static float GetVanillaHourOfDay()
        {
            AzureSkyController sky = ComponentManager<AzureSkyController>.Value;
            if (sky != null && sky.timeOfDay != null)
            {
                return sky.timeOfDay.hour;
            }
            SkyManager skyMgr = ComponentManager<SkyManager>.Value;
            if (skyMgr != null && skyMgr.skyController != null && skyMgr.skyController.timeOfDay != null)
            {
                return skyMgr.skyController.timeOfDay.hour;
            }
            return 12f;
        }

        private void RecomputeCurrentOutput()
        {
            SolarPanelConfig cfg = GameConfigStore.GetSolarPanelConfig();
            if (!_isPlaced || !_isEnabled || cfg == null)
            {
                _cachedDaylightFactor = 0f;
                _cachedOutputW = 0f;
                return;
            }
            if (!IndustrialNetworkSync.IsHostAuthority && _hasAuthoritativeOutput)
            {
                return;
            }

            float hour = GetVanillaHourOfDay();
            _cachedDaylightFactor = SolarPanelLogic.ComputeDaylightFactor(hour, cfg.SunriseHour, cfg.SunsetHour);
            _cachedOutputW = SolarPanelLogic.ComputeOutputW(_isPlaced, _isEnabled, false, hour, cfg);
        }

        private void Update()
        {
            if (!_isPlaced)
            {
                return;
            }

            RecomputeCurrentOutput();
            UpdateSunTracking(Time.deltaTime);
            UpdateVisuals(Time.time);

            bool generating = _isEnabled && !_gridTripped && _cachedOutputW > 5f;
            RuntimeServices.Audio.SyncMachineLoop(
                this,
                "solar_panel_loop.wav",
                generating,
                !_hasSyncedAudioOnce,
                TypeId,
                3,
                0.24f,
                1.2f,
                8.0f,
                1.0f,
                null,
                null);
            _hasSyncedAudioOnce = true;
        }

        private void UpdateSunTracking(float dt)
        {
            if (yawPivotTransform == null && tiltPivotTransform == null)
            {
                return;
            }

            bool trackingActive = _isEnabled && !_gridTripped && _cachedDaylightFactor > 0.005f;
            float targetYaw = 0f;
            float targetPitch = 0f;

            if (trackingActive)
            {
                Vector3 localSunDir;
                Light sunLight = RenderSettings.sun;
                if (sunLight != null && sunLight.isActiveAndEnabled)
                {
                    Vector3 worldToSun = -sunLight.transform.forward;
                    localSunDir = transform.InverseTransformDirection(worldToSun);
                }
                else
                {
                    SolarPanelConfig cfg = GameConfigStore.GetSolarPanelConfig();
                    float sunrise = cfg != null ? cfg.SunriseHour : 5.5f;
                    float sunset = cfg != null ? cfg.SunsetHour : 19.5f;
                    float sx, sy, sz;
                    SolarPanelLogic.ComputeFallbackSunDirection(GetVanillaHourOfDay(), sunrise, sunset, out sx, out sy, out sz);
                    localSunDir = new Vector3(sx, sy, sz);
                }

                SolarPanelLogic.ComputeSunTrackAngles(
                    localSunDir.x,
                    localSunDir.y,
                    localSunDir.z,
                    true,
                    out targetYaw,
                    out targetPitch);
            }

            float stepYaw = 28f * Mathf.Max(0f, dt);
            float stepPitch = 20f * Mathf.Max(0f, dt);
            _currentYawDeg = Mathf.MoveTowardsAngle(_currentYawDeg, targetYaw, stepYaw);
            _currentPitchDeg = Mathf.MoveTowards(_currentPitchDeg, targetPitch, stepPitch);

            if (yawPivotTransform != null)
            {
                yawPivotTransform.localRotation = Quaternion.Euler(0f, _currentYawDeg, 0f);
            }
            if (tiltPivotTransform != null)
            {
                tiltPivotTransform.localRotation = Quaternion.Euler(_currentPitchDeg, 0f, 0f);
            }
        }

        private void UpdateVisuals(float time)
        {
            if (_indicatorMatInstance != null)
            {
                Color baseColor;
                float emissionScale;
                if (_gridTripped)
                {
                    bool flashOn = Mathf.Sin(time * 14f) > 0f;
                    baseColor = flashOn ? new Color(1.0f, 0.16f, 0.06f, 1f) : new Color(0.25f, 0.04f, 0.02f, 1f);
                    emissionScale = flashOn ? 2.2f : 0.2f;
                }
                else if (!_isEnabled)
                {
                    baseColor = new Color(0.75f, 0.16f, 0.14f, 1f);
                    emissionScale = 0.35f;
                }
                else if (_cachedOutputW <= 0.01f)
                {
                    // 夜间待机：低亮冷蓝
                    baseColor = new Color(0.16f, 0.34f, 0.72f, 1f);
                    emissionScale = 0.45f;
                }
                else
                {
                    float pulse = 0.75f + 0.25f * Mathf.Sin(time * 4f);
                    baseColor = new Color(0.96f * pulse, 0.80f * pulse, 0.16f * pulse, 1f);
                    emissionScale = 1.55f;
                }

                _indicatorMatInstance.color = baseColor;
                if (_indicatorMatInstance.HasProperty("_EmissionColor"))
                {
                    _indicatorMatInstance.EnableKeyword("_EMISSION");
                    _indicatorMatInstance.SetColor("_EmissionColor", baseColor * emissionScale);
                }
            }

            if (_barMatInstances != null)
            {
                int litCount = (!_isEnabled || _gridTripped || _cachedDaylightFactor <= 0.01f)
                    ? 0
                    : Mathf.Clamp(Mathf.CeilToInt(_cachedDaylightFactor * _barMatInstances.Length), 0, _barMatInstances.Length);
                Color litColor = new Color(0.95f, 0.78f, 0.18f, 1f);
                Color offColor = new Color(0.14f, 0.16f, 0.20f, 1f);
                for (int i = 0; i < _barMatInstances.Length; i++)
                {
                    Material m = _barMatInstances[i];
                    if (m == null) continue;
                    bool lit = i < litCount;
                    m.color = lit ? litColor : offColor;
                    if (m.HasProperty("_EmissionColor"))
                    {
                        m.EnableKeyword("_EMISSION");
                        m.SetColor("_EmissionColor", lit ? litColor * 1.45f : Color.black);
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
            if (!_isPlaced || RaftGameFacade.IsAnyMenuOpen)
            {
                return;
            }

            Network_Player localPlayer = ComponentManager<Network_Player>.Value;
            if (localPlayer == null || localPlayer.canvas == null || localPlayer.canvas.displayTextManager == null)
            {
                return;
            }

            if (_gridTripped && _isEnabled)
            {
                RaftGameFacade.ShowInteractPrompt(LocalizationStore.T("hud.generator.prompt_tripped"), localPlayer);
            }
            else
            {
                string promptKey = _isEnabled ? "hud.lamp.prompt_off" : "hud.lamp.prompt_on";
                RaftGameFacade.ShowInteractPrompt(LocalizationStore.T(promptKey), localPlayer);
            }

            if (RaftGameFacade.IsButtonDown("Interact"))
            {
                string msg;
                if (_gridTripped && _isEnabled)
                {
                    IndustrialNetworkSync.RequestBreakerReset(PowerEndpoint.FromNode(this), out msg);
                }
                else
                {
                    IndustrialNetworkSync.RequestMachineCommand(this, "toggle", null, out msg);
                }
            }
        }

        public void OnRayExit()
        {
            if (!_isHovered)
            {
                return;
            }
            _isHovered = false;
            RaftGameFacade.HideHud(ComponentManager<Network_Player>.Value);
        }
    }
}
