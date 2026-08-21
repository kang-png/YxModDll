using Multiplayer;
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;


namespace YxModDll.Mod
{
    public class ImageManager : MonoBehaviour
    {
        public static ImageManager instance;
        // 窗口开关与位置
        public bool Show;
        private bool windowVisible = false;
        public Rect windowRect = new Rect((UI.GuiScreenWidth - 500f) / 2f, (UI.GuiScreenHeight - 400f) / 2f, 500f, 400f);
        // 标签页
        private int tupianIndex = 0;
        private static string[] tupianXuanXiangs = { "收藏(鼠标放在图片上D键删除)", "历史记录(鼠标放在图片上S键收藏)" };

        // 配置路径
        private  string collectTxtPath;
        private  string historyTxtPath;
        private readonly string picPath = Path.Combine(Path.GetDirectoryName(Application.dataPath), "YxMod", "Pic");

        // 数据缓存
        private List<string> collectUrlList = new List<string>();    // 收藏图片URL列表
        private List<string> historyUrlList = new List<string>();   // 历史记录URL列表
        // 图片资源缓存：key=MD5文件名，value=GIF/静态贴图容器
        private Dictionary<string, object> texCacheDict = new Dictionary<string, object>();
        private List<ImageChat. GifImageData> allManagerGifs = new List<ImageChat.GifImageData>();

        // 缩略图尺寸
        private const float thumbSize = 80f;
        private const int perRowCount = 5;



        // 弹窗开关
        private bool showAddUrlPopup = false;
        // 输入框文本
        private string inputCollectUrl = "";
        // 弹窗窗口ID
        private const int PopupWindowID = 999999;
        // 弹窗尺寸
        private Rect popupRect = new Rect(0, 0, 420, 130);



        // 删除确认弹窗
        private bool showDeleteTip = false;
        private string deleteTargetUrl = "";
        private Rect deletePopupRect = new Rect(0, 0, 300, 110);
        private const int DeleteWindowID = 999998;





        void Start()
        {
            instance = this;
            // 文件路径初始化

            collectTxtPath = Path.Combine(picPath, "0收藏.txt");
            historyTxtPath = Path.Combine(picPath, "0历史记录.txt");

            //// 创建目录
            //if (!Directory.Exists(modRoot)) Directory.CreateDirectory(modRoot);
            //if (!Directory.Exists(picPath)) Directory.CreateDirectory(picPath);

            // 加载收藏+历史文件
            LoadCollectTxt();
            LoadHistoryTxt();
        }

        #region 文件读写：收藏/历史记录
        // 读取收藏txt
        private void LoadCollectTxt()
        {
            collectUrlList.Clear();
            // 文件不存在直接创建空文件
            if (!File.Exists(collectTxtPath))
            {
                File.Create(collectTxtPath).Close();
                return;
            }
            string[] lines = File.ReadAllLines(collectTxtPath);
            foreach (var line in lines)
            {
                string url = line.Trim();
                if (!string.IsNullOrEmpty(url)) collectUrlList.Add(url);
            }
        }

        // 读取历史记录txt
        private void LoadHistoryTxt()
        {
            historyUrlList.Clear();
            // 文件不存在直接创建空文件
            if (!File.Exists(historyTxtPath))
            {
                File.Create(historyTxtPath).Close();
                return;
            }
            string[] lines = File.ReadAllLines(historyTxtPath);
            foreach (var line in lines)
            {
                string url = line.Trim();
                if (!string.IsNullOrEmpty(url)) historyUrlList.Add(url);
            }
        }

        // 添加一条历史记录（发送图片时调用）
        public void AddHistoryUrl(string url)
        {
            if (historyUrlList.Contains(url)) return;
            historyUrlList.Add(url);
            // 写入本地文件
            File.AppendAllText(historyTxtPath, url + Environment.NewLine);
        }

        // 保存收藏（新增收藏功能可调用）
        public void AddCollectUrl(string url)
        {
            if (collectUrlList.Contains(url)) return;
            collectUrlList.Add(url);
            File.AppendAllText(collectTxtPath, url + Environment.NewLine);
        }
        #endregion

        #region 更新驱动GIF动画
        void Update()
        {
            // CapsLock开关窗口
            if (Input.GetKeyDown(KeyCode.LeftAlt))
            {
                Show = !Show;
            }
            // 窗口关闭，释放全部GIF/贴图，清空缓存释放内存
            if (!windowVisible)
            {
                ClearAllImageCache();
                return;
            }
            // 更新所有动图帧
            for (int i = allManagerGifs.Count - 1; i >= 0; i--)
            {
                var gif = allManagerGifs[i];
                if (gif == null)
                {
                    allManagerGifs.RemoveAt(i);
                    continue;
                }
                gif.UpdateAnimation(Time.deltaTime);
            }
        }
        #endregion



        /// 清空所有图片缓存、释放贴图内存
        public void ClearAllImageCache()
        {
            // 释放所有GIF全部帧
            foreach (var gif in allManagerGifs)
            {
                gif?.DestroyAllFrames();
            }
            allManagerGifs.Clear();

            // 释放静态贴图
            foreach (var kv in texCacheDict)
            {
                if (kv.Value is Texture2D tex)
                {
                    Destroy(tex);
                }
                else if (kv.Value is ImageChat.GifImageData gif)
                {
                    gif.DestroyAllFrames();
                }
            }
            texCacheDict.Clear();
            downloadState.Clear();
            //Debug.Log("[图片管理器] 窗口关闭，释放全部图片内存");
        }



        #region GUI窗口绘制
        void OnGUI()
        {
            using (UI.BeginGuiScale())
            {
                DrawInPutButtons();
                windowVisible = Show; // 同步窗口显示状态
                if (!Show) return;
                windowRect = GUI.Window(888888, windowRect, DrawWindow, "图片管理器(Alt)");

                // 绘制添加URL弹窗
                if (showAddUrlPopup)
                {
                    popupRect = GUI.Window(PopupWindowID, popupRect, DrawAddUrlPopup, "添加收藏图片");
                }

                // 删除确认弹窗
                if (showDeleteTip)
                {
                    deletePopupRect = GUI.Window(DeleteWindowID, deletePopupRect, DrawDeletePopup, "删除确认");
                }
            }

        }


        private void DrawInPutButtons()
        {
            if (!TryGetInputRect(out Rect inputRect))
            {
                return;
            }

            Rect biaoqingButtonRect = new Rect(inputRect.xMin - inputRect.height*2 - 6f, inputRect.y, inputRect.height *2, inputRect.height);

            //if (GUI.Button(biaoqingButtonRect, "", UIStyles.GetButtonStyle("#828282ff", "#00be92ff")))
            if (GUI.Button(biaoqingButtonRect, "图片"))
            {
                ImageManager.instance.Show = !ImageManager.instance.Show;
            }


        }
        private static readonly Vector3[] worldCorners = new Vector3[4];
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

        // 滚动条位置持久存储，每次刷新不重置
        private Vector2 imgManagerScrollPos;

        // 标记正在下载中的URL，防止重复发起下载
        //private Dictionary<string, bool> downloadingUrls = new Dictionary<string, bool>();
        // key:url  value:0=空闲 1=正在下载 2=下载失败
        private Dictionary<string, int> downloadState = new Dictionary<string, int>();

        private void DrawWindow(int windowID)
        {
            // 标签切换
            int newIndex = GUILayout.SelectionGrid(tupianIndex, tupianXuanXiangs, 2);
            if (newIndex != tupianIndex)
            {
                tupianIndex = newIndex;
            }



            // 切换到历史记录标签，清理所有失败链接
            if (tupianIndex == 1)
            {
                List<string> failUrls = new List<string>();
                foreach (var pair in downloadState)
                {
                    if (pair.Value == 2 && historyUrlList.Contains(pair.Key))
                        failUrls.Add(pair.Key);
                }
                foreach (string failUrl in failUrls)
                {
                    historyUrlList.Remove(failUrl);
                }
                // 重写历史文件
                File.WriteAllLines(historyTxtPath, historyUrlList);
            }


            GUILayout.Space(10);

            List<string> showUrlList = tupianIndex == 0 ? collectUrlList : historyUrlList;
            int totalCount = showUrlList.Count;


            // ========== 新增滚动容器，所有图片内容放里面 ==========
            // 滚动视图：持久化滚动位置，固定可用高度，滚轮生效
            // 减去顶部标签+上下边距预留100像素
            float scrollAreaHeight = windowRect.height - 100;
            imgManagerScrollPos = GUILayout.BeginScrollView(imgManagerScrollPos, false, true, GUILayout.Height(scrollAreaHeight));

            // ========== 新增：无图片时显示提示 ==========
            if (totalCount == 0)
            {
                string tip = tupianIndex == 0 ? "暂无收藏图片" : "暂无历史发送图片记录";
                GUI.color = Color.gray;
                GUILayout.Label(tip, GUILayout.Height(100));
                GUI.color = Color.white;
                GUILayout.Space(8);
                // 只有收藏页显示加号按钮
                if (tupianIndex == 0)
                {
                    GUILayout.BeginHorizontal();
                    DrawAddButton();
                    GUILayout.EndHorizontal();
                    GUILayout.FlexibleSpace();
                }
            }
            else
            {



                // 关键：先开启第一行水平布局
                GUILayout.BeginHorizontal();

                for (int i = 0; i < totalCount; i++)
                {

                    string url = showUrlList[i];
                    object resObj = GetImageResource(url);

                    string safeName = ImageChat.instance.GetSafePicFileName(url);


                    // ===================== 【第二点：可视区域卸载代码，放在循环第一行】 =====================
                    // 1. 获取滚动框整体矩形
                    //Rect scrollViewRect = GUILayoutUtility.GetLastRect();



                    float viewTop = imgManagerScrollPos.y;
                    float viewBottom = imgManagerScrollPos.y + scrollAreaHeight;
                    // 单张图片高度+间距
                    float itemTotalHeight = thumbSize + 8;
                    // 当前图片所在行
                    int rowIndex = i / perRowCount;
                    float rowY = 10 + rowIndex * itemTotalHeight;

                    // 上下多预留2行缓冲，避免滑动闪烁
                    float buffer = itemTotalHeight * 2;
                    // 完全超出可视区域 → 销毁图片，跳过绘制
                    if (rowY < viewTop - buffer || rowY > viewBottom + buffer)
                    {
                        if (texCacheDict.ContainsKey(safeName))
                        {
                            var res = texCacheDict[safeName];
                            // 释放贴图
                            if (res is Texture2D t)
                            {
                                Destroy(t);
                            }
                            else if (res is ImageChat.GifImageData g)
                            {
                                g.DestroyAllFrames();
                                allManagerGifs.Remove(g);
                            }
                            // 移除缓存记录、加载顺序记录
                            texCacheDict.Remove(safeName);
                            loadOrderList.Remove(safeName);
                        }
                        // 跳过这张图的绘制逻辑，直接下一张
                        GUILayout.Space(8);
                        if ((i + 1) % perRowCount == 0)
                        {
                            GUILayout.EndHorizontal();
                            if (i != totalCount - 1)
                                GUILayout.BeginHorizontal();
                        }
                        continue;
                    }
                    // ======================================================================================


                    Texture2D showTex = null;
                    ImageChat.GifImageData gifData = null;
                    if (resObj is Texture2D staticTex)
                        showTex = staticTex;
                    else if (resObj is ImageChat.GifImageData gif)
                    {
                        gifData = gif;
                        showTex = gif.GetCurrentTex();
                    }


                    Rect imgRect;

                    // 绘制图片按钮
                    if (GUILayout.Button(showTex ?? MakePlaceholderTex(), GUILayout.Width(thumbSize), GUILayout.Height(thumbSize)))
                    {
                        string sendMsg = $"[pic]{url}[/pic]";
                        NetGame.instance.SendChatMessage(sendMsg);
                        AddHistoryUrl(url);
                    }
                    imgRect = GUILayoutUtility.GetLastRect();


                    //Debug.Log($"{Event.current.type} + {imgRect.Contains(Event.current.mousePosition)}");
                    //if (Event.current.type == EventType.KeyDown)
                    //{
                    //    Debug.Log($"按下键盘：{Event.current.keyCode}");
                    //}
                    // 单独检测右键，拦截左键触发
                    if (Event.current.type == EventType.KeyDown && imgRect.Contains(Event.current.mousePosition))
                    {
                        //Debug.Log($"点击了图片按钮：{url}");
                        if (Event.current.keyCode == KeyCode.D && tupianIndex == 0)
                        {
                            //Debug.Log($"右键点击了图片按钮：{url}");
                            deleteTargetUrl = url;
                            showDeleteTip = true;
                            deletePopupRect.x = (UI.GuiScreenWidth - deletePopupRect.width) / 2f;
                            deletePopupRect.y = (UI.GuiScreenHeight - deletePopupRect.height) / 2f;
                            Event.current.Use(); // 拦截事件，不会触发按钮左键
                        }


                        if (Event.current.keyCode == KeyCode.S && tupianIndex == 1)
                        {
                            // 添加到收藏列表并写入文件
                            AddCollectUrl(url);
                            Debug.Log($"已添加收藏：{url}");
                            Chat.TiShi(NetGame.instance.local, $"已添加收藏：{url}");
                        }

                    }
                    // 图片之间间隔
                    GUILayout.Space(8);

                    // 满5张就关闭当前行，新开一行
                    if ((i + 1) % perRowCount == 0)
                    {
                        GUILayout.EndHorizontal();
                        // 不是最后一张，开启新的水平行
                        if (i != totalCount - 1)
                            GUILayout.BeginHorizontal();
                    }
                }



                // ========== 收藏页末尾追加 + 添加按钮 ==========
                if (tupianIndex == 0)
                {
                    // 当前行剩余空位，绘制加号框
                    DrawAddButton();

                }


                // 循环结束，如果还有未闭合的水平行，关闭
                if (totalCount % perRowCount != 0)
                    GUILayout.EndHorizontal();
            }
            GUILayout.Space(20);
            GUILayout.EndScrollView(); // 结束滚动区域
            GUI.DragWindow(new Rect(0, 0, windowRect.width, windowRect.height));
        }
        #endregion



        // 删除收藏图片
        public void DeleteCollectUrl(string url)
        {
            if (string.IsNullOrEmpty(url) || collectUrlList == null) return;
            if (!collectUrlList.Contains(url)) return;

            // 内存移除
            collectUrlList.Remove(url);
            // 重写整个收藏文件（删除单行只能重写）
            File.WriteAllLines(collectTxtPath, collectUrlList);
            Debug.Log($"已删除收藏链接：{url}");
            Chat.TiShi(NetGame.instance.local, $"已删除收藏链接：{url}");
            // 可选：同步删除本地缓存图片文件
            /*
            string safeName = YxChat.instance.GetSafePicFileName(url);
            string cachePath = Path.Combine(picPath, safeName);
            if(File.Exists(cachePath)) File.Delete(cachePath);
            */
        }

        //删除确认弹窗绘制函数
        private void DrawDeletePopup(int windowID)
        {
            GUILayout.Label("确定要删除这条收藏图片吗？");
            GUILayout.Space(10);
            GUILayout.BeginHorizontal();

            if (GUILayout.Button("确认删除", GUILayout.Height(30)))
            {
                DeleteCollectUrl(deleteTargetUrl);
                showDeleteTip = false;
                deleteTargetUrl = "";
            }
            if (GUILayout.Button("取消", GUILayout.Height(30)))
            {
                showDeleteTip = false;
                deleteTargetUrl = "";
            }
            GUILayout.EndHorizontal();
            GUI.DragWindow();
        }


        // 绘制加号添加按钮
        private void DrawAddButton()
        {
            // 自定义样式：灰色边框 + +文字
            GUIStyle addBtnStyle = new GUIStyle(GUI.skin.button);
            addBtnStyle.fontSize = 36;
            addBtnStyle.normal.textColor = Color.gray;
            addBtnStyle.hover.textColor = Color.white;

            if (GUILayout.Button("+", addBtnStyle, GUILayout.Width(thumbSize), GUILayout.Height(thumbSize)))
            {
                // 打开弹窗，清空上次输入
                showAddUrlPopup = true;
                inputCollectUrl = "";
                // 弹窗居中
                popupRect.x = (UI.GuiScreenWidth - popupRect.width) / 2f;
                popupRect.y = (UI.GuiScreenHeight - popupRect.height) / 2f;
            }
            GUILayout.Space(8);
        }

        private void DrawAddUrlPopup(int windowID)
        {
            GUILayout.Label("输入图片/GIF URL：");
            GUILayout.Space(6);

            // URL输入框
            inputCollectUrl = GUILayout.TextField(inputCollectUrl, GUILayout.Height(32));
            GUILayout.Space(10);

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("确定添加", GUILayout.Height(30)))
            {
                string url = inputCollectUrl.Trim();
                if (!string.IsNullOrEmpty(url))
                {
                    if (!url.StartsWith("http"))
                    {
                        Debug.LogError("URL必须以http/https开头");
                        return;
                    }
                    // 手动添加时清除失败标记，允许重新发起下载
                    if (downloadState.ContainsKey(url))
                        downloadState.Remove(url);
                    AddCollectUrl(url);
                    Debug.Log($"已添加收藏：{url}");
                }
                showAddUrlPopup = false;
            }
            if (GUILayout.Button("取消", GUILayout.Height(30)))
            {
                showAddUrlPopup = false;
            }
            GUILayout.EndHorizontal();

            GUI.DragWindow();
        }



        private List<string> loadOrderList = new List<string>();
        private const int MaxCacheCount = 20; // 最大同时缓存20张图

        #region 图片加载缓存逻辑（复用你原有下载/解码）
        /// 获取图片资源：自动区分静态图/GIF，缓存不重复下载
        private object GetImageResource(string url)
        {
            string safeName = ImageChat.instance.GetSafePicFileName(url);
            // 缓存存在直接返回，不做任何操作
            if (texCacheDict.ContainsKey(safeName))
            {
                // 刷新访问顺序，放到列表末尾（最近使用）
                loadOrderList.Remove(safeName);
                loadOrderList.Add(safeName);
                return texCacheDict[safeName];
            }

            string ext = Path.GetExtension(url).ToLower();
            string savePath = Path.Combine(picPath, safeName);

            // 本地文件存在，直接加载存入缓存，只执行一次
            if (File.Exists(savePath))
            {
                byte[] data = File.ReadAllBytes(savePath);
                if (ext == ".gif")
                {
                    ImageChat.MiniGifDecoder decoder = new ImageChat.MiniGifDecoder();
                    decoder.Decode(data);
                    ImageChat.GifImageData gif = new ImageChat.GifImageData(decoder.frames, decoder.delays);
                    allManagerGifs.Add(gif);
                    texCacheDict[safeName] = gif;
                }
                else
                {
                    Texture2D tex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
                    tex.LoadImage(data);
                    tex.filterMode = FilterMode.Bilinear;
                    texCacheDict[safeName] = tex;
                }

                // ============ LRU缓存淘汰【第四点代码位置1：本地加载完成后】============
                loadOrderList.Remove(safeName);
                loadOrderList.Add(safeName);
                // 超出最大缓存数量，销毁最早加载的图片
                while (loadOrderList.Count > MaxCacheCount)
                {
                    string delKey = loadOrderList[0];
                    loadOrderList.RemoveAt(0);
                    if (texCacheDict.TryGetValue(delKey, out var res))
                    {
                        if (res is Texture2D t)
                        {
                            Destroy(t);
                        }
                        else if (res is ImageChat.GifImageData g)
                        {
                            g.DestroyAllFrames();
                            allManagerGifs.Remove(g);
                        }
                        texCacheDict.Remove(delKey);
                    }
                }
                // =====================================================================

                return texCacheDict[safeName];
            }


            if (downloadState.TryGetValue(url, out int state))
            {
                if (state == 1)
                {
                    // 正在下载，直接返回不重复启动协程
                    return null;
                }
                if (state == 2)
                {
                    // 下载失败，直接返回，永久禁止自动重试
                    return null;
                }
            }
            // 标记为正在下载
            downloadState[url] = 1;
            StartCoroutine(DownloadAndCacheImage(url, safeName, ext));
            return null;

            //// ========== 防止重复下载判断 ==========
            //if (downloadingUrls.ContainsKey(url) && downloadingUrls[url])
            //{
            //    // 正在下载中，直接返回null，不新建协程
            //    return null;
            //}
            //downloadingUrls[url] = true; // 标记开始下载
            //                             // =========================================

            //// 启动一次下载协程
            //StartCoroutine(DownloadAndCacheImage(url, safeName, ext));
            //return null;
        }

        /// 占位空白贴图（图片未加载完成时显示）
        private Texture2D MakePlaceholderTex()
        {
            Texture2D tex = new Texture2D(100, 100);
            Color32[] pixels = new Color32[100 * 100];
            for (int i = 0; i < pixels.Length; i++)
                pixels[i] = new Color32(60, 60, 60, 255);
            tex.SetPixels32(pixels);
            tex.Apply();
            return tex;
        }

        /// 异步下载并缓存图片
        private IEnumerator DownloadAndCacheImage(string url, string safeName, string ext)
        {
            string savePath = Path.Combine(picPath, safeName);
            yield return ImageChat.DownloadFile(url, savePath);

            // 下载完成，清除下载标记，允许下次重新下载（失败后可重试）
            //downloadingUrls[url] = false;

            if (!File.Exists(savePath))
            {
                downloadState[url] = 2;
                // 可选：永久删除这条收藏记录
                if (collectUrlList.Contains(url) || historyUrlList.Contains(url))
                {
                    collectUrlList.Remove(url);
                    File.WriteAllLines(collectTxtPath, collectUrlList);

                    historyUrlList.Remove(url);
                    File.WriteAllLines(historyTxtPath, historyUrlList);


                    Debug.Log($"图片下载失败：{url}");
                    Chat.TiShi(NetGame.instance.local, $"图片下载失败：{url}");
                }

                //if ( historyUrlList.Contains(url))
                //{
                //    historyUrlList.Remove(url);
                //    // 重写历史记录文件，永久删除
                //    File.WriteAllLines(historyTxtPath, historyUrlList);
                //    Debug.Log($"历史记录失效链接已自动删除：{url}");
                //}


                yield break;
            }
            byte[] data = File.ReadAllBytes(savePath);
            if (ext == ".gif")
            {
                ImageChat.MiniGifDecoder decoder = new ImageChat.MiniGifDecoder();
                decoder.Decode(data);
                ImageChat.GifImageData gif = new ImageChat.GifImageData(decoder.frames, decoder.delays);
                allManagerGifs.Add(gif);
                texCacheDict[safeName] = gif;
            }
            else
            {
                Texture2D tex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
                tex.LoadImage(data);
                tex.filterMode = FilterMode.Bilinear;
                texCacheDict[safeName] = tex;
            }


            // ============ LRU缓存淘汰【第四点代码位置2：下载完成后】============
            loadOrderList.Remove(safeName);
            loadOrderList.Add(safeName);
            while (loadOrderList.Count > MaxCacheCount)
            {
                string delKey = loadOrderList[0];
                loadOrderList.RemoveAt(0);
                if (texCacheDict.TryGetValue(delKey, out var res))
                {
                    if (res is Texture2D t)
                    {
                        Destroy(t);
                    }
                    else if (res is ImageChat.GifImageData g)
                    {
                        g.DestroyAllFrames();
                        allManagerGifs.Remove(g);
                    }
                    texCacheDict.Remove(delKey);
                }
            }
            // =====================================================================

            // 下载成功，重置为空闲状态
            downloadState[url] = 0;


        }
        #endregion

        #region 资源释放
        void OnDestroy()
        {
            // 释放所有GIF帧
            foreach (var gif in allManagerGifs) gif?.DestroyAllFrames();
            allManagerGifs.Clear();
            // 释放静态贴图
            foreach (var kv in texCacheDict)
            {
                if (kv.Value is Texture2D tex) Destroy(tex);
                else if (kv.Value is ImageChat.GifImageData gif) gif.DestroyAllFrames();
            }
            texCacheDict.Clear();
        }
        #endregion
    }
}

