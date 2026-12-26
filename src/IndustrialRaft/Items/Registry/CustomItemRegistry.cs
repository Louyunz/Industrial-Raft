using System;
using System.Collections.Generic;
using IndustrialRaft.Compat;
using IndustrialRaft.Core;
using IndustrialRaft.Machines;
using IndustrialRaft.Systems;
using IndustrialRaft.Systems.Config;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Items
{
    /// <summary>
    /// 自定义物品与建筑注册中心：
    /// 负责创建、缓存并将自定义 Item_Base 注入到 ItemManager.allAvailableItems 中。
    /// </summary>
    public static partial class CustomItemRegistry
    {
        private static GameObject _prefabVault;
        private static Item_Base _wrenchItem;
        private static Item_Base _generatorItem;
        private static Item_Base _powerCableItem;
        private static Item_Base _cableConnectorItem;
        private static Item_Base _batteryBankItem;
        private static Item_Base _industrialLampItem;
        private static Item_Base _electricEngineItem;
        private static Item_Base _electricKnifeItem;
        private static Item_Base _electricBowItem;
        private static Item_Base _electricAxeItem;
        private static Item_Base _electricShovelItem;
        private static Item_Base _toolChargingStationItem;
        private static Item_Base _metalDustItem;
        private static Item_Base _copperDustItem;
        private static Item_Base _titaniumDustItem;
        private static Item_Base _oreCrusherItem;
        private static Item_Base _electricArcFurnaceItem;
        private static Item_Base _purifiedMetalDustItem;
        private static Item_Base _purifiedCopperDustItem;
        private static Item_Base _purifiedTitaniumDustItem;
        private static Item_Base _oreWasherItem;
        private static Item_Base _electrolyticMetalCrystalItem;
        private static Item_Base _electrolyticCopperCrystalItem;
        private static Item_Base _spongeTitaniumCrystalItem;
        private static Item_Base _chemicalElectrolyzerItem;
        private static Item_Base _phasedArrayRadarItem;
        private static Item_Base _cationCannonItem;
        private static Item_Base _radarTerminalItem;
        private static Item_Base _conveyorBeltItem;
        private static Item_Base _conveyorSplitterItem;
        private static Item_Base _storageHopperItem;
        private static Item_Base _smallSprinklerItem;
        private static Item_Base _inductionCookerItem;
        private static Item_Base _multimeterItem;
        private static Item_Base _capacitorBankItem;
        private static Item_Base _ejectionSeatItem;
        private static Item_Base _geneEditorItem;
        private static Item_Base _geneDataDiskItem;
        private static Item_Base _supercomputerItem;
        private static Item_Base _advancedChipItem;
        private static Item_Base _windTurbineItem;
        private static Item_Base _solarPanelItem;
        private static Item_Base _biofuelTurbineItem;
        private static Item_Base _industrialDesalinatorItem;
        private static Item_Base _waterTankItem;
        private static Item_Base _trashCompactorItem;
        private static Item_Base _droneTradingStationItem;
        private static Item_Base _autoAssemblerItem;
        private static Item_Base _netExtractorItem;
        private static Item_Base _farmBotStationItem;
        private static Item_Base _farmFenceBeaconItem;
        private static Item_Base _shallowMiningPlatformItem;
        private static Item_Base _deepMiningPlatformItem;
        private static Item_Base _miningDrillBitItem;
        private static Item_Base _biofuelFactoryItem;
        private static Item_Base _slopedRoofDoorItem;
        private static Item_Base _slopedRoofDoorTallItem;
        private static Item_Base _digitalStorageDriveItem;
        private static Item_Base _digitalStorageBusItem;
        private static Item_Base _storageDisk1KItem;
        private static Item_Base _storageDisk4KItem;
        private static Item_Base _storageDisk16KItem;
        private static Item_Base _wirelessStorageTerminalItem;
        private static Item_Base _digitalStorageTerminalItem;
        private static Item_Base _digitalStorageWirelessApItem;
        private static Item_Base _digitalDataCableItem;
        private static Item_Base _digitalFiberConnectorItem;
        private static bool _initialized;

        private static void RegisterPlacementTemplate(int uniqueIndex, Item_Base templateItem)
        {
            ItemRegistryCompat.RegisterPlacementTemplate(uniqueIndex, templateItem);
        }

        public static bool TryGetPlacementTemplates(Item_Base customItem, out List<Item_Base> templateItems)
        {
            return ItemRegistryCompat.TryGetPlacementTemplates(customItem, out templateItems);
        }

        public static Item_Base WrenchItem
        {
            get { return _wrenchItem; }
        }

        public static Item_Base GeneratorItem
        {
            get { return _generatorItem; }
        }

        public static Item_Base PowerCableItem
        {
            get { return _powerCableItem; }
        }

        public static Item_Base CableConnectorItem
        {
            get { return _cableConnectorItem; }
        }

        public static Item_Base BatteryBankItem
        {
            get { return _batteryBankItem; }
        }

        public static Item_Base IndustrialLampItem
        {
            get { return _industrialLampItem; }
        }

        public static Item_Base ElectricEngineItem
        {
            get { return _electricEngineItem; }
        }

        public static Item_Base ElectricKnifeItem
        {
            get { return _electricKnifeItem; }
        }

        public static Item_Base ElectricBowItem
        {
            get { return _electricBowItem; }
        }

        public static Item_Base ElectricAxeItem
        {
            get { return _electricAxeItem; }
        }

        public static Item_Base ElectricShovelItem
        {
            get { return _electricShovelItem; }
        }

        public static Item_Base ToolChargingStationItem
        {
            get { return _toolChargingStationItem; }
        }

        public static Item_Base MetalDustItem
        {
            get { return _metalDustItem; }
        }

        public static Item_Base CopperDustItem
        {
            get { return _copperDustItem; }
        }

        public static Item_Base TitaniumDustItem
        {
            get { return _titaniumDustItem; }
        }

        public static Item_Base OreCrusherItem
        {
            get { return _oreCrusherItem; }
        }

        public static Item_Base ElectricArcFurnaceItem
        {
            get { return _electricArcFurnaceItem; }
        }

        public static Item_Base PurifiedMetalDustItem
        {
            get { return _purifiedMetalDustItem; }
        }

        public static Item_Base PurifiedCopperDustItem
        {
            get { return _purifiedCopperDustItem; }
        }

        public static Item_Base PurifiedTitaniumDustItem
        {
            get { return _purifiedTitaniumDustItem; }
        }

        public static Item_Base OreWasherItem
        {
            get { return _oreWasherItem; }
        }

        public static Item_Base ElectrolyticMetalCrystalItem
        {
            get { return _electrolyticMetalCrystalItem; }
        }

        public static Item_Base ElectrolyticCopperCrystalItem
        {
            get { return _electrolyticCopperCrystalItem; }
        }

        public static Item_Base SpongeTitaniumCrystalItem
        {
            get { return _spongeTitaniumCrystalItem; }
        }

        public static Item_Base ChemicalElectrolyzerItem
        {
            get { return _chemicalElectrolyzerItem; }
        }

        public static Item_Base PhasedArrayRadarItem
        {
            get { return _phasedArrayRadarItem; }
        }

        public static Item_Base CationCannonItem
        {
            get { return _cationCannonItem; }
        }

        public static Item_Base RadarTerminalItem
        {
            get { return _radarTerminalItem; }
        }

        public static Item_Base ConveyorBeltItem
        {
            get { return _conveyorBeltItem; }
        }

        public static Item_Base ConveyorSplitterItem
        {
            get { return _conveyorSplitterItem; }
        }

        public static Item_Base StorageHopperItem
        {
            get { return _storageHopperItem; }
        }

        public static Item_Base SmallSprinklerItem
        {
            get { return _smallSprinklerItem; }
        }

        public static Item_Base InductionCookerItem
        {
            get { return _inductionCookerItem; }
        }

        public static Item_Base MultimeterItem
        {
            get { return _multimeterItem; }
        }

        public static Item_Base CapacitorBankItem
        {
            get { return _capacitorBankItem; }
        }

        public static Item_Base EjectionSeatItem
        {
            get { return _ejectionSeatItem; }
        }

        public static Item_Base GeneEditorItem
        {
            get { return _geneEditorItem; }
        }

        public static Item_Base GeneDataDiskItem
        {
            get { return _geneDataDiskItem; }
        }

        public static Item_Base SupercomputerItem
        {
            get { return _supercomputerItem; }
        }

        public static Item_Base AdvancedChipItem
        {
            get { return _advancedChipItem; }
        }

        public static Item_Base IndustrialDesalinatorItem
        {
            get { return _industrialDesalinatorItem; }
        }

        public static Item_Base WaterTankItem
        {
            get { return _waterTankItem; }
        }

        public static Item_Base WindTurbineItem
        {
            get { return _windTurbineItem; }
        }

        public static Item_Base SolarPanelItem
        {
            get { return _solarPanelItem; }
        }

        public static Item_Base BiofuelTurbineItem
        {
            get { return _biofuelTurbineItem; }
        }

        public static Item_Base TrashCompactorItem
        {
            get { return _trashCompactorItem; }
        }

        public static Item_Base DroneTradingStationItem
        {
            get { return _droneTradingStationItem; }
        }

        public static Item_Base AutoAssemblerItem
        {
            get { return _autoAssemblerItem; }
        }

        public static Item_Base NetExtractorItem
        {
            get { return _netExtractorItem; }
        }

        public static Item_Base FarmBotStationItem
        {
            get { return _farmBotStationItem; }
        }

        public static Item_Base FarmFenceBeaconItem
        {
            get { return _farmFenceBeaconItem; }
        }

        public static Item_Base BiofuelFactoryItem
        {
            get { return _biofuelFactoryItem; }
        }

        public static Item_Base SlopedRoofDoorItem
        {
            get { return _slopedRoofDoorItem; }
        }

        public static Item_Base SlopedRoofDoorTallItem
        {
            get { return _slopedRoofDoorTallItem; }
        }

        public static Item_Base DigitalStorageDriveItem
        {
            get { return _digitalStorageDriveItem; }
        }

        public static Item_Base DigitalStorageBusItem
        {
            get { return _digitalStorageBusItem; }
        }

        public static Item_Base StorageDisk1KItem
        {
            get { return _storageDisk1KItem; }
        }

        public static Item_Base StorageDisk4KItem
        {
            get { return _storageDisk4KItem; }
        }

        public static Item_Base StorageDisk16KItem
        {
            get { return _storageDisk16KItem; }
        }

        public static Item_Base WirelessStorageTerminalItem
        {
            get { return _wirelessStorageTerminalItem; }
        }

        public static Item_Base DigitalStorageTerminalItem
        {
            get { return _digitalStorageTerminalItem; }
        }

        public static Item_Base DigitalStorageWirelessApItem
        {
            get { return _digitalStorageWirelessApItem; }
        }

        public static Item_Base DigitalDataCableItem
        {
            get { return _digitalDataCableItem; }
        }

        public static Item_Base DigitalFiberConnectorItem
        {
            get { return _digitalFiberConnectorItem; }
        }

        public static void EnsureRegistered()
        {
            GameConfigRuntime.EnsureInitialized();

            List<Item_Base> allItems = ItemRegistryCompat.GetAllAvailableItems();
            if (allItems == null || allItems.Count == 0)
            {
                return;
            }

            if (!_initialized)
            {
                CreateCustomItems(allItems);
                _initialized = true;
            }

            Item_Base[] registeredItems = GetAllCustomItems();
            for (int i = 0; i < registeredItems.Length; i++)
            {
                InjectItemIfMissing(allItems, registeredItems[i]);
            }
            RefreshLocalization();
            OreProcessingRecipes.ValidateItemReferences();
        }

        public static Item_Base[] GetAllCustomItems()
        {
            return new Item_Base[]
            {
                _wrenchItem,
                _generatorItem,
                _powerCableItem,
                _cableConnectorItem,
                _batteryBankItem,
                _industrialLampItem,
                _electricEngineItem,
                _electricKnifeItem,
                _electricBowItem,
                _electricAxeItem,
                _electricShovelItem,
                _toolChargingStationItem,
                _metalDustItem,
                _copperDustItem,
                _titaniumDustItem,
                _oreCrusherItem,
                _electricArcFurnaceItem,
                _purifiedMetalDustItem,
                _purifiedCopperDustItem,
                _purifiedTitaniumDustItem,
                _oreWasherItem,
                _electrolyticMetalCrystalItem,
                _electrolyticCopperCrystalItem,
                _spongeTitaniumCrystalItem,
                _chemicalElectrolyzerItem,
                _phasedArrayRadarItem,
                _cationCannonItem,
                _radarTerminalItem,
                _conveyorBeltItem,
                _conveyorSplitterItem,
                _storageHopperItem,
                _smallSprinklerItem,
                _inductionCookerItem,
                _multimeterItem,
                _capacitorBankItem,
                _ejectionSeatItem,
                _geneEditorItem,
                _geneDataDiskItem,
                _supercomputerItem,
                _advancedChipItem,
                _windTurbineItem,
                _solarPanelItem,
                _biofuelTurbineItem,
                _industrialDesalinatorItem,
                _waterTankItem,
                _trashCompactorItem,
                _droneTradingStationItem,
                _autoAssemblerItem,
                _netExtractorItem,
                _farmBotStationItem,
                _farmFenceBeaconItem,
                _shallowMiningPlatformItem,
                _deepMiningPlatformItem,
                _miningDrillBitItem,
                _biofuelFactoryItem,
                _slopedRoofDoorItem,
                _slopedRoofDoorTallItem,
                _digitalStorageDriveItem,
                _digitalStorageBusItem,
                _storageDisk1KItem,
                _storageDisk4KItem,
                _storageDisk16KItem,
                _wirelessStorageTerminalItem,
                _digitalStorageTerminalItem,
                _digitalStorageWirelessApItem,
                _digitalDataCableItem,
                _digitalFiberConnectorItem
            };
        }

        private static void InjectItemIfMissing(List<Item_Base> list, Item_Base item)
        {
            ItemRegistryCompat.ValidateAndInjectItem(list, item);
        }

        private static void EnsurePrefabVault()
        {
            if (_prefabVault != null)
            {
                return;
            }
            _prefabVault = new GameObject("IndustrialRaft_PrefabVault");
            _prefabVault.SetActive(false);
            UnityEngine.Object.DontDestroyOnLoad(_prefabVault);
        }

        private static Item_Base FindVanillaItem(List<Item_Base> allItems, string uniqueName)
        {
            return ItemRegistryCompat.FindVanillaItem(allItems, uniqueName);
        }

        private static Block FindCleanPlaceableTemplate(List<Item_Base> allItems, out Item_Base templateItem)
        {
            return ItemRegistryCompat.FindCleanPlaceableTemplate(allItems, out templateItem);
        }

        private static Block FindWallPlaceableTemplate(List<Item_Base> allItems, out Item_Base templateItem)
        {
            return ItemRegistryCompat.FindWallPlaceableTemplate(allItems, out templateItem);
        }

        private static void CreateCustomItems(List<Item_Base> allItems)
        {
            System.Diagnostics.Stopwatch totalSw = System.Diagnostics.Stopwatch.StartNew();
            ObjMeshLoader.ResetStartupProfilingStats();
            ProceduralAssetFactory.ResetStartupProfilingStats();
            IndustrialRaft.Client.Decorators.PrefabVisualBatchOptimizer.ResetStats();

            EnsurePrefabVault();

            _wrenchItem = BuildWrenchItem(allItems);
            _generatorItem = BuildPrototypeGeneratorItem(allItems);
            _powerCableItem = BuildPowerCableItem(allItems);
            _cableConnectorItem = BuildCableConnectorItem(allItems);
            _batteryBankItem = BuildBatteryBankItem(allItems);
            _industrialLampItem = BuildIndustrialLampItem(allItems);
            _electricEngineItem = BuildElectricEngineItem(allItems);

            _electricKnifeItem = ElectricToolSystem.BuildElectricToolItem(
                allItems, ElectricToolKind.Knife,
                PluginInfo.ItemIndexElectricKnife, PluginInfo.ItemNameElectricKnife,
                "电动高频刀",
                "高效率电动近战与劈砍工具（高伤害、快攻速、广攻击距离，可砍断任务藤蔓）。使用时消耗电量，耗尽不损毁，可放入工具充电站或按 R 消耗背包电池充电。",
                new[] { "Machete" },
                BuildConfiguredRecipe(allItems, PluginInfo.ItemNameElectricKnife));

            _electricBowItem = ElectricToolSystem.BuildElectricToolItem(
                allItems, ElectricToolKind.Bow,
                PluginInfo.ItemIndexElectricBow, PluginInfo.ItemNameElectricBow,
                "电磁复合弓",
                "高效率电动助推复合弓（2.6 倍蓄力速度、1.45 倍高初速弹道）。使用时消耗电量与箭矢，耗尽不损毁，可放入工具充电站或按 R 用电池充电。",
                new[] { "Bow" },
                BuildConfiguredRecipe(allItems, PluginInfo.ItemNameElectricBow));

            _electricAxeItem = ElectricToolSystem.BuildElectricToolItem(
                allItems, ElectricToolKind.Axe,
                PluginInfo.ItemIndexElectricAxe, PluginInfo.ItemNameElectricAxe,
                "电动链锯斧",
                "高效率电动伐木与拆解斧（4.4 倍速拆除建筑、双倍砍树效率）。使用时消耗电量，耗尽不损毁，可放入工具充电站或按 R 用电池充电。",
                new[] { "Axe", "Axe_Stone" },
                BuildConfiguredRecipe(allItems, PluginInfo.ItemNameElectricAxe));

            _electricShovelItem = ElectricToolSystem.BuildElectricToolItem(
                allItems, ElectricToolKind.Shovel,
                PluginInfo.ItemIndexElectricShovel, PluginInfo.ItemNameElectricShovel,
                "电动震动铲",
                "高效率电动挖掘铲（3 倍速挖土堆、双倍挖宝进度、更长作业距离）。使用时消耗电量，耗尽不损毁，可放入工具充电站或按 R 用电池充电。",
                new[] { "Shovel" },
                BuildConfiguredRecipe(allItems, PluginInfo.ItemNameElectricShovel));

            _toolChargingStationItem = BuildToolChargingStationItem(allItems);

            _metalDustItem = BuildOreDustItem(
                allItems,
                PluginInfo.ItemIndexMetalDust, PluginInfo.ItemNameMetalDust,
                "IR/Item/MetalDust", "金属矿粉",
                "原金属矿经工业粉碎机研磨而成的精细金属矿粉。放入工业电弧炉即可高效冶炼为金属锭（1 份原矿 → 2 份矿粉 → 2 块金属锭）。");

            _copperDustItem = BuildOreDustItem(
                allItems,
                PluginInfo.ItemIndexCopperDust, PluginInfo.ItemNameCopperDust,
                "IR/Item/CopperDust", "铜矿粉",
                "原铜矿经工业粉碎机研磨而成的精细铜矿粉。放入工业电弧炉即可高效冶炼为铜锭（1 份原矿 → 2 份矿粉 → 2 块铜锭）。");

            _titaniumDustItem = BuildOreDustItem(
                allItems,
                PluginInfo.ItemIndexTitaniumDust, PluginInfo.ItemNameTitaniumDust,
                "IR/Item/TitaniumDust", "钛矿粉",
                "原钛矿经工业粉碎机研磨而成的精细钛矿粉。放入工业电弧炉即可高效冶炼为钛锭（1 份原矿 → 2 份矿粉 → 2 块钛锭）。");

            _oreCrusherItem = BuildOreCrusherItem(allItems);
            _electricArcFurnaceItem = BuildElectricArcFurnaceItem(allItems);

            _purifiedMetalDustItem = BuildOreDustItem(
                allItems,
                PluginInfo.ItemIndexPurifiedMetalDust, PluginInfo.ItemNamePurifiedMetalDust,
                "IR/Item/PurifiedMetalDust", "湿法金属精矿浆",
                "金属矿粉经海水湿式磁选后的含水精矿浆（含水分与氯盐），需送入工业化学电解槽电积提纯为电解纯铁晶。");

            _purifiedCopperDustItem = BuildOreDustItem(
                allItems,
                PluginInfo.ItemIndexPurifiedCopperDust, PluginInfo.ItemNamePurifiedCopperDust,
                "IR/Item/PurifiedCopperDust", "湿法铜精矿浆",
                "铜矿粉经海水泡沫浮选后的含水精矿浆（含水分与浮选盐分），需送入工业化学电解槽电解精炼为阴极电解铜晶。");

            _purifiedTitaniumDustItem = BuildOreDustItem(
                allItems,
                PluginInfo.ItemIndexPurifiedTitaniumDust, PluginInfo.ItemNamePurifiedTitaniumDust,
                "IR/Item/PurifiedTitaniumDust", "湿法钛精矿浆",
                "钛矿粉经海水重磁选后的含水精矿浆（含水分与氯盐），需送入工业化学电解槽经克罗尔氯化还原为海绵钛晶块。");

            _oreWasherItem = BuildOreWasherItem(allItems);

            _electrolyticMetalCrystalItem = BuildOreDustItem(
                allItems,
                PluginInfo.ItemIndexElectrolyticMetalCrystal, PluginInfo.ItemNameElectrolyticMetalCrystal,
                "IR/Item/ElectrolyticMetalCrystal", "电解纯铁晶",
                "高纯金属精矿经氯盐电积析出的高纯电解铁晶。投入工业电弧炉极速真空重熔即可铸成金属锭（1 原矿 → 2 矿粉 → 3 精矿 → 4 电解晶 → 4 金属锭）。");

            _electrolyticCopperCrystalItem = BuildOreDustItem(
                allItems,
                PluginInfo.ItemIndexElectrolyticCopperCrystal, PluginInfo.ItemNameElectrolyticCopperCrystal,
                "IR/Item/ElectrolyticCopperCrystal", "阴极电解铜晶",
                "高纯铜精矿经湿法电解精炼在阴极沉积的 99.99% 电解铜晶。投入工业电弧炉极速重熔即可铸成铜锭（1 原矿 → 4 铜锭）。");

            _spongeTitaniumCrystalItem = BuildOreDustItem(
                allItems,
                PluginInfo.ItemIndexSpongeTitaniumCrystal, PluginInfo.ItemNameSpongeTitaniumCrystal,
                "IR/Item/SpongeTitaniumCrystal", "海绵钛晶块",
                "高纯钛精矿经克罗尔氯化与电化学还原制得的多孔海绵钛晶块。投入工业电弧炉真空电弧重熔即可铸成钛锭（1 原矿 → 4 钛锭）。");

            _chemicalElectrolyzerItem = BuildChemicalElectrolyzerItem(allItems);
            _phasedArrayRadarItem = BuildPhasedArrayRadarItem(allItems);
            _cationCannonItem = BuildCationCannonItem(allItems);
            _radarTerminalItem = BuildRadarTerminalItem(allItems);
            _conveyorBeltItem = BuildConveyorBeltItem(allItems);
            _conveyorSplitterItem = BuildConveyorSplitterItem(allItems);
            _storageHopperItem = BuildStorageHopperItem(allItems);
            _smallSprinklerItem = BuildSmallSprinklerItem(allItems);
            _inductionCookerItem = BuildOreDustItem(
                allItems,
                PluginInfo.ItemIndexInductionCooker,
                PluginInfo.ItemNameInductionCooker,
                "IR/Item/InductionCooker",
                "电磁炉",
                "可嵌入原版烹饪锅燃料槽的工业电磁加热模组。接入电网并通电即可视作无限燃料持续烹饪，无需消耗木板；断电或电网跳闸时自动停止加热。");
            _multimeterItem = BuildMultimeterItem(allItems);
            _capacitorBankItem = BuildCapacitorBankItem(allItems);
            _ejectionSeatItem = BuildEjectionSeatItem(allItems);
            _geneEditorItem = BuildGeneEditorItem(allItems);
            _geneDataDiskItem = BuildGeneDataDiskItem(allItems);
            _supercomputerItem = BuildSupercomputerItem(allItems);
            _advancedChipItem = BuildAdvancedChipItem(allItems);
            _windTurbineItem = BuildWindTurbineItem(allItems);
            _solarPanelItem = BuildSolarPanelItem(allItems);
            _biofuelTurbineItem = BuildBiofuelTurbineItem(allItems);
            _industrialDesalinatorItem = BuildIndustrialDesalinatorItem(allItems);
            _waterTankItem = BuildWaterTankItem(allItems);
            _trashCompactorItem = BuildTrashCompactorItem(allItems);
            _droneTradingStationItem = BuildDroneTradingStationItem(allItems);
            _autoAssemblerItem = BuildAutoAssemblerItem(allItems);
            _netExtractorItem = BuildNetExtractorItem(allItems);
            _farmBotStationItem = BuildFarmBotStationItem(allItems);
            _farmFenceBeaconItem = BuildFarmFenceBeaconItem(allItems);
            _miningDrillBitItem = BuildMiningDrillBitItem(allItems);
            _shallowMiningPlatformItem = BuildShallowMiningPlatformItem(allItems);
            _deepMiningPlatformItem = BuildDeepMiningPlatformItem(allItems);
            _biofuelFactoryItem = BuildBiofuelFactoryItem(allItems);
            _slopedRoofDoorItem = BuildSlopedRoofDoorItem(allItems);
            _slopedRoofDoorTallItem = BuildSlopedRoofDoorTallItem(allItems);
            _digitalStorageDriveItem = BuildDigitalStorageDriveItem(allItems);
            _digitalStorageBusItem = BuildDigitalStorageBusItem(allItems);
            _storageDisk1KItem = BuildStorageDiskItem(
                allItems,
                PluginInfo.ItemIndexStorageDisk1K,
                PluginInfo.ItemNameStorageDisk1K,
                "IR/Item/StorageDisk1K",
                "storage_disk_1k");
            _storageDisk4KItem = BuildStorageDiskItem(
                allItems,
                PluginInfo.ItemIndexStorageDisk4K,
                PluginInfo.ItemNameStorageDisk4K,
                "IR/Item/StorageDisk4K",
                "storage_disk_4k");
            _storageDisk16KItem = BuildStorageDiskItem(
                allItems,
                PluginInfo.ItemIndexStorageDisk16K,
                PluginInfo.ItemNameStorageDisk16K,
                "IR/Item/StorageDisk16K",
                "storage_disk_16k");
            _wirelessStorageTerminalItem = BuildWirelessStorageTerminalItem(allItems);
            _digitalStorageTerminalItem = BuildDigitalStorageTerminalItem(allItems);
            _digitalStorageWirelessApItem = BuildDigitalStorageWirelessApItem(allItems);
            _digitalDataCableItem = BuildDigitalDataCableItem(allItems);
            _digitalFiberConnectorItem = BuildDigitalFiberConnectorItem(allItems);
            Systems.Logistics.StorageHopperMountHelper.GetOrCreateHopperQuadType();
            totalSw.Stop();

            ModLog.Info(
                string.Format(
                    "[IndustrialRaft] Startup asset init finished in {0} ms | OBJ parse/cache: {1} ms (hits={2}, misses={3}), Mesh+Tangents: {4} ms (built={5}) | WeatheredMat: {6} ms (hits={7}, misses={8}) | BakedAO LUT: {9} ms (count={10}) | {11} | CacheDir='{12}'",
                    totalSw.ElapsedMilliseconds,
                    ObjMeshLoader.ObjLoadTotalMs,
                    ObjMeshLoader.ObjCacheHits,
                    ObjMeshLoader.ObjCacheMisses,
                    ObjMeshLoader.MeshBuildTotalMs,
                    ObjMeshLoader.MeshesBuiltCount,
                    ProceduralAssetFactory.WeatheredMaterialTotalMs,
                    ProceduralAssetFactory.WeatheredMaterialCacheHits,
                    ProceduralAssetFactory.WeatheredMaterialCacheMisses,
                    ProceduralAssetFactory.AoLutTotalMs,
                    ProceduralAssetFactory.AoLutCount,
                    IndustrialRaft.Client.Decorators.PrefabVisualBatchOptimizer.FormatStartupSummary(),
                    AssetResourceLoader.GetCacheDirectory() ?? "disabled"));

            ModLog.Info(
                string.Format("[IndustrialRaft] Registered custom items: {0} ({1}), {2} ({3}), {4} ({5}), {6} ({7}), {8} ({9}), {10} ({11}), {12} ({13})",
                    PluginInfo.ItemNameWrench, PluginInfo.ItemIndexWrench,
                    PluginInfo.ItemNamePrototypeGenerator, PluginInfo.ItemIndexPrototypeGenerator,
                    PluginInfo.ItemNamePowerCable, PluginInfo.ItemIndexPowerCable,
                    PluginInfo.ItemNameCableConnector, PluginInfo.ItemIndexCableConnector,
                    PluginInfo.ItemNameBatteryBank, PluginInfo.ItemIndexBatteryBank,
                    PluginInfo.ItemNameIndustrialLamp, PluginInfo.ItemIndexIndustrialLamp,
                    PluginInfo.ItemNameElectricEngine, PluginInfo.ItemIndexElectricEngine));
        }

        internal static int ResolveConfiguredStackSize(string uniqueName)
        {
            ItemConfigEntry cfg = GameConfigStore.GetItemConfig(uniqueName);
            if (cfg == null || cfg.StackSize <= 0)
            {
                if (cfg != null)
                {
                    GameConfigStore.ReportErrorOnce(
                        "invalid_stack:" + uniqueName,
                        "items.json -> items." + uniqueName + ".stackSize 缺失或 <= 0，已保留最小安全槽位堆叠 1。");
                }
                return 1;
            }
            return cfg.StackSize;
        }

        private static ItemInstance_Recipe CreateEmptyRecipe()
        {
            // 不可合成或配置缺失时，必须使用 CraftingCategory.Nothing 且确保 NewCost 非 null（为空数组），
            // 否则研究台初始化会因 NewCost == null 抛异常影响原版合成表。
            ItemInstance_Recipe empty = new ItemInstance_Recipe(CraftingCategory.Nothing, false, false, string.Empty, 0);
            empty.NewCost = new CostMultiple[0];
            return empty;
        }

        private static Item_Base ResolveRecipeIngredient(List<Item_Base> allItems, string ingredientName)
        {
            Item_Base found = FindVanillaItem(allItems, ingredientName);
            if (found != null)
            {
                return found;
            }
            Item_Base[] custom = GetAllCustomItems();
            for (int i = 0; i < custom.Length; i++)
            {
                if (custom[i] != null && string.Equals(custom[i].UniqueName, ingredientName, StringComparison.OrdinalIgnoreCase))
                {
                    return custom[i];
                }
            }
            return null;
        }

        internal static ItemInstance_Recipe BuildConfiguredRecipe(List<Item_Base> allItems, string uniqueName)
        {
            ItemConfigEntry cfg = GameConfigStore.GetItemConfig(uniqueName);
            if (cfg == null)
            {
                return CreateEmptyRecipe();
            }
            if (cfg.Crafting == null)
            {
                GameConfigStore.ReportErrorOnce(
                    "missing_crafting:" + uniqueName,
                    "items.json -> items." + uniqueName + " 缺少 crafting 配置，合成表已留空。");
                return CreateEmptyRecipe();
            }

            ItemCraftingConfig craft = cfg.Crafting;
            if (!craft.Craftable || string.Equals(craft.Category, "Nothing", StringComparison.OrdinalIgnoreCase))
            {
                return CreateEmptyRecipe();
            }

            CraftingCategory category;
            if (string.IsNullOrEmpty(craft.Category) || !Enum.TryParse<CraftingCategory>(craft.Category, true, out category))
            {
                GameConfigStore.ReportError(
                    "items.json -> items." + uniqueName + ".crafting.category '" + (craft.Category ?? string.Empty) + "' 不是有效的 CraftingCategory，合成表已留空。");
                return CreateEmptyRecipe();
            }

            if (craft.Costs == null || craft.Costs.Count == 0)
            {
                GameConfigStore.ReportError(
                    "items.json -> items." + uniqueName + ".crafting.costs 为空（但 craftable=true），合成表已留空。");
                return CreateEmptyRecipe();
            }

            List<CostMultiple> costs = new List<CostMultiple>(craft.Costs.Count);
            for (int i = 0; i < craft.Costs.Count; i++)
            {
                CraftingCostConfig c = craft.Costs[i];
                if (c == null || string.IsNullOrEmpty(c.ItemName) || c.Amount <= 0)
                {
                    GameConfigStore.ReportError(
                        "items.json -> items." + uniqueName + ".crafting.costs[" + i + "] 配置无效，该物品合成表已留空。");
                    return CreateEmptyRecipe();
                }

                Item_Base mat = ResolveRecipeIngredient(allItems, c.ItemName);
                if (mat == null)
                {
                    GameConfigStore.ReportError(
                        "items.json -> items." + uniqueName + ".crafting.costs[" + i + "] 引用的材料 '" + c.ItemName + "' 在 ItemManager 中不存在，该物品合成表已留空。");
                    return CreateEmptyRecipe();
                }
                costs.Add(new CostMultiple(new Item_Base[] { mat }, c.Amount));
            }

            ItemInstance_Recipe recipe = new ItemInstance_Recipe(
                category,
                craft.Learned,
                craft.LearnedFromBeginning,
                craft.SubCategory ?? string.Empty,
                craft.SubCategoryOrder);
            recipe.NewCost = costs.ToArray();

            if (craft.AmountToCraft > 0 && GameReflection.RecipeAmountToCraft != null)
            {
                GameReflection.RecipeAmountToCraft.SetValue(recipe, craft.AmountToCraft);
            }
            if (!craft.LearnedFromBeginning && GameReflection.RecipeHiddenInResearchTable != null)
            {
                // 所有初始锁定的工业科技均通过超级计算机解锁，禁止出现在原版研究台列表
                GameReflection.RecipeHiddenInResearchTable.SetValue(recipe, true);
            }
            return recipe;
        }

        /// <summary>
        /// 为建筑锤结构构件构建配方：固定 CraftingCategory.Nothing、初始已解锁、研究台隐藏，同时保留非空材料消耗 NewCost。
        /// </summary>
        internal static ItemInstance_Recipe BuildHammerRecipe(List<Item_Base> allItems, string uniqueName)
        {
            ItemInstance_Recipe recipe = new ItemInstance_Recipe(CraftingCategory.Nothing, true, true, string.Empty, 0);
            recipe.NewCost = new CostMultiple[0];

            ItemConfigEntry cfg = GameConfigStore.GetItemConfig(uniqueName);
            if (cfg != null && cfg.Crafting != null && cfg.Crafting.Costs != null && cfg.Crafting.Costs.Count > 0)
            {
                List<CostMultiple> costs = new List<CostMultiple>(cfg.Crafting.Costs.Count);
                bool valid = true;
                for (int i = 0; i < cfg.Crafting.Costs.Count; i++)
                {
                    CraftingCostConfig c = cfg.Crafting.Costs[i];
                    if (c == null || string.IsNullOrEmpty(c.ItemName) || c.Amount <= 0)
                    {
                        valid = false;
                        break;
                    }
                    Item_Base mat = ResolveRecipeIngredient(allItems, c.ItemName);
                    if (mat == null)
                    {
                        GameConfigStore.ReportErrorOnce(
                            "hammer_recipe_missing_mat:" + uniqueName + ":" + c.ItemName,
                            "items.json -> items." + uniqueName + ".crafting.costs[" + i + "] 引用的材料 '" + c.ItemName + "' 不存在。");
                        valid = false;
                        break;
                    }
                    costs.Add(new CostMultiple(new Item_Base[] { mat }, c.Amount));
                }
                if (valid)
                {
                    recipe.NewCost = costs.ToArray();
                }
            }

            if (GameReflection.RecipeHiddenInResearchTable != null)
            {
                GameReflection.RecipeHiddenInResearchTable.SetValue(recipe, true);
            }
            return recipe;
        }

        private static void InitDefaultEmptySettings(Item_Base item)
        {
            item.settings_cookable = new ItemInstance_Cookable(1, 1f, new Cost());
            item.settings_consumeable = new ItemInstance_Consumeable(0f, 0f, 0f, 0f, false, new Cost(), FoodType.None, FoodForm.None);
            item.settings_equipment = new ItemInstance_Equipment(EquipSlotType.None);
            item.settings_buildable = new ItemInstance_Buildable(null, false, false, false);
            item.settings_usable = new ItemInstance_Usable(string.Empty, 0.25f, 0, false, false, PlayerAnimation.None, PlayerAnimation.None, false, false, false, string.Empty);
        }

        private static Item_Base BuildOreDustItem(
            List<Item_Base> allItems,
            int uniqueIndex,
            string uniqueName,
            string localizationKey,
            string displayName,
            string description,
            Sprite icon = null)
        {
            Item_Base item = ScriptableObject.CreateInstance<Item_Base>();
            item.name = uniqueName;
            item.Initialize(uniqueIndex, uniqueName, 1);

            InitDefaultEmptySettings(item);

            Sprite resolvedIcon = icon != null ? icon : RuntimeServices.VisualDecorator.LoadItemIcon(uniqueName);
            item.settings_Inventory = new ItemInstance_Inventory(resolvedIcon, localizationKey, ResolveConfiguredStackSize(uniqueName));
            item.settings_Inventory.DisplayName = displayName;
            item.settings_Inventory.Description = description;
            item.settings_recipe = BuildConfiguredRecipe(allItems, uniqueName);
            return item;
        }
    }
}
