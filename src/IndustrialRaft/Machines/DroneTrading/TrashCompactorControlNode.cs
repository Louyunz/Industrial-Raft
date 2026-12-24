using IndustrialRaft.Compat;
using IndustrialRaft.Core;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Machines
{
    /// <summary>
    /// 工业垃圾压缩机实体交互区（PowerToggle / Hopper），严格遵循 Action-Only HUD 规范。
    /// </summary>
    public sealed class TrashCompactorControlNode : MonoBehaviour, IRaycastable
    {
        public string controlId;
        public TrashCompactorNode ownerCompactor;
        private bool _isHovered;

        private TrashCompactorNode ResolveOwner()
        {
            if (ownerCompactor != null)
            {
                return ownerCompactor;
            }
            ownerCompactor = GetComponentInParent<TrashCompactorNode>();
            return ownerCompactor;
        }

        public void OnIsRayed()
        {
            if (RaftGameFacade.IsAnyMenuOpen)
            {
                return;
            }

            TrashCompactorNode owner = ResolveOwner();
            Network_Player localPlayer = RaftGameFacade.LocalPlayer;
            if (owner == null || !owner.IsPlaced || localPlayer == null)
            {
                return;
            }

            Item_Base inHand = RaftGameFacade.GetSelectedHotbarItem(localPlayer);
            if (inHand != null && inHand.UniqueName == PluginInfo.ItemNameCableConnector)
            {
                return;
            }

            _isHovered = true;
            UpdateHudPrompt(owner, localPlayer, inHand);

            if (RaftGameFacade.IsButtonDown("Interact"))
            {
                bool shiftHeld = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
                if (controlId == "PowerToggle")
                {
                    owner.HandlePowerToggle();
                }
                else if (controlId == "Hopper")
                {
                    owner.HandleHopperInteract(localPlayer, shiftHeld);
                }
            }
        }

        private void UpdateHudPrompt(TrashCompactorNode owner, Network_Player localPlayer, Item_Base held)
        {
            if (controlId == "PowerToggle")
            {
                RaftGameFacade.ShowInteractPrompt(
                    LocalizationStore.T(owner.IsSwitchOn ? "hud.compactor.power_off" : "hud.compactor.power_on"),
                    localPlayer);
                return;
            }

            if (controlId == "Hopper")
            {
                if (held != null && owner.Logic.CanAcceptItem(held.UniqueName, 1))
                {
                    string itemName = RaftGameFacade.GetItemDisplayName(held);
                    RaftGameFacade.ShowInteractPrompt(LocalizationStore.T("hud.compactor.insert_item", itemName), localPlayer);
                    return;
                }
                if (owner.Logic.OutputCubes > 0 && !string.IsNullOrEmpty(owner.Logic.OutputItemName))
                {
                    string outAmount = RaftGameFacade.FormatItemAmount(owner.Logic.OutputItemName, owner.Logic.OutputCubes);
                    RaftGameFacade.ShowInteractPrompt(LocalizationStore.T("hud.compactor.take_output", outAmount), localPlayer);
                    return;
                }
                RaftGameFacade.HideHud(localPlayer);
                return;
            }

            RaftGameFacade.HideHud(localPlayer);
        }

        public void OnRayEnter()
        {
            _isHovered = true;
        }

        public void OnRayExit()
        {
            if (_isHovered)
            {
                _isHovered = false;
                Network_Player localPlayer = RaftGameFacade.LocalPlayer;
                if (localPlayer != null)
                {
                    RaftGameFacade.HideHud(localPlayer);
                }
            }
        }
    }
}
