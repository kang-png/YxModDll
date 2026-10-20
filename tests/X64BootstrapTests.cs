using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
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
        public Server(Dictionary<string, byte[]> routes)
        {
            listener = new TcpListener(IPAddress.Loopback, 0); listener.Start();
            Url = "http://127.0.0.1:" + ((IPEndPoint)listener.LocalEndpoint).Port;
            thread = new Thread(() =>
            {
                try
                {
                    while (true)
                    using (var client = listener.AcceptTcpClient())
                    using (var stream = client.GetStream())
                    {
                        var reader = new StreamReader(stream, Encoding.ASCII, false, 1024, true);
                        string first = reader.ReadLine();
                        if (first == null) continue;
                        string path = first.Split(' ')[1]; Requests.Add(path);
                        while (!String.IsNullOrEmpty(reader.ReadLine())) { }
                        byte[] data; bool found = routes.TryGetValue(path, out data);
                        if (!found) data = new byte[0];
                        byte[] header = Encoding.ASCII.GetBytes("HTTP/1.1 " + (found ? "200 OK" : "404 Not Found") + "\r\nContent-Length: " + data.Length + "\r\nConnection: close\r\n\r\n");
                        stream.Write(header, 0, header.Length); stream.Write(data, 0, data.Length);
                    }
                }
                catch (SocketException) { }
                catch (ObjectDisposedException) { }
            });
            thread.IsBackground = true; thread.Start();
        }
        public void Dispose() { listener.Stop(); thread.Join(5000); }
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
            Core.Update(target, new[] { "http://127.0.0.1:1" }, true, delegate { });
            Check(File.Exists(Path.Combine(target, Core.ModName)), "offline startup restores a missing mod without unverified download");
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
