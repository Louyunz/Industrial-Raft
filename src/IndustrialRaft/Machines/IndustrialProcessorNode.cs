using System;
using System.Collections.Generic;
using IndustrialRaft.Core;
using IndustrialRaft.Systems;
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
    public class IndustrialProcessorNode : MonoBehaviour, IRaycastable, IStatefulMachine, IControllableMachine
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

        /// <summary>
        /// 自动化物流预留状态：当外部传送带/分拣器吸附到右侧出料口时由物流节点置为 true。
        /// </summary>
        public bool HasConnectedOutputConveyor;

        /// <summary>
        /// 标准化自动化接口本地坐标（统一传送带内宽 0.64m / 净高 0.52m / 基准面 Y=0.65m）。
        /// </summary>
        public Vector3 AutoInletLocalPosition
        {
            get
            {
                if (machineKind == ProcessorMachineKind.OreWasher)
                {
                    return new Vector3(-2.10f, IndustrialItemVisuals.StandardConveyorSurfaceY, 0.20f);
                }
                if (machineKind == ProcessorMachineKind.ChemicalElectrolyzer)
                {
                    return new Vector3(-2.10f, IndustrialItemVisuals.StandardConveyorSurfaceY, 0.18f);
                }
                if (machineKind == ProcessorMachineKind.OreCrusher)
                {
                    return new Vector3(-1.98f, IndustrialItemVisuals.StandardConveyorSurfaceY, -0.08f);
                }
                return new Vector3(-1.94f, 1.78f, -0.30f);
            }
        }

        public Vector3 AutoOutletLocalPosition
        {
            get
            {
                if (machineKind == ProcessorMachineKind.OreWasher)
                {
                    return new Vector3(2.10f, IndustrialItemVisuals.StandardConveyorSurfaceY, 1.05f);
                }
                if (machineKind == ProcessorMachineKind.ChemicalElectrolyzer)
                {
                    return new Vector3(2.10f, IndustrialItemVisuals.StandardConveyorSurfaceY, 1.08f);
                }
                if (machineKind == ProcessorMachineKind.OreCrusher)
                {
                    return new Vector3(1.98f, IndustrialItemVisuals.StandardConveyorSurfaceY, -0.16f);
                }
                return new Vector3(1.94f, IndustrialItemVisuals.StandardConveyorSurfaceY, 0.88f);
            }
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

        private void ApplyVisuals(float dt)
        {
            bool active = IsActivelyProcessing;
            OreProcessingRecipe currentRecipe = active ? ActiveRecipe : null;
            bool impendingExplosion = active && currentRecipe != null && currentRecipe.ExplodesOnProcess;

            // 0. 喷炉爆沸前剧烈震颤
            if (_visualRoot != null)
            {
                if (impendingExplosion)
                {
                    float amp = Mathf.Lerp(0.012f, 0.085f, ProgressRatio);
                    _visualRoot.localPosition = new Vector3(
                        UnityEngine.Random.Range(-amp, amp),
                        UnityEngine.Random.Range(0f, amp * 0.8f),
                        UnityEngine.Random.Range(-amp, amp));
                }
                else if (_visualRoot.localPosition.sqrMagnitude > 0.00001f)
                {
                    _visualRoot.localPosition = Vector3.zero;
                }
            }

            // 1. 粉碎机双滚筒反向旋转动画
            if (active && dt > 0f)
            {
                if (rollerPivotA != null)
                {
                    rollerPivotA.Rotate(Vector3.right, 220f * dt, Space.Self);
                }
                if (rollerPivotB != null)
                {
                    rollerPivotB.Rotate(Vector3.right, -220f * dt, Space.Self);
                }
            }

            // 2. 状态指示灯
            if (_statusLedMat != null)
            {
                Color ledCol;
                Color emisCol;
                if (_isGridTripped || impendingExplosion)
                {
                    float flash = Mathf.PingPong(Time.time * (impendingExplosion ? 18f : 6f), 1f) > 0.45f ? 1f : 0.15f;
                    ledCol = new Color(1.0f, 0.12f, 0.05f, 1f);
                    emisCol = ledCol * (2.2f * flash);
                }
                else if (active)
                {
                    ledCol = new Color(0.14f, 0.96f, 0.65f, 1f);
                    emisCol = ledCol * 1.25f;
                }
                else if (_isGridPowered)
                {
                    ledCol = HasOutputReady
                        ? new Color(0.22f, 0.78f, 1.0f, 1f)
                        : new Color(0.95f, 0.72f, 0.18f, 1f);
                    emisCol = ledCol * 0.65f;
                }
                else
                {
                    ledCol = new Color(0.55f, 0.14f, 0.14f, 1f);
                    emisCol = ledCol * 0.25f;
                }
                SetMatColor(_statusLedMat, ledCol, emisCol);
            }

            // 3. 电弧炉熔池 / 洗矿水窗 / 电解槽反应腔发光与闪烁灯光
            if (_chamberGlowMat != null)
            {
                if (impendingExplosion)
                {
                    float strobe = Mathf.PingPong(Time.time * 28f, 1f);
                    Color baseCol = Color.Lerp(new Color(1.0f, 0.20f, 0.04f, 1f), new Color(1.0f, 0.96f, 0.78f, 1f), strobe);
                    SetMatColor(_chamberGlowMat, baseCol, baseCol * (3.2f + ProgressRatio * 2.5f));
                }
                else if (active)
                {
                    float pulse = 0.85f + 0.30f * Mathf.Sin(Time.time * 18f);
                    Color baseCol;
                    if (machineKind == ProcessorMachineKind.ElectricArcFurnace)
                    {
                        baseCol = new Color(1.0f, 0.48f, 0.10f, 1f);
                    }
                    else if (machineKind == ProcessorMachineKind.ChemicalElectrolyzer)
                    {
                        baseCol = new Color(0.62f, 0.34f, 1.00f, 1f);
                    }
                    else
                    {
                        baseCol = new Color(0.18f, 0.85f, 0.95f, 1f);
                    }
                    SetMatColor(_chamberGlowMat, baseCol, baseCol * (1.8f * pulse));
                }
                else
                {
                    Color idleCol = new Color(0.16f, 0.14f, 0.14f, 1f);
                    SetMatColor(_chamberGlowMat, idleCol, Color.black);
                }
            }

            if (workLight != null)
            {
                if (workLight.gameObject.activeSelf != active)
                {
                    workLight.gameObject.SetActive(active);
                }
                workLight.enabled = active;
                if (impendingExplosion)
                {
                    workLight.intensity = 3.2f + 2.4f * Mathf.PingPong(Time.time * 26f, 1f);
                }
                else
                {
                    workLight.intensity = active
                        ? (1.4f + 0.35f * Mathf.Sin(Time.time * 22f))
                        : 0f;
                }
            }

            // 4. 5 格加工进度条
            if (_progressBarMats != null && _progressBarMats.Length > 0)
            {
                float ratio = active ? ProgressRatio : (HasOutputReady ? 1f : 0f);
                int litCount = Mathf.RoundToInt(ratio * _progressBarMats.Length);
                for (int i = 0; i < _progressBarMats.Length; i++)
                {
                    Material barMat = _progressBarMats[i];
                    if (barMat == null) continue;
                    if (i < litCount)
                    {
                        Color col = HasOutputReady && !active
                            ? new Color(0.18f, 0.85f, 1.0f, 1f)
                            : new Color(0.20f, 0.96f, 0.52f, 1f);
                        SetMatColor(barMat, col, col * 1.1f);
                    }
                    else
                    {
                        SetMatColor(barMat, new Color(0.14f, 0.16f, 0.18f, 1f), Color.black);
                    }
                }
            }

            // 5. 工业电弧炉 / 工业洗矿磁选机 / 工业化学电解槽 / 工业粉碎机专属机械联动
            if (machineKind == ProcessorMachineKind.ElectricArcFurnace)
            {
                ApplyElectricArcFurnaceVisuals(dt, active, impendingExplosion);
            }
            else if (machineKind == ProcessorMachineKind.OreWasher)
            {
                ApplyOreWasherVisuals(dt, active);
            }
            else if (machineKind == ProcessorMachineKind.ChemicalElectrolyzer)
            {
                ApplyChemicalElectrolyzerVisuals(dt, active);
            }
            else if (machineKind == ProcessorMachineKind.OreCrusher)
            {
                ApplyOreCrusherVisuals(dt, active);
            }
        }

        private float _crusherJawPhase;

        // 通用出料滚筒队列推进动画状态（所有 4 台加工设备共享：已有产物先向出口平推，新增产物再逐个滚上传送带）
        private Vector3[] _stagingRestPositions;
        private Vector3 _stagingEntryPosition;
        private bool _stagingLayoutCached;
        private int _stagedTrackedOutputCount = -1;
        private int _stagedVisibleCount;
        private int _stagedPendingArrivals;
        private float _stagedShiftProgress;
        private const float StagingShiftDuration = 0.48f;

        private void UpdateStagingConveyorVisuals(MeshRenderer[] slots, float dt, float newestHeat)
        {
            if (slots == null || slots.Length == 0)
            {
                return;
            }

            // 首次缓存各暂存槽静止本地坐标与内侧出料口起点（从 slot[0] 向内反推 1.15 个槽距）
            if (!_stagingLayoutCached || _stagingRestPositions == null || _stagingRestPositions.Length != slots.Length)
            {
                _stagingRestPositions = new Vector3[slots.Length];
                for (int i = 0; i < slots.Length; i++)
                {
                    _stagingRestPositions[i] = slots[i] != null ? slots[i].transform.localPosition : Vector3.zero;
                }
                Vector3 step = slots.Length >= 2
                    ? (_stagingRestPositions[1] - _stagingRestPositions[0])
                    : new Vector3(0.24f, 0f, 0f);
                _stagingEntryPosition = _stagingRestPositions[0] - step * 1.15f;
                _stagingLayoutCached = true;
            }

            int actualCount = (_outputItemIndex != 0 && _outputCount > 0) ? _outputCount : 0;

            // 1. 同步目标成品数量：首次/读档直接对齐，运行时新增则逐个入队平推
            if (_stagedTrackedOutputCount < 0)
            {
                _stagedTrackedOutputCount = actualCount;
                _stagedVisibleCount = Mathf.Min(actualCount, slots.Length);
                _stagedPendingArrivals = 0;
                _stagedShiftProgress = 0f;
            }
            else if (actualCount == 0)
            {
                _stagedTrackedOutputCount = 0;
                _stagedVisibleCount = 0;
                _stagedPendingArrivals = 0;
                _stagedShiftProgress = 0f;
            }
            else if (actualCount > _stagedTrackedOutputCount)
            {
                int added = actualCount - _stagedTrackedOutputCount;
                _stagedTrackedOutputCount = actualCount;
                int maxNewOnBelt = Mathf.Max(0, slots.Length - _stagedVisibleCount);
                _stagedPendingArrivals = Mathf.Min(_stagedPendingArrivals + added, maxNewOnBelt);
            }
            else if (actualCount < _stagedTrackedOutputCount)
            {
                _stagedTrackedOutputCount = actualCount;
                int targetTotal = Mathf.Min(actualCount, slots.Length);
                if (_stagedVisibleCount + _stagedPendingArrivals > targetTotal)
                {
                    int excess = (_stagedVisibleCount + _stagedPendingArrivals) - targetTotal;
                    int trimPending = Mathf.Min(_stagedPendingArrivals, excess);
                    _stagedPendingArrivals -= trimPending;
                    excess -= trimPending;
                    if (excess > 0)
                    {
                        _stagedVisibleCount = Mathf.Max(0, _stagedVisibleCount - excess);
                    }
                    if (_stagedPendingArrivals == 0)
                    {
                        _stagedShiftProgress = 0f;
                    }
                }
            }

            // 2. 推进单件出料动画：已有产物先向出口移动（0..0.72），随后新产物从落料口滑上 slot[0]（0.22..1.0）
            if (_stagedPendingArrivals > 0 && dt > 0f)
            {
                _stagedShiftProgress += dt / StagingShiftDuration;
                while (_stagedShiftProgress >= 1f && _stagedPendingArrivals > 0)
                {
                    _stagedShiftProgress -= 1f;
                    _stagedVisibleCount = Mathf.Min(slots.Length, _stagedVisibleCount + 1);
                    _stagedPendingArrivals--;
                }
                if (_stagedPendingArrivals <= 0)
                {
                    _stagedShiftProgress = 0f;
                }
            }

            // 3. 刷新每个槽位的模型、位置与余温
            bool isShifting = _stagedPendingArrivals > 0 && actualCount > 0;
            if (!isShifting)
            {
                for (int i = 0; i < slots.Length; i++)
                {
                    MeshRenderer slot = slots[i];
                    if (slot == null) continue;
                    slot.transform.localPosition = _stagingRestPositions[i];
                    int slotItem = (i < _stagedVisibleCount) ? _outputItemIndex : 0;
                    float heat = (i == 0 && slotItem != 0) ? newestHeat : 0f;
                    IndustrialItemVisuals.ApplyItemToSlot(slot, slotItem, heat);
                }
                return;
            }

            float u = Mathf.Clamp01(_stagedShiftProgress);
            // 已有产物领先启动向出口滑动；若传送带原本为空，新产物直接从落料口滑出
            float tExisting = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(u / 0.72f));
            float tNew = (_stagedVisibleCount == 0)
                ? Mathf.SmoothStep(0f, 1f, u)
                : Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((u - 0.22f) / 0.78f));
            bool showNew = (_stagedVisibleCount == 0) || (u >= 0.16f);

            // slot[0] 负责承载新出炉/新落料的产品，从 _stagingEntryPosition 平滑滚向 _stagingRestPositions[0]
            if (slots[0] != null)
            {
                slots[0].transform.localPosition = Vector3.Lerp(_stagingEntryPosition, _stagingRestPositions[0], tNew);
                IndustrialItemVisuals.ApplyItemToSlot(slots[0], showNew ? _outputItemIndex : 0, showNew ? newestHeat : 0f);
            }

            // slot[k+1] 承载原本停在 pos[k] 的已有产物，先向前（出口方向）平推至 pos[k+1]
            int movingExisting = Mathf.Min(_stagedVisibleCount, slots.Length - 1);
            for (int k = 0; k < movingExisting; k++)
            {
                int slotIdx = k + 1;
                MeshRenderer slot = slots[slotIdx];
                if (slot == null) continue;
                slot.transform.localPosition = Vector3.Lerp(_stagingRestPositions[k], _stagingRestPositions[slotIdx], tExisting);
                IndustrialItemVisuals.ApplyItemToSlot(slot, _outputItemIndex, 0f);
            }

            for (int i = movingExisting + 1; i < slots.Length; i++)
            {
                MeshRenderer slot = slots[i];
                if (slot == null) continue;
                slot.transform.localPosition = _stagingRestPositions[i];
                IndustrialItemVisuals.ApplyItemToSlot(slot, 0, 0f);
            }
        }

        private void ApplyOreCrusherVisuals(float dt, bool active)
        {
            bool isCrushing = active && _crusherChamberCount > 0;
            bool isFeeding = active && _crusherTransitCount > 0;

            // 1. 仅当矿石实际进入破碎腔（isCrushing）时全速运转并摆动动颚；仅上料爬坡时电机低速预转、动颚不空摆
            if (isCrushing)
            {
                float flywheelSpeed = 420f; // deg/s
                if (crusherFlywheelPivot != null)
                {
                    crusherFlywheelPivot.Rotate(Vector3.forward, flywheelSpeed * dt, Space.Self);
                }
                if (crusherRearSheavePivot != null)
                {
                    crusherRearSheavePivot.Rotate(Vector3.forward, flywheelSpeed * dt, Space.Self);
                }
                if (crusherMotorPulleyPivot != null)
                {
                    crusherMotorPulleyPivot.Rotate(Vector3.forward, flywheelSpeed * 2.85f * dt, Space.Self);
                }
                if (crusherMovingJawPivot != null)
                {
                    _crusherJawPhase += dt * 15.0f;
                    float swingDeg = Mathf.Sin(_crusherJawPhase) * 5.2f;
                    crusherMovingJawPivot.localRotation = Quaternion.Euler(0f, 0f, swingDeg);
                }
            }
            else
            {
                if (isFeeding)
                {
                    float idleSpin = 90f;
                    if (crusherFlywheelPivot != null) crusherFlywheelPivot.Rotate(Vector3.forward, idleSpin * dt, Space.Self);
                    if (crusherRearSheavePivot != null) crusherRearSheavePivot.Rotate(Vector3.forward, idleSpin * dt, Space.Self);
                    if (crusherMotorPulleyPivot != null) crusherMotorPulleyPivot.Rotate(Vector3.forward, idleSpin * 2.85f * dt, Space.Self);
                }
                if (crusherMovingJawPivot != null)
                {
                    crusherMovingJawPivot.localRotation = Quaternion.Slerp(
                        crusherMovingJawPivot.localRotation,
                        Quaternion.identity,
                        Mathf.Clamp01(dt * 8f));
                }
            }

            // 2. 破碎腔扬尘粒子：仅当破碎腔内有矿石正在破碎时开启
            if (crusherDustPS != null)
            {
                if (isCrushing)
                {
                    if (!crusherDustPS.gameObject.activeSelf) crusherDustPS.gameObject.SetActive(true);
                    ParticleSystem.EmissionModule em = crusherDustPS.emission;
                    em.enabled = true;
                    if (!crusherDustPS.isPlaying) crusherDustPS.Play();
                }
                else if (crusherDustPS.isPlaying)
                {
                    crusherDustPS.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                }
            }

            // 3. 进料口临时存储槽：仅反映临时进料仓（_inputCount）中剩余待上料的矿石
            if (crusherInputSlotRenderer != null)
            {
                IndustrialItemVisuals.ApplyItemToSlot(
                    crusherInputSlotRenderer,
                    (_inputCount > 0 && _inputItemIndex != 0) ? _inputItemIndex : 0,
                    0f);
            }

            // 4. 倾斜振动给料机传送槽：严格与 _crusherTransitCount / _crusherTransitProgress 绑定（绝不凭空循环刷矿）
            if (crusherFeedTravelRenderers != null && crusherFeedTravelRenderers.Length > 0)
            {
                bool showTransit = _crusherTransitCount > 0 && _crusherTransitItemIndex != 0;
                for (int f = 0; f < crusherFeedTravelRenderers.Length; f++)
                {
                    MeshRenderer slot = crusherFeedTravelRenderers[f];
                    if (slot == null) continue;
                    if (f > 0 || !showTransit)
                    {
                        IndustrialItemVisuals.ApplyItemToSlot(slot, 0, 0f);
                        continue;
                    }

                    float u = Mathf.Clamp01(_crusherTransitProgress);
                    Vector3 pos;
                    float scale = 1.0f;
                    if (u < 0.78f)
                    {
                        // 沿 34° 倾斜振动给料槽爬坡（Unity X: -1.82 -> -0.52, Y: 0.65 -> 1.48, Z: -0.08）
                        float t = u / 0.78f;
                        float vibeY = active ? (Mathf.Abs(Mathf.Sin(u * 26f * Mathf.PI)) * 0.018f) : 0f;
                        float vibeZ = active ? (Mathf.Sin(u * 13f * Mathf.PI) * 0.022f) : 0f;
                        pos = new Vector3(
                            Mathf.Lerp(-1.82f, -0.52f, t),
                            Mathf.Lerp(IndustrialItemVisuals.StandardConveyorSurfaceY, 1.48f, t) + vibeY,
                            -0.08f + vibeZ);
                        if (u < 0.08f)
                        {
                            scale = Mathf.Lerp(0.45f, 1.0f, u / 0.08f);
                        }
                        slot.transform.localRotation = Quaternion.Euler(
                            t * 140f,
                            t * 90f,
                            -34f + (active ? Mathf.Sin(u * 30f) * 7f : 0f));
                    }
                    else
                    {
                        // 越过上唇沿抛物线坠落进颚破破碎腔（Unity X: -0.52 -> -0.22, Z: -0.08 -> -0.15）
                        float p = (u - 0.78f) / 0.22f;
                        float arcY = 1.48f + 0.14f * Mathf.Sin(p * Mathf.PI) - 0.34f * p * p;
                        pos = new Vector3(
                            Mathf.Lerp(-0.52f, -0.22f, p),
                            arcY,
                            Mathf.Lerp(-0.08f, -0.15f, p));
                        scale = Mathf.Lerp(1.0f, 0.80f, p * p);
                        slot.transform.localRotation = Quaternion.Euler(
                            140f + p * 200f,
                            90f + p * 110f,
                            -34f - p * 150f);
                    }

                    slot.transform.localPosition = pos;
                    slot.transform.localScale = Vector3.one * scale;
                    IndustrialItemVisuals.ApplyItemToSlot(slot, _crusherTransitItemIndex, 0f);
                }
            }

            // 5. 颚破破碎腔内部待碎矿石：仅当 _crusherChamberCount > 0 时显示，并随破碎进度由整块逐步碎裂缩小
            if (crusherChamberOreRenderers != null && crusherChamberOreRenderers.Length > 0)
            {
                bool showChamberOre = _crusherChamberCount > 0 && _crusherChamberItemIndex != 0;
                float prog = ProgressRatio;
                float jawSin = isCrushing ? Mathf.Sin(_crusherJawPhase) : 0f;
                float squeeze01 = Mathf.Clamp01(jawSin);
                for (int c = 0; c < crusherChamberOreRenderers.Length; c++)
                {
                    MeshRenderer slot = crusherChamberOreRenderers[c];
                    if (slot == null) continue;

                    bool slotVisible = false;
                    float baseScale = 1.0f;
                    if (showChamberOre)
                    {
                        if (prog < 0.35f)
                        {
                            // 刚落入料斗：1 块完整原矿位于中心受压
                            slotVisible = (c == 1);
                            baseScale = 1.04f;
                        }
                        else if (prog < 0.70f)
                        {
                            // 破碎中段：裂解为 2 块中等碎矿翻滚挤压
                            slotVisible = (c == 0 || c == 2);
                            baseScale = 0.78f;
                        }
                        else
                        {
                            // 破碎尾声：碎成 3 块细小碎石并向下沉降排出
                            slotVisible = true;
                            float tailT = Mathf.Clamp01((prog - 0.70f) / 0.30f);
                            baseScale = Mathf.Lerp(0.64f, 0.42f, tailT);
                        }
                    }

                    if (!slotVisible)
                    {
                        IndustrialItemVisuals.ApplyItemToSlot(slot, 0, 0f);
                        continue;
                    }

                    float phaseOffset = c * 1.15f;
                    float baseZ = -0.32f + c * 0.16f;
                    float sinkY = Mathf.Lerp(0f, -0.14f, prog);
                    float baseY = ((c == 1) ? 1.40f : 1.32f) + sinkY;
                    float joltY = isCrushing ? (Mathf.Abs(Mathf.Sin(_crusherJawPhase + phaseOffset)) * 0.06f) : 0f;
                    float shiftX = isCrushing ? (-0.21f - squeeze01 * 0.045f + Mathf.Sin(_crusherJawPhase * 0.5f + phaseOffset) * 0.015f) : -0.21f;
                    float shiftZ = baseZ + (isCrushing ? Mathf.Cos(_crusherJawPhase * 0.7f + phaseOffset) * 0.025f : 0f);

                    slot.transform.localPosition = new Vector3(shiftX, baseY + joltY, shiftZ);
                    float sx = baseScale * (1f - squeeze01 * 0.16f);
                    float syz = baseScale * (1f + squeeze01 * 0.07f);
                    slot.transform.localScale = new Vector3(sx, syz, syz);
                    if (isCrushing)
                    {
                        float tumble = _crusherJawPhase * 28f + c * 110f;
                        slot.transform.localRotation = Quaternion.Euler(tumble * 0.8f, tumble * 1.1f, tumble * 0.6f);
                    }
                    IndustrialItemVisuals.ApplyItemToSlot(slot, _crusherChamberItemIndex, 0f);
                }
            }

            // 6. 左侧 9 滚筒出料暂存台队列推进动画（已有矿粉先向出口平推，新增矿粉逐个滚上传送带）
            UpdateStagingConveyorVisuals(crusherStagingSlotRenderers, dt, 0f);
        }

        // =========================================================================
        // 自动化物流预留接口（供后续传送带/漏斗/分拣器调用）
        // =========================================================================

        public bool TryInsertFromAutomation(int itemIndex, int count)
        {
            if (!_isPlaced || itemIndex == 0 || count <= 0)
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
            int space = MaxInputQueue - TotalQueuedInputCount;
            if (space <= 0)
            {
                return false;
            }
            int add = Mathf.Min(space, count);
            _inputItemIndex = itemIndex;
            _inputCount += add;
            PowerGridManager.RecalculatePowerGrid(0f);
            return true;
        }

        public bool TryExtractForAutomation(out int itemIndex, out int count)
        {
            itemIndex = 0;
            count = 0;
            if (!_isPlaced || _outputCount <= 0 || _outputItemIndex == 0)
            {
                return false;
            }
            // 电弧炉或洗矿机若正在顺序出料动画中，等待出料完毕后再滑出到传送带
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
            itemIndex = _outputItemIndex;
            count = 1;
            _outputCount--;
            if (_outputCount <= 0)
            {
                _outputCount = 0;
                _outputItemIndex = 0;
            }
            if (machineKind == ProcessorMachineKind.ElectricArcFurnace && HasConnectedOutputConveyor)
            {
                TriggerConveyorOutputSlide(itemIndex);
            }
            PowerGridManager.RecalculatePowerGrid(0f);
            return true;
        }

        public void TriggerConveyorOutputSlide(int itemIndex)
        {
            _slidingOutputItemIndex = itemIndex;
            _conveyorSlideTimer = ConveyorSlideDuration;
        }

        private void ApplyOreWasherVisuals(float dt, bool active)
        {
            // 容错：若读档后发现机内有未排出的洗选精矿且已无待加工原料，自动启动顺序出料流程
            if (_washerStage == WasherDischargeStage.Idle && _moltenCount > 0 && !CanProcessNextBatch)
            {
                StartWasherDischargeSequence();
            }

            // 1. 调浆搅拌桨与湿式永磁转鼓旋转联动
            bool drumSpinning = active || _washerStage == WasherDischargeStage.Separating;
            if (dt > 0f)
            {
                if (washerAgitatorPivot != null && active)
                {
                    washerAgitatorPivot.Rotate(Vector3.up, 340f * dt, Space.Self);
                }
                if (washerDrumPivot != null && drumSpinning)
                {
                    float rpmDeg = (_washerStage == WasherDischargeStage.Separating) ? 150f : 95f;
                    washerDrumPivot.Rotate(Vector3.right, rpmDeg * dt, Space.Self);
                }
            }

            // 2. 高压喷淋水花粒子（克隆自原版 Sprinkler/MotorWheel ParticleSystem，World 空间模拟）
            if (washerSteamPS != null)
            {
                if (drumSpinning)
                {
                    if (!washerSteamPS.gameObject.activeSelf)
                    {
                        washerSteamPS.gameObject.SetActive(true);
                    }
                    var emis = washerSteamPS.emission;
                    emis.enabled = true;
                    if (!washerSteamPS.isPlaying)
                    {
                        washerSteamPS.Play(true);
                    }
                }
                else if (washerSteamPS.isPlaying)
                {
                    washerSteamPS.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                }
            }

            // 3. 调浆筒液面视觉状态
            if (_washerMixSlurryMat != null)
            {
                if (active)
                {
                    float pulse = 0.85f + 0.25f * Mathf.Sin(Time.time * 12f);
                    Color c = new Color(0.16f, 0.56f, 0.62f, 1f);
                    SetMatColor(_washerMixSlurryMat, c, c * (0.45f * pulse));
                }
                else
                {
                    SetMatColor(_washerMixSlurryMat, new Color(0.12f, 0.30f, 0.34f, 1f), Color.black);
                }
            }

            // 4. 顺序出料 3 阶段状态机：Separating -> Dewatering -> ScrapingToRollers -> Idle
            if (dt > 0f && _washerStage != WasherDischargeStage.Idle)
            {
                _washerStageTimer += dt;
                if (_washerStage == WasherDischargeStage.Separating)
                {
                    if (_washerStageTimer >= WasherSeparateDuration)
                    {
                        _washerStage = WasherDischargeStage.Dewatering;
                        _washerStageTimer = 0f;
                    }
                }
                else if (_washerStage == WasherDischargeStage.Dewatering)
                {
                    if (_washerStageTimer >= WasherDewaterDuration)
                    {
                        _washerStage = WasherDischargeStage.ScrapingToRollers;
                        _washerStageTimer = 0f;
                        _washerScrapeTriggeredThisStep = false;
                    }
                }
                else if (_washerStage == WasherDischargeStage.ScrapingToRollers)
                {
                    float stepRatio = _washerStageTimer / WasherScrapeStepDuration;
                    if (stepRatio >= 0.65f && !_washerScrapeTriggeredThisStep)
                    {
                        _washerScrapeTriggeredThisStep = true;
                        int stepIdx = _washerPendingVisualDone + 1;
                        int targetTransferred = (stepIdx >= _washerPendingVisualSteps)
                            ? _washerPendingTotal
                            : Mathf.CeilToInt((float)_washerPendingTotal * stepIdx / _washerPendingVisualSteps);
                        int delta = Mathf.Clamp(targetTransferred - _washerPendingTransferred, 0, _moltenCount);
                        if (delta > 0 && _moltenItemIndex != 0)
                        {
                            _outputItemIndex = _moltenItemIndex;
                            _outputCount = Mathf.Min(MaxOutputBuffer, _outputCount + delta);
                            _moltenCount -= delta;
                            _washerPendingTransferred += delta;
                        }
                    }

                    if (_washerStageTimer >= WasherScrapeStepDuration)
                    {
                        _washerPendingVisualDone++;
                        _washerStageTimer = 0f;
                        _washerScrapeTriggeredThisStep = false;
                        if (_washerPendingVisualDone >= _washerPendingVisualSteps || _moltenCount <= 0)
                        {
                            if (_moltenCount > 0 && _moltenItemIndex != 0)
                            {
                                _outputItemIndex = _moltenItemIndex;
                                _outputCount = Mathf.Min(MaxOutputBuffer, _outputCount + _moltenCount);
                            }
                            _moltenCount = 0;
                            _moltenItemIndex = 0;
                            _washerStage = WasherDischargeStage.Idle;
                            _washerStageTimer = 0f;
                        }
                    }
                }
            }

            // 5. 精矿斜槽液流、脱水池液位与往复刮板位置同步
            bool showStream = (_washerStage == WasherDischargeStage.Separating);
            if (washerSlurryStreamRenderer != null && washerSlurryStreamRenderer.gameObject.activeSelf != showStream)
            {
                washerSlurryStreamRenderer.gameObject.SetActive(showStream);
            }
            if (showStream && _washerSlurryStreamMat != null)
            {
                float flowPulse = 0.85f + 0.30f * Mathf.Sin(Time.time * 16f);
                Color streamCol = new Color(0.18f, 0.62f, 0.68f, 1f);
                SetMatColor(_washerSlurryStreamMat, streamCol, streamCol * (0.95f * flowPulse));
            }

            bool showBasinFill = (_washerStage != WasherDischargeStage.Idle);
            if (washerBasinFillRenderer != null && washerBasinFillRenderer.gameObject.activeSelf != showBasinFill)
            {
                washerBasinFillRenderer.gameObject.SetActive(showBasinFill);
            }
            if (washerBasinFillPivot != null)
            {
                if (_washerStage == WasherDischargeStage.Separating)
                {
                    float t = Mathf.Clamp01(_washerStageTimer / WasherSeparateDuration);
                    washerBasinFillPivot.localPosition = new Vector3(0.10f, 0.615f, 1.05f);
                    washerBasinFillPivot.localScale = new Vector3(1f, Mathf.Lerp(0.08f, 1.0f, t), 1f);
                    if (_washerBasinFillMat != null)
                    {
                        Color wetCol = new Color(0.18f, 0.50f, 0.56f, 1f);
                        SetMatColor(_washerBasinFillMat, wetCol, wetCol * 0.35f);
                    }
                }
                else if (_washerStage == WasherDischargeStage.Dewatering)
                {
                    float t = Mathf.Clamp01(_washerStageTimer / WasherDewaterDuration);
                    float jx = Mathf.Sin(Time.time * 48f) * 0.008f;
                    float jz = Mathf.Cos(Time.time * 52f) * 0.006f;
                    washerBasinFillPivot.localPosition = new Vector3(0.10f + jx, 0.615f, 1.05f + jz);
                    washerBasinFillPivot.localScale = new Vector3(1f, Mathf.Lerp(1.0f, 0.82f, t), 1f);
                    if (_washerBasinFillMat != null)
                    {
                        Color c = Color.Lerp(new Color(0.18f, 0.50f, 0.56f, 1f), new Color(0.22f, 0.32f, 0.35f, 1f), t);
                        SetMatColor(_washerBasinFillMat, c, c * (0.30f * (1f - t)));
                    }
                }
                else if (_washerStage == WasherDischargeStage.ScrapingToRollers)
                {
                    float remFrac = _washerPendingVisualSteps > 0
                        ? Mathf.Clamp01(1f - (float)_washerPendingVisualDone / _washerPendingVisualSteps)
                        : 0f;
                    washerBasinFillPivot.localPosition = new Vector3(0.10f, 0.615f, 1.05f);
                    washerBasinFillPivot.localScale = new Vector3(1f, Mathf.Max(0.12f, remFrac * 0.82f), 1f);
                }
            }

            if (washerScraperPivot != null)
            {
                if (_washerStage == WasherDischargeStage.ScrapingToRollers)
                {
                    float st = Mathf.Clamp01(_washerStageTimer / WasherScrapeStepDuration);
                    float offsetX = st < 0.65f
                        ? Mathf.SmoothStep(0f, WasherScraperStrokeX, st / 0.65f)
                        : Mathf.SmoothStep(WasherScraperStrokeX, 0f, (st - 0.65f) / 0.35f);
                    washerScraperPivot.localPosition = new Vector3(offsetX, 0f, 0f);
                }
                else
                {
                    washerScraperPivot.localPosition = Vector3.zero;
                }
            }

            // 6. 通用独立物料模型刷新（调浆筒原料槽 + 左侧 9 滚筒暂存区成品队列推进动画）
            if (washerInputSlotRenderer != null)
            {
                IndustrialItemVisuals.ApplyItemToSlot(washerInputSlotRenderer, _inputCount > 0 ? _inputItemIndex : 0, 0f);
            }
            UpdateStagingConveyorVisuals(washerStagingSlotRenderers, dt, 0f);
        }

        private void ApplyChemicalElectrolyzerVisuals(float dt, bool active)
        {
            // 容错：若读档后发现阴极板上仍有待剥离电解晶且已无待加工原料，自动启动桁车吊运剥片流程
            if (_elecStage == ElectrolyzerHarvestStage.Idle && _moltenCount > 0 && !CanProcessNextBatch)
            {
                StartElectrolyzerHarvestSequence();
            }

            // 1. 酸雾洗涤塔排气粒子（电解进行或刚吊出阴极时持续排雾）
            bool shouldMist = active || _elecStage == ElectrolyzerHarvestStage.LiftingCathodes;
            if (elecMistPS != null)
            {
                if (shouldMist)
                {
                    if (!elecMistPS.gameObject.activeSelf)
                    {
                        elecMistPS.gameObject.SetActive(true);
                    }
                    var emis = elecMistPS.emission;
                    emis.enabled = true;
                    emis.rateOverTimeMultiplier = active ? 9.0f : 4.5f;
                    if (!elecMistPS.isPlaying)
                    {
                        elecMistPS.Play(true);
                    }
                }
                else if (elecMistPS.isPlaying)
                {
                    elecMistPS.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                }
            }

            // 2. 4 阶段顺序收获状态机：LiftingCathodes -> TranslatingToStripper -> StrippingCrystals -> ReturningCrane -> Idle
            if (dt > 0f && _elecStage != ElectrolyzerHarvestStage.Idle)
            {
                _elecStageTimer += dt;
                if (_elecStage == ElectrolyzerHarvestStage.LiftingCathodes)
                {
                    if (_elecStageTimer >= ElecLiftDuration)
                    {
                        _elecStage = ElectrolyzerHarvestStage.TranslatingToStripper;
                        _elecStageTimer = 0f;
                    }
                }
                else if (_elecStage == ElectrolyzerHarvestStage.TranslatingToStripper)
                {
                    if (_elecStageTimer >= ElecTranslateDuration)
                    {
                        _elecStage = ElectrolyzerHarvestStage.StrippingCrystals;
                        _elecStageTimer = 0f;
                        _elecStripTriggeredThisStep = false;
                    }
                }
                else if (_elecStage == ElectrolyzerHarvestStage.StrippingCrystals)
                {
                    float stepRatio = _elecStageTimer / ElecStripStepDuration;
                    if (stepRatio >= 0.65f && !_elecStripTriggeredThisStep)
                    {
                        _elecStripTriggeredThisStep = true;
                        int stepIdx = _elecPendingVisualDone + 1;
                        int targetTransferred = (stepIdx >= _elecPendingVisualSteps)
                            ? _elecPendingTotal
                            : Mathf.CeilToInt((float)_elecPendingTotal * stepIdx / _elecPendingVisualSteps);
                        int delta = Mathf.Clamp(targetTransferred - _elecPendingTransferred, 0, _moltenCount);
                        if (delta > 0 && _moltenItemIndex != 0)
                        {
                            _outputItemIndex = _moltenItemIndex;
                            _outputCount = Mathf.Min(MaxOutputBuffer, _outputCount + delta);
                            _moltenCount -= delta;
                            _elecPendingTransferred += delta;
                        }
                    }

                    if (_elecStageTimer >= ElecStripStepDuration)
                    {
                        _elecPendingVisualDone++;
                        _elecStageTimer = 0f;
                        _elecStripTriggeredThisStep = false;
                        if (_elecPendingVisualDone >= _elecPendingVisualSteps || _moltenCount <= 0)
                        {
                            if (_moltenCount > 0 && _moltenItemIndex != 0)
                            {
                                _outputItemIndex = _moltenItemIndex;
                                _outputCount = Mathf.Min(MaxOutputBuffer, _outputCount + _moltenCount);
                            }
                            _moltenCount = 0;
                            _moltenItemIndex = 0;
                            _elecStage = ElectrolyzerHarvestStage.ReturningCrane;
                            _elecStageTimer = 0f;
                        }
                    }
                }
                else if (_elecStage == ElectrolyzerHarvestStage.ReturningCrane)
                {
                    if (_elecStageTimer >= ElecReturnDuration)
                    {
                        _elecStage = ElectrolyzerHarvestStage.Idle;
                        _elecStageTimer = 0f;
                    }
                }
            }

            // 3. 桁车水平移动、阴极板组垂直起吊、液压剥片钳行程与阴极结晶层同步
            float travelZ = 0f;
            float liftY = 0f;
            float jawOffsetY = 0f;
            bool showCrystals = false;

            if (_elecStage == ElectrolyzerHarvestStage.LiftingCathodes)
            {
                float t = Mathf.Clamp01(_elecStageTimer / ElecLiftDuration);
                liftY = Mathf.SmoothStep(0f, ElecCathodeMaxLiftY, t);
                showCrystals = true;
            }
            else if (_elecStage == ElectrolyzerHarvestStage.TranslatingToStripper)
            {
                float t = Mathf.Clamp01(_elecStageTimer / ElecTranslateDuration);
                travelZ = Mathf.SmoothStep(0f, ElecHoistTravelZ, t);
                liftY = ElecCathodeMaxLiftY;
                showCrystals = true;
            }
            else if (_elecStage == ElectrolyzerHarvestStage.StrippingCrystals)
            {
                travelZ = ElecHoistTravelZ;
                liftY = ElecCathodeStripY;
                float st = Mathf.Clamp01(_elecStageTimer / ElecStripStepDuration);
                jawOffsetY = st < 0.65f
                    ? Mathf.SmoothStep(0f, ElecStripperStrokeY, st / 0.65f)
                    : Mathf.SmoothStep(ElecStripperStrokeY, 0f, (st - 0.65f) / 0.35f);
                showCrystals = _moltenCount > 0;
            }
            else if (_elecStage == ElectrolyzerHarvestStage.ReturningCrane)
            {
                float t = Mathf.Clamp01(_elecStageTimer / ElecReturnDuration);
                if (t < 0.25f)
                {
                    travelZ = ElecHoistTravelZ;
                    liftY = Mathf.SmoothStep(ElecCathodeStripY, ElecCathodeMaxLiftY, t / 0.25f);
                }
                else if (t < 0.70f)
                {
                    travelZ = Mathf.SmoothStep(ElecHoistTravelZ, 0f, (t - 0.25f) / 0.45f);
                    liftY = ElecCathodeMaxLiftY;
                }
                else
                {
                    travelZ = 0f;
                    liftY = Mathf.SmoothStep(ElecCathodeMaxLiftY, 0f, (t - 0.70f) / 0.30f);
                }
                showCrystals = false;
            }
            else
            {
                // 空闲或电解析出中：阴极板浸入电解液槽内，随电解进度或机内累积结晶逐渐显现
                showCrystals = _moltenCount > 0 || (active && ProgressRatio > 0.25f);
            }

            if (elecHoistTravelPivot != null)
            {
                elecHoistTravelPivot.localPosition = new Vector3(0f, 0f, travelZ);
            }
            if (elecCathodeLiftPivot != null)
            {
                elecCathodeLiftPivot.localPosition = new Vector3(0f, liftY, 0f);
            }
            if (elecStripperJawsPivot != null)
            {
                elecStripperJawsPivot.localPosition = new Vector3(0f, jawOffsetY, 0f);
            }

            if (elecCathodeCrystalsRenderer != null)
            {
                if (elecCathodeCrystalsRenderer.gameObject.activeSelf != showCrystals)
                {
                    elecCathodeCrystalsRenderer.gameObject.SetActive(showCrystals);
                }
                if (showCrystals && _elecCathodeCrystalsMat != null)
                {
                    float glow = active ? (0.45f + 0.25f * Mathf.Sin(Time.time * 14f)) : 0.22f;
                    Color baseCol = new Color(0.76f, 0.86f, 0.96f, 1f);
                    SetMatColor(_elecCathodeCrystalsMat, baseCol, new Color(0.42f, 0.56f, 0.95f, 1f) * glow);
                }
            }

            // 4. 通用独立物料模型刷新（酸浸溶料槽原料槽 + 左侧 9 滚筒暂存区成品队列推进动画）
            if (elecInputSlotRenderer != null)
            {
                IndustrialItemVisuals.ApplyItemToSlot(elecInputSlotRenderer, _inputCount > 0 ? _inputItemIndex : 0, 0f);
            }
            UpdateStagingConveyorVisuals(elecStagingSlotRenderers, dt, 0f);
        }

        private void ApplyElectricArcFurnaceVisuals(float dt, bool active, bool impendingExplosion)
        {
            if (dt > 0f && _conveyorSlideTimer > 0f)
            {
                _conveyorSlideTimer = Mathf.Max(0f, _conveyorSlideTimer - dt);
                if (_conveyorSlideTimer <= 0f)
                {
                    _slidingOutputItemIndex = 0;
                }
            }
            if (dt > 0f && _recentCutHeat > 0f)
            {
                _recentCutHeat = Mathf.Max(0f, _recentCutHeat - dt * 0.35f);
            }

            // 容错：若读档后发现炉内有未浇注的熔融金属且已无待加工原料，自动启动浇注切割流程
            if (_castStage == FurnaceCastStage.Idle && _moltenCount > 0 && !CanProcessNextBatch)
            {
                StartFurnaceCastSequence();
            }

            // 推进连铸连切 4 阶段状态机：Pouring -> Cooling -> FeedingAndCutting -> Idle
            float bladeOffsetY = 0f;
            float billetOffsetX = BilletStartX;
            float billetScaleX = 1f;
            float billetScaleY = 1f;
            float billetHeat = 0f;
            bool showBillet = false;

            if (_castStage != FurnaceCastStage.Idle)
            {
                if (dt > 0f)
                {
                    _castStageTimer += dt;
                }

                if (_castStage == FurnaceCastStage.Pouring)
                {
                    float pourT = Mathf.Clamp01(_castStageTimer / PourPhaseDuration);
                    showBillet = true;
                    billetOffsetX = BilletStartX;
                    billetScaleX = 1f;
                    billetScaleY = Mathf.Lerp(0.12f, 1.0f, pourT);
                    billetHeat = 1.0f;

                    if (_castStageTimer >= PourPhaseDuration)
                    {
                        _castStage = FurnaceCastStage.Cooling;
                        _castStageTimer = 0f;
                    }
                }
                else if (_castStage == FurnaceCastStage.Cooling)
                {
                    float coolT = Mathf.Clamp01(_castStageTimer / CoolPhaseDuration);
                    showBillet = true;
                    billetOffsetX = BilletStartX;
                    billetScaleX = 1f;
                    billetScaleY = 1f;
                    // 从炽热熔融橙红(1.0)平滑冷却至暗红余温金属坯(0.24)
                    billetHeat = Mathf.Lerp(1.0f, 0.24f, coolT);

                    if (_castStageTimer >= CoolPhaseDuration)
                    {
                        _castStage = FurnaceCastStage.FeedingAndCutting;
                        _castStageTimer = 0f;
                        _cutTriggeredThisStep = false;
                    }
                }
                else if (_castStage == FurnaceCastStage.FeedingAndCutting)
                {
                    float stepT = Mathf.Clamp01(_castStageTimer / CutStepDuration);
                    int totalSteps = Mathf.Max(1, _pendingCutVisualSteps);
                    float remainFracBefore = Mathf.Max(0.15f, 1f - ((float)_pendingCutVisualDone / totalSteps));
                    float remainFracAfter = Mathf.Max(0f, 1f - ((float)(_pendingCutVisualDone + 1) / totalSteps));

                    // 0.00 -> 0.52：冷却铸坯沿轨道向切割机（Unity X = -0.06）推进送坯
                    // 0.52 -> 0.72：液压剪切刀头快速下压切断铸坯
                    // 0.72 -> 1.00：刀头抬起复位，准备下一刀
                    if (stepT < 0.52f)
                    {
                        float feedT = stepT / 0.52f;
                        float smoothFeed = feedT * feedT * (3f - 2f * feedT);
                        showBillet = true;
                        billetScaleX = remainFracBefore;
                        // 铸坯前端（右缘）从浇注池平滑推送至穿过切割机刃口
                        float startX = BilletStartX + (1f - remainFracBefore) * 0.24f;
                        float targetX = CutterWorldLocalX - (0.38f * remainFracBefore) + 0.14f;
                        billetOffsetX = Mathf.Lerp(startX, targetX, smoothFeed);
                        billetHeat = 0.22f;
                        bladeOffsetY = 0f;
                    }
                    else if (stepT < 0.72f)
                    {
                        float cutT = (stepT - 0.52f) / 0.20f;
                        bladeOffsetY = Mathf.Lerp(0f, CutterBladeStrokeY, cutT);
                        showBillet = true;
                        billetScaleX = _cutTriggeredThisStep ? remainFracAfter : remainFracBefore;
                        billetOffsetX = CutterWorldLocalX - (0.38f * billetScaleX) + (_cutTriggeredThisStep ? -0.02f : 0.14f);
                        billetHeat = 0.20f;

                        // 刀头触底瞬间：真正切断 1 份产物 -> 飞溅切割火花 -> 暂存区出现独立金属锭！
                        if (!_cutTriggeredThisStep && cutT >= 0.75f)
                        {
                            _cutTriggeredThisStep = true;
                            TransferOneCutStepToOutput();
                            for (int sp = 0; sp < 5; sp++)
                            {
                                SpawnFurnaceSpark(2, false);
                            }
                        }
                    }
                    else
                    {
                        float retT = (stepT - 0.72f) / 0.28f;
                        bladeOffsetY = Mathf.Lerp(CutterBladeStrokeY, 0f, retT);
                        showBillet = remainFracAfter > 0.02f;
                        billetScaleX = remainFracAfter;
                        billetOffsetX = CutterWorldLocalX - (0.38f * remainFracAfter) - 0.02f;
                        billetHeat = 0.18f;
                    }

                    if (_castStageTimer >= CutStepDuration)
                    {
                        if (!_cutTriggeredThisStep)
                        {
                            _cutTriggeredThisStep = true;
                            TransferOneCutStepToOutput();
                        }
                        _pendingCutVisualDone++;
                        _castStageTimer = 0f;
                        _cutTriggeredThisStep = false;

                        if (_pendingCutVisualDone >= totalSteps || _moltenCount <= 0)
                        {
                            // 兜底转出任何剩余尾数，结束切割流程
                            FlushRemainingMoltenToOutput();
                            _castStage = FurnaceCastStage.Idle;
                            showBillet = false;
                            bladeOffsetY = 0f;
                        }
                    }
                }
            }

            bool isPouring = _castStage == FurnaceCastStage.Pouring;

            // A. 炉盖开合与三相电极升降时序联动（3x2 规模）：
            //    运行时（非浇注阶段）：炉盖先合拢至 0°，随后电极下插至 0.0m；
            //    整批完成后/待机时：电极先升起至 ElectrodeMaxLiftY 避让炉盖，随后炉盖向后掀开至 -68°。
            bool wantClosed = active && !isPouring;
            if (wantClosed)
            {
                _lidOpenAngle = Mathf.MoveTowards(_lidOpenAngle, 0f, (dt > 0f ? dt : 0.016f) * 185f);
                if (_lidOpenAngle > -16f)
                {
                    _electrodeLiftY = Mathf.MoveTowards(_electrodeLiftY, 0f, (dt > 0f ? dt : 0.016f) * 2.3f);
                }
            }
            else
            {
                _electrodeLiftY = Mathf.MoveTowards(_electrodeLiftY, ElectrodeMaxLiftY, (dt > 0f ? dt : 0.016f) * 2.8f);
                if (_electrodeLiftY > ElectrodeMaxLiftY * 0.58f)
                {
                    _lidOpenAngle = Mathf.MoveTowards(_lidOpenAngle, -68f, (dt > 0f ? dt : 0.016f) * 165f);
                }
            }

            if (furnaceLidPivot != null)
            {
                furnaceLidPivot.localRotation = Quaternion.Euler(_lidOpenAngle, 0f, 0f);
            }
            if (furnaceElectrodePivot != null)
            {
                Vector3 lp = furnaceElectrodePivot.localPosition;
                furnaceElectrodePivot.localPosition = new Vector3(lp.x, _electrodeLiftY, lp.z);
            }
            if (furnaceCutterBladePivot != null)
            {
                furnaceCutterBladePivot.localPosition = new Vector3(0f, bladeOffsetY, 0f);
            }

            // B. 炉膛内通用独立原料模型（待机开盖/装料时清晰可见，使用 IndustrialItemVisuals 统一模型库）
            if (furnaceInputSlotRenderer != null)
            {
                int inVisualIdx = (_inputCount > 0 && _inputItemIndex != 0) ? _inputItemIndex : 0;
                IndustrialItemVisuals.ApplyItemToSlot(furnaceInputSlotRenderer, inVisualIdx, 0f);
            }

            // C. 熔融金属液流（仅在整批完成后的浇注阶段从开口出铁口倾泻入浇注池）
            int activePourItemIdx = _lastPouredItemIndex != 0 ? _lastPouredItemIndex : (_moltenItemIndex != 0 ? _moltenItemIndex : _outputItemIndex);
            if (furnaceMoltenStreamRenderer != null)
            {
                if (furnaceMoltenStreamRenderer.gameObject.activeSelf != isPouring)
                {
                    furnaceMoltenStreamRenderer.gameObject.SetActive(isPouring);
                }
                if (isPouring && _moltenStreamMat != null)
                {
                    float pulse = 0.88f + 0.24f * Mathf.Sin(Time.time * 24f);
                    Color moltenCol = GetMoltenColorForItem(activePourItemIdx);
                    SetMatColor(_moltenStreamMat, moltenCol, moltenCol * (2.8f * pulse));
                }
            }

            // D. 浇注池内熔融/冷却/送坯金属铸坯（先浇注升满 -> 冷却变暗 -> 向切割机移动送坯并逐刀缩短）
            if (furnaceMoldFillRenderer != null)
            {
                if (furnaceMoldFillRenderer.gameObject.activeSelf != showBillet)
                {
                    furnaceMoldFillRenderer.gameObject.SetActive(showBillet);
                }
                if (showBillet)
                {
                    if (furnaceBilletPivot != null)
                    {
                        furnaceBilletPivot.localPosition = new Vector3(billetOffsetX, 0.62f, 0.88f);
                        furnaceBilletPivot.localScale = new Vector3(Mathf.Max(0.02f, billetScaleX), billetScaleY, 1f);
                    }
                    if (_moldFillMat != null)
                    {
                        Color cooledCol = GetOutputBaseColor(activePourItemIdx);
                        Color hotCol = GetMoltenColorForItem(activePourItemIdx);
                        Color curBase = Color.Lerp(cooledCol, hotCol, billetHeat * 0.90f);
                        Color curEmis = hotCol * (billetHeat * billetHeat * 2.8f);
                        SetMatColor(_moldFillMat, curBase, curEmis);
                    }
                }
            }

            // E. 切割机后方冷却暂存滚筒区：已有金属锭先向出口平推，刚切下的新锭带余温逐个滑上传送带
            UpdateStagingConveyorVisuals(furnaceStagingSlotRenderers, dt, _recentCutHeat);

            // F. 传送带输出滑出动画（接入传送带提取时，单块独立成品沿滚筒滑向标准化出口门）
            if (furnaceOutputSlidePivot != null)
            {
                float slideX = 0f;
                if (_conveyorSlideTimer > 0f)
                {
                    float st = 1f - (_conveyorSlideTimer / ConveyorSlideDuration);
                    slideX = Mathf.Lerp(0f, ConveyorSlideDistX, st * st * (3f - 2f * st));
                }
                furnaceOutputSlidePivot.localPosition = new Vector3(slideX, 0f, 0f);
            }
            if (furnaceSlidingSlotRenderer != null)
            {
                int slideIdx = _conveyorSlideTimer > 0f ? _slidingOutputItemIndex : 0;
                IndustrialItemVisuals.ApplyItemToSlot(furnaceSlidingSlotRenderer, slideIdx, 0f);
            }

            // G. 原版风格烟囱粒子烟雾 + 电弧/浇注/切割火花
            bool electrodesInserted = active && _electrodeLiftY < 0.18f;
            bool shouldSmoke = electrodesInserted || impendingExplosion;
            if (furnaceChimneySmokePS != null)
            {
                if (shouldSmoke)
                {
                    if (!furnaceChimneySmokePS.gameObject.activeSelf)
                    {
                        furnaceChimneySmokePS.gameObject.SetActive(true);
                    }
                    var emis = furnaceChimneySmokePS.emission;
                    emis.enabled = true;
                    emis.rateOverTimeMultiplier = impendingExplosion ? 22f : 7.5f;
                    if (!furnaceChimneySmokePS.isPlaying)
                    {
                        furnaceChimneySmokePS.Play(true);
                    }
                }
                else if (furnaceChimneySmokePS.isPlaying)
                {
                    furnaceChimneySmokePS.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                }
            }

            if (dt > 0f)
            {
                if (electrodesInserted || impendingExplosion)
                {
                    _sparkSpawnTimer -= dt;
                    if (_sparkSpawnTimer <= 0f)
                    {
                        _sparkSpawnTimer = impendingExplosion ? 0.03f : UnityEngine.Random.Range(0.06f, 0.14f);
                        SpawnFurnaceSpark(0, impendingExplosion);
                    }
                }
                else if (isPouring)
                {
                    _sparkSpawnTimer -= dt;
                    if (_sparkSpawnTimer <= 0f)
                    {
                        _sparkSpawnTimer = 0.08f;
                        SpawnFurnaceSpark(1, false);
                    }
                }

                UpdateFurnaceParticles(dt);
            }
        }

        private void TransferOneCutStepToOutput()
        {
            if (_moltenCount <= 0 || _moltenItemIndex == 0)
            {
                return;
            }
            int totalSteps = Mathf.Max(1, _pendingCutVisualSteps);
            int targetCumul = Mathf.RoundToInt((float)_pendingCutTotal * (_pendingCutVisualDone + 1) / totalSteps);
            int delta = Mathf.Clamp(targetCumul - _pendingCutTransferred, 1, _moltenCount);
            if (_pendingCutVisualDone + 1 >= totalSteps)
            {
                delta = _moltenCount;
            }

            _outputItemIndex = _moltenItemIndex;
            _outputCount = Mathf.Min(MaxOutputBuffer, _outputCount + delta);
            _moltenCount -= delta;
            _pendingCutTransferred += delta;
            _recentCutHeat = 0.35f;

            if (_moltenCount <= 0)
            {
                _moltenCount = 0;
                _moltenItemIndex = 0;
            }
        }

        private void FlushRemainingMoltenToOutput()
        {
            if (_moltenCount > 0 && _moltenItemIndex != 0)
            {
                _outputItemIndex = _moltenItemIndex;
                _outputCount = Mathf.Min(MaxOutputBuffer, _outputCount + _moltenCount);
                _moltenCount = 0;
                _moltenItemIndex = 0;
            }
        }

        private static bool IsGlassItem(int itemIndex)
        {
            if (itemIndex == 0) return false;
            Item_Base item = ItemManager.GetItemByIndex(itemIndex);
            return item != null && item.UniqueName == "Glass";
        }

        private static Color GetOutputBaseColor(int itemIndex)
        {
            Item_Base item = ItemManager.GetItemByIndex(itemIndex);
            string uname = item != null ? item.UniqueName : string.Empty;
            if (uname == "CopperIngot") return new Color(0.88f, 0.48f, 0.22f, 1f);
            if (uname == "TitaniumIngot") return new Color(0.82f, 0.87f, 0.94f, 1f);
            if (uname == "Glass") return new Color(0.56f, 0.86f, 0.96f, 0.86f);
            return new Color(0.72f, 0.76f, 0.80f, 1f); // MetalIngot
        }

        private static Color GetMoltenColorForItem(int itemIndex)
        {
            if (IsGlassItem(itemIndex))
            {
                return new Color(1.0f, 0.72f, 0.28f, 1f);
            }
            return new Color(1.0f, 0.50f, 0.10f, 1f);
        }

        /// <summary>
        /// 喷射电弧/浇注/切割火花：sourceType 0=炉盖缝电弧, 1=浇注池飞溅, 2=液压切割机刃口飞溅。
        /// </summary>
        private void SpawnFurnaceSpark(int sourceType, bool urgent)
        {
            if (_activeParticles.Count >= 40)
            {
                return;
            }

            if (_sharedSparkMat == null)
            {
                _sharedSparkMat = ProceduralAssetFactory.CreateSolidMaterial(
                    "IR_Furnace_ArcSpark",
                    new Color(1.0f, 0.86f, 0.32f, 1f),
                    0f, 0.2f,
                    new Color(1.0f, 0.72f, 0.16f, 1f) * 3.2f);
            }

            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "IR_FurnaceSpark";
            Destroy(go.GetComponent<Collider>());
            go.GetComponent<Renderer>().sharedMaterial = _sharedSparkMat;
            go.transform.SetParent(transform, false);

            FurnaceParticle p = new FurnaceParticle();
            p.Tr = go.transform;
            p.IsSpark = true;

            Vector3 origin;
            if (sourceType == 2)
            {
                origin = new Vector3(
                    CutterWorldLocalX + UnityEngine.Random.Range(-0.04f, 0.04f),
                    0.74f + UnityEngine.Random.Range(-0.04f, 0.06f),
                    0.88f + UnityEngine.Random.Range(-0.22f, 0.22f));
                p.Velocity = new Vector3(
                    UnityEngine.Random.Range(-1.4f, 2.2f),
                    UnityEngine.Random.Range(1.4f, 2.8f),
                    UnityEngine.Random.Range(-1.8f, 1.8f));
                p.MaxAge = UnityEngine.Random.Range(0.24f, 0.45f);
                p.StartScale = 0.042f;
                p.EndScale = 0.006f;
            }
            else if (sourceType == 1)
            {
                origin = new Vector3(
                    -0.52f + UnityEngine.Random.Range(-0.22f, 0.22f),
                    0.78f,
                    0.88f + UnityEngine.Random.Range(-0.18f, 0.18f));
                p.Velocity = new Vector3(
                    UnityEngine.Random.Range(-1.85f, 1.85f),
                    UnityEngine.Random.Range(1.90f, 3.20f),
                    UnityEngine.Random.Range(-1.85f, 1.85f));
                p.MaxAge = UnityEngine.Random.Range(0.32f, 0.62f);
                p.StartScale = 0.048f;
                p.EndScale = 0.008f;
            }
            else
            {
                origin = new Vector3(
                    -0.52f + UnityEngine.Random.Range(-0.45f, 0.45f),
                    2.12f,
                    -0.30f + UnityEngine.Random.Range(-0.45f, 0.45f));
                p.Velocity = new Vector3(
                    UnityEngine.Random.Range(-1.85f, 1.85f),
                    UnityEngine.Random.Range(1.90f, urgent ? 4.5f : 3.20f),
                    UnityEngine.Random.Range(-1.85f, 1.85f));
                p.MaxAge = UnityEngine.Random.Range(0.32f, 0.62f);
                p.StartScale = urgent ? 0.075f : 0.048f;
                p.EndScale = 0.008f;
            }

            p.Tr.localPosition = origin;
            p.Tr.localScale = Vector3.one * p.StartScale;
            _activeParticles.Add(p);
        }

        private void UpdateFurnaceParticles(float dt)
        {
            for (int i = _activeParticles.Count - 1; i >= 0; i--)
            {
                FurnaceParticle p = _activeParticles[i];
                if (p == null || p.Tr == null)
                {
                    _activeParticles.RemoveAt(i);
                    continue;
                }
                p.Age += dt;
                if (p.Age >= p.MaxAge)
                {
                    Destroy(p.Tr.gameObject);
                    _activeParticles.RemoveAt(i);
                    continue;
                }
                float t = p.Age / p.MaxAge;
                if (p.IsSpark)
                {
                    p.Velocity.y -= 6.8f * dt;
                    p.Tr.Rotate(new Vector3(420f, 360f, 280f) * dt, Space.Self);
                }
                else
                {
                    p.Velocity *= Mathf.Max(0f, 1f - 0.55f * dt);
                }
                p.Tr.localPosition += p.Velocity * dt;
                float s = p.IsSpark
                    ? Mathf.Lerp(p.StartScale, p.EndScale, t)
                    : (t < 0.72f
                        ? Mathf.Lerp(p.StartScale, p.EndScale, t / 0.72f)
                        : Mathf.Lerp(p.EndScale, 0.01f, (t - 0.72f) / 0.28f));
                p.Tr.localScale = Vector3.one * Mathf.Max(0.004f, s);
            }
        }

        private void ClearFurnaceParticles()
        {
            for (int i = 0; i < _activeParticles.Count; i++)
            {
                if (_activeParticles[i] != null && _activeParticles[i].Tr != null)
                {
                    Destroy(_activeParticles[i].Tr.gameObject);
                }
            }
            _activeParticles.Clear();
        }

        private static void SetMatColor(Material mat, Color baseCol, Color emisCol)
        {
            if (mat == null) return;
            if (mat.HasProperty("_Color")) mat.color = baseCol;
            if (mat.HasProperty("_EmissionColor"))
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", emisCol);
            }
        }

        // =========================================================================
        // IStatefulMachine 实现（统一持久化 + 房主权威联机同步）
        // =========================================================================

        public void WriteState(Dictionary<string, string> data)
        {
            data["inItem"] = EffectiveQueuedInputItemIndex.ToString();
            data["inCnt"] = TotalQueuedInputCount.ToString();
            data["molItem"] = _moltenItemIndex.ToString();
            data["molCnt"] = _moltenCount.ToString();
            data["outItem"] = _outputItemIndex.ToString();
            data["outCnt"] = _outputCount.ToString();
            data["byItem"] = _byproductItemIndex.ToString();
            data["byCnt"] = _byproductCount.ToString();
            data["prog"] = _progressSeconds.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
            data["brk"] = _breakerClosed ? "1" : "0";
            data["estop"] = _eStopEngaged ? "1" : "0";
            data["pause"] = _manualPaused ? "1" : "0";
            data["mode"] = _operatingMode.ToString();
        }

        public void ApplyState(Dictionary<string, string> data)
        {
            if (data == null) return;
            _inputItemIndex = IndustrialRaft.Compat.ItemRegistryCompat.RemapLegacyItemIndex(StateCodec.GetInt(data, "inItem", _inputItemIndex));
            _inputCount = Mathf.Clamp(StateCodec.GetInt(data, "inCnt", _inputCount), 0, MaxInputQueue);
            _crusherTransitItemIndex = 0;
            _crusherTransitCount = 0;
            _crusherTransitProgress = 0f;
            _crusherChamberItemIndex = 0;
            _crusherChamberCount = 0;
            _moltenItemIndex = IndustrialRaft.Compat.ItemRegistryCompat.RemapLegacyItemIndex(StateCodec.GetInt(data, "molItem", _moltenItemIndex));
            _moltenCount = Mathf.Clamp(StateCodec.GetInt(data, "molCnt", _moltenCount), 0, MaxOutputBuffer);
            _outputItemIndex = IndustrialRaft.Compat.ItemRegistryCompat.RemapLegacyItemIndex(StateCodec.GetInt(data, "outItem", _outputItemIndex));
            _outputCount = Mathf.Clamp(StateCodec.GetInt(data, "outCnt", _outputCount), 0, MaxOutputBuffer);
            _byproductItemIndex = IndustrialRaft.Compat.ItemRegistryCompat.RemapLegacyItemIndex(StateCodec.GetInt(data, "byItem", _byproductItemIndex));
            _byproductCount = Mathf.Clamp(StateCodec.GetInt(data, "byCnt", _byproductCount), 0, MaxByproductBuffer);
            _progressSeconds = Mathf.Max(0f, StateCodec.GetFloat(data, "prog", _progressSeconds));
            _breakerClosed = StateCodec.GetInt(data, "brk", _breakerClosed ? 1 : 0) != 0;
            _eStopEngaged = StateCodec.GetInt(data, "estop", _eStopEngaged ? 1 : 0) != 0;
            _manualPaused = StateCodec.GetInt(data, "pause", _manualPaused ? 1 : 0) != 0;
            _operatingMode = Mathf.Clamp(StateCodec.GetInt(data, "mode", _operatingMode), 0, 2);
            if (_inputCount <= 0) _inputItemIndex = 0;
            if (_moltenCount <= 0) _moltenItemIndex = 0;
            if (_outputCount <= 0) _outputItemIndex = 0;
            if (_byproductCount <= 0) _byproductItemIndex = 0;
            _stagedTrackedOutputCount = -1;
            PowerGridManager.RecalculatePowerGrid(0f);
            ApplyVisuals(0f);
        }

        public bool ExecuteHostCommand(string command, Dictionary<string, string> args, out string feedback)
        {
            feedback = string.Empty;
            if (command == "insert")
            {
                int itemIdx = StateCodec.GetInt(args, "item", 0);
                int count = StateCodec.GetInt(args, "count", 1);
                if (itemIdx == 0 || count <= 0)
                {
                    feedback = "无效的输入物料";
                    return false;
                }
                int activeItem = EffectiveQueuedInputItemIndex;
                if (TotalQueuedInputCount > 0 && activeItem != 0 && activeItem != itemIdx)
                {
                    feedback = "请先等当前批次加工完成";
                    return false;
                }
                int space = MaxInputQueue - TotalQueuedInputCount;
                int add = Mathf.Min(space, count);
                if (add <= 0)
                {
                    feedback = "进料仓已满";
                    return false;
                }
                _inputItemIndex = itemIdx;
                _inputCount += add;
                PowerGridManager.RecalculatePowerGrid(0f);
                feedback = string.Format("已投入 {0} ×{1}", OreProcessingRecipes.GetDisplayName(itemIdx), add);
                return true;
            }
            if (command == "collect")
            {
                if (!HasOutputReady)
                {
                    feedback = "暂无成品可领取";
                    return false;
                }
                _outputItemIndex = 0;
                _outputCount = 0;
                _byproductItemIndex = 0;
                _byproductCount = 0;
                PowerGridManager.RecalculatePowerGrid(0f);
                feedback = "已收取成品";
                return true;
            }
            if (command == "eject")
            {
                if (_inputCount <= 0)
                {
                    feedback = "进料仓为空";
                    return false;
                }
                _inputItemIndex = 0;
                _inputCount = 0;
                _progressSeconds = 0f;
                PowerGridManager.RecalculatePowerGrid(0f);
                feedback = "已退回待加工原料";
                return true;
            }
            if (command == "breaker")
            {
                _breakerClosed = !_breakerClosed;
                PowerGridManager.RecalculatePowerGrid(0f);
                feedback = _breakerClosed ? "主电源闸已合闸" : "主电源闸已断开（0W）";
                return true;
            }
            if (command == "estop")
            {
                _eStopEngaged = !_eStopEngaged;
                PowerGridManager.RecalculatePowerGrid(0f);
                feedback = _eStopEngaged ? "⛔ 急停已拍下锁死" : "急停按钮已旋起复位";
                return true;
            }
            if (command == "mode")
            {
                _operatingMode = (_operatingMode + 1) % 3;
                PowerGridManager.RecalculatePowerGrid(0f);
                feedback = string.Format("工作模式已切换：{0}（需求 {1:0}W）", OperatingModeName, ratedPowerW * ModePowerMultiplier);
                return true;
            }
            if (command == "start")
            {
                if (_eStopEngaged)
                {
                    feedback = "急停锁死中，请先复位急停按钮";
                    return false;
                }
                if (!_breakerClosed)
                {
                    feedback = "主电源闸已断开，请先合闸";
                    return false;
                }
                _manualPaused = false;
                PowerGridManager.RecalculatePowerGrid(0f);
                feedback = "设备已启动";
                return true;
            }
            if (command == "stop")
            {
                _manualPaused = true;
                PowerGridManager.RecalculatePowerGrid(0f);
                feedback = "设备已暂停（待机 0W）";
                return true;
            }
            return false;
        }

        // =========================================================================
        // IControllableMachine 实现（模块化控制台仪表遥测与按钮交互）
        // =========================================================================

        public MachineTelemetry GetTelemetry()
        {
            bool working = IsActivelyProcessing;
            float load = 0f;
            if (working)
            {
                load = Mathf.Clamp01(0.62f + Mathf.Clamp01(TotalQueuedInputCount / (float)MaxInputQueue) * 0.38f);
            }
            else if (_isGridPowered && _breakerClosed && !_eStopEngaged && !_isGridTripped)
            {
                load = 0.08f;
            }

            MachineTelemetry t = new MachineTelemetry();
            t.DisplayName = displayName;
            t.IsPlaced = _isPlaced;
            t.IsPowered = _isGridPowered;
            t.IsWorking = working;
            t.IsTripped = _isGridTripped;
            t.IsBreakerClosed = _breakerClosed;
            t.IsEStopEngaged = _eStopEngaged;
            t.IsManualPaused = _manualPaused;
            t.OperatingMode = _operatingMode;
            t.OperatingModeName = OperatingModeName;
            t.RatedPowerW = ratedPowerW;
            t.CurrentPowerW = working ? (ratedPowerW * ModePowerMultiplier) : 0f;
            t.LoadRatio = load;
            t.GaugeLabel = machineKind == ProcessorMachineKind.OreCrusher ? "主轴负载" : "工作负载";
            t.GaugeReadingText = string.Format("{0}%", Mathf.RoundToInt(load * 100f));
            return t;
        }

        public string ToggleBreaker()
        {
            string fb;
            if (_isGridTripped)
            {
                IndustrialNetworkSync.RequestBreakerReset(PowerEndpoint.FromProcessor(this), out fb);
                return string.IsNullOrEmpty(fb) ? "已尝试合闸复位电网" : fb;
            }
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

        // =========================================================================
        // IRaycastable：准星 HUD 提示 + E 键投料/收货 + R 键收货/退料
        // =========================================================================

        public void OnIsRayed()
        {
            HandleZoneRayed(FurnaceInteractZoneMode.All);
        }

        public void HandleZoneRayed(FurnaceInteractZoneMode zoneMode)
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

            _isHovered = true;

            bool allowInput = zoneMode != FurnaceInteractZoneMode.OutputOnly;
            bool allowOutput = zoneMode != FurnaceInteractZoneMode.InputOnly;

            ItemInstance held = localPlayer.Inventory != null ? localPlayer.Inventory.GetSelectedHotbarItem() : null;
            OreProcessingRecipe heldRecipe = (allowInput && held != null && held.Valid)
                ? OreProcessingRecipes.FindRecipe(machineKind, held.baseItem)
                : null;

            int activeQueuedItem = EffectiveQueuedInputItemIndex;
            bool canInsertHeld = allowInput
                && heldRecipe != null
                && (TotalQueuedInputCount == 0 || activeQueuedItem == 0 || activeQueuedItem == held.baseItem.UniqueIndex)
                && TotalQueuedInputCount < MaxInputQueue;

            if (MyInput.GetButtonDown("Interact"))
            {
                if (_isGridTripped)
                {
                    string fb;
                    IndustrialNetworkSync.RequestBreakerReset(PowerEndpoint.FromProcessor(this), out fb);
                    _feedbackMessage = fb;
                    _feedbackTimer = 2.0f;
                }
                else if (canInsertHeld)
                {
                    bool batch = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
                    int want = batch ? Mathf.Min(5, held.Amount) : 1;
                    int space = MaxInputQueue - TotalQueuedInputCount;
                    int toInsert = Mathf.Min(want, space);
                    if (toInsert > 0)
                    {
                        int itemIdx = held.baseItem.UniqueIndex;
                        string itemUniqueName = held.baseItem.UniqueName;
                        localPlayer.Inventory.RemoveItem(itemUniqueName, toInsert);

                        Dictionary<string, string> args = new Dictionary<string, string>();
                        args["item"] = itemIdx.ToString();
                        args["count"] = toInsert.ToString();
                        string fb;
                        IndustrialNetworkSync.RequestMachineCommand(this, "insert", args, out fb);
                        _feedbackMessage = !string.IsNullOrEmpty(fb)
                            ? fb
                            : string.Format("已投入 {0} ×{1}", OreProcessingRecipes.GetDisplayName(itemIdx), toInsert);
                        _feedbackTimer = 1.6f;
                    }
                }
                else if (allowOutput && HasOutputReady)
                {
                    CollectOutputsToPlayer(localPlayer.Inventory);
                }
            }

            string text = !string.IsNullOrEmpty(_feedbackMessage)
                ? _feedbackMessage
                : BuildStatusPrompt(heldRecipe, canInsertHeld, zoneMode);
            localPlayer.canvas.displayTextManager.ShowText(text, 2, false, 0);
        }

        private void CollectOutputsToPlayer(PlayerInventory inv)
        {
            int outIdx = _outputItemIndex;
            int outCnt = _outputCount;
            int byIdx = _byproductItemIndex;
            int byCnt = _byproductCount;

            string fb;
            IndustrialNetworkSync.RequestMachineCommand(this, "collect", null, out fb);

            GiveItemToInventory(inv, outIdx, outCnt);
            GiveItemToInventory(inv, byIdx, byCnt);

            string summary = string.Empty;
            if (outCnt > 0)
            {
                summary = string.Format("{0} ×{1}", OreProcessingRecipes.GetDisplayName(outIdx), outCnt);
            }
            if (byCnt > 0)
            {
                string byText = string.Format("{0} ×{1}", OreProcessingRecipes.GetDisplayName(byIdx), byCnt);
                summary = string.IsNullOrEmpty(summary) ? byText : (summary + " + " + byText);
            }
            _feedbackMessage = "已领取：" + summary;
            _feedbackTimer = 1.8f;
        }

        private string BuildStatusPrompt(OreProcessingRecipe heldRecipe, bool canInsertHeld, FurnaceInteractZoneMode zoneMode)
        {
            string zoneTitle = displayName;
            if (zoneMode == FurnaceInteractZoneMode.InputOnly)
            {
                zoneTitle = displayName + " · 投料口";
            }
            else if (zoneMode == FurnaceInteractZoneMode.OutputOnly)
            {
                zoneTitle = displayName + " · 取料区";
            }

            if (_isGridTripped)
            {
                return string.Format("{0} [⚡ 电网过载跳闸] | 按 E 合闸复位", zoneTitle);
            }

            string statePart;
            float modePowerW = ratedPowerW * ModePowerMultiplier;
            if (_eStopEngaged)
            {
                statePart = "⛔ 急停锁死（请在控制台复位）";
            }
            else if (!_breakerClosed)
            {
                statePart = "主电源闸已断开 0W";
            }
            else if (_manualPaused)
            {
                statePart = "已手动暂停 0W";
            }
            else if (IsActivelyProcessing)
            {
                if (machineKind == ProcessorMachineKind.OreCrusher && _crusherChamberCount == 0 && _crusherTransitCount > 0)
                {
                    statePart = string.Format("给料上料中 [{0}] ({1:0}W)", OperatingModeName, modePowerW);
                }
                else
                {
                    statePart = string.Format("加工中 {0}% [{1}] ({2:0}W)", Mathf.RoundToInt(ProgressRatio * 100f), OperatingModeName, modePowerW);
                }
            }
            else if (TotalQueuedInputCount > 0 && !CanProcessNextBatch)
            {
                OreProcessingRecipe r = ActiveRecipe;
                if (r != null && TotalQueuedInputCount < r.InputCount)
                {
                    statePart = string.Format("原料不足（需 {0} 个）", r.InputCount);
                }
                else
                {
                    statePart = "出料仓已满（请先领取）";
                }
            }
            else if (TotalQueuedInputCount > 0 && !_isGridPowered)
            {
                statePart = string.Format("电力不足（需 {0:0}W）", modePowerW);
            }
            else
            {
                statePart = _isGridPowered ? string.Format("已通电待机 0W [{0}]", OperatingModeName) : "未通电";
            }

            string bufPart = string.Empty;
            if (TotalQueuedInputCount > 0)
            {
                int qItem = EffectiveQueuedInputItemIndex;
                bufPart += string.Format(" | 待加工：{0}×{1}", OreProcessingRecipes.GetDisplayName(qItem), TotalQueuedInputCount);
            }
            if (_moltenCount > 0)
            {
                string inMachineLabel = (machineKind == ProcessorMachineKind.OreWasher)
                    ? "机内洗选精矿"
                    : (machineKind == ProcessorMachineKind.ChemicalElectrolyzer ? "阴极电积结晶" : "炉内熔融");
                bufPart += string.Format(" | {0}：{1}×{2}", inMachineLabel, OreProcessingRecipes.GetDisplayName(_moltenItemIndex), _moltenCount);
            }
            if (_outputCount > 0)
            {
                bufPart += string.Format(" | 成品：{0}×{1}", OreProcessingRecipes.GetDisplayName(_outputItemIndex), _outputCount);
            }
            if (_byproductCount > 0)
            {
                bufPart += string.Format(" +{0}×{1}", OreProcessingRecipes.GetDisplayName(_byproductItemIndex), _byproductCount);
            }

            string actionPart;
            if (zoneMode == FurnaceInteractZoneMode.InputOnly)
            {
                if (canInsertHeld)
                {
                    actionPart = string.Format(" | 按 E 投入（Shift+E×5）：{0}", heldRecipe.Label);
                }
                else if (machineKind == ProcessorMachineKind.OreCrusher)
                {
                    actionPart = " | 手持原矿/石头/废料按 E 投入粉碎（原矿 1→2 矿粉）";
                }
                else if (machineKind == ProcessorMachineKind.OreWasher)
                {
                    actionPart = " | 手持矿粉/沙子按 E 投入洗矿磁选（2 矿粉→3 湿法精矿浆）";
                }
                else if (machineKind == ProcessorMachineKind.ChemicalElectrolyzer)
                {
                    actionPart = " | 手持湿法精矿浆/沙子按 E 投入化学电解（3 精矿浆→4 电解晶）";
                }
                else
                {
                    actionPart = " | 手持电解晶/矿粉/原矿/沙子按 E 投入电弧烧炼";
                }
            }
            else if (zoneMode == FurnaceInteractZoneMode.OutputOnly)
            {
                if (HasOutputReady)
                {
                    actionPart = " | 按 E 领取成品";
                }
                else if (_moltenCount > 0)
                {
                    if (machineKind == ProcessorMachineKind.OreWasher)
                    {
                        actionPart = " | 精矿浆正在磁选脱水推料，请稍候";
                    }
                    else if (machineKind == ProcessorMachineKind.ChemicalElectrolyzer)
                    {
                        actionPart = " | 桁车正在起吊阴极板剥离电解晶，请稍候";
                    }
                    else
                    {
                        actionPart = " | 熔融金属正在连铸切割，请稍候";
                    }
                }
                else
                {
                    if (machineKind == ProcessorMachineKind.OreCrusher)
                    {
                        actionPart = " | 暂无成品（请对准右侧振动给料口按 E 投料）";
                    }
                    else if (machineKind == ProcessorMachineKind.OreWasher)
                    {
                        actionPart = " | 暂无成品（请对准右侧调浆投料口按 E 投料）";
                    }
                    else if (machineKind == ProcessorMachineKind.ChemicalElectrolyzer)
                    {
                        actionPart = " | 暂无成品（请对准右侧酸浸溶料口按 E 投料）";
                    }
                    else
                    {
                        actionPart = " | 暂无成品（请对准上方炉体投料）";
                    }
                }
            }
            else if (canInsertHeld)
            {
                actionPart = string.Format(" | 按 E 投入（Shift+E×5）：{0}", heldRecipe.Label);
            }
            else if (HasOutputReady)
            {
                actionPart = " | 按 E 领取成品";
            }
            else
            {
                if (machineKind == ProcessorMachineKind.OreCrusher)
                {
                    actionPart = " | 手持原矿/石头/废料按 E 投入粉碎（原矿 1→2 矿粉）";
                }
                else if (machineKind == ProcessorMachineKind.OreWasher)
                {
                    actionPart = " | 手持矿粉/沙子按 E 投入洗选（2 矿粉→3 湿法精矿浆）";
                }
                else if (machineKind == ProcessorMachineKind.ChemicalElectrolyzer)
                {
                    actionPart = " | 手持湿法精矿浆/沙子按 E 投入电解（3 精矿浆→4 电解晶）";
                }
                else
                {
                    actionPart = " | 手持电解晶/矿粉/原矿/沙子按 E 投入电弧烧炼";
                }
            }

            return string.Format("{0} [{1}]{2}{3}", zoneTitle, statePart, bufPart, actionPart);
        }

        private void TriggerSteamExplosion()
        {
            if (_exploded)
            {
                return;
            }
            _exploded = true;
            _inputCount = 0;
            _inputItemIndex = 0;
            _outputCount = 0;
            _outputItemIndex = 0;
            _byproductCount = 0;
            _byproductItemIndex = 0;
            _progressSeconds = 0f;

            Vector3 blastPos = transform.position + Vector3.up * 0.75f;
            FurnaceExplosionVfx.Spawn(blastPos);

            Network_Player localPlayer = ComponentManager<Network_Player>.Value;
            if (localPlayer != null)
            {
                float dist = Vector3.Distance(localPlayer.transform.position, blastPos);
                if (dist <= 6.5f)
                {
                    float falloff = Mathf.Clamp01(1f - dist / 6.5f);
                    float damage = Mathf.Lerp(12f, 45f, falloff);
                    Vector3 dir = (localPlayer.transform.position - blastPos).normalized;
                    if (dir.sqrMagnitude < 0.01f)
                    {
                        dir = Vector3.up;
                    }
                    if (localPlayer.Stats != null)
                    {
                        localPlayer.Stats.Damage(damage, localPlayer.transform.position, dir, EntityType.Environment, true, null);
                    }
                }

                if (localPlayer.canvas != null && localPlayer.canvas.displayTextManager != null)
                {
                    localPlayer.canvas.displayTextManager.ShowText("💥 喷炉爆炸！含水湿法精矿浆在高温电弧炉内瞬间水汽爆沸，电弧炉已炸毁！", 3, false, 0);
                }
            }

            if (IndustrialRaftPlugin.Log != null)
            {
                IndustrialRaftPlugin.Log.LogWarning(string.Format(
                    "[IndustrialRaft] Steam explosion triggered on {0} at {1}!", displayName, blastPos));
            }

            Block block = GetComponent<Block>();
            if (block != null)
            {
                block.itemToReturnOnDestroy = null;
                BlockCreator.RemoveBlock(block, null, true);
            }
            else
            {
                Destroy(gameObject);
            }
        }

        public void OnRayEnter()
        {
            _isHovered = true;
        }

        public void OnRayExit()
        {
            if (_isHovered)
            {
                _isHovered = false;
                Network_Player localPlayer = ComponentManager<Network_Player>.Value;
                if (localPlayer != null && localPlayer.canvas != null && localPlayer.canvas.displayTextManager != null)
                {
                    localPlayer.canvas.displayTextManager.HideDisplayTexts();
                }
            }
        }
    }

    public enum FurnaceInteractZoneMode
    {
        All = 0,
        InputOnly = 1,
        OutputOnly = 2
    }

    /// <summary>
    /// 分区交互代理：挂在电弧炉“上方炉体投料区”与“下方冷却取料区”子物体上，
    /// 使玩家瞄准炉体/进料口时专司投料，瞄准下方浇注/滚筒暂存区时专司取产物。
    /// </summary>
    public sealed class FurnaceInteractZone : MonoBehaviour, IRaycastable
    {
        public IndustrialProcessorNode ownerNode;
        public FurnaceInteractZoneMode zoneMode = FurnaceInteractZoneMode.InputOnly;

        public void OnIsRayed()
        {
            if (ownerNode != null)
            {
                ownerNode.HandleZoneRayed(zoneMode);
            }
        }

        public void OnRayEnter()
        {
            if (ownerNode != null)
            {
                ownerNode.OnRayEnter();
            }
        }

        public void OnRayExit()
        {
            if (ownerNode != null)
            {
                ownerNode.OnRayExit();
            }
        }
    }

    /// <summary>
    /// 电弧炉水汽爆沸喷炉大爆炸特效（自毁式纯程序化巨型火球 + 双层扩张冲击波环 + 过热蒸汽蘑菇云 + 28 块飞溅灼热炉渣/砖块 + 强闪光）。
    /// </summary>
    public sealed class FurnaceExplosionVfx : MonoBehaviour
    {
        private float _elapsed;
        private const float Duration = 2.6f;

        private Transform _fireball;
        private Material _fireballMat;
        private Transform _shockRingA;
        private Transform _shockRingB;
        private Material _shockMat;
        private Light _flashLight;
        private readonly List<Transform> _steamPuffs = new List<Transform>();
        private readonly List<Vector3> _steamVelocities = new List<Vector3>();
        private readonly List<Transform> _debris = new List<Transform>();
        private readonly List<Vector3> _debrisVelocities = new List<Vector3>();

        public static void Spawn(Vector3 worldPos)
        {
            GameObject go = new GameObject("IR_FurnaceSteamExplosionVfx");
            go.transform.position = worldPos;
            FurnaceExplosionVfx vfx = go.AddComponent<FurnaceExplosionVfx>();
            vfx.Build();
        }

        private void Build()
        {
            _fireballMat = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_Blast_Fireball",
                new Color(1.0f, 0.82f, 0.26f, 1f),
                0f, 0.2f,
                new Color(1.0f, 0.62f, 0.14f, 1f) * 4.2f);

            GameObject fb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            fb.name = "FireballCore";
            fb.transform.SetParent(transform, false);
            fb.transform.localScale = Vector3.one * 0.6f;
            Destroy(fb.GetComponent<Collider>());
            fb.GetComponent<Renderer>().sharedMaterial = _fireballMat;
            _fireball = fb.transform;

            _shockMat = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_Blast_Shockwave",
                new Color(1.0f, 0.78f, 0.36f, 1f),
                0f, 0.15f,
                new Color(1.0f, 0.68f, 0.22f, 1f) * 2.8f);

            GameObject ringA = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            ringA.name = "ShockwaveRingA";
            ringA.transform.SetParent(transform, false);
            ringA.transform.localScale = new Vector3(0.8f, 0.04f, 0.8f);
            Destroy(ringA.GetComponent<Collider>());
            ringA.GetComponent<Renderer>().sharedMaterial = _shockMat;
            _shockRingA = ringA.transform;

            GameObject ringB = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            ringB.name = "ShockwaveRingB";
            ringB.transform.SetParent(transform, false);
            ringB.transform.localPosition = new Vector3(0f, 0.45f, 0f);
            ringB.transform.localScale = new Vector3(0.5f, 0.03f, 0.5f);
            Destroy(ringB.GetComponent<Collider>());
            ringB.GetComponent<Renderer>().sharedMaterial = _shockMat;
            _shockRingB = ringB.transform;

            Material steamMat = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_Blast_Steam",
                new Color(0.88f, 0.90f, 0.92f, 1f),
                0f, 0.1f,
                new Color(0.32f, 0.30f, 0.32f, 1f));

            for (int i = 0; i < 14; i++)
            {
                GameObject puff = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                puff.name = "SteamPuff_" + i;
                puff.transform.SetParent(transform, false);
                puff.transform.localPosition = UnityEngine.Random.insideUnitSphere * 0.55f;
                puff.transform.localScale = Vector3.one * UnityEngine.Random.Range(0.45f, 0.85f);
                Destroy(puff.GetComponent<Collider>());
                puff.GetComponent<Renderer>().sharedMaterial = steamMat;
                _steamPuffs.Add(puff.transform);
                _steamVelocities.Add(new Vector3(
                    UnityEngine.Random.Range(-2.6f, 2.6f),
                    UnityEngine.Random.Range(3.2f, 6.8f),
                    UnityEngine.Random.Range(-2.6f, 2.6f)));
            }

            Material slagMat = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_Blast_Slag",
                new Color(1.0f, 0.34f, 0.06f, 1f),
                0.3f, 0.4f,
                new Color(1.0f, 0.48f, 0.10f, 1f) * 3.0f);

            for (int i = 0; i < 28; i++)
            {
                GameObject chunk = GameObject.CreatePrimitive(PrimitiveType.Cube);
                chunk.name = "HotSlag_" + i;
                chunk.transform.SetParent(transform, false);
                chunk.transform.localPosition = UnityEngine.Random.insideUnitSphere * 0.35f;
                chunk.transform.localScale = Vector3.one * UnityEngine.Random.Range(0.08f, 0.24f);
                chunk.transform.localRotation = UnityEngine.Random.rotation;
                Destroy(chunk.GetComponent<Collider>());
                chunk.GetComponent<Renderer>().sharedMaterial = slagMat;
                _debris.Add(chunk.transform);
                _debrisVelocities.Add(new Vector3(
                    UnityEngine.Random.Range(-7.5f, 7.5f),
                    UnityEngine.Random.Range(4.0f, 10.5f),
                    UnityEngine.Random.Range(-7.5f, 7.5f)));
            }

            GameObject lightObj = new GameObject("BlastFlashLight");
            lightObj.transform.SetParent(transform, false);
            _flashLight = lightObj.AddComponent<Light>();
            _flashLight.type = LightType.Point;
            _flashLight.color = new Color(1.0f, 0.64f, 0.20f, 1f);
            _flashLight.range = 24f;
            _flashLight.intensity = 12.0f;
            _flashLight.shadows = LightShadows.None;
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            _elapsed += dt;
            if (_elapsed >= Duration)
            {
                Destroy(gameObject);
                return;
            }

            float t = _elapsed / Duration;

            if (_fireball != null)
            {
                if (t < 0.40f)
                {
                    float ft = t / 0.40f;
                    float scale = Mathf.Lerp(0.6f, 5.2f, Mathf.Sqrt(ft));
                    _fireball.localScale = Vector3.one * scale;
                    if (_fireballMat != null)
                    {
                        Color col = Color.Lerp(new Color(1.0f, 0.96f, 0.68f, 1f), new Color(0.85f, 0.16f, 0.03f, 1f), ft);
                        _fireballMat.color = col;
                        _fireballMat.SetColor("_EmissionColor", col * Mathf.Lerp(4.5f, 0.45f, ft));
                    }
                }
                else
                {
                    float shrink = Mathf.Clamp01(1f - (t - 0.40f) / 0.28f);
                    _fireball.localScale = Vector3.one * (5.2f * shrink);
                    if (shrink <= 0.01f)
                    {
                        _fireball.gameObject.SetActive(false);
                    }
                }
            }

            if (_shockRingA != null)
            {
                float st = Mathf.Clamp01(_elapsed / 0.55f);
                float r = Mathf.Lerp(0.8f, 8.8f, Mathf.Sqrt(st));
                float h = Mathf.Lerp(0.08f, 0.005f, st);
                _shockRingA.localScale = new Vector3(r, h, r);
                if (st >= 0.99f && _shockRingA.gameObject.activeSelf)
                {
                    _shockRingA.gameObject.SetActive(false);
                }
            }

            if (_shockRingB != null)
            {
                float st = Mathf.Clamp01((_elapsed - 0.08f) / 0.65f);
                if (_elapsed >= 0.08f && st < 0.99f)
                {
                    float r = Mathf.Lerp(0.6f, 6.4f, Mathf.Sqrt(st));
                    float h = Mathf.Lerp(0.06f, 0.005f, st);
                    _shockRingB.localScale = new Vector3(r, h, r);
                    _shockRingB.localPosition = new Vector3(0f, 0.45f + st * 2.2f, 0f);
                }
                else if (st >= 0.99f && _shockRingB.gameObject.activeSelf)
                {
                    _shockRingB.gameObject.SetActive(false);
                }
            }

            if (_flashLight != null)
            {
                float lt = Mathf.Clamp01(1f - _elapsed / 0.90f);
                _flashLight.intensity = 12.0f * lt * lt;
                if (lt <= 0.01f && _flashLight.gameObject.activeSelf)
                {
                    _flashLight.enabled = false;
                    _flashLight.gameObject.SetActive(false);
                }
            }

            for (int i = 0; i < _steamPuffs.Count; i++)
            {
                Transform puff = _steamPuffs[i];
                if (puff == null) continue;
                _steamVelocities[i] *= Mathf.Max(0f, 1f - 1.45f * dt);
                puff.position += _steamVelocities[i] * dt;
                float s = t < 0.58f
                    ? Mathf.Lerp(0.65f, 2.85f, t / 0.58f)
                    : Mathf.Lerp(2.85f, 0.02f, (t - 0.58f) / 0.42f);
                puff.localScale = Vector3.one * Mathf.Max(0.01f, s);
            }

            for (int i = 0; i < _debris.Count; i++)
            {
                Transform chunk = _debris[i];
                if (chunk == null) continue;
                Vector3 v = _debrisVelocities[i];
                v.y -= 13.5f * dt;
                _debrisVelocities[i] = v;
                chunk.position += v * dt;
                chunk.Rotate(new Vector3(360f, 280f, 210f) * dt, Space.Self);
            }
        }
    }
}
