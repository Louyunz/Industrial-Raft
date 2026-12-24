using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using IndustrialRaft.Systems.Config;

namespace IndustrialRaft.Machines.Mining
{
    public enum DeepVeinKind
    {
        None = 0,
        Polymetallic = 1,
        IronCopperRich = 2,
        TitaniumHydrothermal = 3
    }

    public enum DeepMiningStatus
    {
        Idle = 0,
        Deploying = 1,
        Mining = 2,
        Retracting = 3,
        NeedAnchor = 4,
        ShallowWater = 5,
        NoVein = 6,
        VeinDepleted = 7,
        NeedDrillBit = 8,
        NeedWater = 9,
        OutputFull = 10,
        NoPower = 11
    }

    public enum DeepMiningScreenHitKind
    {
        None = 0,
        SonarPing = 1,
        StartStop = 2
    }

    public struct DeepSeabedCellInfo
    {
        public int CellX;
        public int CellZ;
        public DeepVeinKind Kind;
        public int InitialReserve;
    }

    /// <summary>
    /// 深海坐标矿脉确定性模型与储量账本（零 Unity 依赖，纳入 tests/ 单元测试）：
    /// - 按 120m×120m 海域区块生成有限储量海底矿脉（多金属结核 / 铁铜富矿 / 热液钛矿脉 / 贫瘠海沟）；
    /// - 支持已开采量全局追踪与序列化持久化，杜绝原地无限凭空刷矿。
    /// </summary>
    public static class DeepSeabedVeinModel
    {
        public const float DefaultCellSizeMeters = 120f;

        public static float CellSizeMeters
        {
            get
            {
                MiningConfigRoot root = GameConfigStore.Mining;
                if (root != null && root.IsLoaded && root.CellSizeMeters > 1f)
                {
                    return root.CellSizeMeters;
                }
                return DefaultCellSizeMeters;
            }
        }

        public static void WorldToCell(float worldX, float worldZ, out int cellX, out int cellZ)
        {
            float size = CellSizeMeters;
            cellX = (int)Math.Floor(worldX / size);
            cellZ = (int)Math.Floor(worldZ / size);
        }

        public static string MakeCellKey(int cellX, int cellZ)
        {
            return cellX.ToString(CultureInfo.InvariantCulture) + ":" + cellZ.ToString(CultureInfo.InvariantCulture);
        }

        public static uint HashCell(int cellX, int cellZ, uint salt)
        {
            unchecked
            {
                uint h = 2166136261u ^ salt;
                h = (h ^ (uint)cellX) * 16777619u;
                h = (h ^ (uint)cellZ) * 16777619u;
                h ^= h >> 13;
                h *= 0x5bd1e995u;
                h ^= h >> 15;
                return h;
            }
        }

        private static bool TryParseVeinKind(string kindName, out DeepVeinKind kind)
        {
            kind = DeepVeinKind.None;
            if (string.IsNullOrEmpty(kindName)) return false;
            if (string.Equals(kindName, "None", StringComparison.OrdinalIgnoreCase)) { kind = DeepVeinKind.None; return true; }
            if (string.Equals(kindName, "Polymetallic", StringComparison.OrdinalIgnoreCase)) { kind = DeepVeinKind.Polymetallic; return true; }
            if (string.Equals(kindName, "IronCopperRich", StringComparison.OrdinalIgnoreCase)) { kind = DeepVeinKind.IronCopperRich; return true; }
            if (string.Equals(kindName, "TitaniumHydrothermal", StringComparison.OrdinalIgnoreCase)) { kind = DeepVeinKind.TitaniumHydrothermal; return true; }
            return false;
        }

        public static DeepSeabedCellInfo EvaluateCell(int cellX, int cellZ)
        {
            uint hRes = HashCell(cellX, cellZ, 0x2468ACE1u);
            DeepSeabedCellInfo info = new DeepSeabedCellInfo();
            info.CellX = cellX;
            info.CellZ = cellZ;

            MiningConfigRoot root = GameConfigStore.Mining;
            if (root != null && root.IsLoaded && root.Veins != null && root.Veins.Count > 0)
            {
                List<DeepVeinRuleConfig> veins = root.Veins;
                int totalWeight = 0;
                for (int i = 0; i < veins.Count; i++)
                {
                    if (veins[i].SpawnWeight > 0) totalWeight += veins[i].SpawnWeight;
                }
                if (totalWeight > 0)
                {
                    int roll = (int)(HashCell(cellX, cellZ, 0x13579BDFu) % (uint)totalWeight);
                    int acc = 0;
                    for (int i = 0; i < veins.Count; i++)
                    {
                        DeepVeinRuleConfig rule = veins[i];
                        if (rule.SpawnWeight <= 0) continue;
                        acc += rule.SpawnWeight;
                        if (roll < acc)
                        {
                            DeepVeinKind parsedKind;
                            if (!TryParseVeinKind(rule.Kind, out parsedKind)) parsedKind = DeepVeinKind.None;
                            info.Kind = parsedKind;
                            if (parsedKind == DeepVeinKind.None || rule.MaxReserve <= 0)
                            {
                                info.InitialReserve = 0;
                            }
                            else
                            {
                                int span = Math.Max(1, rule.MaxReserve - rule.MinReserve + 1);
                                info.InitialReserve = rule.MinReserve + (int)(hRes % (uint)span);
                            }
                            return info;
                        }
                    }
                }
            }

            uint hKind = HashCell(cellX, cellZ, 0x13579BDFu) % 100u;
            if (hKind < 25u)
            {
                info.Kind = DeepVeinKind.None;
                info.InitialReserve = 0;
            }
            else if (hKind < 60u)
            {
                info.Kind = DeepVeinKind.Polymetallic;
                info.InitialReserve = 90 + (int)(hRes % 51u); // 90..140
            }
            else if (hKind < 82u)
            {
                info.Kind = DeepVeinKind.IronCopperRich;
                info.InitialReserve = 100 + (int)(hRes % 61u); // 100..160
            }
            else
            {
                info.Kind = DeepVeinKind.TitaniumHydrothermal;
                info.InitialReserve = 60 + (int)(hRes % 51u); // 60..110
            }
            return info;
        }

        public static string RollOreDrop(DeepVeinKind kind, int cellX, int cellZ, int extractionSeq)
        {
            if (kind == DeepVeinKind.None)
            {
                return string.Empty;
            }

            uint hash = HashCell(cellX * 31 + extractionSeq, cellZ * 17 - extractionSeq, 0x9E3779B9u);

            MiningConfigRoot root = GameConfigStore.Mining;
            if (root != null && root.IsLoaded && root.Veins != null)
            {
                List<DeepVeinRuleConfig> veins = root.Veins;
                for (int i = 0; i < veins.Count; i++)
                {
                    DeepVeinKind parsedKind;
                    if (!TryParseVeinKind(veins[i].Kind, out parsedKind) || parsedKind != kind)
                    {
                        continue;
                    }
                    List<MiningDropWeightConfig> drops = veins[i].Drops;
                    if (drops != null && drops.Count > 0)
                    {
                        int totalW = 0;
                        for (int j = 0; j < drops.Count; j++)
                        {
                            if (drops[j].Weight > 0) totalW += drops[j].Weight;
                        }
                        if (totalW > 0)
                        {
                            int roll = (int)(hash % (uint)totalW);
                            int acc = 0;
                            for (int j = 0; j < drops.Count; j++)
                            {
                                if (drops[j].Weight <= 0) continue;
                                acc += drops[j].Weight;
                                if (roll < acc)
                                {
                                    return drops[j].Item;
                                }
                            }
                        }
                    }
                    break;
                }
            }

            uint r = hash % 100u;
            if (kind == DeepVeinKind.TitaniumHydrothermal)
            {
                if (r < 36u) return "TitaniumOre";
                if (r < 60u) return "MetalOre";
                if (r < 80u) return "CopperOre";
                if (r < 92u) return "Clay";
                return "Stone";
            }
            if (kind == DeepVeinKind.IronCopperRich)
            {
                if (r < 38u) return "MetalOre";
                if (r < 72u) return "CopperOre";
                if (r < 80u) return "TitaniumOre";
                if (r < 92u) return "Scrap";
                return "Stone";
            }
            if (kind == DeepVeinKind.Polymetallic)
            {
                if (r < 26u) return "MetalOre";
                if (r < 50u) return "CopperOre";
                if (r < 70u) return "Sand";
                if (r < 86u) return "Clay";
                return "Stone";
            }
            return string.Empty;
        }
    }

    public sealed class DeepSeabedVeinLedger
    {
        private readonly Dictionary<string, int> _extractedByCell = new Dictionary<string, int>(StringComparer.Ordinal);

        public void Clear()
        {
            _extractedByCell.Clear();
        }

        public int GetExtracted(int cellX, int cellZ)
        {
            int val;
            return _extractedByCell.TryGetValue(DeepSeabedVeinModel.MakeCellKey(cellX, cellZ), out val) ? val : 0;
        }

        public int GetRemainingReserve(int cellX, int cellZ, out DeepSeabedCellInfo cellInfo)
        {
            cellInfo = DeepSeabedVeinModel.EvaluateCell(cellX, cellZ);
            if (cellInfo.Kind == DeepVeinKind.None || cellInfo.InitialReserve <= 0)
            {
                return 0;
            }
            int used = GetExtracted(cellX, cellZ);
            int rem = cellInfo.InitialReserve - used;
            return rem > 0 ? rem : 0;
        }

        public bool TryConsumeOne(int cellX, int cellZ, out DeepSeabedCellInfo cellInfo, out int extractionSeq)
        {
            int rem = GetRemainingReserve(cellX, cellZ, out cellInfo);
            if (rem <= 0)
            {
                extractionSeq = 0;
                return false;
            }
            string key = DeepSeabedVeinModel.MakeCellKey(cellX, cellZ);
            int used = GetExtracted(cellX, cellZ) + 1;
            _extractedByCell[key] = used;
            extractionSeq = used;
            return true;
        }

        public string Serialize()
        {
            if (_extractedByCell.Count == 0)
            {
                return string.Empty;
            }
            StringBuilder sb = new StringBuilder();
            bool first = true;
            foreach (KeyValuePair<string, int> kv in _extractedByCell)
            {
                if (kv.Value <= 0) continue;
                if (!first) sb.Append(',');
                first = false;
                sb.Append(kv.Key);
                sb.Append('=');
                sb.Append(kv.Value.ToString(CultureInfo.InvariantCulture));
            }
            return sb.ToString();
        }

        public void MergeFromSerialized(string raw)
        {
            if (string.IsNullOrEmpty(raw))
            {
                return;
            }
            string[] entries = raw.Split(',');
            for (int i = 0; i < entries.Length; i++)
            {
                string entry = entries[i].Trim();
                if (string.IsNullOrEmpty(entry)) continue;
                int eq = entry.IndexOf('=');
                if (eq <= 0 || eq >= entry.Length - 1) continue;
                string key = entry.Substring(0, eq);
                int val;
                if (!int.TryParse(entry.Substring(eq + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out val) || val <= 0)
                {
                    continue;
                }
                int existing;
                if (!_extractedByCell.TryGetValue(key, out existing) || val > existing)
                {
                    _extractedByCell[key] = val;
                }
            }
        }
    }

    /// <summary>
    /// 深海自动采矿平台纯逻辑（零 Unity 依赖，纳入 tests/ 单元测试）：
    /// - 依赖停锚、深海海域、有限矿脉储量、工业合金钻头耐久、强制淡水管网冷却；
    /// - 维护 320×256 声呐终端命中测试、钻杆升降进度、采矿周期与混装 FIFO 出料缓冲仓。
    /// </summary>
    public sealed class DeepMiningLogic
    {
        public const int ScreenW = 320;
        public const int ScreenH = 256;

        private static DeepMiningPlatformConfig Cfg
        {
            get
            {
                MachinesConfigRoot r = GameConfigStore.Machines;
                return (r != null && r.IsLoaded) ? r.DeepMiningPlatform : null;
            }
        }

        public static float ActivePowerW { get { DeepMiningPlatformConfig c = Cfg; return (c != null && c.ActivePowerW > 0f) ? c.ActivePowerW : 540f; } }
        public static float StandbyPowerW { get { DeepMiningPlatformConfig c = Cfg; return (c != null && c.StandbyPowerW >= 0f) ? c.StandbyPowerW : 30f; } }
        public static float FreshWaterCapacity { get { DeepMiningPlatformConfig c = Cfg; return (c != null && c.FreshWaterCapacity > 0f) ? c.FreshWaterCapacity : 240f; } }
        public static float FreshWaterPerCycle { get { DeepMiningPlatformConfig c = Cfg; return (c != null && c.FreshWaterPerCycle > 0f) ? c.FreshWaterPerCycle : 18f; } }
        public static float DeployDurationSeconds { get { DeepMiningPlatformConfig c = Cfg; return (c != null && c.DeployDurationSeconds > 0f) ? c.DeployDurationSeconds : 2.5f; } }
        public static float CycleDurationSeconds { get { DeepMiningPlatformConfig c = Cfg; return (c != null && c.CycleDurationSeconds > 0f) ? c.CycleDurationSeconds : 5.0f; } }
        public static int ChargesPerDrillBit { get { DeepMiningPlatformConfig c = Cfg; return (c != null && c.ChargesPerDrillBit > 0) ? c.ChargesPerDrillBit : 24; } }
        public static int MaxBufferedDrillBits { get { DeepMiningPlatformConfig c = Cfg; return (c != null && c.MaxBufferedDrillBits > 0) ? c.MaxBufferedDrillBits : 10; } }
        public static int MaxOutputBuffer { get { DeepMiningPlatformConfig c = Cfg; return (c != null && c.MaxOutputBuffer > 0) ? c.MaxOutputBuffer : 32; } }
        public static int SonarGridRadius { get { DeepMiningPlatformConfig c = Cfg; return (c != null && c.SonarGridRadius > 0) ? c.SonarGridRadius : 2; } }

        private readonly List<string> _outputQueue = new List<string>(MaxOutputBuffer);
        private bool _isMiningEnabled = true;
        private int _bufferedDrillBits;
        private int _activeBitCharges;
        private float _drillDeploy01;
        private float _cycleProgressSeconds;
        private DeepMiningStatus _lastStatus = DeepMiningStatus.Idle;
        private float _sonarPingPulse01;

        public bool IsMiningEnabled
        {
            get { return _isMiningEnabled; }
            set { _isMiningEnabled = value; }
        }

        public int BufferedDrillBits
        {
            get { return _bufferedDrillBits; }
            set { _bufferedDrillBits = Math.Max(0, Math.Min(MaxBufferedDrillBits, value)); }
        }

        public int ActiveBitCharges
        {
            get { return _activeBitCharges; }
            set { _activeBitCharges = Math.Max(0, Math.Min(ChargesPerDrillBit, value)); }
        }

        public bool HasAnyDrillBitReady
        {
            get { return _activeBitCharges > 0 || _bufferedDrillBits > 0; }
        }

        public float DrillDeploy01
        {
            get { return _drillDeploy01; }
            set
            {
                if (value < 0f) value = 0f;
                if (value > 1f) value = 1f;
                _drillDeploy01 = value;
            }
        }

        public float CycleProgressSeconds
        {
            get { return _cycleProgressSeconds; }
            set
            {
                if (value < 0f) value = 0f;
                if (value > CycleDurationSeconds) value = CycleDurationSeconds;
                _cycleProgressSeconds = value;
            }
        }

        public float CycleProgress01
        {
            get
            {
                float r = _cycleProgressSeconds / CycleDurationSeconds;
                if (r < 0f) return 0f;
                if (r > 1f) return 1f;
                return r;
            }
        }

        public float SonarPingPulse01
        {
            get { return _sonarPingPulse01; }
            set
            {
                if (value < 0f) value = 0f;
                if (value > 1f) value = 1f;
                _sonarPingPulse01 = value;
            }
        }

        public DeepMiningStatus LastStatus
        {
            get { return _lastStatus; }
            set { _lastStatus = value; }
        }

        public int OutputCount
        {
            get { return _outputQueue.Count; }
        }

        public bool IsOutputFull
        {
            get { return _outputQueue.Count >= MaxOutputBuffer; }
        }

        public bool CanAcceptDrillBit
        {
            get { return _bufferedDrillBits < MaxBufferedDrillBits; }
        }

        public int TryInsertDrillBits(int count)
        {
            if (count <= 0) return 0;
            int space = MaxBufferedDrillBits - _bufferedDrillBits;
            int added = Math.Min(space, count);
            _bufferedDrillBits += added;
            EnsureActiveDrillBitLoaded();
            return added;
        }

        public int TryTakeDrillBits(int maxCount)
        {
            if (maxCount <= 0 || _bufferedDrillBits <= 0) return 0;
            int taken = Math.Min(_bufferedDrillBits, maxCount);
            _bufferedDrillBits -= taken;
            return taken;
        }

        public bool EnsureActiveDrillBitLoaded()
        {
            if (_activeBitCharges > 0) return true;
            if (_bufferedDrillBits > 0)
            {
                _bufferedDrillBits--;
                _activeBitCharges = ChargesPerDrillBit;
                return true;
            }
            return false;
        }

        public void TriggerSonarPing()
        {
            _sonarPingPulse01 = 1f;
        }

        public float ComputeDemandPowerW(bool isPlaced, bool switchOn)
        {
            if (!isPlaced || !switchOn)
            {
                return 0f;
            }
            if (_lastStatus == DeepMiningStatus.Mining
                || _lastStatus == DeepMiningStatus.Deploying
                || _lastStatus == DeepMiningStatus.Retracting)
            {
                return ActivePowerW;
            }
            return StandbyPowerW;
        }

        public bool StepDrilling(
            float dt,
            bool powered,
            bool anchored,
            bool isDeepWater,
            int cellX,
            int cellZ,
            DeepSeabedVeinLedger ledger,
            float availableFreshWater,
            out float waterToConsume,
            out string producedItem)
        {
            waterToConsume = 0f;
            producedItem = string.Empty;
            if (dt < 0f) dt = 0f;

            if (_sonarPingPulse01 > 0f)
            {
                _sonarPingPulse01 = Math.Max(0f, _sonarPingPulse01 - dt * 0.65f);
            }

            if (!powered)
            {
                _lastStatus = DeepMiningStatus.NoPower;
                _cycleProgressSeconds = 0f;
                return false;
            }

            if (!_isMiningEnabled)
            {
                _cycleProgressSeconds = 0f;
                if (_drillDeploy01 > 0.001f)
                {
                    _drillDeploy01 = Math.Max(0f, _drillDeploy01 - dt / DeployDurationSeconds);
                    _lastStatus = DeepMiningStatus.Retracting;
                }
                else
                {
                    _lastStatus = DeepMiningStatus.Idle;
                }
                return false;
            }

            if (!anchored)
            {
                _cycleProgressSeconds = 0f;
                if (_drillDeploy01 > 0.001f)
                {
                    _drillDeploy01 = Math.Max(0f, _drillDeploy01 - dt / (DeployDurationSeconds * 0.6f));
                }
                _lastStatus = DeepMiningStatus.NeedAnchor;
                return false;
            }

            if (!isDeepWater)
            {
                _cycleProgressSeconds = 0f;
                if (_drillDeploy01 > 0.001f)
                {
                    _drillDeploy01 = Math.Max(0f, _drillDeploy01 - dt / DeployDurationSeconds);
                }
                _lastStatus = DeepMiningStatus.ShallowWater;
                return false;
            }

            DeepSeabedCellInfo cellInfo = default(DeepSeabedCellInfo);
            int remaining = ledger != null
                ? ledger.GetRemainingReserve(cellX, cellZ, out cellInfo)
                : 0;
            if (cellInfo.Kind == DeepVeinKind.None)
            {
                _cycleProgressSeconds = 0f;
                if (_drillDeploy01 > 0.001f)
                {
                    _drillDeploy01 = Math.Max(0f, _drillDeploy01 - dt / DeployDurationSeconds);
                }
                _lastStatus = DeepMiningStatus.NoVein;
                return false;
            }

            if (remaining <= 0)
            {
                _cycleProgressSeconds = 0f;
                if (_drillDeploy01 > 0.001f)
                {
                    _drillDeploy01 = Math.Max(0f, _drillDeploy01 - dt / DeployDurationSeconds);
                }
                _lastStatus = DeepMiningStatus.VeinDepleted;
                return false;
            }

            if (IsOutputFull)
            {
                _cycleProgressSeconds = 0f;
                _lastStatus = DeepMiningStatus.OutputFull;
                return false;
            }

            if (!EnsureActiveDrillBitLoaded())
            {
                _cycleProgressSeconds = 0f;
                _lastStatus = DeepMiningStatus.NeedDrillBit;
                return false;
            }

            if (availableFreshWater + 0.001f < FreshWaterPerCycle)
            {
                _cycleProgressSeconds = 0f;
                _lastStatus = DeepMiningStatus.NeedWater;
                return false;
            }

            if (_drillDeploy01 < 0.999f)
            {
                _drillDeploy01 = Math.Min(1f, _drillDeploy01 + dt / DeployDurationSeconds);
                _lastStatus = DeepMiningStatus.Deploying;
                return false;
            }

            _lastStatus = DeepMiningStatus.Mining;
            _cycleProgressSeconds += dt;
            if (_cycleProgressSeconds < CycleDurationSeconds)
            {
                return false;
            }

            _cycleProgressSeconds = 0f;
            int seq;
            if (ledger == null || !ledger.TryConsumeOne(cellX, cellZ, out cellInfo, out seq))
            {
                _lastStatus = DeepMiningStatus.VeinDepleted;
                return false;
            }

            _activeBitCharges = Math.Max(0, _activeBitCharges - 1);
            EnsureActiveDrillBitLoaded();
            waterToConsume = FreshWaterPerCycle;
            producedItem = DeepSeabedVeinModel.RollOreDrop(cellInfo.Kind, cellX, cellZ, seq);
            if (!string.IsNullOrEmpty(producedItem))
            {
                TryEnqueueOutput(producedItem, 1);
            }
            return true;
        }

        public int TryEnqueueOutput(string itemUniqueName, int amount)
        {
            if (string.IsNullOrEmpty(itemUniqueName) || amount <= 0)
            {
                return 0;
            }
            int added = 0;
            while (added < amount && _outputQueue.Count < MaxOutputBuffer)
            {
                _outputQueue.Add(itemUniqueName);
                added++;
            }
            return added;
        }

        public bool TryDequeueOutput(out string itemUniqueName)
        {
            if (_outputQueue.Count == 0)
            {
                itemUniqueName = string.Empty;
                return false;
            }
            itemUniqueName = _outputQueue[0];
            _outputQueue.RemoveAt(0);
            return true;
        }

        public string PeekOutputItem()
        {
            return _outputQueue.Count > 0 ? _outputQueue[0] : string.Empty;
        }

        public int PeekFrontSameItemCount()
        {
            if (_outputQueue.Count == 0) return 0;
            string first = _outputQueue[0];
            int count = 1;
            for (int i = 1; i < _outputQueue.Count; i++)
            {
                if (string.Equals(_outputQueue[i], first, StringComparison.OrdinalIgnoreCase))
                {
                    count++;
                }
                else
                {
                    break;
                }
            }
            return count;
        }

        public string SerializeOutputBuffer()
        {
            if (_outputQueue.Count == 0) return string.Empty;
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < _outputQueue.Count; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append(_outputQueue[i]);
            }
            return sb.ToString();
        }

        public void DeserializeOutputBuffer(string raw)
        {
            _outputQueue.Clear();
            if (string.IsNullOrEmpty(raw)) return;
            string[] parts = raw.Split(',');
            for (int i = 0; i < parts.Length && _outputQueue.Count < MaxOutputBuffer; i++)
            {
                string item = parts[i].Trim();
                if (!string.IsNullOrEmpty(item))
                {
                    _outputQueue.Add(item);
                }
            }
        }

        // =========================================================================
        // 320×256 深海声呐终端布局与点击命中测试（左下角为 (0,0)）
        // =========================================================================

        public static void GetSonarPingButtonRect(out int x, out int y, out int w, out int h)
        {
            x = 172;
            y = 48;
            w = 138;
            h = 26;
        }

        public static void GetStartStopButtonRect(out int x, out int y, out int w, out int h)
        {
            x = 172;
            y = 14;
            w = 138;
            h = 28;
        }

        public bool TryHitTestScreen(float normX, float normY, out DeepMiningScreenHitKind hitKind)
        {
            hitKind = DeepMiningScreenHitKind.None;
            if (normX < 0f || normX > 1f || normY < 0f || normY > 1f)
            {
                return false;
            }
            int px = (int)(normX * ScreenW);
            int py = (int)(normY * ScreenH);

            int bx, by, bw, bh;
            GetSonarPingButtonRect(out bx, out by, out bw, out bh);
            if (px >= bx && px < bx + bw && py >= by && py < by + bh)
            {
                hitKind = DeepMiningScreenHitKind.SonarPing;
                return true;
            }

            GetStartStopButtonRect(out bx, out by, out bw, out bh);
            if (px >= bx && px < bx + bw && py >= by && py < by + bh)
            {
                hitKind = DeepMiningScreenHitKind.StartStop;
                return true;
            }

            return false;
        }
    }
}
