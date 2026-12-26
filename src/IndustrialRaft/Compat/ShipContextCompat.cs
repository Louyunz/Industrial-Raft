using System;
using System.Collections.Generic;
using System.Reflection;
using IndustrialRaft.Core;
using IndustrialRaft.Systems;
using UnityEngine;

namespace IndustrialRaft.Compat
{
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

        private static bool _hooksBound;
        private static float _nextHookProbeTime;

        public static bool AreCrossWorldHooksBound
        {
            get { return _hooksBound; }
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

        public static ushort GetShipId(Transform node)
        {
            if (node == null)
            {
                return 0;
            }
            EnsureBound();
            if (_getShipId != null)
            {
                try
                {
                    return _getShipId(node);
                }
                catch
                {
                    return 0;
                }
            }
            return 0;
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
