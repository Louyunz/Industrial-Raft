using System.Collections.Generic;
using IndustrialRaft.Systems;
using UnityEngine;

namespace IndustrialRaft.Systems.DigitalStorage
{
    /// <summary>
    /// Common runtime contract implemented by all modular ME devices and data cables
    /// (MEDRV, MEBUS, METRM, MEWAP, MECBL).
    /// </summary>
    public interface IMeNetworkNode
    {
        MeNodeKind MeKind { get; }
        bool IsMeNodePlaced { get; }
        bool IsMeNodeEnabled { get; }
        bool IsWallMountedMeCable { get; }
        Transform MeNodeTransform { get; }
        uint MeBlockObjectIndex { get; }
        int ShipId { get; }
        float SelfPowerDemandW { get; }
        bool CanActAsPowerFeed { get; }
        PowerEndpoint MePowerEndpoint { get; }
        bool LocalGridHasPower { get; }
        bool LocalGridIsTripped { get; }
        int MeNetworkId { get; }
        bool HasMePower { get; }
        bool IsMeTripped { get; }
        bool IsMeOnline { get; }
        float MeNetworkTotalPowerW { get; }

        void SetAssignedGridDemandW(float watts);
        void SetMeNetworkState(int networkId, bool hasMePower, bool isMeTripped, float totalDemandW);
        void GetMeFiberAnchorWorldPosition(Vector3 towardWorldPoint, out Vector3 anchorWorldPos);
        Vector3 GetMeCableBaseWorldPosition();
    }

    public interface IMeDataCableNode : IMeNetworkNode
    {
        Vector3 GetCableCenterWorldPosition();
        void ApplyNeighborTopology(List<CableArmTarget> neighborTargets, bool hasMachineDirectlyAbove);
    }
}
