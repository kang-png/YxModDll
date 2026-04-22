using Multiplayer;
using Steamworks;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Net;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

namespace YxModDll.Mod
{
    internal static class IPUtils
    {
        private const int RequestTimeoutSeconds = 5;
        private const string UnknownLocation = "未知";
        private const string LocalLocationCacheKey = "__local__";

        private static readonly Dictionary<string, string> LocationCache = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public static IEnumerator GetPlayerListStringAsync(Action<string> onComplete)
        {
            List<PlayerDisplayInfo> players = CollectOnlinePlayers();
            if (players.Count == 0)
            {
                onComplete?.Invoke("当前没有在线玩家");
                yield break;
            }

            HashSet<string> resolvedKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < players.Count; i++)
            {
                PlayerDisplayInfo player = players[i];
                if (string.IsNullOrEmpty(player.LocationCacheKey) || !resolvedKeys.Add(player.LocationCacheKey) || LocationCache.ContainsKey(player.LocationCacheKey))
                {
                    continue;
                }

                string location = null;
                if (string.Equals(player.LocationCacheKey, LocalLocationCacheKey, StringComparison.OrdinalIgnoreCase))
                {
                    yield return QueryLocalLocationWithFallbackAsync(result => location = result);
                }
                else
                {
                    yield return QueryRemoteLocationWithFallbackAsync(player.IPAddress, result => location = result);
                }

                LocationCache[player.LocationCacheKey] = NormalizeResolvedLocation(location);
            }

            List<string> entries = new List<string>(players.Count);
            for (int i = 0; i < players.Count; i++)
            {
                PlayerDisplayInfo player = players[i];
                string location = UnknownLocation;
                if (!string.IsNullOrEmpty(player.LocationCacheKey))
                {
                    string cachedLocation;
                    if (LocationCache.TryGetValue(player.LocationCacheKey, out cachedLocation) && !string.IsNullOrEmpty(cachedLocation))
                    {
                        location = cachedLocation;
                    }
                }

                entries.Add($"{player.DisplayName}[{location}]");
            }

            onComplete?.Invoke("当前玩家：" + string.Join("、", entries.ToArray()));
        }

        public static string TryGetPlayerIPAddress(string skinUserId)
        {
            ulong steamIdValue;
            if (string.IsNullOrEmpty(skinUserId) || !ulong.TryParse(skinUserId, out steamIdValue))
            {
                return null;
            }

            return TryGetPlayerIPAddress(new CSteamID(steamIdValue));
        }

        public static string TryGetPlayerIPAddress(CSteamID steamID)
        {
            P2PSessionState_t sessionState;
            if (!SteamNetworking.GetP2PSessionState(steamID, out sessionState))
            {
                return null;
            }

            uint ip = sessionState.m_nRemoteIP;
            if (ip == 0)
            {
                return null;
            }

            return ConvertUIntToIP(ip);
        }

        public static string ConvertUIntToIP(uint ip)
        {
            byte[] bytes = BitConverter.GetBytes(ip);
            if (BitConverter.IsLittleEndian)
            {
                Array.Reverse(bytes);
            }

            return new IPAddress(bytes).ToString();
        }

        private static List<PlayerDisplayInfo> CollectOnlinePlayers()
        {
            List<PlayerDisplayInfo> players = new List<PlayerDisplayInfo>();
            if (NetGame.instance == null)
            {
                return players;
            }

            HashSet<NetPlayer> seenPlayers = new HashSet<NetPlayer>();
            AddHostPlayers(NetGame.instance.server, players, seenPlayers);

            List<NetHost> readyClients = NetGame.instance.readyclients;
            if (readyClients == null)
            {
                return players;
            }

            for (int i = 0; i < readyClients.Count; i++)
            {
                AddHostPlayers(readyClients[i], players, seenPlayers);
            }

            return players;
        }

        private static void AddHostPlayers(NetHost host, List<PlayerDisplayInfo> players, HashSet<NetPlayer> seenPlayers)
        {
            if (host == null || host.players == null)
            {
                return;
            }

            int visiblePlayerCount = 0;
            for (int i = 0; i < host.players.Count; i++)
            {
                NetPlayer candidate = host.players[i];
                if (candidate != null && candidate.human != null)
                {
                    visiblePlayerCount++;
                }
            }

            if (visiblePlayerCount == 0)
            {
                return;
            }

            for (int i = 0; i < host.players.Count; i++)
            {
                NetPlayer player = host.players[i];
                if (player == null || player.human == null || !seenPlayers.Add(player))
                {
                    continue;
                }

                string baseName = GetPlayerBaseName(host, player);
                string suffix = visiblePlayerCount > 1 && player.localCoopIndex > 0 ? $"分身{player.localCoopIndex}" : string.Empty;
                string ipAddress = null;
                string locationCacheKey = null;

                NetHost playerHost = player.host ?? host;
                if (IsLocalHost(playerHost))
                {
                    locationCacheKey = LocalLocationCacheKey;
                }
                else
                {
                    ipAddress = TryGetPlayerIPAddress(player.skinUserId);
                    if (!string.IsNullOrEmpty(ipAddress))
                    {
                        locationCacheKey = ipAddress;
                    }
                }

                players.Add(new PlayerDisplayInfo
                {
                    DisplayName = baseName + suffix,
                    IPAddress = ipAddress,
                    LocationCacheKey = locationCacheKey
                });
            }
        }

        private static string GetPlayerBaseName(NetHost host, NetPlayer player)
        {
            if (player != null && player.host != null && !string.IsNullOrEmpty(player.host.name))
            {
                return player.host.name;
            }

            if (host != null && !string.IsNullOrEmpty(host.name))
            {
                return host.name;
            }

            return "玩家";
        }

        private static bool IsLocalHost(NetHost host)
        {
            return host != null
                && NetGame.instance != null
                && NetGame.instance.local != null
                && ReferenceEquals(host, NetGame.instance.local);
        }

        private static IEnumerator QueryRemoteLocationWithFallbackAsync(string ip, Action<string> onResult)
        {
            if (string.IsNullOrWhiteSpace(ip))
            {
                onResult?.Invoke(null);
                yield break;
            }

            string location = null;

            yield return QueryIpApiAsync(ip, result => location = result);
            if (!string.IsNullOrEmpty(location))
            {
                onResult?.Invoke(location);
                yield break;
            }

            yield return QueryIpSbAsync(ip, result => location = result);
            if (!string.IsNullOrEmpty(location))
            {
                onResult?.Invoke(location);
                yield break;
            }

            yield return QueryRealIpAsync(ip, result => location = result);
            if (!string.IsNullOrEmpty(location))
            {
                onResult?.Invoke(location);
                yield break;
            }

            onResult?.Invoke(null);
        }

        private static IEnumerator QueryLocalLocationWithFallbackAsync(Action<string> onResult)
        {
            string location = null;

            yield return QueryQQNewsAsync(result => location = result);
            if (!string.IsNullOrEmpty(location))
            {
                onResult?.Invoke(location);
                yield break;
            }

            yield return QueryMyIpAsync(result => location = result);
            if (!string.IsNullOrEmpty(location))
            {
                onResult?.Invoke(location);
                yield break;
            }

            yield return QueryIpApiAsync(null, result => location = result);
            if (!string.IsNullOrEmpty(location))
            {
                onResult?.Invoke(location);
                yield break;
            }

            yield return QueryRealIpAsync(string.Empty, result => location = result);
            onResult?.Invoke(location);
        }

        private static IEnumerator QueryQQNewsAsync(Action<string> onResult)
        {
            string responseText = null;
            yield return SendRequestAsync("https://r.inews.qq.com/api/ip2city", text => responseText = text);
            if (string.IsNullOrEmpty(responseText))
            {
                onResult?.Invoke(null);
                yield break;
            }

            QQNewsResponse response = TryDeserialize<QQNewsResponse>(responseText);
            if (response == null || response.ret != 0)
            {
                onResult?.Invoke(null);
                yield break;
            }

            onResult?.Invoke(FormatLocation(response.province, response.city, response.country));
        }

        private static IEnumerator QueryMyIpAsync(Action<string> onResult)
        {
            string responseText = null;
            yield return SendRequestAsync("https://myip.ipip.net/json", text => responseText = text);
            if (string.IsNullOrEmpty(responseText))
            {
                onResult?.Invoke(null);
                yield break;
            }

            MyIpResponse response = TryDeserialize<MyIpResponse>(responseText);
            if (response == null || response.data == null || response.data.location == null)
            {
                onResult?.Invoke(null);
                yield break;
            }

            string province = response.data.location.Length > 1 ? response.data.location[1] : null;
            string city = response.data.location.Length > 2 ? response.data.location[2] : null;
            onResult?.Invoke(FormatLocation(province, city, null));
        }

        private static IEnumerator QueryIpApiAsync(string ip, Action<string> onResult)
        {
            string url = string.IsNullOrWhiteSpace(ip)
                ? "http://ip-api.com/json/?lang=zh-CN"
                : $"http://ip-api.com/json/{Uri.EscapeDataString(ip)}?lang=zh-CN";
            string responseText = null;

            yield return SendRequestAsync(url, text => responseText = text);
            if (string.IsNullOrEmpty(responseText))
            {
                onResult?.Invoke(null);
                yield break;
            }

            IpApiResponse response = TryDeserialize<IpApiResponse>(responseText);
            if (response == null || !string.Equals(response.status, "success", StringComparison.OrdinalIgnoreCase))
            {
                onResult?.Invoke(null);
                yield break;
            }

            onResult?.Invoke(FormatLocation(response.regionName, response.city, response.country));
        }

        private static IEnumerator QueryIpSbAsync(string ip, Action<string> onResult)
        {
            string responseText = null;
            yield return SendRequestAsync($"https://api.ip.sb/geoip/{Uri.EscapeDataString(ip)}", text => responseText = text);
            if (string.IsNullOrEmpty(responseText))
            {
                onResult?.Invoke(null);
                yield break;
            }

            IpSbResponse response = TryDeserialize<IpSbResponse>(responseText);
            if (response == null)
            {
                onResult?.Invoke(null);
                yield break;
            }

            onResult?.Invoke(FormatLocation(response.region, response.city, response.country));
        }

        private static IEnumerator QueryRealIpAsync(string ip, Action<string> onResult)
        {
            string responseText = null;
            string url = string.IsNullOrWhiteSpace(ip)
                ? "https://realip.cc/?ip="
                : $"https://realip.cc/?ip={Uri.EscapeDataString(ip)}";
            yield return SendRequestAsync(url, text => responseText = text);
            if (string.IsNullOrEmpty(responseText))
            {
                onResult?.Invoke(null);
                yield break;
            }

            RealIpResponse response = TryDeserialize<RealIpResponse>(responseText);
            if (response == null)
            {
                onResult?.Invoke(null);
                yield break;
            }

            onResult?.Invoke(FormatLocation(response.province, response.city, response.country));
        }

        private static IEnumerator SendRequestAsync(string url, Action<string> onResult)
        {
            using (UnityWebRequest request = UnityWebRequest.Get(url))
            {
                request.timeout = RequestTimeoutSeconds;
                request.SetRequestHeader("User-Agent", "YxModDll/1.0");

                yield return request.SendWebRequest();
                if (request.isNetworkError || request.isHttpError || request.downloadHandler == null)
                {
                    yield break;
                }

                byte[] data = request.downloadHandler.data;
                string responseText = DecodeUtf8Response(data);
                if (string.IsNullOrWhiteSpace(responseText))
                {
                    yield break;
                }

                onResult?.Invoke(responseText.Trim());
            }
        }

        private static string DecodeUtf8Response(byte[] data)
        {
            if (data == null || data.Length == 0)
            {
                return null;
            }

            string text = Encoding.UTF8.GetString(data);
            if (string.IsNullOrWhiteSpace(text))
            {
                return null;
            }

            if (text.Length > 0 && text[0] == '\uFEFF')
            {
                text = text.Substring(1);
            }

            return text.Replace("\0", string.Empty);
        }

        private static T TryDeserialize<T>(string json) where T : class
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                return null;
            }

            try
            {
                return JsonUtility.FromJson<T>(json.Trim());
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[YxMod][IP] 解析 {typeof(T).Name} 失败: {ex.Message}");
                return null;
            }
        }

        private static string NormalizeResolvedLocation(string location)
        {
            return string.IsNullOrWhiteSpace(location) ? UnknownLocation : location;
        }

        private static string FormatLocation(string province, string city, string country)
        {
            string normalizedProvince = NormalizeProvince(province);
            string normalizedCity = NormalizeCity(city);
            string normalizedCountry = NormalizeCountry(country);

            if (!string.IsNullOrEmpty(normalizedProvince) && !string.IsNullOrEmpty(normalizedCity))
            {
                if (string.Equals(normalizedProvince, normalizedCity, StringComparison.OrdinalIgnoreCase) || IsMunicipality(normalizedProvince))
                {
                    return normalizedProvince;
                }

                return JoinLocationParts(normalizedProvince, normalizedCity);
            }

            if (!string.IsNullOrEmpty(normalizedProvince))
            {
                return normalizedProvince;
            }

            if (!string.IsNullOrEmpty(normalizedCity))
            {
                return normalizedCity;
            }

            return normalizedCountry;
        }

        private static string NormalizeProvince(string value)
        {
            value = CleanAreaName(value);
            if (string.IsNullOrEmpty(value))
            {
                return null;
            }

            value = value
                .Replace("维吾尔自治区", "")
                .Replace("壮族自治区", "")
                .Replace("回族自治区", "")
                .Replace("自治区", "")
                .Replace("特别行政区", "")
                .Replace("省", "");

            if (value.EndsWith("市", StringComparison.Ordinal) && value.Length > 1)
            {
                value = value.Substring(0, value.Length - 1);
            }

            return value.Trim();
        }

        private static string NormalizeCity(string value)
        {
            value = CleanAreaName(value);
            if (string.IsNullOrEmpty(value))
            {
                return null;
            }

            if (value.EndsWith("市", StringComparison.Ordinal) && value.Length > 1)
            {
                value = value.Substring(0, value.Length - 1);
            }

            return value.Trim();
        }

        private static string NormalizeCountry(string value)
        {
            value = CleanAreaName(value);
            if (string.IsNullOrEmpty(value))
            {
                return null;
            }

            if (string.Equals(value, "China", StringComparison.OrdinalIgnoreCase))
            {
                return "中国";
            }

            if (string.Equals(value, "Hong Kong", StringComparison.OrdinalIgnoreCase))
            {
                return "香港";
            }

            if (string.Equals(value, "Macau", StringComparison.OrdinalIgnoreCase))
            {
                return "澳门";
            }

            return value.Replace("特别行政区", "").Trim();
        }

        private static string CleanAreaName(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return null;
            }

            value = value.Trim();
            if (value == "0" || string.Equals(value, "null", StringComparison.OrdinalIgnoreCase) || string.Equals(value, "N/A", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            return value;
        }

        private static bool IsMunicipality(string province)
        {
            switch (province)
            {
                case "北京":
                case "天津":
                case "上海":
                case "重庆":
                case "香港":
                case "澳门":
                    return true;
                default:
                    return false;
            }
        }

        private static string JoinLocationParts(string first, string second)
        {
            if (string.IsNullOrEmpty(first))
            {
                return second;
            }

            if (string.IsNullOrEmpty(second) || string.Equals(first, second, StringComparison.OrdinalIgnoreCase))
            {
                return first;
            }

            return ContainsAsciiLetters(first) || ContainsAsciiLetters(second)
                ? $"{first} {second}"
                : first + second;
        }

        private static bool ContainsAsciiLetters(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return false;
            }

            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                if (c <= 127 && char.IsLetter(c))
                {
                    return true;
                }
            }

            return false;
        }

        private sealed class PlayerDisplayInfo
        {
            public string DisplayName;
            public string IPAddress;
            public string LocationCacheKey;
        }

        [Serializable]
        private sealed class QQNewsResponse
        {
            public int ret;
            public string country;
            public string province;
            public string city;
        }

        [Serializable]
        private sealed class MyIpResponse
        {
            public string ret;
            public MyIpData data;
        }

        [Serializable]
        private sealed class MyIpData
        {
            public string ip;
            public string[] location;
        }

        [Serializable]
        private sealed class IpApiResponse
        {
            public string status;
            public string country;
            public string regionName;
            public string city;
        }

        [Serializable]
        private sealed class IpSbResponse
        {
            public string country;
            public string region;
            public string city;
        }

        [Serializable]
        private sealed class RealIpResponse
        {
            public string country;
            public string province;
            public string city;
        }
    }
}
