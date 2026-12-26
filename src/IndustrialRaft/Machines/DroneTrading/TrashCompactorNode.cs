using System.Collections.Generic;
using IndustrialRaft.Compat;
using IndustrialRaft.Core;
using IndustrialRaft.Machines.DroneTrading;
using IndustrialRaft.Systems;
using IndustrialRaft.Systems.Logistics;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Machines
{
    /// <summary>
    /// 工业垃圾压缩机主控节点（29047，2×3 甲板，TypeId = "COMPACT"）：
    /// 1. 回收积分规则由 assets/config/trash_compactor.json 驱动，参照原版回收机数据；
    /// 2. 后置 -Z 传送带输入口（Y=0.65m）接收可回收材料，前置 +Z 传送带输出口（Y=0.65m）输出垃圾块（原版 Trashcube）；
    /// 3. 严格 Action-Only HUD，状态通过 3D 液压压头动画、料仓填充高度、成品垃圾块堆叠与状态指示灯呈现。
    /// </summary>
    public sealed class TrashCompactorNode : MonoBehaviour,
        IStatefulMachine, IWrenchInteractable, IMachineDisplayName, IPowerConsumerNode
    {
        public const string TypeId = "COMPACT";
        private const float HostSyncIntervalSeconds = 1.0f;

        public PowerEndpointKind PowerKind { get { return PowerEndpointKind.TrashCompactor; } }
        public bool IsPowerNodePlaced { get { return _isPlaced; } }
        public Transform PowerNodeTransform { get { return transform; } }
        public bool CanResetPowerBreaker { get { return false; } }
        public bool HasDualPowerLeads { get { return true; } }
        public float CurrentPowerGridDemandW { get { return Logic.ComputeDemandPowerW(_isPlaced, _switchOn); } }
        public void SetGridPowerState(bool powered, bool tripped) { SetGridState(powered, tripped); }
        public Vector3 GetPowerWorldCenter() { return GetCableBaseWorldPosition(); }
        public Vector3 GetPowerCableBaseWorldPosition() { return GetCableBaseWorldPosition(); }
        public void GetPowerTerminalPositions(Vector3 towardWorldPoint, out Vector3 posRed, out Vector3 posBlue, out Vector3 posJunction, out Vector3 exitDir)
        {
            Transform t = transform;
            posRed = t.TransformPoint(new Vector3(1.233f, 0.338f, 2.025f));
            posBlue = t.TransformPoint(new Vector3(1.233f, 0.338f, 1.815f));
            posJunction = t.TransformPoint(new Vector3(1.32f, 0.24f, 1.92f));
            exitDir = (t.right - t.up * 0.20f).normalized;
        }

        // 客户端占位视觉引用（由 ClientPrefabVisualDecorator.DroneTrading.cs 绑定）
        public Transform pressRamTransform;
        public Transform hopperFillTransform;
        public Transform progressBarTransform;
        public Renderer statusLedRenderer;
        public GameObject[] outputCubeVisuals;

        private TrashCompactorLogic _logic;
        private bool _isPlaced;
        private bool _switchOn = true;
        private bool _isPowered;
        private bool _isGridTripped;
        private bool _wasWorking;
        private float _lastReportedDemandW = -1f;
        private float _hostSyncTimer;

        private AutomationPortNode _inputPort;
        private AutomationPortNode _outputPort;
        private Material _statusLedMat;
        private Vector3 _pressRamBasePos;
        private bool _pressRamCaptured;
        private float _animPhase;

        public string MachineTypeId { get { return TypeId; } }
        public string MachineDisplayName { get { return LocalizationStore.T("item.trash_compactor.name"); } }
        public bool IsPlaced { get { return _isPlaced; } }
        public Transform MachineTransform { get { return transform; } }
        public bool IsWrenchTargetActive { get { return _isPlaced; } }

        public bool IsSwitchOn { get { return _switchOn; } }
        public bool IsPowered { get { return _isPowered; } }
        public bool IsGridTripped { get { return _isGridTripped; } }

        public TrashCompactorLogic Logic
        {
            get
            {
                if (_logic == null)
                {
                    _logic = new TrashCompactorLogic();
                }
                return _logic;
            }
        }

        public Vector3 GetCableBaseWorldPosition()
        {
            return transform.TransformPoint(new Vector3(1.26f, DeckCableNode.CableCenterHeight, 1.92f));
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
            TrashCompactorLogic logic = Logic;
            if (logic == null)
            {
                return;
            }

            if (statusLedRenderer != null)
            {
                _statusLedMat = statusLedRenderer.material;
            }
            if (pressRamTransform != null && !_pressRamCaptured)
            {
                _pressRamBasePos = pressRamTransform.localPosition;
                _pressRamCaptured = true;
            }

            BindAutomationPorts();
            PowerGridManager.RegisterNode(this);
            MachineStateRegistry.Register(this);
            UpdateVisuals(0f);
        }

        private void OnDestroy()
        {
            if (_isPlaced)
            {
                UnbindAutomationPorts();
                MachineStateRegistry.Unregister(this);
                PowerGridManager.UnregisterNode(this);
            }
        }

        private void BindAutomationPorts()
        {
            AutomationPortNode[] ports = GetComponentsInChildren<AutomationPortNode>(true);
            if (ports == null || ports.Length == 0)
            {
                return;
            }

            IItemPortHandler inHandler = new DelegateItemPortHandler(CanAcceptPortInput, TryPushPortInput, null, null);
            IItemPortHandler outHandler = new DelegateItemPortHandler(null, null, PeekPortOutput, TryPullPortOutput);

            for (int i = 0; i < ports.Length; i++)
            {
                AutomationPortNode port = ports[i];
                if (port == null) continue;
                if (port.AcceptsInput && _inputPort == null)
                {
                    _inputPort = port;
                    port.BindAndActivate(this, inHandler, IsPortItemInScope);
                }
                else if (port.ProvidesOutput && _outputPort == null)
                {
                    _outputPort = port;
                    port.BindAndActivate(this, outHandler);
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

        private bool IsPortItemInScope(int itemIndex)
        {
            if (itemIndex <= 0)
            {
                return false;
            }
            Item_Base item = ItemManager.GetItemByIndex(itemIndex);
            if (item == null)
            {
                return false;
            }
            int pts;
            return Logic.TryGetItemPoints(item.UniqueName, out pts);
        }

        private bool CanAcceptPortInput(int itemIndex)
        {
            if (!_isPlaced || itemIndex <= 0)
            {
                return false;
            }
            Item_Base item = ItemManager.GetItemByIndex(itemIndex);
            if (item == null)
            {
                return false;
            }
            return Logic.CanAcceptItem(item.UniqueName, 1);
        }

        private int TryPushPortInput(int itemIndex, int maxCount)
        {
            if (!RaftGameFacade.IsHost || !_isPlaced || itemIndex <= 0 || maxCount <= 0)
            {
                return 0;
            }
            Item_Base item = ItemManager.GetItemByIndex(itemIndex);
            if (item == null)
            {
                return 0;
            }
            int added = Logic.TryInsertItem(item.UniqueName, maxCount);
            if (added > 0)
            {
                NotifyDemandMaybeChanged();
                IndustrialNetworkSync.BroadcastMachineState(this);
            }
            return added;
        }

        private int ResolveOutputItemIndex()
        {
            string outName = Logic.OutputItemName;
            if (string.IsNullOrEmpty(outName))
            {
                return 0;
            }
            Item_Base item = ItemManager.GetItemByName(outName);
            return item != null ? item.UniqueIndex : 0;
        }

        private int PeekPortOutput(int filterItemIndex)
        {
            if (!_isPlaced || Logic.OutputCubes <= 0)
            {
                return 0;
            }
            int outIdx = ResolveOutputItemIndex();
            if (outIdx <= 0)
            {
                return 0;
            }
            if (filterItemIndex != 0 && filterItemIndex != outIdx)
            {
                return 0;
            }
            return outIdx;
        }

        private bool TryPullPortOutput(int filterItemIndex, out int itemIndex, out int count)
        {
            itemIndex = 0;
            count = 0;
            if (!RaftGameFacade.IsHost || !_isPlaced)
            {
                return false;
            }
            int outIdx = PeekPortOutput(filterItemIndex);
            if (outIdx <= 0)
            {
                return false;
            }
            int taken = Logic.TryTakeOutput(1);
            if (taken <= 0)
            {
                return false;
            }
            itemIndex = outIdx;
            count = taken;
            NotifyDemandMaybeChanged();
            IndustrialNetworkSync.BroadcastMachineState(this);
            return true;
        }

        public void SetGridState(bool powered, bool tripped)
        {
            bool changed = (_isPowered != powered) || (_isGridTripped != tripped);
            _isPowered = powered;
            _isGridTripped = tripped;
            if (changed)
            {
                UpdateVisuals(Time.time);
            }
        }

        private void NotifyDemandMaybeChanged()
        {
            float demand = CurrentPowerGridDemandW;
            if (Mathf.Abs(demand - _lastReportedDemandW) > 0.1f)
            {
                _lastReportedDemandW = demand;
                PowerGridManager.RecalculatePowerGrid(0f);
            }
        }

        private void Update()
        {
            if (!_isPlaced)
            {
                return;
            }

            if (RaftGameFacade.IsHost)
            {
                TrashCompactorTickResult res = Logic.Tick(Time.deltaTime, _switchOn, _isPowered, _isGridTripped);
                bool workingChanged = (res.IsWorking != _wasWorking);
                _wasWorking = res.IsWorking;

                if (res.CubesProduced > 0 || workingChanged)
                {
                    NotifyDemandMaybeChanged();
                    IndustrialNetworkSync.BroadcastMachineState(this);
                    _hostSyncTimer = 0f;
                }
                else if (res.IsWorking)
                {
                    _hostSyncTimer += Time.deltaTime;
                    if (_hostSyncTimer >= HostSyncIntervalSeconds)
                    {
                        _hostSyncTimer = 0f;
                        IndustrialNetworkSync.BroadcastMachineState(this);
                    }
                }
            }
            else
            {
                // 客户端平滑推进本地预测，待房主广播同步校正
                Logic.Tick(Time.deltaTime, _switchOn, _isPowered, _isGridTripped);
            }

            if (Logic.IsWorking)
            {
                _animPhase += Time.deltaTime * 2.4f;
            }

            UpdateVisuals(Time.time);
        }

        private void UpdateVisuals(float time)
        {
            if (RuntimeServices.IsServerOnly)
            {
                return;
            }

            if (pressRamTransform != null && _pressRamCaptured)
            {
                float stroke = Logic.IsWorking ? (0.5f - 0.5f * Mathf.Cos(_animPhase)) * 0.42f : 0f;
                pressRamTransform.localPosition = _pressRamBasePos - new Vector3(0f, stroke, 0f);
            }

            if (hopperFillTransform != null)
            {
                float fill = Logic.InputFillRatio;
                bool visible = fill > 0.01f;
                if (hopperFillTransform.gameObject.activeSelf != visible)
                {
                    hopperFillTransform.gameObject.SetActive(visible);
                }
                if (visible)
                {
                    Vector3 s = hopperFillTransform.localScale;
                    s.y = Mathf.Max(0.05f, fill * 0.65f);
                    hopperFillTransform.localScale = s;
                }
            }

            if (progressBarTransform != null)
            {
                float prog = Logic.CycleProgress01;
                Vector3 s = progressBarTransform.localScale;
                s.x = Mathf.Max(0.02f, prog * 1.60f);
                progressBarTransform.localScale = s;
            }

            if (outputCubeVisuals != null)
            {
                int cubes = Logic.OutputCubes;
                for (int i = 0; i < outputCubeVisuals.Length; i++)
                {
                    if (outputCubeVisuals[i] != null)
                    {
                        bool show = i < cubes;
                        if (outputCubeVisuals[i].activeSelf != show)
                        {
                            outputCubeVisuals[i].SetActive(show);
                        }
                    }
                }
            }

            if (_statusLedMat != null)
            {
                Color ledColor;
                float emission;
                if (_isGridTripped)
                {
                    bool flash = Mathf.Sin(time * 14f) > 0f;
                    ledColor = flash ? new Color(1.0f, 0.16f, 0.06f, 1f) : new Color(0.25f, 0.04f, 0.02f, 1f);
                    emission = flash ? 2.2f : 0.2f;
                }
                else if (!_switchOn)
                {
                    ledColor = new Color(0.95f, 0.68f, 0.14f, 1f);
                    emission = 0.6f;
                }
                else if (!_isPowered)
                {
                    ledColor = new Color(0.65f, 0.14f, 0.14f, 1f);
                    emission = 0.35f;
                }
                else if (Logic.IsWorking)
                {
                    ledColor = new Color(0.14f, 0.90f, 1.0f, 1f);
                    emission = 2.1f;
                }
                else
                {
                    ledColor = new Color(0.14f, 0.96f, 0.62f, 1f);
                    emission = 1.2f;
                }

                _statusLedMat.color = ledColor;
                if (_statusLedMat.HasProperty("_EmissionColor"))
                {
                    _statusLedMat.EnableKeyword("_EMISSION");
                    _statusLedMat.SetColor("_EmissionColor", ledColor * emission);
                }
            }
        }

        public void HandlePowerToggle()
        {
            string fb;
            IndustrialNetworkSync.RequestMachineCommand(this, "toggle", null, out fb);
        }

        public void HandleHopperInteract(Network_Player localPlayer, bool shiftHeld)
        {
            if (localPlayer == null || localPlayer.Inventory == null)
            {
                return;
            }

            Item_Base held = RaftGameFacade.GetSelectedHotbarItem(localPlayer);
            if (held != null && Logic.CanAcceptItem(held.UniqueName, 1))
            {
                int avail = localPlayer.Inventory.GetItemCount(held.UniqueName);
                int req = shiftHeld ? avail : 1;
                if (req <= 0)
                {
                    return;
                }
                int pts;
                if (!Logic.TryGetItemPoints(held.UniqueName, out pts) || pts <= 0)
                {
                    return;
                }
                int spacePts = Logic.MaxInputPoints - Logic.InputPoints;
                int fit = spacePts / pts;
                int actual = req < fit ? req : fit;
                if (actual <= 0)
                {
                    return;
                }

                localPlayer.Inventory.RemoveItem(held.UniqueName, actual);
                Dictionary<string, string> args = new Dictionary<string, string>();
                args["item"] = held.UniqueName;
                args["count"] = actual.ToString();
                string fb;
                IndustrialNetworkSync.RequestMachineCommand(this, "insert", args, out fb);
                return;
            }

            if (Logic.OutputCubes > 0 && !string.IsNullOrEmpty(Logic.OutputItemName))
            {
                int takeReq = shiftHeld ? Logic.OutputCubes : 1;
                Dictionary<string, string> args = new Dictionary<string, string>();
                args["count"] = takeReq.ToString();
                string fb;
                if (IndustrialNetworkSync.RequestMachineCommand(this, "take", args, out fb))
                {
                    localPlayer.Inventory.AddItem(Logic.OutputItemName, takeReq);
                }
            }
        }

        public bool HandleWrenchLeftClick(out string toastMessage)
        {
            HandlePowerToggle();
            toastMessage = null;
            return true;
        }

        public void WriteState(Dictionary<string, string> data)
        {
            data["on"] = StateCodec.FormatBool(_switchOn);
            data["pts"] = Logic.InputPoints.ToString();
            data["out"] = Logic.OutputCubes.ToString();
            data["prog"] = StateCodec.FormatFloat(Logic.ProgressSeconds);
        }

        public void ApplyState(Dictionary<string, string> data)
        {
            bool on = StateCodec.GetBool(data, "on", _switchOn);
            int pts = StateCodec.GetInt(data, "pts", Logic.InputPoints);
            int outCubes = StateCodec.GetInt(data, "out", Logic.OutputCubes);
            float prog = StateCodec.GetFloat(data, "prog", Logic.ProgressSeconds);

            bool changed = (_switchOn != on);
            _switchOn = on;
            Logic.LoadPersistedState(pts, outCubes, prog);

            if (changed)
            {
                NotifyDemandMaybeChanged();
            }
            UpdateVisuals(Time.time);
        }

        public bool ExecuteHostCommand(string command, Dictionary<string, string> args, out string feedback)
        {
            feedback = string.Empty;
            if (command == "toggle")
            {
                _switchOn = !_switchOn;
                NotifyDemandMaybeChanged();
                UpdateVisuals(Time.time);
                return true;
            }
            if (command == "insert")
            {
                string itemName = args != null ? StateCodec.GetString(args, "item", string.Empty) : string.Empty;
                int count = args != null ? StateCodec.GetInt(args, "count", 0) : 0;
                int added = Logic.TryInsertItem(itemName, count);
                if (added <= 0)
                {
                    return false;
                }
                NotifyDemandMaybeChanged();
                UpdateVisuals(Time.time);
                return true;
            }
            if (command == "take")
            {
                int count = args != null ? StateCodec.GetInt(args, "count", 1) : 1;
                int taken = Logic.TryTakeOutput(count);
                if (taken <= 0)
                {
                    return false;
                }
                NotifyDemandMaybeChanged();
                UpdateVisuals(Time.time);
                return true;
            }
            return false;
        }
    }
}
