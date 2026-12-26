using IndustrialRaft.Compat;
using IndustrialRaft.Core;
using IndustrialRaft.Machines.Mining;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Machines
{
    /// <summary>
    /// 深海自动采矿平台交互区（PowerToggle / SonarScreen / DrillBay / OutputBay），
    /// 严格遵循 Action-Only HUD 规范。
    /// </summary>
    public sealed class DeepMiningControlNode : MonoBehaviour, IRaycastable
    {
        public string controlId;
        public DeepMiningPlatformNode ownerPlatform;
        private bool _isHovered;

        private DeepMiningPlatformNode ResolveOwner()
        {
            if (ownerPlatform != null) return ownerPlatform;
            ownerPlatform = GetComponentInParent<DeepMiningPlatformNode>();
            return ownerPlatform;
        }

        public void OnIsRayed()
        {
            if (RaftGameFacade.IsAnyMenuOpen) return;

            DeepMiningPlatformNode owner = ResolveOwner();
            Network_Player localPlayer = RaftGameFacade.LocalPlayer;
            if (owner == null || !owner.IsPlaced || localPlayer == null) return;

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
                if (controlId == "SonarScreen")
                {
                    if (!owner.IsScreenInteractive) return;
                    DeepMiningScreenHitKind hitKind;
                    if (TryRaycastScreen(owner, out hitKind))
                    {
                        if (hitKind == DeepMiningScreenHitKind.SonarPing)
                        {
                            owner.HandleScreenSonarPing();
                        }
                        else if (hitKind == DeepMiningScreenHitKind.StartStop)
                        {
                            owner.HandleScreenToggleMining();
                        }
                    }
                }
                else if (controlId == "DrillBay")
                {
                    owner.HandleDrillBayInteract(localPlayer, shiftHeld);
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

        private void UpdateHudPrompt(DeepMiningPlatformNode owner, Network_Player localPlayer, Item_Base held)
        {
            if (controlId == "PowerToggle")
            {
                RaftGameFacade.ShowInteractPrompt(
                    LocalizationStore.T(owner.IsSwitchOn ? "hud.deep_mining.power_off" : "hud.deep_mining.power_on"),
                    localPlayer);
                return;
            }

            if (controlId == "DrillBay")
            {
                if (held != null && held.UniqueIndex == PluginInfo.ItemIndexMiningDrillBit && owner.Logic.CanAcceptDrillBit)
                {
                    string itemName = RaftGameFacade.GetItemDisplayName(held);
                    RaftGameFacade.ShowInteractPrompt(LocalizationStore.T("hud.deep_mining.insert_bit", itemName), localPlayer);
                    return;
                }
                if (owner.Logic.BufferedDrillBits > 0)
                {
                    string amount = RaftGameFacade.FormatItemAmount(PluginInfo.ItemNameMiningDrillBit, owner.Logic.BufferedDrillBits);
                    RaftGameFacade.ShowInteractPrompt(LocalizationStore.T("hud.deep_mining.take_bit", amount), localPlayer);
                    return;
                }
                RaftGameFacade.HideHud(localPlayer);
                return;
            }

            if (controlId == "OutputBay")
            {
                string nextItem = owner.Logic.PeekOutputItem();
                int cnt = owner.Logic.PeekFrontSameItemCount();
                if (!string.IsNullOrEmpty(nextItem) && cnt > 0)
                {
                    string amount = RaftGameFacade.FormatItemAmount(nextItem, cnt);
                    RaftGameFacade.ShowInteractPrompt(LocalizationStore.T("hud.deep_mining.take_output", amount), localPlayer);
                    return;
                }
                RaftGameFacade.HideHud(localPlayer);
                return;
            }

            if (controlId == "SonarScreen" && owner.IsScreenInteractive)
            {
                DeepMiningScreenHitKind hitKind;
                if (TryRaycastScreen(owner, out hitKind))
                {
                    if (hitKind == DeepMiningScreenHitKind.SonarPing)
                    {
                        RaftGameFacade.ShowInteractPrompt(LocalizationStore.T("hud.deep_mining.sonar_ping"), localPlayer);
                        return;
                    }
                    if (hitKind == DeepMiningScreenHitKind.StartStop)
                    {
                        string key = owner.Logic.IsMiningEnabled ? "hud.deep_mining.stop" : "hud.deep_mining.start";
                        RaftGameFacade.ShowInteractPrompt(LocalizationStore.T(key), localPlayer);
                        return;
                    }
                }
            }

            RaftGameFacade.HideHud(localPlayer);
        }

        private bool TryRaycastScreen(DeepMiningPlatformNode owner, out DeepMiningScreenHitKind hitKind)
        {
            hitKind = DeepMiningScreenHitKind.None;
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
            return owner.Logic.TryHitTestScreen(normX, normY, out hitKind);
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
