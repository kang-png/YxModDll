extern alias yx;
extern alias hr;
using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using Multiplayer;
using Steamworks;
using UnityEngine;
using Y = yx::HffMod.Interop;
using H = hr::Public;

static class ModChannelTests
{
    const ulong A = 76561198000000001, B = 76561198000000002, V = 76561198000000003;
    static int checks, failures, yMounts, hMounts, yPets;
    static byte[] received;
    static void Check(bool ok, string name) { checks++; if (!ok) failures++; Console.WriteLine((ok ? "PASS " : "FAIL ") + name); }
    static void TickY(NetGame game, float time) { TestNetwork.Select(game); Time.realtimeSinceStartup = time; Y.ModChannel.Tick(); }
    static void TickH(NetGame game, float time) { TestNetwork.Select(game); Time.realtimeSinceStartup = time; H.P2PChannel.Update(); }
    static NetGame Game(ulong local)
    {
        var game = TestNetwork.Game(local, TestNetwork.Host);
        foreach (NetPlayer player in game.players) { player.host.connection = new CSteamID(ulong.Parse(player.skinUserId)); if (player.host != game.local) game.readyclients.Add(player.host); }
        return game;
    }
    static byte[] State(string pet, string action, string name) => Y.ModWire.Join(Y.ModWire.Text(pet), Y.ModWire.Text(action), Y.ModWire.Text(name));
    static uint HumanSession(ulong id)
    {
        var peers = (IDictionary)typeof(H.P2PChannel).GetField("peers", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
        object peer = peers[id]; return peer == null ? 0 : (uint)peer.GetType().GetField("Session", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(peer);
    }
    static int HelloCount(ulong from, ulong to) => TestNetwork.Sends.Count(p => p.From == from && p.To == to && p.Bytes.Length > 19 && p.Bytes[19] == 0x80);
    static int Main()
    {
        try
        {
            TestNetwork.Members.AddRange(new[] { A, B, V }); TestNetwork.Host = A;
            var a = Game(A); var b = Game(B);
            Y.ModChannel.Initialize("YxMod", "4.0+p2p1", Y.ModCaps.Controls | Y.ModCaps.Pets | Y.ModCaps.YxMessages | Y.ModCaps.Ping);
            Y.ModChannel.Message += (peer, command, args) => { received = args; if (command == Y.ModWire.Mount) yMounts++; if (command == Y.ModWire.PetState) yPets++; };
            H.P2PChannel.RegisterHandler(H.P2PChannel.CMD_MOUNT, (sender, owner, data, off) => { if (H.P2PChannel.FindHostBySteamId(sender) != null) hMounts++; });
            H.P2PChannel.RegisterHandler(H.P2PChannel.CMD_PET_STATE, (sender, owner, data, off) => { string pet = H.P2PChannel.ReadStr(data, ref off, 32), action = H.P2PChannel.ReadStr(data, ref off, 32), name = H.P2PChannel.ReadStr(data, ref off, 64); Check(pet == "cat" && action == "mature" && name == "猫 猫", "existing HumanMod pet-state decoder accepts actual Yx payload"); });
            TickY(a, 0); TickH(b, .05f); TickY(a, .1f); TickH(b, .15f);
            var peer = Y.ModChannel.Get(B);
            Check(peer.Negotiated && peer.Mod == "HumanMod" && peer.Version.EndsWith("+p2p1"), "actual HumanMod transport and Yx core negotiate identity and version");
            Check(peer.Supports(Y.ModCaps.Pets | Y.ModCaps.Controls | Y.ModCaps.HeadScale | Y.ModCaps.Ping | Y.ModCaps.YxMessages)
                && !peer.Supports(Y.ModCaps.SkinRelay), "Gitee HumanMod declares its actual V8 capabilities without claiming skin relay");
            Check(H.ModBridge.hostIsYx && H.P2PChannel.IsHostPeer(H.P2PChannel.GetPeer(new CSteamID(A))), "new Yx host is recognized without a chat beacon");
            Check(H.RemotePetManager.Publications == 1, "first new Yx handshake republishes existing pet state exactly once");
            Check(H.P2PChannel.CMD_PET_STATE == Y.ModWire.PetState && H.P2PChannel.CMD_PET_EMOTE == Y.ModWire.PetEmote, "both production transports use the same pet state and emote command IDs");
            Check(H.P2PChannel.CMD_TP == Y.ModWire.Teleport, "both production transports use the same teleport command ID");
            Check(H.P2PChannel.CMD_NTP == Y.ModWire.Levitate, "both production transports use the same levitate command ID");
            Check(H.P2PChannel.CMD_MOUNT == Y.ModWire.Mount, "both production transports use the same mount command ID");
            Check(H.P2PChannel.CMD_QD == Y.ModWire.SavePoint, "Gitee QD command uses the same registered 0x13 ID");
            Check(H.P2PChannel.CMD_PET_MOOD == Y.ModWire.PetMood && H.P2PChannel.CMD_PET_ANIM == Y.ModWire.PetAnim, "both transports reserve the same unused pet command IDs");
            Check(Y.ModWire.Freeze == 0x21 && H.P2PChannel.CMD_SHIFT == Y.ModWire.Sprint && H.P2PChannel.CMD_HS == Y.ModWire.HeadScale, "active HumanMod feature IDs match V8 and retired freeze ID remains reserved");
            Check(H.P2PChannel.CMD_HELLO == Y.ModWire.Hello && H.P2PChannel.CMD_HELLO_ACK == Y.ModWire.HelloAck
                && H.P2PChannel.CMD_PING == Y.ModWire.Ping && H.P2PChannel.CMD_PONG == Y.ModWire.Pong
                && H.P2PChannel.CMD_YX_MESSAGE == Y.ModWire.YxMessage, "all common handshake, ping and message-bridge command IDs match");
            int noticesBeforeMount = hr::NetChat.Printed;
            TestNetwork.Select(b); H.ModBridge.ToggleMount(); H.ModBridge.ToggleMount(); TickY(a, .2f);
            Check(yMounts == 2 && received.Length == 0, "real M entry sends one binary 0x20 per press without local toggle guessing");
            Check(TestNetwork.Sends.All(p => p.Channel == 2) && hr::NetChat.Printed == noticesBeforeMount, "M requests use only channel 2 without additional chat notifications");
            byte[] state = State("cat", "mature", "猫 猫");
            TestNetwork.Select(a); Check(Y.ModChannel.Send(peer, Y.ModWire.PetState, state), "Yx sends existing 0x02 pet state after capability handshake"); TickH(b, .3f);
            TestNetwork.Select(b); H.P2PChannel.Broadcast(2, B.ToString(), state); TickY(a, .4f);
            Check(yPets == 1 && received.SequenceEqual(state), "existing HumanMod pet broadcast returns through the same Yx protocol");
            TestNetwork.Select(b); H.P2PChannel.Broadcast(1, B.ToString(), Y.ModWire.Join(Y.ModWire.Text("喜欢"), new byte[] { 20, 0 })); TickY(a, .5f);
            int p = 0; string emote;
            Check(Y.ModWire.ReadText(received, ref p, received.Length, 32, out emote) && emote == "喜欢" && received[p] == 20, "existing pet emote and duration layout round trip");
            TickY(a, 1); TickH(b, 1); TickY(a, 10); TickH(b, 10); TickY(a, 30); TickH(b, 30);
            Check(Y.ModChannel.Get(B).Rtt >= 0 && H.P2PChannel.GetPingMs(A.ToString()) >= 0, "both production implementations complete PING/PONG after negotiating capability");
            Check(HelloCount(A, B) == 1 && HelloCount(B, A) <= 1 && HelloCount(A, V) == 1 && HelloCount(B, V) == 2, "negotiated identities stay cached while HumanMod retries an unanswered peer after ten seconds");
            Check(H.RemotePetManager.Publications == 1, "refreshing membership does not repeat pet replay or identification");
            byte[] badAck = Y.ModWire.Pack(V.ToString(), Y.ModWire.HelloAck, Y.ModWire.Join(Y.ModWire.Description("YxMod", "bad", Y.ModCaps.Controls, 77), Y.ModWire.UInt(0)));
            TestNetwork.Inject(V, B, badAck); TickH(b, 30.1f);
            Check(HumanSession(V) == 0, "stale or unrelated ACK cannot identify a new member");
            byte[] truncated = Y.ModWire.Pack(V.ToString(), Y.ModWire.Hello, new byte[] { 80, 77, 70, 72, 1, 5, 89 });
            TestNetwork.Inject(V, B, truncated); TickH(b, 30.2f);
            Check(HumanSession(V) == 0, "short handshake cannot read bytes left in the reusable buffer");
            int yDiscoveries = HelloCount(A, V), hDiscoveries = HelloCount(B, V);
            TestNetwork.Members.Remove(V); TickY(a, 31); TickH(b, 31); TickY(a, 32); TickH(b, 32);
            Check(Y.ModChannel.Get(V) != null && H.P2PChannel.GetPeer(new CSteamID(V)) != null, "two missing membership polls retain both peers");
            int closedBeforeDeparture = TestNetwork.Closed.Count;
            TickY(a, 33);
            Check(Y.ModChannel.Get(V) == null && TestNetwork.Closed.Count == closedBeforeDeparture + 1
                && TestNetwork.ClosedChannels.Last() == Y.ModWire.Channel, "third missing poll removes Yx peer and closes only Mod channel 2");
            TickH(b, 33);
            Check(H.P2PChannel.GetPeer(new CSteamID(V)) == null, "third missing poll also removes the current HumanMod peer");
            TestNetwork.Members.Add(V); TickY(a, 34); TickH(b, 34);
            Check(HelloCount(A, V) == yDiscoveries + 1 && HelloCount(B, V) == hDiscoveries + 1, "a genuinely rejoined member receives one fresh discovery from each Mod");
            NetGame.isNetStarted = false; TickY(a, 35); TickH(b, 35);
            Check(H.P2PChannel.GetPeer(new CSteamID(A)) == null && !Y.ModChannel.Peers.Any(), "leaving clears peer identities and capabilities");
            TestNetwork.Queue.Clear(); NetGame.isNetStarted = true; TestNetwork.Host = B; a = Game(A); b = Game(B);
            TickH(b, 36); TickY(a, 36.05f); TickH(b, 36.1f); TickY(a, 36.15f);
            Check(Y.ModChannel.Get(B).Supports(Y.ModCaps.Controls | Y.ModCaps.Pets), "Yx client also negotiates the current Gitee HumanMod host");
            TestNetwork.Select(a); Y.ModChannel.Send(Y.ModChannel.Get(B), Y.ModWire.Mount, new byte[0]); TickH(b, 36.2f);
            Check(hMounts == 1, "Yx M reaches the existing authenticated HumanMod mount handler");
            int mountsBeforeSpoof = hMounts;
            TestNetwork.Inject(999, B, Y.ModWire.Pack("999", H.P2PChannel.CMD_MOUNT, new byte[0]));
            TestNetwork.Inject(A, B, Y.ModWire.Pack(V.ToString(), H.P2PChannel.CMD_MOUNT, new byte[0])); TickH(b, 36.3f);
            Check(hMounts == mountsBeforeSpoof, "non-member and spoofed mount requests are rejected");
            TestNetwork.Select(a);
            Check(!Y.ModChannel.Send(Y.ModChannel.Get(V), 2, state), "pet states are not sent to an unknown player");
            Console.WriteLine("DONE checks=" + checks + " failures=" + failures); return failures == 0 ? 0 : 1;
        }
        catch (Exception error) { Console.Error.WriteLine(error); return 1; }
    }
}
