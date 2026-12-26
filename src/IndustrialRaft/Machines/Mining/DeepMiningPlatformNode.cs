using System;
using System.Collections.Generic;
using System.Globalization;
using IndustrialRaft.Client.Presenters;
using IndustrialRaft.Compat;
using IndustrialRaft.Core;
using IndustrialRaft.Machines.Mining;
using IndustrialRaft.Systems;
using IndustrialRaft.Systems.Fluids;
using IndustrialRaft.Systems.Logistics;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Machines
{
    /// <summary>
    /// 深海自动采矿平台（29054，3×3 中央镂空海面层重型钻探平台）：
    /// - 基于世界 XZ 坐标确定性生成有限储量海底矿脉（多金属结核 / 铁铜富矿 / 热液钛矿脉 / 贫瘠海沟）；
    /// - 内置 320×256 5×5 海底声呐终端，探测周边矿脉与剩余储量；
    /// - 强制接入后方 -Z 原版淡水管网进行钻头冷却，并消耗左侧/手动装填的工业合金钻头（IR_Item_MiningDrillBit）稳定产出矿石（含钛矿）；
    /// - 房主权威采掘、扣除矿脉储量并同步至全员与世界存档。
    /// </summary>
    public sealed class DeepMiningPlatformNode : MonoBehaviour,
        IStatefulMachine, IWrenchInteractable, IMachineDisplayName, IPowerConsumerNode
    {
        public const string TypeId = "DEEPMINE";

        private const float InletRefreshIntervalSeconds = 0.5f;
        private const float DepthProbeIntervalSeconds = 0.6f;

        // 放置锚点位于后方支撑甲板（0,0,0），中央钻井月池相对锚点向前偏移 1 格（+1.5m）伸入镂空水井
        public static readonly Vector3 CenterLocalOffset = new Vector3(0f, 0f, 1.5f);

        private static readonly Vector3 InletAnchorLocal = CenterLocalOffset + new Vector3(0f, 0f, -1.50f);
        private static readonly Vector3 InletOutwardLocal = Vector3.back;
        private static readonly Vector3 InletFlangeProbeLocal = CenterLocalOffset + new Vector3(0f, 0.14f, -2.25f);

        private static readonly DeepSeabedVeinLedger SharedVeinLedger = new DeepSeabedVeinLedger();
        private static bool _cleanupSubscribed;

        public static DeepSeabedVeinLedger GlobalVeinLedger
        {
            get { return SharedVeinLedger; }
        }

        public PowerEndpointKind PowerKind { get { return PowerEndpointKind.DeepMiningPlatform; } }
        public bool IsPowerNodePlaced { get { return _isPlaced; } }
        public Transform PowerNodeTransform { get { return transform; } }
        public bool CanResetPowerBreaker { get { return true; } }
        public bool HasDualPowerLeads { get { return true; } }
        public float CurrentPowerGridDemandW { get { return _logic.ComputeDemandPowerW(_isPlaced, _switchOn); } }
        public void SetGridPowerState(bool powered, bool tripped)
        {
            bool changed = (_isPowered != powered) || (_isGridTripped != tripped);
            _isPowered = powered;
            _isGridTripped = tripped;
            if (changed)
            {
                MarkScreenDirty();
                UpdateVisuals(0f);
            }
        }
        public Vector3 GetPowerWorldCenter() { return GetCableBaseWorldPosition(); }
        public Vector3 GetPowerCableBaseWorldPosition() { return GetCableBaseWorldPosition(); }
        public void GetPowerTerminalPositions(Vector3 towardWorldPoint, out Vector3 posRed, out Vector3 posBlue, out Vector3 posJunction, out Vector3 exitDir)
        {
            Transform t = transform;
            Vector3 c = CenterLocalOffset;
            posRed = t.TransformPoint(c + new Vector3(1.55f, 0.30f, -2.02f));
            posBlue = t.TransformPoint(c + new Vector3(1.75f, 0.30f, -2.02f));
            posJunction = t.TransformPoint(c + new Vector3(1.65f, 0.24f, -2.18f));
            exitDir = (-t.forward - t.up * 0.18f).normalized;
        }

        private Vector3 GetCableBaseWorldPosition()
        {
            return transform.TransformPoint(CenterLocalOffset + new Vector3(1.65f, 0.24f, -2.18f));
        }

        public Renderer screenRenderer;
        public Renderer statusLedRenderer;
        public Transform drillStringPivot;
        public Transform upperDrillColumnPivot;
        public Transform travelingBlockPivot;
        public Transform rotaryTablePivot;
        public Transform crownSheavePivot;
        public Transform coolantFanPivot;
        public Transform waterLevelTransform;

        private readonly DeepMiningLogic _logic = new DeepMiningLogic();
        private FluidTankLogic _waterTank;
        private WaterInletConnectionStatus _waterInletStatus;
        private WaterPipeVisualSyncer _pipeVisualSyncer;

        private bool _isPlaced;
        private bool _switchOn = true;
        private bool _isPowered;
        private bool _isGridTripped;
        private bool _isDeepWater = true;
        private bool _hasWaterPipeConnected;
        private float _inletTimer;
        private float _depthProbeTimer;
        private int _terrainMask;
        private bool _lastDemandingActive;
        private int _currentCellX;
        private int _currentCellZ;

        private AutomationPortNode _drillInPort;
        private AutomationPortNode _outputPort;
        private Material _statusLedMat;
        private DeepMiningScreenPresenter _screenPresenter;

        public DeepMiningLogic Logic { get { return _logic; } }
        public string MachineTypeId { get { return TypeId; } }
        public Transform MachineTransform { get { return transform; } }
        public bool IsPlaced { get { return _isPlaced; } }
        public bool IsSwitchOn { get { return _switchOn; } }
        public bool IsPowered { get { return _isPowered; } }
        public bool IsGridTripped { get { return _isGridTripped; } }
        public bool IsDeepWater { get { return _isDeepWater; } }
        public bool HasWaterPipeConnected { get { return _hasWaterPipeConnected; } }
        public int CurrentCellX { get { return _currentCellX; } }
        public int CurrentCellZ { get { return _currentCellZ; } }
        public bool IsScreenInteractive { get { return _isPlaced && _switchOn && _isPowered && !_isGridTripped; } }
        public bool IsWrenchTargetActive { get { return _isPlaced; } }

        public float FreshWaterAmount
        {
            get
            {
                EnsureWaterTank();
                return _waterTank.CurrentAmount;
            }
        }

        public float FreshWaterCapacity
        {
            get { return DeepMiningLogic.FreshWaterCapacity; }
        }

        public float FreshWaterFillRatio
        {
            get
            {
                EnsureWaterTank();
                return _waterTank.FillRatio;
            }
        }

        public string MachineDisplayName
        {
            get { return LocalizationStore.T("item.deep_mining_platform.name"); }
        }

        private void EnsureWaterTank()
        {
            if (_waterTank == null)
            {
                _waterTank = new FluidTankLogic(FluidRequirementKind.FreshWater, DeepMiningLogic.FreshWaterCapacity);
            }
        }

        private static void EnsureSessionCleanupSubscribed()
        {
            if (_cleanupSubscribed) return;
            _cleanupSubscribed = true;
            RaftGameFacade.OnSessionCleanup += HandleSessionCleanup;
        }

        private static void HandleSessionCleanup()
        {
            SharedVeinLedger.Clear();
        }

        private void Awake()
        {
            EnsureSessionCleanupSubscribed();
            EnsureWaterTank();
            int blockLayer = LayerMask.NameToLayer("Block");
            int interactLayer = LayerMask.NameToLayer("RaycastInteractable");
            int ignoreLayer = LayerMask.NameToLayer("Ignore Raycast");
            _terrainMask = ~0;
            if (blockLayer >= 0) _terrainMask &= ~(1 << blockLayer);
            if (interactLayer >= 0) _terrainMask &= ~(1 << interactLayer);
            if (ignoreLayer >= 0) _terrainMask &= ~(1 << ignoreLayer);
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
            if (_isPlaced) return;
            _isPlaced = true;
            EnsureWaterTank();
            ResolveVisualPartsIfNeeded();
            BindAutomationPorts();
            PowerGridManager.RegisterNode(this);
            MachineStateRegistry.Register(this);

            if (!RuntimeServices.IsServerOnly)
            {
                _pipeVisualSyncer = GetComponent<WaterPipeVisualSyncer>();
                if (_pipeVisualSyncer == null)
                {
                    _pipeVisualSyncer = gameObject.AddComponent<WaterPipeVisualSyncer>();
                }
                if (screenRenderer != null)
                {
                    _screenPresenter = GetComponent<DeepMiningScreenPresenter>();
                    if (_screenPresenter == null)
                    {
                        _screenPresenter = gameObject.AddComponent<DeepMiningScreenPresenter>();
                    }
                    _screenPresenter.Bind(this);
                }
            }

            UpdateCurrentCellAndDepth();
            RefreshWaterInlet(false);
            MarkScreenDirty();
            UpdateVisuals(0f);
        }

        private void OnDestroy()
        {
            if (_isPlaced)
            {
                UnbindAutomationPorts();
                if (_pipeVisualSyncer != null)
                {
                    _pipeVisualSyncer.DisconnectAndRestore();
                }
                MachineStateRegistry.Unregister(this);
                PowerGridManager.UnregisterNode(this);
            }
        }

        private void ResolveVisualPartsIfNeeded()
        {
            if (RuntimeServices.IsServerOnly) return;
            Transform vr = transform.Find("VisualRoot");
            if (vr != null)
            {
                if (screenRenderer == null)
                {
                    Transform scr = vr.Find("Deep_ScreenQuad");
                    if (scr == null) scr = vr.Find("ScreenQuad");
                    if (scr != null) screenRenderer = scr.GetComponent<Renderer>();
                }
                if (statusLedRenderer == null)
                {
                    Transform led = vr.Find("Deep_StatusLed");
                    if (led == null) led = vr.Find("StatusLed");
                    if (led != null) statusLedRenderer = led.GetComponent<Renderer>();
                }
                if (drillStringPivot == null) drillStringPivot = vr.Find("DrillStringPivot");
                if (upperDrillColumnPivot == null) upperDrillColumnPivot = vr.Find("UpperDrillColumnPivot");
                if (travelingBlockPivot == null) travelingBlockPivot = vr.Find("TravelingBlockPivot");
                if (rotaryTablePivot == null) rotaryTablePivot = vr.Find("RotaryTablePivot");
                if (crownSheavePivot == null) crownSheavePivot = vr.Find("CrownSheavePivot");
                if (coolantFanPivot == null) coolantFanPivot = vr.Find("CoolantFanPivot");
                if (waterLevelTransform == null)
                {
                    waterLevelTransform = vr.Find("Deep_CoolantWaterLevel");
                    if (waterLevelTransform == null) waterLevelTransform = vr.Find("CoolantWaterLevel");
                }
            }
            if (statusLedRenderer != null && _statusLedMat == null)
            {
                _statusLedMat = statusLedRenderer.material;
            }
        }

        private void BindAutomationPorts()
        {
            AutomationPortNode[] ports = GetComponentsInChildren<AutomationPortNode>(true);
            for (int i = 0; i < ports.Length; i++)
            {
                AutomationPortNode p = ports[i];
                if (p == null) continue;
                if (p.portTag == "drill_in")
                {
                    _drillInPort = p;
                    _drillInPort.BindAndActivate(this, new DelegateItemPortHandler(
                        CanAcceptDrillPortItem,
                        TryPushDrillPortItem,
                        null,
                        null), IsDrillPortItemInScope);
                }
                else if (p.portTag == "main_out")
                {
                    _outputPort = p;
                    _outputPort.BindAndActivate(this, new DelegateItemPortHandler(
                        null,
                        null,
                        PeekPortOutputItem,
                        TryPullPortOutputItem));
                }
            }
        }

        private void UnbindAutomationPorts()
        {
            if (_drillInPort != null) { _drillInPort.Deactivate(); _drillInPort = null; }
            if (_outputPort != null) { _outputPort.Deactivate(); _outputPort = null; }
        }

        private bool IsDrillPortItemInScope(int itemIndex)
        {
            return itemIndex == PluginInfo.ItemIndexMiningDrillBit;
        }

        private bool CanAcceptDrillPortItem(int itemIndex)
        {
            return _isPlaced && IsDrillPortItemInScope(itemIndex) && _logic.CanAcceptDrillBit;
        }

        private int TryPushDrillPortItem(int itemIndex, int maxCount)
        {
            if (!RaftGameFacade.IsHost || !CanAcceptDrillPortItem(itemIndex) || maxCount <= 0)
            {
                return 0;
            }
            int added = _logic.TryInsertDrillBits(maxCount);
            if (added > 0)
            {
                MarkScreenDirty();
                IndustrialNetworkSync.BroadcastMachineState(this);
            }
            return added;
        }

        private int PeekPortOutputItem(int filterItemIndex)
        {
            string nextName = _logic.PeekOutputItem();
            if (string.IsNullOrEmpty(nextName)) return 0;
            Item_Base item = ItemManager.GetItemByName(nextName);
            if (item == null) return 0;
            if (filterItemIndex != 0 && item.UniqueIndex != filterItemIndex) return 0;
            return item.UniqueIndex;
        }

        private bool TryPullPortOutputItem(int filterItemIndex, out int itemIndex, out int count)
        {
            itemIndex = 0;
            count = 0;
            if (!RaftGameFacade.IsHost) return false;
            int peekIdx = PeekPortOutputItem(filterItemIndex);
            if (peekIdx == 0) return false;
            string pulled;
            if (!_logic.TryDequeueOutput(out pulled)) return false;
            itemIndex = peekIdx;
            count = 1;
            MarkScreenDirty();
            IndustrialNetworkSync.BroadcastMachineState(this);
            return true;
        }

        private void Update()
        {
            if (!_isPlaced) return;

            EnsureWaterTank();

            _inletTimer += Time.deltaTime;
            if (_inletTimer >= InletRefreshIntervalSeconds)
            {
                _inletTimer = 0f;
                RefreshWaterInlet(true);
            }

            _depthProbeTimer += Time.deltaTime;
            if (_depthProbeTimer >= DepthProbeIntervalSeconds)
            {
                _depthProbeTimer = 0f;
                int prevCx = _currentCellX;
                int prevCz = _currentCellZ;
                bool prevDeep = _isDeepWater;
                UpdateCurrentCellAndDepth();
                if (prevCx != _currentCellX || prevCz != _currentCellZ || prevDeep != _isDeepWater)
                {
                    MarkScreenDirty();
                }
            }

            bool powered = _switchOn && _isPowered && !_isGridTripped;
            Raft raft = ComponentManager<Raft>.Value;
            bool anchored = raft != null && raft.IsAnchored;
            // 强制接入淡水管网冷却：未连接有效淡水管道时视为无可用冷却水
            float usableWater = _hasWaterPipeConnected ? _waterTank.CurrentAmount : 0f;

            if (RaftGameFacade.IsHost)
            {
                DeepMiningStatus prevStatus = _logic.LastStatus;
                float waterToConsume;
                string produced;
                bool mined = _logic.StepDrilling(
                    Time.deltaTime,
                    powered,
                    anchored,
                    _isDeepWater,
                    _currentCellX,
                    _currentCellZ,
                    SharedVeinLedger,
                    usableWater,
                    out waterToConsume,
                    out produced);

                if (mined && waterToConsume > 0.01f)
                {
                    _waterTank.TryConsume(waterToConsume);
                }

                bool activeNow = _logic.LastStatus == DeepMiningStatus.Mining
                    || _logic.LastStatus == DeepMiningStatus.Deploying
                    || _logic.LastStatus == DeepMiningStatus.Retracting;
                if (activeNow != _lastDemandingActive)
                {
                    _lastDemandingActive = activeNow;
                    PowerGridManager.RecalculatePowerGrid(0f);
                }

                if (mined || prevStatus != _logic.LastStatus)
                {
                    MarkScreenDirty();
                    IndustrialNetworkSync.BroadcastMachineState(this);
                }
            }
            else
            {
                float ignoredWater;
                string ignoredItem;
                _logic.StepDrilling(
                    Time.deltaTime,
                    powered,
                    anchored,
                    _isDeepWater,
                    _currentCellX,
                    _currentCellZ,
                    SharedVeinLedger,
                    usableWater,
                    out ignoredWater,
                    out ignoredItem);
            }

            UpdateVisuals(Time.deltaTime);
        }

        private void UpdateCurrentCellAndDepth()
        {
            Vector3 pos = transform.TransformPoint(CenterLocalOffset);
            DeepSeabedVeinModel.WorldToCell(pos.x, pos.z, out _currentCellX, out _currentCellZ);

            // 向下探测 22m：若命中非木筏地形碰撞体则视为浅海礁盘，否则视为深海开阔海域
            Vector3 rayOrigin = new Vector3(pos.x, 1.0f, pos.z);
            RaycastHit hit;
            if (Physics.Raycast(rayOrigin, Vector3.down, out hit, 23.0f, _terrainMask, QueryTriggerInteraction.Ignore))
            {
                if (hit.collider != null && hit.collider.GetComponentInParent<Raft>() == null)
                {
                    _isDeepWater = false;
                    return;
                }
            }
            _isDeepWater = true;
        }

        private void RefreshWaterInlet(bool allowHostDraw)
        {
            EnsureWaterTank();
            _waterInletStatus = VanillaFluidSupplyAdapter.EvaluateWaterInletConnection(
                transform,
                InletAnchorLocal,
                InletOutwardLocal,
                InletFlangeProbeLocal);

            bool connected = _waterInletStatus != null && _waterInletStatus.IsPipeConnected;
            if (connected != _hasWaterPipeConnected)
            {
                _hasWaterPipeConnected = connected;
                MarkScreenDirty();
            }

            if (_pipeVisualSyncer != null)
            {
                _pipeVisualSyncer.ApplyStatus(_waterInletStatus);
            }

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
                        MarkScreenDirty();
                        IndustrialNetworkSync.BroadcastMachineState(this);
                    }
                }
            }
        }

        private void UpdateVisuals(float dt)
        {
            if (RuntimeServices.IsServerOnly) return;

            bool poweredActive = _switchOn && _isPowered && !_isGridTripped;
            bool isMining = _logic.LastStatus == DeepMiningStatus.Mining && poweredActive;
            bool isDeploying = _logic.LastStatus == DeepMiningStatus.Deploying && poweredActive;
            bool isRetracting = _logic.LastStatus == DeepMiningStatus.Retracting && poweredActive;
            float drillSpinSpeed = isMining ? 320f : ((isDeploying || isRetracting) ? 110f : 0f);
            float deploy01 = _logic.DrillDeploy01;

            if (drillStringPivot != null)
            {
                float y = Mathf.Lerp(0.85f, -7.2f, deploy01);
                Vector3 lp = drillStringPivot.localPosition;
                lp.y = y;
                drillStringPivot.localPosition = lp;

                if (drillSpinSpeed > 0f)
                {
                    drillStringPivot.Rotate(0f, drillSpinSpeed * dt, 0f, Space.Self);
                }
            }

            if (upperDrillColumnPivot != null && drillSpinSpeed > 0f)
            {
                upperDrillColumnPivot.Rotate(0f, drillSpinSpeed * dt, 0f, Space.Self);
            }

            if (travelingBlockPivot != null)
            {
                Vector3 tlp = travelingBlockPivot.localPosition;
                tlp.y = Mathf.Lerp(3.65f, 1.35f, deploy01);
                travelingBlockPivot.localPosition = tlp;
            }

            if (rotaryTablePivot != null && drillSpinSpeed > 0f)
            {
                rotaryTablePivot.Rotate(0f, drillSpinSpeed * dt, 0f, Space.Self);
            }

            if (crownSheavePivot != null)
            {
                if (isDeploying)
                {
                    crownSheavePivot.Rotate(240f * dt, 0f, 0f, Space.Self);
                }
                else if (isRetracting)
                {
                    crownSheavePivot.Rotate(-240f * dt, 0f, 0f, Space.Self);
                }
            }

            if (coolantFanPivot != null && poweredActive)
            {
                float fanSpeed = (isMining || isDeploying || isRetracting) ? 520f : 180f;
                coolantFanPivot.Rotate(fanSpeed * dt, 0f, 0f, Space.Self);
            }

            if (waterLevelTransform != null)
            {
                EnsureWaterTank();
                float ratio = _waterTank.FillRatio;
                bool vis = ratio > 0.01f;
                if (waterLevelTransform.gameObject.activeSelf != vis)
                {
                    waterLevelTransform.gameObject.SetActive(vis);
                }
                if (vis)
                {
                    Vector3 scl = waterLevelTransform.localScale;
                    scl.y = Mathf.Max(0.02f, ratio);
                    waterLevelTransform.localScale = scl;
                }
            }

            if (_statusLedMat != null)
            {
                Color c;
                if (_isGridTripped) c = new Color(1f, 0.22f, 0.12f, 1f);
                else if (!_switchOn || !_isPowered) c = new Color(0.18f, 0.18f, 0.20f, 1f);
                else if (_logic.LastStatus == DeepMiningStatus.Mining) c = new Color(0.16f, 0.95f, 0.55f, 1f);
                else if (_logic.LastStatus == DeepMiningStatus.Deploying || _logic.LastStatus == DeepMiningStatus.Retracting) c = new Color(0.24f, 0.82f, 1f, 1f);
                else c = new Color(0.95f, 0.72f, 0.16f, 1f);

                _statusLedMat.color = c;
                if (_statusLedMat.HasProperty("_EmissionColor"))
                {
                    _statusLedMat.EnableKeyword("_EMISSION");
                    _statusLedMat.SetColor("_EmissionColor", c * 1.4f);
                }
            }
        }

        private void MarkScreenDirty()
        {
            if (_screenPresenter != null)
            {
                _screenPresenter.MarkDirty();
            }
        }

        // =========================================================================
        // 交互入口
        // =========================================================================

        public void HandleControlInteract(string controlId)
        {
            if (controlId == "PowerToggle")
            {
                if (_isGridTripped)
                {
                    string fb;
                    IndustrialNetworkSync.RequestBreakerReset(PowerEndpoint.FromNode(this), out fb);
                    return;
                }
                string fb2;
                IndustrialNetworkSync.RequestMachineCommand(this, "toggle_power", null, out fb2);
            }
        }

        public void HandleScreenSonarPing()
        {
            string fb;
            IndustrialNetworkSync.RequestMachineCommand(this, "sonar_ping", null, out fb);
        }

        public void HandleScreenToggleMining()
        {
            string fb;
            IndustrialNetworkSync.RequestMachineCommand(this, "toggle_mining", null, out fb);
        }

        public void HandleDrillBayInteract(Network_Player localPlayer, bool shiftHeld)
        {
            if (localPlayer == null || localPlayer.Inventory == null) return;
            Item_Base held = RaftGameFacade.GetSelectedHotbarItem(localPlayer);
            if (held != null && held.UniqueIndex == PluginInfo.ItemIndexMiningDrillBit && _logic.CanAcceptDrillBit)
            {
                int want = shiftHeld ? Math.Min(5, DeepMiningLogic.MaxBufferedDrillBits - _logic.BufferedDrillBits) : 1;
                int owned = VanillaInventoryCompat.CountRealItems(localPlayer.Inventory, PluginInfo.ItemIndexMiningDrillBit);
                int toInsert = Math.Min(want, owned);
                if (toInsert <= 0) return;

                Dictionary<string, string> args = new Dictionary<string, string>();
                args["count"] = toInsert.ToString(CultureInfo.InvariantCulture);
                string fb;
                if (IndustrialNetworkSync.RequestMachineCommand(this, "insert_bit", args, out fb))
                {
                    int inserted;
                    if (int.TryParse(fb, NumberStyles.Integer, CultureInfo.InvariantCulture, out inserted) && inserted > 0)
                    {
                        VanillaInventoryCompat.TryRemoveExact(localPlayer.Inventory, PluginInfo.ItemIndexMiningDrillBit, inserted);
                    }
                }
                return;
            }

            if (_logic.BufferedDrillBits > 0)
            {
                Dictionary<string, string> args = new Dictionary<string, string>();
                args["count"] = shiftHeld ? _logic.BufferedDrillBits.ToString(CultureInfo.InvariantCulture) : "1";
                string fb;
                if (IndustrialNetworkSync.RequestMachineCommand(this, "take_bit", args, out fb))
                {
                    int taken;
                    if (int.TryParse(fb, NumberStyles.Integer, CultureInfo.InvariantCulture, out taken) && taken > 0)
                    {
                        localPlayer.Inventory.AddItem(PluginInfo.ItemNameMiningDrillBit, taken);
                    }
                }
            }
        }

        public void HandleOutputBayInteract(Network_Player localPlayer, bool shiftHeld)
        {
            if (localPlayer == null || _logic.OutputCount <= 0) return;
            Dictionary<string, string> args = new Dictionary<string, string>();
            args["all"] = shiftHeld ? "1" : "0";
            string fb;
            if (IndustrialNetworkSync.RequestMachineCommand(this, "take_output", args, out fb) && !string.IsNullOrEmpty(fb))
            {
                string[] parts = fb.Split('|');
                if (parts.Length == 2)
                {
                    int cnt;
                    if (int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out cnt) && cnt > 0)
                    {
                        Item_Base item = ItemManager.GetItemByName(parts[0]);
                        if (item != null && localPlayer.Inventory != null)
                        {
                            localPlayer.Inventory.AddItem(item.UniqueName, cnt);
                        }
                    }
                }
            }
        }

        public bool HandleWrenchLeftClick(out string toastMessage)
        {
            if (_isGridTripped)
            {
                return IndustrialNetworkSync.RequestBreakerReset(PowerEndpoint.FromNode(this), out toastMessage);
            }
            return IndustrialNetworkSync.RequestMachineCommand(this, "toggle_power", null, out toastMessage);
        }

        // =========================================================================
        // IStatefulMachine
        // =========================================================================

        public void WriteState(Dictionary<string, string> data)
        {
            EnsureWaterTank();
            data["on"] = _switchOn ? "1" : "0";
            data["run"] = _logic.IsMiningEnabled ? "1" : "0";
            data["bits"] = _logic.BufferedDrillBits.ToString(CultureInfo.InvariantCulture);
            data["chg"] = _logic.ActiveBitCharges.ToString(CultureInfo.InvariantCulture);
            data["dep"] = StateCodec.FormatFloat(_logic.DrillDeploy01);
            data["prog"] = StateCodec.FormatFloat(_logic.CycleProgressSeconds);
            data["st"] = ((int)_logic.LastStatus).ToString(CultureInfo.InvariantCulture);
            data["w"] = StateCodec.FormatFloat(_waterTank.CurrentAmount);
            data["out"] = _logic.SerializeOutputBuffer();
            data["veins"] = SharedVeinLedger.Serialize();
        }

        public void ApplyState(Dictionary<string, string> data)
        {
            EnsureWaterTank();
            string raw;
            if (data.TryGetValue("on", out raw)) _switchOn = raw == "1";
            if (data.TryGetValue("run", out raw)) _logic.IsMiningEnabled = raw == "1";
            if (data.TryGetValue("bits", out raw))
            {
                int b;
                if (int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out b)) _logic.BufferedDrillBits = b;
            }
            if (data.TryGetValue("chg", out raw))
            {
                int c;
                if (int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out c)) _logic.ActiveBitCharges = c;
            }
            if (data.TryGetValue("dep", out raw))
            {
                float d;
                if (float.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out d)) _logic.DrillDeploy01 = d;
            }
            if (data.TryGetValue("prog", out raw))
            {
                float p;
                if (float.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out p)) _logic.CycleProgressSeconds = p;
            }
            if (data.TryGetValue("st", out raw))
            {
                int st;
                if (int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out st)) _logic.LastStatus = (DeepMiningStatus)st;
            }
            if (data.TryGetValue("w", out raw))
            {
                float w;
                if (float.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out w)) _waterTank.SetAmount(w);
            }
            if (data.TryGetValue("out", out raw))
            {
                _logic.DeserializeOutputBuffer(raw);
            }
            if (data.TryGetValue("veins", out raw))
            {
                SharedVeinLedger.MergeFromSerialized(raw);
            }

            MarkScreenDirty();
            UpdateVisuals(0f);
        }

        public bool ExecuteHostCommand(string command, Dictionary<string, string> args, out string feedback)
        {
            feedback = string.Empty;
            if (command == "toggle_power")
            {
                _switchOn = !_switchOn;
                PowerGridManager.RecalculatePowerGrid(0f);
                MarkScreenDirty();
                UpdateVisuals(0f);
                return true;
            }
            if (command == "toggle_mining")
            {
                _logic.IsMiningEnabled = !_logic.IsMiningEnabled;
                PowerGridManager.RecalculatePowerGrid(0f);
                MarkScreenDirty();
                return true;
            }
            if (command == "sonar_ping")
            {
                UpdateCurrentCellAndDepth();
                _logic.TriggerSonarPing();
                MarkScreenDirty();
                return true;
            }
            if (command == "insert_bit" && args != null)
            {
                string rawCnt;
                int cnt;
                if (args.TryGetValue("count", out rawCnt)
                    && int.TryParse(rawCnt, NumberStyles.Integer, CultureInfo.InvariantCulture, out cnt) && cnt > 0)
                {
                    int added = _logic.TryInsertDrillBits(cnt);
                    if (added > 0)
                    {
                        feedback = added.ToString(CultureInfo.InvariantCulture);
                        MarkScreenDirty();
                        return true;
                    }
                }
                return false;
            }
            if (command == "take_bit" && args != null)
            {
                string rawCnt;
                int cnt;
                if (args.TryGetValue("count", out rawCnt)
                    && int.TryParse(rawCnt, NumberStyles.Integer, CultureInfo.InvariantCulture, out cnt) && cnt > 0)
                {
                    int taken = _logic.TryTakeDrillBits(cnt);
                    if (taken > 0)
                    {
                        feedback = taken.ToString(CultureInfo.InvariantCulture);
                        MarkScreenDirty();
                        return true;
                    }
                }
                return false;
            }
            if (command == "take_output")
            {
                string first = _logic.PeekOutputItem();
                if (string.IsNullOrEmpty(first)) return false;
                bool takeAll = args != null && args.ContainsKey("all") && args["all"] == "1";
                int maxCount = takeAll ? _logic.PeekFrontSameItemCount() : 1;
                int taken = 0;
                for (int i = 0; i < maxCount; i++)
                {
                    string item;
                    if (_logic.TryDequeueOutput(out item)) taken++;
                }
                if (taken > 0)
                {
                    feedback = first + "|" + taken.ToString(CultureInfo.InvariantCulture);
                    MarkScreenDirty();
                    return true;
                }
                return false;
            }
            return false;
        }
    }
}
