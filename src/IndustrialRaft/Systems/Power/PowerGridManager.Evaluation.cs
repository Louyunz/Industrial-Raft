using System;
using System.Collections.Generic;
using IndustrialRaft.Core;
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

            PruneInvalidTrippedEndpoints();

            HashSet<Battery> prevPowered = new HashSet<Battery>(PoweredBatteries);
            PoweredBatteries.Clear();
            TrippedBatteries.Clear();
            EndpointNetworkStates.Clear();

            Dictionary<PowerEndpoint, List<PowerEndpoint>> adj = BuildAdjacencyGraph();
            HashSet<PowerEndpoint> globalVisited = new HashSet<PowerEndpoint>();
            HashSet<IPowerGridNode> handledNodes = new HashSet<IPowerGridNode>();
            List<PowerEndpoint> newlyTrippedBroadcasts = null;

            List<List<PowerEndpoint>> components = new List<List<PowerEndpoint>>();
            Dictionary<PowerEndpoint, int> endpointToGridId = new Dictionary<PowerEndpoint, int>();
            List<Systems.DigitalStorage.ElectricalGridSummary> gridSummaries = new List<Systems.DigitalStorage.ElectricalGridSummary>();

            foreach (PowerEndpoint root in adj.Keys)
            {
                if (!globalVisited.Add(root))
                {
                    continue;
                }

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

                int gridId = components.Count;
                components.Add(comp);

                Systems.DigitalStorage.ElectricalGridSummary summary = new Systems.DigitalStorage.ElectricalGridSummary();
                float genW = 0f;
                float dischargeW = 0f;
                for (int i = 0; i < comp.Count; i++)
                {
                    PowerEndpoint ep = comp[i];
                    endpointToGridId[ep] = gridId;
                    if (TrippedEndpoints.Contains(ep))
                    {
                        summary.IsAlreadyTripped = true;
                    }
                    IPowerStorageNode st = ep.Node as IPowerStorageNode;
                    if (st != null && PowerEndpoint.IsNodeAlive(st) && st.IsPowerNodePlaced)
                    {
                        dischargeW += st.GetAvailableDischargeW();
                    }
                    else if (PowerRatings.IsGeneratorEndpoint(ep))
                    {
                        summary.HasAnyPowerSource = true;
                        float ratedMaxW;
                        genW += PowerRatings.GetGeneratorOutputW(ep, out ratedMaxW);
                    }
                }
                if (dischargeW > PowerBalanceSolver.EpsilonW)
                {
                    summary.HasAnyPowerSource = true;
                }
                summary.HasActiveSupply = (genW + dischargeW) > PowerBalanceSolver.EpsilonW;
                gridSummaries.Add(summary);
            }

            // Two-phase ME data network power pooling (pre-solve hook):
            // deterministically distributes each ME data component's total wattage across its highest-tier electrical grids.
            Systems.DigitalStorage.DigitalStorageNetworkManager.PrepareMeNetworkPowerFeeds(endpointToGridId, gridSummaries);

            for (int c = 0; c < components.Count; c++)
            {
                EvaluateSubnetwork(components[c], dt, handledNodes, ref newlyTrippedBroadcasts);
            }

            // 未连接任何电网的独立设备恢复离线/单机状态
            for (int i = 0; i < RegisteredNodes.Count; i++)
            {
                IPowerGridNode node = RegisteredNodes[i];
                if (!PowerEndpoint.IsNodeAlive(node) || handledNodes.Contains(node))
                {
                    continue;
                }

                IPowerGeneratorNode gen = node as IPowerGeneratorNode;
                if (gen != null)
                {
                    gen.SetGridLoadTelemetry(false, 0f, 0f, false);
                    continue;
                }

                IPowerStorageNode storage = node as IPowerStorageNode;
                if (storage != null)
                {
                    storage.SetTelemetry(false, false, 0f, 0f, storage.StoredWh > 0.01f ? storage.SelfDischargeW : 0f);
                    continue;
                }

                IPowerConsumerNode consumer = node as IPowerConsumerNode;
                if (consumer != null)
                {
                    consumer.SetGridPowerState(false, false);
                }
            }

            // Two-phase ME data network power pooling (post-solve hook):
            // propagates unified HasMePower / IsMeTripped across all devices and data cables in each ME component.
            Systems.DigitalStorage.DigitalStorageNetworkManager.FinalizeMeNetworkPowerStates();

            // 原版用电器失去供电时立刻停机（防止跳闸或断线后残余运行）
            foreach (Battery bat in prevPowered)
            {
                if (bat != null && !PoweredBatteries.Contains(bat))
                {
                    ForcePauseConsumerBattery(bat);
                }
            }

            // 曾因跳闸/断电被强制停机的手动开关类设备，在恢复供电后自动还原开关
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
                    if (PoweredBatteries.Contains(bat) && !TrippedBatteries.Contains(bat))
                    {
                        if (bat.BatterySlotIsEmpty || BatteryPowerPatches.IsConnectorInstalled(bat))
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
            HashSet<IPowerGridNode> handledNodes,
            ref List<PowerEndpoint> newlyTrippedBroadcasts)
        {
            PowerGridNetworkState state = new PowerGridNetworkState();
            List<PowerEndpoint> generatorEndpoints = new List<PowerEndpoint>();
            List<float> generatorOutputs = new List<float>();
            List<Battery> consumerBatteries = new List<Battery>();
            List<IPowerCableNode> cableNodes = new List<IPowerCableNode>();
            List<IPowerStorageNode> storageNodes = new List<IPowerStorageNode>();
            List<IPowerConsumerNode> consumerNodes = new List<IPowerConsumerNode>();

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

                IPowerCableNode cable = ep.Node as IPowerCableNode;
                if (cable != null && PowerEndpoint.IsNodeAlive(cable))
                {
                    cableNodes.Add(cable);
                    handledNodes.Add(cable);
                    continue;
                }

                IPowerStorageNode storage = ep.Node as IPowerStorageNode;
                if (storage != null && PowerEndpoint.IsNodeAlive(storage) && storage.IsPowerNodePlaced)
                {
                    storageNodes.Add(storage);
                    state.TotalStoredWh += storage.StoredWh;
                    state.TotalCapacityWh += storage.CapacityWh;
                    totalMaxDischargeW += storage.GetAvailableDischargeW();
                    totalMaxChargeW += storage.GetRequestedChargeW();
                    continue;
                }

                IPowerConsumerNode consumer = ep.Node as IPowerConsumerNode;
                if (consumer != null && PowerEndpoint.IsNodeAlive(consumer) && consumer.IsPowerNodePlaced)
                {
                    consumerNodes.Add(consumer);
                    state.TotalConsumerCount++;
                    float demandW = consumer.CurrentPowerGridDemandW;
                    if (demandW > 0.01f)
                    {
                        state.DemandW += demandW;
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
                    bool isDemanding;
                    string machineName;
                    PowerRatings.EvaluateConsumer(ep.Battery, out ratedW, out isDemanding, out machineName);
                    if (isDemanding)
                    {
                        state.DemandW += ratedW;
                        state.ActiveConsumerCount++;
                    }
                }
            }

            PowerBalanceResult balance = PowerBalanceSolver.Solve(new PowerBalanceInput
            {
                GenerationW = state.GenerationW,
                DemandW = state.DemandW,
                MaxStorageChargeW = totalMaxChargeW,
                MaxStorageDischargeW = totalMaxDischargeW,
                HasAnyGenerator = state.HasAnyGenerator,
                WasTripped = alreadyTripped,
                SuppressTrip = PowerGridPersistence.HasPendingRestore || !IndustrialNetworkSync.IsHostAuthority
            });

            state.IsPowered = balance.IsPowered;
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

                for (int i = 0; i < cableNodes.Count; i++)
                {
                    cableNodes[i].SetGridVisualState(CablePowerState.Tripped);
                }

                for (int i = 0; i < consumerBatteries.Count; i++)
                {
                    if (consumerBatteries[i] != null)
                    {
                        TrippedBatteries.Add(consumerBatteries[i]);
                        ForcePauseConsumerBattery(consumerBatteries[i]);
                    }
                }

                for (int i = 0; i < generatorEndpoints.Count; i++)
                {
                    IPowerGeneratorNode gen = generatorEndpoints[i].Node as IPowerGeneratorNode;
                    if (gen != null)
                    {
                        handledNodes.Add(gen);
                        gen.SetGridLoadTelemetry(true, 0f, 0f, true);
                    }
                }

                for (int i = 0; i < storageNodes.Count; i++)
                {
                    IPowerStorageNode st = storageNodes[i];
                    handledNodes.Add(st);
                    st.SetTelemetry(true, true, 0f, 0f, st.StoredWh > 0.01f ? st.SelfDischargeW : 0f);
                    st.ApplyEnergyStep(0f, 0f, dt);
                }

                ApplyConsumerGridStates(false, true, consumerNodes, handledNodes);

                if (balance.NewlyTripped)
                {
                    if (_tripToastCooldown <= 0f)
                    {
                        _tripToastCooldown = 2.5f;
                        NotifyCircuitBreakerTripped(state);
                    }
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

                for (int i = 0; i < generatorEndpoints.Count; i++)
                {
                    PowerEndpoint gep = generatorEndpoints[i];
                    float genOutW = generatorOutputs[i];
                    float assignedW = genOutW * generatorLoadRatio;

                    IPowerGeneratorNode gen = gep.Node as IPowerGeneratorNode;
                    if (gen != null)
                    {
                        handledNodes.Add(gen);
                        gen.SetGridLoadTelemetry(true, assignedW, generatorLoadRatio, false);
                    }
                    else if (gep.IsBatteryChargerSlot() && dt > 0f && assignedW > 0.01f)
                    {
                        ConsumeBiofuelForCharger(gep.Battery.GetComponentInParent<BatteryCharger>(), assignedW, dt);
                    }
                }

                for (int i = 0; i < storageNodes.Count; i++)
                {
                    IPowerStorageNode st = storageNodes[i];
                    handledNodes.Add(st);

                    float stChargeW = 0f;
                    float stDischargeW = 0f;
                    if (actualChargeW > 0.01f && totalMaxChargeW > 0.01f)
                    {
                        stChargeW = actualChargeW * (st.GetRequestedChargeW() / totalMaxChargeW);
                    }
                    else if (actualDischargeW > 0.01f && totalMaxDischargeW > 0.01f)
                    {
                        stDischargeW = actualDischargeW * (st.GetAvailableDischargeW() / totalMaxDischargeW);
                    }

                    st.SetTelemetry(true, false, stChargeW, stDischargeW, st.StoredWh > 0.01f ? st.SelfDischargeW : 0f);
                    st.ApplyEnergyStep(stChargeW, stDischargeW, dt);
                }

                ApplyConsumerGridStates(true, false, consumerNodes, handledNodes);
            }
            else
            {
                for (int i = 0; i < cableNodes.Count; i++)
                {
                    cableNodes[i].SetGridVisualState(CablePowerState.Unpowered);
                }

                for (int i = 0; i < generatorEndpoints.Count; i++)
                {
                    IPowerGeneratorNode gen = generatorEndpoints[i].Node as IPowerGeneratorNode;
                    if (gen != null)
                    {
                        handledNodes.Add(gen);
                        gen.SetGridLoadTelemetry(true, 0f, 0f, false);
                    }
                }

                for (int i = 0; i < storageNodes.Count; i++)
                {
                    IPowerStorageNode st = storageNodes[i];
                    handledNodes.Add(st);
                    st.SetTelemetry(true, false, 0f, 0f, st.StoredWh > 0.01f ? st.SelfDischargeW : 0f);
                    st.ApplyEnergyStep(0f, 0f, dt);
                }

                ApplyConsumerGridStates(false, false, consumerNodes, handledNodes);
            }
        }

        private static void ApplyConsumerGridStates(
            bool powered,
            bool tripped,
            List<IPowerConsumerNode> consumers,
            HashSet<IPowerGridNode> handledNodes)
        {
            for (int i = 0; i < consumers.Count; i++)
            {
                IPowerConsumerNode consumer = consumers[i];
                handledNodes.Add(consumer);
                consumer.SetGridPowerState(powered, tripped);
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

            ModLog.Warning("[IndustrialRaft] " + msg);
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
