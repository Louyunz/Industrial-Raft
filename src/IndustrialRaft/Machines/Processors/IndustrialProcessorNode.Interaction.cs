using System;
using System.Collections.Generic;
using IndustrialRaft.Core;
using IndustrialRaft.Systems;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Machines
{
    public partial class IndustrialProcessorNode
    {
        // =========================================================================
        // IStatefulMachine 实现（统一持久化 + 房主权威联机同步）
        // =========================================================================

        public void WriteState(Dictionary<string, string> data)
        {
            data["inItem"] = EffectiveQueuedInputItemIndex.ToString();
            data["inCnt"] = TotalQueuedInputCount.ToString();
            data["molItem"] = _moltenItemIndex.ToString();
            data["molCnt"] = _moltenCount.ToString();
            data["outItem"] = _outputItemIndex.ToString();
            data["outCnt"] = _outputCount.ToString();
            data["byItem"] = _byproductItemIndex.ToString();
            data["byCnt"] = _byproductCount.ToString();
            data["prog"] = _progressSeconds.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
            data["brk"] = _breakerClosed ? "1" : "0";
            data["estop"] = _eStopEngaged ? "1" : "0";
            data["pause"] = _manualPaused ? "1" : "0";
            data["mode"] = _operatingMode.ToString();
        }

        public void ApplyState(Dictionary<string, string> data)
        {
            if (data == null) return;
            _inputItemIndex = IndustrialRaft.Compat.ItemRegistryCompat.RemapLegacyItemIndex(StateCodec.GetInt(data, "inItem", _inputItemIndex));
            _inputCount = Mathf.Clamp(StateCodec.GetInt(data, "inCnt", _inputCount), 0, MaxInputQueue);
            _crusherTransitItemIndex = 0;
            _crusherTransitCount = 0;
            _crusherTransitProgress = 0f;
            _crusherChamberItemIndex = 0;
            _crusherChamberCount = 0;
            _moltenItemIndex = IndustrialRaft.Compat.ItemRegistryCompat.RemapLegacyItemIndex(StateCodec.GetInt(data, "molItem", _moltenItemIndex));
            _moltenCount = Mathf.Clamp(StateCodec.GetInt(data, "molCnt", _moltenCount), 0, MaxOutputBuffer);
            _outputItemIndex = IndustrialRaft.Compat.ItemRegistryCompat.RemapLegacyItemIndex(StateCodec.GetInt(data, "outItem", _outputItemIndex));
            _outputCount = Mathf.Clamp(StateCodec.GetInt(data, "outCnt", _outputCount), 0, MaxOutputBuffer);
            _byproductItemIndex = IndustrialRaft.Compat.ItemRegistryCompat.RemapLegacyItemIndex(StateCodec.GetInt(data, "byItem", _byproductItemIndex));
            _byproductCount = Mathf.Clamp(StateCodec.GetInt(data, "byCnt", _byproductCount), 0, MaxByproductBuffer);
            _progressSeconds = Mathf.Max(0f, StateCodec.GetFloat(data, "prog", _progressSeconds));
            _breakerClosed = StateCodec.GetInt(data, "brk", _breakerClosed ? 1 : 0) != 0;
            _eStopEngaged = StateCodec.GetInt(data, "estop", _eStopEngaged ? 1 : 0) != 0;
            _manualPaused = StateCodec.GetInt(data, "pause", _manualPaused ? 1 : 0) != 0;
            _operatingMode = Mathf.Clamp(StateCodec.GetInt(data, "mode", _operatingMode), 0, 2);
            if (_inputCount <= 0) _inputItemIndex = 0;
            if (_moltenCount <= 0) _moltenItemIndex = 0;
            if (_outputCount <= 0) _outputItemIndex = 0;
            if (_byproductCount <= 0) _byproductItemIndex = 0;
            _stagedTrackedOutputCount = -1;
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
                int activeItem = EffectiveQueuedInputItemIndex;
                if (TotalQueuedInputCount > 0 && activeItem != 0 && activeItem != itemIdx)
                {
                    feedback = "请先等当前批次加工完成";
                    return false;
                }
                int space = MaxInputQueue - TotalQueuedInputCount;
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
            if (command == "breaker")
            {
                _breakerClosed = !_breakerClosed;
                PowerGridManager.RecalculatePowerGrid(0f);
                feedback = _breakerClosed ? "主电源闸已合闸" : "主电源闸已断开（0W）";
                return true;
            }
            if (command == "estop")
            {
                _eStopEngaged = !_eStopEngaged;
                PowerGridManager.RecalculatePowerGrid(0f);
                feedback = _eStopEngaged ? "⛔ 急停已拍下锁死" : "急停按钮已旋起复位";
                return true;
            }
            if (command == "mode")
            {
                _operatingMode = (_operatingMode + 1) % 3;
                PowerGridManager.RecalculatePowerGrid(0f);
                feedback = string.Format("工作模式已切换：{0}（需求 {1:0}W）", OperatingModeName, ratedPowerW * ModePowerMultiplier);
                return true;
            }
            if (command == "start")
            {
                if (_eStopEngaged)
                {
                    feedback = "急停锁死中，请先复位急停按钮";
                    return false;
                }
                if (!_breakerClosed)
                {
                    feedback = "主电源闸已断开，请先合闸";
                    return false;
                }
                _manualPaused = false;
                PowerGridManager.RecalculatePowerGrid(0f);
                feedback = "设备已启动";
                return true;
            }
            if (command == "stop")
            {
                _manualPaused = true;
                PowerGridManager.RecalculatePowerGrid(0f);
                feedback = "设备已暂停（待机 0W）";
                return true;
            }
            return false;
        }

        // =========================================================================
        // IControllableMachine 实现（模块化控制台仪表遥测与按钮交互）
        // =========================================================================

        public MachineTelemetry GetTelemetry()
        {
            bool working = IsActivelyProcessing;
            float load = 0f;
            if (working)
            {
                load = Mathf.Clamp01(0.62f + Mathf.Clamp01(TotalQueuedInputCount / (float)MaxInputQueue) * 0.38f);
            }
            else if (_isGridPowered && _breakerClosed && !_eStopEngaged && !_isGridTripped)
            {
                load = 0.08f;
            }

            MachineTelemetry t = new MachineTelemetry();
            t.DisplayName = displayName;
            t.IsPlaced = _isPlaced;
            t.IsPowered = _isGridPowered;
            t.IsWorking = working;
            t.IsTripped = _isGridTripped;
            t.IsBreakerClosed = _breakerClosed;
            t.IsEStopEngaged = _eStopEngaged;
            t.IsManualPaused = _manualPaused;
            t.OperatingMode = _operatingMode;
            t.OperatingModeName = OperatingModeName;
            t.RatedPowerW = ratedPowerW;
            t.CurrentPowerW = working ? (ratedPowerW * ModePowerMultiplier) : 0f;
            t.LoadRatio = load;
            t.GaugeLabel = machineKind == ProcessorMachineKind.OreCrusher ? "主轴负载" : "工作负载";
            t.GaugeReadingText = string.Format("{0}%", Mathf.RoundToInt(load * 100f));
            return t;
        }

        public string ToggleBreaker()
        {
            string fb;
            if (_isGridTripped)
            {
                IndustrialNetworkSync.RequestBreakerReset(PowerEndpoint.FromProcessor(this), out fb);
                return string.IsNullOrEmpty(fb) ? "已尝试合闸复位电网" : fb;
            }
            IndustrialNetworkSync.RequestMachineCommand(this, "breaker", null, out fb);
            return fb;
        }

        public string ToggleEmergencyStop()
        {
            string fb;
            IndustrialNetworkSync.RequestMachineCommand(this, "estop", null, out fb);
            return fb;
        }

        public string CycleOperatingMode()
        {
            string fb;
            IndustrialNetworkSync.RequestMachineCommand(this, "mode", null, out fb);
            return fb;
        }

        public string TriggerStartButton()
        {
            string fb;
            IndustrialNetworkSync.RequestMachineCommand(this, "start", null, out fb);
            return fb;
        }

        public string TriggerStopButton()
        {
            string fb;
            IndustrialNetworkSync.RequestMachineCommand(this, "stop", null, out fb);
            return fb;
        }

        // =========================================================================
        // IRaycastable：准星 HUD 提示 + E 键投料/收货 + R 键收货/退料
        // =========================================================================

        public void OnIsRayed()
        {
            HandleZoneRayed(FurnaceInteractZoneMode.All);
        }

        public void HandleZoneRayed(FurnaceInteractZoneMode zoneMode)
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

            bool allowInput = zoneMode != FurnaceInteractZoneMode.OutputOnly;
            bool allowOutput = zoneMode != FurnaceInteractZoneMode.InputOnly;

            ItemInstance held = localPlayer.Inventory != null ? localPlayer.Inventory.GetSelectedHotbarItem() : null;
            OreProcessingRecipe heldRecipe = (allowInput && held != null && held.Valid)
                ? OreProcessingRecipes.FindRecipe(machineKind, held.baseItem)
                : null;

            int activeQueuedItem = EffectiveQueuedInputItemIndex;
            bool canInsertHeld = allowInput
                && heldRecipe != null
                && (TotalQueuedInputCount == 0 || activeQueuedItem == 0 || activeQueuedItem == held.baseItem.UniqueIndex)
                && TotalQueuedInputCount < MaxInputQueue;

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
                    int space = MaxInputQueue - TotalQueuedInputCount;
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
                else if (allowOutput && HasOutputReady)
                {
                    CollectOutputsToPlayer(localPlayer.Inventory);
                }
            }

            string text = !string.IsNullOrEmpty(_feedbackMessage)
                ? _feedbackMessage
                : BuildStatusPrompt(heldRecipe, canInsertHeld, zoneMode);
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

        private string BuildStatusPrompt(OreProcessingRecipe heldRecipe, bool canInsertHeld, FurnaceInteractZoneMode zoneMode)
        {
            string zoneTitle = displayName;
            if (zoneMode == FurnaceInteractZoneMode.InputOnly)
            {
                zoneTitle = displayName + " · 投料口";
            }
            else if (zoneMode == FurnaceInteractZoneMode.OutputOnly)
            {
                zoneTitle = displayName + " · 取料区";
            }

            if (_isGridTripped)
            {
                return string.Format("{0} [⚡ 电网过载跳闸] | 按 E 合闸复位", zoneTitle);
            }

            string statePart;
            float modePowerW = ratedPowerW * ModePowerMultiplier;
            if (_eStopEngaged)
            {
                statePart = "⛔ 急停锁死（请在控制台复位）";
            }
            else if (!_breakerClosed)
            {
                statePart = "主电源闸已断开 0W";
            }
            else if (_manualPaused)
            {
                statePart = "已手动暂停 0W";
            }
            else if (IsActivelyProcessing)
            {
                if (machineKind == ProcessorMachineKind.OreCrusher && _crusherChamberCount == 0 && _crusherTransitCount > 0)
                {
                    statePart = string.Format("给料上料中 [{0}] ({1:0}W)", OperatingModeName, modePowerW);
                }
                else
                {
                    statePart = string.Format("加工中 {0}% [{1}] ({2:0}W)", Mathf.RoundToInt(ProgressRatio * 100f), OperatingModeName, modePowerW);
                }
            }
            else if (TotalQueuedInputCount > 0 && !CanProcessNextBatch)
            {
                OreProcessingRecipe r = ActiveRecipe;
                if (r != null && TotalQueuedInputCount < r.InputCount)
                {
                    statePart = string.Format("原料不足（需 {0} 个）", r.InputCount);
                }
                else
                {
                    statePart = "出料仓已满（请先领取）";
                }
            }
            else if (TotalQueuedInputCount > 0 && !_isGridPowered)
            {
                statePart = string.Format("电力不足（需 {0:0}W）", modePowerW);
            }
            else
            {
                statePart = _isGridPowered ? string.Format("已通电待机 0W [{0}]", OperatingModeName) : "未通电";
            }

            string bufPart = string.Empty;
            if (TotalQueuedInputCount > 0)
            {
                int qItem = EffectiveQueuedInputItemIndex;
                bufPart += string.Format(" | 待加工：{0}×{1}", OreProcessingRecipes.GetDisplayName(qItem), TotalQueuedInputCount);
            }
            if (_moltenCount > 0)
            {
                string inMachineLabel = (machineKind == ProcessorMachineKind.OreWasher)
                    ? "机内洗选精矿"
                    : (machineKind == ProcessorMachineKind.ChemicalElectrolyzer ? "阴极电积结晶" : "炉内熔融");
                bufPart += string.Format(" | {0}：{1}×{2}", inMachineLabel, OreProcessingRecipes.GetDisplayName(_moltenItemIndex), _moltenCount);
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
            if (zoneMode == FurnaceInteractZoneMode.InputOnly)
            {
                if (canInsertHeld)
                {
                    actionPart = string.Format(" | 按 E 投入（Shift+E×5）：{0}", heldRecipe.Label);
                }
                else if (machineKind == ProcessorMachineKind.OreCrusher)
                {
                    actionPart = " | 手持原矿/石头/废料按 E 投入粉碎（原矿 1→2 矿粉）";
                }
                else if (machineKind == ProcessorMachineKind.OreWasher)
                {
                    actionPart = " | 手持矿粉/沙子按 E 投入洗矿磁选（2 矿粉→3 湿法精矿浆）";
                }
                else if (machineKind == ProcessorMachineKind.ChemicalElectrolyzer)
                {
                    actionPart = " | 手持湿法精矿浆/沙子按 E 投入化学电解（3 精矿浆→4 电解晶）";
                }
                else
                {
                    actionPart = " | 手持电解晶/矿粉/原矿/沙子按 E 投入电弧烧炼";
                }
            }
            else if (zoneMode == FurnaceInteractZoneMode.OutputOnly)
            {
                if (HasOutputReady)
                {
                    actionPart = " | 按 E 领取成品";
                }
                else if (_moltenCount > 0)
                {
                    if (machineKind == ProcessorMachineKind.OreWasher)
                    {
                        actionPart = " | 精矿浆正在磁选脱水推料，请稍候";
                    }
                    else if (machineKind == ProcessorMachineKind.ChemicalElectrolyzer)
                    {
                        actionPart = " | 桁车正在起吊阴极板剥离电解晶，请稍候";
                    }
                    else
                    {
                        actionPart = " | 熔融金属正在连铸切割，请稍候";
                    }
                }
                else
                {
                    if (machineKind == ProcessorMachineKind.OreCrusher)
                    {
                        actionPart = " | 暂无成品（请对准右侧振动给料口按 E 投料）";
                    }
                    else if (machineKind == ProcessorMachineKind.OreWasher)
                    {
                        actionPart = " | 暂无成品（请对准右侧调浆投料口按 E 投料）";
                    }
                    else if (machineKind == ProcessorMachineKind.ChemicalElectrolyzer)
                    {
                        actionPart = " | 暂无成品（请对准右侧酸浸溶料口按 E 投料）";
                    }
                    else
                    {
                        actionPart = " | 暂无成品（请对准上方炉体投料）";
                    }
                }
            }
            else if (canInsertHeld)
            {
                actionPart = string.Format(" | 按 E 投入（Shift+E×5）：{0}", heldRecipe.Label);
            }
            else if (HasOutputReady)
            {
                actionPart = " | 按 E 领取成品";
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

            return string.Format("{0} [{1}]{2}{3}", zoneTitle, statePart, bufPart, actionPart);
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
}
