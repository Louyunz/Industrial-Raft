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
        public bool ExplodesOnProcess;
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
            },

            // =========================================================================
            // 工业洗矿磁选机（OreWasher，100W）：湿法磁选/浮选浸出（2 矿粉 -> 3 湿法精矿浆，4x 必经工序）
            // =========================================================================
            new OreProcessingRecipe
            {
                MachineKind = ProcessorMachineKind.OreWasher,
                InputItemName = PluginInfo.ItemNameMetalDust,
                InputCount = 2,
                OutputItemName = PluginInfo.ItemNamePurifiedMetalDust,
                OutputCount = 3,
                ByproductItemName = "Clay",
                ByproductCount = 1,
                ByproductChance = 0.40f,
                DurationSeconds = 7.0f,
                Label = "2×金属矿粉 → 3×湿法金属精矿浆（湿式磁选）"
            },
            new OreProcessingRecipe
            {
                MachineKind = ProcessorMachineKind.OreWasher,
                InputItemName = PluginInfo.ItemNameCopperDust,
                InputCount = 2,
                OutputItemName = PluginInfo.ItemNamePurifiedCopperDust,
                OutputCount = 3,
                ByproductItemName = "Sand",
                ByproductCount = 1,
                ByproductChance = 0.40f,
                DurationSeconds = 7.0f,
                Label = "2×铜矿粉 → 3×湿法铜精矿浆（泡沫浮选）"
            },
            new OreProcessingRecipe
            {
                MachineKind = ProcessorMachineKind.OreWasher,
                InputItemName = PluginInfo.ItemNameTitaniumDust,
                InputCount = 2,
                OutputItemName = PluginInfo.ItemNamePurifiedTitaniumDust,
                OutputCount = 3,
                ByproductItemName = PluginInfo.ItemNameMetalDust,
                ByproductCount = 1,
                ByproductChance = 0.35f,
                DurationSeconds = 8.0f,
                Label = "2×钛矿粉 → 3×湿法钛精矿浆（重磁选+铁伴生）"
            },
            new OreProcessingRecipe
            {
                MachineKind = ProcessorMachineKind.OreWasher,
                InputItemName = "Sand",
                InputCount = 2,
                OutputItemName = "Clay",
                OutputCount = 1,
                ByproductItemName = null,
                ByproductCount = 0,
                ByproductChance = 0f,
                DurationSeconds = 5.0f,
                Label = "2×沙子 → 1×黏土（水洗淘泥）"
            },

            // =========================================================================
            // 工业电弧炉（ElectricArcFurnace）：湿法精矿浆直接入炉 -> 水汽爆沸喷炉爆炸（禁用 3x 捷径）
            // =========================================================================
            new OreProcessingRecipe
            {
                MachineKind = ProcessorMachineKind.ElectricArcFurnace,
                InputItemName = PluginInfo.ItemNamePurifiedMetalDust,
                InputCount = 1,
                OutputItemName = null,
                OutputCount = 0,
                DurationSeconds = 1.6f,
                ExplodesOnProcess = true,
                Label = "湿法金属精矿浆 → 高温熔炼"
            },
            new OreProcessingRecipe
            {
                MachineKind = ProcessorMachineKind.ElectricArcFurnace,
                InputItemName = PluginInfo.ItemNamePurifiedCopperDust,
                InputCount = 1,
                OutputItemName = null,
                OutputCount = 0,
                DurationSeconds = 1.6f,
                ExplodesOnProcess = true,
                Label = "湿法铜精矿浆 → 高温熔炼"
            },
            new OreProcessingRecipe
            {
                MachineKind = ProcessorMachineKind.ElectricArcFurnace,
                InputItemName = PluginInfo.ItemNamePurifiedTitaniumDust,
                InputCount = 1,
                OutputItemName = null,
                OutputCount = 0,
                DurationSeconds = 1.6f,
                ExplodesOnProcess = true,
                Label = "湿法钛精矿浆 → 高温熔炼"
            },

            // =========================================================================
            // 工业化学电解槽（ChemicalElectrolyzer，180W）：湿法电积/克罗尔氯化（3 湿法精矿浆 -> 4 电解晶，实现 4x 倍增）
            // =========================================================================
            new OreProcessingRecipe
            {
                MachineKind = ProcessorMachineKind.ChemicalElectrolyzer,
                InputItemName = PluginInfo.ItemNamePurifiedMetalDust,
                InputCount = 3,
                OutputItemName = PluginInfo.ItemNameElectrolyticMetalCrystal,
                OutputCount = 4,
                ByproductItemName = "ExplosivePowder",
                ByproductCount = 1,
                ByproductChance = 0.30f,
                DurationSeconds = 9.0f,
                Label = "3×湿法金属精矿浆 → 4×电解纯铁晶（氯盐电积）"
            },
            new OreProcessingRecipe
            {
                MachineKind = ProcessorMachineKind.ChemicalElectrolyzer,
                InputItemName = PluginInfo.ItemNamePurifiedCopperDust,
                InputCount = 3,
                OutputItemName = PluginInfo.ItemNameElectrolyticCopperCrystal,
                OutputCount = 4,
                ByproductItemName = PluginInfo.ItemNameMetalDust,
                ByproductCount = 1,
                ByproductChance = 0.35f,
                DurationSeconds = 9.0f,
                Label = "3×湿法铜精矿浆 → 4×阴极电解铜晶（电解精炼）"
            },
            new OreProcessingRecipe
            {
                MachineKind = ProcessorMachineKind.ChemicalElectrolyzer,
                InputItemName = PluginInfo.ItemNamePurifiedTitaniumDust,
                InputCount = 3,
                OutputItemName = PluginInfo.ItemNameSpongeTitaniumCrystal,
                OutputCount = 4,
                ByproductItemName = "ExplosivePowder",
                ByproductCount = 1,
                ByproductChance = 0.40f,
                DurationSeconds = 10.5f,
                Label = "3×湿法钛精矿浆 → 4×海绵钛晶块（克罗尔氯化）"
            },
            new OreProcessingRecipe
            {
                MachineKind = ProcessorMachineKind.ChemicalElectrolyzer,
                InputItemName = "Sand",
                InputCount = 4,
                OutputItemName = "ExplosivePowder",
                OutputCount = 1,
                ByproductItemName = null,
                ByproductCount = 0,
                ByproductChance = 0f,
                DurationSeconds = 12.0f,
                Label = "4×沙子 → 1×爆炸粉末（卤水氯碱电解）"
            },

            // =========================================================================
            // 工业电弧炉（ElectricArcFurnace）：4x 电解晶/海绵金属真空重熔铸锭（极速）
            // =========================================================================
            new OreProcessingRecipe
            {
                MachineKind = ProcessorMachineKind.ElectricArcFurnace,
                InputItemName = PluginInfo.ItemNameElectrolyticMetalCrystal,
                InputCount = 1,
                OutputItemName = "MetalIngot",
                OutputCount = 1,
                DurationSeconds = 2.5f,
                Label = "电解纯铁晶 → 金属锭（真空重熔）"
            },
            new OreProcessingRecipe
            {
                MachineKind = ProcessorMachineKind.ElectricArcFurnace,
                InputItemName = PluginInfo.ItemNameElectrolyticCopperCrystal,
                InputCount = 1,
                OutputItemName = "CopperIngot",
                OutputCount = 1,
                DurationSeconds = 2.5f,
                Label = "阴极电解铜晶 → 铜锭（真空重熔）"
            },
            new OreProcessingRecipe
            {
                MachineKind = ProcessorMachineKind.ElectricArcFurnace,
                InputItemName = PluginInfo.ItemNameSpongeTitaniumCrystal,
                InputCount = 1,
                OutputItemName = "TitaniumIngot",
                OutputCount = 1,
                DurationSeconds = 3.0f,
                Label = "海绵钛晶块 → 钛锭（真空重熔）"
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
