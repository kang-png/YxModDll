using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using YxModDll.Mod.Pets;

namespace YxModDll.Mod
{
    internal sealed class RichChatSpan
    {
        internal int Start, End;
        internal string Hover, Action, Value;
    }

    // Data-only Minecraft-style components. Source ranges also index EmojiLayout,
    // so hit testing remains correct for wrapped text, tags and emoji clusters.
    internal sealed class RichChatMessage
    {
        internal const int MaxJsonLength = 4096;
        internal const int MaxTextLength = 2048;
        internal string Text, PlainText;
        internal readonly List<RichChatSpan> Spans = new List<RichChatSpan>();
        private static readonly Regex links = new Regex(@"https?://[^\s<>""\u200B]+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex tags = new Regex(@"</?(?:b|i|size|color)(?:=[^>]*)?>|<#[0-9a-fA-F]+>", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
        private static readonly Dictionary<string, string> colors = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            {"black", "#000000"}, {"dark_blue", "#0000AA"}, {"dark_green", "#00AA00"}, {"dark_aqua", "#00AAAA"},
            {"dark_red", "#AA0000"}, {"dark_purple", "#AA00AA"}, {"gold", "#FFAA00"}, {"gray", "#AAAAAA"},
            {"dark_gray", "#555555"}, {"blue", "#5555FF"}, {"green", "#55FF55"}, {"aqua", "#55FFFF"},
            {"red", "#FF5555"}, {"light_purple", "#FF55FF"}, {"yellow", "#FFFF55"}, {"white", "#FFFFFF"}
        };

        private sealed class Style
        {
            internal string Color, Hover, Action, Value;
            internal bool Bold, Italic;
            internal Style Copy() { return (Style)MemberwiseClone(); }
        }

        internal static bool TryParse(string json, bool hideColors, out RichChatMessage message, out string error)
        {
            message = null;
            error = null;
            if (string.IsNullOrWhiteSpace(json) || json.Length > MaxJsonLength)
            { error = "JSON 不能为空，最多 4096 个字符。"; return false; }
            try
            {
                var result = new RichChatMessage();
                var rendered = new StringBuilder();
                var plain = new StringBuilder();
                int components = 0;
                result.Append(PetJson.Parse(json), new Style(), rendered, plain, hideColors, 0, ref components);
                if (plain.Length == 0) throw new FormatException("消息正文不能为空。");
                result.Text = rendered.ToString(); result.PlainText = plain.ToString();
                result.DetectLinks();
                message = result;
                return true;
            }
            catch (FormatException ex) { error = "聊天 JSON 无效：" + ex.Message; return false; }
        }

        private void Append(object node, Style inherited, StringBuilder rendered, StringBuilder plain, bool hideColors, int depth, ref int count)
        {
            if (depth > 16 || ++count > 128) throw new FormatException("组件过多或嵌套超过 16 层。");
            var array = node as List<object>;
            if (array != null)
            {
                foreach (object child in array) Append(child, inherited, rendered, plain, hideColors, depth + 1, ref count);
                return;
            }
            var map = node as Dictionary<string, object>;
            var style = inherited.Copy();
            string text = node as string;
            if (map != null)
            {
                text = GetString(map, "text") ?? string.Empty;
                if (map.ContainsKey("color"))
                {
                    string color = GetString(map, "color");
                    if (color == "reset") style.Color = null;
                    else if (color != null && colors.TryGetValue(color, out string named)) style.Color = named;
                    else if (color != null && Regex.IsMatch(color, @"^#[0-9a-fA-F]{6}([0-9a-fA-F]{2})?$")) style.Color = color;
                    else throw new FormatException("color 必须是颜色名或 #RRGGBB。");
                }
                style.Bold = GetBool(map, "bold", style.Bold);
                style.Italic = GetBool(map, "italic", style.Italic);
                if (map.TryGetValue("hoverEvent", out object hover))
                {
                    var ev = hover as Dictionary<string, object>;
                    if (ev == null || GetString(ev, "action") != "show_text") throw new FormatException("hoverEvent 仅支持 show_text。");
                    ev.TryGetValue("value", out object value);
                    if (value == null) ev.TryGetValue("contents", out value);
                    var hoverText = new StringBuilder();
                    AppendHover(value, hoverText, 0);
                    style.Hover = hoverText.ToString();
                }
                if (map.TryGetValue("clickEvent", out object click))
                {
                    var ev = click as Dictionary<string, object>;
                    if (ev == null) throw new FormatException("clickEvent 格式错误。");
                    style.Action = GetString(ev, "action"); style.Value = GetString(ev, "value");
                    if (!IsAllowedAction(style.Action, style.Value)) throw new FormatException("点击事件或目标无效。支持 http(s) 链接、建议命令、复制和传送邀请命令。");
                }
            }
            else if (text == null) throw new FormatException("组件必须是字符串、对象或数组。");

            if (plain.Length + text.Length > MaxTextLength) throw new FormatException("消息正文最多 2048 个字符。");
            plain.Append(text);
            if (!hideColors && style.Color != null) rendered.Append("<color=").Append(style.Color).Append('>');
            if (!hideColors && style.Bold) rendered.Append("<b>");
            if (!hideColors && style.Italic) rendered.Append("<i>");
            int start = rendered.Length;
            // Break recognized Unity tags inside literal JSON text without changing
            // what the player sees. Formatting belongs to component properties.
            rendered.Append(text.Replace("<", "<\u200B"));
            if (rendered.Length > start && (style.Hover != null || style.Action != null))
                Spans.Add(new RichChatSpan { Start = start, End = rendered.Length, Hover = style.Hover, Action = style.Action, Value = style.Value });
            if (!hideColors && style.Italic) rendered.Append("</i>");
            if (!hideColors && style.Bold) rendered.Append("</b>");
            if (!hideColors && style.Color != null) rendered.Append("</color>");
            if (map != null && map.TryGetValue("extra", out object extra))
            {
                if (!(extra is List<object>)) throw new FormatException("extra 必须是数组。");
                Append(extra, style, rendered, plain, hideColors, depth + 1, ref count);
            }
        }

        private static void AppendHover(object node, StringBuilder text, int depth)
        {
            if (depth > 16 || text.Length > 1024) throw new FormatException("悬浮说明过长。");
            if (node is string value) text.Append(value);
            else if (node is List<object> array) foreach (object child in array) AppendHover(child, text, depth + 1);
            else if (node is Dictionary<string, object> map)
            {
                text.Append(GetString(map, "text"));
                if (map.TryGetValue("extra", out object extra)) AppendHover(extra, text, depth + 1);
            }
            else throw new FormatException("悬浮说明必须是文本组件。");
            if (text.Length > 1024) throw new FormatException("悬浮说明最多 1024 个字符。");
        }

        private static string GetString(Dictionary<string, object> map, string key)
        {
            if (!map.TryGetValue(key, out object value) || value == null) return null;
            if (!(value is string)) throw new FormatException(key + " 必须是字符串。");
            return (string)value;
        }
        private static bool GetBool(Dictionary<string, object> map, string key, bool fallback)
        {
            if (!map.TryGetValue(key, out object value)) return fallback;
            if (!(value is bool)) throw new FormatException(key + " 必须是布尔值。");
            return (bool)value;
        }

        internal static bool TryUrl(string value, out string url)
        {
            url = null;
            if (string.IsNullOrWhiteSpace(value) || value.Length > 2048) return false;
            foreach (char c in value) if (char.IsControl(c) || char.IsWhiteSpace(c) || c == '<' || c == '>') return false;
            if (!Uri.TryCreate(value, UriKind.Absolute, out Uri uri) || (uri.Scheme != "https" && uri.Scheme != "http") || string.IsNullOrEmpty(uri.Host) || uri.UserInfo.Length != 0) return false;
            url = uri.AbsoluteUri; return true;
        }

        internal static bool IsInvitationCommand(string command)
        {
            string[] parts = (command ?? "").Trim().TrimStart('/').Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0) return false;
            string verb = parts[0].ToLowerInvariant();
            if (verb == "tpaccept" || verb == "tpdeny")
                return parts.Length == 2 && Guid.TryParseExact(parts[1], "N", out Guid ignored);
            return (verb == "tpa" || verb == "tpahere") && parts.Length == 2
                && int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out int id) && id > 0;
        }
        internal static bool IsAllowedAction(string action, string value)
        {
            if (value == null || value.Length > MaxTextLength) return false;
            switch (action)
            {
                case "open_url": return TryUrl(value, out string ignored);
                case "suggest_command": case "copy_to_clipboard": return true;
                case "run_command": return IsInvitationCommand(value);
                default: return false;
            }
        }

        internal static RichChatMessage FromText(string value)
        {
            var message = new RichChatMessage { Text = value ?? "", PlainText = tags.Replace(value ?? "", "").Replace("\u200B", "") };
            message.DetectLinks(); return message;
        }

        internal void DetectLinks()
        {
            foreach (Match match in links.Matches(Text))
            {
                string candidate = match.Value.TrimEnd('.', ',', ';', '!', '?', ')', ']', '}', '。', '，', '；', '！', '、');
                int end = match.Index + candidate.Length;
                if (!TryUrl(candidate, out string url) || Spans.Exists(s => s.Start < end && s.End > match.Index && s.Action != null)) continue;
                Spans.Insert(0, new RichChatSpan { Start = match.Index, End = end, Action = "open_url", Value = url, Hover = "点击打开链接\n" + url });
            }
        }

        internal void Prefix(string prefix, string hover)
        {
            foreach (RichChatSpan span in Spans) { span.Start += prefix.Length; span.End += prefix.Length; }
            if (!string.IsNullOrEmpty(hover)) Spans.Add(new RichChatSpan { Start = 0, End = prefix.Length, Action = "player", Hover = hover });
            Text = prefix + Text;
        }

        internal RichChatSpan SpanAt(int sourceIndex)
        {
            RichChatSpan hover = null;
            foreach (RichChatSpan span in Spans)
            {
                if (sourceIndex < span.Start || sourceIndex >= span.End) continue;
                if (span.Action != null) return span;
                if (hover == null) hover = span;
            }
            return hover;
        }

        internal static string Quote(string value)
        {
            var result = new StringBuilder("\"");
            foreach (char c in value ?? "")
            {
                if (c == '"' || c == '\\') result.Append('\\').Append(c);
                else if (c < 32) result.Append("\\u").Append(((int)c).ToString("x4"));
                else result.Append(c);
            }
            return result.Append('"').ToString();
        }
    }
}
