using System;
using System.Collections.Generic;
using IndustrialRaft.Compat;
using IndustrialRaft.Core;
using IndustrialRaft.Machines.DigitalStorage;
using IndustrialRaft.Systems.Config;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Systems.DigitalStorage
{
    public sealed class MeFiberLink
    {
        public IMeNetworkNode NodeA;
        public IMeNetworkNode NodeB;
        public DigitalDataLinkVisual Visual;
    }

    /// <summary>
    /// Modular ME digital storage network manager:
    /// - Dedicated data topology (same-ship ME data cables + explicit fiber links + orthogonal machine touching)
    /// - Strictly isolated from electrical grid topology
    /// - Two-phase unified pooled power billing across all enabled devices in each ME component
    /// - Host-authoritative item/disk/fiber sync with zero Steamworks coupling
    /// </summary>
    public static class DigitalStorageNetworkManager
    {
        public static event Action<IMeNetworkNode> OnOpenTerminalRequested;
        public static event Action OnAnyNetworkStateChanged;

        private static readonly List<IMeNetworkNode> Nodes = new List<IMeNetworkNode>();
        private static readonly List<MeFiberLink> FiberLinks = new List<MeFiberLink>();

        private static readonly List<MeGraphNodeInput> _cachedPreNodes = new List<MeGraphNodeInput>();
        private static readonly List<IMeNetworkNode> _cachedPreNodeRefs = new List<IMeNetworkNode>();
        private static MeNodeSolveResult[] _cachedPreResults = new MeNodeSolveResult[0];
        private static int _cachedPreComponentCount;

        private static int _nextReqId = 1;
        private static float _visualRefreshAccum;

        public static float MaxFiberLength
        {
            get
            {
                DigitalStorageConfig cfg = GameConfigStore.GetDigitalStorageConfig();
                return (cfg != null && cfg.FiberMaxLengthM > 0f) ? cfg.FiberMaxLengthM : 24f;
            }
        }

        public static bool IsNodeAlive(IMeNetworkNode node)
        {
            if (ReferenceEquals(node, null))
            {
                return false;
            }
            UnityEngine.Object uo = node as UnityEngine.Object;
            if (!ReferenceEquals(uo, null))
            {
                return uo != null && node.IsMeNodePlaced;
            }
            return node.IsMeNodePlaced;
        }

        public static void ResetSession()
        {
            for (int i = 0; i < FiberLinks.Count; i++)
            {
                if (FiberLinks[i] != null && FiberLinks[i].Visual != null)
                {
                    DigitalDataLinkVisual.DestroyVisual(FiberLinks[i].Visual);
                }
            }
            FiberLinks.Clear();
            Nodes.Clear();
            _cachedPreNodes.Clear();
            _cachedPreNodeRefs.Clear();
            _cachedPreResults = new MeNodeSolveResult[0];
            _cachedPreComponentCount = 0;
            _nextReqId = 1;
            _visualRefreshAccum = 0f;
        }

        public static void RegisterNode(IMeNetworkNode node)
        {
            if (ReferenceEquals(node, null) || Nodes.Contains(node))
            {
                return;
            }
            Nodes.Add(node);
            if (!RaftGameFacade.IsGameLoading)
            {
                RefreshDataCableVisuals();
                PowerGridManager.RecalculatePowerGrid(0f);
            }
            NotifyNetworkStateChanged();
        }

        public static void UnregisterNode(IMeNetworkNode node)
        {
            if (ReferenceEquals(node, null))
            {
                return;
            }
            bool removed = Nodes.Remove(node);
            RemoveFiberLinksForNodeInternal(node);
            if (removed)
            {
                if (!RaftGameFacade.IsGameLoading)
                {
                    RefreshDataCableVisuals();
                    PowerGridManager.RecalculatePowerGrid(0f);
                }
                NotifyNetworkStateChanged();
            }
        }

        public static List<IMeNetworkNode> GetMeNodesSnapshot()
        {
            PruneInvalidNodesAndLinks();
            return new List<IMeNetworkNode>(Nodes);
        }

        public static List<MeFiberLink> GetFiberLinksSnapshot()
        {
            PruneInvalidNodesAndLinks();
            return new List<MeFiberLink>(FiberLinks);
        }

        public static DigitalStorageDriveNode FindDriveByObjectIndex(uint objectIndex)
        {
            if (objectIndex == 0u)
            {
                return null;
            }
            PruneInvalidNodesAndLinks();
            for (int i = 0; i < Nodes.Count; i++)
            {
                DigitalStorageDriveNode d = Nodes[i] as DigitalStorageDriveNode;
                if (d != null && d.ObjectIndex == objectIndex)
                {
                    return d;
                }
            }
            return null;
        }

        public static void NotifyOpenTerminalRequested(IMeNetworkNode anchor)
        {
            Action<IMeNetworkNode> handler = OnOpenTerminalRequested;
            if (handler != null)
            {
                handler(anchor);
            }
        }

        public static void NotifyNetworkStateChanged()
        {
            Action handler = OnAnyNetworkStateChanged;
            if (handler != null)
            {
                handler();
            }
        }

        private static void PruneInvalidNodesAndLinks()
        {
            for (int i = Nodes.Count - 1; i >= 0; i--)
            {
                if (!IsNodeAlive(Nodes[i]))
                {
                    Nodes.RemoveAt(i);
                }
            }
            for (int i = FiberLinks.Count - 1; i >= 0; i--)
            {
                MeFiberLink link = FiberLinks[i];
                if (link == null || !IsNodeAlive(link.NodeA) || !IsNodeAlive(link.NodeB) || !AreNodesOnSameShip(link.NodeA, link.NodeB))
                {
                    if (link != null && link.Visual != null)
                    {
                        DigitalDataLinkVisual.DestroyVisual(link.Visual);
                    }
                    FiberLinks.RemoveAt(i);
                }
            }
        }

        public static bool AreNodesOnSameShip(IMeNetworkNode a, IMeNetworkNode b)
        {
            if (!IsNodeAlive(a) || !IsNodeAlive(b))
            {
                return false;
            }
            return a.ShipId == b.ShipId;
        }

        public static bool HasAnyFiberLink(IMeNetworkNode node)
        {
            if (!IsNodeAlive(node))
            {
                return false;
            }
            PruneInvalidNodesAndLinks();
            for (int i = 0; i < FiberLinks.Count; i++)
            {
                MeFiberLink link = FiberLinks[i];
                if (link != null && (ReferenceEquals(link.NodeA, node) || ReferenceEquals(link.NodeB, node)))
                {
                    return true;
                }
            }
            return false;
        }

        private static bool HasDirectFiberLink(IMeNetworkNode a, IMeNetworkNode b)
        {
            for (int i = 0; i < FiberLinks.Count; i++)
            {
                MeFiberLink link = FiberLinks[i];
                if (link == null) continue;
                if ((ReferenceEquals(link.NodeA, a) && ReferenceEquals(link.NodeB, b))
                    || (ReferenceEquals(link.NodeA, b) && ReferenceEquals(link.NodeB, a)))
                {
                    return true;
                }
            }
            return false;
        }

        public static bool ConnectFiber(IMeNetworkNode a, IMeNetworkNode b, out string failureLocKey)
        {
            failureLocKey = string.Empty;
            if (!IsNodeAlive(a) || !IsNodeAlive(b))
            {
                failureLocKey = "me.toast.fiber_invalid";
                return false;
            }
            if (ReferenceEquals(a, b))
            {
                failureLocKey = "me.toast.fiber_same_node";
                return false;
            }
            if (!AreNodesOnSameShip(a, b))
            {
                failureLocKey = "me.toast.fiber_cross_ship";
                return false;
            }
            if (HasDirectFiberLink(a, b))
            {
                failureLocKey = "me.toast.fiber_already_connected";
                return false;
            }
            float dist = Vector3.Distance(a.GetMeCableBaseWorldPosition(), b.GetMeCableBaseWorldPosition());
            if (dist > MaxFiberLength)
            {
                failureLocKey = "me.toast.fiber_too_far";
                return false;
            }

            CreateFiberLinkInternal(a, b);
            RefreshDataCableVisuals();
            PowerGridManager.RecalculatePowerGrid(0f);
            NotifyNetworkStateChanged();
            return true;
        }

        public static void RestoreFiberLink(IMeNetworkNode a, IMeNetworkNode b)
        {
            if (!IsNodeAlive(a) || !IsNodeAlive(b) || ReferenceEquals(a, b) || !AreNodesOnSameShip(a, b))
            {
                return;
            }
            if (HasDirectFiberLink(a, b))
            {
                return;
            }
            CreateFiberLinkInternal(a, b);
        }

        public static int PruneFiberLinksNotIn(List<KeyValuePair<IMeNetworkNode, IMeNetworkNode>> keepPairs)
        {
            int pruned = 0;
            for (int i = FiberLinks.Count - 1; i >= 0; i--)
            {
                MeFiberLink link = FiberLinks[i];
                bool keep = false;
                if (link != null && keepPairs != null)
                {
                    for (int k = 0; k < keepPairs.Count; k++)
                    {
                        IMeNetworkNode ka = keepPairs[k].Key;
                        IMeNetworkNode kb = keepPairs[k].Value;
                        if ((ReferenceEquals(link.NodeA, ka) && ReferenceEquals(link.NodeB, kb))
                            || (ReferenceEquals(link.NodeA, kb) && ReferenceEquals(link.NodeB, ka)))
                        {
                            keep = true;
                            break;
                        }
                    }
                }
                if (!keep)
                {
                    if (link != null && link.Visual != null)
                    {
                        DigitalDataLinkVisual.DestroyVisual(link.Visual);
                    }
                    FiberLinks.RemoveAt(i);
                    pruned++;
                }
            }
            return pruned;
        }

        private static void CreateFiberLinkInternal(IMeNetworkNode a, IMeNetworkNode b)
        {
            MeFiberLink link = new MeFiberLink();
            link.NodeA = a;
            link.NodeB = b;
            if (RuntimeServices.HasClient)
            {
                Transform parent = ShipContextCompat.GetShipPivot(a.MeNodeTransform);
                if (parent == null && a.MeNodeTransform != null)
                {
                    parent = a.MeNodeTransform.parent;
                }
                link.Visual = DigitalDataLinkVisual.CreatePermanent(parent, a, b);
                if (link.Visual != null)
                {
                    link.Visual.SetNetworkVisualState(a.IsMeOnline || b.IsMeOnline, a.IsMeTripped || b.IsMeTripped);
                }
            }
            FiberLinks.Add(link);
        }

        public static int DisconnectAllFiberFrom(IMeNetworkNode node)
        {
            if (ReferenceEquals(node, null))
            {
                return 0;
            }
            int removed = RemoveFiberLinksForNodeInternal(node);
            if (removed > 0)
            {
                RefreshDataCableVisuals();
                PowerGridManager.RecalculatePowerGrid(0f);
                NotifyNetworkStateChanged();
            }
            return removed;
        }

        private static int RemoveFiberLinksForNodeInternal(IMeNetworkNode node)
        {
            int removed = 0;
            for (int i = FiberLinks.Count - 1; i >= 0; i--)
            {
                MeFiberLink link = FiberLinks[i];
                if (link != null && (ReferenceEquals(link.NodeA, node) || ReferenceEquals(link.NodeB, node)))
                {
                    if (link.Visual != null)
                    {
                        DigitalDataLinkVisual.DestroyVisual(link.Visual);
                    }
                    FiberLinks.RemoveAt(i);
                    removed++;
                }
            }
            return removed;
        }

        // ==================== Two-Phase Pooled Power Hooks ====================

        public static void PrepareMeNetworkPowerFeeds(
            Dictionary<PowerEndpoint, int> endpointToGridId,
            IList<ElectricalGridSummary> gridSummaries)
        {
            PruneInvalidNodesAndLinks();

            _cachedPreNodes.Clear();
            _cachedPreNodeRefs.Clear();
            _cachedPreComponentCount = 0;

            if (Nodes.Count == 0)
            {
                _cachedPreResults = new MeNodeSolveResult[0];
                return;
            }

            Dictionary<IMeNetworkNode, int> nodeToIdx = new Dictionary<IMeNetworkNode, int>(Nodes.Count);
            for (int i = 0; i < Nodes.Count; i++)
            {
                IMeNetworkNode node = Nodes[i];
                Transform tr = node.MeNodeTransform;
                int shipId = node.ShipId;
                Vector3 baseWorld = node.GetMeCableBaseWorldPosition();
                Vector3 localPos = ShipContextCompat.WorldToShipLocal(tr, baseWorld);

                int gridId = -1;
                if (node.CanActAsPowerFeed && endpointToGridId != null)
                {
                    PowerEndpoint ep = node.MePowerEndpoint;
                    if (ep.IsValid)
                    {
                        int mappedGrid;
                        if (endpointToGridId.TryGetValue(ep, out mappedGrid))
                        {
                            gridId = mappedGrid;
                        }
                    }
                }

                MeGraphNodeInput input = new MeGraphNodeInput();
                input.Index = i;
                input.ObjectIndex = node.MeBlockObjectIndex;
                input.Kind = node.MeKind;
                input.ShipId = shipId;
                input.IsEnabled = node.IsMeNodeEnabled;
                input.IsWallCable = node.IsWallMountedMeCable;
                input.LocalX = localPos.x;
                input.LocalY = localPos.y;
                input.LocalZ = localPos.z;
                input.SelfPowerDemandW = node.SelfPowerDemandW;
                input.CanActAsPowerFeed = node.CanActAsPowerFeed;
                input.ElectricalGridId = gridId;

                _cachedPreNodes.Add(input);
                _cachedPreNodeRefs.Add(node);
                nodeToIdx[node] = i;
            }

            List<MeFiberEdgeInput> fiberEdges = new List<MeFiberEdgeInput>(FiberLinks.Count);
            for (int i = 0; i < FiberLinks.Count; i++)
            {
                MeFiberLink link = FiberLinks[i];
                if (link == null) continue;
                int ia;
                int ib;
                if (nodeToIdx.TryGetValue(link.NodeA, out ia) && nodeToIdx.TryGetValue(link.NodeB, out ib))
                {
                    fiberEdges.Add(new MeFiberEdgeInput(ia, ib));
                }
            }

            _cachedPreResults = DigitalDataNetworkGraphLogic.SolvePrePower(
                _cachedPreNodes,
                fiberEdges,
                gridSummaries,
                out _cachedPreComponentCount);

            for (int i = 0; i < _cachedPreNodeRefs.Count; i++)
            {
                _cachedPreNodeRefs[i].SetAssignedGridDemandW(_cachedPreResults[i].AssignedGridDemandW);
            }
        }

        public static void FinalizeMeNetworkPowerStates()
        {
            if (_cachedPreNodeRefs.Count == 0 || _cachedPreResults.Length == 0 || _cachedPreComponentCount <= 0)
            {
                return;
            }

            int n = _cachedPreNodeRefs.Count;
            bool[] localPowered = new bool[n];
            bool[] localTripped = new bool[n];

            for (int i = 0; i < n; i++)
            {
                IMeNetworkNode node = _cachedPreNodeRefs[i];
                if (IsNodeAlive(node))
                {
                    localPowered[i] = node.LocalGridHasPower;
                    localTripped[i] = node.LocalGridIsTripped;
                }
            }

            MeComponentPowerResult[] compResults = DigitalDataNetworkGraphLogic.SolvePostPower(
                _cachedPreNodes,
                _cachedPreResults,
                _cachedPreComponentCount,
                localPowered,
                localTripped);

            for (int i = 0; i < n; i++)
            {
                IMeNetworkNode node = _cachedPreNodeRefs[i];
                if (!IsNodeAlive(node))
                {
                    continue;
                }
                int netId = _cachedPreResults[i].NetworkId;
                if (netId >= 0 && netId < compResults.Length)
                {
                    MeComponentPowerResult cr = compResults[netId];
                    node.SetMeNetworkState(cr.NetworkId, cr.HasMePower, cr.IsMeTripped, cr.TotalDemandW);
                }
                else
                {
                    node.SetMeNetworkState(-1, false, false, 0f);
                }
            }

            UpdateFiberVisualStates();
        }

        private static void UpdateFiberVisualStates()
        {
            if (!RuntimeServices.HasClient)
            {
                return;
            }
            for (int i = 0; i < FiberLinks.Count; i++)
            {
                MeFiberLink link = FiberLinks[i];
                if (link != null && link.Visual != null && IsNodeAlive(link.NodeA) && IsNodeAlive(link.NodeB))
                {
                    link.Visual.SetNetworkVisualState(link.NodeA.HasMePower || link.NodeB.HasMePower, link.NodeA.IsMeTripped || link.NodeB.IsMeTripped);
                }
            }
        }

        public static void RefreshDataCableVisuals()
        {
            if (!RuntimeServices.HasClient)
            {
                return;
            }
            PruneInvalidNodesAndLinks();

            List<MeGraphNodeInput> inputs = new List<MeGraphNodeInput>(Nodes.Count);
            for (int i = 0; i < Nodes.Count; i++)
            {
                IMeNetworkNode node = Nodes[i];
                int shipId = node.ShipId;
                Vector3 localPos = ShipContextCompat.WorldToShipLocal(node.MeNodeTransform, node.GetMeCableBaseWorldPosition());

                MeGraphNodeInput inp = new MeGraphNodeInput();
                inp.Index = i;
                inp.Kind = node.MeKind;
                inp.ShipId = shipId;
                inp.IsWallCable = node.IsWallMountedMeCable;
                inp.LocalX = localPos.x;
                inp.LocalY = localPos.y;
                inp.LocalZ = localPos.z;
                inputs.Add(inp);
            }

            List<CableArmTarget> targets = new List<CableArmTarget>(8);
            for (int i = 0; i < Nodes.Count; i++)
            {
                IMeDataCableNode cable = Nodes[i] as IMeDataCableNode;
                if (cable == null)
                {
                    continue;
                }
                targets.Clear();
                bool hasMachineDirectlyAbove = false;
                MeGraphNodeInput cInp = inputs[i];

                for (int j = 0; j < Nodes.Count; j++)
                {
                    if (i == j) continue;
                    MeGraphNodeInput oInp = inputs[j];
                    if (!DigitalDataNetworkGraphLogic.AreNodesDataAdjacent(cInp, oInp))
                    {
                        continue;
                    }

                    IMeNetworkNode other = Nodes[j];
                    if (DigitalDataNetworkGraphLogic.IsDataCableKind(oInp.Kind))
                    {
                        targets.Add(new CableArmTarget(other.GetMeCableBaseWorldPosition(), false));
                    }
                    else if (DigitalDataNetworkGraphLogic.IsMachineKind(oInp.Kind))
                    {
                        float dx = Mathf.Abs(oInp.LocalX - cInp.LocalX);
                        float dz = Mathf.Abs(oInp.LocalZ - cInp.LocalZ);
                        float dy = Mathf.Abs(oInp.LocalY - cInp.LocalY);
                        if (!cInp.IsWallCable && dx < 0.45f && dz < 0.45f && dy < 0.55f)
                        {
                            hasMachineDirectlyAbove = true;
                        }
                        else
                        {
                            Vector3 mBase = other.GetMeCableBaseWorldPosition();
                            targets.Add(new CableArmTarget(mBase, true));
                        }
                    }
                }

                cable.ApplyNeighborTopology(targets, hasMachineDirectlyAbove);
            }

            for (int i = 0; i < FiberLinks.Count; i++)
            {
                MeFiberLink link = FiberLinks[i];
                if (link != null && link.Visual != null)
                {
                    link.Visual.UpdateGeometry(true);
                    link.Visual.SetNetworkVisualState(
                        IsNodeAlive(link.NodeA) && link.NodeA.HasMePower,
                        IsNodeAlive(link.NodeA) && link.NodeA.IsMeTripped);
                }
            }
        }

        public static void TickClient(float dt)
        {
            if (!RuntimeServices.HasClient)
            {
                return;
            }
            _visualRefreshAccum += dt;
            if (_visualRefreshAccum < 0.12f)
            {
                return;
            }
            _visualRefreshAccum = 0f;

            for (int i = 0; i < FiberLinks.Count; i++)
            {
                MeFiberLink link = FiberLinks[i];
                if (link != null && link.Visual != null)
                {
                    link.Visual.UpdateGeometry(false);
                }
            }
        }

        // ==================== Online / Query / Wireless AP ====================

        public static bool IsAnchorOnline(IMeNetworkNode anchor, out string statusLocKey)
        {
            if (!IsNodeAlive(anchor))
            {
                statusLocKey = "ui.me.status.offline";
                return false;
            }
            if (!anchor.IsMeNodeEnabled)
            {
                statusLocKey = "ui.me.status.offline";
                return false;
            }
            if (anchor.IsMeTripped)
            {
                statusLocKey = "ui.me.status.tripped";
                return false;
            }
            if (!anchor.HasMePower)
            {
                statusLocKey = "ui.me.status.no_power";
                return false;
            }
            statusLocKey = "ui.me.status.online";
            return true;
        }

        public static bool FindBestAccessibleWirelessAp(
            Vector3 playerWorldPos,
            out IMeNetworkNode outAp,
            out float outDistanceM,
            out float outMaxRangeM,
            out string outFailureLocKey)
        {
            int targetShipId = ShipContextCompat.GetLocalPlayerShipId();
            return FindBestAccessibleWirelessAp(
                playerWorldPos,
                targetShipId,
                out outAp,
                out outDistanceM,
                out outMaxRangeM,
                out outFailureLocKey);
        }

        public static bool FindBestAccessibleWirelessAp(
            Vector3 playerWorldPos,
            int targetShipId,
            out IMeNetworkNode outAp,
            out float outDistanceM,
            out float outMaxRangeM,
            out string outFailureLocKey)
        {
            outAp = null;
            outDistanceM = float.MaxValue;
            outMaxRangeM = 0f;
            outFailureLocKey = string.Empty;

            PruneInvalidNodesAndLinks();
            DigitalStorageConfig cfg = GameConfigStore.GetDigitalStorageConfig();
            float apRange = (cfg != null && cfg.WirelessApRangeM > 0f) ? cfg.WirelessApRangeM : 120f;

            List<DigitalStorageAnchorCandidate> candidates = new List<DigitalStorageAnchorCandidate>();
            List<IMeNetworkNode> apRefs = new List<IMeNetworkNode>();

            for (int i = 0; i < Nodes.Count; i++)
            {
                IMeNetworkNode node = Nodes[i];
                if (node.MeKind != MeNodeKind.WirelessAp || !IsNodeAlive(node))
                {
                    continue;
                }

                DigitalStorageAnchorCandidate cand = new DigitalStorageAnchorCandidate();
                cand.ShipId = node.ShipId;
                cand.IsBus = true;
                cand.IsOnline = node.IsMeOnline;
                cand.HasPower = node.HasMePower;
                cand.IsTripped = node.IsMeTripped;
                cand.DistanceM = Vector3.Distance(playerWorldPos, node.MeNodeTransform.position);
                cand.MaxRangeM = apRange;
                candidates.Add(cand);
                apRefs.Add(node);
            }

            if (apRefs.Count == 0)
            {
                outFailureLocKey = "me.toast.no_wireless_ap";
                return false;
            }

            bool anyOnShip = false;
            for (int i = 0; i < candidates.Count; i++)
            {
                if (candidates[i].ShipId == targetShipId)
                {
                    anyOnShip = true;
                    break;
                }
            }
            if (!anyOnShip)
            {
                outFailureLocKey = "me.toast.no_wireless_ap";
                return false;
            }

            int bestIdx;
            if (DigitalStorageNetworkLogic.SelectBestWirelessAnchor(candidates, targetShipId, out bestIdx, out outFailureLocKey)
                && bestIdx >= 0
                && bestIdx < candidates.Count)
            {
                outAp = apRefs[bestIdx];
                outDistanceM = candidates[bestIdx].DistanceM;
                outMaxRangeM = candidates[bestIdx].MaxRangeM;
                return true;
            }

            return false;
        }

        public static List<DigitalStorageDriveNode> GetNetworkDrives(IMeNetworkNode anchor)
        {
            List<DigitalStorageDriveNode> result = new List<DigitalStorageDriveNode>();
            PruneInvalidNodesAndLinks();

            string statusKey;
            if (!IsAnchorOnline(anchor, out statusKey))
            {
                return result;
            }

            int netId = anchor.MeNetworkId;
            int shipId = anchor.ShipId;
            if (netId < 0)
            {
                return result;
            }

            for (int i = 0; i < Nodes.Count; i++)
            {
                DigitalStorageDriveNode d = Nodes[i] as DigitalStorageDriveNode;
                if (d == null || !d.IsPlaced || !d.IsMeOnline || d.ShipId != shipId || d.MeNetworkId != netId)
                {
                    continue;
                }
                result.Add(d);
            }

            result.Sort(CompareDrivesByObjectIndex);
            return result;
        }

        private static int CompareDrivesByObjectIndex(DigitalStorageDriveNode a, DigitalStorageDriveNode b)
        {
            uint ia = a != null ? a.ObjectIndex : 0u;
            uint ib = b != null ? b.ObjectIndex : 0u;
            return ia.CompareTo(ib);
        }

        internal static List<DigitalStorageDriveLogic> ExtractLogics(List<DigitalStorageDriveNode> drives)
        {
            List<DigitalStorageDriveLogic> logics = new List<DigitalStorageDriveLogic>(drives.Count);
            for (int i = 0; i < drives.Count; i++)
            {
                logics.Add(drives[i].Logic);
            }
            return logics;
        }

        internal static List<DigitalStorageDriveLogic> SnapshotDriveMetrics(
            List<DigitalStorageDriveNode> drives,
            out int[] prevItems,
            out int[] prevTypes)
        {
            int count = drives.Count;
            prevItems = new int[count];
            prevTypes = new int[count];
            List<DigitalStorageDriveLogic> logics = new List<DigitalStorageDriveLogic>(count);
            for (int i = 0; i < count; i++)
            {
                DigitalStorageDriveLogic logic = drives[i].Logic;
                logics.Add(logic);
                prevItems[i] = logic.TotalItems;
                prevTypes[i] = logic.UsedTypes;
            }
            return logics;
        }

        internal static void MarkMutatedDrivesDirty(
            List<DigitalStorageDriveNode> drives,
            int[] prevItems,
            int[] prevTypes,
            bool immediate)
        {
            for (int i = 0; i < drives.Count; i++)
            {
                DigitalStorageDriveNode d = drives[i];
                if (d == null) continue;
                if (d.Logic.TotalItems != prevItems[i] || d.Logic.UsedTypes != prevTypes[i])
                {
                    d.MarkDirtyAndScheduleSync(immediate);
                }
            }
        }

        public static void GetNetworkSnapshot(
            IMeNetworkNode anchor,
            List<StorageItemEntry> outEntries,
            out int totalItems,
            out int totalCapacity,
            out int usedTypes,
            out int totalTypeCapacity,
            out int onlineDriveCount,
            out int totalDriveCount,
            out int onlineBusCount,
            out float networkPowerW)
        {
            if (outEntries != null)
            {
                outEntries.Clear();
            }
            totalItems = 0;
            totalCapacity = 0;
            usedTypes = 0;
            totalTypeCapacity = 0;
            onlineDriveCount = 0;
            totalDriveCount = 0;
            onlineBusCount = 0;
            networkPowerW = 0f;

            PruneInvalidNodesAndLinks();
            if (!IsNodeAlive(anchor))
            {
                return;
            }

            networkPowerW = anchor.MeNetworkTotalPowerW;
            int netId = anchor.MeNetworkId;
            int shipId = anchor.ShipId;
            if (netId < 0)
            {
                return;
            }

            string statusKey;
            bool anchorOnline = IsAnchorOnline(anchor, out statusKey);

            List<DigitalStorageDriveNode> onlineDrives = new List<DigitalStorageDriveNode>();
            for (int i = 0; i < Nodes.Count; i++)
            {
                IMeNetworkNode n = Nodes[i];
                if (n.ShipId != shipId || n.MeNetworkId != netId)
                {
                    continue;
                }
                if (n.MeKind == MeNodeKind.Drive)
                {
                    totalDriveCount++;
                    DigitalStorageDriveNode d = n as DigitalStorageDriveNode;
                    if (d != null && d.IsMeOnline && anchorOnline)
                    {
                        onlineDrives.Add(d);
                    }
                }
                else if (n.MeKind == MeNodeKind.Bus && n.IsMeOnline && anchorOnline)
                {
                    onlineBusCount++;
                }
            }

            onlineDriveCount = onlineDrives.Count;
            if (onlineDrives.Count == 0)
            {
                return;
            }

            List<DigitalStorageDriveLogic> logics = ExtractLogics(onlineDrives);
            int totalDisks;
            DigitalStorageNetworkLogic.ComputeSummary(
                logics,
                out totalItems,
                out totalCapacity,
                out usedTypes,
                out totalTypeCapacity,
                out totalDisks);

            if (outEntries != null)
            {
                DigitalStorageNetworkLogic.BuildMergedSnapshot(logics, outEntries);
            }
        }

        public static bool CanStoreInventoryItem(ItemInstance item, out string rejectLocKey)
        {
            rejectLocKey = string.Empty;
            if (item == null || !item.Valid || item.Amount <= 0 || item.UniqueIndex <= 0)
            {
                return false;
            }
            if (StorageDiskCodec.IsStorageDiskItem(item.UniqueIndex))
            {
                rejectLocKey = "me.toast.nested_disk";
                return false;
            }
            if (item.baseItem != null && item.baseItem.MaxUses > 1 && item.Uses < item.baseItem.MaxUses)
            {
                rejectLocKey = "me.toast.damaged_tool";
                return false;
            }
            return true;
        }

        private static DigitalStorageDriveNode ResolvePrimaryDrive(IMeNetworkNode anchor)
        {
            DigitalStorageDriveNode asDrive = anchor as DigitalStorageDriveNode;
            if (asDrive != null && asDrive.IsMeOnline && asDrive.ObjectIndex != 0u)
            {
                return asDrive;
            }
            List<DigitalStorageDriveNode> drives = GetNetworkDrives(anchor);
            for (int i = 0; i < drives.Count; i++)
            {
                if (drives[i] != null && drives[i].ObjectIndex != 0u)
                {
                    return drives[i];
                }
            }
            return null;
        }

        private static bool HasAnyCapacity(List<DigitalStorageDriveLogic> logics)
        {
            if (logics == null)
            {
                return false;
            }
            for (int i = 0; i < logics.Count; i++)
            {
                if (logics[i] != null && logics[i].TotalCapacity > 0)
                {
                    return true;
                }
            }
            return false;
        }

        public static bool TryDepositFromPlayer(
            Network_Player player,
            IMeNetworkNode anchor,
            Slot sourceSlot,
            int requestedCount,
            out string feedbackLocKey)
        {
            feedbackLocKey = string.Empty;
            if (player == null || sourceSlot == null || sourceSlot.IsEmpty || requestedCount <= 0)
            {
                return false;
            }

            string statusKey;
            if (!IsAnchorOnline(anchor, out statusKey))
            {
                feedbackLocKey = "me.toast.offline";
                return false;
            }

            ItemInstance inst = sourceSlot.itemInstance;
            string rejectKey;
            if (!CanStoreInventoryItem(inst, out rejectKey))
            {
                feedbackLocKey = rejectKey;
                return false;
            }

            int itemIndex = inst.UniqueIndex;
            int count = requestedCount < inst.Amount ? requestedCount : inst.Amount;
            string exclusive = inst.exclusiveString ?? string.Empty;

            if (RaftGameFacade.IsHost)
            {
                List<DigitalStorageDriveNode> drives = GetNetworkDrives(anchor);
                if (drives.Count == 0)
                {
                    feedbackLocKey = "me.toast.offline";
                    return false;
                }

                int[] prevItems;
                int[] prevTypes;
                List<DigitalStorageDriveLogic> logics = SnapshotDriveMetrics(drives, out prevItems, out prevTypes);

                bool anyMutated;
                int inserted = DigitalStorageNetworkLogic.TryInsert(logics, itemIndex, count, exclusive, out anyMutated);
                if (inserted <= 0)
                {
                    feedbackLocKey = HasAnyCapacity(logics) ? "me.toast.no_space" : "ui.me.status.no_disks";
                    return false;
                }

                sourceSlot.RemoveItem(inserted);
                if (anyMutated)
                {
                    MarkMutatedDrivesDirty(drives, prevItems, prevTypes, false);
                    NotifyNetworkStateChanged();
                }
                return true;
            }

            DigitalStorageDriveNode targetDrive = ResolvePrimaryDrive(anchor);
            if (targetDrive == null)
            {
                feedbackLocKey = "me.toast.offline";
                return false;
            }

            List<DigitalStorageDriveNode> clientDrives = GetNetworkDrives(anchor);
            List<DigitalStorageDriveLogic> clientLogics = ExtractLogics(clientDrives);
            if (clientDrives.Count == 0 || !DigitalStorageNetworkLogic.CanAccept(clientLogics, itemIndex, exclusive))
            {
                feedbackLocKey = HasAnyCapacity(clientLogics) ? "me.toast.no_space" : "ui.me.status.no_disks";
                return false;
            }

            sourceSlot.RemoveItem(count);
            int reqId = NextReqId();
            IndustrialNetworkSync.SendMePut(reqId, targetDrive.ObjectIndex, itemIndex, count, exclusive);
            return true;
        }

        public static bool TryWithdrawToPlayer(
            Network_Player player,
            IMeNetworkNode anchor,
            StorageItemKey key,
            int requestedCount,
            out string feedbackLocKey)
        {
            feedbackLocKey = string.Empty;
            if (player == null || player.Inventory == null || key.ItemIndex <= 0 || requestedCount <= 0)
            {
                return false;
            }

            string statusKey;
            if (!IsAnchorOnline(anchor, out statusKey))
            {
                feedbackLocKey = "me.toast.offline";
                return false;
            }

            if (RaftGameFacade.IsHost)
            {
                List<DigitalStorageDriveNode> drives = GetNetworkDrives(anchor);
                if (drives.Count == 0)
                {
                    feedbackLocKey = "me.toast.offline";
                    return false;
                }

                int[] prevItems;
                int[] prevTypes;
                List<DigitalStorageDriveLogic> logics = SnapshotDriveMetrics(drives, out prevItems, out prevTypes);

                bool anyMutated;
                int extracted = DigitalStorageNetworkLogic.TryExtract(logics, key.ItemIndex, requestedCount, key.ExclusiveString, out anyMutated);
                if (extracted <= 0)
                {
                    return false;
                }

                int added = AddItemsToPlayerInventory(player.Inventory, key.ItemIndex, extracted, key.ExclusiveString, false);
                int leftover = extracted - added;
                if (leftover > 0)
                {
                    bool refundMutated;
                    DigitalStorageNetworkLogic.TryInsert(logics, key.ItemIndex, leftover, key.ExclusiveString, out refundMutated);
                    if (added <= 0)
                    {
                        feedbackLocKey = "me.toast.inv_full";
                        return false;
                    }
                    feedbackLocKey = "me.toast.inv_full";
                }

                if (anyMutated)
                {
                    MarkMutatedDrivesDirty(drives, prevItems, prevTypes, false);
                    NotifyNetworkStateChanged();
                }
                return added > 0;
            }

            DigitalStorageDriveNode targetDrive = ResolvePrimaryDrive(anchor);
            if (targetDrive == null)
            {
                feedbackLocKey = "me.toast.offline";
                return false;
            }

            int reqId = NextReqId();
            IndustrialNetworkSync.SendMeTake(reqId, targetDrive.ObjectIndex, key.ItemIndex, requestedCount, key.ExclusiveString);
            return true;
        }

        public static int DepositMatchingFromPlayer(Network_Player player, IMeNetworkNode anchor)
        {
            if (player == null || player.Inventory == null || player.Inventory.allSlots == null)
            {
                return 0;
            }

            List<DigitalStorageDriveNode> drives = GetNetworkDrives(anchor);
            if (drives.Count == 0)
            {
                return 0;
            }
            List<DigitalStorageDriveLogic> logics = ExtractLogics(drives);

            int totalDeposited = 0;
            List<Slot> slots = player.Inventory.allSlots;
            for (int i = 0; i < slots.Count; i++)
            {
                Slot s = slots[i];
                if (s == null || !s.active || s.IsEmpty || s.itemInstance == null || !s.itemInstance.Valid)
                {
                    continue;
                }
                if (s.slotType == SlotType.Hotbar || s.slotType == SlotType.Equipment)
                {
                    continue;
                }
                if (IsMeToolItem(s.itemInstance))
                {
                    continue;
                }
                string rejectKey;
                if (!CanStoreInventoryItem(s.itemInstance, out rejectKey))
                {
                    continue;
                }
                if (!DigitalStorageNetworkLogic.ContainsItemIndex(logics, s.itemInstance.UniqueIndex))
                {
                    continue;
                }

                int before = s.itemInstance.Amount;
                string fb;
                if (TryDepositFromPlayer(player, anchor, s, before, out fb))
                {
                    int after = (!s.IsEmpty && s.itemInstance != null) ? s.itemInstance.Amount : 0;
                    int moved = before - after;
                    if (moved > 0)
                    {
                        totalDeposited += moved;
                    }
                }
            }

            return totalDeposited;
        }

        public static int DepositAllBackpackFromPlayer(Network_Player player, IMeNetworkNode anchor)
        {
            if (player == null || player.Inventory == null || player.Inventory.allSlots == null)
            {
                return 0;
            }

            string statusKey;
            if (!IsAnchorOnline(anchor, out statusKey))
            {
                return 0;
            }

            int totalDeposited = 0;
            List<Slot> slots = player.Inventory.allSlots;
            Slot selectedSlot = player.Inventory.GetSelectedHotbarSlot();
            for (int i = 0; i < slots.Count; i++)
            {
                Slot s = slots[i];
                if (s == null || s == selectedSlot || !s.active || s.IsEmpty || s.itemInstance == null || !s.itemInstance.Valid)
                {
                    continue;
                }
                if (s.slotType == SlotType.Hotbar || s.slotType == SlotType.Equipment)
                {
                    continue;
                }
                if (IsMeToolItem(s.itemInstance))
                {
                    continue;
                }
                string rejectKey;
                if (!CanStoreInventoryItem(s.itemInstance, out rejectKey))
                {
                    continue;
                }

                int before = s.itemInstance.Amount;
                string fb;
                if (TryDepositFromPlayer(player, anchor, s, before, out fb))
                {
                    int after = (!s.IsEmpty && s.itemInstance != null) ? s.itemInstance.Amount : 0;
                    int moved = before - after;
                    if (moved > 0)
                    {
                        totalDeposited += moved;
                    }
                }
            }

            return totalDeposited;
        }

        private static bool IsMeToolItem(ItemInstance inst)
        {
            if (inst == null || inst.baseItem == null)
            {
                return false;
            }
            string name = inst.baseItem.UniqueName;
            return string.Equals(name, PluginInfo.ItemNameWirelessStorageTerminal, StringComparison.Ordinal)
                || string.Equals(name, PluginInfo.ItemNameDigitalFiberConnector, StringComparison.Ordinal);
        }

        public static bool TryInsertDiskFromPlayer(
            Network_Player player,
            DigitalStorageDriveNode drive,
            int bayIndex,
            out string feedbackLocKey)
        {
            feedbackLocKey = string.Empty;
            if (player == null || player.Inventory == null || drive == null)
            {
                return false;
            }
            if (bayIndex < 0 || bayIndex >= DigitalStorageDriveLogic.BayCount)
            {
                return false;
            }
            if (drive.Logic.HasDisk(bayIndex))
            {
                feedbackLocKey = "me.toast.bay_full";
                return false;
            }

            Slot slot = player.Inventory.GetSelectedHotbarSlot();
            if (slot == null || slot.IsEmpty || slot.itemInstance == null || !slot.itemInstance.Valid)
            {
                return false;
            }

            int itemIndex = slot.itemInstance.UniqueIndex;
            int tier = StorageDiskCodec.GetTierForItemIndex(itemIndex);
            if (tier <= 0)
            {
                return false;
            }

            string payload = slot.itemInstance.exclusiveString ?? string.Empty;
            DigitalStorageConfig cfg = GameConfigStore.GetDigitalStorageConfig();
            StorageDiskData disk;
            if (!StorageDiskCodec.TryDeserialize(payload, tier, cfg, out disk) || disk == null)
            {
                disk = StorageDiskCodec.CreateEmptyDisk(tier, cfg);
            }

            if (RaftGameFacade.IsHost)
            {
                if (!drive.Logic.TryInsertDisk(bayIndex, disk))
                {
                    feedbackLocKey = "me.toast.bay_full";
                    return false;
                }
                slot.RemoveItem(1);
                drive.MarkDirtyAndScheduleSync(true);
                PowerGridManager.RecalculatePowerGrid(0f);
                NotifyNetworkStateChanged();
                feedbackLocKey = "me.toast.disk_inserted";
                return true;
            }

            slot.RemoveItem(1);
            string serialized = StorageDiskCodec.Serialize(disk);
            IndustrialNetworkSync.SendMeDiskPut(drive.ObjectIndex, bayIndex, tier, serialized);
            feedbackLocKey = "me.toast.disk_inserted";
            return true;
        }

        public static bool TryEjectDiskToPlayer(
            Network_Player player,
            DigitalStorageDriveNode drive,
            int bayIndex,
            out string feedbackLocKey)
        {
            feedbackLocKey = string.Empty;
            if (player == null || player.Inventory == null || drive == null)
            {
                return false;
            }
            if (bayIndex < 0 || bayIndex >= DigitalStorageDriveLogic.BayCount)
            {
                return false;
            }
            if (!drive.Logic.HasDisk(bayIndex))
            {
                feedbackLocKey = "me.toast.bay_empty";
                return false;
            }

            if (RaftGameFacade.IsHost)
            {
                StorageDiskData ejected;
                if (!drive.Logic.TryEjectDisk(bayIndex, out ejected) || ejected == null)
                {
                    feedbackLocKey = "me.toast.bay_empty";
                    return false;
                }
                string payload = StorageDiskCodec.Serialize(ejected);
                GiveDiskItemToPlayer(player.Inventory, ejected.Tier, payload);
                drive.MarkDirtyAndScheduleSync(true);
                PowerGridManager.RecalculatePowerGrid(0f);
                NotifyNetworkStateChanged();
                feedbackLocKey = "me.toast.disk_ejected";
                return true;
            }

            IndustrialNetworkSync.SendMeDiskEject(drive.ObjectIndex, bayIndex);
            feedbackLocKey = "me.toast.disk_ejected";
            return true;
        }

        // ==================== Host / Client Packet Handlers ====================

        public static void HandleHostMePut(ulong senderSteamId, int reqId, uint driveObjIdx, int itemIndex, int count, string exclusiveString)
        {
            if (!RaftGameFacade.IsHost || itemIndex <= 0 || count <= 0)
            {
                return;
            }

            string safeExclusive = exclusiveString ?? string.Empty;
            DigitalStorageDriveNode drive = FindDriveByObjectIndex(driveObjIdx);
            if (drive == null || !drive.IsMeOnline || StorageDiskCodec.IsStorageDiskItem(itemIndex))
            {
                IndustrialNetworkSync.SendMePutRefund(senderSteamId, reqId, itemIndex, count, safeExclusive);
                return;
            }

            List<DigitalStorageDriveNode> drives = GetNetworkDrives(drive);
            if (drives.Count == 0)
            {
                IndustrialNetworkSync.SendMePutRefund(senderSteamId, reqId, itemIndex, count, safeExclusive);
                return;
            }

            int[] prevItems;
            int[] prevTypes;
            List<DigitalStorageDriveLogic> logics = SnapshotDriveMetrics(drives, out prevItems, out prevTypes);

            bool anyMutated;
            int inserted = DigitalStorageNetworkLogic.TryInsert(logics, itemIndex, count, safeExclusive, out anyMutated);
            if (anyMutated && inserted > 0)
            {
                MarkMutatedDrivesDirty(drives, prevItems, prevTypes, false);
                NotifyNetworkStateChanged();
            }

            int refundCount = count - inserted;
            if (refundCount > 0)
            {
                IndustrialNetworkSync.SendMePutRefund(senderSteamId, reqId, itemIndex, refundCount, safeExclusive);
            }
        }

        public static void HandleClientMePutRefund(int reqId, int itemIndex, int refundCount, string exclusiveString)
        {
            if (itemIndex <= 0 || refundCount <= 0)
            {
                return;
            }
            Network_Player localPlayer = RaftGameFacade.LocalPlayer;
            if (localPlayer == null || localPlayer.Inventory == null)
            {
                return;
            }
            AddItemsToPlayerInventory(localPlayer.Inventory, itemIndex, refundCount, exclusiveString ?? string.Empty, true);
            RaftGameFacade.ShowToast(LocalizationStore.T("me.toast.no_space"), 2, localPlayer);
        }

        public static void HandleHostMeTake(ulong senderSteamId, int reqId, uint driveObjIdx, int itemIndex, int count, string exclusiveString)
        {
            if (!RaftGameFacade.IsHost || itemIndex <= 0 || count <= 0)
            {
                return;
            }

            string safeExclusive = exclusiveString ?? string.Empty;
            DigitalStorageDriveNode drive = FindDriveByObjectIndex(driveObjIdx);
            if (drive == null || !drive.IsMeOnline)
            {
                return;
            }

            List<DigitalStorageDriveNode> drives = GetNetworkDrives(drive);
            if (drives.Count == 0)
            {
                return;
            }

            int[] prevItems;
            int[] prevTypes;
            List<DigitalStorageDriveLogic> logics = SnapshotDriveMetrics(drives, out prevItems, out prevTypes);

            bool anyMutated;
            int extracted = DigitalStorageNetworkLogic.TryExtract(logics, itemIndex, count, safeExclusive, out anyMutated);
            if (extracted > 0)
            {
                if (anyMutated)
                {
                    MarkMutatedDrivesDirty(drives, prevItems, prevTypes, false);
                    NotifyNetworkStateChanged();
                }
                IndustrialNetworkSync.SendMeTakeOk(senderSteamId, reqId, itemIndex, extracted, safeExclusive);
            }
        }

        public static void HandleClientMeTakeOk(int reqId, int itemIndex, int actualCount, string exclusiveString)
        {
            if (itemIndex <= 0 || actualCount <= 0)
            {
                return;
            }
            Network_Player localPlayer = RaftGameFacade.LocalPlayer;
            if (localPlayer == null || localPlayer.Inventory == null)
            {
                return;
            }
            AddItemsToPlayerInventory(localPlayer.Inventory, itemIndex, actualCount, exclusiveString ?? string.Empty, true);
            NotifyNetworkStateChanged();
        }

        public static void HandleHostMeDiskPut(ulong senderSteamId, uint driveObjIdx, int bayIndex, int tier, string payload)
        {
            if (!RaftGameFacade.IsHost)
            {
                return;
            }
            string safePayload = payload ?? string.Empty;
            DigitalStorageDriveNode drive = FindDriveByObjectIndex(driveObjIdx);
            if (drive == null || bayIndex < 0 || bayIndex >= DigitalStorageDriveLogic.BayCount || drive.Logic.HasDisk(bayIndex))
            {
                IndustrialNetworkSync.SendMeDiskRefund(senderSteamId, tier, safePayload);
                return;
            }

            DigitalStorageConfig cfg = GameConfigStore.GetDigitalStorageConfig();
            StorageDiskData disk;
            if (!StorageDiskCodec.TryDeserialize(safePayload, tier, cfg, out disk) || disk == null)
            {
                if (!StorageDiskCodec.IsValidTier(tier))
                {
                    return;
                }
                disk = StorageDiskCodec.CreateEmptyDisk(tier, cfg);
            }

            if (!drive.Logic.TryInsertDisk(bayIndex, disk))
            {
                IndustrialNetworkSync.SendMeDiskRefund(senderSteamId, tier, safePayload);
                return;
            }

            drive.MarkDirtyAndScheduleSync(true);
            PowerGridManager.RecalculatePowerGrid(0f);
            NotifyNetworkStateChanged();
        }

        public static void HandleHostMeDiskEject(ulong senderSteamId, uint driveObjIdx, int bayIndex)
        {
            if (!RaftGameFacade.IsHost)
            {
                return;
            }
            DigitalStorageDriveNode drive = FindDriveByObjectIndex(driveObjIdx);
            if (drive == null || bayIndex < 0 || bayIndex >= DigitalStorageDriveLogic.BayCount)
            {
                return;
            }

            StorageDiskData ejected;
            if (!drive.Logic.TryEjectDisk(bayIndex, out ejected) || ejected == null)
            {
                return;
            }

            string payload = StorageDiskCodec.Serialize(ejected);
            drive.MarkDirtyAndScheduleSync(true);
            PowerGridManager.RecalculatePowerGrid(0f);
            NotifyNetworkStateChanged();
            IndustrialNetworkSync.SendMeDiskRefund(senderSteamId, ejected.Tier, payload);
        }

        public static void HandleClientMeDiskRefund(int tier, string payload)
        {
            Network_Player localPlayer = RaftGameFacade.LocalPlayer;
            if (localPlayer == null || localPlayer.Inventory == null)
            {
                return;
            }
            GiveDiskItemToPlayer(localPlayer.Inventory, tier, payload ?? string.Empty);
            NotifyNetworkStateChanged();
        }

        // ==================== Helpers ====================

        private static int NextReqId()
        {
            int id = _nextReqId++;
            if (_nextReqId <= 0)
            {
                _nextReqId = 1;
            }
            return id;
        }

        internal static void GiveDiskItemToPlayer(PlayerInventory inventory, int tier, string payload)
        {
            if (inventory == null)
            {
                return;
            }
            int itemIndex = StorageDiskCodec.GetItemIndexForTier(tier);
            if (itemIndex <= 0)
            {
                return;
            }
            Item_Base diskItem = ItemManager.GetItemByIndex(itemIndex);
            if (diskItem == null)
            {
                return;
            }
            int maxUses = diskItem.MaxUses > 0 ? diskItem.MaxUses : 1;
            ItemInstance inst = new ItemInstance(diskItem, 1, maxUses, payload ?? string.Empty);
            inventory.AddItem(inst, true);
        }

        private static int AddItemsToPlayerInventory(
            PlayerInventory inventory,
            int itemIndex,
            int count,
            string exclusiveString,
            bool dropIfFull)
        {
            if (inventory == null || itemIndex <= 0 || count <= 0)
            {
                return 0;
            }
            Item_Base item = ItemManager.GetItemByIndex(itemIndex);
            if (item == null)
            {
                return 0;
            }
            int maxUses = item.MaxUses > 0 ? item.MaxUses : 1;
            int stackSize = (item.settings_Inventory != null && item.settings_Inventory.Stackable && item.settings_Inventory.StackSize > 0)
                ? item.settings_Inventory.StackSize
                : 1;
            string safeExclusive = exclusiveString ?? string.Empty;

            int remaining = count;
            int totalAdded = 0;
            while (remaining > 0)
            {
                int chunk = remaining > stackSize ? stackSize : remaining;
                ItemInstance inst = new ItemInstance(item, chunk, maxUses, safeExclusive);
                inventory.AddItem(inst, dropIfFull);
                int added = dropIfFull ? chunk : (chunk - inst.Amount);
                if (added <= 0)
                {
                    break;
                }
                totalAdded += added;
                remaining -= added;
            }
            return totalAdded;
        }
    }
}
