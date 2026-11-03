using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine.Networking;
using YxModDll.Mod;

static class ChatTranslationTests
{
    static int checks;
    static readonly Type Service = typeof(ChatTranslationService);
    static object Call(string name, params object[] args) => Service.GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, args);
    static void Check(bool condition, string message) { checks++; if (!condition) throw new Exception(message); }
    static void Reset()
    {
        ((IDictionary)Service.GetField("translationCache", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null)).Clear();
        Array.Clear((Array)Service.GetField("providerRetryAfter", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null), 0, 3);
        Array.Clear((Array)Service.GetField("providerErrors", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null), 0, 3);
        UnityEngine.Time.realtimeSinceStartup = 0;
        UnityWebRequest.Urls.Clear();
        UnityWebRequest.Respond = url => new Reply(200, "{\"translated_text\":\"译文\"}");
        Chat.Sent.Clear(); Multiplayer.NetChat.Lines.Clear(); ChatRecordsUI.Routines.Clear();
        UI_SheZhi.ChatTranslationProviderIndex = 3;
        UI_SheZhi.ChatTranslateSendMode = 1;
        UI_SheZhi.ChatBilingualDisplayEnabled = UI_SheZhi.ChatAutoTranslateOutgoingEnabled = true;
    }
    public static void Run(IEnumerator routine)
    {
        try { while (routine.MoveNext()) if (routine.Current is IEnumerator nested) Run(nested); }
        finally { (routine as IDisposable)?.Dispose(); }
    }
    static string Translate(string text, string target, int provider)
    {
        string result = null;
        Run((IEnumerator)Call("TranslateTextCoroutine", text, target, provider, new Action<string>(s => result = s)));
        return result;
    }
    public static string Query(string url, string key)
    {
        foreach (string pair in new Uri(url).Query.TrimStart('?').Split('&'))
        {
            string[] parts = pair.Split(new[] { '=' }, 2);
            if (parts[0] == key) return Uri.UnescapeDataString(parts[1]);
        }
        return null;
    }
    static int Main()
    {
        try
        {
            Reset();
            foreach (string s in new[] { "", "  ", "/help", "q", "Q", "up", "ifg", "123", "😀！？", "【译-中文】你好" })
                Check(!ChatTranslationService.ShouldTranslateText(s), "Should skip: " + s);
            foreach (string s in new[] { "hi", "你好", "今日は遊ぼう", "Hola amigo", "ㄱ", "help 😀" })
                Check(ChatTranslationService.ShouldTranslateText(s), "Real text was skipped: " + s);
            Check((string)Call("DetectTranslationSourceLanguage", "今日は一緒に遊びましょう") == "ja", "Kanji masked Japanese kana");
            Check((string)Call("DetectTranslationSourceLanguage", "ﾊﾛｰ 世界") == "ja", "Half-width kana missed");
            Check((string)Call("DetectTranslationSourceLanguage", "中文 한국어") == "ko", "Han masked Hangul");
            Check((string)Call("DetectTranslationSourceLanguage", "ㄱㄴ") == "ko", "Korean jamo missed");
            Check((string)Call("DetectTranslationSourceLanguage", "你好") == "zh-CN", "Chinese detection changed");

            Check((string)Call("ParseSimplyTranslatedText", "{\"translated_text\":\"\\u4f60\\u597d\\n\\\"ok\\\"\\/\\\\\\ud83d\\ude00\"}") == "你好\n\"ok\"/\\😀", "JSON escapes corrupted");
            foreach (string bad in new[] { "\\q", "\\uZZZZ", "\\u123", "trailing\\" })
                Check(Call("DecodeJsonString", bad) == null, "Malformed JSON escape did not fail cleanly");
            Check(Call("ParseMyMemoryTranslatedText", "{\"responseData\":{\"translatedText\":\"WARNING\"},\"responseStatus\":429}") == null, "Quota warning treated as translation");
            Check(Call("ParseMyMemoryTranslatedText", "{\"matches\":[{\"translatedText\":\"bad\"}]}") == null, "Missing response status accepted");
            Check((string)Call("ParseMyMemoryTranslatedText", "{\"responseData\":{\"translatedText\":\"hello\"},\"responseStatus\":200}") == "hello", "Valid MyMemory result rejected");

            foreach (string text in new[] { new string('中', 401), new string('a', 499) + "😀 hello。测试", new string('a', 1300), "hello world. " + new string('文', 400) })
            {
                var joined = new StringBuilder();
                foreach (string segment in (IEnumerable<string>)Call("SplitTranslationText", text, 500))
                {
                    Check(segment.Length > 0 && Encoding.UTF8.GetByteCount(segment) <= 500, "Segment exceeds UTF-8 byte limit");
                    Check(!char.IsHighSurrogate(segment[segment.Length - 1]) && !char.IsLowSurrogate(segment[0]), "Split a surrogate pair");
                    joined.Append(segment);
                }
                Check(joined.ToString() == text, "Chunking lost input");
            }

            Reset();
            Check(Translate("今日は一緒に遊ぼう", "zh", 3) == "译文", "Japanese to Chinese was skipped");
            Check(UnityWebRequest.Urls.Count == 1 && Query(UnityWebRequest.Urls[0], "engine") == "iciba", "Automatic mode chose wrong engine");
            Check(Query(UnityWebRequest.Urls[0], "from") == "auto" && Query(UnityWebRequest.Urls[0], "to") == "zh", "iCIBA language mapping wrong");
            Translate("今日は一緒に遊ぼう", "zh", 3);
            Check(UnityWebRequest.Urls.Count == 1, "Successful result was not cached");
            Translate("Hola amigo", "en", 3);
            Check(UnityWebRequest.Urls.Count == 2 && Query(UnityWebRequest.Urls[1], "from") == "auto", "Latin source was incorrectly skipped as English");
            Translate("你好 hello", "zh", 3);
            Check(UnityWebRequest.Urls.Count == 3, "Mixed language was skipped as same language");

            Reset();
            UnityWebRequest.Respond = url => Query(url, "engine") == "google" ? new Reply(200, "{\"translated_text\":\"\"}") : new Reply(200, "{\"translated_text\":\"成功\"}");
            Check(Translate("first", "zh", 1) == "成功", "Empty Google result did not fall back");
            Check(UnityWebRequest.Urls.Count == 2 && ChatTranslationService.LastStatus.Contains("自动切换"), "Fallback status missing");
            Translate("second", "zh", 1);
            Check(UnityWebRequest.Urls.Count == 3 && Query(UnityWebRequest.Urls[2], "engine") == "iciba", "Failed provider blocked next message");
            UnityEngine.Time.realtimeSinceStartup = 61;
            Translate("third", "zh", 1);
            Check(UnityWebRequest.Urls.Count == 5, "Failed provider never retried");

            Reset();
            UnityWebRequest.Respond = url => url.Contains("mymemory") ? new Reply(200, "{\"responseStatus\":429,\"responseData\":{\"translatedText\":\"WARNING\"}}") : new Reply(200, "{\"translated_text\":\"成功\"}");
            Check(Translate("hello", "zh", 0) == "成功", "Application quota error did not fall back");
            UnityEngine.Time.realtimeSinceStartup = 70;
            Translate("world", "zh", 0);
            Check(UnityWebRequest.Urls.Count == 3, "Quota cooldown too short");
            UnityEngine.Time.realtimeSinceStartup = 601;
            Translate("retry", "zh", 0);
            Check(UnityWebRequest.Urls.Count == 5, "Quota cooldown never expires");

            Reset();
            UnityWebRequest.Respond = url => new Reply(200, "{\"responseData\":{\"translatedText\":\"Tom &amp; Jerry\"},\"responseStatus\":200}");
            Check(Translate(new string('中', 401), "en", 0) == "Tom & Jerry Tom & Jerry Tom & Jerry", "Long MyMemory result or HTML entities broken");
            Check(UnityWebRequest.Urls.Count == 3, "Long message was not split");
            foreach (string url in UnityWebRequest.Urls) Check(Encoding.UTF8.GetByteCount(Query(url, "q")) <= 500, "Actual request exceeds MyMemory limit");

            Reset();
            int calls = 0;
            UnityWebRequest.Respond = url => ++calls == 1 ? new Reply(200, "{\"responseData\":{\"translatedText\":\"部分译文\"},\"responseStatus\":200}") :
                url.Contains("mymemory") ? new Reply(500, "") : new Reply(200, "{\"translated_text\":\"完整译文\"}");
            Check(Translate(new string('中', 401), "en", 0) == "完整译文", "Partial translation leaked after later chunk failure");
            Check(Query(UnityWebRequest.Urls[2], "text").Length == 401, "Fallback did not receive full input");

            Reset();
            UnityWebRequest.Respond = url => new Reply(503, "");
            Check(Translate("failure", "zh", 3) == null, "Total outage returned a translation");
            Check(ChatTranslationService.LastStatus.Contains("翻译失败"), "Total failure invisible");
            int before = UnityWebRequest.Urls.Count;
            Translate("failure", "zh", 3);
            Check(UnityWebRequest.Urls.Count == before, "Outage retried every message");
            UnityEngine.Time.realtimeSinceStartup = 61;
            UnityWebRequest.Respond = url => new Reply(200, "{\"translated_text\":\"恢复\"}");
            Check(Translate("failure", "zh", 3) == "恢复", "Failure was cached permanently");

            Reset();
            UnityWebRequest.Respond = url => new Reply(503, "");
            ChatTranslationService.QueueOutgoingTranslation("original", true);
            ChatTranslationService.QueueOutgoingTranslation("next", true);
            Check(ChatRecordsUI.Routines.Count == 2, "Outgoing queue did not recover");
            Check(Chat.Sent.Count == 2 && Chat.Sent[0] == "original" && Chat.Sent[1] == "next", "Translation-only mode lost the original on failure");
            Reset();
            ChatTranslationService.QueueIncomingTranslation("玩家", "hello");
            Check(Multiplayer.NetChat.Lines.Count == 1 && Multiplayer.NetChat.Lines[0].Contains("玩家: 译文"), "Incoming translated line or nickname wrong");
            UnityWebRequest.Respond = url => new Reply(200, "{\"translated_text\":\"same\"}");
            ChatTranslationService.QueueIncomingTranslation("玩家", "same");
            Check(Multiplayer.NetChat.Lines.Count == 1, "Unchanged text printed as duplicate translation");
            Check(ChatTranslationService.LastStatus.Contains("接口返回原文"), "Unchanged response reported as successful translation");
            int unchangedRequests = UnityWebRequest.Urls.Count;
            ChatTranslationService.QueueIncomingTranslation("玩家", "same");
            Check(UnityWebRequest.Urls.Count == unchangedRequests + 1, "Unchanged response was permanently cached");
            Reset();
            UnityWebRequest.Respond = url => new Reply(503, "");
            UI_SheZhi.ChatTranslateSendMode = 0;
            ChatTranslationService.QueueOutgoingTranslation("already sent", true);
            Check(Chat.Sent.Count == 0, "Original+translation mode duplicated original on failure");
            Reset();
            UnityWebRequest.Respond = url => Query(url, "engine") == "iciba" ? new Reply(200, "{\"translated_text\":\"\\q\"}") :
                new Reply(200, "{\"responseData\":{\"translatedText\":\"恢复译文\"},\"responseStatus\":200}");
            ChatTranslationService.QueueOutgoingTranslation("malformed first reply", true);
            Check(Chat.Sent.Count == 1 && Chat.Sent[0].Contains("恢复译文"), "Malformed response stopped outgoing queue");
            Console.WriteLine("PASS: " + checks + " chat translation checks (language detection, UTF-8 chunks, JSON, fallback, cooldown, cache and queues)");
            return 0;
        }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
    }
}

class Reply
{
    public readonly int Status; public readonly string Text;
    public Reply(int status, string text) { Status = status; Text = text; }
}
namespace UnityEngine
{
    static class Time { public static float realtimeSinceStartup; }
    static class Debug { public static void LogWarning(string text) { } }
}
namespace UnityEngine.Networking
{
    class DownloadHandler { public string text; }
    class UnityWebRequest : IDisposable
    {
        public static readonly List<string> Urls = new List<string>();
        public static Func<string, Reply> Respond;
        readonly string url;
        public int timeout;
        public long responseCode;
        public string error;
        public bool isNetworkError => false;
        public bool isHttpError => responseCode >= 400;
        public readonly DownloadHandler downloadHandler = new DownloadHandler();
        UnityWebRequest(string url) { this.url = url; }
        public static UnityWebRequest Get(string url) => new UnityWebRequest(url);
        public static string EscapeURL(string s) => Uri.EscapeDataString(s);
        public object SendWebRequest()
        {
            Urls.Add(url);
            Reply reply = Respond(url);
            responseCode = reply.Status; downloadHandler.text = reply.Text;
            error = isHttpError ? "HTTP " + responseCode : null;
            return null;
        }
        public void Dispose() { }
    }
}
namespace Multiplayer
{
    static class NetChat { public static readonly List<string> Lines = new List<string>(); public static void Print(string s) => Lines.Add(s); }
}
namespace YxModDll.Mod
{
    enum ChatRecordEntryKind { PlayerChat, Translation }
    static class ChatRecordContext { public static void MarkNextPrintedLine(ChatRecordEntryKind kind) { } }
    static class Chat
    {
        public static readonly List<string> Sent = new List<string>();
        public static string QuDiaoDaiMa(string text, string replacement) => Regex.Replace(text, "<[^>]+>", replacement);
        public static void SendSingleLine(string s, bool format, ChatRecordEntryKind kind, bool command) => Sent.Add(s);
    }
    static class ChatRecordsUI
    {
        public static readonly List<IEnumerator> Routines = new List<IEnumerator>();
        public static bool TryRunCoroutine(IEnumerator r) { Routines.Add(r); ChatTranslationTests.Run(r); return true; }
        public static void ShowTranslationStatus(string message) { }
    }
    static class UI_SheZhi
    {
        public static bool ChatBilingualDisplayEnabled, ChatAutoTranslateOutgoingEnabled;
        public static int ChatTranslationProviderIndex, ChatTranslateSendMode;
        public static int NormalizeChatTranslationProviderIndex(int i) => Math.Max(0, Math.Min(3, i));
        public static int NormalizeChatTranslateSendMode(int i) => i;
        public static string GetChatReceiveTranslationTargetCode() => "zh";
        public static string GetChatReceiveTranslationTargetLabel() => "中文";
        public static string GetChatOutgoingTranslationTargetCode() => "zh";
        public static string GetChatOutgoingTranslationTargetLabel() => "中文";
    }
}
