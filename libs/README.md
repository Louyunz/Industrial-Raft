# 本地引用库说明

`libs/` 目录用于存放本地编译所需的第三方与游戏程序集（例如 `Assembly-CSharp.dll`、`UnityEngine.*.dll`、`BepInEx.dll` 与 `0Harmony.dll`）。

> [!NOTE]
> 为避免版权问题与仓库膨胀，`.gitignore` 已忽略本目录下除本说明文件外的所有文件。构建脚本 `scripts/build.ps1` 亦可直接引用本地 Steam 目录下的 `Raft_Data/Managed` 与 `BepInEx/core`。
