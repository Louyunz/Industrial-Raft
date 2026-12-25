using IndustrialRaft.Compat;

namespace IndustrialRaft.Systems.Logistics
{
    /// <summary>
    /// 原版 Raft 储物容器（Storage_Small / Inventory）组合适配器：
    /// 零修改原版箱子代码，即可将其直接接入 IItemPortHandler，供装卸器/漏斗/传送带无损读写任意原版、模组或转基因物品。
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
            return VanillaInventoryCompat.CanAccept(_inventory, itemIndex, null);
        }

        public bool CanAccept(int itemIndex, string exclusiveString)
        {
            if (VanillaInventoryCompat.IsLockedByRemotePlayer(_storage))
            {
                return false;
            }
            return VanillaInventoryCompat.CanAccept(_inventory, itemIndex, exclusiveString);
        }

        public int TryPush(int itemIndex, int maxCount)
        {
            return TryPush(itemIndex, maxCount, null);
        }

        public int TryPush(int itemIndex, int maxCount, string exclusiveString)
        {
            if (!RaftGameFacade.IsHost || VanillaInventoryCompat.IsLockedByRemotePlayer(_storage))
            {
                return 0;
            }
            return VanillaInventoryCompat.TryAddExact(_inventory, itemIndex, maxCount, exclusiveString, _storage);
        }

        public int PeekAvailableItem(int filterItemIndex)
        {
            if (VanillaInventoryCompat.IsLockedByRemotePlayer(_storage))
            {
                return 0;
            }
            return VanillaInventoryCompat.PeekFirstMatchingItem(_inventory, filterItemIndex);
        }

        public bool TryPull(int filterItemIndex, out int itemIndex, out int count)
        {
            string ignored;
            return TryPull(filterItemIndex, out itemIndex, out count, out ignored);
        }

        public bool TryPull(int filterItemIndex, out int itemIndex, out int count, out string exclusiveString)
        {
            itemIndex = 0;
            count = 0;
            exclusiveString = null;
            if (!RaftGameFacade.IsHost || _inventory == null || VanillaInventoryCompat.IsLockedByRemotePlayer(_storage))
            {
                return false;
            }

            if (VanillaInventoryCompat.TryRemoveOneMatching(_inventory, filterItemIndex, out itemIndex, out exclusiveString, _storage))
            {
                count = 1;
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
