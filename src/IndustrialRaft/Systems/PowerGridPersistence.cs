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
    /// 2. 自动序列化所有末端电缆连接头（PowerWireLink，支持原版多槽 Battery 端点）；
    /// 3. 同一份快照格式同时用于本地世界存档（IndustrialRaftState.txt）与房主→客机联机全量同步。
    /// 一坨狗屎-usr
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
            public List<SavedConveyorState> Conveyors = new List<SavedConveyorState>();
            public List<SavedPlantGeneState> PlantGenes = new List<SavedPlantGeneState>();
            public List<string> UnlockedTechs = new List<string>();
            public bool HasTechSection;
            public List<SavedEndpointRef> TrippedEndpoints = new List<SavedEndpointRef>();
            public bool HasTripSection;

            public bool IsEmpty
            {
                get { return Machines.Count == 0 && Links.Count == 0 && Conveyors.Count == 0 && PlantGenes.Count == 0 && TrippedEndpoints.Count == 0; }
            }
        }

        private static WorldStateSnapshot _pendingSnapshot;
        private static bool _pendingSyncLinksExact;
        private static float _pendingRetryTimer;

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

                if (IndustrialRaftPlugin.Log != null && written > 0)
                {
                    IndustrialRaftPlugin.Log.LogInfo(string.Format(
                        "[IndustrialRaft] Saved world state to {0}", targetPaths[0]));
                }
            }
            catch (Exception ex)
            {
                if (IndustrialRaftPlugin.Log != null)
                {
                    IndustrialRaftPlugin.Log.LogWarning("[IndustrialRaft] Failed to save world state: " + ex);
                }
            }
        }

        public static void RestoreCurrentWorldState()
        {
            ClearPendingRestore();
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

                if (IndustrialRaftPlugin.Log != null)
                {
                    IndustrialRaftPlugin.Log.LogInfo(string.Format(
                        "[IndustrialRaft] Restored world state from {0}: machines={1}, links={2} (pending retry: {3})",
                        Path.GetFileName(statePath),
                        appliedMachines,
                        appliedLinks,
                        hasPending ? "yes" : "no"));
                }
            }
            catch (Exception ex)
            {
                if (IndustrialRaftPlugin.Log != null)
                {
                    IndustrialRaftPlugin.Log.LogWarning("[IndustrialRaft] Failed to restore world state: " + ex);
                }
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
            ApplySnapshot(snapshot, syncLinksExact, out appliedMachines, out appliedLinks, out prunedLinks, out resolvedTrips);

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

            if (snapshot.HasTripSection)
            {
                PowerGridManager.ReplaceTrippedEndpoints(resolvedTrips);
            }
            else
            {
                PowerGridManager.ClearAllTrips();
            }
            PowerGridManager.RefreshAllCableVisuals();
            PowerGridManager.RecalculatePowerGrid(0f);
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
            ApplySnapshot(snapshot, syncExact, out appliedMachines, out appliedLinks, out prunedLinks, out resolvedTrips);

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
                if (IndustrialRaftPlugin.Log != null)
                {
                    IndustrialRaftPlugin.Log.LogInfo(string.Format(
                        "[IndustrialRaft] Deferred restore pass applied: machines={0}, links={1}",
                        appliedMachines, appliedLinks));
                }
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

            List<DeckCableNode> cables = PowerGridManager.GetCableNodesSnapshot();
            List<PrototypeGeneratorAnimator> gens = PowerGridManager.GetGeneratorsSnapshot();
            List<WindTurbineNode> windTurbines = PowerGridManager.GetWindTurbinesSnapshot();
            List<SolarPanelNode> solarPanels = PowerGridManager.GetSolarPanelsSnapshot();
            List<BiofuelTurbineNode> biofuelTurbines = PowerGridManager.GetBiofuelTurbinesSnapshot();
            List<BatteryBankNode> banks = PowerGridManager.GetBatteryBanksSnapshot();
            List<CapacitorBankNode> caps = PowerGridManager.GetCapacitorBanksSnapshot();
            List<IndustrialLampNode> lamps = PowerGridManager.GetIndustrialLampsSnapshot();
            List<ElectricEngineNode> engines = PowerGridManager.GetElectricEnginesSnapshot();
            List<ToolChargingStationNode> stations = PowerGridManager.GetToolChargingStationsSnapshot();
            List<IndustrialProcessorNode> processors = PowerGridManager.GetProcessorsSnapshot();
            List<PhasedArrayRadarNode> radars = PowerGridManager.GetPhasedArrayRadarsSnapshot();
            List<CationCannonNode> cannons = PowerGridManager.GetCationCannonsSnapshot();
            List<RadarTerminalNode> terminals = PowerGridManager.GetRadarTerminalsSnapshot();
            List<SmallSprinklerNode> sprinklers = PowerGridManager.GetSmallSprinklersSnapshot();
            List<InductionCookerNode> cookers = PowerGridManager.GetInductionCookersSnapshot();
            List<EjectionSeatNode> ejectionSeats = PowerGridManager.GetEjectionSeatsSnapshot();
            List<GeneEditorNode> geneEditors = PowerGridManager.GetGeneEditorsSnapshot();
            List<SupercomputerNode> supercomputers = PowerGridManager.GetSupercomputersSnapshot();
            List<IndustrialDesalinatorNode> desalinators = PowerGridManager.GetIndustrialDesalinatorsSnapshot();
            Battery[] allBatteries = r.Kind == PowerEndpointKind.Battery ? UnityEngine.Object.FindObjectsOfType<Battery>() : null;

            return TryResolveEndpoint(r, cables, gens, windTurbines, solarPanels, biofuelTurbines, banks, caps, lamps, engines, stations, processors, radars, cannons, terminals, sprinklers, cookers, ejectionSeats, geneEditors, supercomputers, desalinators, allBatteries, out endpoint);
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
            switch (ep.Kind)
            {//一坨狗屎，要是有一百个物品是不是要一百个case
                case PowerEndpointKind.Battery:
                    epRef.BlockObjectIndex = MachineStateRegistry.GetBlockObjectIndex(ep.Battery.transform);
                    epRef.SubIndex = ep.Battery.BatteryIndex;
                    epRef.LocalPos = PowerGridManager.GetRaftLocalPosition(ep.Battery.transform.position);
                    return true;
                case PowerEndpointKind.PrototypeGenerator:
                    epRef.BlockObjectIndex = MachineStateRegistry.GetBlockObjectIndex(ep.Generator.transform);
                    epRef.SubIndex = 0;
                    epRef.LocalPos = PowerGridManager.GetRaftLocalPosition(ep.Generator.transform.position);
                    return true;
                case PowerEndpointKind.DeckCable:
                    epRef.BlockObjectIndex = MachineStateRegistry.GetBlockObjectIndex(ep.CableNode.transform);
                    epRef.SubIndex = 0;
                    epRef.LocalPos = PowerGridManager.GetRaftLocalPosition(ep.CableNode.transform.position);
                    return true;
                case PowerEndpointKind.BatteryBank:
                    epRef.BlockObjectIndex = MachineStateRegistry.GetBlockObjectIndex(ep.BatteryBank.transform);
                    epRef.SubIndex = 0;
                    epRef.LocalPos = PowerGridManager.GetRaftLocalPosition(ep.BatteryBank.transform.position);
                    return true;
                case PowerEndpointKind.CapacitorBank:
                    epRef.BlockObjectIndex = MachineStateRegistry.GetBlockObjectIndex(ep.CapacitorBank.transform);
                    epRef.SubIndex = 0;
                    epRef.LocalPos = PowerGridManager.GetRaftLocalPosition(ep.CapacitorBank.transform.position);
                    return true;
                case PowerEndpointKind.IndustrialLamp:
                    epRef.BlockObjectIndex = MachineStateRegistry.GetBlockObjectIndex(ep.IndustrialLamp.transform);
                    epRef.SubIndex = 0;
                    epRef.LocalPos = PowerGridManager.GetRaftLocalPosition(ep.IndustrialLamp.transform.position);
                    return true;
                case PowerEndpointKind.ElectricEngine:
                    epRef.BlockObjectIndex = MachineStateRegistry.GetBlockObjectIndex(ep.ElectricEngine.transform);
                    epRef.SubIndex = 0;
                    epRef.LocalPos = PowerGridManager.GetRaftLocalPosition(ep.ElectricEngine.transform.position);
                    return true;
                case PowerEndpointKind.ToolChargingStation:
                    epRef.BlockObjectIndex = MachineStateRegistry.GetBlockObjectIndex(ep.ToolChargingStation.transform);
                    epRef.SubIndex = 0;
                    epRef.LocalPos = PowerGridManager.GetRaftLocalPosition(ep.ToolChargingStation.transform.position);
                    return true;
                case PowerEndpointKind.Processor:
                    epRef.BlockObjectIndex = MachineStateRegistry.GetBlockObjectIndex(ep.Processor.transform);
                    epRef.SubIndex = 0;
                    epRef.LocalPos = PowerGridManager.GetRaftLocalPosition(ep.Processor.transform.position);
                    return true;
                case PowerEndpointKind.PhasedArrayRadar:
                    epRef.BlockObjectIndex = MachineStateRegistry.GetBlockObjectIndex(ep.PhasedArrayRadar.transform);
                    epRef.SubIndex = 0;
                    epRef.LocalPos = PowerGridManager.GetRaftLocalPosition(ep.PhasedArrayRadar.transform.position);
                    return true;
                case PowerEndpointKind.CationCannon:
                    epRef.BlockObjectIndex = MachineStateRegistry.GetBlockObjectIndex(ep.CationCannon.transform);
                    epRef.SubIndex = 0;
                    epRef.LocalPos = PowerGridManager.GetRaftLocalPosition(ep.CationCannon.transform.position);
                    return true;
                case PowerEndpointKind.RadarTerminal:
                    epRef.BlockObjectIndex = MachineStateRegistry.GetBlockObjectIndex(ep.RadarTerminal.transform);
                    epRef.SubIndex = 0;
                    epRef.LocalPos = PowerGridManager.GetRaftLocalPosition(ep.RadarTerminal.transform.position);
                    return true;
                case PowerEndpointKind.SmallSprinkler:
                    epRef.BlockObjectIndex = MachineStateRegistry.GetBlockObjectIndex(ep.SmallSprinkler.transform);
                    epRef.SubIndex = 0;
                    epRef.LocalPos = PowerGridManager.GetRaftLocalPosition(ep.SmallSprinkler.transform.position);
                    return true;
                case PowerEndpointKind.InductionCooker:
                    epRef.BlockObjectIndex = MachineStateRegistry.GetBlockObjectIndex(ep.InductionCooker.transform);
                    epRef.SubIndex = 0;
                    epRef.LocalPos = PowerGridManager.GetRaftLocalPosition(ep.InductionCooker.transform.position);
                    return true;
                case PowerEndpointKind.EjectionSeat:
                    epRef.BlockObjectIndex = MachineStateRegistry.GetBlockObjectIndex(ep.EjectionSeat.transform);
                    epRef.SubIndex = 0;
                    epRef.LocalPos = PowerGridManager.GetRaftLocalPosition(ep.EjectionSeat.transform.position);
                    return true;
                case PowerEndpointKind.GeneEditor:
                    epRef.BlockObjectIndex = MachineStateRegistry.GetBlockObjectIndex(ep.GeneEditor.transform);
                    epRef.SubIndex = 0;
                    epRef.LocalPos = PowerGridManager.GetRaftLocalPosition(ep.GeneEditor.transform.position);
                    return true;
                case PowerEndpointKind.Supercomputer:
                    epRef.BlockObjectIndex = MachineStateRegistry.GetBlockObjectIndex(ep.Supercomputer.transform);
                    epRef.SubIndex = 0;
                    epRef.LocalPos = PowerGridManager.GetRaftLocalPosition(ep.Supercomputer.transform.position);
                    return true;
                case PowerEndpointKind.IndustrialDesalinator:
                    epRef.BlockObjectIndex = MachineStateRegistry.GetBlockObjectIndex(ep.IndustrialDesalinator.transform);
                    epRef.SubIndex = 0;
                    epRef.LocalPos = PowerGridManager.GetRaftLocalPosition(ep.IndustrialDesalinator.transform.position);
                    return true;
                case PowerEndpointKind.IndustrialWindTurbine:
                    epRef.BlockObjectIndex = MachineStateRegistry.GetBlockObjectIndex(ep.WindTurbine.transform);
                    epRef.SubIndex = 0;
                    epRef.LocalPos = PowerGridManager.GetRaftLocalPosition(ep.WindTurbine.transform.position);
                    return true;
                case PowerEndpointKind.SolarPanel:
                    epRef.BlockObjectIndex = MachineStateRegistry.GetBlockObjectIndex(ep.SolarPanel.transform);
                    epRef.SubIndex = 0;
                    epRef.LocalPos = PowerGridManager.GetRaftLocalPosition(ep.SolarPanel.transform.position);
                    return true;
                case PowerEndpointKind.BiofuelTurbine:
                    epRef.BlockObjectIndex = MachineStateRegistry.GetBlockObjectIndex(ep.BiofuelTurbine.transform);
                    epRef.SubIndex = 0;
                    epRef.LocalPos = PowerGridManager.GetRaftLocalPosition(ep.BiofuelTurbine.transform.position);
                    return true;
                default:
                    return false;
            }
        }

        private static WorldStateSnapshot DeserializeState(string content)
        {
            WorldStateSnapshot snapshot = new WorldStateSnapshot();
            if (string.IsNullOrEmpty(content))
            {
                return snapshot;
            }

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
                        MachineTypeId = BatteryBankNode.TypeId,
                        BlockObjectIndex = ParseUInt(parts[1], 0u),
                        LocalPos = new Vector3(ParseFloat(parts[2], 0f), ParseFloat(parts[3], 0f), ParseFloat(parts[4], 0f)),
                        Data = d
                    });
                }
                else if (tag == "LAMP" && parts.Length >= 6)
                {
                    Dictionary<string, string> d = new Dictionary<string, string>(StringComparer.Ordinal);
                    d["on"] = parts[5];
                    snapshot.Machines.Add(new SavedMachineState
                    {
                        MachineTypeId = IndustrialLampNode.TypeId,
                        BlockObjectIndex = ParseUInt(parts[1], 0u),
                        LocalPos = new Vector3(ParseFloat(parts[2], 0f), ParseFloat(parts[3], 0f), ParseFloat(parts[4], 0f)),
                        Data = d
                    });
                }
                else if (tag == "GEN" && parts.Length >= 7)
                {
                    Dictionary<string, string> d = new Dictionary<string, string>(StringComparer.Ordinal);
                    d["fuel"] = parts[5];
                    d["gear"] = parts[6];
                    snapshot.Machines.Add(new SavedMachineState
                    {
                        MachineTypeId = PrototypeGeneratorAnimator.TypeId,
                        BlockObjectIndex = ParseUInt(parts[1], 0u),
                        LocalPos = new Vector3(ParseFloat(parts[2], 0f), ParseFloat(parts[3], 0f), ParseFloat(parts[4], 0f)),
                        Data = d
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
                    snapshot.Links.Add(s);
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
                    snapshot.TrippedEndpoints.Add(tripRef);
                }
            }

            return snapshot;
        }

        private static void ApplySnapshot(
            WorldStateSnapshot snapshot,
            bool syncLinksExact,
            out int appliedMachines,
            out int appliedLinks,
            out int prunedLinks,
            out List<PowerEndpoint> resolvedTrips)
        {
            appliedMachines = 0;
            appliedLinks = 0;
            prunedLinks = 0;
            resolvedTrips = new List<PowerEndpoint>();

            for (int i = snapshot.Machines.Count - 1; i >= 0; i--)
            {
                SavedMachineState s = snapshot.Machines[i];
                IStatefulMachine matched = MachineStateRegistry.FindMachine(s.MachineTypeId, s.BlockObjectIndex, s.LocalPos);
                if (matched != null)
                {
                    matched.ApplyState(s.Data);
                    snapshot.Machines.RemoveAt(i);
                    appliedMachines++;
                }
            }

            List<DeckCableNode> cables = PowerGridManager.GetCableNodesSnapshot();
            List<PrototypeGeneratorAnimator> gens = PowerGridManager.GetGeneratorsSnapshot();
            List<WindTurbineNode> windTurbines = PowerGridManager.GetWindTurbinesSnapshot();
            List<SolarPanelNode> solarPanels = PowerGridManager.GetSolarPanelsSnapshot();
            List<BiofuelTurbineNode> biofuelTurbines = PowerGridManager.GetBiofuelTurbinesSnapshot();
            List<BatteryBankNode> banks = PowerGridManager.GetBatteryBanksSnapshot();
            List<CapacitorBankNode> caps = PowerGridManager.GetCapacitorBanksSnapshot();
            List<IndustrialLampNode> lamps = PowerGridManager.GetIndustrialLampsSnapshot();
            List<ElectricEngineNode> engines = PowerGridManager.GetElectricEnginesSnapshot();
            List<ToolChargingStationNode> stations = PowerGridManager.GetToolChargingStationsSnapshot();
            List<IndustrialProcessorNode> processors = PowerGridManager.GetProcessorsSnapshot();
            List<PhasedArrayRadarNode> radars = PowerGridManager.GetPhasedArrayRadarsSnapshot();
            List<CationCannonNode> cannons = PowerGridManager.GetCationCannonsSnapshot();
            List<RadarTerminalNode> terminals = PowerGridManager.GetRadarTerminalsSnapshot();
            List<SmallSprinklerNode> sprinklers = PowerGridManager.GetSmallSprinklersSnapshot();
            List<InductionCookerNode> cookers = PowerGridManager.GetInductionCookersSnapshot();
            List<EjectionSeatNode> ejectionSeats = PowerGridManager.GetEjectionSeatsSnapshot();
            List<GeneEditorNode> geneEditors = PowerGridManager.GetGeneEditorsSnapshot();
            List<SupercomputerNode> supercomputers = PowerGridManager.GetSupercomputersSnapshot();
            List<IndustrialDesalinatorNode> desalinators = PowerGridManager.GetIndustrialDesalinatorsSnapshot();
            Battery[] allBatteries = (snapshot.Links.Count > 0 || snapshot.TrippedEndpoints.Count > 0)
                ? UnityEngine.Object.FindObjectsOfType<Battery>()
                : null;

            List<KeyValuePair<PowerEndpoint, PowerEndpoint>> resolvedPairs = syncLinksExact
                ? new List<KeyValuePair<PowerEndpoint, PowerEndpoint>>(snapshot.Links.Count)
                : null;

            for (int i = snapshot.Links.Count - 1; i >= 0; i--)
            {
                SavedLinkState s = snapshot.Links[i];
                PowerEndpoint epA, epB;
                if (TryResolveEndpoint(s.EndpointA, cables, gens, windTurbines, solarPanels, biofuelTurbines, banks, caps, lamps, engines, stations, processors, radars, cannons, terminals, sprinklers, cookers, ejectionSeats, geneEditors, supercomputers, desalinators, allBatteries, out epA)
                    && TryResolveEndpoint(s.EndpointB, cables, gens, windTurbines, solarPanels, biofuelTurbines, banks, caps, lamps, engines, stations, processors, radars, cannons, terminals, sprinklers, cookers, ejectionSeats, geneEditors, supercomputers, desalinators, allBatteries, out epB))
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
                if (TryResolveEndpoint(snapshot.TrippedEndpoints[i], cables, gens, windTurbines, solarPanels, biofuelTurbines, banks, caps, lamps, engines, stations, processors, radars, cannons, terminals, sprinklers, cookers, ejectionSeats, geneEditors, supercomputers, desalinators, allBatteries, out trippedEp))
                {
                    resolvedTrips.Add(trippedEp);
                    snapshot.TrippedEndpoints.RemoveAt(i);
                }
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
                            cs.SpanId, cs.StartSpec, cs.EndSpec, cs.RouteMode, out span, out unusedMsg))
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
                IndustrialRaft.Systems.TechTree.TechTreeRuntime.ApplyUnlockedFromSnapshot(snapshot.UnlockedTechs);
                snapshot.UnlockedTechs.Clear();
                snapshot.HasTechSection = false;
            }
        }

        private static T MatchComponent<T>(List<T> candidates, uint targetObjIdx, Vector3 targetLocalPos) where T : Component
        {
            if (candidates == null || candidates.Count == 0)
            {
                return null;
            }

            if (targetObjIdx > 0u)
            {
                for (int i = 0; i < candidates.Count; i++)
                {
                    T c = candidates[i];
                    if (c != null && MachineStateRegistry.GetBlockObjectIndex(c.transform) == targetObjIdx)
                    {
                        return c;
                    }
                }
            }

            T best = null;
            float bestDistSq = MachineStateRegistry.FallbackPositionTolerance * MachineStateRegistry.FallbackPositionTolerance;
            for (int i = 0; i < candidates.Count; i++)
            {
                T c = candidates[i];
                if (c == null) continue;
                Vector3 localPos = PowerGridManager.GetRaftLocalPosition(c.transform.position);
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
            List<DeckCableNode> cables,
            List<PrototypeGeneratorAnimator> gens,
            List<WindTurbineNode> windTurbines,
            List<SolarPanelNode> solarPanels,
            List<BiofuelTurbineNode> biofuelTurbines,
            List<BatteryBankNode> banks,
            List<CapacitorBankNode> caps,
            List<IndustrialLampNode> lamps,
            List<ElectricEngineNode> engines,
            List<ToolChargingStationNode> stations,
            List<IndustrialProcessorNode> processors,
            List<PhasedArrayRadarNode> radars,
            List<CationCannonNode> cannons,
            List<RadarTerminalNode> terminals,
            List<SmallSprinklerNode> sprinklers,
            List<InductionCookerNode> cookers,
            List<EjectionSeatNode> ejectionSeats,
            List<GeneEditorNode> geneEditors,
            List<SupercomputerNode> supercomputers,
            List<IndustrialDesalinatorNode> desalinators,
            Battery[] allBatteries,
            out PowerEndpoint endpoint)
        {
            endpoint = default(PowerEndpoint);
            switch (epRef.Kind)
            {
                case PowerEndpointKind.DeckCable:
                    DeckCableNode cable = MatchComponent(cables, epRef.BlockObjectIndex, epRef.LocalPos);
                    if (cable != null)
                    {
                        endpoint = PowerEndpoint.FromCableNode(cable);
                        return true;
                    }
                    return false;

                case PowerEndpointKind.PrototypeGenerator:
                    PrototypeGeneratorAnimator gen = MatchComponent(gens, epRef.BlockObjectIndex, epRef.LocalPos);
                    if (gen != null)
                    {
                        endpoint = PowerEndpoint.FromGenerator(gen);
                        return true;
                    }
                    return false;

                case PowerEndpointKind.BatteryBank:
                    BatteryBankNode bank = MatchComponent(banks, epRef.BlockObjectIndex, epRef.LocalPos);
                    if (bank != null)
                    {
                        endpoint = PowerEndpoint.FromBatteryBank(bank);
                        return true;
                    }
                    return false;

                case PowerEndpointKind.CapacitorBank:
                    CapacitorBankNode cap = MatchComponent(caps, epRef.BlockObjectIndex, epRef.LocalPos);
                    if (cap != null)
                    {
                        endpoint = PowerEndpoint.FromCapacitorBank(cap);
                        return true;
                    }
                    return false;

                case PowerEndpointKind.IndustrialLamp:
                    IndustrialLampNode lamp = MatchComponent(lamps, epRef.BlockObjectIndex, epRef.LocalPos);
                    if (lamp != null)
                    {
                        endpoint = PowerEndpoint.FromIndustrialLamp(lamp);
                        return true;
                    }
                    return false;

                case PowerEndpointKind.ElectricEngine:
                    ElectricEngineNode engine = MatchComponent(engines, epRef.BlockObjectIndex, epRef.LocalPos);
                    if (engine != null)
                    {
                        endpoint = PowerEndpoint.FromElectricEngine(engine);
                        return true;
                    }
                    return false;

                case PowerEndpointKind.ToolChargingStation:
                    ToolChargingStationNode station = MatchComponent(stations, epRef.BlockObjectIndex, epRef.LocalPos);
                    if (station != null)
                    {
                        endpoint = PowerEndpoint.FromToolChargingStation(station);
                        return true;
                    }
                    return false;

                case PowerEndpointKind.Processor:
                    IndustrialProcessorNode proc = MatchComponent(processors, epRef.BlockObjectIndex, epRef.LocalPos);
                    if (proc != null)
                    {
                        endpoint = PowerEndpoint.FromProcessor(proc);
                        return true;
                    }
                    return false;

                case PowerEndpointKind.PhasedArrayRadar:
                    PhasedArrayRadarNode radar = MatchComponent(radars, epRef.BlockObjectIndex, epRef.LocalPos);
                    if (radar != null)
                    {
                        endpoint = PowerEndpoint.FromPhasedArrayRadar(radar);
                        return true;
                    }
                    return false;

                case PowerEndpointKind.CationCannon:
                    CationCannonNode cannon = MatchComponent(cannons, epRef.BlockObjectIndex, epRef.LocalPos);
                    if (cannon != null)
                    {
                        endpoint = PowerEndpoint.FromCationCannon(cannon);
                        return true;
                    }
                    return false;

                case PowerEndpointKind.RadarTerminal:
                    RadarTerminalNode term = MatchComponent(terminals, epRef.BlockObjectIndex, epRef.LocalPos);
                    if (term != null)
                    {
                        endpoint = PowerEndpoint.FromRadarTerminal(term);
                        return true;
                    }
                    return false;

                case PowerEndpointKind.SmallSprinkler:
                    SmallSprinklerNode spr = MatchComponent(sprinklers, epRef.BlockObjectIndex, epRef.LocalPos);
                    if (spr != null)
                    {
                        endpoint = PowerEndpoint.FromSmallSprinkler(spr);
                        return true;
                    }
                    return false;

                case PowerEndpointKind.InductionCooker:
                    InductionCookerNode cooker = MatchComponent(cookers, epRef.BlockObjectIndex, epRef.LocalPos);
                    if (cooker != null)
                    {
                        endpoint = PowerEndpoint.FromInductionCooker(cooker);
                        return true;
                    }
                    return false;

                case PowerEndpointKind.EjectionSeat:
                    EjectionSeatNode seat = MatchComponent(ejectionSeats, epRef.BlockObjectIndex, epRef.LocalPos);
                    if (seat != null)
                    {
                        endpoint = PowerEndpoint.FromEjectionSeat(seat);
                        return true;
                    }
                    return false;

                case PowerEndpointKind.GeneEditor:
                    GeneEditorNode editor = MatchComponent(geneEditors, epRef.BlockObjectIndex, epRef.LocalPos);
                    if (editor != null)
                    {
                        endpoint = PowerEndpoint.FromGeneEditor(editor);
                        return true;
                    }
                    return false;

                case PowerEndpointKind.Supercomputer:
                    SupercomputerNode comp = MatchComponent(supercomputers, epRef.BlockObjectIndex, epRef.LocalPos);
                    if (comp != null)
                    {
                        endpoint = PowerEndpoint.FromSupercomputer(comp);
                        return true;
                    }
                    return false;

                case PowerEndpointKind.IndustrialDesalinator:
                    IndustrialDesalinatorNode desal = MatchComponent(desalinators, epRef.BlockObjectIndex, epRef.LocalPos);
                    if (desal != null)
                    {
                        endpoint = PowerEndpoint.FromIndustrialDesalinator(desal);
                        return true;
                    }
                    return false;

                case PowerEndpointKind.IndustrialWindTurbine:
                    WindTurbineNode wt = MatchComponent(windTurbines, epRef.BlockObjectIndex, epRef.LocalPos);
                    if (wt != null)
                    {
                        endpoint = PowerEndpoint.FromWindTurbine(wt);
                        return true;
                    }
                    return false;

                case PowerEndpointKind.SolarPanel:
                    SolarPanelNode sp = MatchComponent(solarPanels, epRef.BlockObjectIndex, epRef.LocalPos);
                    if (sp != null)
                    {
                        endpoint = PowerEndpoint.FromSolarPanel(sp);
                        return true;
                    }
                    return false;

                case PowerEndpointKind.BiofuelTurbine:
                    BiofuelTurbineNode bt = MatchComponent(biofuelTurbines, epRef.BlockObjectIndex, epRef.LocalPos);
                    if (bt != null)
                    {
                        endpoint = PowerEndpoint.FromBiofuelTurbine(bt);
                        return true;
                    }
                    return false;

                case PowerEndpointKind.Battery:
                    Battery bat = MatchBattery(allBatteries, epRef.BlockObjectIndex, epRef.SubIndex, epRef.LocalPos);
                    if (bat != null)
                    {
                        endpoint = PowerEndpoint.FromBattery(bat);
                        return true;
                    }
                    return false;

                default:
                    return false;
            }
        }
    }
}
