using Multiplayer;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace YxModDll.Mod.Emoji
{
    [System.Reflection.Obfuscation(Exclude = true, Feature = "renaming,hidemethods", ApplyToMembers = true)]
    public partial class EmojiManager : MonoBehaviour
    {
        private enum EmojiTab
        {
            History,
            Favorites,
            All,
            Upload,
            FunBox
        }

        private const int ThumbnailSize = 128;
        private const int MaxCachedThumbnails = 128;
        private const float CellSize = 64f;
        private const float TileWidth = 80f;
        private const float TileHeight = 100f;
        private const float HistorySaveInterval = 1.5f;
        private const float ThumbnailRetryDelay = 10f;

        private Vector2 scrollPos;
        private string hoverTip = string.Empty;
        private Rect panelRect = new Rect(100, 100, 660, 560);
        private bool showPanel;
        private bool placePanelNearInput;
        private bool guiActionTriggered;
        private float nextHistorySaveTime;
        private EmojiTab selectedTab = EmojiTab.History;

        private readonly Dictionary<string, Texture2D> thumbnailCache = new Dictionary<string, Texture2D>();
        private readonly Dictionary<string, float> thumbnailRetryAt = new Dictionary<string, float>();
        private readonly LinkedList<string> thumbnailLru = new LinkedList<string>();
        private readonly HashSet<string> downloadingUrls = new HashSet<string>();

        private GUIStyle emojiButtonStyle;
        private GUIStyle actionButtonStyle;
        private GUIStyle contentBoxStyle;
        private GUIStyle emptyStyle;
        private GUIStyle guideBodyStyle;
        private GUIStyle inputStyle;
        private GUIStyle[] menuStyles;
        private bool stylesInitialized;
        private string hoveredUrl, hoveredName, hoverTextureUrl, hoverLoadingUrl, hoverFailedUrl;
        private Texture2D hoveredTexture, hoverTexture;
        private EmojiAnimation hoverAnimation;
        private float hoverRetryAt;
        private bool gridHoverAllowed;
        private Texture2D popupTexture;
        private float popupHeight;
        private float popupWidth;
        private string popupName;

        public void TogglePanel()
        {
            showPanel = !showPanel;
            placePanelNearInput = showPanel;
        }

        private void Start()
        {
            activePanel = this;
            LoadMedia();
            // 初始化历史文件；写盘失败时由 Update 定时重试。
            EmojiConfig.instance.SaveNow();
            nextHistorySaveTime = Time.unscaledTime + HistorySaveInterval;
        }

        private void Update()
        {
            if (showPanel && mediaAnimation != null) mediaAnimation.Update();
            if (hoverAnimation != null && hoverTextureUrl == hoveredUrl && (showPanel || NetChat.typing)) hoverAnimation.Update();
            EmojiConfig config = EmojiConfig.instance;
            if (config.HasPendingSave && Time.unscaledTime >= nextHistorySaveTime)
            {
                config.SaveNow();
                nextHistorySaveTime = Time.unscaledTime + HistorySaveInterval;
            }
        }

        private void OnDestroy()
        {
            if (activePanel == this) activePanel = null;
            ReleaseMediaPreview();
            if (hoverAnimation != null) hoverAnimation.Dispose();
            else if (hoverTexture != null) Destroy(hoverTexture);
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

        private void LateUpdate()
        {
            useGUILayout = NetChat.typing;
        }

        private void OnGUI()
        {
            if (!NetChat.typing)
            {
                showPanel = false;
                hoveredUrl = null; hoveredTexture = null; hoveredName = null;
                return;
            }
            using (UI.BeginGuiScale())
            {
                EnsureStyles();
                DrawInputButtons();

                if (!showPanel || !NetChat.typing)
                {
                    showPanel = false;
                    hoveredUrl = null; hoveredTexture = null; hoveredName = null;
                    UrlImage.ImageMsgTag image = NetChat.typing && HookNetChat.instance != null ? HookNetChat.instance.HoveredImage() : null;
                    if (image != null)
                    {
                        hoveredTexture = image.loadedTex; hoveredName = "图片预览";
                        if (image.animation == null) hoveredUrl = image.picUrl;
                        DrawLargeHoverPreview();
                    }
                    return;
                }

                if (Event.current.type == EventType.KeyDown && (Event.current.control || Event.current.command)
                    && Event.current.keyCode == KeyCode.V && PasteImage(false)) Event.current.Use();

                ClampPanelRect(ref panelRect);
                panelRect = GUI.Window(9999, panelRect, DrawWindow, "", GUIStyle.none);
                DrawLargeHoverPreview();
            }
        }

        private void DrawWindow(int id)
        {
            hoverTip = string.Empty;
            hoveredUrl = null; hoveredTexture = null; hoveredName = null;
            guiActionTriggered = false;

            float windowWidth = panelRect.width;
            float border = UI_Windows.biankuangsize;
            float titleHeight = UI_Windows.biaotiUiheight;
            Rect window = new Rect(0, 0, windowWidth, panelRect.height);
            UI.CreatUiBox(window, UI_Windows.WindowsTexture);
            UI.LabelAt(10f, 0f, windowWidth - 50f, titleHeight, "表情", UI.styleTitle());
            if (UI.ButtonAt(windowWidth - 30f, (titleHeight - 28f) * 0.5f, 25f, 28f, "━", UI.styleButton()))
            { ClosePanel(); return; }

            Rect client = new Rect(border, titleHeight, windowWidth - border * 2f, panelRect.height - titleHeight - border);
            UI.CreatUiBox(client, UI_Windows.gongnengquTexture);
            Rect navigation = new Rect(client.x, client.y, client.width, 40f);
            Rect pane = new Rect(client.x, navigation.yMax + border, client.width, client.height - navigation.height - border);
            UI.CreatUiBox(navigation, UI_Windows.gongnengquTexture2);
            UI.CreatUiBox(pane, UI_Windows.gongnengquTexture2);
            DrawTabs(ref navigation);
            Rect contentRect = new Rect(pane.x + 8f, pane.y + 10f, pane.width - 16f, pane.height - 80f);
            if (selectedTab == EmojiTab.Upload)
            {
                DrawMedia(ref contentRect);
            }
            else if (selectedTab == EmojiTab.FunBox)
            {
                DrawFunBox(ref contentRect);
            }
            else
            {
                float clearWidth = selectedTab == EmojiTab.History ? 116f : 0f;
                UI.LabelAt(contentRect.x, contentRect.y + 2f, 44f, 28f, "搜索", emptyStyle);
                search = GUI.TextField(new Rect(contentRect.x + 48f, contentRect.y, contentRect.width - 48f - clearWidth, 30f), search, 80, inputStyle);
                if (selectedTab == EmojiTab.History && UI.ButtonAt(contentRect.xMax - 108f, contentRect.y, 108f, 30f, "清空历史", actionButtonStyle))
                { EmojiConfig.instance.ClearHistory(); guiActionTriggered = true; }
                contentRect.y += 40f; contentRect.height -= 40f;
                DrawEmojiGrid(
                    ref contentRect,
                    FilterEmojis(selectedTab == EmojiTab.History ? EmojiConfig.instance.historyEmojis
                        : selectedTab == EmojiTab.Favorites ? favorites.items : EmojiConfig.instance.allEmojis),
                    selectedTab == EmojiTab.History || selectedTab == EmojiTab.Favorites);
            }
            UI.LabelAt(pane.x + 10f, pane.yMax - 60f, pane.width - 20f, 52f, mediaStatus, guideBodyStyle);

            if (!string.IsNullOrEmpty(hoverTip) && hoveredTexture == null && hoveredUrl == null)
            {
                Vector2 mousePosition = Event.current.mousePosition;
                Rect tipRect = new Rect(
                    Mathf.Clamp(mousePosition.x + 12f, 4f, windowWidth - 164f),
                    Mathf.Clamp(mousePosition.y + 12f, 4f, panelRect.height - 30f),
                    160f,
                    24f);
                GUI.Box(tipRect, ColorfulSpeek.colorshows(hoverTip), contentBoxStyle);
            }

            GUI.DragWindow(new Rect(0f, 0f, windowWidth - 36f, titleHeight));
        }

        private void DrawTabs(ref Rect navigation)
        {
            string[] labels = { "历史记录", "我的收藏", "全部表情", "上传图片", "FunBox" };
            float tabWidth = (navigation.width - 8f - 4f * (labels.Length - 1)) / labels.Length;
            for (int i = 0; i < labels.Length; i++)
            {
                Rect tabRect = new Rect(navigation.x + 4f + i * (tabWidth + 4f), navigation.y + 4f, tabWidth, 30f);
                DrawTabButton(ref tabRect, (EmojiTab)i, labels[i]);
            }
        }

        // 旧版 Mono x64 下，Reactor 的动态尾调用会损坏按值传递的 Rect。
        private void DrawTabButton(ref Rect rect, EmojiTab tab, string label)
        {
            bool selected = selectedTab == tab;
            if (UI.ButtonAt(ref rect, label, UI.styleButton_Tab(selected)) && !selected)
            {
                selectedTab = tab;
                scrollPos = Vector2.zero;
                if (tab == EmojiTab.FunBox && !funBoxLoaded && !funBoxLoading) StartCoroutine(LoadFunBoxCatalog());
            }
        }

        private void DrawEmojiGrid(ref Rect scrollRect, List<EmojiData> items, bool showDelete)
        {
            if (items == null || items.Count == 0)
            {
                UI.LabelAt(scrollRect.x + 10f, scrollRect.y + 12f, scrollRect.width - 20f, 28f, selectedTab == EmojiTab.Favorites ? "还没有收藏表情" : selectedTab == EmojiTab.History ? "还没有历史记录" : "没有可用表情", emptyStyle);
                return;
            }

            int columnCount = Mathf.Max(1, Mathf.FloorToInt((scrollRect.width - 8f) / TileWidth));
            int rowCount = Mathf.CeilToInt(items.Count / (float)columnCount);
            float contentWidth = columnCount * TileWidth + 4f;
            float contentHeight = Mathf.Max(scrollRect.height - 4f, rowCount * TileHeight + 4f);
            Rect contentRect = new Rect(0f, 0f, contentWidth, contentHeight);

            gridHoverAllowed = scrollRect.Contains(Event.current.mousePosition);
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
                    DrawEmojiTile(ref tileRect, emoji, showDelete);
                    if (guiActionTriggered)
                    {
                        break;
                    }
                }
            }

            GUI.EndScrollView();
        }

        private void DrawEmojiTile(ref Rect tileRect, EmojiData emoji, bool showDelete)
        {
            if (emoji == null || string.IsNullOrEmpty(emoji.emojiUrl))
            {
                return;
            }

            string url = emoji.emojiUrl.Trim();
            string thumbnailUrl = string.IsNullOrEmpty(emoji.thumbnailUrl) ? url : emoji.thumbnailUrl;
            EnsureThumbnail(thumbnailUrl);

            Rect imageRect = new Rect(tileRect.x + (TileWidth - CellSize) * 0.5f, tileRect.y + 4f, CellSize, CellSize);
            Texture2D texture;
            bool loaded = thumbnailCache.TryGetValue(thumbnailUrl, out texture) && texture != null;
            // 点击区域保持不变，图片单独绘制，避免 GUI.Button 的贴图颜色转换和灰色染色。
            bool clicked = UI.ButtonAt(ref imageRect, loaded ? "" : "...", emojiButtonStyle);
            if (loaded)
            {
                Rect contentRect = new Rect(imageRect.x + 1f, imageRect.y + 1f, imageRect.width - 2f, imageRect.height - 2f);
                UI.DrawImage(ref contentRect, texture, ScaleMode.ScaleToFit);
            }

            if (gridHoverAllowed && imageRect.Contains(Event.current.mousePosition))
            {
                hoverTip = string.IsNullOrEmpty(emoji.emojiName) || emoji.emojiName == "收到的表情"
                    ? UI.TranslateButtonText("收到的表情")
                    : emoji.emojiName;
                hoveredUrl = url; hoveredTexture = loaded ? texture : null; hoveredName = hoverTip;
            }

            if (clicked)
            {
                SelectEmoji(emoji);
                return;
            }

            Rect starRect = new Rect(tileRect.x + 10f, tileRect.y + CellSize + 8f, 28f, 22f);
            if (UI.ButtonAt(ref starRect, IsFavorite(url) ? "★" : "☆", actionButtonStyle))
            { ToggleFavorite(emoji); guiActionTriggered = true; }
            if (showDelete)
            {
                Rect deleteRect = new Rect(tileRect.x + 42f, tileRect.y + CellSize + 8f, 28f, 22f);
                if (UI.ButtonAt(ref deleteRect, "×", actionButtonStyle))
                {
                    if (selectedTab == EmojiTab.Favorites) ToggleFavorite(emoji);
                    else EmojiConfig.instance.RemoveFromHistory(emoji);
                    guiActionTriggered = true;
                }
            }
        }

        private void SelectEmoji(EmojiData emoji)
        {
            string url;
            if (!EmojiMediaProtocol.TryImageUrl(emoji.emojiUrl, out url)) { mediaStatus = "图片直链无效"; return; }
            EmojiConfig.instance.RecordEmoji(emoji);
            string tag = "[pic]" + url + "[/pic]";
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
            if (!UI.TryGetChatInputRect(out Rect inputRect))
            {
                return;
            }

            Rect emojiButtonRect = new Rect(inputRect.xMin - inputRect.height * 2f - 6f, inputRect.y, inputRect.height * 2f, inputRect.height);
            if (UI.ButtonAt(ref emojiButtonRect, "表情", actionButtonStyle))
            {
                TogglePanel();
            }

            if (showPanel && placePanelNearInput)
            {
                panelRect.x = emojiButtonRect.x;
                panelRect.y = emojiButtonRect.y - 10f - panelRect.height;
                ClampPanelRect(ref panelRect);
                placePanelNearInput = false;
            }
        }

        private static void ClampPanelRect(ref Rect rect)
        {
            float maxX = Mathf.Max(4f, UI.GuiScreenWidth - rect.width - 4f);
            float maxY = Mathf.Max(4f, UI.GuiScreenHeight - rect.height - 4f);
            rect.x = Mathf.Clamp(rect.x, 4f, maxX);
            rect.y = Mathf.Clamp(rect.y, 4f, maxY);
        }

        private void EnsureStyles()
        {
            if (GUI.skin == null)
            {
                return;
            }

            UI.EnsureStyles();
            if (!stylesInitialized)
            {
                emojiButtonStyle = new GUIStyle(UI.styleButton()) { padding = new RectOffset(1, 1, 1, 1) };
                actionButtonStyle = new GUIStyle(UI.styleButton()) { padding = new RectOffset(2, 2, 1, 1) };
                contentBoxStyle = new GUIStyle { border = new RectOffset(RoundedUI.Radius, RoundedUI.Radius, RoundedUI.Radius, RoundedUI.Radius), normal = { background = UI_Windows.gongnengquTexture, textColor = Color.white }, alignment = TextAnchor.MiddleCenter };
                emptyStyle = new GUIStyle(UI.styleLabel()) { alignment = TextAnchor.UpperLeft, wordWrap = true };
                guideBodyStyle = new GUIStyle(emptyStyle);
                inputStyle = UI.SetTxtStyle();
                menuStyles = new[] { emojiButtonStyle, actionButtonStyle, contentBoxStyle, emptyStyle, guideBodyStyle, inputStyle };
                stylesInitialized = true;
            }
            GUIStyle menu = UI.styleButton();
            foreach (GUIStyle style in menuStyles)
            { style.font = menu.font; style.fontSize = menu.fontSize; style.richText = style != inputStyle; }
            actionButtonStyle.normal = menu.normal; actionButtonStyle.hover = menu.hover; actionButtonStyle.active = menu.active;
            emojiButtonStyle.normal = menu.normal; emojiButtonStyle.hover = menu.hover; emojiButtonStyle.active = menu.active;
            GUIStyle input = UI.SetTxtStyle();
            inputStyle.normal = input.normal; inputStyle.hover = input.hover; inputStyle.focused = input.focused;
            contentBoxStyle.normal.background = UI_Windows.gongnengquTexture;
        }

        private void DrawLargeHoverPreview()
        {
            if (hoveredUrl == null && hoveredTexture == null) return;
            Texture2D texture = hoveredTexture;
            if (hoveredUrl != null)
            {
                if (hoverTextureUrl == hoveredUrl && hoverTexture != null) texture = hoverTexture;
                else if (hoverLoadingUrl == null && (hoverFailedUrl != hoveredUrl || Time.unscaledTime >= hoverRetryAt))
                    StartCoroutine(LoadHoverImage(hoveredUrl));
            }
            if (texture == null) return;
            float pixelScale = UI.GuiScale;
            float width = texture.width / pixelScale;
            float height = texture.height / pixelScale;
            float fit = Mathf.Min(1f, (UI.GuiScreenWidth - 24f) / width, (UI.GuiScreenHeight - 70f) / height);
            width *= fit;
            height *= fit;
            Vector2 mouse = Event.current.mousePosition;
            float x = mouse.x + 24f;
            if (x + width + 12f > UI.GuiScreenWidth) x = mouse.x - width - 24f;
            Rect box = new Rect(Mathf.Clamp(x, 8f, Mathf.Max(8f, UI.GuiScreenWidth - width - 20f)),
                Mathf.Clamp(mouse.y - 12f, 8f, Mathf.Max(8f, UI.GuiScreenHeight - height - 52f)), width + 12f, height + 44f);
            // Align the image origin to framebuffer pixels for a sharp 1:1 view.
            box.x = Mathf.Round((box.x + 6f) * pixelScale) / pixelScale - 6f;
            box.y = Mathf.Round((box.y + 6f) * pixelScale) / pixelScale - 6f;
            popupTexture = texture; popupHeight = height; popupWidth = width; popupName = hoveredName;
            GUI.Window(10001, box, DrawHoverWindow, "", GUIStyle.none);
            GUI.BringWindowToFront(10001);
        }

        private void DrawHoverWindow(int id)
        {
            Rect frame = new Rect(0f, 0f, popupWidth + 12f, popupHeight + 44f);
            UI.CreatUiBox(frame, UI_Windows.WindowsTexture);
            Rect imageBackground = new Rect(5f, 5f, popupWidth + 2f, popupHeight + 2f);
            UI.CreatUiBox(imageBackground, UI_Windows.gongnengquTexture);
            Rect image = new Rect(6f, 6f, popupWidth, popupHeight);
            if (popupTexture != null) UI.DrawImage(ref image, popupTexture, ScaleMode.ScaleToFit);
            Rect title = new Rect(8f, popupHeight + 10f, popupWidth - 4f, 28f);
            UI.LabelAt(ref title, popupName ?? "图片预览", emptyStyle);
        }

        private IEnumerator LoadHoverImage(string url)
        {
            hoverLoadingUrl = url;
            Texture2D original = null; EmojiAnimation animation = null;
            yield return UrlImage.LoadMedia(url, int.MaxValue, (value, gif) => { original = value; animation = gif; });
            hoverLoadingUrl = null;
            if (original == null) { hoverFailedUrl = url; hoverRetryAt = Time.unscaledTime + ThumbnailRetryDelay; yield break; }
            if (hoverAnimation != null) hoverAnimation.Dispose();
            else if (hoverTexture != null) Destroy(hoverTexture);
            hoverAnimation = animation;
            hoverTexture = original; hoverTextureUrl = url; hoverFailedUrl = null;
        }
    }
}
