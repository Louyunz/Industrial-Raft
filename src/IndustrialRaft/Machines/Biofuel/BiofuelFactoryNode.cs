using System;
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

namespace IndustrialRaft.Machines.Biofuel
{
    /// <summary>
    /// 工业生物燃料工厂（29056，3×3 奇数格地基）：
    /// 1. 严格双料（生物质 + 蜂蜜）发酵精馏，左右双通用传送带进料口自动识别并分槽入仓；
    /// 2. 后置 -Z 燃油法兰（Y = 0.14m）直连原版燃油管网（IFluidPipeBiofuelSource，Producer 角色），
    ///    既供 BiofuelTurbineNode 等工业设备按需抽油，也由房主主动向连通的原版燃油储罐/用油设备推油；
    /// 3. 液态燃料富余时自动灌装为原版 BioFuel 罐并经前置出料口送上传送带（或供玩家手动拾取）；
    /// 4. 接入右前模块化控制台（拉闸、急停、三档旋钮、启停双键与实时仪表），HUD 遵循 Action-Only 极简原则。
    /// </summary>
    public sealed class BiofuelFactoryNode : MonoBehaviour,
        IRaycastable,
        IStatefulMachine,
        IControllableMachine,
        IWrenchInteractable,
        IMachineDisplayName,
        IPowerConsumerNode,
        IFluidPipeBiofuelSource
    {
        public const string TypeId = "BIOFAC";

        // 3×3 奇数格底座：后方中央地基格中心 (0, 0, -1.50) 朝 -Z，法兰探针 (0, 0.14, -2.25)
        private static readonly Vector3 FuelOutletAnchorLocal = new Vector3(0f, 0f, -1.50f);
        private static readonly Vector3 FuelOutletOutwardLocal = Vector3.back;
        private static readonly Vector3 FuelOutletFlangeProbeLocal = new Vector3(0f, 0.14f, -2.25f);

        private const float PipeRefreshIntervalSeconds = 0.5f;
        private const float BroadcastDeltaThreshold = 4.0f;

        // 视觉引用（由 ClientPrefabVisualDecorator.Biofuel 绑定）
        public Transform agitatorRotorTransform;
        public Transform biomassLevelTransform;
        public Transform honeyLevelTransform;
        public Transform fuelLevelTransform;
        public Renderer statusLedRenderer;
        public GameObject interactTriggerObject;
        public IndustrialInstrumentAnimator instrumentAnimator;

        private readonly BiofuelFactoryLogic _logic = new BiofuelFactoryLogic();

        private bool _isPlaced;
        private bool _switchOn = true;
        private bool _breakerClosed = true;
        private bool _eStopEngaged;
        private bool _manualPaused;
        private int _operatingMode = 1; // 0=节能0.6x, 1=标准1.0x, 2=超频1.5x
        private bool _isPowered;
        private bool _isGridTripped;
        private bool _isWorking;

        private FuelInletConnectionStatus _fuelPipeStatus;
        private FuelPipeVisualSyncer _fuelPipeVisualSyncer;
        private float _pipeRefreshTimer;
        private float _lastBroadcastFuel = -1f;
        private float _lastBroadcastBiomass = -1f;
        private float _lastBroadcastHoney = -1f;
        private int _lastBroadcastCans = -1;

        private float _dispBiomass;
        private float _dispHoney;
        private float _dispFuel;
        private Material _statusLedMat;
        private bool _isHovered;
        private bool _hasSyncedAudioOnce;

        private AutomationPortNode _intakeLeftPort;
        private AutomationPortNode _intakeRightPort;
        private AutomationPortNode _outputPort;

        // ── IPowerConsumerNode ──
        public PowerEndpointKind PowerKind { get { return PowerEndpointKind.BiofuelFactory; } }
        public bool IsPowerNodePlaced { get { return _isPlaced; } }
        public Transform PowerNodeTransform { get { return transform; } }
        public bool CanResetPowerBreaker { get { return false; } }
        public bool HasDualPowerLeads { get { return true; } }

        public float CurrentPowerGridDemandW
        {
            get
            {
                return _logic.ComputeDemandPowerW(
                    _isPlaced, _switchOn, _breakerClosed, _eStopEngaged, _manualPaused,
                    ModePowerMultiplier, GameConfigStore.GetBiofuelFactoryConfig());
            }
        }

        public void SetGridPowerState(bool powered, bool tripped)
        {
            _isPowered = powered;
            _isGridTripped = tripped;
        }

        public Vector3 GetPowerWorldCenter() { return GetCableBaseWorldPosition(); }
        public Vector3 GetPowerCableBaseWorldPosition() { return GetCableBaseWorldPosition(); }

        public void GetPowerTerminalPositions(Vector3 towardWorldPoint, out Vector3 posRed, out Vector3 posBlue, out Vector3 posJunction, out Vector3 exitDir)
        {
            Transform t = transform;
            posRed = t.TransformPoint(new Vector3(1.45f, 0.27f, 2.02f));
            posBlue = t.TransformPoint(new Vector3(1.65f, 0.27f, 2.02f));
            posJunction = t.TransformPoint(new Vector3(1.55f, 0.23f, 2.12f));
            exitDir = (t.forward - t.up * 0.20f).normalized;
        }

        public Vector3 GetCableBaseWorldPosition()
        {
            return transform.TransformPoint(new Vector3(1.55f, DeckCableNode.CableCenterHeight, 2.08f));
        }

        // ── IFluidPipeBiofuelSource ──
        public Transform SourceTransform { get { return transform; } }
        public FluidSourceRole SourceRole { get { return FluidSourceRole.Producer; } }
        public float AvailableBiofuel { get { return _logic.FuelTankUnits; } }

        public float BiofuelCapacity
        {
            get
            {
                BiofuelFactoryConfig cfg = GameConfigStore.GetBiofuelFactoryConfig();
                return cfg != null ? cfg.FuelTankCapacity : 600f;
            }
        }

        public float TryDrawBiofuelHost(float maxNeeded)
        {
            if (!_isPlaced || !RaftGameFacade.IsHost)
            {
                return 0f;
            }
            float drawn = _logic.TryDrawLiquidFuelHost(maxNeeded);
            if (drawn > 0.01f)
            {
                TryBroadcastStateIfChanged(false);
            }
            return drawn;
        }

        public void GetFuelPipePorts(List<FluidPipePortDescriptor> outPorts)
        {
            if (outPorts == null)
            {
                return;
            }
            outPorts.Add(new FluidPipePortDescriptor(
                FuelOutletAnchorLocal,
                FuelOutletOutwardLocal,
                FuelOutletFlangeProbeLocal));
        }

        // ── IStatefulMachine / IMachineDisplayName / IWrenchInteractable ──
        public string MachineTypeId { get { return TypeId; } }
        public string MachineDisplayName { get { return LocalizationStore.T("item.biofuel_factory.name"); } }
        public bool IsPlaced { get { return _isPlaced; } }
        public Transform MachineTransform { get { return transform; } }
        public bool IsWrenchTargetActive { get { return _isPlaced; } }

        public float ModeSpeedMultiplier
        {
            get
            {
                ProcessorOperatingModeConfig cfg = GameConfigStore.GetProcessorOperatingMode(_operatingMode);
                return cfg != null && cfg.SpeedMultiplier > 0.01f ? cfg.SpeedMultiplier : 1f;
            }
        }

        public float ModePowerMultiplier
        {
            get
            {
                ProcessorOperatingModeConfig cfg = GameConfigStore.GetProcessorOperatingMode(_operatingMode);
                return cfg != null && cfg.PowerMultiplier > 0.01f ? cfg.PowerMultiplier : 1f;
            }
        }

        public string OperatingModeName
        {
            get
            {
                ProcessorOperatingModeConfig cfg = GameConfigStore.GetProcessorOperatingMode(_operatingMode);
                return cfg != null && !string.IsNullOrEmpty(cfg.Label) ? cfg.Label : "1.0x";
            }
        }

        private void Start()
        {
            Block blk = GetComponent<Block>();
            if (!_isPlaced && blk != null && blk.hasBeenPlaced)
            {
                ActivateMachine();
            }
        }

        public void OnBlockPlaced() { ActivateMachine(); }
        public void OnBlockPlacedInterface() { ActivateMachine(); }

        private void ActivateMachine()
        {
            if (_isPlaced)
            {
                return;
            }
            _isPlaced = true;

            if (statusLedRenderer != null)
            {
                _statusLedMat = statusLedRenderer.material;
            }
            if (interactTriggerObject != null)
            {
                int layer = LayerMask.NameToLayer("RaycastInteractable");
                if (layer >= 0) interactTriggerObject.layer = layer;
            }

            if (instrumentAnimator != null)
            {
                instrumentAnimator.ResolveRuntimeRigs();
            }

            PowerGridManager.RegisterNode(this);
            MachineStateRegistry.Register(this);
            VanillaFuelSupplyAdapter.RegisterBiofuelSource(this);
            _fuelPipeVisualSyncer = FuelPipeVisualSyncer.AttachIfClient(this);
            BindAutomationPorts();
            RefreshFuelPipeConnection(0f);
            UpdateVisuals(0f);
        }

        private void OnDestroy()
        {
            RuntimeServices.Audio.ReleaseMachineAudio(this);
            if (_fuelPipeVisualSyncer != null)
            {
                _fuelPipeVisualSyncer.DisconnectAndRestore();
                _fuelPipeVisualSyncer = null;
            }
            VanillaFuelSupplyAdapter.UnregisterBiofuelSource(this);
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

            IItemPortHandler universalIntakeHandler = new DelegateItemPortHandler(
                CanAcceptAutomationInput,
                TryPushAutomationInput,
                null,
                null);

            IItemPortHandler outputHandler = new DelegateItemPortHandler(
                null,
                null,
                CanProvideAutomationOutput,
                TryPullAutomationOutput);

            for (int i = 0; i < ports.Length; i++)
            {
                AutomationPortNode port = ports[i];
                if (port == null)
                {
                    continue;
                }
                if (port.portTag == "intake_left")
                {
                    _intakeLeftPort = port;
                    port.BindAndActivate(this, universalIntakeHandler, IsAutomationInputInScope);
                }
                else if (port.portTag == "intake_right")
                {
                    _intakeRightPort = port;
                    port.BindAndActivate(this, universalIntakeHandler, IsAutomationInputInScope);
                }
                else if (port.portTag == "fuel_out")
                {
                    _outputPort = port;
                    port.BindAndActivate(this, outputHandler);
                }
            }
        }

        private void UnbindAutomationPorts()
        {
            if (_intakeLeftPort != null) { _intakeLeftPort.Deactivate(); _intakeLeftPort = null; }
            if (_intakeRightPort != null) { _intakeRightPort.Deactivate(); _intakeRightPort = null; }
            if (_outputPort != null) { _outputPort.Deactivate(); _outputPort = null; }
        }

        private bool IsAutomationInputInScope(int itemIndex)
        {
            if (itemIndex <= 0)
            {
                return false;
            }
            Item_Base item = ItemManager.GetItemByIndex(itemIndex);
            if (item == null || string.IsNullOrEmpty(item.UniqueName))
            {
                return false;
            }
            return BiofuelFactoryLogic.IsItemInProcessingScope(item.UniqueName, GameConfigStore.GetBiofuelFactoryConfig());
        }

        private bool CanAcceptAutomationInput(int itemIndex)
        {
            if (!_isPlaced || itemIndex <= 0)
            {
                return false;
            }
            Item_Base item = ItemManager.GetItemByIndex(itemIndex);
            if (item == null || string.IsNullOrEmpty(item.UniqueName))
            {
                return false;
            }
            return _logic.CanAcceptInput(item.UniqueName, GameConfigStore.GetBiofuelFactoryConfig());
        }

        private int TryPushAutomationInput(int itemIndex, int maxCount)
        {
            if (!_isPlaced || !RaftGameFacade.IsHost || itemIndex <= 0 || maxCount <= 0)
            {
                return 0;
            }
            Item_Base item = ItemManager.GetItemByIndex(itemIndex);
            if (item == null || string.IsNullOrEmpty(item.UniqueName))
            {
                return 0;
            }
            BiofuelFactoryConfig cfg = GameConfigStore.GetBiofuelFactoryConfig();
            int accepted = 0;
            for (int i = 0; i < maxCount; i++)
            {
                if (_logic.TryInsertInput(item.UniqueName, cfg))
                {
                    accepted++;
                }
                else
                {
                    break;
                }
            }
            if (accepted > 0)
            {
                TryBroadcastStateIfChanged(true);
            }
            return accepted;
        }

        private int CanProvideAutomationOutput(int filterItemIndex)
        {
            if (!_isPlaced || _logic.OutputCanCount <= 0)
            {
                return 0;
            }
            BiofuelFactoryConfig cfg = GameConfigStore.GetBiofuelFactoryConfig();
            string outName = cfg != null && !string.IsNullOrEmpty(cfg.OutputItemName) ? cfg.OutputItemName : "BioFuel";
            Item_Base outItem = ItemManager.GetItemByName(outName);
            if (outItem == null)
            {
                return 0;
            }
            if (filterItemIndex != 0 && filterItemIndex != outItem.UniqueIndex)
            {
                return 0;
            }
            return _logic.OutputCanCount;
        }

        private bool TryPullAutomationOutput(int filterItemIndex, out int itemIndex, out int pulledCount)
        {
            itemIndex = 0;
            pulledCount = 0;
            if (!_isPlaced || !RaftGameFacade.IsHost || CanProvideAutomationOutput(filterItemIndex) <= 0)
            {
                return false;
            }

            BiofuelFactoryConfig cfg = GameConfigStore.GetBiofuelFactoryConfig();
            string outName = cfg != null && !string.IsNullOrEmpty(cfg.OutputItemName) ? cfg.OutputItemName : "BioFuel";
            Item_Base outItem = ItemManager.GetItemByName(outName);
            if (outItem == null)
            {
                return false;
            }
            if (_logic.TryTakeOutputCanHost())
            {
                itemIndex = outItem.UniqueIndex;
                pulledCount = 1;
                TryBroadcastStateIfChanged(true);
                return true;
            }
            return false;
        }

        private void Update()
        {
            if (!_isPlaced)
            {
                return;
            }

            float dt = Time.deltaTime;
            BiofuelFactoryConfig cfg = GameConfigStore.GetBiofuelFactoryConfig();

            _pipeRefreshTimer += dt;
            if (_pipeRefreshTimer >= PipeRefreshIntervalSeconds)
            {
                float elapsed = _pipeRefreshTimer;
                _pipeRefreshTimer = 0f;
                RefreshFuelPipeConnection(elapsed);
            }

            bool isPipeConnected = _fuelPipeStatus != null && _fuelPipeStatus.IsPipeConnected;
            if (RaftGameFacade.IsHost)
            {
                bool completedCycle;
                bool bottledCan;
                _isWorking = _logic.StepHost(
                    dt,
                    _isPlaced,
                    _switchOn,
                    _breakerClosed,
                    _eStopEngaged,
                    _manualPaused,
                    _isPowered,
                    _isGridTripped,
                    ModeSpeedMultiplier,
                    isPipeConnected,
                    cfg,
                    out completedCycle,
                    out bottledCan);

                if (completedCycle || bottledCan)
                {
                    TryBroadcastStateIfChanged(true);
                }
            }
            else
            {
                _isWorking = _isPowered && !_isGridTripped
                    && _logic.CanRunRefining(_isPlaced, _switchOn, _breakerClosed, _eStopEngaged, _manualPaused, cfg);
            }

            UpdateVisuals(dt);
            SyncAudio();
        }

        private void RefreshFuelPipeConnection(float elapsedSeconds)
        {
            _fuelPipeStatus = VanillaFuelSupplyAdapter.EvaluateFuelInletConnection(
                transform,
                FuelOutletAnchorLocal,
                FuelOutletOutwardLocal,
                FuelOutletFlangeProbeLocal);

            if (_fuelPipeVisualSyncer != null)
            {
                _fuelPipeVisualSyncer.ApplyStatus(_fuelPipeStatus);
            }

            if (RaftGameFacade.IsHost && elapsedSeconds > 0.01f
                && _fuelPipeStatus != null && _fuelPipeStatus.IsPipeConnected && _fuelPipeStatus.HasVanillaFuelSink)
            {
                BiofuelFactoryConfig cfg = GameConfigStore.GetBiofuelFactoryConfig();
                float maxPushRate = cfg != null && cfg.PipePushRatePerSec > 0.1f ? cfg.PipePushRatePerSec : 30f;
                float budget = Mathf.Min(_logic.FuelTankUnits, maxPushRate * elapsedSeconds);
                if (budget > 0.05f)
                {
                    float pushed = _fuelPipeStatus.TryPushBiofuelToVanillaSinks(budget);
                    if (pushed > 0.01f)
                    {
                        _logic.TryDrawLiquidFuelHost(pushed);
                        TryBroadcastStateIfChanged(false);
                    }
                }
            }
        }

        private void TryBroadcastStateIfChanged(bool force)
        {
            if (!RaftGameFacade.IsHost)
            {
                return;
            }

            bool significant = force
                || Mathf.Abs(_logic.FuelTankUnits - _lastBroadcastFuel) >= BroadcastDeltaThreshold
                || Mathf.Abs(_logic.BiomassUnits - _lastBroadcastBiomass) >= BroadcastDeltaThreshold
                || Mathf.Abs(_logic.HoneyUnits - _lastBroadcastHoney) >= 0.5f
                || _logic.OutputCanCount != _lastBroadcastCans;

            if (!significant)
            {
                return;
            }

            _lastBroadcastFuel = _logic.FuelTankUnits;
            _lastBroadcastBiomass = _logic.BiomassUnits;
            _lastBroadcastHoney = _logic.HoneyUnits;
            _lastBroadcastCans = _logic.OutputCanCount;
            IndustrialNetworkSync.BroadcastMachineState(this);
        }

        private void UpdateVisuals(float dt)
        {
            if (!RuntimeServices.HasClient)
            {
                return;
            }

            BiofuelFactoryConfig cfg = GameConfigStore.GetBiofuelFactoryConfig();
            float lerp = dt > 0f ? Mathf.Clamp01(dt * 6f) : 1f;
            _dispBiomass = Mathf.Lerp(_dispBiomass, _logic.GetBiomassRatio(cfg), lerp);
            _dispHoney = Mathf.Lerp(_dispHoney, _logic.GetHoneyRatio(cfg), lerp);
            _dispFuel = Mathf.Lerp(_dispFuel, _logic.GetFuelTankRatio(cfg), lerp);

            ApplyLevelBarScale(biomassLevelTransform, _dispBiomass);
            ApplyLevelBarScale(honeyLevelTransform, _dispHoney);
            ApplyLevelBarScale(fuelLevelTransform, _dispFuel);

            if (agitatorRotorTransform != null && _isWorking && dt > 0f)
            {
                agitatorRotorTransform.Rotate(Vector3.up, 165f * ModeSpeedMultiplier * dt, Space.Self);
            }

            if (_statusLedMat != null)
            {
                Color baseCol;
                Color emisCol;
                if (_isGridTripped || _eStopEngaged || !_breakerClosed)
                {
                    baseCol = new Color(0.86f, 0.16f, 0.14f, 1f);
                    emisCol = new Color(0.75f, 0.10f, 0.08f, 1f);
                }
                else if (_isWorking)
                {
                    baseCol = new Color(0.18f, 0.88f, 0.34f, 1f);
                    emisCol = new Color(0.12f, 0.72f, 0.24f, 1f);
                }
                else if (_isPowered && _switchOn && !_manualPaused)
                {
                    baseCol = new Color(0.92f, 0.68f, 0.14f, 1f);
                    emisCol = new Color(0.65f, 0.44f, 0.06f, 1f);
                }
                else
                {
                    baseCol = new Color(0.32f, 0.34f, 0.36f, 1f);
                    emisCol = Color.black;
                }
                _statusLedMat.color = baseCol;
                if (_statusLedMat.HasProperty("_EmissionColor"))
                {
                    _statusLedMat.SetColor("_EmissionColor", emisCol);
                }
            }
        }

        private static void ApplyLevelBarScale(Transform bar, float ratio)
        {
            if (bar == null)
            {
                return;
            }
            Vector3 s = bar.localScale;
            s.y = Mathf.Clamp(ratio, 0.02f, 1f);
            bar.localScale = s;
        }

        private void SyncAudio()
        {
            if (!RuntimeServices.HasClient)
            {
                return;
            }
            bool immediate = !_hasSyncedAudioOnce;
            _hasSyncedAudioOnce = true;

            RuntimeServices.Audio.SyncMachineLoop(
                this,
                "biofuel_factory_loop",
                _isWorking,
                immediate,
                "biofuel_factory",
                3,
                0.55f,
                2.5f,
                20.0f,
                0.88f + 0.14f * ModeSpeedMultiplier);
        }

        // ── IControllableMachine ──
        public MachineTelemetry GetTelemetry()
        {
            BiofuelFactoryConfig cfg = GameConfigStore.GetBiofuelFactoryConfig();
            float ratedW = cfg != null ? cfg.ActivePowerW * ModePowerMultiplier : 180f;
            float curW = (_isPowered && !_isGridTripped) ? CurrentPowerGridDemandW : 0f;

            MachineTelemetry t = new MachineTelemetry();
            t.DisplayName = MachineDisplayName;
            t.IsPlaced = _isPlaced;
            t.IsPowered = _isPowered;
            t.IsWorking = _isWorking;
            t.IsTripped = _isGridTripped;
            t.IsBreakerClosed = _breakerClosed;
            t.IsEStopEngaged = _eStopEngaged;
            t.IsManualPaused = _manualPaused;
            t.OperatingMode = _operatingMode;
            t.OperatingModeName = OperatingModeName;
            t.CurrentPowerW = curW;
            t.RatedPowerW = ratedW;
            t.LoadRatio = ratedW > 0.1f ? Mathf.Clamp01(curW / ratedW) : 0f;
            t.GaugeLabel = "FUEL";
            t.GaugeReadingText = string.Format("{0:0}%", _logic.GetFuelTankRatio(cfg) * 100f);
            return t;
        }

        public string ToggleBreaker()
        {
            string fb;
            IndustrialNetworkSync.RequestMachineCommand(this, "breaker", null, out fb);
            return string.Empty;
        }

        public string ToggleEmergencyStop()
        {
            string fb;
            IndustrialNetworkSync.RequestMachineCommand(this, "estop", null, out fb);
            return string.Empty;
        }

        public string CycleOperatingMode()
        {
            string fb;
            IndustrialNetworkSync.RequestMachineCommand(this, "mode", null, out fb);
            return string.Empty;
        }

        public string TriggerStartButton()
        {
            string fb;
            IndustrialNetworkSync.RequestMachineCommand(this, "start", null, out fb);
            return string.Empty;
        }

        public string TriggerStopButton()
        {
            string fb;
            IndustrialNetworkSync.RequestMachineCommand(this, "stop", null, out fb);
            return string.Empty;
        }

        public bool HandleWrenchLeftClick(out string toastMessage)
        {
            return IndustrialNetworkSync.RequestMachineCommand(this, "toggle", null, out toastMessage);
        }

        // ── IRaycastable (Action-Only HUD) ──
        public void OnIsRayed()
        {
            if (!_isPlaced)
            {
                return;
            }
            _isHovered = true;
            Network_Player localPlayer = RaftGameFacade.LocalPlayer;
            if (localPlayer == null)
            {
                return;
            }

            BiofuelFactoryConfig cfg = GameConfigStore.GetBiofuelFactoryConfig();
            Item_Base held = RaftGameFacade.GetSelectedHotbarItem(localPlayer);
            if (held != null && _logic.CanAcceptInput(held.UniqueName, cfg))
            {
                string prompt = LocalizationStore.T(
                    "hud.biofuel_factory.insert_item",
                    RaftGameFacade.GetItemDisplayName(held));
                RaftGameFacade.ShowInteractPrompt(prompt, localPlayer);

                if (MyInput.GetButtonDown("Interact"))
                {
                    if (VanillaInventoryCompat.TryRemoveExact(localPlayer.Inventory, held.UniqueIndex, 1) > 0)
                    {
                        Dictionary<string, string> args = new Dictionary<string, string>();
                        args["item"] = held.UniqueName;
                        string fb;
                        IndustrialNetworkSync.RequestMachineCommand(this, "insert", args, out fb);
                    }
                }
                return;
            }

            if (_logic.OutputCanCount > 0)
            {
                string outName = cfg != null && !string.IsNullOrEmpty(cfg.OutputItemName) ? cfg.OutputItemName : "BioFuel";
                Item_Base outItem = ItemManager.GetItemByName(outName);
                string disp = outItem != null ? RaftGameFacade.GetItemDisplayName(outItem) : outName;
                string prompt = LocalizationStore.T("hud.biofuel_factory.take_output", disp);
                RaftGameFacade.ShowInteractPrompt(prompt, localPlayer);

                if (MyInput.GetButtonDown("Interact"))
                {
                    if (outItem != null && VanillaInventoryCompat.CanAccept(localPlayer.Inventory, outItem.UniqueIndex, null))
                    {
                        string fb;
                        if (IndustrialNetworkSync.RequestMachineCommand(this, "take", null, out fb))
                        {
                            VanillaInventoryCompat.TryAddExact(localPlayer.Inventory, outItem.UniqueIndex, 1);
                        }
                    }
                }
                return;
            }

            RaftGameFacade.HideHud(localPlayer);
        }

        public void OnRayEnter() { }

        public void OnRayExit()
        {
            if (!_isHovered)
            {
                return;
            }
            _isHovered = false;
            RaftGameFacade.HideHud(RaftGameFacade.LocalPlayer);
        }

        // ── IStatefulMachine ──
        public void WriteState(Dictionary<string, string> data)
        {
            data["on"] = _switchOn ? "1" : "0";
            data["brk"] = _breakerClosed ? "1" : "0";
            data["est"] = _eStopEngaged ? "1" : "0";
            data["pau"] = _manualPaused ? "1" : "0";
            data["mod"] = StateCodec.FormatInt(_operatingMode);
            data["bio"] = StateCodec.FormatFloat(_logic.BiomassUnits);
            data["hon"] = StateCodec.FormatFloat(_logic.HoneyUnits);
            data["ful"] = StateCodec.FormatFloat(_logic.FuelTankUnits);
            data["prg"] = StateCodec.FormatFloat(_logic.CycleProgress);
            data["can"] = StateCodec.FormatInt(_logic.OutputCanCount);
        }

        public void ApplyState(Dictionary<string, string> data)
        {
            if (data == null)
            {
                return;
            }
            string raw;
            if (data.TryGetValue("on", out raw)) _switchOn = raw != "0";
            if (data.TryGetValue("brk", out raw)) _breakerClosed = raw != "0";
            if (data.TryGetValue("est", out raw)) _eStopEngaged = raw == "1";
            if (data.TryGetValue("pau", out raw)) _manualPaused = raw == "1";
            _operatingMode = Mathf.Clamp(StateCodec.GetInt(data, "mod", _operatingMode), 0, 2);

            float bio = StateCodec.GetFloat(data, "bio", _logic.BiomassUnits);
            float hon = StateCodec.GetFloat(data, "hon", _logic.HoneyUnits);
            float ful = StateCodec.GetFloat(data, "ful", _logic.FuelTankUnits);
            float prg = StateCodec.GetFloat(data, "prg", _logic.CycleProgress);
            int can = StateCodec.GetInt(data, "can", _logic.OutputCanCount);

            _logic.SetState(bio, hon, ful, prg, can, GameConfigStore.GetBiofuelFactoryConfig());
            UpdateVisuals(0f);
        }

        public bool ExecuteHostCommand(string command, Dictionary<string, string> args, out string feedback)
        {
            feedback = string.Empty;
            BiofuelFactoryConfig cfg = GameConfigStore.GetBiofuelFactoryConfig();

            if (command == "toggle")
            {
                _switchOn = !_switchOn;
                return true;
            }
            if (command == "breaker")
            {
                _breakerClosed = !_breakerClosed;
                return true;
            }
            if (command == "estop")
            {
                _eStopEngaged = !_eStopEngaged;
                return true;
            }
            if (command == "mode")
            {
                _operatingMode = (_operatingMode + 1) % 3;
                return true;
            }
            if (command == "start")
            {
                _manualPaused = false;
                _switchOn = true;
                return true;
            }
            if (command == "stop")
            {
                _manualPaused = true;
                return true;
            }
            if (command == "insert")
            {
                string itemName;
                if (args != null && args.TryGetValue("item", out itemName) && _logic.TryInsertInput(itemName, cfg))
                {
                    return true;
                }
                return false;
            }
            if (command == "take")
            {
                return _logic.TryTakeOutputCanHost();
            }

            return false;
        }
    }
}
