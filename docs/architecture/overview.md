# Industrial Raft 架构说明

面向《Raft》的 BepInEx + Harmony 工业化 Mod（当前版本 `0.5.0`，插件 GUID `com.industrialraft.core`）。

## 1. 运行时与构建模型

- **零 `.csproj` 构建**：由 `scripts/build.ps1` 直接调用 .NET Framework `csc.exe` 递归编译 `src/IndustrialRaft/**/*.cs`（当前共 16 个源文件），输出单文件 `build/IndustrialRaft.dll` 并默认部署到 `Raft\BepInEx\plugins\`。
- **依赖程序集**：Raft `Managed` 目录下的 `mscorlib`、`netstandard`、`System`、`System.Core`、`Assembly-CSharp`、`UnityEngine`（Core/Physics/Animation/InputLegacy/UI）以及 `BepInEx.dll`、`0Harmony.dll`。
- **资源内嵌**：`assets/models/industrial_lamp/industrial_lamp.obj` 通过 `/resource:...,IndustrialRaft.Assets.industrial_lamp.obj` 直接打入 DLL，运行时零外部文件依赖。

## 2. 模块分层与职责

| 目录 / 文件 | 核心职责 |
| :--- | :--- |
| `Core/PluginInfo.cs` | 插件元信息与自定义物品号段常量（`90001`–`90006`） |
| `Core/IndustrialRaftPlugin.cs` | BepInEx 入口：配置项绑定（调试发放快捷键默认 `F8`）、Harmony 注册、`Update` 驱动 `PowerGridManager.Tick()` |
| `Items/CustomItemRegistry.cs` | 注入 `ItemManager.allAvailableItems`、定义合成配方、基于原版模板构建并剥离冗余碰撞体的自定义 Prefab 与手持模型 |
| `Items/IndustrialWrenchBehaviour.cs` | 工业扳手：左键调速/查电网/合闸复位/开关电灯，右键拆除端点连接头并返还 |
| `Items/WireToolBehaviour.cs` | 电缆连接头工具：两端点选取、实时预览线渲染、建链/拆链并扣返物品 |
| `Patches/ItemRegistrationPatches.cs` | `ItemManager` 生命周期、`Settings.LocalizeItemsDirectly`、建筑放置规则代理（`SO_BlockQuadType` / `SO_BlockCollisionMask`）、`UseItemController.Awake` 手持挂点注入 |
| `Patches/BatteryPowerPatches.cs` | 让空电池槽在电网供电期间直接工作、免扣耐久并避免空引用 |
| `Systems/PowerGridManager.cs` | 电网中心：端点注册表、Raft 坐标邻接判定、BFS 子网划分、发/储/用能量结算、过载跳闸与合闸复位 |
| `Systems/PowerRatings.cs` | 功率换算基准（`10 W = 1 BatteryUse/min`）与原版发电/用电设备运行时反射读取 |
| `Systems/PowerWireVisual.cs` | 电缆连接头 3D 管状网格生成（红/蓝双极引线、铜接线耳、密封套管、防穿板主缆） |
| `Machines/DeckCableNode.cs` | 贴面甲板/墙面电缆节点：动态 6 向管段拉伸、直通/弯头/接线盒形态切换与电网状态指示灯 |
| `Machines/PrototypeGeneratorAnimator.cs` | 工业原型电机：燃料管理、1x/2x/3x 挡位、按电网负载动态调耗油与动画 |
| `Machines/BatteryBankNode.cs` | 工业储电模块：Wh 容量、三档模式（自动/仅充电/仅放电）、涓流自放电与 5 段电量灯条 |
| `Machines/IndustrialLampNode.cs` | 航海工业电灯：15W 负载、开关控制、点光源/灯丝/玻璃泡/内罩/状态灯同步 |
| `Utils/ObjMeshLoader.cs` | 轻量嵌入式 OBJ 解析器与网格缓存（处理 Blender 右手系到 Unity 左手系转换） |
| `Utils/ProceduralAssetFactory.cs` | 程序化材质（含标准透明玻璃材质）、图标 `Sprite` 与层设置辅助 |

## 3. 核心交互与数据流

```mermaid
flowchart TD
    BepInEx["IndustrialRaftPlugin (Awake / Update)"] --> Harmony["Harmony Patches"]
    BepInEx --> Tick["PowerGridManager.Tick() (0.2s)"]
    Harmony --> Reg["CustomItemRegistry (90001-90006)"]
    Harmony --> BatPatch["BatteryPowerPatches"]
    Reg --> Prefabs["自定义 Prefab & UseItemController 挂点"]
    Obj["嵌入式 OBJ (industrial_lamp.obj)"] --> Loader["ObjMeshLoader"] --> Prefabs
    Machines["DeckCable / Generator / BatteryBank / Lamp"] -->|注册/注销| Tick
    Tools["WireTool / IndustrialWrench"] -->|连接/拆线/复位/调速| Tick
    Tick --> BFS["BuildAdjacencyGraph + BFS 独立子网"]
    BFS --> Eval["EvaluateSubnetwork"]
    Ratings["PowerRatings (反射读取原版字段)"] --> Eval
    Eval --> BatPatch
    Eval --> Machines
```

## 4. 自定义物品与建筑清单

所有自定义物品预留 `90000+` 号段，避开原版 `UniqueIndex`：

| ID | UniqueName | 中文名 | 放置类型 | 配方 | 关键参数 |
| :--- | :--- | :--- | :--- | :--- | :--- |
| `90001` | `IR_IndustrialWrench` | 工业扳手 | 手持工具 | 木板 x1 + 塑料 x1 | 左键操作/复位，右键拆接头 |
| `90002` | `IR_Placeable_PrototypeGenerator` | 工业原型电机 | `DPS.Floor` | 木板 x2 + 塑料 x2 | `1x=120W / 2x=240W / 3x=360W`，燃料上限 `180s`（生物燃料 `+90s` / 木板 `+30s`） |
| `90003` | `IR_Placeable_PowerCable` | 甲板电缆 | `DPS.Floor` + `DPS.Wall` | 树叶 x2 + 铜锭 x1 | 贴面高 `1.7cm`，直径 `3.2cm`，最多 6 条动态邻接臂 |
| `90004` | `IR_CableConnector` | 电缆连接头 | 手持工具 | 树叶 x1 + 铜锭 x1 | 最大拉线距离 `5.0m` |
| `90005` | `IR_Placeable_BatteryBank` | 工业储电模块 | `DPS.Floor` | 塑料 x4 + 铜锭 x4 | 容量 `3600Wh`，最大充/放 `240W / 360W`，基准自放电 `0.15W` |
| `90006` | `IR_Placeable_IndustrialLamp` | 航海工业电灯 | `DPS.Floor` | 木板 x2 + 塑料 x1 + 铜锭 x1 + 玻璃 x1 | 额定耗电 `15W`，暖金点光源（`range=14`，`intensity=2.4`） |

### 模板复用与放置规则代理

- Prefab 从原版干净的家具模板克隆并调用剥离逻辑去除原版网格、旧碰撞体及 `colliderPrefab`，避免残留空气墙。
- 通过 `PlacementTemplatesByIndex` 记录自定义建筑对应的原版模板列表，`ItemRegistrationPatches` 拦截 `SO_BlockQuadType.AcceptsBlock` 与 `SO_BlockCollisionMask.IgnoresBlock` 委托给模板判定，实现甲板与墙面双表面兼容。
- `UseItemController.Awake` 补丁查找原版 `Hammer`（备选 `Axe`）的骨骼挂点，将自定义工具视觉挂到角色手部层级。

## 5. 电网与能量结算引擎

### 5.1 拓扑构建

`PowerGridManager` 以 `PowerEndpoint`（支持 `Battery`、`PrototypeGenerator`、`DeckCable`、`BatteryBank`、`IndustrialLamp` 五类）为图节点，边来自两部分：

1. **自动邻接**：转换到 `GameManager.Singleton.lockedPivot` 的 Raft 本地坐标判定（随木筏航行/旋转稳定）：
   - 水平相邻：`ay < 0.55` 且单轴间距 `(0.70, 1.95)`、另一轴偏移 `< 0.55`。
   - 垂直跨层：水平距离 `< 0.65` 且 `0.55 < ay < 2.75`（覆盖半层 `1.21m` 与全层 `2.42m`）。
   - 墙地折角（仅电缆间）：`0.35 < horizDist < 1.15` 且 `0.20 < ay < 1.50`。
2. **显式连接**：由 `IR_CableConnector` 建立的 `PowerWireLink`（最大距离 `5.0m`）。

`DeckCableNode` 根据相邻臂数量与夹角自动切换外观：恰好 2 臂且无外部连接头时，若方向点积 `< -0.92` 为直通管（隐藏接线盒与弯头），否则显示 `elbowJoint`；其余情况（端点、分支、外接接头）显示接线盒。

### 5.2 功率基准（`PowerRatings`）

统一换算基准：**`10 W = 1 BatteryUse / min`**（标准电池 50 Uses，钛电池 100 Uses）。

- **发电端**：`PrototypeGenerator`、`WindTurbine`（反射读取 `batteryChargesPerTick`、`rechargeTimer`、`efficiancy`、`hasBeenPlaced`）、`BatteryCharger`（`chargePerFuelTick`、`chargeTriggerRate`、`fuelTank`、`hasBeenPlaced`）。
- **用电端**：`IndustrialLamp`（固定 `15W`）、`Block_CookingStand_Electric`、`Block_CookingStand_Smelter`、`CookingTable_Juicer`、`Electric_Purifier`、`Placeable_RecyclerExtractor`、`Sprinkler`、`Reciever`，未识别电池槽兜底 `30W`。

### 5.3 调度与跳闸规则（每 `0.2s` 执行一次）

1. 按 BFS 划分连通子网，统计 `GenerationW`、`DemandW`、`totalMaxChargeW`、`totalMaxDischargeW`、`totalAvailableSupplyW = GenerationW + totalMaxDischargeW`。
2. **过载跳闸**：若未跳闸且有发电能力或可用储能放电，且 `DemandW > totalAvailableSupplyW + 0.01f`，则标记子网所有端点跳闸、切断供电并红橙高频闪烁告警；支持对准电缆/电机/电灯/电池槽复位（`TryResetBreaker`）。
3. **发电盈余（`GenerationW >= DemandW`）**：优先供给负载，盈余充入储电模块（受 `totalMaxChargeW` 限制），发电机按 `Clamp01((DemandW + actualChargeW) / GenerationW)` 分配输出与耗油。
4. **发电不足但储能可补足**：发电机满载（若存在），储电模块按请求比例分担 `DemandW - GenerationW` 缺口。
5. **高负载预警**：`LoadRatio >= 0.85f` 时甲板电缆指示灯切换琥珀黄脉冲。
6. **燃料与自放电**：
   - 原型电机并网后耗油系数为 `0.20 + 0.80 * loadRatio`（离网空载 `0.35`）。
   - `BatteryCharger` 并网供电时按输出功率反算消耗生物燃料。
   - `BatteryBankNode` 无论是否并网均执行 `selfDischargeW * (0.75 + 0.50 * soc)` 的涓流自放电（并网时在 `ApplyEnergyStep` 中结算，离网时在本地 `Update` 结算）。

## 6. 原版空电池槽供电补丁（`BatteryPowerPatches`）

通过 Harmony 补丁使已入网的原版用电器无需插实体电池即可工作：

- `CanGiveElectricity`、`BatteryUses`（返回 `100`）、`NormalizedBatteryLeft`（返回 `1f`）Postfixes：对电网供电槽伪装有电状态。
- `RemoveBatteryUsesNetworked` 与负数 `AddBatteryUsesNetworked` Prefixes：拦截扣电并返回 `true`。
- `Battery.Update` Prefix：空槽且由电网供电时跳过原版每 10s 扣减 `batteryInstance.Uses` 的逻辑。
- `Battery.OnBatteryMessage` Prefix：拦截 `Messages.Battery_OnOff` 维持空槽开关响应。
- `Helper.OnLeaveGame` Postfix：退出存档时调用 `PowerGridManager.ClearAll()` 防止跨存档脏引用。

## 7. Blender → Unity 嵌入式 OBJ 管线

以 `assets/models/industrial_lamp/`（共 11 个部件对象、`6,568` 个三角面）为例，坐标变换链严格如下：

1. **Blender 导出**：`industrial_lamp.obj` 中灯泡中心 `Z ≈ -0.205`，立柱 `Z ∈ [0.050, 0.100]`，红接线柱 `X ≈ -0.036, Z ≈ -0.169`，蓝接线柱 `X ≈ +0.036, Z ≈ -0.169`。
2. **`ObjMeshLoader` 导入镜像**：对顶点与法线执行 `x = -x` 转换到 Unity 左手系，并用三角扇与 `(0, i+1, i)` 绕序翻转保持正面朝外；解析结果按资源名缓存 `List<ParsedPart>`。
3. **Prefab 朝向对齐**：`CustomItemRegistry` 在 `VisualRoot` 上施加 `Quaternion.Euler(0f, 180f, 0f)`（再次翻转 X 与 Z），最终 Unity 局部坐标为：
   - 灯泡与点光源：`(0, 1.165, +0.205)`
   - 立柱碰撞体：`center = (0, 0.82, -0.075)`
   - 红/蓝接线柱：`(-0.036, 0.070, +0.169)` 与 `(+0.036, 0.070, +0.169)`（与 `PowerGridManager.GetTerminalPositions` 对齐）

## 8. 当前边界与演进方向

- **存档持久化**：当前电机燃料、储电模块 `StoredWh` / 模式、电灯开关与显式 `PowerWireLink` 均为运行时内存状态，尚未接入 Raft 存档序列化。
- **联机同步**：功率结算与状态变更目前以本地客户端视角驱动（仅 `BatteryCharger` 耗油判断了 `Raft_Network.IsHost`），后续需设计网络消息同步拓扑与设备状态。
- **测试覆盖**：`tests/` 目录预留给脱离 Unity 的纯逻辑测试，后续可将电网图调度与功率计算从 `MonoBehaviour` 耦合中抽离以支持自动化单元测试。
