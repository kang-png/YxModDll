using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Multiplayer;
using YxModDll.Mod;

// The runner extracts the actual sender and relay methods from Chat.cs into a
// separate partial class. Only game/network dependencies and style generation
// are replaced here; tests inspect the fields written by the production code.
internal static class LegacyChatTests
{
    static int checks;
    static void Check(bool value, string label)
    { if (!value) throw new Exception(label); checks++; }

    static void Room(bool server)
    {
        NetGame.isServer = server;
        NetGame.instance = new NetGame();
        NetGame.instance.local = new NetHost { hostId = 1, name = "真实名字 有空格", isReady = true };
        NetGame.instance.server = server ? NetGame.instance.local : new NetHost { hostId = 9, name = "房主", isReady = true };
        NetGame.instance.readyclients.Add(new NetHost { hostId = 2, name = "原版或其他 Mod", isReady = true });
        NetGame.instance.readyclients.Add(new NetHost { hostId = 3, name = "新版 YxMod", isReady = true });
        NetGame.Wires.Clear(); NetChat.Echoes.Clear(); Human.all.Clear(); Chat.LastCommand = null;
        YxMod.YxModServer = server;
        UI_SheZhi.MingZiSheZhi = UI_SheZhi.MingZiZiDingYi = UI_SheZhi.FaYanSheZhi = true;
        UI_SheZhi.MingZiDaiMa = "<color=#80EB49>昵称 有空格😀</color>";
        UI_SheZhi.MingZiCuTi = UI_SheZhi.MingZiXieTi = false;
        UI_SheZhi.FaYanCuTi = UI_SheZhi.FaYanXieTi = true;
        UI_SheZhi.pingbiyansedaima = UI_SheZhi.pingbizhafang = false;
    }

    // Matches the game's OnReceive contract: only msg angle brackets are
    // escaped before the combined line reaches the rich-text renderer.
    static string NativeLine(Wire wire)
    { return wire.Nick + " " + wire.Msg.Replace('<', '〈').Replace('>', '〉'); }
    static string Visible(string value)
    { return Regex.Replace(value, @"</?(?:color|size|b|i)(?:=[^>]*)?>", ""); }

    static void Formatted(bool server, string body)
    {
        Room(server);
        Chat.FormatSend(body, true);
        Check(NetGame.Wires.Count == (server ? 2 : 1), "formatted send reaches expected recipients");
        foreach (Wire wire in NetGame.Wires)
        {
            Check(wire.Msg == "", "formatted body must stay in nick; msg must be empty");
            Check(wire.Nick.Contains(body) && wire.Nick.Contains("<size=") && wire.Nick.Contains("<color="), "nick carries styled body");
            Check(wire.Nick.Contains("昵称 有空格😀"), "custom formatted name is preserved");
            string shown = NativeLine(wire);
            Check(!shown.Contains("〈size") && !shown.Contains("〈color") && !shown.Contains("〈i〉"), "native receiver does not expose formatting tags");
            Check(Visible(shown).Contains(body), "native rendering retains readable body");
            Check(server ? !wire.Nick.Contains("<b></b><i></i>") : wire.Nick.Contains("<b></b><i></i>"), "original host/client name-marker behavior");
        }
        Check(NetChat.Echoes.Count == 1 && NetChat.Echoes[0].Msg == "", "local echo uses the same legacy field layout");
    }

    static void Relay()
    {
        Room(false); Chat.FormatSend("兼容转发😀 https://example.com", true);
        Wire incoming = NetGame.Wires.Single();
        Room(true);
        NetHost sender = NetGame.instance.readyclients[1];
        Human human = new Human { player = new NetPlayer { host = sender } }; Human.all.Add(human);
        Chat.Relay(sender, human, incoming.Nick, incoming.Msg);
        Check(NetGame.Wires.Count == 1 && NetGame.Wires[0].Target != sender, "host relays once to other peer");
        Wire forwarded = NetGame.Wires.Single();
        Check(forwarded.Msg == "" && forwarded.Nick.Contains("兼容转发😀"), "host retains combined nick and empty msg");
        Check(!forwarded.Nick.Contains("<b></b><i></i>") && forwarded.Nick.StartsWith("[关卡]"), "host strips markers and adds stage as before");
        Check(!NativeLine(forwarded).Contains("〈size"), "relayed formatted message remains compatible with native escaping");
        Check(Chat.LastCommand == "兼容转发😀 https://example.com", "command parser still extracts body from marked nick");
        Check(NetChat.Echoes.Single().Msg == "", "host local echo retains legacy layout");
    }

    static void PlainAndSettings()
    {
        foreach (bool server in new[] { false, true })
        {
            Room(server); UI_SheZhi.FaYanSheZhi = false;
            Chat.FormatSend("普通正文", true);
            Check(NetGame.Wires.All(w => w.Msg == "普通正文" && !w.Nick.Contains("普通正文")), "name-only style leaves plain body in msg");
            Room(server); Chat.FormatSend("不格式化正文", false);
            Check(NetGame.Wires.All(w => w.Msg == "不格式化正文"), "formatMsg=false retains old behavior");
            Room(server); Chat.SendPlainChatMessage("原版普通发言");
            Check(NetGame.Wires.All(w => w.Msg == "原版普通发言" && w.Nick == "真实名字 有空格"), "plain sender retains original nick/msg fields");
            Room(server); UI_SheZhi.pingbiyansedaima = true;
            Chat.FormatSend("本地屏蔽颜色", true);
            Check(NetGame.Wires.All(w => w.Msg == "" && w.Nick.Contains("<color=")), "local color hiding does not strip outgoing formatting");
            Check(!NetChat.Echoes.Single().Nick.Contains("<color="), "local color hiding still applies to local display");
            Room(server); UI_SheZhi.MingZiSheZhi = false;
            Chat.FormatSend("使用真实名字", true);
            Check(NetGame.Wires.All(w => w.Msg == "" && w.Nick.Contains("真实名字 有空格") && w.Nick.Contains("使用真实名字")), "formatted body works without custom nickname");
        }
    }

    static void Commands()
    {
        Room(false); Chat.FormatSend("q", true);
        Check(NetChat.Echoes.Count == 0 && NetGame.Wires.Count == 1, "silent action is sent to host without local echo");
        Wire incoming = NetGame.Wires.Single();
        Room(true); NetHost sender = NetGame.instance.readyclients[1];
        Chat.Relay(sender, new Human(), incoming.Nick, incoming.Msg);
        Check(NetGame.Wires.Count == 0 && Chat.LastCommand == "q", "host executes marked silent command without broadcasting it");
        Room(false); Chat.FormatSend("tpa 2", true); incoming = NetGame.Wires.Single();
        Room(true); sender = NetGame.instance.readyclients[1];
        Chat.Relay(sender, new Human(), incoming.Nick, incoming.Msg);
        Check(Chat.LastCommand == "rich:tpa 2" && NetGame.Wires.Count == 0, "invitation command is extracted before rich-chat routing");
    }

    static void SenderIdentity()
    {
        foreach (uint claimedId in new uint[] { 0, 1, 2, 999 })
        foreach (string body in new[] { new string('Z', 800), "[pic]https://example.com/image.gif[/pic]", "" })
        {
            Room(true);
            NetHost sender = NetGame.instance.readyclients[1];
            Human human = new Human { player = new NetPlayer { host = sender } }; Human.all.Add(human);
            string nick = body.Length == 0 ? "<color=red>冒用名字 格式化正文</color>" : "HFF";
            Chat.Relay(sender, human, nick, body, claimedId);
            Wire forwarded = NetGame.Wires.Single();
            Check(forwarded.Sender == sender.hostId, "relay binds claimed sender ID to actual connection");
            Check(NetChat.Echoes.Single().Sender == sender.hostId, "host display/log/hover receive actual connection ID");
            Check(forwarded.Nick.Contains(nick) && forwarded.Msg == body, "display nickname and plain/formatted/media payload remain intact");
            Check(forwarded.Target != sender, "sender exclusion uses actual connection");
        }
    }

    public static int Main()
    {
        try
        {
            Check(NativeLine(new Wire { Nick = "名字", Msg = "<size=24>正文</size>" }).Contains("〈size=24〉"), "receiver model reproduces the reported regression");
            foreach (bool server in new[] { false, true })
                foreach (string body in new[] { "随机大小和颜色😀", "多行\n中文和 Emoji 👨‍👩‍👧‍👦", "[pic]https://example.com/image.gif[/pic]" }) Formatted(server, body);
            Relay(); PlainAndSettings(); Commands(); SenderIdentity();
            Console.WriteLine("PASS: " + checks + " legacy chat checks (production sender/relay fields, native escaping, settings and commands).");
            return 0;
        }
        catch (Exception error) { Console.Error.WriteLine("FAIL: " + error.Message); return 1; }
    }
}

internal sealed class Wire { internal NetHost Target; internal uint Sender; internal string Nick, Msg; }
internal sealed class Echo { internal uint Sender; internal string Nick, Msg; }
public class Human { public static readonly List<Human> all = new List<Human>(); public NetPlayer player; }
public class NetPlayer { public NetHost host; }
public static class NetChat
{
    internal static readonly List<Echo> Echoes = new List<Echo>();
    public static void OnReceive(uint id, string nick, string msg) { Echoes.Add(new Echo { Sender = id, Nick = nick, Msg = msg }); }
}
namespace Multiplayer
{
    public enum NetMsgId { Chat }
    public class NetHost { public uint hostId; public string name; public bool isReady; public object connection; }
    public class NetStream
    {
        public uint Id; public readonly List<string> Strings = new List<string>();
        public void WriteNetId(uint id) { Id = id; }
        public void Write(string text) { Strings.Add(text); }
        public NetStream Release() { return null; }
    }
    public class NetGame
    {
        public static bool isServer;
        public static NetGame instance;
        public NetHost local, server;
        public readonly List<NetHost> readyclients = new List<NetHost>();
        internal static readonly List<Wire> Wires = new List<Wire>();
        public static NetStream BeginMessage(NetMsgId id) { return new NetStream(); }
        public void SendReliable(NetHost target, NetStream stream)
        { Wires.Add(new Wire { Target = target, Sender = stream.Id, Nick = stream.Strings[0], Msg = stream.Strings[1] }); }
        public void SendReliableToServer(NetStream stream) { SendReliable(server, stream); }
        public void OnDisconnect(object connection, bool value) { throw new Exception("unexpected disconnect"); }
    }
}
namespace Steamworks
{
    public static class SteamUser { public static ulong GetSteamID() { return 1; } }
    public static class SteamFriends { public static string GetFriendPersonaName(ulong id) { return "真实名字 有空格"; } }
}
namespace YxModDll.Mod
{
    public enum ChatRecordEntryKind { PlayerChat, Tip }
    public static class ChatRecordContext { public static void MarkNextChatLine(ChatRecordEntryKind kind) { } }
    public static class ChatTranslationService { public static void QueueIncomingTranslation(string nick, string msg) { } }
    public static class YxMod { public static bool YxModServer; public static float startTime = 0; }
    public static class ChatLevel
    {
        public static string GetCurrentStageByTime(float time) { return "[关卡]"; }
        public static string GetCurrentStage(Human human) { return "[关卡]"; }
    }
    public static class UI_SheZhi
    {
        public static bool MingZiSheZhi, MingZiZiDingYi, MingZiCuTi, MingZiXieTi, FaYanSheZhi, FaYanCuTi, FaYanXieTi, pingbiyansedaima, pingbizhafang;
        public static string MingZiDaiMa, MingZiStr;
        public static int MingZiDaXiaoID = 0, MingZiYanSeID = 0, FaYanDaXiaoID = 0, FaYanYanSeID = 0;
    }
    public static class RichChatService
    {
        public static bool TryServerCommand(NetHost host, string text)
        { if (!text.StartsWith("tpa ")) return false; Chat.LastCommand = "rich:" + text; return true; }
    }
    public partial class Chat
    {
        internal static string LastCommand;
        internal static void FormatSend(string text, bool format) { FaYan(text, format, ChatRecordEntryKind.PlayerChat); }
        internal static void Relay(NetHost sender, Human human, string nick, string msg, uint? claimedId = null)
        { HandleNormalServerChat(claimedId ?? sender.hostId, nick, msg, sender, sender, human, false, null); }
        private static string SetDaXiaoYanSe(string text, int size, int color, bool mingzi)
        { return "<size=24><color=#E1FD47>" + text + "</color></size>"; }
        private static string SetTxtCuTi(string text) { return "<b>" + text + "</b>"; }
        private static string SetTxtXieTi(string text) { return "<i>" + text + "</i>"; }
        private static bool PanDuanZhaFang(string text, Human human) { return false; }
        public static void TiShi(NetHost host, string text) { }
        private static void MsgSetGongNeng(string text, NetHost host, Human human) { LastCommand = text; }
    }
}
