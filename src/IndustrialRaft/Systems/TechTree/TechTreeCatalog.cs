using System;
using System.Collections.Generic;
using IndustrialRaft.Systems.Config;

namespace IndustrialRaft.Systems.TechTree
{
    /// <summary>
    /// 单个工业科技节点定义（零 Unity 依赖，供纯逻辑层、3D 屏幕科技树渲染与配方解锁共用）。
    /// </summary>
    public sealed class TechNodeDefinition
    {
        public readonly string Id;
        public readonly string LocKey;
        public readonly int Tier; // 1..4
        public readonly int Column; // 0..4（对应屏幕左到右 5 列：T1 / T2 / T2.5过渡 / T3 / T4）
        public readonly int Row; // 0..3（对应屏幕从上到下行位）
        public readonly string RequiredChipItemName;
        public readonly bool RequiresAdvancedChip;
        public readonly int CircuitBoardsRequired;
        public readonly int HashBlocksRequired;
        public readonly float WaterRequired; // 0 = 无需水冷，>0 = 后期液冷计算所需总水量
        public readonly string[] Prerequisites;
        public readonly string[] UnlockedItemNames;

        public bool RequiresWaterCooling
        {
            get { return WaterRequired > 0.001f; }
        }

        public TechNodeDefinition(
            string id,
            string locKey,
            int tier,
            int column,
            int row,
            string requiredChipItemName,
            bool requiresAdvancedChip,
            int circuitBoardsRequired,
            int hashBlocksRequired,
            float waterRequired,
            string[] prerequisites,
            string[] unlockedItemNames)
        {
            Id = id;
            LocKey = locKey;
            Tier = tier;
            Column = column;
            Row = row;
            RequiredChipItemName = requiredChipItemName ?? string.Empty;
            RequiresAdvancedChip = requiresAdvancedChip;
            CircuitBoardsRequired = circuitBoardsRequired;
            HashBlocksRequired = hashBlocksRequired;
            WaterRequired = waterRequired;
            Prerequisites = prerequisites ?? new string[0];
            UnlockedItemNames = unlockedItemNames ?? new string[0];
        }
    }

    /// <summary>
    /// 木筏重工完整科技树目录（零 Unity 依赖，完全由 assets/config/tech_tree.json 经 GameConfigStore 驱动）：
    /// - 内部按 GameConfigStore.LoadVersion 自动同步缓存，配置重载后即时生效；
    /// - 不包含任何硬编码兜底节点，配置缺失或非法时目录保持为空并由 GameConfigStore 记录明确错误。
    /// </summary>
    public static class TechTreeCatalog
    {
        private static readonly object CacheLock = new object();
        private static int _cachedVersion = -1;
        private static TechNodeDefinition[] _nodes = new TechNodeDefinition[0];
        private static Dictionary<string, TechNodeDefinition> _byId =
            new Dictionary<string, TechNodeDefinition>(StringComparer.OrdinalIgnoreCase);
        private static Dictionary<string, TechNodeDefinition> _byItemName =
            new Dictionary<string, TechNodeDefinition>(StringComparer.OrdinalIgnoreCase);

        public static string CircuitBoardItemName
        {
            get
            {
                TechTreeConfigRoot cfg = GameConfigStore.TechTree;
                return cfg != null && !string.IsNullOrEmpty(cfg.CircuitBoardItem)
                    ? cfg.CircuitBoardItem
                    : string.Empty;
            }
        }

        public static string AdvancedChipItemName
        {
            get
            {
                TechTreeConfigRoot cfg = GameConfigStore.TechTree;
                return cfg != null && !string.IsNullOrEmpty(cfg.AdvancedChipItem)
                    ? cfg.AdvancedChipItem
                    : string.Empty;
            }
        }

        public static bool IsBasicBoardItem(string itemUniqueName)
        {
            return !string.IsNullOrEmpty(itemUniqueName)
                && !string.IsNullOrEmpty(CircuitBoardItemName)
                && string.Equals(itemUniqueName, CircuitBoardItemName, StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsAdvancedChipItem(string itemUniqueName)
        {
            return !string.IsNullOrEmpty(itemUniqueName)
                && !string.IsNullOrEmpty(AdvancedChipItemName)
                && string.Equals(itemUniqueName, AdvancedChipItemName, StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsSupportedChipItem(string itemUniqueName)
        {
            return IsBasicBoardItem(itemUniqueName) || IsAdvancedChipItem(itemUniqueName);
        }

        private static void EnsureCatalogSynced()
        {
            int ver = GameConfigStore.LoadVersion;
            if (_cachedVersion == ver)
            {
                return;
            }
            lock (CacheLock)
            {
                ver = GameConfigStore.LoadVersion;
                if (_cachedVersion == ver)
                {
                    return;
                }

                TechTreeConfigRoot cfg = GameConfigStore.TechTree;
                List<TechTreeNodeConfig> src = (cfg != null && cfg.IsLoaded && cfg.Nodes != null)
                    ? cfg.Nodes
                    : null;

                if (src == null || src.Count == 0)
                {
                    _nodes = new TechNodeDefinition[0];
                    _byId = new Dictionary<string, TechNodeDefinition>(StringComparer.OrdinalIgnoreCase);
                    _byItemName = new Dictionary<string, TechNodeDefinition>(StringComparer.OrdinalIgnoreCase);
                    _cachedVersion = ver;
                    return;
                }

                TechNodeDefinition[] built = new TechNodeDefinition[src.Count];
                Dictionary<string, TechNodeDefinition> byId =
                    new Dictionary<string, TechNodeDefinition>(src.Count, StringComparer.OrdinalIgnoreCase);
                Dictionary<string, TechNodeDefinition> byItem =
                    new Dictionary<string, TechNodeDefinition>(StringComparer.OrdinalIgnoreCase);

                string basicChip = cfg.CircuitBoardItem ?? string.Empty;
                string advChip = cfg.AdvancedChipItem ?? string.Empty;
                int[] resolvedCols;
                int[] resolvedRows;
                ComputeAutoLayout(src, advChip, out resolvedCols, out resolvedRows);

                for (int i = 0; i < src.Count; i++)
                {
                    TechTreeNodeConfig c = src[i];
                    string resolvedChip = !string.IsNullOrEmpty(c.ChipItem)
                        ? c.ChipItem
                        : (c.Tier >= 3 && !string.IsNullOrEmpty(advChip) ? advChip : basicChip);
                    bool usesAdv = !string.IsNullOrEmpty(advChip)
                        && string.Equals(resolvedChip, advChip, StringComparison.OrdinalIgnoreCase);

                    TechNodeDefinition def = new TechNodeDefinition(
                        c.Id,
                        c.LocKey,
                        c.Tier,
                        resolvedCols[i],
                        resolvedRows[i],
                        resolvedChip,
                        usesAdv,
                        c.CircuitBoardsRequired,
                        c.HashBlocksRequired,
                        c.WaterRequired,
                        c.Prerequisites,
                        c.UnlockedItems);
                    built[i] = def;
                    byId[def.Id] = def;
                    for (int j = 0; j < def.UnlockedItemNames.Length; j++)
                    {
                        byItem[def.UnlockedItemNames[j]] = def;
                    }
                }

                _nodes = built;
                _byId = byId;
                _byItemName = byItem;
                _cachedVersion = ver;
            }
        }

        /// <summary>
        /// 加载期自动 DAG 分层与重心法（Sugiyama-lite）降交叉排版：
        /// - column 省略（&lt;0）时按 tier 自动分列（T1→0、T2→1、解锁高级芯片的过渡科技→2、T3→3、T4→4）；
        /// - row 省略（&lt;0）时通过多轮前向/后向重心扫描自动排序并紧邻父节点分配行号，确保零重叠与极少连线交叉；
        /// - 显式填写的 column / row 仍被精确尊重（支持个别节点手动钉死位置）。
        /// </summary>
        private static void ComputeAutoLayout(
            List<TechTreeNodeConfig> src,
            string advChipItem,
            out int[] cols,
            out int[] rows)
        {
            int n = src.Count;
            cols = new int[n];
            rows = new int[n];
            Dictionary<string, int> idToIndex = new Dictionary<string, int>(n, StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < n; i++)
            {
                idToIndex[src[i].Id] = i;
                rows[i] = -1;
            }

            // 1. 解析列号
            int maxCol = 0;
            for (int i = 0; i < n; i++)
            {
                TechTreeNodeConfig c = src[i];
                if (c.Column >= 0)
                {
                    cols[i] = c.Column;
                }
                else
                {
                    bool unlocksAdvChip = false;
                    if (!string.IsNullOrEmpty(advChipItem) && c.UnlockedItems != null)
                    {
                        for (int k = 0; k < c.UnlockedItems.Length; k++)
                        {
                            if (string.Equals(c.UnlockedItems[k], advChipItem, StringComparison.OrdinalIgnoreCase))
                            {
                                unlocksAdvChip = true;
                                break;
                            }
                        }
                    }

                    if (c.Tier <= 1) cols[i] = 0;
                    else if (c.Tier == 2) cols[i] = unlocksAdvChip ? 2 : 1;
                    else if (c.Tier == 3) cols[i] = 3;
                    else cols[i] = 4;
                }
                if (cols[i] > maxCol) maxCol = cols[i];
            }

            // 2. 构建父子邻接关系
            List<int>[] leftParents = new List<int>[n];
            List<int>[] rightChildren = new List<int>[n];
            int[] sameColParent = new int[n];
            bool[] hasSameColChild = new bool[n];
            for (int i = 0; i < n; i++)
            {
                leftParents[i] = new List<int>();
                rightChildren[i] = new List<int>();
                sameColParent[i] = -1;
            }
            for (int i = 0; i < n; i++)
            {
                string[] prereqs = src[i].Prerequisites;
                if (prereqs == null) continue;
                for (int p = 0; p < prereqs.Length; p++)
                {
                    int pi;
                    if (!idToIndex.TryGetValue(prereqs[p], out pi)) continue;
                    if (cols[pi] < cols[i])
                    {
                        leftParents[i].Add(pi);
                        rightChildren[pi].Add(i);
                    }
                    else if (cols[pi] == cols[i] && sameColParent[i] < 0)
                    {
                        sameColParent[i] = pi;
                        hasSameColChild[pi] = true;
                    }
                }
            }

            // 3. 按列分组并初始化浮点纵坐标
            List<int>[] colBuckets = new List<int>[maxCol + 1];
            for (int c = 0; c <= maxCol; c++)
            {
                colBuckets[c] = new List<int>();
            }
            for (int i = 0; i < n; i++)
            {
                colBuckets[cols[i]].Add(i);
            }

            float[] pos = new float[n];
            for (int c = 0; c <= maxCol; c++)
            {
                List<int> bucket = colBuckets[c];
                for (int k = 0; k < bucket.Count; k++)
                {
                    int idx = bucket[k];
                    pos[idx] = bucket.Count <= 1 ? 0.5f : (float)k / (bucket.Count - 1);
                }
            }

            // 4. 多轮前向 + 后向归一化重心法排序（降低边交叉，并让同列父子紧贴）
            for (int iter = 0; iter < 5; iter++)
            {
                // 前向扫描（左 -> 右）
                for (int c = 1; c <= maxCol; c++)
                {
                    List<int> bucket = colBuckets[c];
                    if (bucket.Count <= 1) continue;
                    float[] key = new float[n];
                    for (int k = 0; k < bucket.Count; k++)
                    {
                        int u = bucket[k];
                        if (src[u].Row >= 0)
                        {
                            key[u] = (float)src[u].Row / Math.Max(1, bucket.Count - 1);
                            continue;
                        }
                        if (leftParents[u].Count > 0)
                        {
                            float sum = 0f;
                            for (int p = 0; p < leftParents[u].Count; p++)
                            {
                                sum += pos[leftParents[u][p]];
                            }
                            key[u] = sum / leftParents[u].Count;
                        }
                        else if (sameColParent[u] >= 0)
                        {
                            key[u] = pos[sameColParent[u]] + 0.001f;
                        }
                        else
                        {
                            key[u] = pos[u];
                        }
                    }
                    // 同列父子二次收敛（确保同列父子严格相邻，消除跨节点绕行）
                    for (int k = 0; k < bucket.Count; k++)
                    {
                        int u = bucket[k];
                        int sp = sameColParent[u];
                        if (src[u].Row < 0 && sp >= 0)
                        {
                            bool placeAbove = false;
                            if (leftParents[u].Count > 0)
                            {
                                // 若同列父节点还有共享同一左侧前置的兄弟节点，则子放父上方以免插断兄弟簇
                                bool spHasSiblings = false;
                                if (leftParents[sp].Count > 0)
                                {
                                    int spFirstLeft = leftParents[sp][0];
                                    for (int m = 0; m < bucket.Count; m++)
                                    {
                                        int other = bucket[m];
                                        if (other != sp && other != u && leftParents[other].Contains(spFirstLeft))
                                        {
                                            spHasSiblings = true;
                                            break;
                                        }
                                    }
                                }
                                placeAbove = spHasSiblings;
                            }
                            key[u] = placeAbove ? (key[sp] - 0.001f) : (key[sp] + 0.001f);
                        }
                    }
                    SortBucketByKey(bucket, key);
                    for (int k = 0; k < bucket.Count; k++)
                    {
                        pos[bucket[k]] = (float)k / (bucket.Count - 1);
                    }
                }

                // 最后一轮仅执行前向扫描收口，确保从左到右父子顺序与同列父子聚类不被后向拉偏
                if (iter == 4) break;

                // 后向扫描（右 -> 左）
                for (int c = maxCol - 1; c >= 0; c--)
                {
                    List<int> bucket = colBuckets[c];
                    if (bucket.Count <= 1) continue;
                    float[] key = new float[n];
                    for (int k = 0; k < bucket.Count; k++)
                    {
                        int u = bucket[k];
                        if (src[u].Row >= 0)
                        {
                            key[u] = (float)src[u].Row / Math.Max(1, bucket.Count - 1);
                            continue;
                        }
                        if (rightChildren[u].Count > 0)
                        {
                            float rSum = 0f;
                            for (int ch = 0; ch < rightChildren[u].Count; ch++)
                            {
                                rSum += pos[rightChildren[u][ch]];
                            }
                            float rAvg = rSum / rightChildren[u].Count;
                            if (leftParents[u].Count > 0)
                            {
                                float lSum = 0f;
                                for (int p = 0; p < leftParents[u].Count; p++)
                                {
                                    lSum += pos[leftParents[u][p]];
                                }
                                key[u] = 0.5f * (lSum / leftParents[u].Count) + 0.5f * rAvg;
                            }
                            else
                            {
                                key[u] = rAvg;
                            }
                        }
                        else if (sameColParent[u] >= 0)
                        {
                            key[u] = pos[sameColParent[u]] + 0.001f;
                        }
                        else
                        {
                            key[u] = pos[u];
                        }
                    }
                    for (int k = 0; k < bucket.Count; k++)
                    {
                        int u = bucket[k];
                        int sp = sameColParent[u];
                        if (src[u].Row < 0 && sp >= 0 && rightChildren[u].Count == 0 && leftParents[u].Count == 0)
                        {
                            key[u] = key[sp] + 0.001f;
                        }
                    }
                    SortBucketByKey(bucket, key);
                    for (int k = 0; k < bucket.Count; k++)
                    {
                        pos[bucket[k]] = (float)k / (bucket.Count - 1);
                    }
                }
            }

            // 5. 逐列分配非负整数行号（尊重显式 row 钉死，自动对齐父节点并严格防重叠）
            for (int c = 0; c <= maxCol; c++)
            {
                List<int> bucket = colBuckets[c];
                HashSet<int> usedRows = new HashSet<int>();
                for (int k = 0; k < bucket.Count; k++)
                {
                    int u = bucket[k];
                    if (src[u].Row >= 0)
                    {
                        rows[u] = src[u].Row;
                        usedRows.Add(rows[u]);
                    }
                }

                int minNextRow = 0;
                for (int k = 0; k < bucket.Count; k++)
                {
                    int u = bucket[k];
                    if (rows[u] >= 0)
                    {
                        if (rows[u] + 1 > minNextRow) minNextRow = rows[u] + 1;
                        continue;
                    }

                    int desired = minNextRow;
                    // 若 u 紧贴在同列父节点 sp 上方，优先让 sp 与其左侧父节点水平直连，u 紧贴 sp - 1
                    if (k + 1 < bucket.Count && sameColParent[u] == bucket[k + 1])
                    {
                        int sp = bucket[k + 1];
                        int spDesired = ComputeLeftParentsAverageRow(leftParents[sp], rows, minNextRow + 1);
                        desired = Math.Max(minNextRow, spDesired - 1);
                    }
                    else if (leftParents[u].Count > 0)
                    {
                        desired = ComputeLeftParentsAverageRow(leftParents[u], rows, minNextRow);
                    }
                    else if (sameColParent[u] >= 0 && rows[sameColParent[u]] >= 0)
                    {
                        desired = rows[sameColParent[u]] + 1;
                    }

                    if (desired < minNextRow) desired = minNextRow;
                    while (usedRows.Contains(desired))
                    {
                        desired++;
                    }
                    rows[u] = desired;
                    usedRows.Add(desired);
                    minNextRow = desired + 1;
                }
            }

            // 6. 自右向左同父兄弟拉直优化：在不破坏同列父子与左侧入边顺序的前提下，交换同父兄弟行号以拉直跨列连线
            for (int pass = 0; pass < 2; pass++)
            {
                for (int c = maxCol - 1; c >= 0; c--)
                {
                    List<int> bucket = colBuckets[c];
                    bool improved = true;
                    while (improved)
                    {
                        improved = false;
                        for (int i = 0; i < bucket.Count; i++)
                        {
                            int a = bucket[i];
                            if (src[a].Row >= 0 || sameColParent[a] >= 0 || hasSameColChild[a]) continue;
                            for (int j = i + 1; j < bucket.Count; j++)
                            {
                                int b = bucket[j];
                                if (src[b].Row >= 0 || sameColParent[b] >= 0 || hasSameColChild[b]) continue;
                                if (!HaveSameIntSet(leftParents[a], leftParents[b])) continue;

                                int costNow = ComputeRightSpanCost(rightChildren[a], rows, rows[a])
                                    + ComputeRightSpanCost(rightChildren[b], rows, rows[b]);
                                int costSwap = ComputeRightSpanCost(rightChildren[a], rows, rows[b])
                                    + ComputeRightSpanCost(rightChildren[b], rows, rows[a]);
                                if (costSwap < costNow)
                                {
                                    int tmp = rows[a];
                                    rows[a] = rows[b];
                                    rows[b] = tmp;
                                    improved = true;
                                }
                            }
                        }
                    }
                }
            }
        }

        private static int ComputeLeftParentsAverageRow(List<int> parents, int[] rows, int fallback)
        {
            float sum = 0f;
            int cnt = 0;
            for (int p = 0; p < parents.Count; p++)
            {
                int pr = rows[parents[p]];
                if (pr >= 0)
                {
                    sum += pr;
                    cnt++;
                }
            }
            return cnt > 0 ? (int)Math.Round(sum / cnt) : fallback;
        }

        private static int ComputeRightSpanCost(List<int> children, int[] rows, int candidateRow)
        {
            int cost = 0;
            for (int i = 0; i < children.Count; i++)
            {
                cost += Math.Abs(candidateRow - rows[children[i]]);
            }
            return cost;
        }

        private static bool HaveSameIntSet(List<int> a, List<int> b)
        {
            if (a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++)
            {
                if (!b.Contains(a[i])) return false;
            }
            return true;
        }

        private static void SortBucketByKey(List<int> bucket, float[] key)
        {
            bucket.Sort(delegate(int a, int b)
            {
                int cmp = key[a].CompareTo(key[b]);
                return cmp != 0 ? cmp : a.CompareTo(b);
            });
        }

        public static int Count
        {
            get
            {
                EnsureCatalogSynced();
                return _nodes.Length;
            }
        }

        public static TechNodeDefinition GetAt(int index)
        {
            EnsureCatalogSynced();
            if (index < 0 || index >= _nodes.Length)
            {
                return null;
            }
            return _nodes[index];
        }

        public static int IndexOf(string techId)
        {
            EnsureCatalogSynced();
            if (string.IsNullOrEmpty(techId))
            {
                return -1;
            }
            for (int i = 0; i < _nodes.Length; i++)
            {
                if (string.Equals(_nodes[i].Id, techId, StringComparison.OrdinalIgnoreCase))
                {
                    return i;
                }
            }
            return -1;
        }

        public static bool TryGetNode(string techId, out TechNodeDefinition node)
        {
            EnsureCatalogSynced();
            if (string.IsNullOrEmpty(techId))
            {
                node = null;
                return false;
            }
            return _byId.TryGetValue(techId, out node);
        }

        public static bool TryGetNodeForItem(string itemUniqueName, out TechNodeDefinition node)
        {
            EnsureCatalogSynced();
            if (string.IsNullOrEmpty(itemUniqueName))
            {
                node = null;
                return false;
            }
            return _byItemName.TryGetValue(itemUniqueName, out node);
        }

        public static bool IsItemGatedByTechTree(string itemUniqueName)
        {
            TechNodeDefinition dummy;
            return TryGetNodeForItem(itemUniqueName, out dummy);
        }

        public static TechNodeDefinition[] GetAllNodes()
        {
            EnsureCatalogSynced();
            return _nodes;
        }
    }
}
