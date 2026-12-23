using System;
using System.Collections.Generic;
using IndustrialRaft.Compat;
using IndustrialRaft.Core;
using IndustrialRaft.Machines;

namespace IndustrialRaft.Systems.TechTree
{
    /// <summary>
    /// 科技树运行时总控：
    /// 1. 维护当前存档的 TechTreeState（在离局时通过 OnSessionCleanup 清空）；
    /// 2. 将解锁状态同步到 Raft 原版 ItemInstance_Recipe.Learned 并实时刷新 CraftingMenu（创造模式亦不自动全解锁）；
    /// 3. 与 PowerGridPersistence（存档快照）和 IndustrialNetworkSync（联机即时解锁/同步广播）联动。
    /// </summary>
    public static class TechTreeRuntime
    {
        private static readonly TechTreeState StateInstance = new TechTreeState();
        private static bool _initialized;

        public static TechTreeState State
        {
            get
            {
                EnsureInitialized();
                return StateInstance;
            }
        }

        public static void EnsureInitialized()
        {
            if (_initialized)
            {
                return;
            }
            _initialized = true;
            RaftGameFacade.OnSessionCleanup += HandleSessionCleanup;
        }

        private static void HandleSessionCleanup()
        {
            StateInstance.Reset();
            SyncRecipesToGame();
        }

        public static bool UnlockTech(string techId, bool broadcastIfHost)
        {
            EnsureInitialized();
            if (!StateInstance.Unlock(techId))
            {
                return false;
            }

            SyncRecipesToGame();
            SupercomputerNode.NotifyTechTreeChanged();

            if (broadcastIfHost && IndustrialNetworkSync.IsHostAuthority)
            {
                IndustrialNetworkSync.BroadcastTechUnlocked(techId);
            }

            if (IndustrialRaftPlugin.Log != null)
            {
                IndustrialRaftPlugin.Log.LogInfo("[IndustrialRaft] Tech unlocked: " + techId);
            }
            return true;
        }

        public static bool LockTech(string techId, bool broadcastIfHost)
        {
            EnsureInitialized();
            if (!StateInstance.Lock(techId))
            {
                return false;
            }

            SyncRecipesToGame();
            SupercomputerNode.NotifyTechTreeChanged();

            if (broadcastIfHost && IndustrialNetworkSync.IsHostAuthority)
            {
                IndustrialNetworkSync.BroadcastTechSnapshot(StateInstance.GetUnlockedSnapshot());
            }

            if (IndustrialRaftPlugin.Log != null)
            {
                IndustrialRaftPlugin.Log.LogInfo("[IndustrialRaft] Tech locked: " + techId);
            }
            return true;
        }

        public static void UnlockAllTech(bool broadcastIfHost)
        {
            EnsureInitialized();
            StateInstance.UnlockAll();
            SyncRecipesToGame();
            SupercomputerNode.NotifyTechTreeChanged();

            if (broadcastIfHost && IndustrialNetworkSync.IsHostAuthority)
            {
                IndustrialNetworkSync.BroadcastTechSnapshot(StateInstance.GetUnlockedSnapshot());
            }
        }

        public static void LockAllTech(bool broadcastIfHost)
        {
            EnsureInitialized();
            StateInstance.Reset();
            SyncRecipesToGame();
            SupercomputerNode.NotifyTechTreeChanged();

            if (broadcastIfHost && IndustrialNetworkSync.IsHostAuthority)
            {
                IndustrialNetworkSync.BroadcastTechSnapshot(StateInstance.GetUnlockedSnapshot());
            }
        }

        public static void ApplyUnlockedFromSnapshot(IEnumerable<string> techIds)
        {
            EnsureInitialized();
            bool stateChanged = StateInstance.LoadUnlocked(techIds);
            SyncRecipesToGame();
            if (stateChanged)
            {
                SupercomputerNode.NotifyTechTreeChanged();
            }
        }

        public static List<string> GetUnlockedSnapshot()
        {
            EnsureInitialized();
            return StateInstance.GetUnlockedSnapshot();
        }

        public static void SyncRecipesToGame()
        {
            EnsureInitialized();

            bool anyRecipeChanged = false;
            TechNodeDefinition[] nodes = TechTreeCatalog.GetAllNodes();
            for (int i = 0; i < nodes.Length; i++)
            {
                TechNodeDefinition node = nodes[i];
                bool unlocked = StateInstance.IsUnlocked(node.Id);
                string[] items = node.UnlockedItemNames;
                for (int j = 0; j < items.Length; j++)
                {
                    Item_Base item = ItemManager.GetItemByName(items[j]);
                    if (item != null && item.settings_recipe != null && item.settings_recipe.Learned != unlocked)
                    {
                        item.settings_recipe.Learned = unlocked;
                        anyRecipeChanged = true;
                    }
                }
            }

            if (!anyRecipeChanged)
            {
                return;
            }

            CraftingMenu menu = ComponentManager<CraftingMenu>.Value;
            if (menu != null && menu.gameObject.activeInHierarchy)
            {
                try
                {
                    bool hasScroll = menu.scrollRect != null && menu.scrollRect.verticalScrollbar != null;
                    float savedScroll = hasScroll ? menu.scrollRect.verticalScrollbar.value : 1f;
                    menu.ReselectCategory();
                    if (hasScroll && menu.scrollRect.vertical)
                    {
                        menu.scrollRect.verticalScrollbar.value = UnityEngine.Mathf.Clamp01(savedScroll);
                    }
                }
                catch
                {
                }
            }
        }
    }
}
