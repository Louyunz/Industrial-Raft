using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using IndustrialRaft.Client.Presenters;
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
    public partial class RadarTerminalNode : MonoBehaviour, IRaycastable, IStatefulMachine, IWrenchInteractable, IPowerConsumerNode
    {
        public PowerEndpointKind PowerKind { get { return PowerEndpointKind.RadarTerminal; } }
        public bool IsPowerNodePlaced { get { return IsPlaced; } }
        public Transform PowerNodeTransform { get { return transform; } }
        public bool CanResetPowerBreaker { get { return false; } }
        public bool HasDualPowerLeads { get { return true; } }
        public float CurrentPowerGridDemandW { get { return IsDemandingPower ? RatedPowerW : 0f; } }
        public void SetGridPowerState(bool powered, bool tripped) { SetGridState(powered, tripped); }
        public Vector3 GetPowerWorldCenter() { return transform.TransformPoint(new Vector3(0.68f, 0.24f, 0.48f)); }
        public Vector3 GetPowerCableBaseWorldPosition() { return GetCableBaseWorldPosition(); }
        public void GetPowerTerminalPositions(Vector3 towardWorldPoint, out Vector3 posRed, out Vector3 posBlue, out Vector3 posJunction, out Vector3 exitDir)
        {
            Transform t = transform;
            posRed = t.TransformPoint(new Vector3(0.555f, 0.26f, 0.51f));
            posBlue = t.TransformPoint(new Vector3(0.805f, 0.26f, 0.51f));
            posJunction = t.TransformPoint(new Vector3(0.68f, 0.21f, 0.64f));
            exitDir = (t.forward - t.up * 0.18f).normalized;
        }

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

        private static readonly List<RadarTerminalNode> ActiveTerminals = new List<RadarTerminalNode>();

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

        internal enum LeftMfdPage
        {
            Nav = 0,
            Grid = 1,
            Ship = 2
        }

        internal enum RightMfdPage
        {
            Fire = 0,
            BioList = 1,
            GunBay = 2
        }

        internal enum BioThreatFilter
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

        private bool _hasSelectedEntity;
        private uint _selectedEntityIndex;
        private string _selectedEntityName = string.Empty;
        private bool _hasSelectedShip;
        private ushort _selectedShipId;
        private string _selectedShipName = string.Empty;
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

        // 客户端表现组件（ServerOnly 下保持为 null，零 MFD 光栅化与动画开销）
        private RadarTerminalMfdPresenter _mfdPresenter;

        internal PhasedArrayRadarNode LinkedRadar { get { return _linkedRadar; } }
        internal bool HasSelectedEntity { get { return _hasSelectedEntity; } }
        internal uint SelectedEntityIndex { get { return _selectedEntityIndex; } }
        internal bool HasSelectedShip { get { return _hasSelectedShip; } }
        internal ushort SelectedShipId { get { return _selectedShipId; } }
        internal string SelectedShipName { get { return _selectedShipName; } }
        internal bool HasMarkedWorldPos { get { return _hasMarkedWorldPos; } }

        internal List<CationCannonNode> GetShipCannonsSnapshot()
        {
            return CationCannonNode.GetActiveCannonsSnapshot(RaftGameFacade.GetShipId(transform));
        }
        internal Vector3 MarkedWorldPos { get { return _markedWorldPos; } }
        internal int SelectedCannonIndex { get { return _selectedCannonIndex; } }
        internal LeftMfdPage CurrentLeftPage { get { return _leftPage; } }
        internal RightMfdPage CurrentRightPage { get { return _rightPage; } }
        internal BioThreatFilter CurrentBioFilter { get { return _bioFilter; } }
        internal string FireShortStatus { get { return _fireShortStatus; } }
        internal string LeftShortStatus { get { return _leftShortStatus; } }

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

            EnsureInteractLayers();
            EnsureLinkedRadar();

            if (!ActiveTerminals.Contains(this))
            {
                ActiveTerminals.Add(this);
            }

            PowerGridManager.RegisterNode(this);
            MachineStateRegistry.Register(this);

            if (RuntimeServices.HasClient)
            {
                _mfdPresenter = gameObject.GetComponent<RadarTerminalMfdPresenter>();
                if (_mfdPresenter == null)
                {
                    _mfdPresenter = gameObject.AddComponent<RadarTerminalMfdPresenter>();
                }
                _mfdPresenter.Bind(this);
            }

            SyncArmedAudio(true);

            ModLog.Info("[IndustrialRaft] Military CIC RadarTerminal placed (diegetic controls active).");
        }

        private void OnDestroy()
        {
            RuntimeServices.Audio.ReleaseMachineAudio(this);
            ActiveTerminals.Remove(this);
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

        private void PlayControlAudio(string ctrlId, bool accepted)
        {
            RuntimeServices.Audio.PlayRadarControlClick(this, ctrlId, accepted, IsRunning);
        }

        private void SyncArmedAudio(bool immediateOnLoad)
        {
            RuntimeServices.Audio.SyncRadarArmedAudio(this, _weaponsArmed, IsRunning, immediateOnLoad);
        }

        private void EnsureLinkedRadar()
        {
            ushort myShipId = RaftGameFacade.GetShipId(transform);
            if (_linkedRadar != null && (!_linkedRadar.IsPlaced || RaftGameFacade.GetShipId(_linkedRadar.transform) != myShipId))
            {
                _linkedRadar = null;
                _linkedRadarObjectIndex = 0u;
            }
            if (_linkedRadar != null)
            {
                if (_linkedRadarObjectIndex == 0u)
                {
                    _linkedRadarObjectIndex = MachineStateRegistry.GetBlockObjectIndex(_linkedRadar.transform);
                }
                return;
            }
            if (_linkedRadarObjectIndex > 0u)
            {
                List<PhasedArrayRadarNode> radars = PhasedArrayRadarNode.GetActiveRadarsSnapshot(myShipId);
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
            _linkedRadar = PhasedArrayRadarNode.FindPreferredRadar(transform.position, myShipId);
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
            _markedCoordLabel = string.Format("{0:0}m", flatDist);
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

        // =========================================================================
        // IStatefulMachine 实现
        // =========================================================================

        public string MachineTypeId { get { return TypeId; } }
        public Transform MachineTransform { get { return transform; } }

        public void WriteState(Dictionary<string, string> data)
        {
            EnsureLinkedRadar();
            List<CationCannonNode> cannons = GetShipCannonsSnapshot();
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

            int tmode = _hasSelectedEntity ? 1 : (_hasMarkedWorldPos ? 2 : (_hasSelectedShip ? 3 : 0));
            data["tmode"] = StateCodec.FormatInt(tmode);
            if (tmode == 1)
            {
                data["teid"] = StateCodec.FormatUInt(_selectedEntityIndex);
                data["tname"] = _selectedEntityName ?? string.Empty;
            }
            else if (tmode == 3)
            {
                data["tship"] = StateCodec.FormatInt(_selectedShipId);
                data["tsname"] = _selectedShipName ?? string.Empty;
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
                    List<CationCannonNode> cannons = GetShipCannonsSnapshot();
                    if (cannons.Count > 0)
                    {
                        ResolveSelectedCannonIndex(cannons);
                    }
                }
            }

            uint incomingRadarObj = StateCodec.GetUInt(data, "rad", 0u);
            if (incomingRadarObj > 0u)
            {
                ushort myShipId = RaftGameFacade.GetShipId(transform);
                List<PhasedArrayRadarNode> radars = PhasedArrayRadarNode.GetActiveRadarsSnapshot(myShipId);
                bool matchedSameShip = false;
                for (int i = 0; i < radars.Count; i++)
                {
                    if (radars[i] != null && radars[i].IsPlaced
                        && MachineStateRegistry.GetBlockObjectIndex(radars[i].transform) == incomingRadarObj)
                    {
                        _linkedRadar = radars[i];
                        _linkedRadarObjectIndex = incomingRadarObj;
                        matchedSameShip = true;
                        break;
                    }
                }
                if (!matchedSameShip && _linkedRadar != null && RaftGameFacade.GetShipId(_linkedRadar.transform) != myShipId)
                {
                    _linkedRadar = null;
                    _linkedRadarObjectIndex = 0u;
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
                    _hasSelectedShip = false;
                    _selectedShipId = 0;
                    _selectedShipName = string.Empty;
                    _hasMarkedWorldPos = false;
                    _markedCoordLabel = string.Empty;
                }
                else if (tmode == 2)
                {
                    _hasSelectedEntity = false;
                    _selectedEntityIndex = 0u;
                    _selectedEntityName = string.Empty;
                    _hasSelectedShip = false;
                    _selectedShipId = 0;
                    _selectedShipName = string.Empty;
                    _hasMarkedWorldPos = true;
                    Vector3 markedLocal = new Vector3(
                        StateCodec.GetFloat(data, "mx", 0f),
                        StateCodec.GetFloat(data, "my", 0f),
                        StateCodec.GetFloat(data, "mz", 0f));
                    _markedWorldPos = RaftGameFacade.RaftLocalToWorld(markedLocal);
                    RefreshMarkedCoordLabel();
                }
                else if (tmode == 3)
                {
                    _hasSelectedEntity = false;
                    _selectedEntityIndex = 0u;
                    _selectedEntityName = string.Empty;
                    _hasMarkedWorldPos = false;
                    _markedCoordLabel = string.Empty;
                    _hasSelectedShip = true;
                    _selectedShipId = (ushort)Mathf.Clamp(StateCodec.GetInt(data, "tship", 0), 0, ushort.MaxValue);
                    _selectedShipName = StateCodec.GetString(data, "tsname", string.Empty);
                }
                else
                {
                    _hasSelectedEntity = false;
                    _selectedEntityIndex = 0u;
                    _selectedEntityName = string.Empty;
                    _hasSelectedShip = false;
                    _selectedShipId = 0;
                    _selectedShipName = string.Empty;
                    _hasMarkedWorldPos = false;
                    _markedCoordLabel = string.Empty;
                }
            }

            int incomingTargetSeq = StateCodec.GetInt(data, "tseq", _targetChangeSeq);
            if (incomingTargetSeq != _targetChangeSeq)
            {
                _targetChangeSeq = incomingTargetSeq;
                if (!RaftGameFacade.IsHost && (_hasSelectedEntity || _hasSelectedShip || _hasMarkedWorldPos))
                {
                    NudgeTrackballVisual(new Vector3(38f, 0f, -45f));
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
                    ? string.Empty
                    : string.Empty;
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
                    feedback = string.Empty;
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
                    ? string.Empty
                    : string.Empty;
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
                feedback = string.Empty;
                return true;
            }

            if (command == "next_radar")
            {
                EnsureLinkedRadar();
                List<PhasedArrayRadarNode> list = PhasedArrayRadarNode.GetActiveRadarsSnapshot(RaftGameFacade.GetShipId(transform));
                if (list.Count == 0)
                {
                    feedback = string.Empty;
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
                feedback = string.Empty;
                return true;
            }

            if (command == "radar_rescan")
            {
                EnsureLinkedRadar();
                if (_linkedRadar == null || !_linkedRadar.IsRunning)
                {
                    feedback = string.Empty;
                    return false;
                }
                _linkedRadar.ForceRefreshScans();
                SetLeftShortStatus("SCANNED");
                if (_isPlaced)
                {
                    RedrawAllScreensNow();
                    UpdateVisuals(0f);
                }
                feedback = string.Empty;
                return true;
            }

            if (command == "cycle_cannon")
            {
                List<CationCannonNode> cannons = GetShipCannonsSnapshot();
                if (cannons.Count == 0)
                {
                    _selectedCannonIndex = -1;
                    _selectedCannonObjectIndex = 0u;
                    feedback = string.Empty;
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
                    ? string.Empty
                    : string.Empty;
                return true;
            }

            if (command == "select_cannon" && args != null)
            {
                List<CationCannonNode> cannons = GetShipCannonsSnapshot();
                if (cannons.Count == 0)
                {
                    _selectedCannonIndex = -1;
                    _selectedCannonObjectIndex = 0u;
                    feedback = string.Empty;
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
                    feedback = string.Empty;
                }
                else if (_selectedCannonIndex >= 0 && _selectedCannonIndex < cannons.Count && cannons[_selectedCannonIndex] != null)
                {
                    feedback = string.Empty;
                }
                else
                {
                    feedback = string.Empty;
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
                _hasSelectedShip = false;
                _selectedShipId = 0;
                _selectedShipName = string.Empty;
                _hasMarkedWorldPos = false;
                _markedCoordLabel = string.Empty;
                _targetChangeSeq++;
                NudgeTrackballVisual(new Vector3(tbx, 0f, tbz));

                SyncCannonTrackingTargets();
                SetFireShortStatus("LOCKED");
                if (_isPlaced)
                {
                    RedrawMainScopeTexture();
                    RedrawRightFireTexture();
                    UpdateVisuals(0f);
                }
                feedback = string.Empty;
                return true;
            }

            if (command == "select_ship" && args != null)
            {
                ushort sid = (ushort)Mathf.Clamp(StateCodec.GetInt(args, "sid", 0), 0, ushort.MaxValue);
                if (sid == RaftGameFacade.GetShipId(transform))
                {
                    return false;
                }
                string sname = StateCodec.GetString(args, "name", string.Empty);
                if (string.IsNullOrEmpty(sname))
                {
                    sname = LocalizationStore.T("hud.cannon.default_ship");
                }
                float tbx = StateCodec.GetFloat(args, "tbx", 38f);
                float tbz = StateCodec.GetFloat(args, "tbz", -45f);

                _hasSelectedEntity = false;
                _selectedEntityIndex = 0u;
                _selectedEntityName = string.Empty;
                _hasMarkedWorldPos = false;
                _markedCoordLabel = string.Empty;
                _hasSelectedShip = true;
                _selectedShipId = sid;
                _selectedShipName = sname;
                _targetChangeSeq++;
                NudgeTrackballVisual(new Vector3(tbx, 0f, tbz));

                SyncCannonTrackingTargets();
                SetFireShortStatus("LOCKED");
                if (_isPlaced)
                {
                    RedrawMainScopeTexture();
                    RedrawRightFireTexture();
                    UpdateVisuals(0f);
                }
                feedback = string.Empty;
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
                _hasSelectedShip = false;
                _selectedShipId = 0;
                _selectedShipName = string.Empty;
                RefreshMarkedCoordLabel();
                _targetChangeSeq++;
                NudgeTrackballVisual(new Vector3(tbx, 0f, tbz));

                SyncCannonTrackingTargets();
                SetFireShortStatus("MARKED");
                if (_isPlaced)
                {
                    RedrawMainScopeTexture();
                    RedrawRightFireTexture();
                    UpdateVisuals(0f);
                }
                feedback = string.Empty;
                return true;
            }

            if (command == "clear_target")
            {
                _hasSelectedEntity = false;
                _selectedEntityIndex = 0u;
                _selectedEntityName = string.Empty;
                _hasSelectedShip = false;
                _selectedShipId = 0;
                _selectedShipName = string.Empty;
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
                feedback = string.Empty;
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

            if (command == "fleet_engines_cycle")
            {
                feedback = ExecuteFleetEnginesCycleHost();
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

            if (command == "fleet_anchor_toggle")
            {
                feedback = ExecuteFleetAnchorToggleHost();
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
            if (page == LeftMfdPage.Nav) return string.Empty;
            if (page == LeftMfdPage.Grid) return string.Empty;
            return string.Empty;
        }

        private static string GetRightPageFeedback(RightMfdPage page)
        {
            if (page == RightMfdPage.Fire) return string.Empty;
            if (page == RightMfdPage.BioList) return string.Empty;
            return string.Empty;
        }

        // =========================================================================
        // 物理军用控件交互逻辑（22 组实体键 + 主 PPI 屏幕直点）
        // =========================================================================

// =========================================================================
        // 帧更新：仅维护逻辑状态计时与雷达数据链绑定（三联屏光栅化与物理动画由客户端 RadarTerminalMfdPresenter 驱动）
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
        }

        private void RedrawMainScopeTexture()
        {
            if (_mfdPresenter != null) _mfdPresenter.RedrawMainScopeTexture();
        }

        private void RedrawLeftNavTexture()
        {
            if (_mfdPresenter != null) _mfdPresenter.RedrawLeftNavTexture();
        }

        private void RedrawRightFireTexture()
        {
            if (_mfdPresenter != null) _mfdPresenter.RedrawRightFireTexture();
        }

        private void RedrawAllScreensNow()
        {
            if (_mfdPresenter != null) _mfdPresenter.RedrawAllScreensNow();
        }

        private void UpdateVisuals(float dt)
        {
            if (_mfdPresenter != null) _mfdPresenter.UpdateVisuals(dt);
        }

        private void NudgeTrackballVisual(Vector3 deltaEuler)
        {
            if (_mfdPresenter != null) _mfdPresenter.NudgeTrackball(deltaEuler);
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
            toastMessage = null;
            return true;
        }

        public void OnRayExit()
        {
        }
    }
}
