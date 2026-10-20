using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Hff64Installer;

namespace YxMod64
{
    public sealed class FileRecord
    {
        public string path { get; set; }
        public long bytes { get; set; }
        public string sha256 { get; set; }
    }
    public sealed class RuntimeManifest
    {
        public int format { get; set; }
        public string channel { get; set; }
        public string baseline_build { get; set; }
        public string baseline_assembly_csharp_sha256 { get; set; }
        public FileRecord[] files { get; set; }
    }
    public sealed class ReleaseManifest
    {
        public string Version, Hash, Components, InstallerHash;
        public long Size, Published, InstallerSize;
        public static ReleaseManifest Parse(string text)
        {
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
                fields["channel"] != "x64" || fields["file"] != Core.ModName)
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
            return result;
        }
        public bool Matches(byte[] data) { return data.LongLength == Size && Core.Hash(data) == Hash; }
        public bool InstallerMatches(byte[] data) { return data.LongLength == InstallerSize && Core.Hash(data) == InstallerHash; }
    }

    public static class Core
    {
        public const string ModName = "YxModDll-x64.dll";
        public const string HelperName = "YxMod-x64.exe";
        public const string ManifestName = "YxModDll-x64.manifest";
        public const string SetupName = "YxMod-x64-Setup.exe";
        public const string ComponentVersion = BuildInfo.Components;
        public const int ComponentUpgradeReady = 10;
        public const int InstalledOffline = 20;
        public static string PendingInstaller(string target) { return Path.Combine(target, @".yxmod-x64\pending", SetupName); }
        public static string PendingManifest(string target) { return Path.Combine(target, @".yxmod-x64\pending\upgrade.manifest"); }
        public static readonly string[] Sources = {
            "https://fxclient.oss-cn-beijing.aliyuncs.com/YxModDll/x64",
            "https://raw.githubusercontent.com/kang-png/YxModDll-Static/main/x64",
            "https://edgeone.gh-proxy.com/https://raw.githubusercontent.com/kang-png/YxModDll-Static/main/x64"
        };
        public static string Hash(byte[] bytes)
        {
            using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
        }
        public static string SafePath(string root, string relative)
        {
            string prefix = Path.GetFullPath(root).TrimEnd('\\') + "\\";
            if (Path.IsPathRooted(relative)) throw new InvalidDataException("安装资源路径异常。");
            string full = Path.GetFullPath(Path.Combine(prefix, relative.Replace('/', '\\')));
            if (!full.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("安装资源路径越界。");
            return full;
        }
        public static byte[] Resource(string name, string expected)
        {
            using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
            using (var memory = new MemoryStream())
            {
                if (stream == null) throw new InvalidDataException("缺少安装资源：" + name);
                stream.CopyTo(memory);
                byte[] data = memory.ToArray();
                if (Hash(data) != expected) throw new InvalidDataException("安装资源校验失败：" + name);
                return data;
            }
        }
        public static Dictionary<string, byte[]> Runtime(out RuntimeManifest manifest)
        {
            var files = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
            using (var zip = new ZipArchive(new MemoryStream(Resource("Runtime", BuildInfo.RuntimeHash))))
            foreach (var entry in zip.Entries)
            {
                if (entry.FullName.EndsWith("/")) continue;
                using (Stream source = entry.Open())
                using (var memory = new MemoryStream())
                { source.CopyTo(memory); files.Add(entry.FullName, memory.ToArray()); }
            }
            manifest = new JavaScriptSerializer().Deserialize<RuntimeManifest>(Encoding.UTF8.GetString(files["runtime-manifest.json"]));
            if (manifest.format != 1 || manifest.channel != "x64" || manifest.files.Length != files.Count - 1)
                throw new InvalidDataException("运行环境清单不完整。");
            foreach (var record in manifest.files)
            {
                byte[] data;
                if (!files.TryGetValue(record.path, out data) || data.LongLength != record.bytes || Hash(data) != record.sha256)
                    throw new InvalidDataException("运行环境校验失败：" + record.path);
            }
            files.Remove("runtime-manifest.json");
            return files;
        }
        public static void ValidateTarget(string target, RuntimeManifest manifest)
        {
            string exe = Path.Combine(target, "Human.exe"), version = Path.Combine(target, "BuildVersion.txt");
            if (!File.Exists(exe) || !File.Exists(version) || File.ReadAllText(version).Trim() != manifest.baseline_build)
                throw new InvalidOperationException("游戏版本不匹配。当前64位环境仅支持 " + manifest.baseline_build + "，未替换文件。");
            string main = Path.Combine(target, @"Human_Data\Managed\Assembly-CSharp.dll");
            if (!File.Exists(main) || Hash(File.ReadAllBytes(main)) != manifest.baseline_assembly_csharp_sha256)
                throw new InvalidOperationException("游戏主程序集与64位适配基线不同，未替换文件。");
        }
        public static void CheckNoGame(string target)
        {
            string exe = Path.GetFullPath(Path.Combine(target, "Human.exe"));
            foreach (var process in Process.GetProcessesByName("Human"))
            using (process)
            {
                try
                {
                    if (!process.HasExited && String.Equals(process.MainModule.FileName, exe, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException("这份游戏仍在运行，请先退出游戏。");
                }
                catch (System.ComponentModel.Win32Exception) { throw new InvalidOperationException("无法确认游戏是否已经退出，请关闭游戏后重新安装。"); }
            }
        }
        public static void WaitForGame(string target, int pid)
        {
            try
            {
                using (var process = Process.GetProcessById(pid))
                {
                    if (process.HasExited) return;
                    string exe = Path.GetFullPath(Path.Combine(target, "Human.exe"));
                    string actual;
                    try { actual = process.MainModule.FileName; }
                    catch (InvalidOperationException) { if (process.HasExited) return; throw; }
                    catch (System.ComponentModel.Win32Exception) { if (process.HasExited) return; throw; }
                    if (!String.Equals(actual, exe, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException("修复请求的游戏进程不匹配。");
                    if (!process.WaitForExit(30000)) throw new IOException("游戏尚未退出，未替换文件。");
                }
            }
            catch (ArgumentException) { } // The triggering process already exited.
        }
        public static void WriteAtomic(string path, byte[] content)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temporary = path + ".yx64-new";
            try
            {
                File.WriteAllBytes(temporary, content);
                if (Hash(File.ReadAllBytes(temporary)) != Hash(content)) throw new IOException("文件写入校验失败。");
                if (File.Exists(path)) File.Replace(temporary, path, null);
                else File.Move(temporary, path);
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }
        public static int Repair(string target, bool installHelper)
        {
            RuntimeManifest manifest;
            var files = Runtime(out manifest);
            ValidateTarget(target, manifest);
            CheckNoGame(target);
            files.Add("winhttp.dll", Resource("Guard", BuildInfo.GuardHash));
            files.Add("YXWIN64.dll", Resource("Loader", BuildInfo.LoaderHash));
            if (!File.Exists(Path.Combine(target, ModName))) files.Add(ModName, Resource("InitialMod", BuildInfo.ModHash));
            int changed = 0;
            // Validate every destination before replacing anything. The EXE is
            // written last, so an interrupted repair remains recoverable by x86.
            foreach (string name in files.Keys) SafePath(target, name);
            foreach (var item in files.OrderBy(item => item.Key == "Human.exe" ? 1 : 0))
            {
                string path = SafePath(target, item.Key);
                if (File.Exists(path) && Hash(File.ReadAllBytes(path)) == Hash(item.Value)) continue;
                WriteAtomic(path, item.Value); ++changed;
            }
            if (installHelper)
            {
                string self = Assembly.GetExecutingAssembly().Location;
                string destination = Path.Combine(target, HelperName);
                if (!String.Equals(Path.GetFullPath(self), Path.GetFullPath(destination), StringComparison.OrdinalIgnoreCase))
                    WriteAtomic(destination, File.ReadAllBytes(self));
            }
            return changed;
        }
        public static byte[] Download(string url, int timeout, int maximum)
        {
            var request = (HttpWebRequest)WebRequest.Create(url);
            request.Timeout = timeout; request.ReadWriteTimeout = timeout;
            request.UserAgent = "YxMod-x64/1";
            request.Headers[HttpRequestHeader.CacheControl] = "no-cache";
            using (var response = request.GetResponse())
            using (var stream = response.GetResponseStream())
            using (var memory = new MemoryStream())
            {
                byte[] buffer = new byte[16384]; int read;
                while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
                {
                    if (memory.Length + read > maximum) throw new InvalidDataException("下载内容超出更新清单大小。");
                    memory.Write(buffer, 0, read);
                }
                return memory.ToArray();
            }
        }
        public static bool ApplyComponentUpgrade(string target)
        {
            if (File.Exists(Path.Combine(target, "skip_update.flag"))) return false;
            string text = File.ReadAllText(PendingManifest(target));
            var manifest = ReleaseManifest.Parse(text);
            byte[] self = File.ReadAllBytes(Assembly.GetExecutingAssembly().Location);
            if (manifest.Components != ComponentVersion || !manifest.InstallerMatches(self))
                throw new InvalidDataException("配套组件安装器与更新清单不一致，未安装。");
            // The game and old updater have exited before this mode runs.
            byte[] mod = Resource("InitialMod", BuildInfo.ModHash);
            if (!manifest.Matches(mod)) throw new InvalidDataException("安装器内的 Mod 与更新清单不一致。");
            Repair(target, true);
            WriteAtomic(Path.Combine(target, ModName), mod);
            WriteAtomic(Path.Combine(target, ".yxmod-x64", ManifestName), Encoding.UTF8.GetBytes(text));
            File.WriteAllText(Path.Combine(target, ".yxmod-x64/update-success.stamp"), "x64");
            Log(target, "配套组件已更新：" + ComponentVersion);
            return true;
        }
        public static int Install(string target, string[] sources, Action<string> log)
        {
            RuntimeManifest manifest;
            Runtime(out manifest);
            ValidateTarget(target, manifest);
            CheckNoGame(target);
            // Check online before applying embedded components: an old installer
            // must hand off to the new bundle rather than restore its old runtime.
            return Update(target, sources, true, log, true);
        }
        public static void WaitForInstaller(int pid)
        {
            try
            {
                using (var process = Process.GetProcessById(pid))
                    if (!process.WaitForExit(30000)) throw new IOException("旧安装器尚未退出，未替换文件。");
            }
            catch (ArgumentException) { } // The launching installer already exited.
        }
        public static int Update(string target, string[] sources, bool force, Action<string> log, bool install = false)
        {
            string mod = Path.Combine(target, ModName);
            string state = Path.Combine(target, ".yxmod-x64");
            string receipt = Path.Combine(state, ManifestName);
            string stamp = Path.Combine(state, "update-success.stamp");
            if (!File.Exists(mod)) WriteAtomic(mod, Resource("InitialMod", BuildInfo.ModHash));
            if (File.Exists(Path.Combine(target, "skip_update.flag")))
            {
                if (install) Repair(target, true);
                log("检测到 skip_update.flag，已跳过联网更新。");
                return install ? InstalledOffline : 0;
            }
            ReleaseManifest installed = null;
            if (File.Exists(receipt))
            {
                try { installed = ReleaseManifest.Parse(File.ReadAllText(receipt)); }
                catch (Exception error)
                {
                    if (!(error is IOException || error is InvalidDataException || error is ArgumentException)) throw;
                    log("更新记录无效，重新检查：" + error.Message);
                }
            }
            byte[] current = File.ReadAllBytes(mod);
            if (!force && installed != null && installed.Matches(current) && File.Exists(stamp) &&
                DateTime.UtcNow >= File.GetLastWriteTimeUtc(stamp) && DateTime.UtcNow - File.GetLastWriteTimeUtc(stamp) < TimeSpan.FromHours(6)) return 0;
            foreach (string source in sources)
            {
                try
                {
                    string text = Encoding.UTF8.GetString(Download(source + "/" + ManifestName, 3000, 2048));
                    var manifest = ReleaseManifest.Parse(text);
                    if ((install || Core.Hash(current) == BuildInfo.ModHash) && manifest.Published < BuildInfo.Published)
                    { log("跳过早于安装包的镜像版本：" + source); continue; }
                    if (installed != null && manifest.Published < installed.Published && installed.Matches(File.ReadAllBytes(mod)))
                    { log("跳过旧镜像版本：" + source); continue; }
                    if (manifest.Components != null && manifest.Components != ComponentVersion)
                    {
                        string pending = PendingInstaller(target);
                        byte[] setup = File.Exists(pending) ? File.ReadAllBytes(pending) : new byte[0];
                        if (!manifest.InstallerMatches(setup))
                            setup = Download(source + "/versions/" + manifest.Version + "/" + manifest.InstallerHash + "/" + SetupName, 15000, (int)manifest.InstallerSize);
                        if (!manifest.InstallerMatches(setup)) throw new InvalidDataException("配套组件安装器 SHA-256 或大小不匹配。");
                        WriteAtomic(pending, setup);
                        WriteAtomic(PendingManifest(target), Encoding.UTF8.GetBytes(text));
                        log(install ? "已下载新版配套组件，将由新版安装器继续安装。" : "配套组件有更新，安装器已下载；等待游戏退出后安装。");
                        return ComponentUpgradeReady;
                    }
                    byte[] data = current;
                    if (!manifest.Matches(data))
                    {
                        data = Download(source + "/versions/" + manifest.Version + "/" + manifest.Hash + "/" + ModName, 15000, (int)manifest.Size);
                        if (!manifest.Matches(data)) throw new InvalidDataException("更新 DLL 的大小或 SHA-256 不匹配。");
                    }
                    if (install) Repair(target, true);
                    if (!manifest.Matches(File.ReadAllBytes(mod)))
                    {
                        WriteAtomic(mod, data);
                        log("已更新 x64 DLL：" + manifest.Version);
                    }
                    Directory.CreateDirectory(state);
                    WriteAtomic(receipt, Encoding.UTF8.GetBytes(text));
                    File.WriteAllText(stamp, "x64");
                    if (install) log("已安装并校验在线最新版：" + manifest.Version);
                    return 0;
                }
                catch (Exception error)
                {
                    if (!(error is WebException || error is IOException || error is InvalidDataException || error is ArgumentException)) throw;
                    log(source + "：" + error.Message);
                }
            }
            if (install)
            {
                if (installed != null && installed.Published > BuildInfo.Published && installed.Matches(File.ReadAllBytes(mod)))
                {
                    // Keep a verified newer installation, including its runtime.
                    if (installed.Components == ComponentVersion) Repair(target, true);
                    log("更新源暂不可用，保留已校验的较新版 Mod 和配套组件。");
                }
                else
                {
                    Repair(target, true);
                    WriteAtomic(mod, Resource("InitialMod", BuildInfo.ModHash));
                    if (File.Exists(receipt)) File.Delete(receipt);
                    if (File.Exists(stamp)) File.Delete(stamp);
                    log("更新源暂不可用，已安装内置 Mod 和配套组件；尚未确认在线最新版。");
                }
                return InstalledOffline;
            }
            log("更新源暂不可用，继续使用已有的 x64 DLL。");
            return 0;
        }
        public static void Log(string target, string message)
        {
            string directory = Path.Combine(target, ".yxmod-x64");
            Directory.CreateDirectory(directory);
            File.AppendAllText(Path.Combine(directory, "bootstrap.log"), DateTime.Now.ToString("s") + " " + message + Environment.NewLine, Encoding.UTF8);
        }
    }

    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            Application.EnableVisualStyles();
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
            string target = null;
            try
            {
                if (!Environment.Is64BitOperatingSystem) throw new InvalidOperationException("YxMod x64 需要64位 Windows。");
                string mode = args.Length == 0 ? "--install" : args[0];
                if (mode != "--install" && mode != "--repair" && mode != "--update" && mode != "--upgrade" && mode != "--install-upgrade") throw new ArgumentException("启动参数错误。");
                if (args.Length > 1) target = Path.GetFullPath(args[1]);
                else
                {
                    var games = SteamFinder.Find(SteamFinder.Roots(), delegate { });
                    if (games.Count == 0) throw new DirectoryNotFoundException("没有找到 Steam 安装的 Human: Fall Flat。");
                    target = games[0].Path;
                }
                string identity = Core.Hash(Encoding.UTF8.GetBytes(target.ToUpperInvariant())).Substring(0, 24);
                using (var mutex = new Mutex(false, "Local\\YxMod-x64-" + identity))
                {
                    bool acquired;
                    try { acquired = mutex.WaitOne(45000); } catch (AbandonedMutexException) { acquired = true; }
                    if (!acquired) throw new IOException("另一个 YxMod x64 安装或更新仍在进行。");
                    try
                    {
                        if (mode == "--repair" || mode == "--upgrade")
                        {
                            if (args.Length != 3) throw new ArgumentException("修复请求缺少游戏进程。");
                            Core.WaitForGame(target, Int32.Parse(args[2], CultureInfo.InvariantCulture));
                        }
                        if (mode == "--install-upgrade")
                        {
                            if (args.Length != 3) throw new ArgumentException("安装交接缺少旧安装器进程。");
                            Core.WaitForInstaller(Int32.Parse(args[2], CultureInfo.InvariantCulture));
                        }
                        if (mode == "--update") return Core.Update(target, Core.Sources, false, message => Core.Log(target, message));
                        else if (mode == "--upgrade" || mode == "--install-upgrade")
                        {
                            if (Core.ApplyComponentUpgrade(target))
                                MessageBox.Show("YxMod 配套组件已更新完成，请重新从 Steam 启动游戏。", "YxMod x64", MessageBoxButtons.OK, MessageBoxIcon.Information);
                        }
                        else
                        {
                            int result;
                            string installStatus = null;
                            if (mode == "--install")
                            {
                                result = Core.Install(target, Core.Sources, message =>
                                {
                                    installStatus = message;
                                    Core.Log(target, message);
                                });
                                if (result == Core.ComponentUpgradeReady)
                                {
                                    var start = new ProcessStartInfo(Core.PendingInstaller(target),
                                        "--install-upgrade \"" + target + "\" " + Process.GetCurrentProcess().Id)
                                    { UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden };
                                    using (var child = Process.Start(start)) { }
                                    return 0;
                                }
                            }
                            else
                            {
                                int changed = Core.Repair(target, false);
                                Core.Log(target, "64位运行环境就绪，修复文件数：" + changed);
                                result = 0;
                            }
                            MessageBox.Show(mode == "--repair" ?
                                "YxMod 运行环境已修复，请重新从 Steam 启动游戏。" :
                                (result == Core.InstalledOffline ? "YxMod x64 安装完成，但未确认在线最新版。\r\n" + installStatus : "YxMod x64 在线最新版已安装完成。") +
                                "\r\n以后从 Steam 正常启动。\r\n请保持 YxMod-x64.exe 和 winhttp.dll 留在游戏目录。",
                                "YxMod x64", MessageBoxButtons.OK, MessageBoxIcon.Information);
                        }
                    }
                    finally { mutex.ReleaseMutex(); }
                }
                return 0;
            }
            catch (Exception error)
            {
                MessageBox.Show(error.Message, "YxMod x64 未完成", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }
        }
    }
}
