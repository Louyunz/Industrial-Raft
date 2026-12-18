using System;
using System.Collections.Generic;
using System.Reflection;
using IndustrialRaft.Core;
using IndustrialRaft.Machines;
using UnityEngine;

namespace IndustrialRaft.Systems
{
    public enum PowerEndpointKind
    {
        None = 0,
        Battery = 1,
        PrototypeGenerator = 2
    }

    public struct PowerEndpoint : IEquatable<PowerEndpoint>
    {
        public PowerEndpointKind Kind;
        public Battery Battery;
        public PrototypeGeneratorAnimator Generator;

        public bool IsValid
        {
            get
            {
                if (Kind == PowerEndpointKind.Battery)
                {
                    return Battery != null;
                }
                if (Kind == PowerEndpointKind.PrototypeGenerator)
                {
                    return Generator != null;
                }
                return false;
            }
        }

        public static PowerEndpoint FromBattery(Battery battery)
        {
            PowerEndpoint ep = new PowerEndpoint();
            ep.Kind = PowerEndpointKind.Battery;
            ep.Battery = battery;
            return ep;
        }

        public static PowerEndpoint FromGenerator(PrototypeGeneratorAnimator gen)
        {
            PowerEndpoint ep = new PowerEndpoint();
            ep.Kind = PowerEndpointKind.PrototypeGenerator;
            ep.Generator = gen;
            return ep;
        }

        public bool IsWindTurbineSlot()
        {
            return Kind == PowerEndpointKind.Battery
                && Battery != null
                && Battery.GetComponentInParent<WindTurbine>() != null;
        }

        public bool IsPowerSourceActive()
        {
            if (!IsValid)
            {
                return false;
            }
            if (Kind == PowerEndpointKind.PrototypeGenerator)
            {
                return Generator.IsRunning;
            }
            if (Kind == PowerEndpointKind.Battery)
            {
                WindTurbine turbine = Battery.GetComponentInParent<WindTurbine>();
                if (turbine != null)
                {
                    Block block = turbine.GetComponentInParent<Block>();
                    return block == null || block.hasBeenPlaced;
                }
            }
            return false;
        }

        public Vector3 GetWorldCenter()
        {
            if (Kind == PowerEndpointKind.Battery && Battery != null)
            {
                Collider col = Battery.GetComponent<Collider>();
                if (col != null)
                {
                    return col.bounds.center;
                }
                return Battery.transform.position;
            }
            if (Kind == PowerEndpointKind.PrototypeGenerator && Generator != null)
            {
                return Generator.transform.position + Vector3.up * 0.55f;
            }
            return Vector3.zero;
        }

        /// <summary>
        /// 计算电极红线起点（正极）、蓝线起点（负极）以及二者汇合接入黑色主电缆的节点位置。
        /// </summary>
        public void GetTerminalPositions(out Vector3 posRed, out Vector3 posBlue, out Vector3 posJunction)
        {
            if (Kind == PowerEndpointKind.Battery && Battery != null)
            {
                Transform t = Battery.transform;
                Collider col = Battery.GetComponent<Collider>();
                Vector3 center = col != null ? col.bounds.center : t.position;

                // 根据电池槽朝向在左右两侧布设红/蓝极点，并在前方稍下方汇合
                Vector3 right = t.right;
                Vector3 forward = t.forward;
                Vector3 up = t.up;

                posRed = center - right * 0.055f + forward * 0.08f + up * 0.015f;
                posBlue = center + right * 0.055f + forward * 0.08f + up * 0.015f;
                posJunction = center + forward * 0.18f - up * 0.14f;
                return;
            }

            if (Kind == PowerEndpointKind.PrototypeGenerator && Generator != null)
            {
                Transform t = Generator.transform;
                Vector3 baseOrigin = t.position + t.up * 0.28f + t.forward * 0.44f;
                posRed = baseOrigin - t.right * 0.12f;
                posBlue = baseOrigin + t.right * 0.12f;
                posJunction = baseOrigin + t.forward * 0.18f - t.up * 0.12f;
                return;
            }

            posRed = Vector3.zero;
            posBlue = Vector3.zero;
            posJunction = Vector3.zero;
        }

        public string GetDisplayName()
        {
            if (Kind == PowerEndpointKind.PrototypeGenerator && Generator != null)
            {
                return Generator.IsRunning ? "工业原型电机(发电中)" : "工业原型电机(未发电)";
            }

            if (Kind == PowerEndpointKind.Battery && Battery != null)
            {
                if (Battery.GetComponentInParent<WindTurbine>() != null)
                {
                    return string.Format("风力涡轮机 电极槽 #{0}", Battery.BatteryIndex + 1);
                }

                Block parentBlock = Battery.GetComponentInParent<Block>();
                if (parentBlock != null && parentBlock.buildableItem != null && parentBlock.buildableItem.settings_Inventory != null)
                {
                    return parentBlock.buildableItem.settings_Inventory.DisplayName + " 电池槽";
                }
                return "用电器 电池槽";
            }

            return "未知端点";
        }

        public bool Equals(PowerEndpoint other)
        {
            if (Kind != other.Kind)
            {
                return false;
            }
            if (Kind == PowerEndpointKind.Battery)
            {
                return Battery == other.Battery;
            }
            if (Kind == PowerEndpointKind.PrototypeGenerator)
            {
                return Generator == other.Generator;
            }
            return true;
        }

        public override bool Equals(object obj)
        {
            if (!(obj is PowerEndpoint))
            {
                return false;
            }
            return Equals((PowerEndpoint)obj);
        }

        public override int GetHashCode()
        {
            if (Kind == PowerEndpointKind.Battery && Battery != null)
            {
                return Battery.GetInstanceID();
            }
            if (Kind == PowerEndpointKind.PrototypeGenerator && Generator != null)
            {
                return Generator.GetInstanceID();
            }
            return 0;
        }
    }

    public class PowerWireLink
    {
        public PowerEndpoint EndpointA;
        public PowerEndpoint EndpointB;
        public PowerWireVisual Visual;

        public bool Connects(PowerEndpoint a, PowerEndpoint b)
        {
            return (EndpointA.Equals(a) && EndpointB.Equals(b))
                || (EndpointA.Equals(b) && EndpointB.Equals(a));
        }

        public bool Involves(PowerEndpoint ep)
        {
            return EndpointA.Equals(ep) || EndpointB.Equals(ep);
        }
    }

    /// <summary>
    /// 电网管理器：
    /// 负责维护电线拓扑、连通分量供电计算以及原版电池槽通电指示灯同步。
    /// </summary>
    public static class PowerGridManager
    {
        public const float MaxWireLength = 18.0f;

        private static readonly List<PowerWireLink> Links = new List<PowerWireLink>();
        private static readonly HashSet<Battery> PoweredBatteries = new HashSet<Battery>();
        private static readonly HashSet<Battery> PreviouslyLitBatteries = new HashSet<Battery>();

        private static readonly FieldInfo BatteryRendererField =
            typeof(Battery).GetField("batteryHolderRenderer", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo BatteryMpbField =
            typeof(Battery).GetField("mpb", BindingFlags.Instance | BindingFlags.NonPublic);

        private static float _recalcTimer;

        public static int LinkCount
        {
            get { return Links.Count; }
        }

        public static bool IsBatteryPowered(Battery battery)
        {
            return battery != null && PoweredBatteries.Contains(battery);
        }

        public static bool HasAnyWire(PowerEndpoint endpoint)
        {
            for (int i = 0; i < Links.Count; i++)
            {
                if (Links[i].Involves(endpoint))
                {
                    return true;
                }
            }
            return false;
        }

        public static bool Connect(PowerEndpoint a, PowerEndpoint b, out string message)
        {
            message = string.Empty;
            if (!a.IsValid || !b.IsValid)
            {
                message = "连接失败：目标端点无效";
                return false;
            }
            if (a.Equals(b))
            {
                message = "不能连接到同一个端点";
                return false;
            }

            float dist = Vector3.Distance(a.GetWorldCenter(), b.GetWorldCenter());
            if (dist > MaxWireLength)
            {
                message = string.Format("距离过远（{0:0.1}m > 最大 {1:0}m）", dist, MaxWireLength);
                return false;
            }

            for (int i = 0; i < Links.Count; i++)
            {
                if (Links[i].Connects(a, b))
                {
                    message = "这两个端点之间已经连接了电线";
                    return false;
                }
            }

            Transform parent = null;
            if (SingletonGeneric<GameManager>.Singleton != null)
            {
                parent = SingletonGeneric<GameManager>.Singleton.lockedPivot;
            }

            PowerWireVisual visual = PowerWireVisual.CreatePermanent(parent, a, b);
            PowerWireLink link = new PowerWireLink();
            link.EndpointA = a;
            link.EndpointB = b;
            link.Visual = visual;
            Links.Add(link);

            RecalculatePowerGrid();

            message = string.Format("已连接：{0} ↔ {1}", a.GetDisplayName(), b.GetDisplayName());
            if (IndustrialRaftPlugin.Log != null)
            {
                IndustrialRaftPlugin.Log.LogInfo("[IndustrialRaft] " + message);
            }
            return true;
        }

        public static int DisconnectAllFrom(PowerEndpoint endpoint)
        {
            int removed = 0;
            for (int i = Links.Count - 1; i >= 0; i--)
            {
                if (Links[i].Involves(endpoint))
                {
                    if (Links[i].Visual != null)
                    {
                        UnityEngine.Object.Destroy(Links[i].Visual.gameObject);
                    }
                    Links.RemoveAt(i);
                    removed++;
                }
            }

            if (removed > 0)
            {
                RecalculatePowerGrid();
            }
            return removed;
        }

        public static void ClearAll()
        {
            for (int i = 0; i < Links.Count; i++)
            {
                if (Links[i].Visual != null)
                {
                    UnityEngine.Object.Destroy(Links[i].Visual.gameObject);
                }
            }
            Links.Clear();
            PoweredBatteries.Clear();
            PreviouslyLitBatteries.Clear();
        }

        public static void Tick()
        {
            _recalcTimer += Time.deltaTime;
            if (_recalcTimer < 0.2f)
            {
                return;
            }
            _recalcTimer = 0f;

            // 清理已被拆除建筑对应的失效连线
            for (int i = Links.Count - 1; i >= 0; i--)
            {
                if (!Links[i].EndpointA.IsValid || !Links[i].EndpointB.IsValid)
                {
                    if (Links[i].Visual != null)
                    {
                        UnityEngine.Object.Destroy(Links[i].Visual.gameObject);
                    }
                    Links.RemoveAt(i);
                }
            }

            RecalculatePowerGrid();
        }

        public static void RecalculatePowerGrid()
        {
            PoweredBatteries.Clear();

            if (Links.Count > 0)
            {
                // 构建邻接表
                Dictionary<PowerEndpoint, List<PowerEndpoint>> adj = new Dictionary<PowerEndpoint, List<PowerEndpoint>>();
                for (int i = 0; i < Links.Count; i++)
                {
                    PowerWireLink l = Links[i];
                    if (!l.EndpointA.IsValid || !l.EndpointB.IsValid)
                    {
                        continue;
                    }
                    AddEdge(adj, l.EndpointA, l.EndpointB);
                    AddEdge(adj, l.EndpointB, l.EndpointA);
                }

                // 从所有正在发电的端点出发做 BFS，标记同电网内所有用电器电池槽为通电状态
                Queue<PowerEndpoint> queue = new Queue<PowerEndpoint>();
                HashSet<PowerEndpoint> visited = new HashSet<PowerEndpoint>();

                foreach (PowerEndpoint ep in adj.Keys)
                {
                    if (ep.IsPowerSourceActive() && visited.Add(ep))
                    {
                        queue.Enqueue(ep);
                    }
                }

                while (queue.Count > 0)
                {
                    PowerEndpoint cur = queue.Dequeue();
                    if (cur.Kind == PowerEndpointKind.Battery && cur.Battery != null && !cur.IsWindTurbineSlot())
                    {
                        PoweredBatteries.Add(cur.Battery);
                    }

                    List<PowerEndpoint> neighbors;
                    if (adj.TryGetValue(cur, out neighbors))
                    {
                        for (int i = 0; i < neighbors.Count; i++)
                        {
                            PowerEndpoint next = neighbors[i];
                            if (visited.Add(next))
                            {
                                queue.Enqueue(next);
                            }
                        }
                    }
                }
            }

            SyncBatteryIndicatorLights();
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

        private static void SyncBatteryIndicatorLights()
        {
            // 对新通电的空电池槽点亮青绿色指示灯
            foreach (Battery bat in PoweredBatteries)
            {
                if (bat != null && bat.BatterySlotIsEmpty)
                {
                    SetBatteryHolderEmission(bat, new Color(0.10f, 0.95f, 0.72f, 1f));
                    PreviouslyLitBatteries.Add(bat);
                }
            }

            // 对已断电的空电池槽熄灭指示灯
            List<Battery> toRemove = null;
            foreach (Battery bat in PreviouslyLitBatteries)
            {
                if (bat == null)
                {
                    if (toRemove == null) toRemove = new List<Battery>();
                    toRemove.Add(bat);
                    continue;
                }
                if (!PoweredBatteries.Contains(bat))
                {
                    if (bat.BatterySlotIsEmpty)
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
