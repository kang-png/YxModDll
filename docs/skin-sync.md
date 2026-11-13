# 换肤与房主转发

实现：`SkinModule.cs` 提供皮肤列表，`SkinSync.cs` 负责方式选择、皮肤应答和房主转发。

- 本地/房主直接应用皮肤；房主向就绪客机广播，更新 `skinCRC`，让后来加入的玩家正确检查缓存。
- 新版 YxMod 房主在原握手后发送 `[YxMod][skincaps]`，正文 `1`。收到能力声明的客机直接用原版 `SendSkin` 提交，保持角色、分屏编号和其他分身。
- 新版通道握手识别房主并按房间和玩家缓存。YxMod 按 SkinRelay 能力位判断；已完成握手且内置原版 SendSkin 转发的兼容房主，即使未声明 SkinRelay 也使用轻量换肤。换肤只使用已记录的握手结果，不发送旧聊天协议探测，也不额外等待探测。新端 Yx 功能协议走通道 2，原版 SendSkin 数据格式继续保留。
- 尚未确认转发能力时，立即使用兼容流程：移除当前角色，收到移除回包后按原 `localCoopIndex` 新增；不移除其他分身。移除、新增各等待最多 10 秒，超时明确提示，不自动重复创建角色。移除开始后收到的握手结果只用于后续换肤，不中途切换当前流程。

选中皮肤按本地分屏编号保留到退房，不依赖临时 `skinPaths`。三个实际读取调用点（`AddLocalPlayer(uint)`、`SpawnPlayer`、`OnRequestSkinClient`）通过 Harmony transpiler 读取该选择，保证新增请求 CRC、异步生成和完整皮肤应答一致，同时规避 Mono 内联 getter 的问题。退房 `DestroyEverything` 清空选择、握手和未完成请求，换图保留。

YxMod 房主只接收真实发送连接所拥有角色的皮肤，匹配 `skinUserId + localCoopIndex`。新皮肤应用并广播给其他就绪客机；CRC 相同的入房补发只服务 `skinQueue` 请求者，已应用时不重复重建模型。广播只编码一次完整消息，并去重请求者。原版 `RequestSkin` 继续提供当前皮肤给后来加入的玩家；接收端不要求安装 Mod。

自己换肤可在上述房间使用；新增分身仍沿用原客机权限规则。

验证：`tools/x64/test-skin-sync.ps1` 使用项目自带的真实 HarmonyX 对可控网络替身安装生产补丁，覆盖延迟回包、协议识别、原版兼容流程、分屏保留、CRC 更新、补发去重、实际调用点替换和退房清理。`test-humanmod-chat.ps1` 验证协议消息不会进入普通聊天。替身测试和 Release 构建不等于真实多账号联机验证。
