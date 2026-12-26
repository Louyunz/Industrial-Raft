using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using IndustrialRaft.Systems.Config;

namespace IndustrialRaft.Machines.Assembler
{
    public enum AssemblerStatus
    {
        Idle = 0,
        Working = 1,
        OutputFull = 2
    }

    public sealed class AutoAssemblerLogic
    {
        public const int ScreenW = 320;
        public const int ScreenH = 256;
        public const int VisibleRows = 5;
        public const int ListStartY = 78;
        public const int RowHeight = 25;

        public const int ModeEco = 0;
        public const int ModeStandard = 1;
        public const int ModeOverclock = 2;

        private readonly Dictionary<string, int> _inputCounts =
            new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        private string _selectedRecipeId = string.Empty;
        private int _scrollOffset;
        private int _operatingMode = ModeStandard;
        private int _outputCount;
        private string _outputItemName = string.Empty;
        private float _craftElapsed;
        private bool _isCrafting;

        public string SelectedRecipeId { get { return _selectedRecipeId; } }
        public int ScrollOffset { get { return _scrollOffset; } }
        public int OperatingMode { get { return _operatingMode; } }
        public int OutputCount { get { return _outputCount; } }
        public string OutputItemName { get { return _outputItemName; } }
        public bool IsCrafting { get { return _isCrafting; } }
        public float CraftElapsed { get { return _craftElapsed; } }

        public int MaxInputPerSlot
        {
            get
            {
                AutoAssemblerConfigRoot cfg = GameConfigStore.GetAutoAssemblerConfig();
                return cfg != null && cfg.MaxInputPerSlot > 0 ? cfg.MaxInputPerSlot : 20;
            }
        }

        public int MaxOutputBuffer
        {
            get
            {
                AutoAssemblerConfigRoot cfg = GameConfigStore.GetAutoAssemblerConfig();
                return cfg != null && cfg.MaxOutputBuffer > 0 ? cfg.MaxOutputBuffer : 20;
            }
        }

        public float ProgressNormalized
        {
            get
            {
                if (!_isCrafting)
                {
                    return 0f;
                }
                AssemblerRecipeConfig rec = GetSelectedRecipe();
                if (rec == null || rec.DurationSeconds <= 0f)
                {
                    return 0f;
                }
                float ratio = _craftElapsed / rec.DurationSeconds;
                if (ratio < 0f) return 0f;
                if (ratio > 1f) return 1f;
                return ratio;
            }
        }

        public IList<AssemblerRecipeConfig> GetRecipes()
        {
            AutoAssemblerConfigRoot cfg = GameConfigStore.GetAutoAssemblerConfig();
            if (cfg == null || cfg.Recipes == null)
            {
                return new AssemblerRecipeConfig[0];
            }
            return cfg.Recipes;
        }

        public AssemblerRecipeConfig GetSelectedRecipe()
        {
            IList<AssemblerRecipeConfig> list = GetRecipes();
            if (list.Count == 0)
            {
                return null;
            }
            if (!string.IsNullOrEmpty(_selectedRecipeId))
            {
                for (int i = 0; i < list.Count; i++)
                {
                    if (string.Equals(list[i].Id, _selectedRecipeId, StringComparison.OrdinalIgnoreCase))
                    {
                        return list[i];
                    }
                }
            }
            return list[0];
        }

        public int GetSelectedRecipeIndex()
        {
            IList<AssemblerRecipeConfig> list = GetRecipes();
            if (list.Count == 0)
            {
                return -1;
            }
            for (int i = 0; i < list.Count; i++)
            {
                if (string.Equals(list[i].Id, _selectedRecipeId, StringComparison.OrdinalIgnoreCase))
                {
                    return i;
                }
            }
            return 0;
        }

        public void EnsureValidSelection()
        {
            IList<AssemblerRecipeConfig> list = GetRecipes();
            if (list.Count == 0)
            {
                _selectedRecipeId = string.Empty;
                _scrollOffset = 0;
                return;
            }
            bool found = false;
            int idx = 0;
            for (int i = 0; i < list.Count; i++)
            {
                if (string.Equals(list[i].Id, _selectedRecipeId, StringComparison.OrdinalIgnoreCase))
                {
                    found = true;
                    idx = i;
                    break;
                }
            }
            if (!found)
            {
                _selectedRecipeId = list[0].Id;
                idx = 0;
            }
            ClampScrollToIndex(idx, list.Count);
        }

        public bool SelectRecipeById(string recipeId)
        {
            if (string.IsNullOrEmpty(recipeId))
            {
                return false;
            }
            IList<AssemblerRecipeConfig> list = GetRecipes();
            for (int i = 0; i < list.Count; i++)
            {
                if (string.Equals(list[i].Id, recipeId, StringComparison.OrdinalIgnoreCase))
                {
                    if (!string.Equals(_selectedRecipeId, list[i].Id, StringComparison.OrdinalIgnoreCase))
                    {
                        _selectedRecipeId = list[i].Id;
                        _isCrafting = false;
                        _craftElapsed = 0f;
                    }
                    ClampScrollToIndex(i, list.Count);
                    return true;
                }
            }
            return false;
        }

        public bool SelectRecipeByIndex(int index)
        {
            IList<AssemblerRecipeConfig> list = GetRecipes();
            if (index < 0 || index >= list.Count)
            {
                return false;
            }
            return SelectRecipeById(list[index].Id);
        }

        public bool StepRecipe(int delta)
        {
            IList<AssemblerRecipeConfig> list = GetRecipes();
            if (list.Count == 0)
            {
                return false;
            }
            int cur = GetSelectedRecipeIndex();
            int next = (cur + delta) % list.Count;
            if (next < 0)
            {
                next += list.Count;
            }
            return SelectRecipeByIndex(next);
        }

        public void SetOperatingMode(int mode)
        {
            if (mode < ModeEco || mode > ModeOverclock)
            {
                mode = ModeStandard;
            }
            _operatingMode = mode;
        }

        public int CycleOperatingMode()
        {
            _operatingMode = (_operatingMode + 1) % 3;
            return _operatingMode;
        }

        public float GetSpeedMultiplier()
        {
            ProcessorOperatingModeConfig m = GameConfigStore.GetProcessorOperatingMode(_operatingMode);
            if (m != null && m.SpeedMultiplier > 0f)
            {
                return m.SpeedMultiplier;
            }
            if (_operatingMode == ModeEco) return 0.60f;
            if (_operatingMode == ModeOverclock) return 1.50f;
            return 1.00f;
        }

        public float GetPowerMultiplier()
        {
            ProcessorOperatingModeConfig m = GameConfigStore.GetProcessorOperatingMode(_operatingMode);
            if (m != null && m.PowerMultiplier > 0f)
            {
                return m.PowerMultiplier;
            }
            if (_operatingMode == ModeEco) return 0.55f;
            if (_operatingMode == ModeOverclock) return 1.65f;
            return 1.00f;
        }

        public int GetInputCount(string itemUniqueName)
        {
            if (string.IsNullOrEmpty(itemUniqueName))
            {
                return 0;
            }
            int cnt;
            return _inputCounts.TryGetValue(itemUniqueName, out cnt) ? cnt : 0;
        }

        public bool IsItemInProcessingScope(string itemUniqueName)
        {
            if (string.IsNullOrEmpty(itemUniqueName))
            {
                return false;
            }
            AssemblerRecipeConfig rec = GetSelectedRecipe();
            if (rec == null || rec.Ingredients == null)
            {
                return false;
            }
            for (int i = 0; i < rec.Ingredients.Count; i++)
            {
                if (rec.Ingredients[i].Count > 0
                    && string.Equals(rec.Ingredients[i].Item, itemUniqueName, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        public bool CanAcceptInput(string itemUniqueName)
        {
            return IsItemInProcessingScope(itemUniqueName) && GetInputCount(itemUniqueName) < MaxInputPerSlot;
        }

        public int TryInsertInput(string itemUniqueName, int maxCount)
        {
            if (maxCount <= 0 || !CanAcceptInput(itemUniqueName))
            {
                return 0;
            }
            int cur = GetInputCount(itemUniqueName);
            int space = MaxInputPerSlot - cur;
            int toAdd = maxCount < space ? maxCount : space;
            if (toAdd <= 0)
            {
                return 0;
            }
            _inputCounts[itemUniqueName] = cur + toAdd;
            return toAdd;
        }

        public bool HasEnoughIngredients(AssemblerRecipeConfig rec)
        {
            if (rec == null || rec.Ingredients == null || rec.Ingredients.Count == 0)
            {
                return false;
            }
            for (int i = 0; i < rec.Ingredients.Count; i++)
            {
                AssemblerIngredientConfig ing = rec.Ingredients[i];
                if (GetInputCount(ing.Item) < ing.Count)
                {
                    return false;
                }
            }
            return true;
        }

        public bool CanStoreOutput(AssemblerRecipeConfig rec)
        {
            if (rec == null || string.IsNullOrEmpty(rec.OutputItem) || rec.OutputCount <= 0)
            {
                return false;
            }
            if (_outputCount > 0 && !string.Equals(_outputItemName, rec.OutputItem, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
            return _outputCount + rec.OutputCount <= MaxOutputBuffer;
        }

        public int TryTakeOutput(int maxCount, out string takenItemName)
        {
            takenItemName = _outputItemName;
            if (maxCount <= 0 || _outputCount <= 0 || string.IsNullOrEmpty(_outputItemName))
            {
                return 0;
            }
            int take = maxCount < _outputCount ? maxCount : _outputCount;
            _outputCount -= take;
            if (_outputCount <= 0)
            {
                _outputCount = 0;
                _outputItemName = string.Empty;
            }
            return take;
        }

        public AssemblerStatus GetStatus()
        {
            if (_isCrafting)
            {
                return AssemblerStatus.Working;
            }
            AssemblerRecipeConfig rec = GetSelectedRecipe();
            if (rec != null && !CanStoreOutput(rec))
            {
                return AssemblerStatus.OutputFull;
            }
            return AssemblerStatus.Idle;
        }

        public float ComputeDemandPowerW(bool isPlaced, bool switchOn)
        {
            if (!isPlaced || !switchOn)
            {
                return 0f;
            }
            AutoAssemblerConfigRoot cfg = GameConfigStore.GetAutoAssemblerConfig();
            if (cfg == null)
            {
                return 0f;
            }
            AssemblerRecipeConfig rec = GetSelectedRecipe();
            bool willWork = _isCrafting || (rec != null && HasEnoughIngredients(rec) && CanStoreOutput(rec));
            if (willWork)
            {
                return cfg.ActivePowerW * GetPowerMultiplier();
            }
            return cfg.StandbyPowerW;
        }

        public bool Tick(float dt, bool isPoweredAndRunning)
        {
            if (dt <= 0f || !isPoweredAndRunning)
            {
                return false;
            }

            EnsureValidSelection();
            AssemblerRecipeConfig rec = GetSelectedRecipe();
            if (rec == null || rec.DurationSeconds <= 0f)
            {
                _isCrafting = false;
                _craftElapsed = 0f;
                return false;
            }

            bool stateChanged = false;

            if (!_isCrafting)
            {
                if (HasEnoughIngredients(rec) && CanStoreOutput(rec))
                {
                    for (int i = 0; i < rec.Ingredients.Count; i++)
                    {
                        AssemblerIngredientConfig ing = rec.Ingredients[i];
                        int cur = GetInputCount(ing.Item);
                        int rem = cur - ing.Count;
                        if (rem <= 0)
                        {
                            _inputCounts.Remove(ing.Item);
                        }
                        else
                        {
                            _inputCounts[ing.Item] = rem;
                        }
                    }
                    _isCrafting = true;
                    _craftElapsed = 0f;
                    stateChanged = true;
                }
                else
                {
                    return false;
                }
            }

            _craftElapsed += dt * GetSpeedMultiplier();
            if (_craftElapsed >= rec.DurationSeconds)
            {
                if (CanStoreOutput(rec))
                {
                    _outputItemName = rec.OutputItem;
                    _outputCount += rec.OutputCount;
                    _isCrafting = false;
                    _craftElapsed = 0f;
                    stateChanged = true;
                }
                else
                {
                    _craftElapsed = rec.DurationSeconds;
                }
            }

            return stateChanged;
        }

        public bool TryHitTestScreen(float u, float v, out int hitRecipeIndex)
        {
            hitRecipeIndex = -1;
            if (u < 0f || u > 1f || v < 0f || v > 1f)
            {
                return false;
            }

            int px = (int)(u * ScreenW);
            int py = (int)(v * ScreenH);
            if (px < 8 || px > ScreenW - 8)
            {
                return false;
            }

            IList<AssemblerRecipeConfig> list = GetRecipes();
            int topOfList = ListStartY + VisibleRows * RowHeight;
            if (py < ListStartY || py >= topOfList)
            {
                return false;
            }

            int rowFromTop = (topOfList - 1 - py) / RowHeight;
            if (rowFromTop < 0 || rowFromTop >= VisibleRows)
            {
                return false;
            }
            int recipeIndex = _scrollOffset + rowFromTop;
            if (recipeIndex < 0 || recipeIndex >= list.Count)
            {
                return false;
            }
            hitRecipeIndex = recipeIndex;
            return true;
        }

        public void WriteState(Dictionary<string, string> data)
        {
            if (data == null)
            {
                return;
            }
            data["rec"] = _selectedRecipeId ?? string.Empty;
            data["mode"] = _operatingMode.ToString(CultureInfo.InvariantCulture);
            data["out_item"] = _outputItemName ?? string.Empty;
            data["out_cnt"] = _outputCount.ToString(CultureInfo.InvariantCulture);
            data["craft"] = _isCrafting ? "1" : "0";
            data["elap"] = _craftElapsed.ToString("0.###", CultureInfo.InvariantCulture);

            if (_inputCounts.Count > 0)
            {
                StringBuilder sb = new StringBuilder();
                bool first = true;
                foreach (KeyValuePair<string, int> kv in _inputCounts)
                {
                    if (kv.Value <= 0 || string.IsNullOrEmpty(kv.Key))
                    {
                        continue;
                    }
                    if (!first) sb.Append(',');
                    first = false;
                    sb.Append(kv.Key).Append(':').Append(kv.Value.ToString(CultureInfo.InvariantCulture));
                }
                data["in"] = sb.ToString();
            }
            else
            {
                data["in"] = string.Empty;
            }
        }

        public void ApplyState(Dictionary<string, string> data)
        {
            if (data == null)
            {
                return;
            }
            string raw;
            if (data.TryGetValue("rec", out raw))
            {
                _selectedRecipeId = raw ?? string.Empty;
            }
            int modeVal;
            if (data.TryGetValue("mode", out raw) && int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out modeVal))
            {
                SetOperatingMode(modeVal);
            }
            if (data.TryGetValue("out_item", out raw))
            {
                _outputItemName = raw ?? string.Empty;
            }
            int outCnt;
            if (data.TryGetValue("out_cnt", out raw) && int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out outCnt))
            {
                _outputCount = outCnt < 0 ? 0 : outCnt;
                if (_outputCount == 0) _outputItemName = string.Empty;
            }
            if (data.TryGetValue("craft", out raw))
            {
                _isCrafting = raw == "1";
            }
            float elap;
            if (data.TryGetValue("elap", out raw) && float.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out elap))
            {
                _craftElapsed = elap < 0f ? 0f : elap;
            }

            _inputCounts.Clear();
            if (data.TryGetValue("in", out raw) && !string.IsNullOrEmpty(raw))
            {
                string[] entries = raw.Split(',');
                for (int i = 0; i < entries.Length; i++)
                {
                    int sep = entries[i].IndexOf(':');
                    if (sep <= 0 || sep >= entries[i].Length - 1) continue;
                    string itemName = entries[i].Substring(0, sep);
                    int cnt;
                    if (int.TryParse(entries[i].Substring(sep + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out cnt) && cnt > 0)
                    {
                        _inputCounts[itemName] = cnt;
                    }
                }
            }

            EnsureValidSelection();
        }

        private void ClampScrollToIndex(int index, int totalCount)
        {
            if (totalCount <= VisibleRows)
            {
                _scrollOffset = 0;
                return;
            }
            if (index < _scrollOffset)
            {
                _scrollOffset = index;
            }
            else if (index >= _scrollOffset + VisibleRows)
            {
                _scrollOffset = index - VisibleRows + 1;
            }
            int maxOffset = totalCount - VisibleRows;
            if (_scrollOffset < 0) _scrollOffset = 0;
            if (_scrollOffset > maxOffset) _scrollOffset = maxOffset;
        }
    }
}
