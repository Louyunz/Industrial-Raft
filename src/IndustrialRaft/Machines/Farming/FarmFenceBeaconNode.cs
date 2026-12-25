using System.Collections.Generic;
using System.Globalization;
using IndustrialRaft.Compat;
using IndustrialRaft.Core;
using IndustrialRaft.Systems;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Machines
{
    /// <summary>
    /// 农田电子围栏信标（Item 29052，TypeId = "FFENCE"）：
    /// - 放置 2 个同通道信标形成矩形区域，3 个及以上自动围合为 2D 凸包多边形作业区；
    /// - 按 E 或工业扳手左键循环切换 4 路围栏通道（0: 青 / 1: 绿 / 2: 琥珀 / 3: 紫），
    ///   支持同一木筏上划分多个互不干扰的农田作业区；
    /// - 严格遵循 Action-Only HUD 与 ServerOnly 零视觉负载。
    /// </summary>
    public sealed class FarmFenceBeaconNode : MonoBehaviour,
        IRaycastable, IStatefulMachine, IWrenchInteractable, IMachineDisplayName
    {
        public const string TypeId = "FFENCE";

        private static readonly List<FarmFenceBeaconNode> _activeBeacons = new List<FarmFenceBeaconNode>(16);
        private static bool _cleanupSubscribed;

        public Renderer channelLedRenderer;
        public Renderer beaconRingRenderer;
        public Transform emitterRingPivot;
        public Transform crystalPivot;

        private bool _isPlaced;
        private int _fenceChannel;
        private Material _ledMat;
        private Material _ringMat;
        private float _emitterAngleDeg;
        private float _crystalAngleDeg;
        private float _animTime;
        private float _switchBurstTimer;
        private Vector3 _crystalBaseLocalPos;
        private bool _crystalBaseCaptured;

        public static IList<FarmFenceBeaconNode> ActiveBeacons
        {
            get { return _activeBeacons; }
        }

        public string MachineTypeId { get { return TypeId; } }
        public Transform MachineTransform { get { return transform; } }
        public bool IsPlaced { get { return _isPlaced; } }
        public int FenceChannel { get { return _fenceChannel; } }
        public bool IsWrenchTargetActive { get { return _isPlaced; } }

        public string MachineDisplayName
        {
            get { return LocalizationStore.T("item.farm_fence_beacon.name"); }
        }

        public static Color GetChannelColor(int channel)
        {
            switch (channel & 3)
            {
                case 1: return new Color(0.22f, 0.95f, 0.48f, 1f); // 绿
                case 2: return new Color(1.00f, 0.72f, 0.18f, 1f); // 琥珀
                case 3: return new Color(0.75f, 0.42f, 1.00f, 1f); // 紫
                default: return new Color(0.16f, 0.88f, 1.00f, 1f); // 青
            }
        }

        private static void EnsureSessionCleanup()
        {
            if (_cleanupSubscribed)
            {
                return;
            }
            _cleanupSubscribed = true;
            RaftGameFacade.OnSessionCleanup += ClearRegistry;
        }

        private static void ClearRegistry()
        {
            _activeBeacons.Clear();
        }

        private void Awake()
        {
            ResolveVisualPartsIfNeeded();
            RefreshLedVisual();
        }

        private void Start()
        {
            Block blk = GetComponent<Block>();
            if (!_isPlaced && blk != null && blk.hasBeenPlaced)
            {
                ActivateBeacon();
            }
        }

        public void OnBlockPlaced() { ActivateBeacon(); }
        public void OnBlockPlacedInterface() { ActivateBeacon(); }

        public void ActivateBeacon()
        {
            if (_isPlaced)
            {
                return;
            }
            EnsureSessionCleanup();
            _isPlaced = true;
            if (!_activeBeacons.Contains(this))
            {
                _activeBeacons.Add(this);
            }
            ResolveVisualPartsIfNeeded();
            Vector3 p = transform.localPosition;
            _animTime = Mathf.Abs(p.x * 1.37f + p.z * 2.13f);
            MachineStateRegistry.Register(this);
            RefreshLedVisual();
        }

        private void OnDestroy()
        {
            _activeBeacons.Remove(this);
            if (_isPlaced)
            {
                MachineStateRegistry.Unregister(this);
            }
        }

        private void Update()
        {
            if (RuntimeServices.IsServerOnly || !_isPlaced)
            {
                return;
            }
            float dt = Time.deltaTime;
            if (dt <= 0f)
            {
                return;
            }

            _animTime += dt;
            float burstFactor = 0f;
            if (_switchBurstTimer > 0f)
            {
                _switchBurstTimer = Mathf.Max(0f, _switchBurstTimer - dt);
                burstFactor = _switchBurstTimer / 0.6f;
            }

            if (emitterRingPivot != null)
            {
                float spinSpeed = 48f + 312f * burstFactor;
                _emitterAngleDeg = (_emitterAngleDeg + spinSpeed * dt) % 360f;
                emitterRingPivot.localRotation = Quaternion.Euler(0f, _emitterAngleDeg, 0f);
            }

            if (crystalPivot != null)
            {
                if (!_crystalBaseCaptured)
                {
                    _crystalBaseLocalPos = crystalPivot.localPosition;
                    _crystalBaseCaptured = true;
                }
                float bobOffset = Mathf.Sin(_animTime * 2.4f) * 0.012f;
                crystalPivot.localPosition = new Vector3(
                    _crystalBaseLocalPos.x,
                    _crystalBaseLocalPos.y + bobOffset,
                    _crystalBaseLocalPos.z);

                float counterSpinSpeed = 28f + 140f * burstFactor;
                _crystalAngleDeg = (_crystalAngleDeg - counterSpinSpeed * dt) % 360f;
                crystalPivot.localRotation = Quaternion.Euler(0f, _crystalAngleDeg, 0f);
            }

            if (_ledMat != null || _ringMat != null)
            {
                float breathe = 0.5f + 0.5f * Mathf.Sin(_animTime * 2.8f);
                float flashBoost = burstFactor * 1.8f;
                Color col = GetChannelColor(_fenceChannel);
                ApplyEmission(_ledMat, col, 1.75f + 0.75f * breathe + flashBoost);
                ApplyEmission(_ringMat, col, 1.05f + 0.45f * breathe + flashBoost * 0.8f);
            }
        }

        private void ResolveVisualPartsIfNeeded()
        {
            if (RuntimeServices.IsServerOnly)
            {
                return;
            }
            Transform vr = transform.Find("VisualRoot");
            if (vr != null)
            {
                if (emitterRingPivot == null)
                {
                    emitterRingPivot = vr.Find("FenceEmitterRingPivot");
                }
                if (crystalPivot == null)
                {
                    crystalPivot = vr.Find("FenceCrystalPivot");
                }
                if (crystalPivot != null && !_crystalBaseCaptured)
                {
                    _crystalBaseLocalPos = crystalPivot.localPosition;
                    _crystalBaseCaptured = true;
                }
                if (channelLedRenderer == null)
                {
                    Transform t = crystalPivot != null ? crystalPivot.Find("Fence_BeaconCrystal") : null;
                    if (t == null) t = vr.Find("Fence_BeaconCrystal");
                    if (t == null) t = vr.Find("BeaconCrystal");
                    if (t != null) channelLedRenderer = t.GetComponent<Renderer>();
                }
                if (beaconRingRenderer == null)
                {
                    Transform t = vr.Find("Fence_BeaconRing");
                    if (t == null) t = vr.Find("BeaconRing");
                    if (t != null) beaconRingRenderer = t.GetComponent<Renderer>();
                }
            }
            if (channelLedRenderer != null && _ledMat == null)
            {
                _ledMat = channelLedRenderer.material;
            }
            if (beaconRingRenderer != null && _ringMat == null)
            {
                _ringMat = beaconRingRenderer.material;
            }
        }

        private void RefreshLedVisual()
        {
            if (RuntimeServices.IsServerOnly)
            {
                return;
            }
            Color col = GetChannelColor(_fenceChannel);
            ApplyEmission(_ledMat, col, 2.2f);
            ApplyEmission(_ringMat, col, 1.3f);
        }

        private static void ApplyEmission(Material mat, Color col, float intensity)
        {
            if (mat == null) return;
            mat.color = col;
            if (mat.HasProperty("_EmissionColor"))
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", col * intensity);
            }
        }

        public void OnRayEnter() { }

        public void OnRayExit()
        {
            RaftGameFacade.HideHud();
        }

        public void OnIsRayed()
        {
            if (!_isPlaced || RaftGameFacade.IsAnyMenuOpen)
            {
                return;
            }
            Network_Player localPlayer = RaftGameFacade.LocalPlayer;
            if (localPlayer == null)
            {
                return;
            }
            Item_Base held = RaftGameFacade.GetSelectedHotbarItem(localPlayer);
            if (held != null && held.UniqueName == PluginInfo.ItemNameCableConnector)
            {
                return;
            }

            RaftGameFacade.ShowInteractPrompt(LocalizationStore.T("hud.farm_bot.cycle_channel"), localPlayer);
            if (RaftGameFacade.IsButtonDown("Interact"))
            {
                string fb;
                IndustrialNetworkSync.RequestMachineCommand(this, "cycle_channel", null, out fb);
            }
        }

        public bool HandleWrenchLeftClick(out string toastMessage)
        {
            string fb;
            IndustrialNetworkSync.RequestMachineCommand(this, "cycle_channel", null, out fb);
            toastMessage = null;
            return true;
        }

        public void WriteState(Dictionary<string, string> data)
        {
            if (data == null) return;
            data["ch"] = _fenceChannel.ToString(CultureInfo.InvariantCulture);
        }

        public void ApplyState(Dictionary<string, string> data)
        {
            if (data == null) return;
            string raw;
            int ch;
            int prevCh = _fenceChannel;
            if (data.TryGetValue("ch", out raw) && int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out ch))
            {
                _fenceChannel = ch & 3;
            }
            if (_isPlaced && prevCh != _fenceChannel)
            {
                _switchBurstTimer = 0.6f;
            }
            RefreshLedVisual();
        }

        public bool ExecuteHostCommand(string command, Dictionary<string, string> args, out string feedback)
        {
            feedback = null;
            if (!_isPlaced) return false;
            if (command == "cycle_channel")
            {
                _fenceChannel = (_fenceChannel + 1) & 3;
                _switchBurstTimer = 0.6f;
                RefreshLedVisual();
                return true;
            }
            return false;
        }
    }
}
