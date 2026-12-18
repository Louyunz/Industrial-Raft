using HarmonyLib;
using IndustrialRaft.Systems;

namespace IndustrialRaft.Patches
{
    /// <summary>
    /// 拦截 ChatManager.Deserialize 中的 IndustrialRaft 自定义协议包，静默转交给 IndustrialNetworkSync 处理。
    /// </summary>
    [HarmonyPatch]
    internal static class NetworkSyncPatches
    {
        [HarmonyPatch(typeof(ChatManager), "Deserialize")]
        [HarmonyPrefix]
        private static bool ChatManager_Deserialize_Prefix(Message_NetworkBehaviour msg, Network_UserId remoteID, ref bool __result)
        {
            if (msg == null || msg.Type != Messages.Ingame_Chat_Message)
            {
                return true;
            }

            Message_IngameChat chatMsg = msg as Message_IngameChat;
            if (chatMsg != null && IndustrialNetworkSync.TryHandleIncomingPacket(chatMsg.messageText, remoteID))
            {
                __result = true;
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(Helper), "OnLeaveGame")]
        [HarmonyPostfix]
        private static void Helper_OnLeaveGame_Postfix()
        {
            IndustrialNetworkSync.ResetSession();
            MachineStateRegistry.Clear();
        }
    }
}
