using System;
using System.Collections.Generic;
using IndustrialRaft.Compat;
using IndustrialRaft.Core;
using IndustrialRaft.Systems;
using IndustrialRaft.Systems.Config;
using IndustrialRaft.Systems.DigitalStorage;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Machines.DigitalStorage
{
    /// <summary>
    /// Digital Storage Drive (29059, MEDRV):
    /// Pure 6-bay disk storage rack. All terminal UI, hopper IO, and wireless AP duties
    /// are decoupled into METRM, MEBUS, and MEWAP over the ME data network.
    /// </summary>
    public sealed class DigitalStorageDriveNode : MonoBehaviour,
        IStatefulMachine, IPowerConsumerNode, IMeNetworkNode, IWrenchInteractable, IMachineDisplayName
    {
        public const string TypeId = "MEDRV";

        private readonly DigitalStorageDriveLogic _logic = new DigitalStorageDriveLogic();
        private Block _cachedBlock;

        private bool _isPlaced;
        private bool _localGridHasPower;
        private bool _localGridIsTripped;
        private float _assignedGridDemandW;

        private int _meNetworkId = -1;
        private bool _hasMePower;
        private bool _isMeTripped;
        private float _meNetworkTotalPowerW;

        private bool _stateDirty;
        private float _syncCooldown;
        private float _lastReportedSelfDemandW = -1f;

        public event Action OnVisualStateChanged;

        public string MachineTypeId { get { return TypeId; } }
        public string MachineDisplayName { get { return LocalizationStore.T("item.digital_storage_drive.name"); } }
        public Transform MachineTransform { get { return transform; } }
        public bool IsPlaced { get { return _isPlaced; } }

        public DigitalStorageDriveLogic Logic { get { return _logic; } }
        public PowerEndpoint PowerEndpoint { get { return PowerEndpoint.FromNode(this); } }
        public int ShipId { get { return ShipContextCompat.GetShipId(transform); } }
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
                if (!_isPlaced)
                {
                    return 0f;
                }
                DigitalStorageConfig cfg = GameConfigStore.GetDigitalStorageConfig();
                float baseW = cfg != null ? cfg.DriveBasePowerW : 40f;
                float perDiskW = cfg != null ? cfg.DrivePerDiskPowerW : 10f;
                return _logic.ComputePowerDemandW(baseW, perDiskW);
            }
        }

        public float CurrentPowerDemandW { get { return SelfPowerDemandW; } }

        // IMeNetworkNode
        public MeNodeKind MeKind { get { return MeNodeKind.Drive; } }
        public bool IsMeNodePlaced { get { return _isPlaced; } }
        public bool IsMeNodeEnabled { get { return _logic.IsEnabled; } }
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
        public bool IsMeOnline { get { return _isPlaced && _logic.IsEnabled && _hasMePower && !_isMeTripped; } }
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
            anchorWorldPos = transform.TransformPoint(new Vector3(0f, 1.88f, -0.10f));
        }

        public Vector3 GetMeCableBaseWorldPosition()
        {
            return transform.TransformPoint(new Vector3(0f, PowerNodeGeometry.CableCenterHeight, 0f));
        }

        // IPowerConsumerNode
        public PowerEndpointKind PowerKind { get { return PowerEndpointKind.DigitalStorageDrive; } }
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
            return transform.TransformPoint(new Vector3(0f, PowerNodeGeometry.CableCenterHeight, -0.48f));
        }

        public void GetPowerTerminalPositions(
            Vector3 towardWorldPoint,
            out Vector3 posRed,
            out Vector3 posBlue,
            out Vector3 posJunction,
            out Vector3 exitDir)
        {
            Transform t = transform;
            posRed = t.TransformPoint(new Vector3(-0.08f, 0.28f, -0.48f));
            posBlue = t.TransformPoint(new Vector3(0.08f, 0.28f, -0.48f));
            posJunction = t.TransformPoint(new Vector3(0f, 0.22f, -0.58f));
            exitDir = (-t.forward - t.up * 0.16f).normalized;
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

        public int GetBayDiskTier(int bayIndex)
        {
            StorageDiskData disk = _logic.GetBayDisk(bayIndex);
            return disk != null ? disk.Tier : 0;
        }

        public float GetBayFillRatio(int bayIndex)
        {
            StorageDiskData disk = _logic.GetBayDisk(bayIndex);
            return disk != null ? disk.FillRatio : 0f;
        }

        public void MarkDirtyAndScheduleSync(bool immediate)
        {
            RaiseVisualStateChanged();
            if (!RaftGameFacade.IsHost)
            {
                return;
            }
            if (immediate)
            {
                _stateDirty = false;
                _syncCooldown = 0f;
                IndustrialNetworkSync.BroadcastMachineState(this);
                return;
            }
            _stateDirty = true;
            if (_syncCooldown <= 0f)
            {
                DigitalStorageConfig cfg = GameConfigStore.GetDigitalStorageConfig();
                _syncCooldown = (cfg != null && cfg.StateBroadcastThrottleSeconds > 0.05f)
                    ? cfg.StateBroadcastThrottleSeconds
                    : 0.5f;
            }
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

            // Track ONLY SelfPowerDemandW (never _assignedGridDemandW) to prevent feedback loops.
            float curSelfDemand = SelfPowerDemandW;
            if (Mathf.Abs(curSelfDemand - _lastReportedSelfDemandW) > 0.01f)
            {
                _lastReportedSelfDemandW = curSelfDemand;
                PowerGridManager.RecalculatePowerGrid(0f);
            }

            if (_stateDirty && RaftGameFacade.IsHost)
            {
                _syncCooldown -= Time.deltaTime;
                if (_syncCooldown <= 0f)
                {
                    _stateDirty = false;
                    _syncCooldown = 0f;
                    IndustrialNetworkSync.BroadcastMachineState(this);
                }
            }
        }

        private void OnDestroy()
        {
            if (_isPlaced
                && RaftGameFacade.IsHost
                && !RaftGameFacade.IsGameLoading
                && !RaftGameFacade.InMenuScene)
            {
                Network_Player localPlayer = RaftGameFacade.LocalPlayer;
                if (localPlayer != null && localPlayer.Inventory != null)
                {
                    for (int i = 0; i < DigitalStorageDriveLogic.BayCount; i++)
                    {
                        StorageDiskData disk = _logic.GetBayDisk(i);
                        if (disk == null)
                        {
                            continue;
                        }
                        string payload = StorageDiskCodec.Serialize(disk);
                        DigitalStorageNetworkManager.GiveDiskItemToPlayer(localPlayer.Inventory, disk.Tier, payload);
                    }
                }
            }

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
            _logic.WriteStateDict(data);
        }

        public void ApplyState(Dictionary<string, string> data)
        {
            DigitalStorageConfig cfg = GameConfigStore.GetDigitalStorageConfig();
            _logic.ReadStateDict(data, cfg);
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
                _logic.IsEnabled = !_logic.IsEnabled;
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
