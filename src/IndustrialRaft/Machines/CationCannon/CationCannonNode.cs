using System;
using System.Collections.Generic;
using System.Globalization;
using IndustrialRaft.Client.Presenters;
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
    public class CationCannonNode : MonoBehaviour, IRaycastable, IStatefulMachine, IWrenchInteractable, IPowerConsumerNode
    {
        public PowerEndpointKind PowerKind { get { return PowerEndpointKind.CationCannon; } }
        public bool IsPowerNodePlaced { get { return IsPlaced; } }
        public Transform PowerNodeTransform { get { return transform; } }
        public bool CanResetPowerBreaker { get { return false; } }
        public bool HasDualPowerLeads { get { return true; } }
        public float CurrentPowerGridDemandW { get { return IsDemandingPower ? EffectiveDemandPowerW : 0f; } }
        public void SetGridPowerState(bool powered, bool tripped) { SetGridState(powered, tripped); }
        public Vector3 GetPowerWorldCenter() { return transform.TransformPoint(new Vector3(0f, 0.35f, 4.35f)); }
        public Vector3 GetPowerCableBaseWorldPosition() { return GetCableBaseWorldPosition(); }
        public void GetPowerTerminalPositions(Vector3 towardWorldPoint, out Vector3 posRed, out Vector3 posBlue, out Vector3 posJunction, out Vector3 exitDir)
        {
            Transform t = transform;
            posRed = t.TransformPoint(new Vector3(-0.18f, 0.30f, 4.44f));
            posBlue = t.TransformPoint(new Vector3(0.18f, 0.30f, 4.44f));
            posJunction = t.TransformPoint(new Vector3(0f, 0.26f, 4.62f));
            exitDir = (t.forward - t.up * 0.18f).normalized;
        }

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

        public static bool HullDamageEnabled
        {
            get
            {
                CationCannonConfig cfg = GameConfigStore.GetCationCannonConfig();
                return cfg != null ? cfg.HullDamageEnabled : true;
            }
        }

        public static float HullDirectDamage
        {
            get
            {
                CationCannonConfig cfg = GameConfigStore.GetCationCannonConfig();
                return cfg != null ? cfg.HullDirectDamage : CationCannonHullDamageLogic.DefaultHullDirectDamage;
            }
        }

        public static float HullSplashDamage
        {
            get
            {
                CationCannonConfig cfg = GameConfigStore.GetCationCannonConfig();
                return cfg != null ? cfg.HullSplashDamage : CationCannonHullDamageLogic.DefaultHullSplashDamage;
            }
        }

        public static float HullSplashRadiusMeters
        {
            get
            {
                CationCannonConfig cfg = GameConfigStore.GetCationCannonConfig();
                return cfg != null ? cfg.HullSplashRadiusMeters : CationCannonHullDamageLogic.DefaultHullSplashRadiusMeters;
            }
        }

        public static float ReinforcedHullDamageMultiplier
        {
            get
            {
                CationCannonConfig cfg = GameConfigStore.GetCationCannonConfig();
                return cfg != null ? cfg.ReinforcedHullDamageMultiplier : CationCannonHullDamageLogic.DefaultReinforcedHullDamageMultiplier;
            }
        }

        public static bool PreserveLastHostFoundation
        {
            get
            {
                CationCannonConfig cfg = GameConfigStore.GetCationCannonConfig();
                return cfg != null ? cfg.PreserveLastHostFoundation : true;
            }
        }

        // 4x6 甲板 (6.0m x 9.0m)，2 层高 (4.84m)
        public const float FootprintWidth = 6.0f;
        public const float FootprintDepth = 9.0f;
        public const float StructureHeight = 4.84f;
        // 后方右中柱位网格对齐冷却入水法兰局部坐标（Unity (+0.75, 0.14, -4.50)，与原版水管中心线 Y=0.14m 同轴齐平）
        public static readonly Vector3 WaterInletLocalPos = new Vector3(0.75f, 0.14f, -4.50f);
        public static readonly Vector3 WaterInletAnchorTileLocalPos = new Vector3(0.75f, 0f, -3.75f);
        public static readonly Vector3 WaterInletOutwardDirLocal = Vector3.back;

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

        // 重型舰炮伺服运动学参数（复用 CationCannonTraverseLogic 单一事实来源）
        private const float MaxFireAimTimeoutSeconds = 12.0f;
        private const float BlockedAbortSeconds = 1.25f;
        private const float ObstacleRefreshIntervalSeconds = 0.20f;

        private bool _hasTargetEntity;
        private bool _hasTargetPosition;
        private bool _hasTargetShip;
        private ushort _targetShipId;
        private uint _targetEntityObjectIndex;
        private Network_Entity _targetEntity;
        private Vector3 _targetWorldPos;
        private string _targetLabel = string.Empty;

        private float _currentYawDeg;
        private float _currentPitchDeg = 12f;
        private float _yawVelocityDeg;
        private float _pitchVelocityDeg;
        private float _recoilOffset;
        private float _lastAppliedYaw = float.NaN;
        private float _lastAppliedPitch = float.NaN;
        private float _lastAppliedRecoil = float.NaN;

        private Block _selfBlock;
        private readonly List<CationCannonTraverseLogic.Obb> _hullObstacles = new List<CationCannonTraverseLogic.Obb>(64);
        private readonly CationCannonTraverseLogic.Obb[] _poseObbScratch = new CationCannonTraverseLogic.Obb[CationCannonTraverseLogic.MovingObbCount];
        private readonly HashSet<Collider> _seenBlockColliders = new HashSet<Collider>();
        private float _obstacleRefreshTimer;
        private int _lastPlacedBlockCount = -1;
        private bool _isTraverseBlocked;
        private bool _isCurrentPoseColliding;
        private float _blockedTrackingTimer;
        private float _blockedSyncCooldown;

        private struct PendingHullDestruction
        {
            public Block Block;
            public ushort ShipId;
            public bool DirectRemove;
            public int AppliedDamage;
        }

        private const float HullDestructionBatchIntervalSeconds = 0.06f;
        private const int HullDestructionMaxPerBatch = 2;
        private readonly Queue<PendingHullDestruction> _pendingHullDestructions = new Queue<PendingHullDestruction>();
        private readonly HashSet<ushort> _batchDirtyShips = new HashSet<ushort>();
        private float _hullDestructionTimer;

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
        private readonly float[] _bubbleU = new float[14];
        private readonly float[] _bubbleV = new float[14];

        private const float VentStartDelay = 1.65f;
        private const float VentSteamDuration = 3.8f;
        private float _ventDelayTimer;
        private float _ventSteamTimer;
        private float _ventOpenAmount;

        private bool _isHovered;
        private FluidTankLogic _freshWaterTank;
        private float _pipeDrawTimer;
        private bool _isWaterPipeConnected;
        private bool _hasWaterPipeSource;
        private WaterInletConnectionStatus _waterInletStatus;
        private WaterPipeVisualSyncer _pipeVisualSyncer;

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

        public static List<CationCannonNode> GetActiveCannonsSnapshot(ushort shipId)
        {
            for (int i = ActiveCannons.Count - 1; i >= 0; i--)
            {
                if (ActiveCannons[i] == null)
                {
                    ActiveCannons.RemoveAt(i);
                }
            }
            List<CationCannonNode> snapshot = new List<CationCannonNode>();
            for (int i = 0; i < ActiveCannons.Count; i++)
            {
                CationCannonNode c = ActiveCannons[i];
                if (c != null && RaftGameFacade.GetShipId(c.transform) == shipId)
                {
                    snapshot.Add(c);
                }
            }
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
        public bool IsTraverseBlocked { get { return _isTraverseBlocked; } }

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
                if (_capacitorCharge < 0.999f)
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
            _selfBlock = GetComponent<Block>();
            if (turretYawPivot == null)
            {
                turretYawPivot = transform.Find("TurretYawPivot");
            }
            if (barrelPitchPivot == null && turretYawPivot != null)
            {
                barrelPitchPivot = turretYawPivot.Find("BarrelPitchPivot");
            }
            if (muzzlePoint == null && barrelPitchPivot != null)
            {
                muzzlePoint = barrelPitchPivot.Find("MuzzlePoint");
            }

            if (RuntimeServices.HasClient)
            {
                if (indicatorRenderer != null)
                {
                    _indicatorMat = indicatorRenderer.material;
                    EnableEmissionOnce(_indicatorMat);
                }
                if (muzzleGlowRenderer != null)
                {
                    _muzzleGlowMat = muzzleGlowRenderer.material;
                    EnableEmissionOnce(_muzzleGlowMat);
                }
                if (coilGlowCoreRenderer != null)
                {
                    _coilGlowCoreMat = coilGlowCoreRenderer.material;
                    EnableEmissionOnce(_coilGlowCoreMat);
                }
                if (coilGlowMidRenderer != null)
                {
                    _coilGlowMidMat = coilGlowMidRenderer.material;
                    EnableEmissionOnce(_coilGlowMidMat);
                }
                if (coilGlowEdgeRenderer != null)
                {
                    _coilGlowEdgeMat = coilGlowEdgeRenderer.material;
                    EnableEmissionOnce(_coilGlowEdgeMat);
                }
                if (ionChannelRenderer != null)
                {
                    _ionChannelMat = ionChannelRenderer.material;
                    EnableEmissionOnce(_ionChannelMat);
                }
                if (sideEnergyGrilleRenderer != null)
                {
                    _sideEnergyGrilleMat = sideEnergyGrilleRenderer.material;
                    EnableEmissionOnce(_sideEnergyGrilleMat);
                }
                if (frontHeatFinRenderers != null && frontHeatFinRenderers.Length > 0)
                {
                    _frontHeatFinMats = new Material[frontHeatFinRenderers.Length];
                    for (int i = 0; i < frontHeatFinRenderers.Length; i++)
                    {
                        if (frontHeatFinRenderers[i] != null)
                        {
                            _frontHeatFinMats[i] = frontHeatFinRenderers[i].material;
                            EnableEmissionOnce(_frontHeatFinMats[i]);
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
                            EnableEmissionOnce(wm);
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
                            EnableEmissionOnce(_ventGlowMats[i]);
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
                            EnableEmissionOnce(_chargeBarMats[i]);
                        }
                    }
                }
            }

            EnsureInteractTriggerLayer();
            if (!ActiveCannons.Contains(this))
            {
                ActiveCannons.Add(this);
            }

            PowerGridManager.RegisterNode(this);
            MachineStateRegistry.Register(this);
            if (RequiresFreshWater)
            {
                _pipeVisualSyncer = WaterPipeVisualSyncer.AttachIfClient(this);
                VanillaFluidSupplyAdapter.RegisterMachineInlet(
                    transform,
                    WaterInletAnchorTileLocalPos,
                    WaterInletOutwardDirLocal,
                    WaterInletLocalPos);
            }
            RefreshWaterPipeConnectionAndSupply();
            RefreshHullObstacles(true);
            ApplyTurretPivotTransforms();
            UpdateVisuals(0f);

            ModLog.Info("[IndustrialRaft] CationCannon placed (4x6x2).");
        }

        private void OnDestroy()
        {
            VanillaFluidSupplyAdapter.UnregisterMachineInlet(transform);
            if (_pipeVisualSyncer != null)
            {
                _pipeVisualSyncer.DisconnectAndRestore();
            }
            if (_coolantWaterTex != null)
            {
                Destroy(_coolantWaterTex);
            }
            _waterInletStatus = null;
            _pendingHullDestructions.Clear();
            ActiveCannons.Remove(this);
            if (_isPlaced)
            {
                MachineStateRegistry.Unregister(this);
                PowerGridManager.UnregisterNode(this);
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
                _phaseTimer = 0f;
                _blockedTrackingTimer = 0f;
            }
            if (changed)
            {
                UpdateVisuals(0f);
            }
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
        /// 供雷达终端调用：选定 MultiRaft 船体目标后立即通知炮塔持续追踪瞄准（不触发开火）。
        /// </summary>
        public bool RequestTrackShip(ushort shipId, string label)
        {
            string fb;
            Dictionary<string, string> args = new Dictionary<string, string>(StringComparer.Ordinal);
            args["sid"] = shipId.ToString(CultureInfo.InvariantCulture);
            args["lbl"] = label ?? LocalizationStore.T("hud.cannon.default_ship");
            return IndustrialNetworkSync.RequestMachineCommand(this, "track_ship", args, out fb);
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
        /// 供雷达终端调用：通过房主权威联机信道下达 MultiRaft 船体锁定炮击指令。
        /// </summary>
        public bool RequestFireAtShip(ushort shipId, string label, out string feedback)
        {
            Dictionary<string, string> args = new Dictionary<string, string>(StringComparer.Ordinal);
            args["sid"] = shipId.ToString(CultureInfo.InvariantCulture);
            args["lbl"] = label ?? LocalizationStore.T("hud.cannon.default_ship");
            return IndustrialNetworkSync.RequestMachineCommand(this, "fire_ship", args, out feedback);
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
            data["blk"] = _isTraverseBlocked ? "1" : "0";
            data["tmode"] = _hasTargetEntity ? "1" : (_hasTargetPosition ? "2" : (_hasTargetShip ? "3" : "0"));
            data["teid"] = _targetEntityObjectIndex.ToString(CultureInfo.InvariantCulture);
            data["tship"] = _targetShipId.ToString(CultureInfo.InvariantCulture);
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
                    _hasTargetShip = false;
                    _targetShipId = 0;
                }
                else if (tmode == 2)
                {
                    _hasTargetEntity = false;
                    _targetEntity = null;
                    _targetEntityObjectIndex = 0u;
                    _hasTargetShip = false;
                    _targetShipId = 0;
                    _hasTargetPosition = true;
                    Vector3 trackLocal = new Vector3(
                        StateCodec.GetFloat(data, "tx", 0f),
                        StateCodec.GetFloat(data, "ty", 0f),
                        StateCodec.GetFloat(data, "tz", 0f));
                    _targetWorldPos = RaftGameFacade.RaftLocalToWorld(trackLocal);
                }
                else if (tmode == 3)
                {
                    _hasTargetEntity = false;
                    _targetEntity = null;
                    _targetEntityObjectIndex = 0u;
                    _hasTargetPosition = false;
                    _targetShipId = (ushort)Mathf.Clamp(StateCodec.GetInt(data, "tship", 0), 0, ushort.MaxValue);
                    Vector3 shipAim;
                    int shipBlocks;
                    _hasTargetShip = ShipContextCompat.TryComputeShipWorldAimPoint(_targetShipId, out shipAim, out shipBlocks);
                    if (_hasTargetShip)
                    {
                        _targetWorldPos = shipAim;
                    }
                }
                else
                {
                    _hasTargetEntity = false;
                    _hasTargetPosition = false;
                    _hasTargetShip = false;
                    _targetShipId = 0;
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
            if (!RaftGameFacade.IsHost)
            {
                _isTraverseBlocked = StateCodec.GetBool(data, "blk", _isTraverseBlocked);
            }
            ApplyTurretPivotTransforms();

            int incomingChargeSeq = StateCodec.GetInt(data, "cseq", _chargeSequence);
            if (!RaftGameFacade.IsHost && incomingChargeSeq > _chargeSequence)
            {
                _chargeSequence = incomingChargeSeq;
                RuntimeServices.Vfx.PlayCationChargeCue(this, GetMuzzleWorldPosition());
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
                    _phaseTimer = 0f;
                }
                PowerGridManager.RecalculatePowerGrid(0f);
                UpdateVisuals(0f);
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
                    return false;
                }
                UpdateVisuals(0f);
                return true;
            }

            if (command == "clear_track")
            {
                if (_phase == CationCannonPhase.Idle)
                {
                    _hasTargetEntity = false;
                    _hasTargetPosition = false;
                    _hasTargetShip = false;
                    _targetShipId = 0;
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
                uint eid = StateCodec.GetUInt(args, "eid", 0u);
                Network_Entity target = FindNetworkEntityByIndex(eid);
                if (target == null || target.IsDead)
                {
                    return false;
                }

                _hasTargetEntity = true;
                _hasTargetPosition = false;
                _hasTargetShip = false;
                _targetShipId = 0;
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
                _hasTargetShip = false;
                _targetShipId = 0;
                _targetEntityObjectIndex = 0u;
                _targetEntity = null;
                _targetWorldPos = RaftGameFacade.RaftLocalToWorld(localPos);
                string posLbl;
                _targetLabel = (args.TryGetValue("lbl", out posLbl) && !string.IsNullOrEmpty(posLbl)) ? posLbl : LocalizationStore.T("hud.cannon.default_coord");
                IndustrialNetworkSync.BroadcastMachineState(this);
                return true;
            }

            if (command == "track_ship" && args != null)
            {
                if (!_isPlaced || _phase != CationCannonPhase.Idle)
                {
                    return false;
                }
                ushort sid = (ushort)Mathf.Clamp(StateCodec.GetInt(args, "sid", 0), 0, ushort.MaxValue);
                if (sid == RaftGameFacade.GetShipId(transform))
                {
                    return false;
                }
                Vector3 shipAim;
                int shipBlocks;
                if (!ShipContextCompat.TryComputeShipWorldAimPoint(sid, out shipAim, out shipBlocks) || shipBlocks <= 0)
                {
                    return false;
                }

                _hasTargetEntity = false;
                _hasTargetPosition = false;
                _targetEntityObjectIndex = 0u;
                _targetEntity = null;
                _hasTargetShip = true;
                _targetShipId = sid;
                _targetWorldPos = shipAim;
                string shipLbl;
                _targetLabel = (args.TryGetValue("lbl", out shipLbl) && !string.IsNullOrEmpty(shipLbl)) ? shipLbl : LocalizationStore.T("hud.cannon.default_ship");
                IndustrialNetworkSync.BroadcastMachineState(this);
                return true;
            }

            if (command == "fire_entity" && args != null)
            {
                if (!CanAcceptFireOrder(out feedback))
                {
                    return false;
                }

                uint eid = StateCodec.GetUInt(args, "eid", 0u);
                Network_Entity target = FindNetworkEntityByIndex(eid);
                if (target == null || target.IsDead)
                {
                    feedback = "TGT LOST";
                    return false;
                }

                float dist = Vector3.Distance(transform.position, target.transform.position);
                if (dist > MaxRangeMeters + 25f)
                {
                    feedback = "OUT RANGE";
                    return false;
                }

                Vector3 targetAimPos = target.transform.position + Vector3.up * 0.6f;
                if (!CanTraverseToWorldPoint(targetAimPos))
                {
                    feedback = "ARC BLOCKED";
                    return false;
                }

                _hasTargetEntity = true;
                _hasTargetPosition = false;
                _hasTargetShip = false;
                _targetShipId = 0;
                _targetEntityObjectIndex = eid;
                _targetEntity = target;
                _targetWorldPos = targetAimPos;
                string bioLbl;
                _targetLabel = (args.TryGetValue("lbl", out bioLbl) && !string.IsNullOrEmpty(bioLbl)) ? bioLbl : LocalizationStore.T("hud.cannon.default_bio");
                _phase = CationCannonPhase.Tracking;
                _phaseTimer = 0f;
                _blockedTrackingTimer = 0f;
                IndustrialNetworkSync.BroadcastMachineState(this);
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
                    feedback = "OUT RANGE";
                    return false;
                }

                if (!CanTraverseToWorldPoint(worldPos))
                {
                    feedback = "ARC BLOCKED";
                    return false;
                }

                _hasTargetEntity = false;
                _hasTargetPosition = true;
                _hasTargetShip = false;
                _targetShipId = 0;
                _targetEntityObjectIndex = 0u;
                _targetEntity = null;
                _targetWorldPos = worldPos;
                string posLbl;
                _targetLabel = (args.TryGetValue("lbl", out posLbl) && !string.IsNullOrEmpty(posLbl)) ? posLbl : LocalizationStore.T("hud.cannon.default_coord");
                _phase = CationCannonPhase.Tracking;
                _phaseTimer = 0f;
                _blockedTrackingTimer = 0f;
                IndustrialNetworkSync.BroadcastMachineState(this);
                return true;
            }

            if (command == "fire_ship" && args != null)
            {
                if (!CanAcceptFireOrder(out feedback))
                {
                    return false;
                }

                ushort sid = (ushort)Mathf.Clamp(StateCodec.GetInt(args, "sid", 0), 0, ushort.MaxValue);
                if (sid == RaftGameFacade.GetShipId(transform))
                {
                    feedback = "TGT LOST";
                    return false;
                }

                Vector3 shipAim;
                int shipBlocks;
                if (!ShipContextCompat.TryComputeShipWorldAimPoint(sid, out shipAim, out shipBlocks) || shipBlocks <= 0)
                {
                    feedback = "TGT LOST";
                    return false;
                }

                float dist = Vector3.Distance(transform.position, shipAim);
                if (dist > MaxRangeMeters + 25f)
                {
                    feedback = "OUT RANGE";
                    return false;
                }

                if (!CanTraverseToWorldPoint(shipAim))
                {
                    feedback = "ARC BLOCKED";
                    return false;
                }

                _hasTargetEntity = false;
                _hasTargetPosition = false;
                _targetEntityObjectIndex = 0u;
                _targetEntity = null;
                _hasTargetShip = true;
                _targetShipId = sid;
                _targetWorldPos = shipAim;
                string shipLbl;
                _targetLabel = (args.TryGetValue("lbl", out shipLbl) && !string.IsNullOrEmpty(shipLbl)) ? shipLbl : LocalizationStore.T("hud.cannon.default_ship");
                _phase = CationCannonPhase.Tracking;
                _phaseTimer = 0f;
                _blockedTrackingTimer = 0f;
                IndustrialNetworkSync.BroadcastMachineState(this);
                return true;
            }

            return false;
        }

        private bool CanAcceptFireOrder(out string reason)
        {
            reason = string.Empty;
            if (!_isPlaced || !_switchOn)
            {
                reason = "GUN OFF";
                return false;
            }
            if (_isGridTripped)
            {
                reason = "GRID TRIP";
                return false;
            }
            if (!_isPowered)
            {
                reason = "NO POWER";
                return false;
            }
            if (_phase != CationCannonPhase.Idle)
            {
                reason = "BUSY";
                return false;
            }
            if (_capacitorCharge < 0.999f)
            {
                reason = "CHARGING";
                return false;
            }
            if (RequiresFreshWater && !HasFreshWaterForShot)
            {
                reason = _isWaterPipeConnected ? "NO WATER" : "NO PIPE";
                return false;
            }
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
// 1. 电网充能逻辑（房主推进权威充能，客机平滑预测并由周期快照收敛）
            float chargeDur = ChargeDurationSeconds;
            if (_switchOn && _isPowered && !_isGridTripped && _phase == CationCannonPhase.Idle && _capacitorCharge < 1f && chargeDur > 0.001f)
            {
                _capacitorCharge = Mathf.Min(1f, _capacitorCharge + dt / chargeDur);
            }

            if (RequiresFreshWater)
            {
                _pipeDrawTimer += dt;
                float pipeInterval = RaftGameFacade.IsHost ? 0.5f : 1.5f;
                if (_pipeDrawTimer >= pipeInterval)
                {
                    _pipeDrawTimer = 0f;
                    RefreshWaterPipeConnectionAndSupply();
                }
            }

            // 2. 重型舰炮持续伺服追踪（开机且供电正常时，选定目标后立即带惯性平滑追踪；受船体阻挡时物理限位驻停）
            float yawErr = 999f;
            float pitchErr = 999f;
            bool hasActiveTrack = UpdateHeavyTurretTracking(dt, out yawErr, out pitchErr);
            ApplyTurretPivotTransforms();

            // 3. 房主权威火控发射状态机与分帧毁伤队列
            if (RaftGameFacade.IsHost)
            {
                if (_pendingHullDestructions.Count > 0)
                {
                    _hullDestructionTimer += dt;
                    if (_hullDestructionTimer >= HullDestructionBatchIntervalSeconds)
                    {
                        _hullDestructionTimer = 0f;
                        ProcessPendingHullDestructionsHost(HullDestructionMaxPerBatch);
                    }
                }
                if (_phase != CationCannonPhase.Idle)
                {
                    TickFireControlHost(dt, hasActiveTrack, yawErr, pitchErr);
                }
            }

            if (RuntimeServices.HasClient)
            {
                if (_recoilOffset > 0f)
                {
                    _recoilOffset = Mathf.MoveTowards(_recoilOffset, 0f, dt * 1.4f);
                }
                UpdateVisuals(dt);
            }
        }

        private void RefreshWaterPipeConnectionAndSupply()
        {
            if (!_isPlaced || !RequiresFreshWater)
            {
                if (_pipeVisualSyncer != null)
                {
                    _pipeVisualSyncer.DisconnectAndRestore();
                }
                _waterInletStatus = null;
                _isWaterPipeConnected = false;
                _hasWaterPipeSource = false;
                return;
            }

            WaterInletConnectionStatus status = VanillaFluidSupplyAdapter.EvaluateWaterInletConnection(
                transform,
                WaterInletAnchorTileLocalPos,
                WaterInletOutwardDirLocal,
                WaterInletLocalPos);

            _waterInletStatus = status;
            _isWaterPipeConnected = status.IsPipeConnected;
            _hasWaterPipeSource = status.HasWaterSource;

            if (_pipeVisualSyncer != null)
            {
                _pipeVisualSyncer.ApplyStatus(status);
            }

            if (RaftGameFacade.IsHost && status.IsPipeConnected && !FreshWaterTank.IsFull)
            {
                float drawn = status.TryDrawFreshWater(FreshWaterTank.RemainingSpace);
                if (drawn > 0.01f)
                {
                    FreshWaterTank.TryAdd(FluidKind.FreshWater, drawn);
                    IndustrialNetworkSync.BroadcastMachineState(this);
                }
            }
        }

        public bool CanTraverseToWorldPoint(Vector3 worldPos)
        {
            RefreshHullObstacles(true);
            float desiredYaw;
            float desiredPitch;
            ComputeDesiredAnglesForWorldPoint(worldPos, out desiredYaw, out desiredPitch);
            return CationCannonTraverseLogic.CanReachTargetPose(
                _currentYawDeg,
                _currentPitchDeg,
                desiredYaw,
                desiredPitch,
                _hullObstacles,
                _poseObbScratch);
        }

        private void ComputeDesiredAnglesForWorldPoint(Vector3 worldPos, out float desiredYaw, out float desiredPitch)
        {
            Vector3 aimOrigin = barrelPitchPivot != null
                ? barrelPitchPivot.position
                : transform.TransformPoint(new Vector3(
                    CationCannonTraverseLogic.TurretPivotX + CationCannonTraverseLogic.BarrelPivotRelX,
                    CationCannonTraverseLogic.TurretPivotY + CationCannonTraverseLogic.BarrelPivotRelY,
                    CationCannonTraverseLogic.TurretPivotZ + CationCannonTraverseLogic.BarrelPivotRelZ));
            Vector3 toTargetWorld = worldPos - aimOrigin;
            Vector3 toTargetLocal = transform.InverseTransformDirection(toTargetWorld);

            desiredYaw = Mathf.Atan2(toTargetLocal.x, toTargetLocal.z) * Mathf.Rad2Deg;
            float horizDist = Mathf.Sqrt(toTargetLocal.x * toTargetLocal.x + toTargetLocal.z * toTargetLocal.z);
            desiredPitch = Mathf.Clamp(
                Mathf.Atan2(toTargetLocal.y, Mathf.Max(0.1f, horizDist)) * Mathf.Rad2Deg,
                CationCannonTraverseLogic.MinPitchDeg,
                CationCannonTraverseLogic.MaxPitchDeg);
        }

        private void RefreshHullObstacles(bool force)
        {
            List<Block> placed = BlockCreator.GetPlacedBlocks();
            int placedCount = placed != null ? placed.Count : 0;
            if (!force)
            {
                bool countChanged = placedCount != _lastPlacedBlockCount;
                float minInterval = countChanged ? 0.25f : 1.50f;
                if (_obstacleRefreshTimer < minInterval)
                {
                    return;
                }
            }

            _obstacleRefreshTimer = 0f;
            _lastPlacedBlockCount = placedCount;
            _hullObstacles.Clear();

            if (placed == null || placedCount == 0)
            {
                return;
            }

            ushort selfShipId = RaftGameFacade.GetShipId(transform);
            bool skipShipCheck = !ShipContextCompat.HasMultipleShips && selfShipId == 0;
            Vector3 selfPos = transform.position;
            float maxDistSq = CationCannonTraverseLogic.BroadPhaseBlockSearchRadiusMeters *
                              CationCannonTraverseLogic.BroadPhaseBlockSearchRadiusMeters;

            int solidMask = LayerMasks.MASK_Block.value
                | LayerMasks.MASK_Obstruction.value
                | LayerMasks.MASK_GroundMask_Raft.value
                | (1 << 0);
            int ignoreRayLayer = LayerMask.NameToLayer("Ignore Raycast");
            int interactLayer = RaftGameFacade.InteractLayer;
            int excludedMask = LayerMasks.MASK_BuildQuad.value;
            if (ignoreRayLayer >= 0) excludedMask |= (1 << ignoreRayLayer);
            if (interactLayer >= 0) excludedMask |= (1 << interactLayer);
            solidMask &= ~excludedMask;

            for (int i = 0; i < placedCount; i++)
            {
                Block other = placed[i];
                if (other == null || other == _selfBlock || !other.hasBeenPlaced || !other.gameObject.activeInHierarchy)
                {
                    continue;
                }
                Transform otherTf = other.transform;
                if (otherTf == transform || otherTf.IsChildOf(transform))
                {
                    continue;
                }
                if ((otherTf.position - selfPos).sqrMagnitude > maxDistSq)
                {
                    continue;
                }
                if (!skipShipCheck && ShipContextCompat.ResolveBlockShipId(other) != selfShipId)
                {
                    continue;
                }

                _seenBlockColliders.Clear();
                bool addedAny = false;

                // 1. 静态方块碰撞体（切勿要求 bc.enabled == true：BlockCollisionConsolidator 会禁用远端已合并方块的 BoxCollider）
                if (other.blockColliders != null && other.blockColliders.Length > 0)
                {
                    for (int bi = 0; bi < other.blockColliders.Length; bi++)
                    {
                        BoxCollider bc = other.blockColliders[bi];
                        if (bc == null || bc.isTrigger || !bc.gameObject.activeInHierarchy)
                        {
                            continue;
                        }
                        _seenBlockColliders.Add(bc);
                        if (TryAppendColliderObb(bc))
                        {
                            addedAny = true;
                        }
                    }
                }

                // 2. 活动/开关碰撞体（仅采纳当前启用态，如关闭的双开门扇与邻近阳离子炮旋转炮塔/炮管）
                if (other.onoffColliders != null && other.onoffColliders.Length > 0)
                {
                    for (int oi = 0; oi < other.onoffColliders.Length; oi++)
                    {
                        Collider col = other.onoffColliders[oi];
                        if (col == null || _seenBlockColliders.Contains(col) || col.isTrigger || !col.enabled || !col.gameObject.activeInHierarchy)
                        {
                            continue;
                        }
                        if (((1 << col.gameObject.layer) & solidMask) == 0)
                        {
                            continue;
                        }
                        _seenBlockColliders.Add(col);
                        if (TryAppendColliderObb(col))
                        {
                            addedAny = true;
                        }
                    }
                }

                // 3. 兜底扫描（兼容未填写 blockColliders/onoffColliders 的原版结构方块）
                if (!addedAny)
                {
                    Collider[] fallbackCols = other.GetComponentsInChildren<Collider>(false);
                    if (fallbackCols != null)
                    {
                        for (int fi = 0; fi < fallbackCols.Length; fi++)
                        {
                            Collider col = fallbackCols[fi];
                            if (col == null || _seenBlockColliders.Contains(col) || col.isTrigger || !col.enabled || !col.gameObject.activeInHierarchy)
                            {
                                continue;
                            }
                            if (((1 << col.gameObject.layer) & solidMask) == 0)
                            {
                                continue;
                            }
                            TryAppendColliderObb(col);
                        }
                    }
                }
            }
        }

        private bool TryAppendColliderObb(Collider col)
        {
            if (col == null)
            {
                return false;
            }

            Vector3 localCenter;
            Vector3 localSize;
            Transform colTf = col.transform;
            bool useWorldAabb = false;

            BoxCollider box = col as BoxCollider;
            if (box != null)
            {
                localCenter = box.center;
                localSize = box.size;
            }
            else
            {
                SphereCollider sphere = col as SphereCollider;
                if (sphere != null)
                {
                    localCenter = sphere.center;
                    float d = sphere.radius * 2f;
                    localSize = new Vector3(d, d, d);
                }
                else
                {
                    CapsuleCollider cap = col as CapsuleCollider;
                    if (cap != null)
                    {
                        localCenter = cap.center;
                        float d = cap.radius * 2f;
                        float h = Mathf.Max(cap.height, d);
                        if (cap.direction == 0)
                        {
                            localSize = new Vector3(h, d, d);
                        }
                        else if (cap.direction == 2)
                        {
                            localSize = new Vector3(d, d, h);
                        }
                        else
                        {
                            localSize = new Vector3(d, h, d);
                        }
                    }
                    else
                    {
                        MeshCollider mc = col as MeshCollider;
                        if (mc != null && mc.sharedMesh != null)
                        {
                            Bounds mb = mc.sharedMesh.bounds;
                            localCenter = mb.center;
                            localSize = mb.size;
                        }
                        else
                        {
                            localCenter = Vector3.zero;
                            localSize = Vector3.zero;
                            useWorldAabb = true;
                        }
                    }
                }
            }

            CationCannonTraverseLogic.Obb obb;
            if (!useWorldAabb)
            {
                Vector3 centerInSelf = transform.InverseTransformPoint(colTf.TransformPoint(localCenter));
                Vector3 vecX = transform.InverseTransformVector(colTf.TransformVector(new Vector3(localSize.x * 0.5f, 0f, 0f)));
                Vector3 vecY = transform.InverseTransformVector(colTf.TransformVector(new Vector3(0f, localSize.y * 0.5f, 0f)));
                Vector3 vecZ = transform.InverseTransformVector(colTf.TransformVector(new Vector3(0f, 0f, localSize.z * 0.5f)));

                float hx = vecX.magnitude;
                float hy = vecY.magnitude;
                float hz = vecZ.magnitude;
                if (hx < 1e-4f && hy < 1e-4f && hz < 1e-4f)
                {
                    return false;
                }

                obb = CationCannonTraverseLogic.Obb.Create(
                    new CationCannonTraverseLogic.Vec3(centerInSelf.x, centerInSelf.y, centerInSelf.z),
                    new CationCannonTraverseLogic.Vec3(vecX.x, vecX.y, vecX.z),
                    new CationCannonTraverseLogic.Vec3(vecY.x, vecY.y, vecY.z),
                    new CationCannonTraverseLogic.Vec3(vecZ.x, vecZ.y, vecZ.z),
                    hx, hy, hz);
            }
            else
            {
                Bounds wb = col.bounds;
                Vector3 c = transform.InverseTransformPoint(wb.center);
                Vector3 e = wb.extents;
                if (e.x < 1e-4f && e.y < 1e-4f && e.z < 1e-4f)
                {
                    return false;
                }
                Vector3 vx = transform.InverseTransformVector(new Vector3(e.x, 0f, 0f));
                Vector3 vy = transform.InverseTransformVector(new Vector3(0f, e.y, 0f));
                Vector3 vz = transform.InverseTransformVector(new Vector3(0f, 0f, e.z));
                obb = CationCannonTraverseLogic.Obb.Create(
                    new CationCannonTraverseLogic.Vec3(c.x, c.y, c.z),
                    new CationCannonTraverseLogic.Vec3(vx.x, vx.y, vx.z),
                    new CationCannonTraverseLogic.Vec3(vy.x, vy.y, vy.z),
                    new CationCannonTraverseLogic.Vec3(vz.x, vz.y, vz.z),
                    vx.magnitude, vy.magnitude, vz.magnitude);
            }

            float minY;
            float maxY;
            obb.GetYBounds(out minY, out maxY);
            if (maxY < CationCannonTraverseLogic.BroadPhaseMinY || minY > CationCannonTraverseLogic.BroadPhaseMaxY)
            {
                return false;
            }

            float dx = obb.Center.X - CationCannonTraverseLogic.TurretPivotX;
            float dz = obb.Center.Z - CationCannonTraverseLogic.TurretPivotZ;
            float maxSweep = CationCannonTraverseLogic.BroadPhaseSweepRadiusMeters + obb.Radius;
            if (dx * dx + dz * dz > maxSweep * maxSweep)
            {
                return false;
            }

            _hullObstacles.Add(obb);
            return true;
        }

        private static void EnableEmissionOnce(Material mat)
        {
            if (mat != null && mat.HasProperty("_EmissionColor"))
            {
                mat.EnableKeyword("_EMISSION");
            }
        }

        private void ApplyTurretPivotTransforms()
        {
            float recoil = RuntimeServices.HasClient ? _recoilOffset : 0f;
            if (!float.IsNaN(_lastAppliedYaw)
                && Mathf.Abs(_currentYawDeg - _lastAppliedYaw) < 0.001f
                && Mathf.Abs(_currentPitchDeg - _lastAppliedPitch) < 0.001f
                && Mathf.Abs(recoil - _lastAppliedRecoil) < 0.0005f)
            {
                return;
            }
            _lastAppliedYaw = _currentYawDeg;
            _lastAppliedPitch = _currentPitchDeg;
            _lastAppliedRecoil = recoil;

            if (turretYawPivot != null)
            {
                turretYawPivot.localRotation = Quaternion.Euler(0f, _currentYawDeg, 0f);
            }

            if (barrelPitchPivot != null)
            {
                barrelPitchPivot.localRotation = Quaternion.Euler(-_currentPitchDeg, 0f, 0f);
                Vector3 basePos = new Vector3(
                    CationCannonTraverseLogic.BarrelPivotRelX,
                    CationCannonTraverseLogic.BarrelPivotRelY,
                    CationCannonTraverseLogic.BarrelPivotRelZ);
                barrelPitchPivot.localPosition = basePos - barrelPitchPivot.localRotation * Vector3.forward * recoil;
            }
        }

        private bool UpdateHeavyTurretTracking(float dt, out float yawErr, out float pitchErr)
        {
            yawErr = 999f;
            pitchErr = 999f;

            if (_blockedSyncCooldown > 0f)
            {
                _blockedSyncCooldown = Mathf.Max(0f, _blockedSyncCooldown - dt);
            }

            bool prevBlocked = _isTraverseBlocked;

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
            else if (_hasTargetShip)
            {
                Vector3 shipAim;
                int shipBlocks;
                if (!ShipContextCompat.TryComputeShipWorldAimPoint(_targetShipId, out shipAim, out shipBlocks) || shipBlocks <= 0)
                {
                    _hasTargetShip = false;
                    _targetShipId = 0;
                    _targetLabel = string.Empty;
                }
                else
                {
                    _targetWorldPos = shipAim;
                }
            }

            bool canSlew = _switchOn && _isPowered && !_isGridTripped && (_hasTargetEntity || _hasTargetPosition || _hasTargetShip);
            bool needsPhysicsStep = canSlew
                || Mathf.Abs(_yawVelocityDeg) >= 0.01f
                || Mathf.Abs(_pitchVelocityDeg) >= 0.01f
                || _isCurrentPoseColliding;

            if (needsPhysicsStep)
            {
                _obstacleRefreshTimer += dt;
                RefreshHullObstacles(false);
            }

            if (!canSlew)
            {
                // 断电、关机或取消锁定时按惯性平稳刹停，且仍遵守船体物理碰撞限位；完全静止且无碰撞时跳过 OBB 求解
                if (needsPhysicsStep)
                {
                    CationCannonTraverseLogic.StepConstrainedCoast(
                        ref _currentYawDeg,
                        ref _currentPitchDeg,
                        ref _yawVelocityDeg,
                        ref _pitchVelocityDeg,
                        dt,
                        _hullObstacles,
                        _poseObbScratch,
                        out _isCurrentPoseColliding);
                }
                _isTraverseBlocked = false;
                _blockedTrackingTimer = 0f;
                if (RaftGameFacade.IsHost && _isTraverseBlocked != prevBlocked && _blockedSyncCooldown <= 0f)
                {
                    _blockedSyncCooldown = 0.25f;
                    IndustrialNetworkSync.BroadcastMachineState(this);
                }
                return false;
            }

            float desiredYaw;
            float desiredPitch;
            ComputeDesiredAnglesForWorldPoint(_targetWorldPos, out desiredYaw, out desiredPitch);

            float rawYawErr = Mathf.Abs(Mathf.DeltaAngle(_currentYawDeg, desiredYaw));
            float rawPitchErr = Mathf.Abs(desiredPitch - _currentPitchDeg);
            if (!_isTraverseBlocked
                && !_isCurrentPoseColliding
                && rawYawErr < 0.08f
                && rawPitchErr < 0.08f
                && Mathf.Abs(_yawVelocityDeg) < 0.1f
                && Mathf.Abs(_pitchVelocityDeg) < 0.1f)
            {
                yawErr = rawYawErr;
                pitchErr = rawPitchErr;
                return true;
            }

            bool isYawBlocked;
            bool isPitchBlocked;
            CationCannonTraverseLogic.StepConstrainedTurret(
                ref _currentYawDeg,
                ref _currentPitchDeg,
                desiredYaw,
                desiredPitch,
                ref _yawVelocityDeg,
                ref _pitchVelocityDeg,
                dt,
                _hullObstacles,
                _poseObbScratch,
                out isYawBlocked,
                out isPitchBlocked,
                out _isCurrentPoseColliding);

            _isTraverseBlocked = isYawBlocked || isPitchBlocked;
            if (RaftGameFacade.IsHost && _isTraverseBlocked != prevBlocked && _blockedSyncCooldown <= 0f)
            {
                _blockedSyncCooldown = 0.25f;
                IndustrialNetworkSync.BroadcastMachineState(this);
            }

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
                _phaseTimer = 0f;
                _blockedTrackingTimer = 0f;
                return;
            }

            if (_phase == CationCannonPhase.Tracking)
            {
                if (yawErr < 1.5f && pitchErr < 1.5f && !_isCurrentPoseColliding)
                {
                    _phase = CationCannonPhase.ChargingFire;
                    _phaseTimer = 0f;
                    _blockedTrackingTimer = 0f;
                    _chargeSequence++;
                    RuntimeServices.Vfx.PlayCationChargeCue(this, GetMuzzleWorldPosition());
                    IndustrialNetworkSync.BroadcastMachineState(this);
                }
                else
                {
                    if (_isTraverseBlocked && (yawErr >= 1.5f || pitchErr >= 1.5f))
                    {
                        _blockedTrackingTimer += dt;
                    }
                    else
                    {
                        _blockedTrackingTimer = 0f;
                    }

                    if (_blockedTrackingTimer >= BlockedAbortSeconds || _phaseTimer >= MaxFireAimTimeoutSeconds)
                    {
                        _phase = CationCannonPhase.Idle;
                        _phaseTimer = 0f;
                        _blockedTrackingTimer = 0f;
                        IndustrialNetworkSync.BroadcastMachineState(this);
                    }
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
                    // 若目标已阵亡/船体已不存在则自动解除锁定；否则保持持续追踪等待下一次发射
                    if (_hasTargetEntity && (_targetEntity == null || _targetEntity.IsDead))
                    {
                        _hasTargetEntity = false;
                        _targetEntity = null;
                        _targetEntityObjectIndex = 0u;
                        _targetLabel = string.Empty;
                        IndustrialNetworkSync.BroadcastMachineState(this);
                    }
                    else if (_hasTargetShip)
                    {
                        Vector3 shipAim;
                        int shipBlocks;
                        if (!ShipContextCompat.TryComputeShipWorldAimPoint(_targetShipId, out shipAim, out shipBlocks) || shipBlocks <= 0)
                        {
                            _hasTargetShip = false;
                            _targetShipId = 0;
                            _targetLabel = string.Empty;
                            IndustrialNetworkSync.BroadcastMachineState(this);
                        }
                    }
                }
            }
        }

        private struct HullDamageEntry
        {
            public Block Block;
            public float Distance;
            public int RawDamage;
            public bool IsFoundation;
            public float PosY;
        }

        private static int GetSolidHullMask()
        {
            int solidMask = LayerMasks.MASK_Block.value
                | LayerMasks.MASK_Obstruction.value
                | LayerMasks.MASK_GroundMask_Raft.value
                | (1 << 0);
            int ignoreRayLayer = LayerMask.NameToLayer("Ignore Raycast");
            int interactLayer = RaftGameFacade.InteractLayer;
            int excludedMask = LayerMasks.MASK_BuildQuad.value;
            if (ignoreRayLayer >= 0) excludedMask |= (1 << ignoreRayLayer);
            if (interactLayer >= 0) excludedMask |= (1 << interactLayer);
            return solidMask & ~excludedMask;
        }

        private static bool TryBuildWorldColliderObb(Collider col, out CationCannonTraverseLogic.Obb obb)
        {
            obb = default(CationCannonTraverseLogic.Obb);
            if (col == null)
            {
                return false;
            }

            Transform colTf = col.transform;
            Vector3 localCenter;
            Vector3 localSize;
            bool useWorldAabb = false;

            BoxCollider box = col as BoxCollider;
            if (box != null)
            {
                localCenter = box.center;
                localSize = box.size;
            }
            else
            {
                SphereCollider sphere = col as SphereCollider;
                if (sphere != null)
                {
                    localCenter = sphere.center;
                    float d = sphere.radius * 2f;
                    localSize = new Vector3(d, d, d);
                }
                else
                {
                    CapsuleCollider cap = col as CapsuleCollider;
                    if (cap != null)
                    {
                        localCenter = cap.center;
                        float d = cap.radius * 2f;
                        float h = Mathf.Max(cap.height, d);
                        if (cap.direction == 0)
                        {
                            localSize = new Vector3(h, d, d);
                        }
                        else if (cap.direction == 2)
                        {
                            localSize = new Vector3(d, d, h);
                        }
                        else
                        {
                            localSize = new Vector3(d, h, d);
                        }
                    }
                    else
                    {
                        MeshCollider mc = col as MeshCollider;
                        if (mc != null && mc.sharedMesh != null)
                        {
                            Bounds mb = mc.sharedMesh.bounds;
                            localCenter = mb.center;
                            localSize = mb.size;
                        }
                        else
                        {
                            localCenter = Vector3.zero;
                            localSize = Vector3.zero;
                            useWorldAabb = true;
                        }
                    }
                }
            }

            if (!useWorldAabb)
            {
                Vector3 centerWorld = colTf.TransformPoint(localCenter);
                Vector3 vecX = colTf.TransformVector(new Vector3(localSize.x * 0.5f, 0f, 0f));
                Vector3 vecY = colTf.TransformVector(new Vector3(0f, localSize.y * 0.5f, 0f));
                Vector3 vecZ = colTf.TransformVector(new Vector3(0f, 0f, localSize.z * 0.5f));
                float hx = vecX.magnitude;
                float hy = vecY.magnitude;
                float hz = vecZ.magnitude;
                if (hx < 1e-4f && hy < 1e-4f && hz < 1e-4f)
                {
                    return false;
                }
                obb = CationCannonTraverseLogic.Obb.Create(
                    new CationCannonTraverseLogic.Vec3(centerWorld.x, centerWorld.y, centerWorld.z),
                    new CationCannonTraverseLogic.Vec3(vecX.x, vecX.y, vecX.z),
                    new CationCannonTraverseLogic.Vec3(vecY.x, vecY.y, vecY.z),
                    new CationCannonTraverseLogic.Vec3(vecZ.x, vecZ.y, vecZ.z),
                    hx, hy, hz);
                return true;
            }

            Bounds wb = col.bounds;
            Vector3 e = wb.extents;
            if (e.x < 1e-4f && e.y < 1e-4f && e.z < 1e-4f)
            {
                return false;
            }
            obb = CationCannonTraverseLogic.Obb.Create(
                new CationCannonTraverseLogic.Vec3(wb.center.x, wb.center.y, wb.center.z),
                new CationCannonTraverseLogic.Vec3(1f, 0f, 0f),
                new CationCannonTraverseLogic.Vec3(0f, 1f, 0f),
                new CationCannonTraverseLogic.Vec3(0f, 0f, 1f),
                e.x, e.y, e.z);
            return true;
        }

        private static bool IsFoundationBlock(Block b)
        {
            if (b == null || b.buildableItem == null)
            {
                return false;
            }
            int idx = b.buildableItem.UniqueIndex;
            return Block.IsBlockIndexFoundation(idx) || Block.IsBlockIndexFoundationTriangular(idx);
        }

        private Vector3 ResolveBeamHullImpact(Vector3 muzzlePos, Vector3 intendedImpactPos, out Block directHitBlock)
        {
            directHitBlock = null;
            if (!HullDamageEnabled)
            {
                return intendedImpactPos;
            }

            Vector3 delta = intendedImpactPos - muzzlePos;
            float dist = delta.magnitude;
            if (dist < 0.5f)
            {
                return intendedImpactPos;
            }

            List<Block> placed = BlockCreator.GetPlacedBlocks();
            if (placed == null || placed.Count == 0)
            {
                return intendedImpactPos;
            }

            Vector3 dir = delta / dist;
            float maxT = Mathf.Min(dist + 2.0f, MaxRangeMeters);
            int solidMask = GetSolidHullMask();
            CationCannonTraverseLogic.Vec3 rayOrigin = new CationCannonTraverseLogic.Vec3(muzzlePos.x, muzzlePos.y, muzzlePos.z);
            CationCannonTraverseLogic.Vec3 rayDir = new CationCannonTraverseLogic.Vec3(dir.x, dir.y, dir.z);

            float bestT = maxT;
            Block bestBlock = null;
            const float broadSphereRadiusSq = 9.5f * 9.5f;

            for (int i = 0; i < placed.Count; i++)
            {
                Block b = placed[i];
                if (b == null || b == _selfBlock || !b.hasBeenPlaced || !b.gameObject.activeInHierarchy)
                {
                    continue;
                }
                if (b.transform == transform || b.transform.IsChildOf(transform))
                {
                    continue;
                }

                Vector3 toBlock = b.transform.position - muzzlePos;
                float proj = Vector3.Dot(toBlock, dir);
                if (proj < -9.5f || proj > bestT + 9.5f)
                {
                    continue;
                }
                float clampedProj = Mathf.Clamp(proj, 0f, bestT);
                Vector3 closest = muzzlePos + dir * clampedProj;
                if ((b.transform.position - closest).sqrMagnitude > broadSphereRadiusSq)
                {
                    continue;
                }

                _seenBlockColliders.Clear();
                bool testedAny = false;

                if (b.blockColliders != null && b.blockColliders.Length > 0)
                {
                    for (int bi = 0; bi < b.blockColliders.Length; bi++)
                    {
                        BoxCollider bc = b.blockColliders[bi];
                        if (bc == null || bc.isTrigger || !bc.gameObject.activeInHierarchy)
                        {
                            continue;
                        }
                        _seenBlockColliders.Add(bc);
                        testedAny = true;
                        CationCannonTraverseLogic.Obb obb;
                        float hitT;
                        if (TryBuildWorldColliderObb(bc, out obb) &&
                            CationCannonHullDamageLogic.TryIntersectRayObb(rayOrigin, rayDir, 0f, bestT, obb, out hitT) &&
                            hitT < bestT)
                        {
                            bestT = hitT;
                            bestBlock = b;
                        }
                    }
                }

                if (b.onoffColliders != null && b.onoffColliders.Length > 0)
                {
                    for (int oi = 0; oi < b.onoffColliders.Length; oi++)
                    {
                        Collider col = b.onoffColliders[oi];
                        if (col == null || _seenBlockColliders.Contains(col) || col.isTrigger || !col.enabled || !col.gameObject.activeInHierarchy)
                        {
                            continue;
                        }
                        if (((1 << col.gameObject.layer) & solidMask) == 0)
                        {
                            continue;
                        }
                        _seenBlockColliders.Add(col);
                        testedAny = true;
                        CationCannonTraverseLogic.Obb obb;
                        float hitT;
                        if (TryBuildWorldColliderObb(col, out obb) &&
                            CationCannonHullDamageLogic.TryIntersectRayObb(rayOrigin, rayDir, 0f, bestT, obb, out hitT) &&
                            hitT < bestT)
                        {
                            bestT = hitT;
                            bestBlock = b;
                        }
                    }
                }

                if (!testedAny)
                {
                    Collider[] fallbackCols = b.GetComponentsInChildren<Collider>(false);
                    if (fallbackCols != null)
                    {
                        for (int fi = 0; fi < fallbackCols.Length; fi++)
                        {
                            Collider col = fallbackCols[fi];
                            if (col == null || _seenBlockColliders.Contains(col) || col.isTrigger || !col.enabled || !col.gameObject.activeInHierarchy)
                            {
                                continue;
                            }
                            if (((1 << col.gameObject.layer) & solidMask) == 0)
                            {
                                continue;
                            }
                            CationCannonTraverseLogic.Obb obb;
                            float hitT;
                            if (TryBuildWorldColliderObb(col, out obb) &&
                                CationCannonHullDamageLogic.TryIntersectRayObb(rayOrigin, rayDir, 0f, bestT, obb, out hitT) &&
                                hitT < bestT)
                            {
                                bestT = hitT;
                                bestBlock = b;
                            }
                        }
                    }
                }
            }

            if (bestBlock != null)
            {
                directHitBlock = bestBlock;
                return muzzlePos + dir * bestT;
            }
            return intendedImpactPos;
        }

        private float ComputeDistanceToBlockWorld(Vector3 point, Block b, int solidMask)
        {
            CationCannonTraverseLogic.Vec3 pt = new CationCannonTraverseLogic.Vec3(point.x, point.y, point.z);
            float minDist = float.MaxValue;
            _seenBlockColliders.Clear();

            if (b.blockColliders != null && b.blockColliders.Length > 0)
            {
                for (int bi = 0; bi < b.blockColliders.Length; bi++)
                {
                    BoxCollider bc = b.blockColliders[bi];
                    if (bc == null || bc.isTrigger || !bc.gameObject.activeInHierarchy)
                    {
                        continue;
                    }
                    _seenBlockColliders.Add(bc);
                    CationCannonTraverseLogic.Obb obb;
                    if (TryBuildWorldColliderObb(bc, out obb))
                    {
                        float d = CationCannonHullDamageLogic.ComputePointToObbDistance(pt, obb);
                        if (d < minDist) minDist = d;
                    }
                }
            }

            if (b.onoffColliders != null && b.onoffColliders.Length > 0)
            {
                for (int oi = 0; oi < b.onoffColliders.Length; oi++)
                {
                    Collider col = b.onoffColliders[oi];
                    if (col == null || _seenBlockColliders.Contains(col) || col.isTrigger || !col.enabled || !col.gameObject.activeInHierarchy)
                    {
                        continue;
                    }
                    if (((1 << col.gameObject.layer) & solidMask) == 0)
                    {
                        continue;
                    }
                    _seenBlockColliders.Add(col);
                    CationCannonTraverseLogic.Obb obb;
                    if (TryBuildWorldColliderObb(col, out obb))
                    {
                        float d = CationCannonHullDamageLogic.ComputePointToObbDistance(pt, obb);
                        if (d < minDist) minDist = d;
                    }
                }
            }

            if (minDist == float.MaxValue)
            {
                Collider[] fallbackCols = b.GetComponentsInChildren<Collider>(false);
                if (fallbackCols != null)
                {
                    for (int fi = 0; fi < fallbackCols.Length; fi++)
                    {
                        Collider col = fallbackCols[fi];
                        if (col == null || _seenBlockColliders.Contains(col) || col.isTrigger || !col.enabled || !col.gameObject.activeInHierarchy)
                        {
                            continue;
                        }
                        if (((1 << col.gameObject.layer) & solidMask) == 0)
                        {
                            continue;
                        }
                        CationCannonTraverseLogic.Obb obb;
                        if (TryBuildWorldColliderObb(col, out obb))
                        {
                            float d = CationCannonHullDamageLogic.ComputePointToObbDistance(pt, obb);
                            if (d < minDist) minDist = d;
                        }
                    }
                }
            }

            if (minDist == float.MaxValue)
            {
                return Vector3.Distance(point, b.transform.position);
            }
            return minDist;
        }

        private void ApplyHullDamageHost(Vector3 impactPos, Block directHitBlock)
        {
            if (!HullDamageEnabled)
            {
                return;
            }

            List<Block> placed = BlockCreator.GetPlacedBlocks();
            if (placed == null || placed.Count == 0)
            {
                return;
            }

            float radius = HullSplashRadiusMeters;
            float directDmg = HullDirectDamage;
            float splashDmg = HullSplashDamage;
            float reinforcedMul = ReinforcedHullDamageMultiplier;
            bool preserveLastHost = PreserveLastHostFoundation;
            float broadRadiusSq = (radius + 9.0f) * (radius + 9.0f);
            int solidMask = GetSolidHullMask();

            int hostFoundationsRemaining = 0;
            List<HullDamageEntry> affected = new List<HullDamageEntry>(16);

            for (int i = 0; i < placed.Count; i++)
            {
                Block b = placed[i];
                if (b == null || !b.hasBeenPlaced || !b.gameObject.activeInHierarchy)
                {
                    continue;
                }

                bool isFoundation = IsFoundationBlock(b);
                if (preserveLastHost && isFoundation && ShipContextCompat.ResolveBlockShipId(b) == 0)
                {
                    hostFoundationsRemaining++;
                }

                if (b == _selfBlock || b.transform == transform || b.transform.IsChildOf(transform) || !b.canBeRemoved)
                {
                    continue;
                }

                bool isDirect = (b == directHitBlock);
                if (!isDirect && (b.transform.position - impactPos).sqrMagnitude > broadRadiusSq)
                {
                    continue;
                }

                float dist = ComputeDistanceToBlockWorld(impactPos, b, solidMask);
                int rawDamage = CationCannonHullDamageLogic.ComputeHullBlockDamage(
                    dist,
                    radius,
                    isDirect,
                    directDmg,
                    splashDmg,
                    b.Reinforced,
                    reinforcedMul);
                if (rawDamage <= 0)
                {
                    continue;
                }

                HullDamageEntry entry = new HullDamageEntry();
                entry.Block = b;
                entry.Distance = dist;
                entry.RawDamage = rawDamage;
                entry.IsFoundation = isFoundation;
                entry.PosY = b.transform.position.y;
                affected.Add(entry);
            }

            if (affected.Count == 0)
            {
                return;
            }

            // 自上而下排序：先损毁非地基上层构件，再按高度降序、距离升序处理
            affected.Sort(delegate (HullDamageEntry a, HullDamageEntry b)
            {
                if (a.IsFoundation != b.IsFoundation)
                {
                    return a.IsFoundation ? 1 : -1;
                }
                int cmpY = b.PosY.CompareTo(a.PosY);
                if (cmpY != 0)
                {
                    return cmpY;
                }
                return a.Distance.CompareTo(b.Distance);
            });

            int damagedCount = 0;
            int destroyedCount = 0;
            HashSet<ushort> hitShips = new HashSet<ushort>();
            HashSet<ushort> dirtyShips = new HashSet<ushort>();

            for (int i = 0; i < affected.Count; i++)
            {
                HullDamageEntry e = affected[i];
                Block b = e.Block;
                if (b == null || b.gameObject == null || !b.gameObject.activeInHierarchy)
                {
                    continue;
                }

                ushort targetShipId = ShipContextCompat.ResolveBlockShipId(b);
                int appliedDamage;
                bool directRemove;
                bool willDestroy;
                int nextHostFoundations;

                CationCannonHullDamageLogic.ResolveAppliedDamage(
                    e.RawDamage,
                    b.Health,
                    b.MaxHealth,
                    e.IsFoundation,
                    targetShipId,
                    preserveLastHost,
                    hostFoundationsRemaining,
                    out appliedDamage,
                    out directRemove,
                    out willDestroy,
                    out nextHostFoundations);

                hostFoundationsRemaining = nextHostFoundations;

                if (directRemove || (appliedDamage > 0 && willDestroy))
                {
                    PendingHullDestruction pending = new PendingHullDestruction();
                    pending.Block = b;
                    pending.ShipId = targetShipId;
                    pending.DirectRemove = directRemove;
                    pending.AppliedDamage = appliedDamage;
                    _pendingHullDestructions.Enqueue(pending);
                    destroyedCount++;
                    if (!directRemove)
                    {
                        damagedCount++;
                    }
                    hitShips.Add(targetShipId);
                }
                else if (appliedDamage > 0)
                {
                    b.Damage(appliedDamage);
                    damagedCount++;
                    hitShips.Add(targetShipId);
                    dirtyShips.Add(targetShipId);
                    if (b != null && b.gameObject != null && b.gameObject.activeInHierarchy && b.Health > 0)
                    {
                        BlockCreator.UpdateHealthNetwork(b);
                    }
                }
            }

            foreach (ushort sid in dirtyShips)
            {
                if (sid != 0)
                {
                    ShipContextCompat.MarkShipDirty(sid);
                }
            }

            if (_pendingHullDestructions.Count > 0)
            {
                _hullDestructionTimer = 0f;
                ProcessPendingHullDestructionsHost(HullDestructionMaxPerBatch);
            }

            if (damagedCount > 0 || destroyedCount > 0)
            {
                ModLog.Info(string.Format(
                    "[IndustrialRaft] CationCannon hull strike damaged {0} block(s), destroyed {1} block(s) across {2} ship(s).",
                    damagedCount, destroyedCount, hitShips.Count));
            }
        }

        private void ProcessPendingHullDestructionsHost(int maxCount)
        {
            if (!RaftGameFacade.IsHost || _pendingHullDestructions.Count == 0 || maxCount <= 0)
            {
                return;
            }

            _batchDirtyShips.Clear();
            int processed = 0;
            int iterations = 0;
            int maxIterations = maxCount * 4;

            while (_pendingHullDestructions.Count > 0 && processed < maxCount && iterations < maxIterations)
            {
                iterations++;
                PendingHullDestruction item = _pendingHullDestructions.Dequeue();
                Block b = item.Block;
                if (b == null || b.gameObject == null || !b.gameObject.activeInHierarchy || !b.hasBeenPlaced)
                {
                    continue;
                }

                if (item.DirectRemove)
                {
                    BlockCreator.RemoveBlockNetwork(b, null, true);
                }
                else if (item.AppliedDamage > 0)
                {
                    b.Damage(item.AppliedDamage);
                }

                processed++;
                _batchDirtyShips.Add(item.ShipId);
            }

            if (_batchDirtyShips.Count > 0)
            {
                foreach (ushort sid in _batchDirtyShips)
                {
                    ShipContextCompat.InvalidateShipAimCache(sid);
                    if (sid != 0)
                    {
                        ShipContextCompat.MarkShipDirty(sid);
                    }
                }
            }
        }

        private void ExecuteCationStrikeHost()
        {
            Vector3 muzzlePos = GetMuzzleWorldPosition();
            Vector3 impactPos = _targetWorldPos;

            // 若为实体或船体追踪，确保命中当前最新位置
            if (_hasTargetEntity && _targetEntity != null && !_targetEntity.IsDead)
            {
                impactPos = _targetEntity.transform.position + Vector3.up * 0.6f;
            }
            else if (_hasTargetShip)
            {
                Vector3 shipAim;
                int shipBlocks;
                if (ShipContextCompat.TryComputeShipWorldAimPoint(_targetShipId, out shipAim, out shipBlocks) && shipBlocks > 0)
                {
                    impactPos = shipAim;
                }
            }

            Block directHitBlock;
            impactPos = ResolveBeamHullImpact(muzzlePos, impactPos, out directHitBlock);

            _shotSequence++;
            _lastShotTargetWorld = impactPos;
            _recoilOffset = 0.72f;

            SpawnCationBeamVfx(muzzlePos, impactPos);
            ApplyCationDamageHost(impactPos, directHitBlock);

            // 立即向所有客机同步本次开火状态与视觉序列
            IndustrialNetworkSync.BroadcastMachineState(this);
        }

        private void ApplyCationDamageHost(Vector3 impactPos, Block directHitBlock)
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

            // 3. 对主船与 MultiRaft 客机船体施加直击与爆轰溅射毁伤
            ApplyHullDamageHost(impactPos, directHitBlock);

            ModLog.Info(string.Format(
                "[IndustrialRaft] CationCannon fired at '{0}' ({1}), hit {2} entity(s).",
                _targetLabel, impactPos, damaged.Count));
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

        internal Vector3 GetMuzzleWorldPosition()
        {
            if (muzzlePoint != null)
            {
                return muzzlePoint.position;
            }
            return transform.position + Vector3.up * 3.0f + transform.forward * 3.8f;
        }

        private void SpawnCationBeamVfx(Vector3 startPos, Vector3 endPos)
        {
            if (RuntimeServices.HasClient)
            {
                // 射击完成后先等待一段时间（热量传导蓄热），再展开 3 瓣装甲散热盖板并喷出高压冷却蒸汽
                _ventDelayTimer = VentStartDelay;
                _ventSteamTimer = 0f;
            }

            RuntimeServices.Vfx.PlayCationFire(this, endPos, _hasTargetEntity || _hasTargetPosition || _hasTargetShip);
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
            int bubbleCount = boilAmount > 0.3f ? BubbleSeedsU.Length : 5;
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

            float bubbleWrapHeight = Mathf.Max(0.12f, fillLevel);
            float rad = boilAmount > 0.3f ? 0.042f : 0.024f;
            float radSq = rad * rad;
            float invRad = 1f / rad;
            for (int bi = 0; bi < bubbleCount; bi++)
            {
                _bubbleU[bi] = BubbleSeedsU[bi] + 0.028f * Mathf.Sin(t * 4.5f + bi * 1.7f);
                _bubbleV[bi] = Mathf.Repeat(BubbleSeedsPhase[bi] + t * BubbleSeedsSpeed[bi] * bubbleSpeedMul, bubbleWrapHeight);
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
                        float du = Mathf.Abs(u - _bubbleU[bi]);
                        if (du > 0.5f) du = 1f - du;
                        float dv = v - _bubbleV[bi];
                        float dist2 = du * du + dv * dv;
                        if (dist2 < radSq)
                        {
                            float bt = 1f - Mathf.Sqrt(dist2) * invRad;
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
            if (!RuntimeServices.HasClient)
            {
                return;
            }

            Camera cam = Helper.MainCamera;
            if (dt > 0f && cam != null && _phase == CationCannonPhase.Idle && _ventDelayTimer <= 0f && _ventSteamTimer <= 0f)
            {
                if ((cam.transform.position - transform.position).sqrMagnitude > 40f * 40f)
                {
                    return;
                }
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
                _coilGlowCoreMat.SetColor("_EmissionColor", new Color(1.00f, 0.94f, 0.74f, 1f) * (coreIntensity * 1.45f));
            }
            if (_coilGlowMidMat != null && _coilGlowMidMat.HasProperty("_EmissionColor"))
            {
                _coilGlowMidMat.SetColor("_EmissionColor", new Color(1.00f, 0.44f, 0.08f, 1f) * (coreIntensity * 1.10f));
            }
            if (_coilGlowEdgeMat != null && _coilGlowEdgeMat.HasProperty("_EmissionColor"))
            {
                _coilGlowEdgeMat.SetColor("_EmissionColor", new Color(0.68f, 0.10f, 0.04f, 1f) * (coreIntensity * 0.72f));
            }
            // 中央等离子导轨：冰蓝辉光
            if (_ionChannelMat != null && _ionChannelMat.HasProperty("_EmissionColor"))
            {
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
                float targetInterval = (boilAmount > 0.2f || stateChanged) ? 0.10f : 0.45f;
                bool withinView = true;
                if (dt > 0f && cam != null)
                {
                    Vector3 camDelta = cam.transform.position - transform.position;
                    if (camDelta.sqrMagnitude > 25f * 25f)
                    {
                        withinView = false;
                    }
                }
                if (dt <= 0f || (withinView && _waterTexTimer >= targetInterval))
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
                else if (_isTraverseBlocked && _switchOn && _isPowered && !_isGridTripped)
                {
                    float flash = Mathf.PingPong(Time.time * 4.5f, 1f) > 0.45f ? 1.25f : 0.35f;
                    baseCol = new Color(1.0f, 0.44f, 0.12f, 1f);
                    emisCol = new Color(1.0f, 0.32f, 0.06f, 1f) * flash;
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
            if (!_isPlaced || RaftGameFacade.IsAnyMenuOpen)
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

            if (RaftGameFacade.IsButtonDown("Interact"))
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
                    }
                }
                else if (rejectedSaltWater)
                {
                }
                else
                {
                    string fb;
                    IndustrialNetworkSync.RequestMachineCommand(this, "toggle", null, out fb);
                }
            }

            if (canPourWater)
            {
                RaftGameFacade.ShowInteractPrompt(LocalizationStore.T("hud.fluid.prompt_pour"));
            }
            else
            {
                RaftGameFacade.ShowInteractPrompt(_switchOn
                    ? LocalizationStore.T("hud.cannon.prompt_off")
                    : LocalizationStore.T("hud.cannon.prompt_on"));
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
            toastMessage = null;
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
