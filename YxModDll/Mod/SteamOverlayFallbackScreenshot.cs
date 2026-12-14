using Microsoft.Win32;
using Multiplayer;
using Steamworks;
using System;
using System.IO;
using UnityEngine;
using YxModDll.Mod.Features;

namespace YxModDll.Mod
{
    internal class SteamOverlayScreenshotBootstrap : MonoBehaviour
    {
        private void Start()
        {
            // 在首次按键前注册 Steam 截图回调，避免第一张仍由覆盖层截取整屏。
            gameObject.AddComponent<SteamOverlayFallbackScreenshot>();
            UnityEngine.Object.Destroy(this);
        }
    }

    internal class SteamOverlayFallbackScreenshot : MonoBehaviour
    {
        private const int HumanFallFlatAppId = 477160;
        private const string LogPrefix = "[YxMod] F12相机截图: ";

        private bool capturing;
        private bool steamHookAttempted;
        private bool steamHooked;
        private bool quitting;
        private Callback<ScreenshotRequested_t> screenshotRequested;

        private void Awake()
        {
            ScreenshotAlbum.Install();
            TryHookSteamScreenshots();
        }

        private void Update()
        {
            TryHookSteamScreenshots();
            // 有覆盖层时只响应 Steam 回调，支持 Steam 自定义截图键并避免重复截图。
            if (!HotKeyEditor.BlockGameplayInput && !capturing && !NetChat.typing && !Shell.visible
                && Input.GetKeyDown(KeyCode.F12) && !IsSteamOverlayAvailable())
            {
                CaptureNow();
            }
        }

        private void TryHookSteamScreenshots()
        {
            if (steamHookAttempted || !SteamManager.Initialized)
            {
                return;
            }

            steamHookAttempted = true;
            try
            {
                screenshotRequested = Callback<ScreenshotRequested_t>.Create(OnScreenshotRequested);
                SteamScreenshots.HookScreenshots(true);
                steamHooked = true;
                UnityEngine.Debug.Log(LogPrefix + "已接管Steam截图请求，使用无聊天框和屏幕UI的相机画面");
            }
            catch (Exception ex)
            {
                screenshotRequested?.Dispose();
                screenshotRequested = null;
                UnityEngine.Debug.LogWarning(LogPrefix + "Steam截图接管失败，覆盖层保持原生截图: " + ex.Message);
            }
        }

        private void OnScreenshotRequested(ScreenshotRequested_t request)
        {
            CaptureNow();
        }

        private void OnApplicationQuit() { quitting = true; }

        private void OnDestroy()
        {
            try
            {
                if (steamHooked && !quitting && SteamManager.Initialized)
                {
                    SteamScreenshots.HookScreenshots(false);
                }
            }
            catch (Exception ex)
            {
                UnityEngine.Debug.LogWarning(LogPrefix + "Steam截图接管释放失败: " + ex.Message);
            }
            finally
            {
                screenshotRequested?.Dispose();
                screenshotRequested = null;
                steamHooked = false;
            }
        }

        internal static bool IsSteamOverlayAvailable()
        {
            try
            {
                return SteamAPI.IsSteamRunning() && SteamUtils.IsOverlayEnabled();
            }
            catch (Exception ex)
            {
                UnityEngine.Debug.LogWarning(LogPrefix + "Steam覆盖层状态读取失败，将使用相机截图: " + ex.Message);
                return false;
            }
        }

        internal void CaptureNow()
        {
            if (capturing)
            {
                return;
            }

            capturing = true;
            try
            {
                Camera camera = GetSourceCamera();
                if (camera == null)
                {
                    Notify("F12截图失败: 未找到可用摄像机");
                    return;
                }

                int width = Mathf.Max(1, Screen.width);
                int height = Mathf.Max(1, Screen.height);
                CaptureCameraPng(camera, width, height);
            }
            catch (Exception ex)
            {
                UnityEngine.Debug.LogWarning(LogPrefix + ex);
                Notify("F12截图失败: " + ex.Message);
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

        private static void CaptureCameraPng(Camera camera, int width, int height)
        {
            RenderTexture previousActive = RenderTexture.active;
            RenderTexture previousTargetTexture = camera.targetTexture;
            RenderTexture renderTexture = null;
            Texture2D texture = null;
            string path = "";
            bool completed = false;

            try
            {
                renderTexture = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32);
                texture = new Texture2D(width, height, TextureFormat.RGB24, false);

                camera.targetTexture = renderTexture;
                camera.Render();
                byte[] pose = ScreenshotPose.TryCapture(camera);
                camera.targetTexture = previousTargetTexture;

                // 64位直接读取整帧并使用Unity原生PNG编码，不再逐行跨帧保存。
                RenderTexture.active = renderTexture;
                texture.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                bool embedded = pose != null && EmbedForSteam(texture, pose);
                byte[] png = ImageConversion.EncodeToPNG(texture);
                if (png == null || png.Length == 0)
                {
                    throw new IOException("PNG编码未生成图像数据");
                }

                path = PrepareScreenshotPath();
                using (var stream = File.Create(path))
                    ScreenshotPose.WritePng(stream, png, pose);
                completed = true;

                if (!TryAddScreenshotToSteamLibrary(path, width, height))
                {
                    UnityEngine.Debug.LogWarning(LogPrefix + "已写入截图目录，但 Steam 注册失败，可能不会立刻出现在截图管理器: " + path);
                }
                if (pose != null && !embedded) Notify("截图已保存，只有 PNG 原图保留了姿势信息");
            }
            finally
            {
                camera.targetTexture = previousTargetTexture;
                RenderTexture.active = previousActive;
                if (texture != null)
                {
                    UnityEngine.Object.Destroy(texture);
                }

                if (renderTexture != null)
                {
                    RenderTexture.ReleaseTemporary(renderTexture);
                }

                if (!completed)
                {
                    TryDeleteIncompleteScreenshot(path);
                }
            }
        }

        private static bool EmbedForSteam(Texture2D texture, byte[] pose)
        {
            // Modify a copy. The PNG chunk remains available even if the frame is too small.
            try
            {
                byte[] rgb = texture.GetRawTextureData();
                if (!ScreenshotWatermark.Embed(rgb, texture.width, texture.height, pose)) return false;
                texture.LoadRawTextureData(rgb);
                return true;
            }
            catch (Exception ex)
            {
                UnityEngine.Debug.LogWarning(LogPrefix + "JPG 姿势写入失败：" + ex.Message);
                return false;
            }
        }

        private static void TryDeleteIncompleteScreenshot(string path)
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
            }
        }

        private static string PrepareScreenshotPath()
        {
            string folder = ResolveSteamScreenshotFolder();
            Directory.CreateDirectory(folder);
            return Path.Combine(folder, CreateSteamLikeFileName(folder));
        }

        private static bool TryAddScreenshotToSteamLibrary(string path, int width, int height)
        {
            try
            {
                if (!SteamAPI.IsSteamRunning())
                {
                    return false;
                }

                ScreenshotHandle handle = SteamScreenshots.AddScreenshotToLibrary(path, null, width, height);
                return handle.m_ScreenshotHandle != ScreenshotHandle.Invalid.m_ScreenshotHandle;
            }
            catch (Exception ex)
            {
                UnityEngine.Debug.LogWarning(LogPrefix + "Steam截图注册失败: " + ex.Message);
                return false;
            }
        }

        internal static string ResolveSteamScreenshotFolder()
        {
            string steamPath = ResolveSteamPath();
            uint accountId = ResolveAccountId();
            int appId = ResolveAppId();

            if (!string.IsNullOrEmpty(steamPath) && accountId != 0)
            {
                return Path.Combine(steamPath, "userdata", accountId.ToString(), "760", "remote", appId.ToString(), "screenshots");
            }

            string gameRoot = "";
            try
            {
                gameRoot = Path.GetDirectoryName(Application.dataPath);
            }
            catch
            {
            }

            return !string.IsNullOrEmpty(gameRoot)
                ? Path.Combine(gameRoot, "YxMod截图")
                : Path.Combine(Environment.CurrentDirectory, "YxMod截图");
        }

        private static uint ResolveAccountId()
        {
            try
            {
                CSteamID steamId = SteamUser.GetSteamID();
                if (steamId.IsValid())
                {
                    return steamId.GetAccountID().m_AccountID;
                }
            }
            catch
            {
            }

            return 0;
        }

        private static int ResolveAppId()
        {
            try
            {
                uint appId = (uint)SteamUtils.GetAppID();
                if (appId != 0)
                {
                    return (int)appId;
                }
            }
            catch
            {
            }

            return HumanFallFlatAppId;
        }

        private static string ResolveSteamPath()
        {
            string path = ReadSteamPathFromRegistry(Registry.CurrentUser, @"Software\Valve\Steam");
            if (!string.IsNullOrEmpty(path))
            {
                return path;
            }

            path = ReadSteamPathFromRegistry(Registry.LocalMachine, @"Software\Valve\Steam");
            return !string.IsNullOrEmpty(path)
                ? path
                : ReadSteamPathFromRegistry(Registry.LocalMachine, @"Software\WOW6432Node\Valve\Steam");
        }

        private static string ReadSteamPathFromRegistry(RegistryKey root, string subKey)
        {
            try
            {
                using (RegistryKey key = root.OpenSubKey(subKey))
                {
                    string steamPath = key?.GetValue("SteamPath") as string;
                    if (string.IsNullOrEmpty(steamPath))
                    {
                        steamPath = key?.GetValue("InstallPath") as string;
                    }

                    steamPath = steamPath?.Replace('/', '\\');
                    return !string.IsNullOrEmpty(steamPath) && Directory.Exists(steamPath) ? steamPath : "";
                }
            }
            catch
            {
                return "";
            }
        }

        private static string CreateSteamLikeFileName(string folder)
        {
            string stamp = DateTime.Now.ToString("yyyyMMddHHmmss");
            string name = stamp + "_1.png";
            if (!File.Exists(Path.Combine(folder, name)))
            {
                return name;
            }

            for (int i = 2; i < 100; i++)
            {
                name = stamp + "_" + i + ".png";
                if (!File.Exists(Path.Combine(folder, name)))
                {
                    return name;
                }
            }

            return stamp + "_" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".png";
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
                UnityEngine.Debug.Log(LogPrefix + message);
            }
        }
    }
}
