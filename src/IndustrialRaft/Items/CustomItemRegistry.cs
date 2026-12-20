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
    public static class CustomItemRegistry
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

            InjectItemIfMissing(allItems, _wrenchItem);
            InjectItemIfMissing(allItems, _generatorItem);
            InjectItemIfMissing(allItems, _powerCableItem);
            InjectItemIfMissing(allItems, _cableConnectorItem);
            InjectItemIfMissing(allItems, _batteryBankItem);
            InjectItemIfMissing(allItems, _industrialLampItem);
            InjectItemIfMissing(allItems, _electricEngineItem);
            InjectItemIfMissing(allItems, _electricKnifeItem);
            InjectItemIfMissing(allItems, _electricBowItem);
            InjectItemIfMissing(allItems, _electricAxeItem);
            InjectItemIfMissing(allItems, _electricShovelItem);
            InjectItemIfMissing(allItems, _toolChargingStationItem);
            InjectItemIfMissing(allItems, _metalDustItem);
            InjectItemIfMissing(allItems, _copperDustItem);
            InjectItemIfMissing(allItems, _titaniumDustItem);
            InjectItemIfMissing(allItems, _oreCrusherItem);
            InjectItemIfMissing(allItems, _electricArcFurnaceItem);
            InjectItemIfMissing(allItems, _purifiedMetalDustItem);
            InjectItemIfMissing(allItems, _purifiedCopperDustItem);
            InjectItemIfMissing(allItems, _purifiedTitaniumDustItem);
            InjectItemIfMissing(allItems, _oreWasherItem);
            InjectItemIfMissing(allItems, _electrolyticMetalCrystalItem);
            InjectItemIfMissing(allItems, _electrolyticCopperCrystalItem);
            InjectItemIfMissing(allItems, _spongeTitaniumCrystalItem);
            InjectItemIfMissing(allItems, _chemicalElectrolyzerItem);
            InjectItemIfMissing(allItems, _phasedArrayRadarItem);
            InjectItemIfMissing(allItems, _cationCannonItem);
            InjectItemIfMissing(allItems, _radarTerminalItem);
            RefreshLocalization();
        }

        public static void RefreshLocalization()
        {
            if (_wrenchItem != null && _wrenchItem.settings_Inventory != null)
            {
                _wrenchItem.settings_Inventory.DisplayName = "工业扳手";
                _wrenchItem.settings_Inventory.Description = "工业化基础工具。左键切换工业机器转速与启停，右键拆除设备上的电缆连接头。";
            }

            if (_generatorItem != null && _generatorItem.settings_Inventory != null)
            {
                _generatorItem.settings_Inventory.DisplayName = "工业原型电机";
                _generatorItem.settings_Inventory.Description = "需要燃料驱动的工业发电机原型。放置后默认静止，按 E 添加木板或生物燃料启动，紧邻甲板电缆可自动并网供电。";
            }

            if (_powerCableItem != null && _powerCableItem.settings_Inventory != null)
            {
                _powerCableItem.settings_Inventory.DisplayName = "甲板电缆";
                _powerCableItem.settings_Inventory.Description = "固定在木筏甲板上的工业电缆建筑。相邻铺设会自动拼接成电网并自动接入紧邻的发电机，带实时通电指示灯。";
            }

            if (_cableConnectorItem != null && _cableConnectorItem.settings_Inventory != null)
            {
                _cableConnectorItem.settings_Inventory.DisplayName = "电缆连接头";
                _cableConnectorItem.settings_Inventory.Description = "末端双极接线头。手持后左键依次点击甲板电缆接线盒和附近的电池充电座即可接入供电，右键取消或拆除。";
            }

            if (_batteryBankItem != null && _batteryBankItem.settings_Inventory != null)
            {
                _batteryBankItem.settings_Inventory.DisplayName = "工业储电模块";
                _batteryBankItem.settings_Inventory.Description = "容量 3600Wh 的电网储能电池组。发电盈余时自动蓄电、发电不足时自动放电补足；储存电量会随时间少量自放电。紧邻甲板电缆自动并网，按 E 切换工作模式。";
            }

            if (_industrialLampItem != null && _industrialLampItem.settings_Inventory != null)
            {
                _industrialLampItem.settings_Inventory.DisplayName = "航海工业电灯";
                _industrialLampItem.settings_Inventory.Description = "废土航海风鹅颈搪瓷铁笼立灯（额定 15W）。紧邻甲板电缆自动并网，也可使用电缆连接头接入底座红/蓝接线柱；按 E 开关照明。";
            }

            if (_electricEngineItem != null && _electricEngineItem.settings_Inventory != null)
            {
                _electricEngineItem.settings_Inventory.DisplayName = "重型电动推进引擎";
                _electricEngineItem.settings_Inventory.Description = "3x3 甲板中央大明轮电动船用引擎（额定 180W，承重 250 地基）。接入电网后按 E 启停，按 R 或扳手左键切换前进/倒船，可与原版引擎叠加推力。";
            }

            if (_electricKnifeItem != null && _electricKnifeItem.settings_Inventory != null)
            {
                _electricKnifeItem.settings_Inventory.DisplayName = "电动高频刀";
                _electricKnifeItem.settings_Inventory.Description = "高效率电动近战与劈砍工具（高伤害、快攻速、广攻击距离，可砍断任务藤蔓）。使用时消耗电量，耗尽不损毁，可放入工具充电站或按 R 消耗背包电池充电。";
            }

            if (_electricBowItem != null && _electricBowItem.settings_Inventory != null)
            {
                _electricBowItem.settings_Inventory.DisplayName = "电磁复合弓";
                _electricBowItem.settings_Inventory.Description = "高效率电动助推复合弓（2.6 倍蓄力速度、1.45 倍高初速弹道）。使用时消耗电量与箭矢，耗尽不损毁，可放入工具充电站或按 R 用电池充电。";
            }

            if (_electricAxeItem != null && _electricAxeItem.settings_Inventory != null)
            {
                _electricAxeItem.settings_Inventory.DisplayName = "电动链锯斧";
                _electricAxeItem.settings_Inventory.Description = "高效率电动伐木与拆解斧（4.4 倍速拆除建筑、双倍砍树效率）。使用时消耗电量，耗尽不损毁，可放入工具充电站或按 R 用电池充电。";
            }

            if (_electricShovelItem != null && _electricShovelItem.settings_Inventory != null)
            {
                _electricShovelItem.settings_Inventory.DisplayName = "电动震动铲";
                _electricShovelItem.settings_Inventory.Description = "高效率电动挖掘铲（3 倍速挖土堆、双倍挖宝进度、更长作业距离）。使用时消耗电量，耗尽不损毁，可放入工具充电站或按 R 用电池充电。";
            }

            if (_toolChargingStationItem != null && _toolChargingStationItem.settings_Inventory != null)
            {
                _toolChargingStationItem.settings_Inventory.DisplayName = "工具充电站";
                _toolChargingStationItem.settings_Inventory.Description = "电动工具专用磁感应充电台（充电功率 60W，充满自动 0W 待机）。紧邻甲板电缆自动并网，也可使用电缆连接头接入正面红/蓝接线柱；手持电动工具按 E 放入或取回。";
            }

            if (_metalDustItem != null && _metalDustItem.settings_Inventory != null)
            {
                _metalDustItem.settings_Inventory.DisplayName = "金属矿粉";
                _metalDustItem.settings_Inventory.Description = "原金属矿经工业粉碎机研磨而成的精细金属矿粉。放入工业电弧炉即可高效冶炼为金属锭（1 份原矿 → 2 份矿粉 → 2 块金属锭）。";
            }

            if (_copperDustItem != null && _copperDustItem.settings_Inventory != null)
            {
                _copperDustItem.settings_Inventory.DisplayName = "铜矿粉";
                _copperDustItem.settings_Inventory.Description = "原铜矿经工业粉碎机研磨而成的精细铜矿粉。放入工业电弧炉即可高效冶炼为铜锭（1 份原矿 → 2 份矿粉 → 2 块铜锭）。";
            }

            if (_titaniumDustItem != null && _titaniumDustItem.settings_Inventory != null)
            {
                _titaniumDustItem.settings_Inventory.DisplayName = "钛矿粉";
                _titaniumDustItem.settings_Inventory.Description = "原钛矿经工业粉碎机研磨而成的精细钛矿粉。放入工业电弧炉即可高效冶炼为钛锭（1 份原矿 → 2 份矿粉 → 2 块钛锭）。";
            }

            if (_oreCrusherItem != null && _oreCrusherItem.settings_Inventory != null)
            {
                _oreCrusherItem.settings_Inventory.DisplayName = "工业粉碎机";
                _oreCrusherItem.settings_Inventory.Description = "双辊工业破碎机（工作负载 80W，空闲 0W 待机）。可将金属/铜/钛原矿粉碎为双倍矿粉（25% 伴生沙子），也可将石头粉碎为沙子或从废料回收金属矿粉。按 E 投料（Shift+E 批量），按 R 取回产物。";
            }

            if (_electricArcFurnaceItem != null && _electricArcFurnaceItem.settings_Inventory != null)
            {
                _electricArcFurnaceItem.settings_Inventory.DisplayName = "工业电弧炉";
                _electricArcFurnaceItem.settings_Inventory.Description = "三相石墨电极高温电弧冶炼炉（工作负载 140W，空闲 0W 待机）。无需木板燃料，可高速冶炼精矿、矿粉或原矿为金属锭，并可快速将沙子烧制成玻璃。按 E 投料（Shift+E 批量），按 R 取回产物。";
            }

            if (_purifiedMetalDustItem != null && _purifiedMetalDustItem.settings_Inventory != null)
            {
                _purifiedMetalDustItem.settings_Inventory.DisplayName = "湿法金属精矿浆";
                _purifiedMetalDustItem.settings_Inventory.Description = "金属矿粉经海水湿式磁选后的含水精矿浆（含水分与氯盐），需送入工业化学电解槽电积提纯为电解纯铁晶。";
            }

            if (_purifiedCopperDustItem != null && _purifiedCopperDustItem.settings_Inventory != null)
            {
                _purifiedCopperDustItem.settings_Inventory.DisplayName = "湿法铜精矿浆";
                _purifiedCopperDustItem.settings_Inventory.Description = "铜矿粉经海水泡沫浮选后的含水精矿浆（含水分与浮选盐分），需送入工业化学电解槽电解精炼为阴极电解铜晶。";
            }

            if (_purifiedTitaniumDustItem != null && _purifiedTitaniumDustItem.settings_Inventory != null)
            {
                _purifiedTitaniumDustItem.settings_Inventory.DisplayName = "湿法钛精矿浆";
                _purifiedTitaniumDustItem.settings_Inventory.Description = "钛矿粉经海水重磁选后的含水精矿浆（含水分与氯盐），需送入工业化学电解槽经克罗尔氯化还原为海绵钛晶块。";
            }

            if (_oreWasherItem != null && _oreWasherItem.settings_Inventory != null)
            {
                _oreWasherItem.settings_Inventory.DisplayName = "工业洗矿磁选机";
                _oreWasherItem.settings_Inventory.Description = "3×3 湿法调浆与永磁筒式磁选机组（工作负载 100W，空闲 0W 待机）。将 2 份矿粉经调浆、湿式磁选与脱水刮板洗选为 3 份湿法精矿浆（附带黏土/沙子/金属矿粉副产物，供化学电解槽提纯至 4 倍产出），也可将 2 份沙子水洗淘出 1 份黏土。对准右侧投料口按 E 投料（Shift+E 批量），对准左侧出料区按 E 领取成品。";
            }

            if (_electrolyticMetalCrystalItem != null && _electrolyticMetalCrystalItem.settings_Inventory != null)
            {
                _electrolyticMetalCrystalItem.settings_Inventory.DisplayName = "电解纯铁晶";
                _electrolyticMetalCrystalItem.settings_Inventory.Description = "湿法金属精矿浆经氯盐电积析出的干燥高纯电解铁晶。投入工业电弧炉极速真空重熔即可铸成金属锭（1 原矿 → 2 矿粉 → 3 湿法精矿浆 → 4 电解晶 → 4 金属锭）。";
            }

            if (_electrolyticCopperCrystalItem != null && _electrolyticCopperCrystalItem.settings_Inventory != null)
            {
                _electrolyticCopperCrystalItem.settings_Inventory.DisplayName = "阴极电解铜晶";
                _electrolyticCopperCrystalItem.settings_Inventory.Description = "湿法铜精矿浆经湿法电解精炼在阴极沉积的干燥 99.99% 电解铜晶。投入工业电弧炉极速重熔即可铸成铜锭（1 原矿 → 4 铜锭）。";
            }

            if (_spongeTitaniumCrystalItem != null && _spongeTitaniumCrystalItem.settings_Inventory != null)
            {
                _spongeTitaniumCrystalItem.settings_Inventory.DisplayName = "海绵钛晶块";
                _spongeTitaniumCrystalItem.settings_Inventory.Description = "湿法钛精矿浆经克罗尔氯化与电化学还原制得的干燥多孔海绵钛晶块。投入工业电弧炉真空电弧重熔即可铸成钛锭（1 原矿 → 4 钛锭）。";
            }

            if (_chemicalElectrolyzerItem != null && _chemicalElectrolyzerItem.settings_Inventory != null)
            {
                _chemicalElectrolyzerItem.settings_Inventory.DisplayName = "工业化学电解槽";
                _chemicalElectrolyzerItem.settings_Inventory.Description = "3×3 高功率直流电化学精炼与氯碱电解机组（工作负载 180W，空闲 0W 待机）。将 3 份湿法精矿浆经酸浸溶料、阴极电积、桁车吊运与液压剥片精炼为 4 份电解晶/海绵钛（实现 4 倍矿石产出并伴生爆炸粉末/金属矿粉），也可将 4 份沙子配合卤水电解制取爆炸粉末。对准右侧酸浸投料口按 E 投料（Shift+E 批量），对准左侧出料区按 E 领取成品。";
            }

            if (_phasedArrayRadarItem != null && _phasedArrayRadarItem.settings_Inventory != null)
            {
                _phasedArrayRadarItem.settings_Inventory.DisplayName = "相控阵雷达";
                _phasedArrayRadarItem.settings_Inventory.Description = "4×4 甲板宽、3 层高的舰载四面有源相控阵雷达塔（额定 160W）。兼容原版天线与 4 位剧情频率调谐体系，可追踪周边岛屿、测绘周边地形并实时锁定 500m 内生物目标。需搭配独立部署的【相控阵雷达终端】进行操作与阳离子炮火控引导。按 E 开关雷达电源。";
            }

            if (_cationCannonItem != null && _cationCannonItem.settings_Inventory != null)
            {
                _cationCannonItem.settings_Inventory.DisplayName = "舰载阳离子炮";
                _cationCannonItem.settings_Inventory.Description = "4×6 甲板、2 层高的重型舰载高能阳离子炮塔（充能 320W / 满能待机 20W）。需配合相控阵雷达与独立【相控阵雷达终端】进行火控锁定与开火指令，射程 500m，对主目标造成 500 点高额直接伤害并对落点 12m 内敌对/野生生物造成 220 点等离子溅射伤害。按 E 开关机。";
            }

            if (_radarTerminalItem != null && _radarTerminalItem.settings_Inventory != null)
            {
                _radarTerminalItem.settings_Inventory.DisplayName = "相控阵雷达终端";
                _radarTerminalItem.settings_Inventory.Description = "军用舰桥/CIC 三联屏实体按钮操控终端与阳离子炮火控台（约 2×1 甲板、1 层高，额定 40W，无弹窗纯实景交互）。三块屏幕实时渲染 PPI 扫描屏、4 位剧情频率导航屏与阳离子炮火控屏；直接瞄准台面 22 组实体按钮、4 位频率旋钮、轨迹球、红色武器保险护罩或主雷达屏按 E 即可完成全部雷达与火控操控！";
            }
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
                "原金属矿经工业粉碎机研磨而成的精细金属矿粉。放入工业电弧炉即可高效冶炼为金属锭（1 份原矿 → 2 份矿粉 → 2 块金属锭）。",
                ProceduralAssetFactory.CreateMetalDustIcon());

            _copperDustItem = BuildOreDustItem(
                PluginInfo.ItemIndexCopperDust, PluginInfo.ItemNameCopperDust,
                "IR/Item/CopperDust", "铜矿粉",
                "原铜矿经工业粉碎机研磨而成的精细铜矿粉。放入工业电弧炉即可高效冶炼为铜锭（1 份原矿 → 2 份矿粉 → 2 块铜锭）。",
                ProceduralAssetFactory.CreateCopperDustIcon());

            _titaniumDustItem = BuildOreDustItem(
                PluginInfo.ItemIndexTitaniumDust, PluginInfo.ItemNameTitaniumDust,
                "IR/Item/TitaniumDust", "钛矿粉",
                "原钛矿经工业粉碎机研磨而成的精细钛矿粉。放入工业电弧炉即可高效冶炼为钛锭（1 份原矿 → 2 份矿粉 → 2 块钛锭）。",
                ProceduralAssetFactory.CreateTitaniumDustIcon());

            _oreCrusherItem = BuildOreCrusherItem(allItems, plank, copperIngot);
            _electricArcFurnaceItem = BuildElectricArcFurnaceItem(allItems, plank, copperIngot, glass);

            _purifiedMetalDustItem = BuildOreDustItem(
                PluginInfo.ItemIndexPurifiedMetalDust, PluginInfo.ItemNamePurifiedMetalDust,
                "IR/Item/PurifiedMetalDust", "湿法金属精矿浆",
                "金属矿粉经海水湿式磁选后的含水精矿浆（含水分与氯盐），需送入工业化学电解槽电积提纯为电解纯铁晶。",
                ProceduralAssetFactory.CreatePurifiedMetalDustIcon());

            _purifiedCopperDustItem = BuildOreDustItem(
                PluginInfo.ItemIndexPurifiedCopperDust, PluginInfo.ItemNamePurifiedCopperDust,
                "IR/Item/PurifiedCopperDust", "湿法铜精矿浆",
                "铜矿粉经海水泡沫浮选后的含水精矿浆（含水分与浮选盐分），需送入工业化学电解槽电解精炼为阴极电解铜晶。",
                ProceduralAssetFactory.CreatePurifiedCopperDustIcon());

            _purifiedTitaniumDustItem = BuildOreDustItem(
                PluginInfo.ItemIndexPurifiedTitaniumDust, PluginInfo.ItemNamePurifiedTitaniumDust,
                "IR/Item/PurifiedTitaniumDust", "湿法钛精矿浆",
                "钛矿粉经海水重磁选后的含水精矿浆（含水分与氯盐），需送入工业化学电解槽经克罗尔氯化还原为海绵钛晶块。",
                ProceduralAssetFactory.CreatePurifiedTitaniumDustIcon());

            _oreWasherItem = BuildOreWasherItem(allItems, plank, plastic, copperIngot, glass);

            _electrolyticMetalCrystalItem = BuildOreDustItem(
                PluginInfo.ItemIndexElectrolyticMetalCrystal, PluginInfo.ItemNameElectrolyticMetalCrystal,
                "IR/Item/ElectrolyticMetalCrystal", "电解纯铁晶",
                "高纯金属精矿经氯盐电积析出的高纯电解铁晶。投入工业电弧炉极速真空重熔即可铸成金属锭（1 原矿 → 2 矿粉 → 3 精矿 → 4 电解晶 → 4 金属锭）。",
                ProceduralAssetFactory.CreateElectrolyticMetalCrystalIcon());

            _electrolyticCopperCrystalItem = BuildOreDustItem(
                PluginInfo.ItemIndexElectrolyticCopperCrystal, PluginInfo.ItemNameElectrolyticCopperCrystal,
                "IR/Item/ElectrolyticCopperCrystal", "阴极电解铜晶",
                "高纯铜精矿经湿法电解精炼在阴极沉积的 99.99% 电解铜晶。投入工业电弧炉极速重熔即可铸成铜锭（1 原矿 → 4 铜锭）。",
                ProceduralAssetFactory.CreateElectrolyticCopperCrystalIcon());

            _spongeTitaniumCrystalItem = BuildOreDustItem(
                PluginInfo.ItemIndexSpongeTitaniumCrystal, PluginInfo.ItemNameSpongeTitaniumCrystal,
                "IR/Item/SpongeTitaniumCrystal", "海绵钛晶块",
                "高纯钛精矿经克罗尔氯化与电化学还原制得的多孔海绵钛晶块。投入工业电弧炉真空电弧重熔即可铸成钛锭（1 原矿 → 4 钛锭）。",
                ProceduralAssetFactory.CreateSpongeTitaniumCrystalIcon());

            _chemicalElectrolyzerItem = BuildChemicalElectrolyzerItem(allItems, plank, copperIngot, glass);
            _phasedArrayRadarItem = BuildPhasedArrayRadarItem(allItems, plank, plastic, copperIngot, glass);
            _cationCannonItem = BuildCationCannonItem(allItems, plank, plastic, copperIngot, glass);
            _radarTerminalItem = BuildRadarTerminalItem(allItems, plank, plastic, copperIngot, glass);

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

        private static Item_Base BuildWrenchItem(Item_Base plank, Item_Base plastic)
        {
            Item_Base item = ScriptableObject.CreateInstance<Item_Base>();
            item.name = PluginInfo.ItemNameWrench;
            item.Initialize(PluginInfo.ItemIndexWrench, PluginInfo.ItemNameWrench, 1);

            InitDefaultEmptySettings(item);

            Sprite icon = ProceduralAssetFactory.CreateWrenchIcon();
            item.settings_Inventory = new ItemInstance_Inventory(icon, "IR/Item/IndustrialWrench", 1);
            item.settings_Inventory.DisplayName = "工业扳手";
            item.settings_Inventory.Description = "工业化基础工具。手持后对准工业机器左键可切换转速挡位与启停。";

            item.settings_usable = new ItemInstance_Usable(
                "LMB",
                0.35f,
                0,
                true,
                false,
                PlayerAnimation.Index_4_HammerAxe,
                PlayerAnimation.Trigger_ItemHitTrigger,
                false,
                false,
                false,
                "ItemHitTrigger");

            ItemInstance_Recipe recipe = new ItemInstance_Recipe(CraftingCategory.Tools, true, true, string.Empty, 0);
            recipe.NewCost = BuildSimpleCost(plank, 1, plastic, 1);
            item.settings_recipe = recipe;

            return item;
        }

        private static Item_Base BuildPrototypeGeneratorItem(List<Item_Base> allItems, Item_Base plank, Item_Base plastic)
        {
            Item_Base item = ScriptableObject.CreateInstance<Item_Base>();
            item.name = PluginInfo.ItemNamePrototypeGenerator;
            item.Initialize(PluginInfo.ItemIndexPrototypeGenerator, PluginInfo.ItemNamePrototypeGenerator, 1);

            InitDefaultEmptySettings(item);

            Sprite icon = ProceduralAssetFactory.CreateGeneratorIcon();
            item.settings_Inventory = new ItemInstance_Inventory(icon, "IR/Item/PrototypeGenerator", 5);
            item.settings_Inventory.DisplayName = "工业原型电机";
            item.settings_Inventory.Description = "带实时运转动画的测试用工业建筑。放置后自动运转，按 E 启停，用工业扳手左键调速。";

            Item_Base templateItem;
            Block template = FindCleanPlaceableTemplate(allItems, out templateItem);
            if (templateItem != null)
            {
                RegisterPlacementTemplate(item.UniqueIndex, templateItem);
            }
            Block customPrefab = CreatePrototypeGeneratorPrefab(template, item);

            item.settings_buildable = new ItemInstance_Buildable(customPrefab, true, true, false);

            item.settings_usable = new ItemInstance_Usable(
                "LMB",
                0.2f,
                0,
                true,
                false,
                PlayerAnimation.Index_1_Point,
                PlayerAnimation.None,
                false,
                false,
                false,
                string.Empty);

            ItemInstance_Recipe recipe = new ItemInstance_Recipe(CraftingCategory.Resources, true, true, string.Empty, 0);
            recipe.NewCost = BuildSimpleCost(plank, 2, plastic, 2);
            item.settings_recipe = recipe;

            return item;
        }

        private static Item_Base BuildPowerCableItem(List<Item_Base> allItems, Item_Base thatch, Item_Base copperIngot)
        {
            Item_Base item = ScriptableObject.CreateInstance<Item_Base>();
            item.name = PluginInfo.ItemNamePowerCable;
            item.Initialize(PluginInfo.ItemIndexPowerCable, PluginInfo.ItemNamePowerCable, 1);

            InitDefaultEmptySettings(item);

            Sprite icon = ProceduralAssetFactory.CreateCopperWireIcon();
            item.settings_Inventory = new ItemInstance_Inventory(icon, "IR/Item/PowerCable", 20);
            item.settings_Inventory.DisplayName = "甲板电缆";
            item.settings_Inventory.Description = "固定在木筏甲板或墙面上的低矮工业电缆。支持水平、垂直跨层与贴墙自动拼接，仅在首尾、分支及连接处显示接线盒。";

            Item_Base floorTemplateItem;
            Block floorTemplate = FindCleanPlaceableTemplate(allItems, out floorTemplateItem);
            if (floorTemplateItem != null)
            {
                RegisterPlacementTemplate(item.UniqueIndex, floorTemplateItem);
            }
            Block floorPrefab = CreateDeckCablePrefab(floorTemplate, item, DPS.Floor);

            List<Block> cablePrefabs = new List<Block>();
            cablePrefabs.Add(floorPrefab);

            Item_Base wallTemplateItem;
            Block wallTemplate = FindWallPlaceableTemplate(allItems, out wallTemplateItem);
            if (wallTemplate != null)
            {
                if (wallTemplateItem != null)
                {
                    RegisterPlacementTemplate(item.UniqueIndex, wallTemplateItem);
                }
                Block wallPrefab = CreateDeckCablePrefab(wallTemplate, item, DPS.Wall);
                cablePrefabs.Add(wallPrefab);
            }

            item.settings_buildable = new ItemInstance_Buildable(floorPrefab, true, true, false);
            if (GameReflection.BuildableBlockPrefabs != null && cablePrefabs.Count > 1)
            {
                GameReflection.BuildableBlockPrefabs.SetValue(item.settings_buildable, cablePrefabs.ToArray());
            }

            item.settings_usable = new ItemInstance_Usable(
                "LMB",
                0.15f,
                0,
                true,
                false,
                PlayerAnimation.Index_1_Point,
                PlayerAnimation.None,
                false,
                false,
                false,
                string.Empty);

            ItemInstance_Recipe recipe = new ItemInstance_Recipe(CraftingCategory.Resources, true, true, string.Empty, 0);
            recipe.NewCost = BuildSimpleCost(thatch, 2, copperIngot, 1);
            item.settings_recipe = recipe;

            return item;
        }

        private static Item_Base BuildCableConnectorItem(Item_Base thatch, Item_Base copperIngot)
        {
            Item_Base item = ScriptableObject.CreateInstance<Item_Base>();
            item.name = PluginInfo.ItemNameCableConnector;
            item.Initialize(PluginInfo.ItemIndexCableConnector, PluginInfo.ItemNameCableConnector, 1);

            InitDefaultEmptySettings(item);

            Sprite icon = ProceduralAssetFactory.CreateCopperWireIcon();
            item.settings_Inventory = new ItemInstance_Inventory(icon, "IR/Item/CableConnector", 20);
            item.settings_Inventory.DisplayName = "电缆连接头";
            item.settings_Inventory.Description = "末端双极接线头。手持后左键依次点击甲板电缆接线盒和附近的电池充电座即可接入供电，右键取消或拆除。";

            item.settings_usable = new ItemInstance_Usable(
                "LMB",
                0.25f,
                0,
                true,
                false,
                PlayerAnimation.Index_5_HoldItem,
                PlayerAnimation.None,
                false,
                false,
                false,
                string.Empty);

            ItemInstance_Recipe recipe = new ItemInstance_Recipe(CraftingCategory.Resources, true, true, string.Empty, 0);
            recipe.NewCost = BuildSimpleCost(thatch, 1, copperIngot, 1);
            item.settings_recipe = recipe;

            return item;
        }

        private static Item_Base BuildBatteryBankItem(List<Item_Base> allItems, Item_Base plastic, Item_Base copperIngot)
        {
            Item_Base item = ScriptableObject.CreateInstance<Item_Base>();
            item.name = PluginInfo.ItemNameBatteryBank;
            item.Initialize(PluginInfo.ItemIndexBatteryBank, PluginInfo.ItemNameBatteryBank, 1);

            InitDefaultEmptySettings(item);

            Sprite icon = ProceduralAssetFactory.CreateBatteryBankIcon();
            item.settings_Inventory = new ItemInstance_Inventory(icon, "IR/Item/BatteryBank", 5);
            item.settings_Inventory.DisplayName = "工业储电模块";
            item.settings_Inventory.Description = "容量 3600Wh 的电网储能电池组。发电盈余时自动蓄电、发电不足时自动放电补足；储存电量会随时间少量自放电。紧邻甲板电缆自动并网，按 E 切换工作模式。";

            Item_Base templateItem;
            Block template = FindCleanPlaceableTemplate(allItems, out templateItem);
            if (templateItem != null)
            {
                RegisterPlacementTemplate(item.UniqueIndex, templateItem);
            }
            Block customPrefab = CreateBatteryBankPrefab(template, item);

            item.settings_buildable = new ItemInstance_Buildable(customPrefab, true, true, false);
            item.settings_usable = new ItemInstance_Usable(
                "LMB",
                0.2f,
                0,
                true,
                false,
                PlayerAnimation.Index_1_Point,
                PlayerAnimation.None,
                false,
                false,
                false,
                string.Empty);

            ItemInstance_Recipe recipe = new ItemInstance_Recipe(CraftingCategory.Resources, true, true, string.Empty, 0);
            recipe.NewCost = BuildSimpleCost(plastic, 4, copperIngot, 4);
            item.settings_recipe = recipe;

            return item;
        }

        private static Block CreateBatteryBankPrefab(Block template, Item_Base item)
        {
            GameObject rootObj;
            Block block;

            if (template != null)
            {
                rootObj = UnityEngine.Object.Instantiate(template.gameObject, _prefabVault.transform);
                rootObj.name = "IR_Prefab_BatteryBank";
                block = rootObj.GetComponent<Block>();
                StripTemplateVisuals(rootObj);
            }
            else
            {
                rootObj = new GameObject("IR_Prefab_BatteryBank");
                rootObj.transform.SetParent(_prefabVault.transform, false);
                rootObj.AddComponent<OccupyingComponent>();
                block = rootObj.AddComponent<Block>();
            }

            block.buildableItem = item;
            block.itemToReturnOnDestroy = item;
            block.networkType = NetworkType.None;
            block.networkedBehaviour = null;
            block.networkedIDBehaviour = null;
            block.canBeRemoved = true;
            block.isRotateable = true;
            block.canRotateFreely = false;
            block.rotateAmount = 90f;
            block.dpsType = DPS.Floor;

            int overlapLayer;
            StripTemplateColliders(rootObj, block, out overlapLayer);
            EnsureFallbackStability(rootObj, block, rootObj.transform);
            block.colliderPrefab = null;

            GameObject visualRoot = new GameObject("VisualRoot");
            visualRoot.transform.SetParent(rootObj.transform, false);
            visualRoot.transform.localPosition = Vector3.zero;

            Material baseMat = ProceduralAssetFactory.CreateSolidMaterial("IR_Bank_Base", new Color(0.18f, 0.21f, 0.25f, 1f), 0.60f, 0.45f, Color.black);
            Material casingMat = ProceduralAssetFactory.CreateSolidMaterial("IR_Bank_Casing", new Color(0.24f, 0.30f, 0.36f, 1f), 0.45f, 0.50f, Color.black);
            Material cellMat = ProceduralAssetFactory.CreateSolidMaterial("IR_Bank_Cell", new Color(0.14f, 0.17f, 0.21f, 1f), 0.35f, 0.45f, Color.black);
            Material redTermMat = ProceduralAssetFactory.CreateSolidMaterial("IR_Bank_RedTerm", new Color(0.86f, 0.18f, 0.16f, 1f), 0.65f, 0.60f, Color.black);
            Material blueTermMat = ProceduralAssetFactory.CreateSolidMaterial("IR_Bank_BlueTerm", new Color(0.18f, 0.46f, 0.90f, 1f), 0.65f, 0.60f, Color.black);
            Material barOffMat = ProceduralAssetFactory.CreateSolidMaterial("IR_Bank_BarOff", new Color(0.16f, 0.18f, 0.22f, 1f), 0.15f, 0.70f, Color.black);
            Material ledMat = ProceduralAssetFactory.CreateSolidMaterial("IR_Bank_Led", new Color(0.55f, 0.14f, 0.14f, 1f), 0.10f, 0.85f, new Color(0.25f, 0.05f, 0.05f, 1f));

            // 1. 底座托盘
            CreateVisualPart("BasePlate", PrimitiveType.Cube, visualRoot.transform,
                new Vector3(0f, 0.05f, 0f), new Vector3(0.92f, 0.10f, 0.78f), Quaternion.identity, baseMat);

            // 2. 工业蓄电池主箱体
            CreateVisualPart("MainCasing", PrimitiveType.Cube, visualRoot.transform,
                new Vector3(0f, 0.36f, 0f), new Vector3(0.80f, 0.54f, 0.66f), Quaternion.identity, casingMat);

            // 3. 顶部双电芯模组凸起 + 红/蓝接线端子柱
            CreateVisualPart("CellModuleLeft", PrimitiveType.Cube, visualRoot.transform,
                new Vector3(-0.18f, 0.66f, -0.04f), new Vector3(0.28f, 0.08f, 0.46f), Quaternion.identity, cellMat);
            CreateVisualPart("CellModuleRight", PrimitiveType.Cube, visualRoot.transform,
                new Vector3(0.18f, 0.66f, -0.04f), new Vector3(0.28f, 0.08f, 0.46f), Quaternion.identity, cellMat);

            CreateVisualPart("TerminalPos", PrimitiveType.Cylinder, visualRoot.transform,
                new Vector3(-0.14f, 0.72f, 0.22f), new Vector3(0.065f, 0.045f, 0.065f), Quaternion.identity, redTermMat);
            CreateVisualPart("TerminalNeg", PrimitiveType.Cylinder, visualRoot.transform,
                new Vector3(0.14f, 0.72f, 0.22f), new Vector3(0.065f, 0.045f, 0.065f), Quaternion.identity, blueTermMat);

            // 4. 正面 5 段式实时电量灯条
            Renderer[] chargeBarRenderers = new Renderer[5];
            for (int i = 0; i < 5; i++)
            {
                float y = 0.18f + i * 0.085f;
                GameObject barObj = CreateVisualPart("ChargeBar_" + i, PrimitiveType.Cube, visualRoot.transform,
                    new Vector3(0f, y, 0.34f), new Vector3(0.42f, 0.052f, 0.024f), Quaternion.identity, barOffMat);
                chargeBarRenderers[i] = barObj.GetComponent<Renderer>();
            }

            // 5. 顶部工作状态指示灯
            GameObject ledObj = CreateVisualPart("StatusIndicator", PrimitiveType.Sphere, visualRoot.transform,
                new Vector3(0f, 0.72f, 0.22f), new Vector3(0.09f, 0.09f, 0.09f), Quaternion.identity, ledMat);

            // 6. 与箱体严格贴合的物理碰撞体、重叠盒和交互触发器
            GameObject bodyColObj = new GameObject("BatteryBankBodyCollider");
            bodyColObj.transform.SetParent(rootObj.transform, false);
            bodyColObj.transform.localPosition = Vector3.zero;
            int blockLayer = LayerMask.NameToLayer("Block");
            if (blockLayer >= 0)
            {
                bodyColObj.layer = blockLayer;
            }
            BoxCollider mainCollider = bodyColObj.AddComponent<BoxCollider>();
            mainCollider.center = new Vector3(0f, 0.38f, 0f);
            mainCollider.size = new Vector3(0.92f, 0.76f, 0.78f);

            GameObject overlapObj = new GameObject("BatteryBankOverlapBox");
            overlapObj.transform.SetParent(rootObj.transform, false);
            overlapObj.transform.localPosition = Vector3.zero;
            overlapObj.layer = overlapLayer;
            BoxCollider overlapCol = overlapObj.AddComponent<BoxCollider>();
            overlapCol.isTrigger = true;
            overlapCol.center = new Vector3(0f, 0.38f, 0f);
            overlapCol.size = new Vector3(0.92f, 0.76f, 0.78f);
            overlapObj.AddComponent<AdvancedCollision>();

            BatteryBankNode bankNode = rootObj.AddComponent<BatteryBankNode>();
            bankNode.indicatorRenderer = ledObj.GetComponent<Renderer>();
            bankNode.chargeBarRenderers = chargeBarRenderers;

            RaycastInteractable raycast = rootObj.GetComponent<RaycastInteractable>();
            if (raycast == null)
            {
                raycast = rootObj.AddComponent<RaycastInteractable>();
            }
            raycast.InitRaycastables();

            GameObject interactObj = new GameObject("BatteryBankInteractTrigger");
            interactObj.transform.SetParent(rootObj.transform, false);
            interactObj.transform.localPosition = Vector3.zero;
            int interactLayer = LayerMask.NameToLayer("RaycastInteractable");
            if (interactLayer >= 0)
            {
                interactObj.layer = interactLayer;
            }
            BoxCollider interactCol = interactObj.AddComponent<BoxCollider>();
            interactCol.isTrigger = true;
            interactCol.center = new Vector3(0f, 0.40f, 0f);
            interactCol.size = new Vector3(0.98f, 0.82f, 0.84f);
            RaycastInteractable_Redirect redirect = interactObj.AddComponent<RaycastInteractable_Redirect>();
            redirect.SetRaycastInteractableTarget(raycast);
            bankNode.interactTriggerObject = interactObj;

            block.onoffColliders = new Collider[] { mainCollider, interactCol };
            block.blockColliders = new BoxCollider[] { mainCollider };

            OccupyingComponent occ = rootObj.GetComponent<OccupyingComponent>();
            if (occ != null)
            {
                occ.FindRenderers();
            }

            if (IndustrialRaftPlugin.Log != null)
            {
                IndustrialRaftPlugin.Log.LogInfo(string.Format(
                    "[IndustrialRaft] Built BatteryBank prefab (template={0}, dpsType={1})",
                    template != null ? template.name : "none",
                    block.dpsType));
            }

            return block;
        }

        private static Item_Base BuildIndustrialLampItem(
            List<Item_Base> allItems,
            Item_Base plank,
            Item_Base plastic,
            Item_Base copperIngot,
            Item_Base glass)
        {
            Item_Base item = ScriptableObject.CreateInstance<Item_Base>();
            item.name = PluginInfo.ItemNameIndustrialLamp;
            item.Initialize(PluginInfo.ItemIndexIndustrialLamp, PluginInfo.ItemNameIndustrialLamp, 1);

            InitDefaultEmptySettings(item);

            Sprite icon = ProceduralAssetFactory.CreateIndustrialLampIcon();
            item.settings_Inventory = new ItemInstance_Inventory(icon, "IR/Item/IndustrialLamp", 10);
            item.settings_Inventory.DisplayName = "航海工业电灯";
            item.settings_Inventory.Description = "废土航海风鹅颈搪瓷铁笼立灯（额定 15W）。紧邻甲板电缆自动并网，也可使用电缆连接头接入底座红/蓝接线柱；按 E 开关照明。";

            Item_Base templateItem;
            Block template = FindCleanPlaceableTemplate(allItems, out templateItem);
            if (templateItem != null)
            {
                RegisterPlacementTemplate(item.UniqueIndex, templateItem);
            }
            Block customPrefab = CreateIndustrialLampPrefab(template, item);

            item.settings_buildable = new ItemInstance_Buildable(customPrefab, true, true, false);
            item.settings_usable = new ItemInstance_Usable(
                "LMB",
                0.2f,
                0,
                true,
                false,
                PlayerAnimation.Index_1_Point,
                PlayerAnimation.None,
                false,
                false,
                false,
                string.Empty);

            List<CostMultiple> costs = new List<CostMultiple>();
            if (plank != null) costs.Add(new CostMultiple(new Item_Base[] { plank }, 2));
            if (plastic != null) costs.Add(new CostMultiple(new Item_Base[] { plastic }, 1));
            if (copperIngot != null) costs.Add(new CostMultiple(new Item_Base[] { copperIngot }, 1));
            if (glass != null) costs.Add(new CostMultiple(new Item_Base[] { glass }, 1));

            ItemInstance_Recipe recipe = new ItemInstance_Recipe(CraftingCategory.Resources, true, true, string.Empty, 0);
            recipe.NewCost = costs.ToArray();
            item.settings_recipe = recipe;

            return item;
        }

        private static Block CreateIndustrialLampPrefab(Block template, Item_Base item)
        {
            GameObject rootObj;
            Block block;

            if (template != null)
            {
                rootObj = UnityEngine.Object.Instantiate(template.gameObject, _prefabVault.transform);
                rootObj.name = "IR_Prefab_IndustrialLamp";
                block = rootObj.GetComponent<Block>();
                StripTemplateVisuals(rootObj);
            }
            else
            {
                rootObj = new GameObject("IR_Prefab_IndustrialLamp");
                rootObj.transform.SetParent(_prefabVault.transform, false);
                rootObj.AddComponent<OccupyingComponent>();
                block = rootObj.AddComponent<Block>();
            }

            block.buildableItem = item;
            block.itemToReturnOnDestroy = item;
            block.networkType = NetworkType.None;
            block.networkedBehaviour = null;
            block.networkedIDBehaviour = null;
            block.canBeRemoved = true;
            block.isRotateable = true;
            block.canRotateFreely = false;
            block.rotateAmount = 90f;
            block.dpsType = DPS.Floor;

            int overlapLayer;
            StripTemplateColliders(rootObj, block, out overlapLayer);
            EnsureFallbackStability(rootObj, block, rootObj.transform);
            block.colliderPrefab = null;

            // Blender OBJ 导出 forward_axis='-Z'，绕 Y 旋转 180° 使灯具正面、鹅颈与接线柱朝向 +Z
            GameObject visualRoot = new GameObject("VisualRoot");
            visualRoot.transform.SetParent(rootObj.transform, false);
            visualRoot.transform.localPosition = Vector3.zero;
            visualRoot.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);

            Dictionary<string, Material> matMap = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);
            Material matWood = ProceduralAssetFactory.CreateSolidMaterial("IR_Lamp_WoodBase", new Color(0.42f, 0.27f, 0.16f, 1f), 0.05f, 0.22f, Color.black);
            Material matIron = ProceduralAssetFactory.CreateSolidMaterial("IR_Lamp_CastIron", new Color(0.20f, 0.22f, 0.25f, 1f), 0.72f, 0.48f, Color.black);
            Material matBrass = ProceduralAssetFactory.CreateSolidMaterial("IR_Lamp_Brass", new Color(0.76f, 0.56f, 0.24f, 1f), 0.82f, 0.65f, Color.black);
            Material matEnamelOut = ProceduralAssetFactory.CreateSolidMaterial("IR_Lamp_EnamelOuter", new Color(0.16f, 0.44f, 0.48f, 1f), 0.30f, 0.70f, Color.black);
            Material matEnamelIn = ProceduralAssetFactory.CreateSolidMaterial("IR_Lamp_EnamelInner", new Color(0.93f, 0.89f, 0.78f, 1f), 0.05f, 0.75f, Color.black);
            Material matCage = ProceduralAssetFactory.CreateSolidMaterial("IR_Lamp_SteelCage", new Color(0.30f, 0.32f, 0.34f, 1f), 0.80f, 0.58f, Color.black);
            Material matGlass = ProceduralAssetFactory.CreateTransparentMaterial("IR_Lamp_GlassBulb", new Color(0.75f, 0.80f, 0.82f, 0.32f), 0.88f, Color.black);
            Material matFilament = ProceduralAssetFactory.CreateSolidMaterial("IR_Lamp_Filament", new Color(0.28f, 0.24f, 0.20f, 1f), 0.20f, 0.60f, Color.black);
            Material matLed = ProceduralAssetFactory.CreateSolidMaterial("IR_Lamp_IndicatorLed", new Color(0.55f, 0.14f, 0.14f, 1f), 0.10f, 0.85f, new Color(0.16f, 0.04f, 0.04f, 1f));
            Material matRed = ProceduralAssetFactory.CreateSolidMaterial("IR_Lamp_RedTerminal", new Color(0.86f, 0.18f, 0.15f, 1f), 0.40f, 0.60f, Color.black);
            Material matBlue = ProceduralAssetFactory.CreateSolidMaterial("IR_Lamp_BlueTerminal", new Color(0.16f, 0.44f, 0.88f, 1f), 0.40f, 0.60f, Color.black);

            matMap["Mat_WoodBase"] = matWood;
            matMap["Mat_CastIron"] = matIron;
            matMap["Mat_Brass"] = matBrass;
            matMap["Mat_EnamelOuter"] = matEnamelOut;
            matMap["Mat_EnamelInner"] = matEnamelIn;
            matMap["Mat_SteelCage"] = matCage;
            matMap["Mat_GlassBulb"] = matGlass;
            matMap["Mat_Filament"] = matFilament;
            matMap["Mat_IndicatorLed"] = matLed;
            matMap["Mat_RedTerminal"] = matRed;
            matMap["Mat_BlueTerminal"] = matBlue;

            Dictionary<string, Renderer> parts = ObjMeshLoader.InstantiateParts(
                "IndustrialRaft.Assets.industrial_lamp.obj",
                visualRoot.transform,
                matMap,
                matIron);

            // 暖金色爱迪生点光源（位于旋转后的灯泡中心 (0, 1.165, 0.205)）
            GameObject lightObj = new GameObject("LampPointLight");
            lightObj.transform.SetParent(rootObj.transform, false);
            lightObj.transform.localPosition = new Vector3(0f, 1.165f, 0.205f);
            Light pointLight = lightObj.AddComponent<Light>();
            pointLight.type = LightType.Point;
            pointLight.color = new Color(1.0f, 0.82f, 0.48f, 1f);
            pointLight.range = 14f;
            pointLight.intensity = 0f;
            pointLight.shadows = LightShadows.Soft;
            pointLight.enabled = false;
            lightObj.SetActive(false);

            // 分段低干涉物理碰撞体（木底座 + 立柱），避免无形空气墙
            GameObject bodyColObj = new GameObject("LampBodyCollider");
            bodyColObj.transform.SetParent(rootObj.transform, false);
            bodyColObj.transform.localPosition = Vector3.zero;
            int blockLayer = LayerMask.NameToLayer("Block");
            if (blockLayer >= 0)
            {
                bodyColObj.layer = blockLayer;
            }
            BoxCollider baseCol = bodyColObj.AddComponent<BoxCollider>();
            baseCol.center = new Vector3(0f, 0.045f, 0f);
            baseCol.size = new Vector3(0.45f, 0.09f, 0.45f);

            BoxCollider poleCol = bodyColObj.AddComponent<BoxCollider>();
            poleCol.center = new Vector3(0f, 0.82f, -0.075f);
            poleCol.size = new Vector3(0.11f, 1.50f, 0.11f);

            GameObject overlapObj = new GameObject("LampOverlapBox");
            overlapObj.transform.SetParent(rootObj.transform, false);
            overlapObj.transform.localPosition = Vector3.zero;
            overlapObj.layer = overlapLayer;
            BoxCollider overlapCol = overlapObj.AddComponent<BoxCollider>();
            overlapCol.isTrigger = true;
            overlapCol.center = new Vector3(0f, 0.28f, 0f);
            overlapCol.size = new Vector3(0.42f, 0.56f, 0.42f);
            overlapObj.AddComponent<AdvancedCollision>();

            IndustrialLampNode lampNode = rootObj.AddComponent<IndustrialLampNode>();
            lampNode.pointLight = pointLight;
            Renderer tmpRend;
            if (parts.TryGetValue("Lamp_GlassBulb", out tmpRend)) lampNode.bulbRenderer = tmpRend;
            if (parts.TryGetValue("Lamp_Filament", out tmpRend)) lampNode.filamentRenderer = tmpRend;
            if (parts.TryGetValue("Lamp_EnamelShadeInner", out tmpRend)) lampNode.shadeInnerRenderer = tmpRend;
            if (parts.TryGetValue("Lamp_IndicatorLed", out tmpRend)) lampNode.indicatorRenderer = tmpRend;

            RaycastInteractable raycast = rootObj.GetComponent<RaycastInteractable>();
            if (raycast == null)
            {
                raycast = rootObj.AddComponent<RaycastInteractable>();
            }
            raycast.InitRaycastables();

            GameObject interactObj = new GameObject("LampInteractTrigger");
            interactObj.transform.SetParent(rootObj.transform, false);
            interactObj.transform.localPosition = Vector3.zero;
            int interactLayer = LayerMask.NameToLayer("RaycastInteractable");
            if (interactLayer >= 0)
            {
                interactObj.layer = interactLayer;
            }
            BoxCollider interactCol = interactObj.AddComponent<BoxCollider>();
            interactCol.isTrigger = true;
            interactCol.center = new Vector3(0f, 0.76f, 0.06f);
            interactCol.size = new Vector3(0.48f, 1.52f, 0.56f);
            RaycastInteractable_Redirect redirect = interactObj.AddComponent<RaycastInteractable_Redirect>();
            redirect.SetRaycastInteractableTarget(raycast);
            lampNode.interactTriggerObject = interactObj;

            block.onoffColliders = new Collider[] { baseCol, poleCol, interactCol };
            block.blockColliders = new BoxCollider[] { baseCol, poleCol };

            OccupyingComponent occ = rootObj.GetComponent<OccupyingComponent>();
            if (occ != null)
            {
                occ.FindRenderers();
            }

            if (IndustrialRaftPlugin.Log != null)
            {
                IndustrialRaftPlugin.Log.LogInfo(string.Format(
                    "[IndustrialRaft] Built IndustrialLamp prefab (template={0}, dpsType={1}, meshParts={2})",
                    template != null ? template.name : "none",
                    block.dpsType,
                    parts.Count));
            }

            return block;
        }

        private static Item_Base BuildToolChargingStationItem(
            List<Item_Base> allItems,
            Item_Base plank,
            Item_Base plastic,
            Item_Base copperIngot)
        {
            Item_Base item = ScriptableObject.CreateInstance<Item_Base>();
            item.name = PluginInfo.ItemNameToolChargingStation;
            item.Initialize(PluginInfo.ItemIndexToolChargingStation, PluginInfo.ItemNameToolChargingStation, 1);

            InitDefaultEmptySettings(item);

            Sprite icon = ProceduralAssetFactory.CreateToolChargingStationIcon();
            item.settings_Inventory = new ItemInstance_Inventory(icon, "IR/Item/ToolChargingStation", 5);
            item.settings_Inventory.DisplayName = "工具充电站";
            item.settings_Inventory.Description = "电动工具专用磁感应充电台（充电功率 60W，充满自动 0W 待机）。紧邻甲板电缆自动并网，也可使用电缆连接头接入正面红/蓝接线柱；手持电动工具按 E 放入或取回。";

            Item_Base templateItem;
            Block template = FindCleanPlaceableTemplate(allItems, out templateItem);
            if (templateItem != null)
            {
                RegisterPlacementTemplate(item.UniqueIndex, templateItem);
            }
            Block customPrefab = CreateToolChargingStationPrefab(template, item);

            item.settings_buildable = new ItemInstance_Buildable(customPrefab, true, true, false);
            item.settings_usable = new ItemInstance_Usable(
                "LMB",
                0.2f,
                0,
                true,
                false,
                PlayerAnimation.Index_1_Point,
                PlayerAnimation.None,
                false,
                false,
                false,
                string.Empty);

            Item_Base metalIngot = FindVanillaItem(allItems, "MetalIngot");
            Item_Base circuitBoard = FindVanillaItem(allItems, "CircuitBoard");
            List<CostMultiple> costs = new List<CostMultiple>();
            if (metalIngot != null) costs.Add(new CostMultiple(new Item_Base[] { metalIngot }, 2));
            else if (plank != null) costs.Add(new CostMultiple(new Item_Base[] { plank }, 4));
            if (plastic != null) costs.Add(new CostMultiple(new Item_Base[] { plastic }, 4));
            if (copperIngot != null) costs.Add(new CostMultiple(new Item_Base[] { copperIngot }, 2));
            if (circuitBoard != null) costs.Add(new CostMultiple(new Item_Base[] { circuitBoard }, 1));

            ItemInstance_Recipe recipe = new ItemInstance_Recipe(CraftingCategory.Resources, true, true, string.Empty, 0);
            recipe.NewCost = costs.ToArray();
            item.settings_recipe = recipe;

            return item;
        }

        private static Block CreateToolChargingStationPrefab(Block template, Item_Base item)
        {
            GameObject rootObj;
            Block block;

            if (template != null)
            {
                rootObj = UnityEngine.Object.Instantiate(template.gameObject, _prefabVault.transform);
                rootObj.name = "IR_Prefab_ToolChargingStation";
                block = rootObj.GetComponent<Block>();
                StripTemplateVisuals(rootObj);
            }
            else
            {
                rootObj = new GameObject("IR_Prefab_ToolChargingStation");
                rootObj.transform.SetParent(_prefabVault.transform, false);
                rootObj.AddComponent<OccupyingComponent>();
                block = rootObj.AddComponent<Block>();
            }

            block.buildableItem = item;
            block.itemToReturnOnDestroy = item;
            block.networkType = NetworkType.None;
            block.networkedBehaviour = null;
            block.networkedIDBehaviour = null;
            block.canBeRemoved = true;
            block.isRotateable = true;
            block.canRotateFreely = false;
            block.rotateAmount = 90f;
            block.dpsType = DPS.Floor;

            int overlapLayer;
            StripTemplateColliders(rootObj, block, out overlapLayer);
            EnsureFallbackStability(rootObj, block, rootObj.transform);
            block.colliderPrefab = null;

            GameObject visualRoot = new GameObject("VisualRoot");
            visualRoot.transform.SetParent(rootObj.transform, false);
            visualRoot.transform.localPosition = Vector3.zero;
            visualRoot.transform.localRotation = Quaternion.identity;

            Dictionary<string, Material> matMap = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);
            Material matIron = ProceduralAssetFactory.CreateSolidMaterial("IR_Station_CastIron", new Color(0.20f, 0.22f, 0.25f, 1f), 0.72f, 0.48f, Color.black);
            Material matTeal = ProceduralAssetFactory.CreateSolidMaterial("IR_Station_Teal", new Color(0.11f, 0.42f, 0.48f, 1f), 0.30f, 0.56f, Color.black);
            Material matWood = ProceduralAssetFactory.CreateSolidMaterial("IR_Station_Wood", new Color(0.42f, 0.27f, 0.16f, 1f), 0.05f, 0.22f, Color.black);
            Material matDark = ProceduralAssetFactory.CreateSolidMaterial("IR_Station_Dark", new Color(0.14f, 0.16f, 0.19f, 1f), 0.65f, 0.48f, Color.black);
            Material matCopper = ProceduralAssetFactory.CreateSolidMaterial("IR_Station_Copper", new Color(0.82f, 0.45f, 0.20f, 1f), 0.88f, 0.74f, Color.black);
            Material matBrass = ProceduralAssetFactory.CreateSolidMaterial("IR_Station_Brass", new Color(0.78f, 0.60f, 0.24f, 1f), 0.85f, 0.68f, Color.black);
            Material matPad = ProceduralAssetFactory.CreateSolidMaterial("IR_Station_Pad", new Color(0.12f, 0.44f, 0.52f, 1f), 0.10f, 0.75f, Color.black);
            Material matLed = ProceduralAssetFactory.CreateSolidMaterial("IR_Station_Led", new Color(0.45f, 0.14f, 0.14f, 1f), 0.05f, 0.85f, Color.black);
            Material matBar = ProceduralAssetFactory.CreateSolidMaterial("IR_Station_Bar", new Color(0.14f, 0.16f, 0.20f, 1f), 0.05f, 0.80f, Color.black);
            Material matRed = ProceduralAssetFactory.CreateSolidMaterial("IR_Station_Red", new Color(0.86f, 0.18f, 0.15f, 1f), 0.40f, 0.60f, Color.black);
            Material matBlue = ProceduralAssetFactory.CreateSolidMaterial("IR_Station_Blue", new Color(0.16f, 0.44f, 0.88f, 1f), 0.40f, 0.60f, Color.black);

            matMap["Mat_CastIron"] = matIron;
            matMap["Mat_HousingTeal"] = matTeal;
            matMap["Mat_WoodBase"] = matWood;
            matMap["Mat_DarkMetal"] = matDark;
            matMap["Mat_Copper"] = matCopper;
            matMap["Mat_Brass"] = matBrass;
            matMap["Mat_ChargePad"] = matPad;
            matMap["Mat_StatusLed"] = matLed;
            matMap["Mat_ChargeBar"] = matBar;
            matMap["Mat_RedTerminal"] = matRed;
            matMap["Mat_BlueTerminal"] = matBlue;

            Dictionary<string, Renderer> parts = ObjMeshLoader.InstantiateParts(
                "IndustrialRaft.Assets.charging_station.obj",
                visualRoot.transform,
                matMap,
                matIron);

            // 充电槽工具展示挂点（位于感应台面正上方）
            GameObject mountObj = new GameObject("DockedToolMount");
            mountObj.transform.SetParent(rootObj.transform, false);
            mountObj.transform.localPosition = new Vector3(0f, 0.86f, 0.05f);

            // 充电时的青色感应柔光
            GameObject lightObj = new GameObject("ChargingPointLight");
            lightObj.transform.SetParent(rootObj.transform, false);
            lightObj.transform.localPosition = new Vector3(0f, 0.98f, 0.05f);
            Light chargeLight = lightObj.AddComponent<Light>();
            chargeLight.type = LightType.Point;
            chargeLight.color = new Color(0.16f, 0.92f, 1.00f, 1f);
            chargeLight.range = 4.5f;
            chargeLight.intensity = 0f;
            chargeLight.shadows = LightShadows.None;
            chargeLight.enabled = false;
            lightObj.SetActive(false);

            GameObject bodyColObj = new GameObject("StationBodyCollider");
            bodyColObj.transform.SetParent(rootObj.transform, false);
            bodyColObj.transform.localPosition = Vector3.zero;
            int blockLayer = LayerMask.NameToLayer("Block");
            if (blockLayer >= 0)
            {
                bodyColObj.layer = blockLayer;
            }
            BoxCollider mainCollider = bodyColObj.AddComponent<BoxCollider>();
            mainCollider.center = new Vector3(0f, 0.54f, 0f);
            mainCollider.size = new Vector3(0.78f, 1.08f, 0.60f);

            GameObject overlapObj = new GameObject("StationOverlapBox");
            overlapObj.transform.SetParent(rootObj.transform, false);
            overlapObj.transform.localPosition = Vector3.zero;
            overlapObj.layer = overlapLayer;
            BoxCollider overlapCol = overlapObj.AddComponent<BoxCollider>();
            overlapCol.isTrigger = true;
            overlapCol.center = new Vector3(0f, 0.45f, 0f);
            overlapCol.size = new Vector3(0.74f, 0.90f, 0.56f);
            overlapObj.AddComponent<AdvancedCollision>();

            ToolChargingStationNode stationNode = rootObj.AddComponent<ToolChargingStationNode>();
            stationNode.dockedToolMount = mountObj.transform;
            stationNode.chargingLight = chargeLight;

            Renderer tmpRend;
            if (parts.TryGetValue("Station_StatusLed", out tmpRend)) stationNode.statusLedRenderer = tmpRend;
            if (parts.TryGetValue("Station_ChargePad", out tmpRend)) stationNode.chargePadRenderer = tmpRend;
            Renderer[] bars = new Renderer[5];
            for (int i = 0; i < 5; i++)
            {
                if (parts.TryGetValue("Station_Bar_" + i, out tmpRend))
                {
                    bars[i] = tmpRend;
                }
            }
            stationNode.chargeBarRenderers = bars;

            RaycastInteractable raycast = rootObj.GetComponent<RaycastInteractable>();
            if (raycast == null)
            {
                raycast = rootObj.AddComponent<RaycastInteractable>();
            }
            raycast.InitRaycastables();

            GameObject interactObj = new GameObject("StationInteractTrigger");
            interactObj.transform.SetParent(rootObj.transform, false);
            interactObj.transform.localPosition = Vector3.zero;
            int interactLayer = LayerMask.NameToLayer("RaycastInteractable");
            if (interactLayer >= 0)
            {
                interactObj.layer = interactLayer;
            }
            BoxCollider interactCol = interactObj.AddComponent<BoxCollider>();
            interactCol.isTrigger = true;
            interactCol.center = new Vector3(0f, 0.58f, 0.04f);
            interactCol.size = new Vector3(0.86f, 1.18f, 0.72f);
            RaycastInteractable_Redirect redirect = interactObj.AddComponent<RaycastInteractable_Redirect>();
            redirect.SetRaycastInteractableTarget(raycast);
            stationNode.interactTriggerObject = interactObj;

            block.onoffColliders = new Collider[] { mainCollider, interactCol };
            block.blockColliders = new BoxCollider[] { mainCollider };

            OccupyingComponent occ = rootObj.GetComponent<OccupyingComponent>();
            if (occ != null)
            {
                occ.FindRenderers();
            }

            if (IndustrialRaftPlugin.Log != null)
            {
                IndustrialRaftPlugin.Log.LogInfo(string.Format(
                    "[IndustrialRaft] Built ToolChargingStation prefab (template={0}, dpsType={1}, meshParts={2})",
                    template != null ? template.name : "none",
                    block.dpsType,
                    parts.Count));
            }

            return block;
        }

        private static Item_Base BuildOreDustItem(
            int uniqueIndex,
            string uniqueName,
            string localizationKey,
            string displayName,
            string description,
            Sprite icon)
        {
            Item_Base item = ScriptableObject.CreateInstance<Item_Base>();
            item.name = uniqueName;
            item.Initialize(uniqueIndex, uniqueName, 1);

            InitDefaultEmptySettings(item);

            item.settings_Inventory = new ItemInstance_Inventory(icon, localizationKey, 20);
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

        private static Item_Base BuildOreCrusherItem(
            List<Item_Base> allItems,
            Item_Base plank,
            Item_Base copperIngot)
        {
            Item_Base item = ScriptableObject.CreateInstance<Item_Base>();
            item.name = PluginInfo.ItemNameOreCrusher;
            item.Initialize(PluginInfo.ItemIndexOreCrusher, PluginInfo.ItemNameOreCrusher, 1);

            InitDefaultEmptySettings(item);

            Sprite icon = ProceduralAssetFactory.CreateOreCrusherIcon();
            item.settings_Inventory = new ItemInstance_Inventory(icon, "IR/Item/OreCrusher", 5);
            item.settings_Inventory.DisplayName = "工业粉碎机";
            item.settings_Inventory.Description = "3×2 重型颚式工业矿石粉碎机（工作负载 80W，空闲 0W 待机）。可将金属/铜/钛原矿粉碎为双倍矿粉（25% 伴生沙子），也可将石头粉碎为沙子或从废料回收金属矿粉。对准右侧进料槽或破碎主机按 E 投料（Shift+E 批量），对准左侧出料滚筒台按 E 领取产物。";

            Item_Base templateItem;
            Block template = FindCleanPlaceableTemplate(allItems, out templateItem);
            if (templateItem != null)
            {
                RegisterPlacementTemplate(item.UniqueIndex, templateItem);
            }
            Block customPrefab = CreateOreCrusherPrefab(template, item, allItems);

            item.settings_buildable = new ItemInstance_Buildable(customPrefab, true, true, false);
            item.settings_usable = new ItemInstance_Usable(
                "LMB",
                0.2f,
                0,
                true,
                false,
                PlayerAnimation.Index_1_Point,
                PlayerAnimation.None,
                false,
                false,
                false,
                string.Empty);

            Item_Base metalIngot = FindVanillaItem(allItems, "MetalIngot");
            Item_Base bolt = FindVanillaItem(allItems, "Bolt");
            Item_Base scrap = FindVanillaItem(allItems, "Scrap");
            List<CostMultiple> costs = new List<CostMultiple>();
            if (metalIngot != null) costs.Add(new CostMultiple(new Item_Base[] { metalIngot }, 4));
            else if (plank != null) costs.Add(new CostMultiple(new Item_Base[] { plank }, 6));
            if (copperIngot != null) costs.Add(new CostMultiple(new Item_Base[] { copperIngot }, 2));
            if (bolt != null) costs.Add(new CostMultiple(new Item_Base[] { bolt }, 4));
            if (scrap != null) costs.Add(new CostMultiple(new Item_Base[] { scrap }, 6));

            ItemInstance_Recipe recipe = new ItemInstance_Recipe(CraftingCategory.Resources, true, true, string.Empty, 0);
            recipe.NewCost = costs.ToArray();
            item.settings_recipe = recipe;

            return item;
        }

        private static Block CreateOreCrusherPrefab(Block template, Item_Base item, List<Item_Base> allItems)
        {
            GameObject rootObj;
            Block block;

            if (template != null)
            {
                rootObj = UnityEngine.Object.Instantiate(template.gameObject, _prefabVault.transform);
                rootObj.name = "IR_Prefab_OreCrusher";
                block = rootObj.GetComponent<Block>();
                StripTemplateVisuals(rootObj);
            }
            else
            {
                rootObj = new GameObject("IR_Prefab_OreCrusher");
                rootObj.transform.SetParent(_prefabVault.transform, false);
                rootObj.AddComponent<OccupyingComponent>();
                block = rootObj.AddComponent<Block>();
            }

            block.buildableItem = item;
            block.itemToReturnOnDestroy = item;
            block.networkType = NetworkType.None;
            block.networkedBehaviour = null;
            block.networkedIDBehaviour = null;
            block.canBeRemoved = true;
            block.isRotateable = true;
            block.canRotateFreely = false;
            block.perpendicularAxis = Axis.Y;
            block.forceRotationToQuadDirection = false;
            block.rotateAmount = 90f;
            block.snapRotateAmount = 90f;
            block.dpsType = DPS.Floor;

            int overlapLayer;
            StripTemplateColliders(rootObj, block, out overlapLayer);
            EnsureFallbackStability(rootObj, block, rootObj.transform);
            block.colliderPrefab = null;

            GameObject visualRoot = new GameObject("VisualRoot");
            visualRoot.transform.SetParent(rootObj.transform, false);
            visualRoot.transform.localPosition = Vector3.zero;
            visualRoot.transform.localRotation = Quaternion.identity;

            Dictionary<string, Material> matMap = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);
            Material matIron = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_Crusher_CastIron", new Color(0.20f, 0.22f, 0.25f, 1f), 0.68f, 0.42f,
                ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.60f, 113, 0.90f);
            Material matSteel = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_Crusher_Steel", new Color(0.40f, 0.43f, 0.47f, 1f), 0.72f, 0.48f,
                ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.56f, 223, 1.00f);
            Material matHull = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_Crusher_Hull", new Color(0.24f, 0.34f, 0.38f, 1f), 0.48f, 0.46f,
                ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.58f, 331, 1.05f);
            Material matManganese = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_Crusher_Manganese", new Color(0.66f, 0.69f, 0.74f, 1f), 0.86f, 0.66f,
                ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.36f, 439, 1.35f);
            Material matFlywheel = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_Crusher_Flywheel", new Color(0.56f, 0.20f, 0.15f, 1f), 0.44f, 0.48f,
                ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.52f, 541, 1.15f);
            Material matWood = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_Crusher_Wood", new Color(0.46f, 0.31f, 0.19f, 1f), 0.04f, 0.18f,
                ProceduralAssetFactory.WeatheringStyle.WeatheredWood, 0.95f, 643, 1.15f);
            Material matHazard = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_Crusher_Hazard", new Color(0.90f, 0.68f, 0.14f, 1f), 0.14f, 0.42f,
                ProceduralAssetFactory.WeatheringStyle.HazardStripes, 0.56f, 751, 1.25f);
            Material matDark = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_Crusher_Dark", new Color(0.13f, 0.14f, 0.16f, 1f), 0.42f, 0.40f,
                ProceduralAssetFactory.WeatheringStyle.DarkConsole, 0.48f, 853, 1.35f);
            Material matRubber = ProceduralAssetFactory.CreateSolidMaterial("IR_Crusher_Rubber", new Color(0.11f, 0.12f, 0.13f, 1f), 0.08f, 0.28f, Color.black);
            Material matBrass = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_Crusher_Brass", new Color(0.80f, 0.62f, 0.24f, 1f), 0.82f, 0.62f,
                ProceduralAssetFactory.WeatheringStyle.OxidizedCopper, 0.32f, 929, 1.30f);
            Material matWarnHV = ProceduralAssetFactory.CreateWarningDecalMaterial("IR_Crusher_WarnHV", 0);
            Material matWarnHot = ProceduralAssetFactory.CreateWarningDecalMaterial("IR_Crusher_WarnHot", 1);
            Material matLed = ProceduralAssetFactory.CreateSolidMaterial("IR_Crusher_Led", new Color(0.45f, 0.14f, 0.14f, 1f), 0.05f, 0.85f, Color.black);
            Material matBar = ProceduralAssetFactory.CreateSolidMaterial("IR_Crusher_Bar", new Color(0.14f, 0.16f, 0.20f, 1f), 0.05f, 0.80f, Color.black);
            Material matRed = ProceduralAssetFactory.CreateSolidMaterial("IR_Crusher_Red", new Color(0.86f, 0.18f, 0.15f, 1f), 0.38f, 0.60f, Color.black);
            Material matBlue = ProceduralAssetFactory.CreateSolidMaterial("IR_Crusher_Blue", new Color(0.16f, 0.44f, 0.88f, 1f), 0.38f, 0.60f, Color.black);
            Material matBaked = ProceduralAssetFactory.CreateBakedPbrMaterial(
                "IR_Crusher_BakedAtlas",
                "IndustrialRaft.Assets.ore_crusher_albedo.png",
                "IndustrialRaft.Assets.ore_crusher_normal.png",
                "IndustrialRaft.Assets.ore_crusher_metgloss.png",
                "IndustrialRaft.Assets.ore_crusher_ao.png",
                0.80f,
                0.28f);

            matMap["Mat_CrusherBaked"] = matBaked;
            matMap["Mat_CastIron"] = matIron;
            matMap["Mat_WeatheredSteel"] = matSteel;
            matMap["Mat_CrusherHull"] = matHull;
            matMap["Mat_ManganeseJaw"] = matManganese;
            matMap["Mat_FlywheelRed"] = matFlywheel;
            matMap["Mat_WoodTrim"] = matWood;
            matMap["Mat_HazardYellow"] = matHazard;
            matMap["Mat_RubberBelt"] = matRubber;
            matMap["Mat_DarkPanel"] = matDark;
            matMap["Mat_Brass"] = matBrass;
            matMap["Mat_WarningHV"] = matWarnHV;
            matMap["Mat_WarningHot"] = matWarnHot;
            matMap["Mat_StatusLed"] = matLed;
            matMap["Mat_ProgressBar"] = matBar;
            matMap["Mat_RedTerminal"] = matRed;
            matMap["Mat_BlueTerminal"] = matBlue;

            Dictionary<string, Renderer> parts = ObjMeshLoader.InstantiateParts(
                "IndustrialRaft.Assets.ore_crusher.obj",
                visualRoot.transform,
                matMap,
                matIron);

            Renderer tmpRend;

            // 1. 重型飞轮旋转枢轴（Blender (-0.20, -0.50, 1.88) -> Unity (+0.20, 1.88, +0.50)）
            GameObject flywheelPivot = new GameObject("CrusherFlywheelPivot");
            flywheelPivot.transform.SetParent(visualRoot.transform, false);
            flywheelPivot.transform.localPosition = new Vector3(0.20f, 1.88f, 0.50f);
            flywheelPivot.transform.localRotation = Quaternion.identity;
            if (parts.TryGetValue("Crusher_Flywheel", out tmpRend) && tmpRend != null)
            {
                tmpRend.transform.SetParent(flywheelPivot.transform, false);
                tmpRend.transform.localPosition = new Vector3(-0.20f, -1.88f, -0.50f);
            }

            // 2. 后置皮带从动轮枢轴（Blender (-0.20, +0.94, 1.88) -> Unity (+0.20, 1.88, -0.94)）
            GameObject rearSheavePivot = new GameObject("CrusherRearSheavePivot");
            rearSheavePivot.transform.SetParent(visualRoot.transform, false);
            rearSheavePivot.transform.localPosition = new Vector3(0.20f, 1.88f, -0.94f);
            rearSheavePivot.transform.localRotation = Quaternion.identity;
            if (parts.TryGetValue("Crusher_RearSheave", out tmpRend) && tmpRend != null)
            {
                tmpRend.transform.SetParent(rearSheavePivot.transform, false);
                tmpRend.transform.localPosition = new Vector3(-0.20f, -1.88f, 0.94f);
            }

            // 3. 驱动电机主动皮带轮枢轴（Blender (+1.06, +0.94, 0.92) -> Unity (-1.06, 0.92, -0.94)）
            GameObject motorPulleyPivot = new GameObject("CrusherMotorPulleyPivot");
            motorPulleyPivot.transform.SetParent(visualRoot.transform, false);
            motorPulleyPivot.transform.localPosition = new Vector3(-1.06f, 0.92f, -0.94f);
            motorPulleyPivot.transform.localRotation = Quaternion.identity;
            if (parts.TryGetValue("Crusher_MotorPulley", out tmpRend) && tmpRend != null)
            {
                tmpRend.transform.SetParent(motorPulleyPivot.transform, false);
                tmpRend.transform.localPosition = new Vector3(1.06f, -0.92f, 0.94f);
            }

            // 4. 动颚偏心摆动枢轴（Blender (-0.20, +0.16, 1.88) -> Unity (+0.20, 1.88, -0.16)）
            GameObject movingJawPivot = new GameObject("CrusherMovingJawPivot");
            movingJawPivot.transform.SetParent(visualRoot.transform, false);
            movingJawPivot.transform.localPosition = new Vector3(0.20f, 1.88f, -0.16f);
            movingJawPivot.transform.localRotation = Quaternion.identity;
            if (parts.TryGetValue("Crusher_MovingJaw", out tmpRend) && tmpRend != null)
            {
                tmpRend.transform.SetParent(movingJawPivot.transform, false);
                tmpRend.transform.localPosition = new Vector3(-0.20f, -1.88f, 0.16f);
            }

            // 5. 5 段进度灯条
            Renderer[] progressBars = new Renderer[5];
            for (int i = 0; i < 5; i++)
            {
                if (parts.TryGetValue("Crusher_ProgressBar_" + i, out tmpRend) && tmpRend != null)
                {
                    progressBars[i] = tmpRend;
                }
            }

            // 6. 独立 3D 物料展示槽位（全部复用 IndustrialItemVisuals 物料库）
            // 进料口待机槽（与对齐后的进料门/给料槽同轴 Z=-0.08）
            MeshRenderer inputSlot = IndustrialItemVisuals.CreateSlotVisual(
                "CrusherInputSlot",
                visualRoot.transform,
                new Vector3(-1.74f, IndustrialItemVisuals.StandardConveyorSurfaceY, -0.08f),
                Quaternion.identity,
                1.05f);

            // 倾斜振动给料机爬坡+落斗动画槽（2 组交替沿 34° 斜槽爬升并抛落进颚破斗）
            MeshRenderer[] feedTravelSlots = new MeshRenderer[2];
            for (int f = 0; f < feedTravelSlots.Length; f++)
            {
                feedTravelSlots[f] = IndustrialItemVisuals.CreateSlotVisual(
                    "CrusherFeedTravelSlot_" + f,
                    visualRoot.transform,
                    new Vector3(-1.74f, IndustrialItemVisuals.StandardConveyorSurfaceY, -0.08f),
                    Quaternion.identity,
                    1.00f);
            }

            // 颚破破碎腔内部待碎矿石槽（3 组位于定颚与动颚齿板之间，随动颚摆动翻滚挤压）
            MeshRenderer[] chamberOreSlots = new MeshRenderer[3];
            for (int c = 0; c < chamberOreSlots.Length; c++)
            {
                float cz = -0.32f + c * 0.16f;
                chamberOreSlots[c] = IndustrialItemVisuals.CreateSlotVisual(
                    "CrusherChamberOreSlot_" + c,
                    visualRoot.transform,
                    new Vector3(-0.21f, 1.32f + (c == 1 ? 0.08f : 0f), cz),
                    Quaternion.identity,
                    0.96f);
            }

            MeshRenderer[] stagingSlots = new MeshRenderer[6];
            for (int s = 0; s < stagingSlots.Length; s++)
            {
                float sx = 0.62f + s * 0.23f;
                stagingSlots[s] = IndustrialItemVisuals.CreateSlotVisual(
                    "CrusherStagingSlot_" + s,
                    visualRoot.transform,
                    new Vector3(sx, IndustrialItemVisuals.StandardConveyorSurfaceY, -0.16f),
                    Quaternion.identity,
                    1.0f);
            }

            // 7. 破碎腔扬尘粒子（克隆原版 World 空间烟尘 ParticleSystem，置于破碎口正上方）
            ParticleSystem dustPS = CreateVanillaStyleChimneySmoke(
                visualRoot.transform,
                new Vector3(-0.08f, 1.92f, -0.16f),
                allItems);

            // 8. 多盒紧贴 Block 层物理碰撞体（覆盖底座、进料门/振动给料机、中央颚破主机与飞轮、驱动电机、左侧出料滚筒台、控制台）
            GameObject bodyColObj = new GameObject("CrusherBodyCollider");
            bodyColObj.transform.SetParent(rootObj.transform, false);
            bodyColObj.transform.localPosition = Vector3.zero;
            int blockLayer = LayerMask.NameToLayer("Block");
            if (blockLayer >= 0)
            {
                bodyColObj.layer = blockLayer;
            }
            BoxCollider colBase = bodyColObj.AddComponent<BoxCollider>();
            colBase.center = new Vector3(0f, 0.14f, 0f);
            colBase.size = new Vector3(3.96f, 0.28f, 2.64f);

            BoxCollider colInletFeeder = bodyColObj.AddComponent<BoxCollider>();
            colInletFeeder.center = new Vector3(-1.32f, 0.96f, -0.08f);
            colInletFeeder.size = new Vector3(1.36f, 1.32f, 0.88f);

            BoxCollider colMainCrusher = bodyColObj.AddComponent<BoxCollider>();
            colMainCrusher.center = new Vector3(-0.02f, 1.28f, -0.16f);
            colMainCrusher.size = new Vector3(1.36f, 2.00f, 1.28f);

            BoxCollider colFlywheel = bodyColObj.AddComponent<BoxCollider>();
            colFlywheel.center = new Vector3(0.20f, 1.88f, 0.50f);
            colFlywheel.size = new Vector3(1.04f, 1.04f, 0.22f);

            BoxCollider colMotor = bodyColObj.AddComponent<BoxCollider>();
            colMotor.center = new Vector3(-1.06f, 0.78f, -0.86f);
            colMotor.size = new Vector3(0.84f, 1.00f, 0.84f);

            BoxCollider colOutletBed = bodyColObj.AddComponent<BoxCollider>();
            colOutletBed.center = new Vector3(1.24f, 0.80f, -0.16f);
            colOutletBed.size = new Vector3(1.52f, 0.96f, 0.84f);

            BoxCollider colConsole = bodyColObj.AddComponent<BoxCollider>();
            colConsole.center = new Vector3(1.36f, 0.72f, 1.04f);
            colConsole.size = new Vector3(0.56f, 0.88f, 0.34f);

            GameObject overlapObj = new GameObject("CrusherOverlapBox");
            overlapObj.transform.SetParent(rootObj.transform, false);
            overlapObj.transform.localPosition = Vector3.zero;
            overlapObj.layer = overlapLayer;
            BoxCollider overlapCol = overlapObj.AddComponent<BoxCollider>();
            overlapCol.isTrigger = true;
            overlapCol.center = new Vector3(0f, 1.14f, 0f);
            overlapCol.size = new Vector3(3.84f, 2.28f, 2.52f);
            overlapObj.AddComponent<AdvancedCollision>();

            IndustrialProcessorNode node = rootObj.AddComponent<IndustrialProcessorNode>();
            node.machineKind = ProcessorMachineKind.OreCrusher;
            node.machineTypeId = "CRSH";
            node.displayName = "工业粉碎机";
            node.ratedPowerW = 80f;
            if (parts.TryGetValue("Crusher_StatusLed", out tmpRend)) node.statusLedRenderer = tmpRend;
            node.progressBarRenderers = progressBars;
            node.crusherFlywheelPivot = flywheelPivot.transform;
            node.crusherRearSheavePivot = rearSheavePivot.transform;
            node.crusherMotorPulleyPivot = motorPulleyPivot.transform;
            node.crusherMovingJawPivot = movingJawPivot.transform;
            node.crusherInputSlotRenderer = inputSlot;
            node.crusherFeedTravelRenderers = feedTravelSlots;
            node.crusherChamberOreRenderers = chamberOreSlots;
            node.crusherStagingSlotRenderers = stagingSlots;
            node.crusherDustPS = dustPS;

            IndustrialInstrumentAnimator instAnim = rootObj.AddComponent<IndustrialInstrumentAnimator>();
            instAnim.BindFromManifestResource(
                "IndustrialRaft.Assets.ore_crusher_instruments.txt",
                visualRoot.transform,
                parts,
                node);
            node.instrumentAnimator = instAnim;

            int interactLayer = LayerMask.NameToLayer("RaycastInteractable");

            // 交互分区 A（右侧进料口、振动给料机与中央颚破主机）—— 专司 E / Shift+E 投料（X <= +0.58，与取料区严格零重叠）
            GameObject inputZoneObj = new GameObject("CrusherInputInteractZone");
            inputZoneObj.transform.SetParent(rootObj.transform, false);
            inputZoneObj.transform.localPosition = Vector3.zero;
            if (interactLayer >= 0)
            {
                inputZoneObj.layer = interactLayer;
            }
            FurnaceInteractZone inputZone = inputZoneObj.AddComponent<FurnaceInteractZone>();
            inputZone.ownerNode = node;
            inputZone.zoneMode = FurnaceInteractZoneMode.InputOnly;
            RaycastInteractable inputRaycast = inputZoneObj.AddComponent<RaycastInteractable>();
            inputRaycast.InitRaycastables();

            BoxCollider interactInputFeeder = inputZoneObj.AddComponent<BoxCollider>();
            interactInputFeeder.isTrigger = true;
            interactInputFeeder.center = new Vector3(-1.38f, 1.06f, -0.08f);
            interactInputFeeder.size = new Vector3(1.32f, 1.48f, 1.00f);

            BoxCollider interactInputJaw = inputZoneObj.AddComponent<BoxCollider>();
            interactInputJaw.isTrigger = true;
            interactInputJaw.center = new Vector3(-0.08f, 1.32f, -0.12f);
            interactInputJaw.size = new Vector3(1.32f, 2.12f, 1.34f);

            // 交互分区 B（左侧 9 滚筒出料暂存台与出料口）—— 专司 E 键领取成品（X >= +0.64，与投料区零重叠）
            GameObject outputZoneObj = new GameObject("CrusherOutputInteractZone");
            outputZoneObj.transform.SetParent(rootObj.transform, false);
            outputZoneObj.transform.localPosition = Vector3.zero;
            if (interactLayer >= 0)
            {
                outputZoneObj.layer = interactLayer;
            }
            FurnaceInteractZone outputZone = outputZoneObj.AddComponent<FurnaceInteractZone>();
            outputZone.ownerNode = node;
            outputZone.zoneMode = FurnaceInteractZoneMode.OutputOnly;
            RaycastInteractable outputRaycast = outputZoneObj.AddComponent<RaycastInteractable>();
            outputRaycast.InitRaycastables();

            BoxCollider interactOutputBay = outputZoneObj.AddComponent<BoxCollider>();
            interactOutputBay.isTrigger = true;
            interactOutputBay.center = new Vector3(1.35f, 0.84f, -0.16f);
            interactOutputBay.size = new Vector3(1.42f, 1.12f, 0.96f);

            node.interactTriggerObject = inputZoneObj;
            node.secondaryInteractTriggerObject = outputZoneObj;

            block.onoffColliders = new Collider[]
            {
                colBase, colInletFeeder, colMainCrusher, colFlywheel, colMotor, colOutletBed, colConsole,
                interactInputFeeder, interactInputJaw, interactOutputBay
            };
            block.blockColliders = new BoxCollider[]
            {
                colBase, colInletFeeder, colMainCrusher, colFlywheel, colMotor, colOutletBed, colConsole
            };

            OccupyingComponent occ = rootObj.GetComponent<OccupyingComponent>();
            if (occ != null)
            {
                occ.FindRenderers();
            }

            if (IndustrialRaftPlugin.Log != null)
            {
                IndustrialRaftPlugin.Log.LogInfo(string.Format(
                    "[IndustrialRaft] Built OreCrusher 3x2 prefab (template={0}, dpsType={1}, meshParts={2})",
                    template != null ? template.name : "none",
                    block.dpsType,
                    parts.Count));
            }

            return block;
        }

        private static Item_Base BuildElectricArcFurnaceItem(
            List<Item_Base> allItems,
            Item_Base plank,
            Item_Base copperIngot,
            Item_Base glass)
        {
            Item_Base item = ScriptableObject.CreateInstance<Item_Base>();
            item.name = PluginInfo.ItemNameElectricArcFurnace;
            item.Initialize(PluginInfo.ItemIndexElectricArcFurnace, PluginInfo.ItemNameElectricArcFurnace, 1);

            InitDefaultEmptySettings(item);

            Sprite icon = ProceduralAssetFactory.CreateElectricArcFurnaceIcon();
            item.settings_Inventory = new ItemInstance_Inventory(icon, "IR/Item/ElectricArcFurnace", 5);
            item.settings_Inventory.DisplayName = "工业电弧炉";
            item.settings_Inventory.Description = "三相石墨电极高温电弧冶炼炉（工作负载 140W，空闲 0W 待机）。无需木板燃料，可高速冶炼金属/铜/钛矿粉或原矿为金属锭，并可快速将沙子烧制成玻璃。对准炉体按 E 投料（Shift+E 批量），对准下方取料区按 E 领取产物。";

            Item_Base templateItem;
            Block template = FindCleanPlaceableTemplate(allItems, out templateItem);
            if (templateItem != null)
            {
                RegisterPlacementTemplate(item.UniqueIndex, templateItem);
            }
            Block customPrefab = CreateElectricArcFurnacePrefab(template, item, allItems);

            item.settings_buildable = new ItemInstance_Buildable(customPrefab, true, true, false);
            item.settings_usable = new ItemInstance_Usable(
                "LMB",
                0.2f,
                0,
                true,
                false,
                PlayerAnimation.Index_1_Point,
                PlayerAnimation.None,
                false,
                false,
                false,
                string.Empty);

            Item_Base metalIngot = FindVanillaItem(allItems, "MetalIngot");
            Item_Base circuitBoard = FindVanillaItem(allItems, "CircuitBoard");
            List<CostMultiple> costs = new List<CostMultiple>();
            if (metalIngot != null) costs.Add(new CostMultiple(new Item_Base[] { metalIngot }, 6));
            else if (plank != null) costs.Add(new CostMultiple(new Item_Base[] { plank }, 8));
            if (copperIngot != null) costs.Add(new CostMultiple(new Item_Base[] { copperIngot }, 4));
            if (circuitBoard != null) costs.Add(new CostMultiple(new Item_Base[] { circuitBoard }, 1));
            if (glass != null) costs.Add(new CostMultiple(new Item_Base[] { glass }, 2));

            ItemInstance_Recipe recipe = new ItemInstance_Recipe(CraftingCategory.Resources, true, true, string.Empty, 0);
            recipe.NewCost = costs.ToArray();
            item.settings_recipe = recipe;

            return item;
        }

        private static Block CreateElectricArcFurnacePrefab(Block template, Item_Base item, List<Item_Base> allItems)
        {
            GameObject rootObj;
            Block block;

            if (template != null)
            {
                rootObj = UnityEngine.Object.Instantiate(template.gameObject, _prefabVault.transform);
                rootObj.name = "IR_Prefab_ElectricArcFurnace";
                block = rootObj.GetComponent<Block>();
                StripTemplateVisuals(rootObj);
            }
            else
            {
                rootObj = new GameObject("IR_Prefab_ElectricArcFurnace");
                rootObj.transform.SetParent(_prefabVault.transform, false);
                rootObj.AddComponent<OccupyingComponent>();
                block = rootObj.AddComponent<Block>();
            }

            block.buildableItem = item;
            block.itemToReturnOnDestroy = item;
            block.networkType = NetworkType.None;
            block.networkedBehaviour = null;
            block.networkedIDBehaviour = null;
            block.canBeRemoved = true;
            block.isRotateable = true;
            block.canRotateFreely = false;
            block.perpendicularAxis = Axis.Y;
            block.forceRotationToQuadDirection = false;
            block.rotateAmount = 90f;
            block.snapRotateAmount = 90f;
            block.dpsType = DPS.Floor;

            int overlapLayer;
            StripTemplateColliders(rootObj, block, out overlapLayer);
            EnsureFallbackStability(rootObj, block, rootObj.transform);
            block.colliderPrefab = null;

            GameObject visualRoot = new GameObject("VisualRoot");
            visualRoot.transform.SetParent(rootObj.transform, false);
            visualRoot.transform.localPosition = Vector3.zero;
            visualRoot.transform.localRotation = Quaternion.identity;

            Dictionary<string, Material> matMap = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);
            Material matIron = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_EAF_CastIron", new Color(0.21f, 0.23f, 0.26f, 1f), 0.68f, 0.42f,
                ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.68f, 103, 0.90f);
            Material matSteel = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_EAF_Steel", new Color(0.38f, 0.41f, 0.45f, 1f), 0.72f, 0.48f,
                ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.62f, 211, 1.00f);
            Material matTxPaint = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_EAF_TxPaint", new Color(0.25f, 0.32f, 0.35f, 1f), 0.50f, 0.44f,
                ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.66f, 307, 1.10f);
            Material matBlade = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_EAF_Blade", new Color(0.74f, 0.78f, 0.84f, 1f), 0.88f, 0.72f,
                ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.38f, 409, 1.40f);
            Material matBrick = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_EAF_Brick", new Color(0.54f, 0.46f, 0.39f, 1f), 0.04f, 0.14f,
                ProceduralAssetFactory.WeatheringStyle.RefractoryBrick, 1.25f, 503, 1.00f);
            Material matLining = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_EAF_Lining", new Color(0.14f, 0.12f, 0.11f, 1f), 0.08f, 0.10f,
                ProceduralAssetFactory.WeatheringStyle.RefractoryBrick, 1.05f, 557, 1.00f);
            Material matWood = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_EAF_Wood", new Color(0.46f, 0.31f, 0.19f, 1f), 0.04f, 0.18f,
                ProceduralAssetFactory.WeatheringStyle.WeatheredWood, 1.00f, 613, 1.15f);
            Material matCopper = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_EAF_Copper", new Color(0.84f, 0.46f, 0.20f, 1f), 0.86f, 0.66f,
                ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.35f, 701, 1.30f);
            Material matBrass = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_EAF_Brass", new Color(0.80f, 0.62f, 0.24f, 1f), 0.82f, 0.62f,
                ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.32f, 769, 1.30f);
            Material matGraphite = ProceduralAssetFactory.CreateSolidMaterial("IR_EAF_Graphite", new Color(0.16f, 0.17f, 0.20f, 1f), 0.42f, 0.58f, Color.black);
            Material matCeramic = ProceduralAssetFactory.CreateSolidMaterial("IR_EAF_Ceramic", new Color(0.86f, 0.84f, 0.78f, 1f), 0.05f, 0.72f, Color.black);
            Material matHazard = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_EAF_Hazard", new Color(0.92f, 0.70f, 0.14f, 1f), 0.14f, 0.42f,
                ProceduralAssetFactory.WeatheringStyle.HazardStripes, 0.58f, 823, 1.25f);
            Material matDark = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_EAF_Dark", new Color(0.13f, 0.14f, 0.16f, 1f), 0.42f, 0.40f,
                ProceduralAssetFactory.WeatheringStyle.DarkConsole, 0.52f, 907, 1.35f);
            Material matWarnHV = ProceduralAssetFactory.CreateWarningDecalMaterial("IR_EAF_WarnHV", 0);
            Material matWarnHot = ProceduralAssetFactory.CreateWarningDecalMaterial("IR_EAF_WarnHot", 1);
            Material matMolten = ProceduralAssetFactory.CreateSolidMaterial("IR_EAF_MoltenPool", new Color(0.18f, 0.10f, 0.08f, 1f), 0.05f, 0.75f, Color.black);
            Material matStream = ProceduralAssetFactory.CreateSolidMaterial("IR_EAF_MoltenStream", new Color(1.00f, 0.50f, 0.10f, 1f), 0.05f, 0.80f, new Color(1.00f, 0.50f, 0.10f, 1f) * 2.5f);
            Material matMoldFill = ProceduralAssetFactory.CreateSolidMaterial("IR_EAF_MoldFill", new Color(1.00f, 0.46f, 0.08f, 1f), 0.15f, 0.72f, new Color(1.00f, 0.46f, 0.08f, 1f) * 2.2f);
            Material matLed = ProceduralAssetFactory.CreateSolidMaterial("IR_EAF_Led", new Color(0.45f, 0.14f, 0.14f, 1f), 0.05f, 0.85f, Color.black);
            Material matBar = ProceduralAssetFactory.CreateSolidMaterial("IR_EAF_Bar", new Color(0.14f, 0.16f, 0.20f, 1f), 0.05f, 0.80f, Color.black);
            Material matRed = ProceduralAssetFactory.CreateSolidMaterial("IR_EAF_Red", new Color(0.86f, 0.18f, 0.15f, 1f), 0.38f, 0.60f, Color.black);
            Material matBlue = ProceduralAssetFactory.CreateSolidMaterial("IR_EAF_Blue", new Color(0.16f, 0.44f, 0.88f, 1f), 0.38f, 0.60f, Color.black);
            Material matInstGreen = ProceduralAssetFactory.CreateSolidMaterial("IR_EAF_InstGreen", new Color(0.18f, 0.56f, 0.24f, 1f), 0.18f, 0.54f, Color.black);
            Material matInstYellow = ProceduralAssetFactory.CreateSolidMaterial("IR_EAF_InstYellow", new Color(0.88f, 0.68f, 0.12f, 1f), 0.16f, 0.48f, Color.black);

            matMap["Mat_CastIron"] = matIron;
            matMap["Mat_WeatheredSteel"] = matSteel;
            matMap["Mat_TransformerBody"] = matTxPaint;
            matMap["Mat_CutterBlade"] = matBlade;
            matMap["Mat_RefractoryBrick"] = matBrick;
            matMap["Mat_FurnaceLining"] = matLining;
            matMap["Mat_WoodTrim"] = matWood;
            matMap["Mat_CopperBusbar"] = matCopper;
            matMap["Mat_Brass"] = matBrass;
            matMap["Mat_Graphite"] = matGraphite;
            matMap["Mat_Ceramic"] = matCeramic;
            matMap["Mat_HazardYellow"] = matHazard;
            matMap["Mat_DarkPanel"] = matDark;
            matMap["Mat_WarningHV"] = matWarnHV;
            matMap["Mat_WarningHot"] = matWarnHot;
            matMap["Mat_MoltenPool"] = matMolten;
            matMap["Mat_MoltenStream"] = matStream;
            matMap["Mat_MoldMoltenFill"] = matMoldFill;
            matMap["Mat_StatusLed"] = matLed;
            matMap["Mat_ProgressBar"] = matBar;
            matMap["Mat_RedTerminal"] = matRed;
            matMap["Mat_BlueTerminal"] = matBlue;
            matMap["Mat_InstrumentGreen"] = matInstGreen;
            matMap["Mat_InstrumentYellow"] = matInstYellow;

            Dictionary<string, Renderer> parts = ObjMeshLoader.InstantiateParts(
                "IndustrialRaft.Assets.electric_arc_furnace.obj",
                visualRoot.transform,
                matMap,
                matIron);

            // 1. 炉盖后置铰链枢轴（3x2：Blender (+0.52, +1.08, 2.06) -> Unity (-0.52, 2.06, -1.08)）
            GameObject lidPivot = new GameObject("FurnaceLidPivot");
            lidPivot.transform.SetParent(visualRoot.transform, false);
            lidPivot.transform.localPosition = new Vector3(-0.52f, 2.06f, -1.08f);
            lidPivot.transform.localRotation = Quaternion.identity;

            Renderer tmpRend;
            if (parts.TryGetValue("Furnace_LidBody", out tmpRend) && tmpRend != null)
            {
                tmpRend.transform.SetParent(lidPivot.transform, false);
                tmpRend.transform.localPosition = new Vector3(0.52f, -2.06f, 1.08f);
            }
            if (parts.TryGetValue("Furnace_LidInsulators", out tmpRend) && tmpRend != null)
            {
                tmpRend.transform.SetParent(lidPivot.transform, false);
                tmpRend.transform.localPosition = new Vector3(0.52f, -2.06f, 1.08f);
            }

            // 2. 三相石墨电极升降枢轴（沿 Y 轴在 0.0m ~ +0.85m 之间平滑滑动）
            GameObject electrodePivot = new GameObject("FurnaceElectrodePivot");
            electrodePivot.transform.SetParent(visualRoot.transform, false);
            electrodePivot.transform.localPosition = Vector3.zero;
            electrodePivot.transform.localRotation = Quaternion.identity;

            string[] electrodePartNames = new string[] { "Furnace_Electrodes", "Furnace_ElectrodeArm", "Furnace_ElectrodeCaps" };
            for (int i = 0; i < electrodePartNames.Length; i++)
            {
                if (parts.TryGetValue(electrodePartNames[i], out tmpRend) && tmpRend != null)
                {
                    tmpRend.transform.SetParent(electrodePivot.transform, false);
                    tmpRend.transform.localPosition = Vector3.zero;
                }
            }

            // 3. 通用独立物料槽位：炉膛原料槽 + 切割机后方冷却暂存区 6 格平铺槽 + 传送带滑出槽（使用 IndustrialItemVisuals 统一模型库）
            MeshRenderer inputSlot = IndustrialItemVisuals.CreateSlotVisual(
                "FurnaceInputItemSlot",
                visualRoot.transform,
                new Vector3(-0.52f, 1.01f, -0.30f),
                Quaternion.identity,
                2.15f);

            MeshRenderer[] stagingSlots = new MeshRenderer[6];
            for (int s = 0; s < stagingSlots.Length; s++)
            {
                // 沿切割机（X=-0.06）后方 9 滚筒冷却暂存区一字平铺（Unity +X 从 +0.26m 到 +1.71m，滚筒顶面 Y=0.65m，绝不堆叠！）
                float sx = 0.26f + s * 0.29f;
                stagingSlots[s] = IndustrialItemVisuals.CreateSlotVisual(
                    "FurnaceStagingSlot_" + s,
                    visualRoot.transform,
                    new Vector3(sx, IndustrialItemVisuals.StandardConveyorSurfaceY, 0.88f),
                    Quaternion.identity,
                    1.0f);
            }

            // 4. 铸坯平移缩放枢轴（位于浇注池底面中心 Unity (-0.56, 0.62, 0.88)，驱动浇注升液 -> 冷却 -> 向切割机送坯缩短）
            GameObject billetPivot = new GameObject("FurnaceBilletPivot");
            billetPivot.transform.SetParent(visualRoot.transform, false);
            billetPivot.transform.localPosition = new Vector3(-0.56f, 0.62f, 0.88f);
            billetPivot.transform.localRotation = Quaternion.identity;

            Renderer moldFillRend = null;
            if (parts.TryGetValue("Furnace_MoldMoltenFill", out moldFillRend) && moldFillRend != null)
            {
                moldFillRend.transform.SetParent(billetPivot.transform, false);
                moldFillRend.transform.localPosition = new Vector3(0.56f, -0.62f, -0.88f);
                moldFillRend.gameObject.SetActive(false);
            }

            // 5. 紧凑液压剪切切割机刀头升降枢轴（沿 Y 轴下压 -0.33m 切断冷却铸坯）
            GameObject cutterBladePivot = new GameObject("FurnaceCutterBladePivot");
            cutterBladePivot.transform.SetParent(visualRoot.transform, false);
            cutterBladePivot.transform.localPosition = Vector3.zero;
            cutterBladePivot.transform.localRotation = Quaternion.identity;

            if (parts.TryGetValue("Furnace_CutterBlade", out tmpRend) && tmpRend != null)
            {
                tmpRend.transform.SetParent(cutterBladePivot.transform, false);
                tmpRend.transform.localPosition = Vector3.zero;
            }

            GameObject outputSlidePivot = new GameObject("FurnaceOutputSlidePivot");
            outputSlidePivot.transform.SetParent(visualRoot.transform, false);
            outputSlidePivot.transform.localPosition = Vector3.zero;
            outputSlidePivot.transform.localRotation = Quaternion.identity;

            MeshRenderer slidingSlot = IndustrialItemVisuals.CreateSlotVisual(
                "FurnaceSlidingOutputSlot",
                outputSlidePivot.transform,
                new Vector3(0.28f, IndustrialItemVisuals.StandardConveyorSurfaceY, 0.88f),
                Quaternion.identity,
                1.0f);

            // 浇注液流（默认隐藏）
            Renderer moltenStreamRend = null;
            if (parts.TryGetValue("Furnace_MoltenStream", out moltenStreamRend) && moltenStreamRend != null)
            {
                moltenStreamRend.gameObject.SetActive(false);
            }

            // 6. 原版风格烟囱烟雾粒子（优先克隆原版 Smelter 烟雾 ParticleSystem，挂于炉顶烟囱口 (+0.04, 2.56, -0.26)）
            ParticleSystem chimneySmokePS = CreateVanillaStyleChimneySmoke(
                visualRoot.transform,
                new Vector3(0.04f, 2.56f, -0.26f),
                allItems);

            Renderer[] progressBars = new Renderer[5];
            for (int i = 0; i < 5; i++)
            {
                if (parts.TryGetValue("Furnace_Bar_" + i, out tmpRend))
                {
                    progressBars[i] = tmpRend;
                }
            }

            // 电弧冶炼时的暖橙点光源（3x2 规模，位于炉膛与浇注池上方）
            GameObject lightObj = new GameObject("FurnaceArcLight");
            lightObj.transform.SetParent(rootObj.transform, false);
            lightObj.transform.localPosition = new Vector3(-0.52f, 1.75f, 0.72f);
            Light workLight = lightObj.AddComponent<Light>();
            workLight.type = LightType.Point;
            workLight.color = new Color(1.00f, 0.48f, 0.14f, 1f);
            workLight.range = 11.5f;
            workLight.intensity = 0f;
            workLight.shadows = LightShadows.None;
            workLight.enabled = false;
            lightObj.SetActive(false);

            // 精细化多盒组合碰撞体（彻底消除大正方形空气墙，贴合底座、炉膛、龙门立柱、油浸变压器、浇注滚筒台、切割机与控制台）
            GameObject bodyColObj = new GameObject("FurnaceBodyColliders");
            bodyColObj.transform.SetParent(rootObj.transform, false);
            bodyColObj.transform.localPosition = Vector3.zero;
            int blockLayer = LayerMask.NameToLayer("Block");
            if (blockLayer >= 0)
            {
                bodyColObj.layer = blockLayer;
            }
            // 1. 底座平台
            BoxCollider colBase = bodyColObj.AddComponent<BoxCollider>();
            colBase.center = new Vector3(0f, 0.21f, 0f);
            colBase.size = new Vector3(3.96f, 0.42f, 2.64f);
            // 2. 圆形耐火炉膛主体
            BoxCollider colDrum = bodyColObj.AddComponent<BoxCollider>();
            colDrum.center = new Vector3(-0.52f, 1.24f, -0.30f);
            colDrum.size = new Vector3(1.76f, 1.66f, 1.76f);
            // 3. 后部电极龙门立柱与顶架
            BoxCollider colMast = bodyColObj.AddComponent<BoxCollider>();
            colMast.center = new Vector3(-0.52f, 2.02f, -1.04f);
            colMast.size = new Vector3(0.76f, 3.24f, 0.64f);
            // 4. 后左三相油浸式变压器与储油柜
            BoxCollider colTransformer = bodyColObj.AddComponent<BoxCollider>();
            colTransformer.center = new Vector3(1.18f, 1.12f, -0.46f);
            colTransformer.size = new Vector3(1.30f, 1.44f, 1.20f);
            // 5. 前置浇注池与冷却暂存滚筒台
            BoxCollider colTrack = bodyColObj.AddComponent<BoxCollider>();
            colTrack.center = new Vector3(0.435f, 0.64f, 0.88f);
            colTrack.size = new Vector3(2.98f, 0.48f, 0.78f);
            // 6. 紧凑液压剪切切割机龙门架
            BoxCollider colCutter = bodyColObj.AddComponent<BoxCollider>();
            colCutter.center = new Vector3(-0.06f, 1.06f, 0.88f);
            colCutter.size = new Vector3(0.24f, 0.96f, 0.88f);
            // 7. 右前控制台（紧凑贴合柜体，不遮挡正面/顶部/侧面仪表与拉闸交互区）
            BoxCollider colConsole = bodyColObj.AddComponent<BoxCollider>();
            colConsole.center = new Vector3(-1.50f, 0.84f, 0.86f);
            colConsole.size = new Vector3(0.56f, 0.88f, 0.34f);
            // 8. 右侧自动化进料滑槽与法兰口
            BoxCollider colInlet = bodyColObj.AddComponent<BoxCollider>();
            colInlet.center = new Vector3(-1.62f, 1.72f, -0.30f);
            colInlet.size = new Vector3(0.78f, 0.70f, 0.82f);

            GameObject overlapObj = new GameObject("FurnaceOverlapBox");
            overlapObj.transform.SetParent(rootObj.transform, false);
            overlapObj.transform.localPosition = Vector3.zero;
            overlapObj.layer = overlapLayer;
            BoxCollider overlapCol = overlapObj.AddComponent<BoxCollider>();
            overlapCol.isTrigger = true;
            overlapCol.center = new Vector3(0f, 1.25f, 0f);
            overlapCol.size = new Vector3(3.84f, 2.50f, 2.52f);
            overlapObj.AddComponent<AdvancedCollision>();

            IndustrialProcessorNode node = rootObj.AddComponent<IndustrialProcessorNode>();
            node.machineKind = ProcessorMachineKind.ElectricArcFurnace;
            node.machineTypeId = "EFRC";
            node.displayName = "工业电弧炉";
            node.ratedPowerW = 140f;
            if (parts.TryGetValue("Furnace_StatusLed", out tmpRend)) node.statusLedRenderer = tmpRend;
            if (parts.TryGetValue("Furnace_MoltenPool", out tmpRend)) node.chamberGlowRenderer = tmpRend;
            node.progressBarRenderers = progressBars;
            node.workLight = workLight;
            node.furnaceLidPivot = lidPivot.transform;
            node.furnaceElectrodePivot = electrodePivot.transform;
            node.furnaceBilletPivot = billetPivot.transform;
            node.furnaceCutterBladePivot = cutterBladePivot.transform;
            node.furnaceOutputSlidePivot = outputSlidePivot.transform;
            node.furnaceMoltenStreamRenderer = moltenStreamRend;
            node.furnaceMoldFillRenderer = moldFillRend;
            node.furnaceInputSlotRenderer = inputSlot;
            node.furnaceStagingSlotRenderers = stagingSlots;
            node.furnaceSlidingSlotRenderer = slidingSlot;
            node.furnaceChimneySmokePS = chimneySmokePS;

            IndustrialInstrumentAnimator instAnim = rootObj.AddComponent<IndustrialInstrumentAnimator>();
            instAnim.BindFromManifestResource(
                "IndustrialRaft.Assets.electric_arc_furnace_instruments.txt",
                visualRoot.transform,
                parts,
                node);
            node.instrumentAnimator = instAnim;

            int interactLayer = LayerMask.NameToLayer("RaycastInteractable");

            // 交互分区 A（熔炉部分：炉膛、炉口、右侧进料滑槽及上方区域）—— 专司投入原料 / 退回原料（大幅扩大交互面）
            GameObject inputZoneObj = new GameObject("FurnaceInputInteractZone");
            inputZoneObj.transform.SetParent(rootObj.transform, false);
            inputZoneObj.transform.localPosition = Vector3.zero;
            if (interactLayer >= 0)
            {
                inputZoneObj.layer = interactLayer;
            }
            FurnaceInteractZone inputZone = inputZoneObj.AddComponent<FurnaceInteractZone>();
            inputZone.ownerNode = node;
            inputZone.zoneMode = FurnaceInteractZoneMode.InputOnly;
            RaycastInteractable inputRaycast = inputZoneObj.AddComponent<RaycastInteractable>();
            inputRaycast.InitRaycastables();

            BoxCollider interactInputDrum = inputZoneObj.AddComponent<BoxCollider>();
            interactInputDrum.isTrigger = true;
            interactInputDrum.center = new Vector3(-0.56f, 1.72f, -0.36f);
            interactInputDrum.size = new Vector3(2.44f, 2.56f, 1.60f);

            BoxCollider interactInputChute = inputZoneObj.AddComponent<BoxCollider>();
            interactInputChute.isTrigger = true;
            interactInputChute.center = new Vector3(-1.72f, 1.56f, -0.26f);
            interactInputChute.size = new Vector3(1.16f, 1.72f, 1.32f);

            // 交互分区 B（下方部分：前置浇注池、切割机、冷却暂存滚筒区与出口）—— 专司领取成品（大幅扩大交互面，与上方投料区零重叠）
            GameObject outputZoneObj = new GameObject("FurnaceOutputInteractZone");
            outputZoneObj.transform.SetParent(rootObj.transform, false);
            outputZoneObj.transform.localPosition = Vector3.zero;
            if (interactLayer >= 0)
            {
                outputZoneObj.layer = interactLayer;
            }
            FurnaceInteractZone outputZone = outputZoneObj.AddComponent<FurnaceInteractZone>();
            outputZone.ownerNode = node;
            outputZone.zoneMode = FurnaceInteractZoneMode.OutputOnly;
            RaycastInteractable outputRaycast = outputZoneObj.AddComponent<RaycastInteractable>();
            outputRaycast.InitRaycastables();

            BoxCollider interactOutputBay = outputZoneObj.AddComponent<BoxCollider>();
            interactOutputBay.isTrigger = true;
            // 严格覆盖浇注池/切割机/滚筒暂存区 (X: -0.77..+1.89, Z: 0.48..1.32)，彻底避开右前控制台与侧拉闸 (X=-1.17)
            interactOutputBay.center = new Vector3(0.56f, 0.72f, 0.90f);
            interactOutputBay.size = new Vector3(2.66f, 1.04f, 0.84f);

            node.interactTriggerObject = inputZoneObj;
            node.secondaryInteractTriggerObject = outputZoneObj;

            block.onoffColliders = new Collider[]
            {
                colBase, colDrum, colMast, colTransformer, colTrack, colCutter, colConsole, colInlet,
                interactInputDrum, interactInputChute, interactOutputBay
            };
            block.blockColliders = new BoxCollider[]
            {
                colBase, colDrum, colMast, colTransformer, colTrack, colCutter, colConsole, colInlet
            };

            OccupyingComponent occ = rootObj.GetComponent<OccupyingComponent>();
            if (occ != null)
            {
                occ.FindRenderers();
            }

            if (IndustrialRaftPlugin.Log != null)
            {
                IndustrialRaftPlugin.Log.LogInfo(string.Format(
                    "[IndustrialRaft] Built ElectricArcFurnace prefab (template={0}, dpsType={1}, meshParts={2})",
                    template != null ? template.name : "none",
                    block.dpsType,
                    parts.Count));
            }

            return block;
        }

        /// <summary>
        /// 为工业电弧炉烟囱创建与 Raft 原版熔炉风格一致的烟雾粒子系统：
        /// 优先从原版 Smelter / Electric_Smelter / CookingPot 预制体克隆原版烟雾 ParticleSystem，
        /// 若未找到则回退为原版低多边形/柔边卡通烟团风格的程序化 ParticleSystem。
        /// </summary>
        private static ParticleSystem CreateVanillaStyleChimneySmoke(Transform parent, Vector3 localPos, List<Item_Base> allItems)
        {
            ParticleSystem templateSmoke = null;
            if (allItems != null)
            {
                string[] preferredNames = new string[]
                {
                    "Placeable_Smelter",
                    "Placeable_Electric_Smelter",
                    "Placeable_CookingPot",
                    "Placeable_CookingStand_Smelter",
                    "Placeable_MotorWheel"
                };

                for (int p = 0; p < preferredNames.Length && templateSmoke == null; p++)
                {
                    for (int i = 0; i < allItems.Count; i++)
                    {
                        Item_Base it = allItems[i];
                        if (it == null || it.settings_buildable == null) continue;
                        if (!string.Equals(it.UniqueName, preferredNames[p], StringComparison.OrdinalIgnoreCase)) continue;
                        Block bp = it.settings_buildable.GetBlockPrefab(0);
                        if (bp == null) continue;
                        ParticleSystem[] systems = bp.GetComponentsInChildren<ParticleSystem>(true);
                        for (int s = 0; s < systems.Length; s++)
                        {
                            ParticleSystem ps = systems[s];
                            if (ps == null) continue;
                            string n = ps.name != null ? ps.name.ToLowerInvariant() : string.Empty;
                            if (n.Contains("smoke"))
                            {
                                templateSmoke = ps;
                                break;
                            }
                        }
                        if (templateSmoke == null && systems.Length > 0)
                        {
                            templateSmoke = systems[0];
                        }
                        if (templateSmoke != null) break;
                    }
                }
            }

            if (templateSmoke != null)
            {
                GameObject cloneObj = UnityEngine.Object.Instantiate(templateSmoke.gameObject, parent, false);
                cloneObj.name = "FurnaceChimneySmoke_VanillaClone";
                cloneObj.SetActive(true);
                cloneObj.transform.localPosition = localPos;
                cloneObj.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
                cloneObj.transform.localScale = Vector3.one * 1.15f;

                ParticleSystem[] allPs = cloneObj.GetComponentsInChildren<ParticleSystem>(true);
                for (int i = 0; i < allPs.Length; i++)
                {
                    allPs[i].gameObject.SetActive(true);
                    var main = allPs[i].main;
                    main.playOnAwake = false;
                    main.loop = true;
                    main.simulationSpace = ParticleSystemSimulationSpace.World;
                    var emis = allPs[i].emission;
                    emis.enabled = true;
                    if (emis.rateOverTimeMultiplier < 1f)
                    {
                        emis.rateOverTimeMultiplier = 7.5f;
                    }
                    ParticleSystemRenderer r = allPs[i].GetComponent<ParticleSystemRenderer>();
                    if (r != null) r.enabled = true;
                    allPs[i].Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                }

                ParticleSystem rootPs = cloneObj.GetComponent<ParticleSystem>();
                if (rootPs != null)
                {
                    if (IndustrialRaftPlugin.Log != null)
                    {
                        IndustrialRaftPlugin.Log.LogInfo("[IndustrialRaft] Cloned vanilla smoke ParticleSystem from: " + templateSmoke.name);
                    }
                    return rootPs;
                }
            }

            // Fallback：Raft 柔边浅灰卡通烟团 ParticleSystem
            GameObject smokeObj = new GameObject("FurnaceChimneySmoke_Fallback");
            smokeObj.transform.SetParent(parent, false);
            smokeObj.transform.localPosition = localPos;
            smokeObj.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);

            ParticleSystem psFallback = smokeObj.AddComponent<ParticleSystem>();
            var fbMain = psFallback.main;
            fbMain.playOnAwake = false;
            fbMain.loop = true;
            fbMain.simulationSpace = ParticleSystemSimulationSpace.World;
            fbMain.startLifetime = new ParticleSystem.MinMaxCurve(2.2f, 3.2f);
            fbMain.startSpeed = new ParticleSystem.MinMaxCurve(0.65f, 1.15f);
            fbMain.startSize = new ParticleSystem.MinMaxCurve(0.28f, 0.44f);
            fbMain.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            fbMain.startColor = new ParticleSystem.MinMaxGradient(
                new Color(0.76f, 0.78f, 0.80f, 0.52f),
                new Color(0.58f, 0.60f, 0.63f, 0.42f));
            fbMain.maxParticles = 48;

            var fbEmis = psFallback.emission;
            fbEmis.rateOverTime = 7.5f;

            var fbShape = psFallback.shape;
            fbShape.shapeType = ParticleSystemShapeType.Cone;
            fbShape.radius = 0.09f;
            fbShape.angle = 12f;

            var fbSize = psFallback.sizeOverLifetime;
            fbSize.enabled = true;
            AnimationCurve sizeCurve = new AnimationCurve();
            sizeCurve.AddKey(0f, 0.55f);
            sizeCurve.AddKey(0.45f, 1.35f);
            sizeCurve.AddKey(1f, 2.35f);
            fbSize.size = new ParticleSystem.MinMaxCurve(1f, sizeCurve);

            var fbCol = psFallback.colorOverLifetime;
            fbCol.enabled = true;
            Gradient grad = new Gradient();
            grad.SetKeys(
                new GradientColorKey[] {
                    new GradientColorKey(new Color(0.75f, 0.77f, 0.80f), 0f),
                    new GradientColorKey(new Color(0.86f, 0.88f, 0.90f), 1f)
                },
                new GradientAlphaKey[] {
                    new GradientAlphaKey(0f, 0f),
                    new GradientAlphaKey(0.55f, 0.16f),
                    new GradientAlphaKey(0.32f, 0.72f),
                    new GradientAlphaKey(0f, 1f)
                });
            fbCol.color = new ParticleSystem.MinMaxGradient(grad);

            ParticleSystemRenderer psr = smokeObj.GetComponent<ParticleSystemRenderer>();
            if (psr != null)
            {
                Texture2D puffTex = new Texture2D(64, 64, TextureFormat.RGBA32, false);
                for (int y = 0; y < 64; y++)
                {
                    for (int x = 0; x < 64; x++)
                    {
                        float nx = (x - 31.5f) / 31.5f;
                        float ny = (y - 31.5f) / 31.5f;
                        float d = Mathf.Clamp01(1f - Mathf.Sqrt(nx * nx + ny * ny));
                        float a = d * d * (3f - 2f * d);
                        puffTex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                    }
                }
                puffTex.Apply();

                psr.sharedMaterial = CreateAlphaBlendedParticleMaterial("IR_SmokeFallbackMat", CreateSoftSteamTexture(), Color.white);
            }

            psFallback.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            return psFallback;
        }

        /// <summary>
        /// 为工业洗矿磁选机顶部 5 喷嘴高压喷淋管创建与 Raft 原版风格一致的水花/水雾粒子系统：
        /// 优先从原版 Sprinkler（洒水器）或 MotorWheel（引擎水花）预制体克隆原版水粒子材质与系统，
        /// 显式激活 GameObject、开启 loop 与持续发射率并朝下（-Y）喷淋覆盖磁选转鼓。
        /// </summary>
        private static ParticleSystem CreateVanillaStyleWaterSpray(Transform parent, Vector3 localPos, List<Item_Base> allItems)
        {
            ParticleSystem templateWater = null;
            string sourceLabel = "none";

            if (allItems != null)
            {
                // 1. 优先通过原版 Sprinkler / MotorWheel 组件定位原生水花粒子系统
                for (int i = 0; i < allItems.Count && templateWater == null; i++)
                {
                    Item_Base it = allItems[i];
                    if (it == null || it.settings_buildable == null) continue;
                    Block bp = it.settings_buildable.GetBlockPrefab(0);
                    if (bp == null) continue;

                    Sprinkler spr = bp.GetComponentInChildren<Sprinkler>(true);
                    if (spr != null)
                    {
                        ParticleSystem[] psArr = bp.GetComponentsInChildren<ParticleSystem>(true);
                        if (psArr != null && psArr.Length > 0)
                        {
                            templateWater = psArr[0];
                            sourceLabel = it.UniqueName + "/" + templateWater.name;
                            break;
                        }
                    }
                }

                for (int i = 0; i < allItems.Count && templateWater == null; i++)
                {
                    Item_Base it = allItems[i];
                    if (it == null || it.settings_buildable == null) continue;
                    Block bp = it.settings_buildable.GetBlockPrefab(0);
                    if (bp == null) continue;

                    MotorWheel mw = bp.GetComponentInChildren<MotorWheel>(true);
                    if (mw != null)
                    {
                        ParticleSystem[] psArr = bp.GetComponentsInChildren<ParticleSystem>(true);
                        for (int s = 0; s < psArr.Length; s++)
                        {
                            if (psArr[s] == null) continue;
                            string n = psArr[s].name != null ? psArr[s].name.ToLowerInvariant() : string.Empty;
                            if (n.Contains("water") || n.Contains("splash") || n.Contains("foam"))
                            {
                                templateWater = psArr[s];
                                sourceLabel = it.UniqueName + "/" + templateWater.name;
                                break;
                            }
                        }
                    }
                }
            }

            if (templateWater != null)
            {
                GameObject cloneObj = UnityEngine.Object.Instantiate(templateWater.gameObject, parent, false);
                cloneObj.name = "WasherWaterSpray_VanillaClone";
                cloneObj.SetActive(true);
                cloneObj.transform.localPosition = localPos;
                // Box/Cone 发射方向为局部 +Z，绕 X 轴旋转 +90° 使水流垂直向下喷向磁选转鼓
                cloneObj.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                cloneObj.transform.localScale = Vector3.one;

                ParticleSystem[] allPs = cloneObj.GetComponentsInChildren<ParticleSystem>(true);
                for (int i = 0; i < allPs.Length; i++)
                {
                    allPs[i].gameObject.SetActive(true);
                    var main = allPs[i].main;
                    main.playOnAwake = false;
                    main.loop = true;
                    main.simulationSpace = ParticleSystemSimulationSpace.World;
                    main.startLifetime = new ParticleSystem.MinMaxCurve(0.42f, 0.72f);
                    main.startSpeed = new ParticleSystem.MinMaxCurve(1.4f, 2.4f);
                    main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.16f);
                    main.gravityModifier = 0.65f;
                    main.maxParticles = 96;

                    var emis = allPs[i].emission;
                    emis.enabled = true;
                    emis.rateOverTime = 30f;

                    var shape = allPs[i].shape;
                    shape.enabled = true;
                    shape.shapeType = ParticleSystemShapeType.Box;
                    shape.scale = new Vector3(1.22f, 0.08f, 0.06f);

                    ParticleSystemRenderer r = allPs[i].GetComponent<ParticleSystemRenderer>();
                    if (r != null) r.enabled = true;
                    allPs[i].Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                }

                ParticleSystem rootPs = cloneObj.GetComponent<ParticleSystem>();
                if (rootPs != null)
                {
                    if (IndustrialRaftPlugin.Log != null)
                    {
                        IndustrialRaftPlugin.Log.LogInfo("[IndustrialRaft] Cloned vanilla water spray ParticleSystem from: " + sourceLabel);
                    }
                    return rootPs;
                }
            }

            // Fallback：柔边水花/水雾粒子系统
            GameObject sprayObj = new GameObject("WasherWaterSpray_Fallback");
            sprayObj.transform.SetParent(parent, false);
            sprayObj.transform.localPosition = localPos;
            sprayObj.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            sprayObj.SetActive(true);

            ParticleSystem psFb = sprayObj.AddComponent<ParticleSystem>();
            var fbMain = psFb.main;
            fbMain.playOnAwake = false;
            fbMain.loop = true;
            fbMain.simulationSpace = ParticleSystemSimulationSpace.World;
            fbMain.startLifetime = new ParticleSystem.MinMaxCurve(0.42f, 0.72f);
            fbMain.startSpeed = new ParticleSystem.MinMaxCurve(1.4f, 2.4f);
            fbMain.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.16f);
            fbMain.gravityModifier = 0.65f;
            fbMain.startColor = new ParticleSystem.MinMaxGradient(
                new Color(0.76f, 0.94f, 1.00f, 0.75f),
                new Color(0.55f, 0.86f, 0.96f, 0.55f));
            fbMain.maxParticles = 96;

            var fbEmis = psFb.emission;
            fbEmis.enabled = true;
            fbEmis.rateOverTime = 30f;

            var fbShape = psFb.shape;
            fbShape.enabled = true;
            fbShape.shapeType = ParticleSystemShapeType.Box;
            fbShape.scale = new Vector3(1.22f, 0.08f, 0.06f);

            ParticleSystemRenderer psr = sprayObj.GetComponent<ParticleSystemRenderer>();
            if (psr != null)
            {
                Texture2D dropTex = new Texture2D(32, 32, TextureFormat.RGBA32, false);
                for (int y = 0; y < 32; y++)
                {
                    for (int x = 0; x < 32; x++)
                    {
                        float nx = (x - 15.5f) / 15.5f;
                        float ny = (y - 15.5f) / 15.5f;
                        float d = Mathf.Clamp01(1f - Mathf.Sqrt(nx * nx + ny * ny));
                        dropTex.SetPixel(x, y, new Color(1f, 1f, 1f, d * d));
                    }
                }
                dropTex.Apply();

                psr.sharedMaterial = CreateAlphaBlendedParticleMaterial("IR_WaterDropFallbackMat", dropTex, Color.white);
            }

            psFb.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            return psFb;
        }

        private static Item_Base BuildOreWasherItem(
            List<Item_Base> allItems,
            Item_Base plank,
            Item_Base plastic,
            Item_Base copperIngot,
            Item_Base glass)
        {
            Item_Base item = ScriptableObject.CreateInstance<Item_Base>();
            item.name = PluginInfo.ItemNameOreWasher;
            item.Initialize(PluginInfo.ItemIndexOreWasher, PluginInfo.ItemNameOreWasher, 1);

            InitDefaultEmptySettings(item);

            Sprite icon = ProceduralAssetFactory.CreateOreWasherIcon();
            item.settings_Inventory = new ItemInstance_Inventory(icon, "IR/Item/OreWasher", 5);
            item.settings_Inventory.DisplayName = "工业洗矿磁选机";
            item.settings_Inventory.Description = "3×3 湿法调浆与永磁筒式磁选机组（工作负载 100W，空闲 0W 待机）。将 2 份矿粉经调浆、湿式磁选与脱水刮板洗选为 3 份湿法精矿浆（附带黏土/沙子/金属矿粉副产物，供化学电解槽提纯至 4 倍产出），也可将 2 份沙子水洗淘出 1 份黏土。对准右侧投料口按 E 投料（Shift+E 批量），对准左侧出料区按 E 领取成品。";

            Item_Base templateItem;
            Block template = FindCleanPlaceableTemplate(allItems, out templateItem);
            if (templateItem != null)
            {
                RegisterPlacementTemplate(item.UniqueIndex, templateItem);
            }
            Block customPrefab = CreateOreWasherPrefab(template, item, allItems);

            item.settings_buildable = new ItemInstance_Buildable(customPrefab, true, true, false);
            item.settings_usable = new ItemInstance_Usable(
                "LMB",
                0.2f,
                0,
                true,
                false,
                PlayerAnimation.Index_1_Point,
                PlayerAnimation.None,
                false,
                false,
                false,
                string.Empty);

            Item_Base metalIngot = FindVanillaItem(allItems, "MetalIngot");
            Item_Base circuitBoard = FindVanillaItem(allItems, "CircuitBoard");
            List<CostMultiple> costs = new List<CostMultiple>();
            if (metalIngot != null) costs.Add(new CostMultiple(new Item_Base[] { metalIngot }, 4));
            else if (plank != null) costs.Add(new CostMultiple(new Item_Base[] { plank }, 6));
            if (copperIngot != null) costs.Add(new CostMultiple(new Item_Base[] { copperIngot }, 4));
            if (plastic != null) costs.Add(new CostMultiple(new Item_Base[] { plastic }, 6));
            if (circuitBoard != null) costs.Add(new CostMultiple(new Item_Base[] { circuitBoard }, 1));
            if (glass != null) costs.Add(new CostMultiple(new Item_Base[] { glass }, 2));

            ItemInstance_Recipe recipe = new ItemInstance_Recipe(CraftingCategory.Resources, true, true, string.Empty, 0);
            recipe.NewCost = costs.ToArray();
            item.settings_recipe = recipe;

            return item;
        }

        private static Block CreateOreWasherPrefab(Block template, Item_Base item, List<Item_Base> allItems)
        {
            GameObject rootObj;
            Block block;

            if (template != null)
            {
                rootObj = UnityEngine.Object.Instantiate(template.gameObject, _prefabVault.transform);
                rootObj.name = "IR_Prefab_OreWasher";
                block = rootObj.GetComponent<Block>();
                StripTemplateVisuals(rootObj);
            }
            else
            {
                rootObj = new GameObject("IR_Prefab_OreWasher");
                rootObj.transform.SetParent(_prefabVault.transform, false);
                rootObj.AddComponent<OccupyingComponent>();
                block = rootObj.AddComponent<Block>();
            }

            block.buildableItem = item;
            block.itemToReturnOnDestroy = item;
            block.networkType = NetworkType.None;
            block.networkedBehaviour = null;
            block.networkedIDBehaviour = null;
            block.canBeRemoved = true;
            block.isRotateable = true;
            block.canRotateFreely = false;
            block.perpendicularAxis = Axis.Y;
            block.forceRotationToQuadDirection = false;
            block.rotateAmount = 90f;
            block.snapRotateAmount = 90f;
            block.dpsType = DPS.Floor;

            int overlapLayer;
            StripTemplateColliders(rootObj, block, out overlapLayer);
            EnsureFallbackStability(rootObj, block, rootObj.transform);
            block.colliderPrefab = null;

            GameObject visualRoot = new GameObject("VisualRoot");
            visualRoot.transform.SetParent(rootObj.transform, false);
            visualRoot.transform.localPosition = Vector3.zero;
            visualRoot.transform.localRotation = Quaternion.identity;

            Dictionary<string, Material> matMap = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);
            Material matIron = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_Wash_CastIron", new Color(0.20f, 0.22f, 0.25f, 1f), 0.68f, 0.42f,
                ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.65f, 131, 0.90f);
            Material matSteel = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_Wash_Steel", new Color(0.40f, 0.44f, 0.48f, 1f), 0.72f, 0.48f,
                ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.58f, 239, 1.00f);
            Material matTeal = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_Wash_TealHull", new Color(0.14f, 0.36f, 0.42f, 1f), 0.44f, 0.46f,
                ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.62f, 347, 1.05f);
            Material matStainless = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_Wash_StainlessDrum", new Color(0.76f, 0.80f, 0.85f, 1f), 0.88f, 0.72f,
                ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.36f, 449, 1.35f);
            Material matWood = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_Wash_Wood", new Color(0.46f, 0.31f, 0.19f, 1f), 0.04f, 0.18f,
                ProceduralAssetFactory.WeatheringStyle.WeatheredWood, 0.95f, 619, 1.15f);
            Material matCopper = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_Wash_Copper", new Color(0.84f, 0.46f, 0.20f, 1f), 0.86f, 0.66f,
                ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.36f, 709, 1.30f);
            Material matBrass = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_Wash_Brass", new Color(0.80f, 0.62f, 0.24f, 1f), 0.82f, 0.62f,
                ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.35f, 773, 1.30f);
            Material matCeramic = ProceduralAssetFactory.CreateSolidMaterial("IR_Wash_Ceramic", new Color(0.86f, 0.84f, 0.78f, 1f), 0.05f, 0.72f, Color.black);
            Material matHazard = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_Wash_Hazard", new Color(0.90f, 0.68f, 0.14f, 1f), 0.14f, 0.42f,
                ProceduralAssetFactory.WeatheringStyle.HazardStripes, 0.56f, 829, 1.25f);
            Material matDark = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_Wash_Dark", new Color(0.13f, 0.14f, 0.16f, 1f), 0.42f, 0.40f,
                ProceduralAssetFactory.WeatheringStyle.DarkConsole, 0.50f, 911, 1.35f);
            Material matWarnHV = ProceduralAssetFactory.CreateWarningDecalMaterial("IR_Wash_WarnHV", 0);
            Material matWarnHot = ProceduralAssetFactory.CreateWarningDecalMaterial("IR_Wash_WarnHot", 1);
            Material matMixSlurry = ProceduralAssetFactory.CreateSolidMaterial("IR_Wash_MixSlurry", new Color(0.12f, 0.32f, 0.36f, 1f), 0.10f, 0.82f, Color.black);
            Material matStream = ProceduralAssetFactory.CreateSolidMaterial("IR_Wash_SlurryStream", new Color(0.18f, 0.62f, 0.68f, 1f), 0.10f, 0.84f, new Color(0.14f, 0.52f, 0.60f, 1f));
            Material matBasinFill = ProceduralAssetFactory.CreateSolidMaterial("IR_Wash_BasinFill", new Color(0.20f, 0.34f, 0.38f, 1f), 0.14f, 0.76f, Color.black);
            Material matLed = ProceduralAssetFactory.CreateSolidMaterial("IR_Wash_Led", new Color(0.45f, 0.14f, 0.14f, 1f), 0.05f, 0.85f, Color.black);
            Material matBar = ProceduralAssetFactory.CreateSolidMaterial("IR_Wash_Bar", new Color(0.14f, 0.16f, 0.20f, 1f), 0.05f, 0.80f, Color.black);
            Material matRed = ProceduralAssetFactory.CreateSolidMaterial("IR_Wash_Red", new Color(0.86f, 0.18f, 0.15f, 1f), 0.38f, 0.60f, Color.black);
            Material matBlue = ProceduralAssetFactory.CreateSolidMaterial("IR_Wash_Blue", new Color(0.16f, 0.44f, 0.88f, 1f), 0.38f, 0.60f, Color.black);
            Material matInstGreen = ProceduralAssetFactory.CreateSolidMaterial("IR_Wash_InstGreen", new Color(0.18f, 0.56f, 0.24f, 1f), 0.18f, 0.54f, Color.black);
            Material matInstYellow = ProceduralAssetFactory.CreateSolidMaterial("IR_Wash_InstYellow", new Color(0.88f, 0.68f, 0.12f, 1f), 0.16f, 0.48f, Color.black);

            matMap["Mat_CastIron"] = matIron;
            matMap["Mat_WeatheredSteel"] = matSteel;
            matMap["Mat_TealHull"] = matTeal;
            matMap["Mat_StainlessDrum"] = matStainless;
            matMap["Mat_WoodTrim"] = matWood;
            matMap["Mat_CopperCoil"] = matCopper;
            matMap["Mat_Brass"] = matBrass;
            matMap["Mat_Ceramic"] = matCeramic;
            matMap["Mat_HazardYellow"] = matHazard;
            matMap["Mat_DarkPanel"] = matDark;
            matMap["Mat_WarningHV"] = matWarnHV;
            matMap["Mat_WarningHot"] = matWarnHot;
            matMap["Mat_MixSlurry"] = matMixSlurry;
            matMap["Mat_SlurryStream"] = matStream;
            matMap["Mat_BasinSlurryFill"] = matBasinFill;
            matMap["Mat_StatusLed"] = matLed;
            matMap["Mat_ProgressBar"] = matBar;
            matMap["Mat_RedTerminal"] = matRed;
            matMap["Mat_BlueTerminal"] = matBlue;
            matMap["Mat_InstrumentGreen"] = matInstGreen;
            matMap["Mat_InstrumentYellow"] = matInstYellow;

            Dictionary<string, Renderer> parts = ObjMeshLoader.InstantiateParts(
                "IndustrialRaft.Assets.ore_washer.obj",
                visualRoot.transform,
                matMap,
                matIron);

            Renderer tmpRend;

            // 1. 调浆搅拌桨枢轴（Blender (+1.12, -0.20, 1.60) -> Unity (-1.12, 1.60, +0.20)）
            GameObject agitatorPivot = new GameObject("WasherAgitatorPivot");
            agitatorPivot.transform.SetParent(visualRoot.transform, false);
            agitatorPivot.transform.localPosition = new Vector3(-1.12f, 1.60f, 0.20f);
            agitatorPivot.transform.localRotation = Quaternion.identity;
            if (parts.TryGetValue("Washer_Agitator", out tmpRend) && tmpRend != null)
            {
                tmpRend.transform.SetParent(agitatorPivot.transform, false);
                tmpRend.transform.localPosition = new Vector3(1.12f, -1.60f, -0.20f);
            }

            // 2. 湿式永磁筒式磁选转鼓枢轴（Blender (-0.10, +0.32, 1.88) -> Unity (+0.10, 1.88, -0.32)）
            GameObject drumPivot = new GameObject("WasherMagneticDrumPivot");
            drumPivot.transform.SetParent(visualRoot.transform, false);
            drumPivot.transform.localPosition = new Vector3(0.10f, 1.88f, -0.32f);
            drumPivot.transform.localRotation = Quaternion.identity;
            if (parts.TryGetValue("Washer_MagneticDrum", out tmpRend) && tmpRend != null)
            {
                tmpRend.transform.SetParent(drumPivot.transform, false);
                tmpRend.transform.localPosition = new Vector3(-0.10f, -1.88f, 0.32f);
            }

            // 3. 前置脱水池精矿液位缩放枢轴（Blender (-0.10, -1.05, 0.615) -> Unity (+0.10, 0.615, +1.05)）
            GameObject basinFillPivot = new GameObject("WasherBasinFillPivot");
            basinFillPivot.transform.SetParent(visualRoot.transform, false);
            basinFillPivot.transform.localPosition = new Vector3(0.10f, 0.615f, 1.05f);
            basinFillPivot.transform.localRotation = Quaternion.identity;
            Renderer basinFillRend = null;
            if (parts.TryGetValue("Washer_BasinSlurryFill", out basinFillRend) && basinFillRend != null)
            {
                basinFillRend.transform.SetParent(basinFillPivot.transform, false);
                basinFillRend.transform.localPosition = new Vector3(-0.10f, -0.615f, -1.05f);
                basinFillRend.gameObject.SetActive(false);
            }

            // 4. 往复脱水刮板推送枢轴（沿 Unity +X 向左侧 9 滚筒暂存区推进）
            GameObject scraperPivot = new GameObject("WasherScraperPivot");
            scraperPivot.transform.SetParent(visualRoot.transform, false);
            scraperPivot.transform.localPosition = Vector3.zero;
            scraperPivot.transform.localRotation = Quaternion.identity;
            if (parts.TryGetValue("Washer_ScraperGate", out tmpRend) && tmpRend != null)
            {
                tmpRend.transform.SetParent(scraperPivot.transform, false);
                tmpRend.transform.localPosition = Vector3.zero;
            }

            // 精矿斜槽液流（默认隐藏，仅 Separating 阶段显示）
            Renderer slurryStreamRend = null;
            if (parts.TryGetValue("Washer_SlurryStream", out slurryStreamRend) && slurryStreamRend != null)
            {
                slurryStreamRend.gameObject.SetActive(false);
            }

            // 5. 通用独立物料槽位（IndustrialItemVisuals）：调浆筒原料槽 + 左侧 9 滚筒暂存区 6 格平铺槽
            MeshRenderer inputSlot = IndustrialItemVisuals.CreateSlotVisual(
                "WasherInputItemSlot",
                visualRoot.transform,
                new Vector3(-1.12f, 1.12f, 0.20f),
                Quaternion.identity,
                1.65f);

            MeshRenderer[] stagingSlots = new MeshRenderer[6];
            for (int s = 0; s < stagingSlots.Length; s++)
            {
                float sx = 0.72f + s * 0.24f;
                stagingSlots[s] = IndustrialItemVisuals.CreateSlotVisual(
                    "WasherStagingSlot_" + s,
                    visualRoot.transform,
                    new Vector3(sx, IndustrialItemVisuals.StandardConveyorSurfaceY, 1.05f),
                    Quaternion.identity,
                    1.0f);
            }

            // 6. 原版风格高压喷淋水花粒子（克隆自原版 Sprinkler/MotorWheel，World 空间向下喷向磁选转鼓）
            ParticleSystem steamPS = CreateVanillaStyleWaterSpray(
                visualRoot.transform,
                new Vector3(0.10f, 2.40f, -0.18f),
                allItems);

            Renderer[] progressBars = new Renderer[5];
            for (int i = 0; i < 5; i++)
            {
                if (parts.TryGetValue("Washer_Bar_" + i, out tmpRend))
                {
                    progressBars[i] = tmpRend;
                }
            }

            // 运行时的青蓝色磁选水洗柔光
            GameObject lightObj = new GameObject("WasherWorkLight");
            lightObj.transform.SetParent(rootObj.transform, false);
            lightObj.transform.localPosition = new Vector3(0.10f, 2.05f, 0.25f);
            Light workLight = lightObj.AddComponent<Light>();
            workLight.type = LightType.Point;
            workLight.color = new Color(0.18f, 0.86f, 1.00f, 1f);
            workLight.range = 8.5f;
            workLight.intensity = 0f;
            workLight.shadows = LightShadows.None;
            workLight.enabled = false;
            lightObj.SetActive(false);

            // 精细化多盒组合碰撞体（9 盒贴合底座、调浆筒、右侧进料滑槽、后右泵组、中央磁选机架、后左澄清桶、脱水池、左侧滚筒台及出口、控制台）
            GameObject bodyColObj = new GameObject("WasherBodyColliders");
            bodyColObj.transform.SetParent(rootObj.transform, false);
            bodyColObj.transform.localPosition = Vector3.zero;
            int blockLayer = LayerMask.NameToLayer("Block");
            if (blockLayer >= 0)
            {
                bodyColObj.layer = blockLayer;
            }
            // 1. 3x3 底座平台
            BoxCollider colBase = bodyColObj.AddComponent<BoxCollider>();
            colBase.center = new Vector3(0f, 0.18f, 0f);
            colBase.size = new Vector3(4.20f, 0.36f, 4.20f);
            // 2. 右侧调浆搅拌筒与顶驱电机
            BoxCollider colMixTank = bodyColObj.AddComponent<BoxCollider>();
            colMixTank.center = new Vector3(-1.12f, 1.24f, 0.20f);
            colMixTank.size = new Vector3(1.38f, 1.82f, 1.38f);
            // 3. 右侧外伸标准化进料滑槽与法兰口
            BoxCollider colInletChute = bodyColObj.AddComponent<BoxCollider>();
            colInletChute.center = new Vector3(-1.92f, 0.91f, 0.20f);
            colInletChute.size = new Vector3(0.46f, 0.66f, 0.82f);
            // 4. 后右海水离心泵与压力滤筒
            BoxCollider colPump = bodyColObj.AddComponent<BoxCollider>();
            colPump.center = new Vector3(-1.16f, 0.98f, -1.38f);
            colPump.size = new Vector3(1.38f, 1.28f, 0.92f);
            // 5. 中央高位湿式永磁筒式磁选机架与槽体
            BoxCollider colDrumGantry = bodyColObj.AddComponent<BoxCollider>();
            colDrumGantry.center = new Vector3(0.10f, 1.56f, -0.34f);
            colDrumGantry.size = new Vector3(2.12f, 2.44f, 1.26f);
            // 6. 后左尾矿旋流澄清桶
            BoxCollider colClarifier = bodyColObj.AddComponent<BoxCollider>();
            colClarifier.center = new Vector3(1.42f, 1.18f, -1.30f);
            colClarifier.size = new Vector3(1.16f, 1.66f, 1.16f);
            // 7. 前置脱水浓缩池与刮板龙门
            BoxCollider colBasin = bodyColObj.AddComponent<BoxCollider>();
            colBasin.center = new Vector3(0.10f, 0.78f, 1.05f);
            colBasin.size = new Vector3(1.02f, 0.88f, 0.84f);
            // 8. 左侧 9 滚筒暂存出料台与标准化左出口法兰
            BoxCollider colOutletBed = bodyColObj.AddComponent<BoxCollider>();
            colOutletBed.center = new Vector3(1.36f, 0.82f, 1.05f);
            colOutletBed.size = new Vector3(1.56f, 0.92f, 0.82f);
            // 9. 右前控制台（紧凑贴合柜体，不遮挡仪表与拉闸交互区）
            BoxCollider colConsole = bodyColObj.AddComponent<BoxCollider>();
            colConsole.center = new Vector3(-1.32f, 0.78f, 1.46f);
            colConsole.size = new Vector3(0.56f, 0.88f, 0.34f);

            GameObject overlapObj = new GameObject("WasherOverlapBox");
            overlapObj.transform.SetParent(rootObj.transform, false);
            overlapObj.transform.localPosition = Vector3.zero;
            overlapObj.layer = overlapLayer;
            BoxCollider overlapCol = overlapObj.AddComponent<BoxCollider>();
            overlapCol.isTrigger = true;
            overlapCol.center = new Vector3(0f, 1.35f, 0f);
            overlapCol.size = new Vector3(4.08f, 2.70f, 4.08f);
            overlapObj.AddComponent<AdvancedCollision>();

            IndustrialProcessorNode node = rootObj.AddComponent<IndustrialProcessorNode>();
            node.machineKind = ProcessorMachineKind.OreWasher;
            node.machineTypeId = "WASH";
            node.displayName = "工业洗矿磁选机";
            node.ratedPowerW = 100f;
            if (parts.TryGetValue("Washer_StatusLed", out tmpRend)) node.statusLedRenderer = tmpRend;
            if (parts.TryGetValue("Washer_MixSlurry", out tmpRend))
            {
                node.chamberGlowRenderer = tmpRend;
                node.washerMixSlurryRenderer = tmpRend;
            }
            node.progressBarRenderers = progressBars;
            node.workLight = workLight;
            node.washerAgitatorPivot = agitatorPivot.transform;
            node.washerDrumPivot = drumPivot.transform;
            node.washerBasinFillPivot = basinFillPivot.transform;
            node.washerScraperPivot = scraperPivot.transform;
            node.washerSlurryStreamRenderer = slurryStreamRend;
            node.washerBasinFillRenderer = basinFillRend;
            node.washerInputSlotRenderer = inputSlot;
            node.washerStagingSlotRenderers = stagingSlots;
            node.washerSteamPS = steamPS;

            IndustrialInstrumentAnimator instAnim = rootObj.AddComponent<IndustrialInstrumentAnimator>();
            instAnim.BindFromManifestResource(
                "IndustrialRaft.Assets.ore_washer_instruments.txt",
                visualRoot.transform,
                parts,
                node);
            node.instrumentAnimator = instAnim;

            int interactLayer = LayerMask.NameToLayer("RaycastInteractable");

            // 交互分区 A（右侧调浆筒、进料滑槽与磁选转鼓区）—— 专司 E / Shift+E 投料（与取料区严格零重叠）
            GameObject inputZoneObj = new GameObject("WasherInputInteractZone");
            inputZoneObj.transform.SetParent(rootObj.transform, false);
            inputZoneObj.transform.localPosition = Vector3.zero;
            if (interactLayer >= 0)
            {
                inputZoneObj.layer = interactLayer;
            }
            FurnaceInteractZone inputZone = inputZoneObj.AddComponent<FurnaceInteractZone>();
            inputZone.ownerNode = node;
            inputZone.zoneMode = FurnaceInteractZoneMode.InputOnly;
            RaycastInteractable inputRaycast = inputZoneObj.AddComponent<RaycastInteractable>();
            inputRaycast.InitRaycastables();

            BoxCollider interactInputTank = inputZoneObj.AddComponent<BoxCollider>();
            interactInputTank.isTrigger = true;
            interactInputTank.center = new Vector3(-1.35f, 1.32f, -0.05f);
            interactInputTank.size = new Vector3(1.80f, 1.96f, 1.24f);

            BoxCollider interactInputDrum = inputZoneObj.AddComponent<BoxCollider>();
            interactInputDrum.isTrigger = true;
            interactInputDrum.center = new Vector3(0.10f, 1.92f, -0.35f);
            interactInputDrum.size = new Vector3(2.20f, 1.76f, 1.44f);

            // 交互分区 B（前置脱水浓缩池、刮板区与左侧 9 滚筒出料台）—— 专司 E 键领取成品（Z >= +0.62，与投料区零重叠）
            GameObject outputZoneObj = new GameObject("WasherOutputInteractZone");
            outputZoneObj.transform.SetParent(rootObj.transform, false);
            outputZoneObj.transform.localPosition = Vector3.zero;
            if (interactLayer >= 0)
            {
                outputZoneObj.layer = interactLayer;
            }
            FurnaceInteractZone outputZone = outputZoneObj.AddComponent<FurnaceInteractZone>();
            outputZone.ownerNode = node;
            outputZone.zoneMode = FurnaceInteractZoneMode.OutputOnly;
            RaycastInteractable outputRaycast = outputZoneObj.AddComponent<RaycastInteractable>();
            outputRaycast.InitRaycastables();

            BoxCollider interactOutputBay = outputZoneObj.AddComponent<BoxCollider>();
            interactOutputBay.isTrigger = true;
            interactOutputBay.center = new Vector3(0.88f, 0.90f, 1.14f);
            interactOutputBay.size = new Vector3(2.64f, 1.16f, 1.02f);

            node.interactTriggerObject = inputZoneObj;
            node.secondaryInteractTriggerObject = outputZoneObj;

            block.onoffColliders = new Collider[]
            {
                colBase, colMixTank, colInletChute, colPump, colDrumGantry, colClarifier, colBasin, colOutletBed, colConsole,
                interactInputTank, interactInputDrum, interactOutputBay
            };
            block.blockColliders = new BoxCollider[]
            {
                colBase, colMixTank, colInletChute, colPump, colDrumGantry, colClarifier, colBasin, colOutletBed, colConsole
            };

            OccupyingComponent occ = rootObj.GetComponent<OccupyingComponent>();
            if (occ != null)
            {
                occ.FindRenderers();
            }

            if (IndustrialRaftPlugin.Log != null)
            {
                IndustrialRaftPlugin.Log.LogInfo(string.Format(
                    "[IndustrialRaft] Built OreWasher 3x3 prefab (template={0}, dpsType={1}, meshParts={2})",
                    template != null ? template.name : "none",
                    block.dpsType,
                    parts.Count));
            }

            return block;
        }

        private static Item_Base BuildChemicalElectrolyzerItem(
            List<Item_Base> allItems,
            Item_Base plank,
            Item_Base copperIngot,
            Item_Base glass)
        {
            Item_Base item = ScriptableObject.CreateInstance<Item_Base>();
            item.name = PluginInfo.ItemNameChemicalElectrolyzer;
            item.Initialize(PluginInfo.ItemIndexChemicalElectrolyzer, PluginInfo.ItemNameChemicalElectrolyzer, 1);

            InitDefaultEmptySettings(item);

            Sprite icon = ProceduralAssetFactory.CreateChemicalElectrolyzerIcon();
            item.settings_Inventory = new ItemInstance_Inventory(icon, "IR/Item/ChemicalElectrolyzer", 5);
            item.settings_Inventory.DisplayName = "工业化学电解槽";
            item.settings_Inventory.Description = "3×3 高功率直流电化学精炼与氯碱电解机组（工作负载 180W，空闲 0W 待机）。将 3 份湿法精矿浆经酸浸溶料、阴极电积、桁车吊运与液压剥片精炼为 4 份电解晶/海绵钛（实现 4 倍矿石产出并伴生爆炸粉末/金属矿粉），也可将 4 份沙子配合卤水电解制取爆炸粉末。对准右侧酸浸投料口按 E 投料（Shift+E 批量），对准左侧出料区按 E 领取成品。";

            Item_Base templateItem;
            Block template = FindCleanPlaceableTemplate(allItems, out templateItem);
            if (templateItem != null)
            {
                RegisterPlacementTemplate(item.UniqueIndex, templateItem);
            }
            Block customPrefab = CreateChemicalElectrolyzerPrefab(template, item, allItems);

            item.settings_buildable = new ItemInstance_Buildable(customPrefab, true, true, false);
            item.settings_usable = new ItemInstance_Usable(
                "LMB",
                0.2f,
                0,
                true,
                false,
                PlayerAnimation.Index_1_Point,
                PlayerAnimation.None,
                false,
                false,
                false,
                string.Empty);

            Item_Base metalIngot = FindVanillaItem(allItems, "MetalIngot");
            Item_Base circuitBoard = FindVanillaItem(allItems, "CircuitBoard");
            Item_Base battery = FindVanillaItem(allItems, "Battery");
            List<CostMultiple> costs = new List<CostMultiple>();
            if (metalIngot != null) costs.Add(new CostMultiple(new Item_Base[] { metalIngot }, 6));
            else if (plank != null) costs.Add(new CostMultiple(new Item_Base[] { plank }, 8));
            if (copperIngot != null) costs.Add(new CostMultiple(new Item_Base[] { copperIngot }, 6));
            if (circuitBoard != null) costs.Add(new CostMultiple(new Item_Base[] { circuitBoard }, 2));
            if (glass != null) costs.Add(new CostMultiple(new Item_Base[] { glass }, 4));
            if (battery != null) costs.Add(new CostMultiple(new Item_Base[] { battery }, 1));

            ItemInstance_Recipe recipe = new ItemInstance_Recipe(CraftingCategory.Resources, true, true, string.Empty, 0);
            recipe.NewCost = costs.ToArray();
            item.settings_recipe = recipe;

            return item;
        }

        private static Block CreateChemicalElectrolyzerPrefab(Block template, Item_Base item, List<Item_Base> allItems)
        {
            GameObject rootObj;
            Block block;

            if (template != null)
            {
                rootObj = UnityEngine.Object.Instantiate(template.gameObject, _prefabVault.transform);
                rootObj.name = "IR_Prefab_ChemicalElectrolyzer";
                block = rootObj.GetComponent<Block>();
                StripTemplateVisuals(rootObj);
            }
            else
            {
                rootObj = new GameObject("IR_Prefab_ChemicalElectrolyzer");
                rootObj.transform.SetParent(_prefabVault.transform, false);
                rootObj.AddComponent<OccupyingComponent>();
                block = rootObj.AddComponent<Block>();
            }

            block.buildableItem = item;
            block.itemToReturnOnDestroy = item;
            block.networkType = NetworkType.None;
            block.networkedBehaviour = null;
            block.networkedIDBehaviour = null;
            block.canBeRemoved = true;
            block.isRotateable = true;
            block.canRotateFreely = false;
            block.perpendicularAxis = Axis.Y;
            block.forceRotationToQuadDirection = false;
            block.rotateAmount = 90f;
            block.snapRotateAmount = 90f;
            block.dpsType = DPS.Floor;

            int overlapLayer;
            StripTemplateColliders(rootObj, block, out overlapLayer);
            EnsureFallbackStability(rootObj, block, rootObj.transform);
            block.colliderPrefab = null;

            GameObject visualRoot = new GameObject("VisualRoot");
            visualRoot.transform.SetParent(rootObj.transform, false);
            visualRoot.transform.localPosition = Vector3.zero;
            visualRoot.transform.localRotation = Quaternion.identity;

            Dictionary<string, Material> matMap = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);
            Material matIron = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_Elec_CastIron", new Color(0.19f, 0.21f, 0.25f, 1f), 0.68f, 0.42f,
                ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.60f, 149, 0.90f);
            Material matSteel = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_Elec_Steel", new Color(0.40f, 0.44f, 0.49f, 1f), 0.72f, 0.48f,
                ProceduralAssetFactory.WeatheringStyle.ChemicalTank, 0.58f, 251, 1.00f);
            Material matCobalt = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_Elec_CobaltHull", new Color(0.18f, 0.23f, 0.36f, 1f), 0.46f, 0.46f,
                ProceduralAssetFactory.WeatheringStyle.ChemicalTank, 0.60f, 353, 1.05f);
            Material matStainless = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_Elec_StainlessPlate", new Color(0.76f, 0.80f, 0.86f, 1f), 0.86f, 0.68f,
                ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.36f, 457, 1.35f);
            Material matGraphite = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_Elec_Graphite", new Color(0.15f, 0.16f, 0.19f, 1f), 0.42f, 0.44f,
                ProceduralAssetFactory.WeatheringStyle.DarkConsole, 0.44f, 523, 1.25f);
            Material matWood = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_Elec_Wood", new Color(0.46f, 0.31f, 0.19f, 1f), 0.04f, 0.18f,
                ProceduralAssetFactory.WeatheringStyle.WeatheredWood, 0.95f, 631, 1.15f);
            Material matCopper = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_Elec_Copper", new Color(0.84f, 0.45f, 0.20f, 1f), 0.86f, 0.66f,
                ProceduralAssetFactory.WeatheringStyle.OxidizedCopper, 0.34f, 719, 1.30f);
            Material matBrass = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_Elec_Brass", new Color(0.78f, 0.60f, 0.23f, 1f), 0.82f, 0.62f,
                ProceduralAssetFactory.WeatheringStyle.OxidizedCopper, 0.32f, 787, 1.30f);
            Material matCeramic = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_Elec_Ceramic", new Color(0.86f, 0.84f, 0.78f, 1f), 0.05f, 0.72f,
                ProceduralAssetFactory.WeatheringStyle.WeatheredCeramic, 0.26f, 811, 1.50f);
            Material matHazard = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_Elec_Hazard", new Color(0.90f, 0.68f, 0.14f, 1f), 0.14f, 0.42f,
                ProceduralAssetFactory.WeatheringStyle.HazardStripes, 0.56f, 839, 1.25f);
            Material matDark = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_Elec_Dark", new Color(0.13f, 0.14f, 0.16f, 1f), 0.42f, 0.40f,
                ProceduralAssetFactory.WeatheringStyle.DarkConsole, 0.48f, 919, 1.35f);
            Material matWarnHV = ProceduralAssetFactory.CreateWarningDecalMaterial("IR_Elec_WarnHV", 0);
            Material matWarnHot = ProceduralAssetFactory.CreateWarningDecalMaterial("IR_Elec_WarnHot", 1);
            Material matElectrolyte = ProceduralAssetFactory.CreateSolidMaterial("IR_Elec_Electrolyte", new Color(0.28f, 0.20f, 0.62f, 1f), 0.08f, 0.84f, Color.black);
            Material matCrystalDep = ProceduralAssetFactory.CreateSolidMaterial("IR_Elec_CrystalDeposit", new Color(0.78f, 0.86f, 0.96f, 1f), 0.86f, 0.78f, new Color(0.32f, 0.44f, 0.78f, 1f));
            Material matLed = ProceduralAssetFactory.CreateSolidMaterial("IR_Elec_Led", new Color(0.45f, 0.14f, 0.14f, 1f), 0.05f, 0.85f, Color.black);
            Material matBar = ProceduralAssetFactory.CreateSolidMaterial("IR_Elec_Bar", new Color(0.14f, 0.16f, 0.20f, 1f), 0.05f, 0.80f, Color.black);
            Material matRed = ProceduralAssetFactory.CreateSolidMaterial("IR_Elec_Red", new Color(0.86f, 0.18f, 0.15f, 1f), 0.38f, 0.60f, Color.black);
            Material matBlue = ProceduralAssetFactory.CreateSolidMaterial("IR_Elec_Blue", new Color(0.16f, 0.44f, 0.88f, 1f), 0.38f, 0.60f, Color.black);
            Material matInstGreen = ProceduralAssetFactory.CreateSolidMaterial("IR_Elec_InstGreen", new Color(0.18f, 0.56f, 0.24f, 1f), 0.18f, 0.54f, Color.black);
            Material matInstYellow = ProceduralAssetFactory.CreateSolidMaterial("IR_Elec_InstYellow", new Color(0.88f, 0.68f, 0.12f, 1f), 0.16f, 0.48f, Color.black);

            matMap["Mat_CastIron"] = matIron;
            matMap["Mat_WeatheredSteel"] = matSteel;
            matMap["Mat_CobaltHull"] = matCobalt;
            matMap["Mat_StainlessPlate"] = matStainless;
            matMap["Mat_GraphiteAnode"] = matGraphite;
            matMap["Mat_WoodTrim"] = matWood;
            matMap["Mat_CopperBusbar"] = matCopper;
            matMap["Mat_Brass"] = matBrass;
            matMap["Mat_Ceramic"] = matCeramic;
            matMap["Mat_HazardYellow"] = matHazard;
            matMap["Mat_DarkPanel"] = matDark;
            matMap["Mat_WarningHV"] = matWarnHV;
            matMap["Mat_WarningHot"] = matWarnHot;
            matMap["Mat_ElectrolyteBath"] = matElectrolyte;
            matMap["Mat_CrystalDeposit"] = matCrystalDep;
            matMap["Mat_StatusLed"] = matLed;
            matMap["Mat_ProgressBar"] = matBar;
            matMap["Mat_RedTerminal"] = matRed;
            matMap["Mat_BlueTerminal"] = matBlue;
            matMap["Mat_InstrumentGreen"] = matInstGreen;
            matMap["Mat_InstrumentYellow"] = matInstYellow;

            Dictionary<string, Renderer> parts = ObjMeshLoader.InstantiateParts(
                "IndustrialRaft.Assets.chemical_electrolyzer.obj",
                visualRoot.transform,
                matMap,
                matIron);

            Renderer tmpRend;

            // 1. 顶部龙门桁车平移枢轴（沿 Unity +Z 从电解槽移动 +1.26m 至前置剥片工位）
            GameObject hoistTravelPivot = new GameObject("ElecHoistTravelPivot");
            hoistTravelPivot.transform.SetParent(visualRoot.transform, false);
            hoistTravelPivot.transform.localPosition = Vector3.zero;
            hoistTravelPivot.transform.localRotation = Quaternion.identity;
            if (parts.TryGetValue("Elec_HoistCarriage", out tmpRend) && tmpRend != null)
            {
                tmpRend.transform.SetParent(hoistTravelPivot.transform, false);
                tmpRend.transform.localPosition = Vector3.zero;
            }

            // 2. 阴极板组垂直起吊枢轴（挂在桁车下，沿 Unity +Y 吊升 +0.96m 越过铜母排）
            GameObject cathodeLiftPivot = new GameObject("ElecCathodeLiftPivot");
            cathodeLiftPivot.transform.SetParent(hoistTravelPivot.transform, false);
            cathodeLiftPivot.transform.localPosition = Vector3.zero;
            cathodeLiftPivot.transform.localRotation = Quaternion.identity;
            if (parts.TryGetValue("Elec_CathodeRack", out tmpRend) && tmpRend != null)
            {
                tmpRend.transform.SetParent(cathodeLiftPivot.transform, false);
                tmpRend.transform.localPosition = Vector3.zero;
            }
            Renderer cathodeCrystalsRend = null;
            if (parts.TryGetValue("Elec_CathodeCrystals", out cathodeCrystalsRend) && cathodeCrystalsRend != null)
            {
                cathodeCrystalsRend.transform.SetParent(cathodeLiftPivot.transform, false);
                cathodeCrystalsRend.transform.localPosition = Vector3.zero;
                cathodeCrystalsRend.gameObject.SetActive(false);
            }

            // 3. 前置液压剥片钳枢轴（沿 Unity -Y 下压 -0.22m 刮落阴极电解晶）
            GameObject stripperJawsPivot = new GameObject("ElecStripperJawsPivot");
            stripperJawsPivot.transform.SetParent(visualRoot.transform, false);
            stripperJawsPivot.transform.localPosition = Vector3.zero;
            stripperJawsPivot.transform.localRotation = Quaternion.identity;
            if (parts.TryGetValue("Elec_StripperJaws", out tmpRend) && tmpRend != null)
            {
                tmpRend.transform.SetParent(stripperJawsPivot.transform, false);
                tmpRend.transform.localPosition = Vector3.zero;
            }

            // 4. 5 段前置加工进度灯条
            Renderer[] progressBars = new Renderer[5];
            for (int i = 0; i < 5; i++)
            {
                if (parts.TryGetValue("Elec_Bar_" + i, out tmpRend))
                {
                    progressBars[i] = tmpRend;
                }
            }

            // 5. 复用 IndustrialItemVisuals 独立通用物料槽（右侧酸浸溶料槽原料 + 左侧 9 滚筒暂存区 6 槽成品）
            MeshRenderer inputSlot = IndustrialItemVisuals.CreateSlotVisual(
                "ElecInputItemSlot",
                visualRoot.transform,
                new Vector3(-1.34f, 1.05f, 0.18f),
                Quaternion.identity,
                1.50f);

            MeshRenderer[] stagingSlots = new MeshRenderer[6];
            for (int s = 0; s < 6; s++)
            {
                float sx = 0.72f + s * 0.24f;
                stagingSlots[s] = IndustrialItemVisuals.CreateSlotVisual(
                    "ElecStagingSlot_" + s,
                    visualRoot.transform,
                    new Vector3(sx, IndustrialItemVisuals.StandardConveyorSurfaceY, 1.08f),
                    Quaternion.identity,
                    1.0f);
            }

            // 6. 电解运行时的电浆紫点光源 + 酸雾洗涤塔原版风格排气烟雾粒子（Blender (-1.52, +1.34, 2.86) -> Unity (+1.52, 2.86, -1.34)）
            GameObject lightObj = new GameObject("ElectrolyzerWorkLight");
            lightObj.transform.SetParent(rootObj.transform, false);
            lightObj.transform.localPosition = new Vector3(0.10f, 1.15f, 0.50f);
            Light workLight = lightObj.AddComponent<Light>();
            workLight.type = LightType.Point;
            workLight.color = new Color(0.68f, 0.36f, 1.00f, 1f);
            workLight.range = 6.2f;
            workLight.intensity = 0f;
            workLight.shadows = LightShadows.None;
            workLight.enabled = false;
            lightObj.SetActive(false);

            ParticleSystem mistPS = CreateVanillaStyleChimneySmoke(
                visualRoot.transform,
                new Vector3(1.52f, 2.86f, -1.34f),
                allItems);

            // 7. 多盒紧贴物理碰撞体（覆盖底座、酸浸罐、右侧进料滑槽、整流变压器、电解主槽与龙门架、洗涤塔、剥片工位、9滚筒出料台、控制台）
            GameObject bodyColObj = new GameObject("ElectrolyzerBodyCollider");
            bodyColObj.transform.SetParent(rootObj.transform, false);
            bodyColObj.transform.localPosition = Vector3.zero;
            int blockLayer = LayerMask.NameToLayer("Block");
            if (blockLayer >= 0)
            {
                bodyColObj.layer = blockLayer;
            }
            BoxCollider colBase = bodyColObj.AddComponent<BoxCollider>();
            colBase.center = new Vector3(0f, 0.17f, 0f);
            colBase.size = new Vector3(4.20f, 0.34f, 4.20f);

            BoxCollider colLeachTank = bodyColObj.AddComponent<BoxCollider>();
            colLeachTank.center = new Vector3(-1.34f, 1.12f, 0.18f);
            colLeachTank.size = new Vector3(1.24f, 1.56f, 1.24f);

            BoxCollider colInletChute = bodyColObj.AddComponent<BoxCollider>();
            colInletChute.center = new Vector3(-1.98f, 0.92f, 0.18f);
            colInletChute.size = new Vector3(0.36f, 0.68f, 0.84f);

            BoxCollider colRectifier = bodyColObj.AddComponent<BoxCollider>();
            colRectifier.center = new Vector3(-1.22f, 1.12f, -1.42f);
            colRectifier.size = new Vector3(1.26f, 1.56f, 1.12f);

            BoxCollider colBathAndGantry = bodyColObj.AddComponent<BoxCollider>();
            colBathAndGantry.center = new Vector3(0.10f, 1.60f, -0.18f);
            colBathAndGantry.size = new Vector3(2.04f, 2.52f, 1.54f);

            BoxCollider colScrubber = bodyColObj.AddComponent<BoxCollider>();
            colScrubber.center = new Vector3(1.52f, 1.60f, -1.34f);
            colScrubber.size = new Vector3(1.02f, 2.52f, 1.02f);

            BoxCollider colStripper = bodyColObj.AddComponent<BoxCollider>();
            colStripper.center = new Vector3(0.10f, 0.84f, 1.08f);
            colStripper.size = new Vector3(1.08f, 0.98f, 0.88f);

            BoxCollider colOutletBed = bodyColObj.AddComponent<BoxCollider>();
            colOutletBed.center = new Vector3(1.36f, 0.86f, 1.08f);
            colOutletBed.size = new Vector3(1.54f, 0.92f, 0.86f);

            BoxCollider colConsole = bodyColObj.AddComponent<BoxCollider>();
            colConsole.center = new Vector3(-1.32f, 0.78f, 1.48f);
            colConsole.size = new Vector3(0.56f, 0.88f, 0.34f);

            GameObject overlapObj = new GameObject("ElectrolyzerOverlapBox");
            overlapObj.transform.SetParent(rootObj.transform, false);
            overlapObj.transform.localPosition = Vector3.zero;
            overlapObj.layer = overlapLayer;
            BoxCollider overlapCol = overlapObj.AddComponent<BoxCollider>();
            overlapCol.isTrigger = true;
            overlapCol.center = new Vector3(0f, 1.44f, 0f);
            overlapCol.size = new Vector3(4.08f, 2.88f, 4.08f);
            overlapObj.AddComponent<AdvancedCollision>();

            IndustrialProcessorNode node = rootObj.AddComponent<IndustrialProcessorNode>();
            node.machineKind = ProcessorMachineKind.ChemicalElectrolyzer;
            node.machineTypeId = "ELEC";
            node.displayName = "工业化学电解槽";
            node.ratedPowerW = 180f;
            if (parts.TryGetValue("Elec_StatusLed", out tmpRend)) node.statusLedRenderer = tmpRend;
            if (parts.TryGetValue("Elec_ElectrolyteBath", out tmpRend)) node.chamberGlowRenderer = tmpRend;
            node.progressBarRenderers = progressBars;
            node.workLight = workLight;
            node.elecHoistTravelPivot = hoistTravelPivot.transform;
            node.elecCathodeLiftPivot = cathodeLiftPivot.transform;
            node.elecStripperJawsPivot = stripperJawsPivot.transform;
            node.elecCathodeCrystalsRenderer = cathodeCrystalsRend;
            node.elecInputSlotRenderer = inputSlot;
            node.elecStagingSlotRenderers = stagingSlots;
            node.elecMistPS = mistPS;

            IndustrialInstrumentAnimator instAnim = rootObj.AddComponent<IndustrialInstrumentAnimator>();
            instAnim.BindFromManifestResource(
                "IndustrialRaft.Assets.chemical_electrolyzer_instruments.txt",
                visualRoot.transform,
                parts,
                node);
            node.instrumentAnimator = instAnim;

            int interactLayer = LayerMask.NameToLayer("RaycastInteractable");

            // 交互分区 A（右侧酸浸溶料槽、进料滑槽与中央电解主槽）—— 专司 E / Shift+E 投料（与取料区严格零重叠）
            GameObject inputZoneObj = new GameObject("ElecInputInteractZone");
            inputZoneObj.transform.SetParent(rootObj.transform, false);
            inputZoneObj.transform.localPosition = Vector3.zero;
            if (interactLayer >= 0)
            {
                inputZoneObj.layer = interactLayer;
            }
            FurnaceInteractZone inputZone = inputZoneObj.AddComponent<FurnaceInteractZone>();
            inputZone.ownerNode = node;
            inputZone.zoneMode = FurnaceInteractZoneMode.InputOnly;
            RaycastInteractable inputRaycast = inputZoneObj.AddComponent<RaycastInteractable>();
            inputRaycast.InitRaycastables();

            BoxCollider interactInputLeach = inputZoneObj.AddComponent<BoxCollider>();
            interactInputLeach.isTrigger = true;
            interactInputLeach.center = new Vector3(-1.38f, 1.24f, 0.08f);
            interactInputLeach.size = new Vector3(1.76f, 1.88f, 1.24f);

            BoxCollider interactInputBath = inputZoneObj.AddComponent<BoxCollider>();
            interactInputBath.isTrigger = true;
            interactInputBath.center = new Vector3(0.10f, 1.58f, -0.22f);
            interactInputBath.size = new Vector3(2.16f, 2.28f, 1.44f);

            // 交互分区 B（前置剥片工位与左侧 9 滚筒出料台）—— 专司 E 键领取成品（Z >= +0.63，与投料区零重叠）
            GameObject outputZoneObj = new GameObject("ElecOutputInteractZone");
            outputZoneObj.transform.SetParent(rootObj.transform, false);
            outputZoneObj.transform.localPosition = Vector3.zero;
            if (interactLayer >= 0)
            {
                outputZoneObj.layer = interactLayer;
            }
            FurnaceInteractZone outputZone = outputZoneObj.AddComponent<FurnaceInteractZone>();
            outputZone.ownerNode = node;
            outputZone.zoneMode = FurnaceInteractZoneMode.OutputOnly;
            RaycastInteractable outputRaycast = outputZoneObj.AddComponent<RaycastInteractable>();
            outputRaycast.InitRaycastables();

            BoxCollider interactOutputBay = outputZoneObj.AddComponent<BoxCollider>();
            interactOutputBay.isTrigger = true;
            interactOutputBay.center = new Vector3(0.86f, 0.92f, 1.12f);
            interactOutputBay.size = new Vector3(2.64f, 1.16f, 0.98f);

            node.interactTriggerObject = inputZoneObj;
            node.secondaryInteractTriggerObject = outputZoneObj;

            block.onoffColliders = new Collider[]
            {
                colBase, colLeachTank, colInletChute, colRectifier, colBathAndGantry, colScrubber, colStripper, colOutletBed, colConsole,
                interactInputLeach, interactInputBath, interactOutputBay
            };
            block.blockColliders = new BoxCollider[]
            {
                colBase, colLeachTank, colInletChute, colRectifier, colBathAndGantry, colScrubber, colStripper, colOutletBed, colConsole
            };

            OccupyingComponent occ = rootObj.GetComponent<OccupyingComponent>();
            if (occ != null)
            {
                occ.FindRenderers();
            }

            if (IndustrialRaftPlugin.Log != null)
            {
                IndustrialRaftPlugin.Log.LogInfo(string.Format(
                    "[IndustrialRaft] Built ChemicalElectrolyzer 3x3 prefab (template={0}, dpsType={1}, meshParts={2})",
                    template != null ? template.name : "none",
                    block.dpsType,
                    parts.Count));
            }

            return block;
        }

        private static Item_Base BuildElectricEngineItem(
            List<Item_Base> allItems,
            Item_Base plank,
            Item_Base plastic,
            Item_Base copperIngot)
        {
            Item_Base item = ScriptableObject.CreateInstance<Item_Base>();
            item.name = PluginInfo.ItemNameElectricEngine;
            item.Initialize(PluginInfo.ItemIndexElectricEngine, PluginInfo.ItemNameElectricEngine, 1);

            InitDefaultEmptySettings(item);

            Sprite icon = ProceduralAssetFactory.CreateElectricEngineIcon();
            item.settings_Inventory = new ItemInstance_Inventory(icon, "IR/Item/ElectricEngine", 2);
            item.settings_Inventory.DisplayName = "重型电动推进引擎";
            item.settings_Inventory.Description = "3x3 甲板中央大明轮电动船用引擎（额定 180W，承重 250 地基）。接入电网后按 E 启停，按 R 或扳手左键切换前进/倒船，可与原版引擎叠加推力。";

            Item_Base templateItem;
            Block template = FindCleanPlaceableTemplate(allItems, out templateItem);
            if (templateItem != null)
            {
                RegisterPlacementTemplate(item.UniqueIndex, templateItem);
            }
            Block customPrefab = CreateElectricEnginePrefab(template, item);

            item.settings_buildable = new ItemInstance_Buildable(customPrefab, true, true, false);
            item.settings_usable = new ItemInstance_Usable(
                "LMB",
                0.2f,
                0,
                true,
                false,
                PlayerAnimation.Index_1_Point,
                PlayerAnimation.None,
                false,
                false,
                false,
                string.Empty);

            List<CostMultiple> costs = new List<CostMultiple>();
            if (plank != null) costs.Add(new CostMultiple(new Item_Base[] { plank }, 12));
            if (plastic != null) costs.Add(new CostMultiple(new Item_Base[] { plastic }, 8));
            if (copperIngot != null) costs.Add(new CostMultiple(new Item_Base[] { copperIngot }, 8));

            ItemInstance_Recipe recipe = new ItemInstance_Recipe(CraftingCategory.Resources, true, true, string.Empty, 0);
            recipe.NewCost = costs.ToArray();
            item.settings_recipe = recipe;

            return item;
        }

        private static Block CreateElectricEnginePrefab(Block template, Item_Base item)
        {
            GameObject rootObj;
            Block block;

            if (template != null)
            {
                rootObj = UnityEngine.Object.Instantiate(template.gameObject, _prefabVault.transform);
                rootObj.name = "IR_Prefab_ElectricEngine";
                block = rootObj.GetComponent<Block>();
                StripTemplateVisuals(rootObj);
            }
            else
            {
                rootObj = new GameObject("IR_Prefab_ElectricEngine");
                rootObj.transform.SetParent(_prefabVault.transform, false);
                rootObj.AddComponent<OccupyingComponent>();
                block = rootObj.AddComponent<Block>();
            }

            block.buildableItem = item;
            block.itemToReturnOnDestroy = item;
            block.networkType = NetworkType.None;
            block.networkedBehaviour = null;
            block.networkedIDBehaviour = null;
            block.canBeRemoved = true;
            block.snapsToQuads = true;
            block.isRotateable = true;
            block.canRotateFreely = false;
            block.perpendicularAxis = Axis.Y;
            block.forceRotationToQuadDirection = false;
            block.rotateAmount = 90f;
            block.snapRotateAmount = 90f;
            block.dpsType = DPS.Floor;

            int overlapLayer;
            StripTemplateColliders(rootObj, block, out overlapLayer);
            EnsureFallbackStability(rootObj, block, rootObj.transform);
            block.colliderPrefab = null;

            // Blender OBJ 导出 forward_axis='-Z'，绕 Y 旋转 180° 使引擎正面控制台与接线盒朝向 +Z；
            // 放置锚点位于左侧支撑甲板 (0,0,0)，整机向右偏移 CenterLocalOffset (+1.5m) 让中央大明轮悬伸入水池
            GameObject visualRoot = new GameObject("VisualRoot");
            visualRoot.transform.SetParent(rootObj.transform, false);
            visualRoot.transform.localPosition = ElectricEngineNode.CenterLocalOffset;
            visualRoot.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);

            Dictionary<string, Material> matMap = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);
            Material matWoodFrame = ProceduralAssetFactory.CreateSolidMaterial("IR_EE_WoodFrame", new Color(0.42f, 0.27f, 0.16f, 1f), 0.05f, 0.24f, Color.black);
            Material matWoodPaddle = ProceduralAssetFactory.CreateSolidMaterial("IR_EE_WoodPaddle", new Color(0.54f, 0.36f, 0.20f, 1f), 0.05f, 0.28f, Color.black);
            Material matCastIron = ProceduralAssetFactory.CreateSolidMaterial("IR_EE_CastIron", new Color(0.19f, 0.21f, 0.24f, 1f), 0.72f, 0.45f, Color.black);
            Material matSteel = ProceduralAssetFactory.CreateSolidMaterial("IR_EE_WeatheredSteel", new Color(0.36f, 0.40f, 0.44f, 1f), 0.78f, 0.55f, Color.black);
            Material matTeal = ProceduralAssetFactory.CreateSolidMaterial("IR_EE_EnamelTeal", new Color(0.14f, 0.42f, 0.46f, 1f), 0.28f, 0.65f, Color.black);
            Material matCopper = ProceduralAssetFactory.CreateSolidMaterial("IR_EE_CopperCoil", new Color(0.82f, 0.45f, 0.20f, 1f), 0.85f, 0.68f, Color.black);
            Material matBrass = ProceduralAssetFactory.CreateSolidMaterial("IR_EE_Brass", new Color(0.80f, 0.62f, 0.24f, 1f), 0.84f, 0.68f, Color.black);
            Material matHazard = ProceduralAssetFactory.CreateSolidMaterial("IR_EE_HazardYellow", new Color(0.92f, 0.70f, 0.14f, 1f), 0.15f, 0.48f, Color.black);
            Material matRed = ProceduralAssetFactory.CreateSolidMaterial("IR_EE_RedPaint", new Color(0.82f, 0.18f, 0.15f, 1f), 0.25f, 0.58f, Color.black);
            Material matBlue = ProceduralAssetFactory.CreateSolidMaterial("IR_EE_BlueTerminal", new Color(0.16f, 0.44f, 0.88f, 1f), 0.35f, 0.60f, Color.black);
            Material matGauge = ProceduralAssetFactory.CreateSolidMaterial("IR_EE_GaugeDial", new Color(0.92f, 0.90f, 0.82f, 1f), 0.05f, 0.75f, Color.black);
            Material matLed = ProceduralAssetFactory.CreateSolidMaterial("IR_EE_IndicatorLed", new Color(0.55f, 0.14f, 0.14f, 1f), 0.10f, 0.85f, new Color(0.16f, 0.04f, 0.04f, 1f));

            matMap["Mat_WoodFrame"] = matWoodFrame;
            matMap["Mat_WoodPaddle"] = matWoodPaddle;
            matMap["Mat_CastIron"] = matCastIron;
            matMap["Mat_WeatheredSteel"] = matSteel;
            matMap["Mat_EnamelTeal"] = matTeal;
            matMap["Mat_CopperCoil"] = matCopper;
            matMap["Mat_Brass"] = matBrass;
            matMap["Mat_HazardYellow"] = matHazard;
            matMap["Mat_RedPaint"] = matRed;
            matMap["Mat_BlueTerminal"] = matBlue;
            matMap["Mat_GaugeDial"] = matGauge;
            matMap["Mat_IndicatorLed"] = matLed;

            Dictionary<string, Renderer> parts = ObjMeshLoader.InstantiateParts(
                "IndustrialRaft.Assets.electric_engine.obj",
                visualRoot.transform,
                matMap,
                matCastIron);

            // 为 OBJ 静态世界顶点创建动画枢轴（VisualRoot 本地空间中 Blender (X,Y,Z) -> (-X, Z, -Y)）
            GameObject paddlePivot = new GameObject("PaddleWheelPivot");
            paddlePivot.transform.SetParent(visualRoot.transform, false);
            paddlePivot.transform.localPosition = new Vector3(0f, 0.74f, 0f);
            paddlePivot.transform.localRotation = Quaternion.identity;

            Renderer tmpRend;
            if (parts.TryGetValue("Engine_PaddleWheel_Metal", out tmpRend) && tmpRend != null)
            {
                tmpRend.transform.SetParent(paddlePivot.transform, false);
                tmpRend.transform.localPosition = new Vector3(0f, -0.74f, 0f);
            }
            if (parts.TryGetValue("Engine_PaddleWheel_Blades", out tmpRend) && tmpRend != null)
            {
                tmpRend.transform.SetParent(paddlePivot.transform, false);
                tmpRend.transform.localPosition = new Vector3(0f, -0.74f, 0f);
            }
            if (parts.TryGetValue("Engine_BullGears", out tmpRend) && tmpRend != null)
            {
                tmpRend.transform.SetParent(paddlePivot.transform, false);
                tmpRend.transform.localPosition = new Vector3(0f, -0.74f, 0f);
            }

            // 小齿轮与水平驱动轴枢轴（Blender (0, -0.515, 0.74) -> VisualRoot (0, 0.74, +0.515)）
            GameObject pinionPivot = new GameObject("PinionGearPivot");
            pinionPivot.transform.SetParent(visualRoot.transform, false);
            pinionPivot.transform.localPosition = new Vector3(0f, 0.74f, 0.515f);
            pinionPivot.transform.localRotation = Quaternion.identity;
            if (parts.TryGetValue("Engine_PinionGears", out tmpRend) && tmpRend != null)
            {
                tmpRend.transform.SetParent(pinionPivot.transform, false);
                tmpRend.transform.localPosition = new Vector3(0f, -0.74f, -0.515f);
            }

            GameObject throttlePivot = new GameObject("ThrottleLeverPivot");
            throttlePivot.transform.SetParent(visualRoot.transform, false);
            throttlePivot.transform.localPosition = new Vector3(1.80f, 1.10f, -1.24f);
            throttlePivot.transform.localRotation = Quaternion.identity;
            if (parts.TryGetValue("Engine_ThrottleLever", out tmpRend) && tmpRend != null)
            {
                tmpRend.transform.SetParent(throttlePivot.transform, false);
                tmpRend.transform.localPosition = new Vector3(-1.80f, -1.10f, 1.24f);
            }

            GameObject dirPivot = new GameObject("DirectionLeverPivot");
            dirPivot.transform.SetParent(visualRoot.transform, false);
            dirPivot.transform.localPosition = new Vector3(1.36f, 1.10f, -1.24f);
            dirPivot.transform.localRotation = Quaternion.identity;
            if (parts.TryGetValue("Engine_DirectionLever", out tmpRend) && tmpRend != null)
            {
                tmpRend.transform.SetParent(dirPivot.transform, false);
                tmpRend.transform.localPosition = new Vector3(-1.36f, -1.10f, 1.24f);
            }

            // 正向推力方向指示箭头（位于前甲板桥面，严格指向 rootObj.transform.forward / +Z，放置预览与实机均可见）
            CreateEngineDirectionArrow(rootObj.transform, ElectricEngineNode.CenterLocalOffset + new Vector3(0f, 0.115f, 1.78f), matHazard);

            // 分段低干涉物理碰撞体（左/右电机舱、前/后甲板桥、中央明轮罩）
            GameObject bodyColObj = new GameObject("EngineBodyCollider");
            bodyColObj.transform.SetParent(rootObj.transform, false);
            bodyColObj.transform.localPosition = ElectricEngineNode.CenterLocalOffset;
            int blockLayer = LayerMask.NameToLayer("Block");
            if (blockLayer >= 0)
            {
                bodyColObj.layer = blockLayer;
            }

            BoxCollider leftPodCol = bodyColObj.AddComponent<BoxCollider>();
            leftPodCol.center = new Vector3(-1.62f, 0.56f, 0f);
            leftPodCol.size = new Vector3(1.06f, 1.12f, 4.30f);

            BoxCollider rightPodCol = bodyColObj.AddComponent<BoxCollider>();
            rightPodCol.center = new Vector3(1.62f, 0.56f, 0f);
            rightPodCol.size = new Vector3(1.06f, 1.12f, 4.30f);

            BoxCollider foreBridgeCol = bodyColObj.AddComponent<BoxCollider>();
            foreBridgeCol.center = new Vector3(0f, 0.14f, 1.72f);
            foreBridgeCol.size = new Vector3(2.20f, 0.28f, 0.96f);

            BoxCollider aftBridgeCol = bodyColObj.AddComponent<BoxCollider>();
            aftBridgeCol.center = new Vector3(0f, 0.14f, -1.72f);
            aftBridgeCol.size = new Vector3(2.20f, 0.28f, 0.96f);

            BoxCollider wheelGuardCol = bodyColObj.AddComponent<BoxCollider>();
            wheelGuardCol.center = new Vector3(0f, 0.88f, 0f);
            wheelGuardCol.size = new Vector3(1.96f, 1.30f, 1.96f);

            // 放置重叠检测盒（略内缩于 4.5m，允许相邻地块紧贴放置甲板电缆或墙体）
            GameObject overlapObj = new GameObject("EngineOverlapBox");
            overlapObj.transform.SetParent(rootObj.transform, false);
            overlapObj.transform.localPosition = ElectricEngineNode.CenterLocalOffset;
            overlapObj.layer = overlapLayer;
            BoxCollider overlapCol = overlapObj.AddComponent<BoxCollider>();
            overlapCol.isTrigger = true;
            overlapCol.center = new Vector3(0f, 0.55f, 0f);
            overlapCol.size = new Vector3(4.10f, 1.10f, 4.10f);
            overlapObj.AddComponent<AdvancedCollision>();

            ElectricEngineNode engineNode = rootObj.AddComponent<ElectricEngineNode>();
            engineNode.paddleWheelPivot = paddlePivot.transform;
            engineNode.pinionGearPivot = pinionPivot.transform;
            engineNode.throttleLeverPivot = throttlePivot.transform;
            engineNode.directionLeverPivot = dirPivot.transform;
            if (parts.TryGetValue("Engine_IndicatorLed", out tmpRend)) engineNode.indicatorRenderer = tmpRend;

            RaycastInteractable raycast = rootObj.GetComponent<RaycastInteractable>();
            if (raycast == null)
            {
                raycast = rootObj.AddComponent<RaycastInteractable>();
            }
            raycast.InitRaycastables();

            GameObject interactObj = new GameObject("EngineInteractTrigger");
            interactObj.transform.SetParent(rootObj.transform, false);
            interactObj.transform.localPosition = ElectricEngineNode.CenterLocalOffset;
            int interactLayer = LayerMask.NameToLayer("RaycastInteractable");
            if (interactLayer >= 0)
            {
                interactObj.layer = interactLayer;
            }
            BoxCollider interactCol = interactObj.AddComponent<BoxCollider>();
            interactCol.isTrigger = true;
            interactCol.center = new Vector3(0f, 0.85f, 0f);
            interactCol.size = new Vector3(4.35f, 1.70f, 4.35f);
            RaycastInteractable_Redirect redirect = interactObj.AddComponent<RaycastInteractable_Redirect>();
            redirect.SetRaycastInteractableTarget(raycast);
            engineNode.interactTriggerObject = interactObj;

            block.onoffColliders = new Collider[] { leftPodCol, rightPodCol, foreBridgeCol, aftBridgeCol, wheelGuardCol, interactCol };
            block.blockColliders = new BoxCollider[] { leftPodCol, rightPodCol, foreBridgeCol, aftBridgeCol, wheelGuardCol };

            OccupyingComponent occ = rootObj.GetComponent<OccupyingComponent>();
            if (occ != null)
            {
                occ.FindRenderers();
            }

            if (IndustrialRaftPlugin.Log != null)
            {
                IndustrialRaftPlugin.Log.LogInfo(string.Format(
                    "[IndustrialRaft] Built ElectricEngine prefab (template={0}, dpsType={1}, meshParts={2})",
                    template != null ? template.name : "none",
                    block.dpsType,
                    parts.Count));
            }

            return block;
        }

        private static void CreateEngineDirectionArrow(Transform parent, Vector3 localPos, Material arrowMat)
        {
            GameObject arrowRoot = new GameObject("ForwardDirectionArrow");
            arrowRoot.transform.SetParent(parent, false);
            arrowRoot.transform.localPosition = localPos;
            arrowRoot.transform.localRotation = Quaternion.identity;

            // 箭杆（沿 +Z 指向引擎正前方）
            GameObject shaft = GameObject.CreatePrimitive(PrimitiveType.Cube);
            shaft.name = "ArrowShaft";
            shaft.transform.SetParent(arrowRoot.transform, false);
            shaft.transform.localPosition = new Vector3(0f, 0f, -0.06f);
            shaft.transform.localScale = new Vector3(0.11f, 0.025f, 0.36f);
            UnityEngine.Object.Destroy(shaft.GetComponent<Collider>());
            Renderer shaftRend = shaft.GetComponent<Renderer>();
            if (shaftRend != null && arrowMat != null) shaftRend.sharedMaterial = arrowMat;

            // 左侧斜翼（汇合于 +Z 尖端）
            GameObject leftWing = GameObject.CreatePrimitive(PrimitiveType.Cube);
            leftWing.name = "ArrowWingLeft";
            leftWing.transform.SetParent(arrowRoot.transform, false);
            leftWing.transform.localPosition = new Vector3(-0.11f, 0f, 0.13f);
            leftWing.transform.localRotation = Quaternion.Euler(0f, 45f, 0f);
            leftWing.transform.localScale = new Vector3(0.095f, 0.025f, 0.30f);
            UnityEngine.Object.Destroy(leftWing.GetComponent<Collider>());
            Renderer leftRend = leftWing.GetComponent<Renderer>();
            if (leftRend != null && arrowMat != null) leftRend.sharedMaterial = arrowMat;

            // 右侧斜翼（汇合于 +Z 尖端）
            GameObject rightWing = GameObject.CreatePrimitive(PrimitiveType.Cube);
            rightWing.name = "ArrowWingRight";
            rightWing.transform.SetParent(arrowRoot.transform, false);
            rightWing.transform.localPosition = new Vector3(0.11f, 0f, 0.13f);
            rightWing.transform.localRotation = Quaternion.Euler(0f, -45f, 0f);
            rightWing.transform.localScale = new Vector3(0.095f, 0.025f, 0.30f);
            UnityEngine.Object.Destroy(rightWing.GetComponent<Collider>());
            Renderer rightRend = rightWing.GetComponent<Renderer>();
            if (rightRend != null && arrowMat != null) rightRend.sharedMaterial = arrowMat;
        }

        private static Quaternion GetSurfaceUpRotationForAxis(Axis axis)
        {
            switch (axis)
            {
                case Axis.Y:
                    return Quaternion.identity;
                case Axis.NY:
                    return Quaternion.Euler(180f, 0f, 0f);
                case Axis.Z:
                    return Quaternion.FromToRotation(Vector3.up, Vector3.forward);
                case Axis.NZ:
                    return Quaternion.FromToRotation(Vector3.up, Vector3.back);
                case Axis.X:
                    return Quaternion.FromToRotation(Vector3.up, Vector3.right);
                case Axis.NX:
                    return Quaternion.FromToRotation(Vector3.up, Vector3.left);
                default:
                    return Quaternion.identity;
            }
        }

        private static Block CreateDeckCablePrefab(Block template, Item_Base item, DPS targetDps)
        {
            GameObject rootObj;
            Block block;

            if (template != null)
            {
                rootObj = UnityEngine.Object.Instantiate(template.gameObject, _prefabVault.transform);
                rootObj.name = targetDps == DPS.Wall ? "IR_Prefab_WallCable" : "IR_Prefab_DeckCable";
                block = rootObj.GetComponent<Block>();
                StripTemplateVisuals(rootObj);
            }
            else
            {
                rootObj = new GameObject(targetDps == DPS.Wall ? "IR_Prefab_WallCable" : "IR_Prefab_DeckCable");
                rootObj.transform.SetParent(_prefabVault.transform, false);
                rootObj.AddComponent<OccupyingComponent>();
                block = rootObj.AddComponent<Block>();
            }

            block.buildableItem = item;
            block.itemToReturnOnDestroy = item;
            block.networkType = NetworkType.None;
            block.networkedBehaviour = null;
            block.networkedIDBehaviour = null;
            block.canBeRemoved = true;
            // 地板电缆吸附 1.5m 网格保持规整，墙面电缆保留自由定位便于沿墙走线
            block.snapsToQuads = (targetDps == DPS.Floor);
            block.isRotateable = false;
            block.canRotateFreely = false;
            block.dpsType = targetDps;

            int overlapLayer;
            StripTemplateColliders(rootObj, block, out overlapLayer);

            // 保持模板原有 perpendicularAxis（以免破坏 StableComponent / GizmoBox），用子级 SurfaceFrame 对齐表面法线
            GameObject surfaceFrame = new GameObject("SurfaceFrame");
            surfaceFrame.transform.SetParent(rootObj.transform, false);
            surfaceFrame.transform.localPosition = Vector3.zero;
            surfaceFrame.transform.localRotation = (targetDps == DPS.Wall)
                ? GetSurfaceUpRotationForAxis(block.perpendicularAxis)
                : Quaternion.identity;

            // 确保断绝原版小方桌 colliderPrefab 后依然保留有效稳定性检测
            EnsureFallbackStability(rootObj, block, surfaceFrame.transform);
            block.colliderPrefab = null;

            Material boxMat = ProceduralAssetFactory.CreateSolidMaterial("IR_DeckCable_Box", new Color(0.18f, 0.20f, 0.24f, 1f), 0.55f, 0.45f, Color.black);
            Material cableMat = ProceduralAssetFactory.CreateSolidMaterial("IR_DeckCable_Rubber", new Color(0.09f, 0.10f, 0.11f, 1f), 0.10f, 0.35f, Color.black);
            Material clampMat = ProceduralAssetFactory.CreateSolidMaterial("IR_DeckCable_Clamp", new Color(0.58f, 0.62f, 0.66f, 1f), 0.78f, 0.62f, Color.black);
            Material ledMat = ProceduralAssetFactory.CreateSolidMaterial("IR_DeckCable_Led", new Color(0.60f, 0.14f, 0.14f, 1f), 0.10f, 0.80f, new Color(0.25f, 0.05f, 0.05f, 1f));

            // 压低版接线盒（总高仅 3.8cm，紧贴表面，仅在首尾/分支/接有连接头时显示）
            GameObject junctionBoxRoot = new GameObject("JunctionBoxRoot");
            junctionBoxRoot.transform.SetParent(surfaceFrame.transform, false);
            junctionBoxRoot.transform.localPosition = Vector3.zero;

            CreateVisualPart("BaseFlange", PrimitiveType.Cube, junctionBoxRoot.transform,
                new Vector3(0f, 0.006f, 0f), new Vector3(0.21f, 0.012f, 0.21f), Quaternion.identity, clampMat);
            CreateVisualPart("JunctionBox", PrimitiveType.Cube, junctionBoxRoot.transform,
                new Vector3(0f, 0.022f, 0f), new Vector3(0.145f, 0.032f, 0.145f), Quaternion.identity, boxMat);
            CreateVisualPart("TopGland", PrimitiveType.Cylinder, junctionBoxRoot.transform,
                new Vector3(0f, 0.041f, 0f), new Vector3(0.046f, 0.008f, 0.046f), Quaternion.identity, cableMat);
            GameObject ledObj = CreateVisualPart("PowerIndicator", PrimitiveType.Cube, junctionBoxRoot.transform,
                new Vector3(0.042f, 0.040f, 0.042f), new Vector3(0.032f, 0.008f, 0.032f), Quaternion.identity, ledMat);

            // 90° 拐角紧凑圆角弯头（默认隐藏，在中间拐角处替代大方块接线盒）
            GameObject elbowJoint = CreateVisualPart("ElbowJoint", PrimitiveType.Sphere, surfaceFrame.transform,
                new Vector3(0f, DeckCableNode.CableCenterHeight, 0f),
                new Vector3(0.036f, 0.036f, 0.036f),
                Quaternion.identity,
                cableMat);
            elbowJoint.SetActive(false);

            // 1. 仅 3.8cm 高的 Block 层主碰撞体（精确控制 X 移除与物理高度，绝不把物品顶到半空）
            GameObject bodyColObj = new GameObject("CableBodyCollider");
            bodyColObj.transform.SetParent(surfaceFrame.transform, false);
            bodyColObj.transform.localPosition = Vector3.zero;
            int blockLayer = LayerMask.NameToLayer("Block");
            if (blockLayer >= 0)
            {
                bodyColObj.layer = blockLayer;
            }
            BoxCollider mainCollider = bodyColObj.AddComponent<BoxCollider>();
            mainCollider.center = new Vector3(0f, 0.019f, 0f);
            mainCollider.size = new Vector3(0.20f, 0.038f, 0.20f);

            // 2. 仅 4cm 高的放置重叠检测盒（替代模板原本近 1m 高的小方桌 AdvancedCollision）
            GameObject overlapObj = new GameObject("CableOverlapBox");
            overlapObj.transform.SetParent(surfaceFrame.transform, false);
            overlapObj.transform.localPosition = Vector3.zero;
            overlapObj.layer = overlapLayer;
            BoxCollider overlapCol = overlapObj.AddComponent<BoxCollider>();
            overlapCol.isTrigger = true;
            overlapCol.center = new Vector3(0f, 0.020f, 0f);
            overlapCol.size = new Vector3(0.20f, 0.040f, 0.20f);
            overlapObj.AddComponent<AdvancedCollision>();

            // 3. 仅 4.8cm 高的独立交互触发器（供电缆连接头射线瞄准）
            GameObject interactObj = new GameObject("CableInteractTrigger");
            interactObj.transform.SetParent(surfaceFrame.transform, false);
            interactObj.transform.localPosition = Vector3.zero;
            int interactLayer = LayerMask.NameToLayer("RaycastInteractable");
            if (interactLayer >= 0)
            {
                interactObj.layer = interactLayer;
            }
            BoxCollider interactCol = interactObj.AddComponent<BoxCollider>();
            interactCol.isTrigger = true;
            interactCol.center = new Vector3(0f, 0.024f, 0f);
            interactCol.size = new Vector3(0.24f, 0.048f, 0.24f);

            block.onoffColliders = new Collider[] { mainCollider, interactCol };
            block.blockColliders = new BoxCollider[] { mainCollider };

            DeckCableNode cableNode = rootObj.AddComponent<DeckCableNode>();
            cableNode.surfaceFrame = surfaceFrame.transform;
            cableNode.junctionBoxRoot = junctionBoxRoot;
            cableNode.elbowJoint = elbowJoint;
            cableNode.indicatorRenderer = ledObj.GetComponent<Renderer>();
            cableNode.interactTriggerObject = interactObj;

            RaycastInteractable cableRaycast = rootObj.GetComponent<RaycastInteractable>();
            if (cableRaycast == null)
            {
                cableRaycast = rootObj.AddComponent<RaycastInteractable>();
            }
            cableRaycast.InitRaycastables();

            RaycastInteractable_Redirect cableRedirect = interactObj.AddComponent<RaycastInteractable_Redirect>();
            cableRedirect.SetRaycastInteractableTarget(cableRaycast);

            OccupyingComponent occ = rootObj.GetComponent<OccupyingComponent>();
            if (occ != null)
            {
                occ.FindRenderers();
            }

            if (IndustrialRaftPlugin.Log != null)
            {
                IndustrialRaftPlugin.Log.LogInfo(string.Format(
                    "[IndustrialRaft] Built Cable prefab (dps={0}, template={1}, perpAxis={2})",
                    targetDps,
                    template != null ? template.name : "none",
                    block.perpendicularAxis));
            }

            return block;
        }

        private static Block CreatePrototypeGeneratorPrefab(Block template, Item_Base item)
        {
            GameObject rootObj;
            Block block;

            if (template != null)
            {
                rootObj = UnityEngine.Object.Instantiate(template.gameObject, _prefabVault.transform);
                rootObj.name = "IR_Prefab_PrototypeGenerator";
                block = rootObj.GetComponent<Block>();
                StripTemplateVisuals(rootObj);
            }
            else
            {
                rootObj = new GameObject("IR_Prefab_PrototypeGenerator");
                rootObj.transform.SetParent(_prefabVault.transform, false);
                rootObj.AddComponent<OccupyingComponent>();
                block = rootObj.AddComponent<Block>();
            }

            block.buildableItem = item;
            block.itemToReturnOnDestroy = item;
            block.networkType = NetworkType.None;
            block.networkedBehaviour = null;
            block.networkedIDBehaviour = null;
            block.canBeRemoved = true;
            block.isRotateable = true;
            block.canRotateFreely = false;
            block.rotateAmount = 90f;
            // 必须设为 DPS.Floor，否则瞄准木筏地板/地基（DPS.Floor）时 GetBlockPrefab 会返回 null 导致虚影隐藏且无法放置
            block.dpsType = DPS.Floor;

            int genOverlapLayer;
            StripTemplateColliders(rootObj, block, out genOverlapLayer);
            EnsureFallbackStability(rootObj, block, rootObj.transform);
            block.colliderPrefab = null;

            // 构建工业原型电机多部件模型与动画节点
            GameObject visualRoot = new GameObject("VisualRoot");
            visualRoot.transform.SetParent(rootObj.transform, false);
            visualRoot.transform.localPosition = Vector3.zero;

            Material baseMat = ProceduralAssetFactory.CreateSolidMaterial("IR_Mat_Base", new Color(0.20f, 0.23f, 0.27f, 1f), 0.55f, 0.45f, Color.black);
            Material bodyMat = ProceduralAssetFactory.CreateSolidMaterial("IR_Mat_Body", new Color(0.24f, 0.44f, 0.58f, 1f), 0.45f, 0.55f, Color.black);
            Material rotorMat = ProceduralAssetFactory.CreateSolidMaterial("IR_Mat_Rotor", new Color(0.95f, 0.62f, 0.12f, 1f), 0.65f, 0.60f, Color.black);
            Material pistonMat = ProceduralAssetFactory.CreateSolidMaterial("IR_Mat_Piston", new Color(0.78f, 0.82f, 0.86f, 1f), 0.75f, 0.70f, Color.black);
            Material ledMat = ProceduralAssetFactory.CreateSolidMaterial("IR_Mat_Led", new Color(0.18f, 0.96f, 0.44f, 1f), 0.10f, 0.85f, new Color(0.18f, 0.96f, 0.44f, 1f));

            // 1. 底座
            CreateVisualPart("BasePlate", PrimitiveType.Cube, visualRoot.transform,
                new Vector3(0f, 0.08f, 0f), new Vector3(1.15f, 0.16f, 1.15f), Quaternion.identity, baseMat);

            // 2. 主机箱
            CreateVisualPart("MainHousing", PrimitiveType.Cube, visualRoot.transform,
                new Vector3(0f, 0.52f, 0f), new Vector3(0.86f, 0.72f, 0.86f), Quaternion.identity, bodyMat);

            // 3. 旋转转子（安装在正面，围绕局部 Z 轴高速旋转）
            GameObject rotorPivot = new GameObject("RotorPivot");
            rotorPivot.transform.SetParent(visualRoot.transform, false);
            rotorPivot.transform.localPosition = new Vector3(0f, 0.54f, 0.48f);

            CreateVisualPart("RotorHub", PrimitiveType.Cylinder, rotorPivot.transform,
                Vector3.zero, new Vector3(0.24f, 0.08f, 0.24f), Quaternion.Euler(90f, 0f, 0f), baseMat);

            CreateVisualPart("RotorBladeHorizontal", PrimitiveType.Cube, rotorPivot.transform,
                Vector3.zero, new Vector3(0.68f, 0.12f, 0.06f), Quaternion.identity, rotorMat);

            CreateVisualPart("RotorBladeVertical", PrimitiveType.Cube, rotorPivot.transform,
                Vector3.zero, new Vector3(0.12f, 0.68f, 0.06f), Quaternion.identity, rotorMat);

            // 4. 顶部往复活塞
            GameObject pistonPivot = new GameObject("PistonPivot");
            pistonPivot.transform.SetParent(visualRoot.transform, false);
            pistonPivot.transform.localPosition = new Vector3(0f, 1.02f, 0f);

            CreateVisualPart("PistonRod", PrimitiveType.Cylinder, pistonPivot.transform,
                Vector3.zero, new Vector3(0.16f, 0.24f, 0.16f), Quaternion.identity, pistonMat);

            CreateVisualPart("PistonCap", PrimitiveType.Cube, pistonPivot.transform,
                new Vector3(0f, 0.24f, 0f), new Vector3(0.46f, 0.10f, 0.46f), Quaternion.identity, rotorMat);

            // 5. 运行状态指示灯
            GameObject ledObj = CreateVisualPart("StatusIndicator", PrimitiveType.Sphere, visualRoot.transform,
                new Vector3(0.32f, 0.94f, 0.32f), new Vector3(0.16f, 0.16f, 0.16f), Quaternion.identity, ledMat);

            // 配置交互与主物理碰撞体（位于 Block 层，与电机本体尺寸一致）
            GameObject genBodyObj = new GameObject("GeneratorBodyCollider");
            genBodyObj.transform.SetParent(rootObj.transform, false);
            genBodyObj.transform.localPosition = Vector3.zero;
            int genBlockLayer = LayerMask.NameToLayer("Block");
            if (genBlockLayer >= 0)
            {
                genBodyObj.layer = genBlockLayer;
            }
            BoxCollider mainCollider = genBodyObj.AddComponent<BoxCollider>();
            mainCollider.center = new Vector3(0f, 0.62f, 0f);
            mainCollider.size = new Vector3(1.10f, 1.24f, 1.10f);

            GameObject genOverlapObj = new GameObject("GeneratorOverlapBox");
            genOverlapObj.transform.SetParent(rootObj.transform, false);
            genOverlapObj.transform.localPosition = Vector3.zero;
            genOverlapObj.layer = genOverlapLayer;
            BoxCollider genOverlapCol = genOverlapObj.AddComponent<BoxCollider>();
            genOverlapCol.isTrigger = true;
            genOverlapCol.center = new Vector3(0f, 0.62f, 0f);
            genOverlapCol.size = new Vector3(1.10f, 1.24f, 1.10f);
            genOverlapObj.AddComponent<AdvancedCollision>();

            // 挂载动画与射线交互组件
            PrototypeGeneratorAnimator animator = rootObj.GetComponent<PrototypeGeneratorAnimator>();
            if (animator == null)
            {
                animator = rootObj.AddComponent<PrototypeGeneratorAnimator>();
            }
            animator.rotorTransform = rotorPivot.transform;
            animator.pistonTransform = pistonPivot.transform;
            animator.indicatorRenderer = ledObj.GetComponent<Renderer>();

            RaycastInteractable raycast = rootObj.GetComponent<RaycastInteractable>();
            if (raycast == null)
            {
                raycast = rootObj.AddComponent<RaycastInteractable>();
            }
            raycast.InitRaycastables();

            // 创建位于 RaycastInteractable 层的独立交互碰撞体，确保 Helper.FindInteractable 能稳定命中
            GameObject interactObj = new GameObject("InteractTrigger");
            interactObj.transform.SetParent(rootObj.transform, false);
            interactObj.transform.localPosition = Vector3.zero;
            interactObj.transform.localRotation = Quaternion.identity;
            int interactLayer = LayerMask.NameToLayer("RaycastInteractable");
            if (interactLayer >= 0)
            {
                interactObj.layer = interactLayer;
            }
            BoxCollider interactCol = interactObj.AddComponent<BoxCollider>();
            interactCol.isTrigger = true;
            interactCol.center = new Vector3(0f, 0.62f, 0f);
            interactCol.size = new Vector3(1.16f, 1.30f, 1.16f);
            RaycastInteractable_Redirect redirect = interactObj.AddComponent<RaycastInteractable_Redirect>();
            redirect.SetRaycastInteractableTarget(raycast);
            animator.interactTriggerObject = interactObj;

            block.onoffColliders = new Collider[] { mainCollider, interactCol };
            block.blockColliders = new BoxCollider[] { mainCollider };

            OccupyingComponent occ = rootObj.GetComponent<OccupyingComponent>();
            if (occ != null)
            {
                occ.FindRenderers();
            }

            if (IndustrialRaftPlugin.Log != null)
            {
                IndustrialRaftPlugin.Log.LogInfo(string.Format(
                    "[IndustrialRaft] Built PrototypeGenerator prefab (template={0}, dpsType={1}, renderers={2})",
                    template != null ? template.name : "none",
                    block.dpsType,
                    occ != null && occ.renderers != null ? occ.renderers.Length : 0));
            }

            return block;
        }

        private static Item_Base BuildPhasedArrayRadarItem(
            List<Item_Base> allItems,
            Item_Base plank,
            Item_Base plastic,
            Item_Base copperIngot,
            Item_Base glass)
        {
            Item_Base item = ScriptableObject.CreateInstance<Item_Base>();
            item.name = PluginInfo.ItemNamePhasedArrayRadar;
            item.Initialize(PluginInfo.ItemIndexPhasedArrayRadar, PluginInfo.ItemNamePhasedArrayRadar, 1);

            InitDefaultEmptySettings(item);

            Sprite icon = ProceduralAssetFactory.CreatePhasedArrayRadarIcon();
            item.settings_Inventory = new ItemInstance_Inventory(icon, "IR/Item/PhasedArrayRadar", 1);
            item.settings_Inventory.DisplayName = "相控阵雷达";
            item.settings_Inventory.Description = "4×4 甲板宽、3 层高的舰载四面有源相控阵雷达塔（额定 160W）。兼容原版天线与 4 位剧情频率调谐体系，可追踪周边岛屿、测绘周边地形并实时锁定 500m 内生物目标。需搭配独立部署的【相控阵雷达终端】进行操作与阳离子炮火控引导。按 E 开关雷达电源。";

            Item_Base templateItem;
            Block template = FindCleanPlaceableTemplate(allItems, out templateItem);
            if (templateItem != null)
            {
                RegisterPlacementTemplate(item.UniqueIndex, templateItem);
            }
            Block customPrefab = CreatePhasedArrayRadarPrefab(template, item);

            item.settings_buildable = new ItemInstance_Buildable(customPrefab, true, true, false);
            item.settings_usable = new ItemInstance_Usable(
                "LMB",
                0.2f,
                0,
                true,
                false,
                PlayerAnimation.Index_1_Point,
                PlayerAnimation.None,
                false,
                false,
                false,
                string.Empty);

            Item_Base metalIngot = FindVanillaItem(allItems, "MetalIngot");
            Item_Base circuitBoard = FindVanillaItem(allItems, "CircuitBoard");
            Item_Base titaniumIngot = FindVanillaItem(allItems, "TitaniumIngot");

            List<CostMultiple> costs = new List<CostMultiple>();
            if (metalIngot != null) costs.Add(new CostMultiple(new Item_Base[] { metalIngot }, 14));
            else if (plank != null) costs.Add(new CostMultiple(new Item_Base[] { plank }, 22));
            if (copperIngot != null) costs.Add(new CostMultiple(new Item_Base[] { copperIngot }, 10));
            if (circuitBoard != null) costs.Add(new CostMultiple(new Item_Base[] { circuitBoard }, 4));
            else if (plastic != null) costs.Add(new CostMultiple(new Item_Base[] { plastic }, 12));
            if (titaniumIngot != null) costs.Add(new CostMultiple(new Item_Base[] { titaniumIngot }, 6));
            if (glass != null) costs.Add(new CostMultiple(new Item_Base[] { glass }, 2));

            ItemInstance_Recipe recipe = new ItemInstance_Recipe(CraftingCategory.Resources, true, true, string.Empty, 0);
            recipe.NewCost = costs.ToArray();
            item.settings_recipe = recipe;

            return item;
        }

        private static Block CreatePhasedArrayRadarPrefab(Block template, Item_Base item)
        {
            GameObject rootObj;
            Block block;

            if (template != null)
            {
                rootObj = UnityEngine.Object.Instantiate(template.gameObject, _prefabVault.transform);
                rootObj.name = "IR_Prefab_PhasedArrayRadar";
                block = rootObj.GetComponent<Block>();
                StripTemplateVisuals(rootObj);
            }
            else
            {
                rootObj = new GameObject("IR_Prefab_PhasedArrayRadar");
                rootObj.transform.SetParent(_prefabVault.transform, false);
                rootObj.AddComponent<OccupyingComponent>();
                block = rootObj.AddComponent<Block>();
            }

            block.buildableItem = item;
            block.itemToReturnOnDestroy = item;
            block.networkType = NetworkType.None;
            block.networkedBehaviour = null;
            block.networkedIDBehaviour = null;
            block.canBeRemoved = true;
            block.snapsToQuads = true;
            block.isRotateable = true;
            block.canRotateFreely = false;
            block.perpendicularAxis = Axis.Y;
            block.forceRotationToQuadDirection = false;
            block.rotateAmount = 90f;
            block.snapRotateAmount = 90f;
            block.dpsType = DPS.Floor;

            int overlapLayer;
            StripTemplateColliders(rootObj, block, out overlapLayer);
            EnsureFallbackStability(rootObj, block, rootObj.transform);
            block.colliderPrefab = null;

            // 高精度嵌入式 OBJ + 4 通道 Cycles 烘焙 PBR 贴图（4×4 甲板 6.0m × 6.0m，3 层高 7.26m）
            GameObject visualRoot = new GameObject("VisualRoot");
            visualRoot.transform.SetParent(rootObj.transform, false);
            visualRoot.transform.localPosition = Vector3.zero;
            visualRoot.transform.localRotation = Quaternion.identity;

            Material matBaked = ProceduralAssetFactory.CreateBakedPbrMaterial(
                "IR_Radar_BakedAtlas",
                "IndustrialRaft.Assets.phased_array_radar_albedo.png",
                "IndustrialRaft.Assets.phased_array_radar_normal.png",
                "IndustrialRaft.Assets.phased_array_radar_metgloss.png",
                "IndustrialRaft.Assets.phased_array_radar_ao.png",
                0.82f,
                0.24f);

            Material matArrayTrim = ProceduralAssetFactory.CreateSolidMaterial("IR_Radar_ArrayActiveTrim", new Color(0.14f, 0.88f, 0.96f, 1f), 0.10f, 0.88f, new Color(0.10f, 0.78f, 0.96f, 1f));
            Material matBeacon = ProceduralAssetFactory.CreateSolidMaterial("IR_Radar_StatusBeacon", new Color(0.16f, 0.94f, 0.76f, 1f), 0.08f, 0.90f, new Color(0.12f, 0.84f, 0.72f, 1f));
            Material matLocalLed = ProceduralAssetFactory.CreateSolidMaterial("IR_Radar_LocalLed", new Color(0.16f, 0.94f, 0.76f, 1f), 0.08f, 0.88f, new Color(0.12f, 0.84f, 0.72f, 1f));
            Material matRed = ProceduralAssetFactory.CreateSolidMaterial("IR_Radar_TermRed", new Color(0.86f, 0.18f, 0.16f, 1f), 0.35f, 0.56f, Color.black);
            Material matBlue = ProceduralAssetFactory.CreateSolidMaterial("IR_Radar_TermBlue", new Color(0.16f, 0.46f, 0.90f, 1f), 0.35f, 0.56f, Color.black);

            Dictionary<string, Material> matMap = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);
            matMap["Mat_RadarBaked"] = matBaked;
            matMap["Mat_ArrayActiveTrim"] = matArrayTrim;
            matMap["Mat_RadarBeacon"] = matBeacon;
            matMap["Mat_RadarStatusLed"] = matLocalLed;
            matMap["Mat_RedTerminal"] = matRed;
            matMap["Mat_BlueTerminal"] = matBlue;

            Dictionary<string, Renderer> parts = ObjMeshLoader.InstantiateParts(
                "IndustrialRaft.Assets.phased_array_radar.obj",
                visualRoot.transform,
                matMap,
                matBaked);

            // 顶部旋转辅助 IFF/导航扫描条枢轴（Blender (0, 0, 6.26) -> Unity (0, 6.26, 0)）
            GameObject topScannerPivot = new GameObject("TopScannerPivot");
            topScannerPivot.transform.SetParent(visualRoot.transform, false);
            topScannerPivot.transform.localPosition = new Vector3(0f, 6.26f, 0f);
            topScannerPivot.transform.localRotation = Quaternion.identity;

            Renderer beaconRend = null;
            Renderer localLedRend = null;
            Renderer arrayTrimRend = null;
            Vector3 scannerCompOffset = new Vector3(0f, -6.26f, 0f);

            foreach (KeyValuePair<string, Renderer> kv in parts)
            {
                string partName = kv.Key;
                Renderer rend = kv.Value;
                if (rend == null) continue;

                if (partName.StartsWith("TopScanner_", StringComparison.OrdinalIgnoreCase))
                {
                    rend.transform.SetParent(topScannerPivot.transform, false);
                    rend.transform.localPosition = scannerCompOffset;
                }
                else if (partName.Equals("Radar_StatusBeacon", StringComparison.OrdinalIgnoreCase))
                {
                    beaconRend = rend;
                }
                else if (partName.Equals("Radar_LocalStatusLed", StringComparison.OrdinalIgnoreCase))
                {
                    localLedRend = rend;
                }
                else if (partName.Equals("Radar_ArrayActiveTrim", StringComparison.OrdinalIgnoreCase))
                {
                    arrayTrimRend = rend;
                }
            }

            // 精细化多盒实体碰撞体（Block 层，精准贴合基座、设备舱、两侧液冷机组与斜角相控阵桅杆）
            GameObject bodyColObj = new GameObject("RadarBodyCollider");
            bodyColObj.transform.SetParent(rootObj.transform, false);
            bodyColObj.transform.localPosition = Vector3.zero;
            int blockLayer = LayerMask.NameToLayer("Block");
            if (blockLayer >= 0)
            {
                bodyColObj.layer = blockLayer;
            }
            BoxCollider baseCol = bodyColObj.AddComponent<BoxCollider>();
            baseCol.center = new Vector3(0f, 0.24f, 0f);
            baseCol.size = new Vector3(5.80f, 0.48f, 5.80f);

            BoxCollider shelterCol = bodyColObj.AddComponent<BoxCollider>();
            shelterCol.center = new Vector3(0f, 1.50f, 0f);
            shelterCol.size = new Vector3(3.72f, 2.04f, 3.72f);

            BoxCollider chillerLeftCol = bodyColObj.AddComponent<BoxCollider>();
            chillerLeftCol.center = new Vector3(-2.18f, 1.15f, -0.25f);
            chillerLeftCol.size = new Vector3(0.76f, 1.32f, 1.96f);

            BoxCollider chillerRightCol = bodyColObj.AddComponent<BoxCollider>();
            chillerRightCol.center = new Vector3(2.18f, 1.15f, -0.25f);
            chillerRightCol.size = new Vector3(0.76f, 1.32f, 1.96f);

            BoxCollider mastCol = bodyColObj.AddComponent<BoxCollider>();
            mastCol.center = new Vector3(0f, 4.18f, 0f);
            mastCol.size = new Vector3(3.12f, 3.30f, 3.12f);

            BoxCollider topCol = bodyColObj.AddComponent<BoxCollider>();
            topCol.center = new Vector3(0f, 6.46f, 0f);
            topCol.size = new Vector3(1.40f, 1.32f, 1.40f);

            // 重叠检测盒（必须位于 Ignore Raycast 层）
            GameObject overlapObj = new GameObject("RadarOverlapBox");
            overlapObj.transform.SetParent(rootObj.transform, false);
            overlapObj.transform.localPosition = Vector3.zero;
            overlapObj.layer = overlapLayer;
            BoxCollider overlapCol = overlapObj.AddComponent<BoxCollider>();
            overlapCol.isTrigger = true;
            overlapCol.center = new Vector3(0f, 3.60f, 0f);
            overlapCol.size = new Vector3(5.70f, 7.10f, 5.70f);
            overlapObj.AddComponent<AdvancedCollision>();

            // 挂载核心逻辑与交互组件
            PhasedArrayRadarNode node = rootObj.GetComponent<PhasedArrayRadarNode>();
            if (node == null)
            {
                node = rootObj.AddComponent<PhasedArrayRadarNode>();
            }
            node.topScannerPivot = topScannerPivot.transform;
            node.indicatorRenderer = beaconRend;
            node.localLedRenderer = localLedRend;
            node.arrayTrimRenderer = arrayTrimRend;

            RaycastInteractable raycast = rootObj.GetComponent<RaycastInteractable>();
            if (raycast == null)
            {
                raycast = rootObj.AddComponent<RaycastInteractable>();
            }
            raycast.InitRaycastables();

            GameObject interactObj = new GameObject("InteractTrigger");
            interactObj.transform.SetParent(rootObj.transform, false);
            interactObj.transform.localPosition = Vector3.zero;
            interactObj.transform.localRotation = Quaternion.identity;
            int interactLayer = LayerMask.NameToLayer("RaycastInteractable");
            if (interactLayer >= 0)
            {
                interactObj.layer = interactLayer;
            }
            BoxCollider interactCol = interactObj.AddComponent<BoxCollider>();
            interactCol.isTrigger = true;
            interactCol.center = new Vector3(0f, 1.75f, 0.35f);
            interactCol.size = new Vector3(4.50f, 3.30f, 4.50f);
            RaycastInteractable_Redirect redirect = interactObj.AddComponent<RaycastInteractable_Redirect>();
            redirect.SetRaycastInteractableTarget(raycast);
            node.interactTriggerObject = interactObj;

            block.onoffColliders = new Collider[] { baseCol, shelterCol, chillerLeftCol, chillerRightCol, mastCol, topCol, interactCol };
            block.blockColliders = new BoxCollider[] { baseCol, shelterCol, chillerLeftCol, chillerRightCol, mastCol, topCol };

            OccupyingComponent occ = rootObj.GetComponent<OccupyingComponent>();
            if (occ != null)
            {
                occ.FindRenderers();
            }

            if (IndustrialRaftPlugin.Log != null)
            {
                IndustrialRaftPlugin.Log.LogInfo(string.Format(
                    "[IndustrialRaft] Built PhasedArrayRadar 4x4x3 OBJ prefab (template={0}, parts={1}, renderers={2})",
                    template != null ? template.name : "none",
                    parts.Count,
                    occ != null && occ.renderers != null ? occ.renderers.Length : 0));
            }

            return block;
        }

        private static Item_Base BuildRadarTerminalItem(
            List<Item_Base> allItems,
            Item_Base plank,
            Item_Base plastic,
            Item_Base copperIngot,
            Item_Base glass)
        {
            Item_Base item = ScriptableObject.CreateInstance<Item_Base>();
            item.name = PluginInfo.ItemNameRadarTerminal;
            item.Initialize(PluginInfo.ItemIndexRadarTerminal, PluginInfo.ItemNameRadarTerminal, 1);

            InitDefaultEmptySettings(item);

            Sprite icon = ProceduralAssetFactory.CreateRadarTerminalIcon();
            item.settings_Inventory = new ItemInstance_Inventory(icon, "IR/Item/RadarTerminal", 1);
            item.settings_Inventory.DisplayName = "相控阵雷达终端";
            item.settings_Inventory.Description = "军用舰桥/CIC 三联屏实体按钮操控终端与阳离子炮火控台（约 2×1 甲板、1 层高，额定 40W，无弹窗纯实景交互）。三块屏幕实时渲染 PPI 扫描屏、4 位剧情频率导航屏与阳离子炮火控屏；直接瞄准台面 22 组实体按钮、4 位频率旋钮、轨迹球、红色武器保险护罩或主雷达屏按 E 即可完成全部雷达与火控操控！";

            Item_Base templateItem;
            Block template = FindCleanPlaceableTemplate(allItems, out templateItem);
            if (templateItem != null)
            {
                RegisterPlacementTemplate(item.UniqueIndex, templateItem);
            }
            Block customPrefab = CreateRadarTerminalPrefab(template, item);

            item.settings_buildable = new ItemInstance_Buildable(customPrefab, true, true, false);
            item.settings_usable = new ItemInstance_Usable(
                "LMB",
                0.2f,
                0,
                true,
                false,
                PlayerAnimation.Index_1_Point,
                PlayerAnimation.None,
                false,
                false,
                false,
                string.Empty);

            Item_Base metalIngot = FindVanillaItem(allItems, "MetalIngot");
            Item_Base circuitBoard = FindVanillaItem(allItems, "CircuitBoard");

            List<CostMultiple> costs = new List<CostMultiple>();
            if (metalIngot != null) costs.Add(new CostMultiple(new Item_Base[] { metalIngot }, 6));
            else if (plank != null) costs.Add(new CostMultiple(new Item_Base[] { plank }, 10));
            if (copperIngot != null) costs.Add(new CostMultiple(new Item_Base[] { copperIngot }, 6));
            if (circuitBoard != null) costs.Add(new CostMultiple(new Item_Base[] { circuitBoard }, 4));
            if (glass != null) costs.Add(new CostMultiple(new Item_Base[] { glass }, 4));
            if (plastic != null) costs.Add(new CostMultiple(new Item_Base[] { plastic }, 6));

            ItemInstance_Recipe recipe = new ItemInstance_Recipe(CraftingCategory.Resources, true, true, string.Empty, 0);
            recipe.NewCost = costs.ToArray();
            item.settings_recipe = recipe;

            return item;
        }

        private static Block CreateRadarTerminalPrefab(Block template, Item_Base item)
        {
            GameObject rootObj;
            Block block;

            if (template != null)
            {
                rootObj = UnityEngine.Object.Instantiate(template.gameObject, _prefabVault.transform);
                rootObj.name = "IR_Prefab_RadarTerminal";
                block = rootObj.GetComponent<Block>();
                StripTemplateVisuals(rootObj);
            }
            else
            {
                rootObj = new GameObject("IR_Prefab_RadarTerminal");
                rootObj.transform.SetParent(_prefabVault.transform, false);
                rootObj.AddComponent<OccupyingComponent>();
                block = rootObj.AddComponent<Block>();
            }

            block.buildableItem = item;
            block.itemToReturnOnDestroy = item;
            block.networkType = NetworkType.None;
            block.networkedBehaviour = null;
            block.networkedIDBehaviour = null;
            block.canBeRemoved = true;
            block.snapsToQuads = true;
            block.isRotateable = true;
            block.canRotateFreely = false;
            block.perpendicularAxis = Axis.Y;
            block.forceRotationToQuadDirection = false;
            block.rotateAmount = 90f;
            block.snapRotateAmount = 90f;
            block.dpsType = DPS.Floor;

            int overlapLayer;
            StripTemplateColliders(rootObj, block, out overlapLayer);
            EnsureFallbackStability(rootObj, block, rootObj.transform);
            block.colliderPrefab = null;

            // 高精度嵌入式 OBJ + 4 通道 Cycles 烘焙 PBR 贴图（舰桥 CIC 三联屏控制台：2.08m × 1.18m × 1.94m）
            GameObject visualRoot = new GameObject("VisualRoot");
            visualRoot.transform.SetParent(rootObj.transform, false);
            visualRoot.transform.localPosition = Vector3.zero;
            visualRoot.transform.localRotation = Quaternion.identity;

            Material matBaked = ProceduralAssetFactory.CreateBakedPbrMaterial(
                "IR_Terminal_BakedAtlas",
                "IndustrialRaft.Assets.radar_terminal_albedo.png",
                "IndustrialRaft.Assets.radar_terminal_normal.png",
                "IndustrialRaft.Assets.radar_terminal_metgloss.png",
                "IndustrialRaft.Assets.radar_terminal_ao.png",
                0.80f,
                0.24f);

            Material matMainScreen = ProceduralAssetFactory.CreateSolidMaterial("IR_Terminal_MainScreen", Color.white, 0.04f, 0.88f, new Color(0.88f, 0.94f, 0.96f, 1f));
            Material matLeftScreen = ProceduralAssetFactory.CreateSolidMaterial("IR_Terminal_LeftScreen", Color.white, 0.04f, 0.86f, new Color(0.88f, 0.94f, 0.96f, 1f));
            Material matRightScreen = ProceduralAssetFactory.CreateSolidMaterial("IR_Terminal_RightScreen", Color.white, 0.04f, 0.86f, new Color(0.88f, 0.94f, 0.96f, 1f));
            Material matStatusLed = ProceduralAssetFactory.CreateSolidMaterial("IR_Terminal_StatusLed", new Color(0.14f, 0.96f, 0.80f, 1f), 0.08f, 0.90f, new Color(0.12f, 0.88f, 0.78f, 1f));
            Material matRackLed = ProceduralAssetFactory.CreateSolidMaterial("IR_Terminal_RackLed", new Color(0.14f, 0.88f, 0.96f, 1f), 0.08f, 0.86f, new Color(0.10f, 0.72f, 0.92f, 1f));
            Material matIvory = ProceduralAssetFactory.CreateSolidMaterial("IR_Terminal_Trackball", new Color(0.88f, 0.86f, 0.80f, 1f), 0.05f, 0.80f, Color.black);
            Material matBtnCyan = ProceduralAssetFactory.CreateSolidMaterial("IR_Terminal_BtnCyan", new Color(0.18f, 0.58f, 0.72f, 1f), 0.25f, 0.66f, new Color(0.08f, 0.36f, 0.48f, 1f));
            Material matBtnAmber = ProceduralAssetFactory.CreateSolidMaterial("IR_Terminal_BtnAmber", new Color(0.86f, 0.52f, 0.14f, 1f), 0.22f, 0.66f, new Color(0.42f, 0.24f, 0.06f, 1f));
            Material matBtnGreen = ProceduralAssetFactory.CreateSolidMaterial("IR_Terminal_BtnGreen", new Color(0.18f, 0.82f, 0.44f, 1f), 0.20f, 0.66f, new Color(0.12f, 0.64f, 0.32f, 1f));
            Material matBtnRed = ProceduralAssetFactory.CreateSolidMaterial("IR_Terminal_BtnRed", new Color(0.90f, 0.20f, 0.14f, 1f), 0.20f, 0.66f, new Color(0.42f, 0.08f, 0.06f, 1f));
            Material matArmCover = ProceduralAssetFactory.CreateSolidMaterial("IR_Terminal_ArmGuard", new Color(0.86f, 0.14f, 0.12f, 1f), 0.16f, 0.72f, Color.black);
            Material matRed = ProceduralAssetFactory.CreateSolidMaterial("IR_Terminal_TermRed", new Color(0.86f, 0.18f, 0.16f, 1f), 0.35f, 0.56f, Color.black);
            Material matBlue = ProceduralAssetFactory.CreateSolidMaterial("IR_Terminal_TermBlue", new Color(0.16f, 0.46f, 0.90f, 1f), 0.35f, 0.56f, Color.black);

            Dictionary<string, Material> matMap = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);
            matMap["Mat_TerminalBaked"] = matBaked;
            matMap["Mat_MainScopeScreen"] = matMainScreen;
            matMap["Mat_AuxScreenLeft"] = matLeftScreen;
            matMap["Mat_AuxScreenRight"] = matRightScreen;
            matMap["Mat_TerminalStatusLed"] = matStatusLed;
            matMap["Mat_TerminalRackLed"] = matRackLed;
            matMap["Mat_TrackballIvory"] = matIvory;
            matMap["Mat_CtrlBtnCyan"] = matBtnCyan;
            matMap["Mat_CtrlBtnAmber"] = matBtnAmber;
            matMap["Mat_CtrlBtnGreen"] = matBtnGreen;
            matMap["Mat_CtrlBtnRed"] = matBtnRed;
            matMap["Mat_ArmGuardRed"] = matArmCover;
            matMap["Mat_RedTerminal"] = matRed;
            matMap["Mat_BlueTerminal"] = matBlue;

            Dictionary<string, Renderer> parts = ObjMeshLoader.InstantiateParts(
                "IndustrialRaft.Assets.radar_terminal.obj",
                visualRoot.transform,
                matMap,
                matBaked);

            Renderer mainScrRend = null;
            Renderer leftScrRend = null;
            Renderer rightScrRend = null;
            Renderer statusLedRend = null;
            Renderer rackLedRend = null;

            foreach (KeyValuePair<string, Renderer> kv in parts)
            {
                string partName = kv.Key;
                Renderer rend = kv.Value;
                if (rend == null) continue;

                if (partName.Equals("Terminal_MainScreen", StringComparison.OrdinalIgnoreCase)) mainScrRend = rend;
                else if (partName.Equals("Terminal_LeftScreen", StringComparison.OrdinalIgnoreCase)) leftScrRend = rend;
                else if (partName.Equals("Terminal_RightScreen", StringComparison.OrdinalIgnoreCase)) rightScrRend = rend;
                else if (partName.Equals("Terminal_StatusLed", StringComparison.OrdinalIgnoreCase)) statusLedRend = rend;
                else if (partName.Equals("Terminal_RackLeds", StringComparison.OrdinalIgnoreCase)) rackLedRend = rend;
            }

            // 精细化多盒实体碰撞体（Block 层：收紧退让按钮区与屏幕表面，绝不遮挡射线操控）
            GameObject bodyColObj = new GameObject("TerminalBodyCollider");
            bodyColObj.transform.SetParent(rootObj.transform, false);
            bodyColObj.transform.localPosition = Vector3.zero;
            int blockLayer = LayerMask.NameToLayer("Block");
            if (blockLayer >= 0)
            {
                bodyColObj.layer = blockLayer;
            }
            BoxCollider baseCol = bodyColObj.AddComponent<BoxCollider>();
            baseCol.center = new Vector3(0f, 0.45f, -0.02f);
            baseCol.size = new Vector3(2.04f, 0.90f, 1.00f);

            BoxCollider deskCol = bodyColObj.AddComponent<BoxCollider>();
            deskCol.center = new Vector3(0f, 0.96f, 0.12f);
            deskCol.size = new Vector3(2.06f, 0.12f, 1.02f);

            BoxCollider hoodCol = bodyColObj.AddComponent<BoxCollider>();
            hoodCol.center = new Vector3(0f, 1.48f, -0.26f);
            hoodCol.size = new Vector3(2.02f, 0.82f, 0.44f);

            // 重叠检测盒（必须位于 Ignore Raycast 层）
            GameObject overlapObj = new GameObject("TerminalOverlapBox");
            overlapObj.transform.SetParent(rootObj.transform, false);
            overlapObj.transform.localPosition = Vector3.zero;
            overlapObj.layer = overlapLayer;
            BoxCollider overlapCol = overlapObj.AddComponent<BoxCollider>();
            overlapCol.isTrigger = true;
            overlapCol.center = new Vector3(0f, 0.98f, 0.02f);
            overlapCol.size = new Vector3(1.98f, 1.90f, 1.06f);
            overlapObj.AddComponent<AdvancedCollision>();

            // 挂载核心逻辑组件
            RadarTerminalNode node = rootObj.GetComponent<RadarTerminalNode>();
            if (node == null)
            {
                node = rootObj.AddComponent<RadarTerminalNode>();
            }
            node.mainScreenRenderer = mainScrRend;
            node.leftScreenRenderer = leftScrRend;
            node.rightScreenRenderer = rightScrRend;
            node.statusLedRenderer = statusLedRend;
            node.rackLedsRenderer = rackLedRend;

            RaycastInteractable raycast = rootObj.GetComponent<RaycastInteractable>();
            if (raycast == null)
            {
                raycast = rootObj.AddComponent<RaycastInteractable>();
            }
            raycast.InitRaycastables();

            int interactLayer = LayerMask.NameToLayer("RaycastInteractable");

            // 仅在下部机柜区保留兜底状态提示区（避免吞噬上方 22 个实体按钮与主 PPI 屏的射线）
            GameObject interactObj = new GameObject("InteractTrigger");
            interactObj.transform.SetParent(rootObj.transform, false);
            interactObj.transform.localPosition = Vector3.zero;
            interactObj.transform.localRotation = Quaternion.identity;
            if (interactLayer >= 0) interactObj.layer = interactLayer;
            BoxCollider interactCol = interactObj.AddComponent<BoxCollider>();
            interactCol.isTrigger = true;
            interactCol.center = new Vector3(0f, 0.44f, -0.02f);
            interactCol.size = new Vector3(2.04f, 0.88f, 1.02f);
            RaycastInteractable_Redirect redirect = interactObj.AddComponent<RaycastInteractable_Redirect>();
            redirect.SetRaycastInteractableTarget(raycast);
            node.interactTriggerObject = interactObj;

            List<Collider> allOnoffColliders = new List<Collider>();
            allOnoffColliders.Add(baseCol);
            allOnoffColliders.Add(deskCol);
            allOnoffColliders.Add(hoodCol);
            allOnoffColliders.Add(interactCol);

            // 按 radar_terminal_instruments.txt 为 22 组军用实体控件创建独立动画枢轴与无遮挡交互碰撞体
            List<RadarTerminalNode.ControlManifestEntry> manifest = RadarTerminalNode.ParseControlManifest();
            for (int i = 0; i < manifest.Count; i++)
            {
                RadarTerminalNode.ControlManifestEntry entry = manifest[i];

                GameObject pivotObj = new GameObject("CtrlPivot_" + entry.ControlId);
                pivotObj.transform.SetParent(visualRoot.transform, false);
                pivotObj.transform.localPosition = entry.LocalPivot;
                pivotObj.transform.localRotation = Quaternion.identity;

                Renderer partRend;
                if (parts.TryGetValue(entry.PartName, out partRend) && partRend != null)
                {
                    partRend.transform.SetParent(pivotObj.transform, false);
                    partRend.transform.localPosition = -entry.LocalPivot;
                    partRend.transform.localRotation = Quaternion.identity;
                }

                // 独立射线交互盒（外推微凸，确保先于任何实体盒命中准星）
                GameObject ctrlHitObj = new GameObject("CtrlInteract_" + entry.ControlId);
                ctrlHitObj.transform.SetParent(rootObj.transform, false);
                Vector3 hitOffset = entry.LocalPivot.y < 1.20f
                    ? new Vector3(0f, 0.028f, 0.012f)
                    : (-entry.LocalAxis * 0.036f);
                // 武器保险护罩枢轴在后铰链，交互盒居中偏前覆盖整个护罩盖体
                if (entry.ControlId == "ArmGuard")
                {
                    hitOffset = new Vector3(0f, 0.042f, 0.068f);
                }
                ctrlHitObj.transform.localPosition = entry.LocalPivot + hitOffset;
                ctrlHitObj.transform.localRotation = Quaternion.identity;
                if (interactLayer >= 0) ctrlHitObj.layer = interactLayer;

                BoxCollider cBox = ctrlHitObj.AddComponent<BoxCollider>();
                cBox.isTrigger = true;
                cBox.center = Vector3.zero;
                cBox.size = entry.ColliderSize;

                RadarTerminalControlNode ctrlNode = ctrlHitObj.AddComponent<RadarTerminalControlNode>();
                ctrlNode.controlId = entry.ControlId;
                ctrlNode.ownerTerminal = node;

                RaycastInteractable ctrlRay = ctrlHitObj.AddComponent<RaycastInteractable>();
                ctrlRay.InitRaycastables();

                allOnoffColliders.Add(cBox);
            }

            // 中央主 PPI 雷达显示屏直点交互盒（对准屏幕直接按 E 锁定生物光点或标记炮击坐标！）
            GameObject ppiHitObj = new GameObject("CtrlInteract_PpiScreen");
            ppiHitObj.transform.SetParent(rootObj.transform, false);
            ppiHitObj.transform.localPosition = new Vector3(0f, 1.46f, 0.004f);
            ppiHitObj.transform.localRotation = Quaternion.Euler(-10f, 0f, 0f);
            if (interactLayer >= 0) ppiHitObj.layer = interactLayer;

            BoxCollider ppiBox = ppiHitObj.AddComponent<BoxCollider>();
            ppiBox.isTrigger = true;
            ppiBox.center = Vector3.zero;
            ppiBox.size = new Vector3(0.62f, 0.52f, 0.065f);

            RadarTerminalControlNode ppiNode = ppiHitObj.AddComponent<RadarTerminalControlNode>();
            ppiNode.controlId = "PpiScreen";
            ppiNode.ownerTerminal = node;

            RaycastInteractable ppiRay = ppiHitObj.AddComponent<RaycastInteractable>();
            ppiRay.InitRaycastables();
            allOnoffColliders.Add(ppiBox);

            // 左副屏直点交互盒（按 E 快速轮换 NAV / GRID / SHIP 页面）
            GameObject leftScrHitObj = new GameObject("CtrlInteract_LeftScreen");
            leftScrHitObj.transform.SetParent(rootObj.transform, false);
            leftScrHitObj.transform.localPosition = new Vector3(0.670f, 1.46f, 0.080f);
            leftScrHitObj.transform.localRotation = Quaternion.Euler(-10f, -18f, 0f);
            if (interactLayer >= 0) leftScrHitObj.layer = interactLayer;

            BoxCollider leftScrBox = leftScrHitObj.AddComponent<BoxCollider>();
            leftScrBox.isTrigger = true;
            leftScrBox.center = Vector3.zero;
            leftScrBox.size = new Vector3(0.38f, 0.44f, 0.060f);

            RadarTerminalControlNode leftScrNode = leftScrHitObj.AddComponent<RadarTerminalControlNode>();
            leftScrNode.controlId = "LeftScreen";
            leftScrNode.ownerTerminal = node;

            RaycastInteractable leftScrRay = leftScrHitObj.AddComponent<RaycastInteractable>();
            leftScrRay.InitRaycastables();
            allOnoffColliders.Add(leftScrBox);

            // 右副屏直点交互盒（BIO 页直点某一行生物立即锁定，FIRE/GUNS 页直点某门阳离子炮选中/Shift+E 开关电源！）
            GameObject rightScrHitObj = new GameObject("CtrlInteract_RightScreen");
            rightScrHitObj.transform.SetParent(rootObj.transform, false);
            rightScrHitObj.transform.localPosition = new Vector3(-0.670f, 1.46f, 0.080f);
            rightScrHitObj.transform.localRotation = Quaternion.Euler(-10f, 18f, 0f);
            if (interactLayer >= 0) rightScrHitObj.layer = interactLayer;

            BoxCollider rightScrBox = rightScrHitObj.AddComponent<BoxCollider>();
            rightScrBox.isTrigger = true;
            rightScrBox.center = Vector3.zero;
            rightScrBox.size = new Vector3(0.38f, 0.44f, 0.060f);

            RadarTerminalControlNode rightScrNode = rightScrHitObj.AddComponent<RadarTerminalControlNode>();
            rightScrNode.controlId = "RightScreen";
            rightScrNode.ownerTerminal = node;

            RaycastInteractable rightScrRay = rightScrHitObj.AddComponent<RaycastInteractable>();
            rightScrRay.InitRaycastables();
            allOnoffColliders.Add(rightScrBox);

            block.onoffColliders = allOnoffColliders.ToArray();
            block.blockColliders = new BoxCollider[] { baseCol, deskCol, hoodCol };

            OccupyingComponent occ = rootObj.GetComponent<OccupyingComponent>();
            if (occ != null)
            {
                occ.FindRenderers();
            }

            if (IndustrialRaftPlugin.Log != null)
            {
                IndustrialRaftPlugin.Log.LogInfo(string.Format(
                    "[IndustrialRaft] Built RadarTerminal CIC console OBJ prefab (template={0}, parts={1}, renderers={2})",
                    template != null ? template.name : "none",
                    parts.Count,
                    occ != null && occ.renderers != null ? occ.renderers.Length : 0));
            }

            return block;
        }

        private static Item_Base BuildCationCannonItem(
            List<Item_Base> allItems,
            Item_Base plank,
            Item_Base plastic,
            Item_Base copperIngot,
            Item_Base glass)
        {
            Item_Base item = ScriptableObject.CreateInstance<Item_Base>();
            item.name = PluginInfo.ItemNameCationCannon;
            item.Initialize(PluginInfo.ItemIndexCationCannon, PluginInfo.ItemNameCationCannon, 1);

            InitDefaultEmptySettings(item);

            Sprite icon = ProceduralAssetFactory.CreateCationCannonIcon();
            item.settings_Inventory = new ItemInstance_Inventory(icon, "IR/Item/CationCannon", 1);
            item.settings_Inventory.DisplayName = "舰载阳离子炮";
            item.settings_Inventory.Description = "4×6 甲板、2 层高的重型舰载高能阳离子炮塔（充能 320W / 满能待机 20W）。需配合相控阵雷达终端进行火控锁定与开火指令，射程 500m，对主目标造成 500 点高额直接伤害并对落点 12m 内敌对/野生生物造成 220 点等离子溅射伤害。按 E 开关机。";

            Item_Base templateItem;
            Block template = FindCleanPlaceableTemplate(allItems, out templateItem);
            if (templateItem != null)
            {
                RegisterPlacementTemplate(item.UniqueIndex, templateItem);
            }
            Block customPrefab = CreateCationCannonPrefab(template, item);

            item.settings_buildable = new ItemInstance_Buildable(customPrefab, true, true, false);
            item.settings_usable = new ItemInstance_Usable(
                "LMB",
                0.2f,
                0,
                true,
                false,
                PlayerAnimation.Index_1_Point,
                PlayerAnimation.None,
                false,
                false,
                false,
                string.Empty);

            Item_Base metalIngot = FindVanillaItem(allItems, "MetalIngot");
            Item_Base titaniumIngot = FindVanillaItem(allItems, "TitaniumIngot");
            Item_Base circuitBoard = FindVanillaItem(allItems, "CircuitBoard");

            List<CostMultiple> costs = new List<CostMultiple>();
            if (metalIngot != null) costs.Add(new CostMultiple(new Item_Base[] { metalIngot }, 20));
            else if (plank != null) costs.Add(new CostMultiple(new Item_Base[] { plank }, 30));
            if (titaniumIngot != null) costs.Add(new CostMultiple(new Item_Base[] { titaniumIngot }, 12));
            if (copperIngot != null) costs.Add(new CostMultiple(new Item_Base[] { copperIngot }, 16));
            if (circuitBoard != null) costs.Add(new CostMultiple(new Item_Base[] { circuitBoard }, 6));
            else if (plastic != null) costs.Add(new CostMultiple(new Item_Base[] { plastic }, 16));
            if (glass != null) costs.Add(new CostMultiple(new Item_Base[] { glass }, 6));

            ItemInstance_Recipe recipe = new ItemInstance_Recipe(CraftingCategory.Resources, true, true, string.Empty, 0);
            recipe.NewCost = costs.ToArray();
            item.settings_recipe = recipe;

            return item;
        }

        private static Block CreateCationCannonPrefab(Block template, Item_Base item)
        {
            GameObject rootObj;
            Block block;

            if (template != null)
            {
                rootObj = UnityEngine.Object.Instantiate(template.gameObject, _prefabVault.transform);
                rootObj.name = "IR_Prefab_CationCannon";
                block = rootObj.GetComponent<Block>();
                StripTemplateVisuals(rootObj);
            }
            else
            {
                rootObj = new GameObject("IR_Prefab_CationCannon");
                rootObj.transform.SetParent(_prefabVault.transform, false);
                rootObj.AddComponent<OccupyingComponent>();
                block = rootObj.AddComponent<Block>();
            }

            block.buildableItem = item;
            block.itemToReturnOnDestroy = item;
            block.networkType = NetworkType.None;
            block.networkedBehaviour = null;
            block.networkedIDBehaviour = null;
            block.canBeRemoved = true;
            block.snapsToQuads = true;
            block.isRotateable = true;
            block.canRotateFreely = false;
            block.perpendicularAxis = Axis.Y;
            block.forceRotationToQuadDirection = false;
            block.rotateAmount = 90f;
            block.snapRotateAmount = 90f;
            block.dpsType = DPS.Floor;

            int overlapLayer;
            StripTemplateColliders(rootObj, block, out overlapLayer);
            EnsureFallbackStability(rootObj, block, rootObj.transform);
            block.colliderPrefab = null;

            // 高精度嵌入式 OBJ + 4 通道 Cycles 烘焙 PBR 贴图（4×6 甲板 6.0m × 9.0m，2 层高 4.84m）
            GameObject visualRoot = new GameObject("VisualRoot");
            visualRoot.transform.SetParent(rootObj.transform, false);
            visualRoot.transform.localPosition = Vector3.zero;
            visualRoot.transform.localRotation = Quaternion.identity;

            Material matBaked = ProceduralAssetFactory.CreateBakedPbrMaterial(
                "IR_Cannon_BakedAtlas",
                "IndustrialRaft.Assets.cation_cannon_albedo.png",
                "IndustrialRaft.Assets.cation_cannon_normal.png",
                "IndustrialRaft.Assets.cation_cannon_metgloss.png",
                "IndustrialRaft.Assets.cation_cannon_ao.png",
                0.82f,
                0.26f);

            Material matPlasmaCore = ProceduralAssetFactory.CreateSolidMaterial("IR_Cannon_PlasmaCore", new Color(0.34f, 0.88f, 1.00f, 1f), 0.08f, 0.90f, new Color(0.26f, 0.82f, 1.00f, 1f));
            Material matCoilCore = ProceduralAssetFactory.CreateSolidMaterial("IR_Cannon_CoilGlowCore", new Color(1.00f, 0.94f, 0.74f, 1f), 0.05f, 0.88f, new Color(1.00f, 0.92f, 0.70f, 1f));
            Material matCoilMid = ProceduralAssetFactory.CreateSolidMaterial("IR_Cannon_CoilGlowMid", new Color(1.00f, 0.44f, 0.08f, 1f), 0.08f, 0.84f, new Color(0.95f, 0.38f, 0.06f, 1f));
            Material matCoilEdge = ProceduralAssetFactory.CreateSolidMaterial("IR_Cannon_CoilGlowEdge", new Color(0.68f, 0.10f, 0.04f, 1f), 0.12f, 0.78f, new Color(0.55f, 0.08f, 0.03f, 1f));
            Material matVentGlow = ProceduralAssetFactory.CreateSolidMaterial("IR_Cannon_VentGlow", new Color(0.98f, 0.42f, 0.12f, 1f), 0.10f, 0.80f, new Color(0.24f, 0.08f, 0.02f, 1f));
            Material matHeatFins = ProceduralAssetFactory.CreateSolidMaterial("IR_Cannon_HeatFins", new Color(0.20f, 0.22f, 0.26f, 1f), 0.86f, 0.60f, Color.black);
            Material matSideGrille = ProceduralAssetFactory.CreateSolidMaterial("IR_Cannon_SideEnergyGrille", new Color(0.04f, 0.05f, 0.06f, 1f), 0.15f, 0.82f, Color.black);
            Material matCoolantGlass = ProceduralAssetFactory.CreateTransparentMaterial("IR_Cannon_CoolantGlass", new Color(0.76f, 0.90f, 0.96f, 0.22f), 0.95f, Color.black);
            matCoolantGlass.renderQueue = 3010;
            Material matCoolantWater = ProceduralAssetFactory.CreateTransparentMaterial("IR_Cannon_CoolantWater", new Color(0.10f, 0.60f, 0.90f, 0.66f), 0.88f, new Color(0.04f, 0.22f, 0.36f, 1f));
            matCoolantWater.renderQueue = 3000;
            Material matLed = ProceduralAssetFactory.CreateSolidMaterial("IR_Cannon_Led", new Color(0.30f, 0.88f, 1.00f, 1f), 0.08f, 0.90f, new Color(0.14f, 0.55f, 0.70f, 1f));
            Material matChargeSeg = ProceduralAssetFactory.CreateSolidMaterial("IR_Cannon_ChargeSeg", new Color(0.30f, 0.86f, 1.00f, 1f), 0.10f, 0.86f, new Color(0.12f, 0.46f, 0.68f, 1f));
            Material matRed = ProceduralAssetFactory.CreateSolidMaterial("IR_Cannon_TermRed", new Color(0.86f, 0.18f, 0.16f, 1f), 0.35f, 0.56f, Color.black);
            Material matBlue = ProceduralAssetFactory.CreateSolidMaterial("IR_Cannon_TermBlue", new Color(0.16f, 0.46f, 0.90f, 1f), 0.35f, 0.56f, Color.black);

            Dictionary<string, Material> matMap = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);
            matMap["Mat_CationCannonBaked"] = matBaked;
            matMap["Mat_PlasmaCore"] = matPlasmaCore;
            matMap["Mat_CoilGlowCore"] = matCoilCore;
            matMap["Mat_CoilGlowMid"] = matCoilMid;
            matMap["Mat_CoilGlowEdge"] = matCoilEdge;
            matMap["Mat_CoilGlow"] = matCoilMid;
            matMap["Mat_VentGlow"] = matVentGlow;
            matMap["Mat_HeatFinGlow"] = matHeatFins;
            matMap["Mat_SideEnergyGrille"] = matSideGrille;
            matMap["Mat_CoolantGlass"] = matCoolantGlass;
            matMap["Mat_CoolantWater"] = matCoolantWater;
            matMap["Mat_StatusLed"] = matLed;
            matMap["Mat_ChargeBar"] = matChargeSeg;
            matMap["Mat_RedTerminal"] = matRed;
            matMap["Mat_BlueTerminal"] = matBlue;

            Dictionary<string, Renderer> parts = ObjMeshLoader.InstantiateParts(
                "IndustrialRaft.Assets.cation_cannon.obj",
                visualRoot.transform,
                matMap,
                matBaked);

            // 水平 360° 伺服旋转炮塔枢轴（Blender (0, +0.25, 1.05) -> Unity (0, 1.05, -0.25)）
            GameObject turretYawPivot = new GameObject("TurretYawPivot");
            turretYawPivot.transform.SetParent(visualRoot.transform, false);
            turretYawPivot.transform.localPosition = new Vector3(0f, 1.05f, -0.25f);
            turretYawPivot.transform.localRotation = Quaternion.identity;

            // 俯仰炮管枢轴（相对 TurretYawPivot 为 (0, 1.35, 0.25)，即全局 (0, 2.40, 0)，与后坐力基准一致）
            GameObject barrelPitchPivot = new GameObject("BarrelPitchPivot");
            barrelPitchPivot.transform.SetParent(turretYawPivot.transform, false);
            barrelPitchPivot.transform.localPosition = new Vector3(0f, 1.35f, 0.25f);
            barrelPitchPivot.transform.localRotation = Quaternion.identity;

            // 3 瓣固定炮管装甲上的可动散热装甲片铰链枢轴（各位于单散热口后缘 z=2.60, r=0.575，开火后向外翻开 48° 喷出蒸汽）
            GameObject shroudTopPivot = new GameObject("VentFlapPivot_Top");
            shroudTopPivot.transform.SetParent(barrelPitchPivot.transform, false);
            shroudTopPivot.transform.localPosition = new Vector3(0f, 0.575f, 2.60f);
            shroudTopPivot.transform.localRotation = Quaternion.Euler(0f, 0f, 0f);

            GameObject shroudBotLeftPivot = new GameObject("VentFlapPivot_BotLeft");
            shroudBotLeftPivot.transform.SetParent(barrelPitchPivot.transform, false);
            shroudBotLeftPivot.transform.localPosition = new Vector3(-0.8660254f * 0.575f, -0.5f * 0.575f, 2.60f);
            shroudBotLeftPivot.transform.localRotation = Quaternion.Euler(0f, 0f, 120f);

            GameObject shroudBotRightPivot = new GameObject("VentFlapPivot_BotRight");
            shroudBotRightPivot.transform.SetParent(barrelPitchPivot.transform, false);
            shroudBotRightPivot.transform.localPosition = new Vector3(0.8660254f * 0.575f, -0.5f * 0.575f, 2.60f);
            shroudBotRightPivot.transform.localRotation = Quaternion.Euler(0f, 0f, -120f);

            Renderer indicatorRend = null;
            Renderer muzzleGlowRend = null;
            Renderer coilGlowCoreRend = null;
            Renderer coilGlowMidRend = null;
            Renderer coilGlowEdgeRend = null;
            Renderer ionChannelRend = null;
            Renderer sideEnergyGrilleRend = null;
            Renderer[] chargeBars = new Renderer[5];
            List<Renderer> ventGlowList = new List<Renderer>();
            List<Renderer> frontHeatFinList = new List<Renderer>();
            List<Renderer> coolantWaterList = new List<Renderer>();

            Vector3 turretCompOffset = new Vector3(0f, -1.05f, 0.25f);
            Vector3 barrelCompOffset = new Vector3(0f, -2.40f, 0f);

            foreach (KeyValuePair<string, Renderer> kv in parts)
            {
                string partName = kv.Key;
                Renderer rend = kv.Value;
                if (rend == null) continue;

                if (partName.EndsWith("WaterLiquid", StringComparison.OrdinalIgnoreCase) ||
                    partName.EndsWith("WaterSight", StringComparison.OrdinalIgnoreCase))
                {
                    coolantWaterList.Add(rend);
                }

                if (partName.StartsWith("Turret_", StringComparison.OrdinalIgnoreCase))
                {
                    rend.transform.SetParent(turretYawPivot.transform, false);
                    rend.transform.localPosition = turretCompOffset;
                    if (partName.EndsWith("SideEnergyGrille", StringComparison.OrdinalIgnoreCase))
                    {
                        sideEnergyGrilleRend = rend;
                    }
                    else if (partName.EndsWith("StatusLed", StringComparison.OrdinalIgnoreCase))
                    {
                        indicatorRend = rend;
                    }
                    else
                    {
                        for (int ci = 0; ci < 5; ci++)
                        {
                            if (partName.EndsWith("ChargeBar_" + ci, StringComparison.OrdinalIgnoreCase))
                            {
                                chargeBars[ci] = rend;
                                break;
                            }
                        }
                    }
                }
                else if (partName.StartsWith("BarrelCore_", StringComparison.OrdinalIgnoreCase))
                {
                    rend.transform.SetParent(barrelPitchPivot.transform, false);
                    rend.transform.localPosition = barrelCompOffset;
                    if (partName.EndsWith("MuzzleGlow", StringComparison.OrdinalIgnoreCase))
                    {
                        muzzleGlowRend = rend;
                    }
                    else if (partName.EndsWith("CoilGlowCore", StringComparison.OrdinalIgnoreCase))
                    {
                        coilGlowCoreRend = rend;
                    }
                    else if (partName.EndsWith("CoilGlowMid", StringComparison.OrdinalIgnoreCase))
                    {
                        coilGlowMidRend = rend;
                    }
                    else if (partName.EndsWith("CoilGlowEdge", StringComparison.OrdinalIgnoreCase))
                    {
                        coilGlowEdgeRend = rend;
                    }
                    else if (partName.EndsWith("IonChannel", StringComparison.OrdinalIgnoreCase))
                    {
                        ionChannelRend = rend;
                    }
                }
                else if (partName.StartsWith("ShroudTop_", StringComparison.OrdinalIgnoreCase))
                {
                    rend.transform.SetParent(barrelPitchPivot.transform, false);
                    rend.transform.localPosition = barrelCompOffset;
                    if (partName.EndsWith("VentFlap", StringComparison.OrdinalIgnoreCase))
                    {
                        rend.transform.SetParent(shroudTopPivot.transform, true);
                    }
                    else if (partName.EndsWith("VentGlow", StringComparison.OrdinalIgnoreCase))
                    {
                        ventGlowList.Add(rend);
                    }
                    else if (partName.EndsWith("FrontHeatFins", StringComparison.OrdinalIgnoreCase))
                    {
                        frontHeatFinList.Add(rend);
                    }
                }
                else if (partName.StartsWith("ShroudBotLeft_", StringComparison.OrdinalIgnoreCase))
                {
                    rend.transform.SetParent(barrelPitchPivot.transform, false);
                    rend.transform.localPosition = barrelCompOffset;
                    if (partName.EndsWith("VentFlap", StringComparison.OrdinalIgnoreCase))
                    {
                        rend.transform.SetParent(shroudBotLeftPivot.transform, true);
                    }
                    else if (partName.EndsWith("VentGlow", StringComparison.OrdinalIgnoreCase))
                    {
                        ventGlowList.Add(rend);
                    }
                    else if (partName.EndsWith("FrontHeatFins", StringComparison.OrdinalIgnoreCase))
                    {
                        frontHeatFinList.Add(rend);
                    }
                }
                else if (partName.StartsWith("ShroudBotRight_", StringComparison.OrdinalIgnoreCase))
                {
                    rend.transform.SetParent(barrelPitchPivot.transform, false);
                    rend.transform.localPosition = barrelCompOffset;
                    if (partName.EndsWith("VentFlap", StringComparison.OrdinalIgnoreCase))
                    {
                        rend.transform.SetParent(shroudBotRightPivot.transform, true);
                    }
                    else if (partName.EndsWith("VentGlow", StringComparison.OrdinalIgnoreCase))
                    {
                        ventGlowList.Add(rend);
                    }
                    else if (partName.EndsWith("FrontHeatFins", StringComparison.OrdinalIgnoreCase))
                    {
                        frontHeatFinList.Add(rend);
                    }
                }
            }

            // 炮口发射点（2x 加长炮管：Blender y=-9.55 -> Unity +Z = 9.58）
            GameObject muzzlePoint = new GameObject("MuzzlePoint");
            muzzlePoint.transform.SetParent(barrelPitchPivot.transform, false);
            muzzlePoint.transform.localPosition = new Vector3(0f, 0f, 9.58f);
            muzzlePoint.transform.localRotation = Quaternion.identity;

            // 为三瓣炮管装甲各自唯一的散热口创建高压冷却蒸汽喷射粒子系统（位于 z=4.00 单散热口处，装甲片翻开时喷出）
            ParticleSystem[] ventSteamSystems = new ParticleSystem[]
            {
                CreateCationVentSteamEmitter("SteamVent_Top", barrelPitchPivot.transform, new Vector3(0f, 0.54f, 4.00f), new Vector3(0f, 1f, -0.20f)),
                CreateCationVentSteamEmitter("SteamVent_BotLeft", barrelPitchPivot.transform, new Vector3(-0.468f, -0.27f, 4.00f), new Vector3(-0.866f, -0.5f, -0.20f)),
                CreateCationVentSteamEmitter("SteamVent_BotRight", barrelPitchPivot.transform, new Vector3(0.468f, -0.27f, 4.00f), new Vector3(0.866f, -0.5f, -0.20f))
            };

            // 炮塔左右侧面能量格栅的蓝色能量蒸汽散逸粒子系统（充能完成时向外持续散逸蓝色蒸汽）
            ParticleSystem[] blueSteamSystems = new ParticleSystem[]
            {
                CreateCationBlueEnergySteamEmitter("BlueEnergySteam_Left", turretYawPivot.transform, new Vector3(1.84f, 1.00f, -1.14f), new Vector3(1f, 0.28f, 0f)),
                CreateCationBlueEnergySteamEmitter("BlueEnergySteam_Right", turretYawPivot.transform, new Vector3(-1.84f, 1.00f, -1.14f), new Vector3(-1f, 0.28f, 0f))
            };

            // 7. 物理碰撞体（Block 层）
            GameObject bodyColObj = new GameObject("CannonBodyCollider");
            bodyColObj.transform.SetParent(rootObj.transform, false);
            bodyColObj.transform.localPosition = Vector3.zero;
            int blockLayer = LayerMask.NameToLayer("Block");
            if (blockLayer >= 0)
            {
                bodyColObj.layer = blockLayer;
            }
            BoxCollider baseCol = bodyColObj.AddComponent<BoxCollider>();
            baseCol.center = new Vector3(0f, 0.34f, 0f);
            baseCol.size = new Vector3(5.80f, 0.68f, 8.80f);

            BoxCollider turretCol = bodyColObj.AddComponent<BoxCollider>();
            turretCol.center = new Vector3(0f, 1.95f, -0.25f);
            turretCol.size = new Vector3(3.40f, 2.30f, 4.10f);

            // 8. 重叠检测盒（必须位于 Ignore Raycast 层）
            GameObject overlapObj = new GameObject("CannonOverlapBox");
            overlapObj.transform.SetParent(rootObj.transform, false);
            overlapObj.transform.localPosition = Vector3.zero;
            overlapObj.layer = overlapLayer;
            BoxCollider overlapCol = overlapObj.AddComponent<BoxCollider>();
            overlapCol.isTrigger = true;
            overlapCol.center = new Vector3(0f, 2.40f, 0f);
            overlapCol.size = new Vector3(5.70f, 4.70f, 8.70f);
            overlapObj.AddComponent<AdvancedCollision>();

            // 9. 挂载核心逻辑与交互组件
            CationCannonNode node = rootObj.GetComponent<CationCannonNode>();
            if (node == null)
            {
                node = rootObj.AddComponent<CationCannonNode>();
            }
            node.turretYawPivot = turretYawPivot.transform;
            node.barrelPitchPivot = barrelPitchPivot.transform;
            node.muzzlePoint = muzzlePoint.transform;
            node.shroudTopPivot = shroudTopPivot.transform;
            node.shroudBotLeftPivot = shroudBotLeftPivot.transform;
            node.shroudBotRightPivot = shroudBotRightPivot.transform;
            node.indicatorRenderer = indicatorRend;
            node.muzzleGlowRenderer = muzzleGlowRend;
            node.coilGlowCoreRenderer = coilGlowCoreRend;
            node.coilGlowMidRenderer = coilGlowMidRend;
            node.coilGlowEdgeRenderer = coilGlowEdgeRend;
            node.ionChannelRenderer = ionChannelRend;
            node.sideEnergyGrilleRenderer = sideEnergyGrilleRend;
            node.ventGlowRenderers = ventGlowList.ToArray();
            node.frontHeatFinRenderers = frontHeatFinList.ToArray();
            node.coolantWaterRenderers = coolantWaterList.ToArray();
            node.chargeBarRenderers = chargeBars;
            node.ventSteamSystems = ventSteamSystems;
            node.blueSteamSystems = blueSteamSystems;

            RaycastInteractable raycast = rootObj.GetComponent<RaycastInteractable>();
            if (raycast == null)
            {
                raycast = rootObj.AddComponent<RaycastInteractable>();
            }
            raycast.InitRaycastables();

            GameObject interactObj = new GameObject("InteractTrigger");
            interactObj.transform.SetParent(rootObj.transform, false);
            interactObj.transform.localPosition = Vector3.zero;
            interactObj.transform.localRotation = Quaternion.identity;
            int interactLayer = LayerMask.NameToLayer("RaycastInteractable");
            if (interactLayer >= 0)
            {
                interactObj.layer = interactLayer;
            }
            BoxCollider interactCol = interactObj.AddComponent<BoxCollider>();
            interactCol.isTrigger = true;
            interactCol.center = new Vector3(0f, 1.65f, 0.25f);
            interactCol.size = new Vector3(5.20f, 3.10f, 7.80f);
            RaycastInteractable_Redirect redirect = interactObj.AddComponent<RaycastInteractable_Redirect>();
            redirect.SetRaycastInteractableTarget(raycast);
            node.interactTriggerObject = interactObj;

            block.onoffColliders = new Collider[] { baseCol, turretCol, interactCol };
            block.blockColliders = new BoxCollider[] { baseCol, turretCol };

            OccupyingComponent occ = rootObj.GetComponent<OccupyingComponent>();
            if (occ != null)
            {
                occ.FindRenderers();
            }

            if (IndustrialRaftPlugin.Log != null)
            {
                IndustrialRaftPlugin.Log.LogInfo(string.Format(
                    "[IndustrialRaft] Built CationCannon 4x6x2 high-detail prefab (template={0}, meshParts={1}, renderers={2})",
                    template != null ? template.name : "none",
                    parts.Count,
                    occ != null && occ.renderers != null ? occ.renderers.Length : 0));
            }

            return block;
        }

        private static ParticleSystem CreateCationVentSteamEmitter(string name, Transform parent, Vector3 localPos, Vector3 emitDirection)
        {
            GameObject psObj = new GameObject(name);
            psObj.transform.SetParent(parent, false);
            psObj.transform.localPosition = localPos;
            psObj.transform.localRotation = Quaternion.LookRotation(emitDirection.normalized, Vector3.forward);

            ParticleSystem ps = psObj.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.65f, 1.25f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(2.2f, 4.0f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.28f, 0.58f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = new Color(0.92f, 0.96f, 1.0f, 0.65f);
            main.gravityModifier = -0.18f;
            main.maxParticles = 96;

            var rotOverLifetime = ps.rotationOverLifetime;
            rotOverLifetime.enabled = true;
            rotOverLifetime.z = new ParticleSystem.MinMaxCurve(-0.9f, 0.9f);

            var emission = ps.emission;
            emission.enabled = false;
            emission.rateOverTime = 24f;

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(0.36f, 0.14f, 2.45f);

            var sizeOverLifetime = ps.sizeOverLifetime;
            sizeOverLifetime.enabled = true;
            AnimationCurve sizeCurve = new AnimationCurve();
            sizeCurve.AddKey(0f, 0.55f);
            sizeCurve.AddKey(0.45f, 1.25f);
            sizeCurve.AddKey(1f, 2.10f);
            sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, sizeCurve);

            var colorOverLifetime = ps.colorOverLifetime;
            colorOverLifetime.enabled = true;
            Gradient grad = new Gradient();
            grad.SetKeys(
                new GradientColorKey[]
                {
                    new GradientColorKey(new Color(0.95f, 0.97f, 1.0f), 0f),
                    new GradientColorKey(new Color(0.84f, 0.88f, 0.92f), 1f)
                },
                new GradientAlphaKey[]
                {
                    new GradientAlphaKey(0.0f, 0f),
                    new GradientAlphaKey(0.62f, 0.15f),
                    new GradientAlphaKey(0.0f, 1f)
                });
            colorOverLifetime.color = new ParticleSystem.MinMaxGradient(grad);

            ParticleSystemRenderer psr = psObj.GetComponent<ParticleSystemRenderer>();
            if (psr != null)
            {
                psr.sharedMaterial = CreateAlphaBlendedParticleMaterial(
                    "IR_Cannon_SteamMat",
                    CreateSoftSteamTexture(),
                    new Color(0.95f, 0.98f, 1.0f, 0.78f));
            }

            return ps;
        }

        private static ParticleSystem CreateCationBlueEnergySteamEmitter(string name, Transform parent, Vector3 localPos, Vector3 emitDirection)
        {
            GameObject psObj = new GameObject(name);
            psObj.transform.SetParent(parent, false);
            psObj.transform.localPosition = localPos;
            psObj.transform.localRotation = Quaternion.LookRotation(emitDirection.normalized, Vector3.up);

            ParticleSystem ps = psObj.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.10f, 1.85f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.55f, 1.15f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.26f, 0.52f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = new Color(0.24f, 0.80f, 1.0f, 0.58f);
            main.gravityModifier = -0.09f;
            main.maxParticles = 64;

            var rotOverLifetime = ps.rotationOverLifetime;
            rotOverLifetime.enabled = true;
            rotOverLifetime.z = new ParticleSystem.MinMaxCurve(-0.6f, 0.6f);

            var emission = ps.emission;
            emission.enabled = false;
            emission.rateOverTime = 14f;

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(1.15f, 0.48f, 0.08f);

            var sizeOverLifetime = ps.sizeOverLifetime;
            sizeOverLifetime.enabled = true;
            AnimationCurve sizeCurve = new AnimationCurve();
            sizeCurve.AddKey(0f, 0.50f);
            sizeCurve.AddKey(0.45f, 1.20f);
            sizeCurve.AddKey(1f, 2.00f);
            sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, sizeCurve);

            var colorOverLifetime = ps.colorOverLifetime;
            colorOverLifetime.enabled = true;
            Gradient grad = new Gradient();
            grad.SetKeys(
                new GradientColorKey[]
                {
                    new GradientColorKey(new Color(0.32f, 0.88f, 1.0f), 0f),
                    new GradientColorKey(new Color(0.14f, 0.52f, 0.96f), 1f)
                },
                new GradientAlphaKey[]
                {
                    new GradientAlphaKey(0.0f, 0f),
                    new GradientAlphaKey(0.56f, 0.20f),
                    new GradientAlphaKey(0.0f, 1f)
                });
            colorOverLifetime.color = new ParticleSystem.MinMaxGradient(grad);

            ParticleSystemRenderer psr = psObj.GetComponent<ParticleSystemRenderer>();
            if (psr != null)
            {
                psr.sharedMaterial = CreateAlphaBlendedParticleMaterial(
                    "IR_Cannon_BlueSteamMat",
                    CreateSoftSteamTexture(),
                    new Color(0.36f, 0.88f, 1.0f, 0.72f));
            }
            return ps;
        }

        private static Material CreateAlphaBlendedParticleMaterial(string matName, Texture2D tex, Color tint)
        {
            // Sprites/Default 在所有 Unity 打包版本中均原生保留且固定开启 SrcAlpha/OneMinusSrcAlpha 透明混合、
            // 关闭深度写入并支持粒子顶点色（startColor / colorOverLifetime），彻底避免 Particles/Standard Unlit
            // 运行时默认不透明或关键字被裁剪导致的“实心方片”问题。
            Shader sh = Shader.Find("Sprites/Default")
                ?? Shader.Find("Legacy Shaders/Particles/Alpha Blended")
                ?? Shader.Find("UI/Default");
            Material mat = new Material(sh);
            mat.name = matName;
            mat.mainTexture = tex;
            mat.color = tint;
            mat.renderQueue = 3000;
            return mat;
        }

        private static Texture2D _cachedSteamTex;
        private static Texture2D CreateSoftSteamTexture()
        {
            if (_cachedSteamTex != null)
            {
                return _cachedSteamTex;
            }
            const int size = 128;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            float half = (size - 1) * 0.5f;

            // 多叶柔和云团（中心主云 + 5 朵偏移副云），外缘严格归零（r >= 0.92），杜绝任何方片边缘
            float[] cx = { 0.00f,  0.22f, -0.24f,  0.14f, -0.16f,  0.02f };
            float[] cy = { 0.00f,  0.14f,  0.10f, -0.20f, -0.16f,  0.26f };
            float[] cr = { 0.62f,  0.42f,  0.44f,  0.40f,  0.38f,  0.36f };
            float[] cw = { 0.85f,  0.55f,  0.52f,  0.48f,  0.46f,  0.44f };

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - half) / half;
                    float ny = (y - half) / half;
                    float rOuter = Mathf.Sqrt(nx * nx + ny * ny);
                    if (rOuter >= 0.94f)
                    {
                        tex.SetPixel(x, y, new Color(1f, 1f, 1f, 0f));
                        continue;
                    }

                    float puff = 0f;
                    for (int k = 0; k < cx.Length; k++)
                    {
                        float dx = nx - cx[k];
                        float dy = ny - cy[k];
                        float d = Mathf.Sqrt(dx * dx + dy * dy) / cr[k];
                        if (d < 1f)
                        {
                            float s = 1f - d;
                            puff += cw[k] * (s * s * (3f - 2f * s));
                        }
                    }

                    float edgeFade = Mathf.Clamp01((0.94f - rOuter) / 0.24f);
                    edgeFade = edgeFade * edgeFade * (3f - 2f * edgeFade);
                    float a = Mathf.Clamp01(puff * 0.72f) * edgeFade;
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }
            tex.Apply();
            _cachedSteamTex = tex;
            return tex;
        }

        private static void StripTemplateVisuals(GameObject rootObj)
        {
            // 移除根节点上原有 MeshRenderer / MeshFilter，保留 Block 与框架组件
            MeshRenderer rootMr = rootObj.GetComponent<MeshRenderer>();
            if (rootMr != null)
            {
                UnityEngine.Object.DestroyImmediate(rootMr);
            }
            MeshFilter rootMf = rootObj.GetComponent<MeshFilter>();
            if (rootMf != null)
            {
                UnityEngine.Object.DestroyImmediate(rootMf);
            }

            // 保留挂有 AdvancedCollision / StableComponent / GizmoBox 的子节点（稳定性检测依赖 GizmoBox），清理其余旧模型子节点
            List<GameObject> toDestroy = new List<GameObject>();
            for (int i = 0; i < rootObj.transform.childCount; i++)
            {
                Transform child = rootObj.transform.GetChild(i);
                bool keepChild = child.GetComponentInChildren<AdvancedCollision>(true) != null
                    || child.GetComponentInChildren<StableComponent>(true) != null
                    || child.GetComponentInChildren<GizmoBox>(true) != null;

                if (!keepChild)
                {
                    toDestroy.Add(child.gameObject);
                }
                else
                {
                    // 如果保留节点本身带有渲染器，移除渲染器但保留碰撞/稳定性组件
                    Renderer[] childRends = child.GetComponentsInChildren<Renderer>(true);
                    for (int r = 0; r < childRends.Length; r++)
                    {
                        UnityEngine.Object.DestroyImmediate(childRends[r]);
                    }
                    MeshFilter[] childFilters = child.GetComponentsInChildren<MeshFilter>(true);
                    for (int f = 0; f < childFilters.Length; f++)
                    {
                        UnityEngine.Object.DestroyImmediate(childFilters[f]);
                    }
                }
            }

            for (int i = 0; i < toDestroy.Count; i++)
            {
                UnityEngine.Object.DestroyImmediate(toDestroy[i]);
            }
        }

        /// <summary>
        /// 彻底清除原版模板（如小方桌）残留的所有 Collider 与 AdvancedCollision，
        /// 避免出现看不见的超高碰撞盒托起掉落物或误触发 X 移除提示。
        /// </summary>
        private static void StripTemplateColliders(GameObject rootObj, Block block, out int overlapLayer)
        {
            // 放置重叠检测盒（AdvancedCollision）必须放在 Ignore Raycast 层（Layer 2）：
            // AdvancedCollision.IsOverlapping 仅读取 BoxCollider 几何范围执行 OverlapBox，不依赖自身所在层；
            // 若放在 Block 层，其巨型 Trigger 会拦截 Raft 的交互射线，导致机器内部/凹陷处的所有控制台按钮无法触发。
            int ignoreRayLayer = LayerMask.NameToLayer("Ignore Raycast");
            overlapLayer = ignoreRayLayer >= 0 ? ignoreRayLayer : 2;

            AdvancedCollision[] oldOverlaps = rootObj.GetComponentsInChildren<AdvancedCollision>(true);
            for (int i = 0; i < oldOverlaps.Length; i++)
            {
                if (oldOverlaps[i] != null)
                {
                    UnityEngine.Object.DestroyImmediate(oldOverlaps[i]);
                }
            }

            Collider[] oldColliders = rootObj.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < oldColliders.Length; i++)
            {
                if (oldColliders[i] != null)
                {
                    UnityEngine.Object.DestroyImmediate(oldColliders[i]);
                }
            }

            if (block != null)
            {
                block.onoffColliders = new Collider[0];
                block.blockColliders = new BoxCollider[0];
            }
        }

        /// <summary>
        /// 若原版模板原本把 StableComponent 放在 colliderPrefab 里，置空 colliderPrefab 前补一个贴底 GizmoBox，
        /// 保证放置与拆地基时的稳定性检测依然正常。
        /// </summary>
        private static void EnsureFallbackStability(GameObject rootObj, Block block, Transform surfaceFrame)
        {
            if (rootObj == null || block == null)
            {
                return;
            }

            StableComponent existing = rootObj.GetComponentInChildren<StableComponent>(true);
            if (existing != null && existing.requiredGizmoColliders != null && existing.requiredGizmoColliders.Length > 0)
            {
                bool hasValidGizmo = false;
                for (int i = 0; i < existing.requiredGizmoColliders.Length; i++)
                {
                    if (existing.requiredGizmoColliders[i] != null)
                    {
                        hasValidGizmo = true;
                        break;
                    }
                }
                if (hasValidGizmo)
                {
                    block.stableComponent = existing;
                    return;
                }
            }

            if (existing == null)
            {
                existing = rootObj.AddComponent<StableComponent>();
            }

            GameObject gizmoObj = new GameObject("FallbackStableGizmo");
            gizmoObj.transform.SetParent(surfaceFrame != null ? surfaceFrame : rootObj.transform, false);
            gizmoObj.transform.localPosition = new Vector3(0f, -0.05f, 0f);
            gizmoObj.transform.localRotation = Quaternion.identity;

            GizmoBox gizmo = gizmoObj.AddComponent<GizmoBox>();
            gizmo.size = new Vector3(0.22f, 0.12f, 0.22f);

            existing.requireAll = true;
            existing.requiredHitCount = 1;
            existing.requiredGizmoColliders = new GizmoBox[] { gizmo };
            block.stableComponent = existing;
        }

        private static GameObject CreateVisualPart(
            string name,
            PrimitiveType primitiveType,
            Transform parent,
            Vector3 localPos,
            Vector3 localScale,
            Quaternion localRot,
            Material material)
        {
            GameObject part = GameObject.CreatePrimitive(primitiveType);
            part.name = name;
            part.transform.SetParent(parent, false);
            part.transform.localPosition = localPos;
            part.transform.localRotation = localRot;
            part.transform.localScale = localScale;

            Collider col = part.GetComponent<Collider>();
            if (col != null)
            {
                UnityEngine.Object.DestroyImmediate(col);
            }

            Renderer rend = part.GetComponent<Renderer>();
            if (rend != null && material != null)
            {
                rend.sharedMaterial = material;
            }
            return part;
        }

        public static GameObject CreateWrenchVisualModel(Transform parent, Vector3 localPos, Quaternion localRot, int layer)
        {
            GameObject visualRoot = new GameObject("IR_WrenchVisual");
            visualRoot.transform.SetParent(parent, false);
            visualRoot.transform.localPosition = localPos;
            visualRoot.transform.localRotation = localRot;
            visualRoot.transform.localScale = Vector3.one;

            Material handleMat = ProceduralAssetFactory.CreateSolidMaterial("IR_Wrench_Handle", new Color(0.88f, 0.40f, 0.12f, 1f), 0.15f, 0.45f, Color.black);
            Material steelMat = ProceduralAssetFactory.CreateSolidMaterial("IR_Wrench_Steel", new Color(0.76f, 0.82f, 0.88f, 1f), 0.80f, 0.65f, Color.black);

            // 握把
            CreateVisualPart("Handle", PrimitiveType.Cube, visualRoot.transform,
                new Vector3(0f, -0.08f, 0f), new Vector3(0.045f, 0.24f, 0.032f), Quaternion.identity, handleMat);

            // 金属颈部
            CreateVisualPart("Shaft", PrimitiveType.Cube, visualRoot.transform,
                new Vector3(0f, 0.12f, 0f), new Vector3(0.036f, 0.22f, 0.022f), Quaternion.identity, steelMat);

            // C 型钳头（底梁 + 左右钳爪）
            CreateVisualPart("JawBase", PrimitiveType.Cube, visualRoot.transform,
                new Vector3(0f, 0.24f, 0f), new Vector3(0.12f, 0.04f, 0.028f), Quaternion.identity, steelMat);
            CreateVisualPart("JawLeft", PrimitiveType.Cube, visualRoot.transform,
                new Vector3(-0.045f, 0.29f, 0f), new Vector3(0.032f, 0.09f, 0.028f), Quaternion.identity, steelMat);
            CreateVisualPart("JawRight", PrimitiveType.Cube, visualRoot.transform,
                new Vector3(0.045f, 0.29f, 0f), new Vector3(0.032f, 0.09f, 0.028f), Quaternion.identity, steelMat);

            ProceduralAssetFactory.SetLayerRecursively(visualRoot, layer);
            visualRoot.SetActive(false);
            return visualRoot;
        }

        public static GameObject CreateWrenchHandObject(Transform parent, int layer, bool includeFallbackVisual)
        {
            GameObject root = new GameObject("IR_Hand_IndustrialWrench");
            root.transform.SetParent(parent, false);
            root.transform.localPosition = Vector3.zero;
            root.transform.localRotation = Quaternion.identity;
            root.transform.localScale = Vector3.one;

            IndustrialWrenchBehaviour behaviour = root.AddComponent<IndustrialWrenchBehaviour>();

            if (includeFallbackVisual)
            {
                GameObject visualRoot = CreateWrenchVisualModel(
                    root.transform,
                    new Vector3(0.32f, -0.26f, 0.58f),
                    Quaternion.Euler(14f, -22f, 18f),
                    layer);
                visualRoot.SetActive(true);
                behaviour.visualRoot = visualRoot.transform;
            }

            ProceduralAssetFactory.SetLayerRecursively(root, layer);
            root.SetActive(false);
            return root;
        }

        public static GameObject CreateWireVisualModel(Transform parent, Vector3 localPos, Quaternion localRot, int layer)
        {
            GameObject visualRoot = new GameObject("IR_WireVisual");
            visualRoot.transform.SetParent(parent, false);
            visualRoot.transform.localPosition = localPos;
            visualRoot.transform.localRotation = localRot;
            visualRoot.transform.localScale = Vector3.one;

            Material blackMat = ProceduralAssetFactory.CreateSolidMaterial("IR_WireHand_Black", new Color(0.10f, 0.11f, 0.13f, 1f), 0.15f, 0.35f, Color.black);
            Material copperMat = ProceduralAssetFactory.CreateSolidMaterial("IR_WireHand_Copper", new Color(0.88f, 0.50f, 0.22f, 1f), 0.85f, 0.70f, Color.black);
            Material redMat = ProceduralAssetFactory.CreateSolidMaterial("IR_WireHand_Red", new Color(0.92f, 0.18f, 0.18f, 1f), 0.10f, 0.45f, Color.black);
            Material blueMat = ProceduralAssetFactory.CreateSolidMaterial("IR_WireHand_Blue", new Color(0.18f, 0.48f, 0.96f, 1f), 0.10f, 0.45f, Color.black);

            // 线圈主体
            CreateVisualPart("SpoolCore", PrimitiveType.Cylinder, visualRoot.transform,
                Vector3.zero, new Vector3(0.12f, 0.04f, 0.12f), Quaternion.Euler(90f, 0f, 0f), blackMat);
            CreateVisualPart("CopperRing", PrimitiveType.Cylinder, visualRoot.transform,
                Vector3.zero, new Vector3(0.08f, 0.045f, 0.08f), Quaternion.Euler(90f, 0f, 0f), copperMat);

            // 伸出的红/蓝线头
            CreateVisualPart("RedLead", PrimitiveType.Cube, visualRoot.transform,
                new Vector3(-0.03f, 0.09f, 0f), new Vector3(0.016f, 0.10f, 0.016f), Quaternion.Euler(0f, 0f, 18f), redMat);
            CreateVisualPart("BlueLead", PrimitiveType.Cube, visualRoot.transform,
                new Vector3(0.03f, 0.09f, 0f), new Vector3(0.016f, 0.10f, 0.016f), Quaternion.Euler(0f, 0f, -18f), blueMat);

            ProceduralAssetFactory.SetLayerRecursively(visualRoot, layer);
            visualRoot.SetActive(false);
            return visualRoot;
        }

        public static GameObject CreateWireHandObject(Transform parent, int layer, bool includeFallbackVisual)
        {
            GameObject root = new GameObject("IR_Hand_CopperWire");
            root.transform.SetParent(parent, false);
            root.transform.localPosition = Vector3.zero;
            root.transform.localRotation = Quaternion.identity;
            root.transform.localScale = Vector3.one;

            root.AddComponent<WireToolBehaviour>();

            if (includeFallbackVisual)
            {
                GameObject visualRoot = CreateWireVisualModel(
                    root.transform,
                    new Vector3(0.28f, -0.22f, 0.50f),
                    Quaternion.Euler(10f, -15f, 0f),
                    layer);
                visualRoot.SetActive(true);
            }

            ProceduralAssetFactory.SetLayerRecursively(root, layer);
            root.SetActive(false);
            return root;
        }
    }
}
