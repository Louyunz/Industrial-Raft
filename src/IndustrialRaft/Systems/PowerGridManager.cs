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
        RadarTerminal = 11
    }

    public class PowerGridNetworkState
    {
        public float GenerationW;
        public float DemandW;
        public float ConsumedW;
        public float LoadRatio;
        public bool IsTripped;
        public bool HasAnyGenerator;
        public int ActiveGeneratorCount;
        public int ActiveConsumerCount;
        public int TotalConsumerCount;
        public float TotalStoredWh;
        public float TotalCapacityWh;
        public float StorageChargeW;
        public float StorageDischargeW;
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
                return false;
            }
        }

        public bool HasDualLeads
        {
            get
            {
                return Kind == PowerEndpointKind.Battery
                    || Kind == PowerEndpointKind.PrototypeGenerator
                    || Kind == PowerEndpointKind.BatteryBank
                    || Kind == PowerEndpointKind.IndustrialLamp
                    || Kind == PowerEndpointKind.ElectricEngine
                    || Kind == PowerEndpointKind.ToolChargingStation
                    || Kind == PowerEndpointKind.Processor
                    || Kind == PowerEndpointKind.PhasedArrayRadar
                    || Kind == PowerEndpointKind.CationCannon
                    || Kind == PowerEndpointKind.RadarTerminal;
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
                bool usedRenderer;
                Bounds bounds = PowerGridManager.GetBatteryVisualBounds(Battery, out usedRenderer);

                float contactY = usedRenderer
                    ? (bounds.min.y + bounds.size.y * 0.45f)
                    : (bounds.min.y + bounds.size.y * 0.22f);

                Vector3 slotCenter = new Vector3(bounds.center.x, contactY, bounds.center.z);

                Vector3 toTarget = towardWorldPoint - slotCenter;
                toTarget.y = 0f;
                Vector3 forwardDir = toTarget.sqrMagnitude > 0.0001f ? toTarget.normalized : Battery.transform.forward;
                forwardDir.y = 0f;
                if (forwardDir.sqrMagnitude < 0.0001f)
                {
                    forwardDir = Vector3.forward;
                }
                forwardDir.Normalize();

                Vector3 sideDir = Vector3.Cross(Vector3.up, forwardDir).normalized;

                float halfSpread = Mathf.Clamp(Mathf.Min(bounds.extents.x, bounds.extents.z) * 0.55f, 0.036f, 0.062f);
                float edgeForward = Mathf.Clamp(Mathf.Max(bounds.extents.x, bounds.extents.z) * 0.48f, 0.035f, 0.075f);

                posRed = slotCenter - sideDir * halfSpread + forwardDir * edgeForward;
                posBlue = slotCenter + sideDir * halfSpread + forwardDir * edgeForward;

                posJunction = slotCenter + forwardDir * (edgeForward + 0.085f) - Vector3.up * 0.015f;
                exitDir = (forwardDir - Vector3.up * 0.22f).normalized;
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

            posRed = Vector3.zero;
            posBlue = Vector3.zero;
            posJunction = Vector3.zero;
            exitDir = Vector3.up;
        }

        public string GetDisplayName()
        {
            if (Kind == PowerEndpointKind.DeckCable && CableNode != null)
            {
                if (CableNode.PowerState == CablePowerState.Tripped)
                {
                    return "甲板电缆接线盒(⚡已跳闸)";
                }
                return CableNode.IsPowered ? "甲板电缆接线盒(已通电)" : "甲板电缆接线盒(无电)";
            }

            if (Kind == PowerEndpointKind.BatteryBank && BatteryBank != null)
            {
                int pct = Mathf.RoundToInt(BatteryBank.ChargeRatio * 100f);
                return string.Format("储电模块 [{0}] ({1}%)", BatteryBank.GetModeLabel(), pct);
            }

            if (Kind == PowerEndpointKind.IndustrialLamp && IndustrialLamp != null)
            {
                return string.Format("航海工业电灯 ({0:0}W)", IndustrialLampNode.RatedPowerW);
            }

            if (Kind == PowerEndpointKind.ElectricEngine && ElectricEngine != null)
            {
                return string.Format("重型电动推进引擎 ({0:0}W)", ElectricEngineNode.RatedPowerW);
            }

            if (Kind == PowerEndpointKind.ToolChargingStation && ToolChargingStation != null)
            {
                return string.Format("工具充电站 ({0:0}W)", ToolChargingStationNode.RatedPowerW);
            }

            if (Kind == PowerEndpointKind.Processor && Processor != null)
            {
                return string.Format("{0} ({1:0}W)", Processor.displayName, Processor.ratedPowerW);
            }

            if (Kind == PowerEndpointKind.PhasedArrayRadar && PhasedArrayRadar != null)
            {
                return string.Format("相控阵雷达 ({0:0}W)", PhasedArrayRadarNode.RatedPowerW);
            }

            if (Kind == PowerEndpointKind.CationCannon && CationCannon != null)
            {
                return string.Format("舰载阳离子炮 ({0:0}W)", CationCannon.EffectiveDemandPowerW);
            }

            if (Kind == PowerEndpointKind.RadarTerminal && RadarTerminal != null)
            {
                return string.Format("相控阵雷达终端 ({0:0}W)", RadarTerminalNode.RatedPowerW);
            }

            if (Kind == PowerEndpointKind.PrototypeGenerator && Generator != null)
            {
                float maxW;
                float outW = PowerRatings.GetGeneratorOutputW(this, out maxW);
                return Generator.IsRunning
                    ? string.Format("工业原型电机(发电 {0:0}W)", outW)
                    : string.Format("工业原型电机(停机 0/{0:0}W)", maxW);
            }

            if (Kind == PowerEndpointKind.Battery && Battery != null)
            {
                if (IsWindTurbineSlot())
                {
                    float maxW;
                    float outW = PowerRatings.GetGeneratorOutputW(this, out maxW);
                    return string.Format("风力涡轮机 电极槽 #{0} ({1:0}W)", Battery.BatteryIndex + 1, outW);
                }

                if (IsBatteryChargerSlot())
                {
                    float maxW;
                    float outW = PowerRatings.GetGeneratorOutputW(this, out maxW);
                    return string.Format("电池充电器 供电槽 ({0:0}/{1:0}W)", outW, maxW);
                }

                float ratedW;
                bool demanding;
                string machineName;
                PowerRatings.EvaluateConsumer(Battery, out ratedW, out demanding, out machineName);
                return string.Format("{0} 电池座 ({1:0}W)", machineName, ratedW);
            }

            return "未知端点";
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

    /// <summary>
    /// 工业电网管理器：
    /// 1. 自动管理甲板/墙面电缆之间的水平、垂直、跨层（1.21m/2.42m）与贴墙折角拼接；
    /// 2. 按独立连通电网计算发电总功率、用电器运行时耗电功率与实时负载率；
    /// 3. 运行时按真实用电负载消耗燃料（工业原型电机与生物燃料充电器）；
    /// 4. 当运行时总耗电超过总发电功率时触发电路过载跳闸，切断该电网供电并闪烁告警，支持合闸复位。
    /// </summary>
    public static class PowerGridManager
    {
        public const float MaxConnectorLength = 5.0f;
        public const float MaxApplianceAutoConnectHorizDist = 1.95f;

        private static readonly List<DeckCableNode> CableNodes = new List<DeckCableNode>();
        private static readonly List<PrototypeGeneratorAnimator> Generators = new List<PrototypeGeneratorAnimator>();
        private static readonly List<BatteryBankNode> BatteryBanks = new List<BatteryBankNode>();
        private static readonly List<IndustrialLampNode> IndustrialLamps = new List<IndustrialLampNode>();
        private static readonly List<ElectricEngineNode> ElectricEngines = new List<ElectricEngineNode>();
        private static readonly List<ToolChargingStationNode> ToolChargingStations = new List<ToolChargingStationNode>();
        private static readonly List<IndustrialProcessorNode> Processors = new List<IndustrialProcessorNode>();
        private static readonly List<PhasedArrayRadarNode> PhasedArrayRadars = new List<PhasedArrayRadarNode>();
        private static readonly List<CationCannonNode> CationCannons = new List<CationCannonNode>();
        private static readonly List<RadarTerminalNode> RadarTerminals = new List<RadarTerminalNode>();
        private static readonly List<PowerWireLink> Links = new List<PowerWireLink>();

        private static readonly HashSet<Battery> PoweredBatteries = new HashSet<Battery>();
        private static readonly HashSet<Battery> TrippedBatteries = new HashSet<Battery>();
        private static readonly HashSet<Battery> PreviouslyLitBatteries = new HashSet<Battery>();

        // 跳闸状态追踪与端点所属子网实时状态表
        private static readonly HashSet<PowerEndpoint> TrippedEndpoints = new HashSet<PowerEndpoint>();
        private static readonly Dictionary<PowerEndpoint, PowerGridNetworkState> EndpointNetworkStates =
            new Dictionary<PowerEndpoint, PowerGridNetworkState>();

        // 原版生物燃料电池充电器按实际输出电量累积耗油
        private static readonly Dictionary<BatteryCharger, float> ChargerFuelUseAccumulator =
            new Dictionary<BatteryCharger, float>();

        private static readonly FieldInfo BatteryRendererField = IndustrialRaft.Compat.GameReflection.BatteryHolderRenderer;
        private static readonly FieldInfo BatteryMpbField = IndustrialRaft.Compat.GameReflection.BatteryMaterialPropertyBlock;

        private static float _recalcTimer;
        private static float _tripToastCooldown;

        public static PowerGridNetworkState GetNetworkState(PowerEndpoint ep)
        {
            PowerGridNetworkState state;
            if (ep.IsValid && EndpointNetworkStates.TryGetValue(ep, out state))
            {
                return state;
            }
            return null;
        }

        internal static List<DeckCableNode> GetCableNodesSnapshot()
        {
            return new List<DeckCableNode>(CableNodes);
        }

        internal static List<PrototypeGeneratorAnimator> GetGeneratorsSnapshot()
        {
            return new List<PrototypeGeneratorAnimator>(Generators);
        }

        internal static List<BatteryBankNode> GetBatteryBanksSnapshot()
        {
            return new List<BatteryBankNode>(BatteryBanks);
        }

        internal static List<IndustrialLampNode> GetIndustrialLampsSnapshot()
        {
            return new List<IndustrialLampNode>(IndustrialLamps);
        }

        internal static List<ElectricEngineNode> GetElectricEnginesSnapshot()
        {
            return new List<ElectricEngineNode>(ElectricEngines);
        }

        internal static List<ToolChargingStationNode> GetToolChargingStationsSnapshot()
        {
            return new List<ToolChargingStationNode>(ToolChargingStations);
        }

        internal static List<IndustrialProcessorNode> GetProcessorsSnapshot()
        {
            return new List<IndustrialProcessorNode>(Processors);
        }

        internal static List<PhasedArrayRadarNode> GetPhasedArrayRadarsSnapshot()
        {
            return new List<PhasedArrayRadarNode>(PhasedArrayRadars);
        }

        internal static List<CationCannonNode> GetCationCannonsSnapshot()
        {
            return new List<CationCannonNode>(CationCannons);
        }

        internal static List<RadarTerminalNode> GetRadarTerminalsSnapshot()
        {
            return new List<RadarTerminalNode>(RadarTerminals);
        }

        internal static List<PowerWireLink> GetLinksSnapshot()
        {
            return new List<PowerWireLink>(Links);
        }

        internal static Vector3 GetRaftLocalPosition(Vector3 worldPos)
        {
            return WorldToRaftLocal(worldPos);
        }

        internal static bool RestoreLink(PowerEndpoint a, PowerEndpoint b)
        {
            if (!a.IsValid || !b.IsValid || a.Equals(b))
            {
                return false;
            }

            for (int i = 0; i < Links.Count; i++)
            {
                if (Links[i].Connects(a, b))
                {
                    return false;
                }
            }

            Transform parent = null;
            if (SingletonGeneric<GameManager>.Singleton != null)
            {
                parent = SingletonGeneric<GameManager>.Singleton.lockedPivot;
            }

            PowerWireVisual visual = PowerWireVisual.CreatePermanent(parent, a, b);
            PowerWireLink link = new PowerWireLink();
            link.EndpointA = a;
            link.EndpointB = b;
            link.Visual = visual;
            Links.Add(link);
            return true;
        }

        /// <summary>
        /// 客机应用房主全量快照时，移除所有不在房主权威列表中的陈旧连接头，保留已有连接避免重复建网。
        /// </summary>
        internal static int PruneLinksNotIn(List<KeyValuePair<PowerEndpoint, PowerEndpoint>> authoritativePairs)
        {
            int removed = 0;
            for (int i = Links.Count - 1; i >= 0; i--)
            {
                PowerWireLink existing = Links[i];
                bool keep = false;
                if (authoritativePairs != null)
                {
                    for (int j = 0; j < authoritativePairs.Count; j++)
                    {
                        if (existing.Connects(authoritativePairs[j].Key, authoritativePairs[j].Value))
                        {
                            keep = true;
                            break;
                        }
                    }
                }
                if (!keep)
                {
                    if (existing.Visual != null)
                    {
                        UnityEngine.Object.Destroy(existing.Visual.gameObject);
                    }
                    Links.RemoveAt(i);
                    removed++;
                }
            }
            return removed;
        }

        public static Bounds GetBatteryVisualBounds(Battery bat, out bool usedRenderer)
        {
            usedRenderer = false;
            if (bat == null)
            {
                return new Bounds(Vector3.zero, new Vector3(0.16f, 0.08f, 0.16f));
            }

            if (BatteryRendererField != null)
            {
                Renderer holderRend = BatteryRendererField.GetValue(bat) as Renderer;
                if (holderRend != null && holderRend.bounds.size.sqrMagnitude > 0.0001f)
                {
                    usedRenderer = true;
                    return holderRend.bounds;
                }
            }

            Renderer[] childRends = bat.GetComponentsInChildren<Renderer>(false);
            if (childRends != null && childRends.Length > 0)
            {
                Bounds combined = childRends[0].bounds;
                bool hasAny = combined.size.sqrMagnitude > 0.0001f;
                for (int i = 1; i < childRends.Length; i++)
                {
                    if (childRends[i] != null && childRends[i].bounds.size.sqrMagnitude > 0.0001f)
                    {
                        if (!hasAny)
                        {
                            combined = childRends[i].bounds;
                            hasAny = true;
                        }
                        else
                        {
                            combined.Encapsulate(childRends[i].bounds);
                        }
                    }
                }
                if (hasAny)
                {
                    usedRenderer = true;
                    return combined;
                }
            }

            Collider col = bat.GetComponent<Collider>();
            if (col != null)
            {
                return col.bounds;
            }
            return new Bounds(bat.transform.position, new Vector3(0.18f, 0.08f, 0.18f));
        }

        public static void RegisterCableNode(DeckCableNode node)
        {
            if (node == null || CableNodes.Contains(node))
            {
                return;
            }
            CableNodes.Add(node);
            RefreshAllCableVisuals();
            RecalculatePowerGrid(0f);
        }

        public static void UnregisterCableNode(DeckCableNode node)
        {
            if (node == null)
            {
                return;
            }
            CableNodes.Remove(node);
            PowerEndpoint ep = PowerEndpoint.FromCableNode(node);
            TrippedEndpoints.Remove(ep);
            DisconnectAllFrom(ep);
            RefreshAllCableVisuals();
            RecalculatePowerGrid(0f);
        }

        public static void RegisterGenerator(PrototypeGeneratorAnimator gen)
        {
            if (gen == null || Generators.Contains(gen))
            {
                return;
            }
            Generators.Add(gen);
            RefreshAllCableVisuals();
            RecalculatePowerGrid(0f);
        }

        public static void UnregisterGenerator(PrototypeGeneratorAnimator gen)
        {
            if (gen == null)
            {
                return;
            }
            Generators.Remove(gen);
            PowerEndpoint ep = PowerEndpoint.FromGenerator(gen);
            TrippedEndpoints.Remove(ep);
            DisconnectAllFrom(ep);
            RefreshAllCableVisuals();
            RecalculatePowerGrid(0f);
        }

        public static void RegisterBatteryBank(BatteryBankNode bank)
        {
            if (bank == null || BatteryBanks.Contains(bank))
            {
                return;
            }
            BatteryBanks.Add(bank);
            RefreshAllCableVisuals();
            RecalculatePowerGrid(0f);
        }

        public static void UnregisterBatteryBank(BatteryBankNode bank)
        {
            if (bank == null)
            {
                return;
            }
            BatteryBanks.Remove(bank);
            PowerEndpoint ep = PowerEndpoint.FromBatteryBank(bank);
            TrippedEndpoints.Remove(ep);
            DisconnectAllFrom(ep);
            RefreshAllCableVisuals();
            RecalculatePowerGrid(0f);
        }

        public static void RegisterIndustrialLamp(IndustrialLampNode lamp)
        {
            if (lamp == null || IndustrialLamps.Contains(lamp))
            {
                return;
            }
            IndustrialLamps.Add(lamp);
            RefreshAllCableVisuals();
            RecalculatePowerGrid(0f);
        }

        public static void UnregisterIndustrialLamp(IndustrialLampNode lamp)
        {
            if (lamp == null)
            {
                return;
            }
            IndustrialLamps.Remove(lamp);
            PowerEndpoint ep = PowerEndpoint.FromIndustrialLamp(lamp);
            TrippedEndpoints.Remove(ep);
            DisconnectAllFrom(ep);
            RefreshAllCableVisuals();
            RecalculatePowerGrid(0f);
        }

        public static void RegisterElectricEngine(ElectricEngineNode engine)
        {
            if (engine == null || ElectricEngines.Contains(engine))
            {
                return;
            }
            ElectricEngines.Add(engine);
            RefreshAllCableVisuals();
            RecalculatePowerGrid(0f);
        }

        public static void UnregisterElectricEngine(ElectricEngineNode engine)
        {
            if (engine == null)
            {
                return;
            }
            ElectricEngines.Remove(engine);
            PowerEndpoint ep = PowerEndpoint.FromElectricEngine(engine);
            TrippedEndpoints.Remove(ep);
            DisconnectAllFrom(ep);
            RefreshAllCableVisuals();
            RecalculatePowerGrid(0f);
        }

        public static void RegisterToolChargingStation(ToolChargingStationNode station)
        {
            if (station == null || ToolChargingStations.Contains(station))
            {
                return;
            }
            ToolChargingStations.Add(station);
            RefreshAllCableVisuals();
            RecalculatePowerGrid(0f);
        }

        public static void UnregisterToolChargingStation(ToolChargingStationNode station)
        {
            if (station == null)
            {
                return;
            }
            ToolChargingStations.Remove(station);
            PowerEndpoint ep = PowerEndpoint.FromToolChargingStation(station);
            TrippedEndpoints.Remove(ep);
            DisconnectAllFrom(ep);
            RefreshAllCableVisuals();
            RecalculatePowerGrid(0f);
        }

        public static void RegisterProcessor(IndustrialProcessorNode processor)
        {
            if (processor == null || Processors.Contains(processor))
            {
                return;
            }
            Processors.Add(processor);
            RefreshAllCableVisuals();
            RecalculatePowerGrid(0f);
        }

        public static void UnregisterProcessor(IndustrialProcessorNode processor)
        {
            if (processor == null)
            {
                return;
            }
            Processors.Remove(processor);
            PowerEndpoint ep = PowerEndpoint.FromProcessor(processor);
            TrippedEndpoints.Remove(ep);
            DisconnectAllFrom(ep);
            RefreshAllCableVisuals();
            RecalculatePowerGrid(0f);
        }

        public static void RegisterPhasedArrayRadar(PhasedArrayRadarNode radar)
        {
            if (radar == null || PhasedArrayRadars.Contains(radar))
            {
                return;
            }
            PhasedArrayRadars.Add(radar);
            RefreshAllCableVisuals();
            RecalculatePowerGrid(0f);
        }

        public static void UnregisterPhasedArrayRadar(PhasedArrayRadarNode radar)
        {
            if (radar == null)
            {
                return;
            }
            PhasedArrayRadars.Remove(radar);
            PowerEndpoint ep = PowerEndpoint.FromPhasedArrayRadar(radar);
            TrippedEndpoints.Remove(ep);
            DisconnectAllFrom(ep);
            RefreshAllCableVisuals();
            RecalculatePowerGrid(0f);
        }

        public static void RegisterCationCannon(CationCannonNode cannon)
        {
            if (cannon == null || CationCannons.Contains(cannon))
            {
                return;
            }
            CationCannons.Add(cannon);
            RefreshAllCableVisuals();
            RecalculatePowerGrid(0f);
        }

        public static void UnregisterCationCannon(CationCannonNode cannon)
        {
            if (cannon == null)
            {
                return;
            }
            CationCannons.Remove(cannon);
            PowerEndpoint ep = PowerEndpoint.FromCationCannon(cannon);
            TrippedEndpoints.Remove(ep);
            DisconnectAllFrom(ep);
            RefreshAllCableVisuals();
            RecalculatePowerGrid(0f);
        }

        public static void RegisterRadarTerminal(RadarTerminalNode terminal)
        {
            if (terminal == null || RadarTerminals.Contains(terminal))
            {
                return;
            }
            RadarTerminals.Add(terminal);
            RefreshAllCableVisuals();
            RecalculatePowerGrid(0f);
        }

        public static void UnregisterRadarTerminal(RadarTerminalNode terminal)
        {
            if (terminal == null)
            {
                return;
            }
            RadarTerminals.Remove(terminal);
            PowerEndpoint ep = PowerEndpoint.FromRadarTerminal(terminal);
            TrippedEndpoints.Remove(ep);
            DisconnectAllFrom(ep);
            RefreshAllCableVisuals();
            RecalculatePowerGrid(0f);
        }

        public static bool IsBatteryPowered(Battery battery)
        {
            return battery != null && PoweredBatteries.Contains(battery);
        }

        public static bool IsBatteryTripped(Battery battery)
        {
            return battery != null && TrippedBatteries.Contains(battery);
        }

        public static bool HasAnyWire(PowerEndpoint endpoint)
        {
            for (int i = 0; i < Links.Count; i++)
            {
                if (Links[i].Involves(endpoint))
                {
                    return true;
                }
            }
            return false;
        }

        public static bool Connect(PowerEndpoint a, PowerEndpoint b, out string message)
        {
            message = string.Empty;
            if (!a.IsValid || !b.IsValid)
            {
                message = "连接失败：目标端点无效";
                return false;
            }
            if (a.Equals(b))
            {
                message = "不能连接到同一个端点";
                return false;
            }

            float dist = Vector3.Distance(a.GetWorldCenter(), b.GetWorldCenter());
            if (dist > MaxConnectorLength)
            {
                message = string.Format("超出末端连接头长度（{0:0.1}m > {1:0}m），请先铺设电缆靠近设备", dist, MaxConnectorLength);
                return false;
            }

            for (int i = 0; i < Links.Count; i++)
            {
                if (Links[i].Connects(a, b))
                {
                    message = "这两个端点之间已经安装了连接头";
                    return false;
                }
            }

            Transform parent = null;
            if (SingletonGeneric<GameManager>.Singleton != null)
            {
                parent = SingletonGeneric<GameManager>.Singleton.lockedPivot;
            }

            PowerWireVisual visual = PowerWireVisual.CreatePermanent(parent, a, b);
            PowerWireLink link = new PowerWireLink();
            link.EndpointA = a;
            link.EndpointB = b;
            link.Visual = visual;
            Links.Add(link);

            RefreshAllCableVisuals();
            RecalculatePowerGrid(0f);

            message = string.Format("连接头已接入：{0} ↔ {1}", a.GetDisplayName(), b.GetDisplayName());
            if (IndustrialRaftPlugin.Log != null)
            {
                IndustrialRaftPlugin.Log.LogInfo("[IndustrialRaft] " + message);
            }
            return true;
        }

        public static int DisconnectAllFrom(PowerEndpoint endpoint)
        {
            int removed = 0;
            for (int i = Links.Count - 1; i >= 0; i--)
            {
                if (Links[i].Involves(endpoint))
                {
                    if (Links[i].Visual != null)
                    {
                        UnityEngine.Object.Destroy(Links[i].Visual.gameObject);
                    }
                    Links.RemoveAt(i);
                    removed++;
                }
            }

            if (removed > 0)
            {
                RefreshAllCableVisuals();
                RecalculatePowerGrid(0f);
            }
            return removed;
        }

        /// <summary>
        /// 合闸复位指定端点所在的跳闸电网；若合闸瞬间仍然过载会立即再次跳闸并提示电力缺口。
        /// </summary>
        public static bool TryResetBreaker(PowerEndpoint endpoint, out string message)
        {
            message = string.Empty;
            if (!endpoint.IsValid)
            {
                message = "无效的电网节点";
                return false;
            }

            Dictionary<PowerEndpoint, List<PowerEndpoint>> adj = BuildAdjacencyGraph();
            List<PowerEndpoint> component = CollectComponent(adj, endpoint);

            bool wasTripped = false;
            for (int i = 0; i < component.Count; i++)
            {
                if (TrippedEndpoints.Remove(component[i]))
                {
                    wasTripped = true;
                }
            }
            if (TrippedEndpoints.Remove(endpoint))
            {
                wasTripped = true;
            }

            RecalculatePowerGrid(0f);

            PowerGridNetworkState state = GetNetworkState(endpoint);
            if (state != null && state.IsTripped)
            {
                message = string.Format("⚡ 合闸失败：仍然过载（耗电 {0:0}W > 发电 {1:0}W），请关闭部分设备或增加发电",
                    state.DemandW, state.GenerationW);
                return false;
            }

            if (state != null)
            {
                if (wasTripped)
                {
                    message = string.Format("已合闸恢复供电：发电 {0:0}W | 当前耗电 {1:0}W",
                        state.GenerationW, state.ConsumedW);
                }
                else
                {
                    int pct = state.GenerationW > 0f ? Mathf.RoundToInt(Mathf.Clamp01(state.LoadRatio) * 100f) : 0;
                    message = string.Format("电网正常：发电 {0:0}W | 耗电 {1:0}W ({2}%) | 运行设备 {3}/{4}",
                        state.GenerationW, state.ConsumedW, pct, state.ActiveConsumerCount, state.TotalConsumerCount);
                }
            }
            else
            {
                message = "当前节点未接入有效电网";
            }

            return true;
        }

        public static void ClearAll()
        {
            for (int i = 0; i < Links.Count; i++)
            {
                if (Links[i].Visual != null)
                {
                    UnityEngine.Object.Destroy(Links[i].Visual.gameObject);
                }
            }
            Links.Clear();
            CableNodes.Clear();
            Generators.Clear();
            BatteryBanks.Clear();
            IndustrialLamps.Clear();
            ElectricEngines.Clear();
            ToolChargingStations.Clear();
            Processors.Clear();
            PhasedArrayRadars.Clear();
            CationCannons.Clear();
            RadarTerminals.Clear();
            PoweredBatteries.Clear();
            TrippedBatteries.Clear();
            PreviouslyLitBatteries.Clear();
            TrippedEndpoints.Clear();
            EndpointNetworkStates.Clear();
            ChargerFuelUseAccumulator.Clear();
        }

        public static void Tick()
        {
            if (_tripToastCooldown > 0f)
            {
                _tripToastCooldown -= Time.deltaTime;
            }

            _recalcTimer += Time.deltaTime;
            if (_recalcTimer < 0.2f)
            {
                return;
            }
            float dt = _recalcTimer;
            _recalcTimer = 0f;

            bool pruned = false;
            for (int i = CableNodes.Count - 1; i >= 0; i--)
            {
                if (CableNodes[i] == null)
                {
                    CableNodes.RemoveAt(i);
                    pruned = true;
                }
            }
            for (int i = Generators.Count - 1; i >= 0; i--)
            {
                if (Generators[i] == null)
                {
                    Generators.RemoveAt(i);
                    pruned = true;
                }
            }
            for (int i = BatteryBanks.Count - 1; i >= 0; i--)
            {
                if (BatteryBanks[i] == null)
                {
                    BatteryBanks.RemoveAt(i);
                    pruned = true;
                }
            }
            for (int i = IndustrialLamps.Count - 1; i >= 0; i--)
            {
                if (IndustrialLamps[i] == null)
                {
                    IndustrialLamps.RemoveAt(i);
                    pruned = true;
                }
            }
            for (int i = ElectricEngines.Count - 1; i >= 0; i--)
            {
                if (ElectricEngines[i] == null)
                {
                    ElectricEngines.RemoveAt(i);
                    pruned = true;
                }
            }
            for (int i = ToolChargingStations.Count - 1; i >= 0; i--)
            {
                if (ToolChargingStations[i] == null)
                {
                    ToolChargingStations.RemoveAt(i);
                    pruned = true;
                }
            }

            for (int i = Processors.Count - 1; i >= 0; i--)
            {
                if (Processors[i] == null)
                {
                    Processors.RemoveAt(i);
                    pruned = true;
                }
            }
            for (int i = PhasedArrayRadars.Count - 1; i >= 0; i--)
            {
                if (PhasedArrayRadars[i] == null)
                {
                    PhasedArrayRadars.RemoveAt(i);
                    pruned = true;
                }
            }
            for (int i = CationCannons.Count - 1; i >= 0; i--)
            {
                if (CationCannons[i] == null)
                {
                    CationCannons.RemoveAt(i);
                    pruned = true;
                }
            }
            for (int i = RadarTerminals.Count - 1; i >= 0; i--)
            {
                if (RadarTerminals[i] == null)
                {
                    RadarTerminals.RemoveAt(i);
                    pruned = true;
                }
            }
            for (int i = Links.Count - 1; i >= 0; i--)
            {
                if (!Links[i].EndpointA.IsValid || !Links[i].EndpointB.IsValid)
                {
                    if (Links[i].Visual != null)
                    {
                        UnityEngine.Object.Destroy(Links[i].Visual.gameObject);
                    }
                    Links.RemoveAt(i);
                    pruned = true;
                }
            }

            if (pruned)
            {
                RefreshAllCableVisuals();
            }

            RecalculatePowerGrid(dt);
        }

        private static Vector3 WorldToRaftLocal(Vector3 worldPos)
        {
            if (SingletonGeneric<GameManager>.Singleton != null && SingletonGeneric<GameManager>.Singleton.lockedPivot != null)
            {
                return SingletonGeneric<GameManager>.Singleton.lockedPivot.InverseTransformPoint(worldPos);
            }
            return worldPos;
        }

        private static bool AreRaftNeighbors(Vector3 worldPosA, Vector3 worldPosB, bool isGeneratorLink)
        {
            Vector3 delta = WorldToRaftLocal(worldPosB) - WorldToRaftLocal(worldPosA);
            float ax = Mathf.Abs(delta.x);
            float ay = Mathf.Abs(delta.y);
            float az = Mathf.Abs(delta.z);
            float horizDist = Mathf.Sqrt(ax * ax + az * az);

            if (ay < 0.55f)
            {
                if ((ax > 0.70f && ax < 1.95f && az < 0.55f)
                    || (az > 0.70f && az < 1.95f && ax < 0.55f))
                {
                    return true;
                }
            }

            if (horizDist < 0.65f && ay > 0.55f && ay < 2.75f)
            {
                return true;
            }

            if (!isGeneratorLink && horizDist > 0.35f && horizDist < 1.15f && ay > 0.20f && ay < 1.50f)
            {
                return true;
            }

            return false;
        }

        private static Vector3 GetApplianceCableBasePosition(Transform t)
        {
            return t.position + t.up * DeckCableNode.CableCenterHeight;
        }

        /// <summary>
        /// 为任意可自动并网的电器/机器寻找最近的有效甲板电缆节点：
        /// 同层电缆不再受 0.70m 下限与正交走廊限制，按真实三维欧氏距离选取最近节点（同层优先于跨层）。
        /// </summary>
        private static DeckCableNode FindNearestCableNodeForAppliance(Vector3 applianceBaseWorldPos)
        {
            Vector3 appLocal = WorldToRaftLocal(applianceBaseWorldPos);
            DeckCableNode bestNode = null;
            float bestScore = float.MaxValue;

            for (int i = 0; i < CableNodes.Count; i++)
            {
                DeckCableNode node = CableNodes[i];
                if (node == null || !node.IsPlaced)
                {
                    continue;
                }

                Vector3 nodeLocal = WorldToRaftLocal(node.GetCableCenterWorldPosition());
                Vector3 delta = appLocal - nodeLocal;
                float ay = Mathf.Abs(delta.y);
                float horizSq = delta.x * delta.x + delta.z * delta.z;
                float horizDist = Mathf.Sqrt(horizSq);

                bool sameFloorEligible = ay < 0.55f && horizDist <= MaxApplianceAutoConnectHorizDist;
                bool verticalEligible = horizDist < 0.65f && ay >= 0.55f && ay < 2.75f;

                if (!sameFloorEligible && !verticalEligible)
                {
                    continue;
                }

                float distSq = horizSq + delta.y * delta.y;
                float score = sameFloorEligible ? distSq : (100f + distSq);
                if (score < bestScore)
                {
                    bestScore = score;
                    bestNode = node;
                }
            }

            return bestNode;
        }

        private static void AddApplianceArmTarget(
            Dictionary<DeckCableNode, List<CableArmTarget>> map,
            DeckCableNode cableNode,
            Vector3 targetWorldPos)
        {
            if (cableNode == null)
            {
                return;
            }
            List<CableArmTarget> list;
            if (!map.TryGetValue(cableNode, out list))
            {
                list = new List<CableArmTarget>();
                map[cableNode] = list;
            }
            list.Add(new CableArmTarget(targetWorldPos, true));
        }

        public static void RefreshAllCableVisuals()
        {
            Dictionary<DeckCableNode, List<CableArmTarget>> applianceArmsByCable =
                new Dictionary<DeckCableNode, List<CableArmTarget>>();

            for (int g = 0; g < Generators.Count; g++)
            {
                if (Generators[g] == null)
                {
                    continue;
                }
                Vector3 genBasePos = GetApplianceCableBasePosition(Generators[g].transform);
                AddApplianceArmTarget(applianceArmsByCable, FindNearestCableNodeForAppliance(genBasePos), genBasePos);
            }

            for (int b = 0; b < BatteryBanks.Count; b++)
            {
                if (BatteryBanks[b] == null || !BatteryBanks[b].IsPlaced)
                {
                    continue;
                }
                Vector3 bankBasePos = GetApplianceCableBasePosition(BatteryBanks[b].transform);
                AddApplianceArmTarget(applianceArmsByCable, FindNearestCableNodeForAppliance(bankBasePos), bankBasePos);
            }

            for (int l = 0; l < IndustrialLamps.Count; l++)
            {
                if (IndustrialLamps[l] == null || !IndustrialLamps[l].IsPlaced)
                {
                    continue;
                }
                Vector3 lampBasePos = GetApplianceCableBasePosition(IndustrialLamps[l].transform);
                AddApplianceArmTarget(applianceArmsByCable, FindNearestCableNodeForAppliance(lampBasePos), lampBasePos);
            }

            for (int e = 0; e < ElectricEngines.Count; e++)
            {
                if (ElectricEngines[e] == null || !ElectricEngines[e].IsPlaced)
                {
                    continue;
                }
                Vector3 engineBasePos = ElectricEngines[e].GetJunctionCableBasePosition();
                AddApplianceArmTarget(applianceArmsByCable, FindNearestCableNodeForAppliance(engineBasePos), engineBasePos);
            }

            for (int s = 0; s < ToolChargingStations.Count; s++)
            {
                if (ToolChargingStations[s] == null || !ToolChargingStations[s].IsPlaced)
                {
                    continue;
                }
                Vector3 stationBasePos = GetApplianceCableBasePosition(ToolChargingStations[s].transform);
                AddApplianceArmTarget(applianceArmsByCable, FindNearestCableNodeForAppliance(stationBasePos), stationBasePos);
            }

            for (int p = 0; p < Processors.Count; p++)
            {
                if (Processors[p] == null || !Processors[p].IsPlaced)
                {
                    continue;
                }
                Vector3 procBasePos = Processors[p].GetCableBaseWorldPosition();
                AddApplianceArmTarget(applianceArmsByCable, FindNearestCableNodeForAppliance(procBasePos), procBasePos);
            }

            for (int r = 0; r < PhasedArrayRadars.Count; r++)
            {
                if (PhasedArrayRadars[r] == null || !PhasedArrayRadars[r].IsPlaced)
                {
                    continue;
                }
                Vector3 radarBasePos = PhasedArrayRadars[r].GetCableBaseWorldPosition();
                AddApplianceArmTarget(applianceArmsByCable, FindNearestCableNodeForAppliance(radarBasePos), radarBasePos);
            }

            for (int c = 0; c < CationCannons.Count; c++)
            {
                if (CationCannons[c] == null || !CationCannons[c].IsPlaced)
                {
                    continue;
                }
                Vector3 cannonBasePos = CationCannons[c].GetCableBaseWorldPosition();
                AddApplianceArmTarget(applianceArmsByCable, FindNearestCableNodeForAppliance(cannonBasePos), cannonBasePos);
            }

            for (int t = 0; t < RadarTerminals.Count; t++)
            {
                if (RadarTerminals[t] == null || !RadarTerminals[t].IsPlaced)
                {
                    continue;
                }
                Vector3 termBasePos = RadarTerminals[t].GetCableBaseWorldPosition();
                AddApplianceArmTarget(applianceArmsByCable, FindNearestCableNodeForAppliance(termBasePos), termBasePos);
            }

            for (int i = 0; i < CableNodes.Count; i++)
            {
                DeckCableNode node = CableNodes[i];
                if (node == null || !node.IsPlaced)
                {
                    continue;
                }

                List<CableArmTarget> neighborTargets = new List<CableArmTarget>();
                Vector3 myPos = node.GetCableCenterWorldPosition();

                for (int j = 0; j < CableNodes.Count; j++)
                {
                    if (i == j || CableNodes[j] == null || !CableNodes[j].IsPlaced)
                    {
                        continue;
                    }
                    Vector3 otherPos = CableNodes[j].GetCableCenterWorldPosition();
                    if (AreRaftNeighbors(myPos, otherPos, false))
                    {
                        neighborTargets.Add(new CableArmTarget(otherPos, false));
                    }
                }

                List<CableArmTarget> appArms;
                if (applianceArmsByCable.TryGetValue(node, out appArms))
                {
                    neighborTargets.AddRange(appArms);
                }

                bool hasConnector = HasAnyWire(PowerEndpoint.FromCableNode(node));
                node.ApplyNeighborTopology(neighborTargets, hasConnector);
            }
        }

        private static Dictionary<PowerEndpoint, List<PowerEndpoint>> BuildAdjacencyGraph()
        {
            Dictionary<PowerEndpoint, List<PowerEndpoint>> adj = new Dictionary<PowerEndpoint, List<PowerEndpoint>>();

            for (int i = 0; i < CableNodes.Count; i++)
            {
                DeckCableNode nodeA = CableNodes[i];
                if (nodeA == null || !nodeA.IsPlaced) continue;
                PowerEndpoint epA = PowerEndpoint.FromCableNode(nodeA);
                EnsureNode(adj, epA);
                Vector3 posA = nodeA.GetCableCenterWorldPosition();

                for (int j = i + 1; j < CableNodes.Count; j++)
                {
                    DeckCableNode nodeB = CableNodes[j];
                    if (nodeB == null || !nodeB.IsPlaced) continue;
                    if (AreRaftNeighbors(posA, nodeB.GetCableCenterWorldPosition(), false))
                    {
                        PowerEndpoint epB = PowerEndpoint.FromCableNode(nodeB);
                        AddEdge(adj, epA, epB);
                        AddEdge(adj, epB, epA);
                    }
                }
            }

            for (int g = 0; g < Generators.Count; g++)
            {
                PrototypeGeneratorAnimator gen = Generators[g];
                if (gen == null) continue;
                DeckCableNode nearest = FindNearestCableNodeForAppliance(GetApplianceCableBasePosition(gen.transform));
                if (nearest != null)
                {
                    PowerEndpoint epCable = PowerEndpoint.FromCableNode(nearest);
                    PowerEndpoint epGen = PowerEndpoint.FromGenerator(gen);
                    AddEdge(adj, epCable, epGen);
                    AddEdge(adj, epGen, epCable);
                }
            }

            for (int b = 0; b < BatteryBanks.Count; b++)
            {
                BatteryBankNode bank = BatteryBanks[b];
                if (bank == null || !bank.IsPlaced) continue;
                DeckCableNode nearest = FindNearestCableNodeForAppliance(GetApplianceCableBasePosition(bank.transform));
                if (nearest != null)
                {
                    PowerEndpoint epCable = PowerEndpoint.FromCableNode(nearest);
                    PowerEndpoint epBank = PowerEndpoint.FromBatteryBank(bank);
                    AddEdge(adj, epCable, epBank);
                    AddEdge(adj, epBank, epCable);
                }
            }

            for (int l = 0; l < IndustrialLamps.Count; l++)
            {
                IndustrialLampNode lamp = IndustrialLamps[l];
                if (lamp == null || !lamp.IsPlaced) continue;
                DeckCableNode nearest = FindNearestCableNodeForAppliance(GetApplianceCableBasePosition(lamp.transform));
                if (nearest != null)
                {
                    PowerEndpoint epCable = PowerEndpoint.FromCableNode(nearest);
                    PowerEndpoint epLamp = PowerEndpoint.FromIndustrialLamp(lamp);
                    AddEdge(adj, epCable, epLamp);
                    AddEdge(adj, epLamp, epCable);
                }
            }

            for (int e = 0; e < ElectricEngines.Count; e++)
            {
                ElectricEngineNode engine = ElectricEngines[e];
                if (engine == null || !engine.IsPlaced) continue;
                DeckCableNode nearest = FindNearestCableNodeForAppliance(engine.GetJunctionCableBasePosition());
                if (nearest != null)
                {
                    PowerEndpoint epCable = PowerEndpoint.FromCableNode(nearest);
                    PowerEndpoint epEngine = PowerEndpoint.FromElectricEngine(engine);
                    AddEdge(adj, epCable, epEngine);
                    AddEdge(adj, epEngine, epCable);
                }
            }

            for (int s = 0; s < ToolChargingStations.Count; s++)
            {
                ToolChargingStationNode station = ToolChargingStations[s];
                if (station == null || !station.IsPlaced) continue;
                DeckCableNode nearest = FindNearestCableNodeForAppliance(GetApplianceCableBasePosition(station.transform));
                if (nearest != null)
                {
                    PowerEndpoint epCable = PowerEndpoint.FromCableNode(nearest);
                    PowerEndpoint epStation = PowerEndpoint.FromToolChargingStation(station);
                    AddEdge(adj, epCable, epStation);
                    AddEdge(adj, epStation, epCable);
                }
            }

            for (int p = 0; p < Processors.Count; p++)
            {
                IndustrialProcessorNode proc = Processors[p];
                if (proc == null || !proc.IsPlaced) continue;
                DeckCableNode nearest = FindNearestCableNodeForAppliance(proc.GetCableBaseWorldPosition());
                if (nearest != null)
                {
                    PowerEndpoint epCable = PowerEndpoint.FromCableNode(nearest);
                    PowerEndpoint epProc = PowerEndpoint.FromProcessor(proc);
                    AddEdge(adj, epCable, epProc);
                    AddEdge(adj, epProc, epCable);
                }
            }

            for (int r = 0; r < PhasedArrayRadars.Count; r++)
            {
                PhasedArrayRadarNode radar = PhasedArrayRadars[r];
                if (radar == null || !radar.IsPlaced) continue;
                DeckCableNode nearest = FindNearestCableNodeForAppliance(radar.GetCableBaseWorldPosition());
                if (nearest != null)
                {
                    PowerEndpoint epCable = PowerEndpoint.FromCableNode(nearest);
                    PowerEndpoint epRadar = PowerEndpoint.FromPhasedArrayRadar(radar);
                    AddEdge(adj, epCable, epRadar);
                    AddEdge(adj, epRadar, epCable);
                }
            }

            for (int c = 0; c < CationCannons.Count; c++)
            {
                CationCannonNode cannon = CationCannons[c];
                if (cannon == null || !cannon.IsPlaced) continue;
                DeckCableNode nearest = FindNearestCableNodeForAppliance(cannon.GetCableBaseWorldPosition());
                if (nearest != null)
                {
                    PowerEndpoint epCable = PowerEndpoint.FromCableNode(nearest);
                    PowerEndpoint epCannon = PowerEndpoint.FromCationCannon(cannon);
                    AddEdge(adj, epCable, epCannon);
                    AddEdge(adj, epCannon, epCable);
                }
            }

            for (int t = 0; t < RadarTerminals.Count; t++)
            {
                RadarTerminalNode term = RadarTerminals[t];
                if (term == null || !term.IsPlaced) continue;
                DeckCableNode nearest = FindNearestCableNodeForAppliance(term.GetCableBaseWorldPosition());
                if (nearest != null)
                {
                    PowerEndpoint epCable = PowerEndpoint.FromCableNode(nearest);
                    PowerEndpoint epTerm = PowerEndpoint.FromRadarTerminal(term);
                    AddEdge(adj, epCable, epTerm);
                    AddEdge(adj, epTerm, epCable);
                }
            }

            for (int i = 0; i < Links.Count; i++)
            {
                PowerWireLink l = Links[i];
                if (!l.EndpointA.IsValid || !l.EndpointB.IsValid)
                {
                    continue;
                }
                AddEdge(adj, l.EndpointA, l.EndpointB);
                AddEdge(adj, l.EndpointB, l.EndpointA);
            }

            return adj;
        }

        private static List<PowerEndpoint> CollectComponent(Dictionary<PowerEndpoint, List<PowerEndpoint>> adj, PowerEndpoint start)
        {
            List<PowerEndpoint> comp = new List<PowerEndpoint>();
            if (!adj.ContainsKey(start))
            {
                comp.Add(start);
                return comp;
            }

            Queue<PowerEndpoint> queue = new Queue<PowerEndpoint>();
            HashSet<PowerEndpoint> visited = new HashSet<PowerEndpoint>();
            visited.Add(start);
            queue.Enqueue(start);

            while (queue.Count > 0)
            {
                PowerEndpoint cur = queue.Dequeue();
                comp.Add(cur);
                List<PowerEndpoint> neighbors;
                if (adj.TryGetValue(cur, out neighbors))
                {
                    for (int i = 0; i < neighbors.Count; i++)
                    {
                        if (visited.Add(neighbors[i]))
                        {
                            queue.Enqueue(neighbors[i]);
                        }
                    }
                }
            }

            return comp;
        }

        public static void RecalculatePowerGrid()
        {
            RecalculatePowerGrid(0f);
        }

        public static void RecalculatePowerGrid(float dt)
        {
            // 先清理已经失效的跳闸引用
            PruneInvalidTrippedEndpoints();

            HashSet<Battery> prevPowered = new HashSet<Battery>(PoweredBatteries);
            PoweredBatteries.Clear();
            TrippedBatteries.Clear();
            EndpointNetworkStates.Clear();

            Dictionary<PowerEndpoint, List<PowerEndpoint>> adj = BuildAdjacencyGraph();
            HashSet<PowerEndpoint> globalVisited = new HashSet<PowerEndpoint>();
            HashSet<PrototypeGeneratorAnimator> handledGenerators = new HashSet<PrototypeGeneratorAnimator>();
            HashSet<BatteryBankNode> handledBanks = new HashSet<BatteryBankNode>();
            HashSet<IndustrialLampNode> handledLamps = new HashSet<IndustrialLampNode>();
            HashSet<ElectricEngineNode> handledEngines = new HashSet<ElectricEngineNode>();
            HashSet<ToolChargingStationNode> handledStations = new HashSet<ToolChargingStationNode>();
            HashSet<IndustrialProcessorNode> handledProcessors = new HashSet<IndustrialProcessorNode>();
            HashSet<PhasedArrayRadarNode> handledRadars = new HashSet<PhasedArrayRadarNode>();
            HashSet<CationCannonNode> handledCannons = new HashSet<CationCannonNode>();
            HashSet<RadarTerminalNode> handledTerminals = new HashSet<RadarTerminalNode>();

            foreach (PowerEndpoint root in adj.Keys)
            {
                if (!globalVisited.Add(root))
                {
                    continue;
                }

                // BFS 收集当前独立子网的全部端点
                List<PowerEndpoint> comp = new List<PowerEndpoint>();
                Queue<PowerEndpoint> queue = new Queue<PowerEndpoint>();
                queue.Enqueue(root);

                while (queue.Count > 0)
                {
                    PowerEndpoint cur = queue.Dequeue();
                    comp.Add(cur);
                    List<PowerEndpoint> neighbors;
                    if (adj.TryGetValue(cur, out neighbors))
                    {
                        for (int i = 0; i < neighbors.Count; i++)
                        {
                            if (globalVisited.Add(neighbors[i]))
                            {
                                queue.Enqueue(neighbors[i]);
                            }
                        }
                    }
                }

                EvaluateSubnetwork(comp, dt, handledGenerators, handledBanks, handledLamps, handledEngines, handledStations, handledProcessors, handledRadars, handledCannons, handledTerminals);
            }

            // 未连接任何电网的独立发电机，恢复单机遥测
            for (int i = 0; i < Generators.Count; i++)
            {
                PrototypeGeneratorAnimator gen = Generators[i];
                if (gen != null && !handledGenerators.Contains(gen))
                {
                    gen.SetGridLoadTelemetry(false, 0f, 0f, false);
                }
            }

            // 未连接任何电网的独立储电模块，交由本地 Update 维持独立自放电
            for (int i = 0; i < BatteryBanks.Count; i++)
            {
                BatteryBankNode bank = BatteryBanks[i];
                if (bank != null && !handledBanks.Contains(bank))
                {
                    bank.SetTelemetry(false, false, 0f, 0f, bank.StoredWh > 0.01f ? bank.selfDischargeW : 0f);
                }
            }

            // 未连接任何电网的独立电灯，保持无电状态
            for (int i = 0; i < IndustrialLamps.Count; i++)
            {
                IndustrialLampNode lamp = IndustrialLamps[i];
                if (lamp != null && !handledLamps.Contains(lamp))
                {
                    lamp.SetGridState(false, false);
                }
            }

            // 未连接任何电网的独立电动引擎，保持无电状态
            for (int i = 0; i < ElectricEngines.Count; i++)
            {
                ElectricEngineNode engine = ElectricEngines[i];
                if (engine != null && !handledEngines.Contains(engine))
                {
                    engine.SetGridState(false, false);
                }
            }

            // 未连接任何电网的独立工具充电站，保持无电状态
            for (int i = 0; i < ToolChargingStations.Count; i++)
            {
                ToolChargingStationNode station = ToolChargingStations[i];
                if (station != null && !handledStations.Contains(station))
                {
                    station.SetGridState(false, false);
                }
            }

            // 未连接任何电网的独立矿物加工机，保持无电状态
            for (int i = 0; i < Processors.Count; i++)
            {
                IndustrialProcessorNode proc = Processors[i];
                if (proc != null && !handledProcessors.Contains(proc))
                {
                    proc.SetGridState(false, false);
                }
            }

            // 未连接任何电网的独立相控阵雷达，保持无电状态
            for (int i = 0; i < PhasedArrayRadars.Count; i++)
            {
                PhasedArrayRadarNode radar = PhasedArrayRadars[i];
                if (radar != null && !handledRadars.Contains(radar))
                {
                    radar.SetGridState(false, false);
                }
            }

            // 未连接任何电网的独立舰载阳离子炮，保持无电状态
            for (int i = 0; i < CationCannons.Count; i++)
            {
                CationCannonNode cannon = CationCannons[i];
                if (cannon != null && !handledCannons.Contains(cannon))
                {
                    cannon.SetGridState(false, false);
                }
            }

            // 未连接任何电网的独立相控阵雷达终端，保持无电状态
            for (int i = 0; i < RadarTerminals.Count; i++)
            {
                RadarTerminalNode term = RadarTerminals[i];
                if (term != null && !handledTerminals.Contains(term))
                {
                    term.SetGridState(false, false);
                }
            }

            // 若某个之前由电网供电的空电池槽现在失去供电（断电或跳闸），立即强制关停其开关状态
            foreach (Battery bat in prevPowered)
            {
                if (bat != null && !PoweredBatteries.Contains(bat) && bat.BatterySlotIsEmpty && bat.On)
                {
                    bat.On = false;
                }
            }

            SyncBatteryIndicatorLights();
        }

        private static void EvaluateSubnetwork(
            List<PowerEndpoint> comp,
            float dt,
            HashSet<PrototypeGeneratorAnimator> handledGenerators,
            HashSet<BatteryBankNode> handledBanks,
            HashSet<IndustrialLampNode> handledLamps,
            HashSet<ElectricEngineNode> handledEngines,
            HashSet<ToolChargingStationNode> handledStations,
            HashSet<IndustrialProcessorNode> handledProcessors,
            HashSet<PhasedArrayRadarNode> handledRadars,
            HashSet<CationCannonNode> handledCannons,
            HashSet<RadarTerminalNode> handledTerminals)
        {
            PowerGridNetworkState state = new PowerGridNetworkState();
            List<PowerEndpoint> generatorEndpoints = new List<PowerEndpoint>();
            List<float> generatorOutputs = new List<float>();
            List<Battery> consumerBatteries = new List<Battery>();
            List<DeckCableNode> cableNodes = new List<DeckCableNode>();
            List<BatteryBankNode> batteryBanks = new List<BatteryBankNode>();
            List<IndustrialLampNode> industrialLamps = new List<IndustrialLampNode>();
            List<ElectricEngineNode> electricEngines = new List<ElectricEngineNode>();
            List<ToolChargingStationNode> chargingStations = new List<ToolChargingStationNode>();
            List<IndustrialProcessorNode> processors = new List<IndustrialProcessorNode>();
            List<PhasedArrayRadarNode> radars = new List<PhasedArrayRadarNode>();
            List<CationCannonNode> cannons = new List<CationCannonNode>();
            List<RadarTerminalNode> terminals = new List<RadarTerminalNode>();

            float totalMaxDischargeW = 0f;
            float totalMaxChargeW = 0f;
            bool alreadyTripped = false;

            for (int i = 0; i < comp.Count; i++)
            {
                PowerEndpoint ep = comp[i];
                if (TrippedEndpoints.Contains(ep))
                {
                    alreadyTripped = true;
                }

                if (ep.Kind == PowerEndpointKind.DeckCable && ep.CableNode != null)
                {
                    cableNodes.Add(ep.CableNode);
                    continue;
                }

                if (ep.Kind == PowerEndpointKind.BatteryBank && ep.BatteryBank != null && ep.BatteryBank.IsPlaced)
                {
                    BatteryBankNode bank = ep.BatteryBank;
                    batteryBanks.Add(bank);
                    state.TotalStoredWh += bank.StoredWh;
                    state.TotalCapacityWh += bank.capacityWh;
                    totalMaxDischargeW += bank.GetAvailableDischargeW();
                    totalMaxChargeW += bank.GetRequestedChargeW();
                    continue;
                }

                if (ep.Kind == PowerEndpointKind.IndustrialLamp && ep.IndustrialLamp != null && ep.IndustrialLamp.IsPlaced)
                {
                    IndustrialLampNode lamp = ep.IndustrialLamp;
                    industrialLamps.Add(lamp);
                    state.TotalConsumerCount++;
                    if (lamp.IsDemandingPower)
                    {
                        state.DemandW += IndustrialLampNode.RatedPowerW;
                        state.ActiveConsumerCount++;
                    }
                    continue;
                }

                if (ep.Kind == PowerEndpointKind.ElectricEngine && ep.ElectricEngine != null && ep.ElectricEngine.IsPlaced)
                {
                    ElectricEngineNode engine = ep.ElectricEngine;
                    electricEngines.Add(engine);
                    state.TotalConsumerCount++;
                    if (engine.IsDemandingPower)
                    {
                        state.DemandW += ElectricEngineNode.RatedPowerW;
                        state.ActiveConsumerCount++;
                    }
                    continue;
                }

                if (ep.Kind == PowerEndpointKind.ToolChargingStation && ep.ToolChargingStation != null && ep.ToolChargingStation.IsPlaced)
                {
                    ToolChargingStationNode station = ep.ToolChargingStation;
                    chargingStations.Add(station);
                    state.TotalConsumerCount++;
                    if (station.IsDemandingPower)
                    {
                        state.DemandW += ToolChargingStationNode.RatedPowerW;
                        state.ActiveConsumerCount++;
                    }
                    continue;
                }

                if (ep.Kind == PowerEndpointKind.Processor && ep.Processor != null && ep.Processor.IsPlaced)
                {
                    IndustrialProcessorNode proc = ep.Processor;
                    processors.Add(proc);
                    state.TotalConsumerCount++;
                    if (proc.IsDemandingPower)
                    {
                        state.DemandW += proc.EffectiveDemandPowerW;
                        state.ActiveConsumerCount++;
                    }
                    continue;
                }

                if (ep.Kind == PowerEndpointKind.PhasedArrayRadar && ep.PhasedArrayRadar != null && ep.PhasedArrayRadar.IsPlaced)
                {
                    PhasedArrayRadarNode radar = ep.PhasedArrayRadar;
                    radars.Add(radar);
                    state.TotalConsumerCount++;
                    if (radar.IsDemandingPower)
                    {
                        state.DemandW += PhasedArrayRadarNode.RatedPowerW;
                        state.ActiveConsumerCount++;
                    }
                    continue;
                }

                if (ep.Kind == PowerEndpointKind.CationCannon && ep.CationCannon != null && ep.CationCannon.IsPlaced)
                {
                    CationCannonNode cannon = ep.CationCannon;
                    cannons.Add(cannon);
                    state.TotalConsumerCount++;
                    if (cannon.IsDemandingPower)
                    {
                        state.DemandW += cannon.EffectiveDemandPowerW;
                        state.ActiveConsumerCount++;
                    }
                    continue;
                }

                if (ep.Kind == PowerEndpointKind.RadarTerminal && ep.RadarTerminal != null && ep.RadarTerminal.IsPlaced)
                {
                    RadarTerminalNode term = ep.RadarTerminal;
                    terminals.Add(term);
                    state.TotalConsumerCount++;
                    if (term.IsDemandingPower)
                    {
                        state.DemandW += RadarTerminalNode.RatedPowerW;
                        state.ActiveConsumerCount++;
                    }
                    continue;
                }

                if (PowerRatings.IsGeneratorEndpoint(ep))
                {
                    state.HasAnyGenerator = true;
                    float ratedMaxW;
                    float outW = PowerRatings.GetGeneratorOutputW(ep, out ratedMaxW);
                    generatorEndpoints.Add(ep);
                    generatorOutputs.Add(outW);
                    if (outW > 0.01f)
                    {
                        state.GenerationW += outW;
                        state.ActiveGeneratorCount++;
                    }
                    continue;
                }

                if (ep.Kind == PowerEndpointKind.Battery && ep.Battery != null)
                {
                    consumerBatteries.Add(ep.Battery);
                    state.TotalConsumerCount++;

                    float ratedW;
                    bool demanding;
                    string machineName;
                    PowerRatings.EvaluateConsumer(ep.Battery, out ratedW, out demanding, out machineName);
                    if (demanding)
                    {
                        state.DemandW += ratedW;
                        state.ActiveConsumerCount++;
                    }
                }
            }

            float totalAvailableSupplyW = state.GenerationW + totalMaxDischargeW;

            // 过载跳闸判定：子网接有发电设备或可用储电放电，且运行时总耗电 > 发电与储能最大供电之和
            bool newlyTripped = false;
            if (!alreadyTripped
                && (state.HasAnyGenerator || totalMaxDischargeW > 0.01f)
                && state.DemandW > 0.01f
                && state.DemandW > totalAvailableSupplyW + 0.01f)
            {
                alreadyTripped = true;
                newlyTripped = true;
            }

            state.IsTripped = alreadyTripped;

            if (state.IsTripped)
            {
                state.ConsumedW = 0f;
                state.LoadRatio = totalAvailableSupplyW > 0.01f ? (state.DemandW / totalAvailableSupplyW) : 9.99f;

                for (int i = 0; i < comp.Count; i++)
                {
                    TrippedEndpoints.Add(comp[i]);
                    EndpointNetworkStates[comp[i]] = state;
                }

                for (int i = 0; i < consumerBatteries.Count; i++)
                {
                    Battery bat = consumerBatteries[i];
                    if (bat != null)
                    {
                        TrippedBatteries.Add(bat);
                        if (bat.BatterySlotIsEmpty && bat.On)
                        {
                            bat.On = false;
                        }
                    }
                }

                for (int i = 0; i < cableNodes.Count; i++)
                {
                    cableNodes[i].SetGridVisualState(CablePowerState.Tripped);
                }

                for (int i = 0; i < generatorEndpoints.Count; i++)
                {
                    PowerEndpoint gep = generatorEndpoints[i];
                    if (gep.Kind == PowerEndpointKind.PrototypeGenerator && gep.Generator != null)
                    {
                        handledGenerators.Add(gep.Generator);
                        gep.Generator.SetGridLoadTelemetry(true, 0f, 0f, true);
                    }
                }

                for (int i = 0; i < batteryBanks.Count; i++)
                {
                    BatteryBankNode bank = batteryBanks[i];
                    handledBanks.Add(bank);
                    bank.SetTelemetry(true, true, 0f, 0f, bank.StoredWh > 0.01f ? bank.selfDischargeW : 0f);
                    bank.ApplyEnergyStep(0f, 0f, dt);
                }

                for (int i = 0; i < industrialLamps.Count; i++)
                {
                    IndustrialLampNode lamp = industrialLamps[i];
                    handledLamps.Add(lamp);
                    lamp.SetGridState(false, true);
                }

                for (int i = 0; i < electricEngines.Count; i++)
                {
                    ElectricEngineNode engine = electricEngines[i];
                    handledEngines.Add(engine);
                    engine.SetGridState(false, true);
                }

                for (int i = 0; i < chargingStations.Count; i++)
                {
                    ToolChargingStationNode station = chargingStations[i];
                    handledStations.Add(station);
                    station.SetGridState(false, true);
                }

                for (int i = 0; i < processors.Count; i++)
                {
                    IndustrialProcessorNode proc = processors[i];
                    handledProcessors.Add(proc);
                    proc.SetGridState(false, true);
                }

                for (int i = 0; i < radars.Count; i++)
                {
                    PhasedArrayRadarNode radar = radars[i];
                    handledRadars.Add(radar);
                    radar.SetGridState(false, true);
                }

                for (int i = 0; i < cannons.Count; i++)
                {
                    CationCannonNode cannon = cannons[i];
                    handledCannons.Add(cannon);
                    cannon.SetGridState(false, true);
                }

                for (int i = 0; i < terminals.Count; i++)
                {
                    RadarTerminalNode term = terminals[i];
                    handledTerminals.Add(term);
                    term.SetGridState(false, true);
                }

                if (newlyTripped)
                {
                    NotifyCircuitBreakerTripped(state);
                }
                return;
            }

            // 未跳闸：记录子网状态并分配发电与储能充放电
            for (int i = 0; i < comp.Count; i++)
            {
                EndpointNetworkStates[comp[i]] = state;
            }

            if (totalAvailableSupplyW > 0.01f)
            {
                float actualChargeW = 0f;
                float actualDischargeW = 0f;
                float generatorLoadRatio = 0f;

                if (state.GenerationW >= state.DemandW)
                {
                    // 发电盈余：优先满足用电器，多余电力给储电模块充电
                    float surplusW = state.GenerationW - state.DemandW;
                    actualChargeW = Mathf.Min(surplusW, totalMaxChargeW);
                    state.StorageChargeW = actualChargeW;
                    state.ConsumedW = state.DemandW;
                    generatorLoadRatio = state.GenerationW > 0.01f
                        ? Mathf.Clamp01((state.DemandW + actualChargeW) / state.GenerationW)
                        : 0f;
                    state.LoadRatio = generatorLoadRatio;
                }
                else
                {
                    // 发电不足但储电模块可补足缺口：发电机满载 + 储电模块按需放电
                    float deficitW = state.DemandW - state.GenerationW;
                    actualDischargeW = Mathf.Min(deficitW, totalMaxDischargeW);
                    state.StorageDischargeW = actualDischargeW;
                    state.ConsumedW = state.DemandW;
                    generatorLoadRatio = state.GenerationW > 0.01f ? 1f : 0f;
                    state.LoadRatio = Mathf.Clamp01(state.DemandW / totalAvailableSupplyW);
                }

                for (int i = 0; i < consumerBatteries.Count; i++)
                {
                    if (consumerBatteries[i] != null)
                    {
                        PoweredBatteries.Add(consumerBatteries[i]);
                    }
                }

                CablePowerState cableState = state.LoadRatio >= 0.85f
                    ? CablePowerState.HighLoad
                    : CablePowerState.Powered;

                for (int i = 0; i < cableNodes.Count; i++)
                {
                    cableNodes[i].SetGridVisualState(cableState);
                }

                // 按实际负载比例分配各发电机的输出功率并消耗燃料（包含给储电模块充电的负载）
                for (int i = 0; i < generatorEndpoints.Count; i++)
                {
                    PowerEndpoint gep = generatorEndpoints[i];
                    float genOutW = generatorOutputs[i];
                    float assignedW = genOutW * generatorLoadRatio;

                    if (gep.Kind == PowerEndpointKind.PrototypeGenerator && gep.Generator != null)
                    {
                        handledGenerators.Add(gep.Generator);
                        gep.Generator.SetGridLoadTelemetry(true, assignedW, generatorLoadRatio, false);
                    }
                    else if (gep.IsBatteryChargerSlot() && dt > 0f && assignedW > 0.01f)
                    {
                        ConsumeBiofuelForCharger(gep.Battery.GetComponentInParent<BatteryCharger>(), assignedW, dt);
                    }
                }

                // 按容量请求比例分配各储电模块的充/放电功率，并统一执行自放电步进
                for (int i = 0; i < batteryBanks.Count; i++)
                {
                    BatteryBankNode bank = batteryBanks[i];
                    handledBanks.Add(bank);

                    float bankChargeW = 0f;
                    float bankDischargeW = 0f;
                    if (actualChargeW > 0.01f && totalMaxChargeW > 0.01f)
                    {
                        bankChargeW = actualChargeW * (bank.GetRequestedChargeW() / totalMaxChargeW);
                    }
                    else if (actualDischargeW > 0.01f && totalMaxDischargeW > 0.01f)
                    {
                        bankDischargeW = actualDischargeW * (bank.GetAvailableDischargeW() / totalMaxDischargeW);
                    }

                    bank.SetTelemetry(true, false, bankChargeW, bankDischargeW, bank.StoredWh > 0.01f ? bank.selfDischargeW : 0f);
                    bank.ApplyEnergyStep(bankChargeW, bankDischargeW, dt);
                }

                for (int i = 0; i < industrialLamps.Count; i++)
                {
                    IndustrialLampNode lamp = industrialLamps[i];
                    handledLamps.Add(lamp);
                    lamp.SetGridState(true, false);
                }

                for (int i = 0; i < electricEngines.Count; i++)
                {
                    ElectricEngineNode engine = electricEngines[i];
                    handledEngines.Add(engine);
                    engine.SetGridState(true, false);
                }

                for (int i = 0; i < chargingStations.Count; i++)
                {
                    ToolChargingStationNode station = chargingStations[i];
                    handledStations.Add(station);
                    station.SetGridState(true, false);
                }

                for (int i = 0; i < processors.Count; i++)
                {
                    IndustrialProcessorNode proc = processors[i];
                    handledProcessors.Add(proc);
                    proc.SetGridState(true, false);
                }

                for (int i = 0; i < radars.Count; i++)
                {
                    PhasedArrayRadarNode radar = radars[i];
                    handledRadars.Add(radar);
                    radar.SetGridState(true, false);
                }

                for (int i = 0; i < cannons.Count; i++)
                {
                    CationCannonNode cannon = cannons[i];
                    handledCannons.Add(cannon);
                    cannon.SetGridState(true, false);
                }

                for (int i = 0; i < terminals.Count; i++)
                {
                    RadarTerminalNode term = terminals[i];
                    handledTerminals.Add(term);
                    term.SetGridState(true, false);
                }
            }
            else
            {
                state.ConsumedW = 0f;
                state.LoadRatio = 0f;

                for (int i = 0; i < cableNodes.Count; i++)
                {
                    cableNodes[i].SetGridVisualState(CablePowerState.Unpowered);
                }

                for (int i = 0; i < generatorEndpoints.Count; i++)
                {
                    PowerEndpoint gep = generatorEndpoints[i];
                    if (gep.Kind == PowerEndpointKind.PrototypeGenerator && gep.Generator != null)
                    {
                        handledGenerators.Add(gep.Generator);
                        gep.Generator.SetGridLoadTelemetry(true, 0f, 0f, false);
                    }
                }

                for (int i = 0; i < batteryBanks.Count; i++)
                {
                    BatteryBankNode bank = batteryBanks[i];
                    handledBanks.Add(bank);
                    bank.SetTelemetry(true, false, 0f, 0f, bank.StoredWh > 0.01f ? bank.selfDischargeW : 0f);
                    bank.ApplyEnergyStep(0f, 0f, dt);
                }

                for (int i = 0; i < industrialLamps.Count; i++)
                {
                    IndustrialLampNode lamp = industrialLamps[i];
                    handledLamps.Add(lamp);
                    lamp.SetGridState(false, false);
                }

                for (int i = 0; i < electricEngines.Count; i++)
                {
                    ElectricEngineNode engine = electricEngines[i];
                    handledEngines.Add(engine);
                    engine.SetGridState(false, false);
                }

                for (int i = 0; i < chargingStations.Count; i++)
                {
                    ToolChargingStationNode station = chargingStations[i];
                    handledStations.Add(station);
                    station.SetGridState(false, false);
                }

                for (int i = 0; i < processors.Count; i++)
                {
                    IndustrialProcessorNode proc = processors[i];
                    handledProcessors.Add(proc);
                    proc.SetGridState(false, false);
                }

                for (int i = 0; i < radars.Count; i++)
                {
                    PhasedArrayRadarNode radar = radars[i];
                    handledRadars.Add(radar);
                    radar.SetGridState(false, false);
                }

                for (int i = 0; i < cannons.Count; i++)
                {
                    CationCannonNode cannon = cannons[i];
                    handledCannons.Add(cannon);
                    cannon.SetGridState(false, false);
                }

                for (int i = 0; i < terminals.Count; i++)
                {
                    RadarTerminalNode term = terminals[i];
                    handledTerminals.Add(term);
                    term.SetGridState(false, false);
                }
            }
        }

        /// <summary>
        /// 当原版生物燃料电池充电器为电网供电时，按原版比例根据实际输出电量消耗生物燃料并驱动冒烟动画。
        /// </summary>
        private static void ConsumeBiofuelForCharger(BatteryCharger charger, float assignedOutputW, float dt)
        {
            if (charger == null || charger.fuelTank == null || charger.fuelTank.CurrentTankAmount <= 0f)
            {
                return;
            }

            if (charger.animator != null)
            {
                charger.animator.SetBool("IsOn", true);
            }

            if (!Raft_Network.IsHost)
            {
                return;
            }

            float usesConsumed = (assignedOutputW / PowerRatings.WattsPerUsePerMin) * (dt / 60f);
            float acc;
            if (!ChargerFuelUseAccumulator.TryGetValue(charger, out acc))
            {
                acc = 0f;
            }
            acc += usesConsumed;

            int chargePerTick = charger.chargePerFuelTick > 0 ? charger.chargePerFuelTick : 4;
            if (acc >= (float)chargePerTick)
            {
                int fuelTicks = Mathf.FloorToInt(acc / (float)chargePerTick);
                acc -= fuelTicks * chargePerTick;
                charger.fuelTank.ModifyTankRPC(-fuelTicks, null);
            }
            ChargerFuelUseAccumulator[charger] = acc;
        }

        private static void NotifyCircuitBreakerTripped(PowerGridNetworkState state)
        {
            string msg = string.Format(
                "⚡ 电路过载跳闸！耗电 {0:0}W > 发电 {1:0}W（请减少运行机器或增加发电，对准电缆按 E 合闸）",
                state.DemandW, state.GenerationW);

            if (IndustrialRaftPlugin.Log != null)
            {
                IndustrialRaftPlugin.Log.LogWarning("[IndustrialRaft] " + msg);
            }

            if (_tripToastCooldown <= 0f)
            {
                _tripToastCooldown = 2.0f;
                IndustrialRaft.Compat.RaftGameFacade.ShowToast(msg, 2);
            }
        }

        private static void PruneInvalidTrippedEndpoints()
        {
            if (TrippedEndpoints.Count == 0)
            {
                return;
            }
            List<PowerEndpoint> invalid = null;
            foreach (PowerEndpoint ep in TrippedEndpoints)
            {
                if (!ep.IsValid)
                {
                    if (invalid == null) invalid = new List<PowerEndpoint>();
                    invalid.Add(ep);
                }
            }
            if (invalid != null)
            {
                for (int i = 0; i < invalid.Count; i++)
                {
                    TrippedEndpoints.Remove(invalid[i]);
                }
            }
        }

        private static void EnsureNode(Dictionary<PowerEndpoint, List<PowerEndpoint>> adj, PowerEndpoint node)
        {
            if (!adj.ContainsKey(node))
            {
                adj[node] = new List<PowerEndpoint>();
            }
        }

        private static void AddEdge(Dictionary<PowerEndpoint, List<PowerEndpoint>> adj, PowerEndpoint from, PowerEndpoint to)
        {
            List<PowerEndpoint> list;
            if (!adj.TryGetValue(from, out list))
            {
                list = new List<PowerEndpoint>();
                adj[from] = list;
            }
            list.Add(to);
        }

        private static void SyncBatteryIndicatorLights()
        {
            bool tripFlashOn = Mathf.Sin(Time.time * 14f) > 0f;

            foreach (Battery bat in PoweredBatteries)
            {
                if (bat != null && bat.BatterySlotIsEmpty)
                {
                    SetBatteryHolderEmission(bat, new Color(0.10f, 0.95f, 0.72f, 1f));
                    PreviouslyLitBatteries.Add(bat);
                }
            }

            foreach (Battery bat in TrippedBatteries)
            {
                if (bat != null && bat.BatterySlotIsEmpty)
                {
                    Color warnColor = tripFlashOn ? new Color(1.0f, 0.14f, 0.06f, 1f) : new Color(0.20f, 0.02f, 0.01f, 1f);
                    SetBatteryHolderEmission(bat, warnColor);
                    PreviouslyLitBatteries.Add(bat);
                }
            }

            List<Battery> toRemove = null;
            foreach (Battery bat in PreviouslyLitBatteries)
            {
                if (bat == null)
                {
                    if (toRemove == null) toRemove = new List<Battery>();
                    toRemove.Add(bat);
                    continue;
                }
                if (!PoweredBatteries.Contains(bat) && !TrippedBatteries.Contains(bat))
                {
                    if (bat.BatterySlotIsEmpty)
                    {
                        SetBatteryHolderEmission(bat, Color.black);
                    }
                    if (toRemove == null) toRemove = new List<Battery>();
                    toRemove.Add(bat);
                }
            }

            if (toRemove != null)
            {
                for (int i = 0; i < toRemove.Count; i++)
                {
                    PreviouslyLitBatteries.Remove(toRemove[i]);
                }
            }
        }

        private static void SetBatteryHolderEmission(Battery bat, Color emission)
        {
            if (BatteryRendererField == null)
            {
                return;
            }
            Renderer rend = BatteryRendererField.GetValue(bat) as Renderer;
            if (rend == null)
            {
                return;
            }
            MaterialPropertyBlock mpb = BatteryMpbField != null ? BatteryMpbField.GetValue(bat) as MaterialPropertyBlock : null;
            if (mpb == null)
            {
                mpb = new MaterialPropertyBlock();
            }
            rend.GetPropertyBlock(mpb);
            mpb.SetColor("_EmissionColor", emission);
            rend.SetPropertyBlock(mpb);
        }
    }
}
