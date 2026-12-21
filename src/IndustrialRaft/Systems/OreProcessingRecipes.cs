using System;
using System.Collections.Generic;
using IndustrialRaft.Core;
using IndustrialRaft.Systems.Config;

namespace IndustrialRaft.Systems
{
    public enum ProcessorMachineKind
    {
        OreCrusher = 1,
        ElectricArcFurnace = 2,
        OreWasher = 3,
        ChemicalElectrolyzer = 4
    }

    public sealed class OreProcessingRecipe
    {
        public ProcessorMachineKind MachineKind;
        public string InputItemName;
        public int InputCount;
        public string OutputItemName;
        public int OutputCount;
        public string ByproductItemName;
        public int ByproductCount;
        public float ByproductChance;
        public float DurationSeconds;
        public bool ExplodesOnProcess;
        public string Label;

        public int ResolvedInputIndex
        {
            get
            {
                if (string.IsNullOrEmpty(InputItemName)) return 0;
                Item_Base item = ItemManager.GetItemByName(InputItemName);
                if (item == null)
                {
                    GameConfigStore.ReportErrorOnce(
                        "recipe_item_missing:in:" + InputItemName,
                        "recipes.json 引用的输入物品 '" + InputItemName + "' 在 ItemManager 中不存在。");
                    return 0;
                }
                return item.UniqueIndex;
            }
        }

        public int ResolvedOutputIndex
        {
            get
            {
                if (string.IsNullOrEmpty(OutputItemName)) return 0;
                Item_Base item = ItemManager.GetItemByName(OutputItemName);
                if (item == null)
                {
                    GameConfigStore.ReportErrorOnce(
                        "recipe_item_missing:out:" + OutputItemName,
                        "recipes.json 引用的输出物品 '" + OutputItemName + "' 在 ItemManager 中不存在。");
                    return 0;
                }
                return item.UniqueIndex;
            }
        }

        public int ResolvedByproductIndex
        {
            get
            {
                if (string.IsNullOrEmpty(ByproductItemName)) return 0;
                Item_Base item = ItemManager.GetItemByName(ByproductItemName);
                if (item == null)
                {
                    GameConfigStore.ReportErrorOnce(
                        "recipe_item_missing:by:" + ByproductItemName,
                        "recipes.json 引用的副产物物品 '" + ByproductItemName + "' 在 ItemManager 中不存在。");
                    return 0;
                }
                return item.UniqueIndex;
            }
        }
    }

    /// <summary>
    /// 工业矿物加工配方注册表（完全从 Assets/config/recipes.json 动态加载）：
    /// 代码中不包含任何硬编码配方；若配置文件缺失、解析失败或配方字段非法则留空并输出错误日志。
    /// </summary>
    public static class OreProcessingRecipes
    {
        private static RecipesConfigRoot _cachedSource;
        private static List<OreProcessingRecipe> _recipes = new List<OreProcessingRecipe>();
        private static bool _validatedItems;

        public static IList<OreProcessingRecipe> GetAllRecipes()
        {
            EnsureRecipesLoaded();
            return _recipes;
        }

        public static void ReloadFromConfig()
        {
            _cachedSource = null;
            _recipes = new List<OreProcessingRecipe>();
            _validatedItems = false;
            EnsureRecipesLoaded();
        }

        private static void EnsureRecipesLoaded()
        {
            GameConfigRuntime.EnsureInitialized();
            RecipesConfigRoot source = GameConfigStore.Recipes;
            if (object.ReferenceEquals(_cachedSource, source))
            {
                return;
            }

            _cachedSource = source;
            _validatedItems = false;
            List<OreProcessingRecipe> built = new List<OreProcessingRecipe>();

            if (source != null && source.Recipes != null)
            {
                for (int i = 0; i < source.Recipes.Count; i++)
                {
                    ProcessingRecipeConfig cfg = source.Recipes[i];
                    if (cfg == null)
                    {
                        continue;
                    }

                    ProcessorMachineKind kind;
                    if (string.IsNullOrEmpty(cfg.Machine)
                        || !Enum.TryParse<ProcessorMachineKind>(cfg.Machine, true, out kind)
                        || !Enum.IsDefined(typeof(ProcessorMachineKind), kind))
                    {
                        GameConfigStore.ReportError(
                            "recipes.json -> recipes[" + i + "].machine '" + (cfg.Machine ?? string.Empty) + "' 不是有效的 ProcessorMachineKind，已忽略该配方。");
                        continue;
                    }

                    OreProcessingRecipe rec = new OreProcessingRecipe();
                    rec.MachineKind = kind;
                    rec.InputItemName = cfg.InputItem;
                    rec.InputCount = cfg.InputCount;
                    rec.OutputItemName = cfg.OutputItem;
                    rec.OutputCount = cfg.OutputCount;
                    rec.ByproductItemName = cfg.ByproductItem;
                    rec.ByproductCount = cfg.ByproductCount;
                    rec.ByproductChance = cfg.ByproductChance;
                    rec.DurationSeconds = cfg.DurationSeconds;
                    rec.ExplodesOnProcess = cfg.ExplodesOnProcess;
                    rec.Label = !string.IsNullOrEmpty(cfg.Label) ? cfg.Label : (cfg.InputItem + " -> " + (cfg.OutputItem ?? string.Empty));
                    built.Add(rec);
                }
            }

            _recipes = built;
        }

        public static void ValidateItemReferences()
        {
            EnsureRecipesLoaded();
            if (_validatedItems)
            {
                return;
            }
            _validatedItems = true;

            for (int i = 0; i < _recipes.Count; i++)
            {
                OreProcessingRecipe r = _recipes[i];
                if (!string.IsNullOrEmpty(r.InputItemName) && ItemManager.GetItemByName(r.InputItemName) == null)
                {
                    GameConfigStore.ReportError(
                        "recipes.json -> recipes[" + i + "] (" + r.MachineKind + ") 的 inputItem '" + r.InputItemName + "' 在 ItemManager 中不存在。");
                }
                if (!r.ExplodesOnProcess && !string.IsNullOrEmpty(r.OutputItemName) && ItemManager.GetItemByName(r.OutputItemName) == null)
                {
                    GameConfigStore.ReportError(
                        "recipes.json -> recipes[" + i + "] (" + r.MachineKind + ") 的 outputItem '" + r.OutputItemName + "' 在 ItemManager 中不存在。");
                }
                if (!string.IsNullOrEmpty(r.ByproductItemName) && ItemManager.GetItemByName(r.ByproductItemName) == null)
                {
                    GameConfigStore.ReportError(
                        "recipes.json -> recipes[" + i + "] (" + r.MachineKind + ") 的 byproductItem '" + r.ByproductItemName + "' 在 ItemManager 中不存在。");
                }
            }
        }

        public static OreProcessingRecipe FindRecipe(ProcessorMachineKind kind, Item_Base inputItem)
        {
            if (inputItem == null)
            {
                return null;
            }
            EnsureRecipesLoaded();
            for (int i = 0; i < _recipes.Count; i++)
            {
                OreProcessingRecipe r = _recipes[i];
                if (r.MachineKind != kind)
                {
                    continue;
                }
                if (string.Equals(r.InputItemName, inputItem.UniqueName, StringComparison.OrdinalIgnoreCase))
                {
                    return r;
                }
            }
            return null;
        }

        public static OreProcessingRecipe FindRecipeByInputIndex(ProcessorMachineKind kind, int inputItemIndex)
        {
            if (inputItemIndex == 0)
            {
                return null;
            }
            Item_Base item = ItemManager.GetItemByIndex(inputItemIndex);
            return FindRecipe(kind, item);
        }

        public static string GetDisplayName(int itemIndex)
        {
            if (itemIndex == 0) return string.Empty;
            Item_Base item = ItemManager.GetItemByIndex(itemIndex);
            if (item == null) return "#" + itemIndex;
            if (item.settings_Inventory != null && !string.IsNullOrEmpty(item.settings_Inventory.DisplayName))
            {
                return item.settings_Inventory.DisplayName;
            }
            return item.UniqueName;
        }
    }
}
