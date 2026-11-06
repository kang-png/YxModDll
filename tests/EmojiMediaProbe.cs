using System;
using System.Collections;
using System.IO;
using System.Reflection;
using System.Linq;
using System.Text.RegularExpressions;
using HarmonyLib;
using Multiplayer;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Doorstop
{
    public static class Entrypoint
    {
        internal static Assembly Product;
        internal static string Output;
        public static void Start()
        {
            string runtime = Path.GetDirectoryName(System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName);
            Output = Path.GetFullPath(Path.Combine(runtime, ".."));
            File.WriteAllText(Path.Combine(Output, "results.txt"), "ENTRY\n");
            Product = Assembly.LoadFrom(Path.Combine(runtime, "Product.dll"));
            bool started = false;
            SceneManager.sceneLoaded += (a, b) => {
                if (started) return; started = true;
                new GameObject("EmojiMediaProbe").AddComponent<EmojiMediaProbe>();
            };
        }
    }
}

public sealed class EmojiMediaProbe : MonoBehaviour
{
    const BindingFlags All = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    int checks;
    Component panel;
    bool draw;
    bool drawPanorama, panoramaPainted;
    Type panoramaType;
    Texture2D hoverSample;
    bool hoverPainted;
    int tab = 3;
    Exception guiError;
    bool drawCommonUi, commonUiPainted;
    Type commonUi;
    string commonLabel, commonButton;
    GUIStyle commonLabelStyle, commonButtonStyle, commonToggleStyle;
    GUIContent[] commonChoices;
    readonly bool[] painted = new bool[5];
    static byte[] clipboardFixture;
    static bool ClipboardFixture(ref byte[] bytes, ref string error, ref bool __result)
    { bytes = clipboardFixture; error = null; __result = true; return false; }
    static Type T(string name) { return Doorstop.Entrypoint.Product.GetType("YxModDll.Mod.Emoji." + name, true); }
    static object Call(string type, string method, params object[] args) { return T(type).GetMethod(method, All).Invoke(null, args); }
    static void Log(string value) { File.AppendAllText(Path.Combine(Doorstop.Entrypoint.Output, "results.txt"), value + "\n"); }
    void Check(bool value, string name) { if (!value) throw new Exception(name); checks++; Log("PASS " + name); }
    static bool Skip() { return false; }
    void OnGUI()
    {
        if (EmojiImageColorChecks.Active) { EmojiImageColorChecks.OnGUI(); return; }
        if (EmojiGuiScaleChecks.Active) { EmojiGuiScaleChecks.OnGUI(); return; }
        if (drawCommonUi)
        {
            try { DrawCommonUi(); } catch (Exception e) { guiError = e; }
            return;
        }
        if (!draw && !drawPanorama) return;
        try
        {
            Event.current.mousePosition = new Vector2(-100, -100);
            if (drawPanorama)
            {
                GUILayout.Window(9998, new Rect(10, 10, 760, 600), id => {
                    try { panoramaType.GetMethod("DrawManagementUI", All).Invoke(null, null); if (Event.current.type == EventType.Repaint) panoramaPainted = true; }
                    catch (Exception e) { guiError = e; }
                }, "全景图管理");
                return;
            }
            T("EmojiManager").GetMethod("EnsureStyles", All).Invoke(panel, null);
            Type enumType = T("EmojiManager").GetNestedType("EmojiTab", All);
            T("EmojiManager").GetField("selectedTab", All).SetValue(panel, Enum.ToObject(enumType, tab));
            GUI.Window(9999, new Rect(20, 20, 660, 560), id => {
                try { T("EmojiManager").GetMethod("DrawWindow", All).Invoke(panel, new object[] { id }); }
                catch (Exception e) { guiError = e; }
            }, "", GUIStyle.none);
            if (Event.current.type == EventType.Repaint) painted[tab] = true;
            if (hoverSample != null)
            {
                T("EmojiManager").GetField("hoveredTexture", All).SetValue(panel, hoverSample);
                T("EmojiManager").GetField("hoveredName", All).SetValue(panel, "悬停大图预览");
                Vector2 pointer = Event.current.mousePosition;
                Event.current.mousePosition = new Vector2(60, 120);
                try { T("EmojiManager").GetMethod("DrawLargeHoverPreview", All).Invoke(panel, null); }
                finally { Event.current.mousePosition = pointer; }
                if (Event.current.type == EventType.Repaint) hoverPainted = true;
            }
        }
        catch (Exception e) { guiError = e; draw = false; }
    }

    static bool Signature(MethodInfo method, Type result, params Type[] parameters)
        => method.IsStatic && method.ReturnType == result && method.GetParameters().Select(p => p.ParameterType).SequenceEqual(parameters);
    MethodInfo CommonMethod(Type result, params Type[] parameters)
        => commonUi.GetMethods(All).Single(m => Signature(m, result, parameters));
    static string Plain(string text) => Regex.Replace(text ?? "", "<[^>]*>", "");
    static EmojiMediaProbe commonCapture;
    static void CaptureCommonLabel(GUIContent __1, GUIStyle __2)
    {
        if (commonCapture == null || Event.current.type != EventType.Repaint) return;
        commonCapture.commonLabel = __1.text; commonCapture.commonLabelStyle = __2;
    }
    static void CaptureCommonButton(GUIContent __1, GUIStyle __2)
    {
        if (commonCapture == null || Event.current.type != EventType.Repaint) return;
        if (Plain(__1.text) == "Translate") { commonCapture.commonButton = __1.text; commonCapture.commonButtonStyle = __2; }
        else if (Plain(__1.text) == "Auto-translate received chat") commonCapture.commonToggleStyle = __2;
    }
    static void CaptureCommonGrid(GUIContent[] __2)
    {
        if (commonCapture != null && Event.current.type == EventType.Repaint) commonCapture.commonChoices = __2;
    }
    void DrawCommonUi()
    {
        T("EmojiManager").GetMethod("EnsureStyles", All).Invoke(panel, null);
        Matrix4x4 before = GUI.matrix;
        GUISkin skin = GUI.skin;
        using ((IDisposable)CommonMethod(typeof(IDisposable)).Invoke(null, null))
        {
            GUILayout.BeginArea(new Rect(20, 20, 700, 400));
            var style = new GUIStyle((GUIStyle)T("EmojiManager").GetField("actionButtonStyle", All).GetValue(panel)) { fontSize = 16 };
            commonCapture = this;
            try
            {
                CommonMethod(typeof(void), typeof(string), typeof(GUIStyle), typeof(GUILayoutOption[]))
                    .Invoke(null, new object[] { "翻译", style, new GUILayoutOption[0] });
                CommonMethod(typeof(bool), typeof(string), typeof(GUIStyle), typeof(GUILayoutOption[]))
                    .Invoke(null, new object[] { "翻译", style, new GUILayoutOption[0] });
                CommonMethod(typeof(void), typeof(string), typeof(bool).MakeByRefType(), typeof(bool), typeof(Action), typeof(string))
                    .Invoke(null, new object[] { "接收聊天自动翻译", true, false, null, null });
                CommonMethod(typeof(int), typeof(int), typeof(string[]), typeof(int), typeof(GUILayoutOption[]))
                    .Invoke(null, new object[] { 0, new[] { "翻译", "English" }, 2, new GUILayoutOption[0] });
            }
            finally { commonCapture = null; GUILayout.EndArea(); }
        }
        if (GUI.matrix != before || GUI.skin != skin) throw new Exception("Shared UI scope did not restore GUI state");
        if (Event.current.type == EventType.Repaint) commonUiPainted = true;
    }

    IEnumerator CheckCommonUi()
    {
        commonUi = Doorstop.Entrypoint.Product.GetTypes().Single(t => t.GetMethods(All).Any(m =>
            Signature(m, typeof(int), typeof(int), typeof(string[]), typeof(int), typeof(GUILayoutOption[]))));
        var harmony = new Harmony("YxMod.CommonUiProbe");
        harmony.Patch(AccessTools.Method(typeof(GUI), "Label", new[] { typeof(Rect), typeof(GUIContent), typeof(GUIStyle) }),
            new HarmonyMethod(typeof(EmojiMediaProbe), nameof(CaptureCommonLabel)));
        harmony.Patch(AccessTools.Method(typeof(GUI), "Button", new[] { typeof(Rect), typeof(GUIContent), typeof(GUIStyle) }),
            new HarmonyMethod(typeof(EmojiMediaProbe), nameof(CaptureCommonButton)));
        harmony.Patch(AccessTools.Method(typeof(GUI), "SelectionGrid", new[] { typeof(Rect), typeof(int), typeof(GUIContent[]), typeof(int), typeof(GUIStyle) }),
            new HarmonyMethod(typeof(EmojiMediaProbe), nameof(CaptureCommonGrid)));
        FieldInfo language = typeof(I2.Loc.LocalizationManager).GetField("_CurrentLanguage", All);
        object previousLanguage = language.GetValue(null);
        try
        {
            language.SetValue(null, "English"); drawCommonUi = true;
            while (!commonUiPainted) { if (guiError != null) throw guiError; yield return null; }
            Check(Plain(commonLabel) == "Translate" && Plain(commonButton) == "Translate", "统一标签与按钮自动翻译，调用方传原文");
            Check(commonLabel.Contains("<size=16>") && commonButton.Contains("<size=16>") && commonLabel == commonButton,
                "统一标签与按钮共用菜单配色，并按实际样式字号绘制");
            Check(commonLabelStyle.richText && commonButtonStyle.richText, "统一样式解析富文本，不显示颜色/字号标签");
            Check(commonToggleStyle != null && commonToggleStyle.normal.background.name.EndsWith("00BE92FF"), "CreatAnNiu_AnXia 使用统一选中颜色");
            Check(commonChoices != null && Plain(commonChoices[0].text) == "Translate" && Plain(commonChoices[1].text) == "English", "统一选择网格接入翻译与菜单配色");
        }
        finally
        {
            drawCommonUi = false; commonCapture = null; language.SetValue(null, previousLanguage);
            harmony.UnpatchSelf();
        }
    }
    IEnumerator Start()
    {
        Application.runInBackground = true;
        yield return null;
        var run = Run();
        while (true)
        {
            bool more;
            try { more = run.MoveNext(); }
            catch (Exception e) { Log("FAIL " + e); Application.Quit(); yield break; }
            if (!more) break;
            yield return run.Current;
        }
        Log("DONE " + checks + " Unity checks"); Application.Quit();
    }
    static Texture2D funBoxMediaTexture;
    static object funBoxMediaAnimation;
    static string funBoxSentTag;
    static void CaptureFunBoxMedia(Texture2D texture, object animation) { funBoxMediaTexture = texture; funBoxMediaAnimation = animation; }
    static bool CaptureFunBoxChat(string __0) { funBoxSentTag = __0; return false; }
    static Delegate FunBoxImageCallback(Action<Texture2D> action)
        => Delegate.CreateDelegate(T("UrlImage").GetMethod("LoadThumbnail", All).GetParameters()[2].ParameterType, action.Target, action.Method);
    IEnumerator RunFunBox()
    {
        // Match normal Doorstop startup, including Reactor's embedded-dependency resolver.
        Doorstop.Entrypoint.Product.GetType("Doorstop.Entrypoint", true).GetMethod("Start", All).Invoke(null, null);
        IEnumerator imageColors = EmojiImageColorChecks.Run(Doorstop.Entrypoint.Product, Check, Log);
        while (imageColors.MoveNext()) yield return imageColors.Current;
        var harmony = new Harmony("EmojiMediaProbe.funbox");
        harmony.Patch(T("EmojiManager").GetMethod("OnDestroy", All), new HarmonyMethod(typeof(EmojiMediaProbe).GetMethod("Skip", All)));
        panel = new GameObject("FunBoxPanel").AddComponent(T("EmojiManager")); ((Behaviour)panel).enabled = false;
        T("EmojiManager").GetMethod("LoadMedia", All).Invoke(panel, null);
        yield return (IEnumerator)T("EmojiManager").GetMethod("LoadFunBoxCatalog", All).Invoke(panel, null);
        Check((bool)T("EmojiManager").GetField("funBoxLoaded", All).GetValue(panel),
            "受保护 DLL 动态解析地址、SM2/TEA 请求并匿名读取 FunBox 目录：" + T("EmojiManager").GetField("mediaStatus", All).GetValue(panel));
        var packs = (IList)T("EmojiManager").GetField("funBoxPacks", All).GetValue(panel);
        Check(packs.Count >= 1946, "FunBox 全部已收录目录包含表情包：" + packs.Count);
        object pack = packs.Cast<object>().First(value => (string)value.GetType().GetField("Name", All).GetValue(value) == "草地牛");
        string coverUrl = (string)pack.GetType().GetField("Cover", All).GetValue(pack);
        Texture2D cover = null, duplicateCover = null;
        FieldInfo objectHost = T("FunBoxService").GetField("objectHost", All);
        string unavailable = "https://opt.dtproj.top/obj/__yxmod_not_found__";
        objectHost.SetValue(null, unavailable);
        Coroutine firstCover = StartCoroutine((IEnumerator)Call("UrlImage", "LoadThumbnail", coverUrl, 128, FunBoxImageCallback(value => cover = value)));
        Coroutine secondCover = StartCoroutine((IEnumerator)Call("UrlImage", "LoadThumbnail", coverUrl, 128, FunBoxImageCallback(value => duplicateCover = value)));
        yield return firstCover; yield return secondCover;
        Check(cover != null && cover.width <= 128 && cover.height <= 128, "加密 WebP 封面通过实际下载、解密、WIC 解码和缩放");
        Check(duplicateCover != null && (string)objectHost.GetValue(null) != unavailable, "并发读取同一图片成功，并从失败对象线路切换到可用线路");
        Destroy(duplicateCover);
        IList reloadedCatalog = (IList)Call("FunBoxCatalog", "Load");
        Check(reloadedCatalog.Count >= packs.Count, "全目录刷新按包 ID 合并并在重读后保留");
        ((IDictionary)T("EmojiManager").GetField("thumbnailCache", All).GetValue(panel))[coverUrl] = cover;
        yield return (IEnumerator)T("EmojiManager").GetMethod("LoadFunBoxImages", All).Invoke(panel, new object[] { pack });
        var images = (IList)T("EmojiManager").GetField("funBoxImages", All).GetValue(panel);
        Check(images != null && images.Count > 0, "实际 FunBox 表情包内容成功加载");
        object image = images[0];
        string imageUrl = (string)T("EmojiData").GetField("emojiUrl", All).GetValue(image);
        string thumbUrl = (string)T("EmojiData").GetField("thumbnailUrl", All).GetValue(image);
        Check(imageUrl != thumbUrl && imageUrl.Contains("/vfile/image/") && thumbUrl.Contains("/vfile/thumb/"), "缩略图与发送原图使用各自的对象地址");
        var callbackType = typeof(Action<,>).MakeGenericType(typeof(Texture2D), T("EmojiAnimation"));
        Delegate callback = Delegate.CreateDelegate(callbackType, typeof(EmojiMediaProbe).GetMethod("CaptureFunBoxMedia", All));
        string poisonedCache = Path.Combine(Path.GetDirectoryName(Application.dataPath), "YxMod/Pic", (string)Call("UrlImage", "GetSafePicFileName", imageUrl));
        File.WriteAllBytes(poisonedCache, new byte[] { 71, 73, 70, 56, 57, 97, 1, 0, 1, 0, 0, 0, 0 });
        yield return (IEnumerator)Call("UrlImage", "LoadMedia", imageUrl, 512, callback);
        Check(funBoxMediaTexture != null, "损坏的旧 GIF 缓存自动重取，FunBox 原图在接收/悬停共用路径解密并显示");
        if (funBoxMediaAnimation != null)
        {
            T("EmojiAnimation").GetMethod("Update", All).Invoke(funBoxMediaAnimation, null);
            Check(true, "FunBox GIF 使用现有动画播放路径");
        }
        T("EmojiManager").GetMethod("ToggleFavorite", All).Invoke(panel, new[] { image });
        Check((bool)T("EmojiManager").GetMethod("IsFavorite", All).Invoke(panel, new object[] { imageUrl }), "FunBox 收藏保存原图地址");
        T("EmojiManager").GetMethod("LoadMedia", All).Invoke(panel, null);
        Check((bool)T("EmojiManager").GetMethod("IsFavorite", All).Invoke(panel, new object[] { imageUrl }), "受保护程序集重读 FunBox 收藏成功");
        MethodInfo send = PatchProcessor.GetCurrentInstructions(T("EmojiManager").GetMethod("SelectEmoji", All))
            .Select(instruction => instruction.operand).OfType<MethodInfo>().Single(method => {
                var parameters = method.GetParameters();
                return method.ReturnType == typeof(void) && parameters.Length == 4 && parameters[0].ParameterType == typeof(string)
                    && parameters[1].ParameterType == typeof(bool) && parameters[2].ParameterType.IsEnum && parameters[3].ParameterType == typeof(bool);
            });
        harmony.Patch(send, new HarmonyMethod(typeof(EmojiMediaProbe).GetMethod("CaptureFunBoxChat", All)));
        T("EmojiManager").GetMethod("SelectEmoji", All).Invoke(panel, new[] { image });
        Check(funBoxSentTag == "[pic]" + imageUrl + "[/pic]", "发送沿用原有 pic 聊天格式且使用原图，测试拦截发送");
        // One actual item is sufficient to render the online panel; avoid downloading the entire pack in this probe.
        var oneImage = (IList)Activator.CreateInstance(images.GetType()); oneImage.Add(image);
        T("EmojiManager").GetField("funBoxImages", All).SetValue(panel, oneImage);
        Texture2D thumbnail = null;
        yield return (IEnumerator)Call("UrlImage", "LoadThumbnail", thumbUrl, 128, FunBoxImageCallback(value => thumbnail = value));
        Check(thumbnail != null, "实际 FunBox 表情 WebP 缩略图可读");
        ((IDictionary)T("EmojiManager").GetField("thumbnailCache", All).GetValue(panel))[thumbUrl] = thumbnail;
        var camera = new GameObject("FunBoxUiClear").AddComponent<Camera>(); camera.cullingMask = 0;
        camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = Color.black; camera.depth = 10000;
        tab = 4; draw = true;
        yield return null; yield return new WaitForEndOfFrame();
        if (guiError != null) throw guiError;
        Check(painted[4], "FunBox 页在受保护 IMGUI 中完成实际 Repaint");
        Destroy(Snapshot("funbox.png")); draw = false;
        T("EmojiManager").GetField("funBoxSearch", All).SetValue(panel, (string)T("EmojiData").GetField("emojiName", All).GetValue(image));
        Check(((IList)T("EmojiManager").GetMethod("FilterFunBoxImages", All).Invoke(panel, null)).Count == 1, "包内按表情文字筛选，保留匹配的原图");
        T("EmojiManager").GetField("funBoxSearch", All).SetValue(panel, (string)pack.GetType().GetField("Name", All).GetValue(pack));
        Check(((IList)T("EmojiManager").GetMethod("FilterFunBoxPacks", All).Invoke(panel, null)).Count > 0, "当前在线目录按包名筛选");
        if (funBoxMediaAnimation != null) ((IDisposable)funBoxMediaAnimation).Dispose(); else Destroy(funBoxMediaTexture);
        harmony.UnpatchSelf();
    }

    IEnumerator Run()
    {
        foreach (var behaviour in FindObjectsOfType<MonoBehaviour>()) if (behaviour != this) behaviour.enabled = false;
        foreach (var collider in FindObjectsOfType<Collider>()) collider.enabled = false;
        NetGame.isLocal = true; NetGame.isServer = NetGame.isClient = false;
        typeof(I2.Loc.LocalizationManager).GetField("_CurrentLanguage", All).SetValue(null, "Chinese Simplified");
        Check(IntPtr.Size == 8, "真实 Unity x64 运行受保护 DLL");
        if (File.Exists(Path.Combine(Doorstop.Entrypoint.Output, "funbox-only.flag")))
        {
            IEnumerator funbox = RunFunBox();
            while (funbox.MoveNext()) yield return funbox.Current;
            yield break;
        }
        if (File.Exists(Path.Combine(Doorstop.Entrypoint.Output, "rebuild-only.flag")))
        {
            IEnumerator rebuild = EmojiRebuildChecks.Run(Doorstop.Entrypoint.Product, Check, Log);
            while (rebuild.MoveNext()) yield return rebuild.Current;
            EmojiTextScaleChecks.Run(Doorstop.Entrypoint.Product, Check, Log);
            EmojiTextScaleChecks.RunAdapters(Doorstop.Entrypoint.Product, Check);
            EmojiTextScaleChecks.RunNativeRenderers(Doorstop.Entrypoint.Product, Check);
            yield break;
        }
        EmojiTextScaleChecks.Run(Doorstop.Entrypoint.Product, Check, Log);
        EmojiTextScaleChecks.RunAdapters(Doorstop.Entrypoint.Product, Check);
        IEnumerator guiScale = EmojiGuiScaleChecks.Run(Doorstop.Entrypoint.Product, Check, Log);
        while (guiScale.MoveNext()) yield return guiScale.Current;
        if (File.Exists(Path.Combine(Doorstop.Entrypoint.Output, "gui-only.flag"))) yield break;
        EmojiTextScaleChecks.RunNativeRenderers(Doorstop.Entrypoint.Product, Check);
        Check(Doorstop.Entrypoint.Product.GetType("YxModDll.Mod.Emoji.EmojiUploadSettings", false) == null, "客户端已移除自定义图床与令牌类型");
        Check(Enum.GetNames(T("EmojiManager").GetNestedType("EmojiTab", All)).Length == 5, "表情面板保留四个原页签并新增 FunBox");
        var source = new Texture2D(1024, 512, TextureFormat.RGBA32, false);
        var colors = new Color32[source.width * source.height];
        for (int i = 0; i < colors.Length; i++) colors[i] = new Color32(210, 95, 55, 255);
        source.SetPixels32(colors); source.Apply();
        var prepared = (Texture2D)Call("EmojiUpload", "Prepare", source.EncodeToPNG());
        Check(prepared.width == 512 && prepared.height == 256, "PNG 自动压缩到 512 并保持比例");
        Color32 pixel = prepared.GetPixel(200, 100);
        Check(Math.Abs(pixel.r - 210) < 5 && Math.Abs(pixel.g - 95) < 5, "线性色彩空间缩放保留原图亮度");
        byte[] bytes = (byte[])Call("EmojiUpload", "Encode", prepared);
        Check(bytes.Length <= 256 * 1024, "上传编码满足图片大小上限");
        Texture2D jpg = (Texture2D)Call("EmojiUpload", "Prepare", source.EncodeToJPG());
        Check(jpg.width == 512 && jpg.height == 256, "JPG 导入与 PNG 使用相同尺寸边界");
        Destroy(jpg); Destroy(source);
        bool rejected = false;
        try { Call("EmojiUpload", "Prepare", new byte[100]); } catch (TargetInvocationException) { rejected = true; }
        Check(rejected, "Unity 解码前拒绝无效图片");

        var harmony = new Harmony("EmojiMediaProbe.fixture");
        harmony.Patch(T("EmojiManager").GetMethod("OnDestroy", All), new HarmonyMethod(typeof(EmojiMediaProbe).GetMethod("Skip", All)));
        panel = new GameObject("MediaPanel").AddComponent(T("EmojiManager")); ((Behaviour)panel).enabled = false;
        IEnumerator common = CheckCommonUi();
        while (common.MoveNext()) yield return common.Current;
        T("EmojiManager").GetMethod("LoadMedia", All).Invoke(panel, null);
        T("EmojiManager").GetMethod("SetPreview", All).Invoke(panel, new object[] { prepared, "本地图片预览" });
        IEnumerator changes = RunMediaChanges(harmony);
        while (changes.MoveNext()) yield return changes.Current;
        T("EmojiManager").GetMethod("SetPreview", All).Invoke(panel, new object[] { prepared, "本地图片预览" });
        object emoji = Activator.CreateInstance(T("EmojiData"));
        T("EmojiData").GetField("emojiName").SetValue(emoji, "测试收藏");
        T("EmojiData").GetField("emojiUrl").SetValue(emoji, "https://fixture.example/smile.png");
        if ((bool)T("EmojiManager").GetMethod("IsFavorite", All).Invoke(panel, new object[] { "https://fixture.example/smile.png" }))
            T("EmojiManager").GetMethod("ToggleFavorite", All).Invoke(panel, new[] { emoji });
        T("EmojiManager").GetMethod("ToggleFavorite", All).Invoke(panel, new[] { emoji });
        ((IDictionary)T("EmojiManager").GetField("thumbnailCache", All).GetValue(panel))["https://fixture.example/smile.png"] = prepared;
        string favoriteJson = File.ReadAllText(Path.Combine(Path.GetDirectoryName(Application.dataPath), "YxMod/emoji-favorites.json"));
        Check(favoriteJson.Contains("测试收藏") && favoriteJson.Contains("https://fixture.example/smile.png"), "收藏名称与链接通过受保护 JSON 类型持久化");
        int dialogSize = System.Runtime.InteropServices.Marshal.SizeOf(T("EmojiManager").GetNestedType("OpenFileName", All));
        Check(dialogSize == 152, "本地文件选择器使用正确 x64 结构布局：" + dialogSize);
        var uiCamera = new GameObject("UIFrameClear").AddComponent<Camera>(); uiCamera.cullingMask = 0;
        uiCamera.clearFlags = CameraClearFlags.SolidColor; uiCamera.backgroundColor = Color.black; uiCamera.depth = 10000;
        draw = true;
        yield return null; yield return new WaitForEndOfFrame();
        if (guiError != null) throw guiError;
        Check(painted[tab], "受保护 IMGUI 上传页面实际完成 Repaint");
        var uploadShot = Snapshot("upload.png");
        Color panePixel = uploadShot.GetPixel(340, uploadShot.height - 1 - 460);
        Check(panePixel.r > 0.025f && Math.Abs(panePixel.r - panePixel.g) < 0.01f && Math.Abs(panePixel.g - panePixel.b) < 0.01f,
            "内容区域使用主菜单灰色背景而非黑色透明窗口");
        Destroy(uploadShot);
        Check(((GUIStyle)T("EmojiManager").GetField("actionButtonStyle", All).GetValue(panel)).fontSize == 20
            && ((GUIStyle)T("EmojiManager").GetField("inputStyle", All).GetValue(panel)).fontSize == 20, "按钮与输入框共用主菜单20字号");
        tab = 1;
        yield return null; yield return new WaitForEndOfFrame();
        if (guiError != null) throw guiError;
        Check(painted[tab], "受保护 IMGUI 收藏页与顶部导航完成 Repaint");
        var favoritesShot = Snapshot("favorites.png");
        Color selectedTabPixel = favoritesShot.GetPixel(204, favoritesShot.height - 1 - 76);
        Check(selectedTabPixel.g > selectedTabPixel.r + 0.15f && selectedTabPixel.g > selectedTabPixel.b,
            "选中的顶部页签使用主菜单绿色高亮");
        Destroy(favoritesShot);
        hoverSample = prepared;
        yield return null; yield return new WaitForEndOfFrame();
        if (guiError != null) throw guiError;
        Check(hoverPainted, "悬停大图在窗口外层完成绘制");
        var panelShot = Snapshot("panel.png");
        Color hoverPixel = panelShot.GetPixel(270, panelShot.height - 1 - 294);
        Check(hoverPixel.r > prepared.GetPixel(256, 128).r * 0.85f, "放大预览位于菜单上层，原图颜色不被窗口遮暗");
        Destroy(panelShot);
        hoverSample = null;
        draw = false;
        if (File.Exists(Path.Combine(Doorstop.Entrypoint.Output, "skip-uploads.flag")))
        { Destroy(prepared); yield break; }
        string uploaded = null, error = null;
        Check(!NetGame.isServer && !NetGame.isClient, "直接上传验证不依赖房主或网络房间");
        yield return (IEnumerator)Call("EmojiUpload", "SendShared", bytes, new Action<string,string>((u,e) => { uploaded=u; error=e; }));
        Check(error == null && uploaded != null, "无需令牌的客户端实际上传并读取 Gitee 图片：" + (error ?? "成功"));
        string emojiUrl = uploaded;
        yield return new WaitForSeconds(2.1f);
        panoramaType = Doorstop.Entrypoint.Product.GetType("YxModDll.Mod.PanoramaScreenshot", true);
        string folder = (string)panoramaType.GetMethod("GetSaveFolder", All).Invoke(null, null);
        Directory.CreateDirectory(folder);
        string panoramaPath = Path.Combine(folder, "panorama_upload_fixture.png");
        var panorama = new Texture2D(2048, 1024, TextureFormat.RGBA32, false);
        var panoramaColors = new Color32[2048 * 1024];
        for (int y = 0; y < 1024; y++) for (int x = 0; x < 2048; x++) panoramaColors[y * 2048 + x] = new Color32((byte)(x / 8), (byte)(y / 4), 79, 255);
        panorama.SetPixels32(panoramaColors); panorama.Apply();
        byte[] panoramaBytes = panorama.EncodeToPNG(); Destroy(panorama);
        File.WriteAllBytes(panoramaPath, panoramaBytes);
        Component panoramaComponent = new GameObject("PanoramaSharingFixture").AddComponent(panoramaType); ((Behaviour)panoramaComponent).enabled = false;
        drawPanorama = true;
        yield return null; yield return new WaitForEndOfFrame();
        if (guiError != null) throw guiError;
        Check(panoramaPainted, "全景图管理上传/复制/预览按钮实际完成 Repaint");
        drawPanorama = false;
        yield return (IEnumerator)panoramaType.GetMethod("UploadShare", All).Invoke(panoramaComponent, new object[] { new FileInfo(panoramaPath) });
        Check(File.Exists(panoramaPath + ".share.json"), "全景图管理实际上传并持久化分享链接");
        object record = JsonUtility.FromJson(File.ReadAllText(panoramaPath + ".share.json"), Doorstop.Entrypoint.Product.GetType("YxModDll.Mod.PanoramaShareRecord", true));
        string panoramaUrl = (string)record.GetType().GetField("imageUrl").GetValue(record);
        string viewerUrl = (string)Call("EmojiUpload", "PanoramaViewerUrl", panoramaUrl);
        File.WriteAllLines(Path.Combine(Doorstop.Entrypoint.Output, "upload-urls.txt"), new[] { emojiUrl, panoramaUrl, viewerUrl });
        Log("PANORAMA_URL " + panoramaUrl);
        Log("SHARE_STATUS " + panoramaType.GetField("shareStatus", All).GetValue(null));
        Log("CLIPBOARD_MATCH " + (GUIUtility.systemCopyBuffer == viewerUrl));
        Check(panoramaUrl.Contains("/panorama/") && GUIUtility.systemCopyBuffer.StartsWith("https://yxmod.cc/panorama.html?img="), "全景原图使用独立 Gitee 目录并生成360度分享页");
        Check(panoramaType.GetMethod("GetShareRecord", All).Invoke(null, new object[] { new FileInfo(panoramaPath) }) != null, "重读全景分享记录保留文件时间与长度");
        Destroy(prepared);
    }

    IEnumerator RunMediaChanges(Harmony harmony)
    {
        string fixtures = Path.Combine(Path.GetDirectoryName(Application.dataPath), "fixtures");
        byte[] gif = File.ReadAllBytes(Path.Combine(fixtures, "wide.gif"));
        object animation = Activator.CreateInstance(T("EmojiAnimation"), All, null, new object[] { gif }, null);
        var texture = (Texture2D)T("EmojiAnimation").GetField("Texture", All).GetValue(animation);
        Check(texture.width == 512 && texture.height == 128 && texture.GetPixel(100, 60).r > .9f, "受保护 GIF 首帧解码和原比例");
        FieldInfo nextFrame = T("EmojiAnimation").GetField("nextFrame", All);
        Check((float)nextFrame.GetValue(animation) > Time.unscaledTime, "GIF 首帧保持到指定的帧截止时间");
        T("EmojiAnimation").GetMethod("Update", All).Invoke(animation, null);
        Check(texture.GetPixel(100, 60).r > .9f, "未到帧截止时间时 GIF 不提前播放");
        // Inject only the timer boundary so slow shader/font initialization cannot skip the expected frame.
        nextFrame.SetValue(animation, Time.unscaledTime - .001f);
        T("EmojiAnimation").GetMethod("Update", All).Invoke(animation, null);
        Check(texture.GetPixel(100, 60).b > .9f, "Unity GIF 按帧延时播放，复用同一纹理");
        ((IDisposable)animation).Dispose();
        animation = Activator.CreateInstance(T("EmojiAnimation"), All, null,
            new object[] { File.ReadAllBytes(Path.Combine(fixtures, "once.gif")) }, null);
        yield return new WaitForSecondsRealtime(.12f);
        T("EmojiAnimation").GetMethod("Update", All).Invoke(animation, null);
        Check((bool)T("EmojiAnimation").GetField("stopped", All).GetValue(animation), "没有循环扩展的 GIF 播放一次后停止");
        ((IDisposable)animation).Dispose();

        byte[] bmp = File.ReadAllBytes(Path.Combine(fixtures, "clipboard.bmp")), dib = new byte[bmp.Length - 14];
        Array.Copy(bmp, 14, dib, 0, dib.Length);
        byte[] png = (byte[])Call("EmojiClipboard", "DecodeDib", dib);
        var clipboardImage = (Texture2D)Call("EmojiUpload", "Prepare", png);
        Color32 pixel = clipboardImage.GetPixel(12, 12);
        Check(clipboardImage.width == 48 && clipboardImage.height == 32 && Math.Abs(pixel.r - 210) < 3
            && Math.Abs(pixel.g - 95) < 3, "Windows 剪贴板 DIB 转 PNG 保留颜色和比例");
        Destroy(clipboardImage);

        var canvasObject = new GameObject("ChatMediaCanvas", typeof(RectTransform), typeof(Canvas));
        canvasObject.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
        var holder = new GameObject("ChatHolder", typeof(RectTransform)); holder.transform.SetParent(canvasObject.transform, false);
        var holderRect = (RectTransform)holder.transform; holderRect.sizeDelta = new Vector2(600, 500);
        Component hook = holder.AddComponent(T("HookNetChat")); ((Behaviour)hook).enabled = false;
        T("HookNetChat").GetField("oldParent", All).SetValue(hook, holder.transform);
        T("HookNetChat").GetMethod("InitUI", All).Invoke(hook, null);
        string url = "https://fixture.example/chat-wide.gif";
        string cache = Path.Combine(Path.GetDirectoryName(Application.dataPath), "YxMod", "Pic"); Directory.CreateDirectory(cache);
        File.WriteAllBytes(Path.Combine(cache, (string)Call("UrlImage", "GetSafePicFileName", url)), gif);
        T("HookNetChat").GetMethod("AddImageMessage", All).Invoke(hook, new object[] { "测试玩家", url });
        yield return null; yield return null;
        var content = (GameObject)T("HookNetChat").GetField("content", All).GetValue(hook);
        var raw = content.GetComponentInChildren<UnityEngine.UI.RawImage>();
        Check(raw != null && Math.Abs(raw.rectTransform.rect.height - 100) < .1f && Math.Abs(raw.rectTransform.rect.width - 400) < .1f,
            "聊天图片固定高度 100、宽度按 4:1 比例显示为 400");
        Component tag = content.GetComponentInChildren(T("UrlImage").GetNestedType("ImageMsgTag", All));
        Check(tag != null && tag.GetType().GetField("animation", All).GetValue(tag) != null, "聊天 GIF 保留动画播放对象");
        Destroy(canvasObject);

        // Inject clipboard data at its read boundary; never replace the user's actual clipboard.
        harmony.Patch(T("EmojiClipboard").GetMethod("TryRead", All), new HarmonyMethod(typeof(EmojiMediaProbe).GetMethod("ClipboardFixture", All)));
        T("EmojiManager").GetField("activePanel", All).SetValue(null, panel);
        var inputObject = new GameObject("ChatPasteInput", typeof(RectTransform), typeof(UnityEngine.UI.InputField));
        var input = inputObject.GetComponent<UnityEngine.UI.InputField>();
        var textObject = new GameObject("Text", typeof(RectTransform), typeof(UnityEngine.UI.Text)); textObject.transform.SetParent(inputObject.transform, false);
        input.textComponent = textObject.GetComponent<UnityEngine.UI.Text>(); input.textComponent.font = Resources.GetBuiltinResource<Font>("Arial.ttf");
        input.text = "未发送的草稿";
        Call("EmojiChatInput", "Attach", input);
        Component editor = inputObject.GetComponent(T("EmojiChatInput"));
        // Use a fresh preview so replacing it cannot destroy the original UI fixture.
        T("EmojiManager").GetField("mediaPreview", All).SetValue(panel, null);
        clipboardFixture = png;
        T("EmojiChatInput").GetMethod("ProcessKey", All).Invoke(editor,
            new object[] { new Event { type = EventType.KeyDown, keyCode = KeyCode.V, modifiers = EventModifiers.Control } });
        Check(input.text == "未发送的草稿" && (bool)T("EmojiManager").GetField("showPanel", All).GetValue(panel)
            && T("EmojiManager").GetField("selectedTab", All).GetValue(panel).ToString() == "Upload"
            && T("EmojiManager").GetField("mediaPreview", All).GetValue(panel) != null,
            "聊天输入框 Ctrl+V 图片直接打开上传预览，保留未发送草稿");
        clipboardFixture = gif;
        T("EmojiChatInput").GetMethod("ProcessKey", All).Invoke(editor,
            new object[] { new Event { type = EventType.KeyDown, keyCode = KeyCode.V, modifiers = EventModifiers.Control } });
        Check(T("EmojiManager").GetField("mediaAnimation", All).GetValue(panel) != null
            && ((byte[])T("EmojiManager").GetField("mediaGif", All).GetValue(panel)).Length == gif.Length,
            "Ctrl+V GIF 预览保留完整动画上传数据");
        T("EmojiManager").GetMethod("ReleaseMediaPreview", All).Invoke(panel, null);
        T("EmojiManager").GetField("showPanel", All).SetValue(panel, false);
        harmony.Unpatch(T("EmojiClipboard").GetMethod("TryRead", All), HarmonyPatchType.All, harmony.Id);
        Destroy(inputObject);
    }
    static Texture2D Snapshot(string name)
    {
        // Read the completed frame synchronously; CaptureScreenshot writes asynchronously.
        var shot = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false);
        shot.ReadPixels(new Rect(0, 0, Screen.width, Screen.height), 0, 0); shot.Apply();
        File.WriteAllBytes(Path.Combine(Doorstop.Entrypoint.Output, name), shot.EncodeToPNG());
        return shot;
    }
}
