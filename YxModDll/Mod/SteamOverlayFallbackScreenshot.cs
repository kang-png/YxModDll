using Microsoft.Win32;
using Multiplayer;
using Steamworks;
using System;
using System.Collections;
using System.IO;
using UnityEngine;

namespace YxModDll.Mod
{
    internal class SteamOverlayScreenshotBootstrap : MonoBehaviour
    {
        private const string LogPrefix = "[YxMod] F12相机截图: ";
        private bool resolved;

        private void Update()
        {
            if (resolved || NetChat.typing || Shell.visible || !Input.GetKeyDown(KeyCode.F12))
            {
                return;
            }

            resolved = true;
            if (SteamOverlayFallbackScreenshot.IsSteamOverlayAvailable())
            {
                UnityEngine.Debug.Log(LogPrefix + "检测到Steam覆盖层，后续F12交由Steam原生截图处理");
                UnityEngine.Object.Destroy(this);
                return;
            }

            SteamOverlayFallbackScreenshot screenshot = gameObject.AddComponent<SteamOverlayFallbackScreenshot>();
            screenshot.CaptureNow();
            UnityEngine.Object.Destroy(this);
        }
    }

    internal class SteamOverlayFallbackScreenshot : MonoBehaviour
    {
        private const int HumanFallFlatAppId = 477160;
        private const string LogPrefix = "[YxMod] F12相机截图: ";
        private const int ScreenshotWriteTimeoutFrames = 300;
        private bool capturing;

        private void Awake()
        {
            UnityEngine.Debug.Log(LogPrefix + "Steam覆盖层不可用，已启用Unity原生F12截图");
        }

        private void Update()
        {
            if (!capturing && !NetChat.typing && !Shell.visible && Input.GetKeyDown(KeyCode.F12))
            {
                CaptureNow();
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
            HiddenUiState hiddenUi = HideUiForScreenshot();
            try
            {
                string path = PrepareScreenshotPath();
                int width = Mathf.Max(1, Screen.width);
                int height = Mathf.Max(1, Screen.height);
                ScreenCapture.CaptureScreenshot(path);
                StartCoroutine(RegisterScreenshotAfterWrite(path, width, height, hiddenUi));
            }
            catch (Exception ex)
            {
                capturing = false;
                RestoreUiAfterScreenshot(hiddenUi);
                UnityEngine.Debug.LogWarning(LogPrefix + ex);
                Notify("F12截图失败: " + ex.Message);
            }
        }

        private IEnumerator RegisterScreenshotAfterWrite(string path, int width, int height, HiddenUiState hiddenUi)
        {
            yield return new WaitForEndOfFrame();
            RestoreUiAfterScreenshot(hiddenUi);

            for (int frame = 0; frame < ScreenshotWriteTimeoutFrames; frame++)
            {
                if (IsWrittenPng(path))
                {
                    if (!TryAddScreenshotToSteamLibrary(path, width, height))
                    {
                        UnityEngine.Debug.LogWarning(LogPrefix + "已写入截图目录，但 Steam 注册失败，可能不会立刻出现在截图管理器: " + path);
                    }

                    //Notify("F12截图已保存: " + path);
                    capturing = false;
                    yield break;
                }

                yield return null;
            }

            capturing = false;
            Notify("F12截图失败: Unity截图文件写入超时");
        }

        private HiddenUiState HideUiForScreenshot()
        {
            HiddenUiState state = new HiddenUiState();

            UI_Main modUi = GetComponent<UI_Main>();
            if (modUi != null && modUi.enabled)
            {
                state.modUi = modUi;
                state.modUiWasEnabled = true;
                modUi.enabled = false;
            }

            try
            {
                if (NetChat.instance != null && NetChat.instance.gameObject.activeSelf)
                {
                    state.chatObject = NetChat.instance.gameObject;
                    state.chatWasActive = true;
                    state.chatObject.SetActive(false);
                }
            }
            catch (Exception ex)
            {
                UnityEngine.Debug.LogWarning(LogPrefix + "隐藏聊天框失败: " + ex.Message);
            }

            return state;
        }

        private static void RestoreUiAfterScreenshot(HiddenUiState state)
        {
            if (state == null)
            {
                return;
            }

            if (state.modUiWasEnabled && state.modUi != null)
            {
                state.modUi.enabled = true;
            }

            if (state.chatWasActive && state.chatObject != null)
            {
                state.chatObject.SetActive(true);
            }
        }

        private static bool IsWrittenPng(string path)
        {
            try
            {
                return File.Exists(path) && new FileInfo(path).Length > 0;
            }
            catch
            {
                return false;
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

        private static string ResolveSteamScreenshotFolder()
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

            if (!string.IsNullOrEmpty(gameRoot))
            {
                return Path.Combine(gameRoot, "YxMod截图");
            }

            return Path.Combine(Environment.CurrentDirectory, "YxMod截图");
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
            if (!string.IsNullOrEmpty(path))
            {
                return path;
            }

            return ReadSteamPathFromRegistry(Registry.LocalMachine, @"Software\WOW6432Node\Valve\Steam");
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

        private sealed class HiddenUiState
        {
            public UI_Main modUi;
            public bool modUiWasEnabled;
            public GameObject chatObject;
            public bool chatWasActive;
        }
    }
}
