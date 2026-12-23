using System;
using System.Collections.Generic;
using System.Reflection;
using IndustrialRaft.Core;
using IndustrialRaft.Machines;
using IndustrialRaft.Systems.Config;
using UnityEngine;

namespace IndustrialRaft.Systems
{
    /// <summary>
    /// 工业电网管理器：
    /// 1. 自动管理甲板/墙面电缆之间的水平、垂直、跨层（1.21m/2.42m）与贴墙折角拼接；
    /// 2. 按独立连通电网计算发电总功率、用电器运行时耗电功率与实时负载率；
    /// 3. 运行时按真实用电负载消耗燃料（工业原型电机与生物燃料充电器）；
    /// 4. 当运行时总耗电超过总发电功率时触发电路过载跳闸，切断该电网供电并闪烁告警，支持合闸复位。
    /// </summary>
    public static partial class PowerGridManager
    {
        public static float MaxConnectorLength
        {
            get
            {
                PowerGridConfig cfg = GameConfigStore.GetPowerGridConfig();
                return cfg != null ? cfg.MaxConnectorLengthMeters : 0f;
            }
        }
        public const float MaxApplianceAutoConnectHorizDist = 1.95f;

        private static readonly List<DeckCableNode> CableNodes = new List<DeckCableNode>();
        private static readonly List<PrototypeGeneratorAnimator> Generators = new List<PrototypeGeneratorAnimator>();
        private static readonly List<WindTurbineNode> WindTurbines = new List<WindTurbineNode>();
        private static readonly List<SolarPanelNode> SolarPanels = new List<SolarPanelNode>();
        private static readonly List<BiofuelTurbineNode> BiofuelTurbines = new List<BiofuelTurbineNode>();
        private static readonly List<BatteryBankNode> BatteryBanks = new List<BatteryBankNode>();
        private static readonly List<CapacitorBankNode> CapacitorBanks = new List<CapacitorBankNode>();
        private static readonly List<IndustrialLampNode> IndustrialLamps = new List<IndustrialLampNode>();
        private static readonly List<ElectricEngineNode> ElectricEngines = new List<ElectricEngineNode>();
        private static readonly List<ToolChargingStationNode> ToolChargingStations = new List<ToolChargingStationNode>();
        private static readonly List<IndustrialProcessorNode> Processors = new List<IndustrialProcessorNode>();
        private static readonly List<PhasedArrayRadarNode> PhasedArrayRadars = new List<PhasedArrayRadarNode>();
        private static readonly List<CationCannonNode> CationCannons = new List<CationCannonNode>();
        private static readonly List<RadarTerminalNode> RadarTerminals = new List<RadarTerminalNode>();
        private static readonly List<SmallSprinklerNode> SmallSprinklers = new List<SmallSprinklerNode>();
        private static readonly List<InductionCookerNode> InductionCookers = new List<InductionCookerNode>();
        private static readonly List<EjectionSeatNode> EjectionSeats = new List<EjectionSeatNode>();
        private static readonly List<GeneEditorNode> GeneEditors = new List<GeneEditorNode>();
        private static readonly List<SupercomputerNode> Supercomputers = new List<SupercomputerNode>();
        private static readonly List<IndustrialDesalinatorNode> IndustrialDesalinators = new List<IndustrialDesalinatorNode>();
        private static readonly List<Battery> ConnectedBatteries = new List<Battery>();
        private static readonly List<PowerWireLink> Links = new List<PowerWireLink>();

        private static readonly HashSet<Battery> PoweredBatteries = new HashSet<Battery>();
        private static readonly HashSet<Battery> TrippedBatteries = new HashSet<Battery>();
        private static readonly HashSet<Battery> PreviouslyLitBatteries = new HashSet<Battery>();
        // 记录因电网跳闸/断电而被强制关停的手动开关类原版设备（如 Reciever），恢复供电后自动还原开关状态
        private static readonly HashSet<Battery> AutoPausedSwitchBatteries = new HashSet<Battery>();

        // 跳闸状态追踪与端点所属子网实时状态表
        private static readonly HashSet<PowerEndpoint> TrippedEndpoints = new HashSet<PowerEndpoint>();
        private static readonly Dictionary<PowerEndpoint, PowerGridNetworkState> EndpointNetworkStates =
            new Dictionary<PowerEndpoint, PowerGridNetworkState>();

        // 合闸蓄能延迟上电队列（与 shared_breaker_close.wav 0.52s 处的“铛”合闸主撞击点精确对齐）
        private const float BreakerCloseEnergizeDelay = 0.52f;
        private sealed class PendingBreakerClose
        {
            public PowerEndpoint TriggerEndpoint;
            public List<PowerEndpoint> Component;
            public float RemainingSeconds;
        }
        private static readonly List<PendingBreakerClose> PendingBreakerCloses = new List<PendingBreakerClose>();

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

        internal static List<WindTurbineNode> GetWindTurbinesSnapshot()
        {
            return new List<WindTurbineNode>(WindTurbines);
        }

        internal static List<SolarPanelNode> GetSolarPanelsSnapshot()
        {
            return new List<SolarPanelNode>(SolarPanels);
        }

        internal static List<BiofuelTurbineNode> GetBiofuelTurbinesSnapshot()
        {
            return new List<BiofuelTurbineNode>(BiofuelTurbines);
        }

        internal static List<BatteryBankNode> GetBatteryBanksSnapshot()
        {
            return new List<BatteryBankNode>(BatteryBanks);
        }

        internal static List<CapacitorBankNode> GetCapacitorBanksSnapshot()
        {
            return new List<CapacitorBankNode>(CapacitorBanks);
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

        internal static List<SmallSprinklerNode> GetSmallSprinklersSnapshot()
        {
            return new List<SmallSprinklerNode>(SmallSprinklers);
        }

        internal static List<InductionCookerNode> GetInductionCookersSnapshot()
        {
            return new List<InductionCookerNode>(InductionCookers);
        }

        internal static List<EjectionSeatNode> GetEjectionSeatsSnapshot()
        {
            return new List<EjectionSeatNode>(EjectionSeats);
        }

        internal static List<GeneEditorNode> GetGeneEditorsSnapshot()
        {
            return new List<GeneEditorNode>(GeneEditors);
        }

        internal static List<SupercomputerNode> GetSupercomputersSnapshot()
        {
            return new List<SupercomputerNode>(Supercomputers);
        }

        internal static List<IndustrialDesalinatorNode> GetIndustrialDesalinatorsSnapshot()
        {
            return new List<IndustrialDesalinatorNode>(IndustrialDesalinators);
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

            PowerWireVisual visual = RuntimeServices.HasClient
                ? PowerWireVisual.CreatePermanent(parent, a, b)
                : null;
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

        public static void RegisterWindTurbine(WindTurbineNode turbine)
        {
            if (turbine == null || WindTurbines.Contains(turbine))
            {
                return;
            }
            WindTurbines.Add(turbine);
            RefreshAllCableVisuals();
            RecalculatePowerGrid(0f);
        }

        public static void UnregisterWindTurbine(WindTurbineNode turbine)
        {
            if (turbine == null)
            {
                return;
            }
            WindTurbines.Remove(turbine);
            PowerEndpoint ep = PowerEndpoint.FromWindTurbine(turbine);
            TrippedEndpoints.Remove(ep);
            DisconnectAllFrom(ep);
            RefreshAllCableVisuals();
            RecalculatePowerGrid(0f);
        }

        public static void RegisterSolarPanel(SolarPanelNode panel)
        {
            if (panel == null || SolarPanels.Contains(panel))
            {
                return;
            }
            SolarPanels.Add(panel);
            RefreshAllCableVisuals();
            RecalculatePowerGrid(0f);
        }

        public static void UnregisterSolarPanel(SolarPanelNode panel)
        {
            if (panel == null)
            {
                return;
            }
            SolarPanels.Remove(panel);
            PowerEndpoint ep = PowerEndpoint.FromSolarPanel(panel);
            TrippedEndpoints.Remove(ep);
            DisconnectAllFrom(ep);
            RefreshAllCableVisuals();
            RecalculatePowerGrid(0f);
        }

        public static void RegisterBiofuelTurbine(BiofuelTurbineNode turbine)
        {
            if (turbine == null || BiofuelTurbines.Contains(turbine))
            {
                return;
            }
            BiofuelTurbines.Add(turbine);
            RefreshAllCableVisuals();
            RecalculatePowerGrid(0f);
        }

        public static void UnregisterBiofuelTurbine(BiofuelTurbineNode turbine)
        {
            if (turbine == null)
            {
                return;
            }
            BiofuelTurbines.Remove(turbine);
            PowerEndpoint ep = PowerEndpoint.FromBiofuelTurbine(turbine);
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

        public static void RegisterCapacitorBank(CapacitorBankNode cap)
        {
            if (cap == null || CapacitorBanks.Contains(cap))
            {
                return;
            }
            CapacitorBanks.Add(cap);
            RefreshAllCableVisuals();
            RecalculatePowerGrid(0f);
        }

        public static void UnregisterCapacitorBank(CapacitorBankNode cap)
        {
            if (cap == null)
            {
                return;
            }
            CapacitorBanks.Remove(cap);
            PowerEndpoint ep = PowerEndpoint.FromCapacitorBank(cap);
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

        public static void RegisterSmallSprinkler(SmallSprinklerNode sprinkler)
        {
            if (sprinkler == null || SmallSprinklers.Contains(sprinkler))
            {
                return;
            }
            SmallSprinklers.Add(sprinkler);
            RefreshAllCableVisuals();
            RecalculatePowerGrid(0f);
        }

        public static void UnregisterSmallSprinkler(SmallSprinklerNode sprinkler)
        {
            if (sprinkler == null)
            {
                return;
            }
            SmallSprinklers.Remove(sprinkler);
            PowerEndpoint ep = PowerEndpoint.FromSmallSprinkler(sprinkler);
            TrippedEndpoints.Remove(ep);
            DisconnectAllFrom(ep);
            RefreshAllCableVisuals();
            RecalculatePowerGrid(0f);
        }

        public static void RegisterInductionCooker(InductionCookerNode cooker)
        {
            if (cooker == null || InductionCookers.Contains(cooker))
            {
                return;
            }
            InductionCookers.Add(cooker);
            RefreshAllCableVisuals();
            RecalculatePowerGrid(0f);
        }

        public static void UnregisterInductionCooker(InductionCookerNode cooker)
        {
            if (cooker == null)
            {
                return;
            }
            InductionCookers.Remove(cooker);
            PowerEndpoint ep = PowerEndpoint.FromInductionCooker(cooker);
            TrippedEndpoints.Remove(ep);
            DisconnectAllFrom(ep);
            RefreshAllCableVisuals();
            RecalculatePowerGrid(0f);
        }

        public static void RegisterEjectionSeat(EjectionSeatNode seat)
        {
            if (seat == null || EjectionSeats.Contains(seat))
            {
                return;
            }
            EjectionSeats.Add(seat);
            RefreshAllCableVisuals();
            RecalculatePowerGrid(0f);
        }

        public static void UnregisterEjectionSeat(EjectionSeatNode seat)
        {
            if (seat == null)
            {
                return;
            }
            EjectionSeats.Remove(seat);
            PowerEndpoint ep = PowerEndpoint.FromEjectionSeat(seat);
            TrippedEndpoints.Remove(ep);
            DisconnectAllFrom(ep);
            RefreshAllCableVisuals();
            RecalculatePowerGrid(0f);
        }

        public static void RegisterGeneEditor(GeneEditorNode editor)
        {
            if (editor == null || GeneEditors.Contains(editor))
            {
                return;
            }
            GeneEditors.Add(editor);
            RefreshAllCableVisuals();
            RecalculatePowerGrid(0f);
        }

        public static void UnregisterGeneEditor(GeneEditorNode editor)
        {
            if (editor == null)
            {
                return;
            }
            GeneEditors.Remove(editor);
            PowerEndpoint ep = PowerEndpoint.FromGeneEditor(editor);
            TrippedEndpoints.Remove(ep);
            DisconnectAllFrom(ep);
            RefreshAllCableVisuals();
            RecalculatePowerGrid(0f);
        }

        public static void RegisterSupercomputer(SupercomputerNode comp)
        {
            if (comp == null || Supercomputers.Contains(comp))
            {
                return;
            }
            Supercomputers.Add(comp);
            RefreshAllCableVisuals();
            RecalculatePowerGrid(0f);
        }

        public static void UnregisterSupercomputer(SupercomputerNode comp)
        {
            if (comp == null)
            {
                return;
            }
            Supercomputers.Remove(comp);
            PowerEndpoint ep = PowerEndpoint.FromSupercomputer(comp);
            TrippedEndpoints.Remove(ep);
            DisconnectAllFrom(ep);
            RefreshAllCableVisuals();
            RecalculatePowerGrid(0f);
        }

        public static void RegisterIndustrialDesalinator(IndustrialDesalinatorNode desalinator)
        {
            if (desalinator == null || IndustrialDesalinators.Contains(desalinator))
            {
                return;
            }
            IndustrialDesalinators.Add(desalinator);
            RefreshAllCableVisuals();
            RecalculatePowerGrid(0f);
        }

        public static void UnregisterIndustrialDesalinator(IndustrialDesalinatorNode desalinator)
        {
            if (desalinator == null)
            {
                return;
            }
            IndustrialDesalinators.Remove(desalinator);
            PowerEndpoint ep = PowerEndpoint.FromIndustrialDesalinator(desalinator);
            TrippedEndpoints.Remove(ep);
            DisconnectAllFrom(ep);
            RefreshAllCableVisuals();
            RecalculatePowerGrid(0f);
        }

        public static void RegisterConnectedBattery(Battery battery)
        {
            if (battery == null || ConnectedBatteries.Contains(battery))
            {
                return;
            }
            ConnectedBatteries.Add(battery);
            RefreshAllCableVisuals();
            RecalculatePowerGrid(0f);
        }

        public static void UnregisterConnectedBattery(Battery battery)
        {
            if (battery == null)
            {
                return;
            }
            ConnectedBatteries.Remove(battery);
            AutoPausedSwitchBatteries.Remove(battery);
            PowerEndpoint ep = PowerEndpoint.FromBattery(battery);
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

        internal static bool IsBatteryAutoPaused(Battery battery)
        {
            return battery != null && AutoPausedSwitchBatteries.Contains(battery);
        }

        internal static void ClearAutoPausedBattery(Battery battery)
        {
            if (battery != null)
            {
                AutoPausedSwitchBatteries.Remove(battery);
            }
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
            if (!a.IsValid || !b.IsValid || a.Equals(b))
            {
                return false;
            }

            if ((a.Kind == PowerEndpointKind.Battery && !IndustrialRaft.Patches.BatteryPowerPatches.IsConnectorInstalled(a.Battery))
                || (b.Kind == PowerEndpointKind.Battery && !IndustrialRaft.Patches.BatteryPowerPatches.IsConnectorInstalled(b.Battery)))
            {
                return false;
            }

            float dist = Vector3.Distance(a.GetWorldCenter(), b.GetWorldCenter());
            if (dist > MaxConnectorLength)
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

            PowerWireVisual visual = RuntimeServices.HasClient
                ? PowerWireVisual.CreatePermanent(parent, a, b)
                : null;
            PowerWireLink link = new PowerWireLink();
            link.EndpointA = a;
            link.EndpointB = b;
            link.Visual = visual;
            Links.Add(link);

            RefreshAllCableVisuals();
            RecalculatePowerGrid(0f);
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
        /// 合闸复位指定端点所在的跳闸电网；仅允许电源/配电节点（发电机、储电模块、甲板电缆）执行合闸，
        /// 用电器不承担合闸任务。立即播放弹簧蓄能与合闸音效，并在 0.52s 重型撞击“铛”瞬间正式给电网上电；
        /// 若上电瞬间仍然过载会立即再次跳闸并播报跳闸声。
        /// </summary>
        public static bool TryResetBreaker(PowerEndpoint endpoint, out string message)
        {
            message = string.Empty;
            if (!endpoint.IsValid || !endpoint.CanResetBreaker)
            {
                return false;
            }

            Dictionary<PowerEndpoint, List<PowerEndpoint>> adj = BuildAdjacencyGraph();
            List<PowerEndpoint> component = CollectComponent(adj, endpoint);
            if (component.Count == 0)
            {
                component.Add(endpoint);
            }

            bool isTripped = TrippedEndpoints.Contains(endpoint);
            if (!isTripped)
            {
                for (int i = 0; i < component.Count; i++)
                {
                    if (TrippedEndpoints.Contains(component[i]))
                    {
                        isTripped = true;
                        break;
                    }
                }
            }
            if (!isTripped)
            {
                return false;
            }

            // 若该子网已在蓄能合闸倒计时中，避免重复播音与重置计时
            for (int i = 0; i < PendingBreakerCloses.Count; i++)
            {
                PendingBreakerClose existing = PendingBreakerCloses[i];
                if (existing.TriggerEndpoint.Equals(endpoint))
                {
                    return false;
                }
                for (int j = 0; j < component.Count; j++)
                {
                    if (existing.Component != null && existing.Component.Contains(component[j]))
                    {
                        return false;
                    }
                }
            }

            PlaySubnetworkBreakerAudio(component, "shared_breaker_close.wav", 0.88f);

            PendingBreakerClose pending = new PendingBreakerClose();
            pending.TriggerEndpoint = endpoint;
            pending.Component = component;
            pending.RemainingSeconds = BreakerCloseEnergizeDelay;
            PendingBreakerCloses.Add(pending);
            return true;
        }

        private static void CompletePendingBreakerClose(PendingBreakerClose pending)
        {
            if (pending == null)
            {
                return;
            }

            if (pending.Component != null)
            {
                for (int i = 0; i < pending.Component.Count; i++)
                {
                    TrippedEndpoints.Remove(pending.Component[i]);
                }
            }

            if (pending.TriggerEndpoint.IsValid)
            {
                TrippedEndpoints.Remove(pending.TriggerEndpoint);
                Dictionary<PowerEndpoint, List<PowerEndpoint>> adj = BuildAdjacencyGraph();
                List<PowerEndpoint> liveComp = CollectComponent(adj, pending.TriggerEndpoint);
                for (int i = 0; i < liveComp.Count; i++)
                {
                    TrippedEndpoints.Remove(liveComp[i]);
                }
            }
        }

        public static void ClearAllTrips()
        {
            PendingBreakerCloses.Clear();
            TrippedEndpoints.Clear();
            TrippedBatteries.Clear();
        }

        /// <summary>
        /// 按连通子网导出每个跳闸子网的 1 个代表端点（优先选择可合闸端点），供持久化与联机快照同步使用。
        /// </summary>
        internal static List<PowerEndpoint> GetTrippedRepresentativeEndpointsSnapshot()
        {
            List<PowerEndpoint> reps = new List<PowerEndpoint>();
            if (TrippedEndpoints.Count == 0)
            {
                return reps;
            }

            Dictionary<PowerEndpoint, List<PowerEndpoint>> adj = BuildAdjacencyGraph();
            HashSet<PowerEndpoint> visited = new HashSet<PowerEndpoint>();

            foreach (PowerEndpoint ep in TrippedEndpoints)
            {
                if (!ep.IsValid || !visited.Add(ep))
                {
                    continue;
                }

                List<PowerEndpoint> comp = CollectComponent(adj, ep);
                PowerEndpoint best = ep;
                bool bestCanReset = ep.CanResetBreaker;
                for (int i = 0; i < comp.Count; i++)
                {
                    PowerEndpoint member = comp[i];
                    visited.Add(member);
                    if (!bestCanReset && member.IsValid && member.CanResetBreaker)
                    {
                        best = member;
                        bestCanReset = true;
                    }
                }

                if (best.IsValid)
                {
                    reps.Add(best);
                }
            }

            return reps;
        }

        /// <summary>
        /// 客机/读档按权威快照替换当前跳闸端点集合（同步房主跳闸状态，避免客机清空跳闸后出现假供电）。
        /// </summary>
        internal static void ReplaceTrippedEndpoints(List<PowerEndpoint> endpoints)
        {
            PendingBreakerCloses.Clear();
            TrippedEndpoints.Clear();
            TrippedBatteries.Clear();
            AddTrippedEndpoints(endpoints);
        }

        /// <summary>
        /// 延迟还原阶段追加解析出的跳闸端点，不清空已生效的跳闸状态。
        /// </summary>
        internal static void AddTrippedEndpoints(List<PowerEndpoint> endpoints)
        {
            if (endpoints == null)
            {
                return;
            }
            for (int i = 0; i < endpoints.Count; i++)
            {
                if (endpoints[i].IsValid)
                {
                    TrippedEndpoints.Add(endpoints[i]);
                }
            }
        }

        public static void ClearAll()
        {
            PendingBreakerCloses.Clear();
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
            WindTurbines.Clear();
            SolarPanels.Clear();
            BiofuelTurbines.Clear();
            BatteryBanks.Clear();
            CapacitorBanks.Clear();
            IndustrialLamps.Clear();
            ElectricEngines.Clear();
            ToolChargingStations.Clear();
            Processors.Clear();
            PhasedArrayRadars.Clear();
            CationCannons.Clear();
            RadarTerminals.Clear();
            SmallSprinklers.Clear();
            InductionCookers.Clear();
            EjectionSeats.Clear();
            GeneEditors.Clear();
            Supercomputers.Clear();
            IndustrialDesalinators.Clear();
            ConnectedBatteries.Clear();
            PoweredBatteries.Clear();
            TrippedBatteries.Clear();
            PreviouslyLitBatteries.Clear();
            AutoPausedSwitchBatteries.Clear();
            TrippedEndpoints.Clear();
            EndpointNetworkStates.Clear();
            ChargerFuelUseAccumulator.Clear();
        }

        public static void Tick()
        {
            Tick(Time.deltaTime);
        }

        public static void Tick(float deltaTime)
        {
            if (deltaTime <= 0f || IndustrialRaft.Compat.RaftGameFacade.IsGameLoading)
            {
                return;
            }

            if (_tripToastCooldown > 0f)
            {
                _tripToastCooldown -= deltaTime;
            }

            if (PendingBreakerCloses.Count > 0)
            {
                bool anyCompleted = false;
                for (int i = PendingBreakerCloses.Count - 1; i >= 0; i--)
                {
                    PendingBreakerClose pending = PendingBreakerCloses[i];
                    pending.RemainingSeconds -= deltaTime;
                    if (pending.RemainingSeconds <= 0f)
                    {
                        PendingBreakerCloses.RemoveAt(i);
                        CompletePendingBreakerClose(pending);
                        anyCompleted = true;
                    }
                }
                if (anyCompleted)
                {
                    RecalculatePowerGrid(0f);
                    IndustrialNetworkSync.BroadcastFullSnapshot();
                }
            }

            _recalcTimer += deltaTime;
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
            for (int i = WindTurbines.Count - 1; i >= 0; i--)
            {
                if (WindTurbines[i] == null)
                {
                    WindTurbines.RemoveAt(i);
                    pruned = true;
                }
            }
            for (int i = SolarPanels.Count - 1; i >= 0; i--)
            {
                if (SolarPanels[i] == null)
                {
                    SolarPanels.RemoveAt(i);
                    pruned = true;
                }
            }
            for (int i = BiofuelTurbines.Count - 1; i >= 0; i--)
            {
                if (BiofuelTurbines[i] == null)
                {
                    BiofuelTurbines.RemoveAt(i);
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
            for (int i = CapacitorBanks.Count - 1; i >= 0; i--)
            {
                if (CapacitorBanks[i] == null)
                {
                    CapacitorBanks.RemoveAt(i);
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
            for (int i = SmallSprinklers.Count - 1; i >= 0; i--)
            {
                if (SmallSprinklers[i] == null)
                {
                    SmallSprinklers.RemoveAt(i);
                    pruned = true;
                }
            }
            for (int i = InductionCookers.Count - 1; i >= 0; i--)
            {
                if (InductionCookers[i] == null)
                {
                    InductionCookers.RemoveAt(i);
                    pruned = true;
                }
            }
            for (int i = EjectionSeats.Count - 1; i >= 0; i--)
            {
                if (EjectionSeats[i] == null)
                {
                    EjectionSeats.RemoveAt(i);
                    pruned = true;
                }
            }
            for (int i = GeneEditors.Count - 1; i >= 0; i--)
            {
                if (GeneEditors[i] == null)
                {
                    GeneEditors.RemoveAt(i);
                    pruned = true;
                }
            }
            for (int i = Supercomputers.Count - 1; i >= 0; i--)
            {
                if (Supercomputers[i] == null)
                {
                    Supercomputers.RemoveAt(i);
                    pruned = true;
                }
            }
            for (int i = IndustrialDesalinators.Count - 1; i >= 0; i--)
            {
                if (IndustrialDesalinators[i] == null)
                {
                    IndustrialDesalinators.RemoveAt(i);
                    pruned = true;
                }
            }
            for (int i = ConnectedBatteries.Count - 1; i >= 0; i--)
            {
                if (ConnectedBatteries[i] == null || !IndustrialRaft.Patches.BatteryPowerPatches.IsConnectorInstalled(ConnectedBatteries[i]))
                {
                    ConnectedBatteries.RemoveAt(i);
                    pruned = true;
                }
            }
            for (int i = Links.Count - 1; i >= 0; i--)
            {
                bool invalidBatteryA = Links[i].EndpointA.Kind == PowerEndpointKind.Battery
                    && !IndustrialRaft.Patches.BatteryPowerPatches.IsConnectorInstalled(Links[i].EndpointA.Battery);
                bool invalidBatteryB = Links[i].EndpointB.Kind == PowerEndpointKind.Battery
                    && !IndustrialRaft.Patches.BatteryPowerPatches.IsConnectorInstalled(Links[i].EndpointB.Battery);
                if (!Links[i].EndpointA.IsValid || !Links[i].EndpointB.IsValid || invalidBatteryA || invalidBatteryB)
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
    }
}
