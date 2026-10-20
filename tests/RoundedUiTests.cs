using System;
using System.IO;
using System.Linq;
using UnityEngine;
using YxModDll.Mod;

// Production theme code against engine doubles: tests texture pixels/cache and
// skin ownership/layout without requiring a running Unity native player.
public static class RoundedUiTests
{
    private static int checks;
    private static void Check(bool condition, string name) { if (!condition) throw new Exception(name); checks++; }
    private static void Export(string directory, string name, Texture2D texture)
    {
        byte[] bytes = texture.Pixels.SelectMany(c => new[] { c.r, c.g, c.b, c.a }).ToArray();
        File.WriteAllBytes(Path.Combine(directory, name + ".rgba"), bytes);
    }

    public static int Main(string[] args)
    {
        try
        {
            var texture = RoundedUI.Texture(100, 110, 120, 213);
            var pixels = texture.Pixels;
            Check(pixels[0].a == 0 && pixels[31].a == 0 && pixels[992].a == 0 && pixels[1023].a == 0, "all corners transparent");
            Check(pixels[16 * 32 + 16].a == 213, "center preserves panel opacity");
            Check(pixels.All(p => p.r == 100 && p.g == 110 && p.b == 120 && p.a <= 213), "RGB unchanged, alpha never exceeds input");
            Check(pixels.Any(p => p.a > 0 && p.a < 213), "anti-aliased corner edges");
            for (int y = 0; y < 32; y++) for (int x = 0; x < 32; x++)
                Check(pixels[y * 32 + x].a == pixels[y * 32 + 31 - x].a && pixels[y * 32 + x].a == pixels[(31 - y) * 32 + x].a, "symmetric corners");
            Check(ReferenceEquals(texture, RoundedUI.Texture(100, 110, 120, 213)), "same color reuses texture");
            Check(!ReferenceEquals(texture, RoundedUI.Texture(100, 110, 120, 214)), "different opacity has independent texture");
            Check(texture.wrapMode == TextureWrapMode.Clamp && texture.filterMode == FilterMode.Bilinear && !texture.isReadable, "clamped filtered texture releases CPU pixels");

            var original = new GUISkin();
            original.button.fontSize = 23;
            original.button.fixedWidth = 127;
            original.button.fixedHeight = 39;
            original.button.font = "test-font";
            original.button.padding = new RectOffset(7, 8, 9, 10);
            original.button.normal.textColor = new Color32(12, 34, 56, 255);
            var originalBackground = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            original.button.normal.background = originalBackground;
            var themed = RoundedUI.Skin(original);
            Check(!ReferenceEquals(themed, original), "game skin is cloned");
            Check(ReferenceEquals(original.button.normal.background, originalBackground) && original.button.border.left == 0, "original game style stays untouched");
            Check(themed.button.fontSize == 23 && themed.button.fixedWidth == 127 && themed.button.fixedHeight == 39
                && themed.button.font == "test-font" && themed.button.padding.left == 7 && themed.button.padding.bottom == 10, "text metrics and control geometry preserved");
            Check(themed.button.normal.textColor.r == 12 && themed.button.normal.textColor.g == 34, "text colors preserved");
            foreach (string name in new[] { "button", "box", "window", "textField", "textArea", "toggle", "horizontalSlider", "verticalSlider",
                "horizontalSliderThumb", "verticalSliderThumb", "horizontalScrollbar", "verticalScrollbar", "horizontalScrollbarThumb", "verticalScrollbarThumb",
                "horizontalScrollbarLeftButton", "horizontalScrollbarRightButton", "verticalScrollbarUpButton", "verticalScrollbarDownButton" })
            {
                var style = (GUIStyle)typeof(GUISkin).GetField(name).GetValue(themed);
                Check(style.border.left == RoundedUI.Radius && style.border.top == RoundedUI.Radius, name + " has nine-slice border");
                foreach (string state in new[] { "normal", "hover", "active", "focused", "onNormal", "onHover", "onActive", "onFocused" })
                {
                    var background = ((GUIStyleState)typeof(GUIStyle).GetField(state).GetValue(style)).background;
                    Check(background != null && background.width == 32 && background.Pixels[0].a == 0, name + "." + state + " rounded");
                }
            }
            Check(!ReferenceEquals(themed.button.normal.background, themed.button.onNormal.background), "selected controls retain distinct highlight");
            var left = themed.horizontalScrollbarLeftButton.normal.background.Pixels;
            var right = themed.horizontalScrollbarRightButton.normal.background.Pixels;
            Check(left.Any(p => p.r == 245), "scrollbar arrow glyph retained");
            for (int y = 0; y < 32; y++) for (int x = 0; x < 32; x++)
                Check(left[y * 32 + x].r == right[y * 32 + 31 - x].r, "left and right arrows mirrored");
            int allocated = Texture2D.Allocations, cloned = UnityEngine.Object.Clones;
            for (int i = 0; i < 1000; i++)
            {
                Check(ReferenceEquals(themed, RoundedUI.Skin(original)), "cached theme reuse");
                Check(ReferenceEquals(themed, RoundedUI.Skin(themed)), "nested GUI scope reuse");
            }
            Check(allocated == Texture2D.Allocations && cloned == UnityEngine.Object.Clones, "no per-frame texture/skin allocation");
            var rect = new Rect(); RoundedUI.Panel(ref rect);
            Check(GUI.LastBox.normal.background.Pixels[16 * 32 + 16].r == 255, "tinted panels use white rounded mask");

            if (args.Length > 0 && !string.IsNullOrEmpty(args[0]))
            {
                Directory.CreateDirectory(args[0]);
                Export(args[0], "window", themed.window.normal.background);
                Export(args[0], "panel", themed.box.normal.background);
                Export(args[0], "button", themed.button.normal.background);
                Export(args[0], "selected", themed.button.onNormal.background);
                Export(args[0], "input", themed.textField.normal.background);
                Export(args[0], "lightpanel", RoundedUI.Texture(110, 110, 110));
                Export(args[0], "close", RoundedUI.Texture(234, 132, 123));
            }
            RoundedUI.Release();
            Check(texture == null && themed == null, "owned textures and skin released");
            Check(original != null && originalBackground != null, "original game resources remain valid");
            Console.WriteLine("PASS: " + checks + " rounded-UI checks (pixels, state coverage, original skin isolation, layout and resource reuse)");
            return 0;
        }
        catch (Exception error) { Console.WriteLine(error); return 1; }
    }
}

namespace UnityEngine
{
    public class Object
    {
        public string name; public HideFlags hideFlags; private bool destroyed;
        public static int Clones;
        public static void Destroy(Object obj) { if (!ReferenceEquals(obj, null)) obj.destroyed = true; }
        public static T Instantiate<T>(T obj) where T : Object { Clones++; return (T)obj.MemberwiseClone(); }
        public static bool operator ==(Object a, Object b) => (ReferenceEquals(a, null) || a.destroyed) ? ReferenceEquals(b, null) || b.destroyed : ReferenceEquals(a, b);
        public static bool operator !=(Object a, Object b) => !(a == b);
        public override bool Equals(object obj) => this == obj as Object;
        public override int GetHashCode() => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(this);
    }
    public enum HideFlags { HideAndDontSave }
    public enum TextureWrapMode { Clamp }
    public enum FilterMode { Bilinear }
    public enum TextureFormat { RGBA32 }
    public struct Color32 { public byte r, g, b, a; public Color32(byte r, byte g, byte b, byte a) { this.r = r; this.g = g; this.b = b; this.a = a; } }
    public struct Rect { }
    public class Texture2D : Object
    {
        public static int Allocations;
        public int width, height; public Color32[] Pixels; public bool isReadable = true;
        public TextureWrapMode wrapMode; public FilterMode filterMode;
        public Texture2D(int w, int h, TextureFormat format, bool mipmap) { width = w; height = h; Allocations++; }
        public void SetPixels32(Color32[] colors) { Pixels = (Color32[])colors.Clone(); }
        public void Apply(bool updateMipmaps, bool makeNoLongerReadable) { isReadable = !makeNoLongerReadable; }
    }
    public class RectOffset
    {
        public int left, right, top, bottom;
        public RectOffset(int l, int r, int t, int b) { left = l; right = r; top = t; bottom = b; }
    }
    public class GUIStyleState { public Texture2D background; public Color32 textColor; }
    public class GUIStyle
    {
        public int fontSize; public string font; public float fixedWidth, fixedHeight;
        public RectOffset border = new RectOffset(0, 0, 0, 0), padding = new RectOffset(0, 0, 0, 0);
        public GUIStyleState normal = new GUIStyleState(), hover = new GUIStyleState(), active = new GUIStyleState(), focused = new GUIStyleState(),
            onNormal = new GUIStyleState(), onHover = new GUIStyleState(), onActive = new GUIStyleState(), onFocused = new GUIStyleState();
        public GUIStyle() { }
        public GUIStyle(GUIStyle other)
        {
            fontSize = other.fontSize; font = other.font; fixedWidth = other.fixedWidth; fixedHeight = other.fixedHeight;
            border = new RectOffset(other.border.left, other.border.right, other.border.top, other.border.bottom);
            padding = new RectOffset(other.padding.left, other.padding.right, other.padding.top, other.padding.bottom);
            foreach (var field in typeof(GUIStyle).GetFields().Where(f => f.FieldType == typeof(GUIStyleState)))
            { var state = (GUIStyleState)field.GetValue(other); field.SetValue(this, new GUIStyleState { background = state.background, textColor = state.textColor }); }
        }
    }
    public class GUISkin : Object
    {
        public GUIStyle button = new GUIStyle(), box = new GUIStyle(), window = new GUIStyle(), textField = new GUIStyle(), textArea = new GUIStyle(), toggle = new GUIStyle(),
            horizontalSlider = new GUIStyle(), verticalSlider = new GUIStyle(), horizontalSliderThumb = new GUIStyle(), verticalSliderThumb = new GUIStyle(),
            horizontalScrollbar = new GUIStyle(), verticalScrollbar = new GUIStyle(), horizontalScrollbarThumb = new GUIStyle(), verticalScrollbarThumb = new GUIStyle(),
            horizontalScrollbarLeftButton = new GUIStyle(), horizontalScrollbarRightButton = new GUIStyle(), verticalScrollbarUpButton = new GUIStyle(), verticalScrollbarDownButton = new GUIStyle();
    }
    public class GUIContent { public static readonly GUIContent none = new GUIContent(); }
    public static class GUI { public static GUIStyle LastBox; public static void Box(Rect rect, GUIContent text, GUIStyle style) { LastBox = style; } }
    public static class Mathf
    {
        public static float Max(params float[] numbers) => numbers.Max();
        public static float Clamp01(float value) => Math.Max(0, Math.Min(1, value));
        public static float Sqrt(float value) => (float)Math.Sqrt(value);
        public static float Abs(float value) => Math.Abs(value);
        public static int RoundToInt(float value) => (int)Math.Round(value);
    }
}
