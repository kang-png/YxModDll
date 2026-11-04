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
    [System.Reflection.Obfuscation(Exclude = true, Feature = "renaming", ApplyToMembers = true)]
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
        public static PetGrowthProfile DefaultGrowth => PetManifest.Current.Defaults.Growth;
        public static PetEventProfile DefaultEvents => PetManifest.Current.Defaults.Events;
        public static PetBehaviorProfile DefaultBehavior => PetManifest.Current.Defaults.Behavior;
        public static PetDialogueProfile DefaultDialogue => PetManifest.Current.Defaults.Dialogue;
        public static PetSkinDef[] DefaultSkins => PetManifest.Current.Defaults.Skins;
        public static PetMoodProfile DefaultMood => PetManifest.Current.Defaults.Mood;
        public static string DefaultEggDir => PetManifest.Current.Defaults.EggDir;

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
        public static PetDefinition[] All => PetManifest.Current.Pets;
        public static PetDefinition First => Find(PetManifest.Current.Rules.DefaultPetId);
        public static PetDefinition Find(string petId) => Array.Find(All, item => item.PetId == petId);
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
