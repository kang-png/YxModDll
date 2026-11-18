using System.Collections.Generic;
using Multiplayer;
using Steamworks;
using UnityEngine;

namespace YxModDll.Mod
{
    internal sealed class SteamRecentlyPlayedWith : MonoBehaviour
    {
        private const float RefreshIntervalSeconds = 2f;

        private readonly HashSet<ulong> reportedPlayers = new HashSet<ulong>();
        private ulong currentLobbyId;
        private float nextRefreshTime;

        internal struct RecentPlayer
        {
            public CSteamID steamId;
            public int lastPlayedAt;
        }

        internal static List<RecentPlayer> GetRecentPlayers()
        {
            var players = new List<RecentPlayer>();
            AppId_t appId = SteamUtils.GetAppID();
            int count = SteamFriends.GetCoplayFriendCount();
            for (int index = 0; index < count; index++)
            {
                CSteamID steamId = SteamFriends.GetCoplayFriend(index);
                if (steamId.IsValid() && SteamFriends.GetFriendCoplayGame(steamId) == appId)
                {
                    players.Add(new RecentPlayer { steamId = steamId, lastPlayedAt = SteamFriends.GetFriendCoplayTime(steamId) });
                }
            }
            players.Sort((left, right) => right.lastPlayedAt.CompareTo(left.lastPlayedAt));
            return players;
        }

        private void Update()
        {
            if (Time.unscaledTime < nextRefreshTime)
            {
                return;
            }

            nextRefreshTime = Time.unscaledTime + RefreshIntervalSeconds;
            RefreshLobbyMembers();
        }

        private void RefreshLobbyMembers()
        {
            if (!SteamManager.Initialized || NetGame.instance == null ||
                (!NetGame.isServer && !NetGame.isClient) ||
                !(NetGame.instance.transport is NetTransportSteam steamTransport))
            {
                ResetSession();
                return;
            }

            CSteamID lobbyId = steamTransport.lobbyID;
            if (!lobbyId.IsValid())
            {
                ResetSession();
                return;
            }

            if (currentLobbyId != lobbyId.m_SteamID)
            {
                currentLobbyId = lobbyId.m_SteamID;
                reportedPlayers.Clear();
            }

            CSteamID localPlayer = SteamUser.GetSteamID();
            int memberCount = SteamMatchmaking.GetNumLobbyMembers(lobbyId);
            for (int index = 0; index < memberCount; index++)
            {
                CSteamID member = SteamMatchmaking.GetLobbyMemberByIndex(lobbyId, index);
                ulong memberId = member.m_SteamID;
                if (!member.IsValid() || memberId == localPlayer.m_SteamID || reportedPlayers.Contains(memberId) ||
                    SteamFriends.GetFriendRelationship(member) == EFriendRelationship.k_EFriendRelationshipFriend)
                {
                    continue;
                }

                SteamFriends.SetPlayedWith(member);
                reportedPlayers.Add(memberId);
                Debug.Log($"[YxMod] 已记录近期共同游戏玩家: {SteamFriends.GetFriendPersonaName(member)} ({memberId})");
            }
        }

        private void ResetSession()
        {
            if (currentLobbyId == 0UL && reportedPlayers.Count == 0)
            {
                return;
            }

            currentLobbyId = 0UL;
            reportedPlayers.Clear();
        }
    }
}
