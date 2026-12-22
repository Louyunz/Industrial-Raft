using IndustrialRaft.Utils;

namespace IndustrialRaft.Items
{
    public static partial class CustomItemRegistry
    {
        public static void RefreshLocalization()
        {
            ApplyLocalizedItem(_wrenchItem, "wrench", "工业扳手");
            ApplyLocalizedItem(_generatorItem, "generator", "工业原型电机");
            ApplyLocalizedItem(_powerCableItem, "power_cable", "甲板电缆");
            ApplyLocalizedItem(_cableConnectorItem, "cable_connector", "电缆连接头");
            ApplyLocalizedItem(_batteryBankItem, "battery_bank", "工业储电模块");
            ApplyLocalizedItem(_industrialLampItem, "industrial_lamp", "航海工业电灯");
            ApplyLocalizedItem(_electricEngineItem, "electric_engine", "重型电动推进引擎");
            ApplyLocalizedItem(_electricKnifeItem, "electric_knife", "电动高频刀");
            ApplyLocalizedItem(_electricBowItem, "electric_bow", "电磁复合弓");
            ApplyLocalizedItem(_electricAxeItem, "electric_axe", "电动链锯斧");
            ApplyLocalizedItem(_electricShovelItem, "electric_shovel", "电动震动铲");
            ApplyLocalizedItem(_toolChargingStationItem, "tool_charging_station", "工具充电站");
            ApplyLocalizedItem(_metalDustItem, "metal_dust", "金属矿粉");
            ApplyLocalizedItem(_copperDustItem, "copper_dust", "铜矿粉");
            ApplyLocalizedItem(_titaniumDustItem, "titanium_dust", "钛矿粉");
            ApplyLocalizedItem(_oreCrusherItem, "ore_crusher", "工业粉碎机");
            ApplyLocalizedItem(_electricArcFurnaceItem, "electric_arc_furnace", "工业电弧炉");
            ApplyLocalizedItem(_purifiedMetalDustItem, "purified_metal_dust", "湿法金属精矿浆");
            ApplyLocalizedItem(_purifiedCopperDustItem, "purified_copper_dust", "湿法铜精矿浆");
            ApplyLocalizedItem(_purifiedTitaniumDustItem, "purified_titanium_dust", "湿法钛精矿浆");
            ApplyLocalizedItem(_oreWasherItem, "ore_washer", "工业洗矿磁选机");
            ApplyLocalizedItem(_electrolyticMetalCrystalItem, "electrolytic_metal_crystal", "电解纯铁晶");
            ApplyLocalizedItem(_electrolyticCopperCrystalItem, "electrolytic_copper_crystal", "阴极电解铜晶");
            ApplyLocalizedItem(_spongeTitaniumCrystalItem, "sponge_titanium_crystal", "海绵钛晶块");
            ApplyLocalizedItem(_chemicalElectrolyzerItem, "chemical_electrolyzer", "工业化学电解槽");
            ApplyLocalizedItem(_phasedArrayRadarItem, "phased_array_radar", "相控阵雷达");
            ApplyLocalizedItem(_cationCannonItem, "cation_cannon", "舰载阳离子炮");
            ApplyLocalizedItem(_radarTerminalItem, "radar_terminal", "相控阵雷达终端");
            ApplyLocalizedItem(_conveyorBeltItem, "conveyor_belt", "自动化传送带");
            ApplyLocalizedItem(_conveyorSplitterItem, "conveyor_splitter", "智能分拣分流器");
            ApplyLocalizedItem(_storageHopperItem, "storage_hopper", "工业漏斗");
            ApplyLocalizedItem(_smallSprinklerItem, "small_sprinkler", "小型洒水器");
            ApplyLocalizedItem(_inductionCookerItem, "induction_cooker", "电磁炉");
        }

        private static void ApplyLocalizedItem(Item_Base item, string itemId, string fallbackName)
        {
            string displayName = LocalizationStore.Get("item." + itemId + ".name", fallbackName);
            string description = LocalizationStore.Get("item." + itemId + ".desc", string.Empty);
            ApplyLocalization(item, displayName, description);
        }

        private static void ApplyLocalization(Item_Base item, string displayName, string description)
        {
            if (item != null && item.settings_Inventory != null)
            {
                item.settings_Inventory.DisplayName = displayName;
                item.settings_Inventory.Description = description;
            }
        }
    }
}
