using Multiplayer;
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.Networking;
using YxModDll.Mod.Features;

namespace YxModDll.Mod
{
    internal class PanoramaScreenshot : MonoBehaviour
    {
        private const int DefaultFaceSize = 1024;
        private const int MinFaceSize = 512;
        private const int MaxFaceSize = 2048;
        private const int FaceSizeStep = 512;
        private const string FaceSizePrefsKey = "panoramaFaceSize";
        private const string HotkeyPrefsKey = "panoramaHotkeyEnabled";
        private const string ScdnUploadUrl = "https://img.scdn.io/api/v1.php";
        private const string ScdnCdnDomain = "edgeoneimg.cdn1.vip";
        private const string PreviewPageUrl = "https://yxmod.cc/panorama.html?src=";
        private const int MaxListedFiles = 30;
        private const int UploadMaxLongSide = 4096;
        private const int UploadJpegQuality = 88;

        public static int faceSize = DefaultFaceSize;
        public static bool hotkeyEnabled = true;

        private static PanoramaScreenshot instance;
        private bool capturing;
        private bool uploading;
        private static FileInfo[] cachedFiles;
        private static int selectedFileIndex;
        private static string lastUploadStatus = "未上传";
        private static string lastUploadedUrl = "";
        private static string lastPreviewUrl = "";
        private static bool fileCacheDirty = true;

        private static readonly Vector3[] FaceForwards =
        {
            Vector3.forward,
            Vector3.right,
            Vector3.back,
            Vector3.left,
            Vector3.up,
            Vector3.down
        };

        private static readonly Vector3[] FaceUps =
        {
            Vector3.up,
            Vector3.up,
            Vector3.up,
            Vector3.up,
            Vector3.back,
            Vector3.forward
        };

        private static readonly Vector3[] FaceRights =
        {
            Vector3.right,
            Vector3.back,
            Vector3.left,
            Vector3.forward,
            Vector3.right,
            Vector3.right
        };

        private void Awake()
        {
            instance = this;
            LoadSettings();
        }

        private void OnDestroy()
        {
            if (instance == this)
            {
                instance = null;
            }
        }

        private void Update()
        {
            if (!hotkeyEnabled || capturing || NetChat.typing || Shell.visible)
            {
                return;
            }

            if (Input.GetKeyDown(KeyCode.F9))
            {
                RequestCapture();
            }
        }

        public static void LoadSettings()
        {
            faceSize = NormalizeFaceSize(PlayerPrefs.GetInt(FaceSizePrefsKey, DefaultFaceSize));
            hotkeyEnabled = PlayerPrefs.GetInt(HotkeyPrefsKey, 1) > 0;
        }

        public static void SaveFaceSize()
        {
            faceSize = NormalizeFaceSize(faceSize);
            PlayerPrefs.SetInt(FaceSizePrefsKey, faceSize);
            PlayerPrefs.Save();
        }

        public static void SaveHotkeyEnabled()
        {
            PlayerPrefs.SetInt(HotkeyPrefsKey, hotkeyEnabled ? 1 : 0);
            PlayerPrefs.Save();
        }

        public static void RequestCapture()
        {
            if (instance == null)
            {
                Notify("全景截图组件未初始化");
                return;
            }

            instance.CaptureNow();
        }

        public static void DrawManagementUI()
        {
            GUILayout.Label(ColorfulSpeek.colorshows(UI.TranslateButtonText("全景图管理")), UI.SetLabelStyle_JuZhong());
            GUILayout.Label("本地目录: " + GetSaveFolder(), UI.SetLabelStyle_JuZhong());

            GUILayout.BeginHorizontal();
            UI.CreatAnNiu("立即截全景图", false, RequestCapture, "按当前摄像机位置生成一张360度全景图。F8自由视角下会使用自由摄像机。");
            UI.CreatAnNiu("刷新列表", false, RefreshFileCache);
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            UI.CreatAnNiu_AnXia("F9全景截图", ref hotkeyEnabled, false, SaveHotkeyEnabled, "开启后，在游戏中按F9可直接生成全景截图。");
            UI.CreatShuZhi("全景清晰度", ref faceSize, MinFaceSize, MaxFaceSize, FaceSizeStep, SaveFaceSize, yuan: DefaultFaceSize);
            GUILayout.EndHorizontal();
            faceSize = NormalizeFaceSize(faceSize);
            GUILayout.Label($"当前输出: {faceSize * 4}x{faceSize * 2}。2048档会占用较高内存，地图很大或皮肤很多时建议用1024/1536。", UI.SetLabelStyle_JuZhong());

            GUILayout.Space(5);
            UI.CreatFenGeXian();
            GUILayout.Space(5);

            FileInfo[] files = GetCachedFiles();
            GUILayout.Label($"已找到 {files.Length} 张全景图（最多显示最新 {MaxListedFiles} 张）", UI.SetLabelStyle_JuZhong());

            if (files.Length == 0)
            {
                GUILayout.Label("还没有全景图。先按F8摆自由视角，再按F9截图。", UI.SetLabelStyle_JuZhong());
                return;
            }

            selectedFileIndex = Mathf.Clamp(selectedFileIndex, 0, files.Length - 1);

            for (int i = 0; i < files.Length; i++)
            {
                FileInfo file = files[i];
                bool selected = i == selectedFileIndex;
                GUILayout.BeginHorizontal();
                UI.CreatAnNiu_AnXia(selected ? "已选" : "选择", ref selected, false, () =>
                {
                    selectedFileIndex = i;
                });
                GUILayout.Label($"{file.Name}  {FormatBytes(file.Length)}", UI.SetLabelStyle_JuZhong(), GUILayout.ExpandWidth(true));
                GUILayout.EndHorizontal();
            }

            FileInfo selectedFile = files[selectedFileIndex];
            GUILayout.Space(5);
            UI.CreatFenGeXian();
            GUILayout.Space(5);
            GUILayout.Label("当前选择: " + selectedFile.Name, UI.SetLabelStyle_JuZhong());
            GUILayout.Label("上传状态: " + lastUploadStatus, UI.SetLabelStyle_JuZhong());

            GUILayout.BeginHorizontal();
            bool isUploading = instance != null && instance.uploading;
            UI.CreatAnNiu(isUploading ? "上传中..." : "上传到国内图床", false, UploadSelectedFile);
            UI.CreatAnNiu("复制预览链接", false, CopyLastPreviewUrl);
            UI.CreatAnNiu("打开预览", false, OpenLastPreviewUrl);
            GUILayout.EndHorizontal();

            if (!string.IsNullOrEmpty(lastPreviewUrl))
            {
                GUILayout.Label(lastPreviewUrl, UI.SetLabelStyle_JuZhong());
            }

            GUILayout.Label("说明：上传使用 img.scdn.io 国内CDN域名；本地保留高清PNG，分享时会自动压缩为JPG。该图床长期无人访问会清理，不建议上传隐私图片。", UI.SetLabelStyle_JuZhong());
        }

        private static int NormalizeFaceSize(int value)
        {
            value = Mathf.Clamp(value, MinFaceSize, MaxFaceSize);
            return Mathf.Max(MinFaceSize, Mathf.RoundToInt(value / (float)FaceSizeStep) * FaceSizeStep);
        }

        private void CaptureNow()
        {
            if (capturing)
            {
                Notify("全景截图正在生成中");
                return;
            }

            capturing = true;

            try
            {
                Camera sourceCamera = GetSourceCamera();
                if (sourceCamera == null)
                {
                    Notify("未找到可用摄像机，无法截图");
                    return;
                }

                int size = NormalizeFaceSize(faceSize);
                int outputWidth = size * 4;
                int outputHeight = size * 2;

                Notify($"开始生成全景截图 {outputWidth}x{outputHeight}");

                Color32[][] facePixels = CaptureCubeFaces(sourceCamera, size);
                Texture2D panorama = BuildEquirectangularTexture(facePixels, size, outputWidth, outputHeight);
                string path = SavePanorama(panorama);

                UnityEngine.Object.Destroy(panorama);
                fileCacheDirty = true;
                Notify("全景截图已保存: " + path);
            }
            catch (Exception ex)
            {
                UnityEngine.Debug.LogWarning("[YxMod] 全景截图失败: " + ex);
                Notify("全景截图失败: " + ex.Message);
            }
            finally
            {
                capturing = false;
            }
        }

        private static Camera GetSourceCamera()
        {
            try
            {
                Camera camera = FeatureManager.MainCamera;
                if (camera != null)
                {
                    return camera;
                }
            }
            catch
            {
            }

            if (Camera.main != null)
            {
                return Camera.main;
            }

            Camera[] cameras = UnityEngine.Object.FindObjectsOfType<Camera>();
            for (int i = 0; i < cameras.Length; i++)
            {
                Camera camera = cameras[i];
                if (camera != null && camera.enabled && camera.gameObject.activeInHierarchy)
                {
                    return camera;
                }
            }

            return cameras.Length > 0 ? cameras[0] : null;
        }

        private static Color32[][] CaptureCubeFaces(Camera camera, int size)
        {
            Color32[][] facePixels = new Color32[FaceForwards.Length][];
            RenderTexture previousActive = RenderTexture.active;
            RenderTexture previousTargetTexture = camera.targetTexture;
            Quaternion previousRotation = camera.transform.rotation;
            float previousFieldOfView = camera.fieldOfView;
            float previousAspect = camera.aspect;
            RenderTexture renderTexture = null;

            try
            {
                renderTexture = RenderTexture.GetTemporary(size, size, 24, RenderTextureFormat.ARGB32);
                camera.targetTexture = renderTexture;
                camera.fieldOfView = 90f;
                camera.aspect = 1f;

                for (int i = 0; i < FaceForwards.Length; i++)
                {
                    camera.transform.rotation = Quaternion.LookRotation(FaceForwards[i], FaceUps[i]);
                    camera.Render();

                    RenderTexture.active = renderTexture;
                    Texture2D faceTexture = new Texture2D(size, size, TextureFormat.RGB24, false);
                    faceTexture.ReadPixels(new Rect(0, 0, size, size), 0, 0);
                    faceTexture.Apply(false);
                    facePixels[i] = faceTexture.GetPixels32();
                    UnityEngine.Object.Destroy(faceTexture);
                }
            }
            finally
            {
                camera.targetTexture = previousTargetTexture;
                camera.transform.rotation = previousRotation;
                camera.fieldOfView = previousFieldOfView;
                camera.aspect = previousAspect;
                RenderTexture.active = previousActive;

                if (renderTexture != null)
                {
                    RenderTexture.ReleaseTemporary(renderTexture);
                }
            }

            return facePixels;
        }

        private static Texture2D BuildEquirectangularTexture(Color32[][] facePixels, int faceSize, int width, int height)
        {
            Color32[] panoramaPixels = new Color32[width * height];

            for (int y = 0; y < height; y++)
            {
                float latitude = ((y + 0.5f) / height - 0.5f) * Mathf.PI;
                float sinLatitude = Mathf.Sin(latitude);
                float cosLatitude = Mathf.Cos(latitude);

                for (int x = 0; x < width; x++)
                {
                    float longitude = ((x + 0.5f) / width - 0.5f) * Mathf.PI * 2f;
                    Vector3 direction = new Vector3(
                        Mathf.Sin(longitude) * cosLatitude,
                        sinLatitude,
                        Mathf.Cos(longitude) * cosLatitude);

                    panoramaPixels[y * width + x] = SampleCube(facePixels, faceSize, direction);
                }
            }

            Texture2D panorama = new Texture2D(width, height, TextureFormat.RGB24, false);
            panorama.SetPixels32(panoramaPixels);
            panorama.Apply(false);
            return panorama;
        }

        private static Color32 SampleCube(Color32[][] facePixels, int faceSize, Vector3 direction)
        {
            int faceIndex = SelectFace(direction);
            float forwardDot = Vector3.Dot(direction, FaceForwards[faceIndex]);
            if (forwardDot <= 0.0001f)
            {
                return new Color32(0, 0, 0, 255);
            }

            float u = (Vector3.Dot(direction, FaceRights[faceIndex]) / forwardDot + 1f) * 0.5f;
            float v = (Vector3.Dot(direction, FaceUps[faceIndex]) / forwardDot + 1f) * 0.5f;
            int px = Mathf.Clamp(Mathf.RoundToInt(u * (faceSize - 1)), 0, faceSize - 1);
            int py = Mathf.Clamp(Mathf.RoundToInt(v * (faceSize - 1)), 0, faceSize - 1);

            return facePixels[faceIndex][py * faceSize + px];
        }

        private static int SelectFace(Vector3 direction)
        {
            float absX = Mathf.Abs(direction.x);
            float absY = Mathf.Abs(direction.y);
            float absZ = Mathf.Abs(direction.z);

            if (absY >= absX && absY >= absZ)
            {
                return direction.y >= 0f ? 4 : 5;
            }

            if (absX >= absZ)
            {
                return direction.x >= 0f ? 1 : 3;
            }

            return direction.z >= 0f ? 0 : 2;
        }

        private static string SavePanorama(Texture2D panorama)
        {
            string folder = GetSaveFolder();
            Directory.CreateDirectory(folder);

            string fileName = "panorama_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".png";
            string path = Path.Combine(folder, fileName);
            File.WriteAllBytes(path, panorama.EncodeToPNG());
            return path;
        }

        public static string GetSaveFolder()
        {
            try
            {
                string gameRoot = Path.GetDirectoryName(Application.dataPath);
                if (!string.IsNullOrEmpty(gameRoot))
                {
                    return Path.Combine(gameRoot, "YxMod全景截图");
                }
            }
            catch
            {
            }

            return Path.Combine(Environment.CurrentDirectory, "YxMod全景截图");
        }

        private static FileInfo[] GetCachedFiles()
        {
            if (cachedFiles == null || fileCacheDirty)
            {
                RefreshFileCache();
            }

            return cachedFiles ?? Array.Empty<FileInfo>();
        }

        private static void RefreshFileCache()
        {
            try
            {
                string folder = GetSaveFolder();
                if (!Directory.Exists(folder))
                {
                    cachedFiles = Array.Empty<FileInfo>();
                    selectedFileIndex = 0;
                    fileCacheDirty = false;
                    return;
                }

                cachedFiles = Directory.GetFiles(folder, "*.png")
                    .Select(path => new FileInfo(path))
                    .Where(file => file.Exists)
                    .OrderByDescending(file => file.LastWriteTime)
                    .Take(MaxListedFiles)
                    .ToArray();

                selectedFileIndex = Mathf.Clamp(selectedFileIndex, 0, Mathf.Max(0, cachedFiles.Length - 1));
                fileCacheDirty = false;
            }
            catch (Exception ex)
            {
                cachedFiles = Array.Empty<FileInfo>();
                fileCacheDirty = false;
                lastUploadStatus = "刷新失败: " + ex.Message;
            }
        }

        private static void UploadSelectedFile()
        {
            if (instance == null)
            {
                Notify("全景截图组件未初始化");
                return;
            }

            if (instance.uploading)
            {
                Notify("全景图正在上传中");
                return;
            }

            FileInfo[] files = GetCachedFiles();
            if (files.Length == 0)
            {
                Notify("没有可上传的全景图");
                return;
            }

            selectedFileIndex = Mathf.Clamp(selectedFileIndex, 0, files.Length - 1);
            instance.StartCoroutine(instance.UploadFileCoroutine(files[selectedFileIndex].FullName));
        }

        private IEnumerator UploadFileCoroutine(string path)
        {
            uploading = true;
            lastUploadStatus = "正在压缩并上传...";
            Notify("正在上传全景图到国内图床");

            byte[] bytes;
            string uploadFileName;
            string uploadMime;
            string uploadNote;
            try
            {
                bytes = PrepareUploadBytes(path, out uploadFileName, out uploadMime, out uploadNote);
            }
            catch (Exception ex)
            {
                uploading = false;
                lastUploadStatus = "读取/压缩失败: " + ex.Message;
                Notify(lastUploadStatus);
                yield break;
            }

            WWWForm form = new WWWForm();
            form.AddField("cdn_domain", ScdnCdnDomain);
            form.AddField("outputFormat", "jpg");
            form.AddBinaryData("image", bytes, uploadFileName, uploadMime);
            lastUploadStatus = "正在上传: " + uploadNote;

            using (UnityWebRequest request = UnityWebRequest.Post(ScdnUploadUrl, form))
            {
                request.timeout = 90;
                yield return request.SendWebRequest();

                uploading = false;

                if (IsRequestError(request))
                {
                    lastUploadStatus = "上传失败: " + request.error;
                    Notify(lastUploadStatus);
                    yield break;
                }

                string responseText = (request.downloadHandler != null ? request.downloadHandler.text : "").Trim();
                string uploadedUrl = ExtractUploadedUrl(responseText);
                if (!IsHttpUrl(uploadedUrl))
                {
                    lastUploadStatus = "上传失败: 返回异常 " + TrimForStatus(responseText);
                    Notify(lastUploadStatus);
                    yield break;
                }

                lastUploadedUrl = uploadedUrl;
                lastPreviewUrl = PreviewPageUrl + UnityWebRequest.EscapeURL(uploadedUrl);
                GUIUtility.systemCopyBuffer = lastPreviewUrl;
                lastUploadStatus = "上传成功，预览链接已复制";
                Notify(lastUploadStatus);
            }
        }

        private static byte[] PrepareUploadBytes(string path, out string fileName, out string mime, out string note)
        {
            byte[] originalBytes = File.ReadAllBytes(path);
            Texture2D source = null;
            Texture2D uploadTexture = null;

            try
            {
                source = new Texture2D(2, 2, TextureFormat.RGB24, false);
                if (!source.LoadImage(originalBytes))
                {
                    throw new InvalidOperationException("图片解码失败");
                }

                uploadTexture = source;
                if (Mathf.Max(source.width, source.height) > UploadMaxLongSide)
                {
                    float scale = UploadMaxLongSide / (float)Mathf.Max(source.width, source.height);
                    int targetWidth = Mathf.Max(1, Mathf.RoundToInt(source.width * scale));
                    int targetHeight = Mathf.Max(1, Mathf.RoundToInt(source.height * scale));
                    uploadTexture = ResizeTextureNearest(source, targetWidth, targetHeight);
                    note = $"分享图已压缩到 {targetWidth}x{targetHeight}";
                }
                else
                {
                    note = $"分享图 {source.width}x{source.height}";
                }

                byte[] jpgBytes = uploadTexture.EncodeToJPG(UploadJpegQuality);
                if (jpgBytes == null || jpgBytes.Length == 0)
                {
                    throw new InvalidOperationException("JPG编码失败");
                }

                fileName = Path.GetFileNameWithoutExtension(path) + "_share.jpg";
                mime = "image/jpeg";
                note += "，" + FormatBytes(jpgBytes.Length);
                return jpgBytes;
            }
            finally
            {
                if (uploadTexture != null && uploadTexture != source)
                {
                    UnityEngine.Object.Destroy(uploadTexture);
                }

                if (source != null)
                {
                    UnityEngine.Object.Destroy(source);
                }
            }
        }

        private static Texture2D ResizeTextureNearest(Texture2D source, int width, int height)
        {
            Color32[] sourcePixels = source.GetPixels32();
            Color32[] targetPixels = new Color32[width * height];

            for (int y = 0; y < height; y++)
            {
                int sourceY = Mathf.Min(source.height - 1, y * source.height / height);
                int targetRow = y * width;
                int sourceRow = sourceY * source.width;

                for (int x = 0; x < width; x++)
                {
                    int sourceX = Mathf.Min(source.width - 1, x * source.width / width);
                    targetPixels[targetRow + x] = sourcePixels[sourceRow + sourceX];
                }
            }

            Texture2D target = new Texture2D(width, height, TextureFormat.RGB24, false);
            target.SetPixels32(targetPixels);
            target.Apply(false);
            return target;
        }

        private static void CopyLastPreviewUrl()
        {
            if (string.IsNullOrEmpty(lastPreviewUrl))
            {
                Notify("还没有可复制的预览链接");
                return;
            }

            GUIUtility.systemCopyBuffer = lastPreviewUrl;
            Notify("预览链接已复制");
        }

        private static void OpenLastPreviewUrl()
        {
            if (string.IsNullOrEmpty(lastPreviewUrl))
            {
                Notify("还没有可打开的预览链接");
                return;
            }

            Application.OpenURL(lastPreviewUrl);
        }

        private static bool IsHttpUrl(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return false;
            }

            return value.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                   value.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
        }

        private static string ExtractUploadedUrl(string json)
        {
            if (string.IsNullOrEmpty(json))
            {
                return "";
            }

            Match match = Regex.Match(json, "\"url\"\\s*:\\s*\"(?<url>(?:\\\\.|[^\"])*)\"");
            if (!match.Success)
            {
                return "";
            }

            string value = match.Groups["url"].Value.Replace("\\/", "/");
            return Regex.Unescape(value);
        }

        private static string TrimForStatus(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return "";
            }

            value = value.Replace("\r", " ").Replace("\n", " ").Trim();
            return value.Length > 80 ? value.Substring(0, 80) + "..." : value;
        }

        private static bool IsRequestError(UnityWebRequest request)
        {
#if UNITY_2020_1_OR_NEWER
            return request.result != UnityWebRequest.Result.Success;
#else
            return request.isNetworkError || request.isHttpError;
#endif
        }

        private static string FormatBytes(long bytes)
        {
            if (bytes >= 1024L * 1024L)
            {
                return (bytes / 1024f / 1024f).ToString("0.0") + " MB";
            }

            return (bytes / 1024f).ToString("0.0") + " KB";
        }

        private static void Notify(string message)
        {
            try
            {
                if (NetGame.instance != null && NetGame.instance.local != null)
                {
                    Chat.TiShi(NetGame.instance.local, message);
                }
                else
                {
                    Chat.TiShi(message, TiShiMsgId.XiTongTiShi);
                }
            }
            catch
            {
                UnityEngine.Debug.Log("[YxMod] " + message);
            }
        }
    }
}
