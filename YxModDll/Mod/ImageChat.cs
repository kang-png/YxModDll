using Multiplayer;
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Reflection;
using System.Runtime.Remoting.Contexts;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;

namespace YxModDll.Mod
{
    public class ImageChat : MonoBehaviour
    {
        private static string picPath = Path.Combine(Path.GetDirectoryName(Application.dataPath), "YxMod","Pic");
        public static ImageChat instance;
        private GameObject content;
        private ScrollRect scrollRect;
        private static FieldInfo muteField = typeof(NetHost).GetField("mute", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        private static FieldInfo dismissInField = typeof(NetChat).GetField("dismissIn", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        private static MethodInfo showMethod = typeof(NetChat).GetMethod(
            "Show",
            BindingFlags.Instance | BindingFlags.NonPublic,  // 私有 + 实例
            Type.DefaultBinder,
            new Type[] { typeof(bool), typeof(bool) },  // 两个 bool 参数
            null
        );
        private void Start()
        {
            Debug.Log("[Chat] YxChat 脚本加载成功");
            instance = this;


            //Patcher2.MethodPatch(typeof(NetChat), "Send", new Type[] { typeof(string) }, typeof(YxChat), "Send", new Type[] { typeof(string) });
            Patches.Patcher2.MethodPatch(typeof(NetChat), "Print", new Type[] { typeof(string) }, typeof(ImageChat), "Print", new Type[] { typeof(string) });
            Patches.Patcher2.MethodPatch(typeof(NetChat),"OnReceive", new Type[] { typeof(uint), typeof(string), typeof(string) }, 
                                typeof(ImageChat), "OnReceive", new Type[] { typeof(uint), typeof(string), typeof(string) });
            InitUI();
            // 隐藏原版 Text（但保留组件，用于记录消息）
            //NetChat.instance.text.gameObject.SetActive(false);


            



        }

        private void InitUI()
        {
            Transform textTf = NetChat.instance.text.transform;
            Transform oldParent = textTf.parent;

            // 查找现有 ScrollRect，如果存在则彻底销毁（避免复用）
            ScrollRect existingScrollRect = oldParent.GetComponentInChildren<ScrollRect>(true);
            if (existingScrollRect != null)
            {
                Debug.Log("[Chat] 发现已有 ScrollRect，彻底销毁并重建");
                Destroy(existingScrollRect.gameObject);
                // 注意：销毁后，原有的 scrollRect 引用失效，变量设为 null
                //scrollRect = null;
                //content = null;
            }

            // 2. 找不到就新建
            Debug.Log("[Chat] 未找到现有聊天UI，开始创建新UI");

            GameObject chatRoot = new GameObject("CustomChatRoot");
            chatRoot.transform.SetParent(oldParent, false);

            RectTransform rootRt = chatRoot.AddComponent<RectTransform>();
            rootRt.anchorMin = new Vector2(0, 0);
            rootRt.anchorMax = new Vector2(1, 1);
            rootRt.offsetMin = Vector2.zero;
            rootRt.offsetMax = Vector2.zero;

            // ScrollRect
            scrollRect = chatRoot.AddComponent<ScrollRect>();
            scrollRect.horizontal = false;
            scrollRect.vertical = true;
            scrollRect.scrollSensitivity = 15f; // 数值越大滚动越快，可根据需求调整
            //scrollRect.inertia = false; //惯性
            scrollRect.movementType = ScrollRect.MovementType.Clamped;

            // Viewport
            GameObject viewport = new GameObject("Viewport");
            viewport.transform.SetParent(chatRoot.transform, false);

            RectTransform vpRt = viewport.AddComponent<RectTransform>();
            vpRt.anchorMin = new Vector2(0, 0);
            vpRt.anchorMax = new Vector2(1, 1);
            vpRt.offsetMin = Vector2.zero;
            vpRt.offsetMax = new Vector2(-20, 0);   // 右侧留出20像素给滚动条



            // ====== 关键：添加裁剪组件 ======
            RectMask2D mask = viewport.AddComponent<RectMask2D>();
            // 可选：给 Viewport 加一个半透明背景，便于调试
            Image bg = viewport.AddComponent<Image>();
            bg.color = new Color(0, 0, 0, 0.2f); // 浅灰半透明，表示聊天区域边界
                                                 // ===============================


            // 创建滚动条容器（放在 viewport 外面，chatRoot 下）
            GameObject scrollbarObj = new GameObject("Scrollbar");
            scrollbarObj.transform.SetParent(chatRoot.transform, false);

            // 设置滚动条的位置和大小：锚定在右侧，宽度20，高度填满父级
            RectTransform sbRt = scrollbarObj.AddComponent<RectTransform>();
            sbRt.anchorMin = new Vector2(1, 0);    // 右边缘对齐父级右侧
            sbRt.anchorMax = new Vector2(1, 1);    // 上下拉伸
            sbRt.pivot = new Vector2(1, 0.5f);     // 以右侧为轴心
            sbRt.sizeDelta = new Vector2(20, 0);   // 宽度20，高度自动

            // 添加背景图像（可选，便于看到轨道）
            Image bgImg = scrollbarObj.AddComponent<Image>();
            bgImg.color = new Color(0.2f, 0.2f, 0.2f, 0.5f);

            // 添加 Scrollbar 组件
            Scrollbar sb = scrollbarObj.AddComponent<Scrollbar>();
            sb.direction = Scrollbar.Direction.BottomToTop;

            // 创建 Handle（滑块）
            GameObject handle = new GameObject("Handle");
            handle.transform.SetParent(scrollbarObj.transform, false);
            RectTransform handleRt = handle.AddComponent<RectTransform>();
            handleRt.anchorMin = Vector2.zero;
            handleRt.anchorMax = Vector2.one;
            handleRt.offsetMin = Vector2.zero;
            handleRt.offsetMax = Vector2.zero;

            Image handleImg = handle.AddComponent<Image>();
            handleImg.color = new Color(0.8f, 0.8f, 0.8f, 1f);

            // 关联
            sb.handleRect = handleRt;
            sb.targetGraphic = handleImg;

            // 挂到 ScrollRect
            scrollRect.verticalScrollbar = sb;
            scrollRect.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.Permanent;




            //Image vpImg = viewport.AddComponent<Image>();
            //vpImg.color = new Color(0, 0, 0, 0.1f);

            //Mask mask = viewport.AddComponent<Mask>();
            //mask.showMaskGraphic = false;

            // Content
            content = new GameObject("Content");
            content.transform.SetParent(viewport.transform, false);

            RectTransform contentRt = content.AddComponent<RectTransform>();
            contentRt.anchorMin = new Vector2(0, 1);
            contentRt.anchorMax = new Vector2(1, 1);
            contentRt.pivot = new Vector2(0.5f, 1f);
            contentRt.anchoredPosition = Vector2.zero;
            contentRt.sizeDelta = Vector2.zero;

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
            fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;

            scrollRect.viewport = vpRt;
            scrollRect.content = contentRt;

            if (NetChat.instance.text != null)
            {
                NetChat.instance.text.gameObject.SetActive(false);
            }

            Debug.Log("[Chat] 自定义聊天UI初始化完成");
        }

        //public static void Send( string msg)
        //{
        //    if (NetGame.isNetStarted)
        //    {
        //        NetGame.instance.SendChatMessage(msg);

        //    }
        //}
        public static void OnReceive(uint clientId, string nick, string msg)
        {
            //NetHost netHost = NetGame.instance.FindReadyHost(clientId);
            //if (netHost != null && !netHost.mute)
            //{
            //    msg = msg.Replace('<', '〈');
            //    msg = msg.Replace('>', '〉');
            //    Print($"<#{HexConverter.ColorToHex(instance.colors[clientId % instance.colors.Length])}>{nick}</color> {msg}");
            //}
            Debug.Log(nick + " " + msg);
            try
            {
                NetHost netHost = NetGame.instance.FindReadyHost(clientId);
                if (netHost != null && !(bool)muteField.GetValue(netHost))
                {
                    instance. YxPrint(clientId, nick, msg);
                }
            }
            catch (Exception e)
            {
                Debug.LogError("[Chat] OnReceive 处理消息时发生错误: " + e.Message);
            }
        }
        public  void YxPrint(uint clientId, string nick, string msg)
        {
            if (!NetChat.visible)
            {
                showMethod.Invoke(NetChat.instance, new object[] { true, NetChat.typing });
            }
            dismissInField.SetValue(NetChat.instance, 3f);

            nick = $"<color=#{HexConverter.ColorToHex(NetChat.instance.colors[clientId % NetChat.instance.colors.Length])}>{nick}</color>";

            //oldPrint(nick + " " + msg);

            // 图片协议： [PIC]picurl[/PIC]
            //string lowerMsg = msg.ToLower();
            if ((msg.StartsWith("[pic]") && msg.EndsWith("[/pic]")) || 
                (msg.StartsWith("[PIC]") && msg.EndsWith("[/PIC]")))
            {
                string picUrl = msg.Substring(5, msg.Length - 11);
                string ext = Path.GetExtension(picUrl).ToLower();

                ImageManager.instance.AddHistoryUrl(picUrl);

                // 判断是GIF，走动图加载逻辑
                if (ext == ".gif")
                {
                    instance.StartCoroutine(instance.LoadGifImage(picUrl, (gifData) =>
                    {
                        if (gifData == null)
                        {
                            Debug.LogError($"GIF加载失败: {picUrl}");
                            return;
                        }
                        // 从协程获取完整GifImageData对象（需要微调LoadGifImage返回逻辑，下面补充）
                        // 优化：改造LoadGifImage回调传递GifImageData

                        instance.AddGifMessage(nick, gifData);

                    }));
                    return;
                }
                else
                {
                    // 启动协程加载图片，回调拿到贴图后添加聊天消息
                    instance.StartCoroutine(instance.LoadPic(picUrl, (tex) =>
                {
                    if (tex != null)
                    {
                        instance.AddImageMessage(nick, tex);
                    }
                    else
                    {
                        Debug.LogError($"[Chat] 图片加载失败: {picUrl}");
                    }
                }));
                }
                return;
            }

            // 普通文字
            //instance.AddTextMessage(nick, msg);
            Print(nick + " " + msg);
        }



        /// <summary>
        /// 加载网络/本地GIF，缓存到本地，解析成完整GifImageData
        /// </summary>
        /// <param name="url">GIF网络地址</param>
        /// <param name="gifCallback">加载完成返回完整GIF数据，失败为null</param>
        private IEnumerator LoadGifImage(string url, LoadGifCallback gifCallback)
        {
            GifImageData gifResult = null;
            string safeFileName = GetSafePicFileName(url);
            string savePath = Path.Combine(picPath, safeFileName);
            byte[] gifBytes = null;

            // 1. 读取本地缓存
            if (File.Exists(savePath))
            {
                Debug.Log($"[GIF] 读取本地缓存：{savePath}");
                gifBytes = File.ReadAllBytes(savePath);
            }
            else
            {
                // 2. 本地无缓存，下载GIF文件
                Debug.Log($"[GIF] 本地无缓存，开始下载 {url}");
                yield return DownloadFile(url, savePath);

                // 下载失败直接返回null
                if (!File.Exists(savePath))
                {
                    Debug.LogError($"[GIF] 文件下载失败：{url}");
                    gifCallback?.Invoke(null);
                    yield break;
                }
                gifBytes = File.ReadAllBytes(savePath);
            }

            // 3. 使用MiniGifDecoder解析GIF字节流
            try
            {
                MiniGifDecoder decoder = new MiniGifDecoder();
                decoder.Decode(gifBytes);

                // 封装GIF播放数据
                gifResult = new GifImageData(decoder.frames, decoder.delays);
                // 加入全局播放列表，Update统一驱动动画
                allChatGifs.Add(gifResult);
                Debug.Log($"[GIF] 解析完成，总帧数：{decoder.frames.Count}");
            }
            catch (Exception e)
            {
                Debug.LogError($"[GIF] 解析出错 {url}：{e.Message}");
            }

            // 把完整GIF对象回调出去
            gifCallback?.Invoke(gifResult);
        }

        void OnDestroy()
        {
            // 释放全部GIF贴图
            foreach (var gif in allChatGifs)
            {
                gif?.DestroyAllFrames();
            }
            allChatGifs.Clear();
        }


        // 委托：下载/加载完成后回调返回贴图，null代表失败
        public delegate void LoadPicCallback(Texture2D tex);
        // 新增GIF专用回调，返回完整Gif动图数据
        public delegate void LoadGifCallback(GifImageData gifData);
        /// <summary>
        /// 将URL转成合法本地文件名（方案1：MD5哈希，推荐，无非法字符、长度统一）
        /// </summary>
        public string GetSafePicFileName(string url)
        {
            using (MD5 md5 = MD5.Create())
            {
                byte[] hashBytes = md5.ComputeHash(Encoding.UTF8.GetBytes(url));
                StringBuilder sb = new StringBuilder();
                foreach (byte b in hashBytes)
                {
                    sb.Append(b.ToString("x2"));
                }
                // 后缀提取，保留原图格式
                string ext = Path.GetExtension(url);
                if (string.IsNullOrEmpty(ext) || ext.Length > 5) ext = ".png";
                return sb.ToString() + ext;
            }
        }
        /// <summary>
        /// 加载图片（优先本地缓存，不存在则下载保存到本地再加载）
        /// </summary>
        /// <param name="url">网络图片地址</param>
        /// <param name="callback">加载完成回调</param>
        private IEnumerator LoadPic(string url, LoadPicCallback callback)
        {
            Texture2D texResult = null;
            ////string fileName = Path.GetFileName(url);
            //string savePath = Path.Combine(picPath, url);
            // 关键：用MD5生成安全文件名，不再直接拼接完整URL
            string safeFileName = GetSafePicFileName(url);
            string savePath = Path.Combine(picPath, safeFileName);
            // 1. 判断本地缓存是否存在
            if (File.Exists(savePath))
            {
                Debug.Log($"📂 读取本地缓存图片: {savePath}");
                byte[] imageData = File.ReadAllBytes(savePath);
                texResult = new Texture2D(1, 1, TextureFormat.RGBA32, false);
                if (texResult.LoadImage(imageData))
                {
                    callback?.Invoke(texResult);
                    yield break;
                }
                // 本地文件损坏，销毁贴图
                Destroy(texResult);
                texResult = null;
                Debug.LogWarning($"⚠ 本地图片损坏，重新下载: {savePath}");
            }

            // 2. 本地无文件/文件损坏，开始下载
            Debug.Log($"📥 图片 {savePath} 不存在，开始下载...");
            yield return DownloadFile(url, savePath);

            // 3. 下载完成校验文件
            if (File.Exists(savePath))
            {
                Debug.Log($"✅ {savePath} 下载完成");
                byte[] imageData = File.ReadAllBytes(savePath);
                texResult = new Texture2D(1, 1, TextureFormat.RGBA32, false);
                if (texResult.LoadImage(imageData))
                {
                    callback?.Invoke(texResult);
                    yield break;
                }
                Destroy(texResult);
                texResult = null;
            }

            // 4. 下载失败/图片解析失败
            Debug.LogWarning($"⚠ 图片下载或解析失败: {url}");
            callback?.Invoke(null);
        }



        public static IEnumerator DownloadFile(string url, string savePath)
        {

            using (UnityWebRequest webRequest = UnityWebRequest.Get(url))
            {
                yield return webRequest.SendWebRequest();

                bool isError = false;
#if UNITY_2020_1_OR_NEWER
                isError = webRequest.result != UnityWebRequest.Result.Success;
#else
                isError = webRequest.isNetworkError || webRequest.isHttpError;
#endif

                if (isError)
                {
                    Debug.LogError($"❌ 下载失败：{webRequest.error}（URL：{url}）");
                    yield break;
                }

                try
                {
                    string dir = Path.GetDirectoryName(savePath);
                    if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                    {
                        Directory.CreateDirectory(dir);
                    }

                    File.WriteAllBytes(savePath, webRequest.downloadHandler.data);
                    Debug.Log($"📥 文件下载成功（大小：{webRequest.downloadHandler.data.Length}字节）");
                }
                catch (Exception ex)
                {
                    Debug.LogError($"❌ 保存文件失败：{ex.Message}（路径：{savePath}）");
                }
            }
        }
        public static void Print(string str)
        {
            // 接受系统
            if (!NetChat.visible)
            {
                showMethod.Invoke(NetChat.instance, new object[] { true, NetChat.typing });
            }
            dismissInField.SetValue(NetChat.instance, 3f);
            str = str.Replace("<#", "<color=#");
            //instance.dismissIn = 3f;

            // 直接作为系统消息显示，sender 为空
            instance.AddTextMessage("", str);
            instance.ScrollToBottom();
        }

        // 内部方法：只负责创建消息对象并添加到 content（不碰原版 Text）
        public  void AddTextMessage(string sender, string msg)
        {
            if (content == null) return;

            GameObject item = new GameObject("TextMsg");
            item.transform.SetParent(content.transform, false);

            LayoutElement le = item.AddComponent<LayoutElement>();
            le.minHeight = 16;
            le.preferredHeight = -1;

            Text txt = item.AddComponent<Text>();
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
        private void AddImageMessage(string sender, Texture2D tex)
        {
            if (content == null || tex == null) return;

            GameObject item = new GameObject("ImageMsg");
            item.transform.SetParent(content.transform, false);

            VerticalLayoutGroup group = item.AddComponent<VerticalLayoutGroup>();
            group.childAlignment = TextAnchor.UpperLeft;
            group.childControlHeight = true;
            group.childControlWidth = true;
            group.childForceExpandHeight = false;
            group.childForceExpandWidth = false;
            group.spacing = 2f;

            //LayoutElement le = item.AddComponent<LayoutElement>();
            //le.preferredHeight = 220;
            //le.preferredWidth = 220;

            // 上方昵称
            GameObject nameObj = new GameObject("Sender");
            nameObj.transform.SetParent(item.transform, false);

            Text nameText = nameObj.AddComponent<Text>();
            nameText.font = Resources.GetBuiltinResource<Font>("Arial.ttf");
            nameText.fontSize = 16;
            nameText.color = Color.white;
            nameText.text = sender;

            LayoutElement nameLE = nameObj.AddComponent<LayoutElement>();
            nameLE.preferredHeight = 22;

            // 图片
            GameObject picObj = new GameObject("Pic");
            picObj.transform.SetParent(item.transform, false);

            RawImage img = picObj.AddComponent<RawImage>();
            img.texture = tex;

            RectTransform rt = img.rectTransform;

            //===== 核心：原图尺寸等比缩放，最大边长240 =====
            int originW = tex.width;
            int originH = tex.height;
            float maxSize = 120f;
            float finalW, finalH;

            if (originW <= maxSize && originH <= maxSize)
            {
                // 原图两边都小于240，直接用原图尺寸
                finalW = originW;
                finalH = originH;
            }
            else
            {
                // 等比例缩小到最长边=240
                float scale = Mathf.Min(maxSize / originW, maxSize / originH);
                finalW = originW * scale;
                finalH = originH * scale;
            }

            rt.sizeDelta = new Vector2(finalW, finalH);

            LayoutElement picLE = picObj.AddComponent<LayoutElement>();
            picLE.preferredWidth = finalW;
            picLE.preferredHeight = finalH;

            // 强制刷新当前item的布局
            LayoutRebuilder.ForceRebuildLayoutImmediate(item.GetComponent<RectTransform>());
        }

        private void AddGifMessage(string sender, GifImageData gifData)
        {
            if (content == null || gifData == null) return;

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
            Text nameText = nameObj.AddComponent<Text>();
            nameText.font = Resources.GetBuiltinResource<Font>("Arial.ttf");
            nameText.fontSize = 16;
            nameText.color = Color.white;
            nameText.text = sender;
            LayoutElement nameLE = nameObj.AddComponent<LayoutElement>();
            nameLE.preferredHeight = 22;

            // GIF图片对象
            GameObject picObj = new GameObject("Pic");
            picObj.transform.SetParent(item.transform, false);
            RawImage img = picObj.AddComponent<RawImage>();
            // 挂载GIF持有组件
            GifHolder holder = picObj.AddComponent<GifHolder>();
            holder.gifData = gifData;
            img.texture = gifData.GetCurrentTex();

            RectTransform rt = img.rectTransform;
            int originW = gifData.frames[0].width;
            int originH = gifData.frames[0].height;
            float maxSize = 200f;
            float finalW, finalH;
            if (originW <= maxSize && originH <= maxSize)
            {
                finalW = originW;
                finalH = originH;
            }
            else
            {
                float scale = Mathf.Min(maxSize / originW, maxSize / originH);
                finalW = originW * scale;
                finalH = originH * scale;
            }
            rt.sizeDelta = new Vector2(finalW, finalH);
            LayoutElement picLE = picObj.AddComponent<LayoutElement>();
            picLE.preferredWidth = finalW;
            picLE.preferredHeight = finalH;

            LayoutRebuilder.ForceRebuildLayoutImmediate(item.GetComponent<RectTransform>());
            ScrollToBottom();
        }
        private  void ScrollToBottom()
        {
            if (scrollRect == null || content == null) return;

            // 方案1：强制刷新所有布局（同步）
            LayoutRebuilder.ForceRebuildLayoutImmediate(content.GetComponent<RectTransform>());
            Canvas.ForceUpdateCanvases();
          

            // 立即滚动到底部
            scrollRect.verticalNormalizedPosition = 0f;

            // 方案2：延迟1帧执行（兜底，应对异步布局）
            StartCoroutine(DelayedScrollToBottom());
        }
        private  IEnumerator DelayedScrollToBottom()
        {
            yield return null; // 等待下一帧
            if (scrollRect != null)
            {
                scrollRect.verticalNormalizedPosition = 0f;
            }
        }
        private bool One;

        void Update()
        {
            if (NetGame.isLocal)
            {
                if(!One)
                {
                    ClearAllChatHistory();
                    One = true;
                }
                
            }
            else
            {
                One = false;
                if (NetChat.visible)
                {
                    // 驱动所有聊天内GIF更新帧
                    for (int i = allChatGifs.Count - 1; i >= 0; i--)
                    {
                        var gif = allChatGifs[i];
                        if (gif == null)
                        {
                            allChatGifs.RemoveAt(i);
                            continue;
                        }
                        gif.UpdateAnimation(Time.deltaTime);
                    }

                    // 实时刷新所有GIF图片组件显示当前帧
                    RefreshAllGifRawImages();
                }
            }

        }


        /// <summary>
        /// 一键清空所有聊天记录，销毁全部图片/GIF贴图与UI资源
        /// </summary>
        public void ClearAllChatHistory()
        {
            if (content == null)
            {
                Debug.LogWarning("[Chat] 聊天Content不存在，无需清理");
                return;
            }

            // 1. 销毁所有聊天消息子物体（文字、图片、GIF条目）
            foreach (Transform child in content.transform)
            {
                Destroy(child.gameObject);
            }

            // 2. 销毁所有聊天内GIF全部帧贴图，清空动画驱动列表
            foreach (GifImageData gif in allChatGifs)
            {
                gif?.DestroyAllFrames();
            }
            allChatGifs.Clear();

            // 3. 重置滚动条到顶部
            if (scrollRect != null)
            {
                scrollRect.verticalNormalizedPosition = 1f;
            }

            // 4. 清理全局静态下载标记（避免残留下载阻塞）
            // 联动ImageManager清空下载状态缓存，防止残留失败/下载中标记
            if (ImageChat.instance != null && ImageManager.instance != null)
            {
                ImageManager.instance.ClearAllImageCache();
            }

            // 5. 强制重建布局，清空布局缓存
            LayoutRebuilder.ForceRebuildLayoutImmediate(content.GetComponent<RectTransform>());
            Canvas.ForceUpdateCanvases();

            Debug.Log("[Chat] 已清空全部聊天记录，销毁所有图片/GIF资源");
        }



        // 刷新所有标记为GIF的RawImage贴图
        private void RefreshAllGifRawImages()
        {
            if (content == null) return;
            // 遍历所有图片消息Item
            foreach (Transform itemTf in content.transform)
            {
                if (!itemTf.name.Contains("ImageMsg")) continue;
                Transform picObj = itemTf.Find("Pic");
                if (picObj == null) continue;
                RawImage rawImg = picObj.GetComponent<RawImage>();
                if (rawImg == null) continue;
                // 获取挂载的GifImageData
                GifImageData gif = rawImg.GetComponent<GifHolder>()?.gifData;
                if (gif == null) continue;
                rawImg.texture = gif.GetCurrentTex();
            }
        }



        public class GifHolder : MonoBehaviour
        {
            public GifImageData gifData;
        }


        // 存储所有聊天消息里的GIF动图，Update统一驱动动画
        private List<GifImageData> allChatGifs = new List<GifImageData>();


        /// <summary> GIF动图数据，存储所有帧与播放状态 </summary>
        public class GifImageData
        {
            public List<Texture2D> frames;
            public List<float> delays;
            public int curFrame;
            public float timer;

            public GifImageData(List<Texture2D> f, List<float> d)
            {
                frames = f;
                delays = d;
                curFrame = 0;
                timer = 0;
            }

            /// 每帧更新动画
            public void UpdateAnimation(float deltaTime)
            {
                if (frames == null || frames.Count == 0) return;
                timer += deltaTime;
                float wait = delays[curFrame];
                if (timer >= wait)
                {
                    timer -= wait;
                    curFrame = (curFrame + 1) % frames.Count;
                }
            }

            /// 获取当前帧贴图
            public Texture2D GetCurrentTex()
            {
                if (frames == null || frames.Count == 0) return null;
                return frames[curFrame];
            }

            /// 释放所有贴图资源
            public void DestroyAllFrames()
            {
                if (frames == null) return;
                foreach (var tex in frames)
                {
                    Destroy(tex);
                }
                frames.Clear();
                delays.Clear();
            }
        }


        /// <summary>
        /// GIF 解析协程
        /// </summary>
        public class MiniGifDecoder
        {
            public List<Texture2D> frames = new List<Texture2D>();
            public List<float> delays = new List<float>();
            private byte[] data;
            private int ptr;
            private int width, height;
            private Color32[] globalPalette;
            private Color32[] canvas;
            private Color32[] prevCanvasSnapshot; // 用于Disposal=3恢复前帧
            private int transparentIndex = -1;
            private byte bgR, bgG, bgB; // GIF背景色

            public void Decode(byte[] gifBytes)
            {
                data = gifBytes;
                ptr = 0;
                string header = ReadString(6);
                if (header != "GIF89a" && header != "GIF87a")
                    throw new Exception("非标准GIF文件");

                width = ReadShort();
                height = ReadShort();
                byte flags = ReadByte();
                byte bgColorIdx = ReadByte();
                bgR = bgG = bgB = 0;
                byte aspect = ReadByte();

                if ((flags & 0x80) != 0)
                {
                    int palSize = 2 << (flags & 7);
                    globalPalette = ReadPalette(palSize);
                    if (bgColorIdx < globalPalette.Length)
                    {
                        bgR = globalPalette[bgColorIdx].r;
                        bgG = globalPalette[bgColorIdx].g;
                        bgB = globalPalette[bgColorIdx].b;
                        //bgR = 0;
                        //bgG = 0;
                        //bgB = 0;
                    }
                }
                canvas = new Color32[width * height];
                prevCanvasSnapshot = new Color32[width * height];

                // 循环读取块
                while (ptr < data.Length)
                {
                    byte blockType = ReadByte();
                    if (blockType == 0x2C)
                        ReadImageBlock();
                    else if (blockType == 0x21)
                        ReadExtension();
                    else if (blockType == 0x3B)
                        break;
                }
            }

            // 存储当前帧处置模式
            private int currentDisposal = 1;

            private void ReadExtension()
            {
                byte type = ReadByte();
                if (type == 0xF9)
                {
                    int len = ReadByte();
                    byte flags = ReadByte();
                    currentDisposal = (flags >> 2) & 0x7; // 提取处置方式 0~3
                    ushort delay = ReadShort();
                    transparentIndex = (flags & 0x1) != 0 ? ReadByte() : -1;
                    ptr++;
                    delays.Add(delay / 100f);
                }
                else
                {
                    int len;
                    do
                    {
                        len = ReadByte();
                        ptr += len;
                    } while (len != 0);
                }
            }

            private void ReadImageBlock()
            {
                int x = ReadShort();
                int y = ReadShort();
                int w = ReadShort();
                int h = ReadShort();
                byte flags = ReadByte();

                // ===== 处置模式处理，解决残影 =====
                switch (currentDisposal)
                {
                    //case 2:
                    //    // 2=恢复背景色：清空画布
                    //    Color32 bg = new Color32(bgR, bgG, bgB, 255);
                    //    for (int i = 0; i < canvas.Length; i++) canvas[i] = bg;
                    //    break;
                    case 2:
                        // 恢复为透明背景，不要白色
                        Color32 transparentBg = new Color32(0, 0, 0, 0);
                        for (int i = 0; i < canvas.Length; i++) canvas[i] = transparentBg;
                        break;
                    case 3:
                        // 3=恢复上一帧快照
                        Array.Copy(prevCanvasSnapshot, canvas, canvas.Length);
                        break;
                    case 1:
                    case 0:
                        // 0/1=保留旧帧，绘制新帧叠加，先保存快照供下一帧Disposal=3使用
                        Array.Copy(canvas, prevCanvasSnapshot, canvas.Length);
                        break;
                }

                Color32[] localPal = null;
                if ((flags & 0x80) != 0)
                {
                    int palSize = 2 << (flags & 7);
                    localPal = ReadPalette(palSize);
                }
                Color32[] usePal = localPal ?? globalPalette;

                int lzwMinSize = ReadByte();
                List<byte> pixelData = new List<byte>();
                int blockLen;
                do
                {
                    blockLen = ReadByte();
                    for (int i = 0; i < blockLen; i++)
                        pixelData.Add(ReadByte());
                } while (blockLen > 0);
                byte[] indices = LzwDecode(pixelData.ToArray(), lzwMinSize);

                // ===== Y轴反转修复图片倒置 =====
                for (int py = 0; py < h; py++)
                {
                    int srcY = h - 1 - py; // 垂直翻转Y
                    for (int px = 0; px < w; px++)
                    {
                        int idx = indices[srcY * w + px];
                        int canvasPos = (y + py) * width + (x + px);
                        if (idx == transparentIndex) continue;
                        //canvas[canvasPos] = usePal[idx];
                        if (idx == transparentIndex)
                        {
                            // 透明像素保留为真正透明，不填白色
                            canvas[canvasPos] = new Color32(0, 0, 0, 0);
                        }
                        else
                        {
                            canvas[canvasPos] = usePal[idx];
                        }
                    }
                }

                Texture2D tex = new Texture2D(width, height, TextureFormat.RGBA32, false);
                tex.SetPixels32(canvas);
                tex.Apply();
                tex.filterMode = FilterMode.Bilinear;



                // 新增：缩略图统一缩放到最大120px，减少内存
                int maxThumb = 120;
                if (tex.width > maxThumb || tex.height > maxThumb)
                {
                    float scale = Mathf.Min((float)maxThumb / tex.width, (float)maxThumb / tex.height);
                    int newW = Mathf.RoundToInt(tex.width * scale);
                    int newH = Mathf.RoundToInt(tex.height * scale);
                    Texture2D thumbTex = ResizeTexture(tex, newW, newH);
                    Destroy(tex);
                    tex = thumbTex;
                }



                frames.Add(tex);

            }


            private Texture2D ResizeTexture(Texture2D source, int targetW, int targetH)
            {
                RenderTexture rt = RenderTexture.GetTemporary(targetW, targetH);
                Graphics.Blit(source, rt);
                RenderTexture.active = rt;
                Texture2D result = new Texture2D(targetW, targetH, TextureFormat.RGBA32, false);
                result.ReadPixels(new Rect(0, 0, targetW, targetH), 0, 0);
                result.Apply();
                RenderTexture.ReleaseTemporary(rt);
                return result;
            }


            private Color32[] ReadPalette(int count)
            {
                Color32[] pal = new Color32[count];
                for (int i = 0; i < count; i++)
                {
                    byte r = ReadByte();
                    byte g = ReadByte();
                    byte b = ReadByte();
                    pal[i] = new Color32(r, g, b, 255);
                }
                return pal;
            }

            private byte ReadByte() => data[ptr++];
            private ushort ReadShort()
            {
                byte a = ReadByte();
                byte b = ReadByte();
                return (ushort)(a | (b << 8));
            }
            private string ReadString(int len)
            {
                char[] chars = new char[len];
                for (int i = 0; i < len; i++) chars[i] = (char)ReadByte();
                return new string(chars);
            }

            private byte[] LzwDecode(byte[] input, int minCodeSize)
            {
                int clearCode = 1 << minCodeSize;
                int endCode = clearCode + 1;
                int codeSize = minCodeSize + 1;
                int maxCode = 1 << codeSize;

                List<List<byte>> dict = new List<List<byte>>();
                for (int i = 0; i < clearCode; i++)
                    dict.Add(new List<byte>() { (byte)i });
                dict.Add(null);
                dict.Add(null);

                List<byte> output = new List<byte>();
                int prevCode = -1;
                int bitPtr = 0;

                while (bitPtr < input.Length * 8)
                {
                    int code = ReadBits(input, ref bitPtr, codeSize);
                    if (code == clearCode)
                    {
                        codeSize = minCodeSize + 1;
                        maxCode = 1 << codeSize;
                        dict.RemoveRange(clearCode + 2, dict.Count - clearCode - 2);
                        prevCode = -1;
                        continue;
                    }
                    if (code == endCode) break;

                    List<byte> seq;
                    if (code >= dict.Count)
                    {
                        seq = new List<byte>(dict[prevCode]);
                        seq.Add(dict[prevCode][0]);
                    }
                    else
                    {
                        seq = dict[code];
                    }
                    output.AddRange(seq);

                    if (prevCode != -1)
                    {
                        List<byte> newSeq = new List<byte>(dict[prevCode]);
                        newSeq.Add(seq[0]);
                        dict.Add(newSeq);
                        if (dict.Count >= maxCode && codeSize < 12)
                        {
                            codeSize++;
                            maxCode <<= 1;
                        }
                    }
                    prevCode = code;
                }
                return output.ToArray();
            }

            private int ReadBits(byte[] data, ref int bitPtr, int count)
            {
                int val = 0;
                for (int i = 0; i < count; i++)
                {
                    int byteIdx = bitPtr / 8;
                    int bitIdx = bitPtr % 8;
                    int bit = (data[byteIdx] >> bitIdx) & 1;
                    val |= bit << i;
                    bitPtr++;
                }
                return val;
            }
        }
    }
}
