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
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Hff64Installer;

namespace YxMod64
{
    public sealed class UpdateProgress
    {
        public readonly string Stage;
        public readonly long Received, Total;
        public UpdateProgress(string stage, long received = 0, long total = 0)
        { Stage = stage; Received = received; Total = total; }
    }

    // A separate STA message loop keeps the window responsive while startup
    // owns its mutex and performs synchronous installation work.
    internal sealed class ProgressWindow : IDisposable
    {
        private readonly object sync = new object();
        private UpdateProgress latest = new UpdateProgress("正在检查更新…");
        private bool finished;
        private readonly Thread thread;
        private readonly CancellationTokenSource cancellation = new CancellationTokenSource();
        public CancellationToken Token { get { return cancellation.Token; } }
        public void Report(UpdateProgress value) { lock (sync) latest = value; }
        public ProgressWindow(bool startup)
        {
            thread = new Thread(() =>
            {
                using (var form = new Form { Text = "YxMod x64 — " + (startup ? "启动前更新" : "安装更新"),
                    ClientSize = new System.Drawing.Size(480, 175), StartPosition = FormStartPosition.CenterScreen,
                    FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = true })
                using (var timer = new System.Windows.Forms.Timer { Interval = 100 })
                {
                    form.Icon = System.Drawing.Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location);
                    var stage = new Label { Left = 20, Top = 18, Width = 440, Height = 22 };
                    var bar = new ProgressBar { Left = 20, Top = 46, Width = 440, Height = 22, Style = ProgressBarStyle.Marquee };
                    var details = new Label { Left = 20, Top = 77, Width = 440, Height = 22 };
                    var hint = new Label { Left = 20, Top = 125, Width = 290, Height = 35,
                        Text = startup ? "更新完成后将自动继续启动游戏。" : "正在准备安装，请稍候。" };
                    var skip = new Button { Left = 325, Top = 119, Width = 135, Height = 30,
                        Text = startup ? "跳过本次更新" : "取消安装" };
                    Action cancel = () => { skip.Enabled = false; hint.Text = "正在停止下载，请稍候…"; cancellation.Cancel(); };
                    skip.Click += (sender, args) => cancel();
                    form.FormClosing += (sender, args) =>
                    {
                        lock (sync) { if (finished) return; }
                        args.Cancel = true; cancel();
                    };
                    form.Controls.AddRange(new Control[] { stage, bar, details, hint, skip });
                    var elapsed = Stopwatch.StartNew();
                    string lastStage = null; long lastBytes = 0; double lastTime = 0, speed = 0;
                    timer.Tick += (sender, args) =>
                    {
                        UpdateProgress value;
                        lock (sync) { if (finished) { form.Close(); Application.ExitThread(); return; } value = latest; }
                        if (!form.Visible && elapsed.ElapsedMilliseconds >= 500) form.Show();
                        stage.Text = value.Stage;
                        if (lastStage != value.Stage || value.Received < lastBytes)
                        { lastStage = value.Stage; lastBytes = 0; lastTime = elapsed.Elapsed.TotalSeconds; speed = 0; }
                        double now = elapsed.Elapsed.TotalSeconds;
                        if (now - lastTime >= 0.5)
                        { speed = (value.Received - lastBytes) / (now - lastTime); lastBytes = value.Received; lastTime = now; }
                        bar.Style = value.Total > 0 ? ProgressBarStyle.Continuous : ProgressBarStyle.Marquee;
                        if (value.Total > 0)
                        {
                            int percent = (int)Math.Min(100, value.Received * 100 / value.Total);
                            bar.Value = percent;
                            details.Text = String.Format("{0}%   {1:F2} / {2:F2} MB   {3:F0} KB/s", percent,
                                value.Received / 1048576.0, value.Total / 1048576.0, speed / 1024.0);
                        }
                        else details.Text = "正在处理，请稍候…";
                    };
                    timer.Start();
                    Application.Run();
                }
            });
            thread.IsBackground = true; thread.SetApartmentState(ApartmentState.STA); thread.Start();
        }
        public void Dispose()
        {
            lock (sync) { if (finished) return; finished = true; }
            thread.Join(); cancellation.Dispose();
        }
    }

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
    public static class Core
    {
        public const string ModName = "YxModDll-x64.dll";
        public const string HelperName = "YxMod-x64.exe";
        public const string ManifestName = "YxModDll-x64.manifest";
        public const string SetupName = "YxMod-x64-Setup.exe";
        public const string ComponentVersion = BuildInfo.Components;
        public const string UpdaterVersion = BuildInfo.Updater;
        public const int ComponentUpgradeReady = 10;
        public const int SelfUpdateReady = 11;
        public const int InstalledOffline = 20;
        public static string PendingInstaller(string target) { return Path.Combine(target, @".yxmod-x64\pending", SetupName); }
        public static string PendingManifest(string target) { return Path.Combine(target, @".yxmod-x64\pending\upgrade.manifest"); }
        public static string PendingUpdater(string target) { return Path.Combine(target, @".yxmod-x64\pending\updater", SetupName); }
        public static string PendingUpdaterManifest(string target) { return Path.Combine(target, @".yxmod-x64\pending\updater\upgrade.manifest"); }
        public static readonly string[] Sources = {
            "https://download.mc1.top/x64",
            "https://cdn.mc1.top/x64",
            "http://cdn2.mc1.top/x64",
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
        public static void WaitForGame(string target, int pid, int timeout = 30000)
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
                    if (!process.WaitForExit(timeout)) throw new IOException("游戏尚未退出，未替换文件。");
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
            files.Add(".yxmod-x64/assets/" + BuildInfo.AssetsHash + "/" + ReleaseManifest.AssetsName, Resource("Assets", BuildInfo.AssetsHash));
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
                WriteHelperReceipt(target, File.ReadAllBytes(self));
            }
            return changed;
        }
        private static void EnsureAssets(string target, ReleaseManifest manifest, string source, Action<UpdateProgress> progress, CancellationToken cancellation)
        {
            if (manifest.AssetsInstalled(target)) return;
            byte[] data;
            if (manifest.AssetsHash == BuildInfo.AssetsHash)
                data = Resource("Assets", BuildInfo.AssetsHash);
            else
                data = Download(source + "/assets/" + manifest.AssetsHash + "/" + ReleaseManifest.AssetsName, 15000, (int)manifest.AssetsSize,
                    (received, total) => { if (progress != null) progress(new UpdateProgress("正在下载离线资源", received, total)); }, cancellation);
            cancellation.ThrowIfCancellationRequested();
            if (!manifest.AssetsMatch(data)) throw new InvalidDataException("离线资源的大小或 SHA-256 不匹配。");
            WriteAtomic(ReleaseManifest.AssetsPath(target, manifest.AssetsHash), data);
        }
        private static HttpWebRequest DownloadRequest(string url, int timeout)
        {
            var request = (HttpWebRequest)WebRequest.Create(url);
            request.Timeout = timeout; request.ReadWriteTimeout = timeout;
            request.UserAgent = "YxMod-x64/1";
            request.Headers[HttpRequestHeader.CacheControl] = "no-cache";
            request.ServicePoint.ConnectionLimit = Math.Max(4, request.ServicePoint.ConnectionLimit);
            return request;
        }
        public static byte[] Download(string url, int timeout, int maximum,
            Action<long, long> progress = null, CancellationToken cancellation = default(CancellationToken))
        {
            cancellation.ThrowIfCancellationRequested();
            if (progress != null) progress(0, maximum);
            var request = DownloadRequest(url, timeout);
            // Large immutable files use four connections; servers ignoring Range
            // keep their original response and are read as a single stream.
            bool parallel = maximum >= 1024 * 1024;
            int part = maximum / 4;
            if (parallel) request.AddRange(0, part - 1);
            using (cancellation.Register(request.Abort))
            using (var response = (HttpWebResponse)request.GetResponse())
            {
                if (parallel && response.StatusCode == HttpStatusCode.PartialContent)
                {
                    byte[] data = new byte[maximum]; long received = 0;
                    object progressLock = new object();
                    using (var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellation))
                    {
                        Action<HttpWebResponse, int, int> readPart = (reply, start, count) =>
                        {
                            if (reply.StatusCode != HttpStatusCode.PartialContent ||
                                reply.Headers[HttpResponseHeader.ContentRange] != String.Format(CultureInfo.InvariantCulture,
                                    "bytes {0}-{1}/{2}", start, start + count - 1, maximum))
                                throw new InvalidDataException("分段下载范围与更新清单不匹配。");
                            using (var input = reply.GetResponseStream())
                            {
                                int offset = start, read;
                                while (offset < start + count && (read = input.Read(data, offset, Math.Min(65536, start + count - offset))) > 0)
                                {
                                    stop.Token.ThrowIfCancellationRequested(); offset += read;
                                    lock (progressLock) { received += read; if (progress != null) progress(received, maximum); }
                                }
                                if (offset != start + count || input.ReadByte() != -1) throw new InvalidDataException("分段下载大小不匹配。");
                            }
                        };
                        var tasks = new Task[4];
                        for (int index = 0; index < 4; ++index)
                        {
                            int start = index * part, count = index == 3 ? maximum - start : part;
                            tasks[index] = Task.Run(() =>
                            {
                                try
                                {
                                    if (start == 0)
                                    {
                                        using (stop.Token.Register(request.Abort)) readPart(response, start, count);
                                    }
                                    else
                                    {
                                        var segment = DownloadRequest(url, timeout); segment.AddRange(start, start + count - 1);
                                        using (stop.Token.Register(segment.Abort))
                                        using (var reply = (HttpWebResponse)segment.GetResponse()) readPart(reply, start, count);
                                    }
                                }
                                catch { stop.Cancel(); throw; }
                            });
                        }
                        try { Task.WaitAll(tasks); }
                        catch (AggregateException error)
                        {
                            cancellation.ThrowIfCancellationRequested();
                            var errors = error.Flatten().InnerExceptions;
                            throw errors.FirstOrDefault(item => !(item is OperationCanceledException) &&
                                !(item is WebException && ((WebException)item).Status == WebExceptionStatus.RequestCanceled)) ?? errors[0];
                        }
                    }
                    return data;
                }
                if (response.StatusCode != HttpStatusCode.OK || response.ContentLength > maximum)
                    throw new InvalidDataException("下载响应或内容大小无效。");
                return ReadDownload(response, maximum, progress, cancellation);
            }
        }
        private static byte[] ReadDownload(HttpWebResponse response, int maximum, Action<long, long> progress, CancellationToken cancellation)
        {
            using (var stream = response.GetResponseStream())
            using (var memory = new MemoryStream(response.ContentLength > 0 ? (int)response.ContentLength : 0))
            {
                long total = response.ContentLength > 0 ? response.ContentLength : maximum;
                if (progress != null) progress(0, total);
                byte[] buffer = new byte[65536]; int read;
                while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
                {
                    cancellation.ThrowIfCancellationRequested();
                    if (memory.Length + read > maximum) throw new InvalidDataException("下载内容超出更新清单大小。");
                    memory.Write(buffer, 0, read);
                    if (progress != null) progress(memory.Length, total);
                }
                return memory.ToArray();
            }
        }
        public static bool ApplyComponentUpgrade(string target, string manifestPath = null)
        {
            if (File.Exists(Path.Combine(target, "skip_update.flag"))) return false;
            string text = File.ReadAllText(manifestPath ?? PendingManifest(target));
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
        private static void WriteHelperReceipt(string target, byte[] data)
        {
            WriteAtomic(Path.Combine(target, ".yxmod-x64", "updater.receipt"), Encoding.ASCII.GetBytes(
                "updater=" + UpdaterVersion + "\nsha256=" + Hash(data) + "\n"));
        }
        public static bool ApplyBridgeHelper(string target, string manifestPath)
        {
            if (File.Exists(Path.Combine(target, "skip_update.flag"))) return false;
            var manifest = ReleaseManifest.Parse(File.ReadAllText(manifestPath));
            byte[] self = File.ReadAllBytes(Assembly.GetExecutingAssembly().Location);
            if (manifest.Updater != UpdaterVersion || manifest.Components != ComponentVersion || !manifest.InstallerMatches(self))
                throw new InvalidDataException("Mod 下载的安装器与清单不一致。");
            string receipt = Path.Combine(target, ".yxmod-x64", ManifestName);
            if (File.Exists(receipt) && ReleaseManifest.Parse(File.ReadAllText(receipt)).Published > manifest.Published)
            { Log(target, "Mod 桥接安装器已过期，保留较新安装。"); return false; }
            RuntimeManifest runtime;
            Runtime(out runtime); ValidateTarget(target, runtime);
            WriteAtomic(Path.Combine(target, HelperName), self);
            WriteHelperReceipt(target, self);
            Log(target, "Mod 已在游戏运行中更新更新器；运行组件等待游戏退出后更新。");
            return true;
        }
        public static bool ApplySelfUpdate(string target)
        {
            if (File.Exists(Path.Combine(target, "skip_update.flag"))) return false;
            var manifest = ReleaseManifest.Parse(File.ReadAllText(PendingUpdaterManifest(target)));
            byte[] self = File.ReadAllBytes(Assembly.GetExecutingAssembly().Location);
            if (manifest.Components != ComponentVersion || manifest.Updater != UpdaterVersion || !manifest.InstallerMatches(self))
                throw new InvalidDataException("更新器与已校验清单不一致，未替换。");
            // The native gate has waited for the previous helper to exit. Only
            // its EXE is replaced here; loaded engine/native files stay in place.
            WriteAtomic(Path.Combine(target, HelperName), self);
            WriteHelperReceipt(target, self);
            Log(target, "更新器已自我更新：" + UpdaterVersion);
            return true;
        }
        public static int Install(string target, string[] sources, Action<string> log,
            Action<UpdateProgress> progress = null, CancellationToken cancellation = default(CancellationToken))
        {
            RuntimeManifest manifest;
            Runtime(out manifest);
            ValidateTarget(target, manifest);
            CheckNoGame(target);
            // Check online before applying embedded components: an old installer
            // must hand off to the new bundle rather than restore its old runtime.
            return Update(target, sources, true, log, true, progress, cancellation);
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
        public static int Update(string target, string[] sources, bool force, Action<string> log, bool install = false,
            Action<UpdateProgress> progress = null, CancellationToken cancellation = default(CancellationToken))
        {
            string mod = Path.Combine(target, ModName);
            string state = Path.Combine(target, ".yxmod-x64");
            string receipt = Path.Combine(state, ManifestName);
            string stamp = Path.Combine(state, "update-success.stamp");
            if (!File.Exists(mod)) WriteAtomic(mod, Resource("InitialMod", BuildInfo.ModHash));
            // Offline recovery is local and also works with skip_update.flag.
            string bundledAssets = ReleaseManifest.AssetsPath(target, BuildInfo.AssetsHash);
            if (!ReleaseManifest.FileMatches(bundledAssets, BuildInfo.AssetsSize, BuildInfo.AssetsHash))
                WriteAtomic(bundledAssets, Resource("Assets", BuildInfo.AssetsHash));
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
            bool oldLoader = File.Exists(Path.Combine(target, "YXWIN64.dll")) && Hash(File.ReadAllBytes(Path.Combine(target, "YXWIN64.dll"))) != BuildInfo.LoaderHash;
            if (!force && !oldLoader && installed != null && installed.Matches(current) &&
                (installed.Components == null || installed.Components == ComponentVersion) &&
                (installed.Updater == null || installed.Updater == UpdaterVersion) && installed.AssetsInstalled(target) &&
                installed.Files.Where(f => f.When == "startup").All(f => f.Installed(target)) && File.Exists(stamp) &&
                DateTime.UtcNow >= File.GetLastWriteTimeUtc(stamp) && DateTime.UtcNow - File.GetLastWriteTimeUtc(stamp) < TimeSpan.FromHours(6)) return 0;
            foreach (string source in sources)
            {
                try
                {
                    cancellation.ThrowIfCancellationRequested();
                    if (progress != null) progress(new UpdateProgress("正在检查更新：" + new Uri(source).Host));
                    string text = Encoding.UTF8.GetString(Download(ReleaseSources.ManifestSource(source) + "/" + ManifestName, 3000, ReleaseManifest.MaximumBytes, null, cancellation));
                    var manifest = ReleaseManifest.Parse(text);
                    if ((install || Core.Hash(current) == BuildInfo.ModHash) && manifest.Published < BuildInfo.Published)
                    { log("跳过早于安装包的镜像版本：" + source); continue; }
                    if (installed != null && manifest.Published < installed.Published && installed.Matches(File.ReadAllBytes(mod)))
                    { log("跳过旧镜像版本：" + source); continue; }
                    if (manifest.Components != null && (manifest.Components != ComponentVersion || oldLoader ||
                        (installed != null && installed.Components != null && installed.Components != manifest.Components)))
                    {
                        string pending = PendingInstaller(target);
                        byte[] setup = File.Exists(pending) ? File.ReadAllBytes(pending) : new byte[0];
                        if (!manifest.InstallerMatches(setup))
                            setup = Download(source + "/versions/" + manifest.Version + "/" + manifest.InstallerHash + "/" + SetupName, 15000, (int)manifest.InstallerSize,
                                (received, total) => { if (progress != null) progress(new UpdateProgress("正在下载配套组件", received, total)); }, cancellation);
                        cancellation.ThrowIfCancellationRequested();
                        if (progress != null) progress(new UpdateProgress("正在校验配套组件…"));
                        if (!manifest.InstallerMatches(setup)) throw new InvalidDataException("配套组件安装器 SHA-256 或大小不匹配。");
                        WriteAtomic(pending, setup);
                        WriteAtomic(PendingManifest(target), Encoding.UTF8.GetBytes(text));
                        log(install ? "已下载新版配套组件，将由新版安装器继续安装。" : "配套组件有更新，安装器已下载；等待游戏退出后安装。");
                        return ComponentUpgradeReady;
                    }
                    if (manifest.Updater != null && manifest.Updater != UpdaterVersion)
                    {
                        string pending = PendingUpdater(target);
                        byte[] setup = File.Exists(pending) ? File.ReadAllBytes(pending) : new byte[0];
                        if (!manifest.InstallerMatches(setup))
                            setup = Download(source + "/versions/" + manifest.Version + "/" + manifest.InstallerHash + "/" + SetupName, 15000, (int)manifest.InstallerSize,
                                (received, total) => { if (progress != null) progress(new UpdateProgress("正在更新更新器", received, total)); }, cancellation);
                        cancellation.ThrowIfCancellationRequested();
                        if (!manifest.InstallerMatches(setup)) throw new InvalidDataException("新版更新器 SHA-256 或大小不匹配。");
                        WriteAtomic(pending, setup);
                        WriteAtomic(PendingUpdaterManifest(target), Encoding.UTF8.GetBytes(text));
                        log("新版更新器已校验，将退出旧进程并接管本次更新。");
                        return SelfUpdateReady;
                    }
                    byte[] data = current;
                    if (!manifest.Matches(data))
                    {
                        data = Download(source + "/versions/" + manifest.Version + "/" + manifest.Hash + "/" + ModName, 15000, (int)manifest.Size,
                            (received, total) => { if (progress != null) progress(new UpdateProgress("正在下载 YxMod", received, total)); }, cancellation);
                        if (progress != null) progress(new UpdateProgress("正在校验 YxMod…"));
                        if (!manifest.Matches(data)) throw new InvalidDataException("更新 DLL 的大小或 SHA-256 不匹配。");
                    }
                    cancellation.ThrowIfCancellationRequested();
                    // Install a verified, immutable resource version before the
                    // DLL that needs it. Existing DLLs keep their own version.
                    EnsureAssets(target, manifest, source, progress, cancellation);
                    var pendingFiles = ComponentStore.Prepare(target, manifest.Files, item =>
                        Download(item.Source(source), 15000, (int)item.Size,
                            (received, total) => { if (progress != null) progress(new UpdateProgress("正在下载组件：" + item.Id, received, total)); }, cancellation));
                    if (progress != null) progress(new UpdateProgress(install ? "正在安装已校验文件…" : "正在完成更新，即将启动游戏…"));
                    if (install) Repair(target, true);
                    bool modChanged = !manifest.Matches(File.ReadAllBytes(mod));
                    if (modChanged) pendingFiles.Add(new KeyValuePair<ComponentFile, byte[]>(
                        new ComponentFile { Id = "mod", Path = ModName, Hash = manifest.Hash, Size = manifest.Size, When = "startup" }, data));
                    cancellation.ThrowIfCancellationRequested();
                    ComponentStore.Commit(target, pendingFiles, delegate { });
                    if (modChanged) log("已更新 x64 DLL：" + manifest.Version);
                    Directory.CreateDirectory(state);
                    WriteAtomic(receipt, Encoding.UTF8.GetBytes(text));
                    File.WriteAllText(stamp, "x64");
                    if (install) log("已安装并校验在线最新版：" + manifest.Version);
                    return 0;
                }
                catch (Exception error)
                {
                    cancellation.ThrowIfCancellationRequested();
                    if (!(error is WebException || error is IOException || error is InvalidDataException || error is ArgumentException)) throw;
                    log(source + "：" + error.Message);
                }
            }
            cancellation.ThrowIfCancellationRequested();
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
            string mode = args.Length == 0 ? "--install" : args[0];
            try
            {
                if (!Environment.Is64BitOperatingSystem) throw new InvalidOperationException("YxMod x64 需要64位 Windows。");
                if (mode != "--install" && mode != "--repair" && mode != "--update" && mode != "--upgrade" && mode != "--install-upgrade" && mode != "--self-update" && mode != "--self-install" && mode != "--bridge-upgrade") throw new ArgumentException("启动参数错误。");
                if (args.Length > 1) target = Path.GetFullPath(args[1]);
                else
                {
                    var games = SteamFinder.Find(SteamFinder.Roots(), delegate { });
                    if (games.Count == 0) throw new DirectoryNotFoundException("没有找到 Steam 安装的 Human: Fall Flat。");
                    target = games[0].Path;
                }
                string identity = Core.Hash(Encoding.UTF8.GetBytes(target.ToUpperInvariant())).Substring(0, 24);
                if (mode == "--bridge-upgrade")
                {
                    if (args.Length != 3) throw new ArgumentException("Mod 升级请求缺少游戏进程。");
                    using (var bridgeMutex = new Mutex(false, "Local\\YxMod-x64-bridge-" + identity))
                    {
                        bool ownsBridge;
                        try { ownsBridge = bridgeMutex.WaitOne(0); } catch (AbandonedMutexException) { ownsBridge = true; }
                        if (!ownsBridge) return 0;
                        try
                        {
                            string bridgeManifest = Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location), "upgrade.manifest");
                            // Do not hold the normal startup mutex while waiting
                            // for a game session that can last several hours.
                            using (var updateMutex = new Mutex(false, "Local\\YxMod-x64-" + identity))
                            {
                                bool ownsUpdate;
                                try { ownsUpdate = updateMutex.WaitOne(45000); } catch (AbandonedMutexException) { ownsUpdate = true; }
                                if (!ownsUpdate) throw new IOException("另一个更新尚未完成。");
                                try { if (!Core.ApplyBridgeHelper(target, bridgeManifest)) return 0; }
                                finally { updateMutex.ReleaseMutex(); }
                                Core.WaitForGame(target, Int32.Parse(args[2], CultureInfo.InvariantCulture), Timeout.Infinite);
                                try { ownsUpdate = updateMutex.WaitOne(45000); } catch (AbandonedMutexException) { ownsUpdate = true; }
                                if (!ownsUpdate) throw new IOException("另一个更新尚未完成。");
                                try
                                {
                                    var staged = ReleaseManifest.Parse(File.ReadAllText(bridgeManifest));
                                    string receipt = Path.Combine(target, ".yxmod-x64", Core.ManifestName);
                                    if (!File.Exists(receipt) || ReleaseManifest.Parse(File.ReadAllText(receipt)).Published <= staged.Published)
                                        Core.ApplyComponentUpgrade(target, bridgeManifest);
                                }
                                finally { updateMutex.ReleaseMutex(); }
                            }
                        }
                        finally { bridgeMutex.ReleaseMutex(); }
                    }
                    return 0;
                }
                using (var progress = mode == "--update" || mode == "--install" || mode == "--self-update" || mode == "--self-install" ? new ProgressWindow(mode == "--update" || mode == "--self-update") : null)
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
                        if (mode == "--install-upgrade" || mode == "--self-install")
                        {
                            if (args.Length != 3) throw new ArgumentException("安装交接缺少旧安装器进程。");
                            Core.WaitForInstaller(Int32.Parse(args[2], CultureInfo.InvariantCulture));
                        }
                        if (mode == "--self-update" || mode == "--self-install")
                        {
                            progress.Token.ThrowIfCancellationRequested();
                            progress.Report(new UpdateProgress("正在安装新版更新器…"));
                            Core.ApplySelfUpdate(target);
                        }
                        if (mode == "--update" || mode == "--self-update")
                        {
                            int result = Core.Update(target, Core.Sources, mode == "--self-update", message => Core.Log(target, message), false, progress.Report, progress.Token);
                            if (mode == "--self-update" && result == Core.SelfUpdateReady)
                            { Core.Log(target, "更新器版本在交接期间再次变化，下次启动再更新。"); return 0; }
                            return result;
                        }
                        else if (mode == "--upgrade" || mode == "--install-upgrade")
                        {
                            if (Core.ApplyComponentUpgrade(target))
                                MessageBox.Show("YxMod 配套组件已更新完成，请重新从 Steam 启动游戏。", "YxMod x64", MessageBoxButtons.OK, MessageBoxIcon.Information);
                        }
                        else
                        {
                            int result;
                            string installStatus = null;
                            if (mode == "--install" || mode == "--self-install")
                            {
                                result = Core.Install(target, Core.Sources, message =>
                                {
                                    installStatus = message;
                                    Core.Log(target, message);
                                }, progress.Report, progress.Token);
                                if (result == Core.ComponentUpgradeReady || result == Core.SelfUpdateReady)
                                {
                                    if (mode == "--self-install" && result == Core.SelfUpdateReady)
                                        throw new IOException("更新器版本在交接期间再次变化，请重新运行安装器。");
                                    var start = new ProcessStartInfo(result == Core.SelfUpdateReady ? Core.PendingUpdater(target) : Core.PendingInstaller(target),
                                        (result == Core.SelfUpdateReady ? "--self-install \"" : "--install-upgrade \"") + target + "\" " + Process.GetCurrentProcess().Id)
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
                            if (progress != null) progress.Dispose();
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
            catch (OperationCanceledException)
            {
                bool startup = mode == "--update" || mode == "--self-update";
                if (target != null) Core.Log(target, startup ? "玩家跳过本次更新，继续启动游戏。" : "用户取消安装。");
                return startup ? 0 : 1;
            }
            catch (Exception error)
            {
                if (mode == "--bridge-upgrade" && target != null)
                { Core.Log(target, "Mod 桥接升级失败：" + error.Message); return 1; }
                MessageBox.Show(error.Message, "YxMod x64 未完成", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }
        }
    }
}
