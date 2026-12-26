# 3D 资产、图标与音频管线指南

本文档说明 Industrial Raft 的 Blender 到 Unity 建模与双 UV PBR 管线、公共零件库、独立物料与传送带接口标准、离线图标导出以及 FMOD 3D 空间音效管线。

> [!NOTE]
> 如需了解声学物理模型与各建筑频谱设计依据，请参阅[建筑程序化音频声学研究](../design/building-audio-acoustic-research.md)。

## 坐标变换链

Blender 导出 OBJ 固定使用 `forward_axis='-Z', up_axis='Y'`。`ObjMeshLoader` 导入时执行 `x = -x` 与三角绕序翻转并缓存 `List<ParsedPart>`。若 `VisualRoot` 未额外旋转 `180°`，则 Unity 局部坐标系与 Blender 轴向满足：

- Blender `-Y` → Unity `+Z`（Forward）
- Blender `+Z` → Unity `+Y`（Up）
- Blender `+X` → Unity `-X`（Left）

> [!IMPORTANT]
> 若某个建筑的 Prefab 对 `VisualRoot` 额外施加了 `Quaternion.Euler(0f, 180f, 0f)`，定位锚点与交互区后务必进游戏按 `F8` 开启 `ColliderDebugOverlay` 目视复核。

## 反转双 UV PBR 与接触 AO 管线

早期整机 `smart_project(island_margin=0.008)` 在数千碎岛下会损失 94%–98.6% 的贴图空间，且大型机器使用单张合图在近距离观察时容易发糊。当前全项目统一采用**反转双 UV 架构**：

- **UV0（世界平铺 PBR）**：OBJ 保留真实分材质槽（`Mat_CastIron`、`Mat_WeatheredSteel`、`Mat_WoodTrim`、`Mat_Brass`、`Mat_HazardYellow` 等）。Unity 按物理金属度、粗糙度与法线强度绑定 `512×512` 无缝平铺材质（`Trilinear` + `8x Aniso`），保持 `550–720 px/m` 近距锐度。
- **UV1（单张 `1024×1024` Cycles 接触 AO）**：Blender 打包采用 `smart_project(angle_limit=66°, island_margin=0.0)` → `average_islands_scale()` → `pack_islands(CONCAVE, FRACTION, margin=0.0015)`，单张轻量 AO 仅约 `600–850 KB`。Unity 经 `ProceduralAssetFactory.LoadBakedAoDetailTexture` 编码并通过 `ApplyBakedAoOverlay` 叠加至结构材质 UV1（`_UVSec = 1`、`_DETAIL_MULX2`）。
- **专属 UV0 自动保护**：`ObjMeshLoader.InstantiateParts(..., tileableUv0WithAtlasUv1: true)` 仅对挂载了 AO 叠加的结构材质互换 UV0/UV1，屏幕、贴花牌、按键帽、滚动皮带与流动冷却液自动保留原始 UV0。

## 公共高精度零件库与控制台生成

`assets/models/common_parts/` 维护 14 件可跨机器复用的高精度模板零件：

- **动力与物流（2 件）**：`electric_motor.blend`（24 片散热鳍片 TEFC 电机）、`conveyor_portal.blend`（零重叠标准化进出料口）。
- **载体面板（3 件）**：`panel_console_pedestal.blend`（立式斜面控制柜）、`panel_wall_box.blend`（防水仪表箱）、`panel_mount_plate.blend`（模块化底板）。
- **表计与读数（3 件）**：`meter_power_square.blend`（方形功率表）、`gauge_round_analog.blend`（圆形指针表）、`display_led_bar5.blend`（5 段进度灯条）。
- **开关与操作（4 件）**：`btn_emergency_stop.blend`（蘑菇头急停）、`switch_rotary_selector.blend`（三档旋钮）、`switch_knife_breaker.blend`（重型拉闸手柄）、`btn_push_pair.blend`（启停双键）。
- **指示与接线（2 件）**：`beacon_warning_light.blend`（护罩警示灯）、`terminal_power_block.blend`（双极防水接线盒）。

机器脚本通过 `append_common_part`、`apply_stylized_distortion` 与 `build_modular_control_console(seed=...)` 引入零件：

- 按 `seed` 对静态壳体施加轻度微收斜与噪波扰动，同时通过 `pin_plane` 锁定贴合面防止悬空或穿模。
- 精密动件（指针、拉闸杆、旋钮、按钮帽）跳过非线性形变，仅保留刚性微倾，并由 `write_instrument_manifest()` 自动导出 Unity 局部坐标系下的 `*_instruments.txt`。
- `build_modular_control_console()` 基于确定性随机布局排列顶部斜面、门板功能区、侧拉闸高度与加强底板，并自动返回避让后的警示牌位置，降低同系列机器造型重复。

## 通用独立物料与传送带接口标准

### 独立物料模型库

所有金属锭、玻璃、原矿、矿粉、湿法精矿浆与电解晶均独立建模于 `assets/models/items/`（如 `item_ingot.obj`、`item_glass.obj`、`item_ore.obj`、`item_dust.obj`、`item_slurry.obj`、`item_crystal.obj`），遵循**底面贴齐 `Y=0`、水平居中于局部原点**规范，运行时由 `Utils/IndustrialItemVisuals.cs` 单例缓存共享 `Mesh`。

### 强制接口尺寸常量

所有后续工业设备与传送带/物流节点必须对齐 `IndustrialItemVisuals` 中的以下常量：

| 常量 | 数值 | 说明 |
| :--- | :--- | :--- |
| `StandardConveyorInnerWidth` | `0.64 m` | 传送通道内宽 |
| `StandardConveyorOuterWidth` | `0.76 m` | 外框法兰宽度 |
| `StandardConveyorClearHeight` | `0.52 m` | 接口通行净高 |
| `StandardConveyorSurfaceY` | `0.65 m` | 地面级皮带或滚筒承载面基准高度 |

所有独立物料单件的水平包络尺寸必须严格小于 `0.64 m`，以保证在所有标准化接口和传送带上无穿模通行。

## 物品图标离线导出管线

所有自定义物品图标（当前 `assets/textures/icons/` 共 `66` 张 `256×256` 透明 RGBA PNG）统一由 `ProceduralAssetFactory.LoadItemIcon(uniqueName)` 加载，不再在 C# 中手绘像素图标。

- **3D 建模物品**：通过 `scripts/icons/render_3d_icons.py` 在单次 Blender 无头批次中以 Cycles 工作室三点布光与自动包围盒居中渲染导出。
- **矢量物料图标**：通过 `assets/textures/icons/svg/<UniqueName>.svg` 经无头浏览器高倍抗锯齿光栅化导出。
- **增量导出命令**：

  ```powershell
  .\scripts\export-icons.ps1
  # 支持参数：-Force、-Item <关键词>、-Only3D、-OnlySvg、-ContactSheet、-Engine cycles|eevee
  ```

## 嵌入式 FMOD 3D 空间音效管线

- **电动引擎专属管线（`ElectricEngineAudio`）**：使用采样级无缝循环 `MODE.LOOP_NORMAL` 与等功率 `cos/sin` 交叉淡化，3D 衰减范围 `3.5–32 m`。
- **通用建筑 3D 音效基础设施（`Utils/IndustrialFmodAudio.cs` + `IAudioService`）**：基于原生 `FMODUnity.RuntimeManager.CoreSystem` 提供内存懒加载缓存、`vca:/master` × `vca:/sfx` 音量联动、`PlayOneShot3D` 与 `MachineLoopAudio`（含并发声道上限 `VoiceCap`、随机起播相位、`±2.2%` 单机音高微偏与平滑淡入淡出）。
- **服务端零开销**：所有机器均通过 `RuntimeServices.Audio` 调用音效服务，`ServerOnly` 角色下注入 `NullServices`，零加载。
- **程序化音频资产**：`assets/audio/generated/` 下按批次组织 `48 kHz` Mono WAV（`batch1` 22 个、`batch2` 15 个、`batch3` 10 个、`batch4` 11 个、`power_expansion` 5 个、`waste_trade` 5 个、`biofuel_factory` 1 个、`water_loop` 1 个及根目录历史文件 19 个），由 `scripts/build.ps1` 自动同步至插件 `Assets/audio/`。
