using System.Collections.Generic;
using UnityEngine;

namespace IndustrialRaft.Systems
{
    /// <summary>
    /// 统一的可持久化与可联机同步机器接口。
    /// 后续任何新增机器只需实现此接口，并在放置/销毁时向 MachineStateRegistry 注册/注销，即可自动获得：
    /// 1. 随 Raft 世界存档保存与读档恢复（PowerGridPersistence）；
    /// 2. 房主权威的多人联机全量快照下发与单机状态增量同步（IndustrialNetworkSync）；
    /// 3. 客机交互指令自动转发至房主执行并广播结果（RequestMachineCommand）。
    /// </summary>
    public interface IStatefulMachine
    {
        /// <summary>
        /// 机器类型唯一标识（用于存档与网络消息路由，如 "BANK"、"LAMP"、"GEN"、"CRUSHER"）。
        /// 必须全局唯一且跨版本保持不变。
        /// </summary>
        string MachineTypeId { get; }

        /// <summary>
        /// 是否已完成放置（排除 Ghost 预览态）。
        /// </summary>
        bool IsPlaced { get; }

        /// <summary>
        /// 机器根 Transform（用于提取 Block.ObjectIndex 与木筏局部坐标）。
        /// </summary>
        Transform MachineTransform { get; }

        /// <summary>
        /// 将本机需要持久化与同步的状态写入键值表（数值请使用 StateCodec 保持 Culture 无关）。
        /// </summary>
        void WriteState(Dictionary<string, string> data);

        /// <summary>
        /// 从存档或房主权威网络快照中恢复本机状态。
        /// 实现应保证幂等，且不要在内部再次触发网络广播。
        /// </summary>
        void ApplyState(Dictionary<string, string> data);

        /// <summary>
        /// 在房主端权威执行一条来自本地或客机的交互指令（如 "toggle"、"cycle_mode"、"add_fuel"、"cycle_gear"）。
        /// 返回 true 表示本机状态发生了变更，需要立即向客机广播最新状态。
        /// </summary>
        bool ExecuteHostCommand(string command, Dictionary<string, string> args, out string feedback);
    }
}
