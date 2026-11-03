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
        Active = true; done = false; error = null; scrollMode = false;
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
        }
        finally
        {
            Active = false; scrollMode = false; harmony.Unpatch(label, HarmonyPatchType.All, harmony.Id);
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
        Vector2 actualOrigin = GUIUtility.GUIToScreenPoint(new Vector2(__3, __4));
        log("GUI_ORIGIN expected=" + expectedOrigin + ", actual=" + actualOrigin);
        check(Vector2.Distance(actualOrigin, expectedOrigin) < .02f,
            "字体分辨率变化不改变屏幕位置及分组裁剪坐标");
    }
    internal static void OnGUI()
    {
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
                // Measure in the same native group as the original renderer;
                // Unity 2017 group origins use their own clipping coordinates.
                GUI.BeginGroup(rect);
                try { expectedOrigin = GUIUtility.GUIToScreenPoint(Vector2.zero); }
                finally { GUI.EndGroup(); }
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
                GUI.BeginGroup(rect);
                try { expectedOrigin = GUIUtility.GUIToScreenPoint(Vector2.zero); }
                finally { GUI.EndGroup(); }
                T("EmojiHistoryView").GetMethod("Draw", All).Invoke(history, new object[] { rect, visible, GUIStyle.none });
                check(draws == 1, "聊天记录使用相同的屏幕像素字形绘制");
                verify = false;
            }
            clippedStyle = new GUIStyle(style) { contentOffset = new Vector2(210, 0) };
            DrawClipSample(true);
        }
        catch (Exception e) { error = e; }
        finally { verify = false; GUI.matrix = saved; done = true; }
    }
    static void DrawScrollSample()
    {
        GUI.matrix = Matrix4x4.Scale(new Vector3(scrollScale, scrollScale, 1));
        var historyStyle = new GUIStyle(GUI.skin.textArea) { font = source, fontSize = 16 };
        historyStyle.normal.textColor = Color.magenta;
        string text = string.Concat(System.Linq.Enumerable.Repeat("HISTORY 中文 😀 abcdefghijklmnopqrstuvwxyz\n", 80));
        var view = new Rect(30, 30, 250, 120);
        GUI.BeginGroup(view);
        try
        {
            Vector2 origin = GUIUtility.GUIToScreenPoint(Vector2.zero);
            scrollSample = new Rect(origin.x, origin.y, 230 * scrollScale, view.height * scrollScale);
        }
        finally { GUI.EndGroup(); }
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
                nativeColorOrigin = GUIUtility.GUIToScreenPoint(new Vector2(20, 20));
                GUI.Label(new Rect(20,20,50,50), "H", colorStyle);
                GUI.BeginGroup(new Rect(200,20,50,50));
                try { customColorOrigin = GUIUtility.GUIToScreenPoint(Vector2.zero); } finally { GUI.EndGroup(); }
                T("EmojiModGui").GetMethod("Draw", All).Invoke(null,
                    new object[] { new Rect(200,20,50,50), "H", colorStyle, false, -1, -1, -1, 0f });
            }
            finally { GUI.color = original; }
            Color tint = GUI.color; GUI.color = Color.magenta;
            GUI.BeginGroup(new Rect(0, 100, 240, 40));
            try { clipOrigin = expectedOrigin = GUIUtility.GUIToScreenPoint(new Vector2(210, 0)); }
            finally { GUI.EndGroup(); }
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
