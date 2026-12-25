# Industrial Raft（木筏重工）架构说明

面向《Raft》的 BepInEx + Harmony 工业化 Mod（当前版本 `0.5.0`，插件 GUID `com.industrialraft.core`）。

> **快速上手**：如果你要新增一台建筑/机器，请直接阅读 [新增建筑 / 机器接入速查表](adding-new-machines.md)（涵盖最小改动清单、分步接入、Prefab Helpers、Compat API 与避坑指南）；水管与流体供给体系详见 [水管与流体供给系统架构说明](water-pipe-system.md)。

## 1. 运行时与构建模型

- **双模兼容构建**：提供 SDK 风格 `src/IndustrialRaft/IndustrialRaft.csproj`（供 IDE 导航与重构），同时保留 `scripts/build.ps1` 直接调用 .NET Framework `csc.exe` 递归编译 `src/IndustrialRaft/**/*.cs`，输出轻量插件目录 `build/IndustrialRaft/`（`IndustrialRaft.dll` 约 `784 KB` + `Assets/`）并默认增量部署到 `Raft\BepInEx\plugins\IndustrialRaft\`。
- **依赖程序集**：Raft `Managed` 目录下的 `mscorlib`、`netstandard`、`System`、`System.Core`、`Assembly-CSharp`、`com.rlabrecque.steamworks.net`、`UnityEngine`（Core/ImageConversion/Physics/ParticleSystem/Animation/InputLegacy/IMGUI/TextRendering/UI）、`FMODUnity.dll` 以及 `BepInEx.dll`、`0Harmony.dll`。
- **外置优先 + 内嵌兜底资源管线**：`scripts/build.ps1` 自动扫描 `assets/models/` 下除 `common_parts/` 外的 `.obj`、Cycles 烘焙贴图（`*_albedo.png` / `*_normal.png` / `*_metgloss.png` / `*_ao.png`）、仪表枢轴清单（`*_instruments.txt`）、`assets/textures/icons/icon_*.png` 物品图标、WAV 音频、`assets/localization/*.{txt,bin}` 语言表与字库以及 `assets/config/*.json` 数值配置，默认按 `models/`、`textures/`、`manifests/`、`icons/`、`audio/`、`localization/`、`config/` 增量同步到插件同级 `Assets/` 目录，由 `Utils/AssetResourceLoader.cs` 优先读取外部文件并自动回退到内嵌 Manifest 资源（传入 `-EmbedAssets` 仍可打包单文件自包含 DLL，传入 `-ExportIcons` 可在编译前自动增量导出图标）。

## 2. 模块分层与职责

| 目录 / 文件 | 核心职责 |
| :--- | :--- |
| `Core/PluginInfo.cs` | 插件元信息与自定义物品号段常量（`29001`–`29056`，位于 `RGD_Slot` `short` 安全区间） |
| `Core/ModLog.cs` | **零内部依赖全局日志门面**：由 `IndustrialRaftPlugin.Awake` 一次性注入 `ManualLogSource`，彻底解除 `Compat` / `Utils` / `Systems` / `Machines` / `Client` 对插件装配入口的反向依赖 |
| `Core/GameConfigRuntime.cs` | **统一外部配置与本地化运行时桥接器**：在 `Awake` 阶段集中将纯 C# `GameConfigStore` 与 `LocalizationStore` 绑定到 `AssetResourceLoader.ReadAllText` 和 `ModLog` 日志通道，并执行启动期一次性加载，确保全项目配置与翻译文件均由单一入口加载 |
| `Core/IndustrialRaftPlugin.cs` | BepInEx 入口：启动期解析运行角色（`ServerOnly` / `ListenHost` / `ClientOnly`）、调用 `GameConfigRuntime.EnsureInitialized()`、配置项绑定（`F8` 开关调试面板）、启动期反射自检、按角色装配 `ServerModule` 与 `ClientModule`、统一离局清理订阅及 `Update` 驱动 |
| `Core/RuntimeRole.cs` & `IRuntimeModule.cs` & `ServerModule.cs` & `ClientModule.cs` & `RuntimeServices.cs` | **S-C 分离运行时骨架**：根据配置与无头服务器信号自动解析运行角色（已纳入 `tests/` 单测）；`ServerModule` 承接权威电网/传送带 Tick、持久化与联机同步，`ClientModule` 承接表现装饰、HUD/VFX/Audio 服务与客户端专属补丁，通过 `RuntimeServices` 注入真实实现或 `NullServices` |
| `Client/Decorators/*` | **客户端 Prefab 视觉装饰层**（`ClientPrefabVisualDecorator` 拆分为 8 个 partial 文件：核心入口与通用工具 `*.cs`、电力 `*.Power.cs`、干法加工 `*.DryProcessors.cs`、湿法加工 `*.WetProcessors.cs`、雷达与终端 `*.Radar.cs`、阳离子炮 `*.Cannon.cs`、物流与洒水器 `*.LogisticsAndSprinkler.cs`、垃圾压缩与无人机交易占位视觉 `*.DroneTrading.cs`）：负责 OBJ/PBR/AO 材质装配、占位模型构建、仪表盘绑定与电池槽接头模型挂载，`ServerOnly` 下零加载 |
| `Client/Presenters/*` | **客户端表现呈现器层**（`IClientPresenter.cs`、`ConveyorBeltVisualPresenter.cs`、`InductionCookerVisualPresenter.cs`、`IndustrialLampVisualPresenter.cs`、`RadarTerminalMfdPresenter*.cs`、`DroneTradingScreenPresenter.cs`、`WaterPipeVisualSyncer.cs`）：将三联屏 MFD 与无人机交易站 3D 屏幕光栅渲染、水管 6 向弯管联动、电磁炉/传送带/电灯 3D 表现与逻辑节点彻底解耦，`ServerOnly` 下不挂载 |
| `Client/Services/*` & `Client/NullServices.cs` | **客户端离散服务与服务端零开销空实现**：`ClientAudioService`（FMOD 3D 音效）、`ClientHudService`（HUD 提示）、`ClientVfxService`（阳离子炮光束/冲击帧/电弧炉爆炸特效）；`ServerOnly` 模式下注入 `NullServices`（零贴图/零音频/零特效开销） |
| `Compat/GameReflection.cs` | **原版私有反射适配层**：100% 统一收口全项目全部原版私有字段/方法反射绑定（含水管弯管图集、原版物品 3D 模型解析与转基因作物/海鸥反射），并在 `Awake` 执行一次性 `ValidateAll()` 自检告警 |
| `Compat/ItemRegistryCompat.cs` | **原版物品与存档契约兼容层**：强制校验 `short` 安全号段（`1..32766`）与防原版 ID 冲突、兜底 `ItemInstance_Recipe.NewCost` 防研究台异常、统一管理放置模板映射，并透明迁移旧存档 `90001..90025` 与历史溢出号段 `24465..24489` |
| `Compat/RaftGameFacade.cs` | **运行时高频游戏门面**：统一封装 HUD 提示/隐藏、原版菜单状态（`IsAnyMenuOpen`）与按键输入（`IsInteractButtonDown` / `IsRotateButtonDown` / `IsButtonDown`）、木筏 `lockedPivot` 坐标转换、Layer 常量、主机/读档状态与唯一 `OnSessionCleanup` 离局清理事件 |
| `Compat/VanillaItemModelResolver.cs` | **原版物品 3D 模型兼容解析器**：按 6 级视觉保真优先级采集并归一化原版 `PoolManager` / `CookingSlot` / `ItemObjectEnabler` / `UseItemController` / `PlayerEquipment` / `Buildable` 3D 模型（缺失时回退原版丢弃纸盒），供 `Utils/IndustrialItemVisuals.cs` 复用 |
| `Items/Registry/*` | **自定义物品与建筑注册子模块**（`CustomItemRegistry` 拆分为 12 个 partial 文件：核心目录/注册 `CustomItemRegistry.cs`、数据化中文本地化 `*.Localization.cs`、模板/碰撞体/粒子公共助手 `*.PrefabHelpers.cs`，以及按领域拆分的 `*.ToolsAndPropulsion.cs`、`*.PowerPrefabs.cs`、`*.DryProcessorPrefabs.cs`、`*.WetProcessorPrefabs.cs`、`*.RadarPrefabs.cs`、`*.CannonPrefabs.cs`、`*.LogisticsPrefabs.cs`、`*.SprinklerPrefab.cs`、`*.DroneTradingPrefabs.cs`） |
| `Items/IndustrialWrenchBehaviour.cs` | 工业扳手：左键调速/换向/查电网/合闸复位/开关电灯，右键拆除端点连接头并返还（所有变更均经 `IndustrialNetworkSync` 路由） |
| `Items/MultimeterBehaviour.cs` | **工业万用表**：加载 Blender 建模资产（`multimeter.obj` + 烘焙 Contact AO `multimeter_ao.png`），复用原版 `MetalDetector` 手部挂点与 `Index_32_MetalDetector` 动画始终持握在手中；对准甲板电缆、悬空连接线（`PowerWireVisual.TryHitRay` 贝塞尔曲线射线命中）、电缆连接头按左键展示子网发电/负载/负载率与储能总览，对准电容、电池或任意工业设备按左键则同时展示该设备的实时工作状态、模式/挡位/开关、单机功率与核心进度条（电量/燃料/加工进度/液位/充能），全部渲染在自身 256×256 背光 LCD 上（右键或切槽收回，HUD 仅保留极简操作提示） |
| `Client/WireConnectionController.cs` & `Items/WireToolBehaviour.cs` | **客户端全局接线控制器（严格 S-C 分离）**：仅在 `HasClient` 角色下由 `ClientModule` 挂载（`ServerOnly` 零开销）；按 `E` 放入电池槽时消耗 1 个连接头，无需再手持或额外扣物品，直接对准已安装的连接头按左键即可起线并实时预览、左键点击目标端点完成连线、右键取消或断线（不返还额外物品，取回统一按 `E` 从电池槽拿取） |
| `Patches/ItemRegistrationPatches.cs` | `ItemManager` 生命周期与旧号段 `GetItemByIndex` 兼容映射、唯一 `Helper.OnLeaveGame` 清理广播、`Settings.LocalizeItemsDirectly`、建筑放置规则代理（`SO_BlockQuadType` / `SO_BlockCollisionMask`）、`UseItemController.Awake` 手持挂点注入 |
| `Patches/BatteryPowerPatches.cs` | **电池槽电缆连接头挂载与电网供电（S-C 分离）**：向原版 `Battery.itemEnabler.itemConnections` 注入 `IR_CableConnector`（与普通电池互斥，一槽一接头，原生 `RGD_Battery` 持久化），客户端经 `RuntimeServices.VisualDecorator.DecorateCableConnectorSlotModel` 挂载木板双极 3D 模型（`ServerOnly` 零视觉开销），在插入连接头且电网供电期间免扣耐久驱动设备并屏蔽 `BatteryCharger` 对连接头充电 |
| `Patches/PropulsionPatches.cs` | 拦截 `RaftVelocityManager.RecalculateMotors`、`EngineControls`（启停/换向一键联动）及 `BlockCreator`（1.5m 网格吸附与中央镂空水池放置校验） |
| `Patches/RadarCompatPatches.cs` | 兼容原版天线/接收器体系（运行中的相控阵雷达辅助原版 `Reciever.CheckSignal` / `Update` 维持信号）与偶数宽度大建筑（2×2 / 2×3 / 4×4 / 4×6）0.75m 半格网格吸附 |
| `Patches/SaveLoadPatches.cs` | 拦截 `SaveAndLoad.SaveWorld` / `RestoreRGDGame`，挂载世界存档 Sidecar 读写与读档前状态重置 |
| `Patches/NetworkSyncPatches.cs` | `ChatManager.Deserialize` Prefix 静默拦截 `"\u0001IRNET|"` 联机同步包 |
| `Systems/IStatefulMachine.cs` | **通用有状态机器契约**：统一定义机器类型 ID、状态序列化/反序列化与房主权威指令执行接口 |
| `Systems/MachineStateRegistry.cs` | 机器实例注册表（按 `Block.ObjectIndex` 主定位 + Raft 本地坐标兜底定位）与 `StateCodec`（`InvariantCulture` 无区域性 KV 编解码） |
| `Systems/PowerGridPersistence.cs` | 世界级快照引擎（`VERSION=2` 通用格式，兼容 `VERSION=1`）：统一服务磁盘 Sidecar 存档持久化与联机全量快照序列化/应用 |
| `Systems/IndustrialNetworkSync.cs` | 房主权威联机同步层：指令转发、单机增量状态广播、3 秒周期全量快照收敛、末端接线与跳闸复位同步 |
| `Systems/Config/*` | **零 Unity 依赖 JSON 数值配置子模块**（`GameConfigModels.cs`、`GameConfigStore.cs`）：统一解析 `assets/config/items.json`、`machines.json`、`recipes.json`、`tech_tree.json`、`trash_compactor.json`、`drone_trading.json`、`assembler_recipes.json`、`mining.json`（已纳入 `tests/` 单测）；缺失文件或畸形字段保持空值并去重记录错误日志 |
| `Systems/Power/*` | **工业电网子模块（零 `Machines` 反向依赖）**：含通用节点契约 `IPowerGridNode.cs`（`IPowerGridNode` / `IPowerCableNode` / `IPowerGeneratorNode` / `IPowerStorageNode` / `IPowerConsumerNode`）、轻量端点模型 `PowerEndpoint.cs`、零 Unity 依赖纯数值求解器与拓扑几何判定 `PowerBalanceSolver.cs`（已纳入 `tests/` 单元测试）、统一注册/接线门面 `PowerGridManager.cs`（`RegisterNode`/`UnregisterNode`/`GetNodesSnapshot<T>()`）、邻接图与 BFS 拓扑 `PowerGridManager.Topology.cs`、子网能量结算与跳闸 `PowerGridManager.Evaluation.cs`、功率换算基准 `PowerRatings.cs` 及 3D 电缆视觉 `PowerWireVisual.cs` |
| `Systems/Fluids/*` | **原版水管与燃油管直连流体供给子模块**（详见 [water-pipe-system.md](water-pipe-system.md)）：零 Unity 依赖储罐逻辑与入水口几何 `FluidTankLogic.cs`、净室 3D 6 邻域管网 BFS 与 6 向弯管位掩码求解器 `WaterPipeNetworkSolver.cs`（均已纳入 `tests/` 单测），以及运行时适配器 `VanillaFluidSupplyAdapter.cs`（淡水管/储水箱/电动净水器拓扑与 64 项 `SO_TileBitmaskAsset_Pipe_Water` 弯管联动）与 `VanillaFuelSupplyAdapter.cs` + `Client/Presenters/FuelPipeVisualSyncer.cs`（严格识别 `Placeable_Pipe_Fuel` / `Placeable_FuelTank` / `Placeable_BiofuelExtractor` 及通用 `IFluidPipeBiofuelSource` 自定义产油源与原版受油端 `VanillaFuelSinkHandle`，支持 64 项 `SO_TileBitmaskAsset_Pipe_Fuel` 弯管联动、房主权威按需抽油与产油端向原版油罐/用油设备主动输油） |
| `Systems/Logistics/*` | **组合式自动化物流与连续传送带底座**：物理端口子物体 `AutomationPortNode.cs`、统一能力接口 `AutomationPortTypes.cs`、纯 C# 通用缓冲仓 `MachineItemBuffer.cs`、零 Unity 依赖 3D 样条路径规划器 `ConveyorPathMath.cs`（支持 `StraightFirst` 优先直线圆角与 `ShortestPath` 最短路径）与可变长度车道/分拣路由器 `ConveyorLaneSimulator.cs`（均已纳入 `tests/` 单测）、程序化连续样条传送带网格生成器 `ConveyorSplineMeshBuilder.cs`、原版储物箱适配器 `VanillaStoragePortAdapter.cs`、全局端口管理器 `LogisticsManager.cs` 及连续传送带网络总控 `ConveyorNetworkManager.cs` |
| `Systems/OreProcessingRecipes.cs` | 现实世界矿物倍增配方表（粉碎 1→2 矿粉 + 伴生沙子、电弧炉免木板高速冶炼与砂烧玻璃） |
| `Systems/Genetics/*` & `Patches/GeneEditorPatches.cs` | **转基因与植物基因工程子模块**：零 Unity 依赖基因目录 `PlantGeneCatalog.cs`（覆盖 15 种原版多基因植物与 14 种单特性正/负面基因，ASCII `IRG2\|I=...\|G=...` 支持无限叠层并兼容 V1）、纯逻辑编辑器状态机与成功率模型 `GeneEditorLogic.cs`（已纳入 `tests/` 单测）、运行时转基因作物注册表 `TransgenicPlantRegistry.cs`（同步持久化 `PLANTGENE\|<objIdx>\|<encoded>` 至世界快照），以及共享/客户端分离补丁 `GeneEditorPatches.cs`（抗旱/干渴、速生/迟缓、蜂箱传粉、海鸥免疫/招引、无限叠加掉落、收获新种子继承基因并清空不稳定度、悬浮框与堆叠隔离） |
| `Machines/DeckCableNode.cs` | 贴面甲板/墙面电缆节点：动态 6 向管段拉伸（支持电器全长贴合臂）、直通/弯头/接线盒形态切换与电网状态指示灯 |
| `Machines/PrototypeGeneratorAnimator.cs` | 工业原型电机（实现 `IStatefulMachine`，组合挂载 `fuel_in` `AutomationPortNode`）：燃料管理、1x/2x/3x 挡位、按电网负载动态调耗油与动画、房主权威自动化供料 |
| `Machines/PowerExpansionLogic.cs` & `WindTurbineNode.cs` / `SolarPanelNode.cs` / `BiofuelTurbineNode.cs` | **发电与能源扩展包**：零 Unity 纯逻辑 `WindTurbineLogic` / `SolarPanelLogic` / `BiofuelTurbineLogic`（已纳入 `tests/` 单测）及三台电网发电节点：`WindTurbineNode`（`WIND`，免燃料海风/高度/航速动态发电 `65–150W` 与实时叶片转速联动）、`SolarPanelNode`（`SOLAR`，随原版昼夜时钟 `sin^1.25` 曲线 `0–180W` 光伏发电，夜间 `0W`）与 `BiofuelTurbineNode`（`BIOTURB`，`600W/1200W/1800W` 三挡大功率生物燃料涡轮机组，支持 `BioFuel` 加料、传送带 `fuel_in` 与后方 `-Z` 流体管道接口预留） |
| `Machines/BatteryBankNode.cs` | 工业储电模块（实现 `IStatefulMachine`）：`36Wh` 长效储能、三档模式（自动/仅充电/仅放电）、低自放电（`0.2W`）与 5 段电量灯条 |
| `Machines/CapacitorBankNode.cs` | 电容模块（实现 `IStatefulMachine`，TypeId `CAP`）：`6Wh` 脉冲电容、超高充放倍率（`720W` 充电 / `1200W` 放电）、较高自放电（`1.5W`）、三档模式与电光青 5 段电量灯条，用于吸收阳离子炮与超频产线瞬间高峰用电 |
| `Machines/IndustrialLampNode.cs` | 航海工业电灯（实现 `IStatefulMachine`）：25W 负载、开关控制、兼容 `RaftAAALighting` 阴影代理的点光源与视觉同步 |
| `Machines/ElectricEngineNode.cs` | 重型电动推进引擎（实现 `IStatefulMachine`）：3×3 中央大明轮、320W 负载、250 地基承重（冗余 300 半速）、前进/倒船换向与明轮/操纵杆动画 |
| `Machines/ToolChargingStationNode.cs` | 工具充电站（实现 `IStatefulMachine`，TypeId `CHRG`）：额定 `120W` 磁感应充电台（充满自动 `0W` 待机），按 `E` 放入/取回电动工具、实时 3D 展示槽内工具与 5 段进度灯条，拆毁自动返还工具 |
| `Machines/Processors/*` | 通用工业加工机子模块：核心协调者 `IndustrialProcessorNode.cs`（Facade）+ 交互/持久化 `*.Interaction.cs`，策略化工艺流水线 `ProcessorPipelines.cs`（`IProcessorPipeline` / `CrusherProcessorPipeline` / `BatchProcessorPipeline`），独立物流适配器 `ProcessorLogisticsAdapter.cs`，零 Unity 依赖分步出料器 `BatchDischargeStepper.cs`（已纳入 `tests/` 单测），共享暂存队列动画器 `StagingConveyorAnimator.cs`，以及独立视觉组件目录 `Visuals/`（`ProcessorVisualBase` 与 4 台机器专属 `*VisualController`）、`FurnaceInteractZone.cs`、`FurnaceExplosionVfx.cs`；全系挂载 `main_in` / `main_out` `AutomationPortNode` 并支持房主权威输入与主/副产物交替输出，覆盖 `CRSH` `150W`、`WASH` `220W`、`ELEC` `360W` 与 `EFRC` `260W` |
| `Machines/IControllableMachine.cs` | **模块化控制面板契约**：定义 `MachineTelemetry` 遥测快照与 `IControllableMachine` 接口（拉闸、急停、档位切换、启停与实时功率/负载读取） |
| `Machines/IndustrialInstrumentAnimator.cs` | **通用仪表联动动画与自动绑定器**：读取 `*_instruments.txt` 自动创建指针/拉闸/旋钮/按钮枢轴与沿外法线定向延伸的 `RaycastInteractable` 碰撞体，运行时通过 `ResolveRuntimeRigs()` 在克隆实例上回绑并按 `MachineTelemetry` 驱动实时动画 |
| `Machines/InstrumentInteractNode.cs` | **控制件射线交互代理**：自动挂载于仪表/开关子碰撞体上，处理准星实时查表与按 `E` 触发拉闸、急停、切档、启停操作 |
| `Machines/Radar/*` | **相控阵雷达与军用 CIC 终端子模块**：含独立式相控阵雷达塔 `PhasedArrayRadarNode.cs`（`RADAR`，`320W`）、纯实体三联屏终端 `RadarTerminalNode.cs`（核心状态与 `*.Controls.cs` 物理控件/远程舰控，三联屏光栅绘制与键帽图例由 `Client/Presenters/RadarTerminalMfdPresenter*.cs` 经 `Utils/PixelCanvasRenderer.cs` 承接）及物理交互代理 `RadarTerminalControlNode.cs` |
| `Machines/CationCannon/*` | **舰载阳离子炮子模块**：核心火控与状态 `CationCannonNode.cs`（`CANNON`，充能 `720W` / 待机 `50W`，每发消耗 `200` 单位淡水，雷达选定目标后即刻带惯性重型持续追踪 `24°/s` 水平、`14°/s` 俯仰，发射前 `0.52s` 同步前置击穿音效 `cseq`，500 直接 + 12m 220 溅射伤害），以及独立特效组件 `CationBeamVfx.cs`（击穿/发射音效 100m 线性衰减、全员爆炸声、木筏/落点近距离开火与起爆视角摇晃、纵向多点与宽限窗口冲击帧判定）、`CationImpactFrameOverlay.cs`（4 阶段漫画冲击帧与独立无漂移震屏）、`CationEvaCrossExplosion.cs`（2D 赛璐璐 EVA 十字光柱爆炸） |
| `Machines/Logistics/*` | **物流自动化节点子模块**：连续样条传送带 `ConveyorBeltSpan.cs`、三向分拣分流器 `ConveyorSplitterNode.cs` 与原版储物箱侧挂自动化漏斗 `StorageHopperNode.cs` |
| `Machines/SmallSprinkler*.cs` | **小型洒水器子模块**：零 Unity 纯逻辑 `SmallSprinklerLogic.cs`（5×5 正方形覆盖、跨层高度过滤、功率需求与 1×1 入水口几何）与运行时节点 `SmallSprinklerNode.cs`（`SPRNK`，喷洒 `60W` / 待机 `10W`，后方 `-Z` 蓝色法兰直连原版淡水管网、仅限淡水、前置液位视窗与顶部旋转喷头） |
| `Machines/IndustrialDesalinator*.cs` & `IndustrialWaterTank*.cs` | **淡水与液体闭环子模块**：零 Unity 纯逻辑 `IndustrialDesalinatorLogic.cs` / `IndustrialWaterTankLogic.cs`（已纳入 `tests/` 单测）及两台实现通用 `IFluidPipeFreshWaterSource` 接口的管网节点：`IndustrialDesalinatorNode`（`DESAL`，`180W` 运行 / `15W` 待机，海面直吸无限产淡水 `12/s` 或手动海水 1:1 淡化，后置 `-Z` 蓝色法兰供水，带低频水泵循环音效）与 `IndustrialWaterTankNode`（`WTANK`，`0W` 无源 `1200` 淡水缓冲罐，`-Z`/`+Z` 双口直通，`Producer` 优先蓄水与双罐液位均衡，断电无缝兜底供水，正面 `1.34m` 可视化液位窗实时升降） |
| `Machines/InductionCooker*.cs` & `Client/Presenters/InductionCookerVisualPresenter.cs` | **烹饪锅燃料槽电磁炉子模块（严格 S-C 架构）**：零 Unity 纯逻辑 `InductionCookerLogic.cs`、共享/服务端权威节点 `InductionCookerNode.cs`（`INDCOOK`，烹饪 `120W` / 待机 `10W`，挂载于原版 `CookingTable_Pot` 并接入工业电网，通电免木板无限燃料）、共享/客户端分离补丁 `Patches/InductionCookerPatches.cs`（`InductionCookerSharedPatches` / `InductionCookerClientPatches`）与客户端专属视觉呈现器 `InductionCookerVisualPresenter.cs`（`ServerOnly` 零网格开销） |
| `Machines/EjectionSeat/*` | **电磁弹射座椅子模块**：零 Unity 纯逻辑 `EjectionSeatLogic.cs`（参数步进/限幅、弹道顶点高度与水平射程估算、硬地面高速撞击动能追加伤害曲线）、运行时主控 `EjectionSeatNode.cs`（`EJECT`，充能 `280W` / 满能待机 `25W`，4s 电容充能、平滑转向/俯仰、1.45m 电磁滑车弹射与附属 3D 终端实时 CJK LCD + 9 键物理调参）、交互代理 `EjectionSeatInteractZone.cs` 与抛射飞行驱动 `EjectionFlightController.cs`（突破原版水平速度钳制、保留原版重力与落水无伤、高空硬地面砸落致死）；座椅在客户端自动克隆原版 `Placeable_Sofa` 模型并剥离交互脚本 |
| `Machines/GeneEditor/*` | **转基因编辑器子模块**：主控节点 `GeneEditorNode.cs`（`GENED`，工作 `240W` / 待机 `20W`，4s 提取/写入，支持样本舱/磁盘插槽 3D 实时展示与 256×180 实时 CJK 点阵 LCD 屏显基因条目与进度）与物理交互代理 `GeneEditorInteractZone.cs`（样本舱、磁盘槽、提取/写入/切换/擦除 4 枚物理按键） |
| `Machines/DroneTrading/*` | **工业垃圾压缩与无人机交易子模块**：零 Unity 纯逻辑 `TrashCompactorLogic.cs` 与 `DroneTradingStationLogic.cs`（含 320×256 屏幕行命中测试，均已纳入 `tests/` 单测）、`TrashCompactorNode.cs`（`COMPACT`，2×3 甲板，`180W` 运行 / `10W` 待机，按 `trash_compactor.json` 积分表每 `150` 点压缩产出 1 块 `Trashcube`，后 `-Z` 进料 / 前 `+Z` 出料传送带接口）与 `TrashCompactorControlNode.cs`、`DroneTradingStationNode.cs`（`DRONETRD`，2×2 甲板，`240W` 运行 / `20W` 待机，按 `drone_trading.json` 交易清单自动派遣四旋翼无人机消耗 `Trashcube` 兑换材料，左 `-X` 收垃圾块 / 右 `+X` 输出材料）与 `DroneTradingControlNode.cs`（搭配 `DroneTradingScreenPresenter` 3D 点阵屏选品；当前采用程序化占位模型） |
| `Machines/Biofuel/*` | **工业生物燃料工厂子模块**：零 Unity 纯逻辑 `BiofuelFactoryLogic.cs`（严格生物质 + 蜂蜜双原料发酵/精馏、双通用进料口自动分流、管网保底留存与富余自动装罐，已纳入 `tests/` 单测）与运行时主控 `BiofuelFactoryNode.cs`（`BIOFAC`，实现 `IFluidPipeBiofuelSource` / `IControllableMachine` / `IPowerConsumerNode`，3×3 奇数格吸附，`180W` 运行 / `15W` 待机，支持左右双通用传送带进料口、前左成品罐装 `BioFuel` 出料口及后方 `-Z` 原版燃油管直连供油） |
| `Machines/Mining/*` | **浅海/深海自动采矿平台子模块**：零 Unity 纯逻辑 `ShallowMiningLogic.cs`（8 类浅海目标位掩码筛选、320×256 终端行命中与收割状态机）与 `DeepMiningLogic.cs`（确定性坐标海床矿脉 `DeepSeabedVeinModel`、世界共享有限储量账本 `DeepSeabedVeinLedger`、钻头消耗/淡水冷却与含钛矿产出，均已纳入 `tests/` 单测）；运行时节点 `ShallowMiningPlatformNode.cs`（`SHALMN`，2×2 海面层、`160W` 运行 / `15W` 待机，真实扫描并销毁半径 `28m` 浅海岛礁水下原版 `PickupItem`/`PickupItem_Networked` 资源点，搭配 `ShallowMiningControlNode.cs` 与 `ShallowMiningScreenPresenter.cs` 3D 筛选终端）与 `DeepMiningPlatformNode.cs`（`DEEPMINE`，3×3 海面层+中央镂空水井、`420W` 运行 / `25W` 待机，强制后 `-Z` 接入淡水管网冷却并消耗 `IR_Item_MiningDrillBit`，内置 `DeepMiningScreenPresenter.cs` 320×256 声呐探测终端；两台均支持 `+Z` 传送带出料，当前采用 `ClientPrefabVisualDecorator.Mining.cs` 程序化占位模型） |
| `UI/DebugPanelUI.cs` | **统一可视化调试面板（`F8`）**：集成了物品与套装发放、碰撞箱调试开关以及阳离子炮冲击帧分阶段预览与音效试听 |
| `UI/ColliderDebugOverlay.cs` | **碰撞体与交互体实时可视化调试层**：由 `F8` 调试面板开关，基于 Unity `GL` 双通道渲染 16m 内实体碰撞体（绿）、交互区（青）、面板仪表/军用终端实体按钮（橙黄）与放置重叠盒（紫）线框，并在左上角 HUD 实时列出准星 5m 内按距离排序的射线命中详情 |
| `Utils/AssetResourceLoader.cs` | **统一资源加载器**：优先从插件同级 `Assets/` 目录索引读取外部模型、PBR 贴图、仪表清单、WAV 音频、JSON 配置与本地化语言表，缺失时自动回退至内嵌 Manifest 资源；同时提供独立于 `Assets/` 之外的运行时二进制缓存目录 `GetCacheDirectory()`（`<pluginDir>/Cache/`，失败时回退 `%TEMP%\IndustrialRaftCache`）及外置文件元数据查询 `TryGetExternalFileInfo` 供缓存自动失效校验 |
| `Utils/LocalizationStore.cs` | **全局唯一本地化加载与查询中心**（零 Unity 依赖，已纳入 `tests/` 单测）：统一负责 `assets/localization/zh_CN.txt` 的加载、转义解析与缓存，对外提供 `T(key)` / `T(key, args)`（兼容 `Get` / `Format`）驱动全部物品名/描述、极简操作型玩家 HUD 提示与雷达 MFD 文本（当前 `311` 条活跃键，废弃键与死代码同步清理）；缺失翻译文件、缺失条目或格式化失败时直接返回原始键名供游戏内显示，并按 key 去重记录错误日志 |
| `Utils/PixelCanvasRenderer.cs` | **通用软件光栅画布与点阵文本渲染器**：集中承载 `cjk_font_12px.bin` GB2312 12×12 与 5×7 ASCII 点阵绘制原语（`FillRect` / `DrawText` / `DrawTextCentered` / `DrawTextRight` / `MeasureTextWidth` / `TruncateTextToWidth` 等），供雷达 MFD、超级计算机屏幕、万用表 LCD、电磁弹射终端与转基因编辑器共享，消除业务层对 `Client/Presenters` 的跨层逆向依赖 |
| `Utils/ObjMeshLoader.cs` | **高性能 OBJ 网格加载器**：零分配 ASCII 字节流解析 + 紧凑二进制磁盘缓存（`Cache/mesh_*.irmesh`，按源文件大小与修改时间自动失效）+ `ParsedPart` 懒加载网格构建（`InstantiateParts` 仅构建并计算实际命中的标准或平铺 UV0 Mesh 的切线）+ Blender 右手系到 Unity 左手系转换 |
| `Utils/ProceduralAssetFactory.cs` / `*.Icons.cs` | 程序化 PBR 材质工厂与烘焙图集加载器：`CreateWeatheredMaterial` 支持 `Parallel.For` 多核并行生成、`Color32[]` 零冗余装箱、磁盘紧凑缓存（`Cache/mat_*.irmat`）及 `Apply(true, true)` 释放 CPU 贴图副本；`LoadBakedAoDetailTexture` 使用 256 项预计算 LUT 加速线性/伽马转换；`CreateBakedPbrMaterial` 处理 Cycles 烘焙 PBR 图集与 Windows DX11 DXT5nm 法线通道重排；物品图标通过 `LoadItemIcon(uniqueName)` 加载 `Assets/icons/icon_<UniqueName>.png` |

## 3. 核心交互与数据流

```mermaid
flowchart TD
    BepInEx["IndustrialRaftPlugin (Awake / Update)"] --> Harmony["Harmony Patches"]
    BepInEx --> Tick["PowerGridManager.Tick() (0.2s)"]
    BepInEx --> NetSync["IndustrialNetworkSync.Tick()"]
    BepInEx --> Persist["PowerGridPersistence.TickPendingRestore()"]

    Harmony --> Reg["CustomItemRegistry (29001-29035)"]
    Harmony --> BatPatch["BatteryPowerPatches"]
    Harmony --> SavePatch["SaveLoadPatches"] --> Persist
    Harmony --> NetPatch["NetworkSyncPatches"] --> NetSync

    Obj["嵌入式 OBJ / 烘焙 PBR / 仪表清单"] --> Loader["ObjMeshLoader & ProceduralAssetFactory"] --> Prefabs["自定义 Prefab & UseItemController 挂点"]
    Reg --> Prefabs

    Machines["DeckCable / Generator / BatteryBank / Lamp / Processor"] -->|拓扑注册| Tick
    Machines -->|IStatefulMachine 注册| StateReg["MachineStateRegistry"]
    Tools["WireTool / IndustrialWrench / E键与仪表盘交互"] -->|RequestMachineCommand / Link / Breaker| NetSync

    StateReg <--> Persist
    Persist <-->|"Export / Apply WorldSnapshot (VERSION=2)"| NetSync

    Tick --> BFS["BuildAdjacencyGraph + BFS 独立子网"]
    BFS --> Eval["EvaluateSubnetwork"]
    Ratings["PowerRatings (反射读取原版字段)"] --> Eval
    Eval --> BatPatch
    Eval --> Machines
```

## 4. 自定义物品与建筑清单

所有自定义物品预留 `29001`–`29999` 号段，既避开原版低号段 `UniqueIndex`，又严格处于原版 `RGD_Slot.itemIndex` 的 `short` 安全区间（`1..32766`）内；历史 `90001`–`90025` 及溢出 `24465`–`24489` 存档由 `Compat/ItemRegistryCompat` 透明迁移：

| ID | UniqueName | 中文名 | 放置类型 | 配方 | 关键参数 |
| :--- | :--- | :--- | :--- | :--- | :--- |
| `29001` | `IR_IndustrialWrench` | 工业扳手 | 手持工具 | 木板 x1 + 塑料 x1 | 左键操作/复位，右键拆接头 |
| `29002` | `IR_Placeable_PrototypeGenerator` | 工业原型电机 | `DPS.Floor` | 木板 x2 + 塑料 x2 | `1x=120W / 2x=240W / 3x=360W`，燃料上限 `180s`（生物燃料 `+90s` / 木板 `+30s`） |
| `29003` | `IR_Placeable_PowerCable` | 甲板电缆 | `DPS.Floor` + `DPS.Wall` | 树叶 x2 + 铜锭 x1 | 贴面高 `1.7cm`，直径 `3.2cm`，最多 6 条动态邻接臂 |
| `29004` | `IR_CableConnector` | 电缆连接头 | 电池槽放置 + 手持拉线 | 树叶 x1 + 铜锭 x1 | 像电池一样按 `E` 放入原版电池槽（一槽一接头、与电池互斥、贴合原版 `BatteryHolder.001` 充电线），支持就近甲板电缆自动并网或手持左键拉线（最大 `5.0m`），使用 `cable_connector.obj` + `cable_connector_ao.png` |
| `29005` | `IR_Placeable_BatteryBank` | 工业储电模块 | `DPS.Floor` | 塑料 x4 + 铜锭 x4 | 容量 `36Wh`，最大充/放 `240W / 360W`，基准自放电 `0.2W` |
| `29006` | `IR_Placeable_IndustrialLamp` | 航海工业电灯 | `DPS.Floor` | 木板 x2 + 塑料 x1 + 铜锭 x1 + 玻璃 x1 | 额定耗电 `25W`，暖金点光源（`range=14`，`intensity=2.4`） |
| `29007` | `IR_Placeable_ElectricEngine` | 重型电动推进引擎 | `DPS.Floor` | 木板 x12 + 塑料 x8 + 铜锭 x8 | 3×3 中央大明轮，额定 `320W`，承重 `250` 地基（冗余至 `300` 半速），支持前进/倒船与原版引擎叠加推力 |
| `29008`–`29011` | `IR_Tool_Electric*` | 电动高频刀 / 电磁复合弓 / 电动链锯斧 / 电动震动铲 | 手持工具 | 金属锭 + 螺栓 + 电路板 + 电池 | 高效率充能工具，耗尽停在 `Uses=1` 不损毁，通过工具充电站或按 `R` 消耗背包电池充能 |
| `29012` | `IR_Placeable_ToolChargingStation` | 工具充电站 | `DPS.Floor` | 金属锭 x2 + 塑料 x4 + 铜锭 x2 + 电路板 x1 | 充电负载 `120W`（充满 `0W` 待机），约 `6.7s` 从 `0%` 充至 `100%`，紧邻甲板电缆自动并网或接正面红/蓝接线柱 |
| `29013`–`29015` | `IR_Item_MetalDust` / `CopperDust` / `TitaniumDust` | 金属矿粉 / 铜矿粉 / 钛矿粉 | 堆叠材料（20） | 工业粉碎机加工产出 | 矿物倍增中间产物，放入工业电弧炉 1:1 冶炼为对应金属锭 |
| `29016` | `IR_Placeable_OreCrusher` | 工业粉碎机 | `DPS.Floor` | 金属锭 x4 + 铜锭 x2 + 螺栓 x4 + 废料 x6 | 额定 `150W`（空闲 `0W`），1 原矿 → 2 矿粉（+25% 沙子），1 石头 → 2 沙子，2 废料 → 1 金属矿粉 |
| `29017` | `IR_Placeable_ElectricArcFurnace` | 工业电弧炉 | `DPS.Floor` | 金属锭 x6 + 铜锭 x4 + 电路板 x1 + 玻璃 x2 | 额定 `260W`（空闲 `0W`），免木板高速冶炼电解晶/矿粉/原矿为金属锭（1x/2x/4x），1 沙子 → 1 玻璃；**直接投入含水湿法精矿浆会引发水汽爆沸喷炉爆炸** |
| `29018`–`29020` | `IR_Item_PurifiedMetalDust` / `PurifiedCopperDust` / `PurifiedTitaniumDust` | 湿法金属精矿浆 / 湿法铜精矿浆 / 湿法钛精矿浆 | 堆叠材料（20） | 工业洗矿磁选机加工产出 | 4 倍产线中间湿法浸出产物（含水与氯盐，直接入电弧炉会喷炉炸毁，须送入工业化学电解槽电积提纯） |
| `29021` | `IR_Placeable_OreWasher` | 工业洗矿磁选机 | `DPS.Floor` | 金属锭 x4 + 铜锭 x4 + 塑料 x6 + 电路板 x1 + 玻璃 x2 | 额定 `220W`（空闲 `0W`），储水 `160`、每批耗水 `20`（淡水/海水皆可），2 矿粉 → 3 湿法精矿浆（附带湿式磁选尾泥/浮选尾砂/钛铁矿伴生铁粉），2 沙子 → 1 黏土 |
| `29022`–`29024` | `IR_Item_Electrolytic*` / `SpongeTitaniumCrystal` | 电解纯铁晶 / 阴极电解铜晶 / 海绵钛晶块 | 堆叠材料（20） | 工业化学电解槽加工产出 | 4 倍产线电化学精炼干燥产物，放入工业电弧炉极速真空重熔 1:1 铸锭 |
| `29025` | `IR_Placeable_ChemicalElectrolyzer` | 工业化学电解槽 | `DPS.Floor` | 金属锭 x6 + 铜锭 x6 + 电路板 x2 + 玻璃 x4 + 电池 x1 | 额定 `360W`（空闲 `0W`），储水 `240`、每批耗水 `35`（淡水/海水皆可），3 湿法精矿浆 → 4 电解晶（附带爆炸粉末/金属矿粉副产），4 沙子 → 1 爆炸粉末 |
| `29026` | `IR_Placeable_PhasedArrayRadar` | 相控阵雷达 | `DPS.Floor` | 金属锭 x14 + 铜锭 x10 + 电路板 x4 + 钛锭 x6 + 玻璃 x2 | 4×4 甲板 × 3 层高（`6.0m × 6.0m × 7.26m`），额定 `320W`，4 面八角 AESA 相控阵桅杆（4×4 模块化 RMA 阵元 + 两侧液冷机组 + 顶层旋转 IFF/导航扫描条），兼容原版天线与剧情频率，需配合独立终端操作 |
| `29027` | `IR_Placeable_CationCannon` | 舰载阳离子炮 | `DPS.Floor` | 金属锭 x20 + 钛锭 x12 + 铜锭 x16 + 电路板 x6 + 玻璃 x6 | 4×6 甲板 × 2 层高（`6.0m × 9.0m × 4.84m`），充能 `720W` / 满能待机 `50W`，冷却淡水容量 `200` / 每发耗水 `200`，射程 `500m`，主目标 `500` 直接伤害 + 12m 范围 `220` 溅射伤害（高精度模块化 Blender 建模 + Cycles 烘焙 PBR + 发射后 120° 三瓣散热护甲展开喷蒸汽） |
| `29028` | `IR_Placeable_RadarTerminal` | 相控阵雷达终端 | `DPS.Floor` | 金属锭 x6 + 铜锭 x6 + 电路板 x4 + 玻璃 x4 + 塑料 x6 | 约 2×1 甲板 × 1 层高（`2.08m × 1.18m × 1.94m`），额定 `80W`，现实舰桥 CIC 三联屏战术雷达与阳离子炮火控台（带轨迹球、4 位调频旋钮、护罩火控面板、抗风浪不锈钢扶手与 3 块动态程序化屏幕），可独立布置在船桥舱室 |
| `29029` | `IR_Placeable_ConveyorBelt` | 自动化传送带 | 手持铺设工具 | 废料 x2 + 塑料 x2 + 木板 x1 + 铜锭 x1 | 连续点对点工业传送带（单件最长 `10.0m`，可接力延长）；左键选定起点/终点实时 3D 预览，按 `R` 切换**优先直线连接 / 优先最短路径**；零地面碰撞与甲板电缆自由共位，机器内产物沿 9 滚筒平滑滚抵接口后无缝上带 |
| `29030` | `IR_Placeable_ConveyorSplitter` | 智能分拣分流器 | `DPS.Floor` | 金属锭 x2 + 铜锭 x2 + 塑料 x2 + 电路板 x1 + 玻璃 x1 | 1×1 甲板三向工业分拣枢纽（后进，前/左/右三出，碰撞体底部抬高 `14cm` 与甲板电线无碰撞共位），内置气动摆动拨板与装甲观察顶窗；默认三向轮询均衡分流，对准左/右青色过滤箱手持物品按 `E` 设定专属分拣过滤并悬浮展示 3D 图标 |
| `29031` | `IR_Placeable_StorageHopper` | 工业漏斗 | `DPS.Wall`（箱侧附着） | 金属锭 x2 + 铜锭 x1 + 塑料 x2 + 电路板 x1 | 安装在原版小/中/大储物箱侧面的自动化装卸漏斗；接入传送带后自动识别提取（箱→带）/放入（带→箱）方向，支持顶部过滤盒物品筛选与扳手切速 |
| `29032` | `IR_Placeable_SmallSprinkler` | 小型洒水器 | `DPS.Floor` | 金属锭 x4 + 铜锭 x4 + 塑料 x6 + 电路板 x1 + 玻璃 x2 + 螺栓 x4 | 1×1 地基奇数格居中，5×5 正方形（±3.85m、垂直 ±1.21m）自动浇水；水电双供（喷洒 `60W` / 待机 `10W` / 关闭 `0W`，仅限淡水，容量 `120`、每块耕地耗水 `6`），后方 `-Z` 蓝色标准入水法兰 `(0, 0.14, -0.75)` 直连原版淡水管网，前方 `+Z` 双极接线柱 `(±0.06, 0.255, +0.438)` 接入工业电网，支持手持淡水容器按 `E` / `Shift+E` 手动灌水 |
| `29033` | `IR_InductionCooker` | 电磁炉 | 嵌入原版烹饪锅燃料槽 | 金属锭 x4 + 铜锭 x4 + 电路板 x2 + 玻璃 x2 + 塑料 x4 | 堆叠 5；手持对准原版 `CookingTable_Pot` 燃料槽按 `E` 嵌入（`Shift+E` 拆下返还），支持甲板电缆自动并网或电缆连接头手动接线；烹饪 `120W` / 待机 `10W`，通电且未跳闸即视作无限燃料不消耗木板，断电或跳闸自动停热；严格 S-C 架构（`InductionCookerNode` 纯逻辑 + `InductionCookerVisualPresenter` 客户端 3D 渲染） |
| `29034` | `IR_Multimeter` | 万用表 | 手持工具 | 塑料 x4 + 铜锭 x2 + 玻璃 x1 + 废料 x2 | 堆叠 1；手持对准甲板电缆、悬空飞线、电缆连接头或任意并网设备按左键，抬起 3D 万用表至眼前并在 256×256 自发光 LCD 屏幕上实时显示当前子网的发电功率、当前负载/超载需求、16 段负载率条、发电/用电设备数及储能电量与充放电功率；右键收起 |
| `29035` | `IR_Placeable_CapacitorBank` | 电容模块 | `DPS.Floor` | 铜锭 x12 + 金属锭 x6 + 钛锭 x4 + 电路板 x4 + 塑料 x6 + 玻璃 x4 | 1×1 地基，堆叠 5；容量 `6Wh`，最大充/放 `720W / 1200W`，基准自放电 `1.5W`；开放式钢架 + 6 支圆柱高压电容罐 + 瓷瓶铜排 + 5 段电光青电量灯条，与电池组按最大功率比例分摊充放电，自然承接瞬时峰值负载 |
| `29036` | `IR_Placeable_EjectionSeat` | 电磁弹射座椅 | `DPS.Floor` | 金属锭 x16 + 铜锭 x16 + 钛锭 x6 + 电路板 x6 + 高级电池 x2 + 塑料 x8 | 2×2 甲板，堆叠 1；充能 `280W` / 满能待机 `25W`（4s 满能）；下方为重型转向盘 + 俯仰液压机构 + 双轨电磁加速线圈（Blender 建模 + Contact AO），座舱复用原版沙发（`Placeable_Sofa`）模型；右前角附带 3D 参数终端（实时 LCD 弹道预览 + 9 颗物理键调仰角 `15°–80°`、方向 `0°–355°`、速度 `15–75 m/s`、倒计时 `0–10s`），坐上即自动倒计时弹射，落水无伤、高速砸硬地面生死有命 |
| `29037` | `IR_Placeable_GeneEditor` | 转基因编辑器 | `DPS.Floor` | 金属锭 x10 + 铜锭 x8 + 钛锭 x4 + 电路板 x4 + 玻璃 x4 + 塑料 x8 | 2×1 甲板，堆叠 2；工作 `240W` / 待机 `20W`（提取 `4.0s` / 写入 `5.0s`）；左侧玻璃生物隔离样本舱 + 中部单基因磁盘槽 + 右侧 256×180 实时 CJK 诊断 LCD + 4 枚物理键（提取/写入/切换基因/擦除）；支持从 15 种多基因原版植物（含负面基因）挑选提取单条基因，并以净复杂度+不稳定度成功率模型无限叠加写入种子（失败销毁种子，收获新种子清空不稳定度） |
| `29038` | `IR_Item_GeneDataDisk` | 基因数据磁盘 | 数据存储介质 | 塑料 x4 + 铜锭 x2 + 电路板 x1 | 堆叠 1，严格存储 `1` 条单特性基因（耐久 `1` 空盘 / `2` 已录 1 条）；基因数据编码于 `ItemInstance.exclusiveString`（`IRG2\|`），写入时非破坏性读取可反复复用，可在编辑器中擦除重录 |
| `29039` | `IR_Placeable_Supercomputer` | 超级计算机 | `DPS.Floor` | 金属锭 x8 + 铜锭 x6 + 电路板 x2 + 玻璃 x4 + 塑料 x6 | 2×2 甲板，初始解锁；待机 `40W` / 研发 `320W`（恒定 `10 H/s`），支持 5 列 3D 科技树点选、T1/T2 电路板与 T3/T4 高级芯片双缓存研发及 T3/T4 液冷 |
| `29040` | `IR_Item_AdvancedChip` | 高级芯片 | 堆叠材料（20） | 电路板 x2 + 铜锭 x2 + 钛锭 x1 + 玻璃 x1 | 经 T2–T3 过渡科技 `tech_advanced_chip`（高级芯片工艺）解锁；用于超级计算机研发全部 T3 及 T4 高级科技，支持传送带 3D 模型运输 |
| `29041` | `IR_Placeable_WindTurbine` | 工业风力发电机 | `DPS.Floor` | 金属锭 x6 + 铜锭 x4 + 塑料 x6 + 螺栓 x4 | T1/T2 免燃料基础电源（经 `tech_energy_storage` 解锁）；基准 `90W`（`65–150W` 区间随安装高度、木筏航速与海风阵风动态波动），支持开关启停与按实时发电功率驱动三叶片高速旋转 |
| `29042` | `IR_Placeable_SolarPanel` | 工业太阳能光伏板 | `DPS.Floor` | 金属锭 x4 + 铜锭 x6 + 玻璃 x6 + 电路板 x2 + 塑料 x4 | 3×2 甲板重型双轴追日光伏阵列（`4.5m × 3.0m`，经 `tech_solar_power` 解锁）；峰值 `180W`（`05:30–19:30` 随原版昼夜光照曲线动态输出，夜间严格 `0W`），具备 360° 水平回转与 0°–48° 俯仰实时追日（夜间/关机自动水平待机）、18 块单晶硅光伏组件、船用汇流逆变柜与 5 段输出灯条，鼓励搭配 `BatteryBank` 储能平滑昼夜波动 |
| `29043` | `IR_Placeable_BiofuelTurbine` | 高功率生物燃料涡轮发电机 | `DPS.Floor` | 金属锭 x14 + 铜锭 x12 + 钛锭 x6 + 电路板 x4 + 玻璃 x2 + 塑料 x6 | T3/T4 5×3 甲板 × 5.45m 高真实海上撬装燃气涡轮发电机组（`7.5m × 4.5m`，经 `tech_high_power` 解锁）；`1x=600W / 2x=1200W / 3x=1800W`（0 挡待机），燃料上限 `600`（原版 `BioFuel` 单罐 `+100`），按电网负载率动态调耗油；含 4.65m 海洋惯性进气滤清室、14 叶片旋转轴流压气机、8 筒环管燃烧室、5.45m 消音排气塔、高空检修行车与后置大容量日用油箱；支持后方中央 `-Z` 原版燃油管 `Placeable_Pipe_Fuel` 直连自动弯管抽油（`VanillaFuelSupplyAdapter` + `FuelPipeVisualSyncer`）与后左传送带 `fuel_in` 自动投料 |
| `29045` | `IR_Placeable_IndustrialDesalinator` | 工业反渗透净水机 | `DPS.Floor` | 金属锭 x8 + 铜锭 x6 + 塑料 x8 + 钛锭 x2 + 电路板 x2 + 玻璃 x4 | T2/T3 高通量电动反渗透海水淡化机组（经 `tech_advanced_chip` 解锁）；2×2 偶数格吸附（`3.00m × 3.00m`），`180W` 运行 / `15W` 待机，海面层（`Y <= 0.65m`）无限直吸海水以 `12/s` 产淡水（高层支持手动海水 1:1 淡化），后右 `-Z` 法兰 `(+0.75, 0.14, -1.50)` 直连淡水管网直供超算水冷/洗矿机/洒水器，配 2×2 四联压力膜罐阵列、多级增压泵、砂滤/保安双级预处理、产水缓冲罐液位窗与 48kHz 低频泵循环音效 |
| `29046` | `IR_Placeable_WaterTank` | 工业储水罐 | `DPS.Floor` | 金属锭 x6 + 塑料 x8 + 玻璃 x4 + 螺栓 x4 | T2 大容量无源淡水缓冲罐（经 `tech_living_elec` 解锁）；1×1 奇数格居中，`0W` 无电耗，`1200` 淡水容量，`-Z`/`+Z` 双向蓝色法兰接入淡水管网（最大传输 `40/s`）；`Producer` 优先蓄水、多罐 `2%` 死区半差均衡，断电或净水机停机时继续平稳向下游供水，正面 `1.34m` 可视化液位窗实时升降 |
| `29047` | `IR_Placeable_TrashCompactor` | 工业垃圾压缩机 | `DPS.Floor` | 金属锭 x8 + 铜锭 x4 + 塑料 x8 + 螺栓 x6 + 电路板 x2 | T2 自动化垃圾压缩机（经 `tech_drone_trading` 解锁）；2×3 偶数×奇数格吸附（`3.00m × 4.50m`），`180W` 运行 / `10W` 待机；参照原版回收机积分规则外置为 `assets/config/trash_compactor.json`（31 种可回收物，每 `150` 积分压缩 `45s` 产出 1 块原版 `Trashcube`，输入上限 `1200` 点 / 输出上限 `16` 块）；后 `-Z` 进料、前 `+Z` 出料标准传送带口（`Y=0.65m`），支持手动投料/取料与程序化占位视觉 |
| `29048` | `IR_Placeable_DroneTradingStation` | 无人机交易站 | `DPS.Floor` | 金属锭 x10 + 铜锭 x8 + 塑料 x8 + 玻璃 x4 + 电路板 x4 | T2 自动化货运无人机交易站（经 `tech_drone_trading` 解锁）；2×2 偶数格吸附（`3.00m × 3.00m`），`240W` 运行 / `20W` 待机；交易清单外置为 `assets/config/drone_trading.json`（16 种原版核心材料，按 `Trashcube` 计价、单程飞行 `30–55s`，垃圾块与成品缓存各 `64`）；左 `-X` 进垃圾块、右 `+X` 输出材料标准传送带口（`Y=0.65m`），配备 320×256 3D 交易屏直选与翻页、四旋翼起降动画（当前采用程序化占位视觉） |
| `29049` | `IR_Placeable_AutoAssembler` | 工业自动组装机 | `DPS.Floor` | 金属锭 x12 + 铜锭 x10 + 钛锭 x4 + 高级芯片 x2 + 电路板 x4 + 塑料 x8 | T3 自动化多原料装配机组（经 `tech_auto_assembly` 解锁）；3×2 奇数×偶数格吸附（`4.50m × 3.00m`），`240W` 运行 / `20W` 待机（支持节能 `0.6x` / 标准 `1.0x` / 超频 `1.5x` 三档）；配方外置为 `assets/config/assembler_recipes.json`（9 种高频零件与工业耗材，支持最多 4 种原料，每原料缓存 `20` / 成品缓存 `20`）；后排 `-Z` 配 4 路独立传送带进料口（`in_0..in_3`，任意口通用接料防死锁）、对侧 `+Z` 中央配 1 路直通成品出料口（`Y=0.65m`），`+X` 侧面配备 320×256 3D 配方选择屏、独立物理按键、龙门冲压臂工作动画与成品 3D 预览（当前采用程序化占位视觉） |
| `29050` | `IR_Placeable_NetExtractor` | 收集网自动抽料器 | `DPS.Floor` | 金属锭 x6 + 铜锭 x4 + 塑料 x6 + 螺栓 x4 + 铰链 x2 | T2 原版收集网前端自动抽料机组（经 `tech_drone_trading` 解锁）；1×1 奇数格居中（`1.50m × 1.50m`），`45W` 运行 / `5W` 待机；自动扫描后方 `-Z` 1×3 覆域内原版收集网（`ItemCollector`, `playerControlled == false`），由房主权威通过 `VanillaCollectionNetAdapter` 安全解包 `itemInstance` / `yieldHandler` / `dropper`（木桶背压阈值剩余空位 `>= 6`，设过滤时自动跳过未知木桶）并复位池化碰撞体/浮力后由房主本地调用 `PickupObjectManager.RemovePickupItem` 并通过 `IndustrialNetworkSync` 的 `NET_EXT` 消息显式通知客机执行对称清理；前置 `+Z` 传送带出料口（`Y=0.65m`），内置 16 格 FIFO 缓冲、单物品过滤盒（3D 旋转预览）、工业扳手 1x/2x 调速与后伸抓取臂扫掠动画（当前采用程序化占位视觉） |
| `29053` | `IR_Placeable_ShallowMiningPlatform` | 浅海自动采矿平台 | `DPS.Floor`（海面层） | 金属锭 x10 + 铜锭 x8 + 塑料 x8 + 螺栓 x6 + 电路板 x3 + 玻璃 x4 | T2 浅海岛礁水下真实采掘机组（经 `tech_shallow_mining` 解锁）；2×2 偶数格吸附（`3.00m × 3.00m`，限海面层 `\|Y\| <= 0.65m`），`160W` 运行 / `15W` 待机；内置 `320×256` 3D 筛选终端（可勾选金属矿、铜矿、沙子、黏土、废料、石头、海草、巨型蛤蜊及一键全选/清空与启停），真实扫描并移除半径 `28m` 内岛礁水下原版可拾取资源点（零凭空刷矿，每 `4.5s` 采掘 1 个）；前 `+Z` 传送带出料口（`Y=0.65m`），内置 24 格 FIFO 输出缓存（当前采用程序化占位视觉） |
| `29054` | `IR_Placeable_DeepMiningPlatform` | 深海自动采矿平台 | `DPS.Floor`（海面层+中央水井） | 金属锭 x16 + 铜锭 x12 + 钛锭 x8 + 高级芯片 x3 + 电路板 x4 + 玻璃 x4 | T3 深海有限矿脉钻井平台（经 `tech_deep_mining` 解锁）；3×3 奇数格吸附（`4.50m × 4.50m`，限海面层且中央 `1×1` 镂空水井），`420W` 运行 / `25W` 待机；强制后 `-Z` 蓝色法兰接入淡水管网冷却（容量 `240`、每周期耗淡水 `24`），并消耗 `IR_Item_MiningDrillBit`（钻头仓容量 `8`，每枚支持 `24` 次钻探）；配备 `320×256` 声呐终端探测 `120m` 网格内确定性海床有限矿脉（含金属矿、铜矿、沙子、黏土、石头及**钛矿**，枯竭后需开船换点）；前 `+Z` 传送带出料口（`Y=0.65m`），内置 32 格输出缓存（当前采用程序化占位视觉） |
| `29055` | `IR_Item_MiningDrillBit` | 深海合金钻头 | 堆叠耗材（10） | 金属锭 x2 + 钛锭 x1 + 螺栓 x2 + 废料 x2 | 经 T3 `tech_deep_mining` 解锁；供深海自动采矿平台装填消耗（单枚耐久 `24` 次钻探周期，支持手工按 `E`/`Shift+E` 装填或从后方钻头仓传送带自动供料） |
| `29056` | `IR_Placeable_BiofuelFactory` | 工业生物燃料工厂 | `DPS.Floor` | 金属锭 x10 + 铜锭 x8 + 塑料 x8 + 玻璃 x6 + 电路板 x3 + 螺栓 x6 | T2 自动化生物燃料精炼工厂（经独立前置科技 `tech_biofuel_factory` 解锁，作为 `tech_high_power` 前置）；3×3 奇数格吸附（`4.20m × 4.20m`），`180W` 运行 / `15W` 待机（三档调速）；严格要求生物质（31 种食材/作物）+ 蜂蜜（`HoneyComb`）双原料同步投入（每周期 `40` 生物质 + `1` 蜂蜜 → `12s` 产 `100` 生物燃料）；左右 `-X`/`+X` 双通用传送带进料口自动分流至对应原料仓，后方 `-Z` 燃油管法兰直连原版燃油管网优先供油（留存 `100` 单位保底，并可主动向原版油罐/用油设备输油），富余燃料自动装罐经前左 `+Z` 传送带口输出原版 `BioFuel`；配 Blender 建模 + Cycles 接触 AO + 模块化可交互控制柜（`seed=29056`）与 48kHz 低频发酵搅拌循环音效 |

### 模板复用与放置规则代理

- Prefab 从原版干净的家具模板克隆并调用剥离逻辑去除原版网格、旧碰撞体及 `colliderPrefab`，避免残留空气墙。
- 通过 `PlacementTemplatesByIndex` 记录自定义建筑对应的原版模板列表，`ItemRegistrationPatches` 拦截 `SO_BlockQuadType.AcceptsBlock` 与 `SO_BlockCollisionMask.IgnoresBlock` 委托给模板判定，实现甲板与墙面双表面兼容。
- `UseItemController.Awake` 补丁查找原版 `Hammer`（备选 `Axe`）的骨骼挂点，将自定义工具视觉挂到角色手部层级。
- **非合成材料配方约束**：所有不可手搓的中间产物（如矿粉、湿法精矿浆、电解晶）在 `ItemInstance_Recipe` 中必须设为 `CraftingCategory.Nothing` 且初始化空 `NewCost` 数组，避免进入 `Inventory_ResearchTable.CreateMenuItems` 时因 `NewCost == null` 抛出 `NullReferenceException` 中断后续原版配方的研究台与合成表初始化。

## 5. 电网与能量结算引擎

### 5.1 拓扑构建与视觉贴合

`PowerGridManager` 以 `PowerEndpoint`（支持 `Battery`、`PrototypeGenerator`、`WindTurbine`、`SolarPanel`、`BiofuelTurbine`、`DeckCable`、`BatteryBank`、`CapacitorBank`、`IndustrialLamp`、`ElectricEngine`、`ChargingStation`、`Processor`、`PhasedArrayRadar`、`CationCannon`、`RadarTerminal`、`SmallSprinkler`、`InductionCooker` 十七类）为图节点，边来自三部分：

1. **电缆间自动邻接**：转换到 `GameManager.Singleton.lockedPivot` 的 Raft 本地坐标判定（随木筏航行/旋转稳定）：
   - 水平相邻：`ay < 0.55` 且单轴间距 `(0.70, 1.95)`、另一轴偏移 `< 0.55`。
   - 垂直跨层：水平距离 `< 0.65` 且 `0.55 < ay < 2.75`（覆盖半层 `1.21m` 与全层 `2.42m`）。
   - 墙地折角：`0.35 < horizDist < 1.15` 且 `0.20 < ay < 1.50`。
2. **电器最近电缆吸附（`FindNearestCableNodeForAppliance`）**：工业电灯、储电模块与原型电机不再使用泛化的 `AreRaftNeighbors` 连向多根或次近电缆，而是优先在同层邻接窗口内搜索**欧氏距离最近**的 `DeckCableNode` 建立单点接入（避免绕远或跨格误连）。
3. **显式连接**：由 `IR_CableConnector` 建立的 `PowerWireLink`（最大距离 `5.0m`）。

`DeckCableNode` 使用 `CableArmTarget` 区分连接对象：电缆对电缆拉伸半长（`dist * 0.5f + 0.012f` 双向对接），电缆对电器设置 `FullLength = true` 拉伸全长直达电器接线点，消除视觉空隙；同时根据相邻臂数量与夹角自动切换直通管、弯头（`elbowJoint`）或接线盒形态。

### 5.2 功率基准（`PowerRatings`）

统一换算基准：**`10 W = 1 BatteryUse / min`**（标准电池 50 Uses，钛电池 100 Uses）。

- **发电端**：`PrototypeGenerator`、`WindTurbine`（反射读取 `batteryChargesPerTick`、`rechargeTimer`、`efficiancy`、`hasBeenPlaced`）、`BatteryCharger`（`chargePerFuelTick`、`chargeTriggerRate`、`fuelTank`、`hasBeenPlaced`）。
- **用电端**：`ElectricEngine`（固定 `320W`）、`IndustrialLamp`（固定 `25W`）、`Block_CookingStand_Electric`、`Block_CookingStand_Smelter`、`CookingTable_Juicer`、`Electric_Purifier`、`Placeable_RecyclerExtractor`、`Sprinkler`、`Reciever`，未识别电池槽兜底 `30W`。

### 5.3 调度与跳闸规则（每 `0.2s` 执行一次）

1. 按 BFS 划分连通子网，统计 `GenerationW`、`DemandW`、`totalMaxChargeW`、`totalMaxDischargeW`、`totalAvailableSupplyW = GenerationW + totalMaxDischargeW`。
2. **过载跳闸**：若未跳闸且有发电能力或可用储能放电，且 `DemandW > totalAvailableSupplyW + 0.01f`，则标记子网所有端点跳闸、切断供电并红橙高频闪烁告警；支持对准电缆/电机/电灯/电池槽经 `IndustrialNetworkSync.RequestBreakerReset` 复位。
3. **发电盈余（`GenerationW >= DemandW`）**：优先供给负载，盈余充入储电模块（受 `totalMaxChargeW` 限制），发电机按 `Clamp01((DemandW + actualChargeW) / GenerationW)` 分配输出与耗油。
4. **发电不足但储能可补足**：发电机满载（若存在），储电模块按请求比例分担 `DemandW - GenerationW` 缺口。
5. **高负载预警**：`LoadRatio >= 0.85f` 时甲板电缆指示灯切换琥珀黄脉冲。
6. **燃料与自放电**：
   - 原型电机并网后耗油系数为 `0.20 + 0.80 * loadRatio`（离网空载 `0.35`）。
   - `BatteryCharger` 并网供电时按输出功率反算消耗生物燃料（仅房主权威扣除）。
   - `BatteryBankNode` 无论是否并网均执行 `selfDischargeW * (0.75 + 0.50 * soc)` 的涓流自放电（并网时在 `ApplyEnergyStep` 中结算，离网时在本地 `Update` 结算）。

## 6. 统一状态持久化与房主权威联机同步架构

为满足后续持续扩展新机器与新特性的复用需求，存档持久化与多人联机同步共享同一套 **机器契约 + 注册表 + 世界快照** 基础设施，核心层对具体机器类型零硬编码。

### 6.1 核心抽象：`IStatefulMachine` 与 `MachineStateRegistry`

- **`IStatefulMachine`**（`Systems/IStatefulMachine.cs`）：
  - `string MachineTypeId`：稳定类型标识（如 `"BANK"`、`"LAMP"`、`"GEN"`）。
  - `bool IsPlaced` / `Transform MachineTransform`：放置状态与场景定位基准。
  - `void WriteState(Dictionary<string, string> data)`：将需要持久化与同步的字段写入键值表。
  - `void ApplyState(Dictionary<string, string> data)`：从存档或房主同步包恢复状态并立即刷新视觉。
  - `bool ExecuteHostCommand(string command, Dictionary<string, string> args, out string feedback)`：房主端权威执行交互指令（如 `"toggle"`、`"cycle_mode"`、`"add_fuel"`、`"cycle_gear"`）。
- **`MachineStateRegistry`**（`Systems/MachineStateRegistry.cs`）：
  - 维护所有活跃 `IStatefulMachine` 实例；查找节点时优先按原版 `Block.ObjectIndex` 精确匹配，若建筑尚未分配索引或来自旧版存档则回退到 Raft 本地坐标（`0.28m` 容差）匹配。
  - 提供 `StateCodec` 工具类，统一使用 `CultureInfo.InvariantCulture` 格式化浮点数并对 KV 与分隔符做转义，避免不同系统区域设置（如逗号小数点）导致解析失败。

### 6.2 磁盘持久化（`PowerGridPersistence` & `SaveLoadPatches`）

- **Sidecar 文件**：`SaveLoadPatches` 在 `SaveAndLoad.SaveGame` 时将 `PowerGridPersistence.ExportWorldSnapshotText()` 写入与当前存档同路径的 `.industrialraft` 伴生文件；在 `RestoreRGDGame` 时先清理旧会话并排队延迟恢复（待所有建筑 Prefab 反序列化就绪后执行 `ApplyWorldSnapshotText`）。
- **通用快照格式（`VERSION=2`）**：
  - `MACHINE|<TypeId>|<ObjectIndex>|<x>|<y>|<z>|<k1=v1;k2=v2;...>`：遍历 `MachineStateRegistry` 自动导出，新增机器无需修改读写逻辑。
  - `LINK|<EndpointTokenA>|<EndpointTokenB>`：编码显式电缆连接头两端点（优先 `ObjectIndex` + Raft 本地坐标兜底）。
  - `TRIP_INIT|1` 与 `TRIP|<EndpointToken>`：持久化并同步房主权威跳闸子网的代表端点（客机不再在收到快照时清空 `TrippedEndpoints` 或独立触发本地跳闸）。
  - **向后兼容**：读取器保留对 `VERSION=1` 旧格式行（`BANK` / `LAMP` / `GEN`）及无 `TRIP_INIT` 老存档的解析，老存档无缝升级。

### 6.3 房主权威联机同步（`IndustrialNetworkSync` & `NetworkSyncPatches`）

- **静默传输信道**：复用 Raft 原版 `Message_IngameChat`（`Messages.Ingame_Chat_Message`）携带不可见前缀 `"\u0001IRNET|"`，通过 `Raft_Network.SendP2P` / `RPC(..., EP2PSend.k_EP2PSendReliable, NetworkChannel.Channel_Game)` 发送，并由 `NetworkSyncPatches` 在 `ChatManager.Deserialize` Prefix 静默截获返回 `false`。不自定义 `Messages` 枚举值，因此天然兼容原版 PlayFab P2P、Steam 与 `RaftDirectClient` TCP 直连，且完全不污染聊天栏。
- **协议操作码**：
  - `REQ_SNAP`（客机 → 房主）：客机入局后自动请求初始全量快照（最多重试 5 次）。
  - `FULL_SNAP|<Base64(WorldSnapshot)>`（房主 → 客机）：全量世界快照；房主在存在远端玩家（`net.PlayerCount > 1`）时每 `3.0s` 周期广播一次，用于收敛连续变化量（电量 `StoredWh`、燃料 `FuelSeconds`、跳闸状态）并调用 `PowerGridManager.PruneLinksNotIn` 精确同步接线拓扑。
  - `M_CMD|<TypeId>|<ObjIdx>|<x>|<y>|<z>|<Cmd>|<ArgsKV>`（客机 → 房主）：客机交互转发至房主执行。
  - `M_STATE|<TypeId>|<ObjIdx>|<x>|<y>|<z>|<StateKV>`（房主 → 客机）：房主执行完指令后立即定向广播该机器最新状态，实现零延迟交互反馈。
  - `LINK_ADD` / `LINK_DEL` / `BREAKER_RESET`（客机 ↔ 房主）：末端连接头插拔与过载跳闸复位，由房主权威执行后触发全量快照广播。
  - `BREAKER_TRIPPED|<EndpointToken>`（房主 → 客机）：房主权威判定新跳闸时立即广播并触发全量快照同步，客机仅播放断路器脱扣音效并跟随房主跳闸状态，避免客机因本地风电/光伏相位差异产生假通电或反复刷屏告警。

### 6.4 新增机器接入规范（Standard Checklist）

> 完整分步示例、Compat 兼容层速查表与避坑指南见 [adding-new-machines.md](adding-new-machines.md)。

后续新增任何工业机器（如电炉、粉碎机、自动分拣机、变压器等），只需按以下 5 步接入，**无需修改 `PowerGridPersistence`、`IndustrialNetworkSync`、`scripts/build.ps1` 或任何网络/存档 Patch**：

1. **实现 `IStatefulMachine`**：在机器 `MonoBehaviour` 上定义唯一 `MachineTypeId`（推荐大写短标识，如 `"SMELTER"`），实现 `WriteState`、`ApplyState`（注意使用 `StateCodec` 解析数值并在末行刷新视觉）和 `ExecuteHostCommand`。
2. **注册生命周期**：在机器完成放置/激活时调用 `MachineStateRegistry.Register(this)`，在 `OnDestroy()` 中调用 `MachineStateRegistry.Unregister(this)`。
3. **所有交互走统一入口**：不要在 `OnIsRayed` 或工具脚本里直接修改状态字段，统一调用 `IndustrialNetworkSync.RequestMachineCommand(this, "<cmd>", args, out feedback)`；若有消耗背包物品（如加燃料），先在本地校验并扣除或按权威返回处理。
4. **接入电网与跳闸（若用电/发电/储能）**：实现 `IPowerConsumerNode` / `IPowerGeneratorNode` / `IPowerStorageNode` / `IPowerCableNode` 对应子接口，在放置与销毁时调用 `PowerGridManager.RegisterNode(this)` / `PowerGridManager.UnregisterNode(this)`，在 `OnIsRayed` 跳闸复位时调用 `IndustrialNetworkSync.RequestBreakerReset(PowerEndpoint.FromNode(this), ...)`（**无需修改 `PowerEndpoint`、`PowerGridManager`、`PowerGridPersistence`、`WireConnectionController` 或 `IndustrialWrenchBehaviour`**）。
5. **接入模块化控制面板（`IControllableMachine`）**：若模型使用了 `assets/models/common_parts/` 的可动仪表与开关，则在机器节点实现 `IControllableMachine`（返回 `MachineTelemetry` 并响应拉闸/急停/切档/启停指令），在 Prefab 构建阶段调用 `IndustrialInstrumentAnimator.BindFromManifestResource("IndustrialRaft.Assets.<machine>_instruments.txt", visualRoot, parts, node)`，即可零手写碰撞体自动生成 `InstrumentInteractNode` 交互与实时动画（`Update()` 中调用 `instrumentAnimator.UpdateInstruments(GetTelemetry(), dt)`）。

### 6.5 模块化控制面板交互规范（`IControllableMachine`）

采用“**接口契约 + 自动交互代理 + 遥测驱动**”三层解耦，避免为不同类型机器引入臃肿的深继承树：

- **`IControllableMachine`**（`Machines/IControllableMachine.cs`）：定义 `MachineTelemetry` 快照（供电、运行、跳闸、主闸合断、急停锁死、手动暂停、工作模式、实时功率/额定功率、负载率与表盘标签）与 5 个标准操作入口。
- **`InstrumentInteractNode`**（`Machines/InstrumentInteractNode.cs`）：由 `IndustrialInstrumentAnimator` 在解析 `*_instruments.txt` 时按零件类型自动生成于 `RaycastInteractable` 层，并由 `ComputeOutwardNormal()` 沿各控件自身外凸法线方向定向外推碰撞盒（外凸深度 `0.26m–0.34m`），确保玩家站在机器外围即可精准交互：
  - **重型拉闸手柄（`KnifeBreaker`）**：按 `E` 切断/合上本机电源（电网跳闸时按 `E` 直接合闸复位）。
  - **蘑菇头急停按钮（`EStopButton`）**：按 `E` 拍下锁死停机，再按 `E` 旋起复位。
  - **档位旋钮（`RotarySwitch`）**：按 `E` 循环切换工作模式（加工机默认三档：**节能 `0.6x` 速 / `0.55x` 功** → **标准 `1.0x`** → **超频 `1.5x` 速 / `1.65x` 功**，同步反馈至 `PowerGridManager` 的 `EffectiveDemandPowerW`）。
  - **启停双按钮（`StartButton` / `StopButton`）**：按红键手动暂停（`0W` 待机），按绿键恢复运行。
  - **方形功率表 & 圆形指针表（`PowerNeedle` / `RoundNeedle`）**：准星悬停实时查表读数，指针随真实功率、档位与机械负载平滑摆动并附带微颤。
- **克隆回绑与射线防遮挡约束**：
  - `IndustrialInstrumentAnimator` 仅序列化 `manifestResourceName` 字符串，`rigs` 标记为 `[NonSerialized]`，在每个克隆实例 `Awake()` / 首次 `UpdateInstruments()` 时调用 `ResolveRuntimeRigs()` 在本实例 `VisualRoot` 下重新绑定 `InstPivot_*`，彻底规避 Unity `Object.Instantiate` 对动态程序集嵌套列表 `Transform` 引用重映射失效的问题。
  - `CustomItemRegistry.StripTemplateColliders()` 将所有建筑的放置重叠检测盒（`*OverlapBox` / `AdvancedCollision`）统一置于 `Ignore Raycast`（Layer 2），同时各机 `colConsole` 实体盒收紧贴合柜体，彻底消除重叠盒或过厚碰撞体拦截交互射线的问题。

## 7. 原版空电池槽供电补丁与第三方 Mod 兼容

### 7.1 空电池槽供电（`BatteryPowerPatches`）

通过 Harmony 补丁使已入网的原版用电器无需插实体电池即可工作：

- `CanGiveElectricity`、`BatteryUses`（返回 `100`）、`NormalizedBatteryLeft`（返回 `1f`）Postfixes：对电网供电槽伪装有电状态。
- `RemoveBatteryUsesNetworked` 与负数 `AddBatteryUsesNetworked` Prefixes：拦截扣电并返回 `true`。
- `Battery.Update` Prefix：空槽且由电网供电时跳过原版每 10s 扣减 `batteryInstance.Uses` 的逻辑。
- `Battery.OnBatteryMessage` Prefix：拦截 `Messages.Battery_OnOff` 维持空槽开关响应。
- `Helper.OnLeaveGame` Postfix：退出存档时清理电网、机器注册表与联机会话，防止跨存档脏引用。

### 7.2 第三方 Mod 兼容性设计

- **`RaftAAALighting`**：其 `CachedPointShadowManager` / `ShadowBudgetManager` 会接管场景内点光源的 `light.enabled` 并以 `activeInHierarchy` 与 `intensity > 0.01f` 判断光源是否活跃。因此 `IndustrialLampNode` 与 `CustomItemRegistry` 在开关灯时必须同步设置点光源子物体的 `gameObject.SetActive(lit)`、`intensity = lit ? 2.4f : 0f` 与 `enabled = lit`，确保关灯后光影彻底熄灭。
- **`RaftDirectClient`**：联机同步完全复用了原版 `Message_IngameChat` 序列化通道，无需额外扩展直连协议。

## 8. Blender → Unity 嵌入式 OBJ 管线

1. **坐标变换链**：
   - Blender 导出（`forward_axis='-Z', up_axis='Y'`）→ `ObjMeshLoader` 导入执行 `x = -x` 与三角绕序翻转并按资源名缓存 `List<ParsedPart>` → `CustomItemRegistry` 在 `VisualRoot` 施加 `Quaternion.Euler(0f, 180f, 0f)`，最终模型 Blender `(X, Y, Z)` 对应 Unity 根节点局部 `(X, Z, Y)`，在 `VisualRoot` 内部对应 `(-X, Z, -Y)`。
2. **静态与活动枢轴资产**：
   - `assets/models/industrial_lamp/industrial_lamp.obj`（11 部件、6,568 三角面）：灯泡与点光源 `(0, 1.165, +0.205)`、红/蓝接线柱 `(±0.036, 0.070, +0.169)`。
   - `assets/models/electric_engine/electric_engine.obj`（16 部件、17,584 三角面）：3×3 甲板中央大明轮电动引擎。因 OBJ 顶点在模型空间烘焙，Prefab 为明轮（`PaddleWheelPivot`）、油门杆（`ThrottleLeverPivot`）和换向杆（`DirectionLeverPivot`）创建独立枢轴节点并反向补偿子节点 `localPosition`，实现平滑旋转与拨杆动画；右前接线盒红/蓝接线柱 `(1.44 / 1.72, 0.42, 1.81)` 与 `PowerGridManager` 对齐。
   - `assets/models/electric_arc_furnace/electric_arc_furnace.obj`（57 部件、49,378 三角面，3×2 地基规模 `3.96m × 2.64m × 3.64m`）：Raft 风格铆钉铁架 + 纯程序化流形耐火砖圆筒炉膛与真实开放出铁口 + 后左现实排布三相油浸式电炉变压器（槽钢底座、双侧集油管散热片阵列、顶部储油柜与油位视窗、3 根四层伞裙陶瓷高压套管与三相平行重型铜母排）+ 前置熔融浇注池 + 紧凑液压剪切切割机（`Furnace_CutterFrame` / `Furnace_CutterBlade`）+ 切割机后方 9 滚筒冷却暂存区 + 右前接入 `build_modular_control_console(seed=207)` 模块化可交互控制台与 `electric_arc_furnace_instruments.txt`（7 组动件：急停/圆表/功率表斜面排布 + 门板顶部横排 + 侧拉闸），左/右侧均按统一标准配置进出料法兰接口（`AutoInletLocalPosition` / `AutoOutletLocalPosition`）。Prefab 采用 **8 盒精细化组合碰撞体**（底座、炉膛、龙门立柱、油浸变压器、浇注滚筒台、切割机龙门、紧凑控制台、进料滑槽）消除空气墙，并配避让控制台与侧拉闸的 `InputOnly` / `OutputOnly` 无阻挡 `RaycastInteractable` 交互区；挂载炉盖铰链枢轴（`FurnaceLidPivot`）、三相电极升降枢轴（`FurnaceElectrodePivot`）、铸坯平移缩放枢轴（`FurnaceBilletPivot`）、切割机刀头升降枢轴（`FurnaceCutterBladePivot`）、传送带滑出枢轴（`FurnaceOutputSlidePivot`）以及克隆自原版熔炉的烟囱烟雾 `ParticleSystem`（`furnaceChimneySmokePS`）。整批熔炼期间成品以炉内熔融态（`_moltenCount`）保留于炉膛内，整批完成后严格按 **浇注升液 → 浇注池冷却凝固 → 铸坯送进切割机逐刀切断并飞溅火花 → 暂存滚筒区一字平铺出现独立标准金属锭** 的 4 阶段顺序流水线演出；前底座红/蓝接线柱 `(±0.15, 0.30, +1.355)` 与自动电缆吸附基点 `(0, 0.017, +1.28)` 均与 `PowerGridManager` 对齐。
   - `assets/models/ore_washer/ore_washer.obj`（59 部件、41,660 三角面，3×3 地基规模 `4.20m × 4.20m × 2.98m`）：阶梯式重型铸铁底座与 Raft 漂流木防滑走道 + 右侧标准化 4 面中空进料滑槽直通调浆搅拌筒真实流形开口（内置 `WasherAgitatorPivot` 顶驱双层叶轮）+ 后右海水离心泵与立式压力滤筒管路 + 中央高位龙门架与湿式半逆流永磁筒式磁选转鼓（`WasherMagneticDrumPivot` + 双侧重型铜励磁线圈 + 顶部 5 喷嘴高压喷淋管与克隆原版 `World` 空间水雾粒子 `washerSteamPS`）+ 后左尾矿旋流澄清桶 + 前置脱水浓缩池（`WasherBasinFillPivot`）、精矿斜槽液流（`Washer_SlurryStream`）、往复式液压刮泥推板（`WasherScraperPivot`）与左侧 9 滚筒暂存出料台（承载面高 `0.65m`）+ 右前接入 `build_modular_control_console(seed=319)` 模块化可交互控制台与 `ore_washer_instruments.txt`（7 组动件：旋钮上移斜面 + 门板竖版加强底板配急停与启停键 + 高位侧拉闸）+ 3 块微歪铆接做旧金属警示牌。左右进出料法兰接口（`AutoInletLocalPosition = (-2.10, 0.65, +0.20)`、`AutoOutletLocalPosition = (+2.10, 0.65, +1.05)`）严格对齐 `IndustrialItemVisuals` 标准；采用 **9 盒精细碰撞体**与无重叠 `InputOnly` / `OutputOnly` 纯 `E` 键分区交互；整批洗选完成后严格按 **精矿顺槽排入脱水池 → 振动静置脱水浓缩 → 往复刮板逐批推上滚筒暂存区出现独立精矿浆模型** 的顺序状态机推进；前底座红/蓝接线柱 `(±0.15, 0.24, +2.21)` 与电缆吸附基点 `(0, 0.017, +2.08)` 均与 `PowerGridManager` 对齐。
   - `assets/models/chemical_electrolyzer/chemical_electrolyzer.obj`（58 部件、50,256 三角面，3×3 地基规模 `4.20m × 4.20m × 3.09m`）：参照现实工业电积/电解精炼车间机组建模，含阶梯式重型底座与漂流木检修走道 + 右侧标准化 4 面中空进料滑槽直通圆柱形酸浸溶料槽（带顶驱搅拌泵与输液管路）+ 后右硅整流油浸变压器（双侧 7 散热片、储油柜、3 瓷瓶套管与正/负重型叠层铜母排）+ 中央敞口耐酸多格电解主槽（带真实前置观察视窗、槽沿铆钉排、内部发光电解液、6 块固定阳极板与 5 块可吊装不锈钢阴极板组）+ 跨槽 4 柱龙门收获桁车（`ElecHoistTravelPivot` → `ElecCathodeLiftPivot` 联动 `Elec_CathodeRack` 与 `Elec_CathodeCrystals`）+ 后左立式酸雾洗涤塔（塔顶 `(+1.52, 2.86, -1.34)` 挂载原版风格排气粒子 `elecMistPS`）+ 前置阴极液压剥片工位（`ElecStripperJawsPivot`）与左侧 9 滚筒暂存出料台（承载面高 `0.65m`）+ 右前接入 `build_modular_control_console(seed=431)` 模块化可交互控制台与 `chemical_electrolyzer_instruments.txt`（7 组动件：圆表/功率表/急停斜面排布 + 门板横版加强底板配旋钮与启停键 + 高位侧拉闸）+ 3 块微歪铆接做旧警示牌。材质使用 `512×512` 轻度做旧 4 通道 PBR 管线（`_MainTex` + `_BumpMap` + 逐像素 `_MetallicGlossMap` + `_OcclusionMap`），磨损程度与电弧熔炉保持一致。左右进出料法兰接口（`AutoInletLocalPosition = (-2.10, 0.65, +0.18)`、`AutoOutletLocalPosition = (+2.10, 0.65, +1.08)`）严格对齐 `IndustrialItemVisuals` 标准；采用 **9 盒精细碰撞体**与无重叠 `InputOnly` / `OutputOnly` 纯 `E` 键分区交互；整批电积完成后严格按 **桁车垂直吊出阴极板组 → 沿轨前移至剥片工位 → 液压剥片钳逐批刮落晶体至滚筒暂存区出现独立电解晶 → 空阴极板归位入槽** 的 4 阶段顺序状态机推进；前底座红/蓝接线柱 `(±0.15, 0.24, +2.21)` 与电缆吸附基点 `(0, 0.017, +2.08)` 均与 `PowerGridManager` 对齐。
   - `assets/models/ore_crusher/ore_crusher.obj`（57 部件烘焙图集 + 动态发光/警示牌，3×2 地基规模 `3.96m × 2.64m × 2.28m`）：作为**公共零件库 + Cycles 烘焙 + 可交互控制面板**的首个样板机，参照现实重型工业颚式矿石破碎机（Jaw Crusher）建模，包含阶梯式工字钢底座与漂流木检修走道 + 左右两侧接入 `common_parts/conveyor_portal.blend` 标准化零重叠进出料口 + 弹簧减振 34° 倾斜格筛振动给料机 + 中央敞口重型铸铁颚破主机（固定高锰钢波纹齿颚板 `Crusher_FixedJaw`、偏心轴往复摆动动颚 `CrusherMovingJawPivot`、前置 6 辐铸铁飞轮 `CrusherFlywheelPivot`、后置双 V 带从动轮 `CrusherRearSheavePivot`、后置肘板与拉紧弹簧机构、后右接入 `common_parts/electric_motor.blend` 24 鳍片高精度 TEFC 电机与主动皮带轮 `CrusherMotorPulleyPivot`、双 V 带与黄色安全护罩）+ 破碎腔顶原版风格扬尘粒子（`crusherDustPS`）+ 与颚破机箱完全同轴（`Z = -0.16`）的底部出料溜槽与 9 滚筒出料暂存台 + 前左由 `common_parts/` 拼装的模块化斜面控制柜（含 7 组带程序化扭曲与 `ore_crusher_instruments.txt` 自动交互绑定的仪表与开关：方形功率表、圆形负载表、蘑菇头急停、护罩警示灯、5 段进度灯条、三档旋钮、启停双键、侧装重型拉闸手柄）+ 前底座接入 `terminal_power_block.blend` 防水双极电源接线盒。材质采用 Cycles `1024×1024` 4 通道 PBR 图集烘焙（含 sRGB→Linear 色彩校准、曲率边缘磨损、垂向油污渐变与接触 AO），运行时由 `ProceduralAssetFactory.CreateBakedPbrMaterial` 加载并自动完成 DX11 DXT5nm 法线通道重排。左右进出料法兰接口（`AutoInletLocalPosition = (-1.98, 0.65, -0.08)`、`AutoOutletLocalPosition = (+1.98, 0.65, -0.16)`）严格对齐 `IndustrialItemVisuals` 标准；采用 **7 盒精细碰撞体**与无重叠 `InputOnly`（`X <= +0.58`）/ `OutputOnly`（`X >= +0.64`）纯 `E` 键分区交互；前底座红/蓝接线柱 `(±0.15, 0.30, +1.355)` 与电缆吸附基点 `(0, 0.017, +1.28)` 均与 `PowerGridManager` 对齐。
   - **公共高精度零件库与程序化扭曲管线（`assets/models/common_parts/`）**：
     - 独立建模并导出 14 个可跨机器复用的高精度模板零件（`parts_lib.py` + 各 `generate_*.py`）：
       - 动力与物流（2 件）：`electric_motor.blend`（24 片散热鳍片 TEFC 工业电机）、`conveyor_portal.blend`（严格无共面/无重叠标准化 10 螺栓传送带进出料口）。
       - 载体面板（3 件）：`panel_console_pedestal.blend`（立式斜面控制柜）、`panel_wall_box.blend`（壁挂式防水仪表箱）、`panel_mount_plate.blend`（模块化仪表底板）。
       - 表计与读数（3 件）：`meter_power_square.blend`（方形功率表）、`gauge_round_analog.blend`（圆形机械指针表）、`display_led_bar5.blend`（5 段嵌入式进度灯条）。
       - 开关与操作（4 件）：`btn_emergency_stop.blend`（蘑菇头急停按钮）、`switch_rotary_selector.blend`（三档旋钮开关）、`switch_knife_breaker.blend`（重型断路拉闸手柄）、`btn_push_pair.blend`（启停双按钮组）。
       - 指示与接线（2 件）：`beacon_warning_light.blend`（带铁丝护罩警示灯）、`terminal_power_block.blend`（双极防水电源接线盒）。
     - **种子化程序化扭曲与“摇骰子”控制台布局（`append_common_part` + `apply_stylized_distortion` + `build_modular_control_console`）**：基础模板保持规整正交，机器脚本导入时传入 `distort`、`seed`、`pin_plane`（`back` / `bottom` 锁死贴合面防悬空穿模），即可为每个实例施加独一无二的 Raft 废土非对称微收斜、3D Perlin 噪波微弯与贴合面微倾角；可动精密件（指针、拉闸杆、旋钮、按钮帽）自动跳过非线性形变仅保留刚性微倾，并由 `write_instrument_manifest()` 自动换算输出 Unity 局部坐标系下的 `*_instruments.txt` 枢轴清单。`build_modular_control_console()` 进一步引入 4 组确定性骰子（6 种顶部斜面排布含急停/旋钮跨区互换、4 种门板功能区排布、3 档侧拉闸高度与随机加装 `panel_mount_plate` 螺栓加强底板，并自动返回避让后的警示牌坐标 `decal_pos`），确保同系列机器零重样。
     - **反转双 UV PBR + Cycles 接触 AO 统一管线（取代旧版整机 4 通道合图烘焙）**：
       - **问题根因**：旧版整机 `smart_project(island_margin=0.008)` 在数千碎岛下边距吞噬 94%～98.6% 贴图空间，且 3m～9m 大型机器强塞单张 Albedo 图集在 30cm 贴脸距离下必然低像素发糊。
       - **当前标准架构**：
         1. **UV0（`1m = 1 UV` 无拉伸三角面盒式投影）**：所有 OBJ 保留分材质槽（`Mat_CastIron`、`Mat_WeatheredSteel`、`Mat_WoodTrim`、`Mat_Brass`、`Mat_HazardYellow` 等），在 Unity 中按各自真实物理金属度/粗糙度/法线强度绑定 `512×512` 无缝平铺 PBR 材质（`Trilinear + 8x Aniso`，稳定 **550～720 px/m** 贴脸锐度，金属像金属、木头像木头）。
         2. **UV1（单张 `1024×1024` Cycles 接触 AO + 底部污垢图 `<name>_ao.png`）**：Blender 端通过 `smart_project(island_margin=0.0)` + `average_islands_scale()` + `pack_islands(CONCAVE, FRACTION, margin=0.0015)` 将 UV 利用率提至 35%～70%，仅烘焙单张轻量 AO（每台 6～15 秒、~600～850 KB，取代原先 12+ MB 的 4 张大图）；Unity 端由 `ProceduralAssetFactory.LoadBakedAoDetailTexture` 自动按 `QualitySettings.activeColorSpace`（Linear/Gamma）编码为 `_DetailAlbedoMap` 乘算图，经 `ApplyBakedAoOverlay` 叠加到各结构材质的 UV1（`_UVSec = 1`、`_DETAIL_MULX2`）。
         3. **专属 UV0 自动保护**：`ObjMeshLoader.InstantiateParts(..., tileableUv0WithAtlasUv1: true)` 在绑定时按材质是否启用 `_UVSec=1 + _DetailAlbedoMap` 自动分流，动态/专属 UV0 部件（警示牌、炮塔 `"01"`/雷达 `"RF"` 256×256 程序化贴花、雷达终端三块实时屏幕与按键中文键帽、阳离子炮冷却液流动水柱、滚动传送带面）原样保留 OBJ 原始 `UV0`。
   - **全设备统一出料滚筒队列推进动画（`IndustrialProcessorNode.UpdateStagingConveyorVisuals`）**：4 台加工设备（工业粉碎机、工业洗矿磁选机、工业化学电解槽、工业电弧熔炉）共享统一队列平推动画——每当有新成品产出时，先将滚筒暂存区上已有成品统一向出口方向平滑前移一格，随后新成品再从内侧落料口逐个滑上传送带首位（多件批量产出时按单件节奏依次平推入列），彻底消除成品凭空弹出的割裂感。
3. **通用独立物料建模与统一传送带接口标准（跨建筑强制规范）**：
   - **独立物料模型库（`assets/models/items/` + `Utils/IndustrialItemVisuals.cs`）**：所有金属锭、玻璃、原矿、矿粉/沙子、湿法精矿浆、电解晶等工业物料均**独立建模**为标准单件 OBJ（`item_ingot.obj`、`item_glass.obj`、`item_ore.obj`、`item_dust.obj`、`item_slurry.obj`、`item_crystal.obj`），统一遵循**底面贴齐 `Y=0`、水平居中于局部原点**规范，运行时由 `IndustrialItemVisuals` 单例缓存共享 `Mesh` 并按物品自动匹配材质与冷却自发光。严禁在单台机器的 OBJ 中硬编码重复物料模型，以确保各加工机、暂存区、传送带与分拣器之间的 100% 视觉通用。
   - **统一传送带自动化接口尺寸标准**（集中定义于 `IndustrialItemVisuals` 常量，所有后续工业设备与传送带/物流节点必须严格对齐）：
     - 通道内宽 `StandardConveyorInnerWidth = 0.64m`
     - 外框/法兰宽 `StandardConveyorOuterWidth = 0.76m`
     - 接口通行净高 `StandardConveyorClearHeight = 0.52m`
     - 地面级承载面（滚筒/皮带顶面）基准高度 `StandardConveyorSurfaceY = 0.65m`
     - 物料尺寸包络：所有独立物料单件水平尺寸须严格小于 `0.64m`（如标准金属锭 `0.21m × 0.35m × 0.11m`、玻璃块 `0.25m × 0.25m × 0.10m`），保证在任何符合标准的接口与传送带上无穿模通行。
4. **船体推进管线对接（`PropulsionPatches`）**：
   - 通过 Harmony Postfix 挂钩 `RaftVelocityManager.RecalculateMotors`，将所有正在供电运转的 `ElectricEngineNode` 叠加到 `motorDirection`、`motorStrength`、`extraMotorStrength` 与 `motorSpeed`，原生复用木筏物理推进、舵轮转向、抛锚阻力与多人位置同步。
5. **嵌入式 FMOD 3D 空间音效管线（`ElectricEngineAudio` & `IndustrialFmodAudio`）**：
   - **电动引擎专属管线（`ElectricEngineAudio`）**：物理合成的 3 段 WAV（`electric_engine_start.wav` 5.6s / `electric_engine_loop.wav` 4.0s / `electric_engine_stop.wav` 4.8s），运行循环采用 `MODE.LOOP_NORMAL` 采样级零间断循环，启动→运行（`0.45s`）与运行→停机（`0.095s`）采用等功率 `cos/sin` 交叉淡化，3D 空间衰减 `3.5m–32m`。
   - **通用建筑 3D 音效基础设施（`Utils/IndustrialFmodAudio.cs` + `IAudioService`）**：基于 Raft 原生 `FMODUnity.RuntimeManager.CoreSystem`（`MODE.OPENMEMORY | MODE._3D | MODE.CREATESAMPLE`）提供懒加载内存缓存、`vca:/master` × `vca:/sfx` 音量联动、`PlayOneShot3D` 瞬态音效与 `MachineLoopAudio` 持续循环控制器（含按类型最近距离 N 声道上限 `VoiceCap`、FMOD `setPosition` 随机相位起播、±2.2% 单机微调音高、平滑淡入淡出、启停过渡音与随机瞬态叠加器）；所有机器均经 `RuntimeServices.Audio` 路由，`ServerOnly` 下零加载。
   - **外置程序化建筑音效包（Batch 1–3，共 47 个 48 kHz Mono WAV）**：由 `assets/audio/dsp_core.py` 物理合成并经 `scripts/build.ps1` 同步至 `Assets/audio/`，覆盖共享工业面板/高压断路器（`shared_breaker_close/open`、`shared_estop_press/reset`、`shared_rotary_click`）、原型电机、4 台矿石加工机（粉碎/电弧炉含喷炉爆炸/洗矿/电解）、电磁炉、小型洒水器、相控阵雷达、工具充电站、储电模块、电容模块、工业电灯与甲板电缆/飞线插拔（刻意排除传送带/分流器/漏斗等高频物流建筑以控制工厂底噪）。
6. **统一物品图标离线导出管线（`scripts/export-icons.ps1`）**：
   - 所有 28 个自定义物品均不再在 C# 中手绘像素图标，统一由 `ProceduralAssetFactory.LoadItemIcon(uniqueName)` 按约定加载 `assets/textures/icons/icon_<UniqueName>.png`（256×256 透明 RGBA PNG）。
   - **双源自动导出**：大/中型 3D 建模物品（14 件）通过 `scripts/icons/render_3d_icons.py` 在单次 Blender 无头批次中以 Cycles 工作室三点布光 + 自动包围盒居中 + 柔和投影渲染导出；无 3D 模型或体积极小的通用物料（14 件）通过 `assets/textures/icons/svg/<UniqueName>.svg` 手绘矢量原稿经无头浏览器高倍抗锯齿光栅化导出。
   - **一键命令与新物品兼容**：运行 `.\scripts\export-icons.ps1` 即可增量导出全部图标（支持 `-Force`、`-Item <关键词>`、`-Only3D`、`-OnlySvg`、`-ContactSheet`、`-Engine cycles|eevee`）。后续新增物品只需在 `PluginInfo.cs` 注册 `ItemName*` 并放好对应 `assets/models/<snake_name>/<snake_name>.blend|.obj` 或 `assets/textures/icons/svg/<UniqueName>.svg`（或在 `assets/textures/icons/icons.manifest.json` 微调视角），执行一键命令即可自动发现并导出，运行时零额外代码改动。

7. **高效率可充电电动工具套装（`ElectricToolSystem` & `ElectricToolPatches`）**：
   - 新增 4 件工具类物品：`IR_Tool_ElectricKnife`（29008 电动高频刀）、`IR_Tool_ElectricBow`（29009 电磁复合弓）、`IR_Tool_ElectricAxe`（29010 电动链锯斧）、`IR_Tool_ElectricShovel`（29011 电动震动铲），均参照现实工业原型在 Blender 中建模（`assets/models/electric_tools/electric_*.obj`）并嵌入 DLL，保留原版手部骨骼动画与 `AnimationEventCaller` 事件绑定。
   - 以原生 `ItemInstance.Uses` 映射电量条，通过 `PlayerInventory.RemoveStacksFromSlot` 拦截保证电量耗尽（`Uses == 1`）不损毁工具且禁止继续使用；支持放入 `ToolChargingStationNode` 磁感应充电或手持按 `R` 消耗背包原版电池应急充能。

## 9. 统一外置配置与本地化架构

为避免各功能模块分散读盘或硬编码游戏内展示文案，所有外部 JSON 参数与本地化语言表均收敛到单一启动桥接与单一加载器：

- **统一启动桥接（`Core/GameConfigRuntime.cs`）**：在 `IndustrialRaftPlugin.Awake()` 阶段调用 `GameConfigRuntime.EnsureInitialized()`，集中为纯 C# `GameConfigStore` 与 `LocalizationStore` 注入 `AssetResourceLoader.ReadAllText` 读取器与 BepInEx 日志通道并执行一次性初始化加载。
- **单一翻译加载器（`Utils/LocalizationStore.cs`）**：
  - 全项目**唯一**负责 `assets/localization/zh_CN.txt`（`IndustrialRaft.Assets.zh_CN.txt`）的读取、注释过滤、转义解析（`\n` / `\r` / `\t` / `\\`）与内存字典缓存；其余所有业务模块严禁自行加载翻译文件。
  - **极简操作导向玩家 HUD 原则（Action-Only HUD）**：所有显示在玩家准星/HUD 覆盖层上的提示文本必须极度精简，**只显示当前可执行的操作**（如 `开启`、`关闭`、`启动`、`暂停`、`换向`、`合闸`、`加燃料`、`加水`、`安装`、`拆下`、`筛选`、`左键选起点` 等）；**仅拾取与放入类交互附带物品名与数量**（统一写作 `捡到 2 铁矿` / `捡到 铁矿` / `放入 铁矿`，无括号与多余后缀）；**严禁在玩家 HUD 上显示建筑/机器名称、运行状态、功耗（W）、电量/液位/燃料百分比、距离/长度或表盘读数**；目标当前无可执行操作时（如未跳闸的电缆、纯读数仪表、无料可投/无成品可取的加工机等）必须调用 `RaftGameFacade.HideHud(...)` 保持静默，且操作后不再弹出状态/结果 Toast（反馈由 3D 动画、指示灯、仪表指针与音效自然呈现）。废弃的本地化键与对应源码必须同步删除，不得残留。此限制仅针对玩家 HUD，不影响背包/合成表物品名（`item.*`）、3D 实体 MFD 屏幕（`mfd.*` / `keycap.*`）与 `F8` 调试面板。
  - **全量文案覆盖与 UTF-8 编码约束**：物品名称与描述（`item.*`）、雷达终端键帽与三联 MFD 屏幕（`keycap.*` / `mfd.*`）、岛屿与生物名称（`radar.*`），以及全部玩家 HUD 操作提示（`hud.*`）均通过 `LocalizationStore.T(key)` / `LocalizationStore.T(key, args)` 获取；编辑 `zh_CN.txt` 时必须严格使用 UTF-8 编码读写，禁止经由 PowerShell 5.1 原始中文字符串字面量直接覆写，防止出现 `??` 乱码。
  - **显式错误处理契约（不静默掩盖）**：
    - 缺失翻译文件时记录错误日志并标记 `IsFileMissing = true`；
    - 缺失翻译条目或 `string.Format` 参数不匹配时，**不再回退硬编码中文**，直接返回原始键名 `key` 在游戏内 HUD 显示，并通过按 `key` 去重的告警集合在日志中记录一次错误（`Reload()` 时重置），避免每帧准星刷新刷屏。
- **外置数值配置（`Systems/Config/GameConfigStore.cs`）**：统一加载 `assets/config/items.json`、`machines.json`、`recipes.json`、`tech_tree.json`、`trash_compactor.json`、`drone_trading.json`、`assembler_recipes.json`；字段缺失或语法异常时保持空值并记录错误日志，便于直接修改外置 JSON 调参或拓展配方/交易清单而无需重新编译。

## 10. 当前边界与演进方向

- **大木筏快照分包**：当前全量快照通过单条可靠 P2P 消息发送（Raft 底层 `FastBufferWriter` 自带 LZ4 压缩），可轻松覆盖数百台设备；若未来超大型工厂达到数千台机器，可在 `IndustrialNetworkSync` 传输层无缝增加分片重组（对上层 `IStatefulMachine` 零影响）。
- **纯逻辑单元测试覆盖**：`tests/IndustrialRaft.Tests`（经 `scripts/test.ps1` 编译运行）已覆盖 **71 项**脱离 Unity 的纯逻辑单元测试，涵盖外置 JSON 配置校验、`LocalizationStore` 缺失文件/缺失条目/格式错误回退原始键名与去重日志、流体储罐与净室 3D 水管拓扑/遮挡/6 向弯管位掩码、小型洒水器 5×5 正方形覆盖/跨层过滤/入水口几何与功率计算、电磁炉无限燃料与功率配置、电磁弹射座椅弹道与落点伤害、转基因目录/随机提取/V2 无限叠加编解码与复杂度-不稳定度成功率模型、**工业科技树前置依赖/超级计算机算力推演与后期液冷状态机/屏幕点击命中测试/入水口几何与初始锁定配置**、**工业垃圾压缩机积分/周期/功率/持久化、无人机交易站航程交付/屏幕行命中测试/持久化、工业自动组装机四原料配方/三档控速/3D 屏命中测试/持久化与收集网自动抽料器 1×3 覆域/过滤/木桶背压/持久化**、**全链路 `exclusiveString` 元数据物流透传（传送带/漏斗/端口安全拒绝）与农田电子围栏几何/0.75m 栅格 A* 寻路/机器人基站状态机与转基因种子自循环**、运行角色 `RuntimeRole` 自动判定、电网平衡求解与拓扑几何、物流缓冲仓/传送带路径与车道/分拣路由/漏斗过滤安全回退逻辑以及分步出料器。
- **自主寻路农田机器人与电子围栏子系统（`Machines/Farming/` & `Compat/VanillaFarmAdapter.cs` & `Client/Presenters/FarmBotVisualPresenter.cs`）**：
  - 由 **农田机器人基站（`29051` `IR_Placeable_FarmBotStation`，`TypeId = "FARMER"`，1×1 占地）** 与 **电子围栏信标（`29052` `IR_Placeable_FarmFenceBeacon`，`TypeId = "FFENCE"`）** 组成，支持 4 路颜色通道隔离多片农田；未布置至少 2 个同通道信标时强制进入 `NoFenceStandby`（通电待命、显示 `screen_Help` 求助表情、不发车），2 个信标生成矩形、3 个及以上生成 2D 凸包多边形。
  - 房主权威在木筏局部坐标系构建 `0.75m` 栅格导航图并执行 8 方向 Octile A* 寻路，控制小机器人出车巡田、收割小/中种植箱普通作物及大种植箱乔木（`HarvestableTree`，自动排除 `Cropplot_Grass`）、就地补种并返航提交；客户端复用汤伽罗瓦 `ButlerBot` 外观（从 `Network_Host_Entities.AINetworkBehaviourPrefabs` 按需克隆并剥离全部 AI/战斗/碰撞脚本，同步驱动履带 `_Offset` 滚动与 `screen_Normal`/`screen_Help`/`screen_Stunned` 表情，`ServerOnly` 零加载）。
  - **全链路 `exclusiveString`（转基因 `IRG2|`）无损透传**：拓展 `IItemPortHandler`、`AutomationPortNode`、`ConveyorLane`（Base64 第三段向下兼容紧凑序列化）、`StorageHopperLogic`/`Node`、`ConveyorSplitterNode`、`VanillaStoragePortAdapter` 与 `VanillaInventoryCompat`，使转基因种子/收获物在基站、机器人货舱、传送带、分拣器、漏斗、原版储物箱与玩家手动投取之间全程零损耗流转，收割自动继承亲本基因并清空不稳定度、补种自动回写 `TransgenicPlantRegistry`。
- **工业科技树与超级计算机（`Systems/TechTree/` & `Machines/Supercomputer/`）**：
  - 除甲板电缆（`29003`）、电缆连接头（`29004`）与超级计算机（`29039`）外，其余 39 项可合成工业科技均初始锁定并隐藏于原版研究台（`_hiddenInResearchTable = true`），经 T1–T4 及 T2 节点 `tech_drone_trading`（无人机垃圾回收与交易）、T2–T3 过渡节点 `tech_advanced_chip`（高级芯片工艺，解锁 `IR_Item_AdvancedChip`）、T3 节点 `tech_auto_assembly`（精密自动装配，解锁 `IR_Placeable_AutoAssembler`）与 T3 节点 `tech_auto_farming`（智能农田机器人，解锁 `IR_Placeable_FarmBotStation` 与 `IR_Placeable_FarmFenceBeacon`）共 19 枚科技节点通过超级计算机解锁；创造模式（`learnAllRecipiesAtStart`）自动全解锁。
  - 超级计算机（2×2 甲板，`TypeId = "SUPCOMP"`）仿照相控阵雷达终端交互，支持在 3D 科技树主屏（512×320，5 列布局）直接准星点选节点并在副屏（256×320）查看芯片消耗、功耗、耗时、液冷需求与解锁配方；T1/T2 消耗电力与电路板（`CircuitBoard`），T3/T4 强制要求高级芯片（`IR_Item_AdvancedChip`）与冷却水（支持后置 `-Z` 水管直连或手动加水），内置双独立芯片缓存（`buf` / `abuf`）；左侧 `-X`（`Y=0.65m`）预留标准传送带自动化输入口同时接收电路板与高级芯片；存档经 `TECH_INIT|1` / `TECH|<techId>` 持久化并通过 `TECH_UNLOCK|<techId>` 实时广播至客机。3D 正式模型对接规范见 `docs/design/supercomputer-model-spec.md`。
- **全量 GB2312 12px 点阵字库（`cjk_font_12px.bin`）**：由 `assets/localization/generate_cjk_font.py` 打包完整 GB2312 字符集与符号（共 7,447 字模，189 KB），二分查找渲染，供雷达 MFD、弹射终端与转基因编辑器屏幕共享，杜绝缺字。
- **后续工业产线扩展**：依托已就绪的 `IStatefulMachine`、统一电网、组合式物流与单一本地化架构，后续可平滑接入更多加工产线、配电盘/断路器与多语言翻译表切换。
