using System;
using System.Collections.Generic;
using IndustrialRaft.Compat;
using IndustrialRaft.Systems;
using IndustrialRaft.Systems.Config;
using IndustrialRaft.Systems.DigitalStorage;
using IndustrialRaft.Systems.Logistics;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Machines.DigitalStorage
{
    /// <summary>
    /// Digital Storage Bus (29060, MEBUS):
    /// Pure 4-side Industrial Hopper IO hub connected to the ME data network.
    /// Terminal UI and wireless AP duties are decoupled into METRM and MEWAP.
    /// </summary>
    public sealed class DigitalStorageBusNode : MonoBehaviour,
        IStatefulMachine, IPowerConsumerNode, IMeNetworkNode, IHopperStorageHost, IWrenchInteractable, IMachineDisplayName
    {
        public const string TypeId = "MEBUS";

        private DigitalStoragePortAdapter _hopperAdapter;
        private Block _cachedBlock;

        private bool _isPlaced;
        private bool _isEnabled = true;
        private bool _localGridHasPower;
        private bool _localGridIsTripped;
        private float _assignedGridDemandW;

        private int _meNetworkId = -1;
        private bool _hasMePower;
        private bool _isMeTripped;
        private float _meNetworkTotalPowerW;

        private float _lastReportedSelfDemandW = -1f;

        public event Action OnVisualStateChanged;

        public string MachineTypeId { get { return TypeId; } }
        public string MachineDisplayName { get { return LocalizationStore.T("item.digital_storage_bus.name"); } }
        public Transform MachineTransform { get { return transform; } }
        public bool IsPlaced { get { return _isPlaced; } }

        public PowerEndpoint PowerEndpoint { get { return PowerEndpoint.FromNode(this); } }
        public int ShipId { get { return ShipContextCompat.GetShipId(transform); } }
        public bool IsEnabled { get { return _isEnabled; } }
        public bool HasPower { get { return _hasMePower; } }
        public bool IsTripped { get { return _isMeTripped; } }
        public bool IsOnline { get { return IsMeOnline; } }

        public uint ObjectIndex
        {
            get
            {
                if (_cachedBlock == null)
                {
                    _cachedBlock = GetComponent<Block>();
                }
                return _cachedBlock != null ? _cachedBlock.ObjectIndex : 0u;
            }
        }

        public float SelfPowerDemandW
        {
            get
            {
                if (!_isPlaced || !_isEnabled)
                {
                    return 0f;
                }
                DigitalStorageConfig cfg = GameConfigStore.GetDigitalStorageConfig();
                return (cfg != null && cfg.BusBasePowerW > 0f) ? cfg.BusBasePowerW : 25f;
            }
        }

        // IMeNetworkNode
        public MeNodeKind MeKind { get { return MeNodeKind.Bus; } }
        public bool IsMeNodePlaced { get { return _isPlaced; } }
        public bool IsMeNodeEnabled { get { return _isEnabled; } }
        public bool IsWallMountedMeCable { get { return false; } }
        public Transform MeNodeTransform { get { return transform; } }
        public uint MeBlockObjectIndex { get { return ObjectIndex; } }
        public bool CanActAsPowerFeed { get { return true; } }
        public PowerEndpoint MePowerEndpoint { get { return PowerEndpoint; } }
        public bool LocalGridHasPower { get { return _localGridHasPower; } }
        public bool LocalGridIsTripped { get { return _localGridIsTripped; } }
        public int MeNetworkId { get { return _meNetworkId; } }
        public bool HasMePower { get { return _hasMePower; } }
        public bool IsMeTripped { get { return _isMeTripped; } }
        public bool IsMeOnline { get { return _isPlaced && _isEnabled && _hasMePower && !_isMeTripped; } }
        public float MeNetworkTotalPowerW { get { return _meNetworkTotalPowerW; } }

        public void SetAssignedGridDemandW(float watts)
        {
            _assignedGridDemandW = watts > 0f ? watts : 0f;
        }

        public void SetMeNetworkState(int networkId, bool hasMePower, bool isMeTripped, float totalDemandW)
        {
            bool changed = _meNetworkId != networkId
                || _hasMePower != hasMePower
                || _isMeTripped != isMeTripped
                || Mathf.Abs(_meNetworkTotalPowerW - totalDemandW) > 0.01f;
            _meNetworkId = networkId;
            _hasMePower = hasMePower;
            _isMeTripped = isMeTripped;
            _meNetworkTotalPowerW = totalDemandW;
            if (changed)
            {
                RaiseVisualStateChanged();
                DigitalStorageNetworkManager.NotifyNetworkStateChanged();
            }
        }

        public void GetMeFiberAnchorWorldPosition(Vector3 towardWorldPoint, out Vector3 anchorWorldPos)
        {
            anchorWorldPos = transform.TransformPoint(new Vector3(0f, 1.06f, 0f));
        }

        public Vector3 GetMeCableBaseWorldPosition()
        {
            return transform.TransformPoint(new Vector3(0f, PowerNodeGeometry.CableCenterHeight, 0f));
        }

        // IPowerConsumerNode
        public PowerEndpointKind PowerKind { get { return PowerEndpointKind.DigitalStorageBus; } }
        public bool IsPowerNodePlaced { get { return _isPlaced; } }
        public Transform PowerNodeTransform { get { return transform; } }
        public bool CanResetPowerBreaker { get { return false; } }
        public bool HasDualPowerLeads { get { return true; } }
        public float CurrentPowerGridDemandW { get { return _assignedGridDemandW; } }

        public void SetGridPowerState(bool powered, bool tripped)
        {
            _localGridHasPower = powered;
            _localGridIsTripped = tripped;
        }

        public Vector3 GetPowerWorldCenter()
        {
            return GetPowerCableBaseWorldPosition();
        }

        public Vector3 GetPowerCableBaseWorldPosition()
        {
            return transform.TransformPoint(new Vector3(0f, PowerNodeGeometry.CableCenterHeight, -0.49f));
        }

        public void GetPowerTerminalPositions(
            Vector3 towardWorldPoint,
            out Vector3 posRed,
            out Vector3 posBlue,
            out Vector3 posJunction,
            out Vector3 exitDir)
        {
            Transform t = transform;
            posRed = t.TransformPoint(new Vector3(-0.08f, 0.24f, -0.49f));
            posBlue = t.TransformPoint(new Vector3(0.08f, 0.24f, -0.49f));
            posJunction = t.TransformPoint(new Vector3(0f, 0.18f, -0.58f));
            exitDir = (-t.forward - t.up * 0.18f).normalized;
        }

        // IHopperStorageHost
        public Transform HostTransform { get { return transform; } }
        public bool IsHopperHostActive { get { return _isPlaced; } }

        public IItemPortHandler GetHopperStorageAdapter()
        {
            if (_hopperAdapter == null)
            {
                _hopperAdapter = new DigitalStoragePortAdapter(this);
            }
            return _hopperAdapter;
        }

        // IWrenchInteractable
        public bool IsWrenchTargetActive { get { return _isPlaced; } }

        public bool HandleWrenchLeftClick(out string toastMessage)
        {
            toastMessage = null;
            string fb;
            IndustrialNetworkSync.RequestMachineCommand(this, "toggle_enabled", null, out fb);
            return true;
        }

        private void Start()
        {
            Block blk = GetComponent<Block>();
            if (!_isPlaced && blk != null && blk.hasBeenPlaced)
            {
                ActivateMachine();
            }
        }

        public void OnBlockPlaced()
        {
            ActivateMachine();
        }

        public void OnBlockPlacedInterface()
        {
            ActivateMachine();
        }

        private void ActivateMachine()
        {
            if (_isPlaced)
            {
                return;
            }
            _isPlaced = true;
            _cachedBlock = GetComponent<Block>();
            _hopperAdapter = new DigitalStoragePortAdapter(this);

            StorageHopperMountHelper.EnsureMountQuadsForHost(
                transform,
                new Bounds(new Vector3(0f, 0.62f, 0f), new Vector3(0.98f, 0.96f, 0.98f)),
                true);

            MachineStateRegistry.Register(this);
            PowerGridManager.RegisterNode(this);
            DigitalStorageNetworkManager.RegisterNode(this);
            _lastReportedSelfDemandW = SelfPowerDemandW;
            RaiseVisualStateChanged();
        }

        private void Update()
        {
            if (!_isPlaced)
            {
                return;
            }

            float curSelfDemand = SelfPowerDemandW;
            if (Mathf.Abs(curSelfDemand - _lastReportedSelfDemandW) > 0.01f)
            {
                _lastReportedSelfDemandW = curSelfDemand;
                PowerGridManager.RecalculatePowerGrid(0f);
            }
        }

        private void OnDestroy()
        {
            if (_isPlaced)
            {
                _isPlaced = false;
                DigitalStorageNetworkManager.UnregisterNode(this);
                MachineStateRegistry.Unregister(this);
                PowerGridManager.UnregisterNode(this);
            }
        }

        // IStatefulMachine
        public void WriteState(Dictionary<string, string> data)
        {
            data["en"] = StateCodec.FormatBool(_isEnabled);
        }

        public void ApplyState(Dictionary<string, string> data)
        {
            _isEnabled = StateCodec.GetBool(data, "en", _isEnabled);
            _lastReportedSelfDemandW = SelfPowerDemandW;
            if (!RaftGameFacade.IsGameLoading)
            {
                PowerGridManager.RecalculatePowerGrid(0f);
            }
            RaiseVisualStateChanged();
            DigitalStorageNetworkManager.NotifyNetworkStateChanged();
        }

        public bool ExecuteHostCommand(string command, Dictionary<string, string> args, out string feedback)
        {
            feedback = string.Empty;
            if (command == "toggle_enabled")
            {
                _isEnabled = !_isEnabled;
                _lastReportedSelfDemandW = SelfPowerDemandW;
                PowerGridManager.RecalculatePowerGrid(0f);
                RaiseVisualStateChanged();
                DigitalStorageNetworkManager.NotifyNetworkStateChanged();
                return true;
            }
            return false;
        }

        private void RaiseVisualStateChanged()
        {
            Action handler = OnVisualStateChanged;
            if (handler != null)
            {
                handler();
            }
        }
    }
}
