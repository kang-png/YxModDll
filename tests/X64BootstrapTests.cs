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
