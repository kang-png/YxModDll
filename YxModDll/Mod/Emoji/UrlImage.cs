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
    public class UrlImage : MonoBehaviour
    {
        private static string picPath = Path.Combine(Path.GetDirectoryName(Application.dataPath), "YxMod", "Pic");
        public delegate void LoadPicCallback(Texture2D tex);


        // 图片消息占位白图
        private static Texture2D _placeholderTex;
        // 加载失败占位图
        private static Texture2D _failTex;


        public static Texture2D GetPlaceholderTex()
        {
            int size = 100;
            if (_placeholderTex == null)
            {
                _placeholderTex = new Texture2D(size, size, TextureFormat.RGBA32, false);
                Color[] whitePix = new Color[size * size];
                for (int i = 0; i < whitePix.Length; i++) whitePix[i] = Color.white;
                _placeholderTex.SetPixels(whitePix);
                _placeholderTex.Apply();
                _placeholderTex.filterMode = FilterMode.Bilinear;
            }
            return _placeholderTex;
        }

        /// <summary>
        /// 获取加载失败灰色贴图（可选）
        /// </summary>
        public static Texture2D GetFailTex()
        {
            int size = 100;
            if (_failTex == null)
            {
                _failTex = new Texture2D(size, size, TextureFormat.RGBA32, false);
                Color gray = new Color(0.3f, 0.3f, 0.3f, 1f);
                Color[] grayPix = new Color[size * size];
                for (int i = 0; i < grayPix.Length; i++) grayPix[i] = gray;
                _failTex.SetPixels(grayPix);
                _failTex.Apply();
                _failTex.filterMode = FilterMode.Bilinear;
            }
            return _failTex;
        }
        /// <summary>
        /// 绑定图片消息条目与图片URL，用于加载完成后替换贴图
        /// </summary>
        public class ImageMsgTag : MonoBehaviour
        {
            public string picUrl;
            public RawImage rawImage;
            // 缓存加载出来的纹理，用于销毁
            public Texture2D loadedTex;

            public bool isDestroyed;

            private void OnDestroy()
            {
                isDestroyed = true;
                // 物体销毁时释放贴图
                if (loadedTex != null)
                {
                    Destroy(loadedTex);
                    loadedTex = null;
                }
            }
        }



        public static IEnumerator LoadPic(string url, LoadPicCallback callback)
        {
            Texture2D texResult = null;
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

                isError = webRequest.isNetworkError || webRequest.isHttpError;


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

        /// <summary>
        /// 将URL转成合法本地文件名（MD5哈希，无非法字符、长度统一）
        /// </summary>
        public static string GetSafePicFileName(string url)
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
    }
}
