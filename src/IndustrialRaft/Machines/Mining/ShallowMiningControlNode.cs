using IndustrialRaft.Compat;
using IndustrialRaft.Core;
using IndustrialRaft.Machines.Mining;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Machines
{
    /// <summary>
    /// 浅海自动采矿平台交互区（PowerToggle / FilterScreen / OutputBay），
    /// 严格遵循 Action-Only HUD 规范。
    /// </summary>
    public sealed class ShallowMiningControlNode : MonoBehaviour, IRaycastable
    {
        public string controlId;
        public ShallowMiningPlatformNode ownerPlatform;
        private bool _isHovered;

        private ShallowMiningPlatformNode ResolveOwner()
        {
            if (ownerPlatform != null) return ownerPlatform;
            ownerPlatform = GetComponentInParent<ShallowMiningPlatformNode>();
            return ownerPlatform;
        }

        public void OnIsRayed()
        {
            if (RaftGameFacade.IsAnyMenuOpen) return;

            ShallowMiningPlatformNode owner = ResolveOwner();
            Network_Player localPlayer = RaftGameFacade.LocalPlayer;
            if (owner == null || !owner.IsPlaced || localPlayer == null) return;

            Item_Base inHand = RaftGameFacade.GetSelectedHotbarItem(localPlayer);
            if (inHand != null && inHand.UniqueName == PluginInfo.ItemNameCableConnector)
            {
                return;
            }

            _isHovered = true;
            UpdateHudPrompt(owner, localPlayer);

            if (RaftGameFacade.IsButtonDown("Interact"))
            {
                bool shiftHeld = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
                if (controlId == "FilterScreen")
                {
                    if (!owner.IsScreenInteractive) return;
                    ShallowMiningScreenHitKind hitKind;
                    int hitSlot;
                    if (TryRaycastScreen(owner, out hitKind, out hitSlot))
                    {
                        if (hitKind == ShallowMiningScreenHitKind.FilterToggle)
                        {
                            owner.HandleScreenFilterToggle(hitSlot);
                        }
                        else if (hitKind == ShallowMiningScreenHitKind.SelectAll)
                        {
                            owner.HandleScreenSelectAll();
                        }
                        else if (hitKind == ShallowMiningScreenHitKind.ClearAll)
                        {
                            owner.HandleScreenClearAll();
                        }
                        else if (hitKind == ShallowMiningScreenHitKind.StartStop)
                        {
                            owner.HandleScreenToggleMining();
                        }
                    }
                }
                else if (controlId == "OutputBay")
                {
                    owner.HandleOutputBayInteract(localPlayer, shiftHeld);
                }
                else
                {
                    owner.HandleControlInteract(controlId);
                }
            }
        }

        private void UpdateHudPrompt(ShallowMiningPlatformNode owner, Network_Player localPlayer)
        {
            if (controlId == "PowerToggle")
            {
                RaftGameFacade.ShowInteractPrompt(
                    LocalizationStore.T(owner.IsSwitchOn ? "hud.shallow_mining.power_off" : "hud.shallow_mining.power_on"),
                    localPlayer);
                return;
            }

            if (controlId == "OutputBay")
            {
                string nextItem = owner.Logic.PeekOutputItem();
                int cnt = owner.Logic.PeekFrontSameItemCount();
                if (!string.IsNullOrEmpty(nextItem) && cnt > 0)
                {
                    string amount = RaftGameFacade.FormatItemAmount(nextItem, cnt);
                    RaftGameFacade.ShowInteractPrompt(LocalizationStore.T("hud.shallow_mining.take_output", amount), localPlayer);
                    return;
                }
                RaftGameFacade.HideHud(localPlayer);
                return;
            }

            if (controlId == "FilterScreen" && owner.IsScreenInteractive)
            {
                ShallowMiningScreenHitKind hitKind;
                int hitSlot;
                if (TryRaycastScreen(owner, out hitKind, out hitSlot))
                {
                    if (hitKind == ShallowMiningScreenHitKind.FilterToggle)
                    {
                        RaftGameFacade.ShowInteractPrompt(LocalizationStore.T("hud.shallow_mining.toggle_filter"), localPlayer);
                        return;
                    }
                    if (hitKind == ShallowMiningScreenHitKind.SelectAll)
                    {
                        RaftGameFacade.ShowInteractPrompt(LocalizationStore.T("hud.shallow_mining.select_all"), localPlayer);
                        return;
                    }
                    if (hitKind == ShallowMiningScreenHitKind.ClearAll)
                    {
                        RaftGameFacade.ShowInteractPrompt(LocalizationStore.T("hud.shallow_mining.clear_all"), localPlayer);
                        return;
                    }
                    if (hitKind == ShallowMiningScreenHitKind.StartStop)
                    {
                        string key = owner.Logic.IsMiningEnabled ? "hud.shallow_mining.stop" : "hud.shallow_mining.start";
                        RaftGameFacade.ShowInteractPrompt(LocalizationStore.T(key), localPlayer);
                        return;
                    }
                }
            }

            RaftGameFacade.HideHud(localPlayer);
        }

        private bool TryRaycastScreen(ShallowMiningPlatformNode owner, out ShallowMiningScreenHitKind hitKind, out int hitSlot)
        {
            hitKind = ShallowMiningScreenHitKind.None;
            hitSlot = -1;
            Camera cam = Helper.MainCamera;
            BoxCollider box = GetComponent<BoxCollider>();
            if (cam == null || box == null) return false;

            Ray ray = cam.ScreenPointToRay(new Vector3(Screen.width * 0.5f, Screen.height * 0.5f, 0f));
            RaycastHit hit;
            if (!box.Raycast(ray, out hit, 6.0f)) return false;

            Vector3 localHit = transform.InverseTransformPoint(hit.point) - box.center;
            float halfW = Mathf.Max(0.05f, box.size.x * 0.5f);
            float halfH = Mathf.Max(0.05f, box.size.y * 0.5f);
            float normX = Mathf.Clamp01(0.5f - (localHit.x / (halfW * 2f)));
            float normY = Mathf.Clamp01(0.5f + (localHit.y / (halfH * 2f)));
            return owner.Logic.TryHitTestScreen(normX, normY, out hitKind, out hitSlot);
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
