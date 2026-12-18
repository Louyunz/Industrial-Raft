# Changelog

All notable changes to **Industrial Raft** will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

### Added
- 初始化 Git 仓库与基础项目目录结构。
- 添加 `.gitignore`、`.gitattributes`、`.editorconfig` 等工程规范配置。
- 搭建最小可运行的 BepInEx + Harmony 插件骨架（`com.industrialraft.core` v0.1.0）及一键编译部署脚本 `scripts/build.ps1`。
- 实现自定义物品注册表与示例内容：**工业扳手**（可合成、手持、使用）与**工业原型电机**（可合成、放置、拆除返还、燃料驱动与实时旋转/往复/指示灯动画）。
- 新增**铜质电线**（`IR_CopperWire`，树叶 + 铜锭合成）与基础电网系统：支持红/蓝双极引线 + 黑色下垂主电缆 3D 渲染、发电机/风力涡轮机直连原版用电器电池槽供电，以及电线/扳手右键拆线回收。
- 重构布线体系为**甲板电缆建筑（`IR_Placeable_PowerCable`）+ 末端电缆连接头（`IR_CableConnector`）**：电缆固定铺设在甲板网格上并支持 6 方向自动拼接与紧邻发电机自动并网；末端连接头改用包围盒顶部精准定位与防穿板安全弧线，彻底消除穿模问题。
- 优化电缆与接线头细节：整体压低电缆/接线盒高度并基于真实电池槽渲染器精准贴合电极；支持甲板垂直跨层与墙面走线（`DPS.Floor` + `DPS.Wall` 双 Prefab 动态拼接）；多段连接中仅在首尾、分支及外接连接头处显示接线盒，中间直通段自动隐藏，拐角仅显示紧凑圆角弯头。
- 新增**功率与电路过载跳闸系统（`PowerRatings` + 独立子网结算）**：按原版电池耐久速率（`10 W = 1 BatteryUse/min`）动态读取风力涡轮机、生物燃料充电器、工业原型电机与所有原版用电器的实时发/用电功率；运行时按真实负载比例消耗燃料，当总耗电超过总发电时触发过载跳闸、红橙闪烁告警并切断供电，支持对准电缆/发电机按 `E` 或工业扳手左键查看功率并合闸复位。
- 新增**工业储电模块（`IR_Placeable_BatteryBank`，ID `90005`）**：容量 `3600 Wh`、最大充/放电 `240 W / 360 W`，支持紧邻甲板电缆自动并网或末端连接头接入；发电盈余时自动蓄电、发电不足时自动放电补足缺口防跳闸，并带有随时间与荷电率微升的涓流自放电（基准 `0.15 W`）；机身配备正面 5 段式实时电量灯条与顶部状态指示灯，按 `E` 可在`自动 / 仅充电 / 仅放电`三档间切换。
- 新增**航海工业电灯（`IR_Placeable_IndustrialLamp`，ID `90006`）**与嵌入式 OBJ 网格加载管线（`ObjMeshLoader`）：使用 Blender 5.3.0 参数化建模 Raft 废土航海风鹅颈搪瓷铁笼立灯（风化拼接木底座、铸铁法兰与鹅颈管、黄铜管箍与拨动开关、海风青绿/暖白双面搪瓷灯罩、6 筋防护铁丝笼、半透明玻璃泡与发光钨丝，共 `6,568` 三角面），内嵌打包至 `IndustrialRaft.dll`；额定耗电 `15 W`，支持紧邻甲板电缆自动并网或电缆连接头精准接入红/蓝接线柱，按 `E` 或工业扳手左键开关照明（跳闸时闪烁红橙警示并支持按 `E` 合闸）。
