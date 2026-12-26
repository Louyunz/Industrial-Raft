using System.Collections.Generic;
using IndustrialRaft.Client.Presenters;
using IndustrialRaft.Compat;
using IndustrialRaft.Core;
using IndustrialRaft.Systems;
using IndustrialRaft.Systems.Config;
using IndustrialRaft.Systems.Fluids;
using IndustrialRaft.Systems.Logistics;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Machines
{
    /// <summary>
    /// 高功率生物燃料涡轮发电机（T3/T4 主力大功率机组，ID 29043）：
    /// 1. 面向超算/阳离子炮/4倍矿线等高负载场景，支持 1x=600W / 2x=1200W / 3x=1800W 三挡输出；
    /// 2. 支持玩家按 E 手动加注原版生物燃料（BioFuel），支持传送带自动化投料（fuel_in），
    ///    并预留流体管道接入端口（biofuel_pipe_in，FluidPipe）及后置生物燃料法兰口；
    /// 3. 运行时驱动涡轮转子高速旋转、液位视窗条与状态 LED，以及 3D 燃气涡轮音效；
    /// 4. 极简操作 HUD：仅显示 加燃料 / 合闸，满油且正常时静默隐藏 HUD。
    /// </summary>
    public sealed class BiofuelTurbineNode : MonoBehaviour, IRaycastable, IStatefulMachine, IWrenchInteractable, IMachineDisplayName, IPowerGeneratorNode
    {
        public PowerEndpointKind PowerKind { get { return PowerEndpointKind.BiofuelTurbine; } }
        public bool IsPowerNodePlaced { get { return IsPlaced; } }
        public Transform PowerNodeTransform { get { return transform; } }
        public bool CanResetPowerBreaker { get { return true; } }
        public bool HasDualPowerLeads { get { return true; } }
        public Vector3 GetPowerWorldCenter() { return transform.position + Vector3.up * 0.26f; }
        public Vector3 GetPowerCableBaseWorldPosition() { return GetCableBaseWorldPosition(); }
        public void GetPowerTerminalPositions(Vector3 towardWorldPoint, out Vector3 posRed, out Vector3 posBlue, out Vector3 posJunction, out Vector3 exitDir)
        {
            Transform t = transform;
            Vector3 baseOrigin = t.position + t.up * 0.34f + t.forward * 2.14f;
            posRed = baseOrigin - t.right * 0.14f;
            posBlue = baseOrigin + t.right * 0.14f;
            posJunction = baseOrigin + t.forward * 0.12f - t.up * 0.03f;
            exitDir = (t.forward - t.up * 0.20f).normalized;
        }
        public float GetGeneratorOutputW(out float ratedMaxW)
        {
            ratedMaxW = RatedOutputW;
            return IsRunning ? RatedOutputW : 0f;
        }

        public const string TypeId = "BIOTURB";

        // 5×3 奇数×奇数真实比例底座：后方中央地基格中心 (0, 0, -1.50) 朝向 -Z，后置燃油法兰口位于 (0, 0.14, -2.25)
        private static readonly Vector3 FuelInletAnchorTileLocal = new Vector3(0f, 0f, -1.50f);
        private static readonly Vector3 FuelInletOutwardDirLocal = Vector3.back;
        private static readonly Vector3 FuelInletFlangeProbeLocal = new Vector3(0f, 0.14f, -2.25f);
        private const float FuelPipePollIntervalSeconds = 0.25f;
        private const float FuelPipeMaxDrawRatePerSec = 25f;

        public Transform turbineRotorTransform;
        public Renderer indicatorRenderer;
        public Renderer[] fuelBarRenderers;
        public GameObject interactTriggerObject;

        private readonly BiofuelTurbineLogic _logic = new BiofuelTurbineLogic();

        private bool _isPlaced;
        private bool _isConnectedToGrid;
        private float _assignedOutputW;
        private float _gridLoadRatio;
        private bool _gridTripped;
        private float _animTime;
        private float _pipePollTimer;
        private Material _indicatorMatInstance;
        private Material[] _fuelBarMatInstances;
        private bool _isHovered;
        private bool _hasSyncedAudioOnce;
        private AutomationPortNode _solidFuelPort;
        private AutomationPortNode _fluidFuelPort;
        private FuelPipeVisualSyncer _fuelPipeVisualSyncer;

        public bool IsPlaced { get { return _isPlaced; } }
        public bool HasFuel { get { return _logic.HasFuel; } }
        public float FuelUnits { get { return _logic.FuelUnits; } }
        public int SpeedGear { get { return _logic.SpeedGear; } }
        public bool IsGridTripped { get { return _gridTripped; } }
        public AutomationPortNode SolidFuelPort { get { return _solidFuelPort; } }
        public AutomationPortNode FluidFuelPort { get { return _fluidFuelPort; } }

        public bool IsRunning
        {
            get { return _logic.IsRunning(_isPlaced, GameConfigStore.GetBiofuelTurbineConfig()); }
        }

        public float SpeedMultiplier
        {
            get { return _logic.GetGearMultiplier(GameConfigStore.GetBiofuelTurbineConfig()); }
        }

        public float RatedOutputW
        {
            get { return _logic.ComputeRatedOutputW(_isPlaced, GameConfigStore.GetBiofuelTurbineConfig()); }
        }

        public float CurrentOutputW
        {
            get { return (IsRunning && !_gridTripped) ? _assignedOutputW : 0f; }
        }

        public float MaxFuelUnits
        {
            get
            {
                BiofuelTurbineConfig cfg = GameConfigStore.GetBiofuelTurbineConfig();
                return cfg != null ? cfg.MaxFuelUnits : 0f;
            }
        }

        public float FuelRatio
        {
            get { return _logic.GetFuelRatio(GameConfigStore.GetBiofuelTurbineConfig()); }
        }

        public string MachineTypeId { get { return TypeId; } }
        public Transform MachineTransform { get { return transform; } }
        public string MachineDisplayName { get { return LocalizationStore.T("item.biofuel_turbine.name"); } }
        public bool IsWrenchTargetActive { get { return _isPlaced; } }

        public Vector3 GetCableBaseWorldPosition()
        {
            return transform.TransformPoint(new Vector3(0f, DeckCableNode.CableCenterHeight, 2.14f));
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
            if (fuelBarRenderers != null && fuelBarRenderers.Length > 0)
            {
                _fuelBarMatInstances = new Material[fuelBarRenderers.Length];
                for (int i = 0; i < fuelBarRenderers.Length; i++)
                {
                    if (fuelBarRenderers[i] != null)
                    {
                        _fuelBarMatInstances[i] = fuelBarRenderers[i].material;
                    }
                }
            }

            if (interactTriggerObject != null)
            {
                int layer = LayerMask.NameToLayer("RaycastInteractable");
                if (layer >= 0) interactTriggerObject.layer = layer;
            }

            PowerGridManager.RegisterNode(this);
            MachineStateRegistry.Register(this);
            BindAutomationPorts();
            VanillaFuelSupplyAdapter.RegisterMachineFuelInlet(
                transform,
                FuelInletAnchorTileLocal,
                FuelInletOutwardDirLocal,
                FuelInletFlangeProbeLocal);
            _fuelPipeVisualSyncer = FuelPipeVisualSyncer.AttachIfClient(this);
            PollVanillaFuelPipeNetwork(0f);
            UpdateVisuals(Time.time);
        }

        private void OnDestroy()
        {
            RuntimeServices.Audio.ReleaseMachineAudio(this);
            if (_fuelPipeVisualSyncer != null)
            {
                _fuelPipeVisualSyncer.DisconnectAndRestore();
                _fuelPipeVisualSyncer = null;
            }
            VanillaFuelSupplyAdapter.UnregisterMachineFuelInlet(transform);
            UnbindAutomationPorts();
            MachineStateRegistry.Unregister(this);
            PowerGridManager.UnregisterNode(this);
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
                if (port == null || !port.AcceptsInput)
                {
                    continue;
                }
                if (port.medium == AutomationTransportMedium.SolidBelt && _solidFuelPort == null)
                {
                    _solidFuelPort = port;
                    port.BindAndActivate(this, fuelHandler, IsAutomationFuelInScope);
                }
                else if (port.medium == AutomationTransportMedium.FluidPipe && _fluidFuelPort == null)
                {
                    _fluidFuelPort = port;
                    port.BindAndActivate(this, fuelHandler, IsAutomationFuelInScope);
                }
            }
        }

        private void UnbindAutomationPorts()
        {
            if (_solidFuelPort != null)
            {
                _solidFuelPort.Deactivate();
                _solidFuelPort = null;
            }
            if (_fluidFuelPort != null)
            {
                _fluidFuelPort.Deactivate();
                _fluidFuelPort = null;
            }
        }

        private static bool IsBiofuelItem(int itemIndex, BiofuelTurbineConfig cfg)
        {
            if (itemIndex == 0 || cfg == null || string.IsNullOrEmpty(cfg.FuelItemName))
            {
                return false;
            }
            Item_Base item = ItemManager.GetItemByIndex(itemIndex);
            return item != null && string.Equals(item.UniqueName, cfg.FuelItemName, System.StringComparison.OrdinalIgnoreCase);
        }

        private bool IsAutomationFuelInScope(int itemIndex)
        {
            return IsBiofuelItem(itemIndex, GameConfigStore.GetBiofuelTurbineConfig());
        }

        private bool CanAcceptAutomationFuel(int itemIndex)
        {
            BiofuelTurbineConfig cfg = GameConfigStore.GetBiofuelTurbineConfig();
            if (!_isPlaced || cfg == null || _logic.FuelUnits >= cfg.MaxFuelUnits - 0.5f)
            {
                return false;
            }
            return IsBiofuelItem(itemIndex, cfg);
        }

        private int TryPushAutomationFuel(int itemIndex, int maxCount)
        {
            BiofuelTurbineConfig cfg = GameConfigStore.GetBiofuelTurbineConfig();
            if (!RaftGameFacade.IsHost || maxCount <= 0 || cfg == null || !CanAcceptAutomationFuel(itemIndex))
            {
                return 0;
            }

            float perItem = cfg.FuelPerBiofuelItem;
            if (perItem <= 0f)
            {
                return 0;
            }

            int consumed = 0;
            while (consumed < maxCount && _logic.FuelUnits < cfg.MaxFuelUnits - 0.5f)
            {
                if (_logic.TryAddFuel(perItem, cfg) <= 0.01f)
                {
                    break;
                }
                consumed++;
            }

            if (consumed > 0)
            {
                UpdateVisuals(Time.time);
                PowerGridManager.RecalculatePowerGrid();
                IndustrialNetworkSync.BroadcastMachineState(this);
            }
            return consumed;
        }

        /// <summary>
        /// 预留流体管道供油能力：外部流体管道系统或相邻原版生物燃料储罐可通过此权威入口向涡轮机注油。
        /// </summary>
        public float TryInjectLiquidBiofuelHost(float requestedUnits)
        {
            if (!RaftGameFacade.IsHost || !_isPlaced || requestedUnits <= 0.01f)
            {
                return 0f;
            }
            BiofuelTurbineConfig cfg = GameConfigStore.GetBiofuelTurbineConfig();
            float added = _logic.TryAddFuel(requestedUnits, cfg);
            if (added > 0.01f)
            {
                UpdateVisuals(Time.time);
                PowerGridManager.RecalculatePowerGrid();
            }
            return added;
        }

        public bool TryAddFuelFromPlayer(Network_Player player)
        {
            BiofuelTurbineConfig cfg = GameConfigStore.GetBiofuelTurbineConfig();
            if (!_isPlaced || player == null || player.Inventory == null || cfg == null)
            {
                return false;
            }
            if (_logic.FuelUnits >= cfg.MaxFuelUnits - 0.5f || string.IsNullOrEmpty(cfg.FuelItemName))
            {
                return false;
            }

            Item_Base fuelItem = ItemManager.GetItemByName(cfg.FuelItemName);
            if (fuelItem == null || VanillaInventoryCompat.CountRealItems(player.Inventory, fuelItem.UniqueIndex) <= 0)
            {
                return false;
            }

            player.Inventory.RemoveItem(cfg.FuelItemName, 1);
            Dictionary<string, string> args = new Dictionary<string, string>();
            args["units"] = StateCodec.FormatFloat(cfg.FuelPerBiofuelItem);
            string fb;
            IndustrialNetworkSync.RequestMachineCommand(this, "add_fuel", args, out fb);
            return true;
        }

        public void WriteState(Dictionary<string, string> data)
        {
            data["fuel"] = StateCodec.FormatFloat(_logic.FuelUnits);
            data["gear"] = StateCodec.FormatInt(_logic.SpeedGear);
        }

        public void ApplyState(Dictionary<string, string> data)
        {
            BiofuelTurbineConfig cfg = GameConfigStore.GetBiofuelTurbineConfig();
            float fuel = StateCodec.GetFloat(data, "fuel", _logic.FuelUnits);
            int gear = StateCodec.GetInt(data, "gear", _logic.SpeedGear);
            _logic.RestoreState(fuel, gear, cfg);
            UpdateVisuals(Time.time);
            PowerGridManager.RecalculatePowerGrid();
        }

        public bool ExecuteHostCommand(string command, Dictionary<string, string> args, out string feedback)
        {
            feedback = string.Empty;
            BiofuelTurbineConfig cfg = GameConfigStore.GetBiofuelTurbineConfig();
            if (command == "add_fuel")
            {
                float units = StateCodec.GetFloat(args, "units", cfg != null ? cfg.FuelPerBiofuelItem : 100f);
                _logic.TryAddFuel(units, cfg);
                UpdateVisuals(Time.time);
                PowerGridManager.RecalculatePowerGrid();
                return true;
            }
            if (command == "cycle_gear")
            {
                if (!_logic.HasFuel)
                {
                    return false;
                }
                _logic.CycleGear(cfg);
                UpdateVisuals(Time.time);
                PowerGridManager.RecalculatePowerGrid();
                return true;
            }
            return false;
        }

        public bool HandleWrenchLeftClick(out string toastMessage)
        {
            toastMessage = null;
            if (!_logic.HasFuel)
            {
                return true;
            }
            string fb;
            IndustrialNetworkSync.RequestMachineCommand(this, "cycle_gear", null, out fb);
            return true;
        }

        private void PollVanillaFuelPipeNetwork(float pollDt)
        {
            FuelInletConnectionStatus status = VanillaFuelSupplyAdapter.EvaluateFuelInletConnection(
                transform,
                FuelInletAnchorTileLocal,
                FuelInletOutwardDirLocal,
                FuelInletFlangeProbeLocal);

            if (_fuelPipeVisualSyncer != null)
            {
                _fuelPipeVisualSyncer.ApplyStatus(status);
            }

            if (!RaftGameFacade.IsHost || pollDt <= 0f || status == null || !status.IsPipeConnected || !status.HasFuelSource)
            {
                return;
            }

            BiofuelTurbineConfig cfg = GameConfigStore.GetBiofuelTurbineConfig();
            if (cfg == null)
            {
                return;
            }

            float deficit = cfg.MaxFuelUnits - _logic.FuelUnits;
            if (deficit <= 0.5f)
            {
                return;
            }

            float maxRequest = Mathf.Min(deficit, FuelPipeMaxDrawRatePerSec * pollDt);
            float drawn = status.TryDrawBiofuel(maxRequest);
            if (drawn > 0.01f)
            {
                float added = _logic.TryAddFuel(drawn, cfg);
                if (added > 0.01f)
                {
                    UpdateVisuals(Time.time);
                    PowerGridManager.RecalculatePowerGrid();
                    IndustrialNetworkSync.BroadcastMachineState(this);
                }
            }
        }

        private void Update()
        {
            if (!_isPlaced)
            {
                return;
            }

            BiofuelTurbineConfig cfg = GameConfigStore.GetBiofuelTurbineConfig();
            _pipePollTimer += Time.deltaTime;
            if (_pipePollTimer >= FuelPipePollIntervalSeconds)
            {
                float pollDt = _pipePollTimer;
                _pipePollTimer = 0f;
                PollVanillaFuelPipeNetwork(pollDt);
            }

            bool active = IsRunning && !_gridTripped;
            if (active)
            {
                bool depleted = _logic.StepFuelBurn(
                    Time.deltaTime,
                    _isPlaced,
                    _isConnectedToGrid,
                    _gridLoadRatio,
                    _gridTripped,
                    cfg);
                if (depleted)
                {
                    UpdateVisuals(Time.time);
                    PowerGridManager.RecalculatePowerGrid();
                }
                else
                {
                    float speed = SpeedMultiplier;
                    _animTime += Time.deltaTime * speed;
                    if (turbineRotorTransform != null)
                    {
                        turbineRotorTransform.Rotate(Vector3.right, 520f * speed * Time.deltaTime, Space.Self);
                    }
                }
            }

            UpdateVisuals(Time.time);

            float pitchMult = 0.86f + 0.14f * Mathf.Max(0.5f, SpeedMultiplier);
            RuntimeServices.Audio.SyncMachineLoop(
                this,
                "biofuel_turbine_loop.wav",
                active,
                !_hasSyncedAudioOnce,
                TypeId,
                3,
                0.76f,
                3.0f,
                28.0f,
                pitchMult,
                "biofuel_turbine_start.wav",
                "biofuel_turbine_stop.wav");
            _hasSyncedAudioOnce = true;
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
                else if (!_logic.HasFuel)
                {
                    baseColor = new Color(0.75f, 0.14f, 0.14f, 1f);
                    emissionScale = 0.35f;
                }
                else if (_logic.SpeedGear == 0)
                {
                    baseColor = new Color(0.95f, 0.70f, 0.12f, 1f);
                    emissionScale = 0.70f;
                }
                else
                {
                    float pulse = 0.70f + 0.30f * Mathf.Sin(time * 6.5f);
                    baseColor = new Color(0.14f * pulse, 0.96f * pulse, 0.50f * pulse, 1f);
                    emissionScale = 1.6f;
                }

                _indicatorMatInstance.color = baseColor;
                if (_indicatorMatInstance.HasProperty("_EmissionColor"))
                {
                    _indicatorMatInstance.EnableKeyword("_EMISSION");
                    _indicatorMatInstance.SetColor("_EmissionColor", baseColor * emissionScale);
                }
            }

            if (_fuelBarMatInstances != null)
            {
                float ratio = FuelRatio;
                int litCount = ratio <= 0.005f
                    ? 0
                    : Mathf.Clamp(Mathf.CeilToInt(ratio * _fuelBarMatInstances.Length), 0, _fuelBarMatInstances.Length);
                Color fuelColor = new Color(0.92f, 0.62f, 0.12f, 1f);
                Color offColor = new Color(0.14f, 0.16f, 0.18f, 1f);
                for (int i = 0; i < _fuelBarMatInstances.Length; i++)
                {
                    Material m = _fuelBarMatInstances[i];
                    if (m == null) continue;
                    bool lit = i < litCount;
                    m.color = lit ? fuelColor : offColor;
                    if (m.HasProperty("_EmissionColor"))
                    {
                        m.EnableKeyword("_EMISSION");
                        m.SetColor("_EmissionColor", lit ? fuelColor * 1.35f : Color.black);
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

            float maxFuel = MaxFuelUnits;
            if (_gridTripped && _logic.HasFuel)
            {
                RaftGameFacade.ShowInteractPrompt(LocalizationStore.T("hud.generator.prompt_tripped"), localPlayer);
            }
            else if (maxFuel > 0f && _logic.FuelUnits < maxFuel - 0.5f)
            {
                RaftGameFacade.ShowInteractPrompt(LocalizationStore.T("hud.generator.prompt_normal"), localPlayer);
            }
            else
            {
                RaftGameFacade.HideHud(localPlayer);
            }

            if (RaftGameFacade.IsButtonDown("Interact"))
            {
                string msg;
                if (_gridTripped && _logic.HasFuel)
                {
                    IndustrialNetworkSync.RequestBreakerReset(PowerEndpoint.FromNode(this), out msg);
                }
                else
                {
                    if (TryAddFuelFromPlayer(localPlayer))
                    {
                        RuntimeServices.Audio.PlayOneShot3D("gen_refuel.wav", transform.position, 0.72f, 1.5f, 14.0f, 0.04f);
                    }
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
