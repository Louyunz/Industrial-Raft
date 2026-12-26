# Industrial Raft 架构概览

Industrial Raft（木筏重工）是面向《Raft》的 BepInEx + Harmony 工业化 Mod（当前版本 `0.5.0`，插件 GUID `com.industrialraft.core`）。本文档提供运行时模型、模块分层、核心数据流以及外置配置与本地化架构总览。

## 文档导航

- **开发指南**：[新增建筑与机器接入指南](adding-new-machines.md)
- **子系统架构**：[电网调度、持久化与联机同步设计](power-and-sync.md) | [水管与流体供给系统架构](water-pipe-system.md) | [3D 资产、图标与音频管线指南](asset-pipeline.md)
- **参考手册**：[自定义物品与建筑参考（67 项，`29001–29068`）](../reference/items-catalog.md)
- **设计文档**：[超级计算机 3D 模型对接规范](../design/supercomputer-model-spec.md) | [建筑程序化音频声学研究](../design/building-audio-acoustic-research.md)

## 运行时与构建模型

- **双模兼容构建**：提供 SDK 风格 `src/IndustrialRaft/IndustrialRaft.csproj`（供 IDE 导航与重构），同时保留 `scripts/build.ps1` 直接调用 .NET Framework `csc.exe`（C# 5）递归编译 `src/IndustrialRaft/**/*.cs`，输出 `build/IndustrialRaft/` 并默认增量部署至 `Raft\BepInEx\plugins\IndustrialRaft\`。
- **核心依赖程序集**：Raft `Managed` 目录下的 `mscorlib`、`netstandard`、`System`、`System.Core`、`Assembly-CSharp`、`com.rlabrecque.steamworks.net`、`UnityEngine`（Core/ImageConversion/Physics/ParticleSystem/Animation/InputLegacy/IMGUI/TextRendering/UI）、`FMODUnity.dll`，以及 `BepInEx.dll` 与 `0Harmony.dll`。
- **外置优先与内嵌兜底资源管线**：`scripts/build.ps1` 自动扫描并同步 `assets/models/`（排除 `common_parts/`）、`assets/textures/icons/icon_*.png`、WAV 音频、`assets/localization/*.{txt,bin}` 与 `assets/config/*.json` 至插件同级 `Assets/` 目录。`Utils/AssetResourceLoader.cs` 优先读取外部文件，缺失时自动回退至内嵌 Manifest 资源（传入 `-EmbedAssets` 可打包单文件 DLL，传入 `-ExportIcons` 可在编译前增量导出图标）。

## 模块分层与职责

| 目录或文件 | 核心职责 |
| :--- | :--- |
| `Core/PluginInfo.cs` | 插件元信息与自定义物品号段常量（`29001–29068`，共 67 项，`29044` 预留） |
| `Core/ModLog.cs` | 零内部依赖全局日志门面，解除各层对插件入口的反向依赖 |
| `Core/GameConfigRuntime.cs` | 统一外部配置与本地化运行时桥接器，在 `Awake` 阶段绑定读取器与日志并执行一次性加载 |
| `Core/IndustrialRaftPlugin.cs` | BepInEx 入口：解析运行角色、初始化配置、绑定 `F8` 调试面板、执行反射自检并装配模块 |
| `Core/RuntimeRole.cs` 等 | S-C 分离骨架：`ServerModule` 承接权威 Tick、持久化与同步；`ClientModule` 承接视觉、HUD、音效与特效 |
| `Client/Decorators/*` | 客户端 Prefab 视觉装饰层，负责 OBJ/PBR/AO 装配、仪表绑定，以及 `PrefabVisualBatchOptimizer` 静态子网格合批与智能阴影剔除（`ServerOnly` 下零加载） |
| `Client/Presenters/*` | 客户端表现呈现器层，解耦 MFD/交易屏/终端渲染、水管/燃油管弯管联动与视觉同步 |
| `Client/Services/*` & `NullServices.cs` | 离散服务（`ClientAudioService`、`ClientHudService`、`ClientVfxService`）与服务端零开销空实现 |
| `Compat/*` | 原版私有反射集中适配（`GameReflection`）、安全号段与存档迁移（`ItemRegistryCompat`）、高频运行时门面（`RaftGameFacade`）与原版物品模型解析 |
| `Items/Registry/*` | 自定义物品与建筑注册子模块（含公共 `PrefabHelpers` 与数据化本地化挂载） |
| `Items/*` | 手持工具行为：工业扳手、万用表、无线存储终端与光纤连线器 |
| `Patches/*` | 按目标原版类拆分的 Harmony 补丁（物品注册、电池供电、推进、雷达、存档、联机、科技树、转基因、电磁炉、数字存储、斜屋顶门等） |
| `Systems/Config/*` | 零 Unity 依赖 JSON 数值配置子模块（`items.json`、`machines.json`、`recipes.json`、`tech_tree.json`、`trash_compactor.json`、`drone_trading.json`、`assembler_recipes.json`、`mining.json`） |
| `Systems/Power/*` | 工业电网子模块：通用节点契约、纯数值平衡求解器、拓扑 BFS 与功率基准 |
| `Systems/Fluids/*` | 原版淡水管与燃油管直连流体供给子模块（详见[水管与流体供给系统架构](water-pipe-system.md)） |
| `Systems/Logistics/*` | 组合式自动化物流与连续样条传送带底座（端口契约、缓冲仓、路径规划、车道模拟与原版箱适配器） |
| `Systems/Genetics/*` | 转基因目录（15 种植物 / 14 种基因）、`IRG2|` 无限叠加编码、成功率模型与运行时作物注册表 |
| `Systems/TechTree/*` | 工业科技树与解锁状态（23 个科技节点，支持存档与联机同步） |
| `Systems/DigitalStorage/*` | ME 数字存储网络拓扑、磁盘管理与无损物品存取核心 |
| `Systems/IStatefulMachine.cs` 等 | 通用有状态机器契约、`MachineStateRegistry`、`PowerGridPersistence` 与 `IndustrialNetworkSync` |
| `Machines/*` | 各类工业机器节点、控制面板契约（`IControllableMachine`）与纯逻辑子模块 |
| `UI/DebugPanelUI.cs` & `ColliderDebugOverlay.cs` | `F8` 统一调试面板与 `GL` 双通道碰撞体/交互体实时线框调试层 |
| `Utils/*` | 统一资源加载器、单一本地化加载器、软件光栅点阵渲染器、高性能 OBJ 加载器、PBR 材质工厂与 `MaterialVisualHelper`（材质脏写缓存/阴影剔除/视距剔除） |

## 核心交互与数据流

```mermaid
flowchart TD
    BepInEx["IndustrialRaftPlugin (Awake / Update)"] --> Harmony["Harmony Patches"]
    BepInEx --> Tick["PowerGridManager.Tick (0.2 s)"]
    BepInEx --> NetSync["IndustrialNetworkSync.Tick"]
    BepInEx --> Persist["PowerGridPersistence.TickPendingRestore"]

    Harmony --> Reg["CustomItemRegistry (29001–29068)"]
    Harmony --> BatPatch["BatteryPowerPatches"]
    Harmony --> SavePatch["SaveLoadPatches"] --> Persist
    Harmony --> NetPatch["NetworkSyncPatches"] --> NetSync

    Obj["OBJ / 接触 AO / 仪表清单"] --> Loader["ObjMeshLoader & ProceduralAssetFactory"] --> Prefabs["自定义 Prefab & 挂点"]
    Reg --> Prefabs

    Machines["DeckCable / 发电机 / 储能 / 加工机 / ME 网络"] -->|拓扑注册| Tick
    Machines -->|IStatefulMachine 注册| StateReg["MachineStateRegistry"]
    Tools["接线控制器 / 工业扳手 / 面板交互"] -->|RequestMachineCommand / Link / Breaker| NetSync

    StateReg <--> Persist
    Persist <-->|"Export / Apply WorldSnapshot (VERSION=2)"| NetSync

    Tick --> BFS["BuildAdjacencyGraph + BFS 独立子网"]
    BFS --> Eval["EvaluateSubnetwork"]
    Ratings["PowerRatings"] --> Eval
    Eval --> BatPatch
    Eval --> Machines
```

## 统一外置配置与本地化架构

- **单一启动桥接（`Core/GameConfigRuntime.cs`）**：在 `Awake()` 阶段集中为纯 C# `GameConfigStore` 与 `LocalizationStore` 注入 `AssetResourceLoader.ReadAllText` 和日志通道。
- **单一翻译加载器（`Utils/LocalizationStore.cs`）**：全局唯一负责 `assets/localization/zh_CN.txt`（当前 **862 条**键值对）的读取、转义解析与缓存；其余业务模块严禁自行加载翻译文件。缺失文件、缺失条目或格式化失败时直接返回原始键名并按 key 去重记录错误日志。
- **极简操作导向玩家 HUD（Action-Only HUD）**：玩家准星/HUD 仅显示当前可执行操作（例如 `开启`、`合闸`、`换向`）；仅拾取与放入交互附带物品名和数量（例如 `捡到 2 铁矿`、`放入 铁矿`，不加括号）；不显示建筑名、状态、功耗（W）、百分比或读数；无可执行操作时调用 `RaftGameFacade.HideHud(...)` 保持静默，且不弹操作结果 Toast。
- **GB2312 点阵字库**：`cjk_font_12px.bin` 打包完整 GB2312 字符集与符号（共 7,447 字模，189 KB），经 `Utils/PixelCanvasRenderer.cs` 供雷达 MFD、超级计算机、万用表、弹射终端与转基因编辑器屏幕共享。

> [!IMPORTANT]
> 编辑 `assets/localization/zh_CN.txt` 时必须严格使用 UTF-8 编码读写，禁止经由 PowerShell 5.1 原始中文字符串字面量直接覆写，以防出现乱码。

## 质量保障与当前边界

- **纯逻辑单元测试**：`tests/IndustrialRaft.Tests/Program.cs`（运行 `.\scripts\test.ps1`）当前包含 **91 项**脱离 Unity 的纯逻辑单元测试，覆盖外置 JSON 配置、本地化回退与去重日志、流体与水管/燃油管拓扑、洒水器、电磁炉、弹射座椅、转基因编解码与成功率、科技树与超级计算机、垃圾压缩/无人机交易/自动组装/收集网抽料、全链路 `exclusiveString` 元数据透传、农田机器人寻路、采矿平台、生物燃料工厂、斜屋顶门、数字存储以及运行角色判定。
- **扩展边界**：后续新增建筑或机器优先复用 `IStatefulMachine`、`AutomationPortNode`、`IPowerGridNode` 与 `LocalizationStore`，无需改动存档、联机、扳手或构建中心脚本。
