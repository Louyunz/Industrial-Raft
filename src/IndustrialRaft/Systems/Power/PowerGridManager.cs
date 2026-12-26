using System;
using System.Collections.Generic;
using System.Reflection;
using IndustrialRaft.Core;
using IndustrialRaft.Systems.Config;
using UnityEngine;

namespace IndustrialRaft.Systems
{
    /// <summary>
    /// 工业电网管理器：
    /// 1. 自动管理甲板/墙面电缆之间的水平、垂直、跨层（1.21m/2.42m）与贴墙折角拼接；
    /// 2. 按独立连通电网计算发电总功率、用电器运行时耗电功率与实时负载率；
    /// 3. 运行时按真实用电负载消耗燃料（工业原型电机与生物燃料充电器）；
    /// 4. 当运行时总耗电超过总发电功率时触发电路过载跳闸，切断该电网供电并闪烁告警，支持合闸复位。
    /// </summary>
    public static partial class PowerGridManager
    {
        public static float MaxConnectorLength
        {
            get
            {
                PowerGridConfig cfg = GameConfigStore.GetPowerGridConfig();
                return cfg != null ? cfg.MaxConnectorLengthMeters : 0f;
            }
        }
        public const float MaxApplianceAutoConnectHorizDist = 1.95f;

        private static readonly List<IPowerGridNode> RegisteredNodes = new List<IPowerGridNode>();
        private static readonly List<IPowerCableNode> CableNodes = new List<IPowerCableNode>();
        private static readonly List<Battery> ConnectedBatteries = new List<Battery>();
        private static readonly List<PowerWireLink> Links = new List<PowerWireLink>();

        private static readonly HashSet<Battery> PoweredBatteries = new HashSet<Battery>();
        private static readonly HashSet<Battery> TrippedBatteries = new HashSet<Battery>();
        private static readonly HashSet<Battery> PreviouslyLitBatteries = new HashSet<Battery>();
        // 记录因电网跳闸/断电而被强制关停的手动开关类原版设备（如 Reciever），恢复供电后自动还原开关状态
        private static readonly HashSet<Battery> AutoPausedSwitchBatteries = new HashSet<Battery>();

        // 跳闸状态追踪与端点所属子网实时状态表
        private static readonly HashSet<PowerEndpoint> TrippedEndpoints = new HashSet<PowerEndpoint>();
        private static readonly Dictionary<PowerEndpoint, PowerGridNetworkState> EndpointNetworkStates =
            new Dictionary<PowerEndpoint, PowerGridNetworkState>();

        // 合闸蓄能延迟上电队列（与 shared_breaker_close.wav 0.52s 处的“铛”合闸主撞击点精确对齐）
        private const float BreakerCloseEnergizeDelay = 0.52f;
        private sealed class PendingBreakerClose
        {
            public PowerEndpoint TriggerEndpoint;
            public List<PowerEndpoint> Component;
            public float RemainingSeconds;
        }
        private static readonly List<PendingBreakerClose> PendingBreakerCloses = new List<PendingBreakerClose>();

        // 原版生物燃料电池充电器按实际输出电量累积耗油
        private static readonly Dictionary<BatteryCharger, float> ChargerFuelUseAccumulator =
            new Dictionary<BatteryCharger, float>();

        private static readonly FieldInfo BatteryRendererField = IndustrialRaft.Compat.GameReflection.BatteryHolderRenderer;
        private static readonly FieldInfo BatteryMpbField = IndustrialRaft.Compat.GameReflection.BatteryMaterialPropertyBlock;

        private static float _recalcTimer;
        private static float _tripToastCooldown;

        public static int TopologyVersion { get; private set; }

        public static PowerGridNetworkState GetNetworkState(PowerEndpoint ep)
        {
            PowerGridNetworkState state;
            if (ep.IsValid && EndpointNetworkStates.TryGetValue(ep, out state))
            {
                return state;
            }
            return null;
        }

        public static ushort GetEndpointShipId(PowerEndpoint ep)
        {
            if (!ep.IsValid)
            {
                return 0;
            }
            Transform t = ep.Kind == PowerEndpointKind.Battery
                ? (ep.Battery != null ? ep.Battery.transform : null)
                : (ep.Node != null ? ep.Node.PowerNodeTransform : null);
            return t != null ? IndustrialRaft.Compat.ShipContextCompat.GetShipId(t) : (ushort)0;
        }

        public static bool AreEndpointsOnSameShip(PowerEndpoint a, PowerEndpoint b)
        {
            if (!a.IsValid || !b.IsValid)
            {
                return false;
            }
            return GetEndpointShipId(a) == GetEndpointShipId(b);
        }

        private static bool IsNetworkStateEnergized(PowerGridNetworkState state)
        {
            if (state == null || state.IsTripped)
            {
                return false;
            }
            return state.IsPowered;
        }

        public static bool IsEndpointPoweredAndOnline(PowerEndpoint ep, out bool isTripped)
        {
            isTripped = false;
            if (!ep.IsValid)
            {
                return false;
            }
            PowerGridNetworkState state;
            if (!EndpointNetworkStates.TryGetValue(ep, out state) || state == null)
            {
                isTripped = TrippedEndpoints.Contains(ep);
                return false;
            }
            isTripped = state.IsTripped;
            return IsNetworkStateEnergized(state);
        }

        public static bool AreEndpointsOnSamePoweredNetwork(PowerEndpoint a, PowerEndpoint b)
        {
            if (!a.IsValid || !b.IsValid)
            {
                return false;
            }
            if (!AreEndpointsOnSameShip(a, b))
            {
                return false;
            }
            PowerGridNetworkState stateA;
            PowerGridNetworkState stateB;
            if (!EndpointNetworkStates.TryGetValue(a, out stateA) || stateA == null)
            {
                return false;
            }
            if (!EndpointNetworkStates.TryGetValue(b, out stateB) || stateB == null)
            {
                return false;
            }
            if (!ReferenceEquals(stateA, stateB))
            {
                return false;
            }
            return IsNetworkStateEnergized(stateA);
        }

        internal static List<IPowerGridNode> GetNodesSnapshot()
        {
            return new List<IPowerGridNode>(RegisteredNodes);
        }

        internal static List<T> GetNodesSnapshot<T>() where T : class, IPowerGridNode
        {
            List<T> result = new List<T>();
            for (int i = 0; i < RegisteredNodes.Count; i++)
            {
                T typed = RegisteredNodes[i] as T;
                if (typed != null && PowerEndpoint.IsNodeAlive(typed))
                {
                    result.Add(typed);
                }
            }
            return result;
        }

        internal static List<PowerWireLink> GetLinksSnapshot()
        {
            return new List<PowerWireLink>(Links);
        }

        internal static Vector3 GetRaftLocalPosition(Vector3 worldPos)
        {
            return WorldToRaftLocal(worldPos);
        }

        internal static bool RestoreLink(PowerEndpoint a, PowerEndpoint b)
        {
            if (!a.IsValid || !b.IsValid || a.Equals(b) || !AreEndpointsOnSameShip(a, b))
            {
                return false;
            }

            for (int i = 0; i < Links.Count; i++)
            {
                if (Links[i].Connects(a, b))
                {
                    return false;
                }
            }

            Transform anchorTransform = a.Kind == PowerEndpointKind.Battery
                ? (a.Battery != null ? a.Battery.transform : null)
                : (a.Node != null ? a.Node.PowerNodeTransform : null);
            Transform parent = IndustrialRaft.Compat.ShipContextCompat.GetShipPivot(anchorTransform);
            if (parent == null && SingletonGeneric<GameManager>.Singleton != null)
            {
                parent = SingletonGeneric<GameManager>.Singleton.lockedPivot;
            }

            PowerWireVisual visual = RuntimeServices.HasClient
                ? PowerWireVisual.CreatePermanent(parent, a, b)
                : null;
            PowerWireLink link = new PowerWireLink();
            link.EndpointA = a;
            link.EndpointB = b;
            link.Visual = visual;
            Links.Add(link);
            TopologyVersion++;
            return true;
        }

        /// <summary>
        /// 客机应用房主全量快照时，移除所有不在房主权威列表中的陈旧连接头，保留已有连接避免重复建网。
        /// </summary>
        internal static int PruneLinksNotIn(List<KeyValuePair<PowerEndpoint, PowerEndpoint>> authoritativePairs)
        {
            int removed = 0;
            for (int i = Links.Count - 1; i >= 0; i--)
            {
                PowerWireLink existing = Links[i];
                bool keep = false;
                if (authoritativePairs != null)
                {
                    for (int j = 0; j < authoritativePairs.Count; j++)
                    {
                        if (existing.Connects(authoritativePairs[j].Key, authoritativePairs[j].Value))
                        {
                            keep = true;
                            break;
                        }
                    }
                }
                if (!keep)
                {
                    if (existing.Visual != null)
                    {
                        UnityEngine.Object.Destroy(existing.Visual.gameObject);
                    }
                    Links.RemoveAt(i);
                    removed++;
                }
            }
            if (removed > 0)
            {
                TopologyVersion++;
            }
            return removed;
        }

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

        public static void RegisterNode(IPowerGridNode node)
        {
            if (!PowerEndpoint.IsNodeAlive(node) || RegisteredNodes.Contains(node))
            {
                return;
            }
            RegisteredNodes.Add(node);
            IPowerCableNode cable = node as IPowerCableNode;
            if (cable != null && !CableNodes.Contains(cable))
            {
                CableNodes.Add(cable);
            }
            TopologyVersion++;
            RefreshAllCableVisuals();
            RecalculatePowerGrid(0f);
        }

        public static void UnregisterNode(IPowerGridNode node)
        {
            if (ReferenceEquals(node, null))
            {
                return;
            }
            RegisteredNodes.Remove(node);
            IPowerCableNode cable = node as IPowerCableNode;
            if (cable != null)
            {
                CableNodes.Remove(cable);
            }
            PowerEndpoint ep = PowerEndpoint.FromNode(node);
            TrippedEndpoints.Remove(ep);
            TopologyVersion++;
            DisconnectAllFrom(ep);
            RefreshAllCableVisuals();
            RecalculatePowerGrid(0f);
        }

        public static void RegisterConnectedBattery(Battery battery)
        {
            if (battery == null || ConnectedBatteries.Contains(battery))
            {
                return;
            }
            ConnectedBatteries.Add(battery);
            TopologyVersion++;
            RefreshAllCableVisuals();
            RecalculatePowerGrid(0f);
        }

        public static void UnregisterConnectedBattery(Battery battery)
        {
            if (battery == null)
            {
                return;
            }
            ConnectedBatteries.Remove(battery);
            AutoPausedSwitchBatteries.Remove(battery);
            PowerEndpoint ep = PowerEndpoint.FromBattery(battery);
            TrippedEndpoints.Remove(ep);
            TopologyVersion++;
            DisconnectAllFrom(ep);
            RefreshAllCableVisuals();
            RecalculatePowerGrid(0f);
        }

        public static bool IsBatteryPowered(Battery battery)
        {
            return battery != null && PoweredBatteries.Contains(battery);
        }

        public static bool IsBatteryTripped(Battery battery)
        {
            return battery != null && TrippedBatteries.Contains(battery);
        }

        internal static bool IsBatteryAutoPaused(Battery battery)
        {
            return battery != null && AutoPausedSwitchBatteries.Contains(battery);
        }

        internal static void ClearAutoPausedBattery(Battery battery)
        {
            if (battery != null)
            {
                AutoPausedSwitchBatteries.Remove(battery);
            }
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
            if (!a.IsValid || !b.IsValid || a.Equals(b))
            {
                return false;
            }
            if (!AreEndpointsOnSameShip(a, b))
            {
                return false;
            }

            if ((a.Kind == PowerEndpointKind.Battery && !IndustrialRaft.Patches.BatteryPowerPatches.IsConnectorInstalled(a.Battery))
                || (b.Kind == PowerEndpointKind.Battery && !IndustrialRaft.Patches.BatteryPowerPatches.IsConnectorInstalled(b.Battery)))
            {
                return false;
            }

            float dist = Vector3.Distance(a.GetWorldCenter(), b.GetWorldCenter());
            if (dist > MaxConnectorLength)
            {
                return false;
            }

            for (int i = 0; i < Links.Count; i++)
            {
                if (Links[i].Connects(a, b))
                {
                    return false;
                }
            }

            Transform anchorTransform = a.Kind == PowerEndpointKind.Battery
                ? (a.Battery != null ? a.Battery.transform : null)
                : (a.Node != null ? a.Node.PowerNodeTransform : null);
            Transform parent = IndustrialRaft.Compat.ShipContextCompat.GetShipPivot(anchorTransform);
            if (parent == null && SingletonGeneric<GameManager>.Singleton != null)
            {
                parent = SingletonGeneric<GameManager>.Singleton.lockedPivot;
            }

            PowerWireVisual visual = RuntimeServices.HasClient
                ? PowerWireVisual.CreatePermanent(parent, a, b)
                : null;
            PowerWireLink link = new PowerWireLink();
            link.EndpointA = a;
            link.EndpointB = b;
            link.Visual = visual;
            Links.Add(link);
            TopologyVersion++;

            RefreshAllCableVisuals();
            RecalculatePowerGrid(0f);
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
                TopologyVersion++;
                RefreshAllCableVisuals();
                RecalculatePowerGrid(0f);
            }
            if (removed > 0)
            {
                TopologyVersion++;
            }
            return removed;
        }

        /// <summary>
        /// 合闸复位指定端点所在的跳闸电网；仅允许电源/配电节点（发电机、储电模块、甲板电缆）执行合闸，
        /// 用电器不承担合闸任务。立即播放弹簧蓄能与合闸音效，并在 0.52s 重型撞击“铛”瞬间正式给电网上电；
        /// 若上电瞬间仍然过载会立即再次跳闸并播报跳闸声。
        /// </summary>
        public static bool TryResetBreaker(PowerEndpoint endpoint, out string message)
        {
            message = string.Empty;
            if (!endpoint.IsValid || !endpoint.CanResetBreaker)
            {
                return false;
            }

            Dictionary<PowerEndpoint, List<PowerEndpoint>> adj = BuildAdjacencyGraph();
            List<PowerEndpoint> component = CollectComponent(adj, endpoint);
            if (component.Count == 0)
            {
                component.Add(endpoint);
            }

            bool isTripped = TrippedEndpoints.Contains(endpoint);
            if (!isTripped)
            {
                for (int i = 0; i < component.Count; i++)
                {
                    if (TrippedEndpoints.Contains(component[i]))
                    {
                        isTripped = true;
                        break;
                    }
                }
            }
            if (!isTripped)
            {
                return false;
            }

            // 若该子网已在蓄能合闸倒计时中，避免重复播音与重置计时
            for (int i = 0; i < PendingBreakerCloses.Count; i++)
            {
                PendingBreakerClose existing = PendingBreakerCloses[i];
                if (existing.TriggerEndpoint.Equals(endpoint))
                {
                    return false;
                }
                for (int j = 0; j < component.Count; j++)
                {
                    if (existing.Component != null && existing.Component.Contains(component[j]))
                    {
                        return false;
                    }
                }
            }

            PlaySubnetworkBreakerAudio(component, "shared_breaker_close.wav", 0.88f);

            PendingBreakerClose pending = new PendingBreakerClose();
            pending.TriggerEndpoint = endpoint;
            pending.Component = component;
            pending.RemainingSeconds = BreakerCloseEnergizeDelay;
            PendingBreakerCloses.Add(pending);
            return true;
        }

        private static void CompletePendingBreakerClose(PendingBreakerClose pending)
        {
            if (pending == null)
            {
                return;
            }

            if (pending.Component != null)
            {
                for (int i = 0; i < pending.Component.Count; i++)
                {
                    TrippedEndpoints.Remove(pending.Component[i]);
                }
            }

            if (pending.TriggerEndpoint.IsValid)
            {
                TrippedEndpoints.Remove(pending.TriggerEndpoint);
                Dictionary<PowerEndpoint, List<PowerEndpoint>> adj = BuildAdjacencyGraph();
                List<PowerEndpoint> liveComp = CollectComponent(adj, pending.TriggerEndpoint);
                for (int i = 0; i < liveComp.Count; i++)
                {
                    TrippedEndpoints.Remove(liveComp[i]);
                }
            }
            TopologyVersion++;
        }

        public static void ClearAllTrips()
        {
            PendingBreakerCloses.Clear();
            TrippedEndpoints.Clear();
            TrippedBatteries.Clear();
            TopologyVersion++;
        }

        /// <summary>
        /// 按连通子网导出每个跳闸子网的 1 个代表端点（优先选择可合闸端点），供持久化与联机快照同步使用。
        /// </summary>
        internal static List<PowerEndpoint> GetTrippedRepresentativeEndpointsSnapshot()
        {
            List<PowerEndpoint> reps = new List<PowerEndpoint>();
            if (TrippedEndpoints.Count == 0)
            {
                return reps;
            }

            Dictionary<PowerEndpoint, List<PowerEndpoint>> adj = BuildAdjacencyGraph();
            HashSet<PowerEndpoint> visited = new HashSet<PowerEndpoint>();

            foreach (PowerEndpoint ep in TrippedEndpoints)
            {
                if (!ep.IsValid || !visited.Add(ep))
                {
                    continue;
                }

                List<PowerEndpoint> comp = CollectComponent(adj, ep);
                PowerEndpoint best = ep;
                bool bestCanReset = ep.CanResetBreaker;
                for (int i = 0; i < comp.Count; i++)
                {
                    PowerEndpoint member = comp[i];
                    visited.Add(member);
                    if (!bestCanReset && member.IsValid && member.CanResetBreaker)
                    {
                        best = member;
                        bestCanReset = true;
                    }
                }

                if (best.IsValid)
                {
                    reps.Add(best);
                }
            }

            return reps;
        }

        /// <summary>
        /// 客机/读档按权威快照替换当前跳闸端点集合（同步房主跳闸状态，避免客机清空跳闸后出现假供电）。
        /// </summary>
        internal static void ReplaceTrippedEndpoints(List<PowerEndpoint> endpoints)
        {
            PendingBreakerCloses.Clear();
            TrippedEndpoints.Clear();
            TrippedBatteries.Clear();
            AddTrippedEndpoints(endpoints);
            TopologyVersion++;
        }

        /// <summary>
        /// 延迟还原阶段追加解析出的跳闸端点，不清空已生效的跳闸状态。
        /// </summary>
        internal static void AddTrippedEndpoints(List<PowerEndpoint> endpoints)
        {
            if (endpoints == null)
            {
                return;
            }
            bool added = false;
            for (int i = 0; i < endpoints.Count; i++)
            {
                if (endpoints[i].IsValid && TrippedEndpoints.Add(endpoints[i]))
                {
                    added = true;
                }
            }
            if (added)
            {
                TopologyVersion++;
            }
        }

        public static void ClearAll()
        {
            PendingBreakerCloses.Clear();
            for (int i = 0; i < Links.Count; i++)
            {
                if (Links[i].Visual != null)
                {
                    UnityEngine.Object.Destroy(Links[i].Visual.gameObject);
                }
            }
            Links.Clear();
            RegisteredNodes.Clear();
            CableNodes.Clear();
            ConnectedBatteries.Clear();
            PoweredBatteries.Clear();
            TrippedBatteries.Clear();
            PreviouslyLitBatteries.Clear();
            AutoPausedSwitchBatteries.Clear();
            TrippedEndpoints.Clear();
            EndpointNetworkStates.Clear();
            ChargerFuelUseAccumulator.Clear();
            TopologyVersion++;
        }

        public static void Tick()
        {
            Tick(Time.deltaTime);
        }

        public static void Tick(float deltaTime)
        {
            if (deltaTime <= 0f || IndustrialRaft.Compat.RaftGameFacade.IsGameLoading)
            {
                return;
            }

            if (_tripToastCooldown > 0f)
            {
                _tripToastCooldown -= deltaTime;
            }

            if (PendingBreakerCloses.Count > 0)
            {
                bool anyCompleted = false;
                for (int i = PendingBreakerCloses.Count - 1; i >= 0; i--)
                {
                    PendingBreakerClose pending = PendingBreakerCloses[i];
                    pending.RemainingSeconds -= deltaTime;
                    if (pending.RemainingSeconds <= 0f)
                    {
                        PendingBreakerCloses.RemoveAt(i);
                        CompletePendingBreakerClose(pending);
                        anyCompleted = true;
                    }
                }
                if (anyCompleted)
                {
                    RecalculatePowerGrid(0f);
                    IndustrialNetworkSync.BroadcastFullSnapshot();
                }
            }

            _recalcTimer += deltaTime;
            if (_recalcTimer < 0.2f)
            {
                return;
            }
            float dt = _recalcTimer;
            _recalcTimer = 0f;

            bool pruned = false;
            for (int i = RegisteredNodes.Count - 1; i >= 0; i--)
            {
                if (!PowerEndpoint.IsNodeAlive(RegisteredNodes[i]))
                {
                    RegisteredNodes.RemoveAt(i);
                    pruned = true;
                }
            }
            for (int i = CableNodes.Count - 1; i >= 0; i--)
            {
                if (!PowerEndpoint.IsNodeAlive(CableNodes[i]))
                {
                    CableNodes.RemoveAt(i);
                    pruned = true;
                }
            }
            for (int i = ConnectedBatteries.Count - 1; i >= 0; i--)
            {
                if (ConnectedBatteries[i] == null || !IndustrialRaft.Patches.BatteryPowerPatches.IsConnectorInstalled(ConnectedBatteries[i]))
                {
                    ConnectedBatteries.RemoveAt(i);
                    pruned = true;
                }
            }
            for (int i = Links.Count - 1; i >= 0; i--)
            {
                bool invalidBatteryA = Links[i].EndpointA.Kind == PowerEndpointKind.Battery
                    && !IndustrialRaft.Patches.BatteryPowerPatches.IsConnectorInstalled(Links[i].EndpointA.Battery);
                bool invalidBatteryB = Links[i].EndpointB.Kind == PowerEndpointKind.Battery
                    && !IndustrialRaft.Patches.BatteryPowerPatches.IsConnectorInstalled(Links[i].EndpointB.Battery);
                if (!Links[i].EndpointA.IsValid || !Links[i].EndpointB.IsValid || invalidBatteryA || invalidBatteryB)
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

            RecalculatePowerGrid(dt);
        }
    }
}
