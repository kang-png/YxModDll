using Microsoft.Win32;
using Multiplayer;
using Steamworks;
using System;
using System.Collections;
using System.IO;
using System.IO.Compression;
using System.Text;
using UnityEngine;
using YxModDll.Mod.Features;

namespace YxModDll.Mod
{
    internal class SteamOverlayScreenshotBootstrap : MonoBehaviour
    {
        private const string LogPrefix = "[YxMod] F12相机截图: ";
        private bool resolved;

        private void Update()
        {
            if (HotKeyEditor.BlockGameplayInput || resolved || NetChat.typing || Shell.visible || !Input.GetKeyDown(KeyCode.F12))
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
        private const int RowsPerFrame = 8;

        private static readonly byte[] PngSignature = { 137, 80, 78, 71, 13, 10, 26, 10 };
        private static readonly uint[] CrcTable = BuildCrcTable();
        private bool capturing;

        private void Awake()
        {
            UnityEngine.Debug.Log(LogPrefix + "Steam覆盖层不可用，已启用低占用相机F12截图");
        }

        private void Update()
        {
            if (!HotKeyEditor.BlockGameplayInput && !capturing && !NetChat.typing && !Shell.visible && Input.GetKeyDown(KeyCode.F12))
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
                StartCoroutine(CaptureCameraPngAsync(camera, width, height));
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

        private IEnumerator CaptureCameraPngAsync(Camera camera, int width, int height)
        {
            RenderTexture previousActive = RenderTexture.active;
            RenderTexture previousTargetTexture = camera.targetTexture;
            RenderTexture renderTexture = null;
            Texture2D rowTexture = null;
            FileStream stream = null;
            IdatChunkStream idat = null;
            DeflateStream deflate = null;
            string path = "";
            bool cameraTargetChanged = false;
            bool completed = false;

            try
            {
                path = PrepareScreenshotPath();
                renderTexture = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32);
                rowTexture = new Texture2D(width, 1, TextureFormat.RGB24, false);

                camera.targetTexture = renderTexture;
                cameraTargetChanged = true;
                camera.Render();
                camera.targetTexture = previousTargetTexture;
                cameraTargetChanged = false;

                stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read);
                stream.Write(PngSignature, 0, PngSignature.Length);
                WriteIhdr(stream, width, height);

                byte[] row = new byte[width * 3 + 1];
                uint adler = 1;
                idat = new IdatChunkStream(stream);
                idat.WriteByte(0x78);
                idat.WriteByte(0x9C);
                deflate = new DeflateStream(idat, CompressionMode.Compress, true);

                for (int pngY = 0; pngY < height;)
                {
                    RenderTexture activeBeforeReadback = RenderTexture.active;
                    RenderTexture.active = renderTexture;
                    try
                    {
                        int endY = Math.Min(height, pngY + RowsPerFrame);
                        for (; pngY < endY; pngY++)
                        {
                            rowTexture.ReadPixels(new Rect(0, pngY, width, 1), 0, 0);
                            rowTexture.Apply(false);
                            FillTextureRow(row, rowTexture, width);
                            adler = UpdateAdler32(adler, row, 0, row.Length);
                            deflate.Write(row, 0, row.Length);
                        }
                    }
                    finally
                    {
                        RenderTexture.active = activeBeforeReadback;
                    }

                    yield return null;
                }

                deflate.Dispose();
                deflate = null;
                WriteUInt32BigEndian(idat, adler);
                idat.FlushFinalChunk();
                idat = null;
                WritePngChunk(stream, "IEND", Array.Empty<byte>(), 0, 0);
                stream.Dispose();
                stream = null;

                if (!TryAddScreenshotToSteamLibrary(path, width, height))
                {
                    UnityEngine.Debug.LogWarning(LogPrefix + "已写入截图目录，但 Steam 注册失败，可能不会立刻出现在截图管理器: " + path);
                }

                completed = true;
                // Notify("F12截图已保存: " + path);
            }
            finally
            {
                if (cameraTargetChanged)
                {
                    camera.targetTexture = previousTargetTexture;
                }

                if (deflate != null)
                {
                    deflate.Dispose();
                }

                if (stream != null)
                {
                    stream.Dispose();
                }

                RenderTexture.active = previousActive;

                if (rowTexture != null)
                {
                    UnityEngine.Object.Destroy(rowTexture);
                }

                if (renderTexture != null)
                {
                    RenderTexture.ReleaseTemporary(renderTexture);
                }

                capturing = false;

                if (!completed)
                {
                    TryDeleteIncompleteScreenshot(path);
                    Notify("F12截图失败: 截图编码被中断");
                }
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

        private static void FillTextureRow(byte[] row, Texture2D texture, int width)
        {
            row[0] = 0;
            int offset = 1;
            for (int x = 0; x < width; x++)
            {
                Color32 color = texture.GetPixel(x, 0);
                row[offset++] = color.r;
                row[offset++] = color.g;
                row[offset++] = color.b;
            }
        }

        private static void WriteIhdr(Stream output, int width, int height)
        {
            byte[] data = new byte[13];
            WriteUInt32BigEndian(data, 0, (uint)width);
            WriteUInt32BigEndian(data, 4, (uint)height);
            data[8] = 8;
            data[9] = 2;
            WritePngChunk(output, "IHDR", data, 0, data.Length);
        }

        private static void WritePngChunk(Stream output, string type, byte[] data, int offset, int count)
        {
            byte[] typeBytes = Encoding.ASCII.GetBytes(type);
            WriteUInt32BigEndian(output, (uint)count);
            output.Write(typeBytes, 0, typeBytes.Length);
            if (count > 0)
            {
                output.Write(data, offset, count);
            }

            uint crc = UpdateCrc(0xffffffffu, typeBytes, 0, typeBytes.Length);
            if (count > 0)
            {
                crc = UpdateCrc(crc, data, offset, count);
            }

            WriteUInt32BigEndian(output, crc ^ 0xffffffffu);
        }

        private static void WriteUInt32BigEndian(Stream output, uint value)
        {
            output.WriteByte((byte)(value >> 24));
            output.WriteByte((byte)(value >> 16));
            output.WriteByte((byte)(value >> 8));
            output.WriteByte((byte)value);
        }

        private static void WriteUInt32BigEndian(byte[] data, int offset, uint value)
        {
            data[offset] = (byte)(value >> 24);
            data[offset + 1] = (byte)(value >> 16);
            data[offset + 2] = (byte)(value >> 8);
            data[offset + 3] = (byte)value;
        }

        private static uint[] BuildCrcTable()
        {
            uint[] table = new uint[256];
            for (uint n = 0; n < table.Length; n++)
            {
                uint c = n;
                for (int k = 0; k < 8; k++)
                {
                    c = (c & 1) != 0 ? 0xedb88320u ^ (c >> 1) : c >> 1;
                }

                table[n] = c;
            }

            return table;
        }

        private static uint UpdateCrc(uint crc, byte[] data, int offset, int count)
        {
            for (int i = 0; i < count; i++)
            {
                crc = CrcTable[(crc ^ data[offset + i]) & 0xff] ^ (crc >> 8);
            }

            return crc;
        }

        private static uint UpdateAdler32(uint adler, byte[] data, int offset, int count)
        {
            const uint ModAdler = 65521;
            uint s1 = adler & 0xffff;
            uint s2 = (adler >> 16) & 0xffff;
            int index = offset;
            int remaining = count;

            while (remaining > 0)
            {
                int block = Math.Min(remaining, 5552);
                remaining -= block;
                for (int i = 0; i < block; i++)
                {
                    s1 += data[index++];
                    s2 += s1;
                }

                s1 %= ModAdler;
                s2 %= ModAdler;
            }

            return (s2 << 16) | s1;
        }

        private sealed class IdatChunkStream : Stream
        {
            private const int DefaultChunkSize = 64 * 1024;
            private readonly Stream output;
            private readonly byte[] buffer;
            private int count;

            public IdatChunkStream(Stream output)
            {
                this.output = output;
                buffer = new byte[DefaultChunkSize];
            }

            public override bool CanRead => false;
            public override bool CanSeek => false;
            public override bool CanWrite => true;
            public override long Length => throw new NotSupportedException();
            public override long Position
            {
                get => throw new NotSupportedException();
                set => throw new NotSupportedException();
            }

            public override void Flush()
            {
                FlushChunk();
            }

            public void FlushFinalChunk()
            {
                FlushChunk();
            }

            public override int Read(byte[] buffer, int offset, int count)
            {
                throw new NotSupportedException();
            }

            public override long Seek(long offset, SeekOrigin origin)
            {
                throw new NotSupportedException();
            }

            public override void SetLength(long value)
            {
                throw new NotSupportedException();
            }

            public override void Write(byte[] source, int offset, int count)
            {
                while (count > 0)
                {
                    int copy = Math.Min(buffer.Length - this.count, count);
                    Buffer.BlockCopy(source, offset, buffer, this.count, copy);
                    this.count += copy;
                    offset += copy;
                    count -= copy;
                    if (this.count == buffer.Length)
                    {
                        FlushChunk();
                    }
                }
            }

            public override void WriteByte(byte value)
            {
                if (count == buffer.Length)
                {
                    FlushChunk();
                }

                buffer[count++] = value;
            }

            private void FlushChunk()
            {
                if (count <= 0)
                {
                    return;
                }

                WritePngChunk(output, "IDAT", buffer, 0, count);
                count = 0;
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
