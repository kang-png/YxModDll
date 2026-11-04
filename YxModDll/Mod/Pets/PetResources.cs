using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine.Networking;

namespace YxModDll.Mod.Pets
{
    [System.Reflection.Obfuscation(Exclude = true, ApplyToMembers = true)]
    internal static class PetResources
    {
        internal static bool Busy { get; private set; }
        internal static bool HasPetAssets(PetDefinition def) => def != null && HasAction(def,"baby") && HasAction(def,"mature");
        internal static bool HasAction(PetDefinition def, string action)
        {
            if (def == null) return false;
            string folder = Path.Combine(PetPaths.BepInExRoot, def.SpriteDir);
            if (!Directory.Exists(folder)) return false;
            foreach (string file in Directory.GetFiles(folder,"*.png"))
            {
                string stem = Path.GetFileNameWithoutExtension(file); int at = stem.LastIndexOf('_'), count;
                if (at < 0 || stem.Substring(0,at) != action || !int.TryParse(stem.Substring(at+1),out count) || count < 1 || count > 60) continue;
                try
                {
                    byte[] header = new byte[24]; using (var input = File.OpenRead(file)) { if (input.Read(header,0,24) != 24) continue; }
                    if (header[0] != 137 || header[1] != 80 || header[2] != 78 || header[3] != 71 || header[12] != 73 || header[13] != 72 || header[14] != 68 || header[15] != 82) continue;
                    int width = (header[16]<<24)|(header[17]<<16)|(header[18]<<8)|header[19], height = (header[20]<<24)|(header[21]<<16)|(header[22]<<8)|header[23];
                    if (width >= count && width % count == 0 && height > 0) return true;
                }
                catch (IOException) { }
            }
            return false;
        }
        private static string EncodePath(string path) => string.Join("/",path.Split('/').Select(Uri.EscapeDataString));
        internal static IEnumerator DownloadMissing()
        {
            if (Busy) yield break;
            Busy = true;
            try
            {
                PetSnapshot candidate = PetManifest.Current;
                string warning = null;
                bool cache = false, localInvalid = false;
                if (File.Exists(PetManifest.LocalFile))
                {
                    try { candidate = PetManifest.Parse(File.ReadAllText(PetManifest.LocalFile,Encoding.UTF8),"本地配置"); }
                    catch (Exception e) when (e is IOException || e is FormatException || e is UnauthorizedAccessException) { PetManifest.Report(e.Message); PetHostUI.Print(e.Message); localInvalid=true; }
                    if (localInvalid) yield break;
                }
                else
                {
                    using (var request = UnityWebRequest.Get(PetAuthorService.Authenticated(PetAuthorService.ApiBase + "pets/manifest.json")))
                    {
                        request.timeout = 15; yield return request.SendWebRequest();
                        if (!request.isHttpError && !request.isNetworkError)
                        {
                            try
                            {
                                var file = PetAuthorService.ReadFile(request.downloadHandler.text);
                                // Gitee can return HTTP 200 + [] for a missing file.
                                if (file != null && !string.IsNullOrEmpty(file.content)) { candidate = PetManifest.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(file.content)),"远端清单"); cache = true; }
                            }
                            catch (FormatException e) { warning = e.Message; }
                        }
                        else if (request.responseCode != 404) warning = "清单读取失败，继续使用有效配置";
                    }
                }
                bool changed = false; int failed = 0;
                var directories = candidate.Pets.SelectMany(p => new[] {p.EggDir,p.SpriteDir}).Distinct().ToArray();
                foreach (string directory in directories)
                {
                    PetAuthorService.Entry[] files = null;
                    using (var request = UnityWebRequest.Get(PetAuthorService.Authenticated(PetAuthorService.ApiBase + EncodePath(directory))))
                    {
                        request.timeout=15; yield return request.SendWebRequest();
                        if (!request.isHttpError && !request.isNetworkError)
                            try { files=PetAuthorService.ReadDirectory(request.downloadHandler.text); } catch (FormatException) { }
                    }
                    if (files == null) { failed++; continue; }
                    string folder=Path.Combine(PetPaths.BepInExRoot,directory); Directory.CreateDirectory(folder);
                    foreach (var file in files)
                    {
                        string name=file?.name;
                        if (file == null || file.type != "file" || string.IsNullOrEmpty(name) || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || Path.GetFileName(name) != name || !name.EndsWith(".png",StringComparison.OrdinalIgnoreCase)) continue;
                        string path=Path.Combine(folder,name); if (File.Exists(path)) continue;
                        using (var request=UnityWebRequest.Get(PetAuthorService.RawBase + EncodePath(directory) + "/" + Uri.EscapeDataString(name)))
                        {
                            request.timeout=30; yield return request.SendWebRequest();
                            if (request.isHttpError || request.isNetworkError) { failed++; continue; }
                            byte[] data=request.downloadHandler.data;
                            if (data == null || data.Length < 24 || data[0] != 137 || data[1] != 80 || data[2] != 78 || data[3] != 71) { failed++; continue; }
                            File.WriteAllBytes(path+".tmp",data); File.Move(path+".tmp",path); changed=true;
                        }
                    }
                }
                if (warning != null) { PetManifest.Report(warning); PetHostUI.Print(warning); }
                if (failed > 0) PetHostUI.Print("部分宠物素材未能下载，缺少素材的宠物暂不可购买或切换");
                if (candidate != PetManifest.Current || changed)
                {
                    if (PetSystem.instance != null) PetSystem.instance.QueueCatalog(candidate,cache,changed);
                    else { PetManifest.Apply(candidate); if (cache) PetManifest.Cache(candidate); }
                }
            }
            finally { Busy=false; }
        }
    }
}
