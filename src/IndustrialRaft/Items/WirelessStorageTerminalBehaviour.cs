using System.Collections.Generic;
using IndustrialRaft.Compat;
using IndustrialRaft.Systems.DigitalStorage;
using IndustrialRaft.UI;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Items
{
    /// <summary>
    /// Wireless Storage Terminal handheld behaviour (client-only):
    /// connects exclusively via powered Wireless Access Points (MEWAP) on the player's ShipId.
    /// </summary>
    public sealed class WirelessStorageTerminalBehaviour : MonoBehaviour
    {
        private const float StatusCheckInterval = 0.4f;

        public List<Renderer> handScreenRenderers = new List<Renderer>();
        public List<Renderer> handLedRenderers = new List<Renderer>();

        private Network_Player _playerNetwork;
        private bool _isSelected;
        private float _checkTimer;
        private Material _screenMat;
        private Material _ledMat;

        private void Awake()
        {
            _playerNetwork = GetComponentInParent<Network_Player>();
            EnsureMaterials();
        }

        private void OnDestroy()
        {
            if (_screenMat != null) Destroy(_screenMat);
            if (_ledMat != null) Destroy(_ledMat);
        }

        public void OnSelect()
        {
            if (_playerNetwork == null)
            {
                _playerNetwork = GetComponentInParent<Network_Player>();
            }
            _isSelected = true;
            _checkTimer = 0f;
            EnsureMaterials();
            ApplySharedMaterials();
            UpdateSignalIndicator();
        }

        public void OnDeSelect()
        {
            _isSelected = false;
        }

        public void OnUse()
        {
            TryOpenTerminal();
        }

        private void Update()
        {
            if (!_isSelected)
            {
                return;
            }
            if (_playerNetwork == null)
            {
                _playerNetwork = GetComponentInParent<Network_Player>();
            }
            if (_playerNetwork == null || !_playerNetwork.IsLocalPlayer)
            {
                return;
            }

            if (RaftGameFacade.InMenuScene || RaftGameFacade.IsAnyMenuOpen)
            {
                return;
            }
            if (DigitalStorageTerminalUI.Instance != null && DigitalStorageTerminalUI.Instance.IsOpen)
            {
                return;
            }

            _checkTimer -= Time.unscaledDeltaTime;
            if (_checkTimer <= 0f)
            {
                _checkTimer = StatusCheckInterval;
                UpdateSignalIndicator();
            }

            if (RaftGameFacade.IsButtonDown("RMB"))
            {
                TryOpenTerminal();
            }
        }

        private void TryOpenTerminal()
        {
            if (_playerNetwork == null)
            {
                _playerNetwork = GetComponentInParent<Network_Player>();
            }
            if (_playerNetwork == null || !_playerNetwork.IsLocalPlayer)
            {
                return;
            }
            if (RaftGameFacade.InMenuScene || RaftGameFacade.IsAnyMenuOpen)
            {
                return;
            }
            if (DigitalStorageTerminalUI.Instance != null && DigitalStorageTerminalUI.Instance.IsOpen)
            {
                return;
            }

            IMeNetworkNode ap;
            float distM;
            float maxRangeM;
            string failKey;
            if (DigitalStorageNetworkManager.FindBestAccessibleWirelessAp(
                _playerNetwork.transform.position,
                out ap,
                out distM,
                out maxRangeM,
                out failKey))
            {
                if (DigitalStorageTerminalUI.Instance != null)
                {
                    DigitalStorageTerminalUI.Instance.Open(ap, true);
                }
            }
            else
            {
                string msgKey = string.IsNullOrEmpty(failKey) ? "me.toast.no_wireless_ap" : failKey;
                RaftGameFacade.ShowToast(LocalizationStore.Get(msgKey, msgKey), 2, _playerNetwork);
            }
        }

        private void UpdateSignalIndicator()
        {
            if (_playerNetwork == null || !_playerNetwork.IsLocalPlayer)
            {
                return;
            }

            IMeNetworkNode ap;
            float distM;
            float maxRangeM;
            string failKey;
            bool inRange = DigitalStorageNetworkManager.FindBestAccessibleWirelessAp(
                _playerNetwork.transform.position,
                out ap,
                out distM,
                out maxRangeM,
                out failKey);

            if (inRange)
            {
                SetMatColor(_screenMat, new Color(0.10f, 0.72f, 0.88f, 1f), new Color(0.12f, 0.86f, 1.00f, 1f) * 1.15f);
                SetMatColor(_ledMat, new Color(0.18f, 0.96f, 0.62f, 1f), new Color(0.18f, 0.96f, 0.62f, 1f) * 1.5f);
            }
            else if (failKey == "me.toast.no_power" || failKey == "me.toast.offline")
            {
                SetMatColor(_screenMat, new Color(0.46f, 0.30f, 0.08f, 1f), new Color(0.86f, 0.54f, 0.10f, 1f) * 0.75f);
                SetMatColor(_ledMat, new Color(0.96f, 0.66f, 0.14f, 1f), new Color(0.96f, 0.66f, 0.14f, 1f) * 1.1f);
            }
            else
            {
                SetMatColor(_screenMat, new Color(0.28f, 0.08f, 0.08f, 1f), new Color(0.64f, 0.14f, 0.12f, 1f) * 0.55f);
                SetMatColor(_ledMat, new Color(0.92f, 0.22f, 0.18f, 1f), new Color(0.92f, 0.22f, 0.18f, 1f) * 1.1f);
            }
        }

        private void EnsureMaterials()
        {
            if (_screenMat == null)
            {
                _screenMat = ProceduralAssetFactory.CreateSolidMaterial(
                    "IR_WirelessTerm_ScreenDyn",
                    new Color(0.10f, 0.72f, 0.88f, 1f),
                    0.08f,
                    0.78f,
                    new Color(0.08f, 0.58f, 0.74f, 1f));
            }
            if (_ledMat == null)
            {
                _ledMat = ProceduralAssetFactory.CreateSolidMaterial(
                    "IR_WirelessTerm_LedDyn",
                    new Color(0.18f, 0.96f, 0.62f, 1f),
                    0.08f,
                    0.85f,
                    new Color(0.14f, 0.82f, 0.52f, 1f));
            }
        }

        private void ApplySharedMaterials()
        {
            for (int i = 0; i < handScreenRenderers.Count; i++)
            {
                if (handScreenRenderers[i] != null && _screenMat != null)
                {
                    handScreenRenderers[i].sharedMaterial = _screenMat;
                }
            }
            for (int i = 0; i < handLedRenderers.Count; i++)
            {
                if (handLedRenderers[i] != null && _ledMat != null)
                {
                    handLedRenderers[i].sharedMaterial = _ledMat;
                }
            }
        }

        private static void SetMatColor(Material mat, Color baseCol, Color emitCol)
        {
            if (mat == null)
            {
                return;
            }
            mat.color = baseCol;
            if (mat.HasProperty("_EmissionColor"))
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", emitCol);
            }
        }
    }
}
