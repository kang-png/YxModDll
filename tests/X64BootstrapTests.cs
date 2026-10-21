using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using YxMod64;

internal static class X64BootstrapTests
{
    private static readonly List<string> passed = new List<string>();
    private sealed class Server : IDisposable
    {
        private readonly TcpListener listener;
        private readonly Thread thread;
        public readonly string Url;
        public readonly List<string> Requests = new List<string>();
        public int MaxConcurrent;
        private int active;
        private readonly List<Thread> clients = new List<Thread>();
        public Server(Dictionary<string, byte[]> routes, bool ranges = false, int delay = 0, bool badRange = false, bool truncated = false, bool chunked = false)
        {
            listener = new TcpListener(IPAddress.Loopback, 0); listener.Start();
            Url = "http://127.0.0.1:" + ((IPEndPoint)listener.LocalEndpoint).Port;
            thread = new Thread(() =>
            {
                try
                {
                    while (true)
                    {
                        var client = listener.AcceptTcpClient();
                        var worker = new Thread(() =>
                        {
                        try
                        {
                        using (client)
                        using (var stream = client.GetStream())
                        {
                        lock (Requests) { ++active; MaxConcurrent = Math.Max(active, MaxConcurrent); }
                        var reader = new StreamReader(stream, Encoding.ASCII, false, 1024, true);
                        string first = reader.ReadLine();
                        if (first == null) return;
                        string path = first.Split(' ')[1]; lock (Requests) Requests.Add(path);
                        string line, range = null;
                        while (!String.IsNullOrEmpty(line = reader.ReadLine()))
                            if (line.StartsWith("Range:", StringComparison.OrdinalIgnoreCase)) range = line.Substring(6).Trim();
                        byte[] data; bool found = routes.TryGetValue(path, out data);
                        if (!found) data = new byte[0];
                        int start = 0, count = data.Length;
                        bool partial = found && ranges && range != null;
                        if (partial)
                        {
                            var match = Regex.Match(range, @"bytes=(\d+)-(\d+)");
                            start = Int32.Parse(match.Groups[1].Value); count = Int32.Parse(match.Groups[2].Value) - start + 1;
                        }
                        string headers = chunked ? "Transfer-Encoding: chunked\r\n" : "Content-Length: " + count + "\r\n";
                        if (partial) headers += String.Format("Content-Range: bytes {0}-{1}/{2}\r\n", start + (badRange ? 1 : 0), start + count - 1, data.Length);
                        byte[] header = Encoding.ASCII.GetBytes("HTTP/1.1 " + (!found ? "404 Not Found" : partial ? "206 Partial Content" : "200 OK") + "\r\n" + headers + "Connection: close\r\n\r\n");
                        stream.Write(header, 0, header.Length);
                        int end = start + (truncated ? count / 2 : count);
                        for (int offset = start; offset < end;)
                        {
                            if (delay > 0) Thread.Sleep(delay);
                            int length = Math.Min(16384, end - offset);
                            if (chunked) { byte[] size = Encoding.ASCII.GetBytes(length.ToString("x") + "\r\n"); stream.Write(size, 0, size.Length); }
                            stream.Write(data, offset, length); offset += length;
                            if (chunked) stream.Write(new byte[] { 13, 10 }, 0, 2);
                        }
                        if (chunked) { byte[] endChunk = Encoding.ASCII.GetBytes("0\r\n\r\n"); stream.Write(endChunk, 0, endChunk.Length); }
                        }
                        }
                        catch (IOException) { } // Client cancellation closes the connection.
                        catch (SocketException) { }
                        finally { lock (Requests) --active; }
                        });
                        worker.IsBackground = true; clients.Add(worker); worker.Start();
                    }
                }
                catch (SocketException) { }
                catch (ObjectDisposedException) { }
                catch (InvalidOperationException) { } // Listener stopped just before AcceptTcpClient.
            });
            thread.IsBackground = true; thread.Start();
        }
        public void Dispose() { listener.Stop(); thread.Join(5000); foreach (var client in clients) client.Join(5000); }
    }
    private static void Check(bool ok, string description)
    {
        if (!ok) throw new Exception(description);
        passed.Add(description);
    }
    private static bool Reject(Action action)
    {
        try { action(); return false; }
        catch (InvalidDataException) { return true; }
        catch (InvalidOperationException) { return true; }
    }
    private static string Entry(string id, string path, string url, byte[] bytes, string when)
    {
        return "entry." + id + ".path=" + path + "\nentry." + id + ".url=" + url +
            "\nentry." + id + ".size=" + bytes.Length + "\nentry." + id + ".sha256=" + Core.Hash(bytes) +
            "\nentry." + id + ".when=" + when + "\n";
    }
    public static int Main(string[] args)
    {
        string root = Path.GetFullPath(args[0]);
        string report = Path.Combine(root, "artifacts/x64/bootstrap-tests.json");
        string fixture = Path.Combine(root, "artifacts/x64/bootstrap-fixture-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(fixture);
        try
        {
            RuntimeManifest manifest;
            var runtime = Core.Runtime(out manifest);
            Check(manifest.channel == "x64" && runtime.ContainsKey("UnityPlayer.dll"), "embedded runtime hashes and channel verified");
            string target = Path.Combine(fixture, "中文 游戏目录");
            Directory.CreateDirectory(Path.Combine(target, @"Human_Data\Managed"));
            File.WriteAllText(Path.Combine(target, "Human.exe"), "original x86 player");
            File.WriteAllText(Path.Combine(target, "BuildVersion.txt"), manifest.baseline_build);
            File.Copy(Path.Combine(root, @"distribution\x64\Assembly-CSharp-baseline.dll"), Path.Combine(target, @"Human_Data\Managed\Assembly-CSharp.dll"));
            File.WriteAllText(Path.Combine(target, "personal-config.ini"), "preserve me");
            File.WriteAllText(Path.Combine(target, "YxModDll.dll"), "legacy x32 mod");
            File.WriteAllText(Path.Combine(target, "BuildVersion.txt"), "future-game-version");
            Check(Reject(() => Core.Repair(target, false)) && File.ReadAllText(Path.Combine(target, "Human.exe")) == "original x86 player", "unknown game version rejected before writes");
            File.WriteAllText(Path.Combine(target, "BuildVersion.txt"), manifest.baseline_build);
            string main = Path.Combine(target, @"Human_Data\Managed\Assembly-CSharp.dll");
            byte[] original = File.ReadAllBytes(main);
            File.WriteAllText(main, "other patch");
            Check(Reject(() => Core.Repair(target, false)), "different base assembly rejected");
            File.WriteAllBytes(main, original);
            int changed = Core.Repair(target, false);
            Check(changed > 0 && runtime.All(pair => Core.Hash(File.ReadAllBytes(Core.SafePath(target, pair.Key))) == Core.Hash(pair.Value)), "x86-restoration scenario installs every x64 runtime file");
            Check(File.ReadAllText(Path.Combine(target, "YxModDll.dll")) == "legacy x32 mod" && File.ReadAllText(Path.Combine(target, "personal-config.ini")) == "preserve me", "legacy x32 mod and personal configuration preserved");
            Check(File.Exists(Path.Combine(target, Core.ModName)), "missing x64 mod recovered from verified embedded resource");
            var packaged = ReleaseManifest.Parse(File.ReadAllText(Path.Combine(root, "artifacts/x64/YxModDll-x64.manifest")));
            Check(packaged.AssetsInstalled(target), "offline repair installs and verifies the separate emoji resource bundle");
            File.Delete(ReleaseManifest.AssetsPath(target, packaged.AssetsHash));
            Check(Core.Repair(target, false) == 1 && packaged.AssetsInstalled(target), "offline repair recovers missing assets without replacing the Mod");
            File.WriteAllText(Path.Combine(target, Core.ModName), "newer auto-updated x64 mod");
            Check(Core.Repair(target, false) == 0 && File.ReadAllText(Path.Combine(target, Core.ModName)) == "newer auto-updated x64 mod", "repeat repair does not downgrade installed x64 mod");
            File.WriteAllText(Path.Combine(target, "Human.exe"), "redownloaded x86");
            File.WriteAllText(Path.Combine(target, "UnityPlayer.dll"), "redownloaded x86 engine");
            File.Delete(Path.Combine(target, @"Human_Data\Plugins\steam_api.dll"));
            Check(Core.Repair(target, false) == 3, "redownloaded executable/engine and deleted native dependency repaired");
            Check(Reject(() => Core.SafePath(target, "../escape.dll")), "archive path traversal rejected");
            string version = new string('a', 40);
            byte[] mod = Enumerable.Repeat((byte)42, 70000).ToArray();
            string text = "format=1\nchannel=x64\nfile=" + Core.ModName + "\nversion=" + version + "\nsize=" + mod.Length + "\nsha256=" + Core.Hash(mod) + "\npublished=100\n";
            var release = ReleaseManifest.Parse(text);
            Check(release.Matches(mod), "x64 manifest parsed and size plus SHA256 verified");
            byte[] large = Enumerable.Repeat((byte)71, 2 * 1024 * 1024 + 13).ToArray();
            long lastProgress = 0; bool monotonic = true; int updates = 0;
            long parallelMs, singleMs; var downloadTime = Stopwatch.StartNew();
            using (var server = new Server(new Dictionary<string, byte[]> { { "/large", large } }, true, 2))
            {
                byte[] result = Core.Download(server.Url + "/large", 3000, large.Length, (received, total) =>
                { monotonic &= received >= lastProgress && total == large.Length; lastProgress = received; ++updates; });
                Check(Core.Hash(result) == Core.Hash(large) && server.Requests.Count == 4 && server.MaxConcurrent >= 2,
                    "large HTTP download uses four concurrent exact ranges and reconstructs uneven boundaries");
                Check(monotonic && updates > 4 && lastProgress == large.Length, "parallel download reports monotonic byte progress through completion");
                parallelMs = downloadTime.ElapsedMilliseconds;
            }
            downloadTime.Restart();
            using (var server = new Server(new Dictionary<string, byte[]> { { "/large", large } }, false, 2))
                Check(Core.Hash(Core.Download(server.Url + "/large", 3000, large.Length)) == Core.Hash(large) && server.Requests.Count == 1,
                    "server ignoring Range reuses the full response without a duplicate download");
            singleMs = downloadTime.ElapsedMilliseconds;
            Console.WriteLine("Throttled local HTTP (2 MiB): parallel=" + parallelMs + "ms, single=" + singleMs + "ms");
            using (var server = new Server(new Dictionary<string, byte[]> { { "/large", large } }, true, 0, true))
                Check(Reject(() => Core.Download(server.Url + "/large", 3000, large.Length)), "incorrect Content-Range is rejected");
            using (var server = new Server(new Dictionary<string, byte[]> { { "/large", large } }, true, 0, false, true))
                Check(Reject(() => Core.Download(server.Url + "/large", 3000, large.Length)), "truncated ranged response is rejected");
            using (var server = new Server(new Dictionary<string, byte[]> { { "/chunked", large } }, false, 0, false, false, true))
                Check(Core.Hash(Core.Download(server.Url + "/chunked", 3000, large.Length)) == Core.Hash(large), "chunked full response without Content-Length is supported");
            using (var server = new Server(new Dictionary<string, byte[]> { { "/large", large } }, true, 5))
            using (var cancel = new CancellationTokenSource())
            {
                bool canceled = false;
                try { Core.Download(server.Url + "/large", 3000, large.Length, (received, total) => { if (received > 0) cancel.Cancel(); }, cancel.Token); }
                catch (OperationCanceledException) { canceled = true; }
                Check(canceled, "cancel aborts all concurrent ranged requests and returns only after workers stop");
            }
            using (var server = new Server(new Dictionary<string, byte[]> { { "/large", large } }, false, 5))
            using (var cancel = new CancellationTokenSource())
            {
                bool canceled = false;
                try { Core.Download(server.Url + "/large", 3000, large.Length, (received, total) => { if (received > 0) cancel.Cancel(); }, cancel.Token); }
                catch (OperationCanceledException) { canceled = true; }
                catch (WebException) { canceled = cancel.IsCancellationRequested; }
                Check(canceled, "cancel also aborts a single-stream fallback");
            }
            string largeManifest = text.Replace("size=70000", "size=" + large.Length).Replace(release.Hash, Core.Hash(large)).Replace("published=100", "published=9999999999");
            byte[] beforeCancel = File.ReadAllBytes(Path.Combine(target, Core.ModName));
            using (var server = new Server(new Dictionary<string, byte[]> {
                { "/" + Core.ManifestName, Encoding.ASCII.GetBytes(largeManifest) },
                { "/versions/" + version + "/" + Core.Hash(large) + "/" + Core.ModName, large }
            }, true, 5))
            using (var cancel = new CancellationTokenSource())
            {
                bool canceled = false;
                try { Core.Update(target, new[] { server.Url, server.Url + "/unused" }, true, delegate { }, false,
                    value => { if (value.Received > 0) cancel.Cancel(); }, cancel.Token); }
                catch (OperationCanceledException) { canceled = true; }
                Check(canceled && Core.Hash(File.ReadAllBytes(Path.Combine(target, Core.ModName))) == Core.Hash(beforeCancel) &&
                    !File.Exists(Path.Combine(target, ".yxmod-x64/update-success.stamp")) && !server.Requests.Any(path => path.Contains("/unused")),
                    "skip update preserves installed DLL, does not set success cooldown and does not try another mirror");
            }
            mod[10] ^= 1;
            Check(!release.Matches(mod), "same-sized tampered DLL rejected");
            Check(Reject(() => ReleaseManifest.Parse(text.Replace("channel=x64", "channel=x32"))), "x32 channel rejected");
            Check(Reject(() => ReleaseManifest.Parse(text.Replace(Core.ModName, "YxModDll.dll"))), "legacy filename rejected");
            Check(Reject(() => ReleaseManifest.Parse(text.Replace("size=70000", "size=0"))) && Reject(() => ReleaseManifest.Parse(text.Replace(version, "../escape"))), "invalid size and version path rejected");
            byte[] before = File.ReadAllBytes(Path.Combine(target, Core.ModName));
            Core.Update(target, new[] { "http://127.0.0.1:1" }, true, delegate { });
            Check(Core.Hash(before) == Core.Hash(File.ReadAllBytes(Path.Combine(target, Core.ModName))), "unavailable update source preserves existing DLL");
            Check(!File.Exists(Path.Combine(target, ".yxmod-x64/update-success.stamp")), "failed update does not start success cooldown");
            File.Delete(Path.Combine(target, Core.ModName));
            File.Delete(ReleaseManifest.AssetsPath(target, packaged.AssetsHash));
            Core.Update(target, new[] { "http://127.0.0.1:1" }, true, delegate { });
            Check(File.Exists(Path.Combine(target, Core.ModName)) && packaged.AssetsInstalled(target), "offline startup restores missing Mod and assets without unverified download");
            // Real HTTP, with a malformed first mirror and a working fallback.
            mod = Enumerable.Repeat((byte)43, 70000).ToArray();
            string online = text.Replace("published=100", "published=9999999999").Replace(release.Hash, Core.Hash(mod));
            string immutable = "/versions/" + version + "/" + Core.Hash(mod) + "/" + Core.ModName;
            using (var server = new Server(new Dictionary<string, byte[]> {
                { "/bad/" + Core.ManifestName, Encoding.ASCII.GetBytes(online.Replace("channel=x64", "channel=x32")) },
                { "/good/" + Core.ManifestName, Encoding.ASCII.GetBytes(online) },
                { "/good" + immutable, mod }
            }))
            {
                Core.Update(target, new[] { server.Url + "/bad", server.Url + "/good" }, true, delegate { });
                Check(Core.Hash(File.ReadAllBytes(Path.Combine(target, Core.ModName))) == Core.Hash(mod), "real HTTP rejects wrong channel and updates from valid fallback");
                Check(server.Requests.Contains("/good" + immutable), "download pinned to immutable commit and content hash path");
                int requests = server.Requests.Count;
                Core.Update(target, new[] { server.Url + "/good" }, false, delegate { });
                Check(server.Requests.Count == requests, "verified installation honors six-hour cooldown without network calls");
            }
            DateTime stampBefore = File.GetLastWriteTimeUtc(Path.Combine(target, ".yxmod-x64/update-success.stamp"));
            using (var server = new Server(new Dictionary<string, byte[]> {
                { "/" + Core.ManifestName, Encoding.ASCII.GetBytes(online.Replace("published=9999999999", "published=10000000000").Replace(Core.Hash(mod), new string('b', 64))) },
                { "/versions/" + version + "/" + new string('b', 64) + "/" + Core.ModName, mod }
            }))
            {
                Core.Update(target, new[] { server.Url }, true, delegate { });
                Check(Core.Hash(File.ReadAllBytes(Path.Combine(target, Core.ModName))) == Core.Hash(mod), "HTTP payload hash mismatch preserves installed DLL");
                Check(File.GetLastWriteTimeUtc(Path.Combine(target, ".yxmod-x64/update-success.stamp")) == stampBefore, "failed integrity check does not refresh cooldown");
            }
            using (var server = new Server(new Dictionary<string, byte[]> {
                { "/" + Core.ManifestName, Encoding.ASCII.GetBytes(online) },
                { immutable, mod }
            }))
            {
                string skip = Path.Combine(target, "skip_update.flag");
                File.WriteAllText(skip, "");
                Core.Update(target, new[] { server.Url }, true, delegate { });
                Check(server.Requests.Count == 0 && Core.Hash(File.ReadAllBytes(Path.Combine(target, Core.ModName))) == Core.Hash(mod) &&
                    File.GetLastWriteTimeUtc(Path.Combine(target, ".yxmod-x64/update-success.stamp")) == stampBefore,
                    "skip_update.flag overrides force: no network, DLL replacement or cooldown change");
                File.WriteAllText(Path.Combine(target, "Human.exe"), "restored x86 with skip flag");
                Check(Core.Repair(target, false) == 1 && File.Exists(skip), "skip flag does not disable x86-to-x64 runtime repair");
                File.Delete(Path.Combine(target, Core.ModName));
                Core.Update(target, new[] { server.Url }, true, delegate { });
                Check(server.Requests.Count == 0 && new FileInfo(Path.Combine(target, Core.ModName)).Length >= 65536,
                    "skip flag preserves verified offline recovery for a missing mod");
                File.Delete(skip);
                Core.Update(target, new[] { server.Url }, true, delegate { });
                Check(server.Requests.Count > 0 && Core.Hash(File.ReadAllBytes(Path.Combine(target, Core.ModName))) == Core.Hash(mod),
                    "removing skip_update.flag restores normal online updating");
            }
            byte[] nextMod = Enumerable.Repeat((byte)44, 70000).ToArray();
            byte[] setup = Enumerable.Repeat((byte)55, 70000).ToArray();
            string bundleFields = "components=" + Core.ComponentVersion + "\ninstaller_size=" + setup.Length + "\ninstaller_sha256=" + Core.Hash(setup) + "\n";
            string modOnly = online.Replace(Core.Hash(mod), Core.Hash(nextMod)) + bundleFields;
            using (var server = new Server(new Dictionary<string, byte[]> {
                { "/" + Core.ManifestName, Encoding.ASCII.GetBytes(modOnly) },
                { "/versions/" + version + "/" + Core.Hash(nextMod) + "/" + Core.ModName, nextMod }
            }))
            {
                int result = Core.Update(target, new[] { server.Url }, true, delegate { });
                Check(result == 0 && server.Requests.Count == 2 && !server.Requests.Any(path => path.EndsWith(".exe")) &&
                    Core.Hash(File.ReadAllBytes(Path.Combine(target, Core.ModName))) == Core.Hash(nextMod),
                    "Mod-only release downloads only the DLL even when installer hash changes");
            }
            string newBundle = modOnly.Replace(Core.ComponentVersion, new string('c', 64));
            string setupUrl = "/versions/" + version + "/" + Core.Hash(setup) + "/" + Core.SetupName;
            string selfRelease = modOnly + "updater=" + new string('d', 64) + "\n";
            File.WriteAllText(Path.Combine(target, Core.HelperName), "old helper before independent self-update");
            using (var server = new Server(new Dictionary<string, byte[]> {
                { "/" + Core.ManifestName, Encoding.ASCII.GetBytes(selfRelease) }, { setupUrl, setup }
            }))
            {
                byte[] helperBefore = File.ReadAllBytes(Path.Combine(target, Core.HelperName));
                int result = Core.Update(target, new[] { server.Url }, true, delegate { });
                Check(result == Core.SelfUpdateReady && server.Requests.Contains(setupUrl), "updater-only release stages an independently versioned updater");
                Check(Core.Hash(File.ReadAllBytes(Path.Combine(target, Core.HelperName))) == Core.Hash(helperBefore) &&
                    Core.Hash(File.ReadAllBytes(Path.Combine(target, Core.ModName))) == Core.Hash(nextMod), "self-update staging preserves the running helper and installed Mod");
                int requests = server.Requests.Count;
                Core.Update(target, new[] { server.Url }, true, delegate { });
                Check(server.Requests.Count == requests + 1, "verified cached updater is reused without downloading again");
                File.WriteAllText(Path.Combine(target, ".yxmod-x64", Core.ManifestName), selfRelease);
                File.WriteAllText(Path.Combine(target, ".yxmod-x64/update-success.stamp"), "x64");
                Check(Core.Update(target, new[] { server.Url }, false, delegate { }) == Core.SelfUpdateReady,
                    "receipt for a different updater bypasses the six-hour cooldown");
            }
            Check(Reject(() => ReleaseManifest.Parse(modOnly + "updater=../invalid\n")), "invalid independent updater version is rejected");
            string currentUpdaterRelease = modOnly + "updater=" + Core.UpdaterVersion + "\n";
            using (var server = new Server(new Dictionary<string, byte[]> {
                { "/" + Core.ManifestName, Encoding.ASCII.GetBytes(currentUpdaterRelease) }, { setupUrl, setup }
            }))
            {
                string loader = Path.Combine(target, "YXWIN64.dll"); byte[] native = File.ReadAllBytes(loader);
                File.WriteAllText(loader, "old native loader still on disk");
                File.WriteAllText(Path.Combine(target, ".yxmod-x64", Core.ManifestName), currentUpdaterRelease);
                Check(Core.Update(target, new[] { server.Url }, false, delegate { }) == Core.ComponentUpgradeReady,
                    "a legacy loader bypasses a fresh receipt cooldown even after the helper has been replaced");
                File.WriteAllBytes(loader, native);
                File.Delete(Core.PendingInstaller(target));
                File.Delete(Core.PendingManifest(target));
            }
            using (var server = new Server(new Dictionary<string, byte[]> {
                { "/" + Core.ManifestName, Encoding.ASCII.GetBytes(newBundle) }, { setupUrl, setup }
            }))
            {
                int result = Core.Update(target, new[] { server.Url }, true, delegate { });
                Check(result == Core.ComponentUpgradeReady && server.Requests.Count == 2 && server.Requests.Contains(setupUrl),
                    "changed companion components download the pinned full installer");
                Check(Core.Hash(File.ReadAllBytes(Core.PendingInstaller(target))) == Core.Hash(setup) &&
                    Core.Hash(File.ReadAllBytes(Path.Combine(target, Core.ModName))) == Core.Hash(nextMod),
                    "installer is staged without replacing in-use runtime or current Mod");
            }
            using (var server = new Server(new Dictionary<string, byte[]> {
                { "/" + Core.ManifestName, Encoding.ASCII.GetBytes(newBundle.Replace(Core.Hash(setup), new string('d', 64))) },
                { "/versions/" + version + "/" + new string('d', 64) + "/" + Core.SetupName, setup }
            }))
            {
                Check(Core.Update(target, new[] { server.Url }, true, delegate { }) == 0 &&
                    Core.Hash(File.ReadAllBytes(Core.PendingInstaller(target))) == Core.Hash(setup),
                    "invalid installer hash does not trigger an upgrade or replace verified staging");
            }
            Check(Reject(() => ReleaseManifest.Parse(modOnly.Replace("installer_size=70000\n", ""))), "incomplete companion-component manifest rejected");
            using (var server = new Server(new Dictionary<string, byte[]> { { "/" + Core.ManifestName, Encoding.ASCII.GetBytes(newBundle) } }))
            {
                string flag = Path.Combine(target, "skip_update.flag"); File.WriteAllText(flag, "");
                Check(Core.Update(target, new[] { server.Url }, true, delegate { }) == 0 && server.Requests.Count == 0,
                    "skip_update.flag also suppresses companion-component updates");
                File.Delete(flag);
            }
            // Apply an actual embedded installer to the isolated game fixture.
            byte[] actualSetup = File.ReadAllBytes(typeof(Core).Assembly.Location);
            byte[] bundledMod;
            using (var resource = typeof(Core).Assembly.GetManifestResourceStream("InitialMod"))
            using (var memory = new MemoryStream()) { resource.CopyTo(memory); bundledMod = memory.ToArray(); }
            string applyManifest = "format=1\nchannel=x64\nfile=" + Core.ModName + "\nversion=" + version +
                "\npublished=9999999999\nsize=" + bundledMod.Length + "\nsha256=" + Core.Hash(bundledMod) +
                "\ncomponents=" + Core.ComponentVersion + "\ninstaller_size=" + actualSetup.Length + "\ninstaller_sha256=" + Core.Hash(actualSetup) + "\n";
            Core.WriteAtomic(Core.PendingUpdaterManifest(target), Encoding.ASCII.GetBytes(applyManifest + "updater=" + Core.UpdaterVersion + "\n"));
            byte[] modBeforeSelf = File.ReadAllBytes(Path.Combine(target, Core.ModName));
            Check(Core.ApplySelfUpdate(target) && Core.Hash(File.ReadAllBytes(Path.Combine(target, Core.HelperName))) == Core.Hash(actualSetup) &&
                Core.Hash(File.ReadAllBytes(Path.Combine(target, Core.ModName))) == Core.Hash(modBeforeSelf), "self-update replaces only the helper with the verified running staged installer");
            Check(File.ReadAllText(Path.Combine(target, ".yxmod-x64/updater.receipt")).Contains(Core.UpdaterVersion), "self-update records independently verifiable updater identity");
            Core.WriteAtomic(Core.PendingUpdaterManifest(target), Encoding.ASCII.GetBytes(applyManifest + "updater=" + new string('e', 64) + "\n"));
            Check(Reject(() => Core.ApplySelfUpdate(target)), "staged executable cannot claim another updater version");
            Core.WriteAtomic(Core.PendingInstaller(target), actualSetup);
            Core.WriteAtomic(Core.PendingManifest(target), Encoding.ASCII.GetBytes(applyManifest));
            string firstpass = @"Human_Data\Managed\Assembly-CSharp-firstpass.dll";
            File.WriteAllText(Path.Combine(target, firstpass), "old firstpass");
            Check(Core.ApplyComponentUpgrade(target) && Core.Hash(File.ReadAllBytes(Path.Combine(target, firstpass))) == Core.Hash(runtime[firstpass.Replace('\\', '/')]),
                "full installer upgrades a changed firstpass assembly after game exit");
            Check(Core.Hash(File.ReadAllBytes(Path.Combine(target, Core.HelperName))) == Core.Hash(actualSetup) &&
                Core.Hash(File.ReadAllBytes(Path.Combine(target, Core.ModName))) == Core.Hash(bundledMod),
                "full upgrade replaces old helper and installs the matching bundled Mod");

            string modPath = Path.Combine(target, Core.ModName);
            string installedReceipt = Path.Combine(target, ".yxmod-x64", Core.ManifestName);
            string successStamp = Path.Combine(target, ".yxmod-x64/update-success.stamp");
            var installLog = new List<string>();
            using (var server = new Server(new Dictionary<string, byte[]> {
                { "/" + Core.ManifestName, Encoding.ASCII.GetBytes(modOnly) },
                { "/versions/" + version + "/" + Core.Hash(nextMod) + "/" + Core.ModName, nextMod }
            }))
            {
                File.WriteAllText(modPath, "old 3.0 mod");
                File.WriteAllText(Path.Combine(target, firstpass), "old companion DLL");
                Check(Core.Install(target, new[] { server.Url }, installLog.Add) == 0 &&
                    Core.Hash(File.ReadAllBytes(modPath)) == Core.Hash(nextMod) &&
                    Core.Hash(File.ReadAllBytes(Path.Combine(target, firstpass))) == Core.Hash(runtime[firstpass.Replace('\\', '/')]),
                    "explicit install replaces an existing old Mod with the online release and repairs companion DLLs");
                int requests = server.Requests.Count;
                Core.Install(target, new[] { server.Url }, installLog.Add);
                Check(server.Requests.Count == requests + 1,
                    "explicit reinstall checks online despite a fresh six-hour update cooldown");
                File.WriteAllText(Path.Combine(target, "BuildVersion.txt"), "unknown game");
                requests = server.Requests.Count;
                Check(Reject(() => Core.Install(target, new[] { server.Url }, installLog.Add)) && server.Requests.Count == requests,
                    "install validates the original game before network requests or writes");
                File.WriteAllText(Path.Combine(target, "BuildVersion.txt"), manifest.baseline_build);
            }
            File.WriteAllText(modPath, "old unverified Mod");
            Check(Core.Install(target, new[] { "http://127.0.0.1:1" }, installLog.Add) == Core.InstalledOffline &&
                Core.Hash(File.ReadAllBytes(modPath)) == Core.Hash(bundledMod) &&
                !File.Exists(installedReceipt) && !File.Exists(successStamp),
                "offline explicit install replaces an unverified old Mod with bundled files without claiming update success");
            File.Delete(modPath);
            Check(Core.Install(target, new[] { "http://127.0.0.1:1" }, installLog.Add) == Core.InstalledOffline &&
                Core.Hash(File.ReadAllBytes(modPath)) == Core.Hash(bundledMod),
                "fresh offline install includes the verified embedded Mod");
            File.WriteAllBytes(modPath, nextMod);
            File.WriteAllText(installedReceipt, newBundle);
            File.WriteAllText(Path.Combine(target, firstpass), "verified newer runtime");
            Check(Core.Install(target, new[] { "http://127.0.0.1:1" }, installLog.Add) == Core.InstalledOffline &&
                Core.Hash(File.ReadAllBytes(modPath)) == Core.Hash(nextMod) &&
                File.ReadAllText(Path.Combine(target, firstpass)) == "verified newer runtime",
                "old offline installer preserves a verified newer Mod and its different companion runtime");
            File.Delete(installedReceipt);
            using (var server = new Server(new Dictionary<string, byte[]> {
                { "/" + Core.ManifestName, Encoding.ASCII.GetBytes(newBundle) }, { setupUrl, setup }
            }))
            {
                File.WriteAllText(Path.Combine(target, firstpass), "runtime before installer handoff");
                Check(Core.Install(target, new[] { server.Url }, installLog.Add) == Core.ComponentUpgradeReady &&
                    server.Requests.Contains(setupUrl) &&
                    File.ReadAllText(Path.Combine(target, firstpass)) == "runtime before installer handoff" &&
                    Core.Hash(File.ReadAllBytes(modPath)) == Core.Hash(nextMod),
                    "old installer stages the newest full bundle before changing installed Mod or companion files");
                string skip = Path.Combine(target, "skip_update.flag");
                File.WriteAllText(skip, "");
                int requests = server.Requests.Count;
                Check(Core.Install(target, new[] { server.Url }, installLog.Add) == Core.InstalledOffline &&
                    server.Requests.Count == requests && Core.Hash(File.ReadAllBytes(modPath)) == Core.Hash(nextMod),
                    "explicit install respects skip_update.flag while retaining the installed Mod");
                File.Delete(skip);
            }
            using (var server = new Server(new Dictionary<string, byte[]> {
                { "/" + Core.ManifestName, Encoding.ASCII.GetBytes(modOnly) },
                { "/versions/" + version + "/" + Core.Hash(nextMod) + "/" + Core.ModName, mod }
            }))
            {
                File.WriteAllText(modPath, "old Mod before corrupt download");
                Check(Core.Install(target, new[] { server.Url }, installLog.Add) == Core.InstalledOffline &&
                    Core.Hash(File.ReadAllBytes(modPath)) == Core.Hash(bundledMod),
                    "install rejects a corrupt online DLL and reports verified bundled fallback");
            }
            using (var server = new Server(new Dictionary<string, byte[]> {
                { "/" + Core.ManifestName, Encoding.ASCII.GetBytes(text) }
            }))
            {
                File.WriteAllText(modPath, "old Mod with stale online mirror");
                Check(Core.Install(target, new[] { server.Url }, installLog.Add) == Core.InstalledOffline &&
                    server.Requests.Count == 1 && Core.Hash(File.ReadAllBytes(modPath)) == Core.Hash(bundledMod),
                    "explicit install uses bundled files instead of a mirror older than the installer even with an existing old Mod");
            }
            byte[] assets = Enumerable.Repeat((byte)81, 4096).ToArray();
            string assetsHash = Core.Hash(assets);
            string assetsUrl = "/assets/" + assetsHash + "/" + ReleaseManifest.AssetsName;
            byte[] thin = Enumerable.Repeat((byte)82, 70000).ToArray();
            string thinManifest = "format=1\nchannel=x64\nfile=" + Core.ModName + "\nversion=" + version +
                "\nsize=" + thin.Length + "\nsha256=" + Core.Hash(thin) + "\npublished=20000000000\n" +
                "assets_file=" + ReleaseManifest.AssetsName + "\nassets_size=" + assets.Length + "\nassets_sha256=" + assetsHash + "\n" +
                "components=" + Core.ComponentVersion + "\nupdater=" + Core.UpdaterVersion + "\ninstaller_size=70000\ninstaller_sha256=" + new string('9', 64) + "\n";
            string thinUrl = "/versions/" + version + "/" + Core.Hash(thin) + "/" + Core.ModName;
            using (var server = new Server(new Dictionary<string, byte[]> {
                { "/" + Core.ManifestName, Encoding.ASCII.GetBytes(thinManifest) }, { thinUrl, thin }, { assetsUrl, assets }
            }))
            {
                Check(Core.Update(target, new[] { server.Url }, true, delegate { }) == 0 &&
                    ReleaseManifest.Parse(thinManifest).AssetsInstalled(target) && server.Requests.Contains(assetsUrl),
                    "first thin release installs its independently hash-verified asset bundle");
            }
            byte[] nextThin = Enumerable.Repeat((byte)83, 70000).ToArray();
            string nextThinManifest = thinManifest.Replace(Core.Hash(thin), Core.Hash(nextThin)).Replace("published=20000000000", "published=20000000001");
            string nextThinUrl = "/versions/" + version + "/" + Core.Hash(nextThin) + "/" + Core.ModName;
            DateTime assetsWritten = File.GetLastWriteTimeUtc(ReleaseManifest.AssetsPath(target, assetsHash));
            using (var server = new Server(new Dictionary<string, byte[]> {
                { "/" + Core.ManifestName, Encoding.ASCII.GetBytes(nextThinManifest) }, { nextThinUrl, nextThin }
            }))
            {
                Check(Core.Update(target, new[] { server.Url }, true, delegate { }) == 0 &&
                    server.Requests.Count == 2 && !server.Requests.Any(path => path.StartsWith("/assets/")) &&
                    File.GetLastWriteTimeUtc(ReleaseManifest.AssetsPath(target, assetsHash)) == assetsWritten,
                    "code-only release downloads only manifest and thin DLL, never unchanged PNG assets");
            }
            File.WriteAllBytes(ReleaseManifest.AssetsPath(target, assetsHash), Enumerable.Repeat((byte)0, assets.Length).ToArray());
            using (var server = new Server(new Dictionary<string, byte[]> {
                { "/" + Core.ManifestName, Encoding.ASCII.GetBytes(nextThinManifest) }, { assetsUrl, assets }
            }))
            {
                Check(Core.Update(target, new[] { server.Url }, false, delegate { }) == 0 &&
                    server.Requests.Count == 2 && server.Requests.Contains(assetsUrl) &&
                    ReleaseManifest.Parse(nextThinManifest).AssetsInstalled(target),
                    "corrupt cached assets bypass cooldown and recover without downloading the unchanged DLL");
            }
            string badAssetHash = new string('e', 64);
            string brokenAssetsManifest = thinManifest.Replace(assetsHash, badAssetHash).Replace("published=20000000000", "published=20000000002");
            using (var server = new Server(new Dictionary<string, byte[]> {
                { "/" + Core.ManifestName, Encoding.ASCII.GetBytes(brokenAssetsManifest) }, { thinUrl, thin },
                { "/assets/" + badAssetHash + "/" + ReleaseManifest.AssetsName, assets }
            }))
            {
                Core.Update(target, new[] { server.Url }, true, delegate { });
                Check(Core.Hash(File.ReadAllBytes(modPath)) == Core.Hash(nextThin) &&
                    !File.Exists(ReleaseManifest.AssetsPath(target, badAssetHash)) && ReleaseManifest.Parse(nextThinManifest).AssetsInstalled(target),
                    "bad asset hash cannot replace the working DLL or its existing resource version");
            }
            Check(Reject(() => ReleaseManifest.Parse(thinManifest.Replace("assets_file=" + ReleaseManifest.AssetsName, "assets_file=../escape.dll"))) &&
                Reject(() => ReleaseManifest.Parse(thinManifest.Replace("assets_size=4096\n", ""))) &&
                Reject(() => ReleaseManifest.AssetsPath(target, "../escape")), "asset filename, complete descriptor and content-hash paths are validated");
            byte[] nextAssets = Enumerable.Repeat((byte)84, assets.Length).ToArray();
            string nextAssetsHash = Core.Hash(nextAssets);
            string assetsOnlyManifest = nextThinManifest.Replace(assetsHash, nextAssetsHash).Replace("published=20000000001", "published=20000000003");
            string assetsOnlyUrl = "/assets/" + nextAssetsHash + "/" + ReleaseManifest.AssetsName;
            using (var server = new Server(new Dictionary<string, byte[]> {
                { "/" + Core.ManifestName, Encoding.ASCII.GetBytes(assetsOnlyManifest) }, { assetsOnlyUrl, nextAssets }
            }))
            {
                Check(Core.Update(target, new[] { server.Url }, true, delegate { }) == 0 && server.Requests.Count == 2 &&
                    ReleaseManifest.Parse(assetsOnlyManifest).AssetsInstalled(target) && ReleaseManifest.Parse(nextThinManifest).AssetsInstalled(target),
                    "new resource descriptor stages only missing assets, retains old versions and does not rewrite unchanged code or installer");
            }
            string registry = nextThinManifest.Replace("published=20000000001", "published=20000000004") + "component_format=1\n" + Entry("emoji", ".yxmod-x64/assets/" + assetsHash + "/" + ReleaseManifest.AssetsName,
                "assets/" + assetsHash + "/" + ReleaseManifest.AssetsName, assets, "runtime");
            File.Delete(ReleaseManifest.AssetsPath(target, assetsHash));
            using (var server = new Server(new Dictionary<string, byte[]> { { "/" + Core.ManifestName, Encoding.ASCII.GetBytes(registry) } }))
            {
                Check(Core.Update(target, new[] { server.Url }, true, delegate { }) == 0 && server.Requests.Count == 1 &&
                    !File.Exists(ReleaseManifest.AssetsPath(target, assetsHash)) && File.ReadAllText(installedReceipt) == registry,
                    "runtime emoji never waits for or downloads through the updater");
            }
            byte[] extra = Encoding.UTF8.GetBytes("new component without updater changes");
            string expanded = registry + Entry("future_data", ".yxmod-x64/data/new.bin", "files/new.bin", extra, "startup");
            string extraPath = Path.Combine(target, ".yxmod-x64/data/new.bin");
            using (var server = new Server(new Dictionary<string, byte[]> {
                { "/" + Core.ManifestName, Encoding.ASCII.GetBytes(expanded) }, { "/files/new.bin", extra }
            }))
            {
                Check(Core.Update(target, new[] { server.Url }, true, delegate { }) == 0 && File.Exists(extraPath) && File.ReadAllBytes(extraPath).SequenceEqual(extra) && server.Requests.Count == 2,
                    "unknown new startup component ID installs from the declarative list without a new updater");
                int count = server.Requests.Count;
                Core.Update(target, new[] { server.Url }, true, delegate { });
                Check(server.Requests.Count == count + 1, "unchanged generic startup component is never downloaded twice");
                File.WriteAllText(extraPath, "corrupt cache"); count = server.Requests.Count;
                Core.Update(target, new[] { server.Url }, false, delegate { });
                Check(server.Requests.Count == count + 2 && File.ReadAllBytes(extraPath).SequenceEqual(extra), "generic startup corruption bypasses update cooldown and repairs only that file");
            }
            var parsedFiles = ReleaseManifest.Parse(expanded).Files;
            int fetches = 0;
            Check(ComponentStore.Prepare(target, parsedFiles, item => { fetches++; return extra; }).Count == 0 && fetches == 0,
                "generic preparation skips runtime entries and valid installed files");
            File.WriteAllText(extraPath, "keep existing");
            Check(Reject(() => ComponentStore.Prepare(target, parsedFiles, item => new byte[1])) && File.ReadAllText(extraPath) == "keep existing",
                "invalid new component leaves the existing file untouched");
            var startup = parsedFiles.Single(f => f.When == "startup");
            var second = new ComponentFile { Id = "second", Path = ".yxmod-x64/data/second.bin", Size = extra.Length, Hash = Core.Hash(extra), When = "startup" };
            var pending = new List<KeyValuePair<ComponentFile, byte[]>> {
                new KeyValuePair<ComponentFile, byte[]>(startup, extra), new KeyValuePair<ComponentFile, byte[]>(second, extra) };
            Check(Reject(() => ComponentStore.Commit(target, pending, () => { throw new InvalidDataException("simulated final failure"); })) &&
                File.ReadAllText(extraPath) == "keep existing" && !File.Exists(second.Destination(target)), "failed startup transaction rolls back replaced and newly created files");
            foreach (string path in new[] { "../escape.bin", "/absolute.bin", "C:/escape.bin", "x/../escape.bin", "x/a:stream", "x/NUL.bin", "x/space /file", "x/end.", "x//double", "Human.exe" })
                Check(Reject(() => ReleaseManifest.Parse(registry + Entry("invalid", path, "files/ok.bin", extra, "startup"))), "registry rejects unsafe or reserved destination " + path);
            Check(Reject(() => ReleaseManifest.Parse(expanded.Replace("component_format=1", "component_format=2"))) &&
                Reject(() => ReleaseManifest.Parse(nextThinManifest + "component_format=2\n")), "unsupported component protocol is rejected with or without entries");
            Check(Reject(() => ReleaseManifest.Parse(registry + Entry("duplicate", ".yxmod-x64/assets/" + assetsHash + "/" + ReleaseManifest.AssetsName, "files/new", assets, "runtime"))),
                "duplicate component destinations cannot overwrite each other");
            Check(Reject(() => ReleaseManifest.Parse(registry + Entry("wrong_runtime", ".yxmod-x64/data/unversioned.bin", "files/new", extra, "runtime"))),
                "runtime components require content-addressed cache paths");
            Check(Reject(() => ReleaseManifest.Parse(expanded.Replace("entry.future_data.size=" + extra.Length, "entry.future_data.size=67108865"))) &&
                Reject(() => ReleaseManifest.Parse(expanded + new string('x', 65536))), "component and manifest size bounds are enforced");
            File.WriteAllText(report, new JavaScriptSerializer().Serialize(new { passed = true, checks = passed }), Encoding.UTF8);
            Console.WriteLine("PASS: " + passed.Count + " x64 bootstrap checks");
            return 0;
        }
        catch (Exception error)
        {
            File.WriteAllText(report, new JavaScriptSerializer().Serialize(new { passed = false, checks = passed, error = error.ToString() }), Encoding.UTF8);
            Console.Error.WriteLine(error); return 1;
        }
        finally
        {
            string expected = Path.GetFullPath(Path.Combine(root, "artifacts/x64")) + Path.DirectorySeparatorChar;
            if (Path.GetFullPath(fixture).StartsWith(expected, StringComparison.OrdinalIgnoreCase) && Path.GetFileName(fixture).StartsWith("bootstrap-fixture-")) Directory.Delete(fixture, true);
        }
    }
}
