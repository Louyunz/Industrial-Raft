using System.Collections.Generic;
using System.Globalization;
using IndustrialRaft.Compat;
using IndustrialRaft.Core;
using IndustrialRaft.Machines.Logistics;
using IndustrialRaft.Systems;
using IndustrialRaft.Systems.Logistics;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Machines
{
    /// <summary>
    /// 收集网自动抽料器（1×1 甲板前端机组）：
    /// - 自动扫描后方 1×3 覆域内的原版收集网（ItemCollector, playerControlled == false）；
    /// - 房主权威按节拍提取漂浮物与木桶掉落（通过 VanillaCollectionNetAdapter 安全解包与网络同步销毁）；
    /// - 前置 +Z 标准传送带输出口（Y=0.65m）对接传送带，支持单物品过滤、1x/2x 工业扳手调速与手动取料；
    /// - 独立按键碰撞盒（PowerToggle / FilterBox / OutputHatch），顶部过滤盒显示 3D 旋转预览，运行中驱动抓取臂扫掠动画。
    /// </summary>
    public sealed class NetExtractorNode : MonoBehaviour,
        IStatefulMachine, IWrenchInteractable, IMachineDisplayName, IPowerConsumerNode
    {
        public const string TypeId = "NETEXT";

        public PowerEndpointKind PowerKind { get { return PowerEndpointKind.NetExtractor; } }
        public bool IsPowerNodePlaced { get { return _isPlaced; } }
        public Transform PowerNodeTransform { get { return transform; } }
        public bool CanResetPowerBreaker { get { return true; } }
        public bool HasDualPowerLeads { get { return false; } }
        public float CurrentPowerGridDemandW { get { return _logic.ComputeDemandPowerW(_isPlaced, _switchOn, _hasWork); } }
        public void SetGridPowerState(bool powered, bool tripped)
        {
            _isPowered = powered;
            _isGridTripped = tripped;
        }
        public Vector3 GetPowerWorldCenter() { return GetCableBaseWorldPosition(); }
        public Vector3 GetPowerCableBaseWorldPosition() { return GetCableBaseWorldPosition(); }
        public void GetPowerTerminalPositions(Vector3 towardWorldPoint, out Vector3 posRed, out Vector3 posBlue, out Vector3 posJunction, out Vector3 exitDir)
        {
            Transform t = transform;
            posRed = t.TransformPoint(new Vector3(0.42f, 0.30f, 0.56f));
            posBlue = t.TransformPoint(new Vector3(0.54f, 0.30f, 0.56f));
            posJunction = t.TransformPoint(new Vector3(0.48f, 0.22f, 0.64f));
            exitDir = (t.forward - t.up * 0.20f).normalized;
        }

        private Vector3 GetCableBaseWorldPosition()
        {
            return transform.TransformPoint(new Vector3(0.48f, 0.22f, 0.64f));
        }

        public Transform sweepArmPivot;
        public Transform grabberHead;
        public Transform clawLeftPivot;
        public Transform clawRightPivot;
        public Transform winchDrumTransform;
        public Transform outputRollerTransform;
        public Renderer statusLedRenderer;
        public Renderer filterLedRenderer;
        public MeshRenderer filterPreviewSlot;
        public MeshRenderer outputPreviewSlot;

        private readonly NetExtractorLogic _logic = new NetExtractorLogic();
        private readonly List<ItemCollector> _coveredCollectors = new List<ItemCollector>(4);
        private readonly List<int> _extractScratch = new List<int>(8);
        private readonly List<Transform> _outputRollers = new List<Transform>(3);

        private bool _isPlaced;
        private bool _switchOn = true;
        private bool _isPowered;
        private bool _isGridTripped;
        private bool _hasWork;
        private float _collectorScanTimer;
        private float _sweepPhase;
        private float _grabPulseTimer;
        private float _clawOpenDeg = 6f;

        private AutomationPortNode _outputPort;
        private Material _statusLedMat;
        private Material _filterLedMat;

        private int _filterPreviewItemIndex = -1;
        private int _outputPreviewItemIndex = -1;

        public NetExtractorLogic Logic { get { return _logic; } }
        public string MachineTypeId { get { return TypeId; } }
        public Transform MachineTransform { get { return transform; } }
        public bool IsPlaced { get { return _isPlaced; } }
        public bool IsSwitchOn { get { return _switchOn; } }
        public bool IsPowered { get { return _isPowered; } }
        public bool IsGridTripped { get { return _isGridTripped; } }

        public string MachineDisplayName
        {
            get { return LocalizationStore.T("item.net_extractor.name"); }
        }

        public bool IsWrenchTargetActive
        {
            get { return _isPlaced; }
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
            RefreshCoveredCollectors();
            SyncFilterPreview();
            SyncOutputPreview();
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
                if (sweepArmPivot == null) sweepArmPivot = vr.Find("SweepArmPivot");
                if (grabberHead == null && sweepArmPivot != null) grabberHead = sweepArmPivot.Find("GrabberHead");
                if (winchDrumTransform == null && sweepArmPivot != null) winchDrumTransform = sweepArmPivot.Find("WinchDrumPivot");
                if (clawLeftPivot == null && grabberHead != null) clawLeftPivot = grabberHead.Find("ClawLeftPivot");
                if (clawRightPivot == null && grabberHead != null) clawRightPivot = grabberHead.Find("ClawRightPivot");

                _outputRollers.Clear();
                for (int i = 0; i < 3; i++)
                {
                    Transform rTr = vr.Find("OutRollerPivot_" + i);
                    if (rTr != null)
                    {
                        _outputRollers.Add(rTr);
                    }
                }
                if (outputRollerTransform == null && _outputRollers.Count > 0)
                {
                    outputRollerTransform = _outputRollers[_outputRollers.Count / 2];
                }
                if (outputRollerTransform != null && !_outputRollers.Contains(outputRollerTransform))
                {
                    _outputRollers.Add(outputRollerTransform);
                }

                if (statusLedRenderer == null)
                {
                    Transform ledTr = vr.Find("NetExt_StatusLed");
                    if (ledTr == null) ledTr = vr.Find("StatusLed");
                    if (ledTr != null) statusLedRenderer = ledTr.GetComponent<Renderer>();
                }
                if (filterLedRenderer == null)
                {
                    Transform flTr = vr.Find("NetExt_FilterLed");
                    if (flTr == null) flTr = vr.Find("FilterLed");
                    if (flTr != null) filterLedRenderer = flTr.GetComponent<Renderer>();
                }
            }

            if (statusLedRenderer != null && _statusLedMat == null)
            {
                _statusLedMat = statusLedRenderer.material;
            }
            if (filterLedRenderer != null && _filterLedMat == null)
            {
                _filterLedMat = filterLedRenderer.material;
            }

            if (filterPreviewSlot == null)
            {
                Transform existing = transform.Find("NetExtractorFilterPreview");
                if (existing != null)
                {
                    filterPreviewSlot = existing.GetComponent<MeshRenderer>();
                }
                else
                {
                    filterPreviewSlot = IndustrialItemVisuals.CreateSlotVisual(
                        "NetExtractorFilterPreview", transform, new Vector3(0f, 1.48f, 0.10f), Quaternion.identity, 0.72f);
                }
            }
            if (outputPreviewSlot == null)
            {
                Transform existing = transform.Find("NetExtractorOutputPreview");
                if (existing != null)
                {
                    outputPreviewSlot = existing.GetComponent<MeshRenderer>();
                }
                else
                {
                    outputPreviewSlot = IndustrialItemVisuals.CreateSlotVisual(
                        "NetExtractorOutputPreview", transform, new Vector3(0f, 0.72f, 0.44f), Quaternion.identity, 0.78f);
                }
            }
        }

        private void BindAutomationPorts()
        {
            AutomationPortNode[] ports = GetComponentsInChildren<AutomationPortNode>(true);
            if (ports == null || ports.Length == 0)
            {
                return;
            }
            IItemPortHandler outHandler = new DelegateItemPortHandler(null, null, PeekPortOutput, TryPullPortOutput);
            for (int i = 0; i < ports.Length; i++)
            {
                AutomationPortNode p = ports[i];
                if (p != null && p.ProvidesOutput && _outputPort == null)
                {
                    _outputPort = p;
                    p.BindAndActivate(this, outHandler);
                    break;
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

        private int PeekPortOutput(int filterItemIndex)
        {
            if (!_isPlaced || _logic.BufferCount <= 0)
            {
                return 0;
            }
            int nextIdx = _logic.PeekOutputItem();
            if (nextIdx <= 0)
            {
                return 0;
            }
            if (filterItemIndex > 0 && filterItemIndex != nextIdx)
            {
                return 0;
            }
            return nextIdx;
        }

        private bool TryPullPortOutput(int filterItemIndex, out int outItemIndex, out int outCount)
        {
            outItemIndex = 0;
            outCount = 0;
            if (!RaftGameFacade.IsHost || !_isPlaced || _logic.BufferCount <= 0)
            {
                return false;
            }
            int nextIdx = _logic.PeekOutputItem();
            if (nextIdx <= 0)
            {
                return false;
            }
            if (filterItemIndex > 0 && filterItemIndex != nextIdx)
            {
                return false;
            }
            int pulled = _logic.TryDequeueOutput(out outItemIndex);
            if (pulled > 0)
            {
                outCount = pulled;
                SyncOutputPreview();
                IndustrialNetworkSync.BroadcastMachineState(this);
                return true;
            }
            return false;
        }

        private void RefreshCoveredCollectors()
        {
            VanillaCollectionNetAdapter.FindCoveredCollectors(transform, _logic, _coveredCollectors);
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

            _collectorScanTimer -= dt;
            if (_collectorScanTimer <= 0f)
            {
                _collectorScanTimer = 1.0f;
                RefreshCoveredCollectors();
            }

            if (_grabPulseTimer > 0f)
            {
                _grabPulseTimer -= dt;
            }

            bool canRun = _switchOn && _isPowered && !_isGridTripped;
            _hasWork = _switchOn && VanillaCollectionNetAdapter.HasExtractableCandidate(_coveredCollectors, _logic);

            if (RaftGameFacade.IsHost && canRun && _hasWork)
            {
                if (_logic.TickCooldown(dt))
                {
                    if (VanillaCollectionNetAdapter.TryExtractOneFromCollectors(_coveredCollectors, _logic, _extractScratch))
                    {
                        _grabPulseTimer = 0.45f;
                        SyncOutputPreview();
                        IndustrialNetworkSync.BroadcastMachineState(this);
                    }
                }
            }

            if (!RuntimeServices.IsServerOnly)
            {
                UpdateVisuals(dt);
            }
        }

        private void UpdateVisuals(float dt)
        {
            bool running = _switchOn && _isPowered && !_isGridTripped;
            float speedMul = _logic.SpeedTier >= 2 ? 1.85f : 1.0f;

            if (sweepArmPivot != null)
            {
                if (running && (_hasWork || _grabPulseTimer > 0f))
                {
                    _sweepPhase += dt * 2.4f * speedMul;
                    float yaw = Mathf.Sin(_sweepPhase) * 34f;
                    sweepArmPivot.localRotation = Quaternion.Euler(0f, yaw, 0f);
                }
                else
                {
                    sweepArmPivot.localRotation = Quaternion.Slerp(sweepArmPivot.localRotation, Quaternion.identity, dt * 4f);
                }
            }

            if (grabberHead != null)
            {
                float dipY = _grabPulseTimer > 0f ? -0.16f * Mathf.Sin((_grabPulseTimer / 0.45f) * Mathf.PI) : 0f;
                grabberHead.localPosition = new Vector3(0f, -0.10f + dipY, -0.58f);
            }

            // 铰接抓爪开合：下探阶段张开 (+28°)，上提阶段紧咬 (-8°)，空闲回位微张 (+6°)
            float targetClawDeg = 6f;
            if (_grabPulseTimer > 0f)
            {
                float pulseProgress = 1f - Mathf.Clamp01(_grabPulseTimer / 0.45f);
                if (pulseProgress < 0.48f)
                {
                    float tOpen = Mathf.Sin((pulseProgress / 0.48f) * Mathf.PI * 0.5f);
                    targetClawDeg = Mathf.Lerp(6f, 28f, tOpen);
                }
                else
                {
                    float tClamp = Mathf.Clamp01((pulseProgress - 0.48f) / 0.24f);
                    targetClawDeg = Mathf.Lerp(28f, -8f, tClamp);
                }
            }
            _clawOpenDeg = dt > 0f ? Mathf.Lerp(_clawOpenDeg, targetClawDeg, Mathf.Clamp01(dt * 18f)) : targetClawDeg;
            if (clawLeftPivot != null)
            {
                clawLeftPivot.localRotation = Quaternion.Euler(0f, 0f, -_clawOpenDeg);
            }
            if (clawRightPivot != null)
            {
                clawRightPivot.localRotation = Quaternion.Euler(0f, 0f, _clawOpenDeg);
            }

            // 绞盘卷筒正反转：下探放绳正转，提升收绳反转，扫掠期间低速微动
            if (winchDrumTransform != null && dt > 0f)
            {
                float winchDegPerSec = 0f;
                if (_grabPulseTimer > 0f)
                {
                    float pulseProgress = 1f - Mathf.Clamp01(_grabPulseTimer / 0.45f);
                    winchDegPerSec = pulseProgress < 0.5f ? (420f * speedMul) : (-420f * speedMul);
                }
                else if (running && _hasWork)
                {
                    winchDegPerSec = 36f * speedMul;
                }
                if (Mathf.Abs(winchDegPerSec) > 0.1f)
                {
                    winchDrumTransform.Rotate(winchDegPerSec * dt, 0f, 0f, Space.Self);
                }
            }

            // 前置出料滚筒连续转动（运行或有缓冲物时驱动）
            if (dt > 0f && running && (_hasWork || _grabPulseTimer > 0f || _logic.BufferCount > 0))
            {
                float rollerDegPerSec = (_grabPulseTimer > 0f ? 280f : 185f) * speedMul;
                if (_outputRollers.Count > 0)
                {
                    for (int i = 0; i < _outputRollers.Count; i++)
                    {
                        if (_outputRollers[i] != null)
                        {
                            _outputRollers[i].Rotate(rollerDegPerSec * dt, 0f, 0f, Space.Self);
                        }
                    }
                }
                else if (outputRollerTransform != null)
                {
                    outputRollerTransform.Rotate(rollerDegPerSec * dt, 0f, 0f, Space.Self);
                }
            }

            if (filterPreviewSlot != null && filterPreviewSlot.gameObject.activeSelf)
            {
                filterPreviewSlot.transform.Rotate(0f, 55f * dt, 0f, Space.Self);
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
                else if (!_switchOn)
                {
                    col = new Color(0.95f, 0.68f, 0.14f, 1f);
                    em = 0.6f;
                }
                else if (!_isPowered)
                {
                    col = new Color(0.65f, 0.14f, 0.14f, 1f);
                    em = 0.35f;
                }
                else if (_hasWork || _grabPulseTimer > 0f)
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

            if (_filterLedMat != null)
            {
                bool hasFilter = _logic.FilterItemIndex > 0;
                Color fcol = hasFilter ? new Color(0.16f, 0.86f, 1.0f, 1f) : new Color(0.16f, 0.22f, 0.26f, 1f);
                ApplyLedColor(_filterLedMat, fcol, hasFilter ? 1.5f : 0.15f);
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
            if (RuntimeServices.IsServerOnly || filterPreviewSlot == null)
            {
                return;
            }
            int idx = _logic.FilterItemIndex;
            if (idx == _filterPreviewItemIndex)
            {
                return;
            }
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
            if (RuntimeServices.IsServerOnly || outputPreviewSlot == null)
            {
                return;
            }
            int idx = _logic.PeekOutputItem();
            if (idx == _outputPreviewItemIndex)
            {
                return;
            }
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
        // 物理交互（严格 Action-Only HUD）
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
                RaftGameFacade.ShowInteractPrompt(LocalizationStore.T(_switchOn ? "hud.net_extractor.power_off" : "hud.net_extractor.power_on"), localPlayer);
                if (RaftGameFacade.IsButtonDown("Interact"))
                {
                    string fb;
                    IndustrialNetworkSync.RequestMachineCommand(this, "toggle_power", null, out fb);
                }
                return;
            }

            if (controlId == "FilterBox")
            {
                if (held != null && held.UniqueIndex > 0)
                {
                    RaftGameFacade.ShowInteractPrompt(
                        LocalizationStore.T("hud.net_extractor.set_filter", RaftGameFacade.GetItemDisplayName(held)),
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
                if (_logic.FilterItemIndex > 0)
                {
                    RaftGameFacade.ShowInteractPrompt(LocalizationStore.T("hud.net_extractor.clear_filter"), localPlayer);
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

            if (controlId == "OutputHatch")
            {
                int peekIdx = _logic.PeekOutputItem();
                if (peekIdx > 0 && _logic.BufferCount > 0)
                {
                    Item_Base peekItem = ItemManager.GetItemByIndex(peekIdx);
                    string label = "1 " + RaftGameFacade.GetItemDisplayName(peekItem);
                    RaftGameFacade.ShowInteractPrompt(LocalizationStore.T("hud.net_extractor.take_output", label), localPlayer);
                    if (RaftGameFacade.IsButtonDown("Interact"))
                    {
                        TryManualTakeOutput(localPlayer, peekIdx);
                    }
                    return;
                }
                RaftGameFacade.HideHud();
                return;
            }

            RaftGameFacade.HideHud();
        }

        private void TryManualTakeOutput(Network_Player localPlayer, int expectedItemIdx)
        {
            if (localPlayer == null || localPlayer.Inventory == null || expectedItemIdx <= 0)
            {
                return;
            }
            string fb;
            if (IndustrialNetworkSync.RequestMachineCommand(this, "take_output", null, out fb))
            {
                Item_Base item = ItemManager.GetItemByIndex(expectedItemIdx);
                if (item != null)
                {
                    localPlayer.Inventory.AddItem(item.UniqueName, 1);
                }
            }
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
            if (data == null)
            {
                return;
            }
            data["on"] = _switchOn ? "1" : "0";
            _logic.WriteState(data);
        }

        public void ApplyState(Dictionary<string, string> data)
        {
            if (data == null)
            {
                return;
            }
            string raw;
            if (data.TryGetValue("on", out raw))
            {
                _switchOn = raw != "0";
            }
            _logic.ApplyState(data);
            SyncFilterPreview();
            SyncOutputPreview();
            UpdateVisuals(0f);
        }

        public bool ExecuteHostCommand(string command, Dictionary<string, string> args, out string feedback)
        {
            feedback = null;
            if (!_isPlaced)
            {
                return false;
            }
            if (command == "toggle_power")
            {
                _switchOn = !_switchOn;
                return true;
            }
            if (command == "cycle_speed")
            {
                _logic.CycleSpeedTier();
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
                _logic.SetFilter(itemIdx);
                SyncFilterPreview();
                return true;
            }
            if (command == "take_output")
            {
                int removedIdx;
                if (_logic.TryDequeueOutput(out removedIdx) > 0)
                {
                    SyncOutputPreview();
                    return true;
                }
                return false;
            }
            return false;
        }
    }
}
