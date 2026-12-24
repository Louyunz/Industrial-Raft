using System.Collections.Generic;
using UnityEngine;

namespace IndustrialRaft.Systems
{
    public enum CablePowerState
    {
        Unpowered = 0,
        Powered = 1,
        HighLoad = 2,
        Tripped = 3
    }

    public struct CableArmTarget
    {
        public Vector3 WorldPosition;
        public bool FullLength;

        public CableArmTarget(Vector3 worldPosition, bool fullLength)
        {
            WorldPosition = worldPosition;
            FullLength = fullLength;
        }
    }

    public static class PowerNodeGeometry
    {
        public const float CableCenterHeight = 0.017f;

        public static Vector3 GetDefaultCableBasePosition(Transform t)
        {
            return t != null ? (t.position + t.up * CableCenterHeight) : Vector3.zero;
        }
    }

    /// <summary>
    /// 通用工业电网节点契约：
    /// 所有接入工业电网的自定义设备与电缆节点均实现此接口（及其子接口），
    /// 彻底解除 PowerEndpoint / PowerGridManager / PowerGridPersistence / WireConnectionController 对具体机器类的 O(N) 硬编码耦合。
    /// </summary>
    public interface IPowerGridNode
    {
        PowerEndpointKind PowerKind { get; }
        bool IsPowerNodePlaced { get; }
        Transform PowerNodeTransform { get; }
        bool CanResetPowerBreaker { get; }
        bool HasDualPowerLeads { get; }

        Vector3 GetPowerWorldCenter();
        Vector3 GetPowerCableBaseWorldPosition();
        void GetPowerTerminalPositions(
            Vector3 towardWorldPoint,
            out Vector3 posRed,
            out Vector3 posBlue,
            out Vector3 posJunction,
            out Vector3 exitDir);
    }

    public interface IPowerCableNode : IPowerGridNode
    {
        Vector3 GetCableCenterWorldPosition();
        void ApplyNeighborTopology(List<CableArmTarget> neighborTargets, bool hasExternalConnector);
        void SetGridVisualState(CablePowerState state);
    }

    public interface IPowerGeneratorNode : IPowerGridNode
    {
        float GetGeneratorOutputW(out float ratedMaxW);
        void SetGridLoadTelemetry(bool connected, float assignedOutputW, float loadRatio, bool tripped);
    }

    public interface IPowerStorageNode : IPowerGridNode
    {
        float StoredWh { get; }
        float CapacityWh { get; }
        float SelfDischargeW { get; }
        float GetAvailableDischargeW();
        float GetRequestedChargeW();
        void SetTelemetry(bool connected, bool tripped, float chargeW, float dischargeW, float selfDischargeW);
        void ApplyEnergyStep(float chargeW, float dischargeW, float dt);
    }

    public interface IPowerConsumerNode : IPowerGridNode
    {
        float CurrentPowerGridDemandW { get; }
        void SetGridPowerState(bool powered, bool tripped);
    }
}
