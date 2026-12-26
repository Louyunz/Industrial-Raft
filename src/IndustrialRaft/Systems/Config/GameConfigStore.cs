using System;
using System.Collections.Generic;
using IndustrialRaft.Utils;

namespace IndustrialRaft.Systems.Config
{
    /// <summary>
    /// 集中式 JSON 配置读取与严格校验中心（零 Unity 依赖，与游戏数值彻底解耦）：
    /// - 负责加载 items.json、machines.json、recipes.json；
    /// - 代码内不包含任何硬编码数值回退：缺失文件、JSON 语法错误、缺失节或字段时一律留空（0 / null / 空集合）
    ///   并通过 ErrorLogger 输出明确错误日志，绝不静默兜底。
    /// </summary>
    public static class GameConfigStore
    {
        public const string ItemsConfigResource = "IndustrialRaft.Assets.items.json";
        public const string MachinesConfigResource = "IndustrialRaft.Assets.machines.json";
        public const string RecipesConfigResource = "IndustrialRaft.Assets.recipes.json";
        public const string TechTreeConfigResource = "IndustrialRaft.Assets.tech_tree.json";
        public const string TrashCompactorConfigResource = "IndustrialRaft.Assets.trash_compactor.json";
        public const string DroneTradingConfigResource = "IndustrialRaft.Assets.drone_trading.json";
        public const string AutoAssemblerConfigResource = "IndustrialRaft.Assets.assembler_recipes.json";
        public const string MiningConfigResource = "IndustrialRaft.Assets.mining.json";

        private static readonly object SyncLock = new object();
        private static readonly HashSet<string> ReportedRuntimeErrors = new HashSet<string>(StringComparer.Ordinal);

        private static Func<string, string> _textProvider;
        private static Action<string> _errorLogger;
        private static Action<string> _infoLogger;

        private static bool _loaded;
        private static int _loadVersion;
        private static ItemsConfigRoot _items = new ItemsConfigRoot();
        private static MachinesConfigRoot _machines = new MachinesConfigRoot();
        private static RecipesConfigRoot _recipes = new RecipesConfigRoot();
        private static TechTreeConfigRoot _techTree = new TechTreeConfigRoot();
        private static TrashCompactorConfigRoot _trashCompactor = new TrashCompactorConfigRoot();
        private static DroneTradingConfigRoot _droneTrading = new DroneTradingConfigRoot();
        private static AutoAssemblerConfigRoot _autoAssembler = new AutoAssemblerConfigRoot();
        private static MiningConfigRoot _mining = new MiningConfigRoot();
        private static readonly List<DroneTradeOfferConfig> _externalDroneTradeOffers = new List<DroneTradeOfferConfig>();

        public static void ConfigureProviders(
            Func<string, string> textProvider,
            Action<string> errorLogger,
            Action<string> infoLogger)
        {
            lock (SyncLock)
            {
                _textProvider = textProvider;
                _errorLogger = errorLogger;
                _infoLogger = infoLogger;
            }
        }

        public static ItemsConfigRoot Items
        {
            get
            {
                EnsureLoaded();
                return _items;
            }
        }

        public static MachinesConfigRoot Machines
        {
            get
            {
                EnsureLoaded();
                return _machines;
            }
        }

        public static RecipesConfigRoot Recipes
        {
            get
            {
                EnsureLoaded();
                return _recipes;
            }
        }

        public static TechTreeConfigRoot TechTree
        {
            get
            {
                EnsureLoaded();
                return _techTree;
            }
        }

        public static TrashCompactorConfigRoot TrashCompactor
        {
            get
            {
                EnsureLoaded();
                return _trashCompactor;
            }
        }

        public static DroneTradingConfigRoot DroneTrading
        {
            get
            {
                EnsureLoaded();
                return _droneTrading;
            }
        }

        public static AutoAssemblerConfigRoot AutoAssembler
        {
            get
            {
                EnsureLoaded();
                return _autoAssembler;
            }
        }

        public static MiningConfigRoot Mining
        {
            get
            {
                EnsureLoaded();
                return _mining;
            }
        }

        public static int LoadVersion
        {
            get
            {
                EnsureLoaded();
                return _loadVersion;
            }
        }

        public static void ReloadAll()
        {
            lock (SyncLock)
            {
                ReportedRuntimeErrors.Clear();
                string itemsJson = ReadConfigText(ItemsConfigResource);
                string machinesJson = ReadConfigText(MachinesConfigResource);
                string recipesJson = ReadConfigText(RecipesConfigResource);
                string techTreeJson = ReadConfigText(TechTreeConfigResource);
                string trashCompactorJson = ReadConfigText(TrashCompactorConfigResource);
                string droneTradingJson = ReadConfigText(DroneTradingConfigResource);
                string autoAssemblerJson = ReadConfigText(AutoAssemblerConfigResource);
                string miningJson = ReadConfigText(MiningConfigResource);
                LoadFromRawJsonInternal(itemsJson, machinesJson, recipesJson, techTreeJson, trashCompactorJson, droneTradingJson, autoAssemblerJson, miningJson);
            }
        }

        public static void LoadFromRawJson(string itemsJson, string machinesJson, string recipesJson)
        {
            LoadFromRawJson(itemsJson, machinesJson, recipesJson, null, null, null, null, null);
        }

        public static void LoadFromRawJson(string itemsJson, string machinesJson, string recipesJson, string techTreeJson)
        {
            LoadFromRawJson(itemsJson, machinesJson, recipesJson, techTreeJson, null, null, null, null);
        }

        public static void LoadFromRawJson(
            string itemsJson,
            string machinesJson,
            string recipesJson,
            string techTreeJson,
            string trashCompactorJson,
            string droneTradingJson)
        {
            LoadFromRawJson(itemsJson, machinesJson, recipesJson, techTreeJson, trashCompactorJson, droneTradingJson, null, null);
        }

        public static void LoadFromRawJson(
            string itemsJson,
            string machinesJson,
            string recipesJson,
            string techTreeJson,
            string trashCompactorJson,
            string droneTradingJson,
            string autoAssemblerJson)
        {
            LoadFromRawJson(itemsJson, machinesJson, recipesJson, techTreeJson, trashCompactorJson, droneTradingJson, autoAssemblerJson, null);
        }

        public static void LoadFromRawJson(
            string itemsJson,
            string machinesJson,
            string recipesJson,
            string techTreeJson,
            string trashCompactorJson,
            string droneTradingJson,
            string autoAssemblerJson,
            string miningJson)
        {
            lock (SyncLock)
            {
                ReportedRuntimeErrors.Clear();
                LoadFromRawJsonInternal(itemsJson, machinesJson, recipesJson, techTreeJson, trashCompactorJson, droneTradingJson, autoAssemblerJson, miningJson);
            }
        }

        public static void ResetForTests()
        {
            lock (SyncLock)
            {
                ReportedRuntimeErrors.Clear();
                _loaded = false;
                _loadVersion++;
                _items = new ItemsConfigRoot();
                _machines = new MachinesConfigRoot();
                _recipes = new RecipesConfigRoot();
                _techTree = new TechTreeConfigRoot();
                _trashCompactor = new TrashCompactorConfigRoot();
                _droneTrading = new DroneTradingConfigRoot();
                _autoAssembler = new AutoAssemblerConfigRoot();
                _mining = new MiningConfigRoot();
                _externalDroneTradeOffers.Clear();
            }
        }

        public static void ReportError(string message)
        {
            string full = "[IndustrialRaft][Config] " + message;
            Action<string> logger = _errorLogger;
            if (logger != null)
            {
                logger(full);
            }
            else
            {
                Console.Error.WriteLine(full);
            }
        }

        public static void ReportErrorOnce(string dedupKey, string message)
        {
            lock (SyncLock)
            {
                if (!ReportedRuntimeErrors.Add(dedupKey))
                {
                    return;
                }
            }
            ReportError(message);
        }

        public static ItemConfigEntry GetItemConfig(string uniqueName)
        {
            EnsureLoaded();
            if (string.IsNullOrEmpty(uniqueName))
            {
                return null;
            }
            ItemConfigEntry entry;
            if (_items.Items.TryGetValue(uniqueName, out entry))
            {
                return entry;
            }
            ReportErrorOnce(
                "missing_item:" + uniqueName,
                "items.json 中未找到物品 '" + uniqueName + "' 的配置，合成表与物品参数将留空。");
            return null;
        }

        public static ElectricToolRechargeConfig GetElectricToolRechargeConfig()
        {
            EnsureLoaded();
            if (_items.ElectricToolRecharge == null)
            {
                ReportErrorOnce(
                    "missing_section:items.electricToolRecharge",
                    "items.json 中缺少 'electricToolRecharge' 配置，电动工具充能参数将留空。");
            }
            return _items.ElectricToolRecharge;
        }

        public static PowerGridConfig GetPowerGridConfig()
        {
            EnsureLoaded();
            if (_machines.PowerGrid == null)
            {
                ReportErrorOnce(
                    "missing_section:machines.powerGrid",
                    "machines.json 中缺少 'powerGrid' 配置，电网全局参数将留空。");
            }
            return _machines.PowerGrid;
        }

        public static FarmBotStationConfig GetFarmBotStationConfig()
        {
            EnsureLoaded();
            if (_machines.FarmBotStation == null)
            {
                ReportErrorOnce(
                    "missing_section:machines.farmBotStation",
                    "machines.json 中缺少 'farmBotStation' 配置，农田机器人基站参数将使用默认值。");
            }
            return _machines.FarmBotStation;
        }

        public static ShallowMiningPlatformConfig GetShallowMiningPlatformConfig()
        {
            EnsureLoaded();
            if (_machines.ShallowMiningPlatform == null)
            {
                ReportErrorOnce(
                    "missing_section:machines.shallowMiningPlatform",
                    "machines.json 中缺少 'shallowMiningPlatform' 配置，浅海采矿平台参数将使用默认值。");
            }
            return _machines.ShallowMiningPlatform;
        }

        public static DeepMiningPlatformConfig GetDeepMiningPlatformConfig()
        {
            EnsureLoaded();
            if (_machines.DeepMiningPlatform == null)
            {
                ReportErrorOnce(
                    "missing_section:machines.deepMiningPlatform",
                    "machines.json 中缺少 'deepMiningPlatform' 配置，深海采矿平台参数将使用默认值。");
            }
            return _machines.DeepMiningPlatform;
        }

        public static DigitalStorageConfig GetDigitalStorageConfig()
        {
            EnsureLoaded();
            if (_machines.DigitalStorage == null)
            {
                ReportErrorOnce(
                    "missing_section:machines.digitalStorage",
                    "machines.json 中缺少 'digitalStorage' 配置，数字存储网络参数将留空。");
            }
            return _machines.DigitalStorage;
        }

        public static PrototypeGeneratorConfig GetPrototypeGeneratorConfig()
        {
            EnsureLoaded();
            if (_machines.PrototypeGenerator == null)
            {
                ReportErrorOnce(
                    "missing_section:machines.prototypeGenerator",
                    "machines.json 中缺少 'prototypeGenerator' 配置，原型电机参数将留空。");
            }
            return _machines.PrototypeGenerator;
        }

        public static WindTurbineConfig GetWindTurbineConfig()
        {
            EnsureLoaded();
            if (_machines.WindTurbine == null)
            {
                ReportErrorOnce(
                    "missing_section:machines.windTurbine",
                    "machines.json 中缺少 'windTurbine' 配置，工业风力发电机参数将留空。");
            }
            return _machines.WindTurbine;
        }

        public static SolarPanelConfig GetSolarPanelConfig()
        {
            EnsureLoaded();
            if (_machines.SolarPanel == null)
            {
                ReportErrorOnce(
                    "missing_section:machines.solarPanel",
                    "machines.json 中缺少 'solarPanel' 配置，工业太阳能光伏板参数将留空。");
            }
            return _machines.SolarPanel;
        }

        public static BiofuelTurbineConfig GetBiofuelTurbineConfig()
        {
            EnsureLoaded();
            if (_machines.BiofuelTurbine == null)
            {
                ReportErrorOnce(
                    "missing_section:machines.biofuelTurbine",
                    "machines.json 中缺少 'biofuelTurbine' 配置，高功率生物燃料涡轮发电机参数将留空。");
            }
            return _machines.BiofuelTurbine;
        }

        public static BatteryBankConfig GetBatteryBankConfig()
        {
            EnsureLoaded();
            if (_machines.BatteryBank == null)
            {
                ReportErrorOnce(
                    "missing_section:machines.batteryBank",
                    "machines.json 中缺少 'batteryBank' 配置，储电模块参数将留空。");
            }
            return _machines.BatteryBank;
        }

        public static CapacitorBankConfig GetCapacitorBankConfig()
        {
            EnsureLoaded();
            if (_machines.CapacitorBank == null)
            {
                ReportErrorOnce(
                    "missing_section:machines.capacitorBank",
                    "machines.json 中缺少 'capacitorBank' 配置，电容模块参数将留空。");
            }
            return _machines.CapacitorBank;
        }

        public static IndustrialLampConfig GetIndustrialLampConfig()
        {
            EnsureLoaded();
            if (_machines.IndustrialLamp == null)
            {
                ReportErrorOnce(
                    "missing_section:machines.industrialLamp",
                    "machines.json 中缺少 'industrialLamp' 配置，工业电灯参数将留空。");
            }
            return _machines.IndustrialLamp;
        }

        public static ElectricEngineConfig GetElectricEngineConfig()
        {
            EnsureLoaded();
            if (_machines.ElectricEngine == null)
            {
                ReportErrorOnce(
                    "missing_section:machines.electricEngine",
                    "machines.json 中缺少 'electricEngine' 配置，电动推进引擎参数将留空。");
            }
            return _machines.ElectricEngine;
        }

        public static ToolChargingStationConfig GetToolChargingStationConfig()
        {
            EnsureLoaded();
            if (_machines.ToolChargingStation == null)
            {
                ReportErrorOnce(
                    "missing_section:machines.toolChargingStation",
                    "machines.json 中缺少 'toolChargingStation' 配置，工具充电站参数将留空。");
            }
            return _machines.ToolChargingStation;
        }

        public static BiofuelFactoryConfig GetBiofuelFactoryConfig()
        {
            EnsureLoaded();
            if (_machines.BiofuelFactory == null)
            {
                ReportErrorOnce(
                    "missing_section:machines.biofuelFactory",
                    "machines.json 中缺少 'biofuelFactory' 配置，生物燃料工厂参数将留空。");
            }
            return _machines.BiofuelFactory;
        }

        public static ProcessorsConfig GetProcessorsConfig()
        {
            EnsureLoaded();
            if (_machines.Processors == null)
            {
                ReportErrorOnce(
                    "missing_section:machines.processors",
                    "machines.json 中缺少 'processors' 配置，加工机参数将留空。");
            }
            return _machines.Processors;
        }

        public static ProcessorMachineConfig GetProcessorMachineConfig(string machineKey)
        {
            ProcessorsConfig procs = GetProcessorsConfig();
            if (procs == null || string.IsNullOrEmpty(machineKey))
            {
                return null;
            }
            ProcessorMachineConfig cfg;
            if (procs.Machines.TryGetValue(machineKey, out cfg))
            {
                return cfg;
            }
            ReportErrorOnce(
                "missing_processor:" + machineKey,
                "machines.json -> processors.machines 中未找到机器 '" + machineKey + "' 的配置，参数将留空。");
            return null;
        }

        public static ProcessorOperatingModeConfig GetProcessorOperatingMode(int modeId)
        {
            ProcessorsConfig procs = GetProcessorsConfig();
            if (procs == null || procs.OperatingModes == null || procs.OperatingModes.Count == 0)
            {
                ReportErrorOnce(
                    "missing_processor_modes",
                    "machines.json -> processors.operatingModes 为空，加工机工作模式参数将留空。");
                return null;
            }
            for (int i = 0; i < procs.OperatingModes.Count; i++)
            {
                if (procs.OperatingModes[i].Id == modeId)
                {
                    return procs.OperatingModes[i];
                }
            }
            ReportErrorOnce(
                "missing_processor_mode:" + modeId,
                "machines.json -> processors.operatingModes 中未找到 id=" + modeId + " 的工作模式配置，参数将留空。");
            return null;
        }

        public static PhasedArrayRadarConfig GetPhasedArrayRadarConfig()
        {
            EnsureLoaded();
            if (_machines.PhasedArrayRadar == null)
            {
                ReportErrorOnce(
                    "missing_section:machines.phasedArrayRadar",
                    "machines.json 中缺少 'phasedArrayRadar' 配置，相控阵雷达参数将留空。");
            }
            return _machines.PhasedArrayRadar;
        }

        public static RadarTerminalConfig GetRadarTerminalConfig()
        {
            EnsureLoaded();
            if (_machines.RadarTerminal == null)
            {
                ReportErrorOnce(
                    "missing_section:machines.radarTerminal",
                    "machines.json 中缺少 'radarTerminal' 配置，雷达终端参数将留空。");
            }
            return _machines.RadarTerminal;
        }

        public static CationCannonConfig GetCationCannonConfig()
        {
            EnsureLoaded();
            if (_machines.CationCannon == null)
            {
                ReportErrorOnce(
                    "missing_section:machines.cationCannon",
                    "machines.json 中缺少 'cationCannon' 配置，舰载阳离子炮参数将留空。");
            }
            return _machines.CationCannon;
        }

        public static SmallSprinklerConfig GetSmallSprinklerConfig()
        {
            EnsureLoaded();
            if (_machines.SmallSprinkler == null)
            {
                ReportErrorOnce(
                    "missing_section:machines.smallSprinkler",
                    "machines.json 中缺少 'smallSprinkler' 配置，小型洒水器参数将留空。");
            }
            return _machines.SmallSprinkler;
        }

        public static IndustrialDesalinatorConfig GetIndustrialDesalinatorConfig()
        {
            EnsureLoaded();
            if (_machines.IndustrialDesalinator == null)
            {
                ReportErrorOnce(
                    "missing_section:machines.industrialDesalinator",
                    "machines.json 中缺少 'industrialDesalinator' 配置，工业反渗透净水机参数将留空。");
            }
            return _machines.IndustrialDesalinator;
        }

        public static IndustrialWaterTankConfig GetIndustrialWaterTankConfig()
        {
            EnsureLoaded();
            if (_machines.IndustrialWaterTank == null)
            {
                ReportErrorOnce(
                    "missing_section:machines.industrialWaterTank",
                    "machines.json 中缺少 'industrialWaterTank' 配置，工业储水罐参数将留空。");
            }
            return _machines.IndustrialWaterTank;
        }

        public static WaterNetworkConfig GetWaterNetworkConfig()
        {
            EnsureLoaded();
            if (_machines.WaterNetwork == null)
            {
                ReportErrorOnce(
                    "missing_section:machines.waterNetwork",
                    "machines.json 中缺少 'waterNetwork' 配置，淡水管网供水优先级参数将留空。");
            }
            return _machines.WaterNetwork;
        }

        public static InductionCookerConfig GetInductionCookerConfig()
        {
            EnsureLoaded();
            if (_machines.InductionCooker == null)
            {
                ReportErrorOnce(
                    "missing_section:machines.inductionCooker",
                    "machines.json 中缺少 'inductionCooker' 配置，电磁炉参数将留空。");
            }
            return _machines.InductionCooker;
        }

        public static EjectionSeatConfig GetEjectionSeatConfig()
        {
            EnsureLoaded();
            if (_machines.EjectionSeat == null)
            {
                ReportErrorOnce(
                    "missing_section:machines.ejectionSeat",
                    "machines.json 中缺少 'ejectionSeat' 配置，电磁弹射座椅参数将留空。");
            }
            return _machines.EjectionSeat;
        }

        public static GeneEditorConfig GetGeneEditorConfig()
        {
            EnsureLoaded();
            if (_machines.GeneEditor == null)
            {
                ReportErrorOnce(
                    "missing_section:machines.geneEditor",
                    "machines.json 中缺少 'geneEditor' 配置，转基因编辑器参数将留空。");
            }
            return _machines.GeneEditor;
        }

        public static SupercomputerConfig GetSupercomputerConfig()
        {
            EnsureLoaded();
            if (_machines.Supercomputer == null)
            {
                ReportErrorOnce(
                    "missing_section:machines.supercomputer",
                    "machines.json 中缺少 'supercomputer' 配置，超级计算机参数将留空。");
            }
            return _machines.Supercomputer;
        }

        public static TrashCompactorConfigRoot GetTrashCompactorConfig()
        {
            EnsureLoaded();
            if (_trashCompactor == null || !_trashCompactor.IsLoaded)
            {
                ReportErrorOnce(
                    "missing_config:trash_compactor",
                    "trash_compactor.json 未成功加载，工业垃圾压缩机参数与回收规则将留空。");
                return null;
            }
            return _trashCompactor;
        }

        public static DroneTradingConfigRoot GetDroneTradingConfig()
        {
            EnsureLoaded();
            if (_droneTrading == null || !_droneTrading.IsLoaded)
            {
                ReportErrorOnce(
                    "missing_config:drone_trading",
                    "drone_trading.json 未成功加载，无人机交易站参数与商品清单将留空。");
                return null;
            }
            return _droneTrading;
        }

        /// <summary>
        /// 供外部联动 Mod 注册额外的无人机交易站报价（线程安全、顺序无关、ReloadAll 后自动保留，不覆盖同名内置报价）。
        /// </summary>
        public static bool RegisterExternalDroneTradeOffer(
            string id,
            string rewardItem,
            int rewardCount,
            int costCubes,
            float flightSeconds,
            int tier = 3)
        {
            if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(rewardItem))
            {
                ReportError("注册外部交易报价失败：id 与 rewardItem 不能为空。");
                return false;
            }

            string trimmedId = id.Trim();
            string trimmedReward = rewardItem.Trim();
            if (trimmedId.Length == 0 || trimmedReward.Length == 0)
            {
                ReportError("注册外部交易报价失败：id 与 rewardItem 不能为空白。");
                return false;
            }

            if (rewardCount <= 0 || costCubes <= 0 || flightSeconds <= 0f || float.IsNaN(flightSeconds) || float.IsInfinity(flightSeconds))
            {
                ReportError("注册外部交易报价 '" + trimmedId + "' 失败：rewardCount/costCubes/flightSeconds 须为有效正数。");
                return false;
            }

            int safeTier = tier >= 1 ? tier : 1;

            lock (SyncLock)
            {
                for (int i = 0; i < _externalDroneTradeOffers.Count; i++)
                {
                    DroneTradeOfferConfig existing = _externalDroneTradeOffers[i];
                    if (string.Equals(existing.Id, trimmedId, StringComparison.OrdinalIgnoreCase))
                    {
                        existing.RewardItem = trimmedReward;
                        existing.RewardCount = rewardCount;
                        existing.CostCubes = costCubes;
                        existing.FlightSeconds = flightSeconds;
                        existing.Tier = safeTier;

                        if (_loaded && _droneTrading != null && _droneTrading.IsLoaded && _droneTrading.Offers != null)
                        {
                            int liveIdx = FindDroneOfferIndex(_droneTrading.Offers, trimmedId);
                            if (liveIdx >= 0)
                            {
                                _droneTrading.Offers[liveIdx] = CloneDroneTradeOffer(existing);
                            }
                            else
                            {
                                _droneTrading.Offers.Add(CloneDroneTradeOffer(existing));
                            }
                        }
                        return true;
                    }
                }

                if (_loaded && _droneTrading != null && _droneTrading.IsLoaded && _droneTrading.Offers != null)
                {
                    if (FindDroneOfferIndex(_droneTrading.Offers, trimmedId) >= 0)
                    {
                        ReportError("注册外部交易报价 '" + trimmedId + "' 失败：与内置交易项 ID 冲突。");
                        return false;
                    }
                }

                DroneTradeOfferConfig offer = new DroneTradeOfferConfig();
                offer.Id = trimmedId;
                offer.RewardItem = trimmedReward;
                offer.RewardCount = rewardCount;
                offer.CostCubes = costCubes;
                offer.FlightSeconds = flightSeconds;
                offer.Tier = safeTier;

                _externalDroneTradeOffers.Add(offer);

                if (_loaded && _droneTrading != null && _droneTrading.IsLoaded && _droneTrading.Offers != null)
                {
                    _droneTrading.Offers.Add(CloneDroneTradeOffer(offer));
                }

                if (_infoLogger != null)
                {
                    _infoLogger("[IndustrialRaft][Config] Registered external drone trade offer: "
                        + trimmedId + " (" + costCubes + " cubes -> " + trimmedReward + " x" + rewardCount + ")");
                }
                return true;
            }
        }

        /// <summary>
        /// 移除已注册的外部无人机交易站报价（不会影响内置报价）。
        /// </summary>
        public static bool UnregisterExternalDroneTradeOffer(string id)
        {
            if (string.IsNullOrEmpty(id))
            {
                return false;
            }
            string trimmedId = id.Trim();
            if (trimmedId.Length == 0)
            {
                return false;
            }

            lock (SyncLock)
            {
                int extIdx = FindDroneOfferIndex(_externalDroneTradeOffers, trimmedId);
                if (extIdx < 0)
                {
                    return false;
                }
                _externalDroneTradeOffers.RemoveAt(extIdx);

                if (_droneTrading != null && _droneTrading.Offers != null)
                {
                    int liveIdx = FindDroneOfferIndex(_droneTrading.Offers, trimmedId);
                    if (liveIdx >= 0)
                    {
                        _droneTrading.Offers.RemoveAt(liveIdx);
                    }
                }
                return true;
            }
        }

        /// <summary>
        /// 清空所有外部注册的无人机交易站报价（主要供测试与卸载清理使用）。
        /// </summary>
        public static void ClearExternalDroneTradeOffers()
        {
            lock (SyncLock)
            {
                if (_droneTrading != null && _droneTrading.Offers != null)
                {
                    for (int i = 0; i < _externalDroneTradeOffers.Count; i++)
                    {
                        int liveIdx = FindDroneOfferIndex(_droneTrading.Offers, _externalDroneTradeOffers[i].Id);
                        if (liveIdx >= 0)
                        {
                            _droneTrading.Offers.RemoveAt(liveIdx);
                        }
                    }
                }
                _externalDroneTradeOffers.Clear();
            }
        }

        private static int FindDroneOfferIndex(List<DroneTradeOfferConfig> list, string id)
        {
            if (list == null || string.IsNullOrEmpty(id))
            {
                return -1;
            }
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] != null && string.Equals(list[i].Id, id, StringComparison.OrdinalIgnoreCase))
                {
                    return i;
                }
            }
            return -1;
        }

        private static DroneTradeOfferConfig CloneDroneTradeOffer(DroneTradeOfferConfig src)
        {
            DroneTradeOfferConfig copy = new DroneTradeOfferConfig();
            copy.Id = src.Id;
            copy.RewardItem = src.RewardItem;
            copy.RewardCount = src.RewardCount;
            copy.CostCubes = src.CostCubes;
            copy.FlightSeconds = src.FlightSeconds;
            copy.Tier = src.Tier;
            return copy;
        }

        private static void MergeExternalDroneTradeOffersLocked(DroneTradingConfigRoot root)
        {
            if (root == null || !root.IsLoaded || root.Offers == null || _externalDroneTradeOffers.Count == 0)
            {
                return;
            }
            for (int i = 0; i < _externalDroneTradeOffers.Count; i++)
            {
                DroneTradeOfferConfig ext = _externalDroneTradeOffers[i];
                if (ext == null || string.IsNullOrEmpty(ext.Id))
                {
                    continue;
                }
                if (FindDroneOfferIndex(root.Offers, ext.Id) >= 0)
                {
                    ReportErrorOnce(
                        "external_offer_conflict:" + ext.Id,
                        "外部交易报价 '" + ext.Id + "' 与内置交易项 ID 冲突，已保留内置报价。");
                    continue;
                }
                root.Offers.Add(CloneDroneTradeOffer(ext));
            }
        }

        public static AutoAssemblerConfigRoot GetAutoAssemblerConfig()
        {
            EnsureLoaded();
            if (_autoAssembler == null || !_autoAssembler.IsLoaded)
            {
                ReportErrorOnce(
                    "missing_config:assembler_recipes",
                    "assembler_recipes.json 未成功加载，工业自动组装机参数与配方将留空。");
                return null;
            }
            return _autoAssembler;
        }

        public static NetExtractorConfig GetNetExtractorConfig()
        {
            EnsureLoaded();
            if (_machines.NetExtractor == null)
            {
                ReportErrorOnce(
                    "missing_section:machines.netExtractor",
                    "machines.json 中缺少 'netExtractor' 配置，收集网自动抽料器参数将留空。");
            }
            return _machines.NetExtractor;
        }

        public static ConveyorBeltConfig GetConveyorBeltConfig()
        {
            EnsureLoaded();
            if (_machines.Logistics == null || _machines.Logistics.ConveyorBelt == null)
            {
                ReportErrorOnce(
                    "missing_section:machines.logistics.conveyorBelt",
                    "machines.json 中缺少 'logistics.conveyorBelt' 配置，传送带参数将留空。");
                return null;
            }
            return _machines.Logistics.ConveyorBelt;
        }

        public static StorageHopperConfig GetStorageHopperConfig()
        {
            EnsureLoaded();
            if (_machines.Logistics == null || _machines.Logistics.StorageHopper == null)
            {
                ReportErrorOnce(
                    "missing_section:machines.logistics.storageHopper",
                    "machines.json 中缺少 'logistics.storageHopper' 配置，工业漏斗参数将留空。");
                return null;
            }
            return _machines.Logistics.StorageHopper;
        }

        private static void EnsureLoaded()
        {
            if (_loaded)
            {
                return;
            }
            ReloadAll();
        }

        private static string ReadConfigText(string resourceName)
        {
            if (_textProvider == null)
            {
                ReportError("读取配置 '" + resourceName + "' 失败：尚未初始化配置读取器（TextProvider 为空），对应配置将留空。");
                return null;
            }
            try
            {
                string raw = _textProvider(resourceName);
                if (string.IsNullOrEmpty(raw) || raw.Trim().Length == 0)
                {
                    ReportError("无法读取配置文件 '" + resourceName + "'（文件缺失或内容为空），对应配置将留空。");
                    return null;
                }
                return raw;
            }
            catch (Exception ex)
            {
                ReportError("读取配置文件 '" + resourceName + "' 时发生异常：" + ex.Message + "，对应配置将留空。");
                return null;
            }
        }

        private static void LoadFromRawJsonInternal(
            string itemsJson,
            string machinesJson,
            string recipesJson,
            string techTreeJson,
            string trashCompactorJson,
            string droneTradingJson,
            string autoAssemblerJson,
            string miningJson)
        {
            _items = ParseItemsConfig(itemsJson);
            _machines = ParseMachinesConfig(machinesJson);
            _recipes = ParseRecipesConfig(recipesJson);
            _techTree = ParseTechTreeConfig(techTreeJson);
            _trashCompactor = ParseTrashCompactorConfig(trashCompactorJson);
            _droneTrading = ParseDroneTradingConfig(droneTradingJson);
            MergeExternalDroneTradeOffersLocked(_droneTrading);
            _autoAssembler = ParseAutoAssemblerConfig(autoAssemblerJson);
            _mining = ParseMiningConfig(miningJson);
            _loaded = true;
            _loadVersion++;

            if (_infoLogger != null)
            {
                _infoLogger(string.Format(
                    "[IndustrialRaft][Config] Config load finished: items={0} (ok={1}), machinesOk={2}, recipes={3} (ok={4}), techNodes={5} (ok={6}), compactorRules={7} (ok={8}), droneOffers={9} (ok={10}), assemblerRecipes={11} (ok={12}), miningOk={13}",
                    _items.Items.Count,
                    _items.IsLoaded,
                    _machines.IsLoaded,
                    _recipes.Recipes.Count,
                    _recipes.IsLoaded,
                    _techTree.Nodes.Count,
                    _techTree.IsLoaded,
                    _trashCompactor.Rules.Count,
                    _trashCompactor.IsLoaded,
                    _droneTrading.Offers.Count,
                    _droneTrading.IsLoaded,
                    _autoAssembler.Recipes.Count,
                    _autoAssembler.IsLoaded,
                    _mining.IsLoaded));
            }
        }

        // =========================================================================
        // 1. items.json 解析
        // =========================================================================
        private static ItemsConfigRoot ParseItemsConfig(string rawJson)
        {
            ItemsConfigRoot root = new ItemsConfigRoot();
            Dictionary<string, object> obj = ParseRootObject(rawJson, "items.json");
            if (obj == null)
            {
                return root;
            }

            Dictionary<string, object> rechargeObj;
            if (TryGetRequiredObject(obj, "electricToolRecharge", "items.json", out rechargeObj))
            {
                ElectricToolRechargeConfig rc = new ElectricToolRechargeConfig();
                TryGetRequiredFloat(rechargeObj, "fullChargeEnergyWh", "items.json -> electricToolRecharge", out rc.FullChargeEnergyWh);
                TryGetRequiredString(rechargeObj, "inventoryBatteryItem", "items.json -> electricToolRecharge", out rc.InventoryBatteryItem);
                TryGetRequiredInt(rechargeObj, "toolChargePerBatteryUse", "items.json -> electricToolRecharge", out rc.ToolChargePerBatteryUse);
                root.ElectricToolRecharge = rc;
            }

            Dictionary<string, object> itemsObj;
            if (TryGetRequiredObject(obj, "items", "items.json", out itemsObj))
            {
                foreach (KeyValuePair<string, object> kv in itemsObj)
                {
                    string itemName = kv.Key;
                    string ctx = "items.json -> items." + itemName;
                    Dictionary<string, object> itemDict = kv.Value as Dictionary<string, object>;
                    if (itemDict == null)
                    {
                        ReportError(ctx + " 必须是 JSON 对象，已忽略该条目。");
                        continue;
                    }

                    ItemConfigEntry entry = new ItemConfigEntry();
                    entry.UniqueName = itemName;
                    if (!TryGetRequiredInt(itemDict, "stackSize", ctx, out entry.StackSize) || entry.StackSize <= 0)
                    {
                        if (entry.StackSize <= 0)
                        {
                            ReportError(ctx + ".stackSize 必须大于 0，已留空（0）。");
                            entry.StackSize = 0;
                        }
                    }

                    Dictionary<string, object> craftDict;
                    if (TryGetRequiredObject(itemDict, "crafting", ctx, out craftDict))
                    {
                        entry.Crafting = ParseCraftingConfig(craftDict, ctx + ".crafting");
                    }

                    object toolRaw;
                    if (itemDict.TryGetValue("electricTool", out toolRaw) && toolRaw != null)
                    {
                        Dictionary<string, object> toolDict = toolRaw as Dictionary<string, object>;
                        if (toolDict == null)
                        {
                            ReportError(ctx + ".electricTool 必须是 JSON 对象，已留空。");
                        }
                        else
                        {
                            entry.ElectricTool = ParseElectricToolConfig(toolDict, ctx + ".electricTool");
                        }
                    }

                    root.Items[itemName] = entry;
                }
            }

            root.IsLoaded = true;
            return root;
        }

        private static ItemCraftingConfig ParseCraftingConfig(Dictionary<string, object> dict, string ctx)
        {
            ItemCraftingConfig cfg = new ItemCraftingConfig();
            TryGetRequiredBool(dict, "craftable", ctx, out cfg.Craftable);
            TryGetRequiredString(dict, "category", ctx, out cfg.Category);

            if (cfg.Craftable)
            {
                TryGetRequiredBool(dict, "learned", ctx, out cfg.Learned);
                TryGetRequiredBool(dict, "learnedFromBeginning", ctx, out cfg.LearnedFromBeginning);
                TryGetRequiredInt(dict, "amountToCraft", ctx, out cfg.AmountToCraft);
            }
            else
            {
                TryGetOptionalBool(dict, "learned", ctx, out cfg.Learned);
                TryGetOptionalBool(dict, "learnedFromBeginning", ctx, out cfg.LearnedFromBeginning);
                TryGetOptionalInt(dict, "amountToCraft", ctx, out cfg.AmountToCraft);
            }

            TryGetOptionalString(dict, "subCategory", ctx, out cfg.SubCategory);
            TryGetOptionalInt(dict, "subCategoryOrder", ctx, out cfg.SubCategoryOrder);

            List<object> costsList;
            if (TryGetRequiredArray(dict, "costs", ctx, out costsList))
            {
                for (int i = 0; i < costsList.Count; i++)
                {
                    string cCtx = ctx + ".costs[" + i + "]";
                    Dictionary<string, object> costDict = costsList[i] as Dictionary<string, object>;
                    if (costDict == null)
                    {
                        ReportError(cCtx + " 必须是 JSON 对象，已忽略。");
                        continue;
                    }
                    string matName;
                    int amount;
                    if (TryGetRequiredString(costDict, "item", cCtx, out matName)
                        && TryGetRequiredInt(costDict, "amount", cCtx, out amount))
                    {
                        if (amount <= 0)
                        {
                            ReportError(cCtx + ".amount 必须大于 0，已忽略。");
                            continue;
                        }
                        CraftingCostConfig cc = new CraftingCostConfig();
                        cc.ItemName = matName;
                        cc.Amount = amount;
                        cfg.Costs.Add(cc);
                    }
                }
            }

            return cfg;
        }

        private static ElectricToolConfig ParseElectricToolConfig(Dictionary<string, object> dict, string ctx)
        {
            ElectricToolConfig cfg = new ElectricToolConfig();
            TryGetRequiredInt(dict, "maxCharge", ctx, out cfg.MaxCharge);
            TryGetRequiredFloat(dict, "cooldownMultiplier", ctx, out cfg.CooldownMultiplier);

            int iVal;
            float fVal;
            if (TryGetOptionalInt(dict, "meleeDamage", ctx, out iVal))
            {
                cfg.HasMeleeDamage = true;
                cfg.MeleeDamage = iVal;
            }
            if (TryGetOptionalFloat(dict, "meleeRange", ctx, out fVal))
            {
                cfg.HasMeleeRange = true;
                cfg.MeleeRange = fVal;
            }
            if (TryGetOptionalFloat(dict, "meleeSphereRadius", ctx, out fVal))
            {
                cfg.HasMeleeSphereRadius = true;
                cfg.MeleeSphereRadius = fVal;
            }
            if (TryGetOptionalFloat(dict, "chargeSpeedMultiplier", ctx, out fVal))
            {
                cfg.HasChargeSpeedMultiplier = true;
                cfg.ChargeSpeedMultiplier = fVal;
            }
            if (TryGetOptionalFloat(dict, "throwForceMultiplier", ctx, out fVal))
            {
                cfg.HasThrowForceMultiplier = true;
                cfg.ThrowForceMultiplier = fVal;
            }
            if (TryGetOptionalFloat(dict, "chopBlockTime", ctx, out fVal))
            {
                cfg.HasChopBlockTime = true;
                cfg.ChopBlockTime = fVal;
            }
            if (TryGetOptionalFloat(dict, "shovelRange", ctx, out fVal))
            {
                cfg.HasShovelRange = true;
                cfg.ShovelRange = fVal;
            }
            if (TryGetOptionalFloat(dict, "channelTimeMultiplier", ctx, out fVal))
            {
                cfg.HasChannelTimeMultiplier = true;
                cfg.ChannelTimeMultiplier = fVal;
            }

            return cfg;
        }

        // =========================================================================
        // 2. machines.json 解析
        // =========================================================================
        private static MachinesConfigRoot ParseMachinesConfig(string rawJson)
        {
            MachinesConfigRoot root = new MachinesConfigRoot();
            Dictionary<string, object> obj = ParseRootObject(rawJson, "machines.json");
            if (obj == null)
            {
                return root;
            }

            Dictionary<string, object> sec;

            if (TryGetRequiredObject(obj, "powerGrid", "machines.json", out sec))
            {
                PowerGridConfig c = new PowerGridConfig();
                TryGetRequiredFloat(sec, "wattsPerUsePerMin", "machines.json -> powerGrid", out c.WattsPerUsePerMin);
                TryGetRequiredFloat(sec, "highLoadThreshold", "machines.json -> powerGrid", out c.HighLoadThreshold);
                TryGetRequiredFloat(sec, "maxConnectorLengthMeters", "machines.json -> powerGrid", out c.MaxConnectorLengthMeters);
                TryGetRequiredFloat(sec, "unknownVanillaConsumerFallbackW", "machines.json -> powerGrid", out c.UnknownVanillaConsumerFallbackW);
                root.PowerGrid = c;
            }

            if (TryGetRequiredObject(obj, "prototypeGenerator", "machines.json", out sec))
            {
                PrototypeGeneratorConfig c = new PrototypeGeneratorConfig();
                TryGetRequiredFloat(sec, "baseOutputW", "machines.json -> prototypeGenerator", out c.BaseOutputW);
                TryGetRequiredFloatArray(sec, "gearMultipliers", "machines.json -> prototypeGenerator", out c.GearMultipliers);
                TryGetRequiredFloat(sec, "maxFuelSeconds", "machines.json -> prototypeGenerator", out c.MaxFuelSeconds);

                List<object> fuelsArr;
                if (TryGetRequiredArray(sec, "fuels", "machines.json -> prototypeGenerator", out fuelsArr))
                {
                    for (int i = 0; i < fuelsArr.Count; i++)
                    {
                        string fCtx = "machines.json -> prototypeGenerator.fuels[" + i + "]";
                        Dictionary<string, object> fd = fuelsArr[i] as Dictionary<string, object>;
                        if (fd == null)
                        {
                            ReportError(fCtx + " 必须是 JSON 对象，已忽略。");
                            continue;
                        }
                        GeneratorFuelConfig fuel = new GeneratorFuelConfig();
                        bool okItem = TryGetRequiredString(fd, "item", fCtx, out fuel.ItemName);
                        bool okSec = TryGetRequiredFloat(fd, "seconds", fCtx, out fuel.Seconds);
                        TryGetOptionalString(fd, "label", fCtx, out fuel.Label);
                        if (okItem && okSec && fuel.Seconds > 0f)
                        {
                            c.Fuels.Add(fuel);
                        }
                        else if (okSec && fuel.Seconds <= 0f)
                        {
                            ReportError(fCtx + ".seconds 必须大于 0，已忽略。");
                        }
                    }
                }
                root.PrototypeGenerator = c;
            }

            if (TryGetRequiredObject(obj, "windTurbine", "machines.json", out sec))
            {
                WindTurbineConfig c = new WindTurbineConfig();
                TryGetRequiredFloat(sec, "baseOutputW", "machines.json -> windTurbine", out c.BaseOutputW);
                TryGetRequiredFloat(sec, "minOutputW", "machines.json -> windTurbine", out c.MinOutputW);
                TryGetRequiredFloat(sec, "maxOutputW", "machines.json -> windTurbine", out c.MaxOutputW);
                TryGetRequiredFloat(sec, "heightBonusMaxW", "machines.json -> windTurbine", out c.HeightBonusMaxW);
                TryGetRequiredFloat(sec, "heightBonusMaxMeters", "machines.json -> windTurbine", out c.HeightBonusMaxMeters);
                TryGetRequiredFloat(sec, "speedBonusPerMps", "machines.json -> windTurbine", out c.SpeedBonusPerMps);
                TryGetRequiredFloat(sec, "maxSpeedBonusW", "machines.json -> windTurbine", out c.MaxSpeedBonusW);
                TryGetRequiredFloat(sec, "gustAmplitudeW", "machines.json -> windTurbine", out c.GustAmplitudeW);
                TryGetRequiredFloat(sec, "gustPeriodSeconds", "machines.json -> windTurbine", out c.GustPeriodSeconds);
                root.WindTurbine = c;
            }

            if (TryGetRequiredObject(obj, "solarPanel", "machines.json", out sec))
            {
                SolarPanelConfig c = new SolarPanelConfig();
                TryGetRequiredFloat(sec, "peakOutputW", "machines.json -> solarPanel", out c.PeakOutputW);
                TryGetRequiredFloat(sec, "sunriseHour", "machines.json -> solarPanel", out c.SunriseHour);
                TryGetRequiredFloat(sec, "sunsetHour", "machines.json -> solarPanel", out c.SunsetHour);
                root.SolarPanel = c;
            }

            if (TryGetRequiredObject(obj, "biofuelTurbine", "machines.json", out sec))
            {
                BiofuelTurbineConfig c = new BiofuelTurbineConfig();
                TryGetRequiredFloat(sec, "baseOutputW", "machines.json -> biofuelTurbine", out c.BaseOutputW);
                TryGetRequiredFloatArray(sec, "gearMultipliers", "machines.json -> biofuelTurbine", out c.GearMultipliers);
                TryGetRequiredFloat(sec, "maxFuelUnits", "machines.json -> biofuelTurbine", out c.MaxFuelUnits);
                TryGetRequiredFloat(sec, "fuelPerBiofuelItem", "machines.json -> biofuelTurbine", out c.FuelPerBiofuelItem);
                TryGetRequiredFloat(sec, "baseFuelBurnPerSec", "machines.json -> biofuelTurbine", out c.BaseFuelBurnPerSec);
                TryGetRequiredFloat(sec, "idleBurnFraction", "machines.json -> biofuelTurbine", out c.IdleBurnFraction);
                TryGetRequiredString(sec, "fuelItemName", "machines.json -> biofuelTurbine", out c.FuelItemName);
                root.BiofuelTurbine = c;
            }

            if (TryGetRequiredObject(obj, "biofuelFactory", "machines.json", out sec))
            {
                BiofuelFactoryConfig c = new BiofuelFactoryConfig();
                TryGetRequiredFloat(sec, "activePowerW", "machines.json -> biofuelFactory", out c.ActivePowerW);
                TryGetRequiredFloat(sec, "standbyPowerW", "machines.json -> biofuelFactory", out c.StandbyPowerW);
                TryGetRequiredFloat(sec, "biomassCapacity", "machines.json -> biofuelFactory", out c.BiomassCapacity);
                TryGetRequiredFloat(sec, "honeyCapacity", "machines.json -> biofuelFactory", out c.HoneyCapacity);
                TryGetRequiredFloat(sec, "fuelTankCapacity", "machines.json -> biofuelFactory", out c.FuelTankCapacity);
                TryGetRequiredFloat(sec, "biomassPerCycle", "machines.json -> biofuelFactory", out c.BiomassPerCycle);
                TryGetRequiredFloat(sec, "honeyPerCycle", "machines.json -> biofuelFactory", out c.HoneyPerCycle);
                TryGetRequiredFloat(sec, "fuelPerCycle", "machines.json -> biofuelFactory", out c.FuelPerCycle);
                TryGetRequiredFloat(sec, "cycleDurationSeconds", "machines.json -> biofuelFactory", out c.CycleDurationSeconds);
                TryGetRequiredFloat(sec, "fuelPerBiofuelItem", "machines.json -> biofuelFactory", out c.FuelPerBiofuelItem);
                TryGetRequiredFloat(sec, "pipeReserveFuelUnits", "machines.json -> biofuelFactory", out c.PipeReserveFuelUnits);
                TryGetRequiredFloat(sec, "pipePushRatePerSec", "machines.json -> biofuelFactory", out c.PipePushRatePerSec);
                TryGetRequiredInt(sec, "maxOutputBuffer", "machines.json -> biofuelFactory", out c.MaxOutputBuffer);
                TryGetRequiredString(sec, "honeyItemName", "machines.json -> biofuelFactory", out c.HoneyItemName);
                TryGetRequiredString(sec, "outputItemName", "machines.json -> biofuelFactory", out c.OutputItemName);
                Dictionary<string, object> bioMap;
                if (TryGetRequiredObject(sec, "biomassValues", "machines.json -> biofuelFactory", out bioMap))
                {
                    foreach (KeyValuePair<string, object> kv in bioMap)
                    {
                        if (string.IsNullOrEmpty(kv.Key))
                        {
                            continue;
                        }
                        float val;
                        if (TryGetRequiredFloat(bioMap, kv.Key, "machines.json -> biofuelFactory.biomassValues", out val) && val > 0f)
                        {
                            c.BiomassValues[kv.Key] = val;
                        }
                    }
                }
                root.BiofuelFactory = c;
            }

            if (TryGetRequiredObject(obj, "batteryBank", "machines.json", out sec))
            {
                BatteryBankConfig c = new BatteryBankConfig();
                TryGetRequiredFloat(sec, "capacityWh", "machines.json -> batteryBank", out c.CapacityWh);
                TryGetRequiredFloat(sec, "maxChargeW", "machines.json -> batteryBank", out c.MaxChargeW);
                TryGetRequiredFloat(sec, "maxDischargeW", "machines.json -> batteryBank", out c.MaxDischargeW);
                TryGetRequiredFloat(sec, "baseSelfDischargeW", "machines.json -> batteryBank", out c.BaseSelfDischargeW);
                root.BatteryBank = c;
            }

            if (TryGetRequiredObject(obj, "capacitorBank", "machines.json", out sec))
            {
                CapacitorBankConfig c = new CapacitorBankConfig();
                TryGetRequiredFloat(sec, "capacityWh", "machines.json -> capacitorBank", out c.CapacityWh);
                TryGetRequiredFloat(sec, "maxChargeW", "machines.json -> capacitorBank", out c.MaxChargeW);
                TryGetRequiredFloat(sec, "maxDischargeW", "machines.json -> capacitorBank", out c.MaxDischargeW);
                TryGetRequiredFloat(sec, "baseSelfDischargeW", "machines.json -> capacitorBank", out c.BaseSelfDischargeW);
                root.CapacitorBank = c;
            }

            if (TryGetRequiredObject(obj, "industrialLamp", "machines.json", out sec))
            {
                IndustrialLampConfig c = new IndustrialLampConfig();
                TryGetRequiredFloat(sec, "ratedPowerW", "machines.json -> industrialLamp", out c.RatedPowerW);
                TryGetRequiredFloat(sec, "litLightIntensity", "machines.json -> industrialLamp", out c.LitLightIntensity);
                root.IndustrialLamp = c;
            }

            if (TryGetRequiredObject(obj, "electricEngine", "machines.json", out sec))
            {
                ElectricEngineConfig c = new ElectricEngineConfig();
                TryGetRequiredFloat(sec, "ratedPowerW", "machines.json -> electricEngine", out c.RatedPowerW);
                TryGetRequiredInt(sec, "motorStrength", "machines.json -> electricEngine", out c.MotorStrength);
                TryGetRequiredInt(sec, "extraMotorStrength", "machines.json -> electricEngine", out c.ExtraMotorStrength);
                TryGetRequiredFloat(sec, "raftSpeed", "machines.json -> electricEngine", out c.RaftSpeed);
                root.ElectricEngine = c;
            }

            if (TryGetRequiredObject(obj, "toolChargingStation", "machines.json", out sec))
            {
                ToolChargingStationConfig c = new ToolChargingStationConfig();
                TryGetRequiredFloat(sec, "ratedPowerW", "machines.json -> toolChargingStation", out c.RatedPowerW);
                TryGetRequiredFloat(sec, "chargeRateFractionPerSec", "machines.json -> toolChargingStation", out c.ChargeRateFractionPerSec);
                root.ToolChargingStation = c;
            }

            if (TryGetRequiredObject(obj, "processors", "machines.json", out sec))
            {
                ProcessorsConfig procs = new ProcessorsConfig();

                List<object> modesArr;
                if (TryGetRequiredArray(sec, "operatingModes", "machines.json -> processors", out modesArr))
                {
                    for (int i = 0; i < modesArr.Count; i++)
                    {
                        string mCtx = "machines.json -> processors.operatingModes[" + i + "]";
                        Dictionary<string, object> md = modesArr[i] as Dictionary<string, object>;
                        if (md == null)
                        {
                            ReportError(mCtx + " 必须是 JSON 对象，已忽略。");
                            continue;
                        }
                        ProcessorOperatingModeConfig mode = new ProcessorOperatingModeConfig();
                        bool okId = TryGetRequiredInt(md, "id", mCtx, out mode.Id);
                        bool okLabel = TryGetRequiredString(md, "label", mCtx, out mode.Label);
                        bool okSpd = TryGetRequiredFloat(md, "speedMultiplier", mCtx, out mode.SpeedMultiplier);
                        bool okPwr = TryGetRequiredFloat(md, "powerMultiplier", mCtx, out mode.PowerMultiplier);
                        if (okId && okLabel && okSpd && okPwr)
                        {
                            procs.OperatingModes.Add(mode);
                        }
                    }
                }

                Dictionary<string, object> machMap;
                if (TryGetRequiredObject(sec, "machines", "machines.json -> processors", out machMap))
                {
                    foreach (KeyValuePair<string, object> kv in machMap)
                    {
                        string pCtx = "machines.json -> processors.machines." + kv.Key;
                        Dictionary<string, object> pd = kv.Value as Dictionary<string, object>;
                        if (pd == null)
                        {
                            ReportError(pCtx + " 必须是 JSON 对象，已忽略。");
                            continue;
                        }
                        ProcessorMachineConfig pm = new ProcessorMachineConfig();
                        pm.MachineKey = kv.Key;
                        TryGetRequiredFloat(pd, "ratedPowerW", pCtx, out pm.RatedPowerW);
                        TryGetRequiredInt(pd, "maxInputQueue", pCtx, out pm.MaxInputQueue);
                        TryGetRequiredInt(pd, "maxOutputBuffer", pCtx, out pm.MaxOutputBuffer);
                        TryGetRequiredInt(pd, "maxByproductBuffer", pCtx, out pm.MaxByproductBuffer);
                        TryGetOptionalFloat(pd, "feedDurationSeconds", pCtx, out pm.FeedDurationSeconds);
                        TryGetOptionalString(pd, "fluidRequirement", pCtx, out pm.FluidRequirement);
                        TryGetOptionalFloat(pd, "fluidCapacity", pCtx, out pm.FluidCapacity);
                        TryGetOptionalFloat(pd, "fluidPerBatch", pCtx, out pm.FluidPerBatch);
                        procs.Machines[kv.Key] = pm;
                    }
                }

                root.Processors = procs;
            }

            if (TryGetRequiredObject(obj, "phasedArrayRadar", "machines.json", out sec))
            {
                PhasedArrayRadarConfig c = new PhasedArrayRadarConfig();
                TryGetRequiredFloat(sec, "ratedPowerW", "machines.json -> phasedArrayRadar", out c.RatedPowerW);
                TryGetRequiredFloat(sec, "bioScanRadiusMeters", "machines.json -> phasedArrayRadar", out c.BioScanRadiusMeters);
                TryGetRequiredFloat(sec, "defaultDisplayRangeMeters", "machines.json -> phasedArrayRadar", out c.DefaultDisplayRangeMeters);
                TryGetRequiredFloat(sec, "defaultTerrainScanRadiusMeters", "machines.json -> phasedArrayRadar", out c.DefaultTerrainScanRadiusMeters);
                root.PhasedArrayRadar = c;
            }

            if (TryGetRequiredObject(obj, "radarTerminal", "machines.json", out sec))
            {
                RadarTerminalConfig c = new RadarTerminalConfig();
                TryGetRequiredFloat(sec, "ratedPowerW", "machines.json -> radarTerminal", out c.RatedPowerW);
                TryGetRequiredFloatArray(sec, "standardRangesMeters", "machines.json -> radarTerminal", out c.StandardRangesMeters);
                TryGetRequiredFloatArray(sec, "terrainRangesMeters", "machines.json -> radarTerminal", out c.TerrainRangesMeters);
                root.RadarTerminal = c;
            }

            if (TryGetRequiredObject(obj, "cationCannon", "machines.json", out sec))
            {
                CationCannonConfig c = new CationCannonConfig();
                TryGetRequiredFloat(sec, "chargingPowerW", "machines.json -> cationCannon", out c.ChargingPowerW);
                TryGetRequiredFloat(sec, "standbyPowerW", "machines.json -> cationCannon", out c.StandbyPowerW);
                TryGetRequiredFloat(sec, "chargeDurationSeconds", "machines.json -> cationCannon", out c.ChargeDurationSeconds);
                TryGetRequiredFloat(sec, "maxRangeMeters", "machines.json -> cationCannon", out c.MaxRangeMeters);
                TryGetRequiredFloat(sec, "directDamage", "machines.json -> cationCannon", out c.DirectDamage);
                TryGetRequiredFloat(sec, "splashDamage", "machines.json -> cationCannon", out c.SplashDamage);
                TryGetRequiredFloat(sec, "splashRadiusMeters", "machines.json -> cationCannon", out c.SplashRadiusMeters);
                TryGetOptionalFloat(sec, "freshWaterCapacity", "machines.json -> cationCannon", out c.FreshWaterCapacity);
                TryGetOptionalFloat(sec, "freshWaterPerShot", "machines.json -> cationCannon", out c.FreshWaterPerShot);
                bool optHullBool;
                float optHullFloat;
                if (TryGetOptionalBool(sec, "hullDamageEnabled", "machines.json -> cationCannon", out optHullBool)) c.HullDamageEnabled = optHullBool;
                if (TryGetOptionalFloat(sec, "hullDirectDamage", "machines.json -> cationCannon", out optHullFloat)) c.HullDirectDamage = optHullFloat;
                if (TryGetOptionalFloat(sec, "hullSplashDamage", "machines.json -> cationCannon", out optHullFloat)) c.HullSplashDamage = optHullFloat;
                if (TryGetOptionalFloat(sec, "hullSplashRadiusMeters", "machines.json -> cationCannon", out optHullFloat)) c.HullSplashRadiusMeters = optHullFloat;
                if (TryGetOptionalFloat(sec, "reinforcedHullDamageMultiplier", "machines.json -> cationCannon", out optHullFloat)) c.ReinforcedHullDamageMultiplier = optHullFloat;
                if (TryGetOptionalBool(sec, "preserveLastHostFoundation", "machines.json -> cationCannon", out optHullBool)) c.PreserveLastHostFoundation = optHullBool;
                root.CationCannon = c;
            }

            if (TryGetRequiredObject(obj, "smallSprinkler", "machines.json", out sec))
            {
                SmallSprinklerConfig c = new SmallSprinklerConfig();
                TryGetRequiredFloat(sec, "activePowerW", "machines.json -> smallSprinkler", out c.ActivePowerW);
                TryGetRequiredFloat(sec, "standbyPowerW", "machines.json -> smallSprinkler", out c.StandbyPowerW);
                TryGetRequiredFloat(sec, "freshWaterCapacity", "machines.json -> smallSprinkler", out c.FreshWaterCapacity);
                TryGetRequiredFloat(sec, "freshWaterPerPlot", "machines.json -> smallSprinkler", out c.FreshWaterPerPlot);
                TryGetRequiredFloat(sec, "scanIntervalSeconds", "machines.json -> smallSprinkler", out c.ScanIntervalSeconds);
                TryGetRequiredFloat(sec, "coverageHalfExtentMeters", "machines.json -> smallSprinkler", out c.CoverageHalfExtentMeters);
                TryGetRequiredFloat(sec, "verticalToleranceMeters", "machines.json -> smallSprinkler", out c.VerticalToleranceMeters);
                root.SmallSprinkler = c;
            }

            if (TryGetRequiredObject(obj, "industrialDesalinator", "machines.json", out sec))
            {
                IndustrialDesalinatorConfig c = new IndustrialDesalinatorConfig();
                TryGetRequiredFloat(sec, "activePowerW", "machines.json -> industrialDesalinator", out c.ActivePowerW);
                TryGetRequiredFloat(sec, "standbyPowerW", "machines.json -> industrialDesalinator", out c.StandbyPowerW);
                TryGetRequiredFloat(sec, "freshWaterCapacity", "machines.json -> industrialDesalinator", out c.FreshWaterCapacity);
                TryGetRequiredFloat(sec, "seawaterBufferCapacity", "machines.json -> industrialDesalinator", out c.SeawaterBufferCapacity);
                TryGetRequiredFloat(sec, "productionRatePerSec", "machines.json -> industrialDesalinator", out c.ProductionRatePerSec);
                TryGetRequiredFloat(sec, "seawaterMaxDeckY", "machines.json -> industrialDesalinator", out c.SeawaterMaxDeckY);
                root.IndustrialDesalinator = c;
            }

            if (TryGetRequiredObject(obj, "industrialWaterTank", "machines.json", out sec))
            {
                IndustrialWaterTankConfig c = new IndustrialWaterTankConfig();
                TryGetRequiredFloat(sec, "freshWaterCapacity", "machines.json -> industrialWaterTank", out c.FreshWaterCapacity);
                TryGetRequiredFloat(sec, "maxPipeTransferRatePerSec", "machines.json -> industrialWaterTank", out c.MaxPipeTransferRatePerSec);
                root.IndustrialWaterTank = c;
            }

            if (TryGetRequiredObject(obj, "waterNetwork", "machines.json", out sec))
            {
                WaterNetworkConfig wn = new WaterNetworkConfig();
                TryGetRequiredFloat(sec, "equalizationDeadbandRatio", "machines.json -> waterNetwork", out wn.EqualizationDeadbandRatio);
                TryGetRequiredInt(sec, "defaultConsumerPriority", "machines.json -> waterNetwork", out wn.DefaultConsumerPriority);
                TryGetRequiredInt(sec, "defaultBufferPriority", "machines.json -> waterNetwork", out wn.DefaultBufferPriority);
                Dictionary<string, object> prios;
                if (TryGetRequiredObject(sec, "sinkPriorities", "machines.json -> waterNetwork", out prios))
                {
                    foreach (KeyValuePair<string, object> kv in prios)
                    {
                        if (string.IsNullOrEmpty(kv.Key))
                        {
                            continue;
                        }
                        int pVal;
                        if (TryGetRequiredInt(prios, kv.Key, "machines.json -> waterNetwork.sinkPriorities", out pVal))
                        {
                            wn.SinkPriorities[kv.Key] = pVal;
                        }
                    }
                }
                root.WaterNetwork = wn;
            }

            if (TryGetRequiredObject(obj, "inductionCooker", "machines.json", out sec))
            {
                InductionCookerConfig c = new InductionCookerConfig();
                TryGetRequiredFloat(sec, "activePowerW", "machines.json -> inductionCooker", out c.ActivePowerW);
                TryGetRequiredFloat(sec, "standbyPowerW", "machines.json -> inductionCooker", out c.StandbyPowerW);
                root.InductionCooker = c;
            }

            if (TryGetRequiredObject(obj, "ejectionSeat", "machines.json", out sec))
            {
                EjectionSeatConfig c = new EjectionSeatConfig();
                TryGetRequiredFloat(sec, "chargingPowerW", "machines.json -> ejectionSeat", out c.ChargingPowerW);
                TryGetRequiredFloat(sec, "standbyPowerW", "machines.json -> ejectionSeat", out c.StandbyPowerW);
                TryGetRequiredFloat(sec, "chargeDurationSeconds", "machines.json -> ejectionSeat", out c.ChargeDurationSeconds);
                TryGetRequiredFloat(sec, "minPitchDeg", "machines.json -> ejectionSeat", out c.MinPitchDeg);
                TryGetRequiredFloat(sec, "maxPitchDeg", "machines.json -> ejectionSeat", out c.MaxPitchDeg);
                TryGetRequiredFloat(sec, "defaultPitchDeg", "machines.json -> ejectionSeat", out c.DefaultPitchDeg);
                TryGetRequiredFloat(sec, "minSpeedMps", "machines.json -> ejectionSeat", out c.MinSpeedMps);
                TryGetRequiredFloat(sec, "maxSpeedMps", "machines.json -> ejectionSeat", out c.MaxSpeedMps);
                TryGetRequiredFloat(sec, "defaultSpeedMps", "machines.json -> ejectionSeat", out c.DefaultSpeedMps);
                TryGetRequiredInt(sec, "minCountdownSec", "machines.json -> ejectionSeat", out c.MinCountdownSec);
                TryGetRequiredInt(sec, "maxCountdownSec", "machines.json -> ejectionSeat", out c.MaxCountdownSec);
                TryGetRequiredInt(sec, "defaultCountdownSec", "machines.json -> ejectionSeat", out c.DefaultCountdownSec);
                root.EjectionSeat = c;
            }

            if (TryGetRequiredObject(obj, "geneEditor", "machines.json", out sec))
            {
                GeneEditorConfig c = new GeneEditorConfig();
                TryGetRequiredFloat(sec, "activePowerW", "machines.json -> geneEditor", out c.ActivePowerW);
                TryGetRequiredFloat(sec, "standbyPowerW", "machines.json -> geneEditor", out c.StandbyPowerW);
                TryGetRequiredFloat(sec, "extractDurationSeconds", "machines.json -> geneEditor", out c.ExtractDurationSeconds);
                TryGetRequiredFloat(sec, "spliceDurationSeconds", "machines.json -> geneEditor", out c.SpliceDurationSeconds);
                root.GeneEditor = c;
            }

            if (TryGetRequiredObject(obj, "supercomputer", "machines.json", out sec))
            {
                SupercomputerConfig c = new SupercomputerConfig();
                TryGetRequiredFloat(sec, "activePowerW", "machines.json -> supercomputer", out c.ActivePowerW);
                TryGetRequiredFloat(sec, "standbyPowerW", "machines.json -> supercomputer", out c.StandbyPowerW);
                TryGetRequiredFloat(sec, "hashBlocksPerSecond", "machines.json -> supercomputer", out c.HashBlocksPerSecond);
                TryGetRequiredFloat(sec, "waterCapacity", "machines.json -> supercomputer", out c.WaterCapacity);
                TryGetRequiredInt(sec, "maxBoardBuffer", "machines.json -> supercomputer", out c.MaxBoardBuffer);
                root.Supercomputer = c;
            }

            if (TryGetRequiredObject(obj, "logistics", "machines.json", out sec))
            {
                LogisticsConfig lc = new LogisticsConfig();
                Dictionary<string, object> sub;
                if (TryGetRequiredObject(sec, "conveyorBelt", "machines.json -> logistics", out sub))
                {
                    ConveyorBeltConfig cb = new ConveyorBeltConfig();
                    TryGetRequiredFloat(sub, "speed1xMetersPerSec", "machines.json -> logistics.conveyorBelt", out cb.Speed1xMetersPerSec);
                    TryGetRequiredFloat(sub, "speed2xMetersPerSec", "machines.json -> logistics.conveyorBelt", out cb.Speed2xMetersPerSec);
                    TryGetRequiredFloat(sub, "maxSingleItemLengthMeters", "machines.json -> logistics.conveyorBelt", out cb.MaxSingleItemLengthMeters);
                    TryGetRequiredFloat(sub, "minBeltLengthMeters", "machines.json -> logistics.conveyorBelt", out cb.MinBeltLengthMeters);
                    TryGetRequiredFloat(sub, "minItemSpacingMeters", "machines.json -> logistics.conveyorBelt", out cb.MinItemSpacingMeters);
                    lc.ConveyorBelt = cb;
                }
                if (TryGetRequiredObject(sec, "storageHopper", "machines.json -> logistics", out sub))
                {
                    StorageHopperConfig sh = new StorageHopperConfig();
                    TryGetRequiredFloat(sub, "transitDuration1xSec", "machines.json -> logistics.storageHopper", out sh.TransitDuration1xSec);
                    TryGetRequiredFloat(sub, "transitDuration2xSec", "machines.json -> logistics.storageHopper", out sh.TransitDuration2xSec);
                    TryGetRequiredFloat(sub, "postTransferCooldown1xSec", "machines.json -> logistics.storageHopper", out sh.PostTransferCooldown1xSec);
                    TryGetRequiredFloat(sub, "postTransferCooldown2xSec", "machines.json -> logistics.storageHopper", out sh.PostTransferCooldown2xSec);
                    lc.StorageHopper = sh;
                }
                root.Logistics = lc;
            }

            if (TryGetRequiredObject(obj, "netExtractor", "machines.json", out sec))
            {
                NetExtractorConfig ne = new NetExtractorConfig();
                TryGetRequiredFloat(sec, "activePowerW", "machines.json -> netExtractor", out ne.ActivePowerW);
                TryGetRequiredFloat(sec, "standbyPowerW", "machines.json -> netExtractor", out ne.StandbyPowerW);
                TryGetRequiredFloat(sec, "interval1xSec", "machines.json -> netExtractor", out ne.Interval1xSec);
                TryGetRequiredFloat(sec, "interval2xSec", "machines.json -> netExtractor", out ne.Interval2xSec);
                TryGetRequiredInt(sec, "bufferCapacity", "machines.json -> netExtractor", out ne.BufferCapacity);
                TryGetRequiredInt(sec, "barrelMinFreeSlots", "machines.json -> netExtractor", out ne.BarrelMinFreeSlots);
                TryGetRequiredInt(sec, "coverageHalfWidthCells", "machines.json -> netExtractor", out ne.CoverageHalfWidthCells);
                TryGetRequiredFloat(sec, "rearOffsetMeters", "machines.json -> netExtractor", out ne.RearOffsetMeters);
                root.NetExtractor = ne;
            }

            if (TryGetRequiredObject(obj, "farmBotStation", "machines.json", out sec))
            {
                FarmBotStationConfig fb = new FarmBotStationConfig();
                TryGetRequiredFloat(sec, "activePowerW", "machines.json -> farmBotStation", out fb.ActivePowerW);
                TryGetRequiredFloat(sec, "standbyPowerW", "machines.json -> farmBotStation", out fb.StandbyPowerW);
                TryGetRequiredInt(sec, "seedBufferCapacity", "machines.json -> farmBotStation", out fb.SeedBufferCapacity);
                TryGetRequiredInt(sec, "outputBufferCapacity", "machines.json -> farmBotStation", out fb.OutputBufferCapacity);
                TryGetRequiredInt(sec, "botCargoCapacity", "machines.json -> farmBotStation", out fb.BotCargoCapacity);
                TryGetRequiredInt(sec, "minFreeCargoForHarvest", "machines.json -> farmBotStation", out fb.MinFreeCargoForHarvest);
                TryGetRequiredFloat(sec, "botMoveSpeed1xMps", "machines.json -> farmBotStation", out fb.BotMoveSpeed1xMps);
                TryGetRequiredFloat(sec, "botMoveSpeed2xMps", "machines.json -> farmBotStation", out fb.BotMoveSpeed2xMps);
                TryGetRequiredFloat(sec, "workDuration1xSec", "machines.json -> farmBotStation", out fb.WorkDuration1xSec);
                TryGetRequiredFloat(sec, "workDuration2xSec", "machines.json -> farmBotStation", out fb.WorkDuration2xSec);
                TryGetRequiredBool(sec, "allowTreeHarvest", "machines.json -> farmBotStation", out fb.AllowTreeHarvest);
                root.FarmBotStation = fb;
            }

            if (TryGetRequiredObject(obj, "shallowMiningPlatform", "machines.json", out sec))
            {
                ShallowMiningPlatformConfig sh = new ShallowMiningPlatformConfig();
                TryGetRequiredFloat(sec, "activePowerW", "machines.json -> shallowMiningPlatform", out sh.ActivePowerW);
                TryGetRequiredFloat(sec, "standbyPowerW", "machines.json -> shallowMiningPlatform", out sh.StandbyPowerW);
                TryGetRequiredFloat(sec, "scanRadiusMeters", "machines.json -> shallowMiningPlatform", out sh.ScanRadiusMeters);
                TryGetRequiredFloat(sec, "harvestDurationSeconds", "machines.json -> shallowMiningPlatform", out sh.HarvestDurationSeconds);
                TryGetRequiredInt(sec, "maxOutputBuffer", "machines.json -> shallowMiningPlatform", out sh.MaxOutputBuffer);
                root.ShallowMiningPlatform = sh;
            }

            if (TryGetRequiredObject(obj, "deepMiningPlatform", "machines.json", out sec))
            {
                DeepMiningPlatformConfig dp = new DeepMiningPlatformConfig();
                TryGetRequiredFloat(sec, "activePowerW", "machines.json -> deepMiningPlatform", out dp.ActivePowerW);
                TryGetRequiredFloat(sec, "standbyPowerW", "machines.json -> deepMiningPlatform", out dp.StandbyPowerW);
                TryGetRequiredFloat(sec, "freshWaterCapacity", "machines.json -> deepMiningPlatform", out dp.FreshWaterCapacity);
                TryGetRequiredFloat(sec, "freshWaterPerCycle", "machines.json -> deepMiningPlatform", out dp.FreshWaterPerCycle);
                TryGetRequiredFloat(sec, "deployDurationSeconds", "machines.json -> deepMiningPlatform", out dp.DeployDurationSeconds);
                TryGetRequiredFloat(sec, "cycleDurationSeconds", "machines.json -> deepMiningPlatform", out dp.CycleDurationSeconds);
                TryGetRequiredInt(sec, "chargesPerDrillBit", "machines.json -> deepMiningPlatform", out dp.ChargesPerDrillBit);
                TryGetRequiredInt(sec, "maxBufferedDrillBits", "machines.json -> deepMiningPlatform", out dp.MaxBufferedDrillBits);
                TryGetRequiredInt(sec, "maxOutputBuffer", "machines.json -> deepMiningPlatform", out dp.MaxOutputBuffer);
                TryGetRequiredInt(sec, "sonarGridRadius", "machines.json -> deepMiningPlatform", out dp.SonarGridRadius);
                root.DeepMiningPlatform = dp;
            }

            if (TryGetRequiredObject(obj, "digitalStorage", "machines.json", out sec))
            {
                DigitalStorageConfig ds = new DigitalStorageConfig();
                TryGetRequiredFloat(sec, "driveBasePowerW", "machines.json -> digitalStorage", out ds.DriveBasePowerW);
                TryGetRequiredFloat(sec, "drivePerDiskPowerW", "machines.json -> digitalStorage", out ds.DrivePerDiskPowerW);
                TryGetRequiredFloat(sec, "busBasePowerW", "machines.json -> digitalStorage", out ds.BusBasePowerW);
                float terminalPower;
                if (TryGetOptionalFloat(sec, "terminalBasePowerW", "machines.json -> digitalStorage", out terminalPower))
                {
                    ds.TerminalBasePowerW = terminalPower;
                }
                float wirelessApPower;
                if (TryGetOptionalFloat(sec, "wirelessApBasePowerW", "machines.json -> digitalStorage", out wirelessApPower))
                {
                    ds.WirelessApBasePowerW = wirelessApPower;
                }
                float dataCablePower;
                if (TryGetOptionalFloat(sec, "dataCablePowerW", "machines.json -> digitalStorage", out dataCablePower))
                {
                    ds.DataCablePowerW = dataCablePower;
                }
                float wirelessApRange;
                if (TryGetOptionalFloat(sec, "wirelessApRangeM", "machines.json -> digitalStorage", out wirelessApRange))
                {
                    ds.WirelessApRangeM = wirelessApRange;
                    ds.BusWirelessRangeM = wirelessApRange;
                }
                float fiberMaxLen;
                if (TryGetOptionalFloat(sec, "fiberMaxLengthM", "machines.json -> digitalStorage", out fiberMaxLen))
                {
                    ds.FiberMaxLengthM = fiberMaxLen;
                }
                float legacyDriveRange;
                if (TryGetOptionalFloat(sec, "driveWirelessRangeM", "machines.json -> digitalStorage", out legacyDriveRange))
                {
                    ds.DriveWirelessRangeM = legacyDriveRange;
                }
                float legacyBusRange;
                if (TryGetOptionalFloat(sec, "busWirelessRangeM", "machines.json -> digitalStorage", out legacyBusRange))
                {
                    ds.BusWirelessRangeM = legacyBusRange;
                    if (wirelessApRange <= 0f)
                    {
                        ds.WirelessApRangeM = legacyBusRange;
                    }
                }
                TryGetRequiredInt(sec, "disk1KMaxItems", "machines.json -> digitalStorage", out ds.Disk1KMaxItems);
                TryGetRequiredInt(sec, "disk1KMaxTypes", "machines.json -> digitalStorage", out ds.Disk1KMaxTypes);
                TryGetRequiredInt(sec, "disk4KMaxItems", "machines.json -> digitalStorage", out ds.Disk4KMaxItems);
                TryGetRequiredInt(sec, "disk4KMaxTypes", "machines.json -> digitalStorage", out ds.Disk4KMaxTypes);
                TryGetRequiredInt(sec, "disk16KMaxItems", "machines.json -> digitalStorage", out ds.Disk16KMaxItems);
                TryGetRequiredInt(sec, "disk16KMaxTypes", "machines.json -> digitalStorage", out ds.Disk16KMaxTypes);
                TryGetRequiredFloat(sec, "stateBroadcastThrottleSeconds", "machines.json -> digitalStorage", out ds.StateBroadcastThrottleSeconds);
                root.DigitalStorage = ds;
            }

            root.IsLoaded = true;
            return root;
        }

        // =========================================================================
        // 3. recipes.json 解析
        // =========================================================================
        private static RecipesConfigRoot ParseRecipesConfig(string rawJson)
        {
            RecipesConfigRoot root = new RecipesConfigRoot();
            Dictionary<string, object> obj = ParseRootObject(rawJson, "recipes.json");
            if (obj == null)
            {
                return root;
            }

            List<object> list;
            if (TryGetRequiredArray(obj, "recipes", "recipes.json", out list))
            {
                for (int i = 0; i < list.Count; i++)
                {
                    string rCtx = "recipes.json -> recipes[" + i + "]";
                    Dictionary<string, object> rd = list[i] as Dictionary<string, object>;
                    if (rd == null)
                    {
                        ReportError(rCtx + " 必须是 JSON 对象，已忽略。");
                        continue;
                    }

                    ProcessingRecipeConfig rec = new ProcessingRecipeConfig();
                    bool okMachine = TryGetRequiredString(rd, "machine", rCtx, out rec.Machine);
                    bool okInItem = TryGetRequiredString(rd, "inputItem", rCtx, out rec.InputItem);
                    bool okInCnt = TryGetRequiredInt(rd, "inputCount", rCtx, out rec.InputCount);
                    bool okDur = TryGetRequiredFloat(rd, "durationSeconds", rCtx, out rec.DurationSeconds);

                    TryGetOptionalBool(rd, "explodesOnProcess", rCtx, out rec.ExplodesOnProcess);
                    TryGetOptionalString(rd, "outputItem", rCtx, out rec.OutputItem);
                    TryGetOptionalInt(rd, "outputCount", rCtx, out rec.OutputCount);
                    TryGetOptionalString(rd, "byproductItem", rCtx, out rec.ByproductItem);
                    TryGetOptionalInt(rd, "byproductCount", rCtx, out rec.ByproductCount);
                    TryGetOptionalFloat(rd, "byproductChance", rCtx, out rec.ByproductChance);
                    TryGetOptionalString(rd, "label", rCtx, out rec.Label);

                    if (!okMachine || !okInItem || !okInCnt || !okDur)
                    {
                        continue;
                    }
                    if (rec.InputCount <= 0)
                    {
                        ReportError(rCtx + ".inputCount 必须大于 0，已忽略该配方。");
                        continue;
                    }
                    if (rec.DurationSeconds <= 0f)
                    {
                        ReportError(rCtx + ".durationSeconds 必须大于 0，已忽略该配方。");
                        continue;
                    }
                    if (!rec.ExplodesOnProcess && (string.IsNullOrEmpty(rec.OutputItem) || rec.OutputCount <= 0))
                    {
                        ReportError(rCtx + " 非爆炸配方必须提供有效的 outputItem 与大于 0 的 outputCount，已忽略该配方。");
                        continue;
                    }

                    root.Recipes.Add(rec);
                }
            }

            root.IsLoaded = true;
            return root;
        }

        // =========================================================================
        // 4. tech_tree.json 解析与交叉校验
        // =========================================================================
        private static TechTreeConfigRoot ParseTechTreeConfig(string rawJson)
        {
            TechTreeConfigRoot root = new TechTreeConfigRoot();
            Dictionary<string, object> obj = ParseRootObject(rawJson, "tech_tree.json");
            if (obj == null)
            {
                return root;
            }

            string boardItem;
            if (TryGetRequiredString(obj, "circuitBoardItem", "tech_tree.json", out boardItem))
            {
                root.CircuitBoardItem = boardItem;
            }
            string advChipItem;
            if (TryGetOptionalString(obj, "advancedChipItem", "tech_tree.json", out advChipItem)
                && !string.IsNullOrEmpty(advChipItem))
            {
                root.AdvancedChipItem = advChipItem;
            }

            List<object> nodesList;
            if (TryGetRequiredArray(obj, "nodes", "tech_tree.json", out nodesList))
            {
                HashSet<string> seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                HashSet<string> seenItems = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                for (int i = 0; i < nodesList.Count; i++)
                {
                    string nCtx = "tech_tree.json -> nodes[" + i + "]";
                    Dictionary<string, object> nd = nodesList[i] as Dictionary<string, object>;
                    if (nd == null)
                    {
                        ReportError(nCtx + " 必须是 JSON 对象，已忽略该科技节点。");
                        continue;
                    }

                    TechTreeNodeConfig node = new TechTreeNodeConfig();
                    bool okId = TryGetRequiredString(nd, "id", nCtx, out node.Id);
                    bool okLoc = TryGetRequiredString(nd, "locKey", nCtx, out node.LocKey);
                    bool okTier = TryGetRequiredInt(nd, "tier", nCtx, out node.Tier);
                    bool okCol = true;
                    if (nd.ContainsKey("column"))
                    {
                        okCol = TryGetRequiredInt(nd, "column", nCtx, out node.Column);
                        if (okCol && node.Column < 0)
                        {
                            ReportError(nCtx + " column 不能为负数，已忽略节点 '" + node.Id + "'。");
                            okCol = false;
                        }
                    }
                    bool okRow = true;
                    if (nd.ContainsKey("row"))
                    {
                        okRow = TryGetRequiredInt(nd, "row", nCtx, out node.Row);
                        if (okRow && node.Row < 0)
                        {
                            ReportError(nCtx + " row 不能为负数，已忽略节点 '" + node.Id + "'。");
                            okRow = false;
                        }
                    }
                    TryGetOptionalString(nd, "chipItem", nCtx, out node.ChipItem);
                    bool okBoards = TryGetRequiredInt(nd, "circuitBoardsRequired", nCtx, out node.CircuitBoardsRequired);
                    bool okHash = TryGetRequiredInt(nd, "hashBlocksRequired", nCtx, out node.HashBlocksRequired);
                    bool okWater = TryGetRequiredFloat(nd, "waterRequired", nCtx, out node.WaterRequired);

                    List<object> prereqRaw;
                    bool okPrereq = TryGetRequiredArray(nd, "prerequisites", nCtx, out prereqRaw);
                    List<object> unlockedRaw;
                    bool okUnlocked = TryGetRequiredArray(nd, "unlockedItems", nCtx, out unlockedRaw);

                    if (!okId || !okLoc || !okTier || !okCol || !okRow || !okBoards || !okHash || !okWater || !okPrereq || !okUnlocked)
                    {
                        continue;
                    }
                    if (seenIds.Contains(node.Id))
                    {
                        ReportError(nCtx + ".id '" + node.Id + "' 重复定义，已忽略重复节点。");
                        continue;
                    }
                    if (node.Tier < 1 || node.Tier > 4)
                    {
                        ReportError(nCtx + ".tier 必须在 1..4 之间，已忽略节点 '" + node.Id + "'。");
                        continue;
                    }
                    if (node.CircuitBoardsRequired <= 0 || node.HashBlocksRequired <= 0 || node.WaterRequired < 0f)
                    {
                        ReportError(nCtx + " 数值非法（circuitBoardsRequired/hashBlocksRequired 须 >0，waterRequired 须 >=0），已忽略节点 '" + node.Id + "'。");
                        continue;
                    }

                    List<string> prereqs = new List<string>(prereqRaw.Count);
                    for (int p = 0; p < prereqRaw.Count; p++)
                    {
                        string pid = prereqRaw[p] as string;
                        if (string.IsNullOrEmpty(pid) || pid.Trim().Length == 0)
                        {
                            ReportError(nCtx + ".prerequisites[" + p + "] 必须为非空字符串，已忽略该前置项。");
                            continue;
                        }
                        if (string.Equals(pid, node.Id, StringComparison.OrdinalIgnoreCase))
                        {
                            ReportError(nCtx + " 不能将自身 '" + node.Id + "' 设为前置科技，已忽略该前置项。");
                            continue;
                        }
                        prereqs.Add(pid);
                    }
                    node.Prerequisites = prereqs.ToArray();

                    List<string> unlocked = new List<string>(unlockedRaw.Count);
                    for (int u = 0; u < unlockedRaw.Count; u++)
                    {
                        string itemName = unlockedRaw[u] as string;
                        if (string.IsNullOrEmpty(itemName) || itemName.Trim().Length == 0)
                        {
                            ReportError(nCtx + ".unlockedItems[" + u + "] 必须为非空字符串，已忽略该解锁项。");
                            continue;
                        }
                        if (!seenItems.Add(itemName))
                        {
                            ReportError(nCtx + ".unlockedItems '" + itemName + "' 在多个科技节点中重复出现，已忽略重复项。");
                            continue;
                        }
                        unlocked.Add(itemName);
                    }
                    if (unlocked.Count == 0)
                    {
                        ReportError(nCtx + ".unlockedItems 不能为空，已忽略节点 '" + node.Id + "'。");
                        continue;
                    }
                    node.UnlockedItems = unlocked.ToArray();
                    seenIds.Add(node.Id);
                    root.Nodes.Add(node);
                }

                // 交叉校验：确保所有前置科技 ID 均存在于已加载节点集合中
                for (int i = 0; i < root.Nodes.Count; i++)
                {
                    TechTreeNodeConfig n = root.Nodes[i];
                    for (int p = 0; p < n.Prerequisites.Length; p++)
                    {
                        if (!seenIds.Contains(n.Prerequisites[p]))
                        {
                            ReportError("tech_tree.json -> 节点 '" + n.Id + "' 引用了不存在的前置科技 '" + n.Prerequisites[p] + "'。");
                        }
                    }
                }
            }

            root.IsLoaded = true;
            return root;
        }

        // =========================================================================
        // 5. trash_compactor.json 解析
        // =========================================================================
        private static TrashCompactorConfigRoot ParseTrashCompactorConfig(string rawJson)
        {
            TrashCompactorConfigRoot root = new TrashCompactorConfigRoot();
            Dictionary<string, object> obj = ParseRootObject(rawJson, "trash_compactor.json");
            if (obj == null)
            {
                return root;
            }

            TryGetRequiredString(obj, "outputItem", "trash_compactor.json", out root.OutputItem);
            TryGetRequiredInt(obj, "pointsPerCube", "trash_compactor.json", out root.PointsPerCube);
            TryGetRequiredInt(obj, "maxInputPoints", "trash_compactor.json", out root.MaxInputPoints);
            TryGetRequiredInt(obj, "maxOutputCubes", "trash_compactor.json", out root.MaxOutputCubes);
            TryGetRequiredFloat(obj, "cycleDurationSeconds", "trash_compactor.json", out root.CycleDurationSeconds);
            TryGetRequiredFloat(obj, "activePowerW", "trash_compactor.json", out root.ActivePowerW);
            TryGetRequiredFloat(obj, "standbyPowerW", "trash_compactor.json", out root.StandbyPowerW);

            List<object> rulesList;
            if (TryGetRequiredArray(obj, "rules", "trash_compactor.json", out rulesList))
            {
                for (int i = 0; i < rulesList.Count; i++)
                {
                    string rCtx = "trash_compactor.json -> rules[" + i + "]";
                    Dictionary<string, object> rd = rulesList[i] as Dictionary<string, object>;
                    if (rd == null)
                    {
                        ReportError(rCtx + " 必须是 JSON 对象，已忽略。");
                        continue;
                    }

                    string item;
                    int points;
                    bool okItem = TryGetRequiredString(rd, "item", rCtx, out item);
                    bool okPts = TryGetRequiredInt(rd, "points", rCtx, out points);
                    if (!okItem || !okPts)
                    {
                        continue;
                    }
                    if (points <= 0)
                    {
                        ReportError(rCtx + ".points 必须大于 0，已忽略规则 '" + item + "'。");
                        continue;
                    }
                    if (root.PointsByItem.ContainsKey(item))
                    {
                        ReportError(rCtx + ".item '" + item + "' 重复定义，已忽略重复规则。");
                        continue;
                    }

                    TrashCompactorRuleConfig rule = new TrashCompactorRuleConfig();
                    rule.Item = item;
                    rule.Points = points;
                    root.Rules.Add(rule);
                    root.PointsByItem[item] = points;
                }
            }

            root.IsLoaded = true;
            return root;
        }

        // =========================================================================
        // 6. drone_trading.json 解析
        // =========================================================================
        private static DroneTradingConfigRoot ParseDroneTradingConfig(string rawJson)
        {
            DroneTradingConfigRoot root = new DroneTradingConfigRoot();
            Dictionary<string, object> obj = ParseRootObject(rawJson, "drone_trading.json");
            if (obj == null)
            {
                return root;
            }

            TryGetRequiredString(obj, "currencyItem", "drone_trading.json", out root.CurrencyItem);
            TryGetRequiredInt(obj, "maxCurrencyBuffer", "drone_trading.json", out root.MaxCurrencyBuffer);
            TryGetRequiredInt(obj, "maxOutputBuffer", "drone_trading.json", out root.MaxOutputBuffer);
            TryGetRequiredFloat(obj, "defaultFlightDurationSeconds", "drone_trading.json", out root.DefaultFlightDurationSeconds);
            TryGetRequiredFloat(obj, "activePowerW", "drone_trading.json", out root.ActivePowerW);
            TryGetRequiredFloat(obj, "standbyPowerW", "drone_trading.json", out root.StandbyPowerW);

            List<object> offersList;
            if (TryGetRequiredArray(obj, "offers", "drone_trading.json", out offersList))
            {
                HashSet<string> seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < offersList.Count; i++)
                {
                    string oCtx = "drone_trading.json -> offers[" + i + "]";
                    Dictionary<string, object> od = offersList[i] as Dictionary<string, object>;
                    if (od == null)
                    {
                        ReportError(oCtx + " 必须是 JSON 对象，已忽略。");
                        continue;
                    }

                    DroneTradeOfferConfig offer = new DroneTradeOfferConfig();
                    bool okId = TryGetRequiredString(od, "id", oCtx, out offer.Id);
                    bool okReward = TryGetRequiredString(od, "rewardItem", oCtx, out offer.RewardItem);
                    bool okRewardCnt = TryGetRequiredInt(od, "rewardCount", oCtx, out offer.RewardCount);
                    bool okCost = TryGetRequiredInt(od, "costCubes", oCtx, out offer.CostCubes);
                    float flightSec;
                    if (TryGetOptionalFloat(od, "flightSeconds", oCtx, out flightSec) && flightSec > 0f)
                    {
                        offer.FlightSeconds = flightSec;
                    }
                    else
                    {
                        offer.FlightSeconds = root.DefaultFlightDurationSeconds;
                    }
                    int tier;
                    if (TryGetOptionalInt(od, "tier", oCtx, out tier) && tier >= 1)
                    {
                        offer.Tier = tier;
                    }
                    else
                    {
                        offer.Tier = 1;
                    }

                    if (!okId || !okReward || !okRewardCnt || !okCost)
                    {
                        continue;
                    }
                    if (offer.RewardCount <= 0 || offer.CostCubes <= 0 || offer.FlightSeconds <= 0f)
                    {
                        ReportError(oCtx + " 数值非法（rewardCount/costCubes/flightSeconds 须 > 0），已忽略商品 '" + offer.Id + "'。");
                        continue;
                    }
                    if (!seenIds.Add(offer.Id))
                    {
                        ReportError(oCtx + ".id '" + offer.Id + "' 重复定义，已忽略重复商品。");
                        continue;
                    }

                    root.Offers.Add(offer);
                }
            }

            root.IsLoaded = true;
            return root;
        }

        // =========================================================================
        // 7. assembler_recipes.json 解析
        // =========================================================================
        private static AutoAssemblerConfigRoot ParseAutoAssemblerConfig(string rawJson)
        {
            AutoAssemblerConfigRoot root = new AutoAssemblerConfigRoot();
            Dictionary<string, object> obj = ParseRootObject(rawJson, "assembler_recipes.json");
            if (obj == null)
            {
                return root;
            }

            TryGetRequiredFloat(obj, "activePowerW", "assembler_recipes.json", out root.ActivePowerW);
            TryGetRequiredFloat(obj, "standbyPowerW", "assembler_recipes.json", out root.StandbyPowerW);
            TryGetRequiredInt(obj, "maxInputPerSlot", "assembler_recipes.json", out root.MaxInputPerSlot);
            TryGetRequiredInt(obj, "maxOutputBuffer", "assembler_recipes.json", out root.MaxOutputBuffer);

            List<object> recipeList;
            if (TryGetRequiredArray(obj, "recipes", "assembler_recipes.json", out recipeList))
            {
                HashSet<string> seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < recipeList.Count; i++)
                {
                    string rCtx = "assembler_recipes.json -> recipes[" + i + "]";
                    Dictionary<string, object> rd = recipeList[i] as Dictionary<string, object>;
                    if (rd == null)
                    {
                        ReportError(rCtx + " 必须是 JSON 对象，已忽略。");
                        continue;
                    }

                    AssemblerRecipeConfig rec = new AssemblerRecipeConfig();
                    bool okId = TryGetRequiredString(rd, "id", rCtx, out rec.Id);
                    bool okOut = TryGetRequiredString(rd, "outputItem", rCtx, out rec.OutputItem);
                    bool okCnt = TryGetRequiredInt(rd, "outputCount", rCtx, out rec.OutputCount);
                    bool okDur = TryGetRequiredFloat(rd, "durationSeconds", rCtx, out rec.DurationSeconds);

                    List<object> ingList;
                    bool okIngs = TryGetRequiredArray(rd, "ingredients", rCtx, out ingList);
                    if (!okId || !okOut || !okCnt || !okDur || !okIngs)
                    {
                        continue;
                    }
                    if (rec.OutputCount <= 0 || rec.DurationSeconds <= 0f || ingList.Count == 0 || ingList.Count > 4)
                    {
                        ReportError(rCtx + " 数值非法或原料种类不在 1..4 之间，已忽略配方 '" + rec.Id + "'。");
                        continue;
                    }
                    if (!seenIds.Add(rec.Id))
                    {
                        ReportError(rCtx + ".id '" + rec.Id + "' 重复定义，已忽略。");
                        continue;
                    }

                    bool allIngsValid = true;
                    for (int j = 0; j < ingList.Count; j++)
                    {
                        string iCtx = rCtx + ".ingredients[" + j + "]";
                        Dictionary<string, object> idict = ingList[j] as Dictionary<string, object>;
                        if (idict == null)
                        {
                            ReportError(iCtx + " 必须是 JSON 对象，已忽略该配方。");
                            allIngsValid = false;
                            break;
                        }
                        AssemblerIngredientConfig ing = new AssemblerIngredientConfig();
                        bool okItem = TryGetRequiredString(idict, "item", iCtx, out ing.Item);
                        bool okAmount = TryGetRequiredInt(idict, "count", iCtx, out ing.Count);
                        if (!okItem || !okAmount || ing.Count <= 0)
                        {
                            allIngsValid = false;
                            break;
                        }
                        rec.Ingredients.Add(ing);
                    }

                    if (allIngsValid && rec.Ingredients.Count > 0)
                    {
                        root.Recipes.Add(rec);
                    }
                }
            }

            root.IsLoaded = true;
            return root;
        }

        // =========================================================================
        // 8. mining.json 解析（海底矿脉网格、刷新权重、储量与掉落表）
        // =========================================================================
        private static MiningConfigRoot ParseMiningConfig(string rawJson)
        {
            MiningConfigRoot root = new MiningConfigRoot();
            Dictionary<string, object> obj = ParseRootObject(rawJson, "mining.json");
            if (obj == null)
            {
                return root;
            }

            TryGetRequiredFloat(obj, "cellSizeMeters", "mining.json", out root.CellSizeMeters);

            List<object> veinList;
            if (TryGetRequiredArray(obj, "veins", "mining.json", out veinList))
            {
                for (int i = 0; i < veinList.Count; i++)
                {
                    string vCtx = "mining.json -> veins[" + i + "]";
                    Dictionary<string, object> vd = veinList[i] as Dictionary<string, object>;
                    if (vd == null)
                    {
                        ReportError(vCtx + " 必须是 JSON 对象，已忽略。");
                        continue;
                    }
                    DeepVeinRuleConfig rule = new DeepVeinRuleConfig();
                    bool okKind = TryGetRequiredString(vd, "kind", vCtx, out rule.Kind);
                    bool okWeight = TryGetRequiredInt(vd, "spawnWeight", vCtx, out rule.SpawnWeight);
                    bool okMin = TryGetRequiredInt(vd, "minReserve", vCtx, out rule.MinReserve);
                    bool okMax = TryGetRequiredInt(vd, "maxReserve", vCtx, out rule.MaxReserve);
                    if (!okKind || !okWeight || !okMin || !okMax || rule.SpawnWeight < 0 || rule.MinReserve < 0 || rule.MaxReserve < rule.MinReserve)
                    {
                        ReportError(vCtx + " 矿脉规则字段非法，已忽略。");
                        continue;
                    }

                    List<object> dropList;
                    if (TryGetRequiredArray(vd, "drops", vCtx, out dropList))
                    {
                        for (int j = 0; j < dropList.Count; j++)
                        {
                            string dCtx = vCtx + ".drops[" + j + "]";
                            Dictionary<string, object> dd = dropList[j] as Dictionary<string, object>;
                            if (dd == null) continue;
                            MiningDropWeightConfig dw = new MiningDropWeightConfig();
                            bool okItem = TryGetRequiredString(dd, "item", dCtx, out dw.Item);
                            bool okW = TryGetRequiredInt(dd, "weight", dCtx, out dw.Weight);
                            if (okItem && okW && dw.Weight > 0)
                            {
                                rule.Drops.Add(dw);
                            }
                        }
                    }

                    root.Veins.Add(rule);
                }
            }

            root.IsLoaded = (root.CellSizeMeters > 0f && root.Veins.Count > 0);
            return root;
        }

        // =========================================================================
        // 严格类型提取与报错辅助
        // =========================================================================
        private static Dictionary<string, object> ParseRootObject(string rawJson, string fileName)
        {
            if (string.IsNullOrEmpty(rawJson) || rawJson.Trim().Length == 0)
            {
                return null;
            }
            try
            {
                object parsed = MiniJson.Parse(rawJson);
                Dictionary<string, object> dict = parsed as Dictionary<string, object>;
                if (dict == null)
                {
                    ReportError("配置文件 '" + fileName + "' 根节点必须是 JSON 对象，对应配置将留空。");
                    return null;
                }
                return dict;
            }
            catch (Exception ex)
            {
                ReportError("解析配置文件 '" + fileName + "' 失败：" + ex.Message + "，对应配置将留空。");
                return null;
            }
        }

        private static bool TryGetRequiredObject(Dictionary<string, object> dict, string key, string ctx, out Dictionary<string, object> value)
        {
            value = null;
            object raw;
            if (!dict.TryGetValue(key, out raw) || raw == null)
            {
                ReportError(ctx + " 缺少必需对象字段 '" + key + "'，已留空。");
                return false;
            }
            value = raw as Dictionary<string, object>;
            if (value == null)
            {
                ReportError(ctx + "." + key + " 类型错误（应为 JSON 对象），已留空。");
                return false;
            }
            return true;
        }

        private static bool TryGetRequiredArray(Dictionary<string, object> dict, string key, string ctx, out List<object> value)
        {
            value = null;
            object raw;
            if (!dict.TryGetValue(key, out raw) || raw == null)
            {
                ReportError(ctx + " 缺少必需数组字段 '" + key + "'，已留空。");
                return false;
            }
            value = raw as List<object>;
            if (value == null)
            {
                ReportError(ctx + "." + key + " 类型错误（应为 JSON 数组），已留空。");
                return false;
            }
            return true;
        }

        private static bool TryGetRequiredString(Dictionary<string, object> dict, string key, string ctx, out string value)
        {
            value = null;
            object raw;
            if (!dict.TryGetValue(key, out raw) || raw == null)
            {
                ReportError(ctx + " 缺少必需字符串字段 '" + key + "'，已留空。");
                return false;
            }
            string s = raw as string;
            if (string.IsNullOrEmpty(s))
            {
                ReportError(ctx + "." + key + " 必须是非空字符串，已留空。");
                return false;
            }
            value = s;
            return true;
        }

        private static bool TryGetOptionalString(Dictionary<string, object> dict, string key, string ctx, out string value)
        {
            value = null;
            object raw;
            if (!dict.TryGetValue(key, out raw) || raw == null)
            {
                return false;
            }
            string s = raw as string;
            if (s == null)
            {
                ReportError(ctx + "." + key + " 类型错误（应为字符串或 null），已留空。");
                return false;
            }
            value = s;
            return true;
        }

        private static bool TryGetRequiredFloat(Dictionary<string, object> dict, string key, string ctx, out float value)
        {
            value = 0f;
            object raw;
            if (!dict.TryGetValue(key, out raw) || raw == null)
            {
                ReportError(ctx + " 缺少必需数值字段 '" + key + "'，已留空（0）。");
                return false;
            }
            if (!TryConvertFloat(raw, out value))
            {
                ReportError(ctx + "." + key + " 类型错误（应为数字），已留空（0）。");
                return false;
            }
            return true;
        }

        private static bool TryGetOptionalFloat(Dictionary<string, object> dict, string key, string ctx, out float value)
        {
            value = 0f;
            object raw;
            if (!dict.TryGetValue(key, out raw) || raw == null)
            {
                return false;
            }
            if (!TryConvertFloat(raw, out value))
            {
                ReportError(ctx + "." + key + " 类型错误（应为数字），已留空（0）。");
                return false;
            }
            return true;
        }

        private static bool TryGetRequiredInt(Dictionary<string, object> dict, string key, string ctx, out int value)
        {
            value = 0;
            object raw;
            if (!dict.TryGetValue(key, out raw) || raw == null)
            {
                ReportError(ctx + " 缺少必需整数字段 '" + key + "'，已留空（0）。");
                return false;
            }
            if (!TryConvertInt(raw, out value))
            {
                ReportError(ctx + "." + key + " 类型错误（应为整数），已留空（0）。");
                return false;
            }
            return true;
        }

        private static bool TryGetOptionalInt(Dictionary<string, object> dict, string key, string ctx, out int value)
        {
            value = 0;
            object raw;
            if (!dict.TryGetValue(key, out raw) || raw == null)
            {
                return false;
            }
            if (!TryConvertInt(raw, out value))
            {
                ReportError(ctx + "." + key + " 类型错误（应为整数），已留空（0）。");
                return false;
            }
            return true;
        }

        private static bool TryGetRequiredBool(Dictionary<string, object> dict, string key, string ctx, out bool value)
        {
            value = false;
            object raw;
            if (!dict.TryGetValue(key, out raw) || raw == null)
            {
                ReportError(ctx + " 缺少必需布尔字段 '" + key + "'，已留空（false）。");
                return false;
            }
            if (!(raw is bool))
            {
                ReportError(ctx + "." + key + " 类型错误（应为布尔值），已留空（false）。");
                return false;
            }
            value = (bool)raw;
            return true;
        }

        private static bool TryGetOptionalBool(Dictionary<string, object> dict, string key, string ctx, out bool value)
        {
            value = false;
            object raw;
            if (!dict.TryGetValue(key, out raw) || raw == null)
            {
                return false;
            }
            if (!(raw is bool))
            {
                ReportError(ctx + "." + key + " 类型错误（应为布尔值），已留空（false）。");
                return false;
            }
            value = (bool)raw;
            return true;
        }

        private static bool TryGetRequiredFloatArray(Dictionary<string, object> dict, string key, string ctx, out float[] value)
        {
            value = new float[0];
            List<object> list;
            if (!TryGetRequiredArray(dict, key, ctx, out list))
            {
                return false;
            }
            if (list.Count == 0)
            {
                ReportError(ctx + "." + key + " 数组不能为空，已留空。");
                return false;
            }
            float[] arr = new float[list.Count];
            for (int i = 0; i < list.Count; i++)
            {
                float f;
                if (!TryConvertFloat(list[i], out f))
                {
                    ReportError(ctx + "." + key + "[" + i + "] 类型错误（应为数字），该数组已留空。");
                    return false;
                }
                arr[i] = f;
            }
            value = arr;
            return true;
        }

        private static bool TryConvertFloat(object raw, out float value)
        {
            value = 0f;
            if (raw is long)
            {
                value = (float)(long)raw;
                return true;
            }
            if (raw is double)
            {
                value = (float)(double)raw;
                return true;
            }
            if (raw is int)
            {
                value = (float)(int)raw;
                return true;
            }
            if (raw is float)
            {
                value = (float)raw;
                return true;
            }
            return false;
        }

        private static bool TryConvertInt(object raw, out int value)
        {
            value = 0;
            if (raw is long)
            {
                long l = (long)raw;
                if (l < int.MinValue || l > int.MaxValue) return false;
                value = (int)l;
                return true;
            }
            if (raw is int)
            {
                value = (int)raw;
                return true;
            }
            if (raw is double)
            {
                double d = (double)raw;
                if (Math.Abs(d - Math.Round(d)) < 1e-6 && d >= int.MinValue && d <= int.MaxValue)
                {
                    value = (int)Math.Round(d);
                    return true;
                }
            }
            return false;
        }
    }
}
