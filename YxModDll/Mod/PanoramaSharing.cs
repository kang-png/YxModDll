using System;
using System.Collections;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEngine;
using YxModDll.Mod.Emoji;

namespace YxModDll.Mod
{
    [Serializable, Obfuscation(Exclude = true, ApplyToMembers = true)]
    internal sealed class PanoramaShareRecord
    {
        public string imageUrl;
        public long sourceLength;
        public long sourceModifiedTicks;
    }

    internal partial class PanoramaScreenshot
    {
        private bool uploadingShare;
        private static string shareStatus = "";
        private static string shareFileKey;
        private static PanoramaShareRecord selectedShare;

        private static PanoramaShareRecord GetShareRecord(FileInfo file)
        {
            string key = file.FullName + "|" + file.Length + "|" + file.LastWriteTimeUtc.Ticks;
            if (shareFileKey == key) return selectedShare;
            shareFileKey = key; selectedShare = null;
            string sidecar = file.FullName + ".share.json";
            if (!File.Exists(sidecar)) return null;
            try
            {
                var record = JsonUtility.FromJson<PanoramaShareRecord>(File.ReadAllText(sidecar, Encoding.UTF8));
                string url;
                if (record != null && record.sourceLength == file.Length && record.sourceModifiedTicks == file.LastWriteTimeUtc.Ticks
                    && EmojiMediaProtocol.TryImageUrl(record.imageUrl, out url)) selectedShare = record;
            }
            catch (Exception) { shareStatus = "分享记录读取失败，可重新上传。"; }
            return selectedShare;
        }

        private static void DrawSharingUI(FileInfo file)
        {
            PanoramaShareRecord record = GetShareRecord(file);
            bool previous = GUI.enabled;
            GUI.enabled = previous && instance != null && !instance.uploadingShare;
            GUILayout.BeginHorizontal();
            UI.CreatAnNiu(instance != null && instance.uploadingShare ? "正在上传…" : "上传分享", false, () => RequestShare(file));
            GUI.enabled = GUI.enabled && record != null;
            UI.CreatAnNiu("复制链接", false, () =>
            {
                GUIUtility.systemCopyBuffer = EmojiUpload.PanoramaViewerUrl(record.imageUrl);
                shareStatus = "全景分享链接已复制";
            });
            UI.CreatAnNiu("打开预览", false, () => Application.OpenURL(EmojiUpload.PanoramaViewerUrl(record.imageUrl)));
            GUILayout.EndHorizontal();
            GUI.enabled = previous;
            if (!string.IsNullOrEmpty(shareStatus)) GUILayout.Label(shareStatus, UI.SetLabelStyle_JuZhong());
        }

        private static void RequestShare(FileInfo file)
        {
            if (instance == null || instance.uploadingShare) return;
            instance.StartCoroutine(instance.UploadShare(file));
        }

        private IEnumerator UploadShare(FileInfo file)
        {
            byte[] bytes = null;
            long sourceLength = 0, sourceModifiedTicks = 0;
            try
            {
                file.Refresh();
                if (!file.Exists) throw new IOException("全景图文件已不存在，请刷新列表");
                if (file.Length > EmojiUpload.MaxPanoramaBytes) throw new IOException("全景图超过 32 MiB，请降低截图清晰度后重试");
                sourceLength = file.Length; sourceModifiedTicks = file.LastWriteTimeUtc.Ticks;
                bytes = File.ReadAllBytes(file.FullName);
            }
            catch (Exception e) { shareStatus = e.Message; }
            if (bytes == null) yield break;
            uploadingShare = true; shareStatus = "正在上传全景图：" + file.Name;
            try
            {
                string url = null, error = null;
                yield return EmojiUpload.SendPanorama(bytes, (u, e) => { url = u; error = e; });
                if (error != null) { shareStatus = error; yield break; }
                var record = new PanoramaShareRecord { imageUrl = url, sourceLength = sourceLength, sourceModifiedTicks = sourceModifiedTicks };
                try
                {
                    File.WriteAllText(file.FullName + ".share.json", JsonUtility.ToJson(record, true), new UTF8Encoding(false));
                    shareFileKey = null;
                    GUIUtility.systemCopyBuffer = EmojiUpload.PanoramaViewerUrl(url);
                    shareStatus = "已上传，360°分享链接已复制";
                }
                catch (Exception e) { shareStatus = "已上传，但保存分享记录失败：" + e.Message; }
            }
            finally { uploadingShare = false; }
        }
    }
}
