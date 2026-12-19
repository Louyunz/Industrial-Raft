using System.Collections.Generic;
using IndustrialRaft.Core;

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
        public string Label;

        public int ResolvedInputIndex
        {
            get
            {
                Item_Base item = ItemManager.GetItemByName(InputItemName);
                return item != null ? item.UniqueIndex : 0;
            }
        }

        public int ResolvedOutputIndex
        {
            get
            {
                Item_Base item = ItemManager.GetItemByName(OutputItemName);
                return item != null ? item.UniqueIndex : 0;
            }
        }

        public int ResolvedByproductIndex
        {
            get
            {
                if (string.IsNullOrEmpty(ByproductItemName)) return 0;
                Item_Base item = ItemManager.GetItemByName(ByproductItemName);
                return item != null ? item.UniqueIndex : 0;
            }
        }
    }

    /// <summary>
    /// 现实向矿物加工与倍增产线配方注册表：
    /// 第一期（2x）：工业粉碎机（原矿 1->2 矿粉 + 副产沙子、石头->沙、废料->金属粉）+ 工业电弧炉（矿粉/原矿/沙子快速电热烧炼）。
    /// </summary>
    public static class OreProcessingRecipes
    {
        private static readonly List<OreProcessingRecipe> Recipes = new List<OreProcessingRecipe>
        {
            // =========================================================================
            // 工业粉碎机（OreCrusher，80W）：1 原矿 -> 2 矿粉（2x 倍增核心入口）
            // =========================================================================
            new OreProcessingRecipe
            {
                MachineKind = ProcessorMachineKind.OreCrusher,
                InputItemName = "MetalOre",
                InputCount = 1,
                OutputItemName = PluginInfo.ItemNameMetalDust,
                OutputCount = 2,
                ByproductItemName = "Sand",
                ByproductCount = 1,
                ByproductChance = 0.25f,
                DurationSeconds = 6.0f,
                Label = "金属矿 → 2×金属矿粉"
            },
            new OreProcessingRecipe
            {
                MachineKind = ProcessorMachineKind.OreCrusher,
                InputItemName = "CopperOre",
                InputCount = 1,
                OutputItemName = PluginInfo.ItemNameCopperDust,
                OutputCount = 2,
                ByproductItemName = "Sand",
                ByproductCount = 1,
                ByproductChance = 0.25f,
                DurationSeconds = 6.0f,
                Label = "铜矿 → 2×铜矿粉"
            },
            new OreProcessingRecipe
            {
                MachineKind = ProcessorMachineKind.OreCrusher,
                InputItemName = "TitaniumOre",
                InputCount = 1,
                OutputItemName = PluginInfo.ItemNameTitaniumDust,
                OutputCount = 2,
                ByproductItemName = "Sand",
                ByproductCount = 1,
                ByproductChance = 0.25f,
                DurationSeconds = 7.0f,
                Label = "钛矿 → 2×钛矿粉"
            },
            new OreProcessingRecipe
            {
                MachineKind = ProcessorMachineKind.OreCrusher,
                InputItemName = "Stone",
                InputCount = 1,
                OutputItemName = "Sand",
                OutputCount = 2,
                ByproductItemName = null,
                ByproductCount = 0,
                ByproductChance = 0f,
                DurationSeconds = 4.0f,
                Label = "石头 → 2×沙子"
            },
            new OreProcessingRecipe
            {
                MachineKind = ProcessorMachineKind.OreCrusher,
                InputItemName = "Scrap",
                InputCount = 2,
                OutputItemName = PluginInfo.ItemNameMetalDust,
                OutputCount = 1,
                ByproductItemName = null,
                ByproductCount = 0,
                ByproductChance = 0f,
                DurationSeconds = 5.0f,
                Label = "2×废料 → 1×金属矿粉"
            },

            // =========================================================================
            // 工业电弧炉（ElectricArcFurnace，140W）：快速免木板电热烧炼
            // =========================================================================
            new OreProcessingRecipe
            {
                MachineKind = ProcessorMachineKind.ElectricArcFurnace,
                InputItemName = PluginInfo.ItemNameMetalDust,
                InputCount = 1,
                OutputItemName = "MetalIngot",
                OutputCount = 1,
                DurationSeconds = 4.5f,
                Label = "金属矿粉 → 金属锭"
            },
            new OreProcessingRecipe
            {
                MachineKind = ProcessorMachineKind.ElectricArcFurnace,
                InputItemName = PluginInfo.ItemNameCopperDust,
                InputCount = 1,
                OutputItemName = "CopperIngot",
                OutputCount = 1,
                DurationSeconds = 4.5f,
                Label = "铜矿粉 → 铜锭"
            },
            new OreProcessingRecipe
            {
                MachineKind = ProcessorMachineKind.ElectricArcFurnace,
                InputItemName = PluginInfo.ItemNameTitaniumDust,
                InputCount = 1,
                OutputItemName = "TitaniumIngot",
                OutputCount = 1,
                DurationSeconds = 5.5f,
                Label = "钛矿粉 → 钛锭"
            },
            new OreProcessingRecipe
            {
                MachineKind = ProcessorMachineKind.ElectricArcFurnace,
                InputItemName = "MetalOre",
                InputCount = 1,
                OutputItemName = "MetalIngot",
                OutputCount = 1,
                DurationSeconds = 6.0f,
                Label = "金属矿 → 金属锭（直炼）"
            },
            new OreProcessingRecipe
            {
                MachineKind = ProcessorMachineKind.ElectricArcFurnace,
                InputItemName = "CopperOre",
                InputCount = 1,
                OutputItemName = "CopperIngot",
                OutputCount = 1,
                DurationSeconds = 6.0f,
                Label = "铜矿 → 铜锭（直炼）"
            },
            new OreProcessingRecipe
            {
                MachineKind = ProcessorMachineKind.ElectricArcFurnace,
                InputItemName = "TitaniumOre",
                InputCount = 1,
                OutputItemName = "TitaniumIngot",
                OutputCount = 1,
                DurationSeconds = 7.0f,
                Label = "钛矿 → 钛锭（直炼）"
            },
            new OreProcessingRecipe
            {
                MachineKind = ProcessorMachineKind.ElectricArcFurnace,
                InputItemName = "Sand",
                InputCount = 1,
                OutputItemName = "Glass",
                OutputCount = 1,
                DurationSeconds = 4.0f,
                Label = "沙子 → 玻璃"
            }
        };

        public static OreProcessingRecipe FindRecipe(ProcessorMachineKind kind, Item_Base inputItem)
        {
            if (inputItem == null)
            {
                return null;
            }
            for (int i = 0; i < Recipes.Count; i++)
            {
                OreProcessingRecipe r = Recipes[i];
                if (r.MachineKind != kind)
                {
                    continue;
                }
                if (string.Equals(r.InputItemName, inputItem.UniqueName, System.StringComparison.OrdinalIgnoreCase))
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
