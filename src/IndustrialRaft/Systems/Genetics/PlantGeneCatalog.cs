using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace IndustrialRaft.Systems.Genetics
{
    public enum CropplotTier
    {
        Small = 1,
        Medium = 2,
        Large = 3
    }

    /// <summary>
    /// 单基因单特性枚举（9 种正面基因 + 5 种负面基因）：
    /// - 每种基因仅负责 1 项明确特性，可无限叠加；
    /// - 正面基因增加复杂度，负面基因降低复杂度，净复杂度与不稳定度共同决定写入成功率。
    /// </summary>
    public enum GeneTraitId
    {
        None = 0,

        // 正面基因（复杂度 > 0）
        FastGrowth = 1,       // 速生代谢：每层生长速度 +25%（复杂度 +2）
        YieldBoost = 2,       // 高产增殖：每层收获主产物 +1（复杂度 +3）
        DroughtResist = 3,    // 蓄水抗旱：免浇水自动维持湿润（复杂度 +3）
        BeePollinator = 4,    // 花蜜传粉：蜂箱有效传粉 + 每层伴生 1 朵来源花（复杂度 +2）
        SeagullImmune = 5,    // 海鸥免疫：免疫海鸥啄食（复杂度 +3）
        SeedReturn = 6,       // 多籽繁育：每层收获额外 +35% 概率返还遗传种子（复杂度 +3）
        WoodFiber = 7,        // 木质纤维：每层收获额外产出 2 木板（复杂度 +2）
        LeafCanopy = 8,       // 棕叶再生：每层收获额外产出 2 棕榈叶（复杂度 +2）
        BonusFruit = 9,       // 热带伴果：每层收获额外伴生 1 个来源果蔬（复杂度 +3）

        // 负面基因（复杂度 < 0）
        SlowGrowth = 10,      // 代谢迟缓：每层生长速度 -20%（复杂度 -2）
        HighThirst = 11,      // 干渴脆弱：耕地水分消耗加快（复杂度 -2）
        SeagullAttract = 12,  // 招引海鸥：易被海鸥啄食（复杂度 -2）
        YieldPenalty = 13,    // 减产退化：每层收获主产物 -1，抵消高产增殖（复杂度 -3）
        SterileTendency = 14  // 低育倾向：每层额外返还种子概率 -35%（复杂度 -3）
    }

    public sealed class PlantGeneProfile
    {
        public string UniqueName;
        public string DisplayNameZh;
        public CropplotTier PlotTier;
        public float VanillaGrowMinutes;
        public bool IsTree;
        public bool VanillaPeckable;
        public string PrimaryHarvestItem;
        public string VanillaLootSummaryZh;
        public GeneTraitId[] NativeTraits;
    }

    public sealed class GeneTraitDefinition
    {
        public GeneTraitId Id;
        public string Code;
        public string NameZh;
        public string ShortTagZh;
        public string EffectSummaryZh;
        public bool IsNegative;
        public int ComplexityDelta;
    }

    public struct GeneEntry : IEquatable<GeneEntry>
    {
        public GeneTraitId TraitId;
        public string SourcePlantUniqueName;
        public int Stacks;

        public GeneEntry(GeneTraitId traitId, string sourcePlantUniqueName, int stacks)
        {
            TraitId = traitId;
            SourcePlantUniqueName = sourcePlantUniqueName ?? string.Empty;
            Stacks = stacks > 0 ? stacks : 1;
        }

        public bool SameKey(GeneTraitId traitId, string sourcePlantUniqueName)
        {
            return TraitId == traitId
                && string.Equals(SourcePlantUniqueName ?? string.Empty, sourcePlantUniqueName ?? string.Empty, StringComparison.OrdinalIgnoreCase);
        }

        public bool Equals(GeneEntry other)
        {
            return SameKey(other.TraitId, other.SourcePlantUniqueName) && Stacks == other.Stacks;
        }

        public override bool Equals(object obj)
        {
            if (obj is GeneEntry)
            {
                return Equals((GeneEntry)obj);
            }
            return false;
        }

        public override int GetHashCode()
        {
            int h = ((int)TraitId * 397) ^ Stacks;
            if (!string.IsNullOrEmpty(SourcePlantUniqueName))
            {
                h ^= StringComparer.OrdinalIgnoreCase.GetHashCode(SourcePlantUniqueName);
            }
            return h;
        }
    }

    public struct GeneDropSpec
    {
        public string ItemUniqueName;
        public int Amount;
        public bool CarryHostGenes;

        public GeneDropSpec(string itemUniqueName, int amount, bool carryHostGenes)
        {
            ItemUniqueName = itemUniqueName;
            Amount = amount;
            CarryHostGenes = carryHostGenes;
        }
    }

    /// <summary>
    /// 零 Unity 依赖的原版植物基因档案库与单基因单特性定义。
    /// 涵盖《Raft》全部 15 种种植箱原版植物的多基因构成（含正面与负面基因）。
    /// </summary>
    public static class PlantGeneCatalog
    {
        public const int MaxTraitsPerDisk = 1;
        public const string PayloadPrefix = "IRG2|";
        public const string LegacyPayloadPrefixV1 = "IRG1|";

        private static readonly Dictionary<string, PlantGeneProfile> PlantsByName;
        private static readonly Dictionary<GeneTraitId, GeneTraitDefinition> TraitsById;
        private static readonly Dictionary<string, GeneTraitId> TraitIdsByCode;
        private static readonly List<PlantGeneProfile> OrderedPlants;

        static PlantGeneCatalog()
        {
            PlantsByName = new Dictionary<string, PlantGeneProfile>(StringComparer.OrdinalIgnoreCase);
            TraitsById = new Dictionary<GeneTraitId, GeneTraitDefinition>();
            TraitIdsByCode = new Dictionary<string, GeneTraitId>(StringComparer.OrdinalIgnoreCase);
            OrderedPlants = new List<PlantGeneProfile>();

            // 正面基因（复杂度 > 0）
            RegisterTrait(GeneTraitId.FastGrowth, "FAST_GROWTH", "速生代谢", "速生", "每层生长速度 +25%", false, 2);
            RegisterTrait(GeneTraitId.YieldBoost, "YIELD_BOOST", "高产增殖", "高产", "每层收获主产物 +1", false, 3);
            RegisterTrait(GeneTraitId.DroughtResist, "DROUGHT_RESIST", "蓄水抗旱", "抗旱", "免浇水自动维持湿润", false, 3);
            RegisterTrait(GeneTraitId.BeePollinator, "BEE_POLLINATOR", "花蜜传粉", "传粉", "蜂箱传粉且每层伴生1花", false, 2);
            RegisterTrait(GeneTraitId.SeagullImmune, "SEAGULL_IMMUNE", "海鸥免疫", "抗鸥", "免疫海鸥啄食", false, 3);
            RegisterTrait(GeneTraitId.SeedReturn, "SEED_RETURN", "多籽繁育", "多籽", "每层额外+35%遗传返种", false, 3);
            RegisterTrait(GeneTraitId.WoodFiber, "WOOD_FIBER", "木质纤维", "木质", "每层额外产出 2 木板", false, 2);
            RegisterTrait(GeneTraitId.LeafCanopy, "LEAF_CANOPY", "棕叶再生", "棕叶", "每层额外产出 2 棕榈叶", false, 2);
            RegisterTrait(GeneTraitId.BonusFruit, "BONUS_FRUIT", "热带伴果", "伴果", "每层额外伴生 1 来源果蔬", false, 3);

            // 负面基因（复杂度 < 0）
            RegisterTrait(GeneTraitId.SlowGrowth, "SLOW_GROWTH", "代谢迟缓", "迟缓", "每层生长速度 -20%", true, -2);
            RegisterTrait(GeneTraitId.HighThirst, "HIGH_THIRST", "干渴脆弱", "干渴", "耕地水分消耗加快", true, -2);
            RegisterTrait(GeneTraitId.SeagullAttract, "SEAGULL_ATTRACT", "招引海鸥", "招鸥", "更易招引海鸥啄食", true, -2);
            RegisterTrait(GeneTraitId.YieldPenalty, "YIELD_PENALTY", "减产退化", "减产", "每层收获主产 -1", true, -3);
            RegisterTrait(GeneTraitId.SterileTendency, "STERILE_TENDENCY", "低育倾向", "低育", "每层额外返种率 -35%", true, -3);

            // 兼容旧 V1 编码别名
            TraitIdsByCode["TUBER_YIELD"] = GeneTraitId.YieldBoost;
            TraitIdsByCode["JUICY_HARVEST"] = GeneTraitId.BonusFruit;
            TraitIdsByCode["CLUSTER_FRUIT"] = GeneTraitId.SeedReturn;
            TraitIdsByCode["WOODY_TRUNK"] = GeneTraitId.WoodFiber;
            TraitIdsByCode["TROPICAL_CANOPY"] = GeneTraitId.BonusFruit;
            TraitIdsByCode["BANANA_BUNCH"] = GeneTraitId.BonusFruit;
            TraitIdsByCode["HARDWOOD_YIELD"] = GeneTraitId.WoodFiber;
            TraitIdsByCode["EVERGREEN_RESIN"] = GeneTraitId.SeagullImmune;

            // 小型种植箱（3格，原版可被海鸥啄食）
            RegisterPlant("Raw_Potato", "土豆", CropplotTier.Small, 5f, false, true, "Raw_Potato",
                "生土豆x2（1种2收稳定增殖）",
                new GeneTraitId[] { GeneTraitId.YieldBoost, GeneTraitId.SeagullAttract });
            RegisterPlant("Raw_Beet", "甜菜", CropplotTier.Small, 5f, false, true, "Raw_Beet",
                "生甜菜x2（速生根茎）",
                new GeneTraitId[] { GeneTraitId.FastGrowth, GeneTraitId.HighThirst });
            RegisterPlant("Seed_Flower_Black", "黑花", CropplotTier.Small, 5f, false, true, "Flower_Black",
                "黑色花朵+概率返种（蜂箱传粉）",
                new GeneTraitId[] { GeneTraitId.BeePollinator, GeneTraitId.FastGrowth, GeneTraitId.YieldPenalty });
            RegisterPlant("Seed_Flower_Blue", "蓝花", CropplotTier.Small, 5f, false, true, "Flower_Blue",
                "蓝色花朵+概率返种（蜂箱传粉）",
                new GeneTraitId[] { GeneTraitId.BeePollinator, GeneTraitId.FastGrowth, GeneTraitId.YieldPenalty });
            RegisterPlant("Seed_Flower_Red", "红花", CropplotTier.Small, 5f, false, true, "Flower_Red",
                "红色花朵+概率返种（蜂箱传粉）",
                new GeneTraitId[] { GeneTraitId.BeePollinator, GeneTraitId.FastGrowth, GeneTraitId.YieldPenalty });
            RegisterPlant("Seed_Flower_White", "白花", CropplotTier.Small, 5f, false, true, "Flower_White",
                "白色花朵+概率返种（蜂箱传粉）",
                new GeneTraitId[] { GeneTraitId.BeePollinator, GeneTraitId.FastGrowth, GeneTraitId.YieldPenalty });
            RegisterPlant("Seed_Flower_Yellow", "黄花", CropplotTier.Small, 5f, false, true, "Flower_Yellow",
                "黄色花朵+概率返种（蜂箱传粉）",
                new GeneTraitId[] { GeneTraitId.BeePollinator, GeneTraitId.FastGrowth, GeneTraitId.YieldPenalty });

            // 中型种植箱（2格，原版可被海鸥啄食）
            RegisterPlant("Seed_Watermelon", "西瓜", CropplotTier.Medium, 8f, false, true, "Watermelon",
                "西瓜+概率西瓜种子（高水分果肉）",
                new GeneTraitId[] { GeneTraitId.DroughtResist, GeneTraitId.BonusFruit, GeneTraitId.SlowGrowth });
            RegisterPlant("Seed_Pineapple", "菠萝", CropplotTier.Medium, 8f, false, true, "Pineapple",
                "菠萝+概率菠萝种子（高产多汁）",
                new GeneTraitId[] { GeneTraitId.YieldBoost, GeneTraitId.BonusFruit, GeneTraitId.HighThirst });
            RegisterPlant("Seed_Strawberry", "草莓", CropplotTier.Medium, 8f, false, true, "Strawberry",
                "草莓+概率草莓种子（簇生浆果）",
                new GeneTraitId[] { GeneTraitId.SeedReturn, GeneTraitId.SeagullAttract, GeneTraitId.SterileTendency });

            // 大型种植箱（1格，原版乔木需斧头砍伐，免疫海鸥啄食）
            RegisterPlant("Seed_Palm", "棕榈树", CropplotTier.Large, 12f, true, false, "Plank",
                "木板x5+棕榈叶x2+概率椰子与种子",
                new GeneTraitId[] { GeneTraitId.WoodFiber, GeneTraitId.LeafCanopy, GeneTraitId.SeagullImmune, GeneTraitId.SlowGrowth });
            RegisterPlant("Seed_Mango", "芒果树", CropplotTier.Large, 12f, true, false, "Mango",
                "木板x4+芒果x2+概率芒果种子",
                new GeneTraitId[] { GeneTraitId.BonusFruit, GeneTraitId.SeagullImmune, GeneTraitId.SlowGrowth });
            RegisterPlant("Seed_Banana", "香蕉树", CropplotTier.Large, 12f, true, false, "Banana",
                "木板x4+香蕉x2+概率香蕉种子",
                new GeneTraitId[] { GeneTraitId.BonusFruit, GeneTraitId.FastGrowth, GeneTraitId.SeagullImmune, GeneTraitId.HighThirst });
            RegisterPlant("Seed_Birch", "桦树", CropplotTier.Large, 12f, true, false, "Plank",
                "木板x6+概率桦树种子（高木产）",
                new GeneTraitId[] { GeneTraitId.WoodFiber, GeneTraitId.SeedReturn, GeneTraitId.SeagullImmune, GeneTraitId.SlowGrowth });
            RegisterPlant("Seed_Pine", "松树", CropplotTier.Large, 12f, true, false, "Plank",
                "木板x6+概率松树种子（常青耐候）",
                new GeneTraitId[] { GeneTraitId.WoodFiber, GeneTraitId.LeafCanopy, GeneTraitId.SeagullImmune, GeneTraitId.SterileTendency });
        }

        private static void RegisterTrait(
            GeneTraitId id,
            string code,
            string nameZh,
            string shortTagZh,
            string effectSummaryZh,
            bool isNegative,
            int complexityDelta)
        {
            GeneTraitDefinition def = new GeneTraitDefinition();
            def.Id = id;
            def.Code = code;
            def.NameZh = nameZh;
            def.ShortTagZh = shortTagZh;
            def.EffectSummaryZh = effectSummaryZh;
            def.IsNegative = isNegative;
            def.ComplexityDelta = complexityDelta;
            TraitsById[id] = def;
            TraitIdsByCode[code] = id;
        }

        private static void RegisterPlant(
            string uniqueName,
            string displayNameZh,
            CropplotTier tier,
            float growMinutes,
            bool isTree,
            bool peckable,
            string primaryHarvestItem,
            string lootSummaryZh,
            GeneTraitId[] nativeTraits)
        {
            PlantGeneProfile p = new PlantGeneProfile();
            p.UniqueName = uniqueName;
            p.DisplayNameZh = displayNameZh;
            p.PlotTier = tier;
            p.VanillaGrowMinutes = growMinutes;
            p.IsTree = isTree;
            p.VanillaPeckable = peckable;
            p.PrimaryHarvestItem = primaryHarvestItem;
            p.VanillaLootSummaryZh = lootSummaryZh;
            p.NativeTraits = nativeTraits ?? new GeneTraitId[0];
            PlantsByName[uniqueName] = p;
            OrderedPlants.Add(p);
        }

        public static IList<PlantGeneProfile> GetAllPlants()
        {
            return OrderedPlants;
        }

        public static bool IsSupportedPlant(string uniqueName)
        {
            return !string.IsNullOrEmpty(uniqueName) && PlantsByName.ContainsKey(uniqueName);
        }

        public static PlantGeneProfile GetPlantProfile(string uniqueName)
        {
            if (string.IsNullOrEmpty(uniqueName))
            {
                return null;
            }
            PlantGeneProfile profile;
            return PlantsByName.TryGetValue(uniqueName, out profile) ? profile : null;
        }

        public static GeneTraitDefinition GetTraitDefinition(GeneTraitId id)
        {
            GeneTraitDefinition def;
            return TraitsById.TryGetValue(id, out def) ? def : null;
        }

        public static bool TryParseTraitCode(string code, out GeneTraitId id)
        {
            id = GeneTraitId.None;
            if (string.IsNullOrEmpty(code))
            {
                return false;
            }
            return TraitIdsByCode.TryGetValue(code.Trim(), out id);
        }

        public static string ResolveFlowerDropItem(string sourcePlantUniqueName)
        {
            if (string.IsNullOrEmpty(sourcePlantUniqueName))
            {
                return "Flower_Yellow";
            }
            if (string.Equals(sourcePlantUniqueName, "Seed_Flower_Black", StringComparison.OrdinalIgnoreCase)) return "Flower_Black";
            if (string.Equals(sourcePlantUniqueName, "Seed_Flower_Blue", StringComparison.OrdinalIgnoreCase)) return "Flower_Blue";
            if (string.Equals(sourcePlantUniqueName, "Seed_Flower_Red", StringComparison.OrdinalIgnoreCase)) return "Flower_Red";
            if (string.Equals(sourcePlantUniqueName, "Seed_Flower_White", StringComparison.OrdinalIgnoreCase)) return "Flower_White";
            if (string.Equals(sourcePlantUniqueName, "Seed_Flower_Yellow", StringComparison.OrdinalIgnoreCase)) return "Flower_Yellow";
            return "Flower_Yellow";
        }

        public static string ResolveFruitDropItem(string sourcePlantUniqueName)
        {
            if (string.IsNullOrEmpty(sourcePlantUniqueName))
            {
                return "Mango";
            }
            if (string.Equals(sourcePlantUniqueName, "Seed_Watermelon", StringComparison.OrdinalIgnoreCase)) return "Watermelon";
            if (string.Equals(sourcePlantUniqueName, "Seed_Pineapple", StringComparison.OrdinalIgnoreCase)) return "Pineapple";
            if (string.Equals(sourcePlantUniqueName, "Seed_Strawberry", StringComparison.OrdinalIgnoreCase)) return "Strawberry";
            if (string.Equals(sourcePlantUniqueName, "Seed_Mango", StringComparison.OrdinalIgnoreCase)) return "Mango";
            if (string.Equals(sourcePlantUniqueName, "Seed_Banana", StringComparison.OrdinalIgnoreCase)) return "Banana";
            PlantGeneProfile p = GetPlantProfile(sourcePlantUniqueName);
            if (p != null && !string.IsNullOrEmpty(p.PrimaryHarvestItem))
            {
                return p.PrimaryHarvestItem;
            }
            return "Mango";
        }
    }

    /// <summary>
    /// 基因载荷编解码器（纯 ASCII，直接写入 ItemInstance.exclusiveString，原版 RGD_Slot 原生持久化）。
    /// V2 格式示例：IRG2|I=40|G=FAST_GROWTH:Raw_Beet*2,DROUGHT_RESIST:Seed_Watermelon*1,SLOW_GROWTH:Seed_Palm*1
    /// 向下兼容 V1 格式：IRG1|T=...
    /// </summary>
    public sealed class GenePayload
    {
        public readonly List<GeneEntry> Entries = new List<GeneEntry>();
        public int Instability;

        public int Count
        {
            get { return Entries.Count; }
        }

        public int TotalStacks
        {
            get
            {
                int total = 0;
                for (int i = 0; i < Entries.Count; i++)
                {
                    total += Entries[i].Stacks > 0 ? Entries[i].Stacks : 1;
                }
                return total;
            }
        }

        public bool IsEmpty
        {
            get { return Entries.Count == 0; }
        }

        public static bool IsGeneEncoded(string raw)
        {
            if (string.IsNullOrEmpty(raw))
            {
                return false;
            }
            return raw.StartsWith(PlantGeneCatalog.PayloadPrefix, StringComparison.Ordinal)
                || raw.StartsWith(PlantGeneCatalog.LegacyPayloadPrefixV1, StringComparison.Ordinal);
        }

        public static bool TryParse(string raw, out GenePayload payload)
        {
            payload = new GenePayload();
            if (!IsGeneEncoded(raw))
            {
                return false;
            }

            bool isV2 = raw.StartsWith(PlantGeneCatalog.PayloadPrefix, StringComparison.Ordinal);
            string body = raw.Substring(isV2 ? PlantGeneCatalog.PayloadPrefix.Length : PlantGeneCatalog.LegacyPayloadPrefixV1.Length);
            if (string.IsNullOrEmpty(body))
            {
                return true;
            }

            string[] sections = body.Split('|');
            for (int i = 0; i < sections.Length; i++)
            {
                string sec = sections[i];
                if (string.IsNullOrEmpty(sec))
                {
                    continue;
                }

                if (sec.StartsWith("I=", StringComparison.Ordinal))
                {
                    int inst;
                    if (int.TryParse(sec.Substring(2), NumberStyles.Integer, CultureInfo.InvariantCulture, out inst))
                    {
                        payload.Instability = inst > 0 ? inst : 0;
                    }
                    continue;
                }

                if (!sec.StartsWith("G=", StringComparison.Ordinal) && !sec.StartsWith("T=", StringComparison.Ordinal))
                {
                    continue;
                }

                string listPart = sec.Substring(2);
                if (string.IsNullOrEmpty(listPart))
                {
                    continue;
                }
                string[] tokens = listPart.Split(',');
                for (int j = 0; j < tokens.Length; j++)
                {
                    string tok = tokens[j].Trim();
                    if (string.IsNullOrEmpty(tok))
                    {
                        continue;
                    }

                    int stacks = 1;
                    int star = tok.LastIndexOf('*');
                    if (star > 0)
                    {
                        int parsedStacks;
                        if (int.TryParse(tok.Substring(star + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out parsedStacks) && parsedStacks > 0)
                        {
                            stacks = parsedStacks;
                        }
                        tok = tok.Substring(0, star);
                    }

                    string code = tok;
                    string src = string.Empty;
                    int colon = tok.IndexOf(':');
                    if (colon > 0)
                    {
                        code = tok.Substring(0, colon);
                        src = tok.Substring(colon + 1);
                    }

                    GeneTraitId tid;
                    if (PlantGeneCatalog.TryParseTraitCode(code, out tid) && tid != GeneTraitId.None)
                    {
                        payload.AddOrStackEntry(tid, src, stacks, 0);
                    }
                }
            }

            return true;
        }

        public string Encode()
        {
            if (Entries.Count == 0 && Instability <= 0)
            {
                return string.Empty;
            }

            StringBuilder sb = new StringBuilder();
            sb.Append(PlantGeneCatalog.PayloadPrefix);
            sb.Append("I=").Append(Instability > 0 ? Instability : 0);
            sb.Append("|G=");
            for (int i = 0; i < Entries.Count; i++)
            {
                if (i > 0) sb.Append(',');
                GeneTraitDefinition def = PlantGeneCatalog.GetTraitDefinition(Entries[i].TraitId);
                string code = def != null ? def.Code : Entries[i].TraitId.ToString();
                sb.Append(code);
                if (!string.IsNullOrEmpty(Entries[i].SourcePlantUniqueName))
                {
                    sb.Append(':');
                    sb.Append(Entries[i].SourcePlantUniqueName);
                }
                int stacks = Entries[i].Stacks > 0 ? Entries[i].Stacks : 1;
                if (stacks > 1)
                {
                    sb.Append('*').Append(stacks);
                }
            }
            return sb.ToString();
        }

        public bool ContainsTrait(GeneTraitId traitId)
        {
            return GetTraitStacks(traitId) > 0;
        }

        public int GetTraitStacks(GeneTraitId traitId)
        {
            int total = 0;
            for (int i = 0; i < Entries.Count; i++)
            {
                if (Entries[i].TraitId == traitId)
                {
                    total += Entries[i].Stacks > 0 ? Entries[i].Stacks : 1;
                }
            }
            return total;
        }

        /// <summary>
        /// 添加或叠加基因条目。maxTotalStacks &lt;= 0 表示无上限无限叠加（用于种子）；磁盘传入 1。
        /// </summary>
        public bool AddOrStackEntry(GeneTraitId traitId, string sourcePlantUniqueName, int stacksToAdd, int maxTotalStacks)
        {
            if (traitId == GeneTraitId.None || stacksToAdd <= 0)
            {
                return false;
            }
            if (maxTotalStacks > 0 && TotalStacks + stacksToAdd > maxTotalStacks)
            {
                return false;
            }

            string normalizedSrc = sourcePlantUniqueName ?? string.Empty;
            for (int i = 0; i < Entries.Count; i++)
            {
                if (Entries[i].SameKey(traitId, normalizedSrc))
                {
                    GeneEntry updated = Entries[i];
                    updated.Stacks += stacksToAdd;
                    Entries[i] = updated;
                    return true;
                }
            }

            Entries.Add(new GeneEntry(traitId, normalizedSrc, stacksToAdd));
            return true;
        }

        public GenePayload Clone()
        {
            GenePayload copy = new GenePayload();
            copy.Instability = Instability;
            for (int i = 0; i < Entries.Count; i++)
            {
                copy.Entries.Add(Entries[i]);
            }
            return copy;
        }

        /// <summary>
        /// 收获新种子时克隆亲本基因并清空不稳定度（代际育种重置）。
        /// </summary>
        public GenePayload CloneClearedForOffspring()
        {
            GenePayload copy = Clone();
            copy.Instability = 0;
            return copy;
        }

        /// <summary>
        /// 原始复杂度（正面基因累加，负面基因扣减）。
        /// </summary>
        public int ComputeRawComplexity()
        {
            int raw = 0;
            for (int i = 0; i < Entries.Count; i++)
            {
                GeneTraitDefinition def = PlantGeneCatalog.GetTraitDefinition(Entries[i].TraitId);
                if (def != null)
                {
                    int stacks = Entries[i].Stacks > 0 ? Entries[i].Stacks : 1;
                    raw += def.ComplexityDelta * stacks;
                }
            }
            return raw;
        }

        /// <summary>
        /// 净复杂度（最低为 0，用于成功率惩罚计算）。
        /// </summary>
        public int ComputeNetComplexity()
        {
            int raw = ComputeRawComplexity();
            return raw > 0 ? raw : 0;
        }

        /// <summary>
        /// 计算生长速度倍率（速生每层 +25%、迟缓每层 -20%，下限 0.20x，上限不封顶支持无限叠加）。
        /// </summary>
        public float ComputeGrowthSpeedMultiplier()
        {
            int fast = GetTraitStacks(GeneTraitId.FastGrowth);
            int slow = GetTraitStacks(GeneTraitId.SlowGrowth);
            float speed = 1.0f + fast * 0.25f - slow * 0.20f;
            if (speed < 0.20f)
            {
                speed = 0.20f;
            }
            return speed;
        }

        public bool HasDroughtResistance()
        {
            return GetTraitStacks(GeneTraitId.DroughtResist) > 0;
        }

        public bool HasHighThirst()
        {
            return GetTraitStacks(GeneTraitId.HighThirst) > 0 && !HasDroughtResistance();
        }

        public bool HasSeagullImmunity(bool hostNaturallyImmune)
        {
            if (GetTraitStacks(GeneTraitId.SeagullImmune) > 0)
            {
                return true;
            }
            if (GetTraitStacks(GeneTraitId.SeagullAttract) > 0)
            {
                return false;
            }
            return hostNaturallyImmune;
        }

        public bool HasBeePollinator()
        {
            return GetTraitStacks(GeneTraitId.BeePollinator) > 0;
        }

        /// <summary>
        /// 计算收获该转基因植物时由写入基因触发的额外掉落物清单。
        /// </summary>
        public List<GeneDropSpec> ComputeBonusDrops(string hostPlantUniqueName, float randomRoll01)
        {
            List<GeneDropSpec> drops = new List<GeneDropSpec>();
            PlantGeneProfile host = PlantGeneCatalog.GetPlantProfile(hostPlantUniqueName);
            string primary = host != null ? host.PrimaryHarvestItem : hostPlantUniqueName;

            // 1. 高产增殖 vs 减产退化
            int netYieldBonus = GetTraitStacks(GeneTraitId.YieldBoost) - GetTraitStacks(GeneTraitId.YieldPenalty);
            if (netYieldBonus > 0 && !string.IsNullOrEmpty(primary))
            {
                drops.Add(new GeneDropSpec(primary, netYieldBonus, false));
            }

            // 2. 木质纤维 / 棕叶再生
            int woodStacks = GetTraitStacks(GeneTraitId.WoodFiber);
            if (woodStacks > 0)
            {
                drops.Add(new GeneDropSpec("Plank", woodStacks * 2, false));
            }
            int leafStacks = GetTraitStacks(GeneTraitId.LeafCanopy);
            if (leafStacks > 0)
            {
                drops.Add(new GeneDropSpec("Thatch", leafStacks * 2, false));
            }

            // 3. 花蜜传粉（按来源花色伴生花朵）与热带伴果（按来源果蔬伴生）
            for (int i = 0; i < Entries.Count; i++)
            {
                GeneEntry entry = Entries[i];
                int stacks = entry.Stacks > 0 ? entry.Stacks : 1;
                if (entry.TraitId == GeneTraitId.BeePollinator)
                {
                    drops.Add(new GeneDropSpec(PlantGeneCatalog.ResolveFlowerDropItem(entry.SourcePlantUniqueName), stacks, false));
                }
                else if (entry.TraitId == GeneTraitId.BonusFruit)
                {
                    drops.Add(new GeneDropSpec(PlantGeneCatalog.ResolveFruitDropItem(entry.SourcePlantUniqueName), stacks, false));
                }
            }

            // 4. 多籽繁育 vs 低育倾向（支持超 100% 溢出保底 + 概率判定，返还种子自动继承基因且不稳定度清零）
            float netSeedChance = (GetTraitStacks(GeneTraitId.SeedReturn) - GetTraitStacks(GeneTraitId.SterileTendency)) * 0.35f;
            if (netSeedChance > 0f && !string.IsNullOrEmpty(hostPlantUniqueName))
            {
                int guaranteed = (int)Math.Floor(netSeedChance);
                float remainder = netSeedChance - guaranteed;
                if (randomRoll01 < remainder)
                {
                    guaranteed++;
                }
                if (guaranteed > 0)
                {
                    drops.Add(new GeneDropSpec(hostPlantUniqueName, guaranteed, true));
                }
            }

            return drops;
        }

        public string FormatCompactSummaryZh()
        {
            if (Entries.Count == 0)
            {
                return "无";
            }
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < Entries.Count; i++)
            {
                if (i > 0) sb.Append(" / ");
                GeneEntry entry = Entries[i];
                GeneTraitDefinition def = PlantGeneCatalog.GetTraitDefinition(entry.TraitId);
                string traitName = def != null ? def.NameZh : entry.TraitId.ToString();
                sb.Append(traitName);
                if (entry.Stacks > 1)
                {
                    sb.Append("x").Append(entry.Stacks);
                }
            }
            return sb.ToString();
        }
    }
}
