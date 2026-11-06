using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEngine;
using YxModDll.Mod.Pets;

namespace YxModDll.Mod.Emoji
{
    [Serializable, Obfuscation(Exclude = true, ApplyToMembers = true)]
    internal sealed class FunBoxCatalogCache
    {
        public string[] ids, names, thumbs;
        public int[] downloads;
    }

    [Obfuscation(Exclude = true, Feature = "renaming,hidemethods", ApplyToMembers = true)]
    internal static class FunBoxCatalog
    {
        private static string CachePath => Path.Combine(EmojiUpload.DirectoryPath, "funbox-catalog.json");
        internal static List<FunBoxPack> Load()
        {
            var result = new List<FunBoxPack>();
            using (Stream stream = typeof(FunBoxCatalog).Assembly.GetManifestResourceStream("YxModDll.FunBox.catalog.json"))
            using (var reader = new StreamReader(stream, Encoding.UTF8))
            {
                foreach (var value in (List<object>)PetJson.Parse(reader.ReadToEnd()))
                {
                    var item = (Dictionary<string, object>)value;
                    string thumb = (string)item["thumb_id"];
                    result.Add(new FunBoxPack {
                        Id = (string)item["id"], Name = (string)item["title"], ThumbId = thumb,
                        Downloads = Convert.ToInt32(item["download_count"]), Cover = FunBoxService.ObjectUrl("thumb", thumb)
                    });
                }
            }
            if (File.Exists(CachePath))
            {
                try
                {
                    var cache = JsonUtility.FromJson<FunBoxCatalogCache>(File.ReadAllText(CachePath, Encoding.UTF8));
                    if (cache == null || cache.ids == null || cache.names == null || cache.thumbs == null || cache.downloads == null
                        || cache.ids.Length != cache.names.Length || cache.ids.Length != cache.thumbs.Length || cache.ids.Length != cache.downloads.Length)
                        throw new InvalidDataException("目录缓存字段不完整");
                    var saved = new List<FunBoxPack>();
                    for (int i = 0; i < cache.ids.Length; i++) saved.Add(new FunBoxPack {
                        Id = cache.ids[i], Name = cache.names[i], ThumbId = cache.thumbs[i], Downloads = cache.downloads[i],
                        Cover = FunBoxService.ObjectUrl("thumb", cache.thumbs[i])
                    });
                    result = Merge(result, saved);
                }
                catch (Exception e) { Debug.LogWarning("[YxMod FunBox] 目录缓存读取失败：" + e.Message); }
            }
            return result;
        }

        internal static List<FunBoxPack> Merge(List<FunBoxPack> known, List<FunBoxPack> additions)
        {
            var result = new List<FunBoxPack>(known);
            var positions = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i < result.Count; i++) positions[result[i].Id] = i;
            foreach (FunBoxPack pack in additions)
            {
                int position;
                if (string.IsNullOrEmpty(pack.Id)) continue;
                if (positions.TryGetValue(pack.Id, out position)) result[position] = pack;
                else { positions[pack.Id] = result.Count; result.Add(pack); }
            }
            return result;
        }

        internal static void Save(List<FunBoxPack> packs)
        {
            string temporary = CachePath + ".tmp";
            try
            {
                var cache = new FunBoxCatalogCache {
                    ids = new string[packs.Count], names = new string[packs.Count], thumbs = new string[packs.Count], downloads = new int[packs.Count]
                };
                for (int i = 0; i < packs.Count; i++)
                { cache.ids[i] = packs[i].Id; cache.names[i] = packs[i].Name; cache.thumbs[i] = packs[i].ThumbId; cache.downloads[i] = packs[i].Downloads; }
                Directory.CreateDirectory(EmojiUpload.DirectoryPath);
                File.WriteAllText(temporary, JsonUtility.ToJson(cache), new UTF8Encoding(false));
                if (File.Exists(CachePath)) File.Replace(temporary, CachePath, null); else File.Move(temporary, CachePath);
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }
    }
}
