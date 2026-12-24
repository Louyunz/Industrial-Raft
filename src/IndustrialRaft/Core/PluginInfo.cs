namespace IndustrialRaft.Core
{
    public static class PluginInfo
    {
        public const string Guid = "com.industrialraft.core";
        public const string Name = "Industrial Raft";
        public const string Version = "0.5.0";

        // 预留 29001–29999 号段作为 Industrial Raft 自定义物品与建筑 UniqueIndex：
        // 既避开原版低号段 (1~600)，又严格位于 RGD_Slot.itemIndex 的 short 安全区间 (1..32766) 内，
        // 避免背包/箱子读档时因 short 截断溢出而丢失（历史 90001..90025 存档由 ItemRegistryCompat 透明迁移）。
        public const int ItemIndexWrench = 29001;
        public const int ItemIndexPrototypeGenerator = 29002;
        public const int ItemIndexPowerCable = 29003;
        public const int ItemIndexCableConnector = 29004;
        public const int ItemIndexBatteryBank = 29005;
        public const int ItemIndexIndustrialLamp = 29006;
        public const int ItemIndexElectricEngine = 29007;
        public const int ItemIndexElectricKnife = 29008;
        public const int ItemIndexElectricBow = 29009;
        public const int ItemIndexElectricAxe = 29010;
        public const int ItemIndexElectricShovel = 29011;
        public const int ItemIndexToolChargingStation = 29012;
        public const int ItemIndexMetalDust = 29013;
        public const int ItemIndexCopperDust = 29014;
        public const int ItemIndexTitaniumDust = 29015;
        public const int ItemIndexOreCrusher = 29016;
        public const int ItemIndexElectricArcFurnace = 29017;
        public const int ItemIndexPurifiedMetalDust = 29018;
        public const int ItemIndexPurifiedCopperDust = 29019;
        public const int ItemIndexPurifiedTitaniumDust = 29020;
        public const int ItemIndexOreWasher = 29021;
        public const int ItemIndexElectrolyticMetalCrystal = 29022;
        public const int ItemIndexElectrolyticCopperCrystal = 29023;
        public const int ItemIndexSpongeTitaniumCrystal = 29024;
        public const int ItemIndexChemicalElectrolyzer = 29025;
        public const int ItemIndexPhasedArrayRadar = 29026;
        public const int ItemIndexCationCannon = 29027;
        public const int ItemIndexRadarTerminal = 29028;
        public const int ItemIndexConveyorBelt = 29029;
        public const int ItemIndexConveyorSplitter = 29030;
        public const int ItemIndexStorageHopper = 29031;
        public const int ItemIndexSmallSprinkler = 29032;
        public const int ItemIndexInductionCooker = 29033;
        public const int ItemIndexMultimeter = 29034;
        public const int ItemIndexCapacitorBank = 29035;
        public const int ItemIndexEjectionSeat = 29036;
        public const int ItemIndexGeneEditor = 29037;
        public const int ItemIndexGeneDataDisk = 29038;
        public const int ItemIndexSupercomputer = 29039;
        public const int ItemIndexAdvancedChip = 29040;
        public const int ItemIndexIndustrialDesalinator = 29045;
        public const int ItemIndexWaterTank = 29046;
        public const int ItemIndexWindTurbine = 29041;
        public const int ItemIndexSolarPanel = 29042;
        public const int ItemIndexBiofuelTurbine = 29043;
        public const int ItemIndexTrashCompactor = 29047;
        public const int ItemIndexDroneTradingStation = 29048;
        public const int ItemIndexAutoAssembler = 29049;
        public const int ItemIndexNetExtractor = 29050;
        public const int ItemIndexFarmBotStation = 29051;
        public const int ItemIndexFarmFenceBeacon = 29052;

        public const string ItemNameWrench = "IR_IndustrialWrench";
        public const string ItemNamePrototypeGenerator = "IR_Placeable_PrototypeGenerator";
        public const string ItemNamePowerCable = "IR_Placeable_PowerCable";
        public const string ItemNameCableConnector = "IR_CableConnector";
        public const string ItemNameBatteryBank = "IR_Placeable_BatteryBank";
        public const string ItemNameIndustrialLamp = "IR_Placeable_IndustrialLamp";
        public const string ItemNameElectricEngine = "IR_Placeable_ElectricEngine";
        public const string ItemNameElectricKnife = "IR_Tool_ElectricKnife";
        public const string ItemNameElectricBow = "IR_Tool_ElectricBow";
        public const string ItemNameElectricAxe = "IR_Tool_ElectricAxe";
        public const string ItemNameElectricShovel = "IR_Tool_ElectricShovel";
        public const string ItemNameToolChargingStation = "IR_Placeable_ToolChargingStation";
        public const string ItemNameMetalDust = "IR_Item_MetalDust";
        public const string ItemNameCopperDust = "IR_Item_CopperDust";
        public const string ItemNameTitaniumDust = "IR_Item_TitaniumDust";
        public const string ItemNameOreCrusher = "IR_Placeable_OreCrusher";
        public const string ItemNameElectricArcFurnace = "IR_Placeable_ElectricArcFurnace";
        public const string ItemNamePurifiedMetalDust = "IR_Item_PurifiedMetalDust";
        public const string ItemNamePurifiedCopperDust = "IR_Item_PurifiedCopperDust";
        public const string ItemNamePurifiedTitaniumDust = "IR_Item_PurifiedTitaniumDust";
        public const string ItemNameOreWasher = "IR_Placeable_OreWasher";
        public const string ItemNameElectrolyticMetalCrystal = "IR_Item_ElectrolyticMetalCrystal";
        public const string ItemNameElectrolyticCopperCrystal = "IR_Item_ElectrolyticCopperCrystal";
        public const string ItemNameSpongeTitaniumCrystal = "IR_Item_SpongeTitaniumCrystal";
        public const string ItemNameChemicalElectrolyzer = "IR_Placeable_ChemicalElectrolyzer";
        public const string ItemNamePhasedArrayRadar = "IR_Placeable_PhasedArrayRadar";
        public const string ItemNameCationCannon = "IR_Placeable_CationCannon";
        public const string ItemNameRadarTerminal = "IR_Placeable_RadarTerminal";
        public const string ItemNameConveyorBelt = "IR_Placeable_ConveyorBelt";
        public const string ItemNameConveyorSplitter = "IR_Placeable_ConveyorSplitter";
        public const string ItemNameStorageHopper = "IR_Placeable_StorageHopper";
        public const string ItemNameSmallSprinkler = "IR_Placeable_SmallSprinkler";
        public const string ItemNameInductionCooker = "IR_InductionCooker";
        public const string ItemNameMultimeter = "IR_Multimeter";
        public const string ItemNameCapacitorBank = "IR_Placeable_CapacitorBank";
        public const string ItemNameEjectionSeat = "IR_Placeable_EjectionSeat";
        public const string ItemNameGeneEditor = "IR_Placeable_GeneEditor";
        public const string ItemNameGeneDataDisk = "IR_Item_GeneDataDisk";
        public const string ItemNameSupercomputer = "IR_Placeable_Supercomputer";
        public const string ItemNameAdvancedChip = "IR_Item_AdvancedChip";
        public const string ItemNameIndustrialDesalinator = "IR_Placeable_IndustrialDesalinator";
        public const string ItemNameWaterTank = "IR_Placeable_WaterTank";
        public const string ItemNameWindTurbine = "IR_Placeable_WindTurbine";
        public const string ItemNameSolarPanel = "IR_Placeable_SolarPanel";
        public const string ItemNameBiofuelTurbine = "IR_Placeable_BiofuelTurbine";
        public const string ItemNameTrashCompactor = "IR_Placeable_TrashCompactor";
        public const string ItemNameDroneTradingStation = "IR_Placeable_DroneTradingStation";
        public const string ItemNameAutoAssembler = "IR_Placeable_AutoAssembler";
        public const string ItemNameNetExtractor = "IR_Placeable_NetExtractor";
        public const string ItemNameFarmBotStation = "IR_Placeable_FarmBotStation";
        public const string ItemNameFarmFenceBeacon = "IR_Placeable_FarmFenceBeacon";
    }
}
