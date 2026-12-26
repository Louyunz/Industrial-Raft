using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using IndustrialRaft.Core;
using IndustrialRaft.Utils;
using Steamworks;
using UnityEngine;

namespace IndustrialRaft.Systems
{
    /// <summary>
    /// 房主权威（Host-Authoritative）通用多人联机同步层：
    /// 1. 传输层复用原版 Message_IngameChat（附带不可见魔数前缀），天然兼容 PlayFab P2P、Steam 与 RaftDirectClient，
    ///    并在 ChatManager.Deserialize Prefix 中静默拦截，不会污染聊天栏；
    /// 2. 面向 IStatefulMachine 抽象设计，未来新增任何机器只需实现 IStatefulMachine 并调用 RequestMachineCommand，
    ///    即可自动具备联机指令转发、单机增量状态同步与房主全量快照对齐能力；
    /// 3. 同时统一同步末端电缆连接头（LINK_ADD / LINK_DEL）与电路跳闸复位（BREAKER_RESET）。
    /// </summary>
    public static class IndustrialNetworkSync
    {
        public const string PacketPrefix = "\u0001IRNET|";

        private const float PeriodicSnapshotInterval = 3.0f;
        private const float ClientRequestInitialDelay = 0.8f;
        private const float ClientRequestRetryInterval = 2.0f;
        private const int MaxClientRequestRetries = 5;

        private static float _hostSyncTimer;
        private static bool _clientReceivedSnapshot;
        private static float _clientRequestTimer;
        private static int _clientRequestAttempts;

        public static bool IsHostAuthority
        {
            get
            {
                Raft_Network net = ComponentManager<Raft_Network>.Value;
                if (net == null)
                {
                    return true;
                }
                return Raft_Network.IsHost;
            }
        }

        public static bool HasRemotePlayers()
        {
            if (!IsHostAuthority || Raft_Network.InMenuScene)
            {
                return false;
            }
            Raft_Network net = ComponentManager<Raft_Network>.Value;
            return net != null && net.PlayerCount > 1;
        }

        public static void ResetSession()
        {
            _hostSyncTimer = 0f;
            _clientReceivedSnapshot = false;
            _clientRequestTimer = ClientRequestInitialDelay;
            _clientRequestAttempts = 0;
        }

        public static void Tick()
        {
            float dt = Time.deltaTime;
            if (Raft_Network.IsHost)
            {
                TickHost(dt);
            }
            else
            {
                TickClient(dt);
            }
        }

        public static void TickHost(float dt)
        {
            if (dt <= 0f || Raft_Network.InMenuScene || SaveAndLoad.IsGameLoading)
            {
                return;
            }

            Raft_Network net = ComponentManager<Raft_Network>.Value;
            ChatManager chat = ComponentManager<ChatManager>.Value;
            if (net == null || chat == null || !Raft_Network.IsHost)
            {
                return;
            }

            if (net.PlayerCount > 1)
            {
                _hostSyncTimer += dt;
                if (_hostSyncTimer >= PeriodicSnapshotInterval)
                {
                    _hostSyncTimer = 0f;
                    BroadcastFullSnapshot();
                }
            }
            else
            {
                _hostSyncTimer = 0f;
            }
        }

        public static void TickClient(float dt)
        {
            if (dt <= 0f || Raft_Network.InMenuScene || SaveAndLoad.IsGameLoading)
            {
                return;
            }

            Raft_Network net = ComponentManager<Raft_Network>.Value;
            ChatManager chat = ComponentManager<ChatManager>.Value;
            if (net == null || chat == null || Raft_Network.IsHost)
            {
                return;
            }

            if (!_clientReceivedSnapshot && _clientRequestAttempts < MaxClientRequestRetries)
            {
                _clientRequestTimer -= dt;
                if (_clientRequestTimer <= 0f)
                {
                    _clientRequestAttempts++;
                    _clientRequestTimer = ClientRequestRetryInterval;
                    SendToHost("REQ_SNAP");
                }
            }
        }

        /// <summary>
        /// 通用机器交互入口：房主本地执行并广播最新状态；客机自动将指令转发给房主执行。
        /// </summary>
        public static bool RequestMachineCommand(
            IStatefulMachine machine,
            string command,
            Dictionary<string, string> args,
            out string feedback)
        {
            feedback = string.Empty;
            if (machine == null || !machine.IsPlaced || machine.MachineTransform == null || string.IsNullOrEmpty(command))
            {
                return false;
            }

            if (IsHostAuthority)
            {
                bool changed = machine.ExecuteHostCommand(command, args, out feedback);
                if (changed)
                {
                    PowerGridManager.RecalculatePowerGrid(0f);
                    BroadcastMachineState(machine);
                }
                return changed;
            }

            uint objIdx = MachineStateRegistry.GetBlockObjectIndex(machine.MachineTransform);
            Vector3 pos = PowerGridManager.GetRaftLocalPosition(machine.MachineTransform.position);
            string payload = string.Format(CultureInfo.InvariantCulture,
                "M_CMD|{0}|{1}|{2}|{3}|{4}|{5}|{6}",
                StateCodec.EscapeToken(machine.MachineTypeId),
                objIdx,
                StateCodec.FormatFloat(pos.x),
                StateCodec.FormatFloat(pos.y),
                StateCodec.FormatFloat(pos.z),
                StateCodec.EscapeToken(command),
                StateCodec.EncodeKV(args));
            SendToHost(payload);
            return true;
        }

        /// <summary>
        /// 联机安全的末端连接头接入入口。
        /// </summary>
        public static bool RequestConnectLink(PowerEndpoint a, PowerEndpoint b, out string message)
        {
            if (IsHostAuthority)
            {
                bool ok = PowerGridManager.Connect(a, b, out message);
                if (ok)
                {
                    BroadcastFullSnapshot();
                }
                return ok;
            }

            message = string.Empty;
            if (!a.IsValid || !b.IsValid || a.Equals(b) || !PowerGridManager.AreEndpointsOnSameShip(a, b))
            {
                return false;
            }
            float dist = Vector3.Distance(a.GetWorldCenter(), b.GetWorldCenter());
            if (dist > PowerGridManager.MaxConnectorLength)
            {
                return false;
            }
            List<PowerWireLink> existing = PowerGridManager.GetLinksSnapshot();
            for (int i = 0; i < existing.Count; i++)
            {
                if (existing[i].Connects(a, b))
                {
                    return false;
                }
            }

            string tokenA = PowerGridPersistence.EncodeEndpointToken(a);
            string tokenB = PowerGridPersistence.EncodeEndpointToken(b);
            if (string.IsNullOrEmpty(tokenA) || string.IsNullOrEmpty(tokenB))
            {
                return false;
            }

            SendToHost("LINK_ADD|" + tokenA + "|" + tokenB);
            return true;
        }

        /// <summary>
        /// 联机安全的末端连接头拆除入口，返回本次拆除的连接头数量以便返还物品。
        /// </summary>
        public static int RequestDisconnectAll(PowerEndpoint endpoint)
        {
            if (!endpoint.IsValid)
            {
                return 0;
            }

            if (IsHostAuthority)
            {
                int removed = PowerGridManager.DisconnectAllFrom(endpoint);
                if (removed > 0)
                {
                    BroadcastFullSnapshot();
                }
                return removed;
            }

            int localCount = 0;
            List<PowerWireLink> existing = PowerGridManager.GetLinksSnapshot();
            for (int i = 0; i < existing.Count; i++)
            {
                if (existing[i].Involves(endpoint))
                {
                    localCount++;
                }
            }
            if (localCount <= 0)
            {
                return 0;
            }

            string token = PowerGridPersistence.EncodeEndpointToken(endpoint);
            if (!string.IsNullOrEmpty(token))
            {
                SendToHost("LINK_DEL|" + token);
            }
            return localCount;
        }

        /// <summary>
        /// 联机安全的过载跳闸合闸复位入口。
        /// </summary>
        public static bool RequestBreakerReset(PowerEndpoint endpoint, out string message)
        {
            if (IsHostAuthority)
            {
                bool ok = PowerGridManager.TryResetBreaker(endpoint, out message);
                if (ok && HasRemotePlayers())
                {
                    string epToken = PowerGridPersistence.EncodeEndpointToken(endpoint);
                    if (!string.IsNullOrEmpty(epToken))
                    {
                        BroadcastToClients("BREAKER_CLOSED|" + epToken);
                    }
                }
                BroadcastFullSnapshot();
                return ok;
            }

            string token = PowerGridPersistence.EncodeEndpointToken(endpoint);
            message = string.Empty;
            if (!string.IsNullOrEmpty(token))
            {
                SendToHost("BREAKER_RESET|" + token);
                return true;
            }
            return false;
        }

        /// <summary>
        /// 通知所有客机对称清理被收集网抽料器单件提取的漂浮物（替代原 CollectionNetCleanupPatch 全局补丁）。
        /// </summary>
        public static void BroadcastNetItemExtracted(uint collectorObjectIndex, uint pickupObjectIndex)
        {
            if (!IsHostAuthority || pickupObjectIndex == 0u)
            {
                return;
            }
            BroadcastToClients(string.Format(
                CultureInfo.InvariantCulture,
                "NET_EXT|{0}|{1}",
                collectorObjectIndex,
                pickupObjectIndex));
        }

        /// <summary>
        /// 房主修改原版储物箱（Storage_Small）单个槽位后，实时同步给所有客机，避免开/关箱子覆盖或复制/吞物品。
        /// </summary>
        public static void BroadcastStorageSlot(Storage_Small storage, int slotIndex)
        {
            if (!IsHostAuthority || storage == null || storage.ObjectIndex == 0u || !HasRemotePlayers())
            {
                return;
            }
            List<int> single = new List<int>(1);
            single.Add(slotIndex);
            BroadcastStorageSlots(storage, single);
        }

        /// <summary>
        /// 房主批量修改原版储物箱（Storage_Small）槽位后，通过可靠保序通道实时广播给所有客机。
        /// </summary>
        public static void BroadcastStorageSlots(Storage_Small storage, List<int> slotIndices)
        {
            if (!IsHostAuthority || storage == null || storage.ObjectIndex == 0u || slotIndices == null || slotIndices.Count == 0 || !HasRemotePlayers())
            {
                return;
            }
            Inventory inv = storage.GetInventoryReference();
            if (inv == null || inv.allSlots == null)
            {
                return;
            }

            StringBuilder sb = new StringBuilder(slotIndices.Count * 24);
            HashSet<int> seen = new HashSet<int>();
            int slotCount = inv.allSlots.Count;
            for (int i = 0; i < slotIndices.Count; i++)
            {
                int slotIndex = slotIndices[i];
                if (slotIndex < 0 || slotIndex >= slotCount || !seen.Add(slotIndex))
                {
                    continue;
                }
                if (sb.Length > 0)
                {
                    sb.Append(';');
                }
                Slot slot = inv.allSlots[slotIndex];
                if (slot == null || slot.IsEmpty || slot.itemInstance == null || !slot.itemInstance.Valid || slot.itemInstance.Amount <= 0)
                {
                    sb.Append(slotIndex.ToString(CultureInfo.InvariantCulture));
                    sb.Append(",0,0,0,");
                }
                else
                {
                    string metaB64 = string.IsNullOrEmpty(slot.itemInstance.exclusiveString)
                        ? string.Empty
                        : Convert.ToBase64String(Encoding.UTF8.GetBytes(slot.itemInstance.exclusiveString));
                    sb.Append(slotIndex.ToString(CultureInfo.InvariantCulture));
                    sb.Append(',');
                    sb.Append(slot.itemInstance.UniqueIndex.ToString(CultureInfo.InvariantCulture));
                    sb.Append(',');
                    sb.Append(slot.itemInstance.Amount.ToString(CultureInfo.InvariantCulture));
                    sb.Append(',');
                    sb.Append(slot.itemInstance.Uses.ToString(CultureInfo.InvariantCulture));
                    sb.Append(',');
                    sb.Append(metaB64);
                }
            }

            if (sb.Length > 0)
            {
                BroadcastToClients(string.Format(
                    CultureInfo.InvariantCulture,
                    "STG_SLOTS|{0}|{1}",
                    storage.ObjectIndex,
                    sb.ToString()));
            }
        }

        // =========================================================================
        // 连续点对点传送带联机同步接口
        // =========================================================================
        public static bool RequestCreateConveyorSpan(
            IndustrialRaft.Machines.ConveyorAnchorSpec startSpec,
            IndustrialRaft.Machines.ConveyorAnchorSpec endSpec,
            IndustrialRaft.Systems.Logistics.ConveyorRouteMode routeMode,
            out string message)
        {
            if (IsHostAuthority)
            {
                IndustrialRaft.Machines.ConveyorBeltSpan created;
                bool ok = IndustrialRaft.Systems.Logistics.ConveyorNetworkManager.TryCreateSpan(
                    null, startSpec, endSpec, routeMode, out created, out message);
                if (ok)
                {
                    BroadcastFullSnapshot();
                }
                return ok;
            }

            IndustrialRaft.Systems.Logistics.ConveyorPathResult unusedPath;
            if (!IndustrialRaft.Systems.Logistics.ConveyorNetworkManager.ValidatePlacement(
                startSpec, endSpec, routeMode, out unusedPath, out message))
            {
                return false;
            }

            string id = Guid.NewGuid().ToString("N").Substring(0, 10);
            string payload = string.Format(CultureInfo.InvariantCulture,
                "CONV_ADD|{0}|{1}|{2}|{3}",
                StateCodec.EscapeToken(id),
                startSpec.EncodeToken(),
                endSpec.EncodeToken(),
                (int)routeMode);
            SendToHost(payload);
            message = string.Empty;
            return true;
        }

        public static bool RequestRemoveConveyorSpan(string spanId, List<int> outRefundedItems)
        {
            if (string.IsNullOrEmpty(spanId)) return false;
            if (IsHostAuthority)
            {
                bool ok = IndustrialRaft.Systems.Logistics.ConveyorNetworkManager.RemoveSpan(spanId, outRefundedItems);
                if (ok)
                {
                    BroadcastFullSnapshot();
                }
                return ok;
            }

            IndustrialRaft.Machines.ConveyorBeltSpan local = IndustrialRaft.Systems.Logistics.ConveyorNetworkManager.FindSpanById(spanId);
            if (local != null && outRefundedItems != null)
            {
                local.DrainAllItemsForRefund(outRefundedItems);
            }
            SendToHost("CONV_DEL|" + StateCodec.EscapeToken(spanId));
            return true;
        }

        public static bool RequestConveyorSpanCommand(
            string spanId,
            string command,
            Dictionary<string, string> args,
            out string feedback)
        {
            feedback = string.Empty;
            if (string.IsNullOrEmpty(spanId) || string.IsNullOrEmpty(command)) return false;

            if (IsHostAuthority)
            {
                IndustrialRaft.Machines.ConveyorBeltSpan span = IndustrialRaft.Systems.Logistics.ConveyorNetworkManager.FindSpanById(spanId);
                if (span == null) return false;
                bool ok = span.ExecuteHostCommand(command, args, out feedback);
                if (ok)
                {
                    BroadcastConveyorSpanState(span);
                }
                return ok;
            }

            SendToHost(string.Format(CultureInfo.InvariantCulture,
                "CONV_CMD|{0}|{1}|{2}",
                StateCodec.EscapeToken(spanId),
                StateCodec.EscapeToken(command),
                StateCodec.EncodeKV(args)));
            return true;
        }

        public static void BroadcastConveyorSpanState(IndustrialRaft.Machines.ConveyorBeltSpan span)
        {
            if (!HasRemotePlayers() || span == null) return;
            BroadcastToClients("CONV_STATE|" + span.SerializeStateLine());
        }

        public static void BroadcastTechUnlocked(string techId)
        {
            if (!HasRemotePlayers() || string.IsNullOrEmpty(techId)) return;
            BroadcastToClients("TECH_UNLOCK|" + StateCodec.EscapeToken(techId));
        }

        public static void BroadcastTechSnapshot(List<string> unlockedIds)
        {
            if (!HasRemotePlayers()) return;
            if (unlockedIds == null || unlockedIds.Count == 0)
            {
                BroadcastToClients("TECH_SYNC|");
                return;
            }
            string[] escaped = new string[unlockedIds.Count];
            for (int i = 0; i < unlockedIds.Count; i++)
            {
                escaped[i] = StateCodec.EscapeToken(unlockedIds[i]);
            }
            BroadcastToClients("TECH_SYNC|" + string.Join(",", escaped));
        }

        public static void BroadcastMachineState(IStatefulMachine machine)
        {
            if (!HasRemotePlayers() || machine == null || !machine.IsPlaced || machine.MachineTransform == null)
            {
                return;
            }

            Dictionary<string, string> data = new Dictionary<string, string>(StringComparer.Ordinal);
            machine.WriteState(data);
            uint objIdx = MachineStateRegistry.GetBlockObjectIndex(machine.MachineTransform);
            Vector3 pos = PowerGridManager.GetRaftLocalPosition(machine.MachineTransform.position);

            string payload = string.Format(CultureInfo.InvariantCulture,
                "M_STATE|{0}|{1}|{2}|{3}|{4}|{5}",
                StateCodec.EscapeToken(machine.MachineTypeId),
                objIdx,
                StateCodec.FormatFloat(pos.x),
                StateCodec.FormatFloat(pos.y),
                StateCodec.FormatFloat(pos.z),
                StateCodec.EncodeKV(data));
            BroadcastToClients(payload);
        }

        public static void BroadcastBreakerTripped(PowerEndpoint endpoint)
        {
            if (!HasRemotePlayers() || !endpoint.IsValid)
            {
                return;
            }
            string epToken = PowerGridPersistence.EncodeEndpointToken(endpoint);
            if (!string.IsNullOrEmpty(epToken))
            {
                BroadcastToClients("BREAKER_TRIPPED|" + epToken);
            }
        }

        public static void BroadcastFullSnapshot()
        {
            if (!HasRemotePlayers())
            {
                return;
            }
            string encoded = EncodeSnapshotPayload();
            if (!string.IsNullOrEmpty(encoded))
            {
                BroadcastToClients("FULL_SNAP|" + encoded);
            }
        }

        // =========================================================================
        // 数字存储网络（AE 简化版）原子物品/磁盘联机事务协议
        // =========================================================================

        public static void SendMePut(int reqId, uint driveObjIdx, int itemIndex, int count, string exclusiveString)
        {
            if (IsHostAuthority)
            {
                return;
            }
            string metaB64 = EncodeBase64Utf8(exclusiveString);
            SendToHost(string.Format(
                CultureInfo.InvariantCulture,
                "ME_PUT|{0}|{1}|{2}|{3}|{4}",
                reqId,
                driveObjIdx,
                itemIndex,
                count,
                metaB64));
        }

        public static void SendMePutRefund(ulong targetSteamId, int reqId, int itemIndex, int refundCount, string exclusiveString)
        {
            if (!IsHostAuthority || targetSteamId == 0UL || refundCount <= 0)
            {
                return;
            }
            string metaB64 = EncodeBase64Utf8(exclusiveString);
            SendToPlayer(new Network_UserId(targetSteamId), string.Format(
                CultureInfo.InvariantCulture,
                "ME_PUT_REFUND|{0}|{1}|{2}|{3}",
                reqId,
                itemIndex,
                refundCount,
                metaB64));
        }

        public static void SendMeTake(int reqId, uint driveObjIdx, int itemIndex, int count, string exclusiveString)
        {
            if (IsHostAuthority)
            {
                return;
            }
            string metaB64 = EncodeBase64Utf8(exclusiveString);
            SendToHost(string.Format(
                CultureInfo.InvariantCulture,
                "ME_TAKE|{0}|{1}|{2}|{3}|{4}",
                reqId,
                driveObjIdx,
                itemIndex,
                count,
                metaB64));
        }

        public static void SendMeTakeOk(ulong targetSteamId, int reqId, int itemIndex, int actualCount, string exclusiveString)
        {
            if (!IsHostAuthority || targetSteamId == 0UL)
            {
                return;
            }
            string metaB64 = EncodeBase64Utf8(exclusiveString);
            SendToPlayer(new Network_UserId(targetSteamId), string.Format(
                CultureInfo.InvariantCulture,
                "ME_TAKE_OK|{0}|{1}|{2}|{3}",
                reqId,
                itemIndex,
                actualCount,
                metaB64));
        }

        public static void SendMeDiskPut(uint driveObjIdx, int bayIndex, int tier, string payload)
        {
            if (IsHostAuthority)
            {
                return;
            }
            string payloadB64 = EncodeBase64Utf8(payload);
            SendToHost(string.Format(
                CultureInfo.InvariantCulture,
                "ME_DISK_PUT|{0}|{1}|{2}|{3}",
                driveObjIdx,
                bayIndex,
                tier,
                payloadB64));
        }

        public static void SendMeDiskEject(uint driveObjIdx, int bayIndex)
        {
            if (IsHostAuthority)
            {
                return;
            }
            SendToHost(string.Format(
                CultureInfo.InvariantCulture,
                "ME_DISK_EJECT|{0}|{1}",
                driveObjIdx,
                bayIndex));
        }

        public static void RequestConnectMeFiberLink(
            IndustrialRaft.Systems.DigitalStorage.IMeNetworkNode a,
            IndustrialRaft.Systems.DigitalStorage.IMeNetworkNode b,
            out string message)
        {
            message = string.Empty;
            if (!IndustrialRaft.Systems.DigitalStorage.DigitalStorageNetworkManager.IsNodeAlive(a)
                || !IndustrialRaft.Systems.DigitalStorage.DigitalStorageNetworkManager.IsNodeAlive(b))
            {
                message = LocalizationStore.T("me.toast.fiber_invalid");
                return;
            }
            if (IsHostAuthority)
            {
                string failKey;
                if (IndustrialRaft.Systems.DigitalStorage.DigitalStorageNetworkManager.ConnectFiber(a, b, out failKey))
                {
                    message = LocalizationStore.T("me.toast.fiber_connected");
                    BroadcastFullSnapshot();
                }
                else
                {
                    message = failKey == "me.toast.fiber_too_far"
                        ? LocalizationStore.T(failKey, IndustrialRaft.Systems.DigitalStorage.DigitalStorageNetworkManager.MaxFiberLength)
                        : LocalizationStore.T(failKey);
                }
                return;
            }

            if (!IndustrialRaft.Systems.DigitalStorage.DigitalStorageNetworkManager.AreNodesOnSameShip(a, b))
            {
                message = LocalizationStore.T("me.toast.fiber_cross_ship");
                return;
            }
            float dist = UnityEngine.Vector3.Distance(a.GetMeCableBaseWorldPosition(), b.GetMeCableBaseWorldPosition());
            if (dist > IndustrialRaft.Systems.DigitalStorage.DigitalStorageNetworkManager.MaxFiberLength)
            {
                message = LocalizationStore.T("me.toast.fiber_too_far", IndustrialRaft.Systems.DigitalStorage.DigitalStorageNetworkManager.MaxFiberLength);
                return;
            }
            string tokA = PowerGridPersistence.EncodeMeNodeToken(a);
            string tokB = PowerGridPersistence.EncodeMeNodeToken(b);
            if (string.IsNullOrEmpty(tokA) || string.IsNullOrEmpty(tokB))
            {
                message = LocalizationStore.T("me.toast.fiber_invalid");
                return;
            }
            SendToHost("ME_LINK_ADD|" + tokA + "|" + tokB);
            message = LocalizationStore.T("me.toast.fiber_connected");
        }

        public static void RequestDisconnectMeFiberLinks(IndustrialRaft.Systems.DigitalStorage.IMeNetworkNode node)
        {
            if (!IndustrialRaft.Systems.DigitalStorage.DigitalStorageNetworkManager.IsNodeAlive(node))
            {
                return;
            }
            if (IsHostAuthority)
            {
                if (IndustrialRaft.Systems.DigitalStorage.DigitalStorageNetworkManager.DisconnectAllFiberFrom(node) > 0)
                {
                    BroadcastFullSnapshot();
                }
                return;
            }
            string tok = PowerGridPersistence.EncodeMeNodeToken(node);
            if (!string.IsNullOrEmpty(tok))
            {
                SendToHost("ME_LINK_REM|" + tok);
            }
        }

        public static void SendMeDiskRefund(ulong targetSteamId, int tier, string payload)
        {
            if (!IsHostAuthority || targetSteamId == 0UL)
            {
                return;
            }
            string payloadB64 = EncodeBase64Utf8(payload);
            SendToPlayer(new Network_UserId(targetSteamId), string.Format(
                CultureInfo.InvariantCulture,
                "ME_DISK_REFUND|{0}|{1}",
                tier,
                payloadB64));
        }

        public static void SendFullSnapshotTo(Network_UserId targetId)
        {
            if (!IsHostAuthority)
            {
                return;
            }
            string encoded = EncodeSnapshotPayload();
            if (!string.IsNullOrEmpty(encoded))
            {
                SendToPlayer(targetId, "FULL_SNAP|" + encoded);
            }
        }

        private static string EncodeSnapshotPayload()
        {
            string text = PowerGridPersistence.ExportWorldSnapshotText();
            byte[] bytes = Encoding.UTF8.GetBytes(text);
            return Convert.ToBase64String(bytes);
        }

        /// <summary>
        /// 拦截并处理属于 IndustrialRaft 的自定义网络包；返回 true 表示已消费（不进入聊天栏）。
        /// </summary>
        public static bool TryHandleIncomingPacket(string rawText, Network_UserId remoteId)
        {
            if (string.IsNullOrEmpty(rawText) || !rawText.StartsWith(PacketPrefix, StringComparison.Ordinal))
            {
                return false;
            }

            try
            {
                string body = rawText.Substring(PacketPrefix.Length);
                string[] parts = body.Split('|');
                if (parts.Length == 0)
                {
                    return true;
                }

                string op = parts[0];
                if (op == "REQ_SNAP")
                {
                    if (IsHostAuthority)
                    {
                        SendFullSnapshotTo(remoteId);
                    }
                    return true;
                }

                if (op == "FULL_SNAP" && parts.Length >= 2)
                {
                    if (!IsHostAuthority)
                    {
                        byte[] bytes = Convert.FromBase64String(parts[1]);
                        string snapshotText = Encoding.UTF8.GetString(bytes);
                        int appliedMachines, appliedLinks;
                        bool hasPending;
                        PowerGridPersistence.ApplyWorldSnapshotText(snapshotText, true, out appliedMachines, out appliedLinks, out hasPending);
                        _clientReceivedSnapshot = true;
                    }
                    return true;
                }

                if (op == "M_STATE" && parts.Length >= 7)
                {
                    if (!IsHostAuthority)
                    {
                        string typeId = StateCodec.UnescapeToken(parts[1]);
                        uint objIdx = ParseUInt(parts[2], 0u);
                        Vector3 pos = new Vector3(ParseFloat(parts[3], 0f), ParseFloat(parts[4], 0f), ParseFloat(parts[5], 0f));
                        Dictionary<string, string> data = StateCodec.DecodeKV(parts[6]);

                        IStatefulMachine machine = MachineStateRegistry.FindMachine(typeId, objIdx, pos);
                        if (machine != null)
                        {
                            machine.ApplyState(data);
                            PowerGridPersistence.RecordAppliedMachineKv(machine, parts[6]);
                            PowerGridManager.RecalculatePowerGrid(0f);
                        }
                    }
                    return true;
                }

                if (op == "M_CMD" && parts.Length >= 8)
                {
                    if (IsHostAuthority)
                    {
                        string typeId = StateCodec.UnescapeToken(parts[1]);
                        uint objIdx = ParseUInt(parts[2], 0u);
                        Vector3 pos = new Vector3(ParseFloat(parts[3], 0f), ParseFloat(parts[4], 0f), ParseFloat(parts[5], 0f));
                        string cmd = StateCodec.UnescapeToken(parts[6]);
                        Dictionary<string, string> args = StateCodec.DecodeKV(parts[7]);

                        IStatefulMachine machine = MachineStateRegistry.FindMachine(typeId, objIdx, pos);
                        if (machine != null)
                        {
                            string unusedFeedback;
                            if (machine.ExecuteHostCommand(cmd, args, out unusedFeedback))
                            {
                                PowerGridManager.RecalculatePowerGrid(0f);
                                BroadcastMachineState(machine);
                            }
                        }
                    }
                    return true;
                }

                if (op == "LINK_ADD" && parts.Length >= 3)
                {
                    if (IsHostAuthority)
                    {
                        PowerEndpoint epA, epB;
                        if (PowerGridPersistence.TryDecodeAndResolveEndpoint(parts[1], out epA)
                            && PowerGridPersistence.TryDecodeAndResolveEndpoint(parts[2], out epB))
                        {
                            string unusedMsg;
                            PowerGridManager.Connect(epA, epB, out unusedMsg);
                            BroadcastFullSnapshot();
                        }
                    }
                    return true;
                }

                if (op == "LINK_DEL" && parts.Length >= 2)
                {
                    if (IsHostAuthority)
                    {
                        PowerEndpoint ep;
                        if (PowerGridPersistence.TryDecodeAndResolveEndpoint(parts[1], out ep))
                        {
                            PowerGridManager.DisconnectAllFrom(ep);
                            BroadcastFullSnapshot();
                        }
                    }
                    return true;
                }

                if (op == "BREAKER_RESET" && parts.Length >= 2)
                {
                    if (IsHostAuthority)
                    {
                        PowerEndpoint ep;
                        if (PowerGridPersistence.TryDecodeAndResolveEndpoint(parts[1], out ep))
                        {
                            string unusedMsg;
                            bool ok = PowerGridManager.TryResetBreaker(ep, out unusedMsg);
                            if (ok && HasRemotePlayers())
                            {
                                BroadcastToClients("BREAKER_CLOSED|" + parts[1]);
                            }
                            BroadcastFullSnapshot();
                        }
                    }
                    return true;
                }

                if (op == "BREAKER_CLOSED" && parts.Length >= 2)
                {
                    if (!IsHostAuthority)
                    {
                        PowerEndpoint ep;
                        if (PowerGridPersistence.TryDecodeAndResolveEndpoint(parts[1], out ep))
                        {
                            PowerGridManager.PlayBreakerAudioForEndpoint(ep, "shared_breaker_close.wav", 0.88f);
                        }
                    }
                    return true;
                }

                if (op == "BREAKER_TRIPPED" && parts.Length >= 2)
                {
                    if (!IsHostAuthority)
                    {
                        PowerEndpoint ep;
                        if (PowerGridPersistence.TryDecodeAndResolveEndpoint(parts[1], out ep))
                        {
                            PowerGridManager.PlayBreakerAudioForEndpoint(ep, "shared_breaker_open.wav", 0.90f);
                        }
                    }
                    return true;
                }

                if (op == "CONV_ADD" && parts.Length >= 5)
                {
                    if (IsHostAuthority)
                    {
                        IndustrialRaft.Machines.ConveyorAnchorSpec sSpec, eSpec;
                        if (IndustrialRaft.Machines.ConveyorAnchorSpec.TryDecodeToken(parts[2], out sSpec)
                            && IndustrialRaft.Machines.ConveyorAnchorSpec.TryDecodeToken(parts[3], out eSpec))
                        {
                            int modeInt;
                            int.TryParse(parts[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out modeInt);
                            IndustrialRaft.Machines.ConveyorBeltSpan unusedSpan;
                            string unusedMsg;
                            if (IndustrialRaft.Systems.Logistics.ConveyorNetworkManager.TryCreateSpan(
                                StateCodec.UnescapeToken(parts[1]),
                                sSpec,
                                eSpec,
                                (IndustrialRaft.Systems.Logistics.ConveyorRouteMode)modeInt,
                                out unusedSpan,
                                out unusedMsg))
                            {
                                BroadcastFullSnapshot();
                            }
                        }
                    }
                    return true;
                }

                if (op == "CONV_DEL" && parts.Length >= 2)
                {
                    if (IsHostAuthority)
                    {
                        if (IndustrialRaft.Systems.Logistics.ConveyorNetworkManager.RemoveSpan(StateCodec.UnescapeToken(parts[1]), null))
                        {
                            BroadcastFullSnapshot();
                        }
                    }
                    return true;
                }

                if (op == "CONV_CMD" && parts.Length >= 4)
                {
                    if (IsHostAuthority)
                    {
                        IndustrialRaft.Machines.ConveyorBeltSpan span = IndustrialRaft.Systems.Logistics.ConveyorNetworkManager.FindSpanById(StateCodec.UnescapeToken(parts[1]));
                        if (span != null)
                        {
                            string unusedFb;
                            if (span.ExecuteHostCommand(StateCodec.UnescapeToken(parts[2]), StateCodec.DecodeKV(parts[3]), out unusedFb))
                            {
                                BroadcastConveyorSpanState(span);
                            }
                        }
                    }
                    return true;
                }

                if (op == "TECH_UNLOCK" && parts.Length >= 2)
                {
                    if (!IsHostAuthority)
                    {
                        string tid = StateCodec.UnescapeToken(parts[1]);
                        if (!string.IsNullOrEmpty(tid))
                        {
                            IndustrialRaft.Systems.TechTree.TechTreeRuntime.UnlockTech(tid, false);
                        }
                    }
                    return true;
                }

                if (op == "TECH_SYNC" && parts.Length >= 2)
                {
                    if (!IsHostAuthority)
                    {
                        List<string> ids = new List<string>();
                        if (!string.IsNullOrEmpty(parts[1]))
                        {
                            string[] rawIds = parts[1].Split(',');
                            for (int i = 0; i < rawIds.Length; i++)
                            {
                                string tid = StateCodec.UnescapeToken(rawIds[i]);
                                if (!string.IsNullOrEmpty(tid))
                                {
                                    ids.Add(tid);
                                }
                            }
                        }
                        IndustrialRaft.Systems.TechTree.TechTreeRuntime.ApplyUnlockedFromSnapshot(ids);
                    }
                    return true;
                }

                if (op == "CONV_STATE" && parts.Length >= 9 && parts[1] == "CONVEYOR")
                {
                    if (!IsHostAuthority)
                    {
                        string id = StateCodec.UnescapeToken(parts[2]);
                        IndustrialRaft.Machines.ConveyorBeltSpan span = IndustrialRaft.Systems.Logistics.ConveyorNetworkManager.FindSpanById(id);
                        if (span == null)
                        {
                            IndustrialRaft.Machines.ConveyorAnchorSpec sSpec, eSpec;
                            if (IndustrialRaft.Machines.ConveyorAnchorSpec.TryDecodeToken(parts[3], out sSpec)
                                && IndustrialRaft.Machines.ConveyorAnchorSpec.TryDecodeToken(parts[4], out eSpec))
                            {
                                int modeInt;
                                int.TryParse(parts[5], NumberStyles.Integer, CultureInfo.InvariantCulture, out modeInt);
                                string unusedMsg;
                                IndustrialRaft.Systems.Logistics.ConveyorNetworkManager.TryCreateSpan(
                                    id, sSpec, eSpec, (IndustrialRaft.Systems.Logistics.ConveyorRouteMode)modeInt, out span, out unusedMsg, false);
                            }
                        }
                        if (span != null)
                        {
                            bool paused = parts[6] == "1" || string.Equals(parts[6], "true", StringComparison.OrdinalIgnoreCase);
                            int spd;
                            if (!int.TryParse(parts[7], NumberStyles.Integer, CultureInfo.InvariantCulture, out spd)) spd = 1;
                            span.SetControlState(paused, spd, StateCodec.UnescapeToken(parts[8]));
                        }
                    }
                    return true;
                }

                if (op == "NET_EXT" && parts.Length >= 3)
                {
                    if (!IsHostAuthority)
                    {
                        uint collectorIndex = ParseUInt(parts[1], 0u);
                        uint pickupIndex = ParseUInt(parts[2], 0u);
                        IndustrialRaft.Compat.VanillaCollectionNetAdapter.ApplyClientExtractedItem(collectorIndex, pickupIndex);
                    }
                    return true;
                }

                if (op == "STG_SLOTS" && parts.Length >= 3)
                {
                    if (!IsHostAuthority)
                    {
                        uint storageIndex = ParseUInt(parts[1], 0u);
                        IndustrialRaft.Compat.VanillaInventoryCompat.ApplyClientStorageSlots(storageIndex, parts[2]);
                    }
                    return true;
                }

                if (op == "ME_PUT" && parts.Length >= 6)
                {
                    if (IsHostAuthority)
                    {
                        int reqId = ParseInt(parts[1], 0);
                        uint driveObjIdx = ParseUInt(parts[2], 0u);
                        int itemIndex = ParseInt(parts[3], 0);
                        int count = ParseInt(parts[4], 0);
                        string exclusiveString = DecodeBase64Utf8(parts[5]);
                        IndustrialRaft.Systems.DigitalStorage.DigitalStorageNetworkManager.HandleHostMePut(
                            remoteId.Id, reqId, driveObjIdx, itemIndex, count, exclusiveString);
                    }
                    return true;
                }

                if (op == "ME_PUT_REFUND" && parts.Length >= 5)
                {
                    if (!IsHostAuthority)
                    {
                        int reqId = ParseInt(parts[1], 0);
                        int itemIndex = ParseInt(parts[2], 0);
                        int refundCount = ParseInt(parts[3], 0);
                        string exclusiveString = DecodeBase64Utf8(parts[4]);
                        IndustrialRaft.Systems.DigitalStorage.DigitalStorageNetworkManager.HandleClientMePutRefund(
                            reqId, itemIndex, refundCount, exclusiveString);
                    }
                    return true;
                }

                if (op == "ME_TAKE" && parts.Length >= 6)
                {
                    if (IsHostAuthority)
                    {
                        int reqId = ParseInt(parts[1], 0);
                        uint driveObjIdx = ParseUInt(parts[2], 0u);
                        int itemIndex = ParseInt(parts[3], 0);
                        int count = ParseInt(parts[4], 0);
                        string exclusiveString = DecodeBase64Utf8(parts[5]);
                        IndustrialRaft.Systems.DigitalStorage.DigitalStorageNetworkManager.HandleHostMeTake(
                            remoteId.Id, reqId, driveObjIdx, itemIndex, count, exclusiveString);
                    }
                    return true;
                }

                if (op == "ME_TAKE_OK" && parts.Length >= 5)
                {
                    if (!IsHostAuthority)
                    {
                        int reqId = ParseInt(parts[1], 0);
                        int itemIndex = ParseInt(parts[2], 0);
                        int actualCount = ParseInt(parts[3], 0);
                        string exclusiveString = DecodeBase64Utf8(parts[4]);
                        IndustrialRaft.Systems.DigitalStorage.DigitalStorageNetworkManager.HandleClientMeTakeOk(
                            reqId, itemIndex, actualCount, exclusiveString);
                    }
                    return true;
                }

                if (op == "ME_DISK_PUT" && parts.Length >= 5)
                {
                    if (IsHostAuthority)
                    {
                        uint driveObjIdx = ParseUInt(parts[1], 0u);
                        int bayIndex = ParseInt(parts[2], -1);
                        int tier = ParseInt(parts[3], 0);
                        string payload = DecodeBase64Utf8(parts[4]);
                        IndustrialRaft.Systems.DigitalStorage.DigitalStorageNetworkManager.HandleHostMeDiskPut(
                            remoteId.Id, driveObjIdx, bayIndex, tier, payload);
                    }
                    return true;
                }

                if (op == "ME_DISK_EJECT" && parts.Length >= 3)
                {
                    if (IsHostAuthority)
                    {
                        uint driveObjIdx = ParseUInt(parts[1], 0u);
                        int bayIndex = ParseInt(parts[2], -1);
                        IndustrialRaft.Systems.DigitalStorage.DigitalStorageNetworkManager.HandleHostMeDiskEject(
                            remoteId.Id, driveObjIdx, bayIndex);
                    }
                    return true;
                }

                if (op == "ME_DISK_REFUND" && parts.Length >= 3)
                {
                    if (!IsHostAuthority)
                    {
                        int tier = ParseInt(parts[1], 0);
                        string payload = DecodeBase64Utf8(parts[2]);
                        IndustrialRaft.Systems.DigitalStorage.DigitalStorageNetworkManager.HandleClientMeDiskRefund(
                            tier, payload);
                    }
                    return true;
                }

                if (op == "ME_LINK_ADD" && parts.Length >= 3)
                {
                    if (IsHostAuthority)
                    {
                        IndustrialRaft.Systems.DigitalStorage.IMeNetworkNode nA, nB;
                        if (PowerGridPersistence.TryDecodeAndResolveMeNode(parts[1], out nA)
                            && PowerGridPersistence.TryDecodeAndResolveMeNode(parts[2], out nB))
                        {
                            string failKey;
                            if (IndustrialRaft.Systems.DigitalStorage.DigitalStorageNetworkManager.ConnectFiber(nA, nB, out failKey))
                            {
                                BroadcastFullSnapshot();
                            }
                        }
                    }
                    return true;
                }

                if (op == "ME_LINK_REM" && parts.Length >= 2)
                {
                    if (IsHostAuthority)
                    {
                        IndustrialRaft.Systems.DigitalStorage.IMeNetworkNode node;
                        if (PowerGridPersistence.TryDecodeAndResolveMeNode(parts[1], out node))
                        {
                            if (IndustrialRaft.Systems.DigitalStorage.DigitalStorageNetworkManager.DisconnectAllFiberFrom(node) > 0)
                            {
                                BroadcastFullSnapshot();
                            }
                        }
                    }
                    return true;
                }
            }
            catch (Exception ex)
            {
                ModLog.Warning("[IndustrialRaft] Network packet handling error: " + ex);
            }

            return true;
        }

        private static void SendToHost(string payload)
        {
            Raft_Network net = ComponentManager<Raft_Network>.Value;
            ChatManager chat = ComponentManager<ChatManager>.Value;
            if (net == null || chat == null || Raft_Network.IsHost)
            {
                return;
            }
            Message_IngameChat msg = new Message_IngameChat(
                Messages.Ingame_Chat_Message, chat, net.LocalSteamID, PacketPrefix + payload);
            net.SendP2P(net.HostID, msg, EP2PSend.k_EP2PSendReliable, NetworkChannel.Channel_Game);
        }

        private static void SendToPlayer(Network_UserId targetId, string payload)
        {
            Raft_Network net = ComponentManager<Raft_Network>.Value;
            ChatManager chat = ComponentManager<ChatManager>.Value;
            if (net == null || chat == null)
            {
                return;
            }
            Message_IngameChat msg = new Message_IngameChat(
                Messages.Ingame_Chat_Message, chat, net.LocalSteamID, PacketPrefix + payload);
            net.SendP2P(targetId, msg, EP2PSend.k_EP2PSendReliable, NetworkChannel.Channel_Game);
        }

        private static void BroadcastToClients(string payload)
        {
            Raft_Network net = ComponentManager<Raft_Network>.Value;
            ChatManager chat = ComponentManager<ChatManager>.Value;
            if (net == null || chat == null || !Raft_Network.IsHost || net.PlayerCount <= 1)
            {
                return;
            }
            Message_IngameChat msg = new Message_IngameChat(
                Messages.Ingame_Chat_Message, chat, net.LocalSteamID, PacketPrefix + payload);
            net.RPC(msg, Target.Other, EP2PSend.k_EP2PSendReliable, NetworkChannel.Channel_Game);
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

        private static string EncodeBase64Utf8(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return string.Empty;
            }
            return Convert.ToBase64String(Encoding.UTF8.GetBytes(value));
        }

        private static string DecodeBase64Utf8(string base64)
        {
            if (string.IsNullOrEmpty(base64))
            {
                return string.Empty;
            }
            try
            {
                byte[] bytes = Convert.FromBase64String(base64);
                return Encoding.UTF8.GetString(bytes);
            }
            catch
            {
                return string.Empty;
            }
        }

        private static uint ParseUInt(string s, uint fallback)
        {
            uint v;
            return uint.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out v) ? v : fallback;
        }
    }
}
