using System;
using UnityEngine;

namespace IndustrialRaft.Systems
{
    public enum PowerEndpointKind
    {
        None = 0,
        Battery = 1,
        PrototypeGenerator = 2,
        DeckCable = 3,
        BatteryBank = 4,
        IndustrialLamp = 5,
        ElectricEngine = 6,
        ToolChargingStation = 7,
        Processor = 8,
        PhasedArrayRadar = 9,
        CationCannon = 10,
        RadarTerminal = 11,
        SmallSprinkler = 12,
        InductionCooker = 13,
        CapacitorBank = 14,
        EjectionSeat = 15,
        GeneEditor = 16,
        Supercomputer = 17,
        IndustrialWindTurbine = 18,
        SolarPanel = 19,
        BiofuelTurbine = 20,
        IndustrialDesalinator = 21,
        TrashCompactor = 22,
        DroneTradingStation = 23,
        AutoAssembler = 24,
        NetExtractor = 25,
        FarmBotStation = 26,
        ShallowMiningPlatform = 27,
        DeepMiningPlatform = 28,
        BiofuelFactory = 29,
        DigitalStorageDrive = 30,
        DigitalStorageBus = 31,
        DigitalStorageTerminal = 32,
        DigitalStorageWirelessAp = 33
    }

    public class PowerGridNetworkState
    {
        public float GenerationW;
        public float DemandW;
        public float ConsumedW;
        public float LoadRatio;
        public float SupplyCapacityRatio;
        public bool IsPowered;
        public bool IsTripped;
        public bool HasAnyGenerator;
        public int ActiveGeneratorCount;
        public int ActiveConsumerCount;
        public int TotalConsumerCount;
        public float TotalStoredWh;
        public float TotalCapacityWh;
        public float StorageChargeW;
        public float StorageDischargeW;

        public bool IsBatteryDischarging
        {
            get { return !IsTripped && StorageDischargeW > 0.5f; }
        }

        public bool HasGeneration
        {
            get { return GenerationW > PowerBalanceSolver.EpsilonW; }
        }
    }

    public struct PowerEndpoint : IEquatable<PowerEndpoint>
    {
        public PowerEndpointKind Kind;
        public Battery Battery;
        public IPowerGridNode Node;

        internal static bool IsNodeAlive(IPowerGridNode node)
        {
            if (ReferenceEquals(node, null))
            {
                return false;
            }
            if (node is UnityEngine.Object)
            {
                return ((UnityEngine.Object)node) != null;
            }
            return true;
        }

        public bool IsValid
        {
            get
            {
                if (Kind == PowerEndpointKind.Battery)
                {
                    return Battery != null;
                }
                return Kind != PowerEndpointKind.None && IsNodeAlive(Node);
            }
        }

        public bool CanResetBreaker
        {
            get
            {
                if (Kind == PowerEndpointKind.Battery)
                {
                    return IsWindTurbineSlot() || IsBatteryChargerSlot();
                }
                return IsNodeAlive(Node) && Node.CanResetPowerBreaker;
            }
        }

        public bool HasDualLeads
        {
            get
            {
                if (Kind == PowerEndpointKind.Battery)
                {
                    return true;
                }
                return IsNodeAlive(Node) && Node.HasDualPowerLeads;
            }
        }

        public static PowerEndpoint FromBattery(Battery bat)
        {
            return new PowerEndpoint
            {
                Kind = PowerEndpointKind.Battery,
                Battery = bat
            };
        }

        public static PowerEndpoint FromNode(IPowerGridNode node)
        {
            if (!IsNodeAlive(node))
            {
                return default(PowerEndpoint);
            }
            return new PowerEndpoint
            {
                Kind = node.PowerKind,
                Node = node
            };
        }

        public bool IsWindTurbineSlot()
        {
            return Kind == PowerEndpointKind.Battery && Battery != null && Battery.GetComponentInParent<WindTurbine>() != null;
        }

        public bool IsBatteryChargerSlot()
        {
            return Kind == PowerEndpointKind.Battery && Battery != null && Battery.GetComponentInParent<BatteryCharger>() != null;
        }

        public bool IsGeneratorSlot()
        {
            return PowerRatings.IsGeneratorEndpoint(this);
        }

        public bool IsPowerSourceActive()
        {
            float maxW;
            return PowerRatings.GetGeneratorOutputW(this, out maxW) > 0.01f;
        }

        public Vector3 GetWorldCenter()
        {
            if (Kind == PowerEndpointKind.Battery && Battery != null)
            {
                if (IndustrialRaft.Patches.BatteryPowerPatches.IsConnectorInstalled(Battery))
                {
                    return Battery.transform.TransformPoint(new Vector3(0f, 0.014f, 0.025f));
                }
                bool usedRenderer;
                Bounds b = PowerGridManager.GetBatteryVisualBounds(Battery, out usedRenderer);
                return b.center;
            }
            if (IsNodeAlive(Node))
            {
                return Node.GetPowerWorldCenter();
            }
            return Vector3.zero;
        }

        public void GetTerminalPositions(Vector3 towardWorldPoint, out Vector3 posRed, out Vector3 posBlue, out Vector3 posJunction, out Vector3 exitDir)
        {
            if (Kind == PowerEndpointKind.Battery && Battery != null)
            {
                Transform bt = Battery.transform;
                posRed = bt.TransformPoint(new Vector3(-0.048f, 0.014f, 0.025f));
                posBlue = bt.TransformPoint(new Vector3(0.048f, 0.014f, 0.025f));

                Vector3 mid = bt.TransformPoint(new Vector3(0f, 0.014f, 0.025f));
                Vector3 up = bt.up.sqrMagnitude > 0.0001f ? bt.up.normalized : Vector3.up;
                Vector3 toTarget = towardWorldPoint - mid;
                Vector3 horiz = Vector3.ProjectOnPlane(toTarget, up);
                Vector3 forwardDir = horiz.sqrMagnitude > 0.0001f ? horiz.normalized : bt.forward;

                posJunction = mid + forwardDir * 0.095f + up * 0.012f;
                exitDir = (forwardDir + up * 0.10f).normalized;
                return;
            }

            if (IsNodeAlive(Node))
            {
                Node.GetPowerTerminalPositions(towardWorldPoint, out posRed, out posBlue, out posJunction, out exitDir);
                return;
            }

            posRed = Vector3.zero;
            posBlue = Vector3.zero;
            posJunction = Vector3.zero;
            exitDir = Vector3.up;
        }

        public bool Equals(PowerEndpoint other)
        {
            if (Kind != other.Kind)
            {
                return false;
            }
            if (Kind == PowerEndpointKind.Battery)
            {
                return Battery == other.Battery;
            }
            return ReferenceEquals(Node, other.Node);
        }

        public override bool Equals(object obj)
        {
            if (!(obj is PowerEndpoint))
            {
                return false;
            }
            return Equals((PowerEndpoint)obj);
        }

        public override int GetHashCode()
        {
            if (Kind == PowerEndpointKind.Battery && Battery != null)
            {
                return Battery.GetInstanceID();
            }
            if (IsNodeAlive(Node))
            {
                UnityEngine.Object uo = Node as UnityEngine.Object;
                return uo != null ? uo.GetInstanceID() : Node.GetHashCode();
            }
            return 0;
        }
    }

    public class PowerWireLink
    {
        public PowerEndpoint EndpointA;
        public PowerEndpoint EndpointB;
        public PowerWireVisual Visual;

        public bool Connects(PowerEndpoint a, PowerEndpoint b)
        {
            return (EndpointA.Equals(a) && EndpointB.Equals(b))
                || (EndpointA.Equals(b) && EndpointB.Equals(a));
        }

        public bool Involves(PowerEndpoint ep)
        {
            return EndpointA.Equals(ep) || EndpointB.Equals(ep);
        }
    }
}
