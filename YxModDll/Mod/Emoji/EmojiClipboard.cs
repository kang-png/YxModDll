using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using UnityEngine;

namespace YxModDll.Mod.Emoji
{
    [Obfuscation(Exclude = true, Feature = "renaming,hidemethods", ApplyToMembers = true)]
    internal static class EmojiClipboard
    {
        internal static bool TryRead(out byte[] bytes, out string error)
        {
            bytes = null; error = null;
            uint format = 0;
            foreach (string name in new[] { "GIF", "image/gif", "PNG", "image/png" })
            {
                uint candidate = RegisterClipboardFormat(name);
                if (IsClipboardFormatAvailable(candidate)) { format = candidate; break; }
            }
            bool files = IsClipboardFormatAvailable(15);
            bool dib = IsClipboardFormatAvailable(17) || IsClipboardFormatAvailable(8);
            if (format == 0 && !files && !dib) return false;
            if (!OpenClipboard(IntPtr.Zero)) { error = "剪贴板正被占用，请重新粘贴"; return true; }
            try
            {
                if (format != 0) { bytes = ReadGlobal(GetClipboardData(format), 16 * 1024 * 1024); return true; }
                if (files)
                {
                    IntPtr drop = GetClipboardData(15);
                    uint count = DragQueryFile(drop, uint.MaxValue, null, 0);
                    for (uint i = 0; i < count; i++)
                    {
                        var path = new StringBuilder(32768);
                        DragQueryFile(drop, i, path, (uint)path.Capacity);
                        string extension = Path.GetExtension(path.ToString()).ToLowerInvariant();
                        if (extension != ".gif" && extension != ".png" && extension != ".jpg" && extension != ".jpeg") continue;
                        if (new FileInfo(path.ToString()).Length > 16 * 1024 * 1024) throw new ArgumentException("图片文件不能超过 16 MiB");
                        bytes = File.ReadAllBytes(path.ToString()); return true;
                    }
                    if (!dib) return false;
                }
                byte[] source = ReadGlobal(GetClipboardData(IsClipboardFormatAvailable(17) ? 17u : 8u), 80 * 1024 * 1024);
                bytes = DecodeDib(source); return true;
            }
            catch (Exception e) { error = "粘贴图片失败：" + e.Message; return true; }
            finally { CloseClipboard(); }
        }

        // CF_DIB contains a bitmap header and pixels, but no BMP file header.
        internal static byte[] DecodeDib(byte[] dib)
        {
            if (dib == null || dib.Length < 40) throw new ArgumentException("剪贴板位图无效");
            int header = BitConverter.ToInt32(dib, 0), bits = BitConverter.ToUInt16(dib, 14);
            uint compression = BitConverter.ToUInt32(dib, 16), colors = BitConverter.ToUInt32(dib, 32);
            if (header < 40 || header > dib.Length || colors > 256) throw new ArgumentException("剪贴板位图头无效");
            if (colors == 0 && bits <= 8) colors = (uint)(1 << bits);
            int offset = checked(14 + header + (int)colors * 4 + (header == 40 ? (compression == 3 ? 12 : compression == 6 ? 16 : 0) : 0));
            if (offset >= dib.Length + 14) throw new ArgumentException("剪贴板位图像素缺失");
            var bmp = new byte[dib.Length + 14]; bmp[0] = (byte)'B'; bmp[1] = (byte)'M';
            Array.Copy(BitConverter.GetBytes(bmp.Length), 0, bmp, 2, 4);
            Array.Copy(BitConverter.GetBytes(offset), 0, bmp, 10, 4); Array.Copy(dib, 0, bmp, 14, dib.Length);
            using (var decoded = new GifDecoder(bmp, false))
            {
                var texture = new Texture2D(decoded.Width, decoded.Height, TextureFormat.BGRA32, false);
                try { texture.LoadRawTextureData(decoded.Pixels); texture.Apply(); return texture.EncodeToPNG(); }
                finally { UnityEngine.Object.Destroy(texture); }
            }
        }

        private static byte[] ReadGlobal(IntPtr handle, int limit)
        {
            ulong size = GlobalSize(handle).ToUInt64();
            if (size == 0 || size > (ulong)limit) throw new ArgumentException("剪贴板图片为空或过大");
            IntPtr data = GlobalLock(handle);
            if (data == IntPtr.Zero) throw new InvalidOperationException("无法读取剪贴板图片");
            try { var result = new byte[(int)size]; Marshal.Copy(data, result, 0, result.Length); return result; }
            finally { GlobalUnlock(handle); }
        }
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern uint RegisterClipboardFormat(string format);
        [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool IsClipboardFormatAvailable(uint format);
        [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool OpenClipboard(IntPtr owner);
        [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool CloseClipboard();
        [DllImport("user32.dll")] private static extern IntPtr GetClipboardData(uint format);
        [DllImport("kernel32.dll")] private static extern UIntPtr GlobalSize(IntPtr memory);
        [DllImport("kernel32.dll")] private static extern IntPtr GlobalLock(IntPtr memory);
        [DllImport("kernel32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool GlobalUnlock(IntPtr memory);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern uint DragQueryFile(IntPtr drop, uint index, StringBuilder file, uint size);
    }
}
