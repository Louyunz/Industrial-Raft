using IndustrialRaft.Compat;
using IndustrialRaft.Client.Presenters;
using IndustrialRaft.Core;
using IndustrialRaft.Systems;
using IndustrialRaft.Systems.Config;
using IndustrialRaft.Systems.Fluids;
using IndustrialRaft.Systems.Logistics;
using UnityEngine;

namespace IndustrialRaft.Machines
{
    /// <summary>
    /// 通用工业矿物加工机核心节点（Facade）：
    /// 协调电网注册、物料缓冲、工艺流水线策略（IProcessorPipeline）、
    /// 自动化物流端口（ProcessorLogisticsAdapter）与视觉控制器（ProcessorVisualBase）。
    /// </summary>
    public partial class IndustrialProcessorNode : MonoBehaviour, IRaycastable, IStatefulMachine, IControllableMachine, IMachineDisplayName, IPowerConsumerNode
    {
        public PowerEndpointKind PowerKind { get { return PowerEndpointKind.Processor; } }
        public bool IsPowerNodePlaced { get { return IsPlaced; } }
        public Transform PowerNodeTransform { get { return transform; } }
        public bool CanResetPowerBreaker { get { return false; } }
        public bool HasDualPowerLeads { get { return true; } }
        public float CurrentPowerGridDemandW { get { return IsDemandingPower ? EffectiveDemandPowerW : 0f; } }
        public void SetGridPowerState(bool powered, bool tripped) { SetGridState(powered, tripped); }
        public Vector3 GetPowerWorldCenter() { return transform.position + Vector3.up * 0.28f; }
        public Vector3 GetPowerCableBaseWorldPosition() { return GetCableBaseWorldPosition(); }
        public void GetPowerTerminalPositions(Vector3 towardWorldPoint, out Vector3 posRed, out Vector3 posBlue, out Vector3 posJunction, out Vector3 exitDir)
        {
            Transform t = transform;
            if (machineKind == ProcessorMachineKind.ElectricArcFurnace
                || machineKind == ProcessorMachineKind.OreCrusher)
            {
                posRed = t.TransformPoint(new Vector3(-0.15f, 0.30f, 1.355f));
                posBlue = t.TransformPoint(new Vector3(0.15f, 0.30f, 1.355f));
                posJunction = t.TransformPoint(new Vector3(0f, 0.26f, 1.54f));
            }
            else if (machineKind == ProcessorMachineKind.OreWasher
                || machineKind == ProcessorMachineKind.ChemicalElectrolyzer)
            {
                posRed = t.TransformPoint(new Vector3(-0.15f, 0.24f, 2.21f));
                posBlue = t.TransformPoint(new Vector3(0.15f, 0.24f, 2.21f));
                posJunction = t.TransformPoint(new Vector3(0f, 0.20f, 2.38f));
            }
            else
            {
                posRed = t.TransformPoint(new Vector3(-0.06f, 0.16f, 0.42f));
                posBlue = t.TransformPoint(new Vector3(0.06f, 0.16f, 0.42f));
                posJunction = t.TransformPoint(new Vector3(0f, 0.14f, 0.50f));
            }
            exitDir = (t.forward - t.up * 0.18f).normalized;
        }

        public ProcessorMachineKind machineKind = ProcessorMachineKind.OreCrusher;
        public string machineTypeId = "CRSH";
        public string displayName = "工业粉碎机";

        private ProcessorMachineConfig MachineConfig
        {
            get { return GameConfigStore.GetProcessorMachineConfig(machineKind.ToString()); }
        }

        public float ratedPowerW
        {
            get
            {
                ProcessorMachineConfig cfg = MachineConfig;
                return cfg != null ? cfg.RatedPowerW : 0f;
            }
        }

        public int MaxInputQueue
        {
            get
            {
                ProcessorMachineConfig cfg = MachineConfig;
                return cfg != null ? cfg.MaxInputQueue : 0;
            }
        }

        public int MaxOutputBuffer
        {
            get
            {
                ProcessorMachineConfig cfg = MachineConfig;
                return cfg != null ? cfg.MaxOutputBuffer : 0;
            }
        }

        public int MaxByproductBuffer
        {
            get
            {
                ProcessorMachineConfig cfg = MachineConfig;
                return cfg != null ? cfg.MaxByproductBuffer : 0;
            }
        }

        public GameObject interactTriggerObject;
        public GameObject secondaryInteractTriggerObject;
        public IndustrialInstrumentAnimator instrumentAnimator;
        public ProcessorVisualBase visualController;

        // 3x3 湿法加工机（洗矿机 / 电解槽）统一后方中央入水口几何：
        // 锚定后方中央地基 (0, 0, -1.50) 沿机尾 -Z 方向共轴直连外侧原版蓝色水管 (0, 0.14, -3.00)
        public static readonly Vector3 WaterInletAnchorTileLocalPos = new Vector3(0f, 0f, -1.50f);
        public static readonly Vector3 WaterInletOutwardDirLocal = Vector3.back;
        public static readonly Vector3 WaterInletLocalPos = new Vector3(0f, 0.14f, -2.25f);

        private IProcessorPipeline _pipeline;
        private ProcessorLogisticsAdapter _logistics;
        private FluidTankLogic _fluidTank;
        private float _pipeDrawTimer;
        private bool _isWaterPipeConnected;
        private bool _hasWaterPipeSource;
        private WaterInletConnectionStatus _waterInletStatus;
        private WaterPipeVisualSyncer _pipeVisualSyncer;

        private bool _isPlaced;
        private bool _isGridPowered;
        private bool _isGridTripped;
        private bool _isHovered;
        private bool _exploded;

        // 模块化控制面板本地开关状态（持久化 + 房主权威联机同步）
        private bool _breakerClosed = true;
        private bool _eStopEngaged;
        private bool _manualPaused;
        private int _operatingMode = 1; // 0=节能(0.6x速/0.55x功), 1=标准(1.0x), 2=超频(1.5x速/1.65x功)

        // 核心物料缓冲状态
        private int _inputItemIndex;
        private int _inputCount;
        private int _moltenItemIndex;
        private int _moltenCount;
        private int _outputItemIndex;
        private int _outputCount;
        private int _byproductItemIndex;
        private int _byproductCount;
        private float _progressSeconds;


        private IProcessorPipeline Pipeline
        {
            get
            {
                if (_pipeline == null)
                {
                    if (machineKind == ProcessorMachineKind.OreCrusher)
                    {
                        _pipeline = new CrusherProcessorPipeline(this);
                    }
                    else
                    {
                        bool stageInMachine = machineKind == ProcessorMachineKind.ElectricArcFurnace
                            || machineKind == ProcessorMachineKind.OreWasher
                            || machineKind == ProcessorMachineKind.ChemicalElectrolyzer;
                        _pipeline = new BatchProcessorPipeline(this, stageInMachine);
                    }
                }
                return _pipeline;
            }
        }

        private ProcessorLogisticsAdapter Logistics
        {
            get
            {
                if (_logistics == null)
                {
                    _logistics = new ProcessorLogisticsAdapter(this);
                }
                return _logistics;
            }
        }

        public CrusherProcessorPipeline CrusherPipeline
        {
            get { return Pipeline as CrusherProcessorPipeline; }
        }

        public string MachineDisplayName
        {
            get { return !string.IsNullOrEmpty(displayName) ? displayName : IndustrialRaft.Utils.LocalizationStore.T("hud.common.machine_default"); }
        }

        public AutomationPortNode InputPort { get { return Logistics.InputPort; } }
        public AutomationPortNode OutputPort { get { return Logistics.OutputPort; } }
        public bool HasConnectedOutputConveyor { get { return Logistics.HasConnectedOutputConveyor; } }
        public Vector3 AutoInletLocalPosition { get { return Logistics.AutoInletLocalPosition; } }
        public Vector3 AutoOutletLocalPosition { get { return Logistics.AutoOutletLocalPosition; } }

        public string MachineTypeId { get { return machineTypeId; } }
        public Transform MachineTransform { get { return transform; } }
        public bool IsPlaced { get { return _isPlaced; } }
        public bool IsGridPowered { get { return _isGridPowered; } }
        public bool IsGridTripped { get { return _isGridTripped; } }
        public bool HasOutputReady { get { return _outputCount > 0 || _byproductCount > 0; } }

        public int InputItemIndex { get { return _inputItemIndex; } }
        public int InputCount { get { return _inputCount; } }
        public int MoltenItemIndex { get { return _moltenItemIndex; } }
        public int MoltenCount { get { return _moltenCount; } }
        public int OutputItemIndex { get { return _outputItemIndex; } }
        public int OutputCount { get { return _outputCount; } }
        public int ByproductItemIndex { get { return _byproductItemIndex; } }
        public int ByproductCount { get { return _byproductCount; } }
        public float ProgressSeconds { get { return _progressSeconds; } }

        public int TotalQueuedInputCount { get { return Pipeline.TotalQueuedInputCount; } }
        public int EffectiveQueuedInputItemIndex { get { return Pipeline.EffectiveQueuedInputItemIndex; } }

        public OreProcessingRecipe ActiveRecipe
        {
            get { return OreProcessingRecipes.FindRecipeByInputIndex(machineKind, Pipeline.ActiveRecipeInputItemIndex); }
        }

        public float FluidPerBatch
        {
            get
            {
                ProcessorMachineConfig cfg = MachineConfig;
                return cfg != null ? cfg.FluidPerBatch : 0f;
            }
        }

        public FluidTankLogic FluidTank
        {
            get
            {
                if (_fluidTank == null)
                {
                    ProcessorMachineConfig cfg = MachineConfig;
                    FluidRequirementKind req = cfg != null
                        ? FluidContainerCatalog.ParseRequirement(cfg.FluidRequirement)
                        : FluidRequirementKind.None;
                    float cap = cfg != null ? cfg.FluidCapacity : 0f;
                    _fluidTank = new FluidTankLogic(req, cap);
                }
                return _fluidTank;
            }
        }

        public bool RequiresFluid
        {
            get { return FluidTank.IsEnabled && FluidPerBatch > 0.001f; }
        }

        public float FluidFillRatio
        {
            get { return FluidTank.FillRatio; }
        }

        public bool HasFluidForNextBatch
        {
            get { return !RequiresFluid || FluidTank.HasEnough(FluidPerBatch); }
        }

        public bool IsWaterPipeConnected
        {
            get { return _isWaterPipeConnected; }
        }

        public bool HasWaterPipeSource
        {
            get { return _hasWaterPipeSource; }
        }

        internal bool ConsumeFluidForBatch()
        {
            if (!RequiresFluid)
            {
                return true;
            }
            return FluidTank.TryConsume(FluidPerBatch);
        }

        public bool CanProcessNextBatch
        {
            get { return Pipeline.CanProcessNextBatch; }
        }

        public bool IsDischargeAnimationBusy
        {
            get { return visualController != null && visualController.IsDischargeBusy; }
        }

        public bool IsOutputAtPortalMouth
        {
            get { return visualController == null || visualController.IsStagingFrontAtPortal; }
        }

        public float ModeSpeedMultiplier
        {
            get
            {
                ProcessorOperatingModeConfig cfg = GameConfigStore.GetProcessorOperatingMode(_operatingMode);
                return cfg != null ? cfg.SpeedMultiplier : 0f;
            }
        }

        public float ModePowerMultiplier
        {
            get
            {
                ProcessorOperatingModeConfig cfg = GameConfigStore.GetProcessorOperatingMode(_operatingMode);
                return cfg != null ? cfg.PowerMultiplier : 0f;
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

        public bool IsLocallyEnabled
        {
            get { return _breakerClosed && !_eStopEngaged && !_manualPaused; }
        }

        public bool IsDemandingPower
        {
            get { return IsLocallyEnabled && CanProcessNextBatch; }
        }

        public float EffectiveDemandPowerW
        {
            get { return IsDemandingPower ? (ratedPowerW * ModePowerMultiplier) : 0f; }
        }

        public bool IsActivelyProcessing
        {
            get { return IsLocallyEnabled && CanProcessNextBatch && _isGridPowered && !_isGridTripped; }
        }

        public float ProgressRatio
        {
            get
            {
                OreProcessingRecipe recipe = ActiveRecipe;
                if (recipe == null || recipe.DurationSeconds <= 0.01f)
                {
                    return 0f;
                }
                return Mathf.Clamp01(_progressSeconds / recipe.DurationSeconds);
            }
        }

        public Vector3 GetCableBaseWorldPosition()
        {
            if (machineKind == ProcessorMachineKind.ElectricArcFurnace
                || machineKind == ProcessorMachineKind.OreCrusher)
            {
                return transform.TransformPoint(new Vector3(0f, DeckCableNode.CableCenterHeight, 1.28f));
            }
            if (machineKind == ProcessorMachineKind.OreWasher
                || machineKind == ProcessorMachineKind.ChemicalElectrolyzer)
            {
                return transform.TransformPoint(new Vector3(0f, DeckCableNode.CableCenterHeight, 2.08f));
            }
            return transform.position + transform.up * DeckCableNode.CableCenterHeight;
        }

        private void Awake()
        {
            ResolveComponents();
            ApplyVisuals(0f);
        }

        private void ResolveComponents()
        {
            if (instrumentAnimator == null)
            {
                instrumentAnimator = GetComponent<IndustrialInstrumentAnimator>();
            }
            if (instrumentAnimator != null)
            {
                instrumentAnimator.ResolveRuntimeRigs();
            }
            if (visualController == null)
            {
                visualController = GetComponent<ProcessorVisualBase>();
            }
            if (visualController != null)
            {
                visualController.EnsureMaterialsCached();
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
            ResolveComponents();
            EnsureInteractTriggerLayer();
            PowerGridManager.RegisterNode(this);
            MachineStateRegistry.Register(this);
            Logistics.Bind();
            if (RequiresFluid)
            {
                _pipeVisualSyncer = WaterPipeVisualSyncer.AttachIfClient(this);
                VanillaFluidSupplyAdapter.RegisterMachineInlet(
                    transform,
                    WaterInletAnchorTileLocalPos,
                    WaterInletOutwardDirLocal,
                    WaterInletLocalPos);
                RefreshWaterPipeConnectionAndSupply();
            }
            ApplyVisuals(0f);

            ModLog.Info(string.Format(
                "[IndustrialRaft] {0} ({1}, {2:0}W) placed.",
                displayName, machineTypeId, ratedPowerW));
        }

        private static readonly string[] CrusherCrackClips = { "crusher_crack_01.wav", "crusher_crack_02.wav", "crusher_crack_03.wav" };
        private static readonly string[] EafArcSnapClips = { "eaf_arc_snap_01.wav", "eaf_arc_snap_02.wav", "eaf_arc_snap_03.wav" };
        private static readonly string[] WasherSplashClips = { "washer_splash_01.wav" };
        private bool _hasSyncedAudioOnce;

        private void OnDestroy()
        {
            RuntimeServices.Audio.ReleaseMachineAudio(this);
            if (RequiresFluid)
            {
                VanillaFluidSupplyAdapter.UnregisterMachineInlet(transform);
            }
            if (_pipeVisualSyncer != null)
            {
                _pipeVisualSyncer.DisconnectAndRestore();
            }
            _waterInletStatus = null;
            if (visualController != null)
            {
                visualController.OnMachineDestroyed();
            }
            Logistics.Unbind();
            if (_isPlaced)
            {
                if (!_exploded)
                {
                    ReturnContentsToLocalPlayerOnDestroy();
                }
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

            float dt = Time.deltaTime;
if (RequiresFluid)
            {
                _pipeDrawTimer += dt;
                if (_pipeDrawTimer >= 0.5f)
                {
                    _pipeDrawTimer = 0f;
                    RefreshWaterPipeConnectionAndSupply();
                }
            }

            if (IsActivelyProcessing)
            {
                Pipeline.Tick(dt * ModeSpeedMultiplier);
            }
            else if (!CanProcessNextBatch)
            {
                _progressSeconds = 0f;
            }

            ApplyVisuals(dt);

            if (instrumentAnimator != null)
            {
                instrumentAnimator.UpdateInstruments(GetTelemetry(), dt);
            }

            SyncProcessorAudio();
        }

        private void SyncProcessorAudio()
        {
            bool active = IsActivelyProcessing;
            float speedPitch = 0.85f + 0.18f * Mathf.Clamp(ModeSpeedMultiplier, 0.5f, 1.6f);
            bool immediate = !_hasSyncedAudioOnce;
            _hasSyncedAudioOnce = true;

            switch (machineKind)
            {
                case ProcessorMachineKind.OreCrusher:
                    RuntimeServices.Audio.SyncMachineLoop(
                        this, "crusher_loop_bed.wav", active, immediate, "CRSH", 4,
                        0.68f, 2.5f, 22.0f, speedPitch,
                        null, null, CrusherCrackClips, 1.4f, 3.6f, 0.62f);
                    break;
                case ProcessorMachineKind.ElectricArcFurnace:
                    RuntimeServices.Audio.SyncMachineLoop(
                        this, "eaf_loop_bed.wav", active, immediate, "EAF", 4,
                        0.72f, 2.5f, 24.0f, 1.0f,
                        null, null, EafArcSnapClips, 1.2f, 3.2f, 0.65f);
                    break;
                case ProcessorMachineKind.OreWasher:
                    RuntimeServices.Audio.SyncMachineLoop(
                        this, "washer_loop_bed.wav", active, immediate, "WASH", 4,
                        0.65f, 2.0f, 20.0f, speedPitch,
                        null, null, WasherSplashClips, 2.0f, 4.5f, 0.55f);
                    break;
                case ProcessorMachineKind.ChemicalElectrolyzer:
                    RuntimeServices.Audio.SyncMachineLoop(
                        this, "electrolyzer_loop_bed.wav", active, immediate, "ELEC", 4,
                        0.60f, 2.0f, 18.0f, 1.0f,
                        "electrolyzer_start.wav", null);
                    break;
            }
        }

        private void RefreshWaterPipeConnectionAndSupply()
        {
            if (!_isPlaced || !RequiresFluid)
            {
                if (_pipeVisualSyncer != null)
                {
                    _pipeVisualSyncer.DisconnectAndRestore();
                }
                _waterInletStatus = null;
                _isWaterPipeConnected = false;
                _hasWaterPipeSource = false;
                return;
            }

            WaterInletConnectionStatus status = VanillaFluidSupplyAdapter.EvaluateWaterInletConnection(
                transform,
                WaterInletAnchorTileLocalPos,
                WaterInletOutwardDirLocal,
                WaterInletLocalPos);

            _waterInletStatus = status;
            _isWaterPipeConnected = status.IsPipeConnected;
            _hasWaterPipeSource = status.HasWaterSource;

            if (_pipeVisualSyncer != null)
            {
                _pipeVisualSyncer.ApplyStatus(status);
            }

            if (RaftGameFacade.IsHost && status.IsPipeConnected && !FluidTank.IsFull)
            {
                float drawn = status.TryDrawFreshWater(FluidTank.RemainingSpace);
                if (drawn > 0.01f)
                {
                    bool hadEnoughBefore = HasFluidForNextBatch;
                    FluidTank.TryAdd(FluidKind.FreshWater, drawn);
                    IndustrialNetworkSync.BroadcastMachineState(this);
                    if (!hadEnoughBefore && HasFluidForNextBatch)
                    {
                        PowerGridManager.RecalculatePowerGrid(0f);
                    }
                }
            }
        }

        private void ApplyVisuals(float dt)
        {
            if (visualController != null)
            {
                visualController.ApplyVisuals(this, dt);
            }
        }

        public void SetGridState(bool powered, bool tripped)
        {
            _isGridPowered = powered;
            _isGridTripped = tripped;
        }

        public void TriggerConveyorOutputSlide(int itemIndex)
        {
            if (visualController != null)
            {
                visualController.OnConveyorOutputSlide(itemIndex);
            }
        }

        // =========================================================================
        // 内部缓冲操作原语（供 Pipeline / VisualController / LogisticsAdapter 调用）
        // =========================================================================

        internal void AdvanceProgress(float deltaSeconds)
        {
            _progressSeconds += deltaSeconds;
        }

        internal void ResetProgress()
        {
            _progressSeconds = 0f;
        }

        internal void AddInput(int itemIndex, int count)
        {
            if (itemIndex == 0 || count <= 0) return;
            _inputItemIndex = itemIndex;
            _inputCount += count;
        }

        internal void ConsumeInput(int count)
        {
            _inputCount -= count;
            if (_inputCount <= 0)
            {
                _inputCount = 0;
                _inputItemIndex = 0;
            }
        }

        internal void AddMoltenOutput(int itemIndex, int count)
        {
            if (itemIndex == 0 || count <= 0) return;
            _moltenItemIndex = itemIndex;
            _moltenCount = Mathf.Min(MaxOutputBuffer - _outputCount, _moltenCount + count);
        }

        internal void AddDirectOutput(int itemIndex, int count)
        {
            if (itemIndex == 0 || count <= 0) return;
            _outputItemIndex = itemIndex;
            _outputCount = Mathf.Min(MaxOutputBuffer, _outputCount + count);
        }

        internal void TransferMoltenToOutput(int count)
        {
            if (count <= 0 || _moltenCount <= 0 || _moltenItemIndex == 0) return;
            int actual = Mathf.Min(count, _moltenCount);
            _outputItemIndex = _moltenItemIndex;
            _outputCount = Mathf.Min(MaxOutputBuffer, _outputCount + actual);
            _moltenCount -= actual;
            if (_moltenCount <= 0)
            {
                _moltenCount = 0;
                _moltenItemIndex = 0;
            }
        }

        internal void FlushAllMoltenToOutput()
        {
            if (_moltenCount > 0 && _moltenItemIndex != 0)
            {
                TransferMoltenToOutput(_moltenCount);
            }
        }

        internal void NotifyBatchDischargeReady()
        {
            if (visualController != null)
            {
                visualController.OnBatchDischargeReady(this);
            }
        }

        internal void TryRollByproduct(OreProcessingRecipe recipe)
        {
            if (recipe == null || recipe.ByproductCount <= 0 || recipe.ByproductChance <= 0f)
            {
                return;
            }
            int byIdx = recipe.ResolvedByproductIndex;
            if (byIdx != 0
                && (_byproductCount == 0 || _byproductItemIndex == byIdx)
                && _byproductCount + recipe.ByproductCount <= MaxByproductBuffer
                && UnityEngine.Random.value <= recipe.ByproductChance)
            {
                _byproductItemIndex = byIdx;
                _byproductCount += recipe.ByproductCount;
            }
        }

        internal int TakeOneOutput()
        {
            if (_outputCount <= 0 || _outputItemIndex == 0) return 0;
            int idx = _outputItemIndex;
            _outputCount--;
            if (_outputCount <= 0)
            {
                _outputCount = 0;
                _outputItemIndex = 0;
            }
            return idx;
        }

        internal int TakeOneByproduct()
        {
            if (_byproductCount <= 0 || _byproductItemIndex == 0) return 0;
            int idx = _byproductItemIndex;
            _byproductCount--;
            if (_byproductCount <= 0)
            {
                _byproductCount = 0;
                _byproductItemIndex = 0;
            }
            return idx;
        }

        private void ReturnContentsToLocalPlayerOnDestroy()
        {
            if (!Application.isPlaying)
            {
                return;
            }
            Network_Player localPlayer = ComponentManager<Network_Player>.Value;
            if (localPlayer == null || localPlayer.Inventory == null)
            {
                return;
            }
            PlayerInventory inv = localPlayer.Inventory;
            GiveItemToInventory(inv, _inputItemIndex, _inputCount);
            Pipeline.ReturnInFlightItems(delegate(int itemIdx, int cnt)
            {
                GiveItemToInventory(inv, itemIdx, cnt);
            });
            GiveItemToInventory(inv, _moltenItemIndex, _moltenCount);
            GiveItemToInventory(inv, _outputItemIndex, _outputCount);
            GiveItemToInventory(inv, _byproductItemIndex, _byproductCount);

            _inputCount = 0;
            _inputItemIndex = 0;
            _moltenCount = 0;
            _moltenItemIndex = 0;
            _outputCount = 0;
            _outputItemIndex = 0;
            _byproductCount = 0;
            _byproductItemIndex = 0;
        }

        private static void GiveItemToInventory(PlayerInventory inv, int itemIndex, int count)
        {
            if (inv == null || itemIndex == 0 || count <= 0)
            {
                return;
            }
            Item_Base item = ItemManager.GetItemByIndex(itemIndex);
            if (item == null)
            {
                return;
            }
            inv.AddItem(item.UniqueName, count);
        }

        private void EnsureInteractTriggerLayer()
        {
            int rayLayer = LayerMask.NameToLayer("RaycastInteractable");
            if (interactTriggerObject != null)
            {
                if (rayLayer >= 0) interactTriggerObject.layer = rayLayer;
                interactTriggerObject.SetActive(true);
            }
            if (secondaryInteractTriggerObject != null)
            {
                if (rayLayer >= 0) secondaryInteractTriggerObject.layer = rayLayer;
                secondaryInteractTriggerObject.SetActive(true);
            }
        }
    }
}
