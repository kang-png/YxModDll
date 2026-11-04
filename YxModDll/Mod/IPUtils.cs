using Multiplayer;
using Steamworks;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.Networking;
using YxModDll.Patches;

namespace YxModDll.Mod
{
    internal static class IPUtils
    {
        private const int RequestTimeoutSeconds = 5;
        private const float ClientProbeTimeoutSeconds = 6f;
        private const string UnknownLocation = "未知";
        private const string LocalLocationCacheKey = "__local__";
        private const string LogPrefix = "[YxMod][glist]";
        private const int MaxLogPreviewLength = 160;

        private static readonly Dictionary<string, string> LocationCache = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<uint, string> ClientReportedLocations = new Dictionary<uint, string>();

        public static IEnumerator GetPlayerListStringAsync(Action<string> onComplete, bool includeIp = false)
        {
            List<PlayerDisplayInfo> players = CollectOnlinePlayers();
            LogTrace($"开始组装玩家归属地列表: playerCount={players.Count}");
            if (players.Count == 0)
            {
                LogTrace("当前没有可见在线玩家");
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
                LogTrace($"开始解析位置: player={player.DisplayName}, cacheKey={SafeForLog(player.LocationCacheKey)}, ip={SafeForLog(player.IPAddress)}, requiresClientProbe={player.RequiresClientProbe}, host={DescribeHost(player.Host)}");
                if (string.Equals(player.LocationCacheKey, LocalLocationCacheKey, StringComparison.OrdinalIgnoreCase))
                {
                    yield return QueryLocalLocationWithFallbackAsync(result => location = result);
                }
                else if (player.RequiresClientProbe)
                {
                    yield return QueryClientReportedLocationAsync(player.Host, result => location = result);
                }
                else
                {
                    yield return QueryRemoteLocationWithFallbackAsync(player.IPAddress, result => location = result);
                }

                string normalizedLocation = NormalizeResolvedLocation(location);
                LocationCache[player.LocationCacheKey] = normalizedLocation;
                LogTrace($"位置解析完成: cacheKey={SafeForLog(player.LocationCacheKey)}, location={normalizedLocation}");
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

                entries.Add(includeIp ? FormatPlayerEntryWithIp(player, location) : $"{player.DisplayName}[{location}]");
            }

            string resultText = "当前玩家：" + string.Join("、", entries.ToArray());
            LogTrace($"玩家归属地列表完成: {resultText}");
            onComplete?.Invoke(resultText);
        }

        public static string TryGetPlayerIPAddress(string skinUserId)
        {
            ulong steamIdValue;
            if (string.IsNullOrEmpty(skinUserId) || !ulong.TryParse(skinUserId, out steamIdValue))
            {
                LogTrace($"skinUserId 无法解析为 SteamID: skinUserId={SafeForLog(skinUserId)}");
                return null;
            }

            LogTrace($"准备查询 P2P IP: steamId={steamIdValue}");
            return TryGetPlayerIPAddress(new CSteamID(steamIdValue));
        }

        public static bool TryGetPlayerP2PSessionState(NetHost host, out P2PSessionState_t sessionState, out string ipAddress)
        {
            sessionState = default(P2PSessionState_t);
            ipAddress = null;

            if (host == null || host.isLocal)
            {
                return false;
            }

            CSteamID connectionId;
            if (host.connection is CSteamID steamConnection)
            {
                connectionId = steamConnection;
            }
            else if (host.connection == null && host.players != null && host.players.Count > 0 &&
                ulong.TryParse(host.players[0].skinUserId, out ulong steamIdValue) && steamIdValue != 0)
            {
                // 客机上的其他客机没有游戏连接句柄；Mod mesh 会话仍按账号存在。
                connectionId = new CSteamID(steamIdValue);
            }
            else
            {
                return false;
            }

            if (!SteamNetworking.GetP2PSessionState(connectionId, out sessionState))
            {
                return false;
            }

            if (sessionState.m_nRemoteIP != 0)
            {
                ipAddress = ConvertUIntToIP(sessionState.m_nRemoteIP);
            }

            return true;
        }

        public static string TryGetPlayerIPAddress(CSteamID steamID)
        {
            P2PSessionState_t sessionState;
            bool hasSession = SteamNetworking.GetP2PSessionState(steamID, out sessionState);
            LogTrace($"P2P SessionState: steamId={steamID.m_SteamID}, hasSession={hasSession}, active={sessionState.m_bConnectionActive}, connecting={sessionState.m_bConnecting}, error={sessionState.m_eP2PSessionError}, usingRelay={sessionState.m_bUsingRelay}, remoteIpRaw={sessionState.m_nRemoteIP}, remotePort={sessionState.m_nRemotePort}, bytesQueued={sessionState.m_nBytesQueuedForSend}, packetsQueued={sessionState.m_nPacketsQueuedForSend}");
            if (!hasSession)
            {
                return null;
            }

            uint ip = sessionState.m_nRemoteIP;
            if (ip == 0)
            {
                LogTrace($"P2P SessionState 没有远端 IP: steamId={steamID.m_SteamID}, usingRelay={sessionState.m_bUsingRelay}");
                return null;
            }

            string convertedIp = ConvertUIntToIP(ip);
            LogTrace($"P2P IP 转换结果: steamId={steamID.m_SteamID}, ip={convertedIp}");
            return convertedIp;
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

        public static IEnumerator GetLocalLocationAsync(Action<string> onResult)
        {
            yield return QueryLocalLocationWithFallbackAsync(onResult);
        }

        public static IEnumerator GetRemoteLocationAsync(string ip, Action<string> onResult)
        {
            if (string.IsNullOrWhiteSpace(ip))
            {
                onResult?.Invoke(null);
                yield break;
            }

            string cachedLocation;
            if (LocationCache.TryGetValue(ip, out cachedLocation))
            {
                onResult?.Invoke(string.Equals(cachedLocation, UnknownLocation, StringComparison.Ordinal) ? null : cachedLocation);
                yield break;
            }

            string location = null;
            yield return QueryRemoteLocationWithFallbackAsync(ip, result => location = result);

            string normalizedLocation = NormalizeResolvedLocation(location);
            LocationCache[ip] = normalizedLocation;
            onResult?.Invoke(string.Equals(normalizedLocation, UnknownLocation, StringComparison.Ordinal) ? null : normalizedLocation);
        }

        public static void SetClientReportedLocation(uint hostId, string location)
        {
            if (hostId == 0)
            {
                LogTrace($"忽略客机自报归属地: hostId=0, location={SafeForLog(location)}");
                return;
            }

            string normalizedLocation = NormalizeResolvedLocation(location);
            ClientReportedLocations[hostId] = normalizedLocation;
            LogTrace($"收到客机自报归属地: hostId={hostId}, location={normalizedLocation}");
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
                LogTrace("CollectOnlinePlayers: readyclients 为空，仅返回服务端玩家");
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
                LogTrace($"跳过空主机或空玩家列表: host={DescribeHost(host)}");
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
                LogTrace($"主机没有可见玩家: host={DescribeHost(host)}");
                return;
            }

            LogTrace($"开始枚举主机玩家: host={DescribeHost(host)}, rawPlayerCount={host.players.Count}, visiblePlayerCount={visiblePlayerCount}");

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
                bool requiresClientProbe = false;
                NetHost playerHost = player.host ?? host;
                string resolvePath = "unknown";
                if (IsLocalPlayer(player, playerHost))
                {
                    locationCacheKey = LocalLocationCacheKey;
                    resolvePath = "local";
                }
                else
                {
                    ipAddress = TryGetPlayerIPAddress(player.skinUserId);
                    if (!string.IsNullOrEmpty(ipAddress))
                    {
                        locationCacheKey = ipAddress;
                        resolvePath = "p2p-ip";
                    }
                    else if (CanProbeClientLocation(player, playerHost))
                    {
                        locationCacheKey = $"client:{playerHost.hostId}";
                        requiresClientProbe = true;
                        resolvePath = "client-probe";
                    }
                }

                LogTrace($"玩家枚举结果: name={baseName + suffix}, steamId={SafeForLog(player.skinUserId)}, localCoopIndex={player.localCoopIndex}, isLocalPlayer={player.isLocalPlayer}, host={DescribeHost(playerHost)}, extClient={player.human.GetExt().isClient}, path={resolvePath}, ip={SafeForLog(ipAddress)}, cacheKey={SafeForLog(locationCacheKey)}");

                players.Add(new PlayerDisplayInfo
                {
                    DisplayName = baseName + suffix,
                    Host = playerHost,
                    IPAddress = ipAddress,
                    LocationCacheKey = locationCacheKey,
                    RequiresClientProbe = requiresClientProbe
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

        private static bool IsLocalPlayer(NetPlayer player, NetHost host)
        {
            if (player != null && player.isLocalPlayer)
            {
                return true;
            }

            return host != null && host.isLocal;
        }

        private static bool CanProbeClientLocation(NetPlayer player, NetHost host)
        {
            return NetGame.isServer
                && host != null
                && !host.isLocal
                && player != null
                && player.human != null
                && player.human.GetExt().isClient;
        }

        private static IEnumerator QueryClientReportedLocationAsync(NetHost host, Action<string> onResult)
        {
            if (host == null)
            {
                LogTrace("客机自报归属地查询失败: host 为 null");
                onResult?.Invoke(null);
                yield break;
            }

            string existing;
            if (ClientReportedLocations.TryGetValue(host.hostId, out existing) && !string.IsNullOrWhiteSpace(existing))
            {
                LogTrace($"客机自报归属地缓存命中: hostId={host.hostId}, location={existing}");
                onResult?.Invoke(existing);
                yield break;
            }

            LogTrace($"向客机请求本机归属地: host={DescribeHost(host)}");
            Chat.SendYxModMsgServer(host, Chat.YxModMsgStr("glistlocreq"));
            float deadline = Time.realtimeSinceStartup + ClientProbeTimeoutSeconds;
            while (Time.realtimeSinceStartup < deadline)
            {
                if (ClientReportedLocations.TryGetValue(host.hostId, out existing) && !string.IsNullOrWhiteSpace(existing))
                {
                    LogTrace($"收到客机归属地响应: hostId={host.hostId}, location={existing}");
                    onResult?.Invoke(existing);
                    yield break;
                }

                yield return null;
            }

            LogTrace($"等待客机归属地响应超时: host={DescribeHost(host)}, timeoutSeconds={ClientProbeTimeoutSeconds}");
            onResult?.Invoke(null);
        }

        private static IEnumerator QueryRemoteLocationWithFallbackAsync(string ip, Action<string> onResult)
        {
            if (string.IsNullOrWhiteSpace(ip))
            {
                LogTrace("远端归属地查询跳过: ip 为空");
                onResult?.Invoke(null);
                yield break;
            }

            string location = null;

            yield return QueryIpApiAsync(ip, result => location = result);
            if (!string.IsNullOrEmpty(location))
            {
                LogTrace($"远端归属地命中 ip-api: ip={ip}, location={location}");
                onResult?.Invoke(location);
                yield break;
            }

            yield return QueryIpSbAsync(ip, result => location = result);
            if (!string.IsNullOrEmpty(location))
            {
                LogTrace($"远端归属地命中 ip.sb: ip={ip}, location={location}");
                onResult?.Invoke(location);
                yield break;
            }

            yield return QueryRealIpAsync(ip, result => location = result);
            if (!string.IsNullOrEmpty(location))
            {
                LogTrace($"远端归属地命中 realip: ip={ip}, location={location}");
                onResult?.Invoke(location);
                yield break;
            }

            LogTrace($"远端归属地查询全部失败: ip={ip}");
            onResult?.Invoke(null);
        }

        private static IEnumerator QueryLocalLocationWithFallbackAsync(Action<string> onResult)
        {
            string location = null;

            yield return QueryQQNewsAsync(result => location = result);
            if (!string.IsNullOrEmpty(location))
            {
                LogTrace($"本机归属地命中 QQNews: location={location}");
                onResult?.Invoke(location);
                yield break;
            }

            yield return QueryMyIpAsync(result => location = result);
            if (!string.IsNullOrEmpty(location))
            {
                LogTrace($"本机归属地命中 myip.ipip.net: location={location}");
                onResult?.Invoke(location);
                yield break;
            }

            yield return QueryIpApiAsync(null, result => location = result);
            if (!string.IsNullOrEmpty(location))
            {
                LogTrace($"本机归属地命中 ip-api: location={location}");
                onResult?.Invoke(location);
                yield break;
            }

            yield return QueryRealIpAsync(string.Empty, result => location = result);
            LogTrace($"本机归属地最终回退结果: location={SafeForLog(location)}");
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

            int? ret = TryGetJsonIntValue(responseText, "ret");
            if (!ret.HasValue || ret.Value != 0)
            {
                LogTrace($"QQNews 返回无效: body={PreviewForLog(responseText)}");
                onResult?.Invoke(null);
                yield break;
            }

            string location = FormatLocation(
                TryGetJsonStringValue(responseText, "province"),
                TryGetJsonStringValue(responseText, "city"),
                TryGetJsonStringValue(responseText, "country"));
            LogTrace($"QQNews 解析结果: location={SafeForLog(location)}");
            onResult?.Invoke(location);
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

            string ret = TryGetJsonStringValue(responseText, "ret");
            string[] locationParts = TryGetJsonStringArray(responseText, "location");
            if (!string.Equals(ret, "ok", StringComparison.OrdinalIgnoreCase) || locationParts == null || locationParts.Length == 0)
            {
                LogTrace($"myip.ipip.net 返回无效: body={PreviewForLog(responseText)}");
                onResult?.Invoke(null);
                yield break;
            }

            string province = locationParts.Length > 1 ? locationParts[1] : null;
            string city = locationParts.Length > 2 ? locationParts[2] : null;
            string location = FormatLocation(province, city, null);
            LogTrace($"myip.ipip.net 解析结果: location={SafeForLog(location)}");
            onResult?.Invoke(location);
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

            string status = TryGetJsonStringValue(responseText, "status");
            if (!string.Equals(status, "success", StringComparison.OrdinalIgnoreCase))
            {
                LogTrace($"ip-api 返回无效: ip={SafeForLog(ip)}, body={PreviewForLog(responseText)}");
                onResult?.Invoke(null);
                yield break;
            }

            string location = FormatLocation(
                TryGetJsonStringValue(responseText, "regionName"),
                TryGetJsonStringValue(responseText, "city"),
                TryGetJsonStringValue(responseText, "country"));
            LogTrace($"ip-api 解析结果: ip={SafeForLog(ip)}, location={SafeForLog(location)}");
            onResult?.Invoke(location);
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

            string region = TryGetJsonStringValue(responseText, "region");
            string city = TryGetJsonStringValue(responseText, "city");
            string country = TryGetJsonStringValue(responseText, "country");
            if (string.IsNullOrWhiteSpace(region) && string.IsNullOrWhiteSpace(city) && string.IsNullOrWhiteSpace(country))
            {
                LogTrace($"ip.sb 返回无效: ip={SafeForLog(ip)}, body={PreviewForLog(responseText)}");
                onResult?.Invoke(null);
                yield break;
            }

            string location = FormatLocation(region, city, country);
            LogTrace($"ip.sb 解析结果: ip={SafeForLog(ip)}, location={SafeForLog(location)}");
            onResult?.Invoke(location);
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

            string province = TryGetJsonStringValue(responseText, "province");
            string city = TryGetJsonStringValue(responseText, "city");
            string country = TryGetJsonStringValue(responseText, "country");
            if (string.IsNullOrWhiteSpace(province) && string.IsNullOrWhiteSpace(city) && string.IsNullOrWhiteSpace(country))
            {
                LogTrace($"realip 返回无效: ip={SafeForLog(ip)}, body={PreviewForLog(responseText)}");
                onResult?.Invoke(null);
                yield break;
            }

            string location = FormatLocation(province, city, country);
            LogTrace($"realip 解析结果: ip={SafeForLog(ip)}, location={SafeForLog(location)}");
            onResult?.Invoke(location);
        }

        private static IEnumerator SendRequestAsync(string url, Action<string> onResult)
        {
            LogTrace($"开始请求归属地接口: url={url}");
            using (UnityWebRequest request = UnityWebRequest.Get(url))
            {
                request.timeout = RequestTimeoutSeconds;
                request.SetRequestHeader("User-Agent", "YxModDll/1.0");

                yield return request.SendWebRequest();
                if (request.isNetworkError || request.isHttpError || request.downloadHandler == null)
                {
                    LogTrace($"归属地接口请求失败: url={url}, error={SafeForLog(request.error)}, responseCode={request.responseCode}, networkError={request.isNetworkError}, httpError={request.isHttpError}");
                    yield break;
                }

                byte[] data = request.downloadHandler.data;
                string responseText = DecodeUtf8Response(data);
                if (string.IsNullOrWhiteSpace(responseText))
                {
                    LogTrace($"归属地接口返回空内容: url={url}, dataLength={(data == null ? 0 : data.Length)}");
                    yield break;
                }

                LogTrace($"归属地接口请求成功: url={url}, body={PreviewForLog(responseText)}");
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

        private static string TryGetJsonStringValue(string json, string key)
        {
            if (string.IsNullOrWhiteSpace(json) || string.IsNullOrWhiteSpace(key))
            {
                return null;
            }

            Match match = Regex.Match(
                json,
                $"\"{Regex.Escape(key)}\"\\s*:\\s*\"(?<value>(?:\\\\.|[^\"])*)\"",
                RegexOptions.CultureInvariant | RegexOptions.Singleline);
            if (!match.Success)
            {
                return null;
            }

            return Regex.Unescape(match.Groups["value"].Value);
        }

        private static int? TryGetJsonIntValue(string json, string key)
        {
            if (string.IsNullOrWhiteSpace(json) || string.IsNullOrWhiteSpace(key))
            {
                return null;
            }

            Match match = Regex.Match(
                json,
                $"\"{Regex.Escape(key)}\"\\s*:\\s*(?<value>-?\\d+)",
                RegexOptions.CultureInvariant | RegexOptions.Singleline);
            if (!match.Success)
            {
                return null;
            }

            int value;
            if (!int.TryParse(match.Groups["value"].Value, out value))
            {
                return null;
            }

            return value;
        }

        private static string[] TryGetJsonStringArray(string json, string key)
        {
            if (string.IsNullOrWhiteSpace(json) || string.IsNullOrWhiteSpace(key))
            {
                return null;
            }

            Match arrayMatch = Regex.Match(
                json,
                $"\"{Regex.Escape(key)}\"\\s*:\\s*\\[(?<items>.*?)\\]",
                RegexOptions.CultureInvariant | RegexOptions.Singleline);
            if (!arrayMatch.Success)
            {
                return null;
            }

            MatchCollection itemMatches = Regex.Matches(
                arrayMatch.Groups["items"].Value,
                "\"(?<value>(?:\\\\.|[^\"])*)\"",
                RegexOptions.CultureInvariant | RegexOptions.Singleline);
            if (itemMatches.Count == 0)
            {
                return Array.Empty<string>();
            }

            string[] values = new string[itemMatches.Count];
            for (int i = 0; i < itemMatches.Count; i++)
            {
                values[i] = Regex.Unescape(itemMatches[i].Groups["value"].Value);
            }

            return values;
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

        private static string FormatPlayerEntryWithIp(PlayerDisplayInfo player, string location)
        {
            string ip = string.IsNullOrWhiteSpace(player.IPAddress) ? "未知" : player.IPAddress;
            return $"{player.DisplayName}[{location}][IP:{ip}]";
        }

        internal static void LogTrace(string message)
        {
            // Debug.Log($"{LogPrefix} {message}");
        }

        private static string DescribeHost(NetHost host)
        {
            if (host == null)
            {
                return "host=null";
            }

            return $"hostId={host.hostId},name={SafeForLog(host.name)},isLocal={host.isLocal},isReady={host.isReady}";
        }

        private static string SafeForLog(string value)
        {
            return string.IsNullOrEmpty(value) ? "<null>" : value;
        }

        private static string PreviewForLog(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return "<empty>";
            }

            string trimmed = value.Replace("\r", "\\r").Replace("\n", "\\n");
            if (trimmed.Length > MaxLogPreviewLength)
            {
                return trimmed.Substring(0, MaxLogPreviewLength) + "...";
            }

            return trimmed;
        }

        private static string FormatLocation(string province, string city, string country)
        {
            string normalizedProvince = NormalizeProvince(province);
            string normalizedCity = NormalizeCity(city);
            string normalizedCountry = NormalizeCountry(country);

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
            public NetHost Host;
            public string IPAddress;
            public string LocationCacheKey;
            public bool RequiresClientProbe;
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
