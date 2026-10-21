// Optional real-Unity smoke probe, loaded once as a temporary test entrypoint.
// Tests the protected DLL without modifying the game's configuration or saves.
using System;
using System.Collections;
using System.IO;
using System.Reflection;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using TMPro;

namespace Doorstop
{
    public static class Entrypoint
    {
        internal static Assembly Product;
        internal static string Output;
        private static bool started;
        public static void Start()
        {
            string game = Path.GetDirectoryName(System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName);
            Output = File.ReadAllText(Path.Combine(game, "YxModEmojiSmokePath.txt")).Trim();
            File.AppendAllText(Path.Combine(Output, "emoji-game-smoke.txt"), "ENTRY\n");
            Product = Assembly.LoadFrom(Path.Combine(Output, "EmojiGameSmokeProduct.dll"));
            RuntimeDownloadProbe.Setup(game, Output, Product);
            Product.GetType("Doorstop.Entrypoint", true).GetMethod("Start").Invoke(null, null);
            SceneManager.activeSceneChanged += OnScene;
        }
        private static void OnScene(Scene oldScene, Scene next)
        {
            if (started) return;
            started = true;
            Application.runInBackground = true;
            File.AppendAllText(Path.Combine(Output, "emoji-game-smoke.txt"), "SCENE " + next.name + "\n");
            Canvas.willRenderCanvases += OnReady;
        }
        private static void OnReady()
        {
            Type app = Assembly.Load("Assembly-CSharp").GetType("Multiplayer.App", true);
            if (app.GetProperty("state").GetValue(null, null).ToString() != "Menu") return;
            Canvas.willRenderCanvases -= OnReady;
            var go = new GameObject("EmojiGameSmoke");
            go.hideFlags = HideFlags.HideAndDontSave;
            UnityEngine.Object.DontDestroyOnLoad(go);
            go.AddComponent<EmojiGameSmoke>().Begin();
        }
    }
}

public sealed class EmojiGameSmoke : MonoBehaviour
{
    private const BindingFlags All = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private object history;
    private GUIStyle historyStyle;
    private string historyText;
    private int failures;
    private static Type ProductType(string name) { return Doorstop.Entrypoint.Product.GetType("YxModDll.Mod.Emoji." + name, true); }
    private static void Log(string text) { File.AppendAllText(Path.Combine(Doorstop.Entrypoint.Output, "emoji-game-smoke.txt"), text + Environment.NewLine); Debug.Log("[EmojiSmoke] " + text); }
    private void Check(bool ok, string label) { Log((ok ? "PASS " : "FAIL ") + label); if (!ok) failures++; }

    private int renderFrames;
    private float preparedAt;
    private bool rendering;
    public void Begin()
    { StartCoroutine(BeginReady()); }
    private IEnumerator BeginReady()
    {
        if (RuntimeDownloadProbe.Active) yield return RuntimeDownloadProbe.Verify(Check);
        try { Prepare(); } catch (Exception e) { Fail(e); }
        preparedAt = Time.unscaledTime;
        Canvas.willRenderCanvases += OnRender;
    }
    private void OnRender()
    {
        // Camera.Render also fires willRenderCanvases. A nested probe render
        // must not advance the outer scenario or report completion early.
        if (rendering) return;
        rendering = true;
        try { RenderFrame(); } finally { rendering = false; }
    }
    private void RenderFrame()
    {
        renderFrames++;
        if (renderFrames == 20 && Time.unscaledTime - preparedAt < 1.1f) { renderFrames--; return; }
        if (renderFrames == 20)
        {
            try { CheckGraphics(); } catch (Exception e) { Fail(e); }
        }
        if (renderFrames == 22) { try { StartNativeScroll(); } catch (Exception e) { Fail(e); } }
        if (renderFrames == 25) { try { CheckNativeScroll(false); } catch (Exception e) { Fail(e); } }
        if (renderFrames == 28) { try { CheckNativeScroll(true); } catch (Exception e) { Fail(e); } }
        if (renderFrames == 31) { try { FinishNativeScroll(); } catch (Exception e) { Fail(e); } }
        // The key-edit checks and one-shot TextMesh camera render can rebuild
        // Unity's dynamic font texture. Let normal Canvas updates settle before
        // checking the resulting frame.
        if (renderFrames == 35) ScreenCapture.CaptureScreenshot(Path.Combine(Doorstop.Entrypoint.Output, "emoji-game-smoke.png"));
        if (renderFrames == 40)
        {
            Canvas.willRenderCanvases -= OnRender;
            Log("DONE failures=" + failures + "; pointerBytes=" + IntPtr.Size + "; Unity=" + Application.unityVersion);
            Application.Quit();
        }
    }

    private void Fail(Exception error)
    {
        failures++;
        while (error != null) { Log(error.GetType().FullName + ": " + error.Message + "\n" + error.StackTrace); error = error.InnerException; }
    }
    private Canvas canvas;
    private Text sample;
    private InputField input;
    private object bridge;
    private Component legacyTag, overheadTag;
    private Renderer legacyRenderer;
    private Camera nameCamera;
    private RenderTexture nameTexture;
    private Text overheadText;
    private GUIStyle modLabelStyle, modButtonStyle, modInputStyle;
    private bool guiVerified;
    private int windowBodyDraws;
    private bool inputViewportVerified;
    private string modInput = "输入：中文😀 👍🏽 🇨🇳 👨‍👩‍👧‍👦";

    private void Prepare()
    {
        Log("BEGIN protected real-game probe");
        var root = new GameObject("EmojiSmokeCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        root.hideFlags = HideFlags.HideAndDontSave;
        UnityEngine.Object.DontDestroyOnLoad(root);
        canvas = root.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 32000;
        var scaler = root.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = new Vector2(1280, 720);
        var panel = new GameObject("Background", typeof(RectTransform), typeof(Image)); panel.transform.SetParent(root.transform, false);
        var rt = (RectTransform)panel.transform; rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero;
        panel.GetComponent<Image>().color = new Color(.07f, .09f, .14f, .97f);
        Text title = MakeText(root.transform, 30, 24, 1200, 44, false);
        title.fontSize = 28; title.text = "YxMod x64 — 离线 emoji / 输入 / 聊天记录验证";
        Text variants = MakeText(root.transform, 30, 68, 640, 26, true);
        variants.fontSize = 20; variants.text = "♈️♉️♊️♋️♌️♍️♎️♏️♐️♑️♒️♓️⛎️ ⌚️☔️☕️⚽️✅️⭐️🕐️🀄️👍️🏽🏄️‍♀️";
        sample = MakeText(root.transform, 30, 95, 440, 440, true);
        sample.fontSize = 24; sample.text =
            "<color=#51d9ff><b>玩家😀</b></color> 中文聊天与 emoji 混排\n" +
            "😀 😂 🥰 🥹 🫠 🫩 🫪\n" +
            "❤️ 💛 💚 💙 💜 👍🏽 👩🏿‍🚀\n" +
            "🇨🇳 🇯🇵 🇺🇸 1️⃣ #️⃣ *️⃣\n" +
            "👨‍👩‍👧‍👦 🏳️‍🌈 👩‍❤️‍💋‍👨\n" +
            "<size=36>大字😀</size> <b>粗体😀</b> <i>斜体❤️</i>\n" +
            "<color=#ff6565>彩色文字 👍🏽 图片保留原色</color>\n" +
            "换行验证：中文文字😀中文文字👍🏽中文文字👨‍👩‍👧‍👦中文文字。\n" +
            "文字变体：❤︎ 1 2 3 / 未收录：😀‍😀";
        var box = new GameObject("Input", typeof(RectTransform), typeof(Image), typeof(InputField));
        box.transform.SetParent(root.transform, false); Position((RectTransform)box.transform, 30, 570, 580, 55);
        box.GetComponent<Image>().color = new Color(.15f, .18f, .25f, 1);
        input = box.GetComponent<InputField>(); input.targetGraphic = box.GetComponent<Image>();
        Text label = MakeText(box.transform, 8, 4, 560, 46, false); label.fontSize = 24; label.alignment = TextAnchor.MiddleLeft;
        input.textComponent = label; input.text = "输入框：中文 😀 👍🏽 👨‍👩‍👧‍👦";
        ProductType("EmojiChatInput").GetMethod("Attach", All).Invoke(null, new object[] { input });
        bridge = box.GetComponent(ProductType("EmojiChatInput"));
        Check(bridge != null && input.textComponent.GetType() == ProductType("EmojiText"), "scoped InputField hooks installed");
        var bridgeType = bridge.GetType();
        bridgeType.GetField("anchor", All).SetValue(bridge, input.text.Length);
        bridgeType.GetField("focus", All).SetValue(bridge, input.text.Length);
        bridgeType.GetMethod("Insert", All).Invoke(bridge, new object[] { " 🇨🇳" });
        Check(input.text.EndsWith(" 🇨🇳"), "protected input insertion keeps Unicode");
        int end = input.text.Length;
        bridgeType.GetField("anchor", All).SetValue(bridge, end - 4);
        bridgeType.GetField("focus", All).SetValue(bridge, end);
        bridgeType.GetMethod("Insert", All).Invoke(bridge, new object[] { "👍🏽" });
        Check(input.text.EndsWith(" 👍🏽"), "protected input replaces whole emoji selection");
        if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(box);
        input.ActivateInputField();
        for (int page = 0; page < 6; page++)
        {
            var texture = (Texture2D)ProductType("EmojiAtlas").GetMethod("Get", All).Invoke(null, new object[] { page });
            Check(texture.width == 2048 && texture.height == 2048, "offline atlas page " + page);
        }
        history = Activator.CreateInstance(ProductType("EmojiHistoryView"), true);
        historyText = "聊天记录（可选择与复制原文）\n\n[12:00] 玩家😀：中文 😀 😂 ❤️\n[12:01] 测试：👍🏽 🇨🇳 1️⃣\n[12:02] 家庭：👨‍👩‍👧‍👦\n[12:03] 组合：👩🏿‍🚀 🏳️‍🌈\n\n换行：中文混排😀中文混排👍🏽中文混排👨‍👩‍👧‍👦中文混排。";
        PrepareNameTags();
        PrepareNativeUi();
    }

    private void PrepareNameTags()
    {
        Type helper = ProductType("EmojiNameTags");
        helper.GetMethod("Install", All).Invoke(null, null);
        const string name = "玩家😀_👍🏽_🇨🇳_👨‍👩‍👧‍👦";
        string truncated = (string)helper.GetMethod("Truncate", All).Invoke(null, new object[] { "<b>" + new string('中', 15) + "👨‍👩‍👧‍👦尾</b>", 16, "...", true });
        Check(truncated == "<b>" + new string('中', 15) + "👨‍👩‍👧‍👦...</b>", "name limit counts complete emoji and closes rich tags");
        string unchanged = (string)helper.GetMethod("Truncate", All).Invoke(null, new object[] { name, 16, "...", true });
        Check(unchanged == name, "name below 16 text elements is not cut by UTF-16 length");

        var world = new GameObject("EmojiLegacyNameFixture");
        world.hideFlags = HideFlags.HideAndDontSave; UnityEngine.Object.DontDestroyOnLoad(world);
        world.transform.position = new Vector3(10000, 10000, 10000); world.layer = 31;
        legacyTag = world.AddComponent(Assembly.Load("Assembly-CSharp").GetType("NameTag", true));
        ((Behaviour)legacyTag).enabled = false;
        var mesh = world.AddComponent<TextMesh>();
        mesh.font = Resources.GetBuiltinResource<Font>("Arial.ttf"); mesh.fontSize = 32; mesh.characterSize = .1f;
        mesh.anchor = TextAnchor.MiddleCenter; mesh.alignment = TextAlignment.Center; mesh.richText = true;
        legacyRenderer = mesh.GetComponent<Renderer>(); legacyRenderer.sharedMaterial = mesh.font.material;
        legacyTag.GetType().GetField("textMesh").SetValue(legacyTag, mesh);
        legacyTag.GetType().GetField("textShader").SetValue(legacyTag, mesh.font.material.shader);
        helper.GetMethod("SetLegacyName", All).Invoke(null, new object[] { legacyTag, "<color=#51d9ff>" + name + "</color>" });
        Check(mesh.text.Contains("<quad material="), "3D name uses native inline emoji quads");
        Check(legacyRenderer.sharedMaterials.Length > 1, "3D name has separate color atlas materials");
        Check((int)legacyTag.GetType().GetMethod("CalculateStringWidth", All).Invoke(legacyTag, null) > 0, "legacy background width hook uses mixed text width");
        var cameraGo = new GameObject("EmojiNameCamera", typeof(Camera));
        cameraGo.hideFlags = HideFlags.HideAndDontSave; UnityEngine.Object.DontDestroyOnLoad(cameraGo);
        nameCamera = cameraGo.GetComponent<Camera>(); nameCamera.enabled = false; nameCamera.orthographic = true;
        nameCamera.cullingMask = 1 << 31; nameCamera.clearFlags = CameraClearFlags.SolidColor; nameCamera.backgroundColor = new Color(.08f, .1f, .16f, 1);
        nameTexture = new RenderTexture(580, 64, 16); nameTexture.Create(); nameCamera.targetTexture = nameTexture;
        var preview = new GameObject("LegacyNamePreview", typeof(RectTransform), typeof(RawImage));
        preview.transform.SetParent(canvas.transform, false); Position((RectTransform)preview.transform, 30, 438, 580, 64);
        preview.GetComponent<RawImage>().texture = nameTexture;
        var title = MakeText(canvas.transform, 30, 412, 580, 24, false); title.fontSize = 16; title.text = "头顶名字：3D TextMesh / UI Text";

        var ui = new GameObject("EmojiOverheadFixture", typeof(RectTransform));
        ui.SetActive(false); ui.transform.SetParent(canvas.transform, false); Position((RectTransform)ui.transform, 30, 510, 580, 42);
        overheadTag = ui.AddComponent(Assembly.Load("Assembly-CSharp").GetType("OverheadNameTag", true));
        ((Behaviour)overheadTag).enabled = false;
        var bg = new GameObject("NameBackground", typeof(RectTransform), typeof(Image));
        bg.transform.SetParent(ui.transform, false); Position((RectTransform)bg.transform, 0, 0, 580, 42);
        bg.GetComponent<Image>().color = new Color(.15f, .18f, .25f, 1);
        Text old = MakeText(bg.transform, 8, 0, 560, 42, false); old.alignment = TextAnchor.MiddleLeft; old.text = name;
        overheadTag.GetType().GetField("textMesh").SetValue(overheadTag, old);
        overheadTag.GetType().GetField("Child").SetValue(overheadTag, bg);
        overheadTag.GetType().GetMethod("AdjustTagWidth", All).Invoke(overheadTag, null);
        overheadText = (Text)overheadTag.GetType().GetField("textMesh").GetValue(overheadTag);
        Check(overheadText.GetType() == ProductType("EmojiText") && overheadText.text == name, "UI overhead name upgrades and preserves full emoji");
        Check(!old.enabled && bg.GetComponent<RectTransform>().rect.width > 100, "UI name background fits mixed text and old text is hidden");
        ui.SetActive(true);
    }

    private Text nativeLabel, nativeBestFit, nativeClipped;
    private TextMeshProUGUI tmpLabel;
    private TMP_InputField tmpInput;
    private TMP_FontAsset nativeTmpFont;
    private TMP_SpriteAsset originalSprites;
    private Component escInfo;
    private TextMesh nativeWorld;
    private TextMeshPro tmpWorld;
    private InputField nativeInput;
    private string tmpOriginal;
    private float tmpInitialX;
    private void PrepareNativeUi()
    {
        nativeLabel = MakeText(canvas.transform, 700, 10, 530, 35, false);
        nativeLabel.fontSize = 23; nativeLabel.text = "Esc 信息栏：房间😀 · 玩家👍🏽 🇨🇳";
        nativeLabel.gameObject.AddComponent<Outline>().effectColor = Color.black;
        var esc = new GameObject("NativeEscInformationBox"); esc.SetActive(false);
        escInfo = esc.AddComponent(Assembly.Load("Assembly-CSharp").GetType("LevelInformationBox", true));
        escInfo.GetType().GetField("LobbyNameText").SetValue(escInfo, nativeLabel);
        nativeBestFit = MakeText(canvas.transform, 700, 48, 160, 38, false);
        nativeBestFit.resizeTextForBestFit = true; nativeBestFit.resizeTextMinSize = 8; nativeBestFit.resizeTextMaxSize = 32;
        nativeBestFit.verticalOverflow = VerticalWrapMode.Truncate; nativeBestFit.text = "自动字号😀😀😀";
        nativeClipped = MakeText(canvas.transform, 0, 0, 200, 25, false);
        nativeClipped.fontSize = 20; nativeClipped.verticalOverflow = VerticalWrapMode.Truncate;
        nativeClipped.lineSpacing = 1.6f; nativeClipped.text = "😀\n👍🏽";
        nativeClipped.canvasRenderer.SetAlpha(.4f);
        nativeClipped.rectTransform.anchoredPosition = new Vector2(-2000, -2000);
        foreach (var text in Resources.FindObjectsOfTypeAll<TextMeshProUGUI>())
            if (text.font != null) { nativeTmpFont = text.font; originalSprites = text.spriteAsset; break; }
        if (nativeTmpFont == null) throw new Exception("No native TMP font loaded");
        var go = new GameObject("NativeTMP", typeof(RectTransform)); go.transform.SetParent(canvas.transform, false);
        Position((RectTransform)go.transform, 875, 48, 350, 38);
        tmpLabel = go.AddComponent<TextMeshProUGUI>(); tmpLabel.font = nativeTmpFont; tmpLabel.spriteAsset = originalSprites;
        tmpLabel.fontSize = 23; tmpLabel.color = Color.white;
        tmpLabel.text = "TMP <color=red>A😀👍🏽🇨🇳1️⃣👨‍👩‍👧‍👦Z</color>";
        var box = new GameObject("NativeTMPInput", typeof(RectTransform), typeof(Image));
        box.transform.SetParent(canvas.transform, false); Position((RectTransform)box.transform, 625, 355, 600, 45);
        box.GetComponent<Image>().color = new Color(.15f, .18f, .25f);
        var viewport = new GameObject("Viewport", typeof(RectTransform), typeof(RectMask2D)); viewport.transform.SetParent(box.transform, false);
        Position((RectTransform)viewport.transform, 6, 2, 588, 40);
        var content = new GameObject("Text", typeof(RectTransform)); content.transform.SetParent(viewport.transform, false);
        Position((RectTransform)content.transform, 0, 0, 588, 40);
        var textLabel = content.AddComponent<TextMeshProUGUI>(); textLabel.font = nativeTmpFont; textLabel.fontSize = 24;
        textLabel.enableWordWrapping = false;
        box.SetActive(false);
        tmpInput = box.AddComponent<TMP_InputField>(); tmpInput.textViewport = (RectTransform)viewport.transform; tmpInput.textComponent = textLabel;
        tmpInput.targetGraphic = box.GetComponent<Image>();
        tmpInput.text = "TMP 输入：A😀👍🏽🇨🇳1️⃣👨‍👩‍👧‍👦Z";
        tmpOriginal = tmpInput.text; tmpInitialX = textLabel.rectTransform.anchoredPosition.x;
        box.SetActive(true);
        var world = new GameObject("NativeWorldText", typeof(TextMesh)); world.transform.position = new Vector3(10000, 10000, 0);
        nativeWorld = world.GetComponent<TextMesh>(); nativeWorld.font = Resources.GetBuiltinResource<Font>("Arial.ttf"); nativeWorld.fontSize = 24;
        world.GetComponent<Renderer>().sharedMaterial = nativeWorld.font.material;
        nativeWorld.text = "地图文字😀👍🏽🇨🇳👨‍👩‍👧‍👦";
        var tmp3d = new GameObject("NativeTMPWorld"); tmp3d.transform.position = new Vector3(11000, 11000, 0);
        tmpWorld = tmp3d.AddComponent<TextMeshPro>(); tmpWorld.font = nativeTmpFont; tmpWorld.text = "A😀👍🏽🇨🇳👨‍👩‍👧‍👦Z";
        var nativeBox = new GameObject("NativeMultilineInput", typeof(RectTransform), typeof(Image)); nativeBox.transform.SetParent(canvas.transform, false);
        Position((RectTransform)nativeBox.transform, 0, 0, 180, 70);
        Text nativeText = MakeText(nativeBox.transform, 0, 0, 180, 70, false);
        nativeInput = nativeBox.AddComponent<InputField>(); nativeInput.textComponent = nativeText;
        nativeInput.lineType = InputField.LineType.MultiLineNewline; nativeInput.text = "😀第一行\n👍🏽第二行\n🇨🇳第三行";
        ProductType("EmojiChatInput").GetMethod("AttachNative", All).Invoke(null, new object[] { nativeInput });
        nativeBox.SetActive(false); // edit/layout checks below, without obscuring the overview
    }
    private void TmpSelection(int a, int f)
    {
        typeof(TMP_InputField).GetField("m_StringPosition", All).SetValue(tmpInput, a);
        typeof(TMP_InputField).GetField("m_StringSelectPosition", All).SetValue(tmpInput, f);
    }
    private void TmpCall(string name, params object[] args) { typeof(TMP_InputField).GetMethod(name, All, null, Array.ConvertAll(args, a => a.GetType()), null).Invoke(tmpInput, args); }
    private void CheckNativeUi()
    {
        Check(nativeLabel.GetType() == typeof(Text) && nativeLabel.text.Contains("👍🏽"), "native UI Text keeps original component reference and raw Unicode");
        Check(ReferenceEquals(escInfo.GetType().GetField("LobbyNameText").GetValue(escInfo), nativeLabel), "actual Esc LevelInformationBox retains its original Text field reference");
        var adapter = nativeLabel.GetComponent(ProductType("EmojiNativeLabel"));
        Check(adapter != null && nativeLabel.GetComponent<Outline>() != null && nativeLabel.GetComponentsInChildren<Graphic>().Length > 2, "native Esc-style label uses atlas children and retains Outline");
        var fit = nativeBestFit.GetComponent(ProductType("EmojiNativeLabel"));
        var display = fit == null ? null : (Text)fit.GetType().GetField("Display", All).GetValue(fit);
        Check(display != null && display.fontSize >= 8 && display.fontSize < 32, "native UI label retains best-fit font sizing");
        Vector2 labelSize = nativeLabel.rectTransform.sizeDelta; nativeLabel.rectTransform.sizeDelta = new Vector2(45, 250);
        Check(nativeLabel.preferredWidth > 200, "native layout groups receive unconstrained preferred text width");
        nativeLabel.rectTransform.sizeDelta = labelSize;
        var clipAdapter = nativeClipped.GetComponent(ProductType("EmojiNativeLabel"));
        var clipDisplay = (Text)clipAdapter.GetType().GetField("Display", All).GetValue(clipAdapter);
        Check(clipDisplay.lineSpacing == 1.6f && Mathf.Abs((float)clipDisplay.GetType().GetField("SpriteAlpha", All).GetValue(clipDisplay) - .4f) < .01f,
            "native label preserves line spacing and CanvasRenderer fade alpha");
        using (var vh = new VertexHelper())
        {
            clipDisplay.GetType().GetMethod("Populate", All).Invoke(clipDisplay, new object[] { vh, true });
            var batches = (IDictionary)clipDisplay.GetType().GetField("pendingBatches", All).GetValue(clipDisplay);
            int sprites = 0; foreach (ICollection batch in batches.Values) sprites += batch.Count;
            Check(sprites == 1, "native vertical truncation keeps first line and clips overflowing emoji lines");
        }
        Check(nativeWorld.text.Contains("<quad material=") && nativeWorld.GetComponent<Renderer>().sharedMaterials.Length > 1, "ordinary map TextMesh receives color atlas quads");
        tmpWorld.ForceMeshUpdate();
        int worldSprites = 0;
        for (int i = 0; i < tmpWorld.textInfo.characterCount; i++) if (tmpWorld.textInfo.characterInfo[i].elementType == TMP_TextElementType.Sprite) worldSprites++;
        Check(worldSprites == 4 && tmpWorld.text.Contains("👨‍👩‍👧‍👦"), "native 3D TextMeshPro renders full emoji while preserving raw text");
        tmpLabel.ForceMeshUpdate();
        int count = 0; bool untinted = true;
        foreach (var ch in tmpLabel.textInfo.characterInfo)
        {
            if (!ch.isVisible || ch.elementType != TMP_TextElementType.Sprite || ch.spriteAsset == null || !ch.spriteAsset.name.StartsWith("YxEmojiTMP-")) continue;
            count++;
            Color32 c = tmpLabel.textInfo.meshInfo[ch.materialReferenceIndex].colors32[ch.vertexIndex];
            untinted &= c.r == 255 && c.g == 255 && c.b == 255;
        }
        Check(count == 5, "native TMP maps five complete emoji clusters to five sprites");
        Check(untinted, "native TMP emoji keep full colors inside a red text tag");
        Check(tmpLabel.text.Contains("👨‍👩‍👧‍👦") && tmpLabel.font == nativeTmpFont, "TMP public text and native font stay unchanged");
        string variantSymbols = "♈️♉️♊️♋️♌️♍️♎️♏️♐️♑️♒️♓️⛎️⌚️☔️☕️⚽️✅️⭐️🕐️🀄️👍️🏽🏄️‍♀️";
        tmpLabel.text = variantSymbols; tmpLabel.overflowMode = TextOverflowModes.Overflow; tmpLabel.ForceMeshUpdate();
        int variantSprites = 0;
        for (int i = 0; i < tmpLabel.textInfo.characterCount; i++)
            if (tmpLabel.textInfo.characterInfo[i].elementType == TMP_TextElementType.Sprite) variantSprites++;
        Check(variantSprites == 23 && tmpLabel.text == variantSymbols, "13 zodiac and 10 presentation variants render as complete TMP emoji without changing Unicode");
        // The existing real UI label drives the same layout parser; inspect its
        // units after text assignment rather than supplying a fake font metric.
        string oldSample = sample.text; sample.text = variantSymbols;
        object variantMixed = sample.GetType().GetProperty("Layout", All).GetValue(sample, null);
        int mixedImages = 0;
        foreach (object unit in (IEnumerable)variantMixed.GetType().GetField("Units", All).GetValue(variantMixed))
            if (unit.GetType().GetField("Image", All).GetValue(unit) != null) mixedImages++;
        Check(mixedImages == 23 && sample.text == variantSymbols, "chat and UI layout recognize all zodiac/presentation variants and preserve source text");
        sample.text = oldSample;
        var allEmoji = new System.Text.StringBuilder(); var seenImages = new System.Collections.Generic.HashSet<string>();
        using (var reader = new StreamReader(Doorstop.Entrypoint.Product.GetManifestResourceStream("YxModDll.EmojiAssets.sequences.tsv")))
        {
            string line;
            while ((line = reader.ReadLine()) != null)
            {
                string[] fields = line.Split('\t'); string id = fields[1] + "/" + fields[2] + "/" + fields[3];
                if (!seenImages.Add(id)) continue;
                foreach (string code in fields[0].Split('-')) allEmoji.Append(char.ConvertFromUtf32(Convert.ToInt32(code, 16)));
                allEmoji.Append('\n');
            }
        }
        tmpLabel.overflowMode = TextOverflowModes.Overflow; tmpLabel.text = allEmoji.ToString(); tmpLabel.ForceMeshUpdate();
        int allSprites = 0; bool noControls = true;
        for (int i = 0; i < tmpLabel.textInfo.characterCount; i++)
        {
            var ch = tmpLabel.textInfo.characterInfo[i];
            if (ch.elementType != TMP_TextElementType.Sprite) continue;
            allSprites++; noControls &= ch.character >= '\uE000';
        }
        Check(allSprites == 3953, "all 3953 offline images resolve through real native TMP sprite materials");
        Check(noControls, "internal TMP emoji identifiers cannot become newline or control caret metadata");
        tmpLabel.text = "A" + char.ConvertFromUtf32(0xF0001) + "😀Z"; tmpLabel.ForceMeshUpdate();
        int collisionSprites = 0;
        for (int i = 0; i < tmpLabel.textInfo.characterCount; i++) if (tmpLabel.textInfo.characterInfo[i].elementType == TMP_TextElementType.Sprite) collisionSprites++;
        Check(collisionSprites == 1, "literal private-use Unicode is not mistaken for an internal emoji identifier");
        var basis = originalSprites != null ? originalSprites : TMP_Settings.defaultSpriteAsset;
        if (basis != null && basis.spriteInfoList.Count > 0)
        {
            tmpLabel.text = "<sprite=0>😀"; tmpLabel.ForceMeshUpdate();
            Check(tmpLabel.textInfo.characterCount == 2 && tmpLabel.textInfo.characterInfo[0].elementType == TMP_TextElementType.Sprite && tmpLabel.textInfo.characterInfo[1].elementType == TMP_TextElementType.Sprite,
                "native TMP existing sprite tags remain available beside Unicode emoji");
        }
        string original = tmpInput.text;
        tmpInput.text = "A😀👍🏽🇨🇳1️⃣👨‍👩‍👧‍👦Z"; tmpInput.textComponent.ForceMeshUpdate();
        int[] expected = { 0, 1, 3, 7, 11, 14, 25, 26 };
        bool mapping = tmpInput.textComponent.textInfo.characterCount == expected.Length;
        for (int i = 0; mapping && i < expected.Length; i++) mapping &= tmpInput.textComponent.textInfo.characterInfo[i].index == expected[i];
        Check(mapping, "native TMP visible glyph indices map back to original UTF-16 positions");
        TmpSelection(25, 25); TmpCall("MoveLeft", false, false);
        Check(tmpInput.selectionStringFocusPosition == 14, "native TMP Left skips whole family emoji");
        TmpCall("MoveRight", false, false); Check(tmpInput.selectionStringFocusPosition == 25, "native TMP Right skips whole family emoji");
        TmpCall("Backspace"); Check(tmpInput.text == "A😀👍🏽🇨🇳1️⃣Z", "native TMP Backspace deletes whole ZWJ cluster");
        TmpSelection(3, 3); TmpCall("ForwardSpace"); Check(tmpInput.text == "A😀🇨🇳1️⃣Z", "native TMP Delete deletes whole skin-tone emoji");
        TmpSelection(3, 7); TmpCall("Append", "👨‍👩‍👧‍👦"); Check(tmpInput.text == "A😀👨‍👩‍👧‍👦1️⃣Z", "native TMP selection replacement inserts original Unicode");
        tmpInput.text = ""; TmpSelection(0, 0); TmpCall("KeyPressed", new Event { type = EventType.KeyDown, character = '\ud83d' });
        Check(tmpInput.text == "", "native TMP key path buffers high surrogate");
        TmpCall("KeyPressed", new Event { type = EventType.KeyDown, character = '\ude00' }); Check(tmpInput.text == "😀", "native TMP accepts emoji absent from original font");
        tmpInput.text = "中"; tmpInput.characterLimit = 2; TmpSelection(1, 1); TmpCall("Append", "😀");
        Check(tmpInput.text == "中", "native TMP length limit does not split a surrogate pair");
        tmpInput.characterLimit = 3; TmpCall("Append", "😀"); Check(tmpInput.text == "中😀", "native TMP complete scalar fits character limit");
        tmpInput.characterLimit = 2; tmpInput.text = "A😀"; Check(tmpInput.text == "A", "native TMP programmatic text limit is Unicode-safe");
        tmpInput.characterLimit = 0; tmpInput.text = original;
        tmpInput.characterValidation = TMP_InputField.CharacterValidation.Integer; tmpInput.text = "42"; TmpSelection(2, 2); TmpCall("Append", "😀");
        Check(tmpInput.text == "42", "numeric TMP fields retain native validation");
        tmpInput.characterValidation = TMP_InputField.CharacterValidation.None; tmpInput.text = original;
        tmpInput.textComponent.ForceMeshUpdate();
        tmpInput.text = new string('A', 100) + "😀👍🏽🇨🇳"; tmpInput.textComponent.ForceMeshUpdate();
        TmpSelection(tmpInput.text.Length, tmpInput.text.Length);
        TmpCall("MoveLeft", false, false);
        Check(tmpInput.selectionStringFocusPosition == tmpInput.text.Length - 4, "long native TMP input keeps raw caret indices at the end");
        tmpInput.text = original;
        var nativeBridge = nativeInput.GetComponent(ProductType("EmojiChatInput"));
        var nativeDisplay = (Text)nativeBridge.GetType().GetField("Display", All).GetValue(nativeBridge);
        Check(nativeDisplay.horizontalOverflow == HorizontalWrapMode.Wrap, "ordinary multiline InputField keeps wrapping");
        int nativeEnd = nativeInput.text.Length;
        nativeBridge.GetType().GetField("anchor", All).SetValue(nativeBridge, nativeEnd); nativeBridge.GetType().GetField("focus", All).SetValue(nativeBridge, nativeEnd);
        nativeBridge.GetType().GetMethod("ProcessKey", All).Invoke(nativeBridge, new object[] { new Event { keyCode = KeyCode.Return, type = EventType.KeyDown } });
        Check(nativeInput.text.EndsWith("\n"), "ordinary multiline InputField Return inserts a real newline");
        nativeInput.characterLimit = 2; nativeInput.text = "A😀"; Check(nativeInput.text == "A", "ordinary InputField text assignment respects whole-cluster length limit");
        // Reusing the native parse array for a new value must rebuild mappings.
        tmpLabel.text = "A😀Z"; tmpLabel.ForceMeshUpdate(); tmpLabel.text = "B👍🏽Y"; tmpLabel.ForceMeshUpdate();
        Check(tmpLabel.textInfo.characterInfo[2].index == 5 && tmpLabel.textInfo.characterInfo[1].elementType == TMP_TextElementType.Sprite, "TMP buffer reuse refreshes emoji and raw index mapping");
        tmpLabel.text = "TMP 😀 👍🏽 🇨🇳 👨‍👩‍👧‍👦";
    }
    private void StartNativeScroll()
    {
        if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(tmpInput.gameObject);
        tmpInput.ActivateInputField();
        tmpInput.text = new string('A', 100) + "😀👍🏽🇨🇳";
        tmpInput.textComponent.ForceMeshUpdate();
    }
    private void CheckNativeScroll(bool home)
    {
        if (!home)
        {
            TmpCall("ActivateInputFieldInternal");
            TmpSelection(tmpInput.text.Length, tmpInput.text.Length); TmpCall("MoveLeft", false, false); TmpCall("MoveRight", false, false);
            // Native caret geometry handles scrolling during the next Canvas update.
            TmpCall("UpdateLabel"); tmpInput.textComponent.ForceMeshUpdate();
            TmpCall("SetCaretVisible"); TmpCall("UpdateGeometry");
            Log("TMP viewport: focused=" + tmpInput.isFocused + "; x=" + tmpInput.textComponent.rectTransform.anchoredPosition.x + "; start=" + tmpInitialX + "; line=" + tmpInput.lineType + "; raw=" + tmpInput.selectionStringFocusPosition + "; visible=" + tmpInput.caretPosition);
            Check(tmpInput.isFocused && tmpInput.textComponent.rectTransform.anchoredPosition.x < tmpInitialX - 1, "focused native TMP input scrolls a long emoji line inside its viewport");
        }
        else
        {
            TmpCall("ActivateInputFieldInternal");
            tmpInput.text = "😀"; TmpSelection(0, 0); TmpCall("KeyPressed", new Event { type = EventType.KeyDown, keyCode = KeyCode.Home });
            TmpCall("UpdateLabel"); tmpInput.textComponent.ForceMeshUpdate();
            TmpCall("SetCaretVisible"); TmpCall("UpdateGeometry");
            Check(tmpInput.selectionStringFocusPosition == 0, "native TMP Home restores raw caret to the start");
        }
    }
    private void FinishNativeScroll()
    {
        Check(Mathf.Abs(tmpInput.textComponent.rectTransform.anchoredPosition.x - tmpInitialX) < 1, "native TMP short emoji replacement restores the entire viewport");
        tmpInput.DeactivateInputField(); tmpInput.text = tmpOriginal;
        if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(input.gameObject);
        input.ActivateInputField();
    }

    private static Text MakeText(Transform parent, float x, float y, float width, float height, bool emoji)
    {
        var go = new GameObject("Text", typeof(RectTransform)); go.transform.SetParent(parent, false);
        Position((RectTransform)go.transform, x, y, width, height);
        var text = emoji ? (Text)go.AddComponent(ProductType("EmojiText")) : go.AddComponent<Text>();
        text.font = Resources.GetBuiltinResource<Font>("Arial.ttf"); text.fontSize = 22; text.color = Color.white;
        text.supportRichText = true; text.alignment = TextAnchor.UpperLeft;
        text.horizontalOverflow = HorizontalWrapMode.Wrap; text.verticalOverflow = VerticalWrapMode.Overflow;
        return text;
    }
    private static void Position(RectTransform rt, float x, float y, float width, float height)
    { rt.anchorMin = rt.anchorMax = new Vector2(0, 1); rt.pivot = new Vector2(0, 1); rt.anchoredPosition = new Vector2(x, -y); rt.sizeDelta = new Vector2(width, height); }

    private void CheckGraphics()
    {
        Font nativeFont = Resources.GetBuiltinResource<Font>("Arial.ttf");
        Check(sample.font != nativeFont && sample.font.material.mainTexture != nativeFont.material.mainTexture, "mixed text uses a font atlas isolated from native TextMesh and GUI");
        Check(sample.font.fontNames[0] == nativeFont.fontNames[0], "isolated font preserves original font family");
        Check((Font)history.GetType().GetField("font", All).GetValue(history) == sample.font, "history and chat share the isolated font cache");
        var graphics = sample.GetComponentsInChildren<Graphic>();
        int pages = 0;
        foreach (var graphic in graphics)
            if (graphic.GetType().Name == "EmojiPageGraphic")
            { pages++; Check(graphic.canvasRenderer.materialCount > 0, "atlas batch has a canvas material"); }
        Check(pages >= 2, "mixed emoji rendered into multiple atlas batches");
        object layout = ProductType("EmojiText").GetProperty("Layout", All).GetValue(sample, null);
        Check((float)layout.GetType().GetField("Height", All).GetValue(layout) > 200, "rich text and emoji have multiline layout");
        Check(input.text.Contains("👨‍👩‍👧‍👦") && input.text.Contains("👍🏽"), "input raw text preserved after native updates");
        TestKeys();
        CheckNameTags();
        Check(guiVerified, "Mod IMGUI labels, buttons, grid, GUILayout and text field rendered in scoped hooks");
        CheckNativeUi();
    }


    private void CheckNameTags()
    {
        Bounds bounds = legacyRenderer.bounds;
        nameCamera.transform.position = bounds.center - Vector3.forward * 10;
        nameCamera.orthographicSize = Math.Max(bounds.size.y * .65f, bounds.size.x / (nameTexture.width / (float)nameTexture.height) * .6f);
        nameCamera.Render();
        RenderTexture previous = RenderTexture.active; RenderTexture.active = nameTexture;
        var read = new Texture2D(nameTexture.width, nameTexture.height, TextureFormat.RGBA32, false);
        read.ReadPixels(new Rect(0, 0, read.width, read.height), 0, 0); read.Apply();
        int warm = 0;
        foreach (Color32 c in read.GetPixels32()) if (c.r > 170 && c.g > 70 && c.b < 130) warm++;
        RenderTexture.active = previous; UnityEngine.Object.Destroy(read);
        Check(warm > 10, "3D name quads produce real colored emoji pixels");
        Check(overheadText.GetComponentsInChildren<Graphic>().Length > 1, "UI overhead name has active atlas batches");
        CheckNameTagDepth();
        CheckCarriedCollision();
        Type gui = ProductType("EmojiModGui");
        Type editor = gui.GetNestedType("EditState", All);
        object state = Activator.CreateInstance(editor, true);
        editor.GetField("Text", All).SetValue(state, "中👨‍👩‍👧‍👦文");
        editor.GetField("Anchor", All).SetValue(state, 12); editor.GetField("Focus", All).SetValue(state, 12);
        var key = new Event { type = EventType.KeyDown, keyCode = KeyCode.Backspace };
        gui.GetMethod("Edit", All).Invoke(null, new object[] { state, key, false, 0 });
        Check((string)editor.GetField("Text", All).GetValue(state) == "中文", "Mod text fields delete whole ZWJ emoji");
    }

    private void CheckNameTagDepth()
    {
        Type tagType = Assembly.Load("Assembly-CSharp").GetType("NameTag", true);
        Component prefab = null;
        foreach (var obj in Resources.FindObjectsOfTypeAll(tagType))
        {
            var tag = (Component)obj;
            if (tagType.GetField("textBG").GetValue(tag) != null && tagType.GetField("textMesh").GetValue(tag) != null) { prefab = tag; break; }
        }
        if (prefab == null) throw new Exception("Original NameTag prefab was not loaded");
        var root = UnityEngine.Object.Instantiate(prefab.gameObject); root.name = "NameTagDepthFixture";
        root.transform.position = Vector3.zero; root.transform.rotation = Quaternion.identity; root.transform.localScale = Vector3.one;
        foreach (Transform child in root.GetComponentsInChildren<Transform>(true)) child.gameObject.layer = 30;
        Component fixture = root.GetComponent(tagType); ((Behaviour)fixture).enabled = false;
        var text = (TextMesh)tagType.GetField("textMesh").GetValue(fixture);
        var bg = (GameObject)tagType.GetField("textBG").GetValue(fixture);
        var bgRenderer = bg.GetComponent<Renderer>(); var textRenderer = text.GetComponent<Renderer>();
        Vector3 originalBackgroundPosition = bg.transform.localPosition;
        Material original = null;
        foreach (var material in Resources.FindObjectsOfTypeAll<Material>())
            if (material.name == "NameTagBG" && material.shader.name == "Unlit/Color NonZ") { original = material; break; }
        if (original == null) throw new Exception("Original NameTagBG material was not loaded");
        // A live scene instance may already have received the Start patch.
        // Compare against the immutable original material asset explicitly.
        bgRenderer.sharedMaterial = original;
        Shader originalShader = original.shader;
        var fontMaterial = new Material(textRenderer.sharedMaterial); fontMaterial.shader = (Shader)tagType.GetField("textShader").GetValue(fixture);
        textRenderer.sharedMaterial = fontMaterial;
        var cameraGo = new GameObject("NameTagDepthCamera", typeof(Camera)); var camera = cameraGo.GetComponent<Camera>(); camera.enabled = false;
        camera.cullingMask = 1 << 30; camera.nearClipPlane = .3f; camera.farClipPlane = 3000;
        camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = original.color; camera.fieldOfView = 60;
        bool oldFog = RenderSettings.fog; RenderSettings.fog = false;
        RenderTexture target = null;
        var mesh = new Mesh();
        Type fix = Doorstop.Entrypoint.Product.GetType("YxModDll.Mod.NameTagDepth", true);
        MethodInfo apply = fix.GetMethod("Apply", All);
        bool complete = true, backgroundColors = true, normalOcclusion = true, emojiOcclusion = true;
        int poses = 0, originalIncomplete = 0;
        try
        {
            foreach (string name in new[] { "Captain 0123", "中文玩家名字", "玩家😀👍🏽🇨🇳👨‍👩‍👧‍👦" })
            {
                ProductType("EmojiNameTags").GetMethod("SetLegacyName", All).Invoke(null, new object[] { fixture, name });
                int width = (int)tagType.GetMethod("CalculateStringWidth", All).Invoke(fixture, null);
                tagType.GetMethod("BuildMesh", All).Invoke(fixture, new object[] { width, text.font.lineHeight });
                mesh.vertices = (Vector3[])tagType.GetField("vertices", All).GetValue(fixture);
                mesh.triangles = new[] { 0, 1, 2, 2, 1, 3 }; mesh.RecalculateBounds();
                bg.GetComponent<MeshFilter>().sharedMesh = mesh;
                textRenderer.enabled = true; root.SetActive(true);
                root.transform.rotation = Quaternion.identity; root.transform.localScale = Vector3.one;
                Bounds bounds = bgRenderer.bounds; bounds.Encapsulate(textRenderer.bounds);
                float fit = Math.Max(bounds.size.y * .65f, bounds.size.x / 4f * .65f);
                // Center the original mesh without modifying either local plane.
                Vector3 center = root.transform.InverseTransformPoint(bounds.center);
                foreach (int depth in new[] { 16, 24 })
                {
                    if (target != null) { target.Release(); UnityEngine.Object.Destroy(target); }
                    target = new RenderTexture(512, 128, depth); target.Create(); camera.targetTexture = target;
                    foreach (float distance in new[] { 3f, 100f, 1000f }) foreach (float angle in new[] { -15f, 0f, 15f })
                    {
                        camera.transform.rotation = Quaternion.Euler(angle * .5f, angle, 0);
                        root.transform.rotation = camera.transform.rotation;
                        root.transform.localScale = Vector3.one * (distance * Mathf.Tan(30 * Mathf.Deg2Rad) / fit);
                        Vector3 worldCenter = root.transform.TransformPoint(center);
                        camera.transform.position = worldCenter - camera.transform.forward * distance;
                        fontMaterial.mainTexture = text.font.material.mainTexture;
                        bgRenderer.enabled = false; Color32[] reference = NamePixels(camera, target);
                        bg.transform.localPosition = originalBackgroundPosition;
                        bgRenderer.enabled = true; bgRenderer.sharedMaterial = original;
                        Color32[] before = NamePixels(camera, target);
                        apply.Invoke(null, new object[] { fixture });
                        Color32[] after = NamePixels(camera, target);
                        Color32 clear = camera.backgroundColor;
                        int ink = 0, lostBefore = 0, lostAfter = 0;
                        for (int i = 0; i < reference.Length; i++)
                        {
                            if (PixelDifference(reference[i], clear) < 90) continue;
                            ink++;
                            if (PixelDifference(reference[i], before[i]) > 90) lostBefore++;
                            if (PixelDifference(reference[i], after[i]) > 90) lostAfter++;
                        }
                        if (lostBefore > Math.Max(1, ink / 100)) originalIncomplete++;
                        complete &= ink > 10 && lostAfter <= Math.Max(1, ink / 100);
                        if (ink <= 10 || lostAfter > Math.Max(1, ink / 100)) Log("DEPTH mismatch name=" + name + "; depth=" + depth + "; distance=" + distance + "; angle=" + angle + "; ink=" + ink + "; oldLost=" + lostBefore + "; newLost=" + lostAfter);
                        poses++;
                    }
                }
                Material replacement = bgRenderer.sharedMaterial;
                backgroundColors &= replacement == original && replacement.renderQueue < fontMaterial.renderQueue && bg.transform.localPosition.z > originalBackgroundPosition.z;
                Vector3 appliedPosition = bg.transform.localPosition;
                apply.Invoke(null, new object[] { fixture });
                Check(bgRenderer.sharedMaterial == replacement && bg.transform.localPosition == appliedPosition, "name background separation is idempotent: " + name);
                CheckNameAgainstLateSky(camera, target, bgRenderer, textRenderer, original, apply, fixture, name);
                // An opaque object in front must hide both text and emoji.
                var cover = GameObject.CreatePrimitive(PrimitiveType.Quad); cover.layer = 30;
                var coverMat = new Material(original); coverMat.color = Color.red; coverMat.renderQueue = 2000;
                cover.GetComponent<Renderer>().sharedMaterial = coverMat;
                cover.transform.rotation = camera.transform.rotation;
                cover.transform.position = camera.transform.position + camera.transform.forward * 100;
                cover.transform.localScale = Vector3.one * 1000;
                var occluded = NamePixels(camera, target); bool hidden = true;
                foreach (var pixel in occluded) if (pixel.r < 220 || pixel.g > 35 || pixel.b > 35) { hidden = false; break; }
                if (name.Contains("😀")) emojiOcclusion &= hidden; else normalOcclusion &= hidden;
                UnityEngine.Object.Destroy(cover); cover.SetActive(false); UnityEngine.Object.Destroy(coverMat);
            }
            Log("DEPTH poses=" + poses + "; originalIncomplete=" + originalIncomplete);
            Check(poses == 54 && complete, "54 native-prefab views retain every name pixel with the background (16/24-bit depth, 3 distances, 3 angles)");
            Check(backgroundColors && original.shader == originalShader, "name background retains original depth-writing material, color and draw queue");
            Check(normalOcclusion && emojiOcclusion, "opaque world geometry continues to occlude complete normal and emoji names");
            // Save one actual render with the plate visible against the scene.
            camera.backgroundColor = new Color(.07f, .09f, .14f, 1);
            NamePixels(camera, target, Path.Combine(Doorstop.Entrypoint.Output, "name-tag-depth.png"));
        }
        finally
        {
            RenderSettings.fog = oldFog;
            camera.targetTexture = null;
            if (target != null) { target.Release(); UnityEngine.Object.Destroy(target); }
            root.SetActive(false); UnityEngine.Object.Destroy(root); UnityEngine.Object.Destroy(cameraGo);
            UnityEngine.Object.Destroy(mesh); UnityEngine.Object.Destroy(fontMaterial);
        }
    }
    private void CheckNameAgainstLateSky(Camera camera, RenderTexture target, Renderer plate, Renderer text, Material original, MethodInfo apply, Component fixture, string name)
    {
        var sky = GameObject.CreatePrimitive(PrimitiveType.Quad); sky.layer = 30;
        sky.transform.rotation = camera.transform.rotation;
        sky.transform.position = camera.transform.position + camera.transform.forward * 1200;
        sky.transform.localScale = Vector3.one * 10000;
        var skyMaterial = new Material(original); skyMaterial.color = new Color(.25f, .55f, .8f, 1); skyMaterial.renderQueue = 3000;
        sky.GetComponent<Renderer>().sharedMaterial = skyMaterial; sky.SetActive(false);
        var skin = GameObject.CreatePrimitive(PrimitiveType.Quad); skin.layer = 30;
        skin.transform.rotation = camera.transform.rotation;
        skin.transform.position = camera.transform.position + camera.transform.forward * 1100;
        skin.transform.localScale = Vector3.one * 10000;
        var skinMaterial = new Material(original); skinMaterial.color = new Color(.2f, .7f, .3f, 1); skinMaterial.renderQueue = 2000;
        skin.GetComponent<Renderer>().sharedMaterial = skinMaterial; skin.SetActive(false);
        var bad = new Material(Shader.Find("UI/Default")); bad.mainTexture = Texture2D.whiteTexture; bad.color = original.color;
        bad.renderQueue = 2999; bad.SetInt("unity_GUIZTestMode", 4);
        var mesh = plate.GetComponent<MeshFilter>().sharedMesh;
        var colors = new Color32[mesh.vertexCount]; for (int i = 0; i < colors.Length; i++) colors[i] = new Color32(255, 255, 255, 255); mesh.colors32 = colors;
        try
        {
            camera.backgroundColor = new Color(.07f, .09f, .14f, 1);
            text.enabled = false; plate.sharedMaterial = original;
            Color32[] mask = NamePixels(camera, target);
            sky.SetActive(true); plate.sharedMaterial = bad; Color32[] broken = NamePixels(camera, target);
            plate.sharedMaterial = original; apply.Invoke(null, new object[] { fixture }); Color32[] fixedPlate = NamePixels(camera, target);
            skin.SetActive(true); plate.sharedMaterial = bad; Color32[] overSkin = NamePixels(camera, target);
            int area = 0, lostBad = 0, lostFixed = 0, lostOverSkin = 0;
            Color32 clear = camera.backgroundColor;
            for (int i = 0; i < mask.Length; i++)
            {
                // Use only the plate interior, independent of name glyphs.
                if (PixelDifference(mask[i], clear) < 40) continue;
                area++;
                if (PixelDifference(mask[i], broken[i]) > 90) lostBad++;
                if (PixelDifference(mask[i], fixedPlate[i]) > 90) lostFixed++;
                if (PixelDifference(mask[i], overSkin[i]) > 90) lostOverSkin++;
            }
            Check(area > 100 && lostBad > area / 2, "reproduces previous no-depth-write plate disappearing over late sky: " + name);
            Check(area > 100 && lostOverSkin <= area / 100, "reproduces previous plate reappearing when opaque skin proxy blocks late sky: " + name);
            Check(area > 100 && lostFixed <= area / 100, "original depth-writing plate remains visible over late sky: " + name);
            Log("SKY name=" + name + "; area=" + area + "; previousLost=" + lostBad + "; previousLostOverSkin=" + lostOverSkin + "; fixedLost=" + lostFixed);
        }
        finally
        {
            camera.backgroundColor = original.color; text.enabled = true; plate.sharedMaterial = original;
            sky.SetActive(false); UnityEngine.Object.Destroy(sky); UnityEngine.Object.Destroy(skyMaterial); UnityEngine.Object.Destroy(bad);
            skin.SetActive(false); UnityEngine.Object.Destroy(skin); UnityEngine.Object.Destroy(skinMaterial);
        }
    }

    private void CheckCarriedCollision()
    {
        var roots = new GameObject[3]; var humans = new Human[3]; var colliders = new Collider[3][];
        bool autoSimulation = Physics.autoSimulation; Physics.autoSimulation = false;
        collisionProbeBodies.Clear();
        MethodInfo set = Doorstop.Entrypoint.Product.GetType("YxModDll.Mod.HumanCollision", true).GetMethod("Set", All);
        try
        {
            for (int n = 0; n < 3; n++)
            {
                roots[n] = new GameObject("CarryCollisionFixture-" + n); roots[n].SetActive(false);
                humans[n] = roots[n].AddComponent<Human>(); humans[n].enabled = false;
                roots[n].transform.position = new Vector3(20000 + n * 10, 20000, 20000);
                colliders[n] = new Collider[3];
                for (int j = 0; j < 3; j++)
                {
                    var limb = new GameObject(j == 0 ? "Chest" : j == 1 ? "Arm" : "Hand"); limb.transform.SetParent(roots[n].transform, false);
                    limb.transform.localPosition = new Vector3(j, 0, 0);
                    var rb = limb.AddComponent<Rigidbody>(); rb.useGravity = false;
                    colliders[n][j] = limb.AddComponent<SphereCollider>(); collisionProbeBodies.Add(rb);
                }
                roots[n].SetActive(true);
                Physics.IgnoreCollision(colliders[n][0], colliders[n][1], true);
                Physics.IgnoreCollision(colliders[n][1], colliders[n][2], true);
            }
            // Match the N 2 1 hierarchy: rider (index 1) below carrier's chest.
            roots[1].transform.SetParent(colliders[0][0].transform, true);
            Physics.SyncTransforms(); Physics.Simulate(.02f);
            Log("COLLISION nested colliders=" + roots[0].GetComponentsInChildren<Collider>().Length + "/" + roots[1].GetComponentsInChildren<Collider>().Length);
            Check(BodyPairIgnored(colliders[1][0], colliders[1][2], () => Physics.IgnoreCollision(colliders[1][0], colliders[1][2], true)), "native physics probe detects an explicitly ignored rider pair");
            Check(BodyPairIgnored(colliders[1][0], colliders[1][2], () => IgnoreCollision.Ignore(roots[0].transform, roots[1].transform)), "reproduces legacy recursive no-collision corrupting rider chest/hand collision");
            Check(!BodyPairIgnored(colliders[1][0], colliders[1][1], () => IgnoreCollision.Unignore(roots[0].transform, roots[1].transform)), "reproduces legacy recursive collision restoration removing rider chest/arm exclusion");
            roots[1].transform.SetParent(null, true);
            for (int n = 0; n < 3; n++)
            {
                Physics.IgnoreCollision(colliders[n][0], colliders[n][1], true);
                Physics.IgnoreCollision(colliders[n][1], colliders[n][2], true);
                Physics.IgnoreCollision(colliders[n][0], colliders[n][2], false);
            }
            bool selfIntact = true, crossCorrect = true;
            for (int cycle = 0; cycle < 5; cycle++)
            {
                roots[1].transform.SetParent(colliders[0][0].transform, true);
                roots[2].transform.SetParent(colliders[1][0].transform, true);
                foreach (var collider in colliders[1]) { collider.attachedRigidbody.detectCollisions = false; collider.attachedRigidbody.isKinematic = true; }
                Physics.SyncTransforms(); Physics.Simulate(.02f);
                foreach (bool ignore in new[] { true, false, true })
                {
                    set.Invoke(null, new object[] { humans[0], humans[1], ignore });
                    set.Invoke(null, new object[] { humans[1], humans[0], ignore });
                }
                roots[2].transform.SetParent(null, true); roots[1].transform.SetParent(null, true);
                foreach (var collider in colliders[1]) { collider.attachedRigidbody.isKinematic = false; collider.attachedRigidbody.detectCollisions = true; }
                set.Invoke(null, new object[] { humans[0], humans[1], true });
                for (int n = 0; n < 3; n++) selfIntact &= BodyPairIgnored(colliders[n][0], colliders[n][1]) && BodyPairIgnored(colliders[n][1], colliders[n][2]) && !BodyPairIgnored(colliders[n][0], colliders[n][2]);
                foreach (var a in colliders[0]) foreach (var b in colliders[1]) crossCorrect &= BodyPairIgnored(a, b);
                foreach (var a in colliders[0]) foreach (var b in colliders[2]) crossCorrect &= !BodyPairIgnored(a, b);
                set.Invoke(null, new object[] { humans[0], humans[1], false });
                foreach (var a in colliders[0]) foreach (var b in colliders[1]) crossCorrect &= !BodyPairIgnored(a, b);
            }
            Check(selfIntact, "carry/dismount and toggled no-collision retain original ragdoll self-collision pairs across five cycles");
            Check(crossCorrect, "nested three-player hierarchy changes only the two selected players' collision pairs");
            set.Invoke(null, new object[] { humans[0], humans[0], false });
            Check(BodyPairIgnored(colliders[0][0], colliders[0][1]), "no-collision self-target is a no-op");
            CheckTemporaryCollisionLeases();
        }
        finally { foreach (var root in roots) if (root != null) { root.SetActive(false); UnityEngine.Object.Destroy(root); } collisionProbeBodies.Clear(); Physics.autoSimulation = autoSimulation; }
    }
    private static readonly System.Collections.Generic.List<Rigidbody> collisionProbeBodies = new System.Collections.Generic.List<Rigidbody>();
    private void CheckTemporaryCollisionLeases()
    {
        var a = new GameObject("TeleportPairA"); var b = new GameObject("TeleportPairB");
        Type policy = Doorstop.Entrypoint.Product.GetType("YxModDll.Mod.HumanCollision", true);
        MethodInfo begin = policy.GetMethod("BeginTemporaryIgnore", All);
        var rbA = a.AddComponent<Rigidbody>(); rbA.useGravity = false; collisionProbeBodies.Add(rbA);
        var rbB = b.AddComponent<Rigidbody>(); rbB.useGravity = false; collisionProbeBodies.Add(rbB);
        var ca = a.AddComponent<SphereCollider>(); var cb = b.AddComponent<SphereCollider>();
        int initialLeases = ((IDictionary)policy.GetField("temporaryPairs", All).GetValue(null)).Count;
        try
        {
            Check(!BodyPairIgnored(ca, cb), "native teleport probe starts with colliding world bodies");
            var first = (IDisposable)begin.Invoke(null, new object[] { ca, cb });
            var second = (IDisposable)begin.Invoke(null, new object[] { cb, ca });
            Check(BodyPairIgnored(ca, cb), "overlapping teleport leases disable native contact");
            first.Dispose();
            Check(BodyPairIgnored(ca, cb), "first teleport cleanup retains another live native collision lease");
            second.Dispose();
            Check(!BodyPairIgnored(ca, cb), "last teleport cleanup restores native contact");
            var destroyed = (IDisposable)begin.Invoke(null, new object[] { ca, cb });
            int beforeId = cb.GetInstanceID();
            UnityEngine.Object.DestroyImmediate(cb);
            destroyed.Dispose(); destroyed.Dispose();
            int finalLeases = ((IDictionary)policy.GetField("temporaryPairs", All).GetValue(null)).Count;
            Log("LEASE initial=" + initialLeases + "; final=" + finalLeases + "; colliderId=" + beforeId + "/" + cb.GetInstanceID());
            Check(finalLeases == initialLeases, "destroyed teleport obstacle leaves no collision lease behind");
        }
        finally
        {
            collisionProbeBodies.Remove(rbA); collisionProbeBodies.Remove(rbB);
            a.SetActive(false); b.SetActive(false); UnityEngine.Object.Destroy(a); UnityEngine.Object.Destroy(b);
        }
    }
    private static bool BodyPairIgnored(Collider a, Collider b, Action beforeSimulation = null)
    {
        // Unity 2017 has no GetIgnoreCollision. Observe the actual PhysX pair:
        // overlapping free spheres separate only when the pair can collide.
        for (int i = 0; i < collisionProbeBodies.Count; i++)
        {
            var body = collisionProbeBodies[i];
            body.position = new Vector3(30000 + i * 4, 30000, 30000);
            body.velocity = body.angularVelocity = Vector3.zero; body.WakeUp();
        }
        a.attachedRigidbody.position = new Vector3(32000, 30000, 30000);
        b.attachedRigidbody.position = new Vector3(32000.6f, 30000, 30000);
        Physics.SyncTransforms();
        // Set up the legacy comparison after moving nested rigidbodies, because
        // reparenting/moving their hierarchy can recreate native collider pairs.
        if (beforeSimulation != null) beforeSimulation();
        Physics.Simulate(.02f);
        float distance = Vector3.Distance(a.attachedRigidbody.position, b.attachedRigidbody.position);
        if (beforeSimulation != null) Debug.Log("COLLISION probe " + a.name + "/" + b.name + " distance=" + distance);
        return distance < .62f;
    }
    private static int PixelDifference(Color32 a, Color32 b) { return Math.Abs(a.r - b.r) + Math.Abs(a.g - b.g) + Math.Abs(a.b - b.b); }
    private static Color32[] NamePixels(Camera camera, RenderTexture target, string path = null)
    {
        camera.Render(); RenderTexture previous = RenderTexture.active; RenderTexture.active = target;
        var read = new Texture2D(target.width, target.height, TextureFormat.RGBA32, false);
        read.ReadPixels(new Rect(0, 0, read.width, read.height), 0, 0); read.Apply();
        var pixels = read.GetPixels32(); if (path != null) File.WriteAllBytes(path, read.EncodeToPNG());
        RenderTexture.active = previous; UnityEngine.Object.Destroy(read); return pixels;
    }

    private void SetInput(string value, int anchor, int focus)
    {
        input.characterLimit = 0; input.text = value;
        bridge.GetType().GetField("anchor", All).SetValue(bridge, anchor);
        bridge.GetType().GetField("focus", All).SetValue(bridge, focus);
        bridge.GetType().GetMethod("Refresh", All).Invoke(bridge, null);
    }
    private int Focus { get { return (int)bridge.GetType().GetField("focus", All).GetValue(bridge); } }
    private void Key(KeyCode key, EventModifiers modifiers, char character)
    {
        var e = new Event { type = EventType.KeyDown, keyCode = key, modifiers = modifiers, character = character };
        bridge.GetType().GetMethod("ProcessKey", All).Invoke(bridge, new object[] { e });
    }
    private void TestKeys()
    {
        string original = input.text, clipboard = GUIUtility.systemCopyBuffer;
        int limit = input.characterLimit;
        const string family = "👨‍👩‍👧‍👦";
        try
        {
            SetInput("中" + family + "文", 12, 12);
            Key(KeyCode.LeftArrow, 0, '\0'); Check(Focus == 1, "LeftArrow skips whole ZWJ cluster");
            Key(KeyCode.RightArrow, 0, '\0'); Check(Focus == 12, "RightArrow skips whole ZWJ cluster");
            Key(KeyCode.LeftArrow, EventModifiers.Shift, '\0');
            Key(KeyCode.C, EventModifiers.Control, '\0'); Check(GUIUtility.systemCopyBuffer == family, "Shift selection and Unicode copy");
            Key(KeyCode.X, EventModifiers.Control, '\0'); Check(input.text == "中文", "Cut removes selected cluster");
            Key(KeyCode.V, EventModifiers.Control, '\0'); Check(input.text == "中" + family + "文", "Paste restores original Unicode");
            Key(KeyCode.Backspace, 0, '\0'); Check(input.text == "中文", "Backspace removes whole family");
            SetInput("中👍🏽文", 1, 1);
            Key(KeyCode.Delete, 0, '\0'); Check(input.text == "中文", "Delete removes whole skin-tone emoji");
            SetInput("", 0, 0);
            Key(KeyCode.None, 0, '\ud83d'); Check(input.text == "", "High surrogate is buffered");
            Key(KeyCode.None, 0, '\ude00'); Check(input.text == "😀", "Low surrogate commits one scalar");
            SetInput("中", 1, 1); input.characterLimit = 3;
            GUIUtility.systemCopyBuffer = "😀";
            Key(KeyCode.V, EventModifiers.Control, '\0'); Check(input.text == "中😀", "Emoji fits UTF-16 character limit");
            SetInput("中", 1, 1); input.characterLimit = 2;
            Key(KeyCode.V, EventModifiers.Control, '\0'); Check(input.text == "中", "Length limit never leaves half a surrogate");
            Key(KeyCode.A, EventModifiers.Control, '\0'); Key(KeyCode.None, 0, '文');
            Check(input.text == "文", "Select all and replace");
        }
        finally { GUIUtility.systemCopyBuffer = clipboard; SetInput(original, original.Length, original.Length); input.characterLimit = limit; }
    }

    private void OnGUI()
    {
        if (history == null) return;
        try
        {
            GUI.matrix = Matrix4x4.Scale(new Vector3(Screen.width / 1280f, Screen.height / 720f, 1));
            if (historyStyle == null)
            {
                historyStyle = new GUIStyle(GUI.skin.textArea) { font = Resources.GetBuiltinResource<Font>("Arial.ttf"), fontSize = 24, wordWrap = true };
                historyStyle.normal.textColor = Color.white;
            }
            history.GetType().GetMethod("Measure", All).Invoke(history, new object[] { historyText, 520f, historyStyle });
            object[] args = { new Rect(700, 95, 530, 300), new Rect(0, 0, 530, 300), historyStyle };
            history.GetType().GetMethod("Draw", All).Invoke(history, args);
            DrawModGui();
        }
        catch (Exception error) { Fail(error); history = null; }
    }

    private void DrawModGui()
    {
        Type gui = ProductType("EmojiModGui");
        int before = (int)gui.GetField("DrawCount", All).GetValue(null);
        if (modLabelStyle == null)
        {
            modLabelStyle = new GUIStyle(GUI.skin.label) { fontSize = 22, richText = true, alignment = TextAnchor.MiddleLeft };
            modLabelStyle.normal.textColor = Color.white;
            modButtonStyle = new GUIStyle(GUI.skin.button) { fontSize = 22, richText = true };
            modInputStyle = new GUIStyle(GUI.skin.textField) { fontSize = 22, alignment = TextAnchor.MiddleLeft };
        }
        GUI.Label(new Rect(1230, 700, 1, 1), "😀", modLabelStyle);
        bool isolated = (int)gui.GetField("DrawCount", All).GetValue(null) == before;
        gui.GetMethod("Enter", All).Invoke(null, null);
        try
        {
            GUI.Box(new Rect(700, 410, 530, 285), GUIContent.none);
            GUI.Label(new Rect(715, 418, 500, 35), "Mod 界面 😀 ❤️ 👍🏽 🇨🇳 👨‍👩‍👧‍👦", modLabelStyle);
            GUI.Button(new Rect(715, 460, 500, 40), new GUIContent("玩家😀 · 传送👍🏽 · 好友❤️", "emoji tooltip"), modButtonStyle);
            GUI.SelectionGrid(new Rect(715, 510, 500, 40), 0, new[] { "玩家😀", "好友👍🏽", "🇨🇳队伍" }, 3, modButtonStyle);
            string returned = GUI.TextField(new Rect(715, 560, 500, 40), modInput, modInputStyle);
            if (!inputViewportVerified && Event.current.type == EventType.Repaint) TestDummyInputViewport(gui);
            GUILayout.BeginArea(new Rect(715, 610, 500, 70));
            GUILayout.Label("GUILayout 标签😀 与按钮👇", modLabelStyle);
            GUILayout.Button("列表名字：中文😀👍🏽👨‍👩‍👧‍👦", modButtonStyle);
            GUILayout.EndArea();
            GUI.Window(710312, new Rect(30, 650, 280, 60), id => WindowBody(gui), new GUIContent("窗口标题😀 ❤️ 👍🏽"), GUI.skin.window);
            GUI.Window(710313, new Rect(320, 650, 290, 60), id => WindowBody(gui), "普通标题", GUI.skin.window);
            if (Event.current.type == EventType.Repaint && !guiVerified)
            {
                Check(!isolated, "emoji GUI hooks also cover native game scopes");
                Check(returned == modInput, "IMGUI text field returns original Unicode after drawing");
                guiVerified = (int)gui.GetField("DrawCount", All).GetValue(null) >= before + 7 && (int)gui.GetField("WindowRepaints", All).GetValue(null) > 0 && windowBodyDraws >= 2;
            }
        }
        finally { gui.GetMethod("Exit", All).Invoke(null, null); }
    }

    private void WindowBody(Type gui)
    {
        int before = (int)gui.GetField("DrawCount", All).GetValue(null);
        GUI.Label(new Rect(10, 25, 260, 30), "窗口正文😀👍🏽", modLabelStyle);
        if (Event.current.type == EventType.Repaint && (int)gui.GetField("DrawCount", All).GetValue(null) > before) windowBodyDraws++;
    }

    private void TestDummyInputViewport(Type gui)
    {
        var editors = (IDictionary)gui.GetField("editors", All).GetValue(null);
        Type editor = gui.GetNestedType("EditState", All);
        object state = Activator.CreateInstance(editor, true);
        const string value = "🫶🇺🇸1111";
        const int id = 710314;
        editor.GetField("Text", All).SetValue(state, value);
        editor.GetField("Anchor", All).SetValue(state, value.Length);
        editor.GetField("Focus", All).SetValue(state, value.Length);
        editor.GetField("Scroll", All).SetValue(state, 0f);
        editors[id] = state;
        Event previous = new Event(Event.current);
        int previousKeyboard = GUIUtility.keyboardControl;
        Vector2 previousIme = Input.compositionCursorPos;
        try
        {
            foreach (EventType type in new[] { EventType.Layout, EventType.Used })
            {
                Event.current = new Event { type = type };
                object[] args = { new Rect(0, 0, 1, 1), id, new GUIContent(value), false, 0, modInputStyle, null };
                bool native = (bool)gui.GetMethod("TextFieldPrefix", All).Invoke(null, args);
                Check(!native && (float)editor.GetField("Scroll", All).GetValue(state) == 0 &&
                    (int)editor.GetField("Focus", All).GetValue(state) == value.Length,
                    "GUILayout " + type + " dummy rectangle cannot scroll or move an emoji input");
            }
            GUIUtility.keyboardControl = id;
            var content = new GUIContent(value);
            var style = new GUIStyle(modInputStyle) { fontSize = 20, alignment = TextAnchor.MiddleLeft };
            Rect viewport = new Rect(715, 560, 210, 40);
            Action<EventType, KeyCode> frame = (type, key) =>
            {
                Event.current = new Event { type = type, keyCode = key };
                Rect position = type == EventType.Layout || type == EventType.Used ? new Rect(0, 0, 1, 1) : viewport;
                gui.GetMethod("TextFieldPrefix", All).Invoke(null, new object[] { position, id, content, false, 0, style, null });
            };
            bool arrows = true;
            int[] stops = { 9, 8, 7, 6, 2, 0, 2, 6, 7, 8, 9, 10 };
            for (int i = 0; i < stops.Length; i++)
            {
                frame(EventType.KeyDown, i < 6 ? KeyCode.LeftArrow : KeyCode.RightArrow);
                frame(EventType.Layout, KeyCode.None); frame(EventType.Used, KeyCode.None); frame(EventType.Repaint, KeyCode.None);
                arrows &= (float)editor.GetField("Scroll", All).GetValue(state) == 0 &&
                    (int)editor.GetField("Focus", All).GetValue(state) == stops[i] && content.text == value;
            }
            Check(arrows, "210px waypoint-style input keeps short emoji visible through Left/Right and GUILayout cycles");
            content.text = new string('中', 40) + "👍🏽🇺🇸结尾";
            frame(EventType.KeyDown, KeyCode.End); frame(EventType.Layout, KeyCode.None); frame(EventType.Repaint, KeyCode.None);
            Check((float)editor.GetField("Scroll", All).GetValue(state) > 0, "Long Mod input scrolls to End");
            frame(EventType.KeyDown, KeyCode.Home); frame(EventType.Layout, KeyCode.None); frame(EventType.Repaint, KeyCode.None);
            Check((float)editor.GetField("Scroll", All).GetValue(state) == 0, "Long Mod input Home restores its beginning");
            frame(EventType.KeyDown, KeyCode.End); frame(EventType.Repaint, KeyCode.None);
            content.text = "😀"; frame(EventType.Layout, KeyCode.None); frame(EventType.Repaint, KeyCode.None);
            Check((float)editor.GetField("Scroll", All).GetValue(state) == 0 && content.text == "😀", "Replacing scrolled input with short emoji restores the complete viewport");
            inputViewportVerified = true;
        }
        finally { Event.current = previous; GUIUtility.keyboardControl = previousKeyboard; Input.compositionCursorPos = previousIme; editors.Remove(id); }
    }
}
