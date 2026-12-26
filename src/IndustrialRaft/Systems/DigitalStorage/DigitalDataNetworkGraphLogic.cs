using System;
using System.Collections.Generic;
using IndustrialRaft.Systems;

namespace IndustrialRaft.Systems.DigitalStorage
{
    public enum MeNodeKind
    {
        None = 0,
        Drive = 1,
        Bus = 2,
        Terminal = 3,
        WirelessAp = 4,
        DataCable = 5
    }

    public struct MeGraphNodeInput
    {
        public int Index;
        public uint ObjectIndex;
        public MeNodeKind Kind;
        public int ShipId;
        public bool IsEnabled;
        public bool IsWallCable;
        public float LocalX;
        public float LocalY;
        public float LocalZ;
        public float SelfPowerDemandW;
        public bool CanActAsPowerFeed;
        public int ElectricalGridId;
    }

    public struct MeFiberEdgeInput
    {
        public int NodeIndexA;
        public int NodeIndexB;

        public MeFiberEdgeInput(int nodeIndexA, int nodeIndexB)
        {
            NodeIndexA = nodeIndexA;
            NodeIndexB = nodeIndexB;
        }
    }

    public struct ElectricalGridSummary
    {
        public bool HasActiveSupply;
        public bool HasAnyPowerSource;
        public bool IsAlreadyTripped;
    }

    public struct MeNodeSolveResult
    {
        public int NetworkId;
        public float AssignedGridDemandW;
        public float NetworkTotalDemandW;
        public bool IsSelectedPowerFeed;
    }

    public struct MeComponentPowerResult
    {
        public int NetworkId;
        public float TotalDemandW;
        public bool HasMePower;
        public bool IsMeTripped;
    }

    /// <summary>
    /// Pure C# 5 solver for ME data-network connectivity and two-phase pooled power allocation
    /// (ZERO UnityEngine dependencies; compiled standalone by scripts/test.ps1).
    /// </summary>
    public static class DigitalDataNetworkGraphLogic
    {
        public static bool IsDataCableKind(MeNodeKind kind)
        {
            return kind == MeNodeKind.DataCable;
        }

        public static bool IsMachineKind(MeNodeKind kind)
        {
            return kind == MeNodeKind.Drive
                || kind == MeNodeKind.Bus
                || kind == MeNodeKind.Terminal
                || kind == MeNodeKind.WirelessAp;
        }

        public static bool AreDataCablesAdjacent(float dx, float dy, float dz)
        {
            return PowerTopologyMath.AreRaftNeighbors(dx, dy, dz, false);
        }

        /// <summary>
        /// Checks adjacency between a machine base point and a data cable point.
        /// dx = cableX - machineX, dy = cableY - machineBaseY, dz = cableZ - machineZ.
        /// </summary>
        public static bool IsMachineAdjacentToDataCable(float dx, float dy, float dz, bool cableIsWallMounted)
        {
            float ax = Math.Abs(dx);
            float az = Math.Abs(dz);

            if (cableIsWallMounted)
            {
                float horizDist = (float)Math.Sqrt(ax * ax + az * az);
                return horizDist <= 1.15f && dy >= -0.25f && dy <= 1.55f;
            }

            float ay = Math.Abs(dy);
            if (ay >= 0.55f)
            {
                return false;
            }

            // Connects both when machine sits directly over the floor cable (dx=dz=0)
            // and when orthogonally adjacent on the 1.5m grid (rejecting diagonals).
            return (ax <= 1.95f && az < 0.55f) || (az <= 1.95f && ax < 0.55f);
        }

        public static bool AreMachinesDirectlyAdjacent(float dx, float dy, float dz)
        {
            float ax = Math.Abs(dx);
            float ay = Math.Abs(dy);
            float az = Math.Abs(dz);

            if (ay >= 0.55f)
            {
                return false;
            }

            return (ax > 0.70f && ax < 1.95f && az < 0.55f)
                || (az > 0.70f && az < 1.95f && ax < 0.55f);
        }

        public static bool AreNodesDataAdjacent(MeGraphNodeInput a, MeGraphNodeInput b)
        {
            if (a.Kind == MeNodeKind.None || b.Kind == MeNodeKind.None)
            {
                return false;
            }
            if (a.ShipId != b.ShipId)
            {
                return false;
            }

            bool aCable = IsDataCableKind(a.Kind);
            bool bCable = IsDataCableKind(b.Kind);

            if (aCable && bCable)
            {
                return AreDataCablesAdjacent(b.LocalX - a.LocalX, b.LocalY - a.LocalY, b.LocalZ - a.LocalZ);
            }

            if (aCable && IsMachineKind(b.Kind))
            {
                return IsMachineAdjacentToDataCable(
                    a.LocalX - b.LocalX,
                    a.LocalY - b.LocalY,
                    a.LocalZ - b.LocalZ,
                    a.IsWallCable);
            }

            if (bCable && IsMachineKind(a.Kind))
            {
                return IsMachineAdjacentToDataCable(
                    b.LocalX - a.LocalX,
                    b.LocalY - a.LocalY,
                    b.LocalZ - a.LocalZ,
                    b.IsWallCable);
            }

            if (IsMachineKind(a.Kind) && IsMachineKind(b.Kind))
            {
                return AreMachinesDirectlyAdjacent(b.LocalX - a.LocalX, b.LocalY - a.LocalY, b.LocalZ - a.LocalZ);
            }

            return false;
        }

        /// <summary>
        /// Phase 1 (before electrical PowerBalanceSolver runs):
        /// Partitions nodes strictly by ME data topology (same-ship adjacency + fiber links)
        /// and deterministically assigns total ME network wattage across the highest-tier connected electrical grids.
        /// </summary>
        public static MeNodeSolveResult[] SolvePrePower(
            IList<MeGraphNodeInput> nodes,
            IList<MeFiberEdgeInput> fiberEdges,
            IList<ElectricalGridSummary> electricalGrids,
            out int componentCount)
        {
            componentCount = 0;
            if (nodes == null || nodes.Count == 0)
            {
                return new MeNodeSolveResult[0];
            }

            int n = nodes.Count;
            List<int>[] adj = new List<int>[n];
            for (int i = 0; i < n; i++)
            {
                adj[i] = new List<int>();
            }

            for (int i = 0; i < n; i++)
            {
                for (int j = i + 1; j < n; j++)
                {
                    if (AreNodesDataAdjacent(nodes[i], nodes[j]))
                    {
                        adj[i].Add(j);
                        adj[j].Add(i);
                    }
                }
            }

            if (fiberEdges != null)
            {
                for (int i = 0; i < fiberEdges.Count; i++)
                {
                    int a = fiberEdges[i].NodeIndexA;
                    int b = fiberEdges[i].NodeIndexB;
                    if (a < 0 || a >= n || b < 0 || b >= n || a == b)
                    {
                        continue;
                    }
                    if (nodes[a].ShipId != nodes[b].ShipId)
                    {
                        continue;
                    }
                    if (nodes[a].Kind == MeNodeKind.None || nodes[b].Kind == MeNodeKind.None)
                    {
                        continue;
                    }
                    if (!adj[a].Contains(b))
                    {
                        adj[a].Add(b);
                    }
                    if (!adj[b].Contains(a))
                    {
                        adj[b].Add(a);
                    }
                }
            }

            MeNodeSolveResult[] results = new MeNodeSolveResult[n];
            for (int i = 0; i < n; i++)
            {
                results[i].NetworkId = -1;
            }

            Queue<int> queue = new Queue<int>();
            List<int> compNodes = new List<int>();
            List<int> eligibleFeeds = new List<int>();
            List<int> selectedGrids = new List<int>();
            List<int> feedsOnGrid = new List<int>();

            for (int start = 0; start < n; start++)
            {
                if (results[start].NetworkId >= 0)
                {
                    continue;
                }

                int netId = componentCount;
                componentCount++;
                compNodes.Clear();
                eligibleFeeds.Clear();
                queue.Clear();

                results[start].NetworkId = netId;
                queue.Enqueue(start);

                float totalDemandW = 0f;
                while (queue.Count > 0)
                {
                    int cur = queue.Dequeue();
                    compNodes.Add(cur);

                    MeGraphNodeInput node = nodes[cur];
                    if (node.IsEnabled && node.SelfPowerDemandW > 0f)
                    {
                        totalDemandW += node.SelfPowerDemandW;
                    }
                    if (node.CanActAsPowerFeed && node.IsEnabled && node.ElectricalGridId >= 0)
                    {
                        eligibleFeeds.Add(cur);
                    }

                    List<int> nbrs = adj[cur];
                    for (int k = 0; k < nbrs.Count; k++)
                    {
                        int next = nbrs[k];
                        if (results[next].NetworkId < 0)
                        {
                            results[next].NetworkId = netId;
                            queue.Enqueue(next);
                        }
                    }
                }

                for (int i = 0; i < compNodes.Count; i++)
                {
                    int idx = compNodes[i];
                    results[idx].NetworkTotalDemandW = totalDemandW;
                    results[idx].AssignedGridDemandW = 0f;
                    results[idx].IsSelectedPowerFeed = false;
                }

                if (eligibleFeeds.Count == 0 || totalDemandW <= 0f)
                {
                    continue;
                }

                SelectBestElectricalGrids(nodes, eligibleFeeds, electricalGrids, selectedGrids);
                if (selectedGrids.Count == 0)
                {
                    continue;
                }

                float gridShareW = totalDemandW / (float)selectedGrids.Count;
                for (int g = 0; g < selectedGrids.Count; g++)
                {
                    int gridId = selectedGrids[g];
                    feedsOnGrid.Clear();
                    for (int f = 0; f < eligibleFeeds.Count; f++)
                    {
                        int feedIdx = eligibleFeeds[f];
                        if (nodes[feedIdx].ElectricalGridId == gridId)
                        {
                            feedsOnGrid.Add(feedIdx);
                        }
                    }
                    if (feedsOnGrid.Count == 0)
                    {
                        continue;
                    }
                    float feedShareW = gridShareW / (float)feedsOnGrid.Count;
                    for (int f = 0; f < feedsOnGrid.Count; f++)
                    {
                        int feedIdx = feedsOnGrid[f];
                        results[feedIdx].AssignedGridDemandW = feedShareW;
                        results[feedIdx].IsSelectedPowerFeed = true;
                    }
                }
            }

            return results;
        }

        private static void SelectBestElectricalGrids(
            IList<MeGraphNodeInput> nodes,
            List<int> eligibleFeeds,
            IList<ElectricalGridSummary> electricalGrids,
            List<int> outSelectedGrids)
        {
            outSelectedGrids.Clear();

            // 4-tier deterministic selection:
            // Tier 1: energized & non-tripped
            // Tier 2: already tripped (keeps true load latched on breaker to prevent 1-frame reset flicker)
            // Tier 3: has any power source (generator or battery capacity)
            // Tier 4: any wired electrical grid
            int bestTier = 5;
            HashSet<int> uniqueGrids = new HashSet<int>();

            for (int i = 0; i < eligibleFeeds.Count; i++)
            {
                int gid = nodes[eligibleFeeds[i]].ElectricalGridId;
                if (gid < 0 || !uniqueGrids.Add(gid))
                {
                    continue;
                }

                int tier = ClassifyGridTier(gid, electricalGrids);
                if (tier < bestTier)
                {
                    bestTier = tier;
                    outSelectedGrids.Clear();
                    outSelectedGrids.Add(gid);
                }
                else if (tier == bestTier)
                {
                    outSelectedGrids.Add(gid);
                }
            }
        }

        private static int ClassifyGridTier(int gridId, IList<ElectricalGridSummary> electricalGrids)
        {
            if (electricalGrids == null || gridId < 0 || gridId >= electricalGrids.Count)
            {
                return 4;
            }
            ElectricalGridSummary s = electricalGrids[gridId];
            if (s.HasActiveSupply && !s.IsAlreadyTripped)
            {
                return 1;
            }
            if (s.IsAlreadyTripped)
            {
                return 2;
            }
            if (s.HasAnyPowerSource)
            {
                return 3;
            }
            return 4;
        }

        /// <summary>
        /// Phase 2 (after electrical PowerBalanceSolver runs):
        /// Computes unified HasMePower and IsMeTripped for each ME data component.
        /// </summary>
        public static MeComponentPowerResult[] SolvePostPower(
            IList<MeGraphNodeInput> nodes,
            MeNodeSolveResult[] preResults,
            int componentCount,
            IList<bool> nodeLocalGridPowered,
            IList<bool> nodeLocalGridTripped)
        {
            if (componentCount <= 0)
            {
                return new MeComponentPowerResult[0];
            }

            MeComponentPowerResult[] compResults = new MeComponentPowerResult[componentCount];
            for (int c = 0; c < componentCount; c++)
            {
                compResults[c].NetworkId = c;
            }

            bool[] anyFeedTripped = new bool[componentCount];

            if (nodes != null && preResults != null)
            {
                int count = nodes.Count < preResults.Length ? nodes.Count : preResults.Length;
                for (int i = 0; i < count; i++)
                {
                    int netId = preResults[i].NetworkId;
                    if (netId < 0 || netId >= componentCount)
                    {
                        continue;
                    }

                    compResults[netId].TotalDemandW = preResults[i].NetworkTotalDemandW;

                    MeGraphNodeInput node = nodes[i];
                    if (!node.CanActAsPowerFeed || !node.IsEnabled || node.ElectricalGridId < 0)
                    {
                        continue;
                    }

                    bool localPowered = nodeLocalGridPowered != null && i < nodeLocalGridPowered.Count && nodeLocalGridPowered[i];
                    bool localTripped = nodeLocalGridTripped != null && i < nodeLocalGridTripped.Count && nodeLocalGridTripped[i];

                    if (localPowered && !localTripped)
                    {
                        compResults[netId].HasMePower = true;
                    }
                    if (localTripped)
                    {
                        anyFeedTripped[netId] = true;
                    }
                }
            }

            for (int c = 0; c < componentCount; c++)
            {
                compResults[c].IsMeTripped = !compResults[c].HasMePower && anyFeedTripped[c];
            }

            return compResults;
        }
    }
}
