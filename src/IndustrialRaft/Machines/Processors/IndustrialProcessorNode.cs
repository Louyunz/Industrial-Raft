using System;
using System.Collections.Generic;
using IndustrialRaft.Compat;
using IndustrialRaft.Core;
using IndustrialRaft.Systems;
using IndustrialRaft.Systems.Logistics;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Machines
{
    /// <summary>
    /// 通用工业矿物加工机节点（支持工业粉碎机、工业电弧炉，以及后续洗矿磁选机/化学电解槽）：
    /// 1. 紧邻甲板电缆自动并网，也可使用电缆连接头手动接入底座接线柱；
    /// 2. 仅在有原料待加工且输出缓冲未满时向电网请求额定功率，空闲/满仓自动 0W 待机；
    /// 3. 手持有效原料按 E 投入 1 个（Shift+E 一次投入最多 5 个），按 E 或 R 收取成品与副产物；
    /// 4. 完整实现 IStatefulMachine（本地存档持久化 + 房主权威联机同步）与拆毁自动返还物料。
    /// </summary>
    public partial class IndustrialProcessorNode : MonoBehaviour, IRaycastable, IStatefulMachine, IControllableMachine
    {
        public const int MaxInputQueue = 20;
        public const int MaxOutputBuffer = 40;
        public const int MaxByproductBuffer = 20;

        public ProcessorMachineKind machineKind = ProcessorMachineKind.OreCrusher;
        public string machineTypeId = "CRSH";
        public string displayName = "工业粉碎机";
        public float ratedPowerW = 80f;

        public Renderer statusLedRenderer;
        public Renderer chamberGlowRenderer;
        public Renderer[] progressBarRenderers;
        public Transform rollerPivotA;
        public Transform rollerPivotB;
        public Light workLight;
        public GameObject interactTriggerObject;
        public GameObject secondaryInteractTriggerObject;

        // 电弧炉专属联动动画部件与通用物料槽位
        public Transform furnaceLidPivot;
        public Transform furnaceElectrodePivot;
        public Transform furnaceBilletPivot;
        public Transform furnaceCutterBladePivot;
        public Transform furnaceOutputSlidePivot;
        public Renderer furnaceMoltenStreamRenderer;
        public Renderer furnaceMoldFillRenderer;
        public MeshRenderer furnaceInputSlotRenderer;
        public MeshRenderer[] furnaceStagingSlotRenderers;
        public MeshRenderer furnaceSlidingSlotRenderer;
        public ParticleSystem furnaceChimneySmokePS;

        // 工业洗矿磁选机（3x3）专属联动动画部件与通用物料槽位
        public Transform washerAgitatorPivot;
        public Transform washerDrumPivot;
        public Transform washerBasinFillPivot;
        public Transform washerScraperPivot;
        public Renderer washerMixSlurryRenderer;
        public Renderer washerSlurryStreamRenderer;
        public Renderer washerBasinFillRenderer;
        public MeshRenderer washerInputSlotRenderer;
        public MeshRenderer[] washerStagingSlotRenderers;
        public ParticleSystem washerSteamPS;

        // 工业化学电解槽（3x3）专属联动动画部件与通用物料槽位
        public Transform elecHoistTravelPivot;
        public Transform elecCathodeLiftPivot;
        public Transform elecStripperJawsPivot;
        public Renderer elecCathodeCrystalsRenderer;
        public MeshRenderer elecInputSlotRenderer;
        public MeshRenderer[] elecStagingSlotRenderers;
        public ParticleSystem elecMistPS;

        // 工业粉碎机（3x2 颚式破碎机）专属联动动画部件与通用物料槽位
        public Transform crusherFlywheelPivot;
        public Transform crusherRearSheavePivot;
        public Transform crusherMotorPulleyPivot;
        public Transform crusherMovingJawPivot;
        public MeshRenderer crusherInputSlotRenderer;
        public MeshRenderer[] crusherFeedTravelRenderers;
        public MeshRenderer[] crusherChamberOreRenderers;
        public MeshRenderer[] crusherStagingSlotRenderers;
        public ParticleSystem crusherDustPS;

        // 通用工业仪表与开关联动动画器（支持所有模块化控制台部件）
        public IndustrialInstrumentAnimator instrumentAnimator;

        // 可组合自动化物流端口（挂载在 Prefab 子物体上，由 Transform 定义物理坐标与法线）
        private AutomationPortNode _inputPort;
        private AutomationPortNode _outputPort;
        private bool _preferByproductAutoExtract;

        public AutomationPortNode InputPort
        {
            get { return _inputPort; }
        }

        public AutomationPortNode OutputPort
        {
            get { return _outputPort; }
        }

        /// <summary>
        /// 当外部传送带/分拣器吸附到出料端口时自动返回 true。
        /// </summary>
        public bool HasConnectedOutputConveyor
        {
            get { return _outputPort != null && _outputPort.IsConnected; }
        }

        /// <summary>
        /// 标准化自动化接口本地坐标（直接读取子物体 AutomationPortNode，零硬编码）。
        /// </summary>
        public Vector3 AutoInletLocalPosition
        {
            get { return _inputPort != null ? _inputPort.LocalPosition : Vector3.zero; }
        }

        public Vector3 AutoOutletLocalPosition
        {
            get { return _outputPort != null ? _outputPort.LocalPosition : Vector3.zero; }
        }

        /// <summary>
        /// 返回机台自动吸附甲板电缆的基准世界坐标（便于在机器正面铺设甲板电缆自动并网）。
        /// </summary>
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

        private bool _isPlaced;
        private bool _isGridPowered;
        private bool _isGridTripped;
        private bool _isHovered;
        private bool _exploded;
        private Transform _visualRoot;

        // 模块化控制面板本地开关状态（持久化 + 房主权威联机同步）
        private bool _breakerClosed = true;
        private bool _eStopEngaged;
        private bool _manualPaused;
        private int _operatingMode = 1; // 0=节能(0.6x速/0.55x功), 1=标准(1.0x), 2=超频(1.5x速/1.65x功)

        private int _inputItemIndex;
        private int _inputCount;
        private int _moltenItemIndex;
        private int _moltenCount;
        private int _outputItemIndex;
        private int _outputCount;
        private int _byproductItemIndex;
        private int _byproductCount;
        private float _progressSeconds;

        // 工业粉碎机耦合流程状态：临时进料仓（_inputCount） -> 倾斜振动给料机（Transit） -> 颚破破碎腔（Chamber）
        private const float CrusherFeedDuration = 1.65f;
        private int _crusherTransitItemIndex;
        private int _crusherTransitCount;
        private float _crusherTransitProgress;
        private int _crusherChamberItemIndex;
        private int _crusherChamberCount;

        private bool HasCrusherInFlight
        {
            get { return machineKind == ProcessorMachineKind.OreCrusher && (_crusherTransitCount > 0 || _crusherChamberCount > 0); }
        }

        private int CrusherActiveInputItemIndex
        {
            get
            {
                if (_crusherChamberCount > 0 && _crusherChamberItemIndex != 0) return _crusherChamberItemIndex;
                if (_crusherTransitCount > 0 && _crusherTransitItemIndex != 0) return _crusherTransitItemIndex;
                return _inputItemIndex;
            }
        }

        private int TotalQueuedInputCount
        {
            get
            {
                if (machineKind == ProcessorMachineKind.OreCrusher)
                {
                    return _inputCount + _crusherTransitCount + _crusherChamberCount;
                }
                return _inputCount;
            }
        }

        private int EffectiveQueuedInputItemIndex
        {
            get
            {
                if (_inputCount > 0 && _inputItemIndex != 0) return _inputItemIndex;
                if (machineKind == ProcessorMachineKind.OreCrusher) return CrusherActiveInputItemIndex;
                return _inputItemIndex;
            }
        }

        private enum FurnaceCastStage
        {
            Idle = 0,
            Pouring = 1,
            Cooling = 2,
            FeedingAndCutting = 3
        }

        private enum WasherDischargeStage
        {
            Idle = 0,
            Separating = 1,
            Dewatering = 2,
            ScrapingToRollers = 3
        }

        private enum ElectrolyzerHarvestStage
        {
            Idle = 0,
            LiftingCathodes = 1,
            TranslatingToStripper = 2,
            StrippingCrystals = 3,
            ReturningCrane = 4
        }

        // 工业化学电解槽顺序收获状态机（电积完成 -> 1.桁车垂直吊出阴极板组 -> 2.沿轨道前移至剥片工位 -> 3.液压剥片钳逐批刮落晶体至9滚筒暂存区 -> 4.空阴极板归位入槽）
        private const float ElecLiftDuration = 1.05f;
        private const float ElecTranslateDuration = 1.00f;
        private const float ElecStripStepDuration = 0.50f;
        private const float ElecReturnDuration = 1.15f;
        private const float ElecCathodeMaxLiftY = 0.96f;
        private const float ElecCathodeStripY = 0.36f;
        private const float ElecHoistTravelZ = 1.26f;
        private const float ElecStripperStrokeY = -0.22f;
        private ElectrolyzerHarvestStage _elecStage = ElectrolyzerHarvestStage.Idle;
        private float _elecStageTimer;
        private int _elecPendingTotal;
        private int _elecPendingVisualSteps;
        private int _elecPendingVisualDone;
        private int _elecPendingTransferred;
        private bool _elecStripTriggeredThisStep;
        private Material _elecCathodeCrystalsMat;

        // 洗矿磁选机顺序出料状态机（洗选完成 -> 1.磁选精矿顺槽排入脱水池 -> 2.静置脱水浓缩 -> 3.刮板逐批推送至滚筒暂存区）
        private const float WasherSeparateDuration = 1.25f;
        private const float WasherDewaterDuration = 1.30f;
        private const float WasherScrapeStepDuration = 0.52f;
        private const float WasherScraperStrokeX = 0.72f;
        private WasherDischargeStage _washerStage = WasherDischargeStage.Idle;
        private float _washerStageTimer;
        private int _washerPendingTotal;
        private int _washerPendingVisualSteps;
        private int _washerPendingVisualDone;
        private int _washerPendingTransferred;
        private bool _washerScrapeTriggeredThisStep;
        private Material _washerMixSlurryMat;
        private Material _washerSlurryStreamMat;
        private Material _washerBasinFillMat;

        // 电弧炉动画状态机（3x2 规模：整批熔完 -> 1.浇注液面上升 -> 2.浇注池冷却凝固 -> 3.铸坯滑向切割机逐块切断 -> 4.切割后才在暂存区出现独立金属锭）
        private const float ElectrodeMaxLiftY = 0.85f;
        private const float ConveyorSlideDistX = 1.65f;
        private const float BilletStartX = -0.56f;
        private const float CutterWorldLocalX = -0.06f;
        private const float CutterBladeStrokeY = -0.33f;
        private const float PourPhaseDuration = 1.40f;
        private const float CoolPhaseDuration = 1.55f;
        private const float CutStepDuration = 0.58f;

        private float _lidOpenAngle = -68f;
        private float _electrodeLiftY = ElectrodeMaxLiftY;
        private FurnaceCastStage _castStage = FurnaceCastStage.Idle;
        private float _castStageTimer;
        private int _lastPouredItemIndex;
        private int _pendingCutTotal;
        private int _pendingCutVisualSteps;
        private int _pendingCutVisualDone;
        private int _pendingCutTransferred;
        private bool _cutTriggeredThisStep;
        private float _recentCutHeat;

        private float _conveyorSlideTimer;
        private const float ConveyorSlideDuration = 0.90f;
        private int _slidingOutputItemIndex;
        private float _sparkSpawnTimer;
        private readonly List<FurnaceParticle> _activeParticles = new List<FurnaceParticle>();
        private static Material _sharedSparkMat;

        private Material _statusLedMat;
        private Material _chamberGlowMat;
        private Material _moltenStreamMat;
        private Material _moldFillMat;
        private Material[] _progressBarMats;

        private class FurnaceParticle
        {
            public Transform Tr;
            public Vector3 Velocity;
            public float Age;
            public float MaxAge;
            public float StartScale;
            public float EndScale;
            public bool IsSpark;
        }

        private string _feedbackMessage;
        private float _feedbackTimer;

        public string MachineTypeId
        {
            get { return machineTypeId; }
        }

        public Transform MachineTransform
        {
            get { return transform; }
        }

        public bool IsPlaced
        {
            get { return _isPlaced; }
        }

        public bool HasOutputReady
        {
            get { return _outputCount > 0 || _byproductCount > 0; }
        }

        public OreProcessingRecipe ActiveRecipe
        {
            get
            {
                int idx = (machineKind == ProcessorMachineKind.OreCrusher) ? CrusherActiveInputItemIndex : _inputItemIndex;
                return OreProcessingRecipes.FindRecipeByInputIndex(machineKind, idx);
            }
        }

        public bool CanProcessNextBatch
        {
            get
            {
                if (!_isPlaced)
                {
                    return false;
                }
                if (HasCrusherInFlight)
                {
                    OreProcessingRecipe inFlightRecipe = ActiveRecipe;
                    if (inFlightRecipe == null)
                    {
                        return false;
                    }
                    if (inFlightRecipe.ExplodesOnProcess)
                    {
                        return true;
                    }
                    int inFlightOut = inFlightRecipe.ResolvedOutputIndex;
                    if (inFlightOut == 0)
                    {
                        return false;
                    }
                    if (_outputCount > 0 && _outputItemIndex != inFlightOut)
                    {
                        return false;
                    }
                    return _outputCount + inFlightRecipe.OutputCount <= MaxOutputBuffer;
                }
                if (_inputItemIndex == 0 || _inputCount <= 0)
                {
                    return false;
                }
                OreProcessingRecipe recipe = ActiveRecipe;
                if (recipe == null || _inputCount < recipe.InputCount)
                {
                    return false;
                }
                if (recipe.ExplodesOnProcess)
                {
                    return true;
                }
                int outIdx = recipe.ResolvedOutputIndex;
                if (outIdx == 0)
                {
                    return false;
                }
                if (_outputCount > 0 && _outputItemIndex != outIdx)
                {
                    return false;
                }
                if (_moltenCount > 0 && _moltenItemIndex != outIdx)
                {
                    return false;
                }
                if (_outputCount + _moltenCount + recipe.OutputCount > MaxOutputBuffer)
                {
                    return false;
                }
                return true;
            }
        }

        public float ModeSpeedMultiplier
        {
            get
            {
                if (_operatingMode == 0) return 0.60f;
                if (_operatingMode == 2) return 1.50f;
                return 1.00f;
            }
        }

        public float ModePowerMultiplier
        {
            get
            {
                if (_operatingMode == 0) return 0.55f;
                if (_operatingMode == 2) return 1.65f;
                return 1.00f;
            }
        }

        public string OperatingModeName
        {
            get
            {
                if (_operatingMode == 0) return "节能 0.6x";
                if (_operatingMode == 2) return "超频 1.5x";
                return "标准 1.0x";
            }
        }

        public bool IsLocallyEnabled
        {
            get { return _breakerClosed && !_eStopEngaged && !_manualPaused; }
        }

        public float EffectiveDemandPowerW
        {
            get { return IsDemandingPower ? (ratedPowerW * ModePowerMultiplier) : 0f; }
        }

        public bool IsDemandingPower
        {
            get { return IsLocallyEnabled && CanProcessNextBatch; }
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

        private void Awake()
        {
            CacheMaterials();
            ApplyVisuals(0f);
        }

        private void CacheMaterials()
        {
            if (_visualRoot == null)
            {
                _visualRoot = transform.Find("VisualRoot");
            }
            if (instrumentAnimator == null)
            {
                instrumentAnimator = GetComponent<IndustrialInstrumentAnimator>();
            }
            if (instrumentAnimator != null)
            {
                instrumentAnimator.ResolveRuntimeRigs();
            }
            if (statusLedRenderer != null)
            {
                _statusLedMat = statusLedRenderer.material;
            }
            if (chamberGlowRenderer != null)
            {
                _chamberGlowMat = chamberGlowRenderer.material;
            }
            if (furnaceMoltenStreamRenderer != null)
            {
                _moltenStreamMat = furnaceMoltenStreamRenderer.material;
            }
            if (furnaceMoldFillRenderer != null)
            {
                _moldFillMat = furnaceMoldFillRenderer.material;
            }
            if (washerMixSlurryRenderer != null)
            {
                _washerMixSlurryMat = washerMixSlurryRenderer.material;
            }
            if (washerSlurryStreamRenderer != null)
            {
                _washerSlurryStreamMat = washerSlurryStreamRenderer.material;
            }
            if (washerBasinFillRenderer != null)
            {
                _washerBasinFillMat = washerBasinFillRenderer.material;
            }
            if (elecCathodeCrystalsRenderer != null)
            {
                _elecCathodeCrystalsMat = elecCathodeCrystalsRenderer.material;
            }
            if (progressBarRenderers != null && progressBarRenderers.Length > 0)
            {
                _progressBarMats = new Material[progressBarRenderers.Length];
                for (int i = 0; i < progressBarRenderers.Length; i++)
                {
                    if (progressBarRenderers[i] != null)
                    {
                        _progressBarMats[i] = progressBarRenderers[i].material;
                    }
                }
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
            CacheMaterials();
            EnsureInteractTriggerLayer();
            PowerGridManager.RegisterProcessor(this);
            MachineStateRegistry.Register(this);
            BindAutomationPorts();
            ApplyVisuals(0f);

            if (IndustrialRaftPlugin.Log != null)
            {
                IndustrialRaftPlugin.Log.LogInfo(string.Format(
                    "[IndustrialRaft] {0} ({1}, {2:0}W) placed.",
                    displayName, machineTypeId, ratedPowerW));
            }
        }

        private void OnDestroy()
        {
            ClearFurnaceParticles();
            UnbindAutomationPorts();
            if (_isPlaced)
            {
                if (!_exploded)
                {
                    ReturnContentsToLocalPlayerOnDestroy();
                }
                MachineStateRegistry.Unregister(this);
                PowerGridManager.UnregisterProcessor(this);
            }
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
            GiveItemToInventory(localPlayer.Inventory, _inputItemIndex, _inputCount);
            GiveItemToInventory(localPlayer.Inventory, _crusherTransitItemIndex, _crusherTransitCount);
            GiveItemToInventory(localPlayer.Inventory, _crusherChamberItemIndex, _crusherChamberCount);
            GiveItemToInventory(localPlayer.Inventory, _moltenItemIndex, _moltenCount);
            GiveItemToInventory(localPlayer.Inventory, _outputItemIndex, _outputCount);
            GiveItemToInventory(localPlayer.Inventory, _byproductItemIndex, _byproductCount);
            _inputCount = 0;
            _crusherTransitCount = 0;
            _crusherTransitItemIndex = 0;
            _crusherChamberCount = 0;
            _crusherChamberItemIndex = 0;
            _moltenCount = 0;
            _outputCount = 0;
            _byproductCount = 0;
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
                if (rayLayer >= 0)
                {
                    interactTriggerObject.layer = rayLayer;
                }
                interactTriggerObject.SetActive(true);
            }
            if (secondaryInteractTriggerObject != null)
            {
                if (rayLayer >= 0)
                {
                    secondaryInteractTriggerObject.layer = rayLayer;
                }
                secondaryInteractTriggerObject.SetActive(true);
            }
        }

        public void SetGridState(bool powered, bool tripped)
        {
            _isGridPowered = powered;
            _isGridTripped = tripped;
        }

        private void Update()
        {
            if (!_isPlaced)
            {
                return;
            }

            float dt = Time.deltaTime;
            if (_feedbackTimer > 0f)
            {
                _feedbackTimer -= dt;
                if (_feedbackTimer <= 0f)
                {
                    _feedbackMessage = null;
                }
            }

            if (IsActivelyProcessing)
            {
                float workDt = dt * ModeSpeedMultiplier;
                if (machineKind == ProcessorMachineKind.OreCrusher)
                {
                    UpdateOreCrusherProcess(workDt);
                }
                else
                {
                    OreProcessingRecipe recipe = ActiveRecipe;
                    if (recipe != null)
                    {
                        _progressSeconds += workDt;
                        if (_progressSeconds >= recipe.DurationSeconds)
                        {
                            CompleteOneBatch(recipe);
                        }
                    }
                }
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
        }

        private bool CanCrusherPullFromInputBuffer(int reservedOutputCount)
        {
            if (_inputItemIndex == 0 || _inputCount <= 0)
            {
                return false;
            }
            OreProcessingRecipe nextRecipe = OreProcessingRecipes.FindRecipeByInputIndex(machineKind, _inputItemIndex);
            if (nextRecipe == null || _inputCount < nextRecipe.InputCount)
            {
                return false;
            }
            if (nextRecipe.ExplodesOnProcess)
            {
                return true;
            }
            int outIdx = nextRecipe.ResolvedOutputIndex;
            if (outIdx == 0)
            {
                return false;
            }
            if (_outputCount > 0 && _outputItemIndex != outIdx)
            {
                return false;
            }
            return _outputCount + reservedOutputCount + nextRecipe.OutputCount <= MaxOutputBuffer;
        }

        private bool TryStartCrusherFeedFromBuffer(int reservedOutputCount)
        {
            if (_crusherTransitCount > 0 || !CanCrusherPullFromInputBuffer(reservedOutputCount))
            {
                return false;
            }
            OreProcessingRecipe recipe = OreProcessingRecipes.FindRecipeByInputIndex(machineKind, _inputItemIndex);
            if (recipe == null)
            {
                return false;
            }
            int itemIdx = _inputItemIndex;
            int takeCount = recipe.InputCount;
            _inputCount -= takeCount;
            if (_inputCount <= 0)
            {
                _inputCount = 0;
                _inputItemIndex = 0;
            }
            _crusherTransitItemIndex = itemIdx;
            _crusherTransitCount = takeCount;
            _crusherTransitProgress = 0f;
            return true;
        }

        private void DropCrusherTransitIntoChamber()
        {
            if (_crusherTransitCount <= 0 || _crusherChamberCount > 0)
            {
                return;
            }
            _crusherChamberItemIndex = _crusherTransitItemIndex;
            _crusherChamberCount = _crusherTransitCount;
            _crusherTransitItemIndex = 0;
            _crusherTransitCount = 0;
            _crusherTransitProgress = 0f;
            _progressSeconds = 0f;
        }

        private void UpdateOreCrusherProcess(float dt)
        {
            // 1. 破碎腔与给料传送带均为空时，先从临时进料仓取 1 批矿石上振动给料机（上料期间不计破碎进度）
            if (_crusherChamberCount == 0 && _crusherTransitCount == 0)
            {
                TryStartCrusherFeedFromBuffer(0);
            }

            // 2. 推进倾斜振动给料机上的矿石爬坡落斗进度
            if (_crusherTransitCount > 0)
            {
                _crusherTransitProgress += dt / CrusherFeedDuration;
                if (_crusherTransitProgress >= 1f)
                {
                    if (_crusherChamberCount == 0)
                    {
                        DropCrusherTransitIntoChamber();
                    }
                    else
                    {
                        // 预上料提前到达斜槽上唇，等待当前破碎腔出料后立刻落斗衔接
                        _crusherTransitProgress = 0.99f;
                    }
                }
            }

            // 3. 仅当矿石真正落入颚破破碎腔后才开始粉碎并推进进度；快结束时提前从临时进料仓拿取下一块矿石
            if (_crusherChamberCount > 0)
            {
                OreProcessingRecipe recipe = OreProcessingRecipes.FindRecipeByInputIndex(machineKind, _crusherChamberItemIndex);
                if (recipe == null)
                {
                    _crusherChamberCount = 0;
                    _crusherChamberItemIndex = 0;
                    _progressSeconds = 0f;
                    return;
                }

                _progressSeconds += dt;

                float remaining = recipe.DurationSeconds - _progressSeconds;
                float prefetchWindow = Mathf.Min(CrusherFeedDuration, recipe.DurationSeconds * 0.45f);
                if (_crusherTransitCount == 0 && remaining <= prefetchWindow)
                {
                    TryStartCrusherFeedFromBuffer(recipe.OutputCount);
                }

                if (_progressSeconds >= recipe.DurationSeconds)
                {
                    CompleteCrusherChamberBatch(recipe);
                }
            }
        }

        private void CompleteCrusherChamberBatch(OreProcessingRecipe recipe)
        {
            if (recipe.ExplodesOnProcess)
            {
                TriggerSteamExplosion();
                return;
            }

            _progressSeconds = 0f;
            _crusherChamberCount = 0;
            _crusherChamberItemIndex = 0;

            int outIdx = recipe.ResolvedOutputIndex;
            if (outIdx != 0)
            {
                _outputItemIndex = outIdx;
                _outputCount = Mathf.Min(MaxOutputBuffer, _outputCount + recipe.OutputCount);
            }

            if (recipe.ByproductCount > 0 && recipe.ByproductChance > 0f)
            {
                int byIdx = recipe.ResolvedByproductIndex;
                if (byIdx != 0 && (_byproductCount == 0 || _byproductItemIndex == byIdx)
                    && _byproductCount + recipe.ByproductCount <= MaxByproductBuffer)
                {
                    if (UnityEngine.Random.value <= recipe.ByproductChance)
                    {
                        _byproductItemIndex = byIdx;
                        _byproductCount += recipe.ByproductCount;
                    }
                }
            }

            // 若预上料的下一块矿石已抵达上唇，立即无缝落斗开碎；否则若临时仓仍有余料且未预上料则启动上料
            if (_crusherTransitCount > 0 && _crusherTransitProgress >= 0.99f)
            {
                DropCrusherTransitIntoChamber();
            }
            else if (_crusherTransitCount == 0)
            {
                TryStartCrusherFeedFromBuffer(0);
            }

            if (!CanProcessNextBatch)
            {
                PowerGridManager.RecalculatePowerGrid(0f);
            }
        }

        private void CompleteOneBatch(OreProcessingRecipe recipe)
        {
            if (recipe.ExplodesOnProcess)
            {
                TriggerSteamExplosion();
                return;
            }

            _progressSeconds = 0f;
            _inputCount -= recipe.InputCount;
            if (_inputCount <= 0)
            {
                _inputCount = 0;
                _inputItemIndex = 0;
            }

            int outIdx = recipe.ResolvedOutputIndex;
            if (outIdx != 0)
            {
                if (machineKind == ProcessorMachineKind.ElectricArcFurnace
                    || machineKind == ProcessorMachineKind.OreWasher
                    || machineKind == ProcessorMachineKind.ChemicalElectrolyzer)
                {
                    // 整批加工期间成品留在机内（炉膛熔池 / 磁选湿法槽 / 电解阴极板），待整批完成后按顺序出料流水线推送至暂存区
                    _moltenItemIndex = outIdx;
                    _moltenCount = Mathf.Min(MaxOutputBuffer - _outputCount, _moltenCount + recipe.OutputCount);
                }
                else
                {
                    _outputItemIndex = outIdx;
                    _outputCount = Mathf.Min(MaxOutputBuffer, _outputCount + recipe.OutputCount);
                }
            }

            if (recipe.ByproductCount > 0 && recipe.ByproductChance > 0f)
            {
                int byIdx = recipe.ResolvedByproductIndex;
                if (byIdx != 0 && (_byproductCount == 0 || _byproductItemIndex == byIdx)
                    && _byproductCount + recipe.ByproductCount <= MaxByproductBuffer)
                {
                    if (UnityEngine.Random.value <= recipe.ByproductChance)
                    {
                        _byproductItemIndex = byIdx;
                        _byproductCount += recipe.ByproductCount;
                    }
                }
            }

            if (!CanProcessNextBatch)
            {
                // 整批原料全部加工完成时，启动顺序出料流水线
                if (machineKind == ProcessorMachineKind.ElectricArcFurnace && _moltenCount > 0)
                {
                    StartFurnaceCastSequence();
                }
                else if (machineKind == ProcessorMachineKind.OreWasher && _moltenCount > 0)
                {
                    StartWasherDischargeSequence();
                }
                else if (machineKind == ProcessorMachineKind.ChemicalElectrolyzer && _moltenCount > 0)
                {
                    StartElectrolyzerHarvestSequence();
                }
                PowerGridManager.RecalculatePowerGrid(0f);
            }
        }

        private void StartWasherDischargeSequence()
        {
            if (_moltenCount <= 0 || _moltenItemIndex == 0)
            {
                return;
            }
            _washerPendingTotal = _moltenCount;
            _washerPendingVisualSteps = Mathf.Clamp(_washerPendingTotal, 1, 6);
            _washerPendingVisualDone = 0;
            _washerPendingTransferred = 0;
            _washerScrapeTriggeredThisStep = false;
            _washerStage = WasherDischargeStage.Separating;
            _washerStageTimer = 0f;
        }

        private void StartElectrolyzerHarvestSequence()
        {
            if (_moltenCount <= 0 || _moltenItemIndex == 0)
            {
                return;
            }
            _elecPendingTotal = _moltenCount;
            _elecPendingVisualSteps = Mathf.Clamp(_elecPendingTotal, 1, 6);
            _elecPendingVisualDone = 0;
            _elecPendingTransferred = 0;
            _elecStripTriggeredThisStep = false;
            _elecStage = ElectrolyzerHarvestStage.LiftingCathodes;
            _elecStageTimer = 0f;
        }

        private void StartFurnaceCastSequence()
        {
            if (_moltenCount <= 0 || _moltenItemIndex == 0)
            {
                return;
            }
            _lastPouredItemIndex = _moltenItemIndex;
            _pendingCutTotal = _moltenCount;
            _pendingCutVisualSteps = Mathf.Clamp(_pendingCutTotal, 1, 6);
            _pendingCutVisualDone = 0;
            _pendingCutTransferred = 0;
            _cutTriggeredThisStep = false;
            _castStage = FurnaceCastStage.Pouring;
            _castStageTimer = 0f;
        }


        // =========================================================================
        // 可组合自动化物流端口绑定（房主权威 + 零物品硬编码 + 支持主/副产物交替提取）
        // =========================================================================

        private void BindAutomationPorts()
        {
            AutomationPortNode[] ports = GetComponentsInChildren<AutomationPortNode>(true);
            if (ports == null || ports.Length == 0)
            {
                return;
            }

            IItemPortHandler inputHandler = new DelegateItemPortHandler(
                CanAcceptAutomationInput,
                TryPushAutomationInput,
                null,
                null);
            IItemPortHandler outputHandler = new DelegateItemPortHandler(
                null,
                null,
                PeekAutomationOutput,
                TryPullAutomationOutput);

            for (int i = 0; i < ports.Length; i++)
            {
                AutomationPortNode port = ports[i];
                if (port == null)
                {
                    continue;
                }
                if (port.AcceptsInput && _inputPort == null)
                {
                    _inputPort = port;
                    port.BindAndActivate(this, inputHandler);
                }
                else if (port.ProvidesOutput && _outputPort == null)
                {
                    _outputPort = port;
                    port.BindAndActivate(this, outputHandler);
                }
            }
        }

        private void UnbindAutomationPorts()
        {
            if (_inputPort != null)
            {
                _inputPort.Deactivate();
                _inputPort = null;
            }
            if (_outputPort != null)
            {
                _outputPort.Deactivate();
                _outputPort = null;
            }
        }

        private bool CanAcceptAutomationInput(int itemIndex)
        {
            if (!_isPlaced || itemIndex == 0)
            {
                return false;
            }
            if (TotalQueuedInputCount >= MaxInputQueue)
            {
                return false;
            }
            Item_Base item = ItemManager.GetItemByIndex(itemIndex);
            if (item == null || OreProcessingRecipes.FindRecipe(machineKind, item) == null)
            {
                return false;
            }
            int activeItem = EffectiveQueuedInputItemIndex;
            if (TotalQueuedInputCount > 0 && activeItem != 0 && activeItem != itemIndex)
            {
                return false;
            }
            return true;
        }

        private int TryPushAutomationInput(int itemIndex, int maxCount)
        {
            if (!RaftGameFacade.IsHost || maxCount <= 0 || !CanAcceptAutomationInput(itemIndex))
            {
                return 0;
            }
            int space = MaxInputQueue - TotalQueuedInputCount;
            if (space <= 0)
            {
                return 0;
            }
            int add = Mathf.Min(space, maxCount);
            _inputItemIndex = itemIndex;
            _inputCount += add;
            PowerGridManager.RecalculatePowerGrid(0f);
            IndustrialNetworkSync.BroadcastMachineState(this);
            return add;
        }

        private bool CanExtractFromOutputStage()
        {
            if (!_isPlaced)
            {
                return false;
            }
            // 电弧炉、洗矿机、电解槽若正在顺序出料动画中，等待出料完毕后再滑出到传送带
            if (machineKind == ProcessorMachineKind.ElectricArcFurnace && _castStage != FurnaceCastStage.Idle)
            {
                return false;
            }
            if (machineKind == ProcessorMachineKind.OreWasher && _washerStage != WasherDischargeStage.Idle)
            {
                return false;
            }
            if (machineKind == ProcessorMachineKind.ChemicalElectrolyzer && _elecStage != ElectrolyzerHarvestStage.Idle)
            {
                return false;
            }
            return true;
        }

        private int PeekAutomationOutput(int filterItemIndex)
        {
            if (!CanExtractFromOutputStage())
            {
                return 0;
            }
            bool hasMain = _outputCount > 0 && _outputItemIndex != 0;
            bool hasByproduct = _byproductCount > 0 && _byproductItemIndex != 0;
            if (!hasMain && !hasByproduct)
            {
                return 0;
            }

            if (filterItemIndex != 0)
            {
                if (hasMain && _outputItemIndex == filterItemIndex)
                {
                    return _outputItemIndex;
                }
                if (hasByproduct && _byproductItemIndex == filterItemIndex)
                {
                    return _byproductItemIndex;
                }
                return 0;
            }

            if (hasMain && hasByproduct)
            {
                return _preferByproductAutoExtract ? _byproductItemIndex : _outputItemIndex;
            }
            return hasMain ? _outputItemIndex : _byproductItemIndex;
        }

        private bool TryPullAutomationOutput(int filterItemIndex, out int itemIndex, out int count)
        {
            itemIndex = 0;
            count = 0;
            if (!RaftGameFacade.IsHost || !CanExtractFromOutputStage())
            {
                return false;
            }

            bool hasMain = _outputCount > 0 && _outputItemIndex != 0;
            bool hasByproduct = _byproductCount > 0 && _byproductItemIndex != 0;
            if (!hasMain && !hasByproduct)
            {
                return false;
            }

            bool pullByproduct;
            if (filterItemIndex != 0)
            {
                if (hasMain && _outputItemIndex == filterItemIndex)
                {
                    pullByproduct = false;
                }
                else if (hasByproduct && _byproductItemIndex == filterItemIndex)
                {
                    pullByproduct = true;
                }
                else
                {
                    return false;
                }
            }
            else if (hasMain && hasByproduct)
            {
                pullByproduct = _preferByproductAutoExtract;
                _preferByproductAutoExtract = !_preferByproductAutoExtract;
            }
            else
            {
                pullByproduct = hasByproduct;
            }

            if (pullByproduct)
            {
                itemIndex = _byproductItemIndex;
                count = 1;
                _byproductCount--;
                if (_byproductCount <= 0)
                {
                    _byproductCount = 0;
                    _byproductItemIndex = 0;
                }
            }
            else
            {
                itemIndex = _outputItemIndex;
                count = 1;
                _outputCount--;
                if (_outputCount <= 0)
                {
                    _outputCount = 0;
                    _outputItemIndex = 0;
                }
            }

            if (machineKind == ProcessorMachineKind.ElectricArcFurnace && HasConnectedOutputConveyor)
            {
                TriggerConveyorOutputSlide(itemIndex);
            }
            PowerGridManager.RecalculatePowerGrid(0f);
            IndustrialNetworkSync.BroadcastMachineState(this);
            return true;
        }

        public void TriggerConveyorOutputSlide(int itemIndex)
        {
            _slidingOutputItemIndex = itemIndex;
            _conveyorSlideTimer = ConveyorSlideDuration;
        }
    }
}
