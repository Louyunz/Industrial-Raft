using HarmonyLib;

namespace IndustrialRaft.Core
{
    /// <summary>
    /// 服务端 / 客户端运行时模块统一生命周期契约。
    /// </summary>
    public interface IRuntimeModule
    {
        string ModuleName { get; }
        void Initialize(IndustrialRaftPlugin plugin, Harmony harmony);
        void Tick(float dt);
        void OnSessionCleanup();
        void Shutdown();
    }

    /// <summary>
    /// 逻辑权威与服务端持久化/同步模块契约。
    /// </summary>
    public interface IServerModule : IRuntimeModule
    {
    }

    /// <summary>
    /// 表现层、交互、UI/调试面板与本地视觉驱动模块契约。
    /// </summary>
    public interface IClientModule : IRuntimeModule
    {
    }
}
