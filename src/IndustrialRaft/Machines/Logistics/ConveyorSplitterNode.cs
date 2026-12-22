using System.Collections.Generic;
using IndustrialRaft.Compat;
using IndustrialRaft.Core;
using IndustrialRaft.Systems;
using IndustrialRaft.Systems.Logistics;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Machines
{
    public enum SplitterZoneMode
    {
        Main = 0,
        LeftFilter = 1,
        RightFilter = 2
    }

    public sealed class SplitterInteractZone : MonoBehaviour, IRaycastable
    {
        public ConveyorSplitterNode ownerNode;
        public SplitterZoneMode zoneMode = SplitterZoneMode.Main;

        public void OnRayEnter() { if (ownerNode != null) ownerNode.HandleZoneRayEnter(zoneMode); }
        public void OnIsRayed() { if (ownerNode != null) ownerNode.HandleZoneIsRayed(zoneMode); }
        public void OnRayExit() { if (ownerNode != null) ownerNode.HandleZoneRayExit(zoneMode); }
    }

    /// <summary>
    /// 自动化三向智能分拣分流器（1×1 甲板 1.50m 网格，承载面高 0.65m，底部悬空 12cm 允许电线无碰撞穿行）：
    /// 1. 通过 4 个标准 AutomationPortNode（后进 + 前/左/右三出）与连续点对点传送带直接相连；
    /// 2. 未设置过滤时对所有已连出传送带轮询均衡分流；
    /// 3. 对准左/右侧青色过滤箱手持任意物品按 E 设为专属过滤物品（空手按 E 清除），上方实时旋转显示 3D 过滤图标。
    /// </summary>
    public sealed class ConveyorSplitterNode : MonoBehaviour, IRaycastable, IStatefulMachine, IWrenchInteractable, IMachineDisplayName
    {
        public const string TypeId = "SPLIT";

        public Transform diverterPivot;
        public Renderer trackRenderer;
        public Renderer statusLedRenderer;
        public Renderer leftLedRenderer;
        public Renderer rightLedRenderer;

        public MeshRenderer itemVisualSlot;
        public MeshRenderer leftFilterPreviewSlot;
        public MeshRenderer rightFilterPreviewSlot;

        public GameObject mainInteractZoneObj;
        public GameObject leftInteractZoneObj;
        public GameObject rightInteractZoneObj;

        private readonly ConveyorSplitterRouter _router = new ConveyorSplitterRouter();
        private bool _isPlaced;
        private bool _isPaused;
        private int _speedTier = 1;

        private int _carriedItemIndex;
        private float _carriedProgress;
        private SplitterOutputChannel _activeChannel = SplitterOutputChannel.Straight;

        private float _currentGateAngle;
        private float _targetGateAngle;

        private AutomationPortNode _inputPort;
        private AutomationPortNode _straightOutPort;
        private AutomationPortNode _leftOutPort;
        private AutomationPortNode _rightOutPort;

        private ConveyorBeltSpan _straightOutSpan;
        private ConveyorBeltSpan _leftOutSpan;
        private ConveyorBeltSpan _rightOutSpan;

        private Material _statusLedMat;
        private Material _leftLedMat;
        private Material _rightLedMat;
        private bool _isHovered;
        private string _feedbackMessage;
        private float _feedbackTimer;

        public string MachineTypeId { get { return TypeId; } }
        public Transform MachineTransform { get { return transform; } }
        public bool IsPlaced { get { return _isPlaced; } }
        public bool IsPaused { get { return _isPaused; } }
        public int LeftFilterItemIndex { get { return _router.LeftFilterItemIndex; } }
        public int RightFilterItemIndex { get { return _router.RightFilterItemIndex; } }

        public AutomationPortNode InputPort { get { return _inputPort; } }
        public AutomationPortNode StraightOutPort { get { return _straightOutPort; } }
        public AutomationPortNode LeftOutPort { get { return _leftOutPort; } }
        public AutomationPortNode RightOutPort { get { return _rightOutPort; } }

        private void Awake()
        {
            ResolveVisualSlotsIfNeeded();
            CacheLedMaterials();
            RefreshTrackMaterial();
            RefreshLedVisuals();
            RefreshFilterPreviewSlots();
            SyncCarriedItemVisual();
        }

        private void ResolveVisualSlotsIfNeeded()
        {
            if (!RuntimeServices.HasClient)
            {
                return;
            }
            if (itemVisualSlot == null)
            {
                Transform t = transform.Find("SplitterCarriedSlot");
                itemVisualSlot = t != null ? t.GetComponent<MeshRenderer>() : null;
                if (itemVisualSlot == null)
                {
                    itemVisualSlot = IndustrialItemVisuals.CreateSlotVisual(
                        "SplitterCarriedSlot", transform, new Vector3(0f, IndustrialItemVisuals.StandardConveyorSurfaceY, 0f), Quaternion.identity, 1.0f);
                }
            }
            if (leftFilterPreviewSlot == null)
            {
                Transform t = transform.Find("LeftFilterBadge");
                leftFilterPreviewSlot = t != null ? t.GetComponent<MeshRenderer>() : null;
                if (leftFilterPreviewSlot == null)
                {
                    leftFilterPreviewSlot = IndustrialItemVisuals.CreateSlotVisual(
                        "LeftFilterBadge", transform, new Vector3(-0.52f, 1.36f, 0f), Quaternion.identity, 0.56f);
                }
            }
            if (rightFilterPreviewSlot == null)
            {
                Transform t = transform.Find("RightFilterBadge");
                rightFilterPreviewSlot = t != null ? t.GetComponent<MeshRenderer>() : null;
                if (rightFilterPreviewSlot == null)
                {
                    rightFilterPreviewSlot = IndustrialItemVisuals.CreateSlotVisual(
                        "RightFilterBadge", transform, new Vector3(0.52f, 1.36f, 0f), Quaternion.identity, 0.56f);
                }
            }
        }

        private void CacheLedMaterials()
        {
            if (statusLedRenderer != null && _statusLedMat == null) _statusLedMat = statusLedRenderer.material;
            if (leftLedRenderer != null && _leftLedMat == null) _leftLedMat = leftLedRenderer.material;
            if (rightLedRenderer != null && _rightLedMat == null) _rightLedMat = rightLedRenderer.material;
        }

        public void OnBlockPlacedInterface() { ActivateSplitter(); }
        public void OnBlockPlaced() { ActivateSplitter(); }

        private void ActivateSplitter()
        {
            if (_isPlaced) return;
            _isPlaced = true;
            ResolveVisualSlotsIfNeeded();
            CacheLedMaterials();
            EnsureInteractLayers();
            BindPorts();
            MachineStateRegistry.Register(this);
            ConveyorNetworkManager.RegisterSplitter(this);
            RefreshTrackMaterial();
            RefreshLedVisuals();
            RefreshFilterPreviewSlots();
            SyncCarriedItemVisual();
        }

        private void EnsureInteractLayers()
        {
            int layer = RaftGameFacade.InteractLayer;
            if (layer < 0) return;
            if (mainInteractZoneObj != null) mainInteractZoneObj.layer = layer;
            if (leftInteractZoneObj != null) leftInteractZoneObj.layer = layer;
            if (rightInteractZoneObj != null) rightInteractZoneObj.layer = layer;
        }

        private void BindPorts()
        {
            AutomationPortNode[] ports = GetComponentsInChildren<AutomationPortNode>(true);
            IItemPortHandler inHandler = new DelegateItemPortHandler(
                canAccept: delegate(int itemIdx) { return _isPlaced && !_isPaused && itemIdx != 0 && _carriedItemIndex == 0; },
                tryPush: delegate(int itemIdx, int maxCount)
                {
                    if (!RaftGameFacade.IsHost || !_isPlaced || _isPaused || maxCount <= 0 || _carriedItemIndex != 0) return 0;
                    _carriedItemIndex = itemIdx;
                    _carriedProgress = 0.02f;
                    _activeChannel = SplitterOutputChannel.Straight;
                    SyncCarriedItemVisual();
                    IndustrialNetworkSync.BroadcastMachineState(this);
                    return 1;
                });

            // 三个出口由分拣器主动推送给相连的 ConveyorBeltSpan，不让外部乱抽
            IItemPortHandler passiveOut = new DelegateItemPortHandler();

            if (ports != null)
            {
                for (int i = 0; i < ports.Length; i++)
                {
                    AutomationPortNode p = ports[i];
                    if (p == null) continue;
                    if (p.portTag == "split_in") { _inputPort = p; p.BindAndActivate(this, inHandler); }
                    else if (p.portTag == "split_straight") { _straightOutPort = p; p.BindAndActivate(this, passiveOut); }
                    else if (p.portTag == "split_left") { _leftOutPort = p; p.BindAndActivate(this, passiveOut); }
                    else if (p.portTag == "split_right") { _rightOutPort = p; p.BindAndActivate(this, passiveOut); }
                }
            }
        }

        internal void RefreshConnectedSpans()
        {
            _straightOutSpan = (_straightOutPort != null && _straightOutPort.ConnectedPort != null)
                ? (_straightOutPort.ConnectedPort.OwnerMachine as ConveyorBeltSpan) : null;
            _leftOutSpan = (_leftOutPort != null && _leftOutPort.ConnectedPort != null)
                ? (_leftOutPort.ConnectedPort.OwnerMachine as ConveyorBeltSpan) : null;
            _rightOutSpan = (_rightOutPort != null && _rightOutPort.ConnectedPort != null)
                ? (_rightOutPort.ConnectedPort.OwnerMachine as ConveyorBeltSpan) : null;
        }

        private void OnDestroy()
        {
            if (_isPlaced && _carriedItemIndex != 0 && !RaftGameFacade.IsGameLoading && !RaftGameFacade.InMenuScene)
            {
                Network_Player localPlayer = RaftGameFacade.LocalPlayer;
                if (localPlayer != null && localPlayer.Inventory != null)
                {
                    Item_Base it = ItemManager.GetItemByIndex(_carriedItemIndex);
                    if (it != null) localPlayer.Inventory.AddItem(it.UniqueName, 1);
                }
            }
            if (_inputPort != null) _inputPort.Deactivate();
            if (_straightOutPort != null) _straightOutPort.Deactivate();
            if (_leftOutPort != null) _leftOutPort.Deactivate();
            if (_rightOutPort != null) _rightOutPort.Deactivate();
            MachineStateRegistry.Unregister(this);
            ConveyorNetworkManager.UnregisterSplitter(this);
        }

        public void StepSimulation(float dt, bool isHostAuthority)
        {
            if (!_isPlaced) return;

            if (_feedbackTimer > 0f)
            {
                _feedbackTimer -= dt;
                if (_feedbackTimer <= 0f) _feedbackMessage = null;
            }

            float spin = 42f * dt;
            if (leftFilterPreviewSlot != null && leftFilterPreviewSlot.gameObject.activeSelf)
                leftFilterPreviewSlot.transform.Rotate(Vector3.up, spin, Space.Self);
            if (rightFilterPreviewSlot != null && rightFilterPreviewSlot.gameObject.activeSelf)
                rightFilterPreviewSlot.transform.Rotate(Vector3.up, -spin, Space.Self);

            if (diverterPivot != null)
            {
                _currentGateAngle = Mathf.Lerp(_currentGateAngle, _targetGateAngle, Mathf.Clamp01(dt * 12f));
                diverterPivot.localRotation = Quaternion.Euler(0f, _currentGateAngle, 0f);
            }

            if (_isPaused) return;

            float speed = _speedTier >= 2 ? ConveyorBeltSpan.Speed2xMetersPerSec : ConveyorBeltSpan.Speed1xMetersPerSec;
            float dProg = (speed / 1.40f) * dt;

            if (_carriedItemIndex != 0)
            {
                if (_carriedProgress < 0.48f)
                {
                    _carriedProgress = Mathf.Min(0.48f, _carriedProgress + dProg);
                }

                if (_carriedProgress >= 0.48f && _carriedProgress < 0.50f && isHostAuthority)
                {
                    bool sReady = _straightOutSpan != null && _straightOutSpan.CanAcceptAtStart;
                    bool lReady = _leftOutSpan != null && _leftOutSpan.CanAcceptAtStart;
                    bool rReady = _rightOutSpan != null && _rightOutSpan.CanAcceptAtStart;

                    SplitterOutputChannel chosen = _router.ChooseOutput(_carriedItemIndex, sReady, lReady, rReady);
                    if (chosen != SplitterOutputChannel.None)
                    {
                        _activeChannel = chosen;
                        _carriedProgress = 0.50f;
                        UpdateGateTargetAngle(_activeChannel);
                        IndustrialNetworkSync.BroadcastMachineState(this);
                    }
                }
                else if (_carriedProgress >= 0.50f)
                {
                    _carriedProgress = Mathf.Min(1.0f, _carriedProgress + dProg);
                    UpdateGateTargetAngle(_activeChannel);

                    if (_carriedProgress >= 0.98f && isHostAuthority)
                    {
                        ConveyorBeltSpan targetSpan = null;
                        if (_activeChannel == SplitterOutputChannel.Straight) targetSpan = _straightOutSpan;
                        else if (_activeChannel == SplitterOutputChannel.Left) targetSpan = _leftOutSpan;
                        else if (_activeChannel == SplitterOutputChannel.Right) targetSpan = _rightOutSpan;

                        if (targetSpan != null && targetSpan.TryPushItemAtStart(_carriedItemIndex))
                        {
                            _carriedItemIndex = 0;
                            _carriedProgress = 0f;
                            _targetGateAngle = 0f;
                            IndustrialNetworkSync.BroadcastMachineState(this);
                            IndustrialNetworkSync.BroadcastConveyorSpanState(targetSpan);
                        }
                    }
                }
            }
            else
            {
                _targetGateAngle = 0f;
            }

            SyncCarriedItemVisual();
        }

        private void UpdateGateTargetAngle(SplitterOutputChannel ch)
        {
            if (ch == SplitterOutputChannel.Left) _targetGateAngle = 42f;
            else if (ch == SplitterOutputChannel.Right) _targetGateAngle = -42f;
            else _targetGateAngle = 0f;
        }

        private void SyncCarriedItemVisual()
        {
            ResolveVisualSlotsIfNeeded();
            if (itemVisualSlot == null) return;
            if (_carriedItemIndex == 0)
            {
                IndustrialItemVisuals.ApplyItemToSlot(itemVisualSlot, 0, 0f);
                return;
            }

            float y = IndustrialItemVisuals.StandardConveyorSurfaceY;
            Vector3 pos;
            if (_carriedProgress <= 0.50f)
            {
                float k = _carriedProgress / 0.50f;
                pos = new Vector3(0f, y, Mathf.Lerp(-0.74f, 0f, k));
            }
            else
            {
                float k = (_carriedProgress - 0.50f) / 0.50f;
                if (_activeChannel == SplitterOutputChannel.Left)
                    pos = new Vector3(Mathf.Lerp(0f, -0.74f, k), y, 0f);
                else if (_activeChannel == SplitterOutputChannel.Right)
                    pos = new Vector3(Mathf.Lerp(0f, 0.74f, k), y, 0f);
                else
                    pos = new Vector3(0f, y, Mathf.Lerp(0f, 0.74f, k));
            }

            itemVisualSlot.transform.localPosition = pos;
            itemVisualSlot.transform.localRotation = Quaternion.identity;
            IndustrialItemVisuals.ApplyItemToSlot(itemVisualSlot, _carriedItemIndex, 0f);
        }

        private void RefreshTrackMaterial()
        {
            if (trackRenderer == null) return;
            int tier = _isPaused ? 0 : (_speedTier >= 2 ? 2 : 1);
            Material m = ConveyorNetworkManager.GetSharedTrackMaterial(tier);
            if (m != null) trackRenderer.sharedMaterial = m;
        }

        private void RefreshLedVisuals()
        {
            Color mainCol = _isPaused
                ? new Color(0.95f, 0.56f, 0.10f, 1f)
                : (_speedTier >= 2 ? new Color(0.16f, 0.88f, 1.0f, 1f) : new Color(0.16f, 0.96f, 0.58f, 1f));
            ApplyLed(_statusLedMat, mainCol, _isPaused ? 1.0f : 1.7f);

            bool hasLeft = _router.LeftFilterItemIndex != 0;
            ApplyLed(_leftLedMat, hasLeft ? new Color(0.18f, 0.84f, 1.0f, 1f) : new Color(0.24f, 0.30f, 0.34f, 1f), hasLeft ? 2.0f : 0.25f);

            bool hasRight = _router.RightFilterItemIndex != 0;
            ApplyLed(_rightLedMat, hasRight ? new Color(1.0f, 0.68f, 0.14f, 1f) : new Color(0.24f, 0.30f, 0.34f, 1f), hasRight ? 2.0f : 0.25f);
        }

        private void RefreshFilterPreviewSlots()
        {
            ResolveVisualSlotsIfNeeded();
            if (leftFilterPreviewSlot != null)
                IndustrialItemVisuals.ApplyItemToSlot(leftFilterPreviewSlot, _router.LeftFilterItemIndex, 0f);
            if (rightFilterPreviewSlot != null)
                IndustrialItemVisuals.ApplyItemToSlot(rightFilterPreviewSlot, _router.RightFilterItemIndex, 0f);
        }

        private static void ApplyLed(Material mat, Color c, float em)
        {
            if (mat == null) return;
            mat.color = c;
            if (mat.HasProperty("_EmissionColor"))
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", c * em);
            }
        }

        public void WriteState(Dictionary<string, string> data)
        {
            data["p"] = StateCodec.FormatBool(_isPaused);
            data["spd"] = StateCodec.FormatInt(_speedTier);
            data["lf"] = StateCodec.FormatInt(_router.LeftFilterItemIndex);
            data["rf"] = StateCodec.FormatInt(_router.RightFilterItemIndex);
            data["rr"] = StateCodec.FormatInt(_router.RoundRobinCursor);
            data["ci"] = StateCodec.FormatInt(_carriedItemIndex);
            data["cp"] = StateCodec.FormatFloat(_carriedProgress);
            data["ch"] = StateCodec.FormatInt((int)_activeChannel);
        }

        public void ApplyState(Dictionary<string, string> data)
        {
            _isPaused = StateCodec.GetBool(data, "p", _isPaused);
            _speedTier = Mathf.Clamp(StateCodec.GetInt(data, "spd", _speedTier), 1, 2);
            _router.LeftFilterItemIndex = StateCodec.GetInt(data, "lf", _router.LeftFilterItemIndex);
            _router.RightFilterItemIndex = StateCodec.GetInt(data, "rf", _router.RightFilterItemIndex);
            _router.RoundRobinCursor = StateCodec.GetInt(data, "rr", _router.RoundRobinCursor);
            _carriedItemIndex = StateCodec.GetInt(data, "ci", _carriedItemIndex);
            _carriedProgress = Mathf.Clamp01(StateCodec.GetFloat(data, "cp", _carriedProgress));
            _activeChannel = (SplitterOutputChannel)StateCodec.GetInt(data, "ch", (int)_activeChannel);
            UpdateGateTargetAngle(_activeChannel);
            RefreshTrackMaterial();
            RefreshLedVisuals();
            RefreshFilterPreviewSlots();
            SyncCarriedItemVisual();
        }

        public bool ExecuteHostCommand(string command, Dictionary<string, string> args, out string feedback)
        {
            feedback = string.Empty;
            if (command == "toggle_pause")
            {
                _isPaused = !_isPaused;
                RefreshTrackMaterial();
                RefreshLedVisuals();
                feedback = _isPaused
                    ? LocalizationStore.T("hud.splitter.paused")
                    : LocalizationStore.T("hud.splitter.started", _speedTier);
                return true;
            }
            if (command == "cycle_speed")
            {
                if (_isPaused) { _isPaused = false; _speedTier = 1; }
                else if (_speedTier == 1) { _speedTier = 2; }
                else { _isPaused = true; }
                RefreshTrackMaterial();
                RefreshLedVisuals();
                feedback = GetStatusLabel();
                return true;
            }
            if (command == "set_left_filter")
            {
                int idx = StateCodec.GetInt(args, "item", 0);
                bool hadFilter = _router.LeftFilterItemIndex != 0;
                _router.LeftFilterItemIndex = idx;
                RefreshLedVisuals();
                RefreshFilterPreviewSlots();
                feedback = idx != 0
                    ? LocalizationStore.T("hud.splitter.left_filter_set", GetItemDisplayName(idx))
                    : (hadFilter ? LocalizationStore.T("hud.splitter.left_filter_cleared") : LocalizationStore.T("hud.splitter.left_filter_none"));
                return true;
            }
            if (command == "set_right_filter")
            {
                int idx = StateCodec.GetInt(args, "item", 0);
                bool hadFilter = _router.RightFilterItemIndex != 0;
                _router.RightFilterItemIndex = idx;
                RefreshLedVisuals();
                RefreshFilterPreviewSlots();
                feedback = idx != 0
                    ? LocalizationStore.T("hud.splitter.right_filter_set", GetItemDisplayName(idx))
                    : (hadFilter ? LocalizationStore.T("hud.splitter.right_filter_cleared") : LocalizationStore.T("hud.splitter.right_filter_none"));
                return true;
            }
            if (command == "take_carried")
            {
                if (_carriedItemIndex != 0)
                {
                    _carriedItemIndex = 0;
                    _carriedProgress = 0f;
                    SyncCarriedItemVisual();
                    feedback = LocalizationStore.T("hud.splitter.took_carried");
                    return true;
                }
                return false;
            }
            return false;
        }

        public string GetStatusLabel()
        {
            string mode = _isPaused
                ? LocalizationStore.T("hud.logistics.speed_paused")
                : (_speedTier >= 2 ? LocalizationStore.T("hud.logistics.speed_2x") : LocalizationStore.T("hud.logistics.speed_1x"));
            string lf = _router.LeftFilterItemIndex != 0 ? GetItemDisplayName(_router.LeftFilterItemIndex) : LocalizationStore.T("hud.splitter.filter_balanced");
            string rf = _router.RightFilterItemIndex != 0 ? GetItemDisplayName(_router.RightFilterItemIndex) : LocalizationStore.T("hud.splitter.filter_balanced");
            return LocalizationStore.T("hud.splitter.status", mode, lf, rf);
        }

        private static string GetItemDisplayName(int itemIndex)
        {
            if (itemIndex == 0) return LocalizationStore.T("hud.common.none");
            Item_Base item = ItemManager.GetItemByIndex(itemIndex);
            if (item == null) return "#" + itemIndex;
            if (item.settings_Inventory != null && !string.IsNullOrEmpty(item.settings_Inventory.DisplayName))
                return item.settings_Inventory.DisplayName;
            return item.UniqueName;
        }

        public void OnRayEnter() { HandleZoneRayEnter(SplitterZoneMode.Main); }
        public void OnIsRayed() { HandleZoneIsRayed(SplitterZoneMode.Main); }
        public void OnRayExit() { HandleZoneRayExit(SplitterZoneMode.Main); }

        public void HandleZoneRayEnter(SplitterZoneMode mode) { _isHovered = true; }

        public void HandleZoneIsRayed(SplitterZoneMode mode)
        {
            if (!_isPlaced || CanvasHelper.ActiveMenu != MenuType.None) return;
            Network_Player localPlayer = RaftGameFacade.LocalPlayer;
            if (localPlayer == null) return;

            // 读取快捷栏当前选中格（兼容所有不可手持的矿粉、精矿浆、电解晶、沙子、黏土、金属锭等产物！）
            Item_Base selectedItem = RaftGameFacade.GetSelectedHotbarItem(localPlayer);
            if (selectedItem != null && (selectedItem.UniqueName == PluginInfo.ItemNameCableConnector || selectedItem.UniqueName == PluginInfo.ItemNameConveyorBelt))
                return;

            string rPrompt = _isPaused
                ? LocalizationStore.T("hud.splitter.prompt_start")
                : LocalizationStore.T("hud.splitter.prompt_pause");

            if (!string.IsNullOrEmpty(_feedbackMessage))
            {
                RaftGameFacade.ShowPlainPrompt(_feedbackMessage, localPlayer);
            }
            else if (mode == SplitterZoneMode.LeftFilter)
            {
                string cur = _router.LeftFilterItemIndex != 0 ? GetItemDisplayName(_router.LeftFilterItemIndex) : LocalizationStore.T("hud.splitter.filter_unset");
                if (selectedItem != null)
                {
                    RaftGameFacade.ShowDualPrompt(
                        LocalizationStore.T("hud.splitter.prompt_left_set", cur, GetItemDisplayName(selectedItem.UniqueIndex)),
                        RaftGameFacade.GetInteractKey(),
                        rPrompt,
                        RaftGameFacade.GetRotateKey(),
                        localPlayer);
                }
                else if (_router.LeftFilterItemIndex != 0)
                {
                    RaftGameFacade.ShowDualPrompt(
                        LocalizationStore.T("hud.splitter.prompt_left_clear", cur),
                        RaftGameFacade.GetInteractKey(),
                        rPrompt,
                        RaftGameFacade.GetRotateKey(),
                        localPlayer);
                }
                else
                {
                    RaftGameFacade.ShowKeyPrompt(rPrompt, RaftGameFacade.GetRotateKey(), localPlayer);
                }
            }
            else if (mode == SplitterZoneMode.RightFilter)
            {
                string cur = _router.RightFilterItemIndex != 0 ? GetItemDisplayName(_router.RightFilterItemIndex) : LocalizationStore.T("hud.splitter.filter_unset");
                if (selectedItem != null)
                {
                    RaftGameFacade.ShowDualPrompt(
                        LocalizationStore.T("hud.splitter.prompt_right_set", cur, GetItemDisplayName(selectedItem.UniqueIndex)),
                        RaftGameFacade.GetInteractKey(),
                        rPrompt,
                        RaftGameFacade.GetRotateKey(),
                        localPlayer);
                }
                else if (_router.RightFilterItemIndex != 0)
                {
                    RaftGameFacade.ShowDualPrompt(
                        LocalizationStore.T("hud.splitter.prompt_right_clear", cur),
                        RaftGameFacade.GetInteractKey(),
                        rPrompt,
                        RaftGameFacade.GetRotateKey(),
                        localPlayer);
                }
                else
                {
                    RaftGameFacade.ShowKeyPrompt(rPrompt, RaftGameFacade.GetRotateKey(), localPlayer);
                }
            }
            else if (_carriedItemIndex != 0)
            {
                RaftGameFacade.ShowDualPrompt(
                    LocalizationStore.T("hud.splitter.prompt_main_take", GetItemDisplayName(_carriedItemIndex)),
                    RaftGameFacade.GetInteractKey(),
                    rPrompt,
                    RaftGameFacade.GetRotateKey(),
                    localPlayer);
            }
            else
            {
                RaftGameFacade.ShowKeyPrompt(rPrompt, RaftGameFacade.GetRotateKey(), localPlayer);
            }

            if (MyInput.GetButtonDown("Rotate") || Input.GetKeyDown(KeyCode.R))
            {
                string fb;
                IndustrialNetworkSync.RequestMachineCommand(this, "toggle_pause", null, out fb);
                if (!string.IsNullOrEmpty(fb)) { _feedbackMessage = fb; _feedbackTimer = 1.8f; }
                return;
            }

            if (MyInput.GetButtonDown("Interact"))
            {
                if (mode == SplitterZoneMode.LeftFilter || mode == SplitterZoneMode.RightFilter)
                {
                    int targetItemIndex = selectedItem != null ? selectedItem.UniqueIndex : 0;
                    Dictionary<string, string> args = new Dictionary<string, string>();
                    args["item"] = StateCodec.FormatInt(targetItemIndex);
                    string cmd = (mode == SplitterZoneMode.LeftFilter) ? "set_left_filter" : "set_right_filter";
                    string fb;
                    IndustrialNetworkSync.RequestMachineCommand(this, cmd, args, out fb);
                    if (!string.IsNullOrEmpty(fb)) { _feedbackMessage = fb; _feedbackTimer = 2.0f; }
                }
                else if (_carriedItemIndex != 0 && localPlayer.Inventory != null)
                {
                    int idx = _carriedItemIndex;
                    string fb;
                    if (IndustrialNetworkSync.RequestMachineCommand(this, "take_carried", null, out fb))
                    {
                        Item_Base it = ItemManager.GetItemByIndex(idx);
                        if (it != null) localPlayer.Inventory.AddItem(it.UniqueName, 1);
                        _feedbackMessage = LocalizationStore.T("hud.logistics.took_item");
                        _feedbackTimer = 1.5f;
                    }
                }
            }
        }

        public string MachineDisplayName
        {
            get { return LocalizationStore.T("item.conveyor_splitter.name"); }
        }

        public bool IsWrenchTargetActive
        {
            get { return _isPlaced; }
        }

        public bool HandleWrenchLeftClick(out string toastMessage)
        {
            string fb;
            IndustrialNetworkSync.RequestMachineCommand(this, "cycle_speed", null, out fb);
            toastMessage = !string.IsNullOrEmpty(fb) ? fb : GetStatusLabel();
            return true;
        }

        public void HandleZoneRayExit(SplitterZoneMode mode)
        {
            if (!_isHovered) return;
            _isHovered = false;
            RaftGameFacade.HideHud();
        }
    }
}
