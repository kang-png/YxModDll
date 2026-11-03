// Adapted with permission from Haoren-x/testdify ef55f41, HumanMod/PetShop.cs.
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace YxModDll.Mod.Pets
{
    /// <summary>商城商品类型（2026-10-29 商城第一版：宠物解锁/皮肤解锁/心情零食；
    /// 2026-10-31 消耗品定稿：亲密度零食（喂亲密度）、孵化器具（孵化时消耗）——
    /// 小食档已砍（用户定稿：语义重复没人买）</summary>
    public enum ShopItemType { Pet = 0, Skin = 1, Snack = 2, BondSnackL = 4, Incubator = 5 }

    /// <summary>商品条目（ShopCatalog 声明式注册——加商品=加一行）</summary>
    public struct ShopItem
    {
        public string id;           // 商品 ID（目录内唯一）
        public string name;        // 显示名
        public int price;          // 冒险徽记价（按目标游玩时间反推：零食10≈几分钟/皮肤60≈20分钟/宠物300≈1~2小时）
        public ShopItemType type;
        public string targetId;     // Pet→petId / Skin→petId / Snack→null
        public string skinAction;  // Skin→皮肤动作名 / 其他 null
    }

    /// <summary>
    /// 商品目录（GPT 定稿：商品配置与宠物/皮肤定义分离）——皮肤是否存在由 PetSkinDef 决定，
    /// 卖多少钱/是否拥有由这里+玩家档案决定；免费皮肤（原皮/首宠）不进目录。
    /// 三条件分布：购买=注册+余额（这里）；装备=拥有+素材（EquipSkin 侧已有素材检查）
    /// </summary>
    public static class ShopCatalog
    {
        /// <summary>全部商品（2026-10-29 用户数值定稿定价——按六事件新产出速率校准：
        /// 正常玩≈40~80 徽记/分钟：零食 50≈1 分钟 / 草莓 600≈10~15 分钟 / 宠物 3000≈40~70 分钟；
        /// 2026-10-30 水母上线同 3000 档；万圣节/海盗 700 略高于蛋糕皮肤（素材带场景道具），
        /// 阳光沙滩 400 便宜档——用户定稿 700/700/400；点点蛋糕 2026-10-31 下架（测试宠物）</summary>
        public static readonly ShopItem[] All =
        {
            new ShopItem { id = "skin_cup_teacup", name = "纸杯蛋糕·茶杯", price = 600, type = ShopItemType.Skin, targetId = "cupcake", skinAction = "mature_茶杯" },
            new ShopItem { id = "skin_cup_straw", name = "纸杯蛋糕·草莓", price = 600, type = ShopItemType.Skin, targetId = "cupcake", skinAction = "mature_草莓" },
            new ShopItem { id = "pet_jellyfish", name = "水母", price = 3000, type = ShopItemType.Pet, targetId = "jellyfish" },
            new ShopItem { id = "skin_jf_halloween", name = "水母·万圣节", price = 700, type = ShopItemType.Skin, targetId = "jellyfish", skinAction = "mature_万圣节" },
            new ShopItem { id = "skin_jf_pirate", name = "水母·海盗", price = 700, type = ShopItemType.Skin, targetId = "jellyfish", skinAction = "mature_海盗" },
            new ShopItem { id = "skin_jf_beach", name = "水母·阳光沙滩", price = 400, type = ShopItemType.Skin, targetId = "jellyfish", skinAction = "mature_阳光沙滩" },
            new ShopItem { id = "pet_bear", name = "奥比岛小熊", price = 1314, type = ShopItemType.Pet, targetId = "bear" },
            new ShopItem { id = "skin_bear_red", name = "小熊·红色小熊", price = 274, type = ShopItemType.Skin, targetId = "bear", skinAction = "mature_红色" },
            new ShopItem { id = "skin_bear_yellow", name = "小熊·黄色小熊", price = 274, type = ShopItemType.Skin, targetId = "bear", skinAction = "mature_黄色" },
            new ShopItem { id = "skin_bear_brown", name = "小熊·棕色小熊", price = 274, type = ShopItemType.Skin, targetId = "bear", skinAction = "mature_棕色" },
            new ShopItem { id = "pet_matcha", name = "抹茶团", price = 2000, type = ShopItemType.Pet, targetId = "matcha" },
            new ShopItem { id = "skin_matcha_bee", name = "抹茶团·小蜜蜂", price = 600, type = ShopItemType.Skin, targetId = "matcha", skinAction = "mature_小蜜蜂" },
            new ShopItem { id = "skin_matcha_red", name = "抹茶团·小红帽", price = 400, type = ShopItemType.Skin, targetId = "matcha", skinAction = "mature_小红帽" },
            new ShopItem { id = "skin_matcha_mage", name = "抹茶团·魔法师", price = 600, type = ShopItemType.Skin, targetId = "matcha", skinAction = "mature_魔法师" },
            new ShopItem { id = "pet_capybara", name = "卡皮巴拉", price = 4000, type = ShopItemType.Pet, targetId = "capybara" },
            new ShopItem { id = "skin_cap_knight", name = "卡皮巴拉·小骑士团", price = 300, type = ShopItemType.Skin, targetId = "capybara", skinAction = "mature_小骑士团" },
            new ShopItem { id = "skin_cap_pajama", name = "卡皮巴拉·睡衣", price = 600, type = ShopItemType.Skin, targetId = "capybara", skinAction = "mature_睡衣" },
            new ShopItem { id = "skin_cap_fortune", name = "卡皮巴拉·财神爷", price = 999, type = ShopItemType.Skin, targetId = "capybara", skinAction = "mature_财神爷" },
            // 库洛米（2026-11-02 用户定稿定价：奢华档 IP 宠——本体 60000/皮肤 18888~38888）
            new ShopItem { id = "pet_kuromi", name = "库洛米", price = 60000, type = ShopItemType.Pet, targetId = "kuromi" },
            new ShopItem { id = "skin_ku_chanel", name = "库洛米·小香风", price = 18888, type = ShopItemType.Skin, targetId = "kuromi", skinAction = "mature_小香风" },
            new ShopItem { id = "skin_ku_goth", name = "库洛米·甜酷哥特", price = 18888, type = ShopItemType.Skin, targetId = "kuromi", skinAction = "mature_甜酷哥特" },
            new ShopItem { id = "skin_ku_winter", name = "库洛米·冬日恋歌", price = 18888, type = ShopItemType.Skin, targetId = "kuromi", skinAction = "mature_冬日恋歌" },
            new ShopItem { id = "skin_ku_lolita", name = "库洛米·洛丽塔", price = 23888, type = ShopItemType.Skin, targetId = "kuromi", skinAction = "mature_洛丽塔" },
            new ShopItem { id = "skin_ku_festival", name = "库洛米·节日庆典", price = 38888, type = ShopItemType.Skin, targetId = "kuromi", skinAction = "mature_节日庆典" },
            // 猫猫（2026-11-02 用户定稿：2026 定价、无皮肤、秒过幼崽期）
            new ShopItem { id = "pet_cat", name = "猫猫", price = 2026, type = ShopItemType.Pet, targetId = "cat" },
            new ShopItem { id = "snack", name = "心情零食", price = 20, type = ShopItemType.Snack },   // 2026-10-31 用户定价 20 徽记=+20 心情 1:1
            new ShopItem { id = "bond_l", name = "亲密度零食", price = 200, type = ShopItemType.BondSnackL },
            new ShopItem { id = "incubator", name = "孵化器具", price = 300, type = ShopItemType.Incubator },
        };

        /// <summary>按 ID 查商品（未找到 id=null）</summary>
        public static ShopItem Find(string id)
        {
            for (int i = 0; i < All.Length; i++)
            {
                if (All[i].id == id) return All[i];
            }
            return new ShopItem();
        }

        /// <summary>按目标宠物查解锁商品（宠物列表未拥有行点击购买用；id=null 未上架）</summary>
        public static ShopItem FindByPet(string petId)
        {
            for (int i = 0; i < All.Length; i++)
            {
                if (All[i].type == ShopItemType.Pet && All[i].targetId == petId) return All[i];
            }
            return new ShopItem();
        }

        /// <summary>按目标皮肤查解锁商品（皮肤列表未拥有行用；id=null=免费未上架——直接可装备）</summary>
        public static ShopItem FindBySkin(string petId, string skinAction)
        {
            for (int i = 0; i < All.Length; i++)
            {
                if (All[i].type == ShopItemType.Skin && All[i].targetId == petId
                    && All[i].skinAction == skinAction) return All[i];
            }
            return new ShopItem();
        }
    }

    /// <summary>
    /// 玩家级档案数据（钱包+所有权+库存）。GPT 定稿：统计（lifeCounts 终身计数）≠经济（余额）——
    /// 互不共用互不干扰；与宠物分档存档分层（pets/saves/&lt;petId&gt;.dat 管成长，这里管拥有）
    /// </summary>
    public class PetPlayerData
    {
        public int coins;                 // 冒险徽记余额（档已改混淆格式；开发者调余额用删档重建——X 键调试已删 2026-10-31）
        public int snacks;               // 心情零食库存
        public int bondSnacksL;          // 亲密度零食库存（2026-10-31 消耗品定稿：+500；小食档已砍）
        public int incubators;           // 孵化器具库存（孵化时消耗，没库存不让孵化）
        public readonly List<string> ownedPets = new List<string>();      // 已拥有 petId
        public readonly List<string> ownedSkins = new List<string>();     // 已拥有皮肤 "petId/动作名"
    }

    /// <summary>
    /// 商城经济（2026-10-29 第一版）：
    /// - 产出：甩飞+1 / 存档点+3，独立经济冷却 30s（GPT：成长封顶≠货币封顶，两套防刷分开）
    /// - 钱包是玩家级——切宠余额不变；产出与"当前是哪只宠物"无关
    /// - 购买/喂食立即落盘（写盘失败回滚内存——GPT P1 交易可信）；产出不落盘由 OnDestroy 统一落（防甩飞高频写盘）
    /// - 首宠=cupcake 固定授予（用户拍板第一版）；商城上线前免费期已装备的皮肤自动迁移为已拥有（防倒退）
    /// </summary>
    public static class PetEconomy
    {
        private static PetPlayerData data;
        // ---- 徽记产出规则（2026-10-29 用户数值定稿：六事件产出，每事件独立经济冷却——表驱动，与成长事件表分离） ----
        private struct RewardCfg
        {
            public PetEventKind kind;
            public int coins;       // 单次产出
            public float cooldown;  // 独立经济冷却（与成长冷却分开防刷）
        }
        private static readonly RewardCfg[] Rewards =
        {
            new RewardCfg { kind = PetEventKind.Tap,       coins = 1,  cooldown = 5f  },  // 点按：高频微收
            new RewardCfg { kind = PetEventKind.Shake,     coins = 2,  cooldown = 5f  },
            new RewardCfg { kind = PetEventKind.Throw,     coins = 10, cooldown = 30f },  // 甩飞：基础收入 20/分钟
            new RewardCfg { kind = PetEventKind.OverSpeed, coins = 15, cooldown = 30f },  // 超速：跑图大额（需真实超速行为；2026-11-01 用户 30→15 觉得偏高）
            new RewardCfg { kind = PetEventKind.Checkpoint,coins = 50, cooldown = 30f },  // 存档点：地图事件（编号前进天然每点一次）
            new RewardCfg { kind = PetEventKind.Respawn,  coins = 2,  cooldown = 5f  },
        };
        private static readonly float[] lastReward = new float[Rewards.Length];
        static PetEconomy()
        {
            for (int i = 0; i < lastReward.Length; i++) lastReward[i] = -100000f;   // 预置大负数防吞首次（同 PetGrowth 坑）
        }

        /// <summary>徽记余额（商城页/宠物列表显示）</summary>
        public static int Coins { get { EnsureLoaded(); return data.coins; } }
        /// <summary>零食库存（商城页喂食按钮）</summary>
        public static int SnackCount { get { EnsureLoaded(); return data.snacks; } }
        /// <summary>亲密度零食库存（2026-10-31 消耗品定稿；小食档已砍）</summary>
        public static int BondSnackLCount { get { EnsureLoaded(); return data.bondSnacksL; } }
        /// <summary>孵化器具库存（孵化门槛：没库存不让孵化——TriggerHatch 消耗）</summary>
        public static int IncubatorCount { get { EnsureLoaded(); return data.incubators; } }

        /// <summary>宠物所有权（ActivatePet 切换前置校验——GPT P1：注册≠拥有）</summary>
        public static bool OwnsPet(string petId)
        {
            EnsureLoaded();
            return data.ownedPets.Contains(petId);
        }

        /// <summary>皮肤所有权（EquipSkin 装备前置校验）。三来源按序判定：
        /// 1 购买/迁移所得（ownedSkins 列表）；2 亲密度解锁（PetSkinDef.unlockBond&gt;0 且当前宠亲密度达标——
        /// 皮肤跟宠物走，判定天然对当前宠，各宠各升各的；BondLevel 非成熟期恒 0=天然仅成熟期可解锁）；
        /// 3 未上架=免费（GPT P1 修复：原皮/未进商城的皮肤自动视为已拥有，运营期改收费需评估免费期事实）。
        /// 无分配逐项比较（GPT GC：petId+"/"+action 拼接在 OnGUI 每帧 key 循环中制造短命字符串）</summary>
        public static bool OwnsSkin(string petId, string skinAction)
        {
            EnsureLoaded();
            int len = petId.Length + 1 + skinAction.Length;
            for (int i = 0; i < data.ownedSkins.Count; i++)
            {
                string e = data.ownedSkins[i];
                if (e.Length == len && e[petId.Length] == '/' && e.StartsWith(petId) && e.EndsWith(skinAction)) return true;
            }
            PetDefinition def = PetCatalog.Find(petId);
            if (def != null && petId == PetGrowth.Def.PetId)
            {
                for (int i = 0; i < def.Skins.Length; i++)
                {
                    if (def.Skins[i].action == skinAction && def.Skins[i].unlockBond > 0)
                        return PetGrowth.BondLevel >= def.Skins[i].unlockBond;   // 亲密度解锁（用户决策：幼崽装 Lv.4）
                }
            }
            return ShopCatalog.FindBySkin(petId, skinAction).id == null;   // 未上架=免费
        }

        /// <summary>事件产出（PetGrowth.OnEvent 末尾挂一行）：徽记获取与成长冷却独立防刷。静默无提示（余额商城页可见）。
        /// 表驱动六事件（用户定稿 2026-10-29）；未入表的事件不发钱（PlayerJoin/Idle——真人事件/挂机不奖励）。
        /// 存档点唯一性：上游 Checkpoint 只在"结算编号前进"分支触发——编号单调前进天然每点一次</summary>
        public static void OnGameEvent(PetEventKind kind)
        {
            try
            {
                EnsureLoaded();
                float now = Time.unscaledTime;
                for (int i = 0; i < Rewards.Length; i++)
                {
                    if (Rewards[i].kind != kind) continue;
                    if (now - lastReward[i] < Rewards[i].cooldown) return;   // 经济冷却中
                    lastReward[i] = now;
                    data.coins += Rewards[i].coins;
                    return;
                }
            }
            catch { }
        }

        /// <summary>购买（商城页/宠物列表/皮肤列表统一入口）。成功 true（含落盘确认）；
        /// **写盘失败回滚内存变更**（GPT P1 交易可信：磁盘异常不返回假成功）；失败细分提示由调用方做</summary>
        public static bool TryBuy(string itemId)
        {
            try
            {
                EnsureLoaded();
                ShopItem item = ShopCatalog.Find(itemId);
                if (item.id == null) return false;
                string rollbackPet = null, rollbackSkin = null;
                switch (item.type)
                {
                    case ShopItemType.Pet:
                        if (data.ownedPets.Contains(item.targetId)) return false;
                        if (data.coins < item.price) return false;
                        data.coins -= item.price;
                        data.ownedPets.Add(item.targetId);
                        rollbackPet = item.targetId;
                        break;
                    case ShopItemType.Skin:
                        if (data.ownedSkins.Contains(item.targetId + "/" + item.skinAction)) return false;
                        if (data.coins < item.price) return false;
                        data.coins -= item.price;
                        data.ownedSkins.Add(item.targetId + "/" + item.skinAction);
                        rollbackSkin = item.targetId + "/" + item.skinAction;
                        break;
                    case ShopItemType.Snack:
                        if (data.coins < item.price) return false;
                        data.coins -= item.price;
                        data.snacks++;
                        break;
                    case ShopItemType.BondSnackL:
                        if (data.coins < item.price) return false;
                        data.coins -= item.price;
                        data.bondSnacksL++;
                        break;
                    case ShopItemType.Incubator:
                        if (data.coins < item.price) return false;
                        data.coins -= item.price;
                        data.incubators++;
                        break;
                }
                if (!Save())
                {
                    // 写盘失败：回滚内存，本次交易不成立
                    data.coins += item.price;
                    if (rollbackPet != null) data.ownedPets.Remove(rollbackPet);
                    if (rollbackSkin != null) data.ownedSkins.Remove(rollbackSkin);
                    switch (item.type)
                    {
                        case ShopItemType.Snack: data.snacks--; break;
                        case ShopItemType.BondSnackL: data.bondSnacksL--; break;
                        case ShopItemType.Incubator: data.incubators--; break;
                    }
                    return false;
                }
                return true;
            }
            catch { return false; }
        }

        /// <summary>喂零食（商城页按钮）：心情+20 走正常迟滞重算——低落时的主动恢复途径
        /// （GPT：提供便利而非必需）。玩家档写盘失败=库存不扣（回滚）</summary>
        public static bool UseSnack()
        {
            try
            {
                EnsureLoaded();
                if (data.snacks <= 0) return false;
                if (PetGrowth.Mood >= 100f) return false;   // 满心情拒绝（2026-10-30 GPT 审查 P2 6.4）：FeedMood 被 100 钳制=白扣一份零食
                data.snacks--;
                if (!Save())
                {
                    data.snacks++;   // 写盘失败回滚：零食没喂出去
                    return false;
                }
                PetGrowth.FeedMood(20f);   // 心情在玩家档确认后应用（宠物档写失败仅丢一次心情，可接受）
                return true;
            }
            catch { return false; }
        }

        /// <summary>喂亲密度零食（商城页按钮，2026-10-31 全阶段生效：蛋=孵化/幼崽=成长/成熟=亲密度 各+200，
        /// 用户定价 200 徽记 = +200 点 1:1）。
        /// 当前阶段进度已满不可用（成熟满级/蛋就绪或破壳中/幼崽满格）；面板置灰+此处二次校验防绕过；
        /// 玩家档写盘失败=库存不扣（回滚）；进度在库存确认后经 FeedBond 应用（含封顶/升级播报/三态联动/自动进化）</summary>
        public static bool UseBondSnack()
        {
            try
            {
                EnsureLoaded();
                int st = PetGrowth.CurrentStage;
                if (st == PetGrowth.StageMature && PetGrowth.BondMaxed) return false;
                if (st == PetGrowth.StageEgg && (PetGrowth.HatchReady || PetGrowth.Hatching)) return false;
                if (st == PetGrowth.StageBaby && PetGrowth.StageProgress >= 1f) return false;
                if (data.bondSnacksL <= 0) return false;
                data.bondSnacksL--;
                if (!Save())
                {
                    data.bondSnacksL++;   // 写盘失败回滚
                    return false;
                }
                PetGrowth.FeedBond(200f);
                return true;
            }
            catch { return false; }
        }

        /// <summary>消耗一个孵化器具（PetGrowth.TriggerHatch 调——孵化门槛：没库存返回 false 不孵化）。
        /// 写盘失败同样回滚返回 false（宁可不孵化不做白扣交易）</summary>
        public static bool TryConsumeIncubator()
        {
            try
            {
                EnsureLoaded();
                if (data.incubators <= 0) return false;
                data.incubators--;
                if (!Save())
                {
                    data.incubators++;   // 写盘失败回滚
                    return false;
                }
                return true;
            }
            catch { return false; }
        }

        /// <summary>落盘（购买/喂食/OnDestroy/手感滑条节流 调）。返回 false=写盘失败（TryBuy/UseSnack 据此回滚内存——GPT P1 交易可信）。
        /// 2026-10-30 用户决策：手感 8 键（gravity~size）并入本档统一读写，独立 A_手感参数.txt 废弃</summary>
        public static bool Save()
        {
            try
            {
                EnsureLoaded();   // OnDestroy 首次触发时兜底建档（幂等——首建段里 Save 再入时 data 已非 null）
                string dir = Path.GetDirectoryName(PetPaths.PetPlayerFile);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
                var sb = new System.Text.StringBuilder();
                sb.AppendLine("# 玩家档案（商城+手感）——徽记余额/宠物皮肤所有权/零食库存/宠物手感参数");
                sb.AppendLine("# coins=徽记余额；ownedpets/ownedskins 逗号分隔（皮肤格式 宠物/动作名）");
                sb.AppendLine("# 手感键（设置页滑条同源）：gravity重力(px/s²) bounce边界弹性(0~1) friction落地摩擦 airdamping空气阻尼");
                sb.AppendLine("# stopspeed停稳速度阈值 dizzytime眩晕时长(秒) dizzyimpact触发眩晕的最小撞速 size宠物显示高度(px)");
                sb.AppendLine("coins=" + data.coins);
                sb.AppendLine("snacks=" + data.snacks);
                sb.AppendLine("bondl=" + data.bondSnacksL);          // 亲密度零食库存（2026-10-31 消耗品定稿）
                sb.AppendLine("incubators=" + data.incubators);      // 孵化器具库存
                sb.AppendLine("ownedpets=" + string.Join(",", data.ownedPets.ToArray()));
                sb.AppendLine("ownedskins=" + string.Join(",", data.ownedSkins.ToArray()));
                sb.AppendLine("gravity=" + Pet2D.Gravity.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture));
                sb.AppendLine("bounce=" + Pet2D.BounceFactor.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture));
                sb.AppendLine("friction=" + Pet2D.FloorFriction.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture));
                sb.AppendLine("airdamping=" + Pet2D.AirDamping.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture));
                sb.AppendLine("stopspeed=" + Pet2D.StopSpeed.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture));
                sb.AppendLine("dizzytime=" + Pet2D.DizzyTime.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture));
                sb.AppendLine("dizzyimpact=" + Pet2D.DizzyMinImpact.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture));
                sb.AppendLine("size=" + Pet2D.PetBaseH.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture));
                PetSaveManager.AtomicWriteSecured(PetPaths.PetPlayerFile, sb.ToString());   // 混淆原子写（2026-10-31 发版前定稿）：防手改+防截断
                Pet2D.TuningDirty = false;   // 手感已随本档落盘（滑条节流统一走这里）
                return true;
            }
            catch { return false; }
        }

        /// <summary>懒加载（首次访问触发；读档逐字段校验：坏值单项回默认不丢整档——同 PetSaveManager 原则）。
        /// 手感键直接 ApplyTuning 进 Pet2D 静态字段（缺键保持默认值）</summary>
        private static void EnsureLoaded()
        {
            if (data != null) return;
            data = new PetPlayerData();
            try
            {
                string file = PetPaths.PetPlayerFile;
                string text = PetSaveManager.TryReadSecured(file);
                if (text == null && !File.Exists(file))
                {
                    // 首次建档（用户拍板第一版）：固定授予首宠 cupcake（将来首宠选择 UI 上线后改选择流程）
                    data.ownedPets.Add("cupcake");
                    // 商城上线前免费期已切换在玩的宠物也授予（防"切走就切不回来"锁死）
                    string petId = PetGrowth.Def.PetId;
                    if (petId != "cupcake" && !data.ownedPets.Contains(petId)) data.ownedPets.Add(petId);
                    // 免费期已装备的皮肤自动迁移为已拥有（防"免费试用突然要钱"倒退）
                    string skin = PetGrowth.EquippedSkinId;
                    if (!string.IsNullOrEmpty(skin))
                    {
                        data.ownedSkins.Add(petId + "/" + skin);
                    }
                    Save();
                    return;
                }
                // 文件在但解不开（手改坏档）：跳过解析空 data 直落方法尾不变量修复（2026-10-31 GPT 评审 #7：
                // 原提前 return 跳过尾部兜底=ownedPets 空→切宠被所有权校验拒绝锁死玩家；宁送不锁死）
                if (text != null)
                {
                    string[] lines = text.Split(new char[] { '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries);
                    for (int i = 0; i < lines.Length; i++)
                    {
                        string line = lines[i].Trim();
                        if (line.Length == 0 || line.StartsWith("#")) continue;
                        int eq = line.IndexOf('=');
                        if (eq <= 0) continue;
                        string key = line.Substring(0, eq).Trim();
                        string val = line.Substring(eq + 1).Trim();
                        int n;
                        float f;
                        if (key == "coins" && int.TryParse(val, out n)) data.coins = Mathf.Max(0, n);
                        else if (key == "snacks" && int.TryParse(val, out n)) data.snacks = Mathf.Max(0, n);
                        else if (key == "bondl" && int.TryParse(val, out n)) data.bondSnacksL = Mathf.Max(0, n);
                        else if (key == "incubators" && int.TryParse(val, out n)) data.incubators = Mathf.Max(0, n);
                        else if (key == "ownedpets") ParseList(val, data.ownedPets, IsRegisteredPet);
                        else if (key == "ownedskins") ParseList(val, data.ownedSkins, IsRegisteredSkin);
                        else if (float.TryParse(val, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out f))
                        {
                            Pet2D.ApplyTuning(key, f);   // 手感键（含未来新增：键不认识 ApplyTuning 内部自忽略）
                        }
                    }
                }
            }
            catch { }
            // 不变量修复（GPT P1：档案缺字段/条目全被过滤时不能把玩家锁死；2026-10-30 挪出 try——
            // 解析中途异常也保证兜底，防坏档锁死玩家）：
            // 宁可白送不可锁死——ownedPets 空=回保底 cupcake；当前宠不在拥有表（坏档/宠物下架）=直接授予当前宠
            if (data.ownedPets.Count == 0) data.ownedPets.Add("cupcake");
            if (!data.ownedPets.Contains(PetGrowth.Def.PetId)) data.ownedPets.Add(PetGrowth.Def.PetId);
        }

        /// <summary>云端恢复后重载玩家档案（PetCloudSync 调）：置空懒加载实例，下次访问
        /// EnsureLoaded 重读刚被云端覆盖的磁盘档（含手感 8 键重新 ApplyTuning——
        /// 存量内存实例无外部持有者，徽记/所有权/零食/手感全走本类属性）</summary>
        public static void Reload()
        {
            data = null;
        }

        /// <summary>逗号列表解析（空段跳过；逐项过校验器——坏项丢弃不拖垮整档）</summary>
        private static void ParseList(string val, List<string> list, Func<string, bool> validator)
        {
            if (val.Length == 0) return;
            string[] parts = val.Split(',');
            for (int i = 0; i < parts.Length; i++)
            {
                string s = parts[i].Trim();
                if (s.Length == 0) continue;
                if (validator != null && !validator(s)) continue;
                if (!list.Contains(s)) list.Add(s);
            }
        }

        /// <summary>宠物所有权校验：未注册的 petId 不入拥有表（防手改坏档/宠物下架残留）</summary>
        private static bool IsRegisteredPet(string petId)
        {
            return PetCatalog.Find(petId) != null;
        }

        /// <summary>皮肤所有权校验：格式 宠物/动作，目标宠确实注册了该皮肤才有效</summary>
        private static bool IsRegisteredSkin(string entry)
        {
            int sp = entry.IndexOf('/');
            if (sp <= 0 || sp >= entry.Length - 1) return false;
            PetDefinition def = PetCatalog.Find(entry.Substring(0, sp));
            if (def == null) return false;
            string action = entry.Substring(sp + 1);
            for (int i = 0; i < def.Skins.Length; i++)
            {
                if (def.Skins[i].action == action) return true;
            }
            return false;
        }
    }
}
