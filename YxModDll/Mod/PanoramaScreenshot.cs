using Multiplayer;
using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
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
        private const int MaxListedFiles = 30;

        public static int faceSize = DefaultFaceSize;
        public static bool hotkeyEnabled = false;

        private static PanoramaScreenshot instance;
        private bool capturing;
        private static FileInfo[] cachedFiles;
        private static int selectedFileIndex;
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

        private static readonly byte[] PngSignature = { 137, 80, 78, 71, 13, 10, 26, 10 };
        private static readonly uint[] CrcTable = BuildCrcTable();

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
            hotkeyEnabled = PlayerPrefs.GetInt(HotkeyPrefsKey, 0) > 0;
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
            UI.CreatAnNiu("立即截全景图", false, RequestCapture, UI.Tip.PanoramaCapture);
            UI.CreatAnNiu("刷新列表", false, RefreshFileCache, UI.Tip.PanoramaRefresh);
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            UI.CreatAnNiu_AnXia("F9全景截图", ref hotkeyEnabled, false, SaveHotkeyEnabled, UI.Tip.PanoramaHotkey);
            UI.CreatShuZhi("全景清晰度", ref faceSize, MinFaceSize, MaxFaceSize, FaceSizeStep, SaveFaceSize, yuan: DefaultFaceSize, tooltip: UI.Tip.PanoramaQuality);
            GUILayout.EndHorizontal();
            faceSize = NormalizeFaceSize(faceSize);
            GUILayout.Label($"当前输出: {faceSize * 4}x{faceSize * 2}。2048档会占用较高内存，地图很大或皮肤很多时建议用1024/1536。", UI.SetLabelStyle_JuZhong());
            GUILayout.Label(UI.TranslateButtonText("全景截图会临时占用较多内存。F9快捷键默认关闭，建议需要时手动点击截图。"), UI.SetLabelStyle_JuZhong());
            GUILayout.Label(UI.TranslateButtonText("游戏内不再自动上传分享。需要分享时，请把PNG上传到 Momento360、Kuula、Panoee 等全景网站。"), UI.SetLabelStyle_JuZhong());

            GUILayout.Space(5);
            UI.CreatFenGeXian();
            GUILayout.Space(5);

            FileInfo[] files = GetCachedFiles();
            GUILayout.Label($"已找到 {files.Length} 张全景图（最多显示最新 {MaxListedFiles} 张）", UI.SetLabelStyle_JuZhong());

            if (files.Length == 0)
            {
                GUILayout.Label("还没有全景图。先按F8摆自由视角，再点“立即截全景图”。", UI.SetLabelStyle_JuZhong());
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

            GUILayout.BeginHorizontal();
            UI.CreatAnNiu("复制路径", false, () => CopySelectedFilePath(selectedFile), UI.Tip.PanoramaCopyPath);
            UI.CreatAnNiu("打开目录", false, OpenSaveFolder, UI.Tip.PanoramaOpenFolder);
            GUILayout.EndHorizontal();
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
                string path = SavePanorama(facePixels, size, outputWidth, outputHeight);

                facePixels = null;
                GC.Collect();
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

                Texture2D faceTexture = new Texture2D(size, size, TextureFormat.RGB24, false);
                for (int i = 0; i < FaceForwards.Length; i++)
                {
                    camera.transform.rotation = Quaternion.LookRotation(FaceForwards[i], FaceUps[i]);
                    camera.Render();

                    RenderTexture.active = renderTexture;
                    faceTexture.ReadPixels(new Rect(0, 0, size, size), 0, 0);
                    faceTexture.Apply(false);
                    facePixels[i] = faceTexture.GetPixels32();
                }

                UnityEngine.Object.Destroy(faceTexture);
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

        private static string SavePanorama(Color32[][] facePixels, int faceSize, int width, int height)
        {
            string folder = GetSaveFolder();
            Directory.CreateDirectory(folder);

            string fileName = "panorama_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".png";
            string path = Path.Combine(folder, fileName);
            using (FileStream stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read))
            {
                WriteEquirectangularPng(stream, facePixels, faceSize, width, height);
            }

            return path;
        }

        private static void WriteEquirectangularPng(Stream output, Color32[][] facePixels, int faceSize, int width, int height)
        {
            output.Write(PngSignature, 0, PngSignature.Length);
            WriteIhdr(output, width, height);

            byte[] row = new byte[width * 3 + 1];
            float[] longitudeSin = new float[width];
            float[] longitudeCos = new float[width];
            for (int x = 0; x < width; x++)
            {
                float longitude = ((x + 0.5f) / width - 0.5f) * Mathf.PI * 2f;
                longitudeSin[x] = Mathf.Sin(longitude);
                longitudeCos[x] = Mathf.Cos(longitude);
            }

            uint adler = 1;
            using (IdatChunkStream idat = new IdatChunkStream(output))
            {
                idat.WriteByte(0x78);
                idat.WriteByte(0x9C);

                using (DeflateStream deflate = new DeflateStream(idat, CompressionMode.Compress, true))
                {
                    for (int pngY = 0; pngY < height; pngY++)
                    {
                        int sampleY = height - 1 - pngY;
                        FillPanoramaRow(row, facePixels, faceSize, width, height, sampleY, longitudeSin, longitudeCos);
                        adler = UpdateAdler32(adler, row, 0, row.Length);
                        deflate.Write(row, 0, row.Length);
                    }
                }

                WriteUInt32BigEndian(idat, adler);
                idat.FlushFinalChunk();
            }

            WritePngChunk(output, "IEND", Array.Empty<byte>(), 0, 0);
        }

        private static void FillPanoramaRow(byte[] row, Color32[][] facePixels, int faceSize, int width, int height, int y, float[] longitudeSin, float[] longitudeCos)
        {
            row[0] = 0;
            int offset = 1;
            float latitude = ((y + 0.5f) / height - 0.5f) * Mathf.PI;
            float sinLatitude = Mathf.Sin(latitude);
            float cosLatitude = Mathf.Cos(latitude);

            for (int x = 0; x < width; x++)
            {
                Vector3 direction = new Vector3(
                    longitudeSin[x] * cosLatitude,
                    sinLatitude,
                    longitudeCos[x] * cosLatitude);

                Color32 color = SampleCube(facePixels, faceSize, direction);
                row[offset++] = color.r;
                row[offset++] = color.g;
                row[offset++] = color.b;
            }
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

        private static void WriteIhdr(Stream output, int width, int height)
        {
            byte[] data = new byte[13];
            WriteUInt32BigEndian(data, 0, (uint)width);
            WriteUInt32BigEndian(data, 4, (uint)height);
            data[8] = 8;
            data[9] = 2;
            data[10] = 0;
            data[11] = 0;
            data[12] = 0;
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
                Notify("刷新全景图失败: " + ex.Message);
            }
        }

        // 游戏内自动上传分享已停用。分享请把生成的 PNG 手动上传到专门的 360 全景网站。
        private static void CopySelectedFilePath(FileInfo selectedFile)
        {
            if (selectedFile == null || !selectedFile.Exists)
            {
                Notify("请选择可用的全景图");
                return;
            }

            GUIUtility.systemCopyBuffer = selectedFile.FullName;
            Notify("全景图路径已复制");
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

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    FlushChunk();
                }

                base.Dispose(disposing);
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

    }
}
