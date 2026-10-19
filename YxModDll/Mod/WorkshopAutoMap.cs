using Steamworks;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;
using YxModDll.Mod.Features;
using Multiplayer;

namespace YxModDll.Mod
{
    internal static class WorkshopAutoMap
    {
        public enum Preset
        {
            Maps100To300,
            Maps300To500,
            Maps100To500,
            Maps500Plus,
            Bhop,
            Puzzle,
            HideSeek,
            Infection,
            Horror,
            GuessSong,
        }

        private class CatalogEntry
        {
            public ulong Id;
            public ulong FileSize;
            public int Subscriptions;
            public string Title;
        }

        private const int PickCount = 10;
        private const string TempSubscribedPrefsKey = "YxMod_HuanTu_TemporarySubscribedMaps";
        private const string RemoteFolderName = "WorkshopMaps";
        private const float CleanupIntervalSeconds = 15f;

        private static readonly HashSet<ulong> temporarySubscribedIds = new HashSet<ulong>();
        private static readonly System.Random random = new System.Random();
        private static MethodInfo downloadItemMethod;
        private static bool downloadItemMethodResolved;
        private static bool temporaryLoaded;
        private static bool isWorking;
        private static string statusText = string.Empty;
        private static float nextCleanupTime;

        public static bool IsWorking => isWorking;

        public static string StatusText => statusText;

        public static void Update()
        {
            EnsureTemporaryLoaded();
            if (isWorking || temporarySubscribedIds.Count == 0 || Time.unscaledTime < nextCleanupTime)
            {
                return;
            }

            nextCleanupTime = Time.unscaledTime + CleanupIntervalSeconds;
            CleanupTemporarySubscriptions(false);
        }

        public static void StartPreset(Preset preset)
        {
            if (isWorking)
            {
                Tip("自动订图正在处理中，请稍候");
                return;
            }

            if (NetGame.isClient && !NetGame.isLocal && !NetGame.isServer)
            {
                Tip("自动订图只需要房主使用，客机订阅不会改变房主换图列表");
                return;
            }

            if (!SteamAPI.IsSteamRunning())
            {
                Tip("Steam 未运行，无法自动订阅地图");
                return;
            }

            if (FeatureManager.instance == null)
            {
                Tip("功能管理器未就绪，稍后再试");
                return;
            }

            FeatureManager.instance.StartCoroutine(SubscribePresetCoroutine(preset));
        }

        public static void CleanupTemporarySubscriptions(bool manual)
        {
            EnsureTemporaryLoaded();
            if (temporarySubscribedIds.Count == 0)
            {
                if (manual)
                {
                    Tip("没有需要清理的临时订阅");
                }
                return;
            }

            List<ulong> removed = new List<ulong>();
            List<ulong> skipped = new List<ulong>();

            foreach (ulong workshopId in temporarySubscribedIds)
            {
                if (UI_HuanTu.IsLevelReservedForMapChange(workshopId))
                {
                    skipped.Add(workshopId);
                    continue;
                }

                try
                {
                    SteamUGC.UnsubscribeItem(new PublishedFileId_t(workshopId));
                    removed.Add(workshopId);
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("[WorkshopAutoMap] 取消临时订阅失败: " + workshopId + " " + ex.Message);
                }
            }

            for (int i = 0; i < removed.Count; i++)
            {
                temporarySubscribedIds.Remove(removed[i]);
            }
            SaveTemporaryIds();

            if (manual || removed.Count > 0)
            {
                string message = "已清理临时订阅 " + removed.Count + " 个";
                if (skipped.Count > 0)
                {
                    message += "，仍在列表/当前地图中的 " + skipped.Count + " 个暂不清理";
                }
                Tip(message);
            }
        }

        private static IEnumerator SubscribePresetCoroutine(Preset preset)
        {
            isWorking = true;
            statusText = "正在下载地图表...";

            try
            {
                string fileName = GetPresetFileName(preset);
                string catalogText = null;
                string[] urls = BuildDownloadUrls(fileName);

                for (int i = 0; i < urls.Length; i++)
                {
                    yield return DownloadText(urls[i], value => catalogText = value);
                    if (!string.IsNullOrEmpty(catalogText))
                    {
                        break;
                    }
                }

                if (string.IsNullOrEmpty(catalogText))
                {
                    Tip("地图表下载失败，已尝试所有地址");
                    yield break;
                }

                List<CatalogEntry> entries = ParseCatalog(catalogText);
                catalogText = null;
                if (entries.Count == 0)
                {
                    Tip("地图表为空或格式不对");
                    yield break;
                }

                List<CatalogEntry> picked = PickEntries(entries, PickCount);
                entries.Clear();
                if (picked.Count == 0)
                {
                    Tip("没有可加入的随机地图");
                    yield break;
                }

                EnsureTemporaryLoaded();
                int newSubscriptions = 0;
                statusText = "正在订阅随机地图...";

                for (int i = 0; i < picked.Count; i++)
                {
                    CatalogEntry entry = picked[i];
                    PublishedFileId_t fileId = new PublishedFileId_t(entry.Id);
                    bool alreadySubscribed = IsSubscribed(fileId);
                    if (!alreadySubscribed)
                    {
                        SteamUGC.SubscribeItem(fileId);
                        temporarySubscribedIds.Add(entry.Id);
                        newSubscriptions++;
                    }
                    TryDownloadItem(fileId);
                    yield return null;
                }
                SaveTemporaryIds();

                int queued = 0;
                for (int i = 0; i < picked.Count; i++)
                {
                    CatalogEntry entry = picked[i];
                    if (UI_HuanTu.TryAddLevelIdToSelectedList(entry.Id, entry.Title, entry.FileSize))
                    {
                        queued++;
                    }
                }

                int registered = 0;
                UI_HuanTu.RefreshSubscriptions();
                for (int i = 0; i < picked.Count; i++)
                {
                    if (UI_HuanTu.FindSubscribedLevelById(picked[i].Id) != null)
                    {
                        registered++;
                    }
                }

                statusText = string.Empty;
                Tip("自动订图完成：加入换图列表 " + queued + " 个，Steam 已登记 " + registered + " 个，新订阅 " + newSubscriptions + " 个");
                CleanupTemporarySubscriptions(false);
            }
            finally
            {
                isWorking = false;
                if (statusText.StartsWith("正在", StringComparison.Ordinal) || statusText.StartsWith("等待", StringComparison.Ordinal))
                {
                    statusText = string.Empty;
                }
            }
        }

        private static List<CatalogEntry> PickEntries(List<CatalogEntry> entries, int count)
        {
            List<CatalogEntry> candidates = new List<CatalogEntry>();
            for (int i = 0; i < entries.Count; i++)
            {
                CatalogEntry entry = entries[i];
                if (entry == null || entry.Id == 0UL)
                {
                    continue;
                }

                if (UI_HuanTu.IsLevelReservedForMapChange(entry.Id))
                {
                    continue;
                }

                candidates.Add(entry);
            }

            Shuffle(candidates);
            if (candidates.Count <= count)
            {
                return candidates;
            }

            return candidates.GetRange(0, count);
        }

        private static void Shuffle(List<CatalogEntry> entries)
        {
            for (int i = entries.Count - 1; i > 0; i--)
            {
                int j = random.Next(i + 1);
                CatalogEntry temp = entries[i];
                entries[i] = entries[j];
                entries[j] = temp;
            }
        }

        private static List<CatalogEntry> ParseCatalog(string text)
        {
            List<CatalogEntry> entries = new List<CatalogEntry>();
            if (string.IsNullOrEmpty(text))
            {
                return entries;
            }

            string[] lines = text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < lines.Length; i++)
            {
                if (i == 0 && lines[i].StartsWith("id\t", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                string[] parts = lines[i].Split('\t');
                if (parts.Length < 6)
                {
                    continue;
                }

                if (!ulong.TryParse(parts[0], out ulong id) || !ulong.TryParse(parts[1], out ulong fileSize))
                {
                    continue;
                }

                int subscriptions = 0;
                int.TryParse(parts[3], out subscriptions);
                entries.Add(new CatalogEntry
                {
                    Id = id,
                    FileSize = fileSize,
                    Subscriptions = subscriptions,
                    Title = parts[5]
                });
            }

            return entries;
        }

        private static IEnumerator DownloadText(string url, Action<string> onComplete)
        {
            string result = null;
            using (UnityWebRequest request = UnityWebRequest.Get(url))
            {
                request.timeout = 8;
                yield return request.SendWebRequest();
                if (!IsRequestError(request))
                {
                    result = request.downloadHandler.text;
                }
                else
                {
                    Debug.LogWarning("[WorkshopAutoMap] 地图表下载失败: " + request.error + " " + url);
                }
            }

            onComplete?.Invoke(result);
        }

        private static bool IsRequestError(UnityWebRequest request)
        {
#if UNITY_2020_1_OR_NEWER
            return request.result != UnityWebRequest.Result.Success;
#else
            return request.isNetworkError || request.isHttpError;
#endif
        }

        private static bool IsSubscribed(PublishedFileId_t fileId)
        {
            try
            {
                uint state = SteamUGC.GetItemState(fileId);
                return (state & (uint)EItemState.k_EItemStateSubscribed) != 0;
            }
            catch
            {
                return false;
            }
        }

        private static void TryDownloadItem(PublishedFileId_t fileId)
        {
            try
            {
                MethodInfo method = GetDownloadItemMethod();
                if (method != null)
                {
                    method.Invoke(null, new object[] { fileId, true });
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[WorkshopAutoMap] DownloadItem 调用失败: " + fileId + " " + ex.Message);
            }
        }

        private static MethodInfo GetDownloadItemMethod()
        {
            if (downloadItemMethodResolved)
            {
                return downloadItemMethod;
            }

            downloadItemMethodResolved = true;
            downloadItemMethod = typeof(SteamUGC).GetMethod(
                "DownloadItem",
                BindingFlags.Public | BindingFlags.Static,
                null,
                new[] { typeof(PublishedFileId_t), typeof(bool) },
                null);
            return downloadItemMethod;
        }

        private static string GetPresetFileName(Preset preset)
        {
            switch (preset)
            {
                case Preset.Maps100To300:
                    return "maps_100_300.tsv";
                case Preset.Maps300To500:
                    return "maps_300_500.tsv";
                case Preset.Maps100To500:
                    return "maps_100_500.tsv";
                case Preset.Maps500Plus:
                    return "maps_500_plus.tsv";
                case Preset.Bhop:
                    return "maps_bhop.tsv";
                case Preset.Puzzle:
                    return "maps_puzzle.tsv";
                case Preset.HideSeek:
                    return "maps_hide_seek.tsv";
                case Preset.Infection:
                    return "maps_infection.tsv";
                case Preset.Horror:
                    return "maps_horror.tsv";
                case Preset.GuessSong:
                    return "maps_guess_song.tsv";
                default:
                    throw new ArgumentOutOfRangeException(nameof(preset));
            }
        }

        internal static string GetPresetLabel(Preset preset)
        {
            switch (preset)
            {
                case Preset.Maps100To300: return "100-300M";
                case Preset.Maps300To500: return "300-500M";
                case Preset.Maps100To500: return "100-500M";
                case Preset.Maps500Plus: return "500M+";
                case Preset.Bhop: return "连跳";
                case Preset.Puzzle: return "解谜";
                case Preset.HideSeek: return "躲猫猫";
                case Preset.Infection: return "感染";
                case Preset.Horror: return "恐怖";
                case Preset.GuessSong: return "听歌识曲";
                default: throw new ArgumentOutOfRangeException(nameof(preset));
            }
        }

        private static string[] BuildDownloadUrls(string fileName)
        {
            string relativePath = RemoteFolderName + "/" + fileName;
            string githubRawPath = "https://github.com/kang-png/YxModDll-Static/raw/refs/heads/main/" + relativePath;
            return new[]
            {
                "https://raw.githubusercontent.com/kang-png/YxModDll-Static/main/" + relativePath,
                "https://gh.llkk.cc/" + githubRawPath,
                "https://gh-proxy.com/" + githubRawPath,
                "https://edgeone.gh-proxy.com/" + githubRawPath,
                "https://hk.gh-proxy.com/" + githubRawPath,
                "https://cdn.jsdelivr.net/gh/kang-png/YxModDll-Static@main/" + relativePath,
                "https://gitee.com/feiyuuy2019/YxModDll-mirror/raw/master/" + relativePath,
            };
        }

        private static void EnsureTemporaryLoaded()
        {
            if (temporaryLoaded)
            {
                return;
            }

            temporaryLoaded = true;
            temporarySubscribedIds.Clear();
            string raw = SteamScopedPrefs.GetString(TempSubscribedPrefsKey, string.Empty);
            if (string.IsNullOrEmpty(raw))
            {
                return;
            }

            string[] split = raw.Split('|');
            for (int i = 0; i < split.Length; i++)
            {
                if (ulong.TryParse(split[i], out ulong id) && id != 0UL)
                {
                    temporarySubscribedIds.Add(id);
                }
            }
        }

        private static void SaveTemporaryIds()
        {
            EnsureTemporaryLoaded();
            if (temporarySubscribedIds.Count == 0)
            {
                SteamScopedPrefs.DeleteKey(TempSubscribedPrefsKey);
                SteamScopedPrefs.Save();
                return;
            }

            StringBuilder builder = new StringBuilder();
            foreach (ulong id in temporarySubscribedIds)
            {
                if (builder.Length > 0)
                {
                    builder.Append('|');
                }
                builder.Append(id);
            }
            SteamScopedPrefs.SetString(TempSubscribedPrefsKey, builder.ToString());
            SteamScopedPrefs.Save();
        }

        private static void Tip(string message)
        {
            if (string.IsNullOrEmpty(message))
            {
                return;
            }

            if (NetGame.instance != null && NetGame.instance.local != null)
            {
                Chat.TiShi(NetGame.instance.local, message);
            }
            else
            {
                Debug.Log("[WorkshopAutoMap] " + message);
            }
        }
    }
}
