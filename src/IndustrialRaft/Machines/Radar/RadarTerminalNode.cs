using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using IndustrialRaft.Compat;
using IndustrialRaft.Core;
using IndustrialRaft.Systems;
using IndustrialRaft.Systems.Config;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Machines
{
    /// <summary>
    /// 独立式军用相控阵雷达终端与阳离子炮火控台（29028，约 2×1 甲板、1 层高，额定 40W）：
    /// 彻底移除 2D 弹窗 UI，全部通过 3D 控制台的 22 组实体按钮/旋钮/保险护罩 + 主 PPI 可点击雷达屏直接操控，
    /// 并在三联 MFD 屏幕上以高对比度军用像素图形实时渲染 PPI 扫描屏、频率导航屏与阳离子炮火控遥测屏。
    /// </summary>
    public partial class RadarTerminalNode : MonoBehaviour, IRaycastable, IStatefulMachine, IWrenchInteractable
    {
        public const string TypeId = "RTERM";

        public static float RatedPowerW
        {
            get
            {
                RadarTerminalConfig cfg = GameConfigStore.GetRadarTerminalConfig();
                return cfg != null ? cfg.RatedPowerW : 0f;
            }
        }

        public const string ControlManifestResource = "IndustrialRaft.Assets.radar_terminal_instruments.txt";

        private const int ScopeSize = 384;
        private const int AuxW = 288;
        private const int AuxH = 336;

        private static readonly List<RadarTerminalNode> ActiveTerminals = new List<RadarTerminalNode>();
        private static readonly Dictionary<string, Texture2D> KeycapLegendCache =
            new Dictionary<string, Texture2D>(StringComparer.OrdinalIgnoreCase);

        private static float[] StandardRanges
        {
            get
            {
                RadarTerminalConfig cfg = GameConfigStore.GetRadarTerminalConfig();
                return (cfg != null && cfg.StandardRangesMeters != null) ? cfg.StandardRangesMeters : new float[0];
            }
        }

        private static float[] TerrainRanges
        {
            get
            {
                RadarTerminalConfig cfg = GameConfigStore.GetRadarTerminalConfig();
                return (cfg != null && cfg.TerrainRangesMeters != null) ? cfg.TerrainRangesMeters : new float[0];
            }
        }

        private enum LeftMfdPage
        {
            Nav = 0,
            Grid = 1,
            Ship = 2
        }

        private enum RightMfdPage
        {
            Fire = 0,
            BioList = 1,
            GunBay = 2
        }

        private enum BioThreatFilter
        {
            All = 0,
            HostileAndBoss = 1,
            BossOnly = 2
        }

        public struct ControlManifestEntry
        {
            public string ControlId;
            public string PartName;
            public Vector3 LocalPivot;
            public Vector3 LocalAxis;
            public Vector3 ColliderSize;
        }

        private class ControlRigRuntime
        {
            public string ControlId;
            public Transform Pivot;
            public Vector3 BaseLocalPos;
            public Quaternion BaseLocalRot;
            public Vector3 LocalAxis;
            public Renderer Rend;
            public Material Mat;
            public float PressAnim; // 1 -> 0 弹簧回弹
        }

        public Renderer mainScreenRenderer;
        public Renderer leftScreenRenderer;
        public Renderer rightScreenRenderer;
        public Renderer statusLedRenderer;
        public Renderer rackLedsRenderer;
        public GameObject interactTriggerObject;

        private bool _isPlaced;
        private bool _switchOn = true;
        private bool _isPowered;
        private bool _isGridTripped;

        // 军用火控与数据链状态
        private PhasedArrayRadarNode _linkedRadar;
        private uint _linkedRadarObjectIndex;
        private bool _weaponsArmed;
        private float _armGuardAngleDeg;
        private float _armToggleAngleDeg = -32f;
        private readonly float[] _dialAngleDeg = new float[4];
        private Vector3 _trackballEuler;
        private Vector3 _trackballTargetEuler;

        private bool _hasSelectedEntity;
        private uint _selectedEntityIndex;
        private string _selectedEntityName = string.Empty;
        private bool _hasMarkedWorldPos;
        private Vector3 _markedWorldPos;
        private string _markedCoordLabel = string.Empty;
        private int _selectedCannonIndex = -1; // -1 = 自动选择就绪炮塔
        private uint _selectedCannonObjectIndex;
        private int _targetChangeSeq;

        // 左右副屏多页军用 MFD 状态
        private LeftMfdPage _leftPage = LeftMfdPage.Nav;
        private RightMfdPage _rightPage = RightMfdPage.Fire;
        private BioThreatFilter _bioFilter = BioThreatFilter.All;

        private string _fireShortStatus = "READY";
        private float _fireStatusTimer;
        private int _fireStatusSeq;
        private string _leftShortStatus = "OK";
        private float _leftStatusTimer;
        private int _leftStatusSeq;

        // 运行时三联屏离屏纹理与像素缓冲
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

        private float _screenRedrawTimer;
        private float _auxRedrawTimer;

        [NonSerialized]
        private Dictionary<string, ControlRigRuntime> _controlRigs;

        private RadarTerminalAudio _audio;

        public static List<RadarTerminalNode> GetActiveTerminalsSnapshot()
        {
            for (int i = ActiveTerminals.Count - 1; i >= 0; i--)
            {
                if (ActiveTerminals[i] == null)
                {
                    ActiveTerminals.RemoveAt(i);
                }
            }
            return new List<RadarTerminalNode>(ActiveTerminals);
        }

        public static int GetActiveTerminalCount()
        {
            int count = 0;
            for (int i = ActiveTerminals.Count - 1; i >= 0; i--)
            {
                if (ActiveTerminals[i] == null)
                {
                    ActiveTerminals.RemoveAt(i);
                    continue;
                }
                if (ActiveTerminals[i].IsPlaced)
                {
                    count++;
                }
            }
            return count;
        }

        public static bool HasAnyRunningTerminal()
        {
            for (int i = ActiveTerminals.Count - 1; i >= 0; i--)
            {
                if (ActiveTerminals[i] == null)
                {
                    ActiveTerminals.RemoveAt(i);
                    continue;
                }
                if (ActiveTerminals[i].IsRunning)
                {
                    return true;
                }
            }
            return false;
        }

        public static void ClearStaticCache()
        {
            ActiveTerminals.Clear();
        }

        public static void NotifyRadarStateChanged(PhasedArrayRadarNode radar)
        {
            if (radar == null)
            {
                return;
            }
            for (int i = ActiveTerminals.Count - 1; i >= 0; i--)
            {
                RadarTerminalNode term = ActiveTerminals[i];
                if (term == null)
                {
                    ActiveTerminals.RemoveAt(i);
                    continue;
                }
                if (term._isPlaced && term._linkedRadar == radar)
                {
                    term.RedrawAllScreensNow();
                    term.UpdateVisuals(0f);
                }
            }
        }

        public bool IsPlaced { get { return _isPlaced; } }
        public bool IsSwitchOn { get { return _switchOn; } }
        public bool IsPowered { get { return _isPowered; } }
        public bool IsGridTripped { get { return _isGridTripped; } }
        public bool IsDemandingPower { get { return _isPlaced && _switchOn; } }
        public bool IsRunning { get { return _isPlaced && _switchOn && _isPowered && !_isGridTripped; } }
        public bool IsWeaponsArmed { get { return _weaponsArmed; } }

        public bool IsDataLinkActive
        {
            get
            {
                EnsureLinkedRadar();
                return IsRunning && _linkedRadar != null && _linkedRadar.IsRunning;
            }
        }

        public Vector3 GetCableBaseWorldPosition()
        {
            return transform.TransformPoint(new Vector3(0.68f, 0.02f, 0.54f));
        }

        public void OnBlockPlacedInterface()
        {
            ActivateTerminal();
        }

        public void OnBlockPlaced()
        {
            ActivateTerminal();
        }

        private void ActivateTerminal()
        {
            if (_isPlaced)
            {
                return;
            }
            _isPlaced = true;

            ResolveRuntimeControlRigs();
            AllocateScreenTextures();

            if (mainScreenRenderer != null)
            {
                _mainScreenMat = mainScreenRenderer.material;
                BindScreenTexture(_mainScreenMat, _mainTex);
            }
            if (leftScreenRenderer != null)
            {
                _leftScreenMat = leftScreenRenderer.material;
                BindScreenTexture(_leftScreenMat, _leftTex);
            }
            if (rightScreenRenderer != null)
            {
                _rightScreenMat = rightScreenRenderer.material;
                BindScreenTexture(_rightScreenMat, _rightTex);
            }
            if (statusLedRenderer != null) _statusLedMat = statusLedRenderer.material;
            if (rackLedsRenderer != null) _rackLedsMat = rackLedsRenderer.material;

            EnsureInteractLayers();
            EnsureLinkedRadar();
            EnsureAudioController();

            if (!ActiveTerminals.Contains(this))
            {
                ActiveTerminals.Add(this);
            }

            PowerGridManager.RegisterRadarTerminal(this);
            MachineStateRegistry.Register(this);

            RedrawMainScopeTexture();
            RedrawLeftNavTexture();
            RedrawRightFireTexture();
            UpdateVisuals(0f);
            SyncArmedAudio(true);

            if (IndustrialRaftPlugin.Log != null)
            {
                IndustrialRaftPlugin.Log.LogInfo("[IndustrialRaft] Military CIC RadarTerminal placed (diegetic controls active).");
            }
        }

        private void OnDestroy()
        {
            ActiveTerminals.Remove(this);
            if (_isPlaced)
            {
                MachineStateRegistry.Unregister(this);
                PowerGridManager.UnregisterRadarTerminal(this);
            }
            if (_mainTex != null) Destroy(_mainTex);
            if (_leftTex != null) Destroy(_leftTex);
            if (_rightTex != null) Destroy(_rightTex);
        }

        public void SetGridState(bool powered, bool tripped)
        {
            bool changed = (_isPowered != powered) || (_isGridTripped != tripped);
            _isPowered = powered;
            _isGridTripped = tripped;
            if (!IsRunning)
            {
                _weaponsArmed = false;
            }
            if (changed && _isPlaced)
            {
                RedrawMainScopeTexture();
                RedrawLeftNavTexture();
                RedrawRightFireTexture();
                UpdateVisuals(0f);
                SyncArmedAudio(false);
            }
        }

        private void EnsureAudioController()
        {
            if (_audio == null)
            {
                _audio = GetComponent<RadarTerminalAudio>();
                if (_audio == null)
                {
                    _audio = gameObject.AddComponent<RadarTerminalAudio>();
                }
            }
        }

        private void PlayControlAudio(string ctrlId, bool accepted)
        {
            EnsureAudioController();
            if (_audio != null)
            {
                _audio.PlayControlClick(ctrlId, accepted, IsRunning);
            }
        }

        private void SyncArmedAudio(bool immediateOnLoad)
        {
            EnsureAudioController();
            if (_audio != null)
            {
                _audio.SyncArmedState(_weaponsArmed, IsRunning, immediateOnLoad);
            }
        }

        private void EnsureLinkedRadar()
        {
            if (_linkedRadar != null && _linkedRadar.IsPlaced)
            {
                if (_linkedRadarObjectIndex == 0u)
                {
                    _linkedRadarObjectIndex = MachineStateRegistry.GetBlockObjectIndex(_linkedRadar.transform);
                }
                return;
            }
            if (_linkedRadarObjectIndex > 0u)
            {
                List<PhasedArrayRadarNode> radars = PhasedArrayRadarNode.GetActiveRadarsSnapshot();
                for (int i = 0; i < radars.Count; i++)
                {
                    if (radars[i] != null && radars[i].IsPlaced
                        && MachineStateRegistry.GetBlockObjectIndex(radars[i].transform) == _linkedRadarObjectIndex)
                    {
                        _linkedRadar = radars[i];
                        return;
                    }
                }
            }
            _linkedRadar = PhasedArrayRadarNode.FindPreferredRadar(transform.position);
            if (_linkedRadar != null)
            {
                _linkedRadarObjectIndex = MachineStateRegistry.GetBlockObjectIndex(_linkedRadar.transform);
            }
        }

        private int ResolveSelectedCannonIndex(List<CationCannonNode> cannons)
        {
            if (cannons == null || cannons.Count == 0)
            {
                _selectedCannonIndex = -1;
                return -1;
            }
            if (_selectedCannonObjectIndex > 0u)
            {
                for (int i = 0; i < cannons.Count; i++)
                {
                    if (cannons[i] != null
                        && MachineStateRegistry.GetBlockObjectIndex(cannons[i].transform) == _selectedCannonObjectIndex)
                    {
                        _selectedCannonIndex = i;
                        return i;
                    }
                }
            }
            if (_selectedCannonIndex >= 0 && _selectedCannonIndex < cannons.Count)
            {
                CationCannonNode chosen = cannons[_selectedCannonIndex];
                if (chosen != null)
                {
                    _selectedCannonObjectIndex = MachineStateRegistry.GetBlockObjectIndex(chosen.transform);
                }
                return _selectedCannonIndex;
            }
            _selectedCannonIndex = -1;
            _selectedCannonObjectIndex = 0u;
            return -1;
        }

        private void RefreshMarkedCoordLabel()
        {
            if (!_hasMarkedWorldPos)
            {
                _markedCoordLabel = string.Empty;
                return;
            }
            EnsureLinkedRadar();
            Vector3 refPos = _linkedRadar != null ? _linkedRadar.transform.position : transform.position;
            float flatDist = Vector2.Distance(
                new Vector2(refPos.x, refPos.z),
                new Vector2(_markedWorldPos.x, _markedWorldPos.z));
            _markedCoordLabel = LocalizationStore.Format("ctrl.fb.coord_label", "坐标 {0:0}m (高{1:0.0}m)", flatDist, _markedWorldPos.y);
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

        private void EnsureInteractLayers()
        {
            int rayLayer = RaftGameFacade.InteractLayer;
            if (interactTriggerObject != null)
            {
                if (rayLayer >= 0) interactTriggerObject.layer = rayLayer;
                interactTriggerObject.SetActive(true);
            }
            RadarTerminalControlNode[] ctrls = GetComponentsInChildren<RadarTerminalControlNode>(true);
            for (int i = 0; i < ctrls.Length; i++)
            {
                if (ctrls[i] != null)
                {
                    ctrls[i].ownerTerminal = this;
                    if (rayLayer >= 0) ctrls[i].gameObject.layer = rayLayer;
                    ctrls[i].gameObject.SetActive(true);
                }
            }
        }

        /// <summary>
        /// 解析内嵌的 radar_terminal_instruments.txt 物理控件枢轴清单（同时供 Prefab 构建与运行时动画回绑共用）。
        /// </summary>
        public static List<ControlManifestEntry> ParseControlManifest()
        {
            List<ControlManifestEntry> list = new List<ControlManifestEntry>();
            Stream stream = IndustrialRaft.Utils.AssetResourceLoader.OpenStream(ControlManifestResource);
            if (stream == null)
            {
                return list;
            }
            using (StreamReader sr = new StreamReader(stream))
            {
                string line;
                while ((line = sr.ReadLine()) != null)
                {
                    line = line.Trim();
                    if (line.Length == 0 || line.StartsWith("#")) continue;
                    string[] parts = line.Split('|');
                    if (parts.Length < 5) continue;
                    Vector3 pivot, axis, size;
                    if (!TryParseVec3(parts[2], out pivot) || !TryParseVec3(parts[3], out axis) || !TryParseVec3(parts[4], out size))
                    {
                        continue;
                    }
                    ControlManifestEntry e = new ControlManifestEntry();
                    e.ControlId = parts[0].Trim();
                    e.PartName = parts[1].Trim();
                    e.LocalPivot = pivot;
                    e.LocalAxis = axis.sqrMagnitude > 0.0001f ? axis.normalized : Vector3.down;
                    e.ColliderSize = size;
                    list.Add(e);
                }
            }
            return list;
        }

        private static bool TryParseVec3(string csv, out Vector3 v)
        {
            v = Vector3.zero;
            string[] c = csv.Split(',');
            if (c.Length < 3) return false;
            float x, y, z;
            if (!float.TryParse(c[0], NumberStyles.Float, CultureInfo.InvariantCulture, out x)) return false;
            if (!float.TryParse(c[1], NumberStyles.Float, CultureInfo.InvariantCulture, out y)) return false;
            if (!float.TryParse(c[2], NumberStyles.Float, CultureInfo.InvariantCulture, out z)) return false;
            v = new Vector3(x, y, z);
            return true;
        }

        private void ResolveRuntimeControlRigs()
        {
            _controlRigs = new Dictionary<string, ControlRigRuntime>(StringComparer.OrdinalIgnoreCase);
            Transform visualRoot = transform.Find("VisualRoot");
            if (visualRoot == null) return;

            List<ControlManifestEntry> entries = ParseControlManifest();
            for (int i = 0; i < entries.Count; i++)
            {
                ControlManifestEntry e = entries[i];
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

        // =========================================================================
        // IStatefulMachine 实现
        // =========================================================================

        public string MachineTypeId { get { return TypeId; } }
        public Transform MachineTransform { get { return transform; } }

        public void WriteState(Dictionary<string, string> data)
        {
            EnsureLinkedRadar();
            List<CationCannonNode> cannons = CationCannonNode.GetActiveCannonsSnapshot();
            int resolvedCannonIdx = ResolveSelectedCannonIndex(cannons);
            uint cannonObjIdx = (resolvedCannonIdx >= 0 && resolvedCannonIdx < cannons.Count && cannons[resolvedCannonIdx] != null)
                ? MachineStateRegistry.GetBlockObjectIndex(cannons[resolvedCannonIdx].transform)
                : _selectedCannonObjectIndex;
            uint radarObjIdx = _linkedRadar != null
                ? MachineStateRegistry.GetBlockObjectIndex(_linkedRadar.transform)
                : _linkedRadarObjectIndex;

            data["on"] = _switchOn ? "1" : "0";
            data["arm"] = _weaponsArmed ? "1" : "0";
            data["lp"] = StateCodec.FormatInt((int)_leftPage);
            data["rp"] = StateCodec.FormatInt((int)_rightPage);
            data["bf"] = StateCodec.FormatInt((int)_bioFilter);
            data["cidx"] = StateCodec.FormatInt(resolvedCannonIdx);
            data["cobj"] = StateCodec.FormatUInt(cannonObjIdx);
            data["rad"] = StateCodec.FormatUInt(radarObjIdx);

            int tmode = _hasSelectedEntity ? 1 : (_hasMarkedWorldPos ? 2 : 0);
            data["tmode"] = StateCodec.FormatInt(tmode);
            if (tmode == 1)
            {
                data["teid"] = StateCodec.FormatUInt(_selectedEntityIndex);
                data["tname"] = _selectedEntityName ?? string.Empty;
            }
            else if (tmode == 2)
            {
                Vector3 markedLocal = RaftGameFacade.WorldToRaftLocal(_markedWorldPos);
                data["mx"] = markedLocal.x.ToString("F2", CultureInfo.InvariantCulture);
                data["my"] = markedLocal.y.ToString("F2", CultureInfo.InvariantCulture);
                data["mz"] = markedLocal.z.ToString("F2", CultureInfo.InvariantCulture);
            }

            data["tseq"] = StateCodec.FormatInt(_targetChangeSeq);
            data["fsts"] = _fireShortStatus ?? "READY";
            data["fseq"] = StateCodec.FormatInt(_fireStatusSeq);
            data["lsts"] = _leftShortStatus ?? "OK";
            data["lseq"] = StateCodec.FormatInt(_leftStatusSeq);
        }

        public void ApplyState(Dictionary<string, string> data)
        {
            if (data == null) return;
            _switchOn = StateCodec.GetBool(data, "on", _switchOn);
            _weaponsArmed = StateCodec.GetBool(data, "arm", _weaponsArmed);
            if (!IsRunning) _weaponsArmed = false;

            int lp = StateCodec.GetInt(data, "lp", (int)_leftPage);
            if (lp >= 0 && lp <= 2) _leftPage = (LeftMfdPage)lp;

            int rp = StateCodec.GetInt(data, "rp", (int)_rightPage);
            if (rp >= 0 && rp <= 2) _rightPage = (RightMfdPage)rp;

            int bf = StateCodec.GetInt(data, "bf", (int)_bioFilter);
            if (bf >= 0 && bf <= 2) _bioFilter = (BioThreatFilter)bf;

            if (data.ContainsKey("cidx") || data.ContainsKey("cobj"))
            {
                int incomingCidx = StateCodec.GetInt(data, "cidx", -1);
                uint incomingCobj = StateCodec.GetUInt(data, "cobj", 0u);
                if (incomingCidx < 0 && incomingCobj == 0u)
                {
                    _selectedCannonIndex = -1;
                    _selectedCannonObjectIndex = 0u;
                }
                else
                {
                    _selectedCannonIndex = incomingCidx;
                    _selectedCannonObjectIndex = incomingCobj;
                    List<CationCannonNode> cannons = CationCannonNode.GetActiveCannonsSnapshot();
                    if (cannons.Count > 0)
                    {
                        ResolveSelectedCannonIndex(cannons);
                    }
                }
            }

            uint incomingRadarObj = StateCodec.GetUInt(data, "rad", 0u);
            if (incomingRadarObj > 0u)
            {
                _linkedRadarObjectIndex = incomingRadarObj;
                List<PhasedArrayRadarNode> radars = PhasedArrayRadarNode.GetActiveRadarsSnapshot();
                for (int i = 0; i < radars.Count; i++)
                {
                    if (radars[i] != null && radars[i].IsPlaced
                        && MachineStateRegistry.GetBlockObjectIndex(radars[i].transform) == incomingRadarObj)
                    {
                        _linkedRadar = radars[i];
                        break;
                    }
                }
            }

            if (data.ContainsKey("tmode"))
            {
                int tmode = StateCodec.GetInt(data, "tmode", 0);
                if (tmode == 1)
                {
                    _hasSelectedEntity = true;
                    _selectedEntityIndex = StateCodec.GetUInt(data, "teid", 0u);
                    _selectedEntityName = StateCodec.GetString(data, "tname", string.Empty);
                    _hasMarkedWorldPos = false;
                    _markedCoordLabel = string.Empty;
                }
                else if (tmode == 2)
                {
                    _hasSelectedEntity = false;
                    _selectedEntityIndex = 0u;
                    _selectedEntityName = string.Empty;
                    _hasMarkedWorldPos = true;
                    Vector3 markedLocal = new Vector3(
                        StateCodec.GetFloat(data, "mx", 0f),
                        StateCodec.GetFloat(data, "my", 0f),
                        StateCodec.GetFloat(data, "mz", 0f));
                    _markedWorldPos = RaftGameFacade.RaftLocalToWorld(markedLocal);
                    RefreshMarkedCoordLabel();
                }
                else
                {
                    _hasSelectedEntity = false;
                    _selectedEntityIndex = 0u;
                    _selectedEntityName = string.Empty;
                    _hasMarkedWorldPos = false;
                    _markedCoordLabel = string.Empty;
                }
            }

            int incomingTargetSeq = StateCodec.GetInt(data, "tseq", _targetChangeSeq);
            if (incomingTargetSeq != _targetChangeSeq)
            {
                _targetChangeSeq = incomingTargetSeq;
                if (!RaftGameFacade.IsHost && (_hasSelectedEntity || _hasMarkedWorldPos))
                {
                    _trackballTargetEuler += new Vector3(38f, 0f, -45f);
                }
            }

            int incomingFireSeq = StateCodec.GetInt(data, "fseq", _fireStatusSeq);
            string incomingFireStatus = StateCodec.GetString(data, "fsts", _fireShortStatus);
            if (incomingFireSeq != _fireStatusSeq)
            {
                _fireStatusSeq = incomingFireSeq;
                _fireShortStatus = string.IsNullOrEmpty(incomingFireStatus)
                    ? (_weaponsArmed ? "ARMED" : "READY")
                    : incomingFireStatus;
                _fireStatusTimer = (_fireShortStatus == "READY" || _fireShortStatus == "ARMED") ? 0f : 3.5f;
            }
            else if (!string.IsNullOrEmpty(incomingFireStatus) && _fireStatusTimer <= 0f)
            {
                _fireShortStatus = incomingFireStatus;
            }

            int incomingLeftSeq = StateCodec.GetInt(data, "lseq", _leftStatusSeq);
            string incomingLeftStatus = StateCodec.GetString(data, "lsts", _leftShortStatus);
            if (incomingLeftSeq != _leftStatusSeq)
            {
                _leftStatusSeq = incomingLeftSeq;
                _leftShortStatus = string.IsNullOrEmpty(incomingLeftStatus) ? "OK" : incomingLeftStatus;
                _leftStatusTimer = (_leftShortStatus == "OK") ? 0f : 3.5f;
                if (!RaftGameFacade.IsHost && _leftShortStatus == "SCANNED")
                {
                    EnsureLinkedRadar();
                    if (_linkedRadar != null && _linkedRadar.IsRunning)
                    {
                        _linkedRadar.ForceRefreshScans();
                    }
                }
            }
            else if (!string.IsNullOrEmpty(incomingLeftStatus) && _leftStatusTimer <= 0f)
            {
                _leftShortStatus = incomingLeftStatus;
            }

            if (_isPlaced)
            {
                RedrawMainScopeTexture();
                RedrawLeftNavTexture();
                RedrawRightFireTexture();
                UpdateVisuals(0f);
                SyncArmedAudio(false);
            }
        }

        public bool ExecuteHostCommand(string command, Dictionary<string, string> args, out string feedback)
        {
            feedback = string.Empty;
            if (command == "toggle")
            {
                _switchOn = !_switchOn;
                if (!_switchOn) _weaponsArmed = false;
                PowerGridManager.RecalculatePowerGrid(0f);
                SyncArmedAudio(false);
                if (_isPlaced)
                {
                    RedrawAllScreensNow();
                    UpdateVisuals(0f);
                }
                feedback = _switchOn
                    ? LocalizationStore.Get("term.cmd.power_on", "相控阵雷达终端已开机")
                    : LocalizationStore.Get("term.cmd.power_off", "相控阵雷达终端已关机");
                return true;
            }
            if (command == "toggle_arm")
            {
                if (!IsRunning)
                {
                    _weaponsArmed = false;
                    SyncArmedAudio(false);
                    if (_isPlaced)
                    {
                        RedrawAllScreensNow();
                        UpdateVisuals(0f);
                    }
                    feedback = LocalizationStore.Get("term.cmd.arm_offline", "终端未运行，无法解除武器保险");
                    return true;
                }
                _weaponsArmed = !_weaponsArmed;
                SetFireShortStatus(_weaponsArmed ? "ARMED" : "SAFE");
                SyncArmedAudio(false);
                if (_isPlaced)
                {
                    RedrawAllScreensNow();
                    UpdateVisuals(0f);
                }
                feedback = _weaponsArmed
                    ? LocalizationStore.Get("term.cmd.arm_on", "武器保险护罩已掀开：阳离子炮火控已解除保险！")
                    : LocalizationStore.Get("term.cmd.arm_off", "武器保险护罩已盖下：火控已上锁");
                return true;
            }

            if (!IsRunning)
            {
                return false;
            }

            if (command == "set_left_page" && args != null)
            {
                int page = Mathf.Clamp(StateCodec.GetInt(args, "page", (int)_leftPage), 0, 2);
                _leftPage = (LeftMfdPage)page;
                if (_isPlaced)
                {
                    RedrawLeftNavTexture();
                    UpdateVisuals(0f);
                }
                feedback = GetLeftPageFeedback(_leftPage);
                return true;
            }

            if (command == "cycle_left_page")
            {
                int dir = StateCodec.GetInt(args, "dir", 1);
                if (dir != 1 && dir != 2) dir = 1;
                _leftPage = (LeftMfdPage)(((int)_leftPage + dir) % 3);
                if (_isPlaced)
                {
                    RedrawLeftNavTexture();
                    UpdateVisuals(0f);
                }
                feedback = GetLeftPageFeedback(_leftPage);
                return true;
            }

            if (command == "set_right_page" && args != null)
            {
                int page = Mathf.Clamp(StateCodec.GetInt(args, "page", (int)_rightPage), 0, 2);
                _rightPage = (RightMfdPage)page;
                if (_isPlaced)
                {
                    RedrawRightFireTexture();
                    UpdateVisuals(0f);
                }
                feedback = GetRightPageFeedback(_rightPage);
                return true;
            }

            if (command == "cycle_bio_filter")
            {
                _bioFilter = (BioThreatFilter)(((int)_bioFilter + 1) % 3);
                if (_isPlaced)
                {
                    RedrawRightFireTexture();
                    UpdateVisuals(0f);
                }
                feedback = LocalizationStore.Format("ctrl.fb.bio_filter_changed", "生物目标过滤已切换为: {0}", GetBioFilterCnName());
                return true;
            }

            if (command == "next_radar")
            {
                EnsureLinkedRadar();
                List<PhasedArrayRadarNode> list = PhasedArrayRadarNode.GetActiveRadarsSnapshot();
                if (list.Count == 0)
                {
                    feedback = LocalizationStore.Get("ctrl.fb.no_radar_deployed", "木筏上尚未部署任何相控阵雷达");
                    return false;
                }
                int idx = _linkedRadar != null ? list.IndexOf(_linkedRadar) : -1;
                _linkedRadar = list[(idx + 1) % list.Count];
                _linkedRadarObjectIndex = MachineStateRegistry.GetBlockObjectIndex(_linkedRadar.transform);
                if (_linkedRadar.IsRunning) _linkedRadar.ForceRefreshScans();
                if (_isPlaced)
                {
                    RedrawAllScreensNow();
                    UpdateVisuals(0f);
                }
                feedback = LocalizationStore.Format("ctrl.fb.radar_switched", "已切换至相控阵雷达 #{0}/{1}", list.IndexOf(_linkedRadar) + 1, list.Count);
                return true;
            }

            if (command == "radar_rescan")
            {
                EnsureLinkedRadar();
                if (_linkedRadar == null || !_linkedRadar.IsRunning)
                {
                    feedback = LocalizationStore.Get("ctrl.fb.radar_offline_scan", "相控阵雷达离线，无法扫描");
                    return false;
                }
                _linkedRadar.ForceRefreshScans();
                SetLeftShortStatus("SCANNED");
                if (_isPlaced)
                {
                    RedrawAllScreensNow();
                    UpdateVisuals(0f);
                }
                feedback = LocalizationStore.Get("ctrl.fb.radar_rescanned", "已强制刷新相控阵雷达岛屿与生物目标扫描");
                return true;
            }

            if (command == "cycle_cannon")
            {
                List<CationCannonNode> cannons = CationCannonNode.GetActiveCannonsSnapshot();
                if (cannons.Count == 0)
                {
                    _selectedCannonIndex = -1;
                    _selectedCannonObjectIndex = 0u;
                    feedback = LocalizationStore.Get("ctrl.fb.no_cannon_deployed", "木筏上尚未部署舰载阳离子炮");
                    return true;
                }
                int cur = ResolveSelectedCannonIndex(cannons);
                int next = cur + 1;
                if (next >= cannons.Count)
                {
                    _selectedCannonIndex = -1;
                    _selectedCannonObjectIndex = 0u;
                }
                else
                {
                    _selectedCannonIndex = next;
                    _selectedCannonObjectIndex = MachineStateRegistry.GetBlockObjectIndex(cannons[next].transform);
                }
                SyncCannonTrackingTargets();
                if (_isPlaced)
                {
                    RedrawRightFireTexture();
                    UpdateVisuals(0f);
                }
                feedback = _selectedCannonIndex < 0
                    ? LocalizationStore.Get("ctrl.fb.cannon_auto", "炮塔分配：自动选择就绪阳离子炮")
                    : LocalizationStore.Format("ctrl.fb.cannon_select", "炮塔分配：指定阳离子炮 #{0}", _selectedCannonIndex + 1);
                return true;
            }

            if (command == "select_cannon" && args != null)
            {
                List<CationCannonNode> cannons = CationCannonNode.GetActiveCannonsSnapshot();
                if (cannons.Count == 0)
                {
                    _selectedCannonIndex = -1;
                    _selectedCannonObjectIndex = 0u;
                    feedback = LocalizationStore.Get("ctrl.fb.no_cannon_deployed", "木筏上尚未部署舰载阳离子炮");
                    return true;
                }

                int reqIdx = StateCodec.GetInt(args, "idx", -1);
                uint reqObj = StateCodec.GetUInt(args, "cobj", 0u);
                int matchedIdx = -1;
                if (reqObj > 0u)
                {
                    for (int i = 0; i < cannons.Count; i++)
                    {
                        if (cannons[i] != null && MachineStateRegistry.GetBlockObjectIndex(cannons[i].transform) == reqObj)
                        {
                            matchedIdx = i;
                            break;
                        }
                    }
                }
                if (matchedIdx < 0 && reqIdx >= 0 && reqIdx < cannons.Count)
                {
                    matchedIdx = reqIdx;
                }

                if (matchedIdx >= 0)
                {
                    _selectedCannonIndex = matchedIdx;
                    _selectedCannonObjectIndex = MachineStateRegistry.GetBlockObjectIndex(cannons[matchedIdx].transform);
                }
                else
                {
                    _selectedCannonIndex = -1;
                    _selectedCannonObjectIndex = 0u;
                }

                SyncCannonTrackingTargets();

                bool togglePower = StateCodec.GetBool(args, "toggle", false);
                if (togglePower && _selectedCannonIndex >= 0 && _selectedCannonIndex < cannons.Count && cannons[_selectedCannonIndex] != null)
                {
                    CationCannonNode chosen = cannons[_selectedCannonIndex];
                    string cfb;
                    IndustrialNetworkSync.RequestMachineCommand(chosen, "toggle", null, out cfb);
                    SetFireShortStatus(chosen.IsSwitchOn ? "GUN ON" : "GUN OFF");
                    feedback = LocalizationStore.Format(
                        "ctrl.fb.cannon_remote_fb",
                        "阳离子炮 #{0}: {1}",
                        _selectedCannonIndex + 1,
                        !string.IsNullOrEmpty(cfb) ? cfb : LocalizationStore.Get("ctrl.fb.cannon_pwr_switched", "电源已切换"));
                }
                else if (_selectedCannonIndex >= 0 && _selectedCannonIndex < cannons.Count && cannons[_selectedCannonIndex] != null)
                {
                    feedback = LocalizationStore.Format(
                        "ctrl.fb.cannon_fire_assign",
                        "火控指定阳离子炮 #{0} ({1})",
                        _selectedCannonIndex + 1, cannons[_selectedCannonIndex].GetCompactStatusText());
                }
                else
                {
                    feedback = LocalizationStore.Get("ctrl.fb.cannon_auto", "炮塔分配：自动选择就绪阳离子炮");
                }

                if (_isPlaced)
                {
                    RedrawRightFireTexture();
                    UpdateVisuals(0f);
                }
                return true;
            }

            if (command == "select_entity" && args != null)
            {
                uint eid = StateCodec.GetUInt(args, "eid", 0u);
                if (eid == 0u)
                {
                    return false;
                }
                string name = StateCodec.GetString(args, "name", string.Empty);
                float tbx = StateCodec.GetFloat(args, "tbx", 38f);
                float tbz = StateCodec.GetFloat(args, "tbz", -45f);

                _hasSelectedEntity = true;
                _selectedEntityIndex = eid;
                _selectedEntityName = name;
                _hasMarkedWorldPos = false;
                _markedCoordLabel = string.Empty;
                _targetChangeSeq++;
                _trackballTargetEuler += new Vector3(tbx, 0f, tbz);

                SyncCannonTrackingTargets();
                SetFireShortStatus("LOCKED");
                if (_isPlaced)
                {
                    RedrawMainScopeTexture();
                    RedrawRightFireTexture();
                    UpdateVisuals(0f);
                }
                feedback = LocalizationStore.Format("ctrl.target.bio", "生物: {0}", _selectedEntityName);
                return true;
            }

            if (command == "select_pos" && args != null)
            {
                Vector3 markedLocal = new Vector3(
                    StateCodec.GetFloat(args, "lx", 0f),
                    StateCodec.GetFloat(args, "ly", 0f),
                    StateCodec.GetFloat(args, "lz", 0f));
                float tbx = StateCodec.GetFloat(args, "tbx", 38f);
                float tbz = StateCodec.GetFloat(args, "tbz", -45f);

                _hasMarkedWorldPos = true;
                _markedWorldPos = RaftGameFacade.RaftLocalToWorld(markedLocal);
                _hasSelectedEntity = false;
                _selectedEntityIndex = 0u;
                _selectedEntityName = string.Empty;
                RefreshMarkedCoordLabel();
                _targetChangeSeq++;
                _trackballTargetEuler += new Vector3(tbx, 0f, tbz);

                SyncCannonTrackingTargets();
                SetFireShortStatus("MARKED");
                if (_isPlaced)
                {
                    RedrawMainScopeTexture();
                    RedrawRightFireTexture();
                    UpdateVisuals(0f);
                }
                feedback = LocalizationStore.Format("ctrl.fb.ppi_coord_marked", "PPI 屏已标记定点炮击坐标: {0}", _markedCoordLabel);
                return true;
            }

            if (command == "clear_target")
            {
                _hasSelectedEntity = false;
                _selectedEntityIndex = 0u;
                _selectedEntityName = string.Empty;
                _hasMarkedWorldPos = false;
                _markedCoordLabel = string.Empty;
                _targetChangeSeq++;

                SyncCannonTrackingTargets();
                SetFireShortStatus("CLEARED");
                if (_isPlaced)
                {
                    RedrawMainScopeTexture();
                    RedrawRightFireTexture();
                    UpdateVisuals(0f);
                }
                feedback = LocalizationStore.Get("ctrl.fb.lock_cleared", "已清除当前火控锁定与标记坐标");
                return true;
            }

            if (command == "fleet_breaker_reset")
            {
                feedback = ExecuteFleetBreakerResetHost();
                if (_isPlaced)
                {
                    RedrawLeftNavTexture();
                    UpdateVisuals(0f);
                }
                return true;
            }

            if (command == "fleet_lights_toggle")
            {
                feedback = ExecuteFleetLightsToggleHost();
                if (_isPlaced)
                {
                    RedrawLeftNavTexture();
                    UpdateVisuals(0f);
                }
                return true;
            }

            if (command == "fleet_engines_toggle")
            {
                feedback = ExecuteFleetEnginesToggleHost();
                if (_isPlaced)
                {
                    RedrawLeftNavTexture();
                    UpdateVisuals(0f);
                }
                return true;
            }

            if (command == "fleet_engines_reverse")
            {
                feedback = ExecuteFleetEnginesReverseHost();
                if (_isPlaced)
                {
                    RedrawLeftNavTexture();
                    UpdateVisuals(0f);
                }
                return true;
            }

            if (command == "cannon_power_toggle")
            {
                bool forceAll = StateCodec.GetBool(args, "all", false);
                feedback = ExecuteCannonPowerToggleHost(forceAll);
                if (_isPlaced)
                {
                    RedrawRightFireTexture();
                    UpdateVisuals(0f);
                }
                return true;
            }

            if (command == "fire")
            {
                bool salvoAll = StateCodec.GetBool(args, "salvo", false);
                feedback = ExecuteFireCommandHost(salvoAll);
                if (_isPlaced)
                {
                    RedrawRightFireTexture();
                    UpdateVisuals(0f);
                }
                return true;
            }

            return false;
        }

        private static string GetLeftPageFeedback(LeftMfdPage page)
        {
            if (page == LeftMfdPage.Nav) return LocalizationStore.Get("ctrl.fb.left_nav", "左屏已切换至: 导航与频率");
            if (page == LeftMfdPage.Grid) return LocalizationStore.Get("ctrl.fb.left_grid", "左屏已切换至: 全船电网总控");
            return LocalizationStore.Get("ctrl.fb.left_ship", "左屏已切换至: 推进与工业产线");
        }

        private static string GetRightPageFeedback(RightMfdPage page)
        {
            if (page == RightMfdPage.Fire) return LocalizationStore.Get("ctrl.fb.right_fire", "右屏已切换至: 综合火控总览");
            if (page == RightMfdPage.BioList) return LocalizationStore.Get("ctrl.fb.right_bio", "右屏已切换至: 500m 生物威胁表");
            return LocalizationStore.Get("ctrl.fb.right_guns", "右屏已切换至: 阳离子炮电源战备");
        }

        // =========================================================================
        // 物理军用控件交互逻辑（22 组实体键 + 主 PPI 屏幕直点）
        // =========================================================================

        public string GetStatusLabel()
        {
            if (_isGridTripped)
            {
                return LocalizationStore.Get("term.status.tripped",
                    "相控阵雷达终端 [⚡ 电网跳闸] | 请前往发电机/储电模块/甲板电缆合闸（左侧绿键可开关本机）");
            }
            if (!_switchOn)
            {
                return LocalizationStore.Get("term.status.off",
                    "相控阵雷达终端 [已关机] | 对准左侧绿色电源键按 E 开机");
            }
            if (!_isPowered)
            {
                return LocalizationStore.Format("term.status.no_power",
                    "相控阵雷达终端 [电力不足 需 {0:0}W]", RatedPowerW);
            }

            EnsureLinkedRadar();
            if (_linkedRadar == null)
            {
                return LocalizationStore.Get("term.status.no_radar",
                    "相控阵雷达终端 [在线 40W | 未检测到雷达] | 请在甲板建造【相控阵雷达】并通电");
            }
            if (!_linkedRadar.IsRunning)
            {
                return LocalizationStore.Get("term.status.radar_offline",
                    "相控阵雷达终端 [在线 40W | 雷达离线] | 按主屏右下橙键远程开启雷达");
            }
            return LocalizationStore.Format("term.status.online",
                "CIC 战术雷达终端 [频率 #{0} | 岛屿 {1} | 生物 {2}] | 请直接瞄准按钮/旋钮/雷达屏按 E 操控",
                _linkedRadar.GetFrequencyString(), _linkedRadar.IslandContacts.Count, _linkedRadar.BioContacts.Count);
        }


        // =========================================================================
        // 帧更新：驱动实体动画与三联屏实时重绘
        // =========================================================================

        private void Update()
        {
            if (!_isPlaced)
            {
                return;
            }

            float dt = Time.deltaTime;
            if (_fireStatusTimer > 0f)
            {
                _fireStatusTimer -= dt;
                if (_fireStatusTimer <= 0f)
                {
                    _fireShortStatus = _weaponsArmed ? "ARMED" : "READY";
                }
            }
            if (_leftStatusTimer > 0f)
            {
                _leftStatusTimer -= dt;
                if (_leftStatusTimer <= 0f)
                {
                    _leftShortStatus = "OK";
                }
            }

            EnsureLinkedRadar();
            UpdateVisuals(dt);

            // 仅在玩家位于 22m 内时实时刷屏，兼顾极致沉浸感与零帧率负担
            Camera cam = Helper.MainCamera;
            bool playerNear = cam == null || (cam.transform.position - transform.position).sqrMagnitude <= 484f;
            if (!playerNear)
            {
                return;
            }

            _screenRedrawTimer += dt;
            if (_screenRedrawTimer >= 0.09f)
            {
                _screenRedrawTimer = 0f;
                RedrawMainScopeTexture();
            }

            _auxRedrawTimer += dt;
            if (_auxRedrawTimer >= 0.25f)
            {
                _auxRedrawTimer = 0f;
                RedrawLeftNavTexture();
                RedrawRightFireTexture();
            }
        }

        private void RedrawAllScreensNow()
        {
            RedrawMainScopeTexture();
            RedrawLeftNavTexture();
            RedrawRightFireTexture();
        }

        private void UpdateVisuals(float dt)
        {
            bool radarOnline = IsDataLinkActive;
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
                ApplyMatGlow(_statusLedMat, baseCol, emisCol);
            }

            if (_rackLedsMat != null)
            {
                ApplyMatGlow(_rackLedsMat,
                    IsRunning ? new Color(0.14f, 0.88f, 0.96f, 1f) : new Color(0.10f, 0.12f, 0.14f, 1f),
                    IsRunning ? new Color(0.10f, 0.72f, 0.92f, 1f) * pulse : Color.black);
            }

            // 2. 三块显示屏材质亮度（由离屏动态纹理提供全部像素内容）
            Color scrCol = IsRunning ? Color.white : new Color(0.10f, 0.12f, 0.14f, 1f);
            Color scrEmis = IsRunning ? new Color(0.88f, 0.94f, 0.96f, 1f) : Color.black;
            ApplyMatGlow(_mainScreenMat, scrCol, scrEmis);
            ApplyMatGlow(_leftScreenMat, scrCol, scrEmis);
            ApplyMatGlow(_rightScreenMat, scrCol, scrEmis);

            // 3. 物理控件机械动画 + 背光状态灯
            if (_controlRigs == null) return;

            // Unity 左手系绕 LocalAxis=(-1,0,0) 正角旋转：前端 (+Z) 向上抬起并向后 (-Z) 翻开，露出下方金属拨杆！
            float targetArmDeg = _weaponsArmed ? 98f : 0f;
            _armGuardAngleDeg = dt > 0f ? Mathf.MoveTowards(_armGuardAngleDeg, targetArmDeg, 380f * dt) : targetArmDeg;
            float targetToggleDeg = _weaponsArmed ? 24f : -32f;
            _armToggleAngleDeg = dt > 0f ? Mathf.MoveTowards(_armToggleAngleDeg, targetToggleDeg, 420f * dt) : targetToggleDeg;

            int[] freq = _linkedRadar != null ? _linkedRadar.GetFrequencyCopy() : new int[4];
            for (int d = 0; d < 4; d++)
            {
                float targetDial = freq[d] * 36f;
                _dialAngleDeg[d] = dt > 0f ? Mathf.LerpAngle(_dialAngleDeg[d], targetDial, Mathf.Clamp01(dt * 12f)) : targetDial;
            }

            _trackballEuler = dt > 0f ? Vector3.Lerp(_trackballEuler, _trackballTargetEuler, Mathf.Clamp01(dt * 8f)) : _trackballTargetEuler;

            foreach (KeyValuePair<string, ControlRigRuntime> kv in _controlRigs)
            {
                ControlRigRuntime rig = kv.Value;
                if (rig.Pivot == null) continue;

                if (rig.PressAnim > 0f && dt > 0f)
                {
                    rig.PressAnim = Mathf.Max(0f, rig.PressAnim - dt * 5.5f);
                }

                if (rig.ControlId == "ArmGuard")
                {
                    rig.Pivot.localRotation = rig.BaseLocalRot * Quaternion.AngleAxis(_armGuardAngleDeg, rig.LocalAxis);
                }
                else if (rig.ControlId == "ArmToggleLever")
                {
                    rig.Pivot.localRotation = rig.BaseLocalRot * Quaternion.AngleAxis(_armToggleAngleDeg, rig.LocalAxis);
                }
                else if (rig.ControlId.StartsWith("FreqDial_"))
                {
                    int d = rig.ControlId[rig.ControlId.Length - 1] - '0';
                    rig.Pivot.localRotation = rig.BaseLocalRot * Quaternion.AngleAxis(_dialAngleDeg[d], rig.LocalAxis);
                }
                else if (rig.ControlId == "Trackball")
                {
                    rig.Pivot.localRotation = rig.BaseLocalRot * Quaternion.Euler(_trackballEuler);
                }
                else
                {
                    // 普通按钮：沿轴向按压 0.013m 并弹簧回弹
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
                ApplyMatGlow(rig.Mat, new Color(0.14f, 0.16f, 0.19f, 1f), Color.black);
                return;
            }

            if (id == "TermPower")
            {
                if (_isGridTripped)
                {
                    float fl = Mathf.PingPong(Time.time * 6f, 1f) > 0.5f ? 1f : 0.1f;
                    ApplyMatGlow(rig.Mat, new Color(1.0f, 0.22f, 0.10f, 1f), new Color(1.0f, 0.18f, 0.06f, 1f) * fl);
                }
                else if (IsRunning)
                {
                    ApplyMatGlow(rig.Mat, new Color(0.18f, 0.88f, 0.46f, 1f), new Color(0.14f, 0.76f, 0.36f, 1f));
                }
                else
                {
                    ApplyMatGlow(rig.Mat, new Color(0.42f, 0.16f, 0.14f, 1f), new Color(0.24f, 0.06f, 0.05f, 1f));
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
                    ApplyMatGlow(rig.Mat, new Color(0.32f, 0.98f, 1.0f, 1f), new Color(0.24f, 0.94f, 1.0f, 1f) * 1.35f);
                }
                else
                {
                    ApplyMatGlow(rig.Mat, new Color(0.14f, 0.32f, 0.42f, 1f), new Color(0.05f, 0.18f, 0.26f, 1f));
                }
                return;
            }

            if (id == "LeftPageNav" || id == "LeftPageGrid" || id == "LeftPageShip")
            {
                bool active = (id == "LeftPageNav" && _leftPage == LeftMfdPage.Nav)
                    || (id == "LeftPageGrid" && _leftPage == LeftMfdPage.Grid)
                    || (id == "LeftPageShip" && _leftPage == LeftMfdPage.Ship);
                ApplyMatGlow(rig.Mat,
                    active ? new Color(0.32f, 0.98f, 1.0f, 1f) : new Color(0.14f, 0.30f, 0.42f, 1f),
                    active ? new Color(0.24f, 0.94f, 1.0f, 1f) * 1.35f : new Color(0.05f, 0.16f, 0.24f, 1f));
                return;
            }

            if (id == "RightPageFire" || id == "RightPageBio" || id == "RightPageGuns")
            {
                bool active = (id == "RightPageFire" && _rightPage == RightMfdPage.Fire)
                    || (id == "RightPageBio" && _rightPage == RightMfdPage.BioList)
                    || (id == "RightPageGuns" && _rightPage == RightMfdPage.GunBay);
                ApplyMatGlow(rig.Mat,
                    active ? new Color(1.0f, 0.72f, 0.28f, 1f) : new Color(0.42f, 0.24f, 0.12f, 1f),
                    active ? new Color(1.0f, 0.58f, 0.14f, 1f) * 1.35f : new Color(0.22f, 0.10f, 0.04f, 1f));
                return;
            }

            if (id == "RemoteRadarPower")
            {
                bool rOn = _linkedRadar != null && _linkedRadar.IsRunning;
                ApplyMatGlow(rig.Mat,
                    rOn ? new Color(0.20f, 0.92f, 0.72f, 1f) : new Color(0.86f, 0.50f, 0.12f, 1f),
                    rOn ? new Color(0.14f, 0.78f, 0.58f, 1f) : new Color(0.45f, 0.24f, 0.04f, 1f));
                return;
            }

            if (id == "FireSingle" || id == "FireSalvo")
            {
                bool hot = _weaponsArmed && radarOnline && (_hasSelectedEntity || _hasMarkedWorldPos);
                if (hot)
                {
                    float flash = 0.78f + 0.22f * Mathf.Sin(Time.time * 6.5f);
                    Color c = id == "FireSalvo" ? new Color(1.0f, 0.20f, 0.12f, 1f) : new Color(1.0f, 0.56f, 0.14f, 1f);
                    ApplyMatGlow(rig.Mat, c, c * (1.35f * flash));
                }
                else if (_weaponsArmed)
                {
                    Color c = id == "FireSalvo" ? new Color(0.82f, 0.20f, 0.14f, 1f) : new Color(0.82f, 0.48f, 0.16f, 1f);
                    ApplyMatGlow(rig.Mat, c, c * 0.55f);
                }
                else
                {
                    ApplyMatGlow(rig.Mat, new Color(0.26f, 0.18f, 0.16f, 1f), new Color(0.08f, 0.04f, 0.03f, 1f));
                }
                return;
            }

            // 其余功能键保持清晰柔和背光
            if (id.StartsWith("Freq") || id == "RangeCycle" || id == "RescanTerrain" || id == "TargetPrev" || id == "TargetNext")
            {
                ApplyMatGlow(rig.Mat, new Color(0.20f, 0.62f, 0.78f, 1f), new Color(0.08f, 0.36f, 0.48f, 1f));
            }
            else
            {
                ApplyMatGlow(rig.Mat, new Color(0.84f, 0.52f, 0.16f, 1f), new Color(0.42f, 0.24f, 0.06f, 1f));
            }
        }

        private static void ApplyMatGlow(Material mat, Color baseCol, Color emisCol)
        {
            if (mat == null) return;
            if (mat.HasProperty("_Color")) mat.color = baseCol;
            if (mat.HasProperty("_EmissionColor"))
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", emisCol);
            }
        }

        // =========================================================================
        // 机身底座 IRaycastable：不在玩家 2D UI 层弹出额外文字，所有状态直接呈现在 3D 终端屏上
        // =========================================================================

        public void OnIsRayed()
        {
        }

        public void OnRayEnter()
        {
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
        }
    }
}
