// Shared source for YxMod and HumanMod. Business traffic requires the current P2P handshake.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text;
using Multiplayer;
using Steamworks;
using UnityEngine;

namespace HffMod.Interop
{
    [Flags]
    public enum ModCaps : uint { None = 0, Pets = 1, YxMessages = 4, Controls = 8, HeadScale = 16, Ping = 32, SkinRelay = 64, EmoteWheel = 128, FavoritePose = 256 }

    [Obfuscation(Exclude = true, ApplyToMembers = true)]
    public static class ModWire
    {
        public const int Channel = 2, MaxPacket = 65536;
        public const string DiscoveryKey = "hff_mod_p2p", DiscoveryValue = "1";
        public const byte Version = 1, Hello = 0x80, HelloAck = 0x81, Ping = 0x82, Pong = 0x83, YxMessage = 0x90, PlayEmote = 0x91;
        // 对齐 Gitee haoren-1/testdify e9f31f9：0x01~0x0F 共用=宠物族；0x11~0x1F 共用=TP/NTP/QD；
        // 0x20~0x2F HumanMod 独占（MOUNT/SHIFT/HS；0x21 原 Y9 已退役并保留）；0x80~0x83 共用握手；
        // 0x90~0xEF YxMod 独占。0x10 空置；PetMood/PetAnim 和 SavePoint 仅登记编号，未接入业务。
        public const byte PetEmote = 0x01, PetState = 0x02, PetMood = 0x03, PetAnim = 0x04;
        public const byte Teleport = 0x11, Levitate = 0x12, SavePoint = 0x13;
        public const byte Mount = 0x20, Freeze = 0x21, Sprint = 0x22, HeadScale = 0x23;
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
        public static byte[] Pack(string owner, byte command, byte[] args)
        {
            ulong id;
            if (!ulong.TryParse(owner, out id) || id == 0 || owner != id.ToString(CultureInfo.InvariantCulture)) throw new ArgumentException("Invalid skinUserId");
            return Join(new[] { Version }, Text(owner), new[] { command }, args);
        }
        public static bool Unpack(byte[] packet, int length, ulong sender, out byte command, out byte[] args)
        {
            command = 0; args = null;
            if (length < 4 || length > MaxPacket || length > packet.Length || packet[0] != Version) return false;
            int p = 1; string owner;
            if (!ReadText(packet, ref p, length, 24, out owner) || owner != sender.ToString(CultureInfo.InvariantCulture) || p >= length) return false;
            command = packet[p++]; args = new byte[length - p]; Array.Copy(packet, p, args, 0, args.Length); return true;
        }
        public static byte[] Text(string text)
        {
            byte[] value = Encoding.UTF8.GetBytes(text ?? "");
            if (value.Length > 255) throw new ArgumentException("Protocol string exceeds 255 UTF-8 bytes");
            byte[] result = new byte[value.Length + 1]; result[0] = (byte)value.Length; Array.Copy(value, 0, result, 1, value.Length); return result;
        }
        public static bool ReadText(byte[] bytes, ref int p, int end, int maxBytes, out string text)
        {
            text = null;
            if (p < 0 || p >= end || end > bytes.Length) return false;
            int n = bytes[p++]; if (n > maxBytes || n > end - p) return false;
            try { text = Utf8.GetString(bytes, p, n); } catch (DecoderFallbackException) { return false; }
            p += n; return true;
        }
        public static byte[] Join(params byte[][] parts)
        {
            int length = 0; foreach (byte[] part in parts) if (part != null) length = checked(length + part.Length);
            if (length > MaxPacket) throw new ArgumentException("Mod packet too large");
            byte[] result = new byte[length]; int p = 0;
            foreach (byte[] part in parts) if (part != null) { Array.Copy(part, 0, result, p, part.Length); p += part.Length; }
            return result;
        }
        public static byte[] UInt(uint value) => new[] { (byte)value, (byte)(value >> 8), (byte)(value >> 16), (byte)(value >> 24) };
        public static uint ReadUInt(byte[] b, int p) => (uint)(b[p] | b[p + 1] << 8 | b[p + 2] << 16 | b[p + 3] << 24);
        public static byte[] Description(string mod, string version, ModCaps caps, uint session) => Join(UInt(0x48464D50), new byte[] { 1 }, Text(mod), Text(version), UInt((uint)caps), UInt(session));
        public static bool ReadDescription(byte[] b, out string mod, out string version, out ModCaps caps, out uint session)
        {
            mod = version = null; caps = ModCaps.None; session = 0;
            if (b.Length < 15 || ReadUInt(b, 0) != 0x48464D50 || b[4] != 1) return false;
            int p = 5;
            if (!ReadText(b, ref p, b.Length, 24, out mod) || !ReadText(b, ref p, b.Length, 48, out version) || p + 8 != b.Length) return false;
            if (mod != "YxMod" && mod != "HumanMod") return false;
            caps = (ModCaps)ReadUInt(b, p); session = ReadUInt(b, p + 4); return session != 0;
        }
        // Existing Yx messages retain their semantics; only their transport changes.
        public static byte[] Message(uint from, string nick, string message)
        {
            byte[] n = Encoding.UTF8.GetBytes(nick ?? ""), m = Encoding.UTF8.GetBytes(message ?? "");
            if (n.Length > 1024 || m.Length > 60000) throw new ArgumentException("Yx message too large");
            return Join(UInt(from), new[] { (byte)n.Length, (byte)(n.Length >> 8) }, n, new[] { (byte)m.Length, (byte)(m.Length >> 8) }, m);
        }
        public static bool ReadMessage(byte[] b, out uint from, out string nick, out string message)
        {
            from = 0; nick = message = null;
            if (b.Length < 8) return false;
            int n = b[4] | b[5] << 8; if (n > 1024 || n > b.Length - 8) return false;
            int p = 6 + n, m = b[p] | b[p + 1] << 8; if (m != b.Length - p - 2) return false;
            try { nick = Utf8.GetString(b, 6, n); message = Utf8.GetString(b, p + 2, m); } catch (DecoderFallbackException) { return false; }
            from = ReadUInt(b, 0); return true;
        }
    }

    [Obfuscation(Exclude = true, ApplyToMembers = true)]
    public sealed class ModPeer
    {
        public readonly ulong Id;
        public string Mod = "", Version = "";
        public ModCaps Caps;
        public bool Negotiated;
        public uint Session;
        public long SentBytes, ReceivedBytes;
        public int SendFailures, ProbeTimeouts;
        public float Rtt = -1, Jitter;
        internal float PingAt, PendingAt;
        internal bool HelloSent;
        internal bool Declared;
        internal int MissCount;
        internal uint Sequence, Pending;
        internal ModPeer(ulong id) { Id = id; }
        public bool Supports(ModCaps caps) => Negotiated && (Caps & caps) == caps;
    }

    // Main-thread owner of channel 2. Game channels 0/1 keep their original readers.
    [Obfuscation(Exclude = true, ApplyToMembers = true)]
    public static class ModChannel
    {
        private static readonly Dictionary<ulong, ModPeer> peers = new Dictionary<ulong, ModPeer>();
        private static readonly HashSet<ulong> members = new HashSet<ulong>();
        private static readonly List<ulong> departed = new List<ulong>();
        private static readonly byte[] receive = new byte[ModWire.MaxPacket];
        private static NetGame game;
        private static ulong lobby, local;
        private static float membersAt;
        private static uint session;
        public static string LocalMod { get; private set; }
        public static string LocalVersion { get; private set; }
        public static ModCaps LocalCaps { get; private set; }
        public static event Action<ModPeer> Connected;
        public static event Action<ulong> Disconnected;
        public static event Action<ModPeer, byte, byte[]> Message;
        public static IEnumerable<ModPeer> Peers => peers.Values;
        public static ulong LocalId => local;
        public static int RejectedPackets { get; private set; }
        public static void Initialize(string mod, string version, ModCaps caps) { LocalMod = mod; LocalVersion = version; LocalCaps = caps; }
        public static ulong Owner(NetHost host)
        {
            ulong id;
            return host != null && host.players != null && host.players.Count > 0 && ulong.TryParse(host.players[0].skinUserId, out id) ? id : 0;
        }
        public static ulong ServerId
        {
            get { var steam = NetGame.instance != null ? NetGame.instance.transport as NetTransportSteam : null; return steam != null ? SteamMatchmaking.GetLobbyOwner(steam.lobbyID).m_SteamID : 0; }
        }
        public static NetHost FindHost(ulong id)
        {
            if (NetGame.instance == null) return null;
            foreach (NetPlayer player in NetGame.instance.players)
                if (player != null && player.host != null && Owner(player.host) == id) return player.host;
            return null;
        }
        public static ModPeer Get(ulong id) { ModPeer peer; return peers.TryGetValue(id, out peer) ? peer : null; }
        public static ModPeer Get(NetHost host) => Get(host == (NetGame.instance != null ? NetGame.instance.server : null) && NetGame.isClient ? ServerId : Owner(host));
        public static void ObserveLegacy(ulong id, string mod)
        {
            ModPeer peer = Get(id); if (peer != null && !peer.Negotiated) peer.Mod = mod;
        }
        public static void Reset()
        {
            ResetState(false); // OnDestroy 也会调用；此时 Steam API 可能已经关闭。
        }
        private static void ResetState(bool closeChannels)
        {
            if (closeChannels)
                foreach (ulong id in peers.Keys) SteamNetworking.CloseP2PChannelWithUser(new CSteamID(id), ModWire.Channel);
            foreach (ulong id in peers.Keys) Disconnected?.Invoke(id);
            peers.Clear(); members.Clear(); game = null; lobby = local = 0; membersAt = 0; RejectedPackets = 0;
        }
        public static void Tick()
        {
            NetGame current = NetGame.instance;
            var steam = current != null ? current.transport as NetTransportSteam : null;
            ulong owner = current != null ? Owner(current.local) : 0;
            if (!NetGame.isNetStarted || steam == null || owner == 0 || steam.lobbyID.m_SteamID == 0)
            { if (game != null) ResetState(true); return; }
            if (game != current || lobby != steam.lobbyID.m_SteamID || local != owner)
            {
                ResetState(false); game = current; lobby = steam.lobbyID.m_SteamID; local = owner;
                session = unchecked((uint)Guid.NewGuid().GetHashCode()) | 1u;
                SteamMatchmaking.SetLobbyMemberData(steam.lobbyID, ModWire.DiscoveryKey, ModWire.DiscoveryValue);
            }
            float now = Time.realtimeSinceStartup;
            if (now >= membersAt)
            {
                membersAt = now + 1; members.Clear();
                int count = SteamMatchmaking.GetNumLobbyMembers(steam.lobbyID);
                for (int i = 0; i < count; i++)
                {
                    ulong id = SteamMatchmaking.GetLobbyMemberByIndex(steam.lobbyID, i).m_SteamID;
                    if (id == 0 || id == local) continue;
                    members.Add(id);
                    ModPeer peer;
                    if (!peers.TryGetValue(id, out peer)) peers.Add(id, peer = new ModPeer(id));
                    if (!peer.Negotiated && !peer.HelloSent)
                        peer.Declared = SteamMatchmaking.GetLobbyMemberData(steam.lobbyID, new CSteamID(id), ModWire.DiscoveryKey) == ModWire.DiscoveryValue;
                }
                departed.Clear();
                foreach (ModPeer peer in peers.Values)
                {
                    if (members.Contains(peer.Id)) peer.MissCount = 0;
                    else if (++peer.MissCount >= 3) departed.Add(peer.Id);
                }
                foreach (ulong id in departed)
                {
                    peers.Remove(id);
                    // 只关 Mod 通道；游戏通道 0/1 仍由原版连接生命周期管理。
                    SteamNetworking.CloseP2PChannelWithUser(new CSteamID(id), ModWire.Channel);
                    Disconnected?.Invoke(id);
                }
            }
            // A busy extension cannot monopolize a frame or allocate an attacker-sized buffer.
            uint size;
            for (int budget = 0; budget < 64 && SteamNetworking.IsP2PPacketAvailable(out size, ModWire.Channel); budget++)
            {
                uint length; CSteamID sender;
                if (!SteamNetworking.ReadP2PPacket(receive, Math.Min(size, (uint)receive.Length), out length, out sender, ModWire.Channel)) break;
                if (size > receive.Length || length > receive.Length || !members.Contains(sender.m_SteamID)) { RejectedPackets++; continue; }
                ModPeer peer = Get(sender.m_SteamID); byte command; byte[] args;
                if (!ModWire.Unpack(receive, (int)length, peer.Id, out command, out args)) { RejectedPackets++; continue; }
                peer.ReceivedBytes += length;
                try { Dispatch(peer, command, args, now); }
                catch (Exception error) { RejectedPackets++; Debug.LogWarning("[Mod P2P] 接收失败: " + error); }
            }
            foreach (ModPeer peer in peers.Values)
            {
                if (!members.Contains(peer.Id)) continue;
                // Discover without opening a Steam P2P session to ordinary players.
                // Older active implementations can still send a validated HELLO to us.
                if (!peer.Negotiated && !peer.HelloSent && peer.Declared)
                { peer.HelloSent = true; Send(peer, ModWire.Hello, Description()); }
                if (!peer.Supports(ModCaps.Ping)) continue;
                if (peer.Pending != 0 && now - peer.PendingAt >= 5) { peer.ProbeTimeouts++; peer.Pending = 0; }
                if (peer.Pending == 0 && now >= peer.PingAt)
                {
                    peer.Pending = ++peer.Sequence; peer.PendingAt = now; peer.PingAt = now + 2;
                    Send(peer, ModWire.Ping, ModWire.Join(ModWire.UInt(session), ModWire.UInt(peer.Pending)), false);
                }
            }
        }
        private static byte[] Description() => ModWire.Description(LocalMod, LocalVersion, LocalCaps, session);
        private static void Dispatch(ModPeer peer, byte command, byte[] args, float now)
        {
            if (command == ModWire.Hello || command == ModWire.HelloAck)
            {
                if (command == ModWire.HelloAck)
                {
                    if (args.Length < 4 || ModWire.ReadUInt(args, args.Length - 4) != session) { RejectedPackets++; return; }
                    byte[] description = new byte[args.Length - 4]; Array.Copy(args, description, description.Length); args = description;
                }
                string mod, version; ModCaps caps; uint remoteSession;
                if (!ModWire.ReadDescription(args, out mod, out version, out caps, out remoteSession)) { RejectedPackets++; return; }
                bool changed = !peer.Negotiated || peer.Session != remoteSession;
                peer.Mod = mod; peer.Version = version; peer.Caps = caps; peer.Negotiated = true; peer.Session = remoteSession;
                if (changed) { peer.Pending = 0; peer.Rtt = -1; peer.Jitter = 0; peer.ProbeTimeouts = 0; }
                if (command == ModWire.Hello) Send(peer, ModWire.HelloAck, ModWire.Join(Description(), ModWire.UInt(remoteSession)));
                if (changed) Connected?.Invoke(peer);
                return;
            }
            if (command == ModWire.Ping || command == ModWire.Pong)
            {
                if (!peer.Supports(ModCaps.Ping) || args.Length != 8) return;
                if (command == ModWire.Ping)
                { if (ModWire.ReadUInt(args, 0) == peer.Session) Send(peer, ModWire.Pong, args, false); }
                else if (ModWire.ReadUInt(args, 0) == session && peer.Pending != 0 && ModWire.ReadUInt(args, 4) == peer.Pending)
                {
                    float rtt = Math.Max(0, (now - peer.PendingAt) * 1000);
                    if (peer.Rtt >= 0) peer.Jitter = peer.Jitter * 0.75f + Math.Abs(rtt - peer.Rtt) * 0.25f;
                    peer.Rtt = rtt; peer.Pending = 0;
                }
                return;
            }
            if (!peer.Negotiated || command == ModWire.PetMood || command == ModWire.PetAnim) return;
            if ((command == ModWire.PetState || command == ModWire.PetEmote) && !peer.Supports(ModCaps.Pets)) return;
            if (command >= 0x80 && command != ModWire.YxMessage && command != ModWire.PlayEmote) return;
            if (command == ModWire.YxMessage && !peer.Supports(ModCaps.YxMessages)) return;
            if (command == ModWire.PlayEmote && !peer.Supports(ModCaps.EmoteWheel)) return;
            if (command == ModWire.YxMessage || command == ModWire.PlayEmote)
            {
                if (args.Length < 8 || ModWire.ReadUInt(args, 0) != peer.Session || ModWire.ReadUInt(args, 4) != session) { RejectedPackets++; return; }
                byte[] body = new byte[args.Length - 8]; Array.Copy(args, 8, body, 0, body.Length); args = body;
            }
            Message?.Invoke(peer, command, args);
        }
        public static bool Send(ModPeer peer, byte command, byte[] args, bool reliable = true)
        {
            if (peer == null || command == 0 || command == ModWire.PetMood || command == ModWire.PetAnim || local == 0 || !members.Contains(peer.Id)) return false;
            if (command != ModWire.Hello && command != ModWire.HelloAck && !peer.Negotiated) return false;
            if ((command == ModWire.PetState || command == ModWire.PetEmote) && !peer.Supports(ModCaps.Pets)) return false;
            if (command == ModWire.PlayEmote && !peer.Supports(ModCaps.EmoteWheel)) return false;
            if (command == ModWire.YxMessage || command == ModWire.PlayEmote)
            {
                if (!peer.Negotiated) return false;
                args = ModWire.Join(ModWire.UInt(session), ModWire.UInt(peer.Session), args);
            }
            byte[] packet = ModWire.Pack(local.ToString(CultureInfo.InvariantCulture), command, args);
            bool sent = SteamNetworking.SendP2PPacket(new CSteamID(peer.Id), packet, (uint)packet.Length,
                reliable ? EP2PSend.k_EP2PSendReliable : EP2PSend.k_EP2PSendUnreliableNoDelay, ModWire.Channel);
            if (sent) peer.SentBytes += packet.Length;
            else { peer.SendFailures++; Debug.LogWarning("[Mod P2P] 发包失败: " + command + " / " + packet.Length); }
            return sent;
        }
        public static void Broadcast(byte command, byte[] args, ModCaps caps)
        {
            foreach (ModPeer peer in peers.Values)
                if (peer.Supports(caps)) Send(peer, command, args);
        }
    }
}
