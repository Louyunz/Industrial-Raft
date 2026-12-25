using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using IndustrialRaft.Core;
using IndustrialRaft.Systems;
using IndustrialRaft.Systems.Genetics;

namespace IndustrialRaft.Compat
{
    /// <summary>
    /// Raft 原版储物容器（Inventory / Storage_Small）安全兼容外观层：
    /// 1. 绕过原版 Inventory.GetItemCount 在创造模式（unlimitedResources）下返回常量的机制，
    ///    直接统计 allSlots 真实堆叠数量，杜绝物品增减误判与无限复制；
    /// 2. 对箱体（Storage_Small）使用无头安全且零音效的直接槽位增减，并经 IndustrialNetworkSync.STG_SLOTS 实时同步给客机；
    /// 3. 提供带 exclusiveString 元数据（如转基因种子/作物）的防混堆存取、远端开箱锁定判定与箱体视觉刷新。
    /// </summary>
    public static class VanillaInventoryCompat
    {
        public static bool IsLockedByRemotePlayer(Storage_Small storage)
        {
            if (storage == null || !storage.IsOpen)
            {
                return false;
            }
            if (RuntimeServices.IsServerOnly)
            {
                return true;
            }
            Network_Player local = RaftGameFacade.LocalPlayer;
            if (local != null && local.StorageManager != null && local.StorageManager.currentStorage == storage)
            {
                return false;
            }
            return true;
        }

        public static Storage_Small FindStorageByObjectIndex(uint objectIndex)
        {
            if (objectIndex == 0u || StorageManager.allStorages == null)
            {
                return null;
            }
            List<Storage_Small> all = StorageManager.allStorages;
            for (int i = 0; i < all.Count; i++)
            {
                Storage_Small st = all[i];
                if (st != null && st.ObjectIndex == objectIndex)
                {
                    return st;
                }
            }
            return null;
        }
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

            // 箱体或非玩家容器直接操作 Slot，规避原版 Inventory.AddItem 在无头服对 localPlayerInventory.hotbar 的空引用及 UI 音效刷屏
            if (storage != null || !(inv is PlayerInventory))
            {
                List<int> modifiedSlots = new List<int>();
                int directAdded = TryAddDirectToSlots(inv, item, maxCount, exclusiveString, modifiedSlots);
                if (directAdded > 0 && storage != null)
                {
                    RefreshStorageVisuals(storage);
                    IndustrialNetworkSync.BroadcastStorageSlots(storage, modifiedSlots);
                }
                return directAdded;
            }

            if (string.IsNullOrEmpty(exclusiveString))
            {
                int before = CountRealItems(inv, itemIndex, null);
                inv.AddItem(item.UniqueName, maxCount);
                int after = CountRealItems(inv, itemIndex, null);
                int added = after - before;
                return added > 0 ? added : 0;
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

            return totalAdded;
        }

        private static int TryAddDirectToSlots(
            Inventory inv,
            Item_Base item,
            int maxCount,
            string exclusiveString,
            List<int> modifiedSlots)
        {
            if (inv == null || inv.allSlots == null || item == null || maxCount <= 0)
            {
                return 0;
            }

            int maxUses = item.MaxUses > 0 ? item.MaxUses : 1;
            bool stackable = item.settings_Inventory != null && item.settings_Inventory.Stackable;
            int stackSize = (stackable && item.settings_Inventory.StackSize > 0) ? item.settings_Inventory.StackSize : 1;
            string safeExclusive = exclusiveString ?? string.Empty;

            List<Slot> slots = inv.allSlots;
            int remaining = maxCount;
            int totalAdded = 0;

            if (stackable && stackSize > 1)
            {
                for (int i = 0; i < slots.Count && remaining > 0; i++)
                {
                    Slot s = slots[i];
                    if (s == null || !s.active || s.IsEmpty || s.itemInstance == null || !s.itemInstance.Valid)
                    {
                        continue;
                    }
                    if (s.itemInstance.UniqueIndex != item.UniqueIndex || s.itemInstance.Amount >= stackSize)
                    {
                        continue;
                    }
                    if (!GeneEditorLogic.CanStackItems(s.itemInstance.exclusiveString, exclusiveString))
                    {
                        continue;
                    }
                    int space = stackSize - s.itemInstance.Amount;
                    int toAdd = remaining < space ? remaining : space;
                    s.AddItem(item, toAdd);
                    if (modifiedSlots != null)
                    {
                        modifiedSlots.Add(i);
                    }
                    totalAdded += toAdd;
                    remaining -= toAdd;
                }
            }

            for (int i = 0; i < slots.Count && remaining > 0; i++)
            {
                Slot s = slots[i];
                if (s == null || !s.active || !s.IsEmpty)
                {
                    continue;
                }
                int chunk = remaining > stackSize ? stackSize : remaining;
                ItemInstance instance = new ItemInstance(item, chunk, maxUses, safeExclusive);
                s.SetItem(instance);
                if (modifiedSlots != null)
                {
                    modifiedSlots.Add(i);
                }
                totalAdded += chunk;
                remaining -= chunk;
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

            if (storage != null)
            {
                if (inv.allSlots == null)
                {
                    return 0;
                }
                List<Slot> slots = inv.allSlots;
                List<int> modifiedSlots = new List<int>();
                int remaining = maxCount;
                int removed = 0;
                for (int i = 0; i < slots.Count && remaining > 0; i++)
                {
                    Slot s = slots[i];
                    if (s == null || !s.active || s.IsEmpty || s.itemInstance == null || !s.itemInstance.Valid)
                    {
                        continue;
                    }
                    if (s.itemInstance.UniqueIndex != itemIndex || s.itemInstance.Amount <= 0)
                    {
                        continue;
                    }
                    int avail = s.itemInstance.Amount;
                    int take = remaining < avail ? remaining : avail;
                    s.RemoveItem(take);
                    modifiedSlots.Add(i);
                    removed += take;
                    remaining -= take;
                }
                if (removed > 0)
                {
                    RefreshStorageVisuals(storage);
                    IndustrialNetworkSync.BroadcastStorageSlots(storage, modifiedSlots);
                }
                return removed;
            }

            int before = CountRealItems(inv, itemIndex);
            if (before <= 0)
            {
                return 0;
            }
            inv.RemoveItem(item.UniqueName, maxCount);
            int after = CountRealItems(inv, itemIndex);
            int playerRemoved = before - after;
            return playerRemoved > 0 ? playerRemoved : 0;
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
                if (storage != null)
                {
                    IndustrialNetworkSync.BroadcastStorageSlot(storage, i);
                }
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

        public static void ApplyClientStorageSlots(uint storageObjectIndex, string encodedSlots)
        {
            if (RaftGameFacade.IsHost || storageObjectIndex == 0u || string.IsNullOrEmpty(encodedSlots))
            {
                return;
            }
            Storage_Small storage = FindStorageByObjectIndex(storageObjectIndex);
            Inventory inv = storage != null ? storage.GetInventoryReference() : null;
            if (inv == null || inv.allSlots == null)
            {
                return;
            }

            string[] entries = encodedSlots.Split(';');
            bool anyUpdated = false;
            for (int i = 0; i < entries.Length; i++)
            {
                string entry = entries[i];
                if (string.IsNullOrEmpty(entry))
                {
                    continue;
                }
                string[] fields = entry.Split(',');
                if (fields.Length < 4)
                {
                    continue;
                }
                int slotIndex;
                int itemIndex;
                int amount;
                int uses;
                if (!int.TryParse(fields[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out slotIndex)
                    || !int.TryParse(fields[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out itemIndex)
                    || !int.TryParse(fields[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out amount)
                    || !int.TryParse(fields[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out uses))
                {
                    continue;
                }
                if (slotIndex < 0 || slotIndex >= inv.allSlots.Count)
                {
                    continue;
                }
                Slot slot = inv.allSlots[slotIndex];
                if (slot == null)
                {
                    continue;
                }
                if (itemIndex <= 0 || amount <= 0)
                {
                    slot.SetItem((ItemInstance)null);
                    anyUpdated = true;
                }
                else
                {
                    Item_Base item = ItemManager.GetItemByIndex(itemIndex);
                    if (item == null)
                    {
                        continue;
                    }
                    string exclusive = string.Empty;
                    if (fields.Length >= 5 && !string.IsNullOrEmpty(fields[4]))
                    {
                        try
                        {
                            exclusive = Encoding.UTF8.GetString(Convert.FromBase64String(fields[4]));
                        }
                        catch
                        {
                            exclusive = string.Empty;
                        }
                    }
                    int safeUses = uses > 0 ? uses : (item.MaxUses > 0 ? item.MaxUses : 1);
                    slot.SetItem(new ItemInstance(item, amount, safeUses, exclusive));
                    anyUpdated = true;
                }
            }

            if (anyUpdated)
            {
                RefreshStorageVisuals(storage);
            }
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
