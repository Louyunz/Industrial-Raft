using System.Collections.Generic;
using IndustrialRaft.Client.Presenters;
using IndustrialRaft.Compat;
using IndustrialRaft.Core;
using IndustrialRaft.Systems;
using IndustrialRaft.Systems.Config;
using IndustrialRaft.Systems.Fluids;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Machines
{
    /// <summary>
    /// 工业反渗透净水机（29045，2×2 地基）：
    /// 1. 需放置于海平面木筏边缘/水口旁（自动抽取无限海水）或手动注入海水，通电后以高通量持续产出淡水；
    /// 2. 实现通用 IFluidPipeFreshWaterSource（FluidSourceRole.Producer），后方 -Z 标准蓝色法兰（Y=0.14m）直连原版淡水管网，
    ///    自动为超算水冷、工业储水罐、洗矿机、电解槽、阳离子炮与小型洒水器供水；
    /// 3. 实现 IControllableMachine，接入右前模块化控制台（拉闸断路器、急停按钮、三档旋钮、启停双键及实时功率/压力指针表）。
    /// </summary>
    public sealed class IndustrialDesalinatorNode : MonoBehaviour,
        IRaycastable, IStatefulMachine, IControllableMachine, IWrenchInteractable, IMachineDisplayName, IFluidPipeFreshWaterSource, IPowerConsumerNode
    {
        public PowerEndpointKind PowerKind { get { return PowerEndpointKind.IndustrialDesalinator; } }
        public bool IsPowerNodePlaced { get { return IsPlaced; } }
        public Transform PowerNodeTransform { get { return transform; } }
        public bool CanResetPowerBreaker { get { return false; } }
        public bool HasDualPowerLeads { get { return true; } }
        public float CurrentPowerGridDemandW { get { return IsDemandingPower ? EffectiveDemandPowerW : 0f; } }
        public void SetGridPowerState(bool powered, bool tripped) { SetGridState(powered, tripped); }
        public Vector3 GetPowerWorldCenter() { return GetCableBaseWorldPosition(); }
        public Vector3 GetPowerCableBaseWorldPosition() { return GetCableBaseWorldPosition(); }
        public void GetPowerTerminalPositions(Vector3 towardWorldPoint, out Vector3 posRed, out Vector3 posBlue, out Vector3 posJunction, out Vector3 exitDir)
        {
            Transform t = transform;
            posRed = t.TransformPoint(new Vector3(0.678f, 0.267f, 1.291f));
            posBlue = t.TransformPoint(new Vector3(0.882f, 0.267f, 1.291f));
            posJunction = t.TransformPoint(new Vector3(0.780f, 0.230f, 1.390f));
            exitDir = (t.forward - t.up * 0.20f).normalized;
        }

        public const string TypeId = "DESAL";

        private const float PipeRefreshIntervalSeconds = 0.5f;
        private const float BroadcastDeltaThreshold = 4.0f;

        private static readonly Vector3 OutletAnchorLocal = new Vector3(
            WaterInletGeometry.DesalinatorOutletAnchorX,
            0f,
            WaterInletGeometry.DesalinatorOutletAnchorZ);

        private static readonly Vector3 OutletOutwardLocal = Vector3.back;

        private static readonly Vector3 OutletFlangeProbeLocal = new Vector3(
            WaterInletGeometry.DesalinatorOutletAnchorX,
            WaterInletGeometry.DesalinatorOutletFlangeY,
            WaterInletGeometry.DesalinatorOutletFlangeZ);

        public static float ActivePowerW { get { return IndustrialDesalinatorLogic.ActivePowerW; } }
        public static float StandbyPowerW { get { return IndustrialDesalinatorLogic.StandbyPowerW; } }
        public static float FreshWaterCapacityVal { get { return IndustrialDesalinatorLogic.FreshWaterCapacity; } }
        public static float SeawaterBufferCapacityVal { get { return IndustrialDesalinatorLogic.SeawaterBufferCapacity; } }
        public static float ProductionRatePerSec { get { return IndustrialDesalinatorLogic.ProductionRatePerSec; } }

        public Transform waterLevelTransform;
        public Transform pumpRotorTransform;
        public Renderer statusLedRenderer;
        public GameObject interactTriggerObject;
        public IndustrialInstrumentAnimator instrumentAnimator;

        private bool _isPlaced;
        private bool _switchOn = true;
        private bool _breakerClosed = true;
        private bool _eStopEngaged;
        private bool _manualPaused;
        private int _operatingMode = 1; // 0=节能, 1=标准, 2=超频
        private bool _isPowered;
        private bool _isGridTripped;
        private bool _hasOceanAccess;
        private bool _isProducing;
        private bool _wasProducing;

        private FluidTankLogic _freshTank;
        private FluidTankLogic _seawaterBuffer;
        private WaterInletConnectionStatus _outletPipeStatus;
        private WaterPipeVisualSyncer _pipeVisualSyncer;

        private float _pipeRefreshTimer;
        private float _lastBroadcastWater = -1f;
        private float _displayFillRatio;
        private Material _statusLedMat;
        private bool _isHovered;
        private bool _hasSyncedAudioOnce;
        private bool _wasSwitchOnAudio;

        public string MachineTypeId { get { return TypeId; } }
        public string MachineDisplayName { get { return LocalizationStore.T("item.industrial_desalinator.name"); } }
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
                return cfg != null && !string.IsNullOrEmpty(cfg.Label) ? cfg.Label : string.Empty;
            }
        }

        public bool IsSwitchOn { get { return _switchOn; } }
        public bool IsBreakerClosed { get { return _breakerClosed; } }
        public bool IsEStopEngaged { get { return _eStopEngaged; } }
        public bool IsManualPaused { get { return _manualPaused || !_switchOn; } }
        public int OperatingMode { get { return _operatingMode; } }
        public bool IsLocallyEnabled { get { return _switchOn && _breakerClosed && !_eStopEngaged && !_manualPaused; } }
        public bool IsPowered { get { return _isPowered; } }
        public bool IsGridTripped { get { return _isGridTripped; } }
        public bool HasOceanAccess { get { return _hasOceanAccess; } }
        public bool IsProducing { get { return _isProducing; } }
        public bool IsDemandingPower { get { return _isPlaced && IsLocallyEnabled; } }

        public float EffectiveDemandPowerW
        {
            get
            {
                float basePower = IndustrialDesalinatorLogic.ComputeDemandPowerW(
                    IsLocallyEnabled,
                    _isProducing,
                    ActivePowerW,
                    StandbyPowerW);
                return _isProducing ? (basePower * ModePowerMultiplier) : basePower;
            }
        }

        // IFluidPipeFreshWaterSource
        public Transform SourceTransform { get { return transform; } }
        public FluidSourceRole SourceRole { get { return FluidSourceRole.Producer; } }

        public float AvailableFreshWater
        {
            get
            {
                EnsureTanks();
                return _freshTank.CurrentAmount;
            }
        }

        public float FreshWaterCapacity
        {
            get
            {
                EnsureTanks();
                return _freshTank.Capacity;
            }
        }

        public float FreshWaterFillRatio
        {
            get
            {
                EnsureTanks();
                return _freshTank.FillRatio;
            }
        }

        public void GetFluidPipePorts(List<FluidPipePortDescriptor> outPorts)
        {
            if (outPorts == null)
            {
                return;
            }
            outPorts.Add(new FluidPipePortDescriptor(OutletAnchorLocal, OutletOutwardLocal, OutletFlangeProbeLocal));
        }

        public float TryDrawFreshWaterHost(float maxNeeded)
        {
            if (!_isPlaced || !RaftGameFacade.IsHost || maxNeeded <= 0.01f)
            {
                return 0f;
            }
            EnsureTanks();
            float avail = _freshTank.CurrentAmount;
            if (avail <= 0.01f)
            {
                return 0f;
            }
            float take = Mathf.Min(avail, maxNeeded);
            if (take <= 0.01f || !_freshTank.TryConsume(take))
            {
                return 0f;
            }
            MaybeBroadcastWaterState(false);
            return take;
        }

        public Vector3 GetCableBaseWorldPosition()
        {
            return transform.TransformPoint(new Vector3(0.78f, DeckCableNode.CableCenterHeight, 1.28f));
        }

        private void EnsureTanks()
        {
            if (_freshTank == null)
            {
                _freshTank = new FluidTankLogic(FluidRequirementKind.FreshWater, FreshWaterCapacityVal);
            }
            if (_seawaterBuffer == null)
            {
                _seawaterBuffer = new FluidTankLogic(FluidRequirementKind.AnyWater, SeawaterBufferCapacityVal);
            }
        }

        private void Start()
        {
            Block blk = GetComponent<Block>();
            if (!_isPlaced && blk != null && blk.hasBeenPlaced)
            {
                ActivateDesalinator();
            }
        }

        public void OnBlockPlaced()
        {
            ActivateDesalinator();
        }

        public void OnBlockPlacedInterface()
        {
            ActivateDesalinator();
        }

        private void ActivateDesalinator()
        {
            if (_isPlaced)
            {
                return;
            }
            _isPlaced = true;
            EnsureTanks();

            if (statusLedRenderer != null)
            {
                _statusLedMat = statusLedRenderer.material;
            }
            if (instrumentAnimator == null)
            {
                instrumentAnimator = GetComponent<IndustrialInstrumentAnimator>();
            }

            EnsureInteractTriggerLayer();
            _pipeVisualSyncer = WaterPipeVisualSyncer.AttachIfClient(this);
            VanillaFluidSupplyAdapter.RegisterFluidSource(this);
            PowerGridManager.RegisterNode(this);
            MachineStateRegistry.Register(this);

            _hasOceanAccess = EvaluateOceanAccess();
            RefreshOutletPipeVisual(false);
            _displayFillRatio = _freshTank.FillRatio;
            UpdateVisuals(0f, true);
        }

        private void OnDestroy()
        {
            if (_isPlaced)
            {
                VanillaFluidSupplyAdapter.UnregisterFluidSource(this);
                if (_pipeVisualSyncer != null)
                {
                    _pipeVisualSyncer.DisconnectAndRestore();
                }
                MachineStateRegistry.Unregister(this);
                PowerGridManager.UnregisterNode(this);
            }
        }

        public void SetGridState(bool powered, bool tripped)
        {
            bool changed = (_isPowered != powered) || (_isGridTripped != tripped);
            _isPowered = powered;
            _isGridTripped = tripped;
            if (!_isPowered || _isGridTripped)
            {
                _isProducing = false;
            }
            if (changed)
            {
                UpdateVisuals(Time.time, false);
            }
        }

        private void Update()
        {
            if (!_isPlaced)
            {
                return;
            }

            EnsureTanks();

            _pipeRefreshTimer += Time.deltaTime;
            if (_pipeRefreshTimer >= PipeRefreshIntervalSeconds)
            {
                _pipeRefreshTimer = 0f;
                _hasOceanAccess = EvaluateOceanAccess();
                RefreshOutletPipeVisual(true);
            }

            bool locallyEnabled = IsLocallyEnabled;
            if (RaftGameFacade.IsHost)
            {
                bool activeNow;
                float produced = IndustrialDesalinatorLogic.StepProduction(
                    _freshTank,
                    _seawaterBuffer,
                    locallyEnabled,
                    _isPowered,
                    _isGridTripped,
                    _hasOceanAccess,
                    ProductionRatePerSec * ModeSpeedMultiplier,
                    Time.deltaTime,
                    out activeNow);
                _isProducing = activeNow;
                if (produced > 0.0001f)
                {
                    MaybeBroadcastWaterState(false);
                }
            }
            else
            {
                _isProducing = IndustrialDesalinatorLogic.CanProduce(
                    _freshTank,
                    _seawaterBuffer,
                    locallyEnabled,
                    _isPowered,
                    _isGridTripped,
                    _hasOceanAccess);
            }

            if (_isProducing != _wasProducing)
            {
                _wasProducing = _isProducing;
                PowerGridManager.RecalculatePowerGrid(0f);
                if (RaftGameFacade.IsHost)
                {
                    MaybeBroadcastWaterState(true);
                }
            }

            if (_hasSyncedAudioOnce && locallyEnabled != _wasSwitchOnAudio)
            {
                RuntimeServices.Audio.PlayOneShot3D(
                    locallyEnabled ? "sprinkler_valve_on.wav" : "sprinkler_valve_off.wav",
                    transform.position, 0.72f, 1.5f, 14.0f, 0.03f);
            }
            _wasSwitchOnAudio = locallyEnabled;

            RuntimeServices.Audio.SyncMachineLoop(
                this,
                "desalinator_pump_loop.wav",
                _isProducing,
                !_hasSyncedAudioOnce,
                TypeId,
                4,
                0.68f,
                2.0f,
                18.0f);
            _hasSyncedAudioOnce = true;

            if (pumpRotorTransform != null && _isProducing)
            {
                pumpRotorTransform.Rotate(0f, 0f, 420f * ModeSpeedMultiplier * Time.deltaTime, Space.Self);
            }

            if (instrumentAnimator != null)
            {
                instrumentAnimator.UpdateInstruments(GetTelemetry(), Time.deltaTime);
            }

            UpdateVisuals(Time.time, false);
        }

        private void RefreshOutletPipeVisual(bool allowHostPush)
        {
            _outletPipeStatus = VanillaFluidSupplyAdapter.EvaluateWaterInletConnection(
                transform,
                OutletAnchorLocal,
                OutletOutwardLocal,
                OutletFlangeProbeLocal);

            if (_pipeVisualSyncer != null)
            {
                _pipeVisualSyncer.ApplyStatus(_outletPipeStatus);
            }

            if (allowHostPush
                && RaftGameFacade.IsHost
                && _outletPipeStatus != null
                && _outletPipeStatus.HasVanillaWaterSink
                && _freshTank.CurrentAmount > 0.01f)
            {
                float pushRate = Mathf.Max(ProductionRatePerSec * 2f, 24f);
                float maxPush = Mathf.Min(_freshTank.CurrentAmount, pushRate * PipeRefreshIntervalSeconds);
                if (maxPush > 0.01f)
                {
                    float pushed = _outletPipeStatus.TryPushFreshWaterToVanillaSinks(
                        maxPush,
                        false,
                        _freshTank.CurrentAmount,
                        _freshTank.Capacity);
                    if (pushed > 0.01f && _freshTank.TryConsume(pushed))
                    {
                        MaybeBroadcastWaterState(false);
                    }
                }
            }
        }

        /// <summary>
        /// 检测是否处于海平面甲板层且相邻或下方存在开放海面（木筏边缘或内部水口均可自动抽取无限海水）。
        /// </summary>
        private bool EvaluateOceanAccess()
        {
            Transform pivot = RaftGameFacade.GetShipPivot(transform);
            if (pivot == null)
            {
                return false;
            }

            Vector3 localPos = pivot.InverseTransformPoint(transform.position);
            float maxY = IndustrialDesalinatorLogic.SeawaterMaxDeckY;
            if (maxY <= 0.01f)
            {
                maxY = 0.65f;
            }
            if (Mathf.Abs(localPos.y) > maxY)
            {
                return false;
            }

            Block selfBlock = GetComponent<Block>();
            // 2×2 偶数格占位（中心对齐 n*1.5m）：检查正下方 4 格（水口镂空）及四周紧邻 8 格（海面边缘）
            Vector3[] probeOffsets = new Vector3[]
            {
                new Vector3(-0.75f, 0f, -0.75f),
                new Vector3(0.75f, 0f, -0.75f),
                new Vector3(-0.75f, 0f, 0.75f),
                new Vector3(0.75f, 0f, 0.75f),
                new Vector3(-0.75f, 0f, -2.25f),
                new Vector3(0.75f, 0f, -2.25f),
                new Vector3(-0.75f, 0f, 2.25f),
                new Vector3(0.75f, 0f, 2.25f),
                new Vector3(-2.25f, 0f, -0.75f),
                new Vector3(-2.25f, 0f, 0.75f),
                new Vector3(2.25f, 0f, -0.75f),
                new Vector3(2.25f, 0f, 0.75f)
            };

            for (int i = 0; i < probeOffsets.Length; i++)
            {
                Vector3 probeWorld = pivot.TransformPoint(localPos + probeOffsets[i]);
                if (!HasDeckBlockAtWorldPos(probeWorld, selfBlock))
                {
                    return true;
                }
            }
            return false;
        }

        private static bool HasDeckBlockAtWorldPos(Vector3 worldPos, Block ignoreBlock)
        {
            Collider[] cols = Physics.OverlapBox(
                worldPos,
                new Vector3(0.45f, 0.75f, 0.45f),
                Quaternion.identity,
                LayerMasks.MASK_Block.value,
                QueryTriggerInteraction.Ignore);

            if (cols == null || cols.Length == 0)
            {
                return false;
            }

            for (int i = 0; i < cols.Length; i++)
            {
                Collider col = cols[i];
                if (col == null)
                {
                    continue;
                }
                Block b = col.GetComponentInParent<Block>();
                if (b == null || b == ignoreBlock || b.buildableItem == null)
                {
                    continue;
                }
                int idx = b.buildableItem.UniqueIndex;
                if (Block.IsBlockIndexFoundation(idx) || Block.IsBlockIndexFloor(idx))
                {
                    return true;
                }
            }
            return false;
        }

        private void MaybeBroadcastWaterState(bool force)
        {
            if (!RaftGameFacade.IsHost)
            {
                return;
            }
            EnsureTanks();
            float cur = _freshTank.CurrentAmount;
            if (force
                || _lastBroadcastWater < 0f
                || Mathf.Abs(cur - _lastBroadcastWater) >= BroadcastDeltaThreshold
                || (cur <= 0.01f && _lastBroadcastWater > 0.01f)
                || (_freshTank.IsFull && _lastBroadcastWater < _freshTank.Capacity - 0.01f))
            {
                _lastBroadcastWater = cur;
                IndustrialNetworkSync.BroadcastMachineState(this);
            }
        }

        private void UpdateVisuals(float time, bool immediate)
        {
            EnsureTanks();

            float targetRatio = _freshTank.FillRatio;
            if (immediate)
            {
                _displayFillRatio = targetRatio;
            }
            else
            {
                _displayFillRatio = Mathf.MoveTowards(_displayFillRatio, targetRatio, 1.8f * Time.deltaTime);
            }

            if (waterLevelTransform != null)
            {
                bool visible = _displayFillRatio > 0.01f;
                if (waterLevelTransform.gameObject.activeSelf != visible)
                {
                    waterLevelTransform.gameObject.SetActive(visible);
                }
                if (visible)
                {
                    Vector3 scl = waterLevelTransform.localScale;
                    scl.y = Mathf.Max(0.02f, _displayFillRatio);
                    waterLevelTransform.localScale = scl;
                }
            }

            if (_statusLedMat != null)
            {
                Color ledColor;
                float emissionScale;

                if (_isGridTripped || _eStopEngaged)
                {
                    bool flash = Mathf.Sin(time * 14f) > 0f;
                    ledColor = flash ? new Color(1.0f, 0.16f, 0.06f, 1f) : new Color(0.25f, 0.04f, 0.02f, 1f);
                    emissionScale = flash ? 2.2f : 0.2f;
                }
                else if (!_breakerClosed || !_isPowered)
                {
                    ledColor = new Color(0.65f, 0.14f, 0.14f, 1f);
                    emissionScale = 0.35f;
                }
                else if (!_switchOn || _manualPaused)
                {
                    ledColor = new Color(0.95f, 0.68f, 0.14f, 1f);
                    emissionScale = 0.65f;
                }
                else if (!_hasOceanAccess && _seawaterBuffer.CurrentAmount <= 0.01f)
                {
                    bool slowBlink = Mathf.Sin(time * 4f) > 0f;
                    ledColor = slowBlink ? new Color(0.98f, 0.62f, 0.10f, 1f) : new Color(0.32f, 0.18f, 0.04f, 1f);
                    emissionScale = slowBlink ? 1.5f : 0.25f;
                }
                else if (_isProducing)
                {
                    ledColor = new Color(0.14f, 0.90f, 1.0f, 1f);
                    emissionScale = 2.2f;
                }
                else
                {
                    ledColor = new Color(0.14f, 0.96f, 0.62f, 1f);
                    emissionScale = 1.4f;
                }

                _statusLedMat.color = ledColor;
                if (_statusLedMat.HasProperty("_EmissionColor"))
                {
                    _statusLedMat.EnableKeyword("_EMISSION");
                    _statusLedMat.SetColor("_EmissionColor", ledColor * emissionScale);
                }
            }
        }

        public void WriteState(Dictionary<string, string> data)
        {
            EnsureTanks();
            data["on"] = StateCodec.FormatBool(_switchOn);
            data["brk"] = StateCodec.FormatBool(_breakerClosed);
            data["est"] = StateCodec.FormatBool(_eStopEngaged);
            data["pau"] = StateCodec.FormatBool(_manualPaused);
            data["mod"] = StateCodec.FormatInt(_operatingMode);
            data["water"] = StateCodec.FormatFloat(_freshTank.CurrentAmount);
            data["sea"] = StateCodec.FormatFloat(_seawaterBuffer.CurrentAmount);
        }

        public void ApplyState(Dictionary<string, string> data)
        {
            EnsureTanks();
            bool on = StateCodec.GetBool(data, "on", _switchOn);
            bool brk = StateCodec.GetBool(data, "brk", _breakerClosed);
            bool est = StateCodec.GetBool(data, "est", _eStopEngaged);
            bool pau = StateCodec.GetBool(data, "pau", _manualPaused);
            int mod = Mathf.Clamp(StateCodec.GetInt(data, "mod", _operatingMode), 0, 2);
            float water = StateCodec.GetFloat(data, "water", _freshTank.CurrentAmount);
            float sea = StateCodec.GetFloat(data, "sea", _seawaterBuffer.CurrentAmount);

            bool controlChanged = (_switchOn != on)
                || (_breakerClosed != brk)
                || (_eStopEngaged != est)
                || (_manualPaused != pau)
                || (_operatingMode != mod);
            _switchOn = on;
            _breakerClosed = brk;
            _eStopEngaged = est;
            _manualPaused = pau;
            _operatingMode = mod;
            _freshTank.SetAmount(water);
            _seawaterBuffer.SetAmount(sea);
            _lastBroadcastWater = _freshTank.CurrentAmount;

            if (controlChanged)
            {
                PowerGridManager.RecalculatePowerGrid(0f);
            }
            UpdateVisuals(Time.time, false);
        }

        public bool ExecuteHostCommand(string command, Dictionary<string, string> args, out string feedback)
        {
            EnsureTanks();
            feedback = string.Empty;

            if (command == "toggle")
            {
                if (_switchOn && !_manualPaused)
                {
                    _switchOn = false;
                    _manualPaused = true;
                    _isProducing = false;
                }
                else
                {
                    _switchOn = true;
                    _manualPaused = false;
                }
                PowerGridManager.RecalculatePowerGrid(0f);
                UpdateVisuals(Time.time, false);
                return true;
            }

            if (command == "breaker")
            {
                _breakerClosed = !_breakerClosed;
                if (!_breakerClosed)
                {
                    _isProducing = false;
                }
                PowerGridManager.RecalculatePowerGrid(0f);
                UpdateVisuals(Time.time, false);
                return true;
            }

            if (command == "estop")
            {
                _eStopEngaged = !_eStopEngaged;
                if (_eStopEngaged)
                {
                    _isProducing = false;
                }
                PowerGridManager.RecalculatePowerGrid(0f);
                UpdateVisuals(Time.time, false);
                return true;
            }

            if (command == "mode")
            {
                _operatingMode = (_operatingMode + 1) % 3;
                PowerGridManager.RecalculatePowerGrid(0f);
                UpdateVisuals(Time.time, false);
                return true;
            }

            if (command == "start")
            {
                if (_eStopEngaged || !_breakerClosed)
                {
                    return false;
                }
                _switchOn = true;
                _manualPaused = false;
                PowerGridManager.RecalculatePowerGrid(0f);
                UpdateVisuals(Time.time, false);
                return true;
            }

            if (command == "stop")
            {
                _manualPaused = true;
                _isProducing = false;
                PowerGridManager.RecalculatePowerGrid(0f);
                UpdateVisuals(Time.time, false);
                return true;
            }

            if (command == "add_seawater")
            {
                float amount = args != null ? StateCodec.GetFloat(args, "amount", 0f) : 0f;
                float added = _seawaterBuffer.TryAdd(FluidKind.SaltWater, amount);
                if (added <= 0.01f)
                {
                    return false;
                }
                UpdateVisuals(Time.time, false);
                return true;
            }

            if (command == "take_water")
            {
                float amount = args != null ? StateCodec.GetFloat(args, "amount", 0f) : 0f;
                if (amount <= 0.01f || !_freshTank.TryConsume(amount))
                {
                    return false;
                }
                _lastBroadcastWater = _freshTank.CurrentAmount;
                UpdateVisuals(Time.time, false);
                return true;
            }

            return false;
        }

        // =========================================================================
        // IControllableMachine 实现（模块化控制台仪表遥测与按钮交互）
        // =========================================================================

        public MachineTelemetry GetTelemetry()
        {
            EnsureTanks();
            float load = 0f;
            if (_isProducing)
            {
                load = Mathf.Clamp01(0.58f * ModePowerMultiplier);
            }
            else if (_isPowered && _breakerClosed && !_eStopEngaged && !_isGridTripped)
            {
                load = 0.08f;
            }

            MachineTelemetry t = new MachineTelemetry();
            t.DisplayName = MachineDisplayName;
            t.IsPlaced = _isPlaced;
            t.IsPowered = _isPowered;
            t.IsWorking = _isProducing;
            t.IsTripped = _isGridTripped;
            t.IsBreakerClosed = _breakerClosed;
            t.IsEStopEngaged = _eStopEngaged;
            t.IsManualPaused = _manualPaused || !_switchOn;
            t.OperatingMode = _operatingMode;
            t.OperatingModeName = OperatingModeName;
            t.RatedPowerW = ActivePowerW;
            t.CurrentPowerW = EffectiveDemandPowerW;
            t.LoadRatio = load;
            t.GaugeLabel = string.Empty;
            t.GaugeReadingText = string.Format("{0}%", Mathf.RoundToInt(load * 100f));
            return t;
        }

        public string ToggleBreaker()
        {
            string fb;
            IndustrialNetworkSync.RequestMachineCommand(this, "breaker", null, out fb);
            return fb;
        }

        public string ToggleEmergencyStop()
        {
            string fb;
            IndustrialNetworkSync.RequestMachineCommand(this, "estop", null, out fb);
            return fb;
        }

        public string CycleOperatingMode()
        {
            string fb;
            IndustrialNetworkSync.RequestMachineCommand(this, "mode", null, out fb);
            return fb;
        }

        public string TriggerStartButton()
        {
            string fb;
            IndustrialNetworkSync.RequestMachineCommand(this, "start", null, out fb);
            return fb;
        }

        public string TriggerStopButton()
        {
            string fb;
            IndustrialNetworkSync.RequestMachineCommand(this, "stop", null, out fb);
            return fb;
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

            if (localPlayer.PlayerItemManager != null && localPlayer.PlayerItemManager.useItemController != null)
            {
                Item_Base inHand = localPlayer.PlayerItemManager.useItemController.GetCurrentItemInHand();
                if (inHand != null && inHand.UniqueName == PluginInfo.ItemNameCableConnector)
                {
                    return;
                }
            }

            EnsureTanks();

            // 1. 若未贴海面，允许手持海水容器倒入海水缓冲
            FluidContainerSpec pourSpec;
            Slot pourSlot;
            string pourName;
            bool canPourSea = false;
            bool rejectedSea;
            bool holdingSaltWater = !_hasOceanAccess
                && VanillaFluidSupplyAdapter.InspectHeldWaterContainer(
                    localPlayer,
                    _seawaterBuffer,
                    out pourSpec,
                    out pourSlot,
                    out pourName,
                    out canPourSea,
                    out rejectedSea)
                && pourSpec != null
                && pourSpec.Kind == FluidKind.SaltWater;

            // 2. 若手持空杯/空瓶/空水壶或未满淡水容器，允许取水
            FluidContainerSpec fillSpec;
            Slot fillSlot;
            bool isEmptyContainer;
            int missingUses;
            bool canTakeFresh;
            bool holdingFillable = VanillaFluidSupplyAdapter.InspectHeldFillableWaterContainer(
                localPlayer,
                _freshTank,
                out fillSpec,
                out fillSlot,
                out isEmptyContainer,
                out missingUses,
                out canTakeFresh);

            if (holdingSaltWater && canPourSea)
            {
                RaftGameFacade.ShowInteractPrompt(LocalizationStore.T("hud.fluid.prompt_pour"), localPlayer);
            }
            else if (holdingFillable && canTakeFresh)
            {
                RaftGameFacade.ShowInteractPrompt(LocalizationStore.T("hud.fluid.prompt_take"), localPlayer);
            }
            else
            {
                string prompt = (_switchOn && !_manualPaused)
                    ? LocalizationStore.T("hud.desalinator.prompt_off")
                    : LocalizationStore.T("hud.desalinator.prompt_on");
                RaftGameFacade.ShowInteractPrompt(prompt, localPlayer);
            }

            if (RaftGameFacade.IsButtonDown("Interact"))
            {
                bool shiftHeld = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);

                if (holdingSaltWater && canPourSea)
                {
                    FluidKind pouredKind;
                    string usedName;
                    float units = VanillaFluidSupplyAdapter.ConsumeHeldWaterContainer(
                        localPlayer,
                        _seawaterBuffer,
                        shiftHeld,
                        out pouredKind,
                        out usedName);
                    if (units > 0.01f)
                    {
                        Dictionary<string, string> args = new Dictionary<string, string>();
                        args["amount"] = StateCodec.FormatFloat(units);
                        string fb;
                        IndustrialNetworkSync.RequestMachineCommand(this, "add_seawater", args, out fb);
                        RuntimeServices.Audio.PlayOneShot3D("sprinkler_pour_water.wav", transform.position, 0.72f, 1.5f, 12.0f, 0.03f);
                    }
                    return;
                }

                if (holdingFillable && canTakeFresh)
                {
                    float taken = VanillaFluidSupplyAdapter.FillHeldWaterContainer(localPlayer, _freshTank, shiftHeld);
                    if (taken > 0.01f)
                    {
                        Dictionary<string, string> args = new Dictionary<string, string>();
                        args["amount"] = StateCodec.FormatFloat(taken);
                        string fb;
                        IndustrialNetworkSync.RequestMachineCommand(this, "take_water", args, out fb);
                        RuntimeServices.Audio.PlayOneShot3D("sprinkler_pour_water.wav", transform.position, 0.72f, 1.5f, 12.0f, 0.03f);
                    }
                    return;
                }

                string toggleFb;
                IndustrialNetworkSync.RequestMachineCommand(this, "toggle", null, out toggleFb);
            }
        }

        public bool HandleWrenchLeftClick(out string toastMessage)
        {
            string fb;
            IndustrialNetworkSync.RequestMachineCommand(this, "toggle", null, out fb);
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
            RaftGameFacade.HideHud(ComponentManager<Network_Player>.Value);
        }
    }
}
