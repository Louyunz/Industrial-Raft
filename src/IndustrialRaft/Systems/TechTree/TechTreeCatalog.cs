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
                        c.Column,
                        c.Row,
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
