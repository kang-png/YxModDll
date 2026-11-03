using System;
using System.Collections.Generic;
using Multiplayer;
using YxModDll.Mod;

// 接收入口直接取自生产代码；旧好人协议不能进入普通聊天、能力识别或网络转发。
static class HumanModChatTests
{
    static int checks;
    static void Check(bool condition, string message)
    {
        checks++;
        if (!condition) throw new Exception(message);
    }

    static int Main()
    {
        try
        {
            var sender = new NetHost();
            var first = new NetHost();
            var second = new NetHost();
            NetGame.instance = new NetGame();
            NetGame.instance.readyclients.AddRange(new[] { first, sender, second });

            foreach (string command in new[] { "hi", "ok", "hs 12 1.5", "dz_play dance", "pet_sync data", "future_command" })
            {
                string nick = "<size=1>hm_" + command + "</size>";
                foreach (string body in new[] { "", "payload" })
                {
                    Chat.normalClients = Chat.normalServers = 0;
                    ModNetwork.observed = SkinSync.observed = 0;
                    NetGame.instance.sent.Clear();
                    var clientMessage = new NetStream(12, nick, body);
                    Chat.OnReceiveChatClient(clientMessage);
                    Check(Chat.normalClients == 0, "Protocol reached client chat/history/translation: " + command);
                    Check(clientMessage.reads == 3, "Client did not consume the whole message");

                    var serverMessage = new NetStream(12, nick, body);
                    Chat.OnReceiveChatServer(sender, serverMessage);
                    Check(Chat.normalServers == 0, "Protocol reached server normal chat or command parser");
                    Check(NetGame.instance.sent.Count == 0, "Retired protocol was relayed or answered");
                    Check(ModNetwork.observed == 0 && SkinSync.observed == 0, "Retired protocol reached Mod identification");
                }
            }

            // 只按原始 nick 的精确前缀识别，正文提及协议、普通小字和其他 Mod 协议仍走原有路径。
            foreach (string nick in new[] { null, "", "玩家", "<size=1>普通聊天</size>", "hm_hi", "<size=1>hm",
                "<size=1>HM_hi</size>", "前文<size=1>hm_hi</size>", "[YxMod][scale]", "[EnHengMod]" })
            {
                Chat.normalClients = Chat.normalServers = 0;
                NetGame.instance.sent.Clear();
                Chat.OnReceiveChatClient(new NetStream(12, nick, "<size=1>hm_hi</size>"));
                Chat.OnReceiveChatServer(sender, new NetStream(12, nick, "<size=1>hm_hi</size>"));
                Check(Chat.normalClients == 1 && Chat.normalServers == 1, "Unrelated nick intercepted: " + nick);
                Check(NetGame.instance.sent.Count == 0, "Unrelated message used protocol relay");
            }

            NetGame.instance.readyclients.Clear();
            Chat.normalClients = 0;
            Chat.OnReceiveChatClient(new NetStream(12, SkinSync.CapabilityNick, "1"));
            Check(Chat.normalClients == 0, "Skin capability beacon leaked into normal chat");
            Chat.normalServers = 0;
            Chat.OnReceiveChatServer(sender, new NetStream(12, "<size=1>hm_hi</size>", ""));
            Check(Chat.normalServers == 0 && NetGame.instance.sent.Count == 0, "Empty room leaked protocol to chat");
            Console.WriteLine("PASS: " + checks + " HumanMod chat checks (suppression, no relay or identification, normal chat boundaries)");
            return 0;
        }
        catch (Exception error) { Console.Error.WriteLine(error); return 1; }
    }
}

namespace Multiplayer
{
    class NetHost { }
    class NetStream
    {
        readonly uint id;
        readonly string nick, body;
        public int reads;
        public NetStream(uint id, string nick, string body) { this.id = id; this.nick = nick; this.body = body; }
        public uint ReadNetId() { reads++; return id; }
        public string ReadString() { return ++reads == 2 ? nick : body; }
    }
    class SentMessage { public NetHost host; public NetStream stream; }
    class NetGame
    {
        public static NetGame instance;
        public readonly List<NetHost> readyclients = new List<NetHost>();
        public readonly List<SentMessage> sent = new List<SentMessage>();
        public void SendReliable(NetHost host, NetStream stream) { sent.Add(new SentMessage { host = host, stream = stream }); }
    }
}
namespace YxModDll.Mod
{
    static class ModNetwork { public static int observed; internal static void ObserveLegacy(Multiplayer.NetHost host, string nick, string message) { observed++; } }
    static partial class Chat { public static int normalClients, normalServers; }
    static class SkinSync
    {
        public const string CapabilityNick = "[YxMod][skincaps]";
        public static int observed;
        public static void ObserveServerChat(uint sender, string nick, string message) { observed++; }
    }
}
