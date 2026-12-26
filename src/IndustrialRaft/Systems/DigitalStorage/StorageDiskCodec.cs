using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using IndustrialRaft.Systems.Config;

namespace IndustrialRaft.Systems.DigitalStorage
{
    public struct StorageDiskSummary
    {
        public int Tier;
        public int TotalItems;
        public int MaxItems;
        public int UsedTypes;
        public int MaxTypes;
        public bool IsValid;
    }

    /// <summary>
    /// Compact culture-invariant serializer/deserializer for digital storage disks (pure C# 5, zero Unity dependencies).
    /// Format: IRME1|&lt;tier&gt;|&lt;itemIdx&gt;:&lt;count&gt;[:&lt;metaB64&gt;],...
    /// Safe inside IStatefulMachine KV state dicts because StateCodec.EncodeKV escapes '|', '=', ';', '%', '\r', '\n'.
    /// </summary>
    public static class StorageDiskCodec
    {
        public const string FormatPrefix = "IRME1";

        public const int Tier1K = 1;
        public const int Tier4K = 2;
        public const int Tier16K = 3;

        // Matches PluginInfo.ItemIndexStorageDisk1K/4K/16K (kept inline to remain zero-dependency in standalone tests).
        public const int ItemIndexDisk1K = 29061;
        public const int ItemIndexDisk4K = 29062;
        public const int ItemIndexDisk16K = 29063;

        public const int Default1KMaxItems = 1024;
        public const int Default1KMaxTypes = 16;
        public const int Default4KMaxItems = 4096;
        public const int Default4KMaxTypes = 32;
        public const int Default16KMaxItems = 16384;
        public const int Default16KMaxTypes = 64;

        public static bool IsStorageDiskItem(int itemIndex)
        {
            return itemIndex == ItemIndexDisk1K
                || itemIndex == ItemIndexDisk4K
                || itemIndex == ItemIndexDisk16K;
        }

        public static bool IsValidTier(int tier)
        {
            return tier == Tier1K || tier == Tier4K || tier == Tier16K;
        }

        public static int GetTierForItemIndex(int itemIndex)
        {
            if (itemIndex == ItemIndexDisk1K) return Tier1K;
            if (itemIndex == ItemIndexDisk4K) return Tier4K;
            if (itemIndex == ItemIndexDisk16K) return Tier16K;
            return 0;
        }

        public static int GetItemIndexForTier(int tier)
        {
            if (tier == Tier1K) return ItemIndexDisk1K;
            if (tier == Tier4K) return ItemIndexDisk4K;
            if (tier == Tier16K) return ItemIndexDisk16K;
            return 0;
        }

        public static void GetDefaultCapacity(int tier, out int maxItems, out int maxTypes)
        {
            if (tier == Tier1K)
            {
                maxItems = Default1KMaxItems;
                maxTypes = Default1KMaxTypes;
                return;
            }
            if (tier == Tier4K)
            {
                maxItems = Default4KMaxItems;
                maxTypes = Default4KMaxTypes;
                return;
            }
            if (tier == Tier16K)
            {
                maxItems = Default16KMaxItems;
                maxTypes = Default16KMaxTypes;
                return;
            }
            maxItems = 0;
            maxTypes = 0;
        }

        public static void GetConfiguredCapacity(int tier, DigitalStorageConfig cfg, out int maxItems, out int maxTypes)
        {
            GetDefaultCapacity(tier, out maxItems, out maxTypes);
            if (cfg == null)
            {
                return;
            }
            if (tier == Tier1K)
            {
                if (cfg.Disk1KMaxItems > 0) maxItems = cfg.Disk1KMaxItems;
                if (cfg.Disk1KMaxTypes > 0) maxTypes = cfg.Disk1KMaxTypes;
            }
            else if (tier == Tier4K)
            {
                if (cfg.Disk4KMaxItems > 0) maxItems = cfg.Disk4KMaxItems;
                if (cfg.Disk4KMaxTypes > 0) maxTypes = cfg.Disk4KMaxTypes;
            }
            else if (tier == Tier16K)
            {
                if (cfg.Disk16KMaxItems > 0) maxItems = cfg.Disk16KMaxItems;
                if (cfg.Disk16KMaxTypes > 0) maxTypes = cfg.Disk16KMaxTypes;
            }
        }

        public static StorageDiskData CreateEmptyDisk(int tier)
        {
            return CreateEmptyDisk(tier, null);
        }

        public static StorageDiskData CreateEmptyDisk(int tier, DigitalStorageConfig cfg)
        {
            int maxItems;
            int maxTypes;
            GetConfiguredCapacity(tier, cfg, out maxItems, out maxTypes);
            return new StorageDiskData(tier, maxItems, maxTypes);
        }

        public static string Serialize(StorageDiskData data)
        {
            if (data == null || !IsValidTier(data.Tier))
            {
                return string.Empty;
            }

            List<StorageItemEntry> entries = new List<StorageItemEntry>();
            data.SnapshotEntries(entries);

            StringBuilder sb = new StringBuilder(16 + entries.Count * 12);
            sb.Append(FormatPrefix);
            sb.Append('|');
            sb.Append(data.Tier.ToString(CultureInfo.InvariantCulture));
            sb.Append('|');

            bool first = true;
            for (int i = 0; i < entries.Count; i++)
            {
                StorageItemEntry entry = entries[i];
                if (entry.Key.ItemIndex <= 0 || entry.Count <= 0 || IsStorageDiskItem(entry.Key.ItemIndex))
                {
                    continue;
                }
                if (!first)
                {
                    sb.Append(',');
                }
                first = false;
                sb.Append(entry.Key.ItemIndex.ToString(CultureInfo.InvariantCulture));
                sb.Append(':');
                sb.Append(entry.Count.ToString(CultureInfo.InvariantCulture));
                if (entry.Key.HasMetadata)
                {
                    sb.Append(':');
                    sb.Append(Convert.ToBase64String(Encoding.UTF8.GetBytes(entry.Key.ExclusiveString)));
                }
            }

            return sb.ToString();
        }

        public static bool TryDeserialize(string payload, out StorageDiskData data)
        {
            int rejected;
            return TryDeserialize(payload, 0, null, out data, out rejected);
        }

        public static bool TryDeserialize(string payload, int fallbackTier, out StorageDiskData data)
        {
            int rejected;
            return TryDeserialize(payload, fallbackTier, null, out data, out rejected);
        }

        public static bool TryDeserialize(string payload, int fallbackTier, DigitalStorageConfig cfg, out StorageDiskData data)
        {
            int rejected;
            return TryDeserialize(payload, fallbackTier, cfg, out data, out rejected);
        }

        public static bool TryDeserialize(
            string payload,
            int fallbackTier,
            DigitalStorageConfig cfg,
            out StorageDiskData data,
            out int rejectedEntries)
        {
            data = null;
            rejectedEntries = 0;

            if (string.IsNullOrEmpty(payload))
            {
                if (IsValidTier(fallbackTier))
                {
                    data = CreateEmptyDisk(fallbackTier, cfg);
                    return true;
                }
                return false;
            }

            int tier;
            int bodyStart;
            if (!TryParseHeader(payload, out tier, out bodyStart))
            {
                return false;
            }

            StorageDiskData disk = CreateEmptyDisk(tier, cfg);
            if (bodyStart >= payload.Length)
            {
                data = disk;
                return true;
            }

            int validEntries = 0;
            int pos = bodyStart;
            while (pos < payload.Length)
            {
                int comma = payload.IndexOf(',', pos);
                int end = comma >= 0 ? comma : payload.Length;
                int len = end - pos;
                if (len > 0)
                {
                    string token = payload.Substring(pos, len);
                    int itemIndex;
                    int count;
                    string meta;
                    if (TryParseEntryToken(token, out itemIndex, out count, out meta)
                        && !IsStorageDiskItem(itemIndex))
                    {
                        int inserted = disk.TryInsert(itemIndex, count, meta);
                        if (inserted > 0)
                        {
                            validEntries++;
                        }
                        else
                        {
                            rejectedEntries++;
                        }
                    }
                    else
                    {
                        rejectedEntries++;
                    }
                }
                if (comma < 0)
                {
                    break;
                }
                pos = comma + 1;
            }

            if (validEntries == 0 && rejectedEntries > 0)
            {
                return false;
            }

            data = disk;
            return true;
        }

        public static StorageDiskSummary ParseSummary(string payload, int fallbackTier)
        {
            return ParseSummary(payload, fallbackTier, null);
        }

        public static StorageDiskSummary ParseSummary(string payload, int fallbackTier, DigitalStorageConfig cfg)
        {
            StorageDiskSummary summary = new StorageDiskSummary();

            if (string.IsNullOrEmpty(payload))
            {
                if (IsValidTier(fallbackTier))
                {
                    summary.Tier = fallbackTier;
                    GetConfiguredCapacity(fallbackTier, cfg, out summary.MaxItems, out summary.MaxTypes);
                    summary.IsValid = true;
                }
                return summary;
            }

            int tier;
            int bodyStart;
            if (!TryParseHeader(payload, out tier, out bodyStart))
            {
                return summary;
            }

            summary.Tier = tier;
            GetConfiguredCapacity(tier, cfg, out summary.MaxItems, out summary.MaxTypes);

            int totalItems = 0;
            int usedTypes = 0;
            int rejected = 0;

            int pos = bodyStart;
            while (pos < payload.Length)
            {
                int comma = payload.IndexOf(',', pos);
                int end = comma >= 0 ? comma : payload.Length;
                int len = end - pos;
                if (len > 0)
                {
                    int itemIndex;
                    int count;
                    if (TryParseEntryCountsFast(payload, pos, len, out itemIndex, out count)
                        && !IsStorageDiskItem(itemIndex))
                    {
                        usedTypes++;
                        totalItems += count;
                    }
                    else
                    {
                        rejected++;
                    }
                }
                if (comma < 0)
                {
                    break;
                }
                pos = comma + 1;
            }

            if (usedTypes == 0 && rejected > 0)
            {
                return new StorageDiskSummary();
            }

            summary.TotalItems = totalItems;
            summary.UsedTypes = usedTypes;
            summary.IsValid = true;
            return summary;
        }

        private static bool TryParseHeader(string payload, out int tier, out int bodyStart)
        {
            tier = 0;
            bodyStart = 0;

            if (string.IsNullOrEmpty(payload))
            {
                return false;
            }

            int firstSep = payload.IndexOf('|');
            if (firstSep <= 0)
            {
                return false;
            }
            if (firstSep != FormatPrefix.Length
                || string.Compare(payload, 0, FormatPrefix, 0, FormatPrefix.Length, StringComparison.Ordinal) != 0)
            {
                return false;
            }

            int secondSep = payload.IndexOf('|', firstSep + 1);
            if (secondSep <= firstSep + 1)
            {
                return false;
            }

            string tierStr = payload.Substring(firstSep + 1, secondSep - firstSep - 1);
            if (!int.TryParse(tierStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out tier)
                || !IsValidTier(tier))
            {
                tier = 0;
                return false;
            }

            bodyStart = secondSep + 1;
            return true;
        }

        private static bool TryParseEntryToken(string token, out int itemIndex, out int count, out string exclusiveString)
        {
            itemIndex = 0;
            count = 0;
            exclusiveString = string.Empty;

            if (string.IsNullOrEmpty(token))
            {
                return false;
            }

            int c1 = token.IndexOf(':');
            if (c1 <= 0)
            {
                return false;
            }

            int c2 = token.IndexOf(':', c1 + 1);
            string idxStr = token.Substring(0, c1);
            string cntStr = c2 >= 0 ? token.Substring(c1 + 1, c2 - c1 - 1) : token.Substring(c1 + 1);

            if (!int.TryParse(idxStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out itemIndex) || itemIndex <= 0)
            {
                return false;
            }
            if (!int.TryParse(cntStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out count) || count <= 0)
            {
                return false;
            }

            if (c2 >= 0)
            {
                // Reject extra ':' separators inside entry token
                if (token.IndexOf(':', c2 + 1) >= 0)
                {
                    return false;
                }
                string metaB64 = token.Substring(c2 + 1);
                if (metaB64.Length > 0)
                {
                    try
                    {
                        byte[] bytes = Convert.FromBase64String(metaB64);
                        exclusiveString = Encoding.UTF8.GetString(bytes);
                    }
                    catch (FormatException)
                    {
                        return false;
                    }
                    catch (ArgumentException)
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        private static bool TryParseEntryCountsFast(string payload, int start, int length, out int itemIndex, out int count)
        {
            itemIndex = 0;
            count = 0;

            int end = start + length;
            int c1 = -1;
            int c2 = -1;
            for (int i = start; i < end; i++)
            {
                if (payload[i] == ':')
                {
                    if (c1 < 0)
                    {
                        c1 = i;
                    }
                    else if (c2 < 0)
                    {
                        c2 = i;
                    }
                    else
                    {
                        return false;
                    }
                }
            }

            if (c1 <= start)
            {
                return false;
            }

            int idxVal = 0;
            for (int i = start; i < c1; i++)
            {
                char ch = payload[i];
                if (ch < '0' || ch > '9') return false;
                int next = idxVal * 10 + (ch - '0');
                if (next < idxVal) return false;
                idxVal = next;
            }
            if (idxVal <= 0) return false;

            int cntStart = c1 + 1;
            int cntEnd = c2 >= 0 ? c2 : end;
            if (cntStart >= cntEnd)
            {
                return false;
            }

            int cntVal = 0;
            for (int i = cntStart; i < cntEnd; i++)
            {
                char ch = payload[i];
                if (ch < '0' || ch > '9') return false;
                int next = cntVal * 10 + (ch - '0');
                if (next < cntVal) return false;
                cntVal = next;
            }
            if (cntVal <= 0) return false;

            itemIndex = idxVal;
            count = cntVal;
            return true;
        }
    }
}
