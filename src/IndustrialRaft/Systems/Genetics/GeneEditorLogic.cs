using System;
using System.Collections.Generic;

namespace IndustrialRaft.Systems.Genetics
{
    public enum GeneEditorJobKind
    {
        None = 0,
        Extract = 1,
        Splice = 2
    }

    /// <summary>
    /// 转基因编辑器零 Unity 纯逻辑状态机与成功率模型（纳入 tests/ 单元测试）：
    /// - 磁盘容量严格为 1 条基因（Uses: 1=空白, 2=已存1条）；
    /// - 植物拥有多条原生基因（含正/负面），提取时通过切换键选定目标基因提取；
    /// - 种子可无限叠加写入任意基因，成功率由净复杂度与不稳定度共同决定；
    /// - 写入成功：基因叠加 +1、不稳定度 +20；写入失败：销毁样本种子（保留磁盘）。
    /// </summary>
    public static class GeneEditorLogic
    {
        public const float DefaultActivePowerW = 240.0f;
        public const float DefaultStandbyPowerW = 20.0f;
        public const float DefaultExtractDurationSec = 4.0f;
        public const float DefaultSpliceDurationSec = 5.0f;

        public const int DiskMaxUses = 1; // 无耐久条，基因内容在物品详情与终端屏展示
        public const int InstabilityGainPerSplice = 20;
        public const float ComplexityPenaltyPerPoint = 0.03f;
        public const float InstabilityPenaltyPerPoint = 0.01f;
        public const float MinSpliceSuccessRate = 0.05f;
        public const float MaxSpliceSuccessRate = 0.98f;

        public static int DiskUsesForTraitCount(int traitCount)
        {
            return DiskMaxUses;
        }

        public static float ComputePowerDemandW(bool isPlaced, bool switchOn, bool isWorking, float activePowerW, float standbyPowerW)
        {
            if (!isPlaced || !switchOn)
            {
                return 0f;
            }
            return isWorking ? activePowerW : standbyPowerW;
        }

        /// <summary>
        /// 获取当前样本（原版植物原生多基因 + 若为转基因种子则包含其已融合基因）的可提取候选列表。
        /// </summary>
        public static List<GeneEntry> GetExtractableCandidates(string specimenUniqueName, GenePayload specimenPayload)
        {
            List<GeneEntry> list = new List<GeneEntry>();
            PlantGeneProfile profile = PlantGeneCatalog.GetPlantProfile(specimenUniqueName);
            if (profile != null && profile.NativeTraits != null)
            {
                for (int i = 0; i < profile.NativeTraits.Length; i++)
                {
                    GeneTraitId tid = profile.NativeTraits[i];
                    if (tid != GeneTraitId.None)
                    {
                        AddCandidateUnique(list, new GeneEntry(tid, profile.UniqueName, 1));
                    }
                }
            }
            if (specimenPayload != null && !specimenPayload.IsEmpty)
            {
                for (int i = 0; i < specimenPayload.Entries.Count; i++)
                {
                    GeneEntry e = specimenPayload.Entries[i];
                    AddCandidateUnique(list, new GeneEntry(e.TraitId, e.SourcePlantUniqueName, 1));
                }
            }
            return list;
        }

        private static void AddCandidateUnique(List<GeneEntry> list, GeneEntry candidate)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].SameKey(candidate.TraitId, candidate.SourcePlantUniqueName))
                {
                    return;
                }
            }
            list.Add(candidate);
        }

        public static bool CanStartExtract(
            string specimenUniqueName,
            GenePayload specimenPayload,
            bool hasDisk,
            GenePayload diskPayload)
        {
            if (!hasDisk || string.IsNullOrEmpty(specimenUniqueName))
            {
                return false;
            }
            // 磁盘仅能存储 1 条基因，必须为空盘才可提取
            if (diskPayload != null && !diskPayload.IsEmpty)
            {
                return false;
            }
            List<GeneEntry> candidates = GetExtractableCandidates(specimenUniqueName, specimenPayload);
            return candidates.Count > 0;
        }

        /// <summary>
        /// 从样本所携带的全部基因中随机筛选 1 条提取至空磁盘（不可手动指定）。
        /// </summary>
        public static bool ExecuteRandomExtract(
            string specimenUniqueName,
            GenePayload specimenPayload,
            float randomRoll01,
            ref GenePayload diskPayload,
            out GeneEntry extracted)
        {
            extracted = default(GeneEntry);
            if (diskPayload == null)
            {
                diskPayload = new GenePayload();
            }
            if (!CanStartExtract(specimenUniqueName, specimenPayload, true, diskPayload))
            {
                return false;
            }
            List<GeneEntry> candidates = GetExtractableCandidates(specimenUniqueName, specimenPayload);
            if (candidates.Count <= 0)
            {
                return false;
            }
            float clamped = randomRoll01;
            if (clamped < 0f) clamped = 0f;
            if (clamped >= 1f) clamped = 0.999999f;
            int idx = (int)Math.Floor(clamped * candidates.Count);
            if (idx < 0) idx = 0;
            if (idx >= candidates.Count) idx = candidates.Count - 1;

            extracted = candidates[idx];
            return diskPayload.AddOrStackEntry(extracted.TraitId, extracted.SourcePlantUniqueName, 1, PlantGeneCatalog.MaxTraitsPerDisk);
        }

        public static bool CanStartSplice(string hostPlantUniqueName, bool hasDisk, GenePayload diskPayload)
        {
            if (!hasDisk || diskPayload == null || diskPayload.IsEmpty)
            {
                return false;
            }
            return PlantGeneCatalog.IsSupportedPlant(hostPlantUniqueName);
        }

        /// <summary>
        /// 计算将磁盘中目标基因写入宿主种子的成功率（0.05 ~ 0.98）：
        /// - 净复杂度由宿主当前基因与待写入基因的正面/负面复杂度共同决定（负面基因可降低复杂度、提升成功率）；
        /// - 不稳定度随连续写入累加，收获新种子后自动清空。
        /// </summary>
        public static float ComputeSpliceSuccessRate(GenePayload hostPayload, GeneEntry incomingGene)
        {
            int rawComplexity = hostPayload != null ? hostPayload.ComputeRawComplexity() : 0;
            GeneTraitDefinition incomingDef = PlantGeneCatalog.GetTraitDefinition(incomingGene.TraitId);
            if (incomingDef != null)
            {
                rawComplexity += incomingDef.ComplexityDelta;
            }
            int projectedNetComplexity = rawComplexity > 0 ? rawComplexity : 0;
            int instability = hostPayload != null && hostPayload.Instability > 0 ? hostPayload.Instability : 0;

            float rate = 1.0f
                - projectedNetComplexity * ComplexityPenaltyPerPoint
                - instability * InstabilityPenaltyPerPoint;
            if (rate < MinSpliceSuccessRate) rate = MinSpliceSuccessRate;
            if (rate > MaxSpliceSuccessRate) rate = MaxSpliceSuccessRate;
            return rate;
        }

        /// <summary>
        /// 执行一次转基因写入判定（非破坏性读取磁盘）：
        /// - 成功返回 true：基因无限叠加 +1 层，宿主不稳定度 +20；
        /// - 失败返回 false：由调用方销毁样本种子（磁盘保持不变）。
        /// </summary>
        public static bool ExecuteSpliceAttempt(
            string hostPlantUniqueName,
            ref GenePayload hostPayload,
            GenePayload diskPayload,
            float randomRoll01,
            out float successRate)
        {
            successRate = 0f;
            if (!CanStartSplice(hostPlantUniqueName, true, diskPayload))
            {
                return false;
            }
            if (hostPayload == null)
            {
                hostPayload = new GenePayload();
            }

            GeneEntry incoming = diskPayload.Entries[0];
            successRate = ComputeSpliceSuccessRate(hostPayload, incoming);
            if (randomRoll01 < successRate)
            {
                hostPayload.AddOrStackEntry(incoming.TraitId, incoming.SourcePlantUniqueName, 1, 0);
                hostPayload.Instability += InstabilityGainPerSplice;
                return true;
            }
            return false;
        }

        /// <summary>
        /// 判定两份同种物品是否允许在背包/箱子中堆叠合并：
        /// - 普通作物之间允许堆叠；
        /// - 普通作物与转基因作物（无论方向）严禁堆叠；
        /// - 携带不同基因序列或不同不稳定度的转基因作物严禁堆叠；
        /// - 仅当两者的基因载荷字符串完全一致时允许堆叠。
        /// </summary>
        public static bool CanStackItems(string exclusiveA, string exclusiveB)
        {
            bool aGene = GenePayload.IsGeneEncoded(exclusiveA);
            bool bGene = GenePayload.IsGeneEncoded(exclusiveB);
            if (!aGene && !bGene)
            {
                return true;
            }
            if (aGene != bGene)
            {
                return false;
            }
            return string.Equals(exclusiveA, exclusiveB, System.StringComparison.Ordinal);
        }
    }
}
