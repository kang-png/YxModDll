using System;
using System.Collections;
using System.Diagnostics;
using System.IO;
using System.Threading;
using UnityEngine;
using UnityEngine.Networking;
using YxMod64;

namespace YxModDll.Mod
{
    internal static class UpdaterBridgeUnity
    {
        private static bool started;
        private sealed class Work<T>
        {
            internal T Value;
            internal Exception Error;
            internal volatile bool Done;
            internal Work(Func<T> action)
            {
                ThreadPool.QueueUserWorkItem(state =>
                {
                    try { Value = action(); } catch (Exception error) { Error = error; }
                    finally { Done = true; }
                });
            }
        }
        internal static IEnumerator Run(string target)
        {
            if (started || IntPtr.Size != 8 || UpdaterBridge.Skipped(target) ||
                !String.IsNullOrEmpty(Environment.GetEnvironmentVariable("YXMOD_STARTUP_UPDATER"))) yield break;
            started = true;
            // Leave the initial menu load alone; network I/O is asynchronous.
            yield return new WaitForSeconds(8f);
            int pid;
            using (var game = Process.GetCurrentProcess()) pid = game.Id;
            foreach (string source in UpdaterBridge.Sources)
            {
                if (UpdaterBridge.Skipped(target)) yield break;
                string text;
                using (var request = UnityWebRequest.Get(ReleaseSources.ManifestSource(source) + "/YxModDll-x64.manifest"))
                {
                    request.timeout = 5;
                    yield return request.SendWebRequest();
                    if (request.isNetworkError || request.isHttpError) continue;
                    if (request.downloadHandler.data.Length > ReleaseManifest.MaximumBytes) continue;
                    text = request.downloadHandler.text;
                }
                ReleaseManifest manifest;
                var needed = new Work<bool>(() => UpdaterBridge.Needed(target, ReleaseManifest.Parse(text)));
                while (!needed.Done) yield return null;
                try
                {
                    if (needed.Error != null) throw needed.Error;
                    manifest = ReleaseManifest.Parse(text);
                    if (manifest.Updater == null) continue;
                    if (!needed.Value) yield break;
                }
                catch (Exception error)
                {
                    if (!(error is IOException || error is InvalidDataException || error is ArgumentException)) throw;
                    UnityEngine.Debug.Log("[YxMod][updater] " + error.Message); continue;
                }
                byte[] setup;
                UnityEngine.Debug.Log("[YxMod][updater] 后台下载新版更新器，不影响游戏启动。");
                using (var request = UnityWebRequest.Get(UpdaterBridge.InstallerUrl(source, manifest)))
                {
                    request.timeout = 300;
                    yield return request.SendWebRequest();
                    if (request.isNetworkError || request.isHttpError) continue;
                    setup = request.downloadHandler.data;
                }
                var handoff = new Work<bool>(() =>
                {
                    string installer = UpdaterBridge.Stage(target, text, setup);
                    if (installer == null) return false;
                    using (var child = Process.Start(UpdaterBridge.Launch(target, installer, pid))) { }
                    return true;
                });
                while (!handoff.Done) yield return null;
                try
                {
                    if (handoff.Error != null) throw handoff.Error;
                    if (!handoff.Value) yield break;
                    UnityEngine.Debug.Log("[YxMod][updater] 已交接新版安装器：更新器立即替换，运行组件退出游戏后替换。");
                    yield break;
                }
                catch (Exception error)
                {
                    if (!(error is IOException || error is InvalidDataException || error is ArgumentException || error is System.ComponentModel.Win32Exception || error is UnauthorizedAccessException)) throw;
                    UnityEngine.Debug.Log("[YxMod][updater] " + error.Message);
                }
            }
            UnityEngine.Debug.Log("[YxMod][updater] 暂未完成更新器升级，继续使用现有版本。");
        }
    }
}
