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
                if (_cachedInteractLayer == -2)
                {
                    _cachedInteractLayer = LayerMask.NameToLayer("RaycastInteractable");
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

        public static bool TryGetHudDisplay(Network_Player player, out DisplayTextManager display)
        {
            display = null;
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
            if (string.IsNullOrEmpty(message))
            {
                return;
            }
            DisplayTextManager display;
            if (TryGetHudDisplay(player, out display))
            {
                display.ShowText(message, priority, false, 0);
            }
        }

        public static void ShowInteractPrompt(string prompt, Network_Player player = null)
        {
            if (string.IsNullOrEmpty(prompt))
            {
                return;
            }
            DisplayTextManager display;
            if (TryGetHudDisplay(player, out display))
            {
                display.ShowText(prompt, MyInput.Keybinds["Interact"].MainKey, 0, 0, true);
            }
        }

        public static void HideHud(Network_Player player = null)
        {
            DisplayTextManager display;
            if (TryGetHudDisplay(player, out display))
            {
                display.HideDisplayTexts();
            }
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
                    if (IndustrialRaftPlugin.Log != null)
                    {
                        IndustrialRaftPlugin.Log.LogError("[IndustrialRaft.Compat] Exception during OnSessionCleanup: " + ex);
                    }
                }
            }
        }
    }
}
