using System;

namespace IndustrialRaft.Core
{
    /// <summary>
    /// BepInEx 配置项 Runtime.Role 的可选值（默认 Auto）。
    /// </summary>
    public enum RuntimeRoleConfig
    {
        Auto = 0,
        ServerOnly = 1,
        ListenHost = 2,
        ClientOnly = 3
    }

    /// <summary>
    /// 插件在 Awake 启动期一次性解析出的最终运行角色。
    /// </summary>
    public enum RuntimeRole
    {
        /// <summary>
        /// 无头专用服务器（如 raftserver / -batchmode / -nographics）：仅装配逻辑与同步层，表现/音频/UI 全部使用空实现。
        /// </summary>
        ServerOnly = 0,

        /// <summary>
        /// 桌面端默认模式：始终装配 ClientModule，同时装配 ServerModule 并按局内 Raft_Network.IsHost 动态启停权威 Tick。
        /// </summary>
        ListenHost = 1,

        /// <summary>
        /// 纯联机客机模式：仅装配 ClientModule，不挂载服务端存档/物理推进补丁，不启动 ServerModule.Tick。
        /// </summary>
        ClientOnly = 2
    }

    /// <summary>
    /// 运行角色判定结果（附带判定依据，便于启动日志排障）。
    /// </summary>
    public struct RuntimeRoleResolution
    {
        public RuntimeRole Role;
        public string Reason;

        public RuntimeRoleResolution(RuntimeRole role, string reason)
        {
            Role = role;
            Reason = reason;
        }
    }

    /// <summary>
    /// 纯 C# 运行角色判定器（零 Unity 依赖，可在单元测试中直接验证所有优先级规则）。
    /// </summary>
    public static class RuntimeRoleResolver
    {
        public const string EnvRaftDedicated = "RAFT_DEDICATED";
        public const string EnvServerOnly = "INDUSTRIAL_RAFT_SERVER_ONLY";

        public static RuntimeRoleResolution Resolve(
            RuntimeRoleConfig configured,
            string raftDedicatedEnv,
            string serverOnlyEnv,
            string[] commandLineArgs,
            bool isBatchMode,
            bool isNullGraphicsDevice)
        {
            // 1. BepInEx 配置显式指定优先
            if (configured == RuntimeRoleConfig.ServerOnly)
            {
                return new RuntimeRoleResolution(RuntimeRole.ServerOnly, "Config=ServerOnly");
            }
            if (configured == RuntimeRoleConfig.ListenHost)
            {
                return new RuntimeRoleResolution(RuntimeRole.ListenHost, "Config=ListenHost");
            }
            if (configured == RuntimeRoleConfig.ClientOnly)
            {
                return new RuntimeRoleResolution(RuntimeRole.ClientOnly, "Config=ClientOnly");
            }

            // 2. Auto 最高优先级：检测 raftserver 激活信号（RAFT_DEDICATED=1 或 -dedicated）
            if (IsTruthyEnvValue(raftDedicatedEnv))
            {
                return new RuntimeRoleResolution(RuntimeRole.ServerOnly, "Env:" + EnvRaftDedicated + "=" + raftDedicatedEnv.Trim());
            }

            string matchedArg;
            if (HasAnyFlag(commandLineArgs, new string[] { "-dedicated", "--dedicated" }, out matchedArg))
            {
                return new RuntimeRoleResolution(RuntimeRole.ServerOnly, "Arg:" + matchedArg);
            }

            // 3. Auto 次优先级：通用无头服信号
            if (IsTruthyEnvValue(serverOnlyEnv))
            {
                return new RuntimeRoleResolution(RuntimeRole.ServerOnly, "Env:" + EnvServerOnly + "=" + serverOnlyEnv.Trim());
            }

            if (HasAnyFlag(
                commandLineArgs,
                new string[] { "-batchmode", "--batchmode", "-nographics", "--nographics", "-headless", "--headless" },
                out matchedArg))
            {
                return new RuntimeRoleResolution(RuntimeRole.ServerOnly, "Arg:" + matchedArg);
            }

            if (isBatchMode)
            {
                return new RuntimeRoleResolution(RuntimeRole.ServerOnly, "Unity:Application.isBatchMode");
            }

            if (isNullGraphicsDevice)
            {
                return new RuntimeRoleResolution(RuntimeRole.ServerOnly, "Unity:GraphicsDeviceType.Null");
            }

            // 4. 其余桌面环境：默认 ListenHost（局内按 IsHost 动态启停 ServerModule.Tick）
            return new RuntimeRoleResolution(RuntimeRole.ListenHost, "DesktopDefault");
        }

        public static bool IsTruthyEnvValue(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return false;
            }
            string trimmed = value.Trim();
            return string.Equals(trimmed, "1", StringComparison.OrdinalIgnoreCase)
                || string.Equals(trimmed, "true", StringComparison.OrdinalIgnoreCase)
                || string.Equals(trimmed, "yes", StringComparison.OrdinalIgnoreCase);
        }

        private static bool HasAnyFlag(string[] args, string[] flags, out string matched)
        {
            matched = null;
            if (args == null || flags == null)
            {
                return false;
            }

            for (int i = 0; i < args.Length; i++)
            {
                string arg = args[i];
                if (string.IsNullOrEmpty(arg))
                {
                    continue;
                }
                string trimmed = arg.Trim();
                for (int j = 0; j < flags.Length; j++)
                {
                    if (string.Equals(trimmed, flags[j], StringComparison.OrdinalIgnoreCase))
                    {
                        matched = flags[j];
                        return true;
                    }
                }
            }
            return false;
        }
    }
}
