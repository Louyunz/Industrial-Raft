# Industrial Raft

面向《Raft》的大型工业化 Mod 项目（基于 BepInEx + Harmony）。

## 目录结构

```text
Industrial Raft/
├── src/
│   └── IndustrialRaft/         # Mod 主源码目录
│       ├── Core/               # 插件入口、配置、日志、生命周期、常量
│       ├── Compat/             # 原版反射适配、安全号段与存档迁移兼容层
│       ├── Systems/            # 核心工业系统（电网、配方、持久化、联机同步）
│       ├── Machines/           # 具体工业机器、控制面板契约与仪表联动交互组件
│       ├── Items/              # 自定义物品、配方、蓝图注册与手持工具
│       ├── Patches/            # Harmony 补丁（按目标游戏类拆分）
│       ├── UI/                 # 机器交互界面、HUD 与 F8 碰撞体/交互体调试层
│       └── Utils/              # OBJ 加载器、烘焙 PBR 材质工厂与公共工具
├── assets/                     # 美术与资源文件
│   ├── models/                 # 3D 模型源文件（含 common_parts/ 公共零件库与 items/ 独立物料库）
│   ├── textures/               # 贴图与图标
│   ├── audio/                  # 机器音效
│   ├── localization/           # 多语言文本
│   └── bundles/                # 导出的 Unity AssetBundle
├── unity/                      # 配套 Unity 工程（用于制作 Prefab / AssetBundle）
├── docs/                       # 架构设计、数值策划与开发规范文档
│   ├── architecture/           # 技术架构、存档格式、联机协议设计
│   └── design/                 # 工业科技树、机器与配方设计文档
├── scripts/                    # 构建、部署到本地 Raft 目录及打包发布脚本
├── tests/                      # 脱离 Unity 的纯逻辑单元测试（电网、物流图等）
├── libs/                       # 本地引用的游戏/BepInEx DLL（已被 Git 忽略）
├── CHANGELOG.md                # 版本变更记录
└── README.md
```

## 文档索引

- [系统架构说明](docs/architecture/overview.md)：模块分层、自定义物品清单、电网能量结算与 Blender 嵌入式 OBJ 管线。
- [变更记录](CHANGELOG.md)：各阶段功能迭代历史。

## Git 与分支规范建议

- `main`：保持可编译、可运行的稳定主干分支
- `feat/<模块名>`：新功能开发分支（如 `feat/power-grid`、`feat/conveyor`）
- `fix/<问题描述>`：问题修复分支
- 提交信息遵循 [Conventional Commits](https://www.conventionalcommits.org/)：`feat:`、`fix:`、`refactor:`、`docs:`、`chore:`、`test:`
