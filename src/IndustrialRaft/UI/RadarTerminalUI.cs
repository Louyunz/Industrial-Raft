using System;
using System.Collections.Generic;
using IndustrialRaft.Compat;
using IndustrialRaft.Machines;
using IndustrialRaft.Systems;
using UnityEngine;

namespace IndustrialRaft.UI
{
    /// <summary>
    /// 相控阵雷达与舰载阳离子炮联合战术终端 UI：
    /// 1. 左侧 PPI 雷达屏：支持综合 / 岛屿导航 / 生物追踪 / 地形测绘四模式与多量程切换，
    ///    实时绘制等高线地形热力图、岛屿光点、500m 内生物光点与旋转扫描线，支持鼠标点击锁定生物或标记炮击坐标；
    /// 2. 右上原版天线频率调谐器：4 位独立调频 + 已解锁剧情岛一键调谐 + 岛屿导航清单；
    /// 3. 右下生物目标清单与舰载阳离子炮火控台：自动联动全船阳离子炮，支持单炮打击、全舰齐射与定点坐标轰炸。
    /// </summary>
    public class RadarTerminalUI : MonoBehaviour
    {
        public static RadarTerminalUI Instance { get; private set; }

        private const int ScopeTexSize = 256;

        private PhasedArrayRadarNode _activeRadar;
        private bool _isOpen;

        private Texture2D _scopeTex;
        private Color32[] _scopePixels;
        private Texture2D _panelBgTex;
        private Texture2D _cardBgTex;
        private float _scopeRedrawTimer;

        private bool _hasSelectedEntity;
        private uint _selectedEntityIndex;
        private string _selectedEntityName = string.Empty;

        private bool _hasMarkedWorldPos;
        private Vector3 _markedWorldPos;
        private string _markedCoordLabel = string.Empty;

        private Vector2 _islandScroll;
        private Vector2 _bioScroll;
        private Vector2 _cannonScroll;
        private string _fireLog = "火控系统就绪：请在雷达屏或列表中选择目标。";

        private GUIStyle _titleStyle;
        private GUIStyle _sectionStyle;
        private GUIStyle _labelStyle;
        private GUIStyle _smallStyle;
        private GUIStyle _buttonStyle;
        private GUIStyle _activeButtonStyle;
        private GUIStyle _fireButtonStyle;
        private bool _stylesBuilt;

        public bool IsOpen { get { return _isOpen; } }
        public PhasedArrayRadarNode ActiveRadar { get { return _activeRadar; } }

        private void Awake()
        {
            Instance = this;
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }
            if (_isOpen)
            {
                Close();
            }
            if (_scopeTex != null) Destroy(_scopeTex);
            if (_panelBgTex != null) Destroy(_panelBgTex);
            if (_cardBgTex != null) Destroy(_cardBgTex);
        }

        public void Open(PhasedArrayRadarNode radar)
        {
            if (radar == null || !radar.IsPlaced)
            {
                return;
            }

            _activeRadar = radar;
            _isOpen = true;
            _scopeRedrawTimer = 0f;

            EnsureTextures();

            Helper.SetCursorVisibleAndLockState(true, CursorLockMode.None);
            try
            {
                if (SimpleMonoBehaviourSingleton<CustomInputConfig>.Instance != null)
                {
                    SimpleMonoBehaviourSingleton<CustomInputConfig>.Instance.SwitchCurrentActionMap("UI");
                }
            }
            catch
            {
            }
        }

        public void Close()
        {
            if (!_isOpen)
            {
                return;
            }
            _isOpen = false;
            _activeRadar = null;

            if (CanvasHelper.ActiveMenu == MenuType.None)
            {
                Helper.SetCursorVisibleAndLockState(false, CursorLockMode.Locked);
                try
                {
                    if (SimpleMonoBehaviourSingleton<CustomInputConfig>.Instance != null)
                    {
                        SimpleMonoBehaviourSingleton<CustomInputConfig>.Instance.SwitchCurrentActionMap("Player");
                    }
                }
                catch
                {
                }
            }
        }

        private void Update()
        {
            if (!_isOpen)
            {
                return;
            }

            if (_activeRadar == null || !_activeRadar.IsPlaced || CanvasHelper.ActiveMenu != MenuType.None)
            {
                Close();
                return;
            }

            if (Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.Tab))
            {
                Close();
                return;
            }

            // 持续维持鼠标可见与解锁状态，防止游戏内焦点切换锁回鼠标
            if (!Cursor.visible || Cursor.lockState != CursorLockMode.None)
            {
                Helper.SetCursorVisibleAndLockState(true, CursorLockMode.None);
            }

            _scopeRedrawTimer += Time.deltaTime;
            if (_scopeRedrawTimer >= 0.08f)
            {
                _scopeRedrawTimer = 0f;
                RedrawScopeTexture();
            }
        }

        private void EnsureTextures()
        {
            if (_scopeTex == null)
            {
                _scopeTex = new Texture2D(ScopeTexSize, ScopeTexSize, TextureFormat.RGBA32, false);
                _scopeTex.filterMode = FilterMode.Bilinear;
                _scopePixels = new Color32[ScopeTexSize * ScopeTexSize];
            }
            if (_panelBgTex == null)
            {
                _panelBgTex = MakeSolidTex(new Color(0.05f, 0.08f, 0.11f, 0.94f));
            }
            if (_cardBgTex == null)
            {
                _cardBgTex = MakeSolidTex(new Color(0.08f, 0.13f, 0.17f, 0.90f));
            }
        }

        private static Texture2D MakeSolidTex(Color c)
        {
            Texture2D tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            Color[] cols = new Color[] { c, c, c, c };
            tex.SetPixels(cols);
            tex.Apply();
            return tex;
        }

        private void EnsureStyles()
        {
            if (_stylesBuilt)
            {
                return;
            }
            _stylesBuilt = true;

            _titleStyle = new GUIStyle(GUI.skin.label);
            _titleStyle.fontSize = 18;
            _titleStyle.fontStyle = FontStyle.Bold;
            _titleStyle.normal.textColor = new Color(0.42f, 0.96f, 1.0f, 1f);

            _sectionStyle = new GUIStyle(GUI.skin.label);
            _sectionStyle.fontSize = 14;
            _sectionStyle.fontStyle = FontStyle.Bold;
            _sectionStyle.normal.textColor = new Color(0.70f, 0.94f, 1.0f, 1f);

            _labelStyle = new GUIStyle(GUI.skin.label);
            _labelStyle.fontSize = 13;
            _labelStyle.normal.textColor = new Color(0.88f, 0.94f, 0.96f, 1f);
            _labelStyle.wordWrap = true;

            _smallStyle = new GUIStyle(GUI.skin.label);
            _smallStyle.fontSize = 11;
            _smallStyle.normal.textColor = new Color(0.66f, 0.80f, 0.86f, 1f);

            _buttonStyle = new GUIStyle(GUI.skin.button);
            _buttonStyle.fontSize = 12;
            _buttonStyle.normal.textColor = new Color(0.88f, 0.96f, 1.0f, 1f);

            _activeButtonStyle = new GUIStyle(GUI.skin.button);
            _activeButtonStyle.fontSize = 12;
            _activeButtonStyle.fontStyle = FontStyle.Bold;
            _activeButtonStyle.normal.textColor = new Color(0.18f, 1.0f, 0.82f, 1f);

            _fireButtonStyle = new GUIStyle(GUI.skin.button);
            _fireButtonStyle.fontSize = 13;
            _fireButtonStyle.fontStyle = FontStyle.Bold;
            _fireButtonStyle.normal.textColor = new Color(1.0f, 0.45f, 0.32f, 1f);
        }

        private void OnGUI()
        {
            if (!_isOpen || _activeRadar == null)
            {
                return;
            }

            EnsureTextures();
            EnsureStyles();

            float winW = Mathf.Min(1160f, Screen.width - 40f);
            float winH = Mathf.Min(740f, Screen.height - 40f);
            float winX = (Screen.width - winW) * 0.5f;
            float winY = (Screen.height - winH) * 0.5f;
            Rect mainRect = new Rect(winX, winY, winW, winH);

            GUI.DrawTexture(mainRect, _panelBgTex);
            GUI.Box(mainRect, string.Empty);

            GUILayout.BeginArea(new Rect(winX + 14f, winY + 10f, winW - 28f, winH - 20f));

            DrawTopHeader();
            GUILayout.Space(8f);

            GUILayout.BeginHorizontal();
            // 左侧：PPI 雷达屏与模式/量程控制
            float leftW = Mathf.Clamp(winW * 0.46f, 380f, 520f);
            DrawLeftRadarColumn(leftW, winH - 96f);

            GUILayout.Space(12f);

            // 右侧：原版频率/岛屿 + 生物目标/阳离子炮火控
            DrawRightControlColumn(winW - leftW - 44f, winH - 96f);
            GUILayout.EndHorizontal();

            GUILayout.EndArea();
        }

        private void DrawTopHeader()
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label("相控阵雷达与舰载阳离子炮战术终端", _titleStyle);
            GUILayout.FlexibleSpace();

            string powerText = _activeRadar.IsGridTripped
                ? "电网跳闸"
                : (!_activeRadar.IsSwitchOn ? "已关机" : (_activeRadar.IsPowered ? "在线 160W" : "缺电 (需160W)"));
            GUILayout.Label(
                string.Format("状态: {0} | 原版天线兼容: {1} 座 | 航向: {2:0}°",
                    powerText,
                    _activeRadar.CompatibleVanillaAntennaCount,
                    Mathf.Repeat(_activeRadar.transform.eulerAngles.y, 360f)),
                _labelStyle);

            GUILayout.Space(10f);
            if (GUILayout.Button(_activeRadar.IsSwitchOn ? "关闭雷达" : "开启雷达", _buttonStyle, GUILayout.Width(84f), GUILayout.Height(26f)))
            {
                string fb;
                IndustrialNetworkSync.RequestMachineCommand(_activeRadar, "toggle", null, out fb);
                if (!string.IsNullOrEmpty(fb)) _fireLog = fb;
            }
            if (GUILayout.Button("退出 [ESC]", _buttonStyle, GUILayout.Width(86f), GUILayout.Height(26f)))
            {
                Close();
            }
            GUILayout.EndHorizontal();
        }

        private void DrawLeftRadarColumn(float width, float height)
        {
            GUILayout.BeginVertical(GUILayout.Width(width), GUILayout.Height(height));

            // 模式切换条
            GUILayout.BeginHorizontal();
            DrawModeButton("综合战术", RadarDisplayMode.Combined);
            DrawModeButton("岛屿导航", RadarDisplayMode.IslandNav);
            DrawModeButton("生物追踪", RadarDisplayMode.BioTrack);
            DrawModeButton("地形测绘", RadarDisplayMode.Terrain);
            GUILayout.EndHorizontal();

            GUILayout.Space(4f);

            // 量程切换条
            GUILayout.BeginHorizontal();
            GUILayout.Label("量程:", _smallStyle, GUILayout.Width(36f));
            if (_activeRadar.DisplayMode == RadarDisplayMode.Terrain)
            {
                DrawTerrainRangeButton(150f);
                DrawTerrainRangeButton(300f);
                DrawTerrainRangeButton(500f);
                if (GUILayout.Button("重扫地形", _buttonStyle, GUILayout.Height(22f)))
                {
                    _activeRadar.ResetTerrainGrid();
                }
            }
            else
            {
                DrawRangeButton(250f);
                DrawRangeButton(500f);
                DrawRangeButton(1500f);
                DrawRangeButton(3000f);
            }
            GUILayout.EndHorizontal();

            GUILayout.Space(6f);

            // PPI 雷达屏区域
            float scopeSide = Mathf.Min(width - 8f, height - 130f);
            Rect scopeRect = GUILayoutUtility.GetRect(scopeSide, scopeSide, GUILayout.ExpandWidth(false));
            GUI.DrawTexture(scopeRect, _scopeTex, ScaleMode.StretchToFill);
            GUI.Box(scopeRect, string.Empty);

            // 屏幕四角标注
            float activeRange = GetEffectiveScopeRange();
            GUI.Label(new Rect(scopeRect.x + 6f, scopeRect.y + 4f, 160f, 20f),
                string.Format("量程 {0:0}m | 船头朝上", activeRange), _smallStyle);
            if (_activeRadar.DisplayMode == RadarDisplayMode.Terrain || _activeRadar.DisplayMode == RadarDisplayMode.Combined)
            {
                GUI.Label(new Rect(scopeRect.xMax - 140f, scopeRect.y + 4f, 134f, 20f),
                    string.Format("地形峰高: {0:0.0}m", _activeRadar.TerrainMaxObservedHeight), _smallStyle);
            }
            GUI.Label(new Rect(scopeRect.center.x - 8f, scopeRect.y + 2f, 20f, 18f), "前", _smallStyle);

            HandleScopeClick(scopeRect, activeRange);

            GUILayout.Space(6f);

            // 图例与操作提示
            GUILayout.Label("图例: [菱框]剧情岛  [绿点]岛屿  [紫]Boss  [红]敌对  [黄]野生  [白]海鸥  [黄十字]炮击坐标", _smallStyle);
            GUILayout.Label("操作: 点击雷达屏可直接锁定生物或标记定点炮击坐标；地形色阶: 深蓝(海)→青(浅滩)→黄(沙滩)→绿(坡地)→红棕(高地)", _smallStyle);

            GUILayout.EndVertical();
        }

        private void DrawModeButton(string label, RadarDisplayMode mode)
        {
            bool active = _activeRadar.DisplayMode == mode;
            if (GUILayout.Button(label, active ? _activeButtonStyle : _buttonStyle, GUILayout.Height(26f)))
            {
                _activeRadar.DisplayMode = mode;
                Dictionary<string, string> args = new Dictionary<string, string>(StringComparer.Ordinal);
                args["mode"] = ((int)mode).ToString();
                string fb;
                IndustrialNetworkSync.RequestMachineCommand(_activeRadar, "set_mode", args, out fb);
                RedrawScopeTexture();
            }
        }

        private void DrawRangeButton(float meters)
        {
            bool active = Mathf.Abs(_activeRadar.DisplayRange - meters) < 1f;
            if (GUILayout.Button(string.Format("{0:0}m", meters), active ? _activeButtonStyle : _buttonStyle, GUILayout.Height(22f)))
            {
                _activeRadar.DisplayRange = meters;
                RedrawScopeTexture();
            }
        }

        private void DrawTerrainRangeButton(float meters)
        {
            bool active = Mathf.Abs(_activeRadar.TerrainScanRadius - meters) < 1f;
            if (GUILayout.Button(string.Format("{0:0}m", meters), active ? _activeButtonStyle : _buttonStyle, GUILayout.Height(22f)))
            {
                _activeRadar.TerrainScanRadius = meters;
                RedrawScopeTexture();
            }
        }

        private float GetEffectiveScopeRange()
        {
            if (_activeRadar.DisplayMode == RadarDisplayMode.Terrain)
            {
                return _activeRadar.TerrainScanRadius;
            }
            if (_activeRadar.DisplayMode == RadarDisplayMode.BioTrack)
            {
                return Mathf.Min(_activeRadar.DisplayRange, PhasedArrayRadarNode.BioScanRadius);
            }
            return _activeRadar.DisplayRange;
        }

        private void HandleScopeClick(Rect scopeRect, float activeRange)
        {
            Event ev = Event.current;
            if (ev == null || ev.type != EventType.MouseDown || ev.button != 0)
            {
                return;
            }
            if (!scopeRect.Contains(ev.mousePosition))
            {
                return;
            }

            float nx = ((ev.mousePosition.x - scopeRect.x) / scopeRect.width) * 2f - 1f;
            float nz = 1f - ((ev.mousePosition.y - scopeRect.y) / scopeRect.height) * 2f;
            if (nx * nx + nz * nz > 1.02f)
            {
                return;
            }

            // 1. 优先拾取靠近点击点的生物目标
            List<RadarBioContact> bios = _activeRadar.BioContacts;
            float bestDistSq = 0.0085f;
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
                _fireLog = string.Format("已锁定生物目标: {0}（距离 {1:0}m，血量 {2:0}/{3:0}）",
                    hit.DisplayName, hit.Distance, hit.CurrentHealth, hit.MaxHealth);
                ev.Use();
                return;
            }

            // 2. 未点中生物则标记为定点炮击坐标
            Vector3 worldPoint = _activeRadar.RadarNormalizedToWorldPoint(nx, nz, activeRange);
            float flatDist = Vector2.Distance(
                new Vector2(_activeRadar.transform.position.x, _activeRadar.transform.position.z),
                new Vector2(worldPoint.x, worldPoint.z));
            _hasMarkedWorldPos = true;
            _markedWorldPos = worldPoint;
            _hasSelectedEntity = false;
            _markedCoordLabel = string.Format("坐标({0:0}m, 海拔{1:0.0}m)", flatDist, worldPoint.y);
            _fireLog = "已标记定点轰炸坐标: " + _markedCoordLabel;
            ev.Use();
        }

        private void DrawRightControlColumn(float width, float height)
        {
            GUILayout.BeginVertical(GUILayout.Width(width), GUILayout.Height(height));

            // ===== 1. 原版天线频率调谐 & 岛屿导航 =====
            GUILayout.Label("一、原版天线体系频率调谐 & 岛屿追踪", _sectionStyle);
            DrawFrequencyTuner();
            GUILayout.Space(4f);

            _islandScroll = GUILayout.BeginScrollView(_islandScroll, GUILayout.Height(110f));
            List<RadarIslandContact> islands = _activeRadar.IslandContacts;
            if (!_activeRadar.IsRunning)
            {
                GUILayout.Label("雷达离线：请接通至少 160W 电网并开启电源。", _smallStyle);
            }
            else if (islands.Count == 0)
            {
                GUILayout.Label("当前雷达范围内暂未探测到岛屿。", _smallStyle);
            }
            else
            {
                for (int i = 0; i < islands.Count; i++)
                {
                    RadarIslandContact isl = islands[i];
                    string tag = isl.IsFrequencyMatched
                        ? "[已锁定频率] "
                        : (isl.IsStoryLandmark ? "[剧情] " : "[岛屿] ");
                    string freqSuffix = !string.IsNullOrEmpty(isl.FrequencyCode) ? (" #" + isl.FrequencyCode) : string.Empty;
                    GUILayout.Label(
                        string.Format("{0}{1}{2} — 距离 {3:0}m | 方位 {4:0}°",
                            tag, isl.DisplayName, freqSuffix, isl.Distance, isl.RelativeBearingDeg),
                        _labelStyle);
                }
            }
            GUILayout.EndScrollView();

            GUILayout.Space(8f);

            // ===== 2. 500m 生物目标列表 =====
            List<RadarBioContact> bios = _activeRadar.BioContacts;
            GUILayout.Label(string.Format("二、半径 500m 内生物追踪（共 {0} 个目标，点击锁定）", bios.Count), _sectionStyle);
            _bioScroll = GUILayout.BeginScrollView(_bioScroll, GUILayout.Height(150f));
            if (!_activeRadar.IsRunning)
            {
                GUILayout.Label("雷达离线。", _smallStyle);
            }
            else if (bios.Count == 0)
            {
                GUILayout.Label("半径 500m 内未探测到存活生物。", _smallStyle);
            }
            else
            {
                for (int i = 0; i < bios.Count; i++)
                {
                    RadarBioContact bio = bios[i];
                    bool isSelected = _hasSelectedEntity && _selectedEntityIndex == bio.EntityObjectIndex;
                    string catTag = bio.Category == RadarBioCategory.Boss ? "[BOSS]"
                        : (bio.Category == RadarBioCategory.Hostile ? "[敌对]"
                        : (bio.Category == RadarBioCategory.Bird ? "[空]" : "[野生]"));
                    string row = string.Format("{0} {1} | {2:0}m | 方位{3:0}° | HP {4:0}/{5:0}",
                        catTag, bio.DisplayName, bio.Distance, bio.RelativeBearingDeg, bio.CurrentHealth, bio.MaxHealth);
                    if (GUILayout.Button(row, isSelected ? _activeButtonStyle : _buttonStyle, GUILayout.Height(24f)))
                    {
                        _hasSelectedEntity = true;
                        _selectedEntityIndex = bio.EntityObjectIndex;
                        _selectedEntityName = bio.DisplayName;
                        _hasMarkedWorldPos = false;
                        _fireLog = string.Format("火控已锁定: {0}（{1:0}m）", bio.DisplayName, bio.Distance);
                    }
                }
            }
            GUILayout.EndScrollView();

            GUILayout.Space(8f);

            // ===== 3. 舰载阳离子炮火控系统 =====
            List<CationCannonNode> cannons = CationCannonNode.GetActiveCannonsSnapshot();
            GUILayout.Label(string.Format("三、舰载阳离子炮火控系统（在线 {0} 门）", cannons.Count), _sectionStyle);

            string targetSummary = _hasSelectedEntity
                ? ("当前锁定生物: " + _selectedEntityName)
                : (_hasMarkedWorldPos ? ("当前标记坐标: " + _markedCoordLabel) : "未选择打击目标（请点击生物或雷达屏）");
            GUILayout.Label(targetSummary, _labelStyle);

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("单炮打击锁定目标", _fireButtonStyle, GUILayout.Height(28f)))
            {
                ExecuteFireCommand(cannons, false);
            }
            if (GUILayout.Button("全舰阳离子炮齐射", _fireButtonStyle, GUILayout.Height(28f)))
            {
                ExecuteFireCommand(cannons, true);
            }
            GUILayout.EndHorizontal();

            GUILayout.Space(4f);
            _cannonScroll = GUILayout.BeginScrollView(_cannonScroll, GUILayout.Height(110f));
            if (cannons.Count == 0)
            {
                GUILayout.Label("未检测到已部署的舰载阳离子炮。建造并接入电网后将自动联动。", _smallStyle);
            }
            else
            {
                for (int i = 0; i < cannons.Count; i++)
                {
                    CationCannonNode c = cannons[i];
                    if (c == null) continue;
                    GUILayout.BeginHorizontal();
                    GUILayout.Label(
                        string.Format("阳离子炮 #{0} | {1} | 电容 {2:0}% | 功率 {3:0}W",
                            i + 1, c.GetCompactStatusText(), c.CapacitorCharge * 100f, c.EffectiveDemandPowerW),
                        _labelStyle);
                    if (GUILayout.Button("独立开火", _buttonStyle, GUILayout.Width(76f), GUILayout.Height(22f)))
                    {
                        ExecuteFireSingleCannon(c);
                    }
                    GUILayout.EndHorizontal();
                }
            }
            GUILayout.EndScrollView();

            GUILayout.Space(4f);
            GUILayout.Label("火控日志: " + _fireLog, _smallStyle);

            GUILayout.EndVertical();
        }

        private void DrawFrequencyTuner()
        {
            int[] freq = _activeRadar.GetFrequencyCopy();
            GUILayout.BeginHorizontal();
            GUILayout.Label("当前频率:", _labelStyle, GUILayout.Width(66f));
            for (int d = 0; d < 4; d++)
            {
                GUILayout.BeginVertical(GUILayout.Width(34f));
                if (GUILayout.Button("▲", _buttonStyle, GUILayout.Height(18f)))
                {
                    freq[d] = (freq[d] + 1) % 10;
                    SendFrequencyCommand(freq);
                }
                GUILayout.Label("  " + freq[d].ToString(), _sectionStyle);
                if (GUILayout.Button("▼", _buttonStyle, GUILayout.Height(18f)))
                {
                    freq[d] = (freq[d] + 9) % 10;
                    SendFrequencyCommand(freq);
                }
                GUILayout.EndVertical();
            }

            GUILayout.Space(8f);

            // 已解锁剧情频率快捷按钮
            GUILayout.BeginVertical();
            ChunkPointType matched;
            bool valid = _activeRadar.IsCurrentFrequencyUnlockedAndValid(out matched);
            GUILayout.Label(valid
                ? ("信号锁定: " + PhasedArrayRadarNode.GetIslandDisplayName(matched))
                : "快捷调谐（已解锁剧情频段）:", _smallStyle);

            GUILayout.BeginHorizontal();
            if (RecieverFrequency.AllFrequencies != null)
            {
                int shown = 0;
                for (int i = 0; i < RecieverFrequency.AllFrequencies.Length; i++)
                {
                    RecieverFrequency rf = RecieverFrequency.AllFrequencies[i];
                    if (rf == null || rf.numbers == null || rf.numbers.Length < 4) continue;
                    if (NoteBook.unlockedChunkPointType == null || !NoteBook.unlockedChunkPointType.Contains(rf.chunkPointType))
                    {
                        continue;
                    }
                    string shortName = PhasedArrayRadarNode.GetIslandDisplayName(rf.chunkPointType);
                    if (shortName.Length > 4) shortName = shortName.Substring(0, 4);
                    if (GUILayout.Button(shortName, _buttonStyle, GUILayout.Height(22f)))
                    {
                        SendFrequencyCommand(rf.numbers);
                    }
                    shown++;
                    if (shown == 4)
                    {
                        GUILayout.EndHorizontal();
                        GUILayout.BeginHorizontal();
                    }
                }
            }
            GUILayout.EndHorizontal();
            GUILayout.EndVertical();

            GUILayout.EndHorizontal();
        }

        private void SendFrequencyCommand(int[] freq)
        {
            Dictionary<string, string> args = new Dictionary<string, string>(StringComparer.Ordinal);
            args["f0"] = freq[0].ToString();
            args["f1"] = freq[1].ToString();
            args["f2"] = freq[2].ToString();
            args["f3"] = freq[3].ToString();
            string fb;
            IndustrialNetworkSync.RequestMachineCommand(_activeRadar, "set_freq", args, out fb);
            if (!string.IsNullOrEmpty(fb))
            {
                _fireLog = fb;
            }
        }

        private void ExecuteFireCommand(List<CationCannonNode> cannons, bool salvoAll)
        {
            if (!_hasSelectedEntity && !_hasMarkedWorldPos)
            {
                _fireLog = "开火取消：请先在生物列表或雷达屏中选择打击目标！";
                return;
            }
            if (cannons.Count == 0)
            {
                _fireLog = "开火取消：木筏上尚未部署舰载阳离子炮！";
                return;
            }

            int fired = 0;
            string lastFb = string.Empty;
            for (int i = 0; i < cannons.Count; i++)
            {
                CationCannonNode c = cannons[i];
                if (c == null || !c.IsReadyToFire)
                {
                    continue;
                }
                bool ok;
                string fb;
                if (_hasSelectedEntity)
                {
                    ok = c.RequestFireAtEntity(_selectedEntityIndex, _selectedEntityName, out fb);
                }
                else
                {
                    ok = c.RequestFireAtWorldPosition(_markedWorldPos, _markedCoordLabel, out fb);
                }
                lastFb = fb;
                if (ok)
                {
                    fired++;
                    if (!salvoAll) break;
                }
            }

            if (fired > 0)
            {
                _fireLog = string.Format("已下达打击指令：{0} 门阳离子炮进入瞄准发射序列！（{1}）", fired, lastFb);
            }
            else
            {
                _fireLog = string.IsNullOrEmpty(lastFb) ? "当前没有充能就绪的阳离子炮（请检查供电与电容充能）" : lastFb;
            }
        }

        private void ExecuteFireSingleCannon(CationCannonNode cannon)
        {
            if (cannon == null)
            {
                return;
            }
            if (!_hasSelectedEntity && !_hasMarkedWorldPos)
            {
                _fireLog = "开火取消：请先选择生物目标或点击雷达屏标记坐标！";
                return;
            }

            string fb;
            if (_hasSelectedEntity)
            {
                cannon.RequestFireAtEntity(_selectedEntityIndex, _selectedEntityName, out fb);
            }
            else
            {
                cannon.RequestFireAtWorldPosition(_markedWorldPos, _markedCoordLabel, out fb);
            }
            _fireLog = !string.IsNullOrEmpty(fb) ? fb : "已发送单炮打击指令";
        }

        // =========================================================================
        // PPI 雷达屏动态离屏光栅渲染（含地形等高热力图 + 扫描线 + 岛屿/生物光点）
        // =========================================================================

        private void RedrawScopeTexture()
        {
            if (_scopeTex == null || _activeRadar == null)
            {
                return;
            }

            int size = ScopeTexSize;
            float half = size * 0.5f;
            float invHalf = 1f / half;

            Color32 bgOut = new Color32(10, 16, 22, 255);
            Color32 bgIn = new Color32(8, 28, 34, 255);
            Color32 gridCol = new Color32(28, 92, 102, 255);

            bool running = _activeRadar.IsRunning;
            bool showTerrain = running && (_activeRadar.DisplayMode == RadarDisplayMode.Terrain || _activeRadar.DisplayMode == RadarDisplayMode.Combined);
            float activeRange = GetEffectiveScopeRange();
            float terrainRadius = _activeRadar.TerrainScanRadius;
            float[] terrainHeights = _activeRadar.TerrainHeightGrid;
            bool[] terrainValid = _activeRadar.TerrainValidGrid;
            int gridRes = PhasedArrayRadarNode.TerrainGridResolution;

            float sweepRad = Mathf.Repeat(Time.time * 1.6f, Mathf.PI * 2f);

            for (int py = 0; py < size; py++)
            {
                float ny = (py - half) * invHalf; // +1 顶部(前向 +Z)
                int rowOff = py * size;
                for (int px = 0; px < size; px++)
                {
                    float nx = (px - half) * invHalf;
                    float r2 = nx * nx + ny * ny;
                    if (r2 > 0.99f)
                    {
                        _scopePixels[rowOff + px] = bgOut;
                        continue;
                    }

                    Color32 col = bgIn;

                    // 1. 地形高程热力图
                    if (showTerrain)
                    {
                        float worldXNorm = nx * (activeRange / Mathf.Max(1f, terrainRadius));
                        float worldZNorm = ny * (activeRange / Mathf.Max(1f, terrainRadius));
                        if (Mathf.Abs(worldXNorm) <= 1f && Mathf.Abs(worldZNorm) <= 1f)
                        {
                            int gx = Mathf.Clamp(Mathf.RoundToInt((worldXNorm * 0.5f + 0.5f) * (gridRes - 1)), 0, gridRes - 1);
                            int gz = Mathf.Clamp(Mathf.RoundToInt((worldZNorm * 0.5f + 0.5f) * (gridRes - 1)), 0, gridRes - 1);
                            int gIdx = gz * gridRes + gx;
                            if (terrainValid[gIdx])
                            {
                                col = EvaluateTerrainColor(terrainHeights[gIdx]);
                            }
                        }
                    }

                    // 2. 旋转扫描扇区高亮
                    if (running)
                    {
                        float ang = Mathf.Atan2(nx, ny);
                        if (ang < 0f) ang += Mathf.PI * 2f;
                        float diff = sweepRad - ang;
                        if (diff < 0f) diff += Mathf.PI * 2f;
                        if (diff < 0.55f)
                        {
                            float glow = (1f - diff / 0.55f) * 0.35f;
                            col.r = (byte)Mathf.Min(255, col.r + Mathf.RoundToInt(40f * glow));
                            col.g = (byte)Mathf.Min(255, col.g + Mathf.RoundToInt(220f * glow));
                            col.b = (byte)Mathf.Min(255, col.b + Mathf.RoundToInt(210f * glow));
                        }
                    }

                    // 3. 同心距离环 & 十字基准线
                    float r = Mathf.Sqrt(r2);
                    if (Mathf.Abs(r - 0.25f) < 0.008f
                        || Mathf.Abs(r - 0.50f) < 0.008f
                        || Mathf.Abs(r - 0.75f) < 0.008f
                        || Mathf.Abs(r - 0.985f) < 0.012f
                        || Mathf.Abs(nx) < 0.006f
                        || Mathf.Abs(ny) < 0.006f)
                    {
                        col = gridCol;
                    }

                    _scopePixels[rowOff + px] = col;
                }
            }

            if (running)
            {
                // 4. 岛屿光点
                if (_activeRadar.DisplayMode == RadarDisplayMode.Combined || _activeRadar.DisplayMode == RadarDisplayMode.IslandNav)
                {
                    List<RadarIslandContact> islands = _activeRadar.IslandContacts;
                    for (int i = 0; i < islands.Count; i++)
                    {
                        RadarIslandContact isl = islands[i];
                        float normDist = Mathf.Clamp01(isl.Distance / activeRange);
                        if (isl.Distance > activeRange && !isl.IsStoryLandmark)
                        {
                            continue;
                        }
                        float rad = isl.RelativeBearingDeg * Mathf.Deg2Rad;
                        int cx = Mathf.RoundToInt(half + Mathf.Sin(rad) * normDist * (half - 6f));
                        int cy = Mathf.RoundToInt(half + Mathf.Cos(rad) * normDist * (half - 6f));
                        if (isl.IsFrequencyMatched)
                        {
                            DrawDiamond(cx, cy, 6, new Color32(70, 255, 235, 255));
                        }
                        else if (isl.IsStoryLandmark)
                        {
                            DrawDiamond(cx, cy, 5, new Color32(255, 200, 70, 255));
                        }
                        else
                        {
                            DrawDot(cx, cy, 3, new Color32(80, 235, 130, 255));
                        }
                    }
                }

                // 5. 500m 内生物光点
                if (_activeRadar.DisplayMode == RadarDisplayMode.Combined
                    || _activeRadar.DisplayMode == RadarDisplayMode.BioTrack
                    || _activeRadar.DisplayMode == RadarDisplayMode.Terrain)
                {
                    List<RadarBioContact> bios = _activeRadar.BioContacts;
                    for (int i = 0; i < bios.Count; i++)
                    {
                        RadarBioContact bio = bios[i];
                        if (bio.Distance > activeRange) continue;
                        float rad = bio.RelativeBearingDeg * Mathf.Deg2Rad;
                        float normDist = bio.Distance / activeRange;
                        int cx = Mathf.RoundToInt(half + Mathf.Sin(rad) * normDist * (half - 4f));
                        int cy = Mathf.RoundToInt(half + Mathf.Cos(rad) * normDist * (half - 4f));

                        Color32 dotCol;
                        int radius = 3;
                        if (bio.Category == RadarBioCategory.Boss)
                        {
                            dotCol = new Color32(255, 65, 220, 255);
                            radius = 4;
                        }
                        else if (bio.Category == RadarBioCategory.Hostile)
                        {
                            dotCol = new Color32(255, 72, 62, 255);
                        }
                        else if (bio.Category == RadarBioCategory.Bird)
                        {
                            dotCol = new Color32(235, 245, 255, 255);
                            radius = 2;
                        }
                        else
                        {
                            dotCol = new Color32(235, 220, 80, 255);
                        }

                        DrawDot(cx, cy, radius, dotCol);

                        if (_hasSelectedEntity && bio.EntityObjectIndex == _selectedEntityIndex)
                        {
                            DrawReticle(cx, cy, 8, new Color32(255, 95, 65, 255));
                        }
                    }
                }

                // 6. 定点轰炸坐标标记
                if (_hasMarkedWorldPos)
                {
                    Vector3 delta = _markedWorldPos - _activeRadar.transform.position;
                    delta.y = 0f;
                    Vector3 fwd = _activeRadar.transform.forward;
                    fwd.y = 0f;
                    if (fwd.sqrMagnitude < 0.0001f) fwd = Vector3.forward;
                    fwd.Normalize();
                    Vector3 right = Vector3.Cross(Vector3.up, fwd).normalized;
                    float nx = Vector3.Dot(delta, right) / activeRange;
                    float nz = Vector3.Dot(delta, fwd) / activeRange;
                    if (nx * nx + nz * nz <= 1.0f)
                    {
                        int cx = Mathf.RoundToInt(half + nx * (half - 4f));
                        int cy = Mathf.RoundToInt(half + nz * (half - 4f));
                        DrawReticle(cx, cy, 7, new Color32(255, 225, 60, 255));
                    }
                }
            }

            // 木筏中心白点
            DrawDot((int)half, (int)half, 3, new Color32(255, 255, 255, 255));

            _scopeTex.SetPixels32(_scopePixels);
            _scopeTex.Apply(false);
        }

        private static Color32 EvaluateTerrainColor(float heightY)
        {
            if (heightY < -6f) return new Color32(10, 28, 48, 255);      // 深海
            if (heightY < -0.5f) return new Color32(18, 72, 96, 255);    // 浅滩/暗礁
            if (heightY < 2.2f) return new Color32(165, 148, 86, 255);   // 沙滩/海岸线
            if (heightY < 10f) return new Color32(52, 142, 74, 255);     // 丘陵草地
            if (heightY < 24f) return new Color32(138, 118, 68, 255);    // 山脊岩石
            return new Color32(198, 92, 62, 255);                        // 高峰/建筑顶
        }

        private void DrawDot(int cx, int cy, int radius, Color32 col)
        {
            int r2 = radius * radius;
            for (int dy = -radius; dy <= radius; dy++)
            {
                int y = cy + dy;
                if (y < 0 || y >= ScopeTexSize) continue;
                int row = y * ScopeTexSize;
                for (int dx = -radius; dx <= radius; dx++)
                {
                    if (dx * dx + dy * dy > r2) continue;
                    int x = cx + dx;
                    if (x < 0 || x >= ScopeTexSize) continue;
                    _scopePixels[row + x] = col;
                }
            }
        }

        private void DrawDiamond(int cx, int cy, int radius, Color32 col)
        {
            for (int dy = -radius; dy <= radius; dy++)
            {
                int y = cy + dy;
                if (y < 0 || y >= ScopeTexSize) continue;
                int rem = radius - Mathf.Abs(dy);
                SetPixelSafe(cx - rem, y, col);
                SetPixelSafe(cx + rem, y, col);
            }
        }

        private void DrawReticle(int cx, int cy, int radius, Color32 col)
        {
            for (int d = -radius; d <= radius; d++)
            {
                if (Mathf.Abs(d) < 3) continue;
                SetPixelSafe(cx + d, cy, col);
                SetPixelSafe(cx, cy + d, col);
            }
            for (int d = -radius; d <= radius; d++)
            {
                SetPixelSafe(cx + d, cy - radius, col);
                SetPixelSafe(cx + d, cy + radius, col);
                SetPixelSafe(cx - radius, cy + d, col);
                SetPixelSafe(cx + radius, cy + d, col);
            }
        }

        private void SetPixelSafe(int x, int y, Color32 col)
        {
            if (x >= 0 && x < ScopeTexSize && y >= 0 && y < ScopeTexSize)
            {
                _scopePixels[y * ScopeTexSize + x] = col;
            }
        }
    }
}
