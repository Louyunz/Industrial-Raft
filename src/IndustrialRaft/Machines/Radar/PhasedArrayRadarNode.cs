using System;
using System.Collections.Generic;
using System.Globalization;
using IndustrialRaft.Compat;
using IndustrialRaft.Core;
using IndustrialRaft.Systems;
using IndustrialRaft.Systems.Config;
using IndustrialRaft.UI;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Machines
{
    public enum RadarDisplayMode
    {
        Combined = 0,
        IslandNav = 1,
        BioTrack = 2,
        Terrain = 3
    }

    public enum RadarBioCategory
    {
        Hostile = 0,
        Boss = 1,
        Wildlife = 2,
        Bird = 3
    }

    public struct RadarIslandContact
    {
        public ChunkPointType PointType;
        public string DisplayName;
        public Vector3 WorldPosition;
        public float Distance;
        public float RelativeBearingDeg; // 相对雷达前向 (+Z) 顺时针角度 [0, 360)
        public bool IsStoryLandmark;
        public bool IsFrequencyMatched;
        public string FrequencyCode;
    }

    public struct RadarShipContact
    {
        public ushort ShipId;
        public ulong OwnerSteamId;
        public bool IsHostShip;
        public string DisplayName;
        public Vector3 WorldPosition;
        public float Distance;
        public float RelativeBearingDeg;
        public int FoundationCount;
        public int BlockCount;
    }

    public struct RadarBioContact
    {
        public uint EntityObjectIndex;
        public Network_Entity Entity;
        public string DisplayName;
        public RadarBioCategory Category;
        public Vector3 WorldPosition;
        public float Distance;
        public float RelativeBearingDeg;
        public float AltitudeDelta;
        public float CurrentHealth;
        public float MaxHealth;
    }

    /// <summary>
    /// 独立式舰载四面有源相控阵雷达塔（29026，4×4 甲板宽，3 层高，额定 160W）：
    /// 1. 兼容原版天线体系：内置 4 位频率调谐（兼容 RecieverFrequency.AllFrequencies）、自动触发剧情岛屿刷新与笔记本解锁，
    ///    并可统计/中继木筏上的原版 Reciever_Antenna 与 Reciever；
    /// 2. 追踪周围岛屿（剧情主线岛屿 + 大小岛屿 + 漂浮木筏）；
    /// 3. 实时追踪半径 500m 内的存活生物（含 Boss/敌对/野生动物/海鸥），通过无线战术数据链供给【相控阵雷达终端 (29028)】显示并引导舰载阳离子炮打击；
    /// 4. 内置异步分帧地形测绘模式，采样周边地形高程生成热力等高图；
    /// 5. 完整接入电网（额定 160W）、IStatefulMachine 持久化与房主权威联机同步；雷达塔本体按 E 开关电源或合闸复位，战术操作由独立终端完成。
    /// </summary>
    public class PhasedArrayRadarNode : MonoBehaviour, IRaycastable, IStatefulMachine, IWrenchInteractable, IPowerConsumerNode
    {
        public PowerEndpointKind PowerKind { get { return PowerEndpointKind.PhasedArrayRadar; } }
        public bool IsPowerNodePlaced { get { return IsPlaced; } }
        public Transform PowerNodeTransform { get { return transform; } }
        public bool CanResetPowerBreaker { get { return false; } }
        public bool HasDualPowerLeads { get { return true; } }
        public float CurrentPowerGridDemandW { get { return IsDemandingPower ? RatedPowerW : 0f; } }
        public void SetGridPowerState(bool powered, bool tripped) { SetGridState(powered, tripped); }
        public Vector3 GetPowerWorldCenter() { return transform.TransformPoint(new Vector3(0f, 0.35f, 2.86f)); }
        public Vector3 GetPowerCableBaseWorldPosition() { return GetCableBaseWorldPosition(); }
        public void GetPowerTerminalPositions(Vector3 towardWorldPoint, out Vector3 posRed, out Vector3 posBlue, out Vector3 posJunction, out Vector3 exitDir)
        {
            Transform t = transform;
            posRed = t.TransformPoint(new Vector3(-0.18f, 0.30f, 2.94f));
            posBlue = t.TransformPoint(new Vector3(0.18f, 0.30f, 2.94f));
            posJunction = t.TransformPoint(new Vector3(0f, 0.26f, 3.12f));
            exitDir = (t.forward - t.up * 0.18f).normalized;
        }

        public const string TypeId = "RADAR";

        public static float RatedPowerW
        {
            get
            {
                PhasedArrayRadarConfig cfg = GameConfigStore.GetPhasedArrayRadarConfig();
                return cfg != null ? cfg.RatedPowerW : 0f;
            }
        }

        public static float BioScanRadius
        {
            get
            {
                PhasedArrayRadarConfig cfg = GameConfigStore.GetPhasedArrayRadarConfig();
                return cfg != null ? cfg.BioScanRadiusMeters : 0f;
            }
        }

        public const int TerrainGridResolution = 48;

        // 4x4 甲板 (6.0m x 6.0m)，3 层高 (7.26m)
        public const float FootprintWidth = 6.0f;
        public const float FootprintDepth = 6.0f;
        public const float StructureHeight = 7.26f;

        private static readonly List<PhasedArrayRadarNode> ActiveRadars = new List<PhasedArrayRadarNode>();
        private static AI_NetworkBehaviour[] _sharedAiCache;
        private static float _sharedAiCacheTime = -999f;
        private static Seagull[] _sharedGullCache;
        private static float _sharedGullCacheTime = -999f;
        private static Reciever_Antenna[] _sharedAntennaCache;
        private static float _sharedAntennaCacheTime = -999f;

        private static readonly ChunkPointType[] TrackedIslandTypes = new ChunkPointType[]
        {
            ChunkPointType.Landmark_Small,
            ChunkPointType.Landmark_Big,
            ChunkPointType.Landmark_Pilot,
            ChunkPointType.Landmark_FloatingRaft,
            ChunkPointType.Landmark_Boat,
            ChunkPointType.Landmark_RadioTower,
            ChunkPointType.Landmark_Vasagatan,
            ChunkPointType.Landmark_Balboa,
            ChunkPointType.Landmark_CaravanIsland,
            ChunkPointType.Landmark_Tangaroa,
            ChunkPointType.Landmark_VarunaPoint,
            ChunkPointType.Landmark_Temperance,
            ChunkPointType.Landmark_Utopia
        };

        public Transform topScannerPivot;
        public Renderer indicatorRenderer;
        public Renderer localLedRenderer;
        public Renderer arrayTrimRenderer;
        public GameObject interactTriggerObject;

        private bool _isPlaced;
        private bool _switchOn = true;
        private bool _isPowered;
        private bool _isGridTripped;

        private int[] _frequency = new int[4];
        private RadarDisplayMode _displayMode = RadarDisplayMode.Combined;
        private float _displayRange;
        private float _terrainScanRadius;
        private int _terrainRescanSeq;

        private void Awake()
        {
            PhasedArrayRadarConfig cfg = GameConfigStore.GetPhasedArrayRadarConfig();
            if (cfg != null)
            {
                _displayRange = cfg.DefaultDisplayRangeMeters;
                _terrainScanRadius = cfg.DefaultTerrainScanRadiusMeters;
            }
        }

        private readonly List<RadarIslandContact> _islandContacts = new List<RadarIslandContact>();
        private readonly List<RadarBioContact> _bioContacts = new List<RadarBioContact>();
        private readonly List<RadarShipContact> _shipContacts = new List<RadarShipContact>();
        private readonly List<ShipContactSnapshot> _shipSnapScratch = new List<ShipContactSnapshot>(8);
        private int _compatibleVanillaAntennaCount;
        private bool _unlockedNotebookNote;

        private float _islandScanTimer;
        private float _bioScanTimer;
        private float _antennaScanTimer;

        // 异步分帧地形测绘缓存（以雷达自身局部 XZ 为网格坐标）
        private readonly float[] _terrainHeightGrid = new float[TerrainGridResolution * TerrainGridResolution];
        private readonly bool[] _terrainValidGrid = new bool[TerrainGridResolution * TerrainGridResolution];
        private int _terrainScanCursor;
        private float _terrainMaxObservedHeight;
        private bool _terrainSweepComplete;
        private Vector3 _lastTerrainSweepOrigin;
        private int _terrainMask;

        private Material _indicatorMat;
        private Material _localLedMat;
        private Material _arrayTrimMat;
        private bool _isHovered;

        public static List<PhasedArrayRadarNode> GetActiveRadarsSnapshot()
        {
            for (int i = ActiveRadars.Count - 1; i >= 0; i--)
            {
                if (ActiveRadars[i] == null)
                {
                    ActiveRadars.RemoveAt(i);
                }
            }
            List<PhasedArrayRadarNode> snapshot = new List<PhasedArrayRadarNode>(ActiveRadars);
            snapshot.Sort(CompareRadarsDeterministic);
            return snapshot;
        }

        public static List<PhasedArrayRadarNode> GetActiveRadarsSnapshot(ushort shipId)
        {
            for (int i = ActiveRadars.Count - 1; i >= 0; i--)
            {
                if (ActiveRadars[i] == null)
                {
                    ActiveRadars.RemoveAt(i);
                }
            }
            List<PhasedArrayRadarNode> snapshot = new List<PhasedArrayRadarNode>();
            for (int i = 0; i < ActiveRadars.Count; i++)
            {
                PhasedArrayRadarNode node = ActiveRadars[i];
                if (node != null && RaftGameFacade.GetShipId(node.transform) == shipId)
                {
                    snapshot.Add(node);
                }
            }
            snapshot.Sort(CompareRadarsDeterministic);
            return snapshot;
        }

        private static int CompareRadarsDeterministic(PhasedArrayRadarNode a, PhasedArrayRadarNode b)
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

        public static bool HasAnyRunningRadar()
        {
            for (int i = ActiveRadars.Count - 1; i >= 0; i--)
            {
                PhasedArrayRadarNode node = ActiveRadars[i];
                if (node == null)
                {
                    ActiveRadars.RemoveAt(i);
                    continue;
                }
                if (node.IsRunning)
                {
                    return true;
                }
            }
            return false;
        }

        public static PhasedArrayRadarNode FindPreferredRadar(Vector3 referenceWorldPos)
        {
            PhasedArrayRadarNode bestRunning = null;
            float bestRunningDistSq = float.MaxValue;
            PhasedArrayRadarNode bestAny = null;
            float bestAnyDistSq = float.MaxValue;

            for (int i = ActiveRadars.Count - 1; i >= 0; i--)
            {
                PhasedArrayRadarNode node = ActiveRadars[i];
                if (node == null)
                {
                    ActiveRadars.RemoveAt(i);
                    continue;
                }
                if (!node.IsPlaced)
                {
                    continue;
                }

                float dSq = (node.transform.position - referenceWorldPos).sqrMagnitude;
                if (node.IsRunning && dSq < bestRunningDistSq)
                {
                    bestRunningDistSq = dSq;
                    bestRunning = node;
                }
                if (dSq < bestAnyDistSq)
                {
                    bestAnyDistSq = dSq;
                    bestAny = node;
                }
            }

            return bestRunning != null ? bestRunning : bestAny;
        }

        public static PhasedArrayRadarNode FindPreferredRadar(Vector3 referenceWorldPos, ushort shipId)
        {
            PhasedArrayRadarNode bestRunning = null;
            float bestRunningDistSq = float.MaxValue;
            PhasedArrayRadarNode bestAny = null;
            float bestAnyDistSq = float.MaxValue;

            for (int i = ActiveRadars.Count - 1; i >= 0; i--)
            {
                PhasedArrayRadarNode node = ActiveRadars[i];
                if (node == null)
                {
                    ActiveRadars.RemoveAt(i);
                    continue;
                }
                if (!node.IsPlaced || RaftGameFacade.GetShipId(node.transform) != shipId)
                {
                    continue;
                }

                float dSq = (node.transform.position - referenceWorldPos).sqrMagnitude;
                if (node.IsRunning && dSq < bestRunningDistSq)
                {
                    bestRunningDistSq = dSq;
                    bestRunning = node;
                }
                if (dSq < bestAnyDistSq)
                {
                    bestAnyDistSq = dSq;
                    bestAny = node;
                }
            }

            return bestRunning != null ? bestRunning : bestAny;
        }

        public static void ClearStaticCache()
        {
            ActiveRadars.Clear();
            _sharedAiCache = null;
            _sharedAiCacheTime = -999f;
            _sharedGullCache = null;
            _sharedGullCacheTime = -999f;
            _sharedAntennaCache = null;
            _sharedAntennaCacheTime = -999f;
        }

        public bool IsPlaced { get { return _isPlaced; } }
        public bool IsSwitchOn { get { return _switchOn; } }
        public bool IsPowered { get { return _isPowered; } }
        public bool IsGridTripped { get { return _isGridTripped; } }
        public bool IsDemandingPower { get { return _isPlaced && _switchOn; } }
        public bool IsRunning { get { return _isPlaced && _switchOn && _isPowered && !_isGridTripped; } }

        public RadarDisplayMode DisplayMode
        {
            get { return _displayMode; }
            set { _displayMode = value; }
        }

        public float DisplayRange
        {
            get { return _displayRange; }
            set { _displayRange = Mathf.Clamp(value, 150f, 3000f); }
        }

        public float TerrainScanRadius
        {
            get { return _terrainScanRadius; }
            set
            {
                float clamped = Mathf.Clamp(value, 150f, 500f);
                if (Mathf.Abs(_terrainScanRadius - clamped) > 1f)
                {
                    _terrainScanRadius = clamped;
                    ResetTerrainGrid();
                }
            }
        }

        public int CompatibleVanillaAntennaCount { get { return _compatibleVanillaAntennaCount; } }
        public float TerrainMaxObservedHeight { get { return _terrainMaxObservedHeight; } }
        public List<RadarIslandContact> IslandContacts { get { return _islandContacts; } }
        public List<RadarBioContact> BioContacts { get { return _bioContacts; } }
        public List<RadarShipContact> ShipContacts { get { return _shipContacts; } }
        public float[] TerrainHeightGrid { get { return _terrainHeightGrid; } }
        public bool[] TerrainValidGrid { get { return _terrainValidGrid; } }

        public int[] GetFrequencyCopy()
        {
            int[] copy = new int[4];
            for (int i = 0; i < 4; i++)
            {
                copy[i] = _frequency[i];
            }
            return copy;
        }

        public string GetFrequencyString()
        {
            return string.Format("{0}{1}{2}{3}", _frequency[0], _frequency[1], _frequency[2], _frequency[3]);
        }

        /// <summary>
        /// 返回前侧底座电缆吸附基准点（位于正面 +Z 边缘）。
        /// </summary>
        public Vector3 GetCableBaseWorldPosition()
        {
            return transform.TransformPoint(new Vector3(0f, 0.02f, 2.86f));
        }

        public void OnBlockPlacedInterface()
        {
            ActivateRadar();
        }

        public void OnBlockPlaced()
        {
            ActivateRadar();
        }

        private void ActivateRadar()
        {
            if (_isPlaced)
            {
                return;
            }
            _isPlaced = true;

            if (RuntimeServices.HasClient)
            {
                if (indicatorRenderer != null)
                {
                    _indicatorMat = indicatorRenderer.material;
                    if (_indicatorMat != null && _indicatorMat.HasProperty("_EmissionColor")) _indicatorMat.EnableKeyword("_EMISSION");
                }
                if (localLedRenderer != null)
                {
                    _localLedMat = localLedRenderer.material;
                    if (_localLedMat != null && _localLedMat.HasProperty("_EmissionColor")) _localLedMat.EnableKeyword("_EMISSION");
                }
                if (arrayTrimRenderer != null)
                {
                    _arrayTrimMat = arrayTrimRenderer.material;
                    if (_arrayTrimMat != null && _arrayTrimMat.HasProperty("_EmissionColor")) _arrayTrimMat.EnableKeyword("_EMISSION");
                }
            }

            // 构造地形射线掩码：排除 Ignore Raycast、Player、Block、Water 等非地形层
            int mask = ~0;
            ExcludeLayer(ref mask, "Ignore Raycast");
            ExcludeLayer(ref mask, "Player");
            ExcludeLayer(ref mask, "Block");
            ExcludeLayer(ref mask, "RaycastInteractable");
            ExcludeLayer(ref mask, "Water");
            ExcludeLayer(ref mask, "UI");
            _terrainMask = mask;

            EnsureInteractTriggerLayer();
            InitializeDefaultFrequencyIfZero();

            if (!ActiveRadars.Contains(this))
            {
                ActiveRadars.Add(this);
            }

            PowerGridManager.RegisterNode(this);
            MachineStateRegistry.Register(this);
            UpdateVisuals(0f);

            ModLog.Info("[IndustrialRaft] PhasedArrayRadar placed (4x4x3).");
        }

        private static void ExcludeLayer(ref int mask, string layerName)
        {
            int layer = LayerMask.NameToLayer(layerName);
            if (layer >= 0)
            {
                mask &= ~(1 << layer);
            }
        }

        private void InitializeDefaultFrequencyIfZero()
        {
            if (_frequency[0] != 0 || _frequency[1] != 0 || _frequency[2] != 0 || _frequency[3] != 0)
            {
                return;
            }
            if (RecieverFrequency.AllFrequencies != null && RecieverFrequency.AllFrequencies.Length > 0)
            {
                RecieverFrequency first = RecieverFrequency.AllFrequencies[0];
                if (first != null && first.numbers != null && first.numbers.Length >= 4)
                {
                    for (int i = 0; i < 4; i++)
                    {
                        _frequency[i] = first.numbers[i];
                    }
                }
            }
        }

        private bool _hasSyncedAudioOnce;

        private void OnDestroy()
        {
            RuntimeServices.Audio.ReleaseMachineAudio(this);
            ActiveRadars.Remove(this);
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
            if (changed)
            {
                UpdateVisuals(0f);
            }
        }

        public void ResetTerrainGrid()
        {
            Array.Clear(_terrainValidGrid, 0, _terrainValidGrid.Length);
            Array.Clear(_terrainHeightGrid, 0, _terrainHeightGrid.Length);
            _terrainScanCursor = 0;
            _terrainMaxObservedHeight = 0f;
            _terrainSweepComplete = false;
        }

        public RecieverFrequency GetCurrentMatchingVanillaFrequency()
        {
            if (RecieverFrequency.AllFrequencies == null)
            {
                return null;
            }
            for (int i = 0; i < RecieverFrequency.AllFrequencies.Length; i++)
            {
                RecieverFrequency freq = RecieverFrequency.AllFrequencies[i];
                if (freq == null || freq.numbers == null || freq.numbers.Length < 4)
                {
                    continue;
                }
                if (freq.numbers[0] == _frequency[0]
                    && freq.numbers[1] == _frequency[1]
                    && freq.numbers[2] == _frequency[2]
                    && freq.numbers[3] == _frequency[3])
                {
                    return freq;
                }
            }
            return null;
        }

        public bool IsCurrentFrequencyUnlockedAndValid(out ChunkPointType matchedType)
        {
            matchedType = ChunkPointType.None;
            RecieverFrequency matched = GetCurrentMatchingVanillaFrequency();
            if (matched == null)
            {
                return false;
            }
            matchedType = matched.chunkPointType;
            if (ComponentManager<NoteBook>.Value == null)
            {
                return false;
            }
            return NoteBook.unlockedChunkPointType != null
                && NoteBook.unlockedChunkPointType.Contains(matched.chunkPointType);
        }

        // =========================================================================
        // IStatefulMachine 实现
        // =========================================================================

        public string MachineTypeId { get { return TypeId; } }
        public Transform MachineTransform { get { return transform; } }

        public void WriteState(Dictionary<string, string> data)
        {
            data["on"] = _switchOn ? "1" : "0";
            data["f0"] = _frequency[0].ToString(CultureInfo.InvariantCulture);
            data["f1"] = _frequency[1].ToString(CultureInfo.InvariantCulture);
            data["f2"] = _frequency[2].ToString(CultureInfo.InvariantCulture);
            data["f3"] = _frequency[3].ToString(CultureInfo.InvariantCulture);
            data["mode"] = ((int)_displayMode).ToString(CultureInfo.InvariantCulture);
            data["rng"] = _displayRange.ToString("F1", CultureInfo.InvariantCulture);
            data["trng"] = _terrainScanRadius.ToString("F1", CultureInfo.InvariantCulture);
            data["tseq"] = _terrainRescanSeq.ToString(CultureInfo.InvariantCulture);
        }

        public void ApplyState(Dictionary<string, string> data)
        {
            if (data == null)
            {
                return;
            }
            _switchOn = StateCodec.GetBool(data, "on", _switchOn);
            _frequency[0] = Mathf.Clamp(StateCodec.GetInt(data, "f0", _frequency[0]), 0, 9);
            _frequency[1] = Mathf.Clamp(StateCodec.GetInt(data, "f1", _frequency[1]), 0, 9);
            _frequency[2] = Mathf.Clamp(StateCodec.GetInt(data, "f2", _frequency[2]), 0, 9);
            _frequency[3] = Mathf.Clamp(StateCodec.GetInt(data, "f3", _frequency[3]), 0, 9);
            int modeInt = StateCodec.GetInt(data, "mode", (int)_displayMode);
            if (modeInt >= 0 && modeInt <= 3)
            {
                _displayMode = (RadarDisplayMode)modeInt;
            }
            float incomingRange = StateCodec.GetFloat(data, "rng", _displayRange);
            if (incomingRange > 1f)
            {
                _displayRange = Mathf.Clamp(incomingRange, 150f, 3000f);
            }
            float incomingTerrainRange = StateCodec.GetFloat(data, "trng", _terrainScanRadius);
            if (incomingTerrainRange > 1f)
            {
                TerrainScanRadius = incomingTerrainRange;
            }
            int incomingTerrainSeq = StateCodec.GetInt(data, "tseq", _terrainRescanSeq);
            if (incomingTerrainSeq > _terrainRescanSeq)
            {
                _terrainRescanSeq = incomingTerrainSeq;
                if (!RaftGameFacade.IsHost)
                {
                    ResetTerrainGrid();
                }
            }
            UpdateVisuals(0f);
            RadarTerminalNode.NotifyRadarStateChanged(this);
        }

        public bool ExecuteHostCommand(string command, Dictionary<string, string> args, out string feedback)
        {
            feedback = string.Empty;
            if (command == "toggle")
            {
                _switchOn = !_switchOn;
                PowerGridManager.RecalculatePowerGrid(0f);
                UpdateVisuals(0f);
                RadarTerminalNode.NotifyRadarStateChanged(this);
                return true;
            }
            if (command == "set_freq" && args != null)
            {
                _frequency[0] = Mathf.Clamp(StateCodec.GetInt(args, "f0", _frequency[0]), 0, 9);
                _frequency[1] = Mathf.Clamp(StateCodec.GetInt(args, "f1", _frequency[1]), 0, 9);
                _frequency[2] = Mathf.Clamp(StateCodec.GetInt(args, "f2", _frequency[2]), 0, 9);
                _frequency[3] = Mathf.Clamp(StateCodec.GetInt(args, "f3", _frequency[3]), 0, 9);
                SyncFrequencyToVanillaReceivers();
                EnsureMatchedStoryChunkSpawned();
                ScanIslands();
                RadarTerminalNode.NotifyRadarStateChanged(this);
                return true;
            }
            if (command == "set_mode" && args != null)
            {
                int m = Mathf.Clamp(StateCodec.GetInt(args, "mode", (int)_displayMode), 0, 3);
                _displayMode = (RadarDisplayMode)m;
                RadarTerminalNode.NotifyRadarStateChanged(this);
                return true;
            }
            if (command == "set_range" && args != null)
            {
                float r = StateCodec.GetFloat(args, "rng", _displayRange);
                if (r > 1f)
                {
                    _displayRange = Mathf.Clamp(r, 150f, 3000f);
                }
                RadarTerminalNode.NotifyRadarStateChanged(this);
                return true;
            }
            if (command == "set_terrain_range" && args != null)
            {
                float tr = StateCodec.GetFloat(args, "trng", _terrainScanRadius);
                if (tr > 1f)
                {
                    TerrainScanRadius = tr;
                }
                RadarTerminalNode.NotifyRadarStateChanged(this);
                return true;
            }
            if (command == "rescan_terrain")
            {
                _terrainRescanSeq++;
                ResetTerrainGrid();
                RadarTerminalNode.NotifyRadarStateChanged(this);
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

            if (RuntimeServices.HasClient)
            {
                UpdateVisuals(Time.deltaTime);
            }

            RuntimeServices.Audio.SyncMachineLoop(
                this,
                "radar_tower_loop_active.wav",
                IsRunning,
                !_hasSyncedAudioOnce,
                TypeId,
                2,
                0.65f,
                3.0f,
                26.0f,
                1.0f,
                "radar_tower_power_on.wav",
                "radar_tower_power_off.wav");
            _hasSyncedAudioOnce = true;

            if (!IsRunning)
            {
                return;
            }

            // 首次开机通电时自动解锁原版雷达笔记本条目（与原版 Reciever 兼容）
            if (!_unlockedNotebookNote && RaftGameFacade.IsHost)
            {
                _unlockedNotebookNote = true;
                NoteBook notebook = ComponentManager<NoteBook>.Value;
                if (notebook != null)
                {
                    notebook.UnlockSpecificNoteNetworked(901, true);
                }
            }

            _islandScanTimer += Time.deltaTime;
            if (_islandScanTimer >= 1.25f)
            {
                _islandScanTimer = 0f;
                EnsureMatchedStoryChunkSpawned();
                ScanIslands();
            }

            _bioScanTimer += Time.deltaTime;
            if (_bioScanTimer >= 0.50f)
            {
                _bioScanTimer = 0f;
                ScanBioEntities();
                ScanShipContacts();
            }

            _antennaScanTimer += Time.deltaTime;
            if (_antennaScanTimer >= 3.0f)
            {
                _antennaScanTimer = 0f;
                RefreshCompatibleVanillaAntennaCount();
            }

            // 48x48 分帧高程射线采样仅服务于客户端 MFD 地形屏渲染，ServerOnly 无头服彻底跳过；
            // 一轮扫描完成后自动休眠，直到雷达移动超过 8m 或手动重扫才重新启动。
            if (RuntimeServices.HasClient
                && RadarTerminalNode.HasAnyRunningTerminal()
                && (_displayMode == RadarDisplayMode.Terrain || _displayMode == RadarDisplayMode.Combined))
            {
                if (_terrainSweepComplete)
                {
                    if ((transform.position - _lastTerrainSweepOrigin).sqrMagnitude >= 64f)
                    {
                        _terrainSweepComplete = false;
                    }
                }
                if (!_terrainSweepComplete)
                {
                    StepTerrainScan(4);
                }
            }
        }

        private void EnsureMatchedStoryChunkSpawned()
        {
            if (!RaftGameFacade.IsHost)
            {
                return;
            }
            ChunkPointType matchedType;
            if (!IsCurrentFrequencyUnlockedAndValid(out matchedType) || matchedType == ChunkPointType.None)
            {
                return;
            }
            ChunkManager cm = ComponentManager<ChunkManager>.Value;
            if (cm == null)
            {
                return;
            }
            List<ChunkPoint> existing = cm.GetChunkPointsFromPointType(matchedType);
            if (existing == null || existing.Count == 0)
            {
                cm.AddChunkPointForcibly(matchedType);
            }
        }

        private void SyncFrequencyToVanillaReceivers()
        {
            if (!RaftGameFacade.IsHost || Reciever.AllRecievers == null)
            {
                return;
            }
            for (int i = 0; i < Reciever.AllRecievers.Count; i++)
            {
                Reciever r = Reciever.AllRecievers[i];
                if (r == null || r.CurrentFrequency == null || r.CurrentFrequency.numbers == null)
                {
                    continue;
                }
                for (int d = 0; d < 4 && d < r.CurrentFrequency.numbers.Length; d++)
                {
                    r.CurrentFrequency.numbers[d] = _frequency[d];
                }
            }
        }

        private void RefreshCompatibleVanillaAntennaCount()
        {
            float now = Time.unscaledTime;
            if (_sharedAntennaCache == null || now - _sharedAntennaCacheTime >= 3.0f)
            {
                _sharedAntennaCache = UnityEngine.Object.FindObjectsOfType<Reciever_Antenna>();
                _sharedAntennaCacheTime = now;
            }
            Reciever_Antenna[] antennas = _sharedAntennaCache;
            int count = 0;
            if (antennas != null)
            {
                for (int i = 0; i < antennas.Length; i++)
                {
                    if (antennas[i] != null && antennas[i].gameObject.activeInHierarchy)
                    {
                        float dist = Vector3.Distance(transform.position, antennas[i].transform.position);
                        if (dist <= 40f)
                        {
                            count++;
                        }
                    }
                }
            }
            _compatibleVanillaAntennaCount = count;
        }

        public void ForceRefreshScans()
        {
            if (!IsRunning)
            {
                return;
            }
            ScanIslands();
            ScanBioEntities();
            ScanShipContacts();
            RefreshCompatibleVanillaAntennaCount();
        }

        private void ScanIslands()
        {
            _islandContacts.Clear();
            ChunkManager cm = ComponentManager<ChunkManager>.Value;
            if (cm == null)
            {
                return;
            }

            ChunkPointType matchedType;
            bool freqValid = IsCurrentFrequencyUnlockedAndValid(out matchedType);

            Vector3 origin = transform.position;
            Vector3 fwd = transform.forward;
            fwd.y = 0f;
            if (fwd.sqrMagnitude < 0.0001f) fwd = Vector3.forward;
            fwd.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, fwd).normalized;

            for (int t = 0; t < TrackedIslandTypes.Length; t++)
            {
                ChunkPointType cpType = TrackedIslandTypes[t];
                bool isStory = IsStoryLandmarkType(cpType);
                if (isStory && (NoteBook.unlockedChunkPointType == null || !NoteBook.unlockedChunkPointType.Contains(cpType)))
                {
                    continue;
                }

                List<ChunkPoint> points = cm.GetChunkPointsFromPointType(cpType);
                if (points == null || points.Count == 0)
                {
                    continue;
                }

                string freqCode = GetFrequencyCodeForChunkType(cpType);

                for (int i = 0; i < points.Count; i++)
                {
                    ChunkPoint cp = points[i];
                    if (cp == null || cp.IsCorrupt)
                    {
                        continue;
                    }

                    Vector3 delta = cp.worldPosition - origin;
                    delta.y = 0f;
                    float dist = delta.magnitude;
                    float x = Vector3.Dot(delta, right);
                    float z = Vector3.Dot(delta, fwd);
                    float bearing = Mathf.Atan2(x, z) * Mathf.Rad2Deg;
                    if (bearing < 0f) bearing += 360f;

                    RadarIslandContact contact = new RadarIslandContact();
                    contact.PointType = cpType;
                    contact.DisplayName = GetIslandDisplayName(cpType);
                    contact.WorldPosition = cp.worldPosition;
                    contact.Distance = dist;
                    contact.RelativeBearingDeg = bearing;
                    contact.IsStoryLandmark = isStory;
                    contact.IsFrequencyMatched = freqValid && cpType == matchedType;
                    contact.FrequencyCode = freqCode;
                    _islandContacts.Add(contact);
                }
            }

            _islandContacts.Sort(delegate (RadarIslandContact a, RadarIslandContact b)
            {
                if (a.IsFrequencyMatched != b.IsFrequencyMatched)
                {
                    return a.IsFrequencyMatched ? -1 : 1;
                }
                return a.Distance.CompareTo(b.Distance);
            });
        }

        private void ScanBioEntities()
        {
            _bioContacts.Clear();

            Vector3 origin = transform.position;
            Vector3 fwd = transform.forward;
            fwd.y = 0f;
            if (fwd.sqrMagnitude < 0.0001f) fwd = Vector3.forward;
            fwd.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, fwd).normalized;

            HashSet<Network_Entity> seen = new HashSet<Network_Entity>();

            float now = Time.unscaledTime;
            if (_sharedAiCache == null || now - _sharedAiCacheTime >= 0.5f)
            {
                _sharedAiCache = UnityEngine.Object.FindObjectsOfType<AI_NetworkBehaviour>();
                _sharedAiCacheTime = now;
            }
            AI_NetworkBehaviour[] ais = _sharedAiCache;
            if (ais != null)
            {
                for (int i = 0; i < ais.Length; i++)
                {
                    AI_NetworkBehaviour ai = ais[i];
                    if (ai == null || !ai.gameObject.activeInHierarchy)
                    {
                        continue;
                    }
                    if (IsFriendlyNpcType(ai.behaviourType))
                    {
                        continue;
                    }

                    Network_Entity entity = ai.networkEntity != null ? ai.networkEntity : ai.GetComponentInChildren<Network_Entity>();
                    if (entity == null || entity.IsDead || entity.entityType == EntityType.Player)
                    {
                        continue;
                    }
                    if (!seen.Add(entity))
                    {
                        continue;
                    }

                    Vector3 pos = entity.transform.position;
                    Vector3 flatDelta = pos - origin;
                    float altDelta = flatDelta.y;
                    flatDelta.y = 0f;
                    float dist = flatDelta.magnitude;
                    if (dist > BioScanRadius)
                    {
                        continue;
                    }

                    float x = Vector3.Dot(flatDelta, right);
                    float z = Vector3.Dot(flatDelta, fwd);
                    float bearing = Mathf.Atan2(x, z) * Mathf.Rad2Deg;
                    if (bearing < 0f) bearing += 360f;

                    RadarBioCategory cat;
                    string displayName = GetBioDisplayName(ai.behaviourType, out cat);

                    RadarBioContact contact = new RadarBioContact();
                    contact.EntityObjectIndex = entity.ObjectIndex;
                    contact.Entity = entity;
                    contact.DisplayName = displayName;
                    contact.Category = cat;
                    contact.WorldPosition = pos;
                    contact.Distance = dist;
                    contact.RelativeBearingDeg = bearing;
                    contact.AltitudeDelta = altDelta;
                    contact.CurrentHealth = entity.stat_health != null ? entity.stat_health.Value : 0f;
                    contact.MaxHealth = entity.stat_health != null ? entity.stat_health.Max : 100f;
                    _bioContacts.Add(contact);
                }
            }

            if (_sharedGullCache == null || now - _sharedGullCacheTime >= 0.5f)
            {
                _sharedGullCache = UnityEngine.Object.FindObjectsOfType<Seagull>();
                _sharedGullCacheTime = now;
            }
            Seagull[] gulls = _sharedGullCache;
            if (gulls != null)
            {
                for (int i = 0; i < gulls.Length; i++)
                {
                    Seagull gull = gulls[i];
                    if (gull == null || !gull.gameObject.activeInHierarchy)
                    {
                        continue;
                    }
                    Network_Entity entity = gull.entityComponent != null ? gull.entityComponent : gull.GetComponent<Network_Entity>();
                    if (entity == null || entity.IsDead)
                    {
                        continue;
                    }
                    if (!seen.Add(entity))
                    {
                        continue;
                    }

                    Vector3 pos = gull.transform.position;
                    Vector3 flatDelta = pos - origin;
                    float altDelta = flatDelta.y;
                    flatDelta.y = 0f;
                    float dist = flatDelta.magnitude;
                    if (dist > BioScanRadius)
                    {
                        continue;
                    }

                    float x = Vector3.Dot(flatDelta, right);
                    float z = Vector3.Dot(flatDelta, fwd);
                    float bearing = Mathf.Atan2(x, z) * Mathf.Rad2Deg;
                    if (bearing < 0f) bearing += 360f;

                    RadarBioContact contact = new RadarBioContact();
                    contact.EntityObjectIndex = entity.ObjectIndex;
                    contact.Entity = entity;
                    contact.DisplayName = LocalizationStore.T("radar.bio.seagull");
                    contact.Category = RadarBioCategory.Bird;
                    contact.WorldPosition = pos;
                    contact.Distance = dist;
                    contact.RelativeBearingDeg = bearing;
                    contact.AltitudeDelta = altDelta;
                    contact.CurrentHealth = entity.stat_health != null ? entity.stat_health.Value : 0f;
                    contact.MaxHealth = entity.stat_health != null ? entity.stat_health.Max : 20f;
                    _bioContacts.Add(contact);
                }
            }

            _bioContacts.Sort(delegate (RadarBioContact a, RadarBioContact b)
            {
                return a.Distance.CompareTo(b.Distance);
            });
        }

        private void ScanShipContacts()
        {
            _shipContacts.Clear();

            ShipContextCompat.GetActiveShips(_shipSnapScratch);
            if (_shipSnapScratch.Count == 0)
            {
                return;
            }

            ushort myShipId = RaftGameFacade.GetShipId(transform);
            Vector3 origin = transform.position;
            Vector3 fwd = transform.forward;
            fwd.y = 0f;
            if (fwd.sqrMagnitude < 0.0001f) fwd = Vector3.forward;
            fwd.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, fwd).normalized;

            for (int i = 0; i < _shipSnapScratch.Count; i++)
            {
                ShipContactSnapshot snap = _shipSnapScratch[i];
                if (snap.ShipId == myShipId)
                {
                    continue;
                }

                Vector3 shipAim;
                int blockCount;
                if (!ShipContextCompat.TryComputeShipWorldAimPoint(snap.ShipId, out shipAim, out blockCount) || blockCount <= 0)
                {
                    continue;
                }

                Vector3 flatDelta = shipAim - origin;
                flatDelta.y = 0f;
                float dist = flatDelta.magnitude;
                float x = Vector3.Dot(flatDelta, right);
                float z = Vector3.Dot(flatDelta, fwd);
                float bearing = Mathf.Atan2(x, z) * Mathf.Rad2Deg;
                if (bearing < 0f) bearing += 360f;

                RadarShipContact contact = new RadarShipContact();
                contact.ShipId = snap.ShipId;
                contact.OwnerSteamId = snap.OwnerSteamId;
                contact.IsHostShip = snap.IsHostShip;
                contact.DisplayName = snap.IsHostShip
                    ? LocalizationStore.T("radar.ship.host", snap.ShipId)
                    : LocalizationStore.T("radar.ship.guest", snap.ShipId);
                contact.WorldPosition = shipAim;
                contact.Distance = dist;
                contact.RelativeBearingDeg = bearing;
                contact.FoundationCount = snap.FoundationCount;
                contact.BlockCount = blockCount;
                _shipContacts.Add(contact);
            }

            _shipContacts.Sort(delegate (RadarShipContact a, RadarShipContact b)
            {
                return a.Distance.CompareTo(b.Distance);
            });
        }

        private void StepTerrainScan(int raysPerFrame)
        {
            Vector3 origin = transform.position;
            Vector3 fwd = transform.forward;
            fwd.y = 0f;
            if (fwd.sqrMagnitude < 0.0001f) fwd = Vector3.forward;
            fwd.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, fwd).normalized;

            int totalCells = TerrainGridResolution * TerrainGridResolution;
            float half = (TerrainGridResolution - 1) * 0.5f;

            for (int r = 0; r < raysPerFrame; r++)
            {
                int idx = _terrainScanCursor;
                _terrainScanCursor = (_terrainScanCursor + 1) % totalCells;
                if (_terrainScanCursor == 0)
                {
                    _terrainSweepComplete = true;
                    _lastTerrainSweepOrigin = transform.position;
                }

                int gx = idx % TerrainGridResolution;
                int gz = idx / TerrainGridResolution;
                float nx = (gx - half) / half; // -1..+1
                float nz = (gz - half) / half; // -1..+1

                if (nx * nx + nz * nz > 1.05f)
                {
                    _terrainValidGrid[idx] = false;
                    continue;
                }

                Vector3 sampleOffset = (right * nx + fwd * nz) * _terrainScanRadius;
                Vector3 rayStart = new Vector3(origin.x + sampleOffset.x, 180f, origin.z + sampleOffset.z);

                RaycastHit hit;
                if (Physics.Raycast(rayStart, Vector3.down, out hit, 240f, _terrainMask, QueryTriggerInteraction.Ignore))
                {
                    // 跳过木筏自身（防止某些特殊碰撞体未在 Block 层）
                    if (hit.collider != null && hit.collider.GetComponentInParent<Raft>() != null)
                    {
                        _terrainHeightGrid[idx] = -25f;
                        _terrainValidGrid[idx] = true;
                        continue;
                    }

                    float h = hit.point.y;
                    _terrainHeightGrid[idx] = h;
                    _terrainValidGrid[idx] = true;
                    if (h > _terrainMaxObservedHeight)
                    {
                        _terrainMaxObservedHeight = h;
                    }
                }
                else
                {
                    // 深海区域
                    _terrainHeightGrid[idx] = -25f;
                    _terrainValidGrid[idx] = true;
                }
            }
        }

        /// <summary>
        /// 将雷达屏幕上的归一化坐标 (-1..+1, -1..+1) 映射回世界坐标，并向下探测地形高度。
        /// </summary>
        public Vector3 RadarNormalizedToWorldPoint(float nx, float nz, float rangeMeters)
        {
            Vector3 origin = transform.position;
            Vector3 fwd = transform.forward;
            fwd.y = 0f;
            if (fwd.sqrMagnitude < 0.0001f) fwd = Vector3.forward;
            fwd.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, fwd).normalized;

            Vector3 flat = origin + (right * nx + fwd * nz) * rangeMeters;
            ushort myShipId = RaftGameFacade.GetShipId(transform);
            int queryMask = _terrainMask | LayerMasks.MASK_Block.value;
            RaycastHit[] hits = Physics.RaycastAll(new Vector3(flat.x, 180f, flat.z), Vector3.down, 240f, queryMask, QueryTriggerInteraction.Ignore);
            if (hits != null && hits.Length > 0)
            {
                float bestDist = float.MaxValue;
                Vector3 bestPoint = Vector3.zero;
                bool found = false;
                for (int i = 0; i < hits.Length; i++)
                {
                    RaycastHit h = hits[i];
                    if (h.collider != null && ShipContextCompat.GetShipId(h.collider.transform) == myShipId)
                    {
                        continue;
                    }
                    if (h.distance < bestDist)
                    {
                        bestDist = h.distance;
                        bestPoint = h.point;
                        found = true;
                    }
                }
                if (found)
                {
                    return bestPoint;
                }
            }
            return new Vector3(flat.x, 0.5f, flat.z);
        }

        private void UpdateVisuals(float dt)
        {
            if (!RuntimeServices.HasClient)
            {
                return;
            }
            if (topScannerPivot != null && IsRunning && dt > 0f)
            {
                topScannerPivot.Rotate(Vector3.up, 38f * dt, Space.Self);
            }

            Color baseCol;
            Color emisCol;
            if (_isGridTripped)
            {
                float flash = Mathf.PingPong(Time.time * 6f, 1f) > 0.5f ? 1f : 0.15f;
                baseCol = new Color(1.0f, 0.22f, 0.08f, 1f);
                emisCol = new Color(1.0f, 0.18f, 0.04f, 1f) * (1.25f * flash);
            }
            else if (IsRunning)
            {
                float pulse = 0.86f + 0.14f * Mathf.Sin(Time.time * 2.4f);
                baseCol = new Color(0.14f, 0.94f, 0.80f, 1f);
                emisCol = new Color(0.10f, 0.84f, 0.76f, 1f) * (1.15f * pulse);
            }
            else if (_isPowered)
            {
                baseCol = new Color(0.95f, 0.72f, 0.18f, 1f);
                emisCol = new Color(0.45f, 0.32f, 0.06f, 1f);
            }
            else
            {
                baseCol = new Color(0.32f, 0.12f, 0.12f, 1f);
                emisCol = new Color(0.10f, 0.02f, 0.02f, 1f);
            }

            ApplyGlowMaterial(_indicatorMat, baseCol, emisCol);
            ApplyGlowMaterial(_localLedMat, baseCol, emisCol);

            if (_arrayTrimMat != null)
            {
                if (IsRunning)
                {
                    float shimmer = 0.80f + 0.20f * Mathf.Sin(Time.time * 3.1f);
                    ApplyGlowMaterial(_arrayTrimMat, new Color(0.14f, 0.88f, 0.96f, 1f), new Color(0.10f, 0.78f, 0.96f, 1f) * (1.15f * shimmer));
                }
                else if (_isGridTripped)
                {
                    float flash = Mathf.PingPong(Time.time * 6f, 1f) > 0.5f ? 1f : 0.1f;
                    ApplyGlowMaterial(_arrayTrimMat, new Color(0.95f, 0.20f, 0.08f, 1f), new Color(0.95f, 0.15f, 0.04f, 1f) * flash);
                }
                else
                {
                    ApplyGlowMaterial(_arrayTrimMat, new Color(0.14f, 0.18f, 0.22f, 1f), Color.black);
                }
            }
        }

        private static void ApplyGlowMaterial(Material mat, Color baseCol, Color emisCol)
        {
            if (mat == null) return;
            if (mat.HasProperty("_Color")) mat.color = baseCol;
            if (mat.HasProperty("_EmissionColor"))
            {
                mat.SetColor("_EmissionColor", emisCol);
            }
        }

        // =========================================================================
        // IRaycastable：准星 HUD 提示 + E 键开关机/合闸复位（战术操作已分离至独立终端）
        // =========================================================================

        public void OnIsRayed()
        {
            if (!_isPlaced || RaftGameFacade.IsAnyMenuOpen)
            {
                return;
            }

            _isHovered = true;

            if (RaftGameFacade.IsButtonDown("Interact"))
            {
                string fb;
                IndustrialNetworkSync.RequestMachineCommand(this, "toggle", null, out fb);
            }

            RaftGameFacade.ShowInteractPrompt(_switchOn
                ? LocalizationStore.T("hud.radar.prompt_off")
                : LocalizationStore.T("hud.radar.prompt_on"));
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

        // =========================================================================
        // 原版岛屿 / 生物中文名与分类映射
        // =========================================================================

        public static bool IsStoryLandmarkType(ChunkPointType type)
        {
            return type == ChunkPointType.Landmark_RadioTower
                || type == ChunkPointType.Landmark_Vasagatan
                || type == ChunkPointType.Landmark_Balboa
                || type == ChunkPointType.Landmark_CaravanIsland
                || type == ChunkPointType.Landmark_Tangaroa
                || type == ChunkPointType.Landmark_VarunaPoint
                || type == ChunkPointType.Landmark_Temperance
                || type == ChunkPointType.Landmark_Utopia;
        }

        public static string GetFrequencyCodeForChunkType(ChunkPointType type)
        {
            if (RecieverFrequency.AllFrequencies == null)
            {
                return string.Empty;
            }
            for (int i = 0; i < RecieverFrequency.AllFrequencies.Length; i++)
            {
                RecieverFrequency f = RecieverFrequency.AllFrequencies[i];
                if (f != null && f.chunkPointType == type && f.numbers != null && f.numbers.Length >= 4)
                {
                    return string.Format("{0}{1}{2}{3}", f.numbers[0], f.numbers[1], f.numbers[2], f.numbers[3]);
                }
            }
            return string.Empty;
        }

        public static string GetIslandDisplayName(ChunkPointType type)
        {
            switch (type)
            {
                case ChunkPointType.Landmark_Small: return LocalizationStore.T("radar.island.small");
                case ChunkPointType.Landmark_Big: return LocalizationStore.T("radar.island.big");
                case ChunkPointType.Landmark_Pilot: return LocalizationStore.T("radar.island.pilot");
                case ChunkPointType.Landmark_FloatingRaft: return LocalizationStore.T("radar.island.floating_raft");
                case ChunkPointType.Landmark_Boat: return LocalizationStore.T("radar.island.boat");
                case ChunkPointType.Landmark_RadioTower: return LocalizationStore.T("radar.island.radio_tower");
                case ChunkPointType.Landmark_Vasagatan: return LocalizationStore.T("radar.island.vasagatan");
                case ChunkPointType.Landmark_Balboa: return LocalizationStore.T("radar.island.balboa");
                case ChunkPointType.Landmark_CaravanIsland: return LocalizationStore.T("radar.island.caravan");
                case ChunkPointType.Landmark_Tangaroa: return LocalizationStore.T("radar.island.tangaroa");
                case ChunkPointType.Landmark_VarunaPoint: return LocalizationStore.T("radar.island.varuna");
                case ChunkPointType.Landmark_Temperance: return LocalizationStore.T("radar.island.temperance");
                case ChunkPointType.Landmark_Utopia: return LocalizationStore.T("radar.island.utopia");
                default: return type.ToString();
            }
        }

        private static bool IsFriendlyNpcType(AI_NetworkBehaviourType type)
        {
            int val = (int)type;
            return val >= 32 || type == AI_NetworkBehaviourType.ButlerBot;
        }

        private static string GetBioDisplayName(AI_NetworkBehaviourType type, out RadarBioCategory category)
        {
            switch (type)
            {
                case AI_NetworkBehaviourType.Shark:
                    category = RadarBioCategory.Hostile; return LocalizationStore.T("radar.bio.shark");
                case AI_NetworkBehaviourType.Boar:
                    category = RadarBioCategory.Hostile; return LocalizationStore.T("radar.bio.boar");
                case AI_NetworkBehaviourType.StoneBird:
                case AI_NetworkBehaviourType.StoneBird_Caravan:
                    category = RadarBioCategory.Hostile; return LocalizationStore.T("radar.bio.stone_bird");
                case AI_NetworkBehaviourType.PufferFish:
                    category = RadarBioCategory.Hostile; return LocalizationStore.T("radar.bio.puffer_fish");
                case AI_NetworkBehaviourType.Bear:
                    category = RadarBioCategory.Hostile; return LocalizationStore.T("radar.bio.bear");
                case AI_NetworkBehaviourType.PolarBear:
                    category = RadarBioCategory.Hostile; return LocalizationStore.T("radar.bio.polar_bear");
                case AI_NetworkBehaviourType.Rat:
                case AI_NetworkBehaviourType.Rat_Tangaroa:
                    category = RadarBioCategory.Hostile; return LocalizationStore.T("radar.bio.rat");
                case AI_NetworkBehaviourType.AnglerFish:
                    category = RadarBioCategory.Hostile; return LocalizationStore.T("radar.bio.angler_fish");
                case AI_NetworkBehaviourType.Hyena:
                    category = RadarBioCategory.Hostile; return LocalizationStore.T("radar.bio.hyena");
                case AI_NetworkBehaviourType.Roach:
                    category = RadarBioCategory.Hostile; return LocalizationStore.T("radar.bio.roach");
                case AI_NetworkBehaviourType.BugSwarm_Bee:
                    category = RadarBioCategory.Hostile; return LocalizationStore.T("radar.bio.bee_swarm");
                case AI_NetworkBehaviourType.MamaBear:
                    category = RadarBioCategory.Boss; return LocalizationStore.T("radar.bio.mama_bear");
                case AI_NetworkBehaviourType.HyenaBoss:
                    category = RadarBioCategory.Boss; return LocalizationStore.T("radar.bio.hyena_boss");
                case AI_NetworkBehaviourType.Boss_Varuna:
                    category = RadarBioCategory.Boss; return LocalizationStore.T("radar.bio.boss_varuna");
                case AI_NetworkBehaviourType.Llama:
                    category = RadarBioCategory.Wildlife; return LocalizationStore.T("radar.bio.llama");
                case AI_NetworkBehaviourType.Goat:
                    category = RadarBioCategory.Wildlife; return LocalizationStore.T("radar.bio.goat");
                case AI_NetworkBehaviourType.Chicken:
                    category = RadarBioCategory.Wildlife; return LocalizationStore.T("radar.bio.chicken");
                case AI_NetworkBehaviourType.Pig:
                    category = RadarBioCategory.Wildlife; return LocalizationStore.T("radar.bio.pig");
                case AI_NetworkBehaviourType.Dolphin:
                    category = RadarBioCategory.Wildlife; return LocalizationStore.T("radar.bio.dolphin");
                case AI_NetworkBehaviourType.Whale:
                    category = RadarBioCategory.Wildlife; return LocalizationStore.T("radar.bio.whale");
                case AI_NetworkBehaviourType.Turtle:
                    category = RadarBioCategory.Wildlife; return LocalizationStore.T("radar.bio.turtle");
                case AI_NetworkBehaviourType.Stingray:
                    category = RadarBioCategory.Wildlife; return LocalizationStore.T("radar.bio.stingray");
                case AI_NetworkBehaviourType.Puffin:
                case AI_NetworkBehaviourType.BirdPack:
                    category = RadarBioCategory.Bird; return LocalizationStore.T("radar.bio.bird");
                default:
                    category = RadarBioCategory.Wildlife; return type.ToString();
            }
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
    }
}
