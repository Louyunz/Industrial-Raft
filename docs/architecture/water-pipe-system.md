# 水管与流体供给系统架构说明

本文档说明 Industrial Raft 的**流体储罐与原版水管直连系统**（`Systems/Fluids/*`）的架构设计、网格几何约定、拓扑求解、原版水管 6 向弯折视觉联动及新机器接入方式。

> 相关总览文档见 [Industrial Raft 架构说明](overview.md) 与 [新增建筑 / 机器接入速查表](adding-new-machines.md)。

## 1. 设计目标与核心特性

1. **零原版 Pipe/Bitmask 编译期依赖（净室拓扑求解）**：不直接依赖原版 `Pipe`、`PipeGroup` 或 `BitmaskTile` 内部状态机，仅基于 `BlockCreator.GetPlacedBlocks()`、物品 `UniqueName` 严格白名单与 `Raft lockedPivot` 离散网格执行 3D 6 邻域 BFS 拓扑求解，并可通过纯逻辑单元测试完整验证。
2. **双模供水（自动管网 + 手动灌/取水）**：
   - **自动供水与淡水闭环**：由房主权威通过与设备接口直连的原版淡水管网（`Placeable_Pipe_Water`）从连通的淡水源（原版储水箱 `Placeable_WaterTank`、原版电动净水器 `Placeable_Electric_Purifier`，以及实现通用 `IFluidPipeFreshWaterSource` 接口的工业淡水源，如**工业反渗透净水机 `29045`**与**工业储水罐 `29046`**）自动抽水并广播状态同步。管网求解器严格按 **`FluidSourceRole.Producer`（产水设备）优先于 `FluidSourceRole.Buffer`（缓冲储罐）**排序：正常通电时由产水设备直供下游并为缓冲罐蓄水；电网断电或净水机停机时由工业储水罐无缝兜底供水；多台缓冲罐之间采用带防振荡死区（`2%`）的半差收敛均衡传输。
   - **手动灌水与取水**：支持玩家手持原版水杯/水瓶/水壶对准设备按 `E` 倒入 1 次（按住 `Shift + E` 持续倒入至满罐或容器耗尽），耗尽自动返还空容器；对准工业反渗透净水机或工业储水罐手持空/未满容器亦可按 `E` / `Shift + E` 接取淡水；仅需淡水的设备（如舰载阳离子炮、工业储水罐）会明确拒绝海水。
3. **原版水管原生弯折视觉联动**：不再在机器与水管之间额外拼接独立“过渡桥管”，而是将设备物理入水法兰直接对齐原版水管中心线高度（`Y = 0.14m`）与地基边界，运行时按 6 向连接位掩码动态驱动相邻 `Placeable_Pipe_Water` 自行切换为直通/弯头/三通/十字/立管网格，并在设备拆除或断开时精确还原原版水管外观。
4. **物理墙体遮挡校验**：在入水口→首节水管、水管→水管、水管→水源端口三类边上均执行实体射线遮挡检测，防止隔墙穿模通水；同时兼容原版竖向跨层管路穿过地板/地基。

---

## 2. 模块分工

| 文件 | 依赖范围 | 核心职责 |
| :--- | :--- | :--- |
| `Systems/Fluids/FluidTankLogic.cs` | 零 Unity（已单测） | 流体类型枚举（`FluidRequirementKind`、`FluidKind`）、原版水容器目录 `FluidContainerCatalog`、机器内部储罐逻辑 `FluidTankLogic`（准入校验、容量裁剪、消耗与液位比）、偶数/奇数建筑网格吸附与入水口坐标常量 `WaterInletGeometry` |
| `Systems/Fluids/WaterPipeNetworkSolver.cs` | 零 Unity（已单测） | 木筏离散管网坐标 `GridVec3`、原版物品 `UniqueName` 严格白名单、四向正交方向量化 `QuantizeCardinalXZ`、6 邻域邻接判定 `AreOrthogonalPipeNeighbors`、6 向视觉位掩码计算 `ComputePipeVisualBitmask` 及 3D BFS 拓扑求解器 `SolveInlet` |
| `Systems/Fluids/VanillaFluidSupplyAdapter.cs` | Unity / Raft 运行时 | 管网快照构建与缓存（`TTL = 0.2s`）、活跃工业设备入水口注册表、按需加载 `SO_TileBitmaskAsset_Pipe_Water` 64 项网格表、视线遮挡射线检测 `HasLineOfSight`、管网评估 `EvaluateWaterInletConnection`、弯管视觉应用与 `LateUpdate` 守护、断连恢复、房主抽水 `TryDrawFreshWater` 及手持水容器检测/消耗 |
| `assets/config/machines.json` | 外置 JSON 配置 | 集中定义各耗水设备的流体需求类型、储罐容量与单批/单发耗水量 |

---

## 3. 离散网格与入水口几何约定

### 3.1 木筏管网离散坐标系（`GridVec3`）

所有管网计算均先转换到 `RaftGameFacade.RaftLockedPivot` 本地坐标系，保证木筏航行或转向时拓扑绝对稳定：

- **水平步进**：`HorizontalStep = 1.5m`（相邻管道中心间距）；**吸附步进**：`HorizontalSnap = 0.75m`（两位小数稳定取整，同时兼容奇数格地基中心 `(n + 0.5) * 1.5m` 与偶数格地基缝隙 `n * 1.5m`）。
- **垂直步进**：`VerticalStep = 1.21m`（半层高，一位小数稳定取整）：
  - 底层水管 `localPos.y = 0.14m` → 吸附为 `0.0`，与同层机器/水箱（`Y = 0.0`）对齐；
  - 半层/二层水管 `localPos.y = 1.35m` → 吸附为 `1.2`；全层 `2.56m` → 吸附为 `2.4`。
- **容差**：水平/同层误差 `GridEpsilon = 0.06m`，垂直邻接误差 `VerticalNeighborEpsilon = 0.12m`。

### 3.2 工业设备标准入水法兰坐标

所有耗水工业设备的 3D 模型入水法兰中心高度均统一为 **`Y = 0.14m`**（与原版 `Placeable_Pipe_Water` 水平中心线共轴齐平），法兰端面与建筑外边界平齐：

| 设备 | 占地规格 | 吸附规则 | 入水锚点格（本地） | 朝外法向 | 外法兰探针（本地） | 直连原版水管格（本地） |
| :--- | :--- | :--- | :--- | :--- | :--- | :--- |
| **舰载阳离子炮** (`CationCannonNode`) | `4×6`（`6.0m × 9.0m`） | 偶数格 `SnapEvenFootprintCoord`（`n * 1.5m`） | `(+0.75, 0, -3.75)` | `-Z` (`Vector3.back`) | `(+0.75, 0.14, -4.50)` | `(+0.75, 0.14, -5.25)` |
| **工业洗矿磁选机** (`OreWasher`) | `3×3`（`4.20m × 4.20m`） | 奇数格 `SnapFoundationCenterCoord`（`(n+0.5) * 1.5m`） | `(0, 0, -1.50)` | `-Z` (`Vector3.back`) | `(0, 0.14, -2.25)` | `(0, 0.14, -3.00)` |
| **工业化学电解槽** (`ChemicalElectrolyzer`) | `3×3`（`4.20m × 4.20m`） | 奇数格 `SnapFoundationCenterCoord`（`(n+0.5) * 1.5m`） | `(0, 0, -1.50)` | `-Z` (`Vector3.back`) | `(0, 0.14, -2.25)` | `(0, 0.14, -3.00)` |
| **小型洒水器** (`SmallSprinklerNode`) | `1×1`（`1.50m × 1.50m`） | 奇数格 `SnapFoundationCenterCoord`（`(n+0.5) * 1.5m`） | `(0, 0, 0)` | `-Z` (`Vector3.back`) | `(0, 0.14, -0.75)` | `(0, 0.14, -1.50)` |
| **超级计算机** (`SupercomputerNode`) | `2×2`（`3.00m × 3.00m`） | 偶数格 `SnapEvenFootprintCoord`（`n * 1.5m`） | `(+0.75, 0, -0.75)` | `-Z` (`Vector3.back`) | `(+0.75, 0.14, -1.50)` | `(+0.75, 0.14, -2.25)` |
| **工业反渗透净水机** (`IndustrialDesalinatorNode`，`29045`) | `2×2`（`3.00m × 3.00m`） | 偶数格 `SnapEvenFootprintCoord`（`n * 1.5m`） | `(+0.75, 0, -0.75)` | `-Z`（淡水出水口） | `(+0.75, 0.14, -1.50)` | `(+0.75, 0.14, -2.25)` |
| **工业储水罐** (`IndustrialWaterTankNode`，`29046`) | `1×1`（`1.50m × 1.50m`） | 奇数格 `SnapFoundationCenterCoord`（`(n+0.5) * 1.5m`） | `(0, 0, 0)` | `-Z` 与 `+Z`（双向直通口） | `(0, 0.14, ±0.75)` | `(0, 0.14, ±1.50)` |

---

## 4. 管网拓扑求解与原版物品白名单

### 4.1 严格白名单与原版设备端口几何

`WaterPipeNetworkSolver` 仅按精确 `UniqueName`（忽略大小写）识别原版节点，严格拒绝燃油管（`Placeable_Pipe_Fuel`）或其他模糊命名物品：

| 原版 `UniqueName` | 角色 | 端口几何（原版块本地坐标 → 朝外方向） | 说明 |
| :--- | :--- | :--- | :--- |
| `Placeable_Pipe_Water` | 管网节点 | 6 邻域正交互联（`±1.5m X/Z`、`±1.21m Y`） | 唯一合法的淡水传输管道 |
| `Placeable_WaterTank` | 淡水源 + 视觉端口 | 出水口 `(-1.5, 0, 0)` 朝 `+Z`；入水口 `(0, 0, 0)` 朝 `+Z` | 双口均参与连通性判定，同一水箱在结果中按 `SourceId` 去重 |
| `Placeable_Electric_Purifier` | 淡水源 + 视觉端口 | 出水口 `(0, 0, 0)` 朝 `-X` (`-transform.right`) | 直接抽取 `Electric_Purifier.tank` 内淡水 |
| `Placeable_Sprinkler` | 仅视觉端口 | 入水口 `(0, 0, 0)` 朝 `-Z` (`-transform.forward`) | 仅参与相邻水管弯折位掩码，绝不作为水源 |

### 4.2 求解流程与视线遮挡规则

```mermaid
flowchart LR
    Inlet["设备入水口 (Anchor + OutDir)"] -->|"严格正对 +1.5m 且无墙遮挡"| Entry["首节原版淡水管"]
    Entry -->|"6 邻域正交 BFS + HasLineOfSight"| Pipes["连通淡水管网"]
    Pipes -->|"正对水源端口且无墙遮挡"| Sources["可达原版淡水源 Tank 列表 (去重)"]
    Sources -->|"房主权威 TryDrawFreshWater"| Tank["设备内部 FluidTankLogic"]
    Tank -->|"BroadcastMachineState"| Clients["客机同步状态与液位"]
```

- **视线遮挡（`HasLineOfSight`）**：在 `LayerMasks.MASK_Block` 上发射射线（忽略 Trigger、双方自身 `Block` 层级以及 `Pipe` / `PipeSocket` 标签）。
- **跨层穿透例外**：当两点垂直高差 `|delta.y| > 0.5m` 时，允许射线穿过标签为 `Floor` 或 `Foundation` 的甲板/地板碰撞体，与原版竖向立管跨层布管行为保持一致；水平方向仍严格受实体墙体阻挡。

---

## 5. 原版水管 6 向弯折视觉联动

为了让相邻的 `Placeable_Pipe_Water` 自然弯折/三通/十字对接工业设备法兰，系统直接复用了原版 64 项管道位掩码网格表：

1. **6 位方向掩码**（与 `SO_TileBitmaskAsset_Pipe_Water.bitmaskMeshes` 一一对应）：
   - `BitPosZ = 1` (`+Z`)、`BitNegX = 2` (`-X`)、`BitPosX = 4` (`+X`)、`BitNegZ = 8` (`-Z`)、`BitPosY = 16` (`+Y`)、`BitNegY = 32` (`-Y`)。
2. **按需反射加载网格表**：`EnsurePipeMeshTableLoaded()` 通过 `Resources.Load("TileBitmaskAssets/SO_TileBitmaskAsset_Pipe_Water")`（兜底 `FindObjectsOfTypeAll`）一次性读取 64 项 `(bitmaskIndex, mesh, eulerRotation)`；若资源尚未加载，每 `5.0s` 节流重试。
3. **注册与视觉覆写**：
   - 耗水机器放置激活时调用 `VanillaFluidSupplyAdapter.RegisterMachineInlet(...)`，将自身入水口登记进 `VisualPorts`（不加入 `SourcePorts`）。
   - 每 `0.5s` 刷新拓扑时，调用 `ApplyPipeConnectionVisual(ref _connectedWaterPipeBlock, transform, status)` 将首节水管的 `MeshFilter.sharedMesh` 与 `model.localEulerAngles` 切换为包含工业设备方向在内的完整 6 向网格。
4. **`LateUpdate` 快速守护（`EnsureConnectedPipeVisual`）**：
   - 当玩家在附近增删其他原版水管时，原版 `BitmaskTile.Refresh()` 可能会把首节水管覆写回不含工业设备的网格。
   - 机器在 `LateUpdate()` 中调用 `EnsureConnectedPipeVisual(_waterInletStatus)`：若网格与旋转未变则直接返回（零开销）；一旦检测到被原版覆写，立即失效快照缓存、重算 6 向位掩码并无缝覆回正确网格。
5. **断连与拆除还原（`RestorePipeVisualOnDisconnect`）**：当机器拆除（`OnDestroy`）或与旧水管断开时，先注销入水口并排除自身重建快照，将先前相邻水管精确还原为仅含剩余邻居的自然外观。

---

## 6. 机器配置、手动灌水与交互反馈

### 6.1 设备流体参数（`assets/config/machines.json`）

| 机器 | 需求类型 | 内部储罐容量 | 单批 / 单发耗水 | 缺水行为 |
| :--- | :--- | :--- | :--- | :--- |
| **工业洗矿磁选机** (`OreWasher`) | `AnyWater`（淡水/海水均可） | `100` | `10` / 批 | 暂停新批次加工，通过 3D 液位管与运行指示灯反馈；玩家 HUD 仅在手持水容器时显示 `加水` |
| **工业化学电解槽** (`ChemicalElectrolyzer`) | `AnyWater`（淡水/海水均可） | `120` | `15` / 批 | 暂停新批次加工，通过 3D 液位管与运行指示灯反馈；玩家 HUD 仅在手持水容器时显示 `加水` |
| **舰载阳离子炮** (`CationCannon`) | `FreshWater`（仅限淡水） | `120` | `120` / 发 | 禁止充能/开火；雷达 MFD 区分 `未接水` 与 `缺淡水`；炮体液位视窗实时反映淡水占比 |
| **小型洒水器** (`SmallSprinklerNode`) | `FreshWater`（仅限淡水） | `80` | `4` / 块耕地 | 停止本轮浇水；状态灯琥珀色慢闪，前置液位玻璃管实时反映淡水占比；玩家 HUD 仅显示可执行操作（`加水` / `开启` / `关闭`） |
| **工业反渗透净水机** (`IndustrialDesalinatorNode`，`29045`) | `Producer`（海面直吸或手动海水 → 淡水） | 淡水 `120` / 手动海水 `60` | 产水 `12/s`（`180W` 运行 / `15W` 待机） | 放于底层海面甲板（`deckY <= 0.65m`）时无限吸取海水；高层甲板可手动倒入海水 1:1 淡化；满罐或无海水自动切 `15W` 待机，3D 液位窗/泵头旋转/LED/低频泵循环音效表达状态 |
| **工业储水罐** (`IndustrialWaterTankNode`，`29046`) | `Buffer`（仅限淡水，`0W` 无源） | `1200` | 管网最大传输 `40/s` | 自动从管网 `Producer` 蓄水并与更高液位比 `Buffer` 均衡（死区 `2%`、半差收敛防振荡）；断电或净水机停机时继续平稳向超算水冷、洗矿机、洒水器等供水；正面 `1.34m` 可视化液位窗实时升降 |

### 6.2 手动水容器灌水（`FluidContainerCatalog`）

单位与原版 `Tank` 严格一致：**1 次倾倒 = `10` 单位**（水杯 1 次 = 10，水瓶 2 次 = 20，水壶 5 次 = 50）：

- **淡水容器**：`PlasticCup_Water`、`PlasticBottle_Water`、`Canteen_Water`（耗尽分别返还 `PlasticCup_Empty` / `PlasticBottle_Empty` / `Canteen_Empty`）。
- **海水容器**：`PlasticCup_SaltWater`、`PlasticBottle_SaltWater`、`Canteen_SaltWater`（洗矿机与电解槽接受，阳离子炮拒绝并提示仅限淡水）。
- **操作方式**：手持容器对准设备按 `E` 倒入 1 次，按 `Shift + E` 一次性倒满或倒空当前容器；所有注水操作经 `IndustrialNetworkSync.RequestMachineCommand` 路由至房主权威执行并同步全员。

### 6.3 联机同步与极简操作提示

- **拓扑评估与视觉**：房主与客机均可在本地运行 `EvaluateWaterInletConnection` 与 `EnsureConnectedPipeVisual`，确保全员看到的弯管视觉与连管状态一致。
- **抽水与存档**：仅房主调用 `status.TryDrawFreshWater(remainingSpace)`（内部调用原版 `Tank.ModifyTankRPC(-take, null)`）扣减原版储水箱/净水器水量，随后写入自身 `FluidTankLogic` 并调用 `IndustrialNetworkSync.BroadcastMachineState(this)` 同步；机器内部水量通过 `IStatefulMachine.WriteState` / `ApplyState` 自动随 `.industrialraft` 存档持久化。
- **Action-Only 玩家 HUD**：遵循全项目极简操作 HUD 约束，玩家准星不展示缺水/接管状态后缀或液位百分比，仅在手持可用水容器且储罐未满时显示 `加水`（其余无可执行操作时调用 `RaftGameFacade.HideHud` 保持静默）；管网连接与液位状态通过 3D 弯管联动、液位玻璃管、运行指示灯及雷达 MFD 呈现。

---

## 7. 新耗水机器接入清单

新增一台需要接入原版水管系统的机器时，按以下 5 步接入即可：

1. **配置参数**：在 `assets/config/machines.json` 中为机器补充 `fluidRequirement`（`"AnyWater"` 或 `"FreshWater"`）、`fluidCapacity` 与单次消耗量，并在机器节点持有 `FluidTankLogic` 实例（通过 `WriteState` / `ApplyState` 持久化液位）。
2. **3D 入水法兰对齐**：在 Blender 建模脚本中将物理入水法兰中心固定在 `Y = 0.14m`（Unity 局部高度），外端面贴齐建筑外边界并配蓝色标识套筒，对应 `WaterInletGeometry` 定义锚点格与朝外法向。
3. **注册与注销入水口**：
   - 放置激活时调用 `VanillaFluidSupplyAdapter.RegisterMachineInlet(transform, anchorTileLocalPos, outwardDirLocal, flangeLocalPos)`；
   - `OnDestroy()` 中调用 `VanillaFluidSupplyAdapter.UnregisterMachineInlet(transform)` 及 `VanillaFluidSupplyAdapter.RestorePipeVisualOnDisconnect(_connectedPipeBlock, transform)`。
4. **周期刷新与 `LateUpdate` 守护**：
   - 在 `Update()` 中每 `0.5s` 调用 `EvaluateWaterInletConnection(...)` → `ApplyPipeConnectionVisual(...)` → 房主侧 `status.TryDrawFreshWater(...)` 并广播状态；
   - 在 `LateUpdate()` 中调用 `VanillaFluidSupplyAdapter.EnsureConnectedPipeVisual(_waterInletStatus)`。
5. **手动灌水（可选）**：在交互区 `OnIsRayed` 中调用 `VanillaFluidSupplyAdapter.InspectHeldWaterContainer(...)` 展示提示，按 `E` / `Shift+E` 时调用 `ConsumeHeldWaterContainer(...)` 并经 `IndustrialNetworkSync.RequestMachineCommand` 房主入罐。

---

## 8. 单元测试覆盖

`tests/IndustrialRaft.Tests/Program.cs`（运行 `.\scripts\test.ps1`）已包含 11 项零 Unity 纯逻辑测试覆盖流体、水管、小型洒水器与淡水闭环系统：

- `Fluid_AnyWaterAndFreshWaterTankLogic`：淡水/海水准入、容量裁剪、消耗、配置解析与偶数/奇数坐标吸附。
- `FluidPipe_ItemNameAllowListStrictness`：原版水管/储水箱/电动净水器/洒水器白名单严格匹配与燃油管/自制管拒绝。
- `FluidPipe_GridSnapAndOrthogonalNeighbors`：水平 `0.75m` 吸附、垂直 `1.21m` 跨层吸附、6 邻域正交判定与斜向/跨格拒绝。
- `FluidPipe_InletDirectionAndOcclusion`：入水口方向/错层拒绝与入水口/中段/水源三处墙体遮挡阻断。
- `FluidPipe_MultiHop3DBfsAndSourcePorts`：3D 跨层多跳 BFS、孤岛排除、水箱双口去重与背向水源拒绝。
- `FluidPipe_CationCannonAndWetProcessorInletCoords`：阳离子炮与 3×3 湿法加工机单口精确坐标校验。
- `FluidPipe_VisualBitmaskBendingAndRestore`：6 向位掩码映射、单管/弯头/三通/竖向立管/墙体遮挡/拆除还原及与洒水器共邻场景验证。
- `SmallSprinkler_CoverageSquareCornersSixthTileAndVertical`：5×5 正方形覆盖（全部 25 格及四角边缘耕地纳入、第 6 格严格排除）与跨层高度过滤（±1.21m 纳入、±2.42m 排除）。
- `SmallSprinkler_InletGeometryPowerAndConfig`：1×1 后置 `-Z` 入水法兰 `(0, 0.14, -0.75)` 与原版水管 `(0, 0.14, -1.50)` 对接几何、30W/5W/0W 功率需求及 `machines.json` 配置校验。
- `WaterLoop_IndustrialDesalinatorProductionPowerAndOutlet`：工业反渗透净水机 `180W/15W/0W` 功耗、海面直连无限产水（`12/s`）与高层手动海水 1:1 淡化、断电/跳闸/满罐待机切换及后置 `-Z` 出水口几何校验。
- `WaterLoop_IndustrialWaterTankBufferEqualizationAndPriority`：工业储水罐 `1200` 容量与 `-Z`/`+Z` 双口几何、双罐液位均衡防振荡死区（`2%`）与半差收敛、管网 `Producer` 优先于近距 `Buffer` 排序以及断电后由储水罐无缝兜底供水验证。
