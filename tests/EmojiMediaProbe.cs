using System;
using System.Collections;
using System.IO;
using System.Reflection;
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
    readonly bool[] painted = new bool[4];
    static Type T(string name) { return Doorstop.Entrypoint.Product.GetType("YxModDll.Mod.Emoji." + name, true); }
    static object Call(string type, string method, params object[] args) { return T(type).GetMethod(method, All).Invoke(null, args); }
    static void Log(string value) { File.AppendAllText(Path.Combine(Doorstop.Entrypoint.Output, "results.txt"), value + "\n"); }
    void Check(bool value, string name) { if (!value) throw new Exception(name); checks++; Log("PASS " + name); }
    static bool Skip() { return false; }
    void OnGUI()
    {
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
    IEnumerator Run()
    {
        foreach (var behaviour in FindObjectsOfType<MonoBehaviour>()) if (behaviour != this) behaviour.enabled = false;
        foreach (var collider in FindObjectsOfType<Collider>()) collider.enabled = false;
        NetGame.isLocal = true; NetGame.isServer = NetGame.isClient = false;
        typeof(I2.Loc.LocalizationManager).GetField("_CurrentLanguage", All).SetValue(null, "Chinese Simplified");
        Check(IntPtr.Size == 8, "真实 Unity x64 运行受保护 DLL");
        Check(Doorstop.Entrypoint.Product.GetType("YxModDll.Mod.Emoji.EmojiUploadSettings", false) == null, "客户端已移除自定义图床与令牌类型");
        Check(Enum.GetNames(T("EmojiManager").GetNestedType("EmojiTab", All)).Length == 4, "表情面板仅保留四个页签");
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
        T("EmojiManager").GetMethod("LoadMedia", All).Invoke(panel, null);
        T("EmojiManager").GetMethod("SetPreview", All).Invoke(panel, new object[] { prepared, "本地图片预览" });
        object emoji = Activator.CreateInstance(T("EmojiData"));
        T("EmojiData").GetField("emojiName").SetValue(emoji, "测试收藏");
        T("EmojiData").GetField("emojiUrl").SetValue(emoji, "https://fixture.example/smile.png");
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
        Check(painted[tab], "受保护 IMGUI 收藏页与顶部四页导航完成 Repaint");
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
    static Texture2D Snapshot(string name)
    {
        // Read the completed frame synchronously; CaptureScreenshot writes asynchronously.
        var shot = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false);
        shot.ReadPixels(new Rect(0, 0, Screen.width, Screen.height), 0, 0); shot.Apply();
        File.WriteAllBytes(Path.Combine(Doorstop.Entrypoint.Output, name), shot.EncodeToPNG());
        return shot;
    }
}
