// Pet-only workflow adapted with permission from testdify ef55f41 ResourceDownloader.
using System;
using System.Collections;
using System.IO;
using UnityEngine.Networking;

namespace YxModDll.Mod.Pets
{
    [System.Reflection.Obfuscation(Exclude = true, ApplyToMembers = true)]
    internal static class PetResources
    {
        private static readonly string[] Directories = { "_shared", "cupcake", "jellyfish", "bear", "matcha", "capybara", "kuromi", "cat" };
        internal static IEnumerator DownloadMissing()
        {
            bool changed = false;
            foreach (string directory in Directories)
            {
                PetAuthorService.Entry[] files = null;
                using (var request = UnityWebRequest.Get(PetAuthorService.Authenticated(PetAuthorService.ApiBase + "pets/" + directory)))
                {
                    request.timeout = 15;
                    yield return request.SendWebRequest();
                    if (!request.isHttpError && !request.isNetworkError)
                    {
                        try { files = PetAuthorService.ReadDirectory(request.downloadHandler.text); }
                        catch { }
                    }
                }
                if (files == null) continue;
                string folder = Path.Combine(PetPaths.BepInExRoot, "pets", directory);
                Directory.CreateDirectory(folder);
                foreach (var file in files)
                {
                    string name = file.name;
                    if (file.type != "file" || string.IsNullOrEmpty(name) || Path.GetFileName(name) != name
                        || name.IndexOfAny(new[] { '/', '\\' }) >= 0 || !name.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) continue;
                    string path = Path.Combine(folder, name);
                    if (File.Exists(path)) continue;
                    string temporary = path + ".tmp";
                    using (var request = UnityWebRequest.Get(PetAuthorService.RawBase + "pets/" + directory + "/" + Uri.EscapeDataString(name)))
                    {
                        request.timeout = 30;
                        yield return request.SendWebRequest();
                        if (request.isHttpError || request.isNetworkError) continue;
                        byte[] data = request.downloadHandler.data;
                        if (data == null || data.Length < 8 || data[0] != 137 || data[1] != 80 || data[2] != 78 || data[3] != 71) continue;
                        File.WriteAllBytes(temporary, data);
                    }
                    File.Move(temporary, path);
                    changed = true;
                }
            }
            if (changed) PetSystem.instance?.OnPetAssetsDownloaded();
        }
    }
}
