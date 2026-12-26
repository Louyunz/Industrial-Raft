using System.Collections.Generic;
using IndustrialRaft.Client.Presenters;
using IndustrialRaft.Compat;
using IndustrialRaft.Core;
using IndustrialRaft.Machines.DroneTrading;
using IndustrialRaft.Systems;
using IndustrialRaft.Systems.Config;
using IndustrialRaft.Systems.Logistics;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Machines
{
    /// <summary>
    /// 无人机交易站主控节点（29048，2×2 甲板，TypeId = "DRONETRD"）：
    /// 1. 交易清单与汇率由 assets/config/drone_trading.json 驱动，参照原版贸易站材料体系；
    /// 2. 左侧 -X 传送带输入口（Y=0.65m）接收垃圾块（原版 Trashcube），右侧 +X 传送带输出口（Y=0.65m）输出兑换材料；
    /// 3. 3D 终端屏直点选商品 + 实体切换/电源按键 + 占位四旋翼无人机起降动画；
    /// 4. 严格遵循 S-C 分离：核心状态机在双端/房主运行，3D 屏光栅绘制由 DroneTradingScreenPresenter 在客户端独占。
    /// </summary>
    public sealed class DroneTradingStationNode : MonoBehaviour,
        IStatefulMachine, IWrenchInteractable, IMachineDisplayName, IPowerConsumerNode
    {
        public const string TypeId = "DRONETRD";
        private const float HostSyncIntervalSeconds = 1.0f;

        public PowerEndpointKind PowerKind { get { return PowerEndpointKind.DroneTradingStation; } }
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
            posRed = t.TransformPoint(new Vector3(0.88f, 0.34f, 1.18f));
            posBlue = t.TransformPoint(new Vector3(1.10f, 0.34f, 1.18f));
            posJunction = t.TransformPoint(new Vector3(0.99f, 0.24f, 1.28f));
            exitDir = (t.forward - t.up * 0.20f).normalized;
        }

        // 客户端视觉引用（由 ClientPrefabVisualDecorator.DroneTrading.cs 绑定）
        public Renderer screenRenderer;
        public Renderer statusLedRenderer;
        public Renderer beaconLedRenderer;
        public Renderer padBeaconRenderer;
        public Transform droneTransform;
        public Transform[] droneRotorTransforms;
        public Transform cargoCrateTransform;
        public Transform droneCargoTransform;

        private DroneTradingStationLogic _logic;
        private bool _isPlaced;
        private bool _switchOn = true;
        private bool _isPowered;
        private bool _isGridTripped;
        private float _lastReportedDemandW = -1f;
        private float _hostSyncTimer;

        private AutomationPortNode _inputPort;
        private AutomationPortNode _outputPort;
        private DroneTradingScreenPresenter _screenPresenter;
        private Material _statusLedMat;
        private Material _beaconLedMat;
        private Material _padBeaconMat;
        private Vector3 _dronePadLocalPos;
        private bool _dronePadCaptured;

        public string MachineTypeId { get { return TypeId; } }
        public string MachineDisplayName { get { return LocalizationStore.T("item.drone_trading_station.name"); } }
        public bool IsPlaced { get { return _isPlaced; } }
        public Transform MachineTransform { get { return transform; } }
        public bool IsWrenchTargetActive { get { return _isPlaced; } }

        public bool IsSwitchOn { get { return _switchOn; } }
        public bool IsPowered { get { return _isPowered; } }
        public bool IsGridTripped { get { return _isGridTripped; } }
        public bool IsScreenInteractive { get { return _isPlaced && _switchOn && _isPowered && !_isGridTripped; } }

        public DroneTradingStationLogic Logic
        {
            get
            {
                if (_logic == null)
                {
                    _logic = new DroneTradingStationLogic();
                }
                return _logic;
            }
        }

        public Vector3 GetCableBaseWorldPosition()
        {
            return transform.TransformPoint(new Vector3(0.99f, DeckCableNode.CableCenterHeight, 1.18f));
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
            Logic.EnsureValidSelection();

            if (!RuntimeServices.IsServerOnly)
            {
                if (statusLedRenderer != null)
                {
                    _statusLedMat = statusLedRenderer.material;
                }
                if (beaconLedRenderer != null)
                {
                    _beaconLedMat = beaconLedRenderer.material;
                }
                if (padBeaconRenderer != null)
                {
                    _padBeaconMat = padBeaconRenderer.material;
                }
                if (droneTransform != null && !_dronePadCaptured)
                {
                    _dronePadLocalPos = droneTransform.localPosition;
                    _dronePadCaptured = true;
                }

                _screenPresenter = GetComponent<DroneTradingScreenPresenter>();
                if (_screenPresenter == null)
                {
                    _screenPresenter = gameObject.AddComponent<DroneTradingScreenPresenter>();
                }
                _screenPresenter.Bind(this);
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
            return item != null && Logic.IsCurrencyItem(item.UniqueName);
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
            return Logic.CanAcceptCurrency(item.UniqueName, 1);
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
            int added = Logic.TryInsertCurrency(item.UniqueName, maxCount);
            if (added > 0)
            {
                NotifyDemandMaybeChanged();
                MarkScreenDirty();
                IndustrialNetworkSync.BroadcastMachineState(this);
            }
            return added;
        }

        private int ResolveOutputItemIndex()
        {
            if (Logic.OutputCount <= 0 || string.IsNullOrEmpty(Logic.OutputItemName))
            {
                return 0;
            }
            Item_Base item = ItemManager.GetItemByName(Logic.OutputItemName);
            return item != null ? item.UniqueIndex : 0;
        }

        private int PeekPortOutput(int filterItemIndex)
        {
            if (!_isPlaced || Logic.OutputCount <= 0)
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
            string takenName;
            int taken = Logic.TryTakeOutput(1, out takenName);
            if (taken <= 0)
            {
                return false;
            }
            itemIndex = outIdx;
            count = taken;
            NotifyDemandMaybeChanged();
            MarkScreenDirty();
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
                MarkScreenDirty();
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

        public void MarkScreenDirty()
        {
            if (_screenPresenter != null)
            {
                _screenPresenter.MarkDirty();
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
                DroneTradingTickResult res = Logic.Tick(Time.deltaTime, _switchOn, _isPowered, _isGridTripped);
                if (res.LaunchedFlight || res.DeliveredCargo)
                {
                    NotifyDemandMaybeChanged();
                    MarkScreenDirty();
                    IndustrialNetworkSync.BroadcastMachineState(this);
                    _hostSyncTimer = 0f;
                }
                else if (Logic.IsFlightActive)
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
                Logic.Tick(Time.deltaTime, _switchOn, _isPowered, _isGridTripped);
            }

            UpdateVisuals(Time.time);
        }

        private void UpdateVisuals(float time)
        {
            if (RuntimeServices.IsServerOnly)
            {
                return;
            }

            if (cargoCrateTransform != null)
            {
                bool hasCargo = Logic.OutputCount > 0;
                if (cargoCrateTransform.gameObject.activeSelf != hasCargo)
                {
                    cargoCrateTransform.gameObject.SetActive(hasCargo);
                }
            }

            // 四旋翼货运无人机起降动画：0..22% 垂直起飞升空，22..78% 高空巡航隐身，78..100% 携货降落回停机坪
            if (droneTransform != null && _dronePadCaptured)
            {
                if (Logic.IsFlightActive && _switchOn && _isPowered && !_isGridTripped)
                {
                    float p = Logic.FlightProgress01;
                    bool visible = (p < 0.22f || p > 0.78f);
                    if (droneTransform.gameObject.activeSelf != visible)
                    {
                        droneTransform.gameObject.SetActive(visible);
                    }
                    if (droneCargoTransform != null)
                    {
                        bool carryingReward = p > 0.50f;
                        if (droneCargoTransform.gameObject.activeSelf != carryingReward)
                        {
                            droneCargoTransform.gameObject.SetActive(carryingReward);
                        }
                    }
                    if (visible)
                    {
                        float alt;
                        if (p < 0.22f)
                        {
                            float t = p / 0.22f;
                            alt = t * t * 14f;
                        }
                        else
                        {
                            float t = (1f - p) / 0.22f;
                            alt = t * t * 14f;
                        }
                        float hoverBob = Mathf.Sin(time * 5f) * 0.05f;
                        droneTransform.localPosition = _dronePadLocalPos + new Vector3(0f, alt + hoverBob, 0f);
                        SpinRotors(1600f * Time.deltaTime);
                    }
                }
                else
                {
                    if (!droneTransform.gameObject.activeSelf)
                    {
                        droneTransform.gameObject.SetActive(true);
                    }
                    if (droneCargoTransform != null && droneCargoTransform.gameObject.activeSelf)
                    {
                        droneCargoTransform.gameObject.SetActive(false);
                    }
                    droneTransform.localPosition = _dronePadLocalPos;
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
                else if (Logic.IsFlightActive)
                {
                    ledColor = new Color(0.14f, 0.90f, 1.0f, 1f);
                    emission = 2.2f;
                }
                else
                {
                    ledColor = new Color(0.14f, 0.96f, 0.62f, 1f);
                    emission = 1.3f;
                }

                _statusLedMat.color = ledColor;
                if (_statusLedMat.HasProperty("_EmissionColor"))
                {
                    _statusLedMat.EnableKeyword("_EMISSION");
                    _statusLedMat.SetColor("_EmissionColor", ledColor * emission);
                }
            }

            if (_beaconLedMat != null || _padBeaconMat != null)
            {
                bool active = _switchOn && _isPowered && !_isGridTripped;
                bool pulse = active && (Mathf.Sin(time * (Logic.IsFlightActive ? 8f : 2.5f)) > 0f);
                Color col = pulse ? new Color(1.0f, 0.56f, 0.08f, 1f) : new Color(0.22f, 0.10f, 0.02f, 1f);
                Color emissive = col * (pulse ? 2.4f : 0.15f);
                if (_beaconLedMat != null)
                {
                    _beaconLedMat.color = col;
                    if (_beaconLedMat.HasProperty("_EmissionColor"))
                    {
                        _beaconLedMat.EnableKeyword("_EMISSION");
                        _beaconLedMat.SetColor("_EmissionColor", emissive);
                    }
                }
                if (_padBeaconMat != null)
                {
                    _padBeaconMat.color = col;
                    if (_padBeaconMat.HasProperty("_EmissionColor"))
                    {
                        _padBeaconMat.EnableKeyword("_EMISSION");
                        _padBeaconMat.SetColor("_EmissionColor", emissive);
                    }
                }
            }
        }

        private void SpinRotors(float angleDeg)
        {
            if (droneRotorTransforms == null)
            {
                return;
            }
            for (int i = 0; i < droneRotorTransforms.Length; i++)
            {
                if (droneRotorTransforms[i] != null)
                {
                    float dir = (i % 2 == 0) ? 1f : -1f;
                    droneRotorTransforms[i].Rotate(0f, angleDeg * dir, 0f, Space.Self);
                }
            }
        }

        public void HandleControlInteract(string controlId)
        {
            if (controlId == "PowerToggle")
            {
                string fb;
                IndustrialNetworkSync.RequestMachineCommand(this, "toggle", null, out fb);
                return;
            }
            if (!IsScreenInteractive)
            {
                return;
            }
            if (controlId == "OfferPrev" || controlId == "OfferNext")
            {
                Dictionary<string, string> args = new Dictionary<string, string>();
                args["delta"] = controlId == "OfferPrev" ? "-1" : "1";
                string fb;
                IndustrialNetworkSync.RequestMachineCommand(this, "step_offer", args, out fb);
            }
        }

        public void HandleScreenOfferClick(string offerId)
        {
            if (!IsScreenInteractive || string.IsNullOrEmpty(offerId))
            {
                return;
            }
            Dictionary<string, string> args = new Dictionary<string, string>();
            args["offer"] = offerId;
            string fb;
            IndustrialNetworkSync.RequestMachineCommand(this, "select_offer", args, out fb);
        }

        public void HandleScreenQuantityStep(int delta)
        {
            if (!IsScreenInteractive || delta == 0)
            {
                return;
            }
            Dictionary<string, string> args = new Dictionary<string, string>();
            args["delta"] = delta.ToString();
            string fb;
            IndustrialNetworkSync.RequestMachineCommand(this, "step_qty", args, out fb);
        }

        public void HandleScreenToggleExchange()
        {
            if (!IsScreenInteractive)
            {
                return;
            }
            string fb;
            IndustrialNetworkSync.RequestMachineCommand(this, "toggle_exchange", null, out fb);
        }

        public void HandleCurrencyBayInteract(Network_Player localPlayer, bool shiftHeld)
        {
            if (localPlayer == null || localPlayer.Inventory == null)
            {
                return;
            }
            Item_Base held = RaftGameFacade.GetSelectedHotbarItem(localPlayer);
            if (held != null && Logic.CanAcceptCurrency(held.UniqueName, 1))
            {
                int avail = localPlayer.Inventory.GetItemCount(held.UniqueName);
                int space = Logic.MaxCurrencyBuffer - Logic.CurrencyCount;
                int req = shiftHeld ? avail : 1;
                int actual = req < space ? req : space;
                if (actual <= 0)
                {
                    return;
                }
                localPlayer.Inventory.RemoveItem(held.UniqueName, actual);
                Dictionary<string, string> args = new Dictionary<string, string>();
                args["item"] = held.UniqueName;
                args["count"] = actual.ToString();
                string fb;
                IndustrialNetworkSync.RequestMachineCommand(this, "insert_currency", args, out fb);
                return;
            }

            if (Logic.CurrencyCount > 0 && !string.IsNullOrEmpty(Logic.CurrencyItemName))
            {
                int takeReq = shiftHeld ? Logic.CurrencyCount : 1;
                Dictionary<string, string> args = new Dictionary<string, string>();
                args["count"] = takeReq.ToString();
                string fb;
                if (IndustrialNetworkSync.RequestMachineCommand(this, "take_currency", args, out fb))
                {
                    localPlayer.Inventory.AddItem(Logic.CurrencyItemName, takeReq);
                }
            }
        }

        public void HandleOutputBayInteract(Network_Player localPlayer, bool shiftHeld)
        {
            if (localPlayer == null || localPlayer.Inventory == null)
            {
                return;
            }
            if (Logic.OutputCount <= 0 || string.IsNullOrEmpty(Logic.OutputItemName))
            {
                return;
            }
            string outName = Logic.OutputItemName;
            int takeReq = shiftHeld ? Logic.OutputCount : 1;
            Dictionary<string, string> args = new Dictionary<string, string>();
            args["count"] = takeReq.ToString();
            string fb;
            if (IndustrialNetworkSync.RequestMachineCommand(this, "take_output", args, out fb))
            {
                localPlayer.Inventory.AddItem(outName, takeReq);
            }
        }

        public bool HandleWrenchLeftClick(out string toastMessage)
        {
            HandleControlInteract("PowerToggle");
            toastMessage = null;
            return true;
        }

        public void WriteState(Dictionary<string, string> data)
        {
            data["on"] = StateCodec.FormatBool(_switchOn);
            data["cur"] = Logic.CurrencyCount.ToString();
            data["sel"] = Logic.SelectedOfferId ?? string.Empty;
            data["qty"] = Logic.OrderQuantity.ToString();
            data["run"] = StateCodec.FormatBool(Logic.IsExchangeRunning);
            data["rem"] = Logic.RemainingOrders.ToString();
            data["fly"] = StateCodec.FormatBool(Logic.IsFlightActive);
            data["act"] = Logic.ActiveOfferId ?? string.Empty;
            data["elap"] = StateCodec.FormatFloat(Logic.FlightElapsedSeconds);
            data["oi"] = Logic.OutputItemName ?? string.Empty;
            data["oc"] = Logic.OutputCount.ToString();
        }

        public void ApplyState(Dictionary<string, string> data)
        {
            bool on = StateCodec.GetBool(data, "on", _switchOn);
            int cur = StateCodec.GetInt(data, "cur", Logic.CurrencyCount);
            string sel = StateCodec.GetString(data, "sel", Logic.SelectedOfferId);
            int qty = StateCodec.GetInt(data, "qty", Logic.OrderQuantity);
            bool run = StateCodec.GetBool(data, "run", Logic.IsExchangeRunning);
            int rem = StateCodec.GetInt(data, "rem", Logic.RemainingOrders);
            bool fly = StateCodec.GetBool(data, "fly", Logic.IsFlightActive);
            string act = StateCodec.GetString(data, "act", Logic.ActiveOfferId);
            float elap = StateCodec.GetFloat(data, "elap", Logic.FlightElapsedSeconds);
            string oi = StateCodec.GetString(data, "oi", Logic.OutputItemName);
            int oc = StateCodec.GetInt(data, "oc", Logic.OutputCount);

            bool changed = (_switchOn != on);
            _switchOn = on;
            Logic.LoadPersistedState(cur, sel, fly, act, elap, oi, oc, qty, run, rem);

            if (changed)
            {
                NotifyDemandMaybeChanged();
            }
            MarkScreenDirty();
            UpdateVisuals(Time.time);
        }

        public bool ExecuteHostCommand(string command, Dictionary<string, string> args, out string feedback)
        {
            feedback = string.Empty;
            if (command == "toggle")
            {
                _switchOn = !_switchOn;
                NotifyDemandMaybeChanged();
                MarkScreenDirty();
                UpdateVisuals(Time.time);
                return true;
            }
            if (command == "step_offer")
            {
                int delta = args != null ? StateCodec.GetInt(args, "delta", 1) : 1;
                Logic.StepOffer(delta);
                NotifyDemandMaybeChanged();
                MarkScreenDirty();
                return true;
            }
            if (command == "select_offer")
            {
                string offerId = args != null ? StateCodec.GetString(args, "offer", string.Empty) : string.Empty;
                if (!Logic.SelectOffer(offerId))
                {
                    return false;
                }
                NotifyDemandMaybeChanged();
                MarkScreenDirty();
                return true;
            }
            if (command == "step_qty")
            {
                int delta = args != null ? StateCodec.GetInt(args, "delta", 1) : 1;
                Logic.StepOrderQuantity(delta);
                MarkScreenDirty();
                return true;
            }
            if (command == "toggle_exchange")
            {
                if (Logic.IsExchangeRunning)
                {
                    Logic.StopExchange();
                }
                else
                {
                    Logic.TryStartExchange();
                }
                NotifyDemandMaybeChanged();
                MarkScreenDirty();
                return true;
            }
            if (command == "insert_currency")
            {
                string itemName = args != null ? StateCodec.GetString(args, "item", string.Empty) : string.Empty;
                int count = args != null ? StateCodec.GetInt(args, "count", 0) : 0;
                int added = Logic.TryInsertCurrency(itemName, count);
                if (added <= 0)
                {
                    return false;
                }
                NotifyDemandMaybeChanged();
                MarkScreenDirty();
                return true;
            }
            if (command == "take_currency")
            {
                int count = args != null ? StateCodec.GetInt(args, "count", 1) : 1;
                int taken = Logic.TryTakeCurrency(count);
                if (taken <= 0)
                {
                    return false;
                }
                NotifyDemandMaybeChanged();
                MarkScreenDirty();
                return true;
            }
            if (command == "take_output")
            {
                int count = args != null ? StateCodec.GetInt(args, "count", 1) : 1;
                string itemName;
                int taken = Logic.TryTakeOutput(count, out itemName);
                if (taken <= 0)
                {
                    return false;
                }
                NotifyDemandMaybeChanged();
                MarkScreenDirty();
                return true;
            }
            return false;
        }
    }
}
