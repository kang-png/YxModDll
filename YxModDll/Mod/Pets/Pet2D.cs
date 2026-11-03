// Adapted with permission from Haoren-x/testdify fd14ae9, HumanMod/Pet2D.cs.
using System;
using System.IO;
using UnityEngine;

namespace YxModDll.Mod.Pets
{
    /// <summary>
    /// 2D 桌宠本体（Pet2D）：物理/交互/行为协调，纯数学运动 + IMGUI 绘制，零游戏对象依赖。
    /// 由 PetSystem 窗口（完整窗口/全屏散养两视图）驱动，显示区矩形传入后自绘自交互。
    ///
    /// 架构（设计规划.md 落地版）：
    /// - 动作层（PetAnim.cs）：动作索引+播放器（Play("happy")/循环/一次性回调/
    ///   缺失回退/轮廓按动作缓存）——素材即插即用，加图零改码
    /// - 行为协调（本文件）：物理状态挂动作优先级——拖拽/甩飞/眩晕（高，随物理态）、
    ///   受惊/开心短反应（中，一次性播完回状态动作）、待机（低兜底）；
    ///   切动作不重置物理（pos/vel/碰撞保持，GPT 点评红线）
    /// - 运动模拟：Update() 里按 unscaledDeltaTime 步进（OnGUI 同帧多次执行，
    ///   禁止在绘制路径累加时间/位移——3D 时代已趟过的坑）
    /// - 程序特效栈：squash/stretch 纯改绘制参数可叠加零素材；碰撞体=当前动作
    ///   的 alpha 椭圆（撞地压Y撞墙压X 是世界轴语义，不受自转影响）
    /// - 素材：BepInEx/pets/ 下条图（动作名_帧数.png）；开发期占位
    ///   加载 _dev/（正式版换 pets/<宠物>/<阶段>/ 目录，链路一致）
    /// </summary>
    public class Pet2D
    {
        // ---- 调参（8 个核心手感外置 A_手感参数.txt，设置页滑条/手改文件同源；交互判定 2 个仍内置） ----
        public static float Gravity = 1500f;        // px/s²（显示区像素系）
        public static float BounceFactor = 0.55f;   // 边界反弹速度保留
        public static float FloorFriction = 6f;     // 落地水平摩擦（速度/秒衰减系数）
        public static float AirDamping = 0.3f;      // 空气阻尼（飞行中每秒损耗比例）
        public static float StopSpeed = 60f;        // 低于此速度视为停稳
        public static float DizzyTime = 1.2f;       // 碰撞后眩晕时长（速度够大才触发）
        public static float DizzyMinImpact = 500f;  // 触发眩晕的最小撞速
        public static float PetBaseH = 220f;        // 宠物固定绘制高度（像素）：窗口/全屏大小一致
        private const float DragClickThreshold = 6f;  // 按下→松开位移超过此值=拖拽，否则=点按
        private const float DragSquashMax = 0.35f;    // 拖拽拉伸上限（比例）
        /// <summary>手感参数被滑条修改待写盘（PetSystem 1s 节流调 SaveTuning）</summary>
        public static bool TuningDirty;

        /// <summary>写盘（2026-10-30 起转发 PetEconomy.Save——手感 8 键随玩家档案统一落盘；
        /// 滑条 dirty 由 PetSystem 1s 节流调用；手改档案文件重启生效）</summary>
        public static void SaveTuning()
        {
            PetEconomy.Save();
        }

        /// <summary>恢复默认手感（设置页"恢复默认"按钮；写盘立即生效）</summary>
        public static void ResetTuning()
        {
            Gravity = 1500f;
            BounceFactor = 0.55f;
            FloorFriction = 6f;
            AirDamping = 0.3f;
            StopSpeed = 60f;
            DizzyTime = 1.2f;
            DizzyMinImpact = 500f;
            PetBaseH = 220f;
            SaveTuning();
        }

        /// <summary>手感键应用（玩家档案读档/旧文件迁移共用；公开供 PetEconomy.EnsureLoaded 调——
        /// 键不认识自忽略，NaN/无穷拒绝，逐参数 clamp）</summary>
        public static void ApplyTuning(string key, float v)
        {
            // 文件手改入口统一校验（GPT 评审 P1）：NaN/无穷拒绝，逐参数合法范围 clamp——
            // 负重力/超高弹性/超大尺寸会把物理模拟调进异常状态
            if (float.IsNaN(v) || float.IsInfinity(v)) return;
            switch (key)
            {
                case "gravity": Gravity = Mathf.Clamp(v, 100f, 8000f); break;
                case "bounce": BounceFactor = Mathf.Clamp(v, 0.05f, 0.95f); break;
                case "friction": FloorFriction = Mathf.Clamp(v, 0f, 20f); break;
                case "airdamping": AirDamping = Mathf.Clamp(v, 0f, 1f); break;
                case "stopspeed": StopSpeed = Mathf.Clamp(v, 0f, 300f); break;
                case "dizzytime": DizzyTime = Mathf.Clamp(v, 0.1f, 5f); break;
                case "dizzyimpact": DizzyMinImpact = Mathf.Clamp(v, 100f, 2000f); break;
                case "size": PetBaseH = Mathf.Clamp(v, 120f, 240f); break; // 120~240 与设置页滑条一致（GPT 三轮：文件/滑条范围必须同源）
            }
        }

        // ---- 运行状态 ----
        private enum PetState { Idle, Dragged, Flying, Dizzy }

        private PetState state = PetState.Idle;
        private Vector2 pos;            // 宠物不透明区中心（显示区局部坐标）
        private Vector2 vel;            // px/s
        private float spin;             // 甩飞旋转角（度）
        private float spinVel;          // 甩飞角速度（度/s）
        private Vector2 dragStartPos;   // 按下时鼠标位置（区分点按/拖拽）
        private Vector2 lastMousePos;   // 上一帧鼠标位置（算拖拽速度）
        private Vector2 dragVelSmooth;  // 平滑后的拖拽速度（松手抛射初速）
        private int dragControlId;      // 宠物自己的拖拽控件 ID（破壳期只释放自己持有的 hotControl，不误伤其他 GUI）
        private float stateTimer;       // 当前状态计时
        private float idlePhase;        // 待机浮动相位
        private float blinkTimer;       // 点按受惊抖动计时
        private int releasedFrames;    // 拖拽中鼠标未按住的连续帧数（≥2=MouseUp 事件丢失，兜底松手）

        // ---- 眨眼（前2帧=睁/闭眼设计：常驻第0帧，随机间隔闪到第1帧） ----
        private float blinkGapTimer = 3f;   // 距下次眨眼的间隔（每次随机 2.2~4.5s）
        private float blinkHoldTimer;       // 闭眼中剩余时长（0.12s 一闪）

        // ---- 待机行为调度器（成熟期前段：溜达/休闲动作/闲聊三选一；2026-10-29 行为批次改读 PetBehaviorProfile） ----
        private bool casualPlaying;           // 休闲动作播放中（挡表情打断/防眨眼钉帧干扰）
        private float casualTimer = 60f;      // 距下次行为的倒计时（Profile 间隔随机；Lv.2 起约减半）
        private bool wandering;               // 自主溜达中（走向随机目标点）
        private Vector2 wanderTarget;         // 溜达目标（Float=XY 任意方向；Ground=贴地横走只用 x）
        private float walkPhase;              // 溜达步伐相位（程序弹跳/轻晃表现，零素材可见）
        /// <summary>当前宠行为表（InitAssets 注入；默认表兜底永不 null——移动模式/避让/概率/间隔/休闲池）</summary>
        private PetBehaviorProfile behavior = PetDefinition.DefaultBehavior;
        /// <summary>全屏散养模式（PetSystem 每帧设置；AvoidCenter 中央避让只在此模式生效——窗口不挡玩家视野）</summary>
        public bool fullscreenMode;
        /// <summary>九宫格去中央的八格 gx/gy 对照表（AvoidCenter 采样用；static 防每帧分配）</summary>
        private static readonly int[] AvoidCells = { 0, 0, 1, 0, 2, 0, 0, 1, 2, 1, 0, 2, 1, 2, 2, 2 };

        // ---- 表情（帧2+按 EmoteOrder 顺序：呆住/哭泣/喜欢/生气/疑惑/睡觉） ----
        private int emoteFrame = -1;        // >=0 表情帧显示中
        private float emoteTimer;           // 表情剩余时长

        // ---- 成长阶段 ----
        private int stageIndex = 0;         // 蛋三态（1完整蛋/2小裂缝/3大裂缝；0=未初始化——启动 SyncToPet 必切，防 fallback 条图自播）
        private string baseAction = "stage1"; // 待机基础动作（蛋三态 stageN；破壳后 baby/mature）
        private bool hatching;             // 破壳动画播放中（防重复触发）
        private float hatchWobble;         // 蛋摇摆幅度倍率（0~1 随孵化进度增大）
        /// <summary>当前宠特殊表情表（2026-10-29 多宠接入：切成长阶段时按形态注入 PetAnim，帧位 8+ 查帧用）</summary>
        private PetExpressionProfile expression = PetExpressionProfile.Empty;

        // ---- 特效参数 ----
        private float squash;           // 压扁量（0~1，回弹用衰减正弦）
        private float squashVel;         // 压扁速度（果冻振荡用）

        // ---- 素材（动作索引+播放全在 PetAnim） ----
        private readonly PetAnim anim = new PetAnim();
        private int lastAreaW, lastAreaH; // 上帧显示区尺寸（检测变化重摆位置）
        private string statusText = "加载素材…";

        // ---- 台词气泡外观（2026-10-31 对齐气泡聊天：圆角九宫格+同背景色——算法/颜色直接复用
        //      ChatBubbleManager，仅纹理实例各持一份：HideAndDontSave 由持有方各自销毁，共享会悬空） ----
        /// <summary>圆角矩形纹理（懒建一次，ChatBubbleManager.CreateRoundedRectTexture 生成）</summary>
        private Texture2D bubbleTex;
        /// <summary>九宫格拉伸样式（border=CORNER_RADIUS 四角不拉伸，任意尺寸圆角恒锐利）</summary>
        private GUIStyle bubbleStyle;
        /// <summary>气泡文字样式（白字居中富文本——对齐气泡聊天观感，替代默认 label 黑字左对齐；懒建一次）</summary>
        private GUIStyle bubbleLabelStyle;
        /// <summary>气泡背景兜底色（ChatBubbleManager 未初始化时用——与气泡聊天默认 #660099 40% 同款）</summary>
        private static readonly Color BubbleBgFallback = new Color(0.4f, 0f, 0.6f, 0.4f);

        /// <summary>状态信息（PetSystem 窗口标题用）</summary>
        public string StatusText { get { return statusText; } }

        /// <summary>当前蛋三态（1完整蛋/2小裂缝/3大裂缝；破壳后=0）——面板只读显示用</summary>
        public int EggVisualStage { get { return stageIndex; } }
        /// <summary>破壳动画播放中（最高动作优先级：物理暂停+交互锁+动画锁，GPT 评审 P0-1）</summary>
        public bool IsHatching { get { return hatching; } }
        /// <summary>动作素材是否已加载（PetGrowth.EquipSkin 皮肤条图部署检查用）</summary>
        public bool HasAction(string action) { return anim.HasAction(action); }
        public void Dispose() { ResetPhysicsState(); anim.Dispose(); }

        /// <summary>
        /// 初始化素材索引（PetSystem.Start / PetGrowth.ActivatePet 调用，目录来自 PetDefinition——多宠接入）：
        /// 蛋期共用目录（EggDir）+ 本宠条图目录（SpriteDir）两段加载；
        /// 按存档阶段注入该形态特殊表情表；素材重载后瞬态复位（切换宠物时旧宠破壳/溜达/表情不残留）
        /// </summary>
        public void InitAssets(PetDefinition def)
        {
            try
            {
                string root = PetPaths.BepInExRoot;
                anim.LoadDir(Path.Combine(root, def.EggDir));               // 蛋期壳全宠共用
                anim.LoadDir(Path.Combine(root, def.SpriteDir), true);       // 本宠条图（追加段不销毁）
                expression = def.Expression;
                behavior = def.Behavior;   // 行为表注入（移动模式/避让/概率/间隔/休闲池）
                anim.SetEmotes(def.Expression.EmotesFor(PetGrowth.CurrentStage));
                ClearTransientActionState();
                ResetPhysicsState();   // 物理态归位（2026-10-30 GPT 审查 P1）：飞行/拖拽中切宠不继承旧宠速度
                hatching = false;   // 切换宠物中断破壳=回新档状态（显式操作）
                statusText = anim.LoadStatus;
            }
            catch (Exception ex)
            {
                statusText = "素材异常: " + ex.Message;
            }
        }

        /// <summary>
        /// 行为协调：按当前物理状态播放对应动作素材。
        /// 专属动作（drag/fly/dizzy）缺失时：当前是循环基础条图则保持（物理反馈靠程序特效）；
        /// 当前是一次性动作（被打断的休闲/庆祝等）则切回基础条图——防停在播完的一次性尾帧（GPT 四轮 P1）
        /// </summary>
        private void PlayStateAction()
        {
            if (hatching) return; // 破壳动画最高优先级，任何状态切换不得覆盖（GPT 评审 P0-1）
            string prevAction = anim.CurrentAction;
            string aux = null;
            switch (state)
            {
                case PetState.Dragged: aux = "drag"; break;
                case PetState.Flying: aux = "fly"; break;
                case PetState.Dizzy: aux = "dizzy"; break;
            }
            if (aux != null)
            {
                if (anim.HasAction(aux))
                {
                    anim.Play(aux, null, true);
                }
                else if (!anim.CurrentIsLoop)
                {
                    anim.Play(baseAction, null, true); // 物理素材缺失且当前是一次性动作：回基础条图兜底
                }
                // aux 缺失且当前已是循环基础条图：保持（原设计，物理反馈靠程序特效）
            }
            else
            {
                anim.Play(baseAction, null, true); // 阶段素材缺失也保持（不回退首个）
            }
            // 条图真被切换（未来 drag/fly/dizzy 专属素材落地）=表情帧号作废（帧位在新条图语义不同，
            // 防旧表情帧号 Hold 钉错帧）；同条图 no-op 切换不打断显示中的表情（2026-10-31 硬性播完配套）
            if (anim.CurrentAction != prevAction)
            {
                emoteFrame = -1;
                emoteTimer = 0f;
            }
        }

        /// <summary>清一次性动作/表情的瞬态状态（GPT 四轮 P1）：孵化/破壳完成/阶段切换统一调用，
        /// 防 casualPlaying 残留导致休闲调度永久锁死+表情被挡（打哈欠/庆祝等将来同用此口）</summary>
        private void ClearTransientActionState()
        {
            casualPlaying = false;
            wandering = false;      // 溜达同属瞬态：孵化/进化/物理打断统一定格
            anim.CancelOneShot();   // 取消旧一次性回调（GPT 五轮 P1）：keepIfMissing 保持当前条图时旧回调仍挂着，阶段切换后再触发会误改状态
            emoteFrame = -1;
            emoteTimer = 0f;
            blinkHoldTimer = 0f;
        }

        /// <summary>切宠/重载素材时物理态归位（2026-10-30 GPT 审查 P1 修复）：ClearTransientActionState
        /// 只清动作不清物理——飞行/眩晕/拖拽中切宠，新宠会继承旧宠速度旋转继续飞。
        /// 位置刻意保留（舞台相对位不重置，切宠视觉连续）；专用入口不并入 Clear（物理打断/破壳/阶段切换
        /// 那些调用方不该清物理）</summary>
        public void ResetPhysicsState()
        {
            if (state == PetState.Dragged && GUIUtility.hotControl == dragControlId)
            {
                GUIUtility.hotControl = 0;   // 拖拽中切宠：释放本宠持有的输入锁（旧 hotControl 悬空会吞后续鼠标事件）
            }
            state = PetState.Idle;
            vel = Vector2.zero;
            spin = 0f;
            spinVel = 0f;
            releasedFrames = 0;
            squash = 0f;       // 果冻形变/速度残留一并归零
            squashVel = 0f;
        }

        /// <summary>
        /// 显示表情帧（呆住/哭泣/喜欢/生气/疑惑/睡觉）：
        /// 当前条图有该表情帧则冻结显示 duration 秒，到时回睁眼帧并重置眨眼间隔；
        /// 物理状态切换（拖拽/甩飞）会经 PlayStateAction 顺带打断表情
        /// </summary>
        public void ShowEmote(string emoteName, float duration)
        {
            // 表情只限待机显示（GPT 评审 P0-3）：物理态条图帧 2+ 不是表情帧位（如 crack 中段），
            // 误 Hold 会把动作钉在非表情帧；破壳/休闲动作中同样锁表情防动画被打断
            if (hatching || casualPlaying || state != PetState.Idle) return;
            int f;
            if (anim.TryGetEmoteFrame(emoteName, out f))
            {
                emoteFrame = f;
                emoteTimer = duration;
                blinkHoldTimer = 0f;
                anim.Hold(f);
            }
        }

        /// <summary>保持当前表情（2026-10-31 GPT 评审改稿：原 TryExtendEmote 用 Max 刷倒计时，
        /// 配 0.5s 点按冷却=连续点击表情永不消失）：表情显示中再点按→不换脸、不重置倒计时，
        /// 只重钉帧（点按入口先跑了 PlayStateAction 解冻重播基础条图，这里重新钉住表情帧）；
        /// 原始计时自然走完由 Tick 到期回收。返回 true=调用方跳过新表情 roll；
        /// 无表情/已过期返回 false 走正常 roll。连击升级（生气/彩蛋）不经此口，由调用方分支直接覆盖</summary>
        public bool TryKeepCurrentEmote()
        {
            if (emoteFrame < 0 || emoteTimer <= 0f) return false;
            if (hatching || casualPlaying || state != PetState.Idle) return false;   // 防御：非待机不硬钉（与 ShowEmote 同门）
            blinkHoldTimer = 0f;
            anim.Hold(emoteFrame);
            return true;
        }

        /// <summary>设置成长阶段（切换基础动作素材）</summary>
        private void SetStage(int idx)
        {
            stageIndex = idx;
            baseAction = "stage" + idx;
            anim.Play(baseAction, null, true);
            anim.Hold(0);   // 切条图后立即钉住睁眼帧（Play 会解除冻结，不钉会整条轮播一遍）
            emoteFrame = -1;   // 表情帧号随条图作废
            blinkHoldTimer = 0f;
            blinkGapTimer = UnityEngine.Random.Range(2.2f, 4.5f);
            statusText = "阶段" + idx + "(" + anim.CurrentAction + ")";
        }

        // ---- 蛋期孵化（PetGrowth 驱动；2026-10-28 孵化闭环） ----

        /// <summary>
        /// 蛋期进度应用（PetGrowth 每次事件后调）：区间自动切蛋三态 + 摇摆幅度随进度增大。
        /// 三态=素材表现不算成长阶段（PetStage 只在破壳时 Egg→Baby）
        /// </summary>
        public void ApplyHatchProgress(float p)
        {
            hatchWobble = Mathf.Clamp01(p);
            if (hatching) return; // 破壳动画中冻结三态
            // 蛋三态绝对值分界（2026-10-29 用户数值定稿：满 600 分小裂缝 / 满 900 分大裂缝 / 1000 就绪——替代比例制）
            PetGrowthProfile g = PetGrowth.Def.Growth;
            float v = p * g.HatchTarget;
            int want = v < g.EggSmallCrack ? 1 : (v < g.EggBigCrack ? 2 : 3);
            if (want != stageIndex) SetStage(want);
        }

        /// <summary>
        /// 破壳（PetGrowth 进度满时调）：播 crack_9 一次性动画，播完切幼崽（Baby）。
        /// 幼崽素材 baby 缺失时保持当前蛋条图不炸（keepIfMissing），PetGrowth 照常入 Baby。
        /// crack 缺失时立即完成转换（GPT 评审 P0-2）——keepIfMissing=false 会回退到
        /// 循环 fallback 条图，完成回调被 PetAnim 置空，hatching 将永久卡死在蛋期
        /// </summary>
        public void Hatch()
        {
            if (hatching) return;
            hatching = true;
            ClearTransientActionState();   // 取消休闲/表情瞬态（GPT 四轮 P1：蛋播 happy 中点孵化，casualPlaying 残留会锁死后续调度）
            statusText = "破壳中…";
            if (!anim.HasAction("crack")) { OnHatchDone(); return; } // 关键素材缺失：直接完成，成长状态不依赖可选素材
            anim.Play("crack", OnHatchDone, false);
        }

        /// <summary>破壳动画播完回调：蛋→幼崽（PetGrowth.OnHatched 设阶段）；幂等——重复调用直接忽略</summary>
        private void OnHatchDone()
        {
            if (!hatching) return; // 幂等完成流程（GPT 评审 P0-1）：动画回调/缺失兜底只许走一次
            hatching = false;
            PetGrowth.OnHatched();
            ClearTransientActionState();   // 破壳完成清瞬态（GPT 四轮 P1：casualPlaying 不清会锁死幼崽期休闲调度）
            squashVel += 1.5f; // 出生果冻弹跳
            hatchWobble = 0f;  // 蛋期摇摆倍率随阶段作废（否则幼崽待机摇摆被放大）
            baseAction = "baby";
            stageIndex = 0;   // 蛋三态作废
            anim.SetEmotes(expression.EmotesFor(PetGrowth.StageBaby));   // 蛋期空表→幼崽特殊表情表（多宠接入）
            anim.Play("baby", null, true); // 幼崽素材缺失保持当前条图不炸
            anim.Hold(0);
            blinkGapTimer = UnityEngine.Random.Range(2.2f, 4.5f);
            statusText = "幼崽(" + anim.CurrentAction + ")";
        }

        /// <summary>
        /// 进入成长期显示（Baby/Mature）：PetGrowth.SyncToPet 启动同步用——
        /// 破壳后重启游戏时 Pet2D 需按存档阶段直接显示对应条图，不走孵化区间。
        /// 素材缺失时 Play(keepIfMissing) 保持当前条图，Hold(0) 钉住不播动画
        /// </summary>
        public void EnterGrownStage(int stage)
        {
            hatching = false;
            ClearTransientActionState();   // 阶段切换清瞬态（GPT 四轮 P1：进化时正在播休闲动作，casualPlaying 残留锁死成熟期调度）
            stageIndex = 0;   // 蛋三态作废
            hatchWobble = 0f;
            string prevBase = baseAction;
            if (stage == PetGrowth.StageMature)
            {
                // 成熟期待机=当前装备皮肤动作（2026-10-29 皮肤机制：换皮=换动作名零素材重载）。
                // CurrentSkin 已做失效回退（未注册/空=清单[0]原皮）；皮肤表情表跟着 emoteStage 切——
                // "幼崽装"（action=baby）用 baby 表，帧位与 baby 条图 8/9 完全对齐（用户点破的表情差异问题）
                PetSkinDef skin = PetGrowth.CurrentSkin;
                baseAction = skin.action;
                anim.SetEmotes(expression.EmotesFor(skin.emoteStage));
            }
            else
            {
                baseAction = "baby";
                anim.SetEmotes(expression.EmotesFor(stage));   // 形态表情表（baby/mature 各查各的）
            }
            if (anim.HasAction(baseAction))
            {
                anim.Play(baseAction, null, true);
            }
            else if (!anim.CurrentIsLoop)
            {
                // 新阶段素材缺失且当前停在一次性动作（GPT 六轮：被进化打断的 happy 不该钉帧 0）——
                // 回上一阶段基础条图兜底；"保持 crack 尾帧"语义只属于破壳完成路径（OnHatchDone 不走本方法）
                anim.Play(prevBase, null, true);
            }
            anim.Hold(0);
            blinkGapTimer = UnityEngine.Random.Range(2.2f, 4.5f);
            statusText = (stage == PetGrowth.StageMature ? "成熟" : "幼崽") + "(" + anim.CurrentAction + ")";
        }

        /// <summary>
        /// 运动与状态步进（PetSystem.Update 每帧调用，显示区可能尚未可用则跳过）
        /// </summary>
        public void Tick(int areaW, int areaH)
        {
            if (!anim.HasClip || areaW <= 10 || areaH <= 10) return;

            // 显示区尺寸变化（首次进入/窗口模式切换）：重摆到底部中央
            if (areaW != lastAreaW || areaH != lastAreaH)
            {
                if (lastAreaW == 0)
                {
                    pos = new Vector2(areaW * 0.5f, areaH - CollisionHalfH(areaH) - 2f);
                }
                else
                {
                    // 等比映射旧坐标，防窗口模式切换把宠物丢出界
                    pos = new Vector2(pos.x / lastAreaW * areaW, pos.y / lastAreaH * areaH);
                    wandering = false;   // 舞台尺寸变化取消溜达（GPT 五轮 P1）：目标点是旧坐标系，映射后可能永远达不到（窄舞台被 clamp 卡死）
                }
                lastAreaW = areaW; lastAreaH = areaH;
            }

            float dt = Time.unscaledDeltaTime;
            if (dt > 0.05f) dt = 0.05f; // 防切场景大步长穿透边界
            stateTimer += dt;
            idlePhase += dt;
            PetDialogue.Tick(dt);   // 台词气泡计时（独立于物理/破壳，孵化中气泡照常显示完）

            // ---- 破壳动画期（GPT 评审 P0-1）：物理暂停+清残留运动，只推进动画与特效 ----
            // 播放期间撞击/拖拽/眩晕都不会发生，crack 不会被任何入口覆盖（PlayStateAction/ShowEmote/OnImpact 另有 hatching 锁）
            if (hatching)
            {
                vel = Vector2.zero;
                spin = 0f;
                spinVel = 0f;
                state = PetState.Idle;   // 出生瞬间从静止状态进入幼崽
                releasedFrames = 0;
                // 拖拽控制权同步释放（GPT 三轮 P1）：只清自己持有的 hotControl，防破壳前恰在拖拽态导致
                // MouseUp 分支（判 state==Dragged）进不去、hotControl 悬挂吞后续鼠标事件
                if (GUIUtility.hotControl == dragControlId) GUIUtility.hotControl = 0;
                // 特效振荡继续（出生果冻弹跳的基础），帧动画继续推进 crack
                squashVel += (-300f * squash - 9f * squashVel) * dt;
                squash += squashVel * dt;
                anim.Tick(dt);
                return;
            }

            // ---- 特效振荡（果冻二阶衰减） ----
            const float k = 300f, c = 9f; // 弹簧刚度/阻尼
            squashVel += (-k * squash - c * squashVel) * dt;
            squash += squashVel * dt;
            if (blinkTimer > 0f) blinkTimer -= dt;

            switch (state)
            {
                case PetState.Idle:
                    // 静置：速度残留衰减
                    vel *= Mathf.Max(0f, 1f - FloorFriction * dt);
                    // 待机行为调度：行为进行中不计时；到点随机三选一（溜达/休闲动作/闲聊，素材缺失自动落空）
                    if (!casualPlaying && !wandering)
                    {
                        casualTimer -= dt;
                        if (casualTimer <= 0f) TryIdleBehavior();
                    }
                    // 自主溜达：朝目标任意方向直线走（2026-10-29 行为批次：Float=XY 斜向漂移；
                    // Ground 采样目标 y=当前 y → 退化纯横走；程序弹跳表现零素材依赖）
                    if (wandering)
                    {
                        walkPhase += dt;
                        Vector2 delta = wanderTarget - pos;
                        float dist = delta.magnitude;
                        if (dist < 12f)
                        {
                            wandering = false;   // 到达：停下回待机（Float 就地悬停；眨眼/浮动自动恢复）
                        }
                        else
                        {
                            float step = Mathf.Min(behavior.WanderSpeed * dt, dist);
                            pos += delta * (step / dist);
                            float hw = Mathf.Max(6f, CollisionHalfW(areaH));
                            float hh = Mathf.Max(6f, CollisionHalfH(areaH));
                            pos.x = Mathf.Clamp(pos.x, hw, areaW - hw);
                            pos.y = Mathf.Clamp(pos.y, hh, areaH - hh);
                        }
                    }
                    break;

                case PetState.Dragged:
                    // 兜底松手（点评采纳）：鼠标已松开连续 2 帧仍未收到 MouseUp
                    // （拖出窗口/失焦/模式切换丢事件）→ 按当前拖拽速度就地抛出，
                    // 防宠物"粘住鼠标"。正常松手在 OnGUI 收到 MouseUp，本兜底不触发
                    // （需要连续 2 帧，正常帧 Update 先于 OnGUI 执行也来得及）
                    releasedFrames = Input.GetMouseButton(0) ? 0 : releasedFrames + 1;
                    if (releasedFrames >= 2)
                    {
                        GUIUtility.hotControl = 0;
                        vel = Vector2.ClampMagnitude(dragVelSmooth, 2600f);
                        int keptFrame = emoteFrame;
                        float keptTimer = emoteTimer;
                        if (vel.magnitude < 40f)
                        {
                            vel = Vector2.zero;
                            SetState(PetState.Idle);
                        }
                        else
                        {
                            spinVel = UnityEngine.Random.Range(-540f, 540f) * Mathf.Clamp01(vel.magnitude / 1800f);
                            SetState(PetState.Flying);
                        }
                        if (keptFrame >= 0)   // 表情硬性播完：兜底抛出同不打断（真实条图切换由 PlayStateAction 守卫作废）
                        {
                            emoteFrame = keptFrame;
                            emoteTimer = keptTimer;
                            anim.Hold(keptFrame);
                        }
                        PlayStateAction();
                    }
                    break;

                case PetState.Flying:
                    vel.y += Gravity * dt;
                    vel *= Mathf.Max(0f, 1f - AirDamping * dt);
                    pos += vel * dt;
                    spin += spinVel * dt;
                    ResolveBounds(areaW, areaH);
                    // 撞墙眩晕同帧跳出（2026-10-31 GPT 评审 #12）：ResolveBounds→OnImpact 可能把
                    // state 切成 Dizzy，后续停稳/悬停判定不允许把眩晕在同帧覆盖回 Idle
                    if (state != PetState.Flying) break;
                    // 落地且速度衰竭 → 停稳回 Idle（垂直速度取绝对值——2026-10-31 GPT 评审 #2：
                    // GUI y 向下，撞地反弹后 vel.y 为负=向上运动，负数恒小于 StopSpeed 会被误判停稳，
                    // 垂直甩飞砸地"一触即停"弹不起来）
                    if (OnFloor(areaH) && Mathf.Abs(vel.x) < StopSpeed && Mathf.Abs(vel.y) < StopSpeed)
                    {
                        vel = Vector2.zero;
                        spin = 0f;
                        SetState(PetState.Idle);
                        PlayStateAction();
                    }
                    else if (behavior.MoveMode == PetMoveMode.Float
                        && vel.y >= 0f && vel.y < StopSpeed && Mathf.Abs(vel.x) < StopSpeed)
                    {
                        // Float 半空漂停（2026-10-29 行为批次，用户拍板"日常覆盖全屏"）：
                        // 抛物线顶点后进入慢速下落区间即悬停——甩到哪停哪，像气泡漂停；
                        // 错过窗口（低帧率大步长）不炸，重力继续拉到地面走原落地判定兜底
                        vel = Vector2.zero;
                        spin = 0f;
                        SetState(PetState.Idle);
                        PlayStateAction();
                    }
                    break;

                case PetState.Dizzy:
                    vel.y += Gravity * dt;
                    vel.x *= Mathf.Max(0f, 1f - FloorFriction * 2f * dt);
                    pos += vel * dt;
                    ResolveBounds(areaW, areaH);
                    if (stateTimer > DizzyTime)
                    {
                        SetState(PetState.Idle);
                        PlayStateAction();
                    }
                    break;
            }

            // ---- 表情帧（显示计时，到时回睁眼并重置眨眼） ----
            if (emoteFrame >= 0)
            {
                emoteTimer -= dt;
                if (emoteTimer <= 0f)
                {
                    emoteFrame = -1;
                    anim.Hold(0);
                    blinkGapTimer = UnityEngine.Random.Range(2.2f, 4.5f);
                }
            }
            // ---- 眨眼（前2帧睁/闭眼；表情显示中不眨） ----
            else if (anim.HasBlinkPair)
            {
                if (state == PetState.Idle)
                {
                    if (blinkHoldTimer > 0f)
                    {
                        // 闭眼一闪中：到时回睁眼帧，重置下次眨眼间隔（随机）
                        blinkHoldTimer -= dt;
                        if (blinkHoldTimer <= 0f)
                        {
                            anim.Hold(0);
                            blinkGapTimer = UnityEngine.Random.Range(2.2f, 4.5f);
                        }
                    }
                    else
                    {
                        // 睁眼中：倒计时到点切闭眼帧；每帧钉住睁眼帧
                        // （Play 切条图会解除冻结，不钉会整条轮播一遍表情）
                        blinkGapTimer -= dt;
                        if (blinkGapTimer <= 0f)
                        {
                            blinkHoldTimer = 0.12f;
                            anim.Hold(1);
                        }
                        else
                        {
                            anim.Hold(0);
                        }
                    }
                }
                else
                {
                    // 拖拽/甩飞/眩晕中常驻睁眼帧（不轮播不眨眼）
                    blinkHoldTimer = 0f;
                    anim.Hold(0);
                }
            }

            // 帧动画推进（PetAnim 内部处理循环/一次性/播完回调；帧冻结时不推进）
            anim.Tick(dt);
        }

        private void SetState(PetState s)
        {
            state = s;
            stateTimer = 0f;
            // 离开待机统一清瞬态（表情/休闲动作/溜达——物理交互打断直接丢弃，PlayStateAction 随后切物理态动作）
            if (s != PetState.Idle)
            {
                ClearTransientActionState();
            }
        }

        /// <summary>待机行为三选一（成熟期前段；概率/间隔读当前宠 PetBehaviorProfile）。
        /// 限成熟期触发（GPT 四轮：休闲等行为=成熟期专属，蛋不该手舞足蹈，Lv.2 提频作为奖励感知更强）</summary>
        private void TryIdleBehavior()
        {
            // 亲密度 Lv.2 真奖励：熟起来后行为更活跃（触发间隔约减半）
            bool mature = PetGrowth.CurrentStage == PetGrowth.StageMature;
            bool active = mature && PetGrowth.BondLevel >= 2;
            // 心情三态→行为活跃度（2026-10-29 心情精选：开心更活跃/低落更安静——只改调度间隔，物理交互不动）
            float moodScale = PetGrowth.MoodState == PetMoodState.Happy ? 0.7f
                : (PetGrowth.MoodState == PetMoodState.Low ? 1.35f : 1f);
            float lvScale = active ? 0.5f : 1f;
            casualTimer = UnityEngine.Random.Range(
                behavior.IdleIntervalMin * moodScale * lvScale,
                behavior.IdleIntervalMax * moodScale * lvScale);
            if (!mature) return;   // 蛋/幼崽期不执行行为（成熟期专属）
            if (hatching || emoteFrame >= 0) return;   // 破壳锁/表情显示中推迟（防表情计时到期 Hold 钉住休闲帧）
            if (casualPlaying || wandering) return;

            float roll = UnityEngine.Random.value;
            if (roll < behavior.WanderWeight)
            {
                StartWander();
            }
            else if (roll < behavior.WanderWeight + behavior.CasualWeight)
            {
                TryPlayCasualAction();
            }
            else
            {
                PetDialogue.Say(PetDialogue.Trigger.IdleChat);   // 闲聊（全局冷却内自动落空）
            }
        }

        /// <summary>开始自主溜达：选随机目标点（太近/太窄不值得走则落空，等下轮）。
        /// Ground=横坐标采样（贴地横走）；Float=XY 采样（2026-10-29 行为批次）——
        /// 全屏+AvoidCenter 时九宫格八格随机（中央格挡玩家视野，GPT 面积加权在等分下=均匀选格）</summary>
        private void StartWander()
        {
            if (lastAreaW <= 0) return;
            float hw = Mathf.Max(20f, CollisionHalfW(lastAreaH));
            if (lastAreaW - hw * 2f < 100f) return;   // 舞台太窄不溜达
            Vector2 target;
            if (behavior.MoveMode == PetMoveMode.Float)
            {
                float hh = Mathf.Max(20f, CollisionHalfH(lastAreaH));
                if (lastAreaH - hh * 2f < 100f) return;   // 舞台太矮不溜达
                if (fullscreenMode && behavior.AvoidCenter)
                {
                    // 九宫格去中央八格采样：随机格→格内均匀采点（格索引映射 static 表，零分配）；
                    // 采样后夹回可移动区（2026-10-31 GPT 评审 #11：边缘格采点可能落在碰撞半宽/半高外，
                    // 目标永不可达=wandering 不结束一直贴边蹭——clamp 到 [hw, W-hw]×[hh, H-hh] 保证可达）
                    float cw = lastAreaW / 3f, ch = lastAreaH / 3f;
                    int idx = UnityEngine.Random.Range(0, 8) * 2;
                    target = new Vector2(
                        Mathf.Clamp((AvoidCells[idx] + UnityEngine.Random.value) * cw, hw, lastAreaW - hw),
                        Mathf.Clamp((AvoidCells[idx + 1] + UnityEngine.Random.value) * ch, hh, lastAreaH - hh));
                }
                else
                {
                    // 窗口模式（小舞台不挡视野）或未开避让：全区域均匀采样
                    target = new Vector2(
                        UnityEngine.Random.Range(hw, lastAreaW - hw),
                        UnityEngine.Random.Range(hh, lastAreaH - hh));
                }
            }
            else
            {
                target = new Vector2(UnityEngine.Random.Range(hw, lastAreaW - hw), pos.y);   // Ground：贴地横走
            }
            if ((target - pos).magnitude < 60f) return;   // 目标太近：本次落空，等下轮
            wanderTarget = target;
            wandering = true;
            walkPhase = 0f;
        }

        /// <summary>尝试播一个休闲动作：素材缺失的全部跳过（池=PetBehaviorProfile.CasualActions）</summary>
        private void TryPlayCasualAction()
        {
            string pick = null;
            int avail = 0;
            for (int i = 0; i < behavior.CasualActions.Length; i++)
            {
                if (anim.HasAction(behavior.CasualActions[i])) avail++;
            }
            if (avail == 0) return;   // 无休闲素材：静默跳过，将来画了自动生效
            int want = UnityEngine.Random.Range(0, avail);
            for (int i = 0; i < behavior.CasualActions.Length; i++)
            {
                if (!anim.HasAction(behavior.CasualActions[i])) continue;
                if (want == 0) { pick = behavior.CasualActions[i]; break; }
                want--;
            }
            if (pick == null) return;
            casualPlaying = true;
            anim.Play(pick, CasualDone, false);
        }

        /// <summary>休闲动作播完回调：回待机基础动作（Play 切回 baseAction，眨眼块下一帧钉睁眼帧）</summary>
        private void CasualDone()
        {
            casualPlaying = false;
            PlayStateAction();
        }

        // ---- 尺寸（绘制/碰撞共用，显示区高定基准） ----

        private int DrawH(int areaH) { return Mathf.RoundToInt(PetBaseH); } // 固定尺寸，不随显示区缩放（参数保留兼容调用点）
        private int DrawW(int areaH)
        {
            Texture2D tex = anim.Tex;
            if (tex == null || tex.height == 0) return 80;
            float cellW = (float)tex.width / anim.FrameCount;
            return Mathf.RoundToInt(DrawH(areaH) * cellW / tex.height);
        }
        /// <summary>椭圆碰撞半宽（显示像素）——随当前动作轮廓切换</summary>
        private float CollisionHalfW(int areaH) { return anim.ShapeRx * DrawW(areaH); }
        /// <summary>椭圆碰撞半高（显示像素）</summary>
        private float CollisionHalfH(int areaH) { return anim.ShapeRy * DrawH(areaH); }

        private bool OnFloor(int areaH)
        {
            return pos.y + CollisionHalfH(areaH) >= areaH - 1f;
        }

        private void ResolveBounds(int areaW, int areaH)
        {
            float hw = CollisionHalfW(areaH), hh = CollisionHalfH(areaH);
            // 舞台小于碰撞体时收缩到舞台半宽/半高（GPT 评审 P1）：防 clamp 区间倒挂把宠物钉在界外
            if (hw * 2f > areaW) hw = areaW * 0.5f;
            if (hh * 2f > areaH) hh = areaH * 0.5f;
            float impact = 0f; // 碰撞前法向速度取最大（点评采纳：反弹后取值会低估撞击强度）

            // 窗口舞台侧墙/顶不反弹（2026-10-30 用户要求"窗口模式不反弹"）：撞上速度归零（贴墙滑落），
            // 撞击强度照常进果冻压扁/眩晕反馈。根因：Float 悬停要求 |vel.x|<StopSpeed，横向甩飞
            // 2600 初速撞墙 ×BounceFactor 要弹 6+ 次才衰减够，小舞台里长时间弹跳+自转贴图四角
            // 扫出舞台观感差。地面保留经典弹跳（落地弹两下停稳=最初设计）；
            // 全屏散养保留全部反弹（屏幕边缘天然裁剪+大舞台弹跳是乐趣）
            bool softWall = !fullscreenMode;

            if (pos.x - hw < 0f) { pos.x = hw; if (vel.x < 0f) { impact = Mathf.Max(impact, -vel.x); vel.x = softWall ? 0f : -vel.x * BounceFactor; } }
            else if (pos.x + hw > areaW) { pos.x = areaW - hw; if (vel.x > 0f) { impact = Mathf.Max(impact, vel.x); vel.x = softWall ? 0f : -vel.x * BounceFactor; } }

            if (pos.y - hh < 0f) { pos.y = hh; if (vel.y < 0f) { impact = Mathf.Max(impact, -vel.y); vel.y = softWall ? 0f : -vel.y * BounceFactor; } }
            else if (pos.y + hh > areaH) { pos.y = areaH - hh; if (vel.y > 0f) { impact = Mathf.Max(impact, vel.y); vel.y = -vel.y * BounceFactor; } }   // 地面两档都保留经典弹跳

            if (impact > 0f)
            {
                OnImpact(impact);
            }
        }

        private void OnImpact(float impactSpeed)
        {
            if (hatching) return; // 破壳期无物理（防御性，Tick 已暂停物理不会到这）
            // 果冻抖动：撞速越快压得越扁
            squashVel -= Mathf.Clamp(impactSpeed / 800f, 0.15f, 0.9f) * 6f;
            // 高速撞击 → 眩晕（素材缺失保持当前阶段条图，眩晕摇晃是程序特效）
            if (impactSpeed > DizzyMinImpact && state == PetState.Flying)
            {
                SetState(PetState.Dizzy);
                spin = 0f; spinVel = 0f;
                vel.x *= 0.3f;
                anim.Play("dizzy", null, true); // 素材缺失保持当前阶段条图，眩晕摇晃是程序特效
            }
        }

        // ---- 绘制与事件（OnGUI 调用，只画+收输入，不步进物理） ----

        /// <summary>
        /// 在显示区绘制宠物并处理鼠标事件（PetSystem.OnGUI 传入显示区矩形）。
        /// 三段式：点按判定（按下→松开位移小）/ 拖拽跟随 / 松手甩飞。
        /// 命中判定=椭圆（不透明轮廓），透明边角不响应点击。
        /// noGrab（可选）=屏幕矩形内不启动拖拽（散养双显时宠物在宠物面板下层，点击归面板控件；
        /// 只限 MouseDown 起手，已开始的拖拽不中断）。
        /// 返回 true=本帧事件已 Use（PetSystem 不再给窗口拖动抢输入）
        /// </summary>
        public bool DrawAndInteract(Rect area, Rect noGrab = default(Rect))
        {
            Texture2D tex = anim.Tex;
            if (tex == null) return false;

            int h = DrawH(Mathf.RoundToInt(area.height));
            int w = Mathf.RoundToInt(h * ((float)tex.width / anim.FrameCount) / tex.height);

            // ---- 组合特效参数（ComputeDrawEffect：主绘制与散养舞台镜像共用同一套程序特效） ----
            float sx, sy, rot;
            Vector2 drawPos = ComputeDrawEffect(out sx, out sy, out rot);

            // ---- 绘制：不透明中心对齐 pos（图框随轮廓偏移），含特效缩放/旋转 ----
            // 轮廓中心在图内的偏移（GUI y 向下，UV y 向上 → Cy 取 0.5-）
            Vector2 off = new Vector2((anim.ShapeCx - 0.5f) * w, (0.5f - anim.ShapeCy) * h);
            // 视觉安全缩放（2026-10-31 外部评审采纳）：碰撞椭圆只护"物理中心"在界内，旋转矩形
            // 贴图四角按对角线伸出（220 高宠可达 ~136px 半径）——裁剪只能切掉、保不了完整图片。
            // 取含轮廓偏移+形变的外接圆半径，按舞台可用区算 viewScale，旋转到任意角度整图都在界内。
            // 窗口舞台略缩（~0.86，代价=宠物完整可见）；全屏/散养舞台够大恒为 1 走零开销路径。
            // 物理与命中零改动（椭圆命中按物理坐标，图缩小后命中更宽容、点击不会落空）
            float radius = Mathf.Sqrt(
                Mathf.Pow(w * 0.5f + Mathf.Abs(off.x), 2f) +
                Mathf.Pow(h * 0.5f + Mathf.Abs(off.y), 2f)) * Mathf.Max(Mathf.Abs(sx), Mathf.Abs(sy));
            const float ViewPad = 6f;
            float viewScale = Mathf.Min(1f,
                (area.width - ViewPad * 2f) / (radius * 2f),
                (area.height - ViewPad * 2f) / (radius * 2f));
            if (viewScale < 1f)
            {
                w = Mathf.RoundToInt(w * viewScale);
                h = Mathf.RoundToInt(h * viewScale);
                off *= viewScale;
            }
            Matrix4x4 prev = GUI.matrix;
            Vector2 pivot = new Vector2(area.x + drawPos.x, area.y + drawPos.y);
            GUIUtility.RotateAroundPivot(rot, pivot);
            Vector2 rectCenter = pivot - off;
            Rect drawRect = new Rect(rectCenter.x - w * sx * 0.5f, rectCenter.y - h * sy * 0.5f, w * sx, h * sy);
            GUI.DrawTextureWithTexCoords(drawRect, tex, anim.TexCoords, true);
            GUI.matrix = prev;

            // ---- 台词气泡（本地可见，不走 NetChat；富文本已缓存零分配）。
            // 外观 2026-10-31 对齐气泡聊天：圆角九宫格背景+同款背景色（取 ChatBubbleManager 配置，
            // 设置里改色这边自动跟随；未初始化兜底同默认紫）。
            // 高度 34（2026-10-31 修复"文字部分深紫色方框"）：圆角 border 16×2=32，原高 24 时九宫格
            // 上下切片重叠→中段多重混色叠出深色块；34=文字~14+padding 10×2（与气泡聊天单行同比例） ----
            string dlg = PetDialogue.CurrentRich;
            if (dlg != null)
            {
                const float bw = 150f, bh = 34f;
                float top = pivot.y - h * sy * 0.5f - bh - 8f;
                // 上下翻转判定用稳定 pos（2026-10-30 实测修复"舞台顶上下抽搐"）：pivot 含待机呼吸
                // ±2.5px/溜达弹跳等程序偏移，宠物停在舞台顶时判定值每帧跨阈值→气泡上下反复翻转；
                // pos 只随物理变化，同位置判定稳定不翻转
                if (area.y + pos.y - h * sy * 0.5f - bh - 8f < area.y + 2f) top = pivot.y + h * sy * 0.5f + 8f;
                // x 夹舞台内（宠物贴左右缘时 150 宽气泡伸出范围）
                float bx = Mathf.Clamp(pivot.x - bw * 0.5f, area.x, area.x + area.width - bw);
                Rect bubble = new Rect(bx, top, bw, bh);
                EnsureBubbleStyle();
                Color prevColor = GUI.color;
                GUI.color = BubbleBgColor();
                GUI.Box(bubble, "", bubbleStyle);
                GUI.color = prevColor;
                GUI.Label(bubble, dlg, bubbleLabelStyle);
            }

            // ---- 鼠标事件（椭圆命中，放 10% 余量） ----
            float hw = CollisionHalfW(Mathf.RoundToInt(area.height)) * 1.1f;
            float hh = CollisionHalfH(Mathf.RoundToInt(area.height)) * 1.1f;
            Event e = Event.current;
            // 每次 OnGUI 同位置取 ID（Layout/Repaint 序一致，ID 稳定）；
            // hotControl 让 MouseUp 即使发生在窗口外也能送回这里（点评采纳）
            dragControlId = GUIUtility.GetControlID(FocusType.Passive);

            if (e.type == EventType.MouseDown && e.button == 0 && !hatching && EllipseHit(e.mousePosition, area, hw, hh)
                && (noGrab.width <= 0f || !noGrab.Contains(e.mousePosition)))   // 散养双显：面板矩形内不抢点击
            {
                // 破壳动画期交互锁（GPT 评审 P0-1）：点击穿透不拖拽，防 crack 被交互状态覆盖；
                // 仅左键（2026-10-30 GPT 审查 P2 6.2）：右键/中键不触发点按拖拽
                dragStartPos = e.mousePosition;
                lastMousePos = e.mousePosition;
                GUIUtility.hotControl = dragControlId;
                releasedFrames = 0;
                int keptFrame = emoteFrame;
                float keptTimer = emoteTimer;
                SetState(PetState.Dragged);
                // 表情硬性播完（2026-10-31 用户反馈"按下鼠标恢复默认表情，松开又变回来"）：
                // 按住/点按全程不打断显示中的表情——SetState 清了瞬态这里恢复并重钉帧；
                // PlayStateAction 若真切换条图（未来 drag 专属素材）其末尾守卫会再作废，不会钉错帧
                if (keptFrame >= 0)
                {
                    emoteFrame = keptFrame;
                    emoteTimer = keptTimer;
                    anim.Hold(keptFrame);
                }
                PlayStateAction(); // 有 drag 专属素材则切，否则保持当前阶段条图
                dragVelSmooth = Vector2.zero;
                e.Use();
                return true;
            }
            if (e.type == EventType.MouseDrag && e.button == 0 && !hatching && state == PetState.Dragged)
            {
                // 位置直接跟随（相对显示区局部坐标，按碰撞半宽/半高收边界）
                Vector2 local = e.mousePosition - new Vector2(area.x, area.y);
                pos = new Vector2(
                    Mathf.Clamp(local.x, CollisionHalfW(Mathf.RoundToInt(area.height)), area.width - CollisionHalfW(Mathf.RoundToInt(area.height))),
                    Mathf.Clamp(local.y, CollisionHalfH(Mathf.RoundToInt(area.height)), area.height - CollisionHalfH(Mathf.RoundToInt(area.height))));

                // 拖拽速度采样（指数平滑）
                Vector2 frameVel = (e.mousePosition - lastMousePos) / Mathf.Max(0.008f, Time.unscaledDeltaTime);
                dragVelSmooth = Vector2.Lerp(dragVelSmooth, frameVel, 0.35f);
                lastMousePos = e.mousePosition;
                e.Use();
                return true;
            }
            if ((e.type == EventType.MouseUp || e.rawType == EventType.MouseUp)
                && e.button == 0 && !hatching && state == PetState.Dragged)
            {
                GUIUtility.hotControl = 0; // 释放事件锁
                float dist = (e.mousePosition - dragStartPos).magnitude;
                if (dist < DragClickThreshold)
                {
                    // 点按：受惊抖动+小弹跳；进度与表情（呆住/疑惑/连点生气）由 PetGrowth 事件表统一发
                    blinkTimer = 0.35f;
                    squashVel -= 2.5f;
                    vel = Vector2.zero;
                    SetState(PetState.Idle);
                    PlayStateAction(); // 先回基础动作（重置冻结），再叠表情帧
                    PetEvents.Notify(PetEventKind.Tap);
                }
                else
                {
                    // 甩飞/摇晃：抛射初速=平滑拖拽速度（限幅防变态）
                    vel = Vector2.ClampMagnitude(dragVelSmooth, 2600f);
                    spinVel = UnityEngine.Random.Range(-540f, 540f) * Mathf.Clamp01(vel.magnitude / 1800f);
                    int keptFrame = emoteFrame;
                    float keptTimer = emoteTimer;
                    SetState(PetState.Flying);
                    if (keptFrame >= 0)   // 表情硬性播完：与按住/拖拽同一手势连续，甩飞也不打断
                    {
                        emoteFrame = keptFrame;
                        emoteTimer = keptTimer;
                        anim.Hold(keptFrame);
                    }
                    PlayStateAction(); // →fly 动作
                    // 松手达速=甩飞（+3），未达速=摇晃拖拽（+2）——事件触发计数（GPT 评审防刷规则）
                    PetEvents.Notify(vel.magnitude >= 400f ? PetEventKind.Throw : PetEventKind.Shake);
                }
                e.Use();
                return true;
            }
            return false;
        }

        /// <summary>组合特效参数（果冻/拖拽形变/旋转/程序位移——DrawAndInteract 主绘制与
        /// DrawMirror 散养镜像共用，保证两处画面同一套表现）</summary>
        private Vector2 ComputeDrawEffect(out float sx, out float sy, out float rot)
        {
            sx = 1f; sy = 1f; rot = 0f;
            Vector2 drawPos = pos;

            if (squash != 0f)
            {
                // 果冻：体积守恒式压缩（x 反向鼓）
                sx += squash * 0.6f; sy -= squash * 0.5f;
            }
            if (state == PetState.Dragged)
            {
                // 拖拽果冻形变：沿运动轴拉伸、垂直轴压缩（近似保体积），与方向正负无关
                // ——左右拖都横向拉长纵向压扁，上下拖都纵向拉长横向压扁，斜向按比例混合；
                // 速度经指数平滑自带迟滞，急甩先拉长松手回弹，像捏住一块软糖
                float speed = dragVelSmooth.magnitude;
                if (speed > 1f)
                {
                    float d = Mathf.Clamp(speed / 1600f, 0f, DragSquashMax);
                    float ax = Mathf.Abs(dragVelSmooth.x / speed);
                    float ay = Mathf.Abs(dragVelSmooth.y / speed);
                    sx += d * ax - d * 0.5f * ay;
                    sy += d * ay - d * 0.5f * ax;
                }
            }
            if (state == PetState.Flying) rot = spin;
            if (state == PetState.Dragged)
            {
                // 拖拽微倾：朝水平移动方向轻微歪身（方向敏感，幅度小，配合果冻拉伸更像软体）
                rot = Mathf.Clamp(dragVelSmooth.x / 2000f, -1f, 1f) * 6f;
            }
            if (blinkTimer > 0f)
            {
                // 受惊抖动：高频小幅随机偏移
                drawPos += new Vector2(UnityEngine.Random.Range(-2.5f, 2.5f), UnityEngine.Random.Range(-2.5f, 2.5f));
            }
            if (state == PetState.Idle && wandering)
            {
                // 溜达程序表现（零素材依赖）：步伐弹跳+朝移动方向轻晃/前倾——walk 素材将来接入时与此叠加。
                // 2026-10-29 实测反馈"只会平移"：弹跳/摇摆幅度增强+身体朝移动方向前倾（斜向漂移方向感）
                drawPos.y += -Mathf.Abs(Mathf.Sin(walkPhase * 10f)) * 6f;
                Vector2 dir = wanderTarget - pos;
                float dirX = dir.magnitude > 1f ? dir.x / dir.magnitude : 0f;
                rot = Mathf.Sin(walkPhase * 10f) * 4f + dirX * 5f;
            }
            if (state == PetState.Idle && !wandering)
            {
                // 待机浮动：轻微上下呼吸
                drawPos.y += Mathf.Sin(idlePhase * 1.6f) * 2.5f;
                // 待机摇摆：蛋期随孵化进度放大（快破的蛋晃得厉害），出生后回常规幅度
                rot = Mathf.Sin(idlePhase * 0.9f) * 1.5f * (1f + hatchWobble * 3f);
            }
            if (state == PetState.Dizzy)
            {
                rot = Mathf.Sin(stateTimer * 9f) * 14f; // 眩晕左右摇晃
            }
            return drawPos;
        }

        /// <summary>
        /// 散养双显舞台镜像（2026-10-30 显示档改版）：散养档开着宠物面板时，首页舞台画一份
        /// 全屏宠物的镜像（ComputeDrawEffect 共用同一套程序特效）。
        /// 2026-10-31 外部评审采纳改等比缩略图：原版位置映射了但图片仍原尺寸——220px 宠塞进
        /// 336×246 舞台贴边必伸出，且 x/y 各自缩放非等比、运动轨迹变形（圆变椭圆）。
        /// 改为整套统一 mapScale=min(宽比,高比)+letterbox 居中：位置/图/偏移同乘一个比例，
        /// =整个屏幕的等比缩略视图（1920 屏映射后宠物 ~38px 高——小是小，但比例关系正确）。
        /// 纯展示：不收鼠标事件、不画气泡（真身在屏幕上可直接交互）
        /// </summary>
        public void DrawMirror(Rect area, float srcW, float srcH)
        {
            Texture2D tex = anim.Tex;
            if (tex == null || srcW <= 1f || srcH <= 1f) return;

            int h = DrawH(Mathf.RoundToInt(area.height));
            int w = Mathf.RoundToInt(h * ((float)tex.width / anim.FrameCount) / tex.height);

            float sx, sy, rot;
            Vector2 drawPos = ComputeDrawEffect(out sx, out sy, out rot);

            // 等比缩略：srcW×srcH 屏幕等比缩进 area，letterbox 居中；图与位置同乘 mapScale
            float mapScale = Mathf.Min(area.width / srcW, area.height / srcH);
            float offsetX = (area.width - srcW * mapScale) * 0.5f;
            float offsetY = (area.height - srcH * mapScale) * 0.5f;
            Vector2 mapped = new Vector2(offsetX + drawPos.x * mapScale, offsetY + drawPos.y * mapScale);
            w = Mathf.RoundToInt(w * mapScale);
            h = Mathf.RoundToInt(h * mapScale);   // 图随缩略比例缩小（原 bug：位置缩了图没缩）

            Vector2 off = new Vector2((anim.ShapeCx - 0.5f) * w, (0.5f - anim.ShapeCy) * h);
            Matrix4x4 prev = GUI.matrix;
            Vector2 pivot = new Vector2(area.x + mapped.x, area.y + mapped.y);
            if (rot != 0f) GUIUtility.RotateAroundPivot(rot, pivot);
            Vector2 rectCenter = pivot - off;
            Rect drawRect = new Rect(rectCenter.x - w * sx * 0.5f, rectCenter.y - h * sy * 0.5f, w * sx, h * sy);
            GUI.DrawTextureWithTexCoords(drawRect, tex, anim.TexCoords, true);
            GUI.matrix = prev;
        }

        /// <summary>懒建圆角气泡资源（背景纹理/九宫格样式/文字样式各建一次；OnGUI 零 GC）。
        /// 纹理/圆角常量直接复用 ChatBubbleManager（同算法同参数，改一处两边同步）</summary>
        private void EnsureBubbleStyle()
        {
            if (bubbleStyle != null) return;
            bubbleTex = RoundedUI.Texture(255, 255, 255, 245);
            bubbleStyle = new GUIStyle();
            bubbleStyle.border = new RectOffset(
                RoundedUI.Radius, RoundedUI.Radius,
                RoundedUI.Radius, RoundedUI.Radius);
            bubbleStyle.normal.background = bubbleTex;
            bubbleLabelStyle = new GUIStyle();   // 空 GUIStyle 渲染走默认字体（同 ChatBubbleManager._indicatorStyle 先例）
            bubbleLabelStyle.alignment = TextAnchor.MiddleCenter;
            bubbleLabelStyle.richText = true;    // 台词带 <size=10> 富文本
            bubbleLabelStyle.normal.textColor = Color.white;
            bubbleLabelStyle.fontSize = 10;
            bubbleLabelStyle.wordWrap = true;
        }

        /// <summary>气泡背景色：直接取气泡聊天同款（GetBubbleBgColor 自带配置缓存解析，OnGUI 零分配）；
        /// ChatBubbleManager 未初始化兜底同默认紫色 #660099 40%</summary>
        private static Color BubbleBgColor()
        {
            return new Color32(50, 50, 50, 245);
        }

        /// <summary>椭圆命中测试（屏幕坐标鼠标 → 显示区局部）</summary>
        private bool EllipseHit(Vector2 mouse, Rect area, float hw, float hh)
        {
            float dx = mouse.x - area.x - pos.x;
            float dy = mouse.y - area.y - pos.y;
            if (hw < 1f || hh < 1f) return false;
            float nx = dx / hw, ny = dy / hh;
            return nx * nx + ny * ny <= 1f;
        }
    }
}
