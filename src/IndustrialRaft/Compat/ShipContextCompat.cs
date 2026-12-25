using System;
using System.Reflection;
using UnityEngine;

namespace IndustrialRaft.Compat
{
    /// <summary>
    /// Soft-reflection bridge to MultiRaftCore.Core.ShipRegistry (C# 5, zero hard dependency).
    /// When MultiRaftCore is absent, falls back cleanly to ship 0 and RaftGameFacade.RaftLockedPivot.
    /// </summary>
    public static class ShipContextCompat
    {
        private static bool _bound;
        private static float _nextProbeTime;
        private static Func<Transform, ushort> _getShipId;
        private static Func<Transform, Transform> _getShipPivot;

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
    }
}
