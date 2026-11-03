# 宠物

来源：经用户授权移植 `Haoren-x/testdify`；养成、素材和界面内容基于 `ef55f41`，本次已 fetch 最新 `9e7517c` 并对齐其 P2P 状态、表情和 skinUserId 协议，包含库洛米和猫猫。养成、交互、动画、商城、宠物资料、云存档及面板内容主要复用上游代码；相关源码文件保留来源标记。没有改写参考仓库已有的未提交修改。

## 使用

- 菜单中的“宠物”按钮，或默认 `Ctrl+P`。可在原有改键界面修改；原来的 `X` 悬浮快捷键保留。
- 首页互动、蛋→幼崽→成熟、亲密度、心情、宠物切换、改名、皮肤、徽记商城、零食、手感调整和全屏散养。
- 沿用上游养成解锁规则：成熟且亲密度达到 Lv.6 后，在设置页把显示模式切到“联机”即可显示脚边 2D 宠物；单机也可本地显示。
- 七种宠物：纸杯蛋糕、水母、奥比岛小熊、抹茶团、卡皮巴拉、库洛米、猫猫。40 张 PNG 通过现有 `YxModAssets-x64.dll` 分发；启动后按作者仓库目录补齐缺失素材，不覆盖本地已有 PNG。
- 界面使用 YxMod 的 `UI.BeginGuiScale`、圆角皮肤、`UI.ButtonAt`、`UI.LabelAt` 和菜单文字配色；操作提示使用 `Chat.TiShi(local, ...)` 的个人提示设置。
- 素材：游戏目录 `.yxmod-x64/pets/`。本地成长、钱包、所有权存档：`.yxmod-x64/pets/saves/<skinUserId>/`。账号仅从 `NetGame.instance.local.players[0].skinUserId` 取得，复用命令的 `Chat.NormalizeSteamId`；身份未就绪时等待，退出保存使用已绑定身份。宠物模块不调用 `SteamUser.GetSteamID`，当前宠物选择复用原有分账号偏好存储并显式传入该账号。
- 设置页提供“云备份”“云恢复”，使用已授权的作者 Gitee 服务和 `configs/<skinUserId>_pet.txt`。沿用作者备份格式，包含徽记、宠物成长、皮肤所有权、消耗品和手感；恢复覆盖这些本地数据并保留 `.bak`。上传保留云端原有的作者系统配置段，恢复只映射宠物文件。成功、失败和进度文案通过原有 UI / 个人提示系统显示。

## 脚边 2D 同步

宠物网络功能尚未发布过旧版，已删除 `PetNetwork / PetNetScope / PetNetState` 和原生 Delta/ACK 路径。现统一使用好人已有的 Steam P2P 通道 2：0x02 同步 petId、外观 action、名字和开关（action=off），0x01 同步表情及持续时间，归属使用发送者的 skinUserId。

开关、外观、宠物和名字变化可靠发送一次；新握手完成时补发当前状态。眨眼、表情到期、脚边位置和朝向由本地渲染，不发送连续动作帧或人物位置。未知宠物或外观不会成为资源路径，名字过滤标签和控制字符。没有宠物聊天包，也没有原生网络组件兼容分支。

好人端保留原宠物处理器，只在新握手声明已有 Pets 能力并补发一次状态。协议细节见 [mod-channel.md](mod-channel.md)。

## 验证

```powershell
./tools/x64/test-pets.ps1
./tools/x64/test-pets.ps1 -Protected
./tools/x64/test-hotkeys.ps1
```

前两项在隔离的真实 Unity 2017.4 / Mono 运行时中执行，验证实际 HumanMod 状态/表情包、skinUserId 归属、关闭与无效输入、移除原生网络组件、40 张素材、本地养成与交易、脚边贴图及四页面板。协议双实例检查另外覆盖新握手、M 双向请求、成员缓存和新加入补发。云存档和资源协程通过真实 UnityWebRequest 访问本机 HTTP 测试服务，覆盖 POST、PUT、恢复重载、坏包、作者配置保留和缺失素材下载。测试不代表双 Steam 账号实房联机；临时运行目录与存档在测试后删除，报告保留在 artifacts/pets/ 和 artifacts/pets-release/。

退出保存检查会主动阻断 Steam API，并在本地玩家销毁后继续保存，验证整个宠物路径只使用绑定的 `skinUserId`。归属键使用不可变引用类型，避免 Reactor / 旧 Mono 的值类型传递异常影响公告板清理。部署及启动记录在 `artifacts/pets-release/deployment.json`、`startup.json`。

此前 ef55f41 版本的验证和部署记录：未保护版及 Reactor 保护版各 65 项、快捷键 213 项、x64 打包校验通过；当时部署的保护 DLL 和素材 DLL 的 SHA-256 与构建产物一致。Steam 实际启动成功注入并更新 skinUserId 账号存档，40 张素材齐全，退出未崩溃。真实作者服务仅进行了只读访问，没有在测试中自动上传或覆盖用户的云存档；双 Steam 账号实房联机未验证。

通道版使用当前共同协议完成握手后，直接按好人已有的状态与表情格式收发宠物；不保留未发布的旧宠物网络路径。当前验证结果和 DLL 输入哈希见 `artifacts/mod-channel/verification.json`，源码直接在双方仓库维护。测试包括真实 Unity/Mono 中加载好人 DLL 接收相同的 Yx 宠物状态和表情包。本次没有替换游戏安装目录，也没有提交或推送。

`tools/pets/fetch-assets.py` 可重新取得与本版本目录一致的公开素材，生成无需解压库的 `pets.pack` 和逐文件 SHA-256 清单。
