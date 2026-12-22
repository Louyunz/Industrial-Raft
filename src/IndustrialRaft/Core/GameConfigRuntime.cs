using IndustrialRaft.Systems.Config;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Core
{
    /// <summary>
    /// 运行时配置桥接器：将纯 C# GameConfigStore 绑定到 AssetResourceLoader 与 BepInEx 日志通道。
    /// </summary>
    public static class GameConfigRuntime
    {
        private static bool _initialized;

        public static void EnsureInitialized()
        {
            if (_initialized)
            {
                return;
            }
            _initialized = true;

            GameConfigStore.ConfigureProviders(
                AssetResourceLoader.ReadAllText,
                LogError,
                LogInfo);

            GameConfigStore.ReloadAll();

            LocalizationStore.ConfigureProviders(
                AssetResourceLoader.ReadAllText,
                LogError,
                LogInfo);

            LocalizationStore.Reload();
        }

        private static void LogError(string message)
        {
            if (IndustrialRaftPlugin.Log != null)
            {
                IndustrialRaftPlugin.Log.LogError(message);
            }
            else
            {
                Debug.LogError(message);
            }
        }

        private static void LogInfo(string message)
        {
            if (IndustrialRaftPlugin.Log != null)
            {
                IndustrialRaftPlugin.Log.LogInfo(message);
            }
        }
    }
}
