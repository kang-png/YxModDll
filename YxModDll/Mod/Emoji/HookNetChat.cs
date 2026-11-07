using Multiplayer;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.UI;
using static YxModDll.Mod.Emoji.UrlImage;



namespace YxModDll.Mod.Emoji
{
    [Obfuscation(Exclude = true, Feature = "renaming,hidemethods", ApplyToMembers = true)]
    public class HookNetChat:MonoBehaviour
    {
        private const int ChatThumbnailSize = 256;
        internal const float ChatImageHeight = 100f;
        private Transform oldParent;
        private GameObject chatRoot;
        private GameObject content;
        private GameObject viewport;
        internal const int MaxMessages = 200;
        internal const int MaxCachedMedia = 12;
        private readonly Queue<ImageMsgTag> previewQueue = new Queue<ImageMsgTag>();
        private readonly LinkedList<ImageMsgTag> mediaCache = new LinkedList<ImageMsgTag>();
        private ScrollRect scroll;
        private CanvasGroup interaction;
        private Text latestLabel;
        private Text nativeText;
        private RectTransform rootRect;
        private GameObject latest;
        private bool layoutDirty, followLatest = true, wasTyping;
        private Vector2 viewportSize;
        private int unread;
        private int displayedUnread = -2;
        private NetHost sessionLocal, sessionServer;
        public static HookNetChat instance;
        private static FieldInfo muteField = typeof(NetHost).GetField("mute", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        private static FieldInfo dismissInField = typeof(NetChat).GetField("dismissIn", 
                                                                           BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        private void Start()
        {
            instance = this;
            nativeText = NetChat.instance.text;
            oldParent = nativeText.transform.parent;
            if (oldParent == null)
            {
                return;
            }

            Patches.Patcher2.MethodPatch(typeof(NetChat), "Print", new Type[] { typeof(string) }, typeof(HookNetChat), "Print", new Type[] { typeof(string) });
            Patches.Patcher2.MethodPatch(typeof(NetChat), "OnReceive", new Type[] { typeof(uint), typeof(string), typeof(string) },
                                 typeof(HookNetChat), "OnReceive", new Type[] { typeof(uint), typeof(string), typeof(string) });

            //隐藏原版聊天消息窗口
            if (NetChat.instance.text != null)
            {
                NetChat.instance.text.gameObject.SetActive(false);
            }
            // Keep the native MessageArea, its Image and its CanvasGroup fade.
            // Only replace the cropped Text with scrollable message content.
            删除旧的();//测试的时候用
            InitUI();
            NetChat.instance.input.characterLimit = RichChatMessage.MaxJsonLength + 16;
            EmojiChatInput.Attach(NetChat.instance.input);

        }
        private void OnApplicationQuit() { EmojiAtlas.Release(); EmojiFont.Release(); }
        void Update()
        {
            RichChatService.TickSession();
            ObserveSession();
            if (chatRoot == null) return;
            bool typing = NetChat.typing;
            interaction.blocksRaycasts = interaction.interactable = typing;
            scroll.enabled = typing;
            Vector2 size = viewport.GetComponent<RectTransform>().rect.size;
            if (size != viewportSize) { viewportSize = size; layoutDirty = true; }
            if (typing != wasTyping)
            {
                if (!typing) { followLatest = true; unread = 0; }
                wasTyping = typing;
                layoutDirty = true;
            }
            UpdateGuide();
            LoadNextPreview();
        }

        internal void RequestPreview(ImageMsgTag tag)
        {
            if (tag == null || tag.isDestroyed) return;
            if (tag.loadedTex != null)
            {
                RememberPreview(tag);
                if (tag.animation != null) tag.animation.Resume();
                return;
            }
            if (tag.previewQueued) return;
            tag.previewQueued = true; previewQueue.Enqueue(tag);
        }

        private void LoadNextPreview()
        {
            // Cull callbacks run during Canvas rebuilding. Decode later in
            // Update, one preview per frame, instead of stalling that rebuild.
            while (previewQueue.Count > 0)
            {
                ImageMsgTag tag = previewQueue.Dequeue();
                if (tag == null) continue;
                tag.previewQueued = false;
                if (tag.isDestroyed || tag.rawImage == null || !tag.rawImage.isActiveAndEnabled || tag.rawImage.canvasRenderer.cull) continue;
                if (tag.loadedTex == null && tag.loadPreview != null) { tag.loadPreview(); break; }
            }
        }

        private void RememberPreview(ImageMsgTag tag)
        {
            if (tag.cacheNode == null) tag.cacheNode = mediaCache.AddLast(tag);
            else { mediaCache.Remove(tag.cacheNode); mediaCache.AddLast(tag.cacheNode); }
            while (mediaCache.Count > MaxCachedMedia)
            {
                LinkedListNode<ImageMsgTag> oldest = mediaCache.First;
                while (oldest != null && oldest.Value != null && oldest.Value.rawImage != null
                    && oldest.Value.rawImage.isActiveAndEnabled && !oldest.Value.rawImage.canvasRenderer.cull) oldest = oldest.Next;
                if (oldest == null) break;
                ImageMsgTag evicted = oldest.Value;
                mediaCache.Remove(oldest);
                if (evicted != null) { evicted.cacheNode = null; evicted.ReleasePreview(); }
            }
        }

        internal void ForgetPreview(ImageMsgTag tag)
        {
            if (tag.cacheNode != null) { mediaCache.Remove(tag.cacheNode); tag.cacheNode = null; }
        }

        private void OnGUI() { ChatMessageView.DrawOverlay(); }
        private void LateUpdate()
        {
            FlushLayout();
            if (NetChat.typing && Input.GetMouseButtonUp(0) && !ChatMessageView.HasPopup && !EmojiManager.IsOpen && ContainsPointer(Input.mousePosition))
                ChatMessageView.Refocus();
        }
        private void OnDestroy()
        {
            if (instance == this) instance = null;
        }

        private void ObserveSession()
        {
            NetHost current = NetGame.isNetStarted && NetGame.instance != null ? NetGame.instance.local : null;
            NetHost currentServer = NetGame.isNetStarted && NetGame.instance != null ? NetGame.instance.server : null;
            if (ReferenceEquals(current, sessionLocal) && ReferenceEquals(currentServer, sessionServer)) return;
            sessionLocal = current; sessionServer = currentServer;
            if (content != null)
                while (content.transform.childCount > 0)
                {
                    Transform child = content.transform.GetChild(0);
                    child.gameObject.SetActive(false); child.SetParent(null, false); Destroy(child.gameObject);
                }
            unread = 0; followLatest = true; layoutDirty = true;
        }

        private void InitUI()
        {

            Debug.Log("开始创建新UI");

            //根节点
            chatRoot = new GameObject("CustomChatRoot");
            chatRoot.transform.SetParent(oldParent, false);
            rootRect = chatRoot.AddComponent<RectTransform>();
            rootRect.anchorMin = Vector2.zero; rootRect.anchorMax = Vector2.one;
            rootRect.offsetMin = rootRect.offsetMax = Vector2.zero;
            interaction = chatRoot.AddComponent<CanvasGroup>();
            interaction.blocksRaycasts = interaction.interactable = false;

            // 2. 视口容器（核心：裁剪超出内容，限制显示区域）
            viewport = new GameObject("ChatViewport");
            viewport.transform.SetParent(chatRoot.transform, false);
            RectTransform vpRt = viewport.AddComponent<RectTransform>();
            RectTransform original = nativeText.rectTransform;
            vpRt.anchorMin = original.anchorMin; vpRt.anchorMax = original.anchorMax;
            vpRt.pivot = original.pivot;
            vpRt.offsetMin = original.offsetMin; vpRt.offsetMax = original.offsetMax;
            // An invisible hit surface lets the native-sized blank space scroll.
            viewport.AddComponent<Image>().color = Color.clear;
            // 矩形裁剪：超出视口的内容直接隐藏，彻底解决溢出
            viewport.AddComponent<RectMask2D>();


            // 滚动内容；只在超过历史容量时淘汰最旧的消息。
            content = new GameObject("Content");
            content.transform.SetParent(viewport.transform, false);
            RectTransform contentRt = content.AddComponent<RectTransform>();
            contentRt.anchorMin = new Vector2(0, 1);
            contentRt.anchorMax = new Vector2(1, 1);
            contentRt.pivot = new Vector2(0.5f, 1f);
            contentRt.anchoredPosition = Vector2.zero;
            contentRt.sizeDelta = Vector2.zero;

            // 自动适配文本布局
            VerticalLayoutGroup layout = content.AddComponent<VerticalLayoutGroup>();
            layout.childAlignment = TextAnchor.UpperLeft;
            layout.childControlHeight = true;
            layout.childControlWidth = true;
            layout.childForceExpandHeight = false;
            layout.childForceExpandWidth = true;
            layout.spacing = 0;
            layout.padding = new RectOffset();

            ContentSizeFitter fitter = content.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            scroll = chatRoot.AddComponent<ScrollRect>();
            scroll.viewport = vpRt; scroll.content = contentRt;
            scroll.horizontal = false; scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.inertia = false; scroll.scrollSensitivity = 45;
            scroll.onValueChanged.AddListener(value =>
            {
                if (layoutDirty) return;
                followLatest = contentRt.rect.height <= vpRt.rect.height || contentRt.rect.height - vpRt.rect.height - contentRt.anchoredPosition.y <= 3;
                if (followLatest) unread = 0;
                UpdateGuide();
            });
            latest = new GameObject("LatestMessages", typeof(RectTransform), typeof(Image), typeof(Button));
            latest.transform.SetParent(chatRoot.transform, false);
            RectTransform latestRt = (RectTransform)latest.transform;
            latestRt.anchorMin = latestRt.anchorMax = latestRt.pivot = new Vector2(1, 0);
            latestRt.sizeDelta = new Vector2(165, 26); latestRt.anchoredPosition = new Vector2(-8, 6);
            Image nativeBackground = oldParent.GetComponent<Image>();
            latest.GetComponent<Image>().color = nativeBackground != null ? nativeBackground.color : new Color(0, 0, 0, .9f);
            latest.GetComponent<Button>().onClick.AddListener(() => { GoToLatest(); ChatMessageView.Refocus(); });
            latestLabel = MakeLabel(latest.transform, "Label", 13);
            latestLabel.alignment = TextAnchor.MiddleCenter;
            latestLabel.rectTransform.anchorMin = Vector2.zero; latestLabel.rectTransform.anchorMax = Vector2.one;
            latestLabel.rectTransform.offsetMin = latestLabel.rectTransform.offsetMax = Vector2.zero;
            latest.SetActive(false);

            Debug.Log("[Chat] 自定义聊天UI初始化完成");
        }

        private static Text MakeLabel(Transform parent, string name, int size)
        {
            var go = new GameObject(name, typeof(RectTransform)); go.transform.SetParent(parent, false);
            Text label = go.AddComponent<EmojiText>(); label.font = Resources.GetBuiltinResource<Font>("Arial.ttf");
            label.fontSize = size; label.color = Color.white; label.raycastTarget = false; return label;
        }

        public static void OnReceive(uint clientId, string nick, string msg)
        {
            Debug.Log(nick + " " + msg);
            try
            {
                NetHost netHost = NetGame.instance.FindReadyHost(clientId);
                bool muted = netHost != null && (bool)muteField.GetValue(netHost);
                if (netHost != null && !muted)
                {
                    instance.YxPrint(clientId, nick, msg);
                }
            }
            catch (Exception e)
            {
                Debug.LogError("[Chat] OnReceive 处理消息时发生错误: " + e.Message);
            }
            ChatRecordManager.RecordChatLine(clientId, nick, msg);
        }
        private void YxPrint(uint clientId, string nick, string msg)
        {
            if (!NetChat.visible)
            {
                Patches.Patcher_NetChat.Show(NetChat.instance, true, NetChat.typing);
            }
            dismissInField.SetValue(NetChat.instance, 3f);

            // 图片协议：[pic]URL[/pic]，兼容正文独立传输和富文本内容拼接到 nick 的现有协议。
            if (TryResolveImageMessage(nick, msg, out string imageNick, out string picUrl))
            {
                EmojiConfig.instance.RecordEmoji(picUrl, "收到的表情");
                imageNick = $"<color=#{HexConverter.ColorToHex(NetChat.instance.colors[clientId % NetChat.instance.colors.Length])}>{imageNick}</color>";
                AddImageMessage(imageNick, picUrl, NetGame.instance.FindAnyHost(clientId));
                return;
            }

            // Keep the sender as a separate span instead of flattening identity
            // and body into a Print call (which also recorded chat twice).
            RichChatMessage message = RichChatMessage.FromText(msg);
            AddPlayerMessage(clientId, nick, message);
        }

        internal static void ReceiveRich(uint clientId, string name, RichChatMessage message, bool notice)
        {
            if (instance == null || message == null || NetChat.instance == null) return;
            NetHost host = NetGame.instance.FindAnyHost(clientId);
            if (!notice && host != null && muteField != null && (bool)muteField.GetValue(host)) return;
            if (!NetChat.visible) Patches.Patcher_NetChat.Show(NetChat.instance, true, NetChat.typing);
            dismissInField.SetValue(NetChat.instance, 3f);
            string plain = message.PlainText;
            if (notice) instance.AddRichMessage(message, null);
            else
            {
                instance.AddPlayerMessage(clientId, name, message);
                ChatRecordContext.MarkNextChatLine(ChatRecordEntryKind.PlayerChat);
                ChatRecordManager.RecordChatLine(clientId, name, plain);
                ChatTranslationService.QueueIncomingTranslation(name, plain);
            }
        }

        private void AddPlayerMessage(uint clientId, string name, RichChatMessage message)
        {
            NetHost host = NetGame.instance.FindAnyHost(clientId);
            string prefix = $"<color=#{HexConverter.ColorToHex(NetChat.instance.colors[clientId % NetChat.instance.colors.Length])}>{name}</color> ";
            string plain = message.PlainText;
            message.Prefix(prefix, ChatMessageView.PlayerHover(host));
            message.PlainText = Chat.QuDiaoDaiMa(name, "") + " " + plain;
            AddRichMessage(message, host);
        }

        private const string ChatNameMarkerStart = "<b></b><i></i>";
        private const string ChatNameMarkerEnd = "<i></i><b></b>";

        private static bool TryResolveImageMessage(string nick, string msg, out string imageNick, out string imageUrl)
        {
            imageNick = nick ?? string.Empty;
            if (TryExtractImageUrl(Chat.QuDiaoDaiMa(msg, string.Empty), out imageUrl))
            {
                return true;
            }

            if (TrySplitMarkedImageMessage(nick, out string markedName, out string markedMessage)
                && TryExtractImageUrl(Chat.QuDiaoDaiMa(markedMessage, string.Empty), out imageUrl))
            {
                imageNick = markedName;
                return true;
            }

            string combined = nick ?? string.Empty;
            for (int i = combined.Length - 1; i >= 0; i--)
            {
                if (combined[i] != ' ')
                {
                    continue;
                }

                string candidate = combined.Substring(i + 1);
                if (!TryExtractImageUrl(Chat.QuDiaoDaiMa(candidate, string.Empty), out imageUrl))
                {
                    continue;
                }

                imageNick = combined.Substring(0, i);
                return true;
            }

            imageUrl = string.Empty;
            return false;
        }

        private static bool TrySplitMarkedImageMessage(string text, out string displayName, out string imageMessage)
        {
            displayName = string.Empty;
            imageMessage = string.Empty;
            if (string.IsNullOrEmpty(text))
            {
                return false;
            }

            int startIndex = text.IndexOf(ChatNameMarkerStart, StringComparison.Ordinal);
            if (startIndex < 0)
            {
                return false;
            }

            int nameStart = startIndex + ChatNameMarkerStart.Length;
            int endIndex = text.IndexOf(ChatNameMarkerEnd, nameStart, StringComparison.Ordinal);
            if (endIndex < 0)
            {
                return false;
            }

            displayName = text.Substring(0, startIndex)
                + text.Substring(nameStart, endIndex - nameStart);
            imageMessage = text.Substring(endIndex + ChatNameMarkerEnd.Length).TrimStart();
            return true;
        }

        private static bool TryExtractImageUrl(string message, out string imageUrl)
        {
            imageUrl = string.Empty;
            string text = (message ?? string.Empty).Trim();
            const string startTag = "[pic]";
            const string endTag = "[/pic]";
            if (text.Length <= startTag.Length + endTag.Length
                || !text.StartsWith(startTag, StringComparison.OrdinalIgnoreCase)
                || !text.EndsWith(endTag, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            imageUrl = text.Substring(startTag.Length, text.Length - startTag.Length - endTag.Length).Trim();
            return EmojiMediaProtocol.TryImageUrl(imageUrl, out imageUrl);
        }

        public static void Print(string str)
        {
            if (!NetChat.visible)
            {
                Patches.Patcher_NetChat.Show(NetChat.instance, true, NetChat.typing);
            }
            dismissInField.SetValue(NetChat.instance, 3f);
            str = str.Replace("<#", "<color=#");

            instance.AddTextMessage("", str);
            ChatRecordManager.RecordPrintedLine(str);
        }

        public void AddTextMessage(string sender, string msg)
        {
            AddRichMessage(RichChatMessage.FromText(string.IsNullOrEmpty(sender) ? msg : sender + " " + msg), null);
        }

        private void AddRichMessage(RichChatMessage message, NetHost sender)
        {
            if (content == null) return;
            BeforeMessage();

            GameObject item = new GameObject("YxTextMsg");
            item.transform.SetParent(content.transform, false);

            LayoutElement le = item.AddComponent<LayoutElement>();
            le.minHeight = nativeText.fontSize;
            le.preferredHeight = -1;

            EmojiText txt = item.AddComponent<EmojiText>();
            txt.font = nativeText.font;
            txt.fontSize = nativeText.fontSize;
            txt.fontStyle = nativeText.fontStyle;
            txt.lineSpacing = nativeText.lineSpacing;
            txt.color = nativeText.color;
            txt.alignment = TextAnchor.UpperLeft;
            txt.horizontalOverflow = HorizontalWrapMode.Wrap;
            txt.verticalOverflow = VerticalWrapMode.Overflow;
            txt.supportRichText = true;
            txt.text = message.Text;
            ChatMessageView view = item.AddComponent<ChatMessageView>();
            view.Label = txt; view.Message = message; view.Sender = sender;

        }

        private void AddImageMessage(string sender, string picUrl, NetHost senderHost)
        {
            if (content == null || string.IsNullOrEmpty(picUrl))
                return;
            BeforeMessage();

            GameObject item = new GameObject("ImageMsg");
            item.transform.SetParent(content.transform, false);

            VerticalLayoutGroup group = item.AddComponent<VerticalLayoutGroup>();
            group.childAlignment = TextAnchor.UpperLeft;
            group.childControlHeight = true;
            group.childControlWidth = true;
            group.childForceExpandHeight = false;
            group.childForceExpandWidth = false;
            group.spacing = 2f;

            // 昵称
            GameObject nameObj = new GameObject("Sender");
            nameObj.transform.SetParent(item.transform, false);
            EmojiText nameText = nameObj.AddComponent<EmojiText>();
            nameText.font = nativeText.font;
            nameText.fontSize = nativeText.fontSize;
            nameText.fontStyle = nativeText.fontStyle;
            nameText.lineSpacing = nativeText.lineSpacing;
            nameText.color = nativeText.color;
            nameText.text = sender;
            RichChatMessage nameMessage = RichChatMessage.FromText(sender);
            nameMessage.Spans.Add(new RichChatSpan { Start = 0, End = sender.Length, Action = "player", Hover = ChatMessageView.PlayerHover(senderHost) });
            ChatMessageView nameView = nameObj.AddComponent<ChatMessageView>();
            nameView.Label = nameText; nameView.Message = nameMessage; nameView.Sender = senderHost;
            nameText.horizontalOverflow = HorizontalWrapMode.Overflow;
            nameText.verticalOverflow = VerticalWrapMode.Overflow;
            LayoutElement nameLE = nameObj.AddComponent<LayoutElement>();
            nameLE.minHeight = nativeText.fontSize;
            nameLE.preferredHeight = -1;

            // 图片容器
            GameObject picObj = new GameObject("Pic");
            picObj.transform.SetParent(item.transform, false);
            RawImage img = picObj.AddComponent<RawImage>();
            Texture2D placeholder = UrlImage. GetPlaceholderTex();
            img.texture = placeholder;

            RectTransform rt = img.rectTransform;
            float maxSize = ChatImageHeight;
            rt.sizeDelta = new Vector2(maxSize, maxSize);

            LayoutElement picLE = picObj.AddComponent<LayoutElement>();
            picLE.preferredWidth = maxSize;
            picLE.preferredHeight = maxSize;



            // 居中提示文字：加载中..
            GameObject tipTextObj = new GameObject("TipText");
            tipTextObj.transform.SetParent(picObj.transform, false);
            RectTransform tipRt = tipTextObj.AddComponent<RectTransform>();
            tipRt.anchorMin = Vector2.zero;
            tipRt.anchorMax = Vector2.one;
            tipRt.sizeDelta = Vector2.zero;

            Text tipText = tipTextObj.AddComponent<Text>();
            tipText.font = Resources.GetBuiltinResource<Font>("Arial.ttf");
            tipText.fontSize = 18;
            tipText.color = Color.black;
            tipText.alignment = TextAnchor.MiddleCenter;
            tipText.text = "加载中..";
            tipText.raycastTarget = false;


            // 绑定标记：记录这条消息的URL和RawImage，用于后续替换
            ImageMsgTag tag = item.AddComponent<ImageMsgTag>();
            tag.owner = this;
            tag.picUrl = picUrl;
            tag.rawImage = img;

            layoutDirty = true;

            // A small LRU keeps nearby previews warm while history stays bounded.
            bool loading = false;
            tag.loadPreview = () =>
            {
                if (loading || tag == null || tag.isDestroyed || tag.loadedTex != null) return;
                loading = true;
                tipText.text = "加载中..";
                StartCoroutine(LoadMedia(picUrl, ChatThumbnailSize, (loadedTex, animation) =>
                {
                    loading = false;
                    if (tag == null || tag.isDestroyed || tag.rawImage == null)
                    {
                        if (animation != null) animation.Dispose();
                        else if (loadedTex != null)
                        {
                            Destroy(loadedTex);
                        }
                        return;
                    }
                    if (loadedTex != null)
                    {
                        // 缩略图已经限制了最大尺寸，这里只负责适配聊天窗口。
                        int originW = loadedTex.width;
                        int originH = loadedTex.height;
                        float finalH = ChatImageHeight;
                        float finalW = ChatImageHeight * originW / Mathf.Max(1f, originH);
                        tag.animation = animation;
                        tag.loadedTex = loadedTex;
                        tag.rawImage.texture = loadedTex;
                        tag.rawImage.rectTransform.sizeDelta = new Vector2(finalW, finalH);
                        LayoutElement le = tag.rawImage.GetComponent<LayoutElement>();
                        le.minWidth = finalW;
                        le.preferredWidth = finalW;
                        le.preferredHeight = finalH;
                        RememberPreview(tag);
                        tipText.text = "";
                        layoutDirty = true;
                    }
                    else
                    {
                        tag.rawImage.texture = GetFailTex();
                        tipText.text = "加载失败";
                    }
                }));
            };
            img.onCullStateChanged.AddListener(culled =>
            {
                if (tag == null || tag.isDestroyed) return;
                if (!culled) RequestPreview(tag);
            });
            RequestPreview(tag);
        }

        internal ImageMsgTag HoveredImage()
        {
            if (content == null || viewport == null || !NetChat.visible) return null;
            Canvas canvas = content.GetComponentInParent<Canvas>();
            Camera camera = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
            Vector2 pointer = Input.mousePosition;
            if (!RectTransformUtility.RectangleContainsScreenPoint(viewport.GetComponent<RectTransform>(), pointer, camera)) return null;
            foreach (Transform item in content.transform)
            {
                ImageMsgTag tag = item.GetComponent<ImageMsgTag>();
                if (tag != null && tag.loadedTex != null && tag.rawImage != null && tag.rawImage.isActiveAndEnabled
                    && RectTransformUtility.RectangleContainsScreenPoint(tag.rawImage.rectTransform, pointer, camera)) return tag;
            }
            return null;
        }


        internal bool ContainsPointer(Vector2 pointer)
        {
            if (viewport == null || !NetChat.visible || !NetChat.typing) return false;
            Canvas canvas = viewport.GetComponentInParent<Canvas>();
            Camera camera = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
            return RectTransformUtility.RectangleContainsScreenPoint(viewport.GetComponent<RectTransform>(), pointer, camera);
        }

        private void BeforeMessage()
        {
            ObserveSession();
            if (!followLatest) unread++;
            layoutDirty = true;
        }

        private void FlushLayout()
        {
            if (!layoutDirty || content == null || viewport == null) return;
            RectTransform rt = content.GetComponent<RectTransform>();
            float position = rt.anchoredPosition.y;
            float removed = 0;
            while (content.transform.childCount > MaxMessages)
            {
                RectTransform first = (RectTransform)content.transform.GetChild(0);
                removed += first.rect.height;
                first.gameObject.SetActive(false); first.SetParent(null, false); Destroy(first.gameObject);
            }
            LayoutRebuilder.ForceRebuildLayoutImmediate(rt);
            float max = Mathf.Max(0, rt.rect.height - viewport.GetComponent<RectTransform>().rect.height);
            scroll.StopMovement();
            rt.anchoredPosition = new Vector2(0, followLatest ? max : Mathf.Clamp(position - removed, 0, max));
            layoutDirty = false;
            UpdateGuide();
        }

        private void UpdateGuide()
        {
            if (latest == null) return;
            int count = NetChat.typing && !followLatest ? unread : -1;
            latest.SetActive(count >= 0);
            if (count == displayedUnread) return;
            displayedUnread = count;
            if (count < 0) return;
            latestLabel.text = unread > 0 ? unread + " 条新消息 · 回到底部" : "回到最新消息";
        }

        internal void GoToLatest()
        {
            followLatest = true; unread = 0; layoutDirty = true; FlushLayout();
        }

        internal bool HandleScrollKey(KeyCode key, bool control)
        {
            if (key != KeyCode.PageUp && key != KeyCode.PageDown && !(control && (key == KeyCode.Home || key == KeyCode.End))) return false;
            FlushLayout();
            RectTransform rt = content.GetComponent<RectTransform>();
            float height = viewport.GetComponent<RectTransform>().rect.height;
            float max = Mathf.Max(0, rt.rect.height - height);
            float y = control ? (key == KeyCode.End ? max : 0) : Mathf.Clamp(rt.anchoredPosition.y + (key == KeyCode.PageUp ? -.8f : .8f) * height, 0, max);
            rt.anchoredPosition = new Vector2(0, y);
            followLatest = max - y <= 3;
            if (followLatest) unread = 0;
            UpdateGuide(); return true;
        }


        private void 删除旧的()
        {
            // 全局查找名为 CustomChatRoot 的物体
            GameObject target = GameObject.Find("CustomChatRoot");
            if (target != null)
            {

                foreach (Transform child in target.transform)
                {
                    Destroy(child.gameObject);
                }

                Destroy(target);
                Debug.Log("[Chat] 通过名称找到聊天UI并销毁");
            }

            // 清空脚本缓存引用，避免空报错
            chatRoot = null;
            viewport = null;
            content = null;
        

        }

    }
}
