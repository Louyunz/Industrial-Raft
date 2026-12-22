using IndustrialRaft.Compat;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Machines
{
    /// <summary>
    /// 电磁弹射座椅沙发座舱交互区（按 E 坐上座椅，极简 HUD 仅显示“坐下”）。
    /// </summary>
    public sealed class EjectionSeatInteractZone : MonoBehaviour, IRaycastable
    {
        public EjectionSeatNode ownerNode;

        private EjectionSeatNode ResolveOwner()
        {
            if (ownerNode != null)
            {
                return ownerNode;
            }
            ownerNode = GetComponentInParent<EjectionSeatNode>();
            return ownerNode;
        }

        public void OnIsRayed()
        {
            if (CanvasHelper.ActiveMenu != MenuType.None || PlayerItemManager.IsBusy)
            {
                return;
            }

            EjectionSeatNode owner = ResolveOwner();
            Network_Player localPlayer = RaftGameFacade.LocalPlayer;
            if (owner == null || !owner.IsPlaced || localPlayer == null || owner.HasSeatedPlayer || owner.IsLaunching)
            {
                RaftGameFacade.HideHud(localPlayer);
                return;
            }

            RaftGameFacade.ShowInteractPrompt(LocalizationStore.T("hud.ejection_seat.sit"), localPlayer);

            if (MyInput.GetButtonDown("Interact"))
            {
                RaftGameFacade.HideHud(localPlayer);
                owner.TryLocalPlayerSit(localPlayer);
            }
        }

        public void OnRayEnter()
        {
        }

        public void OnRayExit()
        {
            RaftGameFacade.HideHud(RaftGameFacade.LocalPlayer);
        }
    }

    /// <summary>
    /// 附属终端物理 3D 按键的独立射线交互代理（E 常规步进，Shift+E 快速步进，零 2D 弹窗 UI）。
    /// </summary>
    public sealed class EjectionTerminalButtonNode : MonoBehaviour, IRaycastable
    {
        public string controlId;
        public EjectionSeatNode ownerNode;

        private EjectionSeatNode ResolveOwner()
        {
            if (ownerNode != null)
            {
                return ownerNode;
            }
            ownerNode = GetComponentInParent<EjectionSeatNode>();
            return ownerNode;
        }

        public void OnIsRayed()
        {
            if (CanvasHelper.ActiveMenu != MenuType.None || PlayerItemManager.IsBusy)
            {
                return;
            }

            EjectionSeatNode owner = ResolveOwner();
            Network_Player localPlayer = RaftGameFacade.LocalPlayer;
            if (owner == null || !owner.IsPlaced || localPlayer == null)
            {
                RaftGameFacade.HideHud(localPlayer);
                return;
            }

            string prompt = owner.GetButtonPromptText(controlId);
            if (string.IsNullOrEmpty(prompt))
            {
                RaftGameFacade.HideHud(localPlayer);
                return;
            }

            RaftGameFacade.ShowInteractPrompt(prompt, localPlayer);

            if (MyInput.GetButtonDown("Interact"))
            {
                bool shiftHeld = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
                owner.HandleTerminalButtonPress(controlId, shiftHeld);
            }
        }

        public void OnRayEnter()
        {
        }

        public void OnRayExit()
        {
            RaftGameFacade.HideHud(RaftGameFacade.LocalPlayer);
        }
    }
}
