using HarmonyLib;
using IndustrialRaft.Patches;
using IndustrialRaft.Systems;
using UnityEngine;

namespace IndustrialRaft.Core
{
    /// <summary>
    /// 服务端/主机逻辑权威模块：
    /// 统一挂载服务端 Harmony 补丁（存档持久化、船体推进），并在非暂停状态下驱动电网、物流传送带与主机网络同步。
    /// </summary>
    public sealed class ServerModule : IServerModule
    {
        public string ModuleName
        {
            get { return "ServerModule"; }
        }

        public void Initialize(IndustrialRaftPlugin plugin, Harmony harmony)
        {
            if (harmony != null)
            {
                harmony.PatchAll(typeof(SaveLoadPatches));
                harmony.PatchAll(typeof(PropulsionPatches));
            }
        }

        public void Tick(float dt)
        {
            // 对齐 raftserver 的 PauseWhenEmpty（Time.timeScale == 0f）与单人暂停状态：暂停期间彻底停止权威模拟
            if (Time.timeScale <= 0f || dt <= 0f)
            {
                return;
            }

            PowerGridPersistence.TickPendingRestore(dt);
            IndustrialNetworkSync.TickHost(dt);
            PowerGridManager.Tick(dt);
            Systems.Logistics.ConveyorNetworkManager.TickServer(dt);
        }

        public void OnSessionCleanup()
        {
        }

        public void Shutdown()
        {
        }
    }
}
