using System;
using System.Collections.Generic;
using IndustrialRaft.Compat;
using IndustrialRaft.Core;
using IndustrialRaft.Systems;
using IndustrialRaft.Systems.Config;
using IndustrialRaft.Systems.Genetics;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Machines
{
    /// <summary>
    /// 转基因编辑器主控节点（2×1 甲板，TypeId = "GENED"）：
    /// - 左侧玻璃标本舱：放入任意原版植物/种子提取基因，或作为宿主写入外来植物基因；
    /// - 中部磁光磁盘驱动器：插入基因数据磁盘（最多存储 3 条不同植物的外来基因，写入宿主时不消耗盘内数据）；
    /// - 右侧 256×180 CJK 实时终端屏 + 4 颗物理按键（提取 / 写入 / 切换槽位与模式 / 清空磁盘）；
    /// - 接入工业电网（待机 20W / 工作中 240W），完整支持存档持久化与房主权威联机同步。
    /// </summary>
    public sealed class GeneEditorNode : MonoBehaviour,
        IStatefulMachine, IWrenchInteractable, IMachineDisplayName, IPowerConsumerNode
    {
        public PowerEndpointKind PowerKind { get { return PowerEndpointKind.GeneEditor; } }
        public bool IsPowerNodePlaced { get { return IsPlaced; } }
        public Transform PowerNodeTransform { get { return transform; } }
        public bool CanResetPowerBreaker { get { return false; } }
        public bool HasDualPowerLeads { get { return true; } }
        public float CurrentPowerGridDemandW { get { return CurrentPowerDemandW; } }
        public Vector3 GetPowerWorldCenter() { return GetCableBaseWorldPosition(); }
        public Vector3 GetPowerCableBaseWorldPosition() { return GetCableBaseWorldPosition(); }
        public void GetPowerTerminalPositions(Vector3 towardWorldPoint, out Vector3 posRed, out Vector3 posBlue, out Vector3 posJunction, out Vector3 exitDir)
        {
            Transform t = transform;
            posRed = t.TransformPoint(new Vector3(-1.09f, 0.28f, -0.06f));
            posBlue = t.TransformPoint(new Vector3(-1.09f, 0.28f, 0.06f));
            posJunction = t.TransformPoint(new Vector3(-1.18f, 0.22f, 0f));
            exitDir = (-t.right - t.up * 0.20f).normalized;
        }

        public const string TypeId = "GENED";

        public Transform specimenStageAnchor;
        public Renderer screenRenderer;
        public Renderer scanRingRenderer;
        public Renderer statusLedRenderer;
        public Renderer diskLedRenderer;
        public Transform diskInsertedTransform;

        // 配置参数
        private float _activePowerW = GeneEditorLogic.DefaultActivePowerW;
        private float _standbyPowerW = GeneEditorLogic.DefaultStandbyPowerW;
        private float _extractDurationSec = GeneEditorLogic.DefaultExtractDurationSec;
        private float _spliceDurationSec = GeneEditorLogic.DefaultSpliceDurationSec;

        // 持久化与联机同步状态
        private bool _isPlaced;
        private bool _switchOn = true;
        private bool _isGridPowered;
        private bool _isGridTripped;

        private string _specimenUniqueName = string.Empty;
        private string _specimenGeneEncoded = string.Empty;

        private bool _hasDisk;
        private string _diskGeneEncoded = string.Empty;
        private bool _lastSpliceFailed;

        private GeneEditorJobKind _activeJob = GeneEditorJobKind.None;
        private float _jobProgress;

        // 客户端视觉状态
        private GameObject _specimenPreviewObj;
        private string _specimenPreviewItemName = string.Empty;
        private Vector3 _scanRingBaseLocalPos;
        private bool _scanRingBaseCaptured;
        private Vector3 _diskInsertedBaseLocalPos;
        private bool _diskBaseCaptured;

        private const int ScreenW = 256;
        private const int ScreenH = 180;
        private Texture2D _screenTex;
        private Color32[] _screenPx;
        private bool _screenDirty = true;
        private float _nextScreenRefresh;

        public string MachineTypeId { get { return TypeId; } }
        public string MachineDisplayName { get { return LocalizationStore.T("item.gene_editor.name"); } }
        public bool IsPlaced { get { return _isPlaced; } }
        public Transform MachineTransform { get { return transform; } }
        public bool IsWrenchTargetActive { get { return _isPlaced; } }
        public bool SwitchOn { get { return _switchOn; } }
        public bool IsGridPowered { get { return _isGridPowered; } }
        public bool IsGridTripped { get { return _isGridTripped; } }
        public bool HasSpecimen { get { return !string.IsNullOrEmpty(_specimenUniqueName); } }
        public string SpecimenUniqueName { get { return _specimenUniqueName; } }
        public bool HasDisk { get { return _hasDisk; } }
        public bool IsWorking { get { return _activeJob != GeneEditorJobKind.None; } }
        public float JobProgress { get { return _jobProgress; } }

        public int DiskTraitCount
        {
            get
            {
                GenePayload p = ParseDiskPayload();
                return p != null ? p.Count : 0;
            }
        }

        public Vector3 GetCableBaseWorldPosition()
        {
            // Blender (+1.03, 0.0, 0.24) -> Unity (-1.03, 0.24, 0.0)
            return transform.TransformPoint(new Vector3(-1.05f, 0.24f, 0f));
        }

        public float CurrentPowerDemandW
        {
            get
            {
                return GeneEditorLogic.ComputePowerDemandW(
                    _isPlaced,
                    _switchOn,
                    _activeJob != GeneEditorJobKind.None,
                    _activePowerW,
                    _standbyPowerW);
            }
        }

        public void SetGridPowerState(bool isPowered, bool isTripped)
        {
            if (_isGridPowered != isPowered || _isGridTripped != isTripped)
            {
                _isGridPowered = isPowered;
                _isGridTripped = isTripped;
                _screenDirty = true;
                RefreshStatusVisuals();
            }
        }

        private void Awake()
        {
            ApplyConfig();
        }

        private void Start()
        {
            Block blk = GetComponent<Block>();
            if (!_isPlaced && blk != null && blk.hasBeenPlaced)
            {
                ActivateMachine();
            }
        }

        public void OnBlockPlaced() { ActivateMachine(); }
        public void OnBlockPlacedInterface() { ActivateMachine(); }

        private void ActivateMachine()
        {
            if (_isPlaced)
            {
                return;
            }
            _isPlaced = true;
            ApplyConfig();
            TransgenicPlantRegistry.EnsureInitialized();
            MachineStateRegistry.Register(this);
            PowerGridManager.RegisterNode(this);

            if (scanRingRenderer != null && !_scanRingBaseCaptured)
            {
                _scanRingBaseLocalPos = scanRingRenderer.transform.localPosition;
                _scanRingBaseCaptured = true;
            }
            if (diskInsertedTransform != null && !_diskBaseCaptured)
            {
                _diskInsertedBaseLocalPos = diskInsertedTransform.localPosition;
                _diskBaseCaptured = true;
            }

            InitScreenSurface();
            RefreshSpecimenVisual();
            RefreshStatusVisuals();
            _screenDirty = true;
        }

        private void OnDestroy()
        {
            if (_isPlaced)
            {
                ReturnContentsOnDestroy();
                MachineStateRegistry.Unregister(this);
                PowerGridManager.UnregisterNode(this);
            }
            if (_screenTex != null)
            {
                UnityEngine.Object.Destroy(_screenTex);
                _screenTex = null;
            }
        }

        private void ApplyConfig()
        {
            GeneEditorConfig cfg = GameConfigStore.GetGeneEditorConfig();
            if (cfg != null)
            {
                if (cfg.ActivePowerW > 0f) _activePowerW = cfg.ActivePowerW;
                if (cfg.StandbyPowerW >= 0f) _standbyPowerW = cfg.StandbyPowerW;
                if (cfg.ExtractDurationSeconds > 0.2f) _extractDurationSec = cfg.ExtractDurationSeconds;
                if (cfg.SpliceDurationSeconds > 0.2f) _spliceDurationSec = cfg.SpliceDurationSeconds;
            }
        }

        private void Update()
        {
            if (!_isPlaced || Time.timeScale <= 0f)
            {
                return;
            }

            if (_activeJob != GeneEditorJobKind.None)
            {
                if (_switchOn && _isGridPowered && !_isGridTripped)
                {
                    float dur = _activeJob == GeneEditorJobKind.Extract ? _extractDurationSec : _spliceDurationSec;
                    if (dur < 0.2f) dur = 0.2f;
                    _jobProgress += Time.deltaTime / dur;
                    if (_jobProgress >= 1f)
                    {
                        _jobProgress = 1f;
                        if (RaftGameFacade.IsHost)
                        {
                            CompleteActiveJobHost();
                        }
                    }
                    _screenDirty = true;
                }
            }

            if (RuntimeServices.HasClient)
            {
                UpdateAnimations(Time.deltaTime);
                if (_screenDirty && Time.time >= _nextScreenRefresh)
                {
                    RenderScreen();
                    _screenDirty = false;
                    _nextScreenRefresh = Time.time + 0.12f;
                }
            }
        }

        private void CompleteActiveJobHost()
        {
            GeneEditorJobKind finished = _activeJob;
            _activeJob = GeneEditorJobKind.None;
            _jobProgress = 0f;

            if (finished == GeneEditorJobKind.Extract)
            {
                GenePayload spPayload = ParseSpecimenPayload();
                GenePayload diskPayload = ParseDiskPayload();
                GeneEntry extracted;
                if (GeneEditorLogic.ExecuteRandomExtract(_specimenUniqueName, spPayload, UnityEngine.Random.value, ref diskPayload, out extracted))
                {
                    _diskGeneEncoded = diskPayload.Encode();
                    // 提取消耗 1 份植物标本
                    _specimenUniqueName = string.Empty;
                    _specimenGeneEncoded = string.Empty;
                    _lastSpliceFailed = false;
                }
            }
            else if (finished == GeneEditorJobKind.Splice)
            {
                GenePayload hostPayload = ParseSpecimenPayload();
                GenePayload diskPayload = ParseDiskPayload();
                float successRate;
                bool ok = GeneEditorLogic.ExecuteSpliceAttempt(
                    _specimenUniqueName,
                    ref hostPayload,
                    diskPayload,
                    UnityEngine.Random.value,
                    out successRate);
                if (ok)
                {
                    _specimenGeneEncoded = hostPayload.Encode();
                    _lastSpliceFailed = false;
                }
                else
                {
                    // 写入失败：销毁样本种子，保留磁盘
                    _specimenUniqueName = string.Empty;
                    _specimenGeneEncoded = string.Empty;
                    _lastSpliceFailed = true;
                }
            }

            RefreshSpecimenVisual();
            RefreshStatusVisuals();
            _screenDirty = true;
            IndustrialNetworkSync.BroadcastMachineState(this);
        }

        public bool CanExtractNow()
        {
            if (!_switchOn || !_isGridPowered || _isGridTripped || _activeJob != GeneEditorJobKind.None)
            {
                return false;
            }
            return GeneEditorLogic.CanStartExtract(
                _specimenUniqueName,
                ParseSpecimenPayload(),
                _hasDisk,
                ParseDiskPayload());
        }

        public bool CanSpliceNow()
        {
            if (!_switchOn || !_isGridPowered || _isGridTripped || _activeJob != GeneEditorJobKind.None)
            {
                return false;
            }
            return GeneEditorLogic.CanStartSplice(_specimenUniqueName, _hasDisk, ParseDiskPayload());
        }

        public void HandleZoneInteract(GeneEditorZoneKind zoneKind, Network_Player localPlayer)
        {
            if (!_isPlaced || localPlayer == null || localPlayer.Inventory == null)
            {
                return;
            }
            if (_activeJob != GeneEditorJobKind.None)
            {
                return;
            }

            string unusedFeedback;
            switch (zoneKind)
            {
                case GeneEditorZoneKind.SpecimenChamber:
                    HandleSpecimenInteract(localPlayer);
                    break;

                case GeneEditorZoneKind.DiskDrive:
                    HandleDiskInteract(localPlayer);
                    break;

                case GeneEditorZoneKind.BtnExtract:
                    if (CanExtractNow())
                    {
                        IndustrialNetworkSync.RequestMachineCommand(this, "extract", null, out unusedFeedback);
                    }
                    break;

                case GeneEditorZoneKind.BtnSplice:
                    if (CanSpliceNow())
                    {
                        IndustrialNetworkSync.RequestMachineCommand(this, "splice", null, out unusedFeedback);
                    }
                    break;

                case GeneEditorZoneKind.BtnSelect:
                    IndustrialNetworkSync.RequestMachineCommand(this, "toggle_power", null, out unusedFeedback);
                    break;

                case GeneEditorZoneKind.BtnErase:
                    if (_hasDisk && DiskTraitCount > 0)
                    {
                        IndustrialNetworkSync.RequestMachineCommand(this, "erase", null, out unusedFeedback);
                    }
                    break;
            }
        }

        private void HandleSpecimenInteract(Network_Player localPlayer)
        {
            string unusedFeedback;
            if (HasSpecimen)
            {
                // 取回标本（连同写入的外来基因 exclusiveString！）
                Item_Base itemBase = ItemManager.GetItemByName(_specimenUniqueName);
                string takeName = _specimenUniqueName;
                string takeGenes = _specimenGeneEncoded;
                if (IndustrialNetworkSync.RequestMachineCommand(this, "take_specimen", null, out unusedFeedback))
                {
                    if (itemBase != null)
                    {
                        ItemInstance inst = new ItemInstance(itemBase, 1, itemBase.MaxUses, takeGenes ?? string.Empty);
                        localPlayer.Inventory.AddItem(inst, true);
                    }
                    else if (!string.IsNullOrEmpty(takeName))
                    {
                        localPlayer.Inventory.AddItem(takeName, 1);
                    }
                }
                return;
            }

            Slot slot = localPlayer.Inventory.GetSelectedHotbarSlot();
            if (slot == null || slot.IsEmpty || slot.itemInstance == null || !slot.itemInstance.Valid)
            {
                return;
            }
            if (!PlantGeneCatalog.IsSupportedPlant(slot.itemInstance.UniqueName))
            {
                return;
            }

            Dictionary<string, string> args = new Dictionary<string, string>(StringComparer.Ordinal);
            args["item"] = slot.itemInstance.UniqueName;
            args["genes"] = slot.itemInstance.exclusiveString ?? string.Empty;
            if (IndustrialNetworkSync.RequestMachineCommand(this, "put_specimen", args, out unusedFeedback))
            {
                slot.RemoveItem(1);
            }
        }

        private void HandleDiskInteract(Network_Player localPlayer)
        {
            string unusedFeedback;
            if (_hasDisk)
            {
                string takeGenes = _diskGeneEncoded;
                if (IndustrialNetworkSync.RequestMachineCommand(this, "eject_disk", null, out unusedFeedback))
                {
                    Item_Base diskBase = ItemManager.GetItemByName(PluginInfo.ItemNameGeneDataDisk);
                    if (diskBase != null)
                    {
                        GenePayload parsed;
                        int traitCount = GenePayload.TryParse(takeGenes, out parsed) ? parsed.Count : 0;
                        int uses = GeneEditorLogic.DiskUsesForTraitCount(traitCount);
                        ItemInstance diskInst = new ItemInstance(diskBase, 1, uses, takeGenes ?? string.Empty);
                        localPlayer.Inventory.AddItem(diskInst, true);
                    }
                }
                return;
            }

            Slot slot = localPlayer.Inventory.GetSelectedHotbarSlot();
            if (slot == null || slot.IsEmpty || slot.itemInstance == null || !slot.itemInstance.Valid)
            {
                return;
            }
            if (!string.Equals(slot.itemInstance.UniqueName, PluginInfo.ItemNameGeneDataDisk, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            Dictionary<string, string> args = new Dictionary<string, string>(StringComparer.Ordinal);
            args["genes"] = slot.itemInstance.exclusiveString ?? string.Empty;
            if (IndustrialNetworkSync.RequestMachineCommand(this, "insert_disk", args, out unusedFeedback))
            {
                slot.RemoveItem(1);
            }
        }

        public bool HandleWrenchLeftClick(out string toastMessage)
        {
            return IndustrialNetworkSync.RequestMachineCommand(this, "toggle_power", null, out toastMessage);
        }

        public bool ExecuteHostCommand(string command, Dictionary<string, string> args, out string feedback)
        {
            feedback = string.Empty;
            if (command == "toggle_power")
            {
                _switchOn = !_switchOn;
                RefreshStatusVisuals();
                _screenDirty = true;
                return true;
            }
            if (command == "put_specimen")
            {
                if (HasSpecimen || _activeJob != GeneEditorJobKind.None)
                {
                    return false;
                }
                string itemName = string.Empty;
                string genes = string.Empty;
                if (args != null)
                {
                    args.TryGetValue("item", out itemName);
                    args.TryGetValue("genes", out genes);
                }
                if (!PlantGeneCatalog.IsSupportedPlant(itemName))
                {
                    return false;
                }
                _specimenUniqueName = itemName;
                _specimenGeneEncoded = GenePayload.IsGeneEncoded(genes) ? genes : string.Empty;
                _lastSpliceFailed = false;
                RefreshSpecimenVisual();
                RefreshStatusVisuals();
                _screenDirty = true;
                return true;
            }
            if (command == "take_specimen")
            {
                if (!HasSpecimen || _activeJob != GeneEditorJobKind.None)
                {
                    return false;
                }
                _specimenUniqueName = string.Empty;
                _specimenGeneEncoded = string.Empty;
                _lastSpliceFailed = false;
                RefreshSpecimenVisual();
                RefreshStatusVisuals();
                _screenDirty = true;
                return true;
            }
            if (command == "insert_disk")
            {
                if (_hasDisk || _activeJob != GeneEditorJobKind.None)
                {
                    return false;
                }
                string genes = string.Empty;
                if (args != null)
                {
                    args.TryGetValue("genes", out genes);
                }
                _hasDisk = true;
                _diskGeneEncoded = GenePayload.IsGeneEncoded(genes) ? genes : string.Empty;
                RefreshStatusVisuals();
                _screenDirty = true;
                return true;
            }
            if (command == "eject_disk")
            {
                if (!_hasDisk || _activeJob != GeneEditorJobKind.None)
                {
                    return false;
                }
                _hasDisk = false;
                _diskGeneEncoded = string.Empty;
                RefreshStatusVisuals();
                _screenDirty = true;
                return true;
            }
            if (command == "extract")
            {
                if (!CanExtractNow())
                {
                    return false;
                }
                _activeJob = GeneEditorJobKind.Extract;
                _jobProgress = 0f;
                _lastSpliceFailed = false;
                RefreshStatusVisuals();
                _screenDirty = true;
                return true;
            }
            if (command == "splice")
            {
                if (!CanSpliceNow())
                {
                    return false;
                }
                _activeJob = GeneEditorJobKind.Splice;
                _jobProgress = 0f;
                _lastSpliceFailed = false;
                RefreshStatusVisuals();
                _screenDirty = true;
                return true;
            }
            if (command == "erase")
            {
                if (!_hasDisk || _activeJob != GeneEditorJobKind.None)
                {
                    return false;
                }
                _diskGeneEncoded = string.Empty;
                RefreshStatusVisuals();
                _screenDirty = true;
                return true;
            }
            return false;
        }

        public void WriteState(Dictionary<string, string> data)
        {
            data["on"] = _switchOn ? "1" : "0";
            data["sp"] = _specimenUniqueName ?? string.Empty;
            data["spg"] = _specimenGeneEncoded ?? string.Empty;
            data["dk"] = _hasDisk ? "1" : "0";
            data["dkg"] = _diskGeneEncoded ?? string.Empty;
            data["fail"] = _lastSpliceFailed ? "1" : "0";
            data["job"] = ((int)_activeJob).ToString();
            data["prg"] = StateCodec.FormatFloat(_jobProgress);
        }

        public void ApplyState(Dictionary<string, string> data)
        {
            if (data == null)
            {
                return;
            }
            string raw;
            if (data.TryGetValue("on", out raw)) _switchOn = raw != "0";
            if (data.TryGetValue("sp", out raw)) _specimenUniqueName = raw ?? string.Empty;
            if (data.TryGetValue("spg", out raw)) _specimenGeneEncoded = raw ?? string.Empty;
            if (data.TryGetValue("dk", out raw)) _hasDisk = raw == "1";
            if (data.TryGetValue("dkg", out raw)) _diskGeneEncoded = raw ?? string.Empty;
            int iv;
            float fv;
            if (data.TryGetValue("fail", out raw)) _lastSpliceFailed = raw == "1";
            if (data.TryGetValue("job", out raw) && int.TryParse(raw, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out iv)) _activeJob = (GeneEditorJobKind)iv;
            if (data.TryGetValue("prg", out raw) && float.TryParse(raw, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out fv)) _jobProgress = Mathf.Clamp01(fv);

            RefreshSpecimenVisual();
            RefreshStatusVisuals();
            _screenDirty = true;
        }

        private GenePayload ParseDiskPayload()
        {
            GenePayload p;
            if (_hasDisk && GenePayload.TryParse(_diskGeneEncoded, out p))
            {
                return p;
            }
            return new GenePayload();
        }

        private GenePayload ParseSpecimenPayload()
        {
            GenePayload p;
            if (HasSpecimen && GenePayload.TryParse(_specimenGeneEncoded, out p))
            {
                return p;
            }
            return new GenePayload();
        }

        private void ReturnContentsOnDestroy()
        {
            if (RaftGameFacade.InMenuScene || RaftGameFacade.IsGameLoading)
            {
                return;
            }
            Network_Player localPlayer = RaftGameFacade.LocalPlayer;
            if (localPlayer == null || localPlayer.Inventory == null)
            {
                return;
            }
            if (HasSpecimen)
            {
                Item_Base sp = ItemManager.GetItemByName(_specimenUniqueName);
                if (sp != null)
                {
                    localPlayer.Inventory.AddItem(new ItemInstance(sp, 1, sp.MaxUses, _specimenGeneEncoded ?? string.Empty), true);
                }
            }
            if (_hasDisk)
            {
                Item_Base dk = ItemManager.GetItemByName(PluginInfo.ItemNameGeneDataDisk);
                if (dk != null)
                {
                    int uses = GeneEditorLogic.DiskUsesForTraitCount(DiskTraitCount);
                    localPlayer.Inventory.AddItem(new ItemInstance(dk, 1, uses, _diskGeneEncoded ?? string.Empty), true);
                }
            }
        }

        // =========================================================================
        // 3D 表现层：标本旋转展示、激光扫描环、磁盘插入动画与 256×180 CJK LCD 屏
        // =========================================================================

        private void RefreshSpecimenVisual()
        {
            if (!RuntimeServices.HasClient || specimenStageAnchor == null)
            {
                return;
            }
            if (string.Equals(_specimenPreviewItemName, _specimenUniqueName, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }
            if (_specimenPreviewObj != null)
            {
                UnityEngine.Object.Destroy(_specimenPreviewObj);
                _specimenPreviewObj = null;
            }
            _specimenPreviewItemName = _specimenUniqueName ?? string.Empty;
            if (string.IsNullOrEmpty(_specimenPreviewItemName))
            {
                return;
            }

            Item_Base spItem = ItemManager.GetItemByName(_specimenPreviewItemName);
            if (spItem != null && specimenStageAnchor != null)
            {
                MeshRenderer mr = IndustrialItemVisuals.CreateSlotVisual(
                    "SpecimenPreview",
                    specimenStageAnchor,
                    new Vector3(0f, 0.22f, 0f),
                    Quaternion.identity,
                    1.65f);
                if (mr != null)
                {
                    IndustrialItemVisuals.ApplyItemToSlot(mr, spItem.UniqueIndex, 0f);
                    _specimenPreviewObj = mr.gameObject;
                }
            }
        }

        private void RefreshStatusVisuals()
        {
            if (!RuntimeServices.HasClient)
            {
                return;
            }
            if (diskInsertedTransform != null)
            {
                diskInsertedTransform.gameObject.SetActive(_hasDisk);
            }

            bool powered = _switchOn && _isGridPowered && !_isGridTripped;

            Color ledColor;
            float ledStrength;
            if (!powered)
            {
                ledColor = new Color(0.14f, 0.16f, 0.18f, 1f);
                ledStrength = 0f;
            }
            else if (_activeJob == GeneEditorJobKind.Splice)
            {
                ledColor = new Color(0.24f, 0.72f, 1.0f, 1f);
                ledStrength = 3.2f;
            }
            else
            {
                ledColor = new Color(0.16f, 0.96f, 0.56f, 1f);
                ledStrength = 3.2f;
            }
            ApplyEmissive(statusLedRenderer, ledColor, ledStrength);

            Color diskColor = powered && _hasDisk
                ? (DiskTraitCount > 0 ? new Color(0.16f, 0.96f, 0.56f, 1f) : new Color(0.22f, 0.76f, 1.0f, 1f))
                : new Color(0.12f, 0.14f, 0.16f, 1f);
            ApplyEmissive(diskLedRenderer, diskColor, (powered && _hasDisk) ? 2.8f : 0f);

            if (scanRingRenderer != null)
            {
                if (!powered)
                {
                    ApplyEmissive(scanRingRenderer, new Color(0.10f, 0.14f, 0.14f, 1f), 0f);
                }
                else
                {
                    bool activeScan = _activeJob != GeneEditorJobKind.None;
                    Color ringCol = _activeJob == GeneEditorJobKind.Splice
                        ? new Color(0.32f, 0.66f, 1.0f, 1f)
                        : new Color(0.16f, 0.98f, 0.56f, 1f);
                    ApplyEmissive(scanRingRenderer, ringCol, activeScan ? 4.2f : (HasSpecimen ? 1.1f : 0f));
                }
            }
        }

        private void UpdateAnimations(float dt)
        {
            if (_specimenPreviewObj != null)
            {
                float rotSpeed = _activeJob != GeneEditorJobKind.None ? 140f : 28f;
                _specimenPreviewObj.transform.Rotate(Vector3.up, rotSpeed * dt, Space.Self);
            }

            if (scanRingRenderer != null && _scanRingBaseCaptured)
            {
                if (_activeJob != GeneEditorJobKind.None && _isGridPowered && _switchOn)
                {
                    float offset = Mathf.Sin(Time.time * 4.5f) * 0.16f;
                    scanRingRenderer.transform.localPosition = _scanRingBaseLocalPos + new Vector3(0f, offset, 0f);
                }
                else
                {
                    scanRingRenderer.transform.localPosition = Vector3.Lerp(
                        scanRingRenderer.transform.localPosition,
                        _scanRingBaseLocalPos,
                        dt * 6f);
                }
            }

            if (diskInsertedTransform != null && _diskBaseCaptured && _hasDisk)
            {
                float targetZOffset = _activeJob != GeneEditorJobKind.None ? -0.025f : 0f;
                Vector3 targetPos = _diskInsertedBaseLocalPos + new Vector3(0f, 0f, targetZOffset);
                diskInsertedTransform.localPosition = Vector3.Lerp(diskInsertedTransform.localPosition, targetPos, dt * 8f);
            }
        }

        private static void ApplyEmissive(Renderer r, Color col, float strength)
        {
            if (r == null || r.material == null)
            {
                return;
            }
            r.material.color = col;
            if (strength <= 0.001f)
            {
                r.material.SetColor("_EmissionColor", Color.black);
            }
            else
            {
                r.material.EnableKeyword("_EMISSION");
                r.material.SetColor("_EmissionColor", col * strength);
            }
        }

        private void InitScreenSurface()
        {
            if (!RuntimeServices.HasClient || _screenTex != null)
            {
                return;
            }
            if (screenRenderer == null)
            {
                Transform live = transform.Find("VisualRoot/GeneEditor_LiveScreen");
                if (live != null)
                {
                    screenRenderer = live.GetComponent<Renderer>();
                }
            }
            if (screenRenderer == null)
            {
                return;
            }

            _screenTex = new Texture2D(ScreenW, ScreenH, TextureFormat.RGBA32, false);
            _screenTex.filterMode = FilterMode.Point;
            _screenTex.wrapMode = TextureWrapMode.Clamp;
            _screenPx = new Color32[ScreenW * ScreenH];

            Material mat = screenRenderer.material;
            if (mat != null)
            {
                mat.color = Color.white;
                mat.mainTexture = _screenTex;
                if (mat.HasProperty("_EmissionMap"))
                {
                    mat.SetTexture("_EmissionMap", _screenTex);
                    mat.SetColor("_EmissionColor", new Color(0.88f, 1.0f, 0.92f, 1f));
                    mat.EnableKeyword("_EMISSION");
                }
            }
            RenderScreen();
            _screenDirty = false;
        }

        private void RenderScreen()
        {
            if (_screenTex == null || _screenPx == null)
            {
                return;
            }

            bool powered = _switchOn && _isGridPowered && !_isGridTripped;
            Material scrMat = screenRenderer != null ? screenRenderer.material : null;
            if (!powered)
            {
                Color32 offPx = new Color32(6, 9, 10, 255);
                for (int i = 0; i < _screenPx.Length; i++)
                {
                    _screenPx[i] = offPx;
                }
                if (scrMat != null)
                {
                    scrMat.color = new Color(0.10f, 0.12f, 0.14f, 1f);
                    if (scrMat.HasProperty("_EmissionColor"))
                    {
                        scrMat.SetColor("_EmissionColor", Color.black);
                    }
                }
                _screenTex.SetPixels32(_screenPx);
                _screenTex.Apply(false, false);
                return;
            }

            if (scrMat != null)
            {
                scrMat.color = Color.white;
                if (scrMat.HasProperty("_EmissionColor"))
                {
                    scrMat.EnableKeyword("_EMISSION");
                    scrMat.SetColor("_EmissionColor", new Color(0.88f, 1.0f, 0.92f, 1f));
                }
            }

            Color32 bg = new Color32(10, 20, 18, 255);
            Color32 barBg = new Color32(16, 36, 30, 255);
            Color32 border = new Color32(42, 118, 92, 255);
            Color32 green = new Color32(82, 248, 160, 255);
            Color32 cyan = new Color32(96, 224, 255, 255);
            Color32 amber = new Color32(248, 198, 72, 255);
            Color32 red = new Color32(252, 88, 76, 255);
            Color32 dim = new Color32(138, 178, 166, 255);

            for (int i = 0; i < _screenPx.Length; i++)
            {
                _screenPx[i] = bg;
            }

            // 顶部标题栏
            FillRect(0, ScreenH - 24, ScreenW, 24, barBg);
            FillRect(0, ScreenH - 25, ScreenW, 1, border);
            PixelCanvasRenderer.DrawText(_screenPx, ScreenW, ScreenH, 6, ScreenH - 18, LocalizationStore.T("mfd.gene.title"), green, 1);

            string stateStr;
            Color32 stateCol;
            if (!_switchOn)
            {
                stateStr = LocalizationStore.T("mfd.gene.state.off");
                stateCol = dim;
            }
            else if (_isGridTripped)
            {
                stateStr = LocalizationStore.T("mfd.gene.state.tripped");
                stateCol = red;
            }
            else if (!_isGridPowered)
            {
                stateStr = LocalizationStore.T("mfd.gene.state.nopower");
                stateCol = amber;
            }
            else if (_activeJob == GeneEditorJobKind.Extract)
            {
                stateStr = LocalizationStore.T("mfd.gene.state.extracting");
                stateCol = green;
            }
            else if (_activeJob == GeneEditorJobKind.Splice)
            {
                stateStr = LocalizationStore.T("mfd.gene.state.splicing");
                stateCol = cyan;
            }
            else
            {
                stateStr = LocalizationStore.T("mfd.gene.state.ready");
                stateCol = green;
            }
            PixelCanvasRenderer.DrawTextRight(_screenPx, ScreenW, ScreenH, ScreenW - 6, ScreenH - 18, stateStr, stateCol, 1);

            // 标本区（上半部：标本名、净复杂度/不稳定度、可切换提取基因列表）
            GenePayload spGenes = ParseSpecimenPayload();
            GenePayload diskGenes = ParseDiskPayload();

            if (HasSpecimen)
            {
                PlantGeneProfile prof = PlantGeneCatalog.GetPlantProfile(_specimenUniqueName);
                string spTitle = prof != null ? prof.DisplayNameZh : _specimenUniqueName;
                PixelCanvasRenderer.DrawText(_screenPx, ScreenW, ScreenH, 6, 138,
                    LocalizationStore.T("mfd.gene.specimen", spTitle), cyan, 1);
                PixelCanvasRenderer.DrawTextRight(_screenPx, ScreenW, ScreenH, ScreenW - 6, 138,
                    LocalizationStore.T("mfd.gene.specimen_stats", spGenes.ComputeNetComplexity(), spGenes.Instability), amber, 1);

                List<GeneEntry> candidates = GeneEditorLogic.GetExtractableCandidates(_specimenUniqueName, spGenes);
                int maxRows = 3;
                for (int r = 0; r < maxRows && r < candidates.Count; r++)
                {
                    GeneEntry c = candidates[r];
                    GeneTraitDefinition def = PlantGeneCatalog.GetTraitDefinition(c.TraitId);
                    int stacks = spGenes.GetTraitStacks(c.TraitId);
                    string sign = (def != null && def.IsNegative) ? "-" : "+";
                    string deltaStr = def != null
                        ? (def.ComplexityDelta >= 0 ? ("+" + def.ComplexityDelta.ToString()) : def.ComplexityDelta.ToString())
                        : "0";
                    string stackStr = stacks > 0 ? (" x" + stacks.ToString()) : string.Empty;
                    string line = string.Format("{0}{1}({2}){3}",
                        sign,
                        def != null ? def.NameZh : c.TraitId.ToString(),
                        deltaStr,
                        stackStr);
                    Color32 rowCol = (def != null && def.IsNegative) ? amber : green;
                    PixelCanvasRenderer.DrawText(_screenPx, ScreenW, ScreenH, 6, 120 - r * 14, line, rowCol, 1);
                }
            }
            else if (_lastSpliceFailed)
            {
                PixelCanvasRenderer.DrawText(_screenPx, ScreenW, ScreenH, 6, 120,
                    LocalizationStore.T("mfd.gene.splice_failed"), red, 1);
            }
            else
            {
                PixelCanvasRenderer.DrawText(_screenPx, ScreenW, ScreenH, 6, 120,
                    LocalizationStore.T("mfd.gene.specimen_empty"), dim, 1);
            }

            FillRect(4, 74, ScreenW - 8, 1, border);

            // 数据盘区（下半部：单基因磁盘状态 + 实时预估写入成功率）
            if (_hasDisk)
            {
                if (!diskGenes.IsEmpty)
                {
                    GeneEntry e = diskGenes.Entries[0];
                    GeneTraitDefinition def = PlantGeneCatalog.GetTraitDefinition(e.TraitId);
                    string deltaStr = def != null
                        ? (def.ComplexityDelta >= 0 ? ("+" + def.ComplexityDelta.ToString()) : def.ComplexityDelta.ToString())
                        : "0";
                    Color32 diskCol = def != null && def.IsNegative ? amber : green;
                    PixelCanvasRenderer.DrawText(_screenPx, ScreenW, ScreenH, 6, 54,
                        LocalizationStore.T("mfd.gene.disk_loaded", def != null ? def.NameZh : e.TraitId.ToString(), deltaStr), diskCol, 1);

                    if (HasSpecimen)
                    {
                        float rate = GeneEditorLogic.ComputeSpliceSuccessRate(spGenes, e);
                        int pct = Mathf.RoundToInt(rate * 100f);
                        Color32 rateCol = pct >= 70 ? green : (pct >= 40 ? amber : red);
                        PixelCanvasRenderer.DrawText(_screenPx, ScreenW, ScreenH, 6, 36,
                            LocalizationStore.T("mfd.gene.success_rate", pct), rateCol, 1);
                    }
                }
                else
                {
                    PixelCanvasRenderer.DrawText(_screenPx, ScreenW, ScreenH, 6, 50,
                        LocalizationStore.T("mfd.gene.disk_blank"), cyan, 1);
                }
            }
            else
            {
                PixelCanvasRenderer.DrawText(_screenPx, ScreenW, ScreenH, 6, 50,
                    LocalizationStore.T("mfd.gene.disk_empty"), dim, 1);
            }

            // 底部进度条
            FillRect(6, 8, ScreenW - 12, 10, new Color32(18, 30, 26, 255));
            if (_activeJob != GeneEditorJobKind.None)
            {
                int fillW = Mathf.RoundToInt((ScreenW - 14) * Mathf.Clamp01(_jobProgress));
                if (fillW > 0)
                {
                    FillRect(7, 9, fillW, 8, _activeJob == GeneEditorJobKind.Splice ? cyan : green);
                }
            }

            _screenTex.SetPixels32(_screenPx);
            _screenTex.Apply(false, false);
        }

        private void FillRect(int x, int y, int w, int h, Color32 col)
        {
            int x0 = x < 0 ? 0 : x;
            int y0 = y < 0 ? 0 : y;
            int x1 = x + w > ScreenW ? ScreenW : x + w;
            int y1 = y + h > ScreenH ? ScreenH : y + h;
            for (int py = y0; py < y1; py++)
            {
                int row = py * ScreenW;
                for (int px = x0; px < x1; px++)
                {
                    _screenPx[row + px] = col;
                }
            }
        }
    }
}
