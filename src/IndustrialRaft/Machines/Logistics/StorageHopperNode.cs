using System.Collections.Generic;
using IndustrialRaft.Compat;
using IndustrialRaft.Core;
using IndustrialRaft.Systems;
using IndustrialRaft.Systems.Logistics;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Machines
{
    public enum HopperZoneMode
    {
        Main = 0,
        Filter = 1
    }

    public sealed class HopperInteractZone : MonoBehaviour, IRaycastable
    {
        public StorageHopperNode ownerNode;
        public HopperZoneMode zoneMode = HopperZoneMode.Main;

        private StorageHopperNode ResolveOwner()
        {
            if (ownerNode == null)
            {
                ownerNode = GetComponentInParent<StorageHopperNode>();
            }
            return ownerNode;
        }

        public void OnRayEnter() { StorageHopperNode n = ResolveOwner(); if (n != null) n.HandleZoneRayEnter(zoneMode); }
        public void OnIsRayed() { StorageHopperNode n = ResolveOwner(); if (n != null) n.HandleZoneIsRayed(zoneMode); }
        public void OnRayExit() { StorageHopperNode n = ResolveOwner(); if (n != null) n.HandleZoneRayExit(zoneMode); }
    }

    /// <summary>
    /// 原版储物箱侧挂式工业自动化漏斗（挂载在任意原版小/中/大储物箱的四个侧面，开口尺寸与 0.76m 标准传送带 1:1 严丝合缝）：
    /// 1. 工作方向完全由接入的传送带方向（或直连相邻端口方向）自动决定，无需手动切换提取/放入：
    ///    - 传送带从漏斗出发（箱子 → 传送带）：自动进入【提取模式】；
    ///    - 传送带通向漏斗（传送带 → 箱子）：自动进入【放入模式】；
    ///    - 未接入传送带：自动【待机】，不会误抽箱内物品；
    /// 2. 支持单物品精确过滤（对准顶部青色过滤盒手持任意物品按 E 设定，空手按 E 清除），上方实时旋转显示 3D 过滤预览；
    /// 3. 按 R 启停，工业扳手左键切换 1x / 2x / 暂停。
    /// </summary>
    public sealed class StorageHopperNode : MonoBehaviour, IRaycastable, IStatefulMachine, IWrenchInteractable, IMachineDisplayName
    {
        public const string TypeId = "HOPPER";

        public Transform gateFlapPivot;
        public Renderer modeLedRenderer;
        public Renderer filterLedRenderer;

        public MeshRenderer itemVisualSlot;
        public MeshRenderer filterPreviewSlot;

        public GameObject mainInteractZoneObj;
        public GameObject filterInteractZoneObj;

        private readonly StorageHopperLogic _logic = new StorageHopperLogic();
        private bool _isPlaced;

        private AutomationPortNode _ioPort;
        private Storage_Small _attachedStorage;
        private VanillaStoragePortAdapter _storageAdapter;

        private ConveyorBeltSpan _outgoingSpan;
        private ConveyorBeltSpan _incomingSpan;
        private AutomationPortNode _adjacentInputPort;
        private AutomationPortNode _adjacentOutputPort;

        private float _currentFlapAngle;
        private float _targetFlapAngle;
        private Material _modeLedMat;
        private Material _filterLedMat;

        private bool _isHovered;
        private string _feedbackMessage;
        private float _feedbackTimer;

        public string MachineTypeId { get { return TypeId; } }
        public Transform MachineTransform { get { return transform; } }
        public bool IsPlaced { get { return _isPlaced; } }
        public bool IsPaused { get { return _logic.IsPaused; } }
        public HopperTransferMode Mode { get { return _logic.Mode; } }
        public int FilterItemIndex { get { return _logic.FilterItemIndex; } }
        public int SpeedTier { get { return _logic.SpeedTier; } }
        public AutomationPortNode IoPort { get { return _ioPort; } }
        public Storage_Small AttachedStorage { get { return _attachedStorage; } }

        private void Awake()
        {
            ResolveVisualSlotsIfNeeded();
            CacheLedMaterials();
            RefreshLedVisuals();
            RefreshFilterPreviewSlot();
            SyncBufferedItemVisual();
        }

        private void Start()
        {
            Block blk = GetComponent<Block>();
            if (!_isPlaced && blk != null && blk.hasBeenPlaced)
            {
                ActivateHopper();
            }
        }

        private void ResolveVisualSlotsIfNeeded()
        {
            if (!RuntimeServices.HasClient)
            {
                return;
            }
            if (itemVisualSlot == null)
            {
                Transform t = transform.Find("HopperCarriedSlot");
                itemVisualSlot = t != null ? t.GetComponent<MeshRenderer>() : null;
                if (itemVisualSlot == null)
                {
                    itemVisualSlot = IndustrialItemVisuals.CreateSlotVisual(
                        "HopperCarriedSlot", transform, new Vector3(0f, 0.0f, 0.30f), Quaternion.identity, 1.0f);
                }
            }
            if (filterPreviewSlot == null)
            {
                Transform t = transform.Find("HopperFilterBadge");
                filterPreviewSlot = t != null ? t.GetComponent<MeshRenderer>() : null;
                if (filterPreviewSlot == null)
                {
                    filterPreviewSlot = IndustrialItemVisuals.CreateSlotVisual(
                        "HopperFilterBadge", transform, new Vector3(0f, 0.72f, 0.155f), Quaternion.identity, 0.52f);
                }
            }
        }

        private void CacheLedMaterials()
        {
            if (modeLedRenderer != null && _modeLedMat == null) _modeLedMat = modeLedRenderer.material;
            if (filterLedRenderer != null && _filterLedMat == null) _filterLedMat = filterLedRenderer.material;
        }

        public void OnBlockPlacedInterface() { ActivateHopper(); }
        public void OnBlockPlaced() { ActivateHopper(); }

        private void ActivateHopper()
        {
            if (_isPlaced) return;
            _isPlaced = true;
            ResolveVisualSlotsIfNeeded();
            CacheLedMaterials();
            EnsureInteractLayers();
            BindPorts();
            RefreshAttachedStorage(null);
            MachineStateRegistry.Register(this);
            ConveyorNetworkManager.RegisterHopper(this);
            RefreshLedVisuals();
            RefreshFilterPreviewSlot();
            SyncBufferedItemVisual();
        }

        private void EnsureInteractLayers()
        {
            if (mainInteractZoneObj == null)
            {
                Transform t = transform.Find("HopperInteractMain");
                if (t != null) mainInteractZoneObj = t.gameObject;
            }
            if (filterInteractZoneObj == null)
            {
                Transform t = transform.Find("HopperInteractFilter");
                if (t != null) filterInteractZoneObj = t.gameObject;
            }

            int layer = RaftGameFacade.InteractLayer;
            ConfigureZoneObject(mainInteractZoneObj, HopperZoneMode.Main, layer);
            ConfigureZoneObject(filterInteractZoneObj, HopperZoneMode.Filter, layer);
        }

        private void ConfigureZoneObject(GameObject zoneObj, HopperZoneMode mode, int interactLayer)
        {
            if (zoneObj == null) return;
            if (interactLayer >= 0) zoneObj.layer = interactLayer;
            HopperInteractZone zone = zoneObj.GetComponent<HopperInteractZone>();
            if (zone != null)
            {
                zone.ownerNode = this;
                zone.zoneMode = mode;
            }
            BoxCollider col = zoneObj.GetComponent<BoxCollider>();
            if (col != null)
            {
                col.isTrigger = true;
                col.enabled = true;
            }
        }

        private void BindPorts()
        {
            AutomationPortNode[] ports = GetComponentsInChildren<AutomationPortNode>(true);
            IItemPortHandler ioHandler = new DelegateItemPortHandler(
                canAccept: delegate(int itemIdx)
                {
                    return _isPlaced && _logic.CanAcceptExternalInput(itemIdx, _storageAdapter);
                },
                tryPush: delegate(int itemIdx, int maxCount)
                {
                    if (!RaftGameFacade.IsHost || !_isPlaced) return 0;
                    int accepted = _logic.TryAcceptExternalInput(itemIdx, maxCount, _storageAdapter);
                    if (accepted > 0)
                    {
                        SyncBufferedItemVisual();
                        IndustrialNetworkSync.BroadcastMachineState(this);
                    }
                    return accepted;
                },
                peekAvailable: delegate(int filter)
                {
                    return _isPlaced ? _logic.PeekExternalOutput(filter) : 0;
                },
                tryPull: delegate(int filter, out int outItem, out int outCount)
                {
                    outItem = 0;
                    outCount = 0;
                    if (!RaftGameFacade.IsHost || !_isPlaced) return false;
                    if (_logic.TryPullExternalOutput(filter, out outItem, out outCount))
                    {
                        SyncBufferedItemVisual();
                        IndustrialNetworkSync.BroadcastMachineState(this);
                        return true;
                    }
                    return false;
                });

            if (ports != null)
            {
                for (int i = 0; i < ports.Length; i++)
                {
                    AutomationPortNode p = ports[i];
                    if (p == null) continue;
                    if (p.portTag == "hopper_io")
                    {
                        _ioPort = p;
                        p.BindAndActivate(this, ioHandler);
                        break;
                    }
                }
            }
        }

        internal void RefreshAttachedStorage(List<Storage_Small> cachedStorages)
        {
            if (!_isPlaced) return;

            Storage_Small found = StorageHopperMountHelper.FindAttachedStorage(transform, cachedStorages);
            if (found != _attachedStorage || (_attachedStorage != null && _storageAdapter == null))
            {
                _attachedStorage = found;
                _storageAdapter = found != null ? VanillaStoragePortAdapter.FromStorage(found) : null;
                RefreshLedVisuals();
            }
        }

        internal void RefreshBindings(
            List<Storage_Small> cachedStorages,
            List<ConveyorBeltSpan> allSpans,
            List<AutomationPortNode> allPorts)
        {
            if (!_isPlaced) return;

            RefreshAttachedStorage(cachedStorages);

            _outgoingSpan = null;
            _incomingSpan = null;
            if (allSpans != null && _ioPort != null)
            {
                for (int i = 0; i < allSpans.Count; i++)
                {
                    ConveyorBeltSpan sp = allSpans[i];
                    if (sp == null) continue;
                    if (sp.SourceMachinePort == _ioPort) _outgoingSpan = sp;
                    if (sp.TargetMachinePort == _ioPort) _incomingSpan = sp;
                }
            }

            // 查找直接正对漏斗口的相邻非传送带设备端口（支持零传送带直连加工机/分拣器/另一只漏斗）
            _adjacentInputPort = null;
            _adjacentOutputPort = null;
            if (_ioPort != null && _outgoingSpan == null && _incomingSpan == null && allPorts != null)
            {
                Vector3 mouthPos = _ioPort.WorldPosition;
                Vector3 mouthDir = _ioPort.WorldOutwardDirection.normalized;
                float bestInDistSq = 0.85f * 0.85f;
                float bestOutDistSq = 0.85f * 0.85f;

                for (int i = 0; i < allPorts.Count; i++)
                {
                    AutomationPortNode cand = allPorts[i];
                    if (cand == null || cand == _ioPort || !cand.IsActive || cand.OwnerMachine == null) continue;
                    if (cand.OwnerMachine == this || cand.OwnerMachine is ConveyorBeltSpan) continue;
                    if (cand.medium != AutomationTransportMedium.SolidBelt) continue;

                    float dsq = (cand.WorldPosition - mouthPos).sqrMagnitude;
                    if (dsq > 0.85f * 0.85f) continue;

                    float dot = Vector3.Dot(mouthDir, cand.WorldOutwardDirection.normalized);
                    if (dot > -0.45f) continue;

                    if (cand.AcceptsInput && dsq < bestInDistSq)
                    {
                        bestInDistSq = dsq;
                        _adjacentInputPort = cand;
                    }
                    if (cand.ProvidesOutput && dsq < bestOutDistSq)
                    {
                        bestOutDistSq = dsq;
                        _adjacentOutputPort = cand;
                    }
                }
            }

            // 严格按照接入的传送带（或直连设备端口）方向自动决定提取 / 放入 / 待机，彻底去除手动切换
            HopperTransferMode resolvedMode = HopperTransferMode.Idle;
            if (_outgoingSpan != null && _incomingSpan == null)
            {
                resolvedMode = HopperTransferMode.Extract;
            }
            else if (_incomingSpan != null && _outgoingSpan == null)
            {
                resolvedMode = HopperTransferMode.Insert;
            }
            else if (_outgoingSpan == null && _incomingSpan == null)
            {
                if (_adjacentInputPort != null && _adjacentOutputPort == null)
                {
                    resolvedMode = HopperTransferMode.Extract;
                }
                else if (_adjacentOutputPort != null && _adjacentInputPort == null)
                {
                    resolvedMode = HopperTransferMode.Insert;
                }
            }

            if (_logic.Mode != resolvedMode)
            {
                _logic.SetModeSmooth(resolvedMode);
                RefreshLedVisuals();
                SyncBufferedItemVisual();
                if (RaftGameFacade.IsHost)
                {
                    IndustrialNetworkSync.BroadcastMachineState(this);
                }
            }
        }

        public void StepSimulation(float dt, bool isHostAuthority)
        {
            if (!_isPlaced) return;

            if (_feedbackTimer > 0f)
            {
                _feedbackTimer -= dt;
                if (_feedbackTimer <= 0f) _feedbackMessage = null;
            }

            if (filterPreviewSlot != null && filterPreviewSlot.gameObject.activeSelf)
            {
                filterPreviewSlot.transform.Rotate(Vector3.up, 44f * dt, Space.Self);
            }

            if (_logic.IsPaused || _attachedStorage == null || _logic.Mode == HopperTransferMode.Idle)
            {
                _targetFlapAngle = 0f;
            }
            else if (_logic.Mode == HopperTransferMode.Extract)
            {
                _targetFlapAngle = _logic.BufferedItemIndex != 0 ? -34f : -16f;
            }
            else
            {
                _targetFlapAngle = _logic.BufferedItemIndex != 0 ? 34f : 16f;
            }

            if (gateFlapPivot != null)
            {
                _currentFlapAngle = Mathf.Lerp(_currentFlapAngle, _targetFlapAngle, Mathf.Clamp01(dt * 10f));
                gateFlapPivot.localRotation = Quaternion.Euler(_currentFlapAngle, 0f, 0f);
            }

            if (_attachedStorage != null && _storageAdapter == null)
            {
                _storageAdapter = VanillaStoragePortAdapter.FromStorage(_attachedStorage);
            }

            bool chestModified;
            bool stateChanged = _logic.Step(
                dt,
                isHostAuthority,
                _storageAdapter,
                TryPushDownstreamHost,
                _adjacentOutputPort != null ? _adjacentOutputPort.Handler : null,
                out chestModified);

            if (stateChanged && isHostAuthority)
            {
                IndustrialNetworkSync.BroadcastMachineState(this);
            }

            SyncBufferedItemVisual();
        }

        private bool TryPushDownstreamHost(int itemIndex)
        {
            if (_outgoingSpan != null && !_outgoingSpan.IsPaused && _outgoingSpan.TryPushItemAtStart(itemIndex))
            {
                IndustrialNetworkSync.BroadcastConveyorSpanState(_outgoingSpan);
                return true;
            }
            if (_adjacentInputPort != null && _adjacentInputPort.CanAccept(itemIndex))
            {
                if (_adjacentInputPort.TryPush(itemIndex, 1) > 0)
                {
                    return true;
                }
            }
            return false;
        }

        private void SyncBufferedItemVisual()
        {
            ResolveVisualSlotsIfNeeded();
            if (itemVisualSlot == null) return;

            int idx = _logic.BufferedItemIndex;
            if (idx == 0)
            {
                IndustrialItemVisuals.ApplyItemToSlot(itemVisualSlot, 0, 0f);
                return;
            }

            float p = _logic.TransferProgress;
            float z = (_logic.Mode == HopperTransferMode.Extract)
                ? Mathf.Lerp(0.08f, 0.56f, p)
                : Mathf.Lerp(0.56f, 0.08f, p);

            itemVisualSlot.transform.localPosition = new Vector3(0f, 0.0f, z);
            itemVisualSlot.transform.localRotation = Quaternion.identity;
            IndustrialItemVisuals.ApplyItemToSlot(itemVisualSlot, idx, 0f);
        }

        private void RefreshLedVisuals()
        {
            Color modeCol;
            float modeEm;
            if (_attachedStorage == null)
            {
                modeCol = new Color(0.92f, 0.20f, 0.16f, 1f);
                modeEm = 1.1f;
            }
            else if (_logic.IsPaused)
            {
                modeCol = new Color(0.92f, 0.56f, 0.12f, 1f);
                modeEm = 0.7f;
            }
            else if (_logic.Mode == HopperTransferMode.Idle)
            {
                modeCol = new Color(0.26f, 0.48f, 0.62f, 1f);
                modeEm = 0.55f;
            }
            else if (_logic.Mode == HopperTransferMode.Extract)
            {
                modeCol = _logic.SpeedTier >= 2
                    ? new Color(0.14f, 0.92f, 1.0f, 1f)
                    : new Color(0.16f, 0.96f, 0.58f, 1f);
                modeEm = 1.8f;
            }
            else
            {
                modeCol = _logic.SpeedTier >= 2
                    ? new Color(1.0f, 0.46f, 0.12f, 1f)
                    : new Color(1.0f, 0.72f, 0.16f, 1f);
                modeEm = 1.8f;
            }
            ApplyLed(_modeLedMat, modeCol, modeEm);

            bool hasFilter = _logic.FilterItemIndex != 0;
            ApplyLed(
                _filterLedMat,
                hasFilter ? new Color(0.18f, 0.86f, 1.0f, 1f) : new Color(0.24f, 0.30f, 0.34f, 1f),
                hasFilter ? 2.0f : 0.25f);
        }

        private void RefreshFilterPreviewSlot()
        {
            ResolveVisualSlotsIfNeeded();
            if (filterPreviewSlot != null)
            {
                IndustrialItemVisuals.ApplyItemToSlot(filterPreviewSlot, _logic.FilterItemIndex, 0f);
            }
        }

        private static void ApplyLed(Material mat, Color c, float em)
        {
            if (mat == null) return;
            mat.color = c;
            if (mat.HasProperty("_EmissionColor"))
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", c * em);
            }
        }

        private void OnDestroy()
        {
            if (_isPlaced && _logic.BufferedItemIndex != 0 && !RaftGameFacade.IsGameLoading && !RaftGameFacade.InMenuScene)
            {
                Network_Player localPlayer = RaftGameFacade.LocalPlayer;
                if (localPlayer != null && localPlayer.Inventory != null)
                {
                    Item_Base it = ItemManager.GetItemByIndex(_logic.BufferedItemIndex);
                    if (it != null) localPlayer.Inventory.AddItem(it.UniqueName, 1);
                }
            }
            if (_ioPort != null) _ioPort.Deactivate();
            MachineStateRegistry.Unregister(this);
            ConveyorNetworkManager.UnregisterHopper(this);
        }

        public void WriteState(Dictionary<string, string> data)
        {
            data["m"] = StateCodec.FormatInt((int)_logic.Mode);
            data["p"] = StateCodec.FormatBool(_logic.IsPaused);
            data["spd"] = StateCodec.FormatInt(_logic.SpeedTier);
            data["flt"] = StateCodec.FormatInt(_logic.FilterItemIndex);
            data["bi"] = StateCodec.FormatInt(_logic.BufferedItemIndex);
            data["bp"] = StateCodec.FormatFloat(_logic.TransferProgress);
        }

        public void ApplyState(Dictionary<string, string> data)
        {
            _logic.Mode = (HopperTransferMode)StateCodec.GetInt(data, "m", (int)_logic.Mode);
            _logic.IsPaused = StateCodec.GetBool(data, "p", _logic.IsPaused);
            _logic.SpeedTier = StateCodec.GetInt(data, "spd", _logic.SpeedTier);
            _logic.FilterItemIndex = StateCodec.GetInt(data, "flt", _logic.FilterItemIndex);
            _logic.BufferedItemIndex = StateCodec.GetInt(data, "bi", _logic.BufferedItemIndex);
            _logic.TransferProgress = StateCodec.GetFloat(data, "bp", _logic.TransferProgress);
            RefreshLedVisuals();
            RefreshFilterPreviewSlot();
            SyncBufferedItemVisual();
        }

        public bool ExecuteHostCommand(string command, Dictionary<string, string> args, out string feedback)
        {
            feedback = string.Empty;

            if (command == "toggle_pause")
            {
                _logic.IsPaused = !_logic.IsPaused;
                RefreshLedVisuals();
                feedback = _logic.IsPaused
                    ? LocalizationStore.T("hud.hopper.paused")
                    : LocalizationStore.T("hud.hopper.started", _logic.SpeedTier);
                return true;
            }

            if (command == "cycle_speed")
            {
                if (_logic.IsPaused) { _logic.IsPaused = false; _logic.SpeedTier = 1; }
                else if (_logic.SpeedTier == 1) { _logic.SpeedTier = 2; }
                else { _logic.IsPaused = true; }
                RefreshLedVisuals();
                feedback = GetStatusLabel();
                return true;
            }

            if (command == "set_filter")
            {
                int idx = StateCodec.GetInt(args, "item", 0);
                bool had = _logic.FilterItemIndex != 0;
                _logic.FilterItemIndex = idx;
                if (_logic.TryReturnUnmatchedBufferedItem(_storageAdapter))
                {
                    SyncBufferedItemVisual();
                }
                RefreshLedVisuals();
                RefreshFilterPreviewSlot();
                feedback = idx != 0
                    ? LocalizationStore.T("hud.hopper.filter_set", GetItemDisplayName(idx))
                    : (had ? LocalizationStore.T("hud.hopper.filter_cleared") : LocalizationStore.T("hud.hopper.filter_none"));
                return true;
            }

            if (command == "take_buffered")
            {
                if (_logic.BufferedItemIndex != 0)
                {
                    int taken = _logic.TakeBufferedItem();
                    SyncBufferedItemVisual();
                    feedback = LocalizationStore.T("hud.hopper.took_buffered", GetItemDisplayName(taken));
                    return true;
                }
                return false;
            }

            return false;
        }

        public string GetStatusLabel()
        {
            string modeStr;
            if (_logic.Mode == HopperTransferMode.Extract) modeStr = LocalizationStore.T("hud.port.hopper_extract");
            else if (_logic.Mode == HopperTransferMode.Insert) modeStr = LocalizationStore.T("hud.port.hopper_insert");
            else modeStr = LocalizationStore.T("hud.hopper.mode_idle");

            string spdStr = _logic.IsPaused
                ? LocalizationStore.T("hud.logistics.speed_paused")
                : (_logic.SpeedTier >= 2 ? LocalizationStore.T("hud.logistics.speed_2x") : LocalizationStore.T("hud.logistics.speed_1x"));
            string fltStr = _logic.FilterItemIndex != 0 ? GetItemDisplayName(_logic.FilterItemIndex) : LocalizationStore.T("hud.hopper.filter_all");
            string chestStr = _attachedStorage != null
                ? LocalizationStore.T("hud.hopper.chest_attached")
                : LocalizationStore.T("hud.hopper.chest_missing");
            return LocalizationStore.T("hud.hopper.status", modeStr, spdStr, fltStr, chestStr);
        }

        private static string GetItemDisplayName(int itemIndex)
        {
            if (itemIndex == 0) return LocalizationStore.T("hud.common.none");
            Item_Base item = ItemManager.GetItemByIndex(itemIndex);
            if (item == null) return "#" + itemIndex;
            if (item.settings_Inventory != null && !string.IsNullOrEmpty(item.settings_Inventory.DisplayName))
                return item.settings_Inventory.DisplayName;
            return item.UniqueName;
        }

        public void OnRayEnter() { HandleZoneRayEnter(HopperZoneMode.Main); }
        public void OnIsRayed() { HandleZoneIsRayed(HopperZoneMode.Main); }
        public void OnRayExit() { HandleZoneRayExit(HopperZoneMode.Main); }

        public void HandleZoneRayEnter(HopperZoneMode mode) { _isHovered = true; }

        public void HandleZoneIsRayed(HopperZoneMode mode)
        {
            if (!_isPlaced || CanvasHelper.ActiveMenu != MenuType.None) return;
            Network_Player localPlayer = RaftGameFacade.LocalPlayer;
            if (localPlayer == null) return;

            Item_Base selectedItem = RaftGameFacade.GetSelectedHotbarItem(localPlayer);
            if (selectedItem != null && (selectedItem.UniqueName == PluginInfo.ItemNameCableConnector || selectedItem.UniqueName == PluginInfo.ItemNameConveyorBelt))
            {
                return;
            }

            string rPrompt = _logic.IsPaused
                ? LocalizationStore.T("hud.hopper.prompt_start")
                : LocalizationStore.T("hud.hopper.prompt_pause");

            bool canQuickSetFilterOnMain = mode == HopperZoneMode.Main
                && _logic.BufferedItemIndex == 0
                && selectedItem != null
                && selectedItem.UniqueName != PluginInfo.ItemNameWrench;

            if (!string.IsNullOrEmpty(_feedbackMessage))
            {
                RaftGameFacade.ShowPlainPrompt(_feedbackMessage, localPlayer);
            }
            else if (mode == HopperZoneMode.Filter)
            {
                string cur = _logic.FilterItemIndex != 0 ? GetItemDisplayName(_logic.FilterItemIndex) : LocalizationStore.T("hud.hopper.filter_unset");
                if (selectedItem != null)
                {
                    RaftGameFacade.ShowDualPrompt(
                        LocalizationStore.T("hud.hopper.prompt_filter_set", cur, GetItemDisplayName(selectedItem.UniqueIndex)),
                        RaftGameFacade.GetInteractKey(),
                        rPrompt,
                        RaftGameFacade.GetRotateKey(),
                        localPlayer);
                }
                else if (_logic.FilterItemIndex != 0)
                {
                    RaftGameFacade.ShowDualPrompt(
                        LocalizationStore.T("hud.hopper.prompt_filter_clear", cur),
                        RaftGameFacade.GetInteractKey(),
                        rPrompt,
                        RaftGameFacade.GetRotateKey(),
                        localPlayer);
                }
                else
                {
                    RaftGameFacade.ShowKeyPrompt(rPrompt, RaftGameFacade.GetRotateKey(), localPlayer);
                }
            }
            else if (_logic.BufferedItemIndex != 0)
            {
                RaftGameFacade.ShowDualPrompt(
                    LocalizationStore.T("hud.hopper.prompt_main_take", GetItemDisplayName(_logic.BufferedItemIndex)),
                    RaftGameFacade.GetInteractKey(),
                    rPrompt,
                    RaftGameFacade.GetRotateKey(),
                    localPlayer);
            }
            else if (canQuickSetFilterOnMain)
            {
                string cur = _logic.FilterItemIndex != 0 ? GetItemDisplayName(_logic.FilterItemIndex) : LocalizationStore.T("hud.hopper.filter_unset");
                RaftGameFacade.ShowDualPrompt(
                    LocalizationStore.T("hud.hopper.prompt_filter_set", cur, GetItemDisplayName(selectedItem.UniqueIndex)),
                    RaftGameFacade.GetInteractKey(),
                    rPrompt,
                    RaftGameFacade.GetRotateKey(),
                    localPlayer);
            }
            else
            {
                RaftGameFacade.ShowKeyPrompt(rPrompt, RaftGameFacade.GetRotateKey(), localPlayer);
            }

            if (MyInput.GetButtonDown("Rotate") || Input.GetKeyDown(KeyCode.R))
            {
                string fb;
                IndustrialNetworkSync.RequestMachineCommand(this, "toggle_pause", null, out fb);
                if (!string.IsNullOrEmpty(fb)) { _feedbackMessage = fb; _feedbackTimer = 1.8f; }
                return;
            }

            if (MyInput.GetButtonDown("Interact"))
            {
                if (mode == HopperZoneMode.Filter || canQuickSetFilterOnMain)
                {
                    int targetIdx = selectedItem != null ? selectedItem.UniqueIndex : 0;
                    Dictionary<string, string> args = new Dictionary<string, string>();
                    args["item"] = StateCodec.FormatInt(targetIdx);
                    string fb;
                    IndustrialNetworkSync.RequestMachineCommand(this, "set_filter", args, out fb);
                    if (string.IsNullOrEmpty(fb) && !IndustrialNetworkSync.IsHostAuthority)
                    {
                        fb = targetIdx != 0
                            ? LocalizationStore.T("hud.hopper.filter_set", GetItemDisplayName(targetIdx))
                            : (_logic.FilterItemIndex != 0 ? LocalizationStore.T("hud.hopper.filter_cleared") : LocalizationStore.T("hud.hopper.filter_none"));
                    }
                    if (!string.IsNullOrEmpty(fb)) { _feedbackMessage = fb; _feedbackTimer = 2.0f; }
                }
                else if (_logic.BufferedItemIndex != 0 && localPlayer.Inventory != null)
                {
                    int idx = _logic.BufferedItemIndex;
                    string fb;
                    if (IndustrialNetworkSync.RequestMachineCommand(this, "take_buffered", null, out fb))
                    {
                        Item_Base it = ItemManager.GetItemByIndex(idx);
                        if (it != null) localPlayer.Inventory.AddItem(it.UniqueName, 1);
                        _feedbackMessage = !string.IsNullOrEmpty(fb) ? fb : LocalizationStore.T("hud.logistics.took_item");
                        _feedbackTimer = 1.5f;
                    }
                }
            }
        }

        public string MachineDisplayName
        {
            get { return LocalizationStore.T("item.storage_hopper.name"); }
        }

        public bool IsWrenchTargetActive
        {
            get { return _isPlaced; }
        }

        public bool HandleWrenchLeftClick(out string toastMessage)
        {
            string fb;
            IndustrialNetworkSync.RequestMachineCommand(this, "cycle_speed", null, out fb);
            toastMessage = !string.IsNullOrEmpty(fb) ? fb : GetStatusLabel();
            return true;
        }

        public void HandleZoneRayExit(HopperZoneMode mode)
        {
            if (!_isHovered) return;
            _isHovered = false;
            RaftGameFacade.HideHud();
        }
    }
}
