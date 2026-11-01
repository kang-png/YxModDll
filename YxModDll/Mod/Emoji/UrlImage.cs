using System;
using System.Collections;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;

namespace YxModDll.Mod.Emoji
{
    [System.Reflection.Obfuscation(Exclude = true, Feature = "renaming,hidemethods", ApplyToMembers = true)]
    public class UrlImage : MonoBehaviour
    {
        private const long MaxPreviewSourceBytes = 16L * 1024L * 1024L;
        private const long MaxThumbnailBytes = 1024L * 1024L;
        private const int MaxPreviewPixelCount = 4 * 1024 * 1024;
        private const float PreviewFailureRetryDelay = 5f;
        private const int MaxPreviewFailureEntries = 128;

        private static readonly string picPath = Path.Combine(Path.GetDirectoryName(Application.dataPath), "YxMod", "Pic");
        private static readonly System.Collections.Generic.Dictionary<string, float> previewFailureRetryAt =
            new System.Collections.Generic.Dictionary<string, float>();

        public delegate void LoadPicCallback(Texture2D tex);

        private static Texture2D _placeholderTex;
        private static Texture2D _failTex;

        public static Texture2D GetPlaceholderTex()
        {
            const int size = 100;
            if (_placeholderTex == null)
            {
                _placeholderTex = new Texture2D(size, size, TextureFormat.RGBA32, false);
                Color[] whitePix = new Color[size * size];
                for (int i = 0; i < whitePix.Length; i++)
                {
                    whitePix[i] = Color.white;
                }

                _placeholderTex.SetPixels(whitePix);
                _placeholderTex.Apply();
                _placeholderTex.filterMode = FilterMode.Bilinear;
            }

            return _placeholderTex;
        }

        public static Texture2D GetFailTex()
        {
            const int size = 100;
            if (_failTex == null)
            {
                _failTex = new Texture2D(size, size, TextureFormat.RGBA32, false);
                Color gray = new Color(0.3f, 0.3f, 0.3f, 1f);
                Color[] grayPix = new Color[size * size];
                for (int i = 0; i < grayPix.Length; i++)
                {
                    grayPix[i] = gray;
                }

                _failTex.SetPixels(grayPix);
                _failTex.Apply();
                _failTex.filterMode = FilterMode.Bilinear;
            }

            return _failTex;
        }

        public class ImageMsgTag : MonoBehaviour
        {
            public string picUrl;
            public RawImage rawImage;
            public Texture2D loadedTex;
            public bool isDestroyed;
            internal EmojiAnimation animation;

            private void Update() { if (animation != null && rawImage != null && !rawImage.canvasRenderer.cull) animation.Update(); }

            private void OnDestroy()
            {
                isDestroyed = true;
                if (animation != null) { animation.Dispose(); animation = null; loadedTex = null; }
                else if (loadedTex != null)
                {
                    Destroy(loadedTex);
                    loadedTex = null;
                }
            }
        }

        internal static IEnumerator LoadMedia(string url, int maxSize, Action<Texture2D, EmojiAnimation> callback)
        {
            if (string.IsNullOrEmpty(url) || IsPreviewFailureCoolingDown(url)) { callback(null, null); yield break; }
            string path = Path.Combine(picPath, GetSafePicFileName(url));
            if (!File.Exists(path)) yield return DownloadFile(url, path);
            EmojiAnimation animation = null;
            bool failed = false;
            try
            {
                if (File.Exists(path) && new FileInfo(path).Length <= MaxPreviewSourceBytes)
                {
                    byte[] data = File.ReadAllBytes(path);
                    if (EmojiMediaProtocol.IsGif(data)) animation = new EmojiAnimation(data);
                }
            }
            catch (Exception e) { failed = true; MarkPreviewFailure(url); Debug.LogWarning("[YxMod Emoji] " + e.Message); }
            if (failed) { callback(null, null); yield break; }
            if (animation != null) { previewFailureRetryAt.Remove(url); callback(animation.Texture, animation); yield break; }
            Texture2D texture = null;
            if (maxSize <= 256) yield return LoadThumbnail(url, maxSize, value => texture = value);
            else
            {
                yield return LoadPic(url, value => texture = value);
                if (texture != null)
                {
                    Texture2D resized = ResizeToMaxSize(texture, maxSize);
                    if (resized != texture) Destroy(texture);
                    texture = resized;
                }
            }
            callback(texture, null);
        }

        public static IEnumerator LoadPic(string url, LoadPicCallback callback)
        {
            if (string.IsNullOrEmpty(url))
            {
                callback?.Invoke(null);
                yield break;
            }

            if (IsPreviewFailureCoolingDown(url))
            {
                callback?.Invoke(null);
                yield break;
            }

            string savePath = Path.Combine(picPath, GetSafePicFileName(url));
            Texture2D texture;
            if (TryLoadTexture(savePath, MaxPreviewSourceBytes, MaxPreviewPixelCount, out texture))
            {
                previewFailureRetryAt.Remove(url);
                callback?.Invoke(texture);
                yield break;
            }

            yield return DownloadFile(url, savePath);
            if (TryLoadTexture(savePath, MaxPreviewSourceBytes, MaxPreviewPixelCount, out texture))
            {
                previewFailureRetryAt.Remove(url);
                callback?.Invoke(texture);
                yield break;
            }

            MarkPreviewFailure(url);
            Debug.LogWarning("[YxMod Emoji] 图片下载或解析失败: " + url);
            callback?.Invoke(null);
        }

        public static IEnumerator LoadThumbnail(string url, int maxSize, LoadPicCallback callback)
        {
            if (string.IsNullOrEmpty(url))
            {
                callback?.Invoke(null);
                yield break;
            }

            maxSize = Mathf.Clamp(maxSize, 16, 256);
            string thumbnailPath = GetThumbnailPath(url, maxSize);
            Texture2D thumbnail;
            if (TryLoadTexture(thumbnailPath, MaxThumbnailBytes, maxSize * maxSize, out thumbnail))
            {
                previewFailureRetryAt.Remove(url);
                Texture2D resizedThumbnail = ResizeToMaxSize(thumbnail, maxSize);
                if (resizedThumbnail == null)
                {
                    Destroy(thumbnail);
                    MarkPreviewFailure(url);
                    callback?.Invoke(null);
                    yield break;
                }

                if (resizedThumbnail != thumbnail)
                {
                    Destroy(thumbnail);
                    thumbnail = resizedThumbnail;
                }

                callback?.Invoke(thumbnail);
                yield break;
            }

            Texture2D source = null;
            yield return LoadPic(url, texture => source = texture);
            if (source == null)
            {
                callback?.Invoke(null);
                yield break;
            }

            thumbnail = ResizeToMaxSize(source, maxSize);
            if (thumbnail == null)
            {
                Destroy(source);
                MarkPreviewFailure(url);
                callback?.Invoke(null);
                yield break;
            }

            if (thumbnail != source)
            {
                Destroy(source);
            }

            TrySaveThumbnail(thumbnailPath, thumbnail);
            previewFailureRetryAt.Remove(url);
            callback?.Invoke(thumbnail);
        }

        public static IEnumerator DownloadFile(string url, string savePath)
        {
            try
            {
                string directory = Path.GetDirectoryName(savePath);
                if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
                {
                    Directory.CreateDirectory(directory);
                }
            }
            catch (Exception ex)
            {
                Debug.LogError("[YxMod Emoji] 创建图片缓存目录失败: " + ex.Message);
                yield break;
            }

            using (UnityWebRequest webRequest = new UnityWebRequest(url, "GET"))
            {
                webRequest.downloadHandler = new DownloadHandlerFile(savePath);
                webRequest.timeout = 30;
                var download = webRequest.SendWebRequest();
                while (!download.isDone)
                {
                    if (webRequest.downloadedBytes > (ulong)MaxPreviewSourceBytes) { webRequest.Abort(); break; }
                    yield return null;
                }

                bool isError = webRequest.isNetworkError || webRequest.isHttpError;
                if (isError)
                {
                    TryDeleteFile(savePath);
                    Debug.LogError("[YxMod Emoji] 下载失败: " + webRequest.error + " URL=" + url);
                    yield break;
                }
            }
        }

        private static bool TryLoadTexture(string path, long maxBytes, int maxPixels, out Texture2D texture)
        {
            texture = null;
            Texture2D loaded = null;
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                return false;
            }

            try
            {
                FileInfo fileInfo = new FileInfo(path);
                if (fileInfo.Length <= 0 || fileInfo.Length > maxBytes)
                {
                    Debug.LogWarning("[YxMod Emoji] 跳过过大的图片预览: " + path);
                    return false;
                }

                byte[] imageData = File.ReadAllBytes(path);
                int encodedWidth;
                int encodedHeight;
                if (TryReadImageDimensions(imageData, out encodedWidth, out encodedHeight)
                    && IsTooLarge(encodedWidth, encodedHeight, maxPixels))
                {
                    Debug.LogWarning("[YxMod Emoji] 图片尺寸过大，跳过预览: " + path);
                    return false;
                }

                loaded = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (EmojiMediaProtocol.IsGif(imageData))
                {
                    Destroy(loaded); loaded = null;
                    using (var gif = new GifDecoder(imageData))
                    {
                        loaded = new Texture2D(gif.Width, gif.Height, TextureFormat.BGRA32, false);
                        loaded.LoadRawTextureData(gif.Pixels); loaded.Apply();
                    }
                }
                else if (!loaded.LoadImage(imageData))
                {
                    Destroy(loaded);
                    return false;
                }

                if (IsTooLarge(loaded.width, loaded.height, maxPixels))
                {
                    Destroy(loaded);
                    Debug.LogWarning("[YxMod Emoji] 图片解码后尺寸过大，跳过预览: " + path);
                    return false;
                }

                loaded.filterMode = FilterMode.Bilinear;
                texture = loaded;
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[YxMod Emoji] 读取图片缓存失败: " + ex.Message);
                if (loaded != null)
                {
                    Destroy(loaded);
                }

                return false;
            }
        }

        internal static Texture2D ResizeToMaxSize(Texture2D source, int maxSize)
        {
            if (source == null || (source.width <= maxSize && source.height <= maxSize))
            {
                return source;
            }

            float scale = Mathf.Min((float)maxSize / source.width, (float)maxSize / source.height);
            int targetWidth = Mathf.Max(1, Mathf.RoundToInt(source.width * scale));
            int targetHeight = Mathf.Max(1, Mathf.RoundToInt(source.height * scale));
            RenderTexture renderTexture = null;
            Texture2D result = null;
            RenderTexture previousActive = RenderTexture.active;
            bool previousSrgbWrite = GL.sRGBWrite;

            try
            {
                renderTexture = RenderTexture.GetTemporary(targetWidth, targetHeight, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                // Keep encoded image colors when resizing in the game's Linear color space.
                // IMGUI may enter this path with sRGB writes disabled.
                GL.sRGBWrite = QualitySettings.activeColorSpace == ColorSpace.Linear;
                Graphics.Blit(source, renderTexture);
                RenderTexture.active = renderTexture;
                result = new Texture2D(targetWidth, targetHeight, TextureFormat.RGBA32, false);
                result.ReadPixels(new Rect(0, 0, targetWidth, targetHeight), 0, 0);
                result.Apply();
                result.filterMode = FilterMode.Bilinear;
                return result;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[YxMod Emoji] 生成缩略图失败: " + ex.Message);
                if (result != null)
                {
                    Destroy(result);
                }

                return null;
            }
            finally
            {
                RenderTexture.active = previousActive;
                GL.sRGBWrite = previousSrgbWrite;
                if (renderTexture != null)
                {
                    RenderTexture.ReleaseTemporary(renderTexture);
                }
            }
        }

        private static void TrySaveThumbnail(string path, Texture2D thumbnail)
        {
            if (thumbnail == null)
            {
                return;
            }

            try
            {
                string directory = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                File.WriteAllBytes(path, thumbnail.EncodeToPNG());
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[YxMod Emoji] 保存缩略图失败: " + ex.Message);
            }
        }

        private static string GetThumbnailPath(string url, int maxSize)
        {
            string thumbnailDirectory = Path.Combine(picPath, "thumbnails");
            return Path.Combine(thumbnailDirectory, GetUrlHash(url) + "_" + maxSize + ".png");
        }

        public static string GetSafePicFileName(string url)
        {
            string ext = Path.GetExtension(url);
            if (string.IsNullOrEmpty(ext) || ext.Length > 5)
            {
                ext = ".png";
            }

            return GetUrlHash(url) + ext;
        }

        private static string GetUrlHash(string url)
        {
            using (MD5 md5 = MD5.Create())
            {
                byte[] hashBytes = md5.ComputeHash(Encoding.UTF8.GetBytes(url ?? string.Empty));
                StringBuilder builder = new StringBuilder(hashBytes.Length * 2);
                foreach (byte value in hashBytes)
                {
                    builder.Append(value.ToString("x2"));
                }

                return builder.ToString();
            }
        }

        private static bool IsTooLarge(int width, int height, int maxPixels)
        {
            return width <= 0 || height <= 0 || ((long)width * height) > maxPixels;
        }

        private static bool IsPreviewFailureCoolingDown(string url)
        {
            float retryAt;
            return previewFailureRetryAt.TryGetValue(url, out retryAt) && Time.unscaledTime < retryAt;
        }

        private static void MarkPreviewFailure(string url)
        {
            if (previewFailureRetryAt.Count >= MaxPreviewFailureEntries)
            {
                previewFailureRetryAt.Clear();
            }

            previewFailureRetryAt[url] = Time.unscaledTime + PreviewFailureRetryDelay;
        }

        internal static bool TryReadImageDimensions(byte[] data, out int width, out int height)
        {
            width = 0;
            height = 0;
            if (data == null || data.Length < 10)
            {
                return false;
            }

            if (data.Length >= 24
                && data[0] == 137 && data[1] == 80 && data[2] == 78 && data[3] == 71
                && data[4] == 13 && data[5] == 10 && data[6] == 26 && data[7] == 10)
            {
                width = ReadBigEndianInt32(data, 16);
                height = ReadBigEndianInt32(data, 20);
                return width > 0 && height > 0;
            }

            if (data.Length >= 10
                && data[0] == 'G' && data[1] == 'I' && data[2] == 'F')
            {
                width = data[6] | (data[7] << 8);
                height = data[8] | (data[9] << 8);
                return width > 0 && height > 0;
            }

            return TryReadJpegDimensions(data, out width, out height);
        }

        private static bool TryReadJpegDimensions(byte[] data, out int width, out int height)
        {
            width = 0;
            height = 0;
            if (data.Length < 4 || data[0] != 0xff || data[1] != 0xd8)
            {
                return false;
            }

            int index = 2;
            while (index + 3 < data.Length)
            {
                if (data[index] != 0xff)
                {
                    index++;
                    continue;
                }

                while (index < data.Length && data[index] == 0xff)
                {
                    index++;
                }

                if (index >= data.Length)
                {
                    break;
                }

                byte marker = data[index++];
                if (marker == 0xd8 || marker == 0xd9)
                {
                    continue;
                }

                if (index + 1 >= data.Length)
                {
                    break;
                }

                int segmentLength = (data[index] << 8) | data[index + 1];
                if (segmentLength < 2 || index + segmentLength > data.Length)
                {
                    break;
                }

                bool isStartOfFrame = marker >= 0xc0 && marker <= 0xcf
                    && marker != 0xc4 && marker != 0xc8 && marker != 0xcc;
                int dataStart = index + 2;
                if (isStartOfFrame && dataStart + 4 < data.Length)
                {
                    height = (data[dataStart + 1] << 8) | data[dataStart + 2];
                    width = (data[dataStart + 3] << 8) | data[dataStart + 4];
                    return width > 0 && height > 0;
                }

                index += segmentLength;
            }

            return false;
        }

        private static int ReadBigEndianInt32(byte[] data, int offset)
        {
            return (data[offset] << 24)
                | (data[offset + 1] << 16)
                | (data[offset + 2] << 8)
                | data[offset + 3];
        }

        private static void TryDeleteFile(string path)
        {
            try
            {
                if (!string.IsNullOrEmpty(path) && File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            catch
            {
                // 缓存清理失败不影响下一次读取。
            }
        }
    }
}
