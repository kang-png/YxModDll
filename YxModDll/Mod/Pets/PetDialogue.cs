// Adapted with permission from Haoren-x/testdify fd14ae9, HumanMod/PetDialogue.cs.
using UnityEngine;

namespace YxModDll.Mod.Pets
{
    /// <summary>
    /// 宠物台词系统（成熟期前段两件套之一，2026-10-29 批次2收尾个体化改造）：
    /// - 台词池随宠物走（PetDefinition.Dialogue）：**专属池+通用池合并随机，专属条 2 倍权重**
    ///   （2026-10-30 实测修复：原"专属命中即返回"导致 cupcake 永远只说 3 句特殊台词、
    ///   通用句全被挤掉——改合并后个性句常见但通用句照常轮到；PetDefinition.DefaultDialogue 兜底不沉默）
    /// - minBond 过滤——高亲密度解锁更多/更亲昵台词（Lv.3 真奖励=专属亲昵池）
    /// - 台词表演（2026-10-30 等级奖励 Lv.4，A 方案）：命中句带配对表情时说话同时摆表情
    /// - 冷却/气泡时长读当前宠 Profile（全局冷却防刷屏；LevelUp 祝贺绕过冷却）
    /// - Say 时一次性拼富文本缓存，OnGUI 零分配；气泡本体由 Pet2D 绘制（纯本地不走 NetChat——私密提示规范）
    /// 触发链：行为调度器随机闲聊（Pet2D）/ 游戏事件回应+升级祝贺（PetGrowth.OnEvent）
    /// </summary>
    public static class PetDialogue
    {
        /// <summary>台词触发类型（cooldown 用全局冷却替代按条冷却）</summary>
        [System.Reflection.Obfuscation(Exclude = true, Feature = "renaming", ApplyToMembers = true)]
    public enum Trigger
        {
            IdleChat,   // 待机随机闲聊（行为调度器）
            Tap,        // 点按回应
            Checkpoint, // 存档点回应
            Respawn,    // 重生回应
            PlayerJoin, // 进房回应
            HangIdle,   // 挂机回应
            LevelUp,    // 亲密度升级祝贺（绕过冷却）
            Maxed,      // 首次满级「挚友」庆祝（GPT 五轮：等级不变所以升级检测漏满级，独立触发只此一次）
        }

        // ---- 台词数据已迁 PetModel（2026-10-29 批次2收尾）：通用池=PetDefinition.DefaultDialogue，
        //      每宠专属池=PetCatalog 注册时构造 PetDialogueProfile 传入 ----

        private static string currentRich;    // 当前气泡富文本（Say 时拼一次，OnGUI 直接引用零分配）
        private static float showTimer;
        private static float lastSay = -1000f; // 上次说话时间（预置大负数防吞首次——同 PetGrowth 冷却坑）

        /// <summary>当前气泡富文本（null=不显示；Pet2D 绘制直接引用）</summary>
        public static string CurrentRich { get { return showTimer > 0f ? currentRich : null; } }

        /// <summary>气泡计时步进（Pet2D.Tick 每帧调）</summary>
        public static void Tick(float dt)
        {
            if (showTimer > 0f) showTimer -= dt;
        }

        /// <summary>清空运行时状态（PetGrowth.ActivatePet 切换宠物调用——GPT：防新宠继承旧宠的气泡与发言冷却）</summary>
        public static void Reset()
        {
            currentRich = null;
            showTimer = 0f;
            lastSay = -1000f;   // 发言冷却复位（预置大负数语义同字段声明处，防吞新宠首句话）
        }

        /// <summary>
        /// 触发台词（合并候选零分配）：专属池+通用池同触发类型合并随机，专属条 2 倍权重；
        /// 两池全空（如未成熟期 minBond 全不够）= 静默。全局冷却内不重复
        /// （LevelUp 祝贺 ignoreCooldown 绕过——升级瞬间必说）。
        /// 返回值=本次是否"显示了台词并摆了配对表情"（2026-10-31 GPT 全量评审 #5 改返回值传递，
        /// 替代原全局 pairedEmoteShown 标志——防闲聊摆的表情残留在下次点击事件里吞掉连击生气）
        /// </summary>
        public static bool Say(Trigger t, bool ignoreCooldown = false)
        {
            try
            {
                PetDialogueProfile profile = PetGrowth.Def.Dialogue;
                float now = Time.unscaledTime;
                if (!ignoreCooldown && now - lastSay < profile.Cooldown) return false;
                int lv = PetGrowth.BondLevel;
                return SayMerged(profile, PetDefinition.DefaultDialogue, t, lv, now);
            }
            catch { return false; }
        }

        /// <summary>合并挑一条显示：专属命中数×2 + 通用命中数加权随机（各池独立按 trigger+minBond 过滤，
        /// 属同一池命中内均匀；roll 落专属段时 mod 回均匀——2 倍权重不加份数，零分配）。
        /// 返回值透传 ShowLine（本次台词是否摆了配对表情）</summary>
        private static bool SayMerged(PetDialogueProfile own, PetDialogueProfile def, Trigger t, int lv, float now)
        {
            int ownMatched = CountMatched(own.Lines, t, lv);
            int defMatched = CountMatched(def.Lines, t, lv);
            if (ownMatched + defMatched == 0) return false;   // 两池全空：静默
            int roll = UnityEngine.Random.Range(0, ownMatched * 2 + defMatched);
            if (roll < ownMatched * 2) return ShowLine(own, t, lv, roll % ownMatched, now);
            return ShowLine(def, t, lv, roll - ownMatched * 2, now);
        }

        /// <summary>数池中符合触发类型+亲密度条件的台词数</summary>
        private static int CountMatched(PetDialogueProfile.LineDef[] lines, Trigger t, int lv)
        {
            int matched = 0;
            for (int i = 0; i < lines.Length; i++)
            {
                if (lines[i].trigger == t && lines[i].minBond <= lv) matched++;
            }
            return matched;
        }

        /// <summary>在指定池中按类型+亲密度过滤后取第 pick 条显示（pick 调用方保证在命中范围内）；
        /// 命中句带配对表情且亲密度 Lv.4+ 时说话同时摆表情（2026-10-30 等级奖励 A 方案"台词表演"——
        /// 表情名按本宠表查帧，查不到自动落空不影响台词本身）。
        /// 返回值=本句是否摆了配对表情（2026-10-31 GPT 评审 #5：随调用链返回给 PetGrowth.OnEvent，
        /// 不再用全局标志传递）</summary>
        private static bool ShowLine(PetDialogueProfile profile, Trigger t, int lv, int pick, float now)
        {
            PetDialogueProfile.LineDef[] lines = profile.Lines;
            for (int i = 0; i < lines.Length; i++)
            {
                if (lines[i].trigger == t && lines[i].minBond <= lv)
                {
                    if (pick == 0)
                    {
                        currentRich = "<size=18>" + lines[i].text + "</size>";
                        showTimer = profile.ShowDuration;
                        lastSay = now;
                        if (lv >= PetGrowth.EmoteTalkLevel && !string.IsNullOrEmpty(lines[i].emote))
                        {
                            PetGrowth.ShowPetEmote(lines[i].emote, 3.5f);   // 台词表演（Lv.4 解锁；2026-10-31 对齐气泡 3.5s——原 1.6s 表情先于气泡消失）
                            return true;   // 本句带配对表情（PetGrowth 同事件表情让位——Lv.4 台词表演奖励稳定呈现）
                        }
                        return false;
                    }
                    pick--;
                }
            }
            return false;
        }
    }
}
