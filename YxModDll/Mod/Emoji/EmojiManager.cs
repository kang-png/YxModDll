
using Multiplayer;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.UI;


namespace YxModDll.Mod.Emoji
{


    public class EmojiManager : MonoBehaviour
    {
        private Vector2 scrollPos;
        private string hoverTip = "";

        private Rect panelRect = new Rect(100, 100, 580, 500);
        private bool showPanel = false;
        private int cellSize = 50;
        private int columnCount = 10;
        // 缓存：url <-> 表情贴图
        private readonly Dictionary<string, Texture2D> _texCache = new Dictionary<string, Texture2D>();
        // 防重复下载标记
        private readonly HashSet<string> _downloadingUrls = new HashSet<string>();
        public void TogglePanel() => showPanel = !showPanel;



        private void Start()
        {

        }

        //private void Update()
        //{
        //    if (Input.GetKeyDown(KeyCode.Escape))
        //    {
        //        showPanel = false;
        //    }
        //}


        void OnGUI()
        {
            DrawInPutButtons();

            if (!showPanel || !NetChat.typing)
            {
                showPanel = false;
                return;
            }
            panelRect = GUI.Window(9999, panelRect, DrawWindow, "表情");
        }

        void DrawWindow(int id)
        {
            GUILayout.BeginVertical();
            GUILayout.Label("最近使用");
            GUILayout.BeginHorizontal();
            foreach (var emoji in EmojiConfig.instance.recentEmojis)
            {
                DrawEmojiButton(emoji);
            }
            GUILayout.EndHorizontal();

            GUILayout.Space(10);
            GUILayout.Label("所有表情");
            scrollPos = GUILayout.BeginScrollView(scrollPos);

            int index = 0;
            GUILayout.BeginHorizontal();
            foreach (var emoji in EmojiConfig.instance.allEmojis)
            {
                DrawEmojiButton(emoji);
                index++;
                if (index % columnCount == 0)
                {
                    GUILayout.EndHorizontal();
                    GUILayout.BeginHorizontal();
                }
            }
            GUILayout.EndHorizontal();
            GUILayout.EndScrollView();
            GUILayout.EndVertical();

            // 悬浮提示
            if (!string.IsNullOrEmpty(hoverTip))
            {
                Rect tipR = new Rect(Event.current.mousePosition.x + 12, Event.current.mousePosition.y + 12, 80, 28);
                GUI.Box(tipR, hoverTip);
            }
            hoverTip = "";

            GUI.DragWindow();
        }
        void DrawEmojiButton(EmojiData emoji)
        {
            Texture2D emojiTex = null;
            bool loaded = _texCache.TryGetValue(emoji.emojiUrl, out emojiTex);

            // ========== 核心：使用贴图形式的 GUILayout.Button ==========
            bool clicked;
            if (loaded && emojiTex != null)
            {
                // ✅ 图片直接绘制在按钮上！使用Texture2D重载
                clicked = GUILayout.Button(emojiTex, GUILayout.Width(cellSize), GUILayout.Height(cellSize));
            }
            else
            {
                // 图片还没下载完成，占位按钮
                clicked = GUILayout.Button("...", GUILayout.Width(cellSize), GUILayout.Height(cellSize));

                // 启动下载（避免重复发起协程）
                if (!_downloadingUrls.Contains(emoji.emojiUrl))
                {
                    _downloadingUrls.Add(emoji.emojiUrl);
                    StartCoroutine(UrlImage.LoadPic(emoji.emojiUrl, (texResult) =>
                    {
                        if (texResult != null)
                        {
                            if (!_texCache.ContainsKey(emoji.emojiUrl))
                            {
                                _texCache.Add(emoji.emojiUrl, texResult);
                            }
                        }
                        _downloadingUrls.Remove(emoji.emojiUrl);
                    }));
                }
            }

            // 按钮点击回调
            if (clicked)
            {
                SelectEmoji(emoji);
            }

            // 悬浮Tooltip获取当前按钮矩形
            Rect btnRect = GUILayoutUtility.GetLastRect();
            if (btnRect.Contains(Event.current.mousePosition))
            {
                hoverTip = emoji.emojiName;
            }
        }


        void SelectEmoji(EmojiData emoji)
        {
            // 放到下一帧修改集合，避开当前foreach遍历
            StartCoroutine(DelayUpdateRecent(emoji));


            //EmojiConfig.instance.AddRecentEmoji(emoji);
            string tag = $"[pic]{emoji.emojiUrl}[/pic]";
            Chat.SendSingleLine(tag, false, ChatRecordEntryKind.PlayerChat, false);

            showPanel = false;
            //UI_Main.ShowShuBiao = false;
            HookNetChat.showMethod.Invoke(NetChat.instance, new object[] { true, false });
        }

        private IEnumerator DelayUpdateRecent(EmojiData emoji)
        {
            yield return null; // 等待当前IMGUI渲染循环结束
            EmojiConfig.instance.AddRecentEmoji(emoji);
        }

        private void DrawInPutButtons()
        {
            if (!TryGetInputRect(out Rect inputRect))
                return;

            Rect biaoqingButtonRect = new Rect(inputRect.xMin - inputRect.height * 2 - 6f, inputRect.y, inputRect.height * 2, inputRect.height);
            panelRect = new Rect(biaoqingButtonRect.x, biaoqingButtonRect.y - 10 - panelRect.height, panelRect.width, panelRect.height);
            if (GUI.Button(biaoqingButtonRect, "表情"))
                showPanel = !showPanel;

        }
        private static readonly Vector3[] worldCorners = new Vector3[4];
        private static bool TryGetInputRect(out Rect inputRect)
        {
            inputRect = default;
            if (!NetGame.isNetStarted || !NetChat.visible || !NetChat.typing || NetChat.instance == null || NetChat.instance.input == null)
                return false;

            RectTransform rectTransform = NetChat.instance.input.GetComponent<RectTransform>();
            if (rectTransform == null && NetChat.instance.typeUI != null)
                rectTransform = NetChat.instance.typeUI.GetComponent<RectTransform>();

            if (rectTransform == null) return false;

            rectTransform.GetWorldCorners(worldCorners);
            float width = worldCorners[2].x - worldCorners[0].x;
            float height = worldCorners[2].y - worldCorners[0].y;
            if (width <= 0 || height <= 0) return false;

            inputRect = new Rect(worldCorners[0].x, Screen.height - worldCorners[2].y, width, height);
            return true;
        }

    }
}
