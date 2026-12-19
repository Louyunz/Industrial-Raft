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
        private bool _exploded;
        private Transform _visualRoot;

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
                if (recipe.ExplodesOnProcess)
                {
                    return true;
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
            if (_visualRoot == null)
            {
                _visualRoot = transform.Find("VisualRoot");
            }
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
                if (!_exploded)
                {
                    ReturnContentsToLocalPlayerOnDestroy();
                }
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
            if (recipe.ExplodesOnProcess)
            {
                TriggerSteamExplosion();
                return;
            }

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
            OreProcessingRecipe currentRecipe = active ? ActiveRecipe : null;
            bool impendingExplosion = active && currentRecipe != null && currentRecipe.ExplodesOnProcess;

            // 0. 喷炉爆沸前剧烈震颤
            if (_visualRoot != null)
            {
                if (impendingExplosion)
                {
                    float amp = Mathf.Lerp(0.012f, 0.085f, ProgressRatio);
                    _visualRoot.localPosition = new Vector3(
                        UnityEngine.Random.Range(-amp, amp),
                        UnityEngine.Random.Range(0f, amp * 0.8f),
                        UnityEngine.Random.Range(-amp, amp));
                }
                else if (_visualRoot.localPosition.sqrMagnitude > 0.00001f)
                {
                    _visualRoot.localPosition = Vector3.zero;
                }
            }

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
                if (_isGridTripped || impendingExplosion)
                {
                    float flash = Mathf.PingPong(Time.time * (impendingExplosion ? 18f : 6f), 1f) > 0.45f ? 1f : 0.15f;
                    ledCol = new Color(1.0f, 0.12f, 0.05f, 1f);
                    emisCol = ledCol * (2.2f * flash);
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

            // 3. 电弧炉熔池 / 洗矿水窗 / 电解槽反应腔发光与闪烁灯光
            if (_chamberGlowMat != null)
            {
                if (impendingExplosion)
                {
                    float strobe = Mathf.PingPong(Time.time * 28f, 1f);
                    Color baseCol = Color.Lerp(new Color(1.0f, 0.20f, 0.04f, 1f), new Color(1.0f, 0.96f, 0.78f, 1f), strobe);
                    SetMatColor(_chamberGlowMat, baseCol, baseCol * (3.2f + ProgressRatio * 2.5f));
                }
                else if (active)
                {
                    float pulse = 0.85f + 0.30f * Mathf.Sin(Time.time * 18f);
                    Color baseCol;
                    if (machineKind == ProcessorMachineKind.ElectricArcFurnace)
                    {
                        baseCol = new Color(1.0f, 0.48f, 0.10f, 1f);
                    }
                    else if (machineKind == ProcessorMachineKind.ChemicalElectrolyzer)
                    {
                        baseCol = new Color(0.62f, 0.34f, 1.00f, 1f);
                    }
                    else
                    {
                        baseCol = new Color(0.18f, 0.85f, 0.95f, 1f);
                    }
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
                if (impendingExplosion)
                {
                    workLight.intensity = 3.2f + 2.4f * Mathf.PingPong(Time.time * 26f, 1f);
                }
                else
                {
                    workLight.intensity = active
                        ? (1.4f + 0.35f * Mathf.Sin(Time.time * 22f))
                        : 0f;
                }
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
                    actionPart = " | 手持矿粉/沙子按 E 投入洗选（2 矿粉→3 湿法精矿浆）";
                }
                else if (machineKind == ProcessorMachineKind.ChemicalElectrolyzer)
                {
                    actionPart = " | 手持湿法精矿浆/沙子按 E 投入电解（3 精矿浆→4 电解晶）";
                }
                else
                {
                    actionPart = " | 手持电解晶/矿粉/原矿/沙子按 E 投入电弧烧炼";
                }
            }

            return string.Format("{0} [{1}]{2}{3}", displayName, statePart, bufPart, actionPart);
        }

        private void TriggerSteamExplosion()
        {
            if (_exploded)
            {
                return;
            }
            _exploded = true;
            _inputCount = 0;
            _inputItemIndex = 0;
            _outputCount = 0;
            _outputItemIndex = 0;
            _byproductCount = 0;
            _byproductItemIndex = 0;
            _progressSeconds = 0f;

            Vector3 blastPos = transform.position + Vector3.up * 0.75f;
            FurnaceExplosionVfx.Spawn(blastPos);

            Network_Player localPlayer = ComponentManager<Network_Player>.Value;
            if (localPlayer != null)
            {
                float dist = Vector3.Distance(localPlayer.transform.position, blastPos);
                if (dist <= 6.5f)
                {
                    float falloff = Mathf.Clamp01(1f - dist / 6.5f);
                    float damage = Mathf.Lerp(12f, 45f, falloff);
                    Vector3 dir = (localPlayer.transform.position - blastPos).normalized;
                    if (dir.sqrMagnitude < 0.01f)
                    {
                        dir = Vector3.up;
                    }
                    if (localPlayer.Stats != null)
                    {
                        localPlayer.Stats.Damage(damage, localPlayer.transform.position, dir, EntityType.Environment, true, null);
                    }
                }

                if (localPlayer.canvas != null && localPlayer.canvas.displayTextManager != null)
                {
                    localPlayer.canvas.displayTextManager.ShowText("💥 喷炉爆炸！含水湿法精矿浆在高温电弧炉内瞬间水汽爆沸，电弧炉已炸毁！", 3, false, 0);
                }
            }

            if (IndustrialRaftPlugin.Log != null)
            {
                IndustrialRaftPlugin.Log.LogWarning(string.Format(
                    "[IndustrialRaft] Steam explosion triggered on {0} at {1}!", displayName, blastPos));
            }

            Block block = GetComponent<Block>();
            if (block != null)
            {
                block.itemToReturnOnDestroy = null;
                BlockCreator.RemoveBlock(block, null, true);
            }
            else
            {
                Destroy(gameObject);
            }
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

    /// <summary>
    /// 电弧炉水汽爆沸喷炉爆炸特效（自毁式纯程序化 3D 火球 + 过热蒸汽云 + 飞溅灼热炉渣 + 闪光）。
    /// </summary>
    public sealed class FurnaceExplosionVfx : MonoBehaviour
    {
        private float _elapsed;
        private const float Duration = 1.9f;

        private Transform _fireball;
        private Material _fireballMat;
        private Light _flashLight;
        private readonly List<Transform> _steamPuffs = new List<Transform>();
        private readonly List<Vector3> _steamVelocities = new List<Vector3>();
        private readonly List<Transform> _debris = new List<Transform>();
        private readonly List<Vector3> _debrisVelocities = new List<Vector3>();

        public static void Spawn(Vector3 worldPos)
        {
            GameObject go = new GameObject("IR_FurnaceSteamExplosionVfx");
            go.transform.position = worldPos;
            FurnaceExplosionVfx vfx = go.AddComponent<FurnaceExplosionVfx>();
            vfx.Build();
        }

        private void Build()
        {
            _fireballMat = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_Blast_Fireball",
                new Color(1.0f, 0.72f, 0.18f, 1f),
                0f, 0.2f,
                new Color(1.0f, 0.56f, 0.12f, 1f) * 3.0f);

            GameObject fb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            fb.name = "FireballCore";
            fb.transform.SetParent(transform, false);
            fb.transform.localScale = Vector3.one * 0.4f;
            Destroy(fb.GetComponent<Collider>());
            fb.GetComponent<Renderer>().sharedMaterial = _fireballMat;
            _fireball = fb.transform;

            Material steamMat = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_Blast_Steam",
                new Color(0.92f, 0.94f, 0.96f, 1f),
                0f, 0.1f,
                new Color(0.35f, 0.36f, 0.40f, 1f));

            for (int i = 0; i < 8; i++)
            {
                GameObject puff = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                puff.name = "SteamPuff_" + i;
                puff.transform.SetParent(transform, false);
                puff.transform.localPosition = UnityEngine.Random.insideUnitSphere * 0.35f;
                puff.transform.localScale = Vector3.one * UnityEngine.Random.Range(0.35f, 0.65f);
                Destroy(puff.GetComponent<Collider>());
                puff.GetComponent<Renderer>().sharedMaterial = steamMat;
                _steamPuffs.Add(puff.transform);
                _steamVelocities.Add(new Vector3(
                    UnityEngine.Random.Range(-1.8f, 1.8f),
                    UnityEngine.Random.Range(2.4f, 4.8f),
                    UnityEngine.Random.Range(-1.8f, 1.8f)));
            }

            Material slagMat = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_Blast_Slag",
                new Color(1.0f, 0.34f, 0.06f, 1f),
                0.3f, 0.4f,
                new Color(1.0f, 0.42f, 0.08f, 1f) * 2.4f);

            for (int i = 0; i < 14; i++)
            {
                GameObject chunk = GameObject.CreatePrimitive(PrimitiveType.Cube);
                chunk.name = "HotSlag_" + i;
                chunk.transform.SetParent(transform, false);
                chunk.transform.localPosition = UnityEngine.Random.insideUnitSphere * 0.25f;
                chunk.transform.localScale = Vector3.one * UnityEngine.Random.Range(0.08f, 0.18f);
                chunk.transform.localRotation = UnityEngine.Random.rotation;
                Destroy(chunk.GetComponent<Collider>());
                chunk.GetComponent<Renderer>().sharedMaterial = slagMat;
                _debris.Add(chunk.transform);
                _debrisVelocities.Add(new Vector3(
                    UnityEngine.Random.Range(-5.2f, 5.2f),
                    UnityEngine.Random.Range(3.2f, 7.6f),
                    UnityEngine.Random.Range(-5.2f, 5.2f)));
            }

            GameObject lightObj = new GameObject("BlastFlashLight");
            lightObj.transform.SetParent(transform, false);
            _flashLight = lightObj.AddComponent<Light>();
            _flashLight.type = LightType.Point;
            _flashLight.color = new Color(1.0f, 0.58f, 0.18f, 1f);
            _flashLight.range = 16f;
            _flashLight.intensity = 7.5f;
            _flashLight.shadows = LightShadows.None;
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            _elapsed += dt;
            if (_elapsed >= Duration)
            {
                Destroy(gameObject);
                return;
            }

            float t = _elapsed / Duration;

            if (_fireball != null)
            {
                if (t < 0.38f)
                {
                    float ft = t / 0.38f;
                    float scale = Mathf.Lerp(0.4f, 3.2f, Mathf.Sqrt(ft));
                    _fireball.localScale = Vector3.one * scale;
                    if (_fireballMat != null)
                    {
                        Color col = Color.Lerp(new Color(1.0f, 0.92f, 0.55f, 1f), new Color(0.85f, 0.18f, 0.04f, 1f), ft);
                        _fireballMat.color = col;
                        _fireballMat.SetColor("_EmissionColor", col * Mathf.Lerp(3.5f, 0.4f, ft));
                    }
                }
                else
                {
                    float shrink = Mathf.Clamp01(1f - (t - 0.38f) / 0.25f);
                    _fireball.localScale = Vector3.one * (3.2f * shrink);
                    if (shrink <= 0.01f)
                    {
                        _fireball.gameObject.SetActive(false);
                    }
                }
            }

            if (_flashLight != null)
            {
                float lt = Mathf.Clamp01(1f - _elapsed / 0.65f);
                _flashLight.intensity = 7.5f * lt * lt;
                if (lt <= 0.01f && _flashLight.gameObject.activeSelf)
                {
                    _flashLight.enabled = false;
                    _flashLight.gameObject.SetActive(false);
                }
            }

            for (int i = 0; i < _steamPuffs.Count; i++)
            {
                Transform puff = _steamPuffs[i];
                if (puff == null) continue;
                _steamVelocities[i] *= Mathf.Max(0f, 1f - 1.6f * dt);
                puff.position += _steamVelocities[i] * dt;
                float s = t < 0.55f
                    ? Mathf.Lerp(0.45f, 1.85f, t / 0.55f)
                    : Mathf.Lerp(1.85f, 0.02f, (t - 0.55f) / 0.45f);
                puff.localScale = Vector3.one * Mathf.Max(0.01f, s);
            }

            for (int i = 0; i < _debris.Count; i++)
            {
                Transform chunk = _debris[i];
                if (chunk == null) continue;
                Vector3 v = _debrisVelocities[i];
                v.y -= 13.5f * dt;
                _debrisVelocities[i] = v;
                chunk.position += v * dt;
                chunk.Rotate(new Vector3(320f, 240f, 180f) * dt, Space.Self);
            }
        }
    }
}
