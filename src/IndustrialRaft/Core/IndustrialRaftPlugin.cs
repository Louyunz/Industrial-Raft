using System;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using IndustrialRaft.Client;
using IndustrialRaft.Client.Decorators;
using IndustrialRaft.Client.Services;
using IndustrialRaft.Compat;
using IndustrialRaft.Items;
using IndustrialRaft.Patches;
using IndustrialRaft.Systems;
using UnityEngine;
using UnityEngine.Rendering;

namespace IndustrialRaft.Core
{
    /// <summary>
    /// Industrial Raft 唯一装配入口（Bootstrap）：
    /// 1. 在 Awake 阶段一次性解析 RuntimeRole（支持 BepInEx 配置、raftserver RAFT_DEDICATED=1/-dedicated 及通用无头信号）；
    /// 2. 按角色注入 Client 服务或零开销 NullServices，并分组挂载 Shared / Server / Client Harmony 补丁；
    /// 3. Update 仅负责按角色与局内主客机身份分发 ServerModule.Tick / ClientModule.Tick。
    /// </summary>
    [BepInPlugin(PluginInfo.Guid, PluginInfo.Name, PluginInfo.Version)]
    public class IndustrialRaftPlugin : BaseUnityPlugin
    {
        internal static IndustrialRaftPlugin Instance;

        private Harmony _harmony;
        private ConfigEntry<RuntimeRoleConfig> _runtimeRoleConfig;
        private ConfigEntry<KeyCode> _wirelessStorageKeyConfig;
        private IServerModule _serverModule;
        private IClientModule _clientModule;

        public static KeyCode GetWirelessStorageHotkey()
        {
            if (Instance != null && Instance._wirelessStorageKeyConfig != null)
            {
                return Instance._wirelessStorageKeyConfig.Value;
            }
            return KeyCode.G;
        }

        private void Awake()
        {
            Instance = this;
            ModLog.Initialize(Logger);
            GameConfigRuntime.EnsureInitialized();

            _runtimeRoleConfig = Config.Bind(
                "Runtime",
                "Role",
                RuntimeRoleConfig.Auto,
                "运行角色（Auto=自动识别 raftserver/无头服与桌面环境，ServerOnly=强制纯服务端无头模式，ListenHost=桌面房主+客户端，ClientOnly=纯客户端）");

            _wirelessStorageKeyConfig = Config.Bind(
                "DigitalStorage",
                "WirelessTerminalKey",
                KeyCode.G,
                "打开/关闭 无线数字存储终端的快捷键（背包内需携带无线存储终端）");

            RuntimeRoleResolution resolution = RuntimeRoleResolver.Resolve(
                _runtimeRoleConfig.Value,
                Environment.GetEnvironmentVariable(RuntimeRoleResolver.EnvRaftDedicated),
                Environment.GetEnvironmentVariable(RuntimeRoleResolver.EnvServerOnly),
                Environment.GetCommandLineArgs(),
                Application.isBatchMode,
                SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null);

            if (resolution.Role == RuntimeRole.ServerOnly)
            {
                RuntimeServices.Initialize(
                    resolution.Role,
                    resolution.Reason,
                    NullPrefabVisualDecorator.Instance,
                    NullVfxService.Instance,
                    NullAudioService.Instance,
                    NullHudService.Instance);
            }
            else
            {
                RuntimeServices.Initialize(
                    resolution.Role,
                    resolution.Reason,
                    new ClientPrefabVisualDecorator(),
                    new ClientVfxService(),
                    new ClientAudioService(),
                    new ClientHudService());
            }

            GameReflection.ValidateAll();

            RaftGameFacade.OnSessionCleanup -= HandleSessionCleanup;
            RaftGameFacade.OnSessionCleanup += HandleSessionCleanup;

            _harmony = new Harmony(PluginInfo.Guid);

            // 1. Shared 补丁（所有运行角色必挂）
            _harmony.PatchAll(typeof(ItemRegistrationPatches));
            _harmony.PatchAll(typeof(BatteryPowerPatches));
            _harmony.PatchAll(typeof(NetworkSyncPatches));
            _harmony.PatchAll(typeof(RadarCompatPatches));
            _harmony.PatchAll(typeof(InductionCookerSharedPatches));
            _harmony.PatchAll(typeof(GeneEditorSharedPatches));
            _harmony.PatchAll(typeof(DigitalStorageSharedPatches));
            _harmony.PatchAll(typeof(TechTreePatches));
            _harmony.PatchAll(typeof(CollisionConsolidatorPatches));

            // 2. Server 模块（ServerOnly 与 ListenHost 装配）
            if (RuntimeServices.HasServer)
            {
                _serverModule = new ServerModule();
                _serverModule.Initialize(this, _harmony);
            }

            // 3. Client 模块（ListenHost 与 ClientOnly 装配；ServerOnly 下零初始化）
            if (RuntimeServices.HasClient)
            {
                _clientModule = new ClientModule();
                _clientModule.Initialize(this, _harmony);
                _harmony.PatchAll(typeof(DigitalStorageClientPatches));
            }

            // 若 ItemManager 已经提前初始化，立即补注册
            CustomItemRegistry.EnsureRegistered();
            ShipContextCompat.EnsureCrossWorldHooksBound();

            ClientModule clientImpl = _clientModule as ClientModule;
            if (clientImpl != null)
            {
                ModLog.Info(string.Format(
                    "{0} v{1} loaded! Role={2} ({3}). Press {4} to open debug panel.",
                    PluginInfo.Name, PluginInfo.Version, RuntimeServices.Role, RuntimeServices.RoleReason, clientImpl.DebugPanelKey));
            }
            else
            {
                ModLog.Info(string.Format(
                    "{0} v{1} loaded in headless server mode! Role={2} ({3}). Client UI/Audio/VFX disabled.",
                    PluginInfo.Name, PluginInfo.Version, RuntimeServices.Role, RuntimeServices.RoleReason));
            }
        }

        private void Update()
        {
            if (!ShipContextCompat.AreCrossWorldHooksBound)
            {
                ShipContextCompat.EnsureCrossWorldHooksBound();
            }

            float dt = Time.deltaTime;

            if (_serverModule != null && (RuntimeServices.IsServerOnly || RaftGameFacade.IsHost))
            {
                _serverModule.Tick(dt);
            }

            if (_clientModule != null)
            {
                _clientModule.Tick(dt);
            }
        }

        private static void HandleSessionCleanup()
        {
            if (Instance != null)
            {
                if (Instance._clientModule != null)
                {
                    Instance._clientModule.OnSessionCleanup();
                }
                if (Instance._serverModule != null)
                {
                    Instance._serverModule.OnSessionCleanup();
                }
            }

            Machines.PhasedArrayRadarNode.ClearStaticCache();
            Machines.RadarTerminalNode.ClearStaticCache();
            Machines.CationCannonNode.ClearStaticCache();
            Compat.ShipContextCompat.ClearRuntimeCaches();
            Machines.InductionCookerNode.ClearStaticCache();
            PowerGridPersistence.ClearPendingRestore();
            PowerGridPersistence.ClearClientSyncDiffCache();
            Utils.MaterialVisualHelper.ClearCache();
            IndustrialNetworkSync.ResetSession();
            MachineStateRegistry.Clear();
            Systems.Logistics.ConveyorNetworkManager.ClearAll();
            Systems.Logistics.LogisticsManager.ClearAll();
            Systems.Genetics.TransgenicPlantRegistry.ClearAll();
            Systems.DigitalStorage.DigitalStorageNetworkManager.ResetSession();
            PowerGridManager.ClearAll();
        }

        private void OnDestroy()
        {
            RaftGameFacade.OnSessionCleanup -= HandleSessionCleanup;
            HandleSessionCleanup();

            if (_clientModule != null)
            {
                _clientModule.Shutdown();
                _clientModule = null;
            }
            if (_serverModule != null)
            {
                _serverModule.Shutdown();
                _serverModule = null;
            }

            RuntimeServices.ResetToNull();

            if (_harmony != null)
            {
                _harmony.UnpatchSelf();
            }
        }
    }
}
