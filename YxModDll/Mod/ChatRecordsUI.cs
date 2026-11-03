using Multiplayer;
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using Steamworks;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;
using YxModDll.Mod.Emoji;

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
            // NetChat.OnReceive 的 clientId 是 hostId。必须先锁定 NetHost；
            // 若先和 player.netId 比较，编号碰巧相同时会关联到别的玩家。
            NetHost host = FindHostByClientId(clientId);
            NetPlayer player = FindFirstPlayer(host);
            if (player == null)
            {
                player = FindPlayerByClientId(clientId);
                host = player != null ? player.host : host;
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
            if (NetGame.instance == null)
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

            // 聊天记录中的“真实名字”统一按 SteamID 查询；host.name 只作为 Steam 暂未返回时的兜底。
            return NormalizePlayerName(UI_SheZhi.GetPlayerName(
                ResolvePlayerSteamId(host, player),
                host != null ? host.name : null));
        }

        private static string ResolvePlayerSteamId(NetHost host, NetPlayer player)
        {
            if (NetGame.instance != null && host != null && host == NetGame.instance.local)
            {
                return SteamUser.GetSteamID().m_SteamID.ToString();
            }

            string steamId = player != null ? player.skinUserId : string.Empty;
            if (!string.IsNullOrWhiteSpace(steamId))
            {
                return steamId.Trim();
            }

            // 客机侧房主的 player.skinUserId 偶尔尚未同步，直接从当前 Steam 大厅取房主 ID。
            if (NetGame.instance != null && host != null && host == NetGame.instance.server)
            {
                if (NetGame.isServer)
                {
                    return SteamUser.GetSteamID().m_SteamID.ToString();
                }

                NetTransportSteam steamTransport = NetGame.instance.transport as NetTransportSteam;
                if (steamTransport != null && steamTransport.lobbyID.IsValid())
                {
                    CSteamID lobbyOwner = SteamMatchmaking.GetLobbyOwner(steamTransport.lobbyID);
                    if (lobbyOwner.IsValid())
                    {
                        return lobbyOwner.m_SteamID.ToString();
                    }
                }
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
            if (NetGame.instance == null)
            {
                return null;
            }

            // 房主的 hostId 通常为 0，不能把 0 当作“无发送者”。
            if (NetGame.instance.local != null && NetGame.instance.local.hostId == clientId)
            {
                return NetGame.instance.local;
            }

            if (NetGame.instance.server != null && NetGame.instance.server.hostId == clientId)
            {
                return NetGame.instance.server;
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
        private static readonly Regex MyMemoryStatusRegex = new Regex("\"responseStatus\"\\s*:\\s*\"?(\\d+)", RegexOptions.Compiled);
        private static readonly Dictionary<string, string> translationCache = new Dictionary<string, string>();
        private static readonly float[] providerRetryAfter = new float[3];
        private static readonly string[] providerErrors = new string[3];
        private static readonly Queue<IncomingChatRequest> pendingIncomingChats = new Queue<IncomingChatRequest>();
        private static readonly Queue<OutgoingChatRequest> pendingOutgoingChats = new Queue<OutgoingChatRequest>();
        private const string TranslationPrefix = "【译-";
        private static bool isProcessingIncomingChats;
        private static bool isProcessingOutgoingChats;
        public static string LastStatus { get; private set; } = "自动模式优先使用 iCIBA；接口失败时自动切换。";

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

            for (int i = 0; i < trimmed.Length; i++)
            {
                if (char.IsLetter(trimmed[i])) return true;
            }
            return false;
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
            try
            {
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
            }
            finally { isProcessingIncomingChats = false; }
        }

        private static IEnumerator ProcessOutgoingChatQueue()
        {
            isProcessingOutgoingChats = true;
            try
            {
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
            }
            finally { isProcessingOutgoingChats = false; }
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

            string sourceLanguageCode = DetectTranslationSourceLanguage(sourceText);
            string targetLanguageCode = ToTranslationLanguageCode(targetCode);
            string lastError = null;
            foreach (int candidate in GetProviderOrder(providerIndex))
            {
                if (Time.realtimeSinceStartup < providerRetryAfter[candidate])
                {
                    lastError = providerErrors[candidate];
                    continue;
                }

                // MyMemory requires an explicit, different source language. Let the
                // auto-detecting engines handle same-script and mixed-language messages.
                if (candidate == 0 && sourceLanguageCode == targetLanguageCode)
                {
                    continue;
                }

                string translated = null;
                if (candidate == 0)
                {
                    yield return TranslateWithMyMemory(sourceText, sourceLanguageCode, targetLanguageCode, value => translated = value);
                }
                else
                {
                    yield return TranslateWithSimplyTranslate(sourceText, targetLanguageCode, candidate, value => translated = value);
                }

                if (string.IsNullOrWhiteSpace(translated))
                {
                    lastError = providerErrors[candidate];
                    continue;
                }

                translated = translated.Trim();
                // MyMemory can echo the input when its source-language guess is wrong.
                if (candidate == 0 && IsSameText(sourceText, translated))
                {
                    continue;
                }

                bool unchanged = IsSameText(sourceText, translated);
                if (!unchanged) translationCache[cacheKey] = translated;
                SetTranslationStatus(unchanged
                    ? "接口返回原文：可能无需翻译，或短句语言识别不准"
                    : (providerIndex != 3 && candidate != providerIndex ? "已自动切换至 " : "当前接口：") + GetProviderName(candidate));
                onDone?.Invoke(translated);
                yield break;
            }

            SetTranslationStatus("翻译失败：" + (lastError ?? "接口未返回译文") + "；稍后自动重试");
            onDone?.Invoke(null);
        }

        private static int[] GetProviderOrder(int providerIndex)
        {
            switch (providerIndex)
            {
                case 0: return new[] { 0, 2, 1 };
                case 1: return new[] { 1, 2, 0 };
                default: return new[] { 2, 0, 1 };
            }
        }

        private static string GetProviderName(int providerIndex)
        {
            return providerIndex == 0 ? "MyMemory" : providerIndex == 1 ? "Simply-Google" : "Simply-iCIBA";
        }

        private static void SetTranslationStatus(string status)
        {
            if (LastStatus == status) return;
            LastStatus = status;
            ChatRecordsUI.ShowTranslationStatus(status);
        }

        private static void RecordProviderFailure(int providerIndex, UnityWebRequest request, string reason)
        {
            bool rateLimited = request.responseCode == 429 || (providerIndex == 0 &&
                MyMemoryStatusRegex.Match(request.downloadHandler.text ?? string.Empty).Groups[1].Value == "429");
            if (rateLimited) reason = "额度耗尽或请求过于频繁";
            string error = GetProviderName(providerIndex) + "：" + reason;
            providerErrors[providerIndex] = error;
            // Do not hold up every queued message behind the same unavailable service.
            providerRetryAfter[providerIndex] = Time.realtimeSinceStartup + (rateLimited ? 600f : 60f);
            Debug.LogWarning("[YxMod][ChatTranslate] " + error);
        }

        private static IEnumerator TranslateWithMyMemory(string sourceText, string sourceLanguageCode, string targetLanguageCode, Action<string> onDone)
        {
            string langPair = sourceLanguageCode + "|" + targetLanguageCode;
            var result = new StringBuilder();
            foreach (string segment in SplitTranslationText(sourceText, 500))
            {
                string url = "https://api.mymemory.translated.net/get?q=" +
                             UnityWebRequest.EscapeURL(segment) +
                             "&langpair=" + UnityWebRequest.EscapeURL(langPair);

                using (UnityWebRequest request = UnityWebRequest.Get(url))
                {
                    request.timeout = 6;
                    yield return request.SendWebRequest();
                    string translated = IsRequestOk(request) ? ParseMyMemoryTranslatedText(request.downloadHandler.text) : null;
                    if (string.IsNullOrWhiteSpace(translated))
                    {
                        RecordProviderFailure(0, request, IsRequestOk(request) ? "接口返回错误或空译文" : request.error);
                        onDone?.Invoke(null);
                        yield break;
                    }

                    if (result.Length > 0) result.Append(' ');
                    result.Append(System.Net.WebUtility.HtmlDecode(translated));
                }
            }
            onDone?.Invoke(result.ToString());
        }

        private static IEnumerable<string> SplitTranslationText(string text, int maxBytes)
        {
            int start = 0;
            while (start < text.Length)
            {
                int end = start, bytes = 0, boundary = start;
                while (end < text.Length)
                {
                    int length = char.IsHighSurrogate(text[end]) && end + 1 < text.Length && char.IsLowSurrogate(text[end + 1]) ? 2 : 1;
                    int nextBytes = Encoding.UTF8.GetByteCount(text.Substring(end, length));
                    if (bytes + nextBytes > maxBytes) break;
                    bytes += nextBytes;
                    char value = text[end];
                    end += length;
                    if (char.IsWhiteSpace(value) || ".!?。！？；;".IndexOf(value) >= 0) boundary = end;
                }
                if (end < text.Length && boundary > start) end = boundary;
                yield return text.Substring(start, end - start);
                start = end;
            }
        }

        private static IEnumerator TranslateWithSimplyTranslate(string sourceText, string targetLanguageCode, int providerIndex, Action<string> onDone)
        {
            string engine = GetSimplyTranslateEngine(providerIndex);
            if (string.IsNullOrEmpty(engine))
            {
                onDone?.Invoke(null);
                yield break;
            }

            string url = "https://simplytranslate.org/api/translate/?engine=" +
                         UnityWebRequest.EscapeURL(engine) +
                         "&from=auto&to=" + UnityWebRequest.EscapeURL(engine == "iciba" && targetLanguageCode == "zh-CN" ? "zh" : targetLanguageCode) +
                         "&text=" + UnityWebRequest.EscapeURL(sourceText);

            using (UnityWebRequest request = UnityWebRequest.Get(url))
            {
                request.timeout = 6;
                yield return request.SendWebRequest();

                string translated = IsRequestOk(request) ? ParseSimplyTranslatedText(request.downloadHandler.text) : null;
                if (string.IsNullOrWhiteSpace(translated))
                    RecordProviderFailure(providerIndex, request, IsRequestOk(request) ? "接口未返回译文" : request.error);
                onDone?.Invoke(translated);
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
                    return "iciba";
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

        private static string DetectTranslationSourceLanguage(string sourceText)
        {
            if (string.IsNullOrWhiteSpace(sourceText))
            {
                return null;
            }

            if (ContainsAnyCharInRanges(sourceText, '\u3040', '\u30ff', '\u31f0', '\u31ff') || ContainsCharInRange(sourceText, '\uff66', '\uff9d'))
            {
                return "ja";
            }

            if (ContainsAnyCharInRanges(sourceText, '\uac00', '\ud7af', '\u1100', '\u11ff') || ContainsCharInRange(sourceText, '\u3130', '\u318f'))
            {
                return "ko";
            }

            if (ContainsCharInRange(sourceText, '\u4e00', '\u9fff'))
            {
                return "zh-CN";
            }

            if (ContainsCharInRange(sourceText, '\u0400', '\u04ff'))
            {
                return "ru";
            }

            if (ContainsAnyCharInRanges(sourceText, '\u00c0', '\u00ff', '\u0100', '\u017f'))
            {
                return "es";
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

            Match status = MyMemoryStatusRegex.Match(json);
            if (!status.Success || status.Groups[1].Value != "200") return null;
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

            var decoded = new StringBuilder(value.Length);
            for (int i = 0; i < value.Length; i++)
            {
                char current = value[i];
                if (current != '\\')
                {
                    decoded.Append(current);
                    continue;
                }

                if (++i >= value.Length) return null;
                switch (value[i])
                {
                    case '"': decoded.Append('"'); break;
                    case '\\': decoded.Append('\\'); break;
                    case '/': decoded.Append('/'); break;
                    case 'b': decoded.Append('\b'); break;
                    case 'f': decoded.Append('\f'); break;
                    case 'n': decoded.Append('\n'); break;
                    case 'r': decoded.Append('\r'); break;
                    case 't': decoded.Append('\t'); break;
                    case 'u':
                        if (i + 4 >= value.Length || !ushort.TryParse(value.Substring(i + 1, 4), System.Globalization.NumberStyles.HexNumber,
                            System.Globalization.CultureInfo.InvariantCulture, out ushort code)) return null;
                        decoded.Append((char)code);
                        i += 4;
                        break;
                    default: return null;
                }
            }
            return decoded.ToString();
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
        private const float ButtonHeight = 32f;
        private const float RecordButtonWidth = 72f;
        private const float TranslateButtonWidth = 92f;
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
        private readonly EmojiHistoryView emojiHistory = new EmojiHistoryView();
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

        private GUIStyle buttonStyle;
        private GUIStyle textAreaStyle;
        private GUIStyle pathStyle;
        private GUIStyle statusStyle;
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

        internal static void ShowTranslationStatus(string message)
        {
            if (instance != null) instance.SetStatus(message);
        }

        private void OnGUI()
        {
            using (UI.BeginGuiScale())
            {
                if (!UI.TryGetChatInputRect(out Rect inputRect))
                {
                    EmojiHistoryView.ClearFocus();
                    showHistoryPanel = false;
                    showTranslatePanel = false;
                    historyPanelDragging = false;
                    translatePanelDragging = false;
                    return;
                }

                EnsureStyles();
                if (Event.current.type == EventType.MouseDown && showHistoryPanel && !historyPanelRect.Contains(Event.current.mousePosition))
                    EmojiHistoryView.ClearFocus();
                // Reactor 的隐藏调用使用动态尾调用；旧版 Mono x64 按值传 Rect 会损坏坐标。
                DrawButtons(ref inputRect);

                if (showHistoryPanel)
                {
                    DrawHistoryPanel(ref inputRect);
                }
                else EmojiHistoryView.ClearFocus();

                if (showTranslatePanel)
                {
                    DrawTranslatePanel(ref inputRect);
                }

                DrawStatus(ref inputRect);
            }
        }

        private void OnDisable()
        {
            EmojiHistoryView.ClearFocus();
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

        private void EnsureStyles()
        {
            if (buttonStyle != null)
            {
                return;
            }

            UI.EnsureStyles();

            translateWindowStyle = new GUIStyle(UI.styleChatNativeBox())
            {
                padding = new RectOffset(6, 6, 6, 6)
            };

            translateTitleBarStyle = new GUIStyle(UI.styleChatNativeBox())
            {
                padding = new RectOffset(10, 10, 6, 6)
            };

            translateContentStyle = new GUIStyle(UI.styleChatNativeBox())
            {
                padding = new RectOffset(10, 10, 10, 10)
            };

            GUIStyle baseButtonStyle = UI.styleChatNativeButton() ?? GUI.skin.button;
            buttonStyle = new GUIStyle(baseButtonStyle)
            {
                alignment = TextAnchor.MiddleCenter,
                richText = true
            };

            pathStyle = new GUIStyle(UI.styleChatNativeLabel())
            {
                alignment = TextAnchor.MiddleLeft
            };

            textAreaStyle = new GUIStyle(UI.styleChatNativeTextArea())
            {
                wordWrap = true,
                richText = false
            };

            statusStyle = new GUIStyle(UI.styleChatNativeLabel())
            {
                alignment = TextAnchor.MiddleRight
            };

            translateTitleStyle = new GUIStyle(UI.styleChatNativeLabel())
            {
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleLeft,
                wordWrap = false
            };

            translateLabelStyle = new GUIStyle(UI.styleChatNativeLabel())
            {
                alignment = TextAnchor.MiddleLeft
            };

            translateTipStyle = new GUIStyle(UI.styleChatNativeLabel())
            {
                alignment = TextAnchor.MiddleLeft,
                wordWrap = true
            };

            translateSummaryStyle = new GUIStyle(UI.styleChatNativeLabel())
            {
                alignment = TextAnchor.MiddleLeft,
                fontStyle = FontStyle.Bold
            };
        }

        private void DrawButtons(ref Rect inputRect)
        {
            float totalWidth = RecordButtonWidth + ButtonGap + TranslateButtonWidth;
            float startX = inputRect.xMax + 6f;
            float startY = inputRect.y;
            if (startX + totalWidth > UI.GuiScreenWidth - PanelGap)
            {
                // 右侧放不下时移到输入框上方，避免挤回输入区域。
                startX = inputRect.xMax - totalWidth;
                startY = inputRect.y - ButtonHeight - ButtonGap;
            }
            startX = Mathf.Clamp(startX, PanelGap, Mathf.Max(PanelGap, UI.GuiScreenWidth - totalWidth - PanelGap));
            startY = Mathf.Clamp(startY, 0f, Mathf.Max(0f, UI.GuiScreenHeight - ButtonHeight));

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

        private void DrawHistoryPanel(ref Rect inputRect)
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

            GUI.Label(new Rect(innerX, innerY, innerWidth, 46f), Tr("文件") + ": " + ChatRecordManager.GetCurrentFilePath(), pathStyle);

            string historyText = ChatRecordManager.GetHistoryText();
            if (historyText == "当前会话还没有聊天记录。")
            {
                historyText = Tr("当前会话还没有聊天记录。");
            }

            Rect viewRect = new Rect(innerX, innerY + 52f, innerWidth, innerHeight - 52f);
            float contentWidth = viewRect.width - 18f;
            float contentHeight = Mathf.Max(viewRect.height - 4f, emojiHistory.Measure(historyText, contentWidth, textAreaStyle) + 8f);
            Rect scrollContentRect = new Rect(0f, 0f, contentWidth, contentHeight);
            if (historyScrollToBottomPending)
            {
                historyScroll.y = Mathf.Max(0f, contentHeight - viewRect.height);
                historyScrollToBottomPending = false;
            }

            historyScroll = GUI.BeginScrollView(viewRect, historyScroll, scrollContentRect);
            Rect historyTextRect = new Rect(0f, 0f, contentWidth, contentHeight);
            Rect historyVisibleRect = new Rect(0f, historyScroll.y, contentWidth, viewRect.height);
            emojiHistory.Draw(ref historyTextRect, ref historyVisibleRect, textAreaStyle);
            GUI.EndScrollView();
        }

        private void DrawTranslatePanel(ref Rect inputRect)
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

            DrawOverlayToggle("接收聊天自动翻译", ref UI_SheZhi.ChatBilingualDisplayEnabled, UI_SheZhi.SetChatBilingualDisplayEnabled, UI.Tip.ChatReceiveTranslate);
            DrawOverlayToggle("发送消息自动翻译", ref UI_SheZhi.ChatAutoTranslateOutgoingEnabled, UI_SheZhi.SetChatAutoTranslateOutgoingEnabled, UI.Tip.ChatSendTranslate);

            GUILayout.Space(10f);
            GUILayout.Label(TrColored("翻译接口"), translateLabelStyle);
            int providerIndex = GUILayout.SelectionGrid(UI_SheZhi.ChatTranslationProviderIndex, GetTranslatedProviderNames(), 2, UI.styleChatNativeButton());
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
            int translateSendMode = GUILayout.SelectionGrid(UI_SheZhi.ChatTranslateSendMode, GetTranslatedSendModeNames(), 3, UI.styleChatNativeButton());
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

            GUILayout.Label(ChatTranslationService.LastStatus, translateTipStyle);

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
            int nextValue = GUILayout.SelectionGrid(value, UI_SheZhi.GetChatTranslationLanguageNames(), 3, UI.styleChatNativeButton());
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

        private static void DrawOverlayToggle(string label, ref bool value, Action onChanged, string tooltip)
        {
            bool nextValue = GUILayout.Toggle(value, TrColored(label), UI.styleChatNativeButton());
            if (nextValue != value)
            {
                value = nextValue;
                onChanged?.Invoke();
            }

            Rect buttonRect = GUILayoutUtility.GetLastRect();
            if (!string.IsNullOrEmpty(tooltip) && buttonRect.Contains(Event.current.mousePosition))
            {
                UI.currentTooltip = Tr(tooltip);
            }
        }

        private static string Tr(string text)
        {
            return UI.TranslateButtonText(text);
        }

        private static string TrColored(string text)
        {
            return UI.TranslateColoredText(text);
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
            float x = Mathf.Clamp(rect.x, PanelGap, UI.GuiScreenWidth - rect.width - PanelGap);
            float y = Mathf.Clamp(rect.y, PanelGap, UI.GuiScreenHeight - rect.height - PanelGap);
            return new Rect(x, y, rect.width, rect.height);
        }

        private void DrawStatus(ref Rect inputRect)
        {
            if (string.IsNullOrEmpty(translationStatus) || Time.unscaledTime > translationStatusUntil)
            {
                return;
            }

            float width = Mathf.Min(UI.GuiScreenWidth - PanelGap * 2f,
                Mathf.Max(220f, statusStyle.CalcSize(new GUIContent(translationStatus)).x + 12f));
            float x = UI.GuiScreenWidth - width - PanelGap;
            float y = Mathf.Max(PanelGap, inputRect.y - 26f);
            GUI.Label(new Rect(x, y, width, 22f), translationStatus, statusStyle);
        }

        private static Rect BuildHistoryPanelRect(Rect inputRect)
        {
            float x = UI.GuiScreenWidth - HistoryPanelWidth - PanelGap;
            float y = inputRect.y - HistoryPanelHeight - PanelGap;
            if (y < PanelGap)
            {
                y = Mathf.Clamp(inputRect.yMax + PanelGap, PanelGap, UI.GuiScreenHeight - HistoryPanelHeight - PanelGap);
            }

            return new Rect(x, y, HistoryPanelWidth, HistoryPanelHeight);
        }

        private static Rect BuildTranslatePanelRect(Rect inputRect)
        {
            float x = UI.GuiScreenWidth - TranslatePanelWidth - PanelGap;
            float y = inputRect.y - TranslatePanelHeight - PanelGap;
            if (y < PanelGap)
            {
                y = Mathf.Clamp(inputRect.yMax + PanelGap, PanelGap, UI.GuiScreenHeight - TranslatePanelHeight - PanelGap);
            }

            return new Rect(x, y, TranslatePanelWidth, TranslatePanelHeight);
        }

        private static void ReactivateInputField()
        {
            EmojiHistoryView.ClearFocus();
            if (NetChat.instance == null || NetChat.instance.input == null)
            {
                return;
            }

            NetChat.instance.input.ActivateInputField();
        }

        private void SetStatus(string message)
        {
            translationStatus = message;
            translationStatusUntil = Time.unscaledTime + 6f;
        }
    }
}
