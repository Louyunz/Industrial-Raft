using System;
using System.Collections.Generic;
using IndustrialRaft.Core;
using IndustrialRaft.Items;
using IndustrialRaft.Systems;
using IndustrialRaft.Systems.Config;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Machines
{
    /// <summary>
    /// 工业工具充电站（额定 60W）：
    /// 1. 紧邻甲板电缆自动并网，也可使用电缆连接头接入底座正面红/蓝接线柱；
    /// 2. 手持电动工具按 E 即可放入磁感应充电槽（从电网实时取电 60W，约 6.7 秒从 0% 充至 100%）；
    /// 3. 充满后自动切换 0W 待机，随时按 E 取回当前电量的工具；
    /// 4. 完整支持本地存档持久化（IStatefulMachine）、房主权威联机同步与拆毁自动返还工具。
    /// </summary>
    public class ToolChargingStationNode : MonoBehaviour, IRaycastable, IStatefulMachine
    {
        public const string TypeId = "CHRG";

        public static float RatedPowerW
        {
            get
            {
                ToolChargingStationConfig cfg = GameConfigStore.GetToolChargingStationConfig();
                return cfg != null ? cfg.RatedPowerW : 0f;
            }
        }

        public static float ChargeRateFractionPerSec
        {
            get
            {
                ToolChargingStationConfig cfg = GameConfigStore.GetToolChargingStationConfig();
                return cfg != null ? cfg.ChargeRateFractionPerSec : 0f;
            }
        }

        public Renderer statusLedRenderer;
        public Renderer chargePadRenderer;
        public Renderer[] chargeBarRenderers;
        public Transform dockedToolMount;
        public Light chargingLight;
        public GameObject interactTriggerObject;

        private bool _isPlaced;
        private bool _isGridPowered;
        private bool _isGridTripped;
        private bool _isHovered;

        private int _dockedItemIndex;
        private float _dockedUsesFloat;
        private int _dockedMaxUses = 100;
        private string _dockedDisplayName = string.Empty;
        private GameObject _dockedVisualObj;
        private Vector3 _dockedBaseLocalPos;

        private Material _statusLedMat;
        private Material _chargePadMat;
        private Material[] _chargeBarMats;

        private string _feedbackMessage;
        private float _feedbackTimer;

        public string MachineTypeId
        {
            get { return TypeId; }
        }

        public Transform MachineTransform
        {
            get { return transform; }
        }

        public bool IsPlaced
        {
            get { return _isPlaced; }
        }

        public bool HasDockedTool
        {
            get { return _dockedItemIndex != 0; }
        }

        public int DockedItemIndex
        {
            get { return _dockedItemIndex; }
        }

        public int DockedUses
        {
            get
            {
                if (!HasDockedTool) return 0;
                return Mathf.Clamp(Mathf.FloorToInt(_dockedUsesFloat + 0.0001f), 1, Mathf.Max(1, _dockedMaxUses));
            }
        }

        public float DockedChargeRatio
        {
            get
            {
                if (!HasDockedTool || _dockedMaxUses <= 1) return 0f;
                return Mathf.Clamp01((DockedUses - 1f) / (float)(_dockedMaxUses - 1));
            }
        }

        public int DockedChargePercent
        {
            get { return Mathf.Clamp(Mathf.RoundToInt(DockedChargeRatio * 100f), 0, 100); }
        }

        public bool IsDockedToolFull
        {
            get { return HasDockedTool && DockedUses >= _dockedMaxUses; }
        }

        public bool IsDemandingPower
        {
            get { return _isPlaced && HasDockedTool && !IsDockedToolFull; }
        }

        public bool IsActivelyCharging
        {
            get { return IsDemandingPower && _isGridPowered && !_isGridTripped; }
        }

        private void Awake()
        {
            CacheMaterials();
            ApplyVisuals(Time.time);
        }

        private void CacheMaterials()
        {
            if (statusLedRenderer != null && _statusLedMat == null)
            {
                _statusLedMat = statusLedRenderer.material;
            }
            if (chargePadRenderer != null && _chargePadMat == null)
            {
                _chargePadMat = chargePadRenderer.material;
            }
            if (chargeBarRenderers != null && _chargeBarMats == null)
            {
                _chargeBarMats = new Material[chargeBarRenderers.Length];
                for (int i = 0; i < chargeBarRenderers.Length; i++)
                {
                    if (chargeBarRenderers[i] != null)
                    {
                        _chargeBarMats[i] = chargeBarRenderers[i].material;
                    }
                }
            }
        }

        public void OnBlockPlacedInterface()
        {
            RegisterIfNeeded();
        }

        public void OnBlockPlaced()
        {
            RegisterIfNeeded();
        }

        private void RegisterIfNeeded()
        {
            if (_isPlaced)
            {
                return;
            }
            _isPlaced = true;
            CacheMaterials();
            EnsureInteractTriggerLayer();
            PowerGridManager.RegisterToolChargingStation(this);
            MachineStateRegistry.Register(this);
            ApplyVisuals(Time.time);
        }

        private void OnDestroy()
        {
            // 若玩家拆除正在充电的充电站（非切换场景/读档），自动把槽内工具返还到背包避免丢失
            if (_isPlaced && HasDockedTool && !SaveAndLoad.IsGameLoading)
            {
                Network_Player localPlayer = ComponentManager<Network_Player>.Value;
                if (localPlayer != null && localPlayer.Inventory != null)
                {
                    Item_Base item = ItemManager.GetItemByIndex(_dockedItemIndex);
                    if (item != null)
                    {
                        ItemInstance inst = new ItemInstance(item, 1, DockedUses);
                        localPlayer.Inventory.AddItem(inst, true);
                    }
                }
            }

            if (_isPlaced)
            {
                MachineStateRegistry.Unregister(this);
                PowerGridManager.UnregisterToolChargingStation(this);
                _isPlaced = false;
            }
        }

        public void SetGridState(bool powered, bool tripped)
        {
            _isGridPowered = powered;
            _isGridTripped = tripped;
            ApplyVisuals(Time.time);
        }

        private void Update()
        {
            if (!_isPlaced)
            {
                return;
            }

            if (_feedbackTimer > 0f)
            {
                _feedbackTimer -= Time.deltaTime;
                if (_feedbackTimer <= 0f)
                {
                    _feedbackMessage = null;
                }
            }

            if (IsActivelyCharging && ChargeRateFractionPerSec > 0f)
            {
                bool wasFull = IsDockedToolFull;
                float rateUsesPerSec = Mathf.Max(0.01f, (_dockedMaxUses - 1) * ChargeRateFractionPerSec);
                _dockedUsesFloat = Mathf.Min((float)_dockedMaxUses, _dockedUsesFloat + rateUsesPerSec * Time.deltaTime);

                if (!wasFull && IsDockedToolFull)
                {
                    PowerGridManager.RecalculatePowerGrid(0f);
                }
            }

            if (_dockedVisualObj != null)
            {
                float bob = IsActivelyCharging ? (Mathf.Sin(Time.time * 4.5f) * 0.012f) : 0f;
                _dockedVisualObj.transform.localPosition = _dockedBaseLocalPos + new Vector3(0f, bob, 0f);
            }

            ApplyVisuals(Time.time);
        }

        private void SetDockedToolInternal(int itemIndex, int uses)
        {
            ClearDockedVisual();

            if (itemIndex == 0)
            {
                _dockedItemIndex = 0;
                _dockedUsesFloat = 0f;
                _dockedMaxUses = 100;
                _dockedDisplayName = string.Empty;
                return;
            }

            Item_Base item = ItemManager.GetItemByIndex(itemIndex);
            if (item == null || !ElectricToolSystem.IsElectricTool(item))
            {
                _dockedItemIndex = 0;
                _dockedUsesFloat = 0f;
                _dockedMaxUses = 100;
                _dockedDisplayName = string.Empty;
                return;
            }

            _dockedItemIndex = itemIndex;
            _dockedMaxUses = Mathf.Max(2, item.MaxUses);
            _dockedUsesFloat = Mathf.Clamp(uses, 1, _dockedMaxUses);
            _dockedDisplayName = (item.settings_Inventory != null && !string.IsNullOrEmpty(item.settings_Inventory.DisplayName))
                ? item.settings_Inventory.DisplayName
                : item.UniqueName;

            SpawnDockedVisual(ElectricToolSystem.GetToolKind(item));
        }

        private void ClearDockedVisual()
        {
            if (_dockedVisualObj != null)
            {
                Destroy(_dockedVisualObj);
                _dockedVisualObj = null;
            }
        }

        private void SpawnDockedVisual(ElectricToolKind kind)
        {
            if (dockedToolMount == null || kind == ElectricToolKind.None)
            {
                return;
            }

            GameObject holder = new GameObject("DockedToolVisual");
            holder.transform.SetParent(dockedToolMount, false);

            // 让 4 件工具平稳横卧在感应充电支架上方
            switch (kind)
            {
                case ElectricToolKind.Knife:
                    _dockedBaseLocalPos = new Vector3(0f, 0.01f, 0f);
                    holder.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
                    holder.transform.localScale = Vector3.one * 0.72f;
                    break;
                case ElectricToolKind.Axe:
                    _dockedBaseLocalPos = new Vector3(0f, 0.02f, 0f);
                    holder.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
                    holder.transform.localScale = Vector3.one * 0.68f;
                    break;
                case ElectricToolKind.Shovel:
                    _dockedBaseLocalPos = new Vector3(0.06f, 0.01f, 0f);
                    holder.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
                    holder.transform.localScale = Vector3.one * 0.44f;
                    break;
                case ElectricToolKind.Bow:
                    _dockedBaseLocalPos = new Vector3(0f, 0.04f, 0f);
                    holder.transform.localRotation = Quaternion.Euler(90f, 0f, 90f);
                    holder.transform.localScale = Vector3.one * 0.65f;
                    break;
            }
            holder.transform.localPosition = _dockedBaseLocalPos;

            ElectricToolSystem.PopulateToolPreviewModel(kind, holder.transform);
            _dockedVisualObj = holder;
        }

        public void WriteState(Dictionary<string, string> data)
        {
            data["tool"] = _dockedItemIndex.ToString();
            data["uses"] = DockedUses.ToString();
        }

        public void ApplyState(Dictionary<string, string> data)
        {
            int toolIdx = IndustrialRaft.Compat.ItemRegistryCompat.RemapLegacyItemIndex(StateCodec.GetInt(data, "tool", 0));
            int uses = StateCodec.GetInt(data, "uses", 1);
            SetDockedToolInternal(toolIdx, uses);
            PowerGridManager.RecalculatePowerGrid(0f);
            ApplyVisuals(Time.time);
        }

        public bool ExecuteHostCommand(string command, Dictionary<string, string> args, out string feedback)
        {
            feedback = string.Empty;
            if (command == "dock")
            {
                if (HasDockedTool)
                {
                    feedback = LocalizationStore.T("hud.charger.slot_occupied");
                    return false;
                }
                int toolIdx = StateCodec.GetInt(args, "tool", 0);
                int uses = StateCodec.GetInt(args, "uses", 1);
                SetDockedToolInternal(toolIdx, uses);
                PowerGridManager.RecalculatePowerGrid(0f);
                ApplyVisuals(Time.time);
                feedback = LocalizationStore.T("hud.charger.docked", _dockedDisplayName, DockedChargePercent);
                return true;
            }
            if (command == "undock")
            {
                if (!HasDockedTool)
                {
                    feedback = LocalizationStore.T("hud.charger.slot_empty");
                    return false;
                }
                string name = _dockedDisplayName;
                int pct = DockedChargePercent;
                SetDockedToolInternal(0, 0);
                PowerGridManager.RecalculatePowerGrid(0f);
                ApplyVisuals(Time.time);
                feedback = LocalizationStore.T("hud.charger.undocked", name, pct);
                return true;
            }
            return false;
        }

        private void ApplyVisuals(float time)
        {
            CacheMaterials();

            bool charging = IsActivelyCharging;
            bool full = HasDockedTool && IsDockedToolFull;

            if (_statusLedMat != null)
            {
                Color c;
                float em;
                if (_isGridTripped)
                {
                    bool flash = Mathf.Sin(time * 14f) > 0f;
                    c = flash ? new Color(1.0f, 0.14f, 0.06f, 1f) : new Color(0.22f, 0.03f, 0.02f, 1f);
                    em = flash ? 2.4f : 0.15f;
                }
                else if (charging)
                {
                    float pulse = 0.70f + 0.30f * Mathf.Sin(time * 7.5f);
                    c = new Color(0.10f * pulse, 0.96f * pulse, 1.00f * pulse, 1f);
                    em = 2.0f;
                }
                else if (full)
                {
                    c = new Color(0.16f, 0.96f, 0.45f, 1f);
                    em = 1.6f;
                }
                else if (_isGridPowered)
                {
                    c = new Color(0.95f, 0.72f, 0.18f, 1f);
                    em = 0.75f;
                }
                else
                {
                    c = new Color(0.45f, 0.14f, 0.14f, 1f);
                    em = 0.2f;
                }

                _statusLedMat.color = c;
                if (_statusLedMat.HasProperty("_EmissionColor"))
                {
                    _statusLedMat.EnableKeyword("_EMISSION");
                    _statusLedMat.SetColor("_EmissionColor", c * em);
                }
            }

            if (_chargePadMat != null)
            {
                Color padColor;
                Color padEm;
                if (charging)
                {
                    float pulse = 0.75f + 0.25f * Mathf.Sin(time * 6f);
                    padColor = new Color(0.14f, 0.92f, 1.00f, 1f);
                    padEm = padColor * (1.8f * pulse);
                }
                else if (full)
                {
                    padColor = new Color(0.18f, 0.90f, 0.48f, 1f);
                    padEm = padColor * 0.9f;
                }
                else if (_isGridPowered && !_isGridTripped)
                {
                    padColor = new Color(0.12f, 0.44f, 0.52f, 1f);
                    padEm = padColor * 0.25f;
                }
                else
                {
                    padColor = new Color(0.14f, 0.18f, 0.20f, 1f);
                    padEm = Color.black;
                }
                _chargePadMat.color = padColor;
                if (_chargePadMat.HasProperty("_EmissionColor"))
                {
                    _chargePadMat.EnableKeyword("_EMISSION");
                    _chargePadMat.SetColor("_EmissionColor", padEm);
                }
            }

            if (chargingLight != null)
            {
                bool lightOn = charging || full;
                if (chargingLight.gameObject.activeSelf != lightOn)
                {
                    chargingLight.gameObject.SetActive(lightOn);
                }
                chargingLight.enabled = lightOn;
                if (charging)
                {
                    chargingLight.color = new Color(0.16f, 0.92f, 1.00f, 1f);
                    chargingLight.intensity = 1.4f + 0.4f * Mathf.Sin(time * 6f);
                }
                else if (full)
                {
                    chargingLight.color = new Color(0.20f, 0.95f, 0.50f, 1f);
                    chargingLight.intensity = 0.9f;
                }
            }

            if (_chargeBarMats != null && _chargeBarMats.Length > 0)
            {
                float ratio = HasDockedTool ? DockedChargeRatio : 0f;
                int litCount = HasDockedTool ? Mathf.CeilToInt(ratio * _chargeBarMats.Length) : 0;
                if (ratio <= 0.001f) litCount = 0;

                for (int i = 0; i < _chargeBarMats.Length; i++)
                {
                    Material mat = _chargeBarMats[i];
                    if (mat == null) continue;

                    bool lit = i < litCount;
                    Color barColor;
                    if (lit)
                    {
                        barColor = full
                            ? new Color(0.16f, 0.95f, 0.48f, 1f)
                            : new Color(0.14f, 0.90f, 1.00f, 1f);
                    }
                    else
                    {
                        barColor = new Color(0.14f, 0.16f, 0.20f, 1f);
                    }

                    mat.color = barColor;
                    if (mat.HasProperty("_EmissionColor"))
                    {
                        mat.EnableKeyword("_EMISSION");
                        mat.SetColor("_EmissionColor", lit ? barColor * 1.4f : Color.black);
                    }
                }
            }
        }

        private void EnsureInteractTriggerLayer()
        {
            if (interactTriggerObject == null)
            {
                return;
            }
            int mask = LayerMasks.MASK_RaycastInteractable.value;
            if (mask != 0)
            {
                for (int layer = 0; layer < 32; layer++)
                {
                    if ((mask & (1 << layer)) != 0)
                    {
                        interactTriggerObject.layer = layer;
                        return;
                    }
                }
            }
        }

        public void OnRayEnter()
        {
            _isHovered = true;
        }

        public void OnIsRayed()
        {
            if (!_isPlaced || CanvasHelper.ActiveMenu != MenuType.None)
            {
                return;
            }

            Network_Player localPlayer = ComponentManager<Network_Player>.Value;
            if (localPlayer == null || localPlayer.canvas == null || localPlayer.canvas.displayTextManager == null)
            {
                return;
            }

            Slot heldSlot;
            ItemInstance heldTool = ElectricToolSystem.GetHeldElectricTool(localPlayer, out heldSlot);

            if (!string.IsNullOrEmpty(_feedbackMessage))
            {
                IndustrialRaft.Compat.RaftGameFacade.ShowPlainPrompt(_feedbackMessage, localPlayer);
            }
            else if (HasDockedTool)
            {
                string stateText;
                if (IsDockedToolFull)
                {
                    stateText = LocalizationStore.T("hud.charger.state_full");
                }
                else if (_isGridTripped)
                {
                    stateText = LocalizationStore.T("hud.charger.state_tripped");
                }
                else if (_isGridPowered)
                {
                    stateText = LocalizationStore.T("hud.charger.state_charging", RatedPowerW);
                }
                else
                {
                    stateText = LocalizationStore.T("hud.charger.state_unpowered");
                }
                string prompt = LocalizationStore.T("hud.charger.prompt_docked", _dockedDisplayName, DockedChargePercent, stateText);
                IndustrialRaft.Compat.RaftGameFacade.ShowInteractPrompt(prompt, localPlayer);
            }
            else if (heldTool != null && ElectricToolSystem.NeedsCharge(heldTool))
            {
                string powerTag = _isGridPowered
                    ? LocalizationStore.T("hud.charger.power_on")
                    : LocalizationStore.T("hud.charger.power_off");
                string toolName = heldTool.baseItem.settings_Inventory != null ? heldTool.baseItem.settings_Inventory.DisplayName : heldTool.baseItem.UniqueName;
                string prompt = LocalizationStore.T("hud.charger.prompt_insert",
                    powerTag, toolName, ElectricToolSystem.GetChargePercent(heldTool));
                IndustrialRaft.Compat.RaftGameFacade.ShowInteractPrompt(prompt, localPlayer);
            }
            else if (_isGridTripped)
            {
                IndustrialRaft.Compat.RaftGameFacade.ShowPlainPrompt(LocalizationStore.T("hud.charger.prompt_tripped"), localPlayer);
            }
            else if (heldTool != null)
            {
                string prompt = LocalizationStore.T("hud.charger.prompt_held_full",
                    heldTool.baseItem.settings_Inventory != null ? heldTool.baseItem.settings_Inventory.DisplayName : heldTool.baseItem.UniqueName);
                IndustrialRaft.Compat.RaftGameFacade.ShowPlainPrompt(prompt, localPlayer);
            }
            else
            {
                string powerTag = _isGridPowered
                    ? LocalizationStore.T("hud.charger.power_standby")
                    : LocalizationStore.T("hud.charger.power_off");
                string prompt = LocalizationStore.T("hud.charger.prompt_empty", powerTag, RatedPowerW);
                IndustrialRaft.Compat.RaftGameFacade.ShowPlainPrompt(prompt, localPlayer);
            }

            if (MyInput.GetButtonDown("Interact"))
            {
                if (HasDockedTool)
                {
                    int toolIdx = _dockedItemIndex;
                    int uses = DockedUses;
                    string fb;
                    IndustrialNetworkSync.RequestMachineCommand(this, "undock", null, out fb);

                    Item_Base item = ItemManager.GetItemByIndex(toolIdx);
                    if (item != null && localPlayer.Inventory != null)
                    {
                        ItemInstance inst = new ItemInstance(item, 1, uses);
                        localPlayer.Inventory.AddItem(inst, true);
                    }
                    _feedbackMessage = !string.IsNullOrEmpty(fb) ? fb : LocalizationStore.T("hud.charger.undocked_short");
                    _feedbackTimer = 2.0f;
                }
                else if (heldTool != null && ElectricToolSystem.NeedsCharge(heldTool))
                {
                    int toolIdx = heldTool.baseItem.UniqueIndex;
                    int uses = heldTool.Uses;

                    Dictionary<string, string> args = new Dictionary<string, string>();
                    args["tool"] = toolIdx.ToString();
                    args["uses"] = uses.ToString();

                    string fb;
                    IndustrialNetworkSync.RequestMachineCommand(this, "dock", args, out fb);

                    heldSlot.SetItem(null);
                    if (localPlayer.Inventory != null && localPlayer.Inventory.hotbar != null)
                    {
                        localPlayer.Inventory.hotbar.ReselectCurrentSlot();
                    }

                    _feedbackMessage = !string.IsNullOrEmpty(fb) ? fb : LocalizationStore.T("hud.charger.docked_short");
                    _feedbackTimer = 2.0f;
                }
            }
        }

        public void OnRayExit()
        {
            if (!_isHovered)
            {
                return;
            }
            _isHovered = false;
            Network_Player localPlayer = ComponentManager<Network_Player>.Value;
            if (localPlayer != null && localPlayer.canvas != null && localPlayer.canvas.displayTextManager != null)
            {
                localPlayer.canvas.displayTextManager.HideDisplayTexts();
            }
        }
    }
}
