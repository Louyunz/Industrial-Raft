using System;
using System.Collections.Generic;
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

        private static bool AreRaftNeighbors(
            Transform nodeTransformA,
            Vector3 worldPosA,
            Transform nodeTransformB,
            Vector3 worldPosB,
            bool isGeneratorLink)
        {
            if (nodeTransformA == null || nodeTransformB == null)
            {
                return false;
            }
            if (IndustrialRaft.Compat.ShipContextCompat.GetShipId(nodeTransformA)
                != IndustrialRaft.Compat.ShipContextCompat.GetShipId(nodeTransformB))
            {
                return false;
            }
            Vector3 localA = IndustrialRaft.Compat.ShipContextCompat.WorldToShipLocal(nodeTransformA, worldPosA);
            Vector3 localB = IndustrialRaft.Compat.ShipContextCompat.WorldToShipLocal(nodeTransformA, worldPosB);
            Vector3 delta = localB - localA;
            return PowerTopologyMath.AreRaftNeighbors(delta.x, delta.y, delta.z, isGeneratorLink);
        }

        /// <summary>
        /// 为任意可自动并网的电器/机器寻找最近的有效甲板电缆节点（按 ShipId 严格隔离，使用本船 pivot 坐标）：
        /// 同层电缆不再受 0.70m 下限与正交走廊限制，按真实三维欧氏距离选取最近节点（同层优先于跨层）。
        /// </summary>
        private static IPowerCableNode FindNearestCableNodeForAppliance(Transform applianceTransform, Vector3 applianceBaseWorldPos)
        {
            if (applianceTransform == null)
            {
                return null;
            }
            ushort appShipId = IndustrialRaft.Compat.ShipContextCompat.GetShipId(applianceTransform);
            Vector3 appLocal = IndustrialRaft.Compat.ShipContextCompat.WorldToShipLocal(applianceTransform, applianceBaseWorldPos);
            IPowerCableNode bestNode = null;
            float bestScore = float.MaxValue;

            for (int i = 0; i < CableNodes.Count; i++)
            {
                IPowerCableNode node = CableNodes[i];
                if (!PowerEndpoint.IsNodeAlive(node) || !node.IsPowerNodePlaced)
                {
                    continue;
                }
                Transform cableTransform = node.PowerNodeTransform;
                if (cableTransform == null
                    || IndustrialRaft.Compat.ShipContextCompat.GetShipId(cableTransform) != appShipId)
                {
                    continue;
                }

                Vector3 nodeLocal = IndustrialRaft.Compat.ShipContextCompat.WorldToShipLocal(applianceTransform, node.GetCableCenterWorldPosition());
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
            Dictionary<IPowerCableNode, List<CableArmTarget>> map,
            IPowerCableNode cableNode,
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
            Dictionary<IPowerCableNode, List<CableArmTarget>> applianceArmsByCable =
                new Dictionary<IPowerCableNode, List<CableArmTarget>>();

            for (int i = 0; i < RegisteredNodes.Count; i++)
            {
                IPowerGridNode node = RegisteredNodes[i];
                if (!PowerEndpoint.IsNodeAlive(node) || node is IPowerCableNode || !node.IsPowerNodePlaced)
                {
                    continue;
                }
                Vector3 basePos = node.GetPowerCableBaseWorldPosition();
                AddApplianceArmTarget(applianceArmsByCable, FindNearestCableNodeForAppliance(node.PowerNodeTransform, basePos), basePos);
            }

            for (int cb = 0; cb < ConnectedBatteries.Count; cb++)
            {
                Battery bat = ConnectedBatteries[cb];
                if (bat == null || !BatteryPowerPatches.IsConnectorInstalled(bat))
                {
                    continue;
                }
                Vector3 batAnchorPos = bat.transform.TransformPoint(new Vector3(0f, 0.014f, 0.025f));
                AddApplianceArmTarget(applianceArmsByCable, FindNearestCableNodeForAppliance(bat.transform, batAnchorPos), batAnchorPos);
            }

            for (int i = 0; i < CableNodes.Count; i++)
            {
                IPowerCableNode node = CableNodes[i];
                if (!PowerEndpoint.IsNodeAlive(node) || !node.IsPowerNodePlaced)
                {
                    continue;
                }

                Vector3 posA = node.GetCableCenterWorldPosition();
                List<CableArmTarget> neighborTargets = new List<CableArmTarget>();

                for (int j = 0; j < CableNodes.Count; j++)
                {
                    if (i == j) continue;
                    IPowerCableNode other = CableNodes[j];
                    if (!PowerEndpoint.IsNodeAlive(other) || !other.IsPowerNodePlaced) continue;
                    Vector3 posB = other.GetCableCenterWorldPosition();
                    if (AreRaftNeighbors(node.PowerNodeTransform, posA, other.PowerNodeTransform, posB, false))
                    {
                        neighborTargets.Add(new CableArmTarget(posB, false));
                    }
                }

                List<CableArmTarget> appTargets;
                if (applianceArmsByCable.TryGetValue(node, out appTargets))
                {
                    for (int a = 0; a < appTargets.Count; a++)
                    {
                        neighborTargets.Add(appTargets[a]);
                    }
                }

                bool hasExt = HasAnyWire(PowerEndpoint.FromNode(node));
                node.ApplyNeighborTopology(neighborTargets, hasExt);
            }
        }

        private static Dictionary<PowerEndpoint, List<PowerEndpoint>> BuildAdjacencyGraph()
        {
            Dictionary<PowerEndpoint, List<PowerEndpoint>> adj = new Dictionary<PowerEndpoint, List<PowerEndpoint>>();

            for (int i = 0; i < CableNodes.Count; i++)
            {
                IPowerCableNode nodeA = CableNodes[i];
                if (!PowerEndpoint.IsNodeAlive(nodeA) || !nodeA.IsPowerNodePlaced) continue;
                PowerEndpoint epA = PowerEndpoint.FromNode(nodeA);
                EnsureNode(adj, epA);
                Vector3 posA = nodeA.GetCableCenterWorldPosition();

                for (int j = i + 1; j < CableNodes.Count; j++)
                {
                    IPowerCableNode nodeB = CableNodes[j];
                    if (!PowerEndpoint.IsNodeAlive(nodeB) || !nodeB.IsPowerNodePlaced) continue;
                    if (AreRaftNeighbors(nodeA.PowerNodeTransform, posA, nodeB.PowerNodeTransform, nodeB.GetCableCenterWorldPosition(), false))
                    {
                        PowerEndpoint epB = PowerEndpoint.FromNode(nodeB);
                        AddEdge(adj, epA, epB);
                        AddEdge(adj, epB, epA);
                    }
                }
            }

            for (int i = 0; i < RegisteredNodes.Count; i++)
            {
                IPowerGridNode node = RegisteredNodes[i];
                if (!PowerEndpoint.IsNodeAlive(node) || node is IPowerCableNode || !node.IsPowerNodePlaced)
                {
                    continue;
                }
                IPowerCableNode nearest = FindNearestCableNodeForAppliance(node.PowerNodeTransform, node.GetPowerCableBaseWorldPosition());
                if (nearest != null)
                {
                    PowerEndpoint epCable = PowerEndpoint.FromNode(nearest);
                    PowerEndpoint epNode = PowerEndpoint.FromNode(node);
                    AddEdge(adj, epCable, epNode);
                    AddEdge(adj, epNode, epCable);
                }
            }

            for (int cb = 0; cb < ConnectedBatteries.Count; cb++)
            {
                Battery bat = ConnectedBatteries[cb];
                if (bat == null || !BatteryPowerPatches.IsConnectorInstalled(bat)) continue;
                Vector3 batAnchorPos = bat.transform.TransformPoint(new Vector3(0f, 0.014f, 0.025f));
                IPowerCableNode nearest = FindNearestCableNodeForAppliance(bat.transform, batAnchorPos);
                if (nearest != null)
                {
                    PowerEndpoint epCable = PowerEndpoint.FromNode(nearest);
                    PowerEndpoint epBat = PowerEndpoint.FromBattery(bat);
                    AddEdge(adj, epCable, epBat);
                    AddEdge(adj, epBat, epCable);
                }
            }

            for (int i = 0; i < Links.Count; i++)
            {
                PowerWireLink l = Links[i];
                if (!l.EndpointA.IsValid || !l.EndpointB.IsValid || !AreEndpointsOnSameShip(l.EndpointA, l.EndpointB))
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
