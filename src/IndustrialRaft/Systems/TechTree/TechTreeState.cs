using System;
using System.Collections.Generic;

namespace IndustrialRaft.Systems.TechTree
{
    public enum TechNodeStatus
    {
        Locked = 0,
        Available = 1,
        Researching = 2,
        Unlocked = 3
    }

    /// <summary>
    /// 世界级科技树解锁状态机（零 Unity 依赖，供单测、存档持久化与联机同步共用）。
    /// </summary>
    public sealed class TechTreeState
    {
        private readonly HashSet<string> _unlocked =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public int UnlockedCount
        {
            get { return _unlocked.Count; }
        }

        public bool IsUnlocked(string techId)
        {
            if (string.IsNullOrEmpty(techId))
            {
                return false;
            }
            return _unlocked.Contains(techId);
        }

        public bool ArePrerequisitesMet(string techId)
        {
            TechNodeDefinition node;
            if (!TechTreeCatalog.TryGetNode(techId, out node))
            {
                return false;
            }
            for (int i = 0; i < node.Prerequisites.Length; i++)
            {
                if (!_unlocked.Contains(node.Prerequisites[i]))
                {
                    return false;
                }
            }
            return true;
        }

        public bool CanStartResearch(string techId)
        {
            TechNodeDefinition node;
            if (!TechTreeCatalog.TryGetNode(techId, out node))
            {
                return false;
            }
            if (_unlocked.Contains(node.Id))
            {
                return false;
            }
            return ArePrerequisitesMet(node.Id);
        }

        public TechNodeStatus GetNodeStatus(string techId, string activeResearchTechId)
        {
            if (IsUnlocked(techId))
            {
                return TechNodeStatus.Unlocked;
            }
            if (!string.IsNullOrEmpty(activeResearchTechId)
                && string.Equals(techId, activeResearchTechId, StringComparison.OrdinalIgnoreCase))
            {
                return TechNodeStatus.Researching;
            }
            if (ArePrerequisitesMet(techId))
            {
                return TechNodeStatus.Available;
            }
            return TechNodeStatus.Locked;
        }

        public bool Unlock(string techId)
        {
            TechNodeDefinition node;
            if (!TechTreeCatalog.TryGetNode(techId, out node))
            {
                return false;
            }
            return _unlocked.Add(node.Id);
        }

        public bool Lock(string techId)
        {
            TechNodeDefinition node;
            if (!TechTreeCatalog.TryGetNode(techId, out node))
            {
                return false;
            }
            return _unlocked.Remove(node.Id);
        }

        public void UnlockAll()
        {
            TechNodeDefinition[] all = TechTreeCatalog.GetAllNodes();
            for (int i = 0; i < all.Length; i++)
            {
                _unlocked.Add(all[i].Id);
            }
        }

        public void Reset()
        {
            _unlocked.Clear();
        }

        public bool LoadUnlocked(IEnumerable<string> techIds)
        {
            HashSet<string> next = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (techIds != null)
            {
                foreach (string id in techIds)
                {
                    TechNodeDefinition node;
                    if (TechTreeCatalog.TryGetNode(id, out node))
                    {
                        next.Add(node.Id);
                    }
                }
            }

            if (_unlocked.SetEquals(next))
            {
                return false;
            }

            _unlocked.Clear();
            foreach (string id in next)
            {
                _unlocked.Add(id);
            }
            return true;
        }

        public List<string> GetUnlockedSnapshot()
        {
            List<string> list = new List<string>(_unlocked.Count);
            TechNodeDefinition[] all = TechTreeCatalog.GetAllNodes();
            for (int i = 0; i < all.Length; i++)
            {
                if (_unlocked.Contains(all[i].Id))
                {
                    list.Add(all[i].Id);
                }
            }
            return list;
        }

        public bool IsItemUnlocked(string itemUniqueName)
        {
            TechNodeDefinition node;
            if (!TechTreeCatalog.TryGetNodeForItem(itemUniqueName, out node))
            {
                return true;
            }
            return _unlocked.Contains(node.Id);
        }
    }
}
