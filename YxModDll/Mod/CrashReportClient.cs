using System;
using System.Collections;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Threading;
using UnityEngine;
using UnityEngine.Networking;

namespace YxModDll.Mod
{
    [Obfuscation(Exclude = true, Feature = "renaming,hidemethods", ApplyToMembers = true)]
    internal sealed class CrashReportClient : MonoBehaviour
    {
        internal const string Endpoint = "https://download.mc1.top/api/crash/upload";
        private const string Preference = "yxmodUploadCrashLogs";
        private static bool started;
        private volatile bool prepared;
        private CrashLogStore.Prepared pending;
        private string preparationError;

        [Serializable, Obfuscation(Exclude = true, ApplyToMembers = true)]
        private sealed class Reply { public bool ok; public string id; public string sha256; }

        internal static bool Enabled
        {
            get { return PlayerPrefs.GetInt(Preference, 1) != 0; }
            set { PlayerPrefs.SetInt(Preference, value ? 1 : 0); PlayerPrefs.Save(); }
        }

        private void Awake()
        {
            if (started) return;
            started = true;
            if (Enabled) StartCoroutine(Run());
        }

        private IEnumerator Run()
        {
            string gameDirectory = Path.GetDirectoryName(Application.dataPath);
            string assemblyPath = typeof(CrashReportClient).Assembly.Location;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try { pending = CrashLogStore.Prepare(gameDirectory, assemblyPath); }
                // An exception escaping this worker could terminate Mono's process.
                catch (Exception ex) { preparationError = ex.Message; }
                finally { prepared = true; }
            });
            while (!prepared) yield return null;
            if (preparationError != null)
            { Debug.LogWarning("[YxMod] 崩溃日志检查失败：" + preparationError); yield break; }
            Debug.Log("[YxMod] Crash diagnostics build: " + pending.Build);
            foreach (string error in pending.Errors) Debug.LogWarning("[YxMod] " + error);
            foreach (var report in pending.Reports)
            {
                if (!Enabled) yield break;
                using (var request = new UnityWebRequest(Endpoint, "POST"))
                {
                    request.uploadHandler = new UploadHandlerRaw(report.Bytes);
                    request.downloadHandler = new DownloadHandlerBuffer();
                    request.SetRequestHeader("Content-Type", "text/plain; charset=utf-8");
                    request.SetRequestHeader("Content-Encoding", "gzip");
                    request.SetRequestHeader("X-YxMod-Client", pending.ClientId);
                    request.SetRequestHeader("X-YxMod-SHA256", report.Digest);
                    request.SetRequestHeader("X-YxMod-Log-Time", report.LogTime.ToString(CultureInfo.InvariantCulture));
                    request.timeout = 25;
                    request.redirectLimit = 0;
                    yield return request.SendWebRequest();
                    Reply reply = null;
                    if (!request.isNetworkError && !request.isHttpError)
                    {
                        try { reply = JsonUtility.FromJson<Reply>(request.downloadHandler.text); }
                        catch (ArgumentException) { }
                    }
                    if (reply == null || !reply.ok || reply.sha256 != report.Digest || string.IsNullOrEmpty(reply.id))
                    {
                        Debug.LogWarning("[YxMod] 崩溃日志补传未完成，将在下次启动重试（HTTP " + request.responseCode + "）。");
                        yield break;
                    }
                    // Receipt first, deletion second: a lost response can safely be retried.
                    string receiptError = null;
                    bool recorded = false;
                    ThreadPool.QueueUserWorkItem(_ =>
                    {
                        try { CrashLogStore.MarkSent(pending, report); }
                        catch (Exception ex) { receiptError = ex.Message; }
                        finally { Volatile.Write(ref recorded, true); }
                    });
                    while (!Volatile.Read(ref recorded)) yield return null;
                    if (receiptError != null) Debug.LogWarning("[YxMod] 保存崩溃日志回执失败：" + receiptError);
                    else Debug.Log("[YxMod] 上次崩溃日志已上传，报告 " + reply.id);
                }
            }
            pending = null;
        }
    }
}
