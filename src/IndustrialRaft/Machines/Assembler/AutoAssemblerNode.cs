using System;
using System.Collections.Generic;
using IndustrialRaft.Client.Presenters;
using IndustrialRaft.Compat;
using IndustrialRaft.Core;
using IndustrialRaft.Machines.Assembler;
using IndustrialRaft.Systems;
using IndustrialRaft.Systems.Config;
using IndustrialRaft.Systems.Logistics;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Machines
{
    /// <summary>
    /// 工业自动组装机主控节点（29049，3×2 甲板，TypeId = "ASSM"）：
    /// - -Z 长边配 4 路独立传送带进料口（in_0..in_3，任意口通用接料，按当前配方分槽上限 20），对侧 +Z 长边中线配 1 路直通成品出料口（main_out）；
    /// - 右侧 +X 侧面操作面板配 320×256 3D 配方选择屏 + 独立电源/模式/翻页按键 + 手动料仓（无合并碰撞盒）；
    /// - 严格遵循 S-C 分离与 Action-Only HUD 规范。
    /// </summary>
    public sealed class AutoAssemblerNode : MonoBehaviour,
        IStatefulMachine, IWrenchInteractable, IMachineDisplayName, IPowerConsumerNode
    {
        public const string TypeId = "ASSM";
        private const float HostSyncIntervalSeconds = 0.8f;

        public PowerEndpointKind PowerKind { get { return PowerEndpointKind.AutoAssembler; } }
        public bool IsPowerNodePlaced { get { return _isPlaced; } }
        public Transform PowerNodeTransform { get { return transform; } }
        public bool CanResetPowerBreaker { get { return true; } }
        public bool HasDualPowerLeads { get { return true; } }
        public float CurrentPowerGridDemandW { get { return Logic.ComputeDemandPowerW(_isPlaced, _switchOn); } }
        public void SetGridPowerState(bool powered, bool tripped) { SetGridState(powered, tripped); }
        public Vector3 GetPowerWorldCenter() { return GetCableBaseWorldPosition(); }
        public Vector3 GetPowerCableBaseWorldPosition() { return GetCableBaseWorldPosition(); }
        public void GetPowerTerminalPositions(Vector3 towardWorldPoint, out Vector3 posRed, out Vector3 posBlue, out Vector3 posJunction, out Vector3 exitDir)
        {
            Transform t = transform;
            posRed = t.TransformPoint(new Vector3(2.14f, 0.30f, -0.15f));
            posBlue = t.TransformPoint(new Vector3(2.14f, 0.30f, 0.15f));
            posJunction = t.TransformPoint(new Vector3(2.22f, 0.22f, 0.00f));
            exitDir = (t.right - t.up * 0.20f).normalized;
        }

        // 客户端视觉引用（由 ClientPrefabVisualDecorator.AssemblerAndNet.cs 绑定）
        public Renderer screenRenderer;
        public Renderer statusLedRenderer;
        public Transform gantryHeadTransform;
        public Transform assemblyArmTransform;
        public Transform toolSpindleTransform;
        public Transform driveFlywheelTransform;
        public Transform progressBarTransform;
        public Renderer workTipGlowRenderer;
        public Light workLight;
        public MeshRenderer outputItemPreviewSlot;

        private AutoAssemblerLogic _logic;
        private bool _isPlaced;
        private bool _switchOn = true;
        private bool _isPowered;
        private bool _isGridTripped;
        private float _lastReportedDemandW = -1f;
        private float _hostSyncTimer;
        private float _animTime;
        private float _spindleSpeedDeg;
        private float _flywheelSpeedDeg;
        private int _lastPreviewItemIndex = -1;

        private readonly List<AutomationPortNode> _inputPorts = new List<AutomationPortNode>();
        private AutomationPortNode _outputPort;
        private AutoAssemblerScreenPresenter _screenPresenter;
        private Material _statusLedMat;
        private Material _workTipGlowMat;
        private Vector3 _gantryBasePos;
        private Vector3 _armBasePos;
        private bool _animBasesCaptured;

        public string MachineTypeId { get { return TypeId; } }
        public string MachineDisplayName { get { return LocalizationStore.T("item.auto_assembler.name"); } }
        public bool IsPlaced { get { return _isPlaced; } }
        public Transform MachineTransform { get { return transform; } }
        public bool IsWrenchTargetActive { get { return _isPlaced; } }

        public bool IsSwitchOn { get { return _switchOn; } }
        public bool IsPowered { get { return _isPowered; } }
        public bool IsGridTripped { get { return _isGridTripped; } }
        public bool IsScreenInteractive { get { return _isPlaced && _switchOn && _isPowered && !_isGridTripped; } }

        public AutoAssemblerLogic Logic
        {
            get
            {
                if (_logic == null)
                {
                    _logic = new AutoAssemblerLogic();
                }
                return _logic;
            }
        }

        public Vector3 GetCableBaseWorldPosition()
        {
            return transform.TransformPoint(new Vector3(2.22f, DeckCableNode.CableCenterHeight, 0f));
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
            Logic.EnsureValidSelection();

            if (!RuntimeServices.IsServerOnly)
            {
                ResolveVisualPartsIfNeeded();
                if (statusLedRenderer != null && _statusLedMat == null)
                {
                    _statusLedMat = statusLedRenderer.material;
                }
                if (workTipGlowRenderer != null && _workTipGlowMat == null)
                {
                    _workTipGlowMat = workTipGlowRenderer.material;
                }
                if (!_animBasesCaptured)
                {
                    if (gantryHeadTransform != null) _gantryBasePos = gantryHeadTransform.localPosition;
                    if (assemblyArmTransform != null) _armBasePos = assemblyArmTransform.localPosition;
                    _animBasesCaptured = true;
                }
                if (outputItemPreviewSlot == null)
                {
                    Transform existing = transform.Find("AssemblerOutputPreview");
                    if (existing != null)
                    {
                        outputItemPreviewSlot = existing.GetComponent<MeshRenderer>();
                    }
                    else
                    {
                        outputItemPreviewSlot = IndustrialItemVisuals.CreateSlotVisual(
                            "AssemblerOutputPreview", transform, new Vector3(0f, 0.72f, 1.18f), Quaternion.identity, 0.90f);
                    }
                }

                _screenPresenter = GetComponent<AutoAssemblerScreenPresenter>();
                if (_screenPresenter == null)
                {
                    _screenPresenter = gameObject.AddComponent<AutoAssemblerScreenPresenter>();
                }
                _screenPresenter.Bind(this);
            }

            BindAutomationPorts();
            PowerGridManager.RegisterNode(this);
            MachineStateRegistry.Register(this);
            UpdateVisuals(0f);
        }

        private void OnDestroy()
        {
            if (_isPlaced)
            {
                UnbindAutomationPorts();
                MachineStateRegistry.Unregister(this);
                PowerGridManager.UnregisterNode(this);
            }
        }

        private void BindAutomationPorts()
        {
            _inputPorts.Clear();
            _outputPort = null;

            AutomationPortNode[] ports = GetComponentsInChildren<AutomationPortNode>(true);
            if (ports == null || ports.Length == 0)
            {
                return;
            }

            IItemPortHandler inHandler = new DelegateItemPortHandler(CanAcceptPortInput, TryPushPortInput, null, null);
            IItemPortHandler outHandler = new DelegateItemPortHandler(null, null, PeekPortOutput, TryPullPortOutput);

            for (int i = 0; i < ports.Length; i++)
            {
                AutomationPortNode port = ports[i];
                if (port == null) continue;
                if (port.AcceptsInput)
                {
                    _inputPorts.Add(port);
                    port.BindAndActivate(this, inHandler, IsPortItemInProcessingScope);
                }
                else if (port.ProvidesOutput && _outputPort == null)
                {
                    _outputPort = port;
                    port.BindAndActivate(this, outHandler);
                }
            }
        }

        private void UnbindAutomationPorts()
        {
            for (int i = 0; i < _inputPorts.Count; i++)
            {
                if (_inputPorts[i] != null)
                {
                    _inputPorts[i].Deactivate();
                }
            }
            _inputPorts.Clear();
            if (_outputPort != null)
            {
                _outputPort.Deactivate();
                _outputPort = null;
            }
        }

        private bool IsPortItemInProcessingScope(int itemIndex)
        {
            if (itemIndex <= 0)
            {
                return false;
            }
            Item_Base item = ItemManager.GetItemByIndex(itemIndex);
            if (item == null)
            {
                return false;
            }
            return Logic.IsItemInProcessingScope(item.UniqueName);
        }

        private bool CanAcceptPortInput(int itemIndex)
        {
            if (!_isPlaced || itemIndex <= 0)
            {
                return false;
            }
            Item_Base item = ItemManager.GetItemByIndex(itemIndex);
            if (item == null)
            {
                return false;
            }
            return Logic.CanAcceptInput(item.UniqueName);
        }

        private int TryPushPortInput(int itemIndex, int maxCount)
        {
            if (!RaftGameFacade.IsHost || !_isPlaced || itemIndex <= 0 || maxCount <= 0)
            {
                return 0;
            }
            Item_Base item = ItemManager.GetItemByIndex(itemIndex);
            if (item == null)
            {
                return 0;
            }
            int added = Logic.TryInsertInput(item.UniqueName, maxCount);
            if (added > 0)
            {
                NotifyDemandMaybeChanged();
                MarkScreenDirty();
                IndustrialNetworkSync.BroadcastMachineState(this);
            }
            return added;
        }

        private int ResolveOutputItemIndex()
        {
            if (Logic.OutputCount <= 0 || string.IsNullOrEmpty(Logic.OutputItemName))
            {
                return 0;
            }
            Item_Base item = ItemManager.GetItemByName(Logic.OutputItemName);
            return item != null ? item.UniqueIndex : 0;
        }

        private int PeekPortOutput(int filterItemIndex)
        {
            if (!_isPlaced)
            {
                return 0;
            }
            int availIdx = ResolveOutputItemIndex();
            if (availIdx <= 0)
            {
                return 0;
            }
            if (filterItemIndex > 0 && filterItemIndex != availIdx)
            {
                return 0;
            }
            return availIdx;
        }

        private bool TryPullPortOutput(int filterItemIndex, out int outItemIndex, out int outCount)
        {
            outItemIndex = 0;
            outCount = 0;
            if (!RaftGameFacade.IsHost || !_isPlaced)
            {
                return false;
            }
            int availIdx = ResolveOutputItemIndex();
            if (availIdx <= 0)
            {
                return false;
            }
            if (filterItemIndex > 0 && filterItemIndex != availIdx)
            {
                return false;
            }
            string takenName;
            int taken = Logic.TryTakeOutput(1, out takenName);
            if (taken > 0)
            {
                outItemIndex = availIdx;
                outCount = taken;
                NotifyDemandMaybeChanged();
                MarkScreenDirty();
                IndustrialNetworkSync.BroadcastMachineState(this);
                return true;
            }
            return false;
        }

        private void Update()
        {
            if (!_isPlaced)
            {
                return;
            }
            float dt = Time.deltaTime;
            if (dt <= 0f)
            {
                return;
            }

            if (RaftGameFacade.IsHost || RuntimeServices.IsServerOnly)
            {
                bool canRun = _switchOn && _isPowered && !_isGridTripped;
                bool changed = Logic.Tick(dt, canRun);
                NotifyDemandMaybeChanged();

                if (changed)
                {
                    MarkScreenDirty();
                    IndustrialNetworkSync.BroadcastMachineState(this);
                    _hostSyncTimer = 0f;
                }
                else if (Logic.IsCrafting)
                {
                    _hostSyncTimer += dt;
                    if (_hostSyncTimer >= HostSyncIntervalSeconds)
                    {
                        _hostSyncTimer = 0f;
                        IndustrialNetworkSync.BroadcastMachineState(this);
                    }
                }
            }

            if (!RuntimeServices.IsServerOnly)
            {
                UpdateVisuals(dt);
            }
        }

        public void SetGridState(bool powered, bool tripped)
        {
            if (_isPowered != powered || _isGridTripped != tripped)
            {
                _isPowered = powered;
                _isGridTripped = tripped;
                MarkScreenDirty();
            }
        }

        private void NotifyDemandMaybeChanged()
        {
            float d = CurrentPowerGridDemandW;
            if (Mathf.Abs(d - _lastReportedDemandW) > 0.1f)
            {
                _lastReportedDemandW = d;
            }
        }

        private void MarkScreenDirty()
        {
            if (_screenPresenter != null)
            {
                _screenPresenter.MarkDirty();
            }
        }

        private void ResolveVisualPartsIfNeeded()
        {
            if (RuntimeServices.IsServerOnly)
            {
                return;
            }
            Transform vr = transform.Find("VisualRoot");
            if (vr == null)
            {
                return;
            }
            if (gantryHeadTransform == null)
            {
                gantryHeadTransform = vr.Find("GantryHeadPivot");
                if (gantryHeadTransform == null) gantryHeadTransform = vr.Find("GantryHead");
            }
            if (assemblyArmTransform == null && gantryHeadTransform != null)
            {
                assemblyArmTransform = gantryHeadTransform.Find("AssemblyArmPivot");
                if (assemblyArmTransform == null) assemblyArmTransform = gantryHeadTransform.Find("AssemblyArm");
            }
            if (toolSpindleTransform == null && assemblyArmTransform != null)
            {
                toolSpindleTransform = assemblyArmTransform.Find("ToolSpindlePivot");
            }
            if (driveFlywheelTransform == null)
            {
                driveFlywheelTransform = vr.Find("DriveFlywheelPivot");
            }
            if (progressBarTransform == null)
            {
                progressBarTransform = vr.Find("ProgressBarPivot");
                if (progressBarTransform == null) progressBarTransform = vr.Find("ProgressBar");
            }
            if (screenRenderer == null)
            {
                Transform scTr = vr.Find("Assm_RecipeScreen");
                if (scTr == null) scTr = vr.Find("RecipeScreenQuad");
                if (scTr != null) screenRenderer = scTr.GetComponent<Renderer>();
            }
            if (statusLedRenderer == null)
            {
                Transform ledTr = vr.Find("Assm_StatusLed");
                if (ledTr == null) ledTr = vr.Find("StatusLed");
                if (ledTr != null) statusLedRenderer = ledTr.GetComponent<Renderer>();
            }
            if (workTipGlowRenderer == null && toolSpindleTransform != null)
            {
                Transform tipTr = toolSpindleTransform.Find("Assm_WorkTipGlow");
                if (tipTr != null) workTipGlowRenderer = tipTr.GetComponent<Renderer>();
            }
            if (workLight == null && assemblyArmTransform != null)
            {
                Transform lightTr = assemblyArmTransform.Find("WorkSparkLight");
                if (lightTr != null) workLight = lightTr.GetComponent<Light>();
            }
        }

        private void UpdateVisuals(float dt)
        {
            bool working = _switchOn && _isPowered && !_isGridTripped && Logic.IsCrafting;
            float speedMul = Logic.GetSpeedMultiplier();
            if (working)
            {
                _animTime += dt * speedMul;
            }

            float strokeDepth = 0f;
            if (_animBasesCaptured)
            {
                float returnLerp = dt > 0f ? Mathf.Clamp01(dt * 4.5f) : 1f;
                if (gantryHeadTransform != null)
                {
                    if (working)
                    {
                        float xOff = Mathf.Sin(_animTime * 2.1f) * 0.72f + Mathf.Sin(_animTime * 4.2f) * 0.08f;
                        Vector3 targetPos = _gantryBasePos + new Vector3(xOff, 0f, 0f);
                        gantryHeadTransform.localPosition = Vector3.Lerp(gantryHeadTransform.localPosition, targetPos, dt > 0f ? Mathf.Clamp01(dt * 12f) : 1f);
                    }
                    else
                    {
                        gantryHeadTransform.localPosition = Vector3.Lerp(gantryHeadTransform.localPosition, _gantryBasePos, returnLerp);
                    }
                }
                if (assemblyArmTransform != null)
                {
                    if (working)
                    {
                        float pulse = Mathf.Abs(Mathf.Sin(_animTime * 4.2f));
                        strokeDepth = Mathf.Pow(pulse, 1.85f);
                        float yOff = -strokeDepth * 0.24f;
                        Vector3 targetArm = _armBasePos + new Vector3(0f, yOff, 0f);
                        assemblyArmTransform.localPosition = Vector3.Lerp(assemblyArmTransform.localPosition, targetArm, dt > 0f ? Mathf.Clamp01(dt * 16f) : 1f);
                    }
                    else
                    {
                        assemblyArmTransform.localPosition = Vector3.Lerp(assemblyArmTransform.localPosition, _armBasePos, returnLerp);
                    }
                }
            }

            float targetSpindleDeg = working ? (680f * speedMul) : 0f;
            float targetFlywheelDeg = working ? (240f * speedMul) : 0f;
            float spinRamp = dt > 0f ? Mathf.Clamp01(dt * 5.0f) : 1f;
            _spindleSpeedDeg = Mathf.Lerp(_spindleSpeedDeg, targetSpindleDeg, spinRamp);
            _flywheelSpeedDeg = Mathf.Lerp(_flywheelSpeedDeg, targetFlywheelDeg, spinRamp);

            if (toolSpindleTransform != null && _spindleSpeedDeg > 0.5f && dt > 0f)
            {
                toolSpindleTransform.Rotate(0f, _spindleSpeedDeg * dt, 0f, Space.Self);
            }
            if (driveFlywheelTransform != null && _flywheelSpeedDeg > 0.5f && dt > 0f)
            {
                driveFlywheelTransform.Rotate(0f, 0f, _flywheelSpeedDeg * dt, Space.Self);
            }

            if (workLight != null)
            {
                if (working)
                {
                    float flicker = 0.72f + 0.28f * Mathf.Sin(Time.time * 38f) * Mathf.Cos(Time.time * 23f);
                    float intensity = (0.45f + strokeDepth * 1.45f) * flicker;
                    workLight.enabled = true;
                    workLight.intensity = intensity;
                    workLight.color = Color.Lerp(new Color(0.28f, 0.88f, 1.0f), new Color(1.0f, 0.78f, 0.34f), strokeDepth * 0.65f);
                }
                else if (workLight.enabled)
                {
                    workLight.enabled = false;
                }
            }

            if (_workTipGlowMat != null)
            {
                Color tipCol = working
                    ? Color.Lerp(new Color(0.22f, 0.88f, 1.0f), new Color(1.0f, 0.82f, 0.38f), strokeDepth * 0.6f)
                    : new Color(0.14f, 0.22f, 0.26f);
                _workTipGlowMat.color = tipCol;
                if (_workTipGlowMat.HasProperty("_EmissionColor"))
                {
                    _workTipGlowMat.EnableKeyword("_EMISSION");
                    _workTipGlowMat.SetColor("_EmissionColor", working ? tipCol * (1.2f + strokeDepth * 1.6f) : Color.black);
                }
            }

            if (progressBarTransform != null)
            {
                float p = Logic.ProgressNormalized;
                Vector3 s = progressBarTransform.localScale;
                s.x = Mathf.Max(0.02f, p);
                progressBarTransform.localScale = s;
                progressBarTransform.gameObject.SetActive(_switchOn && _isPowered && !_isGridTripped && p > 0.001f);
            }

            if (_statusLedMat != null)
            {
                Color c;
                if (_isGridTripped)
                {
                    float blink = Mathf.PingPong(Time.time * 4.5f, 1f);
                    c = Color.Lerp(new Color(0.95f, 0.16f, 0.10f), new Color(1.0f, 0.56f, 0.10f), blink);
                }
                else if (!_switchOn || !_isPowered)
                {
                    c = new Color(0.18f, 0.20f, 0.22f);
                }
                else if (working)
                {
                    c = new Color(0.16f, 0.96f, 0.58f);
                }
                else
                {
                    c = new Color(0.96f, 0.76f, 0.18f);
                }
                _statusLedMat.color = c;
                if (_statusLedMat.HasProperty("_EmissionColor"))
                {
                    _statusLedMat.EnableKeyword("_EMISSION");
                    _statusLedMat.SetColor("_EmissionColor", (_switchOn && _isPowered) || _isGridTripped ? c * 1.15f : Color.black);
                }
            }

            if (outputItemPreviewSlot != null)
            {
                int outIdx = ResolveOutputItemIndex();
                if (outIdx != _lastPreviewItemIndex)
                {
                    _lastPreviewItemIndex = outIdx;
                    if (outIdx > 0)
                    {
                        IndustrialItemVisuals.ApplyItemToSlot(outputItemPreviewSlot, outIdx);
                        outputItemPreviewSlot.gameObject.SetActive(true);
                    }
                    else
                    {
                        outputItemPreviewSlot.gameObject.SetActive(false);
                    }
                }
            }
        }

        // =========================================================================
        // 物理交互（严格 Action-Only HUD，无合并按键碰撞盒）
        // =========================================================================
        public void HandleControlRayEnter(string controlId) { }

        public void HandleControlRayExit(string controlId)
        {
            RaftGameFacade.HideHud();
        }

        public void HandleControlIsRayed(string controlId, Transform zoneTransform)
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

            Item_Base inHand = RaftGameFacade.GetSelectedHotbarItem(localPlayer);
            if (inHand != null && inHand.UniqueName == PluginInfo.ItemNameCableConnector)
            {
                return;
            }

            if (controlId == "PowerToggle")
            {
                RaftGameFacade.ShowInteractPrompt(LocalizationStore.T(_switchOn ? "hud.assembler.power_off" : "hud.assembler.power_on"), localPlayer);
                if (RaftGameFacade.IsButtonDown("Interact"))
                {
                    string fb;
                    IndustrialNetworkSync.RequestMachineCommand(this, "toggle_power", null, out fb);
                }
                return;
            }

            if (controlId == "ModeCycle")
            {
                RaftGameFacade.ShowInteractPrompt(LocalizationStore.T("hud.assembler.mode_cycle"), localPlayer);
                if (RaftGameFacade.IsButtonDown("Interact"))
                {
                    string fb;
                    IndustrialNetworkSync.RequestMachineCommand(this, "cycle_mode", null, out fb);
                }
                return;
            }

            if (controlId == "RecipePrev")
            {
                RaftGameFacade.ShowInteractPrompt(LocalizationStore.T("hud.assembler.recipe_prev"), localPlayer);
                if (RaftGameFacade.IsButtonDown("Interact"))
                {
                    string fb;
                    IndustrialNetworkSync.RequestMachineCommand(this, "recipe_prev", null, out fb);
                }
                return;
            }

            if (controlId == "RecipeNext")
            {
                RaftGameFacade.ShowInteractPrompt(LocalizationStore.T("hud.assembler.recipe_next"), localPlayer);
                if (RaftGameFacade.IsButtonDown("Interact"))
                {
                    string fb;
                    IndustrialNetworkSync.RequestMachineCommand(this, "recipe_next", null, out fb);
                }
                return;
            }

            if (controlId == "RecipeScreen")
            {
                int hitRecipe;
                if (IsScreenInteractive && TryRaycastScreenRecipe(zoneTransform, out hitRecipe))
                {
                    RaftGameFacade.ShowInteractPrompt(LocalizationStore.T("hud.assembler.select_recipe"), localPlayer);
                    if (RaftGameFacade.IsButtonDown("Interact"))
                    {
                        Dictionary<string, string> args = new Dictionary<string, string>();
                        args["idx"] = hitRecipe.ToString(System.Globalization.CultureInfo.InvariantCulture);
                        string fb;
                        IndustrialNetworkSync.RequestMachineCommand(this, "select_recipe", args, out fb);
                    }
                    return;
                }
                RaftGameFacade.HideHud();
                return;
            }

            if (controlId == "InputBay")
            {
                if (inHand != null && Logic.CanAcceptInput(inHand.UniqueName))
                {
                    string prompt = LocalizationStore.T("hud.assembler.insert_item", RaftGameFacade.GetItemDisplayName(inHand));
                    RaftGameFacade.ShowInteractPrompt(prompt, localPlayer);
                    if (RaftGameFacade.IsButtonDown("Interact"))
                    {
                        TryManualInsertHeldItem(localPlayer, inHand);
                    }
                    return;
                }
                RaftGameFacade.HideHud();
                return;
            }

            if (controlId == "OutputBay")
            {
                int outIdx = ResolveOutputItemIndex();
                if (outIdx > 0 && Logic.OutputCount > 0)
                {
                    Item_Base outItem = ItemManager.GetItemByIndex(outIdx);
                    string label = Logic.OutputCount + " " + RaftGameFacade.GetItemDisplayName(outItem);
                    RaftGameFacade.ShowInteractPrompt(LocalizationStore.T("hud.assembler.take_output", label), localPlayer);
                    if (RaftGameFacade.IsButtonDown("Interact"))
                    {
                        TryManualTakeOutput(localPlayer, outItem);
                    }
                    return;
                }
                RaftGameFacade.HideHud();
                return;
            }

            RaftGameFacade.HideHud();
        }

        private bool TryRaycastScreenRecipe(Transform zoneTransform, out int recipeIndex)
        {
            recipeIndex = -1;
            Camera cam = Camera.main;
            if (cam == null || zoneTransform == null)
            {
                return false;
            }
            BoxCollider bc = zoneTransform.GetComponent<BoxCollider>();
            if (bc == null)
            {
                return false;
            }
            Ray ray = new Ray(cam.transform.position, cam.transform.forward);
            RaycastHit hit;
            if (!bc.Raycast(ray, out hit, 4.5f))
            {
                return false;
            }
            Vector3 local = zoneTransform.InverseTransformPoint(hit.point) - bc.center;
            float w = bc.size.z > 0.01f ? bc.size.z : 1.0f;
            float h = bc.size.y > 0.01f ? bc.size.y : 0.8f;
            float u = 0.5f + (local.z / w);
            float v = 0.5f + (local.y / h);
            return Logic.TryHitTestScreen(u, v, out recipeIndex);
        }

        private void TryManualInsertHeldItem(Network_Player localPlayer, Item_Base held)
        {
            if (localPlayer == null || held == null || localPlayer.Inventory == null)
            {
                return;
            }
            if (!Logic.CanAcceptInput(held.UniqueName))
            {
                return;
            }
            int removed = VanillaInventoryCompat.TryRemoveExact(localPlayer.Inventory, held.UniqueIndex, 1);
            if (removed <= 0)
            {
                return;
            }
            Dictionary<string, string> args = new Dictionary<string, string>();
            args["item"] = held.UniqueName;
            args["cnt"] = removed.ToString(System.Globalization.CultureInfo.InvariantCulture);
            string fb;
            if (!IndustrialNetworkSync.RequestMachineCommand(this, "insert_item", args, out fb))
            {
                VanillaInventoryCompat.TryAddExact(localPlayer.Inventory, held.UniqueIndex, removed);
            }
        }

        private void TryManualTakeOutput(Network_Player localPlayer, Item_Base outItem)
        {
            if (localPlayer == null || outItem == null || localPlayer.Inventory == null)
            {
                return;
            }
            int countToTake = Logic.OutputCount;
            if (countToTake <= 0)
            {
                return;
            }
            Dictionary<string, string> args = new Dictionary<string, string>();
            args["cnt"] = countToTake.ToString(System.Globalization.CultureInfo.InvariantCulture);
            string fb;
            if (IndustrialNetworkSync.RequestMachineCommand(this, "take_output", args, out fb))
            {
                VanillaInventoryCompat.TryAddExact(localPlayer.Inventory, outItem.UniqueIndex, countToTake);
            }
        }

        // =========================================================================
        // IWrenchInteractable / IStatefulMachine
        // =========================================================================
        public bool HandleWrenchLeftClick(out string toastMessage)
        {
            if (_isGridTripped)
            {
                return IndustrialNetworkSync.RequestBreakerReset(PowerEndpoint.FromNode(this), out toastMessage);
            }
            return IndustrialNetworkSync.RequestMachineCommand(this, "cycle_mode", null, out toastMessage);
        }

        public void WriteState(Dictionary<string, string> data)
        {
            data["on"] = _switchOn ? "1" : "0";
            Logic.WriteState(data);
        }

        public void ApplyState(Dictionary<string, string> data)
        {
            if (data == null)
            {
                return;
            }
            string raw;
            if (data.TryGetValue("on", out raw))
            {
                _switchOn = raw != "0";
            }
            Logic.ApplyState(data);
            NotifyDemandMaybeChanged();
            MarkScreenDirty();
            if (!RuntimeServices.IsServerOnly)
            {
                UpdateVisuals(0f);
            }
        }

        public bool ExecuteHostCommand(string command, Dictionary<string, string> args, out string feedback)
        {
            feedback = string.Empty;
            if (command == "toggle_power")
            {
                _switchOn = !_switchOn;
                NotifyDemandMaybeChanged();
                MarkScreenDirty();
                return true;
            }
            if (command == "cycle_mode")
            {
                Logic.CycleOperatingMode();
                NotifyDemandMaybeChanged();
                MarkScreenDirty();
                return true;
            }
            if (command == "recipe_prev")
            {
                if (Logic.StepRecipe(-1))
                {
                    NotifyDemandMaybeChanged();
                    MarkScreenDirty();
                    return true;
                }
                return false;
            }
            if (command == "recipe_next")
            {
                if (Logic.StepRecipe(1))
                {
                    NotifyDemandMaybeChanged();
                    MarkScreenDirty();
                    return true;
                }
                return false;
            }
            if (command == "select_recipe")
            {
                string raw;
                int idx;
                if (args != null && args.TryGetValue("idx", out raw)
                    && int.TryParse(raw, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out idx))
                {
                    if (Logic.SelectRecipeByIndex(idx))
                    {
                        NotifyDemandMaybeChanged();
                        MarkScreenDirty();
                        return true;
                    }
                }
                return false;
            }
            if (command == "insert_item")
            {
                string itemName;
                string cntRaw;
                int cnt;
                if (args != null
                    && args.TryGetValue("item", out itemName)
                    && args.TryGetValue("cnt", out cntRaw)
                    && int.TryParse(cntRaw, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out cnt))
                {
                    int added = Logic.TryInsertInput(itemName, cnt);
                    if (added > 0)
                    {
                        NotifyDemandMaybeChanged();
                        MarkScreenDirty();
                        return true;
                    }
                }
                return false;
            }
            if (command == "take_output")
            {
                string cntRaw;
                int cnt = 64;
                if (args != null && args.TryGetValue("cnt", out cntRaw))
                {
                    int parsed;
                    if (int.TryParse(cntRaw, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out parsed) && parsed > 0)
                    {
                        cnt = parsed;
                    }
                }
                string takenName;
                int taken = Logic.TryTakeOutput(cnt, out takenName);
                if (taken > 0)
                {
                    NotifyDemandMaybeChanged();
                    MarkScreenDirty();
                    return true;
                }
                return false;
            }
            return false;
        }
    }
}
