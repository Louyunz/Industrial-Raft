using System.Collections.Generic;
using IndustrialRaft.Systems.Genetics;

namespace IndustrialRaft.Compat
{
    /// <summary>
    /// Raft 原版储物容器（Inventory / Storage_Small）安全兼容外观层：
    /// 1. 绕过原版 Inventory.GetItemCount 在创造模式（unlimitedResources）下返回常量的机制，
    ///    直接统计 allSlots 真实堆叠数量，杜绝物品增减误判与无限复制；
    /// 2. 提供精确增减（TryAddExact / TryRemoveExact）、带 exclusiveString 元数据（如转基因种子/作物）的防混堆存取与箱体视觉刷新。
    /// </summary>
    public static class VanillaInventoryCompat
    {
        /// <summary>
        /// 直接统计 allSlots 真实堆叠数量（不调用 Inventory.GetItemCount）。
        /// </summary>
        public static int CountRealItems(Inventory inv, int itemIndex)
        {
            if (inv == null || inv.allSlots == null || itemIndex == 0)
            {
                return 0;
            }
            int total = 0;
            List<Slot> slots = inv.allSlots;
            for (int i = 0; i < slots.Count; i++)
            {
                Slot s = slots[i];
                if (s == null || !s.active || s.IsEmpty || s.itemInstance == null || !s.itemInstance.Valid)
                {
                    continue;
                }
                if (s.itemInstance.UniqueIndex == itemIndex && s.itemInstance.Amount > 0)
                {
                    total += s.itemInstance.Amount;
                }
            }
            return total;
        }

        public static int CountRealItems(Inventory inv, int itemIndex, string exclusiveString)
        {
            if (inv == null || inv.allSlots == null || itemIndex == 0)
            {
                return 0;
            }
            int total = 0;
            List<Slot> slots = inv.allSlots;
            for (int i = 0; i < slots.Count; i++)
            {
                Slot s = slots[i];
                if (s == null || !s.active || s.IsEmpty || s.itemInstance == null || !s.itemInstance.Valid)
                {
                    continue;
                }
                if (s.itemInstance.UniqueIndex == itemIndex
                    && s.itemInstance.Amount > 0
                    && GeneEditorLogic.CanStackItems(s.itemInstance.exclusiveString, exclusiveString))
                {
                    total += s.itemInstance.Amount;
                }
            }
            return total;
        }

        public static bool CanAccept(Inventory inv, int itemIndex)
        {
            return CanAccept(inv, itemIndex, null);
        }

        public static bool CanAccept(Inventory inv, int itemIndex, string exclusiveString)
        {
            if (inv == null || itemIndex == 0)
            {
                return false;
            }
            Item_Base item = ItemManager.GetItemByIndex(itemIndex);
            if (item == null || item.settings_Inventory == null)
            {
                return false;
            }
            List<Slot> slots = inv.allSlots;
            if (slots == null)
            {
                return false;
            }
            bool stackable = item.settings_Inventory.Stackable;
            int stackSize = item.settings_Inventory.StackSize > 0 ? item.settings_Inventory.StackSize : 1;
            for (int i = 0; i < slots.Count; i++)
            {
                Slot s = slots[i];
                if (s == null || !s.active) continue;
                if (s.IsEmpty) return true;
                if (stackable
                    && s.itemInstance != null
                    && s.itemInstance.Valid
                    && s.itemInstance.UniqueIndex == itemIndex
                    && s.itemInstance.Amount < stackSize
                    && GeneEditorLogic.CanStackItems(s.itemInstance.exclusiveString, exclusiveString))
                {
                    return true;
                }
            }
            return false;
        }

        public static int TryAddExact(Inventory inv, int itemIndex, int maxCount, Storage_Small storage = null)
        {
            return TryAddExact(inv, itemIndex, maxCount, null, storage);
        }

        public static int TryAddExact(Inventory inv, int itemIndex, int maxCount, string exclusiveString, Storage_Small storage = null)
        {
            if (inv == null || itemIndex == 0 || maxCount <= 0)
            {
                return 0;
            }
            if (!CanAccept(inv, itemIndex, exclusiveString))
            {
                return 0;
            }
            Item_Base item = ItemManager.GetItemByIndex(itemIndex);
            if (item == null)
            {
                return 0;
            }

            if (string.IsNullOrEmpty(exclusiveString))
            {
                int before = CountRealItems(inv, itemIndex, null);
                inv.AddItem(item.UniqueName, maxCount);
                int after = CountRealItems(inv, itemIndex, null);
                int added = after - before;
                if (added > 0)
                {
                    RefreshStorageVisuals(storage);
                    return added;
                }
                return 0;
            }

            int maxUses = item.MaxUses > 0 ? item.MaxUses : 1;
            int stackSize = (item.settings_Inventory != null && item.settings_Inventory.Stackable && item.settings_Inventory.StackSize > 0)
                ? item.settings_Inventory.StackSize
                : 1;

            int remaining = maxCount;
            int totalAdded = 0;
            while (remaining > 0)
            {
                int chunk = remaining > stackSize ? stackSize : remaining;
                ItemInstance instance = new ItemInstance(item, chunk, maxUses, exclusiveString);
                inv.AddItem(instance, true);
                int addedChunk = chunk - instance.Amount;
                if (addedChunk <= 0)
                {
                    break;
                }
                totalAdded += addedChunk;
                remaining -= addedChunk;
            }

            if (totalAdded > 0)
            {
                RefreshStorageVisuals(storage);
            }
            return totalAdded;
        }

        public static int TryRemoveExact(Inventory inv, int itemIndex, int maxCount, Storage_Small storage = null)
        {
            if (inv == null || itemIndex == 0 || maxCount <= 0)
            {
                return 0;
            }
            Item_Base item = ItemManager.GetItemByIndex(itemIndex);
            if (item == null)
            {
                return 0;
            }
            int before = CountRealItems(inv, itemIndex);
            if (before <= 0)
            {
                return 0;
            }
            inv.RemoveItem(item.UniqueName, maxCount);
            int after = CountRealItems(inv, itemIndex);
            int removed = before - after;
            if (removed > 0)
            {
                RefreshStorageVisuals(storage);
                return removed;
            }
            return 0;
        }

        /// <summary>
        /// 从容器首个匹配槽位精确取出 1 件物品并返回其 exclusiveString（避免 RemoveItem(UniqueName) 误删其它基因槽位）。
        /// </summary>
        public static bool TryRemoveOneMatching(
            Inventory inv,
            int filterItemIndex,
            out int itemIndex,
            out string exclusiveString,
            Storage_Small storage = null)
        {
            itemIndex = 0;
            exclusiveString = null;
            if (inv == null || inv.allSlots == null)
            {
                return false;
            }
            List<Slot> slots = inv.allSlots;
            for (int i = 0; i < slots.Count; i++)
            {
                Slot s = slots[i];
                if (s == null || !s.active || s.IsEmpty || s.itemInstance == null || !s.itemInstance.Valid || s.itemInstance.Amount <= 0)
                {
                    continue;
                }
                int idx = s.itemInstance.UniqueIndex;
                if (filterItemIndex != 0 && idx != filterItemIndex)
                {
                    continue;
                }
                itemIndex = idx;
                exclusiveString = s.itemInstance.exclusiveString;
                s.RemoveItem(1);
                RefreshStorageVisuals(storage);
                return true;
            }
            return false;
        }

        public static int PeekFirstMatchingItem(Inventory inv, int filterItemIndex)
        {
            if (inv == null || inv.allSlots == null)
            {
                return 0;
            }
            List<Slot> slots = inv.allSlots;
            for (int i = 0; i < slots.Count; i++)
            {
                Slot s = slots[i];
                if (s == null || !s.active || s.IsEmpty || s.itemInstance == null || !s.itemInstance.Valid || s.itemInstance.Amount <= 0)
                {
                    continue;
                }
                int idx = s.itemInstance.UniqueIndex;
                if (filterItemIndex == 0 || idx == filterItemIndex)
                {
                    return idx;
                }
            }
            return 0;
        }

        public static void RefreshStorageVisuals(Storage_Small storage)
        {
            if (storage != null && GameReflection.StorageSmallUpdateFillRenderers != null)
            {
                GameReflection.StorageSmallUpdateFillRenderers.Invoke(storage, null);
            }
        }
    }
}
