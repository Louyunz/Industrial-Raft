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
        PrototypeGenerator = 2,
        DeckCable = 3
    }

    public struct PowerEndpoint : IEquatable<PowerEndpoint>
    {
        public PowerEndpointKind Kind;
        public Battery Battery;
        public PrototypeGeneratorAnimator Generator;
        public DeckCableNode CableNode;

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
                if (Kind == PowerEndpointKind.DeckCable)
                {
                    return CableNode != null;
                }
                return false;
            }
        }

        public bool HasDualLeads
        {
            get { return Kind == PowerEndpointKind.Battery || Kind == PowerEndpointKind.PrototypeGenerator; }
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

        public static PowerEndpoint FromCableNode(DeckCableNode node)
        {
            PowerEndpoint ep = new PowerEndpoint();
            ep.Kind = PowerEndpointKind.DeckCable;
            ep.CableNode = node;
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
                bool usedRenderer;
                Bounds b = PowerGridManager.GetBatteryVisualBounds(Battery, out usedRenderer);
                return b.center;
            }
            if (Kind == PowerEndpointKind.PrototypeGenerator && Generator != null)
            {
                return Generator.transform.position + Vector3.up * 0.22f;
            }
            if (Kind == PowerEndpointKind.DeckCable && CableNode != null)
            {
                return CableNode.GetJunctionWorldPosition();
            }
            return Vector3.zero;
        }

        /// <summary>
        /// 精确计算电极红线（+）、蓝线（-）、黑色分线套管与主缆伸出方向：
        /// 电池座优先采用真实壳体 Renderer 包围盒，电极高度严格贴合电池槽内侧金属接触片，绝不悬浮在半空。
        /// </summary>
        public void GetTerminalPositions(Vector3 towardWorldPoint, out Vector3 posRed, out Vector3 posBlue, out Vector3 posJunction, out Vector3 exitDir)
        {
            if (Kind == PowerEndpointKind.Battery && Battery != null)
            {
                bool usedRenderer;
                Bounds bounds = PowerGridManager.GetBatteryVisualBounds(Battery, out usedRenderer);

                // 真实渲染器高度贴合槽壁中线；若只能拿到交互 BoxCollider，则大幅压低到槽底偏上避免悬浮
                float contactY = usedRenderer
                    ? (bounds.min.y + bounds.size.y * 0.45f)
                    : (bounds.min.y + bounds.size.y * 0.22f);

                Vector3 slotCenter = new Vector3(bounds.center.x, contactY, bounds.center.z);

                Vector3 toTarget = towardWorldPoint - slotCenter;
                toTarget.y = 0f;
                Vector3 forwardDir = toTarget.sqrMagnitude > 0.0001f ? toTarget.normalized : Battery.transform.forward;
                forwardDir.y = 0f;
                if (forwardDir.sqrMagnitude < 0.0001f)
                {
                    forwardDir = Vector3.forward;
                }
                forwardDir.Normalize();

                Vector3 sideDir = Vector3.Cross(Vector3.up, forwardDir).normalized;

                float halfSpread = Mathf.Clamp(Mathf.Min(bounds.extents.x, bounds.extents.z) * 0.55f, 0.036f, 0.062f);
                float edgeForward = Mathf.Clamp(Mathf.Max(bounds.extents.x, bounds.extents.z) * 0.48f, 0.035f, 0.075f);

                posRed = slotCenter - sideDir * halfSpread + forwardDir * edgeForward;
                posBlue = slotCenter + sideDir * halfSpread + forwardDir * edgeForward;

                // 分线套管紧贴槽口外侧并略微向下，顺势垂向甲板电缆盒
                posJunction = slotCenter + forwardDir * (edgeForward + 0.085f) - Vector3.up * 0.015f;
                exitDir = (forwardDir - Vector3.up * 0.22f).normalized;
                return;
            }

            if (Kind == PowerEndpointKind.PrototypeGenerator && Generator != null)
            {
                Transform t = Generator.transform;
                Vector3 baseOrigin = t.position + t.up * 0.14f + t.forward * 0.45f;
                posRed = baseOrigin - t.right * 0.08f;
                posBlue = baseOrigin + t.right * 0.08f;
                posJunction = baseOrigin + t.forward * 0.10f - t.up * 0.03f;
                exitDir = (t.forward - t.up * 0.20f).normalized;
                return;
            }

            if (Kind == PowerEndpointKind.DeckCable && CableNode != null)
            {
                Vector3 top = CableNode.GetJunctionWorldPosition();
                posRed = top;
                posBlue = top;
                posJunction = top;

                Vector3 toTarget = towardWorldPoint - top;
                Vector3 surfaceUp = CableNode.GetSurfaceUpWorld();
                Vector3 dir = toTarget.sqrMagnitude > 0.0001f
                    ? (toTarget.normalized * 0.7f + surfaceUp * 0.5f).normalized
                    : surfaceUp;
                exitDir = dir;
                return;
            }

            posRed = Vector3.zero;
            posBlue = Vector3.zero;
            posJunction = Vector3.zero;
            exitDir = Vector3.up;
        }

        public string GetDisplayName()
        {
            if (Kind == PowerEndpointKind.DeckCable && CableNode != null)
            {
                return CableNode.IsPowered ? "甲板电缆接线盒(已通电)" : "甲板电缆接线盒(无电)";
            }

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
                    return parentBlock.buildableItem.settings_Inventory.DisplayName + " 电池座";
                }
                return "用电器 电池座";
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
            if (Kind == PowerEndpointKind.DeckCable)
            {
                return CableNode == other.CableNode;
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
            if (Kind == PowerEndpointKind.DeckCable && CableNode != null)
            {
                return CableNode.GetInstanceID();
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
    /// 工业电网管理器：
    /// 1. 自动管理甲板/墙面电缆之间的水平、垂直、跨层（1.21m/2.42m）与贴墙折角拼接；
    /// 2. 仅在开头/结尾、多路分支及安装有末端连接头的电缆节点显示接线盒，中间直通段自动隐藏；
    /// 3. 管理末端连接头（电缆 -> 电池充电座 / 发电机）与 BFS 连通供电计算。
    /// </summary>
    public static class PowerGridManager
    {
        public const float MaxConnectorLength = 5.0f;

        private static readonly List<DeckCableNode> CableNodes = new List<DeckCableNode>();
        private static readonly List<PrototypeGeneratorAnimator> Generators = new List<PrototypeGeneratorAnimator>();
        private static readonly List<PowerWireLink> Links = new List<PowerWireLink>();

        private static readonly HashSet<Battery> PoweredBatteries = new HashSet<Battery>();
        private static readonly HashSet<DeckCableNode> PoweredCables = new HashSet<DeckCableNode>();
        private static readonly HashSet<Battery> PreviouslyLitBatteries = new HashSet<Battery>();

        private static readonly FieldInfo BatteryRendererField =
            typeof(Battery).GetField("batteryHolderRenderer", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo BatteryMpbField =
            typeof(Battery).GetField("mpb", BindingFlags.Instance | BindingFlags.NonPublic);

        private static float _recalcTimer;

        public static Bounds GetBatteryVisualBounds(Battery bat, out bool usedRenderer)
        {
            usedRenderer = false;
            if (bat == null)
            {
                return new Bounds(Vector3.zero, new Vector3(0.16f, 0.08f, 0.16f));
            }

            if (BatteryRendererField != null)
            {
                Renderer holderRend = BatteryRendererField.GetValue(bat) as Renderer;
                if (holderRend != null && holderRend.bounds.size.sqrMagnitude > 0.0001f)
                {
                    usedRenderer = true;
                    return holderRend.bounds;
                }
            }

            Renderer[] childRends = bat.GetComponentsInChildren<Renderer>(false);
            if (childRends != null && childRends.Length > 0)
            {
                Bounds combined = childRends[0].bounds;
                bool hasAny = combined.size.sqrMagnitude > 0.0001f;
                for (int i = 1; i < childRends.Length; i++)
                {
                    if (childRends[i] != null && childRends[i].bounds.size.sqrMagnitude > 0.0001f)
                    {
                        if (!hasAny)
                        {
                            combined = childRends[i].bounds;
                            hasAny = true;
                        }
                        else
                        {
                            combined.Encapsulate(childRends[i].bounds);
                        }
                    }
                }
                if (hasAny)
                {
                    usedRenderer = true;
                    return combined;
                }
            }

            Collider col = bat.GetComponent<Collider>();
            if (col != null)
            {
                return col.bounds;
            }
            return new Bounds(bat.transform.position, new Vector3(0.18f, 0.08f, 0.18f));
        }

        public static void RegisterCableNode(DeckCableNode node)
        {
            if (node == null || CableNodes.Contains(node))
            {
                return;
            }
            CableNodes.Add(node);
            RefreshAllCableVisuals();
            RecalculatePowerGrid();
        }

        public static void UnregisterCableNode(DeckCableNode node)
        {
            if (node == null)
            {
                return;
            }
            CableNodes.Remove(node);
            DisconnectAllFrom(PowerEndpoint.FromCableNode(node));
            RefreshAllCableVisuals();
            RecalculatePowerGrid();
        }

        public static void RegisterGenerator(PrototypeGeneratorAnimator gen)
        {
            if (gen == null || Generators.Contains(gen))
            {
                return;
            }
            Generators.Add(gen);
            RefreshAllCableVisuals();
            RecalculatePowerGrid();
        }

        public static void UnregisterGenerator(PrototypeGeneratorAnimator gen)
        {
            if (gen == null)
            {
                return;
            }
            Generators.Remove(gen);
            DisconnectAllFrom(PowerEndpoint.FromGenerator(gen));
            RefreshAllCableVisuals();
            RecalculatePowerGrid();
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
            if (dist > MaxConnectorLength)
            {
                message = string.Format("超出末端连接头长度（{0:0.1}m > {1:0}m），请先铺设电缆靠近设备", dist, MaxConnectorLength);
                return false;
            }

            for (int i = 0; i < Links.Count; i++)
            {
                if (Links[i].Connects(a, b))
                {
                    message = "这两个端点之间已经安装了连接头";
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

            RefreshAllCableVisuals();
            RecalculatePowerGrid();

            message = string.Format("连接头已接入：{0} ↔ {1}", a.GetDisplayName(), b.GetDisplayName());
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
                RefreshAllCableVisuals();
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
            CableNodes.Clear();
            Generators.Clear();
            PoweredBatteries.Clear();
            PoweredCables.Clear();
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

            bool pruned = false;
            for (int i = CableNodes.Count - 1; i >= 0; i--)
            {
                if (CableNodes[i] == null)
                {
                    CableNodes.RemoveAt(i);
                    pruned = true;
                }
            }
            for (int i = Generators.Count - 1; i >= 0; i--)
            {
                if (Generators[i] == null)
                {
                    Generators.RemoveAt(i);
                    pruned = true;
                }
            }
            for (int i = Links.Count - 1; i >= 0; i--)
            {
                if (!Links[i].EndpointA.IsValid || !Links[i].EndpointB.IsValid)
                {
                    if (Links[i].Visual != null)
                    {
                        UnityEngine.Object.Destroy(Links[i].Visual.gameObject);
                    }
                    Links.RemoveAt(i);
                    pruned = true;
                }
            }

            if (pruned)
            {
                RefreshAllCableVisuals();
            }

            RecalculatePowerGrid();
        }

        private static Vector3 WorldToRaftLocal(Vector3 worldPos)
        {
            if (SingletonGeneric<GameManager>.Singleton != null && SingletonGeneric<GameManager>.Singleton.lockedPivot != null)
            {
                return SingletonGeneric<GameManager>.Singleton.lockedPivot.InverseTransformPoint(worldPos);
            }
            return worldPos;
        }

        /// <summary>
        /// 判断两个电缆/发电机节点在木筏本地坐标系下是否相邻：
        /// 1. 同层水平相邻（1.5m 网格）
        /// 2. 同列垂直跨层相邻（半层 1.21m / 全层 2.42m / 墙面垂直走线）
        /// 3. 地板 ↔ 紧邻墙面的 90° 折角过渡
        /// </summary>
        private static bool AreRaftNeighbors(Vector3 worldPosA, Vector3 worldPosB, bool isGeneratorLink)
        {
            Vector3 delta = WorldToRaftLocal(worldPosB) - WorldToRaftLocal(worldPosA);
            float ax = Mathf.Abs(delta.x);
            float ay = Mathf.Abs(delta.y);
            float az = Mathf.Abs(delta.z);
            float horizDist = Mathf.Sqrt(ax * ax + az * az);

            // 1. 水平同层相邻（1.5m 网格）
            if (ay < 0.55f)
            {
                if ((ax > 0.70f && ax < 1.95f && az < 0.55f)
                    || (az > 0.70f && az < 1.95f && ax < 0.55f))
                {
                    return true;
                }
            }

            // 2. 同列垂直相邻（支持半层 1.21m、全层 2.42m 以及墙面上下连续走线）
            if (horizDist < 0.65f && ay > 0.55f && ay < 2.75f)
            {
                return true;
            }

            // 3. 地板 ↔ 紧邻墙面垂直折角过渡（仅限电缆之间）
            if (!isGeneratorLink && horizDist > 0.35f && horizDist < 1.15f && ay > 0.20f && ay < 1.50f)
            {
                return true;
            }

            return false;
        }

        /// <summary>
        /// 刷新所有电缆节点的动态拼接管段与接线盒显隐状态。
        /// </summary>
        public static void RefreshAllCableVisuals()
        {
            for (int i = 0; i < CableNodes.Count; i++)
            {
                DeckCableNode node = CableNodes[i];
                if (node == null || !node.IsPlaced)
                {
                    continue;
                }

                List<Vector3> neighborCenters = new List<Vector3>();
                Vector3 myPos = node.GetCableCenterWorldPosition();

                for (int j = 0; j < CableNodes.Count; j++)
                {
                    if (i == j || CableNodes[j] == null || !CableNodes[j].IsPlaced)
                    {
                        continue;
                    }
                    Vector3 otherPos = CableNodes[j].GetCableCenterWorldPosition();
                    if (AreRaftNeighbors(myPos, otherPos, false))
                    {
                        neighborCenters.Add(otherPos);
                    }
                }

                for (int g = 0; g < Generators.Count; g++)
                {
                    if (Generators[g] == null)
                    {
                        continue;
                    }
                    Vector3 genBasePos = Generators[g].transform.position + Vector3.up * DeckCableNode.CableCenterHeight;
                    if (AreRaftNeighbors(myPos, genBasePos, true))
                    {
                        neighborCenters.Add(genBasePos);
                    }
                }

                bool hasConnector = HasAnyWire(PowerEndpoint.FromCableNode(node));
                node.ApplyNeighborTopology(neighborCenters, hasConnector);
            }
        }

        public static void RecalculatePowerGrid()
        {
            PoweredBatteries.Clear();
            PoweredCables.Clear();

            Dictionary<PowerEndpoint, List<PowerEndpoint>> adj = new Dictionary<PowerEndpoint, List<PowerEndpoint>>();

            for (int i = 0; i < CableNodes.Count; i++)
            {
                DeckCableNode nodeA = CableNodes[i];
                if (nodeA == null || !nodeA.IsPlaced) continue;
                PowerEndpoint epA = PowerEndpoint.FromCableNode(nodeA);
                Vector3 posA = nodeA.GetCableCenterWorldPosition();

                for (int j = i + 1; j < CableNodes.Count; j++)
                {
                    DeckCableNode nodeB = CableNodes[j];
                    if (nodeB == null || !nodeB.IsPlaced) continue;
                    if (AreRaftNeighbors(posA, nodeB.GetCableCenterWorldPosition(), false))
                    {
                        PowerEndpoint epB = PowerEndpoint.FromCableNode(nodeB);
                        AddEdge(adj, epA, epB);
                        AddEdge(adj, epB, epA);
                    }
                }

                for (int g = 0; g < Generators.Count; g++)
                {
                    PrototypeGeneratorAnimator gen = Generators[g];
                    if (gen == null) continue;
                    Vector3 genPos = gen.transform.position + Vector3.up * DeckCableNode.CableCenterHeight;
                    if (AreRaftNeighbors(posA, genPos, true))
                    {
                        PowerEndpoint epGen = PowerEndpoint.FromGenerator(gen);
                        AddEdge(adj, epA, epGen);
                        AddEdge(adj, epGen, epA);
                    }
                }
            }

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
                else if (cur.Kind == PowerEndpointKind.DeckCable && cur.CableNode != null)
                {
                    PoweredCables.Add(cur.CableNode);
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

            for (int i = 0; i < CableNodes.Count; i++)
            {
                if (CableNodes[i] != null)
                {
                    CableNodes[i].SetPowered(PoweredCables.Contains(CableNodes[i]));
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
            foreach (Battery bat in PoweredBatteries)
            {
                if (bat != null && bat.BatterySlotIsEmpty)
                {
                    SetBatteryHolderEmission(bat, new Color(0.10f, 0.95f, 0.72f, 1f));
                    PreviouslyLitBatteries.Add(bat);
                }
            }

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
