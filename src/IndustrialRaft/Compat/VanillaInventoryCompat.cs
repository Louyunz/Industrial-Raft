using System.Collections.Generic;

namespace IndustrialRaft.Compat
{
    /// <summary>
    /// Raft 原版储物容器（Inventory / Storage_Small）安全兼容外观层：
    /// 1. 绕过原版 Inventory.GetItemCount 在创造模式（unlimitedResources）下返回常量的机制，
    ///    直接统计 allSlots 真实堆叠数量，杜绝物品增减误判与无限复制；
    /// 2. 提供精确增减（TryAddExact / TryRemoveExact）、容积检测、物品窥探与箱体视觉刷新。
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

        public static bool CanAccept(Inventory inv, int itemIndex)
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
            for (int i = 0; i < slots.Count; i++)
            {
                Slot s = slots[i];
                if (s == null || !s.active) continue;
                if (s.IsEmpty) return true;
                if (s.itemInstance != null
                    && s.itemInstance.Valid
                    && s.itemInstance.UniqueIndex == itemIndex
                    && s.itemInstance.Amount < item.settings_Inventory.StackSize)
                {
                    return true;
                }
            }
            return false;
        }

        public static int TryAddExact(Inventory inv, int itemIndex, int maxCount, Storage_Small storage = null)
        {
            if (inv == null || itemIndex == 0 || maxCount <= 0)
            {
                return 0;
            }
            if (!CanAccept(inv, itemIndex))
            {
                return 0;
            }
            Item_Base item = ItemManager.GetItemByIndex(itemIndex);
            if (item == null)
            {
                return 0;
            }
            int before = CountRealItems(inv, itemIndex);
            inv.AddItem(item.UniqueName, maxCount);
            int after = CountRealItems(inv, itemIndex);
            int added = after - before;
            if (added > 0)
            {
                RefreshStorageVisuals(storage);
                return added;
            }
            return 0;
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
