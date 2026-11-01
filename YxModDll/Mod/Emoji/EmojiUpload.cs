using System;
using System.Collections;
using System.IO;
using System.Reflection;
using UnityEngine;
using UnityEngine.Networking;

namespace YxModDll.Mod.Emoji
{
    [Obfuscation(Exclude = true, Feature = "renaming,hidemethods", ApplyToMembers = true)]
    internal static class EmojiUpload
    {
        internal const string SharedEndpoint = "https://download.mc1.top/api/emoji/upload";
        internal const string PanoramaEndpoint = "https://download.mc1.top/api/panorama/upload";
        internal const int MaxPanoramaBytes = 32 * 1024 * 1024;
        internal static string DirectoryPath { get { return Path.Combine(Path.GetDirectoryName(Application.dataPath), "YxMod"); } }
        [Serializable, Obfuscation(Exclude = true, ApplyToMembers = true)]
        private sealed class UploadReply { public string url; public string sha256; public string error; }

        internal static IEnumerator SendShared(byte[] bytes, Action<string, string> complete)
        {
            if (!EmojiMediaProtocol.ValidPng(bytes) && !EmojiMediaProtocol.ValidGif(bytes)) { complete(null, "上传图片无效"); yield break; }
            yield return SendImage(bytes, false, complete);
        }

        internal static IEnumerator SendPanorama(byte[] bytes, Action<string, string> complete)
        {
            int width, height;
            if (bytes == null || bytes.Length > MaxPanoramaBytes || bytes.Length < 24 || bytes[0] != 137
                || !UrlImage.TryReadImageDimensions(bytes, out width, out height)
                || width != height * 2 || width > 8192 || height > 4096)
            { complete(null, "请选择 2:1 的 PNG 全景图（最大 8192×4096、32 MiB）"); yield break; }
            yield return SendImage(bytes, true, complete);
        }

        internal static string PanoramaViewerUrl(string imageUrl)
        {
            return "https://yxmod.cc/panorama.html?img=" + Uri.EscapeDataString(
                "https://download.mc1.top/api/panorama/image/" + Path.GetFileName(new Uri(imageUrl).AbsolutePath));
        }

        private static IEnumerator SendImage(byte[] bytes, bool panorama, Action<string, string> complete)
        {
            bool gif = !panorama && EmojiMediaProtocol.IsGif(bytes);
            int maxBytes = panorama ? MaxPanoramaBytes : gif ? EmojiMediaProtocol.MaxGifBytes : EmojiMediaProtocol.MaxBytes;
            UploadReply result = null;
            using (var request = new UnityWebRequest(panorama ? PanoramaEndpoint : SharedEndpoint, "POST"))
            {
                request.uploadHandler = new UploadHandlerRaw(bytes);
                request.downloadHandler = new DownloadHandlerBuffer();
                request.SetRequestHeader("Content-Type", gif ? "image/gif" : "image/png");
                request.timeout = panorama ? 180 : 60; request.redirectLimit = 0;
                yield return request.SendWebRequest();
                if (request.isNetworkError || request.isHttpError)
                { complete(null, "图床上传失败（HTTP " + request.responseCode + "），请稍后重试"); yield break; }
                try { result = JsonUtility.FromJson<UploadReply>(request.downloadHandler.text); }
                catch (Exception) { }
            }
            string url;
            if (result == null || !EmojiMediaProtocol.TryImageUrl(result.url, out url) || result.sha256 == null || result.sha256.Length != 64)
            { complete(null, "图床返回的图片信息无效"); yield break; }
            using (var verify = UnityWebRequest.Get(url))
            {
                verify.timeout = panorama ? 60 : 20;
                yield return verify.SendWebRequest();
                if (verify.isNetworkError || verify.isHttpError || verify.downloadHandler.data.Length > maxBytes
                    || EmojiMediaProtocol.Hash(verify.downloadHandler.data) != result.sha256)
                { complete(null, "图片直链暂不可用，预览已保留，可重新上传"); yield break; }
            }
            complete(url, null);
        }

        internal static Texture2D Prepare(byte[] source)
        {
            int width, height;
            if (source == null || source.Length > 16 * 1024 * 1024
                || !UrlImage.TryReadImageDimensions(source, out width, out height)
                || (long)width * height > 16 * 1024 * 1024 || width > 8192 || height > 8192
                || (source[0] != 137 && !(source[0] == 255 && source[1] == 216)))
                throw new ArgumentException("请选择 PNG/JPG 图片（文件 ≤16 MiB，像素 ≤1600 万）");
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!texture.LoadImage(source)) { UnityEngine.Object.Destroy(texture); throw new ArgumentException("图片无法解码"); }
            Texture2D resized = UrlImage.ResizeToMaxSize(texture, 512);
            if (resized != texture) UnityEngine.Object.Destroy(texture);
            if (resized == null) throw new InvalidOperationException("图片缩放失败");
            return resized;
        }

        internal static byte[] Encode(Texture2D texture)
        {
            byte[] bytes = texture.EncodeToPNG();
            if (bytes.Length <= EmojiMediaProtocol.MaxBytes) return bytes;
            Texture2D smaller = UrlImage.ResizeToMaxSize(texture, 256);
            try { bytes = smaller.EncodeToPNG(); }
            finally { if (smaller != texture) UnityEngine.Object.Destroy(smaller); }
            if (bytes.Length > EmojiMediaProtocol.MaxBytes) throw new ArgumentException("压缩后图片仍超过 256 KiB，请选择较小图片");
            return bytes;
        }

    }
}
