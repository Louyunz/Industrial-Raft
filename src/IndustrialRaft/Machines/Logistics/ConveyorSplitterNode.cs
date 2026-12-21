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

    /// <summary>
    /// 分拣分流器分区射线代理（左过滤箱 / 右过滤箱 / 主体），零弹窗纯实景交互。
    /// </summary>
    public sealed class SplitterInteractZone : MonoBehaviour, IRaycastable
    {
        public ConveyorSplitterNode ownerNode;
        public SplitterZoneMode zoneMode = SplitterZoneMode.Main;

        public void OnRayEnter()
        {
            if (ownerNode != null) ownerNode.HandleZoneRayEnter(zoneMode);
        }

        public void OnIsRayed()
        {
            if (ownerNode != null) ownerNode.HandleZoneIsRayed(zoneMode);
        }

        public void OnRayExit()
        {
            if (ownerNode != null) ownerNode.HandleZoneRayExit(zoneMode);
        }
    }

    /// <summary>
    /// 自动化三向智能分拣分流器（1×1 甲板 1.50m 网格，承载面高 0.65m）：
    /// 1. 后方 (-Z) 进料，前方 (+Z) 直通出料、左侧 (-X) 与右侧 (+X) 侧向分拣/分流出料；
    /// 2. 未设置过滤时对所有已连通出口执行轮询（Round-Robin）均衡分流；
    /// 3. 对准左/右青色过滤箱：手持目标物品按 E 即刻设为该侧专属过滤物品（空手按 E 清除过滤），上方实时悬浮显示 3D 过滤图标；
    /// 4. 命中过滤的副产物（如沙子/黏土/爆炸粉末）严格分流至对应侧口，绝不污染直通主产线，内置机械气动拨板实时摆动动画。
    /// </summary>
    public sealed class ConveyorSplitterNode : MonoBehaviour, IRaycastable, IStatefulMachine, IConveyorSegment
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

        // 当前在分拣室内流转的单件物料
        private int _carriedItemIndex;
        private float _carriedProgress; // 0.0 (后进料口) -> 0.5 (分拣中心) -> 1.0 (目标出口)
        private SplitterOutputChannel _activeChannel = SplitterOutputChannel.Straight;

        private float _currentGateAngle;
        private float _targetGateAngle;
        private float _pullCooldown;

        private IConveyorSegment _outStraight;
        private IConveyorSegment _outLeft;
        private IConveyorSegment _outRight;
        private ConveyorDockEndpoint _rearDock;
        private ConveyorDockEndpoint _straightDock;
        private ConveyorDockEndpoint _leftDock;
        private ConveyorDockEndpoint _rightDock;

        private AutomationPortNode _inputPort;
        private AutomationPortNode _straightOutPort;
        private AutomationPortNode _leftOutPort;
        private AutomationPortNode _rightOutPort;

        private Material _statusLedMat;
        private Material _leftLedMat;
        private Material _rightLedMat;
        private bool _isHovered;
        private string _feedbackMessage;
        private float _feedbackTimer;

        public string MachineTypeId { get { return TypeId; } }
        public Transform MachineTransform { get { return transform; } }
        public Transform SegmentTransform { get { return transform; } }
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

        public void OnBlockPlacedInterface()
        {
            ActivateSplitter();
        }

        public void OnBlockPlaced()
        {
            ActivateSplitter();
        }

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
                    AcceptIncomingItemHost(itemIdx);
                    return 1;
                });

            IItemPortHandler dummyOutHandler = new DelegateItemPortHandler();

            if (ports != null)
            {
                for (int i = 0; i < ports.Length; i++)
                {
                    AutomationPortNode p = ports[i];
                    if (p == null) continue;
                    if (p.portTag == "split_in")
                    {
                        _inputPort = p;
                        p.BindAndActivate(this, inHandler);
                    }
                    else if (p.portTag == "split_straight")
                    {
                        _straightOutPort = p;
                        p.BindAndActivate(this, dummyOutHandler);
                    }
                    else if (p.portTag == "split_left")
                    {
                        _leftOutPort = p;
                        p.BindAndActivate(this, dummyOutHandler);
                    }
                    else if (p.portTag == "split_right")
                    {
                        _rightOutPort = p;
                        p.BindAndActivate(this, dummyOutHandler);
                    }
                }
            }
        }

        internal void ClearDockedPortsInternal()
        {
            if (_inputPort != null) LogisticsManager.DisconnectPort(_inputPort);
            if (_straightOutPort != null) LogisticsManager.DisconnectPort(_straightOutPort);
            if (_leftOutPort != null) LogisticsManager.DisconnectPort(_leftOutPort);
            if (_rightOutPort != null) LogisticsManager.DisconnectPort(_rightOutPort);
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

            ClearDockedPortsInternal();
            if (_inputPort != null) _inputPort.Deactivate();
            if (_straightOutPort != null) _straightOutPort.Deactivate();
            if (_leftOutPort != null) _leftOutPort.Deactivate();
            if (_rightOutPort != null) _rightOutPort.Deactivate();
            MachineStateRegistry.Unregister(this);
            ConveyorNetworkManager.UnregisterSplitter(this);
        }

        public Vector3 GetRaftLocalPos()
        {
            return RaftGameFacade.WorldToRaftLocal(transform.position);
        }

        public Vector3 GetRaftLocalForward()
        {
            Transform pivot = RaftGameFacade.RaftLockedPivot;
            Vector3 f = pivot != null ? pivot.InverseTransformDirection(transform.forward) : transform.forward;
            f.y = 0f;
            if (f.sqrMagnitude < 0.0001f) return Vector3.forward;
            if (Mathf.Abs(f.x) >= Mathf.Abs(f.z)) return f.x >= 0f ? Vector3.right : Vector3.left;
            return f.z >= 0f ? Vector3.forward : Vector3.back;
        }

        public bool CanAcceptFromWorldDir(Vector3 incomingFlowWorldDir)
        {
            if (!_isPlaced) return false;
            Vector3 myFwd = transform.forward;
            myFwd.y = 0f;
            Vector3 inDir = incomingFlowWorldDir;
            inDir.y = 0f;
            if (myFwd.sqrMagnitude < 0.001f || inDir.sqrMagnitude < 0.001f) return false;
            // 分拣器仅从后方进料（来流方向与本机正前方同向）
            return Vector3.Dot(myFwd.normalized, inDir.normalized) > 0.65f;
        }

        public bool TryPushFromUpstream(int itemIndex, Vector3 incomingFlowWorldDir)
        {
            if (!_isPlaced || _isPaused || itemIndex == 0 || _carriedItemIndex != 0)
            {
                return false;
            }
            if (!CanAcceptFromWorldDir(incomingFlowWorldDir))
            {
                return false;
            }
            AcceptIncomingItemHost(itemIndex);
            return true;
        }

        private void AcceptIncomingItemHost(int itemIndex)
        {
            _carriedItemIndex = itemIndex;
            _carriedProgress = 0.02f;
            _activeChannel = SplitterOutputChannel.Straight;
            SyncCarriedItemVisual();
            if (RaftGameFacade.IsHost)
            {
                IndustrialNetworkSync.BroadcastMachineState(this);
            }
        }

        internal void ApplyTopology(
            IConveyorSegment outStraight,
            IConveyorSegment outLeft,
            IConveyorSegment outRight,
            ConveyorDockEndpoint rearDock,
            ConveyorDockEndpoint straightDock,
            ConveyorDockEndpoint leftDock,
            ConveyorDockEndpoint rightDock)
        {
            _outStraight = outStraight;
            _outLeft = outLeft;
            _outRight = outRight;
            _rearDock = rearDock;
            _straightDock = straightDock;
            _leftDock = leftDock;
            _rightDock = rightDock;
        }

        public void StepSimulation(float dt, bool isHostAuthority)
        {
            if (!_isPlaced) return;

            if (_feedbackTimer > 0f)
            {
                _feedbackTimer -= dt;
                if (_feedbackTimer <= 0f) _feedbackMessage = null;
            }

            // 缓慢旋转侧方悬浮 3D 过滤图标，提升工业可读性
            float spin = 42f * dt;
            if (leftFilterPreviewSlot != null && leftFilterPreviewSlot.gameObject.activeSelf)
            {
                leftFilterPreviewSlot.transform.Rotate(Vector3.up, spin, Space.Self);
            }
            if (rightFilterPreviewSlot != null && rightFilterPreviewSlot.gameObject.activeSelf)
            {
                rightFilterPreviewSlot.transform.Rotate(Vector3.up, -spin, Space.Self);
            }

            // 平滑驱动机械气动拨板偏转
            if (diverterPivot != null)
            {
                _currentGateAngle = Mathf.Lerp(_currentGateAngle, _targetGateAngle, Mathf.Clamp01(dt * 12f));
                diverterPivot.localRotation = Quaternion.Euler(0f, _currentGateAngle, 0f);
            }

            if (_isPaused) return;

            float speed = _speedTier >= 2 ? ConveyorBeltNode.Speed2xMetersPerSec : ConveyorBeltNode.Speed1xMetersPerSec;
            float dProg = (speed / 1.40f) * dt;

            if (_carriedItemIndex != 0)
            {
                // 前半程（0 -> 0.48）进到中心分拣工位
                if (_carriedProgress < 0.48f)
                {
                    _carriedProgress = Mathf.Min(0.48f, _carriedProgress + dProg);
                }

                // 到达分拣中心时由房主裁定出口通道并摆动气动拨板
                if (_carriedProgress >= 0.48f && _carriedProgress < 0.50f && isHostAuthority)
                {
                    bool sReady = IsChannelConnectedAndAccepting(_outStraight, _straightDock, transform.forward, _carriedItemIndex);
                    bool lReady = IsChannelConnectedAndAccepting(_outLeft, _leftDock, -transform.right, _carriedItemIndex);
                    bool rReady = IsChannelConnectedAndAccepting(_outRight, _rightDock, transform.right, _carriedItemIndex);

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
                        if (TryDeliverToChannel(_activeChannel, _carriedItemIndex))
                        {
                            _carriedItemIndex = 0;
                            _carriedProgress = 0f;
                            _targetGateAngle = 0f;
                            IndustrialNetworkSync.BroadcastMachineState(this);
                        }
                    }
                }
            }
            else if (isHostAuthority)
            {
                _targetGateAngle = 0f;
                if (_pullCooldown > 0f) _pullCooldown -= dt;
                if (_rearDock.IsValid && _pullCooldown <= 0f)
                {
                    int pulledItem;
                    int pulledCount;
                    if (_rearDock.TryPull(0, out pulledItem, out pulledCount) && pulledItem != 0)
                    {
                        AcceptIncomingItemHost(pulledItem);
                        _pullCooldown = _speedTier >= 2 ? 0.28f : 0.55f;
                    }
                    else
                    {
                        _pullCooldown = 0.22f;
                    }
                }
            }

            SyncCarriedItemVisual();
        }

        private void UpdateGateTargetAngle(SplitterOutputChannel ch)
        {
            if (ch == SplitterOutputChannel.Left) _targetGateAngle = 42f;
            else if (ch == SplitterOutputChannel.Right) _targetGateAngle = -42f;
            else _targetGateAngle = 0f;
        }

        private bool IsChannelConnectedAndAccepting(
            IConveyorSegment seg,
            ConveyorDockEndpoint dock,
            Vector3 flowWorldDir,
            int itemIndex)
        {
            if (seg != null && seg.IsPlaced && !seg.IsPaused)
            {
                ConveyorBeltNode b = seg as ConveyorBeltNode;
                if (b != null)
                {
                    return b.CanAcceptFromWorldDir(flowWorldDir) && b.HasRearInputSpace;
                }
                ConveyorSplitterNode sp = seg as ConveyorSplitterNode;
                if (sp != null)
                {
                    return sp.CanAcceptFromWorldDir(flowWorldDir) && sp._carriedItemIndex == 0;
                }
            }
            if (dock.IsValid)
            {
                return dock.CanAccept(itemIndex);
            }
            return false;
        }

        private bool TryDeliverToChannel(SplitterOutputChannel ch, int itemIndex)
        {
            IConveyorSegment seg = null;
            ConveyorDockEndpoint dock = default(ConveyorDockEndpoint);
            Vector3 flowDir = transform.forward;

            if (ch == SplitterOutputChannel.Straight)
            {
                seg = _outStraight;
                dock = _straightDock;
                flowDir = transform.forward;
            }
            else if (ch == SplitterOutputChannel.Left)
            {
                seg = _outLeft;
                dock = _leftDock;
                flowDir = -transform.right;
            }
            else if (ch == SplitterOutputChannel.Right)
            {
                seg = _outRight;
                dock = _rightDock;
                flowDir = transform.right;
            }

            if (seg != null && seg.IsPlaced && !seg.IsPaused)
            {
                return seg.TryPushFromUpstream(itemIndex, flowDir);
            }
            if (dock.IsValid && dock.CanAccept(itemIndex))
            {
                return dock.TryPush(itemIndex, 1) > 0;
            }
            return false;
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
                pos = new Vector3(0f, y, Mathf.Lerp(-0.70f, 0f, k));
            }
            else
            {
                float k = (_carriedProgress - 0.50f) / 0.50f;
                if (_activeChannel == SplitterOutputChannel.Left)
                {
                    pos = new Vector3(Mathf.Lerp(0f, -0.70f, k), y, 0f);
                }
                else if (_activeChannel == SplitterOutputChannel.Right)
                {
                    pos = new Vector3(Mathf.Lerp(0f, 0.70f, k), y, 0f);
                }
                else
                {
                    pos = new Vector3(0f, y, Mathf.Lerp(0f, 0.70f, k));
                }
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
            {
                IndustrialItemVisuals.ApplyItemToSlot(leftFilterPreviewSlot, _router.LeftFilterItemIndex, 0f);
            }
            if (rightFilterPreviewSlot != null)
            {
                IndustrialItemVisuals.ApplyItemToSlot(rightFilterPreviewSlot, _router.RightFilterItemIndex, 0f);
            }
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

        // =========================================================================
        // IStatefulMachine
        // =========================================================================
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
                feedback = _isPaused ? "分拣分流器：已暂停" : string.Format("分拣分流器：已启动 ({0}x)", _speedTier);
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
                _router.LeftFilterItemIndex = idx;
                RefreshLedVisuals();
                RefreshFilterPreviewSlots();
                feedback = idx != 0 ? ("左出口过滤已设为：" + GetItemDisplayName(idx)) : "已清除左出口过滤（恢复均衡分流）";
                return true;
            }
            if (command == "set_right_filter")
            {
                int idx = StateCodec.GetInt(args, "item", 0);
                _router.RightFilterItemIndex = idx;
                RefreshLedVisuals();
                RefreshFilterPreviewSlots();
                feedback = idx != 0 ? ("右出口过滤已设为：" + GetItemDisplayName(idx)) : "已清除右出口过滤（恢复均衡分流）";
                return true;
            }
            if (command == "take_carried")
            {
                if (_carriedItemIndex != 0)
                {
                    _carriedItemIndex = 0;
                    _carriedProgress = 0f;
                    SyncCarriedItemVisual();
                    feedback = "已取回分拣室内物料";
                    return true;
                }
                return false;
            }
            return false;
        }

        public string GetStatusLabel()
        {
            string mode = _isPaused ? "已暂停" : (_speedTier >= 2 ? "2x 高速" : "1x 标准");
            string lf = _router.LeftFilterItemIndex != 0 ? GetItemDisplayName(_router.LeftFilterItemIndex) : "均衡";
            string rf = _router.RightFilterItemIndex != 0 ? GetItemDisplayName(_router.RightFilterItemIndex) : "均衡";
            return string.Format("智能分拣分流器 [{0} | 左:{1} / 右:{2}]", mode, lf, rf);
        }

        private static string GetItemDisplayName(int itemIndex)
        {
            if (itemIndex == 0) return "无";
            Item_Base item = ItemManager.GetItemByIndex(itemIndex);
            if (item == null) return "#" + itemIndex;
            if (item.settings_Inventory != null && !string.IsNullOrEmpty(item.settings_Inventory.DisplayName))
            {
                return item.settings_Inventory.DisplayName;
            }
            return item.UniqueName;
        }

        // =========================================================================
        // IRaycastable & Zone Handlers
        // =========================================================================
        public void OnRayEnter() { HandleZoneRayEnter(SplitterZoneMode.Main); }
        public void OnIsRayed() { HandleZoneIsRayed(SplitterZoneMode.Main); }
        public void OnRayExit() { HandleZoneRayExit(SplitterZoneMode.Main); }

        public void HandleZoneRayEnter(SplitterZoneMode mode)
        {
            _isHovered = true;
        }

        public void HandleZoneIsRayed(SplitterZoneMode mode)
        {
            if (!_isPlaced || CanvasHelper.ActiveMenu != MenuType.None) return;
            Network_Player localPlayer = RaftGameFacade.LocalPlayer;
            if (localPlayer == null) return;

            Item_Base inHand = (localPlayer.PlayerItemManager != null && localPlayer.PlayerItemManager.useItemController != null)
                ? localPlayer.PlayerItemManager.useItemController.GetCurrentItemInHand()
                : null;
            if (inHand != null && inHand.UniqueName == PluginInfo.ItemNameCableConnector) return;

            string prompt;
            if (!string.IsNullOrEmpty(_feedbackMessage))
            {
                prompt = _feedbackMessage;
            }
            else if (mode == SplitterZoneMode.LeftFilter)
            {
                string cur = _router.LeftFilterItemIndex != 0 ? GetItemDisplayName(_router.LeftFilterItemIndex) : "未设定(均衡)";
                prompt = inHand != null
                    ? string.Format("[左出口过滤：{0}] 按 E 设为手中物品 ({1}) / 按 R 启停", cur, GetItemDisplayName(inHand.UniqueIndex))
                    : string.Format("[左出口过滤：{0}] 空手按 E 清除过滤 / 手持物品按 E 设定", cur);
            }
            else if (mode == SplitterZoneMode.RightFilter)
            {
                string cur = _router.RightFilterItemIndex != 0 ? GetItemDisplayName(_router.RightFilterItemIndex) : "未设定(均衡)";
                prompt = inHand != null
                    ? string.Format("[右出口过滤：{0}] 按 E 设为手中物品 ({1}) / 按 R 启停", cur, GetItemDisplayName(inHand.UniqueIndex))
                    : string.Format("[右出口过滤：{0}] 空手按 E 清除过滤 / 手持物品按 E 设定", cur);
            }
            else
            {
                prompt = GetStatusLabel() + (_carriedItemIndex != 0
                    ? " - 按 E 取回物料 / 瞄准两侧青箱设过滤 / 按 R 启停"
                    : " - 瞄准两侧青箱按 E 设过滤 / 按 R 启停 / 扳手切速");
            }

            RaftGameFacade.ShowInteractPrompt(prompt, localPlayer);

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
                    int targetItem = inHand != null ? inHand.UniqueIndex : 0;
                    Dictionary<string, string> args = new Dictionary<string, string>();
                    args["item"] = StateCodec.FormatInt(targetItem);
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
                        _feedbackMessage = "已取回物料";
                        _feedbackTimer = 1.5f;
                    }
                }
            }
        }

        public void HandleZoneRayExit(SplitterZoneMode mode)
        {
            if (!_isHovered) return;
            _isHovered = false;
            RaftGameFacade.HideHud();
        }
    }
}
