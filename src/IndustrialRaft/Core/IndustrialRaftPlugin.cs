using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using IndustrialRaft.Compat;
using IndustrialRaft.Items;
using IndustrialRaft.Patches;
using IndustrialRaft.Systems;
using IndustrialRaft.UI;
using UnityEngine;

namespace IndustrialRaft.Core
{
    [BepInPlugin(PluginInfo.Guid, PluginInfo.Name, PluginInfo.Version)]
    public class IndustrialRaftPlugin : BaseUnityPlugin
    {
        internal static ManualLogSource Log;
        internal static IndustrialRaftPlugin Instance;

        private Harmony _harmony;
        private ConfigEntry<bool> _enableDebugHotkey;
        private ConfigEntry<KeyCode> _debugPanelKey;
        private ColliderDebugOverlay _colliderDebugOverlay;
        private DebugPanelUI _debugPanelUI;

        private void Awake()
        {
            Instance = this;
            Log = Logger;
            GameConfigRuntime.EnsureInitialized();

            _enableDebugHotkey = Config.Bind(
                "Debug",
                "EnableDebugHotkey",
                true,
                "是否启用调试面板快捷键（默认 F8 打开调试面板：给予物品、碰撞箱调试、冲击帧黑/白分开预览）");

            _debugPanelKey = Config.Bind(
                "Debug",
                "DebugPanelKey",
                KeyCode.F8,
                "打开/关闭 木筏重工 (Industrial Raft) 调试面板的快捷键");

            _colliderDebugOverlay = gameObject.AddComponent<ColliderDebugOverlay>();
            _debugPanelUI = gameObject.AddComponent<DebugPanelUI>();
            _debugPanelUI.Initialize(_colliderDebugOverlay);

            GameReflection.ValidateAll();

            RaftGameFacade.OnSessionCleanup -= HandleSessionCleanup;
            RaftGameFacade.OnSessionCleanup += HandleSessionCleanup;

            _harmony = new Harmony(PluginInfo.Guid);
            _harmony.PatchAll(typeof(ItemRegistrationPatches));
            _harmony.PatchAll(typeof(BatteryPowerPatches));
            _harmony.PatchAll(typeof(SaveLoadPatches));
            _harmony.PatchAll(typeof(NetworkSyncPatches));
            _harmony.PatchAll(typeof(PropulsionPatches));
            _harmony.PatchAll(typeof(ElectricToolPatches));
            _harmony.PatchAll(typeof(RadarCompatPatches));

            // 若 ItemManager 已经提前初始化，立即补注册
            CustomItemRegistry.EnsureRegistered();

            Log.LogInfo(string.Format("{0} v{1} loaded! Press {2} to open debug panel.",
                PluginInfo.Name, PluginInfo.Version, _debugPanelKey.Value));
        }

        private void Update()
        {
            PowerGridPersistence.TickPendingRestore();
            IndustrialNetworkSync.Tick();
            PowerGridManager.Tick();
            Systems.Logistics.ConveyorNetworkManager.Tick();

            if (_enableDebugHotkey == null || !_enableDebugHotkey.Value)
            {
                return;
            }

            if (_debugPanelKey.Value != KeyCode.None && Input.GetKeyDown(_debugPanelKey.Value))
            {
                if (_debugPanelUI != null && CanvasHelper.ActiveMenu == MenuType.None)
                {
                    _debugPanelUI.Toggle();
                }
            }
        }

        private static void HandleSessionCleanup()
        {
            if (Instance != null && Instance._debugPanelUI != null)
            {
                Instance._debugPanelUI.Close();
            }
            if (Instance != null && Instance._colliderDebugOverlay != null)
            {
                Instance._colliderDebugOverlay.SetEnabled(false);
            }
            Machines.CationImpactFrameOverlay.ClearPreview();
            Machines.PhasedArrayRadarNode.ClearStaticCache();
            Machines.RadarTerminalNode.ClearStaticCache();
            Machines.CationCannonNode.ClearStaticCache();
            PowerGridPersistence.ClearPendingRestore();
            IndustrialNetworkSync.ResetSession();
            MachineStateRegistry.Clear();
            Systems.Logistics.ConveyorNetworkManager.ClearAll();
            Systems.Logistics.LogisticsManager.ClearAll();
            PowerGridManager.ClearAll();
        }

        private void OnDestroy()
        {
            RaftGameFacade.OnSessionCleanup -= HandleSessionCleanup;
            HandleSessionCleanup();
            if (_harmony != null)
            {
                _harmony.UnpatchSelf();
            }
        }
    }
}
