using System.Collections.Generic;
using IndustrialRaft.Core;
using IndustrialRaft.Patches;
using IndustrialRaft.Systems;
using IndustrialRaft.Systems.Config;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Machines
{
    /// <summary>
    /// 重型电动推进引擎（90007，3x3 甲板中央大明轮）：
    /// 1. 额定功率 180W，承重 250 地基（冗余至 300 地基半速），由电网供电驱动船体航行；
    /// 2. 对准按 E 启停（跳闸时优先合闸复位），按 R 或手持工业扳手左键切换前进/倒船方向；
    /// 3. 完整实现 IStatefulMachine，自动支持存档持久化与房主权威多人联机同步；
    /// 4. 通过 RaftVelocityManager 补丁无缝接入原版木筏物理推进、舵轮转向与抛锚系统。
    /// </summary>
    public class ElectricEngineNode : MonoBehaviour, IRaycastable, IStatefulMachine, IWrenchInteractable
    {
        public const string TypeId = "EENGINE";

        public static float RatedPowerW
        {
            get
            {
                ElectricEngineConfig cfg = GameConfigStore.GetElectricEngineConfig();
                return cfg != null ? cfg.RatedPowerW : 0f;
            }
        }

        public static int BaseMotorStrength
        {
            get
            {
                ElectricEngineConfig cfg = GameConfigStore.GetElectricEngineConfig();
                return cfg != null ? cfg.MotorStrength : 0;
            }
        }

        public static int BaseExtraMotorStrength
        {
            get
            {
                ElectricEngineConfig cfg = GameConfigStore.GetElectricEngineConfig();
                return cfg != null ? cfg.ExtraMotorStrength : 0;
            }
        }

        public static float BaseRaftSpeed
        {
            get
            {
                ElectricEngineConfig cfg = GameConfigStore.GetElectricEngineConfig();
                return cfg != null ? cfg.RaftSpeed : 0f;
            }
        }
        // 放置锚点位于左侧支撑甲板（0,0,0），中央大明轮相对锚点向右偏移 1 格（+1.5m）伸入水池
        public static readonly Vector3 CenterLocalOffset = new Vector3(1.5f, 0f, 0f);

        public Transform paddleWheelPivot;
        public Transform pinionGearPivot;
        public Transform throttleLeverPivot;
        public Transform directionLeverPivot;
        public Renderer indicatorRenderer;
        public GameObject interactTriggerObject;

        private bool _isPlaced;
        private bool _switchOn;
        private bool _forward = true;
        private bool _isPowered;
        private bool _isGridTripped;

        private float _currentWheelSpeed;
        private float _throttleAngle;
        private float _directionAngle;
        private Material _indicatorMat;
        private ElectricEngineAudio _engineAudio;

        private bool _isHovered;
        private string _feedbackMessage;
        private float _feedbackTimer;

        public bool IsPlaced
        {
            get { return _isPlaced; }
        }

        public bool IsSwitchOn
        {
            get { return _switchOn; }
        }

        public bool IsForward
        {
            get { return _forward; }
        }

        public bool IsDemandingPower
        {
            get { return _isPlaced && _switchOn; }
        }

        public bool IsGridTripped
        {
            get { return _isGridTripped; }
        }

        /// <summary>
        /// 引擎是否处于有效推进运行态（已放置、开关开启、电网供电正常且未跳闸）。
        /// </summary>
        public bool IsRunning
        {
            get { return _isPlaced && _switchOn && _isPowered && !_isGridTripped; }
        }

        public int MotorStrength
        {
            get { return IsRunning ? BaseMotorStrength : 0; }
        }

        public int ExtraMotorStrength
        {
            get { return IsRunning ? BaseExtraMotorStrength : 0; }
        }

        public float RaftSpeed
        {
            get { return IsRunning ? BaseRaftSpeed : 0f; }
        }

        public Vector3 PushDirection
        {
            get
            {
                if (!IsRunning)
                {
                    return Vector3.zero;
                }
                Vector3 fwd = transform.forward;
                fwd.y = 0f;
                if (fwd.sqrMagnitude < 0.0001f)
                {
                    return Vector3.zero;
                }
                fwd.Normalize();
                return _forward ? fwd : -fwd;
            }
        }

        /// <summary>
        /// 返回右前侧防水接线盒底部在世界空间的位置，用于自动吸附最近的甲板电缆。
        /// </summary>
        public Vector3 GetJunctionCableBasePosition()
        {
            return transform.TransformPoint(CenterLocalOffset + new Vector3(1.58f, 0.08f, 1.56f));
        }

        public void OnBlockPlacedInterface()
        {
            ActivateEngine();
        }

        public void OnBlockPlaced()
        {
            ActivateEngine();
        }

        private void ActivateEngine()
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

            EnsureInteractTriggerLayer();
            _engineAudio = gameObject.GetComponent<ElectricEngineAudio>();
            if (_engineAudio == null)
            {
                _engineAudio = gameObject.AddComponent<ElectricEngineAudio>();
            }
            _engineAudio.Configure(CenterLocalOffset);
            _engineAudio.SetRunningState(IsRunning, true);

            PowerGridManager.RegisterElectricEngine(this);
            MachineStateRegistry.Register(this);
            PropulsionPatches.RequestRecalculateMotors();
            UpdateVisuals(0f);

            if (IndustrialRaftPlugin.Log != null)
            {
                IndustrialRaftPlugin.Log.LogInfo(string.Format(
                    "[IndustrialRaft] ElectricEngine placed (localEuler={0}, worldFwd={1}).",
                    transform.localEulerAngles, transform.forward));
            }
        }

        private void OnDestroy()
        {
            if (_isPlaced)
            {
                MachineStateRegistry.Unregister(this);
                PowerGridManager.UnregisterElectricEngine(this);
                PropulsionPatches.RequestRecalculateMotors();
            }
        }

        public void SetGridState(bool powered, bool tripped)
        {
            bool wasRunning = IsRunning;
            bool changed = (_isPowered != powered) || (_isGridTripped != tripped);
            _isPowered = powered;
            _isGridTripped = tripped;
            if (changed)
            {
                UpdateVisuals(0f);
            }
            if (wasRunning != IsRunning)
            {
                PropulsionPatches.RequestRecalculateMotors();
            }
        }

        public void TogglePower()
        {
            if (!_isPlaced)
            {
                return;
            }
            _switchOn = !_switchOn;
            PowerGridManager.RecalculatePowerGrid(0f);
            PropulsionPatches.RequestRecalculateMotors();
            UpdateVisuals(0f);
            if (IndustrialRaftPlugin.Log != null)
            {
                IndustrialRaftPlugin.Log.LogInfo(string.Format(
                    "[IndustrialRaft] ElectricEngine power={0}, fwd={1}, running={2}, pushDir={3}",
                    _switchOn, _forward, IsRunning, PushDirection));
            }
        }

        public void ToggleDirection()
        {
            if (!_isPlaced)
            {
                return;
            }
            _forward = !_forward;
            PropulsionPatches.RequestRecalculateMotors();
            UpdateVisuals(0f);
            if (IndustrialRaftPlugin.Log != null)
            {
                IndustrialRaftPlugin.Log.LogInfo(string.Format(
                    "[IndustrialRaft] ElectricEngine direction={0}, running={1}, pushDir={2}",
                    _forward ? "Forward" : "Reverse", IsRunning, PushDirection));
            }
        }

        public string GetStatusLabel()
        {
            string dirStr = _forward
                ? LocalizationStore.T("hud.engine.dir_forward_detail")
                : LocalizationStore.T("hud.engine.dir_reverse_detail");
            if (_isGridTripped)
            {
                return LocalizationStore.T("hud.engine.status_tripped",
                    _switchOn ? LocalizationStore.T("hud.engine.state_switch_on") : LocalizationStore.T("hud.engine.state_stopped"),
                    _switchOn ? LocalizationStore.T("hud.engine.action_stop") : LocalizationStore.T("hud.engine.action_start"));
            }
            if (!_switchOn)
            {
                return LocalizationStore.T("hud.engine.status_stopped", dirStr);
            }
            if (!_isPowered)
            {
                return LocalizationStore.T("hud.engine.status_no_power", RatedPowerW, dirStr);
            }

            string thrustNote = LocalizationStore.T("hud.engine.thrust_full");
            Raft raft = ComponentManager<Raft>.Value;
            if (raft != null && raft.IsAnchored)
            {
                thrustNote = LocalizationStore.T("hud.engine.thrust_anchored");
            }
            else if (RaftVelocityManager.MotorWheelWeightStrength == MotorWheel.WeightStrength.Weak)
            {
                thrustNote = LocalizationStore.T("hud.engine.thrust_weak");
            }
            else if (RaftVelocityManager.MotorWheelWeightStrength == MotorWheel.WeightStrength.NotStrongEnough)
            {
                thrustNote = LocalizationStore.T("hud.engine.thrust_overweight");
            }

            return LocalizationStore.T("hud.engine.status_running",
                dirStr, thrustNote, RatedPowerW);
        }

        // =========================================================================
        // IStatefulMachine 实现（统一持久化 + 多人联机房主权威同步）
        // =========================================================================

        public string MachineTypeId
        {
            get { return TypeId; }
        }

        public Transform MachineTransform
        {
            get { return transform; }
        }

        public void WriteState(Dictionary<string, string> data)
        {
            data["on"] = _switchOn ? "1" : "0";
            data["fwd"] = _forward ? "1" : "0";
        }

        public void ApplyState(Dictionary<string, string> data)
        {
            if (data == null)
            {
                return;
            }
            _switchOn = StateCodec.GetBool(data, "on", _switchOn);
            _forward = StateCodec.GetBool(data, "fwd", _forward);
            PropulsionPatches.RequestRecalculateMotors();
            UpdateVisuals(0f);
        }

        public bool ExecuteHostCommand(string command, Dictionary<string, string> args, out string feedback)
        {
            feedback = string.Empty;
            if (command == "toggle")
            {
                TogglePower();
                feedback = _switchOn
                    ? LocalizationStore.T("hud.engine.started")
                    : LocalizationStore.T("hud.engine.stopped");
                return true;
            }
            if (command == "reverse")
            {
                ToggleDirection();
                feedback = _forward
                    ? LocalizationStore.T("hud.engine.dir_switched_fwd")
                    : LocalizationStore.T("hud.engine.dir_switched_rev");
                return true;
            }
            return false;
        }

        private void EnsureInteractTriggerLayer()
        {
            if (interactTriggerObject == null)
            {
                return;
            }
            int rayLayer = LayerMask.NameToLayer("RaycastInteractable");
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

            if (_feedbackTimer > 0f)
            {
                _feedbackTimer -= Time.deltaTime;
                if (_feedbackTimer <= 0f)
                {
                    _feedbackMessage = null;
                }
            }

            if (_engineAudio != null)
            {
                _engineAudio.SetRunningState(IsRunning, false);
            }

            UpdateVisuals(Time.deltaTime);
        }

        private void UpdateVisuals(float dt)
        {
            // 1. 中央大明轮平滑转动动画（VisualRoot 已绕 Y 旋转 180°，负向绕局部 X 旋转可使入水桨叶向 -Z 划水、推动船体向 +Z 前进）
            float targetWheelSpeed = 0f;
            if (IsRunning)
            {
                float dirSign = _forward ? -1f : 1f;
                float loadScale = 1f;
                Raft raft = ComponentManager<Raft>.Value;
                if (raft != null && raft.IsAnchored)
                {
                    loadScale = 0.22f;
                }
                else if (RaftVelocityManager.MotorWheelWeightStrength == MotorWheel.WeightStrength.Weak)
                {
                    loadScale = 0.55f;
                }
                else if (RaftVelocityManager.MotorWheelWeightStrength == MotorWheel.WeightStrength.NotStrongEnough)
                {
                    loadScale = 0.18f;
                }
                targetWheelSpeed = dirSign * 95f * loadScale;
            }

            if (dt > 0f)
            {
                _currentWheelSpeed = Mathf.MoveTowards(_currentWheelSpeed, targetWheelSpeed, dt * 110f);
                if (Mathf.Abs(_currentWheelSpeed) > 0.05f)
                {
                    if (paddleWheelPivot != null)
                    {
                        paddleWheelPivot.Rotate(Vector3.right, _currentWheelSpeed * dt, Space.Self);
                    }
                    // 18T 大齿轮 / 10T 小齿轮 = 1.8 齿比，小齿轮与驱动轴反向高速旋转
                    if (pinionGearPivot != null)
                    {
                        pinionGearPivot.Rotate(Vector3.right, -_currentWheelSpeed * 1.8f * dt, Space.Self);
                    }
                }
            }

            // 2. 控制台红柄启停杆 & 黄铜方向杆平滑摆动
            float targetThrottle = _switchOn ? 24f : -18f;
            float targetDir = _forward ? -18f : 18f;
            if (dt > 0f)
            {
                _throttleAngle = Mathf.MoveTowards(_throttleAngle, targetThrottle, dt * 140f);
                _directionAngle = Mathf.MoveTowards(_directionAngle, targetDir, dt * 140f);
            }
            else
            {
                _throttleAngle = targetThrottle;
                _directionAngle = targetDir;
            }

            if (throttleLeverPivot != null)
            {
                throttleLeverPivot.localRotation = Quaternion.Euler(_throttleAngle, 0f, 0f);
            }
            if (directionLeverPivot != null)
            {
                directionLeverPivot.localRotation = Quaternion.Euler(_directionAngle, 0f, 0f);
            }

            // 3. 接线盒与控制台状态指示灯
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
                else if (IsRunning)
                {
                    baseCol = new Color(0.14f, 0.96f, 0.65f, 1f);
                    emisCol = new Color(0.12f, 0.85f, 0.55f, 1f) * 1.1f;
                }
                else if (_isPowered)
                {
                    baseCol = new Color(0.95f, 0.72f, 0.18f, 1f);
                    emisCol = new Color(0.55f, 0.38f, 0.08f, 1f);
                }
                else
                {
                    baseCol = new Color(0.55f, 0.14f, 0.14f, 1f);
                    emisCol = new Color(0.18f, 0.04f, 0.04f, 1f);
                }

                if (_indicatorMat.HasProperty("_Color"))
                {
                    _indicatorMat.color = baseCol;
                }
                if (_indicatorMat.HasProperty("_EmissionColor"))
                {
                    _indicatorMat.EnableKeyword("_EMISSION");
                    _indicatorMat.SetColor("_EmissionColor", emisCol);
                }
            }
        }

        // =========================================================================
        // IRaycastable：准星 HUD 提示 + E 键启停/复位 + R 键换向
        // =========================================================================

        public void OnIsRayed()
        {
            if (!_isPlaced || CanvasHelper.ActiveMenu != MenuType.None)
            {
                return;
            }

            Network_Player localPlayer = ComponentManager<Network_Player>.Value;
            if (localPlayer == null || localPlayer.canvas == null || localPlayer.canvas.displayTextManager == null)
            {
                return;
            }

            _isHovered = true;

            if (MyInput.GetButtonDown("Interact"))
            {
                string fb;
                IndustrialNetworkSync.RequestMachineCommand(this, "toggle", null, out fb);
                _feedbackMessage = !string.IsNullOrEmpty(fb)
                    ? fb
                    : (_switchOn ? LocalizationStore.T("hud.engine.started") : LocalizationStore.T("hud.engine.stopped"));
                _feedbackTimer = 1.6f;
            }
            else if (Input.GetKeyDown(KeyCode.R))
            {
                string fb;
                IndustrialNetworkSync.RequestMachineCommand(this, "reverse", null, out fb);
                _feedbackMessage = !string.IsNullOrEmpty(fb)
                    ? fb
                    : (_forward ? LocalizationStore.T("hud.engine.dir_short_fwd") : LocalizationStore.T("hud.engine.dir_short_rev"));
                _feedbackTimer = 1.6f;
            }

            if (!string.IsNullOrEmpty(_feedbackMessage))
            {
                IndustrialRaft.Compat.RaftGameFacade.ShowPlainPrompt(_feedbackMessage, localPlayer);
            }
            else if (_isGridTripped)
            {
                IndustrialRaft.Compat.RaftGameFacade.ShowInteractPrompt(GetStatusLabel(), localPlayer);
            }
            else
            {
                IndustrialRaft.Compat.RaftGameFacade.ShowDualPrompt(
                    GetStatusLabel(),
                    IndustrialRaft.Compat.RaftGameFacade.GetInteractKey(),
                    LocalizationStore.T("hud.engine.prompt_reverse"),
                    IndustrialRaft.Compat.RaftGameFacade.GetRotateKey(),
                    localPlayer);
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
            IndustrialNetworkSync.RequestMachineCommand(this, "reverse", null, out fb);
            toastMessage = !string.IsNullOrEmpty(fb) ? fb : GetStatusLabel();
            return true;
        }

        public void OnRayExit()
        {
            if (_isHovered)
            {
                _isHovered = false;
                Network_Player localPlayer = ComponentManager<Network_Player>.Value;
                if (localPlayer != null && localPlayer.canvas != null && localPlayer.canvas.displayTextManager != null)
                {
                    localPlayer.canvas.displayTextManager.HideDisplayTexts();
                }
            }
        }
    }
}
