using BepInEx.Logging;

namespace IndustrialRaft.Core
{
    /// <summary>
    /// 零内部依赖的全局日志门面：
    /// 由 IndustrialRaftPlugin.Awake 一次性注入 BepInEx ManualLogSource，
    /// 彻底解除 Compat / Utils / Systems / Machines / Client 等下层模块对插件装配入口的反向依赖。
    /// </summary>
    public static class ModLog
    {
        private static ManualLogSource _source;

        public static bool IsInitialized
        {
            get { return _source != null; }
        }

        internal static void Initialize(ManualLogSource source)
        {
            _source = source;
        }

        public static void Info(string message)
        {
            if (_source != null)
            {
                _source.LogInfo(message);
            }
        }

        public static void Warning(string message)
        {
            if (_source != null)
            {
                _source.LogWarning(message);
            }
        }

        public static void Error(string message)
        {
            if (_source != null)
            {
                _source.LogError(message);
            }
        }
    }
}
