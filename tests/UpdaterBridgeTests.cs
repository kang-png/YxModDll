using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using YxMod64;
using YxModDll.Mod;

internal static class UpdaterBridgeTests
{
    private static int checks;
    private static void Check(bool value, string message)
    { if (!value) throw new Exception(message); ++checks; }
    private static bool Reject(Action action)
    { try { action(); return false; } catch (InvalidDataException) { return true; } }
    private static string Manifest(byte[] setup)
    {
        return "format=1\nchannel=x64\nfile=YxModDll-x64.dll\nversion=" + new string('a', 40) +
            "\npublished=9999999999\nsize=70000\nsha256=" + new string('b', 64) +
            "\ncomponents=" + new string('c', 64) + "\nupdater=" + new string('d', 64) +
            "\ninstaller_size=" + setup.Length + "\ninstaller_sha256=" + ReleaseManifest.Digest(setup) + "\n";
    }
    private static void Pure(string root)
    {
        Check(ReleaseSources.ManifestSource("http://cdn2.mc1.top/x64").StartsWith("https://"),
            "HTTP payload mirror cannot supply its own expected hashes");
        Check(ReleaseSources.ManifestSource("https://cdn.mc1.top/x64") == "https://cdn.mc1.top/x64" &&
            ReleaseSources.ManifestSource("http://127.0.0.1:1234") == "http://127.0.0.1:1234",
            "HTTPS catalogs and loopback test fixtures retain their original source");
        byte[] setup = Enumerable.Repeat((byte)53, 70000).ToArray();
        string text = Manifest(setup), helper = Path.Combine(root, "YxMod-x64.exe");
        var manifest = ReleaseManifest.Parse(text);
        File.WriteAllText(helper, "legacy updater without component support");
        Check(UpdaterBridge.Needed(root, manifest), "a legacy helper without receipts is upgraded independently of its own abilities");
        Check(UpdaterBridge.InstallerUrl("https://example.test/x64", manifest).Contains("/versions/" + manifest.Version + "/" + manifest.InstallerHash), "bridge download is pinned to immutable release and hash");
        string staged = UpdaterBridge.Stage(root, text, setup);
        Check(ReleaseManifest.Digest(File.ReadAllBytes(staged)) == manifest.InstallerHash && File.ReadAllText(helper).StartsWith("legacy"), "Mod stages a verified installer without touching live files");
        byte[] broken = (byte[])setup.Clone(); broken[0] ^= 1;
        Check(Reject(() => UpdaterBridge.Stage(root, text, broken)) && ReleaseManifest.Digest(File.ReadAllBytes(staged)) == manifest.InstallerHash, "tampered installer cannot replace verified staging");
        var start = UpdaterBridge.Launch(root, staged, 1234);
        Check(start.Arguments == "--bridge-upgrade \"" + root + "\" 1234" && !start.UseShellExecute && start.CreateNoWindow, "bridge handoff preserves Chinese and spaced paths and exact game PID");
        File.WriteAllText(Path.Combine(root, ".yxmod-x64", "YxModDll-x64.manifest"), text);
        File.WriteAllBytes(helper, setup);
        File.WriteAllText(Path.Combine(root, ".yxmod-x64", "updater.receipt"), "updater=" + manifest.Updater + "\nsha256=" + manifest.InstallerHash + "\n");
        Check(!UpdaterBridge.Needed(root, manifest), "current helper plus installed components avoids repeated installer downloads");
        // An installer hash changes when only its embedded Mod changes. This
        // must not be mistaken for an updater-code change.
        Check(!UpdaterBridge.Needed(root, ReleaseManifest.Parse(text.Replace(manifest.InstallerHash, new string('e', 64)))), "Mod-only installer rebuild does not repeatedly replace an unchanged updater");
        File.WriteAllText(helper, "manually restored old helper");
        Check(UpdaterBridge.Needed(root, manifest), "helper hash catches an old EXE restored under a newer receipt");
        Check(Reject(() => UpdaterBridge.Needed(root, ReleaseManifest.Parse(text.Replace("9999999999", "100")))), "stale mirror cannot downgrade a known newer installation");
        File.WriteAllText(Path.Combine(root, "skip_update.flag"), "");
        Check(!UpdaterBridge.Needed(root, manifest) && UpdaterBridge.Stage(root, text, setup) == null, "skip flag disables the reverse update channel too");
        File.Delete(Path.Combine(root, "skip_update.flag"));
        string oldManifest = String.Join("\n", text.Split('\n').Where(line => !line.StartsWith("updater=")));
        Check(!UpdaterBridge.Needed(root, ReleaseManifest.Parse(oldManifest)), "older server manifest does not launch an installer lacking bridge mode");
    }
#if !BRIDGE_STANDALONE
    private static void Integration(string root, string repo)
    {
        RuntimeManifest runtimeManifest;
        var runtime = Core.Runtime(out runtimeManifest);
        Directory.CreateDirectory(Path.Combine(root, "Human_Data", "Managed"));
        File.Copy(Path.Combine(repo, "artifacts", "x64", "BridgeHuman.exe"), Path.Combine(root, "Human.exe"));
        File.WriteAllText(Path.Combine(root, "BuildVersion.txt"), "future-game-version");
        string main = Path.Combine(root, "Human_Data", "Managed", "Assembly-CSharp.dll");
        File.WriteAllText(main, "updated game assembly");
        string firstpass = Path.Combine(root, "Human_Data", "Managed", "Assembly-CSharp-firstpass.dll");
        File.WriteAllText(firstpass, "old loaded companion");
        File.WriteAllText(Path.Combine(root, Core.HelperName), "old updater");
        File.WriteAllText(Path.Combine(root, Core.ModName), "old mod");
        File.WriteAllText(Path.Combine(root, "personal-config.ini"), "preserve");
        string text = File.ReadAllText(Path.Combine(repo, "artifacts", "x64", Core.ManifestName));
        var release = ReleaseManifest.Parse(text);
        byte[] setup = File.ReadAllBytes(Path.Combine(repo, "artifacts", "x64", Core.SetupName));
        string staged = UpdaterBridge.Stage(root, text, setup);
        using (var game = Process.Start(new ProcessStartInfo(Path.Combine(root, "Human.exe")) { WorkingDirectory = root, UseShellExecute = false, CreateNoWindow = true }))
        {
            Process installer = null;
            try
            {
                var clock = Stopwatch.StartNew();
                while (!File.Exists(Path.Combine(root, "game-started.flag")) && clock.ElapsedMilliseconds < 5000) Thread.Sleep(50);
                installer = Process.Start(UpdaterBridge.Launch(root, staged, game.Id));
                clock.Restart();
                while ((!File.Exists(Path.Combine(root, ".yxmod-x64", "updater.receipt"))) && !installer.HasExited && clock.ElapsedMilliseconds < 15000) Thread.Sleep(50);
                Check(!installer.HasExited && !game.HasExited && release.InstallerMatches(File.ReadAllBytes(Path.Combine(root, Core.HelperName))), "real bridge process replaces the unlocked updater while the fake game remains alive");
                Check(File.ReadAllText(firstpass) == "old loaded companion", "bridge does not replace loaded runtime before game exit");
                using (var mutex = new Mutex(false, "Local\\YxMod-x64-" + Core.Hash(Encoding.UTF8.GetBytes(root.ToUpperInvariant())).Substring(0, 24)))
                {
                    bool acquired = mutex.WaitOne(1000);
                    Check(acquired, "bridge releases the startup mutex while waiting for game exit");
                    if (acquired) mutex.ReleaseMutex();
                }
                // Another launch must return without disturbing the first waiter.
                using (var duplicate = Process.Start(UpdaterBridge.Launch(root, staged, game.Id)))
                    Check(duplicate.WaitForExit(5000) && duplicate.ExitCode == 0 && !installer.HasExited, "duplicate bridge is suppressed without stopping the first bridge");
                File.WriteAllText(Path.Combine(root, "game-quit.flag"), "quit");
                Check(game.WaitForExit(5000) && installer.WaitForExit(30000) && installer.ExitCode == 0, "bridge completes component upgrade after the exact game process exits");
                Check(Core.Hash(File.ReadAllBytes(firstpass)) == Core.Hash(runtime["Human_Data/Managed/Assembly-CSharp-firstpass.dll"]) && release.Matches(File.ReadAllBytes(Path.Combine(root, Core.ModName))), "post-exit upgrade installs matching runtime and bundled Mod");
                Check(!UpdaterBridge.Needed(root, release) && File.ReadAllText(Path.Combine(root, "personal-config.ini")) == "preserve", "completed bridge has verifiable receipts and preserves personal files");
                Check(File.ReadAllText(Path.Combine(root, "BuildVersion.txt")) == "future-game-version" && File.ReadAllText(main) == "updated game assembly",
                    "bridge upgrade accepts an updated game and preserves its version file and main assembly");
            }
            finally
            {
                File.WriteAllText(Path.Combine(root, "game-quit.flag"), "quit");
                if (!game.HasExited) game.WaitForExit(5000);
                if (installer != null) { if (!installer.HasExited) installer.WaitForExit(30000); installer.Dispose(); }
            }
        }
    }
#endif
    public static int Main(string[] args)
    {
        string artifacts = Path.Combine(Path.GetFullPath(args[0]), "artifacts", "x64");
        string root = Path.Combine(artifacts, "bridge-fixture-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            string pure = Path.Combine(root, "中文 旧更新器"); Directory.CreateDirectory(pure); Pure(pure);
#if !BRIDGE_STANDALONE
            string integration = Path.Combine(root, "中文 正在运行的游戏"); Directory.CreateDirectory(integration); Integration(integration, args[0]);
#endif
            Console.WriteLine("PASS: " + checks + " Mod/updater bridge checks"); return 0;
        }
        finally
        {
            if (!Path.GetFullPath(root).StartsWith(artifacts + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) throw new Exception("Unexpected fixture path");
            Directory.Delete(root, true);
        }
    }
}
