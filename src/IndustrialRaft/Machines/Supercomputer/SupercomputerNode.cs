using System;
using System.Collections.Generic;
using IndustrialRaft.Client.Presenters;
using IndustrialRaft.Compat;
using IndustrialRaft.Core;
using IndustrialRaft.Systems;
using IndustrialRaft.Systems.Config;
using IndustrialRaft.Systems.Fluids;
using IndustrialRaft.Systems.Logistics;
using IndustrialRaft.Systems.TechTree;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Machines
{
    /// <summary>
    /// 超级计算机主控节点（29039，2×2 甲板，TypeId = "SUPCOMP"）：
    /// 1. 初始默认解锁，作为全模组科技树研发中枢（除电缆、连接器与本机外，全部工业科技均通过本机计算解锁）；
    /// 2. 仿照相控阵雷达终端（RadarTerminalNode）交互方式：3D 科技树主屏直点选节点 + 副屏详情遥测 + 实体按键；
    /// 3. 预留标准自动化输入端口（左侧 -X，Y=0.65m，接收传送带送入的 CircuitBoard 电路板）与后置 -Z 水管接口
    ///    （锚点 (+0.75, 0, -0.75)，法兰 (+0.75, 0.14, -1.50)，对接原版水管网供水）；
    /// 4. T1/T2 科技仅耗电与电路板，T3/T4 高级科技须同步消耗冷却水方可推进计算；
    /// 5. 严格遵循 S-C 分离：核心计算与状态同步在双端/房主运行，3D MFD 光栅渲染由 SupercomputerScreenPresenter 在客户端独占。
    /// </summary>
    public sealed class SupercomputerNode : MonoBehaviour,
        IStatefulMachine, IWrenchInteractable, IMachineDisplayName, IPowerConsumerNode
    {
        public PowerEndpointKind PowerKind { get { return PowerEndpointKind.Supercomputer; } }
        public bool IsPowerNodePlaced { get { return IsPlaced; } }
        public Transform PowerNodeTransform { get { return transform; } }
        public bool CanResetPowerBreaker { get { return false; } }
        public bool HasDualPowerLeads { get { return true; } }
        public float CurrentPowerGridDemandW { get { return EffectiveDemandPowerW; } }
        public void SetGridPowerState(bool powered, bool tripped) { SetGridState(powered, tripped); }
        public Vector3 GetPowerWorldCenter() { return GetCableBaseWorldPosition(); }
        public Vector3 GetPowerCableBaseWorldPosition() { return GetCableBaseWorldPosition(); }
        public void GetPowerTerminalPositions(Vector3 towardWorldPoint, out Vector3 posRed, out Vector3 posBlue, out Vector3 posJunction, out Vector3 exitDir)
        {
            Transform t = transform;
            posRed = t.TransformPoint(new Vector3(0.897f, 0.333f, 1.141f));
            posBlue = t.TransformPoint(new Vector3(1.143f, 0.333f, 1.141f));
            posJunction = t.TransformPoint(new Vector3(1.020f, 0.25f, 1.24f));
            exitDir = (t.forward - t.up * 0.20f).normalized;
        }

        public const string TypeId = "SUPCOMP";

        private const float InletRefreshIntervalSeconds = 0.5f;
        private const float HostProgressSyncIntervalSeconds = 0.75f;

        private static readonly Vector3 InletAnchorLocal = new Vector3(
            WaterInletGeometry.SupercomputerInletAnchorX,
            0f,
            WaterInletGeometry.SupercomputerInletAnchorZ);

        private static readonly Vector3 InletOutwardLocal = Vector3.back;

        private static readonly Vector3 InletFlangeProbeLocal = new Vector3(
            WaterInletGeometry.SupercomputerInletAnchorX,
            WaterInletGeometry.SupercomputerInletFlangeY,
            WaterInletGeometry.SupercomputerInletFlangeZ);

        private static readonly List<SupercomputerNode> ActiveInstances = new List<SupercomputerNode>();

        // 视觉引用（由 ClientPrefabVisualDecorator.Supercomputer.cs 绑定，OBJ 与占位模型共用）
        public Renderer mainScreenRenderer;
        public Renderer detailScreenRenderer;
        public Renderer statusLedRenderer;
        public Renderer computeLedRenderer;
        public Transform waterLevelTransform;

        // 配置参数
        private float _activePowerW = SupercomputerLogic.DefaultActivePowerW;
        private float _standbyPowerW = SupercomputerLogic.DefaultStandbyPowerW;
        private float _hashBlocksPerSecond = SupercomputerLogic.DefaultHashBlocksPerSecond;
        private float _waterCapacity = SupercomputerLogic.DefaultWaterCapacity;
        private int _maxBoardBuffer = SupercomputerLogic.DefaultMaxBoardBuffer;

        // 核心逻辑与运行时状态
        private SupercomputerLogic _logic;
        private bool _isPlaced;
        private bool _switchOn = true;
        private bool _isGridPowered;
        private bool _isGridTripped;

        private WaterInletConnectionStatus _waterInletStatus;
        private WaterPipeVisualSyncer _pipeVisualSyncer;
        private float _inletTimer;
        private float _hostSyncTimer;
        private float _lastReportedDemandW = -1f;
        private bool _hasSyncedAudioOnce;

        private SupercomputerScreenPresenter _screenPresenter;

        public string MachineTypeId { get { return TypeId; } }
        public string MachineDisplayName { get { return LocalizationStore.T("item.supercomputer.name"); } }
        public bool IsPlaced { get { return _isPlaced; } }
        public Transform MachineTransform { get { return transform; } }
        public bool IsWrenchTargetActive { get { return _isPlaced; } }

        public bool IsSwitchOn { get { return _switchOn; } }
        public bool IsGridPowered { get { return _isGridPowered; } }
        public bool IsGridTripped { get { return _isGridTripped; } }
        public bool IsDemandingPower { get { return _isPlaced && _switchOn; } }
        public bool IsScreenInteractive { get { return _isPlaced && _switchOn && _isGridPowered && !_isGridTripped; } }

        public SupercomputerLogic Logic
        {
            get
            {
                EnsureLogic();
                return _logic;
            }
        }

        public int BufferedBoards { get { return Logic.BufferedBoards; } }
        public int BufferedAdvancedChips { get { return Logic.BufferedAdvancedChips; } }
        public bool CanAcceptMoreBoards { get { return Logic.CanAcceptBoardItem(TechTreeCatalog.CircuitBoardItemName, 1); } }
        public bool CanAcceptChipItem(string itemUniqueName) { return Logic.CanAcceptBoardItem(itemUniqueName, 1); }

        public bool TryResolveTakeableChip(out string chipItemName, out int availableCount)
        {
            TechNodeDefinition focusNode = null;
            if (HasActiveResearch)
            {
                TechTreeCatalog.TryGetNode(ActiveTechId, out focusNode);
            }
            if (focusNode == null)
            {
                TechTreeCatalog.TryGetNode(SelectedTechId, out focusNode);
            }

            bool preferAdv = focusNode != null && focusNode.RequiresAdvancedChip;
            if (preferAdv)
            {
                if (BufferedAdvancedChips > 0 && !string.IsNullOrEmpty(TechTreeCatalog.AdvancedChipItemName))
                {
                    chipItemName = TechTreeCatalog.AdvancedChipItemName;
                    availableCount = BufferedAdvancedChips;
                    return true;
                }
                if (BufferedBoards > 0 && !string.IsNullOrEmpty(TechTreeCatalog.CircuitBoardItemName))
                {
                    chipItemName = TechTreeCatalog.CircuitBoardItemName;
                    availableCount = BufferedBoards;
                    return true;
                }
            }
            else
            {
                if (BufferedBoards > 0 && !string.IsNullOrEmpty(TechTreeCatalog.CircuitBoardItemName))
                {
                    chipItemName = TechTreeCatalog.CircuitBoardItemName;
                    availableCount = BufferedBoards;
                    return true;
                }
                if (BufferedAdvancedChips > 0 && !string.IsNullOrEmpty(TechTreeCatalog.AdvancedChipItemName))
                {
                    chipItemName = TechTreeCatalog.AdvancedChipItemName;
                    availableCount = BufferedAdvancedChips;
                    return true;
                }
            }

            chipItemName = string.Empty;
            availableCount = 0;
            return false;
        }
        public bool HasActiveResearch { get { return Logic.HasActiveResearch; } }
        public string SelectedTechId { get { return Logic.SelectedTechId; } }
        public string ActiveTechId { get { return Logic.ActiveTechId; } }
        public float ActiveProgress01 { get { return Logic.ActiveProgress01; } }
        public int PanX { get { return Logic.PanX; } }
        public int PanY { get { return Logic.PanY; } }
        public float WaterFillRatio { get { return Logic.WaterTank.FillRatio; } }
        public float WaterAmount { get { return Logic.WaterTank.CurrentAmount; } }
        public float WaterCapacity { get { return Logic.WaterTank.Capacity; } }
        public bool IsWaterPipeConnected { get { return _waterInletStatus != null && _waterInletStatus.IsPipeConnected; } }
        public bool HasWaterPipeSource { get { return _waterInletStatus != null && _waterInletStatus.HasWaterSource; } }

        public bool CanStartSelectedResearch
        {
            get
            {
                return !HasActiveResearch && TechTreeRuntime.State.CanStartResearch(Logic.SelectedTechId);
            }
        }

        public bool CanAcceptWater(FluidKind kind)
        {
            return Logic.WaterTank.Accepts(kind) && !Logic.WaterTank.IsFull;
        }

        public float ActivePowerW { get { EnsureLogic(); return _activePowerW; } }
        public float HashBlocksPerSecond { get { EnsureLogic(); return _hashBlocksPerSecond; } }
        public float ComputedHashBlocks { get { return Logic.ComputedHashBlocks; } }

        public float EffectiveDemandPowerW
        {
            get
            {
                return Logic.ComputeDemandPowerW(_isPlaced, _switchOn, _activePowerW, _standbyPowerW);
            }
        }

        public Vector3 GetCableBaseWorldPosition()
        {
            // 前右底座接线柱位置（对齐模型 PowerBlock_TerminalBlock_Housing 中心 X=1.020, Z=1.100）
            return transform.TransformPoint(new Vector3(1.020f, DeckCableNode.CableCenterHeight, 1.100f));
        }

        public static void ClearStaticCache()
        {
            ActiveInstances.Clear();
        }

        public static void NotifyTechTreeChanged()
        {
            for (int i = ActiveInstances.Count - 1; i >= 0; i--)
            {
                SupercomputerNode node = ActiveInstances[i];
                if (node == null)
                {
                    ActiveInstances.RemoveAt(i);
                    continue;
                }
                if (node._isPlaced)
                {
                    node.MarkScreensDirty();
                }
            }
        }

        private void ApplyConfig()
        {
            SupercomputerConfig cfg = GameConfigStore.GetSupercomputerConfig();
            if (cfg != null)
            {
                if (cfg.ActivePowerW > 0f) _activePowerW = cfg.ActivePowerW;
                if (cfg.StandbyPowerW > 0f) _standbyPowerW = cfg.StandbyPowerW;
                if (cfg.HashBlocksPerSecond > 0f) _hashBlocksPerSecond = cfg.HashBlocksPerSecond;
                if (cfg.WaterCapacity > 0f) _waterCapacity = cfg.WaterCapacity;
                if (cfg.MaxBoardBuffer > 0) _maxBoardBuffer = cfg.MaxBoardBuffer;
            }
        }

        private void EnsureLogic()
        {
            if (_logic == null)
            {
                ApplyConfig();
                _logic = new SupercomputerLogic(_waterCapacity, _maxBoardBuffer);
            }
        }

        private void Awake()
        {
            EnsureLogic();
        }

        private void Start()
        {
            Block blk = GetComponent<Block>();
            if (!_isPlaced && blk != null && blk.hasBeenPlaced)
            {
                ActivateMachine();
            }
        }

        public void OnBlockPlaced()
        {
            ActivateMachine();
        }

        public void OnBlockPlacedInterface()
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
            EnsureLogic();
            TechTreeRuntime.EnsureInitialized();

            if (!ActiveInstances.Contains(this))
            {
                ActiveInstances.Add(this);
            }

            MachineStateRegistry.Register(this);
            PowerGridManager.RegisterNode(this);
            VanillaFluidSupplyAdapter.RegisterMachineInlet(transform, InletAnchorLocal, InletOutwardLocal, InletFlangeProbeLocal);

            // 绑定左侧标准传送带输入接口（接收电路板 CircuitBoard）
            AutomationPortNode[] ports = GetComponentsInChildren<AutomationPortNode>(true);
            for (int i = 0; i < ports.Length; i++)
            {
                if (ports[i] != null && string.Equals(ports[i].portTag, "main_in", StringComparison.OrdinalIgnoreCase))
                {
                    ports[i].BindAndActivate(this, new DelegateItemPortHandler(
                        CanAcceptAutomationItem,
                        TryPushAutomationItem,
                        null,
                        null), IsAutomationItemInScope);
                }
            }

            if (RuntimeServices.HasClient)
            {
                _pipeVisualSyncer = WaterPipeVisualSyncer.AttachIfClient(this);
                _screenPresenter = GetComponent<SupercomputerScreenPresenter>();
                if (_screenPresenter == null)
                {
                    _screenPresenter = gameObject.AddComponent<SupercomputerScreenPresenter>();
                }
                _screenPresenter.Bind(this);
            }

            RefreshWaterInlet(false);
            MarkScreensDirty();
        }

        private void OnDestroy()
        {
            ActiveInstances.Remove(this);
            if (_isPlaced)
            {
                ReturnBufferedBoardsOnDestroy();
                VanillaFluidSupplyAdapter.UnregisterMachineInlet(transform);
                if (_pipeVisualSyncer != null)
                {
                    _pipeVisualSyncer.DisconnectAndRestore();
                }
                MachineStateRegistry.Unregister(this);
                PowerGridManager.UnregisterNode(this);
                RuntimeServices.Audio.ReleaseMachineAudio(this);
            }
        }

        public void SetGridState(bool isPowered, bool isTripped)
        {
            if (_isGridPowered != isPowered || _isGridTripped != isTripped)
            {
                _isGridPowered = isPowered;
                _isGridTripped = isTripped;
                MarkScreensDirty();
            }
        }

        public void MarkScreensDirty()
        {
            if (_screenPresenter != null)
            {
                _screenPresenter.MarkDirty();
            }
        }

        private bool IsAutomationItemInScope(int itemIndex)
        {
            if (itemIndex == 0)
            {
                return false;
            }
            Item_Base item = ItemManager.GetItemByIndex(itemIndex);
            return item != null && TechTreeCatalog.IsSupportedChipItem(item.UniqueName);
        }

        private bool CanAcceptAutomationItem(int itemIndex)
        {
            if (!_isPlaced || itemIndex == 0)
            {
                return false;
            }
            Item_Base item = ItemManager.GetItemByIndex(itemIndex);
            return item != null && Logic.CanAcceptBoardItem(item.UniqueName, 1);
        }

        private int TryPushAutomationItem(int itemIndex, int maxCount)
        {
            if (!_isPlaced || !RaftGameFacade.IsHost || itemIndex == 0 || maxCount <= 0)
            {
                return 0;
            }
            Item_Base item = ItemManager.GetItemByIndex(itemIndex);
            if (item == null || !TechTreeCatalog.IsSupportedChipItem(item.UniqueName))
            {
                return 0;
            }
            int space = Logic.MaxBoardBuffer - Logic.GetBufferedChips(item.UniqueName);
            int toPush = Mathf.Min(space, maxCount);
            if (toPush <= 0 || !Logic.TryPushBoards(item.UniqueName, toPush))
            {
                return 0;
            }
            MarkScreensDirty();
            IndustrialNetworkSync.BroadcastMachineState(this);
            return toPush;
        }

        private void Update()
        {
            if (!_isPlaced)
            {
                return;
            }

            EnsureLogic();
            float dt = Time.deltaTime;

            // 1. 定期刷新后置水管连接状态，并由房主自动从管网抽水
            _inletTimer += dt;
            if (_inletTimer >= InletRefreshIntervalSeconds)
            {
                _inletTimer = 0f;
                RefreshWaterInlet(true);
            }

            // 2. 房主权威推进科研计算
            bool isComputingNow = false;
            if (RaftGameFacade.IsHost && dt > 0f && Time.timeScale > 0f)
            {
                SupercomputerStallReason prevStall = _logic.LastStallReason;
                SupercomputerTickResult tickRes = _logic.TickCompute(
                    dt,
                    _hashBlocksPerSecond,
                    _switchOn,
                    _isGridPowered,
                    _isGridTripped,
                    TechTreeRuntime.State);
                isComputingNow = tickRes.IsComputing;

                if (tickRes.CompletedTech)
                {
                    TechTreeRuntime.UnlockTech(tickRes.CompletedTechId, true);
                    PowerGridManager.RecalculatePowerGrid(0f);
                    IndustrialNetworkSync.BroadcastMachineState(this);
                    RuntimeServices.Audio.PlayOneShot3D(
                        "supercomputer_tech_unlock.wav", transform.position, 0.85f, 2.0f, 18.0f, 0.01f);
                    MarkScreensDirty();
                }
                else
                {
                    bool stateChanged = tickRes.ConsumedBoard || (prevStall != _logic.LastStallReason);
                    if (tickRes.IsComputing)
                    {
                        _hostSyncTimer += dt;
                        if (_hostSyncTimer >= HostProgressSyncIntervalSeconds)
                        {
                            _hostSyncTimer = 0f;
                            stateChanged = true;
                        }
                    }
                    else
                    {
                        _hostSyncTimer = 0f;
                    }

                    if (stateChanged)
                    {
                        MarkScreensDirty();
                        if (IndustrialNetworkSync.HasRemotePlayers())
                        {
                            IndustrialNetworkSync.BroadcastMachineState(this);
                        }
                    }
                }
            }
            else
            {
                isComputingNow = _switchOn && _isGridPowered && !_isGridTripped
                    && _logic.HasActiveResearch
                    && _logic.LastStallReason == SupercomputerStallReason.None;
            }

            // 3. 若功耗挡位变动（待机 <-> 计算 / 暂停），及时触发电网重算
            float curDemand = EffectiveDemandPowerW;
            if (Mathf.Abs(curDemand - _lastReportedDemandW) > 0.5f)
            {
                _lastReportedDemandW = curDemand;
                PowerGridManager.RecalculatePowerGrid(0f);
            }

            // 4. 3D 音频（计算期间循环播放服务器散热风扇声）
            RuntimeServices.Audio.SyncMachineLoop(
                this,
                "supercomputer_fan_loop.wav",
                isComputingNow,
                !_hasSyncedAudioOnce,
                TypeId,
                3,
                0.55f,
                2.0f,
                16.0f,
                1.0f);
            _hasSyncedAudioOnce = true;
        }

        private void RefreshWaterInlet(bool allowHostDraw)
        {
            EnsureLogic();
            bool prevConnected = IsWaterPipeConnected;
            bool prevSource = HasWaterPipeSource;

            _waterInletStatus = VanillaFluidSupplyAdapter.EvaluateWaterInletConnection(
                transform,
                InletAnchorLocal,
                InletOutwardLocal,
                InletFlangeProbeLocal);

            if (_pipeVisualSyncer != null)
            {
                _pipeVisualSyncer.ApplyStatus(_waterInletStatus);
            }

            if (allowHostDraw
                && RaftGameFacade.IsHost
                && _waterInletStatus != null
                && _waterInletStatus.HasWaterSource
                && !_logic.WaterTank.IsFull)
            {
                float drawn = _waterInletStatus.TryDrawFreshWater(_logic.WaterTank.RemainingSpace);
                if (drawn > 0.01f)
                {
                    float added = _logic.WaterTank.TryAdd(FluidKind.FreshWater, drawn);
                    if (added > 0.01f)
                    {
                        MarkScreensDirty();
                        if (IndustrialNetworkSync.HasRemotePlayers())
                        {
                            IndustrialNetworkSync.BroadcastMachineState(this);
                        }
                    }
                }
            }

            if (prevConnected != IsWaterPipeConnected || prevSource != HasWaterPipeSource)
            {
                MarkScreensDirty();
            }
        }

        // ==================== 玩家交互入口（经房主权威同步） ====================

        public void HandleControlInteract(string controlId, bool shiftHeld)
        {
            if (!_isPlaced || string.IsNullOrEmpty(controlId))
            {
                return;
            }

            string cmd = null;
            Dictionary<string, string> cmdArgs = null;
            int panMult = shiftHeld ? 2 : 1;
            if (controlId == "PowerToggle")
            {
                cmd = "power_toggle";
            }
            else if (controlId == "PanUp")
            {
                cmd = "pan";
                cmdArgs = new Dictionary<string, string>(StringComparer.Ordinal);
                cmdArgs["dx"] = "0";
                cmdArgs["dy"] = StateCodec.FormatInt(-SupercomputerLogic.PanStepY * panMult);
            }
            else if (controlId == "PanDown")
            {
                cmd = "pan";
                cmdArgs = new Dictionary<string, string>(StringComparer.Ordinal);
                cmdArgs["dx"] = "0";
                cmdArgs["dy"] = StateCodec.FormatInt(SupercomputerLogic.PanStepY * panMult);
            }
            else if (controlId == "PanLeft")
            {
                cmd = "pan";
                cmdArgs = new Dictionary<string, string>(StringComparer.Ordinal);
                cmdArgs["dx"] = StateCodec.FormatInt(-SupercomputerLogic.PanStepX * panMult);
                cmdArgs["dy"] = "0";
            }
            else if (controlId == "PanRight")
            {
                cmd = "pan";
                cmdArgs = new Dictionary<string, string>(StringComparer.Ordinal);
                cmdArgs["dx"] = StateCodec.FormatInt(SupercomputerLogic.PanStepX * panMult);
                cmdArgs["dy"] = "0";
            }
            else if (controlId == "NodePrev")
            {
                cmd = "node_prev";
            }
            else if (controlId == "NodeNext")
            {
                cmd = "node_next";
            }
            else if (controlId == "StartCancel")
            {
                cmd = "start_cancel";
            }

            if (!string.IsNullOrEmpty(cmd))
            {
                string feedback;
                if (IndustrialNetworkSync.RequestMachineCommand(this, cmd, cmdArgs, out feedback))
                {
                    RuntimeServices.Audio.PlayOneShot3D(
                        "shared_rotary_click.wav", transform.position, 0.65f, 1.5f, 12.0f, 0.04f);
                }
            }
        }

        public void HandleScreenNodeClick(string techId, bool shiftHeld)
        {
            if (!_isPlaced || !IsScreenInteractive || string.IsNullOrEmpty(techId))
            {
                return;
            }

            Dictionary<string, string> args = new Dictionary<string, string>(StringComparer.Ordinal);
            args["tech"] = techId;
            args["start"] = shiftHeld ? "1" : "0";
            string feedback;
            if (IndustrialNetworkSync.RequestMachineCommand(this, "select_node", args, out feedback))
            {
                RuntimeServices.Audio.PlayOneShot3D(
                    "shared_rotary_click.wav", transform.position, 0.55f, 1.5f, 12.0f, 0.04f);
            }
        }

        public void HandleChipBayInteract(Network_Player player, bool shiftHeld)
        {
            if (!_isPlaced || player == null || player.Inventory == null)
            {
                return;
            }

            Item_Base held = RaftGameFacade.GetSelectedHotbarItem(player);
            if (held != null
                && TechTreeCatalog.IsSupportedChipItem(held.UniqueName)
                && CanAcceptChipItem(held.UniqueName))
            {
                int space = _maxBoardBuffer - Logic.GetBufferedChips(held.UniqueName);
                int available = VanillaInventoryCompat.CountRealItems(player.Inventory, held.UniqueIndex);
                int toInsert = shiftHeld ? Mathf.Min(space, available) : Mathf.Min(1, Mathf.Min(space, available));
                if (toInsert <= 0)
                {
                    return;
                }

                int removed = VanillaInventoryCompat.TryRemoveExact(player.Inventory, held.UniqueIndex, toInsert);
                if (removed <= 0)
                {
                    return;
                }

                Dictionary<string, string> args = new Dictionary<string, string>(StringComparer.Ordinal);
                args["item"] = held.UniqueName;
                args["count"] = StateCodec.FormatInt(removed);
                string feedback;
                IndustrialNetworkSync.RequestMachineCommand(this, "insert_board", args, out feedback);
                RuntimeServices.Audio.PlayOneShot3D(
                    "shared_rotary_click.wav", transform.position, 0.60f, 1.5f, 12.0f, 0.03f);
                return;
            }

            string takeChipName;
            int takeAvailable;
            if (TryResolveTakeableChip(out takeChipName, out takeAvailable))
            {
                Item_Base chipItem = ItemManager.GetItemByName(takeChipName);
                if (chipItem == null)
                {
                    return;
                }
                int chipIndex = chipItem.UniqueIndex;
                int toTake = shiftHeld ? takeAvailable : 1;
                if (!VanillaInventoryCompat.CanAccept(player.Inventory, chipIndex))
                {
                    return;
                }

                Dictionary<string, string> args = new Dictionary<string, string>(StringComparer.Ordinal);
                args["item"] = takeChipName;
                args["count"] = StateCodec.FormatInt(toTake);
                string feedback;
                if (IndustrialNetworkSync.RequestMachineCommand(this, "take_board", args, out feedback))
                {
                    int taken = toTake;
                    if (!string.IsNullOrEmpty(feedback))
                    {
                        int parsed;
                        if (int.TryParse(feedback, out parsed) && parsed > 0)
                        {
                            taken = parsed;
                        }
                    }
                    VanillaInventoryCompat.TryAddExact(player.Inventory, chipIndex, taken);
                    RuntimeServices.Audio.PlayOneShot3D(
                        "shared_rotary_click.wav", transform.position, 0.60f, 1.5f, 12.0f, 0.03f);
                }
            }
        }

        public void HandleWaterInletInteract(Network_Player player, bool shiftHeld)
        {
            if (!_isPlaced || player == null || player.Inventory == null)
            {
                return;
            }

            Slot activeSlot = player.Inventory.GetSelectedHotbarSlot();
            ItemInstance held = activeSlot != null ? activeSlot.itemInstance : null;
            FluidContainerSpec spec;
            if (held == null || !held.Valid || held.baseItem == null
                || !FluidContainerCatalog.TryGetSpec(held.baseItem.UniqueName, out spec)
                || !CanAcceptWater(spec.Kind))
            {
                return;
            }

            int pours = shiftHeld ? Mathf.Max(1, held.Uses) : 1;
            int actualPours = 0;
            float remainingSpace = Logic.WaterTank.RemainingSpace;
            while (actualPours < pours && remainingSpace > 0.5f && held.Uses > 0)
            {
                actualPours++;
                remainingSpace -= spec.UnitsPerUse;
                if (held.Uses > 1)
                {
                    held.Uses--;
                }
                else
                {
                    if (!string.IsNullOrEmpty(spec.EmptyItemName))
                    {
                        Item_Base emptyItem = ItemManager.GetItemByName(spec.EmptyItemName);
                        if (emptyItem != null && activeSlot != null)
                        {
                            activeSlot.SetItem(new ItemInstance(emptyItem, 1, emptyItem.MaxUses));
                        }
                    }
                    else
                    {
                        player.Inventory.RemoveItem(held.baseItem.UniqueName, 1);
                    }
                    break;
                }
            }

            if (actualPours <= 0)
            {
                return;
            }

            float addedUnits = actualPours * spec.UnitsPerUse;
            Dictionary<string, string> args = new Dictionary<string, string>(StringComparer.Ordinal);
            args["amount"] = StateCodec.FormatFloat(addedUnits);
            args["kind"] = StateCodec.FormatInt((int)spec.Kind);
            string feedback;
            IndustrialNetworkSync.RequestMachineCommand(this, "add_water", args, out feedback);
        }

        public bool HandleWrenchLeftClick(out string toastMessage)
        {
            return IndustrialNetworkSync.RequestMachineCommand(this, "power_toggle", null, out toastMessage);
        }

        private void ReturnBufferedBoardsOnDestroy()
        {
            if (_logic == null || RaftGameFacade.InMenuScene || RaftGameFacade.IsGameLoading)
            {
                return;
            }

            Network_Player localPlayer = RaftGameFacade.LocalPlayer;
            if (localPlayer == null || localPlayer.Inventory == null)
            {
                return;
            }

            if (_logic.BufferedBoards > 0)
            {
                int count = _logic.TryPopBoards(TechTreeCatalog.CircuitBoardItemName, _logic.BufferedBoards);
                Item_Base boardItem = count > 0 ? ItemManager.GetItemByName(TechTreeCatalog.CircuitBoardItemName) : null;
                if (boardItem != null)
                {
                    VanillaInventoryCompat.TryAddExact(localPlayer.Inventory, boardItem.UniqueIndex, count);
                }
            }

            if (_logic.BufferedAdvancedChips > 0)
            {
                int advCount = _logic.TryPopBoards(TechTreeCatalog.AdvancedChipItemName, _logic.BufferedAdvancedChips);
                Item_Base advItem = advCount > 0 ? ItemManager.GetItemByName(TechTreeCatalog.AdvancedChipItemName) : null;
                if (advItem != null)
                {
                    VanillaInventoryCompat.TryAddExact(localPlayer.Inventory, advItem.UniqueIndex, advCount);
                }
            }
        }

        // ==================== IStatefulMachine 持久化与房主权威指令 ====================

        public void WriteState(Dictionary<string, string> data)
        {
            EnsureLogic();
            data["on"] = StateCodec.FormatBool(_switchOn);
            data["sel"] = _logic.SelectedTechId ?? string.Empty;
            data["act"] = _logic.ActiveTechId ?? string.Empty;
            data["hash"] = StateCodec.FormatFloat(_logic.ComputedHashBlocks);
            data["bc"] = StateCodec.FormatInt(_logic.BoardsConsumed);
            data["buf"] = StateCodec.FormatInt(_logic.BufferedBoards);
            data["abuf"] = StateCodec.FormatInt(_logic.BufferedAdvancedChips);
            data["wat"] = StateCodec.FormatFloat(_logic.WaterTank.CurrentAmount);
            data["stl"] = StateCodec.FormatInt((int)_logic.LastStallReason);
            data["px"] = StateCodec.FormatInt(_logic.PanX);
            data["py"] = StateCodec.FormatInt(_logic.PanY);
        }

        public void ApplyState(Dictionary<string, string> data)
        {
            EnsureLogic();
            bool on = StateCodec.GetBool(data, "on", _switchOn);
            string sel = StateCodec.GetString(data, "sel", _logic.SelectedTechId);
            string act = StateCodec.GetString(data, "act", _logic.ActiveTechId);
            float hash = StateCodec.GetFloat(data, "hash", _logic.ComputedHashBlocks);
            int bc = StateCodec.GetInt(data, "bc", _logic.BoardsConsumed);
            int buf = StateCodec.GetInt(data, "buf", _logic.BufferedBoards);
            int abuf = StateCodec.GetInt(data, "abuf", _logic.BufferedAdvancedChips);
            float wat = StateCodec.GetFloat(data, "wat", _logic.WaterTank.CurrentAmount);
            SupercomputerStallReason stl = (SupercomputerStallReason)StateCodec.GetInt(data, "stl", (int)_logic.LastStallReason);
            int px = StateCodec.GetInt(data, "px", _logic.PanX);
            int py = StateCodec.GetInt(data, "py", _logic.PanY);

            bool switchChanged = (_switchOn != on);
            _switchOn = on;
            _logic.LoadPersistedState(sel, act, hash, bc, buf, wat, stl, abuf, px, py);

            if (switchChanged)
            {
                PowerGridManager.RecalculatePowerGrid(0f);
            }
            MarkScreensDirty();
        }

        public bool ExecuteHostCommand(string command, Dictionary<string, string> args, out string feedback)
        {
            EnsureLogic();
            feedback = string.Empty;

            if (command == "power_toggle")
            {
                _switchOn = !_switchOn;
                PowerGridManager.RecalculatePowerGrid(0f);
                MarkScreensDirty();
                return true;
            }

            if (command == "pan")
            {
                int dx = args != null ? StateCodec.GetInt(args, "dx", 0) : 0;
                int dy = args != null ? StateCodec.GetInt(args, "dy", 0) : 0;
                if (_logic.PanBy(dx, dy))
                {
                    MarkScreensDirty();
                    return true;
                }
                return false;
            }

            if (command == "node_prev")
            {
                _logic.StepSelection(-1);
                _logic.EnsureNodeVisible(_logic.SelectedTechId);
                MarkScreensDirty();
                return true;
            }

            if (command == "node_next")
            {
                _logic.StepSelection(1);
                _logic.EnsureNodeVisible(_logic.SelectedTechId);
                MarkScreensDirty();
                return true;
            }

            if (command == "select_node")
            {
                string techId = args != null ? StateCodec.GetString(args, "tech", string.Empty) : string.Empty;
                bool alsoStart = args != null && StateCodec.GetBool(args, "start", false);
                bool changed = _logic.SelectNode(techId);
                if (alsoStart && _logic.TryStartResearch(techId, TechTreeRuntime.State))
                {
                    changed = true;
                    PowerGridManager.RecalculatePowerGrid(0f);
                }
                if (changed)
                {
                    MarkScreensDirty();
                }
                return changed;
            }

            if (command == "start_cancel")
            {
                bool changed;
                if (_logic.HasActiveResearch)
                {
                    changed = _logic.CancelResearch();
                }
                else
                {
                    changed = _logic.TryStartResearch(_logic.SelectedTechId, TechTreeRuntime.State);
                }
                if (changed)
                {
                    PowerGridManager.RecalculatePowerGrid(0f);
                    MarkScreensDirty();
                }
                return changed;
            }

            if (command == "insert_board")
            {
                string itemName = args != null
                    ? StateCodec.GetString(args, "item", TechTreeCatalog.CircuitBoardItemName)
                    : TechTreeCatalog.CircuitBoardItemName;
                int count = args != null ? StateCodec.GetInt(args, "count", 1) : 1;
                if (count > 0 && _logic.TryPushBoards(itemName, count))
                {
                    MarkScreensDirty();
                    return true;
                }
                return false;
            }

            if (command == "take_board")
            {
                string itemName = args != null
                    ? StateCodec.GetString(args, "item", TechTreeCatalog.CircuitBoardItemName)
                    : TechTreeCatalog.CircuitBoardItemName;
                int count = args != null ? StateCodec.GetInt(args, "count", 1) : 1;
                int popped = _logic.TryPopBoards(itemName, count);
                if (popped > 0)
                {
                    feedback = StateCodec.FormatInt(popped);
                    MarkScreensDirty();
                    return true;
                }
                return false;
            }

            if (command == "add_water")
            {
                float amount = args != null ? StateCodec.GetFloat(args, "amount", 0f) : 0f;
                FluidKind kind = (FluidKind)(args != null ? StateCodec.GetInt(args, "kind", (int)FluidKind.FreshWater) : (int)FluidKind.FreshWater);
                if (amount > 0f && _logic.WaterTank.TryAdd(kind, amount) > 0.01f)
                {
                    MarkScreensDirty();
                    return true;
                }
                return false;
            }

            return false;
        }
    }
}
