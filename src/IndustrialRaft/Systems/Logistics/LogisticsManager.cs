using System.Collections.Generic;
using UnityEngine;

namespace IndustrialRaft.Systems.Logistics
{
    /// <summary>
    /// 工业自动化物流端口注册与匹配总控（与 PowerGridManager 对称）：
    /// 统一管理所有已部署建筑的 AutomationPortNode，提供端口发现、方向吸附匹配与双向连接维护。
    /// </summary>
    public static class LogisticsManager
    {
        private static readonly List<AutomationPortNode> ActivePorts = new List<AutomationPortNode>();

        public static void RegisterPort(AutomationPortNode port)
        {
            if (port == null)
            {
                return;
            }
            if (!ActivePorts.Contains(port))
            {
                ActivePorts.Add(port);
            }
        }

        public static void UnregisterPort(AutomationPortNode port)
        {
            if (port == null)
            {
                return;
            }
            DisconnectPort(port);
            ActivePorts.Remove(port);
        }

        public static void ClearAll()
        {
            for (int i = 0; i < ActivePorts.Count; i++)
            {
                if (ActivePorts[i] != null)
                {
                    ActivePorts[i].SetConnectedPortInternal(null);
                }
            }
            ActivePorts.Clear();
        }

        public static List<AutomationPortNode> GetPortsSnapshot()
        {
            PruneNullPorts();
            return new List<AutomationPortNode>(ActivePorts);
        }

        public static List<AutomationPortNode> GetPortsForOwner(Component owner)
        {
            List<AutomationPortNode> result = new List<AutomationPortNode>();
            if (owner == null)
            {
                return result;
            }
            PruneNullPorts();
            for (int i = 0; i < ActivePorts.Count; i++)
            {
                if (ActivePorts[i].OwnerMachine == owner)
                {
                    result.Add(ActivePorts[i]);
                }
            }
            return result;
        }

        /// <summary>
        /// 按世界坐标、朝向（相对方向点积 &lt; -0.5）、传输介质与端口方向查找最近的兼容对接端口。
        /// </summary>
        public static AutomationPortNode FindSnapCandidate(
            Vector3 worldPos,
            Vector3 outwardDirection,
            AutomationPortDirection desiredOtherDirection,
            AutomationTransportMedium medium,
            float maxDistance,
            Component ignoreOwner = null,
            bool requireUnconnected = true)
        {
            PruneNullPorts();
            Vector3 normDir = outwardDirection.sqrMagnitude > 0.0001f ? outwardDirection.normalized : Vector3.zero;
            float bestDistSq = maxDistance * maxDistance;
            AutomationPortNode best = null;

            for (int i = 0; i < ActivePorts.Count; i++)
            {
                AutomationPortNode candidate = ActivePorts[i];
                if (!candidate.IsActive || candidate.medium != medium)
                {
                    continue;
                }
                if (ignoreOwner != null && candidate.OwnerMachine == ignoreOwner)
                {
                    continue;
                }
                if (requireUnconnected && candidate.IsConnected)
                {
                    continue;
                }
                if (desiredOtherDirection == AutomationPortDirection.Input && !candidate.AcceptsInput)
                {
                    continue;
                }
                if (desiredOtherDirection == AutomationPortDirection.Output && !candidate.ProvidesOutput)
                {
                    continue;
                }
                if (normDir.sqrMagnitude > 0.5f)
                {
                    float dot = Vector3.Dot(normDir, candidate.WorldOutwardDirection.normalized);
                    if (dot > -0.5f)
                    {
                        continue;
                    }
                }

                float dsq = (candidate.WorldPosition - worldPos).sqrMagnitude;
                if (dsq <= bestDistSq)
                {
                    bestDistSq = dsq;
                    best = candidate;
                }
            }

            return best;
        }

        public static bool ConnectPorts(AutomationPortNode a, AutomationPortNode b)
        {
            if (a == null || b == null || a == b || !a.IsActive || !b.IsActive)
            {
                return false;
            }
            if (a.medium != b.medium)
            {
                return false;
            }
            bool compatible = (a.ProvidesOutput && b.AcceptsInput) || (a.AcceptsInput && b.ProvidesOutput);
            if (!compatible)
            {
                return false;
            }

            DisconnectPort(a);
            DisconnectPort(b);
            a.SetConnectedPortInternal(b);
            b.SetConnectedPortInternal(a);
            return true;
        }

        public static void DisconnectPort(AutomationPortNode port)
        {
            if (port == null)
            {
                return;
            }
            AutomationPortNode other = port.ConnectedPort;
            port.SetConnectedPortInternal(null);
            if (other != null && other.ConnectedPort == port)
            {
                other.SetConnectedPortInternal(null);
            }
        }

        private static void PruneNullPorts()
        {
            for (int i = ActivePorts.Count - 1; i >= 0; i--)
            {
                if (ActivePorts[i] == null)
                {
                    ActivePorts.RemoveAt(i);
                }
            }
        }
    }
}
