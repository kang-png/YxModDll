using System;
using System.Collections;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
#pragma warning disable 0618 // Inspect the same floating-point bitmap metrics as native IMGUI.

internal static class EmojiGuiScaleChecks
{
    const BindingFlags All = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    internal static bool Active;
    static Assembly product;
    static Font source, rendering;
    static GUIStyle style;
    static Action<bool, string> check;
    static Action<string> log;
    static Exception error;
    static bool done;
    static int draws;
    static float expectedScale;
    static bool verify;
    static Vector2 expectedOrigin;
    static Vector2 clipOrigin;
    static GUIStyle clippedStyle;
    static Vector2 nativeColorOrigin, customColorOrigin;
    static bool scrollMode;
    static float scrollScale, scrollOffset;
    static object scrollHistory;
    static Rect scrollSample;
    static bool panelMode;
    static Component protectedPanel, previewPanel;
    static MethodInfo drawHistoryPanel;
    static FieldInfo historyPanelRect;
    static Vector2 panelPosition;
    static int panelLines;
    static Rect historyPathRect;
    static float historyPathHeight;
    static bool previewMode;
    static Texture2D previewTexture;
    static Rect previewSample;
    static bool alignmentMode;
    static GUIStyle alignmentStyle;
    static readonly float[] alignmentScales = { .75f, 1f, 1.25f, 1.5f, 2f, 3f };
    static readonly Rect[,] alignmentSamples = new Rect[6, 4];
    static Vector2 ScreenPoint(Vector2 point)
    {
        var matrix = (Matrix4x4)T("EmojiFont").GetMethod("GuiPixelMatrix", All).Invoke(null, null);
        return matrix.MultiplyPoint3x4(point);
    }

    internal static IEnumerator Run(Assembly assembly, Action<bool, string> assertion, Action<string> logger)
    {
        product = assembly; check = assertion; log = logger;
        var clearObject = new GameObject("GuiScaleTestClear", typeof(Camera));
        var camera = clearObject.GetComponent<Camera>(); camera.cullingMask = 0;
        camera.depth = 10000; camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = Color.black;
        source = Font.CreateDynamicFontFromOSFont(new[] { "Arial", "Microsoft YaHei" }, 16);
        rendering = (Font)T("EmojiFont").GetMethod("Rendering", All).Invoke(null, new object[] { source });
        var harmony = new Harmony("EmojiGuiScaleChecks.capture");
        MethodInfo label = T("EmojiFont").GetMethod("DrawGui", All);
        harmony.Patch(label, new HarmonyMethod(typeof(EmojiGuiScaleChecks).GetMethod("Capture", All)));
        Active = true; done = false; error = null; scrollMode = false; panelMode = false; previewMode = false;
        try
        {
            while (!done) yield return null;
            if (error != null) throw error;
            yield return new WaitForEndOfFrame();
            var sample = new Texture2D(40, 64, TextureFormat.RGB24, false);
            try
            {
                sample.ReadPixels(new Rect(clipOrigin.x, Screen.height - clipOrigin.y - 64, 40, 64), 0, 0); sample.Apply();
                int ink = 0;
                foreach (Color pixel in sample.GetPixels()) if (pixel.r > .6f && pixel.b > .6f && pixel.g < .3f) ink++;
                if (ink <= 5)
                {
                    var full = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false);
                    full.ReadPixels(new Rect(0, 0, Screen.width, Screen.height), 0, 0); full.Apply();
                    Color32[] pixels = full.GetPixels32(); int count = 0, minX = Screen.width, minY = Screen.height, maxX = 0, maxY = 0;
                    for (int i = 0; i < pixels.Length; i++) if (pixels[i].r > 150 && pixels[i].b > 150 && pixels[i].g < 80)
                    { count++; int x = i % Screen.width, y = i / Screen.width; minX = Math.Min(minX,x); maxX = Math.Max(maxX,x); minY = Math.Min(minY,y); maxY = Math.Max(maxY,y); }
                    log("GUI_INK " + count + ": " + minX + "," + minY + " .. " + maxX + "," + maxY);
                    UnityEngine.Object.Destroy(full);
                }
                check(ink > 5, "3 倍缩放下分组右侧的高分辨率字形仍可见，不被错误裁剪");
                Color nativeColor = SampleInk(nativeColorOrigin), customColor = SampleInk(customColorOrigin);
                log("GUI_COLOR native=" + nativeColor + ", custom=" + customColor);
                check(Math.Abs(nativeColor.r-customColor.r) < .04f && Math.Abs(nativeColor.g-customColor.g) < .04f
                    && Math.Abs(nativeColor.b-customColor.b) < .04f, "自定义字形颜色与原版 IMGUI 在线性色彩空间下保持一致");
            }
            finally { UnityEngine.Object.Destroy(sample); }
            scrollHistory = Activator.CreateInstance(T("EmojiHistoryView"), true);
            scrollMode = true;
            foreach (float scale in new[] { 1f, .75f, 1.5f, 2f })
            foreach (float offset in new[] { 0f, 300f, 100000f })
            {
                scrollScale = scale; scrollOffset = offset;
                yield return null;
                yield return new WaitForEndOfFrame();
                if (error != null) throw error;
                var pixels = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false);
                try
                {
                    pixels.ReadPixels(new Rect(0, 0, Screen.width, Screen.height), 0, 0);
                    pixels.Apply();
                    int ink = 0, nativeInk = 0, outside = 0, emojiInk = 0;
                    Color[] colors = pixels.GetPixels();
                    for (int i = 0; i < colors.Length; i++)
                    {
                        Color pixel = colors[i];
                        bool inside = scrollSample.Contains(new Vector2(i % Screen.width + .5f, Screen.height - i / Screen.width - .5f));
                        if (pixel.r > .6f && pixel.b > .6f && pixel.g < .3f) { if (inside) ink++; else outside++; }
                        if (pixel.r < .3f && pixel.b > .6f && pixel.g > .6f) nativeInk++;
                        if (inside && pixel.r > .65f && pixel.g > .5f && pixel.b < .3f) emojiInk++;
                    }
                    log("HISTORY_SCROLL scale=" + scale + ", offset=" + offset + ", ink=" + ink + ", outside=" + outside + ", emoji=" + emojiInk);
                    check(nativeInk > 30, "原版滚动文字对照组可见");
                    check(ink > 30, "聊天记录滚动视图可见文字：缩放=" + scale + "，位置=" + offset);
                    check(outside == 0 && emojiInk > 5, "滚动后的文字和表情均在可视区域内");
                }
                finally { UnityEngine.Object.Destroy(pixels); }
            }
            // Check the actual protected window against its scaled background,
            // as well as the text renderer in isolation.
            scrollMode = false;
            foreach (Type type in product.GetTypes())
            {
                drawHistoryPanel = type.GetMethod("DrawHistoryPanel", All);
                if (drawHistoryPanel != null) break;
            }
            if (drawHistoryPanel == null) throw new Exception("Missing protected history panel entrypoint");
            protectedPanel = new GameObject("ProtectedHistoryPanel").AddComponent(drawHistoryPanel.DeclaringType);
            ((Behaviour)protectedPanel).enabled = false;
            previewPanel = new GameObject("HistoryPanelStyles").AddComponent(T("EmojiManager"));
            ((Behaviour)previewPanel).enabled = false;
            MethodInfo measure = T("EmojiHistoryView").GetMethod("Measure", All);
            harmony.Patch(measure, new HarmonyMethod(typeof(EmojiGuiScaleChecks).GetMethod("PanelText", All)));
            harmony.Patch(AccessTools.Method(typeof(GUI), "Label", new[] { typeof(Rect), typeof(GUIContent), typeof(GUIStyle) }),
                new HarmonyMethod(typeof(EmojiGuiScaleChecks).GetMethod("CaptureHistoryPath", All)) { priority = Priority.First });
            panelMode = true;
            foreach (int lines in new[] { 2, 80 })
            foreach (float scale in new[] { .75f, 1f, 1.25f })
            foreach (Vector2 position in new[] { new Vector2(40, 45), new Vector2(80, 110) })
            {
                scrollScale = scale; panelPosition = position; panelLines = lines;
                yield return null;
                yield return new WaitForEndOfFrame();
                if (error != null) throw error;
                log("HISTORY_PATH scale=" + scale + ", allocated=" + historyPathRect.height + ", required=" + historyPathHeight);
                check(historyPathHeight > 0 && historyPathRect.height + .01f >= historyPathHeight
                    && historyPathRect.height < historyPathHeight + 1f,
                    "聊天记录文件路径换行后完整显示：缩放=" + scale);
                var pixels = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false);
                try
                {
                    pixels.ReadPixels(new Rect(0, 0, Screen.width, Screen.height), 0, 0); pixels.Apply();
                    Color[] colors = pixels.GetPixels(); int ink = 0, outside = 0;
                    for (int i = 0; i < colors.Length; i++)
                    {
                        Color pixel = colors[i];
                        if (pixel.r <= .6f || pixel.b <= .6f || pixel.g >= .3f) continue;
                        var point = new Vector2(i % Screen.width + .5f, Screen.height - i / Screen.width - .5f);
                        if (scrollSample.Contains(point)) ink++;
                        // Header and path labels can also contain magenta menu colors.
                        else if (point.y >= scrollSample.yMin) outside++;
                    }
                    log("PROTECTED_HISTORY lines=" + lines + ", scale=" + scale + ", position=" + position + ", ink=" + ink + ", outside=" + outside);
                    check(ink > 30 && outside == 0, "受保护聊天记录窗口移动后文字仍在内容区：行数=" + lines + "，缩放=" + scale + "，位置=" + position);
                }
                finally { UnityEngine.Object.Destroy(pixels); }
            }
            harmony.Unpatch(measure, HarmonyPatchType.All, harmony.Id);
            panelMode = false; previewMode = true;
            harmony.Patch(T("EmojiManager").GetMethod("DrawHoverWindow", All), null,
                new HarmonyMethod(typeof(EmojiGuiScaleChecks).GetMethod("CapturePreview", All)));
            foreach (Vector2 dimensions in new[] { new Vector2(512, 102), new Vector2(100, 400), new Vector2(100, 100),
                new Vector2(2048, 64), new Vector2(100, 1600), new Vector2(1200, 800) })
            {
                previewTexture = new Texture2D((int)dimensions.x, (int)dimensions.y, TextureFormat.RGB24, false);
                var fill = new Color32[previewTexture.width * previewTexture.height];
                for (int i = 0; i < fill.Length; i++) fill[i] = new Color32(230, 110, 35, 255);
                previewTexture.SetPixels32(fill); previewTexture.Apply();
                yield return null;
                yield return new WaitForEndOfFrame();
                if (error != null) throw error;
                float height = (float)T("EmojiManager").GetField("popupHeight", All).GetValue(previewPanel);
                float width = (float)T("EmojiManager").GetField("popupWidth", All).GetValue(previewPanel);
                float scale = Math.Min(Screen.width / 2560f, Screen.height / 1440f);
                float expectedFit = Math.Min(1, Math.Min((Screen.width - 24 * scale) / dimensions.x,
                    (Screen.height - 70 * scale) / dimensions.y));
                check(Math.Abs(height * scale - dimensions.y * expectedFit) < .01f
                    && Math.Abs(width * scale - dimensions.x * expectedFit) < .01f,
                    "悬停预览按原图像素 1:1 显示，超出屏幕才等比缩小：" + dimensions);
                check(Math.Abs(previewSample.x - Math.Round(previewSample.x)) < .01f
                    && Math.Abs(previewSample.y - Math.Round(previewSample.y)) < .01f,
                    "1:1 预览起点对齐屏幕像素：" + dimensions);
                var pixels = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false);
                try
                {
                    pixels.ReadPixels(new Rect(0, 0, Screen.width, Screen.height), 0, 0); pixels.Apply();
                    foreach (Vector2 corner in new[] { new Vector2(.1f, .1f), new Vector2(.9f, .1f), new Vector2(.1f, .9f), new Vector2(.9f, .9f) })
                    {
                        Color pixel = pixels.GetPixel((int)(previewSample.x + previewSample.width * corner.x),
                            Screen.height - 1 - (int)(previewSample.y + previewSample.height * corner.y));
                        check(pixel.r > .6f && pixel.g > .2f && pixel.b < .3f, "预览四角填满图片，没有方形留黑：" + dimensions + "，" + corner);
                    }
                }
                finally { UnityEngine.Object.Destroy(pixels); UnityEngine.Object.Destroy(previewTexture); previewTexture = null; }
            }
            previewMode = false;
            var originalImage = new Texture2D(1024, 768, TextureFormat.RGB24, false);
            string originalUrl = "https://fixture.example/hover-original.png";
            string cache = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Application.dataPath), "YxMod", "Pic");
            System.IO.Directory.CreateDirectory(cache);
            string imagePath = System.IO.Path.Combine(cache,
                (string)T("UrlImage").GetMethod("GetSafePicFileName", All).Invoke(null, new object[] { originalUrl }));
            try { System.IO.File.WriteAllBytes(imagePath, originalImage.EncodeToPNG()); }
            finally { UnityEngine.Object.Destroy(originalImage); }
            var loading = (IEnumerator)T("EmojiManager").GetMethod("LoadHoverImage", All).Invoke(previewPanel, new object[] { originalUrl });
            while (loading.MoveNext()) yield return loading.Current;
            var loaded = (Texture2D)T("EmojiManager").GetField("hoverTexture", All).GetValue(previewPanel);
            check(loaded != null && loaded.width == 1024 && loaded.height == 768,
                "悬停加载保留 1024×768 原图，取消原有 512 像素压缩");
            Screen.SetResolution(1200, 800, false);
            alignmentMode = true;
            yield return null; yield return null;
            yield return new WaitForEndOfFrame();
            if (error != null) throw error;
            var alignmentPixels = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false);
            try
            {
                alignmentPixels.ReadPixels(new Rect(0, 0, Screen.width, Screen.height), 0, 0); alignmentPixels.Apply();
                for (int row = 0; row < alignmentScales.Length; row++)
                for (int text = 0; text < 2; text++)
                {
                    float native = InkCenter(alignmentPixels, alignmentSamples[row, text * 2]);
                    float custom = InkCenter(alignmentPixels, alignmentSamples[row, text * 2 + 1]);
                    log("MENU_CENTER scale=" + alignmentScales[row] + ", text=" + text + ", native=" + native + ", custom=" + custom);
                    check(Math.Abs(custom) <= 1f, "菜单字形在按钮上下居中：缩放=" + alignmentScales[row] + "，文字=" + text);
                }
            }
            finally { UnityEngine.Object.Destroy(alignmentPixels); alignmentMode = false; }
        }
        finally
        {
            Active = false; scrollMode = false; panelMode = false; previewMode = false; alignmentMode = false; harmony.UnpatchSelf();
            if (previewTexture != null) UnityEngine.Object.Destroy(previewTexture);
            if (protectedPanel != null) UnityEngine.Object.Destroy(protectedPanel.gameObject);
            if (previewPanel != null) UnityEngine.Object.Destroy(previewPanel.gameObject);
            historyPanelRect = null;
            UnityEngine.Object.Destroy(source);
            UnityEngine.Object.Destroy(clearObject);
        }
    }
    static Color SampleInk(Vector2 origin)
    {
        var sample = new Texture2D(80, 100, TextureFormat.RGB24, false);
        try
        {
            sample.ReadPixels(new Rect(origin.x, Screen.height-origin.y-100, 80, 100), 0, 0); sample.Apply();
            Color best = Color.black;
            foreach (Color c in sample.GetPixels()) if (c.b-c.r > .15f && c.b-c.g > .08f && c.b > best.b) best = c;
            if (best.b < .5f) throw new Exception("Missing colored font pixels at " + origin);
            return best;
        }
        finally { UnityEngine.Object.Destroy(sample); }
    }
    static Type T(string name) { return product.GetType("YxModDll.Mod.Emoji." + name, true); }
    static void Capture(Font __0, object __1, int __2, float __3, float __4)
    {
        if (!verify || Event.current.type != EventType.Repaint || __0 != rendering) return;
        object unit = ((IList)__1)[__2];
        if ((string)unit.GetType().GetField("Text", All).GetValue(unit) != "H") return;
        draws++;
        float matrixScale = GUI.matrix.MultiplyVector(Vector3.up).magnitude;
        CharacterInfo glyph;
        bool found = __0.GetCharacterInfo('H', out glyph, Mathf.RoundToInt(16 * expectedScale));
        check(found, "IMGUI 实际字体包含 H 字形");
        Texture atlas = __0.material.mainTexture;
        float density = Mathf.Sqrt(Math.Abs(glyph.uv.width * atlas.width * glyph.uv.height * atlas.height
            / (glyph.vert.width * glyph.vert.height))) * expectedScale / matrixScale;
        log(string.Format("GUI_SCALE {0}: density={1:F3}", expectedScale, density));
        check(Math.Abs(density - 1) < .01f && Math.Abs(matrixScale - expectedScale) < .001f,
            "IMGUI 缩放 " + expectedScale + " 使用屏幕像素密度字形并保留原版矩阵");
        Vector2 actualOrigin = ScreenPoint(new Vector2(__3, __4));
        log("GUI_ORIGIN expected=" + expectedOrigin + ", actual=" + actualOrigin);
        check(Vector2.Distance(actualOrigin, expectedOrigin) < .02f,
            "字体分辨率变化不改变屏幕位置及分组裁剪坐标");
    }
    internal static void OnGUI()
    {
        if (Active && alignmentMode)
        {
            Matrix4x4 before = GUI.matrix;
            try { DrawAlignmentSamples(); } catch (Exception e) { error = e; }
            finally { GUI.matrix = before; }
            return;
        }
        if (Active && previewMode)
        {
            Matrix4x4 before = GUI.matrix;
            try
            {
                float scale = Math.Min(Screen.width / 2560f, Screen.height / 1440f);
                GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1));
                Event.current.mousePosition = new Vector2(Screen.width / scale - 8, Screen.height / scale - 8);
                T("EmojiManager").GetField("hoveredTexture", All).SetValue(previewPanel, previewTexture);
                T("EmojiManager").GetMethod("DrawLargeHoverPreview", All).Invoke(previewPanel, null);
            }
            catch (Exception e) { error = e; }
            finally { GUI.matrix = before; }
            return;
        }
        if (Active && panelMode)
        {
            Matrix4x4 before = GUI.matrix;
            try { DrawProtectedPanel(); } catch (Exception e) { error = e; }
            finally { GUI.matrix = before; }
            return;
        }
        if (Active && scrollMode)
        {
            Matrix4x4 before = GUI.matrix;
            try { DrawScrollSample(); } catch (Exception e) { error = e; }
            finally { GUI.matrix = before; }
            return;
        }
        if (Active && Event.current.type == EventType.Layout && clippedStyle != null)
        {
            Matrix4x4 before = GUI.matrix;
            try { DrawClipSample(false); } finally { GUI.matrix = before; }
            return;
        }
        if (!Active || Event.current.type != EventType.Repaint) return;
        Matrix4x4 saved = GUI.matrix;
        if (done)
        {
            try { if (error == null) DrawClipSample(false); }
            finally { GUI.matrix = saved; }
            return;
        }
        try
        {
            style = new GUIStyle(GUIStyle.none) { font = source, fontSize = 16, clipping = TextClipping.Overflow };
            style.normal.textColor = Color.white;
            object history = Activator.CreateInstance(T("EmojiHistoryView"), true);
            foreach (float scale in new[] { 2f, 1f, 1.25f, .75f, 1.5f, 3f })
            {
                expectedScale = scale;
                GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1));
                draws = 0; verify = true;
                Rect rect = new Rect(10, 10, 200, 40);
                expectedOrigin = new Vector2(rect.x * scale, rect.y * scale);
                T("EmojiModGui").GetMethod("Draw", All).Invoke(null,
                    new object[] { rect, "H😀", style, false, -1, -1, -1, 0f });
                check(draws == 1 && GUI.matrix == Matrix4x4.Scale(new Vector3(scale, scale, 1)),
                    "菜单混排绘制恢复 GUI 缩放矩阵");
                T("EmojiHistoryView").GetMethod("Measure", All).Invoke(history, new object[] { "H😀", 200f, style });
                object layout = T("EmojiHistoryView").GetField("layout", All).GetValue(history);
                var units = (IList)layout.GetType().GetField("Units", All).GetValue(layout);
                CharacterInfo info;
                check(rendering.GetCharacterInfo('H', out info, Mathf.RoundToInt(16 * scale))
                    && Math.Abs((float)units[0].GetType().GetField("Width", All).GetValue(units[0]) - info.advance / scale) < .01f,
                    "聊天记录切换缩放时同步更新字形宽度与选区布局");
                draws = 0;
                Rect visible = new Rect(0, 0, 200, 100);
                expectedOrigin = new Vector2(rect.x * scale, rect.y * scale);
                T("EmojiHistoryView").GetMethod("Draw", All).Invoke(history, new object[] { rect, visible, GUIStyle.none });
                check(draws == 1, "聊天记录使用相同的屏幕像素字形绘制");
                T("EmojiModGui").GetMethod("Enter", All).Invoke(null, null);
                try
                {
                    var content = new GUIContent("H菜单");
                    foreach (TextAnchor alignment in new[] { TextAnchor.UpperLeft, TextAnchor.MiddleCenter, TextAnchor.LowerRight })
                    {
                        style.alignment = alignment;
                        Vector2 first = style.GetCursorPixelPosition(rect, content, 0);
                        Vector2 last = style.GetCursorPixelPosition(rect, content, content.text.Length);
                        float width = style.CalcSize(content).x, height = style.CalcHeight(content, rect.width);
                        Vector2 expected = rect.position + new Vector2(Math.Max(0, rect.width - width) * ((int)alignment % 3) * .5f,
                            Math.Max(0, rect.height - height) * ((int)alignment / 3) * .5f);
                        check(Math.Abs(first.x - expected.x) < .01f && first.y >= rect.y - 1 && first.y + style.fontSize <= rect.yMax + 1,
                            "菜单输入框光标与文字对齐：" + alignment + "，缩放=" + scale);
                        check(style.GetCursorStringIndex(rect, content, first + new Vector2(.01f, .01f)) == 0
                            && style.GetCursorStringIndex(rect, content, last + new Vector2(.01f, .01f)) == content.text.Length,
                            "菜单输入框点击位置与像素字形匹配：" + alignment + "，缩放=" + scale);
                    }
                    style.alignment = TextAnchor.UpperLeft;
                    foreach (string kind in new[] { "label", "button", "input", "focused-input", "italic" })
                    {
                        draws = 0;
                        if (kind == "label") GUI.Label(rect, "H菜单文字", style);
                        else if (kind == "button") GUI.Button(rect, "H菜单按钮", style);
                        else if (kind == "input") GUI.TextField(rect, "H菜单输入", style);
                        else if (kind == "focused-input")
                        {
                            var editor = new TextEditor { style = style, position = rect, controlID = 9001 };
                            editor.text = "H菜单输入"; editor.cursorIndex = editor.selectIndex = 1;
                            editor.DrawCursor(editor.text);
                        }
                        else
                        {
                            style.richText = true;
                            GUI.Label(rect, "<i>H菜单说明</i>", style);
                            style.richText = false;
                        }
                        check(draws == 1, "普通菜单文字同样使用真实像素字形：" + kind + "，缩放=" + scale);
                    }
                }
                finally { T("EmojiModGui").GetMethod("Exit", All).Invoke(null, null); }
                verify = false;
            }
            clippedStyle = new GUIStyle(style) { contentOffset = new Vector2(210, 0) };
            DrawClipSample(true);
        }
        catch (Exception e) { error = e; }
        finally { verify = false; GUI.matrix = saved; done = true; }
    }
    static void DrawAlignmentSamples()
    {
        if (alignmentStyle == null)
        {
            alignmentStyle = new GUIStyle(GUI.skin.button) { fontSize = 20, alignment = TextAnchor.MiddleCenter };
            alignmentStyle.normal.textColor = Color.magenta;
            log("MENU_METRICS font=" + GUI.skin.font.name + ", dynamic=" + GUI.skin.font.dynamic
                + ", padding=" + alignmentStyle.padding.top + "," + alignmentStyle.padding.bottom);
        }
        Event.current.mousePosition = new Vector2(-100, -100);
        float y = 20;
        for (int row = 0; row < alignmentScales.Length; row++)
        {
            float scale = alignmentScales[row];
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1));
            for (int column = 0; column < 4; column++)
            {
                var rect = new Rect((16 + column * 280) / scale, y / scale, 250 / scale, 36);
                alignmentSamples[row, column] = new Rect(16 + column * 280, y, 250, 36 * scale);
                string text = column < 2 ? "菜单" : "Home";
                bool custom = column % 2 == 1;
                if (custom) T("EmojiModGui").GetMethod("Enter", All).Invoke(null, null);
                try { GUI.Label(rect, text, alignmentStyle); }
                finally { if (custom) T("EmojiModGui").GetMethod("Exit", All).Invoke(null, null); }
            }
            y += 36 * scale + 12;
        }
    }
    static float InkCenter(Texture2D pixels, Rect rect)
    {
        int top = Screen.height, bottom = -1;
        for (int y = Mathf.CeilToInt(rect.yMin); y < Mathf.FloorToInt(rect.yMax); y++)
        for (int x = Mathf.CeilToInt(rect.xMin); x < Mathf.FloorToInt(rect.xMax); x++)
        {
            Color c = pixels.GetPixel(x, Screen.height - 1 - y);
            if (c.r > .6f && c.b > .6f && c.g < .3f) { top = Math.Min(top, y); bottom = Math.Max(bottom, y); }
        }
        if (bottom < top) throw new Exception("Missing menu glyph pixels in " + rect);
        return (top + bottom + 1) * .5f - rect.center.y;
    }
    static void PanelText(ref string __0, ref GUIStyle __2)
    {
        if (!panelMode) return;
        __0 = string.Concat(System.Linq.Enumerable.Repeat("HISTORY 中文 😀 abcdefghijklmnopqrstuvwxyz\n", panelLines));
        __2 = new GUIStyle(__2) { font = source, fontSize = 20 };
        __2.normal.textColor = Color.magenta;
    }
    static void DrawProtectedPanel()
    {
        T("EmojiModGui").GetMethod("Enter", All).Invoke(null, null);
        try { DrawProtectedPanelContent(); }
        finally { T("EmojiModGui").GetMethod("Exit", All).Invoke(null, null); }
    }
    static void CaptureHistoryPath(ref Rect __0, GUIContent __1, GUIStyle __2)
    {
        if (!panelMode || !System.Text.RegularExpressions.Regex.Replace(__1.text ?? "", "<[^>]*>", "").StartsWith("文件: ")) return;
        historyPathRect = __0;
        object layout = T("EmojiModGui").GetMethod("Layout", All).Invoke(null,
            new object[] { __1.text, __2, __0.width - __2.padding.horizontal, __2.wordWrap, __2.richText, false, __0 });
        historyPathHeight = (float)layout.GetType().GetField("Height", All).GetValue(layout) + __2.padding.vertical;
    }
    static void DrawProtectedPanelContent()
    {
        GUI.matrix = Matrix4x4.Scale(new Vector3(scrollScale, scrollScale, 1));
        Event.current.mousePosition = new Vector2(-100, -100);
        T("EmojiManager").GetMethod("EnsureStyles", All).Invoke(previewPanel, null);
        var input = new Rect(100, 600, 600, 30);
        if (historyPanelRect == null)
        {
            drawHistoryPanel.Invoke(protectedPanel, new object[] { input });
            foreach (FieldInfo field in drawHistoryPanel.DeclaringType.GetFields(All))
                if (field.FieldType == typeof(Rect) && ((Rect)field.GetValue(protectedPanel)).width == 560f)
                { historyPanelRect = field; break; }
            if (historyPanelRect == null) throw new Exception("History panel rectangle was not initialized");
        }
        var panel = new Rect(panelPosition.x / scrollScale, panelPosition.y / scrollScale, 560, 340);
        historyPanelRect.SetValue(protectedPanel, panel);
        drawHistoryPanel.Invoke(protectedPanel, new object[] { input });
        var viewport = new Rect(panel.x + 18, historyPathRect.yMax + 6, 524, panel.yMax - 16 - historyPathRect.yMax - 6);
        scrollSample = new Rect(viewport.x * scrollScale, viewport.y * scrollScale,
            506 * scrollScale, viewport.height * scrollScale);
    }
    static void CapturePreview(object __instance)
    {
        if (!previewMode || Event.current.type != EventType.Repaint) return;
        Vector2 origin = ScreenPoint(new Vector2(6, 6));
        float scale = GUI.matrix.MultiplyVector(Vector3.up).magnitude;
        previewSample = new Rect(origin.x, origin.y,
            (float)T("EmojiManager").GetField("popupWidth", All).GetValue(__instance) * scale,
            (float)T("EmojiManager").GetField("popupHeight", All).GetValue(__instance) * scale);
    }
    static void DrawScrollSample()
    {
        GUI.matrix = Matrix4x4.Scale(new Vector3(scrollScale, scrollScale, 1));
        var historyStyle = new GUIStyle(GUI.skin.textArea) { font = source, fontSize = 16 };
        historyStyle.normal.textColor = Color.magenta;
        string text = string.Concat(System.Linq.Enumerable.Repeat("HISTORY 中文 😀 abcdefghijklmnopqrstuvwxyz\n", 80));
        var view = new Rect(30, 30, 250, 120);
        scrollSample = new Rect(view.x * scrollScale, view.y * scrollScale, 230 * scrollScale, view.height * scrollScale);
        float height = (float)T("EmojiHistoryView").GetMethod("Measure", All).Invoke(scrollHistory, new object[] { text, 230f, historyStyle });
        var content = new Rect(0, 0, 230, height + 8);
        Vector2 position = GUI.BeginScrollView(view, new Vector2(0, scrollOffset), content);
        try
        {
            var visible = new Rect(0, position.y, 230, view.height);
            T("EmojiHistoryView").GetMethod("Draw", All).Invoke(scrollHistory, new object[] { content, visible, historyStyle });
            historyStyle.normal.textColor = Color.cyan;
            GUI.Label(new Rect(0, position.y + 70, 230, 30), "NATIVE HISTORY", historyStyle);
        }
        finally { GUI.EndScrollView(); }
    }
    static void DrawClipSample(bool capture)
    {
        GUI.matrix = Matrix4x4.Scale(new Vector3(3, 3, 1));
        GUI.Window(723091, new Rect(0, 0, 260, 180), id => {
            if (Event.current.type != EventType.Repaint) return;
            expectedScale = GUI.matrix.MultiplyVector(Vector3.up).magnitude;
            var colorStyle = new GUIStyle(style) { fontSize = 32 };
            Color original = GUI.color; GUI.color = new Color(.25f, .5f, .75f, 1);
            try
            {
                nativeColorOrigin = ScreenPoint(new Vector2(20, 20));
                GUI.Label(new Rect(20,20,50,50), "H", colorStyle);
                customColorOrigin = ScreenPoint(new Vector2(200, 20));
                T("EmojiModGui").GetMethod("Draw", All).Invoke(null,
                    new object[] { new Rect(200,20,50,50), "H", colorStyle, false, -1, -1, -1, 0f });
            }
            finally { GUI.color = original; }
            Color tint = GUI.color; GUI.color = Color.magenta;
            clipOrigin = expectedOrigin = ScreenPoint(new Vector2(210, 100));
            verify = capture;
            try
            {
                T("EmojiModGui").GetMethod("Draw", All).Invoke(null,
                    new object[] { new Rect(0, 100, 240, 40), "H😀", clippedStyle, false, -1, -1, -1, 0f });
            }
            finally { verify = false; GUI.color = tint; }
        }, "", GUI.skin.box);
    }
}
