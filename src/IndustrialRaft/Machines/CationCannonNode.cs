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
        public Renderer indicatorRenderer;
        public Renderer muzzleGlowRenderer;
        public Renderer[] chargeBarRenderers;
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
        private Material[] _chargeBarMats;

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
            GameObject vfxObj = new GameObject("IR_CationBeamVfx");
            CationBeamVfx fx = vfxObj.AddComponent<CationBeamVfx>();
            fx.Initialize(startPos, endPos);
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
    /// 阳离子炮发射光束与落点等离子冲击球视觉特效（自动衰减销毁）。
    /// </summary>
    internal class CationBeamVfx : MonoBehaviour
    {
        private const float Lifetime = 0.85f;
        private float _age;
        private LineRenderer _coreBeam;
        private LineRenderer _outerBeam;
        private Transform _impactSphere;
        private Transform _muzzleSphere;
        private Material _coreMat;
        private Material _outerMat;
        private Material _sphereMat;

        public void Initialize(Vector3 startPos, Vector3 endPos)
        {
            Shader shader = Shader.Find("Sprites/Default");
            if (shader == null) shader = Shader.Find("Unlit/Color");

            _coreMat = new Material(shader);
            _outerMat = new Material(shader);

            _coreBeam = gameObject.AddComponent<LineRenderer>();
            _coreBeam.positionCount = 2;
            _coreBeam.SetPosition(0, startPos);
            _coreBeam.SetPosition(1, endPos);
            _coreBeam.startWidth = 0.36f;
            _coreBeam.endWidth = 0.24f;
            _coreBeam.material = _coreMat;
            _coreBeam.startColor = new Color(0.85f, 0.98f, 1.0f, 1f);
            _coreBeam.endColor = new Color(0.55f, 0.92f, 1.0f, 1f);

            GameObject outerObj = new GameObject("OuterBeam");
            outerObj.transform.SetParent(transform, false);
            _outerBeam = outerObj.AddComponent<LineRenderer>();
            _outerBeam.positionCount = 2;
            _outerBeam.SetPosition(0, startPos);
            _outerBeam.SetPosition(1, endPos);
            _outerBeam.startWidth = 1.15f;
            _outerBeam.endWidth = 0.85f;
            _outerBeam.material = _outerMat;
            _outerBeam.startColor = new Color(0.32f, 0.58f, 1.0f, 0.55f);
            _outerBeam.endColor = new Color(0.58f, 0.26f, 1.0f, 0.45f);

            _sphereMat = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_CationImpact",
                new Color(0.45f, 0.88f, 1.0f, 1f),
                0.0f,
                0.9f,
                new Color(0.45f, 0.82f, 1.0f, 1f) * 2.5f);

            GameObject muzzleObj = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(muzzleObj.GetComponent<Collider>());
            muzzleObj.transform.SetParent(transform, false);
            muzzleObj.transform.position = startPos;
            muzzleObj.transform.localScale = Vector3.one * 1.4f;
            muzzleObj.GetComponent<Renderer>().sharedMaterial = _sphereMat;
            _muzzleSphere = muzzleObj.transform;

            GameObject impactObj = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(impactObj.GetComponent<Collider>());
            impactObj.transform.SetParent(transform, false);
            impactObj.transform.position = endPos;
            impactObj.transform.localScale = Vector3.one * 2.4f;
            impactObj.GetComponent<Renderer>().sharedMaterial = _sphereMat;
            _impactSphere = impactObj.transform;
        }

        private void Update()
        {
            _age += Time.deltaTime;
            float t = Mathf.Clamp01(_age / Lifetime);
            float inv = 1f - t;

            if (_coreBeam != null)
            {
                _coreBeam.startWidth = 0.36f * inv;
                _coreBeam.endWidth = 0.24f * inv;
            }
            if (_outerBeam != null)
            {
                _outerBeam.startWidth = 1.15f * inv;
                _outerBeam.endWidth = 0.85f * inv;
            }
            if (_muzzleSphere != null)
            {
                _muzzleSphere.localScale = Vector3.one * Mathf.Lerp(1.6f, 0.1f, t);
            }
            if (_impactSphere != null)
            {
                float scale = t < 0.25f
                    ? Mathf.Lerp(2.0f, 8.5f, t / 0.25f)
                    : Mathf.Lerp(8.5f, 0.2f, (t - 0.25f) / 0.75f);
                _impactSphere.localScale = Vector3.one * scale;
            }

            if (_age >= Lifetime)
            {
                Destroy(gameObject);
            }
        }
    }
}
