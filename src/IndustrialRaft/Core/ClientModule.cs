using System;
using System.IO;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using IndustrialRaft.Client;
using IndustrialRaft.Client.Presenters;
using IndustrialRaft.Compat;
using IndustrialRaft.Patches;
using IndustrialRaft.Systems;
using IndustrialRaft.UI;
using UnityEngine;

namespace IndustrialRaft.Core
{
    /// <summary>
    /// 客户端表现与交互模块：
    /// 统一管理调试面板、碰撞箱线框、客户端 Harmony 补丁、
    /// 传送带共享材质 UV 滚动及联机客机插值/快照请求。ServerOnly 角色下整个模块零初始化。
    /// </summary>
    public sealed class ClientModule : IClientModule
    {
        private ConfigEntry<bool> _enableDebugHotkey;
        private ConfigEntry<KeyCode> _debugPanelKey;
        private bool _cheatModeEnabled;
        private ColliderDebugOverlay _colliderDebugOverlay;
        private DebugPanelUI _debugPanelUI;
        private WireConnectionController _wireConnectionController;
        private DigitalFiberConnectionController _digitalFiberConnectionController;
        private DigitalStorageTerminalUI _digitalStorageTerminalUI;

        public string ModuleName
        {
            get { return "ClientModule"; }
        }

        public bool IsCheatModeEnabled
        {
            get { return _cheatModeEnabled; }
        }

        public KeyCode DebugPanelKey
        {
            get { return _debugPanelKey != null ? _debugPanelKey.Value : KeyCode.F7; }
        }

        public void Initialize(IndustrialRaftPlugin plugin, Harmony harmony)
        {
            _cheatModeEnabled = DetectCheatFlagFile();

            if (plugin != null)
            {
                _enableDebugHotkey = plugin.Config.Bind(
                    "Debug",
                    "EnableDebugHotkey",
                    true,
                    "是否启用调试面板快捷键");

                _debugPanelKey = plugin.Config.Bind(
                    "Debug",
                    "DebugPanelKey",
                    KeyCode.F7,
                    "打开/关闭 木筏重工 (Industrial Raft) 调试面板的快捷键");

                if (_cheatModeEnabled)
                {
                    _colliderDebugOverlay = plugin.gameObject.AddComponent<ColliderDebugOverlay>();
                    _debugPanelUI = plugin.gameObject.AddComponent<DebugPanelUI>();
                    _debugPanelUI.Initialize(_colliderDebugOverlay, _debugPanelKey.Value);
                }

                _wireConnectionController = plugin.gameObject.AddComponent<WireConnectionController>();
                _digitalFiberConnectionController = plugin.gameObject.AddComponent<DigitalFiberConnectionController>();
                _digitalStorageTerminalUI = plugin.gameObject.AddComponent<DigitalStorageTerminalUI>();
            }

            if (harmony != null)
            {
                harmony.PatchAll(typeof(ElectricToolPatches));
                harmony.PatchAll(typeof(PropulsionPlacementPatches));
                harmony.PatchAll(typeof(RadarPlacementPreviewPatches));
                harmony.PatchAll(typeof(InductionCookerClientPatches));
                harmony.PatchAll(typeof(GeneEditorClientPatches));
                harmony.PatchAll(typeof(SlopedRoofDoorBuildMenuPatches));
            }
        }

        private static bool DetectCheatFlagFile()
        {
            try
            {
                string asmLocation = Assembly.GetExecutingAssembly().Location;
                string pluginDir = !string.IsNullOrEmpty(asmLocation) ? Path.GetDirectoryName(asmLocation) : null;
                if (!string.IsNullOrEmpty(pluginDir) && File.Exists(Path.Combine(pluginDir, "cheat.txt")))
                {
                    return true;
                }
            }
            catch
            {
            }

            try
            {
                if (!string.IsNullOrEmpty(Paths.ConfigPath) && File.Exists(Path.Combine(Paths.ConfigPath, "cheat.txt")))
                {
                    return true;
                }
            }
            catch
            {
            }

            try
            {
                if (!string.IsNullOrEmpty(Paths.GameRootPath) && File.Exists(Path.Combine(Paths.GameRootPath, "cheat.txt")))
                {
                    return true;
                }
            }
            catch
            {
            }

            return false;
        }

        public void Tick(float dt)
        {
            if (Time.timeScale > 0f && dt > 0f)
            {
                Systems.Logistics.ConveyorNetworkManager.TickClientVisuals(dt);

                // 联机客机不运行 ServerModule.Tick，由 ClientModule 负责快照请求、延迟还原与传送带视觉插值
                if (!RaftGameFacade.IsHost)
                {
                    PowerGridPersistence.TickPendingRestore(dt);
                    IndustrialNetworkSync.TickClient(dt);
                    Systems.Logistics.ConveyorNetworkManager.TickClientInterpolation(dt);
                }
            }

            if (!_cheatModeEnabled || _enableDebugHotkey == null || !_enableDebugHotkey.Value || _debugPanelKey == null)
            {
                return;
            }

            KeyCode key = _debugPanelKey.Value;
            if (key != KeyCode.None && Input.GetKeyDown(key))
            {
                if (_debugPanelUI != null && !RaftGameFacade.IsAnyMenuOpen)
                {
                    _debugPanelUI.SetHotkeyLabel(key);
                    _debugPanelUI.Toggle();
                }
            }
        }

        public void OnSessionCleanup()
        {
            if (_debugPanelUI != null)
            {
                _debugPanelUI.Close();
            }
            if (_digitalStorageTerminalUI != null)
            {
                _digitalStorageTerminalUI.Close();
            }
            if (_colliderDebugOverlay != null)
            {
                _colliderDebugOverlay.SetEnabled(false);
            }
            if (_wireConnectionController != null)
            {
                _wireConnectionController.ResetSession();
            }
            if (_digitalFiberConnectionController != null)
            {
                _digitalFiberConnectionController.ResetSession();
            }
            RuntimeServices.Vfx.ClearImpactFramePreview();
            WaterPipeVisualSyncer.ClearStaticCache();
        }

        public void Shutdown()
        {
            OnSessionCleanup();
        }
    }
}
