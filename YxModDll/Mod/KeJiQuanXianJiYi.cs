using System;
using System.Collections.Generic;
using HumanAPI;
using Multiplayer;
using Steamworks;
using UnityEngine;
using YxModDll.Patches;

namespace YxModDll.Mod
{
    /// <summary>
    /// 记忆“客机权限”的 SteamID 列表。
    /// 作用类似黑名单：房主给某个客机开过权限后，下次该 SteamID 再进房会自动恢复客机权限。
    /// </summary>
    public static class KeJiQuanXianJiYi
    {
        private const string GuestPermissionPrefsKey = "kejiquanxianSteamIdList";
        private static readonly HashSet<string> rememberedSteamIds = new HashSet<string>();

        public static IEnumerable<string> SteamIDs => rememberedSteamIds;
        public static int Count => rememberedSteamIds.Count;

        public static void Initialize()
        {
            rememberedSteamIds.Clear();
            LoadFromPrefs();
            Debug.Log($"[客机权限记忆] 已初始化，共 {rememberedSteamIds.Count} 个条目");
        }

        private static void LoadFromPrefs()
        {
            try
            {
                string data = PlayerPrefs.GetString(GuestPermissionPrefsKey, string.Empty);
                if (string.IsNullOrEmpty(data))
                {
                    return;
                }

                string[] ids = data.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
                foreach (string raw in ids)
                {
                    string steamId = raw.Trim();
                    if (!string.IsNullOrEmpty(steamId))
                    {
                        rememberedSteamIds.Add(steamId);
                    }
                }
            }
            catch (Exception e)
            {
                Debug.LogError($"[客机权限记忆] 读取持久化列表失败: {e.Message}");
            }
        }

        private static void SaveToPrefs()
        {
            try
            {
                string data = string.Join(",", rememberedSteamIds);
                PlayerPrefs.SetString(GuestPermissionPrefsKey, data);
                PlayerPrefs.Save();
            }
            catch (Exception e)
            {
                Debug.LogError($"[客机权限记忆] 保存持久化列表失败: {e.Message}");
            }
        }

        public static bool Contains(string steamId)
        {
            steamId = NormalizeSteamId(steamId);
            return !string.IsNullOrEmpty(steamId) && rememberedSteamIds.Contains(steamId);
        }

        public static bool AddPlayer(string steamId)
        {
            steamId = NormalizeSteamId(steamId);
            if (!IsValidSteamId(steamId)) return false;
            if (!rememberedSteamIds.Add(steamId)) return false;

            SaveToPrefs();
            Debug.Log($"[客机权限记忆] 已添加: {steamId}");
            return true;
        }

        public static bool RemovePlayer(string steamId)
        {
            steamId = NormalizeSteamId(steamId);
            if (string.IsNullOrEmpty(steamId)) return false;
            if (!rememberedSteamIds.Remove(steamId)) return false;

            SaveToPrefs();
            Debug.Log($"[客机权限记忆] 已移除: {steamId}");
            return true;
        }

        public static bool ClearAll()
        {
            if (rememberedSteamIds.Count == 0) return false;

            rememberedSteamIds.Clear();
            SaveToPrefs();
            Debug.Log("[客机权限记忆] 已清空全部条目");
            return true;
        }

        public static bool IsValidSteamId(string steamId)
        {
            steamId = NormalizeSteamId(steamId);
            return !string.IsNullOrEmpty(steamId) && ulong.TryParse(steamId, out _);
        }

        public static string GetSteamIDHelpText()
        {
            return "提示：SteamID 是数字字符串（例如 76561198000000000）。加入列表后，该玩家下次进房会自动恢复客机权限。";
        }

        public static void OpenSteamProfile(string steamId)
        {
            steamId = NormalizeSteamId(steamId);
            if (string.IsNullOrEmpty(steamId)) return;

            if (ulong.TryParse(steamId, out var sid))
            {
                SteamFriends.ActivateGameOverlayToUser("steamid", new CSteamID(sid));
            }
        }

        public static bool SetOnlinePlayerPermission(string steamId, bool enabled)
        {
            steamId = NormalizeSteamId(steamId);
            if (!NetGame.isServer || string.IsNullOrEmpty(steamId)) return false;

            bool changed = false;
            for (int i = 0; i < Human.all.Count; i++)
            {
                Human human = Human.all[i];
                if (human == null || human.player == null) continue;
                if (human.player.skinUserId != steamId) continue;

                human.GetExt().kejiquanxian = enabled;
                changed = true;

                if (human.player.host != null)
                {
                    Chat.SendYxModMsgServer(human.player.host, Chat.YxModMsgStr("kejiquanxian"), enabled ? "1" : "0");
                }
            }

            return changed;
        }

        private static string NormalizeSteamId(string steamId)
        {
            return string.IsNullOrWhiteSpace(steamId) ? string.Empty : steamId.Trim();
        }

        public static void SetPlayerEnabled(string steamId, bool enabled)
        {
            if (enabled)
            {
                AddPlayer(steamId);
            }
            else
            {
                RemovePlayer(steamId);
            }
        }

        public static bool ApplyRememberedPermission(Human human)
        {
            if (human == null || human.player == null) return false;

            string steamId = NormalizeSteamId(human.player.skinUserId);
            if (!Contains(steamId)) return false;

            human.GetExt().kejiquanxian = true;
            return true;
        }
    }
}
