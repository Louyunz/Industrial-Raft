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
            if (Kind == PowerEndpointKind.DeckCable && CableNode != null)
            {
                return CableNode.GetJunctionWorldPosition();
            }
            return Vector3.zero;
        }

        /// <summary>
        /// 计算电极红线起点（正极）、蓝线起点（负极）、汇合分线套管位置及主电缆伸出方向。
        /// 传入 towardWorldPoint（另一端位置），使电池槽接线夹始终位于槽口上方并朝向电缆盒引出，彻底避免穿模。
        /// </summary>
        public void GetTerminalPositions(Vector3 towardWorldPoint, out Vector3 posRed, out Vector3 posBlue, out Vector3 posJunction, out Vector3 exitDir)
        {
            if (Kind == PowerEndpointKind.Battery && Battery != null)
            {
                Bounds bounds = GetBatteryWorldBounds(Battery);
                Vector3 topCenter = new Vector3(bounds.center.x, bounds.max.y + 0.012f, bounds.center.z);

                // 面向电缆盒的水平方向
                Vector3 toTarget = towardWorldPoint - topCenter;
                toTarget.y = 0f;
                Vector3 forwardDir = toTarget.sqrMagnitude > 0.0001f ? toTarget.normalized : Battery.transform.forward;
                forwardDir.y = 0f;
                if (forwardDir.sqrMagnitude < 0.0001f)
                {
                    forwardDir = Vector3.forward;
                }
                forwardDir.Normalize();

                Vector3 sideDir = Vector3.Cross(Vector3.up, forwardDir).normalized;

                // 依据包围盒尺寸将红/蓝电极端子扣在电池槽顶部两侧边缘
                float halfSpread = Mathf.Clamp(Mathf.Min(bounds.extents.x, bounds.extents.z) * 0.65f, 0.045f, 0.075f);
                float edgeForward = Mathf.Clamp(Mathf.Max(bounds.extents.x, bounds.extents.z) * 0.55f, 0.045f, 0.09f);

                posRed = topCenter - sideDir * halfSpread + forwardDir * edgeForward;
                posBlue = topCenter + sideDir * halfSpread + forwardDir * edgeForward;

                // 分线套管位于槽口外侧并略微抬高（绝不向下插进桌子或地板）
                posJunction = topCenter + forwardDir * (edgeForward + 0.11f) + Vector3.up * 0.035f;
                exitDir = (forwardDir + Vector3.up * 0.15f).normalized;
                return;
            }

            if (Kind == PowerEndpointKind.PrototypeGenerator && Generator != null)
            {
                Transform t = Generator.transform;
                Vector3 baseOrigin = t.position + t.up * 0.24f + t.forward * 0.46f;
                posRed = baseOrigin - t.right * 0.10f;
                posBlue = baseOrigin + t.right * 0.10f;
                posJunction = baseOrigin + t.forward * 0.14f - t.up * 0.04f;
                exitDir = t.forward.normalized;
                return;
            }

            if (Kind == PowerEndpointKind.DeckCable && CableNode != null)
            {
                Vector3 top = CableNode.GetJunctionWorldPosition();
                posRed = top;
                posBlue = top;
                posJunction = top;
                Vector3 dir = towardWorldPoint - top;
                if (dir.sqrMagnitude > 0.0001f)
                {
                    dir = (dir.normalized + Vector3.up * 0.75f).normalized;
                }
                else
                {
                    dir = Vector3.up;
                }
                exitDir = dir;
                return;
            }

            posRed = Vector3.zero;
            posBlue = Vector3.zero;
            posJunction = Vector3.zero;
            exitDir = Vector3.up;
        }

        private static Bounds GetBatteryWorldBounds(Battery bat)
        {
            Collider col = bat.GetComponent<Collider>();
            if (col != null)
            {
                return col.bounds;
            }
            Renderer rend = bat.GetComponentInChildren<Renderer>();
            if (rend != null)
            {
                return rend.bounds;
            }
            return new Bounds(bat.transform.position, new Vector3(0.20f, 0.10f, 0.20f));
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
    /// 1. 自动管理甲板电缆建筑之间的 6 方向相邻拼接与自动并网（含紧邻的工业原型电机）；
    /// 2. 管理末端连接头（甲板电缆 -> 电池充电座 / 发电机）；
    /// 3. 通过 BFS 连通分量实时计算供电状态，并同步电缆盒指示灯与原版电池槽指示灯。
    /// </summary>
    public static class PowerGridManager
    {
        // 末端连接头最大连接距离（仅用于电缆末端连接附近的电池座或发电机）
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
                message = string.Format("超出末端连接头长度（{0:0.1}m > {1:0}m），请先铺设甲板电缆靠近设备", dist, MaxConnectorLength);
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
                }
            }

            if (pruned)
            {
                RefreshAllCableVisuals();
            }

            RecalculatePowerGrid();
        }

        /// <summary>
        /// 根据每个甲板电缆节点的相对位置，自动点亮前后左右及上下层的拼接电缆段。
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

                bool posX = false, negX = false, posZ = false, negZ = false, posY = false, negY = false;

                // 1. 与其他甲板电缆自动拼接
                for (int j = 0; j < CableNodes.Count; j++)
                {
                    if (i == j || CableNodes[j] == null || !CableNodes[j].IsPlaced)
                    {
                        continue;
                    }
                    Vector3 localDelta = node.transform.InverseTransformPoint(CableNodes[j].transform.position);
                    MarkDirectionFlags(localDelta, ref posX, ref negX, ref posZ, ref negZ, ref posY, ref negY);
                }

                // 2. 与紧邻的工业原型电机自动并网拼接
                for (int g = 0; g < Generators.Count; g++)
                {
                    if (Generators[g] == null)
                    {
                        continue;
                    }
                    Vector3 localDelta = node.transform.InverseTransformPoint(Generators[g].transform.position);
                    MarkDirectionFlags(localDelta, ref posX, ref negX, ref posZ, ref negZ, ref posY, ref negY);
                }

                node.RefreshConnections(posX, negX, posZ, negZ, posY, negY);
            }
        }

        private static void MarkDirectionFlags(Vector3 localDelta, ref bool posX, ref bool negX, ref bool posZ, ref bool negZ, ref bool posY, ref bool negY)
        {
            float ax = Mathf.Abs(localDelta.x);
            float ay = Mathf.Abs(localDelta.y);
            float az = Mathf.Abs(localDelta.z);

            // 同一层水平相邻（1.5m 格距，放宽至 0.45m 容差以兼容电机微偏移）
            if (ay < 0.45f)
            {
                if (ax > 0.9f && ax < 2.0f && az < 0.55f)
                {
                    if (localDelta.x > 0f) posX = true;
                    else negX = true;
                }
                else if (az > 0.9f && az < 2.0f && ax < 0.55f)
                {
                    if (localDelta.z > 0f) posZ = true;
                    else negZ = true;
                }
            }
            // 同列垂直相邻（半层 1.21m 或全层 2.42m）
            else if (ax < 0.45f && az < 0.45f && ay > 0.8f && ay < 2.75f)
            {
                if (localDelta.y > 0f) posY = true;
                else negY = true;
            }
        }

        private static bool AreNeighbors(Vector3 worldPosA, Vector3 worldPosB, Transform refTransform)
        {
            Vector3 localDelta = refTransform.InverseTransformPoint(worldPosB);
            bool px = false, nx = false, pz = false, nz = false, py = false, ny = false;
            MarkDirectionFlags(localDelta, ref px, ref nx, ref pz, ref nz, ref py, ref ny);
            return px || nx || pz || nz || py || ny;
        }

        public static void RecalculatePowerGrid()
        {
            PoweredBatteries.Clear();
            PoweredCables.Clear();

            Dictionary<PowerEndpoint, List<PowerEndpoint>> adj = new Dictionary<PowerEndpoint, List<PowerEndpoint>>();

            // 1. 添加甲板电缆之间的相邻连通边
            for (int i = 0; i < CableNodes.Count; i++)
            {
                DeckCableNode nodeA = CableNodes[i];
                if (nodeA == null || !nodeA.IsPlaced) continue;
                PowerEndpoint epA = PowerEndpoint.FromCableNode(nodeA);

                for (int j = i + 1; j < CableNodes.Count; j++)
                {
                    DeckCableNode nodeB = CableNodes[j];
                    if (nodeB == null || !nodeB.IsPlaced) continue;
                    if (AreNeighbors(nodeA.transform.position, nodeB.transform.position, nodeA.transform))
                    {
                        PowerEndpoint epB = PowerEndpoint.FromCableNode(nodeB);
                        AddEdge(adj, epA, epB);
                        AddEdge(adj, epB, epA);
                    }
                }

                // 2. 添加甲板电缆与紧邻发电机的自动并网边
                for (int g = 0; g < Generators.Count; g++)
                {
                    PrototypeGeneratorAnimator gen = Generators[g];
                    if (gen == null) continue;
                    if (AreNeighbors(nodeA.transform.position, gen.transform.position, nodeA.transform))
                    {
                        PowerEndpoint epGen = PowerEndpoint.FromGenerator(gen);
                        AddEdge(adj, epA, epGen);
                        AddEdge(adj, epGen, epA);
                    }
                }
            }

            // 3. 添加手动安装的末端连接头边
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

            // 4. 从所有正在发电的端点出发做 BFS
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

            // 同步电缆盒指示灯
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
