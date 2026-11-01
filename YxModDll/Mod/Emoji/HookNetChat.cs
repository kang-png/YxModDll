using Multiplayer;
using System;
using System.Collections;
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
        public static HookNetChat instance;
        private static FieldInfo muteField = typeof(NetHost).GetField("mute", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        private static FieldInfo dismissInField = typeof(NetChat).GetField("dismissIn", 
                                                                           BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        public static MethodInfo showMethod = typeof(NetChat).GetMethod("Show",
                                                                         BindingFlags.Instance | BindingFlags.NonPublic,
                                                                         Type.DefaultBinder,
                                                                         new Type[] { typeof(bool), typeof(bool) },  
                                                                         null);


        private void Start()
        {
            instance = this;
            oldParent = NetChat.instance.text.transform.parent;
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
            删除旧的();//测试的时候用
            InitUI();
            EmojiChatInput.Attach(NetChat.instance.input);

        }
        private void OnApplicationQuit() { EmojiAtlas.Release(); EmojiFont.Release(); }
        void Update()
        {
            if(NetGame.isLocal && content !=null)
            {
                foreach (Transform child in content.transform)
                {
                    Destroy(child.gameObject);
                }

            }
        }

        private void InitUI()
        {

            Debug.Log("开始创建新UI");

            //根节点
            chatRoot = new GameObject("CustomChatRoot");
            chatRoot.transform.SetParent(oldParent, false);
            RectTransform rootRt = chatRoot.AddComponent<RectTransform>();
            rootRt.anchorMin = Vector2.zero;
            rootRt.anchorMax = Vector2.one;
            rootRt.offsetMin = Vector2.zero;
            rootRt.offsetMax = Vector2.zero;

            // 2. 视口容器（核心：裁剪超出内容，限制显示区域）
            viewport = new GameObject("ChatViewport");
            viewport.transform.SetParent(chatRoot.transform, false);
            RectTransform vpRt = viewport.AddComponent<RectTransform>();
            vpRt.anchorMin = Vector2.zero;
            vpRt.anchorMax = Vector2.one;
            vpRt.offsetMin = Vector2.zero;
            vpRt.offsetMax = Vector2.zero;
            // 矩形裁剪：超出视口的内容直接隐藏，彻底解决溢出
            viewport.AddComponent<RectMask2D>();


            // 内容容器（直接挂在根节点，无需滚动组件、视口、遮罩）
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
            layout.spacing = 2f;
            layout.padding = new RectOffset(6, 6, 6, 6);

            ContentSizeFitter fitter = content.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            Debug.Log("[Chat] 自定义聊天UI初始化完成");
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
                showMethod.Invoke(NetChat.instance, new object[] { true, NetChat.typing });
            }
            dismissInField.SetValue(NetChat.instance, 3f);

            // 图片协议：[pic]URL[/pic]，兼容正文独立传输和富文本内容拼接到 nick 的现有协议。
            if (TryResolveImageMessage(nick, msg, out string imageNick, out string picUrl))
            {
                EmojiConfig.instance.RecordEmoji(picUrl, "收到的表情");
                imageNick = $"<color=#{HexConverter.ColorToHex(NetChat.instance.colors[clientId % NetChat.instance.colors.Length])}>{imageNick}</color>";
                AddImageMessage(imageNick, picUrl);
                return;
            }

            // 普通文字
            nick = $"<color=#{HexConverter.ColorToHex(NetChat.instance.colors[clientId % NetChat.instance.colors.Length])}>{nick}</color>";
            NetChat.Print(nick + " " + msg);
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
                showMethod.Invoke(NetChat.instance, new object[] { true, NetChat.typing });
            }
            dismissInField.SetValue(NetChat.instance, 3f);
            str = str.Replace("<#", "<color=#");

            instance.AddTextMessage("", str);
            instance.ScrollToBottom();
            ChatRecordManager.RecordPrintedLine(str);
        }

        public void AddTextMessage(string sender, string msg)
        {
            if (content == null) return;

            GameObject item = new GameObject("YxTextMsg");
            item.transform.SetParent(content.transform, false);

            LayoutElement le = item.AddComponent<LayoutElement>();
            le.minHeight = 16;
            le.preferredHeight = -1;

            Text txt = item.AddComponent<EmojiText>();
            txt.font = Resources.GetBuiltinResource<Font>("Arial.ttf");
            txt.fontSize = 16;
            txt.color = Color.white;
            txt.alignment = TextAnchor.UpperLeft;
            txt.horizontalOverflow = HorizontalWrapMode.Wrap;
            txt.verticalOverflow = VerticalWrapMode.Overflow;
            txt.supportRichText = true;
            txt.text = string.IsNullOrEmpty(sender) ? msg : $"{sender} {msg}";

            ContentSizeFitter fitter = item.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;

            LayoutRebuilder.ForceRebuildLayoutImmediate(item.GetComponent<RectTransform>());

        }

        private void AddImageMessage(string sender, string picUrl)
        {
            if (content == null || string.IsNullOrEmpty(picUrl))
                return;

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
            Text nameText = nameObj.AddComponent<EmojiText>();
            nameText.font = Resources.GetBuiltinResource<Font>("Arial.ttf");
            nameText.fontSize = 16;
            nameText.color = Color.white;
            nameText.text = sender;
            nameText.horizontalOverflow = HorizontalWrapMode.Overflow;
            nameText.verticalOverflow = VerticalWrapMode.Overflow;
            LayoutElement nameLE = nameObj.AddComponent<LayoutElement>();
            nameLE.minHeight = 22f;
            nameLE.preferredHeight = Mathf.Max(32f, Mathf.Ceil(nameText.preferredHeight));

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
            tag.picUrl = picUrl;
            tag.rawImage = img;

            LayoutRebuilder.ForceRebuildLayoutImmediate(item.GetComponent<RectTransform>());

            ScrollToBottom();

            // 2. 异步后台下载缩略图，完成后替换贴图。发送端仍然使用原始 URL。
            StartCoroutine(LoadMedia(picUrl, ChatThumbnailSize, (loadedTex, animation) =>
            {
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
                    LayoutRebuilder.ForceRebuildLayoutImmediate(tag.transform.parent.GetComponent<RectTransform>());
                    tipText.text = "";
                    ScrollToBottom();
                }
                else
                {
                    tag.rawImage.texture = GetFailTex();
                    tipText.text = "加载失败";
                }
            }));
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


        private void ScrollToBottom()
        {
            if (content == null || viewport == null) return;
            RectTransform contentRt = content.GetComponent<RectTransform>();
            RectTransform viewRt = viewport.GetComponent<RectTransform>();
            LayoutRebuilder.ForceRebuildLayoutImmediate(contentRt);
            StartCoroutine(DoScrollBottom(contentRt, viewRt));
        }

        private IEnumerator DoScrollBottom(RectTransform contentRt, RectTransform viewRt)
        {
            yield return null; // 等待当前帧布局计算完成

            LayoutRebuilder.ForceRebuildLayoutImmediate(contentRt);
            float contentH = contentRt.sizeDelta.y;
            float viewH = viewRt.rect.height;
            Vector2 pos = contentRt.anchoredPosition;
            if (contentH > viewH)
            {
                // 轴心在顶部，向上偏移 contentH-viewH，让底部对齐视口底部
                pos.y = contentH - viewH;
            }
            else
            {
                pos.y = 0;
            }
            contentRt.anchoredPosition = pos;
            // 滚动完成后再清理超出顶部的旧消息
            ClearOutOfViewportMessages();


            // 清理后布局又会变化，再修正一次位置
            yield return null;
            LayoutRebuilder.ForceRebuildLayoutImmediate(contentRt);
            contentH = contentRt.sizeDelta.y;
            if (contentH > viewH)
                contentRt.anchoredPosition = new Vector2(0, contentH - viewH);
        }

        /// <summary>
        /// 销毁完全超出视口上方的旧聊天消息
        /// </summary>
        private void ClearOutOfViewportMessages()
        {
            if (content == null || viewport == null) return;

            RectTransform viewRt = viewport.GetComponent<RectTransform>();
            Rect viewRect = viewRt.rect;
            float viewTop = viewRect.yMax;

            int childCount = content.transform.childCount;
            // 正序遍历所有旧消息
            for (int i = 0; i < childCount; i++)
            {
                Transform childTrans = content.transform.GetChild(i);
                RectTransform childRt = childTrans.GetComponent<RectTransform>();
                if (childRt == null) continue;

                Vector3 bl = viewRt.InverseTransformPoint(childRt.TransformPoint(childRt.rect.min));
                Vector3 tl = viewRt.InverseTransformPoint(childRt.TransformPoint(new Vector2(childRt.rect.min.x, childRt.rect.max.y)));
                float childMaxY = Mathf.Max(bl.y, tl.y);

                // 只要超出缓冲阈值就直接删除，不限制保留条数
                if (childMaxY > viewTop + 150)
                {
                    //Debug.Log("[Chat] 删除超出视口旧消息：" + childTrans.name);
                    MonoBehaviour mono = childTrans.GetComponent<MonoBehaviour>();
                    if (mono != null)
                    {
                        mono.StopAllCoroutines();
                    }
                    Destroy(childTrans.gameObject);
                }
            }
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
