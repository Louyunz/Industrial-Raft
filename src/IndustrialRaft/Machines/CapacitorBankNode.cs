using System.Collections.Generic;
using IndustrialRaft.Core;
using IndustrialRaft.Systems;
using IndustrialRaft.Systems.Config;
using IndustrialRaft.Utils;
using UnityEngine;
using IndustrialRaft.Compat;

namespace IndustrialRaft.Machines
{
    /// <summary>
    /// 高压脉冲电容模块（29035）：
    /// 1. 定位为高功率瞬态缓冲储能（容量较小但充放电功率极高，适合吸收阳离子炮充能与产线超频峰值）；
    /// 2. 自放电速率高于化学蓄电池（漏电更快，不适合作为长期大容量储能）；
    /// 3. 电网联动：接入电缆/飞线后与储电模块共同参与子网充放电调度，按 E 切换工作模式（自动 / 仅充电 / 仅放电）；
    /// 4. 视觉反馈：正面 5 段电光蓝电量灯条 + 顶部防爆笼状态信标。
    /// </summary>
    public class CapacitorBankNode : MonoBehaviour, IRaycastable, IStatefulMachine, IWrenchInteractable, IPowerStorageNode
    {
        public PowerEndpointKind PowerKind { get { return PowerEndpointKind.CapacitorBank; } }
        public bool IsPowerNodePlaced { get { return IsPlaced; } }
        public Transform PowerNodeTransform { get { return transform; } }
        public bool CanResetPowerBreaker { get { return true; } }
        public bool HasDualPowerLeads { get { return true; } }
        public float CapacityWh { get { return capacityWh; } }
        public float SelfDischargeW { get { return selfDischargeW; } }
        public Vector3 GetPowerWorldCenter() { return transform.position + Vector3.up * 0.25f; }
        public Vector3 GetPowerCableBaseWorldPosition() { return PowerNodeGeometry.GetDefaultCableBasePosition(transform); }
        public void GetPowerTerminalPositions(Vector3 towardWorldPoint, out Vector3 posRed, out Vector3 posBlue, out Vector3 posJunction, out Vector3 exitDir)
        {
            Transform t = transform;
            Vector3 baseOrigin = t.position + t.up * 0.16f + t.forward * 0.42f;
            posRed = baseOrigin - t.right * 0.08f;
            posBlue = baseOrigin + t.right * 0.08f;
            posJunction = baseOrigin + t.forward * 0.10f - t.up * 0.03f;
            exitDir = (t.forward - t.up * 0.20f).normalized;
        }

        public const string TypeId = "CAP";

        public static float DefaultCapacityWh
        {
            get
            {
                CapacitorBankConfig cfg = GameConfigStore.GetCapacitorBankConfig();
                return cfg != null ? cfg.CapacityWh : 0f;
            }
        }

        public static float DefaultMaxChargeW
        {
            get
            {
                CapacitorBankConfig cfg = GameConfigStore.GetCapacitorBankConfig();
                return cfg != null ? cfg.MaxChargeW : 0f;
            }
        }

        public static float DefaultMaxDischargeW
        {
            get
            {
                CapacitorBankConfig cfg = GameConfigStore.GetCapacitorBankConfig();
                return cfg != null ? cfg.MaxDischargeW : 0f;
            }
        }

        public static float BaseSelfDischargeW
        {
            get
            {
                CapacitorBankConfig cfg = GameConfigStore.GetCapacitorBankConfig();
                return cfg != null ? cfg.BaseSelfDischargeW : 0f;
            }
        }

        public Renderer indicatorRenderer;
        public Renderer[] chargeBarRenderers;
        public GameObject interactTriggerObject;

        public float capacityWh { get { return DefaultCapacityWh; } }
        public float maxChargeW { get { return DefaultMaxChargeW; } }
        public float maxDischargeW { get { return DefaultMaxDischargeW; } }
        public float selfDischargeW { get { return BaseSelfDischargeW; } }

        private bool _isPlaced;
        private float _storedWh;
        private BatteryBankMode _mode = BatteryBankMode.Auto;

        private float _lastChargeW;
        private float _lastDischargeW;
        private float _lastSelfDischargeW;
        private bool _isConnectedToGrid;
        private bool _isGridTripped;

        private Material _indicatorMatInstance;
        private Material[] _chargeBarMats;
        private bool _isHovered;
        private bool _audioInitialized;
        private BatteryBankMode _lastAudioMode;
        private bool _wasHeavyDischarge;

        public bool IsPlaced
        {
            get { return _isPlaced; }
        }

        public float StoredWh
        {
            get { return _storedWh; }
        }

        public float ChargeRatio
        {
            get { return capacityWh > 0.01f ? Mathf.Clamp01(_storedWh / capacityWh) : 0f; }
        }

        public BatteryBankMode Mode
        {
            get { return _mode; }
        }

        public bool IsGridTripped
        {
            get { return _isGridTripped; }
        }

        public float LastChargeW
        {
            get { return _lastChargeW; }
        }

        public float LastDischargeW
        {
            get { return _lastDischargeW; }
        }

        public float GetAvailableDischargeW()
        {
            if (!_isPlaced || _mode == BatteryBankMode.ChargeOnly || _storedWh <= 0.01f)
            {
                return 0f;
            }
            return maxDischargeW;
        }

        public float GetRequestedChargeW()
        {
            if (!_isPlaced || _mode == BatteryBankMode.DischargeOnly || _storedWh >= capacityWh - 0.005f)
            {
                return 0f;
            }
            return maxChargeW;
        }

        public void SetTelemetry(
            bool connectedToGrid,
            bool isTripped,
            float chargeW,
            float dischargeW,
            float selfDischargeWUsed)
        {
            _isConnectedToGrid = connectedToGrid;
            _isGridTripped = isTripped;
            _lastChargeW = Mathf.Max(0f, chargeW);
            _lastDischargeW = Mathf.Max(0f, dischargeW);
            _lastSelfDischargeW = Mathf.Max(0f, selfDischargeWUsed);
        }

        public void ApplyEnergyStep(float chargeW, float dischargeW, float dt)
        {
            if (!_isPlaced || dt <= 0f)
            {
                return;
            }

            float hours = dt / 3600f;
            float chargedWh = Mathf.Max(0f, chargeW) * hours;
            float dischargedWh = Mathf.Max(0f, dischargeW) * hours;

            // 电容自放电随荷电率微升（满电时约 1.25x，空电趋近 0）
            float soc = ChargeRatio;
            float leakW = soc > 0.001f ? selfDischargeW * (0.75f + 0.50f * soc) : 0f;
            float leakedWh = Mathf.Min(_storedWh, leakW * hours);

            _storedWh = Mathf.Clamp(_storedWh + chargedWh - dischargedWh - leakedWh, 0f, capacityWh);
            _lastChargeW = Mathf.Max(0f, chargeW);
            _lastDischargeW = Mathf.Max(0f, dischargeW);
            _lastSelfDischargeW = leakW;

            UpdateVisuals(Time.time);
        }

        private void Start()
        {
            Block blk = GetComponent<Block>();
            if (!_isPlaced && blk != null && blk.hasBeenPlaced)
            {
                ActivateCapacitor();
            }
        }

        public void OnBlockPlacedInterface()
        {
            ActivateCapacitor();
        }

        public void OnBlockPlaced()
        {
            ActivateCapacitor();
        }

        private void ActivateCapacitor()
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

            if (chargeBarRenderers != null && chargeBarRenderers.Length > 0)
            {
                _chargeBarMats = new Material[chargeBarRenderers.Length];
                for (int i = 0; i < chargeBarRenderers.Length; i++)
                {
                    if (chargeBarRenderers[i] != null)
                    {
                        _chargeBarMats[i] = chargeBarRenderers[i].material;
                    }
                }
            }

            EnsureInteractTriggerLayer();
            PowerGridManager.RegisterNode(this);
            MachineStateRegistry.Register(this);
            UpdateVisuals(0f);

            ModLog.Info("[IndustrialRaft] CapacitorBank placed.");
        }

        private void OnDestroy()
        {
            RuntimeServices.Audio.ReleaseMachineAudio(this);
            if (_isPlaced)
            {
                MachineStateRegistry.Unregister(this);
                PowerGridManager.UnregisterNode(this);
            }
        }

        private void Update()
        {
            if (!_isPlaced)
            {
                return;
            }

            if (!_isConnectedToGrid && _storedWh > 0f)
            {
                float dt = Time.deltaTime;
                float soc = ChargeRatio;
                float leakW = selfDischargeW * (0.75f + 0.50f * soc);
                _storedWh = Mathf.Max(0f, _storedWh - leakW * (dt / 3600f));
                _lastChargeW = 0f;
                _lastDischargeW = 0f;
                _lastSelfDischargeW = leakW;
            }

            UpdateVisuals(Time.time);

            if (_audioInitialized && _mode != _lastAudioMode)
            {
                RuntimeServices.Audio.PlayOneShot3D("capacitor_mode_switch.wav", transform.position, 0.75f, 1.5f, 14.0f, 0.03f);
            }
            _lastAudioMode = _mode;

            bool heavyDischarge = !_isGridTripped && _lastDischargeW > 350f;
            if (_audioInitialized && heavyDischarge && !_wasHeavyDischarge)
            {
                RuntimeServices.Audio.PlayOneShot3D("capacitor_surge_discharge.wav", transform.position, 0.82f, 2.0f, 18.0f, 0.03f);
            }
            _wasHeavyDischarge = heavyDischarge;

            float activeW = Mathf.Max(_lastChargeW, _lastDischargeW);
            bool activeFlow = !_isGridTripped && activeW > 5f;
            float powerRatio = Mathf.Clamp01(activeW / Mathf.Max(1f, maxDischargeW));
            RuntimeServices.Audio.SyncMachineLoop(
                this,
                "capacitor_loop_whine.wav",
                activeFlow,
                !_audioInitialized,
                "CAP",
                3,
                0.35f + 0.35f * powerRatio,
                1.5f,
                10.0f,
                0.90f + 0.25f * powerRatio);
            _audioInitialized = true;
        }

        public void CycleMode()
        {
            int next = ((int)_mode + 1) % 3;
            _mode = (BatteryBankMode)next;
            PowerGridManager.RecalculatePowerGrid(0f);
            UpdateVisuals(Time.time);
        }

        public void RestoreState(float storedWh, BatteryBankMode mode)
        {
            _storedWh = Mathf.Clamp(storedWh, 0f, capacityWh);
            _mode = mode;
            UpdateVisuals(Time.time);
        }

        public string MachineTypeId { get { return TypeId; } }

        public Transform MachineTransform { get { return transform; } }

        public void WriteState(Dictionary<string, string> data)
        {
            data["wh"] = StateCodec.FormatFloat(_storedWh);
            data["mode"] = StateCodec.FormatInt((int)_mode);
        }

        public void ApplyState(Dictionary<string, string> data)
        {
            float wh = StateCodec.GetFloat(data, "wh", _storedWh);
            int modeInt = StateCodec.GetInt(data, "mode", (int)_mode);
            BatteryBankMode mode = (modeInt >= 0 && modeInt <= 2) ? (BatteryBankMode)modeInt : BatteryBankMode.Auto;
            RestoreState(wh, mode);
        }

        public bool ExecuteHostCommand(string command, Dictionary<string, string> args, out string feedback)
        {
            feedback = string.Empty;
            if (command == "cycle_mode")
            {
                CycleMode();
                return true;
            }
            return false;
        }

        private void UpdateVisuals(float time)
        {
            if (_indicatorMatInstance != null)
            {
                Color c;
                float emissionScale;

                if (_isGridTripped)
                {
                    bool flash = Mathf.Sin(time * 14f) > 0f;
                    c = flash ? new Color(1.0f, 0.16f, 0.06f, 1f) : new Color(0.25f, 0.04f, 0.02f, 1f);
                    emissionScale = flash ? 2.2f : 0.2f;
                }
                else if (_lastChargeW > 0.5f)
                {
                    float pulse = 0.75f + 0.25f * Mathf.Sin(time * 10f);
                    c = new Color(0.10f * pulse, 0.90f * pulse, 1.0f * pulse, 1f);
                    emissionScale = 1.75f;
                }
                else if (_lastDischargeW > 0.5f)
                {
                    float pulse = 0.72f + 0.28f * Mathf.Sin(time * 12f);
                    c = new Color(0.32f * pulse, 0.56f * pulse, 1.0f * pulse, 1f);
                    emissionScale = 1.85f;
                }
                else if (_storedWh > 0.05f)
                {
                    c = new Color(0.18f, 0.78f, 0.95f, 1f);
                    emissionScale = 0.75f;
                }
                else
                {
                    c = new Color(0.55f, 0.14f, 0.14f, 1f);
                    emissionScale = 0.3f;
                }

                _indicatorMatInstance.color = c;
                if (_indicatorMatInstance.HasProperty("_EmissionColor"))
                {
                    _indicatorMatInstance.EnableKeyword("_EMISSION");
                    _indicatorMatInstance.SetColor("_EmissionColor", c * emissionScale);
                }
            }

            if (_chargeBarMats != null && _chargeBarMats.Length > 0)
            {
                float ratio = ChargeRatio;
                int litCount = Mathf.CeilToInt(ratio * _chargeBarMats.Length);
                if (ratio <= 0.001f) litCount = 0;

                for (int i = 0; i < _chargeBarMats.Length; i++)
                {
                    Material mat = _chargeBarMats[i];
                    if (mat == null) continue;

                    bool lit = i < litCount;
                    Color barColor = lit
                        ? (ratio > 0.25f ? new Color(0.12f, 0.88f, 1.0f, 1f) : new Color(0.96f, 0.52f, 0.12f, 1f))
                        : new Color(0.16f, 0.18f, 0.22f, 1f);

                    mat.color = barColor;
                    if (mat.HasProperty("_EmissionColor"))
                    {
                        mat.EnableKeyword("_EMISSION");
                        mat.SetColor("_EmissionColor", lit ? barColor * 1.3f : Color.black);
                    }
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
            if (!_isPlaced || RaftGameFacade.IsAnyMenuOpen)
            {
                return;
            }

            Network_Player localPlayer = ComponentManager<Network_Player>.Value;
            if (localPlayer == null || localPlayer.canvas == null || localPlayer.canvas.displayTextManager == null)
            {
                return;
            }

            IndustrialRaft.Compat.RaftGameFacade.ShowInteractPrompt(LocalizationStore.T("hud.capacitor.prompt_cycle"), localPlayer);

            if (RaftGameFacade.IsButtonDown("Interact"))
            {
                string fb;
                IndustrialNetworkSync.RequestMachineCommand(this, "cycle_mode", null, out fb);
            }
        }

        public bool IsWrenchTargetActive
        {
            get { return _isPlaced; }
        }

        public bool HandleWrenchLeftClick(out string toastMessage)
        {
            PowerEndpoint capEp = PowerEndpoint.FromNode(this);
            PowerGridNetworkState state = PowerGridManager.GetNetworkState(capEp);
            if (state != null && state.IsTripped)
            {
                string msg;
                IndustrialNetworkSync.RequestBreakerReset(capEp, out msg);
            }
            toastMessage = null;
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
            IndustrialRaft.Compat.RaftGameFacade.HideHud(localPlayer);
        }
    }
}
