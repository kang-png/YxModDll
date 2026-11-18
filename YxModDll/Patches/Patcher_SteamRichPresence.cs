using HarmonyLib;
using HumanAPI;
using Multiplayer;
using Steamworks;
using System;
using System.Reflection;
using System.Text;

namespace YxModDll.Patches
{
    [HarmonyPatch(typeof(SteamRichPresence), "SetGameMode")]
    [Obfuscation(Exclude = true, Feature = "renaming,hidemethods", ApplyToMembers = true)]
    internal static class Patcher_SteamRichPresence
    {
        private const int MaxPresenceBytes = Constants.k_cchMaxRichPresenceValueLength - 1;

        [HarmonyPrefix]
        private static void Prefix(string __0, int ___currentMaxPlayerCount)
        {
            NetGame netGame = NetGame.instance;
            if (netGame == null)
                return;

            string mapName;
            switch (__0)
            {
                case "#Online_Lobby":
                    ulong lobbyMapId = Game.multiplayerLobbyLevel;
                    if (lobbyMapId < 128 || WorkshopRepository.instance == null)
                        return;
                    mapName = GetWorkshopLobbyName(lobbyMapId);
                    break;
                case "#Online_Level":
                    Game game = Game.instance;
                    if (game == null || (game.currentLevelType != WorkshopItemSource.Subscription &&
                        game.currentLevelType != WorkshopItemSource.LocalWorkshop))
                        return;
                    mapName = GetWorkshopLevelName(game.workshopLevel, netGame.currentLevel);
                    break;
                default:
                    return;
            }

            int capacity = ___currentMaxPlayerCount;
            if (NetGame.isClient && netGame.transport is NetTransportSteam transport && transport.lobbyID.IsValid())
            {
                int lobbyCapacity = SteamMatchmaking.GetLobbyMemberLimit(transport.lobbyID);
                if (lobbyCapacity > 0)
                    capacity = lobbyCapacity;
            }

            // LevelName is a Steam translation token. PlayerCount is substituted as text.
            SteamFriends.SetRichPresence("LevelName", "WorkshopContent");
            SteamFriends.SetRichPresence("PlayerCount", FormatMapAndPlayers(mapName, netGame.players.Count, capacity));
        }

        private static string GetWorkshopLobbyName(ulong id)
        {
            string path = "ws:" + id;
            WorkshopLevelMetadata level = WorkshopRepository.instance.levelRepo.GetItem(path + "/");
            if (level == null && (App.state == AppSate.ServerLobby || App.state == AppSate.ClientLobby))
                level = WorkshopItemMetadata.Load<WorkshopLevelMetadata>(path);
            return level?.title;
        }

        private static string GetWorkshopLevelName(WorkshopLevelMetadata level, ulong id)
        {
            if (level == null)
                return null;

            // A republished item's metadata can still contain its previous workshop ID.
            bool isCurrentLevel = level.folder?.StartsWith("ws:", StringComparison.Ordinal) == true
                ? level.folder.TrimEnd('/', '\\') == "ws:" + id
                : level.workshopId == id;
            return isCurrentLevel ? level.title : null;
        }

        internal static string FormatMapAndPlayers(string mapName, int players, int capacity)
        {
            string count = capacity > 0 ? $"({players}/{capacity})" : $"({players}/?)";
            if (string.IsNullOrWhiteSpace(mapName))
                return count;

            mapName = mapName.Trim();
            int mapByteLimit = MaxPresenceBytes - count.Length;
            if (Encoding.UTF8.GetByteCount(mapName) > mapByteLimit)
            {
                char[] nameChars = mapName.ToCharArray();
                byte[] nameBytes = new byte[mapByteLimit];
                Encoding.UTF8.GetEncoder().Convert(nameChars, 0, nameChars.Length, nameBytes, 0, nameBytes.Length,
                    true, out int charsUsed, out _, out _);
                mapName = mapName.Substring(0, charsUsed);
            }
            return mapName + count;
        }
    }
}
