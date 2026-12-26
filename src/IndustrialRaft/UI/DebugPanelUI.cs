using System;
using System.Collections.Generic;
using IndustrialRaft.Compat;
using IndustrialRaft.Core;
using IndustrialRaft.Items;
using IndustrialRaft.Machines;
using IndustrialRaft.Systems.TechTree;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.UI
{
    /// <summary>
    /// 按快捷键（默认 F7）开关的统一调试面板：
    /// 1. 物品发放（预设套装 + 模组建筑/工具材料/原版常用 + 全物品搜索与自定义数量）；
    /// 2. 碰撞箱与交互体线框调试开关；
    /// 3. 阳离子炮冲击帧独立预览（黑帧 / 白帧 / 红帧分开直接显示、实时/定格切换、完整3拍与十字爆炸测试）。
    /// </summary>
    public sealed class DebugPanelUI : MonoBehaviour
    {
        private enum DebugTab
        {
            Items = 0,
            TechTree = 1,
            Colliders = 2,
            ImpactFrame = 3
        }

        private enum ItemCategory
        {
            ModBuildings = 0,
            ModToolsAndMaterials = 1,
            VanillaCommon = 2,
            AllGameItems = 3
        }

        private struct PresetItemEntry
        {
            public string UniqueName;
            public string Label;
            public bool IsWindTurbineSpecial;

            public PresetItemEntry(string uniqueName, string label, bool isWindTurbineSpecial)
            {
                UniqueName = uniqueName;
                Label = label;
                IsWindTurbineSpecial = isWindTurbineSpecial;
            }
        }

        public static DebugPanelUI Instance { get; private set; }
        public bool IsOpen { get { return _isOpen; } }

        private ColliderDebugOverlay _colliderOverlay;
        private KeyCode _hotkey = KeyCode.F7;
        private bool _isOpen;
        private DebugTab _activeTab = DebugTab.Items;
        private ItemCategory _itemCategory = ItemCategory.ModBuildings;
        private int _giveAmount = 1;
        private string _searchText = string.Empty;
        private string _statusMessage = "就绪：按 F7 或 Esc 关闭面板，拖动标题栏可移动窗口。";
        private Vector2 _itemScroll;
        private Vector2 _techScroll;

        private Rect _windowRect = new Rect(24f, 40f, 540f, 640f);
        private bool _windowInitialized;

        private Texture2D _panelBgTex;
        private Texture2D _cardBgTex;
        private Texture2D _btnNormalTex;
        private Texture2D _btnHoverTex;
        private Texture2D _btnActiveTex;
        private Texture2D _btnDangerTex;
        private bool _stylesBuilt;

        private GUIStyle _windowStyle;
        private GUIStyle _titleStyle;
        private GUIStyle _sectionStyle;
        private GUIStyle _labelStyle;
        private GUIStyle _smallStyle;
        private GUIStyle _buttonStyle;
        private GUIStyle _activeButtonStyle;
        private GUIStyle _dangerButtonStyle;
        private GUIStyle _bannerStyle;

        private static readonly int[] AmountOptions = new int[] { 1, 5, 10, 20, 50 };

        private readonly List<PresetItemEntry> _modBuildingEntries = new List<PresetItemEntry>();
        private readonly List<PresetItemEntry> _modToolAndMaterialEntries = new List<PresetItemEntry>();

        private static readonly PresetItemEntry[] VanillaCommonEntries = new PresetItemEntry[]
        {
            new PresetItemEntry("Hammer", "建造锤 (Hammer)", false),
            new PresetItemEntry("Arrow_Metal", "金属箭 (Arrow_Metal)", false),
            new PresetItemEntry("Plank", "木板 (Plank)", false),
            new PresetItemEntry("Plastic", "塑料 (Plastic)", false),
            new PresetItemEntry("Thatch", "棕榈叶 (Thatch)", false),
            new PresetItemEntry("Scrap", "废铁 (Scrap)", false),
            new PresetItemEntry("Rope", "绳子 (Rope)", false),
            new PresetItemEntry("Nail", "钉子 (Nail)", false),
            new PresetItemEntry("Hinge", "铰链 (Hinge)", false),
            new PresetItemEntry("Bolt", "螺栓 (Bolt)", false),
            new PresetItemEntry("Glass", "玻璃 (Glass)", false),
            new PresetItemEntry("VineGoo", "葡萄藤粘液 (VineGoo)", false),
            new PresetItemEntry("MetalOre", "铁矿石 (MetalOre)", false),
            new PresetItemEntry("CopperOre", "铜矿石 (CopperOre)", false),
            new PresetItemEntry("TitaniumOre", "钛矿石 (TitaniumOre)", false),
            new PresetItemEntry("MetalIngot", "金属锭 (MetalIngot)", false),
            new PresetItemEntry("CopperIngot", "铜锭 (CopperIngot)", false),
            new PresetItemEntry("TitaniumIngot", "钛锭 (TitaniumIngot)", false),
            new PresetItemEntry("CircuitBoard", "电路板 (CircuitBoard)", false),
            new PresetItemEntry("Battery", "电池 (Battery)", false),
            new PresetItemEntry("BioFuel", "生物燃料 (BioFuel)", false),
            new PresetItemEntry("ExplosivePowder", "爆炸粉末 (ExplosivePowder)", false)
        };

        public void Initialize(ColliderDebugOverlay colliderOverlay)
        {
            Initialize(colliderOverlay, KeyCode.F7);
        }

        public void Initialize(ColliderDebugOverlay colliderOverlay, KeyCode hotkey)
        {
            _colliderOverlay = colliderOverlay;
            SetHotkeyLabel(hotkey);
        }

        public void SetHotkeyLabel(KeyCode hotkey)
        {
            _hotkey = hotkey;
            if (string.IsNullOrEmpty(_statusMessage) || _statusMessage.StartsWith("就绪："))
            {
                _statusMessage = string.Format("就绪：按 {0} 或 Esc 关闭面板，拖动标题栏可移动窗口。", _hotkey);
            }
        }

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
            CationImpactFrameOverlay.ClearPreview();
            if (_panelBgTex != null) Destroy(_panelBgTex);
            if (_cardBgTex != null) Destroy(_cardBgTex);
            if (_btnNormalTex != null) Destroy(_btnNormalTex);
            if (_btnHoverTex != null) Destroy(_btnHoverTex);
            if (_btnActiveTex != null) Destroy(_btnActiveTex);
            if (_btnDangerTex != null) Destroy(_btnDangerTex);
        }

        public void Toggle()
        {
            if (_isOpen)
            {
                Close();
            }
            else
            {
                Open();
            }
        }

        public void Open()
        {
            if (_isOpen)
            {
                return;
            }

            _isOpen = true;
            RefreshDynamicModEntries();
            if (!_windowInitialized)
            {
                float w = Mathf.Min(560f, Screen.width - 40f);
                float h = Mathf.Min(650f, Screen.height - 60f);
                _windowRect = new Rect(Screen.width - w - 24f, 30f, w, h);
                _windowInitialized = true;
            }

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

            if (!RaftGameFacade.IsAnyMenuOpen)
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

            if (Input.GetKeyDown(KeyCode.Escape))
            {
                Close();
            }
            else if (RaftGameFacade.IsAnyMenuOpen)
            {
                Close();
            }
        }

        private static Texture2D MakeSolidTex(Color color)
        {
            Texture2D tex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            tex.SetPixel(0, 0, color);
            tex.Apply();
            return tex;
        }

        private void EnsureStyles()
        {
            if (_stylesBuilt)
            {
                return;
            }

            _panelBgTex = MakeSolidTex(new Color(0.06f, 0.08f, 0.11f, 0.94f));
            _cardBgTex = MakeSolidTex(new Color(0.11f, 0.14f, 0.19f, 0.92f));
            _btnNormalTex = MakeSolidTex(new Color(0.16f, 0.21f, 0.28f, 0.96f));
            _btnHoverTex = MakeSolidTex(new Color(0.22f, 0.30f, 0.40f, 0.98f));
            _btnActiveTex = MakeSolidTex(new Color(0.13f, 0.44f, 0.68f, 0.98f));
            _btnDangerTex = MakeSolidTex(new Color(0.68f, 0.13f, 0.17f, 0.98f));

            _windowStyle = new GUIStyle(GUI.skin.box);
            _windowStyle.normal.background = _panelBgTex;
            _windowStyle.padding = new RectOffset(12, 12, 10, 12);

            _titleStyle = new GUIStyle(GUI.skin.label);
            _titleStyle.fontSize = 16;
            _titleStyle.fontStyle = FontStyle.Bold;
            _titleStyle.normal.textColor = new Color(0.86f, 0.94f, 1f, 1f);

            _sectionStyle = new GUIStyle(GUI.skin.label);
            _sectionStyle.fontSize = 13;
            _sectionStyle.fontStyle = FontStyle.Bold;
            _sectionStyle.normal.textColor = new Color(0.55f, 0.84f, 1f, 1f);

            _labelStyle = new GUIStyle(GUI.skin.label);
            _labelStyle.fontSize = 13;
            _labelStyle.richText = true;
            _labelStyle.wordWrap = true;
            _labelStyle.normal.textColor = new Color(0.92f, 0.95f, 0.98f, 1f);

            _smallStyle = new GUIStyle(GUI.skin.label);
            _smallStyle.fontSize = 12;
            _smallStyle.richText = true;
            _smallStyle.wordWrap = true;
            _smallStyle.normal.textColor = new Color(0.75f, 0.82f, 0.88f, 1f);

            _buttonStyle = new GUIStyle(GUI.skin.button);
            _buttonStyle.fontSize = 12;
            _buttonStyle.normal.background = _btnNormalTex;
            _buttonStyle.hover.background = _btnHoverTex;
            _buttonStyle.active.background = _btnActiveTex;
            _buttonStyle.normal.textColor = Color.white;
            _buttonStyle.hover.textColor = Color.white;
            _buttonStyle.active.textColor = Color.white;

            _activeButtonStyle = new GUIStyle(_buttonStyle);
            _activeButtonStyle.fontStyle = FontStyle.Bold;
            _activeButtonStyle.normal.background = _btnActiveTex;
            _activeButtonStyle.hover.background = _btnActiveTex;

            _dangerButtonStyle = new GUIStyle(_buttonStyle);
            _dangerButtonStyle.fontStyle = FontStyle.Bold;
            _dangerButtonStyle.normal.background = _btnDangerTex;
            _dangerButtonStyle.hover.background = _btnDangerTex;

            _bannerStyle = new GUIStyle(GUI.skin.box);
            _bannerStyle.normal.background = _panelBgTex;
            _bannerStyle.alignment = TextAnchor.MiddleCenter;
            _bannerStyle.fontSize = 13;
            _bannerStyle.fontStyle = FontStyle.Bold;
            _bannerStyle.normal.textColor = new Color(1f, 0.90f, 0.35f, 1f);

            _stylesBuilt = true;
        }

        private void OnGUI()
        {
            EnsureStyles();

            // 即使面板已关闭，若冲击帧仍在独立预览中，在屏幕顶部给出极简提示条
            ImpactFramePreviewMode previewMode = CationImpactFrameOverlay.CurrentPreviewMode;
            if (!_isOpen && previewMode != ImpactFramePreviewMode.None)
            {
                string modeLabel = GetPreviewModeLabel(previewMode);
                float bw = 430f;
                GUI.Box(
                    new Rect((Screen.width - bw) * 0.5f, 12f, bw, 28f),
                    string.Format("冲击帧预览中：{0}（按 {1} 打开调试面板切换/关闭）", modeLabel, _hotkey),
                    _bannerStyle);
            }

            if (!_isOpen)
            {
                return;
            }

            _windowRect.x = Mathf.Clamp(_windowRect.x, 8f, Mathf.Max(8f, Screen.width - _windowRect.width - 8f));
            _windowRect.y = Mathf.Clamp(_windowRect.y, 8f, Mathf.Max(8f, Screen.height - _windowRect.height - 8f));
            _windowRect = GUI.Window(29088, _windowRect, DrawWindow, string.Empty, _windowStyle);
        }

        private void DrawWindow(int windowId)
        {
            // 顶部标题栏（可拖动）
            GUILayout.BeginHorizontal();
            GUILayout.Label(string.Format("木筏重工 调试面板 [{0}]", _hotkey), _titleStyle);
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("关闭 [Esc]", _dangerButtonStyle, GUILayout.Width(86f), GUILayout.Height(24f)))
            {
                Close();
            }
            GUILayout.EndHorizontal();

            GUILayout.Space(6f);

            // 主功能页签
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("给予物品", _activeTab == DebugTab.Items ? _activeButtonStyle : _buttonStyle, GUILayout.Height(28f)))
            {
                _activeTab = DebugTab.Items;
            }
            if (GUILayout.Button("科技树", _activeTab == DebugTab.TechTree ? _activeButtonStyle : _buttonStyle, GUILayout.Height(28f)))
            {
                _activeTab = DebugTab.TechTree;
            }
            if (GUILayout.Button("碰撞箱调试", _activeTab == DebugTab.Colliders ? _activeButtonStyle : _buttonStyle, GUILayout.Height(28f)))
            {
                _activeTab = DebugTab.Colliders;
            }
            if (GUILayout.Button("冲击帧黑/白预览", _activeTab == DebugTab.ImpactFrame ? _activeButtonStyle : _buttonStyle, GUILayout.Height(28f)))
            {
                _activeTab = DebugTab.ImpactFrame;
            }
            GUILayout.EndHorizontal();

            GUILayout.Space(8f);

            if (_activeTab == DebugTab.Items)
            {
                DrawItemsTab();
            }
            else if (_activeTab == DebugTab.TechTree)
            {
                DrawTechTreeTab();
            }
            else if (_activeTab == DebugTab.Colliders)
            {
                DrawCollidersTab();
            }
            else
            {
                DrawImpactFrameTab();
            }

            GUILayout.FlexibleSpace();
            GUILayout.Space(4f);
            GUILayout.Label(_statusMessage, _smallStyle);

            GUI.DragWindow(new Rect(0f, 0f, _windowRect.width - 96f, 34f));
        }

        private void DrawTechTreeTab()
        {
            TechNodeDefinition[] nodes = TechTreeCatalog.GetAllNodes();
            int unlockedCount = TechTreeRuntime.State.UnlockedCount;
            GUILayout.Label(string.Format("工业科技树状态：已解锁 {0} / {1}", unlockedCount, nodes.Length), _sectionStyle);

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("全部解锁", _activeButtonStyle, GUILayout.Height(28f)))
            {
                TechTreeRuntime.UnlockAllTech(true);
                _statusMessage = string.Format("已全部解锁科技（{0}/{0}）。", nodes.Length);
            }
            if (GUILayout.Button("全部锁定", _dangerButtonStyle, GUILayout.Height(28f)))
            {
                TechTreeRuntime.LockAllTech(true);
                _statusMessage = "已全部锁定科技（仅保留电缆、连接器与超级计算机）。";
            }
            GUILayout.EndHorizontal();

            GUILayout.Space(8f);

            _techScroll = GUILayout.BeginScrollView(_techScroll, GUILayout.ExpandHeight(true));
            for (int i = 0; i < nodes.Length; i++)
            {
                TechNodeDefinition node = nodes[i];
                bool isUnlocked = TechTreeRuntime.State.IsUnlocked(node.Id);
                string title = LocalizationStore.T(node.LocKey + ".name");
                string statusTag = isUnlocked
                    ? "<color=#5CE68A>[已解锁]</color>"
                    : "<color=#FF9966>[未解锁]</color>";

                GUILayout.BeginHorizontal();
                GUILayout.Label(
                    string.Format("T{0}  {1}  {2}\n<size=11><color=#9BB0C2>{3}</color></size>", node.Tier, title, statusTag, node.Id),
                    _labelStyle,
                    GUILayout.ExpandWidth(true));

                if (isUnlocked)
                {
                    if (GUILayout.Button("锁定", _dangerButtonStyle, GUILayout.Width(72f), GUILayout.Height(30f)))
                    {
                        if (TechTreeRuntime.LockTech(node.Id, true))
                        {
                            _statusMessage = "已锁定科技：" + title;
                        }
                    }
                }
                else
                {
                    if (GUILayout.Button("解锁", _activeButtonStyle, GUILayout.Width(72f), GUILayout.Height(30f)))
                    {
                        if (TechTreeRuntime.UnlockTech(node.Id, true))
                        {
                            _statusMessage = "已解锁科技：" + title;
                        }
                    }
                }
                GUILayout.EndHorizontal();
                GUILayout.Space(4f);
            }
            GUILayout.EndScrollView();
        }

        private void DrawItemsTab()
        {
            GUILayout.Label("一键套装发放", _sectionStyle);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("生存测试全套", _buttonStyle, GUILayout.Height(26f)))
            {
                GiveFullSurvivalKit();
            }
            if (GUILayout.Button("阳离子炮+雷达套", _buttonStyle, GUILayout.Height(26f)))
            {
                GiveCannonRadarKit();
            }
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("全套电动工具", _buttonStyle, GUILayout.Height(26f)))
            {
                GiveElectricToolsKit();
            }
            if (GUILayout.Button("常用建造与矿石", _buttonStyle, GUILayout.Height(26f)))
            {
                GiveMaterialsKit();
            }
            GUILayout.EndHorizontal();

            GUILayout.Space(8f);

            // 数量选择
            GUILayout.BeginHorizontal();
            GUILayout.Label("单次发放数量：", _labelStyle, GUILayout.Width(96f));
            for (int i = 0; i < AmountOptions.Length; i++)
            {
                int amt = AmountOptions[i];
                if (GUILayout.Button("x" + amt, _giveAmount == amt ? _activeButtonStyle : _buttonStyle, GUILayout.Height(24f)))
                {
                    _giveAmount = amt;
                }
            }
            GUILayout.EndHorizontal();

            GUILayout.Space(6f);

            // 分类按钮
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("模组建筑", _itemCategory == ItemCategory.ModBuildings ? _activeButtonStyle : _buttonStyle, GUILayout.Height(24f)))
            {
                _itemCategory = ItemCategory.ModBuildings;
            }
            if (GUILayout.Button("工具/矿粉", _itemCategory == ItemCategory.ModToolsAndMaterials ? _activeButtonStyle : _buttonStyle, GUILayout.Height(24f)))
            {
                _itemCategory = ItemCategory.ModToolsAndMaterials;
            }
            if (GUILayout.Button("原版常用", _itemCategory == ItemCategory.VanillaCommon ? _activeButtonStyle : _buttonStyle, GUILayout.Height(24f)))
            {
                _itemCategory = ItemCategory.VanillaCommon;
            }
            if (GUILayout.Button("全部物品", _itemCategory == ItemCategory.AllGameItems ? _activeButtonStyle : _buttonStyle, GUILayout.Height(24f)))
            {
                _itemCategory = ItemCategory.AllGameItems;
            }
            GUILayout.EndHorizontal();

            GUILayout.Space(4f);
            GUILayout.BeginHorizontal();
            GUILayout.Label("搜索：", _labelStyle, GUILayout.Width(44f));
            _searchText = GUILayout.TextField(_searchText ?? string.Empty);
            if (GUILayout.Button("清空", _buttonStyle, GUILayout.Width(48f), GUILayout.Height(22f)))
            {
                _searchText = string.Empty;
            }
            GUILayout.EndHorizontal();

            GUILayout.Space(6f);
            _itemScroll = GUILayout.BeginScrollView(_itemScroll, GUILayout.Height(350f));

            if (_itemCategory == ItemCategory.AllGameItems)
            {
                DrawAllGameItemsList();
            }
            else if (_itemCategory == ItemCategory.VanillaCommon)
            {
                DrawPresetItemGrid(VanillaCommonEntries);
            }
            else
            {
                if (_modBuildingEntries.Count <= 1 && _modToolAndMaterialEntries.Count == 0)
                {
                    RefreshDynamicModEntries();
                }

                IList<PresetItemEntry> list = _itemCategory == ItemCategory.ModBuildings
                    ? (IList<PresetItemEntry>)_modBuildingEntries
                    : (IList<PresetItemEntry>)_modToolAndMaterialEntries;

                DrawPresetItemGrid(list);
            }

            GUILayout.EndScrollView();
        }

        private void RefreshDynamicModEntries()
        {
            CustomItemRegistry.EnsureRegistered();
            _modBuildingEntries.Clear();
            _modToolAndMaterialEntries.Clear();

            Item_Base[] customItems = CustomItemRegistry.GetAllCustomItems();
            if (customItems != null)
            {
                for (int i = 0; i < customItems.Length; i++)
                {
                    Item_Base item = customItems[i];
                    if (item == null || string.IsNullOrEmpty(item.UniqueName))
                    {
                        continue;
                    }

                    // 建筑锤结构构件（如斜甲板双开门）不可放进背包手持，从 F7 物品发放器隐藏
                    if (item.settings_buildable != null && item.settings_buildable.HasBuildablePrefabs && !item.settings_buildable.Placeable)
                    {
                        continue;
                    }

                    string label = item.settings_Inventory != null && !string.IsNullOrEmpty(item.settings_Inventory.DisplayName)
                        ? item.settings_Inventory.DisplayName
                        : item.UniqueName;

                    bool isBuilding = (item.settings_buildable != null && item.settings_buildable.HasBuildablePrefabs)
                        || string.Equals(item.UniqueName, PluginInfo.ItemNameCableConnector, StringComparison.Ordinal)
                        || string.Equals(item.UniqueName, PluginInfo.ItemNameConveyorBelt, StringComparison.Ordinal);

                    if (isBuilding)
                    {
                        _modBuildingEntries.Add(new PresetItemEntry(item.UniqueName, label, false));
                    }
                    else
                    {
                        _modToolAndMaterialEntries.Add(new PresetItemEntry(item.UniqueName, label, false));
                    }
                }
            }

            _modBuildingEntries.Add(new PresetItemEntry("WindTurbine", "原版风力发电机", true));
        }

        private void DrawPresetItemGrid(IList<PresetItemEntry> entries)
        {
            string filter = (_searchText ?? string.Empty).Trim();
            int col = 0;
            for (int i = 0; i < entries.Count; i++)
            {
                PresetItemEntry e = entries[i];
                if (!string.IsNullOrEmpty(filter)
                    && e.Label.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0
                    && e.UniqueName.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0)
                {
                    continue;
                }

                if (col == 0) GUILayout.BeginHorizontal();

                if (GUILayout.Button(string.Format("{0} (x{1})", e.Label, _giveAmount), _buttonStyle, GUILayout.Height(28f)))
                {
                    GiveSingleItem(e.UniqueName, e.Label, _giveAmount, e.IsWindTurbineSpecial);
                }

                col++;
                if (col == 2)
                {
                    GUILayout.EndHorizontal();
                    col = 0;
                }
            }

            if (col == 1)
            {
                GUILayout.EndHorizontal();
            }
        }

        private void DrawAllGameItemsList()
        {
            CustomItemRegistry.EnsureRegistered();
            List<Item_Base> all = ItemManager.GetAllItems();
            if (all == null || all.Count == 0)
            {
                GUILayout.Label("ItemManager 尚未初始化或无可用物品。", _smallStyle);
                return;
            }

            string filter = (_searchText ?? string.Empty).Trim();
            int shown = 0;
            const int MaxShown = 120;

            for (int i = 0; i < all.Count; i++)
            {
                Item_Base item = all[i];
                if (item == null || string.IsNullOrEmpty(item.UniqueName))
                {
                    continue;
                }

                string displayName = item.settings_Inventory != null && !string.IsNullOrEmpty(item.settings_Inventory.DisplayName)
                    ? item.settings_Inventory.DisplayName
                    : item.UniqueName;

                if (!string.IsNullOrEmpty(filter)
                    && displayName.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0
                    && item.UniqueName.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0)
                {
                    continue;
                }

                if (shown >= MaxShown)
                {
                    GUILayout.Label("匹配项超过 120 条，请输入关键词进一步筛选。", _smallStyle);
                    break;
                }

                GUILayout.BeginHorizontal();
                GUILayout.Label(string.Format("[{0}] {1}  <color=#8FA6BC>({2})</color>", item.UniqueIndex, displayName, item.UniqueName), _smallStyle);
                if (GUILayout.Button("+" + _giveAmount, _buttonStyle, GUILayout.Width(54f), GUILayout.Height(22f)))
                {
                    GiveSingleItem(item.UniqueName, displayName, _giveAmount, false);
                }
                GUILayout.EndHorizontal();
                shown++;
            }

            if (shown == 0)
            {
                GUILayout.Label("未找到匹配的物品。", _smallStyle);
            }
        }

        private void DrawCollidersTab()
        {
            bool enabled = _colliderOverlay != null && _colliderOverlay.IsEnabled;

            GUILayout.Label("碰撞箱 & 交互体实时线框调试", _sectionStyle);
            GUILayout.Space(6f);

            GUILayout.Label(
                string.Format("当前状态：{0}", enabled ? "<color=#33F259><b>已开启</b></color>" : "<color=#AAAAAA><b>已关闭</b></color>"),
                _labelStyle);

            GUILayout.Space(8f);
            if (GUILayout.Button(
                enabled ? "关闭碰撞箱调试视图" : "开启碰撞箱调试视图",
                enabled ? _dangerButtonStyle : _activeButtonStyle,
                GUILayout.Height(36f)))
            {
                if (_colliderOverlay != null)
                {
                    _colliderOverlay.Toggle();
                    _statusMessage = _colliderOverlay.IsEnabled
                        ? "已开启碰撞箱 & 交互体实时调试视图。"
                        : "已关闭碰撞箱调试视图。";
                }
            }

            GUILayout.Space(14f);
            GUILayout.Label("线框颜色图例（半径 16m 内实时扫描）", _sectionStyle);
            GUILayout.Space(4f);
            GUILayout.Label("<color=#33F259>■ 绿色</color>：木筏重工 机器实体碰撞体（Solid / Block）", _labelStyle);
            GUILayout.Label("<color=#1AEBFF>■ 青色</color>：射线交互区（RaycastInteractable，如投料/取料/普通交互盒）", _labelStyle);
            GUILayout.Label("<color=#FFC71F>■ 橙黄</color>：控制台独立仪表与开关交互体（InstrumentInteractNode）", _labelStyle);
            GUILayout.Label("<color=#C25CFF>■ 淡紫</color>：放置重叠检测盒（AdvancedCollision OverlapBox）", _labelStyle);
            GUILayout.Space(8f);
            GUILayout.Label("开启后左上角会同步显示准星 5m 内命中的前 4 个碰撞体（按距离排序），便于排查射线遮挡。", _smallStyle);
        }

        private void DrawImpactFrameTab()
        {
            ImpactFramePreviewMode mode = CationImpactFrameOverlay.CurrentPreviewMode;
            bool live = CationImpactFrameOverlay.IsLivePreviewEnabled;

            GUILayout.Label("冲击帧单阶段分开直接预览（矢量集中线 + 十字星芒 + 径向二值化）", _sectionStyle);
            GUILayout.Space(4f);
            GUILayout.Label(
                string.Format("当前预览状态：<color=#FFE040><b>{0}</b></color>", GetPreviewModeLabel(mode)),
                _labelStyle);
            GUILayout.Label(string.Format("提示：可拖动本窗口到屏幕一侧，或按 {0} 暂时收起面板以全屏观察当前冲击帧画面。", _hotkey), _smallStyle);

            GUILayout.Space(10f);

            if (GUILayout.Button(
                "关闭预览（恢复正常游戏画面）",
                mode == ImpactFramePreviewMode.None ? _activeButtonStyle : _dangerButtonStyle,
                GUILayout.Height(32f)))
            {
                CationImpactFrameOverlay.SetPreviewMode(ImpactFramePreviewMode.None, live);
                _statusMessage = "已关闭冲击帧预览，恢复正常画面。";
            }

            GUILayout.Space(8f);

            float curMs = CationImpactFrameOverlay.ConfiguredDuration * 1000f;
            int p1Ms = Mathf.RoundToInt(curMs * 0.27f);
            int p2Ms = Mathf.RoundToInt(curMs * 0.41f);
            int p3Ms = Mathf.RoundToInt(curMs) - p1Ms - p2Ms;

            if (GUILayout.Button(
                string.Format("阶段1：极短白闪（~{0}ms — 全屏过曝白 + 命中点极细黑色十字裂痕）", p1Ms),
                mode == ImpactFramePreviewMode.WhiteFlashPhase ? _activeButtonStyle : _buttonStyle,
                GUILayout.Height(34f)))
            {
                CationImpactFrameOverlay.SetPreviewMode(ImpactFramePreviewMode.WhiteFlashPhase, live);
                _statusMessage = "正在显示【阶段1：极短白闪 + 黑色十字裂痕】。";
            }

            GUILayout.Space(6f);

            if (GUILayout.Button(
                string.Format("阶段2：黑帧（~{0}ms — 黑底白线剪影 + 88根极细白集中线 + 十字星芒）", p2Ms),
                mode == ImpactFramePreviewMode.BlackPhase ? _activeButtonStyle : _buttonStyle,
                GUILayout.Height(36f)))
            {
                CationImpactFrameOverlay.SetPreviewMode(ImpactFramePreviewMode.BlackPhase, live);
                _statusMessage = "正在显示【阶段2：黑帧（黑底白线 + 尖刺集中线 + 白光十字）】。";
            }

            GUILayout.Space(6f);

            if (GUILayout.Button(
                string.Format("阶段3：反相帧（~{0}ms — 黑空亮海反相 + 88根纯白针状集中线 + 极细十字星芒）", p3Ms),
                mode == ImpactFramePreviewMode.WhitePhase ? _activeButtonStyle : _buttonStyle,
                GUILayout.Height(36f)))
            {
                CationImpactFrameOverlay.SetPreviewMode(ImpactFramePreviewMode.WhitePhase, live);
                _statusMessage = "正在显示【阶段3：黑空亮海反相帧 + 纯白针状集中线】。";
            }

            GUILayout.Space(10f);
            GUILayout.Label(string.Format("冲击帧总时长实时调节：{0} ms（关联起爆/光束/音频自动顺延）", Mathf.RoundToInt(curMs)), _sectionStyle);
            CationImpactFrameOverlay.ConfiguredDuration = Mathf.Clamp(
                GUILayout.HorizontalSlider(CationImpactFrameOverlay.ConfiguredDuration, 0.08f, 0.80f),
                0.08f, 0.80f);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("110ms", Mathf.Abs(curMs - 110f) < 6f ? _activeButtonStyle : _buttonStyle, GUILayout.Height(24f)))
            {
                CationImpactFrameOverlay.ConfiguredDuration = 0.11f;
            }
            if (GUILayout.Button("220ms", Mathf.Abs(curMs - 220f) < 6f ? _activeButtonStyle : _buttonStyle, GUILayout.Height(24f)))
            {
                CationImpactFrameOverlay.ConfiguredDuration = 0.22f;
            }
            if (GUILayout.Button("440ms", Mathf.Abs(curMs - 440f) < 6f ? _activeButtonStyle : _buttonStyle, GUILayout.Height(24f)))
            {
                CationImpactFrameOverlay.ConfiguredDuration = 0.44f;
            }
            if (GUILayout.Button("600ms", Mathf.Abs(curMs - 600f) < 6f ? _activeButtonStyle : _buttonStyle, GUILayout.Height(24f)))
            {
                CationImpactFrameOverlay.ConfiguredDuration = 0.60f;
            }
            GUILayout.EndHorizontal();

            GUILayout.Space(10f);
            GUILayout.Label("画面刷新方式", _sectionStyle);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("实时刷新（随视角动态更新）", live ? _activeButtonStyle : _buttonStyle, GUILayout.Height(28f)))
            {
                CationImpactFrameOverlay.SetLivePreview(true);
                _statusMessage = "已切换为实时动态刷新模式。";
            }
            if (GUILayout.Button("定格当前帧（静止检查细节）", !live ? _activeButtonStyle : _buttonStyle, GUILayout.Height(28f)))
            {
                CationImpactFrameOverlay.SetLivePreview(false);
                _statusMessage = "已切换为定格模式（点击下方可重新抓帧）。";
            }
            GUILayout.EndHorizontal();

            if (!live && mode != ImpactFramePreviewMode.None)
            {
                GUILayout.Space(4f);
                if (GUILayout.Button("重新截取当前画面", _buttonStyle, GUILayout.Height(26f)))
                {
                    CationImpactFrameOverlay.RecapturePreviewFrame();
                    _statusMessage = "已重新截取当前视角画面。";
                }
            }

            GUILayout.Space(12f);
            GUILayout.Label("完整 4 阶段演出测试 & 独立音效试听", _sectionStyle);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(string.Format("播放完整冲击帧 ({0}ms)", Mathf.RoundToInt(curMs)), _buttonStyle, GUILayout.Height(30f)))
            {
                Close();
                CationImpactFrameOverlay.Trigger(new Vector2(0.5f, 0.5f), CationImpactFrameOverlay.ConfiguredDuration);
            }
            if (GUILayout.Button("冲击帧 + EVA十字光柱爆炸", _dangerButtonStyle, GUILayout.Height(30f)))
            {
                Close();
                CationImpactFrameOverlay.DebugTriggerImpactAndCrossExplosion();
            }
            if (GUILayout.Button("单独测试 EVA十字爆炸", _dangerButtonStyle, GUILayout.Height(30f)))
            {
                Close();
                CationImpactFrameOverlay.DebugTriggerCrossExplosionOnly();
            }
            GUILayout.EndHorizontal();

            GUILayout.Space(4f);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("试听：发射音效", _buttonStyle, GUILayout.Height(26f)))
            {
                CationImpactFrameOverlay.PlayFireSfx();
                _statusMessage = "正在试听【阳离子炮发射音效 (cation_fire.wav)】。";
            }
            if (GUILayout.Button("试听：抽真空撕裂", _buttonStyle, GUILayout.Height(26f)))
            {
                CationImpactFrameOverlay.DebugPlayTearSfx();
                _statusMessage = "正在试听【冲击帧介质击穿撕裂音效 (cation_impact_tear.wav)】。";
            }
            if (GUILayout.Button("试听：大爆炸", _buttonStyle, GUILayout.Height(26f)))
            {
                CationImpactFrameOverlay.DebugPlayBoomSfx();
                _statusMessage = "正在试听【EVA 十字光柱大爆炸音效 (cation_explosion.wav)】。";
            }
            GUILayout.EndHorizontal();
        }

        private static string GetPreviewModeLabel(ImpactFramePreviewMode mode)
        {
            switch (mode)
            {
                case ImpactFramePreviewMode.WhiteFlashPhase:
                    return "阶段1：白闪 + 黑十字裂痕";
                case ImpactFramePreviewMode.BlackPhase:
                    return "阶段2：黑帧（黑底白线 + 集中线）";
                case ImpactFramePreviewMode.WhitePhase:
                    return "阶段3：白帧（白底黑线 + RGB色差）";
                default:
                    return "未开启（正常画面）";
            }
        }

        private PlayerInventory GetLocalInventory()
        {
            Network_Player localPlayer = ComponentManager<Network_Player>.Value;
            if (localPlayer == null || localPlayer.Inventory == null)
            {
                _statusMessage = "无法发放物品：当前不在游戏存档中或玩家背包未就绪。";
                return null;
            }
            CustomItemRegistry.EnsureRegistered();
            return localPlayer.Inventory;
        }

        private void GiveSingleItem(string uniqueName, string displayLabel, int amount, bool isWindTurbineSpecial)
        {
            PlayerInventory inv = GetLocalInventory();
            if (inv == null)
            {
                return;
            }

            if (isWindTurbineSpecial)
            {
                TryAddWindTurbine(inv, amount);
            }
            else
            {
                Item_Base item = ItemManager.GetItemByName(uniqueName);
                if (item != null)
                {
                    inv.AddItem(item.UniqueName, amount);
                }
                else
                {
                    inv.AddItem(uniqueName, amount);
                }
            }

            _statusMessage = string.Format("已发放：{0} × {1}（背包满将掉落在脚下）", displayLabel, amount);
        }

        private void GiveFullSurvivalKit()
        {
            PlayerInventory inv = GetLocalInventory();
            if (inv == null) return;

            TryAddWindTurbine(inv, 2);
            inv.AddItem(PluginInfo.ItemNamePrototypeGenerator, 2);
            inv.AddItem(PluginInfo.ItemNamePowerCable, 20);
            inv.AddItem(PluginInfo.ItemNameCableConnector, 10);
            inv.AddItem(PluginInfo.ItemNameBatteryBank, 2);
            inv.AddItem(PluginInfo.ItemNameIndustrialLamp, 2);
            inv.AddItem(PluginInfo.ItemNameElectricEngine, 1);
            inv.AddItem(PluginInfo.ItemNameToolChargingStation, 1);
            inv.AddItem(PluginInfo.ItemNameOreCrusher, 1);
            inv.AddItem(PluginInfo.ItemNameOreWasher, 1);
            inv.AddItem(PluginInfo.ItemNameChemicalElectrolyzer, 1);
            inv.AddItem(PluginInfo.ItemNameElectricArcFurnace, 1);
            inv.AddItem(PluginInfo.ItemNamePhasedArrayRadar, 1);
            inv.AddItem(PluginInfo.ItemNameCationCannon, 1);

            inv.AddItem(PluginInfo.ItemNameWrench, 1);
            inv.AddItem(PluginInfo.ItemNameMultimeter, 1);
            inv.AddItem(PluginInfo.ItemNameElectricKnife, 1);
            inv.AddItem(PluginInfo.ItemNameElectricBow, 1);
            inv.AddItem(PluginInfo.ItemNameElectricAxe, 1);
            inv.AddItem(PluginInfo.ItemNameElectricShovel, 1);
            TryAddVanillaItem(inv, "Hammer", 1);
            TryAddVanillaItem(inv, "Arrow_Metal", 30);

            AddCommonMaterials(inv);
            _statusMessage = "已发放【生存测试全套】物品与建筑。";
            RaftGameFacade.ShowToast(IndustrialRaft.Utils.LocalizationStore.T("hud.debug.kit_survival_toast"), 2);
        }

        private void GiveCannonRadarKit()
        {
            PlayerInventory inv = GetLocalInventory();
            if (inv == null) return;

            inv.AddItem(PluginInfo.ItemNamePhasedArrayRadar, 1);
            inv.AddItem(PluginInfo.ItemNameCationCannon, 1);
            inv.AddItem(PluginInfo.ItemNamePrototypeGenerator, 2);
            inv.AddItem(PluginInfo.ItemNameBatteryBank, 2);
            inv.AddItem(PluginInfo.ItemNamePowerCable, 20);
            inv.AddItem(PluginInfo.ItemNameCableConnector, 10);
            inv.AddItem(PluginInfo.ItemNameWrench, 1);
            TryAddVanillaItem(inv, "BioFuel", 6);
            _statusMessage = "已发放【阳离子炮 + 相控阵雷达】完整供电套装。";
            RaftGameFacade.ShowToast(IndustrialRaft.Utils.LocalizationStore.T("hud.debug.kit_cannon_toast"), 2);
        }

        private void GiveElectricToolsKit()
        {
            PlayerInventory inv = GetLocalInventory();
            if (inv == null) return;

            inv.AddItem(PluginInfo.ItemNameWrench, 1);
            inv.AddItem(PluginInfo.ItemNameMultimeter, 1);
            inv.AddItem(PluginInfo.ItemNameElectricKnife, 1);
            inv.AddItem(PluginInfo.ItemNameElectricBow, 1);
            inv.AddItem(PluginInfo.ItemNameElectricAxe, 1);
            inv.AddItem(PluginInfo.ItemNameElectricShovel, 1);
            inv.AddItem(PluginInfo.ItemNameToolChargingStation, 1);
            TryAddVanillaItem(inv, "Arrow_Metal", 30);
            _statusMessage = "已发放【全套电动工具 + 充电站】。";
        }

        private void GiveMaterialsKit()
        {
            PlayerInventory inv = GetLocalInventory();
            if (inv == null) return;

            AddCommonMaterials(inv);
            _statusMessage = "已发放【常用建造与矿石材料】。";
        }

        private static void AddCommonMaterials(PlayerInventory inv)
        {
            TryAddVanillaItem(inv, "Plank", 60);
            TryAddVanillaItem(inv, "Plastic", 60);
            TryAddVanillaItem(inv, "Thatch", 40);
            TryAddVanillaItem(inv, "Scrap", 40);
            TryAddVanillaItem(inv, "MetalIngot", 30);
            TryAddVanillaItem(inv, "CopperIngot", 30);
            TryAddVanillaItem(inv, "MetalOre", 10);
            TryAddVanillaItem(inv, "CopperOre", 10);
            TryAddVanillaItem(inv, "TitaniumOre", 10);
            TryAddVanillaItem(inv, "Bolt", 20);
            TryAddVanillaItem(inv, "Glass", 20);
            TryAddVanillaItem(inv, "CircuitBoard", 10);
            TryAddVanillaItem(inv, "Battery", 4);
            TryAddVanillaItem(inv, "BioFuel", 6);
        }

        private static void TryAddVanillaItem(PlayerInventory inv, string uniqueName, int amount)
        {
            if (inv == null || string.IsNullOrEmpty(uniqueName) || amount <= 0)
            {
                return;
            }
            Item_Base item = ItemManager.GetItemByName(uniqueName);
            if (item != null)
            {
                inv.AddItem(item.UniqueName, amount);
            }
        }

        private static void TryAddWindTurbine(PlayerInventory inv, int amount)
        {
            if (inv == null || amount <= 0)
            {
                return;
            }
            List<Item_Base> all = ItemManager.GetAllItems();
            if (all != null)
            {
                for (int i = 0; i < all.Count; i++)
                {
                    Item_Base item = all[i];
                    if (item == null) continue;
                    if (item.settings_buildable != null && item.settings_buildable.HasBuildablePrefabs)
                    {
                        Block prefab = item.settings_buildable.GetBlockPrefab(DPS.Floor);
                        if (prefab == null) prefab = item.settings_buildable.GetBlockPrefab(0);
                        if (prefab != null && prefab.GetComponentInChildren<WindTurbine>(true) != null)
                        {
                            inv.AddItem(item.UniqueName, amount);
                            return;
                        }
                    }
                    if (!string.IsNullOrEmpty(item.UniqueName)
                        && item.UniqueName.IndexOf("WindTurbine", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        inv.AddItem(item.UniqueName, amount);
                        return;
                    }
                }
            }
        }
    }
}
