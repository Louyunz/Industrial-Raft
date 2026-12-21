namespace IndustrialRaft.Items
{
    public static partial class CustomItemRegistry
    {
        public static void RefreshLocalization()
        {
            ApplyLocalization(_wrenchItem, "工业扳手",
                "工业化基础工具。左键切换工业机器转速与启停，右键拆除设备上的电缆连接头。");
            ApplyLocalization(_generatorItem, "工业原型电机",
                "需要燃料驱动的工业发电机原型。放置后默认静止，按 E 添加木板或生物燃料启动，紧邻甲板电缆可自动并网供电。");
            ApplyLocalization(_powerCableItem, "甲板电缆",
                "固定在木筏甲板上的工业电缆建筑。相邻铺设会自动拼接成电网并自动接入紧邻的发电机，带实时通电指示灯。");
            ApplyLocalization(_cableConnectorItem, "电缆连接头",
                "末端双极接线头。手持后左键依次点击甲板电缆接线盒和附近的电池充电座即可接入供电，右键取消或拆除。");
            ApplyLocalization(_batteryBankItem, "工业储电模块",
                "容量 3600Wh 的电网储能电池组。发电盈余时自动蓄电、发电不足时自动放电补足；储存电量会随时间少量自放电。紧邻甲板电缆自动并网，按 E 切换工作模式。");
            ApplyLocalization(_industrialLampItem, "航海工业电灯",
                "废土航海风鹅颈搪瓷铁笼立灯（额定 15W）。紧邻甲板电缆自动并网，也可使用电缆连接头接入底座红/蓝接线柱；按 E 开关照明。");
            ApplyLocalization(_electricEngineItem, "重型电动推进引擎",
                "3x3 甲板中央大明轮电动船用引擎（额定 180W，承重 250 地基）。接入电网后按 E 启停，按 R 或扳手左键切换前进/倒船，可与原版引擎叠加推力。");
            ApplyLocalization(_electricKnifeItem, "电动高频刀",
                "高效率电动近战与劈砍工具（高伤害、快攻速、广攻击距离，可砍断任务藤蔓）。使用时消耗电量，耗尽不损毁，可放入工具充电站或按 R 消耗背包电池充电。");
            ApplyLocalization(_electricBowItem, "电磁复合弓",
                "高效率电动助推复合弓（2.6 倍蓄力速度、1.45 倍高初速弹道）。使用时消耗电量与箭矢，耗尽不损毁，可放入工具充电站或按 R 用电池充电。");
            ApplyLocalization(_electricAxeItem, "电动链锯斧",
                "高效率电动伐木与拆解斧（4.4 倍速拆除建筑、双倍砍树效率）。使用时消耗电量，耗尽不损毁，可放入工具充电站或按 R 用电池充电。");
            ApplyLocalization(_electricShovelItem, "电动震动铲",
                "高效率电动挖掘铲（3 倍速挖土堆、双倍挖宝进度、更长作业距离）。使用时消耗电量，耗尽不损毁，可放入工具充电站或按 R 用电池充电。");
            ApplyLocalization(_toolChargingStationItem, "工具充电站",
                "电动工具专用磁感应充电台（充电功率 60W，充满自动 0W 待机）。紧邻甲板电缆自动并网，也可使用电缆连接头接入正面红/蓝接线柱；手持电动工具按 E 放入或取回。");
            ApplyLocalization(_metalDustItem, "金属矿粉",
                "原金属矿经工业粉碎机研磨而成的精细金属矿粉。放入工业电弧炉即可高效冶炼为金属锭（1 份原矿 → 2 份矿粉 → 2 块金属锭）。");
            ApplyLocalization(_copperDustItem, "铜矿粉",
                "原铜矿经工业粉碎机研磨而成的精细铜矿粉。放入工业电弧炉即可高效冶炼为铜锭（1 份原矿 → 2 份矿粉 → 2 块铜锭）。");
            ApplyLocalization(_titaniumDustItem, "钛矿粉",
                "原钛矿经工业粉碎机研磨而成的精细钛矿粉。放入工业电弧炉即可高效冶炼为钛锭（1 份原矿 → 2 份矿粉 → 2 块钛锭）。");
            ApplyLocalization(_oreCrusherItem, "工业粉碎机",
                "双辊工业破碎机（工作负载 80W，空闲 0W 待机）。可将金属/铜/钛原矿粉碎为双倍矿粉（25% 伴生沙子），也可将石头粉碎为沙子或从废料回收金属矿粉。按 E 投料（Shift+E 批量），按 R 取回产物。");
            ApplyLocalization(_electricArcFurnaceItem, "工业电弧炉",
                "三相石墨电极高温电弧冶炼炉（工作负载 140W，空闲 0W 待机）。无需木板燃料，可高速冶炼精矿、矿粉或原矿为金属锭，并可快速将沙子烧制成玻璃。按 E 投料（Shift+E 批量），按 R 取回产物。");
            ApplyLocalization(_purifiedMetalDustItem, "湿法金属精矿浆",
                "金属矿粉经海水湿式磁选后的含水精矿浆（含水分与氯盐），需送入工业化学电解槽电积提纯为电解纯铁晶。");
            ApplyLocalization(_purifiedCopperDustItem, "湿法铜精矿浆",
                "铜矿粉经海水泡沫浮选后的含水精矿浆（含水分与浮选盐分），需送入工业化学电解槽电解精炼为阴极电解铜晶。");
            ApplyLocalization(_purifiedTitaniumDustItem, "湿法钛精矿浆",
                "钛矿粉经海水重磁选后的含水精矿浆（含水分与氯盐），需送入工业化学电解槽经克罗尔氯化还原为海绵钛晶块。");
            ApplyLocalization(_oreWasherItem, "工业洗矿磁选机",
                "3×3 湿法调浆与永磁筒式磁选机组（工作负载 100W，空闲 0W 待机）。将 2 份矿粉经调浆、湿式磁选与脱水刮板洗选为 3 份湿法精矿浆（附带黏土/沙子/金属矿粉副产物，供化学电解槽提纯至 4 倍产出），也可将 2 份沙子水洗淘出 1 份黏土。对准右侧投料口按 E 投料（Shift+E 批量），对准左侧出料区按 E 领取成品。");
            ApplyLocalization(_electrolyticMetalCrystalItem, "电解纯铁晶",
                "湿法金属精矿浆经氯盐电积析出的干燥高纯电解铁晶。投入工业电弧炉极速真空重熔即可铸成金属锭（1 原矿 → 2 矿粉 → 3 湿法精矿浆 → 4 电解晶 → 4 金属锭）。");
            ApplyLocalization(_electrolyticCopperCrystalItem, "阴极电解铜晶",
                "湿法铜精矿浆经湿法电解精炼在阴极沉积的干燥 99.99% 电解铜晶。投入工业电弧炉极速重熔即可铸成铜锭（1 原矿 → 4 铜锭）。");
            ApplyLocalization(_spongeTitaniumCrystalItem, "海绵钛晶块",
                "湿法钛精矿浆经克罗尔氯化与电化学还原制得的干燥多孔海绵钛晶块。投入工业电弧炉真空电弧重熔即可铸成钛锭（1 原矿 → 4 钛锭）。");
            ApplyLocalization(_chemicalElectrolyzerItem, "工业化学电解槽",
                "3×3 高功率直流电化学精炼与氯碱电解机组（工作负载 180W，空闲 0W 待机）。将 3 份湿法精矿浆经酸浸溶料、阴极电积、桁车吊运与液压剥片精炼为 4 份电解晶/海绵钛（实现 4 倍矿石产出并伴生爆炸粉末/金属矿粉），也可将 4 份沙子配合卤水电解制取爆炸粉末。对准右侧酸浸投料口按 E 投料（Shift+E 批量），对准左侧出料区按 E 领取成品。");
            ApplyLocalization(_phasedArrayRadarItem, "相控阵雷达",
                "4×4 甲板宽、3 层高的舰载四面有源相控阵雷达塔（额定 160W）。兼容原版天线与 4 位剧情频率调谐体系，可追踪周边岛屿、测绘周边地形并实时锁定 500m 内生物目标。需搭配独立部署的【相控阵雷达终端】进行操作与阳离子炮火控引导。按 E 开关雷达电源。");
            ApplyLocalization(_cationCannonItem, "舰载阳离子炮",
                "4×6 甲板、2 层高的重型舰载高能阳离子炮塔（充能 320W / 满能待机 20W）。需配合相控阵雷达与独立【相控阵雷达终端】进行火控锁定与开火指令，射程 500m，对主目标造成 500 点高额直接伤害并对落点 12m 内敌对/野生生物造成 220 点等离子溅射伤害。按 E 开关机。");
            ApplyLocalization(_radarTerminalItem, "相控阵雷达终端",
                "军用舰桥/CIC 三联屏实体按钮操控终端与阳离子炮火控台（约 2×1 甲板、1 层高，额定 40W，无弹窗纯实景交互）。三块屏幕实时渲染 PPI 扫描屏、4 位剧情频率导航屏与阳离子炮火控屏；直接瞄准台面 22 组实体按钮、4 位频率旋钮、轨迹球、红色武器保险护罩或主雷达屏按 E 即可完成全部雷达与火控操控！");
            ApplyLocalization(_conveyorBeltItem, "自动化传送带",
                "1×1 甲板模块化工业传送带（承载面高 0.65m，自动对齐 1.5m 地基网格）。相邻铺设自动识别并变形为直线/90°左弯/90°右弯，紧邻工业加工机、原型电机或原版储物箱时自动生成防尘对接滑槽与爬坡桥并实现全自动装卸。按 E 放上/取回物料（Shift 批量），按 R 暂停/启动，工业扳手左键切换 1x/2x 速率。");
            ApplyLocalization(_conveyorSplitterItem, "智能分拣分流器",
                "1×1 工业三向分拣与均衡分流枢纽（后进，前/左/右三出）。默认对所有连通出口轮询均衡分流；对准左/右侧青色过滤箱手持任意物品按 E 即可设定该侧专属分拣过滤（空手按 E 清除），自动将沙子/黏土/爆炸粉末等副产物精准分流至侧方储物箱而不污染主产线。");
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
