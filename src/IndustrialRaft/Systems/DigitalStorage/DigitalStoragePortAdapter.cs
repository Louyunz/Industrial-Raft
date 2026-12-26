using System.Collections.Generic;
using IndustrialRaft.Compat;
using IndustrialRaft.Machines.DigitalStorage;
using IndustrialRaft.Systems.Logistics;

namespace IndustrialRaft.Systems.DigitalStorage
{
    /// <summary>
    /// Digital storage network <-> industrial hopper (IItemPortHandler) adapter.
    /// Enforces commit 7e92533 default-deny contract:
    /// returns false/0 when offline, invalid item, storage disk item, or full.
    /// </summary>
    public sealed class DigitalStoragePortAdapter : IItemPortHandler
    {
        private readonly IMeNetworkNode _anchorNode;

        public DigitalStoragePortAdapter(IMeNetworkNode anchorNode)
        {
            _anchorNode = anchorNode;
        }

        public bool CanAccept(int itemIndex)
        {
            return CanAccept(itemIndex, null);
        }

        public bool CanAccept(int itemIndex, string exclusiveString)
        {
            if (itemIndex <= 0 || StorageDiskCodec.IsStorageDiskItem(itemIndex))
            {
                return false;
            }
            string statusKey;
            if (!DigitalStorageNetworkManager.IsAnchorOnline(_anchorNode, out statusKey))
            {
                return false;
            }
            List<DigitalStorageDriveNode> drives = DigitalStorageNetworkManager.GetNetworkDrives(_anchorNode);
            if (drives.Count == 0)
            {
                return false;
            }
            List<DigitalStorageDriveLogic> logics = DigitalStorageNetworkManager.ExtractLogics(drives);
            return DigitalStorageNetworkLogic.CanAccept(logics, itemIndex, exclusiveString);
        }

        public int TryPush(int itemIndex, int maxCount)
        {
            return TryPush(itemIndex, maxCount, null);
        }

        public int TryPush(int itemIndex, int maxCount, string exclusiveString)
        {
            if (!RaftGameFacade.IsHost || itemIndex <= 0 || maxCount <= 0 || StorageDiskCodec.IsStorageDiskItem(itemIndex))
            {
                return 0;
            }
            if (!CanAccept(itemIndex, exclusiveString))
            {
                return 0;
            }

            List<DigitalStorageDriveNode> drives = DigitalStorageNetworkManager.GetNetworkDrives(_anchorNode);
            if (drives.Count == 0)
            {
                return 0;
            }

            int[] prevItems;
            int[] prevTypes;
            List<DigitalStorageDriveLogic> logics = DigitalStorageNetworkManager.SnapshotDriveMetrics(drives, out prevItems, out prevTypes);

            bool anyMutated;
            int inserted = DigitalStorageNetworkLogic.TryInsert(logics, itemIndex, maxCount, exclusiveString, out anyMutated);
            if (anyMutated && inserted > 0)
            {
                DigitalStorageNetworkManager.MarkMutatedDrivesDirty(drives, prevItems, prevTypes, false);
                DigitalStorageNetworkManager.NotifyNetworkStateChanged();
            }
            return inserted;
        }

        public int PeekAvailableItem(int filterItemIndex)
        {
            string statusKey;
            if (!DigitalStorageNetworkManager.IsAnchorOnline(_anchorNode, out statusKey))
            {
                return 0;
            }
            List<DigitalStorageDriveNode> drives = DigitalStorageNetworkManager.GetNetworkDrives(_anchorNode);
            if (drives.Count == 0)
            {
                return 0;
            }
            List<DigitalStorageDriveLogic> logics = DigitalStorageNetworkManager.ExtractLogics(drives);
            StorageItemKey matchedKey;
            if (DigitalStorageNetworkLogic.TryPeekForHopper(logics, filterItemIndex, out matchedKey))
            {
                return matchedKey.ItemIndex;
            }
            return 0;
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

            if (!RaftGameFacade.IsHost)
            {
                return false;
            }
            string statusKey;
            if (!DigitalStorageNetworkManager.IsAnchorOnline(_anchorNode, out statusKey))
            {
                return false;
            }
            List<DigitalStorageDriveNode> drives = DigitalStorageNetworkManager.GetNetworkDrives(_anchorNode);
            if (drives.Count == 0)
            {
                return false;
            }

            int[] prevItems;
            int[] prevTypes;
            List<DigitalStorageDriveLogic> logics = DigitalStorageNetworkManager.SnapshotDriveMetrics(drives, out prevItems, out prevTypes);

            StorageItemKey pulledKey;
            int pulledCount;
            bool anyMutated;
            if (!DigitalStorageNetworkLogic.TryPullForHopper(logics, filterItemIndex, 1, out pulledKey, out pulledCount, out anyMutated)
                || pulledCount <= 0)
            {
                return false;
            }

            itemIndex = pulledKey.ItemIndex;
            count = pulledCount;
            exclusiveString = pulledKey.HasMetadata ? pulledKey.ExclusiveString : null;

            if (anyMutated)
            {
                DigitalStorageNetworkManager.MarkMutatedDrivesDirty(drives, prevItems, prevTypes, false);
                DigitalStorageNetworkManager.NotifyNetworkStateChanged();
            }
            return true;
        }
    }
}
