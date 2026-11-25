using System.Collections.Generic;
using UnityEngine;

namespace YxModDll.Mod
{
    // Shared nine-slice backgrounds. Only the Mod's GUI scope receives this skin.
    internal static class RoundedUI
    {
        internal const int TextureSize = 32;
        internal const int Radius = 8;
        private static readonly Dictionary<ulong, Texture2D> textures = new Dictionary<ulong, Texture2D>();
        private static GUISkin sourceSkin, roundedSkin;
        private static GUIStyle tintedPanel;

        internal static float CornerAlpha(int x, int y)
        {
            float dx = Mathf.Max(Radius - 1 - x, x - (TextureSize - Radius), 0);
            float dy = Mathf.Max(Radius - 1 - y, y - (TextureSize - Radius), 0);
            return Mathf.Clamp01(Radius - 0.5f - Mathf.Sqrt(dx * dx + dy * dy));
        }

        internal static Texture2D Texture(byte r, byte g, byte b, byte a = 255, int arrow = 0)
        {
            ulong key = ((ulong)arrow << 32) | ((uint)r << 24) | ((uint)g << 16) | ((uint)b << 8) | a;
            if (textures.TryGetValue(key, out var cached) && cached != null) return cached;
            var texture = new Texture2D(TextureSize, TextureSize, TextureFormat.RGBA32, false)
            {
                name = "YxMod.Rounded." + key.ToString("X8"),
                hideFlags = HideFlags.HideAndDontSave,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            var pixels = new Color32[TextureSize * TextureSize];
            for (int y = 0; y < TextureSize; y++)
                for (int x = 0; x < TextureSize; x++)
                {
                    float forward = arrow == 1 ? 15.5f - x : arrow == 2 ? x - 15.5f : arrow == 3 ? 15.5f - y : y - 15.5f;
                    float side = arrow <= 2 ? y - 15.5f : x - 15.5f;
                    bool mark = arrow != 0 && forward >= -3 && forward <= 5 && Mathf.Abs(side) <= (5 - forward) * 0.65f;
                    pixels[y * TextureSize + x] = new Color32(mark ? (byte)245 : r, mark ? (byte)245 : g,
                        mark ? (byte)245 : b, (byte)Mathf.RoundToInt(a * CornerAlpha(x, y)));
                }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            textures[key] = texture;
            return texture;
        }

        private static void Background(GUIStyleState state, Texture2D texture)
        {
            state.background = texture;
        }

        private static void Style(GUIStyle style, Texture2D normal, Texture2D hover, Texture2D active)
        {
            style.border = new RectOffset(Radius, Radius, Radius, Radius);
            Background(style.normal, normal);
            Background(style.hover, hover);
            Background(style.active, active);
            Background(style.focused, hover);
            Background(style.onNormal, active);
            Background(style.onHover, active);
            Background(style.onActive, active);
            Background(style.onFocused, active);
        }

        internal static void InputStyle(GUIStyle style)
            => Style(style, Texture(45, 45, 45, 245), Texture(60, 65, 68), Texture(42, 80, 85));

        private static GUIStyle Copy(GUIStyle original, int role)
        {
            var style = new GUIStyle(original);
            switch (role)
            {
                case 0: Style(style, Texture(130, 130, 130), Texture(0, 190, 146), Texture(0, 190, 146)); break;
                case 1: Style(style, Texture(50, 50, 50, 250), Texture(50, 50, 50, 250), Texture(50, 50, 50, 250)); break;
                case 2: Style(style, Texture(90, 90, 90, 245), Texture(90, 90, 90, 245), Texture(90, 90, 90, 245)); break;
                case 3: InputStyle(style); break;
                case 4: Style(style, Texture(38, 38, 38, 210), Texture(38, 38, 38, 210), Texture(38, 38, 38, 210)); break;
                default: Style(style, Texture(150, 150, 150), Texture(0, 190, 146), Texture(0, 190, 146)); break;
            }
            return style;
        }

        private static GUIStyle ArrowButton(GUIStyle original, int direction)
        {
            var style = new GUIStyle(original);
            Style(style, Texture(130, 130, 130, 255, direction), Texture(0, 190, 146, 255, direction), Texture(0, 190, 146, 255, direction));
            return style;
        }

        internal static GUISkin Skin(GUISkin original)
        {
            if (original == roundedSkin && roundedSkin != null) return roundedSkin;
            if (original == sourceSkin && roundedSkin != null) return roundedSkin;
            if (roundedSkin != null) Object.Destroy(roundedSkin);
            sourceSkin = original;
            roundedSkin = Object.Instantiate(original);
            roundedSkin.name = "YxMod.RoundedSkin";
            roundedSkin.hideFlags = HideFlags.HideAndDontSave;
            roundedSkin.settings.cursorColor = new Color32(255, 220, 96, 255);
            roundedSkin.settings.cursorFlashSpeed = 0f;
            roundedSkin.button = Copy(original.button, 0);
            roundedSkin.box = Copy(original.box, 2);
            roundedSkin.window = Copy(original.window, 1);
            roundedSkin.textField = Copy(original.textField, 3);
            roundedSkin.textArea = Copy(original.textArea, 3);
            roundedSkin.toggle = Copy(original.toggle, 0);
            roundedSkin.horizontalSlider = Copy(original.horizontalSlider, 4);
            roundedSkin.verticalSlider = Copy(original.verticalSlider, 4);
            roundedSkin.horizontalSliderThumb = Copy(original.horizontalSliderThumb, 5);
            roundedSkin.verticalSliderThumb = Copy(original.verticalSliderThumb, 5);
            roundedSkin.horizontalScrollbar = Copy(original.horizontalScrollbar, 4);
            roundedSkin.verticalScrollbar = Copy(original.verticalScrollbar, 4);
            roundedSkin.horizontalScrollbarThumb = Copy(original.horizontalScrollbarThumb, 5);
            roundedSkin.verticalScrollbarThumb = Copy(original.verticalScrollbarThumb, 5);
            roundedSkin.horizontalScrollbarLeftButton = ArrowButton(original.horizontalScrollbarLeftButton, 1);
            roundedSkin.horizontalScrollbarRightButton = ArrowButton(original.horizontalScrollbarRightButton, 2);
            roundedSkin.verticalScrollbarUpButton = ArrowButton(original.verticalScrollbarUpButton, 3);
            roundedSkin.verticalScrollbarDownButton = ArrowButton(original.verticalScrollbarDownButton, 4);
            return roundedSkin;
        }

        internal static void Panel(ref Rect rect)
        {
            if (tintedPanel == null)
            {
                tintedPanel = new GUIStyle { border = new RectOffset(Radius, Radius, Radius, Radius) };
                tintedPanel.normal.background = Texture(255, 255, 255);
            }
            GUI.Box(rect, GUIContent.none, tintedPanel);
        }

        internal static void Release()
        {
            if (roundedSkin != null) Object.Destroy(roundedSkin);
            foreach (var texture in textures.Values) if (texture != null) Object.Destroy(texture);
            textures.Clear();
            sourceSkin = roundedSkin = null;
            tintedPanel = null;
        }
    }
}
