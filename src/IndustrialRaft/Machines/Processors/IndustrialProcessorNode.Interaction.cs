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
            Pipeline.ResetTransientState();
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
            if (visualController != null)
            {
                visualController.OnStateApplied();
            }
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
                    feedback = LocalizationStore.T("hud.proc.err_invalid_input");
                    return false;
                }
                int activeItem = EffectiveQueuedInputItemIndex;
                if (TotalQueuedInputCount > 0 && activeItem != 0 && activeItem != itemIdx)
                {
                    feedback = LocalizationStore.T("hud.proc.err_batch_busy");
                    return false;
                }
                int space = MaxInputQueue - TotalQueuedInputCount;
                int add = Mathf.Min(space, count);
                if (add <= 0)
                {
                    feedback = LocalizationStore.T("hud.proc.err_input_full");
                    return false;
                }
                _inputItemIndex = itemIdx;
                _inputCount += add;
                PowerGridManager.RecalculatePowerGrid(0f);
                feedback = LocalizationStore.T("hud.proc.inserted", OreProcessingRecipes.GetDisplayName(itemIdx), add);
                return true;
            }
            if (command == "collect")
            {
                if (!HasOutputReady)
                {
                    feedback = LocalizationStore.T("hud.proc.err_no_output");
                    return false;
                }
                _outputItemIndex = 0;
                _outputCount = 0;
                _byproductItemIndex = 0;
                _byproductCount = 0;
                PowerGridManager.RecalculatePowerGrid(0f);
                feedback = LocalizationStore.T("hud.proc.collected");
                return true;
            }
            if (command == "eject")
            {
                if (_inputCount <= 0)
                {
                    feedback = LocalizationStore.T("hud.proc.err_input_empty");
                    return false;
                }
                _inputItemIndex = 0;
                _inputCount = 0;
                _progressSeconds = 0f;
                PowerGridManager.RecalculatePowerGrid(0f);
                feedback = LocalizationStore.T("hud.proc.ejected");
                return true;
            }
            if (command == "breaker")
            {
                _breakerClosed = !_breakerClosed;
                PowerGridManager.RecalculatePowerGrid(0f);
                feedback = _breakerClosed
                    ? LocalizationStore.T("hud.proc.breaker_closed")
                    : LocalizationStore.T("hud.proc.breaker_open");
                return true;
            }
            if (command == "estop")
            {
                _eStopEngaged = !_eStopEngaged;
                PowerGridManager.RecalculatePowerGrid(0f);
                feedback = _eStopEngaged
                    ? LocalizationStore.T("hud.proc.estop_engaged")
                    : LocalizationStore.T("hud.proc.estop_reset");
                return true;
            }
            if (command == "mode")
            {
                _operatingMode = (_operatingMode + 1) % 3;
                PowerGridManager.RecalculatePowerGrid(0f);
                feedback = LocalizationStore.T("hud.proc.mode_switched", OperatingModeName, ratedPowerW * ModePowerMultiplier);
                return true;
            }
            if (command == "start")
            {
                if (_eStopEngaged)
                {
                    feedback = LocalizationStore.T("hud.proc.err_estop_locked");
                    return false;
                }
                if (!_breakerClosed)
                {
                    feedback = LocalizationStore.T("hud.proc.err_breaker_open");
                    return false;
                }
                _manualPaused = false;
                PowerGridManager.RecalculatePowerGrid(0f);
                feedback = LocalizationStore.T("hud.proc.started");
                return true;
            }
            if (command == "stop")
            {
                _manualPaused = true;
                PowerGridManager.RecalculatePowerGrid(0f);
                feedback = LocalizationStore.T("hud.proc.stopped");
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
            t.GaugeLabel = machineKind == ProcessorMachineKind.OreCrusher
                ? LocalizationStore.T("hud.proc.gauge_spindle")
                : LocalizationStore.T("hud.proc.gauge_workload");
            t.GaugeReadingText = string.Format("{0}%", Mathf.RoundToInt(load * 100f));
            return t;
        }

        public string ToggleBreaker()
        {
            string fb;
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
                if (canInsertHeld)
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
                            : LocalizationStore.T("hud.proc.inserted", OreProcessingRecipes.GetDisplayName(itemIdx), toInsert);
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
            _feedbackMessage = LocalizationStore.T("hud.proc.collected_summary", summary);
            _feedbackTimer = 1.8f;
        }

        private string BuildStatusPrompt(OreProcessingRecipe heldRecipe, bool canInsertHeld, FurnaceInteractZoneMode zoneMode)
        {
            string zoneTitle = displayName;
            if (zoneMode == FurnaceInteractZoneMode.InputOnly)
            {
                zoneTitle = LocalizationStore.T("hud.proc.zone_input", displayName);
            }
            else if (zoneMode == FurnaceInteractZoneMode.OutputOnly)
            {
                zoneTitle = LocalizationStore.T("hud.proc.zone_output", displayName);
            }

            string statePart;
            float modePowerW = ratedPowerW * ModePowerMultiplier;
            if (_isGridTripped)
            {
                statePart = LocalizationStore.T("hud.proc.state_tripped");
            }
            else if (_eStopEngaged)
            {
                statePart = LocalizationStore.T("hud.proc.state_estop");
            }
            else if (!_breakerClosed)
            {
                statePart = LocalizationStore.T("hud.proc.state_breaker_open");
            }
            else if (_manualPaused)
            {
                statePart = LocalizationStore.T("hud.proc.state_paused");
            }
            else if (IsActivelyProcessing)
            {
                if (Pipeline.IsFeedingWithoutCrushing)
                {
                    statePart = LocalizationStore.T("hud.proc.state_feeding", OperatingModeName, modePowerW);
                }
                else
                {
                    statePart = LocalizationStore.T("hud.proc.state_processing", Mathf.RoundToInt(ProgressRatio * 100f), OperatingModeName, modePowerW);
                }
            }
            else if (TotalQueuedInputCount > 0 && !CanProcessNextBatch)
            {
                OreProcessingRecipe r = ActiveRecipe;
                if (r != null && TotalQueuedInputCount < r.InputCount)
                {
                    statePart = LocalizationStore.T("hud.proc.state_insufficient_input", r.InputCount);
                }
                else
                {
                    statePart = LocalizationStore.T("hud.proc.state_output_full");
                }
            }
            else if (TotalQueuedInputCount > 0 && !_isGridPowered)
            {
                statePart = LocalizationStore.T("hud.proc.state_no_power", modePowerW);
            }
            else
            {
                statePart = _isGridPowered
                    ? LocalizationStore.T("hud.proc.state_standby", OperatingModeName)
                    : LocalizationStore.T("hud.proc.state_unpowered");
            }

            string bufPart = string.Empty;
            if (TotalQueuedInputCount > 0)
            {
                int qItem = EffectiveQueuedInputItemIndex;
                bufPart += LocalizationStore.T("hud.proc.buf_queued", OreProcessingRecipes.GetDisplayName(qItem), TotalQueuedInputCount);
            }
            if (_moltenCount > 0)
            {
                string inMachineLabel = (machineKind == ProcessorMachineKind.OreWasher)
                    ? LocalizationStore.T("hud.proc.in_machine_washer")
                    : (machineKind == ProcessorMachineKind.ChemicalElectrolyzer
                        ? LocalizationStore.T("hud.proc.in_machine_electrolyzer")
                        : LocalizationStore.T("hud.proc.in_machine_furnace"));
                bufPart += string.Format(" | {0}：{1}×{2}", inMachineLabel, OreProcessingRecipes.GetDisplayName(_moltenItemIndex), _moltenCount);
            }
            if (_outputCount > 0)
            {
                bufPart += LocalizationStore.T("hud.proc.buf_output", OreProcessingRecipes.GetDisplayName(_outputItemIndex), _outputCount);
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
                    actionPart = LocalizationStore.T("hud.proc.act_insert_recipe", heldRecipe.Label);
                }
                else if (machineKind == ProcessorMachineKind.OreCrusher)
                {
                    actionPart = LocalizationStore.T("hud.proc.act_hint_crusher");
                }
                else if (machineKind == ProcessorMachineKind.OreWasher)
                {
                    actionPart = LocalizationStore.T("hud.proc.act_hint_washer_in");
                }
                else if (machineKind == ProcessorMachineKind.ChemicalElectrolyzer)
                {
                    actionPart = LocalizationStore.T("hud.proc.act_hint_electrolyzer_in");
                }
                else
                {
                    actionPart = LocalizationStore.T("hud.proc.act_hint_furnace");
                }
            }
            else if (zoneMode == FurnaceInteractZoneMode.OutputOnly)
            {
                if (HasOutputReady)
                {
                    actionPart = LocalizationStore.T("hud.proc.act_collect");
                }
                else if (_moltenCount > 0)
                {
                    if (machineKind == ProcessorMachineKind.OreWasher)
                    {
                        actionPart = LocalizationStore.T("hud.proc.act_wait_washer");
                    }
                    else if (machineKind == ProcessorMachineKind.ChemicalElectrolyzer)
                    {
                        actionPart = LocalizationStore.T("hud.proc.act_wait_electrolyzer");
                    }
                    else
                    {
                        actionPart = LocalizationStore.T("hud.proc.act_wait_furnace");
                    }
                }
                else
                {
                    if (machineKind == ProcessorMachineKind.OreCrusher)
                    {
                        actionPart = LocalizationStore.T("hud.proc.act_empty_crusher");
                    }
                    else if (machineKind == ProcessorMachineKind.OreWasher)
                    {
                        actionPart = LocalizationStore.T("hud.proc.act_empty_washer");
                    }
                    else if (machineKind == ProcessorMachineKind.ChemicalElectrolyzer)
                    {
                        actionPart = LocalizationStore.T("hud.proc.act_empty_electrolyzer");
                    }
                    else
                    {
                        actionPart = LocalizationStore.T("hud.proc.act_empty_furnace");
                    }
                }
            }
            else if (canInsertHeld)
            {
                actionPart = LocalizationStore.T("hud.proc.act_insert_recipe", heldRecipe.Label);
            }
            else if (HasOutputReady)
            {
                actionPart = LocalizationStore.T("hud.proc.act_collect");
            }
            else
            {
                if (machineKind == ProcessorMachineKind.OreCrusher)
                {
                    actionPart = LocalizationStore.T("hud.proc.act_hint_crusher");
                }
                else if (machineKind == ProcessorMachineKind.OreWasher)
                {
                    actionPart = LocalizationStore.T("hud.proc.act_hint_washer");
                }
                else if (machineKind == ProcessorMachineKind.ChemicalElectrolyzer)
                {
                    actionPart = LocalizationStore.T("hud.proc.act_hint_electrolyzer");
                }
                else
                {
                    actionPart = LocalizationStore.T("hud.proc.act_hint_furnace");
                }
            }

            return string.Format("{0} [{1}]{2}{3}", zoneTitle, statePart, bufPart, actionPart);
        }

        internal void TriggerSteamExplosion()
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
                    localPlayer.canvas.displayTextManager.ShowText(LocalizationStore.T("hud.proc.steam_explosion"), 3, false, 0);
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
