// Adapted with permission from Haoren-x/testdify ef55f41, HumanMod/PetModel.cs.
using System;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace YxModDll.Mod.Pets
{
    /// <summary>
    /// 成长曲线配置（个体化数据组之一，2026-10-29 GPT 架构落地批次1）：
    /// 孵化/成长目标+亲密度阈值随宠物走。默认值=PetDefinition.DefaultGrowth（数值发布前统调），
    /// 个别宠物构造时传自己的实例覆写——构造时一次性合并，运行时拿完整配置（不做 null 检查链，GPT 定稿）
    /// </summary>
    public class PetGrowthProfile
    {
        /// <summary>孵化目标（分；2026-10-29 用户数值定稿：1000——发布版正式值）</summary>
        public readonly float HatchTarget;
        /// <summary>幼崽期成长目标（分；孵化后计数清零重新攒，满 → 成熟；孵化 1000 的 2 倍=2000）</summary>
        public readonly float BabyTarget;
        /// <summary>蛋小裂缝分界（累计分达到即切 stage2；绝对值制替代比例制——2026-10-29 用户定稿）</summary>
        public readonly float EggSmallCrack;
        /// <summary>蛋大裂缝分界（累计分达到即切 stage3）</summary>
        public readonly float EggBigCrack;
        /// <summary>亲密度阈值表（Thresholds[n]=升入 Lv.(n+1) 的经验值；满级 5000——用户定稿：
        /// 最后一级跨度 1000（Lv.10 区间 4000~5000），前面递增到 600 顶格）</summary>
        public readonly float[] BondThresholds;
        /// <summary>亲密度经验上限（=阈值表末项；存档校验/封顶统一引用）</summary>
        public float BondExpMax { get { return BondThresholds[BondThresholds.Length - 1]; } }

        public PetGrowthProfile(float hatchTarget, float babyTarget, float eggSmallCrack, float eggBigCrack, float[] bondThresholds)
        {
            HatchTarget = hatchTarget;
            BabyTarget = babyTarget;
            EggSmallCrack = eggSmallCrack;
            EggBigCrack = eggBigCrack;
            // 构造拷贝（GPT 评审：readonly 只锁引用不锁元素——防多宠共享同一可变数组）
            BondThresholds = (float[])bondThresholds.Clone();
        }
    }

    /// <summary>
    /// 事件影响配置（个体化数据组之一）：8 种事件对该宠物的 成长权重/冷却/心情/绑定表情。
    /// maxShare=单事件对本阶段进度的**占比上限**（2026-10-30 用户方案：比例语义——封顶=占比×当前阶段
    /// 目标，蛋/幼崽目标不同但难度比例绝对一致，蛋不偏易/幼崽不偏难，每宠自定义成长目标也自动适配）。
    /// 防刷两层：冷却防短时刷，占比防长期刷——单事件最高 30%，单刷一类永远孵不满/长不大
    /// </summary>
    public class PetEventProfile
    {
        /// <summary>单事件规则（顺序=PetEventKind 枚举；emote=null 不播表情）</summary>
        public struct EventCfg
        {
            public float weight;           // 进度权重
            public float cooldown;         // 冷却秒（防刷）
            public string emote;           // 绑定表情（null=不播）；表情名同素材六表情
            public float mood;             // 心情增减（局内单条 0~100）
            public float maxShare;         // 单事件占本阶段目标的最大比例 0~1（防长期刷分；实际封顶=占比×阶段目标）
        }

        /// <summary>8 事件规则表（下标=PetEventKind 枚举序）</summary>
        public readonly EventCfg[] Cfg;

        public PetEventProfile(EventCfg[] cfg)
        {
            Cfg = (EventCfg[])cfg.Clone();
        }
    }

    /// <summary>
    /// 表情配置（个体化数据组之二，2026-10-29 多宠物接入）：帧位约定（不可推翻）——
    /// 帧 0/1=睁眼闭眼，帧 2~7=全局标准六表情（EmoteOrder 固定），帧 8+=该宠自己的特殊表情，
    /// 顺序=本表声明顺序（帧号全局稳定，缺的表情拼条图时用睁眼帧占位）。
    /// baby/mature 两套各自独立（两形态表情集可不同）；蛋期条图无特殊表情（恒空表）
    /// </summary>
    public class PetExpressionProfile
    {
        /// <summary>幼崽条图特殊表情表（帧 8+ 顺序；cupcake=[傲娇,流口水]）</summary>
        public readonly string[] BabyEmotes;
        /// <summary>成熟条图特殊表情表（帧 8+ 顺序；cupcake=[星星眼,惊讶,调皮]）</summary>
        public readonly string[] MatureEmotes;

        /// <summary>无特殊表情的空表（蛋期/无特殊表情宠物用）</summary>
        public static readonly PetExpressionProfile Empty = new PetExpressionProfile(null, null);
        private static readonly string[] NoEmotes = new string[0];

        public PetExpressionProfile(string[] babyEmotes, string[] matureEmotes)
        {
            BabyEmotes = babyEmotes == null ? new string[0] : (string[])babyEmotes.Clone();
            MatureEmotes = matureEmotes == null ? new string[0] : (string[])matureEmotes.Clone();
        }

        /// <summary>取阶段对应的特殊表情表（Egg=空——蛋期条图无 8+ 帧；Baby/Mature 各查各的）</summary>
        public string[] EmotesFor(int stage)
        {
            if (stage == PetGrowth.StageMature) return MatureEmotes;
            if (stage == PetGrowth.StageBaby) return BabyEmotes;
            return NoEmotes;   // 蛋期恒空（非 Empty 实例的宠物蛋期也不给特殊表情）
        }
    }

    /// <summary>宠物自主移动模式（2026-10-29 行为批次：用户拍板"日常活动覆盖全屏"）</summary>
    public enum PetMoveMode
    {
        Ground = 0,   // 贴地横走（原物理：甩飞必须落地才停稳，溜达只沿 X 轴）
        Float = 1,    // 漂浮移动：Idle 无重力就地悬停（轻微浮动），溜达直线飘向任意方向目标，甩飞半空速度衰竭即漂停
    }

    /// <summary>
    /// 行为配置（个体化数据组之三，2026-10-29 行为批次）：
    /// 移动模式 / 全屏中央避让（用户实测：中央挡玩家视野——九宫格中间格禁区，窗口小舞台不排除）/
    /// 行为三选一概率 / 触发间隔 / 漂移速度 / 休闲动作池。全部随宠物走；
    /// 默认值=重构前全局行为参数（MoveMode 除外——默认 Float，用户确认日常覆盖全屏）
    /// </summary>
    public class PetBehaviorProfile
    {
        /// <summary>移动模式（Ground 贴地 / Float 漂浮全屏）</summary>
        public readonly PetMoveMode MoveMode;
        /// <summary>全屏散养模式溜达目标排除屏幕中央区（挡玩家视野；窗口模式不生效）</summary>
        public readonly bool AvoidCenter;
        /// <summary>溜达概率（三选一按序累加：roll&lt;W → 溜达；&lt;W+C → 休闲；else 闲聊）</summary>
        public readonly float WanderWeight;
        /// <summary>休闲动作概率</summary>
        public readonly float CasualWeight;
        /// <summary>行为触发间隔下限秒（亲密度 Lv.2 起约减半——奖励逻辑在调度器侧）</summary>
        public readonly float IdleIntervalMin;
        /// <summary>行为触发间隔上限秒</summary>
        public readonly float IdleIntervalMax;
        /// <summary>漂移速度 px/s</summary>
        public readonly float WanderSpeed;
        /// <summary>休闲动作池（一次性条图名；素材缺失静默跳过——加动作=池加名+帧率表一行）</summary>
        public readonly string[] CasualActions;

        public PetBehaviorProfile(PetMoveMode moveMode, bool avoidCenter,
            float wanderWeight, float casualWeight,
            float idleIntervalMin, float idleIntervalMax, float wanderSpeed, string[] casualActions)
        {
            MoveMode = moveMode;
            AvoidCenter = avoidCenter;
            WanderWeight = wanderWeight;
            CasualWeight = casualWeight;
            IdleIntervalMin = idleIntervalMin;
            IdleIntervalMax = idleIntervalMax;
            WanderSpeed = wanderSpeed;
            CasualActions = casualActions == null ? new string[0] : (string[])casualActions.Clone();
        }
    }

    /// <summary>
    /// 台词配置（个体化数据组之四，2026-10-29 批次2收尾）：台词池+发言冷却+气泡时长随宠物走。
    /// 合并语义（2026-10-30 实测修复：原专属优先会把通用句全挤掉）：专属池+通用默认池
    /// （PetDefinition.DefaultDialogue）合并随机，专属条 2 倍权重——每宠只写"有个性"的部分，未写自动兜底不沉默
    /// </summary>
    public class PetDialogueProfile
    {
        /// <summary>一条台词（结构体数组式声明；检索两遍扫描零分配）</summary>
        public struct LineDef
        {
            public PetDialogue.Trigger trigger;   // 触发类型
            public string text;                    // 台词正文（可爱简短风，≤12 字适配气泡）
            public int minBond;                    // 需要的最低亲密度等级（成熟期 Lv.1 起步）
            public string emote;                   // 配对表情名（2026-10-30 等级奖励 Lv.4 台词表演：说话同时摆表情；
                                                   // null=不配；Lv.4 前不摆——等级门在消费点 PetDialogue）
        }

        /// <summary>该宠专属台词池</summary>
        public readonly LineDef[] Lines;
        /// <summary>发言全局冷却秒（防刷屏；&lt;=0 走默认 18s）</summary>
        public readonly float Cooldown;
        /// <summary>气泡显示时长秒（&lt;=0 走默认 3.5s）</summary>
        public readonly float ShowDuration;

        public PetDialogueProfile(LineDef[] lines, float cooldown, float showDuration)
        {
            Lines = lines == null ? new LineDef[0] : (LineDef[])lines.Clone();
            Cooldown = cooldown > 0f ? cooldown : 18f;
            ShowDuration = showDuration > 0f ? showDuration : 3.5f;
        }
    }

    /// <summary>
    /// 皮肤定义（2026-10-29 用户方案：皮肤=同目录同规格条图变体，换皮=换成熟期待机动作名，零素材重载）。
    /// 仅成熟期装备生效（蛋壳全宠共用/幼崽期固定 baby）；"幼崽装"=成熟期切到幼崽外观当皮肤
    /// （emoteStage 标签同步切表情表，解决 baby/mature 帧位表情差异——用户点破的核心问题）
    /// </summary>
    public struct PetSkinDef
    {
        /// <summary>显示名（皮肤列表用，如"原皮"/"草莓"/"幼崽装"）</summary>
        public string name;
        /// <summary>待机动作名（条图文件 动作名_帧数.png 自动索引；"mature"/"mature_草莓"/"baby"）</summary>
        public string action;
        /// <summary>该外观的表情表阶段（PetStage——SetEmotes 用哪套 Emotes；幼崽装=Baby 表）</summary>
        public int emoteStage;
        /// <summary>亲密度解锁等级（2026-10-29 用户决策：幼崽装从商城收费改亲密度解锁；0=无门槛走拥有列表/商城/免费。
        /// 亲密度每宠独立——各宠各升各的；BondLevel 非成熟期恒 0=亲密度皮肤天然仅成熟期可解锁）</summary>
        public int unlockBond;
    }

    /// <summary>心情三态（运行时判定自 PetMoodProfile 迟滞阈值；换宠/读档重算不存档——GPT：加载时按阈值重建）</summary>
    public enum PetMoodState { Low = 0, Normal = 1, Happy = 2 }

    /// <summary>
    /// 心情情绪配置（个体化数据组之五，2026-10-29 精选版）：三态（开心/平常/低落）+ 迟滞阈值 + 正负敏感度。
    /// 阈值决定何时进入状态、敏感度决定一次事件心情变多少——两维独立（GPT 原则采纳）；
    /// 迟滞（进入/退出分离）防 58↔59 边界来回跳。低落不是惩罚：不禁止互动/不停成长/不倒退亲密度，
    /// 挂机不直接扣（Idle 事件 mood 已归零）；回归机制（MoodRecoverTick）2026-10-31 起：30s 无互动
    /// 心情向冷落下限 LonelinessFloor=40 下滑（低落线 42 略高于下限保证能触发）——长时间冷落滑进低落（用户定稿"冷落可低落"）
    /// </summary>
    public class PetMoodProfile
    {
        /// <summary>进入开心阈值（心情 ≥ 此值 → 开心）</summary>
        public readonly float HappyEnter;
        /// <summary>退出开心阈值（开心中心情 ≤ 此值才回平常）</summary>
        public readonly float HappyExit;
        /// <summary>进入低落阈值（心情 ≤ 此值 → 低落）</summary>
        public readonly float LowEnter;
        /// <summary>退出低落阈值（低落中心情 ≥ 此值才回平常）</summary>
        public readonly float LowExit;
        /// <summary>正向事件心情变化倍率（乐天型 1.3 / 高冷型 0.7）</summary>
        public readonly float PositiveSensitivity;
        /// <summary>负向事件心情变化倍率</summary>
        public readonly float NegativeSensitivity;
        /// <summary>开心态外露表情名（2026-10-30 Lv.7 心情可视化的 per-pet 映射；null=默认"星星眼"
        /// ——本宠表没有该表情自动落空，未来宠写自己的表情名即可，支持任意特殊表情集合）</summary>
        public readonly string HappyEmote;
        /// <summary>低落态外露表情名（null=默认"哭泣"=全局标准六表情，所有宠都有）</summary>
        public readonly string LowEmote;

        public PetMoodProfile(float happyEnter, float happyExit, float lowEnter, float lowExit,
            float positiveSensitivity, float negativeSensitivity,
            string happyEmote = null, string lowEmote = null)
        {
            HappyEnter = happyEnter;
            HappyExit = happyExit;
            LowEnter = lowEnter;
            LowExit = lowExit;
            PositiveSensitivity = positiveSensitivity;
            NegativeSensitivity = negativeSensitivity;
            HappyEmote = happyEmote ?? "星星眼";
            LowEmote = lowEmote ?? "哭泣";
        }
    }

    /// <summary>
    /// 宠物静态定义（数据架构三层之一）：回答"这只宠物是什么"——
    /// ID/显示名/素材目录+个体化配置组（批次1：成长曲线/事件表；后续批次挂表情/台词/行为）。
    /// 不保存任何成长进度。加宠物=PetCatalog.All 加一行定义，零改程序逻辑。
    /// 只读化（GPT 六轮）：构造时赋值（growth/events 传 null=用默认，一次性合并），运行时不可改
    /// </summary>
    public class PetDefinition
    {
        // ---- 默认配置（声明必须在 Default 之前：static readonly 按文本顺序初始化） ----
        /// <summary>默认成长曲线（2026-10-29 用户数值定稿）：孵化 1000（小裂缝 600/大裂缝 900 绝对值分界——
        /// 0~600 完整蛋，600~900 小裂缝，900~1000 大裂缝就绪）、成长 2000、亲密度满级 5000——
        /// Lv.2~10 升级间隔 250/300/350/400/450/500/550/600/600，Lv.10 区间跨度 1000</summary>
        public static readonly PetGrowthProfile DefaultGrowth = new PetGrowthProfile(
            1000f, 2000f, 600f, 900f,
            new float[] { 0f, 250f, 550f, 900f, 1300f, 1750f, 2250f, 2800f, 3400f, 4000f, 5000f });
        /// <summary>默认事件表（与重构前全局表一致 + maxShare 占比封顶列）。
        /// 占比校准（2026-10-30 用户定稿，覆盖面 60%）：八事件合计 167%——攒满 100% 只需用到
        /// 六成事件光谱（约 3~4 类事件即可，比初版 125.5% 松）；单事件最高存档点 40%，
        /// 单刷一类仍然永远不满；蛋/幼崽/任意自定义目标难度比例完全一致</summary>
        public static readonly PetEventProfile DefaultEvents = new PetEventProfile(new PetEventProfile.EventCfg[]
        {
            new PetEventProfile.EventCfg { weight = 1f,   cooldown = 0.5f, emote = null,   mood = 2f,  maxShare = 0.16f }, // Tap：表情走连击逻辑（高频低上限）
            new PetEventProfile.EventCfg { weight = 2f,   cooldown = 2f,   emote = null,   mood = 3f,  maxShare = 0.20f }, // Shake：拖拽中常驻不叠
            new PetEventProfile.EventCfg { weight = 3f,   cooldown = 3f,   emote = null,   mood = 5f,  maxShare = 0.29f }, // Throw：甩飞收益最大
            new PetEventProfile.EventCfg { weight = 5f,   cooldown = 5f,   emote = "疑惑", mood = 1f,  maxShare = 0.20f }, // OverSpeed（2026-10-29 用户定稿：跑图高频高权重）
            new PetEventProfile.EventCfg { weight = 10f,  cooldown = 10f,  emote = "喜欢", mood = 2f,  maxShare = 0.40f }, // Checkpoint（用户定稿：地图里程碑大头，封顶 40%）
            new PetEventProfile.EventCfg { weight = 1f,   cooldown = 15f,  emote = "哭泣", mood = -2f, maxShare = 0.16f }, // Respawn
            new PetEventProfile.EventCfg { weight = 2f,   cooldown = 30f,  emote = "喜欢", mood = 2f,  maxShare = 0.20f }, // PlayerJoin
            new PetEventProfile.EventCfg { weight = 0.5f, cooldown = 60f,  emote = "睡觉", mood = 0f,  maxShare = 0.06f }, // Idle：挂机不扣心情（2026-10-29 心情精选——防"打开游戏面对低落宠"负担，缓和走回归机制）
        });

        /// <summary>默认行为表（Float 漂浮=用户 2026-10-29 确认"日常覆盖全屏"；概率/间隔/速度与重构前一致；休闲池 happy/shock）</summary>
        public static readonly PetBehaviorProfile DefaultBehavior = new PetBehaviorProfile(
            PetMoveMode.Float, true,
            0.4f, 0.3f, 45f, 120f, 90f,
            new[] { "happy", "shock" });

        /// <summary>通用台词池（2026-10-29 批次2收尾：从 PetDialogue 全局表迁入作默认池；专属池无命中时兜底）</summary>
        public static readonly PetDialogueProfile DefaultDialogue = new PetDialogueProfile(new PetDialogueProfile.LineDef[]
        {
            // 待机闲聊（成熟期基础，Lv.1）
            new PetDialogueProfile.LineDef { trigger = PetDialogue.Trigger.IdleChat, minBond = 1, text = "今天也要一起玩呀" },
            new PetDialogueProfile.LineDef { trigger = PetDialogue.Trigger.IdleChat, minBond = 1, text = "我在这儿看着你哦" },
            new PetDialogueProfile.LineDef { trigger = PetDialogue.Trigger.IdleChat, minBond = 1, text = "陪我待一会儿嘛" },
            new PetDialogueProfile.LineDef { trigger = PetDialogue.Trigger.IdleChat, minBond = 1, text = "发什么呆，摸摸我" },
            // 待机闲聊（Lv.3+ 亲昵池——亲密度 Lv.3 真奖励：专属台词）
            new PetDialogueProfile.LineDef { trigger = PetDialogue.Trigger.IdleChat, minBond = 3, text = "我们是不是很有默契" },
            new PetDialogueProfile.LineDef { trigger = PetDialogue.Trigger.IdleChat, minBond = 3, text = "最喜欢和你待在一起" },
            new PetDialogueProfile.LineDef { trigger = PetDialogue.Trigger.IdleChat, minBond = 3, text = "你回来了！我等好久了" },
            // 点按
            new PetDialogueProfile.LineDef { trigger = PetDialogue.Trigger.Tap, minBond = 1, text = "干嘛戳我" },
            new PetDialogueProfile.LineDef { trigger = PetDialogue.Trigger.Tap, minBond = 1, text = "再戳我要生气啦" },
            new PetDialogueProfile.LineDef { trigger = PetDialogue.Trigger.Tap, minBond = 3, text = "哈哈，好痒~" },
            // 存档点
            new PetDialogueProfile.LineDef { trigger = PetDialogue.Trigger.Checkpoint, minBond = 1, text = "这个位置我记住了" },
            new PetDialogueProfile.LineDef { trigger = PetDialogue.Trigger.Checkpoint, minBond = 1, text = "新的存档点，冲！" },
            // 重生
            new PetDialogueProfile.LineDef { trigger = PetDialogue.Trigger.Respawn, minBond = 1, text = "摔疼了没？" },
            new PetDialogueProfile.LineDef { trigger = PetDialogue.Trigger.Respawn, minBond = 1, text = "没事，从头再来" },
            // 进房
            new PetDialogueProfile.LineDef { trigger = PetDialogue.Trigger.PlayerJoin, minBond = 1, text = "有新朋友来了！" },
            new PetDialogueProfile.LineDef { trigger = PetDialogue.Trigger.PlayerJoin, minBond = 1, text = "人多热闹了~" },
            // 挂机
            new PetDialogueProfile.LineDef { trigger = PetDialogue.Trigger.HangIdle, minBond = 1, text = "你在发呆吗？" },
            new PetDialogueProfile.LineDef { trigger = PetDialogue.Trigger.HangIdle, minBond = 1, text = "我陪你一起发呆" },
            // 升级祝贺
            new PetDialogueProfile.LineDef { trigger = PetDialogue.Trigger.LevelUp, minBond = 1, text = "我们更亲近了！" },
            new PetDialogueProfile.LineDef { trigger = PetDialogue.Trigger.LevelUp, minBond = 1, text = "谢谢你一直陪着我" },
            // 首次满级庆祝
            new PetDialogueProfile.LineDef { trigger = PetDialogue.Trigger.Maxed, minBond = 1, text = "挚友达成！我们永远不分开了" },
            new PetDialogueProfile.LineDef { trigger = PetDialogue.Trigger.Maxed, minBond = 1, text = "满级啦！谢谢你陪我到今天" },
        }, 0f, 0f);   // 冷却/时长走默认（18s/3.5s）

        /// <summary>默认皮肤集合（清单[0]=原皮=失效回退目标；换皮机制见 PetSkinDef 注释）</summary>
        public static readonly PetSkinDef[] DefaultSkins =
        {
            new PetSkinDef { name = "原皮", action = "mature", emoteStage = PetGrowth.StageMature },
        };

        /// <summary>默认心情表（中性：阈值与重构前硬编码分档一致 70/30，敏感度 1.0=现状）</summary>
        public static readonly PetMoodProfile DefaultMood = new PetMoodProfile(
            70f, 60f, 30f, 40f, 1f, 1f);

        /// <summary>默认蛋期素材目录（全宠物共用壳；2026-10-29 多宠接入——蛋期素材每宠零复制）</summary>
        public static readonly string DefaultEggDir = "pets/_shared";

        /// <summary>宠物 ID（存档索引/多宠物切换键；正式素材目录 pets/&lt;petId&gt;/ 同名）</summary>
        public string PetId { get; private set; }
        /// <summary>显示名（面板卡片/将来名牌）</summary>
        public string DisplayName { get; private set; }
        /// <summary>宠物素材目录（BepInExRoot 相对路径；本宠 baby/mature 条图扁平放本目录）</summary>
        public string SpriteDir { get; private set; }
        /// <summary>蛋期素材目录（全宠物共用壳；默认 pets/_shared）</summary>
        public string EggDir { get; private set; }
        /// <summary>成长曲线（孵化/成长目标+亲密度阈值；构造时已合并默认值，运行时非 null）</summary>
        public PetGrowthProfile Growth { get; private set; }
        /// <summary>事件影响表（权重/冷却/心情/绑定表情/封顶；构造时已合并默认值）</summary>
        public PetEventProfile Events { get; private set; }
        /// <summary>特殊表情表（帧位 8+；构造时已合并空表，运行时非 null）</summary>
        public PetExpressionProfile Expression { get; private set; }
        /// <summary>行为表（移动模式/避让/概率/间隔/休闲池；构造时已合并默认值）</summary>
        public PetBehaviorProfile Behavior { get; private set; }
        /// <summary>台词表（专属池+冷却/时长；构造时已合并默认值，回退语义见 PetDialogueProfile）</summary>
        public PetDialogueProfile Dialogue { get; private set; }
        /// <summary>皮肤集合（[0]=原皮默认；仅成熟期装备生效，见 PetSkinDef）</summary>
        public PetSkinDef[] Skins { get; private set; }
        /// <summary>心情情绪表（三态迟滞阈值+正负敏感度；构造时已合并默认值）</summary>
        public PetMoodProfile Mood { get; private set; }

        public PetDefinition(string petId, string displayName, string spriteDir,
            PetGrowthProfile growth = null, PetEventProfile events = null,
            PetExpressionProfile expression = null, PetBehaviorProfile behavior = null,
            PetDialogueProfile dialogue = null, PetSkinDef[] skins = null,
            PetMoodProfile mood = null, string eggDir = null)
        {
            PetId = petId;
            DisplayName = displayName;
            SpriteDir = spriteDir;
            EggDir = eggDir ?? DefaultEggDir;
            Growth = growth ?? DefaultGrowth;       // 构造时一次性合并（GPT 定稿：不做运行时 null 链）
            Events = events ?? DefaultEvents;
            Expression = expression ?? PetExpressionProfile.Empty;
            Behavior = behavior ?? DefaultBehavior;
            Dialogue = dialogue ?? DefaultDialogue;
            Skins = (skins != null && skins.Length > 0) ? skins : DefaultSkins;   // 空数组也回退默认（CurrentSkin 取[0]防越界——GPT P2 启动期校验收拢到构造）
            Mood = mood ?? DefaultMood;
        }
    }

    /// <summary>
    /// 宠物定义注册表（2026-10-29 多宠物接入）：加宠物=All 加一行定义（+素材目录），
    /// 成长/台词/行为逻辑零改动。当前注册两只真实宠物（cupcake/jellyfish）；
    /// 商城/解锁系统上线后在此接解锁数据（调试期全部可见）
    /// </summary>
    public static class PetCatalog
    {
        /// <summary>cupcake 特殊表情帧序（2026-10-30 四皮肤条图重生成定稿：baby_10 帧8傲娇/9流口水；
        /// mature_12 帧8傲娇/9惊讶/10星星眼/11调皮——特殊段按 Unicode 码位序，拼条图.ps1 侧同规则保证一致）</summary>
        private static readonly PetExpressionProfile CupcakeEmotes = new PetExpressionProfile(
            new[] { "傲娇", "流口水" }, new[] { "傲娇", "惊讶", "星星眼", "调皮" });

        /// <summary>jellyfish 特殊表情帧序（2026-10-30 水母素材落地，无分隔符命名批次）：
        /// baby_11 帧8委屈/9流口水/10生气二；mature 系四张 12 帧条图帧序同构
        /// （帧8委屈/9惊讶/10期待/11调皮）——特殊段按 Unicode 码位序，拼条图.ps1 模式C 同规则保证一致</summary>
        private static readonly PetExpressionProfile JellyfishEmotes = new PetExpressionProfile(
            new[] { "委屈", "流口水", "生气二" }, new[] { "委屈", "惊讶", "期待", "调皮" });

        /// <summary>bear 特殊表情帧序（2026-11-01 奥比岛小熊素材落地，无分隔符命名批次）：
        /// baby_8 无特殊表情（纯标准六表）；mature 系四张 10 帧条图帧序同构
        /// （帧8委屈/9期待——码位序 委屈U+59D4&lt;期待U+671F，拼条图.ps1 模式C 同规则保证一致）；
        /// 素材"开心"名已由脚本别名归一为标准词"喜欢"（帧4）</summary>
        private static readonly PetExpressionProfile BearEmotes = new PetExpressionProfile(
            new string[0], new[] { "委屈", "期待" });

        /// <summary>matcha 特殊表情帧序（2026-11-01 抹茶团素材落地，无分隔符命名批次）：
        /// 素材无"呆住"——用户定稿呆住位（帧2）用惊讶图顶替（源目录复制 N惊讶.png→N呆住.png），
        /// 原"惊讶"保留进特殊段帧8（码位序唯一，同水母/蛋糕"mature 有惊讶"惯例，可配台词）；
        /// baby_9/mature_9/三皮肤 9 帧条图帧序同构（帧2=惊讶图占呆住位/帧8=惊讶）</summary>
        private static readonly PetExpressionProfile MatchaEmotes = new PetExpressionProfile(
            new[] { "惊讶" }, new[] { "惊讶" });

        /// <summary>cupcake 试水专属台词（2026-10-29 批次2收尾，2026-10-30 改合并语义+Lv.4 起配专属表情）：
        /// 专属+通用池合并随机、专属 2 倍权重；专属句配本宠专属表情成对设计（傲娇/调皮/星星眼——
        /// 按名查帧，形态表没有自动落空）</summary>
        private static readonly PetDialogueProfile CupcakeDialogue = new PetDialogueProfile(new PetDialogueProfile.LineDef[]
        {
            new PetDialogueProfile.LineDef { trigger = PetDialogue.Trigger.IdleChat, minBond = 1, text = "我是甜品，不是早餐", emote = "傲娇" },
            new PetDialogueProfile.LineDef { trigger = PetDialogue.Trigger.Tap, minBond = 1, text = "别按了，奶油要塌啦", emote = "调皮" },
            new PetDialogueProfile.LineDef { trigger = PetDialogue.Trigger.Checkpoint, minBond = 3, text = "甜过这个存档点", emote = "星星眼" },
        }, 0f, 0f);   // 冷却/时长走默认

        /// <summary>cupcake 皮肤清单（2026-10-29 用户方案：皮肤=同目录条图变体）。
        /// 换装功能=亲密度 Lv.5「老朋友」解锁（SkinSwapLevel——Lv.5 前皮肤列表整体禁用）；
        /// 幼崽装 unlockBond=5 随换装解锁自动拥有；茶杯/草莓=商城购买（2026-10-30 四皮肤素材落地）</summary>
        private static readonly PetSkinDef[] CupcakeSkins =
        {
            new PetSkinDef { name = "原皮", action = "mature", emoteStage = PetGrowth.StageMature },
            new PetSkinDef { name = "幼崽装", action = "baby", emoteStage = PetGrowth.StageBaby, unlockBond = 5 },
            new PetSkinDef { name = "茶杯", action = "mature_茶杯", emoteStage = PetGrowth.StageMature },
            new PetSkinDef { name = "草莓", action = "mature_草莓", emoteStage = PetGrowth.StageMature },
        };
        /// <summary>jellyfish 专属台词（2026-10-30 水母上线，温和治愈系——软萌海洋风；
        /// 表情配对本宠特殊段（期待/调皮/委屈），按名查帧形态表没有自动落空）</summary>
        private static readonly PetDialogueProfile JellyfishDialogue = new PetDialogueProfile(new PetDialogueProfile.LineDef[]
        {
            new PetDialogueProfile.LineDef { trigger = PetDialogue.Trigger.IdleChat, minBond = 1, text = "飘来飘去，好舒服呀", emote = "期待" },
            new PetDialogueProfile.LineDef { trigger = PetDialogue.Trigger.Tap, minBond = 1, text = "轻轻的，别戳破我", emote = "委屈" },
            new PetDialogueProfile.LineDef { trigger = PetDialogue.Trigger.Checkpoint, minBond = 3, text = "跟着你漂真好", emote = "期待" },
            new PetDialogueProfile.LineDef { trigger = PetDialogue.Trigger.PlayerJoin, minBond = 1, text = "一起漂吗", emote = "调皮" },
        }, 0f, 0f);   // 冷却/时长走默认

        /// <summary>jellyfish 皮肤清单（2026-10-30 水母素材落地：万圣节/海盗/阳光沙滩三款商城皮肤，
        /// 条图帧序与原皮同构=共用 mature 表情表；幼崽装同规则 Lv.5 随换装解锁）</summary>
        private static readonly PetSkinDef[] JellyfishSkins =
        {
            new PetSkinDef { name = "原皮", action = "mature", emoteStage = PetGrowth.StageMature },
            new PetSkinDef { name = "幼崽装", action = "baby", emoteStage = PetGrowth.StageBaby, unlockBond = 5 },
            new PetSkinDef { name = "万圣节", action = "mature_万圣节", emoteStage = PetGrowth.StageMature },
            new PetSkinDef { name = "海盗", action = "mature_海盗", emoteStage = PetGrowth.StageMature },
            new PetSkinDef { name = "阳光沙滩", action = "mature_阳光沙滩", emoteStage = PetGrowth.StageMature },
        };

        /// <summary>bear 专属台词（2026-11-01 奥比岛小熊上线，元气热心型——童年怀旧风；
        /// 奥比岛 2008 年页游社区，玩家角色就是小熊"奥比"，台词玩奥比广场/淘宝街地标梗，
        /// "欢迎回到奥比岛"=老玩家最熟悉的问候；表情配对本宠特殊段（期待/委屈）按名查帧自动落空兜底）</summary>
        private static readonly PetDialogueProfile BearDialogue = new PetDialogueProfile(new PetDialogueProfile.LineDef[]
        {
            new PetDialogueProfile.LineDef { trigger = PetDialogue.Trigger.IdleChat, minBond = 1, text = "欢迎回到奥比岛~", emote = "期待" },
            new PetDialogueProfile.LineDef { trigger = PetDialogue.Trigger.Tap, minBond = 1, text = "熊熊也是会生气的哦", emote = "委屈" },
            new PetDialogueProfile.LineDef { trigger = PetDialogue.Trigger.Checkpoint, minBond = 3, text = "这站像奥比广场一样热闹", emote = "期待" },
            new PetDialogueProfile.LineDef { trigger = PetDialogue.Trigger.PlayerJoin, minBond = 1, text = "要一起去淘宝街吗", emote = "期待" },
        }, 0f, 0f);   // 冷却/时长走默认

        /// <summary>bear 皮肤清单（2026-11-01 奥比岛小熊素材落地：红色/黄色/棕色三款商城皮肤，
        /// 条图帧序与原皮同构=共用 mature 表情表；幼崽装同规则 Lv.5 随换装解锁）</summary>
        private static readonly PetSkinDef[] BearSkins =
        {
            new PetSkinDef { name = "原皮", action = "mature", emoteStage = PetGrowth.StageMature },
            new PetSkinDef { name = "幼崽装", action = "baby", emoteStage = PetGrowth.StageBaby, unlockBond = 5 },
            new PetSkinDef { name = "红色小熊", action = "mature_红色", emoteStage = PetGrowth.StageMature },
            new PetSkinDef { name = "黄色小熊", action = "mature_黄色", emoteStage = PetGrowth.StageMature },
            new PetSkinDef { name = "棕色小熊", action = "mature_棕色", emoteStage = PetGrowth.StageMature },
        };

        /// <summary>matcha 专属台词（2026-11-01 抹茶团上线，温吞治愈型——微苦回甘+软糯团子风；
        /// 表情配对：惊讶=本宠唯一特殊表情（帧8），喜欢=标准帧4；按名查帧形态表没有自动落空）</summary>
        private static readonly PetDialogueProfile MatchaDialogue = new PetDialogueProfile(new PetDialogueProfile.LineDef[]
        {
            new PetDialogueProfile.LineDef { trigger = PetDialogue.Trigger.IdleChat, minBond = 1, text = "有点苦？再含一会儿，回味是甜的", emote = "喜欢" },
            new PetDialogueProfile.LineDef { trigger = PetDialogue.Trigger.Tap, minBond = 1, text = "哇！别戳，团子会变形的", emote = "惊讶" },
            new PetDialogueProfile.LineDef { trigger = PetDialogue.Trigger.Checkpoint, minBond = 3, text = "歇口气，回甘的滋味最好", emote = "喜欢" },
            new PetDialogueProfile.LineDef { trigger = PetDialogue.Trigger.PlayerJoin, minBond = 1, text = "新朋友！分你一口甜", emote = "惊讶" },
        }, 0f, 0f);   // 冷却/时长走默认

        /// <summary>matcha 皮肤清单（2026-11-01 抹茶团素材落地：小蜜蜂/小红帽/魔法师三款商城皮肤，
        /// 条图帧序与原皮同构=共用 mature 表情表；幼崽装同规则 Lv.5 随换装解锁）</summary>
        private static readonly PetSkinDef[] MatchaSkins =
        {
            new PetSkinDef { name = "原皮", action = "mature", emoteStage = PetGrowth.StageMature },
            new PetSkinDef { name = "幼崽装", action = "baby", emoteStage = PetGrowth.StageBaby, unlockBond = 5 },
            new PetSkinDef { name = "小蜜蜂", action = "mature_小蜜蜂", emoteStage = PetGrowth.StageMature },
            new PetSkinDef { name = "小红帽", action = "mature_小红帽", emoteStage = PetGrowth.StageMature },
            new PetSkinDef { name = "魔法师", action = "mature_魔法师", emoteStage = PetGrowth.StageMature },
        };

        /// <summary>capybara 专属台词（2026-11-01 卡皮巴拉上线，钝感淡定型——水豚 meme：
        /// 无神呆脸/怎么都无所谓/泡澡/叠叠乐；无特殊表情，配对全用标准六表情——
        /// 呆住=水豚精髓无神脸、睡觉=泡澡打盹；按名查帧自动落空兜底）</summary>
        private static readonly PetDialogueProfile CapybaraDialogue = new PetDialogueProfile(new PetDialogueProfile.LineDef[]
        {
            new PetDialogueProfile.LineDef { trigger = PetDialogue.Trigger.IdleChat, minBond = 1, text = "有事别慌，先泡个澡", emote = "呆住" },
            new PetDialogueProfile.LineDef { trigger = PetDialogue.Trigger.Tap, minBond = 1, text = "随便戳，水豚不生气", emote = "呆住" },
            new PetDialogueProfile.LineDef { trigger = PetDialogue.Trigger.Checkpoint, minBond = 3, text = "又到一站？行吧，都行", emote = "喜欢" },
            new PetDialogueProfile.LineDef { trigger = PetDialogue.Trigger.PlayerJoin, minBond = 1, text = "新朋友？挤挤一起泡", emote = "睡觉" },
        }, 0f, 0f);   // 冷却/时长走默认

        /// <summary>capybara 皮肤清单（2026-11-01 卡皮巴拉素材落地：小骑士团/睡衣/财神爷三款商城皮肤，
        /// 条图帧序与原皮同构=共用 mature 表情表；幼崽装同规则 Lv.5 随换装解锁）</summary>
        private static readonly PetSkinDef[] CapybaraSkins =
        {
            new PetSkinDef { name = "原皮", action = "mature", emoteStage = PetGrowth.StageMature },
            new PetSkinDef { name = "幼崽装", action = "baby", emoteStage = PetGrowth.StageBaby, unlockBond = 5 },
            new PetSkinDef { name = "小骑士团", action = "mature_小骑士团", emoteStage = PetGrowth.StageMature },
            new PetSkinDef { name = "睡衣", action = "mature_睡衣", emoteStage = PetGrowth.StageMature },
            new PetSkinDef { name = "财神爷", action = "mature_财神爷", emoteStage = PetGrowth.StageMature },
        };

        /// <summary>cupcake 心情（乐天型：容易开心难过少——进开心 58/正敏感 1.3/负 0.7；
        /// 低落线 2026-10-31 抬到 44 配合冷落下限 40 能触发——比水母高 2=情绪外露更容易低落）</summary>
        private static readonly PetMoodProfile CupcakeMood = new PetMoodProfile(58f, 48f, 44f, 54f, 1.3f, 0.7f);
        /// <summary>jellyfish 心情（温和治愈系 2026-10-30 用户定稿：比乐天更软——进开心 55 敏感 1.2，
        /// 负敏感 0.6=负面事件心情掉得最慢，配合海洋漂浮气质"怎么都气不起来"；
        /// 低落线 2026-10-31 抬到 42 让冷落下限 40 能触发——比 cupcake 低 2=更淡定更难低落）</summary>
        private static readonly PetMoodProfile JellyfishMood = new PetMoodProfile(55f, 45f, 42f, 52f, 1.2f, 0.6f);
        /// <summary>bear 心情（元气热心型 2026-11-01 设计定稿：三宠中最开朗——进开心 60 最易开心、
        /// 正敏感 1.4 好事放大；低落线 46=三宠最高（热心熊熊最怕被冷落，情绪外露最明显）；
        /// 负敏感 0.8=挨骂不太往心里去；梯度：水母 55 &lt; 蛋糕 58 &lt; 小熊 60 开心一个比一个容易）</summary>
        private static readonly PetMoodProfile BearMood = new PetMoodProfile(60f, 50f, 46f, 56f, 1.4f, 0.8f);
        /// <summary>matcha 心情（温吞治愈型 2026-11-01 设计定稿：四宠中第二沉静——进开心 56 恰在
        /// 水母 55 与蛋糕 58 之间，正敏感 1.25/负 0.65 同档居中；低落线 43 同样居中——
        /// 团子慢性子，情绪来得慢去得也慢；梯度：水母 55 &lt; 抹茶 56 &lt; 蛋糕 58 &lt; 小熊 60）</summary>
        private static readonly PetMoodProfile MatchaMood = new PetMoodProfile(56f, 46f, 43f, 53f, 1.25f, 0.65f);
        /// <summary>capybara 心情（钝感淡定型 2026-11-01 设计定稿：五宠中最钝——进开心 52 最难开心、
        /// 负敏感 0.5 最低=负面事件几乎不当回事（水豚"怎么都无所谓"）；低落线 41=五宠最低仍高于
        /// 冷落下限 40 可触发；正敏感 1.1 同样偏钝；梯度：水豚 52 &lt; 水母 55 &lt; 抹茶 56 &lt; 蛋糕 58 &lt; 小熊 60）</summary>
        private static readonly PetMoodProfile CapybaraMood = new PetMoodProfile(52f, 42f, 41f, 51f, 1.1f, 0.5f);
        /// <summary>kuromi 心情（好胜小恶魔型 2026-11-02 设计定稿：情绪起伏最大——正敏感 1.35/负敏感 0.9
        /// 双高=得意快记仇也快；进开心 57 中偏高（赢一把就哼歌）、低落线 45=偏外露（被冷落马上挂脸）；
        /// 梯度：水豚 52 &lt; 水母 55 &lt; 抹茶 56 &lt; 库洛米 57 &lt; 蛋糕 58 &lt; 小熊 60）</summary>
        private static readonly PetMoodProfile KuromiMood = new PetMoodProfile(57f, 47f, 45f, 55f, 1.35f, 0.9f);

        /// <summary>kuromi 成长曲线（2026-11-02 用户定稿定制）：蛋期降难孵化 400（裂缝分界 240/360
        /// 按默认 600/900 比例）；**幼崽期 1 点即过**（BabyTarget=1——任意一次互动立即进化成熟，
        /// 用户"不要幼崽期"）；亲密度阈值默认 5000 不变。WeightedSum 比例语义自动适配</summary>
        private static readonly PetGrowthProfile KuromiGrowth = new PetGrowthProfile(
            400f, 1f, 240f, 360f,
            new float[] { 0f, 250f, 550f, 900f, 1300f, 1750f, 2250f, 2800f, 3400f, 4000f, 5000f });

        /// <summary>kuromi 专属台词（2026-11-02 库洛米上线，好胜小恶魔型——三丽鸥官方人设：
        /// 好胜心强/爱恶作剧/记仇小本本/和美乐蒂是死对头；无特殊表情（8 标准帧），
        /// 配对全用标准六表情——生气=招牌小恶魔脸）</summary>
        private static readonly PetDialogueProfile KuromiDialogue = new PetDialogueProfile(new PetDialogueProfile.LineDef[]
        {
            new PetDialogueProfile.LineDef { trigger = PetDialogue.Trigger.IdleChat, minBond = 1, text = "哼哼，本小姐今天心情不错", emote = "喜欢" },
            new PetDialogueProfile.LineDef { trigger = PetDialogue.Trigger.Tap, minBond = 1, text = "再戳就把你记进小本本！", emote = "生气" },
            new PetDialogueProfile.LineDef { trigger = PetDialogue.Trigger.Checkpoint, minBond = 3, text = "这点距离，闭着眼也赢给你看", emote = "喜欢" },
            new PetDialogueProfile.LineDef { trigger = PetDialogue.Trigger.PlayerJoin, minBond = 1, text = "新来的？敢不敢和本小姐比一场", emote = "生气" },
        }, 0f, 0f);   // 冷却/时长走默认

        /// <summary>kuromi 皮肤清单（2026-11-02 库洛米素材落地：小香风/甜酷哥特/冬日恋歌/洛丽塔/节日庆典
        /// 五款商城皮肤，条图帧序与原皮同构；**无幼崽装**——本宠 BabyTarget=1 秒过幼崽期，
        /// 无独立幼崽形象（baby 条图=原皮同图占位，孵化到首次互动的短暂窗口显示）</summary>
        private static readonly PetSkinDef[] KuromiSkins =
        {
            new PetSkinDef { name = "原皮", action = "mature", emoteStage = PetGrowth.StageMature },
            new PetSkinDef { name = "小香风", action = "mature_小香风", emoteStage = PetGrowth.StageMature },
            new PetSkinDef { name = "甜酷哥特", action = "mature_甜酷哥特", emoteStage = PetGrowth.StageMature },
            new PetSkinDef { name = "冬日恋歌", action = "mature_冬日恋歌", emoteStage = PetGrowth.StageMature },
            new PetSkinDef { name = "洛丽塔", action = "mature_洛丽塔", emoteStage = PetGrowth.StageMature },
            new PetSkinDef { name = "节日庆典", action = "mature_节日庆典", emoteStage = PetGrowth.StageMature },
        };

        /// <summary>cat 成长曲线（2026-11-02 用户定稿定制）：蛋期标准 1000（裂缝 600/900）；
        /// **幼崽期 1 点即过**（BabyTarget=1——同 kuromi"不要幼崽期"）；亲密度阈值默认 5000</summary>
        private static readonly PetGrowthProfile CatGrowth = new PetGrowthProfile(
            1000f, 1f, 600f, 900f,
            new float[] { 0f, 250f, 550f, 900f, 1300f, 1750f, 2250f, 2800f, 3400f, 4000f, 5000f });

        /// <summary>cat 专属台词（2026-11-02 猫猫上线，傲娇猫系——猫的经典梗：蹭人/踩奶/翻肚皮/
        /// 高冷但偷偷在乎；无特殊表情（8 标准帧），配对全用标准六表情）</summary>
        private static readonly PetDialogueProfile CatDialogue = new PetDialogueProfile(new PetDialogueProfile.LineDef[]
        {
            new PetDialogueProfile.LineDef { trigger = PetDialogue.Trigger.IdleChat, minBond = 1, text = "喵…才不是在等你呢", emote = "生气" },
            new PetDialogueProfile.LineDef { trigger = PetDialogue.Trigger.Tap, minBond = 1, text = "喵！摸这里，就这里", emote = "喜欢" },
            new PetDialogueProfile.LineDef { trigger = PetDialogue.Trigger.Checkpoint, minBond = 3, text = "喵呜~跟着你走果然没错", emote = "喜欢" },
            new PetDialogueProfile.LineDef { trigger = PetDialogue.Trigger.PlayerJoin, minBond = 1, text = "喵？新气味…先观察一下", emote = "疑惑" },
        }, 0f, 0f);   // 冷却/时长走默认

        /// <summary>cat 心情（傲娇猫系 2026-11-02 设计定稿：喜怒无常翻脸快——负敏感 0.95 最高
        /// （记仇小事放大）、正敏感 1.15 中等（开心藏一半）；进开心 54 偏难取悦（高冷）但
        /// 低落线 42 也低（低落很快回弹——猫情绪来得快去得快）；梯度参考六宠既有分布）</summary>
        private static readonly PetMoodProfile CatMood = new PetMoodProfile(54f, 44f, 42f, 52f, 1.15f, 0.95f);

        /// <summary>全部已定义宠物（声明式注册；首个=无存档记录时的默认宠物）</summary>
        public static readonly PetDefinition[] All =
        {
            new PetDefinition("cupcake", "纸杯蛋糕", "pets/cupcake",
                expression: CupcakeEmotes, dialogue: CupcakeDialogue, skins: CupcakeSkins, mood: CupcakeMood),
            new PetDefinition("jellyfish", "水母", "pets/jellyfish",
                expression: JellyfishEmotes, dialogue: JellyfishDialogue, skins: JellyfishSkins, mood: JellyfishMood),
            new PetDefinition("bear", "奥比岛小熊", "pets/bear",
                expression: BearEmotes, dialogue: BearDialogue, skins: BearSkins, mood: BearMood),
            new PetDefinition("matcha", "抹茶团", "pets/matcha",
                expression: MatchaEmotes, dialogue: MatchaDialogue, skins: MatchaSkins, mood: MatchaMood),
            new PetDefinition("capybara", "卡皮巴拉", "pets/capybara",
                dialogue: CapybaraDialogue, skins: CapybaraSkins, mood: CapybaraMood),   // 无特殊表情：expression 缺省 Empty
            new PetDefinition("kuromi", "库洛米", "pets/kuromi",
                growth: KuromiGrowth, dialogue: KuromiDialogue, skins: KuromiSkins, mood: KuromiMood),   // 无特殊表情+定制成长曲线
            new PetDefinition("cat", "猫猫", "pets/cat",
                growth: CatGrowth, dialogue: CatDialogue, mood: CatMood),   // 无皮肤（Skins 缺省 DefaultSkins 仅原皮）+秒过幼崽期
        };

        /// <summary>列表首个（PlayerPrefs 无当前宠记录时的默认）</summary>
        public static PetDefinition First { get { return All[0]; } }

        /// <summary>按 ID 查定义（未注册返回 null；调用方回退 First）</summary>
        public static PetDefinition Find(string petId)
        {
            if (!string.IsNullOrEmpty(petId))
            {
                for (int i = 0; i < All.Length; i++)
                {
                    if (All[i].PetId == petId) return All[i];
                }
            }
            return null;
        }
    }

    /// <summary>
    /// 宠物持久化数据（数据架构三层之二）：每只宠物一份实例。
    /// 计数双数组语义（GPT 六轮定稿）：stageCounts=当前阶段成长计算用（阶段转换清零）；
    /// lifeCounts=终身累计统计用（永不清零，面板"累计 N 次"名副其实）。
    /// 运行时瞬时状态（位置/速度/表情计时/气泡/冷却/连击/孵化中）刻意不在此——瞬时与持久分离
    /// </summary>
    public class PetSaveData
    {
        public int stage;                                 // PetGrowth.StageEgg/Baby/Mature
        public readonly int[] stageCounts = new int[PetGrowth.EventCount];   // 当前阶段计数（成长计算）
        public readonly int[] lifeCounts = new int[PetGrowth.EventCount];    // 终身累计计数（统计显示）
        public float mood = 60f;                           // 心情 0~100
        public float bondExp;                              // 成熟期亲密度累计
        public float debugBoost;                           // 进度偏移点数（亲密度零食蛋/幼崽喂食加成，2026-10-31 转正；X 键调试已删）
        public string skin;                               // 当前装备皮肤动作名（空/null=原皮 mature；仅成熟期显示生效——装备状态属存档非定义）
        public string name;                               // 自定义名（2026-10-30 用户要求卡片内改名；空/null=定义默认名——名字随宠物分档存）
    }

    /// <summary>
    /// 宠物存档管理（数据架构三层之三）：统一读写+默认值+逐字段合法性校验（GPT 六轮：解析成功≠值合法）。
    /// 无前缀键=终身计数，s 前缀=阶段计数（Save 双键全写）。
    /// 多宠物分档见 SaveFileFor（2026-10-29 落地：pets/saves/&lt;petId&gt;.dat 分档互不覆盖；
    /// 2026-10-31 发版前全档改混淆格式，历史明文档无迁移直接作废——宠物系统未上线无历史包袱）
    /// </summary>
    public static class PetSaveManager
    {
        /// <summary>存档文件（2026-10-29 多宠物分档：pets/saves/&lt;petId&gt;.dat，切换宠物互不覆盖；
        /// 2026-10-31 发版前改混淆格式防玩家手改）</summary>
        public static string SaveFileFor(string petId)
        {
            return System.IO.Path.Combine(PetPaths.PetSaveDir, petId + ".dat");
        }

        /// <summary>读档（文件不存在/解密失败/损坏返回默认数据不炸；逐字段校验：非法值单项回默认不丢整档）</summary>
        public static PetSaveData Load(PetDefinition def)
        {
            PetSaveData d = new PetSaveData();
            try
            {
                string text = TryReadSecured(SaveFileFor(def.PetId));
                if (text == null) return d;
                string[] lines = text.Split(new char[] { '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries);
                for (int i = 0; i < lines.Length; i++)
                {
                    string line = lines[i].Trim();
                    if (line.Length == 0 || line.StartsWith("#")) continue;
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string key = line.Substring(0, eq).Trim();
                    string val = line.Substring(eq + 1).Trim();
                    float f;
                    int n;
                    if (d.stage == PetGrowth.StageEgg && key == "stage" && int.TryParse(val, out n))
                        d.stage = Mathf.Clamp(n, PetGrowth.StageEgg, PetGrowth.StageMature); // 手改可直接看 Baby/Mature
                    else if (key == "boost" && ParseFinite(val, out f))
                        d.debugBoost = Mathf.Max(0f, f);
                    else if (key == "mood" && ParseFinite(val, out f))
                        d.mood = Mathf.Clamp(f, 0f, 100f);
                    else if (key == "bondexp" && ParseFinite(val, out f))
                        d.bondExp = Mathf.Clamp(f, 0f, PetGrowth.BondExpMax);   // 越界/非有限值钳回合法区
                    else if (key == "skin" && val.Length > 0 && val.Length <= 40)
                        d.skin = val;   // 皮肤动作名（失效回退在消费点 CurrentSkin——清单删了/换宠自动回原皮）
                    else if (key == "name" && val.Length <= 12)
                        d.name = val.Replace("<", "");   // 自定义名（'='=默认名；过滤 < 防富文本注入——长度兜底SetName已限8）
                    else
                    {
                        // 计数键：s 前缀=阶段计数，无前缀=终身计数（Save 双键全写，两个都认）
                        for (int k = 0; k < d.lifeCounts.Length; k++)
                        {
                            string baseKey = ((PetEventKind)k).ToString().ToLowerInvariant();
                            if (key == "s" + baseKey && int.TryParse(val, out n))
                            {
                                d.stageCounts[k] = Mathf.Max(0, n);
                                break;
                            }
                            if (key == baseKey && int.TryParse(val, out n))
                            {
                                d.lifeCounts[k] = Mathf.Max(0, n);
                                break;
                            }
                        }
                    }
                }
            }
            catch { }
            return d;
        }

        /// <summary>写档（混淆格式：XOR 密钥流+Base64，玩家记事本打开是乱码——2026-10-31 发版前定稿；
        /// 档内仍是 key=value+注释结构，注释留给密文内部无妨）。
        /// 返回写盘结果（2026-10-31 GPT 全量评审 #6）：true=成功；false=失败——
        /// PetGrowth.Save 据此决定是否保留 SaveDirty（失败留脏 3s 节流自动重试，不再误清）</summary>
        public static bool Save(PetDefinition def, PetSaveData d)
        {
            try
            {
                string file = SaveFileFor(def.PetId);
                string dir = Path.GetDirectoryName(file);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
                var sb = new System.Text.StringBuilder();
                sb.AppendLine("# 宠物存档-" + def.PetId + "（混淆格式勿手改，改坏回默认档）");
                sb.AppendLine("# stage: 0=蛋 1=幼崽 2=成熟   boost: 进度偏移点数（亲密度零食）   bondexp: 亲密度经验");
                sb.AppendLine("# 无前缀键=终身累计计数（面板统计），s前缀=当前阶段计数（成长计算，阶段转换清零）");
                sb.AppendLine("stage=" + d.stage);
                sb.AppendLine("boost=" + d.debugBoost.ToString("0.0##", CultureInfo.InvariantCulture));
                sb.AppendLine("mood=" + d.mood.ToString("0.0##", CultureInfo.InvariantCulture));
                sb.AppendLine("bondexp=" + d.bondExp.ToString("0.0##", CultureInfo.InvariantCulture));   // 保小数（Idle 事件 0.5 权重）
                sb.AppendLine("skin=" + (d.skin ?? ""));   // 皮肤动作名（空=原皮 mature）
                sb.AppendLine("name=" + (d.name ?? ""));   // 自定义名（空=定义默认名——2026-10-30 卡片内改名）
                for (int k = 0; k < d.lifeCounts.Length; k++)
                {
                    string baseKey = ((PetEventKind)k).ToString().ToLowerInvariant();
                    sb.AppendLine(baseKey + "=" + d.lifeCounts[k]);
                    sb.AppendLine("s" + baseKey + "=" + d.stageCounts[k]);
                }
                AtomicWriteSecured(file, sb.ToString());
                return true;
            }
            catch { return false; }
        }

        /// <summary>存档混淆密钥（static readonly+运行时拼接防反编译直读——同 SKILL 字符串防泄露规范；
        /// 2026-10-31 发版前定稿：XOR 密钥流+Base64，防普通玩家记事本手改，不防逆向高手）</summary>
        private static readonly string ObfKey = string.Concat("hm", "-", "pet", "save", "2610");

        /// <summary>混淆原子写（宠物档/玩家档案共用）：明文 UTF8 → XOR 密钥流 → Base64 落盘。
        /// 原子性继承 AtomicWriteText 语义（.tmp 中转+File.Replace，写入中断不截断原档）</summary>
        public static void AtomicWriteSecured(string file, string content)
        {
            AtomicWriteText(file, Convert.ToBase64String(Obfuscate(content)));
        }

        /// <summary>混淆读（与 AtomicWriteSecured 互逆）：文件不存在/解不开/首字符校验不过返回 null。
        /// 首字符 '#' 校验=快速识别密钥不符或文件被改（档内首行恒为 # 注释）</summary>
        public static string TryReadSecured(string file)
        {
            try
            {
                if (!File.Exists(file)) return null;
                byte[] raw = Convert.FromBase64String(File.ReadAllText(file).Trim());
                byte[] key = System.Text.Encoding.UTF8.GetBytes(ObfKey);
                for (int i = 0; i < raw.Length; i++) raw[i] = (byte)(raw[i] ^ key[i % key.Length]);
                string text = System.Text.Encoding.UTF8.GetString(raw);
                return text.Length > 0 && text[0] == '#' ? text : null;
            }
            catch { return null; }
        }

        /// <summary>XOR 密钥流混淆（与 TryReadSecured 内解密互逆）</summary>
        private static byte[] Obfuscate(string content)
        {
            byte[] raw = System.Text.Encoding.UTF8.GetBytes(content);
            byte[] key = System.Text.Encoding.UTF8.GetBytes(ObfKey);
            for (int i = 0; i < raw.Length; i++) raw[i] = (byte)(raw[i] ^ key[i % key.Length]);
            return raw;
        }

        /// <summary>原子写文本（2026-10-30 GPT 审查 P1）：先写 .tmp 成功后替换正式文件——
        /// 写入途中进程异常/磁盘错误只丢临时文件，原档不截断（File.Replace Windows 原子替换，无备份）。
        /// 2026-10-31 起对外入口=AtomicWriteSecured（混淆层），本方法退居其内层实现</summary>
        public static void AtomicWriteText(string file, string content)
        {
            string tmp = file + ".tmp";
            File.WriteAllText(tmp, content);
            if (File.Exists(file)) File.Replace(tmp, file, null);
            else File.Move(tmp, file);
        }

        /// <summary>只读自定义名（宠物页列表非当前宠显示名用——不整档解析；无档/无名/超长返回 null=默认名）。
        /// 调用点仅列表缓存重建（当前宠切换/改名时），IO 稀疏零 GC 红线无虞</summary>
        public static string ReadNameOnly(string petId)
        {
            try
            {
                string text = TryReadSecured(SaveFileFor(petId));
                if (text == null) return null;
                string[] lines = text.Split(new char[] { '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries);
                for (int i = 0; i < lines.Length; i++)
                {
                    string line = lines[i].Trim();
                    if (line.Length == 0 || line[0] == '#') continue;
                    if (!line.StartsWith("name=")) continue;
                    string val = line.Substring(5).Trim().Replace("<", "");
                    return val.Length > 0 && val.Length <= 12 ? val : null;
                }
            }
            catch { }
            return null;
        }

        /// <summary>解析并拒绝 NaN/无穷（float.TryParse 能解析出这些非法值，必须显式挡——同 Pet2D.ApplyTuning 原则）</summary>
        private static bool ParseFinite(string val, out float f)
        {
            return float.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out f)
                && !float.IsNaN(f) && !float.IsInfinity(f);
        }
    }
}
