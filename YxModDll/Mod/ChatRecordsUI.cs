using Multiplayer;
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;

namespace YxModDll.Mod
{
    internal enum ChatRecordEntryKind
    {
        Unknown = 0,
        PlayerChat,
        Tip,
        Translation,
    }

    internal static class ChatRecordContext
    {
        private static readonly Queue<ChatRecordEntryKind> pendingChatEntries = new Queue<ChatRecordEntryKind>();
        private static readonly Queue<ChatRecordEntryKind> pendingPrintedEntries = new Queue<ChatRecordEntryKind>();
        private static readonly object contextSyncRoot = new object();

        public static void MarkNextChatLine(ChatRecordEntryKind kind)
        {
            lock (contextSyncRoot)
            {
                pendingChatEntries.Enqueue(kind);
            }
        }

        public static void MarkNextPrintedLine(ChatRecordEntryKind kind)
        {
            lock (contextSyncRoot)
            {
                pendingPrintedEntries.Enqueue(kind);
            }
        }

        public static ChatRecordEntryKind ConsumeNextChatLine()
        {
            lock (contextSyncRoot)
            {
                return pendingChatEntries.Count > 0 ? pendingChatEntries.Dequeue() : ChatRecordEntryKind.Unknown;
            }
        }

        public static ChatRecordEntryKind ConsumeNextPrintedLine()
        {
            lock (contextSyncRoot)
            {
                return pendingPrintedEntries.Count > 0 ? pendingPrintedEntries.Dequeue() : ChatRecordEntryKind.Unknown;
            }
        }
    }

    public static class ChatRecordManager
    {
        private const int MaxRecentEntries = 200;
        private const int DuplicateWindowMs = 250;
        private const int RetentionDays = 7;
        private static readonly Queue<string> recentEntries = new Queue<string>(MaxRecentEntries + 1);
        private static readonly Regex RichTextRegex = new Regex("<.*?>", RegexOptions.Compiled);
        private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(false);
        private static readonly object syncRoot = new object();

        private static StreamWriter writer;
        private static string cachedHistoryText = "当前会话还没有聊天记录。";
        private static string currentDateKey;
        private static string currentFilePath;
        private static string currentSessionStamp;
        private static string lastRecordedLine;
        private static int lastRecordedTick;
        private static bool historyDirty = true;
        private static bool cleanupAttempted;

        public static void RecordChatLine(string nick, string msg)
        {
            RecordChatLine(0, nick, msg);
        }

        public static void RecordChatLine(uint clientId, string nick, string msg)
        {
            ChatRecordEntryKind kind = ChatRecordContext.ConsumeNextChatLine();
            if (!ShouldRecordChatLine(kind, nick, msg))
            {
                return;
            }

            string line = BuildChatLine(nick, msg, ResolvePlayerInfo(clientId));
            if (string.IsNullOrEmpty(line))
            {
                return;
            }

            RecordInternal(line);
        }

        public static void RecordPrintedLine(string text)
        {
            ChatRecordEntryKind kind = ChatRecordContext.ConsumeNextPrintedLine();
            if (!ShouldRecordPrintedLine(kind, text))
            {
                return;
            }

            string cleanText = Sanitize(text);
            if (string.IsNullOrEmpty(cleanText))
            {
                return;
            }

            RecordInternal(cleanText);
        }

        public static string GetHistoryText()
        {
            lock (syncRoot)
            {
                if (!historyDirty)
                {
                    return cachedHistoryText;
                }

                if (recentEntries.Count == 0)
                {
                    cachedHistoryText = "当前会话还没有聊天记录。";
                    historyDirty = false;
                    return cachedHistoryText;
                }

                StringBuilder builder = new StringBuilder(recentEntries.Count * 32);
                foreach (string entry in recentEntries)
                {
                    builder.AppendLine(entry);
                }

                cachedHistoryText = builder.ToString();
                historyDirty = false;
                return cachedHistoryText;
            }
        }

        public static string GetCurrentFilePath()
        {
            lock (syncRoot)
            {
                return string.IsNullOrEmpty(currentFilePath)
                    ? Path.Combine(GetRootFolderPath(), DateTime.Now.ToString("yyyy-MM-dd"))
                    : currentFilePath;
            }
        }

        public static void Shutdown()
        {
            lock (syncRoot)
            {
                DisposeWriter();
            }
        }

        public static string[] GetRecentEntries(int count)
        {
            lock (syncRoot)
            {
                if (count <= 0 || recentEntries.Count == 0)
                {
                    return Array.Empty<string>();
                }

                string[] snapshot = new string[recentEntries.Count];
                recentEntries.CopyTo(snapshot, 0);

                int start = Mathf.Max(0, snapshot.Length - count);
                int length = snapshot.Length - start;
                string[] result = new string[length];
                Array.Copy(snapshot, start, result, 0, length);
                return result;
            }
        }

        private static string BuildChatLine(string nick, string msg, ChatRecordPlayerInfo playerInfo)
        {
            string cleanNick = Sanitize(nick);
            string cleanMsg = Sanitize(msg);
            string prefix = playerInfo.BuildPrefix();

            if (string.IsNullOrEmpty(cleanNick))
            {
                return prefix + cleanMsg;
            }

            if (string.IsNullOrEmpty(cleanMsg))
            {
                return prefix + cleanNick;
            }

            return prefix + cleanNick + " : " + cleanMsg;
        }

        private static bool ShouldRecordChatLine(ChatRecordEntryKind kind, string nick, string msg)
        {
            if (kind == ChatRecordEntryKind.Tip || kind == ChatRecordEntryKind.Translation)
            {
                return false;
            }

            if (kind == ChatRecordEntryKind.PlayerChat)
            {
                return !ChatTranslationService.IsTranslatedMessage(msg) && !ChatTranslationService.IsTranslatedMessage(nick);
            }

            return !string.IsNullOrWhiteSpace(msg)
                && !ChatTranslationService.IsTranslatedMessage(msg)
                && !ChatTranslationService.IsTranslatedMessage(nick);
        }

        private static bool ShouldRecordPrintedLine(ChatRecordEntryKind kind, string text)
        {
            if (kind == ChatRecordEntryKind.PlayerChat)
            {
                return !ChatTranslationService.IsTranslatedMessage(text);
            }

            return false;
        }

        private static string Sanitize(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return string.Empty;
            }

            string cleanValue = RichTextRegex.Replace(value, string.Empty);
            cleanValue = cleanValue.Replace('\r', ' ').Replace('\n', ' ').Trim();
            return cleanValue;
        }

        private static ChatRecordPlayerInfo ResolvePlayerInfo(uint clientId)
        {
            NetPlayer player = FindPlayerByClientId(clientId);
            NetHost host = player != null ? player.host : null;
            if (host == null)
            {
                host = FindHostByClientId(clientId);
            }

            if (player == null)
            {
                player = FindFirstPlayer(host);
            }

            if (player == null)
            {
                return ChatRecordPlayerInfo.Empty;
            }

            int playerIndex = player.human != null ? UI.GetHumanListIndex(player.human, true) : -1;
            string playerName = ResolvePlayerName(host, player);
            return new ChatRecordPlayerInfo(playerName, playerIndex);
        }

        private static NetPlayer FindPlayerByClientId(uint clientId)
        {
            if (clientId == 0 || NetGame.instance == null)
            {
                return null;
            }

            NetPlayer player = FindPlayerByClientId(NetGame.instance.players, clientId);
            if (player != null)
            {
                return player;
            }

            if (Human.all != null)
            {
                for (int i = 0; i < Human.all.Count; i++)
                {
                    Human human = Human.all[i];
                    if (human == null || human.player == null || !PlayerMatchesClientId(human.player, clientId))
                    {
                        continue;
                    }

                    return human.player;
                }
            }

            return null;
        }

        private static NetPlayer FindPlayerByClientId(IList<NetPlayer> players, uint clientId)
        {
            if (players == null)
            {
                return null;
            }

            NetPlayer fallback = null;
            for (int i = 0; i < players.Count; i++)
            {
                NetPlayer player = players[i];
                if (player == null || !PlayerMatchesClientId(player, clientId))
                {
                    continue;
                }

                if (player.human != null)
                {
                    return player;
                }

                if (fallback == null)
                {
                    fallback = player;
                }
            }

            return fallback;
        }

        private static bool PlayerMatchesClientId(NetPlayer player, uint clientId)
        {
            if (player == null)
            {
                return false;
            }

            if (player.netId == clientId)
            {
                return true;
            }

            return player.host != null && player.host.hostId == clientId;
        }

        private static string ResolvePlayerName(NetHost host, NetPlayer player)
        {
            if (player == null)
            {
                return string.Empty;
            }

            string steamId = player.skinUserId;
            string playerName = NormalizePlayerName(host != null ? host.name : null);
            if (!string.IsNullOrEmpty(playerName))
            {
                UI_SheZhi.RememberPlayerName(steamId, playerName);
                return playerName;
            }

            if (UI_SheZhi.TryGetCachedPlayerName(steamId, out playerName))
            {
                return NormalizePlayerName(playerName);
            }

            return string.Empty;
        }

        private static string NormalizePlayerName(string playerName)
        {
            if (string.IsNullOrWhiteSpace(playerName))
            {
                return string.Empty;
            }

            return playerName.Replace('\r', ' ').Replace('\n', ' ').Trim();
        }

        private static NetHost FindHostByClientId(uint clientId)
        {
            if (clientId == 0 || NetGame.instance == null)
            {
                return null;
            }

            NetHost host = NetGame.instance.FindReadyHost(clientId);
            if (host != null)
            {
                return host;
            }

            host = NetGame.instance.FindAnyHost(clientId);
            if (host != null)
            {
                return host;
            }

            if (NetGame.instance.local != null && NetGame.instance.local.hostId == clientId)
            {
                return NetGame.instance.local;
            }

            if (NetGame.instance.server != null && NetGame.instance.server.hostId == clientId)
            {
                return NetGame.instance.server;
            }

            return null;
        }

        private static NetPlayer FindFirstPlayer(NetHost host)
        {
            if (host == null || host.players == null)
            {
                return null;
            }

            NetPlayer fallback = null;
            for (int i = 0; i < host.players.Count; i++)
            {
                NetPlayer player = host.players[i];
                if (player == null)
                {
                    continue;
                }

                if (fallback == null)
                {
                    fallback = player;
                }

                if (player.human != null)
                {
                    return player;
                }
            }

            return fallback;
        }

        private readonly struct ChatRecordPlayerInfo
        {
            public static readonly ChatRecordPlayerInfo Empty = new ChatRecordPlayerInfo(null, -1);

            public ChatRecordPlayerInfo(string playerName, int playerIndex)
            {
                PlayerName = playerName;
                PlayerIndex = playerIndex;
            }

            private string PlayerName { get; }
            private int PlayerIndex { get; }

            public string BuildPrefix()
            {
                bool hasPlayerName = !string.IsNullOrWhiteSpace(PlayerName);
                bool hasPlayerIndex = PlayerIndex >= 0;
                if (!hasPlayerName && !hasPlayerIndex)
                {
                    return string.Empty;
                }

                StringBuilder builder = new StringBuilder(40);
                builder.Append("[");
                if (hasPlayerName)
                {
                    builder.Append(PlayerName.Trim());
                }

                if (hasPlayerIndex)
                {
                    if (hasPlayerName)
                    {
                        builder.Append("/");
                    }

                    builder.Append(PlayerIndex);
                }

                builder.Append("] ");
                return builder.ToString();
            }
        }

        private static void RecordInternal(string content)
        {
            lock (syncRoot)
            {
                int tick = Environment.TickCount;
                if (content == lastRecordedLine && unchecked(tick - lastRecordedTick) < DuplicateWindowMs)
                {
                    return;
                }

                lastRecordedLine = content;
                lastRecordedTick = tick;

                string line = "[" + DateTime.Now.ToString("HH:mm:ss") + "] " + content;

                recentEntries.Enqueue(line);
                while (recentEntries.Count > MaxRecentEntries)
                {
                    recentEntries.Dequeue();
                }
                historyDirty = true;

                EnsureWriter();
                if (writer == null)
                {
                    return;
                }

                writer.WriteLine(line);
                writer.Flush();
            }
        }

        private static void EnsureWriter()
        {
            string dateKey = DateTime.Now.ToString("yyyy-MM-dd");
            if (writer != null && currentDateKey == dateKey)
            {
                return;
            }

            DisposeWriter();

            try
            {
                currentDateKey = dateKey;
                currentSessionStamp = DateTime.Now.ToString("HH-mm-ss");

                string rootFolderPath = GetRootFolderPath();
                TryCleanupExpiredFolders(rootFolderPath);

                string folderPath = Path.Combine(rootFolderPath, currentDateKey);
                Directory.CreateDirectory(folderPath);

                currentFilePath = Path.Combine(folderPath, currentSessionStamp + ".txt");
                FileStream stream = new FileStream(currentFilePath, FileMode.Append, FileAccess.Write, FileShare.ReadWrite);
                writer = new StreamWriter(stream, Utf8NoBom);
                writer.WriteLine("=== 会话开始 " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " ===");
                writer.Flush();
            }
            catch (Exception ex)
            {
                currentFilePath = null;
                writer = null;
                Debug.LogError("[YxMod][ChatRecord] 初始化聊天记录文件失败: " + ex.Message);
            }
        }

        private static string GetRootFolderPath()
        {
            try
            {
                string gameRoot = Path.GetDirectoryName(Application.dataPath);
                if (!string.IsNullOrEmpty(gameRoot))
                {
                    return Path.Combine(gameRoot, "YxMod聊天记录");
                }
            }
            catch
            {
            }

            return Path.Combine(Environment.CurrentDirectory, "YxMod聊天记录");
        }

        private static void TryCleanupExpiredFolders(string rootFolderPath)
        {
            if (cleanupAttempted)
            {
                return;
            }

            cleanupAttempted = true;

            try
            {
                if (string.IsNullOrEmpty(rootFolderPath) || !Directory.Exists(rootFolderPath))
                {
                    return;
                }

                string[] directories = Directory.GetDirectories(rootFolderPath);
                DateTime cutoffDate = DateTime.Today.AddDays(-RetentionDays);

                for (int i = 0; i < directories.Length; i++)
                {
                    string directoryPath = directories[i];
                    string folderName = Path.GetFileName(directoryPath);
                    DateTime folderDate;
                    if (!DateTime.TryParseExact(folderName, "yyyy-MM-dd", null, System.Globalization.DateTimeStyles.None, out folderDate))
                    {
                        continue;
                    }

                    if (folderDate < cutoffDate)
                    {
                        Directory.Delete(directoryPath, true);
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[YxMod][ChatRecord] 清理旧聊天记录失败: " + ex.Message);
            }
        }

        private static void DisposeWriter()
        {
            if (writer == null)
            {
                return;
            }

            try
            {
                writer.Flush();
                writer.Dispose();
            }
            catch
            {
            }
            finally
            {
                writer = null;
            }
        }
    }

    internal static class ChatTranslationService
    {
        private static readonly Regex MyMemoryTranslatedTextRegex = new Regex("\"translatedText\"\\s*:\\s*\"((?:\\\\.|[^\"])*)\"", RegexOptions.Compiled);
        private static readonly Regex SimplyTranslatedTextRegex = new Regex("\"translated_text\"\\s*:\\s*\"((?:\\\\.|[^\"])*)\"", RegexOptions.Compiled);
        private static readonly Dictionary<string, string> translationCache = new Dictionary<string, string>();
        private static readonly Queue<IncomingChatRequest> pendingIncomingChats = new Queue<IncomingChatRequest>();
        private static readonly Queue<OutgoingChatRequest> pendingOutgoingChats = new Queue<OutgoingChatRequest>();
        private const string TranslationPrefix = "【译-";
        private static bool isProcessingIncomingChats;
        private static bool isProcessingOutgoingChats;

        private readonly struct IncomingChatRequest
        {
            public IncomingChatRequest(string nick, string msg, string sourceText, string targetLanguageCode, string targetLanguageLabel, int providerIndex)
            {
                Nick = nick;
                Msg = msg;
                SourceText = sourceText;
                TargetLanguageCode = targetLanguageCode;
                TargetLanguageLabel = targetLanguageLabel;
                ProviderIndex = providerIndex;
            }

            public string Nick { get; }
            public string Msg { get; }
            public string SourceText { get; }
            public string TargetLanguageCode { get; }
            public string TargetLanguageLabel { get; }
            public int ProviderIndex { get; }
        }

        private readonly struct OutgoingChatRequest
        {
            public OutgoingChatRequest(string msg, string sourceText, bool formatMsg, int sendMode, string targetLanguageCode, string targetLanguageLabel, int providerIndex)
            {
                Msg = msg;
                SourceText = sourceText;
                FormatMsg = formatMsg;
                SendMode = sendMode;
                TargetLanguageCode = targetLanguageCode;
                TargetLanguageLabel = targetLanguageLabel;
                ProviderIndex = providerIndex;
            }

            public string Msg { get; }
            public string SourceText { get; }
            public bool FormatMsg { get; }
            public int SendMode { get; }
            public string TargetLanguageCode { get; }
            public string TargetLanguageLabel { get; }
            public int ProviderIndex { get; }
        }

        public static bool IsTranslatedMessage(string text)
        {
            return !string.IsNullOrWhiteSpace(text) && text.Contains(TranslationPrefix);
        }

        public static bool ShouldTranslateText(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return false;
            }

            string trimmed = PrepareTextForTranslation(text);
            if (string.IsNullOrWhiteSpace(trimmed) || trimmed.StartsWith("/", StringComparison.Ordinal) || IsTranslatedMessage(text) || IsTranslatedMessage(trimmed))
            {
                return false;
            }

            switch (trimmed)
            {
                case "q":
                case "Q":
                case "up":
                case "ifg":
                    return false;
            }

            return true;
        }

        public static void QueueIncomingTranslation(string nick, string msg)
        {
            string sourceText = PrepareTextForTranslation(GetIncomingSourceText(nick, msg));
            if (!UI_SheZhi.ChatBilingualDisplayEnabled || !ShouldTranslateText(sourceText))
            {
                return;
            }

            pendingIncomingChats.Enqueue(new IncomingChatRequest(
                nick,
                msg,
                sourceText,
                UI_SheZhi.GetChatReceiveTranslationTargetCode(),
                UI_SheZhi.GetChatReceiveTranslationTargetLabel(),
                UI_SheZhi.NormalizeChatTranslationProviderIndex(UI_SheZhi.ChatTranslationProviderIndex)));
            if (isProcessingIncomingChats)
            {
                return;
            }

            if (!ChatRecordsUI.TryRunCoroutine(ProcessIncomingChatQueue()))
            {
                pendingIncomingChats.Clear();
                Debug.LogWarning("[YxMod][ChatTranslate] 未找到聊天翻译协程宿主，已跳过聊天双语显示");
            }
        }

        public static void QueueOutgoingTranslation(string msg, bool formatMsg)
        {
            string sourceText = PrepareTextForTranslation(msg);
            if (!UI_SheZhi.ChatAutoTranslateOutgoingEnabled || !ShouldTranslateText(sourceText))
            {
                return;
            }

            pendingOutgoingChats.Enqueue(new OutgoingChatRequest(
                msg,
                sourceText,
                formatMsg,
                UI_SheZhi.NormalizeChatTranslateSendMode(UI_SheZhi.ChatTranslateSendMode),
                UI_SheZhi.GetChatOutgoingTranslationTargetCode(),
                UI_SheZhi.GetChatOutgoingTranslationTargetLabel(),
                UI_SheZhi.NormalizeChatTranslationProviderIndex(UI_SheZhi.ChatTranslationProviderIndex)));
            if (isProcessingOutgoingChats)
            {
                return;
            }

            if (!ChatRecordsUI.TryRunCoroutine(ProcessOutgoingChatQueue()))
            {
                pendingOutgoingChats.Clear();
                Debug.LogWarning("[YxMod][ChatTranslate] 未找到聊天翻译协程宿主，已跳过发送翻译");
            }
        }

        private static IEnumerator ProcessIncomingChatQueue()
        {
            isProcessingIncomingChats = true;

            while (pendingIncomingChats.Count > 0)
            {
                IncomingChatRequest request = pendingIncomingChats.Dequeue();
                string translated = null;

                if (UI_SheZhi.ChatBilingualDisplayEnabled && ShouldTranslateText(request.SourceText))
                {
                    yield return TranslateTextCoroutine(request.SourceText, request.TargetLanguageCode, request.ProviderIndex, value => translated = value);
                }

                if (string.IsNullOrWhiteSpace(translated) || IsSameText(request.SourceText, translated))
                {
                    continue;
                }

                string translatedLine = BuildIncomingTranslatedLine(request.TargetLanguageLabel, request.Nick, request.Msg, translated);
                if (string.IsNullOrWhiteSpace(translatedLine))
                {
                    continue;
                }

                ChatRecordContext.MarkNextPrintedLine(ChatRecordEntryKind.Translation);
                NetChat.Print("<color=#8ED1FF>" + translatedLine + "</color>");
            }

            isProcessingIncomingChats = false;
        }

        private static IEnumerator ProcessOutgoingChatQueue()
        {
            isProcessingOutgoingChats = true;

            while (pendingOutgoingChats.Count > 0)
            {
                OutgoingChatRequest request = pendingOutgoingChats.Dequeue();
                string translated = null;

                if (ShouldTranslateText(request.SourceText))
                {
                    yield return TranslateTextCoroutine(request.SourceText, request.TargetLanguageCode, request.ProviderIndex, value => translated = value);
                }

                if (string.IsNullOrWhiteSpace(translated) || IsSameText(request.SourceText, translated))
                {
                    if (request.SendMode == 1)
                    {
                        Chat.SendSingleLine(request.Msg, request.FormatMsg, ChatRecordEntryKind.PlayerChat, true);
                    }

                    continue;
                }

                string translatedMessage = BuildOutgoingTranslatedMessage(request.TargetLanguageLabel, translated);
                if (string.IsNullOrWhiteSpace(translatedMessage))
                {
                    continue;
                }

                Chat.SendSingleLine(translatedMessage, request.FormatMsg, ChatRecordEntryKind.Translation, false);
            }

            isProcessingOutgoingChats = false;
        }

        private static IEnumerator TranslateTextCoroutine(string text, string targetCode, int providerIndex, Action<string> onDone)
        {
            string sourceText = PrepareTextForTranslation(text);
            if (string.IsNullOrWhiteSpace(sourceText))
            {
                onDone?.Invoke(null);
                yield break;
            }

            providerIndex = UI_SheZhi.NormalizeChatTranslationProviderIndex(providerIndex);
            string cacheKey = providerIndex + "\n" + targetCode + "\n" + sourceText;
            if (translationCache.TryGetValue(cacheKey, out string cached))
            {
                onDone?.Invoke(cached);
                yield break;
            }

            string translated = null;
            string sourceLanguageCode = DetectTranslationSourceLanguage(sourceText, targetCode);
            string targetLanguageCode = ToTranslationLanguageCode(targetCode);

            if (!string.IsNullOrEmpty(sourceLanguageCode) && !string.IsNullOrEmpty(targetLanguageCode) && sourceLanguageCode != targetLanguageCode)
            {
                if (providerIndex == 0)
                {
                    yield return TranslateWithMyMemory(sourceText, sourceLanguageCode, targetLanguageCode, value => translated = value);
                }
                else
                {
                    yield return TranslateWithSimplyTranslate(sourceText, sourceLanguageCode, targetLanguageCode, providerIndex, value => translated = value);
                }
            }

            if (!string.IsNullOrWhiteSpace(translated))
            {
                translated = translated.Trim();
                translationCache[cacheKey] = translated;
            }

            onDone?.Invoke(translated);
        }

        private static IEnumerator TranslateWithMyMemory(string sourceText, string sourceLanguageCode, string targetLanguageCode, Action<string> onDone)
        {
            string langPair = sourceLanguageCode + "|" + targetLanguageCode;
            string url = "https://api.mymemory.translated.net/get?q=" +
                         UnityWebRequest.EscapeURL(sourceText) +
                         "&langpair=" + UnityWebRequest.EscapeURL(langPair);

            using (UnityWebRequest request = UnityWebRequest.Get(url))
            {
                request.timeout = 10;
                yield return request.SendWebRequest();

                onDone?.Invoke(IsRequestOk(request) ? ParseMyMemoryTranslatedText(request.downloadHandler.text) : null);
            }
        }

        private static IEnumerator TranslateWithSimplyTranslate(string sourceText, string sourceLanguageCode, string targetLanguageCode, int providerIndex, Action<string> onDone)
        {
            string engine = GetSimplyTranslateEngine(providerIndex);
            if (string.IsNullOrEmpty(engine))
            {
                onDone?.Invoke(null);
                yield break;
            }

            string url = "https://simplytranslate.org/api/translate/?engine=" +
                         UnityWebRequest.EscapeURL(engine) +
                         "&from=" + UnityWebRequest.EscapeURL(sourceLanguageCode) +
                         "&to=" + UnityWebRequest.EscapeURL(targetLanguageCode) +
                         "&text=" + UnityWebRequest.EscapeURL(sourceText);

            using (UnityWebRequest request = UnityWebRequest.Get(url))
            {
                request.timeout = 10;
                yield return request.SendWebRequest();

                onDone?.Invoke(IsRequestOk(request) ? ParseSimplyTranslatedText(request.downloadHandler.text) : null);
            }
        }

        private static bool IsRequestOk(UnityWebRequest request)
        {
#if UNITY_2020_1_OR_NEWER
            return request.result == UnityWebRequest.Result.Success;
#else
            return !request.isNetworkError && !request.isHttpError;
#endif
        }

        private static string GetSimplyTranslateEngine(int providerIndex)
        {
            switch (providerIndex)
            {
                case 1:
                    return "google";
                case 2:
                    return "libre";
                case 3:
                    return "deepl";
                default:
                    return null;
            }
        }

        private static string ToTranslationLanguageCode(string targetCode)
        {
            return targetCode switch
            {
                "zh" => "zh-CN",
                "en" => "en",
                "jp" => "ja",
                "kor" => "ko",
                "ru" => "ru",
                "spa" => "es",
                _ => "en",
            };
        }

        private static string DetectTranslationSourceLanguage(string sourceText, string targetCode)
        {
            if (string.IsNullOrWhiteSpace(sourceText))
            {
                return null;
            }

            string targetLanguageCode = ToTranslationLanguageCode(targetCode);
            if (ContainsCharInRange(sourceText, '\u4e00', '\u9fff'))
            {
                return "zh-CN";
            }

            if (ContainsAnyCharInRanges(sourceText, '\u3040', '\u30ff', '\u31f0', '\u31ff'))
            {
                return "ja";
            }

            if (ContainsCharInRange(sourceText, '\uac00', '\ud7af'))
            {
                return "ko";
            }

            if (ContainsCharInRange(sourceText, '\u0400', '\u04ff'))
            {
                return "ru";
            }

            if (ContainsAnyCharInRanges(sourceText, '\u00c0', '\u00ff', '\u0100', '\u017f'))
            {
                return targetLanguageCode == "es" ? "en" : "es";
            }

            return "en";
        }

        private static bool ContainsCharInRange(string text, char min, char max)
        {
            for (int i = 0; i < text.Length; i++)
            {
                char value = text[i];
                if (value >= min && value <= max)
                {
                    return true;
                }
            }

            return false;
        }

        private static bool ContainsAnyCharInRanges(string text, char min1, char max1, char min2, char max2)
        {
            for (int i = 0; i < text.Length; i++)
            {
                char value = text[i];
                if ((value >= min1 && value <= max1) || (value >= min2 && value <= max2))
                {
                    return true;
                }
            }

            return false;
        }

        private static string GetIncomingSourceText(string nick, string msg)
        {
            return !string.IsNullOrWhiteSpace(msg) ? msg : nick;
        }

        private static bool IsSameText(string sourceText, string translatedText)
        {
            string normalizedSource = SanitizeForDisplay(sourceText).Trim();
            string normalizedTranslated = SanitizeForDisplay(translatedText).Trim();
            return string.Equals(normalizedSource, normalizedTranslated, StringComparison.OrdinalIgnoreCase);
        }

        private static string BuildIncomingTranslatedLine(string targetLanguageLabel, string nick, string msg, string translatedText)
        {
            string translated = SanitizeForDisplay(translatedText);
            if (string.IsNullOrWhiteSpace(translated))
            {
                return null;
            }

            string prefix = BuildTranslationPrefix(targetLanguageLabel);
            if (!string.IsNullOrWhiteSpace(msg))
            {
                string cleanNick = SanitizeForDisplay(nick);
                return string.IsNullOrWhiteSpace(cleanNick) ? prefix + translated : prefix + cleanNick + ": " + translated;
            }

            return prefix + translated;
        }

        private static string BuildOutgoingTranslatedMessage(string targetLanguageLabel, string translatedText)
        {
            string translated = SanitizeForDisplay(translatedText);
            return string.IsNullOrWhiteSpace(translated) ? null : BuildTranslationPrefix(targetLanguageLabel) + translated;
        }

        private static string BuildTranslationPrefix(string targetLanguageLabel)
        {
            return TranslationPrefix + targetLanguageLabel + "】";
        }

        private static string ParseMyMemoryTranslatedText(string json)
        {
            if (string.IsNullOrEmpty(json))
            {
                return null;
            }

            Match match = MyMemoryTranslatedTextRegex.Match(json);
            return match.Success ? DecodeJsonString(match.Groups[1].Value)?.Trim() : null;
        }

        private static string ParseSimplyTranslatedText(string json)
        {
            if (string.IsNullOrEmpty(json))
            {
                return null;
            }

            Match match = SimplyTranslatedTextRegex.Match(json);
            return match.Success ? DecodeJsonString(match.Groups[1].Value)?.Trim() : null;
        }

        private static string DecodeJsonString(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return string.Empty;
            }

            string decoded = Regex.Unescape(value);
            return decoded.Replace("\\/", "/");
        }

        private static string SanitizeForDisplay(string text)
        {
            return PrepareTextForTranslation(text);
        }

        private static string PrepareTextForTranslation(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return string.Empty;
            }

            string cleanText = Chat.QuDiaoDaiMa(text, string.Empty);
            return cleanText.Replace('\r', ' ').Replace('\n', ' ').Trim();
        }
    }

    public class ChatRecordsUI : MonoBehaviour
    {
        private static readonly Vector3[] worldCorners = new Vector3[4];
        private const float ButtonHeight = 32f;
        private const float RecordButtonWidth = 58f;
        private const float TranslateButtonWidth = 58f;
        private const float ButtonGap = 4f;
        private const float PanelGap = 10f;
        private const float HistoryPanelWidth = 560f;
        private const float HistoryPanelHeight = 340f;
        private const float HistoryPanelTitleHeight = 34f;
        private const float TranslatePanelWidth = 580f;
        private const float TranslatePanelHeight = 360f;
        private const float TranslatePanelTitleHeight = 34f;

        private static ChatRecordsUI instance;

        private bool showHistoryPanel;
        private bool showTranslatePanel;
        private Vector2 historyScroll;
        private Vector2 translateScroll;
        private bool historyScrollToBottomPending;
        private string translationStatus;
        private float translationStatusUntil;
        private Rect historyPanelRect;
        private bool historyPanelRectInitialized;
        private bool historyPanelDragging;
        private Vector2 historyPanelDragOffset;
        private Rect translatePanelRect;
        private bool translatePanelRectInitialized;
        private bool translatePanelDragging;
        private Vector2 translatePanelDragOffset;

        private Texture2D translateWindowTexture;
        private Texture2D translateTitleTexture;
        private Texture2D translateContentTexture;

        private GUIStyle panelStyle;
        private GUIStyle buttonStyle;
        private GUIStyle headerStyle;
        private GUIStyle textAreaStyle;
        private GUIStyle pathStyle;
        private GUIStyle statusStyle;
        private GUIStyle labelCenterStyle;
        private GUIStyle translateWindowStyle;
        private GUIStyle translateTitleBarStyle;
        private GUIStyle translateContentStyle;
        private GUIStyle translateTitleStyle;
        private GUIStyle translateLabelStyle;
        private GUIStyle translateTipStyle;
        private GUIStyle translateSummaryStyle;

        private void Awake()
        {
            instance = this;
        }

        internal static bool TryRunCoroutine(IEnumerator routine)
        {
            if (instance == null || routine == null)
            {
                return false;
            }

            instance.StartCoroutine(routine);
            return true;
        }

        private void OnGUI()
        {
            if (!TryGetInputRect(out Rect inputRect))
            {
                showHistoryPanel = false;
                showTranslatePanel = false;
                historyPanelDragging = false;
                translatePanelDragging = false;
                return;
            }

            EnsureStyles();
            DrawButtons(inputRect);

            if (showHistoryPanel)
            {
                DrawHistoryPanel(inputRect);
            }

            if (showTranslatePanel)
            {
                DrawTranslatePanel(inputRect);
            }

            DrawStatus(inputRect);
        }

        private void OnDisable()
        {
            showHistoryPanel = false;
            showTranslatePanel = false;
        }

        private void OnDestroy()
        {
            if (instance == this)
            {
                instance = null;
            }

            ChatRecordManager.Shutdown();
        }

        private void OnApplicationQuit()
        {
            ChatRecordManager.Shutdown();
        }

        private static bool TryGetInputRect(out Rect inputRect)
        {
            inputRect = default(Rect);

            if (!NetGame.isNetStarted || !NetChat.visible || !NetChat.typing || NetChat.instance == null || NetChat.instance.input == null)
            {
                return false;
            }

            RectTransform rectTransform = NetChat.instance.input.GetComponent<RectTransform>();
            if (rectTransform == null && NetChat.instance.typeUI != null)
            {
                rectTransform = NetChat.instance.typeUI.GetComponent<RectTransform>();
            }

            if (rectTransform == null)
            {
                return false;
            }

            rectTransform.GetWorldCorners(worldCorners);
            float width = worldCorners[2].x - worldCorners[0].x;
            float height = worldCorners[2].y - worldCorners[0].y;
            if (width <= 0f || height <= 0f)
            {
                return false;
            }

            inputRect = new Rect(
                worldCorners[0].x,
                Screen.height - worldCorners[2].y,
                width,
                height);
            return true;
        }

        private void EnsureStyles()
        {
            if (panelStyle != null)
            {
                return;
            }

            panelStyle = new GUIStyle(GUI.skin.box)
            {
                padding = new RectOffset(10, 10, 10, 10)
            };

            translateWindowTexture = CreateColorTexture(new Color32(50, 50, 50, 250));
            translateTitleTexture = CreateColorTexture(new Color32(90, 90, 90, 255));
            translateContentTexture = CreateColorTexture(new Color32(72, 72, 72, 255));

            translateWindowStyle = new GUIStyle(GUI.skin.box)
            {
                normal = { background = translateWindowTexture },
                padding = new RectOffset(6, 6, 6, 6)
            };

            translateTitleBarStyle = new GUIStyle(GUI.skin.box)
            {
                normal = { background = translateTitleTexture },
                padding = new RectOffset(10, 10, 6, 6)
            };

            translateContentStyle = new GUIStyle(GUI.skin.box)
            {
                normal = { background = translateContentTexture },
                padding = new RectOffset(10, 10, 10, 10)
            };

            GUIStyle baseButtonStyle = UI.styleButton() ?? GUI.skin.button;
            buttonStyle = new GUIStyle(baseButtonStyle)
            {
                fontSize = 14,
                alignment = TextAnchor.MiddleCenter,
                richText = true
            };

            headerStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 14,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleLeft,
                richText = true,
                normal = { textColor = Color.white }
            };

            pathStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 13,
                wordWrap = true,
                normal = { textColor = new Color32(230, 230, 230, 255) }
            };

            textAreaStyle = new GUIStyle(GUI.skin.textArea)
            {
                fontSize = 16,
                wordWrap = true,
                richText = false
            };

            statusStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 12,
                alignment = TextAnchor.MiddleRight,
                normal = { textColor = Color.white }
            };

            labelCenterStyle = new GUIStyle(UI.SetLabelStyle_JuZhong())
            {
                wordWrap = true,
                richText = true,
                normal = { textColor = Color.white }
            };

            translateTitleStyle = new GUIStyle(UI.SetLabelStyle_JuZhong())
            {
                fontSize = 18,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleLeft,
                richText = true,
                normal = { textColor = Color.white }
            };

            translateLabelStyle = new GUIStyle(UI.SetLabelStyle_JuZhong())
            {
                fontSize = 16,
                alignment = TextAnchor.MiddleLeft,
                wordWrap = true,
                richText = true,
                normal = { textColor = Color.white }
            };

            translateTipStyle = new GUIStyle(UI.SetLabelStyle_JuZhong())
            {
                fontSize = 14,
                alignment = TextAnchor.MiddleLeft,
                wordWrap = true,
                richText = true,
                normal = { textColor = new Color32(245, 245, 245, 255) }
            };

            translateSummaryStyle = new GUIStyle(UI.SetLabelStyle_JuZhong())
            {
                fontSize = 15,
                alignment = TextAnchor.MiddleLeft,
                wordWrap = true,
                richText = true,
                normal = { textColor = new Color32(255, 244, 196, 255) }
            };
        }

        private void DrawButtons(Rect inputRect)
        {
            float totalWidth = RecordButtonWidth + ButtonGap + TranslateButtonWidth;
            float startX = Mathf.Min(Screen.width - totalWidth - PanelGap, inputRect.xMax + 6f);
            float startY = inputRect.y;

            Rect recordButtonRect = new Rect(startX, startY, RecordButtonWidth, ButtonHeight);
            Rect translateButtonRect = new Rect(startX + RecordButtonWidth + ButtonGap, startY, TranslateButtonWidth, ButtonHeight);

            if (GUI.Button(recordButtonRect, TrColored("记录"), buttonStyle))
            {
                showHistoryPanel = !showHistoryPanel;
                if (showHistoryPanel)
                {
                    showTranslatePanel = false;
                    translatePanelDragging = false;
                    historyScrollToBottomPending = true;
                    if (!historyPanelRectInitialized)
                    {
                        historyPanelRect = BuildHistoryPanelRect(inputRect);
                        historyPanelRectInitialized = true;
                    }
                }
                ReactivateInputField();
            }

            if (GUI.Button(translateButtonRect, TrColored("翻译"), buttonStyle))
            {
                showTranslatePanel = !showTranslatePanel;
                if (showTranslatePanel)
                {
                    showHistoryPanel = false;
                    historyPanelDragging = false;
                    if (!translatePanelRectInitialized)
                    {
                        translatePanelRect = BuildTranslatePanelRect(inputRect);
                        translatePanelRectInitialized = true;
                    }
                }
                ReactivateInputField();
            }
        }

        private void DrawHistoryPanel(Rect inputRect)
        {
            if (!historyPanelRectInitialized)
            {
                historyPanelRect = BuildHistoryPanelRect(inputRect);
                historyPanelRectInitialized = true;
            }

            HandleHistoryPanelDragging();
            historyPanelRect = ClampPanelRectToScreen(historyPanelRect);

            GUI.Box(historyPanelRect, GUIContent.none, translateWindowStyle);

            Rect titleRect = new Rect(historyPanelRect.x + 6f, historyPanelRect.y + 6f, historyPanelRect.width - 12f, HistoryPanelTitleHeight);
            GUI.Box(titleRect, GUIContent.none, translateTitleBarStyle);
            GUI.Label(new Rect(titleRect.x + 10f, titleRect.y + 4f, titleRect.width - 52f, titleRect.height - 8f), TrColored("当前会话聊天记录"), translateTitleStyle);

            Rect closeRect = new Rect(titleRect.xMax - 30f, titleRect.y + 4f, 24f, titleRect.height - 8f);
            if (GUI.Button(closeRect, TrColored("━"), buttonStyle))
            {
                showHistoryPanel = false;
                historyPanelDragging = false;
                ReactivateInputField();
                return;
            }

            Rect contentRect = new Rect(historyPanelRect.x + 6f, titleRect.yMax + 6f, historyPanelRect.width - 12f, historyPanelRect.height - HistoryPanelTitleHeight - 18f);
            GUI.Box(contentRect, GUIContent.none, translateContentStyle);

            float innerX = contentRect.x + 12f;
            float innerY = contentRect.y + 10f;
            float innerWidth = contentRect.width - 24f;
            float innerHeight = contentRect.height - 20f;

            GUI.Label(new Rect(innerX, innerY, innerWidth, 34f), Tr("文件") + ": " + ChatRecordManager.GetCurrentFilePath(), pathStyle);

            string historyText = ChatRecordManager.GetHistoryText();
            if (historyText == "当前会话还没有聊天记录。")
            {
                historyText = Tr("当前会话还没有聊天记录。");
            }

            Rect viewRect = new Rect(innerX, innerY + 40f, innerWidth, innerHeight - 40f);
            float contentWidth = viewRect.width - 18f;
            float contentHeight = Mathf.Max(viewRect.height - 4f, textAreaStyle.CalcHeight(new GUIContent(historyText), contentWidth) + 8f);
            Rect scrollContentRect = new Rect(0f, 0f, contentWidth, contentHeight);
            if (historyScrollToBottomPending)
            {
                historyScroll.y = Mathf.Max(0f, contentHeight - viewRect.height);
                historyScrollToBottomPending = false;
            }

            historyScroll = GUI.BeginScrollView(viewRect, historyScroll, scrollContentRect);
            GUI.TextArea(new Rect(0f, 0f, contentWidth, contentHeight), historyText, textAreaStyle);
            GUI.EndScrollView();
        }

        private void DrawTranslatePanel(Rect inputRect)
        {
            if (!translatePanelRectInitialized)
            {
                translatePanelRect = BuildTranslatePanelRect(inputRect);
                translatePanelRectInitialized = true;
            }

            HandleTranslatePanelDragging();
            translatePanelRect = ClampPanelRectToScreen(translatePanelRect);

            GUI.Box(translatePanelRect, GUIContent.none, translateWindowStyle);

            Rect titleRect = new Rect(translatePanelRect.x + 6f, translatePanelRect.y + 6f, translatePanelRect.width - 12f, TranslatePanelTitleHeight);
            GUI.Box(titleRect, GUIContent.none, translateTitleBarStyle);
            GUI.Label(new Rect(titleRect.x + 10f, titleRect.y + 4f, titleRect.width - 52f, titleRect.height - 8f), TrColored("聊天翻译设置"), translateTitleStyle);

            Rect closeRect = new Rect(titleRect.xMax - 30f, titleRect.y + 4f, 24f, titleRect.height - 8f);
            if (GUI.Button(closeRect, TrColored("━"), buttonStyle))
            {
                showTranslatePanel = false;
                translatePanelDragging = false;
                ReactivateInputField();
                return;
            }

            Rect contentRect = new Rect(translatePanelRect.x + 6f, titleRect.yMax + 6f, translatePanelRect.width - 12f, translatePanelRect.height - TranslatePanelTitleHeight - 18f);
            GUI.Box(contentRect, GUIContent.none, translateContentStyle);

            GUILayout.BeginArea(new Rect(contentRect.x + 12f, contentRect.y + 10f, contentRect.width - 24f, contentRect.height - 20f));
            translateScroll = GUILayout.BeginScrollView(translateScroll);

            GUILayout.Label(TrColored("这里分别设置你收到消息时要翻译成什么语言，以及你发出去的消息要翻译成什么语言。"), translateTipStyle);
            GUILayout.Space(8f);

            UI.CreatAnNiu_AnXia("接收聊天自动翻译", ref UI_SheZhi.ChatBilingualDisplayEnabled, false, UI_SheZhi.SetChatBilingualDisplayEnabled, UI.Tip.ChatReceiveTranslate);
            UI.CreatAnNiu_AnXia("发送消息自动翻译", ref UI_SheZhi.ChatAutoTranslateOutgoingEnabled, false, UI_SheZhi.SetChatAutoTranslateOutgoingEnabled, UI.Tip.ChatSendTranslate);

            GUILayout.Space(10f);
            GUILayout.Label(TrColored("翻译接口"), translateLabelStyle);
            int providerIndex = GUILayout.SelectionGrid(UI_SheZhi.ChatTranslationProviderIndex, GetTranslatedProviderNames(), 2, UI.styleSelectionGrid());
            if (providerIndex != UI_SheZhi.ChatTranslationProviderIndex)
            {
                UI_SheZhi.ChatTranslationProviderIndex = providerIndex;
                UI_SheZhi.SetChatTranslationProviderIndex();
            }

            GUILayout.Space(8f);
            DrawLanguageGrid(
                "接收目标语言",
                ref UI_SheZhi.ChatReceiveTranslationLanguageIndex,
                UI_SheZhi.SetChatReceiveTranslationLanguageIndex,
                "收到外语/中文消息后，要翻译成你自己看的语言");

            GUILayout.Space(4f);
            DrawLanguageGrid(
                "发送目标语言",
                ref UI_SheZhi.ChatOutgoingTranslationLanguageIndex,
                UI_SheZhi.SetChatOutgoingTranslationLanguageIndex,
                "你发出的消息要自动翻译给房间看的语言");

            GUILayout.Space(10f);
            GUILayout.BeginHorizontal();
            GUILayout.Label(TrColored("翻译发送方式"), translateLabelStyle, GUILayout.Width(120f));
            int translateSendMode = GUILayout.SelectionGrid(UI_SheZhi.ChatTranslateSendMode, GetTranslatedSendModeNames(), 3, UI.styleSelectionGrid());
            if (translateSendMode != UI_SheZhi.ChatTranslateSendMode)
            {
                UI_SheZhi.ChatTranslateSendMode = translateSendMode;
                UI_SheZhi.SetChatTranslateSendMode();
            }
            GUILayout.EndHorizontal();

            GUILayout.Space(10f);
            GUILayout.Label(
                TrColored("当前") + "：" + TrColored("接收") + " → " + UI_SheZhi.GetChatReceiveTranslationTargetLabel() +
                "    " + TrColored("发送") + " → " + UI_SheZhi.GetChatOutgoingTranslationTargetLabel() +
                "    " + TrColored("方式") + " → " + TrColored(UI_SheZhi.GetChatTranslateSendModeLabel()) +
                "    " + TrColored("接口") + " → " + UI_SheZhi.GetChatTranslationProviderLabel(),
                translateSummaryStyle);

            GUILayout.Space(8f);
            GUILayout.Label(TrColored("例：你自己说 English，房间主要说中文，就把接收目标语言设为 English，发送目标语言设为 中文。"), translateTipStyle);
            GUILayout.Label(TrColored("窗口可拖动：按住上方标题栏拖动。"), translateTipStyle);

            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        private void HandleHistoryPanelDragging()
        {
            Rect dragRect = new Rect(historyPanelRect.x + 6f, historyPanelRect.y + 6f, historyPanelRect.width - 48f, HistoryPanelTitleHeight);
            Event currentEvent = Event.current;
            if (currentEvent == null)
            {
                return;
            }

            if (currentEvent.type == EventType.MouseDown && dragRect.Contains(currentEvent.mousePosition))
            {
                historyPanelDragging = true;
                historyPanelDragOffset = currentEvent.mousePosition - historyPanelRect.position;
                currentEvent.Use();
            }
            else if (currentEvent.type == EventType.MouseUp)
            {
                historyPanelDragging = false;
            }
            else if (historyPanelDragging && currentEvent.type == EventType.MouseDrag)
            {
                historyPanelRect.position = currentEvent.mousePosition - historyPanelDragOffset;
                currentEvent.Use();
            }
        }

        private void HandleTranslatePanelDragging()
        {
            Rect dragRect = new Rect(translatePanelRect.x + 6f, translatePanelRect.y + 6f, translatePanelRect.width - 48f, TranslatePanelTitleHeight);
            Event currentEvent = Event.current;
            if (currentEvent == null)
            {
                return;
            }

            if (currentEvent.type == EventType.MouseDown && dragRect.Contains(currentEvent.mousePosition))
            {
                translatePanelDragging = true;
                translatePanelDragOffset = currentEvent.mousePosition - translatePanelRect.position;
                currentEvent.Use();
            }
            else if (currentEvent.type == EventType.MouseUp)
            {
                translatePanelDragging = false;
            }
            else if (translatePanelDragging && currentEvent.type == EventType.MouseDrag)
            {
                translatePanelRect.position = currentEvent.mousePosition - translatePanelDragOffset;
                currentEvent.Use();
            }
        }

        private static void DrawLanguageGrid(string label, ref int value, Action onChanged, string tip)
        {
            GUILayout.Label(TrColored(label), instance.translateLabelStyle);
            int nextValue = GUILayout.SelectionGrid(value, UI_SheZhi.GetChatTranslationLanguageNames(), 3, UI.styleSelectionGrid());
            if (nextValue != value)
            {
                value = nextValue;
                onChanged?.Invoke();
            }

            if (!string.IsNullOrEmpty(tip))
            {
                GUILayout.Label(TrColored(tip), instance.translateTipStyle);
            }
        }

        private static string Tr(string text)
        {
            return UI.TranslateButtonText(text);
        }

        private static string TrColored(string text)
        {
            return ColorfulSpeek.colorshows(Tr(text));
        }

        private static string[] GetTranslatedSendModeNames()
        {
            string[] source = UI_SheZhi.GetChatTranslationSendModeNames();
            string[] result = new string[source.Length];
            for (int i = 0; i < source.Length; i++)
            {
                result[i] = Tr(source[i]);
            }

            return result;
        }

        private static string[] GetTranslatedProviderNames()
        {
            string[] source = UI_SheZhi.GetChatTranslationProviderNames();
            string[] result = new string[source.Length];
            for (int i = 0; i < source.Length; i++)
            {
                result[i] = Tr(source[i]);
            }

            return result;
        }

        private static Rect ClampPanelRectToScreen(Rect rect)
        {
            float x = Mathf.Clamp(rect.x, PanelGap, Screen.width - rect.width - PanelGap);
            float y = Mathf.Clamp(rect.y, PanelGap, Screen.height - rect.height - PanelGap);
            return new Rect(x, y, rect.width, rect.height);
        }

        private static Texture2D CreateColorTexture(Color32 color)
        {
            Texture2D texture = new Texture2D(1, 1);
            texture.SetPixel(0, 0, color);
            texture.Apply();
            return texture;
        }

        private void DrawStatus(Rect inputRect)
        {
            if (string.IsNullOrEmpty(translationStatus) || Time.unscaledTime > translationStatusUntil)
            {
                return;
            }

            float width = 220f;
            float x = Screen.width - width - PanelGap;
            float y = Mathf.Max(PanelGap, inputRect.y - 22f);
            GUI.Label(new Rect(x, y, width, 18f), translationStatus, statusStyle);
        }

        private static Rect BuildHistoryPanelRect(Rect inputRect)
        {
            float x = Screen.width - HistoryPanelWidth - PanelGap;
            float y = inputRect.y - HistoryPanelHeight - PanelGap;
            if (y < PanelGap)
            {
                y = Mathf.Clamp(inputRect.yMax + PanelGap, PanelGap, Screen.height - HistoryPanelHeight - PanelGap);
            }

            return new Rect(x, y, HistoryPanelWidth, HistoryPanelHeight);
        }

        private static Rect BuildTranslatePanelRect(Rect inputRect)
        {
            float x = Screen.width - TranslatePanelWidth - PanelGap;
            float y = inputRect.y - TranslatePanelHeight - PanelGap;
            if (y < PanelGap)
            {
                y = Mathf.Clamp(inputRect.yMax + PanelGap, PanelGap, Screen.height - TranslatePanelHeight - PanelGap);
            }

            return new Rect(x, y, TranslatePanelWidth, TranslatePanelHeight);
        }

        private static void ReactivateInputField()
        {
            if (NetChat.instance == null || NetChat.instance.input == null)
            {
                return;
            }

            NetChat.instance.input.ActivateInputField();
        }

        private void SetStatus(string message)
        {
            translationStatus = message;
            translationStatusUntil = Time.unscaledTime + 3f;
        }
    }
}
