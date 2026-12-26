using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using IndustrialRaft.Core;
using IndustrialRaft.Systems;
using UnityEngine;

namespace IndustrialRaft.Compat
{
    public struct ShipContactSnapshot
    {
        public ushort ShipId;
        public ulong OwnerSteamId;
        public byte FactionId;
        public bool IsHostShip;
        public Vector3 Position;
        public float RotationY;
        public Vector3 Velocity;
        public int FoundationCount;
        public int WalkableBlockCount;
        public Transform LockedPivot;
    }

    /// <summary>
    /// Soft-reflection bridge to MultiRaftCore (C# 5, zero hard dependency).
    /// When MultiRaftCore is absent, falls back cleanly to ship 0 and RaftGameFacade.RaftLockedPivot.
    /// Also binds cross-world ship snapshot export/import hooks when MultiRaftCore is loaded.
    /// </summary>
    public static class ShipContextCompat
    {
        public const string SnapshotKey = "industrial_raft_v2";

        private static bool _bound;
        private static float _nextProbeTime;
        private static Func<Transform, ushort> _getShipId;
        private static Func<Transform, Transform> _getShipPivot;
        private static Func<uint, ushort> _lookupBlockShipId;
        private static Func<ushort> _getLocalPlayerShipId;
        private static Func<ulong, ushort> _getPlayerShip;
        private static Func<int> _getShipCount;
        private static Action<ushort> _markShipDirty;
        private static MethodInfo _getActiveShipsMi;

        private static bool _telemetryFieldsBound;
        private static FieldInfo _tfShipId;
        private static FieldInfo _tfOwnerSteamId;
        private static FieldInfo _tfFactionId;
        private static FieldInfo _tfIsHostShip;
        private static FieldInfo _tfPosition;
        private static FieldInfo _tfRotationY;
        private static FieldInfo _tfVelocity;
        private static FieldInfo _tfFoundationCount;
        private static FieldInfo _tfWalkableBlockCount;
        private static FieldInfo _tfLockedPivot;

        private static bool _hooksBound;
        private static float _nextHookProbeTime;

        private struct ShipAimCacheEntry
        {
            public Vector3 LocalCentroid;
            public Transform Pivot;
            public int BlockCount;
            public int LastPlacedCount;
            public float NextRefreshTime;
            public bool Valid;
        }

        private static readonly Dictionary<ushort, ShipAimCacheEntry> ShipAimCache = new Dictionary<ushort, ShipAimCacheEntry>();
        private static readonly List<ShipContactSnapshot> ShipSnapScratch = new List<ShipContactSnapshot>(8);

        public static void InvalidateShipAimCache(ushort shipId)
        {
            ShipAimCache.Remove(shipId);
        }

        public static void ClearRuntimeCaches()
        {
            ShipAimCache.Clear();
            ShipSnapScratch.Clear();
        }

        public static bool AreCrossWorldHooksBound
        {
            get { return _hooksBound; }
        }

        public static bool IsMultiRaftBound
        {
            get
            {
                EnsureBound();
                return _bound;
            }
        }

        private static void EnsureBound()
        {
            if (_bound)
            {
                return;
            }
            float now = Time.unscaledTime;
            if (_nextProbeTime > 0f && now < _nextProbeTime)
            {
                return;
            }
            _nextProbeTime = now + 2.0f;

            try
            {
                Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
                for (int i = 0; i < assemblies.Length; i++)
                {
                    Assembly asm = assemblies[i];
                    if (asm == null)
                    {
                        continue;
                    }
                    Type regType = asm.GetType("MultiRaftCore.Core.ShipRegistry", false);
                    if (regType == null)
                    {
                        continue;
                    }

                    MethodInfo getShipIdMi = regType.GetMethod(
                        "GetShipId",
                        BindingFlags.Public | BindingFlags.Static,
                        null,
                        new Type[] { typeof(Transform) },
                        null);
                    MethodInfo getShipPivotMi = regType.GetMethod(
                        "GetShipPivot",
                        BindingFlags.Public | BindingFlags.Static,
                        null,
                        new Type[] { typeof(Transform) },
                        null);

                    if (getShipIdMi != null && getShipPivotMi != null)
                    {
                        _getShipId = (Func<Transform, ushort>)Delegate.CreateDelegate(
                            typeof(Func<Transform, ushort>), getShipIdMi);
                        _getShipPivot = (Func<Transform, Transform>)Delegate.CreateDelegate(
                            typeof(Func<Transform, Transform>), getShipPivotMi);

                        // 可选扩展 API（若旧版 MultiRaftCore 缺失部分方法，不阻断核心绑定）
                        try
                        {
                            MethodInfo lookupMi = regType.GetMethod(
                                "LookupBlockShipId",
                                BindingFlags.Public | BindingFlags.Static,
                                null,
                                new Type[] { typeof(uint) },
                                null);
                            if (lookupMi != null)
                            {
                                _lookupBlockShipId = (Func<uint, ushort>)Delegate.CreateDelegate(
                                    typeof(Func<uint, ushort>), lookupMi);
                            }
                        }
                        catch
                        {
                        }

                        try
                        {
                            MethodInfo dirtyMi = regType.GetMethod(
                                "MarkShipDirty",
                                BindingFlags.Public | BindingFlags.Static,
                                null,
                                new Type[] { typeof(ushort) },
                                null);
                            if (dirtyMi != null)
                            {
                                _markShipDirty = (Action<ushort>)Delegate.CreateDelegate(
                                    typeof(Action<ushort>), dirtyMi);
                            }
                        }
                        catch
                        {
                        }

                        try
                        {
                            _getActiveShipsMi = regType.GetMethod(
                                "GetActiveShips",
                                BindingFlags.Public | BindingFlags.Static,
                                null,
                                Type.EmptyTypes,
                                null);
                        }
                        catch
                        {
                        }

                        try
                        {
                            MethodInfo localPlayerShipMi = regType.GetMethod(
                                "get_LocalPlayerShipId",
                                BindingFlags.Public | BindingFlags.Static,
                                null,
                                Type.EmptyTypes,
                                null);
                            if (localPlayerShipMi != null)
                            {
                                _getLocalPlayerShipId = (Func<ushort>)Delegate.CreateDelegate(
                                    typeof(Func<ushort>), localPlayerShipMi);
                            }
                        }
                        catch
                        {
                        }

                        try
                        {
                            MethodInfo playerShipMi = regType.GetMethod(
                                "GetPlayerShip",
                                BindingFlags.Public | BindingFlags.Static,
                                null,
                                new Type[] { typeof(ulong) },
                                null);
                            if (playerShipMi != null)
                            {
                                _getPlayerShip = (Func<ulong, ushort>)Delegate.CreateDelegate(
                                    typeof(Func<ulong, ushort>), playerShipMi);
                            }
                        }
                        catch
                        {
                        }

                        try
                        {
                            MethodInfo shipCountMi = regType.GetMethod(
                                "get_ShipCount",
                                BindingFlags.Public | BindingFlags.Static,
                                null,
                                Type.EmptyTypes,
                                null);
                            if (shipCountMi != null)
                            {
                                _getShipCount = (Func<int>)Delegate.CreateDelegate(
                                    typeof(Func<int>), shipCountMi);
                            }
                        }
                        catch
                        {
                        }

                        _bound = true;
                        return;
                    }
                }
            }
            catch
            {
                // Keep soft fallback if MultiRaftCore is unavailable or incompatible.
            }
        }

        public static bool HasMultipleShips
        {
            get
            {
                if (!_bound || _getShipCount == null)
                {
                    return false;
                }
                try
                {
                    return _getShipCount() > 1;
                }
                catch
                {
                    return false;
                }
            }
        }

        public static ushort GetLocalPlayerShipId()
        {
            EnsureBound();
            if (_getLocalPlayerShipId != null)
            {
                try
                {
                    return _getLocalPlayerShipId();
                }
                catch
                {
                }
            }
            return 0;
        }

        public static ushort GetPlayerShipId(ulong userId)
        {
            if (userId == 0UL)
            {
                return 0;
            }
            EnsureBound();
            if (_getPlayerShip != null)
            {
                try
                {
                    return _getPlayerShip(userId);
                }
                catch
                {
                }
            }
            return 0;
        }

        public static ushort GetShipId(Transform node)
        {
            if (node == null)
            {
                return 0;
            }
            EnsureBound();
            ushort sid = 0;
            if (_getShipId != null)
            {
                try
                {
                    sid = _getShipId(node);
                }
                catch
                {
                    sid = 0;
                }
            }
            if (sid == 0)
            {
                Block blk = node.GetComponentInParent<Block>();
                if (blk != null && blk.ObjectIndex != 0u)
                {
                    sid = LookupBlockShipId(blk.ObjectIndex);
                }
            }
            return sid;
        }

        public static Transform GetShipPivot(Transform node)
        {
            if (node != null)
            {
                EnsureBound();
                if (_getShipPivot != null)
                {
                    try
                    {
                        Transform pivot = _getShipPivot(node);
                        if (pivot != null)
                        {
                            return pivot;
                        }
                    }
                    catch
                    {
                    }
                }
            }
            return RaftGameFacade.RaftLockedPivot;
        }

        public static Vector3 WorldToShipLocal(Transform node, Vector3 worldPos)
        {
            Transform pivot = GetShipPivot(node);
            return pivot != null ? pivot.InverseTransformPoint(worldPos) : worldPos;
        }

        public static ushort LookupBlockShipId(uint blockObjectIndex)
        {
            if (blockObjectIndex == 0u)
            {
                return 0;
            }
            EnsureBound();
            if (_lookupBlockShipId != null)
            {
                try
                {
                    return _lookupBlockShipId(blockObjectIndex);
                }
                catch
                {
                    return 0;
                }
            }
            return 0;
        }

        public static ushort ResolveBlockShipId(Block block)
        {
            if (block == null)
            {
                return 0;
            }
            EnsureBound();
            ushort sid = 0;
            if (_getShipId != null)
            {
                try
                {
                    sid = _getShipId(block.transform);
                }
                catch
                {
                    sid = 0;
                }
            }
            if (sid == 0 && block.ObjectIndex != 0u)
            {
                sid = LookupBlockShipId(block.ObjectIndex);
            }
            return sid;
        }

        public static void MarkShipDirty(ushort shipId)
        {
            if (shipId == 0)
            {
                return;
            }
            EnsureBound();
            if (_markShipDirty != null)
            {
                try
                {
                    _markShipDirty(shipId);
                }
                catch
                {
                }
            }
        }

        private static void EnsureTelemetryFieldsBound(Type elemType)
        {
            if (_telemetryFieldsBound || elemType == null)
            {
                return;
            }
            BindingFlags bf = BindingFlags.Public | BindingFlags.Instance;
            _tfShipId = elemType.GetField("ShipId", bf);
            _tfOwnerSteamId = elemType.GetField("OwnerSteamId", bf);
            _tfFactionId = elemType.GetField("FactionId", bf);
            _tfIsHostShip = elemType.GetField("IsHostShip", bf);
            _tfPosition = elemType.GetField("Position", bf);
            _tfRotationY = elemType.GetField("RotationY", bf);
            _tfVelocity = elemType.GetField("Velocity", bf);
            _tfFoundationCount = elemType.GetField("FoundationCount", bf);
            _tfWalkableBlockCount = elemType.GetField("WalkableBlockCount", bf);
            _tfLockedPivot = elemType.GetField("LockedPivot", bf);
            _telemetryFieldsBound = true;
        }

        public static void GetActiveShips(List<ShipContactSnapshot> outList)
        {
            if (outList == null)
            {
                return;
            }
            outList.Clear();
            EnsureBound();

            if (_getActiveShipsMi != null)
            {
                try
                {
                    IEnumerable raw = _getActiveShipsMi.Invoke(null, null) as IEnumerable;
                    if (raw != null)
                    {
                        foreach (object item in raw)
                        {
                            if (item == null) continue;
                            EnsureTelemetryFieldsBound(item.GetType());
                            if (_tfShipId == null) continue;

                            ShipContactSnapshot snap = new ShipContactSnapshot();
                            snap.ShipId = (ushort)_tfShipId.GetValue(item);
                            if (_tfOwnerSteamId != null) snap.OwnerSteamId = (ulong)_tfOwnerSteamId.GetValue(item);
                            if (_tfFactionId != null) snap.FactionId = (byte)_tfFactionId.GetValue(item);
                            if (_tfIsHostShip != null) snap.IsHostShip = (bool)_tfIsHostShip.GetValue(item);
                            if (_tfPosition != null) snap.Position = (Vector3)_tfPosition.GetValue(item);
                            if (_tfRotationY != null) snap.RotationY = (float)_tfRotationY.GetValue(item);
                            if (_tfVelocity != null) snap.Velocity = (Vector3)_tfVelocity.GetValue(item);
                            if (_tfFoundationCount != null) snap.FoundationCount = (int)_tfFoundationCount.GetValue(item);
                            if (_tfWalkableBlockCount != null) snap.WalkableBlockCount = (int)_tfWalkableBlockCount.GetValue(item);
                            if (_tfLockedPivot != null) snap.LockedPivot = _tfLockedPivot.GetValue(item) as Transform;
                            outList.Add(snap);
                        }
                        EnsureHostShipPresent(outList);
                        return;
                    }
                }
                catch
                {
                    outList.Clear();
                }
            }

            // 未安装 MultiRaftCore 时的单船兜底（Ship 0）
            EnsureHostShipPresent(outList);
        }

        private static void EnsureHostShipPresent(List<ShipContactSnapshot> outList)
        {
            for (int i = 0; i < outList.Count; i++)
            {
                if (outList[i].ShipId == 0)
                {
                    return;
                }
            }

            Raft hostRaft = RaftGameFacade.RaftInstance;
            Transform hostPivot = RaftGameFacade.RaftLockedPivot;
            if (hostRaft != null || hostPivot != null)
            {
                ShipContactSnapshot snap = new ShipContactSnapshot();
                snap.ShipId = 0;
                snap.IsHostShip = true;
                snap.Position = hostRaft != null ? hostRaft.transform.position : hostPivot.position;
                snap.RotationY = hostRaft != null ? hostRaft.transform.eulerAngles.y : hostPivot.eulerAngles.y;
                snap.Velocity = hostRaft != null ? hostRaft.Velocity : Vector3.zero;
                snap.LockedPivot = hostPivot;
                RaftBounds bounds = ComponentManager<RaftBounds>.Value;
                if (bounds != null)
                {
                    snap.FoundationCount = bounds.FoundationCount;
                    snap.WalkableBlockCount = bounds.WalkableBlocksCount;
                }
                outList.Add(snap);
            }
        }

        public static bool TryComputeShipWorldAimPoint(ushort shipId, out Vector3 aimPoint, out int blockCount)
        {
            aimPoint = Vector3.zero;
            blockCount = 0;

            List<Block> placed = BlockCreator.GetPlacedBlocks();
            int placedCount = placed != null ? placed.Count : 0;
            float now = Time.unscaledTime;

            ShipAimCacheEntry cached;
            if (ShipAimCache.TryGetValue(shipId, out cached) && cached.Valid && cached.Pivot != null && cached.BlockCount > 0)
            {
                bool countChanged = placedCount != cached.LastPlacedCount;
                if ((!countChanged && now < cached.NextRefreshTime) || (countChanged && now < cached.NextRefreshTime - 0.35f))
                {
                    aimPoint = cached.Pivot.TransformPoint(cached.LocalCentroid);
                    blockCount = cached.BlockCount;
                    return true;
                }
            }

            Transform pivot = null;
            if (shipId == 0)
            {
                pivot = RaftGameFacade.RaftLockedPivot;
            }
            else
            {
                GetActiveShips(ShipSnapScratch);
                for (int i = 0; i < ShipSnapScratch.Count; i++)
                {
                    if (ShipSnapScratch[i].ShipId == shipId)
                    {
                        pivot = ShipSnapScratch[i].LockedPivot;
                        break;
                    }
                }
            }

            if (placed != null && placedCount > 0)
            {
                Vector3 sum = Vector3.zero;
                float minY = float.MaxValue;
                float maxY = float.MinValue;
                Block firstShipBlock = null;
                for (int i = 0; i < placedCount; i++)
                {
                    Block b = placed[i];
                    if (b == null || !b.hasBeenPlaced || !b.gameObject.activeInHierarchy)
                    {
                        continue;
                    }
                    if (ResolveBlockShipId(b) != shipId)
                    {
                        continue;
                    }
                    if (firstShipBlock == null)
                    {
                        firstShipBlock = b;
                    }
                    Vector3 p = b.transform.position;
                    sum += p;
                    if (p.y < minY) minY = p.y;
                    if (p.y > maxY) maxY = p.y;
                    blockCount++;
                }

                if (blockCount > 0)
                {
                    Vector3 avg = sum / blockCount;
                    float targetY = Mathf.Clamp(avg.y + 0.35f, minY, Mathf.Max(minY, maxY));
                    aimPoint = new Vector3(avg.x, targetY, avg.z);

                    if (pivot == null && firstShipBlock != null)
                    {
                        pivot = GetShipPivot(firstShipBlock.transform);
                    }

                    ShipAimCacheEntry entry = new ShipAimCacheEntry();
                    entry.Pivot = pivot;
                    entry.LocalCentroid = pivot != null ? pivot.InverseTransformPoint(aimPoint) : aimPoint;
                    entry.BlockCount = blockCount;
                    entry.LastPlacedCount = placedCount;
                    entry.NextRefreshTime = now + 0.60f;
                    entry.Valid = true;
                    ShipAimCache[shipId] = entry;
                    return true;
                }
            }

            ShipAimCache.Remove(shipId);

            GetActiveShips(ShipSnapScratch);
            for (int i = 0; i < ShipSnapScratch.Count; i++)
            {
                ShipContactSnapshot s = ShipSnapScratch[i];
                if (s.ShipId == shipId && (s.FoundationCount > 0 || s.WalkableBlockCount > 0))
                {
                    aimPoint = s.Position + Vector3.up * 1.2f;
                    blockCount = Mathf.Max(s.WalkableBlockCount, s.FoundationCount);
                    return true;
                }
            }

            return false;
        }

        public static void EnsureCrossWorldHooksBound()
        {
            if (_hooksBound)
            {
                return;
            }
            float now = Time.unscaledTime;
            if (_nextHookProbeTime > 0f && now < _nextHookProbeTime)
            {
                return;
            }
            _nextHookProbeTime = now + 2.0f;

            try
            {
                Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
                for (int i = 0; i < assemblies.Length; i++)
                {
                    Assembly asm = assemblies[i];
                    if (asm == null)
                    {
                        continue;
                    }
                    Type svcType = asm.GetType("MultiRaftCore.CrossWorld.CrossWorldTransferService", false);
                    if (svcType == null)
                    {
                        continue;
                    }

                    EventInfo exportEv = svcType.GetEvent("OnExportShipSnapshotCompat", BindingFlags.Public | BindingFlags.Static);
                    EventInfo importEv = svcType.GetEvent("OnImportShipSnapshotCompat", BindingFlags.Public | BindingFlags.Static);
                    if (exportEv == null || importEv == null)
                    {
                        return;
                    }

                    MethodInfo exportHandler = typeof(ShipContextCompat).GetMethod(
                        "HandleExportShipSnapshot", BindingFlags.NonPublic | BindingFlags.Static);
                    MethodInfo importHandler = typeof(ShipContextCompat).GetMethod(
                        "HandleImportShipSnapshot", BindingFlags.NonPublic | BindingFlags.Static);

                    Delegate exportDel = Delegate.CreateDelegate(exportEv.EventHandlerType, exportHandler);
                    Delegate importDel = Delegate.CreateDelegate(importEv.EventHandlerType, importHandler);
                    exportEv.AddEventHandler(null, exportDel);
                    importEv.AddEventHandler(null, importDel);

                    _hooksBound = true;
                    ModLog.Info("[IndustrialRaft] Bound cross-world ship snapshot hooks to MultiRaftCore.");
                    return;
                }
            }
            catch (Exception ex)
            {
                ModLog.Warning("[IndustrialRaft] Failed to bind MultiRaftCore cross-world hooks: " + ex.Message);
            }
        }

        private static void HandleExportShipSnapshot(
            ushort shipId,
            Transform shipPivot,
            Dictionary<string, string> modSnapshots)
        {
            if (modSnapshots == null)
            {
                return;
            }
            try
            {
                string text = PowerGridPersistence.ExportShipSnapshotText(shipId, shipPivot);
                if (!string.IsNullOrEmpty(text))
                {
                    modSnapshots[SnapshotKey] = text;
                }
            }
            catch (Exception ex)
            {
                ModLog.Warning("[IndustrialRaft] ExportShipSnapshot error: " + ex.Message);
            }
        }

        private static void HandleImportShipSnapshot(
            ushort shipId,
            Transform shipPivot,
            Dictionary<uint, uint> oldToNew,
            Dictionary<string, string> modSnapshots)
        {
            if (modSnapshots == null)
            {
                return;
            }
            string text;
            if (!modSnapshots.TryGetValue(SnapshotKey, out text) || string.IsNullOrEmpty(text))
            {
                return;
            }
            try
            {
                PowerGridPersistence.ImportShipSnapshotText(shipId, shipPivot, oldToNew, text);
            }
            catch (Exception ex)
            {
                ModLog.Warning("[IndustrialRaft] ImportShipSnapshot error: " + ex.Message);
            }
        }
    }
}
