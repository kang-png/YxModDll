using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;
using YxModDll.Mod.Pets;

namespace YxModDll.Mod.Emoji
{
    [Obfuscation(Exclude = true, Feature = "renaming,hidemethods", ApplyToMembers = true)]
    internal sealed class FunBoxPack
    {
        internal string Id, Name, Cover, ThumbId;
        internal int Downloads;
    }

    [Obfuscation(Exclude = true, Feature = "renaming,hidemethods", ApplyToMembers = true)]
    internal static class FunBoxService
    {
        private static List<string> apiHosts, objectHosts;
        private static string objectHost;
        private static bool resolving;
        private static string resolutionError;
        private static readonly string[] Resolvers = {
            "https://223.5.5.5/resolve?name=resolve.fpfast.top&type=TXT",
            "https://dns.google/resolve?name=resolve.fpfast.top&type=TXT"
        };

        internal static IEnumerator Catalog(Action<List<FunBoxPack>, string> complete)
        {
            var writer = new FunBoxProtocol.Writer(); writer.String("");
            FunBoxProtocol.Reader response = null; string error = null;
            yield return Call(10, writer.Build(), (r, e) => { response = r; error = e; });
            List<FunBoxPack> packs = null;
            if (error == null)
            {
                try
                {
                    packs = response.List(r => {
                        string id = r.String(), name = r.String(); r.Int(); r.Long(); r.String();
                        int downloads = r.Int(); r.Int(); r.String(); string cover = r.String(); r.Long();
                        return new FunBoxPack { Id = id, Name = name, Downloads = downloads, ThumbId = cover, Cover = ObjectUrl("thumb", cover) };
                    });
                }
                catch (Exception e) { error = e.Message; }
            }
            complete(packs, error);
        }

        internal static IEnumerator Images(FunBoxPack pack, Action<List<EmojiData>, string> complete)
        {
            var writer = new FunBoxProtocol.Writer();
            writer.String(pack.Id); writer.String("");
            FunBoxProtocol.Reader response = null; string error = null;
            yield return Call(2, writer.Build(), (r, e) => { response = r; error = e; });
            List<EmojiData> images = null;
            if (error == null)
            {
                try
                {
                    int status = response.Int();
                    int index = 0;
                    images = response.List(r => {
                        r.String(); r.String(); string image = r.String(), name = r.String(), thumb = r.String();
                        return new EmojiData {
                            emojiName = string.IsNullOrWhiteSpace(name) ? pack.Name + " " + (++index) : name,
                            emojiUrl = ObjectUrl("image", image), thumbnailUrl = ObjectUrl("thumb", thumb)
                        };
                    });
                    string message = response.String();
                    if (status != 0) throw new InvalidOperationException(string.IsNullOrEmpty(message) ? "FunBox 表情包读取失败：" + status : message);
                    images.RemoveAll(item => string.IsNullOrEmpty(item.emojiUrl));
                }
                catch (Exception e) { error = e.Message; images = null; }
            }
            complete(images, error);
        }

        internal static string ObjectUrl(string type, string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            string url;
            if (id.StartsWith("https://", StringComparison.OrdinalIgnoreCase) || id.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
                return EmojiMediaProtocol.TryImageUrl(id, out url) ? url : null;
            if (id.Length > 512) throw new InvalidOperationException("FunBox 图片标识过长");
            return (objectHost ?? "https://opt.dtproj.top/obj") + "/vfile/" + type + "/" + Uri.EscapeDataString(id);
        }

        internal static IEnumerator ObjectUrls(string url, Action<List<string>> complete)
        {
            if (!IsObjectUrl(url)) { complete(new List<string> { url }); yield break; }
            string error = null;
            yield return Resolve(e => error = e);
            if (error != null) { complete(new List<string> { url }); yield break; }
            var result = new List<string>();
            string suffix = new Uri(url).AbsolutePath;
            suffix = suffix.Substring(suffix.IndexOf("/vfile/", StringComparison.Ordinal));
            foreach (string root in new[] { objectHost }.Concat(objectHosts))
            {
                string candidate = root + suffix;
                if (!result.Contains(candidate)) result.Add(candidate);
                if (result.Count == 2) break;
            }
            complete(result);
        }

        internal static void PreferObjectUrl(string url)
        {
            if (objectHosts == null) return;
            foreach (string root in objectHosts)
                if (url.StartsWith(root + "/vfile/", StringComparison.OrdinalIgnoreCase)) { objectHost = root; return; }
        }

        internal static bool IsObjectUrl(string url)
        {
            Uri uri;
            if (!Uri.TryCreate(url, UriKind.Absolute, out uri) || uri.Scheme != "https") return false;
            bool objectPath = uri.AbsolutePath.Contains("/vfile/image/") || uri.AbsolutePath.Contains("/vfile/thumb/");
            if (!objectPath) return false;
            if (uri.Host.EndsWith(".dtproj.top", StringComparison.OrdinalIgnoreCase)) return true;
            if (objectHosts != null) foreach (string host in objectHosts)
                if (url.StartsWith(host + "/vfile/", StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        private static IEnumerator Call(int operation, byte[] payload, Action<FunBoxProtocol.Reader, string> complete)
        {
            string error = null;
            yield return Resolve(e => error = e);
            if (error != null) { complete(null, error); yield break; }
            List<string> hosts = apiHosts, roots = objectHosts;
            // SM2 point multiplication must not block the Unity/UI thread.
            var preparation = Task.Factory.StartNew(() => FunBoxProtocol.Prepare(operation, payload));
            while (!preparation.IsCompleted) yield return null;
            if (preparation.IsFaulted) { complete(null, preparation.Exception.GetBaseException().Message); yield break; }
            FunBoxProtocol.Request packet = preparation.Result;
            foreach (string host in hosts.ToArray())
            {
                using (var request = new UnityWebRequest(host + "/funbox/api/req2", "POST"))
                {
                    request.uploadHandler = new UploadHandlerRaw(packet.Body);
                    request.downloadHandler = new DownloadHandlerBuffer(); request.timeout = 30;
                    request.SetRequestHeader("ph", FunBoxProtocol.Proof(DateTimeOffset.Now));
                    var pending = request.SendWebRequest();
                    while (!pending.isDone)
                    {
                        if (request.downloadedBytes > FunBoxProtocol.MaxResponseBytes) { request.Abort(); break; }
                        yield return null;
                    }
                    if (request.isNetworkError || request.isHttpError)
                    { error = "FunBox 连接失败：" + request.error; continue; }
                    FunBoxProtocol.Reader result = null;
                    try { result = FunBoxProtocol.Response(request.downloadHandler.data, packet.SessionKey); }
                    catch (Exception e) { error = e.Message; }
                    if (result == null) { complete(null, error); yield break; }
                    hosts.Remove(host); hosts.Insert(0, host); apiHosts = hosts; objectHosts = roots;
                    if (objectHost == null || !roots.Contains(objectHost)) objectHost = roots.Find(h => new Uri(h).Authority == new Uri(host).Authority) ?? roots[0];
                    complete(result, null); yield break;
                }
            }
            // A later user retry resolves the current addresses again after a transport failure.
            if (ReferenceEquals(apiHosts, hosts)) apiHosts = objectHosts = null;
            complete(null, error ?? "FunBox 服务器暂不可用，请稍后重试");
        }

        private static IEnumerator Resolve(Action<string> complete)
        {
            if (apiHosts != null && objectHosts != null) { complete(null); yield break; }
            if (resolving)
            {
                while (resolving) yield return null;
                complete(apiHosts != null && objectHosts != null ? null : resolutionError);
                yield break;
            }
            resolving = true;
            string error = "FunBox 服务器地址解析失败";
            resolutionError = error;
            try
            {
            foreach (string resolver in Resolvers)
            {
                using (var request = UnityWebRequest.Get(resolver))
                {
                    request.timeout = 12; yield return request.SendWebRequest();
                    if (request.isNetworkError || request.isHttpError) { error = "FunBox 地址解析失败：" + request.error; continue; }
                    try
                    {
                        var dns = (Dictionary<string, object>)PetJson.Parse(request.downloadHandler.text);
                        foreach (var answer in (List<object>)dns["Answer"])
                        {
                            var item = (Dictionary<string, object>)answer;
                            if (!item.ContainsKey("type") || (double)item["type"] != 16) continue;
                            string txt = ((string)item["data"]).Replace("\"", "").Replace(" ", "");
                            var record = (Dictionary<string, object>)PetJson.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(txt)));
                            List<string> api = Endpoints(record, "vapi"), raw = Endpoints(record, "vraw");
                            apiHosts = api; objectHosts = raw; objectHost = raw[0]; break;
                        }
                        if (apiHosts == null) throw new InvalidOperationException("FunBox 未返回可用服务器地址");
                    }
                    catch (Exception e) { error = "FunBox 地址解析失败：" + e.Message; }
                    if (apiHosts != null) { complete(null); yield break; }
                }
            }
            resolutionError = error;
            complete(error);
            }
            finally { resolving = false; }
        }

        private static List<string> Endpoints(Dictionary<string, object> record, string name)
        {
            var result = new List<string>();
            foreach (object value in (List<object>)record[name])
            {
                string address = value as string; Uri uri;
                if (result.Count == 8) break;
                if (!Uri.TryCreate(address, UriKind.Absolute, out uri) || uri.Scheme != "https" || uri.UserInfo.Length != 0
                    || uri.Query.Length != 0 || uri.Fragment.Length != 0) continue;
                result.Add(address.TrimEnd('/'));
            }
            if (result.Count == 0) throw new InvalidOperationException("FunBox 返回的服务器地址无效");
            return result;
        }
    }
}
