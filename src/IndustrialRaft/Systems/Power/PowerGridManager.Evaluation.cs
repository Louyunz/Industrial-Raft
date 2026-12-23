using System;
using System.Collections.Generic;
using System.Reflection;
using IndustrialRaft.Core;
using IndustrialRaft.Machines;
using IndustrialRaft.Patches;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Systems
{
    public static partial class PowerGridManager
    {
        public static void RecalculatePowerGrid()
        {
            RecalculatePowerGrid(0f);
        }

        public static void RecalculatePowerGrid(float dt)
        {
            if (IndustrialRaft.Compat.RaftGameFacade.IsGameLoading)
            {
                return;
            }

            // 先清理已经失效的跳闸引用
            PruneInvalidTrippedEndpoints();

            HashSet<Battery> prevPowered = new HashSet<Battery>(PoweredBatteries);
            PoweredBatteries.Clear();
            TrippedBatteries.Clear();
            EndpointNetworkStates.Clear();

            Dictionary<PowerEndpoint, List<PowerEndpoint>> adj = BuildAdjacencyGraph();
            HashSet<PowerEndpoint> globalVisited = new HashSet<PowerEndpoint>();
            HashSet<PrototypeGeneratorAnimator> handledGenerators = new HashSet<PrototypeGeneratorAnimator>();
            HashSet<WindTurbineNode> handledWindTurbines = new HashSet<WindTurbineNode>();
            HashSet<SolarPanelNode> handledSolarPanels = new HashSet<SolarPanelNode>();
            HashSet<BiofuelTurbineNode> handledBiofuelTurbines = new HashSet<BiofuelTurbineNode>();
            HashSet<BatteryBankNode> handledBanks = new HashSet<BatteryBankNode>();
            HashSet<CapacitorBankNode> handledCapacitors = new HashSet<CapacitorBankNode>();
            HashSet<IndustrialLampNode> handledLamps = new HashSet<IndustrialLampNode>();
            HashSet<ElectricEngineNode> handledEngines = new HashSet<ElectricEngineNode>();
            HashSet<ToolChargingStationNode> handledStations = new HashSet<ToolChargingStationNode>();
            HashSet<IndustrialProcessorNode> handledProcessors = new HashSet<IndustrialProcessorNode>();
            HashSet<PhasedArrayRadarNode> handledRadars = new HashSet<PhasedArrayRadarNode>();
            HashSet<CationCannonNode> handledCannons = new HashSet<CationCannonNode>();
            HashSet<RadarTerminalNode> handledTerminals = new HashSet<RadarTerminalNode>();
            HashSet<SmallSprinklerNode> handledSprinklers = new HashSet<SmallSprinklerNode>();
            HashSet<InductionCookerNode> handledCookers = new HashSet<InductionCookerNode>();
            HashSet<EjectionSeatNode> handledEjectionSeats = new HashSet<EjectionSeatNode>();
            HashSet<GeneEditorNode> handledGeneEditors = new HashSet<GeneEditorNode>();
            HashSet<SupercomputerNode> handledSupercomputers = new HashSet<SupercomputerNode>();
            HashSet<IndustrialDesalinatorNode> handledDesalinators = new HashSet<IndustrialDesalinatorNode>();
            List<PowerEndpoint> newlyTrippedBroadcasts = null;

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

                EvaluateSubnetwork(comp, dt, handledGenerators, handledWindTurbines, handledSolarPanels, handledBiofuelTurbines, handledBanks, handledCapacitors, handledLamps, handledEngines, handledStations, handledProcessors, handledRadars, handledCannons, handledTerminals, handledSprinklers, handledCookers, handledEjectionSeats, handledGeneEditors, handledSupercomputers, handledDesalinators, ref newlyTrippedBroadcasts);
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

            for (int i = 0; i < WindTurbines.Count; i++)
            {
                WindTurbineNode wt = WindTurbines[i];
                if (wt != null && !handledWindTurbines.Contains(wt))
                {
                    wt.SetGridLoadTelemetry(false, 0f, 0f, false);
                }
            }

            for (int i = 0; i < SolarPanels.Count; i++)
            {
                SolarPanelNode sp = SolarPanels[i];
                if (sp != null && !handledSolarPanels.Contains(sp))
                {
                    sp.SetGridLoadTelemetry(false, 0f, 0f, false);
                }
            }

            for (int i = 0; i < BiofuelTurbines.Count; i++)
            {
                BiofuelTurbineNode bt = BiofuelTurbines[i];
                if (bt != null && !handledBiofuelTurbines.Contains(bt))
                {
                    bt.SetGridLoadTelemetry(false, 0f, 0f, false);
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

            // 未连接任何电网的独立电容模块，交由本地 Update 维持独立自放电
            for (int i = 0; i < CapacitorBanks.Count; i++)
            {
                CapacitorBankNode cap = CapacitorBanks[i];
                if (cap != null && !handledCapacitors.Contains(cap))
                {
                    cap.SetTelemetry(false, false, 0f, 0f, cap.StoredWh > 0.01f ? cap.selfDischargeW : 0f);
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

            // 未连接任何电网的独立小型洒水器，保持无电状态
            for (int i = 0; i < SmallSprinklers.Count; i++)
            {
                SmallSprinklerNode spr = SmallSprinklers[i];
                if (spr != null && !handledSprinklers.Contains(spr))
                {
                    spr.SetGridState(false, false);
                }
            }

            // 未连接任何电网的独立电磁炉，保持无电状态
            for (int i = 0; i < InductionCookers.Count; i++)
            {
                InductionCookerNode cooker = InductionCookers[i];
                if (cooker != null && !handledCookers.Contains(cooker))
                {
                    cooker.SetGridState(false, false);
                }
            }

            // 未连接任何电网的独立电磁弹射座椅，保持无电状态
            for (int i = 0; i < EjectionSeats.Count; i++)
            {
                EjectionSeatNode seat = EjectionSeats[i];
                if (seat != null && !handledEjectionSeats.Contains(seat))
                {
                    seat.SetGridState(false, false);
                }
            }

            // 未连接任何电网的独立转基因编辑器，保持无电状态
            for (int i = 0; i < GeneEditors.Count; i++)
            {
                GeneEditorNode editor = GeneEditors[i];
                if (editor != null && !handledGeneEditors.Contains(editor))
                {
                    editor.SetGridPowerState(false, false);
                }
            }

            // 未连接任何电网的独立超级计算机，保持无电状态
            for (int i = 0; i < Supercomputers.Count; i++)
            {
                SupercomputerNode comp = Supercomputers[i];
                if (comp != null && !handledSupercomputers.Contains(comp))
                {
                    comp.SetGridState(false, false);
                }
            }

            // 未连接任何电网的独立工业反渗透净水机，保持无电状态
            for (int i = 0; i < IndustrialDesalinators.Count; i++)
            {
                IndustrialDesalinatorNode desal = IndustrialDesalinators[i];
                if (desal != null && !handledDesalinators.Contains(desal))
                {
                    desal.SetGridState(false, false);
                }
            }

            // 若某个之前由电网供电的电池槽现在失去供电（断电或跳闸），立即强制关停其开关状态
            foreach (Battery bat in prevPowered)
            {
                if (bat != null && !PoweredBatteries.Contains(bat))
                {
                    ForcePauseConsumerBattery(bat);
                }
            }

            // 若某个因跳闸/断电被自动暂停的手动开关类原版设备（如 Reciever）现已恢复供电，自动还原开关状态
            if (AutoPausedSwitchBatteries.Count > 0)
            {
                List<Battery> toRemovePaused = null;
                foreach (Battery bat in AutoPausedSwitchBatteries)
                {
                    if (bat == null)
                    {
                        if (toRemovePaused == null) toRemovePaused = new List<Battery>();
                        toRemovePaused.Add(bat);
                        continue;
                    }
                    if (PoweredBatteries.Contains(bat))
                    {
                        if ((bat.BatterySlotIsEmpty || BatteryPowerPatches.IsConnectorInstalled(bat)) && !bat.On)
                        {
                            bat.On = true;
                        }
                        if (toRemovePaused == null) toRemovePaused = new List<Battery>();
                        toRemovePaused.Add(bat);
                    }
                }
                if (toRemovePaused != null)
                {
                    for (int i = 0; i < toRemovePaused.Count; i++)
                    {
                        AutoPausedSwitchBatteries.Remove(toRemovePaused[i]);
                    }
                }
            }

            SyncBatteryIndicatorLights();

            if (newlyTrippedBroadcasts != null && newlyTrippedBroadcasts.Count > 0 && IndustrialNetworkSync.IsHostAuthority)
            {
                for (int i = 0; i < newlyTrippedBroadcasts.Count; i++)
                {
                    IndustrialNetworkSync.BroadcastBreakerTripped(newlyTrippedBroadcasts[i]);
                }
                IndustrialNetworkSync.BroadcastFullSnapshot();
            }
        }

        private static bool IsSelfRestartingVanillaConsumer(Battery bat)
        {
            if (bat == null)
            {
                return true;
            }
            return bat.GetComponentInParent<Block_CookingStand_Electric>() != null
                || bat.GetComponentInParent<Block_CookingStand_Smelter>() != null;
        }

        private static void ForcePauseConsumerBattery(Battery bat)
        {
            if (bat == null)
            {
                return;
            }
            if ((bat.BatterySlotIsEmpty || BatteryPowerPatches.IsConnectorInstalled(bat)) && bat.On)
            {
                if (!IsSelfRestartingVanillaConsumer(bat))
                {
                    AutoPausedSwitchBatteries.Add(bat);
                }
                bat.On = false;
            }
        }

        private static void EvaluateSubnetwork(
            List<PowerEndpoint> comp,
            float dt,
            HashSet<PrototypeGeneratorAnimator> handledGenerators,
            HashSet<WindTurbineNode> handledWindTurbines,
            HashSet<SolarPanelNode> handledSolarPanels,
            HashSet<BiofuelTurbineNode> handledBiofuelTurbines,
            HashSet<BatteryBankNode> handledBanks,
            HashSet<CapacitorBankNode> handledCapacitors,
            HashSet<IndustrialLampNode> handledLamps,
            HashSet<ElectricEngineNode> handledEngines,
            HashSet<ToolChargingStationNode> handledStations,
            HashSet<IndustrialProcessorNode> handledProcessors,
            HashSet<PhasedArrayRadarNode> handledRadars,
            HashSet<CationCannonNode> handledCannons,
            HashSet<RadarTerminalNode> handledTerminals,
            HashSet<SmallSprinklerNode> handledSprinklers,
            HashSet<InductionCookerNode> handledCookers,
            HashSet<EjectionSeatNode> handledEjectionSeats,
            HashSet<GeneEditorNode> handledGeneEditors,
            HashSet<SupercomputerNode> handledSupercomputers,
            HashSet<IndustrialDesalinatorNode> handledDesalinators,
            ref List<PowerEndpoint> newlyTrippedBroadcasts)
        {
            PowerGridNetworkState state = new PowerGridNetworkState();
            List<PowerEndpoint> generatorEndpoints = new List<PowerEndpoint>();
            List<float> generatorOutputs = new List<float>();
            List<Battery> consumerBatteries = new List<Battery>();
            List<DeckCableNode> cableNodes = new List<DeckCableNode>();
            List<BatteryBankNode> batteryBanks = new List<BatteryBankNode>();
            List<CapacitorBankNode> capacitorBanks = new List<CapacitorBankNode>();
            List<IndustrialLampNode> industrialLamps = new List<IndustrialLampNode>();
            List<ElectricEngineNode> electricEngines = new List<ElectricEngineNode>();
            List<ToolChargingStationNode> chargingStations = new List<ToolChargingStationNode>();
            List<IndustrialProcessorNode> processors = new List<IndustrialProcessorNode>();
            List<PhasedArrayRadarNode> radars = new List<PhasedArrayRadarNode>();
            List<CationCannonNode> cannons = new List<CationCannonNode>();
            List<RadarTerminalNode> terminals = new List<RadarTerminalNode>();
            List<SmallSprinklerNode> smallSprinklers = new List<SmallSprinklerNode>();
            List<InductionCookerNode> inductionCookers = new List<InductionCookerNode>();
            List<EjectionSeatNode> ejectionSeats = new List<EjectionSeatNode>();
            List<GeneEditorNode> geneEditors = new List<GeneEditorNode>();
            List<SupercomputerNode> supercomputers = new List<SupercomputerNode>();
            List<IndustrialDesalinatorNode> desalinators = new List<IndustrialDesalinatorNode>();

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

                if (ep.Kind == PowerEndpointKind.CapacitorBank && ep.CapacitorBank != null && ep.CapacitorBank.IsPlaced)
                {
                    CapacitorBankNode cap = ep.CapacitorBank;
                    capacitorBanks.Add(cap);
                    state.TotalStoredWh += cap.StoredWh;
                    state.TotalCapacityWh += cap.capacityWh;
                    totalMaxDischargeW += cap.GetAvailableDischargeW();
                    totalMaxChargeW += cap.GetRequestedChargeW();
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

                if (ep.Kind == PowerEndpointKind.SmallSprinkler && ep.SmallSprinkler != null && ep.SmallSprinkler.IsPlaced)
                {
                    SmallSprinklerNode spr = ep.SmallSprinkler;
                    smallSprinklers.Add(spr);
                    state.TotalConsumerCount++;
                    if (spr.IsDemandingPower)
                    {
                        state.DemandW += spr.EffectiveDemandPowerW;
                        state.ActiveConsumerCount++;
                    }
                    continue;
                }

                if (ep.Kind == PowerEndpointKind.InductionCooker && ep.InductionCooker != null && ep.InductionCooker.IsPlaced && ep.InductionCooker.IsInstalled)
                {
                    InductionCookerNode cooker = ep.InductionCooker;
                    inductionCookers.Add(cooker);
                    state.TotalConsumerCount++;
                    if (cooker.IsDemandingPower)
                    {
                        state.DemandW += cooker.EffectiveDemandPowerW;
                        state.ActiveConsumerCount++;
                    }
                    continue;
                }

                if (ep.Kind == PowerEndpointKind.EjectionSeat && ep.EjectionSeat != null && ep.EjectionSeat.IsPlaced)
                {
                    EjectionSeatNode seat = ep.EjectionSeat;
                    ejectionSeats.Add(seat);
                    state.TotalConsumerCount++;
                    float demandW = seat.CurrentPowerDemandW;
                    if (demandW > 0.01f)
                    {
                        state.DemandW += demandW;
                        state.ActiveConsumerCount++;
                    }
                    continue;
                }

                if (ep.Kind == PowerEndpointKind.GeneEditor && ep.GeneEditor != null && ep.GeneEditor.IsPlaced)
                {
                    GeneEditorNode editor = ep.GeneEditor;
                    geneEditors.Add(editor);
                    state.TotalConsumerCount++;
                    float demandW = editor.CurrentPowerDemandW;
                    if (demandW > 0.01f)
                    {
                        state.DemandW += demandW;
                        state.ActiveConsumerCount++;
                    }
                    continue;
                }

                if (ep.Kind == PowerEndpointKind.Supercomputer && ep.Supercomputer != null && ep.Supercomputer.IsPlaced)
                {
                    SupercomputerNode compNode = ep.Supercomputer;
                    supercomputers.Add(compNode);
                    state.TotalConsumerCount++;
                    float demandW = compNode.EffectiveDemandPowerW;
                    if (demandW > 0.01f)
                    {
                        state.DemandW += demandW;
                        state.ActiveConsumerCount++;
                    }
                    continue;
                }

                if (ep.Kind == PowerEndpointKind.IndustrialDesalinator && ep.IndustrialDesalinator != null && ep.IndustrialDesalinator.IsPlaced)
                {
                    IndustrialDesalinatorNode desalNode = ep.IndustrialDesalinator;
                    desalinators.Add(desalNode);
                    state.TotalConsumerCount++;
                    if (desalNode.IsDemandingPower)
                    {
                        float demandW = desalNode.EffectiveDemandPowerW;
                        if (demandW > 0.01f)
                        {
                            state.DemandW += demandW;
                            state.ActiveConsumerCount++;
                        }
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

            PowerBalanceInput balanceInput = new PowerBalanceInput();
            balanceInput.GenerationW = state.GenerationW;
            balanceInput.DemandW = state.DemandW;
            balanceInput.MaxStorageChargeW = totalMaxChargeW;
            balanceInput.MaxStorageDischargeW = totalMaxDischargeW;
            balanceInput.HasAnyGenerator = state.HasAnyGenerator;
            balanceInput.WasTripped = alreadyTripped;
            // 仅房主/主机权威判定新跳闸；客机完全遵循房主快照同步的 TrippedEndpoints，避免因本地时钟/风速差异误跳或刷屏
            balanceInput.SuppressTrip = PowerGridPersistence.HasPendingRestore || !IndustrialNetworkSync.IsHostAuthority;

            PowerBalanceResult balance = PowerBalanceSolver.Solve(balanceInput);
            state.IsTripped = balance.IsTripped;
            state.ConsumedW = balance.ConsumedW;
            state.StorageChargeW = balance.StorageChargeW;
            state.StorageDischargeW = balance.StorageDischargeW;
            state.LoadRatio = balance.LoadRatio;
            state.SupplyCapacityRatio = balance.SupplyCapacityRatio;

            if (balance.IsTripped)
            {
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
                        ForcePauseConsumerBattery(bat);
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
                    else if (gep.Kind == PowerEndpointKind.IndustrialWindTurbine && gep.WindTurbine != null)
                    {
                        handledWindTurbines.Add(gep.WindTurbine);
                        gep.WindTurbine.SetGridLoadTelemetry(true, 0f, 0f, true);
                    }
                    else if (gep.Kind == PowerEndpointKind.SolarPanel && gep.SolarPanel != null)
                    {
                        handledSolarPanels.Add(gep.SolarPanel);
                        gep.SolarPanel.SetGridLoadTelemetry(true, 0f, 0f, true);
                    }
                    else if (gep.Kind == PowerEndpointKind.BiofuelTurbine && gep.BiofuelTurbine != null)
                    {
                        handledBiofuelTurbines.Add(gep.BiofuelTurbine);
                        gep.BiofuelTurbine.SetGridLoadTelemetry(true, 0f, 0f, true);
                    }
                }

                for (int i = 0; i < batteryBanks.Count; i++)
                {
                    BatteryBankNode bank = batteryBanks[i];
                    handledBanks.Add(bank);
                    bank.SetTelemetry(true, true, 0f, 0f, bank.StoredWh > 0.01f ? bank.selfDischargeW : 0f);
                    bank.ApplyEnergyStep(0f, 0f, dt);
                }

                for (int i = 0; i < capacitorBanks.Count; i++)
                {
                    CapacitorBankNode cap = capacitorBanks[i];
                    handledCapacitors.Add(cap);
                    cap.SetTelemetry(true, true, 0f, 0f, cap.StoredWh > 0.01f ? cap.selfDischargeW : 0f);
                    cap.ApplyEnergyStep(0f, 0f, dt);
                }

                ApplyConsumerGridStates(
                    false, true,
                    industrialLamps, handledLamps,
                    electricEngines, handledEngines,
                    chargingStations, handledStations,
                    processors, handledProcessors,
                    radars, handledRadars,
                    cannons, handledCannons,
                    terminals, handledTerminals,
                    smallSprinklers, handledSprinklers,
                    inductionCookers, handledCookers,
                    ejectionSeats, handledEjectionSeats,
                    geneEditors, handledGeneEditors,
                    supercomputers, handledSupercomputers,
                    desalinators, handledDesalinators);

                if (balance.NewlyTripped && IndustrialNetworkSync.IsHostAuthority)
                {
                    NotifyCircuitBreakerTripped(state);
                    PlaySubnetworkBreakerAudio(comp, "shared_breaker_open.wav", 0.90f);
                    PowerEndpoint rep = default(PowerEndpoint);
                    for (int i = 0; i < comp.Count; i++)
                    {
                        if (!comp[i].IsValid) continue;
                        if (!rep.IsValid || (!rep.CanResetBreaker && comp[i].CanResetBreaker))
                        {
                            rep = comp[i];
                            if (rep.CanResetBreaker) break;
                        }
                    }
                    if (rep.IsValid)
                    {
                        if (newlyTrippedBroadcasts == null) newlyTrippedBroadcasts = new List<PowerEndpoint>();
                        newlyTrippedBroadcasts.Add(rep);
                    }
                }
                return;
            }

            // 未跳闸：记录子网状态并分配发电与储能充放电
            for (int i = 0; i < comp.Count; i++)
            {
                EndpointNetworkStates[comp[i]] = state;
            }

            if (balance.IsPowered)
            {
                float actualChargeW = balance.StorageChargeW;
                float actualDischargeW = balance.StorageDischargeW;
                float generatorLoadRatio = balance.GeneratorLoadRatio;

                for (int i = 0; i < consumerBatteries.Count; i++)
                {
                    if (consumerBatteries[i] != null)
                    {
                        PoweredBatteries.Add(consumerBatteries[i]);
                    }
                }

                CablePowerState cableState = balance.IsHighLoad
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
                    else if (gep.Kind == PowerEndpointKind.IndustrialWindTurbine && gep.WindTurbine != null)
                    {
                        handledWindTurbines.Add(gep.WindTurbine);
                        gep.WindTurbine.SetGridLoadTelemetry(true, assignedW, generatorLoadRatio, false);
                    }
                    else if (gep.Kind == PowerEndpointKind.SolarPanel && gep.SolarPanel != null)
                    {
                        handledSolarPanels.Add(gep.SolarPanel);
                        gep.SolarPanel.SetGridLoadTelemetry(true, assignedW, generatorLoadRatio, false);
                    }
                    else if (gep.Kind == PowerEndpointKind.BiofuelTurbine && gep.BiofuelTurbine != null)
                    {
                        handledBiofuelTurbines.Add(gep.BiofuelTurbine);
                        gep.BiofuelTurbine.SetGridLoadTelemetry(true, assignedW, generatorLoadRatio, false);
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

                // 按充/放电功率能力比例分配各电容模块的充/放电功率（电容高功率自然优先承担瞬态峰值）
                for (int i = 0; i < capacitorBanks.Count; i++)
                {
                    CapacitorBankNode cap = capacitorBanks[i];
                    handledCapacitors.Add(cap);

                    float capChargeW = 0f;
                    float capDischargeW = 0f;
                    if (actualChargeW > 0.01f && totalMaxChargeW > 0.01f)
                    {
                        capChargeW = actualChargeW * (cap.GetRequestedChargeW() / totalMaxChargeW);
                    }
                    else if (actualDischargeW > 0.01f && totalMaxDischargeW > 0.01f)
                    {
                        capDischargeW = actualDischargeW * (cap.GetAvailableDischargeW() / totalMaxDischargeW);
                    }

                    cap.SetTelemetry(true, false, capChargeW, capDischargeW, cap.StoredWh > 0.01f ? cap.selfDischargeW : 0f);
                    cap.ApplyEnergyStep(capChargeW, capDischargeW, dt);
                }

                ApplyConsumerGridStates(
                    true, false,
                    industrialLamps, handledLamps,
                    electricEngines, handledEngines,
                    chargingStations, handledStations,
                    processors, handledProcessors,
                    radars, handledRadars,
                    cannons, handledCannons,
                    terminals, handledTerminals,
                    smallSprinklers, handledSprinklers,
                    inductionCookers, handledCookers,
                    ejectionSeats, handledEjectionSeats,
                    geneEditors, handledGeneEditors,
                    supercomputers, handledSupercomputers,
                    desalinators, handledDesalinators);
            }
            else
            {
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
                    else if (gep.Kind == PowerEndpointKind.IndustrialWindTurbine && gep.WindTurbine != null)
                    {
                        handledWindTurbines.Add(gep.WindTurbine);
                        gep.WindTurbine.SetGridLoadTelemetry(true, 0f, 0f, false);
                    }
                    else if (gep.Kind == PowerEndpointKind.SolarPanel && gep.SolarPanel != null)
                    {
                        handledSolarPanels.Add(gep.SolarPanel);
                        gep.SolarPanel.SetGridLoadTelemetry(true, 0f, 0f, false);
                    }
                    else if (gep.Kind == PowerEndpointKind.BiofuelTurbine && gep.BiofuelTurbine != null)
                    {
                        handledBiofuelTurbines.Add(gep.BiofuelTurbine);
                        gep.BiofuelTurbine.SetGridLoadTelemetry(true, 0f, 0f, false);
                    }
                }

                for (int i = 0; i < batteryBanks.Count; i++)
                {
                    BatteryBankNode bank = batteryBanks[i];
                    handledBanks.Add(bank);
                    bank.SetTelemetry(true, false, 0f, 0f, bank.StoredWh > 0.01f ? bank.selfDischargeW : 0f);
                    bank.ApplyEnergyStep(0f, 0f, dt);
                }

                for (int i = 0; i < capacitorBanks.Count; i++)
                {
                    CapacitorBankNode cap = capacitorBanks[i];
                    handledCapacitors.Add(cap);
                    cap.SetTelemetry(true, false, 0f, 0f, cap.StoredWh > 0.01f ? cap.selfDischargeW : 0f);
                    cap.ApplyEnergyStep(0f, 0f, dt);
                }

                ApplyConsumerGridStates(
                    false, false,
                    industrialLamps, handledLamps,
                    electricEngines, handledEngines,
                    chargingStations, handledStations,
                    processors, handledProcessors,
                    radars, handledRadars,
                    cannons, handledCannons,
                    terminals, handledTerminals,
                    smallSprinklers, handledSprinklers,
                    inductionCookers, handledCookers,
                    ejectionSeats, handledEjectionSeats,
                    geneEditors, handledGeneEditors,
                    supercomputers, handledSupercomputers,
                    desalinators, handledDesalinators);
            }
        }

        private static void ApplyConsumerGridStates(
            bool powered,
            bool tripped,
            List<IndustrialLampNode> industrialLamps,
            HashSet<IndustrialLampNode> handledLamps,
            List<ElectricEngineNode> electricEngines,
            HashSet<ElectricEngineNode> handledEngines,
            List<ToolChargingStationNode> chargingStations,
            HashSet<ToolChargingStationNode> handledStations,
            List<IndustrialProcessorNode> processors,
            HashSet<IndustrialProcessorNode> handledProcessors,
            List<PhasedArrayRadarNode> radars,
            HashSet<PhasedArrayRadarNode> handledRadars,
            List<CationCannonNode> cannons,
            HashSet<CationCannonNode> handledCannons,
            List<RadarTerminalNode> terminals,
            HashSet<RadarTerminalNode> handledTerminals,
            List<SmallSprinklerNode> smallSprinklers,
            HashSet<SmallSprinklerNode> handledSprinklers,
            List<InductionCookerNode> inductionCookers,
            HashSet<InductionCookerNode> handledCookers,
            List<EjectionSeatNode> ejectionSeats,
            HashSet<EjectionSeatNode> handledEjectionSeats,
            List<GeneEditorNode> geneEditors,
            HashSet<GeneEditorNode> handledGeneEditors,
            List<SupercomputerNode> supercomputers,
            HashSet<SupercomputerNode> handledSupercomputers,
            List<IndustrialDesalinatorNode> desalinators,
            HashSet<IndustrialDesalinatorNode> handledDesalinators)
        {
            for (int i = 0; i < industrialLamps.Count; i++)
            {
                IndustrialLampNode lamp = industrialLamps[i];
                handledLamps.Add(lamp);
                lamp.SetGridState(powered, tripped);
            }

            for (int i = 0; i < electricEngines.Count; i++)
            {
                ElectricEngineNode engine = electricEngines[i];
                handledEngines.Add(engine);
                engine.SetGridState(powered, tripped);
            }

            for (int i = 0; i < chargingStations.Count; i++)
            {
                ToolChargingStationNode station = chargingStations[i];
                handledStations.Add(station);
                station.SetGridState(powered, tripped);
            }

            for (int i = 0; i < processors.Count; i++)
            {
                IndustrialProcessorNode proc = processors[i];
                handledProcessors.Add(proc);
                proc.SetGridState(powered, tripped);
            }

            for (int i = 0; i < radars.Count; i++)
            {
                PhasedArrayRadarNode radar = radars[i];
                handledRadars.Add(radar);
                radar.SetGridState(powered, tripped);
            }

            for (int i = 0; i < cannons.Count; i++)
            {
                CationCannonNode cannon = cannons[i];
                handledCannons.Add(cannon);
                cannon.SetGridState(powered, tripped);
            }

            for (int i = 0; i < terminals.Count; i++)
            {
                RadarTerminalNode term = terminals[i];
                handledTerminals.Add(term);
                term.SetGridState(powered, tripped);
            }

            for (int i = 0; i < smallSprinklers.Count; i++)
            {
                SmallSprinklerNode spr = smallSprinklers[i];
                handledSprinklers.Add(spr);
                spr.SetGridState(powered, tripped);
            }

            for (int i = 0; i < inductionCookers.Count; i++)
            {
                InductionCookerNode cooker = inductionCookers[i];
                handledCookers.Add(cooker);
                cooker.SetGridState(powered, tripped);
            }

            for (int i = 0; i < ejectionSeats.Count; i++)
            {
                EjectionSeatNode seat = ejectionSeats[i];
                handledEjectionSeats.Add(seat);
                seat.SetGridState(powered, tripped);
            }

            for (int i = 0; i < geneEditors.Count; i++)
            {
                GeneEditorNode editor = geneEditors[i];
                handledGeneEditors.Add(editor);
                editor.SetGridPowerState(powered, tripped);
            }

            for (int i = 0; i < supercomputers.Count; i++)
            {
                SupercomputerNode comp = supercomputers[i];
                handledSupercomputers.Add(comp);
                comp.SetGridState(powered, tripped);
            }

            for (int i = 0; i < desalinators.Count; i++)
            {
                IndustrialDesalinatorNode desal = desalinators[i];
                handledDesalinators.Add(desal);
                desal.SetGridState(powered, tripped);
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

        private const float GridBreakerAudioMinDist = 10.0f;
        private const float GridBreakerAudioMaxDist = 42.0f;

        internal static void PlayBreakerAudioForEndpoint(PowerEndpoint endpoint, string clipName, float volume)
        {
            if (!RuntimeServices.HasClient || !endpoint.IsValid)
            {
                return;
            }
            Dictionary<PowerEndpoint, List<PowerEndpoint>> adj = BuildAdjacencyGraph();
            List<PowerEndpoint> component = CollectComponent(adj, endpoint);
            if (component.Count == 0)
            {
                component.Add(endpoint);
            }
            PlaySubnetworkBreakerAudio(component, clipName, volume);
        }

        private static void PlaySubnetworkBreakerAudio(List<PowerEndpoint> comp, string clipName, float volume)
        {
            if (!RuntimeServices.HasClient || comp == null || comp.Count == 0 || string.IsNullOrEmpty(clipName))
            {
                return;
            }

            Vector3 listenerPos;
            Camera cam = Helper.MainCamera;
            if (cam != null)
            {
                listenerPos = cam.transform.position;
            }
            else
            {
                Network_Player localPlayer = IndustrialRaft.Compat.RaftGameFacade.LocalPlayer;
                if (localPlayer == null)
                {
                    return;
                }
                listenerPos = localPlayer.transform.position;
            }

            float bestSqrDist = float.MaxValue;
            Vector3 bestPos = Vector3.zero;
            bool found = false;
            for (int i = 0; i < comp.Count; i++)
            {
                PowerEndpoint ep = comp[i];
                if (!ep.IsValid)
                {
                    continue;
                }
                Vector3 p = ep.GetWorldCenter();
                float sqr = (p - listenerPos).sqrMagnitude;
                if (sqr < bestSqrDist)
                {
                    bestSqrDist = sqr;
                    bestPos = p;
                    found = true;
                }
            }

            if (!found || bestSqrDist > GridBreakerAudioMaxDist * GridBreakerAudioMaxDist)
            {
                return;
            }

            RuntimeServices.Audio.PlayOneShot3D(
                clipName,
                bestPos,
                volume,
                GridBreakerAudioMinDist,
                GridBreakerAudioMaxDist,
                0.02f);
        }

        private static void NotifyCircuitBreakerTripped(PowerGridNetworkState state)
        {
            string msg = LocalizationStore.T(
                "hud.power.grid_tripped_toast",
                state.DemandW, state.GenerationW);

            if (IndustrialRaftPlugin.Log != null)
            {
                IndustrialRaftPlugin.Log.LogWarning("[IndustrialRaft] " + msg);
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

        private static void SyncBatteryIndicatorLights()
        {
            if (!RuntimeServices.HasClient)
            {
                return;
            }

            bool tripFlashOn = Mathf.Sin(Time.time * 14f) > 0f;

            foreach (Battery bat in PoweredBatteries)
            {
                if (bat != null && (bat.BatterySlotIsEmpty || BatteryPowerPatches.IsConnectorInstalled(bat)))
                {
                    SetBatteryHolderEmission(bat, new Color(0.10f, 0.95f, 0.72f, 1f));
                    PreviouslyLitBatteries.Add(bat);
                }
            }

            foreach (Battery bat in TrippedBatteries)
            {
                if (bat != null && (bat.BatterySlotIsEmpty || BatteryPowerPatches.IsConnectorInstalled(bat)))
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
                    if (bat.BatterySlotIsEmpty || BatteryPowerPatches.IsConnectorInstalled(bat))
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
