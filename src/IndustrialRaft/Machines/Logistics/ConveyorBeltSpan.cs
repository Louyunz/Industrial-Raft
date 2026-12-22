using System;
using System.Collections.Generic;
using System.Globalization;
using IndustrialRaft.Compat;
using IndustrialRaft.Core;
using IndustrialRaft.Systems;
using IndustrialRaft.Systems.Config;
using IndustrialRaft.Systems.Logistics;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Machines
{
    public enum ConveyorAnchorKind
    {
        None = 0,
        MachinePort = 1,
        VanillaStorage = 2,
        DeckPoint = 3
    }

    /// <summary>
    /// 连续传送带的起点或终点锚点描述（可在木筏移动、存档读档与联机同步中稳定重建）。
    /// </summary>
    public struct ConveyorAnchorSpec
    {
        public ConveyorAnchorKind Kind;
        public uint BlockObjectIndex;
        public string PortTag;
        public Vector3 RaftLocalPos;
        public Vector3 RaftLocalDir; // 起点=流出方向，终点=流入方向

        public bool IsValid
        {
            get { return Kind != ConveyorAnchorKind.None; }
        }

        public string EncodeToken()
        {
            return string.Format(CultureInfo.InvariantCulture,
                "{0},{1},{2},{3},{4},{5},{6},{7},{8}",
                (int)Kind,
                BlockObjectIndex,
                StateCodec.EscapeToken(PortTag ?? string.Empty).Replace(",", "%2C"),
                StateCodec.FormatFloat(RaftLocalPos.x),
                StateCodec.FormatFloat(RaftLocalPos.y),
                StateCodec.FormatFloat(RaftLocalPos.z),
                StateCodec.FormatFloat(RaftLocalDir.x),
                StateCodec.FormatFloat(RaftLocalDir.y),
                StateCodec.FormatFloat(RaftLocalDir.z));
        }

        public static bool TryDecodeToken(string token, out ConveyorAnchorSpec spec)
        {
            spec = default(ConveyorAnchorSpec);
            if (string.IsNullOrEmpty(token)) return false;
            string[] p = token.Split(',');
            if (p.Length < 9) return false;

            int kindInt;
            uint objIdx;
            float px, py, pz, dx, dy, dz;
            if (!int.TryParse(p[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out kindInt)) return false;
            if (!uint.TryParse(p[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out objIdx)) objIdx = 0u;
            if (!float.TryParse(p[3], NumberStyles.Float, CultureInfo.InvariantCulture, out px)) return false;
            if (!float.TryParse(p[4], NumberStyles.Float, CultureInfo.InvariantCulture, out py)) return false;
            if (!float.TryParse(p[5], NumberStyles.Float, CultureInfo.InvariantCulture, out pz)) return false;
            if (!float.TryParse(p[6], NumberStyles.Float, CultureInfo.InvariantCulture, out dx)) return false;
            if (!float.TryParse(p[7], NumberStyles.Float, CultureInfo.InvariantCulture, out dy)) return false;
            if (!float.TryParse(p[8], NumberStyles.Float, CultureInfo.InvariantCulture, out dz)) return false;

            spec.Kind = (ConveyorAnchorKind)kindInt;
            spec.BlockObjectIndex = objIdx;
            spec.PortTag = StateCodec.UnescapeToken(p[2].Replace("%2C", ","));
            spec.RaftLocalPos = new Vector3(px, py, pz);
            spec.RaftLocalDir = new Vector3(dx, dy, dz);
            if (spec.RaftLocalDir.sqrMagnitude < 0.001f) spec.RaftLocalDir = Vector3.forward;
            else spec.RaftLocalDir.Normalize();
            return spec.IsValid;
        }
    }

    /// <summary>
    /// 连续点对点自动化传送带实体（挂在木筏 lockedPivot 下，支持 0.5m ~ 10.0m 连续路径）：
    /// 1. 沿样条曲线自适应分段生成槽体实体碰撞箱（Block 层，位于皮带高度且不创建地面 AdvancedCollision 重叠盒，仍可与甲板电缆自由共位）；
    /// 2. 外包一层略大的 RaycastInteractable 交互区，支持任意角度瞄准 E 放取物料、R 启停、扳手调速、右键拆除并全额返还；
    /// 3. 自动与起点/终点机器端口、原版储物箱或下一段连续传送带无缝接力传输，物料沿真实 3D 样条连续匀速运行。
    /// </summary>
    public sealed class ConveyorBeltSpan : MonoBehaviour, IRaycastable, IWrenchInteractable
    {
        public static float Speed1xMetersPerSec
        {
            get
            {
                ConveyorBeltConfig cfg = GameConfigStore.GetConveyorBeltConfig();
                return cfg != null ? cfg.Speed1xMetersPerSec : 0f;
            }
        }

        public static float Speed2xMetersPerSec
        {
            get
            {
                ConveyorBeltConfig cfg = GameConfigStore.GetConveyorBeltConfig();
                return cfg != null ? cfg.Speed2xMetersPerSec : 0f;
            }
        }

        private string _spanId;
        private ConveyorAnchorSpec _startSpec;
        private ConveyorAnchorSpec _endSpec;
        private ConveyorRouteMode _routeMode;
        private ConveyorPathResult _path;
        private readonly ConveyorLane _lane = new ConveyorLane(1.50f);

        private bool _isPaused;
        private int _speedTier = 1; // 1 = 1x, 2 = 2x
        private float _pullCooldown;
        private bool _isHovered;
        private string _feedbackMessage;
        private float _feedbackTimer;

        private MeshFilter _meshFilter;
        private MeshRenderer _meshRenderer;
        private readonly List<MeshRenderer> _itemVisualPool = new List<MeshRenderer>(20);

        // 实时解析后的起终点端口绑定
        private AutomationPortNode _selfInputPort;
        private AutomationPortNode _selfOutputPort;
        private AutomationPortNode _sourceMachinePort;
        private AutomationPortNode _targetMachinePort;
        private Storage_Small _sourceStorage;
        private VanillaStoragePortAdapter _sourceStorageAdapter;
        private Storage_Small _targetStorage;
        private VanillaStoragePortAdapter _targetStorageAdapter;
        private ConveyorBeltSpan _downstreamSpan;
        private string _sourceLabel;
        private string _targetLabel;

        public string SpanId { get { return _spanId; } }
        public ConveyorAnchorSpec StartSpec { get { return _startSpec; } }
        public ConveyorAnchorSpec EndSpec { get { return _endSpec; } }
        public ConveyorRouteMode RouteMode { get { return _routeMode; } }
        public float TotalLengthMeters { get { return _path != null ? _path.TotalLength : 0f; } }
        public bool IsPaused { get { return _isPaused; } }
        public int SpeedTier { get { return _speedTier; } }
        public int ItemCount { get { return _lane.Count; } }
        public int MaxCapacity { get { return _lane.MaxSlots; } }

        public Vector3 StartRaftLocalPos { get { return _startSpec.RaftLocalPos; } }
        public Vector3 EndRaftLocalPos { get { return _endSpec.RaftLocalPos; } }
        public Vector3 StartRaftLocalDir { get { return _startSpec.RaftLocalDir; } }
        public Vector3 EndRaftLocalDir { get { return _endSpec.RaftLocalDir; } }
        internal AutomationPortNode SourceMachinePort { get { return _sourceMachinePort; } }
        internal AutomationPortNode TargetMachinePort { get { return _targetMachinePort; } }

        public bool CanAcceptAtStart
        {
            get { return !_isPaused && _lane.CanAcceptAtStart(); }
        }

        public static ConveyorBeltSpan Create(
            Transform raftPivot,
            string spanId,
            ConveyorAnchorSpec startSpec,
            ConveyorAnchorSpec endSpec,
            ConveyorRouteMode routeMode)
        {
            GameObject go = new GameObject("IR_ConveyorSpan_" + spanId);
            if (raftPivot != null)
            {
                go.transform.SetParent(raftPivot, false);
            }
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;

            ConveyorBeltSpan span = go.AddComponent<ConveyorBeltSpan>();
            span.Initialize(spanId, startSpec, endSpec, routeMode);
            return span;
        }

        private void Initialize(
            string spanId,
            ConveyorAnchorSpec startSpec,
            ConveyorAnchorSpec endSpec,
            ConveyorRouteMode routeMode)
        {
            _spanId = string.IsNullOrEmpty(spanId) ? Guid.NewGuid().ToString("N").Substring(0, 10) : spanId;
            _startSpec = startSpec;
            _endSpec = endSpec;
            _routeMode = routeMode;

            _path = ConveyorPathMath.BuildPath(
                new Vec3f(startSpec.RaftLocalPos.x, startSpec.RaftLocalPos.y, startSpec.RaftLocalPos.z),
                new Vec3f(startSpec.RaftLocalDir.x, startSpec.RaftLocalDir.y, startSpec.RaftLocalDir.z),
                new Vec3f(endSpec.RaftLocalPos.x, endSpec.RaftLocalPos.y, endSpec.RaftLocalPos.z),
                new Vec3f(endSpec.RaftLocalDir.x, endSpec.RaftLocalDir.y, endSpec.RaftLocalDir.z),
                routeMode,
                0.20f);
            _lane.SetLength(_path.TotalLength);

            BuildVisualGeometry();
            BuildBeltCollidersAndTriggers();
            AttachSelfLogisticsPorts();
            RefreshTrackMaterial();
        }

        private void BuildVisualGeometry()
        {
            ConveyorSplineMeshBuilder.EnsureMaterials();

            GameObject meshObj = new GameObject("SplineMesh");
            meshObj.transform.SetParent(transform, false);
            _meshFilter = meshObj.AddComponent<MeshFilter>();
            _meshFilter.sharedMesh = ConveyorSplineMeshBuilder.BuildSplineMesh(_path);
            _meshRenderer = meshObj.AddComponent<MeshRenderer>();
            _meshRenderer.sharedMaterials = new Material[]
            {
                ConveyorNetworkManager.GetSharedTrackMaterial(1),
                ConveyorSplineMeshBuilder.SteelMaterial,
                ConveyorSplineMeshBuilder.TealMaterial
            };

            // 沿路径每 ~2.2m 自动生成开档式 H 型甲板支撑门架（中心完全留空，绝不与电线冲突）
            if (_path != null && _path.Samples.Count >= 2)
            {
                float floorY = Mathf.Min(_startSpec.RaftLocalPos.y, _endSpec.RaftLocalPos.y) - IndustrialItemVisuals.StandardConveyorSurfaceY;
                if (Mathf.Abs(floorY) < 0.25f) floorY = 0f;

                float total = _path.TotalLength;
                // 自由甲板端点处放置端柱
                if (_startSpec.Kind == ConveyorAnchorKind.DeckPoint)
                {
                    Vec3f p, t;
                    _path.EvaluateAtDistance(0.10f, out p, out t);
                    ConveyorSplineMeshBuilder.BuildSupportStanchion(transform, new Vector3(p.X, p.Y, p.Z), new Vector3(t.X, t.Y, t.Z), floorY);
                }
                if (_endSpec.Kind == ConveyorAnchorKind.DeckPoint)
                {
                    Vec3f p, t;
                    _path.EvaluateAtDistance(Mathf.Max(0.10f, total - 0.10f), out p, out t);
                    ConveyorSplineMeshBuilder.BuildSupportStanchion(transform, new Vector3(p.X, p.Y, p.Z), new Vector3(t.X, t.Y, t.Z), floorY);
                }

                // 中间均匀支撑柱（距离两端 >= 0.75m，避开机体）
                float spanInterior = total - 1.50f;
                if (spanInterior > 0.30f)
                {
                    int stanchionCount = Mathf.Max(1, Mathf.RoundToInt(spanInterior / 2.25f));
                    for (int k = 1; k <= stanchionCount; k++)
                    {
                        float d = 0.75f + spanInterior * (k / (float)(stanchionCount + 1));
                        Vec3f p, t;
                        _path.EvaluateAtDistance(d, out p, out t);
                        ConveyorSplineMeshBuilder.BuildSupportStanchion(transform, new Vector3(p.X, p.Y, p.Z), new Vector3(t.X, t.Y, t.Z), floorY);
                    }
                }
            }
        }

        private void BuildBeltCollidersAndTriggers()
        {
            RaycastInteractable rc = gameObject.AddComponent<RaycastInteractable>();
            rc.InitRaycastables();

            int interactLayer = RaftGameFacade.InteractLayer;
            if (interactLayer < 0) interactLayer = 0;
            int blockLayer = RaftGameFacade.BlockLayer;
            if (blockLayer < 0) blockLayer = 0;

            if (_path == null || _path.Samples.Count < 2)
            {
                return;
            }

            // 按曲率自适应分段：直线段合并至最多 ~1.15m，弯道/变坡处自动加密，
            // 使实体碰撞箱与交互触发区在直线、转弯和斜坡上均紧贴传送带本体。
            List<ConveyorPathSample> samples = _path.Samples;
            int segIdx = 0;
            int startIdx = 0;
            int lastIdx = samples.Count - 1;

            while (startIdx < lastIdx)
            {
                Vec3f pStart = samples[startIdx].Position;
                Vec3f tStart = samples[startIdx].Tangent;
                int endIdx = startIdx + 1;

                while (endIdx < lastIdx)
                {
                    int nextIdx = endIdx + 1;
                    float segArc = samples[nextIdx].Distance - samples[startIdx].Distance;
                    if (segArc > 1.15f) break;

                    // 切线偏转超过 ~6°（cos(6°) ≈ 0.9945）即切分，保证弯道与坡面贴合度
                    float dot = Vec3f.Dot(tStart, samples[nextIdx].Tangent);
                    if (dot < 0.9945f) break;

                    endIdx = nextIdx;
                }

                Vec3f pEnd = samples[endIdx].Position;
                Vector3 v0 = new Vector3(pStart.X, pStart.Y, pStart.Z);
                Vector3 v1 = new Vector3(pEnd.X, pEnd.Y, pEnd.Z);
                Vector3 chord = v1 - v0;
                float len = chord.magnitude;

                if (len > 0.02f)
                {
                    Vector3 mid = (v0 + v1) * 0.5f;
                    Vector3 dir = chord / len;
                    if (Mathf.Abs(Vector3.Dot(dir, Vector3.up)) > 0.99f) dir = Vector3.forward;
                    Quaternion rot = Quaternion.LookRotation(dir, Vector3.up);

                    // 1. 传送带槽体实体碰撞箱（Block 层，宽 0.76m，Y 范围 [-0.105, +0.095] 精确匹配槽钢底面至护栏顶面）
                    GameObject solid = new GameObject("BeltSolidSeg_" + segIdx);
                    solid.transform.SetParent(transform, false);
                    solid.layer = blockLayer;
                    solid.transform.localPosition = mid;
                    solid.transform.localRotation = rot;

                    BoxCollider solidBox = solid.AddComponent<BoxCollider>();
                    solidBox.isTrigger = false;
                    solidBox.center = new Vector3(0f, -0.005f, 0f);
                    solidBox.size = new Vector3(0.76f, 0.20f, len + 0.02f);

                    // 2. 外包交互触发区（RaycastInteractable 层，各方向均略大于实体碰撞箱，防止交互射线被实体遮挡）
                    GameObject trig = new GameObject("BeltInteractSeg_" + segIdx);
                    trig.transform.SetParent(transform, false);
                    trig.layer = interactLayer;
                    trig.transform.localPosition = mid;
                    trig.transform.localRotation = rot;

                    BoxCollider trigBox = trig.AddComponent<BoxCollider>();
                    trigBox.isTrigger = true;
                    trigBox.center = new Vector3(0f, 0.04f, 0f);
                    trigBox.size = new Vector3(0.84f, 0.34f, Mathf.Max(0.42f, len + 0.08f));

                    RaycastInteractable_Redirect redir = trig.AddComponent<RaycastInteractable_Redirect>();
                    redir.SetRaycastInteractableTarget(rc);

                    segIdx++;
                }

                startIdx = endIdx;
            }
        }

        private void AttachSelfLogisticsPorts()
        {
            _selfInputPort = AutomationPortNode.AttachTo(
                transform,
                "SpanPort_In",
                "span_in",
                AutomationPortDirection.Input,
                AutomationTransportMedium.SolidBelt,
                _startSpec.RaftLocalPos,
                -_startSpec.RaftLocalDir,
                0.50f);
            _selfOutputPort = AutomationPortNode.AttachTo(
                transform,
                "SpanPort_Out",
                "span_out",
                AutomationPortDirection.Output,
                AutomationTransportMedium.SolidBelt,
                _endSpec.RaftLocalPos,
                _endSpec.RaftLocalDir,
                0.50f);

            IItemPortHandler inHandler = new DelegateItemPortHandler(
                canAccept: delegate(int itemIdx) { return !_isPaused && itemIdx != 0 && _lane.CanAcceptAtStart(); },
                tryPush: delegate(int itemIdx, int maxCount)
                {
                    if (!RaftGameFacade.IsHost || _isPaused || maxCount <= 0) return 0;
                    if (_lane.TryInsertAtStart(itemIdx, 0f))
                    {
                        SyncItemVisuals();
                        return 1;
                    }
                    return 0;
                });

            IItemPortHandler outHandler = new DelegateItemPortHandler(
                peekAvailable: delegate(int filter)
                {
                    int ready = _lane.PeekReadyAtEnd();
                    if (ready == 0) return 0;
                    return (filter == 0 || filter == ready) ? ready : 0;
                },
                tryPull: delegate(int filter, out int outItem, out int outCount)
                {
                    outItem = 0;
                    outCount = 0;
                    if (!RaftGameFacade.IsHost) return false;
                    int ready = _lane.PeekReadyAtEnd();
                    if (ready == 0 || (filter != 0 && filter != ready)) return false;
                    if (_lane.TryConsumeAtEnd(out outItem))
                    {
                        outCount = 1;
                        SyncItemVisuals();
                        return true;
                    }
                    return false;
                });

            if (_selfInputPort != null) _selfInputPort.BindAndActivate(this, inHandler);
            if (_selfOutputPort != null) _selfOutputPort.BindAndActivate(this, outHandler);
        }

        internal void ClearBindingsInternal()
        {
            if (_selfInputPort != null) LogisticsManager.DisconnectPort(_selfInputPort);
            if (_selfOutputPort != null) LogisticsManager.DisconnectPort(_selfOutputPort);
            _sourceMachinePort = null;
            _targetMachinePort = null;
            _sourceStorage = null;
            _sourceStorageAdapter = null;
            _targetStorage = null;
            _targetStorageAdapter = null;
            _downstreamSpan = null;
        }

        internal void ApplyResolvedBindings(
            AutomationPortNode sourceMachinePort,
            Storage_Small sourceStorage,
            string sourceLabel,
            AutomationPortNode targetMachinePort,
            Storage_Small targetStorage,
            ConveyorBeltSpan downstreamSpan,
            string targetLabel)
        {
            _sourceMachinePort = sourceMachinePort;
            _sourceStorage = sourceStorage;
            _sourceStorageAdapter = sourceStorage != null ? VanillaStoragePortAdapter.FromStorage(sourceStorage) : null;
            _sourceLabel = !string.IsNullOrEmpty(sourceLabel) ? sourceLabel : LocalizationStore.T("hud.conveyor.default_start");

            _targetMachinePort = targetMachinePort;
            _targetStorage = targetStorage;
            _targetStorageAdapter = targetStorage != null ? VanillaStoragePortAdapter.FromStorage(targetStorage) : null;
            _downstreamSpan = downstreamSpan;
            _targetLabel = !string.IsNullOrEmpty(targetLabel) ? targetLabel : LocalizationStore.T("hud.conveyor.default_end");

            if (_sourceMachinePort != null && _selfInputPort != null)
            {
                LogisticsManager.ConnectPorts(_sourceMachinePort, _selfInputPort);
            }
            if (_targetMachinePort != null && _selfOutputPort != null)
            {
                LogisticsManager.ConnectPorts(_selfOutputPort, _targetMachinePort);
            }
        }

        public bool TryPushItemAtStart(int itemIndex)
        {
            if (_isPaused || itemIndex == 0) return false;
            if (!_lane.TryInsertAtStart(itemIndex, 0f)) return false;
            SyncItemVisuals();
            return true;
        }

        public bool StepSimulation(float dt, bool isHostAuthority)
        {
            if (_feedbackTimer > 0f)
            {
                _feedbackTimer -= dt;
                if (_feedbackTimer <= 0f) _feedbackMessage = null;
            }

            if (_isPaused)
            {
                return false;
            }

            float speed = _speedTier >= 2 ? Speed2xMetersPerSec : Speed1xMetersPerSec;
            float dMeters = speed * dt;
            _lane.Advance(dMeters);

            bool stateChanged = false;
            if (isHostAuthority)
            {
                // 1. 终点输出交接（优先下游接力带 -> 机器输入端口 -> 原版储物箱）
                int readyItem = _lane.PeekReadyAtEnd();
                if (readyItem != 0)
                {
                    bool delivered = false;
                    if (_downstreamSpan != null && !_downstreamSpan.IsPaused && _downstreamSpan.TryPushItemAtStart(readyItem))
                    {
                        delivered = true;
                    }
                    else if (_targetMachinePort != null && _targetMachinePort.CanAccept(readyItem))
                    {
                        if (_targetMachinePort.TryPush(readyItem, 1) > 0) delivered = true;
                    }
                    else if (_targetStorageAdapter != null && _targetStorageAdapter.CanAccept(readyItem))
                    {
                        if (_targetStorageAdapter.TryPush(readyItem, 1) > 0) delivered = true;
                    }

                    if (delivered)
                    {
                        int consumed;
                        _lane.TryConsumeAtEnd(out consumed);
                        stateChanged = true;
                    }
                }

                // 2. 起点拉取（若起点连接机器输出口或原版储物箱）
                if (_pullCooldown > 0f) _pullCooldown -= dt;
                if (_pullCooldown <= 0f && _lane.CanAcceptAtStart())
                {
                    if (_sourceMachinePort != null)
                    {
                        int pulledItem, pulledCount;
                        if (_sourceMachinePort.TryPull(0, out pulledItem, out pulledCount) && pulledItem != 0)
                        {
                            _lane.TryInsertAtStart(pulledItem, 0.0f);
                            _pullCooldown = _speedTier >= 2 ? 0.22f : 0.42f;
                            stateChanged = true;
                        }
                        else
                        {
                            _pullCooldown = 0.08f; // 高频检测机器滚筒末端到达事件，实现零延迟平滑交接！
                        }
                    }
                    else if (_sourceStorageAdapter != null)
                    {
                        int pulledItem, pulledCount;
                        if (_sourceStorageAdapter.TryPull(0, out pulledItem, out pulledCount) && pulledItem != 0)
                        {
                            _lane.TryInsertAtStart(pulledItem, 0.0f);
                            _pullCooldown = _speedTier >= 2 ? 0.32f : 0.65f;
                            stateChanged = true;
                        }
                        else
                        {
                            _pullCooldown = 0.25f;
                        }
                    }
                }
            }

            SyncItemVisuals();
            return stateChanged;
        }

        private void SyncItemVisuals()
        {
            int count = _lane.Count;
            while (_itemVisualPool.Count < count)
            {
                MeshRenderer mr = IndustrialItemVisuals.CreateSlotVisual(
                    "SpanItem_" + _itemVisualPool.Count,
                    transform,
                    Vector3.zero,
                    Quaternion.identity,
                    1.0f);
                _itemVisualPool.Add(mr);
            }

            for (int i = 0; i < _itemVisualPool.Count; i++)
            {
                MeshRenderer mr = _itemVisualPool[i];
                if (mr == null) continue;
                if (i < count && _path != null)
                {
                    ConveyorBeltItem entry = _lane.GetItem(i);
                    Vec3f pos, tan;
                    _path.EvaluateAtDistance(entry.DistanceMeters, out pos, out tan);
                    mr.transform.localPosition = new Vector3(pos.X, pos.Y, pos.Z);
                    Vector3 tVec = new Vector3(tan.X, tan.Y, tan.Z);
                    if (tVec.sqrMagnitude > 0.001f)
                    {
                        mr.transform.localRotation = Quaternion.LookRotation(tVec.normalized, Vector3.up);
                    }
                    IndustrialItemVisuals.ApplyItemToSlot(mr, entry.ItemIndex, 0f);
                }
                else
                {
                    IndustrialItemVisuals.ApplyItemToSlot(mr, 0, 0f);
                }
            }
        }

        private void RefreshTrackMaterial()
        {
            if (_meshRenderer == null) return;
            int tier = _isPaused ? 0 : (_speedTier >= 2 ? 2 : 1);
            Material[] mats = _meshRenderer.sharedMaterials;
            if (mats != null && mats.Length >= 1)
            {
                mats[0] = ConveyorNetworkManager.GetSharedTrackMaterial(tier);
                _meshRenderer.sharedMaterials = mats;
            }
        }

        public void SetControlState(bool paused, int speedTier, string compactItems)
        {
            _isPaused = paused;
            _speedTier = Mathf.Clamp(speedTier, 1, 2);
            if (compactItems != null)
            {
                _lane.DeserializeCompact(compactItems);
            }
            RefreshTrackMaterial();
            SyncItemVisuals();
        }

        public string SerializeStateLine()
        {
            return string.Format(CultureInfo.InvariantCulture,
                "CONVEYOR|{0}|{1}|{2}|{3}|{4}|{5}|{6}",
                StateCodec.EscapeToken(_spanId),
                _startSpec.EncodeToken(),
                _endSpec.EncodeToken(),
                (int)_routeMode,
                StateCodec.FormatBool(_isPaused),
                _speedTier,
                StateCodec.EscapeToken(_lane.SerializeCompact()));
        }

        public bool ExecuteHostCommand(string command, Dictionary<string, string> args, out string feedback)
        {
            feedback = string.Empty;
            if (command == "toggle_pause")
            {
                _isPaused = !_isPaused;
                RefreshTrackMaterial();
                feedback = _isPaused
                    ? LocalizationStore.T("hud.conveyor.paused")
                    : LocalizationStore.T("hud.conveyor.started", _speedTier);
                return true;
            }
            if (command == "cycle_speed")
            {
                if (_isPaused) { _isPaused = false; _speedTier = 1; }
                else if (_speedTier == 1) { _speedTier = 2; }
                else { _isPaused = true; }
                RefreshTrackMaterial();
                feedback = GetStatusLabel();
                return true;
            }
            if (command == "put_item")
            {
                int idx = StateCodec.GetInt(args, "item", 0);
                int cnt = Mathf.Clamp(StateCodec.GetInt(args, "cnt", 1), 1, _lane.MaxSlots);
                int added = 0;
                for (int i = 0; i < cnt; i++)
                {
                    if (_lane.TryInsertAtStart(idx, 0f)) added++;
                    else break;
                }
                SyncItemVisuals();
                feedback = added > 0
                    ? LocalizationStore.T("hud.conveyor.item_placed", added)
                    : LocalizationStore.T("hud.conveyor.start_full");
                return added > 0;
            }
            if (command == "take_one")
            {
                int taken;
                if (_lane.TryTakeFrontmost(out taken))
                {
                    SyncItemVisuals();
                    feedback = LocalizationStore.T("hud.conveyor.took_one");
                    return true;
                }
                return false;
            }
            if (command == "take_all")
            {
                int n = _lane.TakeAll(null);
                SyncItemVisuals();
                feedback = n > 0 ? LocalizationStore.T("hud.conveyor.took_all_count", n) : string.Empty;
                return n > 0;
            }
            return false;
        }

        public int DrainAllItemsForRefund(List<int> outItems)
        {
            int n = _lane.TakeAll(outItems);
            SyncItemVisuals();
            return n;
        }

        public string GetStatusLabel()
        {
            string modeName = _routeMode == ConveyorRouteMode.StraightFirst
                ? LocalizationStore.T("hud.conveyor.route_straight_short")
                : LocalizationStore.T("hud.conveyor.route_shortest_short");
            string spdName = _isPaused
                ? LocalizationStore.T("hud.logistics.speed_paused")
                : (_speedTier >= 2 ? LocalizationStore.T("hud.logistics.speed_2x") : LocalizationStore.T("hud.logistics.speed_1x"));
            string src = !string.IsNullOrEmpty(_sourceLabel) ? _sourceLabel : LocalizationStore.T("hud.conveyor.default_start");
            string dst = !string.IsNullOrEmpty(_targetLabel) ? _targetLabel : LocalizationStore.T("hud.conveyor.default_end");
            return LocalizationStore.T("hud.conveyor.status",
                src, dst, TotalLengthMeters, modeName, spdName, _lane.Count, _lane.MaxSlots);
        }

        private void OnDestroy()
        {
            ClearBindingsInternal();
            if (_selfInputPort != null) _selfInputPort.Deactivate();
            if (_selfOutputPort != null) _selfOutputPort.Deactivate();
            if (_meshFilter != null && _meshFilter.sharedMesh != null)
            {
                Destroy(_meshFilter.sharedMesh);
            }
        }

        // =========================================================================
        // IRaycastable：任意段瞄准交互（E 放取 / R 启停 / 扳手切速 / 右键拆带）
        // =========================================================================
        public void OnRayEnter() { _isHovered = true; }

        public void OnIsRayed()
        {
            if (CanvasHelper.ActiveMenu != MenuType.None) return;
            Network_Player localPlayer = RaftGameFacade.LocalPlayer;
            if (localPlayer == null) return;

            Item_Base inHand = RaftGameFacade.GetSelectedHotbarItem(localPlayer);
            if (inHand != null && (inHand.UniqueName == PluginInfo.ItemNameCableConnector || inHand.UniqueName == PluginInfo.ItemNameConveyorBelt))
            {
                return;
            }

            bool shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            bool canPut = inHand != null && inHand.UniqueIndex > 0 && !_lane.IsFull && !IsNonTransferableTool(inHand);

            string rPrompt = _isPaused
                ? LocalizationStore.T("hud.conveyor.prompt_start")
                : LocalizationStore.T("hud.conveyor.prompt_pause");

            if (!string.IsNullOrEmpty(_feedbackMessage))
            {
                RaftGameFacade.ShowPlainPrompt(_feedbackMessage, localPlayer);
            }
            else if (!_lane.IsEmpty && (!canPut || inHand == null))
            {
                int frontIdx = _lane.GetItem(0).ItemIndex;
                Item_Base frontItem = ItemManager.GetItemByIndex(frontIdx);
                string frontName = (frontItem != null && frontItem.settings_Inventory != null && !string.IsNullOrEmpty(frontItem.settings_Inventory.DisplayName))
                    ? frontItem.settings_Inventory.DisplayName
                    : (frontItem != null ? frontItem.UniqueName : LocalizationStore.T("hud.common.item_default"));
                RaftGameFacade.ShowDualPrompt(
                    LocalizationStore.T("hud.conveyor.prompt_take", frontName),
                    RaftGameFacade.GetInteractKey(),
                    rPrompt,
                    RaftGameFacade.GetRotateKey(),
                    localPlayer);
            }
            else if (canPut)
            {
                string itemName = (inHand.settings_Inventory != null && !string.IsNullOrEmpty(inHand.settings_Inventory.DisplayName))
                    ? inHand.settings_Inventory.DisplayName
                    : inHand.UniqueName;
                RaftGameFacade.ShowDualPrompt(
                    LocalizationStore.T("hud.conveyor.prompt_put_item", itemName),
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
                IndustrialNetworkSync.RequestConveyorSpanCommand(_spanId, "toggle_pause", null, out fb);
                if (!string.IsNullOrEmpty(fb)) { _feedbackMessage = fb; _feedbackTimer = 1.6f; }
                return;
            }

            if (MyInput.GetButtonDown("Interact") && localPlayer.Inventory != null)
            {
                if (canPut)
                {
                    int avail = localPlayer.Inventory.GetItemCount(inHand.UniqueName);
                    int want = shift ? Mathf.Min(avail, Mathf.Min(5, _lane.MaxSlots - _lane.Count)) : 1;
                    if (want > 0)
                    {
                        Dictionary<string, string> args = new Dictionary<string, string>();
                        args["item"] = StateCodec.FormatInt(inHand.UniqueIndex);
                        args["cnt"] = StateCodec.FormatInt(want);
                        string fb;
                        if (IndustrialNetworkSync.RequestConveyorSpanCommand(_spanId, "put_item", args, out fb))
                        {
                            localPlayer.Inventory.RemoveItem(inHand.UniqueName, want);
                            _feedbackMessage = !string.IsNullOrEmpty(fb) ? fb : LocalizationStore.T("hud.conveyor.item_placed", want);
                            _feedbackTimer = 1.5f;
                        }
                    }
                }
                else if (!_lane.IsEmpty)
                {
                    if (shift)
                    {
                        List<int> items = new List<int>();
                        for (int i = 0; i < _lane.Count; i++) items.Add(_lane.GetItem(i).ItemIndex);
                        string fb;
                        if (IndustrialNetworkSync.RequestConveyorSpanCommand(_spanId, "take_all", null, out fb))
                        {
                            for (int i = 0; i < items.Count; i++)
                            {
                                Item_Base it = ItemManager.GetItemByIndex(items[i]);
                                if (it != null) localPlayer.Inventory.AddItem(it.UniqueName, 1);
                            }
                            _feedbackMessage = LocalizationStore.T("hud.conveyor.took_all");
                            _feedbackTimer = 1.5f;
                        }
                    }
                    else
                    {
                        int frontIdx = _lane.GetItem(0).ItemIndex;
                        string fb;
                        if (IndustrialNetworkSync.RequestConveyorSpanCommand(_spanId, "take_one", null, out fb))
                        {
                            Item_Base it = ItemManager.GetItemByIndex(frontIdx);
                            if (it != null) localPlayer.Inventory.AddItem(it.UniqueName, 1);
                            _feedbackMessage = LocalizationStore.T("hud.conveyor.took_one");
                            _feedbackTimer = 1.4f;
                        }
                    }
                }
            }
        }

        private static bool IsNonTransferableTool(Item_Base item)
        {
            if (item == null) return true;
            if (item.UniqueName == PluginInfo.ItemNameWrench
                || item.UniqueName == PluginInfo.ItemNameCableConnector
                || item.UniqueName == PluginInfo.ItemNameConveyorBelt)
            {
                return true;
            }
            if (item.settings_Inventory != null && item.settings_Inventory.StackSize <= 1
                && item.settings_buildable != null && item.settings_buildable.HasBuildablePrefabs)
            {
                return true;
            }
            return false;
        }

        public bool IsWrenchTargetActive
        {
            get { return true; }
        }

        public bool HandleWrenchLeftClick(out string toastMessage)
        {
            string fb;
            IndustrialNetworkSync.RequestConveyorSpanCommand(SpanId, "cycle_speed", null, out fb);
            toastMessage = !string.IsNullOrEmpty(fb) ? fb : GetStatusLabel();
            return true;
        }

        public void OnRayExit()
        {
            if (!_isHovered) return;
            _isHovered = false;
            RaftGameFacade.HideHud();
        }
    }
}
