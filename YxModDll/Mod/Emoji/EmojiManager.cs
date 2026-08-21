using Multiplayer;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace YxModDll.Mod.Emoji
{
    public class EmojiManager : MonoBehaviour
    {
        private enum EmojiTab
        {
            History,
            All,
            Guide
        }

        private const int ThumbnailSize = 64;
        private const int MaxCachedThumbnails = 48;
        private const float CellSize = 50f;
        private const float TileWidth = 56f;
        private const float TileHeight = 78f;
        private const float HistorySaveInterval = 1.5f;
        private const float ThumbnailRetryDelay = 10f;
        private const string UploadExampleFormat = "[pic]https://example.com/image.png[/pic]";

        private Vector2 scrollPos;
        private string hoverTip = string.Empty;
        private string guideCopyFeedback = string.Empty;
        private Rect panelRect = new Rect(100, 100, 580, 500);
        private bool showPanel;
        private bool guiActionTriggered;
        private float nextHistorySaveTime;
        private float guideCopyFeedbackUntil;
        private EmojiTab selectedTab = EmojiTab.History;

        private readonly Dictionary<string, Texture2D> thumbnailCache = new Dictionary<string, Texture2D>();
        private readonly Dictionary<string, float> thumbnailRetryAt = new Dictionary<string, float>();
        private readonly LinkedList<string> thumbnailLru = new LinkedList<string>();
        private readonly HashSet<string> downloadingUrls = new HashSet<string>();

        private GUIStyle emojiButtonStyle;
        private GUIStyle actionButtonStyle;
        private GUIStyle windowStyle;
        private GUIStyle contentBoxStyle;
        private GUIStyle emptyStyle;
        private GUIStyle guideTitleStyle;
        private GUIStyle guideBodyStyle;
        private bool stylesInitialized;

        private static readonly Vector3[] worldCorners = new Vector3[4];

        public void TogglePanel()
        {
            showPanel = !showPanel;
        }

        private void Start()
        {
            // 初始化历史文件；写盘失败时由 Update 定时重试。
            EmojiConfig.instance.SaveNow();
            nextHistorySaveTime = Time.unscaledTime + HistorySaveInterval;
        }

        private void Update()
        {
            EmojiConfig config = EmojiConfig.instance;
            if (config.HasPendingSave && Time.unscaledTime >= nextHistorySaveTime)
            {
                config.SaveNow();
                nextHistorySaveTime = Time.unscaledTime + HistorySaveInterval;
            }
        }

        private void OnDestroy()
        {
            foreach (Texture2D texture in thumbnailCache.Values)
            {
                if (texture != null)
                {
                    Destroy(texture);
                }
            }

            thumbnailCache.Clear();
            thumbnailRetryAt.Clear();
            thumbnailLru.Clear();
            downloadingUrls.Clear();
            EmojiConfig.instance.SaveNow();
        }

        private void OnGUI()
        {
            using (UI.BeginGuiScale())
            {
                EnsureStyles();
                DrawInputButtons();

                if (!showPanel || !NetChat.typing)
                {
                    showPanel = false;
                    return;
                }

                panelRect = ClampPanelRect(panelRect);
                panelRect = GUI.Window(9999, panelRect, DrawWindow, UI.TranslateColoredText("表情"), windowStyle);
            }
        }

        private void DrawWindow(int id)
        {
            hoverTip = string.Empty;
            guiActionTriggered = false;

            float windowWidth = panelRect.width;
            DrawTabs(windowWidth);

            if (selectedTab == EmojiTab.History
                && GUI.Button(
                    new Rect(windowWidth - 112f, 26f, 102f, 28f),
                    UI.TranslateColoredText("清空历史"),
                    actionButtonStyle))
            {
                EmojiConfig.instance.ClearHistory();
                guiActionTriggered = true;
            }

            Rect contentRect = new Rect(8f, 62f, windowWidth - 16f, panelRect.height - 70f);
            if (selectedTab == EmojiTab.Guide)
            {
                DrawUploadGuide(contentRect);
            }
            else
            {
                DrawEmojiGrid(
                    contentRect,
                    selectedTab == EmojiTab.History ? EmojiConfig.instance.historyEmojis : EmojiConfig.instance.allEmojis,
                    selectedTab == EmojiTab.History);
            }

            if (Time.unscaledTime < guideCopyFeedbackUntil)
            {
                hoverTip = guideCopyFeedback;
            }

            if (!string.IsNullOrEmpty(hoverTip))
            {
                Vector2 mousePosition = Event.current.mousePosition;
                Rect tipRect = new Rect(
                    Mathf.Clamp(mousePosition.x + 12f, 4f, windowWidth - 164f),
                    Mathf.Clamp(mousePosition.y + 12f, 4f, panelRect.height - 30f),
                    160f,
                    24f);
                GUI.Box(tipRect, hoverTip, contentBoxStyle);
            }

            GUI.DragWindow(new Rect(0f, 0f, windowWidth, 22f));
        }

        private void DrawTabs(float windowWidth)
        {
            const float left = 10f;
            const float gap = 4f;
            const float reservedActionWidth = 106f;
            float tabWidth = (windowWidth - left * 2f - reservedActionWidth - gap * 3f) / 3f;

            DrawTabButton(new Rect(left, 26f, tabWidth, 28f), EmojiTab.History, "历史记录");
            DrawTabButton(new Rect(left + tabWidth + gap, 26f, tabWidth, 28f), EmojiTab.All, "全部表情");
            DrawTabButton(new Rect(left + (tabWidth + gap) * 2f, 26f, tabWidth, 28f), EmojiTab.Guide, "传图教程");
        }

        private void DrawTabButton(Rect rect, EmojiTab tab, string label)
        {
            bool selected = selectedTab == tab;
            bool nextSelected = GUI.Toggle(rect, selected, UI.TranslateColoredText(label), UI.styleChatNativeButton());
            if (nextSelected && !selected)
            {
                selectedTab = tab;
                scrollPos = Vector2.zero;
            }
        }

        private void DrawUploadGuide(Rect contentRect)
        {
            float x = contentRect.x + 14f;
            float width = contentRect.width - 28f;
            float y = contentRect.y + 10f;

            GUI.Label(new Rect(x, y, width, 30f), UI.TranslateButtonText("发送自己的图片"), guideTitleStyle);
            y += 38f;
            DrawGuideLine(ref y, x, width, "1. 先把图片上传到你信任的图床。", 40f);
            DrawGuideLine(ref y, x, width, "2. 上传完成后复制图片直链，链接必须以 http:// 或 https:// 开头。", 54f);
            DrawGuideLine(ref y, x, width, "3. 在聊天框发送下面的格式，把示例链接替换成你的图片直链。", 54f);

            Rect exampleRect = new Rect(x + 12f, y, width - 24f, 42f);
            if (GUI.Button(exampleRect, UploadExampleFormat, actionButtonStyle))
            {
                GUIUtility.systemCopyBuffer = UploadExampleFormat;
                guideCopyFeedback = UI.TranslateButtonText("示例格式已复制");
                guideCopyFeedbackUntil = Time.unscaledTime + 2f;
            }

            if (exampleRect.Contains(Event.current.mousePosition)
                && Time.unscaledTime >= guideCopyFeedbackUntil)
            {
                hoverTip = UI.TranslateButtonText("点击示例格式复制");
            }

            y += 54f;

            DrawGuideLine(ref y, x, width, "4. 图片发送成功后会自动进入历史记录，下次可以直接点击发送。", 54f);
            DrawGuideLine(ref y, x, width, "提示：网页地址不等于图片直链。直链通常以 .png、.jpg 或 .jpeg 结尾，也可能带查询参数。", 72f);
            DrawGuideLine(ref y, x, width, "请勿上传隐私图片，公开图床中的图片链接可能被其他人访问。", 48f);
        }

        private void DrawGuideLine(ref float y, float x, float width, string text, float height)
        {
            GUI.Label(new Rect(x, y, width, height), UI.TranslateButtonText(text), guideBodyStyle);
            y += height;
        }

        private void DrawEmojiGrid(Rect scrollRect, List<EmojiData> items, bool showDelete)
        {
            if (items == null || items.Count == 0)
            {
                GUI.Label(new Rect(scrollRect.x + 10f, scrollRect.y + 12f, scrollRect.width - 20f, 28f),
                    UI.TranslateButtonText(showDelete ? "还没有历史记录" : "没有可用表情"), emptyStyle);
                return;
            }

            int columnCount = Mathf.Max(1, Mathf.FloorToInt((scrollRect.width - 8f) / TileWidth));
            int rowCount = Mathf.CeilToInt(items.Count / (float)columnCount);
            float contentWidth = columnCount * TileWidth + 4f;
            float contentHeight = Mathf.Max(scrollRect.height - 4f, rowCount * TileHeight + 4f);
            Rect contentRect = new Rect(0f, 0f, contentWidth, contentHeight);

            scrollPos = GUI.BeginScrollView(scrollRect, scrollPos, contentRect);

            int firstRow = Mathf.Max(0, Mathf.FloorToInt(scrollPos.y / TileHeight) - 1);
            int lastRow = Mathf.Min(rowCount - 1, Mathf.CeilToInt((scrollPos.y + scrollRect.height) / TileHeight) + 1);
            for (int row = firstRow; row <= lastRow && !guiActionTriggered; row++)
            {
                int firstIndex = row * columnCount;
                int lastIndex = Mathf.Min(items.Count, firstIndex + columnCount);
                for (int index = firstIndex; index < lastIndex; index++)
                {
                    EmojiData emoji = items[index];
                    Rect tileRect = new Rect((index % columnCount) * TileWidth + 2f, row * TileHeight + 2f, TileWidth, TileHeight);
                    DrawEmojiTile(tileRect, emoji, showDelete);
                    if (guiActionTriggered)
                    {
                        break;
                    }
                }
            }

            GUI.EndScrollView();
        }

        private void DrawEmojiTile(Rect tileRect, EmojiData emoji, bool showDelete)
        {
            if (emoji == null || string.IsNullOrEmpty(emoji.emojiUrl))
            {
                return;
            }

            string url = emoji.emojiUrl.Trim();
            EnsureThumbnail(url);

            Rect imageRect = new Rect(tileRect.x + 2f, tileRect.y + 2f, CellSize, CellSize);
            Texture2D texture;
            bool loaded = thumbnailCache.TryGetValue(url, out texture) && texture != null;
            bool clicked = loaded
                ? GUI.Button(imageRect, texture, emojiButtonStyle)
                : GUI.Button(imageRect, "...", emojiButtonStyle);

            if (imageRect.Contains(Event.current.mousePosition))
            {
                hoverTip = string.IsNullOrEmpty(emoji.emojiName) || emoji.emojiName == "收到的表情"
                    ? UI.TranslateButtonText("收到的表情")
                    : emoji.emojiName;
            }

            if (clicked)
            {
                SelectEmoji(emoji);
                return;
            }

            if (showDelete)
            {
                Rect deleteRect = new Rect(tileRect.x + 15f, tileRect.y + CellSize + 5f, 24f, 20f);
                if (GUI.Button(deleteRect, "×", actionButtonStyle))
                {
                    EmojiConfig.instance.RemoveFromHistory(emoji);
                    guiActionTriggered = true;
                }
            }
        }

        private void SelectEmoji(EmojiData emoji)
        {
            EmojiConfig.instance.RecordEmoji(emoji);
            string tag = "[pic]" + emoji.emojiUrl + "[/pic]";
            Chat.SendSingleLine(tag, false, ChatRecordEntryKind.PlayerChat, false);

            showPanel = false;
            guiActionTriggered = true;
            if (HookNetChat.showMethod != null && NetChat.instance != null)
            {
                HookNetChat.showMethod.Invoke(NetChat.instance, new object[] { true, false });
            }
        }

        private void EnsureThumbnail(string url)
        {
            if (thumbnailCache.ContainsKey(url) || downloadingUrls.Contains(url))
            {
                TouchThumbnail(url);
                return;
            }

            float retryAt;
            if (thumbnailRetryAt.TryGetValue(url, out retryAt) && Time.unscaledTime < retryAt)
            {
                return;
            }

            downloadingUrls.Add(url);
            StartCoroutine(UrlImage.LoadThumbnail(url, ThumbnailSize, texture =>
            {
                downloadingUrls.Remove(url);
                if (texture == null)
                {
                    thumbnailRetryAt[url] = Time.unscaledTime + ThumbnailRetryDelay;
                    return;
                }

                thumbnailRetryAt.Remove(url);

                Texture2D oldTexture;
                if (thumbnailCache.TryGetValue(url, out oldTexture))
                {
                    if (texture != oldTexture)
                    {
                        Destroy(texture);
                    }

                    TouchThumbnail(url);
                    return;
                }

                thumbnailCache[url] = texture;
                TouchThumbnail(url);
                TrimThumbnailCache();
            }));
        }

        private void TouchThumbnail(string url)
        {
            LinkedListNode<string> node = thumbnailLru.Find(url);
            if (node != null)
            {
                thumbnailLru.Remove(node);
            }

            if (thumbnailCache.ContainsKey(url))
            {
                thumbnailLru.AddFirst(url);
            }
        }

        private void TrimThumbnailCache()
        {
            while (thumbnailLru.Count > MaxCachedThumbnails)
            {
                LinkedListNode<string> last = thumbnailLru.Last;
                string url = last.Value;
                thumbnailLru.RemoveLast();

                Texture2D texture;
                if (thumbnailCache.TryGetValue(url, out texture))
                {
                    thumbnailCache.Remove(url);
                    if (texture != null)
                    {
                        Destroy(texture);
                    }
                }
            }
        }

        private void DrawInputButtons()
        {
            if (!TryGetInputRect(out Rect inputRect))
            {
                return;
            }

            Rect emojiButtonRect = new Rect(inputRect.xMin - inputRect.height * 2f - 6f, inputRect.y, inputRect.height * 2f, inputRect.height);
            if (GUI.Button(emojiButtonRect, UI.TranslateColoredText("表情"), actionButtonStyle))
            {
                showPanel = !showPanel;
            }

            if (showPanel)
            {
                panelRect.x = emojiButtonRect.x;
                panelRect.y = emojiButtonRect.y - 10f - panelRect.height;
                panelRect = ClampPanelRect(panelRect);
            }
        }

        private static Rect ClampPanelRect(Rect rect)
        {
            float maxX = Mathf.Max(4f, UI.GuiScreenWidth - rect.width - 4f);
            float maxY = Mathf.Max(4f, UI.GuiScreenHeight - rect.height - 4f);
            rect.x = Mathf.Clamp(rect.x, 4f, maxX);
            rect.y = Mathf.Clamp(rect.y, 4f, maxY);
            return rect;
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
                worldCorners[0].x / UI.GuiScale,
                (Screen.height - worldCorners[2].y) / UI.GuiScale,
                width / UI.GuiScale,
                height / UI.GuiScale);
            return true;
        }

        private void EnsureStyles()
        {
            if (stylesInitialized || GUI.skin == null)
            {
                return;
            }

            UI.EnsureStyles();
            emojiButtonStyle = new GUIStyle(UI.styleChatNativeButton())
            {
                padding = new RectOffset(1, 1, 1, 1),
                alignment = TextAnchor.MiddleCenter
            };
            actionButtonStyle = new GUIStyle(UI.styleChatNativeButton())
            {
                padding = new RectOffset(0, 0, 0, 0),
                alignment = TextAnchor.MiddleCenter
            };
            windowStyle = new GUIStyle(UI.styleChatNativeWindow());
            contentBoxStyle = new GUIStyle(UI.styleChatNativeBox());
            emptyStyle = new GUIStyle(UI.styleChatNativeLabel())
            {
                alignment = TextAnchor.UpperLeft
            };
            guideTitleStyle = new GUIStyle(UI.styleChatNativeLabel())
            {
                alignment = TextAnchor.UpperLeft,
                fontStyle = FontStyle.Bold
            };
            guideBodyStyle = new GUIStyle(UI.styleChatNativeLabel())
            {
                alignment = TextAnchor.UpperLeft,
                wordWrap = true
            };
            stylesInitialized = true;
        }
    }
}
