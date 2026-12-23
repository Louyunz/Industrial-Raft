using System;
using System.Collections.Generic;
using System.Reflection;
using IndustrialRaft.Core;
using IndustrialRaft.Machines;
using IndustrialRaft.Patches;
using UnityEngine;

namespace IndustrialRaft.Systems
{
    public static partial class PowerGridManager
    {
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
            return PowerTopologyMath.AreRaftNeighbors(delta.x, delta.y, delta.z, isGeneratorLink);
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
        {//狗屎，神经病啊写一百个for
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

            for (int wt = 0; wt < WindTurbines.Count; wt++)
            {
                if (WindTurbines[wt] == null || !WindTurbines[wt].IsPlaced)
                {
                    continue;
                }
                Vector3 wtBasePos = WindTurbines[wt].GetCableBaseWorldPosition();
                AddApplianceArmTarget(applianceArmsByCable, FindNearestCableNodeForAppliance(wtBasePos), wtBasePos);
            }

            for (int spn = 0; spn < SolarPanels.Count; spn++)
            {
                if (SolarPanels[spn] == null || !SolarPanels[spn].IsPlaced)
                {
                    continue;
                }
                Vector3 spnBasePos = SolarPanels[spn].GetCableBaseWorldPosition();
                AddApplianceArmTarget(applianceArmsByCable, FindNearestCableNodeForAppliance(spnBasePos), spnBasePos);
            }

            for (int bt = 0; bt < BiofuelTurbines.Count; bt++)
            {
                if (BiofuelTurbines[bt] == null || !BiofuelTurbines[bt].IsPlaced)
                {
                    continue;
                }
                Vector3 btBasePos = BiofuelTurbines[bt].GetCableBaseWorldPosition();
                AddApplianceArmTarget(applianceArmsByCable, FindNearestCableNodeForAppliance(btBasePos), btBasePos);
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

            for (int cbIdx = 0; cbIdx < CapacitorBanks.Count; cbIdx++)
            {
                if (CapacitorBanks[cbIdx] == null || !CapacitorBanks[cbIdx].IsPlaced)
                {
                    continue;
                }
                Vector3 capBasePos = GetApplianceCableBasePosition(CapacitorBanks[cbIdx].transform);
                AddApplianceArmTarget(applianceArmsByCable, FindNearestCableNodeForAppliance(capBasePos), capBasePos);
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

            for (int sp = 0; sp < SmallSprinklers.Count; sp++)
            {
                if (SmallSprinklers[sp] == null || !SmallSprinklers[sp].IsPlaced)
                {
                    continue;
                }
                Vector3 spBasePos = SmallSprinklers[sp].GetCableBaseWorldPosition();
                AddApplianceArmTarget(applianceArmsByCable, FindNearestCableNodeForAppliance(spBasePos), spBasePos);
            }

            for (int ic = 0; ic < InductionCookers.Count; ic++)
            {
                if (InductionCookers[ic] == null || !InductionCookers[ic].IsPlaced || !InductionCookers[ic].IsInstalled)
                {
                    continue;
                }
                Vector3 icBasePos = InductionCookers[ic].GetCableBaseWorldPosition();
                AddApplianceArmTarget(applianceArmsByCable, FindNearestCableNodeForAppliance(icBasePos), icBasePos);
            }

            for (int ej = 0; ej < EjectionSeats.Count; ej++)
            {
                if (EjectionSeats[ej] == null || !EjectionSeats[ej].IsPlaced)
                {
                    continue;
                }
                Vector3 ejBasePos = EjectionSeats[ej].GetCableBaseWorldPosition();
                AddApplianceArmTarget(applianceArmsByCable, FindNearestCableNodeForAppliance(ejBasePos), ejBasePos);
            }

            for (int ge = 0; ge < GeneEditors.Count; ge++)
            {
                if (GeneEditors[ge] == null || !GeneEditors[ge].IsPlaced)
                {
                    continue;
                }
                Vector3 geBasePos = GeneEditors[ge].GetCableBaseWorldPosition();
                AddApplianceArmTarget(applianceArmsByCable, FindNearestCableNodeForAppliance(geBasePos), geBasePos);
            }

            for (int sc = 0; sc < Supercomputers.Count; sc++)
            {
                if (Supercomputers[sc] == null || !Supercomputers[sc].IsPlaced)
                {
                    continue;
                }
                Vector3 scBasePos = Supercomputers[sc].GetCableBaseWorldPosition();
                AddApplianceArmTarget(applianceArmsByCable, FindNearestCableNodeForAppliance(scBasePos), scBasePos);
            }

            for (int ds = 0; ds < IndustrialDesalinators.Count; ds++)
            {
                if (IndustrialDesalinators[ds] == null || !IndustrialDesalinators[ds].IsPlaced)
                {
                    continue;
                }
                Vector3 dsBasePos = IndustrialDesalinators[ds].GetCableBaseWorldPosition();
                AddApplianceArmTarget(applianceArmsByCable, FindNearestCableNodeForAppliance(dsBasePos), dsBasePos);
            }

            for (int cb = 0; cb < ConnectedBatteries.Count; cb++)
            {
                Battery bat = ConnectedBatteries[cb];
                if (bat == null || !BatteryPowerPatches.IsConnectorInstalled(bat))
                {
                    continue;
                }
                Vector3 batAnchorPos = bat.transform.TransformPoint(new Vector3(0f, 0.014f, 0.025f));
                AddApplianceArmTarget(applianceArmsByCable, FindNearestCableNodeForAppliance(batAnchorPos), batAnchorPos);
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

            for (int wt = 0; wt < WindTurbines.Count; wt++)
            {
                WindTurbineNode turbine = WindTurbines[wt];
                if (turbine == null || !turbine.IsPlaced) continue;
                DeckCableNode nearest = FindNearestCableNodeForAppliance(turbine.GetCableBaseWorldPosition());
                if (nearest != null)
                {
                    PowerEndpoint epCable = PowerEndpoint.FromCableNode(nearest);
                    PowerEndpoint epWt = PowerEndpoint.FromWindTurbine(turbine);
                    AddEdge(adj, epCable, epWt);
                    AddEdge(adj, epWt, epCable);
                }
            }

            for (int spn = 0; spn < SolarPanels.Count; spn++)
            {
                SolarPanelNode panel = SolarPanels[spn];
                if (panel == null || !panel.IsPlaced) continue;
                DeckCableNode nearest = FindNearestCableNodeForAppliance(panel.GetCableBaseWorldPosition());
                if (nearest != null)
                {
                    PowerEndpoint epCable = PowerEndpoint.FromCableNode(nearest);
                    PowerEndpoint epSp = PowerEndpoint.FromSolarPanel(panel);
                    AddEdge(adj, epCable, epSp);
                    AddEdge(adj, epSp, epCable);
                }
            }

            for (int bt = 0; bt < BiofuelTurbines.Count; bt++)
            {
                BiofuelTurbineNode turbine = BiofuelTurbines[bt];
                if (turbine == null || !turbine.IsPlaced) continue;
                DeckCableNode nearest = FindNearestCableNodeForAppliance(turbine.GetCableBaseWorldPosition());
                if (nearest != null)
                {
                    PowerEndpoint epCable = PowerEndpoint.FromCableNode(nearest);
                    PowerEndpoint epBt = PowerEndpoint.FromBiofuelTurbine(turbine);
                    AddEdge(adj, epCable, epBt);
                    AddEdge(adj, epBt, epCable);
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

            for (int cbIdx = 0; cbIdx < CapacitorBanks.Count; cbIdx++)
            {
                CapacitorBankNode cap = CapacitorBanks[cbIdx];
                if (cap == null || !cap.IsPlaced) continue;
                DeckCableNode nearest = FindNearestCableNodeForAppliance(GetApplianceCableBasePosition(cap.transform));
                if (nearest != null)
                {
                    PowerEndpoint epCable = PowerEndpoint.FromCableNode(nearest);
                    PowerEndpoint epCap = PowerEndpoint.FromCapacitorBank(cap);
                    AddEdge(adj, epCable, epCap);
                    AddEdge(adj, epCap, epCable);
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

            for (int sp = 0; sp < SmallSprinklers.Count; sp++)
            {
                SmallSprinklerNode sprinkler = SmallSprinklers[sp];
                if (sprinkler == null || !sprinkler.IsPlaced) continue;
                DeckCableNode nearest = FindNearestCableNodeForAppliance(sprinkler.GetCableBaseWorldPosition());
                if (nearest != null)
                {
                    PowerEndpoint epCable = PowerEndpoint.FromCableNode(nearest);
                    PowerEndpoint epSp = PowerEndpoint.FromSmallSprinkler(sprinkler);
                    AddEdge(adj, epCable, epSp);
                    AddEdge(adj, epSp, epCable);
                }
            }

            for (int ic = 0; ic < InductionCookers.Count; ic++)
            {
                InductionCookerNode cooker = InductionCookers[ic];
                if (cooker == null || !cooker.IsPlaced || !cooker.IsInstalled) continue;
                DeckCableNode nearest = FindNearestCableNodeForAppliance(cooker.GetCableBaseWorldPosition());
                if (nearest != null)
                {
                    PowerEndpoint epCable = PowerEndpoint.FromCableNode(nearest);
                    PowerEndpoint epCooker = PowerEndpoint.FromInductionCooker(cooker);
                    AddEdge(adj, epCable, epCooker);
                    AddEdge(adj, epCooker, epCable);
                }
            }

            for (int ej = 0; ej < EjectionSeats.Count; ej++)
            {
                EjectionSeatNode seat = EjectionSeats[ej];
                if (seat == null || !seat.IsPlaced) continue;
                DeckCableNode nearest = FindNearestCableNodeForAppliance(seat.GetCableBaseWorldPosition());
                if (nearest != null)
                {
                    PowerEndpoint epCable = PowerEndpoint.FromCableNode(nearest);
                    PowerEndpoint epSeat = PowerEndpoint.FromEjectionSeat(seat);
                    AddEdge(adj, epCable, epSeat);
                    AddEdge(adj, epSeat, epCable);
                }
            }

            for (int ge = 0; ge < GeneEditors.Count; ge++)
            {
                GeneEditorNode editor = GeneEditors[ge];
                if (editor == null || !editor.IsPlaced) continue;
                DeckCableNode nearest = FindNearestCableNodeForAppliance(editor.GetCableBaseWorldPosition());
                if (nearest != null)
                {
                    PowerEndpoint epCable = PowerEndpoint.FromCableNode(nearest);
                    PowerEndpoint epEditor = PowerEndpoint.FromGeneEditor(editor);
                    AddEdge(adj, epCable, epEditor);
                    AddEdge(adj, epEditor, epCable);
                }
            }

            for (int sc = 0; sc < Supercomputers.Count; sc++)
            {
                SupercomputerNode comp = Supercomputers[sc];
                if (comp == null || !comp.IsPlaced) continue;
                DeckCableNode nearest = FindNearestCableNodeForAppliance(comp.GetCableBaseWorldPosition());
                if (nearest != null)
                {
                    PowerEndpoint epCable = PowerEndpoint.FromCableNode(nearest);
                    PowerEndpoint epComp = PowerEndpoint.FromSupercomputer(comp);
                    AddEdge(adj, epCable, epComp);
                    AddEdge(adj, epComp, epCable);
                }
            }

            for (int ds = 0; ds < IndustrialDesalinators.Count; ds++)
            {
                IndustrialDesalinatorNode desal = IndustrialDesalinators[ds];
                if (desal == null || !desal.IsPlaced) continue;
                DeckCableNode nearest = FindNearestCableNodeForAppliance(desal.GetCableBaseWorldPosition());
                if (nearest != null)
                {
                    PowerEndpoint epCable = PowerEndpoint.FromCableNode(nearest);
                    PowerEndpoint epDesal = PowerEndpoint.FromIndustrialDesalinator(desal);
                    AddEdge(adj, epCable, epDesal);
                    AddEdge(adj, epDesal, epCable);
                }
            }

            for (int cb = 0; cb < ConnectedBatteries.Count; cb++)
            {
                Battery bat = ConnectedBatteries[cb];
                if (bat == null || !BatteryPowerPatches.IsConnectorInstalled(bat)) continue;
                Vector3 batAnchorPos = bat.transform.TransformPoint(new Vector3(0f, 0.014f, 0.025f));
                DeckCableNode nearest = FindNearestCableNodeForAppliance(batAnchorPos);
                if (nearest != null)
                {
                    PowerEndpoint epCable = PowerEndpoint.FromCableNode(nearest);
                    PowerEndpoint epBat = PowerEndpoint.FromBattery(bat);
                    AddEdge(adj, epCable, epBat);
                    AddEdge(adj, epBat, epCable);
                }
            }

            for (int i = 0; i < Links.Count; i++)
            {
                PowerWireLink l = Links[i];
                if (!l.EndpointA.IsValid || !l.EndpointB.IsValid)
                {
                    continue;
                }
                if (l.EndpointA.Kind == PowerEndpointKind.Battery && !BatteryPowerPatches.IsConnectorInstalled(l.EndpointA.Battery))
                {
                    continue;
                }
                if (l.EndpointB.Kind == PowerEndpointKind.Battery && !BatteryPowerPatches.IsConnectorInstalled(l.EndpointB.Battery))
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
    }
}
