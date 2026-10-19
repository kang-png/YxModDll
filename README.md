# YxMod

当前 `x64` 分支用于64位运行环境及独立发布；`master` 保留现有32位渠道。
退出游戏后运行构建产物 `YxMod-x64-Setup.exe`，以后仍从 Steam 正常启动。
游戏被还原为32位且额外 Mod 文件仍在时，自动恢复后会提示重新启动。
完整删除游戏目录后需要重新运行安装器。适配基线为 v109749307 / Unity 2017.4.13f1。

64位构建入口：`./tools/x64/build.ps1`（Release，包含 Reactor、两个原生加载入口及安装器）。
验证入口：`./tools/x64/test.ps1`、`./tools/x64/test-native.ps1`、`python tools/x64/verify-release.py`。
构建默认不复制到本机游戏；仅显式传入 MSBuild 属性 `DeployToGame=true` 才部署托管 DLL。

`x64` 分支 push 或手动运行现有 `dotnet.yml` 会在测试通过后发布：

| 位置 | 64位独立路径 |
| --- | --- |
| GitHub Release | `x64-latest`（预发布） |
| OSS | `YxModDll/x64/` |
| YxModDll-Static | `main` 分支下 `x64/` |

文件名使用 `YxModDll-x64.dll`、`YxModDll-x64.manifest`、`YxModRelease-x64.zip`、`YxMod-x64-Setup.exe`。
不覆盖32位根文件、`1.0.0` Release、Gitee 镜像或 QQ 群文件。
静态仓库和 OSS 先发布提交及内容哈希固定的 DLL，最后公布 x64 清单；安装器也保留离线恢复资源。
运行时补丁固定在 `distribution/x64/runtime.zip`，`runtime.sha256` 校验其完整性。
`native/doorstop` 保存当前定制 UnityDoorstop 4.4.0 源码及许可证，原目录不参与此分支构建。
启动更新通过 `UnityMain` 前的独立进程执行，DLL 初始化期间不运行网络请求或等待子进程。

YxMod 是一个基于 C# 的 Unity 注入模组框架，适用于《人类一败涂地》。该项目旨在提供强大而灵活的功能扩展能力，包括玩家属性控制、自定义 UI、音频卸载优化、多人生效等。

YxMod is a C# modding framework for *Human: Fall Flat*. It enables custom gameplay logic, runtime UI, memory optimizations, and multiplayer-compatible enhancements via Harmony patches and UnityDoorstop injection.

---

## 🚀 功能特色 Features

- 🔧 Harmony 补丁支持（Prefix / Postfix / Transpiler）
- 🎮 玩家能力扩展（飞行、超级跳跃、抓力控制、物理参数等）
- 🖥️ 内置 IMGUI UI 控制面板
- 🧼 卸载未使用资源，减少内存占用
- 🤝 支持多人游戏联动逻辑（如扩展 `NetGame`、`NetPlayer` 等）
- 🔄 自动更新机制（基于 github release）
- 🪶 插件式架构，支持功能注册与动态启用/禁用

---

## 🧠 开发指南 Development

- 语言：C#
- 框架：.NET Framework 4.6.2
- 核心依赖：
  - `Assembly-CSharp.dll`（游戏主程序集）
  - `UnityEngine.dll`
  - `HarmonyLib`（方法注入）
- 构建类型：Class Library（DLL）

推荐使用 Visual Studio 开发，并以 UnityDoorstop 注入为载体运行。

---

## 🤝 致谢 Thanks

- [HarmonyX](https://github.com/BepInEx/HarmonyX) - 方法注入支持
- [UnityDoorstop](https://github.com/NeighTools/UnityDoorstop) - DLL 注入工具
- Human: Fall Flat 社区玩家和测试者

---

## 📜 许可 License

本项目采用 MIT License 开源协议，允许自由使用、修改与分发。

---

## 📬 联系方式 Contact

如有问题或建议，欢迎通过以下方式反馈：

- 提交 GitHub Issue
- QQ群：385272989

