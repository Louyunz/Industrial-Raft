# 新增建筑 / 机器接入速查表

> [!NOTE]
> 本文档面向 Industrial Raft 开发与协作。阅读后可完成一台新建筑或机器的注册、Prefab 装配、交互/存档/联机/物流接入与构建验证，无需通读全仓代码。

## 最小改动清单

新增一台标准建筑或机器，通常只需改动以下 **4–5 处**：

| # | 文件位置 | 改动内容 |
| :--- | :--- | :--- |
| 1 | `src/IndustrialRaft/Core/PluginInfo.cs` | 分配连续 `ItemIndex*`（当前已用至 `29068`，安全区间 `29001–29999`）与 `ItemName*`（`IR_Placeable_*`） |
| 2 | `src/IndustrialRaft/Items/Registry/CustomItemRegistry.cs` + 对应领域 partial + `Client/Decorators/ClientPrefabVisualDecorator.*.cs` | 增加静态字段与属性；在 `GetAllCustomItems()` 与 `CreateCustomItems()` 注册；在 `CustomItemRegistry` 仅构建逻辑骨架与碰撞体，OBJ/PBR/AO 与仪表盘等纯视觉装配放入 `Client/Decorators/`（确保 `ServerOnly` 零视觉开销） |
| 3 | `src/IndustrialRaft/Items/Registry/CustomItemRegistry.Localization.cs` + `assets/localization/zh_CN.txt` | 在 `RefreshLocalization()` 调用 `ApplyLocalizedItem(_myMachineItem, "my_machine")`，并在 `zh_CN.txt` 补充 `item.<key>.name` / `item.<key>.desc` 与该机器全部 `hud.<machine>.*` 极简操作提示 |
| 4 | `src/IndustrialRaft/Machines/<YourMachineNode>.cs` | 实现机器 `MonoBehaviour`，按需组合即插即用能力接口与逻辑；所有面向玩家的 HUD 文本统一通过 `LocalizationStore.T(...)` 读取 |
| 5 | `assets/models/<snake_name>/` + `assets/textures/icons/icons.manifest.json`（+ 纯逻辑单测） | 放入分材质多槽 `.obj` + 单张 `1024×1024` Cycles 接触 AO 图 `<name>_ao.png` + `*_instruments.txt` 并导出图标；若有零 Unity 纯逻辑类，加入 `scripts/test.ps1` 与 `tests/IndustrialRaft.Tests/Program.cs` |

### 已实现零样板自动发现——无需改动以下中心类

- **存档与联机同步**：无需修改 `PowerGridPersistence.cs`、`IndustrialNetworkSync.cs`、`SaveLoadPatches.cs`（实现 `IStatefulMachine` 并向 `MachineStateRegistry` 注册即可）。
- **工业扳手左键**：无需修改 `IndustrialWrenchBehaviour.cs`（实现 `IWrenchInteractable` 即可自动路由）。
- **传送带吸附与物流**：无需修改 `ConveyorToolBehaviour.cs`、`LogisticsManager.cs`（挂 `AutomationPortNode` 并 `BindAndActivate` 即自动被 `GetComponentsInChildren<AutomationPortNode>()` 发现）。
- **物流提示名称**：无需修改 `ConveyorNetworkManager.cs`（实现 `IMachineDisplayName` 即可自动展示中文名）。
- **本地化文件加载**：无需自行读取语言表或维护字典（由 `Utils/LocalizationStore.cs` 全局唯一加载并在 `Core/GameConfigRuntime.cs` 统一初始化）。
- **F8 调试发物面板**：无需修改 `DebugPanelUI.cs`（自动读取 `CustomItemRegistry.GetAllCustomItems()`）。
- **构建与资源打包**：无需修改 `scripts/build.ps1`（自动递归发现 `src/IndustrialRaft/**/*.cs`、`assets/models/**` 下的模型/PBR 贴图/仪表清单、`icon_*.png`、`assets/config/*.json` 与本地化文件）。

## 分步接入流程

### 分配 ID 与物品注册

1. 在 `Core/PluginInfo.cs` 添加常量（例如：`ItemIndexMyMachine = 29069`、`ItemNameMyMachine = "IR_Placeable_MyMachine"`）。
2. 在 `CustomItemRegistry.cs` 声明 `private static Item_Base _myMachineItem;`，暴露只读属性，将 `_myMachineItem` 加入 `GetAllCustomItems()`，并在 `CreateCustomItems()` 中调用 `BuildMyMachineItem(...)`。
3. 在 `BuildMyMachineItem` 中：
   - 调用 `InitDefaultEmptySettings(item)` 与 `ProceduralAssetFactory.LoadItemIcon(uniqueName)`。
   - 地面建筑调用 `FindCleanPlaceableTemplate(allItems, out templateItem)`（墙面/侧面附着调用 `FindWallPlaceableTemplate`），并注册 `RegisterPlacementTemplate(item.UniqueIndex, templateItem)`。
   - 创建 `item.settings_buildable = new ItemInstance_Buildable(customPrefab, true, true, false);` 与 `ItemInstance_Recipe`（**必须赋值非空 `NewCost`**）。

### 构建 Prefab（使用 `CustomItemRegistry.PrefabHelpers.cs`）

复用内置 Prefab Helpers，约 20 行即可完成干净的骨架、碰撞、端口与交互装配（严格使用 C# 5 语法）：

```csharp
PlaceableBlockPrefabContext ctx = CreateBasePlaceableBlockPrefab(
    template, item, "IR_Prefab_MyMachine",
    DPS.Floor, true, false, Axis.Y, true);

// 反转双 UV 架构（UV0 = 512+ px/m 分材质真实 PBR 平铺，UV1 = 1024x1024 Cycles 接触 AO 叠加）
Texture2D aoOverlay = ProceduralAssetFactory.LoadBakedAoDetailTexture(
    "IndustrialRaft.Assets.my_machine_ao.png", "IR_MyMachine_AO", 0.74f);

Material matIron = ProceduralAssetFactory.ApplyBakedAoOverlay(
    ProceduralAssetFactory.CreateWeatheredMaterial(
        "IR_MyMachine_Iron", new Color(0.21f, 0.23f, 0.26f, 1f), 0.72f, 0.48f,
        ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.44f, 101, 1.10f),
    aoOverlay);
Material matHull = ProceduralAssetFactory.ApplyBakedAoOverlay(
    ProceduralAssetFactory.CreateWeatheredMaterial(
        "IR_MyMachine_Hull", new Color(0.18f, 0.38f, 0.43f, 1f), 0.16f, 0.52f,
        ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.28f, 211, 1.15f),
    aoOverlay);
Material matWood = ProceduralAssetFactory.ApplyBakedAoOverlay(
    ProceduralAssetFactory.CreateWeatheredMaterial(
        "IR_MyMachine_Wood", new Color(0.48f, 0.32f, 0.19f, 1f), 0.02f, 0.16f,
        ProceduralAssetFactory.WeatheringStyle.WeatheredWood, 0.90f, 307, 1.20f),
    aoOverlay);

Dictionary<string, Material> matMap = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);
matMap["Mat_CastIron"] = matIron;
matMap["Mat_Hull"] = matHull;
matMap["Mat_WoodTrim"] = matWood;
// 第 5 参数 tileableUv0WithAtlasUv1 = true：
// 仅对挂载了 ApplyBakedAoOverlay（_UVSec=1）的结构材质自动互换 UV0/UV1，
// 警示贴花/屏幕/水柱/按键文字/滚动皮带等动态材质自动保留 OBJ 原始 UV0！
Dictionary<string, Renderer> parts = ObjMeshLoader.InstantiateParts(
    "IndustrialRaft.Assets.my_machine.obj", ctx.VisualRoot.transform, matMap, matIron, true);

// 地面机若需与 0.04m 甲板电缆无碰撞共位，实体盒与重叠盒底面须 >= Y=0.14m
BoxCollider colBody = AddSolidBoxCollider(
    ctx.RootObj.transform, "MyMachineBodyCol", new Vector3(0f, 0.75f, 0f), new Vector3(1.10f, 1.22f, 1.10f));
AddOverlapBox(
    ctx.RootObj.transform, "MyMachineOverlapBox", ctx.OverlapLayer, new Vector3(0f, 0.76f, 0f), new Vector3(1.16f, 1.20f, 1.16f));

MyMachineNode node = ctx.RootObj.AddComponent<MyMachineNode>();

// 标准化物流端口（地面承载面高度 Y = 0.65m）
AutomationPortNode.AttachTo(
    ctx.RootObj.transform, "AutoPort_In", "main_in",
    AutomationPortDirection.Input, AutomationTransportMedium.SolidBelt,
    new Vector3(0f, IndustrialItemVisuals.StandardConveyorSurfaceY, -0.75f), Vector3.back, 0.70f);

MyInteractZone zone;
GameObject zoneObj = CreateInteractZone<MyInteractZone>(
    ctx.RootObj.transform, "MyMachineInteract", new Vector3(0f, 0.80f, 0f), new Vector3(1.20f, 1.20f, 1.20f), out zone);
zone.ownerNode = node;

FinalizePlaceableBlockPrefab(ctx.Block, new BoxCollider[] { colBody }, new Collider[] { colBody, zoneObj.GetComponent<BoxCollider>() });
```

> [!TIP]
> 若使用侧面附着（如 `DPS.Wall`），将 `useFallbackFloorStability` 设为 `false`，并调用 `ConfigureStabilityGizmo(...)` 定向探测载体碰撞体；若含模块化仪表盘，调用 `IndustrialInstrumentAnimator.BindFromManifestResource("IndustrialRaft.Assets.<name>_instruments.txt", ctx.VisualRoot, parts, node)`。

### Raft 原生射线交互硬约束（严禁省略）

> [!IMPORTANT]
> 以下 4 条规则来自 Raft `Assembly-CSharp.dll` 原生射线与 HUD 机制，违背任一条都会导致**编译零警告、单测全通过、但游戏内准星完全无法交互**，新增任何可交互建筑或跨 Mod 复用本规范时必须逐条核对：

1. **必须具备 `RaycastInteractable` 图层触发盒**：Raft 玩家交互射线仅检测 `LayerMasks.MASK_RaycastInteractable`（图层 `"RaycastInteractable"`），**不会**命中 `"Block"` 图层。实心物理碰撞盒保持 `"Block"` 图层；交互区必须使用独立触发盒（`BoxCollider.isTrigger = true`，尺寸略大于机身，图层设为 `LayerMask.NameToLayer("RaycastInteractable")`，若返回 `-1` 则扫描 `LayerMasks.MASK_RaycastInteractable.value` 首个置位比特兜底）。
2. **`RaycastInteractable` 与 `IRaycastable` 绑定规则**：原版 `RaycastInteractable.InitRaycastables()` 只执行**自身 GameObject** 上的 `GetComponents<IRaycastable>()`，不查父物体也不查子物体。合法装配路径仅有两条：
   - **路径 A（推荐，子触发区）**：使用 `CreateInteractZone<T>`，把 `T : IRaycastable`、`RaycastInteractable` 与 `isTrigger` `BoxCollider` 全部挂在同一个 `RaycastInteractable` 图层子物体上；
   - **路径 B（节点在 `rootObj`）**：`RaycastInteractable` 与 `IRaycastable` 同挂在 `rootObj` 上，交互触发子物体挂 `RaycastInteractable_Redirect` 并调用 `SetRaycastInteractableTarget(raycast)`。**严禁**把 `RaycastInteractable` 单独挂在 `Block` 碰撞体子物体上而把 `IRaycastable` 留在 `rootObj`。
3. **`onoffColliders`、`OccupyingComponent` 与放置后层保护**：交互触发盒必须加入 `block.onoffColliders`（严禁加入 `block.blockColliders`），装配完成后调用 `OccupyingComponent.FindRenderers()`；并在机器节点的 `Start()`（检查 `block.hasBeenPlaced`）、`OnBlockPlaced()` 与 `OnBlockPlacedInterface()` 中兜底校验并重设触发盒的 `RaycastInteractable` 图层、`isTrigger` 与 `Redirect` 目标，防止放置或读档时被原版改层。
4. **标准交互 HUD 重载**：准星按键提示统一使用 `DisplayTextManager.ShowText(text, interactKey, 0, 0, true)`（次要操作用槽位 `1` + `hideOthers: false`），离焦或触发后调用 `HideDisplayTexts()`；禁止误用 `ShowText(msg, 2, false, 0)` 吐司提示槽位。若扩展原版交互建筑（如 `RadioPlayer`），不要只补丁极小的附属按钮（如磁带槽）而漏掉机身 `OnIsRayed`。

### 实现机器节点与能力接口

1. **生命周期**：跳过 Ghost 预览态后在放置完成时调用 `MachineStateRegistry.Register(this)`，在 `OnDestroy()` 调用 `MachineStateRegistry.Unregister(this)`；若有静态缓存，订阅 `RaftGameFacade.OnSessionCleanup` 清空。
2. **状态与房主权威联机**：
   - `MachineTypeId` 使用全局唯一短大写标识（如 `"HOPPER"`、`"SPLITTER"`），跨版本不可更改。
   - `WriteState` / `ApplyState` 统一使用 `StateCodec` 编解码数值（确保 `InvariantCulture`）；`ApplyState` 必须幂等且不得反向触发广播。
   - 玩家交互统一调用 `IndustrialNetworkSync.RequestMachineCommand(this, "cmd", args, out feedback)`，由房主在 `ExecuteHostCommand` 中执行；房主侧非命令触发的离散状态变化可主动调用 `IndustrialNetworkSync.BroadcastMachineState(this)`。
3. **物流端口绑定**：在放置激活后遍历 `GetComponentsInChildren<AutomationPortNode>()`，输入端口**必须**调用带范围过滤的 3 参数重载 `port.BindAndActivate(this, handler, IsItemInProcessingScope)`（默认拒绝策略：范围外物品绝不进入机器存储，直接留在传送带上；支持转基因等 `exclusiveString` 元数据的机器请使用 `Func<int, string, bool>` 重载）。推荐配合 `DelegateItemPortHandler.CreateMachineInput(...)` / `ScopedItemPortHandler` 或组合 `MachineItemBuffer`（必须显式传入 `inputFilter`，否则默认拒收全部输入）。`AutomationPortNode.TryPush` 与 `DelegateItemPortHandler.TryPush` 均会在推入前强制校验 `CanAccept`。销毁时端口自动 `Deactivate()`。
4. **电网接入（仅用电/发电建筑）**：向 `PowerGridManager` 注册对应 `PowerEndpoint`，并在 `PowerGridManager.Evaluation` / `Topology` 中纳入功率结算与电缆吸附；纯物流/无电建筑可直接跳过。

最小节点骨架（C# 5 写法，直接可套用）：

```csharp
public sealed class MyMachineNode : MonoBehaviour,
    IStatefulMachine, IWrenchInteractable, IMachineDisplayName
{
    private bool _isPlaced;
    private bool _enabled = true;

    public string MachineTypeId { get { return "MYMACH"; } }
    public string MachineDisplayName { get { return LocalizationStore.T("item.my_machine.name"); } }
    public bool IsPlaced { get { return _isPlaced; } }
    public Transform MachineTransform { get { return transform; } }
    public bool IsWrenchTargetActive { get { return _isPlaced; } }

    private void Start()
    {
        Block blk = GetComponent<Block>();
        if (!_isPlaced && blk != null && blk.hasBeenPlaced) ActivateMachine();
    }

    public void OnBlockPlaced() { ActivateMachine(); }
    public void OnBlockPlacedInterface() { ActivateMachine(); }

    private void ActivateMachine()
    {
        if (_isPlaced) return;
        _isPlaced = true;
        MachineStateRegistry.Register(this);

        AutomationPortNode[] ports = GetComponentsInChildren<AutomationPortNode>(true);
        for (int i = 0; i < ports.Length; i++)
        {
            if (ports[i].portTag == "main_in")
                ports[i].BindAndActivate(this, DelegateItemPortHandler.CreateMachineInput(IsItemInProcessingScope, CanStoreInputNow, TryPushItem), IsItemInProcessingScope);
        }
    }

    private void OnDestroy() { MachineStateRegistry.Unregister(this); }

    public void WriteState(Dictionary<string, string> data)
    {
        data["on"] = _enabled ? "1" : "0";
    }

    public void ApplyState(Dictionary<string, string> data)
    {
        string raw;
        if (data.TryGetValue("on", out raw)) _enabled = raw == "1";
        RefreshVisuals();
    }

    public bool ExecuteHostCommand(string command, Dictionary<string, string> args, out string feedback)
    {
        feedback = string.Empty;
        if (command == "toggle")
        {
            _enabled = !_enabled;
            RefreshVisuals();
            // Action-Only HUD：操作后不弹状态 Toast，由 3D 指示灯/动画/音效呈现反馈
            return true;
        }
        return false;
    }

    public bool HandleWrenchLeftClick(out string toastMessage)
    {
        return IndustrialNetworkSync.RequestMachineCommand(this, "toggle", null, out toastMessage);
    }
}
```

### 3D 模型、双 UV PBR + AO 规范、图标与本地化

- **传送带接口强制尺寸（`Utils/IndustrialItemVisuals.cs`）**：承载面 `StandardConveyorSurfaceY = 0.65 m`，内宽 `0.64 m`，外框 `0.76 m`，通行净高 `0.52 m`。
- **3D 建模与反转双 UV 规范（禁止整机合图 4 通道低清烘焙）**：
  1. **保留分材质槽导出**：模型置于 `assets/models/<snake_name>/`，导出 `<name>.obj` 时**严禁**把所有结构件合并覆盖为单一烘焙材质，必须保留各部件真实的 `usemtl`（如 `Mat_CastIron`、`Mat_WeatheredSteel`、`Mat_Hull`、`Mat_WoodTrim`、`Mat_Brass`、`Mat_HazardYellow`、`Mat_Rubber` 等），使金属、烤漆、木头、橡胶在 Unity 中各自拥有符合真实粗糙度的 `512+ px/m` 高清平铺材质与法线。
  2. **仅烘焙单张 `1024×1024` Cycles 接触 AO 图（`<name>_ao.png`）**：
     - UV 打包强制采用 `bpy.ops.uv.smart_project(angle_limit=math.radians(66.0), island_margin=0.0, scale_to_bounds=False)` → `bpy.ops.uv.average_islands_scale()` → `bpy.ops.uv.pack_islands(rotate=True, rotate_method='ANY', scale=True, merge_overlap=False, margin_method='FRACTION', margin=0.0015, shape_method='CONCAVE')`（**严禁**直接用 `smart_project(island_margin=0.008)`，否则碎岛边距会吞噬 94%–98% 贴图空间）。
     - 烘焙参数：`BAKE_RES = 1024`，`samples = 14–16`，`bake.margin = 4`，`margin_type = 'ADJACENT_FACES'`；旋转/移动部件（飞轮、明轮、活塞、转鼓等）AO 节点必须设 `only_local = True`，避免把静态机架影子静态烘焙到运动件上。
     - 贴花牌（`DecalUV`）、屏幕、按键帽、滚动皮带、流动冷却液等专属 UV0 部件**不参与 AO UV 打包**，保持原始 `[0,1]` UV0。
  3. **Unity 端按真实物理粗糙度配材质**：
     - 机加工亮金属 / 黄铜 / 不锈钢 / 滚筒：`metallic = 0.85–0.90`、`smoothness = 0.68–0.74`、`bumpScale = 0.14–0.18`（保持干净金属光泽，禁止强噪点打碎高光）。
     - 结构钢 / 铸铁：`metallic = 0.72–0.80`、`smoothness = 0.48–0.60`、`bumpScale = 0.28–0.46`。
     - 工业半光烤漆 / 警示条：`metallic = 0.10–0.18`、`smoothness = 0.48–0.54`、`bumpScale = 0.24–0.32`（军用灰白漆优先 `WeatheredCeramic`、`bumpScale = 0.16–0.18`）。
     - 木甲板 / 木框：`WeatheringStyle.WeatheredWood`、`metallic = 0.02`、`smoothness = 0.16`、`bumpScale = 0.88–0.90`。
     - 橡胶 / 仪表盘：`CreateSolidMaterial`（零金属噪点）。
     - 所有参与 AO 烘焙的结构材质统一包一层 `ProceduralAssetFactory.ApplyBakedAoOverlay(mat, aoOverlay)`，并在 `ObjMeshLoader.InstantiateParts(..., true)` 中启用双 UV 分流。
  4. **通用零件库复用**：电源接线盒、控制台、圆表、功率表、拉闸、急停、警示灯、电机、标准进出料口优先从 `assets/models/common_parts/` 经 `parts_lib.py` 引入并生成 `<name>_instruments.txt`。
- **图标离线导出**：在 `assets/textures/icons/icons.manifest.json` 新增配置（支持 `.blend`/`.obj` 3D 渲染或 `svg/<UniqueName>.svg`），运行：
  ```powershell
  .\scripts\export-icons.ps1 -Item IR_Placeable_MyMachine -Force
  ```
- **本地化（单一加载器 + 极简操作 HUD）**：
  - 在 `CustomItemRegistry.Localization.cs` 的 `RefreshLocalization()` 添加 `ApplyLocalizedItem(_myMachineItem, "my_machine")`，并在 `assets/localization/zh_CN.txt` 补充 `item.my_machine.name`、`item.my_machine.desc` 及所有 `hud.my_machine.*` 极简操作提示（仅拾取/放入类交互附带物品名与数量，不加括号，不写状态栏或操作结果 Toast）。
  - 所有面向玩家的 HUD 文案均通过 `LocalizationStore.T("key")` / `LocalizationStore.T("key", args)` 读取；**严禁**在其他模块各自加载翻译文件，也不要在代码中写死回退中文——缺失翻译文件、缺失条目或格式化失败时，`LocalizationStore` 会直接返回原始键名显示在游戏内，并按 `key` 去重写入错误日志。

### 单元测试与编译部署

1. 将不依赖 Unity 的核心算法（配方、分拣、状态机、缓冲等）拆为纯 C# 文件，加入 `scripts/test.ps1` 与 `tests/IndustrialRaft.Tests/Program.cs`，运行 `.\scripts\test.ps1`。
2. 运行 `.\scripts\build.ps1` 编译并自动同步 `IndustrialRaft.dll` 与 `Assets/` 到游戏目录（仅编译加 `-NoDeploy`，顺带导出图标加 `-ExportIcons`）。
3. 进游戏按 `F8` 打开调试面板领取新物品，并在面板中开启 `ColliderDebugOverlay` 检查实体碰撞体（绿）、交互区（青）、仪表（橙黄）与重叠盒（紫）是否贴合且无遮挡。

## 兼容层与扩展 API 速查表

### `Compat/` 兼容层

| 类 | 核心成员 | 用途说明 |
| :--- | :--- | :--- |
| `GameReflection` | 集中式静态 `FieldInfo` / `MethodInfo` + `ValidateAll()` | 收口全部原版私有反射，启动期自检；**任何新反射必须登记在此** |
| `ItemRegistryCompat` | `ValidateAndInjectItem` / `EnsureRecipeContract` / `RegisterPlacementTemplate` / `FindCleanPlaceableTemplate` / `FindWallPlaceableTemplate` | 校验 `short` 安全号段与防冲突、兜底 `NewCost` 防研究台崩溃、代理放置模板 |
| `RaftGameFacade` | `LocalPlayer` / `IsHost` / `InMenuScene` / `IsGameLoading` / `RaftLockedPivot` / `WorldToRaftLocal` / `RaftLocalToWorld` / `ShowInteractPrompt` / `HideHud` / `GetItemDisplayName` / `FormatItemAmount` / `GetSelectedHotbarItem` / `OnSessionCleanup` | 高频游戏运行时门面、拾取/放入物品名与数量格式化、唯一离局清理事件 |
| `VanillaInventoryCompat` | `CountRealItems` / `CanAccept` / `TryAddExact` / `TryRemoveExact` / `PeekFirstMatchingItem` / `RefreshStorageVisuals` | 安全读写原版 `Inventory` / `Storage_Small`，规避创造模式计数陷阱 |

### 即插即用能力接口

| 接口 / 组件 | 所在路径 | 核心成员与效果 |
| :--- | :--- | :--- |
| `IStatefulMachine` | `Systems/IStatefulMachine.cs` | `MachineTypeId`, `MachineTransform`, `IsPlaced`, `WriteState`, `ApplyState`, `ExecuteHostCommand`；配合 `MachineStateRegistry` 自动接入存档与房主权威联机同步 |
| `IWrenchInteractable` | `Machines/IWrenchInteractable.cs` | `IsWrenchTargetActive`, `HandleWrenchLeftClick(out string toastMessage)`；自动接入工业扳手左键 |
| `IMachineDisplayName` | `Machines/IMachineDisplayName.cs` | `MachineDisplayName`；自动为传送带连接提示与调试工具提供可读名称 |
| `IControllableMachine` | `Machines/IControllableMachine.cs` | `GetTelemetry()` 与拉闸/急停/切档/启停回调；配合 `IndustrialInstrumentAnimator` 驱动模块化控制面板 |
| `AutomationPortNode` + `IItemPortHandler` | `Systems/Logistics/AutomationPortNode.cs` & `AutomationPortTypes.cs` | `AttachTo(...)` + `BindAndActivate(this, handler, inputScopeFilter)`（默认拒绝范围外输入）；自动接入传送带吸附、`LogisticsManager`、`DelegateItemPortHandler.CreateMachineInput(...)` 与 `ScopedItemPortHandler` |
| `FluidTankLogic` + `VanillaFluidSupplyAdapter` | `Systems/Fluids/FluidTankLogic.cs` & `VanillaFluidSupplyAdapter.cs` | `RegisterMachineInlet(...)`、`EvaluateWaterInletConnection(...)`、`ApplyPipeConnectionVisual(...)` 与 `EnsureConnectedPipeVisual(...)`；接入原版淡水管网供水、6 向弯管联动与手动水容器灌水（详见[水管与流体供给系统架构](water-pipe-system.md)） |

### Prefab Helpers（`CustomItemRegistry.PrefabHelpers.cs`）

| 方法 | 作用 |
| :--- | :--- |
| `CreateBasePlaceableBlockPrefab(template, item, prefabName, dpsType, isRotateable, forceRotationToQuadDirection, perpendicularAxis, useFallbackFloorStability)` | 克隆模板、剥离旧视觉/旧碰撞体、配置 `Block` 通用字段，返回 `PlaceableBlockPrefabContext`（`RootObj`, `Block`, `VisualRoot`, `OverlapLayer`） |
| `AddSolidBoxCollider(parent, name, center, size)` | 在 `Block` 层添加实体物理碰撞盒 |
| `AddOverlapBox(parent, name, overlapLayer, center, size)` | 在 `Ignore Raycast` 层添加带 `AdvancedCollision` 的 trigger 放置重叠检测盒 |
| `ConfigureStabilityGizmo(rootObj, block, gizmoName, localPos, size)` | 替换默认稳定盒，指定定向支撑检测区域（如墙面/箱侧附着） |
| `CreateInteractZone<T>(parent, name, center, size, out T zoneComponent)` | 在 `RaycastInteractable` 层创建交互区并自动执行 `RaycastInteractable.InitRaycastables()` |
| `FinalizePlaceableBlockPrefab(block, solidColliders, onOffColliders)` | 写回 `blockColliders` / `onoffColliders` 并调用 `OccupyingComponent.FindRenderers()` |

## 关键避坑清单

1. **严格遵守 C# 5 语法（`<LangVersion>5</LangVersion>`）**：`scripts/build.ps1` 使用 .NET Framework 4 `csc.exe`，**禁止** `?.`、`??=`、`$""`、`nameof(...)`、`out var`、表达式体成员（`=>`）及自动属性初始化器；请使用 `string.Format`、显式判空与提前声明 `out` 变量。
2. **严禁使用 `Inventory.GetItemCount()` 做数量差值校验**：创造模式（`unlimitedResources == true`）下 Raft 会返回常量导致物流误判或无限复制；必须改用 `VanillaInventoryCompat.CountRealItems` / `TryAddExact` / `TryRemoveExact`。
3. **`RGD_Slot` 的 `short` 截断上限**：自定义 `UniqueIndex` 必须位于 `29001–29999`（严格 `< 32767`，`short.MaxValue` 为空槽哨兵），超限会导致物品进背包/箱子读档后因 `short` 溢出直接消失。
4. **研究台 `NewCost == null` 崩溃**：所有自定义 `ItemInstance_Recipe` 的 `NewCost` 严禁为 `null`（不可手工合成的材料必须设为 `CraftingCategory.Nothing` 且 `NewCost = new CostMultiple[0]`），否则会触发 `Inventory_ResearchTable.CreateMenuItems` 空引用，连带摧毁后续原版研究配方。
5. **`AdvancedCollision` 重叠盒层级与电缆共位**：重叠盒必须放在 `ctx.OverlapLayer`（`Ignore Raycast`，Layer 2）且 `isTrigger = true`，**绝不可放 `Block` 层**，否则会遮挡 `RaycastInteractable` 交互射线；地面机器若需允许 `0.04 m` 高甲板电缆从底部穿过，实体碰撞盒与重叠盒底面须抬高至 `Y >= 0.14 m`。
6. **`Placeable = true` 不自动对齐 `1.5 m` 地基网格**：基于家具模板的 `Placeable` 建筑默认自由放置；若大型建筑需要整格（`1.5 m`）或偶数宽半格（`0.75 m`）吸附，须参照 `PropulsionPatches` / `RadarCompatPatches` 拦截 `BlockCreator.SetGhostBlockPositionAndRotation`。
7. **Blender → Unity 坐标系转换**：Blender 导出 OBJ 固定使用 `forward_axis='NEGATIVE_Z', up_axis='Y'`，轴向映射为 **Blender `-Y` → Unity `+Z`（Forward）、Blender `+Z` → Unity `+Y`（Up）、Blender `+X` → Unity `-X`（Left）**（注意 `ObjMeshLoader` 会做 `x = -x` 与绕序翻转；若 Prefab 对 `VisualRoot` 额外旋转了 `180°`，定位锚点与交互区后务必进游戏按 `F8` 目视复核）。
8. **严禁对非结构动态材质启用 UV0/UV1 互换**：`ObjMeshLoader.InstantiateParts(..., true)` 已改为按材质属性自动分流（仅对挂有 `_UVSec > 0.5` 且 `_DetailAlbedoMap != null` 的结构材质切换 `UV0=世界平铺 / UV1=AO`），因此**绝不可**对冷却液水柱、控制台按键文字、MFD 屏幕、滚动皮带、警示贴花调用 `ApplyBakedAoOverlay`。
9. **玩家 HUD 极简操作原则与单一本地化加载**：
   - 玩家准星/HUD 上**只显示当前可执行的操作**（如 `开启`、`合闸`、`换向`）；**仅拾取/放入操作附带物品名与数量**（统一写作 `捡到 2 铁矿` / `捡到 铁矿` / `放入 铁矿`，不加括号）；**严禁显示建筑名称、运行状态、功耗（W）、液位/电量百分比或表盘读数**；无可执行操作时调用 `RaftGameFacade.HideHud(localPlayer)`，操作完成后也不弹出状态 Toast（通过 3D 模型、指示灯、动画与音效反馈），废弃的本地化键与死代码必须同步删除。
   - 所有面向玩家的 HUD 动作文案必须定义在 `assets/localization/zh_CN.txt` 并经 `LocalizationStore.T(...)` 查询；翻译文件由 `Utils/LocalizationStore.cs`（在 `Core/GameConfigRuntime.cs` 统一初始化）全局唯一负责加载，严禁在代码中硬编码回退中文。编辑 `zh_CN.txt` 时须严格使用 UTF-8 编码读写，禁止用 PowerShell 5.1 原始中文字符串覆写以防乱码。
10. **强制默认拒绝输入范围外物品（严禁误收进存储区）**：
   - 所有现有与未来新增的机器在绑定输入端口时，必须通过 `port.BindAndActivate(this, handler, IsItemInProcessingScope)` 明确声明可处理范围（`MachineItemBuffer` 必须显式传 `inputFilter`）。`AutomationPortNode.TryPush`、`DelegateItemPortHandler.TryPush` 与 `ScopedItemPortHandler` 均会在推入前强制校验 `CanAccept` 与范围谓词；任何不在处理范围内的物品会被直接拒收并留在传送带上（产生自然背压），绝不纳入机器内部存储。
   - 若机器支持携带 `exclusiveString`（如转基因 `IRG2|`）的物品，必须使用 `Func<int, string, bool>` 重载及 `CreateMachineInputWithMetadata`，否则默认拒收带元数据物品以防丢数据。
