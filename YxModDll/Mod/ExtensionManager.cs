using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using UnityEngine;
using YxModDll.Extensions;
using Debug = UnityEngine.Debug;

namespace YxModDll.Mod
{
    // One-time, stable YxMod-side extension host.
    // It owns only the bootstrap contract, mirror URLs and package cache. All HFFMomo
    // functionality lives in HFFMomo.Extension.dll, which is updated independently from
    // the HFFMomo repository. Existing installed versions load immediately; newer
    // packages are downloaded in the background and applied automatically next launch.
    [Obfuscation(Exclude = true, ApplyToMembers = true)]
    public sealed class ExtensionManager : MonoBehaviour
    {
        private const int HostApiVersion = 1;
        private const string ExtensionId = "hffmomo";
        private const string ManifestRelativePath = "extensions/hffmomo/manifest.json";

        // Download priority: Gitee first, then GitHub raw and CDN mirrors.
        private static readonly string[] MirrorTemplates = new string[]
        {
            "https://gitee.com/hffmomo/HFF-momo-Replace-the-official-default-model/raw/main/{0}",
            "https://raw.githubusercontent.com/HFFmomo/HFF-momo-Replace-the-official-default-model/main/{0}",
            "https://fastly.jsdelivr.net/gh/HFFmomo/HFF-momo-Replace-the-official-default-model@main/{0}",
            "https://cdn.jsdelivr.net/gh/HFFmomo/HFF-momo-Replace-the-official-default-model@main/{0}"
        };

        private static readonly Regex FlatJsonRegex = new Regex("\"([A-Za-z0-9_]+)\"\\s*:\\s*(?:\"((?:\\\\.|[^\"\\\\])*)\"|(-?[0-9]+))", RegexOptions.CultureInvariant);
        private static readonly Regex VersionRegex = new Regex("^[0-9]+\\.[0-9]+\\.[0-9]+$", RegexOptions.CultureInvariant);
        private static readonly Regex ShaRegex = new Regex("^[0-9a-f]{64}$", RegexOptions.CultureInvariant);
        private static readonly object HostLogLock = new object();

        private sealed class ExtensionManifest
        {
            public int Schema;
            public string Id;
            public string Name;
            public string Version;
            public int MinHost;
            public string EntryAssembly;
            public string EntryType;
            public string PackagePath;
            public long PackageSize;
            public string PackageSha256;
        }

        private string _gameRoot;
        private string _installRoot;
        private string _versionsRoot;
        private string _downloadsRoot;
        private string _dataDir;
        private string _statePath;
        private string _hostLogPath;
        private string _loadingDir;
        private bool _resolverInstalled;
        private IYxExtension _current;
        private Thread _updateThread;
        private volatile bool _quitting;

        private void Start()
        {
            try
            {
                string dataPath = Application.dataPath;
                _gameRoot = Path.GetDirectoryName(dataPath);
                _installRoot = Path.Combine(Path.Combine(Path.Combine(_gameRoot, "HFFMomo"), "Extensions"), ExtensionId);
                _versionsRoot = Path.Combine(_installRoot, "versions");
                _downloadsRoot = Path.Combine(_installRoot, "downloads");
                _dataDir = Path.Combine(_installRoot, "data");
                _statePath = Path.Combine(_installRoot, "state.json");
                _hostLogPath = Path.Combine(_installRoot, "host.log");
                Boot();
            }
            catch (Exception ex)
            {
                Warn("ExtensionManager.Start exception: " + ex);
            }
        }

        private void OnApplicationQuit()
        {
            _quitting = true;
            if (_updateThread != null && _updateThread.IsAlive && !_updateThread.Join(750))
                AppendHostLog("update worker still stopping");
            try { if (_current != null) _current.Shutdown(); }
            catch (Exception ex) { AppendHostLog("shutdown exception: " + ex.Message); }
            try { if (_resolverInstalled) AppDomain.CurrentDomain.AssemblyResolve -= OnAssemblyResolve; }
            catch { }
            _resolverInstalled = false;
            _current = null;
        }

        private void Boot()
        {
            Log("host api v" + HostApiVersion + " starting; installRoot=" + _installRoot);
            ExtensionManifest active;
            string activeDir;
            if (TryFindInstalled(out active, out activeDir))
            {
                Log("installed extension found: id=" + active.Id + " version=" + active.Version + " dir=" + activeDir);
                Activate(active, activeDir);
            }
            else
            {
                Log("no installed extension; bootstrapping in background");
                StartCoroutine(InstallFirstVersion());
            }
        }

        private System.Collections.IEnumerator InstallFirstVersion()
        {
            ExtensionManifest manifest = null;
            string directory = null;
            _updateThread = new Thread(delegate() { InstallPackage(out manifest, out directory); });
            _updateThread.IsBackground = true;
            _updateThread.Name = "YxModExtensionInstall";
            _updateThread.Start();
            while (!_updateThread.Join(0)) yield return null;
            if (_quitting) yield break;
            if (manifest == null)
            {
                Warn("bootstrap unavailable; will retry next launch");
                yield break;
            }
            // Harmony and Unity object creation must stay on the main thread.
            Activate(manifest, directory);
        }

        private void Activate(ExtensionManifest active, string activeDir)
        {
            IYxExtension loaded;
            if (TryLoadAndInitialize(active, activeDir, out loaded))
            {
                _current = loaded;
                WriteState(active, activeDir);
                CleanupOldVersions(activeDir);
                StartBackgroundUpdate(active);
                return;
            }

            Warn("active extension failed to initialize; trying another installed version as fallback");
            if (TryLoadFallback(activeDir, out active, out activeDir, out loaded))
            {
                _current = loaded;
                WriteState(active, activeDir);
                CleanupOldVersions(activeDir);
                StartBackgroundUpdate(active);
            }
            else
            {
                Error("no usable installed extension; continuing game without HFFMomo extension (YxMod itself is unaffected).");
            }
        }

        private void InstallPackage(out ExtensionManifest manifest, out string directory)
        {
            manifest = null;
            directory = null;
            try
            {
                int mirror;
                ExtensionManifest remote;
                if (!TryFetchBestManifest(AppendHostLog, out remote, out mirror))
                {
                    AppendHostLog("could not read extension manifest from any mirror");
                    return;
                }
                if (remote.MinHost > HostApiVersion)
                {
                    AppendHostLog("extension manifest requires host v" + remote.MinHost + " but this YxMod host is v" + HostApiVersion + "; skipped");
                    return;
                }
                string zipPath;
                if (!TryDownloadPackage(remote, AppendHostLog, out zipPath))
                {
                    AppendHostLog("could not download verified extension package");
                    return;
                }
                string dir = VersionDirFor(remote);
                if (!EnsureExtracted(remote, zipPath, dir, AppendHostLog))
                {
                    AppendHostLog("extension package extraction/validation failed");
                    return;
                }
                manifest = remote;
                directory = dir;
            }
            catch (Exception ex)
            {
                AppendHostLog("bootstrap exception: " + ex.Message);
                return;
            }
        }

        private void StartBackgroundUpdate(ExtensionManifest active)
        {
            // A first install already checked every mirror this launch.
            if (_updateThread != null || _quitting) return;
            string activeVersion = active.Version;
            string activeSha = active.PackageSha256;
            _updateThread = new Thread(delegate() { BackgroundUpdateWorker(activeVersion, activeSha); });
            _updateThread.IsBackground = true;
            _updateThread.Name = "YxModExtensionUpdate";
            _updateThread.Start();
        }

        // Runs off the Unity main thread. No UnityEngine API calls here.
        private void BackgroundUpdateWorker(string activeVersion, string activeSha)
        {
            try
            {
                AppendHostLog("background update check begins (active=" + activeVersion + ")");
                ExtensionManifest remote;
                int mirror;
                if (!TryFetchBestManifest(AppendHostLog, out remote, out mirror))
                {
                    AppendHostLog("background update check skipped: no mirror answered");
                    return;
                }
                if (remote.MinHost > HostApiVersion)
                {
                    AppendHostLog("background update skipped: requires newer host api v" + remote.MinHost + " (host v" + HostApiVersion + ")");
                    return;
                }
                int cmp = CompareVersion(remote.Version, activeVersion);
                if (cmp < 0)
                {
                    AppendHostLog("background update skipped: mirror version " + remote.Version + " is older than installed " + activeVersion + " (never downgrade)");
                    return;
                }
                if (cmp == 0)
                {
                    AppendHostLog("extension up to date: version=" + activeVersion);
                    return;
                }
                AppendHostLog("update available: " + activeVersion + " -> " + remote.Version + "; downloading from mirrors (Gitee first)");
                string zipPath;
                if (!TryDownloadPackage(remote, AppendHostLog, out zipPath))
                {
                    AppendHostLog("background update download failed; current version remains active");
                    return;
                }
                string dir = VersionDirFor(remote);
                if (!EnsureExtracted(remote, zipPath, dir, AppendHostLog))
                {
                    AppendHostLog("background update extraction failed; current version remains active");
                    return;
                }
                WriteState(remote, dir);
                AppendHostLog("update staged: version=" + remote.Version + " sha=" + remote.PackageSha256 + "; it will load automatically on next game launch");
            }
            catch (Exception ex)
            {
                AppendHostLog("background update worker exception: " + ex.Message);
            }
        }

        private Assembly OnAssemblyResolve(object sender, ResolveEventArgs args)
        {
            try
            {
                if (string.IsNullOrEmpty(_loadingDir)) return null;
                string simple = new AssemblyName(args.Name).Name;
                if (string.IsNullOrEmpty(simple)) return null;
                string candidate = Path.Combine(_loadingDir, simple + ".dll");
                if (File.Exists(candidate)) return Assembly.LoadFrom(candidate);
            }
            catch { }
            return null;
        }

        private bool TryLoadAndInitialize(ExtensionManifest manifest, string directory, out IYxExtension instance)
        {
            instance = null;
            try
            {
                string asmPath = Path.Combine(directory, manifest.EntryAssembly);
                if (!File.Exists(asmPath))
                {
                    Error("entry assembly missing: " + asmPath);
                    return false;
                }
                _loadingDir = directory;
                if (!_resolverInstalled)
                {
                    AppDomain.CurrentDomain.AssemblyResolve += OnAssemblyResolve;
                    _resolverInstalled = true;
                }
                Assembly asm = Assembly.LoadFrom(asmPath);
                Type type = asm.GetType(manifest.EntryType, false);
                if (type == null)
                {
                    Error("entry type not found: " + manifest.EntryType + " in " + asmPath);
                    return false;
                }
                if (!typeof(IYxExtension).IsAssignableFrom(type))
                {
                    Error("entry type does not implement YxModDll.Extensions.IYxExtension: " + type.FullName);
                    return false;
                }
                IYxExtension ext = (IYxExtension)Activator.CreateInstance(type);
                string hostVersion = typeof(ExtensionManager).Assembly.GetName().Version.ToString();
                YxExtensionContext ctx = new YxExtensionContext(
                    HostApiVersion, manifest.Id, manifest.Version, _gameRoot, directory, _dataDir, hostVersion,
                    delegate(string msg) { Log(msg); },
                    delegate(string msg) { Warn(msg); },
                    delegate(string msg) { Error(msg); });
                ext.Initialize(ctx);
                instance = ext;
                Log("extension initialized: id=" + manifest.Id + " version=" + manifest.Version + " entry=" + manifest.EntryType);
                return true;
            }
            catch (Exception ex)
            {
                Error("extension initialization failed: " + ex);
                return false;
            }
        }

        private bool TryLoadFallback(string failedDir, out ExtensionManifest manifest, out string directory, out IYxExtension instance)
        {
            manifest = null;
            directory = null;
            instance = null;
            try
            {
                if (!Directory.Exists(_versionsRoot)) return false;
                string failedFull = failedDir == null ? "" : Path.GetFullPath(failedDir);
                string[] dirs = Directory.GetDirectories(_versionsRoot)
                    .Where(d => !d.EndsWith(".staging", StringComparison.OrdinalIgnoreCase))
                    .OrderByDescending(d => Directory.GetLastWriteTimeUtc(d))
                    .ToArray();
                foreach (string dir in dirs)
                {
                    if (string.Equals(Path.GetFullPath(dir), failedFull, StringComparison.OrdinalIgnoreCase)) continue;
                    ExtensionManifest candidate;
                    if (!TryReadInstalledManifest(dir, out candidate)) continue;
                    Warn("trying fallback extension version=" + candidate.Version + " dir=" + dir);
                    if (TryLoadAndInitialize(candidate, dir, out instance))
                    {
                        manifest = candidate;
                        directory = dir;
                        return true;
                    }
                }
            }
            catch (Exception ex)
            {
                Warn("fallback scan failed: " + ex.Message);
            }
            return false;
        }

        private bool TryFindInstalled(out ExtensionManifest manifest, out string directory)
        {
            manifest = null;
            directory = null;
            try
            {
                if (File.Exists(_statePath))
                {
                    Dictionary<string, string> state = ParseFlatJson(File.ReadAllText(_statePath, Encoding.UTF8));
                    string version, sha, rel;
                    if (state.TryGetValue("activeVersion", out version) && state.TryGetValue("dir", out rel))
                    {
                        string full = Path.GetFullPath(Path.Combine(_installRoot, rel.Replace('/', Path.DirectorySeparatorChar)));
                        if (IsInside(full, _versionsRoot) && Directory.Exists(full))
                        {
                            ExtensionManifest candidate;
                            if (TryReadInstalledManifest(full, out candidate) && candidate.Version == version)
                            {
                                manifest = candidate;
                                directory = full;
                                return true;
                            }
                        }
                    }
                }
                if (Directory.Exists(_versionsRoot))
                {
                    foreach (string dir in Directory.GetDirectories(_versionsRoot)
                        .Where(d => !d.EndsWith(".staging", StringComparison.OrdinalIgnoreCase))
                        .OrderByDescending(d => Directory.GetLastWriteTimeUtc(d)))
                    {
                        ExtensionManifest candidate;
                        if (!TryReadInstalledManifest(dir, out candidate)) continue;
                        manifest = candidate;
                        directory = Path.GetFullPath(dir);
                        return true;
                    }
                }
            }
            catch (Exception ex)
            {
                Warn("installed extension scan failed: " + ex.Message);
            }
            return false;
        }

        private bool TryReadInstalledManifest(string dir, out ExtensionManifest manifest)
        {
            manifest = null;
            try
            {
                string infoPath = Path.Combine(dir, "installed.json");
                if (!File.Exists(infoPath)) return false;
                ExtensionManifest m;
                string error;
                if (!TryParseManifest(File.ReadAllText(infoPath, Encoding.UTF8), out m, out error)) return false;
                if (!File.Exists(Path.Combine(dir, m.EntryAssembly))) return false;
                manifest = m;
                return true;
            }
            catch { return false; }
        }

        private void WriteState(ExtensionManifest manifest, string directory)
        {
            try
            {
                Directory.CreateDirectory(_installRoot);
                string rel = "versions/" + Path.GetFileName(directory);
                string json = "{\"activeVersion\":\"" + JsonEscape(manifest.Version) + "\",\"packageSha256\":\"" + manifest.PackageSha256 + "\",\"dir\":\"" + JsonEscape(rel) + "\"}";
                string temp = _statePath + ".tmp";
                File.WriteAllText(temp, json, new UTF8Encoding(false));
                File.Copy(temp, _statePath, true);
                try { File.Delete(temp); } catch { }
            }
            catch (Exception ex)
            {
                AppendHostLog("state write failed: " + ex.Message);
            }
        }

        private void CleanupOldVersions(string activeDir)
        {
            try
            {
                if (!Directory.Exists(_versionsRoot)) return;
                string activeFull = Path.GetFullPath(activeDir);
                string[] others = Directory.GetDirectories(_versionsRoot)
                    .Where(d => !d.EndsWith(".staging", StringComparison.OrdinalIgnoreCase))
                    .Where(d => !string.Equals(Path.GetFullPath(d), activeFull, StringComparison.OrdinalIgnoreCase))
                    .OrderByDescending(d => Directory.GetLastWriteTimeUtc(d))
                    .ToArray();
                foreach (string d in others.Skip(1))
                {
                    try { DeleteDirectoryInsideVersions(d); } catch { }
                }
            }
            catch { }
        }

        private bool TryFetchBestManifest(Action<string> log, out ExtensionManifest best, out int bestMirror)
        {
            best = null;
            bestMirror = -1;
            string tempDir = Path.GetTempPath();
            for (int i = 0; !_quitting && i < MirrorTemplates.Length; i++)
            {
                string temp = Path.Combine(tempDir, "yxmod_ext_manifest_" + Guid.NewGuid().ToString("N") + ".json");
                try
                {
                    string url = string.Format(CultureInfo.InvariantCulture, MirrorTemplates[i], ManifestRelativePath);
                    url += (url.Contains("?") ? "&" : "?") + "t=" + DateTime.UtcNow.Ticks.ToString(CultureInfo.InvariantCulture);
                    string err;
                    if (!RunCurl(url, temp, 4, 12, out err))
                    {
                        log("manifest mirror[" + i + "] unavailable: " + err);
                        continue;
                    }
                    ExtensionManifest m;
                    string parseError;
                    if (!TryParseManifest(File.ReadAllText(temp, Encoding.UTF8), out m, out parseError))
                    {
                        log("manifest mirror[" + i + "] invalid: " + parseError);
                        continue;
                    }
                    log("manifest mirror[" + i + "] -> id=" + m.Id + " version=" + m.Version);
                    if (best == null || CompareVersion(m.Version, best.Version) > 0)
                    {
                        best = m;
                        bestMirror = i;
                    }
                }
                catch (Exception ex)
                {
                    log("manifest mirror[" + i + "] error: " + ex.Message);
                }
                finally
                {
                    try { if (File.Exists(temp)) File.Delete(temp); } catch { }
                }
            }
            return best != null;
        }

        private bool TryDownloadPackage(ExtensionManifest m, Action<string> log, out string zipPath)
        {
            zipPath = null;
            try
            {
                Directory.CreateDirectory(_downloadsRoot);
                string zip = Path.Combine(_downloadsRoot, "pkg_" + m.PackageSha256.Substring(0, 16) + ".zip");
                if (File.Exists(zip))
                {
                    long len = new FileInfo(zip).Length;
                    if (len == m.PackageSize && string.Equals(Sha256File(zip), m.PackageSha256, StringComparison.OrdinalIgnoreCase))
                    {
                        log("package cache hit: version=" + m.Version + " sha256=" + m.PackageSha256.Substring(0, 12));
                        zipPath = zip;
                        return true;
                    }
                    try { File.Delete(zip); } catch { }
                }
                for (int i = 0; !_quitting && i < MirrorTemplates.Length; i++)
                {
                    string temp = zip + ".tmp";
                    try
                    {
                        if (File.Exists(temp)) File.Delete(temp);
                        string url = string.Format(CultureInfo.InvariantCulture, MirrorTemplates[i], m.PackagePath);
                        log("package download mirror[" + i + "] version=" + m.Version + " size=" + m.PackageSize);
                        string err;
                        if (!RunCurl(url, temp, 5, 120, out err))
                        {
                            if (File.Exists(temp)) File.Delete(temp);
                            log("package mirror[" + i + "] failed: " + err);
                            continue;
                        }
                        long len = new FileInfo(temp).Length;
                        string sha = Sha256File(temp);
                        if (len != m.PackageSize || !string.Equals(sha, m.PackageSha256, StringComparison.OrdinalIgnoreCase))
                        {
                            log("package mirror[" + i + "] verification failed: size=" + len + " sha=" + sha.Substring(0, 12) + " expected size=" + m.PackageSize + " sha=" + m.PackageSha256.Substring(0, 12));
                            try { File.Delete(temp); } catch { }
                            continue;
                        }
                        if (File.Exists(zip)) File.Delete(zip);
                        File.Move(temp, zip);
                        log("package verified from mirror[" + i + "] sha256=" + m.PackageSha256.Substring(0, 12));
                        zipPath = zip;
                        return true;
                    }
                    catch (Exception ex)
                    {
                        log("package mirror[" + i + "] exception: " + ex.Message);
                        try { if (File.Exists(temp)) File.Delete(temp); } catch { }
                    }
                }
            }
            catch (Exception ex)
            {
                log("package download exception: " + ex.Message);
            }
            return false;
        }

        private string VersionDirFor(ExtensionManifest m)
        {
            return Path.Combine(_versionsRoot, m.Version + "_" + m.PackageSha256.Substring(0, 8));
        }

        private bool EnsureExtracted(ExtensionManifest m, string zipPath, string versionDir, Action<string> log)
        {
            string staging = versionDir + ".staging";
            try
            {
                Directory.CreateDirectory(_versionsRoot);
                ExtensionManifest existing;
                if (TryReadInstalledManifest(versionDir, out existing) && existing.PackageSha256 == m.PackageSha256 && existing.Version == m.Version)
                {
                    log("verified package already extracted: " + Path.GetFileName(versionDir));
                    return true;
                }
                if (Directory.Exists(versionDir)) DeleteDirectoryInsideVersions(versionDir);
                if (Directory.Exists(staging)) DeleteDirectoryInsideVersions(staging);
                Directory.CreateDirectory(staging);
                string stagingFull = Path.GetFullPath(staging) + Path.DirectorySeparatorChar;
                // Unity 2017 Mono lacks System.IO.Compression 4.2; use a DeflateStream-only reader.
                ExtractZipSafely(zipPath, staging, stagingFull);
                string entryAsm = Path.Combine(staging, m.EntryAssembly);
                if (!File.Exists(entryAsm)) throw new FileNotFoundException("entry assembly missing from package", entryAsm);
                File.WriteAllText(Path.Combine(staging, "installed.json"), ManifestToJson(m), new UTF8Encoding(false));
                Directory.Move(staging, versionDir);
                log("package extracted and validated: " + Path.GetFileName(versionDir));
                return true;
            }
            catch (Exception ex)
            {
                log("package extraction failed: " + ex.Message);
                try { if (Directory.Exists(staging)) DeleteDirectoryInsideVersions(staging); } catch { }
                return false;
            }
        }

        private static int ReadU16(byte[] b, int offset)
        {
            return b[offset] | (b[offset + 1] << 8);
        }

        private static uint ReadU32(byte[] b, int offset)
        {
            return (uint)(b[offset] | (b[offset + 1] << 8) | (b[offset + 2] << 16) | (b[offset + 3] << 24));
        }

        private static uint ComputeCrc32(byte[] data)
        {
            uint crc = 0xffffffffu;
            for (int i = 0; i < data.Length; i++)
            {
                crc ^= data[i];
                for (int k = 0; k < 8; k++)
                    crc = (crc & 1u) != 0 ? (crc >> 1) ^ 0xedb88320u : crc >> 1;
            }
            return ~crc;
        }

        // Minimal ZIP extractor: central-directory driven, stored/deflate only, no Zip64,
        // validates CRC and uncompressed size, rejects encrypted entries, duplicates and
        // any path that escapes the staging directory.
        private static void ExtractZipSafely(string zipPath, string staging, string stagingFull)
        {
            byte[] zip = File.ReadAllBytes(zipPath);
            if (zip.Length < 22) throw new InvalidDataException("zip too short");
            int tailStart = Math.Max(0, zip.Length - 65557);
            int eocd = -1;
            for (int i = zip.Length - 22; i >= tailStart; i--)
            {
                if (zip[i] == 0x50 && zip[i + 1] == 0x4b && zip[i + 2] == 0x05 && zip[i + 3] == 0x06)
                {
                    int commentLen = ReadU16(zip, i + 20);
                    if (i + 22 + commentLen == zip.Length) { eocd = i; break; }
                }
            }
            if (eocd < 0) throw new InvalidDataException("zip end record not found");
            int disk = ReadU16(zip, eocd + 4), cdDisk = ReadU16(zip, eocd + 6);
            int entriesDisk = ReadU16(zip, eocd + 8), total = ReadU16(zip, eocd + 10);
            uint cdSize = ReadU32(zip, eocd + 12), cdOffset = ReadU32(zip, eocd + 16);
            if (disk != 0 || cdDisk != 0 || entriesDisk != total) throw new InvalidDataException("multi-disk zip not supported");
            if (total == 0xffff || cdSize == 0xffffffffu || cdOffset == 0xffffffffu) throw new InvalidDataException("zip64 not supported");
            long cdStart = cdOffset, cdEnd = cdStart + cdSize;
            if (cdEnd > zip.Length || cdStart < 0) throw new InvalidDataException("invalid zip central directory");
            long pos = cdStart;
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int e = 0; e < total; e++)
            {
                if (pos + 46 > cdEnd) throw new InvalidDataException("truncated zip central directory");
                int o = (int)pos;
                if (ReadU32(zip, o) != 0x02014b50u) throw new InvalidDataException("invalid zip central entry");
                int flags = ReadU16(zip, o + 8), method = ReadU16(zip, o + 10);
                uint crc = ReadU32(zip, o + 16);
                int compSize = (int)ReadU32(zip, o + 20), uncompSize = (int)ReadU32(zip, o + 24);
                int nameLen = ReadU16(zip, o + 28), extraLen = ReadU16(zip, o + 30), commentLen = ReadU16(zip, o + 32);
                uint localOffset = ReadU32(zip, o + 42);
                long next = pos + 46L + nameLen + extraLen + commentLen;
                if (next > cdEnd) throw new InvalidDataException("truncated zip central directory");
                string rel = Encoding.UTF8.GetString(zip, o + 46, nameLen).Replace('\\', '/');
                pos = next;
                if (rel.Length == 0) continue;
                if ((flags & 1) != 0) throw new InvalidDataException("encrypted zip entry not supported");
                if (compSize < 0 || uncompSize < 0 || uncompSize > 64 * 1024 * 1024) throw new InvalidDataException("zip entry too large");
                if (rel.StartsWith("/", StringComparison.Ordinal) || rel.IndexOf(':') >= 0 || rel.IndexOf('\0') >= 0)
                    throw new InvalidDataException("unsafe zip entry path: " + rel);
                string relTrim = rel.EndsWith("/", StringComparison.Ordinal) ? rel.Substring(0, rel.Length - 1) : rel;
                foreach (string seg in relTrim.Split('/'))
                    if (seg.Length == 0 || seg == "." || seg == "..") throw new InvalidDataException("unsafe zip entry path: " + rel);
                if (!seen.Add(relTrim)) throw new InvalidDataException("duplicate zip entry: " + rel);
                string dest = Path.GetFullPath(Path.Combine(staging, rel.Replace('/', Path.DirectorySeparatorChar)));
                if (!dest.StartsWith(stagingFull, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("unsafe zip entry path: " + rel);
                if (rel.EndsWith("/", StringComparison.Ordinal)) { Directory.CreateDirectory(dest); continue; }
                if (method != 0 && method != 8) throw new InvalidDataException("unsupported zip compression method " + method);
                long lo = localOffset;
                if (lo + 30 > zip.Length || ReadU32(zip, (int)lo) != 0x04034b50u) throw new InvalidDataException("invalid zip local entry");
                int lName = ReadU16(zip, (int)lo + 26), lExtra = ReadU16(zip, (int)lo + 28);
                long dataOff = lo + 30 + lName + lExtra;
                if (dataOff + compSize > zip.Length) throw new InvalidDataException("truncated zip entry data");
                byte[] data;
                if (method == 0)
                {
                    if (compSize != uncompSize) throw new InvalidDataException("invalid stored zip entry size");
                    data = new byte[uncompSize];
                    if (uncompSize > 0) Buffer.BlockCopy(zip, (int)dataOff, data, 0, uncompSize);
                }
                else
                {
                    using (MemoryStream input = new MemoryStream(zip, (int)dataOff, compSize, false))
                    using (DeflateStream deflate = new DeflateStream(input, CompressionMode.Decompress))
                    using (MemoryStream output = new MemoryStream(uncompSize))
                    {
                        deflate.CopyTo(output);
                        data = output.ToArray();
                    }
                    if (data.Length != uncompSize) throw new InvalidDataException("zip entry size mismatch: " + rel);
                }
                if (ComputeCrc32(data) != crc) throw new InvalidDataException("zip entry crc mismatch: " + rel);
                Directory.CreateDirectory(Path.GetDirectoryName(dest));
                File.WriteAllBytes(dest, data);
            }
        }
        private void DeleteDirectoryInsideVersions(string path)
        {
            string full = Path.GetFullPath(path);
            string root = Path.GetFullPath(_versionsRoot) + Path.DirectorySeparatorChar;
            if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("refuse to delete outside versions directory");
            if (Directory.Exists(full)) Directory.Delete(full, true);
        }

        private static bool IsInside(string fullPath, string root)
        {
            string rootFull = Path.GetFullPath(root) + Path.DirectorySeparatorChar;
            return Path.GetFullPath(fullPath).StartsWith(rootFull, StringComparison.OrdinalIgnoreCase);
        }

        // Runs curl.exe (available on supported Windows versions) so TLS/proxies match the rest of YxMod.
        // No UnityEngine calls are made here; safe for both main thread bootstrap and worker updates.
        private bool RunCurl(string url, string outFile, int connectTimeoutSeconds, int maxTimeSeconds, out string error)
        {
            error = "";
            try
            {
                string curl = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "curl.exe");
                if (!File.Exists(curl)) curl = "curl.exe";
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = curl;
                psi.Arguments = "-sS -L --fail --connect-timeout " + connectTimeoutSeconds.ToString(CultureInfo.InvariantCulture)
                    + " --max-time " + maxTimeSeconds.ToString(CultureInfo.InvariantCulture)
                    + " -A \"YxMod-ExtensionHost/1\" -o \"" + outFile + "\" \"" + url + "\"";
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.WindowStyle = ProcessWindowStyle.Hidden;
                // curl writes the body directly to disk. Avoid Mono pipe-reader threads
                // that can outlive Unity shutdown when a child holds an inherited handle.
                using (Process p = new Process())
                {
                    p.StartInfo = psi;
                    if (_quitting) { error = "shutting down"; return false; }
                    if (!p.Start()) { error = "curl start failed"; return false; }
                    Stopwatch timer = Stopwatch.StartNew();
                    while (!p.WaitForExit(100))
                    {
                        if (!_quitting && timer.ElapsedMilliseconds < (maxTimeSeconds + 10) * 1000) continue;
                        if (!p.HasExited) p.Kill();
                        error = _quitting ? "shutting down" : "curl timed out";
                        return false;
                    }
                    if (p.ExitCode != 0)
                    {
                        error = "curl exit=" + p.ExitCode;
                        return false;
                    }
                }
                if (!File.Exists(outFile) || new FileInfo(outFile).Length == 0) { error = "empty response"; return false; }
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        private static string Sha256File(string path)
        {
            using (SHA256 sha = SHA256.Create())
            using (FileStream fs = File.OpenRead(path))
            {
                byte[] hash = sha.ComputeHash(fs);
                StringBuilder sb = new StringBuilder(hash.Length * 2);
                foreach (byte b in hash) sb.Append(b.ToString("x2", CultureInfo.InvariantCulture));
                return sb.ToString();
            }
        }

        private static int CompareVersion(string a, string b)
        {
            Version va, vb;
            if (!Version.TryParse(a, out va) || !Version.TryParse(b, out vb)) return string.CompareOrdinal(a, b);
            int c = va.Major.CompareTo(vb.Major);
            if (c != 0) return c;
            c = va.Minor.CompareTo(vb.Minor);
            if (c != 0) return c;
            return va.Build.CompareTo(vb.Build);
        }

        private static Dictionary<string, string> ParseFlatJson(string text)
        {
            Dictionary<string, string> d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (Match m in FlatJsonRegex.Matches(text ?? ""))
            {
                string key = m.Groups[1].Value;
                string value = m.Groups[2].Success ? JsonUnescape(m.Groups[2].Value) : m.Groups[3].Value;
                d[key] = value;
            }
            return d;
        }

        private static bool TryParseManifest(string text, out ExtensionManifest m, out string error)
        {
            m = null;
            error = "";
            try
            {
                Dictionary<string, string> d = ParseFlatJson(text);
                int schema, minHost;
                long packageSize;
                string id, version, entryAssembly, entryType, packagePath, packageSha256;
                if (!d.TryGetValue("schema", out id) || id != "1") { error = "schema must be 1"; return false; }
                schema = 1;
                if (!d.TryGetValue("id", out id) || id != ExtensionId) { error = "unexpected id"; return false; }
                if (!d.TryGetValue("version", out version) || !VersionRegex.IsMatch(version)) { error = "invalid version"; return false; }
                if (!d.TryGetValue("minHost", out id) || !int.TryParse(id, NumberStyles.Integer, CultureInfo.InvariantCulture, out minHost) || minHost < 1) { error = "invalid minHost"; return false; }
                if (!d.TryGetValue("entryAssembly", out entryAssembly) || !IsSafeFileName(entryAssembly) || !entryAssembly.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)) { error = "invalid entryAssembly"; return false; }
                if (!d.TryGetValue("entryType", out entryType) || !Regex.IsMatch(entryType, "^[A-Za-z_][A-Za-z0-9_.]+$")) { error = "invalid entryType"; return false; }
                if (!d.TryGetValue("packagePath", out packagePath) || !IsSafeRelativePath(packagePath)) { error = "invalid packagePath"; return false; }
                if (!d.TryGetValue("packageSize", out id) || !long.TryParse(id, NumberStyles.Integer, CultureInfo.InvariantCulture, out packageSize) || packageSize <= 0 || packageSize > 64L * 1024 * 1024) { error = "invalid packageSize"; return false; }
                if (!d.TryGetValue("packageSha256", out packageSha256) || !ShaRegex.IsMatch(packageSha256)) { error = "invalid packageSha256"; return false; }
                string name;
                if (!d.TryGetValue("name", out name)) name = ExtensionId;
                m = new ExtensionManifest
                {
                    Schema = schema,
                    Id = ExtensionId,
                    Name = name,
                    Version = version,
                    MinHost = minHost,
                    EntryAssembly = entryAssembly,
                    EntryType = entryType,
                    PackagePath = packagePath,
                    PackageSize = packageSize,
                    PackageSha256 = packageSha256
                };
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        private static string ManifestToJson(ExtensionManifest m)
        {
            return "{\"schema\":" + m.Schema.ToString(CultureInfo.InvariantCulture)
                + ",\"id\":\"" + JsonEscape(m.Id)
                + "\",\"name\":\"" + JsonEscape(m.Name)
                + "\",\"version\":\"" + JsonEscape(m.Version)
                + "\",\"minHost\":" + m.MinHost.ToString(CultureInfo.InvariantCulture)
                + ",\"entryAssembly\":\"" + JsonEscape(m.EntryAssembly)
                + "\",\"entryType\":\"" + JsonEscape(m.EntryType)
                + "\",\"packagePath\":\"" + JsonEscape(m.PackagePath)
                + "\",\"packageSize\":" + m.PackageSize.ToString(CultureInfo.InvariantCulture)
                + ",\"packageSha256\":\"" + JsonEscape(m.PackageSha256) + "\"}";
        }

        private static bool IsSafeFileName(string name)
        {
            if (string.IsNullOrEmpty(name) || name == "." || name == "..") return false;
            if (name.IndexOfAny(new char[] { '/', '\\', ':', '*', '?', '\"', '<', '>', '|' }) >= 0) return false;
            return name.Trim().Length == name.Length;
        }

        private static bool IsSafeRelativePath(string path)
        {
            if (string.IsNullOrEmpty(path) || path.StartsWith("/", StringComparison.Ordinal) || path.StartsWith("\\", StringComparison.Ordinal)) return false;
            if (path.IndexOf('\\') >= 0 || path.IndexOf(':') >= 0) return false;
            foreach (string seg in path.Split('/'))
                if (seg.Length == 0 || seg == "." || seg == "..") return false;
            return true;
        }

        private static string JsonEscape(string s)
        {
            if (s == null) return "";
            return s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "\\r").Replace("\n", "\\n");
        }

        private static string JsonUnescape(string s)
        {
            if (s.IndexOf('\\') < 0) return s;
            StringBuilder sb = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c != '\\' || i + 1 >= s.Length) { sb.Append(c); continue; }
                char n = s[++i];
                switch (n)
                {
                    case '\"': sb.Append('\"'); break;
                    case '\\': sb.Append('\\'); break;
                    case '/': sb.Append('/'); break;
                    case 'n': sb.Append('\n'); break;
                    case 'r': sb.Append('\r'); break;
                    case 't': sb.Append('\t'); break;
                    case 'b': sb.Append('\b'); break;
                    case 'f': sb.Append('\f'); break;
                    default: sb.Append(n); break;
                }
            }
            return sb.ToString();
        }

        private void AppendHostLog(string message)
        {
            try
            {
                if (string.IsNullOrEmpty(_hostLogPath)) return;
                Directory.CreateDirectory(Path.GetDirectoryName(_hostLogPath));
                lock (HostLogLock)
                {
                    File.AppendAllText(_hostLogPath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture) + " " + message + "\r\n", new UTF8Encoding(false));
                }
            }
            catch { }
        }

        private void Log(string message)
        {
            AppendHostLog(message);
            Debug.Log("[YxMod.Extensions] " + message);
        }

        private void Warn(string message)
        {
            AppendHostLog("WARN " + message);
            Debug.LogWarning("[YxMod.Extensions] " + message);
        }

        private void Error(string message)
        {
            AppendHostLog("ERROR " + message);
            Debug.LogError("[YxMod.Extensions] " + message);
        }
    }

}
