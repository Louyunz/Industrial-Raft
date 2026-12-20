using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using IndustrialRaft.Compat;
using IndustrialRaft.Core;
using IndustrialRaft.Systems;
using UnityEngine;

namespace IndustrialRaft.Machines
{
    /// <summary>
    /// 独立式军用相控阵雷达终端与阳离子炮火控台（29028，约 2×1 甲板、1 层高，额定 40W）：
    /// 彻底移除 2D 弹窗 UI，全部通过 3D 控制台的 22 组实体按钮/旋钮/保险护罩 + 主 PPI 可点击雷达屏直接操控，
    /// 并在三联 MFD 屏幕上以高对比度军用像素图形实时渲染 PPI 扫描屏、频率导航屏与阳离子炮火控遥测屏。
    /// </summary>
    public class RadarTerminalNode : MonoBehaviour, IRaycastable, IStatefulMachine
    {
        public const string TypeId = "RTERM";
        public const float RatedPowerW = 40f;
        public const string ControlManifestResource = "IndustrialRaft.Assets.radar_terminal_instruments.txt";

        private const int ScopeSize = 256;
        private const int AuxW = 192;
        private const int AuxH = 224;

        private static readonly List<RadarTerminalNode> ActiveTerminals = new List<RadarTerminalNode>();
        private static readonly float[] StandardRanges = new float[] { 250f, 500f, 1500f, 3000f };
        private static readonly float[] TerrainRanges = new float[] { 150f, 300f, 500f };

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
        private bool _weaponsArmed;
        private float _armGuardAngleDeg;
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

        // 左右副屏多页军用 MFD 状态
        private LeftMfdPage _leftPage = LeftMfdPage.Nav;
        private RightMfdPage _rightPage = RightMfdPage.Fire;
        private BioThreatFilter _bioFilter = BioThreatFilter.All;

        private string _fireShortStatus = "READY";
        private float _fireStatusTimer;
        private string _leftShortStatus = "OK";
        private float _leftStatusTimer;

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

        private bool _isHovered;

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
            }
        }

        private void EnsureLinkedRadar()
        {
            if (_linkedRadar != null && _linkedRadar.IsPlaced)
            {
                return;
            }
            _linkedRadar = PhasedArrayRadarNode.FindPreferredRadar(transform.position);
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
            Assembly asm = Assembly.GetExecutingAssembly();
            Stream stream = asm.GetManifestResourceStream(ControlManifestResource);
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
                Renderer rend = pivot.GetComponentInChildren<Renderer>(true);
                ControlRigRuntime rig = new ControlRigRuntime();
                rig.ControlId = e.ControlId;
                rig.Pivot = pivot;
                rig.BaseLocalPos = pivot.localPosition;
                rig.BaseLocalRot = pivot.localRotation;
                rig.LocalAxis = e.LocalAxis;
                rig.Rend = rend;
                rig.Mat = rend != null ? rend.material : null;
                _controlRigs[e.ControlId] = rig;
            }
        }

        // =========================================================================
        // IStatefulMachine 实现
        // =========================================================================

        public string MachineTypeId { get { return TypeId; } }
        public Transform MachineTransform { get { return transform; } }

        public void WriteState(Dictionary<string, string> data)
        {
            data["on"] = _switchOn ? "1" : "0";
            data["arm"] = _weaponsArmed ? "1" : "0";
        }

        public void ApplyState(Dictionary<string, string> data)
        {
            if (data == null) return;
            _switchOn = StateCodec.GetBool(data, "on", _switchOn);
            _weaponsArmed = StateCodec.GetBool(data, "arm", _weaponsArmed);
            if (!IsRunning) _weaponsArmed = false;
            if (_isPlaced)
            {
                RedrawMainScopeTexture();
                RedrawLeftNavTexture();
                RedrawRightFireTexture();
                UpdateVisuals(0f);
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
                feedback = _switchOn ? "相控阵雷达终端已开机" : "相控阵雷达终端已关机";
                return true;
            }
            if (command == "toggle_arm")
            {
                if (!IsRunning)
                {
                    _weaponsArmed = false;
                    feedback = "终端未运行，无法解除武器保险";
                    return true;
                }
                _weaponsArmed = !_weaponsArmed;
                feedback = _weaponsArmed ? "武器保险护罩已掀开：阳离子炮火控已解除保险 (ARMED)！" : "武器保险护罩已盖下：火控已上锁 (SAFE)";
                return true;
            }
            return false;
        }

        // =========================================================================
        // 物理军用控件交互逻辑（22 组实体键 + 主 PPI 屏幕直点）
        // =========================================================================

        public string GetStatusLabel()
        {
            if (_isGridTripped)
            {
                return "相控阵雷达终端 [电网跳闸] | 对准绿色主电源键按 E 合闸复位";
            }
            if (!_switchOn)
            {
                return "相控阵雷达终端 [已关机] | 对准左侧绿色电源键按 E 开机";
            }
            if (!_isPowered)
            {
                return string.Format("相控阵雷达终端 [电力不足 需 {0:0}W]", RatedPowerW);
            }

            EnsureLinkedRadar();
            if (_linkedRadar == null)
            {
                return "相控阵雷达终端 [在线 40W | 未检测到雷达] | 请在甲板建造【相控阵雷达】并通电";
            }
            if (!_linkedRadar.IsRunning)
            {
                return "相控阵雷达终端 [在线 40W | 雷达离线] | 按主屏右下橙键远程开启雷达";
            }
            return string.Format(
                "CIC 战术雷达终端 [频率 #{0} | 岛屿 {1} | 生物 {2}] | 请直接瞄准按钮/旋钮/雷达屏按 E 操控",
                _linkedRadar.GetFrequencyString(), _linkedRadar.IslandContacts.Count, _linkedRadar.BioContacts.Count);
        }

        public string GetControlPrompt(string ctrlId)
        {
            EnsureLinkedRadar();
            switch (ctrlId)
            {
                case "TermPower":
                    if (_isGridTripped) return "[终端主电源键] 电网过载跳闸 | 按 E 合闸复位";
                    return _switchOn
                        ? string.Format("[终端主电源键] 状态: {0} | 按 E 关闭终端", _isPowered ? "在线 40W" : "缺电(需40W)")
                        : "[终端主电源键] 状态: 已关机 | 按 E 开启终端";

                case "FreqDial_0":
                case "FreqDial_1":
                case "FreqDial_2":
                case "FreqDial_3":
                {
                    int idx = ctrlId[ctrlId.Length - 1] - '0';
                    if (_linkedRadar == null) return string.Format("[频率旋钮 #{0}] 未检测到相控阵雷达", idx + 1);
                    int[] f = _linkedRadar.GetFrequencyCopy();
                    return string.Format("[频率旋钮 #{0}] 当前位: {1} (总频 #{2}) | 按 E +1 / Shift+E -1", idx + 1, f[idx], _linkedRadar.GetFrequencyString());
                }

                case "FreqPreset":
                {
                    if (_linkedRadar == null) return "[剧情频段快捷调谐键] 未检测到相控阵雷达";
                    ChunkPointType matched;
                    string cur = _linkedRadar.IsCurrentFrequencyUnlockedAndValid(out matched)
                        ? ("已锁定 " + PhasedArrayRadarNode.GetIslandDisplayName(matched))
                        : ("当前 #" + _linkedRadar.GetFrequencyString());
                    return "[剧情频段快捷调谐键] " + cur + " | 按 E 切换下一已解锁剧情频率";
                }

                case "ModeCombined":
                    return BuildModePrompt("综合战术", RadarDisplayMode.Combined);
                case "ModeIsland":
                    return BuildModePrompt("岛屿导航", RadarDisplayMode.IslandNav);
                case "ModeBio":
                    return BuildModePrompt("生物追踪", RadarDisplayMode.BioTrack);
                case "ModeTerrain":
                    return BuildModePrompt("地形测绘", RadarDisplayMode.Terrain);

                case "RangeCycle":
                    return string.Format("[MFD 量程键] 当前量程: {0:0}m | 按 E 切换量程", GetEffectiveScopeRange());

                case "RescanTerrain":
                    return "[MFD 地形重扫键] 按 E 清空并重新扫描周边地形高程";

                case "NextRadar":
                {
                    List<PhasedArrayRadarNode> list = PhasedArrayRadarNode.GetActiveRadarsSnapshot();
                    int idx = _linkedRadar != null ? list.IndexOf(_linkedRadar) : -1;
                    return string.Format("[MFD 雷达切换键] 当前链入: #{0}/{1} | 按 E 切换至下一座相控阵雷达",
                        idx >= 0 ? (idx + 1) : 0, list.Count);
                }

                case "RemoteRadarPower":
                {
                    if (_linkedRadar == null) return "[MFD 远程雷达电源键] 未检测到相控阵雷达";
                    if (_linkedRadar.IsGridTripped) return "[MFD 远程雷达电源键] 雷达电网跳闸 | 按 E 远程合闸复位";
                    string st = !_linkedRadar.IsSwitchOn ? "已关机" : (_linkedRadar.IsPowered ? "在线 160W" : "缺电(160W)");
                    return string.Format("[MFD 远程雷达电源键] 雷达状态: {0} | 按 E 远程{1}", st, _linkedRadar.IsSwitchOn ? "关机" : "开机");
                }

                case "Trackball":
                    return "[军用轨迹球] " + GetTargetSummaryShort() + " | 按 E 锁定最近敌对/生物目标";

                case "TargetPrev":
                    return "[上一生物目标键] " + GetTargetSummaryShort() + " | 按 E 切换上一目标";

                case "TargetClear":
                    return "[清除锁定键] " + GetTargetSummaryShort() + " | 按 E 清除当前火控锁定";

                case "TargetNext":
                    return "[下一生物目标键] " + GetTargetSummaryShort() + " | 按 E 切换下一目标";

                case "ArmGuard":
                    return _weaponsArmed
                        ? "[红色武器保险护罩] 已掀开 (ARMED - 火控解除保险！) | 按 E 盖下护罩上锁"
                        : "[红色武器保险护罩] 已锁定 (SAFE) | 按 E 掀开护罩解除阳离子炮发射保险";

                case "CannonSelect":
                {
                    List<CationCannonNode> cannons = CationCannonNode.GetActiveCannonsSnapshot();
                    string sel = (_selectedCannonIndex < 0 || _selectedCannonIndex >= cannons.Count)
                        ? "自动分配就绪炮塔"
                        : string.Format("指定阳离子炮 #{0} ({1})", _selectedCannonIndex + 1, cannons[_selectedCannonIndex].GetCompactStatusText());
                    return string.Format("[炮塔选择键] 当前: {0} (共 {1} 门) | 按 E 轮换", sel, cannons.Count);
                }

                case "FireSingle":
                    return _weaponsArmed
                        ? string.Format("[单炮发射键 (FIRE)] 目标: {0} | 按 E 下达单炮阳离子打击！", GetTargetSummaryShort())
                        : "[单炮发射键 (FIRE)] 武器保险未解除！请先按左侧红色武器保险护罩掀开保险";

                case "FireSalvo":
                    return _weaponsArmed
                        ? string.Format("[全舰齐射键 (SALVO)] 目标: {0} | 按 E 全舰阳离子炮齐射！", GetTargetSummaryShort())
                        : "[全舰齐射键 (SALVO)] 武器保险未解除！请先按左侧红色武器保险护罩掀开保险";

                case "PpiScreen":
                    if (!IsDataLinkActive) return "[主 PPI 战术雷达屏] 数据链离线（请确保终端 40W 与雷达 160W 均已通电开机）";
                    return string.Format("[主 PPI 战术雷达屏] {0} {1:0}m | 按 E 锁定准星处生物或标记轰炸坐标",
                        GetModeCnName(_linkedRadar.DisplayMode), GetEffectiveScopeRange());

                case "LeftPageNav":
                    return "[左屏页键: NAV 导航与频率] " + (_leftPage == LeftMfdPage.Nav ? "当前页" : "按 E 切换至此页");
                case "LeftPageGrid":
                    return "[左屏页键: GRID 全船电网监控] " + (_leftPage == LeftMfdPage.Grid ? "当前页" : "按 E 查看全船发电/储能/跳闸并远程合闸与控灯");
                case "LeftPageShip":
                    return "[左屏页键: SHIP 推进与工业产线] " + (_leftPage == LeftMfdPage.Ship ? "当前页" : "按 E 远程启停/换向全船电推并查看工业产线");

                case "LeftActionA":
                    if (_leftPage == LeftMfdPage.Nav) return "[左屏功能键 A: 剧情调频] 按 E 切换下一已解锁剧情频率";
                    if (_leftPage == LeftMfdPage.Grid) return "[左屏功能键 A: 全船合闸复位] 按 E 一键复位全木筏所有跳闸电网";
                    return "[左屏功能键 A: 全舰电推启停] 按 E 远程统一启动/停止所有重型电动推进引擎";

                case "LeftActionB":
                    if (_leftPage == LeftMfdPage.Nav) return "[左屏功能键 B: 立即重扫] 按 E 强制刷新雷达岛屿与生物扫描";
                    if (_leftPage == LeftMfdPage.Grid) return "[左屏功能键 B: 全船照明总控] 按 E 一键统一开关全木筏工业电灯";
                    return "[左屏功能键 B: 全舰电推换向] 按 E 远程切换全船重型电推前进/倒船";

                case "LeftScreen":
                    if (_leftPage == LeftMfdPage.Nav) return "[左副屏: 导航与频率 (NAV)] 按 E 切至下一页 (电网监控 GRID)";
                    if (_leftPage == LeftMfdPage.Grid) return "[左副屏: 全船电网总控 (GRID)] 按 E 切至下一页 (推进产线 SHIP)";
                    return "[左副屏: 推进与工业产线 (SHIP)] 按 E 切回导航页 (NAV)";

                case "RightPageFire":
                    return "[右屏页键: FIRE 综合火控] " + (_rightPage == RightMfdPage.Fire ? "当前页" : "按 E 切换至阳离子炮综合火控页");
                case "RightPageBio":
                    return "[右屏页键: BIO 生物威胁表] " + (_rightPage == RightMfdPage.BioList ? "当前页" : "按 E 查看 500m 分类生物威胁列表并直点锁定");
                case "RightPageGuns":
                    return "[右屏页键: GUNS 炮塔战备电源] " + (_rightPage == RightMfdPage.GunBay ? "当前页" : "按 E 逐门监控并远程开关阳离子炮电源");

                case "RightActionA":
                    if (_rightPage == RightMfdPage.Fire) return "[右屏功能键 A: 炮塔选择] 按 E 轮换 AUTO / 指定单门阳离子炮";
                    if (_rightPage == RightMfdPage.BioList) return string.Format("[右屏功能键 A: 生物威胁过滤] 当前: {0} | 按 E 切换 (全部/敌对+Boss/仅Boss)", GetBioFilterCnName());
                    return "[右屏功能键 A: 选中炮塔电源] 按 E 远程开关当前选中阳离子炮电源（AUTO 时开关全舰）";

                case "RightActionB":
                    if (_rightPage == RightMfdPage.Fire) return "[右屏功能键 B: 清除锁定] 按 E 清除当前生物锁定或轰炸坐标";
                    if (_rightPage == RightMfdPage.BioList) return "[右屏功能键 B: 锁定最高威胁] 按 E 按当前过滤一键锁定最高威胁生物";
                    return "[右屏功能键 B: 全舰炮塔战备] 按 E 一键开启/关闭全舰所有阳离子炮（省电/备战）";

                case "RightScreen":
                    if (_rightPage == RightMfdPage.BioList) return "[右副屏: 500m 生物威胁表 (BIO)] 直接瞄准屏幕某一行生物按 E 立即锁定！";
                    if (_rightPage == RightMfdPage.GunBay) return "[右副屏: 阳离子炮电源舱 (GUNS)] 对准某门炮按 E 选中 / Shift+E 远程开关该炮电源";
                    return "[右副屏: 综合火控 (FIRE)] 对准某门炮按 E 选中该炮 / 点顶部切至生物列表";

                default:
                    return GetStatusLabel();
            }
        }

        private string BuildModePrompt(string modeCn, RadarDisplayMode mode)
        {
            if (_linkedRadar == null) return string.Format("[MFD 模式键: {0}] 未检测到雷达", modeCn);
            bool active = _linkedRadar.DisplayMode == mode;
            return active
                ? string.Format("[MFD 模式键: {0}] 当前已激活", modeCn)
                : string.Format("[MFD 模式键: {0}] 按 E 切换至此模式", modeCn);
        }

        public string HandleControlInteract(string ctrlId, bool shiftHeld)
        {
            TriggerControlPressAnim(ctrlId);
            EnsureLinkedRadar();

            if (ctrlId == "TermPower")
            {
                if (_isGridTripped)
                {
                    string msg;
                    IndustrialNetworkSync.RequestBreakerReset(PowerEndpoint.FromRadarTerminal(this), out msg);
                    return msg;
                }
                string fb;
                IndustrialNetworkSync.RequestMachineCommand(this, "toggle", null, out fb);
                RedrawAllScreensNow();
                return !string.IsNullOrEmpty(fb) ? fb : (_switchOn ? "相控阵雷达终端已开机" : "相控阵雷达终端已关机");
            }

            if (!IsRunning)
            {
                return _isGridTripped
                    ? "终端电网过载跳闸：请先按左侧绿色电源键合闸复位"
                    : (!_switchOn ? "终端已关机：请先按左侧绿色电源键开机" : "终端供电不足（需 40W）");
            }

            if (ctrlId == "ArmGuard")
            {
                string fb;
                IndustrialNetworkSync.RequestMachineCommand(this, "toggle_arm", null, out fb);
                SetFireShortStatus(_weaponsArmed ? "ARMED" : "SAFE");
                RedrawRightFireTexture();
                return fb;
            }

            if (ctrlId == "NextRadar")
            {
                List<PhasedArrayRadarNode> list = PhasedArrayRadarNode.GetActiveRadarsSnapshot();
                if (list.Count == 0) return "木筏上尚未部署任何相控阵雷达";
                int idx = _linkedRadar != null ? list.IndexOf(_linkedRadar) : -1;
                _linkedRadar = list[(idx + 1) % list.Count];
                if (_linkedRadar.IsRunning) _linkedRadar.ForceRefreshScans();
                RedrawAllScreensNow();
                return string.Format("已切换至相控阵雷达 #{0}/{1}", list.IndexOf(_linkedRadar) + 1, list.Count);
            }

            if (ctrlId == "RemoteRadarPower")
            {
                if (_linkedRadar == null) return "未检测到相控阵雷达";
                if (_linkedRadar.IsGridTripped)
                {
                    string msg;
                    IndustrialNetworkSync.RequestBreakerReset(PowerEndpoint.FromPhasedArrayRadar(_linkedRadar), out msg);
                    RedrawAllScreensNow();
                    return msg;
                }
                string fb;
                IndustrialNetworkSync.RequestMachineCommand(_linkedRadar, "toggle", null, out fb);
                RedrawAllScreensNow();
                return !string.IsNullOrEmpty(fb) ? fb : "已切换远程雷达电源";
            }

            if (ctrlId.StartsWith("FreqDial_"))
            {
                if (_linkedRadar == null) return "未检测到相控阵雷达";
                int digitIdx = ctrlId[ctrlId.Length - 1] - '0';
                int[] freq = _linkedRadar.GetFrequencyCopy();
                freq[digitIdx] = (freq[digitIdx] + (shiftHeld ? 9 : 1)) % 10;
                return SendRadarFrequency(freq);
            }

            if (ctrlId == "FreqPreset")
            {
                if (_linkedRadar == null) return "未检测到相控阵雷达";
                return CycleUnlockedStoryFrequency(shiftHeld);
            }

            if (ctrlId == "ModeCombined") return SetRadarMode(RadarDisplayMode.Combined, "综合战术");
            if (ctrlId == "ModeIsland") return SetRadarMode(RadarDisplayMode.IslandNav, "岛屿导航");
            if (ctrlId == "ModeBio") return SetRadarMode(RadarDisplayMode.BioTrack, "生物追踪");
            if (ctrlId == "ModeTerrain") return SetRadarMode(RadarDisplayMode.Terrain, "地形测绘");

            if (ctrlId == "RangeCycle")
            {
                if (_linkedRadar == null) return "未检测到相控阵雷达";
                if (_linkedRadar.DisplayMode == RadarDisplayMode.Terrain)
                {
                    float next = NextInCycle(TerrainRanges, _linkedRadar.TerrainScanRadius, shiftHeld);
                    _linkedRadar.TerrainScanRadius = next;
                    RedrawMainScopeTexture();
                    return string.Format("地形测绘量程已切换至 {0:0}m", next);
                }
                else
                {
                    float next = NextInCycle(StandardRanges, _linkedRadar.DisplayRange, shiftHeld);
                    _linkedRadar.DisplayRange = next;
                    RedrawMainScopeTexture();
                    return string.Format("雷达扫描量程已切换至 {0:0}m", next);
                }
            }

            if (ctrlId == "RescanTerrain")
            {
                if (_linkedRadar == null) return "未检测到相控阵雷达";
                _linkedRadar.ResetTerrainGrid();
                RedrawMainScopeTexture();
                return "已启动周边地形高程重新测绘";
            }

            if (ctrlId == "Trackball")
            {
                return LockNearestHostileOrBio();
            }
            if (ctrlId == "TargetPrev")
            {
                return CycleBioTarget(-1);
            }
            if (ctrlId == "TargetNext")
            {
                return CycleBioTarget(1);
            }
            if (ctrlId == "TargetClear")
            {
                _hasSelectedEntity = false;
                _hasMarkedWorldPos = false;
                _selectedEntityName = string.Empty;
                _markedCoordLabel = string.Empty;
                SetFireShortStatus("CLEARED");
                RedrawMainScopeTexture();
                RedrawRightFireTexture();
                return "已清除当前火控锁定与标记坐标";
            }

            if (ctrlId == "CannonSelect")
            {
                List<CationCannonNode> cannons = CationCannonNode.GetActiveCannonsSnapshot();
                if (cannons.Count == 0)
                {
                    _selectedCannonIndex = -1;
                    return "木筏上尚未部署舰载阳离子炮";
                }
                _selectedCannonIndex++;
                if (_selectedCannonIndex >= cannons.Count) _selectedCannonIndex = -1;
                RedrawRightFireTexture();
                return _selectedCannonIndex < 0
                    ? "炮塔分配：自动选择就绪阳离子炮"
                    : string.Format("炮塔分配：指定阳离子炮 #{0}", _selectedCannonIndex + 1);
            }

            if (ctrlId == "FireSingle")
            {
                return ExecuteFireCommand(false);
            }
            if (ctrlId == "FireSalvo")
            {
                return ExecuteFireCommand(true);
            }

            // ===== 左副屏（NAV / GRID / SHIP）页面与快捷操控 =====
            if (ctrlId == "LeftPageNav") { _leftPage = LeftMfdPage.Nav; RedrawLeftNavTexture(); return "左屏已切换至: 导航与频率 (NAV)"; }
            if (ctrlId == "LeftPageGrid") { _leftPage = LeftMfdPage.Grid; RedrawLeftNavTexture(); return "左屏已切换至: 全船电网总控 (GRID)"; }
            if (ctrlId == "LeftPageShip") { _leftPage = LeftMfdPage.Ship; RedrawLeftNavTexture(); return "左屏已切换至: 推进与工业产线 (SHIP)"; }

            if (ctrlId == "LeftActionA")
            {
                if (_leftPage == LeftMfdPage.Nav)
                {
                    if (_linkedRadar == null) return "未检测到相控阵雷达";
                    return CycleUnlockedStoryFrequency(shiftHeld);
                }
                if (_leftPage == LeftMfdPage.Grid)
                {
                    return ExecuteFleetBreakerReset();
                }
                return ExecuteFleetEnginesToggle();
            }

            if (ctrlId == "LeftActionB")
            {
                if (_leftPage == LeftMfdPage.Nav)
                {
                    if (_linkedRadar == null || !_linkedRadar.IsRunning) return "相控阵雷达离线，无法扫描";
                    _linkedRadar.ForceRefreshScans();
                    RedrawAllScreensNow();
                    SetLeftShortStatus("SCANNED");
                    return "已强制刷新相控阵雷达岛屿与生物目标扫描";
                }
                if (_leftPage == LeftMfdPage.Grid)
                {
                    return ExecuteFleetLightsToggle();
                }
                return ExecuteFleetEnginesReverse();
            }

            // ===== 右副屏（FIRE / BIO / GUNS）页面与快捷操控 =====
            if (ctrlId == "RightPageFire") { _rightPage = RightMfdPage.Fire; RedrawRightFireTexture(); return "右屏已切换至: 综合火控总览 (FIRE)"; }
            if (ctrlId == "RightPageBio") { _rightPage = RightMfdPage.BioList; RedrawRightFireTexture(); return "右屏已切换至: 500m 生物威胁表 (BIO)"; }
            if (ctrlId == "RightPageGuns") { _rightPage = RightMfdPage.GunBay; RedrawRightFireTexture(); return "右屏已切换至: 阳离子炮电源战备 (GUNS)"; }

            if (ctrlId == "RightActionA")
            {
                if (_rightPage == RightMfdPage.Fire)
                {
                    return HandleControlInteract("CannonSelect", shiftHeld);
                }
                if (_rightPage == RightMfdPage.BioList)
                {
                    _bioFilter = (BioThreatFilter)(((int)_bioFilter + 1) % 3);
                    RedrawRightFireTexture();
                    return "生物目标过滤已切换为: " + GetBioFilterCnName();
                }
                return ExecuteCannonPowerToggle(false);
            }

            if (ctrlId == "RightActionB")
            {
                if (_rightPage == RightMfdPage.Fire)
                {
                    return HandleControlInteract("TargetClear", shiftHeld);
                }
                if (_rightPage == RightMfdPage.BioList)
                {
                    return LockNearestHostileOrBio();
                }
                return ExecuteCannonPowerToggle(true);
            }

            return GetStatusLabel();
        }

        public string HandlePpiScreenClick(float nx, float nz, bool shiftHeld)
        {
            if (!IsDataLinkActive)
            {
                return "数据链离线：请先确保终端 (40W) 与相控阵雷达 (160W) 均在线运行";
            }

            float activeRange = GetEffectiveScopeRange();
            // 推动实体轨迹球朝点击方向转动
            _trackballTargetEuler += new Vector3(nz * 65f, 0f, -nx * 65f);

            // 1. 优先锁定点击点附近的生物光点
            List<RadarBioContact> bios = _linkedRadar.BioContacts;
            float bestDistSq = 0.018f;
            int bestIdx = -1;
            for (int i = 0; i < bios.Count; i++)
            {
                RadarBioContact b = bios[i];
                if (b.Distance > activeRange) continue;
                float rad = b.RelativeBearingDeg * Mathf.Deg2Rad;
                float bx = Mathf.Sin(rad) * (b.Distance / activeRange);
                float bz = Mathf.Cos(rad) * (b.Distance / activeRange);
                float dsq = (bx - nx) * (bx - nx) + (bz - nz) * (bz - nz);
                if (dsq < bestDistSq)
                {
                    bestDistSq = dsq;
                    bestIdx = i;
                }
            }

            if (bestIdx >= 0)
            {
                RadarBioContact hit = bios[bestIdx];
                _hasSelectedEntity = true;
                _selectedEntityIndex = hit.EntityObjectIndex;
                _selectedEntityName = hit.DisplayName;
                _hasMarkedWorldPos = false;
                SetFireShortStatus("LOCKED");
                RedrawMainScopeTexture();
                RedrawRightFireTexture();
                return string.Format("PPI 屏直点锁定生物: {0}（距离 {1:0}m，HP {2:0}/{3:0}）",
                    hit.DisplayName, hit.Distance, hit.CurrentHealth, hit.MaxHealth);
            }

            // 2. 否则标记为定点炮击坐标
            Vector3 worldPoint = _linkedRadar.RadarNormalizedToWorldPoint(nx, nz, activeRange);
            float flatDist = Vector2.Distance(
                new Vector2(_linkedRadar.transform.position.x, _linkedRadar.transform.position.z),
                new Vector2(worldPoint.x, worldPoint.z));
            _hasMarkedWorldPos = true;
            _markedWorldPos = worldPoint;
            _hasSelectedEntity = false;
            _markedCoordLabel = string.Format("坐标 {0:0}m (高{1:0.0}m)", flatDist, worldPoint.y);
            SetFireShortStatus("MARKED");
            RedrawMainScopeTexture();
            RedrawRightFireTexture();
            return "PPI 屏已标记定点炮击坐标: " + _markedCoordLabel;
        }

        private string SendRadarFrequency(int[] freq)
        {
            Dictionary<string, string> args = new Dictionary<string, string>(StringComparer.Ordinal);
            args["f0"] = freq[0].ToString();
            args["f1"] = freq[1].ToString();
            args["f2"] = freq[2].ToString();
            args["f3"] = freq[3].ToString();
            string fb;
            IndustrialNetworkSync.RequestMachineCommand(_linkedRadar, "set_freq", args, out fb);
            RedrawLeftNavTexture();
            RedrawMainScopeTexture();
            return !string.IsNullOrEmpty(fb) ? fb : ("频率已调谐至 #" + _linkedRadar.GetFrequencyString());
        }

        private string CycleUnlockedStoryFrequency(bool reverse)
        {
            List<RecieverFrequency> unlocked = new List<RecieverFrequency>();
            if (RecieverFrequency.AllFrequencies != null && NoteBook.unlockedChunkPointType != null)
            {
                for (int i = 0; i < RecieverFrequency.AllFrequencies.Length; i++)
                {
                    RecieverFrequency rf = RecieverFrequency.AllFrequencies[i];
                    if (rf != null && rf.numbers != null && rf.numbers.Length >= 4
                        && NoteBook.unlockedChunkPointType.Contains(rf.chunkPointType))
                    {
                        unlocked.Add(rf);
                    }
                }
            }
            if (unlocked.Count == 0)
            {
                return "笔记本中暂无已解锁的剧情频段";
            }

            RecieverFrequency curMatch = _linkedRadar.GetCurrentMatchingVanillaFrequency();
            int curIdx = curMatch != null ? unlocked.IndexOf(curMatch) : -1;
            int nextIdx = curIdx < 0
                ? 0
                : (curIdx + (reverse ? unlocked.Count - 1 : 1)) % unlocked.Count;
            RecieverFrequency target = unlocked[nextIdx];
            SendRadarFrequency(target.numbers);
            return string.Format("已调谐至剧情频段: {0} (#{1}{2}{3}{4})",
                PhasedArrayRadarNode.GetIslandDisplayName(target.chunkPointType),
                target.numbers[0], target.numbers[1], target.numbers[2], target.numbers[3]);
        }

        private string SetRadarMode(RadarDisplayMode mode, string cnName)
        {
            if (_linkedRadar == null) return "未检测到相控阵雷达";
            _linkedRadar.DisplayMode = mode;
            Dictionary<string, string> args = new Dictionary<string, string>(StringComparer.Ordinal);
            args["mode"] = ((int)mode).ToString();
            string fb;
            IndustrialNetworkSync.RequestMachineCommand(_linkedRadar, "set_mode", args, out fb);
            RedrawMainScopeTexture();
            return "雷达显示模式已切换为: " + cnName;
        }

        public string HandleLeftScreenClick(float normY, bool shiftHeld)
        {
            if (!IsRunning) return "终端离线，请先按左侧绿色电源键开机";
            // 点击左屏本体直接轮换三页（NAV -> GRID -> SHIP），方便快速巡检全舰状态
            int dir = shiftHeld ? 2 : 1;
            _leftPage = (LeftMfdPage)(((int)_leftPage + dir) % 3);
            RedrawLeftNavTexture();
            if (_leftPage == LeftMfdPage.Nav) return "左屏已切换至: 导航与频率 (NAV)";
            if (_leftPage == LeftMfdPage.Grid) return "左屏已切换至: 全船电网总控 (GRID)";
            return "左屏已切换至: 推进与工业产线 (SHIP)";
        }

        public string HandleRightScreenClick(float normY, bool shiftHeld)
        {
            if (!IsRunning) return "终端离线，请先按左侧绿色电源键开机";

            if (_rightPage == RightMfdPage.BioList)
            {
                if (!IsDataLinkActive) return "雷达数据链离线";
                List<RadarBioContact> filtered = GetFilteredBioContacts();
                if (filtered.Count == 0) return "当前过滤条件下 500m 内无生物目标";
                // 生物列表区域 normY 大致在 0.16 .. 0.84 之间，共最多 6 行
                int row = Mathf.FloorToInt(((normY - 0.16f) / 0.68f) * 6f);
                row = Mathf.Clamp(row, 0, filtered.Count - 1);
                return SelectBioContact(filtered[row], row + 1, filtered.Count);
            }

            if (_rightPage == RightMfdPage.GunBay)
            {
                List<CationCannonNode> cannons = CationCannonNode.GetActiveCannonsSnapshot();
                if (cannons.Count == 0) return "木筏上尚未部署舰载阳离子炮";
                int row = Mathf.FloorToInt(((normY - 0.18f) / 0.64f) * 4f);
                row = Mathf.Clamp(row, 0, cannons.Count - 1);
                _selectedCannonIndex = row;
                if (shiftHeld)
                {
                    string fb;
                    IndustrialNetworkSync.RequestMachineCommand(cannons[row], "toggle", null, out fb);
                    RedrawRightFireTexture();
                    return string.Format("阳离子炮 #{0}: {1}", row + 1, !string.IsNullOrEmpty(fb) ? fb : "电源已切换");
                }
                RedrawRightFireTexture();
                return string.Format("已选中阳离子炮 #{0} ({1}) | 按左下 GPW 或 Shift+E 开关该炮电源",
                    row + 1, cannons[row].GetCompactStatusText());
            }

            // FIRE 页：点下半区直接选择对应炮塔，点上半区轮换到 BIO 列表页
            if (normY >= 0.50f)
            {
                List<CationCannonNode> cannons = CationCannonNode.GetActiveCannonsSnapshot();
                if (cannons.Count > 0)
                {
                    int row = Mathf.FloorToInt(((normY - 0.50f) / 0.36f) * 4f);
                    row = Mathf.Clamp(row, 0, cannons.Count - 1);
                    _selectedCannonIndex = row;
                    RedrawRightFireTexture();
                    return string.Format("火控指定阳离子炮 #{0} ({1})", row + 1, cannons[row].GetCompactStatusText());
                }
            }
            _rightPage = RightMfdPage.BioList;
            RedrawRightFireTexture();
            return "右屏已切换至: 500m 生物威胁表 (BIO)";
        }

        private List<RadarBioContact> GetFilteredBioContacts()
        {
            List<RadarBioContact> result = new List<RadarBioContact>();
            if (_linkedRadar == null) return result;
            List<RadarBioContact> all = _linkedRadar.BioContacts;
            for (int i = 0; i < all.Count; i++)
            {
                RadarBioContact b = all[i];
                if (_bioFilter == BioThreatFilter.BossOnly && b.Category != RadarBioCategory.Boss) continue;
                if (_bioFilter == BioThreatFilter.HostileAndBoss && b.Category != RadarBioCategory.Boss && b.Category != RadarBioCategory.Hostile) continue;
                result.Add(b);
            }
            return result;
        }

        private string GetBioFilterCnName()
        {
            if (_bioFilter == BioThreatFilter.BossOnly) return "仅 Boss";
            if (_bioFilter == BioThreatFilter.HostileAndBoss) return "仅敌对与 Boss";
            return "全部生物";
        }

        private string GetBioFilterAscii()
        {
            if (_bioFilter == BioThreatFilter.BossOnly) return "BOSS";
            if (_bioFilter == BioThreatFilter.HostileAndBoss) return "HOST";
            return "ALL";
        }

        private string ExecuteFleetBreakerReset()
        {
            int resetCount = 0;
            List<DeckCableNode> cables = PowerGridManager.GetCableNodesSnapshot();
            for (int i = 0; i < cables.Count; i++)
            {
                if (cables[i] != null && cables[i].PowerState == CablePowerState.Tripped)
                {
                    string msg;
                    IndustrialNetworkSync.RequestBreakerReset(PowerEndpoint.FromCableNode(cables[i]), out msg);
                    resetCount++;
                }
            }
            List<PhasedArrayRadarNode> radars = PowerGridManager.GetPhasedArrayRadarsSnapshot();
            for (int i = 0; i < radars.Count; i++)
            {
                if (radars[i] != null && radars[i].IsGridTripped)
                {
                    string msg;
                    IndustrialNetworkSync.RequestBreakerReset(PowerEndpoint.FromPhasedArrayRadar(radars[i]), out msg);
                    resetCount++;
                }
            }
            List<CationCannonNode> cannons = PowerGridManager.GetCationCannonsSnapshot();
            for (int i = 0; i < cannons.Count; i++)
            {
                if (cannons[i] != null && cannons[i].IsGridTripped)
                {
                    string msg;
                    IndustrialNetworkSync.RequestBreakerReset(PowerEndpoint.FromCationCannon(cannons[i]), out msg);
                    resetCount++;
                }
            }
            if (_isGridTripped)
            {
                string msg;
                IndustrialNetworkSync.RequestBreakerReset(PowerEndpoint.FromRadarTerminal(this), out msg);
                resetCount++;
            }
            SetLeftShortStatus(resetCount > 0 ? "RESET OK" : "NO TRIP");
            RedrawLeftNavTexture();
            return resetCount > 0
                ? string.Format("舰桥远程合闸：已复位 {0} 处过载跳闸电网！", resetCount)
                : "全船电网状态正常，无跳闸节点。";
        }

        private string ExecuteFleetLightsToggle()
        {
            List<IndustrialLampNode> lamps = PowerGridManager.GetIndustrialLampsSnapshot();
            int placedCount = 0;
            bool anyOff = false;
            for (int i = 0; i < lamps.Count; i++)
            {
                if (lamps[i] == null || !lamps[i].IsPlaced) continue;
                placedCount++;
                if (!lamps[i].IsSwitchOn) anyOff = true;
            }
            if (placedCount == 0) return "木筏上尚未部署航海工业电灯";

            int toggled = 0;
            for (int i = 0; i < lamps.Count; i++)
            {
                IndustrialLampNode lamp = lamps[i];
                if (lamp == null || !lamp.IsPlaced) continue;
                if (anyOff && !lamp.IsSwitchOn)
                {
                    string fb;
                    IndustrialNetworkSync.RequestMachineCommand(lamp, "toggle", null, out fb);
                    toggled++;
                }
                else if (!anyOff && lamp.IsSwitchOn)
                {
                    string fb;
                    IndustrialNetworkSync.RequestMachineCommand(lamp, "toggle", null, out fb);
                    toggled++;
                }
            }
            SetLeftShortStatus(anyOff ? "LIGHTS ON" : "LIGHTS OFF");
            RedrawLeftNavTexture();
            return anyOff
                ? string.Format("舰桥照明总控：已点亮全船 {0} 盏工业电灯", toggled)
                : string.Format("舰桥照明总控：已关闭全船 {0} 盏工业电灯", toggled);
        }

        private string ExecuteFleetEnginesToggle()
        {
            List<ElectricEngineNode> engines = PowerGridManager.GetElectricEnginesSnapshot();
            int placedCount = 0;
            bool anyStopped = false;
            for (int i = 0; i < engines.Count; i++)
            {
                if (engines[i] == null || !engines[i].IsPlaced) continue;
                placedCount++;
                if (!engines[i].IsSwitchOn) anyStopped = true;
            }
            if (placedCount == 0) return "木筏上尚未部署重型电动推进引擎";

            int changed = 0;
            for (int i = 0; i < engines.Count; i++)
            {
                ElectricEngineNode eng = engines[i];
                if (eng == null || !eng.IsPlaced) continue;
                if (anyStopped && !eng.IsSwitchOn)
                {
                    string fb;
                    IndustrialNetworkSync.RequestMachineCommand(eng, "toggle", null, out fb);
                    changed++;
                }
                else if (!anyStopped && eng.IsSwitchOn)
                {
                    string fb;
                    IndustrialNetworkSync.RequestMachineCommand(eng, "toggle", null, out fb);
                    changed++;
                }
            }
            SetLeftShortStatus(anyStopped ? "ENG START" : "ENG STOP");
            RedrawLeftNavTexture();
            return anyStopped
                ? string.Format("舰桥推进总控：已远程启动 {0} 台重型电动推进引擎！", changed)
                : string.Format("舰桥推进总控：已远程停机 {0} 台重型电动推进引擎", changed);
        }

        private string ExecuteFleetEnginesReverse()
        {
            List<ElectricEngineNode> engines = PowerGridManager.GetElectricEnginesSnapshot();
            int placedCount = 0;
            int forwardCount = 0;
            for (int i = 0; i < engines.Count; i++)
            {
                if (engines[i] == null || !engines[i].IsPlaced) continue;
                placedCount++;
                if (engines[i].IsForward) forwardCount++;
            }
            if (placedCount == 0) return "木筏上尚未部署重型电动推进引擎";

            bool targetForward = (forwardCount == 0);
            int changed = 0;
            for (int i = 0; i < engines.Count; i++)
            {
                ElectricEngineNode eng = engines[i];
                if (eng == null || !eng.IsPlaced) continue;
                if (eng.IsForward != targetForward)
                {
                    string fb;
                    IndustrialNetworkSync.RequestMachineCommand(eng, "reverse", null, out fb);
                    changed++;
                }
            }
            SetLeftShortStatus(targetForward ? "DIR: FWD" : "DIR: REV");
            RedrawLeftNavTexture();
            return targetForward
                ? string.Format("舰桥推进总控：全舰 {0} 台电推已切换至【前进 FWD】", changed)
                : string.Format("舰桥推进总控：全舰 {0} 台电推已切换至【倒船 REV】", changed);
        }

        private string ExecuteCannonPowerToggle(bool forceAll)
        {
            List<CationCannonNode> cannons = CationCannonNode.GetActiveCannonsSnapshot();
            if (cannons.Count == 0) return "木筏上尚未部署舰载阳离子炮";

            if (!forceAll && _selectedCannonIndex >= 0 && _selectedCannonIndex < cannons.Count)
            {
                CationCannonNode c = cannons[_selectedCannonIndex];
                if (c == null) return "所选阳离子炮失效";
                string fb;
                IndustrialNetworkSync.RequestMachineCommand(c, "toggle", null, out fb);
                SetFireShortStatus(c.IsSwitchOn ? "GUN ON" : "GUN OFF");
                RedrawRightFireTexture();
                return string.Format("远程控制阳离子炮 #{0}: {1}", _selectedCannonIndex + 1, !string.IsNullOrEmpty(fb) ? fb : "电源已切换");
            }

            bool anyOff = false;
            for (int i = 0; i < cannons.Count; i++)
            {
                if (cannons[i] != null && cannons[i].IsPlaced && !cannons[i].IsSwitchOn)
                {
                    anyOff = true;
                    break;
                }
            }

            int changed = 0;
            for (int i = 0; i < cannons.Count; i++)
            {
                CationCannonNode c = cannons[i];
                if (c == null || !c.IsPlaced) continue;
                if (anyOff && !c.IsSwitchOn)
                {
                    string fb;
                    IndustrialNetworkSync.RequestMachineCommand(c, "toggle", null, out fb);
                    changed++;
                }
                else if (!anyOff && c.IsSwitchOn)
                {
                    string fb;
                    IndustrialNetworkSync.RequestMachineCommand(c, "toggle", null, out fb);
                    changed++;
                }
            }
            SetFireShortStatus(anyOff ? "ALL GUN ON" : "ALL GUN OFF");
            RedrawRightFireTexture();
            return anyOff
                ? string.Format("武器战备：已远程开启全舰 {0} 门阳离子炮进入充能状态！", changed)
                : string.Format("武器节能：已远程关闭全舰 {0} 门阳离子炮（释放电网负载）", changed);
        }

        private void SetLeftShortStatus(string text)
        {
            _leftShortStatus = text;
            _leftStatusTimer = 3.5f;
        }

        private string LockNearestHostileOrBio()
        {
            if (!IsDataLinkActive) return "数据链离线，无法扫描生物目标";
            List<RadarBioContact> bios = GetFilteredBioContacts();
            if (bios.Count == 0) return string.Format("500m 内未探测到符合【{0}】条件的存活生物", GetBioFilterCnName());

            int pick = 0;
            for (int i = 0; i < bios.Count; i++)
            {
                if (bios[i].Category == RadarBioCategory.Boss)
                {
                    pick = i;
                    break;
                }
            }
            if (bios[pick].Category != RadarBioCategory.Boss)
            {
                for (int i = 0; i < bios.Count; i++)
                {
                    if (bios[i].Category == RadarBioCategory.Hostile)
                    {
                        pick = i;
                        break;
                    }
                }
            }
            return SelectBioContact(bios[pick], pick + 1, bios.Count);
        }

        private string CycleBioTarget(int delta)
        {
            if (!IsDataLinkActive) return "数据链离线，无法切换目标";
            List<RadarBioContact> bios = GetFilteredBioContacts();
            if (bios.Count == 0)
            {
                _hasSelectedEntity = false;
                return string.Format("500m 内未探测到符合【{0}】条件的存活生物", GetBioFilterCnName());
            }

            int curIdx = -1;
            if (_hasSelectedEntity)
            {
                for (int i = 0; i < bios.Count; i++)
                {
                    if (bios[i].EntityObjectIndex == _selectedEntityIndex)
                    {
                        curIdx = i;
                        break;
                    }
                }
            }

            int nextIdx = curIdx < 0
                ? (delta >= 0 ? 0 : bios.Count - 1)
                : (curIdx + delta + bios.Count) % bios.Count;

            return SelectBioContact(bios[nextIdx], nextIdx + 1, bios.Count);
        }

        private string SelectBioContact(RadarBioContact bio, int oneBasedIdx, int total)
        {
            _hasSelectedEntity = true;
            _selectedEntityIndex = bio.EntityObjectIndex;
            _selectedEntityName = bio.DisplayName;
            _hasMarkedWorldPos = false;
            _trackballTargetEuler += new Vector3(38f, 0f, -45f);
            SetFireShortStatus("LOCKED");
            RedrawMainScopeTexture();
            RedrawRightFireTexture();
            return string.Format("火控锁定 [{0}/{1}]: {2}（{3:0}m | 方位 {4:0}° | HP {5:0}/{6:0}）",
                oneBasedIdx, total, bio.DisplayName, bio.Distance, bio.RelativeBearingDeg, bio.CurrentHealth, bio.MaxHealth);
        }

        private string ExecuteFireCommand(bool salvoAll)
        {
            if (!_weaponsArmed)
            {
                SetFireShortStatus("SAFE LOCK");
                RedrawRightFireTexture();
                return "开火被保险拦截！请先按左侧【红色武器保险护罩】掀开保险！";
            }
            if (!IsDataLinkActive)
            {
                SetFireShortStatus("NO LINK");
                RedrawRightFireTexture();
                return "火控离线：终端 (40W) 与相控阵雷达 (160W) 均需在线运行！";
            }
            if (!_hasSelectedEntity && !_hasMarkedWorldPos)
            {
                SetFireShortStatus("NO TARGET");
                RedrawRightFireTexture();
                return "开火取消：请先按目标切换键、轨迹球或直点主 PPI 屏锁定目标！";
            }

            List<CationCannonNode> cannons = CationCannonNode.GetActiveCannonsSnapshot();
            if (cannons.Count == 0)
            {
                SetFireShortStatus("NO GUNS");
                RedrawRightFireTexture();
                return "木筏上尚未部署舰载阳离子炮！";
            }

            int fired = 0;
            string lastFb = string.Empty;

            if (!salvoAll && _selectedCannonIndex >= 0 && _selectedCannonIndex < cannons.Count)
            {
                CationCannonNode chosen = cannons[_selectedCannonIndex];
                if (chosen != null)
                {
                    bool ok = FireOneCannon(chosen, out lastFb);
                    if (ok) fired = 1;
                }
            }
            else
            {
                for (int i = 0; i < cannons.Count; i++)
                {
                    CationCannonNode c = cannons[i];
                    if (c == null || !c.IsReadyToFire) continue;
                    string fb;
                    if (FireOneCannon(c, out fb))
                    {
                        fired++;
                        lastFb = fb;
                        if (!salvoAll) break;
                    }
                    else
                    {
                        lastFb = fb;
                    }
                }
            }

            if (fired > 0)
            {
                SetFireShortStatus(salvoAll ? "SALVO!" : "FIRE!");
                RedrawRightFireTexture();
                return string.Format("已下达打击指令：{0} 门舰载阳离子炮进入发射序列！（{1}）", fired, lastFb);
            }

            SetFireShortStatus("CHARGING");
            RedrawRightFireTexture();
            return string.IsNullOrEmpty(lastFb) ? "当前没有充能就绪的阳离子炮（请检查供电与电容）" : lastFb;
        }

        private bool FireOneCannon(CationCannonNode cannon, out string fb)
        {
            if (_hasSelectedEntity)
            {
                return cannon.RequestFireAtEntity(_selectedEntityIndex, _selectedEntityName, out fb);
            }
            return cannon.RequestFireAtWorldPosition(_markedWorldPos, _markedCoordLabel, out fb);
        }

        private void SetFireShortStatus(string text)
        {
            _fireShortStatus = text;
            _fireStatusTimer = 3.5f;
        }

        private void TriggerControlPressAnim(string ctrlId)
        {
            if (_controlRigs == null) return;
            ControlRigRuntime rig;
            if (_controlRigs.TryGetValue(ctrlId, out rig))
            {
                rig.PressAnim = 1.0f;
            }
        }

        private static float NextInCycle(float[] table, float current, bool reverse)
        {
            int best = 0;
            float bestDiff = float.MaxValue;
            for (int i = 0; i < table.Length; i++)
            {
                float d = Mathf.Abs(table[i] - current);
                if (d < bestDiff)
                {
                    bestDiff = d;
                    best = i;
                }
            }
            return table[(best + (reverse ? table.Length - 1 : 1)) % table.Length];
        }

        private float GetEffectiveScopeRange()
        {
            if (_linkedRadar == null) return 500f;
            if (_linkedRadar.DisplayMode == RadarDisplayMode.Terrain) return _linkedRadar.TerrainScanRadius;
            if (_linkedRadar.DisplayMode == RadarDisplayMode.BioTrack) return Mathf.Min(_linkedRadar.DisplayRange, PhasedArrayRadarNode.BioScanRadius);
            return _linkedRadar.DisplayRange;
        }

        private string GetTargetSummaryShort()
        {
            if (_hasSelectedEntity) return "生物: " + _selectedEntityName;
            if (_hasMarkedWorldPos) return _markedCoordLabel;
            return "未锁定目标";
        }

        private static string GetModeCnName(RadarDisplayMode m)
        {
            switch (m)
            {
                case RadarDisplayMode.IslandNav: return "岛屿导航";
                case RadarDisplayMode.BioTrack: return "生物追踪";
                case RadarDisplayMode.Terrain: return "地形测绘";
                default: return "综合战术";
            }
        }

        private static string GetModeShortAscii(RadarDisplayMode m)
        {
            switch (m)
            {
                case RadarDisplayMode.IslandNav: return "ISL";
                case RadarDisplayMode.BioTrack: return "BIO";
                case RadarDisplayMode.Terrain: return "TER";
                default: return "ALL";
            }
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

            float targetArmDeg = _weaponsArmed ? -105f : 0f;
            _armGuardAngleDeg = dt > 0f ? Mathf.MoveTowards(_armGuardAngleDeg, targetArmDeg, 380f * dt) : targetArmDeg;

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
            if (id == "Trackball" || id == "ArmGuard") return;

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
        // 机身底座兜底 IRaycastable（当准星瞄准控制台外壳而非具体按钮时提示操作方式）
        // =========================================================================

        public void OnIsRayed()
        {
            if (!_isPlaced || CanvasHelper.ActiveMenu != MenuType.None) return;
            _isHovered = true;
            RaftGameFacade.ShowToast(GetStatusLabel(), 2);
        }

        public void OnRayEnter() { _isHovered = true; }

        public void OnRayExit()
        {
            if (_isHovered)
            {
                _isHovered = false;
                RaftGameFacade.HideHud();
            }
        }

        // =========================================================================
        // 军用三联屏实时光栅绘制引擎（256x256 主 PPI + 192x224 左导航 + 192x224 右火控）
        // =========================================================================

        private void RedrawMainScopeTexture()
        {
            if (_mainTex == null || _mainPx == null) return;

            Color32 bgOut = new Color32(7, 13, 18, 255);
            Color32 bgIn = new Color32(6, 26, 32, 255);
            Color32 gridCol = new Color32(26, 98, 108, 255);
            Color32 dimCol = new Color32(14, 42, 48, 255);
            Color32 cyan = new Color32(72, 245, 255, 255);
            Color32 amber = new Color32(255, 190, 62, 255);

            bool running = IsDataLinkActive;
            float half = ScopeSize * 0.5f;
            float scopeRadiusPx = ScopeSize * 0.42f;
            float invR = 1f / scopeRadiusPx;
            float activeRange = GetEffectiveScopeRange();
            bool showTerrain = running && (_linkedRadar.DisplayMode == RadarDisplayMode.Terrain || _linkedRadar.DisplayMode == RadarDisplayMode.Combined);
            float terrainRadius = _linkedRadar != null ? _linkedRadar.TerrainScanRadius : 300f;
            float[] terrainHeights = _linkedRadar != null ? _linkedRadar.TerrainHeightGrid : null;
            bool[] terrainValid = _linkedRadar != null ? _linkedRadar.TerrainValidGrid : null;
            int gridRes = PhasedArrayRadarNode.TerrainGridResolution;
            float sweepRad = Mathf.Repeat(Time.time * 1.6f, Mathf.PI * 2f);

            for (int py = 0; py < ScopeSize; py++)
            {
                float ny = (py - half) * invR;
                int rowOff = py * ScopeSize;
                for (int px = 0; px < ScopeSize; px++)
                {
                    float nx = (px - half) * invR;
                    float r2 = nx * nx + ny * ny;
                    if (r2 > 1.0f)
                    {
                        _mainPx[rowOff + px] = bgOut;
                        continue;
                    }

                    Color32 col = IsRunning ? bgIn : new Color32(5, 8, 10, 255);

                    if (showTerrain && terrainHeights != null && terrainValid != null)
                    {
                        float wx = nx * (activeRange / Mathf.Max(1f, terrainRadius));
                        float wz = ny * (activeRange / Mathf.Max(1f, terrainRadius));
                        if (Mathf.Abs(wx) <= 1f && Mathf.Abs(wz) <= 1f)
                        {
                            int gx = Mathf.Clamp(Mathf.RoundToInt((wx * 0.5f + 0.5f) * (gridRes - 1)), 0, gridRes - 1);
                            int gz = Mathf.Clamp(Mathf.RoundToInt((wz * 0.5f + 0.5f) * (gridRes - 1)), 0, gridRes - 1);
                            int gi = gz * gridRes + gx;
                            if (terrainValid[gi]) col = EvaluateTerrainColor(terrainHeights[gi]);
                        }
                    }

                    if (running)
                    {
                        float ang = Mathf.Atan2(nx, ny);
                        if (ang < 0f) ang += Mathf.PI * 2f;
                        float diff = sweepRad - ang;
                        if (diff < 0f) diff += Mathf.PI * 2f;
                        if (diff < 0.52f)
                        {
                            float glow = (1f - diff / 0.52f) * 0.36f;
                            col.r = (byte)Mathf.Min(255, col.r + Mathf.RoundToInt(42f * glow));
                            col.g = (byte)Mathf.Min(255, col.g + Mathf.RoundToInt(225f * glow));
                            col.b = (byte)Mathf.Min(255, col.b + Mathf.RoundToInt(215f * glow));
                        }
                    }

                    float r = Mathf.Sqrt(r2);
                    if (Mathf.Abs(r - 0.33f) < 0.011f
                        || Mathf.Abs(r - 0.66f) < 0.011f
                        || Mathf.Abs(r - 0.99f) < 0.016f
                        || Mathf.Abs(nx) < 0.008f
                        || Mathf.Abs(ny) < 0.008f)
                    {
                        col = IsRunning ? gridCol : dimCol;
                    }

                    _mainPx[rowOff + px] = col;
                }
            }

            if (running)
            {
                // 岛屿光点
                if (_linkedRadar.DisplayMode == RadarDisplayMode.Combined || _linkedRadar.DisplayMode == RadarDisplayMode.IslandNav)
                {
                    List<RadarIslandContact> islands = _linkedRadar.IslandContacts;
                    for (int i = 0; i < islands.Count; i++)
                    {
                        RadarIslandContact isl = islands[i];
                        float normDist = Mathf.Clamp01(isl.Distance / activeRange);
                        if (isl.Distance > activeRange && !isl.IsStoryLandmark) continue;
                        float rad = isl.RelativeBearingDeg * Mathf.Deg2Rad;
                        int cx = Mathf.RoundToInt(half + Mathf.Sin(rad) * normDist * (scopeRadiusPx - 5f));
                        int cy = Mathf.RoundToInt(half + Mathf.Cos(rad) * normDist * (scopeRadiusPx - 5f));
                        if (isl.IsFrequencyMatched) DrawDiamond(_mainPx, ScopeSize, ScopeSize, cx, cy, 6, new Color32(70, 255, 235, 255));
                        else if (isl.IsStoryLandmark) DrawDiamond(_mainPx, ScopeSize, ScopeSize, cx, cy, 5, new Color32(255, 200, 70, 255));
                        else DrawDot(_mainPx, ScopeSize, ScopeSize, cx, cy, 3, new Color32(80, 235, 130, 255));
                    }
                }

                // 生物光点
                if (_linkedRadar.DisplayMode == RadarDisplayMode.Combined
                    || _linkedRadar.DisplayMode == RadarDisplayMode.BioTrack
                    || _linkedRadar.DisplayMode == RadarDisplayMode.Terrain)
                {
                    List<RadarBioContact> bios = _linkedRadar.BioContacts;
                    for (int i = 0; i < bios.Count; i++)
                    {
                        RadarBioContact bio = bios[i];
                        if (bio.Distance > activeRange) continue;
                        float rad = bio.RelativeBearingDeg * Mathf.Deg2Rad;
                        float normDist = bio.Distance / activeRange;
                        int cx = Mathf.RoundToInt(half + Mathf.Sin(rad) * normDist * (scopeRadiusPx - 4f));
                        int cy = Mathf.RoundToInt(half + Mathf.Cos(rad) * normDist * (scopeRadiusPx - 4f));

                        Color32 dc;
                        int rPx = 3;
                        if (bio.Category == RadarBioCategory.Boss) { dc = new Color32(255, 65, 220, 255); rPx = 4; }
                        else if (bio.Category == RadarBioCategory.Hostile) dc = new Color32(255, 72, 62, 255);
                        else if (bio.Category == RadarBioCategory.Bird) { dc = new Color32(235, 245, 255, 255); rPx = 2; }
                        else dc = new Color32(235, 220, 80, 255);

                        DrawDot(_mainPx, ScopeSize, ScopeSize, cx, cy, rPx, dc);
                        if (_hasSelectedEntity && bio.EntityObjectIndex == _selectedEntityIndex)
                        {
                            DrawReticle(_mainPx, ScopeSize, ScopeSize, cx, cy, 8, new Color32(255, 90, 60, 255));
                        }
                    }
                }

                // 定点坐标标记
                if (_hasMarkedWorldPos)
                {
                    Vector3 delta = _markedWorldPos - _linkedRadar.transform.position;
                    delta.y = 0f;
                    Vector3 fwd = _linkedRadar.transform.forward;
                    fwd.y = 0f;
                    if (fwd.sqrMagnitude < 0.0001f) fwd = Vector3.forward;
                    fwd.Normalize();
                    Vector3 right = Vector3.Cross(Vector3.up, fwd).normalized;
                    float nx = Vector3.Dot(delta, right) / activeRange;
                    float nz = Vector3.Dot(delta, fwd) / activeRange;
                    if (nx * nx + nz * nz <= 1.0f)
                    {
                        int cx = Mathf.RoundToInt(half + nx * (scopeRadiusPx - 4f));
                        int cy = Mathf.RoundToInt(half + nz * (scopeRadiusPx - 4f));
                        DrawReticle(_mainPx, ScopeSize, ScopeSize, cx, cy, 7, new Color32(255, 225, 60, 255));
                    }
                }

                DrawDot(_mainPx, ScopeSize, ScopeSize, (int)half, (int)half, 3, new Color32(255, 255, 255, 255));
            }

            if (IsRunning)
            {
                // 顶部状态栏文字
                string topL = _linkedRadar != null
                    ? string.Format("{0} {1:0}M", GetModeShortAscii(_linkedRadar.DisplayMode), activeRange)
                    : "NO RADAR";
                DrawText(_mainPx, ScopeSize, ScopeSize, 6, ScopeSize - 14, topL, cyan, 1);

                string topR = _linkedRadar != null
                    ? string.Format("HDG {0:000}", Mathf.Repeat(_linkedRadar.transform.eulerAngles.y, 360f))
                    : "OFFLINE";
                DrawText(_mainPx, ScopeSize, ScopeSize, ScopeSize - 50, ScopeSize - 14, topR, amber, 1);

                // 左侧 4 个 MFD 实体边框软键对齐标签（ALL / ISL / BIO / TER）
                RadarDisplayMode curMode = _linkedRadar != null ? _linkedRadar.DisplayMode : RadarDisplayMode.Combined;
                DrawText(_mainPx, ScopeSize, ScopeSize, 4, 210, "ALL", curMode == RadarDisplayMode.Combined ? cyan : gridCol, 1);
                DrawText(_mainPx, ScopeSize, ScopeSize, 4, 154, "ISL", curMode == RadarDisplayMode.IslandNav ? cyan : gridCol, 1);
                DrawText(_mainPx, ScopeSize, ScopeSize, 4, 98, "BIO", curMode == RadarDisplayMode.BioTrack ? cyan : gridCol, 1);
                DrawText(_mainPx, ScopeSize, ScopeSize, 4, 42, "TER", curMode == RadarDisplayMode.Terrain ? cyan : gridCol, 1);

                // 右侧 4 个 MFD 实体边框软键对齐标签（RNG / SCN / RDR / PWR）
                DrawText(_mainPx, ScopeSize, ScopeSize, ScopeSize - 24, 210, "RNG", cyan, 1);
                DrawText(_mainPx, ScopeSize, ScopeSize, ScopeSize - 24, 154, "SCN", cyan, 1);
                DrawText(_mainPx, ScopeSize, ScopeSize, ScopeSize - 24, 98, "RDR", amber, 1);
                DrawText(_mainPx, ScopeSize, ScopeSize, ScopeSize - 24, 42, "PWR", running ? new Color32(70, 255, 165, 255) : amber, 1);

                // 中央离线大提示
                if (!running)
                {
                    FillRect(_mainPx, ScopeSize, ScopeSize, 46, 114, 164, 28, new Color32(28, 16, 8, 255));
                    string msg = _linkedRadar == null ? "NO RADAR LINK" : "RADAR OFFLINE";
                    DrawText(_mainPx, ScopeSize, ScopeSize, 60, 122, msg, amber, 2);
                }
            }

            _mainTex.SetPixels32(_mainPx);
            _mainTex.Apply(false);
        }

        private void RedrawLeftNavTexture()
        {
            if (_leftTex == null || _leftPx == null) return;

            Color32 bg = IsRunning ? new Color32(8, 18, 30, 255) : new Color32(5, 7, 10, 255);
            FillRect(_leftPx, AuxW, AuxH, 0, 0, AuxW, AuxH, bg);
            if (!IsRunning)
            {
                _leftTex.SetPixels32(_leftPx);
                _leftTex.Apply(false);
                return;
            }

            Color32 hdrBg = new Color32(18, 56, 94, 255);
            Color32 cyan = new Color32(82, 232, 255, 255);
            Color32 green = new Color32(74, 255, 152, 255);
            Color32 amber = new Color32(255, 195, 64, 255);
            Color32 red = new Color32(255, 68, 56, 255);
            Color32 dim = new Color32(42, 92, 124, 255);

            // 左侧边缘 3 个页签软键提示条（对齐外侧 3 枚实体页键：NAV / GRD / SHP）
            FillRect(_leftPx, AuxW, AuxH, 2, 152, 4, 24, _leftPage == LeftMfdPage.Nav ? cyan : dim);
            FillRect(_leftPx, AuxW, AuxH, 2, 100, 4, 24, _leftPage == LeftMfdPage.Grid ? cyan : dim);
            FillRect(_leftPx, AuxW, AuxH, 2, 48, 4, 24, _leftPage == LeftMfdPage.Ship ? cyan : dim);

            if (_leftPage == LeftMfdPage.Nav)
            {
                FillRect(_leftPx, AuxW, AuxH, 8, AuxH - 22, AuxW - 12, 18, hdrBg);
                DrawText(_leftPx, AuxW, AuxH, 12, AuxH - 17, "1/3 NAV / FREQ", cyan, 1);

                FillRect(_leftPx, AuxW, AuxH, 10, AuxH - 66, AuxW - 16, 38, new Color32(6, 28, 42, 255));
                string freqStr = _linkedRadar != null ? ("#" + _linkedRadar.GetFrequencyString()) : "#----";
                DrawText(_leftPx, AuxW, AuxH, 26, AuxH - 57, freqStr, cyan, 3);

                ChunkPointType matched;
                bool locked = _linkedRadar != null && _linkedRadar.IsCurrentFrequencyUnlockedAndValid(out matched);
                DrawText(_leftPx, AuxW, AuxH, 12, AuxH - 80, locked ? "FREQ: STORY LOCK" : "FREQ: SCANNING", locked ? green : amber, 1);

                FillRect(_leftPx, AuxW, AuxH, 10, AuxH - 108, AuxW - 16, 22, new Color32(5, 22, 32, 255));
                float phase = Time.time * 4.2f;
                for (int x = 12; x < AuxW - 10; x++)
                {
                    float amp = IsDataLinkActive ? (locked ? 7f : 4.5f) : 1f;
                    int wy = (AuxH - 97) + Mathf.RoundToInt(Mathf.Sin(x * 0.16f + phase) * amp);
                    SetPxSafe(_leftPx, AuxW, AuxH, x, wy, locked ? green : cyan);
                    SetPxSafe(_leftPx, AuxW, AuxH, x, wy + 1, locked ? green : cyan);
                }

                List<PhasedArrayRadarNode> radars = PhasedArrayRadarNode.GetActiveRadarsSnapshot();
                int rIdx = _linkedRadar != null ? radars.IndexOf(_linkedRadar) + 1 : 0;
                string rLine = _linkedRadar == null
                    ? "RDR: NONE"
                    : string.Format("RDR {0}/{1}: {2}", rIdx, radars.Count, _linkedRadar.IsRunning ? "ON 160W" : "OFF");
                DrawText(_leftPx, AuxW, AuxH, 12, AuxH - 122, rLine, IsDataLinkActive ? green : amber, 1);

                DrawText(_leftPx, AuxW, AuxH, 12, AuxH - 136, "ISLANDS:", cyan, 1);
                if (IsDataLinkActive)
                {
                    List<RadarIslandContact> isls = _linkedRadar.IslandContacts;
                    int show = Mathf.Min(4, isls.Count);
                    for (int i = 0; i < show; i++)
                    {
                        RadarIslandContact isl = isls[i];
                        string tag = isl.IsFrequencyMatched ? "*" : (isl.IsStoryLandmark ? "S" : "I");
                        string row = string.Format("{0} {1:0000}M {2:000}D", tag, isl.Distance, isl.RelativeBearingDeg);
                        DrawText(_leftPx, AuxW, AuxH, 14, AuxH - 150 - i * 12, row, isl.IsFrequencyMatched ? green : cyan, 1);
                    }
                    if (show == 0) DrawText(_leftPx, AuxW, AuxH, 14, AuxH - 152, "NO CONTACTS", dim, 1);
                }
                else
                {
                    DrawText(_leftPx, AuxW, AuxH, 14, AuxH - 152, "LINK OFFLINE", amber, 1);
                }

                DrawBottomActionBar(_leftPx, AuxW, AuxH, "PRESET", "RESCAN", cyan, amber);
            }
            else if (_leftPage == LeftMfdPage.Grid)
            {
                FillRect(_leftPx, AuxW, AuxH, 8, AuxH - 22, AuxW - 12, 18, hdrBg);
                DrawText(_leftPx, AuxW, AuxH, 12, AuxH - 17, "2/3 PWR GRID SCADA", cyan, 1);

                PowerGridNetworkState net = PowerGridManager.GetNetworkState(PowerEndpoint.FromRadarTerminal(this));
                float genW = net != null ? net.GenerationW : 0f;
                float demW = net != null ? net.DemandW : 0f;
                float load = net != null ? net.LoadRatio : 0f;
                bool tripped = net != null && net.IsTripped;

                // 发电与负载状态
                DrawText(_leftPx, AuxW, AuxH, 12, AuxH - 38, string.Format("GEN: {0:0000}W", genW), green, 1);
                DrawText(_leftPx, AuxW, AuxH, 102, AuxH - 38, string.Format("USE: {0:0000}W", demW), amber, 1);

                // 负载率进度条
                Color32 loadCol = tripped ? red : (load >= 0.85f ? amber : green);
                string loadLbl = tripped ? "!! GRID TRIPPED !!" : string.Format("LOAD: {0:000}%", Mathf.Clamp(load * 100f, 0f, 999f));
                DrawText(_leftPx, AuxW, AuxH, 12, AuxH - 54, loadLbl, loadCol, 1);
                FillRect(_leftPx, AuxW, AuxH, 12, AuxH - 68, AuxW - 22, 10, new Color32(12, 28, 38, 255));
                FillRect(_leftPx, AuxW, AuxH, 12, AuxH - 68, Mathf.RoundToInt((AuxW - 22) * Mathf.Clamp01(load)), 10, loadCol);

                // 全船储能总览
                List<BatteryBankNode> banks = PowerGridManager.GetBatteryBanksSnapshot();
                float stored = 0f, cap = 0f, chg = 0f, dis = 0f;
                for (int i = 0; i < banks.Count; i++)
                {
                    if (banks[i] == null || !banks[i].IsPlaced) continue;
                    stored += banks[i].StoredWh;
                    cap += banks[i].capacityWh;
                    chg += banks[i].LastChargeW;
                    dis += banks[i].LastDischargeW;
                }
                float soc = cap > 0.1f ? Mathf.Clamp01(stored / cap) : 0f;
                DrawText(_leftPx, AuxW, AuxH, 12, AuxH - 86, string.Format("BAT({0}): {1:000}%", banks.Count, soc * 100f), cyan, 1);
                FillRect(_leftPx, AuxW, AuxH, 12, AuxH - 100, AuxW - 22, 9, new Color32(12, 28, 38, 255));
                FillRect(_leftPx, AuxW, AuxH, 12, AuxH - 100, Mathf.RoundToInt((AuxW - 22) * soc), 9, soc < 0.2f ? amber : cyan);
                string batFlow = chg > 0.5f ? string.Format("CHG +{0:0}W", chg) : (dis > 0.5f ? string.Format("DIS -{0:0}W", dis) : "IDLE 0W");
                DrawText(_leftPx, AuxW, AuxH, 12, AuxH - 114, batFlow, dis > 0.5f ? amber : green, 1);

                // 原型发电机燃料最低告警
                List<PrototypeGeneratorAnimator> gens = PowerGridManager.GetGeneratorsSnapshot();
                int runGen = 0;
                float minFuelRatio = 1f;
                for (int i = 0; i < gens.Count; i++)
                {
                    if (gens[i] == null || !gens[i].IsPlaced) continue;
                    if (gens[i].IsRunning) runGen++;
                    float fr = gens[i].maxFuelSeconds > 0.1f ? Mathf.Clamp01(gens[i].FuelSeconds / gens[i].maxFuelSeconds) : 0f;
                    if (fr < minFuelRatio) minFuelRatio = fr;
                }
                if (gens.Count == 0) minFuelRatio = 0f;
                DrawText(_leftPx, AuxW, AuxH, 12, AuxH - 132, string.Format("GENS:{0}/{1} MIN FUEL:{2:00}%", runGen, gens.Count, minFuelRatio * 100f), minFuelRatio < 0.2f && gens.Count > 0 ? amber : cyan, 1);

                // 全船照明统计
                List<IndustrialLampNode> lamps = PowerGridManager.GetIndustrialLampsSnapshot();
                int litLamps = 0, totalLamps = 0;
                for (int i = 0; i < lamps.Count; i++)
                {
                    if (lamps[i] == null || !lamps[i].IsPlaced) continue;
                    totalLamps++;
                    if (lamps[i].IsSwitchOn) litLamps++;
                }
                DrawText(_leftPx, AuxW, AuxH, 12, AuxH - 150, string.Format("DECK LIGHTS: {0}/{1} ON", litLamps, totalLamps), litLamps > 0 ? green : dim, 1);
                DrawText(_leftPx, AuxW, AuxH, 12, AuxH - 168, "CMD: " + _leftShortStatus, amber, 1);

                DrawBottomActionBar(_leftPx, AuxW, AuxH, "RST GRID", "LIGHTS", tripped ? red : cyan, amber);
            }
            else
            {
                FillRect(_leftPx, AuxW, AuxH, 8, AuxH - 22, AuxW - 12, 18, hdrBg);
                DrawText(_leftPx, AuxW, AuxH, 12, AuxH - 17, "3/3 SHIP / ENG", cyan, 1);

                List<ElectricEngineNode> engines = PowerGridManager.GetElectricEnginesSnapshot();
                int engTotal = 0, engOn = 0, engRun = 0, engFwd = 0;
                float spd = 0f;
                for (int i = 0; i < engines.Count; i++)
                {
                    ElectricEngineNode e = engines[i];
                    if (e == null || !e.IsPlaced) continue;
                    engTotal++;
                    if (e.IsSwitchOn) engOn++;
                    if (e.IsRunning) engRun++;
                    if (e.IsForward) engFwd++;
                    if (e.RaftSpeed > spd) spd = e.RaftSpeed;
                }

                float hdg = Mathf.Repeat(transform.eulerAngles.y, 360f);
                DrawText(_leftPx, AuxW, AuxH, 12, AuxH - 40, string.Format("HDG: {0:000}D", hdg), cyan, 1);
                DrawText(_leftPx, AuxW, AuxH, 102, AuxH - 40, string.Format("SPD: {0:0.0}", spd), green, 1);

                // 重型电动推进状态卡片
                FillRect(_leftPx, AuxW, AuxH, 10, AuxH - 96, AuxW - 16, 48, new Color32(10, 26, 40, 255));
                DrawText(_leftPx, AuxW, AuxH, 14, AuxH - 60, string.Format("PROPULSION: {0}/{1}", engRun, engTotal), engRun > 0 ? green : amber, 1);
                string dirText = engTotal == 0 ? "NO ENGINE" : (engOn == 0 ? "ALL STOP" : (engFwd >= (engTotal + 1) / 2 ? "DRIVE: FORWARD" : "DRIVE: REVERSE"));
                DrawText(_leftPx, AuxW, AuxH, 14, AuxH - 76, dirText, engRun > 0 ? cyan : dim, 1);
                DrawText(_leftPx, AuxW, AuxH, 14, AuxH - 90, string.Format("SWITCH ON: {0}/{1}", engOn, engTotal), dim, 1);

                // 全船工业加工产线监控
                List<IndustrialProcessorNode> procs = PowerGridManager.GetProcessorsSnapshot();
                int pTotal = 0, pRun = 0, pReady = 0;
                for (int i = 0; i < procs.Count; i++)
                {
                    IndustrialProcessorNode p = procs[i];
                    if (p == null || !p.IsPlaced) continue;
                    pTotal++;
                    if (p.IsActivelyProcessing) pRun++;
                    if (p.HasOutputReady) pReady++;
                }
                FillRect(_leftPx, AuxW, AuxH, 10, AuxH - 150, AuxW - 16, 46, new Color32(10, 26, 40, 255));
                DrawText(_leftPx, AuxW, AuxH, 14, AuxH - 116, string.Format("FACTORIES: {0}/{1} RUN", pRun, pTotal), pRun > 0 ? green : cyan, 1);
                DrawText(_leftPx, AuxW, AuxH, 14, AuxH - 132, string.Format("OUT READY: {0} UNITS", pReady), pReady > 0 ? amber : dim, 1);
                DrawText(_leftPx, AuxW, AuxH, 14, AuxH - 144, "STS: " + _leftShortStatus, cyan, 1);

                DrawBottomActionBar(_leftPx, AuxW, AuxH, "ENG ON/OF", "FWD/REV", green, amber);
            }

            _leftTex.SetPixels32(_leftPx);
            _leftTex.Apply(false);
        }

        private void RedrawRightFireTexture()
        {
            if (_rightTex == null || _rightPx == null) return;

            Color32 bg = IsRunning ? new Color32(22, 12, 10, 255) : new Color32(7, 5, 5, 255);
            FillRect(_rightPx, AuxW, AuxH, 0, 0, AuxW, AuxH, bg);
            if (!IsRunning)
            {
                _rightTex.SetPixels32(_rightPx);
                _rightTex.Apply(false);
                return;
            }

            Color32 orange = new Color32(255, 148, 48, 255);
            Color32 red = new Color32(255, 62, 50, 255);
            Color32 green = new Color32(72, 248, 160, 255);
            Color32 cyan = new Color32(82, 232, 255, 255);
            Color32 purple = new Color32(255, 76, 224, 255);
            Color32 yellow = new Color32(255, 228, 72, 255);
            Color32 dim = new Color32(124, 68, 42, 255);

            // 右侧边缘 3 个页签软键提示条（对齐外侧 3 枚实体页键：FIR / BIO / GUN）
            FillRect(_rightPx, AuxW, AuxH, AuxW - 6, 152, 4, 24, _rightPage == RightMfdPage.Fire ? orange : dim);
            FillRect(_rightPx, AuxW, AuxH, AuxW - 6, 100, 4, 24, _rightPage == RightMfdPage.BioList ? orange : dim);
            FillRect(_rightPx, AuxW, AuxH, AuxW - 6, 48, 4, 24, _rightPage == RightMfdPage.GunBay ? orange : dim);

            if (_rightPage == RightMfdPage.Fire)
            {
                FillRect(_rightPx, AuxW, AuxH, 4, AuxH - 22, AuxW - 12, 18, new Color32(94, 34, 16, 255));
                DrawText(_rightPx, AuxW, AuxH, 10, AuxH - 17, "1/3 CATION FIRE CTRL", orange, 1);

                if (_weaponsArmed)
                {
                    bool flash = Mathf.PingPong(Time.time * 4f, 1f) > 0.35f;
                    FillRect(_rightPx, AuxW, AuxH, 8, AuxH - 48, AuxW - 18, 20, flash ? new Color32(150, 20, 16, 255) : new Color32(72, 12, 10, 255));
                    DrawText(_rightPx, AuxW, AuxH, 16, AuxH - 42, "!! WEAPONS ARMED !!", new Color32(255, 238, 200, 255), 1);
                }
                else
                {
                    FillRect(_rightPx, AuxW, AuxH, 8, AuxH - 48, AuxW - 18, 20, new Color32(48, 30, 12, 255));
                    DrawText(_rightPx, AuxW, AuxH, 22, AuxH - 42, "SAFE - FLIP COVER", orange, 1);
                }

                FillRect(_rightPx, AuxW, AuxH, 8, AuxH - 96, AuxW - 18, 42, new Color32(34, 16, 12, 255));
                if (_hasSelectedEntity && IsDataLinkActive)
                {
                    RadarBioContact found = default(RadarBioContact);
                    bool alive = false;
                    int idx = 0;
                    List<RadarBioContact> bios = _linkedRadar.BioContacts;
                    for (int i = 0; i < bios.Count; i++)
                    {
                        if (bios[i].EntityObjectIndex == _selectedEntityIndex)
                        {
                            found = bios[i];
                            alive = true;
                            idx = i + 1;
                            break;
                        }
                    }
                    if (alive)
                    {
                        DrawText(_rightPx, AuxW, AuxH, 12, AuxH - 66, string.Format("TGT {0}/{1} LOCKED", idx, bios.Count), red, 1);
                        DrawText(_rightPx, AuxW, AuxH, 12, AuxH - 78, string.Format("D:{0:000}M B:{1:000}D", found.Distance, found.RelativeBearingDeg), orange, 1);
                        float hpRatio = found.MaxHealth > 0.1f ? Mathf.Clamp01(found.CurrentHealth / found.MaxHealth) : 1f;
                        FillRect(_rightPx, AuxW, AuxH, 12, AuxH - 90, 152, 7, new Color32(55, 20, 18, 255));
                        FillRect(_rightPx, AuxW, AuxH, 12, AuxH - 90, Mathf.RoundToInt(152 * hpRatio), 7, red);
                    }
                    else
                    {
                        DrawText(_rightPx, AuxW, AuxH, 12, AuxH - 74, "TARGET LOST", orange, 1);
                    }
                }
                else if (_hasMarkedWorldPos)
                {
                    DrawText(_rightPx, AuxW, AuxH, 12, AuxH - 68, "COORD MARK LOCKED", yellow, 1);
                    DrawText(_rightPx, AuxW, AuxH, 12, AuxH - 82, "READY FOR STRIKE", orange, 1);
                }
                else
                {
                    int bioCnt = IsDataLinkActive ? _linkedRadar.BioContacts.Count : 0;
                    DrawText(_rightPx, AuxW, AuxH, 12, AuxH - 68, "NO TARGET LOCKED", dim, 1);
                    DrawText(_rightPx, AuxW, AuxH, 12, AuxH - 82, string.Format("BIO CONTACTS: {0}", bioCnt), orange, 1);
                }

                List<CationCannonNode> cannons = CationCannonNode.GetActiveCannonsSnapshot();
                string selTag = (_selectedCannonIndex >= 0 && _selectedCannonIndex < cannons.Count)
                    ? string.Format("GUNS ({0}) SEL:#{1}", cannons.Count, _selectedCannonIndex + 1)
                    : string.Format("GUNS ({0}) AUTO", cannons.Count);
                DrawText(_rightPx, AuxW, AuxH, 10, AuxH - 110, selTag, cyan, 1);

                int showGuns = Mathf.Min(4, cannons.Count);
                for (int i = 0; i < showGuns; i++)
                {
                    CationCannonNode c = cannons[i];
                    if (c == null) continue;
                    int y = AuxH - 126 - i * 16;
                    bool isSel = (_selectedCannonIndex == i);
                    DrawText(_rightPx, AuxW, AuxH, 10, y, string.Format("#{0}", i + 1), isSel ? yellow : orange, 1);
                    FillRect(_rightPx, AuxW, AuxH, 28, y, 100, 8, new Color32(42, 24, 18, 255));
                    int fillW = Mathf.RoundToInt(100f * Mathf.Clamp01(c.CapacitorCharge));
                    Color32 barCol = c.IsReadyToFire ? green : (c.IsPowered ? cyan : dim);
                    FillRect(_rightPx, AuxW, AuxH, 28, y, fillW, 8, barCol);
                    string st = c.IsReadyToFire ? "RDY" : (c.IsPowered ? string.Format("{0:00}%", c.CapacitorCharge * 100f) : "OFF");
                    DrawText(_rightPx, AuxW, AuxH, 134, y, st, barCol, 1);
                }
                if (showGuns == 0) DrawText(_rightPx, AuxW, AuxH, 12, AuxH - 130, "NO CANNON DEPLOYED", dim, 1);

                DrawText(_rightPx, AuxW, AuxH, 10, 30, "STS: " + _fireShortStatus, _weaponsArmed ? red : orange, 1);
                DrawBottomActionBar(_rightPx, AuxW, AuxH, "SEL GUN", "CLR LOCK", orange, cyan);
            }
            else if (_rightPage == RightMfdPage.BioList)
            {
                FillRect(_rightPx, AuxW, AuxH, 4, AuxH - 22, AuxW - 12, 18, new Color32(94, 34, 16, 255));
                DrawText(_rightPx, AuxW, AuxH, 10, AuxH - 17, string.Format("2/3 BIO [{0}]", GetBioFilterAscii()), orange, 1);

                if (!IsDataLinkActive)
                {
                    DrawText(_rightPx, AuxW, AuxH, 18, AuxH - 90, "RADAR LINK OFFLINE", orange, 1);
                }
                else
                {
                    List<RadarBioContact> bios = GetFilteredBioContacts();
                    DrawText(_rightPx, AuxW, AuxH, 10, AuxH - 34, string.Format("CONTACTS: {0} (TAP ROW)", bios.Count), cyan, 1);
                    int show = Mathf.Min(6, bios.Count);
                    for (int i = 0; i < show; i++)
                    {
                        RadarBioContact b = bios[i];
                        int y = AuxH - 56 - i * 24;
                        bool isLocked = _hasSelectedEntity && b.EntityObjectIndex == _selectedEntityIndex;
                        FillRect(_rightPx, AuxW, AuxH, 8, y - 4, AuxW - 18, 20, isLocked ? new Color32(82, 22, 18, 255) : new Color32(32, 16, 12, 255));

                        string tag = b.Category == RadarBioCategory.Boss ? "B"
                            : (b.Category == RadarBioCategory.Hostile ? "H"
                            : (b.Category == RadarBioCategory.Bird ? "A" : "W"));
                        Color32 tc = b.Category == RadarBioCategory.Boss ? purple
                            : (b.Category == RadarBioCategory.Hostile ? red
                            : (b.Category == RadarBioCategory.Bird ? cyan : yellow));

                        DrawText(_rightPx, AuxW, AuxH, 12, y + 6, string.Format("{0} {1:000}M {2:000}D", tag, b.Distance, b.RelativeBearingDeg), tc, 1);
                        float hp = b.MaxHealth > 0.1f ? Mathf.Clamp01(b.CurrentHealth / b.MaxHealth) : 1f;
                        FillRect(_rightPx, AuxW, AuxH, 12, y - 1, 148, 4, new Color32(55, 24, 20, 255));
                        FillRect(_rightPx, AuxW, AuxH, 12, y - 1, Mathf.RoundToInt(148f * hp), 4, tc);
                    }
                    if (show == 0) DrawText(_rightPx, AuxW, AuxH, 16, AuxH - 80, "NO MATCHING BIO", dim, 1);
                }

                DrawBottomActionBar(_rightPx, AuxW, AuxH, "FILTER", "LOCK TOP", orange, cyan);
            }
            else
            {
                FillRect(_rightPx, AuxW, AuxH, 4, AuxH - 22, AuxW - 12, 18, new Color32(94, 34, 16, 255));
                DrawText(_rightPx, AuxW, AuxH, 10, AuxH - 17, "3/3 GUN BAY POWER", orange, 1);

                List<CationCannonNode> cannons = CationCannonNode.GetActiveCannonsSnapshot();
                float totalW = 0f;
                int readyCnt = 0;
                for (int i = 0; i < cannons.Count; i++)
                {
                    if (cannons[i] == null || !cannons[i].IsPlaced) continue;
                    if (cannons[i].IsDemandingPower) totalW += cannons[i].EffectiveDemandPowerW;
                    if (cannons[i].IsReadyToFire) readyCnt++;
                }
                DrawText(_rightPx, AuxW, AuxH, 10, AuxH - 36, string.Format("RDY:{0}/{1} PWR:{2:0}W", readyCnt, cannons.Count, totalW), cyan, 1);

                int show = Mathf.Min(4, cannons.Count);
                for (int i = 0; i < show; i++)
                {
                    CationCannonNode c = cannons[i];
                    if (c == null) continue;
                    int y = AuxH - 68 - i * 32;
                    bool isSel = (_selectedCannonIndex == i);
                    FillRect(_rightPx, AuxW, AuxH, 8, y - 4, AuxW - 18, 27, isSel ? new Color32(66, 36, 18, 255) : new Color32(32, 16, 12, 255));

                    string pwrStr = c.IsGridTripped ? "TRP" : (!c.IsSwitchOn ? "OFF" : (c.IsPowered ? string.Format("{0:0}W", c.EffectiveDemandPowerW) : "NOP"));
                    Color32 sc = c.IsGridTripped ? red : (!c.IsSwitchOn ? dim : (c.IsReadyToFire ? green : cyan));
                    DrawText(_rightPx, AuxW, AuxH, 12, y + 10, string.Format("GUN #{0}  {1}", i + 1, pwrStr), isSel ? yellow : sc, 1);
                    DrawText(_rightPx, AuxW, AuxH, 120, y + 10, string.Format("{0:000}%", c.CapacitorCharge * 100f), sc, 1);

                    FillRect(_rightPx, AuxW, AuxH, 12, y, 152, 6, new Color32(52, 24, 18, 255));
                    FillRect(_rightPx, AuxW, AuxH, 12, y, Mathf.RoundToInt(152f * Mathf.Clamp01(c.CapacitorCharge)), 6, sc);
                }
                if (show == 0) DrawText(_rightPx, AuxW, AuxH, 14, AuxH - 80, "NO CANNON DEPLOYED", dim, 1);

                DrawText(_rightPx, AuxW, AuxH, 10, 30, "STS: " + _fireShortStatus, orange, 1);
                DrawBottomActionBar(_rightPx, AuxW, AuxH, "GUN PWR", "ALL PWR", orange, cyan);
            }

            _rightTex.SetPixels32(_rightPx);
            _rightTex.Apply(false);
        }

        private static void DrawBottomActionBar(Color32[] buf, int w, int h, string lblA, string lblB, Color32 colA, Color32 colB)
        {
            FillRect(buf, w, h, 8, 6, 84, 16, new Color32(16, 26, 34, 255));
            FillRect(buf, w, h, 98, 6, 84, 16, new Color32(16, 26, 34, 255));
            DrawText(buf, w, h, 14, 10, lblA, colA, 1);
            DrawText(buf, w, h, 104, 10, lblB, colB, 1);
        }

        private static Color32 EvaluateTerrainColor(float heightY)
        {
            if (heightY < -6f) return new Color32(10, 28, 48, 255);
            if (heightY < -0.5f) return new Color32(18, 72, 96, 255);
            if (heightY < 2.2f) return new Color32(165, 148, 86, 255);
            if (heightY < 10f) return new Color32(52, 142, 74, 255);
            if (heightY < 24f) return new Color32(138, 118, 68, 255);
            return new Color32(198, 92, 62, 255);
        }

        private static void SetPxSafe(Color32[] buf, int w, int h, int x, int y, Color32 col)
        {
            if (x >= 0 && x < w && y >= 0 && y < h) buf[y * w + x] = col;
        }

        private static void FillRect(Color32[] buf, int w, int h, int rx, int ry, int rw, int rh, Color32 col)
        {
            int x0 = Mathf.Max(0, rx);
            int y0 = Mathf.Max(0, ry);
            int x1 = Mathf.Min(w, rx + rw);
            int y1 = Mathf.Min(h, ry + rh);
            for (int y = y0; y < y1; y++)
            {
                int row = y * w;
                for (int x = x0; x < x1; x++) buf[row + x] = col;
            }
        }

        private static void DrawDot(Color32[] buf, int w, int h, int cx, int cy, int r, Color32 col)
        {
            int r2 = r * r;
            for (int dy = -r; dy <= r; dy++)
            {
                for (int dx = -r; dx <= r; dx++)
                {
                    if (dx * dx + dy * dy <= r2) SetPxSafe(buf, w, h, cx + dx, cy + dy, col);
                }
            }
        }

        private static void DrawDiamond(Color32[] buf, int w, int h, int cx, int cy, int r, Color32 col)
        {
            for (int dy = -r; dy <= r; dy++)
            {
                int rem = r - Mathf.Abs(dy);
                SetPxSafe(buf, w, h, cx - rem, cy + dy, col);
                SetPxSafe(buf, w, h, cx + rem, cy + dy, col);
            }
        }

        private static void DrawReticle(Color32[] buf, int w, int h, int cx, int cy, int r, Color32 col)
        {
            for (int d = -r; d <= r; d++)
            {
                if (Mathf.Abs(d) >= 3)
                {
                    SetPxSafe(buf, w, h, cx + d, cy, col);
                    SetPxSafe(buf, w, h, cx, cy + d, col);
                }
                SetPxSafe(buf, w, h, cx + d, cy - r, col);
                SetPxSafe(buf, w, h, cx + d, cy + r, col);
                SetPxSafe(buf, w, h, cx - r, cy + d, col);
                SetPxSafe(buf, w, h, cx + r, cy + d, col);
            }
        }

        // 轻量 5x7 军用点阵字库（零字体依赖，在 3D 控制台显示器上极度锐利清晰）
        private static void DrawText(Color32[] buf, int w, int h, int x, int y, string text, Color32 col, int scale)
        {
            if (string.IsNullOrEmpty(text)) return;
            int cursor = x;
            for (int i = 0; i < text.Length; i++)
            {
                byte[] rows = GetGlyph5x7(char.ToUpperInvariant(text[i]));
                if (rows != null)
                {
                    for (int r = 0; r < 7; r++)
                    {
                        byte bits = rows[r];
                        int py = y + (6 - r) * scale;
                        for (int c = 0; c < 5; c++)
                        {
                            if ((bits & (1 << (4 - c))) != 0)
                            {
                                FillRect(buf, w, h, cursor + c * scale, py, scale, scale, col);
                            }
                        }
                    }
                }
                cursor += 6 * scale;
            }
        }

        private static byte[] GetGlyph5x7(char ch)
        {
            switch (ch)
            {
                case '0': return new byte[] { 0x0E, 0x11, 0x13, 0x15, 0x19, 0x11, 0x0E };
                case '1': return new byte[] { 0x04, 0x0C, 0x04, 0x04, 0x04, 0x04, 0x0E };
                case '2': return new byte[] { 0x0E, 0x11, 0x01, 0x02, 0x04, 0x08, 0x1F };
                case '3': return new byte[] { 0x1E, 0x01, 0x01, 0x0E, 0x01, 0x01, 0x1E };
                case '4': return new byte[] { 0x02, 0x06, 0x0A, 0x12, 0x1F, 0x02, 0x02 };
                case '5': return new byte[] { 0x1F, 0x10, 0x1E, 0x01, 0x01, 0x11, 0x0E };
                case '6': return new byte[] { 0x06, 0x08, 0x10, 0x1E, 0x11, 0x11, 0x0E };
                case '7': return new byte[] { 0x1F, 0x01, 0x02, 0x04, 0x08, 0x08, 0x08 };
                case '8': return new byte[] { 0x0E, 0x11, 0x11, 0x0E, 0x11, 0x11, 0x0E };
                case '9': return new byte[] { 0x0E, 0x11, 0x11, 0x0F, 0x01, 0x02, 0x0C };
                case 'A': return new byte[] { 0x0E, 0x11, 0x11, 0x1F, 0x11, 0x11, 0x11 };
                case 'B': return new byte[] { 0x1E, 0x11, 0x11, 0x1E, 0x11, 0x11, 0x1E };
                case 'C': return new byte[] { 0x0E, 0x11, 0x10, 0x10, 0x10, 0x11, 0x0E };
                case 'D': return new byte[] { 0x1C, 0x12, 0x11, 0x11, 0x11, 0x12, 0x1C };
                case 'E': return new byte[] { 0x1F, 0x10, 0x10, 0x1E, 0x10, 0x10, 0x1F };
                case 'F': return new byte[] { 0x1F, 0x10, 0x10, 0x1E, 0x10, 0x10, 0x10 };
                case 'G': return new byte[] { 0x0E, 0x11, 0x10, 0x17, 0x11, 0x11, 0x0E };
                case 'H': return new byte[] { 0x11, 0x11, 0x11, 0x1F, 0x11, 0x11, 0x11 };
                case 'I': return new byte[] { 0x0E, 0x04, 0x04, 0x04, 0x04, 0x04, 0x0E };
                case 'K': return new byte[] { 0x11, 0x12, 0x14, 0x18, 0x14, 0x12, 0x11 };
                case 'L': return new byte[] { 0x10, 0x10, 0x10, 0x10, 0x10, 0x10, 0x1F };
                case 'M': return new byte[] { 0x11, 0x1B, 0x15, 0x15, 0x11, 0x11, 0x11 };
                case 'N': return new byte[] { 0x11, 0x19, 0x15, 0x13, 0x11, 0x11, 0x11 };
                case 'O': return new byte[] { 0x0E, 0x11, 0x11, 0x11, 0x11, 0x11, 0x0E };
                case 'P': return new byte[] { 0x1E, 0x11, 0x11, 0x1E, 0x10, 0x10, 0x10 };
                case 'Q': return new byte[] { 0x0E, 0x11, 0x11, 0x11, 0x15, 0x12, 0x0D };
                case 'R': return new byte[] { 0x1E, 0x11, 0x11, 0x1E, 0x14, 0x12, 0x11 };
                case 'S': return new byte[] { 0x0F, 0x10, 0x10, 0x0E, 0x01, 0x01, 0x1E };
                case 'T': return new byte[] { 0x1F, 0x04, 0x04, 0x04, 0x04, 0x04, 0x04 };
                case 'U': return new byte[] { 0x11, 0x11, 0x11, 0x11, 0x11, 0x11, 0x0E };
                case 'V': return new byte[] { 0x11, 0x11, 0x11, 0x11, 0x11, 0x0A, 0x04 };
                case 'W': return new byte[] { 0x11, 0x11, 0x11, 0x15, 0x15, 0x1B, 0x11 };
                case 'X': return new byte[] { 0x11, 0x11, 0x0A, 0x04, 0x0A, 0x11, 0x11 };
                case 'Y': return new byte[] { 0x11, 0x11, 0x0A, 0x04, 0x04, 0x04, 0x04 };
                case 'Z': return new byte[] { 0x1F, 0x01, 0x02, 0x04, 0x08, 0x10, 0x1F };
                case '#': return new byte[] { 0x0A, 0x0A, 0x1F, 0x0A, 0x1F, 0x0A, 0x0A };
                case ':': return new byte[] { 0x00, 0x04, 0x04, 0x00, 0x04, 0x04, 0x00 };
                case '/': return new byte[] { 0x01, 0x02, 0x02, 0x04, 0x08, 0x08, 0x10 };
                case '-': return new byte[] { 0x00, 0x00, 0x00, 0x1F, 0x00, 0x00, 0x00 };
                case '!': return new byte[] { 0x04, 0x04, 0x04, 0x04, 0x04, 0x00, 0x04 };
                case '*': return new byte[] { 0x00, 0x15, 0x0E, 0x1F, 0x0E, 0x15, 0x00 };
                case '%': return new byte[] { 0x19, 0x1A, 0x02, 0x04, 0x08, 0x0B, 0x13 };
                case '(': return new byte[] { 0x02, 0x04, 0x08, 0x08, 0x08, 0x04, 0x02 };
                case ')': return new byte[] { 0x08, 0x04, 0x02, 0x02, 0x02, 0x04, 0x08 };
                case '[': return new byte[] { 0x0E, 0x08, 0x08, 0x08, 0x08, 0x08, 0x0E };
                case ']': return new byte[] { 0x0E, 0x02, 0x02, 0x02, 0x02, 0x02, 0x0E };
                case '+': return new byte[] { 0x00, 0x04, 0x04, 0x1F, 0x04, 0x04, 0x00 };
                case '.': return new byte[] { 0x00, 0x00, 0x00, 0x00, 0x00, 0x0C, 0x0C };
                default: return null;
            }
        }
    }
}
