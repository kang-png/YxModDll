using System;
using System.Reflection;
using System.Runtime.InteropServices;

namespace YxModDll.Mod.Emoji
{
    // Use the Windows decoder without introducing System.Drawing into the game's Mono runtime.
    // Only one composited frame and one scaled output bitmap are retained by the client.
    [Obfuscation(Exclude = true, Feature = "renaming,hidemethods", ApplyToMembers = true)]
    internal sealed class GifDecoder : IDisposable
    {
        private const int Argb32 = 0x26200A;
        private static readonly Guid TimeDimension = new Guid("6aedbd6d-3fb5-418a-83a6-7f45229dc872");
        private static readonly IntPtr token = Startup();
        private IntPtr stream, image, bitmap, graphics;
        internal readonly int Width, Height, FrameCount, LoopCount;
        internal readonly float[] Delays;
        internal readonly byte[] Pixels; // BGRA, bottom row first, ready for Unity.

        internal GifDecoder(byte[] data, bool animated = true, int maxSize = 512)
        {
            if (data == null || data.Length > EmojiMediaProtocol.MaxDownloadBytes
                || animated && !EmojiMediaProtocol.ValidGifSource(data))
                throw new ArgumentException("图片无效或超过 256 MiB / 6400 万源像素");
            try
            {
                if (token == IntPtr.Zero) throw new InvalidOperationException("Windows 图片解码器不可用");
                stream = SHCreateMemStream(data, (uint)data.Length);
                if (stream == IntPtr.Zero) throw new OutOfMemoryException();
                Check(GdipLoadImageFromStream(stream, out image));
                uint w, h;
                Check(GdipGetImageWidth(image, out w)); Check(GdipGetImageHeight(image, out h));
                if (w == 0 || h == 0 || w > EmojiMediaProtocol.MaxImageSide || h > EmojiMediaProtocol.MaxImageSide || (long)w * h > EmojiMediaProtocol.MaxImagePixels)
                    throw new ArgumentException("图片像素超过限制");
                uint count = 1;
                if (animated) { Guid dimension = TimeDimension; Check(GdipImageGetFrameCount(image, ref dimension, out count)); }
                if (count == 0 || count > EmojiMediaProtocol.MaxGifFrames)
                    throw new ArgumentException("GIF 帧数超过 10000 帧");
                FrameCount = (int)count;
                float scale = Math.Min(1f, Math.Max(1, maxSize) / (float)Math.Max(w, h));
                Width = Math.Max(1, (int)Math.Round(w * scale)); Height = Math.Max(1, (int)Math.Round(h * scale));
                Pixels = new byte[Width * Height * 4]; Delays = new float[FrameCount];
                byte[] delays = animated ? Property(0x5100) : null;
                for (int i = 0; i < FrameCount; i++)
                    Delays[i] = delays != null && delays.Length >= (i + 1) * 4
                        ? Math.Max(.02f, BitConverter.ToUInt32(delays, i * 4) * .01f) : .1f;
                // GIF's Netscape count is the number of repeats after the first play.
                // GDI+ synthesizes this property even for GIFs without a loop extension.
                LoopCount = animated ? ReadLoopCount(data) : -1;
                Check(GdipCreateBitmapFromScan0(Width, Height, 0, Argb32, IntPtr.Zero, out bitmap));
                Check(GdipGetImageGraphicsContext(bitmap, out graphics));
                Check(GdipSetInterpolationMode(graphics, 7)); // HighQualityBicubic
                ReadFrame(0);
            }
            catch { Dispose(); throw; }
        }

        internal void ReadFrame(int index)
        {
            if (image == IntPtr.Zero) throw new ObjectDisposedException(nameof(GifDecoder));
            if (index < 0 || index >= FrameCount) throw new ArgumentOutOfRangeException(nameof(index));
            if (FrameCount > 1) { Guid dimension = TimeDimension; Check(GdipImageSelectActiveFrame(image, ref dimension, (uint)index)); }
            Check(GdipGraphicsClear(graphics, 0));
            Check(GdipDrawImageRectI(graphics, image, 0, 0, Width, Height));
            var rect = new NativeRect { Width = Width, Height = Height };
            BitmapData locked;
            Check(GdipBitmapLockBits(bitmap, ref rect, 1, Argb32, out locked));
            try
            {
                for (int y = 0; y < Height; y++)
                    Marshal.Copy(IntPtr.Add(locked.Scan0, y * locked.Stride), Pixels, (Height - y - 1) * Width * 4, Width * 4);
            }
            finally { GdipBitmapUnlockBits(bitmap, ref locked); }
        }

        private byte[] Property(int id)
        {
            uint size;
            if (GdipGetPropertyItemSize(image, id, out size) != 0 || size < Marshal.SizeOf(typeof(PropertyItem))) return null;
            IntPtr buffer = Marshal.AllocHGlobal((int)size);
            try
            {
                Check(GdipGetPropertyItem(image, id, size, buffer));
                var item = (PropertyItem)Marshal.PtrToStructure(buffer, typeof(PropertyItem));
                if (item.Length > size) throw new ArgumentException("GIF 帧信息无效");
                var result = new byte[item.Length]; Marshal.Copy(item.Value, result, 0, result.Length); return result;
            }
            finally { Marshal.FreeHGlobal(buffer); }
        }

        private static int ReadLoopCount(byte[] data)
        {
            int position = 13 + ((data[10] & 128) != 0 ? 3 * (2 << (data[10] & 7)) : 0);
            while (position < data.Length)
            {
                int kind = data[position++];
                if (kind == 0x3b) break;
                if (kind == 0x2c)
                {
                    if (position + 9 >= data.Length) break;
                    int packed = data[position + 8]; position += 9;
                    if ((packed & 128) != 0) position += 3 * (2 << (packed & 7));
                    position++; // LZW minimum code size
                }
                else if (kind == 0x21)
                {
                    if (position >= data.Length) break;
                    int extension = data[position++];
                    if (extension == 0xff && position + 16 <= data.Length && data[position] == 11)
                    {
                        string app = System.Text.Encoding.ASCII.GetString(data, position + 1, 11);
                        if ((app == "NETSCAPE2.0" || app == "ANIMEXTS1.0") && data[position + 12] == 3 && data[position + 13] == 1)
                            return data[position + 14] | data[position + 15] << 8;
                    }
                }
                else break;
                while (position < data.Length)
                {
                    int length = data[position++]; if (length == 0) break; position += length;
                }
            }
            return -1;
        }

        public void Dispose()
        {
            if (graphics != IntPtr.Zero) { GdipDeleteGraphics(graphics); graphics = IntPtr.Zero; }
            if (bitmap != IntPtr.Zero) { GdipDisposeImage(bitmap); bitmap = IntPtr.Zero; }
            if (image != IntPtr.Zero) { GdipDisposeImage(image); image = IntPtr.Zero; }
            if (stream != IntPtr.Zero) { Marshal.Release(stream); stream = IntPtr.Zero; }
            GC.SuppressFinalize(this);
        }
        ~GifDecoder() { Dispose(); }
        private static void Check(int status) { if (status != 0) throw new ArgumentException("图片无法解码（" + status + "）"); }
        private static IntPtr Startup()
        {
            var options = new StartupInput { Version = 1 }; IntPtr result;
            Check(GdiplusStartup(out result, ref options, IntPtr.Zero)); return result;
        }
        [StructLayout(LayoutKind.Sequential)] private struct StartupInput { internal uint Version; internal IntPtr Callback; internal int SuppressThread, SuppressCodecs; }
        [StructLayout(LayoutKind.Sequential)] private struct NativeRect { internal int X, Y, Width, Height; }
        [StructLayout(LayoutKind.Sequential)] private struct BitmapData { internal uint Width, Height; internal int Stride, Format; internal IntPtr Scan0, Reserved; }
        [StructLayout(LayoutKind.Sequential)] private struct PropertyItem { internal int Id; internal uint Length; internal short Type; internal IntPtr Value; }
        [DllImport("shlwapi.dll")] private static extern IntPtr SHCreateMemStream(byte[] data, uint size);
        [DllImport("gdiplus.dll")] private static extern int GdiplusStartup(out IntPtr token, ref StartupInput input, IntPtr output);
        [DllImport("gdiplus.dll")] private static extern int GdipLoadImageFromStream(IntPtr stream, out IntPtr image);
        [DllImport("gdiplus.dll")] private static extern int GdipGetImageWidth(IntPtr image, out uint value);
        [DllImport("gdiplus.dll")] private static extern int GdipGetImageHeight(IntPtr image, out uint value);
        [DllImport("gdiplus.dll")] private static extern int GdipImageGetFrameCount(IntPtr image, ref Guid dimension, out uint count);
        [DllImport("gdiplus.dll")] private static extern int GdipImageSelectActiveFrame(IntPtr image, ref Guid dimension, uint index);
        [DllImport("gdiplus.dll")] private static extern int GdipGetPropertyItemSize(IntPtr image, int id, out uint size);
        [DllImport("gdiplus.dll")] private static extern int GdipGetPropertyItem(IntPtr image, int id, uint size, IntPtr item);
        [DllImport("gdiplus.dll")] private static extern int GdipCreateBitmapFromScan0(int w, int h, int stride, int format, IntPtr scan, out IntPtr bitmap);
        [DllImport("gdiplus.dll")] private static extern int GdipGetImageGraphicsContext(IntPtr image, out IntPtr graphics);
        [DllImport("gdiplus.dll")] private static extern int GdipSetInterpolationMode(IntPtr graphics, int mode);
        [DllImport("gdiplus.dll")] private static extern int GdipGraphicsClear(IntPtr graphics, uint color);
        [DllImport("gdiplus.dll")] private static extern int GdipDrawImageRectI(IntPtr graphics, IntPtr image, int x, int y, int w, int h);
        [DllImport("gdiplus.dll")] private static extern int GdipBitmapLockBits(IntPtr bitmap, ref NativeRect rect, uint flags, int format, out BitmapData data);
        [DllImport("gdiplus.dll")] private static extern int GdipBitmapUnlockBits(IntPtr bitmap, ref BitmapData data);
        [DllImport("gdiplus.dll")] private static extern int GdipDeleteGraphics(IntPtr graphics);
        [DllImport("gdiplus.dll")] private static extern int GdipDisposeImage(IntPtr image);
    }
}
