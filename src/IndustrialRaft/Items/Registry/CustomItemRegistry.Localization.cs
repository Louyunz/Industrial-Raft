using IndustrialRaft.Utils;

namespace IndustrialRaft.Items
{
    public static partial class CustomItemRegistry
    {
        public static void RefreshLocalization()
        {
            ApplyLocalizedItem(_wrenchItem, "wrench");
            ApplyLocalizedItem(_generatorItem, "generator");
            ApplyLocalizedItem(_powerCableItem, "power_cable");
            ApplyLocalizedItem(_cableConnectorItem, "cable_connector");
            ApplyLocalizedItem(_batteryBankItem, "battery_bank");
            ApplyLocalizedItem(_capacitorBankItem, "capacitor_bank");
            ApplyLocalizedItem(_industrialLampItem, "industrial_lamp");
            ApplyLocalizedItem(_electricEngineItem, "electric_engine");
            ApplyLocalizedItem(_electricKnifeItem, "electric_knife");
            ApplyLocalizedItem(_electricBowItem, "electric_bow");
            ApplyLocalizedItem(_electricAxeItem, "electric_axe");
            ApplyLocalizedItem(_electricShovelItem, "electric_shovel");
            ApplyLocalizedItem(_toolChargingStationItem, "tool_charging_station");
            ApplyLocalizedItem(_metalDustItem, "metal_dust");
            ApplyLocalizedItem(_copperDustItem, "copper_dust");
            ApplyLocalizedItem(_titaniumDustItem, "titanium_dust");
            ApplyLocalizedItem(_oreCrusherItem, "ore_crusher");
            ApplyLocalizedItem(_electricArcFurnaceItem, "electric_arc_furnace");
            ApplyLocalizedItem(_purifiedMetalDustItem, "purified_metal_dust");
            ApplyLocalizedItem(_purifiedCopperDustItem, "purified_copper_dust");
            ApplyLocalizedItem(_purifiedTitaniumDustItem, "purified_titanium_dust");
            ApplyLocalizedItem(_oreWasherItem, "ore_washer");
            ApplyLocalizedItem(_electrolyticMetalCrystalItem, "electrolytic_metal_crystal");
            ApplyLocalizedItem(_electrolyticCopperCrystalItem, "electrolytic_copper_crystal");
            ApplyLocalizedItem(_spongeTitaniumCrystalItem, "sponge_titanium_crystal");
            ApplyLocalizedItem(_chemicalElectrolyzerItem, "chemical_electrolyzer");
            ApplyLocalizedItem(_phasedArrayRadarItem, "phased_array_radar");
            ApplyLocalizedItem(_cationCannonItem, "cation_cannon");
            ApplyLocalizedItem(_radarTerminalItem, "radar_terminal");
            ApplyLocalizedItem(_conveyorBeltItem, "conveyor_belt");
            ApplyLocalizedItem(_conveyorSplitterItem, "conveyor_splitter");
            ApplyLocalizedItem(_storageHopperItem, "storage_hopper");
            ApplyLocalizedItem(_smallSprinklerItem, "small_sprinkler");
            ApplyLocalizedItem(_inductionCookerItem, "induction_cooker");
            ApplyLocalizedItem(_multimeterItem, "multimeter");
            ApplyLocalizedItem(_ejectionSeatItem, "ejection_seat");
            ApplyLocalizedItem(_geneEditorItem, "gene_editor");
            ApplyLocalizedItem(_geneDataDiskItem, "gene_data_disk");
            ApplyLocalizedItem(_supercomputerItem, "supercomputer");
            ApplyLocalizedItem(_advancedChipItem, "advanced_chip");
            ApplyLocalizedItem(_industrialDesalinatorItem, "industrial_desalinator");
            ApplyLocalizedItem(_waterTankItem, "water_tank");
            ApplyLocalizedItem(_windTurbineItem, "wind_turbine");
            ApplyLocalizedItem(_solarPanelItem, "solar_panel");
            ApplyLocalizedItem(_biofuelTurbineItem, "biofuel_turbine");
            ApplyLocalizedItem(_trashCompactorItem, "trash_compactor");
            ApplyLocalizedItem(_droneTradingStationItem, "drone_trading_station");
            ApplyLocalizedItem(_autoAssemblerItem, "auto_assembler");
            ApplyLocalizedItem(_netExtractorItem, "net_extractor");
            ApplyLocalizedItem(_farmBotStationItem, "farm_bot_station");
            ApplyLocalizedItem(_farmFenceBeaconItem, "farm_fence_beacon");
            ApplyLocalizedItem(_shallowMiningPlatformItem, "shallow_mining_platform");
            ApplyLocalizedItem(_deepMiningPlatformItem, "deep_mining_platform");
            ApplyLocalizedItem(_miningDrillBitItem, "mining_drill_bit");
            ApplyLocalizedItem(_biofuelFactoryItem, "biofuel_factory");
            ApplyLocalizedItem(_slopedRoofDoorItem, "sloped_roof_door");
            ApplyLocalizedItem(_slopedRoofDoorTallItem, "sloped_roof_door_tall");
            ApplyLocalizedItem(_digitalStorageDriveItem, "digital_storage_drive");
            ApplyLocalizedItem(_digitalStorageBusItem, "digital_storage_bus");
            ApplyLocalizedItem(_storageDisk1KItem, "storage_disk_1k");
            ApplyLocalizedItem(_storageDisk4KItem, "storage_disk_4k");
            ApplyLocalizedItem(_storageDisk16KItem, "storage_disk_16k");
            ApplyLocalizedItem(_wirelessStorageTerminalItem, "wireless_storage_terminal");
            ApplyLocalizedItem(_digitalStorageTerminalItem, "digital_storage_terminal");
            ApplyLocalizedItem(_digitalStorageWirelessApItem, "digital_storage_wireless_ap");
            ApplyLocalizedItem(_digitalDataCableItem, "digital_data_cable");
            ApplyLocalizedItem(_digitalFiberConnectorItem, "digital_fiber_connector");
        }

        private static void ApplyLocalizedItem(Item_Base item, string itemId)
        {
            string displayName = LocalizationStore.T("item." + itemId + ".name");
            string description = LocalizationStore.T("item." + itemId + ".desc");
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
