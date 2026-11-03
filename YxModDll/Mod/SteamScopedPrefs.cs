using System;
using Multiplayer;
using Steamworks;
using UnityEngine;

namespace YxModDll.Mod
{
    internal static class SteamScopedPrefs
    {
        private const string Prefix = "YxMod.Account";
        private const string Separator = "::";

        private static bool TryGetCurrentSteamId(out string steamId)
        {
            steamId = string.Empty;
            try
            {
                CSteamID sid = SteamUser.GetSteamID();
                if (sid.m_SteamID != 0UL)
                {
                    steamId = sid.m_SteamID.ToString();
                    return true;
                }
            }
            catch
            {
            }

            try
            {
                if (NetGame.instance != null && NetGame.instance.local != null && NetGame.instance.local.players != null && NetGame.instance.local.players.Count > 0)
                {
                    NetPlayer localPlayer = NetGame.instance.local.players[0];
                    if (localPlayer != null && !string.IsNullOrEmpty(localPlayer.skinUserId))
                    {
                        steamId = localPlayer.skinUserId;
                        return true;
                    }
                }
            }
            catch
            {
            }

            return false;
        }

        private static string BuildScopedKey(string key, string steamId)
        {
            return Prefix + Separator + steamId + Separator + key;
        }

        internal static string GetStringForAccount(string key, string steamId, string defaultValue = "")
        {
            return PlayerPrefs.GetString(BuildScopedKey(key, steamId), defaultValue);
        }

        internal static void SetStringForAccount(string key, string steamId, string value)
        {
            PlayerPrefs.SetString(BuildScopedKey(key, steamId), value);
        }

        private static string GetScopedKeyOrNull(string key)
        {
            string steamId;
            if (!TryGetCurrentSteamId(out steamId) || string.IsNullOrEmpty(steamId))
            {
                return null;
            }
            return BuildScopedKey(key, steamId);
        }

        public static bool HasScopedKey(string key)
        {
            string scopedKey = GetScopedKeyOrNull(key);
            return !string.IsNullOrEmpty(scopedKey) && PlayerPrefs.HasKey(scopedKey);
        }

        public static string GetString(string key, string defaultValue = "")
        {
            string scopedKey = GetScopedKeyOrNull(key);
            if (!string.IsNullOrEmpty(scopedKey))
            {
                if (PlayerPrefs.HasKey(scopedKey))
                {
                    return PlayerPrefs.GetString(scopedKey, defaultValue);
                }

                if (PlayerPrefs.HasKey(key))
                {
                    string migrated = PlayerPrefs.GetString(key, defaultValue);
                    PlayerPrefs.SetString(scopedKey, migrated);
                    PlayerPrefs.DeleteKey(key);
                    PlayerPrefs.Save();
                    Debug.Log("[SteamScopedPrefs] 已迁移旧字符串设置: " + key + " -> " + scopedKey);
                    return migrated;
                }
            }

            return PlayerPrefs.GetString(key, defaultValue);
        }

        public static int GetInt(string key, int defaultValue = 0)
        {
            string scopedKey = GetScopedKeyOrNull(key);
            if (!string.IsNullOrEmpty(scopedKey))
            {
                if (PlayerPrefs.HasKey(scopedKey))
                {
                    return PlayerPrefs.GetInt(scopedKey, defaultValue);
                }

                if (PlayerPrefs.HasKey(key))
                {
                    int migrated = PlayerPrefs.GetInt(key, defaultValue);
                    PlayerPrefs.SetInt(scopedKey, migrated);
                    PlayerPrefs.DeleteKey(key);
                    PlayerPrefs.Save();
                    Debug.Log("[SteamScopedPrefs] 已迁移旧整数设置: " + key + " -> " + scopedKey);
                    return migrated;
                }
            }

            return PlayerPrefs.GetInt(key, defaultValue);
        }

        public static float GetFloat(string key, float defaultValue = 0f)
        {
            string scopedKey = GetScopedKeyOrNull(key);
            if (!string.IsNullOrEmpty(scopedKey))
            {
                if (PlayerPrefs.HasKey(scopedKey))
                {
                    return PlayerPrefs.GetFloat(scopedKey, defaultValue);
                }

                if (PlayerPrefs.HasKey(key))
                {
                    float migrated = PlayerPrefs.GetFloat(key, defaultValue);
                    PlayerPrefs.SetFloat(scopedKey, migrated);
                    PlayerPrefs.DeleteKey(key);
                    PlayerPrefs.Save();
                    Debug.Log("[SteamScopedPrefs] 已迁移旧浮点设置: " + key + " -> " + scopedKey);
                    return migrated;
                }
            }

            return PlayerPrefs.GetFloat(key, defaultValue);
        }

        public static void SetString(string key, string value)
        {
            string scopedKey = GetScopedKeyOrNull(key);
            if (!string.IsNullOrEmpty(scopedKey))
            {
                PlayerPrefs.SetString(scopedKey, value ?? string.Empty);
                return;
            }

            PlayerPrefs.SetString(key, value ?? string.Empty);
        }

        public static void SetInt(string key, int value)
        {
            string scopedKey = GetScopedKeyOrNull(key);
            if (!string.IsNullOrEmpty(scopedKey))
            {
                PlayerPrefs.SetInt(scopedKey, value);
                return;
            }

            PlayerPrefs.SetInt(key, value);
        }

        public static void SetFloat(string key, float value)
        {
            string scopedKey = GetScopedKeyOrNull(key);
            if (!string.IsNullOrEmpty(scopedKey))
            {
                PlayerPrefs.SetFloat(scopedKey, value);
                return;
            }

            PlayerPrefs.SetFloat(key, value);
        }

        public static void DeleteKey(string key, bool deleteLegacyKey = true)
        {
            string scopedKey = GetScopedKeyOrNull(key);
            if (!string.IsNullOrEmpty(scopedKey))
            {
                PlayerPrefs.DeleteKey(scopedKey);
            }

            if (deleteLegacyKey)
            {
                PlayerPrefs.DeleteKey(key);
            }
        }

        public static void Save()
        {
            PlayerPrefs.Save();
        }
    }
}
