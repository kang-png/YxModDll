using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using YxMod64;

namespace YxModDll.Mod
{
    // No dependency on the installed updater: a Mod delivered by an old helper
    // can fetch a new installer and repair the reverse half of the update chain.
    internal static class UpdaterBridge
    {
        internal static readonly string[] Sources = {
            "https://download.mc1.top/x64",
            "https://cdn.mc1.top/x64",
            "http://cdn2.mc1.top/x64",
            "https://fxclient.oss-cn-beijing.aliyuncs.com/YxModDll/x64",
            "https://raw.githubusercontent.com/kang-png/YxModDll-Static/main/x64",
            "https://edgeone.gh-proxy.com/https://raw.githubusercontent.com/kang-png/YxModDll-Static/main/x64"
        };
        internal static bool Skipped(string target) { return File.Exists(Path.Combine(target, "skip_update.flag")); }
        internal static bool Needed(string target, ReleaseManifest online)
        {
            if (Skipped(target) || online.Updater == null) return false;
            string state = Path.Combine(target, ".yxmod-x64");
            string installedPath = Path.Combine(state, "YxModDll-x64.manifest");
            ReleaseManifest installed = null;
            if (File.Exists(installedPath))
            {
                try { installed = ReleaseManifest.Parse(File.ReadAllText(installedPath)); }
                catch (InvalidDataException) { }
                catch (ArgumentException) { }
            }
            if (installed != null && installed.Published > online.Published)
                throw new InvalidDataException("跳过早于已安装版本的更新源。");
            string helper = Path.Combine(target, "YxMod-x64.exe"), receipt = Path.Combine(state, "updater.receipt");
            if (installed == null || installed.Components != online.Components || !File.Exists(helper) || !File.Exists(receipt)) return true;
            var fields = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (string line in File.ReadAllLines(receipt))
            {
                int split = line.IndexOf('=');
                if (split > 0) fields[line.Substring(0, split)] = line.Substring(split + 1).Trim();
            }
            string updater, hash;
            return !fields.TryGetValue("updater", out updater) || updater != online.Updater ||
                !fields.TryGetValue("sha256", out hash) || ReleaseManifest.Digest(File.ReadAllBytes(helper)) != hash;
        }
        internal static string InstallerUrl(string source, ReleaseManifest manifest)
        {
            return source + "/versions/" + manifest.Version + "/" + manifest.InstallerHash + "/YxMod-x64-Setup.exe";
        }
        internal static string Stage(string target, string manifestText, byte[] setup)
        {
            if (Skipped(target)) return null;
            var manifest = ReleaseManifest.Parse(manifestText);
            if (manifest.Updater == null || !manifest.InstallerMatches(setup))
                throw new InvalidDataException("后台下载的更新器大小或 SHA-256 不匹配。");
            string directory = Path.Combine(target, ".yxmod-x64", "bridge", manifest.InstallerHash);
            Directory.CreateDirectory(directory);
            string path = Path.Combine(directory, "YxMod-x64-Setup.exe");
            // Never touch the live helper or any loaded DLL from the Mod.
            if (!File.Exists(path) || !manifest.InstallerMatches(File.ReadAllBytes(path))) Write(path, setup);
            Write(Path.Combine(directory, "upgrade.manifest"), Encoding.UTF8.GetBytes(manifestText));
            return path;
        }
        private static void Write(string path, byte[] bytes)
        {
            string temporary = path + ".yx64-new";
            try
            {
                File.WriteAllBytes(temporary, bytes);
                if (File.Exists(path)) File.Replace(temporary, path, null); else File.Move(temporary, path);
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }
        internal static ProcessStartInfo Launch(string target, string installer, int gamePid)
        {
            return new ProcessStartInfo(installer, "--bridge-upgrade \"" + target + "\" " + gamePid)
            { UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden };
        }
    }
}
