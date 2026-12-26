using System;
using System.Collections.Generic;
using System.Globalization;
using IndustrialRaft.Client.Presenters;
using IndustrialRaft.Compat;
using IndustrialRaft.Core;
using IndustrialRaft.Machines.Mining;
using IndustrialRaft.Systems;
using IndustrialRaft.Systems.Logistics;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Machines
{
    /// <summary>
    /// 浅海自动采矿平台（29053，2×2 海面层建筑）：
    /// - 停锚后自动扫描半径 36m 内真实水下矿点（PickupItem / PickupItem_Networked / LandmarkItem），零凭空刷矿；
    /// - 配备 320×256 3D 筛选终端，支持勾选 8 类水下目标（铁矿、铜矿、沙子、黏土、废料、石头、海草、巨蛤）；
    /// - 房主权威调用 PickupObjectManager.RemovePickupItemNetwork 回收真实水下节点并推入混装 FIFO 出料仓，经 +Z 传送带口输出。
    /// </summary>
    public sealed class ShallowMiningPlatformNode : MonoBehaviour,
        IStatefulMachine, IWrenchInteractable, IMachineDisplayName, IPowerConsumerNode
    {
        public const string TypeId = "SHALLOWMINE";
        private const float TargetScanIntervalSeconds = 1.0f;

        public PowerEndpointKind PowerKind { get { return PowerEndpointKind.ShallowMiningPlatform; } }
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
            posRed = t.TransformPoint(new Vector3(0.95f, 0.30f, -1.25f));
            posBlue = t.TransformPoint(new Vector3(1.13f, 0.30f, -1.25f));
            posJunction = t.TransformPoint(new Vector3(1.04f, 0.24f, -1.38f));
            exitDir = (-t.forward - t.up * 0.18f).normalized;
        }

        private Vector3 GetCableBaseWorldPosition()
        {
            return transform.TransformPoint(new Vector3(1.04f, 0.24f, -1.38f));
        }

        public Renderer screenRenderer;
        public Renderer statusLedRenderer;
        public Transform sonarHeadPivot;
        public Transform harvestBoomPivot;
        public Transform separatorDrumPivot;
        public Transform pumpFlywheelPivot;
        public Transform suctionImpellerPivot;

        private readonly ShallowMiningLogic _logic = new ShallowMiningLogic();
        private readonly List<PickupItem_Networked> _nearbyCandidates = new List<PickupItem_Networked>(32);
        private readonly int[] _countsScratch = new int[8];

        private bool _isPlaced;
        private bool _switchOn = true;
        private bool _isPowered;
        private bool _isGridTripped;
        private float _scanTimer;
        private float _boomPhase;
        private bool _lastDemandingActive;

        private AutomationPortNode _outputPort;
        private Material _statusLedMat;
        private ShallowMiningScreenPresenter _screenPresenter;

        public ShallowMiningLogic Logic { get { return _logic; } }
        public string MachineTypeId { get { return TypeId; } }
        public Transform MachineTransform { get { return transform; } }
        public bool IsPlaced { get { return _isPlaced; } }
        public bool IsSwitchOn { get { return _switchOn; } }
        public bool IsPowered { get { return _isPowered; } }
        public bool IsGridTripped { get { return _isGridTripped; } }
        public bool IsScreenInteractive { get { return _isPlaced && _switchOn && _isPowered && !_isGridTripped; } }
        public bool IsWrenchTargetActive { get { return _isPlaced; } }

        public string MachineDisplayName
        {
            get { return LocalizationStore.T("item.shallow_mining_platform.name"); }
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
            ResolveVisualPartsIfNeeded();
            BindAutomationPorts();
            PowerGridManager.RegisterNode(this);
            MachineStateRegistry.Register(this);

            if (!RuntimeServices.IsServerOnly && screenRenderer != null)
            {
                _screenPresenter = GetComponent<ShallowMiningScreenPresenter>();
                if (_screenPresenter == null)
                {
                    _screenPresenter = gameObject.AddComponent<ShallowMiningScreenPresenter>();
                }
                _screenPresenter.Bind(this);
            }

            ScanNearbyUnderwaterNodes();
            MarkScreenDirty();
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

        private void ResolveVisualPartsIfNeeded()
        {
            if (RuntimeServices.IsServerOnly)
            {
                return;
            }
            Transform vr = transform.Find("VisualRoot");
            if (vr != null)
            {
                if (screenRenderer == null)
                {
                    Transform scr = vr.Find("Shallow_ScreenQuad");
                    if (scr == null) scr = vr.Find("ScreenQuad");
                    if (scr != null) screenRenderer = scr.GetComponent<Renderer>();
                }
                if (statusLedRenderer == null)
                {
                    Transform led = vr.Find("Shallow_StatusLed");
                    if (led == null) led = vr.Find("StatusLed");
                    if (led != null) statusLedRenderer = led.GetComponent<Renderer>();
                }
                if (sonarHeadPivot == null) sonarHeadPivot = vr.Find("SonarHeadPivot");
                if (harvestBoomPivot == null) harvestBoomPivot = vr.Find("HarvestBoomPivot");
                if (separatorDrumPivot == null) separatorDrumPivot = vr.Find("SeparatorDrumPivot");
                if (pumpFlywheelPivot == null) pumpFlywheelPivot = vr.Find("PumpFlywheelPivot");
                if (suctionImpellerPivot == null && harvestBoomPivot != null)
                {
                    suctionImpellerPivot = harvestBoomPivot.Find("SuctionImpellerPivot");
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
                if (ports[i] != null && ports[i].portTag == "main_out")
                {
                    _outputPort = ports[i];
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
            if (_outputPort != null)
            {
                _outputPort.Deactivate();
                _outputPort = null;
            }
        }

        private int PeekPortOutputItem(int filterItemIndex)
        {
            string nextName = _logic.PeekOutputItem();
            if (string.IsNullOrEmpty(nextName))
            {
                return 0;
            }
            Item_Base item = ItemManager.GetItemByName(nextName);
            if (item == null)
            {
                return 0;
            }
            if (filterItemIndex != 0 && item.UniqueIndex != filterItemIndex)
            {
                return 0;
            }
            return item.UniqueIndex;
        }

        private bool TryPullPortOutputItem(int filterItemIndex, out int itemIndex, out int count)
        {
            itemIndex = 0;
            count = 0;
            if (!RaftGameFacade.IsHost)
            {
                return false;
            }
            int peekIdx = PeekPortOutputItem(filterItemIndex);
            if (peekIdx == 0)
            {
                return false;
            }
            string pulled;
            if (!_logic.TryDequeueOutput(out pulled))
            {
                return false;
            }
            itemIndex = peekIdx;
            count = 1;
            MarkScreenDirty();
            IndustrialNetworkSync.BroadcastMachineState(this);
            return true;
        }

        private void Update()
        {
            if (!_isPlaced)
            {
                return;
            }

            _scanTimer += Time.deltaTime;
            if (_scanTimer >= TargetScanIntervalSeconds)
            {
                _scanTimer = 0f;
                ScanNearbyUnderwaterNodes();
                MarkScreenDirty();
            }

            bool powered = _switchOn && _isPowered && !_isGridTripped;
            Raft raft = ComponentManager<Raft>.Value;
            bool anchored = raft != null && raft.IsAnchored;
            PickupItem_Networked nearestMatch = FindNearestMatchingCandidate();
            bool hasMatch = nearestMatch != null;

            if (RaftGameFacade.IsHost)
            {
                ShallowMiningStatus prevStatus = _logic.LastStatus;
                bool harvestReady = _logic.StepHarvest(Time.deltaTime, powered, anchored, hasMatch);
                if (harvestReady && nearestMatch != null)
                {
                    HarvestUnderwaterNodeHost(nearestMatch);
                }

                bool activeNow = _logic.LastStatus == ShallowMiningStatus.Harvesting;
                if (activeNow != _lastDemandingActive)
                {
                    _lastDemandingActive = activeNow;
                    PowerGridManager.RecalculatePowerGrid(0f);
                }

                if (prevStatus != _logic.LastStatus || harvestReady)
                {
                    MarkScreenDirty();
                    IndustrialNetworkSync.BroadcastMachineState(this);
                }
            }
            else
            {
                _logic.StepHarvest(Time.deltaTime, powered, anchored, hasMatch);
            }

            UpdateVisuals(Time.deltaTime);
        }

        private void ScanNearbyUnderwaterNodes()
        {
            _nearbyCandidates.Clear();
            for (int i = 0; i < _countsScratch.Length; i++)
            {
                _countsScratch[i] = 0;
            }

            Vector3 origin = transform.position;
            float maxDistSq = ShallowMiningLogic.ScanRadiusMeters * ShallowMiningLogic.ScanRadiusMeters;

            PickupItem_Networked[] all = UnityEngine.Object.FindObjectsOfType<PickupItem_Networked>();
            if (all == null)
            {
                _logic.SetNearbyCounts(_countsScratch);
                return;
            }

            for (int i = 0; i < all.Length; i++)
            {
                PickupItem_Networked netItem = all[i];
                if (netItem == null || !netItem.gameObject.activeInHierarchy || !netItem.CanBePickedUp())
                {
                    continue;
                }

                PickupItem pickup = netItem.PickupItem;
                if (!IsCollectibleUnderwaterPickup(pickup))
                {
                    continue;
                }

                Vector3 pos = netItem.transform.position;
                // 仅采集水下真实矿点（排除海面漂浮物；或属于岛屿 Landmark 的浅滩节点）
                bool isLandmarkChild = netItem.GetComponentInParent<Landmark>() != null;
                if (pos.y > -0.35f && !isLandmarkChild)
                {
                    continue;
                }
                if (pos.y > 0.6f)
                {
                    continue;
                }

                float dx = pos.x - origin.x;
                float dz = pos.z - origin.z;
                if (dx * dx + dz * dz > maxDistSq)
                {
                    continue;
                }

                string itemName = ResolvePickupPrimaryItemName(pickup);
                int slotIdx = ShallowMiningLogic.GetFilterIndex(itemName);
                if (slotIdx < 0)
                {
                    continue;
                }

                _countsScratch[slotIdx]++;
                _nearbyCandidates.Add(netItem);
            }

            _logic.SetNearbyCounts(_countsScratch);
        }

        private PickupItem_Networked FindNearestMatchingCandidate()
        {
            Vector3 origin = transform.position;
            PickupItem_Networked best = null;
            float bestDistSq = float.MaxValue;

            for (int i = 0; i < _nearbyCandidates.Count; i++)
            {
                PickupItem_Networked netItem = _nearbyCandidates[i];
                if (netItem == null || !netItem.gameObject.activeInHierarchy || !netItem.CanBePickedUp())
                {
                    continue;
                }
                PickupItem pickup = netItem.PickupItem;
                if (!IsCollectibleUnderwaterPickup(pickup))
                {
                    continue;
                }
                string itemName = ResolvePickupPrimaryItemName(pickup);
                if (!_logic.IsItemAllowed(itemName))
                {
                    continue;
                }

                Vector3 d = netItem.transform.position - origin;
                float distSq = d.x * d.x + d.z * d.z;
                if (distSq < bestDistSq)
                {
                    bestDistSq = distSq;
                    best = netItem;
                }
            }
            return best;
        }

        private void HarvestUnderwaterNodeHost(PickupItem_Networked target)
        {
            if (target == null || !target.gameObject.activeInHierarchy || !target.CanBePickedUp())
            {
                return;
            }
            PickupItem pickup = target.PickupItem;
            if (pickup == null)
            {
                return;
            }

            List<string> yieldedNames = new List<string>(4);
            if (pickup.itemInstance != null && pickup.itemInstance.Valid && pickup.itemInstance.baseItem != null)
            {
                int amt = Math.Max(1, pickup.itemInstance.Amount);
                for (int i = 0; i < amt; i++)
                {
                    yieldedNames.Add(pickup.itemInstance.baseItem.UniqueName);
                }
            }
            else if (pickup.yieldHandler != null && pickup.yieldHandler.Yield != null && pickup.yieldHandler.Yield.Count > 0)
            {
                for (int i = 0; i < pickup.yieldHandler.Yield.Count; i++)
                {
                    Cost c = pickup.yieldHandler.Yield[i];
                    if (c == null || c.item == null) continue;
                    int amt = Math.Max(1, c.amount);
                    for (int k = 0; k < amt; k++)
                    {
                        yieldedNames.Add(c.item.UniqueName);
                    }
                }
            }

            if (yieldedNames.Count == 0)
            {
                return;
            }

            PickupObjectManager.RemovePickupItemNetwork(target);

            for (int i = 0; i < yieldedNames.Count; i++)
            {
                _logic.TryEnqueueHarvested(yieldedNames[i], 1);
            }
            _nearbyCandidates.Remove(target);
            ScanNearbyUnderwaterNodes();
        }

        private static bool IsCollectibleUnderwaterPickup(PickupItem pickup)
        {
            if (pickup == null || pickup.isDropped)
            {
                return false;
            }
            if (pickup.pickupItemType != PickupItemType.Default)
            {
                return false;
            }
            if (pickup.CompareTag("NotPickupable"))
            {
                return false;
            }
            // 原版水下矿点（铁/铜/沙/黏土/海底废料/水下石块）带 PickupHook 标签且 canBePickedUp=false，
            // 仅允许钩子采集；海草与巨蛤则是 canBePickedUp=true 的徒手拾取物。
            return pickup.canBePickedUp || pickup.CompareTag("PickupHook");
        }

        private static string ResolvePickupPrimaryItemName(PickupItem pickup)
        {
            if (pickup == null) return string.Empty;
            if (pickup.itemInstance != null && pickup.itemInstance.Valid && pickup.itemInstance.baseItem != null)
            {
                return pickup.itemInstance.baseItem.UniqueName;
            }
            if (pickup.yieldHandler != null && pickup.yieldHandler.Yield != null)
            {
                for (int i = 0; i < pickup.yieldHandler.Yield.Count; i++)
                {
                    Cost c = pickup.yieldHandler.Yield[i];
                    if (c != null && c.item != null && !string.IsNullOrEmpty(c.item.UniqueName))
                    {
                        return c.item.UniqueName;
                    }
                }
            }
            return string.Empty;
        }

        private void UpdateVisuals(float dt)
        {
            if (RuntimeServices.IsServerOnly)
            {
                return;
            }

            bool poweredActive = _switchOn && _isPowered && !_isGridTripped;
            bool harvesting = _logic.LastStatus == ShallowMiningStatus.Harvesting && poweredActive;
            if (sonarHeadPivot != null && poweredActive)
            {
                sonarHeadPivot.Rotate(0f, (harvesting ? 90f : 28f) * dt, 0f, Space.Self);
            }

            if (harvestBoomPivot != null)
            {
                if (harvesting)
                {
                    _boomPhase += dt * 2.2f;
                    float pitch = 16f + Mathf.Sin(_boomPhase) * 6f;
                    float yaw = Mathf.Sin(_boomPhase * 0.65f) * 10f;
                    harvestBoomPivot.localRotation = Quaternion.Euler(pitch, yaw, 0f);
                }
                else
                {
                    harvestBoomPivot.localRotation = Quaternion.Lerp(
                        harvestBoomPivot.localRotation,
                        Quaternion.Euler(-12f, 0f, 0f),
                        Mathf.Clamp01(dt * 4f));
                }
            }

            if (harvesting)
            {
                if (separatorDrumPivot != null)
                {
                    separatorDrumPivot.Rotate(0f, 0f, 140f * dt, Space.Self);
                }
                if (pumpFlywheelPivot != null)
                {
                    pumpFlywheelPivot.Rotate(360f * dt, 0f, 0f, Space.Self);
                }
                if (suctionImpellerPivot != null)
                {
                    suctionImpellerPivot.Rotate(0f, 420f * dt, 0f, Space.Self);
                }
            }

            if (_statusLedMat != null)
            {
                Color c;
                if (_isGridTripped) c = new Color(1f, 0.22f, 0.12f, 1f);
                else if (!_switchOn || !_isPowered) c = new Color(0.18f, 0.18f, 0.20f, 1f);
                else if (harvesting) c = new Color(0.16f, 0.95f, 0.55f, 1f);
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
        // 控制交互入口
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

        public void HandleScreenFilterToggle(int slotIndex)
        {
            Dictionary<string, string> args = new Dictionary<string, string>();
            args["slot"] = slotIndex.ToString(CultureInfo.InvariantCulture);
            string fb;
            IndustrialNetworkSync.RequestMachineCommand(this, "toggle_filter", args, out fb);
        }

        public void HandleScreenSelectAll()
        {
            string fb;
            IndustrialNetworkSync.RequestMachineCommand(this, "select_all", null, out fb);
        }

        public void HandleScreenClearAll()
        {
            string fb;
            IndustrialNetworkSync.RequestMachineCommand(this, "clear_all", null, out fb);
        }

        public void HandleScreenToggleMining()
        {
            string fb;
            IndustrialNetworkSync.RequestMachineCommand(this, "toggle_mining", null, out fb);
        }

        public void HandleOutputBayInteract(Network_Player localPlayer, bool shiftHeld)
        {
            if (localPlayer == null || _logic.OutputCount <= 0)
            {
                return;
            }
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
            data["on"] = _switchOn ? "1" : "0";
            data["run"] = _logic.IsMiningEnabled ? "1" : "0";
            data["mask"] = _logic.FilterMask.ToString(CultureInfo.InvariantCulture);
            data["prog"] = StateCodec.FormatFloat(_logic.HarvestProgressSeconds);
            data["st"] = ((int)_logic.LastStatus).ToString(CultureInfo.InvariantCulture);
            data["out"] = _logic.SerializeOutputBuffer();
        }

        public void ApplyState(Dictionary<string, string> data)
        {
            string raw;
            if (data.TryGetValue("on", out raw)) _switchOn = raw == "1";
            if (data.TryGetValue("run", out raw)) _logic.IsMiningEnabled = raw == "1";
            if (data.TryGetValue("mask", out raw))
            {
                uint mask;
                if (uint.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out mask))
                {
                    _logic.SetFilterMask(mask);
                }
            }
            if (data.TryGetValue("prog", out raw))
            {
                float p;
                if (float.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out p)) _logic.HarvestProgressSeconds = p;
            }
            if (data.TryGetValue("st", out raw))
            {
                int st;
                if (int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out st))
                {
                    _logic.LastStatus = (ShallowMiningStatus)st;
                }
            }
            if (data.TryGetValue("out", out raw))
            {
                _logic.DeserializeOutputBuffer(raw);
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
            if (command == "toggle_filter" && args != null)
            {
                string rawSlot;
                int slot;
                if (args.TryGetValue("slot", out rawSlot)
                    && int.TryParse(rawSlot, NumberStyles.Integer, CultureInfo.InvariantCulture, out slot))
                {
                    _logic.ToggleFilter(slot);
                    MarkScreenDirty();
                    return true;
                }
                return false;
            }
            if (command == "select_all")
            {
                _logic.SelectAllFilters();
                MarkScreenDirty();
                return true;
            }
            if (command == "clear_all")
            {
                _logic.ClearAllFilters();
                MarkScreenDirty();
                return true;
            }
            if (command == "take_output")
            {
                string first = _logic.PeekOutputItem();
                if (string.IsNullOrEmpty(first))
                {
                    return false;
                }
                bool takeAll = args != null && args.ContainsKey("all") && args["all"] == "1";
                int maxCount = takeAll ? _logic.PeekFrontSameItemCount() : 1;
                int taken = 0;
                for (int i = 0; i < maxCount; i++)
                {
                    string item;
                    if (_logic.TryDequeueOutput(out item))
                    {
                        taken++;
                    }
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
