using HarmonyLib;
using IndustrialRaft.Systems;

namespace IndustrialRaft.Patches
{
    /// <summary>
    /// 挂接 Raft 原版 SaveAndLoad 生命周期，在世界保存与读档时自动持久化/恢复工业电网状态。
    /// </summary>
    [HarmonyPatch]
    internal static class SaveLoadPatches
    {
        [HarmonyPatch(typeof(SaveAndLoad), "SaveWorld")]
        [HarmonyPostfix]
        private static void SaveAndLoad_SaveWorld_Postfix()
        {
            PowerGridPersistence.SaveCurrentWorldState();
        }

        [HarmonyPatch(typeof(SaveAndLoad), "RestoreRGDGame")]
        [HarmonyPrefix]
        private static void SaveAndLoad_RestoreRGDGame_Prefix()
        {
            PowerGridPersistence.ClearPendingRestore();
            PowerGridPersistence.ClearClientSyncDiffCache();
            IndustrialRaft.Utils.MaterialVisualHelper.ClearCache();
            IndustrialNetworkSync.ResetSession();
            MachineStateRegistry.Clear();
            IndustrialRaft.Systems.DigitalStorage.DigitalStorageNetworkManager.ResetSession();
            PowerGridManager.ClearAll();
        }

        [HarmonyPatch(typeof(SaveAndLoad), "RestoreRGDGame")]
        [HarmonyPostfix]
        private static void SaveAndLoad_RestoreRGDGame_Postfix()
        {
            PowerGridPersistence.RestoreCurrentWorldState();
            Systems.Logistics.ConveyorNetworkManager.EnsureAllStorageMountQuads();
        }
    }
}
