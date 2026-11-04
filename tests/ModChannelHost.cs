using System;
using System.Collections.Generic;
using System.Linq;

namespace UnityEngine
{
    public static class Time { public static float realtimeSinceStartup; }
    public static class Debug
    {
        public static void LogWarning(object message) { TestNetwork.Warnings.Add(message.ToString()); }
        public static void Log(object message) { }
    }
}
namespace Multiplayer
{
    public class NetHost { public object connection; public uint hostId; public bool isReady = true; public List<NetPlayer> players = new List<NetPlayer>(); }
    public class NetPlayer { public string skinUserId; public uint localCoopIndex; public NetHost host; }
    public class NetTransportSteam { public Steamworks.CSteamID lobbyID; }
    public class NetGame
    {
        public static NetGame instance;
        public static bool isNetStarted = true, isClient, isServer;
        public NetHost local, server;
        public object transport;
        public List<NetPlayer> players = new List<NetPlayer>();
        public List<NetHost> readyclients = new List<NetHost>();
    }
}
namespace Steamworks
{
    public struct CSteamID { public ulong m_SteamID; public CSteamID(ulong id) { m_SteamID = id; } public bool IsValid() => m_SteamID != 0; public override string ToString() => m_SteamID.ToString(); }
    public enum EP2PSend { k_EP2PSendUnreliableNoDelay = 1, k_EP2PSendReliable = 2 }
    public static class SteamUser { public static CSteamID GetSteamID() => new CSteamID(TestNetwork.Current); }
    public static class SteamMatchmaking
    {
        public static int GetNumLobbyMembers(CSteamID lobby) => TestNetwork.Members.Count;
        public static CSteamID GetLobbyMemberByIndex(CSteamID lobby, int index) => new CSteamID(TestNetwork.Members[index]);
        public static CSteamID GetLobbyOwner(CSteamID lobby) => new CSteamID(TestNetwork.Host);
    }
    public static class SteamNetworking
    {
        public static bool CloseP2PSessionWithUser(CSteamID id) { TestNetwork.Closed.Add(id.m_SteamID); return true; }
        public static bool CloseP2PChannelWithUser(CSteamID id, int channel) { TestNetwork.Closed.Add(id.m_SteamID); TestNetwork.ClosedChannels.Add(channel); return true; }
        public static bool IsP2PPacketAvailable(out uint size, int channel)
        {
            var packet = TestNetwork.Queue.FirstOrDefault(p => p.To == TestNetwork.Current && p.Channel == channel);
            size = packet != null ? (uint)packet.Bytes.Length : 0; return packet != null;
        }
        public static bool ReadP2PPacket(byte[] buffer, uint capacity, out uint length, out CSteamID sender, int channel)
        {
            var packet = TestNetwork.Queue.FirstOrDefault(p => p.To == TestNetwork.Current && p.Channel == channel);
            length = 0; sender = new CSteamID(); if (packet == null) return false;
            TestNetwork.Queue.Remove(packet); length = Math.Min(capacity, (uint)packet.Bytes.Length);
            Array.Copy(packet.Bytes, buffer, (int)length); sender = new CSteamID(packet.From); return true;
        }
        public static bool SendP2PPacket(CSteamID target, byte[] data, uint length, EP2PSend mode, int channel)
        {
            var packet = new TestNetwork.Packet { From = TestNetwork.Current, To = target.m_SteamID, Channel = channel, Bytes = data.Take((int)length).ToArray(), Mode = mode };
            TestNetwork.Sends.Add(packet);
            if (TestNetwork.FailSend) return false;
            if (!(TestNetwork.DropUnreliable && mode == EP2PSend.k_EP2PSendUnreliableNoDelay)) TestNetwork.Queue.Add(packet);
            return true;
        }
    }
}
public static class TestNetwork
{
    public sealed class Packet { public ulong From, To; public int Channel; public byte[] Bytes; public Steamworks.EP2PSend Mode; }
    public static ulong Current, Host;
    public static bool DropUnreliable, FailSend;
    public static readonly List<ulong> Members = new List<ulong>();
    public static readonly List<ulong> Closed = new List<ulong>();
    public static readonly List<int> ClosedChannels = new List<int>();
    public static readonly List<Packet> Queue = new List<Packet>(), Sends = new List<Packet>();
    public static readonly List<string> Warnings = new List<string>();
    public static Multiplayer.NetGame Game(ulong id, ulong host)
    {
        var game = new Multiplayer.NetGame { local = new Multiplayer.NetHost(), server = new Multiplayer.NetHost(), transport = new Multiplayer.NetTransportSteam { lobbyID = new Steamworks.CSteamID(1234) } };
        foreach (ulong member in Members)
        {
            var owner = member == id ? game.local : member == host ? game.server : new Multiplayer.NetHost();
            var player = new Multiplayer.NetPlayer { host = owner, skinUserId = member.ToString() }; owner.players.Add(player); game.players.Add(player);
        }
        return game;
    }
    public static void Select(Multiplayer.NetGame game)
    {
        Multiplayer.NetGame.instance = game; Current = ulong.Parse(game.local.players[0].skinUserId);
        Multiplayer.NetGame.isServer = Current == Host; Multiplayer.NetGame.isClient = !Multiplayer.NetGame.isServer;
    }
    public static void Inject(ulong from, ulong to, byte[] bytes, int channel = 2) => Queue.Add(new Packet { From = from, To = to, Bytes = bytes, Channel = channel });
}
