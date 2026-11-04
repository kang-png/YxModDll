# 宠物 JSON 清单

运行时读取完整清单，不需要为新宠物、皮肤或商品重新编译 DLL。首版数据来自好人 Gitee `haoren-1/testdify` 的 `cad7041ee6765b9fe50081b42be73238c83cd3e9`；已核对七宠的成长、皮肤和商城表与此前版本一致。

## 使用与加载顺序

完整可用文件为 `YxModDll/Mod/Pets/Assets/catalog.json`。本地试用时，将它复制为游戏目录下 `.yxmod-x64/pets/manifest.local.json`，修改后在宠物管理右上角“设置”中点击“刷新宠物资源”。

没有本地覆盖文件时，启动和手动刷新读取作者现有资源仓库的 `pets/manifest.json`，再按其中的目录补下载 PNG。加载顺序：本地覆盖 → 已校验远端缓存 `manifest.cache.json` → DLL 内置清单。远端尚无此文件时正常使用缓存或内置数据；不会把 Gitee 的空目录响应当成有效清单。

本地文件是完整清单，不是增量补丁；存在时优先于远端。共享清单已发布到 [hr-test/emojis 的 pets/manifest.json](https://gitee.com/hr-test/emojis/blob/master/pets/manifest.json)。好人源码也已接入相同 schema；今后新增宠物只需维护完整 JSON 和对应素材。

清单校验通过后整体应用；下载不覆盖已有 PNG。正在拖动、孵化或云恢复时延后切换，避免打断操作。缺少幼崽或成熟素材时不允许购买或切换该宠物，不扣徽记。失败原因显示在设置页和个人提示中。

## 顶层字段

| 字段 | 含义 |
| --- | --- |
| `schemaVersion` | 当前固定为 `1`。 |
| `sourceCommit` | 来源记录，不参与游戏逻辑。 |
| `defaults` | 完整默认配置，见下表。 |
| `rules` | 默认宠物、初始所有权、成长解锁、事件徽记收益及零食效果。 |
| `pets` | 全部宠物定义数组，顺序也是列表顺序。 |
| `shop` | 全部商品数组，购买仍使用原钱包、所有权及落盘逻辑。 |

每只宠物必须有 `petId`、`displayName`、`spriteDir`。`petId` 使用小写字母、数字、`_`、`-`，不能以下划线开头，UTF-8 不超过 32 字节；它同时是存档和联机标识，发布后不要改名。显示名称的 UTF-8 长度不超过 64 字节，表情名称不超过 32 字节，与既有联机协议一致。`spriteDir`、`eggDir` 是相对路径，必须位于 `pets/` 内。

其余配置组缺省时继承 `defaults` 的整个组；提供某一组时要填完整该组，不进行字段级混合：

| 配置组 | 字段 |
| --- | --- |
| `growth` | `hatchTarget`、`babyTarget`、`eggSmallCrack`、`eggBigCrack`、`bondThresholds`。亲密度阈值从 0 严格递增。 |
| `events` | `cfg` 数组固定顺序：Tap、Shake、Throw、OverSpeed、Checkpoint、Respawn、PlayerJoin、Idle；每项含 `weight`、`cooldown`、`emote`、`mood`、`maxShare`。 |
| `expression` | `babyEmotes`、`matureEmotes`，依次对应帧 8 起的专属表情。 |
| `behavior` | `moveMode` 为 Ground/Float；另含 `avoidCenter`、`wanderWeight`、`casualWeight`、`idleIntervalMin`、`idleIntervalMax`、`wanderSpeed`、`casualActions`。 |
| `dialogue` | `cooldown`、`showDuration`、`lines`；每条台词含 `trigger`、`text`、`minBond`、可空的 `emote`。trigger 沿用内置清单中的引擎事件名称。专属池继续与通用池组合。 |
| `mood` | `happyEnter`、`happyExit`、`lowEnter`、`lowExit`、`positiveSensitivity`、`negativeSensitivity`、`happyEmote`、`lowEmote`。 |
| `skins` | 每项含 `name`、`action`、`emoteStage`、`unlockBond`。首项必须为 mature 原皮；`emoteStage` 为 1 幼崽表或 2 成熟表。 |
| `eggDir` | 共用蛋图目录，首版为 `pets/_shared`。 |

`rules` 含 `defaultPetId`、`initialOwnedPets`、`skinSwapLevel`、`petSyncLevel`、`emoteTalkLevel`、`moodEmoteLevel`、`comboEmoteLevel`、`lonelinessFloor`、`snackMood`、`bondSnackProgress`；`rewards` 每项为 `kind`、`coins`、`cooldown`。`initialOwnedPets` 是新档初始授予列表；给已有玩家增加免费宠物可上架价格为 0 的商品。

`shop` 每项含 `id`、`name`、`price`、`type`，永久商品另有 `targetId`，皮肤商品另有 `skinAction`。类型为 Pet、Skin、Snack、BondSnackL、Incubator。基础消耗品 ID `snack`、`bond_l`、`incubator` 必须保留。每种非初始宠物必须有对应 Pet 商品。无商城商品的皮肤仍按原规则免费或按亲密度解锁。

## 新增第八只宠物

在完整清单的 `pets` 数组末尾追加：

```json
{
  "petId": "fox",
  "displayName": "小狐狸",
  "spriteDir": "pets/fox"
}
```

它继承默认成长、事件、行为、表情、台词、心情及原皮。在 `shop` 追加一个商品，价格由维护者决定，下面的 3000 仅为示例：

```json
{
  "id": "pet_fox",
  "name": "小狐狸",
  "price": 3000,
  "type": "Pet",
  "targetId": "fox",
  "skinAction": null
}
```

把 `baby_8.png`、`mature_8.png` 放到对应素材目录（本地或作者仓库），刷新即可。条图文件名为 `动作名_帧数.png`，帧数 1～60，横向等宽排列，图片宽度必须整除帧数。帧 0/1 为睁眼和闭眼，2～7 为通用六表情，8 起为专属表情。外观 action 的 UTF-8 长度不超过现有协议的 32 字节。

新增皮肤时，在该宠物的完整 `skins` 组追加定义，并放入 `action_帧数.png`；收费皮肤同时追加 Skin 商品。JSON 只描述现有引擎能力，不加载脚本或执行远端代码。

## 存档与联机

宠物成长和钱包仍使用原加密存档；清单更新不迁移、不重置已有进度。所有权中暂未出现在清单里的合法 ID 保留，避免临时下架导致丢失。保留好人新版钱包的 `gamestats` 字段，不引入娱乐馆玩法。

状态/表情仍使用已有 `0x02`/`0x01`，身份为 `skinUserId`。外观变化先发送关闭状态，避免旧端不认识新宠时残留旧形象。新宠需要对端有相同定义和素材；联机消息不会触发资源或清单下载，旧好人端仍只识别它内置的宠物。
