using IndustrialRaft.Compat;
using IndustrialRaft.Core;
using IndustrialRaft.Systems.Config;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Machines
{
    /// <summary>
    /// 无人机交易站实体交互区（PowerToggle / OfferPrev / OfferNext / TradeScreen / CurrencyBay / OutputBay），
    /// 严格遵循 Action-Only HUD 规范。
    /// </summary>
    public sealed class DroneTradingControlNode : MonoBehaviour, IRaycastable
    {
        public string controlId;
        public DroneTradingStationNode ownerStation;
        private bool _isHovered;

        private DroneTradingStationNode ResolveOwner()
        {
            if (ownerStation != null)
            {
                return ownerStation;
            }
            ownerStation = GetComponentInParent<DroneTradingStationNode>();
            return ownerStation;
        }

        public void OnIsRayed()
        {
            if (RaftGameFacade.IsAnyMenuOpen)
            {
                return;
            }

            DroneTradingStationNode owner = ResolveOwner();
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
                if (controlId == "TradeScreen")
                {
                    DroneTradeOfferConfig hitOffer;
                    if (TryRaycastOffer(owner, out hitOffer) && hitOffer != null)
                    {
                        owner.HandleScreenOfferClick(hitOffer.Id);
                    }
                }
                else if (controlId == "CurrencyBay")
                {
                    owner.HandleCurrencyBayInteract(localPlayer, shiftHeld);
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

        private void UpdateHudPrompt(DroneTradingStationNode owner, Network_Player localPlayer, Item_Base held)
        {
            if (controlId == "PowerToggle")
            {
                RaftGameFacade.ShowInteractPrompt(
                    LocalizationStore.T(owner.IsSwitchOn ? "hud.drone_trading.power_off" : "hud.drone_trading.power_on"),
                    localPlayer);
                return;
            }

            if (controlId == "CurrencyBay")
            {
                if (held != null && owner.Logic.CanAcceptCurrency(held.UniqueName, 1))
                {
                    string itemName = RaftGameFacade.GetItemDisplayName(held);
                    RaftGameFacade.ShowInteractPrompt(LocalizationStore.T("hud.drone_trading.insert_currency", itemName), localPlayer);
                    return;
                }
                if (owner.Logic.CurrencyCount > 0 && !string.IsNullOrEmpty(owner.Logic.CurrencyItemName))
                {
                    string amount = RaftGameFacade.FormatItemAmount(owner.Logic.CurrencyItemName, owner.Logic.CurrencyCount);
                    RaftGameFacade.ShowInteractPrompt(LocalizationStore.T("hud.drone_trading.take_currency", amount), localPlayer);
                    return;
                }
                RaftGameFacade.HideHud(localPlayer);
                return;
            }

            if (controlId == "OutputBay")
            {
                if (owner.Logic.OutputCount > 0 && !string.IsNullOrEmpty(owner.Logic.OutputItemName))
                {
                    string amount = RaftGameFacade.FormatItemAmount(owner.Logic.OutputItemName, owner.Logic.OutputCount);
                    RaftGameFacade.ShowInteractPrompt(LocalizationStore.T("hud.drone_trading.take_output", amount), localPlayer);
                    return;
                }
                RaftGameFacade.HideHud(localPlayer);
                return;
            }

            if (!owner.IsScreenInteractive)
            {
                RaftGameFacade.HideHud(localPlayer);
                return;
            }

            if (controlId == "OfferPrev")
            {
                RaftGameFacade.ShowInteractPrompt(LocalizationStore.T("hud.drone_trading.offer_prev"), localPlayer);
                return;
            }

            if (controlId == "OfferNext")
            {
                RaftGameFacade.ShowInteractPrompt(LocalizationStore.T("hud.drone_trading.offer_next"), localPlayer);
                return;
            }

            if (controlId == "TradeScreen")
            {
                DroneTradeOfferConfig hovered;
                if (TryRaycastOffer(owner, out hovered) && hovered != null)
                {
                    RaftGameFacade.ShowInteractPrompt(LocalizationStore.T("hud.drone_trading.select_offer"), localPlayer);
                }
                else
                {
                    RaftGameFacade.HideHud(localPlayer);
                }
                return;
            }

            RaftGameFacade.HideHud(localPlayer);
        }

        private bool TryRaycastOffer(DroneTradingStationNode owner, out DroneTradeOfferConfig hitOffer)
        {
            hitOffer = null;
            Camera cam = Helper.MainCamera;
            BoxCollider box = GetComponent<BoxCollider>();
            if (cam == null || box == null)
            {
                return false;
            }

            Ray ray = cam.ScreenPointToRay(new Vector3(Screen.width * 0.5f, Screen.height * 0.5f, 0f));
            RaycastHit hit;
            if (!box.Raycast(ray, out hit, 6.0f))
            {
                return false;
            }

            Vector3 localHit = transform.InverseTransformPoint(hit.point) - box.center;
            float halfW = Mathf.Max(0.05f, box.size.x * 0.5f);
            float halfH = Mathf.Max(0.05f, box.size.y * 0.5f);
            float normX = Mathf.Clamp01(0.5f - (localHit.x / (halfW * 2f)));
            float normY = Mathf.Clamp01(0.5f + (localHit.y / (halfH * 2f)));
            return owner.Logic.TryHitTestOffer(normX, normY, out hitOffer);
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
