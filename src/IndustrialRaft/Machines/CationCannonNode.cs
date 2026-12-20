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

        private const float VentStartDelay = 1.65f;
        private const float VentSteamDuration = 3.8f;
        private float _ventDelayTimer;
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
        private const float PostExplosionBeamFade = 0.64f;

        private float _age;
        private float _impactDuration = 0.44f;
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
            _impactDuration = CationImpactFrameOverlay.ConfiguredDuration;
            CationImpactFrameOverlay.PlayFireSfx();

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
                    CationImpactFrameOverlay.Trigger(impactUv, _impactDuration, _endPos);
                }
            }

            // 2. 冲击帧结束瞬间（BeamHitDelay + _impactDuration）：切回彩色并升起巨大的 EVA 十字光柱爆炸
            float explosionTime = BeamHitDelay + _impactDuration;
            float beamLifetime = explosionTime + PostExplosionBeamFade;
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
                float fadeT = Mathf.Clamp01((_age - explosionTime) / Mathf.Max(0.05f, beamLifetime - explosionTime));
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

            if (_age >= beamLifetime && _explosionSpawned)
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
    /// 调试面板专用的冲击帧单阶段预览模式（可将白闪、黑帧、白帧分开直接显示）。
    /// </summary>
    internal enum ImpactFramePreviewMode
    {
        None = 0,
        WhiteFlashPhase = 1, // 阶段1：极短白闪 + 命中点极细黑十字裂痕
        BlackPhase = 2,      // 阶段2：核心黑底白线 + 88根极细漫画集中线 + 锐利白光十字星芒
        WhitePhase = 3       // 阶段3：二次反相白底黑线 + 集中线外扩旋转 + RGB边缘色差
    }

    /// <summary>
    /// 专业二次元/漫画风 4 阶段冲击帧系统（挂载于 Camera.main）：
    /// 1. 实景高对比灰度化 + 径向缩放拉扯 + 硬边缘二值化（90%+ 纯黑/纯白，无柔和 Bloom）；
    /// 2. 原生屏幕分辨率 GL 矢量绘制 88 根外粗内极尖不对称漫画集中线 + 锐利十字星芒（零像素阶梯，锚定真实命中点）；
    /// 3. 110ms 极速突变 4 阶段序列：30ms 白闪黑裂痕 -> 45ms 黑底白线 -> 35ms 白底黑线+RGB色差 -> 切回彩色起爆；
    /// 4. 联动镜头 FOV 冲拳、高频微颤/低频重型震屏切换、音频抽真空 + 高频撕裂音 + 重低音轰鸣。
    /// </summary>
    internal class CationImpactFrameOverlay : MonoBehaviour
    {
        private struct SpeedLineSpec
        {
            public float Angle;
            public float InnerRadius;
            public float OuterHalfAngle;
            public bool AccentSplit;
        }

        private const int CaptureWidth = 640;
        private const int CaptureHeight = 360;
        private const int SpeedLineCount = 88;
        private const float LivePreviewInterval = 0.09f;

        private static SpeedLineSpec[] _speedLines;
        private static bool _fmodSoundsBuilt;
        private static FMOD.Sound _fireSound;
        private static FMOD.Sound _tearSound;
        private static FMOD.Sound _boomSound;

        private Camera _cam;
        private Material _glMat;
        private FMOD.Channel _tearChannel;
        private bool _hasTearChannel;

        public static float ConfiguredDuration = 0.44f; // 默认 440ms（110ms -> 220ms -> 440ms）

        private bool _active;
        private bool _captureRequested;
        private bool _hasCapturedFrame;
        private float _age;
        private float _duration = 0.44f;
        private Vector2 _impactUv = new Vector2(0.5f, 0.5f);
        private bool _hasWorldAnchor;
        private Vector3 _worldAnchorPos;

        // 阶段4（切回彩色后的重低音爆炸 + FOV回弹 + 低频重型震屏）
        private bool _postImpactActive;
        private float _postImpactAge;
        private const float PostImpactDuration = 0.58f;

        // 镜头 FOV 冲拳与无漂移震屏缓存（OnPreCull 施加，OnPostRender 还原）
        private bool _cameraEffectApplied;
        private float _savedFov;
        private Vector3 _savedLocalPos;
        private Quaternion _savedLocalRot;

        // 音频抽真空状态（同时压低 Unity AudioListener 与 Raft 的 FMOD 主总线）
        private bool _audioDucked;
        private float _savedListenerVolume = 1f;
        private float _savedFmodMasterVolume = 1f;
        private bool _fmodDucked;

        // F8 调试面板预览控制
        private ImpactFramePreviewMode _previewMode = ImpactFramePreviewMode.None;
        private bool _previewLiveUpdate = true;
        private float _nextLiveCaptureTime;

        private bool _pendingDebugCrossExplosion;
        private Vector3 _pendingDebugExplosionPos;

        private RenderTexture _captureRT;
        private Texture2D _readTex;
        private Texture2D _whiteFlashTex; // 阶段1：纯白致盲底
        private Texture2D _blackPhaseTex; // 阶段2：黑底白线（径向拉扯二值化）
        private Texture2D _whitePhaseTex; // 阶段3：白底黑线（反相 + 极细RGB边缘色差）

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
            hook._cam = cam;
            return hook;
        }

        private static void EnsureSpeedLines()
        {
            if (_speedLines != null)
            {
                return;
            }

            _speedLines = new SpeedLineSpec[SpeedLineCount];
            System.Random rng = new System.Random(202607);
            float baseStep = (Mathf.PI * 2f) / SpeedLineCount;

            for (int i = 0; i < SpeedLineCount; i++)
            {
                // 不对称抖动角度 + 局部疏密聚簇，避免机械等距
                float jitter = ((float)rng.NextDouble() - 0.5f) * baseStep * 0.85f;
                float cluster = Mathf.Sin(i * 0.43f) * baseStep * 0.35f;
                float angle = i * baseStep + jitter + cluster;

                // 随机长短：部分尖针深刺至核心外缘(0.08)，部分停留在外圈(0.42)
                float rRoll = (float)rng.NextDouble();
                float innerR = rRoll < 0.28f
                    ? Mathf.Lerp(0.08f, 0.18f, (float)rng.NextDouble())
                    : Mathf.Lerp(0.19f, 0.44f, (float)rng.NextDouble());

                // 外粗内极尖（极细针状，混入少量略粗的视觉重音线）
                float wRoll = (float)rng.NextDouble();
                float outerHalfAng = wRoll < 0.18f
                    ? Mathf.Lerp(0.0085f, 0.0135f, (float)rng.NextDouble())
                    : Mathf.Lerp(0.0022f, 0.0068f, (float)rng.NextDouble());

                _speedLines[i] = new SpeedLineSpec
                {
                    Angle = angle,
                    InnerRadius = innerR,
                    OuterHalfAngle = outerHalfAng,
                    AccentSplit = (rng.NextDouble() < 0.26)
                };
            }
        }

        private static bool LoadEmbeddedWavToFmod(string resourceName, out FMOD.Sound sound)
        {
            sound = default(FMOD.Sound);
            try
            {
                System.Reflection.Assembly asm = typeof(CationImpactFrameOverlay).Assembly;
                using (System.IO.Stream stream = asm.GetManifestResourceStream(resourceName))
                {
                    if (stream == null)
                    {
                        Core.IndustrialRaftPlugin.Log.LogWarning("[CationAudio] Missing embedded resource: " + resourceName);
                        return false;
                    }
                    byte[] wavBytes = new byte[stream.Length];
                    int offset = 0;
                    while (offset < wavBytes.Length)
                    {
                        int read = stream.Read(wavBytes, offset, wavBytes.Length - offset);
                        if (read <= 0) break;
                        offset += read;
                    }

                    FMOD.CREATESOUNDEXINFO exInfo = new FMOD.CREATESOUNDEXINFO();
                    exInfo.cbsize = System.Runtime.InteropServices.Marshal.SizeOf(typeof(FMOD.CREATESOUNDEXINFO));
                    exInfo.length = (uint)wavBytes.Length;

                    FMOD.MODE mode = FMOD.MODE.OPENMEMORY
                        | FMOD.MODE.CREATESAMPLE
                        | FMOD.MODE._2D
                        | FMOD.MODE.LOOP_OFF;

                    FMOD.RESULT res = FMODUnity.RuntimeManager.CoreSystem.createSound(wavBytes, mode, ref exInfo, out sound);
                    if (res != FMOD.RESULT.OK)
                    {
                        Core.IndustrialRaftPlugin.Log.LogWarning("[CationAudio] FMOD createSound failed for " + resourceName + ": " + res);
                        return false;
                    }
                    return true;
                }
            }
            catch (Exception ex)
            {
                Core.IndustrialRaftPlugin.Log.LogWarning("[CationAudio] FMOD load exception for " + resourceName + ": " + ex.Message);
                return false;
            }
        }

        private static void EnsureAudioClips()
        {
            if (_fmodSoundsBuilt)
            {
                return;
            }

            bool okFire = LoadEmbeddedWavToFmod("IndustrialRaft.Assets.cation_fire.wav", out _fireSound);
            bool okTear = LoadEmbeddedWavToFmod("IndustrialRaft.Assets.cation_impact_tear.wav", out _tearSound);
            bool okBoom = LoadEmbeddedWavToFmod("IndustrialRaft.Assets.cation_explosion.wav", out _boomSound);
            _fmodSoundsBuilt = okFire && okTear && okBoom;
        }

        public static void PlayFireSfx()
        {
            EnsureAudioClips();
            if (!_fmodSoundsBuilt) return;
            try
            {
                FMOD.ChannelGroup masterCg;
                FMODUnity.RuntimeManager.CoreSystem.getMasterChannelGroup(out masterCg);
                FMOD.Channel ch;
                if (FMODUnity.RuntimeManager.CoreSystem.playSound(_fireSound, masterCg, false, out ch) == FMOD.RESULT.OK)
                {
                    ch.setVolume(0.95f);
                }
            }
            catch
            {
            }
        }

        public static void DebugPlayTearSfx()
        {
            EnsureAudioClips();
            if (!_fmodSoundsBuilt) return;
            try
            {
                FMOD.ChannelGroup masterCg;
                FMODUnity.RuntimeManager.CoreSystem.getMasterChannelGroup(out masterCg);
                FMOD.Channel ch;
                if (FMODUnity.RuntimeManager.CoreSystem.playSound(_tearSound, masterCg, false, out ch) == FMOD.RESULT.OK)
                {
                    ch.setVolume(0.92f);
                }
            }
            catch
            {
            }
        }

        public static void DebugPlayBoomSfx()
        {
            EnsureAudioClips();
            if (!_fmodSoundsBuilt) return;
            try
            {
                FMOD.ChannelGroup masterCg;
                FMODUnity.RuntimeManager.CoreSystem.getMasterChannelGroup(out masterCg);
                FMOD.Channel ch;
                if (FMODUnity.RuntimeManager.CoreSystem.playSound(_boomSound, masterCg, false, out ch) == FMOD.RESULT.OK)
                {
                    ch.setVolume(1.0f);
                }
            }
            catch
            {
            }
        }

        private void PlayTearSfx()
        {
            EnsureAudioClips();
            if (!_fmodSoundsBuilt) return;
            try
            {
                StopTearSfx();
                FMOD.ChannelGroup masterCg;
                FMODUnity.RuntimeManager.CoreSystem.getMasterChannelGroup(out masterCg);
                FMOD.Channel ch;
                if (FMODUnity.RuntimeManager.CoreSystem.playSound(_tearSound, masterCg, false, out ch) == FMOD.RESULT.OK)
                {
                    ch.setVolume(0.95f);
                    _tearChannel = ch;
                    _hasTearChannel = true;
                }
            }
            catch
            {
            }
        }

        private void StopTearSfx()
        {
            if (!_hasTearChannel) return;
            try
            {
                _tearChannel.stop();
            }
            catch
            {
            }
            _hasTearChannel = false;
        }

        private void PlayBoomSfx()
        {
            EnsureAudioClips();
            if (!_fmodSoundsBuilt) return;
            try
            {
                StopTearSfx();
                FMOD.ChannelGroup masterCg;
                FMODUnity.RuntimeManager.CoreSystem.getMasterChannelGroup(out masterCg);
                FMOD.Channel ch;
                if (FMODUnity.RuntimeManager.CoreSystem.playSound(_boomSound, masterCg, false, out ch) == FMOD.RESULT.OK)
                {
                    ch.setVolume(1.0f);
                }
            }
            catch
            {
            }
        }

        private void EnsureGlMaterial()
        {
            if (_glMat == null)
            {
                Shader sh = Shader.Find("Hidden/Internal-Colored");
                if (sh == null) sh = Shader.Find("Sprites/Default");
                _glMat = new Material(sh);
                _glMat.hideFlags = HideFlags.HideAndDontSave;
                _glMat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                _glMat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                _glMat.SetInt("_Cull", (int)UnityEngine.Rendering.CullMode.Off);
                _glMat.SetInt("_ZWrite", 0);
                _glMat.SetInt("_ZTest", (int)UnityEngine.Rendering.CompareFunction.Always);
            }
        }

        private void BeginAudioVacuum()
        {
            if (!_audioDucked)
            {
                _savedListenerVolume = AudioListener.volume;
                _audioDucked = true;
            }
            AudioListener.volume = _savedListenerVolume * 0.04f;

            try
            {
                FMOD.Studio.Bus masterBus = FMODUnity.RuntimeManager.GetBus("bus:/");
                if (!_fmodDucked)
                {
                    float curVol;
                    if (masterBus.getVolume(out curVol) == FMOD.RESULT.OK)
                    {
                        _savedFmodMasterVolume = curVol;
                        _fmodDucked = true;
                    }
                }
                if (_fmodDucked)
                {
                    masterBus.setVolume(_savedFmodMasterVolume * 0.04f);
                }
            }
            catch
            {
            }
        }

        private void RestoreAudioVacuum()
        {
            if (_audioDucked)
            {
                AudioListener.volume = _savedListenerVolume;
                _audioDucked = false;
            }
            if (_fmodDucked)
            {
                try
                {
                    FMOD.Studio.Bus masterBus = FMODUnity.RuntimeManager.GetBus("bus:/");
                    masterBus.setVolume(_savedFmodMasterVolume);
                }
                catch
                {
                }
                _fmodDucked = false;
            }
        }

        public static void Trigger(Vector2 impactUv, float duration)
        {
            Trigger(impactUv, duration, Vector3.zero, false);
        }

        public static void Trigger(Vector2 impactUv, float duration, Vector3 worldAnchorPos)
        {
            Trigger(impactUv, duration, worldAnchorPos, true);
        }

        private static void Trigger(Vector2 impactUv, float duration, Vector3 worldAnchorPos, bool hasWorldAnchor)
        {
            CationImpactFrameOverlay hook = EnsureHook();
            if (hook == null)
            {
                return;
            }

            EnsureSpeedLines();
            EnsureAudioClips();

            hook._previewMode = ImpactFramePreviewMode.None;
            hook._pendingDebugCrossExplosion = false;
            hook._impactUv = new Vector2(Mathf.Clamp01(impactUv.x), Mathf.Clamp01(impactUv.y));
            hook._hasWorldAnchor = hasWorldAnchor;
            hook._worldAnchorPos = worldAnchorPos;
            hook._duration = Mathf.Clamp(duration, 0.08f, 1.00f);
            hook._age = 0f;
            hook._active = true;
            hook._postImpactActive = false;
            hook._postImpactAge = 0f;
            hook._captureRequested = true;
            hook._hasCapturedFrame = false;

            // 音频抽真空 + FMOD CoreSystem 刺耳高频撕裂声
            hook.BeginAudioVacuum();
            hook.PlayTearSfx();
        }

        public static void SetPreviewMode(ImpactFramePreviewMode mode, bool liveUpdate)
        {
            CationImpactFrameOverlay hook = EnsureHook();
            if (hook == null)
            {
                return;
            }

            EnsureSpeedLines();
            hook.RestoreAudioVacuum();
            hook._previewMode = mode;
            hook._previewLiveUpdate = liveUpdate;
            hook._active = false;
            hook._postImpactActive = false;
            hook._pendingDebugCrossExplosion = false;
            hook._hasWorldAnchor = false;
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
            hook.RestoreAudioVacuum();
            hook._previewMode = ImpactFramePreviewMode.None;
            hook._active = false;
            hook._postImpactActive = false;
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

            Trigger(uv, ConfiguredDuration, targetPos, true);
            CationImpactFrameOverlay hook = EnsureHook();
            if (hook != null)
            {
                hook._pendingDebugCrossExplosion = true;
                hook._pendingDebugExplosionPos = targetPos;
            }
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
            if (_whiteFlashTex == null)
            {
                _whiteFlashTex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                Color32 w = new Color32(255, 255, 255, 255);
                _whiteFlashTex.SetPixels32(new Color32[] { w, w, w, w });
                _whiteFlashTex.Apply(false);
            }
            if (_blackPhaseTex == null)
            {
                _blackPhaseTex = new Texture2D(CaptureWidth, CaptureHeight, TextureFormat.RGBA32, false);
                _blackPhaseTex.filterMode = FilterMode.Bilinear;
                _blackPhaseTex.wrapMode = TextureWrapMode.Clamp;
            }
            if (_whitePhaseTex == null)
            {
                _whitePhaseTex = new Texture2D(CaptureWidth, CaptureHeight, TextureFormat.RGBA32, false);
                _whitePhaseTex.filterMode = FilterMode.Bilinear;
                _whitePhaseTex.wrapMode = TextureWrapMode.Clamp;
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

            // 1. 高对比度灰度提取
            byte[] lum = new byte[len];
            long lumSum = 0;
            for (int i = 0; i < len; i++)
            {
                Color32 c = pixels[i];
                int l = (77 * c.r + 150 * c.g + 29 * c.b) >> 8;
                lum[i] = (byte)l;
                lumSum += l;
            }

            // 2. 径向缩放拉扯（Radial Zoom Blur）：朝命中点 _impactUv 强烈拖拽场景轮廓
            byte[] radLum = new byte[len];
            float cxPx = _impactUv.x * (w - 1);
            float cyPx = _impactUv.y * (h - 1);

            for (int y = 0; y < h; y++)
            {
                float dy = y - cyPx;
                int row = y * w;
                for (int x = 0; x < w; x++)
                {
                    float dx = x - cxPx;
                    // 越靠近边缘拉扯越剧烈，保留中心轮廓锐度
                    int x1 = Mathf.Clamp((int)(cxPx + dx * 0.965f), 0, w - 1);
                    int y1 = Mathf.Clamp((int)(cyPx + dy * 0.965f), 0, h - 1);
                    int x2 = Mathf.Clamp((int)(cxPx + dx * 0.920f), 0, w - 1);
                    int y2 = Mathf.Clamp((int)(cyPx + dy * 0.920f), 0, h - 1);
                    int x3 = Mathf.Clamp((int)(cxPx + dx * 0.865f), 0, w - 1);
                    int y3 = Mathf.Clamp((int)(cyPx + dy * 0.865f), 0, h - 1);

                    int acc = lum[row + x] * 4
                        + lum[y1 * w + x1] * 3
                        + lum[y2 * w + x2] * 2
                        + lum[y3 * w + x3];
                    radLum[row + x] = (byte)(acc / 10);
                }
            }

            int meanLum = len > 0 ? (int)(lumSum / len) : 128;
            int thresh = Mathf.Clamp((int)(meanLum * 1.02f), 62, 194);

            // 3. 硬阈值二值化 + Sobel 边缘强化（让木筏边缘、海平线、炮管和光束清晰利落）
            byte[] mask = new byte[len];
            for (int y = 0; y < h; y++)
            {
                int yUp = y > 0 ? y - 1 : 0;
                int yDn = y < h - 1 ? y + 1 : h - 1;
                int row = y * w;
                for (int x = 0; x < w; x++)
                {
                    int xL = x > 0 ? x - 1 : 0;
                    int xR = x < w - 1 ? x + 1 : w - 1;

                    int gx = radLum[row + xR] - radLum[row + xL];
                    int gy = radLum[yDn * w + x] - radLum[yUp * w + x];
                    int edge = Mathf.Abs(gx) + Mathf.Abs(gy);

                    bool isBright = radLum[row + x] >= thresh;
                    bool isSharpEdge = edge >= 30;
                    mask[row + x] = (byte)((isBright || isSharpEdge) ? 1 : 0);
                }
            }

            Color32 pureBlack = new Color32(0, 0, 0, 255);
            Color32 pureWhite = new Color32(255, 255, 255, 255);

            Color32[] blackFrame = new Color32[len];
            Color32[] whiteFrame = new Color32[len];

            for (int i = 0; i < len; i++)
            {
                byte m = mask[i];
                // 阶段2（核心正相二值化）：亮空黑海极端黑白块面
                blackFrame[i] = m != 0 ? pureWhite : pureBlack;
                // 阶段3（黑空亮海反相帧）：纯粹黑白反相，彻底关掉红青重影
                whiteFrame[i] = m != 0 ? pureBlack : pureWhite;
            }

            _blackPhaseTex.SetPixels32(blackFrame);
            _blackPhaseTex.Apply(false);
            _whitePhaseTex.SetPixels32(whiteFrame);
            _whitePhaseTex.Apply(false);
            _hasCapturedFrame = true;
        }

        private void Update()
        {
            if (_cam == null) _cam = GetComponent<Camera>();

            // 锚定真实命中点屏幕坐标
            if (_hasWorldAnchor && _cam != null && (_active || _postImpactActive))
            {
                Vector3 vp = _cam.WorldToViewportPoint(_worldAnchorPos);
                if (vp.z > 0.2f)
                {
                    _impactUv = new Vector2(Mathf.Clamp01(vp.x), Mathf.Clamp01(vp.y));
                }
            }

            if (_previewMode != ImpactFramePreviewMode.None)
            {
                if (_previewLiveUpdate && Time.unscaledTime >= _nextLiveCaptureTime)
                {
                    _nextLiveCaptureTime = Time.unscaledTime + LivePreviewInterval;
                    _captureRequested = true;
                }
                return;
            }

            if (_active)
            {
                _age += Time.unscaledDeltaTime;
                if (_age >= _duration)
                {
                    // 阶段4：立刻解除黑白滤镜、恢复环境音、轰出重低音爆炸 + 切换低频重型震屏
                    _active = false;
                    _hasCapturedFrame = false;
                    _captureRequested = false;
                    _postImpactActive = true;
                    _postImpactAge = 0f;

                    RestoreAudioVacuum();
                    PlayBoomSfx();

                    if (_pendingDebugCrossExplosion)
                    {
                        _pendingDebugCrossExplosion = false;
                        GameObject expObj = new GameObject("IR_DebugEvaCrossExplosion");
                        CationEvaCrossExplosion exp = expObj.AddComponent<CationEvaCrossExplosion>();
                        exp.Initialize(_pendingDebugExplosionPos);
                    }
                }
            }
            else if (_postImpactActive)
            {
                _postImpactAge += Time.unscaledDeltaTime;
                if (_postImpactAge >= PostImpactDuration)
                {
                    _postImpactActive = false;
                    _hasWorldAnchor = false;
                }
            }
        }

        private void OnPreCull()
        {
            if (_cam == null) _cam = GetComponent<Camera>();
            if (_cam == null || (!_active && !_postImpactActive))
            {
                _cameraEffectApplied = false;
                return;
            }

            _savedFov = _cam.fieldOfView;
            _savedLocalPos = _cam.transform.localPosition;
            _savedLocalRot = _cam.transform.localRotation;
            _cameraEffectApplied = true;

            if (_active)
            {
                // 冲击帧 110ms 内：FOV 猛然骤缩(-11.5°) + 极高频小幅微颤
                float p = Mathf.Clamp01(_age / _duration);
                float punch = p < 0.25f ? (p / 0.25f) : 1f;
                _cam.fieldOfView = Mathf.Clamp(_savedFov - 11.5f * punch, 35f, 110f);

                float t = Time.unscaledTime * 68f;
                Vector3 jitter = new Vector3(
                    Mathf.Sin(t * 1.13f) * 0.036f,
                    Mathf.Cos(t * 1.47f) * 0.036f,
                    0f);
                Quaternion rotJitter = Quaternion.Euler(
                    Mathf.Sin(t * 1.71f) * 0.55f,
                    Mathf.Cos(t * 1.29f) * 0.45f,
                    Mathf.Sin(t * 2.03f) * 0.65f);
                _cam.transform.localPosition = _savedLocalPos + jitter;
                _cam.transform.localRotation = _savedLocalRot * rotJitter;
            }
            else if (_postImpactActive)
            {
                // 切回彩色瞬间：FOV 先猛烈外扩回弹(+7.5°)再归位 + 低频重型震屏
                float p = Mathf.Clamp01(_postImpactAge / PostImpactDuration);
                float fovOffset;
                if (p < 0.12f)
                {
                    fovOffset = Mathf.Lerp(-8f, 7.5f, p / 0.12f);
                }
                else
                {
                    float rt = (p - 0.12f) / 0.88f;
                    fovOffset = 7.5f * Mathf.Pow(1f - rt, 2.2f);
                }
                _cam.fieldOfView = Mathf.Clamp(_savedFov + fovOffset, 35f, 115f);

                float decay = Mathf.Pow(1f - p, 2.0f);
                float t = _postImpactAge * 14f;
                Vector3 heavyPos = new Vector3(
                    Mathf.Sin(t * 1.07f) * 0.26f * decay,
                    Mathf.Cos(t * 1.31f) * 0.28f * decay,
                    0f);
                Quaternion heavyRot = Quaternion.Euler(
                    Mathf.Sin(t * 1.19f) * 2.1f * decay,
                    Mathf.Cos(t * 0.93f) * 1.5f * decay,
                    Mathf.Sin(t * 1.43f) * 2.3f * decay);
                _cam.transform.localPosition = _savedLocalPos + heavyPos;
                _cam.transform.localRotation = _savedLocalRot * heavyRot;
            }
        }

        private void OnPostRender()
        {
            if (_cameraEffectApplied && _cam != null)
            {
                _cam.fieldOfView = _savedFov;
                _cam.transform.localPosition = _savedLocalPos;
                _cam.transform.localRotation = _savedLocalRot;
                _cameraEffectApplied = false;
            }
        }

        private void OnRenderImage(RenderTexture src, RenderTexture dest)
        {
            ImpactFramePreviewMode renderStage = ImpactFramePreviewMode.None;

            if (_previewMode != ImpactFramePreviewMode.None)
            {
                if (_captureRequested)
                {
                    _captureRequested = false;
                    CaptureAndBinarize(src);
                }
                if (_hasCapturedFrame)
                {
                    renderStage = _previewMode;
                }
            }
            else if (_active)
            {
                if (_captureRequested)
                {
                    _captureRequested = false;
                    CaptureAndBinarize(src);
                }
                if (_hasCapturedFrame)
                {
                    // 110ms 极速突变序列：0..27%(~30ms) 白闪黑裂痕 -> 27..68%(~45ms) 黑底白线 -> 68..100%(~35ms) 白底黑线+RGB色差
                    float p = Mathf.Clamp01(_age / _duration);
                    if (p < 0.27f) renderStage = ImpactFramePreviewMode.WhiteFlashPhase;
                    else if (p < 0.68f) renderStage = ImpactFramePreviewMode.BlackPhase;
                    else renderStage = ImpactFramePreviewMode.WhitePhase;
                }
            }

            if (renderStage == ImpactFramePreviewMode.None)
            {
                Graphics.Blit(src, dest);
                return;
            }

            if (renderStage == ImpactFramePreviewMode.WhiteFlashPhase)
            {
                Graphics.Blit(_whiteFlashTex, dest);
            }
            else if (renderStage == ImpactFramePreviewMode.BlackPhase)
            {
                Graphics.Blit(_blackPhaseTex, dest);
            }
            else
            {
                Graphics.Blit(_whitePhaseTex, dest);
            }

            DrawVectorOverlay(dest, renderStage);
        }

        private void DrawVectorOverlay(RenderTexture dest, ImpactFramePreviewMode stage)
        {
            EnsureSpeedLines();
            EnsureGlMaterial();
            if (_glMat == null)
            {
                return;
            }

            float aspect = Screen.height > 0 ? (float)Screen.width / Screen.height : 1.777f;
            float cx = _impactUv.x;
            float cy = _impactUv.y;

            RenderTexture prev = RenderTexture.active;
            RenderTexture.active = dest;
            GL.PushMatrix();
            GL.LoadOrtho();
            _glMat.SetPass(0);

            GL.Begin(GL.TRIANGLES);

            if (stage == ImpactFramePreviewMode.WhiteFlashPhase)
            {
                // 阶段1（~30ms 白闪）：整屏强白过曝，仅在命中点留下一道极细的黑色十字裂痕
                Color ink = Color.black;
                DrawSharpCrossFlare(cx, cy, aspect, 0.92f, 0.0048f, 0.64f, 0.0038f, ink);
            }
            else if (stage == ImpactFramePreviewMode.BlackPhase)
            {
                // 阶段2（~45ms 黑底白线）：88根极细尖刺白集中线向命中点疯狂汇聚 + 刺眼纯白十字星芒（含1帧极细猩红核心亮缝）
                DrawSpeedLines(cx, cy, aspect, 0f, 0f, Color.white, false);
                DrawSharpCrossFlare(cx, cy, aspect, 1.24f, 0.022f, 0.88f, 0.015f, Color.white);
                DrawSharpCrossFlare(cx, cy, aspect, 0.42f, 0.0042f, 0.28f, 0.0032f, new Color(0.95f, 0.09f, 0.14f, 1f));
            }
            else if (stage == ImpactFramePreviewMode.WhitePhase)
            {
                // 阶段3（黑空亮海反相帧）：关掉红青重影，使用与第2帧同款88根密而锐利的纯白针状集中线（外扩旋转制造突变）+ 收细的纯白十字星芒（无中心圆环）
                DrawSpeedLines(cx, cy, aspect, 0.26f, 0.08f, Color.white, false);
                DrawSharpCrossFlare(cx, cy, aspect, 1.24f, 0.011f, 0.86f, 0.0080f, Color.white);
            }

            GL.End();
            GL.PopMatrix();
            RenderTexture.active = prev;
        }

        private static void DrawSpeedLines(float cx, float cy, float aspect, float angleOffset, float radiusExpand, Color mainColor, bool withRgbSplit)
        {
            Color redSplit = new Color(0.95f, 0.10f, 0.15f, 0.90f);
            Color cyanSplit = new Color(0.08f, 0.90f, 1.00f, 0.90f);
            const float outerR = 1.85f;

            for (int i = 0; i < _speedLines.Length; i++)
            {
                SpeedLineSpec s = _speedLines[i];
                float ang = s.Angle + angleOffset;
                float rIn = s.InnerRadius + radiusExpand;
                float halfA = s.OuterHalfAngle;

                float tipX = cx + (Mathf.Cos(ang) * rIn) / aspect;
                float tipY = cy + Mathf.Sin(ang) * rIn;

                float outLX = cx + (Mathf.Cos(ang - halfA) * outerR) / aspect;
                float outLY = cy + Mathf.Sin(ang - halfA) * outerR;

                float outRX = cx + (Mathf.Cos(ang + halfA) * outerR) / aspect;
                float outRY = cy + Mathf.Sin(ang + halfA) * outerR;

                if (withRgbSplit && s.AccentSplit)
                {
                    float sx = 0.0055f;
                    float sy = 0.0035f;
                    EmitTri(tipX + sx, tipY + sy, outLX + sx, outLY + sy, outRX + sx, outRY + sy, redSplit);
                    EmitTri(tipX - sx, tipY - sy, outLX - sx, outLY - sy, outRX - sx, outRY - sy, cyanSplit);
                }

                EmitTri(tipX, tipY, outLX, outLY, outRX, outRY, mainColor);
            }
        }

        private static void DrawSharpCrossFlare(
            float cx, float cy, float aspect,
            float vertHalfLen, float vertHalfWidth,
            float horizHalfLen, float horizHalfWidth,
            Color color)
        {
            float vw = vertHalfWidth / aspect;
            float hl = horizHalfLen / aspect;

            // 垂直极端尖锐菱形光柱（4个尖刺三角形组成零锯齿锐利星芒）
            EmitTri(cx, cy + vertHalfLen, cx - vw, cy, cx + vw, cy, color);
            EmitTri(cx, cy - vertHalfLen, cx + vw, cy, cx - vw, cy, color);

            // 水平极端尖锐菱形光翼
            EmitTri(cx - hl, cy, cx, cy + horizHalfWidth, cx, cy - horizHalfWidth, color);
            EmitTri(cx + hl, cy, cx, cy - horizHalfWidth, cx, cy + horizHalfWidth, color);

            // 两条更短更细的斜向副星芒（长度仅为横臂 14%、宽度 22%，突出主十字锋利度且不在中心形成圆环）
            float diagL = horizHalfLen * 0.14f;
            float diagW = horizHalfWidth * 0.22f;
            DrawAngledNeedleDiamond(cx, cy, aspect, 0.785398f, diagL, diagW, color);
            DrawAngledNeedleDiamond(cx, cy, aspect, -0.785398f, diagL, diagW, color);
        }

        private static void DrawAngledNeedleDiamond(float cx, float cy, float aspect, float angle, float halfLen, float halfWidth, Color color)
        {
            float cos = Mathf.Cos(angle);
            float sin = Mathf.Sin(angle);
            float lx = (cos * halfLen) / aspect;
            float ly = sin * halfLen;
            float wx = (-sin * halfWidth) / aspect;
            float wy = cos * halfWidth;

            EmitTri(cx + lx, cy + ly, cx - wx, cy - wy, cx + wx, cy + wy, color);
            EmitTri(cx - lx, cy - ly, cx + wx, cy + wy, cx - wx, cy - wy, color);
        }

        private static void EmitTri(float x0, float y0, float x1, float y1, float x2, float y2, Color color)
        {
            GL.Color(color);
            GL.Vertex3(x0, y0, 0f);
            GL.Vertex3(x1, y1, 0f);
            GL.Vertex3(x2, y2, 0f);
        }

        private void OnDisable()
        {
            StopTearSfx();
            RestoreAudioVacuum();
            if (_cameraEffectApplied && _cam != null)
            {
                _cam.fieldOfView = _savedFov;
                _cam.transform.localPosition = _savedLocalPos;
                _cam.transform.localRotation = _savedLocalRot;
                _cameraEffectApplied = false;
            }
        }

        private void OnDestroy()
        {
            StopTearSfx();
            RestoreAudioVacuum();
            if (_captureRT != null) { _captureRT.Release(); Destroy(_captureRT); _captureRT = null; }
            if (_readTex != null) { Destroy(_readTex); _readTex = null; }
            if (_whiteFlashTex != null) { Destroy(_whiteFlashTex); _whiteFlashTex = null; }
            if (_blackPhaseTex != null) { Destroy(_blackPhaseTex); _blackPhaseTex = null; }
            if (_whitePhaseTex != null) { Destroy(_whitePhaseTex); _whitePhaseTex = null; }
            if (_glMat != null) { Destroy(_glMat); _glMat = null; }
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
