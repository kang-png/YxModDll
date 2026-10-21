using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;

namespace YxModDll.Mod.Emoji
{
    // No Unity dependency: the same Unicode boundaries drive rendering, editing
    // and outgoing formatting, including on the game's older Mono runtime.
    [Obfuscation(Exclude = true, Feature = "renaming", ApplyToMembers = true)]
    internal static class EmojiUnicode
    {
        internal const string ResourcePrefix = "YxModDll.EmojiAssets.";
        internal sealed class Image
        {
            internal int Page, X, Y;
        }
        private struct Range
        {
            internal int First, Last;
        }
        private static readonly Dictionary<string, Image> images = new Dictionary<string, Image>(StringComparer.Ordinal);
        internal static IEnumerable<Image> Images { get { return images.Values; } }
        private static readonly Dictionary<string, List<Range>> properties = new Dictionary<string, List<Range>>(StringComparer.Ordinal);

        static EmojiUnicode()
        {
            using (var reader = OpenText("sequences.tsv"))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    string[] fields = line.Split('\t');
                    var seq = new StringBuilder();
                    foreach (string code in fields[0].Split('-'))
                        seq.Append(char.ConvertFromUtf32(int.Parse(code, NumberStyles.HexNumber)));
                    images.Add(seq.ToString(), new Image { Page = int.Parse(fields[1]), X = int.Parse(fields[2]), Y = int.Parse(fields[3]) });
                }
            }
            using (var reader = OpenText("properties.tsv"))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    string[] fields = line.Split('\t');
                    List<Range> ranges;
                    if (!properties.TryGetValue(fields[0], out ranges)) properties.Add(fields[0], ranges = new List<Range>());
                    ranges.Add(new Range { First = int.Parse(fields[1], NumberStyles.HexNumber), Last = int.Parse(fields[2], NumberStyles.HexNumber) });
                }
            }
            foreach (var ranges in properties.Values) ranges.Sort((a, b) => a.First.CompareTo(b.First));
        }

        internal static StreamReader OpenText(string name)
        {
            var stream = typeof(EmojiUnicode).Assembly.GetManifestResourceStream(ResourcePrefix + name);
            if (stream == null) throw new InvalidDataException("Missing embedded emoji resource: " + name);
            return new StreamReader(stream, Encoding.UTF8);
        }

        internal static bool Has(string property, int code)
        {
            List<Range> ranges;
            if (!properties.TryGetValue(property, out ranges)) return false;
            int low = 0, high = ranges.Count - 1;
            while (low <= high)
            {
                int mid = (low + high) / 2;
                if (code < ranges[mid].First) high = mid - 1;
                else if (code > ranges[mid].Last) low = mid + 1;
                else return true;
            }
            return false;
        }

        internal static int Scalar(string text, int offset)
        {
            return char.IsHighSurrogate(text[offset]) && offset + 1 < text.Length && char.IsLowSurrogate(text[offset + 1])
                ? char.ConvertToUtf32(text[offset], text[offset + 1]) : text[offset];
        }

        private static string BreakProperty(int cp)
        {
            foreach (string prop in BreakProperties) if (Has(prop, cp)) return prop;
            return "Other";
        }
        private static readonly string[] BreakProperties = { "CR", "LF", "Control", "Extend", "ZWJ", "Regional_Indicator", "Prepend", "SpacingMark", "L", "V", "T", "LV", "LVT" };

        internal static List<int> Boundaries(string text)
        {
            var starts = new List<int> { 0 };
            if (string.IsNullOrEmpty(text)) return starts;
            var codes = new List<int>();
            var offsets = new List<int>();
            var props = new List<string>();
            for (int i = 0; i < text.Length;)
            {
                int cp = Scalar(text, i);
                offsets.Add(i); codes.Add(cp); props.Add(BreakProperty(cp));
                i += cp > 0xFFFF ? 2 : 1;
            }
            int regionalRun = props[0] == "Regional_Indicator" ? 1 : 0;
            for (int i = 1; i < codes.Count; i++)
            {
                string a = props[i - 1], b = props[i];
                bool join = false;
                if (a == "CR" && b == "LF") join = true; // GB3
                else if (a == "CR" || a == "LF" || a == "Control" || b == "CR" || b == "LF" || b == "Control") { }
                else if (a == "L" && (b == "L" || b == "V" || b == "LV" || b == "LVT")) join = true;
                else if ((a == "LV" || a == "V") && (b == "V" || b == "T")) join = true;
                else if ((a == "LVT" || a == "T") && b == "T") join = true;
                else if (b == "Extend" || b == "ZWJ" || b == "SpacingMark" || a == "Prepend") join = true;
                else if (Has("InCB_Consonant", codes[i])) // GB9c
                {
                    int k = i - 1;
                    bool linker = false;
                    while (k >= 0 && (Has("InCB_Extend", codes[k]) || Has("InCB_Linker", codes[k])))
                    { linker |= Has("InCB_Linker", codes[k]); k--; }
                    join = linker && k >= 0 && Has("InCB_Consonant", codes[k]);
                }
                if (!join && a == "ZWJ" && Has("Extended_Pictographic", codes[i])) // GB11
                {
                    int k = i - 2;
                    while (k >= 0 && props[k] == "Extend") k--;
                    join = k >= 0 && Has("Extended_Pictographic", codes[k]);
                }
                if (!join && a == "Regional_Indicator" && b == "Regional_Indicator") join = regionalRun % 2 == 1;
                if (!join) starts.Add(offsets[i]);
                regionalRun = b == "Regional_Indicator" ? (a == b ? regionalRun + 1 : 1) : 0;
            }
            starts.Add(text.Length);
            return starts;
        }

        internal static List<string> TextElements(string text)
        {
            var result = new List<string>();
            var boundaries = Boundaries(text);
            for (int i = 1; i < boundaries.Count; i++) result.Add(text.Substring(boundaries[i - 1], boundaries[i] - boundaries[i - 1]));
            return result;
        }

        internal static bool TryImage(string cluster, out Image image)
        {
            image = null;
            if (cluster.IndexOf('\uFE0E') >= 0) return false;
            // Text-default symbols stay text unless explicitly qualified or part
            // of an emoji sequence. ASCII digits/#/* are never images alone.
            bool presentation = cluster.IndexOf('\uFE0F') >= 0 || cluster.IndexOf('\u200D') >= 0 || cluster.IndexOf('\u20E3') >= 0;
            if (cluster.Length > 0 && cluster.Length > (Scalar(cluster, 0) > 0xFFFF ? 2 : 1)) presentation = true;
            if (!presentation && cluster.Length > 0) presentation = Has("Emoji_Presentation", Scalar(cluster, 0));
            if (!presentation) return false;
            if (images.TryGetValue(cluster, out image)) return true;
            if (cluster.IndexOf('\uFE0F') < 0) return false;
            // emoji-test omits redundant VS16 on emoji-default characters
            // (e.g. Gemini). Accept registered presentation selectors in the
            // complete known sequence, preserving the caller's raw indices.
            // Unknown ZWJ/modifier sequences and other combining marks stay text.
            var normalized = new StringBuilder();
            int previous = -1;
            for (int i = 0; i < cluster.Length;)
            {
                int cp = Scalar(cluster, i), length = cp > 0xFFFF ? 2 : 1;
                if (cp == 0xFE0F)
                { if (!Has("Emoji_Variation", previous)) return false; }
                else normalized.Append(cluster, i, length);
                previous = cp; i += length;
            }
            return images.TryGetValue(normalized.ToString(), out image);
        }

        internal static int Floor(string text, int index)
        {
            index = Math.Max(0, Math.Min(text.Length, index));
            var b = Boundaries(text);
            int p = b.BinarySearch(index);
            return p >= 0 ? index : b[~p - 1];
        }

        internal static int Ceil(string text, int index)
        {
            index = Math.Max(0, Math.Min(text.Length, index));
            var b = Boundaries(text);
            int p = b.BinarySearch(index);
            return p >= 0 ? index : b[~p];
        }

        internal static int Previous(string text, int index) { return index <= 0 ? 0 : Floor(text, index - 1); }
        internal static int Next(string text, int index) { return index >= text.Length ? text.Length : Ceil(text, index + 1); }

        internal static string CleanInput(string text, bool multiline)
        {
            var result = new StringBuilder();
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (char.IsHighSurrogate(c))
                {
                    if (i + 1 < text.Length && char.IsLowSurrogate(text[i + 1])) { result.Append(c); result.Append(text[++i]); }
                }
                else if (!char.IsLowSurrogate(c) && c != '\0' && (c >= ' ' || (multiline && c == '\n'))) result.Append(c);
            }
            return result.ToString();
        }

        internal static string ReplaceSelection(string text, ref int anchor, ref int focus, string insert, int limit)
        {
            int first = Floor(text, Math.Min(anchor, focus)), last = Ceil(text, Math.Max(anchor, focus));
            if (limit > 0)
            {
                int budget = Math.Max(0, limit - (text.Length - (last - first)));
                if (insert.Length > budget) insert = insert.Substring(0, Floor(insert, budget));
            }
            string result = text.Substring(0, first) + insert + text.Substring(last);
            // A newly inserted combining mark may merge with either neighbour.
            anchor = focus = Ceil(result, first + insert.Length);
            return result;
        }
    }
}
