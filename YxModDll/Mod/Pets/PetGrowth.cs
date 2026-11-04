// Adapted with permission from Haoren-x/testdify ef55f41, HumanMod/PetGrowth.cs.
using System;
using Multiplayer;
using UnityEngine;

namespace YxModDll.Mod.Pets
{
    /// <summary>
    /// 宠物养成事件类型（2026-10-28 定稿事件表；各游戏功能触发点一行 Notify 接入，
    /// 调研结论见设计规划.md 第三节）：桌宠交互 3 种 + 游戏事件 5 种。
    /// </summary>
    [System.Reflection.Obfuscation(Exclude = true, Feature = "renaming", ApplyToMembers = true)]
    public enum PetEventKind
    {
        Tap,        // 桌宠点按
        Shake,      // 桌宠拖拽（松手未达甩飞速）
        Throw,      // 桌宠甩飞（松手达速）
        OverSpeed,  // 玩家超速（SpeedRateDisplay 20 帧平均采集，速度窗口 100~200）
        Checkpoint, // 本地玩家触发存档点（结算面板编号前进+归因）
        Respawn,    // 本地玩家重生（Ctrl+F / 死亡）
        PlayerJoin, // 有玩家进房（进房检测分支）
        Idle,       // 本地玩家挂机（PetSystem 1Hz 判定）
    }

    /// <summary>
    /// 宠物事件中心：现有功能触发点插一行 Notify 即接入（零轮询零复制，用户拍板方案）。
    /// 接入点清单（都在 mod 已有代码的既有分支处）：
    /// - OverSpeed：SpeedRateDisplay.CalculateSpeed 20 帧平均处（2026-11-01 定稿回迁——
    ///   Update 已提为无条件运行+PetSystem.Awake 常驻创建，面板关闭照常触发，不复制采样链）
    /// - Checkpoint：LevelSettlementUI.UpdateTracking 编号前进+归因本地
    /// - Respawn：UI.Update Ctrl+F 入口 + PetEvents_Game_Patch（Game.Fall 死亡，主机侧）
    /// - PlayerJoin：Host_Func.HumanUpdate 进房检测分支（welcomedPlayerIds，非本地玩家）
    /// - Idle：PetSystem 1Hz 挂机判定（照搬 CheckHangup isIdle 判定式）
    /// - Tap/Shake/Throw：Pet2D 交互松手处
    /// </summary>
    public static class PetEvents
    {
        public static void Notify(PetEventKind kind)
        {
            PetGrowth.OnEvent(kind);
        }
    }

    /// <summary>
    /// 宠物成长规则（数据架构重构后=静态门面，2026-10-28 GPT 五轮四件套落地）：
    /// - 持久数据全部在 PetSaveData 实例（PetModel.cs），本类持"当前宠物"的 Def+Data 做规则运算
    /// - 对外 API 与重构前逐签名一致（PetPanelUI/Pet2D/PetDialogue/PetSystem 零改动）
    /// - 运行时派生状态（冷却/连击/孵化就绪/孵化中）留本类不入存档——瞬时与持久分离
    /// - 孵化目标 300 权重点≈10~20 分钟；进度满 → 手动孵化按钮 → Pet2D 播 crack → Baby
    /// </summary>
    public static class PetGrowth
    {
        /// <summary>PetStage：0=Egg 1=Baby 2=Mature（唯一权威枚举，素材/目录同号）</summary>
        public const int StageEgg = 0, StageBaby = 1, StageMature = 2;
        /// <summary>事件类型数（GPT 六轮：Cfg/计数/冷却数组统一引用，加事件不漏同步）</summary>
        public const int EventCount = 8;

        /// <summary>孵化目标（批次1 个体化：随宠物成长曲线走；调用点均在 EnsureLoaded 后）</summary>
        private static float HatchTarget { get { return def.Growth.HatchTarget; } }
        /// <summary>点按连击进入"生气"的次数（1~4 随机表情，≥5 生气）</summary>
        private const int TapAngryCombo = 5;

        // ---- 事件表（批次1 个体化：迁 PetEventProfile，随 PetDefinition 走；默认表=PetDefinition.DefaultEvents） ----
        // 结构体与 8 条规则的定义见 PetModel.cs（含 maxShare 占比封顶列——封顶=占比×阶段目标）；调用点均在 EnsureLoaded 后
        private static PetEventProfile.EventCfg[] Cfg { get { return def.Events.Cfg; } }

        /// <summary>幼崽期成长目标（批次1 个体化：随宠物成长曲线走；调用点均在 EnsureLoaded 后）</summary>
        private static float BabyTarget { get { return def.Growth.BabyTarget; } }

        // ---- 亲密度等级（成熟期第二进度层；阈值表语义 GPT 四轮定稿） ----
        /// <summary>亲密度阈值表（批次1 个体化：随宠物成长曲线走；调用点均在 EnsureLoaded 后）</summary>
        private static float[] BondThresholds { get { return def.Growth.BondThresholds; } }
        /// <summary>亲密度经验上限（=当前宠物阈值表末项；存档校验/封顶统一引用，GPT 六轮）</summary>
        public static float BondExpMax { get { return def.Growth.BondExpMax; } }

        // ---- 当前宠物（数据架构：定义+持久数据实例；运行时状态留静态不入存档） ----
        private static PetDefinition def;
        private static PetSaveData data;
        private static readonly float[] lastTime = new float[EventCount]; // 冷却记录（运行时，不入存档）
        /// <summary>玩家最近真实互动时间（2026-10-31 GPT 评审 #4：心情回归专用计时，与事件冷却 lastTime[]
        /// 分离——原复用冷却记录三宗罪：启动/切宠预置 -100000=心情立即下滑无 30s 宽限、挂机 Idle 事件
        /// 每 60s 刷新记录=回归被周期性暂停。现 Init/ActivatePet 设当前时间，非 Idle 事件刷新，Idle 不算互动）</summary>
        private static float lastMoodActivityTime;
        private static int tapCombo;                            // 点按连击（运行时）
        private static float tapComboTime;                      // 连击窗口（运行时）
        private static bool hatchReady;                         // 蛋进度满=孵化就绪（运行时派生：进度满即重建，不入存档）
        private static bool hatchInProgress;                    // 破壳动画播放中（运行时，生命周期 EggGrowing→Ready→Hatching→Baby 单向）

        // 冷却记录预置大负数（GPT 评审 P0-1）：默认 0 会吞掉启动后的首次事件——
        // 启动早期 unscaledTime < cooldown 时（如挂机 60s 冷却）首事件被判"冷却中"丢弃
        static PetGrowth()
        {
            for (int i = 0; i < lastTime.Length; i++) lastTime[i] = -100000f;
        }

        /// <summary>玩家级当前宠物记录键（2026-10-29 多宠接入：切宠 ActivatePet 写，Init 读——无信息量 PlayerPrefs key 保持 const）</summary>
        private const string CurrentPetKey = "YxMod_PetCurrentId";

        /// <summary>初始化（PetSystem.Start 调；幂等）：按玩家级当前宠记录加载定义+持久数据。
        /// 多宠物接入：PlayerPrefs 记录当前宠，无记录=列表首个（cupcake）</summary>
        public static void Init()
        {
            if (data != null) return;   // 幂等
            def = PetCatalog.Find(SteamScopedPrefs.GetStringForAccount(CurrentPetKey, PetPaths.Account));
            if (def == null) def = PetCatalog.First;   // 无记录/未注册=首个
            data = PetSaveManager.Load(def);
            lastMoodActivityTime = Time.unscaledTime;   // 心情活动计时从启动起算（30s 宽限，GPT 评审 #4）
            // 启动心情重置 60（2026-10-31 用户定稿"开游戏自动变 60"）：冷落回归持续落盘，退出时
            // 停在 40 的低值不该跨会话继承——每次进游戏宠物精神饱满从平常值起步（60 对两只宠
            // 都不触发开心 55/58 也不触发低落 42/44 的安全值）；置脏随 3s 节流落盘，OnDestroy 兜底
            data.mood = 60f;
            SaveDirty = true;
        }

        /// <summary>当前宠物定义（显示名/素材目录；PetSystem.InitAssets/PetPanelUI 用）</summary>
        public static PetDefinition Def
        {
            get { EnsureLoaded(); return def; }
        }

        /// <summary>显示名（2026-10-30 用户要求卡片内改名：自定义名优先，空=定义默认名——名字随宠物分档存）</summary>
        public static string DisplayName
        {
            get { EnsureLoaded(); return string.IsNullOrEmpty(data.name) ? def.DisplayName : data.name; }
        }

        /// <summary>改自定义名（PetPanelUI 卡片改名入口）：''=恢复默认名；去首尾空白+过滤'&lt;'
        /// （富文本注入）+截断 8 字；立即落盘（改名低频，不等 OnDestroy 统一落）</summary>
        public static void SetName(string name)
        {
            try
            {
                EnsureLoaded();
                string v = (name ?? "").Trim().Replace("<", "");
                if (v.Length > 8) v = v.Substring(0, 8);
                data.name = v.Length > 0 ? v : null;
                Save();
                PetChannel.Publish();   // 联机同步（2026-10-30）：改名即广播（名字随脚边宠显示）
            }
            catch { }
        }

        /// <summary>
        /// 切换宠物（PetPanelUI 宠物页列表调用；GPT 七步）：保存旧宠→清运行时临时态→
        /// 取新定义→读独立存档→记录玩家级当前宠→重载素材+同步显示。
        /// 面板每帧读公共 API 无需通知 UI；调用点在 OnGUI，IO 卡顿=素材重载一次性（蛋期4图+本宠2图，可忽略）
        /// </summary>
        public static void ActivatePet(string petId)
        {
            try
            {
                EnsureLoaded();
                PetDefinition newDef = PetCatalog.Find(petId);
                if (newDef == null || newDef == def) return;
                if (!PetEconomy.OwnsPet(petId) || !PetResources.HasPetAssets(newDef)) return;   // 所有权校验（GPT P1：注册≠拥有——商城上线后未购宠不可切）
                PetSaveManager.Save(def, data);   // 1. 旧宠持久数据落盘
                // 2. 清运行时临时态（GPT：切换必须清，防新宠继承旧宠气泡/冷却/连击/破壳）
                for (int i = 0; i < lastTime.Length; i++) lastTime[i] = -100000f;   // 事件冷却复位（防吞新宠首事件）
                lastMoodActivityTime = Time.unscaledTime;   // 心情活动计时同样从切宠起算（新宠享 30s 宽限，GPT 评审 #4）
                tapCombo = 0;
                hatchReady = false;
                hatchInProgress = false;   // 破壳中切换=中断（显式操作，回新档状态）
                moodState = -1;             // 心情三态重算（新宠迟滞阈值不同——按进入阈值重建）
                PetDialogue.Reset();       // 旧宠气泡/发言冷却清空
                def = newDef;                              // 3. 新定义
                data = PetSaveManager.Load(def);           // 4. 独立存档（互不覆盖）
                // 切宠心情同样重置 60（2026-10-31 用户要求，同 Init 启动重置语义）：
                // 新宠上次挂机滑落的残值不继承——每只宠被切到时都从平常值精神饱满起步
                data.mood = 60f;
                SaveDirty = true;
                SteamScopedPrefs.SetStringForAccount(CurrentPetKey, PetPaths.Account, petId);   // 玩家级当前宠
                SteamScopedPrefs.Save();
                Pet2D pet = CurrentPet;
                if (pet != null)
                {
                    pet.InitAssets(def);   // 5. 重载素材+Emotes 注入（内部清瞬态+中断破壳）
                    SyncToPet();           // 6. 按新档阶段同步显示
                }
                PetHostUI.ValidateMode();
                PetChannel.Publish();   // 联机同步（2026-10-30）：切宠即广播（新宠蛋/低等级自动 pet off 清旧）
                // 7. UI：面板每帧读公共 API 自动刷新，无需通知
            }
            catch { }
        }

        /// <summary>
        /// 云端恢复后重载当前宠（PetCloudSync 调）：与 ActivatePet 同构但不切宠、不落旧档——
        /// 磁盘档刚被云端内容覆盖，重读替换内存实例即可（若走 ActivatePet 落旧档会把云端恢复的
        /// 文件又覆盖回去）。运行时态清空/心情重置 60/素材重扫/孵化就绪重建（SyncToPet 内）/
        /// 联机广播语义全部对齐 ActivatePet
        /// </summary>
        internal static void RebindCatalog()
        {
            if (data == null) return;
            PetDefinition next = PetCatalog.Find(def.PetId);
            if (next != null) def = next;
            else { Save(); def = PetCatalog.First; data = PetSaveManager.Load(def); }
            moodState = -1;
            PetHostUI.ValidateMode();
        }

        public static void ReloadCurrent()
        {
            try
            {
                EnsureLoaded();
                for (int i = 0; i < lastTime.Length; i++) lastTime[i] = -100000f;   // 事件冷却复位
                lastMoodActivityTime = Time.unscaledTime;
                tapCombo = 0;
                hatchReady = false;
                hatchInProgress = false;
                moodState = -1;
                PetDialogue.Reset();
                data = PetSaveManager.Load(def);   // 重读刚被云端覆盖的分档
                data.mood = 60f;                   // 同 ActivatePet/Init 起步语义：恢复即精神饱满
                SaveDirty = true;
                Pet2D pet = CurrentPet;
                if (pet != null)
                {
                    pet.InitAssets(def);
                    SyncToPet();   // 阶段显示同步+蛋期孵化就绪标记重建
                }
                PetChannel.Publish();   // 恢复可能改了皮肤/名字：广播刷新别人端形象
            }
            catch { }
        }

        /// <summary>
        /// 当前装备皮肤（消费点统一回退：存档 skin 未注册/换宠残留/为空 → 清单[0]原皮——
        /// 装备状态永远拿合法项不炸；Pet2D.EnterGrownStage 成熟分支读它拼待机动作名）
        /// </summary>
        public static PetSkinDef CurrentSkin
        {
            get
            {
                EnsureLoaded();
                if (!string.IsNullOrEmpty(data.skin))
                {
                    PetSkinDef[] skins = def.Skins;
                    for (int i = 0; i < skins.Length; i++)
                    {
                        if (skins[i].action == data.skin) return skins[i];
                    }
                }
                return def.Skins[0];   // 失效回退原皮（清单[0]）
            }
        }

        /// <summary>换装功能解锁等级（2026-10-29 用户决策：自由换皮肤=亲密度 Lv.5「老朋友」真奖励——
        /// Lv.5 前皮肤列表整体禁用，杜绝"买了皮肤却穿不上"；BondLevel 非成熟期恒 0=蛋/幼崽期天然锁定）</summary>
        public static int SkinSwapLevel => PetManifest.Current.Rules.SkinSwapLevel;

        /// <summary>联机同步解锁等级（2026-10-30 用户改定后移 Lv.6=换装 Lv.5 的后一档——
        /// Lv.5 穿上新衣、Lv.6 带出门见人，叙事递进；非成熟期亲密度恒 0=蛋/幼崽天然不显示，
        /// 用户"蛋期不显示"顺带全覆盖）</summary>
        public static int PetSyncLevel => PetManifest.Current.Rules.PetSyncLevel;

        /// <summary>台词表演解锁等级（2026-10-30 用户方案A）：专属台词开始配专属表情——Lv.4"学会用表情说话"，
        /// 表情名按本宠表查帧，本宠没有该表情自动无效化（line.emote 与 ShowEmote 双侧容错）</summary>
        public static int EmoteTalkLevel => PetManifest.Current.Rules.EmoteTalkLevel;

        /// <summary>心情可视化解锁等级（2026-10-30 用户方案C）：挂机 30s+ 无人互动时心情外露——
        /// 开心态偶发"星星眼"/低落态偶发"哭泣"（1Hz 轮询 2% 概率，表情名查表缺了自动落空）</summary>
        public static int MoodEmoteLevel => PetManifest.Current.Rules.MoodEmoteLevel;

        /// <summary>冷落回归下限（2026-10-31 用户定稿）：挂机 30s+ 无互动心情一路下滑到 40 停——
        /// 低落线已同步抬高（cupcake 44 / jellyfish 42，均高于下限，回归停在 39.8~40.1 稳定
        /// 触发低落不卡边界）；长时间冷落可看到低落态（哭泣外露/行为安静/心情条变红），
        /// 恢复靠互动加分与零食 +20，回来哄几秒就回暖。原基准 60（挂机只缓和不惩罚）已废；
        /// 想要更温和把此值调回 50~60（需 ≥ 低落线才不触发）</summary>
        private static float LonelinessFloor => PetManifest.Current.Rules.LonelinessFloor;

        /// <summary>连击彩蛋解锁等级（2026-10-30 用户方案B）：连点第 6 下起触发本宠标志性表情
        /// （=该阶段特殊表情表末位，cupcake=调皮）替代生气循环——探索型奖励</summary>
        public static int ComboEmoteLevel => PetManifest.Current.Rules.ComboEmoteLevel;

        /// <summary>
        /// 装备皮肤（PetPanelUI 皮肤列表调用；用户方案：换皮=换成熟期待机动作名零素材重载）。
        /// 换装门槛（Lv.5）最先检查；素材缺失不记录+回 false（条图画好丢目录自动索引，再点生效）
        /// </summary>
        public static bool EquipSkin(string action)
        {
            try
            {
                EnsureLoaded();
                if (PetGrowth.BondLevel < SkinSwapLevel) return false;   // 换装功能门槛（Lv.5 前 UI 已整体禁用，此处防其他调用方）
                bool found = false;
                for (int i = 0; i < def.Skins.Length; i++)
                {
                    if (def.Skins[i].action == action) { found = true; break; }
                }
                if (!found) return false;   // 未注册皮肤（不炸，UI 列表全注册项正常不达）
                if (!PetEconomy.OwnsSkin(def.PetId, action)) return false;   // 所有权校验（GPT P1 三条件：注册+拥有+素材——装备侧）
                Pet2D pet = CurrentPet;
                if (pet != null && !pet.HasAction(action)) return false;   // 条图未部署：不记录（画好后重点生效）
                if (data.skin == action) return true;   // 已装备：幂等
                data.skin = action;
                PetSaveManager.Save(def, data);
                if (pet != null && data.stage == StageMature)
                {
                    pet.EnterGrownStage(StageMature);   // 成熟期立即换外观（内部按 CurrentSkin 拼动作名+切表情表）
                }
                PetChannel.Publish();   // 联机同步（2026-10-30）：换皮即广播新外观
                return true;
            }
            catch { return false; }
        }

        /// <summary>当前阶段（PetStage 枚举）</summary>
        public static int CurrentStage { get { EnsureLoaded(); return data.stage; } }
        /// <summary>蛋孵化就绪（进度满，等玩家点面板"孵化"按钮；懒加载统一——GPT 六轮：公开接口先保证初始化再返回）</summary>
        public static bool HatchReady { get { EnsureLoaded(); return hatchReady; } }
        /// <summary>心情 0~100（局内单条：互动涨/挂机降，面板显示+驱动点按表情倾向）</summary>
        public static float Mood { get { EnsureLoaded(); return data.mood; } }
        /// <summary>当前宠三态（迟滞判定防边界跳；PetMoodProfile 阈值 per-pet——cupcake 乐天 58 即开心/jellyfish 温和 55 即开心）</summary>
        private static int moodState = -1;   // PetMoodState；-1=未算哨兵（首次访问/换宠时按进入阈值重建）
        /// <summary>心情三态（只读；Low/Normal/Happy——表情倾向/行为倍率/迷你条颜色三消费点统一数据源）</summary>
        public static PetMoodState MoodState
        {
            get
            {
                EnsureLoaded();
                if (moodState < 0)
                {
                    PetMoodProfile mp = def.Mood;
                    moodState = (int)(data.mood >= mp.HappyEnter ? PetMoodState.Happy
                        : (data.mood <= mp.LowEnter ? PetMoodState.Low : PetMoodState.Normal));
                }
                return (PetMoodState)moodState;
            }
        }

        /// <summary>心情变化后迟滞重算（进入只从平常判定、退出看当前态——58↔59 边界不跳）</summary>
        private static void RecalcMoodState()
        {
            if (moodState < 0) { PetMoodState s = MoodState; return; }   // 未初始化先按进入阈值建态
            PetMoodProfile mp = def.Mood;
            switch ((PetMoodState)moodState)
            {
                case PetMoodState.Happy:
                    if (data.mood <= mp.HappyExit) moodState = (int)PetMoodState.Normal;
                    break;
                case PetMoodState.Low:
                    if (data.mood >= mp.LowExit) moodState = (int)PetMoodState.Normal;
                    break;
                default:
                    if (data.mood >= mp.HappyEnter) moodState = (int)PetMoodState.Happy;
                    else if (data.mood <= mp.LowEnter) moodState = (int)PetMoodState.Low;
                    break;
            }
        }

        /// <summary>
        /// 心情回归（PetSystem 挂机 1Hz 轮询顺带调，零新增轮询）：距最近事件 30s+ 时心情向冷落下限
        /// LonelinessFloor（40）靠拢（每秒 0.1 双向，2026-10-31 用户调慢一倍）——"冷落可低落"：
        /// 长时间不理会滑进低落态（低落线 cupcake 44/jellyfish 42 高于下限稳定触发；哭泣外露/行为安静），
        /// 回来互动几秒哄回暖（零食+20 最快）；60 起滑 ~2.7 分钟进低落、到底 ~3.3 分钟；
        /// 高于下限时同速率下滑（喂到 90 放着不管 ~8 分钟滑到底）
        /// </summary>
        public static void MoodRecoverTick()
        {
            try
            {
                EnsureLoaded();
                // 30s 无真实互动才回归（2026-10-31 GPT 评审 #4：改用独立心情活动计时——
                // 原遍历 lastTime[] 复用冷却记录，挂机 Idle 事件每 60s 刷新导致回归被周期性暂停）
                if (Time.unscaledTime - lastMoodActivityTime < 30f) return;
                // 心情可视化（2026-10-30 等级奖励 Lv.7，用户方案C）：挂机 30s+ 无人互动时心情外露——
                // 开心/低落各配表情（2026-10-30 改 per-pet：PetMoodProfile.HappyEmote/LowEmote，
                // 默认星星眼/哭泣，未来宠可写自己的任意表情名；1Hz 轮询 4%≈每 25s 一次
                // （2026-10-31 用户反馈"绝大部分时间是默认表情"：2%→4% 调频、时长 1.6→3.2 加长）；
                // 本宠表没有该表情自动落空；ShowPetEmote 内部物理态/休闲中自动无效化不打断）
                if (BondLevel >= MoodEmoteLevel && UnityEngine.Random.value < 0.04f)
                {
                    PetMoodState ms = MoodState;
                    if (ms == PetMoodState.Happy) ShowPetEmote(def.Mood.HappyEmote, 3.2f);
                    else if (ms == PetMoodState.Low) ShowPetEmote(def.Mood.LowEmote, 3.2f);
                }
                float d = LonelinessFloor - data.mood;
                if (Mathf.Abs(d) < 0.1f) return;                 // 已在下限
                data.mood += Mathf.Clamp(d, -0.1f, 0.1f);
                RecalcMoodState();
                SaveDirty = true;   // 心情回归也置脏（2026-10-30）：随 3s 节流落盘——原注释"不落盘等下次事件"改为脏标记兜底，崩溃少丢心情
            }
            catch { }
        }
        /// <summary>阶段计数加权和+进度偏移（调用前 EnsureLoaded）。
        /// 防刷分两层：冷却防短时刷；占比封顶防长期刷——单事件封顶=maxShare×当前阶段目标
        /// （2026-10-30 用户方案"比例语义"+定稿覆盖面 60%：蛋/幼崽目标不同但难度比例绝对一致，
        /// 蛋 1000 封顶合计 1670、幼崽 2000 封顶合计 3340——都只需用到六成事件光谱（约 3~4 类）攒满；
        /// 单刷一类永远孵不满/长不大。成熟期不走此函数——亲密度直接加 weight 不占封顶。
        /// 零食进度偏移（debugBoost，X 键调试已删 2026-10-31）不封顶）</summary>
        private static float WeightedSum()
        {
            PetEventProfile.EventCfg[] cfg = def.Events.Cfg;
            float target = data.stage == StageEgg ? HatchTarget : BabyTarget;   // 当前阶段目标（蛋=孵化/幼崽=成长）
            float sum = data.debugBoost;
            for (int i = 0; i < data.stageCounts.Length && i < cfg.Length; i++)
            {
                sum += Mathf.Min(data.stageCounts[i] * cfg[i].weight, cfg[i].maxShare * target);
            }
            return sum;
        }
        /// <summary>孵化进度 0~1（蛋期；阶段计数加权和+调试偏移 ÷ 孵化目标）</summary>
        public static float HatchProgress
        {
            get
            {
                EnsureLoaded();
                return Mathf.Clamp01(WeightedSum() / HatchTarget);
            }
        }
        /// <summary>当前阶段进度 0~1（蛋=孵化 / 幼崽=成长 / 成熟=亲密度当前级内；面板进度条统一数据源）</summary>
        public static float StageProgress
        {
            get
            {
                if (CurrentStage == StageMature) return BondProgress;
                if (CurrentStage == StageEgg) return HatchProgress;
                EnsureLoaded();
                return Mathf.Clamp01(WeightedSum() / BabyTarget);
            }
        }
        /// <summary>亲密度等级 1~10（成熟期有效）。阈值表语义（GPT 四轮统一）：
        /// Thresholds[n]=升入 Lv.(n+1) 的经验值——80 升 Lv.2、180 升 Lv.3…1720 升 Lv.10、2100 满级。
        /// 即 Lv.n 的区间=[Thresholds[n-1], Thresholds[n])，等级/进度/称号/满级/奖励提示全用这一套定义</summary>
        public static int BondLevel
        {
            get
            {
                if (CurrentStage != StageMature) return 0;
                EnsureLoaded();
                for (int lv = BondThresholds.Length - 1; lv >= 2; lv--)
                {
                    if (data.bondExp >= BondThresholds[lv - 1]) return lv;
                }
                return 1;
            }
        }
        /// <summary>亲密度当前级内进度 0~1（Lv.1=[0,80) 从 0 可见；Lv.10=[1720,2100] 渐进满级）</summary>
        public static float BondProgress
        {
            get
            {
                if (CurrentStage != StageMature) return 0f;
                EnsureLoaded();
                int lv = BondLevel;
                float lo = BondThresholds[lv - 1], hi = BondThresholds[lv];
                return Mathf.Clamp01((data.bondExp - lo) / Mathf.Max(1f, hi - lo));
            }
        }
        /// <summary>亲密度是否满级（bondExp 达 2100；Lv.10 进场不算满——最后一级仍可增长）</summary>
        public static bool BondMaxed
        {
            get { return CurrentStage == StageMature && data.bondExp >= BondExpMax; }
        }
        /// <summary>终身累计事件计数（PetEventKind 下标；面板"累计 N 次"统计用，阶段转换不清零；
        /// 成长计算用 data.stageCounts——双数组语义 GPT 六轮定稿；越界返回 0 不炸）</summary>
        public static int GetEventCount(int kind)
        {
            EnsureLoaded();
            if (kind < 0 || kind >= data.lifeCounts.Length) return 0;   // 枚举强转/未来扩展防越界（GPT 评审 P1）
            return data.lifeCounts[kind];
        }

        /// <summary>事件入口（PetEvents.Notify 转发）：冷却→计数→心情→亲密度→台词→存档→表情→进度/进化检查</summary>
        public static void OnEvent(PetEventKind kind)
        {
            try
            {
                EnsureLoaded();
                int k = (int)kind;
                if (k < 0 || k >= Cfg.Length) return;   // 枚举强转/未来扩展防越界（GPT 评审 P1，越界静默忽略）
                float now = Time.unscaledTime;
                if (now - lastTime[k] < Cfg[k].cooldown) return;
                lastTime[k] = now;
                if (kind != PetEventKind.Idle) lastMoodActivityTime = now;   // 真实互动刷新心情计时（Idle=系统事件不算，GPT 评审 #4）
                data.stageCounts[k]++;   // 阶段计数（成长计算，阶段转换清零）
                data.lifeCounts[k]++;    // 终身计数（面板累计统计，永不清零——GPT 六轮双数组语义）
                // 心情变化乘敏感度（per-pet 性格：cupcake 乐天 1.3 / jellyfish 温和 1.2）+迟滞状态重算
                float moodSens = Cfg[k].mood >= 0f ? def.Mood.PositiveSensitivity : def.Mood.NegativeSensitivity;
                data.mood = Mathf.Clamp(data.mood + Cfg[k].mood * moodSens, 0f, 100f);
                RecalcMoodState();
                if (data.stage == StageMature && data.bondExp < BondExpMax)
                {
                    int prevLv = BondLevel;
                    // 成熟期顺手积累亲密度（复用权重/冷却防刷）；Mathf.Min 写入即封顶（GPT 五轮：最后一次事件不许超 2100）
                    data.bondExp = Mathf.Min(data.bondExp + Cfg[k].weight, BondExpMax);
                    if (BondLevel > prevLv)
                    {
                        PetDialogue.Say(PetDialogue.Trigger.LevelUp, true);   // 升级祝贺（绕过全局冷却，升级瞬间必说）
                        // 联机不随升级自动广播（2026-10-30 用户改定）：跨过 Lv.6 解锁线只解锁设置页开关，
                        // 广播全靠玩家手动开联机显示/后续动作触发
                    }
                    else if (data.bondExp >= BondExpMax)
                    {
                        // 首次满级庆祝：外层已保证进入时未满级，加完达上限即首次（GPT 六轮：wasMaxed 冗余变量已删）
                        PetDialogue.Say(PetDialogue.Trigger.Maxed, true);
                    }
                }

                // 事件台词回应（成熟期才会命中台词表；全局冷却内自动落空不刷屏）。
                // 返回值=本次台词是否摆了配对表情（2026-10-31 GPT 评审 #5：Say 直接返回替代原
                // ConsumePairedEmote 全局标志——原标志跨调用残留：闲聊摆的表情会吞掉下次点击的连击生气）
                bool saidWithEmote = false;
                switch (kind)
                {
                    case PetEventKind.Tap: saidWithEmote = PetDialogue.Say(PetDialogue.Trigger.Tap); break;
                    case PetEventKind.Checkpoint: saidWithEmote = PetDialogue.Say(PetDialogue.Trigger.Checkpoint); break;
                    case PetEventKind.Respawn: saidWithEmote = PetDialogue.Say(PetDialogue.Trigger.Respawn); break;
                    case PetEventKind.PlayerJoin: saidWithEmote = PetDialogue.Say(PetDialogue.Trigger.PlayerJoin); break;   // 联机宠物不做进房重播（2026-10-30 用户改定对齐大头语义）
                    case PetEventKind.Idle: PetDialogue.Say(PetDialogue.Trigger.HangIdle); break;   // 挂机台词=系统事件，不参与表情让位
                }

                // 点按连击：1~4 次随机呆住/疑惑，≥5 生气（Lv.8+ 第 6 下起变标志性表情彩蛋，见下方 Tap 表情段）
                if (kind == PetEventKind.Tap)
                {
                    tapCombo = (now - tapComboTime < 3f) ? tapCombo + 1 : 1;
                    tapComboTime = now;
                }
                else if (kind != PetEventKind.Idle)
                {
                    tapCombo = 0; // 其他事件打断连击
                }

                SaveDirty = true;   // 高频事件路径只置脏（2026-10-30 GPT 审查 P1）：PetSystem.Update 节流 3s 统一落——原逐次全量写盘，点按 0.5s 冷却也是高频写伤盘

                // 表情（绑定制，Pet2D 未初始化/物理态中自动无效化，不炸）。
                // 台词表演优先（2026-10-30 GPT 审查 P2 6.3）：本事件台词若已摆配对表情（Lv.4+专属句），
                // 事件默认表情/连击表情整段让位——防"星星眼刚摆出就被'喜欢'覆盖"，奖励才稳定呈现
                //（saidWithEmote 已由上方台词 switch 直接接收）
                if (!saidWithEmote)
                {
                    // Tap 独立分支（2026-10-31 GPT 评审：Tap 与通用事件表情分离——防未来某宠给 Tap
                    // 配了 emote 时"事件表情先覆盖、保持逻辑又想让位"互相矛盾；Tap 表情全走连击/保持/随机）
                    if (kind == PetEventKind.Tap)
                    {
                        // 连击彩蛋（2026-10-30 等级奖励 Lv.8，用户方案B）：Lv.8+ 连点第 6 下起触发本宠
                        // 标志性表情（=该阶段特殊表情表末位，cupcake=调皮）替代生气循环——连点有惊喜
                        if (tapCombo >= TapAngryCombo + 1 && BondLevel >= ComboEmoteLevel)
                        {
                            string[] spEgg = def.Expression.EmotesFor(data.stage);
                            if (spEgg.Length > 0) ShowPetEmote(spEgg[spEgg.Length - 1], 3.2f);   // 彩蛋优先
                            else ShowPetEmote("生气", 3f);   // 本宠该阶段无特殊表情回退生气
                        }
                        else if (tapCombo >= TapAngryCombo) ShowPetEmote("生气", 3f);   // 连击生气优先（GPT：情绪不打断明确反馈）
                        // 保持当前表情（2026-10-31 GPT 评审改稿）：表情显示中再点→不换脸、不重置倒计时
                        //（原 Max 刷计时版本连续点击表情永不消失），原始计时自然走完；连点满 5 下仍走上方生气升级
                        else if (CurrentPet != null && CurrentPet.TryKeepCurrentEmote()) { }
                        else if (MoodState == PetMoodState.Low) ShowPetEmote(UnityEngine.Random.value < 0.5f ? "哭泣" : "生气", 2.6f); // 低落：往坏情绪偏（特殊表情多正面，低落不混入——三态迟滞判定）
                        else
                        {
                            // 特殊表情池混入（2026-10-29 多宠接入基础触发：心情好时 30% 从当前宠该阶段特殊表情随机——
                            // 傲娇/流口水/星星眼终于能被看到；完整 SpecialEmoteRule 规则条目随行为批次做）
                            string[] sp = def.Expression.EmotesFor(data.stage);
                            if (sp.Length > 0 && UnityEngine.Random.value < 0.3f)
                                ShowPetEmote(sp[UnityEngine.Random.Range(0, sp.Length)], 3f);
                            else if (MoodState == PetMoodState.Happy) ShowPetEmote("喜欢", 2.6f);   // 开心：往好情绪偏
                            else ShowPetEmote(UnityEngine.Random.value < 0.5f ? "呆住" : "疑惑", 2.6f);
                        }
                    }
                    else if (Cfg[k].emote != null)
                    {
                        // 超速专属随机（2026-11-02 用户要求）：30% 呆住（人飞太快宠物看傻了），
                        // 70% 原配置疑惑——事件表配置不动的条件下就地分流
                        if (kind == PetEventKind.OverSpeed)
                            ShowPetEmote(UnityEngine.Random.value < 0.3f ? "呆住" : Cfg[k].emote, 3.2f);
                        else ShowPetEmote(Cfg[k].emote, 3.2f);   // 非 Tap：事件配置绑定表情
                    }
                }

                // 进度检查：蛋期喂三态+孵化就绪；幼崽期满 → 进化成熟
                ApplyProgress();
                PetEconomy.OnGameEvent(kind);   // 徽记产出（商城第一版：甩飞+1/存档点+3，独立经济冷却——与成长防刷分开）
            }
            catch { }
        }

        /// <summary>进度应用（OnEvent/FeedBond 共用）：蛋期喂 Pet2D 三态+就绪等按钮；幼崽期满 → 进化成熟（EnterGrownStage 切素材）</summary>
        private static void ApplyProgress()
        {
            Pet2D pet = CurrentPet;
            if (pet == null) return;
            if (data.stage == StageEgg)
            {
                float p = HatchProgress;
                pet.ApplyHatchProgress(p);
                if (p >= 1f && !hatchInProgress) hatchReady = true;   // 破壳中事件不再重亮就绪标记（GPT 评审 P1）
            }
            else if (data.stage == StageBaby)
            {
                if (StageProgress >= 1f)
                {
                    data.stage = StageMature;
                    PetSaveManager.Save(def, data);
                    pet.EnterGrownStage(StageMature);   // mature 素材缺失保持当前条图不炸
                }
            }
        }

        /// <summary>孵化按钮入口（PetPanelUI 首页调用）：就绪状态下手动触发破壳；幂等——Hatching 中重复点击无效。
        /// 2026-10-31 消耗品扩展：孵化需消耗一个孵化器具（没库存不孵化+提示商城有售；
        /// 消耗在进入孵化状态前落盘确认，写盘失败回滚=本次不孵化）</summary>
        public static void TriggerHatch()
        {
            try
            {
                EnsureLoaded();   // 懒加载统一（GPT 六轮：公开入口先保证初始化再查业务条件）
                if (data.stage != StageEgg || !hatchReady || hatchInProgress) return;
                Pet2D pet = CurrentPet;
                if (pet == null) return;   // 空宠物先退出不消耗就绪状态（GPT 三轮 P2：防残留无法完成的 Hatching）
                if (!PetEconomy.TryConsumeIncubator())
                {
                    PetHostUI.Print(PetHostUI.Private("孵化需要孵化器具（商城消耗品区有售）"));
                    return;
                }
                hatchReady = false;
                hatchInProgress = true;
                pet.Hatch();
            }
            catch { }
        }

        /// <summary>孵化完成回调（Pet2D.Hatch 破壳动画播完时调）：进入幼崽期，阶段计数清零重新攒成长（终身计数保留）</summary>
        public static void OnHatched()
        {
            EnsureLoaded();
            data.stage = StageBaby;
            hatchReady = false;       // 阶段转换收尾统一清理（GPT 三轮 P1：不依赖调用方是否经过 TriggerHatch 入口）
            hatchInProgress = false;   // 生命周期归位：Hatching → Baby（GPT 评审 P1 统一清理）
            for (int i = 0; i < data.stageCounts.Length; i++) data.stageCounts[i] = 0;   // 只清阶段计数，lifeCounts 终身累计保留（GPT 六轮）
            data.debugBoost = 0f;          // 调试偏移不跨期残留（GPT 评审 P1：调试加成按阶段独立）
            PetSaveManager.Save(def, data);
        }

        /// <summary>
        /// 启动同步（PetSystem.Start 在 InitAssets 后调用）：按存档阶段把 Pet2D 初始化到正确显示。
        /// 不调会踩坑：目录无 idle 素材时 PetAnim 的 current=字典序首个（crack），
        /// Pet2D 启动又无播放调用 → 表现为"开屏自播一遍破壳动画停在尾帧"。
        /// 蛋期=按进度切三态（进度已满=就绪等按钮，不自动破壳——手动孵化用户决策）；成长期=直接显示对应条图
        /// </summary>
        public static void SyncToPet()
        {
            try
            {
                EnsureLoaded();
                Pet2D pet = CurrentPet;
                if (pet == null) return;
                if (data.stage == StageEgg)
                {
                    // 无论进度是否已满都先同步蛋外观（GPT 评审 P0-2）：满进度分支漏同步时
                    // stageIndex 停在 0 未初始化，重启会显示 fallback 条图（crack 自播同族问题）
                    float p = HatchProgress;
                    pet.ApplyHatchProgress(p);
                    hatchReady = p >= 1f; // 上次进度已满：就绪等孵化按钮（外观=大裂缝三态）
                }
                else
                {
                    pet.EnterGrownStage(data.stage);
                }
            }
            catch { }
        }

        private static Pet2D CurrentPet
        {
            get { return PetSystem.instance != null ? PetSystem.instance.Pet : null; }
        }

        /// <summary>表情触发统一入口（2026-10-30 改 public：PetDialogue 台词表演 A 方案复用；
        /// Pet2D 未初始化/物理态中自动无效化，不炸）</summary>
        public static void ShowPetEmote(string emote, float dur)
        {
            PetChannel.Emote(emote, dur);
            Pet2D pet = CurrentPet;
            if (pet != null) pet.ShowEmote(emote, dur);
        }

        /// <summary>当前宠动作素材是否已加载（PetPanelUI 皮肤购买预检——素材未部署不收钱，GPT P1 购买前验证）</summary>
        public static bool PetHasAction(string action)
        {
            try
            {
                Pet2D pet = CurrentPet;
                return pet != null && pet.HasAction(action);
            }
            catch { return false; }
        }

        /// <summary>持久数据落盘（PetSystem.OnDestroy 退出钩子调+节流定时器调——GPT P2：挂机回归不落盘的兜底；幂等可随时调）。
        /// 成长数据脏标记（2026-10-30 GPT 审查 P1 修复）：高频事件路径不再逐次全量写盘——
        /// 置脏后由 PetSystem.Update 节流 3s 统一落（OnDestroy 兜底）；关键节点
        /// （切宠/改名/换皮/阶段转换/孵化/喂食）仍即时写不经过脏标记</summary>
        public static bool SaveDirty { get; private set; }

        public static void Save()
        {
            try
            {
                EnsureLoaded();
                // 写盘成功才清脏（2026-10-31 GPT 评审 #6：原 PetSaveManager.Save 返回 void，
                // 写盘失败也清 SaveDirty=注释声称"失败留脏重试"从未成立；现在失败保留脏标 3s 节流自动重试）
                if (PetSaveManager.Save(def, data)) SaveDirty = false;
            }
            catch { }
        }

        /// <summary>当前装备皮肤动作名原始值（不回退；商城首建档案迁移用——免费期装备的皮肤自动转已拥有）</summary>
        public static string EquippedSkinId
        {
            get { EnsureLoaded(); return data.skin; }
        }

        /// <summary>喂食心情（商城零食：PetEconomy.UseSnack 调）：clamp 0~100+迟滞重算+立即落盘</summary>
        public static void FeedMood(float amount)
        {
            try
            {
                EnsureLoaded();
                if (amount <= 0f) return;
                data.mood = Mathf.Clamp(data.mood + amount, 0f, 100f);
                RecalcMoodState();
                PetSaveManager.Save(def, data);
            }
            catch { }
        }

        /// <summary>喂食进度（商城亲密度零食：PetEconomy.UseBondSnack 调，2026-10-31 用户要求全阶段生效，
        /// 200 徽记=+200 点 1:1）：
        /// 成熟期=亲密度 +200（封顶写入；升级播报/首次满级庆祝与 OnEvent 同语义——花钱买的进度同样有仪式感）；
        /// 蛋期=孵化进度 +200（喂 debugBoost 偏移——不占事件封顶、OnHatched 清零不跨期；目标 1000 即 20%）；
        /// 幼崽期=成长进度 +200（同偏移；目标 2000 即 10%，满格 ApplyProgress 自动进化成熟）。
        /// 蛋期就绪/破壳中不可喂（再喂纯浪费——OnHatched 会清偏移）；此处兜底再挡，调用方已置灰</summary>
        public static void FeedBond(float amount)
        {
            try
            {
                EnsureLoaded();
                if (amount <= 0f) return;
                if (data.stage == StageMature)
                {
                    if (data.bondExp >= BondExpMax) return;
                    int prevLv = BondLevel;
                    data.bondExp = Mathf.Min(data.bondExp + amount, BondExpMax);
                    if (BondLevel > prevLv)
                    {
                        PetDialogue.Say(PetDialogue.Trigger.LevelUp, true);
                    }
                    else if (data.bondExp >= BondExpMax)
                    {
                        PetDialogue.Say(PetDialogue.Trigger.Maxed, true);
                    }
                    PetSaveManager.Save(def, data);
                }
                else
                {
                    // 蛋/幼崽：进度偏移直加，ApplyProgress 联动蛋三态/就绪标记/进化
                    if (data.stage == StageEgg && (hatchReady || hatchInProgress)) return;
                    if (data.stage != StageEgg && StageProgress >= 1f) return;   // 幼崽已满（理论不停留，保守挡）
                    data.debugBoost += amount;
                    PetSaveManager.Save(def, data);
                    ApplyProgress();
                }
            }
            catch { }
        }

        /// <summary>破壳动画播放中（公开只读——UseBondSnack/面板置灰判断"蛋期喂进度是否白喂"）</summary>
        public static bool Hatching
        {
            get { return hatchInProgress; }
        }

        /// <summary>懒加载兜底（Init 前被事件/面板提前调用时自初始化）</summary>
        private static void EnsureLoaded()
        {
            if (data != null) return;
            Init();
        }
    }
}
