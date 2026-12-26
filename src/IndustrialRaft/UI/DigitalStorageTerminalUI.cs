using System;
using System.Collections.Generic;
using IndustrialRaft.Compat;
using IndustrialRaft.Core;
using IndustrialRaft.Machines.DigitalStorage;
using IndustrialRaft.Systems.DigitalStorage;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.UI
{
    /// <summary>
    /// 数字存储网络 2D IMGUI 终端界面（仅客户端挂载）：
    /// - 响应 DigitalStorageNetworkManager.OnOpenTerminalRequested（右键/按 E 交互主机或总线）；
    /// - 背包携带无线存储终端时，按可配置快捷键（默认 G）呼出；
    /// - 支持中文搜索、排序、快捷存取、左键取/存 1、右键取/存半组、Shift/Ctrl+点击整组存取。
    /// </summary>
    public sealed class DigitalStorageTerminalUI : MonoBehaviour
    {
        private enum SortMode
        {
            Count = 0,
            Name = 1,
            ItemId = 2
        }

        private struct PendingWithdraw
        {
            public bool Active;
            public StorageItemKey Key;
            public int Count;
        }

        private struct PendingDeposit
        {
            public bool Active;
            public Slot SourceSlot;
            public int Count;
        }

        private struct CachedItemMeta
        {
            public Item_Base Item;
            public string DisplayName;
            public string SearchKey;
            public int StackSize;
            public Sprite Sprite;
        }

        public static DigitalStorageTerminalUI Instance { get; private set; }
        public bool IsOpen { get { return _isOpen; } }

        private const float BaseWidth = 920f;
        private const float BaseHeight = 620f;
        private const float ToastDuration = 2.6f;
        private const float RangeCheckInterval = 0.35f;
        private const float RefreshCooldown = 0.12f;

        private bool _isOpen;
        private bool _openedWirelessly;
        private bool _outOfRange;
        private float _lastDistanceM;
        private float _lastMaxRangeM;
        private float _rangeCheckTimer;

        private IMeNetworkNode _anchorNode;

        private bool _dirty = true;
        private float _refreshTimer;
        private bool _eventsSubscribed;

        private string _searchText = string.Empty;
        private string _lastAppliedSearch = string.Empty;
        private SortMode _sortMode = SortMode.Count;

        private string _statusLocKey = string.Empty;
        private bool _isAnchorOnline;
        private int _totalItems;
        private int _totalCapacity;
        private int _usedTypes;
        private int _totalTypeCapacity;
        private int _onlineDriveCount;
        private int _totalDriveCount;
        private int _onlineBusCount;
        private float _networkPowerW;

        private readonly List<StorageItemEntry> _rawEntries = new List<StorageItemEntry>(128);
        private readonly List<StorageItemEntry> _filteredEntries = new List<StorageItemEntry>(128);
        private readonly List<Slot> _hotbarSlots = new List<Slot>(16);
        private readonly List<Slot> _backpackSlots = new List<Slot>(48);
        private readonly Dictionary<int, CachedItemMeta> _itemCache = new Dictionary<int, CachedItemMeta>(128);

        private Vector2 _storageScroll;
        private Vector2 _inventoryScroll;

        private string _toastText = string.Empty;
        private Color _toastColor = Color.white;
        private float _toastTimer;

        private Rect _windowRect;
        private bool _windowInitialized;
        private bool _focusClearedOnOpen;

        private bool _stylesBuilt;
        private Texture2D _windowBgTex;
        private Texture2D _headerBgTex;
        private Texture2D _paneBgTex;
        private Texture2D _tileBgTex;
        private Texture2D _tileHoverTex;
        private Texture2D _tileDisabledTex;
        private Texture2D _barBgTex;
        private Texture2D _barFillTex;
        private Texture2D _barWarnTex;
        private Texture2D _barDangerTex;
        private Texture2D _btnNormalTex;
        private Texture2D _btnHoverTex;
        private Texture2D _btnAccentTex;
        private Texture2D _btnCloseTex;
        private Texture2D _badgeOnlineTex;
        private Texture2D _badgeOfflineTex;
        private Texture2D _badgeWarnTex;
        private Texture2D _inputBgTex;
        private Texture2D _toastBgTex;
        private Texture2D _metaBadgeTex;

        private GUIStyle _windowStyle;
        private GUIStyle _titleStyle;
        private GUIStyle _sectionStyle;
        private GUIStyle _summaryStyle;
        private GUIStyle _labelStyle;
        private GUIStyle _dimLabelStyle;
        private GUIStyle _smallCenterStyle;
        private GUIStyle _qtyBadgeStyle;
        private GUIStyle _buttonStyle;
        private GUIStyle _accentButtonStyle;
        private GUIStyle _closeButtonStyle;
        private GUIStyle _textFieldStyle;
        private GUIStyle _badgeStyle;
        private GUIStyle _toastStyle;

        private PendingWithdraw _pendingWithdraw;
        private PendingDeposit _pendingDeposit;
        private bool _pendingDepositMatching;
        private bool _pendingDepositAll;

        private void Awake()
        {
            Instance = this;
            SubscribeEvents();
        }

        private void OnEnable()
        {
            SubscribeEvents();
        }

        private void OnDisable()
        {
            UnsubscribeEvents();
            if (_isOpen)
            {
                Close();
            }
        }

        private void OnDestroy()
        {
            UnsubscribeEvents();
            if (Instance == this)
            {
                Instance = null;
            }
            if (_isOpen)
            {
                Close();
            }
            DestroyTextures();
        }

        private void SubscribeEvents()
        {
            if (_eventsSubscribed)
            {
                return;
            }
            DigitalStorageNetworkManager.OnOpenTerminalRequested += HandleOpenTerminalRequested;
            DigitalStorageNetworkManager.OnAnyNetworkStateChanged += HandleNetworkStateChanged;
            _eventsSubscribed = true;
        }

        private void UnsubscribeEvents()
        {
            if (!_eventsSubscribed)
            {
                return;
            }
            DigitalStorageNetworkManager.OnOpenTerminalRequested -= HandleOpenTerminalRequested;
            DigitalStorageNetworkManager.OnAnyNetworkStateChanged -= HandleNetworkStateChanged;
            _eventsSubscribed = false;
        }

        private void HandleOpenTerminalRequested(IMeNetworkNode anchor)
        {
            Open(anchor, false);
        }

        private void HandleNetworkStateChanged()
        {
            _dirty = true;
        }

        public void Open(IMeNetworkNode anchor, bool openedWirelessly)
        {
            _anchorNode = anchor;
            _openedWirelessly = openedWirelessly;
            _outOfRange = false;
            _rangeCheckTimer = 0f;
            _dirty = true;
            _refreshTimer = 0f;
            _focusClearedOnOpen = false;
            ClearPendingActions();

            if (_openedWirelessly)
            {
                Network_Player localPlayer = RaftGameFacade.LocalPlayer;
                if (localPlayer != null)
                {
                    IMeNetworkNode bestAp;
                    float distM;
                    float maxRangeM;
                    string failKey;
                    if (DigitalStorageNetworkManager.FindBestAccessibleWirelessAp(
                        localPlayer.transform.position,
                        out bestAp,
                        out distM,
                        out maxRangeM,
                        out failKey))
                    {
                        _anchorNode = bestAp;
                        _lastDistanceM = distM;
                        _lastMaxRangeM = maxRangeM;
                    }
                    else
                    {
                        _outOfRange = true;
                    }
                }
            }
            else
            {
                _lastMaxRangeM = 0f;
                _lastDistanceM = 0f;
            }

            if (!_isOpen)
            {
                _isOpen = true;
                RecalculateWindowRect();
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

            RefreshSnapshot();
        }

        public void Close()
        {
            if (!_isOpen)
            {
                return;
            }

            _isOpen = false;
            _anchorNode = null;
            _openedWirelessly = false;
            _outOfRange = false;
            ClearPendingActions();

            bool debugOpen = DebugPanelUI.Instance != null && DebugPanelUI.Instance.IsOpen;
            if (!RaftGameFacade.IsAnyMenuOpen && !debugOpen)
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

        public void ShowFeedbackToast(string locKey, bool isError)
        {
            if (string.IsNullOrEmpty(locKey))
            {
                return;
            }
            string text = LocalizationStore.Get(locKey, locKey);
            _toastText = text;
            _toastColor = isError ? new Color(1f, 0.48f, 0.42f, 1f) : new Color(0.45f, 0.96f, 0.68f, 1f);
            _toastTimer = ToastDuration;
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;
            if (_toastTimer > 0f)
            {
                _toastTimer -= dt;
                if (_toastTimer <= 0f)
                {
                    _toastTimer = 0f;
                    _toastText = string.Empty;
                }
            }

            if (!_isOpen)
            {
                UpdateClosedHotkey();
                return;
            }

            if (Input.GetKeyDown(KeyCode.Escape))
            {
                Close();
                return;
            }

            if (RaftGameFacade.InMenuScene || RaftGameFacade.IsAnyMenuOpen)
            {
                Close();
                return;
            }

            if (!DigitalStorageNetworkManager.IsNodeAlive(_anchorNode) && !_openedWirelessly)
            {
                _isAnchorOnline = false;
                _statusLocKey = "ui.me.status.offline";
            }

            if (_openedWirelessly)
            {
                _rangeCheckTimer += dt;
                if (_rangeCheckTimer >= RangeCheckInterval)
                {
                    _rangeCheckTimer = 0f;
                    VerifyWirelessRange();
                }
            }

            if (_refreshTimer > 0f)
            {
                _refreshTimer -= dt;
            }

            if (_dirty && _refreshTimer <= 0f)
            {
                RefreshSnapshot();
                _refreshTimer = RefreshCooldown;
            }
        }

        private void UpdateClosedHotkey()
        {
            if (RaftGameFacade.InMenuScene || RaftGameFacade.IsGameLoading || RaftGameFacade.IsAnyMenuOpen)
            {
                return;
            }
            if (DebugPanelUI.Instance != null && DebugPanelUI.Instance.IsOpen)
            {
                return;
            }

            KeyCode hotkey = IndustrialRaftPlugin.GetWirelessStorageHotkey();
            if (hotkey == KeyCode.None || !Input.GetKeyDown(hotkey))
            {
                return;
            }

            try
            {
                if (GUIUtility.keyboardControl != 0)
                {
                    return;
                }
            }
            catch
            {
            }

            Network_Player localPlayer = RaftGameFacade.LocalPlayer;
            if (localPlayer == null || !HasWirelessTerminalInInventory(localPlayer))
            {
                return;
            }

            IMeNetworkNode ap;
            float distM;
            float maxRangeM;
            string failKey;
            if (DigitalStorageNetworkManager.FindBestAccessibleWirelessAp(
                localPlayer.transform.position,
                out ap,
                out distM,
                out maxRangeM,
                out failKey))
            {
                Open(ap, true);
            }
            else
            {
                string msgKey = string.IsNullOrEmpty(failKey) ? "me.toast.no_wireless_ap" : failKey;
                RaftGameFacade.ShowToast(LocalizationStore.Get(msgKey, msgKey), 2, localPlayer);
            }
        }

        private void VerifyWirelessRange()
        {
            Network_Player localPlayer = RaftGameFacade.LocalPlayer;
            if (localPlayer == null)
            {
                _outOfRange = true;
                return;
            }

            IMeNetworkNode bestAp;
            float distM;
            float maxRangeM;
            string failKey;
            if (DigitalStorageNetworkManager.FindBestAccessibleWirelessAp(
                localPlayer.transform.position,
                out bestAp,
                out distM,
                out maxRangeM,
                out failKey))
            {
                bool anchorChanged = !ReferenceEquals(bestAp, _anchorNode);
                _anchorNode = bestAp;
                _lastDistanceM = distM;
                _lastMaxRangeM = maxRangeM;
                if (_outOfRange || anchorChanged)
                {
                    _outOfRange = false;
                    _dirty = true;
                }
            }
            else
            {
                _outOfRange = true;
                _isAnchorOnline = false;
                _statusLocKey = string.IsNullOrEmpty(failKey) ? "me.toast.no_wireless_ap" : failKey;
            }
        }

        private static bool HasWirelessTerminalInInventory(Network_Player player)
        {
            if (player == null || player.Inventory == null || player.Inventory.allSlots == null)
            {
                return false;
            }
            List<Slot> slots = player.Inventory.allSlots;
            for (int i = 0; i < slots.Count; i++)
            {
                Slot s = slots[i];
                if (s == null || !s.active || s.IsEmpty || s.itemInstance == null || !s.itemInstance.Valid)
                {
                    continue;
                }
                if (s.itemInstance.UniqueIndex == PluginInfo.ItemIndexWirelessStorageTerminal)
                {
                    return true;
                }
            }
            return false;
        }

        private void RefreshSnapshot()
        {
            _dirty = false;

            if (_outOfRange)
            {
                _isAnchorOnline = false;
                _statusLocKey = "ui.me.status.out_of_range";
                return;
            }

            if (!DigitalStorageNetworkManager.IsNodeAlive(_anchorNode))
            {
                _isAnchorOnline = false;
                _statusLocKey = "ui.me.status.offline";
                _rawEntries.Clear();
                _filteredEntries.Clear();
                _totalItems = 0;
                _totalCapacity = 0;
                _usedTypes = 0;
                _totalTypeCapacity = 0;
                _onlineDriveCount = 0;
                _totalDriveCount = 0;
                _onlineBusCount = 0;
                _networkPowerW = 0f;
                return;
            }

            string statusKey;
            _isAnchorOnline = DigitalStorageNetworkManager.IsAnchorOnline(_anchorNode, out statusKey);
            _statusLocKey = string.IsNullOrEmpty(statusKey)
                ? (_isAnchorOnline ? "ui.me.status.online" : "ui.me.status.offline")
                : statusKey;

            _rawEntries.Clear();
            DigitalStorageNetworkManager.GetNetworkSnapshot(
                _anchorNode,
                _rawEntries,
                out _totalItems,
                out _totalCapacity,
                out _usedTypes,
                out _totalTypeCapacity,
                out _onlineDriveCount,
                out _totalDriveCount,
                out _onlineBusCount,
                out _networkPowerW);

            if (_isAnchorOnline && _totalCapacity <= 0)
            {
                _statusLocKey = "ui.me.status.no_disks";
            }

            RebuildFilteredEntries();
        }

        private void RebuildFilteredEntries()
        {
            _filteredEntries.Clear();
            _lastAppliedSearch = _searchText != null ? _searchText.Trim() : string.Empty;
            string query = _lastAppliedSearch;
            bool hasQuery = query.Length > 0;

            for (int i = 0; i < _rawEntries.Count; i++)
            {
                StorageItemEntry entry = _rawEntries[i];
                if (entry.Count <= 0)
                {
                    continue;
                }
                if (hasQuery)
                {
                    CachedItemMeta meta = GetCachedItemMeta(entry.Key.ItemIndex);
                    if (meta.SearchKey.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0)
                    {
                        continue;
                    }
                }
                _filteredEntries.Add(entry);
            }

            _filteredEntries.Sort(CompareEntries);
        }

        private int CompareEntries(StorageItemEntry a, StorageItemEntry b)
        {
            if (_sortMode == SortMode.Count)
            {
                int cmp = b.Count.CompareTo(a.Count);
                if (cmp != 0)
                {
                    return cmp;
                }
                string nameA = GetCachedItemMeta(a.Key.ItemIndex).DisplayName;
                string nameB = GetCachedItemMeta(b.Key.ItemIndex).DisplayName;
                return string.Compare(nameA, nameB, StringComparison.OrdinalIgnoreCase);
            }
            if (_sortMode == SortMode.Name)
            {
                string nameA = GetCachedItemMeta(a.Key.ItemIndex).DisplayName;
                string nameB = GetCachedItemMeta(b.Key.ItemIndex).DisplayName;
                int cmp = string.Compare(nameA, nameB, StringComparison.OrdinalIgnoreCase);
                if (cmp != 0)
                {
                    return cmp;
                }
                return b.Count.CompareTo(a.Count);
            }
            int idCmp = a.Key.ItemIndex.CompareTo(b.Key.ItemIndex);
            if (idCmp != 0)
            {
                return idCmp;
            }
            return b.Count.CompareTo(a.Count);
        }

        private CachedItemMeta GetCachedItemMeta(int itemIndex)
        {
            CachedItemMeta meta;
            if (_itemCache.TryGetValue(itemIndex, out meta))
            {
                return meta;
            }

            Item_Base item = ItemManager.GetItemByIndex(itemIndex);
            string displayName = item != null ? RaftGameFacade.GetItemDisplayName(item) : string.Empty;
            if (string.IsNullOrEmpty(displayName))
            {
                displayName = "#" + itemIndex.ToString();
            }
            string uniqueName = item != null && !string.IsNullOrEmpty(item.UniqueName) ? item.UniqueName : string.Empty;
            int stackSize = (item != null && item.settings_Inventory != null && item.settings_Inventory.Stackable && item.settings_Inventory.StackSize > 0)
                ? item.settings_Inventory.StackSize
                : 1;
            Sprite sprite = (item != null && item.settings_Inventory != null) ? item.settings_Inventory.Sprite : null;

            meta = new CachedItemMeta();
            meta.Item = item;
            meta.DisplayName = displayName;
            meta.SearchKey = uniqueName.Length > 0 ? (displayName + " " + uniqueName) : displayName;
            meta.StackSize = stackSize;
            meta.Sprite = sprite;

            _itemCache[itemIndex] = meta;
            return meta;
        }

        private void RecalculateWindowRect()
        {
            float w = Mathf.Min(BaseWidth, Mathf.Max(640f, Screen.width - 36f));
            float h = Mathf.Min(BaseHeight, Mathf.Max(420f, Screen.height - 36f));
            _windowRect = new Rect(
                Mathf.Round((Screen.width - w) * 0.5f),
                Mathf.Round((Screen.height - h) * 0.5f),
                w,
                h);
            _windowInitialized = true;
        }

        private void OnGUI()
        {
            if (!_isOpen)
            {
                return;
            }

            EnsureStyles();

            if (!_windowInitialized || _windowRect.width > Screen.width - 12f || _windowRect.height > Screen.height - 12f)
            {
                RecalculateWindowRect();
            }

            if (!_focusClearedOnOpen && Event.current.type == EventType.Repaint)
            {
                GUI.FocusControl(null);
                _focusClearedOnOpen = true;
            }

            Color prevColor = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, 0.42f);
            GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture);
            GUI.color = prevColor;

            // Note: GUI.Window defers invoking DrawWindow until after OnGUI returns (EndWindows),
            // so pending actions MUST be consumed inside DrawWindow rather than cleared/run here.
            _windowRect = GUI.Window(290591, _windowRect, DrawWindow, string.Empty, _windowStyle);
        }

        private void ClearPendingActions()
        {
            _pendingWithdraw.Active = false;
            _pendingDeposit.Active = false;
            _pendingDeposit.SourceSlot = null;
            _pendingDepositMatching = false;
            _pendingDepositAll = false;
        }

        private void ExecutePendingActions()
        {
            Network_Player localPlayer = RaftGameFacade.LocalPlayer;
            if (localPlayer == null)
            {
                ClearPendingActions();
                return;
            }

            if (_pendingWithdraw.Active)
            {
                PendingWithdraw req = _pendingWithdraw;
                _pendingWithdraw.Active = false;
                if (_outOfRange)
                {
                    ShowFeedbackToast("me.toast.out_of_range", true);
                    return;
                }
                string feedbackKey;
                bool ok = DigitalStorageNetworkManager.TryWithdrawToPlayer(
                    localPlayer,
                    _anchorNode,
                    req.Key,
                    req.Count,
                    out feedbackKey);
                if (!string.IsNullOrEmpty(feedbackKey))
                {
                    ShowFeedbackToast(feedbackKey, !ok);
                }
                _dirty = true;
                RefreshSnapshot();
                return;
            }

            if (_pendingDeposit.Active)
            {
                PendingDeposit req = _pendingDeposit;
                _pendingDeposit.Active = false;
                _pendingDeposit.SourceSlot = null;
                if (_outOfRange)
                {
                    ShowFeedbackToast("me.toast.out_of_range", true);
                    return;
                }
                string feedbackKey;
                bool ok = DigitalStorageNetworkManager.TryDepositFromPlayer(
                    localPlayer,
                    _anchorNode,
                    req.SourceSlot,
                    req.Count,
                    out feedbackKey);
                if (!string.IsNullOrEmpty(feedbackKey))
                {
                    ShowFeedbackToast(feedbackKey, !ok);
                }
                _dirty = true;
                RefreshSnapshot();
                return;
            }

            if (_pendingDepositMatching)
            {
                _pendingDepositMatching = false;
                if (_outOfRange)
                {
                    ShowFeedbackToast("me.toast.out_of_range", true);
                    return;
                }
                if (_totalCapacity <= 0)
                {
                    ShowFeedbackToast("ui.me.status.no_disks", true);
                    return;
                }
                int moved = DigitalStorageNetworkManager.DepositMatchingFromPlayer(localPlayer, _anchorNode);
                _dirty = true;
                RefreshSnapshot();
                if (moved <= 0 && _totalCapacity > 0 && _totalItems >= _totalCapacity)
                {
                    ShowFeedbackToast("me.toast.no_space", true);
                }
                return;
            }

            if (_pendingDepositAll)
            {
                _pendingDepositAll = false;
                if (_outOfRange)
                {
                    ShowFeedbackToast("me.toast.out_of_range", true);
                    return;
                }
                if (_totalCapacity <= 0)
                {
                    ShowFeedbackToast("ui.me.status.no_disks", true);
                    return;
                }
                int moved = DigitalStorageNetworkManager.DepositAllBackpackFromPlayer(localPlayer, _anchorNode);
                _dirty = true;
                RefreshSnapshot();
                if (moved <= 0 && _totalCapacity > 0 && _totalItems >= _totalCapacity)
                {
                    ShowFeedbackToast("me.toast.no_space", true);
                }
            }
        }

        private void DrawWindow(int id)
        {
            float w = _windowRect.width;
            float h = _windowRect.height;

            // 1. Header bar
            const float headerH = 66f;
            GUI.DrawTexture(new Rect(0f, 0f, w, headerH), _headerBgTex);
            DrawHeader(w, headerH);

            // 2. Toolbar
            const float toolbarY = headerH + 8f;
            const float toolbarH = 32f;
            DrawToolbar(12f, toolbarY, w - 24f, toolbarH);

            // 3. Footer height
            const float footerH = 34f;
            float contentY = toolbarY + toolbarH + 8f;
            float contentH = h - contentY - footerH - 8f;
            float contentW = w - 24f;
            float leftW = Mathf.Floor(contentW * 0.62f) - 5f;
            float rightX = 12f + leftW + 10f;
            float rightW = contentW - leftW - 10f;

            // 4. Left Pane: Digital Storage Grid
            DrawStoragePane(12f, contentY, leftW, contentH);

            // 5. Right Pane: Player Inventory
            DrawInventoryPane(rightX, contentY, rightW, contentH);

            // 6. Footer (Control hint + Toast)
            DrawFooter(12f, h - footerH - 2f, w - 24f, footerH);

            GUI.DragWindow(new Rect(0f, 0f, w - 92f, 34f));

            // Execute any queued deposit/withdraw/batch action after all window controls finish this event.
            ExecutePendingActions();
        }

        private void DrawHeader(float w, float h)
        {
            string title = LocalizationStore.Get("ui.me.title", "数字存储终端");
            GUI.Label(new Rect(14f, 8f, 220f, 26f), title, _titleStyle);

            // Status badge
            bool warnState = _isAnchorOnline && _totalCapacity <= 0;
            Texture2D badgeTex = _outOfRange || !_isAnchorOnline
                ? _badgeOfflineTex
                : (warnState ? _badgeWarnTex : _badgeOnlineTex);
            Color badgeTextColor = _outOfRange || !_isAnchorOnline
                ? new Color(1f, 0.56f, 0.50f, 1f)
                : (warnState ? new Color(1f, 0.84f, 0.36f, 1f) : new Color(0.42f, 0.98f, 0.68f, 1f));

            string statusText = LocalizationStore.Get(_statusLocKey, _isAnchorOnline ? "网络在线" : "网络离线");
            Rect badgeRect = new Rect(188f, 11f, 108f, 22f);
            GUI.DrawTexture(badgeRect, badgeTex);
            Color prev = _badgeStyle.normal.textColor;
            _badgeStyle.normal.textColor = badgeTextColor;
            GUI.Label(badgeRect, statusText, _badgeStyle);
            _badgeStyle.normal.textColor = prev;

            // Drive / Bus / Range summary on right of top line
            string shipPrefix = string.Empty;
            if (ShipContextCompat.IsMultiRaftBound)
            {
                int anchorShipId = DigitalStorageNetworkManager.IsNodeAlive(_anchorNode)
                    ? _anchorNode.ShipId
                    : ShipContextCompat.GetLocalPlayerShipId();
                shipPrefix = string.Format("船#{0}  |  ", anchorShipId);
            }
            string powerText = LocalizationStore.T("ui.me.summary.power", _networkPowerW);
            string infoLine = shipPrefix + string.Format("主机 {0}/{1}  |  {2}  |  {3}",
                _onlineDriveCount,
                _totalDriveCount,
                LocalizationStore.T("ui.me.summary.bus", _onlineBusCount),
                powerText);
            if (_openedWirelessly && _lastMaxRangeM > 0f)
            {
                infoLine += "  |  " + LocalizationStore.T("ui.me.summary.range", _lastMaxRangeM)
                    + string.Format(" ({0:0}m)", _lastDistanceM);
            }
            GUI.Label(new Rect(308f, 10f, w - 404f, 24f), infoLine, _summaryStyle);

            // Close button
            if (GUI.Button(new Rect(w - 84f, 10f, 70f, 26f), LocalizationStore.Get("ui.me.close", "关闭"), _closeButtonStyle))
            {
                Close();
            }

            // Capacity bar & Type summary (bottom row of header)
            float itemRatio = _totalCapacity > 0 ? Mathf.Clamp01((float)_totalItems / _totalCapacity) : 0f;
            float typeRatio = _totalTypeCapacity > 0 ? Mathf.Clamp01((float)_usedTypes / _totalTypeCapacity) : 0f;

            float barX = 14f;
            float barY = 41f;
            float barW = Mathf.Min(360f, w * 0.42f);
            DrawProgressBar(new Rect(barX, barY, barW, 14f), itemRatio);
            GUI.Label(
                new Rect(barX + 6f, barY - 2f, barW - 12f, 18f),
                LocalizationStore.T("ui.me.summary.capacity", _totalItems, _totalCapacity),
                _smallCenterStyle);

            float typeX = barX + barW + 14f;
            float typeBarW = Mathf.Min(210f, w * 0.25f);
            DrawProgressBar(new Rect(typeX, barY, typeBarW, 14f), typeRatio);
            GUI.Label(
                new Rect(typeX + 6f, barY - 2f, typeBarW - 12f, 18f),
                LocalizationStore.T("ui.me.summary.types", _usedTypes, _totalTypeCapacity),
                _smallCenterStyle);
        }

        private void DrawProgressBar(Rect rect, float ratio)
        {
            GUI.DrawTexture(rect, _barBgTex);
            if (ratio > 0.001f)
            {
                Texture2D fill = ratio >= 0.90f ? _barDangerTex : (ratio >= 0.70f ? _barWarnTex : _barFillTex);
                GUI.DrawTexture(new Rect(rect.x + 1f, rect.y + 1f, Mathf.Max(2f, (rect.width - 2f) * ratio), rect.height - 2f), fill);
            }
        }

        private void DrawToolbar(float x, float y, float w, float h)
        {
            // Search input
            float searchW = Mathf.Min(260f, w * 0.34f);
            GUI.DrawTexture(new Rect(x, y + 2f, searchW, h - 4f), _inputBgTex);
            string nextSearch = GUI.TextField(new Rect(x + 4f, y + 3f, searchW - 8f, h - 6f), _searchText ?? string.Empty, 48, _textFieldStyle);
            if (nextSearch != _searchText)
            {
                _searchText = nextSearch;
                RebuildFilteredEntries();
            }
            if (string.IsNullOrEmpty(_searchText))
            {
                GUI.Label(new Rect(x + 10f, y + 3f, searchW - 16f, h - 6f),
                    LocalizationStore.Get("ui.me.search_placeholder", "搜索物品名称..."), _dimLabelStyle);
            }

            float cursorX = x + searchW + 6f;

            // Clear search button
            if (GUI.Button(new Rect(cursorX, y + 2f, 52f, h - 4f), LocalizationStore.Get("ui.me.search_clear", "清空"), _buttonStyle))
            {
                _searchText = string.Empty;
                GUI.FocusControl(null);
                RebuildFilteredEntries();
            }
            cursorX += 58f;

            // Sort mode cycle button
            string sortKey = _sortMode == SortMode.Count
                ? "ui.me.sort.count"
                : (_sortMode == SortMode.Name ? "ui.me.sort.name" : "ui.me.sort.id");
            if (GUI.Button(new Rect(cursorX, y + 2f, 78f, h - 4f), LocalizationStore.Get(sortKey, "按数量"), _buttonStyle))
            {
                _sortMode = (SortMode)(((int)_sortMode + 1) % 3);
                RebuildFilteredEntries();
            }
            cursorX += 84f;

            // Refresh button
            if (GUI.Button(new Rect(cursorX, y + 2f, 54f, h - 4f), LocalizationStore.Get("ui.me.btn.refresh", "刷新"), _buttonStyle))
            {
                _dirty = true;
                RefreshSnapshot();
            }

            // Right-aligned quick deposit buttons
            float depAllW = 86f;
            float depMatchW = 82f;
            float depAllX = x + w - depAllW;
            float depMatchX = depAllX - depMatchW - 6f;

            bool prevEnabled = GUI.enabled;
            GUI.enabled = _isAnchorOnline && !_outOfRange;

            if (GUI.Button(new Rect(depMatchX, y + 2f, depMatchW, h - 4f), LocalizationStore.Get("ui.me.btn.deposit_stack", "存入"), _buttonStyle))
            {
                _pendingDepositMatching = true;
            }
            if (GUI.Button(new Rect(depAllX, y + 2f, depAllW, h - 4f), LocalizationStore.Get("ui.me.btn.deposit_all", "一键存入"), _accentButtonStyle))
            {
                _pendingDepositAll = true;
            }

            GUI.enabled = prevEnabled;
        }

        private void DrawStoragePane(float x, float y, float w, float h)
        {
            GUI.DrawTexture(new Rect(x, y, w, h), _paneBgTex);

            string sectionTitle = LocalizationStore.Get("ui.me.section.network", "网络物品")
                + string.Format(" ({0})", _filteredEntries.Count);
            GUI.Label(new Rect(x + 10f, y + 6f, w - 20f, 20f), sectionTitle, _sectionStyle);

            Rect viewRect = new Rect(x + 6f, y + 28f, w - 12f, h - 34f);

            if (_filteredEntries.Count == 0)
            {
                string emptyKey = _rawEntries.Count == 0 ? "ui.me.empty_network" : "ui.me.empty_search";
                GUI.Label(viewRect, LocalizationStore.Get(emptyKey, "存储网络为空"), _dimLabelStyle);
                return;
            }

            const float tileW = 82f;
            const float tileH = 88f;
            const float gap = 6f;
            float innerW = viewRect.width - 18f;
            int cols = Mathf.Max(1, Mathf.FloorToInt((innerW + gap) / (tileW + gap)));
            int rows = (_filteredEntries.Count + cols - 1) / cols;
            float contentH = Mathf.Max(viewRect.height, rows * (tileH + gap) + 4f);
            float actualTileW = Mathf.Floor((innerW - gap * (cols - 1)) / cols);

            bool mouseInViewport = new Rect(viewRect.x, viewRect.y, innerW, viewRect.height).Contains(Event.current.mousePosition);
            _storageScroll = GUI.BeginScrollView(viewRect, _storageScroll, new Rect(0f, 0f, innerW, contentH));

            Event ev = Event.current;
            Vector2 mousePos = ev.mousePosition;
            bool canInteract = _isAnchorOnline && !_outOfRange;

            for (int i = 0; i < _filteredEntries.Count; i++)
            {
                int col = i % cols;
                int row = i / cols;
                Rect tileRect = new Rect(col * (actualTileW + gap), row * (tileH + gap), actualTileW, tileH);

                // Simple vertical culling
                if (tileRect.yMax < _storageScroll.y - 10f || tileRect.y > _storageScroll.y + viewRect.height + 10f)
                {
                    continue;
                }

                StorageItemEntry entry = _filteredEntries[i];
                CachedItemMeta meta = GetCachedItemMeta(entry.Key.ItemIndex);
                bool hovered = canInteract && mouseInViewport && tileRect.Contains(mousePos);

                GUI.DrawTexture(tileRect, !canInteract ? _tileDisabledTex : (hovered ? _tileHoverTex : _tileBgTex));

                // Icon
                Rect iconRect = new Rect(tileRect.x + (tileRect.width - 42f) * 0.5f, tileRect.y + 8f, 42f, 42f);
                DrawSpriteIcon(iconRect, meta.Sprite);

                // Metadata badge (e.g. transgenic seed / disk data)
                if (entry.Key.HasMetadata)
                {
                    Rect metaRect = new Rect(tileRect.x + 4f, tileRect.y + 4f, 12f, 12f);
                    GUI.DrawTexture(metaRect, _metaBadgeTex);
                    GUI.Label(metaRect, "M", _smallCenterStyle);
                }

                // Quantity badge
                string qtyText = LocalizationStore.T("ui.me.qty_badge", FormatCompactCount(entry.Count));
                GUI.Label(new Rect(tileRect.x + 3f, tileRect.y + 38f, tileRect.width - 6f, 18f), qtyText, _qtyBadgeStyle);

                // Item name
                string shortName = TruncateLabel(meta.DisplayName, 7);
                GUI.Label(new Rect(tileRect.x + 2f, tileRect.y + 59f, tileRect.width - 4f, 24f), shortName, _smallCenterStyle);

                if (canInteract && mouseInViewport && ev.type == EventType.MouseDown && tileRect.Contains(mousePos) && (ev.button == 0 || ev.button == 1))
                {
                    int stackSize = meta.StackSize > 0 ? meta.StackSize : 1;
                    int reqCount;
                    if (ev.shift || ev.control)
                    {
                        reqCount = Mathf.Min(stackSize, entry.Count);
                    }
                    else if (ev.button == 1)
                    {
                        reqCount = Mathf.Max(1, Mathf.CeilToInt(Mathf.Min(stackSize, entry.Count) * 0.5f));
                    }
                    else
                    {
                        reqCount = 1;
                    }

                    _pendingWithdraw.Active = true;
                    _pendingWithdraw.Key = entry.Key;
                    _pendingWithdraw.Count = reqCount;
                    ev.Use();
                }
            }

            GUI.EndScrollView();
        }

        private void DrawInventoryPane(float x, float y, float w, float h)
        {
            GUI.DrawTexture(new Rect(x, y, w, h), _paneBgTex);

            GUI.Label(new Rect(x + 10f, y + 6f, w - 20f, 20f),
                LocalizationStore.Get("ui.me.section.inventory", "背包物品"), _sectionStyle);

            Rect viewRect = new Rect(x + 6f, y + 28f, w - 12f, h - 34f);

            Network_Player localPlayer = RaftGameFacade.LocalPlayer;
            if (localPlayer == null || localPlayer.Inventory == null || localPlayer.Inventory.allSlots == null)
            {
                return;
            }

            _hotbarSlots.Clear();
            _backpackSlots.Clear();

            List<Slot> allSlots = localPlayer.Inventory.allSlots;
            for (int i = 0; i < allSlots.Count; i++)
            {
                Slot s = allSlots[i];
                if (s == null || !s.active || s.IsEmpty || s.itemInstance == null || !s.itemInstance.Valid)
                {
                    continue;
                }
                if (s.slotType == SlotType.Equipment)
                {
                    continue;
                }
                if (s.slotType == SlotType.Hotbar)
                {
                    _hotbarSlots.Add(s);
                }
                else
                {
                    _backpackSlots.Add(s);
                }
            }

            const float rowH = 38f;
            const float gap = 3f;
            const float headerGap = 20f;
            float innerW = viewRect.width - 18f;
            float contentH = 0f;
            if (_hotbarSlots.Count > 0)
            {
                contentH += headerGap + _hotbarSlots.Count * (rowH + gap);
            }
            if (_backpackSlots.Count > 0)
            {
                contentH += headerGap + _backpackSlots.Count * (rowH + gap);
            }
            contentH = Mathf.Max(viewRect.height, contentH + 6f);

            bool mouseInViewport = new Rect(viewRect.x, viewRect.y, innerW, viewRect.height).Contains(Event.current.mousePosition);
            _inventoryScroll = GUI.BeginScrollView(viewRect, _inventoryScroll, new Rect(0f, 0f, innerW, contentH));

            float curY = 0f;
            if (_hotbarSlots.Count > 0)
            {
                GUI.Label(new Rect(4f, curY, innerW - 8f, 18f), "快捷栏", _dimLabelStyle);
                curY += headerGap;
                curY = DrawInventorySlotGroup(_hotbarSlots, curY, innerW, rowH, gap, mouseInViewport);
            }
            if (_backpackSlots.Count > 0)
            {
                GUI.Label(new Rect(4f, curY, innerW - 8f, 18f), "背包", _dimLabelStyle);
                curY += headerGap;
                DrawInventorySlotGroup(_backpackSlots, curY, innerW, rowH, gap, mouseInViewport);
            }

            GUI.EndScrollView();
        }

        private float DrawInventorySlotGroup(List<Slot> slots, float startY, float innerW, float rowH, float gap, bool mouseInViewport)
        {
            Event ev = Event.current;
            Vector2 mousePos = ev.mousePosition;
            bool networkReady = _isAnchorOnline && !_outOfRange;
            float curY = startY;

            for (int i = 0; i < slots.Count; i++)
            {
                Slot s = slots[i];
                ItemInstance inst = s.itemInstance;
                if (inst == null || !inst.Valid)
                {
                    continue;
                }

                Rect rowRect = new Rect(0f, curY, innerW, rowH);
                string rejectKey;
                bool canStore = DigitalStorageNetworkManager.CanStoreInventoryItem(inst, out rejectKey);
                bool enabled = networkReady && canStore;
                bool hovered = enabled && mouseInViewport && rowRect.Contains(mousePos);

                GUI.DrawTexture(rowRect, !enabled ? _tileDisabledTex : (hovered ? _tileHoverTex : _tileBgTex));

                CachedItemMeta meta = GetCachedItemMeta(inst.UniqueIndex);
                DrawSpriteIcon(new Rect(6f, curY + 5f, 28f, 28f), meta.Sprite);

                Color prevTextCol = _labelStyle.normal.textColor;
                if (!canStore)
                {
                    _labelStyle.normal.textColor = new Color(0.55f, 0.58f, 0.62f, 1f);
                }

                string nameText = meta.DisplayName;
                if (!string.IsNullOrEmpty(inst.exclusiveString))
                {
                    nameText = "[M] " + nameText;
                }
                GUI.Label(new Rect(40f, curY + 9f, innerW - 92f, 20f), TruncateLabel(nameText, 12), _labelStyle);
                _labelStyle.normal.textColor = prevTextCol;

                string countText = LocalizationStore.T("ui.me.qty_badge", inst.Amount);
                GUI.Label(new Rect(innerW - 56f, curY + 9f, 50f, 20f), countText, _qtyBadgeStyle);

                if (mouseInViewport && ev.type == EventType.MouseDown && rowRect.Contains(mousePos) && (ev.button == 0 || ev.button == 1))
                {
                    if (enabled)
                    {
                        int reqCount;
                        if (ev.shift || ev.control)
                        {
                            reqCount = inst.Amount;
                        }
                        else if (ev.button == 1)
                        {
                            reqCount = Mathf.Max(1, Mathf.CeilToInt(inst.Amount * 0.5f));
                        }
                        else
                        {
                            reqCount = 1;
                        }

                        _pendingDeposit.Active = true;
                        _pendingDeposit.SourceSlot = s;
                        _pendingDeposit.Count = reqCount;
                        ev.Use();
                    }
                    else if (!networkReady)
                    {
                        ShowFeedbackToast(_outOfRange ? "me.toast.out_of_range" : "me.toast.offline", true);
                        ev.Use();
                    }
                    else if (!canStore && !string.IsNullOrEmpty(rejectKey))
                    {
                        ShowFeedbackToast(rejectKey, true);
                        ev.Use();
                    }
                }

                curY += rowH + gap;
            }

            return curY;
        }

        private void DrawFooter(float x, float y, float w, float h)
        {
            string hint = LocalizationStore.Get("ui.me.hint.controls", "左键取1 | 右键取半组 | Shift+点击整组存取");
            GUI.Label(new Rect(x + 2f, y + 7f, w * 0.56f, 22f), hint, _dimLabelStyle);

            if (_toastTimer > 0f && !string.IsNullOrEmpty(_toastText))
            {
                Rect toastRect = new Rect(x + w * 0.56f, y + 4f, w * 0.44f, 26f);
                GUI.DrawTexture(toastRect, _toastBgTex);
                Color prev = _toastStyle.normal.textColor;
                _toastStyle.normal.textColor = _toastColor;
                GUI.Label(toastRect, _toastText, _toastStyle);
                _toastStyle.normal.textColor = prev;
            }
        }

        private static void DrawSpriteIcon(Rect rect, Sprite sprite)
        {
            if (sprite == null || sprite.texture == null)
            {
                return;
            }
            Texture2D tex = sprite.texture;
            if (tex.width <= 0 || tex.height <= 0)
            {
                return;
            }
            Rect tr = sprite.textureRect;
            Rect uv = new Rect(
                tr.x / tex.width,
                tr.y / tex.height,
                tr.width / tex.width,
                tr.height / tex.height);
            GUI.DrawTextureWithTexCoords(rect, tex, uv, true);
        }

        private static string FormatCompactCount(int count)
        {
            if (count >= 100000)
            {
                return (count / 1000).ToString() + "k";
            }
            if (count >= 10000)
            {
                return (count / 1000f).ToString("0.0") + "k";
            }
            return count.ToString();
        }

        private static string TruncateLabel(string text, int maxChars)
        {
            if (string.IsNullOrEmpty(text) || text.Length <= maxChars)
            {
                return text ?? string.Empty;
            }
            return text.Substring(0, maxChars - 1) + "…";
        }

        private static Texture2D MakeTex(Color col)
        {
            Texture2D tex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            tex.hideFlags = HideFlags.HideAndDontSave;
            tex.SetPixel(0, 0, col);
            tex.Apply();
            return tex;
        }

        private void EnsureStyles()
        {
            if (_stylesBuilt && _windowBgTex != null)
            {
                return;
            }

            _windowBgTex = MakeTex(new Color(0.06f, 0.08f, 0.11f, 0.96f));
            _headerBgTex = MakeTex(new Color(0.09f, 0.13f, 0.18f, 0.98f));
            _paneBgTex = MakeTex(new Color(0.08f, 0.11f, 0.14f, 0.94f));
            _tileBgTex = MakeTex(new Color(0.12f, 0.16f, 0.21f, 0.95f));
            _tileHoverTex = MakeTex(new Color(0.16f, 0.28f, 0.36f, 0.98f));
            _tileDisabledTex = MakeTex(new Color(0.10f, 0.11f, 0.13f, 0.65f));
            _barBgTex = MakeTex(new Color(0.04f, 0.06f, 0.08f, 0.95f));
            _barFillTex = MakeTex(new Color(0.12f, 0.72f, 0.86f, 0.92f));
            _barWarnTex = MakeTex(new Color(0.92f, 0.64f, 0.16f, 0.92f));
            _barDangerTex = MakeTex(new Color(0.90f, 0.24f, 0.20f, 0.92f));
            _btnNormalTex = MakeTex(new Color(0.16f, 0.22f, 0.28f, 0.96f));
            _btnHoverTex = MakeTex(new Color(0.22f, 0.32f, 0.40f, 0.98f));
            _btnAccentTex = MakeTex(new Color(0.10f, 0.46f, 0.56f, 0.96f));
            _btnCloseTex = MakeTex(new Color(0.52f, 0.16f, 0.16f, 0.96f));
            _badgeOnlineTex = MakeTex(new Color(0.08f, 0.28f, 0.20f, 0.95f));
            _badgeOfflineTex = MakeTex(new Color(0.32f, 0.10f, 0.10f, 0.95f));
            _badgeWarnTex = MakeTex(new Color(0.32f, 0.24f, 0.06f, 0.95f));
            _inputBgTex = MakeTex(new Color(0.04f, 0.06f, 0.09f, 0.98f));
            _toastBgTex = MakeTex(new Color(0.05f, 0.08f, 0.11f, 0.95f));
            _metaBadgeTex = MakeTex(new Color(0.56f, 0.26f, 0.78f, 0.95f));

            _windowStyle = new GUIStyle();
            _windowStyle.normal.background = _windowBgTex;
            _windowStyle.padding = new RectOffset(0, 0, 0, 0);

            _titleStyle = new GUIStyle(GUI.skin.label);
            _titleStyle.fontSize = 17;
            _titleStyle.fontStyle = FontStyle.Bold;
            _titleStyle.normal.textColor = new Color(0.54f, 0.90f, 0.98f, 1f);

            _sectionStyle = new GUIStyle(GUI.skin.label);
            _sectionStyle.fontSize = 13;
            _sectionStyle.fontStyle = FontStyle.Bold;
            _sectionStyle.normal.textColor = new Color(0.84f, 0.92f, 0.96f, 1f);

            _summaryStyle = new GUIStyle(GUI.skin.label);
            _summaryStyle.fontSize = 12;
            _summaryStyle.alignment = TextAnchor.MiddleRight;
            _summaryStyle.normal.textColor = new Color(0.74f, 0.84f, 0.90f, 1f);

            _labelStyle = new GUIStyle(GUI.skin.label);
            _labelStyle.fontSize = 12;
            _labelStyle.alignment = TextAnchor.MiddleLeft;
            _labelStyle.normal.textColor = new Color(0.90f, 0.94f, 0.96f, 1f);

            _dimLabelStyle = new GUIStyle(GUI.skin.label);
            _dimLabelStyle.fontSize = 11;
            _dimLabelStyle.alignment = TextAnchor.MiddleLeft;
            _dimLabelStyle.normal.textColor = new Color(0.56f, 0.66f, 0.72f, 1f);

            _smallCenterStyle = new GUIStyle(GUI.skin.label);
            _smallCenterStyle.fontSize = 11;
            _smallCenterStyle.alignment = TextAnchor.MiddleCenter;
            _smallCenterStyle.normal.textColor = new Color(0.92f, 0.96f, 0.98f, 1f);

            _qtyBadgeStyle = new GUIStyle(GUI.skin.label);
            _qtyBadgeStyle.fontSize = 11;
            _qtyBadgeStyle.fontStyle = FontStyle.Bold;
            _qtyBadgeStyle.alignment = TextAnchor.MiddleRight;
            _qtyBadgeStyle.normal.textColor = new Color(0.45f, 0.92f, 1f, 1f);

            _buttonStyle = new GUIStyle(GUI.skin.button);
            _buttonStyle.fontSize = 12;
            _buttonStyle.normal.background = _btnNormalTex;
            _buttonStyle.hover.background = _btnHoverTex;
            _buttonStyle.active.background = _btnAccentTex;
            _buttonStyle.normal.textColor = new Color(0.90f, 0.95f, 0.98f, 1f);
            _buttonStyle.hover.textColor = Color.white;
            _buttonStyle.border = new RectOffset(2, 2, 2, 2);

            _accentButtonStyle = new GUIStyle(_buttonStyle);
            _accentButtonStyle.fontStyle = FontStyle.Bold;
            _accentButtonStyle.normal.background = _btnAccentTex;
            _accentButtonStyle.normal.textColor = Color.white;

            _closeButtonStyle = new GUIStyle(_buttonStyle);
            _closeButtonStyle.fontStyle = FontStyle.Bold;
            _closeButtonStyle.normal.background = _btnCloseTex;
            _closeButtonStyle.hover.background = _barDangerTex;
            _closeButtonStyle.normal.textColor = Color.white;

            _textFieldStyle = new GUIStyle(GUI.skin.textField);
            _textFieldStyle.fontSize = 12;
            _textFieldStyle.alignment = TextAnchor.MiddleLeft;
            _textFieldStyle.normal.background = _inputBgTex;
            _textFieldStyle.focused.background = _inputBgTex;
            _textFieldStyle.normal.textColor = Color.white;
            _textFieldStyle.focused.textColor = Color.white;

            _badgeStyle = new GUIStyle(GUI.skin.label);
            _badgeStyle.fontSize = 11;
            _badgeStyle.fontStyle = FontStyle.Bold;
            _badgeStyle.alignment = TextAnchor.MiddleCenter;

            _toastStyle = new GUIStyle(GUI.skin.label);
            _toastStyle.fontSize = 12;
            _toastStyle.fontStyle = FontStyle.Bold;
            _toastStyle.alignment = TextAnchor.MiddleCenter;

            _stylesBuilt = true;
        }

        private void DestroyTextures()
        {
            DestroyTex(ref _windowBgTex);
            DestroyTex(ref _headerBgTex);
            DestroyTex(ref _paneBgTex);
            DestroyTex(ref _tileBgTex);
            DestroyTex(ref _tileHoverTex);
            DestroyTex(ref _tileDisabledTex);
            DestroyTex(ref _barBgTex);
            DestroyTex(ref _barFillTex);
            DestroyTex(ref _barWarnTex);
            DestroyTex(ref _barDangerTex);
            DestroyTex(ref _btnNormalTex);
            DestroyTex(ref _btnHoverTex);
            DestroyTex(ref _btnAccentTex);
            DestroyTex(ref _btnCloseTex);
            DestroyTex(ref _badgeOnlineTex);
            DestroyTex(ref _badgeOfflineTex);
            DestroyTex(ref _badgeWarnTex);
            DestroyTex(ref _inputBgTex);
            DestroyTex(ref _toastBgTex);
            DestroyTex(ref _metaBadgeTex);
            _stylesBuilt = false;
        }

        private static void DestroyTex(ref Texture2D tex)
        {
            if (tex != null)
            {
                Destroy(tex);
                tex = null;
            }
        }
    }
}
