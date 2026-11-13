// Compile with the real ModChannel, ModNetwork and BodyScaleSync. Only the game/Steam boundary is substituted.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using HffMod.Interop;
using Multiplayer;
using Steamworks;
using UnityEngine;
using YxModDll.Mod;
using YxModDll.Patches;

internal static class BodyScaleTests
{
    private static int checks;
    private const ulong Local = 10, Remote = 20, Observer = 30, Old = 40;
    private const ModCaps Caps = ModCaps.YxMessages;
    private static uint LocalSession => (uint)typeof(ModChannel).GetField("session", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
    private static void Check(bool condition, string name) { if (!condition) throw new Exception(name); checks++; Console.WriteLine("PASS " + name); }
    private static NetHost Host(ulong id, uint hostId)
    {
        var host = new NetHost { hostId = hostId };
        AddPlayer(host, id, 0); return host;
    }
    private static NetPlayer AddPlayer(NetHost host, ulong id, uint coop)
    {
        var player = new NetPlayer { host = host, skinUserId = id.ToString(), localCoopIndex = coop };
        player.human = new Human { player = player }; host.players.Add(player); return player;
    }
    private static void Queue(ulong id, byte command, byte[] args) => SteamNetworking.Inbox.Enqueue(new Packet { Id = id, Data = ModWire.Pack(id.ToString(), command, args) });
    private static void Hello(ulong id, ModCaps caps, string mod = "YxMod")
    {
        Queue(id, ModWire.Hello, ModWire.Description(mod, "test", caps, (uint)id + 100)); ModChannel.Tick();
    }
    private static void Receive(ulong id, uint coop, string text, uint? receiverSession = null, uint? senderSession = null, string nick = BodyScaleSync.Nick, uint? targetId = null)
    {
        text = (targetId ?? ModChannel.FindHost(id).hostId).ToString(CultureInfo.InvariantCulture) + ";" + text;
        Queue(id, ModWire.YxMessage, ModWire.Join(ModWire.UInt(senderSession ?? ((uint)id + 100)),
            ModWire.UInt(receiverSession ?? LocalSession), ModWire.Message(coop, nick, text)));
        ModChannel.Tick();
    }
    private static List<Packet> BodyPackets() => SteamNetworking.Sent.Where(p => {
        byte command; byte[] args; ModWire.Unpack(p.Data, p.Data.Length, Local, out command, out args);
        return command == ModWire.YxMessage;
    }).ToList();
    public static void Main()
    {
        var game = NetGame.instance = new NetGame();
        game.local = Host(Local, 2); game.server = Host(1, 1);
        var remote = Host(Remote, 3); var observer = Host(Observer, 4); var old = Host(Old, 5);
        var coop = AddPlayer(remote, Remote, 1);
        game.players.AddRange(new[] { game.local, game.server, remote, observer, old }.SelectMany(h => h.players));
        var network = new ModNetwork(); typeof(ModNetwork).GetMethod("Awake", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(network, null);
        ModChannel.Tick(); Hello(Remote, Caps); Hello(Observer, Caps); Hello(Old, ModCaps.YxMessages); Hello(60, Caps, "HumanMod");
        Check(ModChannel.Get(Remote).Supports(Caps) && !ModChannel.Get(1).Negotiated, "YxMod clients handshake with vanilla host absent from Mod network");
        SteamNetworking.Sent.Clear();
        var local = game.local.players[0].human;
        UI_WanJia.SetHumanScaleByPart(local, 1.7f, 1.1f, 1.2f, 1.3f, 0.7f, 0.8f, 1.4f);
        CultureInfo.CurrentCulture = new CultureInfo("de-DE");
        BodyScaleSync.Publish(local);
        var packets = BodyPackets();
        Check(packets.Count == 3 && packets.All(p => p.Id == Remote || p.Id == Observer || p.Id == Old), "all identified YxMod peers receive state without feature flags; vanilla and HumanMod excluded");
        byte command; byte[] wire, body;
        ModWire.Unpack(packets[0].Data, packets[0].Data.Length, Local, out command, out wire);
        body = wire.Skip(8).ToArray(); uint from; string nick, text;
        Check(ModWire.ReadUInt(wire, 0) == LocalSession && ModWire.ReadUInt(wire, 4) == 120, "outgoing body state retains both P2P sessions");
        Check(ModWire.ReadMessage(body, out from, out nick, out text) && from == 0 && nick == "[YxMod][scale]" && text == "2;1.7|1.1|1.2|1.3|0.7|0.8|1.4", "original scale nickname and hostId;seven-values payload retained independently of locale");
        text = text.Split(';')[1];
        Receive(Remote, 1, text);
        Check(coop.human.Ext.scaleHead == 1.7f && coop.human.Ext.scaleRightLeg == 0.8f && coop.human.Ext.scaleBall == 1.4f, "peer message reaches body-scale handler without Mod host");
        Check(remote.players[0].human.Ext.scaleHead == 1 && observer.players[0].human.Ext.scaleHead == 1 && local.Ext.scaleHead == 1.7f, "sender ownership and coop index isolate affected role");
        Receive(Remote, 999, text); Check(observer.players[0].human.Ext.scaleHead == 1, "unknown target cannot change another connection");
        int applied = UI_WanJia.Applied;
        Receive(Remote, 1, text, targetId: observer.hostId);
        Check(UI_WanJia.Applied == applied, "direct scale payload cannot target a different Steam sender's hostId");
        foreach (string invalid in new[] { "NaN|1|1|1|1|1|1", "Infinity|1|1|1|1|1|1", "0.09|1|1|1|1|1|1", "5.01|1|1|1|1|1|1", "1|1", "1,7|1|1|1|1|1|1", new string('1', 193) }) Receive(Remote, 1, invalid);
        Check(UI_WanJia.Applied == applied, "malformed, non-finite, locale-dependent and out-of-range scales rejected");
        Receive(Remote, 1, "0.1|5|1|1|1|1|1"); Check(coop.human.Ext.scaleHead == 0.1f && coop.human.Ext.scaleTorso == 5, "UI range boundaries accepted");
        applied = UI_WanJia.Applied;
        Receive(Remote, 1, text, LocalSession + 1); Receive(Remote, 1, text, senderSession: 999);
        Check(UI_WanJia.Applied == applied, "packets from stale sender or receiver sessions rejected");
        Receive(Old, 0, text); Check(old.players[0].human.Ext.scaleHead == 1.7f, "identified YxMod sender accepted without a body-scale capability flag");
        Receive(Remote, 0, text, nick: "[YxMod][csz]"); Check(remote.players[0].human.Ext.scaleHead == 1 && Chat.Deliveries == 0, "other Yx messages still require the host");
        coop.human = null; Receive(Remote, 1, text); coop.human = new Human { player = coop };
        Receive(Remote, 1, text); Check(coop.human.Ext.scaleHead == 1.7f, "periodic state can apply after role creation or rebuild");
        Receive(Remote, 1, "1|1|1|1|1|1|1"); Check(coop.human.Ext.scaleHead == 1 && coop.human.Ext.scaleRightLeg == 1, "reset restores remote default scale");
        SteamNetworking.Sent.Clear(); BodyScaleSync.Reset(); BodyScaleSync.Tick(); int sent = BodyPackets().Count;
        Time.realtimeSinceStartup += 1; BodyScaleSync.Tick(); Check(BodyPackets().Count == sent, "periodic resend is bounded to two seconds");
        Time.realtimeSinceStartup += 1; BodyScaleSync.Tick(); Check(BodyPackets().Count == sent + 3, "non-default state is resent for late player creation");
        UI_WanJia.SetHumanScaleByPart(local, 1, 1, 1, 1, 1, 1, 1); BodyScaleSync.Publish(local);
        sent = BodyPackets().Count; Time.realtimeSinceStartup += 2; BodyScaleSync.Tick(); Check(BodyPackets().Count == sent, "unchanged default state is silent after explicit reset");
        SteamMatchmaking.Members.Add(50); Time.realtimeSinceStartup += 1; ModChannel.Tick(); Hello(50, Caps);
        SteamNetworking.Sent.Clear(); BodyScaleSync.Tick(); Check(BodyPackets().Any(p => p.Id == 50), "late YxMod peer receives current local state after handshake");
        YxMod.YxModServer = true; SteamNetworking.Sent.Clear(); applied = UI_WanJia.Applied;
        BodyScaleSync.Publish(local); Receive(Remote, 1, text);
        Check(BodyPackets().Count == 0 && UI_WanJia.Applied == applied, "YxMod host keeps authority over send and receive paths");
        YxMod.YxModServer = false; Hello(1, ModCaps.Controls, "HumanMod"); SteamNetworking.Sent.Clear(); applied = UI_WanJia.Applied;
        BodyScaleSync.Publish(local); Receive(Remote, 1, text);
        Check(BodyPackets().Count == 0 && UI_WanJia.Applied == applied, "HumanMod host keeps existing head-scale compatibility path");
        NetGame.isClient = false; NetGame.isServer = true; Receive(Remote, 1, text);
        Check(UI_WanJia.Applied == applied, "host does not accept direct visual-only body requests");
        typeof(ModNetwork).GetMethod("OnDestroy", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(network, null);
        Console.WriteLine("Passed " + checks + " body-scale integration checks.");
    }
}

public sealed class Packet { public ulong Id; public byte[] Data; }
namespace UnityEngine
{
    public class MonoBehaviour { }
    public static class Time { public static float realtimeSinceStartup = 10; }
    public static class Debug { public static void LogWarning(string text) { throw new Exception(text); } }
    public static class GUILayout { public static void BeginHorizontal() { } public static void EndHorizontal() { } }
}
public sealed class Human { public NetPlayer player; public object ragdoll = new object(); public HumanStateExt Ext = new HumanStateExt(); }
namespace YxModDll.Patches
{
    public sealed class HumanStateExt { public float scaleHead = 1, scaleTorso = 1, scaleLeftArm = 1, scaleRightArm = 1, scaleLeftLeg = 1, scaleRightLeg = 1, scaleBall = 1; public bool wutiguajian, isClient; }
    public static class Extensions { public static HumanStateExt GetExt(this Human human) => human.Ext; }
}
namespace YxModDll.Mod
{
    public static class YxMod { public static float BanBenHao = 1; public static bool YxModServer; }
    public static class SkinSync { public enum HostMod { YxMod } public static HostMod ServerMod; public static void SetModCapability(bool mod, bool relay) { } }
    public static class Chat
    {
        public static int Deliveries;
        public static void TiShi(NetHost host, string text) { }
        public static void OnReceiveChatServer(NetHost host, NetStream stream) { Deliveries++; }
        public static void OnReceiveChatClient(NetStream stream) { Deliveries++; }
    }
    public static class UI { public static void Label(string text, object style) { } public static object SetLabelStyle_JuZhong() => null; public static void CreatAnNiu(string text, bool state, Action action) { } }
    public static class UI_WanJia
    {
        public static int Applied;
        public static void SetHumanScaleByPart(Human human, float? head = null, float? torso = null, float? leftArm = null, float? rightArm = null, float? leftLeg = null, float? rightLeg = null, float? ball = null)
        {
            Applied++; var e = human.Ext;
            e.scaleHead = head ?? e.scaleHead; e.scaleTorso = torso ?? e.scaleTorso; e.scaleLeftArm = leftArm ?? e.scaleLeftArm;
            e.scaleRightArm = rightArm ?? e.scaleRightArm; e.scaleLeftLeg = leftLeg ?? e.scaleLeftLeg; e.scaleRightLeg = rightLeg ?? e.scaleRightLeg; e.scaleBall = ball ?? e.scaleBall;
        }
    }
}
namespace Multiplayer
{
    public class NetHost { public List<NetPlayer> players = new List<NetPlayer>(); public uint hostId; public bool isReady = true; }
    public class NetPlayer { public NetHost host; public Human human; public string skinUserId; public uint localCoopIndex; public bool isLocalPlayer; }
    public sealed class NetTransportSteam { public CSteamID lobbyID = new CSteamID(99); }
    public enum NetMsgId { Chat }
    public class NetStream { public void WriteNetId(uint value) { } public void Write(string text) { } public void Seek(int at) { } public void Release() { } }
    public class NetGame
    {
        public static NetGame instance; public static bool isClient = true, isServer, isNetStarted = true;
        public object transport = new NetTransportSteam(); public NetHost local, server;
        public List<NetPlayer> players = new List<NetPlayer>();
        public static NetStream BeginMessage(NetMsgId id) => new NetStream();
    }
}
namespace Steamworks
{
    public struct CSteamID { public ulong m_SteamID; public CSteamID(ulong id) { m_SteamID = id; } }
    public enum EP2PSend { k_EP2PSendReliable, k_EP2PSendUnreliableNoDelay }
    public static class SteamMatchmaking
    {
        public static List<ulong> Members = new List<ulong> { 1, 10, 20, 30, 40, 60 };
        public static CSteamID GetLobbyOwner(CSteamID lobby) => new CSteamID(1);
        public static void SetLobbyMemberData(CSteamID lobby, string key, string value) { }
        public static string GetLobbyMemberData(CSteamID lobby, CSteamID member, string key) => member.m_SteamID == 1 ? "" : "1";
        public static int GetNumLobbyMembers(CSteamID lobby) => Members.Count;
        public static CSteamID GetLobbyMemberByIndex(CSteamID lobby, int index) => new CSteamID(Members[index]);
    }
    public static class SteamNetworking
    {
        public static Queue<Packet> Inbox = new Queue<Packet>(); public static List<Packet> Sent = new List<Packet>();
        public static bool CloseP2PChannelWithUser(CSteamID id, int channel) => true;
        public static bool IsP2PPacketAvailable(out uint size, int channel) { size = Inbox.Count == 0 ? 0 : (uint)Inbox.Peek().Data.Length; return size > 0; }
        public static bool ReadP2PPacket(byte[] output, uint capacity, out uint size, out CSteamID sender, int channel)
        {
            var packet = Inbox.Dequeue(); size = (uint)packet.Data.Length; sender = new CSteamID(packet.Id); Array.Copy(packet.Data, output, size); return true;
        }
        public static bool SendP2PPacket(CSteamID id, byte[] packet, uint size, EP2PSend mode, int channel)
        {
            Sent.Add(new Packet { Id = id.m_SteamID, Data = packet.ToArray() }); return true;
        }
    }
}
