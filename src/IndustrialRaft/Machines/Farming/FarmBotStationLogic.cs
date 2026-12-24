using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using IndustrialRaft.Systems.Config;

namespace IndustrialRaft.Machines.Farming
{
    public enum FarmBotPhase
    {
        NoFenceStandby = 0,
        DockedIdle = 1,
        MovingToPlot = 2,
        WorkingAtPlot = 3,
        ReturningToBase = 4,
        PathBlocked = 5,
        UnpoweredOrTripped = 6
    }

    /// <summary>
    /// 携带可选 exclusiveString（转基因 IRG2| 载荷）的单件农田物料条目。
    /// </summary>
    public struct FarmItemEntry
    {
        public int ItemIndex;
        public string ExclusiveString;

        public FarmItemEntry(int itemIndex, string exclusiveString = null)
        {
            ItemIndex = itemIndex;
            ExclusiveString = string.IsNullOrEmpty(exclusiveString) ? null : exclusiveString;
        }
    }

    /// <summary>
    /// 零 Unity 依赖的农田机器人基站核心逻辑（供单元测试与运行时共用）：
    /// - 管理基站种子仓、基站产物仓与机器人随身货舱（全量保留 exclusiveString 转基因载荷）；
    /// - 实现种子优先自循环回流、产物背压阈值、按通道隔离围栏与功耗计算；
    /// - 强制无电子围栏时进入 NoFenceStandby（显示求助表情，不发车）。
    /// </summary>
    public sealed class FarmBotStationLogic
    {
        public static float ActivePowerW
        {
            get
            {
                FarmBotStationConfig cfg = GameConfigStore.GetFarmBotStationConfig();
                return cfg != null && cfg.ActivePowerW > 0f ? cfg.ActivePowerW : 120f;
            }
        }

        public static float StandbyPowerW
        {
            get
            {
                FarmBotStationConfig cfg = GameConfigStore.GetFarmBotStationConfig();
                return cfg != null && cfg.StandbyPowerW > 0f ? cfg.StandbyPowerW : 15f;
            }
        }

        public static int SeedBufferCapacity
        {
            get
            {
                FarmBotStationConfig cfg = GameConfigStore.GetFarmBotStationConfig();
                return cfg != null && cfg.SeedBufferCapacity > 0 ? cfg.SeedBufferCapacity : 32;
            }
        }

        public static int OutputBufferCapacity
        {
            get
            {
                FarmBotStationConfig cfg = GameConfigStore.GetFarmBotStationConfig();
                return cfg != null && cfg.OutputBufferCapacity > 0 ? cfg.OutputBufferCapacity : 32;
            }
        }

        public static int BotCargoCapacity
        {
            get
            {
                FarmBotStationConfig cfg = GameConfigStore.GetFarmBotStationConfig();
                return cfg != null && cfg.BotCargoCapacity > 0 ? cfg.BotCargoCapacity : 16;
            }
        }

        public static int MinFreeCargoForHarvest
        {
            get
            {
                FarmBotStationConfig cfg = GameConfigStore.GetFarmBotStationConfig();
                return cfg != null && cfg.MinFreeCargoForHarvest > 0 ? cfg.MinFreeCargoForHarvest : 4;
            }
        }

        public static float BotMoveSpeed1xMps
        {
            get
            {
                FarmBotStationConfig cfg = GameConfigStore.GetFarmBotStationConfig();
                return cfg != null && cfg.BotMoveSpeed1xMps > 0.1f ? cfg.BotMoveSpeed1xMps : 2.1f;
            }
        }

        public static float BotMoveSpeed2xMps
        {
            get
            {
                FarmBotStationConfig cfg = GameConfigStore.GetFarmBotStationConfig();
                return cfg != null && cfg.BotMoveSpeed2xMps > 0.1f ? cfg.BotMoveSpeed2xMps : 3.4f;
            }
        }

        public static float WorkDuration1xSec
        {
            get
            {
                FarmBotStationConfig cfg = GameConfigStore.GetFarmBotStationConfig();
                return cfg != null && cfg.WorkDuration1xSec > 0.05f ? cfg.WorkDuration1xSec : 1.0f;
            }
        }

        public static float WorkDuration2xSec
        {
            get
            {
                FarmBotStationConfig cfg = GameConfigStore.GetFarmBotStationConfig();
                return cfg != null && cfg.WorkDuration2xSec > 0.05f ? cfg.WorkDuration2xSec : 0.55f;
            }
        }

        public static bool AllowTreeHarvest
        {
            get
            {
                FarmBotStationConfig cfg = GameConfigStore.GetFarmBotStationConfig();
                return cfg == null || cfg.AllowTreeHarvest;
            }
        }

        private readonly List<FarmItemEntry> _seedBuffer = new List<FarmItemEntry>(32);
        private readonly List<FarmItemEntry> _outputBuffer = new List<FarmItemEntry>(32);
        private readonly List<FarmItemEntry> _botSeedCargo = new List<FarmItemEntry>(16);
        private readonly List<FarmItemEntry> _botHarvestCargo = new List<FarmItemEntry>(16);

        private int _seedCapacityOverride;
        private int _outputCapacityOverride;
        private int _botCargoCapacityOverride;

        public bool SwitchOn = true;
        public int SpeedTier = 1;
        public int FenceChannel = 0; // 0..3 四通道
        public int FilterSeedItemIndex = 0;
        public FarmBotPhase Phase = FarmBotPhase.NoFenceStandby;

        public FarmBotStationLogic(int seedCapacity = 0, int outputCapacity = 0, int botCargoCapacity = 0)
        {
            _seedCapacityOverride = seedCapacity;
            _outputCapacityOverride = outputCapacity;
            _botCargoCapacityOverride = botCargoCapacity;
        }

        public int EffectiveSeedCapacity
        {
            get { return _seedCapacityOverride > 0 ? _seedCapacityOverride : SeedBufferCapacity; }
        }

        public int EffectiveOutputCapacity
        {
            get { return _outputCapacityOverride > 0 ? _outputCapacityOverride : OutputBufferCapacity; }
        }

        public int EffectiveBotCargoCapacity
        {
            get { return _botCargoCapacityOverride > 0 ? _botCargoCapacityOverride : BotCargoCapacity; }
        }

        public int SeedCount { get { return _seedBuffer.Count; } }
        public int OutputCount { get { return _outputBuffer.Count; } }
        public int BotSeedCount { get { return _botSeedCargo.Count; } }
        public int BotHarvestCount { get { return _botHarvestCargo.Count; } }
        public int BotTotalCargoCount { get { return _botSeedCargo.Count + _botHarvestCargo.Count; } }
        public int BotFreeCargoSlots { get { return Math.Max(0, EffectiveBotCargoCapacity - BotTotalCargoCount); } }
        public int OutputFreeSlots { get { return Math.Max(0, EffectiveOutputCapacity - _outputBuffer.Count); } }

        public bool MatchesSeedFilter(int itemIndex)
        {
            return itemIndex > 0 && (FilterSeedItemIndex == 0 || FilterSeedItemIndex == itemIndex);
        }

        public bool CanAcceptSeedInput(int itemIndex, bool isPlantableSeed)
        {
            return isPlantableSeed
                && MatchesSeedFilter(itemIndex)
                && _seedBuffer.Count < EffectiveSeedCapacity;
        }

        public bool TryPushSeedInput(int itemIndex, string exclusiveString, bool isPlantableSeed)
        {
            if (!CanAcceptSeedInput(itemIndex, isPlantableSeed))
            {
                return false;
            }
            _seedBuffer.Add(new FarmItemEntry(itemIndex, exclusiveString));
            return true;
        }

        public bool TryTakeSeedFromStation(out FarmItemEntry entry)
        {
            entry = default(FarmItemEntry);
            if (_seedBuffer.Count == 0)
            {
                return false;
            }
            entry = _seedBuffer[_seedBuffer.Count - 1];
            _seedBuffer.RemoveAt(_seedBuffer.Count - 1);
            return true;
        }

        public int PeekOutputItem(int filterItemIndex)
        {
            for (int i = 0; i < _outputBuffer.Count; i++)
            {
                int idx = _outputBuffer[i].ItemIndex;
                if (idx != 0 && (filterItemIndex == 0 || filterItemIndex == idx))
                {
                    return idx;
                }
            }
            return 0;
        }

        public bool TryPullOutput(int filterItemIndex, out FarmItemEntry entry)
        {
            entry = default(FarmItemEntry);
            for (int i = 0; i < _outputBuffer.Count; i++)
            {
                if (_outputBuffer[i].ItemIndex != 0
                    && (filterItemIndex == 0 || filterItemIndex == _outputBuffer[i].ItemIndex))
                {
                    entry = _outputBuffer[i];
                    _outputBuffer.RemoveAt(i);
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// 发车前从基站种子仓装载一批种子至机器人随身种子舱（最多装载一半随身货舱容量，预留收获空间）。
        /// </summary>
        public int LoadBotSeedsForDeparture()
        {
            int maxSeedsToCarry = Math.Max(2, EffectiveBotCargoCapacity / 2);
            int loaded = 0;
            while (_botSeedCargo.Count < maxSeedsToCarry && BotFreeCargoSlots > 0 && _seedBuffer.Count > 0)
            {
                int pickIdx = -1;
                if (FilterSeedItemIndex != 0)
                {
                    for (int i = 0; i < _seedBuffer.Count; i++)
                    {
                        if (_seedBuffer[i].ItemIndex == FilterSeedItemIndex)
                        {
                            pickIdx = i;
                            break;
                        }
                    }
                }
                else
                {
                    pickIdx = 0;
                }

                if (pickIdx < 0)
                {
                    break;
                }

                _botSeedCargo.Add(_seedBuffer[pickIdx]);
                _seedBuffer.RemoveAt(pickIdx);
                loaded++;
            }
            return loaded;
        }

        /// <summary>
        /// 机器人在农田收获单件产物：若本身为可种种子且满足过滤且种子舱有空位，可直接作为就地补种储备，否则进入收获舱。
        /// </summary>
        public bool TryAddBotHarvestedItem(int itemIndex, string exclusiveString, bool isPlantableSeed)
        {
            if (itemIndex == 0)
            {
                return false;
            }
            int maxSeedsToCarry = Math.Max(2, EffectiveBotCargoCapacity / 2);
            if (isPlantableSeed
                && MatchesSeedFilter(itemIndex)
                && _botSeedCargo.Count < maxSeedsToCarry
                && BotFreeCargoSlots > 0)
            {
                _botSeedCargo.Add(new FarmItemEntry(itemIndex, exclusiveString));
                return true;
            }
            if (BotFreeCargoSlots > 0)
            {
                _botHarvestCargo.Add(new FarmItemEntry(itemIndex, exclusiveString));
                return true;
            }
            // 极端情况下（如转基因多倍掉落瞬间溢出随身货舱）直接回落进基站缓存，绝不丢件
            return TryDepositDirectToStation(itemIndex, exclusiveString, isPlantableSeed);
        }

        /// <summary>
        /// 机器人按种植箱允许的种子列表从随身种子舱取出 1 颗匹配种子（完整保留 exclusiveString）。
        /// </summary>
        public bool TryConsumeBotSeedForPlot(Func<int, bool> plotAcceptsSeed, out FarmItemEntry seed)
        {
            seed = default(FarmItemEntry);
            if (plotAcceptsSeed == null || _botSeedCargo.Count == 0)
            {
                return false;
            }
            for (int i = 0; i < _botSeedCargo.Count; i++)
            {
                FarmItemEntry cand = _botSeedCargo[i];
                if (MatchesSeedFilter(cand.ItemIndex) && plotAcceptsSeed(cand.ItemIndex))
                {
                    seed = cand;
                    _botSeedCargo.RemoveAt(i);
                    return true;
                }
            }
            return false;
        }

        public bool HasAnyBotSeedForPlot(Func<int, bool> plotAcceptsSeed)
        {
            if (plotAcceptsSeed == null)
            {
                return false;
            }
            for (int i = 0; i < _botSeedCargo.Count; i++)
            {
                if (MatchesSeedFilter(_botSeedCargo[i].ItemIndex) && plotAcceptsSeed(_botSeedCargo[i].ItemIndex))
                {
                    return true;
                }
            }
            return false;
        }

        public bool HasAnyStationSeedForPlot(Func<int, bool> plotAcceptsSeed)
        {
            if (plotAcceptsSeed == null)
            {
                return false;
            }
            for (int i = 0; i < _seedBuffer.Count; i++)
            {
                if (MatchesSeedFilter(_seedBuffer[i].ItemIndex) && plotAcceptsSeed(_seedBuffer[i].ItemIndex))
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// 机器人返航基站提交全部随身货物：
        /// 1. 随身种子优先回流基站种子仓，溢出送入产物仓；
        /// 2. 随身收获产物中若为合法种子且符合过滤且种子仓未满，同样优先回流自循环，其余入产物仓；
        /// 3. 若基站两仓均满，未提交的货物安全留在机器人货舱中等待下次提交（绝不丢失）。
        /// </summary>
        public int UnloadBotCargoToStation(Func<int, bool> isPlantableSeed)
        {
            int moved = 0;

            for (int i = _botHarvestCargo.Count - 1; i >= 0; i--)
            {
                FarmItemEntry entry = _botHarvestCargo[i];
                bool plantable = isPlantableSeed != null && isPlantableSeed(entry.ItemIndex);
                if (TryDepositDirectToStation(entry.ItemIndex, entry.ExclusiveString, plantable))
                {
                    _botHarvestCargo.RemoveAt(i);
                    moved++;
                }
            }

            for (int i = _botSeedCargo.Count - 1; i >= 0; i--)
            {
                FarmItemEntry entry = _botSeedCargo[i];
                if (TryDepositDirectToStation(entry.ItemIndex, entry.ExclusiveString, true))
                {
                    _botSeedCargo.RemoveAt(i);
                    moved++;
                }
            }

            return moved;
        }

        public bool TryDepositDirectToStation(int itemIndex, string exclusiveString, bool isPlantableSeed)
        {
            if (itemIndex == 0)
            {
                return false;
            }
            if (isPlantableSeed && MatchesSeedFilter(itemIndex) && _seedBuffer.Count < EffectiveSeedCapacity)
            {
                _seedBuffer.Add(new FarmItemEntry(itemIndex, exclusiveString));
                return true;
            }
            if (_outputBuffer.Count < EffectiveOutputCapacity)
            {
                _outputBuffer.Add(new FarmItemEntry(itemIndex, exclusiveString));
                return true;
            }
            return false;
        }

        public void DrainAllItems(List<FarmItemEntry> outItems)
        {
            if (outItems != null)
            {
                outItems.AddRange(_seedBuffer);
                outItems.AddRange(_outputBuffer);
                outItems.AddRange(_botSeedCargo);
                outItems.AddRange(_botHarvestCargo);
            }
            _seedBuffer.Clear();
            _outputBuffer.Clear();
            _botSeedCargo.Clear();
            _botHarvestCargo.Clear();
        }

        public static float ComputeDemandPowerW(bool switchOn, FarmBotPhase phase, float activeW, float standbyW)
        {
            if (!switchOn)
            {
                return 0f;
            }
            if (phase == FarmBotPhase.MovingToPlot
                || phase == FarmBotPhase.WorkingAtPlot
                || phase == FarmBotPhase.ReturningToBase)
            {
                return activeW;
            }
            return standbyW;
        }

        public string SerializeSeedBuffer() { return SerializeList(_seedBuffer); }
        public string SerializeOutputBuffer() { return SerializeList(_outputBuffer); }
        public string SerializeBotSeedCargo() { return SerializeList(_botSeedCargo); }
        public string SerializeBotHarvestCargo() { return SerializeList(_botHarvestCargo); }

        public void DeserializeSeedBuffer(string raw) { DeserializeList(raw, _seedBuffer, EffectiveSeedCapacity); }
        public void DeserializeOutputBuffer(string raw) { DeserializeList(raw, _outputBuffer, EffectiveOutputCapacity); }
        public void DeserializeBotSeedCargo(string raw) { DeserializeList(raw, _botSeedCargo, EffectiveBotCargoCapacity); }
        public void DeserializeBotHarvestCargo(string raw) { DeserializeList(raw, _botHarvestCargo, EffectiveBotCargoCapacity); }

        private static string SerializeList(List<FarmItemEntry> list)
        {
            if (list == null || list.Count == 0)
            {
                return string.Empty;
            }
            StringBuilder sb = new StringBuilder(list.Count * 10);
            for (int i = 0; i < list.Count; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append(list[i].ItemIndex.ToString(CultureInfo.InvariantCulture));
                if (!string.IsNullOrEmpty(list[i].ExclusiveString))
                {
                    sb.Append(':');
                    sb.Append(Convert.ToBase64String(Encoding.UTF8.GetBytes(list[i].ExclusiveString)));
                }
            }
            return sb.ToString();
        }

        private static void DeserializeList(string raw, List<FarmItemEntry> target, int maxCount)
        {
            target.Clear();
            if (string.IsNullOrEmpty(raw))
            {
                return;
            }
            string[] tokens = raw.Split(',');
            for (int i = 0; i < tokens.Length && target.Count < maxCount; i++)
            {
                string tok = tokens[i];
                if (string.IsNullOrEmpty(tok)) continue;
                int colon = tok.IndexOf(':');
                string idxStr = colon > 0 ? tok.Substring(0, colon) : tok;
                string meta = null;
                if (colon > 0 && colon < tok.Length - 1)
                {
                    try
                    {
                        meta = Encoding.UTF8.GetString(Convert.FromBase64String(tok.Substring(colon + 1)));
                    }
                    catch
                    {
                        meta = null;
                    }
                }
                int idx;
                if (int.TryParse(idxStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out idx) && idx > 0)
                {
                    target.Add(new FarmItemEntry(idx, meta));
                }
            }
        }
    }
}
