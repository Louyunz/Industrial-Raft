# Industrial Raft

Industrial Raft（木筏重工）是面向《Raft》的工业化 Mod 项目（基于 BepInEx + Harmony，当前版本 `0.5.0`）。

## 目录结构

```text
Industrial Raft/
├── src/
│   └── IndustrialRaft/         # Mod 主源码目录（C# 5）
│       ├── Core/               # 插件入口、配置运行时、日志、运行角色、常量
│       ├── Compat/             # 原版反射适配、安全号段与存档迁移兼容层
│       ├── Client/             # 客户端装饰器、呈现器、音频/HUD/VFX 服务
│       ├── Systems/            # 核心系统（电网、流体、物流、基因、科技树、数字存储、持久化与同步）
│       ├── Machines/           # 具体工业机器、控制面板契约与仪表联动交互组件
│       ├── Items/              # 自定义物品、配方、注册表与手持工具行为
│       ├── Patches/            # Harmony 补丁（按目标游戏类拆分）
│       ├── UI/                 # F8 调试面板与碰撞体/交互体调试层
│       └── Utils/              # 资源/本地化加载器、OBJ 加载器、PBR 材质工厂与点阵渲染器
├── assets/                     # 美术、配置与本地化资源
│   ├── config/                 # 外置 JSON 数值与配方配置（8 份）
│   ├── models/                 # 3D 模型源文件（含 common_parts/ 与 items/）
│   ├── textures/               # 贴图与离线导出的物品图标（66 张）
│   ├── audio/                  # 机器音效与合成脚本
│   ├── localization/           # 本地化文本（zh_CN.txt，862 条键）与点阵字库
│   └── bundles/                # 导出的 Unity AssetBundle
├── unity/                      # 配套 Unity 工程（用于制作 Prefab 与 AssetBundle）
├── docs/                       # 架构、参考与设计文档
│   ├── architecture/           # 架构概览、子系统设计与接入指南
│   ├── reference/              # 物品与建筑参考手册
│   └── design/                 # 模型规范与声学研究文档
├── scripts/                    # 构建、部署、图标导出与测试脚本
├── tests/                      # 脱离 Unity 的纯逻辑单元测试（91 项）
├── libs/                       # 本地引用的游戏/BepInEx DLL（已被 Git 忽略）
├── CHANGELOG.md                # 版本变更记录
└── README.md
```

## 文档索引

### 架构与开发指南

- [架构概览](docs/architecture/overview.md)：运行时模型、模块分层、核心数据流与本地化架构。
- [新增建筑与机器接入指南](docs/architecture/adding-new-machines.md)：最小改动清单、Prefab 装配、能力接口与避坑要点。
- [电网调度、持久化与联机同步设计](docs/architecture/power-and-sync.md)：子网能量结算、世界快照格式与房主权威同步协议。
- [水管与流体供给系统架构](docs/architecture/water-pipe-system.md)：离散管网拓扑求解、原版 6 向弯管联动与水容器交互。
- [3D 资产、图标与音频管线指南](docs/architecture/asset-pipeline.md)：Blender 反转双 UV PBR/AO、公共零件库、传送带接口标准与 FMOD 音频管线。

### 参考与设计规范

- [自定义物品与建筑参考](docs/reference/items-catalog.md)：全部 67 项自定义物品与建筑（`29001–29068`）清单。
- [超级计算机 3D 模型对接规范](docs/design/supercomputer-model-spec.md)：尺寸包络、命名部件、交互热区与材质槽契约。
- [建筑程序化音频声学研究](docs/design/building-audio-acoustic-research.md)：各建筑发声物理模型、频谱参数与合成规范。
- [变更记录](CHANGELOG.md)：各阶段功能迭代历史。
- [本地引用库说明](libs/README.md)：本地编译依赖 DLL 放置说明。

## Git 与分支规范

- `main`：保持可编译、可运行的稳定主干分支。
- `feat/<模块名>`：新功能开发分支（例如 `feat/power-grid`、`feat/conveyor`）。
- `fix/<问题描述>`：问题修复分支。
- 提交信息遵循 [Conventional Commits](https://www.conventionalcommits.org/)：`feat:`、`fix:`、`refactor:`、`docs:`、`chore:`、`test:`。
