using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using IndustrialRaft.Items;
using IndustrialRaft.Patches;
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
        private ConfigEntry<KeyCode> _debugGiveItemsKey;

        private void Awake()
        {
            Instance = this;
            Log = Logger;

            _enableDebugHotkey = Config.Bind(
                "Debug",
                "EnableDebugHotkey",
                true,
                "是否启用调试快捷键（一键发放测试用工业扳手与工业原型电机）");

            _debugGiveItemsKey = Config.Bind(
                "Debug",
                "DebugGiveItemsKey",
                KeyCode.F8,
                "发放测试用自定义物品与建筑的快捷键");

            _harmony = new Harmony(PluginInfo.Guid);
            _harmony.PatchAll(typeof(ItemRegistrationPatches));

            // 若 ItemManager 已经提前初始化，立即补注册
            CustomItemRegistry.EnsureRegistered();

            Log.LogInfo(string.Format("{0} v{1} loaded! Press {2} in-game to receive test items, or craft them directly.",
                PluginInfo.Name, PluginInfo.Version, _debugGiveItemsKey.Value));
        }

        private void Update()
        {
            if (_enableDebugHotkey == null || !_enableDebugHotkey.Value)
            {
                return;
            }

            if (Input.GetKeyDown(_debugGiveItemsKey.Value))
            {
                TryGiveDebugItems();
            }
        }

        private void TryGiveDebugItems()
        {
            if (CanvasHelper.ActiveMenu != MenuType.None)
            {
                return;
            }

            Network_Player localPlayer = ComponentManager<Network_Player>.Value;
            if (localPlayer == null || localPlayer.Inventory == null)
            {
                return;
            }

            CustomItemRegistry.EnsureRegistered();
            localPlayer.Inventory.AddItem(PluginInfo.ItemNameWrench, 1);
            localPlayer.Inventory.AddItem(PluginInfo.ItemNamePrototypeGenerator, 2);

            if (localPlayer.canvas != null && localPlayer.canvas.displayTextManager != null)
            {
                localPlayer.canvas.displayTextManager.ShowText("已发放测试物品：工业扳手 x1、工业原型电机 x2", 2, false, 0);
            }

            Log.LogInfo("[IndustrialRaft] Debug items granted to local player inventory.");
        }

        private void OnDestroy()
        {
            if (_harmony != null)
            {
                _harmony.UnpatchSelf();
            }
        }
    }
}
