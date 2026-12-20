# Industrial Raft 架构说明

面向《Raft》的 BepInEx + Harmony 工业化 Mod（当前版本 `0.5.0`，插件 GUID `com.industrialraft.core`）。

## 1. 运行时与构建模型

- **零 `.csproj` 构建**：由 `scripts/build.ps1` 直接调用 .NET Framework `csc.exe` 递归编译 `src/IndustrialRaft/**/*.cs`（当前共 34 个源文件），输出单文件 `build/IndustrialRaft.dll` 并默认部署到 `Raft\BepInEx\plugins\`。
- **依赖程序集**：Raft `Managed` 目录下的 `mscorlib`、`netstandard`、`System`、`System.Core`、`Assembly-CSharp`、`com.rlabrecque.steamworks.net`、`UnityEngine`（Core/Physics/Animation/InputLegacy/UI）以及 `BepInEx.dll`、`0Harmony.dll`。
- **资源内嵌**：`industrial_lamp.obj`、`electric_engine.obj`、`charging_station.obj`、`electric_arc_furnace.obj`、`ore_washer.obj`、6 个通用独立物料 OBJ（`item_ingot/glass/ore/dust/slurry/crystal.obj`）、4 件电动工具原型 OBJ（`electric_knife/bow/axe/shovel.obj`）与重型电动引擎 FMOD WAV 音频均通过 `/resource:...,IndustrialRaft.Assets.<name>` 直接打入 DLL，运行时零外部文件依赖。

## 2. 模块分层与职责

| 目录 / 文件 | 核心职责 |
| :--- | :--- |
| `Core/PluginInfo.cs` | 插件元信息与自定义物品号段常量（`29001`–`29025`，位于 `RGD_Slot` `short` 安全区间） |
| `Core/IndustrialRaftPlugin.cs` | BepInEx 入口：配置项绑定（调试发放快捷键默认 `F8`）、启动期反射自检、全部 Harmony 补丁注册、统一离局清理订阅、`Update` 驱动持久化延迟恢复、联机同步与 `PowerGridManager.Tick()` |
| `Compat/GameReflection.cs` | **原版私有反射适配层**：统一收口全项目全部 38 处原版私有字段/方法反射绑定，并在 `Awake` 执行一次性 `ValidateAll()` 自检告警 |
| `Compat/ItemRegistryCompat.cs` | **原版物品与存档契约兼容层**：强制校验 `short` 安全号段（`1..32766`）与防原版 ID 冲突、兜底 `ItemInstance_Recipe.NewCost` 防研究台异常、统一管理放置模板映射，并透明迁移旧存档 `90001..90025` 与历史溢出号段 `24465..24489` |
| `Compat/RaftGameFacade.cs` | **运行时高频游戏门面**：统一封装 HUD 提示/隐藏、木筏 `lockedPivot` 坐标转换、Layer 常量、主机/读档状态与唯一 `OnSessionCleanup` 离局清理事件 |
| `Items/CustomItemRegistry.cs` | 注入 `ItemManager.allAvailableItems`、定义合成配方、基于原版模板构建并剥离冗余碰撞体的自定义 Prefab 与手持模型 |
| `Items/IndustrialWrenchBehaviour.cs` | 工业扳手：左键调速/换向/查电网/合闸复位/开关电灯，右键拆除端点连接头并返还（所有变更均经 `IndustrialNetworkSync` 路由） |
| `Items/WireToolBehaviour.cs` | 电缆连接头工具：两端点选取、实时预览线渲染、经 `IndustrialNetworkSync` 建链/拆链并扣返物品 |
| `Patches/ItemRegistrationPatches.cs` | `ItemManager` 生命周期与旧号段 `GetItemByIndex` 兼容映射、唯一 `Helper.OnLeaveGame` 清理广播、`Settings.LocalizeItemsDirectly`、建筑放置规则代理（`SO_BlockQuadType` / `SO_BlockCollisionMask`）、`UseItemController.Awake` 手持挂点注入 |
| `Patches/BatteryPowerPatches.cs` | 让空电池槽在电网供电期间直接工作、免扣耐久并避免空引用 |
| `Patches/PropulsionPatches.cs` | 拦截 `RaftVelocityManager.RecalculateMotors`、`EngineControls`（启停/换向一键联动）及 `BlockCreator`（1.5m 网格吸附与中央镂空水池放置校验） |
| `Patches/SaveLoadPatches.cs` | 拦截 `SaveAndLoad.SaveWorld` / `RestoreRGDGame`，挂载世界存档 Sidecar 读写与读档前状态重置 |
| `Patches/NetworkSyncPatches.cs` | `ChatManager.Deserialize` Prefix 静默拦截 `"\u0001IRNET|"` 联机同步包 |
| `Systems/IStatefulMachine.cs` | **通用有状态机器契约**：统一定义机器类型 ID、状态序列化/反序列化与房主权威指令执行接口 |
| `Systems/MachineStateRegistry.cs` | 机器实例注册表（按 `Block.ObjectIndex` 主定位 + Raft 本地坐标兜底定位）与 `StateCodec`（`InvariantCulture` 无区域性 KV 编解码） |
| `Systems/PowerGridPersistence.cs` | 世界级快照引擎（`VERSION=2` 通用格式，兼容 `VERSION=1`）：统一服务磁盘 Sidecar 存档持久化与联机全量快照序列化/应用 |
| `Systems/IndustrialNetworkSync.cs` | 房主权威联机同步层：指令转发、单机增量状态广播、3 秒周期全量快照收敛、末端接线与跳闸复位同步 |
| `Systems/PowerGridManager.cs` | 电网中心：端点注册表、Raft 坐标邻接与最近电缆吸附、BFS 子网划分、发/储/用能量结算、过载跳闸与合闸复位 |
| `Systems/PowerRatings.cs` | 功率换算基准（`10 W = 1 BatteryUse/min`）与原版发电/用电设备运行时反射读取 |
| `Systems/OreProcessingRecipes.cs` | 现实世界矿物倍增配方表（粉碎 1→2 矿粉 + 伴生沙子、电弧炉免木板高速冶炼与砂烧玻璃） |
| `Systems/PowerWireVisual.cs` | 电缆连接头 3D 管状网格生成（红/蓝双极引线、铜接线耳、密封套管、防穿板主缆） |
| `Machines/DeckCableNode.cs` | 贴面甲板/墙面电缆节点：动态 6 向管段拉伸（支持电器全长贴合臂）、直通/弯头/接线盒形态切换与电网状态指示灯 |
| `Machines/PrototypeGeneratorAnimator.cs` | 工业原型电机（实现 `IStatefulMachine`）：燃料管理、1x/2x/3x 挡位、按电网负载动态调耗油与动画 |
| `Machines/BatteryBankNode.cs` | 工业储电模块（实现 `IStatefulMachine`）：Wh 容量、三档模式（自动/仅充电/仅放电）、涓流自放电与 5 段电量灯条（专注电网储能，不再直接为电动工具充电） |
| `Machines/IndustrialLampNode.cs` | 航海工业电灯（实现 `IStatefulMachine`）：15W 负载、开关控制、兼容 `RaftAAALighting` 阴影代理的点光源与视觉同步 |
| `Machines/ElectricEngineNode.cs` | 重型电动推进引擎（实现 `IStatefulMachine`）：3×3 中央大明轮、180W 负载、250 地基承重（冗余 300 半速）、前进/倒船换向与明轮/操纵杆动画 |
| `Machines/ToolChargingStationNode.cs` | 工具充电站（实现 `IStatefulMachine`，TypeId `CHRG`）：额定 `60W` 磁感应充电台（充满自动 `0W` 待机），按 `E` 放入/取回电动工具、实时 3D 展示槽内工具与 5 段进度灯条，拆毁自动返还工具 |
| `Machines/IndustrialProcessorNode.cs` | 通用工业加工机（实现 `IStatefulMachine`，覆盖 `CRSH` 工业粉碎机 `80W`、`WASH` 工业洗矿磁选机 `100W`、`ELEC` 工业化学电解槽 `180W` 与 `EFRC` 工业电弧炉 `140W`）：输入队列、主/副产物缓冲、空闲 `0W` 待机、专属视觉动画与 `E`/`Shift+E`/`R` 交互 |
| `Utils/ObjMeshLoader.cs` | 轻量嵌入式 OBJ 解析器与网格缓存（处理 Blender 右手系到 Unity 左手系转换） |
| `Utils/ProceduralAssetFactory.cs` | 程序化材质（含标准透明玻璃材质）、图标 `Sprite` 与层设置辅助 |

## 3. 核心交互与数据流

```mermaid
flowchart TD
    BepInEx["IndustrialRaftPlugin (Awake / Update)"] --> Harmony["Harmony Patches"]
    BepInEx --> Tick["PowerGridManager.Tick() (0.2s)"]
    BepInEx --> NetSync["IndustrialNetworkSync.Tick()"]
    BepInEx --> Persist["PowerGridPersistence.TickPendingRestore()"]

    Harmony --> Reg["CustomItemRegistry (90001-90006)"]
    Harmony --> BatPatch["BatteryPowerPatches"]
    Harmony --> SavePatch["SaveLoadPatches"] --> Persist
    Harmony --> NetPatch["NetworkSyncPatches"] --> NetSync

    Obj["嵌入式 OBJ (industrial_lamp.obj)"] --> Loader["ObjMeshLoader"] --> Prefabs["自定义 Prefab & UseItemController 挂点"]
    Reg --> Prefabs

    Machines["DeckCable / Generator / BatteryBank / Lamp"] -->|拓扑注册| Tick
    Machines -->|IStatefulMachine 注册| StateReg["MachineStateRegistry"]
    Tools["WireTool / IndustrialWrench / E键交互"] -->|RequestMachineCommand / Link / Breaker| NetSync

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
| `29004` | `IR_CableConnector` | 电缆连接头 | 手持工具 | 树叶 x1 + 铜锭 x1 | 最大拉线距离 `5.0m` |
| `29005` | `IR_Placeable_BatteryBank` | 工业储电模块 | `DPS.Floor` | 塑料 x4 + 铜锭 x4 | 容量 `3600Wh`，最大充/放 `240W / 360W`，基准自放电 `0.15W` |
| `29006` | `IR_Placeable_IndustrialLamp` | 航海工业电灯 | `DPS.Floor` | 木板 x2 + 塑料 x1 + 铜锭 x1 + 玻璃 x1 | 额定耗电 `15W`，暖金点光源（`range=14`，`intensity=2.4`） |
| `29007` | `IR_Placeable_ElectricEngine` | 重型电动推进引擎 | `DPS.Floor` | 木板 x12 + 塑料 x8 + 铜锭 x8 | 3×3 中央大明轮，额定 `180W`，承重 `250` 地基（冗余至 `300` 半速），支持前进/倒船与原版引擎叠加推力 |
| `29008`–`29011` | `IR_Tool_Electric*` | 电动高频刀 / 电磁复合弓 / 电动链锯斧 / 电动震动铲 | 手持工具 | 金属锭 + 螺栓 + 电路板 + 电池 | 高效率充能工具，耗尽停在 `Uses=1` 不损毁，通过工具充电站或按 `R` 消耗背包电池充能 |
| `29012` | `IR_Placeable_ToolChargingStation` | 工具充电站 | `DPS.Floor` | 金属锭 x2 + 塑料 x4 + 铜锭 x2 + 电路板 x1 | 充电负载 `60W`（充满 `0W` 待机），约 `6.7s` 从 `0%` 充至 `100%`，紧邻甲板电缆自动并网或接正面红/蓝接线柱 |
| `29013`–`29015` | `IR_Item_MetalDust` / `CopperDust` / `TitaniumDust` | 金属矿粉 / 铜矿粉 / 钛矿粉 | 堆叠材料（20） | 工业粉碎机加工产出 | 矿物倍增中间产物，放入工业电弧炉 1:1 冶炼为对应金属锭 |
| `29016` | `IR_Placeable_OreCrusher` | 工业粉碎机 | `DPS.Floor` | 金属锭 x4 + 铜锭 x2 + 螺栓 x4 + 废料 x6 | 额定 `80W`（空闲 `0W`），1 原矿 → 2 矿粉（+25% 沙子），1 石头 → 2 沙子，2 废料 → 1 金属矿粉 |
| `29017` | `IR_Placeable_ElectricArcFurnace` | 工业电弧炉 | `DPS.Floor` | 金属锭 x6 + 铜锭 x4 + 电路板 x1 + 玻璃 x2 | 额定 `140W`（空闲 `0W`），免木板高速冶炼电解晶/矿粉/原矿为金属锭（1x/2x/4x），1 沙子 → 1 玻璃；**直接投入含水湿法精矿浆会引发水汽爆沸喷炉爆炸** |
| `29018`–`29020` | `IR_Item_PurifiedMetalDust` / `PurifiedCopperDust` / `PurifiedTitaniumDust` | 湿法金属精矿浆 / 湿法铜精矿浆 / 湿法钛精矿浆 | 堆叠材料（20） | 工业洗矿磁选机加工产出 | 4 倍产线中间湿法浸出产物（含水与氯盐，直接入电弧炉会喷炉炸毁，须送入工业化学电解槽电积提纯） |
| `29021` | `IR_Placeable_OreWasher` | 工业洗矿磁选机 | `DPS.Floor` | 金属锭 x4 + 铜锭 x4 + 塑料 x6 + 电路板 x1 + 玻璃 x2 | 额定 `100W`（空闲 `0W`），2 矿粉 → 3 湿法精矿浆（附带湿式磁选尾泥/浮选尾砂/钛铁矿伴生铁粉），2 沙子 → 1 黏土 |
| `29022`–`29024` | `IR_Item_Electrolytic*` / `SpongeTitaniumCrystal` | 电解纯铁晶 / 阴极电解铜晶 / 海绵钛晶块 | 堆叠材料（20） | 工业化学电解槽加工产出 | 4 倍产线电化学精炼干燥产物，放入工业电弧炉极速真空重熔 1:1 铸锭 |
| `29025` | `IR_Placeable_ChemicalElectrolyzer` | 工业化学电解槽 | `DPS.Floor` | 金属锭 x6 + 铜锭 x6 + 电路板 x2 + 玻璃 x4 + 电池 x1 | 额定 `180W`（空闲 `0W`），3 湿法精矿浆 → 4 电解晶（附带爆炸粉末/金属矿粉副产），4 沙子 → 1 爆炸粉末 |

### 模板复用与放置规则代理

- Prefab 从原版干净的家具模板克隆并调用剥离逻辑去除原版网格、旧碰撞体及 `colliderPrefab`，避免残留空气墙。
- 通过 `PlacementTemplatesByIndex` 记录自定义建筑对应的原版模板列表，`ItemRegistrationPatches` 拦截 `SO_BlockQuadType.AcceptsBlock` 与 `SO_BlockCollisionMask.IgnoresBlock` 委托给模板判定，实现甲板与墙面双表面兼容。
- `UseItemController.Awake` 补丁查找原版 `Hammer`（备选 `Axe`）的骨骼挂点，将自定义工具视觉挂到角色手部层级。
- **非合成材料配方约束**：所有不可手搓的中间产物（如矿粉、湿法精矿浆、电解晶）在 `ItemInstance_Recipe` 中必须设为 `CraftingCategory.Nothing` 且初始化空 `NewCost` 数组，避免进入 `Inventory_ResearchTable.CreateMenuItems` 时因 `NewCost == null` 抛出 `NullReferenceException` 中断后续原版配方的研究台与合成表初始化。

## 5. 电网与能量结算引擎

### 5.1 拓扑构建与视觉贴合

`PowerGridManager` 以 `PowerEndpoint`（支持 `Battery`、`PrototypeGenerator`、`DeckCable`、`BatteryBank`、`IndustrialLamp`、`ElectricEngine`、`ChargingStation`、`Processor` 八类）为图节点，边来自三部分：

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
- **用电端**：`ElectricEngine`（固定 `180W`）、`IndustrialLamp`（固定 `15W`）、`Block_CookingStand_Electric`、`Block_CookingStand_Smelter`、`CookingTable_Juicer`、`Electric_Purifier`、`Placeable_RecyclerExtractor`、`Sprinkler`、`Reciever`，未识别电池槽兜底 `30W`。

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
  - **向后兼容**：读取器保留对 `VERSION=1` 旧格式行（`BANK` / `LAMP` / `GEN`）的解析，老存档无缝升级。

### 6.3 房主权威联机同步（`IndustrialNetworkSync` & `NetworkSyncPatches`）

- **静默传输信道**：复用 Raft 原版 `Message_IngameChat`（`Messages.Ingame_Chat_Message`）携带不可见前缀 `"\u0001IRNET|"`，通过 `Raft_Network.SendP2P` / `RPC(..., EP2PSend.k_EP2PSendReliable, NetworkChannel.Channel_Game)` 发送，并由 `NetworkSyncPatches` 在 `ChatManager.Deserialize` Prefix 静默截获返回 `false`。不自定义 `Messages` 枚举值，因此天然兼容原版 PlayFab P2P、Steam 与 `RaftDirectClient` TCP 直连，且完全不污染聊天栏。
- **协议操作码**：
  - `REQ_SNAP`（客机 → 房主）：客机入局后自动请求初始全量快照（最多重试 5 次）。
  - `FULL_SNAP|<Base64(WorldSnapshot)>`（房主 → 客机）：全量世界快照；房主在存在远端玩家（`net.PlayerCount > 1`）时每 `3.0s` 周期广播一次，用于收敛连续变化量（电量 `StoredWh`、燃料 `FuelSeconds`、跳闸状态）并调用 `PowerGridManager.PruneLinksNotIn` 精确同步接线拓扑。
  - `M_CMD|<TypeId>|<ObjIdx>|<x>|<y>|<z>|<Cmd>|<ArgsKV>`（客机 → 房主）：客机交互转发至房主执行。
  - `M_STATE|<TypeId>|<ObjIdx>|<x>|<y>|<z>|<StateKV>`（房主 → 客机）：房主执行完指令后立即定向广播该机器最新状态，实现零延迟交互反馈。
  - `LINK_ADD` / `LINK_DEL` / `BREAKER_RESET`（客机 ↔ 房主）：末端连接头插拔与过载跳闸复位，由房主权威执行后触发全量快照广播。

### 6.4 新增机器接入规范（Standard Checklist）

后续新增任何工业机器（如电炉、粉碎机、自动分拣机、变压器等），只需按以下 4 步接入，**无需修改 `PowerGridPersistence`、`IndustrialNetworkSync` 或任何网络/存档 Patch**：

1. **实现 `IStatefulMachine`**：在机器 `MonoBehaviour` 上定义唯一 `MachineTypeId`（推荐大写短标识，如 `"SMELTER"`），实现 `WriteState`、`ApplyState`（注意使用 `StateCodec` 解析数值并在末行刷新视觉）和 `ExecuteHostCommand`。
2. **注册生命周期**：在机器完成放置/激活时调用 `MachineStateRegistry.Register(this)`，在 `OnDestroy()` 中调用 `MachineStateRegistry.Unregister(this)`。
3. **所有交互走统一入口**：不要在 `OnIsRayed` 或工具脚本里直接修改状态字段，统一调用 `IndustrialNetworkSync.RequestMachineCommand(this, "<cmd>", args, out feedback)`；若有消耗背包物品（如加燃料），先在本地校验并扣除或按权威返回处理。
4. **接入电网与跳闸（若用电/发电）**：向 `PowerGridManager` 注册对应端点并在 `OnIsRayed` 跳闸复位时调用 `IndustrialNetworkSync.RequestBreakerReset(...)`。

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
   - `assets/models/electric_arc_furnace/electric_arc_furnace.obj`（28 部件、27,544 三角面，3×2 地基规模 `3.96m × 2.64m × 3.64m`）：Raft 风格铆钉铁架 + 纯程序化流形耐火砖圆筒炉膛与真实开放出铁口 + 后左现实排布三相油浸式电炉变压器（槽钢底座、双侧集油管散热片阵列、顶部储油柜与油位视窗、3 根四层伞裙陶瓷高压套管与三相平行重型铜母排）+ 前置熔融浇注池 + 紧凑液压剪切切割机（`Furnace_CutterFrame` / `Furnace_CutterBlade`）+ 切割机后方 9 滚筒冷却暂存区，左/右侧均按统一标准配置进出料法兰接口（`AutoInletLocalPosition` / `AutoOutletLocalPosition`）。Prefab 采用 **7 盒精细化组合碰撞体**（底座、炉膛、龙门立柱、油浸变压器、浇注滚筒台、切割机龙门、控制台）消除空气墙，并配超大无阻挡 `RaycastInteractable` 交互区方便投取料；挂载炉盖铰链枢轴（`FurnaceLidPivot`）、三相电极升降枢轴（`FurnaceElectrodePivot`）、铸坯平移缩放枢轴（`FurnaceBilletPivot`）、切割机刀头升降枢轴（`FurnaceCutterBladePivot`）、传送带滑出枢轴（`FurnaceOutputSlidePivot`）以及克隆自原版熔炉的烟囱烟雾 `ParticleSystem`（`furnaceChimneySmokePS`）。整批熔炼期间成品以炉内熔融态（`_moltenCount`）保留于炉膛内，整批完成后严格按 **浇注升液 → 浇注池冷却凝固 → 铸坯送进切割机逐刀切断并飞溅火花 → 暂存滚筒区一字平铺出现独立标准金属锭** 的 4 阶段顺序流水线演出；前底座红/蓝接线柱 `(±0.15, 0.30, +1.355)` 与自动电缆吸附基点 `(0, 0.017, +1.28)` 均与 `PowerGridManager` 对齐。
   - `assets/models/ore_washer/ore_washer.obj`（37 部件、20,452 三角面，3×3 地基规模 `4.20m × 4.20m × 2.98m`）：阶梯式重型铸铁底座与 Raft 漂流木防滑走道 + 右侧标准化 4 面中空进料滑槽直通调浆搅拌筒真实流形开口（内置 `WasherAgitatorPivot` 顶驱双层叶轮）+ 后右海水离心泵与立式压力滤筒管路 + 中央高位龙门架与湿式半逆流永磁筒式磁选转鼓（`WasherMagneticDrumPivot` + 双侧重型铜励磁线圈 + 顶部 5 喷嘴高压喷淋管与克隆原版 `World` 空间水雾粒子 `washerSteamPS`）+ 后左尾矿旋流澄清桶 + 前置脱水浓缩池（`WasherBasinFillPivot`）、精矿斜槽液流（`Washer_SlurryStream`）、往复式液压刮泥推板（`WasherScraperPivot`）与左侧 9 滚筒暂存出料台（承载面高 `0.65m`）+ 3 块微歪铆接做旧金属警示牌。左右进出料法兰接口（`AutoInletLocalPosition = (-2.10, 0.65, +0.20)`、`AutoOutletLocalPosition = (+2.10, 0.65, +1.05)`）严格对齐 `IndustrialItemVisuals` 标准；采用 **9 盒精细碰撞体**与无重叠 `InputOnly` / `OutputOnly` 纯 `E` 键分区交互；整批洗选完成后严格按 **精矿顺槽排入脱水池 → 振动静置脱水浓缩 → 往复刮板逐批推上滚筒暂存区出现独立精矿浆模型** 的顺序状态机推进；前底座红/蓝接线柱 `(±0.15, 0.24, +2.21)` 与电缆吸附基点 `(0, 0.017, +2.08)` 均与 `PowerGridManager` 对齐。
   - `assets/models/chemical_electrolyzer/chemical_electrolyzer.obj`（36 部件、29,048 三角面，3×3 地基规模 `4.20m × 4.20m × 3.09m`）：参照现实工业电积/电解精炼车间机组建模，含阶梯式重型底座与漂流木检修走道 + 右侧标准化 4 面中空进料滑槽直通圆柱形酸浸溶料槽（带顶驱搅拌泵与输液管路）+ 后右硅整流油浸变压器（双侧 7 散热片、储油柜、3 瓷瓶套管与正/负重型叠层铜母排）+ 中央敞口耐酸多格电解主槽（带真实前置观察视窗、槽沿铆钉排、内部发光电解液、6 块固定阳极板与 5 块可吊装不锈钢阴极板组）+ 跨槽 4 柱龙门收获桁车（`ElecHoistTravelPivot` → `ElecCathodeLiftPivot` 联动 `Elec_CathodeRack` 与 `Elec_CathodeCrystals`）+ 后左立式酸雾洗涤塔（塔顶 `(+1.52, 2.86, -1.34)` 挂载原版风格排气粒子 `elecMistPS`）+ 前置阴极液压剥片工位（`ElecStripperJawsPivot`）与左侧 9 滚筒暂存出料台（承载面高 `0.65m`）+ 3 块微歪铆接做旧警示牌。材质使用 `512×512` 轻度做旧 4 通道 PBR 管线（`_MainTex` + `_BumpMap` + 逐像素 `_MetallicGlossMap` + `_OcclusionMap`），磨损程度与电弧熔炉保持一致。左右进出料法兰接口（`AutoInletLocalPosition = (-2.10, 0.65, +0.18)`、`AutoOutletLocalPosition = (+2.10, 0.65, +1.08)`）严格对齐 `IndustrialItemVisuals` 标准；采用 **9 盒精细碰撞体**与无重叠 `InputOnly` / `OutputOnly` 纯 `E` 键分区交互；整批电积完成后严格按 **桁车垂直吊出阴极板组 → 沿轨前移至剥片工位 → 液压剥片钳逐批刮落晶体至滚筒暂存区出现独立电解晶 → 空阴极板归位入槽** 的 4 阶段顺序状态机推进；前底座红/蓝接线柱 `(±0.15, 0.24, +2.21)` 与电缆吸附基点 `(0, 0.017, +2.08)` 均与 `PowerGridManager` 对齐。
   - `assets/models/ore_crusher/ore_crusher.obj`（31 部件、15,420 三角面，3×2 地基规模 `3.96m × 2.64m × 2.28m`）：参照现实重型工业颚式矿石破碎机（Jaw Crusher）建模，含阶梯式工字钢底座与漂流木检修走道 + 右侧标准化 4 面中空进料口与完全同轴对齐（`Z = -0.08`）的弹簧减振 34° 倾斜格筛振动给料机 + 中央敞口重型铸铁颚破主机（含固定高锰钢波纹齿颚板 `Crusher_FixedJaw`、偏心轴往复摆动动颚 `CrusherMovingJawPivot`、前置大型 6 辐铸铁飞轮 `CrusherFlywheelPivot`、后置双 V 带从动轮 `CrusherRearSheavePivot`、后置肘板与拉紧弹簧机构、后右带散热肋条 TEFC 驱动电机与主动皮带轮 `CrusherMotorPulleyPivot`、双 V 带与黄色安全护罩）+ 破碎腔顶原版风格扬尘粒子（`crusherDustPS`）+ 与颚破机箱完全同轴（`Z = -0.16`）的底部出料溜槽、左侧 9 滚筒出料暂存台与标准化 4 面中空出料口 + 前左控制台（双仪表、急停、5 段进度灯条、状态灯）与 2 块做旧警示牌。左右进出料法兰接口（`AutoInletLocalPosition = (-1.98, 0.65, -0.08)`、`AutoOutletLocalPosition = (+1.98, 0.65, -0.16)`）严格对齐 `IndustrialItemVisuals` 标准；采用 **7 盒精细碰撞体**与无重叠 `InputOnly`（`X <= +0.58`）/ `OutputOnly`（`X >= +0.64`）纯 `E` 键分区交互；流程采用 **临时进料仓（`_inputCount`）→ 倾斜振动给料机传送（`_crusherTransitCount`）→ 颚破破碎腔（`_crusherChamberCount`）** 严格耦合状态机：先从临时仓取 1 批矿石爬坡落斗后才启动动颚破碎与计时，快结束时若临时仓有余料再提前取下一块上给料机无缝衔接，破碎腔内矿石随进度由整块逐步裂解缩小，前底座红/蓝接线柱 `(±0.15, 0.30, +1.355)` 与电缆吸附基点 `(0, 0.017, +1.28)` 均与 `PowerGridManager` 对齐。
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
5. **嵌入式 FMOD 3D 空间音效管线（`ElectricEngineAudio`）**：
   - 物理合成的 3 段 WAV（`electric_engine_start.wav` 5.6s / `electric_engine_loop.wav` 4.0s / `electric_engine_stop.wav` 4.8s）作为嵌入资源打包进 `IndustrialRaft.dll`，运行时通过 Raft 原生 `FMODUnity.RuntimeManager.CoreSystem`（`MODE.OPENMEMORY | MODE._3D | MODE.CREATESAMPLE`）直接加载到内存，不依赖 Unity Audio。
   - 运行循环采用 `MODE.LOOP_NORMAL` 实现采样级严格零间断循环；启动→运行（`0.45s`）与运行→停机（`0.095s`，停机 `110ms` 即刻触发高压接触器脱扣）均采用等功率 `cos/sin` 交叉淡化，并实时读取 `vca:/master` 与 `vca:/sfx` 音量滑块与大明轮中心 3D 空间衰减（`3.5m–32m`）。
6. **高效率可充电电动工具套装（`ElectricToolSystem` & `ElectricToolPatches`）**：
   - 新增 4 件工具类物品：`IR_Tool_ElectricKnife`（90008 电动高频刀）、`IR_Tool_ElectricBow`（90009 电磁复合弓）、`IR_Tool_ElectricAxe`（90010 电动链锯斧）、`IR_Tool_ElectricShovel`（90011 电动震动铲），均参照现实工业原型在 Blender 中建模（`assets/models/electric_tools/electric_*.obj`）并嵌入 DLL，保留原版手部骨骼动画与 `AnimationEventCaller` 事件绑定。
   - 以原生 `ItemInstance.Uses` 映射电量条，通过 `PlayerInventory.RemoveStacksFromSlot` 拦截保证电量耗尽（`Uses == 1`）不损毁工具且禁止继续使用；支持对准 `BatteryBankNode` 按 `E` 消耗电网储能（满充 `15 Wh`）或手持按 `R` 消耗背包原版电池应急充能。

## 9. 当前边界与演进方向

- **大木筏快照分包**：当前全量快照通过单条可靠 P2P 消息发送（Raft 底层 `FastBufferWriter` 自带 LZ4 压缩），可轻松覆盖数百台设备；若未来超大型工厂达到数千台机器，可在 `IndustrialNetworkSync` 传输层无缝增加分片重组（对上层 `IStatefulMachine` 零影响）。
- **测试覆盖**：`tests/` 目录预留给脱离 Unity 的纯逻辑测试，后续可将电网图调度、`StateCodec` 与功率计算从 `MonoBehaviour` 耦合中抽离以支持自动化单元测试。
- **后续工业产线扩展**：依托已就绪的 `IStatefulMachine` 与统一电网架构，后续可平滑接入电力熔炉、自动矿石处理线、配电盘/断路器与自动化物流节点。
