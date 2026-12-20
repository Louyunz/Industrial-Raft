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
        private ConfigEntry<KeyCode> _debugColliderOverlayKey;
        private ConfigEntry<KeyCode> _giveTestItemsKey;
        private ColliderDebugOverlay _colliderDebugOverlay;
        private RadarTerminalUI _radarTerminalUI;

        private void Awake()
        {
            Instance = this;
            Log = Logger;

            _enableDebugHotkey = Config.Bind(
                "Debug",
                "EnableDebugHotkey",
                true,
                "是否启用调试快捷键（F8 切换碰撞体与交互体可视化，F7 发放测试套装）");

            _debugColliderOverlayKey = Config.Bind(
                "Debug",
                "DebugColliderOverlayKey",
                KeyCode.F8,
                "切换显示碰撞体与交互体线框调试视图的快捷键");

            _giveTestItemsKey = Config.Bind(
                "Debug",
                "GiveTestItemsKey",
                KeyCode.F7,
                "发放测试用自定义物品与建筑的快捷键");

            _colliderDebugOverlay = gameObject.AddComponent<ColliderDebugOverlay>();
            _radarTerminalUI = gameObject.AddComponent<RadarTerminalUI>();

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

            Log.LogInfo(string.Format("{0} v{1} loaded! Press {2} to toggle collider/interactable overlay, or {3} to receive test items.",
                PluginInfo.Name, PluginInfo.Version, _debugColliderOverlayKey.Value, _giveTestItemsKey.Value));
        }

        private void Update()
        {
            PowerGridPersistence.TickPendingRestore();
            IndustrialNetworkSync.Tick();
            PowerGridManager.Tick();

            if (_enableDebugHotkey == null || !_enableDebugHotkey.Value)
            {
                return;
            }

            if (Input.GetKeyDown(_debugColliderOverlayKey.Value))
            {
                if (_colliderDebugOverlay != null && CanvasHelper.ActiveMenu == MenuType.None)
                {
                    _colliderDebugOverlay.Toggle();
                }
            }
            else if (_giveTestItemsKey.Value != KeyCode.None && Input.GetKeyDown(_giveTestItemsKey.Value))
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

            // 1. 发电、电网与工业建筑
            TryAddWindTurbine(localPlayer.Inventory, 2);
            localPlayer.Inventory.AddItem(PluginInfo.ItemNamePrototypeGenerator, 2);
            localPlayer.Inventory.AddItem(PluginInfo.ItemNamePowerCable, 20);
            localPlayer.Inventory.AddItem(PluginInfo.ItemNameCableConnector, 10);
            localPlayer.Inventory.AddItem(PluginInfo.ItemNameBatteryBank, 2);
            localPlayer.Inventory.AddItem(PluginInfo.ItemNameIndustrialLamp, 2);
            localPlayer.Inventory.AddItem(PluginInfo.ItemNameElectricEngine, 1);
            localPlayer.Inventory.AddItem(PluginInfo.ItemNameToolChargingStation, 1);
            localPlayer.Inventory.AddItem(PluginInfo.ItemNameOreCrusher, 1);
            localPlayer.Inventory.AddItem(PluginInfo.ItemNameOreWasher, 1);
            localPlayer.Inventory.AddItem(PluginInfo.ItemNameChemicalElectrolyzer, 1);
            localPlayer.Inventory.AddItem(PluginInfo.ItemNameElectricArcFurnace, 1);
            localPlayer.Inventory.AddItem(PluginInfo.ItemNamePhasedArrayRadar, 1);
            localPlayer.Inventory.AddItem(PluginInfo.ItemNameCationCannon, 1);

            // 2. 各项工具（工业扳手 + 全套电动工具 + 建造锤 + 箭矢）
            localPlayer.Inventory.AddItem(PluginInfo.ItemNameWrench, 1);
            localPlayer.Inventory.AddItem(PluginInfo.ItemNameElectricKnife, 1);
            localPlayer.Inventory.AddItem(PluginInfo.ItemNameElectricBow, 1);
            localPlayer.Inventory.AddItem(PluginInfo.ItemNameElectricAxe, 1);
            localPlayer.Inventory.AddItem(PluginInfo.ItemNameElectricShovel, 1);
            TryAddVanillaItem(localPlayer.Inventory, "Hammer", 1);
            TryAddVanillaItem(localPlayer.Inventory, "Arrow_Metal", 30);

            // 3. 生存建造与工业合成材料（含矿石倍增测试原矿）
            TryAddVanillaItem(localPlayer.Inventory, "Plank", 60);
            TryAddVanillaItem(localPlayer.Inventory, "Plastic", 60);
            TryAddVanillaItem(localPlayer.Inventory, "Thatch", 40);
            TryAddVanillaItem(localPlayer.Inventory, "Scrap", 40);
            TryAddVanillaItem(localPlayer.Inventory, "MetalIngot", 30);
            TryAddVanillaItem(localPlayer.Inventory, "CopperIngot", 30);
            TryAddVanillaItem(localPlayer.Inventory, "MetalOre", 10);
            TryAddVanillaItem(localPlayer.Inventory, "CopperOre", 10);
            TryAddVanillaItem(localPlayer.Inventory, "TitaniumOre", 10);
            TryAddVanillaItem(localPlayer.Inventory, "Bolt", 20);
            TryAddVanillaItem(localPlayer.Inventory, "Glass", 20);
            TryAddVanillaItem(localPlayer.Inventory, "CircuitBoard", 10);
            TryAddVanillaItem(localPlayer.Inventory, "Battery", 4);
            TryAddVanillaItem(localPlayer.Inventory, "BioFuel", 6);

            RaftGameFacade.ShowToast("已发放生存测试套装：发电/电网、粉碎机与电弧炉、充电站、全套电动工具及原矿材料（背包满将掉落在脚下）", 2, localPlayer);

            Log.LogInfo("[IndustrialRaft] Survival debug kit granted to local player inventory.");
        }

        private static void TryAddVanillaItem(PlayerInventory inv, string uniqueName, int amount)
        {
            if (inv == null || string.IsNullOrEmpty(uniqueName) || amount <= 0)
            {
                return;
            }
            Item_Base item = ItemManager.GetItemByName(uniqueName);
            if (item != null)
            {
                inv.AddItem(item.UniqueName, amount);
            }
        }

        private static void TryAddWindTurbine(PlayerInventory inv, int amount)
        {
            if (inv == null || amount <= 0)
            {
                return;
            }
            System.Collections.Generic.List<Item_Base> all = ItemManager.GetAllItems();
            if (all != null)
            {
                for (int i = 0; i < all.Count; i++)
                {
                    Item_Base item = all[i];
                    if (item == null) continue;
                    if (item.settings_buildable != null && item.settings_buildable.HasBuildablePrefabs)
                    {
                        Block prefab = item.settings_buildable.GetBlockPrefab(DPS.Floor);
                        if (prefab == null) prefab = item.settings_buildable.GetBlockPrefab(0);
                        if (prefab != null && prefab.GetComponentInChildren<WindTurbine>(true) != null)
                        {
                            inv.AddItem(item.UniqueName, amount);
                            return;
                        }
                    }
                    if (!string.IsNullOrEmpty(item.UniqueName)
                        && item.UniqueName.IndexOf("WindTurbine", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        inv.AddItem(item.UniqueName, amount);
                        return;
                    }
                }
            }
        }

        private static void HandleSessionCleanup()
        {
            if (Instance != null && Instance._colliderDebugOverlay != null)
            {
                Instance._colliderDebugOverlay.SetEnabled(false);
            }
            if (Instance != null && Instance._radarTerminalUI != null)
            {
                Instance._radarTerminalUI.Close();
            }
            Machines.PhasedArrayRadarNode.ClearStaticCache();
            Machines.CationCannonNode.ClearStaticCache();
            PowerGridPersistence.ClearPendingRestore();
            IndustrialNetworkSync.ResetSession();
            MachineStateRegistry.Clear();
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
