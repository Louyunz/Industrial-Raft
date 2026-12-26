using System;
using System.Collections.Generic;
using IndustrialRaft.Systems.Config;

namespace IndustrialRaft.Systems.DigitalStorage
{
    /// <summary>
    /// 6-bay digital storage drive rack logic (pure C# 5, zero Unity dependencies).
    /// </summary>
    public sealed class DigitalStorageDriveLogic
    {
        public const int BayCount = 6;
        public const string TypeId = "MEDRV";

        private readonly StorageDiskData[] _bays = new StorageDiskData[BayCount];

        public bool IsEnabled { get; set; }

        public DigitalStorageDriveLogic()
        {
            IsEnabled = true;
        }

        public int OccupiedBayCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < BayCount; i++)
                {
                    if (_bays[i] != null)
                    {
                        count++;
                    }
                }
                return count;
            }
        }

        public int TotalItems
        {
            get
            {
                int sum = 0;
                for (int i = 0; i < BayCount; i++)
                {
                    if (_bays[i] != null)
                    {
                        sum += _bays[i].TotalItems;
                    }
                }
                return sum;
            }
        }

        public int TotalCapacity
        {
            get
            {
                int sum = 0;
                for (int i = 0; i < BayCount; i++)
                {
                    if (_bays[i] != null)
                    {
                        sum += _bays[i].MaxItems;
                    }
                }
                return sum;
            }
        }

        public int UsedTypes
        {
            get
            {
                int sum = 0;
                for (int i = 0; i < BayCount; i++)
                {
                    if (_bays[i] != null)
                    {
                        sum += _bays[i].UsedTypes;
                    }
                }
                return sum;
            }
        }

        public int TotalTypeCapacity
        {
            get
            {
                int sum = 0;
                for (int i = 0; i < BayCount; i++)
                {
                    if (_bays[i] != null)
                    {
                        sum += _bays[i].MaxTypes;
                    }
                }
                return sum;
            }
        }

        public StorageDiskData GetBayDisk(int bayIndex)
        {
            if (bayIndex < 0 || bayIndex >= BayCount)
            {
                return null;
            }
            return _bays[bayIndex];
        }

        public bool HasDisk(int bayIndex)
        {
            return GetBayDisk(bayIndex) != null;
        }

        public bool TryInsertDisk(int bayIndex, StorageDiskData disk)
        {
            if (bayIndex < 0 || bayIndex >= BayCount || disk == null || _bays[bayIndex] != null)
            {
                return false;
            }
            _bays[bayIndex] = disk;
            return true;
        }

        public bool TryEjectDisk(int bayIndex, out StorageDiskData disk)
        {
            disk = null;
            if (bayIndex < 0 || bayIndex >= BayCount || _bays[bayIndex] == null)
            {
                return false;
            }
            disk = _bays[bayIndex];
            _bays[bayIndex] = null;
            return true;
        }

        public int FindFirstEmptyBay()
        {
            for (int i = 0; i < BayCount; i++)
            {
                if (_bays[i] == null)
                {
                    return i;
                }
            }
            return -1;
        }

        public float ComputePowerDemandW(float basePowerW, float perDiskPowerW)
        {
            if (!IsEnabled)
            {
                return 0f;
            }
            float baseW = basePowerW > 0f ? basePowerW : 0f;
            float perW = perDiskPowerW > 0f ? perDiskPowerW : 0f;
            return baseW + OccupiedBayCount * perW;
        }

        public void WriteStateDict(Dictionary<string, string> state)
        {
            if (state == null)
            {
                return;
            }
            state["en"] = IsEnabled ? "1" : "0";
            for (int i = 0; i < BayCount; i++)
            {
                StorageDiskData disk = _bays[i];
                if (disk != null)
                {
                    state["b" + i.ToString(System.Globalization.CultureInfo.InvariantCulture)] =
                        StorageDiskCodec.Serialize(disk);
                }
            }
        }

        public void ReadStateDict(Dictionary<string, string> state)
        {
            ReadStateDict(state, null);
        }

        public void ReadStateDict(Dictionary<string, string> state, DigitalStorageConfig cfg)
        {
            if (state == null)
            {
                return;
            }

            string enabledRaw;
            if (state.TryGetValue("en", out enabledRaw) && !string.IsNullOrEmpty(enabledRaw))
            {
                if (enabledRaw == "1" || string.Equals(enabledRaw, "true", StringComparison.OrdinalIgnoreCase))
                {
                    IsEnabled = true;
                }
                else if (enabledRaw == "0" || string.Equals(enabledRaw, "false", StringComparison.OrdinalIgnoreCase))
                {
                    IsEnabled = false;
                }
            }

            for (int i = 0; i < BayCount; i++)
            {
                string key = "b" + i.ToString(System.Globalization.CultureInfo.InvariantCulture);
                string raw;
                if (state.TryGetValue(key, out raw) && !string.IsNullOrEmpty(raw))
                {
                    StorageDiskData disk;
                    if (StorageDiskCodec.TryDeserialize(raw, 0, cfg, out disk))
                    {
                        _bays[i] = disk;
                    }
                    else
                    {
                        _bays[i] = null;
                    }
                }
                else
                {
                    _bays[i] = null;
                }
            }
        }
    }
}
