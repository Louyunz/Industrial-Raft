using System.Collections.Generic;
using IndustrialRaft.Compat;
using IndustrialRaft.Core;
using IndustrialRaft.Systems;
using IndustrialRaft.Systems.Config;
using IndustrialRaft.Systems.Fluids;
using IndustrialRaft.Utils;
using Steamworks;
using UnityEngine;

namespace IndustrialRaft.Machines
{
    /// <summary>
    /// 工业小型洒水器（29032，1×1 地基）：
    /// 1. 严格 5×5 正方形区域浇水（在 RaftLockedPivot 本地坐标系下判定 ±3.85m 正方形、垂直容差 ±1.21m，覆盖全部 25 格含四角，不越界第 6 格）；
    /// 2. 水电双供：接入工业电网（喷洒 30W / 待机 5W / 关闭 0W）与原版淡水管网（后置 -Z 入水法兰 Y=0.14m，仅接受淡水，支持手动淡水杯/瓶/水壶灌水）；
    /// 3. 房主权威浇水并经原版 Message_WaterCrop + IStatefulMachine 同步水柱特效、顶部喷头旋转动画与液位状态至客机。
    /// </summary>
    public sealed class SmallSprinklerNode : MonoBehaviour,
        IRaycastable, IStatefulMachine, IWrenchInteractable, IMachineDisplayName
    {
        public const string TypeId = "SPRNK";

        private const float InletRefreshIntervalSeconds = 0.5f;
        private const float SprayBurstDurationSeconds = 4.6f;
        private const float SightTubeBottomY = 0.34f;
        private const float SightTubeFullHeight = 0.52f;

        private static readonly Vector3 InletAnchorLocal = new Vector3(
            WaterInletGeometry.SmallSprinklerInletAnchorX,
            0f,
            WaterInletGeometry.SmallSprinklerInletAnchorZ);

        private static readonly Vector3 InletOutwardLocal = Vector3.back;

        private static readonly Vector3 InletFlangeProbeLocal = new Vector3(
            WaterInletGeometry.SmallSprinklerInletAnchorX,
            WaterInletGeometry.SmallSprinklerInletFlangeY,
            WaterInletGeometry.SmallSprinklerInletFlangeZ);

        public static float ActivePowerW
        {
            get
            {
                SmallSprinklerConfig cfg = GameConfigStore.GetSmallSprinklerConfig();
                return cfg != null && cfg.ActivePowerW > 0f ? cfg.ActivePowerW : SmallSprinklerLogic.DefaultActivePowerW;
            }
        }

        public static float StandbyPowerW
        {
            get
            {
                SmallSprinklerConfig cfg = GameConfigStore.GetSmallSprinklerConfig();
                return cfg != null && cfg.StandbyPowerW >= 0f ? cfg.StandbyPowerW : SmallSprinklerLogic.DefaultStandbyPowerW;
            }
        }

        public static float FreshWaterCapacity
        {
            get
            {
                SmallSprinklerConfig cfg = GameConfigStore.GetSmallSprinklerConfig();
                return cfg != null && cfg.FreshWaterCapacity > 0f ? cfg.FreshWaterCapacity : SmallSprinklerLogic.DefaultWaterCapacity;
            }
        }

        public static float FreshWaterPerPlot
        {
            get
            {
                SmallSprinklerConfig cfg = GameConfigStore.GetSmallSprinklerConfig();
                return cfg != null && cfg.FreshWaterPerPlot > 0f ? cfg.FreshWaterPerPlot : SmallSprinklerLogic.DefaultWaterPerPlot;
            }
        }

        public static float ScanIntervalSeconds
        {
            get
            {
                SmallSprinklerConfig cfg = GameConfigStore.GetSmallSprinklerConfig();
                return cfg != null && cfg.ScanIntervalSeconds > 0.2f ? cfg.ScanIntervalSeconds : SmallSprinklerLogic.DefaultScanIntervalSeconds;
            }
        }

        public static float CoverageHalfExtentMeters
        {
            get
            {
                SmallSprinklerConfig cfg = GameConfigStore.GetSmallSprinklerConfig();
                return cfg != null && cfg.CoverageHalfExtentMeters > 0.5f ? cfg.CoverageHalfExtentMeters : SmallSprinklerLogic.DefaultCoverageHalfExtentMeters;
            }
        }

        public static float VerticalToleranceMeters
        {
            get
            {
                SmallSprinklerConfig cfg = GameConfigStore.GetSmallSprinklerConfig();
                return cfg != null && cfg.VerticalToleranceMeters > 0.1f ? cfg.VerticalToleranceMeters : SmallSprinklerLogic.DefaultVerticalToleranceMeters;
            }
        }

        public Transform rotorTransform;
        public Transform waterLevelTransform;
        public Renderer statusLedRenderer;
        public ParticleSystem waterParticles;
        public ParticleSystem[] sprayParticleSystems;
        public GameObject interactTriggerObject;

        private bool _isPlaced;
        private bool _switchOn = true;
        private bool _isPowered;
        private bool _isGridTripped;
        private bool _hasAppliedState;

        private FluidTankLogic _waterTank;
        private WaterInletConnectionStatus _waterInletStatus;
        private Block _connectedWaterPipeBlock;

        private float _inletTimer;
        private float _scanTimer;
        private float _sprayVisualTimer;
        private float _rotorAngularSpeed;
        private int _sprayPulseSeq;
        private bool _wasSpraying;

        private Material _statusLedMat;
        private bool _isHovered;
        private string _feedbackMessage;
        private float _feedbackTimer;

        public string MachineTypeId { get { return TypeId; } }

        public string MachineDisplayName { get { return LocalizationStore.T("item.small_sprinkler.name"); } }

        public bool IsPlaced { get { return _isPlaced; } }

        public Transform MachineTransform { get { return transform; } }

        public bool IsWrenchTargetActive { get { return _isPlaced; } }

        public bool IsSwitchOn { get { return _switchOn; } }

        public bool IsPowered { get { return _isPowered; } }

        public bool IsGridTripped { get { return _isGridTripped; } }

        public bool IsDemandingPower { get { return _isPlaced && _switchOn; } }

        public float EffectiveDemandPowerW
        {
            get
            {
                return SmallSprinklerLogic.ComputeDemandPowerW(
                    _switchOn,
                    _sprayVisualTimer > 0f,
                    ActivePowerW,
                    StandbyPowerW);
            }
        }

        public Vector3 GetCableBaseWorldPosition()
        {
            return transform.position + transform.up * DeckCableNode.CableCenterHeight;
        }

        private void EnsureWaterTank()
        {
            if (_waterTank == null)
            {
                _waterTank = new FluidTankLogic(FluidRequirementKind.FreshWater, FreshWaterCapacity);
            }
        }

        private void Start()
        {
            Block blk = GetComponent<Block>();
            if (!_isPlaced && blk != null && blk.hasBeenPlaced)
            {
                ActivateSprinkler();
            }
        }

        public void OnBlockPlaced()
        {
            ActivateSprinkler();
        }

        public void OnBlockPlacedInterface()
        {
            ActivateSprinkler();
        }

        private void ActivateSprinkler()
        {
            if (_isPlaced)
            {
                return;
            }
            _isPlaced = true;
            EnsureWaterTank();

            if (statusLedRenderer != null)
            {
                _statusLedMat = statusLedRenderer.material;
            }

            SetSprayParticlesActive(false, true);

            EnsureInteractTriggerLayer();
            VanillaFluidSupplyAdapter.RegisterMachineInlet(transform, InletAnchorLocal, InletOutwardLocal, InletFlangeProbeLocal);
            PowerGridManager.RegisterSmallSprinkler(this);
            MachineStateRegistry.Register(this);

            // Slight jitter so multiple sprinklers don't scan on the exact same frame
            _scanTimer = Random.Range(0f, 1.5f);
            RefreshWaterInlet(false);
            UpdateVisuals(0f);
        }

        private void OnDestroy()
        {
            if (_isPlaced)
            {
                VanillaFluidSupplyAdapter.UnregisterMachineInlet(transform);
                VanillaFluidSupplyAdapter.RestorePipeVisualOnDisconnect(_connectedWaterPipeBlock, transform);
                _connectedWaterPipeBlock = null;
                MachineStateRegistry.Unregister(this);
                PowerGridManager.UnregisterSmallSprinkler(this);
            }
        }

        public void SetGridState(bool powered, bool tripped)
        {
            bool changed = (_isPowered != powered) || (_isGridTripped != tripped);
            _isPowered = powered;
            _isGridTripped = tripped;
            if ((!_isPowered || _isGridTripped) && _sprayVisualTimer > 0f)
            {
                _sprayVisualTimer = 0f;
            }
            if (changed)
            {
                UpdateVisuals(Time.time);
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

            EnsureWaterTank();

            // 1. Every 0.5s refresh water inlet connection & host auto-draw
            _inletTimer += Time.deltaTime;
            if (_inletTimer >= InletRefreshIntervalSeconds)
            {
                _inletTimer = 0f;
                RefreshWaterInlet(true);
            }

            // 2. Host-authoritative 5x5 square watering scan
            if (RaftGameFacade.IsHost)
            {
                bool canOperate = _switchOn && _isPowered && !_isGridTripped && _waterTank.HasEnough(FreshWaterPerPlot);
                if (canOperate)
                {
                    _scanTimer += Time.deltaTime;
                    if (_scanTimer >= ScanIntervalSeconds)
                    {
                        _scanTimer = 0f;
                        WaterNearbyPlotsHost();
                    }
                }
                else
                {
                    _scanTimer = 0f;
                }
            }

            // 3. Spray burst visual timer & power state transition
            if (_sprayVisualTimer > 0f)
            {
                _sprayVisualTimer -= Time.deltaTime;
                if (_sprayVisualTimer < 0f)
                {
                    _sprayVisualTimer = 0f;
                }
            }

            bool isSprayingNow = _sprayVisualTimer > 0f && _switchOn && _isPowered && !_isGridTripped;
            if (isSprayingNow != _wasSpraying)
            {
                _wasSpraying = isSprayingNow;
                SetSprayParticlesActive(isSprayingNow, false);
                PowerGridManager.RecalculatePowerGrid(0f);
            }

            // 4. Rotor spin animation
            float targetSpeed = isSprayingNow ? 240f : 0f;
            _rotorAngularSpeed = Mathf.MoveTowards(_rotorAngularSpeed, targetSpeed, 360f * Time.deltaTime);
            if (rotorTransform != null && _rotorAngularSpeed > 0.1f)
            {
                rotorTransform.Rotate(0f, _rotorAngularSpeed * Time.deltaTime, 0f, Space.Self);
            }

            UpdateVisuals(Time.time);
        }

        private void LateUpdate()
        {
            if (_isPlaced)
            {
                VanillaFluidSupplyAdapter.EnsureConnectedPipeVisual(_waterInletStatus);
            }
        }

        private void RefreshWaterInlet(bool allowHostDraw)
        {
            EnsureWaterTank();
            _waterInletStatus = VanillaFluidSupplyAdapter.EvaluateWaterInletConnection(
                transform,
                InletAnchorLocal,
                InletOutwardLocal,
                InletFlangeProbeLocal);

            VanillaFluidSupplyAdapter.ApplyPipeConnectionVisual(
                ref _connectedWaterPipeBlock,
                transform,
                _waterInletStatus);

            if (allowHostDraw
                && RaftGameFacade.IsHost
                && _waterInletStatus != null
                && _waterInletStatus.HasWaterSource
                && !_waterTank.IsFull)
            {
                float drawn = _waterInletStatus.TryDrawFreshWater(_waterTank.RemainingSpace);
                if (drawn > 0.01f)
                {
                    float added = _waterTank.TryAdd(FluidKind.FreshWater, drawn);
                    if (added > 0.01f)
                    {
                        IndustrialNetworkSync.BroadcastMachineState(this);
                    }
                }
            }
        }

        private void WaterNearbyPlotsHost()
        {
            if (!RaftGameFacade.IsHost)
            {
                return;
            }

            Network_Player hostPlayer = ComponentManager<Network_Player>.Value;
            PlantManager plantManager = hostPlayer != null ? hostPlayer.PlantManager : null;
            if (plantManager == null)
            {
                return;
            }

            Raft_Network network = ComponentManager<Raft_Network>.Value;
            Transform pivot = RaftGameFacade.RaftLockedPivot;
            if (pivot == null)
            {
                pivot = transform;
            }

            float halfExtent = CoverageHalfExtentMeters;
            float vertTol = VerticalToleranceMeters;
            float waterPerPlot = FreshWaterPerPlot;

            Vector3 myLocal = pivot.InverseTransformPoint(transform.position);
            float coarseRadius = Mathf.Sqrt(halfExtent * halfExtent * 2f + vertTol * vertTol) + 1.2f;

            Collider[] hits = Physics.OverlapSphere(transform.position, coarseRadius, ~0, QueryTriggerInteraction.Collide);
            if (hits == null || hits.Length == 0)
            {
                return;
            }

            HashSet<Cropplot> visited = new HashSet<Cropplot>();
            int wateredCount = 0;

            for (int i = 0; i < hits.Length; i++)
            {
                if (!_switchOn || !_isPowered || _isGridTripped || !_waterTank.HasEnough(waterPerPlot))
                {
                    break;
                }

                Collider col = hits[i];
                if (col == null)
                {
                    continue;
                }

                Cropplot plot = col.GetComponentInParent<Cropplot>();
                if (plot == null)
                {
                    plot = col.GetComponentInChildren<Cropplot>();
                }
                if (plot == null || !visited.Add(plot))
                {
                    continue;
                }

                Vector3 plotLocal = pivot.InverseTransformPoint(plot.transform.position);
                if (!SmallSprinklerLogic.IsPlotInCoverageSquare(
                    myLocal.x, myLocal.y, myLocal.z,
                    plotLocal.x, plotLocal.y, plotLocal.z,
                    halfExtent, vertTol))
                {
                    continue;
                }

                if (!plot.SlotsNeedWater())
                {
                    continue;
                }

                if (!_waterTank.TryConsume(waterPerPlot))
                {
                    break;
                }

                plantManager.WaterCropplot(plot, false);
                if (network != null)
                {
                    Message_WaterCrop msg = new Message_WaterCrop(Messages.PlantManager_WaterPlant, plantManager, plot, false);
                    network.RPC(msg, Target.Other, EP2PSend.k_EP2PSendReliable, NetworkChannel.Channel_Game);
                }

                wateredCount++;
            }

            if (wateredCount > 0)
            {
                _sprayPulseSeq++;
                TriggerSprayBurst();
                PowerGridManager.RecalculatePowerGrid(0f);
                IndustrialNetworkSync.BroadcastMachineState(this);
            }
        }

        private void TriggerSprayBurst()
        {
            _sprayVisualTimer = SprayBurstDurationSeconds;
            if (_switchOn && _isPowered && !_isGridTripped)
            {
                SetSprayParticlesActive(true, false);
            }
        }

        private void SetSprayParticlesActive(bool active, bool clearImmediately)
        {
            ParticleSystemStopBehavior stopBehavior = clearImmediately
                ? ParticleSystemStopBehavior.StopEmittingAndClear
                : ParticleSystemStopBehavior.StopEmitting;

            if (sprayParticleSystems != null && sprayParticleSystems.Length > 0)
            {
                for (int i = 0; i < sprayParticleSystems.Length; i++)
                {
                    ParticleSystem ps = sprayParticleSystems[i];
                    if (ps == null)
                    {
                        continue;
                    }
                    if (active)
                    {
                        ps.Play();
                    }
                    else
                    {
                        ps.Stop(true, stopBehavior);
                    }
                }
                return;
            }

            if (waterParticles != null)
            {
                if (active)
                {
                    waterParticles.Play();
                }
                else
                {
                    waterParticles.Stop(true, stopBehavior);
                }
            }
        }

        private void UpdateVisuals(float time)
        {
            EnsureWaterTank();

            // Update water-level sight column (pivoted at bottom of sight tube Y=0.34m)
            if (waterLevelTransform != null)
            {
                float ratio = _waterTank.FillRatio;
                bool visible = ratio > 0.01f;
                if (waterLevelTransform.gameObject.activeSelf != visible)
                {
                    waterLevelTransform.gameObject.SetActive(visible);
                }
                if (visible)
                {
                    Vector3 scl = waterLevelTransform.localScale;
                    scl.y = Mathf.Max(0.02f, ratio);
                    waterLevelTransform.localScale = scl;
                }
            }

            // Update status LED
            if (_statusLedMat != null)
            {
                Color ledColor;
                float emissionScale;

                if (_isGridTripped)
                {
                    bool flash = Mathf.Sin(time * 14f) > 0f;
                    ledColor = flash ? new Color(1.0f, 0.16f, 0.06f, 1f) : new Color(0.25f, 0.04f, 0.02f, 1f);
                    emissionScale = flash ? 2.2f : 0.2f;
                }
                else if (!_switchOn)
                {
                    ledColor = new Color(0.95f, 0.68f, 0.14f, 1f);
                    emissionScale = 0.65f;
                }
                else if (!_isPowered)
                {
                    ledColor = new Color(0.65f, 0.14f, 0.14f, 1f);
                    emissionScale = 0.35f;
                }
                else if (!_waterTank.HasEnough(FreshWaterPerPlot))
                {
                    bool slowBlink = Mathf.Sin(time * 4f) > 0f;
                    ledColor = slowBlink ? new Color(0.98f, 0.62f, 0.10f, 1f) : new Color(0.32f, 0.18f, 0.04f, 1f);
                    emissionScale = slowBlink ? 1.5f : 0.25f;
                }
                else if (_sprayVisualTimer > 0f)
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
            EnsureWaterTank();
            data["on"] = StateCodec.FormatBool(_switchOn);
            data["water"] = StateCodec.FormatFloat(_waterTank.CurrentAmount);
            data["pulse"] = StateCodec.FormatInt(_sprayPulseSeq);
        }

        public void ApplyState(Dictionary<string, string> data)
        {
            EnsureWaterTank();
            bool on = StateCodec.GetBool(data, "on", _switchOn);
            float water = StateCodec.GetFloat(data, "water", _waterTank.CurrentAmount);
            int pulse = StateCodec.GetInt(data, "pulse", _sprayPulseSeq);

            bool switchChanged = (_switchOn != on);
            _switchOn = on;
            _waterTank.SetAmount(water);

            if (_hasAppliedState && pulse > _sprayPulseSeq)
            {
                TriggerSprayBurst();
            }
            _sprayPulseSeq = pulse;
            _hasAppliedState = true;

            if (switchChanged)
            {
                PowerGridManager.RecalculatePowerGrid(0f);
            }
            UpdateVisuals(Time.time);
        }

        public bool ExecuteHostCommand(string command, Dictionary<string, string> args, out string feedback)
        {
            EnsureWaterTank();
            feedback = string.Empty;

            if (command == "toggle")
            {
                _switchOn = !_switchOn;
                if (!_switchOn)
                {
                    _sprayVisualTimer = 0f;
                }
                PowerGridManager.RecalculatePowerGrid(0f);
                UpdateVisuals(Time.time);
                feedback = _switchOn
                    ? LocalizationStore.T("hud.small_sprinkler.turned_on")
                    : LocalizationStore.T("hud.small_sprinkler.turned_off");
                return true;
            }

            if (command == "add_water")
            {
                float amount = args != null ? StateCodec.GetFloat(args, "amount", 0f) : 0f;
                int kindInt = args != null ? StateCodec.GetInt(args, "kind", (int)FluidKind.FreshWater) : (int)FluidKind.FreshWater;
                FluidKind kind = (FluidKind)kindInt;

                if (!_waterTank.Accepts(kind))
                {
                    feedback = LocalizationStore.T("hud.small_sprinkler.fresh_water_only");
                    return false;
                }

                float added = _waterTank.TryAdd(kind, amount);
                if (added <= 0.01f)
                {
                    feedback = LocalizationStore.T("hud.small_sprinkler.tank_full");
                    return false;
                }

                UpdateVisuals(Time.time);
                feedback = LocalizationStore.T(
                    "hud.small_sprinkler.water_added",
                    added,
                    _waterTank.CurrentAmount,
                    _waterTank.Capacity);
                return true;
            }

            return false;
        }

        public string GetStatusSummary()
        {
            EnsureWaterTank();
            string powerPart;
            if (_isGridTripped)
            {
                powerPart = LocalizationStore.T("hud.small_sprinkler.state_tripped");
            }
            else if (!_switchOn)
            {
                powerPart = LocalizationStore.T("hud.small_sprinkler.state_off");
            }
            else if (!_isPowered)
            {
                powerPart = LocalizationStore.T("hud.small_sprinkler.state_no_power", ActivePowerW);
            }
            else if (_sprayVisualTimer > 0f)
            {
                powerPart = LocalizationStore.T("hud.small_sprinkler.state_watering", ActivePowerW);
            }
            else
            {
                powerPart = LocalizationStore.T("hud.small_sprinkler.state_standby", StandbyPowerW);
            }

            string waterPart = BuildWaterStatusPart();
            return LocalizationStore.T("hud.small_sprinkler.status_line", powerPart, waterPart);
        }

        private string BuildWaterStatusPart()
        {
            bool pipeConnected = _waterInletStatus != null && _waterInletStatus.IsPipeConnected;
            bool hasSource = _waterInletStatus != null && _waterInletStatus.HasWaterSource;
            bool hasEnough = _waterTank.HasEnough(FreshWaterPerPlot);

            string pipeTag;
            if (!pipeConnected)
            {
                pipeTag = LocalizationStore.T("hud.small_sprinkler.pipe_unconnected");
            }
            else if (!hasSource)
            {
                pipeTag = LocalizationStore.T("hud.small_sprinkler.pipe_no_source");
            }
            else
            {
                pipeTag = LocalizationStore.T("hud.small_sprinkler.pipe_connected");
            }

            if (!hasEnough)
            {
                return LocalizationStore.T(
                    "hud.small_sprinkler.water_empty",
                    _waterTank.CurrentAmount,
                    _waterTank.Capacity,
                    pipeTag);
            }

            return LocalizationStore.T(
                "hud.small_sprinkler.water_level",
                _waterTank.CurrentAmount,
                _waterTank.Capacity,
                pipeTag);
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

            EnsureWaterTank();

            FluidContainerSpec heldSpec;
            Slot heldSlot;
            string containerName;
            bool canPour;
            bool rejectedSalt;
            bool holdingWaterContainer = VanillaFluidSupplyAdapter.InspectHeldWaterContainer(
                localPlayer,
                _waterTank,
                out heldSpec,
                out heldSlot,
                out containerName,
                out canPour,
                out rejectedSalt);

            if (!string.IsNullOrEmpty(_feedbackMessage))
            {
                RaftGameFacade.ShowPlainPrompt(_feedbackMessage, localPlayer);
            }
            else if (holdingWaterContainer && rejectedSalt)
            {
                string prompt = LocalizationStore.T("hud.small_sprinkler.prompt_reject_salt", GetStatusSummary());
                RaftGameFacade.ShowPlainPrompt(prompt, localPlayer);
            }
            else if (holdingWaterContainer && canPour)
            {
                string prompt = LocalizationStore.T("hud.small_sprinkler.prompt_pour", GetStatusSummary(), containerName);
                RaftGameFacade.ShowInteractPrompt(prompt, localPlayer);
            }
            else if (holdingWaterContainer && _waterTank.IsFull)
            {
                string prompt = LocalizationStore.T("hud.small_sprinkler.prompt_full", GetStatusSummary());
                RaftGameFacade.ShowPlainPrompt(prompt, localPlayer);
            }
            else
            {
                string prompt = _switchOn
                    ? LocalizationStore.T("hud.small_sprinkler.prompt_off", GetStatusSummary())
                    : LocalizationStore.T("hud.small_sprinkler.prompt_on", GetStatusSummary());
                RaftGameFacade.ShowInteractPrompt(prompt, localPlayer);
            }

            if (MyInput.GetButtonDown("Interact"))
            {
                if (holdingWaterContainer && rejectedSalt)
                {
                    _feedbackMessage = LocalizationStore.T("hud.small_sprinkler.fresh_water_only");
                    _feedbackTimer = 2.0f;
                    return;
                }

                if (holdingWaterContainer && canPour)
                {
                    bool pourAll = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
                    FluidKind pouredKind;
                    string usedName;
                    float units = VanillaFluidSupplyAdapter.ConsumeHeldWaterContainer(
                        localPlayer,
                        _waterTank,
                        pourAll,
                        out pouredKind,
                        out usedName);
                    if (units > 0.01f)
                    {
                        Dictionary<string, string> args = new Dictionary<string, string>();
                        args["amount"] = StateCodec.FormatFloat(units);
                        args["kind"] = StateCodec.FormatInt((int)pouredKind);
                        string fb;
                        IndustrialNetworkSync.RequestMachineCommand(this, "add_water", args, out fb);
                        _feedbackMessage = !string.IsNullOrEmpty(fb)
                            ? fb
                            : LocalizationStore.T("hud.small_sprinkler.water_requested", units);
                        _feedbackTimer = 1.8f;
                    }
                    return;
                }

                if (holdingWaterContainer && _waterTank.IsFull)
                {
                    _feedbackMessage = LocalizationStore.T("hud.small_sprinkler.tank_full");
                    _feedbackTimer = 1.6f;
                    return;
                }

                string toggleFb;
                IndustrialNetworkSync.RequestMachineCommand(this, "toggle", null, out toggleFb);
                _feedbackMessage = !string.IsNullOrEmpty(toggleFb)
                    ? toggleFb
                    : (_switchOn ? LocalizationStore.T("hud.small_sprinkler.turned_off") : LocalizationStore.T("hud.small_sprinkler.turned_on"));
                _feedbackTimer = 1.6f;
            }
        }

        public bool HandleWrenchLeftClick(out string toastMessage)
        {
            string fb;
            IndustrialNetworkSync.RequestMachineCommand(this, "toggle", null, out fb);
            toastMessage = !string.IsNullOrEmpty(fb) ? fb : GetStatusSummary();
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
