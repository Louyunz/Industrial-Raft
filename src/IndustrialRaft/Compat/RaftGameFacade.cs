using System;
using IndustrialRaft.Core;
using UnityEngine;

namespace IndustrialRaft.Compat
{
    /// <summary>
    /// Raft 运行时高频游戏门面适配层：
    /// 统一封装本地玩家/主机权限、HUD 提示、木筏坐标转换、Layer 常量与离局清理事件，
    /// 避免在机器与工具业务层四处散落 ComponentManager / displayTextManager / lockedPivot 样板代码。
    /// </summary>
    public static class RaftGameFacade
    {
        private static int _cachedBlockLayer = -2;
        private static int _cachedInteractLayer = -2;

        /// <summary>
        /// 退出当前世界存档或返回主菜单时由唯一 Helper.OnLeaveGame 补丁触发。
        /// </summary>
        public static event Action OnSessionCleanup;

        public static Network_Player LocalPlayer
        {
            get { return ComponentManager<Network_Player>.Value; }
        }

        public static Raft RaftInstance
        {
            get { return ComponentManager<Raft>.Value; }
        }

        public static Transform RaftLockedPivot
        {
            get
            {
                GameManager gm = SingletonGeneric<GameManager>.Singleton;
                return gm != null ? gm.lockedPivot : null;
            }
        }

        public static bool IsHost
        {
            get { return Raft_Network.IsHost; }
        }

        public static bool InMenuScene
        {
            get { return Raft_Network.InMenuScene; }
        }

        public static bool IsGameLoading
        {
            get { return SaveAndLoad.IsGameLoading; }
        }

        /// <summary>
        /// 当前是否打开了任意原版界面菜单（背包/研究台/暂停菜单等）。
        /// </summary>
        public static bool IsAnyMenuOpen
        {
            get { return CanvasHelper.ActiveMenu != MenuType.None; }
        }

        public static bool IsButtonDown(string actionName)
        {
            return !string.IsNullOrEmpty(actionName) && MyInput.GetButtonDown(actionName);
        }

        public static bool IsInteractButtonDown()
        {
            return MyInput.GetButtonDown("Interact");
        }

        public static bool IsRotateButtonDown(bool allowRawRKeyFallback = false)
        {
            return MyInput.GetButtonDown("Rotate") || (allowRawRKeyFallback && Input.GetKeyDown(KeyCode.R));
        }

        public static int BlockLayer
        {
            get
            {
                if (_cachedBlockLayer == -2)
                {
                    _cachedBlockLayer = LayerMask.NameToLayer("Block");
                }
                return _cachedBlockLayer;
            }
        }

        public static int InteractLayer
        {
            get
            {
                if (_cachedInteractLayer < 0)
                {
                    int byName = LayerMask.NameToLayer("RaycastInteractable");
                    if (byName >= 0)
                    {
                        _cachedInteractLayer = byName;
                    }
                    else
                    {
                        int mask = LayerMasks.MASK_RaycastInteractable.value;
                        if (mask != 0)
                        {
                            for (int bit = 0; bit < 32; bit++)
                            {
                                if ((mask & (1 << bit)) != 0)
                                {
                                    _cachedInteractLayer = bit;
                                    break;
                                }
                            }
                        }
                    }
                }
                return _cachedInteractLayer;
            }
        }

        public static Vector3 WorldToRaftLocal(Vector3 worldPos)
        {
            Transform pivot = RaftLockedPivot;
            return pivot != null ? pivot.InverseTransformPoint(worldPos) : worldPos;
        }

        public static Vector3 RaftLocalToWorld(Vector3 raftLocalPos)
        {
            Transform pivot = RaftLockedPivot;
            return pivot != null ? pivot.TransformPoint(raftLocalPos) : raftLocalPos;
        }

        public static ushort GetShipId(Transform node)
        {
            return ShipContextCompat.GetShipId(node);
        }

        public static Transform GetShipPivot(Transform node)
        {
            return ShipContextCompat.GetShipPivot(node);
        }

        public static Vector3 WorldToShipLocal(Transform node, Vector3 worldPos)
        {
            return ShipContextCompat.WorldToShipLocal(node, worldPos);
        }

        public static bool TryGetHudDisplay(Network_Player player, out DisplayTextManager display)
        {
            display = null;
            if (RuntimeServices.IsServerOnly)
            {
                return false;
            }
            Network_Player target = player != null ? player : LocalPlayer;
            if (target == null || target.canvas == null || target.canvas.displayTextManager == null)
            {
                return false;
            }
            display = target.canvas.displayTextManager;
            return true;
        }

        public static void ShowToast(string message, int priority = 2, Network_Player player = null)
        {
            RuntimeServices.Hud.ShowToast(message, priority, player);
        }

        public static KeyCode GetInteractKey()
        {
            if (MyInput.Keybinds != null && MyInput.Keybinds.ContainsKey("Interact"))
            {
                return MyInput.Keybinds["Interact"].MainKey;
            }
            return KeyCode.E;
        }

        public static KeyCode GetRotateKey()
        {
            if (MyInput.Keybinds != null && MyInput.Keybinds.ContainsKey("Rotate"))
            {
                return MyInput.Keybinds["Rotate"].MainKey;
            }
            return KeyCode.R;
        }

        public static void ShowInteractPrompt(string prompt, Network_Player player = null)
        {
            RuntimeServices.Hud.ShowInteractPrompt(player, prompt);
        }

        public static void ShowKeyPrompt(string prompt, KeyCode key, Network_Player player = null)
        {
            RuntimeServices.Hud.ShowKeyPrompt(player, prompt, key);
        }

        public static void ShowDualPrompt(
            string primaryPrompt,
            KeyCode primaryKey,
            string secondaryPrompt,
            KeyCode secondaryKey,
            Network_Player player = null)
        {
            RuntimeServices.Hud.ShowDualPrompt(player, primaryPrompt, primaryKey, secondaryPrompt, secondaryKey);
        }

        public static void ShowPlainPrompt(string prompt, Network_Player player = null)
        {
            RuntimeServices.Hud.ShowPlainPrompt(player, prompt);
        }

        public static void HideHud(Network_Player player = null)
        {
            RuntimeServices.Hud.HideInteractPrompt(player);
        }

        /// <summary>
        /// 获取玩家快捷栏当前选中格的物品（兼容所有不可手持的材料/矿粉/精矿浆/晶体/沙子等物品）。
        /// </summary>
        public static Item_Base GetSelectedHotbarItem(Network_Player player = null)
        {
            Network_Player target = player != null ? player : LocalPlayer;
            if (target == null) return null;

            if (target.Inventory != null)
            {
                ItemInstance inst = target.Inventory.GetSelectedHotbarItem();
                if (inst != null && inst.Valid && inst.baseItem != null)
                {
                    return inst.baseItem;
                }
                Slot slot = target.Inventory.GetSelectedHotbarSlot();
                if (slot != null)
                {
                    if (!slot.IsEmpty && slot.itemInstance != null && slot.itemInstance.Valid && slot.itemInstance.baseItem != null)
                    {
                        return slot.itemInstance.baseItem;
                    }
                    return null;
                }
            }

            if (target.PlayerItemManager != null && target.PlayerItemManager.useItemController != null)
            {
                return target.PlayerItemManager.useItemController.GetCurrentItemInHand();
            }
            return null;
        }

        public static string GetItemDisplayName(Item_Base item)
        {
            if (item == null) return string.Empty;
            if (item.settings_Inventory != null && !string.IsNullOrEmpty(item.settings_Inventory.DisplayName))
            {
                return item.settings_Inventory.DisplayName;
            }
            return item.UniqueName ?? string.Empty;
        }

        public static string GetItemDisplayName(int itemIndex)
        {
            if (itemIndex <= 0) return string.Empty;
            return GetItemDisplayName(ItemManager.GetItemByIndex(itemIndex));
        }

        public static string FormatItemAmount(int itemIndex, int count)
        {
            return FormatItemAmount(GetItemDisplayName(itemIndex), count);
        }

        public static string FormatItemAmount(string itemName, int count)
        {
            if (string.IsNullOrEmpty(itemName)) return string.Empty;
            return count > 1 ? string.Format("{0} {1}", count, itemName) : itemName;
        }

        /// <summary>
        /// 由统一生命周期补丁在离开游戏会话时调用，安全广播给所有已订阅子系统。
        /// </summary>
        public static void NotifySessionCleanup()
        {
            Action handlers = OnSessionCleanup;
            if (handlers == null)
            {
                return;
            }

            Delegate[] list = handlers.GetInvocationList();
            for (int i = 0; i < list.Length; i++)
            {
                try
                {
                    Action cb = list[i] as Action;
                    if (cb != null)
                    {
                        cb();
                    }
                }
                catch (Exception ex)
                {
                    ModLog.Error("[IndustrialRaft.Compat] Exception during OnSessionCleanup: " + ex);
                }
            }
        }
    }
}
