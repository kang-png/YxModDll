using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.Win32;
namespace Hff64Installer
{
    public sealed class Vdf
    {
        private readonly string text;
        private int at;
        private Vdf(string value) { text = value; }
        public static Dictionary<string, object> Parse(string value)
        {
            return new Vdf(value).ReadObject(false);
        }
        private string Token()
        {
            while (at < text.Length)
            {
                if (Char.IsWhiteSpace(text[at]) || text[at] == '\uFEFF') { at++; continue; }
                if (text[at] == '/' && at + 1 < text.Length && text[at + 1] == '/')
                { while (at < text.Length && text[at] != '\n') at++; continue; }
                break;
            }
            if (at == text.Length) return null;
            char first = text[at++];
            if (first == '{' || first == '}') return first.ToString();
            var result = new StringBuilder();
            if (first == '"')
            {
                while (at < text.Length)
                {
                    char ch = text[at++];
                    if (ch == '"') return result.ToString();
                    if (ch == '\\' && at < text.Length && (text[at] == '\\' || text[at] == '"')) ch = text[at++];
                    result.Append(ch);
                }
                throw new InvalidDataException("Steam 配置中有未闭合的引号。");
            }
            result.Append(first);
            while (at < text.Length && !Char.IsWhiteSpace(text[at]) && text[at] != '{' && text[at] != '}') result.Append(text[at++]);
            return result.ToString();
        }
        private Dictionary<string, object> ReadObject(bool nested)
        {
            var result = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            while (true)
            {
                string key = Token();
                if (key == null) { if (nested) throw new InvalidDataException("Steam 配置缺少右括号。"); return result; }
                if (key == "}") { if (!nested) throw new InvalidDataException("Steam 配置括号异常。"); return result; }
                if (key == "{") throw new InvalidDataException("Steam 配置键名异常。");
                string value = Token();
                if (value == null || value == "}") throw new InvalidDataException("Steam 配置值缺失。");
                result[key] = value == "{" ? (object)ReadObject(true) : value;
            }
        }
        public static Dictionary<string, object> Object(Dictionary<string, object> value, string key)
        {
            object item;
            return value.TryGetValue(key, out item) ? item as Dictionary<string, object> : null;
        }
        public static string String(Dictionary<string, object> value, string key)
        {
            object item;
            return value.TryGetValue(key, out item) ? item as string : null;
        }
    }

    public sealed class Installation
    {
        public string Path { get; set; }
        public long LastPlayed { get; set; }
    }

    public static class SteamFinder
    {
        private static void Add(List<string> roots, string path)
        {
            if (String.IsNullOrWhiteSpace(path)) return;
            try
            {
                path = System.IO.Path.GetFullPath(path.Trim('"').Replace('/', '\\')).TrimEnd('\\');
                if (Directory.Exists(path) && !roots.Contains(path, StringComparer.OrdinalIgnoreCase)) roots.Add(path);
            }
            catch (ArgumentException) { }
            catch (NotSupportedException) { }
        }
        public static List<string> Roots()
        {
            var roots = new List<string>();
            foreach (RegistryHive hive in new[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine })
            foreach (RegistryView view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
            {
                try
                {
                    using (RegistryKey baseKey = RegistryKey.OpenBaseKey(hive, view))
                    using (RegistryKey key = baseKey.OpenSubKey(@"Software\Valve\Steam"))
                    {
                        if (key == null) continue;
                        Add(roots, key.GetValue("SteamPath") as string);
                        Add(roots, key.GetValue("InstallPath") as string);
                        string exe = key.GetValue("SteamExe") as string;
                        if (!String.IsNullOrWhiteSpace(exe)) Add(roots, System.IO.Path.GetDirectoryName(exe.Replace('/', '\\')));
                    }
                }
                catch (System.Security.SecurityException) { }
                catch (UnauthorizedAccessException) { }
            }
            Add(roots, System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Steam"));
            Add(roots, System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Steam"));
            foreach (DriveInfo drive in DriveInfo.GetDrives())
            {
                if (drive.DriveType != DriveType.Fixed || !drive.IsReady) continue;
                foreach (string suffix in new[] { "SteamLibrary", "Steam", @"Program Files (x86)\Steam", @"Program Files\Steam" })
                    Add(roots, System.IO.Path.Combine(drive.RootDirectory.FullName, suffix));
            }
            return roots;
        }
        public static List<Installation> Find(IEnumerable<string> steamRoots, Action<string> log)
        {
            var libraries = new List<string>();
            foreach (string root in steamRoots)
            {
                Add(libraries, root);
                foreach (string config in new[] { @"steamapps\libraryfolders.vdf", @"config\libraryfolders.vdf" })
                {
                    string path = System.IO.Path.Combine(root, config);
                    if (!File.Exists(path)) continue;
                    try
                    {
                        var folders = Vdf.Object(Vdf.Parse(File.ReadAllText(path)), "libraryfolders");
                        if (folders == null) continue;
                        foreach (var entry in folders)
                        {
                            int number;
                            if (!Int32.TryParse(entry.Key, out number)) continue;
                            var obj = entry.Value as Dictionary<string, object>;
                            Add(libraries, obj != null ? Vdf.String(obj, "path") : entry.Value as string);
                        }
                    }
                    catch (Exception error)
                    {
                        if (!(error is IOException || error is UnauthorizedAccessException || error is ArgumentException)) throw;
                        log("无法读取库配置：" + path + "（" + error.Message + "）");
                    }
                }
            }
            var found = new List<Installation>();
            foreach (string library in libraries)
            {
                string apps = System.IO.Path.Combine(library, "steamapps");
                string manifest = System.IO.Path.Combine(apps, "appmanifest_477160.acf");
                if (!File.Exists(manifest)) continue;
                try
                {
                    var state = Vdf.Object(Vdf.Parse(File.ReadAllText(manifest)), "AppState");
                    if (state == null || Vdf.String(state, "appid") != "477160") continue;
                    string folder = Vdf.String(state, "installdir");
                    if (String.IsNullOrWhiteSpace(folder) || folder == "." || folder == ".." || folder.IndexOfAny(new[] { '\\', '/', ':' }) >= 0) continue;
                    string target = System.IO.Path.Combine(apps, "common", folder);
                    if (!File.Exists(System.IO.Path.Combine(target, "Human.exe")) || !Directory.Exists(System.IO.Path.Combine(target, "Human_Data"))) continue;
                    long lastPlayed;
                    Int64.TryParse(Vdf.String(state, "LastPlayed"), out lastPlayed);
                    if (!found.Any(x => String.Equals(x.Path, target, StringComparison.OrdinalIgnoreCase)))
                        found.Add(new Installation { Path = System.IO.Path.GetFullPath(target), LastPlayed = lastPlayed });
                }
                catch (Exception error)
                {
                    if (!(error is IOException || error is UnauthorizedAccessException || error is ArgumentException)) throw;
                    log("无法读取 HFF 安装记录：" + error.Message);
                }
            }
            return found.OrderByDescending(x => x.LastPlayed).ToList();
        }
    }

}
