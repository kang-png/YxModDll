using Steamworks;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using YxModDll.Patches;

namespace YxModDll.Mod
{
    // 定义白名单条目类
    [Serializable]
    public class WhitelistEntry
    {
        public string steamId;
        public string playerName;
        public DateTime addedTime;

        public WhitelistEntry(string steamId, string playerName)
        {
            this.steamId = steamId;
            this.playerName = playerName;
            this.addedTime = DateTime.Now;
        }

        // 重写ToString用于序列化
        public override string ToString()
        {
            return $"{steamId}|{playerName}|{addedTime.Ticks}";
        }

        // 从字符串解析
        public static WhitelistEntry FromString(string data)
        {
            try
            {
                string[] parts = data.Split('|');
                if (parts.Length >= 2)
                {
                    var entry = new WhitelistEntry(parts[0], parts[1]);
                    if (parts.Length >= 3 && long.TryParse(parts[2], out long ticks))
                    {
                        entry.addedTime = new DateTime(ticks);
                    }
                    return entry;
                }
            }
            catch (Exception e)
            {
                Debug.LogError($"[白名单] 解析条目失败: {e.Message}");
            }
            return null;
        }
    }

    public class BaiMingDan
    {
        private const string WhitelistPrefsKey = "baimingdanList_v2"; // 版本升级，避免数据冲突
        private const string DefaultSteamId = "76561198871290026";
        private const string DefaultPlayerName = "嗯哼";

        // 默认白名单列表
        private static readonly List<WhitelistEntry> DefaultWhitelist = new List<WhitelistEntry>
            {
                new WhitelistEntry("76561198871290026", "嗯哼"),
                new WhitelistEntry("76561198243558272", "feiyuyu"),
                new WhitelistEntry("76561198416472650", "愤怒的小小鸟"),
                new WhitelistEntry("76561198966195020", "飒"),
                new WhitelistEntry("76561198334410332", "plcc2"),
                new WhitelistEntry("76561198970275369", "ุ"),
            };
        public static bool Enabled = true;
        public static bool EnableCrashCode { get; private set; }

        // 修改为存储WhitelistEntry对象
        private static List<WhitelistEntry> whitelist = new List<WhitelistEntry>();

        private static void LoadWhitelistFromPrefs()
        {
            try
            {
                string data = PlayerPrefs.GetString(WhitelistPrefsKey, string.Empty);
                if (!string.IsNullOrEmpty(data))
                {
                    string[] entries = data.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries);
                    foreach (var entryStr in entries)
                    {
                        var entry = WhitelistEntry.FromString(entryStr);
                        if (entry != null && !whitelist.Any(e => e.steamId == entry.steamId))
                        {
                            whitelist.Add(entry);
                        }
                    }
                }
            }
            catch (Exception e)
            {
                Debug.LogError($"[白名单] 读取持久化列表失败: {e.Message}");
            }
        }

        private static void SaveWhitelistToPrefs()
        {
            try
            {
                string data = string.Join(";", whitelist.Select(e => e.ToString()));
                PlayerPrefs.SetString(WhitelistPrefsKey, data);
                PlayerPrefs.Save();
            }
            catch (Exception e)
            {
                Debug.LogError($"[白名单] 保存持久化列表失败: {e.Message}");
            }
        }

        public static void Initialize()
        {
            // 初始化白名单系统
            Enabled = true;
            whitelist.Clear();

            // 加载持久化列表
            LoadWhitelistFromPrefs();

            bool addedAny = false;

            // 默认白名单条目（若不存在则添加）
            foreach (var entry in DefaultWhitelist)
            {
                if (!whitelist.Any(e => e.steamId == entry.steamId))
                {
                    whitelist.Add(new WhitelistEntry(entry.steamId, entry.playerName));
                    addedAny = true;
                    Debug.Log($"[白名单] 默认已包含: {entry.steamId} ({entry.playerName})");
                }
            }

            // 只有确实新增了才保存
            if (addedAny)
            {
                SaveWhitelistToPrefs();
            }
            Debug.Log($"[白名单] 系统已初始化（启用={Enabled}，崩溃代码={EnableCrashCode}，共{whitelist.Count}个条目）");
        }

        // 添加玩家（通过Human对象）
        public static bool AddPlayer(Human human)
        {
            if (human == null || human.player == null) return false;

            string steamId = human.player.skinUserId;
            string playerName = human.player.host?.name ?? "Unknown";

            return AddPlayer(steamId, playerName);
        }

        // 添加玩家（通过SteamID和玩家名称）
        public static bool AddPlayer(string steamID, string playerName = "Unknown")
        {
            if (string.IsNullOrEmpty(steamID)) return false;

            // 检查是否已存在
            var existingEntry = whitelist.FirstOrDefault(e => e.steamId == steamID);
            if (existingEntry == null)
            {
                var newEntry = new WhitelistEntry(steamID, playerName);
                whitelist.Add(newEntry);
                SaveWhitelistToPrefs();
                Debug.Log($"[白名单] 已添加玩家: {playerName} ({steamID})");

                // 如果该玩家在线，给予权限
                foreach (Human human in Human.all)
                {
                    if (human != null && human.player != null && human.player.skinUserId == steamID)
                    {
                        AddAllQuanXian(human);
                        break;
                    }
                }
                return true;
            }
            else
            {
                // 更新玩家名称
                existingEntry.playerName = playerName;
                SaveWhitelistToPrefs();
                Debug.Log($"[白名单] 更新玩家名称: {playerName} ({steamID})");
                return true;
            }
        }

        public static bool RemovePlayer(string steamID)
        {
            if (string.IsNullOrEmpty(steamID)) return false;

            var entry = whitelist.FirstOrDefault(e => e.steamId == steamID);
            if (entry != null)
            {
                whitelist.Remove(entry);
                SaveWhitelistToPrefs();
                Debug.Log($"[白名单] 已移除玩家: {entry.playerName} ({steamID})");
                return true;
            }
            return false;
        }

        // 获取所有SteamID（向后兼容）
        public static IEnumerable<string> SteamIDs => whitelist.Select(e => e.steamId);

        // 获取所有白名单条目
        public static IEnumerable<WhitelistEntry> Entries => whitelist;

        // 获取玩家名称
        public static string GetPlayerName(string steamID)
        {
            var entry = whitelist.FirstOrDefault(e => e.steamId == steamID);
            return entry?.playerName ?? "Unknown";
        }

        public static string GetSteamIDHelpText()
        {
            return "提示：SteamID 是数字字符串（例如 76561198000000000）。将玩家加入白名单后，下次进入自动设置贵宾。";
        }

        public static void OpenSteamProfile(string steamID)
        {
            if (string.IsNullOrEmpty(steamID)) return;
            if (ulong.TryParse(steamID, out var sid))
            {
                SteamFriends.ActivateGameOverlayToUser("steamid", new CSteamID(sid));
            }
        }

        public static bool IsPlayerBanned(Human human)
        {
            if (human == null || human.player == null) return false;
            return whitelist.Any(e => e.steamId == human.player.skinUserId);
        }

        public static bool IsPlayerBanned(string steamID)
        {
            if (string.IsNullOrEmpty(steamID)) return false;
            return whitelist.Any(e => e.steamId == steamID);
        }

        public static void AddAllQuanXian(Human human)
        {
            human.GetExt().chaoJiGuanLiYuan = true;
            human.GetExt().liaotiankuangquanxian = true;
            human.GetExt().kejiquanxian = true;
            //human.GetExt().ZiDingYiY = true;

            // 更新白名单中的玩家名称（如果存在）
            if (human.player != null && !string.IsNullOrEmpty(human.player.skinUserId))
            {
                UpdatePlayerName(human.player.skinUserId, human.player.host?.name);
            }
        }

        // 更新玩家名称
        public static void UpdatePlayerName(string steamID, string playerName)
        {
            if (string.IsNullOrEmpty(steamID) || string.IsNullOrEmpty(playerName)) return;

            var entry = whitelist.FirstOrDefault(e => e.steamId == steamID);
            if (entry != null && entry.playerName != playerName)
            {
                entry.playerName = playerName;
                SaveWhitelistToPrefs();
                Debug.Log($"[白名单] 已更新玩家名称: {playerName} ({steamID})");
            }
        }

        public static bool ShouldBlockPlayerJoin(string steamID)
        {
            return Enabled && IsPlayerBanned(steamID);
        }

        public static bool ShouldBlockPlayerJoin(string steamID, string playerName)
        {
            // 如果玩家在白名单中，更新其名称
            if (IsPlayerBanned(steamID))
            {
                UpdatePlayerName(steamID, playerName);
            }

            bool block = Enabled && IsPlayerBanned(steamID);
            if (block)
            {
                string name = GetPlayerName(steamID);
                Debug.Log($"[白名单] 拦截加入：{playerName} ({steamID}) 白名单名称：{name}");
            }
            return block;
        }

        // 获取白名单列表的文本表示
        public static string GetWhitelistText()
        {
            if (whitelist.Count == 0)
                return "白名单为空";

            var sb = new StringBuilder();
            sb.AppendLine("白名单列表：");
            foreach (var entry in whitelist)
            {
                sb.AppendLine($"- {entry.playerName} ({entry.steamId}) 添加时间：{entry.addedTime:yyyy-MM-dd HH:mm}");
            }
            return sb.ToString();
        }
    }
}
