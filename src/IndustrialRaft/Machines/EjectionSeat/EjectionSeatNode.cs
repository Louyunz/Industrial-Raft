using System;
using System.Collections.Generic;
using System.Globalization;
using IndustrialRaft.Compat;
using IndustrialRaft.Core;
using IndustrialRaft.Systems;
using IndustrialRaft.Systems.Config;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Machines
{
    /// <summary>
    /// 电磁弹射座椅主控节点（2×2 甲板）：
    /// - 底座集成转向模块 (YawPivot)、俯仰射角电磁加速轨道 (PitchPivot)、弹射滑车 + 原版沙发座椅 (CarriagePivot)
    ///   以及固定在右前角的附属 3D 调参终端（实时 CJK LCD 屏 + 9 颗物理按键）；
    /// - 接入木筏电网充能（充能 280W / 满能待机 25W），玩家设定仰角(高度)、方向、速度与倒计时后坐上沙发，
    ///   倒计时归零瞬间电磁滑车沿轨道暴冲并将玩家直接弹射出去，生死有命摔死不管。
    /// </summary>
    public sealed class EjectionSeatNode : MonoBehaviour,
        IStatefulMachine, IWrenchInteractable, IMachineDisplayName, IPowerConsumerNode
    {
        public PowerEndpointKind PowerKind { get { return PowerEndpointKind.EjectionSeat; } }
        public bool IsPowerNodePlaced { get { return IsPlaced; } }
        public Transform PowerNodeTransform { get { return transform; } }
        public bool CanResetPowerBreaker { get { return false; } }
        public bool HasDualPowerLeads { get { return true; } }
        public float CurrentPowerGridDemandW { get { return CurrentPowerDemandW; } }
        public void SetGridPowerState(bool powered, bool tripped) { SetGridState(powered, tripped); }
        public Vector3 GetPowerWorldCenter() { return GetCableBaseWorldPosition(); }
        public Vector3 GetPowerCableBaseWorldPosition() { return GetCableBaseWorldPosition(); }
        public void GetPowerTerminalPositions(Vector3 towardWorldPoint, out Vector3 posRed, out Vector3 posBlue, out Vector3 posJunction, out Vector3 exitDir)
        {
            Transform t = transform;
            posRed = t.TransformPoint(new Vector3(-0.11f, 0.26f, -1.27f));
            posBlue = t.TransformPoint(new Vector3(0.11f, 0.26f, -1.27f));
            posJunction = t.TransformPoint(new Vector3(0f, 0.22f, -1.38f));
            exitDir = (-t.forward - t.up * 0.20f).normalized;
        }

        public Transform yawPivot;
        public Transform pitchPivot;
        public Transform carriagePivot;
        public Transform seatAnchor;
        public Transform disembarkPoint;
        public Renderer screenRenderer;
        public Renderer statusLedRenderer;
        public Renderer[] chargeBarRenderers;
        public Renderer[] railGlowRenderers;

        // 配置参数
        private float _chargingPowerW = 280f;
        private float _standbyPowerW = 25f;
        private float _chargeDurationSec = 4.0f;
        private float _minPitchDeg = EjectionSeatLogic.DefaultMinPitchDeg;
        private float _maxPitchDeg = EjectionSeatLogic.DefaultMaxPitchDeg;
        private float _minSpeedMps = EjectionSeatLogic.DefaultMinSpeedMps;
        private float _maxSpeedMps = EjectionSeatLogic.DefaultMaxSpeedMps;
        private int _minCountdownSec = EjectionSeatLogic.DefaultMinCountdownSec;
        private int _maxCountdownSec = EjectionSeatLogic.DefaultMaxCountdownSec;

        // 持久化与联机同步状态
        private bool _isPlaced;
        private bool _switchOn = true;
        private bool _isGridPowered;
        private bool _isGridTripped;
        private float _targetPitchDeg = EjectionSeatLogic.DefaultPitchDeg;
        private float _targetYawDeg = 0f;
        private float _targetSpeedMps = EjectionSeatLogic.DefaultSpeedMps;
        private int _countdownSec = EjectionSeatLogic.DefaultCountdownSec;
        private float _chargeFraction = 0f;

        // 运行时机械运动状态
        private float _currentYawDeg = 0f;
        private float _currentPitchDeg = EjectionSeatLogic.DefaultPitchDeg;
        private float _carriageSlideOffset = 0f;
        private Vector3 _carriageRestLocalPos = new Vector3(0f, 0.13f, -0.25f);
        private bool _carriageRestCaptured;

        // 乘坐与弹射阶段状态
        private Network_Player _seatedPlayer;
        private bool _isArmedCountdown;
        private float _countdownRemaining;
        private int _lastBeepSecond = -1;
        private bool _isLaunching;
        private float _launchAnimTime;
        private bool _playerReleasedThisLaunch;
        private bool _isResettingCarriage;
        private float _sitLeaveLockTimer;

        // 3D 终端 MFD 屏幕贴图缓存
        private const int ScreenW = 256;
        private const int ScreenH = 180;
        private Texture2D _screenTex;
        private Color32[] _screenPx;
        private bool _screenDirty = true;
        private float _nextScreenRefreshTime;

        // 空间音频源与静态程序化合成音效
        private AudioSource _audioSource;
        private static AudioClip _beepClip;
        private static AudioClip _highBeepClip;
        private static AudioClip _launchBoomClip;
        private static AudioClip _clickClip;

        private const float CarriageLaunchTravelMeters = 4.35f;
        private const float CarriageLaunchDurationSec = 0.22f;
        private const float CarriageRetractSpeedMps = 2.8f;

        public string MachineTypeId { get { return "EJECT"; } }
        public string MachineDisplayName { get { return LocalizationStore.T("item.ejection_seat.name"); } }
        public bool IsPlaced { get { return _isPlaced; } }
        public Transform MachineTransform { get { return transform; } }
        public bool IsWrenchTargetActive { get { return _isPlaced; } }
        public bool SwitchOn { get { return _switchOn; } }
        public bool IsGridPowered { get { return _isGridPowered; } }
        public bool IsGridTripped { get { return _isGridTripped; } }
        public bool HasSeatedPlayer { get { return _seatedPlayer != null; } }
        public bool IsLaunching { get { return _isLaunching; } }
        public float ChargeFraction { get { return _chargeFraction; } }

        public Vector3 GetCableBaseWorldPosition()
        {
            return transform.TransformPoint(new Vector3(0f, 0.24f, -1.25f));
        }

        public float CurrentPowerDemandW
        {
            get
            {
                if (!_isPlaced || !_switchOn)
                {
                    return 0f;
                }
                return _chargeFraction < 0.999f ? _chargingPowerW : _standbyPowerW;
            }
        }

        private void Awake()
        {
            LoadConfig();
            EnsureAudioClips();
        }

        private void Start()
        {
            Block blk = GetComponent<Block>();
            if (!_isPlaced && blk != null && blk.hasBeenPlaced)
            {
                ActivateMachine();
            }
            CaptureCarriageRestPosition();
            ResolveVisualReferencesIfNeeded();
            InitScreenTexture();
            ApplyMechanicalTransformsImmediate();
        }

        public void OnBlockPlaced() { ActivateMachine(); }
        public void OnBlockPlacedInterface() { ActivateMachine(); }

        private void ActivateMachine()
        {
            if (_isPlaced)
            {
                return;
            }
            _isPlaced = true;
            LoadConfig();
            ResolveVisualReferencesIfNeeded();
            CaptureCarriageRestPosition();
            InitScreenTexture();
            EnsureAudioSource();
            MachineStateRegistry.Register(this);
            PowerGridManager.RegisterNode(this);
            _screenDirty = true;
        }

        private void OnDestroy()
        {
            if (_seatedPlayer != null)
            {
                ForceDisembarkSeatedPlayer(false);
            }
            MachineStateRegistry.Unregister(this);
            PowerGridManager.UnregisterNode(this);
            if (_screenTex != null)
            {
                Destroy(_screenTex);
                _screenTex = null;
            }
        }

        private void LoadConfig()
        {
            EjectionSeatConfig cfg = GameConfigStore.GetEjectionSeatConfig();
            if (cfg == null)
            {
                return;
            }
            if (cfg.ChargingPowerW > 0f) _chargingPowerW = cfg.ChargingPowerW;
            if (cfg.StandbyPowerW >= 0f) _standbyPowerW = cfg.StandbyPowerW;
            if (cfg.ChargeDurationSeconds > 0.1f) _chargeDurationSec = cfg.ChargeDurationSeconds;
            _minPitchDeg = cfg.MinPitchDeg > 0f ? cfg.MinPitchDeg : EjectionSeatLogic.DefaultMinPitchDeg;
            _maxPitchDeg = cfg.MaxPitchDeg > _minPitchDeg ? cfg.MaxPitchDeg : EjectionSeatLogic.DefaultMaxPitchDeg;
            _minSpeedMps = cfg.MinSpeedMps > 0f ? cfg.MinSpeedMps : EjectionSeatLogic.DefaultMinSpeedMps;
            _maxSpeedMps = cfg.MaxSpeedMps > _minSpeedMps ? cfg.MaxSpeedMps : EjectionSeatLogic.DefaultMaxSpeedMps;
            _minCountdownSec = cfg.MinCountdownSec >= 0 ? cfg.MinCountdownSec : EjectionSeatLogic.DefaultMinCountdownSec;
            _maxCountdownSec = cfg.MaxCountdownSec >= _minCountdownSec ? cfg.MaxCountdownSec : EjectionSeatLogic.DefaultMaxCountdownSec;

            if (!_isPlaced)
            {
                _targetPitchDeg = EjectionSeatLogic.ClampPitch(cfg.DefaultPitchDeg, _minPitchDeg, _maxPitchDeg);
                _currentPitchDeg = _targetPitchDeg;
                _targetSpeedMps = EjectionSeatLogic.ClampSpeed(cfg.DefaultSpeedMps, _minSpeedMps, _maxSpeedMps);
                _countdownSec = EjectionSeatLogic.ClampCountdown(cfg.DefaultCountdownSec, _minCountdownSec, _maxCountdownSec);
            }
        }

        private void CaptureCarriageRestPosition()
        {
            if (!_carriageRestCaptured && carriagePivot != null)
            {
                _carriageRestLocalPos = carriagePivot.localPosition;
                _carriageRestCaptured = true;
            }
        }

        private void ResolveVisualReferencesIfNeeded()
        {
            Transform vr = transform.Find("VisualRoot");
            if (vr == null) return;
            if (yawPivot == null) yawPivot = vr.Find("YawPivot");
            if (pitchPivot == null && yawPivot != null) pitchPivot = yawPivot.Find("PitchPivot");
            if (carriagePivot == null && pitchPivot != null) carriagePivot = pitchPivot.Find("CarriagePivot");
            if (seatAnchor == null && carriagePivot != null) seatAnchor = carriagePivot.Find("SeatPlayerAnchor");
            if (disembarkPoint == null) disembarkPoint = vr.Find("DisembarkPoint");
            if (screenRenderer == null)
            {
                Transform scr = vr.Find("Terminal_LiveScreen");
                if (scr != null) screenRenderer = scr.GetComponent<Renderer>();
            }
        }

        public void SetGridState(bool powered, bool tripped)
        {
            bool changed = (_isGridPowered != powered) || (_isGridTripped != tripped);
            _isGridPowered = powered;
            _isGridTripped = tripped;
            if (changed)
            {
                _screenDirty = true;
            }
        }

        private void Update()
        {
            if (!_isPlaced)
            {
                return;
            }

            float dt = Time.deltaTime;
            if (dt <= 0f)
            {
                return;
            }

            // 1. 电容充能
            if (_switchOn && _isGridPowered && !_isLaunching && _chargeFraction < 1f)
            {
                float prevPct = Mathf.Floor(_chargeFraction * 100f);
                _chargeFraction = Mathf.Clamp01(_chargeFraction + dt / Mathf.Max(0.25f, _chargeDurationSec));
                if (Mathf.Floor(_chargeFraction * 100f) != prevPct)
                {
                    _screenDirty = true;
                }
            }

            // 2. 转向与俯仰伺服平滑跟随
            bool moved = false;
            float nextYaw = Mathf.MoveTowardsAngle(_currentYawDeg, _targetYawDeg, 95f * dt);
            if (Mathf.Abs(Mathf.DeltaAngle(nextYaw, _currentYawDeg)) > 0.001f)
            {
                _currentYawDeg = EjectionSeatLogic.NormalizeYaw(nextYaw);
                moved = true;
            }

            float nextPitch = Mathf.MoveTowards(_currentPitchDeg, _targetPitchDeg, 65f * dt);
            if (Mathf.Abs(nextPitch - _currentPitchDeg) > 0.001f)
            {
                _currentPitchDeg = nextPitch;
                moved = true;
            }

            // 3. 乘坐维护与倒计时/弹射状态机
            UpdateSeatedAndLaunchSequence(dt, ref moved);

            if (moved)
            {
                ApplyMechanicalTransforms();
            }

            // 4. 视觉灯效与 3D 终端屏幕刷新
            UpdateIndicatorVisuals();
            if (_screenDirty && Time.unscaledTime >= _nextScreenRefreshTime)
            {
                RedrawTerminalScreen();
                _screenDirty = false;
                _nextScreenRefreshTime = Time.unscaledTime + 0.08f;
            }
        }

        private void UpdateSeatedAndLaunchSequence(float dt, ref bool moved)
        {
            // 若玩家在坐着期间死亡或消失，立即清理
            if (_seatedPlayer != null)
            {
                if (_seatedPlayer.PlayerScript != null && _seatedPlayer.PlayerScript.IsDead)
                {
                    ForceDisembarkSeatedPlayer(false);
                }
            }

            if (_sitLeaveLockTimer > 0f)
            {
                _sitLeaveLockTimer = Mathf.Max(0f, _sitLeaveLockTimer - dt);
            }

            // 持续锁定已坐玩家的座舱位置（发射前）
            if (_seatedPlayer != null && !_isLaunching)
            {
                SyncSeatedPlayerTransform();

                // 允许本地玩家在倒计时期间按 C / Esc / 蹲下 / 跳跃 紧急取消并下座
                if (_seatedPlayer.IsLocalPlayer && _sitLeaveLockTimer <= 0f)
                {
                    bool cancelPressed = Input.GetKeyDown(KeyCode.C)
                        || Input.GetKeyDown(KeyCode.Escape)
                        || RaftGameFacade.IsButtonDown("Crouch")
                        || RaftGameFacade.IsButtonDown("Jump");
                    if (cancelPressed)
                    {
                        ForceDisembarkSeatedPlayer(true);
                        return;
                    }
                }

                // 若开机且电容满能且滑车已归位，自动开始倒计时！
                if (!_isArmedCountdown && !_isResettingCarriage && _switchOn && _isGridPowered && _chargeFraction >= 0.999f)
                {
                    _isArmedCountdown = true;
                    _countdownRemaining = _countdownSec > 0 ? (float)_countdownSec : 0.25f;
                    _lastBeepSecond = Mathf.CeilToInt(_countdownRemaining) + 1;
                    _screenDirty = true;
                }

                // 若倒计时中途断电或关机，自动解除武装
                if (_isArmedCountdown && (!_switchOn || !_isGridPowered))
                {
                    _isArmedCountdown = false;
                    _screenDirty = true;
                }

                if (_isArmedCountdown)
                {
                    _countdownRemaining -= dt;
                    int secCeil = Mathf.CeilToInt(Mathf.Max(0f, _countdownRemaining));
                    if (secCeil < _lastBeepSecond && secCeil > 0)
                    {
                        _lastBeepSecond = secCeil;
                        PlayOneShotClip(secCeil <= 1 ? _highBeepClip : _beepClip, 0.72f);
                    }
                    _screenDirty = true;

                    if (_countdownRemaining <= 0f)
                    {
                        BeginLaunchBurst();
                    }
                }
            }

            // 弹射滑车沿轨道暴冲阶段
            if (_isLaunching)
            {
                _launchAnimTime += dt;
                float u = Mathf.Clamp01(_launchAnimTime / CarriageLaunchDurationSec);
                // 匀加速曲线 u^2
                _carriageSlideOffset = u * u * CarriageLaunchTravelMeters;
                moved = true;

                if (_seatedPlayer != null && !_playerReleasedThisLaunch)
                {
                    SyncSeatedPlayerTransform();
                }

                if (u >= 1f)
                {
                    if (_seatedPlayer != null && !_playerReleasedThisLaunch)
                    {
                        ReleaseAndLaunchSeatedPlayer();
                    }
                    _isLaunching = false;
                    _isResettingCarriage = true;
                    _screenDirty = true;
                }
            }
            else if (_isResettingCarriage)
            {
                _carriageSlideOffset = Mathf.MoveTowards(_carriageSlideOffset, 0f, CarriageRetractSpeedMps * dt);
                moved = true;
                if (_carriageSlideOffset <= 0.001f)
                {
                    _carriageSlideOffset = 0f;
                    _isResettingCarriage = false;
                }
            }
        }

        private void BeginLaunchBurst()
        {
            _isArmedCountdown = false;
            _isLaunching = true;
            _launchAnimTime = 0f;
            _playerReleasedThisLaunch = false;
            _chargeFraction = 0f;
            PlayOneShotClip(_launchBoomClip, 1.0f);
            _screenDirty = true;
        }

        private void ReleaseAndLaunchSeatedPlayer()
        {
            Network_Player player = _seatedPlayer;
            _playerReleasedThisLaunch = true;
            _seatedPlayer = null;
            if (player == null)
            {
                return;
            }

            // 计算世界发射方向：以当前 PitchPivot 的本地 +Z（轨道前向）为准
            Vector3 launchDir = pitchPivot != null ? pitchPivot.forward.normalized : transform.forward.normalized;
            Vector3 muzzleWorldPos = seatAnchor != null
                ? seatAnchor.position + launchDir * 0.45f + Vector3.up * 0.25f
                : transform.position + Vector3.up * 2.0f + launchDir * 1.2f;

            // 解除座舱动画与父物体绑定（恢复直立姿态，避免带 45° 仰角倾斜飞行）
            if (player.Animator != null)
            {
                player.Animator.SetAnimation(PlayerFullBodyAnimation.None_0);
            }
            float launchYaw = pitchPivot != null ? pitchPivot.eulerAngles.y : transform.eulerAngles.y;
            player.transform.SetParent(null);
            player.transform.position = muzzleWorldPos;
            player.transform.rotation = Quaternion.Euler(0f, launchYaw, 0f);
            if (player.playerPivot != null)
            {
                player.playerPivot.localEulerAngles = Vector3.zero;
            }

            if (player.IsLocalPlayer)
            {
                if (player.PlayerNetworkManager != null)
                {
                    player.PlayerNetworkManager.IsAttached = false;
                }
                PlayerItemManager.IsBusy = PlayerItemManager.ShouldItBeBusy();
                if (player.PlayerScript != null)
                {
                    if (player.PlayerScript.mouseLookXScript != null)
                    {
                        player.PlayerScript.mouseLookXScript.isChild = false;
                        player.PlayerScript.mouseLookXScript.SetTargetRotX(launchYaw);
                    }
                    player.PlayerScript.SetMouseLookScripts(true);
                }

                // 挂载不受速度钳制的弹道飞行控制器
                EjectionFlightController oldCtrl = player.GetComponent<EjectionFlightController>();
                if (oldCtrl != null)
                {
                    Destroy(oldCtrl);
                }
                EjectionFlightController flight = player.gameObject.AddComponent<EjectionFlightController>();
                flight.Launch(player, launchDir * _targetSpeedMps);
            }
            else if (player.PersonController != null)
            {
                player.PersonController.IsMovementFree = true;
                player.PersonController.enabled = true;
                if (player.PersonController.controller != null)
                {
                    player.PersonController.controller.enabled = true;
                }
            }
        }

        public bool TryLocalPlayerSit(Network_Player player)
        {
            if (player == null || !_isPlaced || _seatedPlayer != null || _isLaunching)
            {
                return false;
            }
            if (player.PlayerScript != null && player.PlayerScript.IsDead)
            {
                return false;
            }

            _seatedPlayer = player;
            _isArmedCountdown = false;
            _sitLeaveLockTimer = 0.28f;

            if (player.PersonController != null)
            {
                player.PersonController.SwitchControllerType(ControllerType.Ground);
                player.PersonController.ResetExternalVelocity();
                player.PersonController.ResetPlayerPivotToOriginal();
                player.PersonController.enabled = false;
                player.PersonController.IsMovementFree = false;
                if (player.PersonController.waterFloat != null)
                {
                    player.PersonController.waterFloat.setToSurface = false;
                }
                if (player.PersonController.controller != null)
                {
                    player.PersonController.controller.enabled = false;
                }
            }

            if (player.IsLocalPlayer)
            {
                if (player.PlayerNetworkManager != null)
                {
                    player.PlayerNetworkManager.IsAttached = true;
                }
                if (player.PlayerItemManager != null)
                {
                    player.PlayerItemManager.SelectUsable(null);
                }
                if (player.cameraBobAnimator != null)
                {
                    player.cameraBobAnimator.SetBool("InWater", false);
                    player.cameraBobAnimator.SetFloat("Speed", 0f);
                }
                if (player.PlayerScript != null && player.PlayerScript.mouseLookXScript != null)
                {
                    player.PlayerScript.mouseLookXScript.isChild = true;
                    player.PlayerScript.mouseLookXScript.SetTargetRotX(0f);
                }
                PlayerItemManager.IsBusy = true;
            }

            if (player.Animator != null)
            {
                player.Animator.SetAnimation(PlayerFullBodyAnimation.SittingSofa_12);
            }

            SyncSeatedPlayerTransform();
            PlayOneShotClip(_clickClip, 0.55f);
            _screenDirty = true;
            return true;
        }

        private void ForceDisembarkSeatedPlayer(bool placeAtDisembarkPoint)
        {
            Network_Player player = _seatedPlayer;
            _seatedPlayer = null;
            _isArmedCountdown = false;
            _screenDirty = true;

            if (player == null)
            {
                return;
            }

            if (player.Animator != null)
            {
                player.Animator.SetAnimation(PlayerFullBodyAnimation.None_0);
            }

            float exitYaw = transform.eulerAngles.y;
            player.transform.SetParent(null);
            player.transform.rotation = Quaternion.Euler(0f, exitYaw, 0f);
            if (player.playerPivot != null)
            {
                player.playerPivot.localEulerAngles = Vector3.zero;
            }
            if (placeAtDisembarkPoint)
            {
                Vector3 exitPos = disembarkPoint != null
                    ? disembarkPoint.position
                    : transform.TransformPoint(new Vector3(1.15f, 0.25f, 1.55f));
                player.transform.position = exitPos;
            }

            if (player.PersonController != null)
            {
                player.PersonController.SetNetworkPosition(player.transform.position);
                player.PersonController.IsMovementFree = true;
                player.PersonController.enabled = true;
                if (player.PersonController.controller != null)
                {
                    player.PersonController.controller.enabled = true;
                }
            }

            if (player.IsLocalPlayer)
            {
                if (player.PlayerNetworkManager != null)
                {
                    player.PlayerNetworkManager.IsAttached = false;
                }
                PlayerItemManager.IsBusy = PlayerItemManager.ShouldItBeBusy();
                if (player.PlayerScript != null)
                {
                    if (player.PlayerScript.mouseLookXScript != null)
                    {
                        player.PlayerScript.mouseLookXScript.isChild = false;
                        player.PlayerScript.mouseLookXScript.SetTargetRotX(exitYaw);
                    }
                    player.PlayerScript.SetMouseLookScripts(true);
                }
            }
        }

        private void SyncSeatedPlayerTransform()
        {
            if (_seatedPlayer == null || seatAnchor == null)
            {
                return;
            }
            if (_seatedPlayer.transform.parent != seatAnchor)
            {
                _seatedPlayer.transform.SetParent(seatAnchor, false);
            }
            _seatedPlayer.transform.localPosition = Vector3.zero;
            _seatedPlayer.transform.localEulerAngles = Vector3.zero;
            if (_seatedPlayer.playerPivot != null)
            {
                _seatedPlayer.playerPivot.localEulerAngles = Vector3.zero;
            }
        }

        private void ApplyMechanicalTransformsImmediate()
        {
            _currentYawDeg = _targetYawDeg;
            _currentPitchDeg = _targetPitchDeg;
            ApplyMechanicalTransforms();
        }

        private void ApplyMechanicalTransforms()
        {
            if (yawPivot != null)
            {
                yawPivot.localRotation = Quaternion.Euler(0f, _currentYawDeg, 0f);
            }
            if (pitchPivot != null)
            {
                // 绕本地 +X 负向旋转将 +Z 前向导轨向上抬起至 _currentPitchDeg
                pitchPivot.localRotation = Quaternion.Euler(-_currentPitchDeg, 0f, 0f);
            }
            if (carriagePivot != null)
            {
                Vector3 shake = Vector3.zero;
                if (_isArmedCountdown && _countdownRemaining < 1.2f)
                {
                    float amp = Mathf.Lerp(0.004f, 0.014f, 1f - (_countdownRemaining / 1.2f));
                    shake = new Vector3(
                        Mathf.Sin(Time.time * 75f) * amp,
                        Mathf.Cos(Time.time * 63f) * amp * 0.5f,
                        0f);
                }
                carriagePivot.localPosition = _carriageRestLocalPos + new Vector3(0f, 0f, _carriageSlideOffset) + shake;
            }
        }

        private void UpdateIndicatorVisuals()
        {
            bool powered = _switchOn && _isGridPowered && !_isGridTripped;

            // 状态指示灯（无供电/跳闸/关机时彻底熄灭）
            if (statusLedRenderer != null && statusLedRenderer.material != null)
            {
                Color c;
                if (!powered) c = new Color(0.14f, 0.16f, 0.18f, 1f);
                else if (_isLaunching || _isArmedCountdown)
                {
                    float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * 18f);
                    c = Color.Lerp(new Color(0.95f, 0.35f, 0.08f, 1f), new Color(1.0f, 0.92f, 0.35f, 1f), pulse);
                }
                else if (_chargeFraction >= 0.999f) c = new Color(0.20f, 0.92f, 0.45f, 1f);
                else c = new Color(0.92f, 0.65f, 0.12f, 1f);

                statusLedRenderer.material.color = c;
                if (statusLedRenderer.material.HasProperty("_EmissionColor"))
                {
                    statusLedRenderer.material.SetColor("_EmissionColor", powered ? c * 1.4f : Color.black);
                }
            }

            // 4 格脉冲电容充能条
            if (chargeBarRenderers != null)
            {
                for (int i = 0; i < chargeBarRenderers.Length; i++)
                {
                    Renderer r = chargeBarRenderers[i];
                    if (r == null || r.material == null) continue;
                    float thresh = (i + 0.5f) / (float)chargeBarRenderers.Length;
                    bool lit = powered && _chargeFraction >= thresh;
                    Color baseCol = lit ? new Color(0.24f, 0.88f, 1.0f, 1f) : new Color(0.08f, 0.12f, 0.15f, 1f);
                    r.material.color = baseCol;
                    if (r.material.HasProperty("_EmissionColor"))
                    {
                        r.material.SetColor("_EmissionColor", lit ? baseCol * 1.3f : Color.black);
                    }
                }
            }

            // 5 段电磁加速导轨灯条
            if (railGlowRenderers != null)
            {
                for (int i = 0; i < railGlowRenderers.Length; i++)
                {
                    Renderer r = railGlowRenderers[i];
                    if (r == null || r.material == null) continue;

                    Color emit = Color.black;
                    Color baseCol = new Color(0.07f, 0.11f, 0.14f, 1f);
                    if (_isLaunching)
                    {
                        baseCol = new Color(0.75f, 0.96f, 1.0f, 1f);
                        emit = new Color(0.80f, 0.98f, 1.0f, 1f) * 3.0f;
                    }
                    else if (_isArmedCountdown)
                    {
                        float wave = Mathf.Repeat(Time.time * 4.5f - i * 0.22f, 1f);
                        float glow = Mathf.Clamp01(1f - wave * 1.6f);
                        baseCol = Color.Lerp(new Color(0.14f, 0.42f, 0.55f, 1f), new Color(0.45f, 0.95f, 1.0f, 1f), glow);
                        emit = baseCol * (0.8f + glow * 1.6f);
                    }
                    else if (powered && _chargeFraction >= 0.999f)
                    {
                        baseCol = new Color(0.14f, 0.56f, 0.72f, 1f);
                        emit = new Color(0.10f, 0.44f, 0.62f, 1f);
                    }

                    r.material.color = baseCol;
                    if (r.material.HasProperty("_EmissionColor"))
                    {
                        r.material.SetColor("_EmissionColor", emit);
                    }
                }
            }
        }

        public string GetButtonPromptText(string controlId)
        {
            if (controlId == "Power")
            {
                return LocalizationStore.T(_switchOn ? "hud.ejection_seat.power_off" : "hud.ejection_seat.power_on");
            }
            if (controlId == "PitchUp") return LocalizationStore.T("hud.ejection_seat.pitch_up");
            if (controlId == "PitchDown") return LocalizationStore.T("hud.ejection_seat.pitch_down");
            if (controlId == "YawRight") return LocalizationStore.T("hud.ejection_seat.yaw_right");
            if (controlId == "YawLeft") return LocalizationStore.T("hud.ejection_seat.yaw_left");
            if (controlId == "SpeedUp") return LocalizationStore.T("hud.ejection_seat.speed_up");
            if (controlId == "SpeedDown") return LocalizationStore.T("hud.ejection_seat.speed_down");
            if (controlId == "TimerUp") return LocalizationStore.T("hud.ejection_seat.timer_up");
            if (controlId == "TimerDown") return LocalizationStore.T("hud.ejection_seat.timer_down");
            return string.Empty;
        }

        public void HandleTerminalButtonPress(string controlId, bool shiftHeld)
        {
            PlayOneShotClip(_clickClip, 0.6f);
            Dictionary<string, string> args = new Dictionary<string, string>(StringComparer.Ordinal);
            args["ctrl"] = controlId;
            args["fast"] = shiftHeld ? "1" : "0";
            string fb;
            IndustrialNetworkSync.RequestMachineCommand(this, "terminal_btn", args, out fb);
        }

        public bool HandleWrenchLeftClick(out string toastMessage)
        {
            return IndustrialNetworkSync.RequestMachineCommand(this, "toggle", null, out toastMessage);
        }

        public void WriteState(Dictionary<string, string> data)
        {
            data["on"] = _switchOn ? "1" : "0";
            data["pitch"] = _targetPitchDeg.ToString("F1", CultureInfo.InvariantCulture);
            data["yaw"] = _targetYawDeg.ToString("F1", CultureInfo.InvariantCulture);
            data["spd"] = _targetSpeedMps.ToString("F1", CultureInfo.InvariantCulture);
            data["t"] = _countdownSec.ToString(CultureInfo.InvariantCulture);
            data["chg"] = _chargeFraction.ToString("F3", CultureInfo.InvariantCulture);
        }

        public void ApplyState(Dictionary<string, string> data)
        {
            string raw;
            if (data.TryGetValue("on", out raw)) _switchOn = raw == "1";
            float fVal;
            if (data.TryGetValue("pitch", out raw) && float.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out fVal))
            {
                _targetPitchDeg = EjectionSeatLogic.ClampPitch(fVal, _minPitchDeg, _maxPitchDeg);
            }
            if (data.TryGetValue("yaw", out raw) && float.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out fVal))
            {
                _targetYawDeg = EjectionSeatLogic.NormalizeYaw(fVal);
            }
            if (data.TryGetValue("spd", out raw) && float.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out fVal))
            {
                _targetSpeedMps = EjectionSeatLogic.ClampSpeed(fVal, _minSpeedMps, _maxSpeedMps);
            }
            int iVal;
            if (data.TryGetValue("t", out raw) && int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out iVal))
            {
                _countdownSec = EjectionSeatLogic.ClampCountdown(iVal, _minCountdownSec, _maxCountdownSec);
            }
            if (data.TryGetValue("chg", out raw) && float.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out fVal))
            {
                _chargeFraction = Mathf.Clamp01(fVal);
            }
            _screenDirty = true;
        }

        public bool ExecuteHostCommand(string command, Dictionary<string, string> args, out string feedback)
        {
            feedback = string.Empty;
            if (command == "toggle")
            {
                _switchOn = !_switchOn;
                _screenDirty = true;
                return true;
            }
            if (command == "terminal_btn" && args != null)
            {
                string ctrl;
                if (!args.TryGetValue("ctrl", out ctrl) || string.IsNullOrEmpty(ctrl))
                {
                    return false;
                }
                string fastRaw;
                bool fast = args.TryGetValue("fast", out fastRaw) && fastRaw == "1";

                if (ctrl == "Power")
                {
                    _switchOn = !_switchOn;
                }
                else if (ctrl == "PitchUp")
                {
                    _targetPitchDeg = EjectionSeatLogic.StepPitch(_targetPitchDeg, 1, fast, _minPitchDeg, _maxPitchDeg);
                }
                else if (ctrl == "PitchDown")
                {
                    _targetPitchDeg = EjectionSeatLogic.StepPitch(_targetPitchDeg, -1, fast, _minPitchDeg, _maxPitchDeg);
                }
                else if (ctrl == "YawRight")
                {
                    _targetYawDeg = EjectionSeatLogic.StepYaw(_targetYawDeg, 1, fast);
                }
                else if (ctrl == "YawLeft")
                {
                    _targetYawDeg = EjectionSeatLogic.StepYaw(_targetYawDeg, -1, fast);
                }
                else if (ctrl == "SpeedUp")
                {
                    _targetSpeedMps = EjectionSeatLogic.StepSpeed(_targetSpeedMps, 1, fast, _minSpeedMps, _maxSpeedMps);
                }
                else if (ctrl == "SpeedDown")
                {
                    _targetSpeedMps = EjectionSeatLogic.StepSpeed(_targetSpeedMps, -1, fast, _minSpeedMps, _maxSpeedMps);
                }
                else if (ctrl == "TimerUp")
                {
                    _countdownSec = EjectionSeatLogic.StepCountdown(_countdownSec, 1, fast, _minCountdownSec, _maxCountdownSec);
                }
                else if (ctrl == "TimerDown")
                {
                    _countdownSec = EjectionSeatLogic.StepCountdown(_countdownSec, -1, fast, _minCountdownSec, _maxCountdownSec);
                }
                else
                {
                    return false;
                }

                _screenDirty = true;
                return true;
            }
            return false;
        }

        // =====================================================================
        // 3D 终端实时 CJK MFD 屏幕绘制
        // =====================================================================
        private void InitScreenTexture()
        {
            if (screenRenderer == null || _screenTex != null)
            {
                return;
            }
            _screenTex = new Texture2D(ScreenW, ScreenH, TextureFormat.RGBA32, false);
            _screenTex.filterMode = FilterMode.Point;
            _screenTex.wrapMode = TextureWrapMode.Clamp;
            _screenPx = new Color32[ScreenW * ScreenH];

            Material mat = screenRenderer.material;
            if (mat != null)
            {
                mat.mainTexture = _screenTex;
                if (mat.HasProperty("_EmissionMap"))
                {
                    mat.SetTexture("_EmissionMap", _screenTex);
                    mat.SetColor("_EmissionColor", new Color(0.85f, 1.0f, 0.90f, 1f));
                    mat.EnableKeyword("_EMISSION");
                }
            }
            RedrawTerminalScreen();
            _screenDirty = false;
        }

        private void RedrawTerminalScreen()
        {
            if (_screenTex == null || _screenPx == null)
            {
                return;
            }

            bool powered = _switchOn && _isGridPowered && !_isGridTripped;
            Material scrMat = screenRenderer != null ? screenRenderer.material : null;
            if (!powered)
            {
                Color32 offPx = new Color32(6, 9, 10, 255);
                for (int i = 0; i < _screenPx.Length; i++)
                {
                    _screenPx[i] = offPx;
                }
                if (scrMat != null)
                {
                    scrMat.color = new Color(0.10f, 0.12f, 0.14f, 1f);
                    if (scrMat.HasProperty("_EmissionColor"))
                    {
                        scrMat.SetColor("_EmissionColor", Color.black);
                    }
                }
                _screenTex.SetPixels32(_screenPx);
                _screenTex.Apply(false, false);
                return;
            }

            if (scrMat != null)
            {
                scrMat.color = Color.white;
                if (scrMat.HasProperty("_EmissionColor"))
                {
                    scrMat.EnableKeyword("_EMISSION");
                    scrMat.SetColor("_EmissionColor", new Color(0.85f, 1.0f, 0.90f, 1f));
                }
            }

            // 复古工业 CRT 荧光绿/琥珀配色
            Color32 bg = new Color32(10, 22, 14, 255);
            Color32 barBg = new Color32(18, 42, 26, 255);
            Color32 border = new Color32(52, 145, 84, 255);
            Color32 cyan = new Color32(130, 245, 170, 255);
            Color32 amber = new Color32(255, 202, 76, 255);
            Color32 green = new Color32(95, 255, 140, 255);
            Color32 red = new Color32(255, 96, 80, 255);
            Color32 dim = new Color32(150, 205, 165, 255);

            for (int i = 0; i < _screenPx.Length; i++)
            {
                _screenPx[i] = bg;
            }

            // 顶栏背景与边框
            FillRect(0, ScreenH - 26, ScreenW, 26, barBg);
            FillRect(0, ScreenH - 27, ScreenW, 1, border);
            FillRect(0, 34, ScreenW, 1, border);

            string title = LocalizationStore.T("mfd.ejection.title");
            PixelCanvasRenderer.DrawText(_screenPx, ScreenW, ScreenH, 8, ScreenH - 19, title, cyan, 1);

            string stateText;
            Color32 stateCol;
            if (!_switchOn)
            {
                stateText = LocalizationStore.T("mfd.ejection.state.off");
                stateCol = dim;
            }
            else if (!_isGridPowered)
            {
                stateText = LocalizationStore.T("mfd.ejection.state.nopower");
                stateCol = red;
            }
            else if (_isLaunching)
            {
                stateText = LocalizationStore.T("mfd.ejection.state.firing");
                stateCol = red;
            }
            else if (_isArmedCountdown)
            {
                stateText = LocalizationStore.T("mfd.ejection.state.countdown", Mathf.Max(0f, _countdownRemaining));
                stateCol = amber;
            }
            else if (_chargeFraction < 0.999f)
            {
                stateText = LocalizationStore.T("mfd.ejection.state.charging");
                stateCol = amber;
            }
            else
            {
                stateText = LocalizationStore.T("mfd.ejection.state.ready");
                stateCol = green;
            }
            PixelCanvasRenderer.DrawTextRight(_screenPx, ScreenW, ScreenH, ScreenW - 8, ScreenH - 19, stateText, stateCol, 1);

            // 中部四项弹道参数 + 估算高度/射程
            float apexH = EjectionSeatLogic.ComputeApexHeightMeters(_targetSpeedMps, _targetPitchDeg);
            float rangeM = EjectionSeatLogic.ComputeHorizontalRangeMeters(_targetSpeedMps, _targetPitchDeg);

            PixelCanvasRenderer.DrawText(_screenPx, ScreenW, ScreenH, 10, 128,
                LocalizationStore.T("mfd.ejection.pitch", _targetPitchDeg), amber, 1);
            PixelCanvasRenderer.DrawTextRight(_screenPx, ScreenW, ScreenH, ScreenW - 10, 128,
                LocalizationStore.T("mfd.ejection.apex", apexH), dim, 1);

            PixelCanvasRenderer.DrawText(_screenPx, ScreenW, ScreenH, 10, 102,
                LocalizationStore.T("mfd.ejection.yaw", _targetYawDeg), cyan, 1);
            PixelCanvasRenderer.DrawTextRight(_screenPx, ScreenW, ScreenH, ScreenW - 10, 102,
                LocalizationStore.T("mfd.ejection.range", rangeM), dim, 1);

            PixelCanvasRenderer.DrawText(_screenPx, ScreenW, ScreenH, 10, 76,
                LocalizationStore.T("mfd.ejection.speed", _targetSpeedMps), amber, 1);
            PixelCanvasRenderer.DrawTextRight(_screenPx, ScreenW, ScreenH, ScreenW - 10, 76,
                LocalizationStore.T("mfd.ejection.timer", _countdownSec), cyan, 1);

            // 底部电容进度条与提示
            int barX = 10;
            int barY = 44;
            int barW = ScreenW - 20;
            int barH = 14;
            FillRect(barX, barY, barW, barH, new Color32(18, 28, 36, 255));
            int fillW = Mathf.RoundToInt((barW - 2) * Mathf.Clamp01(_chargeFraction));
            if (fillW > 0)
            {
                Color32 fillCol = _chargeFraction >= 0.999f ? green : cyan;
                FillRect(barX + 1, barY + 1, fillW, barH - 2, fillCol);
            }

            string chgText = LocalizationStore.T("mfd.ejection.charge", _chargeFraction * 100f);
            PixelCanvasRenderer.DrawText(_screenPx, ScreenW, ScreenH, 10, 12, chgText, dim, 1);

            string hint = _isArmedCountdown
                ? LocalizationStore.T("mfd.ejection.hint.armed")
                : LocalizationStore.T("mfd.ejection.hint.ready");
            PixelCanvasRenderer.DrawTextRight(_screenPx, ScreenW, ScreenH, ScreenW - 10, 12, hint, _isArmedCountdown ? amber : green, 1);

            _screenTex.SetPixels32(_screenPx);
            _screenTex.Apply(false, false);
        }

        private void FillRect(int x, int y, int w, int h, Color32 col)
        {
            int x0 = Mathf.Max(0, x);
            int y0 = Mathf.Max(0, y);
            int x1 = Mathf.Min(ScreenW, x + w);
            int y1 = Mathf.Min(ScreenH, y + h);
            for (int py = y0; py < y1; py++)
            {
                int row = py * ScreenW;
                for (int px = x0; px < x1; px++)
                {
                    _screenPx[row + px] = col;
                }
            }
        }

        // =====================================================================
        // 程序化 3D 音效（按键滴答、倒计时警报、电磁弹射爆鸣）
        // =====================================================================
        private void EnsureAudioSource()
        {
            if (!RuntimeServices.HasClient) return;
            if (_audioSource != null) return;
            _audioSource = gameObject.GetComponent<AudioSource>();
            if (_audioSource == null)
            {
                _audioSource = gameObject.AddComponent<AudioSource>();
            }
            _audioSource.spatialBlend = 1.0f;
            _audioSource.minDistance = 4.0f;
            _audioSource.maxDistance = 42.0f;
            _audioSource.rolloffMode = AudioRolloffMode.Linear;
            _audioSource.playOnAwake = false;
        }

        private void PlayOneShotClip(AudioClip clip, float volume)
        {
            if (!RuntimeServices.HasClient || clip == null) return;
            EnsureAudioSource();
            if (_audioSource != null)
            {
                _audioSource.PlayOneShot(clip, volume);
            }
        }

        private static void EnsureAudioClips()
        {
            if (!RuntimeServices.HasClient) return;
            if (_clickClip == null)
            {
                _clickClip = CreateToneClip("IR_Eject_Click", 0.045f, 1100f, 680f, 0.35f, false);
            }
            if (_beepClip == null)
            {
                _beepClip = CreateToneClip("IR_Eject_Beep", 0.11f, 920f, 920f, 0.45f, false);
            }
            if (_highBeepClip == null)
            {
                _highBeepClip = CreateToneClip("IR_Eject_HighBeep", 0.15f, 1480f, 1480f, 0.55f, false);
            }
            if (_launchBoomClip == null)
            {
                _launchBoomClip = CreateLaunchBoomClip();
            }
        }

        private static AudioClip CreateToneClip(string name, float duration, float fStart, float fEnd, float gain, bool addNoise)
        {
            int sr = 22050;
            int count = Mathf.Max(64, Mathf.RoundToInt(sr * duration));
            float[] samples = new float[count];
            float phase = 0f;
            for (int i = 0; i < count; i++)
            {
                float t = (float)i / (float)count;
                float freq = Mathf.Lerp(fStart, fEnd, t);
                phase += (2f * Mathf.PI * freq) / sr;
                float env = Mathf.Sin(Mathf.Min(1f, t * 14f) * Mathf.PI * 0.5f) * Mathf.Pow(1f - t, 1.4f);
                samples[i] = Mathf.Sin(phase) * env * gain;
            }
            AudioClip clip = AudioClip.Create(name, count, 1, sr, false);
            clip.SetData(samples, 0);
            return clip;
        }

        private static AudioClip CreateLaunchBoomClip()
        {
            int sr = 22050;
            float duration = 0.65f;
            int count = Mathf.RoundToInt(sr * duration);
            float[] samples = new float[count];
            System.Random rng = new System.Random(29036);
            float phaseLow = 0f;
            float phaseCoil = 0f;

            for (int i = 0; i < count; i++)
            {
                float t = (float)i / (float)count;
                // 低频电磁冲击波 (160Hz -> 38Hz)
                float fLow = Mathf.Lerp(160f, 38f, Mathf.Pow(t, 0.45f));
                phaseLow += (2f * Mathf.PI * fLow) / sr;
                float lowEnv = Mathf.Exp(-t * 5.2f);
                float sub = Mathf.Sin(phaseLow) * lowEnv * 0.72f;

                // 高频线圈脉冲尖啸 (320Hz -> 1650Hz 快速扫频后衰减)
                float fCoil = Mathf.Lerp(320f, 1650f, Mathf.Min(1f, t * 3.8f));
                phaseCoil += (2f * Mathf.PI * fCoil) / sr;
                float coilEnv = Mathf.Exp(-t * 7.5f);
                float coil = Mathf.Sin(phaseCoil) * coilEnv * 0.36f;

                // 瞬态电弧爆裂噪声
                float noise = ((float)rng.NextDouble() * 2f - 1f) * Mathf.Exp(-t * 11.0f) * 0.42f;

                samples[i] = Mathf.Clamp(sub + coil + noise, -0.98f, 0.98f);
            }

            AudioClip clip = AudioClip.Create("IR_Eject_LaunchBoom", count, 1, sr, false);
            clip.SetData(samples, 0);
            return clip;
        }
    }
}
