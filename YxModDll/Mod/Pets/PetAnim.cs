// Adapted with permission from Haoren-x/testdify fd14ae9, HumanMod/PetAnim.cs.
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace YxModDll.Mod.Pets
{
    /// <summary>
    /// 宠物动作资源索引 + 动画播放器（GPT 路线第 1+2 项落地）：
    /// - 素材约定：每个动作一条横向等宽格条图，文件名 动作名_帧数.png
    ///   （AI 出序列帧 → PS 抠图 → 合并脚本拼条图，见设计文档附录）
    /// - 索引：扫描目录全部 PNG → 动作字典（纹理/帧数/帧率/循环模式/
    ///   alpha 轮廓按动作独立缓存——不同动作轮廓不同，碰撞跟着切）
    /// - 播放：Play("happy")；循环动作重播不重置帧（idle 不闪回第一帧）；
    ///   一次性动作重播从头，播完触发回调（回什么由宿主决定）；
    ///   缺失动作回退 idle，再缺回退任意首个；全空只报状态不炸
    /// - 帧率/循环按动作名代码侧默认表（idle 循环 6fps、happy 一次 8fps…），
    ///   刻意不做配置文件
    /// - 性能：解码/轮廓/建索引全在加载时一次性完成，Tick 纯帧推进零 GC
    /// </summary>
    public class PetAnim
    {
        private class Clip
        {
            public string name;
            public Texture2D tex;
            public int frameCount;
            public float frameRate;
            public bool loop;
            public float shapeCx = 0.5f, shapeCy = 0.5f;  // 不透明区中心（Cy 从底数同 UV）
            public float shapeRx = 0.5f, shapeRy = 0.5f;  // 不透明区半宽/半高（纹理比例）
        }

        private const byte AlphaThreshold = 32;
        private readonly Dictionary<string, Clip> clips = new Dictionary<string, Clip>();
        private Clip current;   // 当前条图
        private Clip fallback; // 缺失回退（优先 idle，其次首个）
        private int frameIdx;
        private float frameTimer;
        private Action onDone; // 一次性动作播完回调（触发即置空防重入）
        private int holdFrame = -1; // 冻结帧（>=0 时 Tick 不推进，眨眼用：常驻睁眼帧偶尔切闭眼帧）

        public string LoadStatus { get; private set; }
        public bool HasClip { get { return current != null; } }
        public int ClipCount { get { return clips.Count; } }
        public string CurrentAction { get { return current != null ? current.name : "<无>"; } }
        /// <summary>当前条图是否循环（宿主兜底用：一次性动作播完被打断后不留在尾帧）</summary>
        public bool CurrentIsLoop { get { return current != null && current.loop; } }
        /// <summary>循环素材含>=2帧=睁/闭眼设计（帧0常态帧1闭眼），宿主走"随机眨眼"而非轮播；
        /// 3帧以上的多余帧为表情帧（帧2+，顺序=EmoteOrder）</summary>
        public bool HasBlinkPair { get { return current != null && current.loop && current.frameCount >= 2; } }

        /// <summary>表情帧顺序约定（帧号=2+位置）——与 拼条图.ps1 的 $EmoteOrder 完全一致</summary>
        private static readonly string[] EmoteOrder = { "呆住", "哭泣", "喜欢", "生气", "疑惑", "睡觉" };

        // ---- 特殊表情表（2026-10-29 多宠物接入：帧位 8+ 查当前宠 Emotes，标准六表情帧位约定不变） ----
        /// <summary>当前宠当前阶段的特殊表情表（帧 8+ 顺序；蛋期/无特殊表情宠物=空数组，EmotesFor 已保证）</summary>
        private string[] specialEmotes = new string[0];

        /// <summary>注入特殊表情表（Pet2D 在 InitAssets/切成长阶段时按形态传；数组只读共享不拷贝）</summary>
        public void Dispose()
        {
            foreach (Clip clip in clips.Values) if (clip.tex != null) UnityEngine.Object.Destroy(clip.tex);
            clips.Clear(); current = null;
        }
        public void SetEmotes(string[] emotes)
        {
            specialEmotes = emotes ?? NoEmotes;
        }
        private static readonly string[] NoEmotes = new string[0];

        /// <summary>表情名→帧号（标准段查全局约定，特殊段查当前宠表；当前条图没有该帧时 false）</summary>
        public bool TryGetEmoteFrame(string emoteName, out int frame)
        {
            frame = -1;
            if (current == null) return false;
            for (int i = 0; i < EmoteOrder.Length; i++)
            {
                if (EmoteOrder[i] == emoteName)
                {
                    int f = 2 + i;
                    if (f < current.frameCount) { frame = f; return true; }
                    return false;
                }
            }
            // 特殊段（帧 8+）：查当前宠该阶段的特殊表情表（同列越界校验——蛋期 8 帧条图天然全落空不炸）
            for (int i = 0; i < specialEmotes.Length; i++)
            {
                if (specialEmotes[i] == emoteName)
                {
                    int f = 8 + i;
                    if (f < current.frameCount) { frame = f; return true; }
                    return false;
                }
            }
            return false;
        }

        /// <summary>动作是否存在（宿主做回退选择用）</summary>
        public bool HasAction(string action) { return clips.ContainsKey(action); }

        // ---- 当前条图绘制参数（宿主绘制用） ----
        public Texture2D Tex { get { return current != null ? current.tex : null; } }
        public int FrameCount { get { return current != null ? current.frameCount : 1; } }
        public Rect TexCoords { get { return new Rect((float)frameIdx / FrameCount, 0f, 1f / FrameCount, 1f); } }
        public float ShapeCx { get { return current != null ? current.shapeCx : 0.5f; } }
        public float ShapeCy { get { return current != null ? current.shapeCy : 0.5f; } }
        public float ShapeRx { get { return current != null ? current.shapeRx : 0.5f; } }
        public float ShapeRy { get { return current != null ? current.shapeRy : 0.5f; } }

        /// <summary>扫描目录建立动作索引（一次性：排序/解码/轮廓）；重载前销毁旧纹理（GPT 评审 P1）。
        /// append=true：追加扫描不销毁不动当前条图/回退（2026-10-29 多宠接入——蛋期目录+本宠目录两段加载）</summary>
        public void LoadDir(string dir, bool append = false)
        {
            if (!append)
            {
                // 显式释放旧纹理：clips.Clear() 只清引用不销毁 Texture2D——
                // 将来切换宠物/热重载若不销毁会累积原生内存泄漏
                foreach (Clip old in clips.Values)
                {
                    if (old != null && old.tex != null) UnityEngine.Object.Destroy(old.tex);
                }
                clips.Clear();
                current = null;
                fallback = null;
            }
            if (!Directory.Exists(dir))
            {
                LoadStatus = "缺素材目录 " + dir;
                return;
            }
            string[] files = Directory.GetFiles(dir, "*.png");
            if (files.Length == 0)
            {
                LoadStatus = "无可用 PNG（" + dir + "）";
                return;
            }
            Array.Sort(files); // 确定性：同目录多图时回退对象稳定

            int rejected = 0;   // 非法条图计数（宽度不足/不整除）
            Clip firstLoaded = null;  // 排序首个加载成功的引用（不靠字典枚举序取回退，GPT 评审 P1）
            for (int i = 0; i < files.Length; i++)
            {
                Texture2D tex = null;
                try
                {
                    string stem = Path.GetFileNameWithoutExtension(files[i]);
                    // 动作名_帧数：idle_4→idle/4帧；尾段非数字→整名 1 帧
                    string action = stem;
                    int fc = 1;
                    int us = stem.LastIndexOf('_');
                    int n;
                    if (us >= 0 && int.TryParse(stem.Substring(us + 1), out n) && n > 0 && n <= 60)
                    {
                        fc = n;
                        action = stem.Substring(0, us);
                    }
                    if (clips.ContainsKey(action)) continue; // 同名动作取排序首个

                    // linear 纹理：工程为 Linear 色彩空间，IMGUI(GUI.DrawTexture) 画 sRGB 纹理会被压暗
                    // （EmojiImageCache 同结论：IMGUI 需 linear 变体防偏黑，条图仅走 2D 绘制路径）
                    tex = new Texture2D(2, 2, TextureFormat.ARGB32, false, true);
                    // 注：LoadImage 从字节加载的纹理天然可读写（GetPixels32 安全）
                    if (!UnityEngine.ImageConversion.LoadImage(tex, File.ReadAllBytes(files[i])))
                    {
                        UnityEngine.Object.Destroy(tex);
                        rejected++;
                        continue;
                    }

                    // 条图合法性（GPT 评审 P1）：声明帧数必须能整除纹理宽度且每帧≥1px，
                    // 否则 cellW=0/截帧错位——拒绝该图不拖垮整包
                    if (fc > tex.width || tex.width % fc != 0)
                    {
                        UnityEngine.Object.Destroy(tex);
                        rejected++;
                        continue;
                    }

                    Clip c = new Clip();
                    c.name = action;
                    c.tex = tex;
                    c.frameCount = fc;
                    DefaultActionConfig(action, out c.frameRate, out c.loop);
                    ScanShape(c);
                    clips[action] = c;
                    if (firstLoaded == null) firstLoaded = c;
                    tex = null; // 已入字典，所有权转移
                }
                catch
                {
                    // 单文件失败跳过不拖垮整包；已创建未入字典的纹理就地释放防泄漏
                    if (tex != null) UnityEngine.Object.Destroy(tex);
                    rejected++;
                }
            }

            if (clips.Count == 0)
            {
                LoadStatus = rejected > 0 ? "素材全部不可用（" + rejected + " 个非法）" : "素材全部解码失败";
                return;
            }
            if (!append)
            {
                Clip firstIdle;
                clips.TryGetValue("idle", out firstIdle);
                fallback = firstIdle != null ? firstIdle : firstLoaded;   // 无 idle 回退=排序首个成功加载的（确定性）
                current = fallback;
                frameIdx = 0;
            }
            LoadStatus = clips.Count + " 个动作(" + CurrentAction + ")" + (rejected > 0 ? " 拒绝" + rejected + "个非法" : "");
        }

        /// <summary>帧率/循环默认表（代码侧统一手感，无配置文件）</summary>
        private static void DefaultActionConfig(string action, out float rate, out bool loop)
        {
            switch (action)
            {
                case "idle":  rate = 6f;  loop = true;  break;
                case "sleep": rate = 4f;  loop = true;  break;
                case "drag":  rate = 10f; loop = true;  break;
                case "fly":   rate = 10f; loop = true;  break;
                case "happy": rate = 8f;  loop = false; break;
                case "shock": rate = 8f;  loop = false; break;
                case "dizzy": rate = 6f;  loop = false; break;
                case "crack": rate = 6f;  loop = false; break;
                default:      rate = 6f;  loop = true;  break;
            }
        }

        /// <summary>冻结在指定帧（眨眼常驻睁眼帧/切闭眼帧用）；负数解除冻结</summary>
        public void Hold(int frameIndex)
        {
            if (current == null) return;
            holdFrame = frameIndex;
            if (holdFrame >= 0)
            {
                frameIdx = Mathf.Clamp(holdFrame, 0, current.frameCount - 1);
            }
        }

        /// <summary>取消当前一次性动作的完成回调（GPT 五轮 P1）：宿主清理瞬态时调用——
        /// keepIfMissing 保持当前条图时旧 onDone 仍挂着，阶段已切换后回调再触发会误改宿主状态；循环动作无回调不操作</summary>
        public void CancelOneShot()
        {
            if (current != null && !current.loop) onDone = null;
        }

        /// <summary>
        /// 播放动作。keepIfMissing=true：动作素材缺失时保持当前条图不动（宿主的
        /// 阶段素材/当前显示优先）；=false 时缺失回退 idle（再缺回退首个）。
        /// 切换动作解除帧冻结
        /// </summary>
        public void Play(string action, Action doneCallback = null, bool keepIfMissing = false)
        {
            if (clips.Count == 0) return;
            Clip target;
            if (!clips.TryGetValue(action, out target))
            {
                if (keepIfMissing) return; // 缺失保持：不降级回退，宿主显示不跳变
                target = fallback;
                if (target == null) return;
            }
            if (current == target && target.loop)
            {
                return; // 循环动作正在播：不打断（idle 重播不闪回第一帧）
            }
            current = target;
            holdFrame = -1;
            frameIdx = 0;
            frameTimer = 0f;
            onDone = target.loop ? null : doneCallback;
        }

        /// <summary>帧推进（宿主 Update 调用；一次性动作播完触发回调；帧冻结时不推进）</summary>
        public void Tick(float dt)
        {
            if (current == null) return;
            if (holdFrame >= 0) return;
            float period = 1f / Mathf.Max(1f, current.frameRate);

            if (current.frameCount <= 1)
            {
                // 单帧条图：一次性动作在一个帧周期后结束
                if (!current.loop)
                {
                    frameTimer += dt;
                    if (frameTimer >= period) { frameTimer = 0f; FireDone(); }
                }
                return;
            }

            frameTimer += dt;
            while (frameTimer >= period)
            {
                frameTimer -= period;
                frameIdx++;
                if (frameIdx >= current.frameCount)
                {
                    if (current.loop) frameIdx = 0;
                    else { frameIdx = current.frameCount - 1; FireDone(); break; }
                }
            }
        }

        private void FireDone()
        {
            Action cb = onDone;
            onDone = null;
            if (cb != null) cb();
        }

        /// <summary>
        /// 一次性 alpha 轮廓扫描（该条图首帧区域）：不透明包围盒 →
        /// 中心/半宽/半高（单帧纹理比例）。球图 rx≈ry 即圆碰撞；
        /// 不同动作各自缓存，切换动作碰撞轮廓跟着切。全透明=整帧矩形兜底
        /// </summary>
        private static void ScanShape(Clip c)
        {
            if (c.tex == null || c.tex.width == 0 || c.tex.height == 0) return;

            int cellW = c.tex.width / c.frameCount;
            int minX = int.MaxValue, minY = int.MaxValue, maxX = -1, maxY = -1;
            Color32[] px = c.tex.GetPixels32();
            for (int y = 0; y < c.tex.height; y++)
            {
                int row = y * c.tex.width;
                for (int x = 0; x < cellW; x++)
                {
                    if (px[row + x].a > AlphaThreshold)
                    {
                        if (x < minX) minX = x;
                        if (x > maxX) maxX = x;
                        if (y < minY) minY = y;
                        if (y > maxY) maxY = y;
                    }
                }
            }
            if (maxX < minX) return; // 全透明：保持整帧矩形

            c.shapeCx = (minX + maxX + 1) * 0.5f / cellW;
            c.shapeCy = (minY + maxY + 1) * 0.5f / c.tex.height;
            c.shapeRx = (maxX - minX + 1) * 0.5f / cellW;
            c.shapeRy = (maxY - minY + 1) * 0.5f / c.tex.height;
        }
    }
}
