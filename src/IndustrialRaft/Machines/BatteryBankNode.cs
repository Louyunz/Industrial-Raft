using System.Collections.Generic;
using IndustrialRaft.Core;
using IndustrialRaft.Systems;
using IndustrialRaft.Systems.Config;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Machines
{
    public enum BatteryBankMode
    {
        Auto = 0,      // 自动：发电盈余时充电，发电不足时放电补电
        ChargeOnly = 1,// 仅充电：只吸收电网盈余，不对外放电
        DischargeOnly = 2 // 仅放电：作为储能电源对外供电，不吸收电网
    }

    /// <summary>
    /// 工业储电模块（90005）：
    /// 1. 储存电能（单位 Wh，默认容量 3600 Wh，约等于 30 分钟 120W 或 1 小时 60W）；
    /// 2. 自放电机制：储存的电量会随时间少量自然流失（默认 0.15 W 涓流自放电，随荷电率微升）；
    /// 3. 电网联动：接入甲板电缆/电机邻接后参与子网充放电调度，按 E 切换工作模式（自动 / 仅充电 / 仅放电）；
    /// 4. 视觉反馈：顶部多段电量灯条 + 实时状态指示灯（充电青绿 / 放电亮蓝 / 自放电待机琥珀 / 空电暗红）。
    /// </summary>
    public class BatteryBankNode : MonoBehaviour, IRaycastable, IStatefulMachine, IWrenchInteractable
    {
        public const string TypeId = "BANK";

        public static float DefaultCapacityWh
        {
            get
            {
                BatteryBankConfig cfg = GameConfigStore.GetBatteryBankConfig();
                return cfg != null ? cfg.CapacityWh : 0f;
            }
        }

        public static float DefaultMaxChargeW
        {
            get
            {
                BatteryBankConfig cfg = GameConfigStore.GetBatteryBankConfig();
                return cfg != null ? cfg.MaxChargeW : 0f;
            }
        }

        public static float DefaultMaxDischargeW
        {
            get
            {
                BatteryBankConfig cfg = GameConfigStore.GetBatteryBankConfig();
                return cfg != null ? cfg.MaxDischargeW : 0f;
            }
        }

        public static float BaseSelfDischargeW
        {
            get
            {
                BatteryBankConfig cfg = GameConfigStore.GetBatteryBankConfig();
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
        private string _feedbackMessage;
        private float _feedbackTimer;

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
            if (!_isPlaced || _mode == BatteryBankMode.ChargeOnly || _storedWh <= 0.05f)
            {
                return 0f;
            }
            return maxDischargeW;
        }

        public float GetRequestedChargeW()
        {
            if (!_isPlaced || _mode == BatteryBankMode.DischargeOnly || _storedWh >= capacityWh - 0.01f)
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

        /// <summary>
        /// 由 PowerGridManager 按时间步长结算充放电与自然自放电。
        /// </summary>
        public void ApplyEnergyStep(float chargeW, float dischargeW, float dt)
        {
            if (!_isPlaced || dt <= 0f)
            {
                return;
            }

            float hours = dt / 3600f;
            float chargedWh = Mathf.Max(0f, chargeW) * hours;
            float dischargedWh = Mathf.Max(0f, dischargeW) * hours;

            // 自放电随当前荷电率微升（满电时约 1.25x，空电趋近 0）
            float soc = ChargeRatio;
            float leakW = soc > 0.001f ? selfDischargeW * (0.75f + 0.50f * soc) : 0f;
            float leakedWh = Mathf.Min(_storedWh, leakW * hours);

            _storedWh = Mathf.Clamp(_storedWh + chargedWh - dischargedWh - leakedWh, 0f, capacityWh);
            _lastChargeW = Mathf.Max(0f, chargeW);
            _lastDischargeW = Mathf.Max(0f, dischargeW);
            _lastSelfDischargeW = leakW;

            UpdateVisuals(Time.time);
        }

        public void OnBlockPlacedInterface()
        {
            ActivateBank();
        }

        public void OnBlockPlaced()
        {
            ActivateBank();
        }

        private void ActivateBank()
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
            PowerGridManager.RegisterBatteryBank(this);
            MachineStateRegistry.Register(this);
            UpdateVisuals(0f);

            if (IndustrialRaftPlugin.Log != null)
            {
                IndustrialRaftPlugin.Log.LogInfo("[IndustrialRaft] BatteryBank placed.");
            }
        }

        private void OnDestroy()
        {
            if (_isPlaced)
            {
                MachineStateRegistry.Unregister(this);
                PowerGridManager.UnregisterBatteryBank(this);
            }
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

            if (!_isPlaced)
            {
                return;
            }

            // 若当前未接入任何电网，仍在本地维持少量自放电，保证离线/独立放置时电量也会缓慢减少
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
                feedback = LocalizationStore.T("hud.battery.mode_switched", GetModeLabel());
                return true;
            }
            return false;
        }

        public string GetModeLabel()
        {
            switch (_mode)
            {
                case BatteryBankMode.ChargeOnly:
                    return LocalizationStore.T("hud.battery.mode_charge_only");
                case BatteryBankMode.DischargeOnly:
                    return LocalizationStore.T("hud.battery.mode_discharge_only");
                default:
                    return LocalizationStore.T("hud.battery.mode_auto");
            }
        }

        public string GetStatusLabel()
        {
            int pct = Mathf.RoundToInt(ChargeRatio * 100f);
            string baseInfo = LocalizationStore.T(
                "hud.battery.status_base",
                GetModeLabel(), _storedWh, capacityWh, pct, _lastSelfDischargeW);

            if (_isGridTripped)
            {
                return baseInfo + LocalizationStore.T("hud.battery.status_tripped_suffix");
            }
            if (_lastChargeW > 0.5f)
            {
                return baseInfo + LocalizationStore.T("hud.battery.status_charging_suffix", _lastChargeW);
            }
            if (_lastDischargeW > 0.5f)
            {
                return baseInfo + LocalizationStore.T("hud.battery.status_discharging_suffix", _lastDischargeW);
            }
            return baseInfo + LocalizationStore.T("hud.battery.status_idle_suffix");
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
                    float pulse = 0.75f + 0.25f * Mathf.Sin(time * 7f);
                    c = new Color(0.10f * pulse, 0.98f * pulse, 0.62f * pulse, 1f);
                    emissionScale = 1.6f;
                }
                else if (_lastDischargeW > 0.5f)
                {
                    float pulse = 0.75f + 0.25f * Mathf.Sin(time * 7f);
                    c = new Color(0.18f * pulse, 0.62f * pulse, 1.0f * pulse, 1f);
                    emissionScale = 1.6f;
                }
                else if (_storedWh > 0.5f)
                {
                    c = new Color(0.95f, 0.68f, 0.14f, 1f);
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
                        ? (ratio > 0.25f ? new Color(0.14f, 0.92f, 0.56f, 1f) : new Color(0.96f, 0.52f, 0.12f, 1f))
                        : new Color(0.16f, 0.18f, 0.22f, 1f);

                    mat.color = barColor;
                    if (mat.HasProperty("_EmissionColor"))
                    {
                        mat.EnableKeyword("_EMISSION");
                        mat.SetColor("_EmissionColor", lit ? barColor * 1.2f : Color.black);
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
            if (!_isPlaced || CanvasHelper.ActiveMenu != MenuType.None)
            {
                return;
            }

            Network_Player localPlayer = ComponentManager<Network_Player>.Value;
            if (localPlayer == null || localPlayer.canvas == null || localPlayer.canvas.displayTextManager == null)
            {
                return;
            }

            if (!string.IsNullOrEmpty(_feedbackMessage))
            {
                IndustrialRaft.Compat.RaftGameFacade.ShowPlainPrompt(_feedbackMessage, localPlayer);
            }
            else
            {
                IndustrialRaft.Compat.RaftGameFacade.ShowInteractPrompt(LocalizationStore.T("hud.battery.prompt_cycle", GetStatusLabel()), localPlayer);
            }

            if (MyInput.GetButtonDown("Interact"))
            {
                string fb;
                IndustrialNetworkSync.RequestMachineCommand(this, "cycle_mode", null, out fb);
                _feedbackMessage = !string.IsNullOrEmpty(fb) ? fb : LocalizationStore.T("hud.battery.mode_requested");
                _feedbackTimer = 2.0f;
            }
        }

        public bool IsWrenchTargetActive
        {
            get { return _isPlaced; }
        }

        public bool HandleWrenchLeftClick(out string toastMessage)
        {
            PowerEndpoint bankEp = PowerEndpoint.FromBatteryBank(this);
            PowerGridNetworkState state = PowerGridManager.GetNetworkState(bankEp);
            if (state != null && state.IsTripped)
            {
                string msg;
                IndustrialNetworkSync.RequestBreakerReset(bankEp, out msg);
                toastMessage = msg;
            }
            else
            {
                toastMessage = GetStatusLabel();
            }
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
