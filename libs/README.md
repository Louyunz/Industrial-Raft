# Local Reference Libraries (`libs/`)

此目录用于存放本地编译所需的第三方与游戏程序集（如 `Assembly-CSharp.dll`、`UnityEngine.*.dll`、`BepInEx.dll`、`0Harmony.dll` 等）。

为避免版权问题与仓库膨胀，`.gitignore` 已自动忽略本目录下除本说明文件外的所有文件。构建脚本也可直接引用本地 Steam 的 `Raft_Data/Managed` 与 `BepInEx/core` 目录。
