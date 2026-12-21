using System;
using System.Collections.Generic;
using IndustrialRaft.Compat;
using IndustrialRaft.Core;
using IndustrialRaft.Machines;
using IndustrialRaft.Systems;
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

        public static void EnsureRegistered()
        {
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
                _storageHopperItem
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
            EnsurePrefabVault();

            Item_Base plank = FindVanillaItem(allItems, "Plank");
            Item_Base plastic = FindVanillaItem(allItems, "Plastic");
            Item_Base thatch = FindVanillaItem(allItems, "Thatch");
            Item_Base copperIngot = FindVanillaItem(allItems, "CopperIngot");
            Item_Base glass = FindVanillaItem(allItems, "Glass");

            _wrenchItem = BuildWrenchItem(plank, plastic);
            _generatorItem = BuildPrototypeGeneratorItem(allItems, plank, plastic);
            _powerCableItem = BuildPowerCableItem(allItems, thatch, copperIngot);
            _cableConnectorItem = BuildCableConnectorItem(thatch, copperIngot);
            _batteryBankItem = BuildBatteryBankItem(allItems, plastic, copperIngot);
            _industrialLampItem = BuildIndustrialLampItem(allItems, plank, plastic, copperIngot, glass);
            _electricEngineItem = BuildElectricEngineItem(allItems, plank, plastic, copperIngot);

            _electricKnifeItem = ElectricToolSystem.BuildElectricToolItem(
                allItems, ElectricToolKind.Knife,
                PluginInfo.ItemIndexElectricKnife, PluginInfo.ItemNameElectricKnife,
                "电动高频刀",
                "高效率电动近战与劈砍工具（高伤害、快攻速、广攻击距离，可砍断任务藤蔓）。使用时消耗电量，耗尽不损毁，可放入工具充电站或按 R 消耗背包电池充电。",
                ElectricToolSystem.KnifeMaxCharge,
                new[] { "Machete" }, 0.62f,
                ElectricToolSystem.BuildToolRecipe(allItems, 2, 1, 1, 1));

            _electricBowItem = ElectricToolSystem.BuildElectricToolItem(
                allItems, ElectricToolKind.Bow,
                PluginInfo.ItemIndexElectricBow, PluginInfo.ItemNameElectricBow,
                "电磁复合弓",
                "高效率电动助推复合弓（2.6 倍蓄力速度、1.45 倍高初速弹道）。使用时消耗电量与箭矢，耗尽不损毁，可放入工具充电站或按 R 用电池充电。",
                ElectricToolSystem.BowMaxCharge,
                new[] { "Bow" }, 0.65f,
                ElectricToolSystem.BuildToolRecipe(allItems, 2, 2, 1, 1));

            _electricAxeItem = ElectricToolSystem.BuildElectricToolItem(
                allItems, ElectricToolKind.Axe,
                PluginInfo.ItemIndexElectricAxe, PluginInfo.ItemNameElectricAxe,
                "电动链锯斧",
                "高效率电动伐木与拆解斧（4.4 倍速拆除建筑、双倍砍树效率）。使用时消耗电量，耗尽不损毁，可放入工具充电站或按 R 用电池充电。",
                ElectricToolSystem.AxeMaxCharge,
                new[] { "Axe", "Axe_Stone" }, 0.65f,
                ElectricToolSystem.BuildToolRecipe(allItems, 3, 2, 1, 1));

            _electricShovelItem = ElectricToolSystem.BuildElectricToolItem(
                allItems, ElectricToolKind.Shovel,
                PluginInfo.ItemIndexElectricShovel, PluginInfo.ItemNameElectricShovel,
                "电动震动铲",
                "高效率电动挖掘铲（3 倍速挖土堆、双倍挖宝进度、更长作业距离）。使用时消耗电量，耗尽不损毁，可放入工具充电站或按 R 用电池充电。",
                ElectricToolSystem.ShovelMaxCharge,
                new[] { "Shovel" }, 0.65f,
                ElectricToolSystem.BuildToolRecipe(allItems, 2, 2, 1, 1));

            _toolChargingStationItem = BuildToolChargingStationItem(allItems, plank, plastic, copperIngot);

            _metalDustItem = BuildOreDustItem(
                PluginInfo.ItemIndexMetalDust, PluginInfo.ItemNameMetalDust,
                "IR/Item/MetalDust", "金属矿粉",
                "原金属矿经工业粉碎机研磨而成的精细金属矿粉。放入工业电弧炉即可高效冶炼为金属锭（1 份原矿 → 2 份矿粉 → 2 块金属锭）。");

            _copperDustItem = BuildOreDustItem(
                PluginInfo.ItemIndexCopperDust, PluginInfo.ItemNameCopperDust,
                "IR/Item/CopperDust", "铜矿粉",
                "原铜矿经工业粉碎机研磨而成的精细铜矿粉。放入工业电弧炉即可高效冶炼为铜锭（1 份原矿 → 2 份矿粉 → 2 块铜锭）。");

            _titaniumDustItem = BuildOreDustItem(
                PluginInfo.ItemIndexTitaniumDust, PluginInfo.ItemNameTitaniumDust,
                "IR/Item/TitaniumDust", "钛矿粉",
                "原钛矿经工业粉碎机研磨而成的精细钛矿粉。放入工业电弧炉即可高效冶炼为钛锭（1 份原矿 → 2 份矿粉 → 2 块钛锭）。");

            _oreCrusherItem = BuildOreCrusherItem(allItems, plank, copperIngot);
            _electricArcFurnaceItem = BuildElectricArcFurnaceItem(allItems, plank, copperIngot, glass);

            _purifiedMetalDustItem = BuildOreDustItem(
                PluginInfo.ItemIndexPurifiedMetalDust, PluginInfo.ItemNamePurifiedMetalDust,
                "IR/Item/PurifiedMetalDust", "湿法金属精矿浆",
                "金属矿粉经海水湿式磁选后的含水精矿浆（含水分与氯盐），需送入工业化学电解槽电积提纯为电解纯铁晶。");

            _purifiedCopperDustItem = BuildOreDustItem(
                PluginInfo.ItemIndexPurifiedCopperDust, PluginInfo.ItemNamePurifiedCopperDust,
                "IR/Item/PurifiedCopperDust", "湿法铜精矿浆",
                "铜矿粉经海水泡沫浮选后的含水精矿浆（含水分与浮选盐分），需送入工业化学电解槽电解精炼为阴极电解铜晶。");

            _purifiedTitaniumDustItem = BuildOreDustItem(
                PluginInfo.ItemIndexPurifiedTitaniumDust, PluginInfo.ItemNamePurifiedTitaniumDust,
                "IR/Item/PurifiedTitaniumDust", "湿法钛精矿浆",
                "钛矿粉经海水重磁选后的含水精矿浆（含水分与氯盐），需送入工业化学电解槽经克罗尔氯化还原为海绵钛晶块。");

            _oreWasherItem = BuildOreWasherItem(allItems, plank, plastic, copperIngot, glass);

            _electrolyticMetalCrystalItem = BuildOreDustItem(
                PluginInfo.ItemIndexElectrolyticMetalCrystal, PluginInfo.ItemNameElectrolyticMetalCrystal,
                "IR/Item/ElectrolyticMetalCrystal", "电解纯铁晶",
                "高纯金属精矿经氯盐电积析出的高纯电解铁晶。投入工业电弧炉极速真空重熔即可铸成金属锭（1 原矿 → 2 矿粉 → 3 精矿 → 4 电解晶 → 4 金属锭）。");

            _electrolyticCopperCrystalItem = BuildOreDustItem(
                PluginInfo.ItemIndexElectrolyticCopperCrystal, PluginInfo.ItemNameElectrolyticCopperCrystal,
                "IR/Item/ElectrolyticCopperCrystal", "阴极电解铜晶",
                "高纯铜精矿经湿法电解精炼在阴极沉积的 99.99% 电解铜晶。投入工业电弧炉极速重熔即可铸成铜锭（1 原矿 → 4 铜锭）。");

            _spongeTitaniumCrystalItem = BuildOreDustItem(
                PluginInfo.ItemIndexSpongeTitaniumCrystal, PluginInfo.ItemNameSpongeTitaniumCrystal,
                "IR/Item/SpongeTitaniumCrystal", "海绵钛晶块",
                "高纯钛精矿经克罗尔氯化与电化学还原制得的多孔海绵钛晶块。投入工业电弧炉真空电弧重熔即可铸成钛锭（1 原矿 → 4 钛锭）。");

            _chemicalElectrolyzerItem = BuildChemicalElectrolyzerItem(allItems, plank, copperIngot, glass);
            _phasedArrayRadarItem = BuildPhasedArrayRadarItem(allItems, plank, plastic, copperIngot, glass);
            _cationCannonItem = BuildCationCannonItem(allItems, plank, plastic, copperIngot, glass);
            _radarTerminalItem = BuildRadarTerminalItem(allItems, plank, plastic, copperIngot, glass);
            _conveyorBeltItem = BuildConveyorBeltItem(allItems, plank, plastic, copperIngot);
            _conveyorSplitterItem = BuildConveyorSplitterItem(allItems, plank, plastic, copperIngot, glass);
            _storageHopperItem = BuildStorageHopperItem(allItems, plank, plastic, copperIngot);
            Systems.Logistics.StorageHopperMountHelper.GetOrCreateHopperQuadType();

            if (IndustrialRaftPlugin.Log != null)
            {
                IndustrialRaftPlugin.Log.LogInfo(
                    string.Format("[IndustrialRaft] Registered custom items: {0} ({1}), {2} ({3}), {4} ({5}), {6} ({7}), {8} ({9}), {10} ({11}), {12} ({13})",
                        PluginInfo.ItemNameWrench, PluginInfo.ItemIndexWrench,
                        PluginInfo.ItemNamePrototypeGenerator, PluginInfo.ItemIndexPrototypeGenerator,
                        PluginInfo.ItemNamePowerCable, PluginInfo.ItemIndexPowerCable,
                        PluginInfo.ItemNameCableConnector, PluginInfo.ItemIndexCableConnector,
                        PluginInfo.ItemNameBatteryBank, PluginInfo.ItemIndexBatteryBank,
                        PluginInfo.ItemNameIndustrialLamp, PluginInfo.ItemIndexIndustrialLamp,
                        PluginInfo.ItemNameElectricEngine, PluginInfo.ItemIndexElectricEngine));
            }
        }

        private static CostMultiple[] BuildSimpleCost(Item_Base plank, int plankCount, Item_Base plastic, int plasticCount)
        {
            List<CostMultiple> costs = new List<CostMultiple>();
            if (plank != null && plankCount > 0)
            {
                costs.Add(new CostMultiple(new Item_Base[] { plank }, plankCount));
            }
            if (plastic != null && plasticCount > 0)
            {
                costs.Add(new CostMultiple(new Item_Base[] { plastic }, plasticCount));
            }
            return costs.ToArray();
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

            Sprite resolvedIcon = icon != null ? icon : ProceduralAssetFactory.LoadItemIcon(uniqueName);
            item.settings_Inventory = new ItemInstance_Inventory(resolvedIcon, localizationKey, 20);
            item.settings_Inventory.DisplayName = displayName;
            item.settings_Inventory.Description = description;

            // 中间加工产物不可手搓，必须使用 CraftingCategory.Nothing 且确保 NewCost 非空，
            // 否则会被加入研究台菜单并在 ResearchMenuItem.SetItem 中因 NewCost==null 抛异常，
            // 导致后续所有需要研究的原版配方无法初始化而在合成界面消失。
            ItemInstance_Recipe recipe = new ItemInstance_Recipe(CraftingCategory.Nothing, false, false, string.Empty, 0);
            recipe.NewCost = new CostMultiple[0];
            item.settings_recipe = recipe;
            return item;
        }
    }
}
