using System;
using System.Collections.Generic;
using System.Globalization;
using IndustrialRaft.Compat;
using IndustrialRaft.Core;
using IndustrialRaft.Systems;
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
    public class CationCannonNode : MonoBehaviour, IRaycastable, IStatefulMachine
    {
        public const string TypeId = "CANNON";
        public const float ChargingPowerW = 320f;
        public const float StandbyPowerW = 20f;
        public const float ChargeDurationSeconds = 10.0f;
        public const float MaxRangeMeters = 500f;
        public const float DirectDamage = 500f;
        public const float SplashDamage = 220f;
        public const float SplashRadiusMeters = 12f;

        // 4x6 甲板 (6.0m x 9.0m)，2 层高 (4.84m)
        public const float FootprintWidth = 6.0f;
        public const float FootprintDepth = 9.0f;
        public const float StructureHeight = 4.84f;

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

        private bool _hasTargetEntity;
        private uint _targetEntityObjectIndex;
        private Network_Entity _targetEntity;
        private Vector3 _targetWorldPos;
        private string _targetLabel = string.Empty;

        private float _currentYawDeg;
        private float _currentPitchDeg = 12f;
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

        private const float VentSteamDuration = 3.8f;
        private float _ventSteamTimer;
        private float _ventOpenAmount;

        private bool _isHovered;
        private string _feedbackMessage;
        private float _feedbackTimer;

        // 供联机同步触发视觉特效的序列号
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
            return new List<CationCannonNode>(ActiveCannons);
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
            UpdateVisuals(0f);

            if (IndustrialRaftPlugin.Log != null)
            {
                IndustrialRaftPlugin.Log.LogInfo("[IndustrialRaft] CationCannon placed (4x6x2).");
            }
        }

        private void OnDestroy()
        {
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
                _hasTargetEntity = false;
                _targetEntity = null;
                _targetLabel = string.Empty;
            }
            if (changed)
            {
                UpdateVisuals(0f);
            }
        }

        public string GetCompactStatusText()
        {
            if (_isGridTripped) return "电网跳闸";
            if (!_switchOn) return "已关机";
            if (!_isPowered) return "缺电";
            if (_phase == CationCannonPhase.Tracking) return "伺服瞄准中";
            if (_phase == CationCannonPhase.ChargingFire) return "阳离子聚能发射";
            if (_capacitorCharge < 0.999f)
            {
                return string.Format("充能中 {0:0}%", _capacitorCharge * 100f);
            }
            return "就绪 (100%)";
        }

        public string GetStatusLabel()
        {
            if (_isGridTripped)
            {
                return "舰载阳离子炮 [电网过载跳闸] | 按 E 合闸复位";
            }
            if (!_switchOn)
            {
                return string.Format("舰载阳离子炮 [已关机 | 电容 {0:0}%] | 按 E 开机", _capacitorCharge * 100f);
            }
            if (!_isPowered)
            {
                return string.Format("舰载阳离子炮 [电力不足 需 {0:0}W | 电容 {1:0}%] | 按 E 关机", EffectiveDemandPowerW, _capacitorCharge * 100f);
            }
            return string.Format(
                "舰载阳离子炮 [{0} | {1:0}W | 伤害 {2:0}+{3:0}溅射] | 由相控阵雷达终端控制开火 | 按 E 开关机",
                GetCompactStatusText(), EffectiveDemandPowerW, DirectDamage, SplashDamage);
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
            args["lbl"] = label ?? "指定坐标";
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
            data["yaw"] = _currentYawDeg.ToString("F1", CultureInfo.InvariantCulture);
            data["pit"] = _currentPitchDeg.ToString("F1", CultureInfo.InvariantCulture);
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
            _currentYawDeg = StateCodec.GetFloat(data, "yaw", _currentYawDeg);
            _currentPitchDeg = StateCodec.GetFloat(data, "pit", _currentPitchDeg);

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
                    _hasTargetEntity = false;
                    _targetEntity = null;
                }
                PowerGridManager.RecalculatePowerGrid(0f);
                UpdateVisuals(0f);
                feedback = _switchOn ? "舰载阳离子炮已开机" : "舰载阳离子炮已关机";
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
                    feedback = "锁定失败：目标生物已消失或已死亡";
                    return false;
                }

                float dist = Vector3.Distance(transform.position, target.transform.position);
                if (dist > MaxRangeMeters + 25f)
                {
                    feedback = string.Format("目标超出阳离子炮最大射程（{0:0}m > {1:0}m）", dist, MaxRangeMeters);
                    return false;
                }

                _hasTargetEntity = true;
                _targetEntityObjectIndex = eid;
                _targetEntity = target;
                _targetWorldPos = target.transform.position + Vector3.up * 0.6f;
                string bioLbl;
                _targetLabel = (args.TryGetValue("lbl", out bioLbl) && !string.IsNullOrEmpty(bioLbl)) ? bioLbl : "生物目标";
                _phase = CationCannonPhase.Tracking;
                _phaseTimer = 0f;
                feedback = string.Format("阳离子炮已锁定 [{0}]（{1:0}m），伺服瞄准中...", _targetLabel, dist);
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
                    feedback = string.Format("坐标超出阳离子炮射程（{0:0}m > {1:0}m）", dist, MaxRangeMeters);
                    return false;
                }

                _hasTargetEntity = false;
                _targetEntityObjectIndex = 0u;
                _targetEntity = null;
                _targetWorldPos = worldPos;
                string posLbl;
                _targetLabel = (args.TryGetValue("lbl", out posLbl) && !string.IsNullOrEmpty(posLbl)) ? posLbl : "指定坐标";
                _phase = CationCannonPhase.Tracking;
                _phaseTimer = 0f;
                feedback = string.Format("阳离子炮已锁定坐标 [{0}]（{1:0}m），准备轰击...", _targetLabel, dist);
                return true;
            }

            return false;
        }

        private bool CanAcceptFireOrder(out string reason)
        {
            if (!_isPlaced)
            {
                reason = "阳离子炮未就位";
                return false;
            }
            if (_isGridTripped)
            {
                reason = "电网过载跳闸，请先合闸复位";
                return false;
            }
            if (!_switchOn)
            {
                reason = "阳离子炮处于关机状态";
                return false;
            }
            if (!_isPowered)
            {
                reason = "电网供电不足，无法发射";
                return false;
            }
            if (_phase != CationCannonPhase.Idle)
            {
                reason = "阳离子炮正在执行当前打击任务";
                return false;
            }
            if (_capacitorCharge < 0.999f)
            {
                reason = string.Format("高能电容充能未完成（{0:0}%）", _capacitorCharge * 100f);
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
            if (_switchOn && _isPowered && !_isGridTripped && _phase == CationCannonPhase.Idle && _capacitorCharge < 1f)
            {
                _capacitorCharge = Mathf.Min(1f, _capacitorCharge + dt / ChargeDurationSeconds);
            }

            // 2. 房主权威火控状态机
            if (RaftGameFacade.IsHost && _phase != CationCannonPhase.Idle)
            {
                TickFireControlHost(dt);
            }

            if (_recoilOffset > 0f)
            {
                _recoilOffset = Mathf.MoveTowards(_recoilOffset, 0f, dt * 1.4f);
            }

            UpdateVisuals(dt);
        }

        private void TickFireControlHost(float dt)
        {
            _phaseTimer += dt;

            if (_hasTargetEntity)
            {
                if (_targetEntity == null || _targetEntity.IsDead)
                {
                    _phase = CationCannonPhase.Idle;
                    _hasTargetEntity = false;
                    _targetEntity = null;
                    _targetLabel = string.Empty;
                    return;
                }
                _targetWorldPos = _targetEntity.transform.position + Vector3.up * 0.6f;
            }

            Vector3 aimOrigin = barrelPitchPivot != null ? barrelPitchPivot.position : (transform.position + Vector3.up * 2.8f);
            Vector3 toTargetWorld = _targetWorldPos - aimOrigin;
            Vector3 toTargetLocal = transform.InverseTransformDirection(toTargetWorld);

            float desiredYaw = Mathf.Atan2(toTargetLocal.x, toTargetLocal.z) * Mathf.Rad2Deg;
            float horizDist = Mathf.Sqrt(toTargetLocal.x * toTargetLocal.x + toTargetLocal.z * toTargetLocal.z);
            float desiredPitch = Mathf.Clamp(Mathf.Atan2(toTargetLocal.y, Mathf.Max(0.1f, horizDist)) * Mathf.Rad2Deg, -12f, 65f);

            _currentYawDeg = Mathf.MoveTowardsAngle(_currentYawDeg, desiredYaw, 115f * dt);
            _currentPitchDeg = Mathf.MoveTowards(_currentPitchDeg, desiredPitch, 75f * dt);

            float yawErr = Mathf.Abs(Mathf.DeltaAngle(_currentYawDeg, desiredYaw));
            float pitchErr = Mathf.Abs(_currentPitchDeg - desiredPitch);

            if (_phase == CationCannonPhase.Tracking)
            {
                if ((yawErr < 2.0f && pitchErr < 2.0f) || _phaseTimer >= 2.2f)
                {
                    _phase = CationCannonPhase.ChargingFire;
                    _phaseTimer = 0f;
                }
            }
            else if (_phase == CationCannonPhase.ChargingFire)
            {
                if (_phaseTimer >= 0.45f)
                {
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
                    _hasTargetEntity = false;
                    _targetEntity = null;
                    _targetLabel = string.Empty;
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
            // 发射完毕后主动展开 3 瓣外侧装甲板散热隔栅并喷出高压冷却蒸汽
            _ventSteamTimer = VentSteamDuration;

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

            // 炮管保持闭合固定；发射完毕后翻开三片装甲散热盖板（48°）并喷出高压冷却蒸汽
            if (_ventSteamTimer > 0f && dt > 0f)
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

            // 炮管前部变压器散热翅片：待机深枪灰，发射后烧至炽热赤红并随冷却回落
            if (_frontHeatFinMats != null)
            {
                float heatT = _ventSteamTimer > 0f
                    ? Mathf.Clamp01(_ventSteamTimer / VentSteamDuration)
                    : 0f;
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

            // 玻璃冷却管内部液体：发射后剧烈沸腾并迅速蒸发为空管（fill=0），随后随充能逐渐重新灌满（0→1）
            if (_coolantWaterTex != null && _coolantWaterMats != null)
            {
                float fillLevel;
                float boilAmount;
                if (_ventSteamTimer > 0f)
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
                    fillLevel = Mathf.Clamp01(_capacitorCharge);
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

            if (MyInput.GetButtonDown("Interact"))
            {
                if (_isGridTripped)
                {
                    string msg;
                    IndustrialNetworkSync.RequestBreakerReset(PowerEndpoint.FromCationCannon(this), out msg);
                    _feedbackMessage = msg;
                    _feedbackTimer = 2.0f;
                }
                else
                {
                    string fb;
                    IndustrialNetworkSync.RequestMachineCommand(this, "toggle", null, out fb);
                    _feedbackMessage = !string.IsNullOrEmpty(fb) ? fb : (_switchOn ? "舰载阳离子炮已开机" : "舰载阳离子炮已关机");
                    _feedbackTimer = 1.6f;
                }
            }

            string text = !string.IsNullOrEmpty(_feedbackMessage) ? _feedbackMessage : GetStatusLabel();
            RaftGameFacade.ShowToast(text, 2);
        }

        public void OnRayEnter()
        {
            _isHovered = true;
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

    /// <summary>
    /// 阳离子炮发射光束 + 视线无遮挡 2D 赛璐璐红黑白二值化反色冲击帧 + 2D 硬边缘 EVA 十字光柱爆炸。
    /// </summary>
    internal class CationBeamVfx : MonoBehaviour
    {
        private const float BeamTravelDuration = 0.14f;
        private const float BeamHitDelay = 0.50f;
        private const float ImpactFrameDuration = 0.36f;
        private const float BeamLifetime = 1.45f;

        private float _age;
        private Vector3 _startPos;
        private Vector3 _endPos;
        private bool _impactChecked;
        private bool _explosionSpawned;

        private LineRenderer _coreBeam;
        private LineRenderer _midBeam;
        private LineRenderer _outerBeam;
        private Transform _muzzleSphere;
        private Transform _impactChargeSphere;
        private Material _coreMat;
        private Material _midMat;
        private Material _outerMat;
        private Material _muzzleMat;
        private Material _chargeOutlineMat;
        private Transform _impactChargeOutline;

        private static Material CreateFlatUnlitMat(string name, Color color)
        {
            Shader sh = Shader.Find("Unlit/Color");
            if (sh == null) sh = Shader.Find("Sprites/Default");
            Material m = new Material(sh);
            m.name = name;
            m.color = color;
            return m;
        }

        public void Initialize(Vector3 startPos, Vector3 endPos)
        {
            _startPos = startPos;
            _endPos = endPos;

            // 严格压缩色彩空间：纯白核心 + 猩红中层 + 深黑墨线外轮廓（2D 硬边缘无渐变）
            _coreMat = CreateFlatUnlitMat("IR_CationBeam_WhiteCore", Color.white);
            _midMat = CreateFlatUnlitMat("IR_CationBeam_CrimsonMid", new Color(0.90f, 0.07f, 0.11f, 1f));
            _outerMat = CreateFlatUnlitMat("IR_CationBeam_InkOutline", new Color(0.03f, 0.02f, 0.03f, 1f));

            _coreBeam = gameObject.AddComponent<LineRenderer>();
            _coreBeam.positionCount = 2;
            _coreBeam.SetPosition(0, startPos);
            _coreBeam.SetPosition(1, startPos);
            _coreBeam.startWidth = 0.48f;
            _coreBeam.endWidth = 0.36f;
            _coreBeam.material = _coreMat;
            _coreBeam.startColor = Color.white;
            _coreBeam.endColor = Color.white;

            GameObject midObj = new GameObject("MidBeam");
            midObj.transform.SetParent(transform, false);
            _midBeam = midObj.AddComponent<LineRenderer>();
            _midBeam.positionCount = 2;
            _midBeam.SetPosition(0, startPos);
            _midBeam.SetPosition(1, startPos);
            _midBeam.startWidth = 1.28f;
            _midBeam.endWidth = 1.02f;
            _midBeam.material = _midMat;
            _midBeam.startColor = new Color(0.90f, 0.07f, 0.11f, 1f);
            _midBeam.endColor = new Color(0.90f, 0.07f, 0.11f, 1f);

            GameObject outerObj = new GameObject("OuterBeam");
            outerObj.transform.SetParent(transform, false);
            _outerBeam = outerObj.AddComponent<LineRenderer>();
            _outerBeam.positionCount = 2;
            _outerBeam.SetPosition(0, startPos);
            _outerBeam.SetPosition(1, startPos);
            _outerBeam.startWidth = 1.68f;
            _outerBeam.endWidth = 1.38f;
            _outerBeam.material = _outerMat;
            _outerBeam.startColor = new Color(0.03f, 0.02f, 0.03f, 1f);
            _outerBeam.endColor = new Color(0.03f, 0.02f, 0.03f, 1f);

            _muzzleMat = CreateFlatUnlitMat("IR_CationMuzzleFlash", Color.white);
            _chargeOutlineMat = CreateFlatUnlitMat("IR_CationChargeCrimson", new Color(0.90f, 0.07f, 0.11f, 1f));

            GameObject muzzleObj = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(muzzleObj.GetComponent<Collider>());
            muzzleObj.transform.SetParent(transform, false);
            muzzleObj.transform.position = startPos;
            muzzleObj.transform.localScale = Vector3.one * 2.1f;
            muzzleObj.GetComponent<Renderer>().sharedMaterial = _muzzleMat;
            _muzzleSphere = muzzleObj.transform;

            GameObject chargeObj = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(chargeObj.GetComponent<Collider>());
            chargeObj.transform.SetParent(transform, false);
            chargeObj.transform.position = endPos;
            chargeObj.transform.localScale = Vector3.zero;
            chargeObj.GetComponent<Renderer>().sharedMaterial = _muzzleMat;
            _impactChargeSphere = chargeObj.transform;

            GameObject chargeOutObj = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(chargeOutObj.GetComponent<Collider>());
            chargeOutObj.transform.SetParent(transform, false);
            chargeOutObj.transform.position = endPos;
            chargeOutObj.transform.localScale = Vector3.zero;
            chargeOutObj.GetComponent<Renderer>().sharedMaterial = _chargeOutlineMat;
            _impactChargeOutline = chargeOutObj.transform;
        }

        private void Update()
        {
            _age += Time.deltaTime;

            // 0.00s -> 0.14s: 光束自炮口高速贯射至落点；0.14s -> 0.50s: 持续轰击并压缩聚能
            float travelT = Mathf.Clamp01(_age / BeamTravelDuration);
            Vector3 tipPos = Vector3.Lerp(_startPos, _endPos, travelT);
            if (_coreBeam != null) _coreBeam.SetPosition(1, tipPos);
            if (_midBeam != null) _midBeam.SetPosition(1, tipPos);
            if (_outerBeam != null) _outerBeam.SetPosition(1, tipPos);

            // 1. 0.50s 光束命中引爆瞬间：检测本地玩家是否视野内且无遮挡直视命中点
            if (!_impactChecked && _age >= BeamHitDelay)
            {
                _impactChecked = true;
                Vector2 impactUv;
                if (CanLocalPlayerSeeImpactPoint(_endPos, out impactUv))
                {
                    CationImpactFrameOverlay.Trigger(impactUv, ImpactFrameDuration);
                }
            }

            // 2. 冲击帧结束瞬间（0.50s + 0.36s = 0.86s）：爆炸点升起巨大的 2D 赛璐璐 EVA 十字光柱爆炸
            float explosionTime = BeamHitDelay + ImpactFrameDuration;
            if (!_explosionSpawned && _age >= explosionTime)
            {
                _explosionSpawned = true;
                GameObject crossObj = new GameObject("IR_CationEvaCrossExplosion");
                CationEvaCrossExplosion cross = crossObj.AddComponent<CationEvaCrossExplosion>();
                cross.Initialize(_endPos);
            }

            // 硬朗干脆的宽度收缩曲线（冲击帧期间保持极强张力，爆发后锐利收窄）
            float widthMul;
            if (_age < explosionTime)
            {
                widthMul = 1.0f + 0.10f * Mathf.Sign(Mathf.Sin(_age * 46f));
            }
            else
            {
                float fadeT = Mathf.Clamp01((_age - explosionTime) / Mathf.Max(0.05f, BeamLifetime - explosionTime));
                widthMul = Mathf.Pow(1f - fadeT, 1.8f);
            }

            if (_coreBeam != null)
            {
                _coreBeam.startWidth = 0.48f * widthMul;
                _coreBeam.endWidth = 0.36f * widthMul;
            }
            if (_midBeam != null)
            {
                _midBeam.startWidth = 1.28f * widthMul;
                _midBeam.endWidth = 1.02f * widthMul;
            }
            if (_outerBeam != null)
            {
                _outerBeam.startWidth = 1.68f * widthMul;
                _outerBeam.endWidth = 1.38f * widthMul;
            }
            if (_muzzleSphere != null)
            {
                _muzzleSphere.localScale = Vector3.one * Mathf.Max(0.01f, 2.2f * widthMul);
            }
            if (_impactChargeSphere != null && _impactChargeOutline != null)
            {
                if (_age < BeamTravelDuration || _age >= explosionTime)
                {
                    _impactChargeSphere.localScale = Vector3.zero;
                    _impactChargeOutline.localScale = Vector3.zero;
                }
                else
                {
                    float buildT = Mathf.Clamp01((_age - BeamTravelDuration) / (BeamHitDelay - BeamTravelDuration));
                    float s = Mathf.Lerp(1.4f, 5.4f, buildT);
                    _impactChargeSphere.localScale = Vector3.one * s;
                    _impactChargeOutline.localScale = Vector3.one * (s * 1.28f);
                }
            }

            if (_age >= BeamLifetime && _explosionSpawned)
            {
                Destroy(gameObject);
            }
        }

        private static bool CanLocalPlayerSeeImpactPoint(Vector3 worldPos, out Vector2 impactUv)
        {
            impactUv = new Vector2(0.5f, 0.5f);
            Camera cam = Camera.main;
            if (cam == null)
            {
                return false;
            }

            Vector3 vp = cam.WorldToViewportPoint(worldPos);
            if (vp.z <= 0.5f || vp.x < -0.05f || vp.x > 1.05f || vp.y < -0.05f || vp.y > 1.05f)
            {
                return false;
            }

            impactUv = new Vector2(Mathf.Clamp01(vp.x), Mathf.Clamp01(vp.y));

            // 忽略 Trigger、水体、射线交互层与玩家自身碰撞体，检查是否被实体地形/建筑遮挡
            int ignoreMask = (1 << 2) | (1 << 4); // Ignore Raycast & Water
            int rayLayer = LayerMask.NameToLayer("RaycastInteractable");
            if (rayLayer >= 0) ignoreMask |= (1 << rayLayer);
            int playerLayer = LayerMask.NameToLayer("Player");
            if (playerLayer >= 0) ignoreMask |= (1 << playerLayer);
            int mask = ~ignoreMask;

            Vector3 camPos = cam.transform.position;
            RaycastHit hit;
            if (Physics.Linecast(camPos, worldPos, out hit, mask, QueryTriggerInteraction.Ignore))
            {
                float distToImpact = Vector3.Distance(hit.point, worldPos);
                if (distToImpact > 3.2f)
                {
                    return false;
                }
            }

            return true;
        }
    }

    /// <summary>
    /// 调试面板专用的冲击帧单阶段预览模式（可将黑帧、白帧、红帧分开直接显示）。
    /// </summary>
    internal enum ImpactFramePreviewMode
    {
        None = 0,
        BlackPhase = 1,   // Beat 1：正相二值化（黑帧）
        WhitePhase = 2,   // Beat 2：黑白反色（白帧）
        CrimsonPhase = 3  // Beat 3：猩红过曝定格（红帧）
    }

    /// <summary>
    /// 硬核 2D 二次元/漫画风冲击帧后处理钩子（挂载于 Camera.main）：
    /// 截取玩家实时画面 -> 降噪硬边缘二值化 + 黑白反色 + 猩红/纯黑/纯白极限压缩色域 + 粗犷简洁放射状速度线。
    /// </summary>
    internal class CationImpactFrameOverlay : MonoBehaviour
    {
        private const int CaptureWidth = 480;
        private const int CaptureHeight = 270;
        private const float LivePreviewInterval = 0.066f; // ~15 FPS 实时预览节流

        private bool _active;
        private bool _captureRequested;
        private bool _hasCapturedFrame;
        private float _age;
        private float _duration = 0.36f;
        private Vector2 _impactUv = new Vector2(0.5f, 0.5f);

        private ImpactFramePreviewMode _previewMode = ImpactFramePreviewMode.None;
        private bool _previewLiveUpdate = true;
        private float _nextLiveCaptureTime;

        private bool _pendingDebugCrossExplosion;
        private Vector3 _pendingDebugExplosionPos;

        private RenderTexture _captureRT;
        private Texture2D _readTex;
        private Texture2D _beat1Tex; // 正相黑/猩红/白硬边缘二值化（黑帧）
        private Texture2D _beat2Tex; // 黑白反色 + 猩红放射速度线（白帧）
        private Texture2D _beat3Tex; // 猩红过曝高反差定格（红帧）

        public static ImpactFramePreviewMode CurrentPreviewMode
        {
            get
            {
                Camera cam = Camera.main;
                if (cam == null) return ImpactFramePreviewMode.None;
                CationImpactFrameOverlay hook = cam.GetComponent<CationImpactFrameOverlay>();
                return hook != null ? hook._previewMode : ImpactFramePreviewMode.None;
            }
        }

        public static bool IsLivePreviewEnabled
        {
            get
            {
                Camera cam = Camera.main;
                if (cam == null) return true;
                CationImpactFrameOverlay hook = cam.GetComponent<CationImpactFrameOverlay>();
                return hook != null ? hook._previewLiveUpdate : true;
            }
        }

        private static CationImpactFrameOverlay EnsureHook()
        {
            Camera cam = Camera.main;
            if (cam == null)
            {
                return null;
            }
            CationImpactFrameOverlay hook = cam.GetComponent<CationImpactFrameOverlay>();
            if (hook == null)
            {
                hook = cam.gameObject.AddComponent<CationImpactFrameOverlay>();
            }
            return hook;
        }

        public static void Trigger(Vector2 impactUv, float duration)
        {
            CationImpactFrameOverlay hook = EnsureHook();
            if (hook == null)
            {
                return;
            }
            hook._previewMode = ImpactFramePreviewMode.None;
            hook._pendingDebugCrossExplosion = false;
            hook._impactUv = impactUv;
            hook._duration = Mathf.Max(0.24f, duration);
            hook._age = 0f;
            hook._active = true;
            hook._captureRequested = true;
            hook._hasCapturedFrame = false;
        }

        public static void SetPreviewMode(ImpactFramePreviewMode mode, bool liveUpdate)
        {
            CationImpactFrameOverlay hook = EnsureHook();
            if (hook == null)
            {
                return;
            }
            hook._previewMode = mode;
            hook._previewLiveUpdate = liveUpdate;
            hook._active = false;
            hook._pendingDebugCrossExplosion = false;
            hook._impactUv = new Vector2(0.5f, 0.5f);
            if (mode == ImpactFramePreviewMode.None)
            {
                hook._captureRequested = false;
                hook._hasCapturedFrame = false;
            }
            else
            {
                hook._captureRequested = true;
                hook._nextLiveCaptureTime = 0f;
            }
        }

        public static void SetLivePreview(bool liveUpdate)
        {
            CationImpactFrameOverlay hook = EnsureHook();
            if (hook == null)
            {
                return;
            }
            hook._previewLiveUpdate = liveUpdate;
            if (liveUpdate && hook._previewMode != ImpactFramePreviewMode.None)
            {
                hook._captureRequested = true;
                hook._nextLiveCaptureTime = 0f;
            }
        }

        public static void RecapturePreviewFrame()
        {
            CationImpactFrameOverlay hook = EnsureHook();
            if (hook == null || hook._previewMode == ImpactFramePreviewMode.None)
            {
                return;
            }
            hook._captureRequested = true;
        }

        public static void ClearPreview()
        {
            Camera cam = Camera.main;
            if (cam == null)
            {
                return;
            }
            CationImpactFrameOverlay hook = cam.GetComponent<CationImpactFrameOverlay>();
            if (hook == null)
            {
                return;
            }
            hook._previewMode = ImpactFramePreviewMode.None;
            hook._active = false;
            hook._pendingDebugCrossExplosion = false;
            hook._captureRequested = false;
            hook._hasCapturedFrame = false;
        }

        public static void DebugTriggerImpactAndCrossExplosion()
        {
            Camera cam = Camera.main;
            if (cam == null)
            {
                return;
            }
            CationImpactFrameOverlay hook = EnsureHook();
            if (hook == null)
            {
                return;
            }

            Vector3 targetPos = cam.transform.position + cam.transform.forward * 45f;
            RaycastHit hit;
            if (Physics.Raycast(cam.transform.position, cam.transform.forward, out hit, 120f, ~0, QueryTriggerInteraction.Ignore))
            {
                targetPos = hit.point;
            }
            else
            {
                targetPos.y = Mathf.Max(0f, cam.transform.position.y - 2f);
            }

            Vector3 vp = cam.WorldToViewportPoint(targetPos);
            Vector2 uv = new Vector2(Mathf.Clamp01(vp.x), Mathf.Clamp01(vp.y));

            hook._previewMode = ImpactFramePreviewMode.None;
            hook._impactUv = uv;
            hook._duration = 0.36f;
            hook._age = 0f;
            hook._active = true;
            hook._captureRequested = true;
            hook._hasCapturedFrame = false;
            hook._pendingDebugCrossExplosion = true;
            hook._pendingDebugExplosionPos = targetPos;
        }

        private void EnsureBuffers()
        {
            if (_captureRT == null)
            {
                _captureRT = new RenderTexture(CaptureWidth, CaptureHeight, 0, RenderTextureFormat.ARGB32);
                _captureRT.filterMode = FilterMode.Bilinear;
                _captureRT.Create();
            }
            if (_readTex == null)
            {
                _readTex = new Texture2D(CaptureWidth, CaptureHeight, TextureFormat.RGBA32, false);
            }
            if (_beat1Tex == null)
            {
                _beat1Tex = new Texture2D(CaptureWidth, CaptureHeight, TextureFormat.RGBA32, false);
                _beat1Tex.filterMode = FilterMode.Point;
                _beat1Tex.wrapMode = TextureWrapMode.Clamp;
            }
            if (_beat2Tex == null)
            {
                _beat2Tex = new Texture2D(CaptureWidth, CaptureHeight, TextureFormat.RGBA32, false);
                _beat2Tex.filterMode = FilterMode.Point;
                _beat2Tex.wrapMode = TextureWrapMode.Clamp;
            }
            if (_beat3Tex == null)
            {
                _beat3Tex = new Texture2D(CaptureWidth, CaptureHeight, TextureFormat.RGBA32, false);
                _beat3Tex.filterMode = FilterMode.Point;
                _beat3Tex.wrapMode = TextureWrapMode.Clamp;
            }
        }

        private void CaptureAndBinarize(RenderTexture src)
        {
            EnsureBuffers();
            Graphics.Blit(src, _captureRT);

            RenderTexture prev = RenderTexture.active;
            RenderTexture.active = _captureRT;
            _readTex.ReadPixels(new Rect(0, 0, CaptureWidth, CaptureHeight), 0, 0, false);
            RenderTexture.active = prev;

            Color32[] pixels = _readTex.GetPixels32();
            int w = CaptureWidth;
            int h = CaptureHeight;
            int len = w * h;

            // 1. 提取亮度并做轻度 3x3 盒式平滑以消除细碎噪点/颗粒，形成干净、硬朗的 2D 漫画大色块剪影
            byte[] rawLum = new byte[len];
            long lumSum = 0;
            for (int i = 0; i < len; i++)
            {
                Color32 c = pixels[i];
                int lum = (77 * c.r + 150 * c.g + 29 * c.b) >> 8;
                rawLum[i] = (byte)lum;
                lumSum += lum;
            }

            byte[] smoothLum = new byte[len];
            for (int y = 0; y < h; y++)
            {
                int y0 = y > 0 ? y - 1 : 0;
                int y1 = y < h - 1 ? y + 1 : h - 1;
                for (int x = 0; x < w; x++)
                {
                    int x0 = x > 0 ? x - 1 : 0;
                    int x1 = x < w - 1 ? x + 1 : w - 1;
                    int sum =
                        rawLum[y0 * w + x0] + rawLum[y0 * w + x] + rawLum[y0 * w + x1] +
                        rawLum[y * w + x0] + rawLum[y * w + x] * 2 + rawLum[y * w + x1] +
                        rawLum[y1 * w + x0] + rawLum[y1 * w + x] + rawLum[y1 * w + x1];
                    smoothLum[y * w + x] = (byte)(sum / 10);
                }
            }

            int meanLum = len > 0 ? (int)(lumSum / len) : 128;
            int thresh = Mathf.Clamp((int)(meanLum * 0.96f), 56, 196);
            int threshEdge = Mathf.Clamp(thresh - 22, 28, 175);

            // 压缩色域：纯黑、高饱和猩红、刺目纯白（无中间过渡灰阶）
            Color32 pureBlack = new Color32(5, 4, 6, 255);
            Color32 pureWhite = new Color32(255, 255, 255, 255);
            Color32 bloodCrimson = new Color32(228, 16, 26, 255);

            Color32[] b1 = new Color32[len];
            Color32[] b2 = new Color32[len];
            Color32[] b3 = new Color32[len];

            float cx = _impactUv.x;
            float cy = _impactUv.y;
            float aspect = (float)w / h;

            for (int y = 0; y < h; y++)
            {
                float v = (float)y / (h - 1);
                float dy = v - cy;
                for (int x = 0; x < w; x++)
                {
                    float u = (float)x / (w - 1);
                    float dx = (u - cx) * aspect;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    float ang = Mathf.Atan2(dy, dx);

                    // 粗犷简洁的放射状漫画速度线（少量大楔形笔触，干净不杂乱）
                    float wedgeWave = Mathf.Sin(ang * 11f + 0.4f) * Mathf.Cos(ang * 5f - 0.9f);
                    bool inActionLine = dist > 0.24f && (wedgeWave > 0.62f || wedgeWave < -0.68f);
                    bool inOuterFrame = dist > 0.62f && Mathf.Abs(wedgeWave) > 0.34f;
                    bool inCoreFlash = dist < 0.085f || (dist < 0.16f && Mathf.Abs(wedgeWave) > 0.58f);

                    int idx = y * w + x;
                    int lum = smoothLum[idx];
                    bool isBright = lum >= thresh;
                    bool isRim = !isBright && lum >= threshEdge;

                    // Beat 1: 正相二值化（黑剪影 + 猩红硬边 + 纯白高光）+ 放射墨线
                    if (inCoreFlash)
                    {
                        b1[idx] = pureWhite;
                    }
                    else if (inActionLine || inOuterFrame)
                    {
                        b1[idx] = wedgeWave > 0f ? pureBlack : bloodCrimson;
                    }
                    else
                    {
                        b1[idx] = isBright ? pureWhite : (isRim ? bloodCrimson : pureBlack);
                    }

                    // Beat 2: 强烈黑白反色二值化（暗部反转刺目纯白，亮部反转深邃纯黑）+ 猩红/纯白撕裂速度线
                    if (inCoreFlash)
                    {
                        b2[idx] = bloodCrimson;
                    }
                    else if (inActionLine || inOuterFrame)
                    {
                        b2[idx] = wedgeWave > 0f ? pureWhite : bloodCrimson;
                    }
                    else
                    {
                        b2[idx] = isBright ? pureBlack : pureWhite;
                    }

                    // Beat 3: 猩红过曝高反差定格（血红底 + 极黑剪影 + 纯白放射核心）
                    if (inCoreFlash)
                    {
                        b3[idx] = pureWhite;
                    }
                    else if (inActionLine || inOuterFrame)
                    {
                        b3[idx] = wedgeWave > 0f ? pureBlack : pureWhite;
                    }
                    else
                    {
                        b3[idx] = isBright ? bloodCrimson : pureBlack;
                    }
                }
            }

            _beat1Tex.SetPixels32(b1);
            _beat1Tex.Apply(false);
            _beat2Tex.SetPixels32(b2);
            _beat2Tex.Apply(false);
            _beat3Tex.SetPixels32(b3);
            _beat3Tex.Apply(false);
            _hasCapturedFrame = true;
        }

        private void Update()
        {
            if (_previewMode != ImpactFramePreviewMode.None)
            {
                if (_previewLiveUpdate && Time.unscaledTime >= _nextLiveCaptureTime)
                {
                    _nextLiveCaptureTime = Time.unscaledTime + LivePreviewInterval;
                    _captureRequested = true;
                }
                return;
            }

            if (!_active)
            {
                return;
            }
            _age += Time.unscaledDeltaTime;
            if (_age >= _duration)
            {
                _active = false;
                _hasCapturedFrame = false;
                _captureRequested = false;

                if (_pendingDebugCrossExplosion)
                {
                    _pendingDebugCrossExplosion = false;
                    GameObject expObj = new GameObject("IR_DebugEvaCrossExplosion");
                    CationEvaCrossExplosion exp = expObj.AddComponent<CationEvaCrossExplosion>();
                    exp.Initialize(_pendingDebugExplosionPos);
                }
            }
        }

        private void OnRenderImage(RenderTexture src, RenderTexture dest)
        {
            if (_previewMode != ImpactFramePreviewMode.None)
            {
                if (_captureRequested)
                {
                    _captureRequested = false;
                    CaptureAndBinarize(src);
                }

                if (_hasCapturedFrame)
                {
                    if (_previewMode == ImpactFramePreviewMode.BlackPhase)
                    {
                        Graphics.Blit(_beat1Tex, dest);
                    }
                    else if (_previewMode == ImpactFramePreviewMode.WhitePhase)
                    {
                        Graphics.Blit(_beat2Tex, dest);
                    }
                    else
                    {
                        Graphics.Blit(_beat3Tex, dest);
                    }
                    return;
                }

                Graphics.Blit(src, dest);
                return;
            }

            if (_active && _captureRequested)
            {
                _captureRequested = false;
                CaptureAndBinarize(src);
            }

            if (_active && _hasCapturedFrame)
            {
                float p = Mathf.Clamp01(_age / _duration);
                // 三段延长定格：正相黑红白 (0.115s) -> 黑白反色+猩红速度线 (0.137s) -> 猩红过曝收尾 (0.108s)
                if (p < 0.32f)
                {
                    Graphics.Blit(_beat1Tex, dest);
                }
                else if (p < 0.70f)
                {
                    Graphics.Blit(_beat2Tex, dest);
                }
                else
                {
                    Graphics.Blit(_beat3Tex, dest);
                }
                return;
            }

            Graphics.Blit(src, dest);
        }

        private void OnDestroy()
        {
            if (_captureRT != null) { _captureRT.Release(); Destroy(_captureRT); _captureRT = null; }
            if (_readTex != null) { Destroy(_readTex); _readTex = null; }
            if (_beat1Tex != null) { Destroy(_beat1Tex); _beat1Tex = null; }
            if (_beat2Tex != null) { Destroy(_beat2Tex); _beat2Tex = null; }
            if (_beat3Tex != null) { Destroy(_beat3Tex); _beat3Tex = null; }
        }
    }

    /// <summary>
    /// 2D 平面赛璐璐硬边缘 EVA 十字光柱爆炸（红、黑、白极致对比 + 局部明黄缝隙，无 3D 体积光软渐变）。
    /// </summary>
    internal class CationEvaCrossExplosion : MonoBehaviour
    {
        private const float Lifetime = 2.65f;
        private const float MaxPillarHeight = 112f;
        private const float MaxCrossArmSpan = 62f;
        private const float CrossArmHeightRatio = 0.42f;

        private float _age;
        private Vector3 _origin;

        private Transform _billboardPivot;
        private Transform _vertInk;
        private Transform _vertCrimson;
        private Transform _vertYellow;
        private Transform _vertWhite;
        private Transform _horizInk;
        private Transform _horizCrimson;
        private Transform _horizYellow;
        private Transform _horizWhite;
        private Transform _coreDiamondCrimson;
        private Transform _coreDiamondWhite;
        private Transform _slashA;
        private Transform _slashB;
        private Transform _ringInk;
        private Transform _ringCrimson;
        private Transform _ringWhite;

        private static Material CreateCelMat(string name, Color color)
        {
            Shader sh = Shader.Find("Unlit/Color");
            if (sh == null) sh = Shader.Find("Sprites/Default");
            Material m = new Material(sh);
            m.name = name;
            m.color = color;
            return m;
        }

        private Transform MakeFlatQuad(string name, Transform parent, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = name;
            Collider col = go.GetComponent<Collider>();
            if (col != null) Destroy(col);
            go.transform.SetParent(parent, false);
            Renderer r = go.GetComponent<Renderer>();
            if (r != null) r.sharedMaterial = mat;
            return go.transform;
        }

        private Transform MakeFlatDisc(string name, Transform parent, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = name;
            Collider col = go.GetComponent<Collider>();
            if (col != null) Destroy(col);
            go.transform.SetParent(parent, false);
            Renderer r = go.GetComponent<Renderer>();
            if (r != null) r.sharedMaterial = mat;
            return go.transform;
        }

        public void Initialize(Vector3 origin)
        {
            _origin = origin;
            transform.position = origin;

            // 严格压缩 2D 赛璐璐色块：深邃纯黑 + 高饱和猩红 + 极简明黄边 + 刺目纯白核心
            Material matInk = CreateCelMat("IR_EvaCel_InkBlack", new Color(0.03f, 0.02f, 0.03f, 1f));
            Material matCrimson = CreateCelMat("IR_EvaCel_Crimson", new Color(0.90f, 0.07f, 0.11f, 1f));
            Material matYellow = CreateCelMat("IR_EvaCel_YellowAccent", new Color(1.00f, 0.88f, 0.14f, 1f));
            Material matWhite = CreateCelMat("IR_EvaCel_PureWhite", Color.white);

            // 2D 十字光柱整体围绕 Y 轴朝向摄像机，严格呈现 2D 平面动画硬边缘剪影
            GameObject bp = new GameObject("CelCrossBillboard");
            bp.transform.SetParent(transform, false);
            _billboardPivot = bp.transform;

            // 按深度 Z 叠放四层硬边缘平面色块（后 -> 前：黑墨轮廓 -> 猩红主体 -> 明黄细边 -> 纯白核心）
            _vertInk = MakeFlatQuad("VertInk", _billboardPivot, matInk);
            _horizInk = MakeFlatQuad("HorizInk", _billboardPivot, matInk);

            _vertCrimson = MakeFlatQuad("VertCrimson", _billboardPivot, matCrimson);
            _horizCrimson = MakeFlatQuad("HorizCrimson", _billboardPivot, matCrimson);

            _vertYellow = MakeFlatQuad("VertYellow", _billboardPivot, matYellow);
            _horizYellow = MakeFlatQuad("HorizYellow", _billboardPivot, matYellow);

            _vertWhite = MakeFlatQuad("VertWhite", _billboardPivot, matWhite);
            _horizWhite = MakeFlatQuad("HorizWhite", _billboardPivot, matWhite);

            // 交叉核心菱形爆闪（纯旋转 45° 的 2D 硬边缘菱形）
            _coreDiamondCrimson = MakeFlatQuad("CoreDiamondCrimson", _billboardPivot, matCrimson);
            _coreDiamondCrimson.localRotation = Quaternion.Euler(0f, 0f, 45f);
            _coreDiamondWhite = MakeFlatQuad("CoreDiamondWhite", _billboardPivot, matWhite);
            _coreDiamondWhite.localRotation = Quaternion.Euler(0f, 0f, 45f);

            // 两条简洁锋利的斜向撕裂能量斩线（表现空间撕裂张力，无碎小颗粒）
            _slashA = MakeFlatQuad("SlashA", _billboardPivot, matWhite);
            _slashA.localRotation = Quaternion.Euler(0f, 0f, 34f);
            _slashB = MakeFlatQuad("SlashB", _billboardPivot, matCrimson);
            _slashB.localRotation = Quaternion.Euler(0f, 0f, -34f);

            // 贴地/贴海面硬边缘赛璐璐冲击波圆盘（黑/红/白三层硬切）
            _ringInk = MakeFlatDisc("RingInk", transform, matInk);
            _ringCrimson = MakeFlatDisc("RingCrimson", transform, matCrimson);
            _ringWhite = MakeFlatDisc("RingWhite", transform, matWhite);

            ApplyFrame(0f);
        }

        private void Update()
        {
            _age += Time.deltaTime;
            float t = Mathf.Clamp01(_age / Lifetime);
            ApplyFrame(t);

            if (_age >= Lifetime)
            {
                Destroy(gameObject);
            }
        }

        private void ApplyFrame(float t)
        {
            if (_billboardPivot != null)
            {
                Camera cam = Camera.main;
                if (cam != null)
                {
                    Vector3 toCam = cam.transform.position - _origin;
                    toCam.y = 0f;
                    if (toCam.sqrMagnitude > 0.01f)
                    {
                        // Unity Quad 正面朝向 -Z，因此用 LookRotation(-toCam) 使平面正对摄像机
                        _billboardPivot.rotation = Quaternion.LookRotation(-toCam.normalized, Vector3.up);
                    }
                }
            }

            // 极速冲天定格 -> 硬朗收窄切片消散（无柔和半透明体积光衰减）
            float riseT = Mathf.Clamp01(t / 0.09f);
            float easeRise = 1f - Mathf.Pow(1f - riseT, 3f);
            float shrinkT = t < 0.28f ? 1f : Mathf.Clamp01(1f - (t - 0.28f) / 0.72f);
            float wMul = Mathf.Pow(shrinkT, 1.35f) * (0.25f + 0.75f * easeRise);

            float pillarH = MaxPillarHeight * easeRise;
            float armY = pillarH * CrossArmHeightRatio;
            float span = MaxCrossArmSpan * easeRise;

            float vwInk = 15.8f * wMul;
            float vwCrim = 13.0f * wMul;
            float vwYel = 6.2f * wMul;
            float vwWht = 4.8f * wMul;

            float ahInk = 11.4f * wMul;
            float ahCrim = 9.0f * wMul;
            float ahYel = 4.4f * wMul;
            float ahWht = 3.2f * wMul;

            // Z 偏移确保 2D 层次绝对干净无 Z-fighting（面向摄像机时 -Z 更靠近镜头）
            if (_vertInk != null) { _vertInk.localPosition = new Vector3(0f, pillarH * 0.5f, 0.36f); _vertInk.localScale = new Vector3(vwInk, pillarH + 2.4f, 1f); }
            if (_horizInk != null) { _horizInk.localPosition = new Vector3(0f, armY, 0.34f); _horizInk.localScale = new Vector3(span + 3.2f, ahInk, 1f); }

            if (_vertCrimson != null) { _vertCrimson.localPosition = new Vector3(0f, pillarH * 0.5f, 0.24f); _vertCrimson.localScale = new Vector3(vwCrim, pillarH, 1f); }
            if (_horizCrimson != null) { _horizCrimson.localPosition = new Vector3(0f, armY, 0.22f); _horizCrimson.localScale = new Vector3(span, ahCrim, 1f); }

            if (_vertYellow != null) { _vertYellow.localPosition = new Vector3(0f, pillarH * 0.5f, 0.14f); _vertYellow.localScale = new Vector3(vwYel, pillarH * 0.96f, 1f); }
            if (_horizYellow != null) { _horizYellow.localPosition = new Vector3(0f, armY, 0.12f); _horizYellow.localScale = new Vector3(span * 0.94f, ahYel, 1f); }

            if (_vertWhite != null) { _vertWhite.localPosition = new Vector3(0f, pillarH * 0.5f, 0.04f); _vertWhite.localScale = new Vector3(vwWht, pillarH * 0.94f, 1f); }
            if (_horizWhite != null) { _horizWhite.localPosition = new Vector3(0f, armY, 0.02f); _horizWhite.localScale = new Vector3(span * 0.90f, ahWht, 1f); }

            float diamondSize = 22.0f * wMul;
            if (_coreDiamondCrimson != null) { _coreDiamondCrimson.localPosition = new Vector3(0f, armY, 0.18f); _coreDiamondCrimson.localScale = new Vector3(diamondSize * 1.32f, diamondSize * 1.32f, 1f); }
            if (_coreDiamondWhite != null) { _coreDiamondWhite.localPosition = new Vector3(0f, armY, -0.02f); _coreDiamondWhite.localScale = new Vector3(diamondSize * 0.78f, diamondSize * 0.78f, 1f); }

            float slashT = t < 0.45f ? (1f - t / 0.45f) : 0f;
            float slashLen = 48.0f * easeRise * slashT;
            float slashW = 2.6f * slashT;
            if (_slashA != null) { _slashA.localPosition = new Vector3(0f, armY, -0.04f); _slashA.localScale = new Vector3(slashLen, slashW, 1f); }
            if (_slashB != null) { _slashB.localPosition = new Vector3(0f, armY, 0.08f); _slashB.localScale = new Vector3(slashLen * 1.15f, slashW * 1.7f, 1f); }

            float ringT = t < 0.65f ? (t / 0.65f) : 1f;
            float ringRad = Mathf.Lerp(5.0f, 46.0f, Mathf.Pow(ringT, 0.52f)) * (t < 0.65f ? 1f : Mathf.Max(0f, 1f - (t - 0.65f) / 0.35f));
            if (_ringInk != null) { _ringInk.localPosition = new Vector3(0f, 0.20f, 0f); _ringInk.localScale = new Vector3(ringRad * 1.12f, 0.05f, ringRad * 1.12f); }
            if (_ringCrimson != null) { _ringCrimson.localPosition = new Vector3(0f, 0.30f, 0f); _ringCrimson.localScale = new Vector3(ringRad, 0.05f, ringRad); }
            if (_ringWhite != null) { _ringWhite.localPosition = new Vector3(0f, 0.40f, 0f); _ringWhite.localScale = new Vector3(ringRad * 0.52f, 0.05f, ringRad * 0.52f); }
        }
    }
}
