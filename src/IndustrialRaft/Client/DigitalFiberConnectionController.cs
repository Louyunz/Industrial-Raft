using System.Collections.Generic;
using IndustrialRaft.Compat;
using IndustrialRaft.Core;
using IndustrialRaft.Systems;
using IndustrialRaft.Systems.DigitalStorage;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Client
{
    /// <summary>
    /// Client-only ME optical fiber point-to-point cabling controller (ServerOnly zero-cost).
    /// Active when holding IR_Tool_DigitalFiberConnector.
    /// </summary>
    public sealed class DigitalFiberConnectionController : MonoBehaviour
    {
        public static DigitalFiberConnectionController Instance { get; private set; }

        private bool _hasStartNode;
        private IMeNetworkNode _startNode;
        private DigitalDataLinkVisual _previewFiber;
        private bool _showingHoverPrompt;

        public bool IsPullingFiber
        {
            get { return _hasStartNode; }
        }

        private void Awake()
        {
            Instance = this;
        }

        private void OnDestroy()
        {
            ResetSession();
            if (Instance == this)
            {
                Instance = null;
            }
        }

        public void ResetSession()
        {
            CancelSelection();
            _showingHoverPrompt = false;
            if (_previewFiber != null)
            {
                Destroy(_previewFiber.gameObject);
                _previewFiber = null;
            }
        }

        private void EnsurePreviewFiber()
        {
            if (_previewFiber == null)
            {
                _previewFiber = DigitalDataLinkVisual.CreatePreview(null);
            }
        }

        public void CancelSelection()
        {
            _hasStartNode = false;
            _startNode = null;
            if (_previewFiber != null)
            {
                _previewFiber.gameObject.SetActive(false);
            }
        }

        private void Update()
        {
            if (RaftGameFacade.InMenuScene)
            {
                if (_hasStartNode)
                {
                    CancelSelection();
                }
                return;
            }

            DigitalStorageNetworkManager.TickClient(Time.deltaTime);

            Network_Player player = RaftGameFacade.LocalPlayer;
            if (player == null || !player.IsLocalPlayer)
            {
                return;
            }

            if (RaftGameFacade.IsAnyMenuOpen
                || (IndustrialRaft.UI.DigitalStorageTerminalUI.Instance != null && IndustrialRaft.UI.DigitalStorageTerminalUI.Instance.IsOpen))
            {
                if (_previewFiber != null && _previewFiber.gameObject.activeSelf)
                {
                    _previewFiber.gameObject.SetActive(false);
                }
                return;
            }

            ItemInstance selectedItem = player.Inventory != null ? player.Inventory.GetSelectedHotbarItem() : null;
            bool holdingFiber = selectedItem != null && selectedItem.UniqueIndex == PluginInfo.ItemIndexDigitalFiberConnector;
            if (!holdingFiber)
            {
                if (_hasStartNode)
                {
                    CancelSelection();
                }
                ClearHoverPrompt(player);
                return;
            }

            if (_hasStartNode && !DigitalStorageNetworkManager.IsNodeAlive(_startNode))
            {
                CancelSelection();
            }

            IMeNetworkNode aimed;
            bool hasAimed = TryRaycastMeNode(player, out aimed);

            if (RaftGameFacade.IsButtonDown("RMB"))
            {
                if (_hasStartNode)
                {
                    CancelSelection();
                }
                else if (hasAimed && DigitalStorageNetworkManager.HasAnyFiberLink(aimed))
                {
                    int removedCount = 0;
                    List<MeFiberLink> snapshot = DigitalStorageNetworkManager.GetFiberLinksSnapshot();
                    for (int i = 0; i < snapshot.Count; i++)
                    {
                        MeFiberLink lnk = snapshot[i];
                        if (lnk != null && (ReferenceEquals(lnk.NodeA, aimed) || ReferenceEquals(lnk.NodeB, aimed)))
                        {
                            removedCount++;
                        }
                    }
                    IndustrialNetworkSync.RequestDisconnectMeFiberLinks(aimed);
                    RuntimeServices.Audio.PlayOneShot3D("cable_plug_disconnect.wav", aimed.GetMeCableBaseWorldPosition(), 0.78f, 1.5f, 12f, 0.04f);
                    RaftGameFacade.ShowToast(LocalizationStore.T("me.toast.fiber_disconnected", removedCount > 0 ? removedCount : 1), 2, player);
                }
            }

            if (RaftGameFacade.IsButtonDown("LMB"))
            {
                if (_hasStartNode)
                {
                    if (hasAimed)
                    {
                        string msg;
                        IndustrialNetworkSync.RequestConnectMeFiberLink(_startNode, aimed, out msg);
                        if (!string.IsNullOrEmpty(msg))
                        {
                            RaftGameFacade.ShowToast(msg, 2, player);
                        }
                        if (DigitalStorageNetworkManager.AreNodesOnSameShip(_startNode, aimed)
                            && !ReferenceEquals(_startNode, aimed)
                            && Vector3.Distance(_startNode.GetMeCableBaseWorldPosition(), aimed.GetMeCableBaseWorldPosition()) <= DigitalStorageNetworkManager.MaxFiberLength)
                        {
                            RuntimeServices.Audio.PlayOneShot3D("radar_btn_click.wav", aimed.GetMeCableBaseWorldPosition(), 0.75f, 1.5f, 10f, 0.03f);
                            CancelSelection();
                        }
                    }
                }
                else if (hasAimed)
                {
                    _startNode = aimed;
                    _hasStartNode = true;
                    EnsurePreviewFiber();
                    RuntimeServices.Audio.PlayOneShot3D("radar_btn_click.wav", aimed.GetMeCableBaseWorldPosition(), 0.65f, 1.5f, 10f, 0.03f);
                }
            }

            if (_hasStartNode && DigitalStorageNetworkManager.IsNodeAlive(_startNode))
            {
                EnsurePreviewFiber();
                Camera cam = player.Camera != null ? player.Camera : Helper.MainCamera;
                Vector3 fallbackPt = cam != null
                    ? cam.transform.position + cam.transform.forward * 2.4f
                    : _startNode.GetMeCableBaseWorldPosition();

                bool validTarget = hasAimed
                    && !ReferenceEquals(aimed, _startNode)
                    && DigitalStorageNetworkManager.AreNodesOnSameShip(_startNode, aimed)
                    && Vector3.Distance(_startNode.GetMeCableBaseWorldPosition(), aimed.GetMeCableBaseWorldPosition()) <= DigitalStorageNetworkManager.MaxFiberLength;

                _previewFiber.UpdatePreview(_startNode, hasAimed ? aimed : null, fallbackPt, validTarget);
            }

            UpdateHudPrompt(player, hasAimed, aimed);
        }

        private void UpdateHudPrompt(Network_Player player, bool hasAimed, IMeNetworkNode aimed)
        {
            if (_hasStartNode)
            {
                string prompt = (hasAimed && !ReferenceEquals(aimed, _startNode))
                    ? LocalizationStore.T("hud.tool.me_fiber.connect")
                    : LocalizationStore.T("hud.tool.me_fiber.cancel");
                RaftGameFacade.ShowInteractPrompt(prompt, player);
                _showingHoverPrompt = true;
                return;
            }

            if (hasAimed)
            {
                string prompt = DigitalStorageNetworkManager.HasAnyFiberLink(aimed)
                    ? LocalizationStore.T("hud.tool.me_fiber.disconnect")
                    : LocalizationStore.T("hud.tool.me_fiber.select");
                RaftGameFacade.ShowInteractPrompt(prompt, player);
                _showingHoverPrompt = true;
                return;
            }

            ClearHoverPrompt(player);
        }

        private void ClearHoverPrompt(Network_Player player)
        {
            if (_showingHoverPrompt)
            {
                _showingHoverPrompt = false;
                if (player != null)
                {
                    RaftGameFacade.HideHud(player);
                }
            }
        }

        private static bool TryRaycastMeNode(Network_Player player, out IMeNetworkNode node)
        {
            node = null;
            Camera cam = player != null && player.Camera != null ? player.Camera : Helper.MainCamera;
            if (cam == null)
            {
                return false;
            }

            int mask = Physics.DefaultRaycastLayers;
            int playerLayer = LayerMask.NameToLayer("Player");
            if (playerLayer >= 0)
            {
                mask &= ~(1 << playerLayer);
            }
            int rayInteractLayer = LayerMask.NameToLayer("RaycastInteractable");
            if (rayInteractLayer >= 0)
            {
                mask |= (1 << rayInteractLayer);
            }

            Ray ray = cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            RaycastHit[] hits = Physics.RaycastAll(ray, 5.5f, mask, QueryTriggerInteraction.Collide);
            if (hits == null || hits.Length == 0)
            {
                return false;
            }

            float bestDist = float.MaxValue;
            IMeNetworkNode bestNode = null;
            for (int i = 0; i < hits.Length; i++)
            {
                Collider col = hits[i].collider;
                if (col == null)
                {
                    continue;
                }
                IMeNetworkNode candidate = col.GetComponentInParent<IMeNetworkNode>();
                if (DigitalStorageNetworkManager.IsNodeAlive(candidate) && hits[i].distance < bestDist)
                {
                    bestDist = hits[i].distance;
                    bestNode = candidate;
                }
            }

            node = bestNode;
            return bestNode != null;
        }
    }
}
