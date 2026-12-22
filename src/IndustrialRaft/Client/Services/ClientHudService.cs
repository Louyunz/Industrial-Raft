using IndustrialRaft.Compat;
using IndustrialRaft.Core;
using UnityEngine;

namespace IndustrialRaft.Client.Services
{
    /// <summary>
    /// 客户端 HUD 提示服务：统一封装原版 DisplayTextManager 提示文本与按键提示渲染。
    /// 仅在 ListenHost / ClientOnly 角色装配，ServerOnly 下不会访问 LocalPlayer.canvas。
    /// </summary>
    public sealed class ClientHudService : IHudService
    {
        private static bool TryGetDisplay(Network_Player player, out DisplayTextManager display)
        {
            display = null;
            Network_Player target = player != null ? player : RaftGameFacade.LocalPlayer;
            if (target == null || target.canvas == null || target.canvas.displayTextManager == null)
            {
                return false;
            }
            display = target.canvas.displayTextManager;
            return true;
        }

        public void ShowToast(string message, int priority = 2, Network_Player player = null)
        {
            if (string.IsNullOrEmpty(message))
            {
                return;
            }
            DisplayTextManager display;
            if (TryGetDisplay(player, out display))
            {
                display.ShowText(message, priority, false, 0);
            }
        }

        public void ShowInteractPrompt(Network_Player player, string text)
        {
            ShowKeyPrompt(player, text, RaftGameFacade.GetInteractKey());
        }

        public void ShowKeyPrompt(Network_Player player, string text, KeyCode key)
        {
            if (string.IsNullOrEmpty(text))
            {
                return;
            }
            DisplayTextManager display;
            if (TryGetDisplay(player, out display))
            {
                display.ShowText(text, key, 0, 0, true);
            }
        }

        public void ShowDualPrompt(
            Network_Player player,
            string primaryPrompt,
            KeyCode primaryKey,
            string secondaryPrompt,
            KeyCode secondaryKey)
        {
            DisplayTextManager display;
            if (!TryGetDisplay(player, out display))
            {
                return;
            }
            if (!string.IsNullOrEmpty(primaryPrompt))
            {
                display.ShowText(primaryPrompt, primaryKey, 0, 0, true);
                if (!string.IsNullOrEmpty(secondaryPrompt))
                {
                    display.ShowText(secondaryPrompt, secondaryKey, 1, 0, false);
                }
            }
            else if (!string.IsNullOrEmpty(secondaryPrompt))
            {
                display.ShowText(secondaryPrompt, secondaryKey, 0, 0, true);
            }
        }

        public void ShowPlainPrompt(Network_Player player, string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return;
            }
            DisplayTextManager display;
            if (TryGetDisplay(player, out display))
            {
                display.ShowText(text, 0, true, 0);
            }
        }

        public void HideInteractPrompt(Network_Player player)
        {
            DisplayTextManager display;
            if (TryGetDisplay(player, out display))
            {
                display.HideDisplayTexts();
            }
        }
    }
}
