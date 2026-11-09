using System;
using System.Collections.Generic;
using System.Linq;
using Multiplayer;
using Steamworks;
using YxModDll.Mod;

// The runner compiles the actual record identity/formatting and hover methods.
// Only room state and Steam persona lookup are replaced.
internal static class ChatIdentityTests
{
    private static int checks;
    private static void Check(bool value, string message)
    { if (!value) throw new Exception(message); checks++; }

    public static int Main()
    {
        try
        {
            NetGame.instance = new NetGame();
            NetGame.instance.local = new NetHost { hostId = 0, name = "房主连接名" };
            NetGame.instance.server = NetGame.instance.local;
            NetHost sender = new NetHost { hostId = 7, name = "发送者连接名", connection = new CSteamID(700) };
            NetHost victim = new NetHost { hostId = 8, name = "被冒用玩家", connection = new CSteamID(800) };
            NetGame.instance.hosts.AddRange(new[] { sender, victim });
            NetPlayer source = AddPlayer(sender, 8, "800", 2); // Skin identity is deliberately forged.
            AddPlayer(victim, 7, "800", 3); // Player netId collides with sender hostId.
            UI_SheZhi.Personas[700.ToString()] = "真实发送者";
            UI_SheZhi.Personas[800.ToString()] = "被冒用玩家";
            UI_SheZhi.Personas[100.ToString()] = "房主 Steam 名";

            string record = ChatRecordManager.Describe(7, "<color=red>HFF</color>", new string('Z', 800));
            Check(record.StartsWith("[真实发送者/2] HFF : Z"), "record keeps actual sender and claimed display name");
            Check(!record.Contains("被冒用玩家"), "player netId collision and forged skin account cannot change sender");
            string hover = ChatMessageView.PlayerHover(sender);
            Check(hover.StartsWith("真实发送者/2\n"), "hover matches record sender using compact name/index");
            Check(hover.Contains("Steam ID：700") && !hover.Contains("800"), "hover uses transport Steam identity");
            Check(ChatRecordManager.ResolvePlayerSteamId(sender, source) == "700", "connection outranks skin account");
            Check(ChatRecordManager.Describe(0, "别名", "正文").StartsWith("[房主 Steam 名]"), "host zero remains a valid sender without a player");
            Check(ChatMessageView.PlayerHover(NetGame.instance.local).Contains("Steam ID：100"), "local hover resolves current Steam account");

            source.human = null;
            Check(ChatRecordManager.Describe(7, "HFF", "正文").StartsWith("[真实发送者]"), "missing human retains connection identity");
            Check(ChatMessageView.PlayerHover(sender).StartsWith("真实发送者/-\n"), "missing human has no misleading player index");
            sender.players.Clear();
            Check(ChatRecordManager.Describe(7, "HFF", "正文").StartsWith("[真实发送者]"), "missing player never falls back to another player's netId");
            Check(ChatMessageView.PlayerHover(sender).Contains("Steam ID：700"), "connection identity works before player initialization");
            Check(ChatRecordManager.Describe(999, "HFF", "正文") == "HFF : 正文", "unknown host never attributes to an unrelated player");
            UI_SheZhi.Personas.Remove("700");
            Check(ChatRecordManager.Describe(7, "HFF", "正文").StartsWith("[发送者连接名]"), "unresolved persona falls back to actual host name");

            // On guests, other guests are represented through the server's host table.
            sender.connection = null; sender.players.Add(source); source.skinUserId = "700";
            UI_SheZhi.Personas["700"] = "真实发送者";
            Check(ChatRecordManager.ResolvePlayerSteamId(sender, source) == "700", "guest can resolve relayed host identity from synchronized player");
            NetGame.instance.server = new NetHost { hostId = 9, name = "远端房主" };
            NetGame.instance.transport = new NetTransportSteam { lobbyID = new CSteamID(900) };
            Check(ChatRecordManager.ResolvePlayerSteamId(NetGame.instance.server, null) == "901", "guest resolves server through lobby ownership before skin fallback");
            Check(ChatMessageView.PlayerHover(null) == null, "unknown sender has no invented tooltip");
            Console.WriteLine("PASS: " + checks + " sender identity checks (production record/hover, connection Steam ID, collisions and incomplete players).");
            return 0;
        }
        catch (Exception error) { Console.Error.WriteLine("FAIL: " + error); return 1; }
    }

    private static NetPlayer AddPlayer(NetHost host, uint netId, string skinId, int index)
    {
        NetPlayer player = new NetPlayer { host = host, netId = netId, skinUserId = skinId, human = new Human { Index = index } };
        host.players.Add(player); return player;
    }
}

public class Human { public int Index; }
public class NetPlayer { public NetHost host; public uint netId; public string skinUserId; public Human human; }
namespace Multiplayer
{
    public class NetHost
    {
        public uint hostId; public string name; public object connection;
        public readonly List<NetPlayer> players = new List<NetPlayer>();
    }
    public class NetTransportSteam { public CSteamID lobbyID; }
    public class NetGame
    {
        public static NetGame instance; public static bool isServer;
        public NetHost local, server; public object transport;
        public readonly List<NetHost> hosts = new List<NetHost>();
        public NetHost FindReadyHost(uint id) { return FindAnyHost(id); }
        public NetHost FindAnyHost(uint id) { return hosts.FirstOrDefault(h => h.hostId == id); }
    }
}
namespace Steamworks
{
    public struct CSteamID
    {
        public ulong m_SteamID;
        public CSteamID(ulong value) { m_SteamID = value; }
        public bool IsValid() { return m_SteamID != 0; }
    }
    public static class SteamUser { public static CSteamID GetSteamID() { return new CSteamID(100); } }
    public static class SteamMatchmaking { public static CSteamID GetLobbyOwner(CSteamID lobby) { return new CSteamID(901); } }
}
namespace YxModDll.Mod
{
    public static class UI { public static int GetHumanListIndex(Human human, bool oneBased) { return human.Index; } }
    public static class UI_SheZhi
    {
        public static readonly Dictionary<string, string> Personas = new Dictionary<string, string>();
        public static string GetPlayerName(string id, string fallback)
        { return Personas.TryGetValue(id, out string name) ? name : fallback; }
    }
    public static class Chat
    {
        public static string QuDiaoDaiMa(string text, string name)
        { return System.Text.RegularExpressions.Regex.Replace(text, "<.*?>", ""); }
    }
}
