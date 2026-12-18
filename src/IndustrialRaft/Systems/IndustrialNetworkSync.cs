using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using IndustrialRaft.Core;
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
            if (Raft_Network.InMenuScene || SaveAndLoad.IsGameLoading)
            {
                return;
            }

            Raft_Network net = ComponentManager<Raft_Network>.Value;
            ChatManager chat = ComponentManager<ChatManager>.Value;
            if (net == null || chat == null)
            {
                return;
            }

            if (Raft_Network.IsHost)
            {
                if (net.PlayerCount > 1)
                {
                    _hostSyncTimer += Time.deltaTime;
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
            else if (!_clientReceivedSnapshot && _clientRequestAttempts < MaxClientRequestRetries)
            {
                _clientRequestTimer -= Time.deltaTime;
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
            if (dist > PowerGridManager.MaxConnectorLength)
            {
                message = string.Format("超出末端连接头长度（{0:0.1}m > {1:0}m），请先铺设电缆靠近设备", dist, PowerGridManager.MaxConnectorLength);
                return false;
            }
            List<PowerWireLink> existing = PowerGridManager.GetLinksSnapshot();
            for (int i = 0; i < existing.Count; i++)
            {
                if (existing[i].Connects(a, b))
                {
                    message = "这两个端点之间已经安装了连接头";
                    return false;
                }
            }

            string tokenA = PowerGridPersistence.EncodeEndpointToken(a);
            string tokenB = PowerGridPersistence.EncodeEndpointToken(b);
            if (string.IsNullOrEmpty(tokenA) || string.IsNullOrEmpty(tokenB))
            {
                message = "连接失败：无法编码目标端点";
                return false;
            }

            SendToHost("LINK_ADD|" + tokenA + "|" + tokenB);
            message = string.Format("已接入：{0} ↔ {1}", a.GetDisplayName(), b.GetDisplayName());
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
                BroadcastFullSnapshot();
                return ok;
            }

            string token = PowerGridPersistence.EncodeEndpointToken(endpoint);
            if (!string.IsNullOrEmpty(token))
            {
                SendToHost("BREAKER_RESET|" + token);
                message = "已发送合闸复位请求";
                return true;
            }
            message = "无效的电网节点";
            return false;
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
                            PowerGridManager.TryResetBreaker(ep, out unusedMsg);
                            BroadcastFullSnapshot();
                        }
                    }
                    return true;
                }
            }
            catch (Exception ex)
            {
                if (IndustrialRaftPlugin.Log != null)
                {
                    IndustrialRaftPlugin.Log.LogWarning("[IndustrialRaft] Network packet handling error: " + ex);
                }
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

        private static uint ParseUInt(string s, uint fallback)
        {
            uint v;
            return uint.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out v) ? v : fallback;
        }
    }
}
