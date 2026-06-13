using Multiplayer;
using System;
using System.IO;
using System.Linq;
using UnityEngine;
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
        private const string PreviewPageUrl = "https://yxmod.cc/panorama.html";
        private const string UploadUnavailableReason = "未找到同时支持国内访问和WebGL读取的免费免登录临时图床";
        private const int MaxListedFiles = 30;

        public static int faceSize = DefaultFaceSize;
        public static bool hotkeyEnabled = true;

        private static PanoramaScreenshot instance;
        private bool capturing;
        private static FileInfo[] cachedFiles;
        private static int selectedFileIndex;
        private static string lastUploadStatus = UploadUnavailableReason;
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
            UI.CreatAnNiu("临时分享不可用", false, ShowUploadUnavailable);
            UI.CreatAnNiu("复制预览页地址", false, CopyPreviewPageUrl);
            UI.CreatAnNiu("打开网页预览", false, OpenPreviewPage);
            UI.CreatAnNiu("打开本地目录", false, OpenSaveFolder);
            GUILayout.EndHorizontal();

            GUILayout.Label("说明：公共免费图床测试后暂不合格。SCDN/Remit/tmpfile缺少CORS，Litterbox国内超时，filebin首次直链会返回安全提示页，暂不开放远程分享。", UI.SetLabelStyle_JuZhong());
            GUILayout.Label("本地预览请打开网页预览页后选择或拖入图片；浏览器安全限制下，https页面不能通过参数直接读取本地磁盘路径。", UI.SetLabelStyle_JuZhong());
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

        private static void ShowUploadUnavailable()
        {
            lastUploadStatus = UploadUnavailableReason;
            Notify(lastUploadStatus);
        }

        private static void CopyPreviewPageUrl()
        {
            GUIUtility.systemCopyBuffer = PreviewPageUrl;
            Notify("预览页地址已复制");
        }

        private static void OpenPreviewPage()
        {
            Application.OpenURL(PreviewPageUrl);
        }

        private static void OpenSaveFolder()
        {
            try
            {
                string folder = GetSaveFolder();
                Directory.CreateDirectory(folder);
                Application.OpenURL("file:///" + folder.Replace("\\", "/"));

            }
            catch (Exception ex)
            {
                Notify("打开目录失败: " + ex.Message);
            }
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
