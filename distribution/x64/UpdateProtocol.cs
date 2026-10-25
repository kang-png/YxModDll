using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace YxMod64
{
    public static class ReleaseSources
    {
        // Qiniu's free tier is HTTP-only. Expected hashes must still come
        // from a TLS-authenticated manifest, never from the HTTP mirror.
        public static string ManifestSource(string source)
        {
            var uri = new Uri(source);
            return uri.Scheme == Uri.UriSchemeHttp && !uri.IsLoopback
                ? "https://fxclient.oss-cn-beijing.aliyuncs.com/YxModDll/x64" : source;
        }
    }

    public sealed class ReleaseManifest
    {
        public const int MaximumBytes = 65536;
        public const string AssetsName = "YxModAssets-x64.dll";
        public string Version, Hash, Components, InstallerHash, Updater, AssetsHash;
        public long Size, Published, InstallerSize, AssetsSize;
        public List<ComponentFile> Files = new List<ComponentFile>();
        public static ReleaseManifest Parse(string text)
        {
            if (text.Length > MaximumBytes) throw new InvalidDataException("更新清单过大。");
            var fields = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (string line in text.Split('\n'))
            {
                if (String.IsNullOrWhiteSpace(line)) continue;
                int split = line.IndexOf('=');
                if (split <= 0) throw new InvalidDataException("更新清单格式错误。");
                fields.Add(line.Substring(0, split), line.Substring(split + 1).Trim());
            }
            string[] required = { "format", "channel", "file", "version", "size", "sha256", "published" };
            if (required.Any(key => !fields.ContainsKey(key)) || fields["format"] != "1" ||
                fields["channel"] != "x64" || fields["file"] != "YxModDll-x64.dll")
                throw new InvalidDataException("更新清单不是 YxMod x64 渠道。");
            long size, published;
            if (!Regex.IsMatch(fields["version"], "\\A[0-9a-f]{40}\\z") ||
                !Regex.IsMatch(fields["sha256"], "\\A[0-9a-f]{64}\\z") ||
                !Int64.TryParse(fields["size"], NumberStyles.None, CultureInfo.InvariantCulture, out size) ||
                size < 65536 || size > 32 * 1024 * 1024 ||
                !Int64.TryParse(fields["published"], NumberStyles.None, CultureInfo.InvariantCulture, out published) || published < 1)
                throw new InvalidDataException("更新清单缺少有效的版本、大小或 SHA-256。");
            var result = new ReleaseManifest { Version = fields["version"], Hash = fields["sha256"], Size = size, Published = published };
            string[] bundle = { "components", "installer_size", "installer_sha256" };
            if (bundle.Any(key => fields.ContainsKey(key)))
            {
                long installerSize;
                if (bundle.Any(key => !fields.ContainsKey(key)) ||
                    !Regex.IsMatch(fields["components"], "\\A[0-9a-f]{64}\\z") ||
                    !Regex.IsMatch(fields["installer_sha256"], "\\A[0-9a-f]{64}\\z") ||
                    !Int64.TryParse(fields["installer_size"], NumberStyles.None, CultureInfo.InvariantCulture, out installerSize) ||
                    installerSize < 65536 || installerSize > 128 * 1024 * 1024)
                    throw new InvalidDataException("配套组件安装器清单无效。");
                result.Components = fields["components"]; result.InstallerHash = fields["installer_sha256"]; result.InstallerSize = installerSize;
            }
            if (fields.ContainsKey("updater"))
            {
                if (result.Components == null || !Regex.IsMatch(fields["updater"], "\\A[0-9a-f]{64}\\z"))
                    throw new InvalidDataException("更新器版本或安装器清单无效。");
                result.Updater = fields["updater"];
            }
            string[] assets = { "assets_file", "assets_size", "assets_sha256" };
            if (assets.Any(key => fields.ContainsKey(key)))
            {
                long assetsSize;
                if (assets.Any(key => !fields.ContainsKey(key)) || fields["assets_file"] != AssetsName ||
                    !Regex.IsMatch(fields["assets_sha256"], "\\A[0-9a-f]{64}\\z") ||
                    !Int64.TryParse(fields["assets_size"], NumberStyles.None, CultureInfo.InvariantCulture, out assetsSize) ||
                    assetsSize < 1024 || assetsSize > 32 * 1024 * 1024)
                    throw new InvalidDataException("离线资源清单无效。");
                result.AssetsHash = fields["assets_sha256"]; result.AssetsSize = assetsSize;
            }
            result.Files = ComponentFile.Parse(fields);
            return result;
        }
        public static string Digest(byte[] bytes)
        {
            using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
        }
        public bool Matches(byte[] data) { return data.LongLength == Size && Digest(data) == Hash; }
        public bool InstallerMatches(byte[] data) { return data.LongLength == InstallerSize && Digest(data) == InstallerHash; }
        public bool AssetsMatch(byte[] data) { return data.LongLength == AssetsSize && Digest(data) == AssetsHash; }
        public static string AssetsPath(string target, string hash)
        {
            if (hash == null || !Regex.IsMatch(hash, "\\A[0-9a-f]{64}\\z")) throw new InvalidDataException("离线资源版本无效。");
            return Path.Combine(target, ".yxmod-x64", "assets", hash, AssetsName);
        }
        public static bool FileMatches(string path, long size, string hash)
        {
            if (!File.Exists(path) || new FileInfo(path).Length != size) return false;
            using (var stream = File.OpenRead(path))
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant() == hash;
        }
        public bool AssetsInstalled(string target)
        {
            return AssetsHash == null || Files.Any(f => f.When == "runtime" && f.Hash == AssetsHash &&
                f.Destination(target) == AssetsPath(target, AssetsHash)) || FileMatches(AssetsPath(target, AssetsHash), AssetsSize, AssetsHash);
        }
    }

}
