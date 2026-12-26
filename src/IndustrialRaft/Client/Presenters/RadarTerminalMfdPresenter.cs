using System;
using System.Collections.Generic;
using IndustrialRaft.Machines;
using UnityEngine;

namespace IndustrialRaft.Client.Presenters
{
    /// <summary>
    /// 军用相控阵雷达终端的客户端表现组件：
    /// 1. 负责三联 MFD 屏幕（384x384 主 PPI + 288x336 左导航 + 288x336 右火控）离屏纹理分配、CPU 光栅渲染与 Texture2D.Apply；
    /// 2. 负责 cjk_font_12px.bin 点阵字库加载与 22 组物理键帽图例纹理缓存；
    /// 3. 负责顶灯/机柜灯/背光与实体按钮/旋钮/保险护罩/轨迹球动画驱动。
    /// 仅在客户端（ListenHost / ClientOnly）挂载，ServerOnly 下零初始化、零纹理、零字库、零 Update。
    /// </summary>
    public sealed partial class RadarTerminalMfdPresenter : MonoBehaviour, IClientPresenter
    {
        private const int ScopeSize = 384;
        private const int AuxW = 288;
        private const int AuxH = 336;

        private static readonly Dictionary<string, Texture2D> KeycapLegendCache =
            new Dictionary<string, Texture2D>(StringComparer.OrdinalIgnoreCase);

        private class ControlRigRuntime
        {
            public string ControlId;
            public Transform Pivot;
            public Vector3 BaseLocalPos;
            public Quaternion BaseLocalRot;
            public Vector3 LocalAxis;
            public Renderer Rend;
            public Material Mat;
            public float PressAnim;
            public Color LastBaseCol;
            public Color LastEmisCol;
            public bool HasGlowCache;
        }

        private RadarTerminalNode _terminal;
        private bool _initialized;

        // 物理控件动画状态
        private float _armGuardAngleDeg;
        private float _armToggleAngleDeg = -32f;
        private readonly float[] _dialAngleDeg = new float[4];
        private Vector3 _trackballEuler;
        private Vector3 _trackballTargetEuler;

        // 三联屏离屏纹理与像素缓冲
        private Texture2D _mainTex;
        private Color32[] _mainPx;
        private Texture2D _leftTex;
        private Color32[] _leftPx;
        private Texture2D _rightTex;
        private Color32[] _rightPx;

        private Material _mainScreenMat;
        private Material _leftScreenMat;
        private Material _rightScreenMat;
        private Material _statusLedMat;
        private Material _rackLedsMat;

        private bool _mainMatGlowCached, _leftMatGlowCached, _rightMatGlowCached, _statusMatGlowCached, _rackMatGlowCached;
        private Color _mainMatBase, _mainMatEmis;
        private Color _leftMatBase, _leftMatEmis;
        private Color _rightMatBase, _rightMatEmis;
        private Color _statusMatBase, _statusMatEmis;
        private Color _rackMatBase, _rackMatEmis;

        private float _screenRedrawTimer;
        private float _auxRedrawTimer;
        private bool _mainDirty = true;
        private bool _leftDirty = true;
        private bool _rightDirty = true;
        private bool _lastDrawnRunning;
        private bool _lastDrawnDataLink;
        private bool _lastVisualRunning;
        private bool _lastVisualTripped;
        private bool _lastVisualArmed;
        private bool _lastVisualDataLink;
        private bool _hasVisualState;

        [NonSerialized]
        private Dictionary<string, ControlRigRuntime> _controlRigs;

        // 转发只读属性供 MfdScreens partial 读取逻辑节点权威状态
        private bool IsRunning { get { return _terminal != null && _terminal.IsRunning; } }
        private bool IsDataLinkActive { get { return _terminal != null && _terminal.IsDataLinkActive; } }
        private bool _isGridTripped { get { return _terminal != null && _terminal.IsGridTripped; } }
        private PhasedArrayRadarNode _linkedRadar { get { return _terminal != null ? _terminal.LinkedRadar : null; } }
        private bool _weaponsArmed { get { return _terminal != null && _terminal.IsWeaponsArmed; } }
        private bool _hasSelectedEntity { get { return _terminal != null && _terminal.HasSelectedEntity; } }
        private uint _selectedEntityIndex { get { return _terminal != null ? _terminal.SelectedEntityIndex : 0u; } }
        private bool _hasSelectedShip { get { return _terminal != null && _terminal.HasSelectedShip; } }
        private ushort _selectedShipId { get { return _terminal != null ? _terminal.SelectedShipId : (ushort)0; } }
        private bool _hasMarkedWorldPos { get { return _terminal != null && _terminal.HasMarkedWorldPos; } }
        private Vector3 _markedWorldPos { get { return _terminal != null ? _terminal.MarkedWorldPos : Vector3.zero; } }
        private int _selectedCannonIndex { get { return _terminal != null ? _terminal.SelectedCannonIndex : -1; } }
        private RadarTerminalNode.LeftMfdPage _leftPage { get { return _terminal != null ? _terminal.CurrentLeftPage : RadarTerminalNode.LeftMfdPage.Nav; } }
        private RadarTerminalNode.RightMfdPage _rightPage { get { return _terminal != null ? _terminal.CurrentRightPage : RadarTerminalNode.RightMfdPage.Fire; } }
        private RadarTerminalNode.BioThreatFilter _bioFilter { get { return _terminal != null ? _terminal.CurrentBioFilter : RadarTerminalNode.BioThreatFilter.All; } }
        private string _fireShortStatus { get { return _terminal != null ? _terminal.FireShortStatus : "READY"; } }
        private string _leftShortStatus { get { return _terminal != null ? _terminal.LeftShortStatus : "OK"; } }

        private float GetEffectiveScopeRange()
        {
            return _terminal != null ? _terminal.GetEffectiveScopeRange() : 500f;
        }

        private List<RadarBioContact> GetFilteredBioContacts()
        {
            return _terminal != null ? _terminal.GetFilteredBioContacts() : new List<RadarBioContact>();
        }

        public void Bind(RadarTerminalNode terminal)
        {
            if (terminal == null)
            {
                return;
            }
            if (_initialized && _terminal == terminal)
            {
                RefreshImmediate();
                return;
            }

            _terminal = terminal;
            _initialized = true;

            ResolveRuntimeControlRigs();
            AllocateScreenTextures();

            if (_terminal.mainScreenRenderer != null)
            {
                _mainScreenMat = _terminal.mainScreenRenderer.material;
                BindScreenTexture(_mainScreenMat, _mainTex);
                EnableEmissionOnce(_mainScreenMat);
            }
            if (_terminal.leftScreenRenderer != null)
            {
                _leftScreenMat = _terminal.leftScreenRenderer.material;
                BindScreenTexture(_leftScreenMat, _leftTex);
                EnableEmissionOnce(_leftScreenMat);
            }
            if (_terminal.rightScreenRenderer != null)
            {
                _rightScreenMat = _terminal.rightScreenRenderer.material;
                BindScreenTexture(_rightScreenMat, _rightTex);
                EnableEmissionOnce(_rightScreenMat);
            }
            if (_terminal.statusLedRenderer != null)
            {
                _statusLedMat = _terminal.statusLedRenderer.material;
                EnableEmissionOnce(_statusLedMat);
            }
            if (_terminal.rackLedsRenderer != null)
            {
                _rackLedsMat = _terminal.rackLedsRenderer.material;
                EnableEmissionOnce(_rackLedsMat);
            }

            RefreshImmediate();
        }

        public void RefreshImmediate()
        {
            if (!_initialized || _terminal == null)
            {
                return;
            }
            RedrawAllScreensNow();
            UpdateVisuals(0f);
        }

        public void RedrawAllScreensNow()
        {
            if (!_initialized || _terminal == null)
            {
                return;
            }
            _mainDirty = false;
            _leftDirty = false;
            _rightDirty = false;
            _lastDrawnRunning = IsRunning;
            _lastDrawnDataLink = IsDataLinkActive;
            RedrawMainScopeTexture();
            RedrawLeftNavTexture();
            RedrawRightFireTexture();
        }

        public void MarkAllScreensDirty()
        {
            _mainDirty = true;
            _leftDirty = true;
            _rightDirty = true;
        }

        public void TriggerControlPressAnim(string ctrlId)
        {
            if (_controlRigs == null || string.IsNullOrEmpty(ctrlId))
            {
                return;
            }
            ControlRigRuntime rig;
            if (_controlRigs.TryGetValue(ctrlId, out rig))
            {
                rig.PressAnim = 1.0f;
            }
        }

        public void NudgeTrackball(Vector3 deltaEuler)
        {
            _trackballTargetEuler += deltaEuler;
        }

        private void Update()
        {
            if (!_initialized || _terminal == null || !_terminal.IsPlaced)
            {
                return;
            }

            float dt = Time.deltaTime;
            Camera cam = Helper.MainCamera;
            if (cam == null)
            {
                return;
            }

            float sqrDist = (cam.transform.position - transform.position).sqrMagnitude;
            bool running = IsRunning;
            bool dataLink = IsDataLinkActive;
            bool visualStateChanged = !_hasVisualState
                || running != _lastVisualRunning
                || _isGridTripped != _lastVisualTripped
                || _weaponsArmed != _lastVisualArmed
                || dataLink != _lastVisualDataLink;

            if (sqrDist <= 1024f || visualStateChanged)
            {
                UpdateVisuals(dt);
            }

            // 仅在玩家位于 22m 内时实时刷屏，兼顾沉浸感与帧率
            if (sqrDist > 484f)
            {
                return;
            }

            if (running != _lastDrawnRunning || dataLink != _lastDrawnDataLink)
            {
                _mainDirty = true;
                _leftDirty = true;
                _rightDirty = true;
                _lastDrawnRunning = running;
                _lastDrawnDataLink = dataLink;
            }

            if (running && dataLink)
            {
                _screenRedrawTimer += dt;
                if (_screenRedrawTimer >= 0.125f)
                {
                    _screenRedrawTimer = 0f;
                    _mainDirty = true;
                }

                _auxRedrawTimer += dt;
                if (_auxRedrawTimer >= 0.33f)
                {
                    _auxRedrawTimer = 0f;
                    _leftDirty = true;
                    _rightDirty = true;
                }
            }
            else if (running)
            {
                // 终端开机但雷达离线：主屏静止仅在 dirty 时重绘；副屏低频刷新电网/舰船/炮塔
                _screenRedrawTimer = 0f;
                _auxRedrawTimer += dt;
                if (_auxRedrawTimer >= 1.0f)
                {
                    _auxRedrawTimer = 0f;
                    _leftDirty = true;
                    _rightDirty = true;
                }
            }
            else
            {
                // 离线/关机：仅在首次或状态变化时画一次黑屏，之后零 CPU 开销
                _screenRedrawTimer = 0f;
                _auxRedrawTimer = 0f;
            }

            if (_mainDirty)
            {
                _mainDirty = false;
                RedrawMainScopeTexture();
            }
            if (_leftDirty)
            {
                _leftDirty = false;
                RedrawLeftNavTexture();
            }
            if (_rightDirty)
            {
                _rightDirty = false;
                RedrawRightFireTexture();
            }
        }

        private void OnDestroy()
        {
            if (_mainTex != null) Destroy(_mainTex);
            if (_leftTex != null) Destroy(_leftTex);
            if (_rightTex != null) Destroy(_rightTex);
        }

        private void AllocateScreenTextures()
        {
            if (_mainTex == null)
            {
                _mainTex = new Texture2D(ScopeSize, ScopeSize, TextureFormat.RGBA32, false);
                _mainTex.filterMode = FilterMode.Point;
                _mainTex.wrapMode = TextureWrapMode.Clamp;
                _mainPx = new Color32[ScopeSize * ScopeSize];
            }
            if (_leftTex == null)
            {
                _leftTex = new Texture2D(AuxW, AuxH, TextureFormat.RGBA32, false);
                _leftTex.filterMode = FilterMode.Point;
                _leftTex.wrapMode = TextureWrapMode.Clamp;
                _leftPx = new Color32[AuxW * AuxH];
            }
            if (_rightTex == null)
            {
                _rightTex = new Texture2D(AuxW, AuxH, TextureFormat.RGBA32, false);
                _rightTex.filterMode = FilterMode.Point;
                _rightTex.wrapMode = TextureWrapMode.Clamp;
                _rightPx = new Color32[AuxW * AuxH];
            }
        }

        private static void BindScreenTexture(Material mat, Texture2D tex)
        {
            if (mat == null || tex == null) return;
            if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", tex);
            if (mat.HasProperty("_EmissionMap")) mat.SetTexture("_EmissionMap", tex);
        }

        private void ResolveRuntimeControlRigs()
        {
            _controlRigs = new Dictionary<string, ControlRigRuntime>(StringComparer.OrdinalIgnoreCase);
            Transform visualRoot = transform.Find("VisualRoot");
            if (visualRoot == null) return;

            List<RadarTerminalNode.ControlManifestEntry> entries = RadarTerminalNode.ParseControlManifest();
            for (int i = 0; i < entries.Count; i++)
            {
                RadarTerminalNode.ControlManifestEntry e = entries[i];
                Transform pivot = visualRoot.Find("CtrlPivot_" + e.ControlId);
                if (pivot == null) continue;
                Transform lensTf = pivot.Find(e.PartName);
                Renderer rend = lensTf != null
                    ? lensTf.GetComponent<Renderer>()
                    : pivot.GetComponentInChildren<Renderer>(true);
                ControlRigRuntime rig = new ControlRigRuntime();
                rig.ControlId = e.ControlId;
                rig.Pivot = pivot;
                rig.BaseLocalPos = pivot.localPosition;
                rig.BaseLocalRot = pivot.localRotation;
                rig.LocalAxis = e.LocalAxis;
                rig.Rend = rend;
                rig.Mat = rend != null ? rend.material : null;
                EnableEmissionOnce(rig.Mat);
                TryBindDeskButtonLegend(rig);
                _controlRigs[e.ControlId] = rig;
            }
        }

        private static void TryBindDeskButtonLegend(ControlRigRuntime rig)
        {
            if (rig == null || rig.Mat == null) return;
            Texture2D tex = BuildKeycapLegendTexture(rig.ControlId);
            if (tex != null)
            {
                BindScreenTexture(rig.Mat, tex);
            }
        }

        public void UpdateVisuals(float dt)
        {
            if (!_initialized || _terminal == null)
            {
                return;
            }

            bool radarOnline = IsDataLinkActive;
            _hasVisualState = true;
            _lastVisualRunning = IsRunning;
            _lastVisualTripped = _isGridTripped;
            _lastVisualArmed = _weaponsArmed;
            _lastVisualDataLink = radarOnline;

            float pulse = 0.88f + 0.12f * Mathf.Sin(Time.time * 2.6f);

            // 1. 顶部眉灯与机柜灯
            if (_statusLedMat != null)
            {
                Color baseCol, emisCol;
                if (_isGridTripped)
                {
                    float fl = Mathf.PingPong(Time.time * 6f, 1f) > 0.5f ? 1f : 0.12f;
                    baseCol = new Color(1.0f, 0.20f, 0.08f, 1f);
                    emisCol = new Color(1.0f, 0.14f, 0.04f, 1f) * (1.4f * fl);
                }
                else if (_weaponsArmed && radarOnline)
                {
                    float warn = 0.65f + 0.35f * Mathf.Sin(Time.time * 7.5f);
                    baseCol = new Color(1.0f, 0.24f, 0.12f, 1f);
                    emisCol = new Color(1.0f, 0.18f, 0.06f, 1f) * (1.35f * warn);
                }
                else if (radarOnline)
                {
                    baseCol = new Color(0.14f, 0.96f, 0.80f, 1f);
                    emisCol = new Color(0.12f, 0.88f, 0.78f, 1f) * (1.15f * pulse);
                }
                else if (IsRunning)
                {
                    float slow = 0.55f + 0.45f * Mathf.Sin(Time.time * 2.0f);
                    baseCol = new Color(0.96f, 0.72f, 0.16f, 1f);
                    emisCol = new Color(0.85f, 0.56f, 0.08f, 1f) * slow;
                }
                else
                {
                    baseCol = new Color(0.14f, 0.16f, 0.18f, 1f);
                    emisCol = Color.black;
                }
                ApplyMatGlowCached(_statusLedMat, baseCol, emisCol, ref _statusMatBase, ref _statusMatEmis, ref _statusMatGlowCached);
            }

            if (_rackLedsMat != null)
            {
                ApplyMatGlowCached(_rackLedsMat,
                    IsRunning ? new Color(0.14f, 0.88f, 0.96f, 1f) : new Color(0.10f, 0.12f, 0.14f, 1f),
                    IsRunning ? new Color(0.10f, 0.72f, 0.92f, 1f) * pulse : Color.black,
                    ref _rackMatBase, ref _rackMatEmis, ref _rackMatGlowCached);
            }

            // 2. 三块显示屏材质亮度（由离屏动态纹理提供全部像素内容）
            Color scrCol = IsRunning ? Color.white : new Color(0.10f, 0.12f, 0.14f, 1f);
            Color scrEmis = IsRunning ? new Color(0.88f, 0.94f, 0.96f, 1f) : Color.black;
            ApplyMatGlowCached(_mainScreenMat, scrCol, scrEmis, ref _mainMatBase, ref _mainMatEmis, ref _mainMatGlowCached);
            ApplyMatGlowCached(_leftScreenMat, scrCol, scrEmis, ref _leftMatBase, ref _leftMatEmis, ref _leftMatGlowCached);
            ApplyMatGlowCached(_rightScreenMat, scrCol, scrEmis, ref _rightMatBase, ref _rightMatEmis, ref _rightMatGlowCached);

            // 3. 物理控件机械动画 + 背光状态灯
            if (_controlRigs == null) return;

            float targetArmDeg = _weaponsArmed ? 98f : 0f;
            float prevArmDeg = _armGuardAngleDeg;
            _armGuardAngleDeg = dt > 0f ? Mathf.MoveTowards(_armGuardAngleDeg, targetArmDeg, 380f * dt) : targetArmDeg;
            bool armGuardChanged = dt <= 0f || Mathf.Abs(_armGuardAngleDeg - prevArmDeg) >= 0.01f;

            float targetToggleDeg = _weaponsArmed ? 24f : -32f;
            float prevToggleDeg = _armToggleAngleDeg;
            _armToggleAngleDeg = dt > 0f ? Mathf.MoveTowards(_armToggleAngleDeg, targetToggleDeg, 420f * dt) : targetToggleDeg;
            bool armToggleChanged = dt <= 0f || Mathf.Abs(_armToggleAngleDeg - prevToggleDeg) >= 0.01f;

            int[] freq = _linkedRadar != null ? _linkedRadar.GetFrequencyCopy() : new int[4];
            bool[] dialChanged = new bool[4];
            for (int d = 0; d < 4; d++)
            {
                float targetDial = freq[d] * 36f;
                float prevDial = _dialAngleDeg[d];
                _dialAngleDeg[d] = dt > 0f ? Mathf.LerpAngle(_dialAngleDeg[d], targetDial, Mathf.Clamp01(dt * 12f)) : targetDial;
                dialChanged[d] = dt <= 0f || Mathf.Abs(Mathf.DeltaAngle(_dialAngleDeg[d], prevDial)) >= 0.01f;
            }

            Vector3 prevTb = _trackballEuler;
            _trackballEuler = dt > 0f ? Vector3.Lerp(_trackballEuler, _trackballTargetEuler, Mathf.Clamp01(dt * 8f)) : _trackballTargetEuler;
            bool tbChanged = dt <= 0f || (_trackballEuler - prevTb).sqrMagnitude >= 0.0001f;

            foreach (KeyValuePair<string, ControlRigRuntime> kv in _controlRigs)
            {
                ControlRigRuntime rig = kv.Value;
                if (rig.Pivot == null) continue;

                bool pressChanged = false;
                if (rig.PressAnim > 0f && dt > 0f)
                {
                    rig.PressAnim = Mathf.Max(0f, rig.PressAnim - dt * 5.5f);
                    pressChanged = true;
                }

                if (rig.ControlId == "ArmGuard")
                {
                    if (armGuardChanged)
                    {
                        rig.Pivot.localRotation = rig.BaseLocalRot * Quaternion.AngleAxis(_armGuardAngleDeg, rig.LocalAxis);
                    }
                }
                else if (rig.ControlId == "ArmToggleLever")
                {
                    if (armToggleChanged)
                    {
                        rig.Pivot.localRotation = rig.BaseLocalRot * Quaternion.AngleAxis(_armToggleAngleDeg, rig.LocalAxis);
                    }
                }
                else if (rig.ControlId.StartsWith("FreqDial_"))
                {
                    int d = rig.ControlId[rig.ControlId.Length - 1] - '0';
                    if (dialChanged[d])
                    {
                        rig.Pivot.localRotation = rig.BaseLocalRot * Quaternion.AngleAxis(_dialAngleDeg[d], rig.LocalAxis);
                    }
                }
                else if (rig.ControlId == "Trackball")
                {
                    if (tbChanged)
                    {
                        rig.Pivot.localRotation = rig.BaseLocalRot * Quaternion.Euler(_trackballEuler);
                    }
                }
                else if (pressChanged || dt <= 0f)
                {
                    rig.Pivot.localPosition = rig.BaseLocalPos + rig.LocalAxis * (rig.PressAnim * 0.013f);
                }

                UpdateControlBacklight(rig, radarOnline);
            }
        }

        private void UpdateControlBacklight(ControlRigRuntime rig, bool radarOnline)
        {
            if (rig.Mat == null) return;
            string id = rig.ControlId;
            if (id == "Trackball" || id == "ArmGuard" || id == "ArmToggleLever") return;

            if (!IsRunning && id != "TermPower")
            {
                ApplyMatGlow(rig, new Color(0.14f, 0.16f, 0.19f, 1f), Color.black);
                return;
            }

            if (id == "TermPower")
            {
                if (_isGridTripped)
                {
                    float fl = Mathf.PingPong(Time.time * 6f, 1f) > 0.5f ? 1f : 0.1f;
                    ApplyMatGlow(rig, new Color(1.0f, 0.22f, 0.10f, 1f), new Color(1.0f, 0.18f, 0.06f, 1f) * fl);
                }
                else if (IsRunning)
                {
                    ApplyMatGlow(rig, new Color(0.18f, 0.88f, 0.46f, 1f), new Color(0.14f, 0.76f, 0.36f, 1f));
                }
                else
                {
                    ApplyMatGlow(rig, new Color(0.42f, 0.16f, 0.14f, 1f), new Color(0.24f, 0.06f, 0.05f, 1f));
                }
                return;
            }

            if (id == "ModeCombined" || id == "ModeIsland" || id == "ModeBio" || id == "ModeTerrain")
            {
                bool active = _linkedRadar != null && (
                    (id == "ModeCombined" && _linkedRadar.DisplayMode == RadarDisplayMode.Combined)
                    || (id == "ModeIsland" && _linkedRadar.DisplayMode == RadarDisplayMode.IslandNav)
                    || (id == "ModeBio" && _linkedRadar.DisplayMode == RadarDisplayMode.BioTrack)
                    || (id == "ModeTerrain" && _linkedRadar.DisplayMode == RadarDisplayMode.Terrain));
                if (active)
                {
                    ApplyMatGlow(rig, new Color(0.32f, 0.98f, 1.0f, 1f), new Color(0.24f, 0.94f, 1.0f, 1f) * 1.35f);
                }
                else
                {
                    ApplyMatGlow(rig, new Color(0.14f, 0.32f, 0.42f, 1f), new Color(0.05f, 0.18f, 0.26f, 1f));
                }
                return;
            }

            if (id == "LeftPageNav" || id == "LeftPageGrid" || id == "LeftPageShip")
            {
                bool active = (id == "LeftPageNav" && _leftPage == RadarTerminalNode.LeftMfdPage.Nav)
                    || (id == "LeftPageGrid" && _leftPage == RadarTerminalNode.LeftMfdPage.Grid)
                    || (id == "LeftPageShip" && _leftPage == RadarTerminalNode.LeftMfdPage.Ship);
                ApplyMatGlow(rig,
                    active ? new Color(0.32f, 0.98f, 1.0f, 1f) : new Color(0.14f, 0.30f, 0.42f, 1f),
                    active ? new Color(0.24f, 0.94f, 1.0f, 1f) * 1.35f : new Color(0.05f, 0.16f, 0.24f, 1f));
                return;
            }

            if (id == "RightPageFire" || id == "RightPageBio" || id == "RightPageGuns")
            {
                bool active = (id == "RightPageFire" && _rightPage == RadarTerminalNode.RightMfdPage.Fire)
                    || (id == "RightPageBio" && _rightPage == RadarTerminalNode.RightMfdPage.BioList)
                    || (id == "RightPageGuns" && _rightPage == RadarTerminalNode.RightMfdPage.GunBay);
                ApplyMatGlow(rig,
                    active ? new Color(1.0f, 0.72f, 0.28f, 1f) : new Color(0.42f, 0.24f, 0.12f, 1f),
                    active ? new Color(1.0f, 0.58f, 0.14f, 1f) * 1.35f : new Color(0.22f, 0.10f, 0.04f, 1f));
                return;
            }

            if (id == "RemoteRadarPower")
            {
                bool rOn = _linkedRadar != null && _linkedRadar.IsRunning;
                ApplyMatGlow(rig,
                    rOn ? new Color(0.20f, 0.92f, 0.72f, 1f) : new Color(0.86f, 0.50f, 0.12f, 1f),
                    rOn ? new Color(0.14f, 0.78f, 0.58f, 1f) : new Color(0.45f, 0.24f, 0.04f, 1f));
                return;
            }

            if (id == "FireSingle" || id == "FireSalvo")
            {
                bool hot = _weaponsArmed && radarOnline && (_hasSelectedEntity || _hasSelectedShip || _hasMarkedWorldPos);
                if (hot)
                {
                    float flash = 0.78f + 0.22f * Mathf.Sin(Time.time * 6.5f);
                    Color c = id == "FireSalvo" ? new Color(1.0f, 0.20f, 0.12f, 1f) : new Color(1.0f, 0.56f, 0.14f, 1f);
                    ApplyMatGlow(rig, c, c * (1.35f * flash));
                }
                else if (_weaponsArmed)
                {
                    Color c = id == "FireSalvo" ? new Color(0.82f, 0.20f, 0.14f, 1f) : new Color(0.82f, 0.48f, 0.16f, 1f);
                    ApplyMatGlow(rig, c, c * 0.55f);
                }
                else
                {
                    ApplyMatGlow(rig, new Color(0.26f, 0.18f, 0.16f, 1f), new Color(0.08f, 0.04f, 0.03f, 1f));
                }
                return;
            }

            if (id.StartsWith("Freq") || id == "RangeCycle" || id == "RescanTerrain" || id == "TargetPrev" || id == "TargetNext")
            {
                ApplyMatGlow(rig, new Color(0.20f, 0.62f, 0.78f, 1f), new Color(0.08f, 0.36f, 0.48f, 1f));
            }
            else
            {
                ApplyMatGlow(rig, new Color(0.84f, 0.52f, 0.16f, 1f), new Color(0.42f, 0.24f, 0.06f, 1f));
            }
        }

        private static bool ColorNear(Color a, Color b)
        {
            return Mathf.Abs(a.r - b.r) < 0.004f
                && Mathf.Abs(a.g - b.g) < 0.004f
                && Mathf.Abs(a.b - b.b) < 0.004f;
        }

        private static void EnableEmissionOnce(Material mat)
        {
            if (mat != null && mat.HasProperty("_EmissionColor"))
            {
                mat.EnableKeyword("_EMISSION");
            }
        }

        private static void ApplyMatGlow(ControlRigRuntime rig, Color baseCol, Color emisCol)
        {
            ApplyMatGlowCached(rig.Mat, baseCol, emisCol, ref rig.LastBaseCol, ref rig.LastEmisCol, ref rig.HasGlowCache);
        }

        private static void ApplyMatGlowCached(Material mat, Color baseCol, Color emisCol, ref Color lastBase, ref Color lastEmis, ref bool hasCache)
        {
            if (mat == null) return;
            if (hasCache && ColorNear(baseCol, lastBase) && ColorNear(emisCol, lastEmis))
            {
                return;
            }
            lastBase = baseCol;
            lastEmis = emisCol;
            hasCache = true;
            if (mat.HasProperty("_Color")) mat.color = baseCol;
            if (mat.HasProperty("_EmissionColor"))
            {
                mat.SetColor("_EmissionColor", emisCol);
            }
        }
    }
}
