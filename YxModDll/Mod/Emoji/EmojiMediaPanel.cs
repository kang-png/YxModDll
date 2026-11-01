using Multiplayer;
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using UnityEngine;

namespace YxModDll.Mod.Emoji
{
    [Serializable, Obfuscation(Exclude = true, ApplyToMembers = true)]
    internal sealed class EmojiFavorites
    {
        // JsonUtility in this injected/protected runtime drops custom-class lists; use string arrays.
        public string[] names = new string[0];
        public string[] urls = new string[0];
        internal List<EmojiData> items = new List<EmojiData>();
    }

    public partial class EmojiManager
    {
        private static EmojiManager activePanel;
        internal static bool IsOpen { get { return activePanel != null && activePanel.showPanel; } }
        internal static void CloseActive() { if (activePanel != null) activePanel.ClosePanel(); }
        internal static bool TryPasteFromChat() { return activePanel != null && activePanel.PasteImage(false); }
        private void ClosePanel()
        {
            showPanel = false; GUIUtility.keyboardControl = 0;
            if (NetChat.instance != null && NetChat.instance.input != null && NetChat.typing) NetChat.instance.input.ActivateInputField();
        }
        private EmojiFavorites favorites = new EmojiFavorites();
        private Texture2D mediaPreview;
        private EmojiAnimation mediaAnimation;
        private byte[] mediaGif;
        private string mediaName = "我的图片", mediaStatus = "点击图片发送；悬停查看大图；☆ 收藏。", search = "", imageLink = "";
        private string uploadedUrl;
        private bool uploading;
        private readonly List<EmojiData> filtered = new List<EmojiData>();
        private static string FavoritesPath { get { return Path.Combine(EmojiUpload.DirectoryPath, "emoji-favorites.json"); } }

        private void LoadMedia()
        {
            try
            {
                if (File.Exists(FavoritesPath)) favorites = JsonUtility.FromJson<EmojiFavorites>(File.ReadAllText(FavoritesPath, Encoding.UTF8)) ?? new EmojiFavorites();
                favorites.items = new List<EmojiData>();
                for (int i = 0; favorites.urls != null && i < favorites.urls.Length && i < 200; i++)
                {
                    string url;
                    if (EmojiMediaProtocol.TryImageUrl(favorites.urls[i], out url) && !IsFavorite(url))
                        favorites.items.Add(new EmojiData { emojiUrl = url, emojiName = favorites.names != null && i < favorites.names.Length ? favorites.names[i] : "我的收藏" });
                }
            }
            catch (Exception e) { mediaStatus = "表情配置读取失败：" + e.Message; }
        }
        private List<EmojiData> FilterEmojis(List<EmojiData> source)
        {
            filtered.Clear(); var urls = new HashSet<string>(StringComparer.Ordinal);
            foreach (EmojiData item in source)
                if (item != null && urls.Add(item.emojiUrl) && (search.Length == 0
                    || (item.emojiName ?? "").IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0
                    || (item.emojiUrl ?? "").IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0)) filtered.Add(item);
            return filtered;
        }
        private bool IsFavorite(string url) { return favorites.items.Exists(e => e != null && e.emojiUrl == url); }
        private void ToggleFavorite(EmojiData item)
        {
            if (IsFavorite(item.emojiUrl)) favorites.items.RemoveAll(e => e != null && e.emojiUrl == item.emojiUrl);
            else if (favorites.items.Count < 200) favorites.items.Add(new EmojiData { emojiName = item.emojiName, emojiUrl = item.emojiUrl });
            else { mediaStatus = "收藏已达 200 张，请先移除部分收藏"; return; }
            try
            {
                Directory.CreateDirectory(EmojiUpload.DirectoryPath);
                favorites.names = new string[favorites.items.Count]; favorites.urls = new string[favorites.items.Count];
                for (int i = 0; i < favorites.items.Count; i++)
                { favorites.names[i] = favorites.items[i].emojiName; favorites.urls[i] = favorites.items[i].emojiUrl; }
                File.WriteAllText(FavoritesPath, JsonUtility.ToJson(favorites, true), new UTF8Encoding(false));
                mediaStatus = "收藏已保存";
            }
            catch (Exception e) { mediaStatus = "收藏保存失败：" + e.Message; }
        }
        private void SetPreview(Texture2D texture, string name)
        {
            ReleaseMediaPreview();
            mediaPreview = texture; mediaName = name; uploadedUrl = null;
            mediaStatus = "预览已就绪，点击“上传并发送”后发布到公开图床";
        }
        private void ReleaseMediaPreview()
        {
            if (mediaAnimation != null) { mediaAnimation.Dispose(); mediaAnimation = null; }
            else if (mediaPreview != null) Destroy(mediaPreview);
            mediaPreview = null; mediaGif = null;
        }
        private void PreviewBytes(byte[] bytes, string name)
        {
            if (!EmojiMediaProtocol.IsGif(bytes)) { SetPreview(EmojiUpload.Prepare(bytes), name); return; }
            var animation = new EmojiAnimation(bytes);
            ReleaseMediaPreview(); mediaAnimation = animation; mediaPreview = animation.Texture; mediaGif = bytes;
            mediaName = name; uploadedUrl = null; mediaStatus = "GIF 预览已就绪，点击“上传并发送”后发布到公开图床";
        }
        private bool PasteImage(bool reportEmpty)
        {
            byte[] bytes; string error;
            if (!EmojiClipboard.TryRead(out bytes, out error))
            { if (reportEmpty) mediaStatus = "剪贴板中没有图片；请先复制图片或图片文件"; return false; }
            showPanel = true; selectedTab = EmojiTab.Upload; placePanelNearInput = true;
            if (uploading) { mediaStatus = "正在上传，请完成后再粘贴其他图片"; return true; }
            if (error != null) { mediaStatus = error; return true; }
            try { PreviewBytes(bytes, "剪贴板图片"); }
            catch (Exception e) { mediaStatus = "粘贴图片失败：" + e.Message; }
            GUIUtility.keyboardControl = 0;
            return true;
        }
        private void DrawMedia(ref Rect area)
        {
            float leftWidth = area.width * 0.56f;
            bool previousEnabled = GUI.enabled;
            GUI.enabled = !uploading;
            GUI.Label(new Rect(area.x + 6, area.y, leftWidth - 12, 52), UI.TranslateColoredText("支持 PNG/JPG/GIF，最长边缩至 512 像素。"), guideBodyStyle);
            if (GUI.Button(new Rect(area.x + 6, area.y + 58, leftWidth - 12, 32), UI.TranslateColoredText("选择本地图片"), actionButtonStyle)) PickImage();
            if (GUI.Button(new Rect(area.x + 6, area.y + 100, leftWidth - 12, 32), UI.TranslateColoredText("粘贴剪贴板图片（Ctrl+V）"), actionButtonStyle)) PasteImage(true);
            GUI.Label(new Rect(area.x + 6, area.y + 145, leftWidth - 12, 26), UI.TranslateColoredText("或粘贴图片直链 / [pic] 格式"), emptyStyle);
            imageLink = GUI.TextField(new Rect(area.x + 6, area.y + 177, leftWidth - 12, 30), imageLink, 2100, inputStyle);
            if (GUI.Button(new Rect(area.x + 6, area.y + 218, leftWidth - 12, 30), UI.TranslateColoredText("添加直链到收藏"), actionButtonStyle))
            {
                string url;
                if (EmojiMediaProtocol.TryImageUrl(imageLink, out url))
                {
                    imageLink = url;
                    if (!IsFavorite(url)) ToggleFavorite(new EmojiData { emojiName = mediaName, emojiUrl = url });
                    mediaStatus = "直链已收藏；在“我的收藏”中点击发送";
                }
                else mediaStatus = "请输入有效的 http/https 图片直链";
            }
            GUI.Label(new Rect(area.x + 6, area.y + 264, leftWidth - 12, 76), UI.TranslateColoredText("聊天输入框也可 Ctrl+V 粘贴图片。预览后上传并发送，自动加入收藏。"), guideBodyStyle);
            Rect previewRect = new Rect(area.x + leftWidth + 12, area.y, area.width - leftWidth - 24, 220);
            GUI.Box(previewRect, mediaPreview == null ? UI.TranslateColoredText("图片预览") : "", contentBoxStyle);
            if (mediaPreview != null)
            {
                UI.DrawImage(ref previewRect, mediaPreview, ScaleMode.ScaleToFit);
                if (previewRect.Contains(Event.current.mousePosition)) { hoveredTexture = mediaPreview; hoveredName = mediaName; }
            }
            float x = previewRect.x, width = previewRect.width;
            mediaName = GUI.TextField(new Rect(x, area.y + 230, width, 28), mediaName, 60, inputStyle);
            GUI.enabled = !uploading && mediaPreview != null;
            if (GUI.Button(new Rect(x, area.y + 268, width, 32), UI.TranslateColoredText(uploading ? "正在上传…" : "上传并发送"), actionButtonStyle)) StartCoroutine(UploadPreview());
            if (GUI.Button(new Rect(x, area.y + 310, width, 30), UI.TranslateColoredText("保存图片到本地"), actionButtonStyle))
            {
                try
                {
                    string directory = Path.Combine(EmojiUpload.DirectoryPath, "EmojiUploads");
                    Directory.CreateDirectory(directory);
                    File.WriteAllBytes(Path.Combine(directory, "emoji_" + DateTime.Now.ToString("yyyyMMdd_HHmmss_fff") + (mediaGif != null ? ".gif" : ".png")), mediaGif ?? mediaPreview.EncodeToPNG());
                    mediaStatus = "已保存到 YxMod/EmojiUploads";
                }
                catch (Exception e) { mediaStatus = "保存失败：" + e.Message; }
            }
            GUI.enabled = previousEnabled;
        }
        private IEnumerator UploadPreview()
        {
            byte[] bytes = null;
            try { bytes = mediaGif ?? EmojiUpload.Encode(mediaPreview); }
            catch (Exception e) { mediaStatus = e.Message; }
            if (bytes == null) yield break;
            uploading = true; mediaStatus = "正在上传并验证公开图片直链…";
            NetHost session = NetGame.instance != null ? NetGame.instance.local : null;
            NetHost server = NetGame.instance != null ? NetGame.instance.server : null;
            bool wasServer = NetGame.isServer;
            try
            {
                if (uploadedUrl == null)
                {
                    string error = null;
                    yield return EmojiUpload.SendShared(bytes, (u, e) => { uploadedUrl = u; error = e; });
                    if (error != null) { mediaStatus = error; yield break; }
                }
                if (NetGame.instance == null || NetGame.instance.local != session || NetGame.instance.server != server
                    || NetGame.isServer != wasServer || !NetGame.isNetStarted)
                { mediaStatus = "上传已完成；房间已改变，请重新点击发送"; yield break; }
                var emoji = new EmojiData { emojiName = mediaName, emojiUrl = uploadedUrl };
                if (!IsFavorite(uploadedUrl)) ToggleFavorite(emoji);
                SelectEmoji(emoji);
                mediaStatus = "图片已发送并加入收藏";
            }
            finally { uploading = false; }
        }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        [Obfuscation(Exclude = true, ApplyToMembers = true)]
        private struct OpenFileName
        {
            internal int size;
            internal IntPtr owner, instance;
            internal string filter, customFilter;
            internal int maxCustomFilter, filterIndex;
            internal IntPtr file;
            internal int maxFile;
            internal IntPtr fileTitle;
            internal int maxFileTitle;
            internal string initialDirectory, title;
            internal int flags;
            internal short fileOffset, fileExtension;
            internal string defaultExtension;
            internal IntPtr customData, hook;
            internal string template;
            internal IntPtr reserved;
            internal int reserved2, flagsEx;
        }
        [DllImport("comdlg32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetOpenFileName(ref OpenFileName dialog);
        private void PickImage()
        {
            IntPtr fileBuffer = Marshal.AllocHGlobal(32768 * 2);
            try
            {
                Marshal.WriteInt16(fileBuffer, 0);
                var dialog = new OpenFileName { size = Marshal.SizeOf(typeof(OpenFileName)), file = fileBuffer, maxFile = 32768,
                    filter = "图片 (PNG/JPG/GIF)\0*.png;*.jpg;*.jpeg;*.gif\0", title = "选择要上传的图片", flags = 0x00080000 | 0x00001000 | 0x00000800 | 0x00000008 };
                if (!GetOpenFileName(ref dialog)) return;
                string path = Marshal.PtrToStringUni(fileBuffer);
                if (new FileInfo(path).Length > 16 * 1024 * 1024) throw new ArgumentException("图片文件不能超过 16 MiB");
                PreviewBytes(File.ReadAllBytes(path), Path.GetFileNameWithoutExtension(path));
            }
            catch (Exception e) { mediaStatus = "打开图片失败：" + e.Message; }
            finally { Marshal.FreeHGlobal(fileBuffer); }
        }
    }
}
