using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading;
using UnityEngine;
using UnityEngine.Networking;
using YxMod64;
using YxModDll.Mod.Emoji;

namespace YxModDll.Mod
{
    [Obfuscation(Exclude = true, Feature = "renaming,hidemethods", ApplyToMembers = true)]
    internal sealed class RuntimeComponents : MonoBehaviour
    {
        internal static string[] Sources = {
            "https://download.mc1.top/x64",
            "https://cdn.mc1.top/x64",
            "http://cdn2.mc1.top/x64",
            "https://fxclient.oss-cn-beijing.aliyuncs.com/YxModDll/x64",
            "https://raw.githubusercontent.com/kang-png/YxModDll-Static/main/x64",
            "https://edgeone.gh-proxy.com/https://raw.githubusercontent.com/kang-png/YxModDll-Static/main/x64"
        };
        [Obfuscation(Exclude = true, Feature = "renaming,hidemethods", ApplyToMembers = true)]
        internal sealed class Transfer
        {
            internal ComponentFile File;
            internal volatile bool Done;
            internal bool Success;
            internal Exception Error;
        }
        private static RuntimeComponents instance;
        private readonly Dictionary<string, Transfer> transfers = new Dictionary<string, Transfer>();
        private readonly Queue<Transfer> queue = new Queue<Transfer>();
        private bool pumping;
        internal static string Root { get { return Path.GetDirectoryName(Application.dataPath); } }
        internal static ComponentFile EmojiFile()
        {
            return new ComponentFile { Id = "emoji", Hash = EmojiAssetVersion.Hash, Size = EmojiAssetVersion.Size, When = "runtime",
                Path = ".yxmod-x64/assets/" + EmojiAssetVersion.Hash + "/YxModAssets-x64.dll",
                Url = "assets/" + EmojiAssetVersion.Hash + "/YxModAssets-x64.dll" };
        }
        private void Awake()
        {
            instance = this;
            Request(EmojiFile());
            if (!File.Exists(Path.Combine(Root, "skip_update.flag"))) StartCoroutine(Catalog());
        }
        internal static Transfer Request(ComponentFile file)
        {
            if (instance == null) return null;
            string key = file.Id + ":" + file.Hash;
            Transfer transfer;
            if (instance.transfers.TryGetValue(key, out transfer)) return transfer;
            transfer = new Transfer { File = file }; instance.transfers.Add(key, transfer); instance.queue.Enqueue(transfer);
            if (!instance.pumping) instance.StartCoroutine(instance.Pump());
            return transfer;
        }
        private IEnumerator Pump()
        {
            pumping = true;
            while (queue.Count > 0)
            {
                Transfer transfer = queue.Dequeue();
                yield return Download(transfer);
                if (transfer.Success && transfer.File.Hash == EmojiAssetVersion.Hash)
                {
                    EmojiAssetBundle.ResourceReady();
                    EmojiAtlas.Reload();
                    EmojiFont.Revision++;
                    EmojiTmp.ResourcesChanged();
                }
            }
            pumping = false;
        }
        private IEnumerator Download(Transfer transfer)
        {
            var item = transfer.File;
            if (item.Installed(Root)) { transfer.Success = true; transfer.Done = true; yield break; }
            foreach (string source in Sources)
            {
                byte[] bytes;
                using (var request = UnityWebRequest.Get(item.Source(source)))
                {
                    request.timeout = 30;
                    yield return request.SendWebRequest();
                    if (request.isNetworkError || request.isHttpError)
                    { transfer.Error = new IOException(request.error); continue; }
                    bytes = request.downloadHandler.data;
                }
                // Hash and disk writes run off the render thread. No updater
                // process, restart, or synchronous HTTP is involved.
                bool installed = false; Exception error = null; int completed = 0; string root = Root;
                ThreadPool.QueueUserWorkItem(state =>
                {
                    try { ComponentStore.Install(root, item, bytes); installed = true; }
                    catch (Exception failure) { error = failure; }
                    finally { Interlocked.Exchange(ref completed, 1); }
                });
                while (Interlocked.CompareExchange(ref completed, 0, 0) == 0) yield return null;
                if (installed)
                {
                    transfer.Success = true; transfer.Error = null;
                    Debug.Log("[YxMod] 资源已下载并缓存：" + item.Id); break;
                }
                transfer.Error = error;
                if (!(error is IOException || error is ArgumentException)) Debug.LogException(error);
            }
            transfer.Done = true;
            if (!transfer.Success) Debug.LogWarning("[YxMod] 资源暂未下载完成，游戏继续运行：" + item.Id + "; " + transfer.Error);
        }
        private IEnumerator Catalog()
        {
            yield return new WaitForSeconds(2);
            string codeHash = ReleaseManifest.Digest(File.ReadAllBytes(typeof(RuntimeComponents).Assembly.Location));
            foreach (string source in Sources)
            {
                string text;
                using (var request = UnityWebRequest.Get(ReleaseSources.ManifestSource(source).TrimEnd('/') + "/YxModDll-x64.manifest"))
                {
                    request.timeout = 5; yield return request.SendWebRequest();
                    if (request.isNetworkError || request.isHttpError || request.downloadHandler.data.Length > ReleaseManifest.MaximumBytes) continue;
                    text = request.downloadHandler.text;
                }
                ReleaseManifest manifest;
                try { manifest = ReleaseManifest.Parse(text); }
                catch (Exception error)
                {
                    if (!(error is IOException || error is ArgumentException)) throw;
                    Debug.LogWarning("[YxMod] 资源清单无效：" + error.Message); continue;
                }
                // A future release may use different layout metadata. Only the
                // current DLL's catalog can activate additional resources.
                if (manifest.Hash != codeHash) continue;
                foreach (var item in manifest.Files) if (item.When == "runtime") Request(item);
                yield break;
            }
        }
    }
}
