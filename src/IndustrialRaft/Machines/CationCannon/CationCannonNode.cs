using System;
using System.Collections.Generic;
using System.Globalization;
using IndustrialRaft.Compat;
using IndustrialRaft.Core;
using IndustrialRaft.Systems;
using IndustrialRaft.Systems.Config;
using IndustrialRaft.Systems.Fluids;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Machines
{
    public enum CationCannonPhase
    {
        Idle = 0,
        Tracking = 1,
        ChargingFire = 2,
        Cooldown = 3
    }

    /// <summary>
    /// 舰载阳离子炮（29027，4×6 甲板，2 层高）：
    /// 1. 接入统一电网：充能阶段 320W，充满维持磁约束待机 20W，关机 0W；约 10s 完成 0%→100% 高能电容充能；
    /// 2. 接受相控阵雷达终端火控指令，支持对 500m 内生物目标持续追踪锁定或对任意海面/地形坐标实施定点炮击；
    /// 3. 具备炮塔水平 360° 伺服旋转、炮管仰角俯仰、高能青紫阳离子主光束、炮口聚能闪光与落点等离子冲击球特效；
    /// 4. 主目标造成 500 点高额直接伤害，落点 12m 半径内非玩家生物造成 220 点等离子溅射伤害（通过 Network_Host.DamageEntity 同步联机）；
    /// 5. 完整实现 IStatefulMachine，自动支持持久化与房主权威多人同步。
    /// </summary>
    public class CationCannonNode : MonoBehaviour, IRaycastable, IStatefulMachine, IWrenchInteractable
    {
        public const string TypeId = "CANNON";

        public static float ChargingPowerW
        {
            get
            {
                CationCannonConfig cfg = GameConfigStore.GetCationCannonConfig();
                return cfg != null ? cfg.ChargingPowerW : 0f;
            }
        }

        public static float StandbyPowerW
        {
            get
            {
                CationCannonConfig cfg = GameConfigStore.GetCationCannonConfig();
                return cfg != null ? cfg.StandbyPowerW : 0f;
            }
        }

        public static float ChargeDurationSeconds
        {
            get
            {
                CationCannonConfig cfg = GameConfigStore.GetCationCannonConfig();
                return cfg != null ? cfg.ChargeDurationSeconds : 0f;
            }
        }

        public static float MaxRangeMeters
        {
            get
            {
                CationCannonConfig cfg = GameConfigStore.GetCationCannonConfig();
                return cfg != null ? cfg.MaxRangeMeters : 0f;
            }
        }

        public static float DirectDamage
        {
            get
            {
                CationCannonConfig cfg = GameConfigStore.GetCationCannonConfig();
                return cfg != null ? cfg.DirectDamage : 0f;
            }
        }

        public static float SplashDamage
        {
            get
            {
                CationCannonConfig cfg = GameConfigStore.GetCationCannonConfig();
                return cfg != null ? cfg.SplashDamage : 0f;
            }
        }

        public static float SplashRadiusMeters
        {
            get
            {
                CationCannonConfig cfg = GameConfigStore.GetCationCannonConfig();
                return cfg != null ? cfg.SplashRadiusMeters : 0f;
            }
        }

        public static float FreshWaterCapacity
        {
            get
            {
                CationCannonConfig cfg = GameConfigStore.GetCationCannonConfig();
                return cfg != null ? cfg.FreshWaterCapacity : 0f;
            }
        }

        public static float FreshWaterPerShot
        {
            get
            {
                CationCannonConfig cfg = GameConfigStore.GetCationCannonConfig();
                return cfg != null ? cfg.FreshWaterPerShot : 0f;
            }
        }

        // 4x6 甲板 (6.0m x 9.0m)，2 层高 (4.84m)
        public const float FootprintWidth = 6.0f;
        public const float FootprintDepth = 9.0f;
        public const float StructureHeight = 4.84f;
        // 后方中央实体冷却入水法兰局部坐标（对应 cation_cannon.obj 的 Base_Coolant_FittingsIron 后缘）
        public static readonly Vector3 WaterInletLocalPos = new Vector3(0f, 0.46f, -4.55f);

        private static readonly List<CationCannonNode> ActiveCannons = new List<CationCannonNode>();

        public Transform turretYawPivot;
        public Transform barrelPitchPivot;
        public Transform muzzlePoint;
        public Transform shroudTopPivot;
        public Transform shroudBotLeftPivot;
        public Transform shroudBotRightPivot;
        public Renderer indicatorRenderer;
        public Renderer muzzleGlowRenderer;
        public Renderer coilGlowCoreRenderer;
        public Renderer coilGlowMidRenderer;
        public Renderer coilGlowEdgeRenderer;
        public Renderer ionChannelRenderer;
        public Renderer sideEnergyGrilleRenderer;
        public Renderer[] frontHeatFinRenderers;
        public Renderer[] coolantWaterRenderers;
        public Renderer[] ventGlowRenderers;
        public Renderer[] chargeBarRenderers;
        public ParticleSystem[] ventSteamSystems;
        public ParticleSystem[] blueSteamSystems;
        public GameObject interactTriggerObject;

        private bool _isPlaced;
        private bool _switchOn = true;
        private bool _isPowered;
        private bool _isGridTripped;

        private float _capacitorCharge = 1.0f; // 0..1
        private CationCannonPhase _phase = CationCannonPhase.Idle;
        private float _phaseTimer;

        // 重型舰炮伺服运动学参数（带角加速度与制动减速度，体现巨型炮塔沉重惯性）
        private const float MaxYawSpeedDegPerSec = 24f;
        private const float YawAccelDegPerSecSq = 26f;
        private const float YawDecelDegPerSecSq = 32f;
        private const float MaxPitchSpeedDegPerSec = 14f;
        private const float PitchAccelDegPerSecSq = 18f;
        private const float PitchDecelDegPerSecSq = 24f;
        private const float MaxFireAimTimeoutSeconds = 12.0f;

        private bool _hasTargetEntity;
        private bool _hasTargetPosition;
        private uint _targetEntityObjectIndex;
        private Network_Entity _targetEntity;
        private Vector3 _targetWorldPos;
        private string _targetLabel = string.Empty;

        private float _currentYawDeg;
        private float _currentPitchDeg = 12f;
        private float _yawVelocityDeg;
        private float _pitchVelocityDeg;
        private float _recoilOffset;

        private Material _indicatorMat;
        private Material _muzzleGlowMat;
        private Material _coilGlowCoreMat;
        private Material _coilGlowMidMat;
        private Material _coilGlowEdgeMat;
        private Material _ionChannelMat;
        private Material _sideEnergyGrilleMat;
        private Material[] _frontHeatFinMats;
        private Material[] _coolantWaterMats;
        private Material[] _ventGlowMats;
        private Material[] _chargeBarMats;

        private const int WaterTexSize = 64;
        private Texture2D _coolantWaterTex;
        private Color32[] _coolantWaterPixels;
        private float _waterTexTimer;
        private float _lastWaterFill = -1f;
        private float _lastWaterBoil = -1f;
        private static readonly float[] BubbleSeedsU = { 0.12f, 0.24f, 0.37f, 0.49f, 0.61f, 0.73f, 0.85f, 0.94f, 0.19f, 0.43f, 0.68f, 0.81f, 0.31f, 0.56f };
        private static readonly float[] BubbleSeedsPhase = { 0.0f, 0.31f, 0.62f, 0.18f, 0.79f, 0.44f, 0.91f, 0.12f, 0.53f, 0.27f, 0.70f, 0.39f, 0.84f, 0.07f };
        private static readonly float[] BubbleSeedsSpeed = { 0.9f, 1.3f, 1.1f, 1.5f, 0.8f, 1.4f, 1.2f, 1.0f, 1.6f, 0.95f, 1.25f, 1.45f, 1.05f, 1.35f };

        private const float VentStartDelay = 1.65f;
        private const float VentSteamDuration = 3.8f;
        private float _ventDelayTimer;
        private float _ventSteamTimer;
        private float _ventOpenAmount;

        private bool _isHovered;
        private string _feedbackMessage;
        private float _feedbackTimer;
        private FluidTankLogic _freshWaterTank;
        private float _pipeDrawTimer;
        private bool _isWaterPipeConnected;
        private bool _hasWaterPipeSource;
        private GameObject _waterBridgeRoot;
        private Material _waterBridgeBlueMat;
        private Material _waterBridgeBrassMat;
        private Vector3 _lastBridgePipeLocalPos;
        private bool _hasBridgePipePos;

        public FluidTankLogic FreshWaterTank
        {
            get
            {
                if (_freshWaterTank == null)
                {
                    float cap = FreshWaterCapacity;
                    FluidRequirementKind req = cap > 0.001f ? FluidRequirementKind.FreshWater : FluidRequirementKind.None;
                    _freshWaterTank = new FluidTankLogic(req, cap);
                }
                return _freshWaterTank;
            }
        }

        public bool RequiresFreshWater
        {
            get { return FreshWaterTank.IsEnabled && FreshWaterPerShot > 0.001f; }
        }

        public bool HasFreshWaterForShot
        {
            get { return !RequiresFreshWater || FreshWaterTank.HasEnough(FreshWaterPerShot); }
        }

        public float FreshWaterFillRatio
        {
            get { return FreshWaterTank.FillRatio; }
        }

        public bool IsWaterPipeConnected
        {
            get { return _isWaterPipeConnected; }
        }

        public bool HasWaterPipeSource
        {
            get { return _hasWaterPipeSource; }
        }

        // 供联机同步触发视觉/音效的序列号
        private int _chargeSequence;
        private int _shotSequence;
        private Vector3 _lastShotTargetWorld;

        public static List<CationCannonNode> GetActiveCannonsSnapshot()
        {
            for (int i = ActiveCannons.Count - 1; i >= 0; i--)
            {
                if (ActiveCannons[i] == null)
                {
                    ActiveCannons.RemoveAt(i);
                }
            }
            List<CationCannonNode> snapshot = new List<CationCannonNode>(ActiveCannons);
            snapshot.Sort(CompareCannonsDeterministic);
            return snapshot;
        }

        private static int CompareCannonsDeterministic(CationCannonNode a, CationCannonNode b)
        {
            if (ReferenceEquals(a, b)) return 0;
            if (a == null) return -1;
            if (b == null) return 1;
            uint idxA = MachineStateRegistry.GetBlockObjectIndex(a.transform);
            uint idxB = MachineStateRegistry.GetBlockObjectIndex(b.transform);
            if (idxA != idxB) return idxA.CompareTo(idxB);
            Vector3 pa = PowerGridManager.GetRaftLocalPosition(a.transform.position);
            Vector3 pb = PowerGridManager.GetRaftLocalPosition(b.transform.position);
            int cmp = pa.x.CompareTo(pb.x);
            if (cmp != 0) return cmp;
            cmp = pa.z.CompareTo(pb.z);
            if (cmp != 0) return cmp;
            return pa.y.CompareTo(pb.y);
        }

        public static void ClearStaticCache()
        {
            ActiveCannons.Clear();
        }

        public bool IsPlaced { get { return _isPlaced; } }
        public bool IsSwitchOn { get { return _switchOn; } }
        public bool IsPowered { get { return _isPowered; } }
        public bool IsGridTripped { get { return _isGridTripped; } }
        public float CapacitorCharge { get { return _capacitorCharge; } }
        public CationCannonPhase Phase { get { return _phase; } }
        public string TargetLabel { get { return _targetLabel; } }

        public bool IsReadyToFire
        {
            get
            {
                return _isPlaced
                    && _switchOn
                    && _isPowered
                    && !_isGridTripped
                    && _capacitorCharge >= 0.999f
                    && HasFreshWaterForShot
                    && _phase == CationCannonPhase.Idle;
            }
        }

        public bool IsDemandingPower
        {
            get { return _isPlaced && _switchOn; }
        }

        public float EffectiveDemandPowerW
        {
            get
            {
                if (!_isPlaced || !_switchOn)
                {
                    return 0f;
                }
                if (_capacitorCharge < 0.999f || _phase == CationCannonPhase.ChargingFire)
                {
                    return ChargingPowerW;
                }
                return StandbyPowerW;
            }
        }

        /// <summary>
        /// 返回前侧底座电缆吸附基准点（位于 4×6 底座正面 +Z 边缘）。
        /// </summary>
        public Vector3 GetCableBaseWorldPosition()
        {
            return transform.TransformPoint(new Vector3(0f, 0.02f, 4.35f));
        }

        public void OnBlockPlacedInterface()
        {
            ActivateCannon();
        }

        public void OnBlockPlaced()
        {
            ActivateCannon();
        }

        private void ActivateCannon()
        {
            if (_isPlaced)
            {
                return;
            }
            _isPlaced = true;

            if (indicatorRenderer != null)
            {
                _indicatorMat = indicatorRenderer.material;
            }
            if (muzzleGlowRenderer != null)
            {
                _muzzleGlowMat = muzzleGlowRenderer.material;
            }
            if (coilGlowCoreRenderer != null)
            {
                _coilGlowCoreMat = coilGlowCoreRenderer.material;
            }
            if (coilGlowMidRenderer != null)
            {
                _coilGlowMidMat = coilGlowMidRenderer.material;
            }
            if (coilGlowEdgeRenderer != null)
            {
                _coilGlowEdgeMat = coilGlowEdgeRenderer.material;
            }
            if (ionChannelRenderer != null)
            {
                _ionChannelMat = ionChannelRenderer.material;
            }
            if (sideEnergyGrilleRenderer != null)
            {
                _sideEnergyGrilleMat = sideEnergyGrilleRenderer.material;
            }
            if (frontHeatFinRenderers != null && frontHeatFinRenderers.Length > 0)
            {
                _frontHeatFinMats = new Material[frontHeatFinRenderers.Length];
                for (int i = 0; i < frontHeatFinRenderers.Length; i++)
                {
                    if (frontHeatFinRenderers[i] != null)
                    {
                        _frontHeatFinMats[i] = frontHeatFinRenderers[i].material;
                    }
                }
            }
            if (coolantWaterRenderers != null && coolantWaterRenderers.Length > 0)
            {
                _coolantWaterTex = new Texture2D(WaterTexSize, WaterTexSize, TextureFormat.RGBA32, false);
                _coolantWaterTex.wrapModeU = TextureWrapMode.Repeat;
                _coolantWaterTex.wrapModeV = TextureWrapMode.Clamp;
                _coolantWaterTex.filterMode = FilterMode.Bilinear;
                _coolantWaterPixels = new Color32[WaterTexSize * WaterTexSize];

                _coolantWaterMats = new Material[coolantWaterRenderers.Length];
                for (int i = 0; i < coolantWaterRenderers.Length; i++)
                {
                    if (coolantWaterRenderers[i] != null)
                    {
                        Material wm = coolantWaterRenderers[i].material;
                        wm.mainTexture = _coolantWaterTex;
                        wm.color = Color.white;
                        _coolantWaterMats[i] = wm;
                    }
                }
                UpdateCoolantWaterTexture(1.0f, 0.0f, true);
            }
            if (ventGlowRenderers != null && ventGlowRenderers.Length > 0)
            {
                _ventGlowMats = new Material[ventGlowRenderers.Length];
                for (int i = 0; i < ventGlowRenderers.Length; i++)
                {
                    if (ventGlowRenderers[i] != null)
                    {
                        _ventGlowMats[i] = ventGlowRenderers[i].material;
                    }
                }
            }
            if (chargeBarRenderers != null && chargeBarRenderers.Length > 0)
            {
                _chargeBarMats = new Material[chargeBarRenderers.Length];
                for (int i = 0; i < chargeBarRenderers.Length; i++)
                {
                    if (chargeBarRenderers[i] != null)
                    {
                        _chargeBarMats[i] = chargeBarRenderers[i].material;
                    }
                }
            }

            EnsureInteractTriggerLayer();
            if (!ActiveCannons.Contains(this))
            {
                ActiveCannons.Add(this);
            }

            PowerGridManager.RegisterCationCannon(this);
            MachineStateRegistry.Register(this);
            RefreshWaterPipeConnectionAndSupply();
            UpdateVisuals(0f);

            if (IndustrialRaftPlugin.Log != null)
            {
                IndustrialRaftPlugin.Log.LogInfo("[IndustrialRaft] CationCannon placed (4x6x2).");
            }
        }

        private void OnDestroy()
        {
            if (_waterBridgeRoot != null)
            {
                Destroy(_waterBridgeRoot);
                _waterBridgeRoot = null;
            }
            ActiveCannons.Remove(this);
            if (_isPlaced)
            {
                MachineStateRegistry.Unregister(this);
                PowerGridManager.UnregisterCationCannon(this);
            }
        }

        public void SetGridState(bool powered, bool tripped)
        {
            bool changed = (_isPowered != powered) || (_isGridTripped != tripped);
            _isPowered = powered;
            _isGridTripped = tripped;
            if ((!_isPowered || _isGridTripped) && (_phase == CationCannonPhase.Tracking || _phase == CationCannonPhase.ChargingFire))
            {
                _phase = CationCannonPhase.Idle;
            }
            if (changed)
            {
                UpdateVisuals(0f);
            }
        }

        public string GetCompactStatusText()
        {
            if (_isGridTripped) return LocalizationStore.T("hud.cannon.compact_tripped");
            if (!_switchOn) return LocalizationStore.T("hud.cannon.compact_off");
            if (!_isPowered) return LocalizationStore.T("hud.cannon.compact_no_power");
            if (RequiresFreshWater && !HasFreshWaterForShot)
            {
                return _isWaterPipeConnected
                    ? LocalizationStore.T("hud.cannon.compact_no_water")
                    : LocalizationStore.T("hud.cannon.compact_no_pipe");
            }
            if (_phase == CationCannonPhase.Tracking) return LocalizationStore.T("hud.cannon.compact_tracking");
            if (_phase == CationCannonPhase.ChargingFire) return LocalizationStore.T("hud.cannon.compact_firing");
            if (_capacitorCharge < 0.999f)
            {
                return LocalizationStore.T("hud.cannon.compact_charging", _capacitorCharge * 100f);
            }
            if (_hasTargetEntity || _hasTargetPosition)
            {
                return LocalizationStore.T("hud.cannon.compact_ready_tracking");
            }
            return LocalizationStore.T("hud.cannon.compact_ready");
        }

        public string GetStatusLabel()
        {
            if (_isGridTripped)
            {
                return LocalizationStore.T("hud.cannon.status_tripped",
                    _switchOn ? LocalizationStore.T("hud.cannon.state_on") : LocalizationStore.T("hud.cannon.state_off"),
                    _switchOn ? LocalizationStore.T("ctrl.common.power_off") : LocalizationStore.T("ctrl.common.power_on"));
            }
            if (!_switchOn)
            {
                return LocalizationStore.T("hud.cannon.status_off", _capacitorCharge * 100f);
            }
            if (!_isPowered)
            {
                return LocalizationStore.T("hud.cannon.status_no_power", EffectiveDemandPowerW, _capacitorCharge * 100f);
            }
            return LocalizationStore.T(
                "hud.cannon.status_online",
                GetCompactStatusText(), EffectiveDemandPowerW, DirectDamage, SplashDamage);
        }

        /// <summary>
        /// 供雷达终端调用：选定生物目标后立即通知炮塔持续追踪瞄准（不触发开火）。
        /// </summary>
        public bool RequestTrackEntity(uint entityObjectIndex, string label)
        {
            string fb;
            Dictionary<string, string> args = new Dictionary<string, string>(StringComparer.Ordinal);
            args["eid"] = entityObjectIndex.ToString(CultureInfo.InvariantCulture);
            args["lbl"] = label ?? string.Empty;
            return IndustrialNetworkSync.RequestMachineCommand(this, "track_entity", args, out fb);
        }

        /// <summary>
        /// 供雷达终端调用：选定定点坐标后立即通知炮塔持续瞄准该坐标（不触发开火）。
        /// </summary>
        public bool RequestTrackWorldPosition(Vector3 worldPos, string label)
        {
            string fb;
            Vector3 raftLocal = RaftGameFacade.WorldToRaftLocal(worldPos);
            Dictionary<string, string> args = new Dictionary<string, string>(StringComparer.Ordinal);
            args["lx"] = raftLocal.x.ToString("F2", CultureInfo.InvariantCulture);
            args["ly"] = raftLocal.y.ToString("F2", CultureInfo.InvariantCulture);
            args["lz"] = raftLocal.z.ToString("F2", CultureInfo.InvariantCulture);
            args["lbl"] = label ?? LocalizationStore.T("hud.cannon.default_coord");
            return IndustrialNetworkSync.RequestMachineCommand(this, "track_pos", args, out fb);
        }

        /// <summary>
        /// 供雷达终端调用：清除当前持续追踪目标。
        /// </summary>
        public bool RequestClearTrack()
        {
            string fb;
            return IndustrialNetworkSync.RequestMachineCommand(this, "clear_track", null, out fb);
        }

        /// <summary>
        /// 供雷达终端调用：通过房主权威联机信道下达实体锁定打击指令。
        /// </summary>
        public bool RequestFireAtEntity(uint entityObjectIndex, string label, out string feedback)
        {
            Dictionary<string, string> args = new Dictionary<string, string>(StringComparer.Ordinal);
            args["eid"] = entityObjectIndex.ToString(CultureInfo.InvariantCulture);
            args["lbl"] = label ?? string.Empty;
            return IndustrialNetworkSync.RequestMachineCommand(this, "fire_entity", args, out feedback);
        }

        /// <summary>
        /// 供雷达终端调用：通过房主权威联机信道下达定点坐标炮击指令。
        /// </summary>
        public bool RequestFireAtWorldPosition(Vector3 worldPos, string label, out string feedback)
        {
            Vector3 raftLocal = RaftGameFacade.WorldToRaftLocal(worldPos);
            Dictionary<string, string> args = new Dictionary<string, string>(StringComparer.Ordinal);
            args["lx"] = raftLocal.x.ToString("F2", CultureInfo.InvariantCulture);
            args["ly"] = raftLocal.y.ToString("F2", CultureInfo.InvariantCulture);
            args["lz"] = raftLocal.z.ToString("F2", CultureInfo.InvariantCulture);
            args["lbl"] = label ?? LocalizationStore.T("hud.cannon.default_coord");
            return IndustrialNetworkSync.RequestMachineCommand(this, "fire_pos", args, out feedback);
        }

        // =========================================================================
        // IStatefulMachine 实现
        // =========================================================================

        public string MachineTypeId { get { return TypeId; } }
        public Transform MachineTransform { get { return transform; } }

        public void WriteState(Dictionary<string, string> data)
        {
            data["on"] = _switchOn ? "1" : "0";
            data["chg"] = _capacitorCharge.ToString("F3", CultureInfo.InvariantCulture);
            if (RequiresFreshWater)
            {
                data["water"] = StateCodec.FormatFloat(FreshWaterTank.CurrentAmount);
            }
            data["yaw"] = _currentYawDeg.ToString("F1", CultureInfo.InvariantCulture);
            data["pit"] = _currentPitchDeg.ToString("F1", CultureInfo.InvariantCulture);
            data["tmode"] = _hasTargetEntity ? "1" : (_hasTargetPosition ? "2" : "0");
            data["teid"] = _targetEntityObjectIndex.ToString(CultureInfo.InvariantCulture);
            Vector3 trackLocal = RaftGameFacade.WorldToRaftLocal(_targetWorldPos);
            data["tx"] = trackLocal.x.ToString("F2", CultureInfo.InvariantCulture);
            data["ty"] = trackLocal.y.ToString("F2", CultureInfo.InvariantCulture);
            data["tz"] = trackLocal.z.ToString("F2", CultureInfo.InvariantCulture);
            data["cseq"] = _chargeSequence.ToString(CultureInfo.InvariantCulture);
            data["seq"] = _shotSequence.ToString(CultureInfo.InvariantCulture);
            Vector3 lastLocal = RaftGameFacade.WorldToRaftLocal(_lastShotTargetWorld);
            data["sx"] = lastLocal.x.ToString("F2", CultureInfo.InvariantCulture);
            data["sy"] = lastLocal.y.ToString("F2", CultureInfo.InvariantCulture);
            data["sz"] = lastLocal.z.ToString("F2", CultureInfo.InvariantCulture);
        }

        public void ApplyState(Dictionary<string, string> data)
        {
            if (data == null)
            {
                return;
            }
            _switchOn = StateCodec.GetBool(data, "on", _switchOn);
            _capacitorCharge = Mathf.Clamp01(StateCodec.GetFloat(data, "chg", _capacitorCharge));
            if (RequiresFreshWater)
            {
                FreshWaterTank.SetAmount(StateCodec.GetFloat(data, "water", FreshWaterTank.CurrentAmount));
            }

            int tmode = StateCodec.GetInt(data, "tmode", 0);
            if (!RaftGameFacade.IsHost)
            {
                if (tmode == 1)
                {
                    uint incomingEid = (uint)Mathf.Max(0, StateCodec.GetInt(data, "teid", 0));
                    if (!_hasTargetEntity || _targetEntityObjectIndex != incomingEid || _targetEntity == null)
                    {
                        _targetEntityObjectIndex = incomingEid;
                        _targetEntity = FindNetworkEntityByIndex(incomingEid);
                    }
                    _hasTargetEntity = _targetEntity != null && !_targetEntity.IsDead;
                    _hasTargetPosition = false;
                }
                else if (tmode == 2)
                {
                    _hasTargetEntity = false;
                    _targetEntity = null;
                    _targetEntityObjectIndex = 0u;
                    _hasTargetPosition = true;
                    Vector3 trackLocal = new Vector3(
                        StateCodec.GetFloat(data, "tx", 0f),
                        StateCodec.GetFloat(data, "ty", 0f),
                        StateCodec.GetFloat(data, "tz", 0f));
                    _targetWorldPos = RaftGameFacade.RaftLocalToWorld(trackLocal);
                }
                else
                {
                    _hasTargetEntity = false;
                    _hasTargetPosition = false;
                    _targetEntity = null;
                    _targetEntityObjectIndex = 0u;
                }
            }

            float incomingYaw = StateCodec.GetFloat(data, "yaw", _currentYawDeg);
            float incomingPitch = StateCodec.GetFloat(data, "pit", _currentPitchDeg);
            bool clientLocallyTracking = !RaftGameFacade.IsHost && _switchOn && _isPowered && !_isGridTripped && (_hasTargetEntity || _hasTargetPosition);
            if (!clientLocallyTracking || Mathf.Abs(Mathf.DeltaAngle(_currentYawDeg, incomingYaw)) > 12f)
            {
                _currentYawDeg = incomingYaw;
            }
            if (!clientLocallyTracking || Mathf.Abs(_currentPitchDeg - incomingPitch) > 8f)
            {
                _currentPitchDeg = incomingPitch;
            }

            int incomingChargeSeq = StateCodec.GetInt(data, "cseq", _chargeSequence);
            if (!RaftGameFacade.IsHost && incomingChargeSeq > _chargeSequence)
            {
                _chargeSequence = incomingChargeSeq;
                CationImpactFrameOverlay.PlayTearSfxAtWorldPos(GetMuzzleWorldPosition());
            }

            int incomingSeq = StateCodec.GetInt(data, "seq", _shotSequence);
            if (!RaftGameFacade.IsHost && incomingSeq > _shotSequence)
            {
                _shotSequence = incomingSeq;
                Vector3 localTarget = new Vector3(
                    StateCodec.GetFloat(data, "sx", 0f),
                    StateCodec.GetFloat(data, "sy", 0f),
                    StateCodec.GetFloat(data, "sz", 0f));
                _lastShotTargetWorld = RaftGameFacade.RaftLocalToWorld(localTarget);
                SpawnCationBeamVfx(GetMuzzleWorldPosition(), _lastShotTargetWorld);
                _recoilOffset = 0.65f;
            }

            UpdateVisuals(0f);
        }

        public bool ExecuteHostCommand(string command, Dictionary<string, string> args, out string feedback)
        {
            feedback = string.Empty;
            if (command == "toggle")
            {
                _switchOn = !_switchOn;
                if (!_switchOn)
                {
                    _phase = CationCannonPhase.Idle;
                }
                PowerGridManager.RecalculatePowerGrid(0f);
                UpdateVisuals(0f);
                feedback = _switchOn
                    ? LocalizationStore.T("hud.cannon.turned_on")
                    : LocalizationStore.T("hud.cannon.turned_off");
                return true;
            }

            if (command == "add_water")
            {
                if (!RequiresFreshWater)
                {
                    return false;
                }
                float amt = StateCodec.GetFloat(args, "amt", 10f);
                float added = FreshWaterTank.TryAdd(FluidKind.FreshWater, amt);
                if (added <= 0.001f)
                {
                    feedback = LocalizationStore.T("hud.fluid.tank_full");
                    return false;
                }
                UpdateVisuals(0f);
                feedback = LocalizationStore.T("hud.fluid.poured", Mathf.RoundToInt(FreshWaterTank.FillRatio * 100f));
                return true;
            }

            if (command == "clear_track")
            {
                if (_phase == CationCannonPhase.Idle)
                {
                    _hasTargetEntity = false;
                    _hasTargetPosition = false;
                    _targetEntityObjectIndex = 0u;
                    _targetEntity = null;
                    _targetLabel = string.Empty;
                    IndustrialNetworkSync.BroadcastMachineState(this);
                }
                return true;
            }

            if (command == "track_entity" && args != null)
            {
                if (!_isPlaced || _phase != CationCannonPhase.Idle)
                {
                    return false;
                }
                uint eid = (uint)Mathf.Max(0, StateCodec.GetInt(args, "eid", 0));
                Network_Entity target = FindNetworkEntityByIndex(eid);
                if (target == null || target.IsDead)
                {
                    return false;
                }

                _hasTargetEntity = true;
                _hasTargetPosition = false;
                _targetEntityObjectIndex = eid;
                _targetEntity = target;
                _targetWorldPos = target.transform.position + Vector3.up * 0.6f;
                string bioLbl;
                _targetLabel = (args.TryGetValue("lbl", out bioLbl) && !string.IsNullOrEmpty(bioLbl)) ? bioLbl : LocalizationStore.T("hud.cannon.default_bio");
                IndustrialNetworkSync.BroadcastMachineState(this);
                return true;
            }

            if (command == "track_pos" && args != null)
            {
                if (!_isPlaced || _phase != CationCannonPhase.Idle)
                {
                    return false;
                }
                Vector3 localPos = new Vector3(
                    StateCodec.GetFloat(args, "lx", 0f),
                    StateCodec.GetFloat(args, "ly", 0f),
                    StateCodec.GetFloat(args, "lz", 0f));
                _hasTargetEntity = false;
                _hasTargetPosition = true;
                _targetEntityObjectIndex = 0u;
                _targetEntity = null;
                _targetWorldPos = RaftGameFacade.RaftLocalToWorld(localPos);
                string posLbl;
                _targetLabel = (args.TryGetValue("lbl", out posLbl) && !string.IsNullOrEmpty(posLbl)) ? posLbl : LocalizationStore.T("hud.cannon.default_coord");
                IndustrialNetworkSync.BroadcastMachineState(this);
                return true;
            }

            if (command == "fire_entity" && args != null)
            {
                if (!CanAcceptFireOrder(out feedback))
                {
                    return false;
                }

                uint eid = (uint)Mathf.Max(0, StateCodec.GetInt(args, "eid", 0));
                Network_Entity target = FindNetworkEntityByIndex(eid);
                if (target == null || target.IsDead)
                {
                    feedback = LocalizationStore.T("hud.cannon.fire_target_dead");
                    return false;
                }

                float dist = Vector3.Distance(transform.position, target.transform.position);
                if (dist > MaxRangeMeters + 25f)
                {
                    feedback = LocalizationStore.T("hud.cannon.fire_out_of_range", dist, MaxRangeMeters);
                    return false;
                }

                _hasTargetEntity = true;
                _hasTargetPosition = false;
                _targetEntityObjectIndex = eid;
                _targetEntity = target;
                _targetWorldPos = target.transform.position + Vector3.up * 0.6f;
                string bioLbl;
                _targetLabel = (args.TryGetValue("lbl", out bioLbl) && !string.IsNullOrEmpty(bioLbl)) ? bioLbl : LocalizationStore.T("hud.cannon.default_bio");
                _phase = CationCannonPhase.Tracking;
                _phaseTimer = 0f;
                IndustrialNetworkSync.BroadcastMachineState(this);
                feedback = LocalizationStore.T("hud.cannon.fire_locked_bio", _targetLabel, dist);
                return true;
            }

            if (command == "fire_pos" && args != null)
            {
                if (!CanAcceptFireOrder(out feedback))
                {
                    return false;
                }

                Vector3 localPos = new Vector3(
                    StateCodec.GetFloat(args, "lx", 0f),
                    StateCodec.GetFloat(args, "ly", 0f),
                    StateCodec.GetFloat(args, "lz", 0f));
                Vector3 worldPos = RaftGameFacade.RaftLocalToWorld(localPos);
                float dist = Vector3.Distance(transform.position, worldPos);
                if (dist > MaxRangeMeters + 25f)
                {
                    feedback = LocalizationStore.T("hud.cannon.fire_coord_out_of_range", dist, MaxRangeMeters);
                    return false;
                }

                _hasTargetEntity = false;
                _hasTargetPosition = true;
                _targetEntityObjectIndex = 0u;
                _targetEntity = null;
                _targetWorldPos = worldPos;
                string posLbl;
                _targetLabel = (args.TryGetValue("lbl", out posLbl) && !string.IsNullOrEmpty(posLbl)) ? posLbl : LocalizationStore.T("hud.cannon.default_coord");
                _phase = CationCannonPhase.Tracking;
                _phaseTimer = 0f;
                IndustrialNetworkSync.BroadcastMachineState(this);
                feedback = LocalizationStore.T("hud.cannon.fire_locked_coord", _targetLabel, dist);
                return true;
            }

            return false;
        }

        private bool CanAcceptFireOrder(out string reason)
        {
            if (!_isPlaced)
            {
                reason = LocalizationStore.T("hud.cannon.err_not_placed");
                return false;
            }
            if (_isGridTripped)
            {
                reason = LocalizationStore.T("hud.cannon.err_tripped");
                return false;
            }
            if (!_switchOn)
            {
                reason = LocalizationStore.T("hud.cannon.err_off");
                return false;
            }
            if (!_isPowered)
            {
                reason = LocalizationStore.T("hud.cannon.err_no_power");
                return false;
            }
            if (_phase != CationCannonPhase.Idle)
            {
                reason = LocalizationStore.T("hud.cannon.err_busy");
                return false;
            }
            if (_capacitorCharge < 0.999f)
            {
                reason = LocalizationStore.T("hud.cannon.err_charging", _capacitorCharge * 100f);
                return false;
            }
            if (RequiresFreshWater && !HasFreshWaterForShot)
            {
                reason = _isWaterPipeConnected
                    ? LocalizationStore.T("hud.cannon.err_no_water")
                    : LocalizationStore.T("hud.cannon.err_no_pipe");
                return false;
            }
            reason = string.Empty;
            return true;
        }

        private static Network_Entity FindNetworkEntityByIndex(uint entityObjectIndex)
        {
            if (entityObjectIndex == 0u)
            {
                return null;
            }
            try
            {
                Network_Entity byId = NetworkIDManager.GetNetworkIDFromObjectIndex<Network_Entity>(entityObjectIndex);
                if (byId != null)
                {
                    return byId;
                }
            }
            catch
            {
            }

            Network_Entity[] all = UnityEngine.Object.FindObjectsOfType<Network_Entity>();
            if (all != null)
            {
                for (int i = 0; i < all.Length; i++)
                {
                    if (all[i] != null && all[i].ObjectIndex == entityObjectIndex)
                    {
                        return all[i];
                    }
                }
            }
            return null;
        }

        private void EnsureInteractTriggerLayer()
        {
            if (interactTriggerObject == null)
            {
                return;
            }
            int rayLayer = RaftGameFacade.InteractLayer;
            if (rayLayer >= 0)
            {
                interactTriggerObject.layer = rayLayer;
            }
            interactTriggerObject.SetActive(true);
        }

        private void Update()
        {
            if (!_isPlaced)
            {
                return;
            }

            float dt = Time.deltaTime;
            if (_feedbackTimer > 0f)
            {
                _feedbackTimer -= dt;
                if (_feedbackTimer <= 0f)
                {
                    _feedbackMessage = null;
                }
            }

            // 1. 电网充能逻辑（房主推进权威充能，客机平滑预测并由周期快照收敛）
            float chargeDur = ChargeDurationSeconds;
            if (_switchOn && _isPowered && !_isGridTripped && _phase == CationCannonPhase.Idle && _capacitorCharge < 1f && chargeDur > 0.001f)
            {
                _capacitorCharge = Mathf.Min(1f, _capacitorCharge + dt / chargeDur);
            }

            if (RequiresFreshWater)
            {
                _pipeDrawTimer += dt;
                if (_pipeDrawTimer >= 0.5f)
                {
                    _pipeDrawTimer = 0f;
                    RefreshWaterPipeConnectionAndSupply();
                }
            }

            // 2. 重型舰炮持续伺服追踪（开机且供电正常时，选定目标后立即带惯性平滑追踪；断电或无目标时自然减速停稳）
            float yawErr = 999f;
            float pitchErr = 999f;
            bool hasActiveTrack = UpdateHeavyTurretTracking(dt, out yawErr, out pitchErr);

            // 3. 房主权威火控发射状态机
            if (RaftGameFacade.IsHost && _phase != CationCannonPhase.Idle)
            {
                TickFireControlHost(dt, hasActiveTrack, yawErr, pitchErr);
            }

            if (_recoilOffset > 0f)
            {
                _recoilOffset = Mathf.MoveTowards(_recoilOffset, 0f, dt * 1.4f);
            }

            UpdateVisuals(dt);
        }

        private static bool IsPipeAtInletLocal(Vector3 localPos)
        {
            return WaterInletGeometry.IsPipeAtCationCannonInlet(localPos.x, localPos.y, localPos.z);
        }

        private void RefreshWaterPipeConnectionAndSupply()
        {
            if (!_isPlaced || !RequiresFreshWater)
            {
                _isWaterPipeConnected = false;
                _hasWaterPipeSource = false;
                UpdateWaterPipeBridgeVisual(false, Vector3.zero);
                return;
            }

            Pipe connectedPipe;
            PipeGroup connectedGroup;
            bool hasSource;
            bool found = VanillaFluidSupplyAdapter.FindConnectedWaterPipeAtInlet(
                transform,
                WaterInletLocalPos,
                IsPipeAtInletLocal,
                out connectedPipe,
                out connectedGroup,
                out hasSource);

            _isWaterPipeConnected = found;
            _hasWaterPipeSource = hasSource;

            if (found && connectedPipe != null)
            {
                Vector3 pipeLocal = transform.InverseTransformPoint(connectedPipe.transform.position);
                UpdateWaterPipeBridgeVisual(true, pipeLocal);

                if (RaftGameFacade.IsHost && !FreshWaterTank.IsFull && connectedGroup != null)
                {
                    float drawn = VanillaFluidSupplyAdapter.TryDrawFromPipeGroup(
                        connectedGroup, FreshWaterTank.RemainingSpace);
                    if (drawn > 0.01f)
                    {
                        FreshWaterTank.TryAdd(FluidKind.FreshWater, drawn);
                        IndustrialNetworkSync.BroadcastMachineState(this);
                    }
                }
            }
            else
            {
                UpdateWaterPipeBridgeVisual(false, Vector3.zero);
            }
        }

        private void UpdateWaterPipeBridgeVisual(bool connected, Vector3 pipeLocalPos)
        {
            if (!connected)
            {
                if (_waterBridgeRoot != null && _waterBridgeRoot.activeSelf)
                {
                    _waterBridgeRoot.SetActive(false);
                }
                _hasBridgePipePos = false;
                return;
            }

            if (_waterBridgeBlueMat == null)
            {
                _waterBridgeBlueMat = ProceduralAssetFactory.CreateSolidMaterial(
                    "IR_Cannon_WaterBridgeBlue",
                    new Color(0.12f, 0.48f, 0.76f, 1f),
                    0.22f,
                    0.58f,
                    Color.black);
            }
            if (_waterBridgeBrassMat == null)
            {
                _waterBridgeBrassMat = ProceduralAssetFactory.CreateSolidMaterial(
                    "IR_Cannon_WaterBridgeBrass",
                    new Color(0.78f, 0.44f, 0.18f, 1f),
                    0.85f,
                    0.68f,
                    Color.black);
            }

            if (_waterBridgeBlueMat != null && _waterBridgeBlueMat.HasProperty("_EmissionColor"))
            {
                if (_hasWaterPipeSource)
                {
                    _waterBridgeBlueMat.EnableKeyword("_EMISSION");
                    _waterBridgeBlueMat.SetColor("_EmissionColor", new Color(0.03f, 0.16f, 0.24f, 1f));
                }
                else
                {
                    _waterBridgeBlueMat.SetColor("_EmissionColor", Color.black);
                }
            }

            if (_waterBridgeRoot != null && _hasBridgePipePos
                && (_lastBridgePipeLocalPos - pipeLocalPos).sqrMagnitude < 0.0004f)
            {
                if (!_waterBridgeRoot.activeSelf)
                {
                    _waterBridgeRoot.SetActive(true);
                }
                return;
            }

            if (_waterBridgeRoot != null)
            {
                Destroy(_waterBridgeRoot);
            }

            _waterBridgeRoot = new GameObject("WaterInletPipeBridge");
            _waterBridgeRoot.transform.SetParent(transform, false);
            _waterBridgeRoot.transform.localPosition = Vector3.zero;
            _waterBridgeRoot.transform.localRotation = Quaternion.identity;

            Vector3 p0 = WaterInletLocalPos;
            float zRun = Mathf.Min(pipeLocalPos.z, -4.82f);
            float yDrop = Mathf.Clamp(pipeLocalPos.y + 0.14f, 0.10f, 0.85f);
            Vector3 p1 = new Vector3(p0.x, p0.y, zRun);
            Vector3 p2 = new Vector3(pipeLocalPos.x, p0.y, zRun);
            Vector3 p3 = new Vector3(pipeLocalPos.x, yDrop, pipeLocalPos.z);

            AddBridgeCylinder(_waterBridgeRoot.transform, "StubOut", p0, p1, 0.068f, _waterBridgeBlueMat);
            AddBridgeSphere(_waterBridgeRoot.transform, "Elbow1", p1, 0.088f, _waterBridgeBlueMat);
            if ((p2 - p1).sqrMagnitude > 0.0004f)
            {
                AddBridgeCylinder(_waterBridgeRoot.transform, "RunX", p1, p2, 0.068f, _waterBridgeBlueMat);
                AddBridgeSphere(_waterBridgeRoot.transform, "Elbow2", p2, 0.088f, _waterBridgeBlueMat);
            }
            AddBridgeCylinder(_waterBridgeRoot.transform, "DropPipe", p2, p3, 0.068f, _waterBridgeBlueMat);

            // 两端黄铜活接头法兰（紧贴炮体后方法兰与原版蓝色水管顶部）
            AddBridgeCylinder(_waterBridgeRoot.transform, "UnionInlet", p0, p0 + Vector3.back * 0.08f, 0.096f, _waterBridgeBrassMat);
            AddBridgeCylinder(_waterBridgeRoot.transform, "UnionPipe", p3 + Vector3.up * 0.07f, p3 - Vector3.up * 0.02f, 0.096f, _waterBridgeBrassMat);

            _lastBridgePipeLocalPos = pipeLocalPos;
            _hasBridgePipePos = true;
        }

        private static void AddBridgeCylinder(Transform parent, string name, Vector3 pA, Vector3 pB, float radius, Material mat)
        {
            Vector3 diff = pB - pA;
            float len = diff.magnitude;
            if (len < 0.002f)
            {
                return;
            }
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = (pA + pB) * 0.5f;
            go.transform.localRotation = Quaternion.FromToRotation(Vector3.up, diff / len);
            go.transform.localScale = new Vector3(radius * 2f, len * 0.5f, radius * 2f);
            Collider col = go.GetComponent<Collider>();
            if (col != null)
            {
                Destroy(col);
            }
            Renderer rend = go.GetComponent<Renderer>();
            if (rend != null && mat != null)
            {
                rend.sharedMaterial = mat;
            }
        }

        private static void AddBridgeSphere(Transform parent, string name, Vector3 center, float radius, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = center;
            go.transform.localScale = Vector3.one * (radius * 2f);
            Collider col = go.GetComponent<Collider>();
            if (col != null)
            {
                Destroy(col);
            }
            Renderer rend = go.GetComponent<Renderer>();
            if (rend != null && mat != null)
            {
                rend.sharedMaterial = mat;
            }
        }

        private static float StepHeavyAxis(
            float currentAngle,
            float targetAngle,
            bool wrapAngle,
            ref float velocity,
            float maxSpeed,
            float accel,
            float decel,
            float dt)
        {
            float err = wrapAngle ? Mathf.DeltaAngle(currentAngle, targetAngle) : (targetAngle - currentAngle);
            float absErr = Mathf.Abs(err);
            if (absErr < 0.06f && Mathf.Abs(velocity) < 0.4f)
            {
                velocity = 0f;
                return targetAngle;
            }

            // 运动学制动曲线：根据剩余角度计算最大允许收敛角速度，避免过冲并呈现重型炮塔启停惯性
            float desiredSpeed = Mathf.Sign(err) * Mathf.Min(maxSpeed, Mathf.Sqrt(2f * decel * absErr));
            bool accelerating = (velocity * desiredSpeed >= 0f) && (Mathf.Abs(desiredSpeed) > Mathf.Abs(velocity));
            float rate = accelerating ? accel : decel;
            velocity = Mathf.MoveTowards(velocity, desiredSpeed, rate * dt);

            float step = velocity * dt;
            if (Mathf.Abs(step) >= absErr && (step * err > 0f) && absErr < 1.5f)
            {
                velocity = 0f;
                return targetAngle;
            }

            float next = currentAngle + step;
            return wrapAngle ? Mathf.Repeat(next + 180f, 360f) - 180f : next;
        }

        private bool UpdateHeavyTurretTracking(float dt, out float yawErr, out float pitchErr)
        {
            yawErr = 999f;
            pitchErr = 999f;

            if (_hasTargetEntity)
            {
                if (_targetEntity == null || _targetEntity.IsDead)
                {
                    _hasTargetEntity = false;
                    _targetEntity = null;
                    _targetEntityObjectIndex = 0u;
                    _targetLabel = string.Empty;
                }
                else
                {
                    _targetWorldPos = _targetEntity.transform.position + Vector3.up * 0.6f;
                }
            }

            bool canSlew = _switchOn && _isPowered && !_isGridTripped && (_hasTargetEntity || _hasTargetPosition);
            if (!canSlew)
            {
                // 断电、关机或取消锁定时按惯性平稳刹停，不瞬间卡死
                _yawVelocityDeg = Mathf.MoveTowards(_yawVelocityDeg, 0f, YawDecelDegPerSecSq * dt);
                _pitchVelocityDeg = Mathf.MoveTowards(_pitchVelocityDeg, 0f, PitchDecelDegPerSecSq * dt);
                _currentYawDeg = Mathf.Repeat(_currentYawDeg + _yawVelocityDeg * dt + 180f, 360f) - 180f;
                _currentPitchDeg = Mathf.Clamp(_currentPitchDeg + _pitchVelocityDeg * dt, -12f, 65f);
                return false;
            }

            Vector3 aimOrigin = barrelPitchPivot != null ? barrelPitchPivot.position : (transform.position + Vector3.up * 2.8f);
            Vector3 toTargetWorld = _targetWorldPos - aimOrigin;
            Vector3 toTargetLocal = transform.InverseTransformDirection(toTargetWorld);

            float desiredYaw = Mathf.Atan2(toTargetLocal.x, toTargetLocal.z) * Mathf.Rad2Deg;
            float horizDist = Mathf.Sqrt(toTargetLocal.x * toTargetLocal.x + toTargetLocal.z * toTargetLocal.z);
            float desiredPitch = Mathf.Clamp(Mathf.Atan2(toTargetLocal.y, Mathf.Max(0.1f, horizDist)) * Mathf.Rad2Deg, -12f, 65f);

            _currentYawDeg = StepHeavyAxis(
                _currentYawDeg, desiredYaw, true, ref _yawVelocityDeg,
                MaxYawSpeedDegPerSec, YawAccelDegPerSecSq, YawDecelDegPerSecSq, dt);
            _currentPitchDeg = Mathf.Clamp(
                StepHeavyAxis(
                    _currentPitchDeg, desiredPitch, false, ref _pitchVelocityDeg,
                    MaxPitchSpeedDegPerSec, PitchAccelDegPerSecSq, PitchDecelDegPerSecSq, dt),
                -12f, 65f);

            yawErr = Mathf.Abs(Mathf.DeltaAngle(_currentYawDeg, desiredYaw));
            pitchErr = Mathf.Abs(_currentPitchDeg - desiredPitch);
            return true;
        }

        private void TickFireControlHost(float dt, bool hasActiveTrack, float yawErr, float pitchErr)
        {
            _phaseTimer += dt;

            if (!hasActiveTrack && _phase != CationCannonPhase.Cooldown)
            {
                _phase = CationCannonPhase.Idle;
                return;
            }

            if (_phase == CationCannonPhase.Tracking)
            {
                if ((yawErr < 1.5f && pitchErr < 1.5f) || _phaseTimer >= MaxFireAimTimeoutSeconds)
                {
                    _phase = CationCannonPhase.ChargingFire;
                    _phaseTimer = 0f;
                    _chargeSequence++;
                    CationImpactFrameOverlay.PlayTearSfxAtWorldPos(GetMuzzleWorldPosition());
                    IndustrialNetworkSync.BroadcastMachineState(this);
                }
            }
            else if (_phase == CationCannonPhase.ChargingFire)
            {
                if (_phaseTimer >= 0.52f)
                {
                    if (RequiresFreshWater)
                    {
                        FreshWaterTank.TryConsume(FreshWaterPerShot);
                    }
                    ExecuteCationStrikeHost();
                    _capacitorCharge = 0f;
                    _phase = CationCannonPhase.Cooldown;
                    _phaseTimer = 0f;
                }
            }
            else if (_phase == CationCannonPhase.Cooldown)
            {
                if (_phaseTimer >= 0.8f)
                {
                    _phase = CationCannonPhase.Idle;
                    // 若目标已阵亡则自动解除锁定；若目标仍存活或为定点坐标，则保持持续追踪等待下一次发射
                    if (_hasTargetEntity && (_targetEntity == null || _targetEntity.IsDead))
                    {
                        _hasTargetEntity = false;
                        _targetEntity = null;
                        _targetEntityObjectIndex = 0u;
                        _targetLabel = string.Empty;
                        IndustrialNetworkSync.BroadcastMachineState(this);
                    }
                }
            }
        }

        private void ExecuteCationStrikeHost()
        {
            Vector3 muzzlePos = GetMuzzleWorldPosition();
            Vector3 impactPos = _targetWorldPos;

            // 若为实体追踪，确保命中当前实体位置
            if (_hasTargetEntity && _targetEntity != null && !_targetEntity.IsDead)
            {
                impactPos = _targetEntity.transform.position + Vector3.up * 0.6f;
            }

            _shotSequence++;
            _lastShotTargetWorld = impactPos;
            _recoilOffset = 0.72f;

            SpawnCationBeamVfx(muzzlePos, impactPos);
            ApplyCationDamageHost(impactPos);

            // 立即向所有客机同步本次开火状态与视觉序列
            IndustrialNetworkSync.BroadcastMachineState(this);
        }

        private void ApplyCationDamageHost(Vector3 impactPos)
        {
            Network_Host host = ComponentManager<Network_Host>.Value;
            Vector3 muzzlePos = GetMuzzleWorldPosition();
            Vector3 hitNormal = (muzzlePos - impactPos).sqrMagnitude > 0.001f
                ? (muzzlePos - impactPos).normalized
                : Vector3.up;

            HashSet<Network_Entity> damaged = new HashSet<Network_Entity>();

            // 1. 主目标 500 点高额直接伤害
            if (_hasTargetEntity && _targetEntity != null && !_targetEntity.IsDead && _targetEntity.entityType != EntityType.Player)
            {
                damaged.Add(_targetEntity);
                DealSyncedDamage(host, _targetEntity, DirectDamage, impactPos, hitNormal);
            }

            // 2. 落点半径 12m 内等离子溅射 220 点范围伤害（自动跳过玩家）
            Network_Entity[] allEntities = UnityEngine.Object.FindObjectsOfType<Network_Entity>();
            if (allEntities != null)
            {
                for (int i = 0; i < allEntities.Length; i++)
                {
                    Network_Entity ent = allEntities[i];
                    if (ent == null || ent.IsDead || ent.entityType == EntityType.Player || damaged.Contains(ent))
                    {
                        continue;
                    }
                    float dist = Vector3.Distance(ent.transform.position, impactPos);
                    if (dist <= SplashRadiusMeters)
                    {
                        damaged.Add(ent);
                        DealSyncedDamage(host, ent, SplashDamage, ent.transform.position + Vector3.up * 0.5f, hitNormal);
                    }
                }
            }

            if (IndustrialRaftPlugin.Log != null)
            {
                IndustrialRaftPlugin.Log.LogInfo(string.Format(
                    "[IndustrialRaft] CationCannon fired at '{0}' ({1}), hit {2} entity(s).",
                    _targetLabel, impactPos, damaged.Count));
            }
        }

        private static void DealSyncedDamage(Network_Host host, Network_Entity entity, float damage, Vector3 hitPoint, Vector3 hitNormal)
        {
            if (entity == null || entity.IsDead)
            {
                return;
            }
            if (host != null)
            {
                host.DamageEntity(entity, entity.transform, damage, hitPoint, hitNormal, EntityType.Player, null);
            }
            else
            {
                entity.Damage(damage, hitPoint, hitNormal, EntityType.Player, true, null);
            }
        }

        private Vector3 GetMuzzleWorldPosition()
        {
            if (muzzlePoint != null)
            {
                return muzzlePoint.position;
            }
            return transform.position + Vector3.up * 3.0f + transform.forward * 3.8f;
        }

        private void SpawnCationBeamVfx(Vector3 startPos, Vector3 endPos)
        {
            // 射击完成后先等待一段时间（热量传导蓄热），再展开 3 瓣装甲散热盖板并喷出高压冷却蒸汽
            _ventDelayTimer = VentStartDelay;
            _ventSteamTimer = 0f;

            GameObject vfxObj = new GameObject("IR_CationBeamVfx");
            CationBeamVfx fx = vfxObj.AddComponent<CationBeamVfx>();
            fx.Initialize(startPos, endPos);
        }

        private void UpdateCoolantWaterTexture(float fillLevel, float boilAmount, bool force)
        {
            if (_coolantWaterTex == null || _coolantWaterPixels == null)
            {
                return;
            }
            if (!force && fillLevel <= 0.002f && _lastWaterFill <= 0.002f)
            {
                return;
            }
            _lastWaterFill = fillLevel;
            _lastWaterBoil = boilAmount;

            float t = Time.time;
            float invSize = 1f / (WaterTexSize - 1);
            float bubbleCount = boilAmount > 0.3f ? BubbleSeedsU.Length : 5;
            float bubbleSpeedMul = Mathf.Lerp(0.28f, 2.4f, boilAmount);
            float waveAmp = Mathf.Lerp(0.008f, 0.048f, boilAmount);
            float foamWidth = Mathf.Lerp(0.032f, 0.095f, boilAmount);

            if (fillLevel <= 0.002f)
            {
                Color32 clear = new Color32(0, 0, 0, 0);
                for (int i = 0; i < _coolantWaterPixels.Length; i++)
                {
                    _coolantWaterPixels[i] = clear;
                }
                _coolantWaterTex.SetPixels32(_coolantWaterPixels);
                _coolantWaterTex.Apply(false);
                return;
            }

            for (int y = 0; y < WaterTexSize; y++)
            {
                float v = y * invSize;
                for (int x = 0; x < WaterTexSize; x++)
                {
                    float u = x * invSize;
                    float wave = waveAmp * (
                        Mathf.Sin((u * 6.283185f * 2f) + t * Mathf.Lerp(2.2f, 11f, boilAmount))
                        + 0.45f * Mathf.Cos((u * 6.283185f * 3f) - t * Mathf.Lerp(1.6f, 8.5f, boilAmount)));
                    float surfaceV = fillLevel + wave;

                    int idx = y * WaterTexSize + x;
                    if (v > surfaceV)
                    {
                        _coolantWaterPixels[idx] = new Color32(0, 0, 0, 0);
                        continue;
                    }

                    // 水体基础清澈渐变（底部稍深水蓝，顶部略亮青蓝）
                    float depth = Mathf.Clamp01(v / Mathf.Max(0.05f, surfaceV));
                    float caustic = 0.5f + 0.5f * Mathf.Sin(u * 18.85f + v * 12.56f - t * 2.8f) * Mathf.Cos(u * 12.56f - v * 9.42f + t * 2.0f);
                    float r = Mathf.Lerp(0.06f, 0.16f, depth) + caustic * 0.05f;
                    float g = Mathf.Lerp(0.46f, 0.76f, depth) + caustic * 0.07f;
                    float b = Mathf.Lerp(0.78f, 0.96f, depth) + caustic * 0.06f;
                    float a = Mathf.Lerp(0.68f, 0.54f, depth);

                    // 液面弯月面与沸腾白沫
                    float distToSurface = surfaceV - v;
                    if (distToSurface < foamWidth)
                    {
                        float foamT = 1f - distToSurface / foamWidth;
                        float foamMix = foamT * foamT * Mathf.Lerp(0.68f, 0.96f, boilAmount);
                        r = Mathf.Lerp(r, 0.92f, foamMix);
                        g = Mathf.Lerp(g, 0.98f, foamMix);
                        b = Mathf.Lerp(b, 1.00f, foamMix);
                        a = Mathf.Lerp(a, 0.88f, foamMix);
                    }

                    // 沸腾上升气泡
                    for (int bi = 0; bi < bubbleCount; bi++)
                    {
                        float bu = BubbleSeedsU[bi] + 0.028f * Mathf.Sin(t * 4.5f + bi * 1.7f);
                        float bv = Mathf.Repeat(BubbleSeedsPhase[bi] + t * BubbleSeedsSpeed[bi] * bubbleSpeedMul, Mathf.Max(0.12f, surfaceV));
                        float du = Mathf.Abs(u - bu);
                        if (du > 0.5f) du = 1f - du;
                        float dv = v - bv;
                        float dist2 = du * du + dv * dv;
                        float rad = boilAmount > 0.3f ? 0.042f : 0.024f;
                        if (dist2 < rad * rad)
                        {
                            float bt = 1f - Mathf.Sqrt(dist2) / rad;
                            r = Mathf.Lerp(r, 0.96f, bt * 0.9f);
                            g = Mathf.Lerp(g, 0.99f, bt * 0.9f);
                            b = Mathf.Lerp(b, 1.00f, bt * 0.9f);
                            a = Mathf.Max(a, 0.82f);
                        }
                    }

                    _coolantWaterPixels[idx] = new Color32(
                        (byte)Mathf.Clamp(r * 255f, 0f, 255f),
                        (byte)Mathf.Clamp(g * 255f, 0f, 255f),
                        (byte)Mathf.Clamp(b * 255f, 0f, 255f),
                        (byte)Mathf.Clamp(a * 255f, 0f, 255f));
                }
            }

            _coolantWaterTex.SetPixels32(_coolantWaterPixels);
            _coolantWaterTex.Apply(false);
        }

        private static void ApplyVentFlapOpening(Transform flapPivot, float rollDeg, float openAmount)
        {
            if (flapPivot == null)
            {
                return;
            }
            float smooth = openAmount * openAmount * (3f - 2f * openAmount);
            flapPivot.localRotation = Quaternion.Euler(0f, 0f, rollDeg) * Quaternion.Euler(-48f * smooth, 0f, 0f);
        }

        private void UpdateVisuals(float dt)
        {
            if (turretYawPivot != null)
            {
                turretYawPivot.localRotation = Quaternion.Euler(0f, _currentYawDeg, 0f);
            }

            if (barrelPitchPivot != null)
            {
                barrelPitchPivot.localRotation = Quaternion.Euler(-_currentPitchDeg, 0f, 0f);
                Vector3 basePos = new Vector3(0f, 1.35f, 0.25f);
                barrelPitchPivot.localPosition = basePos - barrelPitchPivot.localRotation * Vector3.forward * _recoilOffset;
            }

            // 炮管保持闭合固定；射击完成后延迟 VentStartDelay 秒，再翻开三片装甲散热盖板（48°）并喷出高压冷却蒸汽
            if (_ventDelayTimer > 0f && dt > 0f)
            {
                _ventDelayTimer = Mathf.Max(0f, _ventDelayTimer - dt);
                if (_ventDelayTimer <= 0f)
                {
                    _ventSteamTimer = VentSteamDuration;
                }
            }
            else if (_ventSteamTimer > 0f && dt > 0f)
            {
                _ventSteamTimer = Mathf.Max(0f, _ventSteamTimer - dt);
            }
            float targetOpen = (_ventSteamTimer > 0.35f) ? 1f : 0f;
            float openSpeed = targetOpen > _ventOpenAmount ? 4.2f : 1.8f;
            _ventOpenAmount = dt > 0f
                ? Mathf.MoveTowards(_ventOpenAmount, targetOpen, dt * openSpeed)
                : targetOpen;

            ApplyVentFlapOpening(shroudTopPivot, 0f, _ventOpenAmount);
            ApplyVentFlapOpening(shroudBotLeftPivot, 120f, _ventOpenAmount);
            ApplyVentFlapOpening(shroudBotRightPivot, -120f, _ventOpenAmount);

            bool emittingSteam = _isPlaced && _ventSteamTimer > 0.15f && _ventOpenAmount > 0.25f;
            if (ventSteamSystems != null)
            {
                for (int i = 0; i < ventSteamSystems.Length; i++)
                {
                    ParticleSystem ps = ventSteamSystems[i];
                    if (ps == null) continue;
                    var emission = ps.emission;
                    emission.enabled = emittingSteam;
                    if (emittingSteam)
                    {
                        float intensity = Mathf.Clamp01(_ventSteamTimer / (VentSteamDuration * 0.75f));
                        emission.rateOverTime = 26f * intensity + 6f;
                        if (!ps.isPlaying)
                        {
                            ps.Play();
                        }
                    }
                    else if (ps.isPlaying && ps.particleCount == 0)
                    {
                        ps.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                    }
                }
            }

            // 内部串联电磁加速线圈 & 中央等离子导轨通道发光
            float coreIntensity = 0.08f;
            if (_phase == CationCannonPhase.ChargingFire)
            {
                coreIntensity = 2.8f + 0.6f * Mathf.Sin(Time.time * 28f);
            }
            else if (_ventSteamTimer > 0f)
            {
                coreIntensity = 1.4f * Mathf.Clamp01(_ventSteamTimer / VentSteamDuration) + 0.35f;
            }
            else if (IsReadyToFire)
            {
                coreIntensity = 0.95f + 0.20f * Mathf.Sin(Time.time * 4.0f);
            }
            else if (_switchOn && _isPowered)
            {
                coreIntensity = 0.18f + 0.65f * _capacitorCharge;
            }

            // 3 级渐变发光电磁加速线圈：中心亮白金 -> 中层炽橙 -> 边缘暗红（告别纯色平涂）
            if (_coilGlowCoreMat != null && _coilGlowCoreMat.HasProperty("_EmissionColor"))
            {
                _coilGlowCoreMat.EnableKeyword("_EMISSION");
                _coilGlowCoreMat.SetColor("_EmissionColor", new Color(1.00f, 0.94f, 0.74f, 1f) * (coreIntensity * 1.45f));
            }
            if (_coilGlowMidMat != null && _coilGlowMidMat.HasProperty("_EmissionColor"))
            {
                _coilGlowMidMat.EnableKeyword("_EMISSION");
                _coilGlowMidMat.SetColor("_EmissionColor", new Color(1.00f, 0.44f, 0.08f, 1f) * (coreIntensity * 1.10f));
            }
            if (_coilGlowEdgeMat != null && _coilGlowEdgeMat.HasProperty("_EmissionColor"))
            {
                _coilGlowEdgeMat.EnableKeyword("_EMISSION");
                _coilGlowEdgeMat.SetColor("_EmissionColor", new Color(0.68f, 0.10f, 0.04f, 1f) * (coreIntensity * 0.72f));
            }
            // 中央等离子导轨：冰蓝辉光
            if (_ionChannelMat != null && _ionChannelMat.HasProperty("_EmissionColor"))
            {
                _ionChannelMat.EnableKeyword("_EMISSION");
                _ionChannelMat.SetColor("_EmissionColor", new Color(0.34f, 0.88f, 1.00f, 1f) * (coreIntensity * 1.15f));
            }
            if (_ventGlowMats != null)
            {
                float heatGlow = _ventSteamTimer > 0f
                    ? (0.45f + 2.4f * Mathf.Clamp01(_ventSteamTimer / VentSteamDuration))
                    : (_phase == CationCannonPhase.ChargingFire ? 1.3f : 0.12f);
                Color heatEmis = new Color(1.0f, 0.38f, 0.10f, 1f) * heatGlow;
                for (int i = 0; i < _ventGlowMats.Length; i++)
                {
                    Material vm = _ventGlowMats[i];
                    if (vm != null && vm.HasProperty("_EmissionColor"))
                    {
                        vm.EnableKeyword("_EMISSION");
                        vm.SetColor("_EmissionColor", heatEmis);
                    }
                }
            }

            // 炮管前部变压器散热翅片：待机深枪灰，射击后延迟期逐渐烧至炽热赤红，开盖散热后随冷却回落
            if (_frontHeatFinMats != null)
            {
                float heatT = 0f;
                if (_ventDelayTimer > 0f)
                {
                    heatT = Mathf.Clamp01(1f - _ventDelayTimer / VentStartDelay);
                }
                else if (_ventSteamTimer > 0f)
                {
                    heatT = Mathf.Clamp01(_ventSteamTimer / VentSteamDuration);
                }
                Color coolCol = new Color(0.20f, 0.22f, 0.26f, 1f);
                Color hotCol = new Color(0.95f, 0.22f, 0.06f, 1f);
                Color finBase = Color.Lerp(coolCol, hotCol, heatT);
                Color finEmis = heatT > 0.001f
                    ? new Color(1.0f, 0.16f, 0.02f, 1f) * (3.2f * heatT)
                    : Color.black;
                for (int i = 0; i < _frontHeatFinMats.Length; i++)
                {
                    Material fm = _frontHeatFinMats[i];
                    if (fm == null) continue;
                    if (fm.HasProperty("_Color")) fm.color = finBase;
                    if (fm.HasProperty("_EmissionColor"))
                    {
                        fm.EnableKeyword("_EMISSION");
                        fm.SetColor("_EmissionColor", finEmis);
                    }
                }
            }

            // 玻璃冷却管内部液体：射击后延迟期内先保持满液剧烈沸腾，开盖散热后迅速蒸发为空管（fill=0），随后随充能逐渐重新灌满（0→1）
            if (_coolantWaterTex != null && _coolantWaterMats != null)
            {
                float fillLevel;
                float boilAmount;
                if (_ventDelayTimer > 0f)
                {
                    float heatUp = Mathf.Clamp01(1f - _ventDelayTimer / VentStartDelay);
                    fillLevel = 1.0f;
                    boilAmount = Mathf.Lerp(0.45f, 1.0f, heatUp);
                }
                else if (_ventSteamTimer > 0f)
                {
                    float elapsed = VentSteamDuration - _ventSteamTimer;
                    const float evaporateDuration = 0.90f;
                    if (elapsed < evaporateDuration)
                    {
                        float evapT = Mathf.Clamp01(elapsed / evaporateDuration);
                        fillLevel = 1.0f - evapT * evapT;
                        boilAmount = 1.0f;
                    }
                    else
                    {
                        fillLevel = 0.0f;
                        boilAmount = 0.0f;
                    }
                }
                else
                {
                    fillLevel = RequiresFreshWater ? FreshWaterFillRatio : Mathf.Clamp01(_capacitorCharge);
                    boilAmount = _phase == CationCannonPhase.ChargingFire ? 0.55f : 0.08f;
                }

                _waterTexTimer += dt;
                bool stateChanged = Mathf.Abs(fillLevel - _lastWaterFill) > 0.01f || Mathf.Abs(boilAmount - _lastWaterBoil) > 0.05f;
                if (_waterTexTimer >= 0.05f || stateChanged || dt <= 0f)
                {
                    _waterTexTimer = 0f;
                    UpdateCoolantWaterTexture(fillLevel, boilAmount, false);
                }

                Color waterEmis = Color.Lerp(
                    new Color(0.05f, 0.24f, 0.36f, 1f),
                    new Color(0.32f, 0.72f, 0.92f, 1f),
                    boilAmount) * Mathf.Clamp01(fillLevel * 2.5f);
                for (int i = 0; i < _coolantWaterMats.Length; i++)
                {
                    Material wm = _coolantWaterMats[i];
                    if (wm == null) continue;
                    if (wm.HasProperty("_EmissionColor"))
                    {
                        wm.EnableKeyword("_EMISSION");
                        wm.SetColor("_EmissionColor", waterEmis);
                    }
                }
            }

            // 炮塔两侧能量格栅：待机/未满呈哑光纯黑；充能完成亮电光蓝并向外散逸蓝色蒸汽
            bool chargedReady = _isPlaced
                && _switchOn
                && _isPowered
                && !_isGridTripped
                && (_capacitorCharge >= 0.999f || _phase == CationCannonPhase.ChargingFire);

            if (_sideEnergyGrilleMat != null)
            {
                Color grilleBase;
                Color grilleEmis;
                if (chargedReady)
                {
                    float pulse = _phase == CationCannonPhase.ChargingFire
                        ? 3.6f
                        : (2.2f + 0.35f * Mathf.Sin(Time.time * 4.5f));
                    grilleBase = new Color(0.16f, 0.76f, 1.0f, 1f);
                    grilleEmis = new Color(0.16f, 0.78f, 1.0f, 1f) * pulse;
                }
                else
                {
                    grilleBase = new Color(0.04f, 0.05f, 0.06f, 1f);
                    grilleEmis = Color.black;
                }
                if (_sideEnergyGrilleMat.HasProperty("_Color")) _sideEnergyGrilleMat.color = grilleBase;
                if (_sideEnergyGrilleMat.HasProperty("_EmissionColor"))
                {
                    _sideEnergyGrilleMat.EnableKeyword("_EMISSION");
                    _sideEnergyGrilleMat.SetColor("_EmissionColor", grilleEmis);
                }
            }

            if (blueSteamSystems != null)
            {
                for (int i = 0; i < blueSteamSystems.Length; i++)
                {
                    ParticleSystem ps = blueSteamSystems[i];
                    if (ps == null) continue;
                    var emission = ps.emission;
                    emission.enabled = chargedReady;
                    if (chargedReady)
                    {
                        emission.rateOverTime = _phase == CationCannonPhase.ChargingFire ? 24f : 14f;
                        if (!ps.isPlaying)
                        {
                            ps.Play();
                        }
                    }
                    else if (ps.isPlaying && ps.particleCount == 0)
                    {
                        ps.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                    }
                }
            }

            // 指示灯
            if (_indicatorMat != null)
            {
                Color baseCol;
                Color emisCol;
                if (_isGridTripped)
                {
                    float flash = Mathf.PingPong(Time.time * 6f, 1f) > 0.5f ? 1f : 0.15f;
                    baseCol = new Color(1.0f, 0.22f, 0.08f, 1f);
                    emisCol = new Color(1.0f, 0.18f, 0.04f, 1f) * (1.2f * flash);
                }
                else if (_phase == CationCannonPhase.ChargingFire)
                {
                    float pulse = 1.0f + 0.8f * Mathf.PingPong(Time.time * 16f, 1f);
                    baseCol = new Color(0.55f, 0.85f, 1.0f, 1f);
                    emisCol = new Color(0.45f, 0.82f, 1.0f, 1f) * pulse;
                }
                else if (IsReadyToFire)
                {
                    baseCol = new Color(0.24f, 0.92f, 1.0f, 1f);
                    emisCol = new Color(0.18f, 0.78f, 1.0f, 1f) * 1.2f;
                }
                else if (_switchOn && _isPowered)
                {
                    baseCol = new Color(0.95f, 0.65f, 0.15f, 1f);
                    emisCol = new Color(0.80f, 0.48f, 0.08f, 1f) * 0.9f;
                }
                else
                {
                    baseCol = new Color(0.45f, 0.12f, 0.12f, 1f);
                    emisCol = new Color(0.14f, 0.03f, 0.03f, 1f);
                }

                if (_indicatorMat.HasProperty("_Color")) _indicatorMat.color = baseCol;
                if (_indicatorMat.HasProperty("_EmissionColor"))
                {
                    _indicatorMat.EnableKeyword("_EMISSION");
                    _indicatorMat.SetColor("_EmissionColor", emisCol);
                }
            }

            // 炮口聚能环
            if (_muzzleGlowMat != null)
            {
                float glow = 0.08f;
                if (_phase == CationCannonPhase.ChargingFire)
                {
                    glow = 2.6f;
                }
                else if (IsReadyToFire)
                {
                    glow = 0.75f + 0.25f * Mathf.Sin(Time.time * 3.5f);
                }
                else if (_switchOn && _isPowered)
                {
                    glow = 0.20f + 0.40f * _capacitorCharge;
                }

                Color c = new Color(0.35f, 0.82f, 1.0f, 1f);
                if (_muzzleGlowMat.HasProperty("_Color")) _muzzleGlowMat.color = c;
                if (_muzzleGlowMat.HasProperty("_EmissionColor"))
                {
                    _muzzleGlowMat.EnableKeyword("_EMISSION");
                    _muzzleGlowMat.SetColor("_EmissionColor", new Color(0.32f, 0.75f, 1.0f, 1f) * glow);
                }
            }

            // 5 段电容储能灯条
            if (_chargeBarMats != null && _chargeBarMats.Length > 0)
            {
                int litSegments = Mathf.RoundToInt(_capacitorCharge * _chargeBarMats.Length);
                for (int i = 0; i < _chargeBarMats.Length; i++)
                {
                    Material m = _chargeBarMats[i];
                    if (m == null) continue;
                    bool lit = _switchOn && i < litSegments;
                    Color baseCol = lit
                        ? new Color(0.22f, 0.85f, 1.0f, 1f)
                        : new Color(0.10f, 0.13f, 0.16f, 1f);
                    Color emisCol = lit
                        ? new Color(0.18f, 0.72f, 1.0f, 1f) * (_isPowered ? 1.1f : 0.35f)
                        : Color.black;

                    if (m.HasProperty("_Color")) m.color = baseCol;
                    if (m.HasProperty("_EmissionColor"))
                    {
                        m.EnableKeyword("_EMISSION");
                        m.SetColor("_EmissionColor", emisCol);
                    }
                }
            }
        }

        // =========================================================================
        // IRaycastable：准星 HUD 提示 + E 键开关机/合闸复位
        // =========================================================================

        public void OnIsRayed()
        {
            if (!_isPlaced || CanvasHelper.ActiveMenu != MenuType.None)
            {
                return;
            }

            _isHovered = true;

            Network_Player localPlayer = RaftGameFacade.LocalPlayer;
            FluidContainerSpec waterSpec = null;
            Slot waterSlot = null;
            string waterDisplayName = string.Empty;
            bool canPourWater = false;
            bool rejectedSaltWater = false;
            if (RequiresFreshWater && localPlayer != null)
            {
                VanillaFluidSupplyAdapter.InspectHeldWaterContainer(
                    localPlayer, FreshWaterTank, out waterSpec, out waterSlot, out waterDisplayName, out canPourWater, out rejectedSaltWater);
            }

            if (MyInput.GetButtonDown("Interact"))
            {
                if (canPourWater)
                {
                    bool pourAll = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
                    FluidKind pouredKind;
                    string containerName;
                    float units = VanillaFluidSupplyAdapter.ConsumeHeldWaterContainer(
                        localPlayer, FreshWaterTank, pourAll, out pouredKind, out containerName);
                    if (units > 0.01f)
                    {
                        Dictionary<string, string> args = new Dictionary<string, string>();
                        args["amt"] = StateCodec.FormatFloat(units);
                        string fb;
                        IndustrialNetworkSync.RequestMachineCommand(this, "add_water", args, out fb);
                        _feedbackMessage = !string.IsNullOrEmpty(fb)
                            ? fb
                            : LocalizationStore.T("hud.fluid.poured", Mathf.RoundToInt(FreshWaterTank.FillRatio * 100f));
                        _feedbackTimer = 1.6f;
                    }
                }
                else if (rejectedSaltWater)
                {
                    _feedbackMessage = LocalizationStore.T("hud.fluid.fresh_only");
                    _feedbackTimer = 1.6f;
                }
                else
                {
                    string fb;
                    IndustrialNetworkSync.RequestMachineCommand(this, "toggle", null, out fb);
                    _feedbackMessage = !string.IsNullOrEmpty(fb)
                        ? fb
                        : (_switchOn ? LocalizationStore.T("hud.cannon.turned_on") : LocalizationStore.T("hud.cannon.turned_off"));
                    _feedbackTimer = 1.6f;
                }
            }

            if (!string.IsNullOrEmpty(_feedbackMessage))
            {
                RaftGameFacade.ShowPlainPrompt(_feedbackMessage);
            }
            else if (canPourWater)
            {
                RaftGameFacade.ShowInteractPrompt(LocalizationStore.T("hud.fluid.prompt_pour", waterDisplayName));
            }
            else
            {
                RaftGameFacade.ShowInteractPrompt(GetStatusLabel());
            }
        }

        public void OnRayEnter()
        {
            _isHovered = true;
        }

        public bool IsWrenchTargetActive
        {
            get { return _isPlaced; }
        }

        public bool HandleWrenchLeftClick(out string toastMessage)
        {
            string fb;
            IndustrialNetworkSync.RequestMachineCommand(this, "toggle", null, out fb);
            toastMessage = !string.IsNullOrEmpty(fb) ? fb : GetStatusLabel();
            return true;
        }

        public void OnRayExit()
        {
            if (_isHovered)
            {
                _isHovered = false;
                RaftGameFacade.HideHud();
            }
        }
    }
}
