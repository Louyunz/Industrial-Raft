using System.Collections.Generic;

namespace IndustrialRaft.Systems.Config
{
    public sealed class CraftingCostConfig
    {
        public string ItemName;
        public int Amount;
    }

    public sealed class ItemCraftingConfig
    {
        public bool Craftable;
        public string Category;
        public bool Learned;
        public bool LearnedFromBeginning;
        public string SubCategory;
        public int SubCategoryOrder;
        public int AmountToCraft;
        public List<CraftingCostConfig> Costs = new List<CraftingCostConfig>();
    }

    public sealed class ElectricToolConfig
    {
        public int MaxCharge;
        public float CooldownMultiplier;

        // Knife
        public bool HasMeleeDamage;
        public int MeleeDamage;
        public bool HasMeleeRange;
        public float MeleeRange;
        public bool HasMeleeSphereRadius;
        public float MeleeSphereRadius;

        // Bow
        public bool HasChargeSpeedMultiplier;
        public float ChargeSpeedMultiplier;
        public bool HasThrowForceMultiplier;
        public float ThrowForceMultiplier;

        // Axe
        public bool HasChopBlockTime;
        public float ChopBlockTime;

        // Shovel
        public bool HasShovelRange;
        public float ShovelRange;
        public bool HasChannelTimeMultiplier;
        public float ChannelTimeMultiplier;
    }

    public sealed class ElectricToolRechargeConfig
    {
        public float FullChargeEnergyWh;
        public string InventoryBatteryItem;
        public int ToolChargePerBatteryUse;
    }

    public sealed class ItemConfigEntry
    {
        public string UniqueName;
        public int StackSize;
        public ItemCraftingConfig Crafting;
        public ElectricToolConfig ElectricTool;
    }

    public sealed class ItemsConfigRoot
    {
        public bool IsLoaded;
        public ElectricToolRechargeConfig ElectricToolRecharge;
        public Dictionary<string, ItemConfigEntry> Items =
            new Dictionary<string, ItemConfigEntry>(System.StringComparer.OrdinalIgnoreCase);
    }

    public sealed class PowerGridConfig
    {
        public float WattsPerUsePerMin;
        public float HighLoadThreshold;
        public float MaxConnectorLengthMeters;
        public float UnknownVanillaConsumerFallbackW;
    }

    public sealed class GeneratorFuelConfig
    {
        public string ItemName;
        public float Seconds;
        public string Label;
    }

    public sealed class PrototypeGeneratorConfig
    {
        public float BaseOutputW;
        public float[] GearMultipliers = new float[0];
        public float MaxFuelSeconds;
        public List<GeneratorFuelConfig> Fuels = new List<GeneratorFuelConfig>();
    }

    public sealed class WindTurbineConfig
    {
        public float BaseOutputW;
        public float MinOutputW;
        public float MaxOutputW;
        public float HeightBonusMaxW;
        public float HeightBonusMaxMeters;
        public float SpeedBonusPerMps;
        public float MaxSpeedBonusW;
        public float GustAmplitudeW;
        public float GustPeriodSeconds;
    }

    public sealed class SolarPanelConfig
    {
        public float PeakOutputW;
        public float SunriseHour;
        public float SunsetHour;
    }

    public sealed class BiofuelTurbineConfig
    {
        public float BaseOutputW;
        public float[] GearMultipliers = new float[0];
        public float MaxFuelUnits;
        public float FuelPerBiofuelItem;
        public float BaseFuelBurnPerSec;
        public float IdleBurnFraction;
        public string FuelItemName;
    }

    public sealed class BatteryBankConfig
    {
        public float CapacityWh;
        public float MaxChargeW;
        public float MaxDischargeW;
        public float BaseSelfDischargeW;
    }

    public sealed class CapacitorBankConfig
    {
        public float CapacityWh;
        public float MaxChargeW;
        public float MaxDischargeW;
        public float BaseSelfDischargeW;
    }

    public sealed class IndustrialLampConfig
    {
        public float RatedPowerW;
        public float LitLightIntensity;
    }

    public sealed class ElectricEngineConfig
    {
        public float RatedPowerW;
        public int MotorStrength;
        public int ExtraMotorStrength;
        public float RaftSpeed;
    }

    public sealed class ToolChargingStationConfig
    {
        public float RatedPowerW;
        public float ChargeRateFractionPerSec;
    }

    public sealed class ProcessorOperatingModeConfig
    {
        public int Id;
        public string Label;
        public float SpeedMultiplier;
        public float PowerMultiplier;
    }

    public sealed class ProcessorMachineConfig
    {
        public string MachineKey;
        public float RatedPowerW;
        public int MaxInputQueue;
        public int MaxOutputBuffer;
        public int MaxByproductBuffer;
        public float FeedDurationSeconds;
        public string FluidRequirement;
        public float FluidCapacity;
        public float FluidPerBatch;
    }

    public sealed class ProcessorsConfig
    {
        public List<ProcessorOperatingModeConfig> OperatingModes = new List<ProcessorOperatingModeConfig>();
        public Dictionary<string, ProcessorMachineConfig> Machines =
            new Dictionary<string, ProcessorMachineConfig>(System.StringComparer.OrdinalIgnoreCase);
    }

    public sealed class PhasedArrayRadarConfig
    {
        public float RatedPowerW;
        public float BioScanRadiusMeters;
        public float DefaultDisplayRangeMeters;
        public float DefaultTerrainScanRadiusMeters;
    }

    public sealed class RadarTerminalConfig
    {
        public float RatedPowerW;
        public float[] StandardRangesMeters = new float[0];
        public float[] TerrainRangesMeters = new float[0];
    }

    public sealed class CationCannonConfig
    {
        public float ChargingPowerW;
        public float StandbyPowerW;
        public float ChargeDurationSeconds;
        public float MaxRangeMeters;
        public float DirectDamage;
        public float SplashDamage;
        public float SplashRadiusMeters;
        public float FreshWaterCapacity;
        public float FreshWaterPerShot;
        public bool HullDamageEnabled = true;
        public float HullDirectDamage = 220f;
        public float HullSplashDamage = 160f;
        public float HullSplashRadiusMeters = 5.5f;
        public float ReinforcedHullDamageMultiplier = 0.40f;
        public bool PreserveLastHostFoundation = true;
    }

    public sealed class SmallSprinklerConfig
    {
        public float ActivePowerW;
        public float StandbyPowerW;
        public float FreshWaterCapacity;
        public float FreshWaterPerPlot;
        public float ScanIntervalSeconds;
        public float CoverageHalfExtentMeters;
        public float VerticalToleranceMeters;
    }

    public sealed class IndustrialDesalinatorConfig
    {
        public float ActivePowerW;
        public float StandbyPowerW;
        public float FreshWaterCapacity;
        public float SeawaterBufferCapacity;
        public float ProductionRatePerSec;
        public float SeawaterMaxDeckY;
    }

    public sealed class IndustrialWaterTankConfig
    {
        public float FreshWaterCapacity;
        public float MaxPipeTransferRatePerSec;
    }

    public sealed class WaterNetworkConfig
    {
        public float EqualizationDeadbandRatio;
        public int DefaultConsumerPriority;
        public int DefaultBufferPriority;
        public Dictionary<string, int> SinkPriorities =
            new Dictionary<string, int>(System.StringComparer.OrdinalIgnoreCase);

        public int ResolveSinkPriority(string itemUniqueName, bool isBuffer)
        {
            if (!string.IsNullOrEmpty(itemUniqueName) && SinkPriorities != null)
            {
                int configured;
                if (SinkPriorities.TryGetValue(itemUniqueName, out configured))
                {
                    return configured;
                }
            }
            return isBuffer ? DefaultBufferPriority : DefaultConsumerPriority;
        }
    }

    public sealed class InductionCookerConfig
    {
        public float ActivePowerW;
        public float StandbyPowerW;
    }

    public sealed class EjectionSeatConfig
    {
        public float ChargingPowerW;
        public float StandbyPowerW;
        public float ChargeDurationSeconds;
        public float MinPitchDeg;
        public float MaxPitchDeg;
        public float DefaultPitchDeg;
        public float MinSpeedMps;
        public float MaxSpeedMps;
        public float DefaultSpeedMps;
        public int MinCountdownSec;
        public int MaxCountdownSec;
        public int DefaultCountdownSec;
    }

    public sealed class GeneEditorConfig
    {
        public float ActivePowerW;
        public float StandbyPowerW;
        public float ExtractDurationSeconds;
        public float SpliceDurationSeconds;
    }

    public sealed class SupercomputerConfig
    {
        public float ActivePowerW;
        public float StandbyPowerW;
        public float HashBlocksPerSecond;
        public float WaterCapacity;
        public int MaxBoardBuffer;
    }

    public sealed class ConveyorBeltConfig
    {
        public float Speed1xMetersPerSec;
        public float Speed2xMetersPerSec;
        public float MaxSingleItemLengthMeters;
        public float MinBeltLengthMeters;
        public float MinItemSpacingMeters;
    }

    public sealed class StorageHopperConfig
    {
        public float TransitDuration1xSec;
        public float TransitDuration2xSec;
        public float PostTransferCooldown1xSec;
        public float PostTransferCooldown2xSec;
    }

    public sealed class LogisticsConfig
    {
        public ConveyorBeltConfig ConveyorBelt;
        public StorageHopperConfig StorageHopper;
    }

    public sealed class NetExtractorConfig
    {
        public float ActivePowerW;
        public float StandbyPowerW;
        public float Interval1xSec;
        public float Interval2xSec;
        public int BufferCapacity;
        public int BarrelMinFreeSlots;
        public int CoverageHalfWidthCells;
        public float RearOffsetMeters;
    }

    public sealed class FarmBotStationConfig
    {
        public float ActivePowerW;
        public float StandbyPowerW;
        public int SeedBufferCapacity;
        public int OutputBufferCapacity;
        public int BotCargoCapacity;
        public int MinFreeCargoForHarvest;
        public float BotMoveSpeed1xMps;
        public float BotMoveSpeed2xMps;
        public float WorkDuration1xSec;
        public float WorkDuration2xSec;
        public bool AllowTreeHarvest;
    }

    public sealed class BiofuelFactoryConfig
    {
        public float ActivePowerW;
        public float StandbyPowerW;
        public float BiomassCapacity;
        public float HoneyCapacity;
        public float FuelTankCapacity;
        public float BiomassPerCycle;
        public float HoneyPerCycle;
        public float FuelPerCycle;
        public float CycleDurationSeconds;
        public float FuelPerBiofuelItem;
        public float PipeReserveFuelUnits;
        public float PipePushRatePerSec;
        public int MaxOutputBuffer;
        public string HoneyItemName = "HoneyComb";
        public string OutputItemName = "BioFuel";
        public Dictionary<string, float> BiomassValues =
            new Dictionary<string, float>(System.StringComparer.OrdinalIgnoreCase);
    }

    public sealed class DigitalStorageConfig
    {
        public float DriveBasePowerW = 40f;
        public float DrivePerDiskPowerW = 10f;
        public float BusBasePowerW = 25f;
        public float TerminalBasePowerW = 15f;
        public float WirelessApBasePowerW = 30f;
        public float DataCablePowerW = 0f;
        public float WirelessApRangeM = 120f;
        public float FiberMaxLengthM = 24f;
        public float DriveWirelessRangeM = 45f;
        public float BusWirelessRangeM = 120f;
        public int Disk1KMaxItems = 1024;
        public int Disk1KMaxTypes = 16;
        public int Disk4KMaxItems = 4096;
        public int Disk4KMaxTypes = 32;
        public int Disk16KMaxItems = 16384;
        public int Disk16KMaxTypes = 64;
        public float StateBroadcastThrottleSeconds = 0.5f;
    }

    public sealed class MachinesConfigRoot
    {
        public bool IsLoaded;
        public PowerGridConfig PowerGrid;
        public PrototypeGeneratorConfig PrototypeGenerator;
        public WindTurbineConfig WindTurbine;
        public SolarPanelConfig SolarPanel;
        public BiofuelTurbineConfig BiofuelTurbine;
        public BiofuelFactoryConfig BiofuelFactory;
        public BatteryBankConfig BatteryBank;
        public CapacitorBankConfig CapacitorBank;
        public IndustrialLampConfig IndustrialLamp;
        public ElectricEngineConfig ElectricEngine;
        public ToolChargingStationConfig ToolChargingStation;
        public ProcessorsConfig Processors;
        public PhasedArrayRadarConfig PhasedArrayRadar;
        public RadarTerminalConfig RadarTerminal;
        public CationCannonConfig CationCannon;
        public SmallSprinklerConfig SmallSprinkler;
        public IndustrialDesalinatorConfig IndustrialDesalinator;
        public IndustrialWaterTankConfig IndustrialWaterTank;
        public WaterNetworkConfig WaterNetwork;
        public InductionCookerConfig InductionCooker;
        public EjectionSeatConfig EjectionSeat;
        public GeneEditorConfig GeneEditor;
        public SupercomputerConfig Supercomputer;
        public LogisticsConfig Logistics;
        public NetExtractorConfig NetExtractor;
        public FarmBotStationConfig FarmBotStation;
        public ShallowMiningPlatformConfig ShallowMiningPlatform;
        public DeepMiningPlatformConfig DeepMiningPlatform;
        public DigitalStorageConfig DigitalStorage;
    }

    public sealed class ProcessingRecipeConfig
    {
        public string Machine;
        public string InputItem;
        public int InputCount;
        public string OutputItem;
        public int OutputCount;
        public string ByproductItem;
        public int ByproductCount;
        public float ByproductChance;
        public float DurationSeconds;
        public bool ExplodesOnProcess;
        public string Label;
    }

    public sealed class RecipesConfigRoot
    {
        public bool IsLoaded;
        public List<ProcessingRecipeConfig> Recipes = new List<ProcessingRecipeConfig>();
    }

    public sealed class TechTreeNodeConfig
    {
        public string Id;
        public string LocKey;
        public int Tier;
        public int Column = -1; // -1 = 未指定，由 TechTreeCatalog 自动分列
        public int Row = -1;    // -1 = 未指定，由 TechTreeCatalog 自动排版
        public string ChipItem;
        public int CircuitBoardsRequired;
        public int HashBlocksRequired;
        public float WaterRequired;
        public string[] Prerequisites = new string[0];
        public string[] UnlockedItems = new string[0];
    }

    public sealed class TechTreeConfigRoot
    {
        public bool IsLoaded;
        public string CircuitBoardItem = string.Empty;
        public string AdvancedChipItem = string.Empty;
        public List<TechTreeNodeConfig> Nodes = new List<TechTreeNodeConfig>();
    }

    public sealed class TrashCompactorRuleConfig
    {
        public string Item;
        public int Points;
    }

    public sealed class TrashCompactorConfigRoot
    {
        public bool IsLoaded;
        public string OutputItem = string.Empty;
        public int PointsPerCube;
        public int MaxInputPoints;
        public int MaxOutputCubes;
        public float CycleDurationSeconds;
        public float ActivePowerW;
        public float StandbyPowerW;
        public List<TrashCompactorRuleConfig> Rules = new List<TrashCompactorRuleConfig>();
        public Dictionary<string, int> PointsByItem = new Dictionary<string, int>(System.StringComparer.OrdinalIgnoreCase);
    }

    public sealed class DroneTradeOfferConfig
    {
        public string Id;
        public string RewardItem;
        public int RewardCount;
        public int CostCubes;
        public float FlightSeconds;
        public int Tier;
    }

    public sealed class DroneTradingConfigRoot
    {
        public bool IsLoaded;
        public string CurrencyItem = string.Empty;
        public int MaxCurrencyBuffer;
        public int MaxOutputBuffer;
        public float DefaultFlightDurationSeconds;
        public float ActivePowerW;
        public float StandbyPowerW;
        public List<DroneTradeOfferConfig> Offers = new List<DroneTradeOfferConfig>();
    }

    public sealed class AssemblerIngredientConfig
    {
        public string Item;
        public int Count;
    }

    public sealed class AssemblerRecipeConfig
    {
        public string Id;
        public string OutputItem;
        public int OutputCount;
        public float DurationSeconds;
        public List<AssemblerIngredientConfig> Ingredients = new List<AssemblerIngredientConfig>();
    }

    public sealed class AutoAssemblerConfigRoot
    {
        public bool IsLoaded;
        public float ActivePowerW;
        public float StandbyPowerW;
        public int MaxInputPerSlot;
        public int MaxOutputBuffer;
        public List<AssemblerRecipeConfig> Recipes = new List<AssemblerRecipeConfig>();
    }

    public sealed class ShallowMiningPlatformConfig
    {
        public float ActivePowerW;
        public float StandbyPowerW;
        public float ScanRadiusMeters;
        public float HarvestDurationSeconds;
        public int MaxOutputBuffer;
    }

    public sealed class DeepMiningPlatformConfig
    {
        public float ActivePowerW;
        public float StandbyPowerW;
        public float FreshWaterCapacity;
        public float FreshWaterPerCycle;
        public float DeployDurationSeconds;
        public float CycleDurationSeconds;
        public int ChargesPerDrillBit;
        public int MaxBufferedDrillBits;
        public int MaxOutputBuffer;
        public int SonarGridRadius;
    }

    public sealed class MiningDropWeightConfig
    {
        public string Item;
        public int Weight;
    }

    public sealed class DeepVeinRuleConfig
    {
        public string Kind;
        public int SpawnWeight;
        public int MinReserve;
        public int MaxReserve;
        public List<MiningDropWeightConfig> Drops = new List<MiningDropWeightConfig>();
    }

    public sealed class MiningConfigRoot
    {
        public bool IsLoaded;
        public float CellSizeMeters;
        public List<DeepVeinRuleConfig> Veins = new List<DeepVeinRuleConfig>();
    }
}
