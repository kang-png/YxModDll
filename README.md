# YxMod

当前 `x64` 分支用于64位运行环境及独立发布。
退出游戏后运行构建产物 `YxMod-x64-Setup.exe`，以后仍从 Steam 正常启动。
启动时会检查并自动修复运行环境，完成后按提示重新启动。
完整删除游戏目录后需要重新运行安装器。运行时为 Unity 2017.4.13f1；安装和修复不绑定游戏版本号或 Assembly-CSharp.dll 哈希。

下载与图文安装教程：[yxmod.cc](https://yxmod.cc/#downloads)。EXE 安装器与 ZIP 解压包分别提供。
官网页面、历史版本列表和 Pages 部署统一在 [YxModDll-Static](https://github.com/kang-png/YxModDll-Static) 的 `docs/` 维护。

64位构建入口：`./tools/x64/build.ps1`（Release，包含 Reactor、两个原生加载入口及安装器）。
日常构建执行 `python tools/x64/verify-release.py` 校验产物。功能改动按本次需要做一次性验证，临时测试代码和脚本用后清理，不随每个功能长期累积。
VS 和命令行构建 Release 时，Reactor 保护完成后默认复制托管 DLL 到本机游戏目录，并在生成输出中提示。游戏运行中也直接替换。

`x64` 分支 push 只构建、校验并保存 Actions 产物，不更新线上下载、更新清单或 QQ 群文件。
积累修改后，显式在 `x64` 分支手动运行 `dotnet.yml`（`workflow_dispatch`），才会在构建和产物校验通过后统一发布：

| 位置 | 64位独立路径 |
| --- | --- |
| GitHub Release | `x64-latest`（预发布） |
| OSS | `YxModDll/x64/` |
| YxModDll-Static | `main` 分支下 `x64/` |

文件名使用 `YxModDll-x64.dll`、`YxModDll-x64.manifest`、`YxModRelease-x64.zip`、`YxMod-x64-Setup.exe`。
发布使用独立路径，不覆盖其他渠道。
发布成功后会独立同步 QQ 群 `385272989` 的 `YxMod-x64-Setup.exe` 与 `YxModRelease-x64.zip`，只清理同名旧 x64 文件。
机器人直接从已经发布的 OSS 下载两种安装包，不再通过 GitHub Runner 对大包分片中转；同步包含在发布串行队列内，避免跨版本取包。
上传先确认新文件成功，再清理旧文件；两种文件均完成后才发发布成功通知。QQ 故障会使同步任务明确失败，已经完成的网页下载发布仍保留。
源码 `master` / `x64` 的提交提醒标注对应位数，包含文档与 workflow 修改；提交提醒与发布成功通知分别发送。
Static 的自动镜像提交不再另发重复通知，Pages 仅在 `main` 部署并检查资源、x64 EXE/ZIP 及独立下载入口。
静态仓库和 OSS 先发布提交及内容哈希固定的 DLL、EXE，最后公布 x64 清单；安装器也保留离线恢复资源。
运行时补丁固定在 `distribution/x64/runtime.zip`，`runtime.sha256` 校验其完整性。
`Human.exe` 和安装器均使用 Steam 原版人类图标（`distribution/x64/Human.ico`，Steam App 477160 的 clienticon）。
发布校验检查图标各分辨率资源，防止再次打入通用 Unity 图标；图标与运行包变动会触发配套组件升级。
本机窗口验证可运行 `tools/x64/check-window-icon.ps1 -GameDirectory <游戏目录>`，读取实际窗口大小图标并与原版逐像素比较。
`native/doorstop` 保存当前定制 UnityDoorstop 4.4.0 源码及许可证，原目录不参与此分支构建。
启动更新通过 `UnityMain` 前的独立进程执行，DLL 初始化期间不运行网络请求或等待子进程。
64位启动顺序为 `YXWIN64.dll` → EXE 更新器 → Unity。EXE 无法启动或异常退出时，加载器内的原生备用更新接管；更新失败仍使用现有文件进入游戏。
两个更新器串行执行并共用目录互斥；EXE 成功或玩家跳过时不执行备用更新，新加载器接管后游戏内反向升级通道不再重复运行。
备用更新保留进度窗口、跳过、大小/SHA-256 校验、六小时缓存和文件回滚，支持 Mod、emoji 及普通启动文件；引擎/加载器组件不匹配时保留旧版并提示退出后手动安装完整包。
游戏目录存在 `skip_update.flag` 时，x64 同样跳过联网更新；删除标记后恢复。
运行环境自动恢复、缺少托管 DLL 时的本地资源恢复仍然可用。
更新清单的 `components` 独立标识配套组件。只改 Mod 时只下载 DLL；配套组件变化时下载固定版本和哈希的 EXE，
由加载器结束本次游戏启动，再调用 `--upgrade`，等待原进程退出后安装并更新游戏目录内的旧更新器。
配套组件标识覆盖运行环境包、原生加载器源码及构建参数、更新器源码，不包含 Mod DLL、提交号或构建时间。
发布 firstpass 等运行时 DLL 更新时，需要将它放入 `distribution/x64/runtime.zip`、更新包内文件清单及 `runtime.sha256`；
打包脚本会自动生成新的组件标识和 EXE 校验信息，不需要手动维护一个版本数字。
首次接入需要运行一次新版安装器；旧更新器不会自行获得这套新逻辑。

x64 已移除旧版的贴图缩小、强制 RGB24、跳过压缩、大房间仅用旧皮肤缓存、换图后30秒禁止加入，以及背景音乐和地图视频剔除功能。
旧版对应设置在 x64 中不再读取。皮肤、贴图格式与压缩按游戏原始逻辑处理；普通原始皮肤缓存及个人皮肤修复保留。
地图中未接入游戏混音器的音源会自动补接，包括未激活和后续生成的音源；保留同名分类，未知分类按特效音量控制。
使用 Direct 输出的视频声音跟随主音量，保留地图自身的音量变化；这类视频没有可靠的音乐/特效分类，仅受主音量控制。
换图回大厅后不再强制等待10秒，随机换图也不再按500MB上限筛选。地图结束自动换图的30秒倒计时及房主手动禁止加入仍保留。
旧版媒体剔除曾直接改写创意工坊地图的 `data`；停用功能不会还原已修改的文件。遇到这类地图音视频缺失时，需要重新下载对应地图，旧备份不会被自动覆盖到新版地图上。

YxMod 是一个基于 C# 的 Unity 注入模组框架，适用于《人类一败涂地》。该项目旨在提供强大而灵活的功能扩展能力，包括玩家属性控制、自定义 UI、多人生效等。

YxMod is a C# modding framework for *Human: Fall Flat*. It enables custom gameplay logic, runtime UI, and multiplayer-compatible enhancements via Harmony patches and UnityDoorstop injection.

---

## 🚀 功能特色 Features

- 🔧 Harmony 补丁支持（Prefix / Postfix / Transpiler）
- 🎮 玩家能力扩展（飞行、超级跳跃、抓力控制、物理参数等）
- 🖥️ 内置 IMGUI UI 控制面板
- 🎨 x64 保留游戏原始贴图与地图音视频加载逻辑
- 🤝 支持多人游戏联动逻辑（如扩展 `NetGame`、`NetPlayer` 等）
- 🔄 自动更新机制（基于 github release）
- 🪶 插件式架构，支持功能注册与动态启用/禁用

### 快捷键与界面（x64）

- 在“设置 → 快捷键设置 → 键盘布局 / 游戏内改键”查看完整键盘和鼠标绑定。点击键帽可筛选对应功能。
- 选择功能后，点击现有绑定更换，或添加备用键；支持单键、两键组合及鼠标侧键。录入后确认保存，立即生效并保留到下次启动；Esc 可取消。
- 可单独删除备用键、清除某项绑定或恢复本项默认。“按键＋玩家编号”的功能会保留编号操作规则。
- “YxMod设置 → 显示按键信息”以无窗口的半透明圆角键帽显示 WASD、Shift、空格和鼠标左右键，按下时分色发光并轻微下沉，松开后平滑淡出。显示鼠标时拖动任意键帽可调整位置并自动保存。
- Mod 窗口、按钮、输入框、列表和弹窗使用缓存的圆角样式；快捷键列表使用菜单字号并自动换行。
- “YxMod设置 → 地图与区域显示 → 区域颜色设置”可分别修改触发器、空气墙、存档点等区域颜色和填充不透明度，立即生效并保存，也可恢复默认。默认沿用旧版分类配色，填充不受地图光照和雾影响。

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


## 地图表与玩法分区

换图菜单提供普通地图 100–300M、300–500M、100–500M、500M+，以及连跳、解谜、躲猫猫、感染、恐怖、听歌识曲。
每次随机临时订阅 10 张并加入换图列表；玩法表不限大小，普通大小分区排除已分类玩法。按钮随列宽自动换行。
地图表在 `YxModDll-Static` 默认分支 `main` 维护，由 `workshop-maps.yml` 每天北京时间 04:23 完整更新。
分类关键词与生成脚本见该仓库 `tools/workshop/`，不需要重新发布 DLL 即可更新地图数据。
