using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Globalization;
using System.Text.RegularExpressions;

namespace YxMod64
{
    // Declarative file delivery. New IDs require no updater code or executables.
    [System.Reflection.Obfuscation(Exclude = true, Feature = "renaming,hidemethods", ApplyToMembers = true)]
    public sealed class ComponentFile
    {
        public string Id, Path, Url, Hash, When;
        public long Size;
        public static List<ComponentFile> Parse(Dictionary<string, string> fields)
        {
            var ids = fields.Keys.Where(k => k.StartsWith("entry.", StringComparison.Ordinal))
                .Select(k => k.Split('.')[1]).Distinct().OrderBy(k => k, StringComparer.Ordinal).ToArray();
            string format;
            if (ids.Length > 64 || (fields.TryGetValue("component_format", out format) ? format != "1" : ids.Length != 0))
                throw new InvalidDataException("组件文件清单版本或数量无效。");
            var result = new List<ComponentFile>(); var targets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            long total = 0;
            foreach (string id in ids)
            {
                if (!Regex.IsMatch(id, "\\A[a-z][a-z0-9_-]{0,47}\\z")) throw new InvalidDataException("组件 ID 无效。");
                string prefix = "entry." + id + ".";
                if (new[] { "path", "url", "sha256", "size", "when" }.Any(k => !fields.ContainsKey(prefix + k)))
                    throw new InvalidDataException("组件文件描述不完整：" + id);
                var item = new ComponentFile { Id = id, Path = Relative(fields[prefix + "path"]), Url = Relative(fields[prefix + "url"]),
                    Hash = fields[prefix + "sha256"], When = fields[prefix + "when"] };
                long size;
                if (!Regex.IsMatch(item.Hash, "\\A[0-9a-f]{64}\\z") ||
                    !Int64.TryParse(fields[prefix + "size"], NumberStyles.None, CultureInfo.InvariantCulture, out size) ||
                    size < 1 || size > 64 * 1024 * 1024 || (total += size) > 128 * 1024 * 1024 ||
                    (item.When != "runtime" && item.When != "startup") || !targets.Add(item.Path))
                    throw new InvalidDataException("组件大小、哈希、安装时机或目标路径无效：" + id);
                if (item.When == "runtime" && (!item.Path.StartsWith(".yxmod-x64/", StringComparison.Ordinal) || !item.Path.Split('/').Contains(item.Hash)))
                    throw new InvalidDataException("游戏内资源必须使用带内容哈希的缓存路径。");
                string first = item.Path.Split('/')[0];
                if (new[] { "Human.exe", "UnityPlayer.dll", "winhttp.dll", "YXWIN64.dll", "YxMod-x64.exe", "YxModDll-x64.dll" }.Contains(first, StringComparer.OrdinalIgnoreCase))
                    throw new InvalidDataException("核心文件由专用更新流程管理：" + id);
                item.Size = size; result.Add(item);
            }
            return result;
        }
        public static string Relative(string value)
        {
            value = value.Replace('\\', '/');
            if (value.Length == 0 || value.Length > 512 || value.IndexOfAny(new[] { ':', '?', '#', '%', '\0', '<', '>', '|', '*', '"' }) >= 0 ||
                value.Split('/').Any(p => p.Length == 0 || p == "." || p == ".." || p.EndsWith(".") || p.EndsWith(" ") ||
                    Regex.IsMatch(p, "\\A(?:CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])(?:\\.|\\z)", RegexOptions.IgnoreCase)) || value.Any(c => c < 32))
                throw new InvalidDataException("组件相对路径无效。");
            return value;
        }
        public string Destination(string root) { return System.IO.Path.Combine(root, Path.Replace('/', System.IO.Path.DirectorySeparatorChar)); }
        public bool Installed(string root) { return ReleaseManifest.FileMatches(Destination(root), Size, Hash); }
        public bool Matches(byte[] bytes) { return bytes.LongLength == Size && ReleaseManifest.Digest(bytes) == Hash; }
        public string Source(string root) { return root.TrimEnd('/') + "/" + String.Join("/", Url.Split('/').Select(Uri.EscapeDataString)); }
    }

    public static class ComponentStore
    {
        public static void Write(string path, byte[] bytes)
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path));
            string pending = path + ".yx64-" + Guid.NewGuid().ToString("N");
            try
            {
                File.WriteAllBytes(pending, bytes);
                if (File.Exists(path)) File.Replace(pending, path, null); else File.Move(pending, path);
            }
            finally { if (File.Exists(pending)) File.Delete(pending); }
        }
        public static void Install(string root, ComponentFile item, byte[] bytes)
        {
            if (!item.Matches(bytes)) throw new InvalidDataException("组件文件校验失败：" + item.Id);
            Write(item.Destination(root), bytes);
        }
        // All network work finishes before any startup file is replaced.
        public static List<KeyValuePair<ComponentFile, byte[]>> Prepare(string root, IEnumerable<ComponentFile> items, Func<ComponentFile, byte[]> fetch)
        {
            var result = new List<KeyValuePair<ComponentFile, byte[]>>();
            foreach (var item in items.Where(i => i.When == "startup"))
                if (!item.Installed(root))
                {
                    byte[] bytes = fetch(item);
                    if (!item.Matches(bytes)) throw new InvalidDataException("组件文件校验失败：" + item.Id);
                    result.Add(new KeyValuePair<ComponentFile, byte[]>(item, bytes));
                }
            return result;
        }
        public static void Commit(string root, List<KeyValuePair<ComponentFile, byte[]>> pending, Action finish)
        {
            var backups = new List<KeyValuePair<string, byte[]>>();
            try
            {
                foreach (var entry in pending)
                {
                    string path = entry.Key.Destination(root);
                    backups.Add(new KeyValuePair<string, byte[]>(path, File.Exists(path) ? File.ReadAllBytes(path) : null));
                    Install(root, entry.Key, entry.Value);
                }
                finish();
            }
            catch
            {
                foreach (var backup in backups.AsEnumerable().Reverse())
                    if (backup.Value != null) Write(backup.Key, backup.Value); else if (File.Exists(backup.Key)) File.Delete(backup.Key);
                throw;
            }
        }
    }
}
