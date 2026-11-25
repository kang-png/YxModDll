using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace YxModDll.Mod.Emoji
{
    // Patches Unity's common IMGUI entrypoints, gated by YxMod's own GUI scope.
    // Native backgrounds, control IDs, click handling and tooltips stay native.
    // Unity 2017 Mono cannot safely tail-call its Rect/Vector interop methods
    // through Reactor's dynamic proxies. Other protection features stay active.
    [Obfuscation(Exclude = true, Feature = "renaming,hidemethods", ApplyToMembers = true)]
    internal static class EmojiModGui
    {
        private static bool installed, drawing, global;
        private static int depth;
        private static readonly ConditionalWeakTable<object, WordWrapContext> wordWrapEntries = new ConditionalWeakTable<object, WordWrapContext>();
        private sealed class WordWrapContext
        {
            internal Matrix4x4 Matrix;
            internal GUISkin Skin;
        }
        private static readonly Dictionary<string, bool> emojiCache = new Dictionary<string, bool>();
        private const int MaxLayoutEntries = 256, MaxLayoutUnits = 8192;
        private static readonly Dictionary<LayoutKey, EmojiLayout> layouts = new Dictionary<LayoutKey, EmojiLayout>();
        private static readonly Queue<LayoutKey> layoutOrder = new Queue<LayoutKey>();
        private static int layoutUnits;
        private struct LayoutKey : IEquatable<LayoutKey>
        {
            internal string Text;
            internal Font Font;
            internal float Width, Scale;
            internal int Size;
            internal uint Color;
            internal bool Bold, Italic, Wrap, Rich;
            public bool Equals(LayoutKey other) => Text == other.Text && ReferenceEquals(Font, other.Font)
                && Width == other.Width && Scale == other.Scale && Size == other.Size && Color == other.Color
                && Bold == other.Bold && Italic == other.Italic && Wrap == other.Wrap && Rich == other.Rich;
            public override bool Equals(object obj) => obj is LayoutKey && Equals((LayoutKey)obj);
            public override int GetHashCode()
            {
                unchecked
                {
                    int hash = Text.GetHashCode();
                    hash = hash * 397 ^ Font.GetHashCode(); hash = hash * 397 ^ Width.GetHashCode();
                    hash = hash * 397 ^ Scale.GetHashCode(); hash = hash * 397 ^ Size;
                    hash = hash * 397 ^ (int)Color;
                    return hash * 397 ^ (Bold ? 1 : 0) ^ (Italic ? 2 : 0) ^ (Wrap ? 4 : 0) ^ (Rich ? 8 : 0);
                }
            }
        }
        internal static void ClearLayoutCache()
        { layouts.Clear(); layoutOrder.Clear(); layoutUnits = 0; }
        internal static int DrawCount;
        internal static int WindowRepaints;
        internal sealed class DrawState
        {
            internal Rect Position;
            internal string Text;
            internal GUIStyle Style;
            internal bool On;
        }

        internal static void Enter() { Install(); depth++; }
        internal static void EnableGlobal() { Install(); global = true; }
        internal static void Exit() { depth = Math.Max(0, depth - 1); }
        internal static void Install()
        {
            if (installed) return;
            var harmony = new Harmony("YxMod.EmojiModGui");
            foreach (string name in new[] { "Label", "Box", "Button", "RepeatButton" })
                harmony.Patch(AccessTools.Method(typeof(GUI), name, new[] { typeof(Rect), typeof(GUIContent), typeof(GUIStyle) }),
                    new HarmonyMethod(typeof(EmojiModGui), nameof(DrawPrefix)), new HarmonyMethod(typeof(EmojiModGui), nameof(DrawPostfix)));
            harmony.Patch(AccessTools.Method(typeof(GUI), "Toggle", new[] { typeof(Rect), typeof(bool), typeof(GUIContent), typeof(GUIStyle) }),
                new HarmonyMethod(typeof(EmojiModGui), nameof(TogglePrefix)), new HarmonyMethod(typeof(EmojiModGui), nameof(DrawPostfix)));
            harmony.Patch(AccessTools.Method(typeof(GUIStyle), "Draw", new[] { typeof(Rect), typeof(GUIContent), typeof(bool), typeof(bool), typeof(bool), typeof(bool) }),
                new HarmonyMethod(typeof(EmojiModGui), nameof(StyleDrawPrefix)), new HarmonyMethod(typeof(EmojiModGui), nameof(DrawPostfix)));
            harmony.Patch(AccessTools.Method(typeof(GUIStyle), "Draw", new[] { typeof(Rect), typeof(GUIContent), typeof(int), typeof(bool) }),
                new HarmonyMethod(typeof(EmojiModGui), nameof(ControlDrawPrefix)), new HarmonyMethod(typeof(EmojiModGui), nameof(DrawPostfix)));
            harmony.Patch(AccessTools.Method(typeof(GUIStyle), "CalcSize", new[] { typeof(GUIContent) }), new HarmonyMethod(typeof(EmojiModGui), nameof(SizePrefix)));
            harmony.Patch(AccessTools.Method(typeof(GUIStyle), "CalcHeight", new[] { typeof(GUIContent), typeof(float) }), new HarmonyMethod(typeof(EmojiModGui), nameof(HeightPrefix)));
            harmony.Patch(AccessTools.Method(typeof(GUIStyle), "CalcMinMaxWidth"), new HarmonyMethod(typeof(EmojiModGui), nameof(MinMaxPrefix)));
            harmony.Patch(AccessTools.Method(typeof(GUIStyle), "CalcSizeWithConstraints"), new HarmonyMethod(typeof(EmojiModGui), nameof(ConstraintsPrefix)));
            // GUILayout measures wrapped entries after OnGUI has left our scope.
            // Remember each entry's origin so measurement uses the same glyphs as painting.
            Type wordWrapSizer = typeof(GUI).Assembly.GetType("UnityEngine.GUIWordWrapSizer");
            harmony.Patch(AccessTools.Constructor(wordWrapSizer, new[] { typeof(GUIStyle), typeof(GUIContent), typeof(GUILayoutOption[]) }),
                postfix: new HarmonyMethod(typeof(EmojiModGui), nameof(WordWrapCreated)));
            foreach (string name in new[] { "CalcWidth", "CalcHeight" })
                harmony.Patch(AccessTools.Method(wordWrapSizer, name),
                    new HarmonyMethod(typeof(EmojiModGui), nameof(WordWrapBegin)), new HarmonyMethod(typeof(EmojiModGui), nameof(WordWrapEnd)));
            harmony.Patch(AccessTools.Method(typeof(GUI), "DoWindow"),
                new HarmonyMethod(typeof(EmojiModGui), nameof(WindowPrefix)));
            harmony.Patch(AccessTools.Method(typeof(GUI), "DoTextField", new[] { typeof(Rect), typeof(int), typeof(GUIContent), typeof(bool), typeof(int), typeof(GUIStyle), typeof(string), typeof(char) }),
                new HarmonyMethod(typeof(EmojiModGui), nameof(TextFieldPrefix)));
            harmony.Patch(AccessTools.Method(typeof(TextEditor), "DrawCursor", new[] { typeof(string) }),
                new HarmonyMethod(typeof(EmojiModGui), nameof(NativeCursorPrefix)));
            harmony.Patch(AccessTools.Method(typeof(GUIStyle), "GetCursorPixelPosition", new[] { typeof(Rect), typeof(GUIContent), typeof(int) }),
                new HarmonyMethod(typeof(EmojiModGui), nameof(CursorPositionPrefix)));
            harmony.Patch(AccessTools.Method(typeof(GUIStyle), "GetCursorStringIndex", new[] { typeof(Rect), typeof(GUIContent), typeof(Vector2) }),
                new HarmonyMethod(typeof(EmojiModGui), nameof(CursorIndexPrefix)));
            installed = true;
        }

        private static void WordWrapCreated(object __instance)
        {
            if (depth > 0) wordWrapEntries.Add(__instance, new WordWrapContext { Matrix = GUI.matrix, Skin = GUI.skin });
        }
        private static void WordWrapBegin(object __instance, out WordWrapContext __state)
        {
            WordWrapContext context;
            __state = null;
            if (!wordWrapEntries.TryGetValue(__instance, out context)) return;
            __state = new WordWrapContext { Matrix = GUI.matrix, Skin = GUI.skin };
            GUI.matrix = context.Matrix;
            GUI.skin = context.Skin;
            depth++;
        }
        private static void WordWrapEnd(WordWrapContext __state)
        {
            if (__state == null) return;
            depth--;
            GUI.matrix = __state.Matrix;
            GUI.skin = __state.Skin;
        }

        internal static bool ContainsEmoji(string value)
        {
            if (string.IsNullOrEmpty(value)) return false;
            bool candidate = false;
            for (int i = 0; i < value.Length; i++)
                if (value[i] >= '\u2300' || value[i] == '\u00A9' || value[i] == '\u00AE') { candidate = true; break; }
            if (!candidate) return false;
            bool found;
            if (emojiCache.TryGetValue(value, out found)) return found;
            found = EmojiNameTags.HasEmoji(value);
            if (emojiCache.Count >= 512) emojiCache.Clear();
            emojiCache.Add(value, found); return found;
        }
        private static bool Applies(GUIContent content)
        {
            // Every Mod label uses the chat renderer's final-pixel glyphs.
            // Outside our scope, only the existing emoji integration applies.
            return !drawing && content != null && !string.IsNullOrEmpty(content.text)
                && (depth > 0 || global && ContainsEmoji(content.text));
        }

        private static DrawState Prepare(ref Rect position, ref GUIContent content, GUIStyle style, bool on)
        {
            if (!Applies(content) || style.imagePosition == ImagePosition.ImageOnly) return null;
            // A window body can repaint after every other control. Warm its
            // glyphs on Layout so a late font rebuild cannot invalidate those
            // controls' already submitted UVs.
            if (Event.current.type == EventType.Layout)
                Layout(content.text, style, Math.Max(1, position.width - style.padding.horizontal), style.wordWrap, style.richText, on, ref position);
            if (Event.current.type != EventType.Repaint) return null;
            var state = new DrawState { Position = position, Text = content.text, Style = style, On = on };
            content = new GUIContent(string.Empty, content.image, content.tooltip);
            return state;
        }
        private static void DrawPrefix(ref Rect __0, ref GUIContent __1, GUIStyle __2, out DrawState __state)
        { __state = Prepare(ref __0, ref __1, __2, false); }
        private static void TogglePrefix(ref Rect __0, bool __1, ref GUIContent __2, GUIStyle __3, out DrawState __state)
        { __state = Prepare(ref __0, ref __2, __3, __1); }
        private static void StyleDrawPrefix(GUIStyle __instance, ref Rect __0, ref GUIContent __1, bool __4, out DrawState __state)
        { __state = Prepare(ref __0, ref __1, __instance, __4); }
        private static void ControlDrawPrefix(GUIStyle __instance, ref Rect __0, ref GUIContent __1, bool __3, out DrawState __state)
        { __state = Prepare(ref __0, ref __1, __instance, __3); }
        private static void DrawPostfix(DrawState __state)
        {
            if (__state == null) return;
            Draw(ref __state.Position, __state.Text, __state.Style, __state.On, -1, -1, -1, 0);
            DrawCount++;
        }
        private static void WindowPrefix(ref Rect __1, ref GUI.WindowFunction __2, ref GUIContent __3, GUIStyle __4)
        {
            if ((!global && depth == 0) || drawing) return;
            string title = Applies(__3) ? __3.text : null;
            var headerStyle = new GUIStyle(__4) { padding = new RectOffset(__4.padding.left, __4.padding.right, 0, 0),
                alignment = TextAnchor.MiddleCenter, wordWrap = false, contentOffset = Vector2.zero };
            float height = Math.Max((headerStyle.fontSize > 0 ? headerStyle.fontSize : 16) * 1.25f, __4.padding.top);
            float width = __1.width;
            // Native window callbacks repaint after the surrounding OnGUI has
            // finished. Request their font glyphs during Layout as well, before
            // any of the surrounding controls submit texture coordinates.
            Rect header = new Rect(0, 0, width, height);
            if (title != null) Layout(title, headerStyle, width, false, headerStyle.richText, false, ref header);
            GUI.WindowFunction body = __2;
            __2 = id =>
            {
                depth++;
                try
                {
                    if (title != null && Event.current.type == EventType.Repaint)
                    {
                        WindowRepaints++;
                        Rect rect = new Rect(0, 0, width, height);
                        Draw(ref rect, title, headerStyle, false, -1, -1, -1, 0);
                        DrawCount++;
                    }
                    body(id);
                }
                finally { depth = Math.Max(0, depth - 1); }
            };
            if (title != null) __3 = new GUIContent(string.Empty, __3.image, __3.tooltip);
        }

        private static EmojiStyle Initial(GUIStyle style, bool rich, bool on, ref Rect position)
        {
            bool hover = position.Contains(Event.current.mousePosition);
            bool active = hover && GUIUtility.hotControl != 0;
            GUIStyleState state = on ? (active ? style.onActive : hover ? style.onHover : style.onNormal) :
                active ? style.active : hover ? style.hover : style.normal;
            Color color = state.textColor;
            int size = style.fontSize > 0 ? style.fontSize : style.font != null && style.font.fontSize > 0 ? style.font.fontSize : 16;
            return new EmojiStyle { Size = size, Color = EmojiFont.ColorValue(color.r, color.g, color.b, color.a),
                Bold = style.fontStyle == FontStyle.Bold || style.fontStyle == FontStyle.BoldAndItalic,
                Italic = style.fontStyle == FontStyle.Italic || style.fontStyle == FontStyle.BoldAndItalic };
        }

        internal static EmojiLayout Layout(string text, GUIStyle style, float width, bool wrap, bool rich, bool on, ref Rect position)
        {
            var initial = Initial(style, rich, on, ref position);
            Font font = ResolveFont(style);
            float scale = EmojiFont.GuiRasterScale(font);
            var key = new LayoutKey { Text = text ?? string.Empty, Font = font, Width = wrap ? Math.Max(1, width) : float.MaxValue,
                Scale = scale, Size = initial.Size, Color = initial.Color, Bold = initial.Bold, Italic = initial.Italic, Wrap = wrap, Rich = rich };
            EmojiLayout layout;
            if (layouts.TryGetValue(key, out layout))
            {
                // Layouts contain metrics, never atlas UVs. Keep cached glyphs alive
                // after a dynamic font rebuild; painting still reads current UVs.
                EmojiFont.Prime(font, layout.Units, scale);
                return layout;
            }
            layout = EmojiLayout.Build(key.Text, initial, key.Width, wrap, rich, (value, s) => EmojiFont.Measure(font, value, s, scale), units => EmojiFont.Prime(font, units, scale));
            if (key.Text.Length <= 1024 && layout.Units.Count <= MaxLayoutUnits)
            {
                while (layouts.Count >= MaxLayoutEntries || layoutUnits + layout.Units.Count > MaxLayoutUnits)
                {
                    LayoutKey oldest = layoutOrder.Dequeue();
                    layoutUnits -= layouts[oldest].Units.Count; layouts.Remove(oldest);
                }
                layouts.Add(key, layout); layoutOrder.Enqueue(key); layoutUnits += layout.Units.Count;
            }
            return layout;
        }
        private static Font ResolveFont(GUIStyle style)
        {
            Font font = style.font != null ? style.font : GUI.skin.font;
            return EmojiFont.Rendering(font != null ? font : Resources.GetBuiltinResource<Font>("Arial.ttf"));
        }
        private static bool SizePrefix(GUIStyle __instance, GUIContent __0, ref Vector2 __result)
        {
            if (!Applies(__0)) return true;
            Rect position = new Rect();
            var layout = Layout(__0.text, __instance, float.MaxValue, false, __instance.richText, false, ref position);
            __result = new Vector2(layout.Width + __instance.padding.horizontal, layout.Height + __instance.padding.vertical);
            return false;
        }
        private static bool HeightPrefix(GUIStyle __instance, GUIContent __0, float __1, ref float __result)
        {
            if (!Applies(__0)) return true;
            Rect position = new Rect();
            __result = Layout(__0.text, __instance, __1 - __instance.padding.horizontal, __instance.wordWrap, __instance.richText, false, ref position).Height + __instance.padding.vertical;
            return false;
        }
        private static bool MinMaxPrefix(GUIStyle __instance, GUIContent __0, ref float __1, ref float __2)
        {
            if (!Applies(__0)) return true;
            Rect position = new Rect();
            var layout = Layout(__0.text, __instance, float.MaxValue, false, __instance.richText, false, ref position);
            float minimum = 0;
            foreach (var unit in layout.Units) minimum = Math.Max(minimum, unit.Width);
            __1 = minimum + __instance.padding.horizontal; __2 = layout.Width + __instance.padding.horizontal;
            return false;
        }
        private static bool ConstraintsPrefix(GUIStyle __instance, GUIContent __0, ref Vector2 __1, ref Vector2 __result)
        {
            if (!Applies(__0)) return true;
            Rect position = new Rect();
            float width = __1.x > 0 ? __1.x - __instance.padding.horizontal : float.MaxValue;
            var layout = Layout(__0.text, __instance, width, __instance.wordWrap, __instance.richText, false, ref position);
            __result = new Vector2(layout.Width + __instance.padding.horizontal, layout.Height + __instance.padding.vertical);
            return false;
        }

        // Text is clipped to the native content rectangle. Draw calls below are
        // guarded, so they cannot recursively enter the patched GUI methods.
        internal static void Draw(ref Rect position, string text, GUIStyle style, bool on, int selectionFirst, int selectionLast, int caret, float scroll)
        { DrawText(ref position, text, style, on, selectionFirst, selectionLast, caret, scroll, 0); }

        private static void DrawText(ref Rect position, string text, GUIStyle style, bool on, int selectionFirst, int selectionLast, int caret, float scroll, float scrollY)
        {
            bool previous = drawing; drawing = true;
            Color original = GUI.color;
            Rect inner = style.padding.Remove(position);
            try
            {
                var layout = Layout(text, style, inner.width, style.wordWrap, selectionFirst < 0 && style.richText, on, ref position);
                int vertical = (int)style.alignment / 3, horizontal = (int)style.alignment % 3;
                float top = VerticalOffset(layout, style, inner.height);
                Font font = ResolveFont(style);
                // Repaint-only clipping must not consume a control ID used by later inputs.
                GUI.BeginClip(inner);
                try
                {
                    if (selectionFirst >= 0) foreach (var unit in layout.Units)
                    {
                        if (unit.Newline || unit.Start >= selectionLast || unit.Start + unit.Length <= selectionFirst) continue;
                        float left = Math.Max(0, inner.width - layout.Lines[unit.Line].Width) * (horizontal == 1 ? .5f : horizontal == 2 ? 1 : 0);
                        GUI.color = GUI.skin.settings.selectionColor;
                        GUI.DrawTexture(new Rect(unit.X + left + style.contentOffset.x - scroll, unit.Y + top + style.contentOffset.y - scrollY, unit.Width, unit.Height), Texture2D.whiteTexture);
                    }
                    for (int index = 0; index < layout.Units.Count; index++)
                    {
                        var unit = layout.Units[index];
                        if (unit.Newline) continue;
                        float left = Math.Max(0, inner.width - layout.Lines[unit.Line].Width) * (horizontal == 1 ? .5f : horizontal == 2 ? 1 : 0);
                        float x = unit.X + left + style.contentOffset.x - scroll, y = unit.Y + top + style.contentOffset.y - scrollY;
                        if (x + unit.Width < 0 || x > inner.width || y + unit.Height < 0 || y > inner.height) continue;
                        if (unit.Image != null)
                        {
                            GUI.color = new Color(1, 1, 1, original.a * ((byte)unit.Style.Color / 255f) * (GUI.enabled ? 1 : .5f));
                            GUI.DrawTextureWithTexCoords(new Rect(x, y + unit.Baseline - unit.Style.Size * .9f, unit.Style.Size, unit.Style.Size),
                                EmojiAtlas.Get(unit.Image.Page), new Rect(unit.Image.X / 2048f, 1 - (unit.Image.Y + 72) / 2048f, 72 / 2048f, 72 / 2048f));
                        }
                        else
                        {
                            GUI.color = original;
                            EmojiFont.DrawGui(font, layout.Units, ref index, x, y);
                        }
                    }
                    if (caret >= 0) DrawCaret(layout, style, inner, caret, scroll, scrollY);
                }
                finally { GUI.EndClip(); }
            }
            finally { GUI.color = original; drawing = previous; }
        }

        private static void DrawCaret(EmojiLayout layout, GUIStyle style, Rect inner, int caret, float scroll, float scrollY)
        {
            GUISettings settings = GUI.skin.settings;
            float period = settings.cursorFlashSpeed;
            if (period > 0f && Time.realtimeSinceStartup % period >= period * .5f) return;

            Vector2 point = AlignedCaret(layout, style, inner, caret, out float height);
            float width = Mathf.Min(inner.width, Mathf.Max(3f, 2f / EmojiFont.GuiPixelScale));
            float x = Mathf.Clamp(point.x - scroll, 0f, inner.width - width);
            GUI.color = settings.cursorColor;
            GUI.DrawTexture(new Rect(x, point.y - scrollY, width, height), Texture2D.whiteTexture);
        }

        private static Vector2 AlignedCaret(EmojiLayout layout, GUIStyle style, Rect inner, int index, out float height)
        {
            float x, y; layout.Caret(index, out x, out y, out height);
            float width = layout.Width;
            foreach (var line in layout.Lines) if (line.Y == y) { width = line.Width; break; }
            x += Math.Max(0, inner.width - width) * ((int)style.alignment % 3) * .5f;
            y += VerticalOffset(layout, style, inner.height);
            return new Vector2(x, y) + style.contentOffset;
        }

        private static float VerticalOffset(EmojiLayout layout, GUIStyle style, float height)
        {
            int anchor = (int)style.alignment / 3;
            float offset = Math.Max(0, height - layout.Height) * anchor * .5f;
            if (anchor != 1) return offset;
            // The line box includes leading/descent space. Center the actual
            // rasterized glyphs so menu labels do not sit above their buttons.
            Font font = ResolveFont(style);
            float scale = EmojiFont.GuiRasterScale(font);
            float min = float.PositiveInfinity, max = float.NegativeInfinity;
            foreach (var unit in layout.Units)
            {
                if (unit.Newline) continue;
                if (unit.Image != null)
                {
                    float top = unit.Y + unit.Baseline - unit.Style.Size * .9f;
                    min = Math.Min(min, top); max = Math.Max(max, top + unit.Style.Size);
                    continue;
                }
                int size = EmojiFont.RasterSize(unit.Style, scale);
                float baseline = unit.Y + unit.Baseline - unit.Style.Size
                    + font.ascent * (float)unit.Style.Size / Math.Max(1, font.fontSize);
                for (int i = 0; i < unit.Text.Length; i++)
                {
                    int cp = EmojiUnicode.Scalar(unit.Text, i); if (cp > 0xFFFF) i++;
                    if (cp == 0xFE0E || cp == 0xFE0F || cp == 0x200D) continue;
                    char ch = cp > 0xFFFF ? '\u25a1' : (char)cp;
                    CharacterInfo glyph;
                    if (!font.GetCharacterInfo(ch, out glyph, size, EmojiFont.Style(unit.Style)))
                        font.GetCharacterInfo('?', out glyph, size, EmojiFont.Style(unit.Style));
                    if (glyph.maxY <= glyph.minY || glyph.maxX <= glyph.minX) continue;
                    min = Math.Min(min, baseline - glyph.maxY / scale);
                    max = Math.Max(max, baseline - glyph.minY / scale);
                }
            }
            return min <= max ? (height - (max - min)) * .5f - min : offset;
        }

        // Plain-text fields keep Unity's editor (IME, word selection, undo and
        // vertical movement). Only painting and pixel metrics are replaced.
        private static bool NativeCursorPrefix(TextEditor __instance, string __0)
        {
            if (depth == 0 || drawing || Event.current.type != EventType.Repaint) return true;
            var editor = __instance;
            Rect rect = editor.position;
            GUIStyle style = editor.style;
            string text = __0 ?? string.Empty;
            int first = Math.Min(editor.cursorIndex, editor.selectIndex), last = Math.Max(editor.cursorIndex, editor.selectIndex);
            string composition = Input.compositionString ?? string.Empty;
            int caret = editor.cursorIndex;
            if (composition.Length > 0)
            {
                text = text.Substring(0, first) + composition + text.Substring(last);
                last = first + composition.Length; caret = last;
            }
            bool previous = drawing; drawing = true;
            try { style.Draw(rect, GUIContent.none, editor.controlID, false); }
            finally { drawing = previous; }
            DrawText(ref rect, text, style, false, first, last, first == last || composition.Length > 0 ? caret : -1,
                editor.scrollOffset.x, editor.scrollOffset.y);
            var layout = Layout(text, style, Math.Max(1, rect.width - style.padding.horizontal), style.wordWrap, false, false, ref rect);
            float height;
            Rect inner = style.padding.Remove(rect);
            Vector2 point = AlignedCaret(layout, style, inner, caret, out height);
            Input.compositionCursorPos = EmojiFont.GuiPixelMatrix().MultiplyPoint3x4(new Vector3(
                inner.x + point.x - editor.scrollOffset.x, inner.y + point.y + height - editor.scrollOffset.y, 0));
            return false;
        }

        private static bool CursorPositionPrefix(GUIStyle __instance, Rect __0, GUIContent __1, int __2, ref Vector2 __result)
        {
            if (!Applies(__1) && !(depth > 0 && !drawing && __1 != null)) return true;
            Rect inner = __instance.padding.Remove(__0);
            var layout = Layout(__1.text, __instance, Math.Max(1, inner.width), __instance.wordWrap, false, false, ref __0);
            float height;
            __result = inner.position + AlignedCaret(layout, __instance, inner, __2, out height);
            return false;
        }

        private static bool CursorIndexPrefix(GUIStyle __instance, Rect __0, GUIContent __1, Vector2 __2, ref int __result)
        {
            if (!Applies(__1) && !(depth > 0 && !drawing && __1 != null)) return true;
            Rect inner = __instance.padding.Remove(__0);
            var layout = Layout(__1.text, __instance, Math.Max(1, inner.width), __instance.wordWrap, false, false, ref __0);
            float y = __2.y - inner.y - __instance.contentOffset.y - VerticalOffset(layout, __instance, inner.height);
            int row = 0;
            while (row + 1 < layout.Lines.Count && y >= layout.Lines[row].Y + layout.Lines[row].Height) row++;
            float left = Math.Max(0, inner.width - layout.Lines[row].Width) * ((int)__instance.alignment % 3) * .5f;
            __result = layout.Hit(__2.x - inner.x - __instance.contentOffset.x - left, y);
            return false;
        }

        private static readonly Dictionary<int, EditState> editors = new Dictionary<int, EditState>();
        private static readonly PropertyInfo visibleRect = AccessTools.Property(typeof(GUI).Assembly.GetType("UnityEngine.GUIClip"), "visibleRect");
        internal sealed class EditState
        {
            internal string Text;
            internal int Anchor, Focus;
            internal float Scroll;
            internal char PendingHigh;
        }
        private static bool TextFieldPrefix(ref Rect __0, int __1, GUIContent __2, bool __3, int __4, GUIStyle __5, string __6)
        {
            if ((!global && depth == 0) || drawing || __6 != null) return true; // password fields stay native
            int id = __1; var content = __2; bool multiline = __3;
            bool focused = GUIUtility.keyboardControl == id;
            Event e = Event.current;
            if (focused && e.type == EventType.KeyDown && e.keyCode == KeyCode.Tab) return true;
            EditState state;
            editors.TryGetValue(id, out state);
            bool paste = focused && e.type == EventType.KeyDown && (e.control || e.command) && e.keyCode == KeyCode.V;
            bool incoming = focused && e.type == EventType.KeyDown && char.IsSurrogate(e.character);
            bool useNative = state == null && !ContainsEmoji(content.text) && !incoming && !(paste && ContainsEmoji(GUIUtility.systemCopyBuffer));
            // GUILayout supplies a 1x1 placeholder during Layout/Used. Both editors
            // must keep the real viewport or a long field scrolls past its last glyph.
            if (e.type == EventType.Layout || e.type == EventType.Used) return depth == 0 && useNative;
            if (useNative) return true;
            var native = (TextEditor)GUIUtility.GetStateObject(typeof(TextEditor), id);
            if (state == null)
            {
                if (editors.Count > 512) editors.Clear();
                state = new EditState { Text = content.text ?? "", Anchor = native.selectIndex, Focus = native.cursorIndex };
                editors[id] = state;
            }
            if (state.Text != content.text) state.Text = content.text ?? "";
            state.Anchor = EmojiUnicode.Floor(state.Text, state.Anchor); state.Focus = EmojiUnicode.Floor(state.Text, state.Focus);
            Rect inner = __5.padding.Remove(__0);
            var layout = Layout(state.Text, __5, inner.width, multiline, false, false, ref __0);
            bool changed = false;
            if (GUI.enabled && e.type == EventType.MouseDown && e.button == 0 && __0.Contains(e.mousePosition) && ((Rect)visibleRect.GetValue(null, null)).Contains(e.mousePosition))
            {
                GUIUtility.keyboardControl = GUIUtility.hotControl = id; focused = true;
                int hit = layout.Hit(e.mousePosition.x - inner.x + state.Scroll, e.mousePosition.y - inner.y);
                if (!e.shift) state.Anchor = hit;
                state.Focus = hit; e.Use();
            }
            if (GUI.enabled && e.type == EventType.MouseDrag && GUIUtility.hotControl == id)
            { state.Focus = layout.Hit(e.mousePosition.x - inner.x + state.Scroll, e.mousePosition.y - inner.y); e.Use(); }
            if (e.type == EventType.MouseUp && GUIUtility.hotControl == id) { GUIUtility.hotControl = 0; e.Use(); }
            if (GUI.enabled && focused && e.type == EventType.KeyDown)
            {
                changed = Edit(state, e, multiline, __4); e.Use();
            }
            content.text = state.Text;
            native.text = state.Text; native.cursorIndex = state.Focus; native.selectIndex = state.Anchor;
            native.position = __0; native.style = __5; native.multiline = multiline;
            if (changed) GUI.changed = true;
            string composition = focused ? Input.compositionString ?? "" : "";
            string visible = state.Text.Insert(state.Focus, composition);
            layout = Layout(visible, __5, inner.width, multiline, false, false, ref __0);
            float cx, cy, ch; layout.Caret(state.Focus + composition.Length, out cx, out cy, out ch);
            if (!multiline && e.type == EventType.Repaint) state.Scroll = layout.ScrollToCaret(state.Scroll, cx, inner.width);
            if (focused && e.type == EventType.Repaint) Input.compositionCursorPos = GUIUtility.GUIToScreenPoint(new Vector2(inner.x + cx - state.Scroll, inner.y + cy + ch));
            if (e.type == EventType.Repaint)
            {
                bool previous = drawing; drawing = true;
                try { __5.Draw(__0, GUIContent.none, __0.Contains(e.mousePosition), GUIUtility.hotControl == id, false, focused); }
                finally { drawing = previous; }
                Draw(ref __0, visible, __5, false, focused ? Math.Min(state.Anchor, state.Focus) : 0,
                    focused ? Math.Max(state.Anchor, state.Focus) : 0, focused && state.Anchor == state.Focus ? state.Focus + composition.Length : -1, state.Scroll);
            }
            return false;
        }

        internal static bool Edit(EditState state, Event e, bool multiline, int limit)
        {
            string before = state.Text;
            bool ctrl = e.control || e.command;
            if (!string.IsNullOrEmpty(Input.compositionString) && (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.Backspace || e.keyCode == KeyCode.Delete || e.keyCode == KeyCode.LeftArrow || e.keyCode == KeyCode.RightArrow)) return false;
            string insert = null;
            if (ctrl && e.keyCode == KeyCode.A) { state.Anchor = 0; state.Focus = state.Text.Length; }
            else if (ctrl && (e.keyCode == KeyCode.C || e.keyCode == KeyCode.X))
            {
                int first = Math.Min(state.Anchor, state.Focus);
                GUIUtility.systemCopyBuffer = state.Text.Substring(first, Math.Abs(state.Anchor - state.Focus));
                if (e.keyCode == KeyCode.X) insert = "";
            }
            else if (ctrl && e.keyCode == KeyCode.V) insert = EmojiUnicode.CleanInput(GUIUtility.systemCopyBuffer ?? "", multiline);
            else if (e.keyCode == KeyCode.Backspace || e.keyCode == KeyCode.Delete)
            {
                if (state.Anchor == state.Focus)
                {
                    if (e.keyCode == KeyCode.Backspace) state.Anchor = EmojiUnicode.Previous(state.Text, state.Focus);
                    else state.Focus = EmojiUnicode.Next(state.Text, state.Focus);
                }
                insert = "";
            }
            else if (e.keyCode == KeyCode.LeftArrow || e.keyCode == KeyCode.RightArrow)
            {
                if (!e.shift && state.Anchor != state.Focus) state.Focus = e.keyCode == KeyCode.LeftArrow ? Math.Min(state.Anchor, state.Focus) : Math.Max(state.Anchor, state.Focus);
                else state.Focus = e.keyCode == KeyCode.LeftArrow ? EmojiUnicode.Previous(state.Text, state.Focus) : EmojiUnicode.Next(state.Text, state.Focus);
                if (!e.shift) state.Anchor = state.Focus;
            }
            else if (e.keyCode == KeyCode.Home || e.keyCode == KeyCode.End)
            { state.Focus = e.keyCode == KeyCode.Home ? 0 : state.Text.Length; if (!e.shift) state.Anchor = state.Focus; }
            else if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) { if (multiline) insert = "\n"; }
            else if (!ctrl)
            {
                char c = e.character;
                if (char.IsHighSurrogate(c)) state.PendingHigh = c;
                else if (char.IsLowSurrogate(c)) { if (state.PendingHigh != '\0') insert = new string(new[] { state.PendingHigh, c }); state.PendingHigh = '\0'; }
                else if (c >= ' ') { state.PendingHigh = '\0'; insert = c.ToString(); }
            }
            if (insert != null) { state.PendingHigh = '\0'; state.Text = EmojiUnicode.ReplaceSelection(state.Text, ref state.Anchor, ref state.Focus, insert, limit); }
            return state.Text != before;
        }
    }
}
