# 电网调度、持久化与联机同步设计

本文档说明 Industrial Raft 的电网能量结算、通用有状态机器持久化、房主权威联机同步、控制面板交互契约以及原版与第三方 Mod 兼容机制。

> [!NOTE]
> 如需了解模块整体分层或新增机器操作步骤，请参阅[架构概览](overview.md)与[新增建筑与机器接入指南](adding-new-machines.md)。

## 电网与能量结算引擎

### 拓扑构建与视觉贴合

`PowerGridManager` 以 `PowerEndpoint`（覆盖 `Battery`、`PrototypeGenerator`、`WindTurbine`、`SolarPanel`、`BiofuelTurbine`、`DeckCable`、`BatteryBank`、`CapacitorBank`、`IndustrialLamp`、`ElectricEngine`、`ChargingStation`、`Processor`、`PhasedArrayRadar`、`CationCannon`、`RadarTerminal`、`SmallSprinkler`、`InductionCooker` 等节点类型）为图节点，拓扑边由三部分组成：

- **电缆间自动邻接**：转换到 `GameManager.Singleton.lockedPivot` 的木筏本地坐标判定，保证航行与转向时稳定：
  - 水平相邻：`ay < 0.55` 且单轴间距介于 `0.70–1.95 m`、另一轴偏移 `< 0.55 m`。
  - 垂直跨层：水平距离 `< 0.65 m` 且 `0.55 < ay < 2.75 m`（覆盖半层 `1.21 m` 与全层 `2.42 m`）。
  - 墙地折角：`0.35 < horizDist < 1.15 m` 且 `0.20 < ay < 1.50 m`。
- **电器最近电缆吸附（`FindNearestCableNodeForAppliance`）**：工业电灯、储电模块与原型电机在同层邻接窗口内仅搜索欧氏距离最近的 `DeckCableNode` 建立单点接入，避免绕远或跨格误连。
- **显式连接**：由 `IR_CableConnector` 建立的 `PowerWireLink`（最大距离 `5.0 m`）。

`DeckCableNode` 使用 `CableArmTarget` 区分连接对象：电缆对电缆拉伸半长（`dist * 0.5 + 0.012 m` 双向对接），电缆对电器设置 `FullLength = true` 拉伸全长直达电器接线点；同时根据相邻臂数量与夹角自动切换直通管、弯头或接线盒形态。

### 功率基准

统一换算基准为 **`10 W = 1 BatteryUse/min`**（标准电池 50 Uses，钛电池 100 Uses）。

- **发电端**：`PrototypeGenerator`、`WindTurbine`、`SolarPanel`、`BiofuelTurbine` 以及原版 `WindTurbine` / `BatteryCharger`（通过 `Compat/GameReflection.cs` 读取内部速率与燃料字段）。
- **用电端**：工业设备由 `assets/config/machines.json` 与 `IPowerConsumerNode` 声明；原版设备包括 `ElectricEngine`、`IndustrialLamp`、`Block_CookingStand_Electric`、`Block_CookingStand_Smelter`、`CookingTable_Juicer`、`Electric_Purifier`、`Placeable_RecyclerExtractor`、`Sprinkler`、`Reciever`，未识别电池槽默认兜底 `30 W`。

### 调度与跳闸规则

`PowerGridManager.Tick()` 每 `0.2 s` 执行一次：

1. 按广度优先搜索（BFS）划分连通子网，统计 `GenerationW`、`DemandW`、`totalMaxChargeW`、`totalMaxDischargeW` 与 `totalAvailableSupplyW = GenerationW + totalMaxDischargeW`。
2. **过载跳闸**：若未跳闸且有发电能力或可用储能放电，且 `DemandW > totalAvailableSupplyW + 0.01 W`，则标记子网所有端点跳闸、切断供电并红橙高频闪烁告警；可通过 `IndustrialNetworkSync.RequestBreakerReset` 合闸复位。
3. **发电盈余（`GenerationW >= DemandW`）**：优先供给负载，盈余充入储电模块与电容（受 `totalMaxChargeW` 限制），发电机按 `Clamp01((DemandW + actualChargeW) / GenerationW)` 分配输出与耗油。
4. **发电不足但储能可补足**：发电机满载运行，储能按最大功率比例分担 `DemandW - GenerationW` 缺口。
5. **高负载预警**：`LoadRatio >= 0.85` 时甲板电缆指示灯切换琥珀黄脉冲。
6. **燃料与自放电**：原型电机并网后耗油系数为 `0.20 + 0.80 * loadRatio`（离网空载 `0.35`）；原版 `BatteryCharger` 由房主权威按输出功率扣除生物燃料；储能模块无论是否并网均执行 `selfDischargeW * (0.75 + 0.50 * soc)` 的涓流自放电。

## 统一状态持久化与房主权威联机同步

为复用存档与多人同步能力，项目采用统一的 **机器契约 + 注册表 + 世界快照** 基础设施，核心层对具体机器类型零硬编码。

### 核心抽象：`IStatefulMachine` 与 `MachineStateRegistry`

- **`IStatefulMachine`**（`Systems/IStatefulMachine.cs`）：定义唯一 `MachineTypeId`、`IsPlaced` / `MachineTransform`、`WriteState`、`ApplyState`（幂等且不反向广播）与 `ExecuteHostCommand`。
- **`MachineStateRegistry`**（`Systems/MachineStateRegistry.cs`）：维护所有活跃机器实例；定位时优先匹配原版 `Block.ObjectIndex`，缺失时回退至木筏本地坐标（`0.28 m` 容差）。内置 `StateCodec` 统一使用 `CultureInfo.InvariantCulture` 编解码，规避区域设置导致的小数点解析差异。

### 磁盘持久化

`SaveLoadPatches` 在 `SaveAndLoad.SaveWorld` 时将 `PowerGridPersistence.ExportWorldSnapshotText()` 写入存档同路径的 `.industrialraft` 伴生文件；在 `RestoreRGDGame` 时先清理旧会话并排队延迟恢复。

通用快照格式（`VERSION=2`，向后兼容 `VERSION=1`）：

- `MACHINE|<TypeId>|<ObjectIndex>|<x>|<y>|<z>|<k1=v1;k2=v2;...>`：遍历 `MachineStateRegistry` 自动导出。
- `LINK|<EndpointTokenA>|<EndpointTokenB>`：显式电缆连接头两端点。
- `TRIP_INIT|1` 与 `TRIP|<EndpointToken>`：持久化并同步房主权威跳闸子网的代表端点。
- `TECH_INIT|1` 与 `TECH|<techId>`：超级计算机已解锁科技节点。
- `PLANTGENE|<objIdx>|<encoded>`：种植箱转基因作物数据。

### 房主权威联机同步

- **静默传输信道**：复用原版 `Message_IngameChat` 并携带不可见前缀 `"\u0001IRNET|"`，由 `NetworkSyncPatches` 在 `ChatManager.Deserialize` 前缀补丁中静默拦截并返回 `false`，不污染聊天栏，且天然兼容 PlayFab P2P、Steam 与 `RaftDirectClient` TCP 直连。
- **核心操作码**：
  - `REQ_SNAP`（客机 → 房主）：入局后自动请求初始全量快照（最多重试 5 次）。
  - `FULL_SNAP|<Base64(WorldSnapshot)>`（房主 → 客机）：全量快照；存在远端玩家时每 `3.0 s` 周期广播一次，收敛连续变化量并同步接线拓扑。
  - `M_CMD` / `M_STATE`：客机指令转发房主权威执行，完成后立即定向广播单机状态。
  - `LINK_ADD` / `LINK_DEL` / `BREAKER_RESET` / `BREAKER_TRIPPED`：接线与跳闸状态全网权威收敛。
  - `TECH_UNLOCK` / `NET_EXT`：科技解锁广播与收集网抽料对称清理通知。

## 模块化控制面板交互契约

采用「接口契约 + 自动交互代理 + 遥测驱动」三层解耦：

- **`IControllableMachine`**（`Machines/IControllableMachine.cs`）：定义 `MachineTelemetry` 快照与 5 个标准操作入口。
- **`InstrumentInteractNode`**（`Machines/InstrumentInteractNode.cs`）：由 `IndustrialInstrumentAnimator` 在解析 `*_instruments.txt` 时自动生成于 `RaycastInteractable` 层，沿外法线外凸 `0.26–0.34 m`，涵盖重型拉闸手柄、蘑菇头急停、三档旋钮（节能 `0.6x` / 标准 `1.0x` / 超频 `1.5x`）、启停双键及实时指针表。
- **克隆回绑与防遮挡**：`IndustrialInstrumentAnimator` 仅序列化 `manifestResourceName`，克隆实例在 `Awake()` 或首次更新时调用 `ResolveRuntimeRigs()` 动态回绑 `InstPivot_*`；放置重叠检测盒 `*OverlapBox` 统一置于 `Ignore Raycast`（Layer 2），避免遮挡交互射线。

## 原版空电池槽与第三方 Mod 兼容

### 电池槽供电补丁

`Patches/BatteryPowerPatches.cs` 通过以下补丁使接入电网的原版用电器免扣电池耐久：

- `CanGiveElectricity`、`BatteryUses`（返回 `100`）、`NormalizedBatteryLeft`（返回 `1.0`）Postfix：对电网供电槽伪装满电状态。
- `RemoveBatteryUsesNetworked` 与负数 `AddBatteryUsesNetworked` Prefix：拦截扣电。
- `Battery.Update` / `Battery.OnBatteryMessage` Prefix：空槽供电时跳过原版定时扣减并保留开关响应。

### 第三方 Mod 兼容性

- **`RaftAAALighting`**：开关灯时同步设置点光源子物体的 `SetActive(lit)`、`intensity` 与 `enabled`，确保关灯后缓存阴影彻底熄灭。
- **`RaftDirectClient`**：复用原版 `Message_IngameChat` 通道，无需额外扩展直连协议。

> [!TIP]
> 在超大型木筏（数千台机器）场景下，当前单条可靠 P2P 快照消息依托底层 LZ4 压缩可覆盖数百台设备；若未来达到数千台规模，可在 `IndustrialNetworkSync` 传输层扩展分片重组，对上层 `IStatefulMachine` 保持零影响。
