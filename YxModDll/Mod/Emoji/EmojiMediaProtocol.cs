using System;
using System.Security.Cryptography;

namespace YxModDll.Mod.Emoji
{
    // Shared URL and image limits for direct client uploads.
    internal static class EmojiMediaProtocol
    {
        internal const int MaxBytes = 256 * 1024;
        internal const int MaxGifBytes = 8 * 1024 * 1024;
        // Online viewing is independent of the upload service's smaller limits.
        internal const int MaxDownloadBytes = 256 * 1024 * 1024;
        internal const int MaxImagePixels = 64 * 1024 * 1024;
        internal const int MaxImageSide = 32768;
        internal const int MaxGifFrames = 10000;

        internal static bool IsGif(byte[] bytes)
        {
            return bytes != null && bytes.Length >= 13 && bytes[0] == 'G' && bytes[1] == 'I' && bytes[2] == 'F'
                && bytes[3] == '8' && (bytes[4] == '7' || bytes[4] == '9') && bytes[5] == 'a';
        }
        internal static bool ValidGif(byte[] bytes)
        {
            if (!IsGif(bytes) || bytes.Length > MaxGifBytes) return false;
            int w = bytes[6] | bytes[7] << 8, h = bytes[8] | bytes[9] << 8;
            return w > 0 && h > 0 && w <= 2048 && h <= 2048;
        }
        internal static bool ValidGifSource(byte[] bytes)
        {
            if (!IsGif(bytes) || bytes.Length > MaxDownloadBytes) return false;
            int w = bytes[6] | bytes[7] << 8, h = bytes[8] | bytes[9] << 8;
            return w > 0 && h > 0 && w <= MaxImageSide && h <= MaxImageSide && (long)w * h <= MaxImagePixels;
        }

        internal static bool TryImageUrl(string value, out string url)
        {
            url = (value ?? "").Trim().Replace("\\:", ":");
            if (url.StartsWith("[pic]", StringComparison.OrdinalIgnoreCase)
                && url.EndsWith("[/pic]", StringComparison.OrdinalIgnoreCase))
                url = url.Substring(5, url.Length - 11).Trim();
            Uri uri;
            if (url.Length > 2048 || url.IndexOfAny(new[] { '\r', '\n', '[', ']', '<', '>' }) >= 0
                || !Uri.TryCreate(url, UriKind.Absolute, out uri)
                || (uri.Scheme != "https" && uri.Scheme != "http") || uri.UserInfo.Length != 0)
            { url = ""; return false; }
            // A Gitee file page is not an image. Preserve encoded names and query strings.
            if (uri.Host.Equals("gitee.com", StringComparison.OrdinalIgnoreCase))
                url = url.Replace("/blob/", "/raw/");
            return true;
        }

        internal static string Hash(byte[] bytes)
        {
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
        }

        internal static bool ValidPng(byte[] bytes)
        {
            if (bytes == null || bytes.Length < 24 || bytes.Length > MaxBytes) return false;
            byte[] signature = { 137, 80, 78, 71, 13, 10, 26, 10 };
            for (int i = 0; i < 8; i++) if (bytes[i] != signature[i]) return false;
            int width = BigEndian(bytes, 16), height = BigEndian(bytes, 20);
            return width > 0 && width <= 512 && height > 0 && height <= 512;
        }

        private static int BigEndian(byte[] bytes, int offset)
        { return (bytes[offset] << 24) | (bytes[offset + 1] << 16) | (bytes[offset + 2] << 8) | bytes[offset + 3]; }
    }

}
