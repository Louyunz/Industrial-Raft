using System;
using System.Collections.Generic;
using IndustrialRaft.Core;
using UnityEngine;

namespace IndustrialRaft.Compat
{
    /// <summary>
    /// Raft 原版物品系统与存档契约兼容层：
    /// 1. 强校验自定义 UniqueIndex 位于 RGD_Slot 的 short 安全区间 (1..32766)，避免背包/箱子读档溢出丢失；
    /// 2. 提供旧号段 (90001..90025) 与历史 short 溢出号段 (24465..24489) 到新号段 (29001..29025) 的透明迁移映射；
    /// 3. 强校验 ItemInstance_Recipe 契约（禁止 NewCost == null，避免炸毁研究台与合成表初始化）；
    /// 4. 统一管理自定义建筑与原版模板的放置规则代理映射。
    /// </summary>
    public static class ItemRegistryCompat
    {
        // 原版 RGD_Slot.itemIndex 为 short 且 short.MaxValue (32767) 作为空槽哨兵
        public const int MinSafeCustomItemIndex = 1000;
        public const int MaxSafeCustomItemIndex = short.MaxValue - 1; // 32766

        // 历史版本使用 90001..90025 号段，强转 short 后溢出为 24465..24489
        private const int LegacyBaseIndex = 90001;
        private const int LegacyOverflowBaseIndex = 24465; // unchecked((short)90001)
        private const int LegacyItemCount = 25;

        private static readonly Dictionary<int, List<Item_Base>> PlacementTemplatesByIndex =
            new Dictionary<int, List<Item_Base>>();

        private static readonly HashSet<int> WarnedInvalidIds = new HashSet<int>();

        public static List<Item_Base> GetAllAvailableItems()
        {
            if (GameReflection.ItemManagerAllAvailableItems == null)
            {
                return null;
            }
            return GameReflection.ItemManagerAllAvailableItems.GetValue(null) as List<Item_Base>;
        }

        /// <summary>
        /// 将历史 90001..90025 号段或历史 RGD_Slot short 溢出号段 (24465..24489) 映射到当前安全号段 (29001..29025)。
        /// 若非历史号段则原样返回。
        /// </summary>
        public static int RemapLegacyItemIndex(int index)
        {
            if (index >= LegacyBaseIndex && index < LegacyBaseIndex + LegacyItemCount)
            {
                return PluginInfo.ItemIndexWrench + (index - LegacyBaseIndex);
            }
            if (index >= LegacyOverflowBaseIndex && index < LegacyOverflowBaseIndex + LegacyItemCount)
            {
                return PluginInfo.ItemIndexWrench + (index - LegacyOverflowBaseIndex);
            }
            return index;
        }

        public static bool IsLegacyCustomItemIndex(int index)
        {
            return (index >= LegacyBaseIndex && index < LegacyBaseIndex + LegacyItemCount)
                || (index >= LegacyOverflowBaseIndex && index < LegacyOverflowBaseIndex + LegacyItemCount);
        }

        /// <summary>
        /// 在注入 ItemManager.allAvailableItems 前执行完整原版契约校验与兜底。
        /// </summary>
        public static bool ValidateAndInjectItem(List<Item_Base> allItems, Item_Base item)
        {
            if (allItems == null || item == null)
            {
                return false;
            }

            // 1. 校验 short 安全范围（防止 RGD_Slot 背包/箱子读档溢出）
            if (item.UniqueIndex < MinSafeCustomItemIndex || item.UniqueIndex > MaxSafeCustomItemIndex)
            {
                if (WarnedInvalidIds.Add(item.UniqueIndex) && IndustrialRaftPlugin.Log != null)
                {
                    IndustrialRaftPlugin.Log.LogWarning(string.Format(
                        "[IndustrialRaft.Compat] Custom item '{0}' UniqueIndex={1} is outside RGD_Slot short-safe range [{2}..{3}]!",
                        item.UniqueName, item.UniqueIndex, MinSafeCustomItemIndex, MaxSafeCustomItemIndex));
                }
            }

            // 2. 强制修补 ItemInstance_Recipe 契约，防止 ResearchMenuItem.SetItem 因 NewCost==null 抛 NRE
            EnsureRecipeContract(item);

            // 3. 查重与防原版冲突校验
            for (int i = 0; i < allItems.Count; i++)
            {
                Item_Base existing = allItems[i];
                if (existing == null)
                {
                    continue;
                }
                if (ReferenceEquals(existing, item))
                {
                    return true;
                }
                if (existing.UniqueIndex == item.UniqueIndex)
                {
                    if (existing.UniqueName != item.UniqueName && IndustrialRaftPlugin.Log != null)
                    {
                        IndustrialRaftPlugin.Log.LogError(string.Format(
                            "[IndustrialRaft.Compat] Item UniqueIndex conflict! Custom '{0}' ({1}) collides with existing '{2}'. Skipping injection to protect vanilla item.",
                            item.UniqueName, item.UniqueIndex, existing.UniqueName));
                    }
                    return false;
                }
            }

            allItems.Add(item);
            return true;
        }

        /// <summary>
        /// 保证任意自定义 Item_Base 满足原版 CraftingMenu 与 Inventory_ResearchTable 的非空契约。
        /// </summary>
        public static void EnsureRecipeContract(Item_Base item)
        {
            if (item == null)
            {
                return;
            }

            if (item.settings_recipe == null)
            {
                ItemInstance_Recipe empty = new ItemInstance_Recipe(CraftingCategory.Nothing, false, false, string.Empty, 0);
                empty.NewCost = new CostMultiple[0];
                item.settings_recipe = empty;
                return;
            }

            if (item.settings_recipe.NewCost == null)
            {
                item.settings_recipe.NewCost = new CostMultiple[0];
                // 无合成成本且非默认学会的物品若挂在可见分类下，会被研究台纳入并异常，强制降级为 Nothing
                if (item.settings_recipe.CraftingCategory != CraftingCategory.Nothing
                    && !item.settings_recipe.LearnedFromBeginning)
                {
                    if (IndustrialRaftPlugin.Log != null)
                    {
                        IndustrialRaftPlugin.Log.LogWarning(string.Format(
                            "[IndustrialRaft.Compat] Item '{0}' had null NewCost in category {1}; forcing CraftingCategory.Nothing.",
                            item.UniqueName, item.settings_recipe.CraftingCategory));
                    }
                    ItemInstance_Recipe fixedRecipe = new ItemInstance_Recipe(CraftingCategory.Nothing, false, false, string.Empty, 0);
                    fixedRecipe.NewCost = new CostMultiple[0];
                    item.settings_recipe = fixedRecipe;
                }
            }
        }

        public static void RegisterPlacementTemplate(int uniqueIndex, Item_Base templateItem)
        {
            if (templateItem == null)
            {
                return;
            }
            List<Item_Base> list;
            if (!PlacementTemplatesByIndex.TryGetValue(uniqueIndex, out list))
            {
                list = new List<Item_Base>();
                PlacementTemplatesByIndex[uniqueIndex] = list;
            }
            if (!list.Contains(templateItem))
            {
                list.Add(templateItem);
            }
        }

        public static bool TryGetPlacementTemplates(Item_Base customItem, out List<Item_Base> templateItems)
        {
            templateItems = null;
            if (customItem == null)
            {
                return false;
            }
            return PlacementTemplatesByIndex.TryGetValue(customItem.UniqueIndex, out templateItems)
                && templateItems != null && templateItems.Count > 0;
        }

        public static Item_Base FindVanillaItem(List<Item_Base> allItems, string uniqueName)
        {
            if (allItems == null || string.IsNullOrEmpty(uniqueName))
            {
                return null;
            }
            for (int i = 0; i < allItems.Count; i++)
            {
                if (allItems[i] != null && allItems[i].UniqueName == uniqueName)
                {
                    return allItems[i];
                }
            }
            return null;
        }

        public static Block FindCleanPlaceableTemplate(List<Item_Base> allItems, out Item_Base templateItem)
        {
            templateItem = null;
            if (allItems == null)
            {
                return null;
            }

            string[] preferred = new string[]
            {
                "Placeable_Table_Square_Small",
                "Placeable_Table_Basic",
                "Placeable_Chair_Stool_Small",
                "Placeable_Bookpile",
                "Placeable_Clock_Basic"
            };

            for (int i = 0; i < preferred.Length; i++)
            {
                Item_Base candidate = FindVanillaItem(allItems, preferred[i]);
                if (candidate != null && candidate.settings_buildable != null && candidate.settings_buildable.HasBuildablePrefabs)
                {
                    Block prefab = candidate.settings_buildable.GetBlockPrefab(DPS.Floor);
                    if (prefab == null)
                    {
                        prefab = candidate.settings_buildable.GetBlockPrefab(0);
                    }
                    if (prefab != null && prefab.GetType() == typeof(Block) && prefab.dpsType == DPS.Floor)
                    {
                        templateItem = candidate;
                        return prefab;
                    }
                }
            }

            for (int i = 0; i < allItems.Count; i++)
            {
                Item_Base candidate = allItems[i];
                if (candidate != null
                    && candidate.settings_buildable != null
                    && candidate.settings_buildable.Placeable
                    && candidate.settings_buildable.HasBuildablePrefabs)
                {
                    Block prefab = candidate.settings_buildable.GetBlockPrefab(DPS.Floor);
                    if (prefab != null && prefab.GetType() == typeof(Block))
                    {
                        templateItem = candidate;
                        return prefab;
                    }
                }
            }

            return null;
        }

        public static Block FindWallPlaceableTemplate(List<Item_Base> allItems, out Item_Base templateItem)
        {
            templateItem = null;
            if (allItems == null)
            {
                return null;
            }

            string[] preferred = new string[]
            {
                "Placeable_Painting_Crafted_1",
                "Placeable_Clock_Basic",
                "Placeable_Sign",
                "Placeable_Shelf_Small_Basic",
                "Placeable_Calendar"
            };

            for (int i = 0; i < preferred.Length; i++)
            {
                Item_Base candidate = FindVanillaItem(allItems, preferred[i]);
                if (candidate != null && candidate.settings_buildable != null && candidate.settings_buildable.HasBuildablePrefabs)
                {
                    Block prefab = candidate.settings_buildable.GetBlockPrefab(DPS.Wall);
                    if (prefab != null && prefab.GetType() == typeof(Block))
                    {
                        templateItem = candidate;
                        return prefab;
                    }
                }
            }

            for (int i = 0; i < allItems.Count; i++)
            {
                Item_Base candidate = allItems[i];
                if (candidate != null
                    && candidate.settings_buildable != null
                    && candidate.settings_buildable.Placeable
                    && candidate.settings_buildable.HasBuildablePrefabs)
                {
                    Block prefab = candidate.settings_buildable.GetBlockPrefab(DPS.Wall);
                    if (prefab != null && prefab.GetType() == typeof(Block))
                    {
                        templateItem = candidate;
                        return prefab;
                    }
                }
            }

            return null;
        }
    }
}
