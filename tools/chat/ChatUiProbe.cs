using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Multiplayer;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Doorstop
{
    public static class Entrypoint
    {
        public static void Start()
        {
            bool started = false;
            SceneManager.sceneLoaded += (scene, mode) =>
            {
                if (started) return;
                started = true;
                new GameObject("ChatUiProbe").AddComponent<ChatUiProbe>();
            };
        }
    }
}

public sealed partial class ChatUiProbe : MonoBehaviour
{
    [Serializable] public sealed class RectData
    {
        public Vector2 anchorMin, anchorMax, pivot, anchoredPosition, sizeDelta;
        public void Apply(RectTransform value)
        {
            value.anchorMin = anchorMin; value.anchorMax = anchorMax; value.pivot = pivot;
            value.sizeDelta = sizeDelta; value.anchoredPosition = anchoredPosition;
        }
    }
    [Serializable] public sealed class NativeReference
    {
        public RectData chat, area, text, input;
        public Color background, inputBackground, textColor;
        public Vector2 referenceResolution;
        public float matchWidthOrHeight, lineSpacing;
        public int fontSize, fontStyle, alignment;
        static Dictionary<string, object> Map(object value) { return (Dictionary<string, object>)value; }
        static Vector2 Vector(object value)
        { var m = Map(value); return new Vector2(Convert.ToSingle(m["x"]), Convert.ToSingle(m["y"])); }
        static Color ColorValue(object value)
        { var m = Map(value); return new Color(Convert.ToSingle(m["r"]), Convert.ToSingle(m["g"]), Convert.ToSingle(m["b"]), Convert.ToSingle(m["a"])); }
        static RectData RectValue(object value)
        {
            var m = Map(value);
            return new RectData { anchorMin = Vector(m["anchorMin"]), anchorMax = Vector(m["anchorMax"]), pivot = Vector(m["pivot"]),
                anchoredPosition = Vector(m["anchoredPosition"]), sizeDelta = Vector(m["sizeDelta"]) };
        }
        public static NativeReference Read(string text)
        {
            var m = Map(YxModDll.Mod.Pets.PetJson.Parse(text));
            return new NativeReference { chat = RectValue(m["chat"]), area = RectValue(m["area"]), text = RectValue(m["text"]), input = RectValue(m["input"]),
                background = ColorValue(m["background"]), inputBackground = ColorValue(m["inputBackground"]), textColor = ColorValue(m["textColor"]),
                referenceResolution = Vector(m["referenceResolution"]), matchWidthOrHeight = Convert.ToSingle(m["matchWidthOrHeight"]),
                lineSpacing = Convert.ToSingle(m["lineSpacing"]), fontSize = Convert.ToInt32(m["fontSize"]), fontStyle = Convert.ToInt32(m["fontStyle"]), alignment = Convert.ToInt32(m["alignment"]) };
        }
    }
    const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
    string output, report;
    Assembly product;
    Component hook;
    Canvas canvas;
    Camera renderCamera;
    RectTransform content, root, viewport;
    Image nativeBackground;
    NetChat chat;
    Type inputType, viewType;
    NativeReference reference;
    MethodInfo show;
    CanvasGroup nativeGroup;
    FieldInfo phase, speed, dismissIn;
    int checks, errors;
    bool ready;
    string clipboard;
    static string Arg(string name, string fallback)
    {
        string[] args = Environment.GetCommandLineArgs();
        for (int i = 0; i + 1 < args.Length; i++) if (args[i] == name) return args[i + 1];
        return fallback;
    }
    void Log(string text) { File.AppendAllText(report, text + "\n"); }
    void Check(bool result, string text)
    {
        if (!result) throw new Exception(text);
        checks++; Log("PASS " + text);
    }
    object Call(object instance, string name, params object[] args)
    { return instance.GetType().GetMethod(name, All).Invoke(instance, args); }
    object Field(string name) { return hook.GetType().GetField(name, All).GetValue(hook); }
    void SetField(string name, object value) { hook.GetType().GetField(name, All).SetValue(hook, value); }
    void Static(Type type, string name, params object[] args) { type.GetMethod(name, All).Invoke(null, args); }
    void Awake()
    {
        output = Arg("-probe-output", Path.GetDirectoryName(System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName));
        Directory.CreateDirectory(output); report = Path.Combine(output, "results.txt");
        File.WriteAllText(report, "ENTRY protected Unity chat UI probe\n");
        Application.runInBackground = true; QualitySettings.vSyncCount = 0; Application.targetFrameRate = 60;
        Time.timeScale = 1;
        clipboard = GUIUtility.systemCopyBuffer;
        Application.logMessageReceived += (message, stack, type) =>
        {
            if (ready && (type == LogType.Error || type == LogType.Exception || type == LogType.Assert))
            { errors++; Log("ENGINE_ERROR " + message + " " + stack); }
        };
    }
    IEnumerator Start()
    {
        IEnumerator run = Run();
        while (true)
        {
            bool more; object current = null;
            try { more = run.MoveNext(); if (more) current = run.Current; }
            catch (Exception ex)
            {
                Log("FAIL " + ex); GUIUtility.systemCopyBuffer = clipboard; Environment.ExitCode = 1; Application.Quit(); yield break;
            }
            if (!more) break;
            yield return current;
        }
        GUIUtility.systemCopyBuffer = clipboard;
        Log("DONE checks=" + checks + " errors=" + errors);
        Environment.ExitCode = errors == 0 ? 0 : 1; Application.Quit();
    }
    IEnumerator Frames(int n) { for (int i = 0; i < n; i++) yield return null; }
    RectTransform RectNode(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform)); go.transform.SetParent(parent, false);
        return (RectTransform)go.transform;
    }
    Text Label(string name, Transform parent, string text)
    {
        Text value = RectNode(name, parent).gameObject.AddComponent<Text>();
        value.font = Resources.GetBuiltinResource<Font>("Arial.ttf"); value.fontSize = 18;
        value.color = Color.white; value.text = text;
        value.rectTransform.anchorMin = Vector2.zero; value.rectTransform.anchorMax = Vector2.one;
        value.rectTransform.offsetMin = new Vector2(8, 4); value.rectTransform.offsetMax = new Vector2(-8, -4);
        return value;
    }
    void CreateFixture()
    {
        Check(Application.companyName == "CodexTests" && Application.productName == "HFFChatUiProbe", "isolated preferences");
        string runtime = Path.GetDirectoryName(System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName);
        reference = NativeReference.Read(File.ReadAllText(Path.Combine(runtime, "NativeChatReference.json")));
        foreach (GameObject go in SceneManager.GetActiveScene().GetRootGameObjects()) if (go != gameObject) go.SetActive(false);
        foreach (NetChat existing in Resources.FindObjectsOfTypeAll<NetChat>()) existing.enabled = false;
        var camera = new GameObject("ProbeCamera").AddComponent<Camera>();
        camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.33f, .57f, .66f);
        camera.transform.position = new Vector3(0, 0, -10);
        renderCamera = camera;
        canvas = new GameObject("ChatCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster)).GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = camera; canvas.planeDistance = 1;
        CanvasScaler scaler = canvas.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = reference.referenceResolution; scaler.matchWidthOrHeight = reference.matchWidthOrHeight;
        new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
        var net = new GameObject("FixtureNetGame").AddComponent<NetGame>(); net.enabled = false; NetGame.instance = net;
        net.local = net.server = new NetHost(null, "测试玩家") { hostId = 0, isLocal = true, isReady = true };
        NetGame.isNetStarted = NetGame.isServer = true; NetGame.isClient = NetGame.isLocal = false;
        RectTransform chatRoot = RectNode("FixtureNativeChat", canvas.transform);
        reference.chat.Apply(chatRoot);
        chatRoot.gameObject.SetActive(false); nativeGroup = chatRoot.gameObject.AddComponent<CanvasGroup>();
        chat = chatRoot.gameObject.AddComponent<NetChat>(); chat.enabled = false;
        RectTransform area = RectNode("MessageArea", chatRoot);
        reference.area.Apply(area);
        nativeBackground = area.gameObject.AddComponent<Image>(); nativeBackground.color = reference.background;
        chat.text = Label("NativeText", area, ""); chat.receivedUI = area.gameObject;
        reference.text.Apply(chat.text.rectTransform);
        chat.text.fontSize = reference.fontSize; chat.text.fontStyle = (FontStyle)reference.fontStyle;
        chat.text.alignment = (TextAnchor)reference.alignment; chat.text.lineSpacing = reference.lineSpacing; chat.text.color = reference.textColor;
        RectTransform input = RectNode("InputField", chatRoot);
        reference.input.Apply(input);
        Image inputBackground = input.gameObject.AddComponent<Image>(); inputBackground.color = reference.inputBackground;
        chat.input = input.gameObject.AddComponent<InputField>(); chat.input.targetGraphic = inputBackground;
        chat.input.textComponent = Label("InputText", input, ""); chat.input.placeholder = Label("Placeholder", input, "输入消息…");
        chat.typeUI = input.gameObject; chat.colors = new[] { Color.cyan, Color.yellow };
        chatRoot.gameObject.SetActive(true); NetChat.instance = chat; NetChat.visible = NetChat.typing = true;
        root = area;
        product = Assembly.LoadFrom(Path.Combine(runtime, "Product.dll"));
    }
    void AttachProduct()
    {
        Type patchType = product.GetTypes().Single(t => t.GetMethods(All | BindingFlags.DeclaredOnly).Any(m =>
            m.IsStatic && m.ReturnType == typeof(void) && m.GetParameters().Select(p => p.ParameterType).SequenceEqual(new[] { typeof(NetChat), typeof(bool), typeof(bool) })));
        show = patchType.GetMethods(All | BindingFlags.DeclaredOnly).Single(m => m.IsStatic && m.ReturnType == typeof(void)
            && m.GetParameters().Select(p => p.ParameterType).SequenceEqual(new[] { typeof(NetChat), typeof(bool), typeof(bool) }));
        new GameObject("ProtectedChatLifecycle").AddComponent(patchType);
        hook = new GameObject("ProtectedChatComponent").AddComponent(product.GetType("YxModDll.Mod.Emoji.HookNetChat", true));
        inputType = product.GetType("YxModDll.Mod.Emoji.EmojiChatInput", true);
        viewType = product.GetType("YxModDll.Mod.ChatMessageView", true);
        phase = typeof(NetChat).GetField("phase", All); speed = typeof(NetChat).GetField("speed", All); dismissIn = typeof(NetChat).GetField("dismissIn", All);
        chat.enabled = true;
    }
    void Show(bool messages, bool typing) { show.Invoke(null, new object[] { chat, messages, typing }); }
    void Add(string text) { Call(hook, "AddTextMessage", "", text); }
    void Clear()
    {
        while (content.childCount > 0)
        {
            Transform child = content.GetChild(0); child.SetParent(null, false); Destroy(child.gameObject);
        }
        SetField("followLatest", true); SetField("unread", 0); SetField("layoutDirty", true); Call(hook, "GoToLatest");
    }
    Rect Pixels(RectTransform rt)
    {
        var corners = new Vector3[4]; rt.GetWorldCorners(corners);
        Camera camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        Vector2 first = RectTransformUtility.WorldToScreenPoint(camera, corners[0]);
        Vector2 last = RectTransformUtility.WorldToScreenPoint(camera, corners[2]);
        return Rect.MinMaxRect(first.x, first.y, last.x, last.y);
    }
    void Geometry(string label)
    {
        Rect pixels = Pixels(root), input = Pixels(chat.input.GetComponent<RectTransform>());
        Rect original = Pixels(nativeBackground.rectTransform), originalText = Pixels(chat.text.rectTransform), view = Pixels(viewport);
        Check(nativeBackground.enabled && nativeBackground.color == reference.background, label + ": native background preserved");
        Check(Mathf.Abs(pixels.x - original.x) < 1 && Mathf.Abs(pixels.y - original.y) < 1 && Mathf.Abs(pixels.width - original.width) < 1 && Mathf.Abs(pixels.height - original.height) < 1, label + ": exact native message-area bounds");
        Check(Mathf.Abs(view.x - originalText.x) < 1 && Mathf.Abs(view.y - originalText.y) < 1 && Mathf.Abs(view.width - originalText.width) < 1 && Mathf.Abs(view.height - originalText.height) < 1, label + ": native text margins");
        Check(root.GetComponent<Image>() == null && viewport.GetComponent<Image>().color.a == 0, label + ": no replacement background layer");
        Check(pixels.xMin >= 0 && pixels.xMax <= Screen.width + 1 && pixels.yMax <= Screen.height, label + ": screen bounds");
        Check(Mathf.Abs(pixels.xMin - input.xMin) <= 1 && pixels.yMin >= input.yMax - 1, label + ": native input alignment");
        Check(root.Find("ChatGuide") == null, label + ": no permanent help banner");
        Log("GEOMETRY " + label + " screen=" + Screen.width + "x" + Screen.height + " chat=" + pixels + " content=" + content.rect.height);
    }
    void Capture(string name, bool expectMessages = true)
    {
        // Hidden batch players return a black swap-chain screenshot. Render the
        // real Canvas through the real camera into a texture for visual QA.
        RenderMode previousMode = canvas.renderMode; Camera previousCamera = canvas.worldCamera;
        canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = renderCamera; canvas.planeDistance = 1;
        var target = new RenderTexture(Screen.width, Screen.height, 24); target.Create();
        renderCamera.targetTexture = target;
        Canvas.ForceUpdateCanvases(); renderCamera.Render();
        RenderTexture previousTarget = RenderTexture.active; RenderTexture.active = target;
        var bitmap = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
        bitmap.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0); bitmap.Apply();
        File.WriteAllBytes(Path.Combine(output, name + ".png"), bitmap.EncodeToPNG());
        Color32[] pixels = bitmap.GetPixels32(); Rect panel = Pixels(root); int visible = 0;
        for (int y = Mathf.Max(0, (int)panel.yMin); y < Mathf.Min(target.height, (int)panel.yMax); y++)
            for (int x = Mathf.Max(0, (int)panel.xMin); x < Mathf.Min(target.width, (int)panel.xMax); x++)
            { Color32 value = pixels[y * target.width + x]; if (value.r + value.g + value.b > 600) visible++; }
        Check(expectMessages ? visible > 20 : visible == 0, name + (expectMessages ? ": actual Canvas renders visible message pixels" : ": closed chat renders no ghost text"));
        RenderTexture.active = previousTarget; renderCamera.targetTexture = null;
        canvas.renderMode = previousMode; canvas.worldCamera = previousCamera;
        Destroy(bitmap); target.Release(); Destroy(target);
    }
    Component AddRich(string json)
    {
        MethodInfo add = hook.GetType().GetMethod("AddRichMessage", All);
        Type message = add.GetParameters()[0].ParameterType;
        MethodInfo parse = message.GetMethods(All).Single(m => m.IsStatic && m.ReturnType == typeof(bool) && m.GetParameters().Length == 4 && m.GetParameters()[1].ParameterType == typeof(bool));
        object[] args = { json, false, null, null };
        Check((bool)parse.Invoke(null, args), "protected JSON parser accepts interactive component");
        add.Invoke(hook, new[] { args[2], null });
        return content.GetChild(content.childCount - 1).GetComponent(viewType);
    }
    Vector2 Pointer(Component view, string label)
    {
        Text text = view.GetComponent<Text>(); int index = text.text.IndexOf(label, StringComparison.Ordinal);
        Check(index >= 0, "interactive label exists: " + label);
        Vector2 caret = (Vector2)text.GetType().GetMethod("LocalCaret", All).Invoke(text, new object[] { index });
        Camera camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        return RectTransformUtility.WorldToScreenPoint(camera, text.rectTransform.TransformPoint(caret + new Vector2(3, -6)));
    }
    void Click(Component view, string label, PointerEventData.InputButton button = PointerEventData.InputButton.Left)
    {
        var data = new PointerEventData(EventSystem.current) { position = Pointer(view, label), button = button };
        Call(view, "OnPointerClick", data);
    }
    void Key(Component bridge, KeyCode key) { Call(bridge, "ProcessKey", new Event { type = EventType.KeyDown, keyCode = key }); }
    IEnumerator Run()
    {
        Screen.SetResolution(int.Parse(Arg("-probe-width", "1280")), int.Parse(Arg("-probe-height", "720")), false); yield return Frames(8);
        CreateFixture(); yield return Frames(5);
        string performance = Arg("-probe-performance", "");
        if (performance.Length > 0)
        {
            IEnumerator benchmark = Performance(performance);
            while (benchmark.MoveNext()) yield return benchmark.Current;
            yield break;
        }
        string[] lines = { "<color=#FFE877>/list - 查看玩家列表</color>", "<color=#FFE877>/mute - 将玩家静音</color>", "<color=#FFE877>/kick - 踢出指定玩家</color>", "<b><color=#8DDAF5>Feiyuyu</color></b> 你好，测试聊天历史 😀" };
        chat.text.text = string.Join("\n", lines);
        yield return Frames(3); Capture("vanilla");
        AttachProduct(); yield return Frames(15); Show(true, true); yield return Frames(10);
        root = GameObject.Find("CustomChatRoot").GetComponent<RectTransform>();
        viewport = (RectTransform)root.Find("ChatViewport"); content = (RectTransform)viewport.Find("Content"); ready = true;
        Check(FindObjectsOfType<NetChat>().Count(c => c.enabled) == 1, "one active NetChat drives the isolated native lifecycle");
        Check(nativeBackground.enabled && !chat.text.gameObject.activeSelf, "protected hook preserves native background and replaces only text");
        foreach (string line in lines) Add(line);
        yield return Frames(4); Geometry("native-style");
        Check(content.GetComponentsInChildren<Text>().All(t => t.fontSize == chat.text.fontSize && t.lineSpacing == chat.text.lineSpacing), "normal messages inherit native font size and line spacing");
        Capture("enhanced"); yield return Frames(3);

        for (int i = 0; i < 60; i++) Add("历史消息 " + i + "：中文、Emoji 😀 与自动换行，保留阅读位置。");
        yield return Frames(3); Call(hook, "HandleScrollKey", KeyCode.PageUp, false); yield return Frames(2);
        float reading = content.anchoredPosition.y;
        Add("新消息：阅读历史时不要跳回底部。"); yield return Frames(3);
        Check(Mathf.Abs(reading - content.anchoredPosition.y) <= 1, "incoming message preserves scroll position");
        Check((int)Field("unread") == 1 && ((GameObject)Field("latest")).activeSelf, "new-message indicator appears only while reading history");
        Capture("scrolling"); yield return Frames(2);
        Call(hook, "GoToLatest"); yield return Frames(2);
        Check(!((GameObject)Field("latest")).activeSelf && (int)Field("unread") == 0, "return-to-latest clears unread indicator");
        for (int i = 0; i < 260; i++) Add("容量测试 " + i);
        yield return Frames(3); Check(content.childCount == 200, "retained message objects are bounded to 200");
        Call(hook, "HandleScrollKey", KeyCode.Home, true); yield return Frames(2);
        Check(content.anchoredPosition.y <= 1, "Ctrl+Home reaches earliest retained message");
        Call(hook, "HandleScrollKey", KeyCode.End, true); yield return Frames(2);
        Check(Mathf.Abs(content.anchoredPosition.y - (content.rect.height - viewport.rect.height)) <= 1, "Ctrl+End reaches latest message");
        Call(hook, "HandleScrollKey", KeyCode.PageUp, false); yield return Frames(2);
        RectTransform readingAnchor = (RectTransform)content.GetChild(180);
        float readingY = readingAnchor.position.y;
        Add("超过历史容量时保留正在阅读消息的位置。"); yield return Frames(3);
        Check(readingAnchor != null && Mathf.Abs(readingAnchor.position.y - readingY) < .1f, "trimming at full capacity preserves a retained message's screen position");

        Clear(); Component copy = AddRich("{\"text\":\"跨行中文 👨‍👩‍👧‍👦 \",\"extra\":[{\"text\":\"[复制]\",\"color\":\"aqua\",\"hoverEvent\":{\"action\":\"show_text\",\"value\":\"悬浮说明\"},\"clickEvent\":{\"action\":\"copy_to_clipboard\",\"value\":\"已复制中文😀\"}}]}");
        Component suggest = AddRich("{\"text\":\"[填入邀请命令]\",\"clickEvent\":{\"action\":\"suggest_command\",\"value\":\"/tpa 2\"}}");
        Component url = AddRich("{\"text\":\"[打开链接]\",\"clickEvent\":{\"action\":\"open_url\",\"value\":\"https://example.com\"}}");
        yield return Frames(4); Click(copy, "[复制]");
        Check(GUIUtility.systemCopyBuffer == "已复制中文😀", "real pointer hit executes copy action");
        Click(suggest, "[填入邀请命令]"); yield return Frames(2);
        Check(chat.input.text == "/tpa 2", "real pointer hit fills input field");
        Click(url, "[打开链接]");
        Check((bool)viewType.GetProperty("HasPopup", All).GetValue(null, null), "URL click opens review dialog without opening browser");
        yield return Frames(3);
        Check(errors == 0, "protected URL dialog renders without GUI errors");
        Static(viewType, "ClosePopup");
        Click(copy, "跨行中文", PointerEventData.InputButton.Right);
        Check(GUIUtility.systemCopyBuffer == "跨行中文 👨‍👩‍👧‍👦 [复制]", "right click copies readable message");
        Check(Call(copy, "Hit", new Vector2(0, 0)) == null, "pointer outside clipped viewport has no action");
        Capture("interactive"); yield return Frames(3);

        Call(hook, "YxPrint", (uint)0, "<color=#8DDAF5>测试名字</color>", "名字悬浮和点击测试");
        yield return Frames(3);
        Component named = content.GetChild(content.childCount - 1).GetComponent(viewType);
        Check(Call(named, "Hit", Pointer(named, "测试名字")) != null, "formatted name resolves its interactive span");
        Click(named, "测试名字"); yield return Frames(3);
        Check((bool)viewType.GetProperty("HasPopup", All).GetValue(null, null) && errors == 0, "protected player menu opens and renders");
        Static(viewType, "ClosePopup");
        NetHost originalHost = NetGame.instance.server;
        NetGame.instance.server = new NetHost(null, "新连接") { hostId = 0, isReady = true };
        Click(named, "测试名字");
        Check(!(bool)viewType.GetProperty("HasPopup", All).GetValue(null, null), "old name cannot act on a reused host ID");
        NetGame.instance.server = originalHost;

        Static(inputType, "BeginChat"); Static(inputType, "RememberChat", "第一条"); Static(inputType, "RememberChat", "第二条😀"); Static(inputType, "SetChatText", "草稿内容");
        yield return Frames(2); Component bridge = chat.input.GetComponent(inputType);
        Key(bridge, KeyCode.UpArrow); Check(chat.input.text == "第二条😀", "protected input recalls latest history");
        Key(bridge, KeyCode.UpArrow); Check(chat.input.text == "第一条", "protected input recalls older history");
        Key(bridge, KeyCode.DownArrow); Key(bridge, KeyCode.DownArrow);
        Check(chat.input.text == "草稿内容", "protected input restores unsent draft");
        inputType.GetField("lastCompositionFrame", All).SetValue(bridge, Time.frameCount);
        Key(bridge, KeyCode.UpArrow); Check(chat.input.text == "草稿内容", "IME composition guard retains arrow keys");
        inputType.GetField("lastCompositionFrame", All).SetValue(bridge, -10);

        foreach (int width in new[] { 1280, 1920, 2560 })
        {
            Screen.SetResolution(width, width * 9 / 16, false); yield return Frames(8); Geometry("resolution-" + width);
        }
        canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = Camera.main ?? FindObjectOfType<Camera>(); canvas.planeDistance = 1;
        yield return Frames(5); Geometry("camera-canvas");
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        Show(true, false); dismissIn.SetValue(chat, 20f); yield return Frames(4);
        Check(nativeBackground.enabled && nativeBackground.color == reference.background && !chat.typeUI.activeSelf, "passive chat retains the original background and hides input");
        Show(true, true); yield return Frames(3);

        Clear();
        string media = Arg("-probe-media", "http://127.0.0.1:18761");
        for (int i = 0; i < 30; i++) Call(hook, "AddImageMessage", "图片测试 " + i, media + (i % 2 == 0 ? "/test.png" : "/test.gif"), NetGame.instance.local);
        for (int i = 0; i < 240; i++) yield return null;
        RawImage[] pictures = content.GetComponentsInChildren<RawImage>();
        Check(pictures.Length == 30, "image and GIF history retained");
        Check(pictures.Any(p => !p.canvasRenderer.cull && p.texture != null && p.texture.width == 48), "visible image/GIF previews load");
        RawImage cachedPicture = pictures.Last(p => !p.canvasRenderer.cull && p.texture != null && p.texture.width == 48);
        Texture cachedTexture = cachedPicture.texture;
        Check(((ICollection)Field("mediaCache")).Count <= 12, "decoded media cache stays bounded");
        Call(hook, "HandleScrollKey", KeyCode.Home, true); yield return Frames(90);
        Check(pictures.Any(p => !p.canvasRenderer.cull && p.texture != null && p.texture.width == 48), "scrolling to older media loads its visible preview");
        Call(hook, "GoToLatest"); yield return Frames(30);
        Check(cachedTexture != null && cachedPicture.texture == cachedTexture, "short return scroll reuses the decoded preview");
        ScrollRect mediaScroll = root.GetComponent<ScrollRect>();
        for (int stop = 0; stop <= 12; stop++) { mediaScroll.verticalNormalizedPosition = 1f - stop / 12f; yield return Frames(12); }
        Check(((ICollection)Field("mediaCache")).Count <= 12 && pictures.Count(p => p.texture != null && p.texture.width == 48) <= 12, "scrolling through long media history evicts old decoded previews");
        Call(hook, "AddImageMessage", "大 GIF 缩略图", media + "/large.gif", NetGame.instance.local);
        yield return Frames(120);
        RawImage largeGif = content.GetChild(content.childCount - 1).GetComponentInChildren<RawImage>();
        Check(largeGif.texture != null && largeGif.texture.width == 256, "512-pixel GIF uses the requested 256-pixel chat thumbnail");
        Capture("images"); yield return Frames(3);

        // Exercise the actual protected NetChat.Update patch and the same Show
        // path used by typing, sending, Escape, image send and passive messages.
        Clear(); Add("原版开关效果测试：位置、背景、淡入淡出保持一致。"); yield return Frames(3);
        Check(((ICollection)Field("mediaCache")).Count == 0, "clearing history releases cached media");
        Rect beforeClose = Pixels(root); int retained = content.childCount;
        Show(false, false);
        Check(!NetChat.visible && !NetChat.typing && !chat.typeUI.activeSelf && (float)speed.GetValue(chat) == -2f, "close immediately hides input and uses native fade-out speed");
        yield return null;
        Check(nativeGroup.alpha == (float)phase.GetValue(chat) && nativeBackground.enabled, "background and messages share the native CanvasGroup fade");
        float until = Time.unscaledTime + .6f; while (Time.unscaledTime < until) yield return null;
        Check(nativeGroup.alpha == 0 && !chat.receivedUI.activeSelf && !chat.typeUI.activeSelf && MenuSystem.keyboardState == KeyboardState.None, "close completes with no active message panel or keyboard capture");
        Check(content.childCount == retained && Pixels(root) == beforeClose, "closing retains history without resizing the native panel");
        Capture("closed", false);
        chat.receivedUI.SetActive(true); yield return Frames(2);
        Check(!chat.receivedUI.activeSelf, "fully faded panel cannot remain active when alpha already equals zero");
        Show(true, true);
        Check(NetChat.visible && NetChat.typing && chat.typeUI.activeSelf && (float)speed.GetValue(chat) == 10f, "open shows input and uses native fade-in speed");
        until = Time.unscaledTime + .2f; while (Time.unscaledTime < until) yield return null;
        Check(nativeGroup.alpha == 1 && chat.receivedUI.activeSelf && chat.input.isFocused, "open finishes with full opacity and input focus");
        Check(Pixels(root) == beforeClose, "opening does not expand, shrink or move the native panel");
        for (int cycle = 0; cycle < 24; cycle++) { Show(false, false); yield return null; Show(true, true); yield return null; }
        until = Time.unscaledTime + .2f; while (Time.unscaledTime < until) yield return null;
        Check(NetChat.typing && chat.input.isFocused && MenuSystem.keyboardState == KeyboardState.NetChat, "rapid close/reopen cannot release the new chat's keyboard focus");
        Geometry("after-24-open-close-cycles");
        Show(true, false); dismissIn.SetValue(chat, 3f);
        float autoStart = Time.unscaledTime;
        until = autoStart + 2.7f; while (Time.unscaledTime < until) yield return null;
        Log("PASSIVE_STATE elapsed=" + (Time.unscaledTime - autoStart) + " timer=" + dismissIn.GetValue(chat) + " visible=" + NetChat.visible + " typing=" + NetChat.typing + " alpha=" + nativeGroup.alpha + " scale=" + Time.timeScale + " activeChats=" + FindObjectsOfType<NetChat>().Count(c => c.enabled));
        Check(NetChat.visible && !NetChat.typing && nativeGroup.alpha == 1, "passive messages remain visible for the original three-second interval");
        Call(hook, "YxPrint", (uint)0, "测试玩家", "新消息刷新原版显示计时。");
        Check((float)dismissIn.GetValue(chat) >= 2.9f && NetChat.visible && !chat.typeUI.activeSelf, "new passive message refreshes timer without opening the input");
        autoStart = Time.unscaledTime;
        until = autoStart + 3.15f; while (Time.unscaledTime < until) yield return null;
        Check(!NetChat.visible && (float)speed.GetValue(chat) == -2f && nativeGroup.alpha < 1, "three-second timeout starts the original fade-out");
        until = autoStart + 3.7f; while (Time.unscaledTime < until) yield return null;
        Check(nativeGroup.alpha == 0 && !chat.receivedUI.activeSelf, "passive fade finishes without a visible background");
        Show(true, true); until = Time.unscaledTime + .2f; while (Time.unscaledTime < until) yield return null;

        Clear(); int total = int.Parse(Arg("-probe-frames", "3600"));
        long startMemory = GC.GetTotalMemory(true);
        for (int frame = 0; frame < total; frame++)
        {
            if (frame % 15 == 0) Add("持续运行 " + frame + "：中文😀 https://example.com/test");
            if (frame % 60 == 0) Call(hook, "HandleScrollKey", KeyCode.PageUp, false);
            if (frame % 60 == 30) Call(hook, "GoToLatest");
            if (frame % 600 == 0) Log("STABILITY frame=" + frame + " retained=" + content.childCount + " errors=" + errors);
            yield return null;
        }
        yield return Frames(3); Geometry("final");
        Check(content.childCount <= 200, "continued scroll/append stays bounded");
        Check(errors == 0, "protected UI render and interaction have no engine errors");
        Log("MEMORY managed-start=" + startMemory + " managed-end=" + GC.GetTotalMemory(true));
        NetGame.isNetStarted = false; until = Time.unscaledTime + .7f; while (Time.unscaledTime < until) yield return null;
        Check(!NetChat.visible && !NetChat.typing && nativeGroup.alpha == 0 && !chat.receivedUI.activeSelf && content.childCount == 0, "leaving room closes chat and clears this room's history");
    }
}
