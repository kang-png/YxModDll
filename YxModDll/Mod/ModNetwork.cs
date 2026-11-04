using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using HffMod.Interop;
using Multiplayer;
using Steamworks;
using UnityEngine;
using YxModDll.Patches;

namespace YxModDll.Mod
{
    [Obfuscation(Exclude = true, ApplyToMembers = true)]
    internal sealed class ModNetwork : MonoBehaviour
    {
        private static readonly HashSet<ulong> registered = new HashSet<ulong>();
        private static readonly Dictionary<ulong, string[]> quality = new Dictionary<ulong, string[]>();
        private static float qualityAt;
        private void Awake()
        {
            ModChannel.Initialize("YxMod", YxMod.BanBenHao.ToString("0.0", CultureInfo.InvariantCulture) + "+p2p1",
                ModCaps.Pets | ModCaps.YxMessages | ModCaps.Controls | ModCaps.HeadScale | ModCaps.Ping | ModCaps.SkinRelay);
            ModChannel.Message += Receive;
            ModChannel.Connected += Connected;
            ModChannel.Disconnected += Disconnected;
        }
        private void Update()
        {
            ModChannel.Tick();
            if (NetGame.isServer)
                foreach (ModPeer peer in ModChannel.Peers)
                {
                    NetHost host = ModChannel.FindHost(peer.Id);
                    if (!peer.Negotiated || host == null || !host.isReady || host.players.Count == 0 || host.players[0].human == null || !registered.Add(peer.Id)) continue;
                    Deliver(host, host.hostId, "[YxMod]", "");
                }
            if (Time.realtimeSinceStartup >= qualityAt) { qualityAt = Time.realtimeSinceStartup + 1; quality.Clear(); }
        }
        private static void Connected(ModPeer peer)
        {
            registered.Remove(peer.Id);
            if (NetGame.isClient && peer.Id == ModChannel.ServerId)
            {
                if (peer.Mod == "YxMod")
                    Deliver(null, NetGame.instance.server.hostId, "[YxMod]", "");
                SkinSync.SetModCapability(peer.Mod == "YxMod", peer.Supports(ModCaps.SkinRelay));
            }
        }
        private static void Disconnected(ulong id) { registered.Remove(id); quality.Remove(id); }
        private void OnDestroy()
        {
            ModChannel.Message -= Receive; ModChannel.Connected -= Connected; ModChannel.Disconnected -= Disconnected; ModChannel.Reset();
        }
        internal static bool HumanHostControls
        {
            get
            {
                ModPeer host = NetGame.isClient ? ModChannel.Get(ModChannel.ServerId) : null;
                return host != null && host.Mod == "HumanMod" && host.Supports(ModCaps.Controls);
            }
        }
        internal static void ObserveLegacy(NetHost host, string nick, string message)
        {
            if (message.Length == 0 && (nick == "[YxMod]" || nick == "[EnHengMod]"))
                ModChannel.ObserveLegacy(NetGame.isClient ? ModChannel.ServerId : ModChannel.Owner(host), nick == "[EnHengMod]" ? "EnHengMod" : "YxMod");
        }
        internal static bool TrySendToServer(string nick, string message)
        {
            if (!NetGame.isClient || NetGame.instance == null) return false;
            ModPeer peer = ModChannel.Get(ModChannel.ServerId);
            if (peer == null) return false;
            if (peer.Mod == "YxMod" && peer.Supports(ModCaps.YxMessages))
            {
                ModChannel.Send(peer, ModWire.YxMessage, ModWire.Message(NetGame.instance.local.hostId, nick, message));
                return true; // A failed send is reported; never also execute a toggle through another transport.
            }
            if (!peer.Negotiated || peer.Mod != "HumanMod") return false;
            byte command; byte[] args;
            if (!HumanRequest(nick, message, out command, out args)
                || !peer.Supports(command == ModWire.HeadScale ? ModCaps.HeadScale : ModCaps.Controls))
            {
                if (nick != "[YxMod]") Chat.TiShi(NetGame.instance.local, "当前好人房主不支持此功能");
                return true; // Recognized HumanMod host: do not fall back to legacy Yx chat commands.
            }
            if (command == ModWire.HeadScale) ModChannel.Broadcast(command, args, ModCaps.HeadScale);
            else ModChannel.Send(peer, command, args);
            return true;
        }
        internal static bool TrySendToClient(NetHost host, string nick, string message)
        {
            ModPeer peer = ModChannel.Get(host);
            if (peer == null || !peer.Supports(ModCaps.YxMessages)) return false;
            ModChannel.Send(peer, ModWire.YxMessage, ModWire.Message(host.hostId, nick, message)); return true;
        }
        private static bool HumanRequest(string nick, string message, out byte command, out byte[] args)
        {
            command = 0; args = null;
            if (nick == "[YxMod][csz]" || nick == "[YxMod][xfy]")
            {
                string[] pair = message.Split('|'); if (pair.Length != 2) return false;
                command = nick == "[YxMod][csz]" ? ModWire.Teleport : ModWire.Levitate;
                args = ModWire.Join(ModWire.Text(pair[0]), ModWire.Text(pair[1])); return true;
            }
            if (nick == "[YxMod][wutiguajian]" && message.Length == 0)
            { command = ModWire.Mount; args = new byte[0]; return true; }
            if (nick == "[YxMod][scale]")
            {
                int semi = message.IndexOf(';'); string[] parts = semi >= 0 ? message.Substring(semi + 1).Split('|') : new string[0]; float head;
                if (parts.Length != 7 || !float.TryParse(parts[0], out head) || float.IsNaN(head) || float.IsInfinity(head)) return false;
                command = ModWire.HeadScale; args = BitConverter.GetBytes(head); return true;
            }
            return false;
        }
        private static void Receive(ModPeer peer, byte command, byte[] args)
        {
            if (command == ModWire.YxMessage)
            {
                uint from; string nick, text;
                if (!ModWire.ReadMessage(args, out from, out nick, out text) || !IsProtocol(nick)) return;
                if (NetGame.isServer)
                {
                    NetHost sender = ModChannel.FindHost(peer.Id);
                    if (sender != null && sender.isReady) Deliver(sender, sender.hostId, nick, text);
                }
                else if (NetGame.isClient && peer.Id == ModChannel.ServerId) Deliver(null, from, nick, text);
                return;
            }
            if (command == ModWire.HeadScale)
            {
                if (args.Length != 4) return;
                float scale = BitConverter.ToSingle(args, 0);
                if (float.IsNaN(scale) || float.IsInfinity(scale) || scale < 0.25f || scale > 10) return;
                NetHost host = ModChannel.FindHost(peer.Id); if (host == null) return;
                foreach (NetPlayer player in host.players)
                    if (player != null && player.human != null)
                    { player.human.GetExt().scaleHead = scale; UI_WanJia.SetHumanScaleByPart(player.human, head: scale); }
                if (NetGame.isServer && host.isReady && host.players.Count > 0 && host.players[host.players.Count - 1].human != null)
                {
                    var ext = host.players[host.players.Count - 1].human.GetExt();
                    Deliver(host, host.hostId, "[YxMod][scale]", $"{host.hostId};{scale}|{ext.scaleTorso}|{ext.scaleLeftArm}|{ext.scaleRightArm}|{ext.scaleLeftLeg}|{ext.scaleRightLeg}|{ext.scaleBall}");
                }
                return;
            }
            if (!NetGame.isServer) return;
            NetHost client = ModChannel.FindHost(peer.Id);
            if (client == null || !client.isReady) return;
            if (command == ModWire.Teleport || command == ModWire.Levitate)
            {
                int p = 0; string from, to;
                if (!ModWire.ReadText(args, ref p, args.Length, 32, out from) || !ModWire.ReadText(args, ref p, args.Length, 32, out to) || p != args.Length) return;
                // Reuse YxMod's existing target ownership and permission checks.
                Deliver(client, client.hostId, command == ModWire.Teleport ? "[YxMod][csz]" : "[YxMod][xfy]", from + "|" + to);
            }
            else if (command == ModWire.Mount && args.Length == 0)
            {
                Human human = client.players.Count > 0 ? client.players[0].human : null;
                bool mounted = human != null && human.GetExt().wutiguajian;
                Deliver(client, client.hostId, mounted ? "[YxMod][quxiaowutiguajian]" : "[YxMod][wutiguajian]", mounted ? peer.Id.ToString() : "");
            }
        }
        private static bool IsProtocol(string nick) => nick == "[YxMod]" || nick.StartsWith("[YxMod][", StringComparison.Ordinal) || nick.StartsWith("[EnHengMod]", StringComparison.Ordinal);
        private static void Deliver(NetHost client, uint from, string nick, string message)
        {
            NetStream stream = NetGame.BeginMessage(NetMsgId.Chat);
            try
            {
                stream.WriteNetId(from); stream.Write(nick); stream.Write(message); stream.Seek(4);
                if (client != null) Chat.OnReceiveChatServer(client, stream); else Chat.OnReceiveChatClient(stream);
            }
            finally { stream.Release(); }
        }
        internal static string Label(NetPlayer player)
        {
            if (player == null) return "未识别";
            if (player.isLocalPlayer) return "YxMod " + ModChannel.LocalVersion;
            ModPeer peer = ModChannel.Get(ModChannel.Owner(player.host));
            if ((peer == null || peer.Mod.Length == 0) && NetGame.isClient && player.host == NetGame.instance.server && SkinSync.ServerMod == SkinSync.HostMod.YxMod)
                return "YxMod（旧协议）";
            if (peer == null || peer.Mod.Length == 0) return player.human != null && player.human.GetExt().isClient ? "YxMod 兼容端" : "未识别";
            string name = peer.Mod == "HumanMod" ? "好人 Mod" : peer.Mod;
            string version = peer.Version.Replace("<", "").Replace(">", "").Replace("\r", " ").Replace("\n", " ");
            return name + (peer.Negotiated ? " " + version : "（旧协议）");
        }
        internal static void DrawPlayer(NetPlayer player)
        {
            if (player == null) return;
            UI.Label("Mod：" + Label(player), UI.SetLabelStyle_JuZhong());
            ulong id = ModChannel.Owner(player.host); ModPeer peer = ModChannel.Get(id);
            if (peer == null) return;
            string[] lines;
            if (!quality.TryGetValue(id, out lines))
            {
                string latency = peer.Rtt < 0 ? "未协商探测" : string.Format(CultureInfo.InvariantCulture, "往返 {0:0} ms · 波动 {1:0} ms · 探测超时 {2}", peer.Rtt, peer.Jitter, peer.ProbeTimeouts);
                P2PSessionState_t state; string route = "连接未就绪";
                if (SteamNetworking.GetP2PSessionState(new CSteamID(id), out state))
                    route = (state.m_bConnectionActive != 0 ? (state.m_bUsingRelay != 0 ? "Steam 中继" : "P2P 直连")
                        : state.m_bConnecting != 0 ? "P2P 连接中" : "P2P 未连接")
                        + " · 待发 " + state.m_nBytesQueuedForSend + " B / " + state.m_nPacketsQueuedForSend + " 包";
                lines = new[] { peer.Negotiated ? "专用通道 2 · 协议 v1" : "兼容模式", latency, route,
                    "Mod 收/发 " + peer.ReceivedBytes + "/" + peer.SentBytes + " B · 发送失败 " + peer.SendFailures };
                quality[id] = lines;
            }
            foreach (string line in lines)
                UI.Label(line, UI.SetLabelStyle_JuZhong(), GUILayout.ExpandWidth(true));
            ModPeer host = ModChannel.Get(ModChannel.ServerId);
            if (NetGame.isClient && host != null && host.Mod == "HumanMod")
            {
                GUILayout.BeginHorizontal();
                string source = NetGame.instance.local.players[0].skinUserId + "#" + NetGame.instance.local.players[0].localCoopIndex;
                string target = player.skinUserId + "#" + player.localCoopIndex;
                if (!player.isLocalPlayer)
                {
                    UI.CreatAnNiu("传送到", false, () => ModChannel.Send(host, ModWire.Teleport, ModWire.Join(ModWire.Text(source), ModWire.Text(target))));
                    UI.CreatAnNiu("悬浮到", false, () => ModChannel.Send(host, ModWire.Levitate, ModWire.Join(ModWire.Text(source), ModWire.Text(target))));
                }
                else UI.CreatAnNiu("挂件开关", false, () => ModChannel.Send(host, ModWire.Mount, new byte[0]));
                GUILayout.EndHorizontal();
            }
        }
    }
}
