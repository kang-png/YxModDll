using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.IO;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using HarmonyLib;
using HumanAPI;
using Multiplayer;
using UnityEngine;
using YxModDll.Mod;

// 对生产 SkinSync 执行可控延迟、原版房主/普通客机和网络应答；不靠即时回包掩盖时序问题。
static class SkinSyncTests
{
    static int checks;
    static NetGame game;
    static RagdollPresetMetadata oldSkin, newSkin;
    static void Check(bool value, string name) { checks++; if (!value) throw new Exception(name); }
    static bool Equal(byte[] a, byte[] b) => a.SequenceEqual(b);
    static NetPlayer Player(NetHost owner, uint slot, string user, RagdollPresetMetadata skin, bool local = false)
    {
        var player = new NetPlayer { host = owner, localCoopIndex = slot, skinUserId = user,
            skin = skin, skinCRC = skin?.GetCRC(), isLocalPlayer = local };
        owner.players.Add(player); game.players.Add(player); return player;
    }
    static NetPlayer Begin(bool server = false, uint slot = 7)
    {
        SkinSync.Reset(); Time.realtimeSinceStartup = 0; Options.parental = 0;
        Chat.messages.Clear(); Chat.protocol.Clear(); Debug.errors.Clear(); NetStream.created = NetStream.released = 0;
        game = NetGame.instance = new NetGame();
        NetGame.isClient = !server; NetGame.isServer = server; NetGame.isLocal = false;
        game.local = new NetHost { hostId = 20, isReady = true };
        game.server = server ? game.local : new NetHost { hostId = 10, isReady = true };
        oldSkin = new RagdollPresetMetadata(new byte[] { 1, 2, 3 });
        newSkin = new RagdollPresetMetadata(new byte[] { 4, 5, 6 });
        NetPlayer.original = oldSkin;
        return Player(game.local, slot, "local-user", oldSkin, true);
    }
    static void Tick(float time) { Time.realtimeSinceStartup = time; SkinSync.Tick(); }
    static NetStream Upload(NetPlayer target, RagdollPresetMetadata skin)
    {
        var stream = new NetStream(); stream.WriteNetId(target.localCoopIndex);
        stream.Write(target.skinUserId); stream.WriteArray(skin.GetSerialized(), 32); return stream;
    }
    static NetPlayer AckAdd()
    {
        NetPlayer player = NetPlayer.SpawnPlayer(1, game.local, true, "local-user", game.addIndex, game.addCRC);
        game.local.players.Add(player); game.players.Add(player);
        SkinSync.Tick(); return player;
    }

    static void Detection()
    {
        Begin();
        SkinSync.ObserveServerChat(30, "<size=1>hm_hi</size>", "");
        SkinSync.ObserveServerChat(30, "<size=1>hm_ok</size>", "");
        SkinSync.ObserveServerChat(10, "玩家", "<size=1>hm_ok</size>");
        Check(!SkinSync.ServerSupportsRelay, "other client and message body cannot identify the host");
        SkinSync.ObserveServerChat(10, "<size=1>hm_ok</size>", "");
        Check(!SkinSync.ServerSupportsRelay && SkinSync.ServerMod == SkinSync.HostMod.Unknown, "retired HumanMod chat reply cannot identify the host or grant relay capability");
        SkinSync.SetModCapability(false, true);
        Check(SkinSync.ServerSupportsRelay && SkinSync.ServerMod == SkinSync.HostMod.HumanMod, "new channel capability identifies HumanMod relay");
        SkinSync.Reset();
        SkinSync.ObserveServerChat(20, "[YxMod]", "");
        Check(SkinSync.ServerMod == SkinSync.HostMod.YxMod && !SkinSync.ServerSupportsRelay, "legacy Yx beacon alone does not claim a missing relay");
        SkinSync.ObserveServerChat(30, SkinSync.CapabilityNick, "1");
        SkinSync.ObserveServerChat(20, SkinSync.CapabilityNick, "0");
        Check(!SkinSync.ServerSupportsRelay, "wrong recipient or unsupported capability ignored");
        SkinSync.ObserveServerChat(20, SkinSync.CapabilityNick, "1");
        Check(SkinSync.ServerSupportsRelay, "Yx recipient-addressed capability recognized");
        SkinSync.Reset();
        Check(!SkinSync.ServerSupportsRelay && SkinSync.ServerMod == SkinSync.HostMod.Unknown, "room exit clears host fingerprint");
    }

    static void DirectChanges()
    {
        foreach (string protocol in new[] { "YxMod", "HumanMod" })
        {
            NetPlayer player = Begin(); NetPlayer clone = Player(game.local, 9, "local-user", oldSkin, true);
            if (protocol == "YxMod") SkinSync.ObserveServerChat(20, SkinSync.CapabilityNick, "1");
            else SkinSync.SetModCapability(false, true);
            SkinSync.ChangeLocal(player, newSkin);
            Check(!SkinSync.Busy && game.removes == 0 && game.adds == 0, "supported host changes skin without replacing a body");
            Check(game.local.players.Contains(clone) && clone.applies == 0, "direct change preserves other co-op player");
            Check(player.applies == 1 && Equal(player.skinCRC, newSkin.GetCRC()), "direct local skin and CRC agree");
            Check(game.sent.Count == 1 && game.sent[0].target == null, "one full upload sent to host");
            Check((uint)game.sent[0].fields[0] == 7 && Equal((byte[])game.sent[0].fields[2], newSkin.GetSerialized()), "real co-op slot and selected bytes sent");
            Check(ReferenceEquals(SkinSync.GetLocalSkin(7), newSkin) && ReferenceEquals(SkinSync.GetLocalSkin(9), oldSkin), "later skin requests use the correct slot override");
            Check(NetStream.created == NetStream.released, "direct send releases stream");
            SkinSync.ChangeLocal(player, oldSkin);
            Check(!SkinSync.Busy && game.removes == 0 && game.sent.Count == 2 && player.applies == 2,
                protocol + " reuses the recorded entry handshake for subsequent changes");
            Check(Chat.protocol.Count == 0, protocol + " skin changes never send chat protocol messages");
        }
        NetPlayer waiting = Begin(); SkinSync.ChangeLocal(waiting, newSkin);
        SkinSync.SetModCapability(false, true); Tick(0.1f);
        Check(SkinSync.Busy && game.removes == 1 && waiting.applies == 0 && game.sent.Count == 0,
            "late entry handshake cannot switch paths after removal starts");
        game.local.players.Remove(waiting); game.players.Remove(waiting); Tick(0.2f);
        NetPlayer replacement = AckAdd(); SkinSync.ChangeLocal(replacement, oldSkin);
        Check(!SkinSync.Busy && game.removes == 1 && replacement.applies == 1 && Chat.protocol.Count == 0,
            "late entry capability is reused by the next skin change without another handshake");
        NetPlayer unsupported = Begin(); SkinSync.SetModCapability(false, false); SkinSync.ChangeLocal(unsupported, newSkin);
        Check(SkinSync.Busy && game.removes == 1 && game.sent.Count == 0 && Chat.protocol.Count == 0,
            "recognized HumanMod without SkinRelay immediately uses the compatibility path");
        NetPlayer host = Begin(true); var peer = new NetHost { isReady = true }; game.readyclients.Add(peer);
        SkinSync.ChangeLocal(host, newSkin);
        Check(game.removes == 0 && game.sent.Count == 1 && game.sent[0].target == peer, "host own change uses direct broadcast");
        Check(Equal(host.skinCRC, newSkin.GetCRC()), "host own late-join CRC updated");
    }

    static void VanillaTiming()
    {
        NetPlayer player = Begin(); NetPlayer other = Player(game.local, 9, "local-user", oldSkin, true);
        SkinSync.ChangeLocal(player, newSkin);
        Check(SkinSync.Busy && game.removes == 1 && Chat.protocol.Count == 0, "unknown host immediately uses compatibility without a chat probe");
        SkinSync.ChangeLocal(player, oldSkin);
        Check(Chat.protocol.Count == 0 && game.removes == 1, "repeat click sends neither a handshake nor another removal");
        Check(game.removes == 1 && game.removed == player && game.adds == 0, "vanilla fallback removes only selected player and waits for acknowledgement");
        Tick(2); Check(game.adds == 0 && game.local.players.Contains(other), "delayed remove cannot create a duplicate or remove other clones");
        game.local.players.Remove(player); game.players.Remove(player); Tick(2.1f);
        Check(game.adds == 1 && game.addIndex == 7, "replacement keeps exact original co-op slot");
        Check(Equal(game.addCRC, newSkin.GetCRC()), "AddPlayer advertises selected skin CRC");
        Check(ReferenceEquals(NetPlayer.original, oldSkin) && ReferenceEquals(SkinSync.GetLocalSkin(7), newSkin), "selection survives independently of original/default skin path");
        Tick(3); Check(game.adds == 1 && SkinSync.Busy, "asynchronous AddPlayer is not reported complete prematurely");
        NetPlayer replacement = AckAdd();
        Check(!SkinSync.Busy && ReferenceEquals(replacement.skin, newSkin), "spawn response and late RequestSkin both resolve selected preset");
        Check(Equal(SkinSync.GetLocalSkin(7).GetSerialized(), game.addSkinBytes), "CRC advertisement and later full skin response match");
        game.RequestSkin(7);
        Check(Equal((byte[])game.sent.Last().fields[2], newSkin.GetSerialized()), "real patched delayed RequestSkin entry sends selected bytes");
        Check(Chat.messages.Last().StartsWith("已换肤"), "success is announced only after replacement exists");
        Check(Chat.protocol.Count == 0, "compatibility change and later skin requests never send a chat handshake");
        game.Exit();
        Check(ReferenceEquals(SkinSync.GetLocalSkin(7), oldSkin), "next room uses normal skin rather than stale override");

        player = Begin(); SkinSync.ChangeLocal(player, newSkin); Tick(12);
        Check(!SkinSync.Busy && game.adds == 0 && Chat.messages.Last().Contains("未确认移除"), "remove timeout stops before adding another player");
        player = Begin(); SkinSync.ChangeLocal(player, newSkin); game.local.players.Remove(player); Tick(2); Tick(13);
        Check(!SkinSync.Busy && game.adds == 1 && Chat.messages.Last().Contains("未获房主确认"), "add timeout is explicit and does not retry spawning");
        Check(ReferenceEquals(SkinSync.GetLocalSkin(7), newSkin), "late spawn/skin response still has the advertised preset after timeout");
        Begin(); SkinSync.CreateClone(newSkin);
        Check(SkinSync.Busy && game.adds == 1 && game.addIndex == 0 && game.removes == 0, "clone reserves an unused slot and waits for server");
        Check(ReferenceEquals(AckAdd().skin, newSkin) && !SkinSync.Busy, "clone asynchronous reply retains its skin");
    }

    static void ServerRelay()
    {
        Begin(true);
        var owner = new NetHost { hostId = 30, isReady = true };
        var plainClient = new NetHost { hostId = 40, isReady = true };
        var another = new NetHost { hostId = 50, isReady = true };
        var notReady = new NetHost { hostId = 60, isReady = false };
        game.readyclients.AddRange(new[] { game.local, owner, plainClient, another, notReady });
        NetPlayer remote = Player(owner, 3, "remote-user", oldSkin);
        remote.skinQueue.Enqueue(plainClient); remote.skinQueue.Enqueue(plainClient);
        game.DeliverSkin(owner, Upload(remote, newSkin));
        Check(game.originalReceives == 0, "real Harmony network prefix consumes skin before original queue-only handler");
        Check(remote.applies == 1 && remote.receives == 1 && Equal(remote.skinCRC, newSkin.GetCRC()), "host applies change and updates late-join CRC");
        Check(game.sent.Count == 2 && game.sent.Any(x => x.target == plainClient) && game.sent.Any(x => x.target == another), "changed skin relayed to all ready peers, including unmodified clients");
        Check(game.sent.All(x => (uint)x.fields[0] == 3), "relay preserves actual nonzero co-op slot");
        Check(remote.skinQueue.Count == 0 && NetStream.created == NetStream.released, "queue drained, duplicate targets deduplicated and one broadcast stream released");
        Check(NetStream.created == 1, "full payload encoded once for broadcast");
        Check(!Equal(oldSkin.GetCRC(), remote.skinCRC) && Equal(remote.skin.GetSerialized(), newSkin.GetSerialized()), "late join rejects old cache and host has matching new bytes");
        game.sent.Clear(); remote.skinQueue.Enqueue(plainClient);
        SkinSync.ReceiveFromClient(owner, Upload(remote, newSkin));
        Check(remote.applies == 1 && remote.receives == 1, "identical retransmission does not rebuild the model");
        Check(game.sent.Count == 1 && game.sent[0].target == plainClient, "identical retransmission only serves queued requesters");
        game.sent.Clear(); SkinSync.ReceiveFromClient(owner, Upload(remote, newSkin));
        Check(game.sent.Count == 0, "identical skin without pending requests sends no full payload");
        SkinSync.ReceiveFromClient(plainClient, Upload(remote, oldSkin));
        Check(remote.applies == 1 && game.sent.Count == 0, "sender cannot overwrite another host's skin");
        remote.skin = null; remote.skinCRC = newSkin.GetCRC(); remote.skinQueue.Enqueue(another);
        SkinSync.ReceiveFromClient(owner, Upload(remote, newSkin));
        Check(remote.applies == 2 && game.sent.Count == 1 && game.sent[0].target == another, "initial missing skin only forwarded to requesters");
        SkinSync.ApplyAndSend(remote, oldSkin);
        Check(Equal(remote.skinCRC, oldSkin.GetCRC()) && game.sent.Any(x => x.target == owner), "host override updates CRC and includes skin owner");
        NetPlayer local = game.local.players[0]; local.skin = newSkin; SkinSync.RememberReceivedSkin(local);
        Check(ReferenceEquals(SkinSync.GetLocalSkin(local.localCoopIndex), newSkin), "host-issued override remains available to future owner requests");
    }

    static void PatchBoundaries()
    {
        Begin(true);
        MethodInfo receive = typeof(SkinSyncPatches).GetMethod("Receive", BindingFlags.NonPublic | BindingFlags.Static);
        var owner = new NetHost { isReady = true };
        var normal = new NetStream(); normal.fields.Add(NetMsgId.Chat);
        Check((bool)receive.Invoke(null, new object[] { owner, normal }) && normal.position == 0, "non-skin network messages keep their original cursor");
        var bad = new NetStream(); bad.fields.Add(NetMsgId.SendSkin); bad.fields.Add(99u); bad.fields.Add("missing");
        Check(!(bool)receive.Invoke(null, new object[] { owner, bad }), "consumed skin message never falls through into original parser");
        var original = typeof(NetPlayer).GetMethod("GetLocalSkin");
        foreach (string name in new[] { "Add", "Spawn", "Request" })
        {
            var il = new[] { new CodeInstruction(OpCodes.Call, original), new CodeInstruction(OpCodes.Ret) };
            var method = typeof(SkinSyncPatches).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static);
            var output = ((IEnumerable<CodeInstruction>)method.Invoke(null, new object[] { il })).ToArray();
            Check(((MethodInfo)output[0].operand).DeclaringType == typeof(SkinSync), name + " replaces actual skin read rather than relying on an inlined getter");
            bool rejected = false;
            try { ((IEnumerable<CodeInstruction>)method.Invoke(null, new object[] { new[] { new CodeInstruction(OpCodes.Ret) } })).ToArray(); }
            catch (InvalidOperationException) { rejected = true; }
            Check(rejected, name + " rejects an incompatible game method");
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static int Run()
    {
        try
        {
            Harmony.CreateAndPatchAll(typeof(SkinSyncPatches), "yxmod.skin-sync.regression");
            Check(Harmony.GetPatchInfo(typeof(NetGame).GetMethod("AddLocalPlayer")).Transpilers.Count == 1, "actual Harmony registered AddPlayer transpiler");
            Detection(); DirectChanges(); VanillaTiming(); ServerRelay(); PatchBoundaries();
            Check(Debug.errors.Count == 0, "no unexpected patch or runtime errors");
            Console.WriteLine("PASS: " + checks + " skin sync checks (real Harmony patches; delayed vanilla replies, Yx/HumanMod detection, relay, CRC, slots and cleanup)");
            return 0;
        }
        catch (Exception error) { Console.Error.WriteLine(error); return 1; }
    }

    static int Main(string[] args)
    {
        string root = args[0];
        string[] libraries = {
            "packages/HarmonyX.2.9.0/lib/net45", "packages/MonoMod.RuntimeDetour.22.1.29.1/lib/net452",
            "packages/MonoMod.Utils.22.1.29.1/lib/net452", "packages/Mono.Cecil.0.11.4/lib/net40"
        };
        AppDomain.CurrentDomain.AssemblyResolve += (sender, request) => {
            string name = new AssemblyName(request.Name).Name + ".dll";
            foreach (string library in libraries)
            { string path = Path.Combine(root, library, name); if (File.Exists(path)) return Assembly.LoadFrom(path); }
            return null;
        };
        return Run();
    }
}

namespace UnityEngine
{
    static class Time { public static float realtimeSinceStartup; }
    static class Debug { public static List<string> errors = new List<string>(); public static void LogError(string text) { errors.Add(text); } }
}
static class Options { public static int parental; }
namespace HumanAPI
{
    class RagdollPresetMetadata
    {
        readonly byte[] bytes;
        public string title = "skin";
        public RagdollPresetMetadata(byte[] data) { bytes = data; }
        public byte[] GetSerialized() => bytes;
        public byte[] GetCRC() { using (var md5 = MD5.Create()) return md5.ComputeHash(bytes); }
        public void ClearCustomisation() { }
    }
}
namespace Multiplayer
{
    enum NetMsgId { Chat, SendSkin }
    class NetHost { public uint hostId; public bool isReady; public List<NetPlayer> players = new List<NetPlayer>(); }
    class NetStream
    {
        public static int created, released;
        public List<object> fields = new List<object>(); public int position;
        public NetMsgId ReadMsgId() => (NetMsgId)fields[position++];
        public void Seek(int value) { position = value; }
        public uint ReadNetId() => (uint)fields[position++];
        public string ReadString() => (string)fields[position++];
        public byte[] ReadArray(int bits) => (byte[])fields[position++];
        public void WriteNetId(uint value) { fields.Add(value); }
        public void Write(string value) { fields.Add(value); }
        public void WriteArray(byte[] value, int bits) { fields.Add(value); }
        public void Release() { released++; }
    }
    class Sent { public NetHost target; public List<object> fields; }
    class NetGame
    {
        public static NetGame instance; public static bool isClient, isServer, isLocal;
        public NetHost local, server; public List<NetPlayer> players = new List<NetPlayer>();
        public List<NetHost> readyclients = new List<NetHost>(); public List<Sent> sent = new List<Sent>();
        public int adds, removes, originalReceives; public uint addIndex; public byte[] addCRC, addSkinBytes; public NetPlayer removed;
        public static NetStream BeginMessage(NetMsgId kind) { NetStream.created++; return new NetStream(); }
        public void SendReliable(NetHost target, NetStream stream) { sent.Add(new Sent { target = target, fields = stream.fields.ToList() }); }
        public void SendReliableToServer(NetStream stream) { SendReliable(null, stream); }
        public void RemoveLocalPlayer(NetPlayer player) { removes++; removed = player; }
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void AddLocalPlayer(uint index) { adds++; addIndex = index; addCRC = NetPlayer.GetLocalSkin(index).GetCRC(); addSkinBytes = NetPlayer.GetLocalSkin(index).GetSerialized(); }
        [MethodImpl(MethodImplOptions.NoInlining)]
        void OnRequestSkinClient(uint index)
        {
            NetStream stream = BeginMessage(NetMsgId.SendSkin);
            try { stream.WriteNetId(index); stream.Write("local-user"); stream.WriteArray(NetPlayer.GetLocalSkin(index).GetSerialized(), 32); SendReliableToServer(stream); }
            finally { stream.Release(); }
        }
        public void RequestSkin(uint index) { OnRequestSkinClient(index); }
        [MethodImpl(MethodImplOptions.NoInlining)]
        void DestroyEverything() { }
        public void Exit() { DestroyEverything(); }
        [MethodImpl(MethodImplOptions.NoInlining)]
        void OnServerReceive(NetHost client, NetStream stream) { originalReceives++; }
        public void DeliverSkin(NetHost client, NetStream body)
        {
            var packet = new NetStream(); packet.fields.Add(NetMsgId.SendSkin); packet.fields.AddRange(body.fields);
            OnServerReceive(client, packet);
        }
    }
    class NetPlayer
    {
        public static RagdollPresetMetadata original;
        public NetHost host; public uint localCoopIndex; public string skinUserId; public bool isLocalPlayer;
        public RagdollPresetMetadata skin; public byte[] skinCRC; public Queue<NetHost> skinQueue = new Queue<NetHost>();
        public int applies, receives; public CameraController cameraController = new CameraController();
        public static RagdollPresetMetadata GetLocalSkin(uint index) => original;
        public void ApplyPreset(RagdollPresetMetadata preset, bool bake, bool baseTexture) { applies++; }
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void ApplySkin(byte[] bytes) { receives++; skin = new RagdollPresetMetadata(bytes); }
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static NetPlayer SpawnPlayer(uint id, NetHost host, bool isLocal, string user, uint index, byte[] crc)
        {
            return new NetPlayer { host = host, isLocalPlayer = isLocal, localCoopIndex = index, skinUserId = user,
                skin = isLocal ? GetLocalSkin(index) : null, skinCRC = crc };
        }
    }
    class CameraController { public GameCam gameCam = new GameCam(); }
    class GameCam { public CameraObject gameObject = new CameraObject(); }
    class CameraObject { public void SetActive(bool value) { } }
}
namespace YxModDll.Mod
{
    static class Chat
    {
        public static List<string> messages = new List<string>(), protocol = new List<string>();
        public static void TiShi(NetHost target, string message) { messages.Add(message); }
        public static void SendYxModMsgClient(string nick, string message) { protocol.Add(nick); }
    }
}
