using System;
using System.Collections.Generic;
using System.Reflection;
using IndustrialRaft.Core;
using IndustrialRaft.Machines;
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
        IndustrialDesalinator = 21
    }

    public class PowerGridNetworkState
    {
        public float GenerationW;
        public float DemandW;
        public float ConsumedW;
        public float LoadRatio;
        public float SupplyCapacityRatio;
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
        public PrototypeGeneratorAnimator Generator;
        public DeckCableNode CableNode;
        public BatteryBankNode BatteryBank;
        public IndustrialLampNode IndustrialLamp;
        public ElectricEngineNode ElectricEngine;
        public ToolChargingStationNode ToolChargingStation;
        public IndustrialProcessorNode Processor;
        public PhasedArrayRadarNode PhasedArrayRadar;
        public CationCannonNode CationCannon;
        public RadarTerminalNode RadarTerminal;
        public SmallSprinklerNode SmallSprinkler;
        public InductionCookerNode InductionCooker;
        public CapacitorBankNode CapacitorBank;
        public EjectionSeatNode EjectionSeat;
        public GeneEditorNode GeneEditor;
        public SupercomputerNode Supercomputer;
        public WindTurbineNode WindTurbine;
        public SolarPanelNode SolarPanel;
        public BiofuelTurbineNode BiofuelTurbine;
        public IndustrialDesalinatorNode IndustrialDesalinator;

        public bool IsValid
        {
            get
            {
                if (Kind == PowerEndpointKind.Battery)
                {
                    return Battery != null;
                }
                if (Kind == PowerEndpointKind.PrototypeGenerator)
                {
                    return Generator != null;
                }
                if (Kind == PowerEndpointKind.DeckCable)
                {
                    return CableNode != null;
                }
                if (Kind == PowerEndpointKind.BatteryBank)
                {
                    return BatteryBank != null;
                }
                if (Kind == PowerEndpointKind.IndustrialLamp)
                {
                    return IndustrialLamp != null;
                }
                if (Kind == PowerEndpointKind.ElectricEngine)
                {
                    return ElectricEngine != null;
                }
                if (Kind == PowerEndpointKind.ToolChargingStation)
                {
                    return ToolChargingStation != null;
                }
                if (Kind == PowerEndpointKind.Processor)
                {
                    return Processor != null;
                }
                if (Kind == PowerEndpointKind.PhasedArrayRadar)
                {
                    return PhasedArrayRadar != null;
                }
                if (Kind == PowerEndpointKind.CationCannon)
                {
                    return CationCannon != null;
                }
                if (Kind == PowerEndpointKind.RadarTerminal)
                {
                    return RadarTerminal != null;
                }
                if (Kind == PowerEndpointKind.SmallSprinkler)
                {
                    return SmallSprinkler != null;
                }
                if (Kind == PowerEndpointKind.InductionCooker)
                {
                    return InductionCooker != null;
                }
                if (Kind == PowerEndpointKind.CapacitorBank)
                {
                    return CapacitorBank != null;
                }
                if (Kind == PowerEndpointKind.EjectionSeat)
                {
                    return EjectionSeat != null;
                }
                if (Kind == PowerEndpointKind.GeneEditor)
                {
                    return GeneEditor != null;
                }
                if (Kind == PowerEndpointKind.Supercomputer)
                {
                    return Supercomputer != null;
                }
                if (Kind == PowerEndpointKind.IndustrialWindTurbine)
                {
                    return WindTurbine != null;
                }
                if (Kind == PowerEndpointKind.SolarPanel)
                {
                    return SolarPanel != null;
                }
                if (Kind == PowerEndpointKind.BiofuelTurbine)
                {
                    return BiofuelTurbine != null;
                }
                if (Kind == PowerEndpointKind.IndustrialDesalinator)
                {
                    return IndustrialDesalinator != null;
                }
                return false;
            }
        }

        /// <summary>
        /// 仅电源/配电节点（发电机、储电模块、甲板电缆）承担电网过载跳闸后的合闸复位任务，
        /// 所有用电器均不承担合闸任务。
        /// </summary>
        public bool CanResetBreaker
        {
            get
            {
                return Kind == PowerEndpointKind.PrototypeGenerator
                    || Kind == PowerEndpointKind.IndustrialWindTurbine
                    || Kind == PowerEndpointKind.SolarPanel
                    || Kind == PowerEndpointKind.BiofuelTurbine
                    || Kind == PowerEndpointKind.DeckCable
                    || Kind == PowerEndpointKind.BatteryBank
                    || Kind == PowerEndpointKind.CapacitorBank
                    || (Kind == PowerEndpointKind.Battery && (IsWindTurbineSlot() || IsBatteryChargerSlot()));
            }
        }

        public bool HasDualLeads
        {
            get
            {
                return Kind == PowerEndpointKind.Battery
                    || Kind == PowerEndpointKind.PrototypeGenerator
                    || Kind == PowerEndpointKind.BatteryBank
                    || Kind == PowerEndpointKind.CapacitorBank
                    || Kind == PowerEndpointKind.IndustrialLamp
                    || Kind == PowerEndpointKind.ElectricEngine
                    || Kind == PowerEndpointKind.ToolChargingStation
                    || Kind == PowerEndpointKind.Processor
                    || Kind == PowerEndpointKind.PhasedArrayRadar
                    || Kind == PowerEndpointKind.CationCannon
                    || Kind == PowerEndpointKind.RadarTerminal
                    || Kind == PowerEndpointKind.SmallSprinkler
                    || Kind == PowerEndpointKind.InductionCooker
                    || Kind == PowerEndpointKind.EjectionSeat
                    || Kind == PowerEndpointKind.GeneEditor
                    || Kind == PowerEndpointKind.Supercomputer
                    || Kind == PowerEndpointKind.IndustrialWindTurbine
                    || Kind == PowerEndpointKind.SolarPanel
                    || Kind == PowerEndpointKind.BiofuelTurbine
                    || Kind == PowerEndpointKind.IndustrialDesalinator;
            }
        }

        public static PowerEndpoint FromBattery(Battery battery)
        {
            PowerEndpoint ep = new PowerEndpoint();
            ep.Kind = PowerEndpointKind.Battery;
            ep.Battery = battery;
            return ep;
        }

        public static PowerEndpoint FromGenerator(PrototypeGeneratorAnimator gen)
        {
            PowerEndpoint ep = new PowerEndpoint();
            ep.Kind = PowerEndpointKind.PrototypeGenerator;
            ep.Generator = gen;
            return ep;
        }

        public static PowerEndpoint FromCableNode(DeckCableNode node)
        {
            PowerEndpoint ep = new PowerEndpoint();
            ep.Kind = PowerEndpointKind.DeckCable;
            ep.CableNode = node;
            return ep;
        }

        public static PowerEndpoint FromBatteryBank(BatteryBankNode bank)
        {
            PowerEndpoint ep = new PowerEndpoint();
            ep.Kind = PowerEndpointKind.BatteryBank;
            ep.BatteryBank = bank;
            return ep;
        }

        public static PowerEndpoint FromCapacitorBank(CapacitorBankNode cap)
        {
            PowerEndpoint ep = new PowerEndpoint();
            ep.Kind = PowerEndpointKind.CapacitorBank;
            ep.CapacitorBank = cap;
            return ep;
        }

        public static PowerEndpoint FromIndustrialLamp(IndustrialLampNode lamp)
        {
            PowerEndpoint ep = new PowerEndpoint();
            ep.Kind = PowerEndpointKind.IndustrialLamp;
            ep.IndustrialLamp = lamp;
            return ep;
        }

        public static PowerEndpoint FromElectricEngine(ElectricEngineNode engine)
        {
            PowerEndpoint ep = new PowerEndpoint();
            ep.Kind = PowerEndpointKind.ElectricEngine;
            ep.ElectricEngine = engine;
            return ep;
        }

        public static PowerEndpoint FromToolChargingStation(ToolChargingStationNode station)
        {
            PowerEndpoint ep = new PowerEndpoint();
            ep.Kind = PowerEndpointKind.ToolChargingStation;
            ep.ToolChargingStation = station;
            return ep;
        }

        public static PowerEndpoint FromProcessor(IndustrialProcessorNode processor)
        {
            PowerEndpoint ep = new PowerEndpoint();
            ep.Kind = PowerEndpointKind.Processor;
            ep.Processor = processor;
            return ep;
        }

        public static PowerEndpoint FromPhasedArrayRadar(PhasedArrayRadarNode radar)
        {
            PowerEndpoint ep = new PowerEndpoint();
            ep.Kind = PowerEndpointKind.PhasedArrayRadar;
            ep.PhasedArrayRadar = radar;
            return ep;
        }

        public static PowerEndpoint FromCationCannon(CationCannonNode cannon)
        {
            PowerEndpoint ep = new PowerEndpoint();
            ep.Kind = PowerEndpointKind.CationCannon;
            ep.CationCannon = cannon;
            return ep;
        }

        public static PowerEndpoint FromRadarTerminal(RadarTerminalNode terminal)
        {
            PowerEndpoint ep = new PowerEndpoint();
            ep.Kind = PowerEndpointKind.RadarTerminal;
            ep.RadarTerminal = terminal;
            return ep;
        }

        public static PowerEndpoint FromSmallSprinkler(SmallSprinklerNode sprinkler)
        {
            PowerEndpoint ep = new PowerEndpoint();
            ep.Kind = PowerEndpointKind.SmallSprinkler;
            ep.SmallSprinkler = sprinkler;
            return ep;
        }

        public static PowerEndpoint FromInductionCooker(InductionCookerNode cooker)
        {
            PowerEndpoint ep = new PowerEndpoint();
            ep.Kind = PowerEndpointKind.InductionCooker;
            ep.InductionCooker = cooker;
            return ep;
        }

        public static PowerEndpoint FromEjectionSeat(EjectionSeatNode seat)
        {
            PowerEndpoint ep = new PowerEndpoint();
            ep.Kind = PowerEndpointKind.EjectionSeat;
            ep.EjectionSeat = seat;
            return ep;
        }

        public static PowerEndpoint FromGeneEditor(GeneEditorNode editor)
        {
            PowerEndpoint ep = new PowerEndpoint();
            ep.Kind = PowerEndpointKind.GeneEditor;
            ep.GeneEditor = editor;
            return ep;
        }

        public static PowerEndpoint FromSupercomputer(SupercomputerNode comp)
        {
            PowerEndpoint ep = new PowerEndpoint();
            ep.Kind = PowerEndpointKind.Supercomputer;
            ep.Supercomputer = comp;
            return ep;
        }

        public static PowerEndpoint FromWindTurbine(WindTurbineNode turbine)
        {
            PowerEndpoint ep = new PowerEndpoint();
            ep.Kind = PowerEndpointKind.IndustrialWindTurbine;
            ep.WindTurbine = turbine;
            return ep;
        }

        public static PowerEndpoint FromSolarPanel(SolarPanelNode panel)
        {
            PowerEndpoint ep = new PowerEndpoint();
            ep.Kind = PowerEndpointKind.SolarPanel;
            ep.SolarPanel = panel;
            return ep;
        }

        public static PowerEndpoint FromBiofuelTurbine(BiofuelTurbineNode turbine)
        {
            PowerEndpoint ep = new PowerEndpoint();
            ep.Kind = PowerEndpointKind.BiofuelTurbine;
            ep.BiofuelTurbine = turbine;
            return ep;
        }

        public static PowerEndpoint FromIndustrialDesalinator(IndustrialDesalinatorNode desalinator)
        {
            PowerEndpoint ep = new PowerEndpoint();
            ep.Kind = PowerEndpointKind.IndustrialDesalinator;
            ep.IndustrialDesalinator = desalinator;
            return ep;
        }

        public bool IsWindTurbineSlot()
        {
            return Kind == PowerEndpointKind.Battery
                && Battery != null
                && Battery.GetComponentInParent<WindTurbine>() != null;
        }

        public bool IsBatteryChargerSlot()
        {
            return Kind == PowerEndpointKind.Battery
                && Battery != null
                && Battery.GetComponentInParent<BatteryCharger>() != null;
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
            if (Kind == PowerEndpointKind.PrototypeGenerator && Generator != null)
            {
                return Generator.transform.position + Vector3.up * 0.22f;
            }
            if (Kind == PowerEndpointKind.DeckCable && CableNode != null)
            {
                return CableNode.GetJunctionWorldPosition();
            }
            if (Kind == PowerEndpointKind.BatteryBank && BatteryBank != null)
            {
                return BatteryBank.transform.position + Vector3.up * 0.25f;
            }
            if (Kind == PowerEndpointKind.CapacitorBank && CapacitorBank != null)
            {
                return CapacitorBank.transform.position + Vector3.up * 0.25f;
            }
            if (Kind == PowerEndpointKind.IndustrialLamp && IndustrialLamp != null)
            {
                return IndustrialLamp.transform.position + Vector3.up * 0.14f;
            }
            if (Kind == PowerEndpointKind.ElectricEngine && ElectricEngine != null)
            {
                return ElectricEngine.transform.TransformPoint(ElectricEngineNode.CenterLocalOffset + new Vector3(1.58f, 0.50f, 1.72f));
            }
            if (Kind == PowerEndpointKind.ToolChargingStation && ToolChargingStation != null)
            {
                return ToolChargingStation.transform.position + Vector3.up * 0.25f;
            }
            if (Kind == PowerEndpointKind.Processor && Processor != null)
            {
                return Processor.transform.position + Vector3.up * 0.28f;
            }
            if (Kind == PowerEndpointKind.PhasedArrayRadar && PhasedArrayRadar != null)
            {
                return PhasedArrayRadar.transform.TransformPoint(new Vector3(0f, 0.35f, 2.86f));
            }
            if (Kind == PowerEndpointKind.CationCannon && CationCannon != null)
            {
                return CationCannon.transform.TransformPoint(new Vector3(0f, 0.35f, 4.35f));
            }
            if (Kind == PowerEndpointKind.RadarTerminal && RadarTerminal != null)
            {
                return RadarTerminal.transform.TransformPoint(new Vector3(0.68f, 0.24f, 0.48f));
            }
            if (Kind == PowerEndpointKind.SmallSprinkler && SmallSprinkler != null)
            {
                return SmallSprinkler.transform.TransformPoint(new Vector3(0f, 0.182f, 0.422f));
            }
            if (Kind == PowerEndpointKind.InductionCooker && InductionCooker != null)
            {
                return InductionCooker.GetFuelSlotWorldPosition() + Vector3.up * 0.05f;
            }
            if (Kind == PowerEndpointKind.EjectionSeat && EjectionSeat != null)
            {
                return EjectionSeat.GetCableBaseWorldPosition();
            }
            if (Kind == PowerEndpointKind.GeneEditor && GeneEditor != null)
            {
                return GeneEditor.GetCableBaseWorldPosition();
            }
            if (Kind == PowerEndpointKind.Supercomputer && Supercomputer != null)
            {
                return Supercomputer.GetCableBaseWorldPosition();
            }
            if (Kind == PowerEndpointKind.IndustrialWindTurbine && WindTurbine != null)
            {
                return WindTurbine.transform.position + Vector3.up * 0.24f;
            }
            if (Kind == PowerEndpointKind.SolarPanel && SolarPanel != null)
            {
                return SolarPanel.transform.position + Vector3.up * 0.22f;
            }
            if (Kind == PowerEndpointKind.BiofuelTurbine && BiofuelTurbine != null)
            {
                return BiofuelTurbine.transform.position + Vector3.up * 0.26f;
            }
            if (Kind == PowerEndpointKind.IndustrialDesalinator && IndustrialDesalinator != null)
            {
                return IndustrialDesalinator.GetCableBaseWorldPosition();
            }
            return Vector3.zero;
        }

        /// <summary>
        /// 精确计算电极红线（+）、蓝线（-）、黑色分线套管与主缆伸出方向：
        /// 电池座优先采用真实壳体 Renderer 包围盒，电极高度严格贴合电池槽内侧金属接触片，绝不悬浮在半空。
        /// </summary>
        public void GetTerminalPositions(Vector3 towardWorldPoint, out Vector3 posRed, out Vector3 posBlue, out Vector3 posJunction, out Vector3 exitDir)
        {
            if (Kind == PowerEndpointKind.Battery && Battery != null)
            {
                Transform bt = Battery.transform;
                // 精准对齐 3D 木板电缆连接头（cable_connector.obj）顶面的红(+)/蓝(-)黄铜接线柱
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

            if (Kind == PowerEndpointKind.PrototypeGenerator && Generator != null)
            {
                Transform t = Generator.transform;
                Vector3 baseOrigin = t.position + t.up * 0.14f + t.forward * 0.45f;
                posRed = baseOrigin - t.right * 0.08f;
                posBlue = baseOrigin + t.right * 0.08f;
                posJunction = baseOrigin + t.forward * 0.10f - t.up * 0.03f;
                exitDir = (t.forward - t.up * 0.20f).normalized;
                return;
            }

            if (Kind == PowerEndpointKind.DeckCable && CableNode != null)
            {
                Vector3 top = CableNode.GetJunctionWorldPosition();
                posRed = top;
                posBlue = top;
                posJunction = top;

                Vector3 toTarget = towardWorldPoint - top;
                Vector3 surfaceUp = CableNode.GetSurfaceUpWorld();
                Vector3 dir = toTarget.sqrMagnitude > 0.0001f
                    ? (toTarget.normalized * 0.7f + surfaceUp * 0.5f).normalized
                    : surfaceUp;
                exitDir = dir;
                return;
            }

            if (Kind == PowerEndpointKind.BatteryBank && BatteryBank != null)
            {
                Transform t = BatteryBank.transform;
                Vector3 baseOrigin = t.position + t.up * 0.16f + t.forward * 0.42f;
                posRed = baseOrigin - t.right * 0.08f;
                posBlue = baseOrigin + t.right * 0.08f;
                posJunction = baseOrigin + t.forward * 0.10f - t.up * 0.03f;
                exitDir = (t.forward - t.up * 0.20f).normalized;
                return;
            }

            if (Kind == PowerEndpointKind.CapacitorBank && CapacitorBank != null)
            {
                Transform t = CapacitorBank.transform;
                Vector3 baseOrigin = t.position + t.up * 0.16f + t.forward * 0.42f;
                posRed = baseOrigin - t.right * 0.08f;
                posBlue = baseOrigin + t.right * 0.08f;
                posJunction = baseOrigin + t.forward * 0.10f - t.up * 0.03f;
                exitDir = (t.forward - t.up * 0.20f).normalized;
                return;
            }

            if (Kind == PowerEndpointKind.IndustrialLamp && IndustrialLamp != null)
            {
                Transform t = IndustrialLamp.transform;
                // VisualRoot 绕 Y 旋转 180° 使灯具正面朝向 +Z；精准对齐底座前方接线盒上的红(-X)/蓝(+X)接线柱
                Vector3 baseOrigin = t.position + t.up * 0.070f + t.forward * 0.175f;
                posRed = baseOrigin - t.right * 0.036f;
                posBlue = baseOrigin + t.right * 0.036f;
                posJunction = baseOrigin + t.forward * 0.085f - t.up * 0.015f;
                exitDir = (t.forward - t.up * 0.20f).normalized;
                return;
            }

            if (Kind == PowerEndpointKind.ElectricEngine && ElectricEngine != null)
            {
                Transform t = ElectricEngine.transform;
                Vector3 c = ElectricEngineNode.CenterLocalOffset;
                // 精准对齐右前侧防水接线盒正面的红/蓝接线柱（叠加单侧放置锚点偏移）
                posRed = t.TransformPoint(c + new Vector3(1.44f, 0.42f, 1.81f));
                posBlue = t.TransformPoint(c + new Vector3(1.72f, 0.42f, 1.81f));
                posJunction = t.TransformPoint(c + new Vector3(1.58f, 0.36f, 1.98f));
                exitDir = (t.forward - t.up * 0.18f).normalized;
                return;
            }

            if (Kind == PowerEndpointKind.ToolChargingStation && ToolChargingStation != null)
            {
                Transform t = ToolChargingStation.transform;
                // 对齐底座正面防水接线盒的红(-X)/蓝(+X)接线柱
                posRed = t.TransformPoint(new Vector3(-0.05f, 0.14f, 0.30f));
                posBlue = t.TransformPoint(new Vector3(0.05f, 0.14f, 0.30f));
                posJunction = t.TransformPoint(new Vector3(0f, 0.12f, 0.39f));
                exitDir = (t.forward - t.up * 0.20f).normalized;
                return;
            }

            if (Kind == PowerEndpointKind.Processor && Processor != null)
            {
                Transform t = Processor.transform;
                if (Processor.machineKind == ProcessorMachineKind.ElectricArcFurnace
                    || Processor.machineKind == ProcessorMachineKind.OreCrusher)
                {
                    posRed = t.TransformPoint(new Vector3(-0.15f, 0.30f, 1.355f));
                    posBlue = t.TransformPoint(new Vector3(0.15f, 0.30f, 1.355f));
                    posJunction = t.TransformPoint(new Vector3(0f, 0.26f, 1.54f));
                }
                else if (Processor.machineKind == ProcessorMachineKind.OreWasher
                    || Processor.machineKind == ProcessorMachineKind.ChemicalElectrolyzer)
                {
                    posRed = t.TransformPoint(new Vector3(-0.15f, 0.24f, 2.21f));
                    posBlue = t.TransformPoint(new Vector3(0.15f, 0.24f, 2.21f));
                    posJunction = t.TransformPoint(new Vector3(0f, 0.20f, 2.38f));
                }
                else
                {
                    posRed = t.TransformPoint(new Vector3(-0.06f, 0.16f, 0.42f));
                    posBlue = t.TransformPoint(new Vector3(0.06f, 0.16f, 0.42f));
                    posJunction = t.TransformPoint(new Vector3(0f, 0.14f, 0.50f));
                }
                exitDir = (t.forward - t.up * 0.18f).normalized;
                return;
            }

            if (Kind == PowerEndpointKind.PhasedArrayRadar && PhasedArrayRadar != null)
            {
                Transform t = PhasedArrayRadar.transform;
                posRed = t.TransformPoint(new Vector3(-0.18f, 0.30f, 2.94f));
                posBlue = t.TransformPoint(new Vector3(0.18f, 0.30f, 2.94f));
                posJunction = t.TransformPoint(new Vector3(0f, 0.26f, 3.12f));
                exitDir = (t.forward - t.up * 0.18f).normalized;
                return;
            }

            if (Kind == PowerEndpointKind.CationCannon && CationCannon != null)
            {
                Transform t = CationCannon.transform;
                posRed = t.TransformPoint(new Vector3(-0.18f, 0.30f, 4.44f));
                posBlue = t.TransformPoint(new Vector3(0.18f, 0.30f, 4.44f));
                posJunction = t.TransformPoint(new Vector3(0f, 0.26f, 4.62f));
                exitDir = (t.forward - t.up * 0.18f).normalized;
                return;
            }

            if (Kind == PowerEndpointKind.RadarTerminal && RadarTerminal != null)
            {
                Transform t = RadarTerminal.transform;
                posRed = t.TransformPoint(new Vector3(0.555f, 0.26f, 0.51f));
                posBlue = t.TransformPoint(new Vector3(0.805f, 0.26f, 0.51f));
                posJunction = t.TransformPoint(new Vector3(0.68f, 0.21f, 0.64f));
                exitDir = (t.forward - t.up * 0.18f).normalized;
                return;
            }

            if (Kind == PowerEndpointKind.SmallSprinkler && SmallSprinkler != null)
            {
                Transform t = SmallSprinkler.transform;
                posRed = t.TransformPoint(new Vector3(-0.075f, 0.182f, 0.422f));
                posBlue = t.TransformPoint(new Vector3(0.075f, 0.182f, 0.422f));
                posJunction = t.TransformPoint(new Vector3(0f, 0.16f, 0.52f));
                exitDir = (t.forward - t.up * 0.20f).normalized;
                return;
            }

            if (Kind == PowerEndpointKind.InductionCooker && InductionCooker != null)
            {
                Transform t = InductionCooker.TargetFuelNetwork != null
                    ? InductionCooker.TargetFuelNetwork.transform
                    : InductionCooker.transform;
                posRed = t.TransformPoint(new Vector3(-0.155f, 0.036f, 0.228f));
                posBlue = t.TransformPoint(new Vector3(-0.195f, 0.036f, 0.228f));
                posJunction = t.TransformPoint(new Vector3(-0.175f, 0.025f, 0.305f));
                exitDir = (t.forward - t.up * 0.20f).normalized;
                return;
            }

            if (Kind == PowerEndpointKind.EjectionSeat && EjectionSeat != null)
            {
                Transform t = EjectionSeat.transform;
                posRed = t.TransformPoint(new Vector3(-0.11f, 0.26f, -1.27f));
                posBlue = t.TransformPoint(new Vector3(0.11f, 0.26f, -1.27f));
                posJunction = t.TransformPoint(new Vector3(0f, 0.22f, -1.38f));
                exitDir = (-t.forward - t.up * 0.20f).normalized;
                return;
            }

            if (Kind == PowerEndpointKind.GeneEditor && GeneEditor != null)
            {
                Transform t = GeneEditor.transform;
                posRed = t.TransformPoint(new Vector3(-1.09f, 0.28f, -0.06f));
                posBlue = t.TransformPoint(new Vector3(-1.09f, 0.28f, 0.06f));
                posJunction = t.TransformPoint(new Vector3(-1.18f, 0.22f, 0f));
                exitDir = (-t.right - t.up * 0.20f).normalized;
                return;
            }

            if (Kind == PowerEndpointKind.Supercomputer && Supercomputer != null)
            {
                Transform t = Supercomputer.transform;
                posRed = t.TransformPoint(new Vector3(0.897f, 0.333f, 1.141f));
                posBlue = t.TransformPoint(new Vector3(1.143f, 0.333f, 1.141f));
                posJunction = t.TransformPoint(new Vector3(1.020f, 0.25f, 1.24f));
                exitDir = (t.forward - t.up * 0.20f).normalized;
                return;
            }

            if (Kind == PowerEndpointKind.IndustrialWindTurbine && WindTurbine != null)
            {
                Transform t = WindTurbine.transform;
                Vector3 baseOrigin = t.position + t.up * 0.16f + t.forward * 0.42f;
                posRed = baseOrigin - t.right * 0.08f;
                posBlue = baseOrigin + t.right * 0.08f;
                posJunction = baseOrigin + t.forward * 0.10f - t.up * 0.03f;
                exitDir = (t.forward - t.up * 0.20f).normalized;
                return;
            }

            if (Kind == PowerEndpointKind.SolarPanel && SolarPanel != null)
            {
                Transform t = SolarPanel.transform;
                Vector3 baseOrigin = t.position + t.up * 0.28f + t.forward * 1.38f;
                posRed = baseOrigin - t.right * 0.10f;
                posBlue = baseOrigin + t.right * 0.10f;
                posJunction = baseOrigin + t.forward * 0.10f - t.up * 0.03f;
                exitDir = (t.forward - t.up * 0.20f).normalized;
                return;
            }

            if (Kind == PowerEndpointKind.BiofuelTurbine && BiofuelTurbine != null)
            {
                Transform t = BiofuelTurbine.transform;
                Vector3 baseOrigin = t.position + t.up * 0.28f + t.forward * 1.40f;
                posRed = baseOrigin - t.right * 0.12f;
                posBlue = baseOrigin + t.right * 0.12f;
                posJunction = baseOrigin + t.forward * 0.12f - t.up * 0.03f;
                exitDir = (t.forward - t.up * 0.20f).normalized;
                return;
            }

            if (Kind == PowerEndpointKind.IndustrialDesalinator && IndustrialDesalinator != null)
            {
                Transform t = IndustrialDesalinator.transform;
                // 对齐 2×2 工业反渗透净水机右前侧电控柜底部 terminal_power_block（Blender (-0.78, -1.24, 0.24), scale 0.68）
                posRed = t.TransformPoint(new Vector3(0.678f, 0.267f, 1.291f));
                posBlue = t.TransformPoint(new Vector3(0.882f, 0.267f, 1.291f));
                posJunction = t.TransformPoint(new Vector3(0.780f, 0.230f, 1.390f));
                exitDir = (t.forward - t.up * 0.20f).normalized;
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
            if (Kind == PowerEndpointKind.PrototypeGenerator)
            {
                return Generator == other.Generator;
            }
            if (Kind == PowerEndpointKind.DeckCable)
            {
                return CableNode == other.CableNode;
            }
            if (Kind == PowerEndpointKind.BatteryBank)
            {
                return BatteryBank == other.BatteryBank;
            }
            if (Kind == PowerEndpointKind.IndustrialLamp)
            {
                return IndustrialLamp == other.IndustrialLamp;
            }
            if (Kind == PowerEndpointKind.ElectricEngine)
            {
                return ElectricEngine == other.ElectricEngine;
            }
            if (Kind == PowerEndpointKind.ToolChargingStation)
            {
                return ToolChargingStation == other.ToolChargingStation;
            }
            if (Kind == PowerEndpointKind.Processor)
            {
                return Processor == other.Processor;
            }
            if (Kind == PowerEndpointKind.PhasedArrayRadar)
            {
                return PhasedArrayRadar == other.PhasedArrayRadar;
            }
            if (Kind == PowerEndpointKind.CationCannon)
            {
                return CationCannon == other.CationCannon;
            }
            if (Kind == PowerEndpointKind.RadarTerminal)
            {
                return RadarTerminal == other.RadarTerminal;
            }
            if (Kind == PowerEndpointKind.SmallSprinkler)
            {
                return SmallSprinkler == other.SmallSprinkler;
            }
            if (Kind == PowerEndpointKind.InductionCooker)
            {
                return InductionCooker == other.InductionCooker;
            }
            if (Kind == PowerEndpointKind.CapacitorBank)
            {
                return CapacitorBank == other.CapacitorBank;
            }
            if (Kind == PowerEndpointKind.EjectionSeat)
            {
                return EjectionSeat == other.EjectionSeat;
            }
            if (Kind == PowerEndpointKind.GeneEditor)
            {
                return GeneEditor == other.GeneEditor;
            }
            if (Kind == PowerEndpointKind.Supercomputer)
            {
                return Supercomputer == other.Supercomputer;
            }
            if (Kind == PowerEndpointKind.IndustrialWindTurbine)
            {
                return WindTurbine == other.WindTurbine;
            }
            if (Kind == PowerEndpointKind.SolarPanel)
            {
                return SolarPanel == other.SolarPanel;
            }
            if (Kind == PowerEndpointKind.BiofuelTurbine)
            {
                return BiofuelTurbine == other.BiofuelTurbine;
            }
            if (Kind == PowerEndpointKind.IndustrialDesalinator)
            {
                return IndustrialDesalinator == other.IndustrialDesalinator;
            }
            return true;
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
            if (Kind == PowerEndpointKind.PrototypeGenerator && Generator != null)
            {
                return Generator.GetInstanceID();
            }
            if (Kind == PowerEndpointKind.DeckCable && CableNode != null)
            {
                return CableNode.GetInstanceID();
            }
            if (Kind == PowerEndpointKind.BatteryBank && BatteryBank != null)
            {
                return BatteryBank.GetInstanceID();
            }
            if (Kind == PowerEndpointKind.IndustrialLamp && IndustrialLamp != null)
            {
                return IndustrialLamp.GetInstanceID();
            }
            if (Kind == PowerEndpointKind.ElectricEngine && ElectricEngine != null)
            {
                return ElectricEngine.GetInstanceID();
            }
            if (Kind == PowerEndpointKind.ToolChargingStation && ToolChargingStation != null)
            {
                return ToolChargingStation.GetInstanceID();
            }
            if (Kind == PowerEndpointKind.Processor && Processor != null)
            {
                return Processor.GetInstanceID();
            }
            if (Kind == PowerEndpointKind.PhasedArrayRadar && PhasedArrayRadar != null)
            {
                return PhasedArrayRadar.GetInstanceID();
            }
            if (Kind == PowerEndpointKind.CationCannon && CationCannon != null)
            {
                return CationCannon.GetInstanceID();
            }
            if (Kind == PowerEndpointKind.RadarTerminal && RadarTerminal != null)
            {
                return RadarTerminal.GetInstanceID();
            }
            if (Kind == PowerEndpointKind.SmallSprinkler && SmallSprinkler != null)
            {
                return SmallSprinkler.GetInstanceID();
            }
            if (Kind == PowerEndpointKind.InductionCooker && InductionCooker != null)
            {
                return InductionCooker.GetInstanceID();
            }
            if (Kind == PowerEndpointKind.CapacitorBank && CapacitorBank != null)
            {
                return CapacitorBank.GetInstanceID();
            }
            if (Kind == PowerEndpointKind.EjectionSeat && EjectionSeat != null)
            {
                return EjectionSeat.GetInstanceID();
            }
            if (Kind == PowerEndpointKind.GeneEditor && GeneEditor != null)
            {
                return GeneEditor.GetInstanceID();
            }
            if (Kind == PowerEndpointKind.Supercomputer && Supercomputer != null)
            {
                return Supercomputer.GetInstanceID();
            }
            if (Kind == PowerEndpointKind.IndustrialWindTurbine && WindTurbine != null)
            {
                return WindTurbine.GetInstanceID();
            }
            if (Kind == PowerEndpointKind.SolarPanel && SolarPanel != null)
            {
                return SolarPanel.GetInstanceID();
            }
            if (Kind == PowerEndpointKind.BiofuelTurbine && BiofuelTurbine != null)
            {
                return BiofuelTurbine.GetInstanceID();
            }
            if (Kind == PowerEndpointKind.IndustrialDesalinator && IndustrialDesalinator != null)
            {
                return IndustrialDesalinator.GetInstanceID();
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
