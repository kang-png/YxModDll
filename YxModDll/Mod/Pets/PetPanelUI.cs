// Adapted with permission from Haoren-x/testdify fd14ae9, HumanMod/PetPanelUI.cs.
using System.Globalization;
using System.Collections.Generic;
using System.IO;
using Multiplayer;
using UnityEngine;

namespace YxModDll.Mod.Pets
{
    /// <summary>宠物面板页面（导航状态；与 UI.petDisplayMode 显示档严格分离——GPT 评审定稿）</summary>
    public enum PetPanelPage { Home, Pets, Shop, Settings }

    /// <summary>
    /// 宠物主面板 UI（GPT 面板方案落地，2026-10-28 用户拍板四页框架一次搭全）：
    /// 单窗口+页面切换，不搞多个 GUI.Window 抢焦点/hotControl。
    ///
    /// 布局（360×430 起点，按游戏截图再调）：
    /// - 头部：宠物名·阶段+百分比（左）/ 关闭 ×（右，=petWindowOn false）
    /// - 中部：首页=互动舞台+成长信息+孵化按钮；宠物/商城/设置三页
    /// - 底部：四页导航常显（当前页按钮置灰）
    ///
    /// 规则（GPT 评审采纳）：
    /// - 舞台复用 pet.DrawAndInteract 不另造宠物 UI；切页面不重置宠物物理/动画
    /// - 成长数据只读自 PetGrowth，不建平行状态；进度条绑真实 HatchProgress
    /// - 设置页显示模式=单按钮三档循环（UI.petDisplayMode：关/散养/联机），不另立变量
    /// - OnGUI 同帧多次执行：动态文案全部 int-key 缓存化（零每帧 GC 红线）
    /// - 孵化按钮（用户决策）：蛋进度满不自动破壳，首页浮现"孵化"按钮手动触发
    /// </summary>
    public class PetPanelUI
    {
        // ---- 布局常量（PetSystem.PetAreaRect 屏幕换算共用 StageLocal） ----
        public const float WinW = 360f, WinH = 398f;
        /// <summary>宠物面板整体缩放（面板+字号+宠物等比；PetSystem 叠乘进 GUI.matrix，
        /// 文字矢量重栅格化不模糊）。设置页滑条可调 1.0~1.6，默认 1.2——会话级不持久化，重启回默认</summary>
        public static float PetScale = 1.8f;
        /// <summary>互动舞台（窗口局部坐标；mode 1 时 PetSystem 换算屏幕坐标喂 Pet2D）</summary>
        public static readonly Rect StageLocal = new Rect(12f, 30f, 336f, 246f);
        private const float NavY = 361f, NavH = 28f;   // 导航高 28（2026-10-29 缩小后 y+1.5 居中于原 32 区域）

        private static readonly string[] NavNames = { "首页", "宠物", "商城", "设置" };
        private static readonly PetPanelPage[] NavPages =
        {
            PetPanelPage.Home, PetPanelPage.Pets, PetPanelPage.Shop, PetPanelPage.Settings
        };
        private static readonly string[] EggStageNames = { "", "蛋壳完好", "出现裂纹", "破壳在即" };

        // 进度条/孵化按钮配色（蛋三态渐变+就绪金色——用户决策：完好嫩绿→裂纹橙→在即红→就绪金）
        private static readonly Color BarGreen = new Color(0.35f, 0.8f, 0.45f);
        private static readonly Color BarOrange = new Color(1f, 0.62f, 0.2f);
        private static readonly Color BarRed = new Color(0.95f, 0.3f, 0.38f);
        private static readonly Color BarGold = new Color(1f, 0.82f, 0.08f);

        // 首页状态行反馈文案（完整富文本常量，直选零拼接）
        private static readonly string TipEggHatch =
            "<size=10><color=#FFFFFF>继续与宠物互动，积累孵化进度（点按/超速/存档点/进房等）</color></size>";
        private static readonly string TipBabyGrow =
            "<size=10><color=#FFFFFF>继续互动积累成长进度，成熟后解锁专属动作与表情</color></size>";
        private static readonly string TipBondGrow =
            "<size=10><color=#FFFFFF>继续陪伴积累亲密度，升级解锁称号、动作频率与专属内容</color></size>";
        private static readonly string TipBondMaxed =
            "<size=10><color=#FFD700>满级「挚友」达成！享受自由陪伴，收藏内容后续版本继续添加</color></size>";

        private PetPanelPage currentPage = PetPanelPage.Home;

        // ---- 文案缓存（int-key 变化才重建，防 OnGUI 每帧 Format 分配） ----
        private int cachedHeaderKey = -1;
        private string cachedHeader;
        private int cachedInfoKey = -1;
        private string cachedInfoL, cachedInfoR;
        private int cachedCardKey = -1;
        private string cachedCardL1, cachedCardL2, cachedCardL3;
        // 宠物列表缓存（2026-10-29 多宠接入：key=各宠是否当前的组合位，切换后全行重建；滚动版解除 2 行上限）
        private int cachedPetListKey = -1;
        private readonly string[] cachedPetRows = new string[PetCatalog.All.Length];
        // 皮肤列表缓存（2026-10-29 皮肤机制：key=当前宠下标+装备皮肤下标；容量 16——
        // 2026-11-01 卡皮巴拉上线（5 套）并预留用户预告的大量后续皮肤（原皮+幼崽装+14 套商城位））
        private int cachedSkinKey = -1;
        private readonly string[] cachedSkinRows = new string[16];
        // 商城页缓存（2026-10-29 商城：余额/商品行/零食行——OnGUI 零分配红线）
        private int cachedShopCoins = -1;
        private string cachedShopBalance;
        private int cachedShopKey = -1;
        // 行容量 30（2026-11-01 卡皮巴拉上架后商品 21 件；用户预告后续还有大量皮肤——
        // 再加商品超出 30 时需同步扩三个数组）
        private readonly string[] cachedShopRows = new string[30];
        private readonly int[] cachedShopRowItems = new int[30];
        private readonly string[] cachedShopRowPrices = new string[30];   // 价格行独立缓存（2026-11-01 价格+按钮同行排版）
        private int cachedShopRowCount;
        private int cachedShopPetCount;   // 前段宠物行数（2026-10-30 分区：行序=先宠物后皮肤，绘制按此拆两段）
        private int cachedSnackKey = -1;
        // 消耗品区三件套卡文缓存（2026-10-31 定稿：心情零食/亲密度零食/孵化器具——小食档已砍；OnGUI 零分配红线）
        private readonly string[] cachedConsTexts = new string[3];
        private readonly string[] cachedConsBuyTexts = new string[3];
        // 消耗品商品 ID/缩略图动作名（2026-10-31 GPT 评审 #19：原方法内每帧新建 3 数组违反 OnGUI
        // 零 GC 红线——ids/thumbs 恒定提 static readonly；库存是每帧变化值直接读局部变量不再建数组）
        private static readonly string[] ConsIds = { "snack", "bond_l", "incubator" };
        private static readonly string[] ConsThumbs = { "snack", "bond_l", "incubator" };
        /// <summary>宠物页滚动位置（2026-10-29 用户要求：皮肤列表进宠物页，内容超窗加滚动条）</summary>
        private Vector2 petsScroll;
        /// <summary>商城页滚动位置（2026-10-30 用户要求改全量滚动：零食+宠物+皮肤全进滚动视图，余额行固定不动）</summary>
        private Vector2 shopScroll;
        /// <summary>右对齐文字样式（首页右列/宠物卡片心情共用——2026-10-29 用户要求；懒建一次）</summary>
        private GUIStyle infoRStyle;
        /// <summary>列表缩略图（2026-10-29 用户要求列表带图）：条图帧 0 当头像，
        /// UI 独立加载一份（Pet2D 切宠会 Destroy 自己的纹理，不可共用）；null=无图哨兵防重复扫描</summary>
        private class PetThumb
        {
            public Texture2D tex;
            public int frames;
        }
        private readonly Dictionary<string, Dictionary<string, PetThumb>> thumbCache = new Dictionary<string, Dictionary<string, PetThumb>>();   // 嵌套：petId→action→图（现成引用做 key，OnGUI 零拼接）
        private readonly Dictionary<string, string[]> petDirFilesCache = new Dictionary<string, string[]>();   // 宠物目录文件列表（每宠扫一次）
        /// <summary>居中标签样式（进度条/心情条内嵌释义、卡片两行文字共用——2026-10-30 收拢进 CenterStyle() 懒建）</summary>
        private GUIStyle moodBarStyle;
        // 手感滑条缓存（[滑条下标]：值 0.01 精度 key/值文本/标签富文本首帧构建一次——零拼接分配）
        private readonly int[] sliderKeys = new int[5];
        private readonly string[] sliderTexts = new string[5];
        private readonly string[] sliderLabels = new string[5];
        // 面板大小输入框内容（2026-10-29 滑条改输入框+保存：编辑期间不回刷，保存才应用）
        private string petScaleInput = "";
        // 改名编辑态（2026-10-30 用户要求：当前宠卡片第一行名字处直接改名）：编辑期间不回刷（petScaleInput 同款）；
        // 切宠/取消即退出编辑态（防确认落到新宠头上）
        private bool editingName;
        private string nameInput = "";
        // 名字缓存判脏（头部/当前宠卡片）：名字任意字符塞不进 int key 位，独立字符串比较
        private string cachedHeaderName;
        private string cachedCardName;
        // 显示模式按钮文案缓存（2026-10-30 显示档改版：key=档位*2|解锁位——OnGUI 零拼接）
        private int cachedDispBtnKey = -1;
        private string cachedDispBtnLabel;
        private string cachedDispHint;

        /// <summary>心情描述词（三态——迟滞判定自当前宠 PetMoodProfile，cupcake 58 即开心/高冷 80 才开心）</summary>
        private static string MoodWord()
        {
            PetMoodState s = PetGrowth.MoodState;
            return s == PetMoodState.Happy ? "开心" : (s == PetMoodState.Low ? "低落" : "平静");
        }
        /// <summary>心情条颜色（三态绿/黄/红——迟滞不闪色）</summary>
        private static Color MoodColor()
        {
            PetMoodState s = PetGrowth.MoodState;
            return s == PetMoodState.Happy ? new Color(0.35f, 0.8f, 0.45f)
                : (s == PetMoodState.Low ? new Color(0.95f, 0.3f, 0.38f) : new Color(1f, 0.75f, 0.15f));
        }
        /// <summary>居中标签样式（进度条/心情条内嵌释义、卡片两行文字共用；懒建一次——OnGUI 零分配红线）</summary>
        private GUIStyle CenterStyle()
        {
            if (moodBarStyle == null)
            {
                moodBarStyle = new GUIStyle(GUI.skin.label);
                moodBarStyle.alignment = TextAnchor.MiddleCenter;
            }
            return moodBarStyle;
        }
        /// <summary>
        /// 素材目录变更通知（下载完成后经 PetSystem.OnPetAssetsDownloaded 调）：
        /// 清目录扫描+缩略图两级缓存（缩略纹理销毁防泄漏），下次 OnGUI 重扫目录，
        /// 新下载的条图/皮肤立即可见，无需重启
        /// </summary>
        public void ClearAssetCaches()
        {
            foreach (Dictionary<string, PetThumb> perPet in thumbCache.Values)
            {
                foreach (PetThumb t in perPet.Values)
                {
                    if (t != null && t.tex != null) UnityEngine.Object.Destroy(t.tex);
                }
            }
            thumbCache.Clear();
            petDirFilesCache.Clear();
        }
        /// <summary>列表缩略图懒加载（2026-10-29 用户拍板：条图帧 0 当头像，不做独立缩略素材）。
        /// 加载后 CPU 降采样成 48×67 小纹理再销毁条图（内存 2.4MB→~13KB/张，缩略图缩放更干净）；
        /// 目录文件列表每宠只扫一次；找不到条图返回 null 哨兵（缓存住，防 OnGUI 每帧重复 IO）</summary>
        private PetThumb GetThumb(string petId, string action)
        {
            Dictionary<string, PetThumb> perPet;
            if (!thumbCache.TryGetValue(petId, out perPet))
            {
                perPet = new Dictionary<string, PetThumb>();
                thumbCache[petId] = perPet;
            }
            PetThumb t;
            if (perPet.TryGetValue(action, out t)) return t;
            try
            {
                string dir = Path.Combine(Path.Combine(PetPaths.BepInExRoot, "pets"), petId);
                string[] files;
                if (!petDirFilesCache.TryGetValue(petId, out files))
                {
                    files = Directory.Exists(dir) ? Directory.GetFiles(dir, "*.png") : new string[0];
                    petDirFilesCache[petId] = files;
                }
                string prefix = action + "_";
                for (int i = 0; i < files.Length; i++)
                {
                    string stem = Path.GetFileNameWithoutExtension(files[i]);
                    // 动作名_帧数：mature_11 → action=mature/11 帧；mature_草莓_? → action=mature_草莓（尾段纯数字才认，
                    // 也防 "mature_" 误吃 "mature_草莓_11"——TryParse 失败继续找）
                    if (!stem.StartsWith(prefix)) continue;
                    int n;
                    if (!int.TryParse(stem.Substring(prefix.Length), out n) || n <= 0) continue;
                    Texture2D tex = new Texture2D(2, 2, TextureFormat.ARGB32, false);
                    if (tex.LoadImage(File.ReadAllBytes(files[i])))
                    {
                        t = new PetThumb { tex = DownscaleFrame0(tex, n), frames = 1 };
                    }
                    UnityEngine.Object.Destroy(tex);   // 条图使命完成（无论成功与否都不留大图）
                    break;
                }
            }
            catch { }
            perPet[action] = t;   // 含 null（无图哨兵）
            return t;
        }
        /// <summary>缩略目标尺寸（宽×高，格 200×279 比例——卡片图 48×67 即此比例）</summary>
        private const int ThumbW = 48, ThumbH = 67;
        /// <summary>取条图帧 0 区域双线性降采样成小纹理（src 加载后必须销毁，调用方负责）。
        /// Unity 2017 无 Graphics.Blit 到非 RT 纹理的便捷路径，用 GetPixels32+手写双线性（一次 CPU 成本换常驻内存 180 倍降）</summary>
        private static Texture2D DownscaleFrame0(Texture2D src, int frames)
        {
            int cellW = src.width / frames;
            if (cellW <= 0 || src.height <= 0) return null;
            Color32[] srcPix = src.GetPixels32();   // 全图一次读回（RGBA32 直拷，加载即该格式）
            Color32[] dstPix = new Color32[ThumbW * ThumbH];
            for (int y = 0; y < ThumbH; y++)
            {
                // 源坐标（帧 0 区域内）：dst 整数坐标 → src 浮点中心（+0.5 防整体偏移半像素）
                float sy = (y + 0.5f) * src.height / ThumbH - 0.5f;
                int y0 = Mathf.Clamp((int)sy, 0, src.height - 1);
                int y1 = Mathf.Min(y0 + 1, src.height - 1);
                float fy = Mathf.Clamp01(sy - y0);
                for (int x = 0; x < ThumbW; x++)
                {
                    float sx = (x + 0.5f) * cellW / ThumbW - 0.5f;
                    int x0 = Mathf.Clamp((int)sx, 0, cellW - 1);
                    int x1 = Mathf.Min(x0 + 1, cellW - 1);
                    float fx = Mathf.Clamp01(sx - x0);
                    Color32 a = srcPix[y0 * src.width + x0];
                    Color32 b = srcPix[y0 * src.width + x1];
                    Color32 c = srcPix[y1 * src.width + x0];
                    Color32 d = srcPix[y1 * src.width + x1];
                    dstPix[y * ThumbW + x] = Color32.Lerp(
                        Color32.Lerp(a, b, fx), Color32.Lerp(c, d, fx), fy);
                }
            }
            // linear 纹理：IMGUI 绘制防偏黑（同 PetAnim.LoadDir / EmojiImageCache 结论）
            Texture2D dst = new Texture2D(ThumbW, ThumbH, TextureFormat.ARGB32, false, true);
            dst.SetPixels32(dstPix);
            dst.Apply(false, false);   // 不生成 mipmap（缩略图固定 48×67 显示，无需）
            return dst;
        }
        /// <summary>卡片式画缩略图（2026-10-30 用户改定：一行两卡，图上文下）。
        /// 图水平居中贴卡片顶部（高 67），无图静默跳过（文字照常显示）</summary>
        private static void DrawThumb(PetThumb t, Rect card)
        {
            if (t == null || t.tex == null) return;
            Rect r = new Rect(card.x + (card.width - 48f) * 0.5f, card.y + 4f, 48f, 67f);
            GUI.DrawTexture(r, t.tex);
        }
        /// <summary>亲密度等级奖励文案（下标=到达该级解锁；Lv.2/3/5/10 真节点——
        /// Lv.5「老朋友」=换装功能大奖励：自由换皮肤+幼崽装，用户决策 2026-10-29）</summary>
        private static readonly string[] BondNextRewards =
        {
            "", "", "行为更活跃（溜达/闲聊）", "亲昵闲聊台词", "", "「老朋友」+自由换装", "", "", "", "", "满级称号「挚友」"
        };
        /// <summary>亲密度称号（GPT 五轮语义修正：Lv.5+「老朋友」/ Lv.10 未满「挚友之路」/ 真满级 2100 才「挚友」）</summary>
        private static string BondTitleWord(int lv, bool maxed)
        {
            if (maxed) return "「挚友」";                 // 达 2100 真满级
            if (lv >= 10) return "「挚友之路」";         // 进最后一级但未冲满
            return lv >= 5 ? "「老朋友」" : "";
        }

        /// <summary>窗口内容绘制（PetSystem.PetWindowFunc 全权委托；pet=PetSystem.Pet）</summary>
        public void DrawWindow(Pet2D pet)
        {
            // 面板背景（2026-10-29 用户要求外观对齐主面板：窗口已改 GUIStyle.none 无边框，
            // 背景在此自绘——纯色半透明跟随系统 panelBgColor/panelBgAlpha，主面板同款 DrawPanelBg）
            PetHostUI.DrawPanelBg(new Rect(0f, 0f, WinW, WinH));
            DrawHeader();
            switch (currentPage)
            {
                case PetPanelPage.Pets: DrawPetsPage(); break;
                case PetPanelPage.Shop: DrawShopPage(); break;
                case PetPanelPage.Settings: DrawSettingsPage(); break;
                default: DrawHomePage(pet); break;
            }
            DrawNavigation();
            // 拖动条避开左侧标题与右上关闭钮（GPT 提醒：加关闭钮后须缩小 DragWindow）
            GUI.DragWindow(new Rect(20f, 0f, WinW - 46f, 22f));
        }

        // ---- 头部 ----

        private void DrawHeader()
        {
            // 关闭 ×：与主面板宠物按钮一致（只关窗口，不动显示档——散养/联机照常）
            if (PetHostUI.Button(new Rect(WinW - 26f, 2f, 22f, 20f), "×"))
            {
                PetHostUI.petWindowOn = false;
            }
            // 标题：蛋/幼崽=阶段进度%；成熟期=亲密度 Lv.x+称号（int-key 缓存；maxed 位防 2099.5→100% 时满级称号不刷新）
            bool ready = PetGrowth.HatchReady;
            bool maxed = PetGrowth.BondMaxed;
            int stage = PetGrowth.CurrentStage;
            int bondLv = PetGrowth.BondLevel;
            int key = (stage << 14) | (bondLv << 9) | (Mathf.RoundToInt(PetGrowth.StageProgress * 100f) << 2) | (ready ? 2 : 0) | (maxed ? 1 : 0);
            string dn = PetGrowth.DisplayName;   // 名字独立判脏（改名不改阶段数，key 不变也要刷新）
            if (key != cachedHeaderKey || dn != cachedHeaderName)
            {
                cachedHeaderKey = key;
                cachedHeaderName = dn;
                string stageName = StageDisplayName(ready);
                string pct;
                if (stage == PetGrowth.StageMature)
                {
                    pct = " · 亲密度 Lv." + bondLv + BondTitleWord(bondLv, maxed);
                }
                else
                {
                    pct = " · " + Mathf.RoundToInt(PetGrowth.StageProgress * 100f) + "%";
                }
                cachedHeader = "<size=12><b>" + dn + "</b> <size=10>" + stageName + pct + "</size></size>";
            }
            PetHostUI.Label(new Rect(8f, 3f, WinW - 36f, 20f), cachedHeader);
        }

        /// <summary>阶段显示名（蛋期孵化就绪时醒目提示）</summary>
        private static string StageDisplayName(bool ready)
        {
            int s = PetGrowth.CurrentStage;
            if (s == PetGrowth.StageEgg) return ready ? "<color=#FFD700>孵化就绪！</color>" : "蛋期";
            return s == PetGrowth.StageBaby ? "幼崽期" : "成熟期";
        }

        // ---- 首页：舞台+成长信息+孵化按钮 ----

        private void DrawHomePage(Pet2D pet)
        {
            // 互动舞台（复用 Pet2D，不另造 UI；切页返回不重置宠物物理/动画）
            Rect rt = StageLocal;
            GUI.Box(rt, "");
            // 舞台裁剪（2026-10-30 实测修复"飞行时宠物超出范围"）：飞行旋转时贴图四角（对角线）
            // 伸出舞台矩形压到标题/进度条。组内坐标=舞台相对——DrawAndInteract 全程按 area 相对
            // 运算（绘制/鼠标/命中），传 (0,0,宽,高) 无缝适配；气泡同被裁进舞台。
            // 全屏模式无面板边界不裁（DrawFullscreen 不包组，原样全屏）
            GUI.BeginGroup(rt);
            if (PetHostUI.petDisplayMode == 1)
            {
                // 散养双显（2026-10-30 显示档改版）：物理主场在全屏，舞台画全屏宠的镜像
                // （位置等比映射+同尺寸同特效，纯展示不收事件——真身在屏幕上可直接拖）
                pet.DrawMirror(new Rect(0f, 0f, rt.width, rt.height), UI.GuiScreenWidth / PetScale, UI.GuiScreenHeight / PetScale);
            }
            else
            {
                bool interacted = pet.DrawAndInteract(new Rect(0f, 0f, rt.width, rt.height));
                if (!interacted)
                {
                    string s = pet.StatusText;
                    if (s.StartsWith("缺") || s.StartsWith("无") || s.StartsWith("素材"))
                    {
                        PetHostUI.Label(rt, "<size=11>" + s + "</size>");
                    }
                }
            }
            GUI.EndGroup();

            // 成长信息区（只读 PetGrowth 真实数据；蛋=孵化/幼崽=成长/成熟=亲密度三态共用进度条）
            float y = rt.yMax + 6f;
            int stage = PetGrowth.CurrentStage;
            bool ready = PetGrowth.HatchReady;
            bool infoMaxed = PetGrowth.BondMaxed;
            int pct = Mathf.RoundToInt(PetGrowth.StageProgress * 100f);
            int eggIdx = stage == PetGrowth.StageEgg ? pet.EggVisualStage : 0;
            // maxed 位（GPT 五轮）：百分比四舍五入 2099.5 已显 100%，只靠 pct 变化会让"满级在望"永远不刷成"满级达成"
            // moodTen（2026-10-29 顺手修）：幼崽 R 列显示心情数值，key 原先不含 mood 位→心情文本不实时刷新；
            // 含三态位（GPT P2）：迟滞下 57.9→58.0 数值同 key 但态变（乐天 58 进开心），不含态位不刷新
            int moodTen = stage == PetGrowth.StageBaby
                ? Mathf.RoundToInt(PetGrowth.Mood * 0.1f) * 4 + (int)PetGrowth.MoodState : 0;
            int key = (stage << 17) | (pct << 9) | (eggIdx << 6) | (ready ? 32 : 0) | (infoMaxed ? 16 : 0) | moodTen;
            if (key != cachedInfoKey)
            {
                cachedInfoKey = key;
                if (stage == PetGrowth.StageEgg)
                {
                    cachedInfoL = "<size=11>孵化进度 " + pct + "%</size>";
                    cachedInfoR = ready
                        ? "<size=11><color=#FFD700>点击下方按钮孵化</color></size>"
                        : "<size=10><color=#FFFFFF>" + EggStageNames[eggIdx] + "</color></size>";
                }
                else if (stage == PetGrowth.StageBaby)
                {
                    cachedInfoL = "<size=11>成长进度 " + pct + "%</size>";
                    cachedInfoR = "<size=10><color=#FFFFFF>心情 " + Mathf.RoundToInt(PetGrowth.Mood) + " · " + MoodWord() + "</color></size>";
                }
                else
                {
                    // 成熟期：亲密度等级体系（GPT 定稿；Lv.2/3/5/10 真奖励节点，其余级进度反馈）
                    int lv = PetGrowth.BondLevel;
                    cachedInfoL = "<size=11>亲密度 Lv." + lv + BondTitleWord(lv, infoMaxed) + " · " + pct + "%</size>";
                    if (PetGrowth.BondMaxed)
                    {
                        cachedInfoR = "<size=10><color=#FFD700>满级达成！感谢一路陪伴</color></size>";
                    }
                    else if (lv >= BondNextRewards.Length - 1)
                    {
                        // Lv.10 未满（1720~2100）：没有"下一级"，显示冲满级提示（GPT 四轮 P1：防"向 Lv.11 迈进"）
                        cachedInfoR = "<size=10><color=#FFD700>满级在望，继续陪伴冲「挚友」</color></size>";
                    }
                    else
                    {
                        int next = lv + 1;
                        string reward = next < BondNextRewards.Length ? BondNextRewards[next] : "";
                        // 2026-10-29 实测反馈：右侧解锁文案超宽被剪裁——前缀缩短（去"下一级"）+ 右区加宽（见下方 Label 布局）
                        cachedInfoR = reward.Length > 0
                            ? "<size=10><color=#FFFFFF>Lv." + next + " 解锁：" + reward + "</color></size>"
                            : "<size=10><color=#FFFFFF>继续陪伴，向 Lv." + next + " 迈进</color></size>";
                    }
                }
            }
            PetHostUI.Label(new Rect(12f, y, 200f, 20f), cachedInfoL);
            if (infoRStyle == null)
            {
                infoRStyle = new GUIStyle(GUI.skin.label);   // 懒建一次（OnGUI 零分配红线）
                infoRStyle.alignment = TextAnchor.UpperRight;
            }
            PetHostUI.Label(new Rect(156f, y, 192f, 20f), cachedInfoR, infoRStyle);   // 右列贴面板右缘（用户要求）

            // 进度条（自绘背景+前景色块，零 GC；蛋期随三态渐变+就绪金色 / 幼崽青蓝 / 成熟亲密度紫粉）
            {
                float p = PetGrowth.StageProgress;
                GUI.Box(new Rect(12f, y + 22f, 250f, 14f), "");
                Color old = GUI.color;
                if (stage == PetGrowth.StageEgg)
                {
                    GUI.color = ready ? BarGold : (eggIdx >= 3 ? BarRed : (eggIdx == 2 ? BarOrange : BarGreen));
                }
                else if (stage == PetGrowth.StageBaby)
                {
                    GUI.color = new Color(0.3f, 0.6f, 0.95f); // 幼崽成长：青蓝
                }
                else
                {
                    GUI.color = new Color(0.85f, 0.45f, 0.95f); // 成熟亲密度：紫粉
                }
                // 前景改 whiteTexture 自绘（2026-10-29 实测反馈：GUI.Box 灰纹理与 GUI.color 相乘，颜色被灰底吃掉几乎看不出——白色纹理相乘才是精确目标色）
                if (p > 0.003f) GUI.DrawTexture(new Rect(14f, y + 24f, 246f * p, 10f), Texture2D.whiteTexture);
                GUI.color = old;
                // 条内嵌释义（2026-10-29 用户要求：主进度条与心情条对齐——蛋/幼崽/成熟各阶段语义词，
                // 三词直接选零拼接；居中样式复用 moodBarStyle（同为条内嵌白字））
                // rect 上移且加高（2026-10-29 反馈：上移后底部剪裁——y+18 高 18 覆盖条区，居中后字心 y+27 仍比原始高 2px）
                PetHostUI.Label(new Rect(12f, y + 18f, 250f, 18f),
                    stage == PetGrowth.StageEgg ? "<size=9><color=#FFFFFF>孵化进度</color></size>"
                    : (stage == PetGrowth.StageBaby ? "<size=9><color=#FFFFFF>成长进度</color></size>"
                    : "<size=9><color=#FFFFFF>亲密度</color></size>"), CenterStyle());
                // 迷你心情条（2026-10-29 用户要求"心情移到首页"：三态配色绿/黄/红；宠物页保留数值文本）
                GUI.Box(new Rect(270f, y + 22f, 78f, 14f), "");
                Color oldM = GUI.color;
                GUI.color = MoodColor();
                if (PetGrowth.Mood > 0.003f) GUI.DrawTexture(new Rect(272f, y + 24f, 74f * PetGrowth.Mood * 0.01f, 10f), Texture2D.whiteTexture);
                GUI.color = oldM;
                // 条内嵌释义（2026-10-29 用户要求：光秃秃的条看不出是心情——白字居中，静态常量零分配；
                // 白字在深色条底/绿黄红填充上都可读）
                PetHostUI.Label(new Rect(270f, y + 18f, 78f, 18f), "<size=9><color=#FFFFFF>心情</color></size>", CenterStyle());

                // 状态行固定 y+40 高 30（各状态底边一致无空洞，布局收紧）
                if (stage == PetGrowth.StageEgg && ready)
                {
                    // 金色孵化按钮（backgroundColor 着色默认按钮纹理，深棕字对比；
                    // 2026-10-29 实测反馈"只看出一层淡金"：按钮纹理灰底吃色，加 GUI.color 双通道相乘让金色吃满）
                    Color oldBg = GUI.backgroundColor;
                    Color oldBtnC = GUI.color;
                    GUI.backgroundColor = BarGold;
                    GUI.color = BarGold;
                    if (PetHostUI.Button(new Rect(115f, y + 41.5f, 130f, 27f),
                        "<color=#4A3000><size=14><b>孵 化 ！</b></size></color>"))
                    {
                        PetGrowth.TriggerHatch();
                    }
                    GUI.color = oldBtnC;
                    GUI.backgroundColor = oldBg;
                }
                else
                {
                    // 完整富文本常量直选（零拼接分配）；行高 22（2026-10-29 实测反馈底部剪裁：size=10 中文富文本 18px 仍发紧）
                    PetHostUI.Label(new Rect(12f, y + 47f, 336f, 22f),
                        stage == PetGrowth.StageEgg ? TipEggHatch
                        : (stage == PetGrowth.StageBaby ? TipBabyGrow
                        : (PetGrowth.BondMaxed ? TipBondMaxed : TipBondGrow)));
                }
            }
        }

        // ---- 我的宠物页 ----

        private void DrawPetsPage()
        {
            PetHostUI.Label(new Rect(12f, 34f, 200f, 22f), "<size=13><b>我的宠物</b></size>");

            // 滚动视图（2026-10-29 用户要求：皮肤列表进宠物页，内容超窗加滚动条；卡片→皮肤全滚动区）
            PetSkinDef[] skins = PetGrowth.Def.Skins;
            // 可见行数（2026-10-29 用户改定：只显示已拥有的宠物/皮肤，未购买不出现——购买统一走商城页）；
            // 当前宠防御性计入（正常 ActivatePet 已校验拥有，防旧档异常激活）
            string curPetId = PetGrowth.Def.PetId;
            int petCount = PetCatalog.All.Length;
            int ownedPetCount = 0;
            for (int p = 0; p < petCount; p++)
                if (PetEconomy.OwnsPet(PetCatalog.All[p].PetId) || PetCatalog.All[p].PetId == curPetId) ownedPetCount++;
            int ownedSkinCount = 0;
            for (int s = 0; s < skins.Length; s++)
                if (PetEconomy.OwnsSkin(curPetId, skins[s].action)) ownedSkinCount++;
            float contentH = 88f + ((ownedPetCount + 1) / 2) * 118f + 32f + ((ownedSkinCount + 1) / 2) * 118f + 12f;
            petsScroll = GUI.BeginScrollView(new Rect(6f, 62f, WinW - 12f, 292f), petsScroll, new Rect(0f, 0f, WinW - 32f, contentH));

            // 当前宠物卡片（2026-10-29 用户要求：合并阶段+心情两行信息，删"皮肤机制已接入/切换宠物"说明行）
            GUI.Box(new Rect(6f, 0f, 324f, 56f), "");
            // key 含 mood 位（一位小数+三态位，防迟滞态变不刷新——同首页 moodTen 手法；
            // 位分配：stage 2bit | bond 4bit | pct 7bit | mood 6bit(0~42)）
            int moodTen = Mathf.RoundToInt(PetGrowth.Mood * 0.1f) * 4 + (int)PetGrowth.MoodState;
            int key = (PetGrowth.CurrentStage << 17) | (PetGrowth.BondLevel << 13)
                | (Mathf.RoundToInt(PetGrowth.StageProgress * 100f) << 6) | moodTen;
            string dn = PetGrowth.DisplayName;   // 名字独立判脏（同头部——改名不改阶段数）
            if (key != cachedCardKey || dn != cachedCardName)
            {
                cachedCardKey = key;
                cachedCardName = dn;
                cachedCardL1 = "<size=12><b>" + dn + "</b> <size=10><color=#66CCFF>当前使用</color></size></size>";
                string stageName = PetGrowth.CurrentStage == PetGrowth.StageEgg
                    ? "蛋期 · 孵化 " + Mathf.RoundToInt(PetGrowth.StageProgress * 100f) + "%"
                    : (PetGrowth.CurrentStage == PetGrowth.StageBaby
                        ? "幼崽期 · 成长 " + Mathf.RoundToInt(PetGrowth.StageProgress * 100f) + "%"
                        : "成熟期 · 亲密度 Lv." + PetGrowth.BondLevel);
                cachedCardL2 = "<size=10>" + stageName + "</size>";
                cachedCardL3 = "<size=10><color=#FFFFFF>心情 " + Mathf.RoundToInt(PetGrowth.Mood) + " · " + MoodWord() + "</color></size>";
            }
            // 第一行（2026-10-30 用户要求：名字处直接改名）：编辑态原位换输入框+确定+取消（编辑期间不回刷）
            if (editingName)
            {
                GUI.SetNextControlName("petNameEdit");
                nameInput = GUI.TextField(new Rect(20f, 6f, 214f, 22f), nameInput, 8);
                // 回车=确定（命名控件聚焦时才判——防别的键盘事件误触）
                if (Event.current.isKey && (Event.current.keyCode == KeyCode.Return || Event.current.keyCode == KeyCode.KeypadEnter)
                    && GUI.GetNameOfFocusedControl() == "petNameEdit")
                {
                    PetGrowth.SetName(nameInput);
                    editingName = false;
                }
                if (PetHostUI.Button(new Rect(240f, 6f, 44f, 22f), "<size=10>确定</size>"))
                {
                    PetGrowth.SetName(nameInput);
                    editingName = false;
                }
                if (PetHostUI.Button(new Rect(288f, 6f, 42f, 22f), "<size=10>取消</size>")) editingName = false;
            }
            else
            {
                PetHostUI.Label(new Rect(20f, 8f, 262f, 20f), cachedCardL1);
                if (PetHostUI.Button(new Rect(286f, 6f, 44f, 22f), "<size=10>改名</size>"))
                {
                    nameInput = PetGrowth.DisplayName;   // 预填当前名（清空+确定=恢复默认名）
                    editingName = true;
                }
            }
            PetHostUI.Label(new Rect(20f, 32f, 160f, 22f), cachedCardL2);
            if (infoRStyle == null)
            {
                infoRStyle = new GUIStyle(GUI.skin.label);   // 懒建一次（首页/宠物卡片共用）
                infoRStyle.alignment = TextAnchor.UpperRight;
            }
            PetHostUI.Label(new Rect(140f, 32f, 180f, 22f), cachedCardL3, infoRStyle);   // 心情贴卡片右缘（用户要求）

            // 宠物列表（2026-10-29 用户改定：只显示已拥有的，购买走商城页）：当前宠置灰/其余点击切换；
            // 模块标签（2026-10-29 用户要求：与商城页"零食/永久商品"区标签同款）
            PetHostUI.Label(new Rect(6f, 64f, 320f, 20f), "<size=11><b>我的宠物</b></size>");
            int listKey = 7;
            for (int p = 0; p < petCount; p++)
                listKey = listKey * 31 + (PetCatalog.All[p].PetId == curPetId ? 2 : 0);
            listKey = listKey * 31 + PetGrowth.DisplayName.GetHashCode();   // 当前宠名字位（改名后列表行刷新）
            if (listKey != cachedPetListKey)
            {
                cachedPetListKey = listKey;
                for (int p = 0; p < petCount; p++)
                {
                    // 两行卡文（2026-10-30）：上行名字/下行状态——原先一行合并文字，卡片下半空一行被用户指出；
                    // 名字自定义优先：当前宠读内存，其余 ReadNameOnly 轻读存档（重建稀疏，IO 无虞）
                    string pn = PetCatalog.All[p].PetId == curPetId ? PetGrowth.DisplayName
                        : (PetSaveManager.ReadNameOnly(PetCatalog.All[p].PetId) ?? PetCatalog.All[p].DisplayName);
                    cachedPetRows[p] = PetCatalog.All[p].PetId == curPetId
                        ? "<size=11><b>" + pn + "</b></size>\n<size=10><color=#FF9900>当前</color></size>"
                        : "<size=11><b>" + pn + "</b></size>\n<size=10><color=#FFFFFF>点击切换</color></size>";
                }
            }
            // 卡片网格（2026-10-30 用户改定）：一行两卡 158×110（图 48×67 + 文字两行），间距 8
            int visRow = 0;
            for (int p = 0; p < petCount; p++)
            {
                if (!PetEconomy.OwnsPet(PetCatalog.All[p].PetId) && PetCatalog.All[p].PetId != curPetId) continue;   // 未拥有不显示
                bool wasEnabled = GUI.enabled;
                if (PetCatalog.All[p].PetId == curPetId) GUI.enabled = false;   // 当前宠置灰（同导航当前页模式）
                Rect card = new Rect(6f + (visRow % 2) * 166f, 88f + (visRow / 2) * 118f, 158f, 110f);
                if (PetHostUI.Button(card, ""))   // 空内容：缩略图+文字叠加绘制（Label 不消费鼠标，点击仍落按钮）
                {
                    editingName = false;   // 切宠退出改名编辑态（防确认落到新宠头上）
                    PetGrowth.ActivatePet(PetCatalog.All[p].PetId);
                    // P1 修复（GPT 评审）：本帧开头的 skins/curPetId 已是旧宠数据，皮肤列表不能再画——
                    // 结束本帧（ScrollView 必须配对关闭），下帧 OnGUI 读新宠数据
                    GUI.EndScrollView();
                    return;
                }
                DrawThumb(GetThumb(PetCatalog.All[p].PetId, "mature"), card);   // 头像=mature 帧 0
                PetHostUI.Label(new Rect(card.x, card.y + 72f, card.width, 36f), cachedPetRows[p], CenterStyle());   // 两行卡文居中
                GUI.enabled = wasEnabled;
                visRow++;
            }

            // 皮肤列表（2026-10-29 用户改定）：只显示已拥有的（原皮免费/亲密度解锁/商城购买），未购买不出现，购买走商城页；
            // 换装门槛不变：Lv.5 前整体禁用（显示但点了没反应）。同款两列卡片网格（2026-10-30）
            int petGridRows = (ownedPetCount + 1) / 2;
            float skinY = 88f + petGridRows * 118f + 8f;
            bool swapUnlocked = PetGrowth.BondLevel >= PetGrowth.SkinSwapLevel;
            PetHostUI.Label(new Rect(6f, skinY, 320f, 20f),
                swapUnlocked ? "<size=11>宠物皮肤</size>"
                : "<size=11>宠物皮肤 <size=10><color=#FFFFFF>（Lv.5 解锁自由换装）</color></size></size>");
            string curSkinAction = PetGrowth.CurrentSkin.action;
            int equippedIdx = -1;
            for (int s = 0; s < skins.Length && s < cachedSkinRows.Length; s++)
            {
                if (skins[s].action == curSkinAction) equippedIdx = s;
            }
            // key=当前宠+装备皮肤+换装解锁位（换皮/切宠/升级解锁后全行重建）
            int skinKey = ((curPetId.GetHashCode() * 31) + equippedIdx) * 2 + (swapUnlocked ? 1 : 0);
            if (skinKey != cachedSkinKey)
            {
                cachedSkinKey = skinKey;
                for (int s = 0; s < skins.Length && s < cachedSkinRows.Length; s++)
                {
                    // 两行卡文（2026-10-30）：上行名字/下行状态（同宠物卡）
                    cachedSkinRows[s] = s == equippedIdx
                        ? "<size=11><b>" + skins[s].name + "</b></size>\n<size=10><color=#FF9900>装备中</color></size>"
                        : "<size=11><b>" + skins[s].name + "</b></size>\n<size=10><color=#FFFFFF>点击装备</color></size>";
                }
            }
            int visSkinRow = 0;
            for (int s = 0; s < skins.Length && s < cachedSkinRows.Length; s++)
            {
                if (!PetEconomy.OwnsSkin(curPetId, skins[s].action)) continue;   // 未拥有不显示（购买走商城页）
                bool wasEnabled = GUI.enabled;
                if (s == equippedIdx || !swapUnlocked) GUI.enabled = false;   // 装备中置灰；换装未解锁（Lv.5 前）整体禁用
                Rect card = new Rect(6f + (visSkinRow % 2) * 166f, skinY + 24f + (visSkinRow / 2) * 118f, 158f, 110f);
                if (PetHostUI.Button(card, ""))   // 空内容：缩略图+文字叠加绘制
                {
                    if (s == equippedIdx) { }   // 置灰不可达
                    else if (PetGrowth.EquipSkin(skins[s].action))
                    {
                        if (PetGrowth.CurrentStage != PetGrowth.StageMature)
                        {
                            PetHostUI.Print(PetHostUI.Private("皮肤已记录，成熟后自动生效"));
                        }
                    }
                    else
                    {
                        PetHostUI.Print(PetHostUI.Private("该皮肤素材未部署（条图画好放入 pets 目录后生效）"));
                    }
                }
                DrawThumb(GetThumb(curPetId, skins[s].action), card);   // 皮肤条图帧 0
                PetHostUI.Label(new Rect(card.x, card.y + 72f, card.width, 36f), cachedSkinRows[s], CenterStyle());   // 两行卡文居中
                GUI.enabled = wasEnabled;
                visSkinRow++;
            }

            GUI.EndScrollView();
        }

        // ---- 商城页（2026-10-29 商城第一版：徽记/宠物解锁/皮肤解锁/心情零食） ----

        private void DrawShopPage()
        {
            PetHostUI.Label(new Rect(12f, 34f, 200f, 22f), "<size=13><b>商城</b></size>");

            // 余额行（int-key 缓存；2026-10-29 用户要求：去右侧徽记来源提示）
            int coins = PetEconomy.Coins;
            if (coins != cachedShopCoins)
            {
                cachedShopCoins = coins;
                cachedShopBalance = "<size=11>冒险徽记 <b><color=#FF9900>" + coins + "</color></b></size>";
            }
            PetHostUI.Label(new Rect(12f, 58f, 336f, 22f), cachedShopBalance);

            // 消耗品+宠物+皮肤全部进滚动视图（2026-10-30 用户要求：滚动条覆盖全部内容，原零食区固定在滚动外）
            // 2026-10-31 消耗品定稿：三件套（心情零食/亲密度零食/孵化器具）统一循环绘制——
            // 布局同原零食宽行卡（图左+文中+按钮右），孵化器具无使用按钮（孵化动作自动消耗）
            int snacks = PetEconomy.SnackCount;
            int bondL = PetEconomy.BondSnackLCount;
            int incub = PetEconomy.IncubatorCount;
            // 亲密度零食全阶段可喂（2026-10-31 用户要求）：当前阶段进度已满才置灰
            // （成熟满级/蛋就绪或破壳中/幼崽满格——同 UseBondSnack 校验，置灰条件与实际生效严格一致）
            int st = PetGrowth.CurrentStage;
            bool bondUsable = st == PetGrowth.StageMature ? !PetGrowth.BondMaxed
                : (st == PetGrowth.StageEgg ? (!PetGrowth.HatchReady && !PetGrowth.Hatching)
                : PetGrowth.StageProgress < 1f);
            ShopItem snack = ShopCatalog.Find("snack");
            ShopItem bondLItem = ShopCatalog.Find("bond_l");
            ShopItem incubItem = ShopCatalog.Find("incubator");
            // key=三库存|三可买位|亲密度可用位（库存/徽记/阶段任一变化全量重建——int 混合哈希；
            // 顺序累加替代嵌套括号（同数零配对风险））
            int snackKey = (snacks * 31 + bondL) * 31 + incub;
            snackKey = snackKey * 2 + (coins >= snack.price ? 1 : 0);
            snackKey = snackKey * 2 + (coins >= bondLItem.price ? 1 : 0);
            snackKey = snackKey * 2 + (coins >= incubItem.price ? 1 : 0);
            snackKey = snackKey * 2 + (bondUsable ? 1 : 0);
            snackKey = snackKey * 4 + st;   // 阶段位：卡文词条随阶段选（孵化/成长/亲密度+200）
            if (snackKey != cachedSnackKey)
            {
                cachedSnackKey = snackKey;
                // 卡文窄卡双列版（2026-11-01：卡宽 158/文字区 96——名字+库存词条各一行，去空格紧凑防溢出）
                cachedConsTexts[0] = "<size=11><b>心情零食</b></size>\n<size=10><color=#FFFFFF>库存" + snacks + "·心情+20</color></size>";
                // 词条随阶段：蛋=孵化进度/幼崽=成长进度/成熟=亲密度（各+200，2026-10-31 全阶段生效 1:1）
                string bondWord = st == PetGrowth.StageEgg ? "孵化+200" : (st == PetGrowth.StageBaby ? "成长+200" : "亲密度+200");
                cachedConsTexts[1] = "<size=11><b>亲密度零食</b></size>\n<size=10><color=#FFFFFF>库存" + bondL + "·" + bondWord + "</color></size>";
                cachedConsTexts[2] = "<size=11><b>孵化器</b></size>\n<size=10><color=#FFFFFF>库存" + incub + "·孵化必需</color></size>";
                cachedConsBuyTexts[0] = "<size=10>" + snack.price + "徽记</size>";
                cachedConsBuyTexts[1] = "<size=10>" + bondLItem.price + "徽记</size>";
                cachedConsBuyTexts[2] = "<size=10>" + incubItem.price + "徽记</size>";
            }
            // 永久商品区（宠物/皮肤分两区）：已拥有的不列（用户决策：购买后从商城转移到宠物/皮肤列表）；非当前宠的皮肤不列
            string curPetId = PetGrowth.Def.PetId;
            int shopKey = curPetId.GetHashCode();
            for (int i = 0; i < ShopCatalog.All.Length; i++)
            {
                ShopItem it = ShopCatalog.All[i];
                if (it.type == ShopItemType.Pet) shopKey = shopKey * 31 + (PetEconomy.OwnsPet(it.targetId) ? 1 : 0);
                else if (it.type == ShopItemType.Skin) shopKey = shopKey * 31 + (PetEconomy.OwnsSkin(it.targetId, it.skinAction) ? 1 : 0);
            }
            if (shopKey != cachedShopKey)
            {
                cachedShopKey = shopKey;
                cachedShopRowCount = 0;
                cachedShopPetCount = 0;
                // 两遍归类（2026-11-01 用户改定排序：先皮肤后宠物）——行序=先皮肤后宠物，
                // 绘制按 cachedShopPetCount 拆两段（皮肤段在前 [0, cnt-pet)、宠物段在后）
                for (int pass = 0; pass < 2 && cachedShopRowCount < cachedShopRows.Length; pass++)
                {
                    for (int i = 0; i < ShopCatalog.All.Length && cachedShopRowCount < cachedShopRows.Length; i++)
                    {
                        ShopItem it = ShopCatalog.All[i];
                        if (it.type == ShopItemType.Snack) continue;
                        bool isPet = it.type == ShopItemType.Pet;
                        if (isPet != (pass == 1)) continue;   // pass0=皮肤 / pass1=宠物
                        if (isPet)
                        {
                            if (PetEconomy.OwnsPet(it.targetId)) continue;
                        }
                        else if (it.targetId != curPetId || PetEconomy.OwnsSkin(it.targetId, it.skinAction)) continue;
                        cachedShopRowItems[cachedShopRowCount] = i;
                        // 两行卡文（2026-10-30）：上行名字/下行价格；价格与购买按钮同行的排版需求
                        //（2026-11-01）拆两串缓存（绘制段不再每帧 Split——OnGUI 零分配红线）
                        cachedShopRows[cachedShopRowCount] = "<size=11><b>" + it.name + "</b></size>";
                        cachedShopRowPrices[cachedShopRowCount] = "<size=10><color=#FF9900>" + it.price + " 徽记</color></size>";
                        if (isPet) cachedShopPetCount++;
                        cachedShopRowCount++;
                    }
                }
            }
            // 分区卡片网格（2026-10-30 用户要求：宠物与皮肤区分开）：消耗品卡+各区标签+两列卡片全进滚动；
            // 滚动区到导航上缘，底部说明属滚动内容。
            // 消耗品块高（2026-11-01 双列改版）：标签26 + 2卡行×78 + 行间1×4 + 区间距8 = 194；
            // 末尾余量 62（2026-10-31 GPT 评审 #20：底部说明 cy+6 起 56 高=cy+62，原 46 少算 16 被裁）
            int petCnt = cachedShopPetCount, skinCnt = cachedShopRowCount - cachedShopPetCount;
            // 区序（2026-11-01 用户改定）：消耗品 → 皮肤 → 宠物
            float gridH = 194f
                + (skinCnt > 0 ? 28f + ((skinCnt + 1) / 2) * 118f : 0f)
                + (petCnt > 0 ? 28f + ((petCnt + 1) / 2) * 118f : 0f)
                + 62f;
            shopScroll = GUI.BeginScrollView(new Rect(6f, 84f, WinW - 12f, NavY - 88f), shopScroll, new Rect(0f, 0f, WinW - 32f, gridH));

            // ---- 消耗品区（2026-11-01 用户改定：卡宽减半一行两个——与宠物/皮肤卡同款 158 宽双列网格；
            // 图左 48×67 + 文字右侧两行 + 购买/喂按钮右下并排，卡高 78 足容纳）----
            // 贴图放 pets/_shared/（用户定稿与蛋图共用目录）：snack_1/bond_l_1/incubator_1.png
            // （单图 1 帧条图格式；PetAnim 索引成闲置动作条目无害——排序首个 fallback 是 crack）；
            // 无图静默留空，文字照常显示。列几何与永久商品卡一致（166 间距/158 宽，右缘 330）
            PetHostUI.Label(new Rect(6f, 4f, 324f, 20f), "<size=11><b>消耗品</b></size>");
            bool wasEn = GUI.enabled;
            for (int ci = 0; ci < 3; ci++)
            {
                // 双列排布：0/2 行首列、1 第二列；行间距与宠物卡行一致按卡高+间距推（78+4）
                Rect consCard = new Rect(6f + (ci % 2) * 166f, 26f + (ci / 2) * 82f, 158f, 78f);
                GUI.Box(consCard, "");
                PetThumb consThumb = GetThumb("_shared", ConsThumbs[ci]);
                if (consThumb != null) GUI.DrawTexture(new Rect(consCard.x + 6f, consCard.y + 5f, 48f, 67f), consThumb.tex);
                // 卡文窄卡版：名字/库存+词条两行（列宽 92 放得下"库存 999 · 心情+20"）
                PetHostUI.Label(new Rect(consCard.x + 58f, consCard.y + 14f, 96f, 48f), cachedConsTexts[ci]);
                ShopItem consItem = ShopCatalog.Find(ConsIds[ci]);
                // 购买+喂并排右下（购买 62/喂 30——2026-11-01 用户调宽：购买文案长加宽、喂单字缩窄）；
                // 买不起置灰；孵化器具仅购买单钮
                if (coins < consItem.price) GUI.enabled = false;
                if (PetHostUI.Button(new Rect(consCard.x + 58f, consCard.y + 52f, 62f, 23f), cachedConsBuyTexts[ci]))
                {
                    if (PetEconomy.TryBuy(consItem.id))
                    {
                        int newStock = ci == 0 ? PetEconomy.SnackCount
                            : (ci == 1 ? PetEconomy.BondSnackLCount : PetEconomy.IncubatorCount);
                        PetHostUI.Print(PetHostUI.Private(consItem.name + " +1（库存 " + newStock + "）"));
                    }
                }
                GUI.enabled = wasEn;
                // 使用（孵化器具无按钮：孵化动作本身消耗）——心情：有库存且心情未满；
                // 亲密度：有库存且当前阶段进度未满（全阶段可喂，bondUsable）
                if (ci < 2)
                {
                    bool usable = ci == 0 ? (snacks > 0 && PetGrowth.Mood < 100f)
                        : (bondL > 0 && bondUsable);   // ci==1 亲密度零食（原 consStock 数组已删，直接读库存变量）
                    if (!usable) GUI.enabled = false;
                    if (PetHostUI.Button(new Rect(consCard.x + 122f, consCard.y + 52f, 30f, 23f), "<size=11>喂</size>"))
                    {
                        if (ci == 0)
                        {
                            if (PetEconomy.UseSnack()) PetHostUI.Print(PetHostUI.Private("宠物吃掉了零食，心情+20"));
                        }
                        else if (PetEconomy.UseBondSnack())
                        {
                            // 点击路径低频，现拼词条（阶段变文案变——与卡文同源三选）
                            PetHostUI.Print(PetHostUI.Private((st == PetGrowth.StageEgg ? "孵化进度" : (st == PetGrowth.StageBaby ? "成长进度" : "亲密度")) + " +200"));
                        }
                    }
                    GUI.enabled = wasEn;
                }
            }

            // ---- 皮肤/宠物分区（2026-11-01 用户改定：先皮肤后宠物）----
            float cy = 194f;   // 消耗品双列块高（2026-11-01 改版：3行276→2行194）
            for (int pass = 0; pass < 2; pass++)
            {
                int cnt = pass == 0 ? skinCnt : petCnt;   // 皮肤段在前
                if (cnt <= 0) continue;
                int start = pass == 0 ? 0 : skinCnt;   // 缓存行序=先皮肤后宠物（归类段已同步）
                PetHostUI.Label(new Rect(6f, cy + 4f, 324f, 20f), "<size=11><b>" + (pass == 0 ? "皮肤" : "宠物") + "</b></size>");
                for (int k = 0; k < cnt; k++)
                {
                    int r = start + k;
                    // 卡片几何与宠物页统一（166 间距/158 宽）：右缘 330 不进滚动条区（原 172/164 右缘 342 被滚动条压 10px）
                    Rect card = new Rect(6f + (k % 2) * 166f, cy + 28f + (k / 2) * 118f, 158f, 110f);
                    GUI.Box(card, "");
                    ShopItem it = ShopCatalog.All[cachedShopRowItems[r]];
                    // 缩略图：宠物商品=该宠 mature 帧 0 / 皮肤商品=皮肤条图帧 0；无图商品照常显示文字卡
                    DrawThumb(it.type == ShopItemType.Pet
                        ? GetThumb(it.targetId, "mature")
                        : (it.type == ShopItemType.Skin ? GetThumb(it.targetId, it.skinAction) : null), card);
                    // 名字行（卡文上半，居中）；价格行+购买按钮同行（2026-11-01 用户改定：按钮放价格右边
                    // 不加行高——价格左半 + 购买按钮右半，y 对齐价格行；两行取自拆分缓存零分配。
                    // 同日微调：整行下移 5px（价格 91/按钮 87）——原 86/82 按钮顶压到名字行底部；
                    // 同日三修裁字：两行 Label 高 14→18（y 各 -2 保持视觉中心）——11 号中文行高 ~15.4
                    // 超 14 高，MiddleCenter 下底部笔画被切）
                    PetHostUI.Label(new Rect(card.x, card.y + 70f, card.width, 18f), cachedShopRows[r], CenterStyle());
                    PetHostUI.Label(new Rect(card.x + 4f, card.y + 89f, 80f, 18f), cachedShopRowPrices[r], CenterStyle());
                    // 购买按钮（2026-11-01 用户改定：整卡点击→显式按钮防误触——原整卡是按钮，
                    // 滚动浏览点到卡片任何位置都扣钱）；买不起置灰
                    if (PetEconomy.Coins < it.price) GUI.enabled = false;
                    if (PetHostUI.Button(new Rect(card.x + 86f, card.y + 87f, 68f, 22f), "<size=11>购买</size>"))
                    {
                        // 皮肤素材预检（2026-10-30 GPT 审查 P2 6.1）：商城只列当前宠皮肤=预检天然合法；
                        // PetHasAction 早已声明"购买预检"用途但未接线——素材未部署不收钱，防"买了穿不上"
                        if (it.type == ShopItemType.Skin && !PetGrowth.PetHasAction(it.skinAction))
                        {
                            PetHostUI.Print(PetHostUI.Private(it.name + "素材未部署，暂不可购买"));
                        }
                        else if (PetEconomy.TryBuy(it.id))
                        {
                            // 2026-10-29 用户改定：Lv.5 前皮肤可购买不能穿——购买成功提示分流（等级不足预告 Lv.5 解锁）
                            PetHostUI.Print(PetHostUI.Private(it.name + "已解锁！"
                                + (it.type == ShopItemType.Pet ? "去宠物页切换"
                                    : (PetGrowth.BondLevel >= PetGrowth.SkinSwapLevel ? "宠物页装备" : "亲密度 Lv.5 解锁换装后可穿戴"))));
                        }
                        else
                        {
                            PetHostUI.Print(PetHostUI.Private("徽记不足（还差 " + Mathf.Max(0, it.price - PetEconomy.Coins) + " 枚，甩飞/存档点可获得）"));
                        }
                    }
                    GUI.enabled = wasEn;
                }
                cy += 28f + ((cnt + 1) / 2) * 118f;
            }
            // 底部说明（2026-10-31 消耗品扩展更新）——滚动内容末尾，跟随滚动
            PetHostUI.Label(new Rect(6f, cy + 6f, 324f, 56f),
                "<size=10><color=#FFFFFF>永久商品购买后从商城移到宠物页；亲密度零食全阶段可喂（蛋孵化/幼崽成长/成熟亲密度 各+200）\n孵化需消耗一个孵化器具；皮肤需亲密度 Lv.5 解锁换装</color></size>");
            GUI.EndScrollView();
        }

        // ---- 设置页 ----

        private void DrawSettingsPage()
        {
            PetHostUI.Label(new Rect(12f, 34f, 200f, 22f), "<size=13><b>设置</b></size>");

            // 显示模式（2026-10-30 显示档改版定稿）：单按钮三档循环 关→全屏散养→联机→关
            // （散养/联机互斥共用一个开关；窗口不在其中——主面板按钮/右上角×纯开关，可与任意档双显）。
            // 切档不关窗口（用户定稿）：面板保持打开，散养=全屏宠+舞台镜像、联机=窗口2D+3D脚边双显。
            // 联机档=广播开关本体（原独立联机开关并入档位：进联机档广播、离开发 pet off 清别人端残留）；
            // 联机未达解锁线（成熟期+亲密度档位）循环时跳过。文案 int-key 缓存（OnGUI 零拼接）
            PetHostUI.Label(new Rect(12f, 66f, 60f, 22f), "<size=11>显示模式</size>");
            bool syncUnlocked = PetGrowth.CurrentStage == PetGrowth.StageMature && PetGrowth.BondLevel >= PetGrowth.PetSyncLevel;
            int dispKey = (PetHostUI.petDisplayMode << 1) | (syncUnlocked ? 1 : 0);
            if (dispKey != cachedDispBtnKey)
            {
                cachedDispBtnKey = dispKey;
                // 解锁预告文案直接拼常量（数值不运行时变，仅重建时分配——防改档后文案漂移）
                cachedDispBtnLabel =
                    PetHostUI.petDisplayMode == 1 ? "<size=11><color=#7CFC9A>全屏散养</color></size>"
                    : (PetHostUI.petDisplayMode == 2 ? "<size=11><color=#7CFC9A>联机</color></size>"
                    : "<size=11>关</size>");
                cachedDispHint = syncUnlocked ? "" : ("<size=9><color=#FFFFFF>Lv" + PetGrowth.PetSyncLevel + " 解锁 联机模式</color></size>");
            }
            if (PetHostUI.Button(new Rect(74f, 64.5f, 96f, 23f), cachedDispBtnLabel))
            {
                int cur = PetHostUI.petDisplayMode;
                int next = cur == 0 ? 1 : (cur == 1 ? (syncUnlocked ? 2 : 0) : 0);
                if (next != cur) ApplyDisplayMode(next);
            }
            if (!string.IsNullOrEmpty(cachedDispHint))
            {
                PetHostUI.Label(new Rect(178f, 64.5f, 169f, 23f), cachedDispHint);
            }

            // 手感参数（外置 A_手感参数.txt 同源；滑条实时生效，停止拖动 1s 后自动写盘）
            PetHostUI.Label(new Rect(12f, 108f, 336f, 20f), "<size=11>手感参数</size>");
            TuneSlider(0, "重力", ref Pet2D.Gravity, 300f, 4000f, 130f);
            TuneSlider(1, "边界弹性", ref Pet2D.BounceFactor, 0.1f, 0.95f, 152f);
            TuneSlider(2, "落地摩擦", ref Pet2D.FloorFriction, 1f, 15f, 174f);
            TuneSlider(3, "眩晕时长", ref Pet2D.DizzyTime, 0.3f, 3f, 196f);
            TuneSlider(4, "宠物尺寸", ref Pet2D.PetBaseH, 120f, 240f, 218f);   // 上限<窗口舞台 246 高
            if (PetHostUI.Button(new Rect(12f, 246f, 110f, 23f), "<size=11>恢复默认手感</size>"))
            {
                Pet2D.ResetTuning();
            }

            // 面板大小（2026-10-29 用户要求：输入框+保存——改完点保存才生效，避免滑条实时缩放把窗口顶出屏；
            // 输入框内容不随 PetScale 回刷（用户正在编辑时不能被外部覆盖），只在保存/失焦合法时同步）
            PetHostUI.Label(new Rect(132f, 246f, 60f, 22f), "<size=10>面板大小</size>");
            petScaleInput = GUI.TextField(new Rect(196f, 246f, 60f, 23f), petScaleInput, 6);
            if (PetHostUI.Button(new Rect(262f, 246f, 50f, 23f), "<size=10>保存</size>"))
            {
                float v;
                if (float.TryParse(petScaleInput, NumberStyles.Float, CultureInfo.InvariantCulture, out v))
                {
                    PetScale = Mathf.Clamp(v, 1f, 2f);
                }
                // 非法输入不应用；回写规整值让输入框反映实际生效值
                petScaleInput = PetScale.ToString("0.##", CultureInfo.InvariantCulture);
                GUIUtility.keyboardControl = 0;   // 保存后交还焦点（防快捷键被输入框拦截）
            }
            if (petScaleInput.Length == 0)
            {
                petScaleInput = PetScale.ToString("0.##", CultureInfo.InvariantCulture);   // 首帧填充当前值
            }
            PetHostUI.Label(new Rect(12f, 288f, 62f, 23f), "<size=10>云存档</size>");
            bool cloudEnabled = GUI.enabled;
            GUI.enabled = cloudEnabled && PetCloudSync.CanOperate;
            if (PetHostUI.Button(new Rect(78f, 288f, 90f, 23f), PetCloudSync.BusyLabel == "备份中…" ? "备份中…" : "云备份"))
                PetSystem.instance.StartCoroutine(PetCloudSync.UploadCoroutine());
            if (PetHostUI.Button(new Rect(174f, 288f, 90f, 23f), PetCloudSync.BusyLabel == "恢复中…" ? "恢复中…" : "云恢复"))
                PetSystem.instance.StartCoroutine(PetCloudSync.DownloadCoroutine());
            GUI.enabled = cloudEnabled;
            PetHostUI.Label(new Rect(272f, 290f, 74f, 19f), "<size=8><color=#AAAAAA>恢复=整档覆盖</color></size>");
        }

        /// <summary>手感滑条（标签+滑条+缓存值文本；变更写回目标字段并置 TuningDirty，PetSystem 节流写盘）</summary>
        private void TuneSlider(int idx, string label, ref float target, float min, float max, float y)
        {
            if (sliderLabels[idx] == null) sliderLabels[idx] = "<size=10>" + label + "</size>";
            PetHostUI.Label(new Rect(12f, y, 96f, 22f), sliderLabels[idx]);
            float nv = GUI.HorizontalSlider(new Rect(112f, y + 3f, 170f, 14f), Mathf.Clamp(target, min, max), min, max);
            if (nv != target)
            {
                target = nv;
                Pet2D.TuningDirty = true;
            }
            int key = Mathf.RoundToInt(nv * 100f);
            if (key != sliderKeys[idx])
            {
                sliderKeys[idx] = key;
                sliderTexts[idx] = (key * 0.01f).ToString("0.##", CultureInfo.InvariantCulture);
            }
            PetHostUI.Label(new Rect(286f, y, 62f, 22f), "<size=10>" + sliderTexts[idx] + "</size>");
        }

        /// <summary>
        /// 显示档切换（设置页单按钮唯一入口，2026-10-30 显示档改版）：
        /// 散养档不关窗口（双显立即可见——全屏宠+舞台镜像）；联机档收起面板
        /// （2026-10-30 用户要求：联机模式开启后关闭宠物面板，3D 脚边宠直接可见）；
        /// 联机档=广播开关本体（SyncEnabled 派生自档位）：统一 BroadcastCurrent——
        /// 进联机档=广播当前宠，离开发 pet off 清别人端残留（未在播则内部防重不发）
        /// </summary>
        private static void ApplyDisplayMode(int mode)
        {
            PetHostUI.petDisplayMode = mode;
            if (mode == 2) PetHostUI.petWindowOn = false;
            PetChannel.Publish();
        }

        // ---- 底部导航（四页常显，当前页置灰） ----

        private void DrawNavigation()
        {
            for (int i = 0; i < NavNames.Length; i++)
            {
                bool cur = currentPage == NavPages[i];
                bool wasEnabled = GUI.enabled;
                if (cur) GUI.enabled = false;
                if (PetHostUI.Button(new Rect(10f + i * 86f, NavY, 80f, NavH), NavNames[i]))
                {
                    currentPage = NavPages[i];
                }
                GUI.enabled = wasEnabled;
            }
        }
    }
}
