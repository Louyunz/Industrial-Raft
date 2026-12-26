using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using IndustrialRaft.Core;
using IndustrialRaft.Machines;
using UnityEngine;

namespace IndustrialRaft.Systems
{
    /// <summary>
    /// 通用工业状态持久化与快照编解码器：
    /// 1. 自动序列化所有已注册的 IStatefulMachine（未来新增任何机器无需修改此类）；
    /// 2. 自动序列化所有末端电缆连接头（PowerWireLink，基于 IPowerGridNode 通用契约 + 原版多槽 Battery 端点）；
    /// 3. 同一份快照格式同时用于本地世界存档（IndustrialRaftState.txt）与房主→客机联机全量同步。
    /// </summary>
    public static class PowerGridPersistence
    {
        private const string StateFileName = "IndustrialRaftState.txt";

        private class SavedMachineState
        {
            public string MachineTypeId;
            public uint BlockObjectIndex;
            public Vector3 LocalPos;
            public Dictionary<string, string> Data;
            public string RawKv;
        }

        internal struct SavedEndpointRef
        {
            public PowerEndpointKind Kind;
            public uint BlockObjectIndex;
            public int SubIndex;
            public Vector3 LocalPos;
        }

        private class SavedLinkState
        {
            public SavedEndpointRef EndpointA;
            public SavedEndpointRef EndpointB;
        }

        private struct SavedMeNodeRef
        {
            public IndustrialRaft.Systems.DigitalStorage.MeNodeKind Kind;
            public uint BlockObjectIndex;
            public Vector3 LocalPos;
        }

        private class SavedMeFiberLinkState
        {
            public SavedMeNodeRef NodeA;
            public SavedMeNodeRef NodeB;
        }

        private class SavedConveyorState
        {
            public string SpanId;
            public ConveyorAnchorSpec StartSpec;
            public ConveyorAnchorSpec EndSpec;
            public IndustrialRaft.Systems.Logistics.ConveyorRouteMode RouteMode;
            public bool IsPaused;
            public int SpeedTier;
            public string CompactItems;
        }

        private class SavedPlantGeneState
        {
            public uint PlantObjectIndex;
            public string Encoded;
        }

        private class WorldStateSnapshot
        {
            public List<SavedMachineState> Machines = new List<SavedMachineState>();
            public List<SavedLinkState> Links = new List<SavedLinkState>();
            public List<SavedMeFiberLinkState> MeLinks = new List<SavedMeFiberLinkState>();
            public List<SavedConveyorState> Conveyors = new List<SavedConveyorState>();
            public List<SavedPlantGeneState> PlantGenes = new List<SavedPlantGeneState>();
            public List<string> UnlockedTechs = new List<string>();
            public bool HasTechSection;
            public List<SavedEndpointRef> TrippedEndpoints = new List<SavedEndpointRef>();
            public bool HasTripSection;
            public string PowerTopologySignature = string.Empty;
            public string MeLinkSignature = string.Empty;
            public string TechSignature = string.Empty;
            public bool AnyLinkOrTripUsesBattery;

            public bool IsEmpty
            {
                get { return Machines.Count == 0 && Links.Count == 0 && MeLinks.Count == 0 && Conveyors.Count == 0 && PlantGenes.Count == 0 && TrippedEndpoints.Count == 0; }
            }
        }

        private static WorldStateSnapshot _pendingSnapshot;
        private static bool _pendingSyncLinksExact;
        private static float _pendingRetryTimer;

        private static readonly Dictionary<IStatefulMachine, string> _lastAppliedMachineKv =
            new Dictionary<IStatefulMachine, string>();
        private static string _lastAppliedPowerTopologySig;
        private static int _lastAppliedPowerTopologyVersion = -1;
        private static string _lastAppliedMeLinkSig;
        private static string _lastAppliedTechSig;

        public static bool HasPendingRestore
        {
            get { return _pendingSnapshot != null && !_pendingSnapshot.IsEmpty; }
        }

        public static void ClearPendingRestore()
        {
            _pendingSnapshot = null;
            _pendingSyncLinksExact = false;
            _pendingRetryTimer = 0f;
        }

        internal static void RecordAppliedMachineKv(IStatefulMachine machine, string rawKv)
        {
            if (machine != null)
            {
                _lastAppliedMachineKv[machine] = rawKv ?? string.Empty;
            }
        }

        internal static void ClearClientSyncDiffCache()
        {
            _lastAppliedMachineKv.Clear();
            _lastAppliedPowerTopologySig = null;
            _lastAppliedPowerTopologyVersion = -1;
            _lastAppliedMeLinkSig = null;
            _lastAppliedTechSig = null;
        }

        public static void SaveCurrentWorldState()
        {
            try
            {
                string worldDir = GetCurrentWorldDirectory();
                if (string.IsNullOrEmpty(worldDir))
                {
                    return;
                }

                string content = ExportWorldSnapshotText();
                List<string> targetPaths = new List<string>();

                string latestDir = FindLatestBackupDirectory(worldDir);
                if (!string.IsNullOrEmpty(latestDir) && Directory.Exists(latestDir))
                {
                    targetPaths.Add(Path.Combine(latestDir, StateFileName));
                }

                if (Directory.Exists(worldDir))
                {
                    targetPaths.Add(Path.Combine(worldDir, StateFileName));
                }

                int written = 0;
                for (int i = 0; i < targetPaths.Count; i++)
                {
                    File.WriteAllText(targetPaths[i], content, Encoding.UTF8);
                    written++;
                }

                if (ModLog.IsInitialized && written > 0)
                {
                    ModLog.Info(string.Format(
                        "[IndustrialRaft] Saved world state to {0}", targetPaths[0]));
                }
            }
            catch (Exception ex)
            {
                ModLog.Warning("[IndustrialRaft] Failed to save world state: " + ex);
            }
        }

        public static void RestoreCurrentWorldState()
        {
            ClearPendingRestore();
            ClearClientSyncDiffCache();
            try
            {
                string statePath = ResolveStateFileForLoad();
                if (string.IsNullOrEmpty(statePath) || !File.Exists(statePath))
                {
                    IndustrialRaft.Systems.TechTree.TechTreeRuntime.ApplyUnlockedFromSnapshot(null);
                    PowerGridManager.ClearAllTrips();
                    PowerGridManager.RefreshAllCableVisuals();
                    PowerGridManager.RecalculatePowerGrid(0f);
                    return;
                }

                string content = File.ReadAllText(statePath, Encoding.UTF8);
                int appliedMachines, appliedLinks;
                bool hasPending;
                ApplyWorldSnapshotText(content, false, out appliedMachines, out appliedLinks, out hasPending);

                ModLog.Info(string.Format(
                    "[IndustrialRaft] Restored world state from {0}: machines={1}, links={2} (pending retry: {3})",
                    Path.GetFileName(statePath),
                    appliedMachines,
                    appliedLinks,
                    hasPending ? "yes" : "no"));
            }
            catch (Exception ex)
            {
                ModLog.Warning("[IndustrialRaft] Failed to restore world state: " + ex);
            }
        }

        /// <summary>
        /// 导出当前世界全部有状态机器与电缆连接头的完整快照文本（供存档与联机全量同步共用）。
        /// </summary>
        public static string ExportWorldSnapshotText()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("VERSION=2");

            List<IStatefulMachine> machines = MachineStateRegistry.GetSnapshot();
            Dictionary<string, string> scratch = new Dictionary<string, string>(StringComparer.Ordinal);
            for (int i = 0; i < machines.Count; i++)
            {
                IStatefulMachine m = machines[i];
                if (m == null || !m.IsPlaced || m.MachineTransform == null)
                {
                    continue;
                }
                scratch.Clear();
                m.WriteState(scratch);
                uint objIdx = MachineStateRegistry.GetBlockObjectIndex(m.MachineTransform);
                Vector3 pos = PowerGridManager.GetRaftLocalPosition(m.MachineTransform.position);
                sb.AppendFormat(CultureInfo.InvariantCulture,
                    "MACHINE|{0}|{1}|{2}|{3}|{4}|{5}\n",
                    StateCodec.EscapeToken(m.MachineTypeId),
                    objIdx,
                    StateCodec.FormatFloat(pos.x),
                    StateCodec.FormatFloat(pos.y),
                    StateCodec.FormatFloat(pos.z),
                    StateCodec.EncodeKV(scratch));
            }

            List<PowerWireLink> links = PowerGridManager.GetLinksSnapshot();
            for (int i = 0; i < links.Count; i++)
            {
                PowerWireLink link = links[i];
                if (link == null)
                {
                    continue;
                }
                SavedEndpointRef refA, refB;
                if (!TryBuildEndpointRef(link.EndpointA, out refA) || !TryBuildEndpointRef(link.EndpointB, out refB))
                {
                    continue;
                }
                sb.AppendFormat(CultureInfo.InvariantCulture,
                    "LINK|{0}|{1}|{2}|{3}|{4}|{5}|{6}|{7}|{8}|{9}|{10}|{11}\n",
                    (int)refA.Kind, refA.BlockObjectIndex, refA.SubIndex,
                    StateCodec.FormatFloat(refA.LocalPos.x), StateCodec.FormatFloat(refA.LocalPos.y), StateCodec.FormatFloat(refA.LocalPos.z),
                    (int)refB.Kind, refB.BlockObjectIndex, refB.SubIndex,
                    StateCodec.FormatFloat(refB.LocalPos.x), StateCodec.FormatFloat(refB.LocalPos.y), StateCodec.FormatFloat(refB.LocalPos.z));
            }

            List<IndustrialRaft.Systems.DigitalStorage.MeFiberLink> meLinks = IndustrialRaft.Systems.DigitalStorage.DigitalStorageNetworkManager.GetFiberLinksSnapshot();
            for (int i = 0; i < meLinks.Count; i++)
            {
                IndustrialRaft.Systems.DigitalStorage.MeFiberLink ml = meLinks[i];
                if (ml == null)
                {
                    continue;
                }
                SavedMeNodeRef mrA, mrB;
                if (!TryBuildMeNodeRef(ml.NodeA, out mrA) || !TryBuildMeNodeRef(ml.NodeB, out mrB))
                {
                    continue;
                }
                sb.AppendFormat(CultureInfo.InvariantCulture,
                    "MELINK|{0}|{1}|{2}|{3}|{4}|{5}|{6}|{7}|{8}|{9}\n",
                    (int)mrA.Kind, mrA.BlockObjectIndex,
                    StateCodec.FormatFloat(mrA.LocalPos.x), StateCodec.FormatFloat(mrA.LocalPos.y), StateCodec.FormatFloat(mrA.LocalPos.z),
                    (int)mrB.Kind, mrB.BlockObjectIndex,
                    StateCodec.FormatFloat(mrB.LocalPos.x), StateCodec.FormatFloat(mrB.LocalPos.y), StateCodec.FormatFloat(mrB.LocalPos.z));
            }

            List<ConveyorBeltSpan> spans = IndustrialRaft.Systems.Logistics.ConveyorNetworkManager.GetSpansSnapshot();
            for (int i = 0; i < spans.Count; i++)
            {
                if (spans[i] != null)
                {
                    sb.Append(spans[i].SerializeStateLine());
                    sb.Append('\n');
                }
            }

            List<KeyValuePair<uint, string>> plantGenes = IndustrialRaft.Systems.Genetics.TransgenicPlantRegistry.GetSnapshot();
            for (int i = 0; i < plantGenes.Count; i++)
            {
                sb.AppendFormat(CultureInfo.InvariantCulture,
                    "PLANTGENE|{0}|{1}\n",
                    plantGenes[i].Key,
                    StateCodec.EscapeToken(plantGenes[i].Value));
            }

            sb.AppendLine("TECH_INIT|1");
            List<string> unlockedTechs = IndustrialRaft.Systems.TechTree.TechTreeRuntime.GetUnlockedSnapshot();
            for (int i = 0; i < unlockedTechs.Count; i++)
            {
                if (!string.IsNullOrEmpty(unlockedTechs[i]))
                {
                    sb.Append("TECH|");
                    sb.Append(StateCodec.EscapeToken(unlockedTechs[i]));
                    sb.Append('\n');
                }
            }

            sb.AppendLine("TRIP_INIT|1");
            List<PowerEndpoint> trippedReps = PowerGridManager.GetTrippedRepresentativeEndpointsSnapshot();
            for (int i = 0; i < trippedReps.Count; i++)
            {
                SavedEndpointRef tripRef;
                if (!TryBuildEndpointRef(trippedReps[i], out tripRef))
                {
                    continue;
                }
                sb.AppendFormat(CultureInfo.InvariantCulture,
                    "TRIP|{0}|{1}|{2}|{3}|{4}|{5}\n",
                    (int)tripRef.Kind, tripRef.BlockObjectIndex, tripRef.SubIndex,
                    StateCodec.FormatFloat(tripRef.LocalPos.x), StateCodec.FormatFloat(tripRef.LocalPos.y), StateCodec.FormatFloat(tripRef.LocalPos.z));
            }

            return sb.ToString();
        }

        /// <summary>
        /// 导出指定船只（MultiRaftCore shipId）的工业机器、电网连线、传送带、转基因作物与跳闸状态快照。
        /// 不包含全局 TECH| 解锁，以免跨世界覆盖目标世界科技进度。
        /// </summary>
        public static string ExportShipSnapshotText(ushort shipId, Transform shipPivot)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("VERSION=2");
            int exportedCount = 0;

            List<IStatefulMachine> machines = MachineStateRegistry.GetSnapshot();
            Dictionary<string, string> scratch = new Dictionary<string, string>(StringComparer.Ordinal);
            for (int i = 0; i < machines.Count; i++)
            {
                IStatefulMachine m = machines[i];
                if (m == null || !m.IsPlaced || m.MachineTransform == null)
                {
                    continue;
                }
                if (IndustrialRaft.Compat.ShipContextCompat.GetShipId(m.MachineTransform) != shipId)
                {
                    continue;
                }
                scratch.Clear();
                m.WriteState(scratch);
                uint objIdx = MachineStateRegistry.GetBlockObjectIndex(m.MachineTransform);
                Vector3 pos = ToShipLocalPos(shipPivot, m.MachineTransform.position);
                sb.AppendFormat(CultureInfo.InvariantCulture,
                    "MACHINE|{0}|{1}|{2}|{3}|{4}|{5}\n",
                    StateCodec.EscapeToken(m.MachineTypeId),
                    objIdx,
                    StateCodec.FormatFloat(pos.x),
                    StateCodec.FormatFloat(pos.y),
                    StateCodec.FormatFloat(pos.z),
                    StateCodec.EncodeKV(scratch));
                exportedCount++;
            }

            List<PowerWireLink> links = PowerGridManager.GetLinksSnapshot();
            for (int i = 0; i < links.Count; i++)
            {
                PowerWireLink link = links[i];
                if (link == null)
                {
                    continue;
                }
                SavedEndpointRef refA, refB;
                if (!TryBuildEndpointRefForShip(link.EndpointA, shipId, shipPivot, out refA)
                    || !TryBuildEndpointRefForShip(link.EndpointB, shipId, shipPivot, out refB))
                {
                    continue;
                }
                sb.AppendFormat(CultureInfo.InvariantCulture,
                    "LINK|{0}|{1}|{2}|{3}|{4}|{5}|{6}|{7}|{8}|{9}|{10}|{11}\n",
                    (int)refA.Kind, refA.BlockObjectIndex, refA.SubIndex,
                    StateCodec.FormatFloat(refA.LocalPos.x), StateCodec.FormatFloat(refA.LocalPos.y), StateCodec.FormatFloat(refA.LocalPos.z),
                    (int)refB.Kind, refB.BlockObjectIndex, refB.SubIndex,
                    StateCodec.FormatFloat(refB.LocalPos.x), StateCodec.FormatFloat(refB.LocalPos.y), StateCodec.FormatFloat(refB.LocalPos.z));
                exportedCount++;
            }

            List<IndustrialRaft.Systems.DigitalStorage.MeFiberLink> shipMeLinks = IndustrialRaft.Systems.DigitalStorage.DigitalStorageNetworkManager.GetFiberLinksSnapshot();
            for (int i = 0; i < shipMeLinks.Count; i++)
            {
                IndustrialRaft.Systems.DigitalStorage.MeFiberLink ml = shipMeLinks[i];
                if (ml == null)
                {
                    continue;
                }
                SavedMeNodeRef mrA, mrB;
                if (!TryBuildMeNodeRefForShip(ml.NodeA, shipId, shipPivot, out mrA)
                    || !TryBuildMeNodeRefForShip(ml.NodeB, shipId, shipPivot, out mrB))
                {
                    continue;
                }
                sb.AppendFormat(CultureInfo.InvariantCulture,
                    "MELINK|{0}|{1}|{2}|{3}|{4}|{5}|{6}|{7}|{8}|{9}\n",
                    (int)mrA.Kind, mrA.BlockObjectIndex,
                    StateCodec.FormatFloat(mrA.LocalPos.x), StateCodec.FormatFloat(mrA.LocalPos.y), StateCodec.FormatFloat(mrA.LocalPos.z),
                    (int)mrB.Kind, mrB.BlockObjectIndex,
                    StateCodec.FormatFloat(mrB.LocalPos.x), StateCodec.FormatFloat(mrB.LocalPos.y), StateCodec.FormatFloat(mrB.LocalPos.z));
                exportedCount++;
            }

            List<ConveyorBeltSpan> spans = IndustrialRaft.Systems.Logistics.ConveyorNetworkManager.GetSpansSnapshot();
            for (int i = 0; i < spans.Count; i++)
            {
                ConveyorBeltSpan span = spans[i];
                if (span == null)
                {
                    continue;
                }
                if (IndustrialRaft.Compat.ShipContextCompat.GetShipId(span.transform) != shipId)
                {
                    continue;
                }
                sb.Append(span.SerializeStateLine());
                sb.Append('\n');
                exportedCount++;
            }

            List<KeyValuePair<uint, string>> plantGenes = IndustrialRaft.Systems.Genetics.TransgenicPlantRegistry.GetSnapshot();
            for (int i = 0; i < plantGenes.Count; i++)
            {
                uint pIdx = plantGenes[i].Key;
                Block blk = BlockCreator.GetBlockByObjectIndex(pIdx);
                if (blk == null || IndustrialRaft.Compat.ShipContextCompat.GetShipId(blk.transform) != shipId)
                {
                    continue;
                }
                sb.AppendFormat(CultureInfo.InvariantCulture,
                    "PLANTGENE|{0}|{1}\n",
                    pIdx,
                    StateCodec.EscapeToken(plantGenes[i].Value));
                exportedCount++;
            }

            List<PowerEndpoint> trippedReps = PowerGridManager.GetTrippedRepresentativeEndpointsSnapshot();
            List<SavedEndpointRef> shipTrips = new List<SavedEndpointRef>();
            for (int i = 0; i < trippedReps.Count; i++)
            {
                SavedEndpointRef tripRef;
                if (TryBuildEndpointRefForShip(trippedReps[i], shipId, shipPivot, out tripRef))
                {
                    shipTrips.Add(tripRef);
                }
            }
            if (shipTrips.Count > 0)
            {
                sb.AppendLine("TRIP_INIT|1");
                for (int i = 0; i < shipTrips.Count; i++)
                {
                    SavedEndpointRef tripRef = shipTrips[i];
                    sb.AppendFormat(CultureInfo.InvariantCulture,
                        "TRIP|{0}|{1}|{2}|{3}|{4}|{5}\n",
                        (int)tripRef.Kind, tripRef.BlockObjectIndex, tripRef.SubIndex,
                        StateCodec.FormatFloat(tripRef.LocalPos.x), StateCodec.FormatFloat(tripRef.LocalPos.y), StateCodec.FormatFloat(tripRef.LocalPos.z));
                    exportedCount++;
                }
            }

            if (exportedCount == 0)
            {
                return string.Empty;
            }
            return sb.ToString();
        }

        /// <summary>
        /// 增量导入跨世界船只的工业状态快照（使用 oldToNew ObjectIndex 重映射，不覆盖现有电网或全局科技）。
        /// </summary>
        public static void ImportShipSnapshotText(
            ushort shipId,
            Transform shipPivot,
            Dictionary<uint, uint> oldToNew,
            string snapshotText)
        {
            if (string.IsNullOrEmpty(snapshotText))
            {
                return;
            }

            string suffix = "s" + shipId.ToString(CultureInfo.InvariantCulture) + "_" + Guid.NewGuid().ToString("N").Substring(0, 6);
            string remapped = ShipSnapshotRemapper.RemapSnapshot(snapshotText, oldToNew, suffix);
            WorldStateSnapshot snapshot = DeserializeState(remapped);
            if (snapshot == null)
            {
                return;
            }
            snapshot.HasTechSection = false;
            snapshot.UnlockedTechs.Clear();

            int appliedMachines, appliedLinks, prunedLinks;
            List<PowerEndpoint> resolvedTrips;
            bool powerTopologyChanged, meLinksChanged;
            ApplySnapshot(snapshot, false, out appliedMachines, out appliedLinks, out prunedLinks, out resolvedTrips, out powerTopologyChanged, out meLinksChanged);

            if (resolvedTrips.Count > 0)
            {
                PowerGridManager.AddTrippedEndpoints(resolvedTrips);
            }

            if (!snapshot.IsEmpty)
            {
                if (_pendingSnapshot == null)
                {
                    _pendingSnapshot = snapshot;
                }
                else
                {
                    _pendingSnapshot.Machines.AddRange(snapshot.Machines);
                    _pendingSnapshot.Links.AddRange(snapshot.Links);
                    _pendingSnapshot.MeLinks.AddRange(snapshot.MeLinks);
                    _pendingSnapshot.Conveyors.AddRange(snapshot.Conveyors);
                    _pendingSnapshot.PlantGenes.AddRange(snapshot.PlantGenes);
                    _pendingSnapshot.TrippedEndpoints.AddRange(snapshot.TrippedEndpoints);
                    if (snapshot.HasTripSection)
                    {
                        _pendingSnapshot.HasTripSection = true;
                    }
                }
                _pendingSyncLinksExact = false;
                _pendingRetryTimer = 0.25f;
            }

            PowerGridManager.RefreshAllCableVisuals();
            IndustrialRaft.Systems.DigitalStorage.DigitalStorageNetworkManager.RefreshDataCableVisuals();
            PowerGridManager.RecalculatePowerGrid(0f);

            if (IndustrialNetworkSync.IsHostAuthority && IndustrialNetworkSync.HasRemotePlayers())
            {
                IndustrialNetworkSync.BroadcastFullSnapshot();
            }

            ModLog.Info(string.Format(
                "[IndustrialRaft] Imported ship #{0} snapshot: machines={1}, links/belts={2}, pending={3}",
                shipId, appliedMachines, appliedLinks, snapshot.IsEmpty ? "no" : "yes"));
        }

        private static Vector3 ToShipLocalPos(Transform shipPivot, Vector3 worldPos)
        {
            if (shipPivot != null)
            {
                return shipPivot.InverseTransformPoint(worldPos);
            }
            return PowerGridManager.GetRaftLocalPosition(worldPos);
        }

        private static bool TryBuildEndpointRefForShip(PowerEndpoint ep, ushort shipId, Transform shipPivot, out SavedEndpointRef epRef)
        {
            epRef = default(SavedEndpointRef);
            if (!ep.IsValid)
            {
                return false;
            }
            Transform t = ep.Kind == PowerEndpointKind.Battery
                ? (ep.Battery != null ? ep.Battery.transform : null)
                : (ep.Node != null ? ep.Node.PowerNodeTransform : null);
            if (t == null)
            {
                return false;
            }
            if (IndustrialRaft.Compat.ShipContextCompat.GetShipId(t) != shipId)
            {
                return false;
            }

            epRef.Kind = ep.Kind;
            if (ep.Kind == PowerEndpointKind.Battery)
            {
                epRef.BlockObjectIndex = MachineStateRegistry.GetBlockObjectIndex(t);
                epRef.SubIndex = ep.Battery.BatteryIndex;
            }
            else
            {
                epRef.BlockObjectIndex = MachineStateRegistry.GetBlockObjectIndex(t);
                epRef.SubIndex = 0;
            }
            epRef.LocalPos = ToShipLocalPos(shipPivot, t.position);
            return true;
        }

        /// <summary>
        /// 应用一份世界快照文本（本地读档或房主下发的权威快照）。
        /// 当 syncLinksExact 为 true 时，会精确对齐连接头集合（移除不在快照中的陈旧连接）。
        /// </summary>
        public static void ApplyWorldSnapshotText(
            string content,
            bool syncLinksExact,
            out int appliedMachines,
            out int appliedLinks,
            out bool hasPending)
        {
            appliedMachines = 0;
            appliedLinks = 0;
            hasPending = false;

            WorldStateSnapshot snapshot = DeserializeState(content);
            if (snapshot == null)
            {
                return;
            }

            int prunedLinks;
            List<PowerEndpoint> resolvedTrips;
            bool powerTopologyChanged, meLinksChanged;
            ApplySnapshot(snapshot, syncLinksExact, out appliedMachines, out appliedLinks, out prunedLinks, out resolvedTrips, out powerTopologyChanged, out meLinksChanged);

            if (!snapshot.IsEmpty)
            {
                _pendingSnapshot = snapshot;
                _pendingSyncLinksExact = false;
                _pendingRetryTimer = 0.35f;
                hasPending = true;
            }
            else
            {
                ClearPendingRestore();
            }

            if (powerTopologyChanged)
            {
                if (snapshot.HasTripSection)
                {
                    PowerGridManager.ReplaceTrippedEndpoints(resolvedTrips);
                }
                else
                {
                    PowerGridManager.ClearAllTrips();
                }
            }

            if (syncLinksExact && snapshot.IsEmpty)
            {
                _lastAppliedPowerTopologyVersion = PowerGridManager.TopologyVersion;
            }

            if (powerTopologyChanged || appliedLinks > 0 || prunedLinks > 0)
            {
                PowerGridManager.RefreshAllCableVisuals();
            }
            if (meLinksChanged)
            {
                IndustrialRaft.Systems.DigitalStorage.DigitalStorageNetworkManager.RefreshDataCableVisuals();
            }
            if (appliedMachines > 0 || appliedLinks > 0 || prunedLinks > 0 || powerTopologyChanged || meLinksChanged || hasPending)
            {
                PowerGridManager.RecalculatePowerGrid(0f);
            }
        }

        public static void TickPendingRestore()
        {
            TickPendingRestore(Time.deltaTime);
        }

        public static void TickPendingRestore(float dt)
        {
            if (_pendingSnapshot == null || IndustrialRaft.Compat.RaftGameFacade.IsGameLoading || dt <= 0f)
            {
                return;
            }

            _pendingRetryTimer -= dt;
            if (_pendingRetryTimer > 0f)
            {
                return;
            }

            WorldStateSnapshot snapshot = _pendingSnapshot;
            bool syncExact = _pendingSyncLinksExact;
            _pendingSnapshot = null;

            int appliedMachines, appliedLinks, prunedLinks;
            List<PowerEndpoint> resolvedTrips;
            bool powerTopologyChanged, meLinksChanged;
            ApplySnapshot(snapshot, syncExact, out appliedMachines, out appliedLinks, out prunedLinks, out resolvedTrips, out powerTopologyChanged, out meLinksChanged);

            if (snapshot.HasTripSection)
            {
                PowerGridManager.AddTrippedEndpoints(resolvedTrips);
            }
            else
            {
                PowerGridManager.ClearAllTrips();
            }
            if (appliedMachines > 0 || appliedLinks > 0 || prunedLinks > 0)
            {
                PowerGridManager.RefreshAllCableVisuals();
                IndustrialRaft.Systems.DigitalStorage.DigitalStorageNetworkManager.RefreshDataCableVisuals();
                ModLog.Info(string.Format(
                    "[IndustrialRaft] Deferred restore pass applied: machines={0}, links={1}",
                    appliedMachines, appliedLinks));
            }
            PowerGridManager.RecalculatePowerGrid(0f);
        }

        internal static string EncodeEndpointToken(PowerEndpoint ep)
        {
            SavedEndpointRef r;
            if (!TryBuildEndpointRef(ep, out r))
            {
                return string.Empty;
            }
            return string.Format(CultureInfo.InvariantCulture,
                "{0},{1},{2},{3},{4},{5}",
                (int)r.Kind,
                r.BlockObjectIndex,
                r.SubIndex,
                StateCodec.FormatFloat(r.LocalPos.x),
                StateCodec.FormatFloat(r.LocalPos.y),
                StateCodec.FormatFloat(r.LocalPos.z));
        }

        internal static bool TryDecodeAndResolveEndpoint(string token, out PowerEndpoint endpoint)
        {
            endpoint = default(PowerEndpoint);
            if (string.IsNullOrEmpty(token))
            {
                return false;
            }

            string[] p = token.Split(',');
            if (p.Length < 6)
            {
                return false;
            }

            SavedEndpointRef r = new SavedEndpointRef
            {
                Kind = (PowerEndpointKind)ParseInt(p[0], 0),
                BlockObjectIndex = ParseUInt(p[1], 0u),
                SubIndex = ParseInt(p[2], 0),
                LocalPos = new Vector3(ParseFloat(p[3], 0f), ParseFloat(p[4], 0f), ParseFloat(p[5], 0f))
            };

            List<IPowerGridNode> nodes = r.Kind == PowerEndpointKind.Battery ? null : PowerGridManager.GetNodesSnapshot();
            Battery[] allBatteries = r.Kind == PowerEndpointKind.Battery ? UnityEngine.Object.FindObjectsOfType<Battery>() : null;

            return TryResolveEndpoint(r, nodes, allBatteries, out endpoint);
        }

        private static bool TryBuildMeNodeRef(IndustrialRaft.Systems.DigitalStorage.IMeNetworkNode node, out SavedMeNodeRef nodeRef)
        {
            nodeRef = default(SavedMeNodeRef);
            if (!IndustrialRaft.Systems.DigitalStorage.DigitalStorageNetworkManager.IsNodeAlive(node))
            {
                return false;
            }
            Transform t = node.MeNodeTransform;
            if (t == null)
            {
                return false;
            }
            int shipId = node.ShipId;
            nodeRef.Kind = node.MeKind;
            nodeRef.BlockObjectIndex = node.MeBlockObjectIndex;
            nodeRef.LocalPos = IndustrialRaft.Compat.ShipContextCompat.WorldToShipLocal(t, t.position);
            return true;
        }

        private static bool TryBuildMeNodeRefForShip(
            IndustrialRaft.Systems.DigitalStorage.IMeNetworkNode node,
            ushort shipId,
            Transform shipPivot,
            out SavedMeNodeRef nodeRef)
        {
            nodeRef = default(SavedMeNodeRef);
            if (!IndustrialRaft.Systems.DigitalStorage.DigitalStorageNetworkManager.IsNodeAlive(node))
            {
                return false;
            }
            if (node.ShipId != shipId)
            {
                return false;
            }
            Transform t = node.MeNodeTransform;
            if (t == null)
            {
                return false;
            }
            nodeRef.Kind = node.MeKind;
            nodeRef.BlockObjectIndex = node.MeBlockObjectIndex;
            nodeRef.LocalPos = ToShipLocalPos(shipPivot, t.position);
            return true;
        }

        private static bool TryResolveMeNode(
            SavedMeNodeRef nodeRef,
            List<IndustrialRaft.Systems.DigitalStorage.IMeNetworkNode> allNodes,
            out IndustrialRaft.Systems.DigitalStorage.IMeNetworkNode result)
        {
            result = null;
            if (allNodes == null || allNodes.Count == 0 || nodeRef.Kind == IndustrialRaft.Systems.DigitalStorage.MeNodeKind.None)
            {
                return false;
            }

            if (nodeRef.BlockObjectIndex > 0u)
            {
                for (int i = 0; i < allNodes.Count; i++)
                {
                    IndustrialRaft.Systems.DigitalStorage.IMeNetworkNode n = allNodes[i];
                    if (n != null && n.MeKind == nodeRef.Kind && n.MeBlockObjectIndex == nodeRef.BlockObjectIndex)
                    {
                        result = n;
                        return true;
                    }
                }
            }

            float bestDistSq = 0.65f * 0.65f;
            for (int i = 0; i < allNodes.Count; i++)
            {
                IndustrialRaft.Systems.DigitalStorage.IMeNetworkNode n = allNodes[i];
                if (n == null || n.MeKind != nodeRef.Kind || n.MeNodeTransform == null)
                {
                    continue;
                }
                Vector3 localPos = IndustrialRaft.Compat.ShipContextCompat.WorldToShipLocal(n.MeNodeTransform, n.MeNodeTransform.position);
                float distSq = (localPos - nodeRef.LocalPos).sqrMagnitude;
                if (distSq < bestDistSq)
                {
                    bestDistSq = distSq;
                    result = n;
                }
            }
            return result != null;
        }

        internal static string EncodeMeNodeToken(IndustrialRaft.Systems.DigitalStorage.IMeNetworkNode node)
        {
            SavedMeNodeRef r;
            if (!TryBuildMeNodeRef(node, out r))
            {
                return string.Empty;
            }
            return string.Format(CultureInfo.InvariantCulture,
                "{0},{1},{2},{3},{4}",
                (int)r.Kind,
                r.BlockObjectIndex,
                StateCodec.FormatFloat(r.LocalPos.x),
                StateCodec.FormatFloat(r.LocalPos.y),
                StateCodec.FormatFloat(r.LocalPos.z));
        }

        internal static bool TryDecodeAndResolveMeNode(string token, out IndustrialRaft.Systems.DigitalStorage.IMeNetworkNode node)
        {
            node = null;
            if (string.IsNullOrEmpty(token))
            {
                return false;
            }
            string[] p = token.Split(',');
            if (p.Length < 5)
            {
                return false;
            }
            SavedMeNodeRef r = new SavedMeNodeRef
            {
                Kind = (IndustrialRaft.Systems.DigitalStorage.MeNodeKind)ParseInt(p[0], 0),
                BlockObjectIndex = ParseUInt(p[1], 0u),
                LocalPos = new Vector3(ParseFloat(p[2], 0f), ParseFloat(p[3], 0f), ParseFloat(p[4], 0f))
            };
            List<IndustrialRaft.Systems.DigitalStorage.IMeNetworkNode> nodes =
                IndustrialRaft.Systems.DigitalStorage.DigitalStorageNetworkManager.GetMeNodesSnapshot();
            return TryResolveMeNode(r, nodes, out node);
        }

        private static string GetCurrentWorldDirectory()
        {
            if (string.IsNullOrEmpty(SaveAndLoad.WorldPath) || string.IsNullOrEmpty(SaveAndLoad.CurrentGameFileName))
            {
                return null;
            }
            string safeName = SaveAndLoad.SanitizeFileName(SaveAndLoad.CurrentGameFileName.TrimEnd());
            if (string.IsNullOrEmpty(safeName))
            {
                return null;
            }
            return Path.Combine(SaveAndLoad.WorldPath, safeName);
        }

        private static string FindLatestBackupDirectory(string worldDir)
        {
            if (string.IsNullOrEmpty(worldDir) || !Directory.Exists(worldDir))
            {
                return null;
            }
            string[] dirs = Directory.GetDirectories(worldDir);
            string latest = null;
            DateTime latestWrite = DateTime.MinValue;
            for (int i = 0; i < dirs.Length; i++)
            {
                if (dirs[i].EndsWith("-Latest", StringComparison.OrdinalIgnoreCase))
                {
                    DateTime wt = Directory.GetLastWriteTimeUtc(dirs[i]);
                    if (latest == null || wt > latestWrite)
                    {
                        latest = dirs[i];
                        latestWrite = wt;
                    }
                }
            }
            return latest;
        }

        private static string ResolveStateFileForLoad()
        {
            string worldDir = GetCurrentWorldDirectory();
            if (string.IsNullOrEmpty(worldDir))
            {
                return null;
            }

            string latestDir = FindLatestBackupDirectory(worldDir);
            if (!string.IsNullOrEmpty(latestDir))
            {
                string inLatest = Path.Combine(latestDir, StateFileName);
                if (File.Exists(inLatest))
                {
                    return inLatest;
                }
            }

            string inRoot = Path.Combine(worldDir, StateFileName);
            if (File.Exists(inRoot))
            {
                return inRoot;
            }

            return null;
        }

        private static float ParseFloat(string s, float fallback)
        {
            float v;
            return float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : fallback;
        }

        private static int ParseInt(string s, int fallback)
        {
            int v;
            return int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out v) ? v : fallback;
        }

        private static uint ParseUInt(string s, uint fallback)
        {
            uint v;
            return uint.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out v) ? v : fallback;
        }

        internal static bool TryBuildEndpointRef(PowerEndpoint ep, out SavedEndpointRef epRef)
        {
            epRef = default(SavedEndpointRef);
            if (!ep.IsValid)
            {
                return false;
            }

            epRef.Kind = ep.Kind;
            if (ep.Kind == PowerEndpointKind.Battery)
            {
                epRef.BlockObjectIndex = MachineStateRegistry.GetBlockObjectIndex(ep.Battery.transform);
                epRef.SubIndex = ep.Battery.BatteryIndex;
                epRef.LocalPos = PowerGridManager.GetRaftLocalPosition(ep.Battery.transform.position);
                return true;
            }

            Transform t = ep.Node != null ? ep.Node.PowerNodeTransform : null;
            if (t == null)
            {
                return false;
            }

            epRef.BlockObjectIndex = MachineStateRegistry.GetBlockObjectIndex(t);
            epRef.SubIndex = 0;
            epRef.LocalPos = PowerGridManager.GetRaftLocalPosition(t.position);
            return true;
        }

        private static WorldStateSnapshot DeserializeState(string content)
        {
            WorldStateSnapshot snapshot = new WorldStateSnapshot();
            if (string.IsNullOrEmpty(content))
            {
                return snapshot;
            }

            StringBuilder powerSigSb = new StringBuilder();
            StringBuilder meSigSb = new StringBuilder();
            StringBuilder techSigSb = new StringBuilder();

            string[] lines = content.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (string.IsNullOrEmpty(line) || line.StartsWith("VERSION="))
                {
                    continue;
                }

                string[] parts = line.Split('|');
                if (parts.Length < 2)
                {
                    continue;
                }

                string tag = parts[0];
                if (tag == "MACHINE" && parts.Length >= 7)
                {
                    SavedMachineState s = new SavedMachineState();
                    s.MachineTypeId = StateCodec.UnescapeToken(parts[1]);
                    s.BlockObjectIndex = ParseUInt(parts[2], 0u);
                    s.LocalPos = new Vector3(ParseFloat(parts[3], 0f), ParseFloat(parts[4], 0f), ParseFloat(parts[5], 0f));
                    s.RawKv = parts[6];
                    s.Data = StateCodec.DecodeKV(parts[6]);
                    snapshot.Machines.Add(s);
                }
                // 向下兼容 VERSION=1 存档格式
                else if (tag == "BANK" && parts.Length >= 7)
                {
                    Dictionary<string, string> d = new Dictionary<string, string>(StringComparer.Ordinal);
                    d["wh"] = parts[5];
                    d["mode"] = parts[6];
                    snapshot.Machines.Add(new SavedMachineState
                    {
                        MachineTypeId = "BANK",
                        BlockObjectIndex = ParseUInt(parts[1], 0u),
                        LocalPos = new Vector3(ParseFloat(parts[2], 0f), ParseFloat(parts[3], 0f), ParseFloat(parts[4], 0f)),
                        Data = d,
                        RawKv = StateCodec.EncodeKV(d)
                    });
                }
                else if (tag == "LAMP" && parts.Length >= 6)
                {
                    Dictionary<string, string> d = new Dictionary<string, string>(StringComparer.Ordinal);
                    d["on"] = parts[5];
                    snapshot.Machines.Add(new SavedMachineState
                    {
                        MachineTypeId = "LAMP",
                        BlockObjectIndex = ParseUInt(parts[1], 0u),
                        LocalPos = new Vector3(ParseFloat(parts[2], 0f), ParseFloat(parts[3], 0f), ParseFloat(parts[4], 0f)),
                        Data = d,
                        RawKv = StateCodec.EncodeKV(d)
                    });
                }
                else if (tag == "GEN" && parts.Length >= 7)
                {
                    Dictionary<string, string> d = new Dictionary<string, string>(StringComparer.Ordinal);
                    d["fuel"] = parts[5];
                    d["gear"] = parts[6];
                    snapshot.Machines.Add(new SavedMachineState
                    {
                        MachineTypeId = "GEN",
                        BlockObjectIndex = ParseUInt(parts[1], 0u),
                        LocalPos = new Vector3(ParseFloat(parts[2], 0f), ParseFloat(parts[3], 0f), ParseFloat(parts[4], 0f)),
                        Data = d,
                        RawKv = StateCodec.EncodeKV(d)
                    });
                }
                else if (tag == "LINK" && parts.Length >= 13)
                {
                    SavedLinkState s = new SavedLinkState();
                    s.EndpointA = new SavedEndpointRef
                    {
                        Kind = (PowerEndpointKind)ParseInt(parts[1], 0),
                        BlockObjectIndex = ParseUInt(parts[2], 0u),
                        SubIndex = ParseInt(parts[3], 0),
                        LocalPos = new Vector3(ParseFloat(parts[4], 0f), ParseFloat(parts[5], 0f), ParseFloat(parts[6], 0f))
                    };
                    s.EndpointB = new SavedEndpointRef
                    {
                        Kind = (PowerEndpointKind)ParseInt(parts[7], 0),
                        BlockObjectIndex = ParseUInt(parts[8], 0u),
                        SubIndex = ParseInt(parts[9], 0),
                        LocalPos = new Vector3(ParseFloat(parts[10], 0f), ParseFloat(parts[11], 0f), ParseFloat(parts[12], 0f))
                    };
                    if (s.EndpointA.Kind == PowerEndpointKind.Battery || s.EndpointB.Kind == PowerEndpointKind.Battery)
                    {
                        snapshot.AnyLinkOrTripUsesBattery = true;
                    }
                    snapshot.Links.Add(s);
                    powerSigSb.Append(line);
                    powerSigSb.Append('\n');
                }
                else if (tag == "MELINK" && parts.Length >= 11)
                {
                    SavedMeFiberLinkState ml = new SavedMeFiberLinkState();
                    ml.NodeA = new SavedMeNodeRef
                    {
                        Kind = (IndustrialRaft.Systems.DigitalStorage.MeNodeKind)ParseInt(parts[1], 0),
                        BlockObjectIndex = ParseUInt(parts[2], 0u),
                        LocalPos = new Vector3(ParseFloat(parts[3], 0f), ParseFloat(parts[4], 0f), ParseFloat(parts[5], 0f))
                    };
                    ml.NodeB = new SavedMeNodeRef
                    {
                        Kind = (IndustrialRaft.Systems.DigitalStorage.MeNodeKind)ParseInt(parts[6], 0),
                        BlockObjectIndex = ParseUInt(parts[7], 0u),
                        LocalPos = new Vector3(ParseFloat(parts[8], 0f), ParseFloat(parts[9], 0f), ParseFloat(parts[10], 0f))
                    };
                    snapshot.MeLinks.Add(ml);
                    meSigSb.Append(line);
                    meSigSb.Append('\n');
                }
                else if (tag == "CONVEYOR" && parts.Length >= 8)
                {
                    ConveyorAnchorSpec startSpec, endSpec;
                    if (ConveyorAnchorSpec.TryDecodeToken(parts[2], out startSpec)
                        && ConveyorAnchorSpec.TryDecodeToken(parts[3], out endSpec))
                    {
                        SavedConveyorState cs = new SavedConveyorState();
                        cs.SpanId = StateCodec.UnescapeToken(parts[1]);
                        cs.StartSpec = startSpec;
                        cs.EndSpec = endSpec;
                        cs.RouteMode = (IndustrialRaft.Systems.Logistics.ConveyorRouteMode)ParseInt(parts[4], 0);
                        cs.IsPaused = parts[5] == "1" || string.Equals(parts[5], "true", StringComparison.OrdinalIgnoreCase);
                        cs.SpeedTier = ParseInt(parts[6], 1);
                        cs.CompactItems = StateCodec.UnescapeToken(parts[7]);
                        snapshot.Conveyors.Add(cs);
                    }
                }
                else if (tag == "PLANTGENE" && parts.Length >= 3)
                {
                    uint pIdx = ParseUInt(parts[1], 0u);
                    string enc = StateCodec.UnescapeToken(parts[2]);
                    if (pIdx > 0u && !string.IsNullOrEmpty(enc))
                    {
                        SavedPlantGeneState pg = new SavedPlantGeneState();
                        pg.PlantObjectIndex = pIdx;
                        pg.Encoded = enc;
                        snapshot.PlantGenes.Add(pg);
                    }
                }
                else if (tag == "TECH_INIT")
                {
                    snapshot.HasTechSection = true;
                }
                else if (tag == "TECH" && parts.Length >= 2)
                {
                    snapshot.HasTechSection = true;
                    string tid = StateCodec.UnescapeToken(parts[1]);
                    if (!string.IsNullOrEmpty(tid))
                    {
                        snapshot.UnlockedTechs.Add(tid);
                        techSigSb.Append(line);
                        techSigSb.Append('\n');
                    }
                }
                else if (tag == "TRIP_INIT")
                {
                    snapshot.HasTripSection = true;
                }
                else if (tag == "TRIP" && parts.Length >= 7)
                {
                    snapshot.HasTripSection = true;
                    SavedEndpointRef tripRef = new SavedEndpointRef
                    {
                        Kind = (PowerEndpointKind)ParseInt(parts[1], 0),
                        BlockObjectIndex = ParseUInt(parts[2], 0u),
                        SubIndex = ParseInt(parts[3], 0),
                        LocalPos = new Vector3(ParseFloat(parts[4], 0f), ParseFloat(parts[5], 0f), ParseFloat(parts[6], 0f))
                    };
                    if (tripRef.Kind == PowerEndpointKind.Battery)
                    {
                        snapshot.AnyLinkOrTripUsesBattery = true;
                    }
                    snapshot.TrippedEndpoints.Add(tripRef);
                    powerSigSb.Append(line);
                    powerSigSb.Append('\n');
                }
            }

            powerSigSb.Append(snapshot.HasTripSection ? "T1" : "T0");
            snapshot.PowerTopologySignature = powerSigSb.ToString();
            snapshot.MeLinkSignature = meSigSb.ToString();
            snapshot.TechSignature = (snapshot.HasTechSection ? "T1\n" : "T0\n") + techSigSb.ToString();

            return snapshot;
        }

        private static void ApplySnapshot(
            WorldStateSnapshot snapshot,
            bool syncLinksExact,
            out int appliedMachines,
            out int appliedLinks,
            out int prunedLinks,
            out List<PowerEndpoint> resolvedTrips,
            out bool powerTopologyChanged,
            out bool meLinksChanged)
        {
            appliedMachines = 0;
            appliedLinks = 0;
            prunedLinks = 0;
            resolvedTrips = new List<PowerEndpoint>();
            powerTopologyChanged = true;
            meLinksChanged = true;

            for (int i = snapshot.Machines.Count - 1; i >= 0; i--)
            {
                SavedMachineState s = snapshot.Machines[i];
                IStatefulMachine matched = MachineStateRegistry.FindMachine(s.MachineTypeId, s.BlockObjectIndex, s.LocalPos);
                if (matched != null)
                {
                    if (syncLinksExact)
                    {
                        string prevKv;
                        if (_lastAppliedMachineKv.TryGetValue(matched, out prevKv)
                            && string.Equals(prevKv, s.RawKv, StringComparison.Ordinal))
                        {
                            snapshot.Machines.RemoveAt(i);
                            continue;
                        }
                    }
                    matched.ApplyState(s.Data);
                    _lastAppliedMachineKv[matched] = s.RawKv ?? string.Empty;
                    snapshot.Machines.RemoveAt(i);
                    appliedMachines++;
                }
            }

            bool canSkipPowerTopology = syncLinksExact
                && !HasPendingRestore
                && _lastAppliedPowerTopologyVersion == PowerGridManager.TopologyVersion
                && string.Equals(_lastAppliedPowerTopologySig, snapshot.PowerTopologySignature, StringComparison.Ordinal);

            if (canSkipPowerTopology)
            {
                snapshot.Links.Clear();
                snapshot.TrippedEndpoints.Clear();
                powerTopologyChanged = false;
            }
            else
            {
                bool needEndpointResolve = snapshot.Links.Count > 0 || snapshot.TrippedEndpoints.Count > 0;
                List<IPowerGridNode> nodes = needEndpointResolve ? PowerGridManager.GetNodesSnapshot() : null;
                Battery[] allBatteries = (needEndpointResolve && snapshot.AnyLinkOrTripUsesBattery)
                    ? UnityEngine.Object.FindObjectsOfType<Battery>()
                    : null;

                List<KeyValuePair<PowerEndpoint, PowerEndpoint>> resolvedPairs = syncLinksExact
                    ? new List<KeyValuePair<PowerEndpoint, PowerEndpoint>>(snapshot.Links.Count)
                    : null;

                for (int i = snapshot.Links.Count - 1; i >= 0; i--)
                {
                    SavedLinkState s = snapshot.Links[i];
                    PowerEndpoint epA, epB;
                    if (TryResolveEndpoint(s.EndpointA, nodes, allBatteries, out epA)
                        && TryResolveEndpoint(s.EndpointB, nodes, allBatteries, out epB))
                    {
                        if (resolvedPairs != null)
                        {
                            resolvedPairs.Add(new KeyValuePair<PowerEndpoint, PowerEndpoint>(epA, epB));
                        }
                        if (PowerGridManager.RestoreLink(epA, epB))
                        {
                            appliedLinks++;
                        }
                        snapshot.Links.RemoveAt(i);
                    }
                }

                if (syncLinksExact && snapshot.Links.Count == 0)
                {
                    prunedLinks = PowerGridManager.PruneLinksNotIn(resolvedPairs);
                }

                for (int i = snapshot.TrippedEndpoints.Count - 1; i >= 0; i--)
                {
                    PowerEndpoint trippedEp;
                    if (TryResolveEndpoint(snapshot.TrippedEndpoints[i], nodes, allBatteries, out trippedEp))
                    {
                        resolvedTrips.Add(trippedEp);
                        snapshot.TrippedEndpoints.RemoveAt(i);
                    }
                }

                if (syncLinksExact && snapshot.Links.Count == 0 && snapshot.TrippedEndpoints.Count == 0)
                {
                    _lastAppliedPowerTopologySig = snapshot.PowerTopologySignature;
                }
            }

            bool canSkipMeLinks = syncLinksExact
                && !HasPendingRestore
                && _lastAppliedPowerTopologyVersion == PowerGridManager.TopologyVersion
                && string.Equals(_lastAppliedMeLinkSig, snapshot.MeLinkSignature, StringComparison.Ordinal);

            if (canSkipMeLinks)
            {
                snapshot.MeLinks.Clear();
                meLinksChanged = false;
            }
            else if (snapshot.MeLinks.Count > 0 || syncLinksExact)
            {
                List<IndustrialRaft.Systems.DigitalStorage.IMeNetworkNode> meNodes =
                    IndustrialRaft.Systems.DigitalStorage.DigitalStorageNetworkManager.GetMeNodesSnapshot();
                List<KeyValuePair<IndustrialRaft.Systems.DigitalStorage.IMeNetworkNode, IndustrialRaft.Systems.DigitalStorage.IMeNetworkNode>> resolvedMePairs =
                    syncLinksExact
                        ? new List<KeyValuePair<IndustrialRaft.Systems.DigitalStorage.IMeNetworkNode, IndustrialRaft.Systems.DigitalStorage.IMeNetworkNode>>(snapshot.MeLinks.Count)
                        : null;

                for (int i = snapshot.MeLinks.Count - 1; i >= 0; i--)
                {
                    SavedMeFiberLinkState ml = snapshot.MeLinks[i];
                    IndustrialRaft.Systems.DigitalStorage.IMeNetworkNode nA, nB;
                    if (TryResolveMeNode(ml.NodeA, meNodes, out nA)
                        && TryResolveMeNode(ml.NodeB, meNodes, out nB))
                    {
                        if (resolvedMePairs != null)
                        {
                            resolvedMePairs.Add(new KeyValuePair<IndustrialRaft.Systems.DigitalStorage.IMeNetworkNode, IndustrialRaft.Systems.DigitalStorage.IMeNetworkNode>(nA, nB));
                        }
                        IndustrialRaft.Systems.DigitalStorage.DigitalStorageNetworkManager.RestoreFiberLink(nA, nB);
                        appliedLinks++;
                        snapshot.MeLinks.RemoveAt(i);
                    }
                }

                if (syncLinksExact && snapshot.MeLinks.Count == 0)
                {
                    prunedLinks += IndustrialRaft.Systems.DigitalStorage.DigitalStorageNetworkManager.PruneFiberLinksNotIn(resolvedMePairs);
                    _lastAppliedMeLinkSig = snapshot.MeLinkSignature;
                }
            }
            else
            {
                meLinksChanged = false;
            }

            if (snapshot.Conveyors.Count > 0 || syncLinksExact)
            {
                HashSet<string> validSpanIds = syncLinksExact ? new HashSet<string>(StringComparer.Ordinal) : null;
                for (int i = snapshot.Conveyors.Count - 1; i >= 0; i--)
                {
                    SavedConveyorState cs = snapshot.Conveyors[i];
                    if (validSpanIds != null) validSpanIds.Add(cs.SpanId);

                    ConveyorBeltSpan span = IndustrialRaft.Systems.Logistics.ConveyorNetworkManager.FindSpanById(cs.SpanId);
                    if (span == null)
                    {
                        string unusedMsg;
                        if (IndustrialRaft.Systems.Logistics.ConveyorNetworkManager.TryCreateSpan(
                            cs.SpanId, cs.StartSpec, cs.EndSpec, cs.RouteMode, out span, out unusedMsg, false))
                        {
                            appliedLinks++;
                        }
                    }
                    if (span != null)
                    {
                        span.SetControlState(cs.IsPaused, cs.SpeedTier, cs.CompactItems);
                        snapshot.Conveyors.RemoveAt(i);
                    }
                }
                if (syncLinksExact && snapshot.Conveyors.Count == 0)
                {
                    IndustrialRaft.Systems.Logistics.ConveyorNetworkManager.PruneSpansNotIn(validSpanIds);
                }
            }

            if (snapshot.PlantGenes.Count > 0)
            {
                for (int i = 0; i < snapshot.PlantGenes.Count; i++)
                {
                    SavedPlantGeneState pg = snapshot.PlantGenes[i];
                    IndustrialRaft.Systems.Genetics.TransgenicPlantRegistry.RegisterPlant(pg.PlantObjectIndex, pg.Encoded, null);
                }
                snapshot.PlantGenes.Clear();
                IndustrialRaft.Systems.Genetics.TransgenicPlantRegistry.RebindLoadedPlants();
            }

            if (snapshot.HasTechSection || snapshot.UnlockedTechs.Count > 0)
            {
                if (syncLinksExact && string.Equals(_lastAppliedTechSig, snapshot.TechSignature, StringComparison.Ordinal))
                {
                    snapshot.UnlockedTechs.Clear();
                    snapshot.HasTechSection = false;
                }
                else
                {
                    IndustrialRaft.Systems.TechTree.TechTreeRuntime.ApplyUnlockedFromSnapshot(snapshot.UnlockedTechs);
                    _lastAppliedTechSig = snapshot.TechSignature;
                    snapshot.UnlockedTechs.Clear();
                    snapshot.HasTechSection = false;
                }
            }
        }

        private static IPowerGridNode MatchNode(List<IPowerGridNode> candidates, PowerEndpointKind kind, uint targetObjIdx, Vector3 targetLocalPos)
        {
            if (candidates == null || candidates.Count == 0)
            {
                return null;
            }

            if (targetObjIdx > 0u)
            {
                for (int i = 0; i < candidates.Count; i++)
                {
                    IPowerGridNode c = candidates[i];
                    if (!PowerEndpoint.IsNodeAlive(c) || c.PowerKind != kind)
                    {
                        continue;
                    }
                    Transform t = c.PowerNodeTransform;
                    if (t != null && MachineStateRegistry.GetBlockObjectIndex(t) == targetObjIdx)
                    {
                        return c;
                    }
                }
            }

            IPowerGridNode best = null;
            float bestDistSq = MachineStateRegistry.FallbackPositionTolerance * MachineStateRegistry.FallbackPositionTolerance;
            for (int i = 0; i < candidates.Count; i++)
            {
                IPowerGridNode c = candidates[i];
                if (!PowerEndpoint.IsNodeAlive(c) || c.PowerKind != kind)
                {
                    continue;
                }
                Transform t = c.PowerNodeTransform;
                if (t == null) continue;
                Vector3 localPos = PowerGridManager.GetRaftLocalPosition(t.position);
                float dSq = (localPos - targetLocalPos).sqrMagnitude;
                if (dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    best = c;
                }
            }
            return best;
        }

        private static Battery MatchBattery(Battery[] allBatteries, uint targetObjIdx, int targetBatteryIndex, Vector3 targetLocalPos)
        {
            if (allBatteries == null || allBatteries.Length == 0)
            {
                return null;
            }

            if (targetObjIdx > 0u)
            {
                for (int i = 0; i < allBatteries.Length; i++)
                {
                    Battery bat = allBatteries[i];
                    if (bat != null && bat.BatteryIndex == targetBatteryIndex && MachineStateRegistry.GetBlockObjectIndex(bat.transform) == targetObjIdx)
                    {
                        return bat;
                    }
                }
            }

            Battery bestSameIdx = null;
            float bestSameIdxSq = MachineStateRegistry.FallbackPositionTolerance * MachineStateRegistry.FallbackPositionTolerance;
            Battery bestAny = null;
            float bestAnySq = MachineStateRegistry.FallbackPositionTolerance * MachineStateRegistry.FallbackPositionTolerance;

            for (int i = 0; i < allBatteries.Length; i++)
            {
                Battery bat = allBatteries[i];
                if (bat == null) continue;
                Vector3 localPos = PowerGridManager.GetRaftLocalPosition(bat.transform.position);
                float dSq = (localPos - targetLocalPos).sqrMagnitude;
                if (bat.BatteryIndex == targetBatteryIndex && dSq < bestSameIdxSq)
                {
                    bestSameIdxSq = dSq;
                    bestSameIdx = bat;
                }
                if (dSq < bestAnySq)
                {
                    bestAnySq = dSq;
                    bestAny = bat;
                }
            }

            return bestSameIdx != null ? bestSameIdx : bestAny;
        }

        private static bool TryResolveEndpoint(
            SavedEndpointRef epRef,
            List<IPowerGridNode> nodes,
            Battery[] allBatteries,
            out PowerEndpoint endpoint)
        {
            endpoint = default(PowerEndpoint);
            if (epRef.Kind == PowerEndpointKind.None)
            {
                return false;
            }

            if (epRef.Kind == PowerEndpointKind.Battery)
            {
                Battery bat = MatchBattery(allBatteries, epRef.BlockObjectIndex, epRef.SubIndex, epRef.LocalPos);
                if (bat != null)
                {
                    endpoint = PowerEndpoint.FromBattery(bat);
                    return true;
                }
                return false;
            }

            IPowerGridNode node = MatchNode(nodes, epRef.Kind, epRef.BlockObjectIndex, epRef.LocalPos);
            if (node != null)
            {
                endpoint = PowerEndpoint.FromNode(node);
                return true;
            }
            return false;
        }
    }
}
