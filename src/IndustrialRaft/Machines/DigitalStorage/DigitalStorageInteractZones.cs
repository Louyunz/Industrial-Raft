using IndustrialRaft.Compat;
using IndustrialRaft.Core;
using IndustrialRaft.Systems.DigitalStorage;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Machines.DigitalStorage
{
    /// <summary>
    /// Digital Storage Drive physical disk bay interact zone (bays 0..5 only).
    /// Terminal UI opening moved to DigitalStorageTerminalZone (METRM).
    /// </summary>
    public sealed class DigitalStorageDriveZone : MonoBehaviour, IRaycastable
    {
        public DigitalStorageDriveNode ownerNode;
        public int bayIndex = 0;

        private bool _isHovered;

        private DigitalStorageDriveNode ResolveOwner()
        {
            if (ownerNode == null)
            {
                ownerNode = GetComponentInParent<DigitalStorageDriveNode>();
            }
            return ownerNode;
        }

        public void OnRayEnter()
        {
            _isHovered = true;
        }

        public void OnIsRayed()
        {
            if (RaftGameFacade.IsAnyMenuOpen)
            {
                return;
            }
            DigitalStorageDriveNode owner = ResolveOwner();
            Network_Player localPlayer = RaftGameFacade.LocalPlayer;
            if (owner == null || !owner.IsPlaced || localPlayer == null)
            {
                return;
            }

            Item_Base inHand = RaftGameFacade.GetSelectedHotbarItem(localPlayer);
            if (inHand != null && (inHand.UniqueName == PluginInfo.ItemNameCableConnector
                || inHand.UniqueName == PluginInfo.ItemNameDigitalFiberConnector
                || inHand.UniqueName == PluginInfo.ItemNameWrench))
            {
                return;
            }

            if (bayIndex < 0 || bayIndex >= DigitalStorageDriveLogic.BayCount)
            {
                return;
            }

            _isHovered = true;

            bool hasDisk = owner.Logic.HasDisk(bayIndex);
            bool holdingDisk = inHand != null && StorageDiskCodec.IsStorageDiskItem(inHand.UniqueIndex);

            if (hasDisk)
            {
                RaftGameFacade.ShowInteractPrompt(LocalizationStore.T("hud.me_drive.eject_disk"), localPlayer);
                if (RaftGameFacade.IsButtonDown("Interact"))
                {
                    string fb;
                    DigitalStorageNetworkManager.TryEjectDiskToPlayer(localPlayer, owner, bayIndex, out fb);
                    if (!string.IsNullOrEmpty(fb))
                    {
                        RaftGameFacade.ShowToast(LocalizationStore.T(fb), 2, localPlayer);
                    }
                }
            }
            else if (holdingDisk)
            {
                RaftGameFacade.ShowInteractPrompt(LocalizationStore.T("hud.me_drive.insert_disk"), localPlayer);
                if (RaftGameFacade.IsButtonDown("Interact"))
                {
                    string fb;
                    DigitalStorageNetworkManager.TryInsertDiskFromPlayer(localPlayer, owner, bayIndex, out fb);
                    if (!string.IsNullOrEmpty(fb))
                    {
                        RaftGameFacade.ShowToast(LocalizationStore.T(fb), 2, localPlayer);
                    }
                }
            }
            else
            {
                RaftGameFacade.HideHud(localPlayer);
            }
        }

        public void OnRayExit()
        {
            if (!_isHovered)
            {
                return;
            }
            _isHovered = false;
            Network_Player localPlayer = RaftGameFacade.LocalPlayer;
            if (localPlayer != null)
            {
                RaftGameFacade.HideHud(localPlayer);
            }
        }
    }

    /// <summary>
    /// Digital Storage Terminal interact zone (METRM): press E to open ME terminal UI.
    /// </summary>
    public sealed class DigitalStorageTerminalZone : MonoBehaviour, IRaycastable
    {
        public DigitalStorageTerminalNode ownerNode;

        private bool _isHovered;

        private DigitalStorageTerminalNode ResolveOwner()
        {
            if (ownerNode == null)
            {
                ownerNode = GetComponentInParent<DigitalStorageTerminalNode>();
            }
            return ownerNode;
        }

        public void OnRayEnter()
        {
            _isHovered = true;
        }

        public void OnIsRayed()
        {
            if (RaftGameFacade.IsAnyMenuOpen)
            {
                return;
            }
            DigitalStorageTerminalNode owner = ResolveOwner();
            Network_Player localPlayer = RaftGameFacade.LocalPlayer;
            if (owner == null || !owner.IsPlaced || localPlayer == null)
            {
                return;
            }

            Item_Base inHand = RaftGameFacade.GetSelectedHotbarItem(localPlayer);
            if (inHand != null && (inHand.UniqueName == PluginInfo.ItemNameCableConnector
                || inHand.UniqueName == PluginInfo.ItemNameDigitalFiberConnector
                || inHand.UniqueName == PluginInfo.ItemNameWrench))
            {
                return;
            }

            _isHovered = true;
            RaftGameFacade.ShowInteractPrompt(LocalizationStore.T("hud.me_terminal.open"), localPlayer);
            if (RaftGameFacade.IsButtonDown("Interact"))
            {
                owner.RequestOpenTerminal(localPlayer);
            }
        }

        public void OnRayExit()
        {
            if (!_isHovered)
            {
                return;
            }
            _isHovered = false;
            Network_Player localPlayer = RaftGameFacade.LocalPlayer;
            if (localPlayer != null)
            {
                RaftGameFacade.HideHud(localPlayer);
            }
        }
    }
}
