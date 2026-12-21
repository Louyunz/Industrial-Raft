using System.Collections.Generic;
using IndustrialRaft.Compat;

namespace IndustrialRaft.Systems.Logistics
{
    /// <summary>
    /// 原版 Raft 储物容器（Storage_Small / Inventory）组合适配器：
    /// 零修改原版箱子代码，即可将其直接接入 IItemPortHandler，供未来装卸器/漏斗/传送带读写任意原版或模组物品。
    /// </summary>
    public sealed class VanillaStoragePortAdapter : IItemPortHandler
    {
        private readonly Inventory _inventory;

        public VanillaStoragePortAdapter(Inventory inventory)
        {
            _inventory = inventory;
        }

        public static VanillaStoragePortAdapter FromStorage(Storage_Small storage)
        {
            if (storage == null)
            {
                return null;
            }
            Inventory inv = storage.GetInventoryReference();
            return inv != null ? new VanillaStoragePortAdapter(inv) : null;
        }

        public bool CanAccept(int itemIndex)
        {
            if (_inventory == null || itemIndex == 0)
            {
                return false;
            }
            Item_Base item = ItemManager.GetItemByIndex(itemIndex);
            if (item == null)
            {
                return false;
            }
            List<Slot> slots = _inventory.allSlots;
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

        public int TryPush(int itemIndex, int maxCount)
        {
            if (!RaftGameFacade.IsHost || _inventory == null || itemIndex == 0 || maxCount <= 0)
            {
                return 0;
            }
            Item_Base item = ItemManager.GetItemByIndex(itemIndex);
            if (item == null)
            {
                return 0;
            }
            int before = _inventory.GetItemCount(item.UniqueName);
            _inventory.AddItem(item.UniqueName, maxCount);
            int after = _inventory.GetItemCount(item.UniqueName);
            int added = after - before;
            return added > 0 ? added : 0;
        }

        public int PeekAvailableItem(int filterItemIndex)
        {
            if (_inventory == null || _inventory.allSlots == null)
            {
                return 0;
            }
            List<Slot> slots = _inventory.allSlots;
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

        public bool TryPull(int filterItemIndex, out int itemIndex, out int count)
        {
            itemIndex = 0;
            count = 0;
            if (!RaftGameFacade.IsHost || _inventory == null)
            {
                return false;
            }

            int foundIdx = PeekAvailableItem(filterItemIndex);
            if (foundIdx == 0)
            {
                return false;
            }
            Item_Base item = ItemManager.GetItemByIndex(foundIdx);
            if (item == null)
            {
                return false;
            }

            int before = _inventory.GetItemCount(item.UniqueName);
            if (before <= 0)
            {
                return false;
            }
            _inventory.RemoveItem(item.UniqueName, 1);
            int after = _inventory.GetItemCount(item.UniqueName);
            if (after < before)
            {
                itemIndex = foundIdx;
                count = before - after;
                return true;
            }
            return false;
        }
    }
}
