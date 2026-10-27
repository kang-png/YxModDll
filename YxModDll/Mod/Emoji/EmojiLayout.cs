using System;
using System.Collections.Generic;
using System.Globalization;

namespace YxModDll.Mod.Emoji
{
    [System.Reflection.Obfuscation(Exclude = true, Feature = "renaming", ApplyToMembers = true)]
    internal sealed class EmojiStyle
    {
        internal int Size;
        internal bool Bold, Italic;
        internal uint Color;
    }

    [System.Reflection.Obfuscation(Exclude = true, Feature = "renaming", ApplyToMembers = true)]
    internal sealed class EmojiLayout
    {
        internal sealed class Unit
        {
            internal int Start, Length, Line;
            internal string Text;
            internal EmojiStyle Style;
            internal EmojiUnicode.Image Image;
            internal float X, Y, Width, Height, Baseline;
            internal bool Newline;
        }
        internal sealed class Line
        {
            internal int Start, End;
            internal float Y, Width, Height, Baseline;
        }
        internal readonly List<Unit> Units = new List<Unit>();
        internal readonly List<Line> Lines = new List<Line>();
        internal float Width, Height;
        internal int SourceLength;

        internal static EmojiLayout Build(string text, EmojiStyle initial, float width, bool wrap, bool rich, Func<string, EmojiStyle, float> measure, Action<List<Unit>> prime = null)
        {
            text = text ?? string.Empty;
            var layout = new EmojiLayout { SourceLength = text.Length };
            EmojiStyle style = initial;
            var stack = new Stack<KeyValuePair<string, EmojiStyle>>();
            int offset = 0;
            while (offset < text.Length)
            {
                int endTag = text[offset] == '<' && rich ? text.IndexOf('>', offset) : -1;
                if (endTag >= 0 && ApplyTag(text.Substring(offset + 1, endTag - offset - 1), ref style, stack))
                { offset = endTag + 1; continue; }
                int nextTag = rich ? text.IndexOf('<', offset + 1) : -1;
                int end = nextTag >= 0 ? nextTag : text.Length;
                string run = text.Substring(offset, end - offset);
                var bounds = EmojiUnicode.Boundaries(run);
                for (int b = 1; b < bounds.Count; b++)
                {
                    string cluster = run.Substring(bounds[b - 1], bounds[b] - bounds[b - 1]);
                    EmojiUnicode.Image image;
                    EmojiUnicode.TryImage(cluster, out image);
                    bool newline = cluster == "\n" || cluster == "\r\n" || cluster == "\r";
                    layout.Units.Add(new Unit { Start = offset + bounds[b - 1], Length = cluster.Length,
                        Text = cluster, Style = style, Image = image, Newline = newline });
                }
                offset = end;
            }

            if (prime != null) prime(layout.Units);
            foreach (var unit in layout.Units)
                unit.Width = unit.Newline ? 0 : unit.Image != null ? unit.Style.Size : Math.Max(0, measure(unit.Text, unit.Style));
            var line = new Line { Start = 0, Height = initial.Size * 1.25f, Baseline = initial.Size };
            int lineFirst = 0;
            for (int i = 0; i < layout.Units.Count; i++)
            {
                Unit unit = layout.Units[i];
                // Move a Latin word to the next line when it fits as a whole;
                // CJK and oversized words can break between text elements.
                float wordWidth = unit.Width;
                if (wrap && IsWord(unit) && (i == 0 || !IsWord(layout.Units[i - 1])))
                    for (int n = i + 1; n < layout.Units.Count && IsWord(layout.Units[n]); n++) wordWidth += layout.Units[n].Width;
                bool breakBefore = wrap && line.Width > 0 && !unit.Newline &&
                    (line.Width + unit.Width > width || (wordWidth <= width && line.Width + wordWidth > width));
                if (breakBefore)
                {
                    line.End = unit.Start;
                    FinishLine(layout, line, lineFirst, i);
                    lineFirst = i;
                    line = new Line { Start = unit.Start, Y = layout.Height, Height = initial.Size * 1.25f, Baseline = initial.Size };
                }
                unit.X = line.Width;
                line.Width += unit.Width;
                line.Height = Math.Max(line.Height, unit.Style.Size * 1.25f);
                line.Baseline = Math.Max(line.Baseline, unit.Style.Size);
                line.End = unit.Start + unit.Length;
                if (unit.Newline)
                {
                    FinishLine(layout, line, lineFirst, i + 1);
                    lineFirst = i + 1;
                    line = new Line { Start = line.End, Y = layout.Height, Height = initial.Size * 1.25f, Baseline = initial.Size };
                }
            }
            line.End = text.Length;
            FinishLine(layout, line, lineFirst, layout.Units.Count);
            return layout;
        }

        private static bool IsWord(Unit u)
        {
            return u.Image == null && u.Text.Length == 1 && (u.Text[0] >= 'A' && u.Text[0] <= 'Z' || u.Text[0] >= 'a' && u.Text[0] <= 'z' || u.Text[0] >= '0' && u.Text[0] <= '9');
        }

        private static void FinishLine(EmojiLayout layout, Line line, int first, int last)
        {
            for (int i = first; i < last; i++)
            {
                Unit u = layout.Units[i];
                u.Line = layout.Lines.Count; u.Y = line.Y; u.Height = line.Height; u.Baseline = line.Baseline;
            }
            layout.Lines.Add(line);
            layout.Height = line.Y + line.Height;
            layout.Width = Math.Max(layout.Width, line.Width);
        }

        private static bool ApplyTag(string tag, ref EmojiStyle style, Stack<KeyValuePair<string, EmojiStyle>> stack)
        {
            string key = tag.ToLowerInvariant();
            if (key.Length > 0 && key[0] == '/')
            {
                if (stack.Count == 0 || stack.Peek().Key != key.Substring(1)) return false;
                style = stack.Pop().Value; return true;
            }
            EmojiStyle next = new EmojiStyle { Size = style.Size, Color = style.Color, Bold = style.Bold, Italic = style.Italic };
            if (key == "b") next.Bold = true;
            else if (key == "i") next.Italic = true;
            else if (key.StartsWith("size="))
            {
                float size;
                if (!float.TryParse(key.Substring(5), NumberStyles.Float, CultureInfo.InvariantCulture, out size) || float.IsNaN(size) || float.IsInfinity(size)) return false;
                // Legacy chat can send fractional sizes; font APIs use whole pixels.
                next.Size = (int)Math.Max(1, Math.Min(300, size)); key = "size";
            }
            else if (key.StartsWith("color="))
            {
                string color = key.Substring(6).Trim('"', '\'');
                uint value;
                // Unity's native rich-text parser consumes invalid color tags
                // and renders their contents white, including five-digit hex.
                next.Color = 0xFFFFFFFF;
                if (color.StartsWith("#"))
                {
                    color = color.Substring(1);
                    if (uint.TryParse(color, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out value))
                    {
                        if (color.Length == 6) next.Color = (value << 8) | 255u;
                        else if (color.Length == 8) next.Color = value;
                        else if (color.Length == 3 || color.Length == 4)
                        {
                            if (color.Length == 3) value = (value << 4) | 15u;
                            next.Color = ((value >> 12 & 15u) * 17u << 24) | ((value >> 8 & 15u) * 17u << 16) |
                                ((value >> 4 & 15u) * 17u << 8) | ((value & 15u) * 17u);
                        }
                    }
                }
                else
                {
                    switch (color)
                    {
                        case "red": value = 0xFF0000FF; break; case "green": value = 0x008000FF; break;
                        case "blue": value = 0x0000FFFF; break; case "white": value = 0xFFFFFFFF; break;
                        case "black": value = 0x000000FF; break; case "yellow": value = 0xFFFF00FF; break;
                        case "cyan": case "aqua": value = 0x00FFFFFF; break;
                        case "magenta": case "fuchsia": value = 0xFF00FFFF; break;
                        case "grey": case "gray": value = 0x808080FF; break;
                        case "lime": value = 0x00FF00FF; break; case "orange": value = 0xFFA500FF; break;
                        case "purple": value = 0x800080FF; break; case "brown": value = 0xA52A2AFF; break;
                        default: value = 0xFFFFFFFF; break;
                    }
                    next.Color = value;
                }
                key = "color";
            }
            else return false;
            stack.Push(new KeyValuePair<string, EmojiStyle>(key, style)); style = next; return true;
        }

        internal void Caret(int index, out float x, out float y, out float height)
        {
            index = Math.Max(0, Math.Min(SourceLength, index));
            foreach (Unit u in Units)
            {
                if (index <= u.Start) { x = u.X; y = u.Y; height = u.Height; return; }
                if (index < u.Start + u.Length) { x = u.X + u.Width; y = u.Y; height = u.Height; return; }
            }
            Line last = Lines[Lines.Count - 1];
            x = last.Width; y = last.Y; height = last.Height;
        }

        internal float ScrollToCaret(float scroll, float caret, float viewportWidth)
        {
            if (viewportWidth <= 2) return Math.Max(0, scroll);
            float available = viewportWidth - 2;
            float maximum = Math.Max(0, Width - available);
            scroll = Math.Max(0, Math.Min(maximum, scroll));
            if (caret < scroll) scroll = caret;
            else if (caret - scroll > available) scroll = caret - available;
            return Math.Max(0, Math.Min(maximum, scroll));
        }

        internal int Hit(float x, float y)
        {
            int row = 0;
            while (row + 1 < Lines.Count && y >= Lines[row].Y + Lines[row].Height) row++;
            foreach (Unit u in Units)
            {
                if (u.Line != row) continue;
                if (x < u.X + u.Width / 2 || u.Newline) return u.Start;
                if (x < u.X + u.Width) return u.Start + u.Length;
            }
            return Lines[row].End;
        }
    }
}
