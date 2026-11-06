using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;

namespace YxModDll.Mod.Emoji
{
    // WIC uses the installed Windows WebP Image Extension, without System.Drawing/WPF in Mono.
    [Obfuscation(Exclude = true, Feature = "renaming,hidemethods", ApplyToMembers = true)]
    internal static class WebpDecoder
    {
        internal static bool IsWebp(byte[] data) => data != null && data.Length >= 16
            && data[0] == 'R' && data[1] == 'I' && data[2] == 'F' && data[3] == 'F'
            && data[8] == 'W' && data[9] == 'E' && data[10] == 'B' && data[11] == 'P';

        internal static byte[] Decode(byte[] data, out int width, out int height, int maxSize = 0)
        {
            if (!IsWebp(data) || data.Length > EmojiMediaProtocol.MaxDownloadBytes) throw new InvalidDataException("WebP 图片无效或超过 256 MiB");
            int apartment = CoInitializeEx(IntPtr.Zero, 0);
            if (apartment < 0 && apartment != unchecked((int)0x80010106)) Marshal.ThrowExceptionForHR(apartment);
            IntPtr stream = IntPtr.Zero, factory = IntPtr.Zero, decoder = IntPtr.Zero, frame = IntPtr.Zero, scaler = IntPtr.Zero, converter = IntPtr.Zero;
            try
            {
                stream = SHCreateMemStream(data, (uint)data.Length);
                if (stream == IntPtr.Zero) throw new OutOfMemoryException();
                Check(WICCreateImagingFactory_Proxy(0x0236, out factory));
                Check(Method<CreateDecoder>(factory, 4)(factory, stream, IntPtr.Zero, 0, out decoder));
                Check(Method<GetFrame>(decoder, 13)(decoder, 0, out frame));
                uint w, h; Check(Method<GetSize>(frame, 3)(frame, out w, out h));
                if (w == 0 || h == 0 || w > EmojiMediaProtocol.MaxImageSide || h > EmojiMediaProtocol.MaxImageSide || (long)w * h > EmojiMediaProtocol.MaxImagePixels)
                    throw new InvalidDataException("WebP 图片像素超过限制");
                width = (int)w; height = (int)h;
                IntPtr source = frame;
                if (maxSize > 0 && Math.Max(width, height) > maxSize)
                {
                    double scale = (double)maxSize / Math.Max(width, height);
                    width = Math.Max(1, (int)Math.Round(width * scale)); height = Math.Max(1, (int)Math.Round(height * scale));
                    Check(Method<CreateConverter>(factory, 11)(factory, out scaler));
                    Check(Method<InitializeScaler>(scaler, 8)(scaler, frame, (uint)width, (uint)height, 3));
                    source = scaler;
                }
                Check(Method<CreateConverter>(factory, 10)(factory, out converter));
                var bgra = new Guid("6fddc324-4e03-4bfe-b185-3d77768dc90f");
                Check(Method<Initialize>(converter, 8)(converter, source, ref bgra, 0, IntPtr.Zero, 0, 0));
                var pixels = new byte[width * height * 4];
                Check(Method<CopyPixels>(converter, 7)(converter, IntPtr.Zero, (uint)(width * 4), (uint)pixels.Length, pixels));
                var row = new byte[width * 4];
                for (int y = 0; y < height / 2; y++)
                {
                    int top = y * row.Length, bottom = (height - y - 1) * row.Length;
                    Buffer.BlockCopy(pixels, top, row, 0, row.Length);
                    Buffer.BlockCopy(pixels, bottom, pixels, top, row.Length);
                    Buffer.BlockCopy(row, 0, pixels, bottom, row.Length);
                }
                return pixels;
            }
            finally
            {
                foreach (IntPtr value in new[] { converter, scaler, frame, decoder, factory, stream }) if (value != IntPtr.Zero) Marshal.Release(value);
                if (apartment >= 0) CoUninitialize();
            }
        }
        private static void Check(int status)
        {
            if (status == unchecked((int)0x88982f50)) throw new InvalidOperationException("Windows 缺少 WebP 图像扩展，无法显示此图片");
            if (status < 0) Marshal.ThrowExceptionForHR(status);
        }
        private static T Method<T>(IntPtr instance, int index) where T : class
            => Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(Marshal.ReadIntPtr(instance), index * IntPtr.Size), typeof(T)) as T;

        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int CreateDecoder(IntPtr self, IntPtr stream, IntPtr vendor, uint metadata, out IntPtr decoder);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int GetFrame(IntPtr self, uint index, out IntPtr frame);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int GetSize(IntPtr self, out uint width, out uint height);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int CreateConverter(IntPtr self, out IntPtr converter);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int InitializeScaler(IntPtr self, IntPtr source, uint width, uint height, uint interpolation);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int Initialize(IntPtr self, IntPtr source, ref Guid format, uint dither, IntPtr palette, double threshold, uint paletteType);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int CopyPixels(IntPtr self, IntPtr rect, uint stride, uint size, [Out] byte[] pixels);
        [DllImport("windowscodecs.dll", ExactSpelling = true)] private static extern int WICCreateImagingFactory_Proxy(uint version, out IntPtr factory);
        [DllImport("shlwapi.dll", ExactSpelling = true)] private static extern IntPtr SHCreateMemStream(byte[] data, uint length);
        [DllImport("ole32.dll", ExactSpelling = true)] private static extern int CoInitializeEx(IntPtr reserved, uint mode);
        [DllImport("ole32.dll", ExactSpelling = true)] private static extern void CoUninitialize();
    }
}
