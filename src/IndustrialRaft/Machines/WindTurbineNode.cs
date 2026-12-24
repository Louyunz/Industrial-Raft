using System.Collections.Generic;
using System.Globalization;
using IndustrialRaft.Compat;
using IndustrialRaft.Core;
using IndustrialRaft.Systems;
using IndustrialRaft.Systems.Config;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Machines
{
    /// <summary>
    /// 工业风力发电机（T1/T2 免燃料基础电源，ID 29041）：
    /// 1. 无需燃料，接入电网提供稳定基础发电；
    /// 2. 输出功率随架设高度、木筏航速与海风周期轻微波动；
    /// 3. 运行时根据当前发电功率驱动 3D 叶片旋转与指示灯/3D 风机音效；
    /// 4. 极简操作 HUD：仅显示 开启 / 关闭 / 合闸。
    /// </summary>
    public sealed class WindTurbineNode : MonoBehaviour, IRaycastable, IStatefulMachine, IWrenchInteractable, IMachineDisplayName, IPowerGeneratorNode
    {
        public PowerEndpointKind PowerKind { get { return PowerEndpointKind.IndustrialWindTurbine; } }
        public bool IsPowerNodePlaced { get { return IsPlaced; } }
        public Transform PowerNodeTransform { get { return transform; } }
        public bool CanResetPowerBreaker { get { return true; } }
        public bool HasDualPowerLeads { get { return true; } }
        public Vector3 GetPowerWorldCenter() { return transform.position + Vector3.up * 0.24f; }
        public Vector3 GetPowerCableBaseWorldPosition() { return GetCableBaseWorldPosition(); }
        public void GetPowerTerminalPositions(Vector3 towardWorldPoint, out Vector3 posRed, out Vector3 posBlue, out Vector3 posJunction, out Vector3 exitDir)
        {
            Transform t = transform;
            Vector3 baseOrigin = t.position + t.up * 0.16f + t.forward * 0.42f;
            posRed = baseOrigin - t.right * 0.08f;
            posBlue = baseOrigin + t.right * 0.08f;
            posJunction = baseOrigin + t.forward * 0.10f - t.up * 0.03f;
            exitDir = (t.forward - t.up * 0.20f).normalized;
        }
        public float GetGeneratorOutputW(out float ratedMaxW)
        {
            ratedMaxW = RatedMaxOutputW;
            return (IsPlaced && IsEnabled) ? CurrentAvailableOutputW : 0f;
        }

        public const string TypeId = "WIND";

        public Transform bladeHubTransform;
        public Renderer indicatorRenderer;
        public GameObject interactTriggerObject;

        private bool _isPlaced;
        private bool _isEnabled = true;
        private bool _isConnectedToGrid;
        private float _assignedOutputW;
        private float _gridLoadRatio;
        private bool _gridTripped;
        private float _cachedOutputW;
        private bool _hasAuthoritativeOutput;
        private float _phaseOffset;
        private Material _indicatorMatInstance;
        private bool _isHovered;
        private bool _hasSyncedAudioOnce;

        public bool IsPlaced { get { return _isPlaced; } }
        public bool IsEnabled { get { return _isEnabled; } }
        public bool IsGridTripped { get { return _gridTripped; } }
        public float CurrentAvailableOutputW { get { return _cachedOutputW; } }
        public float CurrentOutputW { get { return (_isPlaced && _isEnabled && !_gridTripped) ? _assignedOutputW : 0f; } }

        public string MachineTypeId { get { return TypeId; } }
        public Transform MachineTransform { get { return transform; } }
        public string MachineDisplayName { get { return LocalizationStore.T("item.wind_turbine.name"); } }
        public bool IsWrenchTargetActive { get { return _isPlaced; } }

        public float RatedMaxOutputW
        {
            get
            {
                WindTurbineConfig cfg = GameConfigStore.GetWindTurbineConfig();
                return cfg != null ? cfg.MaxOutputW : 0f;
            }
        }

        public Vector3 GetCableBaseWorldPosition()
        {
            return transform.TransformPoint(new Vector3(0f, DeckCableNode.CableCenterHeight, 0.42f));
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
            Vector3 localPos = RaftGameFacade.WorldToRaftLocal(transform.position);
            _phaseOffset = (localPos.x * 1.7f + localPos.z * 2.3f);

            if (indicatorRenderer != null)
            {
                _indicatorMatInstance = indicatorRenderer.material;
            }

            if (interactTriggerObject != null)
            {
                int layer = LayerMask.NameToLayer("RaycastInteractable");
                if (layer >= 0) interactTriggerObject.layer = layer;
            }

            RecomputeCurrentOutput();
            PowerGridManager.RegisterNode(this);
            MachineStateRegistry.Register(this);
            UpdateIndicatorVisual(Time.time);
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
        }

        public void ApplyState(Dictionary<string, string> data)
        {
            string raw;
            if (data.TryGetValue("on", out raw))
            {
                _isEnabled = raw == "1";
            }
            string rawOut;
            if (!IndustrialNetworkSync.IsHostAuthority && data.TryGetValue("out", out rawOut))
            {
                float parsedOut;
                if (float.TryParse(rawOut, NumberStyles.Float, CultureInfo.InvariantCulture, out parsedOut))
                {
                    _cachedOutputW = Mathf.Max(0f, parsedOut);
                    _hasAuthoritativeOutput = true;
                }
            }
            RecomputeCurrentOutput();
            UpdateIndicatorVisual(Time.time);
            PowerGridManager.RecalculatePowerGrid();
        }

        public bool ExecuteHostCommand(string command, Dictionary<string, string> args, out string feedback)
        {
            feedback = string.Empty;
            if (command == "toggle")
            {
                _isEnabled = !_isEnabled;
                RecomputeCurrentOutput();
                UpdateIndicatorVisual(Time.time);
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

        private void RecomputeCurrentOutput()
        {
            WindTurbineConfig cfg = GameConfigStore.GetWindTurbineConfig();
            if (!_isPlaced || !_isEnabled || cfg == null)
            {
                _cachedOutputW = 0f;
                return;
            }
            if (!IndustrialNetworkSync.IsHostAuthority && _hasAuthoritativeOutput)
            {
                return;
            }

            Vector3 raftLocal = RaftGameFacade.WorldToRaftLocal(transform.position);
            float heightAboveDeck = Mathf.Max(0f, raftLocal.y);
            Raft raft = ComponentManager<Raft>.Value;
            float raftSpeed = (raft != null && !raft.IsAnchored) ? raft.Velocity.magnitude : 0f;
            _cachedOutputW = WindTurbineLogic.ComputeOutputW(
                _isPlaced,
                _isEnabled,
                false,
                heightAboveDeck,
                raftSpeed,
                Time.time + _phaseOffset,
                cfg);
        }

        private void Update()
        {
            if (!_isPlaced)
            {
                return;
            }

            RecomputeCurrentOutput();
            WindTurbineConfig cfg = GameConfigStore.GetWindTurbineConfig();

            bool spinning = _isEnabled && !_gridTripped && _cachedOutputW > 0.01f;
            if (spinning && bladeHubTransform != null)
            {
                float degPerSec = WindTurbineLogic.ComputeBladeDegPerSec(_cachedOutputW, cfg);
                bladeHubTransform.Rotate(Vector3.forward, -degPerSec * Time.deltaTime, Space.Self);
            }

            UpdateIndicatorVisual(Time.time);

            float maxW = (cfg != null && cfg.MaxOutputW > 1f) ? cfg.MaxOutputW : 150f;
            float ratio = Mathf.Clamp01(_cachedOutputW / maxW);
            float pitchMult = 0.84f + 0.30f * ratio;
            RuntimeServices.Audio.SyncMachineLoop(
                this,
                "wind_turbine_loop.wav",
                spinning,
                !_hasSyncedAudioOnce,
                TypeId,
                4,
                0.56f,
                2.5f,
                22.0f,
                pitchMult,
                null,
                null);
            _hasSyncedAudioOnce = true;
        }

        private void UpdateIndicatorVisual(float time)
        {
            if (_indicatorMatInstance == null)
            {
                return;
            }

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
            else
            {
                float pulse = 0.72f + 0.28f * Mathf.Sin(time * 4.5f);
                baseColor = new Color(0.14f * pulse, 0.96f * pulse, 0.52f * pulse, 1f);
                emissionScale = 1.5f;
            }

            _indicatorMatInstance.color = baseColor;
            if (_indicatorMatInstance.HasProperty("_EmissionColor"))
            {
                _indicatorMatInstance.EnableKeyword("_EMISSION");
                _indicatorMatInstance.SetColor("_EmissionColor", baseColor * emissionScale);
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
