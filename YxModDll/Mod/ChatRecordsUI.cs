using Multiplayer;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;

namespace YxModDll.Mod
{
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
            string line = BuildChatLine(nick, msg);
            if (string.IsNullOrEmpty(line))
            {
                return;
            }

            RecordInternal(line);
        }

        public static void RecordPrintedLine(string text)
        {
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

        private static string BuildChatLine(string nick, string msg)
        {
            string cleanNick = Sanitize(nick);
            string cleanMsg = Sanitize(msg);

            if (string.IsNullOrEmpty(cleanNick))
            {
                return cleanMsg;
            }

            if (string.IsNullOrEmpty(cleanMsg))
            {
                return cleanNick;
            }

            return cleanNick + " : " + cleanMsg;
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

    public class ChatRecordsUI : MonoBehaviour
    {
        private static readonly Vector3[] worldCorners = new Vector3[4];
        private static readonly Regex MgtvTransResultRegex = new Regex("\"trans_result\"\\s*:\\s*\\[(.*?)\\]", RegexOptions.Compiled | RegexOptions.Singleline);
        private static readonly Regex JsonStringRegex = new Regex("\"((?:\\\\.|[^\"])*)\"", RegexOptions.Compiled);
        private static readonly Regex MyMemoryTranslatedTextRegex = new Regex("\"translatedText\"\\s*:\\s*\"((?:\\\\.|[^\"])*)\"", RegexOptions.Compiled);
        private const int TranslatedLineCount = 6;

        private const float ButtonHeight = 32f;
        private const float RecordButtonWidth = 58f;
        private const float TranslateButtonWidth = 58f;
        private const float ButtonGap = 4f;
        private const float PanelGap = 10f;
        private const float HistoryPanelWidth = 560f;
        private const float HistoryPanelHeight = 340f;
        private const float TranslationPanelWidth = 560f;
        private const float TranslationPanelHeight = 220f;

        private bool showHistoryPanel;
        private bool showTranslationPanel;
        private Vector2 historyScroll;
        private Vector2 translationScroll;
        private bool isTranslating;
        private string translationStatus;
        private float translationStatusUntil;
        private string translatedRecentText;
        private string translatedRecentTitle;

        private GUIStyle panelStyle;
        private GUIStyle buttonStyle;
        private GUIStyle headerStyle;
        private GUIStyle textAreaStyle;
        private GUIStyle pathStyle;
        private GUIStyle statusStyle;

        private void OnGUI()
        {
            if (!TryGetInputRect(out Rect inputRect))
            {
                showHistoryPanel = false;
                showTranslationPanel = false;
                return;
            }

            EnsureStyles();
            DrawButtons(inputRect);

            if (showHistoryPanel)
            {
                DrawHistoryPanel(inputRect);
            }

            if (showTranslationPanel)
            {
                DrawTranslationPanel(inputRect);
            }

            DrawStatus(inputRect);
        }

        private void OnDisable()
        {
            showHistoryPanel = false;
            showTranslationPanel = false;
        }

        private void OnDestroy()
        {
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

            buttonStyle = new GUIStyle(GUI.skin.button)
            {
                fontSize = 14,
                alignment = TextAnchor.MiddleCenter
            };

            headerStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 14,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleLeft
            };

            pathStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 11,
                wordWrap = true
            };

            textAreaStyle = new GUIStyle(GUI.skin.textArea)
            {
                fontSize = 13,
                wordWrap = true,
                richText = false
            };

            statusStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 12,
                alignment = TextAnchor.MiddleRight,
                normal = { textColor = Color.white }
            };
        }

        private void DrawButtons(Rect inputRect)
        {
            float totalWidth = RecordButtonWidth + ButtonGap + TranslateButtonWidth;
            float startX = Mathf.Min(Screen.width - totalWidth - PanelGap, inputRect.xMax + 6f);
            float startY = inputRect.y;

            Rect recordButtonRect = new Rect(startX, startY, RecordButtonWidth, ButtonHeight);
            Rect translateButtonRect = new Rect(startX + RecordButtonWidth + ButtonGap, startY, TranslateButtonWidth, ButtonHeight);

            if (GUI.Button(recordButtonRect, "记录", buttonStyle))
            {
                showHistoryPanel = !showHistoryPanel;
                ReactivateInputField();
            }

            using (new GUIEnabledScope(!isTranslating))
            {
                if (GUI.Button(translateButtonRect, isTranslating ? "翻译中" : "翻译", buttonStyle))
                {
                    StartTranslateRecentHistory();
                }
            }
        }

        private void DrawHistoryPanel(Rect inputRect)
        {
            Rect panelRect = BuildHistoryPanelRect(inputRect);
            GUI.Box(panelRect, GUIContent.none, panelStyle);

            float innerX = panelRect.x + 10f;
            float innerY = panelRect.y + 10f;
            float innerWidth = panelRect.width - 20f;
            float innerHeight = panelRect.height - 20f;

            GUI.Label(new Rect(innerX, innerY, innerWidth, 22f), "当前会话聊天记录", headerStyle);
            GUI.Label(new Rect(innerX, innerY + 24f, innerWidth, 34f), "文件: " + ChatRecordManager.GetCurrentFilePath(), pathStyle);

            string historyText = ChatRecordManager.GetHistoryText();
            Rect viewRect = new Rect(innerX, innerY + 62f, innerWidth, innerHeight - 62f);
            float contentWidth = viewRect.width - 18f;
            float contentHeight = Mathf.Max(viewRect.height - 4f, textAreaStyle.CalcHeight(new GUIContent(historyText), contentWidth) + 8f);
            Rect scrollContentRect = new Rect(0f, 0f, contentWidth, contentHeight);

            historyScroll = GUI.BeginScrollView(viewRect, historyScroll, scrollContentRect);
            GUI.TextArea(new Rect(0f, 0f, contentWidth, contentHeight), historyText, textAreaStyle);
            GUI.EndScrollView();
        }

        private void DrawTranslationPanel(Rect inputRect)
        {
            Rect panelRect = BuildTranslationPanelRect(inputRect);
            GUI.Box(panelRect, GUIContent.none, panelStyle);

            float innerX = panelRect.x + 10f;
            float innerY = panelRect.y + 10f;
            float innerWidth = panelRect.width - 20f;
            float innerHeight = panelRect.height - 20f;

            string title = string.IsNullOrEmpty(translatedRecentTitle) ? "最近聊天英译" : translatedRecentTitle;
            string translatedText = string.IsNullOrEmpty(translatedRecentText) ? "还没有翻译结果。" : translatedRecentText;

            GUI.Label(new Rect(innerX, innerY, innerWidth, 22f), title, headerStyle);
            Rect viewRect = new Rect(innerX, innerY + 28f, innerWidth, innerHeight - 28f);
            float contentWidth = viewRect.width - 18f;
            float contentHeight = Mathf.Max(viewRect.height - 4f, textAreaStyle.CalcHeight(new GUIContent(translatedText), contentWidth) + 8f);
            Rect scrollContentRect = new Rect(0f, 0f, contentWidth, contentHeight);

            translationScroll = GUI.BeginScrollView(viewRect, translationScroll, scrollContentRect);
            GUI.TextArea(new Rect(0f, 0f, contentWidth, contentHeight), translatedText, textAreaStyle);
            GUI.EndScrollView();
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

        private Rect BuildTranslationPanelRect(Rect inputRect)
        {
            Rect historyRect = BuildHistoryPanelRect(inputRect);
            float x = Screen.width - TranslationPanelWidth - PanelGap;
            float y = historyRect.y - TranslationPanelHeight - PanelGap;
            if (y < PanelGap)
            {
                y = historyRect.yMax + PanelGap;
            }

            y = Mathf.Clamp(y, PanelGap, Screen.height - TranslationPanelHeight - PanelGap);
            return new Rect(x, y, TranslationPanelWidth, TranslationPanelHeight);
        }

        private void StartTranslateRecentHistory()
        {
            string[] recentEntries = ChatRecordManager.GetRecentEntries(TranslatedLineCount);
            if (recentEntries.Length == 0)
            {
                SetStatus("没有可翻译的聊天记录");
                ReactivateInputField();
                return;
            }

            showTranslationPanel = true;
            translatedRecentTitle = "最近" + recentEntries.Length + "条英译";
            translatedRecentText = "正在翻译...";
            StartCoroutine(TranslateRecentHistoryCoroutine(recentEntries));
        }

        private System.Collections.IEnumerator TranslateRecentHistoryCoroutine(string[] recentEntries)
        {
            isTranslating = true;
            SetStatus("正在翻译...");

            string translatedText = null;
            string originalText = string.Join("\n", recentEntries);

            WWWForm form = new WWWForm();
            form.AddField("text", originalText);
            form.AddField("from", "auto");
            form.AddField("to", "en");

            using (UnityWebRequest request = UnityWebRequest.Post("https://tools.mgtv100.com/external/v1/baidu_translate", form))
            {
                request.timeout = 10;
                yield return request.SendWebRequest();

#if UNITY_2020_1_OR_NEWER
                bool requestOk = request.result == UnityWebRequest.Result.Success;
#else
                bool requestOk = !request.isNetworkError && !request.isHttpError;
#endif

                if (requestOk)
                {
                    translatedText = ParseMgtvTranslation(request.downloadHandler.text);
                }
            }

            if (string.IsNullOrEmpty(translatedText))
            {
                yield return StartCoroutine(TranslateRecentEntriesViaMyMemoryFallback(recentEntries, result => translatedText = result));
            }

            isTranslating = false;

            if (string.IsNullOrEmpty(translatedText))
            {
                SetStatus("翻译失败");
                ReactivateInputField();
                yield break;
            }

            translatedRecentTitle = "最近" + recentEntries.Length + "条英译";
            translatedRecentText = translatedText.Trim();
            SetStatus("已翻译最近聊天");
            ReactivateInputField();
        }

        private static void ReactivateInputField()
        {
            if (NetChat.instance == null || NetChat.instance.input == null)
            {
                return;
            }

            NetChat.instance.input.ActivateInputField();
        }

        private static string ParseMgtvTranslation(string json)
        {
            if (string.IsNullOrEmpty(json))
            {
                return null;
            }

            Match arrayMatch = MgtvTransResultRegex.Match(json);
            if (!arrayMatch.Success)
            {
                return null;
            }

            MatchCollection itemMatches = JsonStringRegex.Matches(arrayMatch.Groups[1].Value);
            if (itemMatches.Count == 0)
            {
                return null;
            }

            List<string> lines = new List<string>(itemMatches.Count);
            for (int i = 0; i < itemMatches.Count; i++)
            {
                string line = DecodeJsonString(itemMatches[i].Groups[1].Value);
                if (!string.IsNullOrEmpty(line))
                {
                    lines.Add(line.Trim());
                }
            }

            return lines.Count == 0 ? null : string.Join("\n", lines.ToArray());
        }

        private System.Collections.IEnumerator TranslateRecentEntriesViaMyMemoryFallback(string[] recentEntries, Action<string> onDone)
        {
            List<string> translatedLines = new List<string>(recentEntries.Length);
            for (int i = 0; i < recentEntries.Length; i++)
            {
                string url = "https://api.mymemory.translated.net/get?q=" +
                             UnityWebRequest.EscapeURL(recentEntries[i]) +
                             "&langpair=" + UnityWebRequest.EscapeURL("zh-CN|en");

                using (UnityWebRequest request = UnityWebRequest.Get(url))
                {
                    request.timeout = 10;
                    yield return request.SendWebRequest();

#if UNITY_2020_1_OR_NEWER
                    bool requestOk = request.result == UnityWebRequest.Result.Success;
#else
                    bool requestOk = !request.isNetworkError && !request.isHttpError;
#endif

                    if (!requestOk)
                    {
                        continue;
                    }

                    string translated = null;
                    translated = ParseMyMemoryTranslatedText(request.downloadHandler.text);

                    if (!string.IsNullOrEmpty(translated))
                    {
                        translatedLines.Add(translated.Trim());
                    }
                }
            }

            onDone?.Invoke(translatedLines.Count == 0 ? null : string.Join("\n", translatedLines.ToArray()));
        }

        private void SetStatus(string message)
        {
            translationStatus = message;
            translationStatusUntil = Time.unscaledTime + 3f;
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

        private static string DecodeJsonString(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return string.Empty;
            }

            string decoded = Regex.Unescape(value);
            return decoded.Replace("\\/", "/");
        }

        [Serializable]
        private class MgtvTranslateResponse
        {
            public MgtvTranslateData data;
        }

        [Serializable]
        private class MgtvTranslateData
        {
            public string[] trans_result;
        }

        [Serializable]
        private class MyMemoryTranslateResponse
        {
            public MyMemoryResponseData responseData;
        }

        [Serializable]
        private class MyMemoryResponseData
        {
            public string translatedText;
        }

        private readonly struct GUIEnabledScope : IDisposable
        {
            private readonly bool oldState;

            public GUIEnabledScope(bool enabled)
            {
                oldState = GUI.enabled;
                GUI.enabled = enabled;
            }

            public void Dispose()
            {
                GUI.enabled = oldState;
            }
        }
    }
}
