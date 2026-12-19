using System;
using System.Collections.Generic;
using IndustrialRaft.Core;
using IndustrialRaft.Systems;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Machines
{
    /// <summary>
    /// 通用工业矿物加工机节点（支持工业粉碎机、工业电弧炉，以及后续洗矿磁选机/化学电解槽）：
    /// 1. 紧邻甲板电缆自动并网，也可使用电缆连接头手动接入底座接线柱；
    /// 2. 仅在有原料待加工且输出缓冲未满时向电网请求额定功率，空闲/满仓自动 0W 待机；
    /// 3. 手持有效原料按 E 投入 1 个（Shift+E 一次投入最多 5 个），按 E 或 R 收取成品与副产物；
    /// 4. 完整实现 IStatefulMachine（本地存档持久化 + 房主权威联机同步）与拆毁自动返还物料。
    /// </summary>
    public class IndustrialProcessorNode : MonoBehaviour, IRaycastable, IStatefulMachine
    {
        public const int MaxInputQueue = 20;
        public const int MaxOutputBuffer = 40;
        public const int MaxByproductBuffer = 20;

        public ProcessorMachineKind machineKind = ProcessorMachineKind.OreCrusher;
        public string machineTypeId = "CRSH";
        public string displayName = "工业粉碎机";
        public float ratedPowerW = 80f;

        public Renderer statusLedRenderer;
        public Renderer chamberGlowRenderer;
        public Renderer[] progressBarRenderers;
        public Transform rollerPivotA;
        public Transform rollerPivotB;
        public Light workLight;
        public GameObject interactTriggerObject;

        private bool _isPlaced;
        private bool _isGridPowered;
        private bool _isGridTripped;
        private bool _isHovered;

        private int _inputItemIndex;
        private int _inputCount;
        private int _outputItemIndex;
        private int _outputCount;
        private int _byproductItemIndex;
        private int _byproductCount;
        private float _progressSeconds;

        private Material _statusLedMat;
        private Material _chamberGlowMat;
        private Material[] _progressBarMats;

        private string _feedbackMessage;
        private float _feedbackTimer;

        public string MachineTypeId
        {
            get { return machineTypeId; }
        }

        public Transform MachineTransform
        {
            get { return transform; }
        }

        public bool IsPlaced
        {
            get { return _isPlaced; }
        }

        public bool HasOutputReady
        {
            get { return _outputCount > 0 || _byproductCount > 0; }
        }

        public OreProcessingRecipe ActiveRecipe
        {
            get { return OreProcessingRecipes.FindRecipeByInputIndex(machineKind, _inputItemIndex); }
        }

        public bool CanProcessNextBatch
        {
            get
            {
                if (!_isPlaced || _inputItemIndex == 0 || _inputCount <= 0)
                {
                    return false;
                }
                OreProcessingRecipe recipe = ActiveRecipe;
                if (recipe == null || _inputCount < recipe.InputCount)
                {
                    return false;
                }
                int outIdx = recipe.ResolvedOutputIndex;
                if (outIdx == 0)
                {
                    return false;
                }
                if (_outputCount > 0 && _outputItemIndex != outIdx)
                {
                    return false;
                }
                if (_outputCount + recipe.OutputCount > MaxOutputBuffer)
                {
                    return false;
                }
                return true;
            }
        }

        public bool IsDemandingPower
        {
            get { return CanProcessNextBatch; }
        }

        public bool IsActivelyProcessing
        {
            get { return CanProcessNextBatch && _isGridPowered && !_isGridTripped; }
        }

        public float ProgressRatio
        {
            get
            {
                OreProcessingRecipe recipe = ActiveRecipe;
                if (recipe == null || recipe.DurationSeconds <= 0.01f)
                {
                    return 0f;
                }
                return Mathf.Clamp01(_progressSeconds / recipe.DurationSeconds);
            }
        }

        private void Awake()
        {
            CacheMaterials();
            ApplyVisuals(0f);
        }

        private void CacheMaterials()
        {
            if (statusLedRenderer != null)
            {
                _statusLedMat = statusLedRenderer.material;
            }
            if (chamberGlowRenderer != null)
            {
                _chamberGlowMat = chamberGlowRenderer.material;
            }
            if (progressBarRenderers != null && progressBarRenderers.Length > 0)
            {
                _progressBarMats = new Material[progressBarRenderers.Length];
                for (int i = 0; i < progressBarRenderers.Length; i++)
                {
                    if (progressBarRenderers[i] != null)
                    {
                        _progressBarMats[i] = progressBarRenderers[i].material;
                    }
                }
            }
        }

        public void OnBlockPlacedInterface()
        {
            ActivateMachine();
        }

        public void OnBlockPlaced()
        {
            ActivateMachine();
        }

        private void ActivateMachine()
        {
            if (_isPlaced)
            {
                return;
            }
            _isPlaced = true;
            CacheMaterials();
            EnsureInteractTriggerLayer();
            PowerGridManager.RegisterProcessor(this);
            MachineStateRegistry.Register(this);
            ApplyVisuals(0f);

            if (IndustrialRaftPlugin.Log != null)
            {
                IndustrialRaftPlugin.Log.LogInfo(string.Format(
                    "[IndustrialRaft] {0} ({1}, {2:0}W) placed.",
                    displayName, machineTypeId, ratedPowerW));
            }
        }

        private void OnDestroy()
        {
            if (_isPlaced)
            {
                ReturnContentsToLocalPlayerOnDestroy();
                MachineStateRegistry.Unregister(this);
                PowerGridManager.UnregisterProcessor(this);
            }
        }

        private void ReturnContentsToLocalPlayerOnDestroy()
        {
            if (!Application.isPlaying)
            {
                return;
            }
            Network_Player localPlayer = ComponentManager<Network_Player>.Value;
            if (localPlayer == null || localPlayer.Inventory == null)
            {
                return;
            }
            GiveItemToInventory(localPlayer.Inventory, _inputItemIndex, _inputCount);
            GiveItemToInventory(localPlayer.Inventory, _outputItemIndex, _outputCount);
            GiveItemToInventory(localPlayer.Inventory, _byproductItemIndex, _byproductCount);
            _inputCount = 0;
            _outputCount = 0;
            _byproductCount = 0;
        }

        private static void GiveItemToInventory(PlayerInventory inv, int itemIndex, int count)
        {
            if (inv == null || itemIndex == 0 || count <= 0)
            {
                return;
            }
            Item_Base item = ItemManager.GetItemByIndex(itemIndex);
            if (item == null)
            {
                return;
            }
            inv.AddItem(item.UniqueName, count);
        }

        private void EnsureInteractTriggerLayer()
        {
            if (interactTriggerObject == null)
            {
                return;
            }
            int rayLayer = LayerMask.NameToLayer("RaycastInteractable");
            if (rayLayer >= 0)
            {
                interactTriggerObject.layer = rayLayer;
            }
            interactTriggerObject.SetActive(true);
        }

        public void SetGridState(bool powered, bool tripped)
        {
            _isGridPowered = powered;
            _isGridTripped = tripped;
        }

        private void Update()
        {
            if (!_isPlaced)
            {
                return;
            }

            float dt = Time.deltaTime;
            if (_feedbackTimer > 0f)
            {
                _feedbackTimer -= dt;
                if (_feedbackTimer <= 0f)
                {
                    _feedbackMessage = null;
                }
            }

            if (IsActivelyProcessing)
            {
                OreProcessingRecipe recipe = ActiveRecipe;
                if (recipe != null)
                {
                    _progressSeconds += dt;
                    if (_progressSeconds >= recipe.DurationSeconds)
                    {
                        CompleteOneBatch(recipe);
                    }
                }
            }
            else if (!CanProcessNextBatch)
            {
                _progressSeconds = 0f;
            }

            ApplyVisuals(dt);
        }

        private void CompleteOneBatch(OreProcessingRecipe recipe)
        {
            _progressSeconds = 0f;
            _inputCount -= recipe.InputCount;
            if (_inputCount <= 0)
            {
                _inputCount = 0;
                _inputItemIndex = 0;
            }

            int outIdx = recipe.ResolvedOutputIndex;
            if (outIdx != 0)
            {
                _outputItemIndex = outIdx;
                _outputCount = Mathf.Min(MaxOutputBuffer, _outputCount + recipe.OutputCount);
            }

            if (recipe.ByproductCount > 0 && recipe.ByproductChance > 0f)
            {
                int byIdx = recipe.ResolvedByproductIndex;
                if (byIdx != 0 && (_byproductCount == 0 || _byproductItemIndex == byIdx)
                    && _byproductCount + recipe.ByproductCount <= MaxByproductBuffer)
                {
                    if (UnityEngine.Random.value <= recipe.ByproductChance)
                    {
                        _byproductItemIndex = byIdx;
                        _byproductCount += recipe.ByproductCount;
                    }
                }
            }

            if (!CanProcessNextBatch)
            {
                PowerGridManager.RecalculatePowerGrid(0f);
            }
        }

        private void ApplyVisuals(float dt)
        {
            bool active = IsActivelyProcessing;

            // 1. 粉碎机双滚筒反向旋转动画
            if (active && dt > 0f)
            {
                if (rollerPivotA != null)
                {
                    rollerPivotA.Rotate(Vector3.right, 220f * dt, Space.Self);
                }
                if (rollerPivotB != null)
                {
                    rollerPivotB.Rotate(Vector3.right, -220f * dt, Space.Self);
                }
            }

            // 2. 状态指示灯
            if (_statusLedMat != null)
            {
                Color ledCol;
                Color emisCol;
                if (_isGridTripped)
                {
                    float flash = Mathf.PingPong(Time.time * 6f, 1f) > 0.5f ? 1f : 0.15f;
                    ledCol = new Color(1.0f, 0.22f, 0.08f, 1f);
                    emisCol = ledCol * (1.4f * flash);
                }
                else if (active)
                {
                    ledCol = new Color(0.14f, 0.96f, 0.65f, 1f);
                    emisCol = ledCol * 1.25f;
                }
                else if (_isGridPowered)
                {
                    ledCol = HasOutputReady
                        ? new Color(0.22f, 0.78f, 1.0f, 1f)
                        : new Color(0.95f, 0.72f, 0.18f, 1f);
                    emisCol = ledCol * 0.65f;
                }
                else
                {
                    ledCol = new Color(0.55f, 0.14f, 0.14f, 1f);
                    emisCol = ledCol * 0.25f;
                }
                SetMatColor(_statusLedMat, ledCol, emisCol);
            }

            // 3. 电弧炉熔池发光与闪烁灯光
            if (_chamberGlowMat != null)
            {
                if (active)
                {
                    float pulse = 0.85f + 0.30f * Mathf.Sin(Time.time * 18f);
                    Color baseCol = machineKind == ProcessorMachineKind.ElectricArcFurnace
                        ? new Color(1.0f, 0.48f, 0.10f, 1f)
                        : new Color(0.18f, 0.85f, 0.95f, 1f);
                    SetMatColor(_chamberGlowMat, baseCol, baseCol * (1.8f * pulse));
                }
                else
                {
                    Color idleCol = new Color(0.16f, 0.14f, 0.14f, 1f);
                    SetMatColor(_chamberGlowMat, idleCol, Color.black);
                }
            }

            if (workLight != null)
            {
                if (workLight.gameObject.activeSelf != active)
                {
                    workLight.gameObject.SetActive(active);
                }
                workLight.enabled = active;
                workLight.intensity = active
                    ? (1.4f + 0.35f * Mathf.Sin(Time.time * 22f))
                    : 0f;
            }

            // 4. 5 格加工进度条
            if (_progressBarMats != null && _progressBarMats.Length > 0)
            {
                float ratio = active ? ProgressRatio : (HasOutputReady ? 1f : 0f);
                int litCount = Mathf.RoundToInt(ratio * _progressBarMats.Length);
                for (int i = 0; i < _progressBarMats.Length; i++)
                {
                    Material barMat = _progressBarMats[i];
                    if (barMat == null) continue;
                    if (i < litCount)
                    {
                        Color col = HasOutputReady && !active
                            ? new Color(0.18f, 0.85f, 1.0f, 1f)
                            : new Color(0.20f, 0.96f, 0.52f, 1f);
                        SetMatColor(barMat, col, col * 1.1f);
                    }
                    else
                    {
                        SetMatColor(barMat, new Color(0.14f, 0.16f, 0.18f, 1f), Color.black);
                    }
                }
            }
        }

        private static void SetMatColor(Material mat, Color baseCol, Color emisCol)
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
        // IStatefulMachine 实现（统一持久化 + 房主权威联机同步）
        // =========================================================================

        public void WriteState(Dictionary<string, string> data)
        {
            data["inItem"] = _inputItemIndex.ToString();
            data["inCnt"] = _inputCount.ToString();
            data["outItem"] = _outputItemIndex.ToString();
            data["outCnt"] = _outputCount.ToString();
            data["byItem"] = _byproductItemIndex.ToString();
            data["byCnt"] = _byproductCount.ToString();
            data["prog"] = _progressSeconds.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
        }

        public void ApplyState(Dictionary<string, string> data)
        {
            if (data == null) return;
            _inputItemIndex = StateCodec.GetInt(data, "inItem", _inputItemIndex);
            _inputCount = Mathf.Clamp(StateCodec.GetInt(data, "inCnt", _inputCount), 0, MaxInputQueue);
            _outputItemIndex = StateCodec.GetInt(data, "outItem", _outputItemIndex);
            _outputCount = Mathf.Clamp(StateCodec.GetInt(data, "outCnt", _outputCount), 0, MaxOutputBuffer);
            _byproductItemIndex = StateCodec.GetInt(data, "byItem", _byproductItemIndex);
            _byproductCount = Mathf.Clamp(StateCodec.GetInt(data, "byCnt", _byproductCount), 0, MaxByproductBuffer);
            _progressSeconds = Mathf.Max(0f, StateCodec.GetFloat(data, "prog", _progressSeconds));
            if (_inputCount <= 0) _inputItemIndex = 0;
            if (_outputCount <= 0) _outputItemIndex = 0;
            if (_byproductCount <= 0) _byproductItemIndex = 0;
            PowerGridManager.RecalculatePowerGrid(0f);
            ApplyVisuals(0f);
        }

        public bool ExecuteHostCommand(string command, Dictionary<string, string> args, out string feedback)
        {
            feedback = string.Empty;
            if (command == "insert")
            {
                int itemIdx = StateCodec.GetInt(args, "item", 0);
                int count = StateCodec.GetInt(args, "count", 1);
                if (itemIdx == 0 || count <= 0)
                {
                    feedback = "无效的输入物料";
                    return false;
                }
                if (_inputCount > 0 && _inputItemIndex != itemIdx)
                {
                    feedback = "请先等当前批次加工完成或按 R 取出队列";
                    return false;
                }
                int space = MaxInputQueue - _inputCount;
                int add = Mathf.Min(space, count);
                if (add <= 0)
                {
                    feedback = "进料仓已满";
                    return false;
                }
                _inputItemIndex = itemIdx;
                _inputCount += add;
                PowerGridManager.RecalculatePowerGrid(0f);
                feedback = string.Format("已投入 {0} ×{1}", OreProcessingRecipes.GetDisplayName(itemIdx), add);
                return true;
            }
            if (command == "collect")
            {
                if (!HasOutputReady)
                {
                    feedback = "暂无成品可领取";
                    return false;
                }
                _outputItemIndex = 0;
                _outputCount = 0;
                _byproductItemIndex = 0;
                _byproductCount = 0;
                PowerGridManager.RecalculatePowerGrid(0f);
                feedback = "已收取成品";
                return true;
            }
            if (command == "eject")
            {
                if (_inputCount <= 0)
                {
                    feedback = "进料仓为空";
                    return false;
                }
                _inputItemIndex = 0;
                _inputCount = 0;
                _progressSeconds = 0f;
                PowerGridManager.RecalculatePowerGrid(0f);
                feedback = "已退回待加工原料";
                return true;
            }
            return false;
        }

        // =========================================================================
        // IRaycastable：准星 HUD 提示 + E 键投料/收货 + R 键收货/退料
        // =========================================================================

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

            _isHovered = true;

            ItemInstance held = localPlayer.Inventory != null ? localPlayer.Inventory.GetSelectedHotbarItem() : null;
            OreProcessingRecipe heldRecipe = (held != null && held.Valid)
                ? OreProcessingRecipes.FindRecipe(machineKind, held.baseItem)
                : null;

            bool canInsertHeld = heldRecipe != null
                && (_inputCount == 0 || _inputItemIndex == held.baseItem.UniqueIndex)
                && _inputCount < MaxInputQueue;

            if (MyInput.GetButtonDown("Interact"))
            {
                if (_isGridTripped)
                {
                    string fb;
                    IndustrialNetworkSync.RequestBreakerReset(PowerEndpoint.FromProcessor(this), out fb);
                    _feedbackMessage = fb;
                    _feedbackTimer = 2.0f;
                }
                else if (canInsertHeld)
                {
                    bool batch = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
                    int want = batch ? Mathf.Min(5, held.Amount) : 1;
                    int space = MaxInputQueue - _inputCount;
                    int toInsert = Mathf.Min(want, space);
                    if (toInsert > 0)
                    {
                        int itemIdx = held.baseItem.UniqueIndex;
                        string itemUniqueName = held.baseItem.UniqueName;
                        localPlayer.Inventory.RemoveItem(itemUniqueName, toInsert);

                        Dictionary<string, string> args = new Dictionary<string, string>();
                        args["item"] = itemIdx.ToString();
                        args["count"] = toInsert.ToString();
                        string fb;
                        IndustrialNetworkSync.RequestMachineCommand(this, "insert", args, out fb);
                        _feedbackMessage = !string.IsNullOrEmpty(fb)
                            ? fb
                            : string.Format("已投入 {0} ×{1}", OreProcessingRecipes.GetDisplayName(itemIdx), toInsert);
                        _feedbackTimer = 1.6f;
                    }
                }
                else if (HasOutputReady)
                {
                    CollectOutputsToPlayer(localPlayer.Inventory);
                }
            }
            else if (Input.GetKeyDown(KeyCode.R))
            {
                if (HasOutputReady)
                {
                    CollectOutputsToPlayer(localPlayer.Inventory);
                }
                else if (_inputCount > 0)
                {
                    int inIdx = _inputItemIndex;
                    int inCnt = _inputCount;
                    string fb;
                    IndustrialNetworkSync.RequestMachineCommand(this, "eject", null, out fb);
                    GiveItemToInventory(localPlayer.Inventory, inIdx, inCnt);
                    _feedbackMessage = string.Format("已退回 {0} ×{1}", OreProcessingRecipes.GetDisplayName(inIdx), inCnt);
                    _feedbackTimer = 1.6f;
                }
            }

            string text = !string.IsNullOrEmpty(_feedbackMessage)
                ? _feedbackMessage
                : BuildStatusPrompt(heldRecipe, canInsertHeld);
            localPlayer.canvas.displayTextManager.ShowText(text, 2, false, 0);
        }

        private void CollectOutputsToPlayer(PlayerInventory inv)
        {
            int outIdx = _outputItemIndex;
            int outCnt = _outputCount;
            int byIdx = _byproductItemIndex;
            int byCnt = _byproductCount;

            string fb;
            IndustrialNetworkSync.RequestMachineCommand(this, "collect", null, out fb);

            GiveItemToInventory(inv, outIdx, outCnt);
            GiveItemToInventory(inv, byIdx, byCnt);

            string summary = string.Empty;
            if (outCnt > 0)
            {
                summary = string.Format("{0} ×{1}", OreProcessingRecipes.GetDisplayName(outIdx), outCnt);
            }
            if (byCnt > 0)
            {
                string byText = string.Format("{0} ×{1}", OreProcessingRecipes.GetDisplayName(byIdx), byCnt);
                summary = string.IsNullOrEmpty(summary) ? byText : (summary + " + " + byText);
            }
            _feedbackMessage = "已领取：" + summary;
            _feedbackTimer = 1.8f;
        }

        private string BuildStatusPrompt(OreProcessingRecipe heldRecipe, bool canInsertHeld)
        {
            if (_isGridTripped)
            {
                return string.Format("{0} [⚡ 电网过载跳闸] | 按 E 合闸复位", displayName);
            }

            string statePart;
            if (IsActivelyProcessing)
            {
                statePart = string.Format("加工中 {0}% ({1:0}W)", Mathf.RoundToInt(ProgressRatio * 100f), ratedPowerW);
            }
            else if (_inputCount > 0 && !CanProcessNextBatch)
            {
                OreProcessingRecipe r = ActiveRecipe;
                if (r != null && _inputCount < r.InputCount)
                {
                    statePart = string.Format("原料不足（需 {0} 个）", r.InputCount);
                }
                else
                {
                    statePart = "出料仓已满（请先领取）";
                }
            }
            else if (_inputCount > 0 && !_isGridPowered)
            {
                statePart = string.Format("电力不足（需 {0:0}W）", ratedPowerW);
            }
            else
            {
                statePart = _isGridPowered ? "已通电待机 0W" : "未通电";
            }

            string bufPart = string.Empty;
            if (_inputCount > 0)
            {
                bufPart += string.Format(" | 待加工：{0}×{1}", OreProcessingRecipes.GetDisplayName(_inputItemIndex), _inputCount);
            }
            if (_outputCount > 0)
            {
                bufPart += string.Format(" | 成品：{0}×{1}", OreProcessingRecipes.GetDisplayName(_outputItemIndex), _outputCount);
            }
            if (_byproductCount > 0)
            {
                bufPart += string.Format(" +{0}×{1}", OreProcessingRecipes.GetDisplayName(_byproductItemIndex), _byproductCount);
            }

            string actionPart;
            if (canInsertHeld)
            {
                actionPart = string.Format(" | 按 E 投入（Shift+E×5）：{0}", heldRecipe.Label);
                if (HasOutputReady)
                {
                    actionPart += " / 按 R 领成品";
                }
            }
            else if (HasOutputReady)
            {
                actionPart = " | 按 E 或 R 领取成品";
            }
            else
            {
                if (machineKind == ProcessorMachineKind.OreCrusher)
                {
                    actionPart = " | 手持原矿/石头/废料按 E 投入粉碎（原矿 1→2 矿粉）";
                }
                else if (machineKind == ProcessorMachineKind.OreWasher)
                {
                    actionPart = " | 手持矿粉/沙子按 E 投入洗选（2 矿粉→3 高纯精矿）";
                }
                else
                {
                    actionPart = " | 手持精矿/矿粉/原矿/沙子按 E 投入电弧烧炼";
                }
            }

            return string.Format("{0} [{1}]{2}{3}", displayName, statePart, bufPart, actionPart);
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
                Network_Player localPlayer = ComponentManager<Network_Player>.Value;
                if (localPlayer != null && localPlayer.canvas != null && localPlayer.canvas.displayTextManager != null)
                {
                    localPlayer.canvas.displayTextManager.HideDisplayTexts();
                }
            }
        }
    }
}
