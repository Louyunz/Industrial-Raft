using IndustrialRaft.Compat;

namespace IndustrialRaft.Systems.Logistics
{
    /// <summary>
    /// 原版 Raft 储物容器（Storage_Small / Inventory）组合适配器：
    /// 零修改原版箱子代码，即可将其直接接入 IItemPortHandler，供装卸器/漏斗/传送带读写任意原版或模组物品。
    /// 底层读写统一委托给 VanillaInventoryCompat。
    /// </summary>
    public sealed class VanillaStoragePortAdapter : IItemPortHandler
    {
        private readonly Inventory _inventory;
        private readonly Storage_Small _storage;

        public VanillaStoragePortAdapter(Inventory inventory, Storage_Small storage = null)
        {
            _inventory = inventory;
            _storage = storage;
        }

        public Storage_Small Storage { get { return _storage; } }
        public Inventory Inventory { get { return _inventory; } }

        public static VanillaStoragePortAdapter FromStorage(Storage_Small storage)
        {
            if (storage == null)
            {
                return null;
            }
            Inventory inv = storage.GetInventoryReference();
            return inv != null ? new VanillaStoragePortAdapter(inv, storage) : null;
        }

        public bool CanAccept(int itemIndex)
        {
            return VanillaInventoryCompat.CanAccept(_inventory, itemIndex);
        }

        public int TryPush(int itemIndex, int maxCount)
        {
            if (!RaftGameFacade.IsHost)
            {
                return 0;
            }
            return VanillaInventoryCompat.TryAddExact(_inventory, itemIndex, maxCount, _storage);
        }

        public int PeekAvailableItem(int filterItemIndex)
        {
            return VanillaInventoryCompat.PeekFirstMatchingItem(_inventory, filterItemIndex);
        }

        public bool TryPull(int filterItemIndex, out int itemIndex, out int count)
        {
            itemIndex = 0;
            count = 0;
            if (!RaftGameFacade.IsHost || _inventory == null)
            {
                return false;
            }

            int foundIdx = VanillaInventoryCompat.PeekFirstMatchingItem(_inventory, filterItemIndex);
            if (foundIdx == 0)
            {
                return false;
            }

            int removed = VanillaInventoryCompat.TryRemoveExact(_inventory, foundIdx, 1, _storage);
            if (removed > 0)
            {
                itemIndex = foundIdx;
                count = removed;
                return true;
            }
            return false;
        }

        /// <summary>
        /// 直接统计 allSlots 真实堆叠数量，委托给 VanillaInventoryCompat.CountRealItems。
        /// </summary>
        public int CountRealItemsInSlots(int itemIndex)
        {
            return VanillaInventoryCompat.CountRealItems(_inventory, itemIndex);
        }
    }
}
