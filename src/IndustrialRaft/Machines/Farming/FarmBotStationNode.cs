using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using IndustrialRaft.Client.Presenters;
using IndustrialRaft.Compat;
using IndustrialRaft.Core;
using IndustrialRaft.Machines.Farming;
using IndustrialRaft.Systems;
using IndustrialRaft.Systems.Logistics;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Machines
{
    /// <summary>
    /// 农田自动机器人基站（Item 29051，TypeId = "FARMER"，1×1 占地）：
    /// - 绑定同通道电子围栏信标（Item 29052）：未布置至少 2 个同通道信标时强制进入 NoFenceStandby（显示求助表情，不发车）；
    /// - 房主权威在木筏局部坐标系执行 0.75m 栅格 A* 寻路，控制汤伽罗瓦风格小机器人出车巡田、收割普通作物与大种植箱乔木、就地补种并返航提交；
    /// - 全链路无损透传 exclusiveString（转基因 IRG2| 载荷），支持左右双传送带接口（-X 种子输入 / +X 产物输出）与实体按键 Action-Only 交互。
    /// </summary>
    public sealed class FarmBotStationNode : MonoBehaviour,
        IStatefulMachine, IWrenchInteractable, IMachineDisplayName, IPowerConsumerNode
    {
        public const string TypeId = "FARMER";

        public PowerEndpointKind PowerKind { get { return PowerEndpointKind.FarmBotStation; } }
        public bool IsPowerNodePlaced { get { return _isPlaced; } }
        public Transform PowerNodeTransform { get { return transform; } }
        public bool CanResetPowerBreaker { get { return true; } }
        public bool HasDualPowerLeads { get { return false; } }

        public float CurrentPowerGridDemandW
        {
            get
            {
                if (!_isPlaced) return 0f;
                return FarmBotStationLogic.ComputeDemandPowerW(
                    _logic.SwitchOn,
                    _logic.Phase,
                    FarmBotStationLogic.ActivePowerW,
                    FarmBotStationLogic.StandbyPowerW);
            }
        }

        public void SetGridPowerState(bool powered, bool tripped)
        {
            _isPowered = powered;
            _isGridTripped = tripped;
        }

        public Vector3 GetPowerWorldCenter() { return GetCableBaseWorldPosition(); }
        public Vector3 GetPowerCableBaseWorldPosition() { return GetCableBaseWorldPosition(); }

        public void GetPowerTerminalPositions(
            Vector3 towardWorldPoint,
            out Vector3 posRed,
            out Vector3 posBlue,
            out Vector3 posJunction,
            out Vector3 exitDir)
        {
            Transform t = transform;
            posRed = t.TransformPoint(new Vector3(0.40f, 0.30f, -0.56f));
            posBlue = t.TransformPoint(new Vector3(0.52f, 0.30f, -0.56f));
            posJunction = t.TransformPoint(new Vector3(0.46f, 0.22f, -0.64f));
            exitDir = (-t.forward - t.up * 0.20f).normalized;
        }

        private Vector3 GetCableBaseWorldPosition()
        {
            return transform.TransformPoint(new Vector3(0.46f, 0.22f, -0.64f));
        }

        public Renderer statusLedRenderer;
        public Renderer channelLedRenderer;
        public Renderer filterLedRenderer;
        public Renderer chargingPadRenderer;
        public Transform antennaDishPivot;
        public Transform ventFanPivot;
        public MeshRenderer filterPreviewSlot;
        public MeshRenderer outputPreviewSlot;

        private readonly FarmBotStationLogic _logic = new FarmBotStationLogic();
        private readonly List<FarmPoint2D> _beaconPointsScratch = new List<FarmPoint2D>(16);
        private readonly List<FarmPoint2D> _fencePolygon = new List<FarmPoint2D>(16);
        private readonly List<Cropplot> _fencePlots = new List<Cropplot>(24);
        private readonly List<FarmPoint2D> _currentPath = new List<FarmPoint2D>(32);

        private FarmBotVisualPresenter _visualPresenter;
        private AutomationPortNode _seedInPort;
        private AutomationPortNode _harvestOutPort;

        private bool _isPlaced;
        private bool _isPowered;
        private bool _isGridTripped;

        private Vector3 _botLocalPos;
        private float _botLocalYaw;
        private int _pathWaypointIndex;
        private Cropplot _targetPlot;
        private float _workTimer;
        private float _fenceScanTimer;
        private float _idleScanTimer;
        private float _blockedTimer;
        private float _netSyncTimer;

        private Material _statusLedMat;
        private Material _channelLedMat;
        private Material _filterLedMat;
        private Material _chargingPadMat;
        private float _antennaYawDeg;
        private float _antennaSweepPhase;
        private float _ventFanAngleDeg;
        private int _filterPreviewItemIndex = -1;
        private int _outputPreviewItemIndex = -1;

        public FarmBotStationLogic Logic { get { return _logic; } }
        public string MachineTypeId { get { return TypeId; } }
        public Transform MachineTransform { get { return transform; } }
        public bool IsPlaced { get { return _isPlaced; } }
        public bool IsWrenchTargetActive { get { return _isPlaced; } }

        public string MachineDisplayName
        {
            get { return LocalizationStore.T("item.farm_bot_station.name"); }
        }

        private Transform ResolveRaftRoot()
        {
            Raft raft = ComponentManager<Raft>.Value;
            if (raft != null)
            {
                return raft.transform;
            }
            return transform.parent != null ? transform.parent : transform;
        }

        private Vector3 ComputeDockLocalPos(Transform raftRoot)
        {
            Vector3 worldDock = transform.TransformPoint(new Vector3(0f, 0.02f, 0.86f));
            return raftRoot != null ? raftRoot.InverseTransformPoint(worldDock) : Vector3.zero;
        }

        private float ComputeDockLocalYaw(Transform raftRoot)
        {
            if (raftRoot == null) return 0f;
            Vector3 localFwd = raftRoot.InverseTransformDirection(transform.forward);
            return Mathf.Atan2(localFwd.x, localFwd.z) * Mathf.Rad2Deg;
        }

        private void Awake()
        {
            ResolveVisualPartsIfNeeded();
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

        public void ActivateMachine()
        {
            if (_isPlaced)
            {
                return;
            }
            _isPlaced = true;
            Transform raftRoot = ResolveRaftRoot();
            _botLocalPos = ComputeDockLocalPos(raftRoot);
            _botLocalYaw = ComputeDockLocalYaw(raftRoot);

            ResolveVisualPartsIfNeeded();
            BindAutomationPorts();
            PowerGridManager.RegisterNode(this);
            MachineStateRegistry.Register(this);

            if (!RuntimeServices.IsServerOnly)
            {
                _visualPresenter = new FarmBotVisualPresenter();
                _visualPresenter.Initialize(raftRoot, _botLocalPos, _botLocalYaw);
            }

            RefreshFencePolygon(raftRoot);
            SyncFilterPreview();
            SyncOutputPreview();
            UpdateStationVisuals(0f);
        }

        private void OnDestroy()
        {
            if (_visualPresenter != null)
            {
                _visualPresenter.Dispose();
                _visualPresenter = null;
            }
            if (_isPlaced)
            {
                RefundAllStoredItemsOnDestroy();
                UnbindAutomationPorts();
                MachineStateRegistry.Unregister(this);
                PowerGridManager.UnregisterNode(this);
            }
        }

        private void RefundAllStoredItemsOnDestroy()
        {
            if (!RaftGameFacade.IsHost)
            {
                return;
            }
            Network_Player local = RaftGameFacade.LocalPlayer;
            if (local == null || local.Inventory == null)
            {
                return;
            }
            List<FarmItemEntry> refund = new List<FarmItemEntry>(64);
            _logic.DrainAllItems(refund);
            for (int i = 0; i < refund.Count; i++)
            {
                if (refund[i].ItemIndex > 0)
                {
                    VanillaInventoryCompat.TryAddExact(local.Inventory, refund[i].ItemIndex, 1, refund[i].ExclusiveString);
                }
            }
        }

        private void ResolveVisualPartsIfNeeded()
        {
            if (RuntimeServices.IsServerOnly)
            {
                return;
            }
            Transform vr = transform.Find("VisualRoot");
            if (vr != null)
            {
                if (statusLedRenderer == null)
                {
                    Transform t = vr.Find("Farm_StatusLed");
                    if (t == null) t = vr.Find("StatusLed");
                    if (t != null) statusLedRenderer = t.GetComponent<Renderer>();
                }
                if (channelLedRenderer == null)
                {
                    Transform t = vr.Find("Farm_ChannelLed");
                    if (t == null) t = vr.Find("ChannelLed");
                    if (t != null) channelLedRenderer = t.GetComponent<Renderer>();
                }
                if (filterLedRenderer == null)
                {
                    Transform t = vr.Find("Farm_FilterLed");
                    if (t == null) t = vr.Find("FilterLed");
                    if (t != null) filterLedRenderer = t.GetComponent<Renderer>();
                }
                if (chargingPadRenderer == null)
                {
                    Transform t = vr.Find("Farm_ChargingPad");
                    if (t != null) chargingPadRenderer = t.GetComponent<Renderer>();
                }
                if (antennaDishPivot == null)
                {
                    antennaDishPivot = vr.Find("FarmAntennaDishPivot");
                }
                if (ventFanPivot == null)
                {
                    ventFanPivot = vr.Find("FarmVentFanPivot");
                }
            }
            if (statusLedRenderer != null && _statusLedMat == null) _statusLedMat = statusLedRenderer.material;
            if (channelLedRenderer != null && _channelLedMat == null) _channelLedMat = channelLedRenderer.material;
            if (filterLedRenderer != null && _filterLedMat == null) _filterLedMat = filterLedRenderer.material;
            if (chargingPadRenderer != null && _chargingPadMat == null) _chargingPadMat = chargingPadRenderer.material;

            if (filterPreviewSlot == null)
            {
                Transform t = transform.Find("FarmStationFilterPreview");
                filterPreviewSlot = t != null
                    ? t.GetComponent<MeshRenderer>()
                    : IndustrialItemVisuals.CreateSlotVisual(
                        "FarmStationFilterPreview", transform, new Vector3(0f, 1.54f, -0.18f), Quaternion.identity, 0.64f);
            }
            if (outputPreviewSlot == null)
            {
                Transform t = transform.Find("FarmStationOutputPreview");
                outputPreviewSlot = t != null
                    ? t.GetComponent<MeshRenderer>()
                    : IndustrialItemVisuals.CreateSlotVisual(
                        "FarmStationOutputPreview", transform, new Vector3(0.46f, 0.88f, 0.24f), Quaternion.identity, 0.68f);
            }
        }

        private void BindAutomationPorts()
        {
            AutomationPortNode[] ports = GetComponentsInChildren<AutomationPortNode>(true);
            if (ports == null || ports.Length == 0)
            {
                return;
            }

            IItemPortHandler seedInHandler = new DelegateItemPortHandler(
                idx => _isPlaced && _logic.CanAcceptSeedInput(idx, VanillaFarmAdapter.IsPlantableSeed(idx)),
                (idx, cnt) => TryPushSeedFromPort(idx, cnt, null),
                null,
                null,
                (idx, meta) => _isPlaced && _logic.CanAcceptSeedInput(idx, VanillaFarmAdapter.IsPlantableSeed(idx)),
                TryPushSeedFromPort,
                null);

            IItemPortHandler harvestOutHandler = new DelegateItemPortHandler(
                null,
                null,
                PeekHarvestPortOutput,
                TryPullHarvestPortLegacy,
                null,
                null,
                TryPullHarvestPortWithMeta);

            for (int i = 0; i < ports.Length; i++)
            {
                AutomationPortNode p = ports[i];
                if (p == null) continue;
                if (p.AcceptsInput && _seedInPort == null)
                {
                    _seedInPort = p;
                    p.BindAndActivate(this, seedInHandler, IsSeedPortItemInScope);
                }
                else if (p.ProvidesOutput && _harvestOutPort == null)
                {
                    _harvestOutPort = p;
                    p.BindAndActivate(this, harvestOutHandler);
                }
            }
        }

        private void UnbindAutomationPorts()
        {
            if (_seedInPort != null)
            {
                _seedInPort.Deactivate();
                _seedInPort = null;
            }
            if (_harvestOutPort != null)
            {
                _harvestOutPort.Deactivate();
                _harvestOutPort = null;
            }
        }

        private bool IsSeedPortItemInScope(int itemIndex, string exclusiveString)
        {
            return VanillaFarmAdapter.IsPlantableSeed(itemIndex) && _logic.MatchesSeedFilter(itemIndex);
        }

        private int TryPushSeedFromPort(int itemIndex, int count, string exclusiveString)
        {
            if (!RaftGameFacade.IsHost || !_isPlaced || count <= 0)
            {
                return 0;
            }
            bool plantable = VanillaFarmAdapter.IsPlantableSeed(itemIndex);
            if (!plantable)
            {
                return 0;
            }
            int accepted = 0;
            for (int i = 0; i < count; i++)
            {
                if (_logic.TryPushSeedInput(itemIndex, exclusiveString, true))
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
                IndustrialNetworkSync.BroadcastMachineState(this);
            }
            return accepted;
        }

        private int PeekHarvestPortOutput(int filterItemIndex)
        {
            if (!_isPlaced || _logic.OutputCount <= 0)
            {
                return 0;
            }
            return _logic.PeekOutputItem(filterItemIndex);
        }

        private bool TryPullHarvestPortLegacy(int filterItemIndex, out int outItemIndex, out int outCount)
        {
            string meta;
            return TryPullHarvestPortWithMeta(filterItemIndex, out outItemIndex, out outCount, out meta);
        }

        private bool TryPullHarvestPortWithMeta(int filterItemIndex, out int outItemIndex, out int outCount, out string outExclusiveString)
        {
            outItemIndex = 0;
            outCount = 0;
            outExclusiveString = null;
            if (!RaftGameFacade.IsHost || !_isPlaced || _logic.OutputCount <= 0)
            {
                return false;
            }
            FarmItemEntry entry;
            if (_logic.TryPullOutput(filterItemIndex, out entry))
            {
                outItemIndex = entry.ItemIndex;
                outCount = 1;
                outExclusiveString = entry.ExclusiveString;
                SyncOutputPreview();
                IndustrialNetworkSync.BroadcastMachineState(this);
                return true;
            }
            return false;
        }

        private void RefreshFencePolygon(Transform raftRoot)
        {
            _beaconPointsScratch.Clear();
            _fencePolygon.Clear();
            if (raftRoot == null)
            {
                return;
            }
            float stationLocalY = raftRoot.InverseTransformPoint(transform.position).y;
            IList<FarmFenceBeaconNode> beacons = FarmFenceBeaconNode.ActiveBeacons;
            for (int i = 0; i < beacons.Count; i++)
            {
                FarmFenceBeaconNode b = beacons[i];
                if (b == null || !b.IsPlaced || b.FenceChannel != _logic.FenceChannel)
                {
                    continue;
                }
                Vector3 localPos = raftRoot.InverseTransformPoint(b.transform.position);
                if (Mathf.Abs(localPos.y - stationLocalY) > VanillaFarmAdapter.SameDeckYTolerance)
                {
                    continue;
                }
                _beaconPointsScratch.Add(new FarmPoint2D(localPos.x, localPos.z));
            }
            FarmFenceGeometry.BuildFencePolygon(_beaconPointsScratch, _fencePolygon);
        }

        private void Update()
        {
            if (!_isPlaced)
            {
                Block blk = GetComponent<Block>();
                if (blk != null && blk.hasBeenPlaced)
                {
                    ActivateMachine();
                }
                return;
            }

            float dt = Time.deltaTime;
            if (dt <= 0f)
            {
                return;
            }

            Transform raftRoot = ResolveRaftRoot();
            float stationLocalY = raftRoot != null ? raftRoot.InverseTransformPoint(transform.position).y : 0f;

            _fenceScanTimer -= dt;
            if (_fenceScanTimer <= 0f)
            {
                _fenceScanTimer = 1.0f;
                RefreshFencePolygon(raftRoot);
            }

            if (RaftGameFacade.IsHost)
            {
                UpdateHostFsm(dt, raftRoot, stationLocalY);
            }

            if (!RuntimeServices.IsServerOnly)
            {
                UpdateStationVisuals(dt);
                if (_visualPresenter != null)
                {
                    _visualPresenter.UpdateVisual(
                        dt,
                        raftRoot,
                        _botLocalPos,
                        _botLocalYaw,
                        _logic.Phase,
                        _logic.FenceChannel,
                        _fencePolygon,
                        stationLocalY);
                }
            }
        }

        private void UpdateHostFsm(float dt, Transform raftRoot, float stationLocalY)
        {
            FarmBotPhase prevPhase = _logic.Phase;
            Vector3 dockLocalPos = ComputeDockLocalPos(raftRoot);
            float dockLocalYaw = ComputeDockLocalYaw(raftRoot);

            bool canRun = _logic.SwitchOn && _isPowered && !_isGridTripped;
            if (!canRun)
            {
                _logic.Phase = FarmBotPhase.UnpoweredOrTripped;
                if (prevPhase != _logic.Phase)
                {
                    IndustrialNetworkSync.BroadcastMachineState(this);
                }
                return;
            }

            bool hasValidFence = _fencePolygon.Count >= 3;
            if (!hasValidFence)
            {
                // 强制先摆围栏：未布置有效电子围栏时，若机器人还在外面则先归位，到站后停机待命显示求助表情
                float distToDock = Vector2.Distance(
                    new Vector2(_botLocalPos.x, _botLocalPos.z),
                    new Vector2(dockLocalPos.x, dockLocalPos.z));
                if (distToDock > 0.15f)
                {
                    MoveBotDirectlyToward(dockLocalPos, dt, GetCurrentMoveSpeed());
                    _logic.Phase = FarmBotPhase.ReturningToBase;
                    BroadcastThrottled(dt, 0.25f);
                }
                else
                {
                    _botLocalPos = dockLocalPos;
                    _botLocalYaw = dockLocalYaw;
                    _targetPlot = null;
                    _currentPath.Clear();
                    if (_logic.BotTotalCargoCount > 0)
                    {
                        _logic.UnloadBotCargoToStation(VanillaFarmAdapter.IsPlantableSeed);
                        SyncOutputPreview();
                    }
                    _logic.Phase = FarmBotPhase.NoFenceStandby;
                }
                if (prevPhase != _logic.Phase)
                {
                    IndustrialNetworkSync.BroadcastMachineState(this);
                }
                return;
            }

            // 恢复供电或摆好围栏后从待命/停电状态切回 DockedIdle
            if (_logic.Phase == FarmBotPhase.NoFenceStandby || _logic.Phase == FarmBotPhase.UnpoweredOrTripped)
            {
                float distToDock = Vector2.Distance(
                    new Vector2(_botLocalPos.x, _botLocalPos.z),
                    new Vector2(dockLocalPos.x, dockLocalPos.z));
                _logic.Phase = distToDock > 0.30f ? FarmBotPhase.ReturningToBase : FarmBotPhase.DockedIdle;
                IndustrialNetworkSync.BroadcastMachineState(this);
            }

            switch (_logic.Phase)
            {
                case FarmBotPhase.DockedIdle:
                    _botLocalPos = dockLocalPos;
                    _botLocalYaw = dockLocalYaw;
                    if (_logic.BotTotalCargoCount > 0)
                    {
                        if (_logic.UnloadBotCargoToStation(VanillaFarmAdapter.IsPlantableSeed) > 0)
                        {
                            SyncOutputPreview();
                            IndustrialNetworkSync.BroadcastMachineState(this);
                        }
                    }
                    _idleScanTimer -= dt;
                    if (_idleScanTimer <= 0f)
                    {
                        _idleScanTimer = 0.85f;
                        TryDispatchNextJob(raftRoot, stationLocalY, dockLocalPos, true);
                    }
                    break;

                case FarmBotPhase.PathBlocked:
                    _blockedTimer += dt;
                    if (_blockedTimer >= 5.0f)
                    {
                        _blockedTimer = 0f;
                        // 兜底：若持续被障碍挡住，尝试回到基站并等待下轮重算
                        _targetPlot = null;
                        _currentPath.Clear();
                        _botLocalPos = dockLocalPos;
                        _botLocalYaw = dockLocalYaw;
                        _logic.Phase = FarmBotPhase.DockedIdle;
                        IndustrialNetworkSync.BroadcastMachineState(this);
                    }
                    break;

                case FarmBotPhase.MovingToPlot:
                    if (_targetPlot == null || !_targetPlot.gameObject.activeInHierarchy)
                    {
                        BeginReturnToBase(raftRoot, stationLocalY, dockLocalPos);
                        break;
                    }
                    if (AdvanceAlongPath(dt, GetCurrentMoveSpeed()))
                    {
                        Vector3 plotLocal = raftRoot.InverseTransformPoint(_targetPlot.transform.position);
                        FacePoint2D(plotLocal.x, plotLocal.z);
                        _workTimer = _logic.SpeedTier >= 2
                            ? FarmBotStationLogic.WorkDuration2xSec
                            : FarmBotStationLogic.WorkDuration1xSec;
                        _logic.Phase = FarmBotPhase.WorkingAtPlot;
                        IndustrialNetworkSync.BroadcastMachineState(this);
                    }
                    else
                    {
                        BroadcastThrottled(dt, 0.25f);
                    }
                    break;

                case FarmBotPhase.WorkingAtPlot:
                    _workTimer -= dt;
                    if (_workTimer <= 0f)
                    {
                        ExecutePlotWork();
                        // 若机器人货舱仍有余量且围栏内还有下一个可作业种植箱，继续连续巡田；否则返航基站提交
                        bool cargoHasRoom = _logic.BotFreeCargoSlots >= FarmBotStationLogic.MinFreeCargoForHarvest;
                        if (cargoHasRoom && TryDispatchNextJob(raftRoot, stationLocalY, dockLocalPos, false))
                        {
                            break;
                        }
                        BeginReturnToBase(raftRoot, stationLocalY, dockLocalPos);
                    }
                    break;

                case FarmBotPhase.ReturningToBase:
                    if (_currentPath.Count > 0 && _pathWaypointIndex < _currentPath.Count)
                    {
                        if (AdvanceAlongPath(dt, GetCurrentMoveSpeed()))
                        {
                            CompleteReturnToBase(dockLocalPos, dockLocalYaw);
                        }
                        else
                        {
                            BroadcastThrottled(dt, 0.25f);
                        }
                    }
                    else
                    {
                        float dist = Vector2.Distance(
                            new Vector2(_botLocalPos.x, _botLocalPos.z),
                            new Vector2(dockLocalPos.x, dockLocalPos.z));
                        if (dist <= 0.16f)
                        {
                            CompleteReturnToBase(dockLocalPos, dockLocalYaw);
                        }
                        else
                        {
                            MoveBotDirectlyToward(dockLocalPos, dt, GetCurrentMoveSpeed());
                            BroadcastThrottled(dt, 0.25f);
                        }
                    }
                    break;
            }
        }

        private float GetCurrentMoveSpeed()
        {
            return _logic.SpeedTier >= 2
                ? FarmBotStationLogic.BotMoveSpeed2xMps
                : FarmBotStationLogic.BotMoveSpeed1xMps;
        }

        private void BroadcastThrottled(float dt, float interval)
        {
            _netSyncTimer -= dt;
            if (_netSyncTimer <= 0f)
            {
                _netSyncTimer = interval;
                IndustrialNetworkSync.BroadcastMachineState(this);
            }
        }

        private bool TryDispatchNextJob(Transform raftRoot, float stationLocalY, Vector3 dockLocalPos, bool fromStation)
        {
            VanillaFarmAdapter.FindCropplotsInFence(raftRoot, _fencePolygon, stationLocalY, _fencePlots);
            if (_fencePlots.Count == 0)
            {
                return false;
            }

            bool allowTrees = FarmBotStationLogic.AllowTreeHarvest;
            bool canHarvest = _logic.BotFreeCargoSlots >= FarmBotStationLogic.MinFreeCargoForHarvest
                && (_logic.OutputFreeSlots > 0 || _logic.SeedCount < _logic.EffectiveSeedCapacity);

            Cropplot bestPlot = null;
            float bestDistSq = float.MaxValue;

            for (int i = 0; i < _fencePlots.Count; i++)
            {
                Cropplot plot = _fencePlots[i];
                bool needHarvest = canHarvest && VanillaFarmAdapter.HasMatureHarvestable(plot, allowTrees);
                bool needPlant = VanillaFarmAdapter.HasPlantableEmptySlot(
                    plot,
                    idx => _logic.HasAnyBotSeedForPlot(s => s == idx)
                        || (fromStation && _logic.HasAnyStationSeedForPlot(s => s == idx)));

                if (!needHarvest && !needPlant)
                {
                    continue;
                }

                Vector3 lp = raftRoot.InverseTransformPoint(plot.transform.position);
                float dx = lp.x - _botLocalPos.x;
                float dz = lp.z - _botLocalPos.z;
                float dSq = dx * dx + dz * dz;
                if (dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    bestPlot = plot;
                }
            }

            if (bestPlot == null)
            {
                return false;
            }

            if (fromStation)
            {
                _logic.LoadBotSeedsForDeparture();
            }

            float minX, maxX, minZ, maxZ;
            Vector3 stLocal = raftRoot.InverseTransformPoint(transform.position);
            FarmFenceGeometry.ComputeBounds(_fencePolygon, new FarmPoint2D(stLocal.x, stLocal.z), 1.8f, out minX, out maxX, out minZ, out maxZ);
            FarmGridMap grid = VanillaFarmAdapter.BuildLocalNavGrid(
                raftRoot,
                minX, maxX, minZ, maxZ,
                stationLocalY,
                new FarmPoint2D(stLocal.x, stLocal.z),
                new FarmPoint2D(dockLocalPos.x, dockLocalPos.z),
                transform);

            Vector3 plotLocal = raftRoot.InverseTransformPoint(bestPlot.transform.position);
            FarmPoint2D botPt = new FarmPoint2D(_botLocalPos.x, _botLocalPos.z);
            FarmPoint2D plotPt = new FarmPoint2D(plotLocal.x, plotLocal.z);

            FarmGridCell startCell = grid.PointToCell(botPt.X, botPt.Z);
            grid.SetWalkable(startCell.X, startCell.Z, true);

            FarmGridCell approachCell;
            if (!FarmBotPathfinder.TryFindApproachCell(grid, plotPt, botPt, 2.25f, out approachCell))
            {
                _logic.Phase = FarmBotPhase.PathBlocked;
                _blockedTimer = 0f;
                IndustrialNetworkSync.BroadcastMachineState(this);
                return false;
            }

            List<FarmPoint2D> path = new List<FarmPoint2D>(32);
            if (!FarmBotPathfinder.FindPath(grid, startCell, approachCell, path))
            {
                _logic.Phase = FarmBotPhase.PathBlocked;
                _blockedTimer = 0f;
                IndustrialNetworkSync.BroadcastMachineState(this);
                return false;
            }

            _targetPlot = bestPlot;
            _currentPath.Clear();
            _currentPath.AddRange(path);
            _pathWaypointIndex = 0;
            _blockedTimer = 0f;
            _logic.Phase = FarmBotPhase.MovingToPlot;
            IndustrialNetworkSync.BroadcastMachineState(this);
            return true;
        }

        private void ExecutePlotWork()
        {
            if (_targetPlot == null || !_targetPlot.gameObject.activeInHierarchy)
            {
                return;
            }
            bool allowTrees = FarmBotStationLogic.AllowTreeHarvest;
            int harvested = VanillaFarmAdapter.HarvestPlotHost(_targetPlot, _logic, allowTrees);
            int planted = VanillaFarmAdapter.PlantEmptySlotsHost(_targetPlot, _logic);
            if (harvested > 0 || planted > 0)
            {
                SyncOutputPreview();
                IndustrialNetworkSync.BroadcastMachineState(this);
            }
        }

        private void BeginReturnToBase(Transform raftRoot, float stationLocalY, Vector3 dockLocalPos)
        {
            _targetPlot = null;
            _currentPath.Clear();
            _pathWaypointIndex = 0;

            float minX, maxX, minZ, maxZ;
            Vector3 stLocal = raftRoot.InverseTransformPoint(transform.position);
            FarmFenceGeometry.ComputeBounds(_fencePolygon, new FarmPoint2D(stLocal.x, stLocal.z), 1.8f, out minX, out maxX, out minZ, out maxZ);
            FarmGridMap grid = VanillaFarmAdapter.BuildLocalNavGrid(
                raftRoot,
                minX, maxX, minZ, maxZ,
                stationLocalY,
                new FarmPoint2D(stLocal.x, stLocal.z),
                new FarmPoint2D(dockLocalPos.x, dockLocalPos.z),
                transform);

            FarmPoint2D botPt = new FarmPoint2D(_botLocalPos.x, _botLocalPos.z);
            FarmGridCell startCell = grid.PointToCell(botPt.X, botPt.Z);
            FarmGridCell dockCell = grid.PointToCell(dockLocalPos.x, dockLocalPos.z);
            grid.SetWalkable(startCell.X, startCell.Z, true);
            grid.SetWalkable(dockCell.X, dockCell.Z, true);

            List<FarmPoint2D> path = new List<FarmPoint2D>(32);
            if (FarmBotPathfinder.FindPath(grid, startCell, dockCell, path))
            {
                _currentPath.AddRange(path);
            }

            _logic.Phase = FarmBotPhase.ReturningToBase;
            IndustrialNetworkSync.BroadcastMachineState(this);
        }

        private void CompleteReturnToBase(Vector3 dockLocalPos, float dockLocalYaw)
        {
            _botLocalPos = dockLocalPos;
            _botLocalYaw = dockLocalYaw;
            _currentPath.Clear();
            _pathWaypointIndex = 0;
            _logic.UnloadBotCargoToStation(VanillaFarmAdapter.IsPlantableSeed);
            _logic.Phase = FarmBotPhase.DockedIdle;
            _idleScanTimer = 0.5f;
            SyncOutputPreview();
            IndustrialNetworkSync.BroadcastMachineState(this);
        }

        private bool AdvanceAlongPath(float dt, float speed)
        {
            if (_currentPath.Count == 0 || _pathWaypointIndex >= _currentPath.Count)
            {
                return true;
            }
            float step = speed * dt;
            while (step > 0.0001f && _pathWaypointIndex < _currentPath.Count)
            {
                FarmPoint2D wp = _currentPath[_pathWaypointIndex];
                float dx = wp.X - _botLocalPos.x;
                float dz = wp.Z - _botLocalPos.z;
                float dist = Mathf.Sqrt(dx * dx + dz * dz);
                if (dist > 0.001f)
                {
                    _botLocalYaw = Mathf.Atan2(dx, dz) * Mathf.Rad2Deg;
                }
                if (dist <= step)
                {
                    _botLocalPos.x = wp.X;
                    _botLocalPos.z = wp.Z;
                    step -= dist;
                    _pathWaypointIndex++;
                }
                else
                {
                    _botLocalPos.x += (dx / dist) * step;
                    _botLocalPos.z += (dz / dist) * step;
                    step = 0f;
                }
            }
            return _pathWaypointIndex >= _currentPath.Count;
        }

        private void MoveBotDirectlyToward(Vector3 targetLocal, float dt, float speed)
        {
            float dx = targetLocal.x - _botLocalPos.x;
            float dz = targetLocal.z - _botLocalPos.z;
            float dist = Mathf.Sqrt(dx * dx + dz * dz);
            if (dist <= 0.001f)
            {
                _botLocalPos = targetLocal;
                return;
            }
            _botLocalYaw = Mathf.Atan2(dx, dz) * Mathf.Rad2Deg;
            float step = Mathf.Min(dist, speed * dt);
            _botLocalPos.x += (dx / dist) * step;
            _botLocalPos.z += (dz / dist) * step;
            _botLocalPos.y = targetLocal.y;
        }

        private void FacePoint2D(float targetX, float targetZ)
        {
            float dx = targetX - _botLocalPos.x;
            float dz = targetZ - _botLocalPos.z;
            if (dx * dx + dz * dz > 0.0001f)
            {
                _botLocalYaw = Mathf.Atan2(dx, dz) * Mathf.Rad2Deg;
            }
        }

        // =========================================================================
        // 客户端指示灯与 3D 预览槽
        // =========================================================================
        private void UpdateStationVisuals(float dt)
        {
            if (filterPreviewSlot != null && filterPreviewSlot.gameObject.activeSelf)
            {
                filterPreviewSlot.transform.Rotate(0f, 52f * dt, 0f, Space.Self);
            }

            if (_statusLedMat != null)
            {
                Color col;
                float em;
                if (_isGridTripped)
                {
                    bool flash = Mathf.Sin(Time.time * 14f) > 0f;
                    col = flash ? new Color(1.0f, 0.16f, 0.06f, 1f) : new Color(0.24f, 0.04f, 0.02f, 1f);
                    em = flash ? 2.2f : 0.2f;
                }
                else if (!_logic.SwitchOn)
                {
                    col = new Color(0.95f, 0.68f, 0.14f, 1f);
                    em = 0.6f;
                }
                else if (!_isPowered)
                {
                    col = new Color(0.65f, 0.14f, 0.14f, 1f);
                    em = 0.35f;
                }
                else if (_logic.Phase == FarmBotPhase.NoFenceStandby || _logic.Phase == FarmBotPhase.PathBlocked)
                {
                    bool pulse = Mathf.Sin(Time.time * 5.5f) > 0f;
                    col = pulse ? new Color(1.0f, 0.72f, 0.12f, 1f) : new Color(0.45f, 0.30f, 0.06f, 1f);
                    em = pulse ? 1.8f : 0.4f;
                }
                else if (_logic.Phase == FarmBotPhase.MovingToPlot
                    || _logic.Phase == FarmBotPhase.WorkingAtPlot
                    || _logic.Phase == FarmBotPhase.ReturningToBase)
                {
                    col = _logic.SpeedTier >= 2
                        ? new Color(0.18f, 0.88f, 1.0f, 1f)
                        : new Color(0.14f, 0.96f, 0.58f, 1f);
                    em = 2.0f;
                }
                else
                {
                    col = new Color(0.14f, 0.72f, 0.48f, 1f);
                    em = 0.9f;
                }
                ApplyLedColor(_statusLedMat, col, em);
            }

            if (_channelLedMat != null)
            {
                ApplyLedColor(_channelLedMat, FarmFenceBeaconNode.GetChannelColor(_logic.FenceChannel), 1.8f);
            }

            if (_filterLedMat != null)
            {
                bool hasFilter = _logic.FilterSeedItemIndex > 0;
                Color fcol = hasFilter ? new Color(0.16f, 0.86f, 1.0f, 1f) : new Color(0.16f, 0.22f, 0.26f, 1f);
                ApplyLedColor(_filterLedMat, fcol, hasFilter ? 1.5f : 0.15f);
            }

            bool poweredActive = _logic.SwitchOn && _isPowered && !_isGridTripped;
            bool botDeployed = _logic.Phase == FarmBotPhase.MovingToPlot
                || _logic.Phase == FarmBotPhase.WorkingAtPlot
                || _logic.Phase == FarmBotPhase.ReturningToBase;

            // 1. 无线电遥测碟形天线（出车追踪机器人方位，待命柔和左右扫频，断电保持静止）
            if (antennaDishPivot != null && poweredActive && dt > 0f)
            {
                if (botDeployed)
                {
                    Transform raftRoot = ResolveRaftRoot();
                    Vector3 botWorld = raftRoot != null
                        ? raftRoot.TransformPoint(_botLocalPos)
                        : transform.TransformPoint(_botLocalPos);
                    Vector3 botInStation = transform.InverseTransformPoint(botWorld);
                    Vector3 dishPos = antennaDishPivot.localPosition;
                    float dx = botInStation.x - dishPos.x;
                    float dz = botInStation.z - dishPos.z;
                    float targetYaw = (dx * dx + dz * dz > 0.01f)
                        ? (Mathf.Atan2(dx, dz) * Mathf.Rad2Deg)
                        : 0f;
                    _antennaYawDeg = Mathf.LerpAngle(_antennaYawDeg, targetYaw, Mathf.Clamp01(dt * 4.5f));
                }
                else
                {
                    _antennaSweepPhase += dt * 0.65f;
                    float sweepTarget = Mathf.Sin(_antennaSweepPhase) * 45f;
                    _antennaYawDeg = Mathf.LerpAngle(_antennaYawDeg, sweepTarget, Mathf.Clamp01(dt * 3.0f));
                }
                antennaDishPivot.localRotation = Quaternion.Euler(0f, _antennaYawDeg, 0f);
            }

            // 2. 后置散热叶轮风扇（供电待命 180 deg/s，出车作业 480 deg/s，断电/跳闸停止）
            if (ventFanPivot != null && poweredActive && dt > 0f)
            {
                float fanSpeed = botDeployed ? 480f : 180f;
                _ventFanAngleDeg = (_ventFanAngleDeg + fanSpeed * dt) % 360f;
                ventFanPivot.localRotation = Quaternion.Euler(0f, 0f, _ventFanAngleDeg);
            }

            // 3. 前部无线感应充电垫发光条（充电停泊翡翠青脉冲 / 出车通道琥珀待命 / 断电熄灭）
            if (_chargingPadMat != null)
            {
                if (!poweredActive)
                {
                    ApplyLedColor(_chargingPadMat, new Color(0.08f, 0.10f, 0.11f, 1f), 0f);
                }
                else if (botDeployed)
                {
                    Color chCol = FarmFenceBeaconNode.GetChannelColor(_logic.FenceChannel);
                    Color standbyCol = Color.Lerp(new Color(0.95f, 0.68f, 0.18f, 1f), chCol, 0.45f);
                    float breathe = 0.60f + 0.40f * Mathf.Sin(Time.time * 2.2f);
                    ApplyLedColor(_chargingPadMat, standbyCol, 0.45f + 0.45f * breathe);
                }
                else
                {
                    float pulse = 0.50f + 0.50f * Mathf.Sin(Time.time * 3.2f);
                    Color chargeCol = Color.Lerp(
                        new Color(0.10f, 0.88f, 0.56f, 1f),
                        new Color(0.14f, 0.94f, 0.88f, 1f),
                        pulse);
                    ApplyLedColor(_chargingPadMat, chargeCol, 0.80f + 1.20f * pulse);
                }
            }
        }

        private static void ApplyLedColor(Material mat, Color col, float emission)
        {
            if (mat == null) return;
            mat.color = col;
            if (mat.HasProperty("_EmissionColor"))
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", col * emission);
            }
        }

        private void SyncFilterPreview()
        {
            if (RuntimeServices.IsServerOnly || filterPreviewSlot == null) return;
            int idx = _logic.FilterSeedItemIndex;
            if (idx == _filterPreviewItemIndex) return;
            _filterPreviewItemIndex = idx;
            if (idx > 0)
            {
                IndustrialItemVisuals.ApplyItemToSlot(filterPreviewSlot, idx);
                filterPreviewSlot.gameObject.SetActive(true);
            }
            else
            {
                filterPreviewSlot.gameObject.SetActive(false);
            }
        }

        private void SyncOutputPreview()
        {
            if (RuntimeServices.IsServerOnly || outputPreviewSlot == null) return;
            int idx = _logic.PeekOutputItem(0);
            if (idx == _outputPreviewItemIndex) return;
            _outputPreviewItemIndex = idx;
            if (idx > 0)
            {
                IndustrialItemVisuals.ApplyItemToSlot(outputPreviewSlot, idx);
                outputPreviewSlot.gameObject.SetActive(true);
            }
            else
            {
                outputPreviewSlot.gameObject.SetActive(false);
            }
        }

        // =========================================================================
        // 物理交互（严格 Action-Only HUD，完整透传转基因 exclusiveString）
        // =========================================================================
        public void HandleControlRayEnter(string controlId) { }

        public void HandleControlRayExit(string controlId)
        {
            RaftGameFacade.HideHud();
        }

        public void HandleControlIsRayed(string controlId)
        {
            if (!_isPlaced || RaftGameFacade.IsAnyMenuOpen)
            {
                return;
            }
            Network_Player localPlayer = RaftGameFacade.LocalPlayer;
            if (localPlayer == null)
            {
                return;
            }
            Item_Base held = RaftGameFacade.GetSelectedHotbarItem(localPlayer);
            if (held != null && held.UniqueName == PluginInfo.ItemNameCableConnector)
            {
                return;
            }

            if (controlId == "PowerToggle")
            {
                if (_isGridTripped)
                {
                    RaftGameFacade.ShowInteractPrompt(LocalizationStore.T("hud.breaker.reset"), localPlayer);
                    if (RaftGameFacade.IsButtonDown("Interact"))
                    {
                        string resetMsg;
                        PowerGridManager.TryResetBreaker(PowerEndpoint.FromNode(this), out resetMsg);
                    }
                    return;
                }
                RaftGameFacade.ShowInteractPrompt(
                    LocalizationStore.T(_logic.SwitchOn ? "hud.farm_bot.power_off" : "hud.farm_bot.power_on"),
                    localPlayer);
                if (RaftGameFacade.IsButtonDown("Interact"))
                {
                    string fb;
                    IndustrialNetworkSync.RequestMachineCommand(this, "toggle_power", null, out fb);
                }
                return;
            }

            if (controlId == "ChannelButton")
            {
                RaftGameFacade.ShowInteractPrompt(LocalizationStore.T("hud.farm_bot.cycle_channel"), localPlayer);
                if (RaftGameFacade.IsButtonDown("Interact"))
                {
                    string fb;
                    IndustrialNetworkSync.RequestMachineCommand(this, "cycle_channel", null, out fb);
                }
                return;
            }

            if (controlId == "FilterBox")
            {
                if (held != null && held.UniqueIndex > 0 && VanillaFarmAdapter.IsPlantableSeed(held.UniqueIndex))
                {
                    RaftGameFacade.ShowInteractPrompt(
                        LocalizationStore.T("hud.farm_bot.set_filter", RaftGameFacade.GetItemDisplayName(held)),
                        localPlayer);
                    if (RaftGameFacade.IsButtonDown("Interact"))
                    {
                        Dictionary<string, string> args = new Dictionary<string, string>();
                        args["item"] = held.UniqueIndex.ToString(CultureInfo.InvariantCulture);
                        string fb;
                        IndustrialNetworkSync.RequestMachineCommand(this, "set_filter", args, out fb);
                    }
                    return;
                }
                if (_logic.FilterSeedItemIndex > 0)
                {
                    RaftGameFacade.ShowInteractPrompt(LocalizationStore.T("hud.farm_bot.clear_filter"), localPlayer);
                    if (RaftGameFacade.IsButtonDown("Interact"))
                    {
                        Dictionary<string, string> args = new Dictionary<string, string>();
                        args["item"] = "0";
                        string fb;
                        IndustrialNetworkSync.RequestMachineCommand(this, "set_filter", args, out fb);
                    }
                    return;
                }
                RaftGameFacade.HideHud();
                return;
            }

            if (controlId == "SeedHatch")
            {
                if (held != null && held.UniqueIndex > 0
                    && _logic.CanAcceptSeedInput(held.UniqueIndex, VanillaFarmAdapter.IsPlantableSeed(held.UniqueIndex)))
                {
                    RaftGameFacade.ShowInteractPrompt(
                        LocalizationStore.T("hud.farm_bot.insert_seed", RaftGameFacade.GetItemDisplayName(held)),
                        localPlayer);
                    if (RaftGameFacade.IsButtonDown("Interact"))
                    {
                        TryManualInsertSeed(localPlayer);
                    }
                    return;
                }
                if (held == null && _logic.SeedCount > 0)
                {
                    RaftGameFacade.ShowInteractPrompt(LocalizationStore.T("hud.farm_bot.take_seed"), localPlayer);
                    if (RaftGameFacade.IsButtonDown("Interact"))
                    {
                        TryManualTakeSeed(localPlayer);
                    }
                    return;
                }
                RaftGameFacade.HideHud();
                return;
            }

            if (controlId == "OutputHatch")
            {
                int peekIdx = _logic.PeekOutputItem(0);
                if (peekIdx > 0 && _logic.OutputCount > 0)
                {
                    Item_Base peekItem = ItemManager.GetItemByIndex(peekIdx);
                    string label = "1 " + RaftGameFacade.GetItemDisplayName(peekItem);
                    RaftGameFacade.ShowInteractPrompt(LocalizationStore.T("hud.farm_bot.take_output", label), localPlayer);
                    if (RaftGameFacade.IsButtonDown("Interact"))
                    {
                        TryManualTakeOutput(localPlayer);
                    }
                    return;
                }
                RaftGameFacade.HideHud();
                return;
            }

            RaftGameFacade.HideHud();
        }

        private void TryManualInsertSeed(Network_Player localPlayer)
        {
            if (localPlayer == null || localPlayer.Inventory == null) return;
            Slot hotbarSlot = localPlayer.Inventory.GetSelectedHotbarSlot();
            if (hotbarSlot == null || hotbarSlot.IsEmpty || hotbarSlot.itemInstance == null || !hotbarSlot.itemInstance.Valid)
            {
                return;
            }
            int itemIdx = hotbarSlot.itemInstance.UniqueIndex;
            string meta = hotbarSlot.itemInstance.exclusiveString;
            if (!_logic.CanAcceptSeedInput(itemIdx, VanillaFarmAdapter.IsPlantableSeed(itemIdx)))
            {
                return;
            }

            Dictionary<string, string> args = new Dictionary<string, string>();
            args["item"] = itemIdx.ToString(CultureInfo.InvariantCulture);
            if (!string.IsNullOrEmpty(meta))
            {
                args["meta"] = Convert.ToBase64String(Encoding.UTF8.GetBytes(meta));
            }
            string fb;
            if (IndustrialNetworkSync.RequestMachineCommand(this, "insert_seed", args, out fb))
            {
                hotbarSlot.RemoveItem(1);
            }
        }

        private void TryManualTakeSeed(Network_Player localPlayer)
        {
            if (localPlayer == null || localPlayer.Inventory == null) return;
            string fb;
            if (IndustrialNetworkSync.RequestMachineCommand(this, "take_seed", null, out fb) && !string.IsNullOrEmpty(fb))
            {
                GrantFeedbackItemToPlayer(localPlayer.Inventory, fb);
            }
        }

        private void TryManualTakeOutput(Network_Player localPlayer)
        {
            if (localPlayer == null || localPlayer.Inventory == null) return;
            string fb;
            if (IndustrialNetworkSync.RequestMachineCommand(this, "take_output", null, out fb) && !string.IsNullOrEmpty(fb))
            {
                GrantFeedbackItemToPlayer(localPlayer.Inventory, fb);
            }
        }

        private static void GrantFeedbackItemToPlayer(Inventory inv, string encodedEntry)
        {
            if (inv == null || string.IsNullOrEmpty(encodedEntry)) return;
            int colon = encodedEntry.IndexOf(':');
            string idxStr = colon > 0 ? encodedEntry.Substring(0, colon) : encodedEntry;
            string meta = null;
            if (colon > 0 && colon < encodedEntry.Length - 1)
            {
                try
                {
                    meta = Encoding.UTF8.GetString(Convert.FromBase64String(encodedEntry.Substring(colon + 1)));
                }
                catch
                {
                    meta = null;
                }
            }
            int idx;
            if (int.TryParse(idxStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out idx) && idx > 0)
            {
                VanillaInventoryCompat.TryAddExact(inv, idx, 1, meta);
            }
        }

        private static string EncodeEntryForFeedback(FarmItemEntry entry)
        {
            string s = entry.ItemIndex.ToString(CultureInfo.InvariantCulture);
            if (!string.IsNullOrEmpty(entry.ExclusiveString))
            {
                s += ":" + Convert.ToBase64String(Encoding.UTF8.GetBytes(entry.ExclusiveString));
            }
            return s;
        }

        public bool HandleWrenchLeftClick(out string toastMessage)
        {
            string fb;
            IndustrialNetworkSync.RequestMachineCommand(this, "cycle_speed", null, out fb);
            toastMessage = null;
            return true;
        }

        // =========================================================================
        // IStatefulMachine 网络同步与存档持久化
        // =========================================================================
        public void WriteState(Dictionary<string, string> data)
        {
            if (data == null) return;
            data["on"] = _logic.SwitchOn ? "1" : "0";
            data["spd"] = _logic.SpeedTier.ToString(CultureInfo.InvariantCulture);
            data["ch"] = _logic.FenceChannel.ToString(CultureInfo.InvariantCulture);
            data["flt"] = _logic.FilterSeedItemIndex.ToString(CultureInfo.InvariantCulture);
            data["ph"] = ((int)_logic.Phase).ToString(CultureInfo.InvariantCulture);
            data["bx"] = _botLocalPos.x.ToString("R", CultureInfo.InvariantCulture);
            data["by"] = _botLocalPos.y.ToString("R", CultureInfo.InvariantCulture);
            data["bz"] = _botLocalPos.z.ToString("R", CultureInfo.InvariantCulture);
            data["byaw"] = _botLocalYaw.ToString("R", CultureInfo.InvariantCulture);
            data["sb"] = _logic.SerializeSeedBuffer();
            data["ob"] = _logic.SerializeOutputBuffer();
            data["bs"] = _logic.SerializeBotSeedCargo();
            data["bh"] = _logic.SerializeBotHarvestCargo();
        }

        public void ApplyState(Dictionary<string, string> data)
        {
            if (data == null) return;
            string raw;
            int iv;
            float fv;
            if (data.TryGetValue("on", out raw)) _logic.SwitchOn = raw != "0";
            if (data.TryGetValue("spd", out raw) && int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out iv))
            {
                _logic.SpeedTier = iv >= 2 ? 2 : 1;
            }
            if (data.TryGetValue("ch", out raw) && int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out iv))
            {
                _logic.FenceChannel = iv & 3;
            }
            if (data.TryGetValue("flt", out raw) && int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out iv))
            {
                _logic.FilterSeedItemIndex = iv > 0 ? iv : 0;
            }
            if (data.TryGetValue("ph", out raw) && int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out iv))
            {
                _logic.Phase = (FarmBotPhase)iv;
            }
            if (data.TryGetValue("bx", out raw) && float.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out fv)) _botLocalPos.x = fv;
            if (data.TryGetValue("by", out raw) && float.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out fv)) _botLocalPos.y = fv;
            if (data.TryGetValue("bz", out raw) && float.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out fv)) _botLocalPos.z = fv;
            if (data.TryGetValue("byaw", out raw) && float.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out fv)) _botLocalYaw = fv;
            if (data.TryGetValue("sb", out raw)) _logic.DeserializeSeedBuffer(raw);
            if (data.TryGetValue("ob", out raw)) _logic.DeserializeOutputBuffer(raw);
            if (data.TryGetValue("bs", out raw)) _logic.DeserializeBotSeedCargo(raw);
            if (data.TryGetValue("bh", out raw)) _logic.DeserializeBotHarvestCargo(raw);

            RefreshFencePolygon(ResolveRaftRoot());
            SyncFilterPreview();
            SyncOutputPreview();
            UpdateStationVisuals(0f);
        }

        public bool ExecuteHostCommand(string command, Dictionary<string, string> args, out string feedback)
        {
            feedback = null;
            if (!_isPlaced) return false;

            if (command == "toggle_power")
            {
                _logic.SwitchOn = !_logic.SwitchOn;
                return true;
            }
            if (command == "cycle_speed")
            {
                _logic.SpeedTier = _logic.SpeedTier >= 2 ? 1 : 2;
                return true;
            }
            if (command == "cycle_channel")
            {
                _logic.FenceChannel = (_logic.FenceChannel + 1) & 3;
                RefreshFencePolygon(ResolveRaftRoot());
                return true;
            }
            if (command == "set_filter")
            {
                int itemIdx = 0;
                string raw;
                if (args != null && args.TryGetValue("item", out raw))
                {
                    int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out itemIdx);
                }
                _logic.FilterSeedItemIndex = itemIdx > 0 ? itemIdx : 0;
                SyncFilterPreview();
                return true;
            }
            if (command == "insert_seed")
            {
                int itemIdx = 0;
                string raw;
                if (args == null || !args.TryGetValue("item", out raw)
                    || !int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out itemIdx)
                    || itemIdx <= 0)
                {
                    return false;
                }
                string meta = null;
                string rawMeta;
                if (args.TryGetValue("meta", out rawMeta) && !string.IsNullOrEmpty(rawMeta))
                {
                    try
                    {
                        meta = Encoding.UTF8.GetString(Convert.FromBase64String(rawMeta));
                    }
                    catch
                    {
                        meta = null;
                    }
                }
                return _logic.TryPushSeedInput(itemIdx, meta, VanillaFarmAdapter.IsPlantableSeed(itemIdx));
            }
            if (command == "take_seed")
            {
                FarmItemEntry entry;
                if (_logic.TryTakeSeedFromStation(out entry))
                {
                    feedback = EncodeEntryForFeedback(entry);
                    return true;
                }
                return false;
            }
            if (command == "take_output")
            {
                FarmItemEntry entry;
                if (_logic.TryPullOutput(0, out entry))
                {
                    feedback = EncodeEntryForFeedback(entry);
                    SyncOutputPreview();
                    return true;
                }
                return false;
            }
            return false;
        }
    }
}
