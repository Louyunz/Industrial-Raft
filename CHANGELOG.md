# Changelog

All notable changes to **Industrial Raft** will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

### Added
- 初始化 Git 仓库与基础项目目录结构。
- 添加 `.gitignore`、`.gitattributes`、`.editorconfig` 等工程规范配置。
- 搭建最小可运行的 BepInEx + Harmony 插件骨架（`com.industrialraft.core` v0.1.0）及一键编译部署脚本 `scripts/build.ps1`。
- 实现自定义物品注册表与示例内容：**工业扳手**（可合成、手持、使用）与**工业原型电机**（可合成、放置、拆除返还、带实时旋转/往复/指示灯动画与交互控制）。
