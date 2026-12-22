using System.Collections.Generic;
using IndustrialRaft.Compat;
using IndustrialRaft.Core;
using IndustrialRaft.Systems;
using IndustrialRaft.Systems.Config;
using IndustrialRaft.Systems.Logistics;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Machines
{
    /// <summary>
    /// 工业原型电机燃料、发电功率、动画与交互控制器：
    /// 1. 放置预览（Ghost）阶段保持静止；
    /// 2. 放置后默认无燃料处于静止状态，仅当内部有燃料且处于开启挡位时才会运转与发电；
    /// 3. 额定功率：1x = 120W、2x = 240W、3x = 360W；接入电网后按实际负载比例消耗燃料；
    /// 4. 按 E 添加燃料（优先生物燃料 +90s，其次木板 +30s）；电网跳闸时对准电机按 E 可直接合闸复位；
    /// 5. 手持工业扳手左键切换转速挡位（1x/2x/3x/暂停）。
    /// </summary>
    public class PrototypeGeneratorAnimator : MonoBehaviour, IRaycastable, IStatefulMachine, IWrenchInteractable, IMachineDisplayName
    {
        public const string TypeId = "GEN";
        public Transform rotorTransform;
        public Transform pistonTransform;
        public Renderer indicatorRenderer;
        public Animator customAnimator;
        public GameObject interactTriggerObject;

        public float baseRotorSpeed = 180f;
        public float pistonAmplitude = 0.14f;
        public float pistonFrequency = 4.5f;

        public float maxFuelSeconds
        {
            get
            {
                PrototypeGeneratorConfig cfg = GameConfigStore.GetPrototypeGeneratorConfig();
                return cfg != null ? cfg.MaxFuelSeconds : 0f;
            }
        }

        private bool _isPlaced;
        private int _speedGear = 1; // 0=暂停, 1=1x, 2=2x, 3=3x
        private float _fuelSeconds = 0f;
        private float _animTime;
        private Vector3 _pistonBaseLocalPos;
        private bool _pistonPosCaptured;
        private Material _indicatorMatInstance;
        private bool _isHovered;
        private string _feedbackMessage;
        private float _feedbackTimer;

        // 电网实时负载遥测
        private bool _isConnectedToGrid;
        private float _assignedOutputW;
        private float _gridLoadRatio;
        private bool _gridTripped;
        private AutomationPortNode _fuelPort;

        public AutomationPortNode FuelPort
        {
            get { return _fuelPort; }
        }

        private static float[] GearMultipliers
        {
            get
            {
                PrototypeGeneratorConfig cfg = GameConfigStore.GetPrototypeGeneratorConfig();
                return (cfg != null && cfg.GearMultipliers != null) ? cfg.GearMultipliers : new float[0];
            }
        }

        public bool IsPlaced
        {
            get { return _isPlaced; }
        }

        public bool HasFuel
        {
            get { return _fuelSeconds > 0.01f; }
        }

        public float FuelSeconds
        {
            get { return _fuelSeconds; }
        }

        public bool IsRunning
        {
            get { return _isPlaced && HasFuel && _speedGear > 0; }
        }

        public int SpeedGear
        {
            get { return _speedGear; }
        }

        public float SpeedMultiplier
        {
            get
            {
                if (!IsRunning) return 0f;
                float[] gears = GearMultipliers;
                if (gears.Length == 0 || _speedGear < 0 || _speedGear >= gears.Length) return 0f;
                return gears[_speedGear];
            }
        }

        public float RatedOutputW
        {
            get { return IsRunning ? (PowerRatings.PrototypeGeneratorBaseW * SpeedMultiplier) : 0f; }
        }

        public float CurrentOutputW
        {
            get { return (IsRunning && !_gridTripped) ? _assignedOutputW : 0f; }
        }

        public bool IsGridTripped
        {
            get { return _gridTripped; }
        }

        public void SetGridLoadTelemetry(bool connectedToGrid, float assignedOutputW, float loadRatio, bool isTripped)
        {
            _isConnectedToGrid = connectedToGrid;
            _assignedOutputW = assignedOutputW;
            _gridLoadRatio = Mathf.Clamp01(loadRatio);
            _gridTripped = isTripped;
        }

        private void Awake()
        {
            if (pistonTransform != null)
            {
                _pistonBaseLocalPos = pistonTransform.localPosition;
                _pistonPosCaptured = true;
            }
            if (customAnimator == null)
            {
                customAnimator = GetComponentInChildren<Animator>(true);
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
            if (pistonTransform != null && !_pistonPosCaptured)
            {
                _pistonBaseLocalPos = pistonTransform.localPosition;
                _pistonPosCaptured = true;
            }
            if (indicatorRenderer != null)
            {
                _indicatorMatInstance = indicatorRenderer.material;
            }

            EnsureInteractTriggerLayer();
            PowerGridManager.RegisterGenerator(this);
            MachineStateRegistry.Register(this);
            BindAutomationPorts();
            ApplyAnimatorState();
            UpdateIndicatorVisual(0f);

            if (IndustrialRaftPlugin.Log != null)
            {
                IndustrialRaftPlugin.Log.LogInfo("[IndustrialRaft] PrototypeGenerator placed (idle until fueled).");
            }
        }

        private void EnsureInteractTriggerLayer()
        {
            if (interactTriggerObject == null)
            {
                return;
            }

            int targetLayer = FindInteractableLayer();
            if (targetLayer >= 0)
            {
                interactTriggerObject.layer = targetLayer;
            }
        }

        private static int FindInteractableLayer()
        {
            int mask = LayerMasks.MASK_RaycastInteractable.value;
            if (mask != 0)
            {
                for (int layer = 0; layer < 32; layer++)
                {
                    if ((mask & (1 << layer)) != 0)
                    {
                        return layer;
                    }
                }
            }

            string[] names = new string[] { "RaycastInteractable", "Interactable", "Default" };
            for (int i = 0; i < names.Length; i++)
            {
                int l = LayerMask.NameToLayer(names[i]);
                if (l >= 0)
                {
                    return l;
                }
            }
            return 0;
        }

        public bool TryAddFuelFromPlayer(Network_Player player, out string resultMessage)
        {
            resultMessage = string.Empty;
            if (!_isPlaced || player == null || player.Inventory == null)
            {
                return false;
            }

            if (_fuelSeconds >= maxFuelSeconds - 0.5f)
            {
                resultMessage = LocalizationStore.T("hud.generator.fuel_full");
                return false;
            }

            PlayerInventory inv = player.Inventory;
            PrototypeGeneratorConfig genCfg = GameConfigStore.GetPrototypeGeneratorConfig();
            if (genCfg == null || genCfg.Fuels == null || genCfg.Fuels.Count == 0)
            {
                GameConfigStore.ReportErrorOnce(
                    "missing_gen_fuels",
                    "machines.json -> prototypeGenerator.fuels 为空，原型电机无法识别可用燃料。");
                resultMessage = LocalizationStore.T("hud.generator.fuel_config_missing");
                return false;
            }

            float addedSec = 0f;
            string fuelName = null;
            for (int i = 0; i < genCfg.Fuels.Count; i++)
            {
                GeneratorFuelConfig fuel = genCfg.Fuels[i];
                if (fuel == null || string.IsNullOrEmpty(fuel.ItemName) || fuel.Seconds <= 0f)
                {
                    continue;
                }
                Item_Base fuelItem = ItemManager.GetItemByName(fuel.ItemName);
                if (fuelItem != null && VanillaInventoryCompat.CountRealItems(inv, fuelItem.UniqueIndex) > 0)
                {
                    inv.RemoveItem(fuel.ItemName, 1);
                    addedSec = fuel.Seconds;
                    fuelName = !string.IsNullOrEmpty(fuel.Label) ? fuel.Label : fuel.ItemName;
                    break;
                }
            }

            if (addedSec <= 0f)
            {
                resultMessage = LocalizationStore.T("hud.generator.no_fuel_in_inv");
                return false;
            }

            Dictionary<string, string> args = new Dictionary<string, string>();
            args["sec"] = StateCodec.FormatFloat(addedSec);
            args["name"] = fuelName;
            string fb;
            IndustrialNetworkSync.RequestMachineCommand(this, "add_fuel", args, out fb);
            resultMessage = !string.IsNullOrEmpty(fb)
                ? fb
                : LocalizationStore.T("hud.generator.fuel_sent_host", fuelName, addedSec);
            return true;
        }

        public void AddFuelAuthoritative(float seconds)
        {
            _fuelSeconds = Mathf.Min(maxFuelSeconds, _fuelSeconds + Mathf.Max(0f, seconds));
            if (_speedGear == 0)
            {
                _speedGear = 1;
            }
            ApplyAnimatorState();
            UpdateIndicatorVisual(_animTime);
            PowerGridManager.RecalculatePowerGrid();
        }

        public int CycleSpeedGear()
        {
            if (!_isPlaced)
            {
                return _speedGear;
            }
            float[] gears = GearMultipliers;
            if (gears.Length == 0)
            {
                _speedGear = 0;
                return _speedGear;
            }
            _speedGear = (_speedGear + 1) % gears.Length;
            ApplyAnimatorState();
            UpdateIndicatorVisual(_animTime);
            PowerGridManager.RecalculatePowerGrid();
            return _speedGear;
        }

        public void RestoreState(float fuelSeconds, int speedGear)
        {
            _fuelSeconds = Mathf.Clamp(fuelSeconds, 0f, maxFuelSeconds);
            float[] gears = GearMultipliers;
            _speedGear = gears.Length > 0 ? Mathf.Clamp(speedGear, 0, gears.Length - 1) : 0;
            ApplyAnimatorState();
            UpdateIndicatorVisual(_animTime);
        }

        public string MachineTypeId { get { return TypeId; } }

        public Transform MachineTransform { get { return transform; } }

        public void WriteState(Dictionary<string, string> data)
        {
            data["fuel"] = StateCodec.FormatFloat(_fuelSeconds);
            data["gear"] = StateCodec.FormatInt(_speedGear);
        }

        public void ApplyState(Dictionary<string, string> data)
        {
            float fuel = StateCodec.GetFloat(data, "fuel", _fuelSeconds);
            int gear = StateCodec.GetInt(data, "gear", _speedGear);
            RestoreState(fuel, gear);
        }

        public bool ExecuteHostCommand(string command, Dictionary<string, string> args, out string feedback)
        {
            feedback = string.Empty;
            if (command == "add_fuel")
            {
                float sec = StateCodec.GetFloat(args, "sec", 30f);
                string fuelName = (args != null && args.ContainsKey("name")) ? args["name"] : LocalizationStore.T("hud.generator.fuel_default");
                AddFuelAuthoritative(sec);
                feedback = LocalizationStore.T("hud.generator.fuel_added",
                    fuelName, sec, Mathf.CeilToInt(_fuelSeconds), Mathf.RoundToInt(maxFuelSeconds));
                return true;
            }
            if (command == "cycle_gear")
            {
                if (!HasFuel)
                {
                    feedback = LocalizationStore.T("hud.generator.no_fuel_hint");
                    return false;
                }
                CycleSpeedGear();
                feedback = GetStatusLabel();
                return true;
            }
            return false;
        }

        private void OnDestroy()
        {
            UnbindAutomationPorts();
            MachineStateRegistry.Unregister(this);
            PowerGridManager.UnregisterGenerator(this);
        }

        private void BindAutomationPorts()
        {
            AutomationPortNode[] ports = GetComponentsInChildren<AutomationPortNode>(true);
            if (ports == null || ports.Length == 0)
            {
                return;
            }

            IItemPortHandler fuelHandler = new DelegateItemPortHandler(
                CanAcceptAutomationFuel,
                TryPushAutomationFuel,
                null,
                null);

            for (int i = 0; i < ports.Length; i++)
            {
                AutomationPortNode port = ports[i];
                if (port != null && port.AcceptsInput && _fuelPort == null)
                {
                    _fuelPort = port;
                    port.BindAndActivate(this, fuelHandler);
                    break;
                }
            }
        }

        private void UnbindAutomationPorts()
        {
            if (_fuelPort != null)
            {
                _fuelPort.Deactivate();
                _fuelPort = null;
            }
        }

        private static float GetFuelSecondsForItem(int itemIndex)
        {
            if (itemIndex == 0)
            {
                return 0f;
            }
            Item_Base item = ItemManager.GetItemByIndex(itemIndex);
            if (item == null)
            {
                return 0f;
            }
            PrototypeGeneratorConfig genCfg = GameConfigStore.GetPrototypeGeneratorConfig();
            if (genCfg == null || genCfg.Fuels == null)
            {
                return 0f;
            }
            for (int i = 0; i < genCfg.Fuels.Count; i++)
            {
                GeneratorFuelConfig fuel = genCfg.Fuels[i];
                if (fuel != null
                    && fuel.Seconds > 0f
                    && string.Equals(item.UniqueName, fuel.ItemName, System.StringComparison.OrdinalIgnoreCase))
                {
                    return fuel.Seconds;
                }
            }
            return 0f;
        }

        private bool CanAcceptAutomationFuel(int itemIndex)
        {
            if (!_isPlaced || _fuelSeconds >= maxFuelSeconds - 0.5f)
            {
                return false;
            }
            return GetFuelSecondsForItem(itemIndex) > 0f;
        }

        private int TryPushAutomationFuel(int itemIndex, int maxCount)
        {
            if (!RaftGameFacade.IsHost || maxCount <= 0 || !CanAcceptAutomationFuel(itemIndex))
            {
                return 0;
            }
            float perItemSeconds = GetFuelSecondsForItem(itemIndex);
            if (perItemSeconds <= 0f)
            {
                return 0;
            }

            int consumed = 0;
            float projectedFuel = _fuelSeconds;
            while (consumed < maxCount && projectedFuel < maxFuelSeconds - 0.5f)
            {
                projectedFuel = Mathf.Min(maxFuelSeconds, projectedFuel + perItemSeconds);
                consumed++;
            }

            if (consumed <= 0)
            {
                return 0;
            }

            AddFuelAuthoritative(consumed * perItemSeconds);
            IndustrialNetworkSync.BroadcastMachineState(this);
            return consumed;
        }

        public string GetStatusLabel()
        {
            int curFuel = Mathf.CeilToInt(_fuelSeconds);
            int maxFuel = Mathf.RoundToInt(maxFuelSeconds);

            if (!HasFuel)
            {
                return LocalizationStore.T("hud.generator.status_no_fuel", curFuel, maxFuel);
            }
            if (_speedGear == 0)
            {
                return LocalizationStore.T("hud.generator.status_paused", curFuel, maxFuel);
            }
            if (_gridTripped)
            {
                return LocalizationStore.T("hud.generator.status_tripped", RatedOutputW, curFuel, maxFuel);
            }
            if (_isConnectedToGrid)
            {
                return LocalizationStore.T("hud.generator.status_running",
                    _speedGear, _assignedOutputW, RatedOutputW, curFuel, maxFuel);
            }
            return LocalizationStore.T("hud.generator.status_idle",
                _speedGear, RatedOutputW, curFuel, maxFuel);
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

            if (IsRunning && !_gridTripped)
            {
                float speed = SpeedMultiplier;
                // 接入电网后，实际耗油速率随真实用电负载比例动态变化（空载维持 20% 怠速，满载 100% 消耗）
                float burnFactor = _isConnectedToGrid ? (0.20f + 0.80f * _gridLoadRatio) : 0.35f;
                _fuelSeconds -= Time.deltaTime * speed * burnFactor;
                if (_fuelSeconds <= 0f)
                {
                    _fuelSeconds = 0f;
                    ApplyAnimatorState();
                    UpdateIndicatorVisual(0f);
                    PowerGridManager.RecalculatePowerGrid();
                    return;
                }

                _animTime += Time.deltaTime * speed;

                if (rotorTransform != null)
                {
                    rotorTransform.Rotate(Vector3.forward, baseRotorSpeed * speed * Time.deltaTime, Space.Self);
                }

                if (pistonTransform != null)
                {
                    float offset = Mathf.Sin(_animTime * pistonFrequency) * pistonAmplitude;
                    pistonTransform.localPosition = _pistonBaseLocalPos + new Vector3(0f, offset, 0f);
                }

                UpdateIndicatorVisual(_animTime);
            }
            else
            {
                UpdateIndicatorVisual(Time.time);
            }
        }

        private void ApplyAnimatorState()
        {
            if (customAnimator != null && customAnimator.runtimeAnimatorController != null)
            {
                customAnimator.SetBool("IsRunning", IsRunning && !_gridTripped);
                customAnimator.SetFloat("Speed", _gridTripped ? 0f : SpeedMultiplier);
            }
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
                // 电路跳闸：红橙高频警示闪烁
                bool flashOn = Mathf.Sin(time * 14f) > 0f;
                baseColor = flashOn ? new Color(1.0f, 0.16f, 0.06f, 1f) : new Color(0.25f, 0.04f, 0.02f, 1f);
                emissionScale = flashOn ? 2.2f : 0.2f;
            }
            else if (!HasFuel)
            {
                baseColor = new Color(0.75f, 0.14f, 0.14f, 1f);
                emissionScale = 0.35f;
            }
            else if (_speedGear == 0)
            {
                baseColor = new Color(0.95f, 0.70f, 0.12f, 1f);
                emissionScale = 0.70f;
            }
            else
            {
                float pulse = 0.65f + 0.35f * Mathf.Sin(time * 6f);
                baseColor = new Color(0.15f * pulse, 1.0f * pulse, 0.45f * pulse, 1f);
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
                RaftGameFacade.ShowPlainPrompt(_feedbackMessage, localPlayer);
            }
            else if (_gridTripped)
            {
                RaftGameFacade.ShowInteractPrompt(LocalizationStore.T("hud.generator.prompt_tripped", GetStatusLabel()), localPlayer);
            }
            else if (!HasFuel)
            {
                RaftGameFacade.ShowInteractPrompt(LocalizationStore.T("hud.generator.prompt_no_fuel", GetStatusLabel()), localPlayer);
            }
            else
            {
                RaftGameFacade.ShowInteractPrompt(LocalizationStore.T("hud.generator.prompt_normal", GetStatusLabel()), localPlayer);
            }

            if (MyInput.GetButtonDown("Interact"))
            {
                string msg;
                if (_gridTripped && HasFuel)
                {
                    IndustrialNetworkSync.RequestBreakerReset(PowerEndpoint.FromGenerator(this), out msg);
                }
                else
                {
                    TryAddFuelFromPlayer(localPlayer, out msg);
                }

                if (!string.IsNullOrEmpty(msg))
                {
                    _feedbackMessage = msg;
                    _feedbackTimer = 2.2f;
                }
            }
        }

        public string MachineDisplayName
        {
            get { return LocalizationStore.T("item.generator.name"); }
        }

        public bool IsWrenchTargetActive
        {
            get { return true; }
        }

        public bool HandleWrenchLeftClick(out string toastMessage)
        {
            if (!HasFuel)
            {
                toastMessage = LocalizationStore.T("hud.generator.no_fuel_hint");
                return true;
            }

            string fb;
            IndustrialNetworkSync.RequestMachineCommand(this, "cycle_gear", null, out fb);
            toastMessage = !string.IsNullOrEmpty(fb) ? fb : GetStatusLabel();
            if (IndustrialRaftPlugin.Log != null)
            {
                IndustrialRaftPlugin.Log.LogInfo("[IndustrialRaft] Wrench toggled machine: " + GetStatusLabel());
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
