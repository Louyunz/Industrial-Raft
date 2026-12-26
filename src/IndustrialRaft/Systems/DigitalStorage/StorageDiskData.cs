using System;
using System.Collections.Generic;

namespace IndustrialRaft.Systems.DigitalStorage
{
    public struct StorageItemKey : IEquatable<StorageItemKey>
    {
        public readonly int ItemIndex;
        public readonly string ExclusiveString;

        public StorageItemKey(int itemIndex, string exclusiveString)
        {
            ItemIndex = itemIndex;
            ExclusiveString = exclusiveString ?? string.Empty;
        }

        public bool HasMetadata
        {
            get { return !string.IsNullOrEmpty(ExclusiveString); }
        }

        public bool Equals(StorageItemKey other)
        {
            return ItemIndex == other.ItemIndex
                && string.Equals(ExclusiveString, other.ExclusiveString, StringComparison.Ordinal);
        }

        public override bool Equals(object obj)
        {
            if (!(obj is StorageItemKey))
            {
                return false;
            }
            return Equals((StorageItemKey)obj);
        }

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = ItemIndex * 397;
                hash ^= string.IsNullOrEmpty(ExclusiveString)
                    ? 0
                    : StringComparer.Ordinal.GetHashCode(ExclusiveString);
                return hash;
            }
        }

        public static bool operator ==(StorageItemKey left, StorageItemKey right)
        {
            return left.Equals(right);
        }

        public static bool operator !=(StorageItemKey left, StorageItemKey right)
        {
            return !left.Equals(right);
        }

        public override string ToString()
        {
            if (string.IsNullOrEmpty(ExclusiveString))
            {
                return ItemIndex.ToString(System.Globalization.CultureInfo.InvariantCulture);
            }
            return ItemIndex.ToString(System.Globalization.CultureInfo.InvariantCulture) + ":" + ExclusiveString;
        }
    }

    public struct StorageItemEntry
    {
        public StorageItemKey Key;
        public int Count;

        public StorageItemEntry(StorageItemKey key, int count)
        {
            Key = key;
            Count = count;
        }
    }

    /// <summary>
    /// Single digital storage disk runtime container (pure C# 5, zero Unity dependencies).
    /// Enforces both total item capacity and distinct type capacity, and forbids recursive disk-in-disk storage.
    /// </summary>
    public sealed class StorageDiskData
    {
        private readonly Dictionary<StorageItemKey, int> _entries;
        private readonly List<StorageItemKey> _order;

        public int Tier { get; private set; }
        public int MaxItems { get; private set; }
        public int MaxTypes { get; private set; }
        public int TotalItems { get; private set; }

        public int UsedTypes
        {
            get { return _entries.Count; }
        }

        public int RemainingItems
        {
            get
            {
                int rem = MaxItems - TotalItems;
                return rem > 0 ? rem : 0;
            }
        }

        public int RemainingTypes
        {
            get
            {
                int rem = MaxTypes - _entries.Count;
                return rem > 0 ? rem : 0;
            }
        }

        public float FillRatio
        {
            get
            {
                if (MaxItems <= 0)
                {
                    return 1f;
                }
                float r = (float)TotalItems / (float)MaxItems;
                if (r < 0f) return 0f;
                if (r > 1f) return 1f;
                return r;
            }
        }

        public StorageDiskData(int tier, int maxItems, int maxTypes)
        {
            Tier = tier;
            MaxItems = maxItems > 0 ? maxItems : 0;
            MaxTypes = maxTypes > 0 ? maxTypes : 0;
            TotalItems = 0;
            _entries = new Dictionary<StorageItemKey, int>();
            _order = new List<StorageItemKey>();
        }

        public bool CanAccept(int itemIndex, string exclusiveString)
        {
            if (itemIndex <= 0 || StorageDiskCodec.IsStorageDiskItem(itemIndex))
            {
                return false;
            }
            if (RemainingItems <= 0)
            {
                return false;
            }

            StorageItemKey key = new StorageItemKey(itemIndex, exclusiveString);
            if (_entries.ContainsKey(key))
            {
                return true;
            }
            return RemainingTypes > 0;
        }

        public int GetAcceptableCount(int itemIndex, string exclusiveString)
        {
            if (!CanAccept(itemIndex, exclusiveString))
            {
                return 0;
            }
            return RemainingItems;
        }

        public int TryInsert(int itemIndex, int count, string exclusiveString)
        {
            if (count <= 0 || !CanAccept(itemIndex, exclusiveString))
            {
                return 0;
            }

            int room = RemainingItems;
            int toInsert = count <= room ? count : room;
            if (toInsert <= 0)
            {
                return 0;
            }

            StorageItemKey key = new StorageItemKey(itemIndex, exclusiveString);
            int existing;
            if (_entries.TryGetValue(key, out existing))
            {
                _entries[key] = existing + toInsert;
            }
            else
            {
                _entries[key] = toInsert;
                _order.Add(key);
            }

            TotalItems += toInsert;
            return toInsert;
        }

        public int GetCount(int itemIndex, string exclusiveString)
        {
            if (itemIndex <= 0)
            {
                return 0;
            }
            StorageItemKey key = new StorageItemKey(itemIndex, exclusiveString);
            int count;
            if (_entries.TryGetValue(key, out count))
            {
                return count;
            }
            return 0;
        }

        public int TryExtract(int itemIndex, int maxCount, string exclusiveString)
        {
            if (itemIndex <= 0 || maxCount <= 0)
            {
                return 0;
            }

            StorageItemKey key = new StorageItemKey(itemIndex, exclusiveString);
            int existing;
            if (!_entries.TryGetValue(key, out existing) || existing <= 0)
            {
                return 0;
            }

            int taken = maxCount <= existing ? maxCount : existing;
            int left = existing - taken;
            if (left <= 0)
            {
                _entries.Remove(key);
                _order.Remove(key);
            }
            else
            {
                _entries[key] = left;
            }

            TotalItems -= taken;
            if (TotalItems < 0)
            {
                TotalItems = 0;
            }
            return taken;
        }

        public bool TryPeekMatch(int filterItemIndex, out StorageItemKey matchedKey, out int matchedCount)
        {
            matchedKey = default(StorageItemKey);
            matchedCount = 0;

            for (int i = 0; i < _order.Count; i++)
            {
                StorageItemKey key = _order[i];
                int count;
                if (!_entries.TryGetValue(key, out count) || count <= 0)
                {
                    continue;
                }
                if (filterItemIndex <= 0 || key.ItemIndex == filterItemIndex)
                {
                    matchedKey = key;
                    matchedCount = count;
                    return true;
                }
            }
            return false;
        }

        public bool ContainsItemIndex(int itemIndex)
        {
            if (itemIndex <= 0)
            {
                return false;
            }
            for (int i = 0; i < _order.Count; i++)
            {
                StorageItemKey key = _order[i];
                if (key.ItemIndex != itemIndex)
                {
                    continue;
                }
                int count;
                if (_entries.TryGetValue(key, out count) && count > 0)
                {
                    return true;
                }
            }
            return false;
        }

        public void SnapshotEntries(List<StorageItemEntry> output)
        {
            if (output == null)
            {
                return;
            }
            output.Clear();
            for (int i = 0; i < _order.Count; i++)
            {
                StorageItemKey key = _order[i];
                int count;
                if (_entries.TryGetValue(key, out count) && count > 0)
                {
                    output.Add(new StorageItemEntry(key, count));
                }
            }
        }

        public StorageDiskData Clone()
        {
            StorageDiskData copy = new StorageDiskData(Tier, MaxItems, MaxTypes);
            for (int i = 0; i < _order.Count; i++)
            {
                StorageItemKey key = _order[i];
                int count;
                if (_entries.TryGetValue(key, out count) && count > 0)
                {
                    copy._entries[key] = count;
                    copy._order.Add(key);
                    copy.TotalItems += count;
                }
            }
            return copy;
        }
    }
}
