# Changelog

All notable changes to **Industrial Raft** will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

### Added
- 初始化 Git 仓库与基础项目目录结构。
- 添加 `.gitignore`、`.gitattributes`、`.editorconfig` 等工程规范配置。
- 搭建最小可运行的 BepInEx + Harmony 插件骨架（`com.industrialraft.core` v0.1.0）及一键编译部署脚本 `scripts/build.ps1`。
- 实现自定义物品注册表与示例内容：**工业扳手**（可合成、手持、使用）与**工业原型电机**（可合成、放置、拆除返还、燃料驱动与实时旋转/往复/指示灯动画）。
- 新增**铜质电线**（`IR_CopperWire`，树叶 + 铜锭合成）与基础电网系统：支持红/蓝双极引线 + 黑色下垂主电缆 3D 渲染、发电机/风力涡轮机直连原版用电器电池槽供电，以及电线/扳手右键拆线回收。
- 重构布线体系为**甲板电缆建筑（`IR_Placeable_PowerCable`）+ 末端电缆连接头（`IR_CableConnector`）**：电缆固定铺设在甲板网格上并支持 6 方向自动拼接与紧邻发电机自动并网；末端连接头改用包围盒顶部精准定位与防穿板安全弧线，彻底消除穿模问题。
- 优化电缆与接线头细节：整体压低电缆/接线盒高度并基于真实电池槽渲染器精准贴合电极；支持甲板垂直跨层与墙面走线（`DPS.Floor` + `DPS.Wall` 双 Prefab 动态拼接）；多段连接中仅在首尾、分支及外接连接头处显示接线盒，中间直通段自动隐藏，拐角仅显示紧凑圆角弯头。
- 新增**功率与电路过载跳闸系统（`PowerRatings` + 独立子网结算）**：按原版电池耐久速率（`10 W = 1 BatteryUse/min`）动态读取风力涡轮机、生物燃料充电器、工业原型电机与所有原版用电器的实时发/用电功率；运行时按真实负载比例消耗燃料，当总耗电超过总发电时触发过载跳闸、红橙闪烁告警并切断供电，支持对准电缆/发电机按 `E` 或工业扳手左键查看功率并合闸复位。
- 新增**工业储电模块（`IR_Placeable_BatteryBank`，ID `90005`）**：容量 `3600 Wh`、最大充/放电 `240 W / 360 W`，支持紧邻甲板电缆自动并网或末端连接头接入；发电盈余时自动蓄电、发电不足时自动放电补足缺口防跳闸，并带有随时间与荷电率微升的涓流自放电（基准 `0.15 W`）；机身配备正面 5 段式实时电量灯条与顶部状态指示灯，按 `E` 可在`自动 / 仅充电 / 仅放电`三档间切换。
- 新增**航海工业电灯（`IR_Placeable_IndustrialLamp`，ID `29006`）**与嵌入式 OBJ 网格加载管线（`ObjMeshLoader`）：使用 Blender 5.3.0 参数化建模 Raft 废土航海风鹅颈搪瓷铁笼立灯（风化拼接木底座、铸铁法兰与鹅颈管、黄铜管箍与拨动开关、海风青绿/暖白双面搪瓷灯罩、6 筋防护铁丝笼、半透明玻璃泡与发光钨丝，共 `6,568` 三角面），内嵌打包至 `IndustrialRaft.dll`；额定耗电 `15 W`，支持紧邻甲板电缆自动并网或电缆连接头精准接入红/蓝接线柱，按 `E` 或工业扳手左键开关照明（跳闸时闪烁红橙警示并支持按 `E` 合闸）。
- 新增**重型电动推进引擎（`29007`）**、**高效率可充电电动工具套装（`29008`–`29011`）**与**工具充电站（`29012`）**：含 3×3 中央大明轮推进、嵌入式 FMOD 3D 空间音效、60W 磁感应充电台与电量耗尽保护机制。
- 新增**1x / 2x / 3x / 4x 矿物倍增工业产线（`29013`–`29025`）**：包含工业粉碎机（`CRSH`）、工业洗矿磁选机（`WASH`）、工业化学电解槽（`ELEC`）、工业电弧炉（`EFRC`）及对应中间产物与独立物料库（`assets/models/items/`），支持统一传送带接口尺寸标准、无重叠分区 `E` 键交互与全设备出料滚筒队列推进动画。
- 重构**原版兼容适配层（`Compat/`）**：将自定义号段迁移至 `short` 安全区间 `29001`–`29025`（透明兼容旧存档 `90001`–`90025` 与历史溢出号段），收口全项目私有反射并在启动期自检。
- 新增**公共高精度零件库与程序化扭曲管线（`assets/models/common_parts/`）**：建立 14 件可跨机器复用的高精度模板零件（TEFC 驱动电机、零重叠标准化传送带进出料口、立式斜面控制柜、防水仪表箱、模块化底板、方形功率表、圆形指针表、5 段进度灯条、蘑菇头急停、三档旋钮、重型拉闸手柄、启停双键、护罩警示灯、防水双极接线盒）；支持导入时按种子施加 Raft 废土程序化扭曲（自动锁定贴合面并保护精密运动件不变形）与自动导出 `*_instruments.txt` 枢轴清单。
- 升级**Cycles 多通道 PBR 烘焙与 DX11 法线管线**：在 Blender 烘焙脚本引入 `srgb_rgba()` 色彩空间校准解决 Albedo 提亮发粉问题，在 `ProceduralAssetFactory.CreateBakedPbrMaterial` 增加 Windows DX11 DXT5nm 法线通道重排解决强光过曝，并率先在工业粉碎机完成样板落地。
- 新增**模块化控制面板交互框架（`IControllableMachine` + `InstrumentInteractNode` + `IndustrialInstrumentAnimator`）**：按 `*_instruments.txt` 自动为指针表、拉闸、急停、三档旋钮（节能 `0.6x` / 标准 `1.0x` / 超频 `1.5x`）与启停双键生成沿外法线延伸（`0.26m–0.34m`）的 `RaycastInteractable` 碰撞体与实时遥测动画；通过 `ResolveRuntimeRigs()` 动态回绑规避 Unity 克隆嵌套列表引用丢失问题，并完整接入加工机速率/电网负荷结算、本地存档与房主权威联机同步。
- 为**全部 4 台矿物加工机**（工业粉碎机、工业电弧炉、工业洗矿磁选机、工业化学电解槽）统一接入 `build_modular_control_console()` 模块化可交互控制台，内置 4 组确定性“摇骰子”布局引擎（顶部斜面排布含跨区互换、门板排布、侧拉闸高度、可选螺栓加强底板与警示牌自动避让），实现四机造型零重样。
- 新增**`F8` 碰撞体与交互体实时可视化调试层（`UI/ColliderDebugOverlay.cs`）**：双通道渲染 16m 内实体碰撞体（绿）、交互区（青）、面板仪表/开关（橙黄）与放置重叠盒（紫）线框，左上角 HUD 实时列出准星 5m 内按距离排序的射线命中详情；原测试套装发放快捷键移至 `F7`。
- 修复建筑放置重叠盒拦截交互射线问题：`CustomItemRegistry.StripTemplateColliders()` 将所有 `*OverlapBox`（`AdvancedCollision`）统一迁移至 `Ignore Raycast`（Layer 2），并收紧四机 `colConsole` 与电弧炉 `FurnaceOutputInteractZone`，彻底消除控制台射线遮挡。
- 升级 `scripts/build.ps1` 为自动扫描模式，自动收集并内嵌 `assets/models/`（排除 `common_parts/`）下的全部 `.obj`、烘焙 PBR `.png` 贴图与 `*_instruments.txt` 清单，并补充引用 `UnityEngine.IMGUIModule.dll` 与 `UnityEngine.TextRenderingModule.dll`。
- 新增**自动化传送带（`IR_Placeable_ConveyorBelt`，ID `29029`）与智能分拣分流器（`IR_Placeable_ConveyorSplitter`，ID `29030`）**全套代码与 Blender 5.3 Cycles 4 通道 PBR 烘焙建模：
  - **模块化 3D 资产**：为传送带构建 4 套共享 `1024×1024` PBR 图集的高精度废土工业模型（直线 `conveyor_belt_straight.obj`、90° 左弯 `conveyor_belt_turn_left.obj`、90° 右弯 `conveyor_belt_turn_right.obj` 与标准化防尘对接罩 `conveyor_belt_dock.obj`），为分拣分流器构建带装甲玻璃观察顶窗、气动摆动拨板与双侧过滤指示箱的 `conveyor_splitter.obj`，并离线导出 Cycles 3D 物品图标。
  - **连续点对点样条物流网络（`ConveyorToolBehaviour` + `ConveyorPathMath` + `ConveyorSplineMeshBuilder` + `ConveyorBeltSpan` + `ConveyorNetworkManager`）**：
    - 选定起点（机器出料口/分拣器出口/原版储物箱/传送带末端/自由甲板）与终点，在两点间实时预览并生成连续 3D 工业传送带（含开档式 H 型甲板支撑架、自动平接电弧炉 `1.78m` 高位进料口与共享人字纹 UV 滚动皮带）；按 `R` 可在**优先直线连接（正交直线+圆角）**与**优先最短路径（紧凑 C1 样条）**间实时切换，单件传送带物品支持最长 `10.0m`（最多同时运载 20 件物料，支持多段自由接力）。
    - **与电线完全零碰撞**：连续传送带不生成地面 `Block` 碰撞体与 `AdvancedCollision` 重叠盒，H 型支撑脚中心留空且分拣器底部碰撞体抬高至 `14cm` 以上，电线与传送带可完全自由放置于同一位置。
    - **机器内部平滑出料转移（`StagingConveyorAnimator`）**：全部 4 台矿物加工机连接传送带后，产出物会先在机器内部 9 滚筒台上持续向传送带出口平滑滚动，抵达接口口沿瞬间零瞬移无缝滑入外部传送带；完整接入本地存档（`CONVEYOR|...`）、房主权威联机同步、工业扳手切速/拆带与纯逻辑单元测试。
