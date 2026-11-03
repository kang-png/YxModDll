using System;
using UnityEngine;

namespace YxModDll.Mod.Emoji
{
    // IMGUI shell stays intact; selection and glyph placement use the same
    // source-indexed layout as the uGUI chat and its input field.
    [System.Reflection.Obfuscation(Exclude = true, Feature = "renaming,hidemethods", ApplyToMembers = true)]
    internal sealed class EmojiHistoryView
    {
        internal static bool HasFocus { get; private set; }
        private EmojiLayout layout;
        private string source;
        private float width;
        private int size;
        private Font font;
        private int fontRevision;
        private float rasterScale;
        private int anchor, focus;
        private static int focusedControl;

        internal static void ClearFocus()
        {
            if (GUIUtility.keyboardControl == focusedControl) GUIUtility.keyboardControl = 0;
            if (GUIUtility.hotControl == focusedControl) GUIUtility.hotControl = 0;
            focusedControl = 0; HasFocus = false;
        }

        internal float Measure(string text, float available, GUIStyle style)
        {
            Font currentFont = style.font != null ? style.font : GUI.skin.font;
            if (currentFont == null) currentFont = Resources.GetBuiltinResource<Font>("Arial.ttf");
            currentFont = EmojiFont.Rendering(currentFont);
            int currentSize = style.fontSize > 0 ? style.fontSize : 16;
            float scale = EmojiFont.GuiRasterScale(currentFont);
            if (layout == null || source != text || width != available || size != currentSize || font != currentFont || rasterScale != scale || fontRevision != EmojiFont.Revision)
            {
                source = text; width = available; size = currentSize; font = currentFont;
                rasterScale = scale;
                Color c = style.normal.textColor;
                var initial = new EmojiStyle { Size = size, Color = EmojiFont.ColorValue(c.r, c.g, c.b, c.a) };
                layout = EmojiLayout.Build(text, initial, available, true, false,
                    (value, s) => EmojiFont.Measure(font, value, s, scale), units => EmojiFont.Prime(font, units, scale));
                fontRevision = EmojiFont.Revision;
                anchor = EmojiUnicode.Floor(text, anchor); focus = EmojiUnicode.Floor(text, focus);
            }
            return layout.Height;
        }

        internal void Draw(ref Rect rect, ref Rect visible, GUIStyle background)
        {
            int control = GUIUtility.GetControlID("YxEmojiHistory".GetHashCode(), FocusType.Keyboard, rect);
            Event e = Event.current;
            bool inViewport = e.mousePosition.x >= rect.x + visible.x && e.mousePosition.x < rect.x + visible.xMax &&
                e.mousePosition.y >= rect.y + visible.y && e.mousePosition.y < rect.y + visible.yMax;
            if (e.type == EventType.MouseDown && e.button == 0 && rect.Contains(e.mousePosition) && inViewport)
            {
                GUIUtility.keyboardControl = focusedControl = control;
                GUIUtility.hotControl = control; HasFocus = true;
                int hit = layout.Hit(e.mousePosition.x - rect.x, e.mousePosition.y - rect.y);
                if (!e.shift) anchor = hit;
                focus = hit; e.Use();
            }
            if (e.type == EventType.MouseDrag && GUIUtility.hotControl == control)
            {
                focus = layout.Hit(e.mousePosition.x - rect.x, e.mousePosition.y - rect.y); e.Use();
            }
            if (e.type == EventType.MouseUp && GUIUtility.hotControl == control)
            { GUIUtility.hotControl = 0; e.Use(); }
            if (e.type == EventType.KeyDown && GUIUtility.keyboardControl == control)
            {
                bool modifier = e.control || e.command;
                if (modifier && e.keyCode == KeyCode.A) { anchor = 0; focus = source.Length; e.Use(); }
                else if (modifier && e.keyCode == KeyCode.C)
                {
                    GUIUtility.systemCopyBuffer = source.Substring(Math.Min(anchor, focus), Math.Abs(anchor - focus)); e.Use();
                }
                else if (e.keyCode == KeyCode.LeftArrow || e.keyCode == KeyCode.RightArrow || e.keyCode == KeyCode.Home || e.keyCode == KeyCode.End)
                {
                    if (e.keyCode == KeyCode.Home) focus = 0;
                    else if (e.keyCode == KeyCode.End) focus = source.Length;
                    else focus = e.keyCode == KeyCode.LeftArrow ? EmojiUnicode.Previous(source, focus) : EmojiUnicode.Next(source, focus);
                    if (!e.shift) anchor = focus;
                    e.Use();
                }
            }
            if (e.type != EventType.Repaint) return;
            GUI.Box(rect, GUIContent.none, background);
            int first = Math.Min(anchor, focus), last = Math.Max(anchor, focus);
            Color original = GUI.color;
            // Unity's GUIToScreenPoint scales the content position before the
            // scroll offset. Rebase to the viewport so glyphs, emoji and selection
            // share native GUI clipping at every UI scale and scroll position.
            GUI.BeginGroup(new Rect(rect.x + visible.x, rect.y + visible.y, visible.width, visible.height));
            try
            {
                // Only visible rows are drawn, even when the history has 200 lines.
                if (HasFocus) foreach (var u in layout.Units)
                {
                    if (u.Newline || u.Y + u.Height < visible.y || u.Y > visible.yMax || u.Start >= last || u.Start + u.Length <= first) continue;
                    GUI.color = new Color(.2f, .45f, .8f, .55f);
                    GUI.DrawTexture(new Rect(u.X - visible.x, u.Y - visible.y, u.Width, u.Height), Texture2D.whiteTexture);
                }
                GUI.color = original;
                for (int index = 0; index < layout.Units.Count; index++)
                {
                    var u = layout.Units[index];
                    if (u.Newline || u.Y + u.Height < visible.y || u.Y > visible.yMax) continue;
                    Rect cell = new Rect(u.X - visible.x, u.Y - visible.y, u.Width, u.Height);
                    if (u.Image != null)
                    {
                        var imageRect = new Rect(cell.x, cell.y + u.Baseline - u.Style.Size * .9f, u.Style.Size, u.Style.Size);
                        var uv = new Rect(u.Image.X / 2048f, 1 - (u.Image.Y + 72) / 2048f, 72 / 2048f, 72 / 2048f);
                        GUI.color = new Color(1, 1, 1, original.a * ((byte)u.Style.Color / 255f));
                        GUI.DrawTextureWithTexCoords(imageRect, EmojiAtlas.Get(u.Image.Page), uv);
                        GUI.color = original;
                    }
                    else
                    {
                        Color tint = EmojiFont.Color(u.Style.Color);
                        GUI.color = new Color(original.r * tint.r, original.g * tint.g, original.b * tint.b, original.a * tint.a);
                        EmojiFont.DrawGui(font, layout.Units, ref index, cell.x, cell.y);
                        GUI.color = original;
                    }
                }
            }
            finally { GUI.color = original; GUI.EndGroup(); }
        }
    }
}
