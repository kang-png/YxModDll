using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace YxModDll.Mod
{
    // File work stays off the Unity thread. Only output_log.1.txt is examined.
    internal static class CrashLogStore
    {
        internal const int MaxLogBytes = 8 * 1024 * 1024;
        internal const int MaxUploadBytes = 2 * 1024 * 1024;
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);
        private static readonly Regex StackMarker = new Regex(@"^={5,} OUTPUTTING STACK TRACE ={5,}$");
        private static readonly Regex Secret = new Regex(@"(?i)((?:access[_-]?token|token|api[_-]?key|authorization|password|secret|securitytoken|accesskeysecret)\s*[=:]\s*[""']?)([^\s""'&<>]+)");

        internal sealed class Report
        {
            internal string Path, Digest;
            internal byte[] Bytes;
            internal long LogTime;
        }
        internal sealed class Prepared
        {
            internal string Root, ClientId, Build;
            internal readonly List<Report> Reports = new List<Report>();
            internal readonly List<string> Errors = new List<string>();
        }

        internal static string CrashMarker(string line)
        {
            string value = line.Trim();
            return value == "Crash!!!" || StackMarker.IsMatch(value) ||
                value.StartsWith("A crash has been intercepted by the crash handler.", StringComparison.Ordinal) ? value : null;
        }

        internal static bool ContainsCrash(string text)
        {
            using (var reader = new StringReader(text))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                    if (CrashMarker(line) != null) return true;
            }
            return false;
        }

        internal static string Redact(string text, string gameDirectory)
        {
            string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (!string.IsNullOrEmpty(profile)) text = text.Replace(profile, "[USER]").Replace(profile.Replace('\\', '/'), "[USER]");
            text = text.Replace(gameDirectory, "[GAME]").Replace(gameDirectory.Replace('\\', '/'), "[GAME]");
            text = Regex.Replace(text, @"(?i)\b(Bearer|Basic)\s+[A-Za-z0-9+/=._~-]+", "$1 [REDACTED]");
            text = Secret.Replace(text, "$1[REDACTED]");
            text = Regex.Replace(text, @"(?i)([A-Z]:[\\/]Users[\\/])[^\\/\r\n]+", "$1[USER]");
            text = Regex.Replace(text, @"(?<![\d.])(?:\d{1,3}\.){3}\d{1,3}(?![\d.])", "[IP]");
            return Regex.Replace(text, @"(?<!\d)7656119\d{10}(?!\d)", "[STEAM_ID]");
        }

        internal static Prepared Prepare(string gameDirectory, string assemblyPath)
        {
            var result = new Prepared { Root = System.IO.Path.Combine(gameDirectory, ".yxmod-x64", "crash-reports") };
            using (var source = File.OpenRead(assemblyPath)) result.Build = Hash(source);
            string pending = System.IO.Path.Combine(result.Root, "pending");
            string sentPath = System.IO.Path.Combine(result.Root, "sent.txt");
            var sent = new HashSet<string>(File.Exists(sentPath) ? File.ReadAllLines(sentPath) : new string[0], StringComparer.Ordinal);
            string previous = System.IO.Path.Combine(gameDirectory, "output_log.1.txt");
            if (File.Exists(previous))
            {
                try { Capture(previous, gameDirectory, pending, sent); }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                { result.Errors.Add("读取上次崩溃日志失败：" + ex.Message); }
            }
            if (!Directory.Exists(pending)) return result;
            foreach (var file in new DirectoryInfo(pending).GetFiles("*.log.gz").OrderByDescending(file => file.LastWriteTimeUtc))
            {
                string digest = file.Name.Substring(0, file.Name.Length - ".log.gz".Length);
                if (!Regex.IsMatch(digest, "^[0-9a-f]{64}$")) continue;
                if (sent.Contains(digest) || file.LastWriteTimeUtc < DateTime.UtcNow.AddDays(-30))
                { file.Delete(); continue; }
                if (result.Reports.Count >= 3) continue;
                if (file.Length <= 0 || file.Length > MaxUploadBytes)
                { result.Errors.Add("待上传崩溃日志大小无效：" + file.Name); continue; }
                result.Reports.Add(new Report { Path = file.FullName, Digest = digest, Bytes = File.ReadAllBytes(file.FullName),
                    LogTime = Math.Max(0, (long)(file.LastWriteTimeUtc - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds) });
            }
            if (result.Reports.Count > 0)
            {
                string clientPath = System.IO.Path.Combine(result.Root, "client.txt");
                result.ClientId = File.Exists(clientPath) ? File.ReadAllText(clientPath).Trim() : null;
                if (result.ClientId == null || !Regex.IsMatch(result.ClientId, "^[0-9a-f]{32}$"))
                { result.ClientId = Guid.NewGuid().ToString("N"); File.WriteAllText(clientPath, result.ClientId, Utf8); }
            }
            return result;
        }

        private static void Capture(string path, string gameDirectory, string pending, HashSet<string> sent)
        {
            DateTime logTime = File.GetLastWriteTimeUtc(path);
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                string marker = null;
                using (var reader = new StreamReader(stream, Utf8, true, 8192, true))
                {
                    string line;
                    while ((line = reader.ReadLine()) != null)
                        if ((marker = CrashMarker(line)) != null) break;
                }
                if (marker == null) return;
                stream.Position = 0;
                string text;
                if (stream.Length <= MaxLogBytes - 1024)
                {
                    using (var reader = new StreamReader(stream, Utf8, true, 8192, true)) text = reader.ReadToEnd();
                }
                else
                {
                    // Keep the version header and the final crash stack, with a bounded payload.
                    const int headBytes = 32 * 1024;
                    byte[] head = new byte[headBytes]; ReadFully(stream, head);
                    byte[] tail = new byte[MaxLogBytes - headBytes - 1024];
                    stream.Position = stream.Length - tail.Length; ReadFully(stream, tail);
                    string first = Utf8.GetString(head), last = Utf8.GetString(tail);
                    int end = first.LastIndexOf('\n'), begin = last.IndexOf('\n');
                    text = first.Substring(0, end < 0 ? first.Length : end + 1) +
                        "\n[YxMod] Middle of oversized log omitted.\n" + last.Substring(begin < 0 ? 0 : begin + 1);
                    if (!ContainsCrash(text)) text += "\n[YxMod] Native marker copied from omitted section:\n" + marker + "\n";
                }
                byte[] clean = Utf8.GetBytes(Redact(text, gameDirectory));
                if (clean.Length > MaxLogBytes) throw new IOException("脱敏后的崩溃日志超过 8 MiB。");
                string digest;
                using (var memory = new MemoryStream(clean, false)) digest = Hash(memory);
                if (sent.Contains(digest)) return;
                Directory.CreateDirectory(pending);
                string destination = System.IO.Path.Combine(pending, digest + ".log.gz");
                if (File.Exists(destination)) return;
                byte[] compressed;
                using (var memory = new MemoryStream())
                {
                    using (var gzip = new GZipStream(memory, CompressionMode.Compress, true)) gzip.Write(clean, 0, clean.Length);
                    compressed = memory.ToArray();
                }
                if (compressed.Length > MaxUploadBytes) throw new IOException("压缩后的崩溃日志超过 2 MiB。");
                string temporary = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try
                {
                    File.WriteAllBytes(temporary, compressed);
                    File.SetLastWriteTimeUtc(temporary, logTime);
                    File.Move(temporary, destination);
                }
                catch (IOException) { if (!File.Exists(destination)) throw; }
                finally { if (File.Exists(temporary)) File.Delete(temporary); }
            }
        }

        private static void ReadFully(Stream stream, byte[] bytes)
        {
            int position = 0, read;
            while (position < bytes.Length && (read = stream.Read(bytes, position, bytes.Length - position)) > 0) position += read;
            if (position != bytes.Length) throw new EndOfStreamException("崩溃日志在读取时发生变化。");
        }

        private static string Hash(Stream stream)
        {
            using (var hash = SHA256.Create()) return BitConverter.ToString(hash.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
        }

        internal static void MarkSent(Prepared prepared, Report report)
        {
            string path = System.IO.Path.Combine(prepared.Root, "sent.txt");
            var known = File.Exists(path) ? new List<string>(File.ReadAllLines(path)) : new List<string>();
            if (!known.Contains(report.Digest)) known.Add(report.Digest);
            File.WriteAllLines(path, known.Skip(Math.Max(0, known.Count - 256)).ToArray(), Utf8);
            File.Delete(report.Path);
        }
    }
}
