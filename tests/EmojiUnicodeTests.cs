using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using YxModDll.Mod.Emoji;

internal static class EmojiUnicodeTests
{
    private static int checks;
    private static void Check(bool condition, string message)
    { checks++; if (!condition) throw new Exception(message); }
    private static string Decode(string codes)
    {
        return string.Concat(codes.Trim().Split(new[] { ' ', '-' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(s => char.ConvertFromUtf32(int.Parse(s, NumberStyles.HexNumber))));
    }
    private static void Boundaries(string text, params int[] expected)
    { Check(EmojiUnicode.Boundaries(text).SequenceEqual(expected), "Boundaries: " + text); }
    private static void Main(string[] args)
    {
        try { Run(args); }
        catch (Exception error)
        {
            while (error != null) { Console.Error.WriteLine(error.GetType().FullName + ": " + error.Message); error = error.InnerException; }
            Environment.ExitCode = 1;
        }
    }
    private static void Run(string[] args)
    {
        string root = args[0];
        string data = Path.Combine(root, "YxModDll/Mod/Emoji/UnicodeAssets");
        int rgi = 0;
        int variantSequences = 0;
        foreach (string line in File.ReadLines(Path.Combine(data, "emoji-test.txt")))
        {
            if (line.Length == 0 || line[0] == '#') continue;
            string[] fields = line.Split(';');
            string status = fields[1].Split('#')[0].Trim();
            if (status != "fully-qualified" && status != "component") continue;
            string text = Decode(fields[0]);
            EmojiUnicode.Image image;
            Check(EmojiUnicode.TryImage(text, out image), "Missing RGI image: " + fields[0]);
            Check(EmojiUnicode.TextElements(text).Count == 1, "RGI split: " + fields[0]);
            Check(image.X >= 2 && image.Y >= 2 && image.X + 72 <= 2048 && image.Y + 72 <= 2048 && image.Page >= 0 && image.Page < 6, "Atlas bounds");
            var allSelectors = new StringBuilder();
            for (int i = 0; i < text.Length;)
            {
                int cp = EmojiUnicode.Scalar(text, i), length = cp > 0xFFFF ? 2 : 1;
                allSelectors.Append(text, i, length);
                if (EmojiUnicode.Has("Emoji_Variation", cp) && (i + length == text.Length || text[i + length] != '\uFE0F'))
                {
                    string variant = text.Insert(i + length, "\uFE0F");
                    EmojiUnicode.Image alternate;
                    Check(EmojiUnicode.TryImage(variant, out alternate) && Same(image, alternate), "Registered selector inside known emoji: " + fields[0]);
                    Check(EmojiUnicode.TextElements(variant).Count == 1, "Presentation selector must not split known emoji");
                    allSelectors.Append('\uFE0F'); variantSequences++;
                }
                i += length;
            }
            EmojiUnicode.Image selected;
            Check(EmojiUnicode.TryImage(allSelectors.ToString(), out selected) && Same(image, selected), "All registered selectors preserve known emoji");
            rgi++;
        }
        Check(rgi == 3953, "Expected fixed Emoji 17.0 RGI count");

        string variationFile = Path.Combine(root, "tests/data/emoji-variation-sequences-17.0.txt");
        using (var sha = SHA256.Create())
            Check(BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(variationFile))).Replace("-", "").ToLowerInvariant() ==
                "bb3d09ef03f206012c7532dd52dc0a21c9efddba0135ea4cf0d9201b8b9bba7e", "Pinned Unicode 17.0 presentation data");
        int presentationCases = 0, colorVariants = 0;
        foreach (string line in File.ReadLines(variationFile))
        {
            string raw = line.Split('#')[0].Trim();
            if (raw.Length == 0) continue;
            string[] fields = raw.Split(';');
            string text = Decode(fields[0]);
            bool isColor = fields[1].Trim() == "emoji style";
            string bare = text.Substring(0, text.Length - 1);
            Check(EmojiUnicode.Has("Emoji_Variation", EmojiUnicode.Scalar(bare, 0)), "Registered variation property: " + fields[0]);
            bool hasStandalone = bare != "#" && bare != "*" && !(bare[0] >= '0' && bare[0] <= '9');
            EmojiUnicode.Image variant;
            Check(EmojiUnicode.TryImage(text, out variant) == (isColor && hasStandalone), "Official presentation variant: " + fields[0]);
            Check(EmojiUnicode.TextElements(text).Count == 1, "Variant boundary: " + fields[0]);
            if (isColor && hasStandalone) colorVariants++;
            presentationCases++;
        }
        Check(presentationCases == 742 && colorVariants == 359, "All standard selectors covered; standalone ASCII still text");

        int breakCases = 0;
        foreach (string line in File.ReadLines(Path.Combine(root, "tests/data/GraphemeBreakTest-17.0.txt")))
        {
            string raw = line.Split('#')[0].Trim();
            if (raw.Length == 0) continue;
            var text = new StringBuilder();
            var boundaries = new List<int>();
            foreach (string token in raw.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (token == "÷") boundaries.Add(text.Length);
                else if (token != "×") text.Append(char.ConvertFromUtf32(int.Parse(token, NumberStyles.HexNumber)));
            }
            Check(EmojiUnicode.Boundaries(text.ToString()).SequenceEqual(boundaries), "Unicode grapheme case: " + raw);
            breakCases++;
        }
        Boundaries("", 0);
        Boundaries("中😀文", 0, 1, 3, 4);
        Boundaries("e\u0301", 0, 2);
        string[] samples = { "😀", "❤️", "👍🏽", "🇨🇳", "1️⃣", "👨‍👩‍👧‍👦", "🏴\U000E0067\U000E0062\U000E0065\U000E006E\U000E0067\U000E007F", "👩🏿‍🚀",
            "♈️", "♉️", "♊️", "♋️", "♌️", "♍️", "♎️", "♏️", "♐️", "♑️", "♒️", "♓️", "⛎️", "⌚️", "☔️", "☕️", "⚽️", "✅️", "⭐️", "🕐️", "🀄️", "👍️🏽", "🏄️‍♀️" };
        foreach (string sample in samples)
        {
            EmojiUnicode.Image image;
            Check(EmojiUnicode.TryImage(sample, out image), "Sample image " + sample);
            Check(EmojiUnicode.Previous("中" + sample, sample.Length + 1) == 1, "Backspace cluster");
            Check(EmojiUnicode.Next(sample + "文", 0) == sample.Length, "Delete cluster");
            for (int i = 1; i < sample.Length; i++)
            {
                Check(EmojiUnicode.Floor(sample, i) == 0, "Floor inside emoji");
                Check(EmojiUnicode.Ceil(sample, i) == sample.Length, "Ceil inside emoji");
            }
            int anchor = 1, focus = 1;
            string inserted = EmojiUnicode.ReplaceSelection("中文", ref anchor, ref focus, sample, 0);
            Check(inserted == "中" + sample + "文" && focus == sample.Length + 1, "Paste and caret");
            anchor = 1; focus = sample.Length + 1;
            Check(EmojiUnicode.ReplaceSelection(inserted, ref anchor, ref focus, "", 0) == "中文" && focus == 1, "Cut selection");
            anchor = focus = 1;
            Check(EmojiUnicode.ReplaceSelection("中文", ref anchor, ref focus, sample, sample.Length + 1) == "中文", "Limit preserves complete cluster");
        }
        EmojiUnicode.Image ignored;
        Check(!EmojiUnicode.TryImage("❤\uFE0E", out ignored), "VS15 must stay text");
        Check(!EmojiUnicode.TryImage("❤", out ignored), "Text-default heart");
        Check(!EmojiUnicode.TryImage("1", out ignored), "ASCII must stay text");
        Check(!EmojiUnicode.TryImage("😀\u200D😀", out ignored), "Unknown sequence stays whole and unchanged");
        foreach (string unknown in new[] { "A️", "1️", "#️", "*️", "♊️️", "♊️‍♊️", "♊️🏽", "♊︎", "♊︎️", "👍🏽️", "♊️\u0301", "😀️" })
            Check(!EmojiUnicode.TryImage(unknown, out ignored), "Text variants and unsupported sequences stay text: " + unknown);
        Check(EmojiUnicode.TextElements("😀\u200D😀").Count == 1, "Unknown ZWJ edit boundary");
        Check(EmojiUnicode.CleanInput("a\ud83dX\udc00\0\n😀", false) == "aX😀", "Reject malformed input");

        var style = new EmojiStyle { Size = 16, Color = 0xFFFFFFFF };
        Func<string, EmojiStyle, float> measure = (s, f) => f.Size / 2f;
        var layout = EmojiLayout.Build("中😀文", style, 24, true, false, measure);
        Check(layout.Lines.Count == 2 && layout.Units[1].Width == 16, "Wrapping emoji is one cell");
        Check(layout.Hit(15, 0) == 1 && layout.Hit(23, 0) == 3, "Emoji midpoint hit test");
        Check(layout.Hit(0, 25) == 3, "Wrapped line hit test");
        float x, y, h;
        layout.Caret(3, out x, out y, out h);
        Check(x == 0 && y == 20 && h == 20, "Raw index maps to wrapped caret");
        layout = EmojiLayout.Build("<color=#ff0000><b>中</b><size=32>👍🏽</size></color>文", style, 200, true, true, measure);
        Check(layout.Units.Count == 3 && layout.Units[0].Style.Bold && layout.Units[0].Style.Color == 0xFF0000FF, "Rich styles");
        Check(layout.Units[1].Image != null && layout.Units[1].Style.Size == 32 && !layout.Units[1].Style.Bold, "Sized emoji");
        Check(layout.Units[2].Style.Size == 16 && layout.Units[2].Style.Color == 0xFFFFFFFF, "Style restoration");
        string reportedName = "<size=20><color=#5BC0EB>✿</color></size><size=18><b><color=#5BC0E>海</color></b></size><size=22><i><color=#FF1493>带</color></i></size><size=20><color=#FFD700>๑</color></size>";
        layout = EmojiLayout.Build("<color=#FFA500>" + reportedName + "</color>末", style, 2000, false, true, measure);
        Check(string.Concat(layout.Units.Select(u => u.Text)) == "✿海带๑末", "Reported five-digit player color never exposes tags");
        Check(layout.Units[0].Style.Color == 0x5BC0EBFF && layout.Units[1].Style.Color == 0xFFFFFFFF &&
            layout.Units[2].Style.Color == 0xFF1493FF && layout.Units[3].Style.Color == 0xFFD700FF &&
            layout.Units[4].Style.Color == style.Color, "Invalid nickname color is native white without changing valid sibling colors");
        Check(layout.Units[1].Style.Bold && layout.Units[1].Style.Size == 18 && layout.Units[2].Style.Italic &&
            layout.Units[2].Style.Size == 22 && !layout.Units[4].Style.Bold && !layout.Units[4].Style.Italic,
            "Invalid color preserves nested bold, italic, size and scope restoration");
        foreach (string invalidColor in new[] { "#5BC0E", "#GG0000", "#1234567", "unknown", "" })
        {
            string markup = "<color=#FFA500><color=" + invalidColor + ">海</color>带</color>";
            layout = EmojiLayout.Build(markup, style, 1000, false, true, measure);
            Check(string.Concat(layout.Units.Select(u => u.Text)) == "海带" && layout.Units[0].Style.Color == 0xFFFFFFFF && layout.Units[1].Style.Color == 0xFFA500FF,
                "Invalid color is white and restores the surrounding color on close: " + invalidColor);
            layout = EmojiLayout.Build(markup, style, 1000, false, false, measure);
            Check(string.Concat(layout.Units.Select(u => u.Text)) == markup, "Plain input retains raw invalid color markup: " + invalidColor);
        }
        layout = EmojiLayout.Build("<color=#F0A>甲</color><color=#F0A8>乙</color>", style, 1000, false, true, measure);
        Check(layout.Units.Count == 2 && layout.Units[0].Style.Color == 0xFF00AAFF && layout.Units[1].Style.Color == 0xFF00AA88,
            "Native three- and four-digit hex color shorthand");
        string reportedChat = "<size=25.22059><color=#00FF0C>·</color><color=#FF004E>✯</color><color=#94CBFF>熊</color><color=#F0935B>喵</color><color=#03FFFF>♪</color></size>  <color=#FFFFFF><size=25><color=#67909B>飞</color><color=#6E8D99>鱼</color><color=#748997>昨</color><color=#7A8595>天</color><color=#818193>你</color><color=#877D91>又</color><color=#8D798F>搞</color><color=#94758D>框</color><color=#9A718B>架</color><color=#A16E89>了</color><color=#A76A87>？</color><color=#AD6685>字</color><color=#B46283>体</color><color=#BA5E81>代</color><color=#C05A7F>码</color><color=#C7567D>都</color><color=#CD527A>显</color><color=#D44F78>示</color><color=#DA4B76>出</color><color=#E04774>来</color><color=#E74372>了</color></size></color>";
        CultureInfo previousCulture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
            layout = EmojiLayout.Build(reportedChat, style, 2000, false, true, measure);
            Check(string.Concat(layout.Units.Select(u => u.Text)) == "·✯熊喵♪  飞鱼昨天你又搞框架了？字体代码都显示出来了", "Reported decimal-size chat has no visible tags, independent of locale");
            Check(layout.Units.Take(5).All(u => u.Style.Size == 25) && layout.Units[2].Style.Color == 0x94CBFFFF, "Decimal nickname keeps size and per-character colors");
            Check(layout.Units[5].Style.Size == 16 && layout.Units[7].Style.Size == 25, "Decimal size closes before separately styled message");
            layout = EmojiLayout.Build("<size=25.9>中<size=32>👍🏽</size>文</size>末", style, 500, false, true, measure);
            Check(layout.Units.Count == 4 && layout.Units[0].Style.Size == 25 && layout.Units[1].Image != null && layout.Units[1].Style.Size == 32 &&
                layout.Units[2].Style.Size == 25 && layout.Units[3].Style.Size == 16, "Nested decimal, integer and emoji sizes restore correctly");
            layout = EmojiLayout.Build("<size=0.5>小</size><size=300.5>大</size>", style, 1000, false, true, measure);
            Check(layout.Units.Count == 2 && layout.Units[0].Style.Size == 1 && layout.Units[1].Style.Size == 300, "Decimal sizes keep existing size bounds");
            foreach (string invalid in new[] { "NaN", "Infinity", "invalid" })
            {
                string markup = "<size=" + invalid + ">中</size>";
                layout = EmojiLayout.Build(markup, style, 1000, false, true, measure);
                Check(string.Concat(layout.Units.Select(u => u.Text)) == markup, "Invalid size remains literal: " + invalid);
            }
        }
        finally { CultureInfo.CurrentCulture = previousCulture; }
        layout = EmojiLayout.Build("中♊️👍️🏽🏄️‍♀️文", style, 500, false, false, measure);
        Check(layout.Units.Count == 5 && layout.Units.Skip(1).Take(3).All(u => u.Image != null) && layout.Units[1].Text == "♊️" &&
            layout.Units[2].Text == "👍️🏽", "Variant rendering preserves raw Unicode and complete layout units");
        layout = EmojiLayout.Build("a\n", style, 200, true, false, measure);
        layout.Caret(2, out x, out y, out h);
        Check(x == 0 && y == 20 && layout.Lines.Count == 2, "Trailing newline caret");
        layout = EmojiLayout.Build("<b>😀</b>", style, 200, true, false, measure);
        Check(layout.Units.Count == 8 && layout.Units[3].Image != null, "Input markup is literal");

        foreach (string value in new[] { "🫶🇺🇸1111", "中文❤️👍🏽", "👨‍👩‍👧‍👦🇨🇳", new string('中', 40) + "👍🏽🇨🇳结尾" })
        {
            layout = EmojiLayout.Build(value, style, float.MaxValue, false, false, measure);
            float scroll = 0;
            var stops = EmojiUnicode.Boundaries(value);
            foreach (int stop in stops.Concat(stops.AsEnumerable().Reverse()))
            {
                layout.Caret(stop, out x, out y, out h);
                Check(layout.ScrollToCaret(999, x, layout.Width + 20) == 0, "Fitting emoji input never scrolls left");
                float previousScroll = scroll;
                Check(layout.ScrollToCaret(scroll, x, 1) == previousScroll, "Dummy layout viewport preserves scroll");
                scroll = layout.ScrollToCaret(scroll, x, 42);
                Check(scroll >= 0 && scroll <= Math.Max(0, layout.Width - 40), "Input scroll stays within text overflow");
                Check(x - scroll >= 0 && x - scroll <= 40, "Arrow navigation keeps whole-cluster caret visible");
            }
            Check(layout.ScrollToCaret(scroll, 0, 42) == 0, "Home restores the beginning of input");
        }
        layout = EmojiLayout.Build("😀", style, float.MaxValue, false, false, measure);
        Check(layout.ScrollToCaret(300, layout.Width, 210) == 0, "Replacing long input with short emoji resets scroll");

        foreach (string dll in args.Skip(1))
        {
            Console.WriteLine("Checking Mod metadata and separate offline assets: " + dll);
            var assembly = Assembly.LoadFile(Path.GetFullPath(dll));
            var assetAssembly = Assembly.LoadFile(Path.Combine(root, "YxModAssets/bin/Release/YxModAssets-x64.dll"));
            Type runtimeUnicode = assembly.GetType("YxModDll.Mod.Emoji.EmojiUnicode", true);
            const BindingFlags Static = BindingFlags.Static | BindingFlags.NonPublic;
            var runtimeBreaks = (IEnumerable<int>)runtimeUnicode.GetMethod("Boundaries", Static).Invoke(null, new object[] { "中👨‍👩‍👧‍👦👍🏽文" });
            Check(runtimeBreaks.SequenceEqual(new[] { 0, 1, 12, 16, 17 }), "Product Unicode boundaries");
            foreach (string sample in samples)
            {
                object[] parameters = { sample, null };
                Check((bool)runtimeUnicode.GetMethod("TryImage", Static).Invoke(null, parameters), "Product image lookup: " + sample);
            }
            Type runtimeLayout = assembly.GetType("YxModDll.Mod.Emoji.EmojiLayout", true);
            Type runtimeStyle = assembly.GetType("YxModDll.Mod.Emoji.EmojiStyle", true);
            object colorStyle = Activator.CreateInstance(runtimeStyle, true);
            runtimeStyle.GetField("Color", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(colorStyle, 0xFFA500FFu);
            Type colorStack = typeof(Stack<>).MakeGenericType(typeof(KeyValuePair<,>).MakeGenericType(typeof(string), runtimeStyle));
            object[] colorArgs = { "color=#5BC0E", colorStyle, Activator.CreateInstance(colorStack) };
            var applyTag = runtimeLayout.GetMethod("ApplyTag", Static);
            Check((bool)applyTag.Invoke(null, colorArgs) && (uint)runtimeStyle.GetField("Color", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(colorArgs[1]) == 0xFFFFFFFFu,
                "Product invalid player color is consumed and becomes native white");
            colorArgs[0] = "/color";
            Check((bool)applyTag.Invoke(null, colorArgs) && object.ReferenceEquals(colorArgs[1], colorStyle), "Product invalid color scope restores original style");
            object viewport = Activator.CreateInstance(runtimeLayout, true);
            runtimeLayout.GetField("Width", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(viewport, 48f);
            var scrollMethod = runtimeLayout.GetMethod("ScrollToCaret", BindingFlags.Instance | BindingFlags.NonPublic);
            Check((float)scrollMethod.Invoke(viewport, new object[] { 48f, 48f, 210f }) == 0, "Product fitting input scroll regression");
            Check((float)scrollMethod.Invoke(viewport, new object[] { 10f, 48f, 1f }) == 10, "Product dummy input viewport regression");
            runtimeLayout.GetField("Width", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(viewport, 300f);
            Check((float)scrollMethod.Invoke(viewport, new object[] { 999f, 300f, 100f }) == 202, "Product scroll clamps at text end");
            Check((float)scrollMethod.Invoke(viewport, new object[] { 202f, 0f, 100f }) == 0, "Product scroll returns to text start");
            foreach (string resource in Directory.GetFiles(data))
            {
                string name = Path.GetFileName(resource);
                if (name == "emoji-test.txt") continue;
                bool atlas = name.StartsWith("atlas-", StringComparison.Ordinal);
                if (atlas) Check(assembly.GetManifestResourceStream(EmojiUnicode.ResourcePrefix + name) == null, "Atlas must not bloat code update DLL: " + name);
                using (var stream = (atlas ? assetAssembly : assembly).GetManifestResourceStream(EmojiUnicode.ResourcePrefix + name))
                using (var sha = SHA256.Create())
                {
                    Check(stream != null, "Embedded resource missing: " + name);
                    Check(sha.ComputeHash(stream).SequenceEqual(sha.ComputeHash(File.ReadAllBytes(resource))), "Embedded resource differs: " + name);
                }
            }
        }
        Console.WriteLine("PASS: " + checks + " emoji checks; " + rgi + " RGI emoji; " + breakCases + " Unicode grapheme cases; " + presentationCases +
            " standard presentation cases; " + variantSequences + " selector insertions in known sequences");
    }
    private static bool Same(EmojiUnicode.Image a, EmojiUnicode.Image b)
    { return a.Page == b.Page && a.X == b.X && a.Y == b.Y; }
}
