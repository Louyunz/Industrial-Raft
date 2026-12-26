using System;
using System.Collections.Generic;

namespace IndustrialRaft.Systems.DigitalStorage
{
    public struct DigitalStorageAnchorCandidate
    {
        public int ShipId;
        public bool IsBus;
        public bool IsOnline;
        public bool HasPower;
        public bool IsTripped;
        public float DistanceM;
        public float MaxRangeM;
    }

    /// <summary>
    /// Aggregates multiple online DigitalStorageDriveLogic racks into a single pooled storage network
    /// (pure C# 5, zero Unity dependencies).
    /// </summary>
    public static class DigitalStorageNetworkLogic
    {
        /// <summary>
        /// Selects the best in-range online wireless anchor strictly isolated to targetShipId.
        /// </summary>
        public static bool SelectBestWirelessAnchor(
            IList<DigitalStorageAnchorCandidate> candidates,
            int targetShipId,
            out int selectedIndex,
            out string failureLocKey)
        {
            selectedIndex = -1;
            failureLocKey = string.Empty;

            bool anyNodeExists = false;
            bool anyOnlineExists = false;
            bool anyUnpoweredExists = false;
            bool anyTrippedExists = false;
            float bestRatio = float.MaxValue;

            if (candidates != null)
            {
                for (int i = 0; i < candidates.Count; i++)
                {
                    DigitalStorageAnchorCandidate c = candidates[i];
                    if (c.ShipId != targetShipId)
                    {
                        continue;
                    }
                    anyNodeExists = true;
                    if (c.IsTripped) anyTrippedExists = true;
                    if (!c.HasPower) anyUnpoweredExists = true;
                    if (!c.IsOnline)
                    {
                        continue;
                    }

                    anyOnlineExists = true;
                    if (c.MaxRangeM > 0f && c.DistanceM <= c.MaxRangeM)
                    {
                        float ratio = c.DistanceM / c.MaxRangeM;
                        if (ratio < bestRatio)
                        {
                            bestRatio = ratio;
                            selectedIndex = i;
                        }
                    }
                }
            }

            if (selectedIndex >= 0)
            {
                return true;
            }

            if (anyOnlineExists)
            {
                failureLocKey = "me.toast.out_of_range";
            }
            else if (anyTrippedExists || anyUnpoweredExists)
            {
                failureLocKey = "me.toast.no_power";
            }
            else if (anyNodeExists)
            {
                failureLocKey = "me.toast.offline";
            }
            else
            {
                failureLocKey = "me.toast.offline";
            }
            return false;
        }
        public static void ComputeSummary(
            IList<DigitalStorageDriveLogic> drives,
            out int totalItems,
            out int totalCapacity,
            out int usedTypes,
            out int totalTypeCapacity,
            out int totalDisks)
        {
            int distinctTypes;
            ComputeSummary(
                drives,
                out totalItems,
                out totalCapacity,
                out usedTypes,
                out totalTypeCapacity,
                out distinctTypes,
                out totalDisks);
        }

        public static void ComputeSummary(
            IList<DigitalStorageDriveLogic> drives,
            out int totalItems,
            out int totalCapacity,
            out int usedTypeSlots,
            out int totalTypeSlots,
            out int distinctTypes,
            out int totalDisks)
        {
            totalItems = 0;
            totalCapacity = 0;
            usedTypeSlots = 0;
            totalTypeSlots = 0;
            distinctTypes = 0;
            totalDisks = 0;

            if (drives == null || drives.Count == 0)
            {
                return;
            }

            HashSet<StorageItemKey> uniqueKeys = new HashSet<StorageItemKey>();
            List<StorageItemEntry> scratch = new List<StorageItemEntry>();

            for (int d = 0; d < drives.Count; d++)
            {
                DigitalStorageDriveLogic drive = drives[d];
                if (drive == null || !drive.IsEnabled)
                {
                    continue;
                }
                for (int b = 0; b < DigitalStorageDriveLogic.BayCount; b++)
                {
                    StorageDiskData disk = drive.GetBayDisk(b);
                    if (disk == null)
                    {
                        continue;
                    }
                    totalDisks++;
                    totalItems += disk.TotalItems;
                    totalCapacity += disk.MaxItems;
                    usedTypeSlots += disk.UsedTypes;
                    totalTypeSlots += disk.MaxTypes;

                    disk.SnapshotEntries(scratch);
                    for (int i = 0; i < scratch.Count; i++)
                    {
                        uniqueKeys.Add(scratch[i].Key);
                    }
                }
            }

            distinctTypes = uniqueKeys.Count;
        }

        public static bool CanAccept(
            IList<DigitalStorageDriveLogic> drives,
            int itemIndex,
            string exclusiveString)
        {
            if (drives == null || itemIndex <= 0 || StorageDiskCodec.IsStorageDiskItem(itemIndex))
            {
                return false;
            }

            for (int d = 0; d < drives.Count; d++)
            {
                DigitalStorageDriveLogic drive = drives[d];
                if (drive == null || !drive.IsEnabled)
                {
                    continue;
                }
                for (int b = 0; b < DigitalStorageDriveLogic.BayCount; b++)
                {
                    StorageDiskData disk = drive.GetBayDisk(b);
                    if (disk != null && disk.CanAccept(itemIndex, exclusiveString))
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        public static int TryInsert(
            IList<DigitalStorageDriveLogic> drives,
            int itemIndex,
            int count,
            string exclusiveString,
            out bool anyMutated)
        {
            anyMutated = false;
            if (drives == null || itemIndex <= 0 || count <= 0 || StorageDiskCodec.IsStorageDiskItem(itemIndex))
            {
                return 0;
            }

            int remaining = count;
            int totalInserted = 0;

            // Pass 1: Consolidate into disks already holding this exact (ItemIndex, ExclusiveString) key.
            while (remaining > 0)
            {
                StorageDiskData bestExisting = null;
                int bestRemaining = -1;
                for (int d = 0; d < drives.Count; d++)
                {
                    DigitalStorageDriveLogic drive = drives[d];
                    if (drive == null || !drive.IsEnabled)
                    {
                        continue;
                    }
                    for (int b = 0; b < DigitalStorageDriveLogic.BayCount; b++)
                    {
                        StorageDiskData disk = drive.GetBayDisk(b);
                        if (disk == null || disk.GetCount(itemIndex, exclusiveString) <= 0)
                        {
                            continue;
                        }
                        int room = disk.RemainingItems;
                        if (room > 0 && room > bestRemaining)
                        {
                            bestRemaining = room;
                            bestExisting = disk;
                        }
                    }
                }

                if (bestExisting == null)
                {
                    break;
                }

                int inserted = bestExisting.TryInsert(itemIndex, remaining, exclusiveString);
                if (inserted <= 0)
                {
                    break;
                }
                remaining -= inserted;
                totalInserted += inserted;
            }

            // Pass 2: Allocate a new type slot, preferring highest tier and most remaining item space.
            while (remaining > 0)
            {
                StorageDiskData bestNew = null;
                int bestTier = -1;
                int bestRemaining = -1;
                for (int d = 0; d < drives.Count; d++)
                {
                    DigitalStorageDriveLogic drive = drives[d];
                    if (drive == null || !drive.IsEnabled)
                    {
                        continue;
                    }
                    for (int b = 0; b < DigitalStorageDriveLogic.BayCount; b++)
                    {
                        StorageDiskData disk = drive.GetBayDisk(b);
                        if (disk == null || !disk.CanAccept(itemIndex, exclusiveString))
                        {
                            continue;
                        }
                        int tier = disk.Tier;
                        int room = disk.RemainingItems;
                        if (tier > bestTier || (tier == bestTier && room > bestRemaining))
                        {
                            bestTier = tier;
                            bestRemaining = room;
                            bestNew = disk;
                        }
                    }
                }

                if (bestNew == null)
                {
                    break;
                }

                int inserted = bestNew.TryInsert(itemIndex, remaining, exclusiveString);
                if (inserted <= 0)
                {
                    break;
                }
                remaining -= inserted;
                totalInserted += inserted;
            }

            anyMutated = totalInserted > 0;
            return totalInserted;
        }

        public static int TryExtract(
            IList<DigitalStorageDriveLogic> drives,
            int itemIndex,
            int maxCount,
            string exclusiveString,
            out bool anyMutated)
        {
            anyMutated = false;
            if (drives == null || itemIndex <= 0 || maxCount <= 0)
            {
                return 0;
            }

            int remaining = maxCount;
            int totalExtracted = 0;

            // Drain smallest stack first to free type slots across pooled disks.
            while (remaining > 0)
            {
                StorageDiskData smallest = null;
                int smallestCount = int.MaxValue;
                for (int d = 0; d < drives.Count; d++)
                {
                    DigitalStorageDriveLogic drive = drives[d];
                    if (drive == null || !drive.IsEnabled)
                    {
                        continue;
                    }
                    for (int b = 0; b < DigitalStorageDriveLogic.BayCount; b++)
                    {
                        StorageDiskData disk = drive.GetBayDisk(b);
                        if (disk == null)
                        {
                            continue;
                        }
                        int stackCount = disk.GetCount(itemIndex, exclusiveString);
                        if (stackCount > 0 && stackCount < smallestCount)
                        {
                            smallestCount = stackCount;
                            smallest = disk;
                        }
                    }
                }

                if (smallest == null)
                {
                    break;
                }

                int extracted = smallest.TryExtract(itemIndex, remaining, exclusiveString);
                if (extracted <= 0)
                {
                    break;
                }
                remaining -= extracted;
                totalExtracted += extracted;
            }

            anyMutated = totalExtracted > 0;
            return totalExtracted;
        }

        public static bool TryPeekForHopper(
            IList<DigitalStorageDriveLogic> drives,
            int filterItemIndex,
            out StorageItemKey matchedKey)
        {
            matchedKey = default(StorageItemKey);
            if (drives == null || drives.Count == 0)
            {
                return false;
            }

            for (int d = 0; d < drives.Count; d++)
            {
                DigitalStorageDriveLogic drive = drives[d];
                if (drive == null || !drive.IsEnabled)
                {
                    continue;
                }
                for (int b = 0; b < DigitalStorageDriveLogic.BayCount; b++)
                {
                    StorageDiskData disk = drive.GetBayDisk(b);
                    if (disk == null)
                    {
                        continue;
                    }
                    int count;
                    if (disk.TryPeekMatch(filterItemIndex, out matchedKey, out count) && count > 0)
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        public static bool TryPullForHopper(
            IList<DigitalStorageDriveLogic> drives,
            int filterItemIndex,
            int maxCount,
            out StorageItemKey pulledKey,
            out int pulledCount,
            out bool anyMutated)
        {
            pulledKey = default(StorageItemKey);
            pulledCount = 0;
            anyMutated = false;

            if (drives == null || maxCount <= 0)
            {
                return false;
            }

            StorageItemKey peeked;
            if (!TryPeekForHopper(drives, filterItemIndex, out peeked))
            {
                return false;
            }

            int extracted = TryExtract(drives, peeked.ItemIndex, maxCount, peeked.ExclusiveString, out anyMutated);
            if (extracted <= 0)
            {
                return false;
            }

            pulledKey = peeked;
            pulledCount = extracted;
            return true;
        }

        public static void BuildMergedSnapshot(
            IList<DigitalStorageDriveLogic> drives,
            List<StorageItemEntry> output)
        {
            if (output == null)
            {
                return;
            }
            output.Clear();
            if (drives == null || drives.Count == 0)
            {
                return;
            }

            Dictionary<StorageItemKey, int> merged = new Dictionary<StorageItemKey, int>();
            List<StorageItemEntry> scratch = new List<StorageItemEntry>();

            for (int d = 0; d < drives.Count; d++)
            {
                DigitalStorageDriveLogic drive = drives[d];
                if (drive == null || !drive.IsEnabled)
                {
                    continue;
                }
                for (int b = 0; b < DigitalStorageDriveLogic.BayCount; b++)
                {
                    StorageDiskData disk = drive.GetBayDisk(b);
                    if (disk == null)
                    {
                        continue;
                    }
                    disk.SnapshotEntries(scratch);
                    for (int i = 0; i < scratch.Count; i++)
                    {
                        StorageItemEntry entry = scratch[i];
                        int existing;
                        if (merged.TryGetValue(entry.Key, out existing))
                        {
                            merged[entry.Key] = existing + entry.Count;
                        }
                        else
                        {
                            merged[entry.Key] = entry.Count;
                        }
                    }
                }
            }

            foreach (KeyValuePair<StorageItemKey, int> kv in merged)
            {
                if (kv.Value > 0)
                {
                    output.Add(new StorageItemEntry(kv.Key, kv.Value));
                }
            }

            output.Sort(CompareEntries);
        }

        public static bool ContainsItemIndex(IList<DigitalStorageDriveLogic> drives, int itemIndex)
        {
            if (drives == null || itemIndex <= 0)
            {
                return false;
            }
            for (int d = 0; d < drives.Count; d++)
            {
                DigitalStorageDriveLogic drive = drives[d];
                if (drive == null || !drive.IsEnabled)
                {
                    continue;
                }
                for (int b = 0; b < DigitalStorageDriveLogic.BayCount; b++)
                {
                    StorageDiskData disk = drive.GetBayDisk(b);
                    if (disk != null && disk.ContainsItemIndex(itemIndex))
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        private static int CompareEntries(StorageItemEntry a, StorageItemEntry b)
        {
            int idxCmp = a.Key.ItemIndex.CompareTo(b.Key.ItemIndex);
            if (idxCmp != 0)
            {
                return idxCmp;
            }
            return string.Compare(a.Key.ExclusiveString, b.Key.ExclusiveString, StringComparison.Ordinal);
        }
    }
}
