using System.Collections.Generic;
using IndustrialRaft.Compat;
using IndustrialRaft.Core;
using IndustrialRaft.Systems;
using IndustrialRaft.Systems.Logistics;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Machines
{
    /// <summary>
    /// 自动化工业传送带单节建筑（1×1 甲板 1.50m 网格，承载面高 0.65m）：
    /// 1. 自动识别木筏网格邻接关系并在直线 / 90° 左转 / 90° 右转 3 套烘焙模型间无缝变形；
    /// 2. 自动对接全部工业加工机、原型电机燃料口与原版储物箱，并动态生成金属对接滑槽/爬坡桥（自动匹配电弧炉 1.78m 高位进料口）；
    /// 3. 支持 3 槽位连续平滑 3D 物料传输、自然背压排队、人字纹皮带 UV 滚动与端辊旋转；
    /// 4. 交互：按 E 放上/取回物料（Shift+E 批量），按 R 暂停/启动，工业扳手左键切换 1x / 2x 速率档位；拆除自动返还带上物料。
    /// </summary>
    public sealed class ConveyorBeltNode : MonoBehaviour, IRaycastable, IStatefulMachine, IConveyorSegment
    {
        public const string TypeId = "BELT";
        public const float SegmentLengthMeters = 1.50f;
        public const float Speed1xMetersPerSec = 0.60f;
        public const float Speed2xMetersPerSec = 1.20f;

        public GameObject straightVariantRoot;
        public GameObject turnLeftVariantRoot;
        public GameObject turnRightVariantRoot;

        public Transform frontRollerPivot;
        public Transform rearRollerPivot;

        public Renderer straightTrackRenderer;
        public Renderer turnLeftTrackRenderer;
        public Renderer turnRightTrackRenderer;

        public Renderer straightLedRenderer;
        public Renderer turnLeftLedRenderer;
        public Renderer turnRightLedRenderer;

        public Transform rearDockMount;
        public Transform frontDockMount;
        public GameObject dockHoodTemplate;
        public GameObject interactTriggerObject;

        public MeshRenderer[] itemSlotRenderers;

        private readonly ConveyorLane _lane = new ConveyorLane();
        private bool _isPlaced;
        private bool _isPaused;
        private int _speedTier = 1; // 1 = 1x (0.60m/s), 2 = 2x (1.20m/s)
        private ConveyorBeltShape _shape = ConveyorBeltShape.Straight;

        private IConveyorSegment _downstreamSegment;
        private ConveyorDockEndpoint _rearDock;
        private ConveyorDockEndpoint _frontDock;
        private AutomationPortNode _inputPort;
        private AutomationPortNode _outputPort;

        private GameObject _rearDockVisual;
        private GameObject _frontDockVisual;
        private Transform _rearBridgeSpan;
        private Transform _frontBridgeSpan;
        private Vector3 _lastRearTargetLocal;
        private Vector3 _lastFrontTargetLocal;
        private bool _rearDockVisualActive;
        private bool _frontDockVisualActive;

        private Material _straightLedMat;
        private Material _turnLeftLedMat;
        private Material _turnRightLedMat;
        private float _pullCooldown;
        private bool _isHovered;
        private string _feedbackMessage;
        private float _feedbackTimer;

        private static Material _sharedBridgeSteelMat;
        private static Material _sharedBridgeRailMat;

        public string MachineTypeId { get { return TypeId; } }
        public Transform MachineTransform { get { return transform; } }
        public Transform SegmentTransform { get { return transform; } }
        public bool IsPlaced { get { return _isPlaced; } }
        public bool IsPaused { get { return _isPaused; } }
        public int SpeedTier { get { return _speedTier; } }
        public ConveyorBeltShape Shape { get { return _shape; } }
        public AutomationPortNode InputPort { get { return _inputPort; } }
        public AutomationPortNode OutputPort { get { return _outputPort; } }
        public bool HasRearInputSpace { get { return _isPlaced && !_isPaused && _lane.CanAcceptAtRear(); } }

        public float LinearSpeedMetersPerSec
        {
            get
            {
                if (_isPaused) return 0f;
                return _speedTier >= 2 ? Speed2xMetersPerSec : Speed1xMetersPerSec;
            }
        }

        private void Awake()
        {
            ResolveSlotRenderersIfNeeded();
            CacheLedMaterials();
            ApplyShapeVisual();
            RefreshTrackMaterials();
            RefreshLedVisual();
            SyncItemSlotVisuals();
        }

        private void ResolveSlotRenderersIfNeeded()
        {
            if (itemSlotRenderers != null && itemSlotRenderers.Length == ConveyorLane.MaxSlots && itemSlotRenderers[0] != null)
            {
                return;
            }
            itemSlotRenderers = new MeshRenderer[ConveyorLane.MaxSlots];
            for (int i = 0; i < ConveyorLane.MaxSlots; i++)
            {
                Transform existing = transform.Find("BeltItemSlot_" + i);
                if (existing != null)
                {
                    itemSlotRenderers[i] = existing.GetComponent<MeshRenderer>();
                }
                if (itemSlotRenderers[i] == null)
                {
                    itemSlotRenderers[i] = IndustrialItemVisuals.CreateSlotVisual(
                        "BeltItemSlot_" + i,
                        transform,
                        new Vector3(0f, IndustrialItemVisuals.StandardConveyorSurfaceY, 0f),
                        Quaternion.identity,
                        1.0f);
                }
            }
        }

        private void CacheLedMaterials()
        {
            if (straightLedRenderer != null && _straightLedMat == null) _straightLedMat = straightLedRenderer.material;
            if (turnLeftLedRenderer != null && _turnLeftLedMat == null) _turnLeftLedMat = turnLeftLedRenderer.material;
            if (turnRightLedRenderer != null && _turnRightLedMat == null) _turnRightLedMat = turnRightLedRenderer.material;
        }

        public void OnBlockPlacedInterface()
        {
            ActivateBelt();
        }

        public void OnBlockPlaced()
        {
            ActivateBelt();
        }

        private void ActivateBelt()
        {
            if (_isPlaced)
            {
                return;
            }
            _isPlaced = true;
            ResolveSlotRenderersIfNeeded();
            CacheLedMaterials();
            EnsureInteractTriggerLayer();
            BindPorts();
            MachineStateRegistry.Register(this);
            ConveyorNetworkManager.RegisterBelt(this);
            ApplyShapeVisual();
            RefreshTrackMaterials();
            RefreshLedVisual();
            SyncItemSlotVisuals();
        }

        private void BindPorts()
        {
            AutomationPortNode[] ports = GetComponentsInChildren<AutomationPortNode>(true);
            IItemPortHandler beltInHandler = new DelegateItemPortHandler(
                canAccept: delegate(int itemIdx) { return _isPlaced && !_isPaused && itemIdx != 0 && _lane.CanAcceptAtRear(); },
                tryPush: delegate(int itemIdx, int maxCount)
                {
                    if (!RaftGameFacade.IsHost || !_isPlaced || _isPaused || maxCount <= 0) return 0;
                    if (_lane.TryInsertAtRear(itemIdx, 0f))
                    {
                        IndustrialNetworkSync.BroadcastMachineState(this);
                        return 1;
                    }
                    return 0;
                });

            IItemPortHandler beltOutHandler = new DelegateItemPortHandler(
                peekAvailable: delegate(int filter)
                {
                    int ready = _lane.PeekReadyAtOutlet();
                    if (ready == 0) return 0;
                    return (filter == 0 || filter == ready) ? ready : 0;
                },
                tryPull: delegate(int filter, out int outItem, out int outCount)
                {
                    outItem = 0;
                    outCount = 0;
                    if (!RaftGameFacade.IsHost || !_isPlaced) return false;
                    int ready = _lane.PeekReadyAtOutlet();
                    if (ready == 0 || (filter != 0 && filter != ready)) return false;
                    if (_lane.TryConsumeAtOutlet(out outItem))
                    {
                        outCount = 1;
                        IndustrialNetworkSync.BroadcastMachineState(this);
                        return true;
                    }
                    return false;
                });

            if (ports != null)
            {
                for (int i = 0; i < ports.Length; i++)
                {
                    AutomationPortNode p = ports[i];
                    if (p == null) continue;
                    if (p.AcceptsInput && _inputPort == null)
                    {
                        _inputPort = p;
                        p.BindAndActivate(this, beltInHandler);
                    }
                    else if (p.ProvidesOutput && _outputPort == null)
                    {
                        _outputPort = p;
                        p.BindAndActivate(this, beltOutHandler);
                    }
                }
            }
        }

        internal void ClearDockedPortsInternal()
        {
            if (_inputPort != null) LogisticsManager.DisconnectPort(_inputPort);
            if (_outputPort != null) LogisticsManager.DisconnectPort(_outputPort);
        }

        private void OnDestroy()
        {
            // 拆除传送带时（非退回主菜单/读档），自动把带上所有物料返还到玩家背包，绝不吞物品
            if (_isPlaced && !_lane.IsEmpty && !RaftGameFacade.IsGameLoading && !RaftGameFacade.InMenuScene)
            {
                Network_Player localPlayer = RaftGameFacade.LocalPlayer;
                if (localPlayer != null && localPlayer.Inventory != null)
                {
                    List<int> refunded = new List<int>();
                    _lane.TakeAll(refunded);
                    for (int i = 0; i < refunded.Count; i++)
                    {
                        Item_Base it = ItemManager.GetItemByIndex(refunded[i]);
                        if (it != null)
                        {
                            localPlayer.Inventory.AddItem(it.UniqueName, 1);
                        }
                    }
                }
            }

            ClearDockedPortsInternal();
            if (_inputPort != null) _inputPort.Deactivate();
            if (_outputPort != null) _outputPort.Deactivate();
            MachineStateRegistry.Unregister(this);
            ConveyorNetworkManager.UnregisterBelt(this);
        }

        public Vector3 GetRaftLocalPos()
        {
            return RaftGameFacade.WorldToRaftLocal(transform.position);
        }

        public Vector3 GetRaftLocalForward()
        {
            Transform pivot = RaftGameFacade.RaftLockedPivot;
            Vector3 f = pivot != null
                ? pivot.InverseTransformDirection(transform.forward)
                : transform.forward;
            f.y = 0f;
            if (f.sqrMagnitude < 0.0001f) return Vector3.forward;
            // 对齐至最近水平基轴，消除木筏晃动误差
            if (Mathf.Abs(f.x) >= Mathf.Abs(f.z))
            {
                return f.x >= 0f ? Vector3.right : Vector3.left;
            }
            return f.z >= 0f ? Vector3.forward : Vector3.back;
        }

        public bool CanAcceptFromWorldDir(Vector3 incomingFlowWorldDir)
        {
            if (!_isPlaced) return false;
            Vector3 myFwd = transform.forward;
            myFwd.y = 0f;
            if (myFwd.sqrMagnitude < 0.001f) return false;
            myFwd.Normalize();

            Vector3 inDir = incomingFlowWorldDir;
            inDir.y = 0f;
            if (inDir.sqrMagnitude < 0.001f) return false;
            inDir.Normalize();

            // 禁止头对头相撞（dot < -0.5），允许顺向（后方进料）与 90° 侧向合流/转弯
            return Vector3.Dot(myFwd, inDir) > -0.5f;
        }

        public bool TryPushFromUpstream(int itemIndex, Vector3 incomingFlowWorldDir)
        {
            if (!_isPlaced || _isPaused || itemIndex == 0)
            {
                return false;
            }
            if (!CanAcceptFromWorldDir(incomingFlowWorldDir))
            {
                return false;
            }
            if (!_lane.TryInsertAtRear(itemIndex, 0f))
            {
                return false;
            }
            SyncItemSlotVisuals();
            if (RaftGameFacade.IsHost)
            {
                IndustrialNetworkSync.BroadcastMachineState(this);
            }
            return true;
        }

        internal void ApplyTopology(
            ConveyorBeltShape newShape,
            IConveyorSegment downstream,
            ConveyorDockEndpoint rearDock,
            ConveyorDockEndpoint frontDock)
        {
            bool shapeChanged = _shape != newShape;
            _shape = newShape;
            _downstreamSegment = downstream;
            _rearDock = rearDock;
            _frontDock = frontDock;

            if (shapeChanged)
            {
                ApplyShapeVisual();
                RefreshTrackMaterials();
                RefreshLedVisual();
            }

            UpdateDockBridgeVisual(true, _rearDock);
            UpdateDockBridgeVisual(false, _frontDock);
        }

        private void ApplyShapeVisual()
        {
            if (straightVariantRoot != null) straightVariantRoot.SetActive(_shape == ConveyorBeltShape.Straight);
            if (turnLeftVariantRoot != null) turnLeftVariantRoot.SetActive(_shape == ConveyorBeltShape.TurnLeft);
            if (turnRightVariantRoot != null) turnRightVariantRoot.SetActive(_shape == ConveyorBeltShape.TurnRight);
        }

        private void RefreshTrackMaterials()
        {
            int activeTier = _isPaused ? 0 : (_speedTier >= 2 ? 2 : 1);
            Material mat = ConveyorNetworkManager.GetSharedTrackMaterial(activeTier);
            if (mat == null) return;
            if (straightTrackRenderer != null) straightTrackRenderer.sharedMaterial = mat;
            if (turnLeftTrackRenderer != null) turnLeftTrackRenderer.sharedMaterial = mat;
            if (turnRightTrackRenderer != null) turnRightTrackRenderer.sharedMaterial = mat;
        }

        private void RefreshLedVisual()
        {
            Color c;
            float em;
            if (_isPaused)
            {
                c = new Color(0.95f, 0.56f, 0.10f, 1f);
                em = 1.0f;
            }
            else if (_speedTier >= 2)
            {
                c = new Color(0.16f, 0.88f, 1.00f, 1f);
                em = 1.8f;
            }
            else
            {
                c = new Color(0.16f, 0.96f, 0.58f, 1f);
                em = 1.5f;
            }

            ApplyLedColor(_straightLedMat, c, em);
            ApplyLedColor(_turnLeftLedMat, c, em);
            ApplyLedColor(_turnRightLedMat, c, em);
        }

        private static void ApplyLedColor(Material mat, Color c, float em)
        {
            if (mat == null) return;
            mat.color = c;
            if (mat.HasProperty("_EmissionColor"))
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", c * em);
            }
        }

        private void UpdateDockBridgeVisual(bool isRear, ConveyorDockEndpoint dock)
        {
            bool active = dock.IsValid;
            if (isRear)
            {
                if (!active)
                {
                    if (_rearDockVisual != null && _rearDockVisual.activeSelf) _rearDockVisual.SetActive(false);
                    _rearDockVisualActive = false;
                    return;
                }
            }
            else
            {
                if (!active)
                {
                    if (_frontDockVisual != null && _frontDockVisual.activeSelf) _frontDockVisual.SetActive(false);
                    _frontDockVisualActive = false;
                    return;
                }
            }

            Vector3 targetLocal = transform.InverseTransformPoint(dock.TargetWorldPos);
            if (isRear)
            {
                if (_rearDockVisualActive && (targetLocal - _lastRearTargetLocal).sqrMagnitude < 0.0004f)
                {
                    return;
                }
                _lastRearTargetLocal = targetLocal;
                _rearDockVisualActive = true;
                EnsureDockVisualCreated(true);
                PositionDockBridge(_rearDockVisual, _rearBridgeSpan, new Vector3(0f, IndustrialItemVisuals.StandardConveyorSurfaceY, -0.75f), targetLocal);
            }
            else
            {
                if (_frontDockVisualActive && (targetLocal - _lastFrontTargetLocal).sqrMagnitude < 0.0004f)
                {
                    return;
                }
                _lastFrontTargetLocal = targetLocal;
                _frontDockVisualActive = true;
                EnsureDockVisualCreated(false);
                PositionDockBridge(_frontDockVisual, _frontBridgeSpan, new Vector3(0f, IndustrialItemVisuals.StandardConveyorSurfaceY, 0.75f), targetLocal);
            }
        }

        private void EnsureDockVisualCreated(bool isRear)
        {
            if (_sharedBridgeSteelMat == null)
            {
                _sharedBridgeSteelMat = ProceduralAssetFactory.CreateSolidMaterial("IR_BeltBridge_Steel", new Color(0.32f, 0.35f, 0.38f, 1f), 0.58f, 0.44f, Color.black);
            }
            if (_sharedBridgeRailMat == null)
            {
                _sharedBridgeRailMat = ProceduralAssetFactory.CreateSolidMaterial("IR_BeltBridge_Rail", new Color(0.22f, 0.36f, 0.40f, 1f), 0.40f, 0.48f, Color.black);
            }

            GameObject existing = isRear ? _rearDockVisual : _frontDockVisual;
            if (existing != null)
            {
                existing.SetActive(true);
                return;
            }

            Transform mount = isRear ? rearDockMount : frontDockMount;
            if (mount == null) mount = transform;

            GameObject root = new GameObject(isRear ? "RearDockVisual" : "FrontDockVisual");
            root.transform.SetParent(mount, false);
            root.transform.localPosition = Vector3.zero;
            root.transform.localRotation = Quaternion.identity;

            // 1. 克隆标准化烘焙防尘帘对接罩（面向外部）
            if (dockHoodTemplate != null)
            {
                GameObject hood = Instantiate(dockHoodTemplate, root.transform, false);
                hood.name = "DockHood";
                hood.SetActive(true);
                hood.transform.localPosition = new Vector3(0f, 0f, isRear ? -0.75f : 0.75f);
                hood.transform.localRotation = isRear ? Quaternion.Euler(0f, 180f, 0f) : Quaternion.identity;
            }

            // 2. 动态拉伸桥板与双侧护栏（自动平接或斜坡升接至电弧炉 1.78m 高位进料口）
            GameObject bridge = new GameObject("DockBridgeSpan");
            bridge.transform.SetParent(root.transform, false);

            BuildBridgeCube("BridgeFloor", bridge.transform, new Vector3(0f, -0.025f, 0.5f), new Vector3(0.66f, 0.05f, 1.0f), _sharedBridgeSteelMat);
            BuildBridgeCube("BridgeRailL", bridge.transform, new Vector3(-0.345f, 0.055f, 0.5f), new Vector3(0.045f, 0.14f, 1.0f), _sharedBridgeRailMat);
            BuildBridgeCube("BridgeRailR", bridge.transform, new Vector3(0.345f, 0.055f, 0.5f), new Vector3(0.045f, 0.14f, 1.0f), _sharedBridgeRailMat);

            if (isRear)
            {
                _rearDockVisual = root;
                _rearBridgeSpan = bridge.transform;
            }
            else
            {
                _frontDockVisual = root;
                _frontBridgeSpan = bridge.transform;
            }
        }

        private static void BuildBridgeCube(string name, Transform parent, Vector3 pos, Vector3 scale, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            Collider col = go.GetComponent<Collider>();
            if (col != null) DestroyImmediate(col);
            Renderer r = go.GetComponent<Renderer>();
            if (r != null) r.sharedMaterial = mat;
        }

        private static void PositionDockBridge(GameObject dockRoot, Transform bridgeSpan, Vector3 mouthLocal, Vector3 targetLocal)
        {
            if (dockRoot == null || bridgeSpan == null) return;
            dockRoot.SetActive(true);

            Vector3 delta = targetLocal - mouthLocal;
            float dist = delta.magnitude;
            if (dist < 0.08f)
            {
                bridgeSpan.gameObject.SetActive(false);
                return;
            }

            bridgeSpan.gameObject.SetActive(true);
            bridgeSpan.localPosition = mouthLocal;
            bridgeSpan.localRotation = Quaternion.LookRotation(delta.normalized, Vector3.up);
            bridgeSpan.localScale = new Vector3(1f, 1f, dist);
        }

        public void StepSimulation(float dt, bool isHostAuthority)
        {
            if (!_isPlaced) return;

            if (_feedbackTimer > 0f)
            {
                _feedbackTimer -= dt;
                if (_feedbackTimer <= 0f) _feedbackMessage = null;
            }

            if (_isPaused)
            {
                return;
            }

            float speed = LinearSpeedMetersPerSec;
            float pathLength = (_shape == ConveyorBeltShape.Straight) ? SegmentLengthMeters : (Mathf.PI * 0.5f * 0.75f);
            float deltaProgress = (speed / pathLength) * dt;

            // 1. 旋转端辊（仅直线形态可见）
            if (_shape == ConveyorBeltShape.Straight)
            {
                float degPerSec = (speed / 0.044f) * Mathf.Rad2Deg;
                float dAngle = degPerSec * dt;
                if (frontRollerPivot != null) frontRollerPivot.Rotate(Vector3.right, dAngle, Space.Self);
                if (rearRollerPivot != null) rearRollerPivot.Rotate(Vector3.right, dAngle, Space.Self);
            }

            // 2. 推进带上所有物料（含自然背压排队）
            _lane.Advance(deltaProgress);

            // 3. 房主权威执行：出口交接 + 入口自动拉取
            if (isHostAuthority)
            {
                bool changed = false;

                // 3A. 尝试将最前端到达出口的物料推给下游传送带、机器端口或原版储物箱
                int readyItem = _lane.PeekReadyAtOutlet();
                if (readyItem != 0)
                {
                    bool handedOff = false;
                    if (_downstreamSegment != null && _downstreamSegment.IsPlaced && !_downstreamSegment.IsPaused)
                    {
                        if (_downstreamSegment.TryPushFromUpstream(readyItem, transform.forward))
                        {
                            int consumed;
                            _lane.TryConsumeAtOutlet(out consumed);
                            handedOff = true;
                            changed = true;
                        }
                    }
                    else if (_frontDock.IsValid && _frontDock.CanAccept(readyItem))
                    {
                        if (_frontDock.TryPush(readyItem, 1) > 0)
                        {
                            int consumed;
                            _lane.TryConsumeAtOutlet(out consumed);
                            handedOff = true;
                            changed = true;
                        }
                    }

                    if (handedOff)
                    {
                        // 给后方物料留出立即前推的空间
                        _lane.Advance(deltaProgress * 0.25f);
                    }
                }

                // 3B. 若后方对接了机器输出口或原版储物箱，且带尾有空档，则自动提取 1 件上带
                if (_pullCooldown > 0f)
                {
                    _pullCooldown -= dt;
                }
                if (_rearDock.IsValid && _pullCooldown <= 0f && _lane.CanAcceptAtRear())
                {
                    int pulledItem;
                    int pulledCount;
                    if (_rearDock.TryPull(0, out pulledItem, out pulledCount) && pulledItem != 0)
                    {
                        _lane.TryInsertAtRear(pulledItem, 0.02f);
                        _pullCooldown = _speedTier >= 2 ? 0.28f : 0.55f;
                        changed = true;
                    }
                    else
                    {
                        _pullCooldown = 0.22f;
                    }
                }

                if (changed)
                {
                    IndustrialNetworkSync.BroadcastMachineState(this);
                }
            }

            SyncItemSlotVisuals();
        }

        private void SyncItemSlotVisuals()
        {
            ResolveSlotRenderersIfNeeded();
            if (itemSlotRenderers == null) return;

            int count = _lane.Count;
            for (int i = 0; i < itemSlotRenderers.Length; i++)
            {
                MeshRenderer slot = itemSlotRenderers[i];
                if (slot == null) continue;

                if (i < count)
                {
                    ConveyorBeltItem entry = _lane.GetItem(i);
                    Vector3 pos;
                    Quaternion rot;
                    EvaluateLocalPath(entry.Progress, out pos, out rot);
                    slot.transform.localPosition = pos;
                    slot.transform.localRotation = rot;
                    IndustrialItemVisuals.ApplyItemToSlot(slot, entry.ItemIndex, 0f);
                }
                else
                {
                    IndustrialItemVisuals.ApplyItemToSlot(slot, 0, 0f);
                }
            }
        }

        private void EvaluateLocalPath(float t, out Vector3 localPos, out Quaternion localRot)
        {
            float u = Mathf.Clamp01(t);
            float y = IndustrialItemVisuals.StandardConveyorSurfaceY;

            if (_shape == ConveyorBeltShape.TurnLeft)
            {
                // 入口 (-0.75, y, 0) -> 出口 (0, y, +0.75)，圆心 (-0.75, y, +0.75)，半径 0.75
                float ang = Mathf.Lerp(-Mathf.PI * 0.5f, 0f, u);
                float x = -0.75f + 0.75f * Mathf.Cos(ang);
                float z = 0.75f + 0.75f * Mathf.Sin(ang);
                localPos = new Vector3(x, y, z);
                localRot = Quaternion.Euler(0f, Mathf.Lerp(90f, 0f, u), 0f);
                return;
            }

            if (_shape == ConveyorBeltShape.TurnRight)
            {
                // 入口 (+0.75, y, 0) -> 出口 (0, y, +0.75)，圆心 (+0.75, y, +0.75)，半径 0.75
                float ang = Mathf.Lerp(-Mathf.PI * 0.5f, -Mathf.PI, u);
                float x = 0.75f + 0.75f * Mathf.Cos(ang);
                float z = 0.75f + 0.75f * Mathf.Sin(ang);
                localPos = new Vector3(x, y, z);
                localRot = Quaternion.Euler(0f, Mathf.Lerp(-90f, 0f, u), 0f);
                return;
            }

            // 直线路径：-0.75 -> +0.75；若前方斜坡对接高位进料口（如电弧炉 1.78m），在最后 18% 顺滑抬头过渡
            float zPos = Mathf.Lerp(-0.72f, 0.72f, u);
            float xPos = 0f;
            float pitch = 0f;
            if (_frontDockVisualActive && u > 0.80f && _lastFrontTargetLocal.y > y + 0.25f)
            {
                float k = (u - 0.80f) / 0.20f;
                y = Mathf.Lerp(y, Mathf.Min(_lastFrontTargetLocal.y, y + 0.45f), k);
                pitch = -22f * k;
            }
            localPos = new Vector3(xPos, y, zPos);
            localRot = Quaternion.Euler(pitch, 0f, 0f);
        }

        // =========================================================================
        // IStatefulMachine：本地持久化 + 房主权威联机同步
        // =========================================================================
        public void WriteState(Dictionary<string, string> data)
        {
            data["p"] = StateCodec.FormatBool(_isPaused);
            data["spd"] = StateCodec.FormatInt(_speedTier);
            data["it"] = _lane.SerializeCompact();
        }

        public void ApplyState(Dictionary<string, string> data)
        {
            _isPaused = StateCodec.GetBool(data, "p", _isPaused);
            _speedTier = Mathf.Clamp(StateCodec.GetInt(data, "spd", _speedTier), 1, 2);
            string raw;
            if (data != null && data.TryGetValue("it", out raw))
            {
                _lane.DeserializeCompact(raw);
            }
            RefreshTrackMaterials();
            RefreshLedVisual();
            SyncItemSlotVisuals();
        }

        public bool ExecuteHostCommand(string command, Dictionary<string, string> args, out string feedback)
        {
            feedback = string.Empty;
            if (command == "toggle_pause")
            {
                _isPaused = !_isPaused;
                RefreshTrackMaterials();
                RefreshLedVisual();
                feedback = _isPaused ? "自动化传送带：已暂停" : string.Format("自动化传送带：已启动 ({0}x)", _speedTier);
                return true;
            }
            if (command == "cycle_speed")
            {
                if (_isPaused)
                {
                    _isPaused = false;
                    _speedTier = 1;
                }
                else if (_speedTier == 1)
                {
                    _speedTier = 2;
                }
                else
                {
                    _isPaused = true;
                }
                RefreshTrackMaterials();
                RefreshLedVisual();
                feedback = GetStatusLabel();
                return true;
            }
            if (command == "put_item")
            {
                int itemIdx = StateCodec.GetInt(args, "item", 0);
                int count = Mathf.Clamp(StateCodec.GetInt(args, "cnt", 1), 1, ConveyorLane.MaxSlots);
                int inserted = 0;
                for (int i = 0; i < count; i++)
                {
                    if (_lane.TryInsertManual(itemIdx)) inserted++;
                    else break;
                }
                SyncItemSlotVisuals();
                feedback = inserted > 0 ? string.Format("已放上传送带 x{0}", inserted) : "传送带当前已满";
                return inserted > 0;
            }
            if (command == "take_one")
            {
                int taken;
                if (_lane.TryTakeFrontmost(out taken))
                {
                    SyncItemSlotVisuals();
                    feedback = "已取回物料";
                    return true;
                }
                return false;
            }
            if (command == "take_all")
            {
                int n = _lane.TakeAll(null);
                SyncItemSlotVisuals();
                feedback = n > 0 ? string.Format("已清空传送带 x{0}", n) : string.Empty;
                return n > 0;
            }
            return false;
        }

        public string GetStatusLabel()
        {
            string shapeStr = _shape == ConveyorBeltShape.TurnLeft ? "左弯" : (_shape == ConveyorBeltShape.TurnRight ? "右弯" : "直道");
            string modeStr = _isPaused ? "已暂停" : (_speedTier >= 2 ? "2x 高速" : "1x 标准");
            string dockInfo = string.Empty;
            if (_rearDock.IsValid && _frontDock.IsValid)
            {
                dockInfo = string.Format(" | {0} → {1}", _rearDock.DisplayName, _frontDock.DisplayName);
            }
            else if (_rearDock.IsValid)
            {
                dockInfo = string.Format(" | 接出:{0}", _rearDock.DisplayName);
            }
            else if (_frontDock.IsValid)
            {
                dockInfo = string.Format(" | 接入:{0}", _frontDock.DisplayName);
            }
            return string.Format("自动化传送带 [{0} | {1}{2}] ({3}/{4})",
                shapeStr, modeStr, dockInfo, _lane.Count, ConveyorLane.MaxSlots);
        }

        // =========================================================================
        // IRaycastable：纯实景 E / Shift+E / R 交互
        // =========================================================================
        private void EnsureInteractTriggerLayer()
        {
            if (interactTriggerObject == null) return;
            int layer = RaftGameFacade.InteractLayer;
            if (layer >= 0) interactTriggerObject.layer = layer;
        }

        public void OnRayEnter()
        {
            _isHovered = true;
        }

        public void OnIsRayed()
        {
            if (!_isPlaced || CanvasHelper.ActiveMenu != MenuType.None) return;

            Network_Player localPlayer = RaftGameFacade.LocalPlayer;
            if (localPlayer == null) return;

            // 手持电缆连接头或工业扳手时让出提示区
            Item_Base inHand = (localPlayer.PlayerItemManager != null && localPlayer.PlayerItemManager.useItemController != null)
                ? localPlayer.PlayerItemManager.useItemController.GetCurrentItemInHand()
                : null;
            if (inHand != null && inHand.UniqueName == PluginInfo.ItemNameCableConnector)
            {
                return;
            }

            bool shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            bool canPutHandItem = inHand != null && inHand.UniqueIndex > 0 && !_lane.IsFull && !IsNonTransferableTool(inHand);

            string prompt;
            if (!string.IsNullOrEmpty(_feedbackMessage))
            {
                prompt = _feedbackMessage;
            }
            else if (!_lane.IsEmpty && (!canPutHandItem || inHand == null))
            {
                prompt = GetStatusLabel() + " - 按 E 取回物料(Shift全取) / 按 R 启停 / 扳手切速";
            }
            else if (canPutHandItem)
            {
                string itemName = (inHand.settings_Inventory != null && !string.IsNullOrEmpty(inHand.settings_Inventory.DisplayName))
                    ? inHand.settings_Inventory.DisplayName
                    : inHand.UniqueName;
                prompt = string.Format("{0} - 按 E 放上 {1} / 按 R 启停 / 扳手切速", GetStatusLabel(), itemName);
            }
            else
            {
                prompt = GetStatusLabel() + " - 手持物品按 E 上带 / 按 R 启停 / 扳手切速";
            }

            RaftGameFacade.ShowInteractPrompt(prompt, localPlayer);

            if (MyInput.GetButtonDown("Rotate") || Input.GetKeyDown(KeyCode.R))
            {
                string fb;
                IndustrialNetworkSync.RequestMachineCommand(this, "toggle_pause", null, out fb);
                if (!string.IsNullOrEmpty(fb))
                {
                    _feedbackMessage = fb;
                    _feedbackTimer = 1.8f;
                }
                return;
            }

            if (MyInput.GetButtonDown("Interact"))
            {
                if (canPutHandItem && localPlayer.Inventory != null)
                {
                    int avail = localPlayer.Inventory.GetItemCount(inHand.UniqueName);
                    int want = shift ? Mathf.Min(avail, ConveyorLane.MaxSlots - _lane.Count) : 1;
                    if (want > 0)
                    {
                        Dictionary<string, string> args = new Dictionary<string, string>();
                        args["item"] = StateCodec.FormatInt(inHand.UniqueIndex);
                        args["cnt"] = StateCodec.FormatInt(want);
                        string fb;
                        if (IndustrialNetworkSync.RequestMachineCommand(this, "put_item", args, out fb))
                        {
                            localPlayer.Inventory.RemoveItem(inHand.UniqueName, want);
                            _feedbackMessage = !string.IsNullOrEmpty(fb) ? fb : ("已放上传送带 x" + want);
                            _feedbackTimer = 1.6f;
                        }
                    }
                }
                else if (!_lane.IsEmpty && localPlayer.Inventory != null)
                {
                    if (shift)
                    {
                        List<int> items = new List<int>();
                        for (int i = 0; i < _lane.Count; i++) items.Add(_lane.GetItem(i).ItemIndex);
                        string fb;
                        if (IndustrialNetworkSync.RequestMachineCommand(this, "take_all", null, out fb))
                        {
                            for (int i = 0; i < items.Count; i++)
                            {
                                Item_Base it = ItemManager.GetItemByIndex(items[i]);
                                if (it != null) localPlayer.Inventory.AddItem(it.UniqueName, 1);
                            }
                            _feedbackMessage = "已取回全部物料";
                            _feedbackTimer = 1.6f;
                        }
                    }
                    else
                    {
                        int frontIdx = _lane.GetItem(0).ItemIndex;
                        string fb;
                        if (IndustrialNetworkSync.RequestMachineCommand(this, "take_one", null, out fb))
                        {
                            Item_Base it = ItemManager.GetItemByIndex(frontIdx);
                            if (it != null) localPlayer.Inventory.AddItem(it.UniqueName, 1);
                            _feedbackMessage = "已取回 1 件物料";
                            _feedbackTimer = 1.4f;
                        }
                    }
                }
            }
        }

        private static bool IsNonTransferableTool(Item_Base item)
        {
            if (item == null) return true;
            if (item.UniqueName == PluginInfo.ItemNameWrench || item.UniqueName == PluginInfo.ItemNameCableConnector) return true;
            if (item.settings_Inventory != null && item.settings_Inventory.StackSize <= 1 && item.settings_buildable != null && item.settings_buildable.HasBuildablePrefabs)
            {
                return true;
            }
            return false;
        }

        public void OnRayExit()
        {
            if (!_isHovered) return;
            _isHovered = false;
            RaftGameFacade.HideHud();
        }
    }
}
