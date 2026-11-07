using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Multiplayer;
using YxModDll.Mod;

// Compile the production parser/history/router against a small deterministic
// room. This exercises ownership and wire behavior without loading Unity.
internal static class ChatTests
{
    private static int checks;
    private static void Check(bool result, string name)
    { if (!result) throw new Exception(name); checks++; }
    private static RichChatMessage Parse(string json, bool hide = false)
    {
        Check(RichChatMessage.TryParse(json, hide, out RichChatMessage message, out string error), "parse: " + error);
        return message;
    }
    private static void Reject(string json)
    { Check(!RichChatMessage.TryParse(json, false, out RichChatMessage ignored, out string error) && !string.IsNullOrEmpty(error), "reject invalid JSON: " + json.Substring(0, Math.Min(60, json.Length))); }
    public static int Main()
    {
        try
        {
            History(); Components(); Layout(); Routing(); Invitations();
            Console.WriteLine("PASS: " + checks + " chat checks (history, JSON, routing, invitation ownership/expiry/permissions).");
            return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine("FAIL: " + ex); return 1; }
    }

    private static void History()
    {
        var h = new ChatInputHistory();
        Check(h.Move("草稿", true) == "草稿", "empty history keeps draft");
        h.Remember("第一条"); h.Remember("第二条👨‍👩‍👧‍👦"); h.Remember("第二条👨‍👩‍👧‍👦");
        Check(h.Move("尚未发送😀", true) == "第二条👨‍👩‍👧‍👦", "latest entry");
        Check(h.Move("第二条👨‍👩‍👧‍👦", true) == "第一条", "older entry and consecutive dedup");
        Check(h.Move("第一条", true) == "第一条", "oldest boundary");
        Check(h.Move("第一条", false) == "第二条👨‍👩‍👧‍👦", "newer entry");
        Check(h.Move("第二条👨‍👩‍👧‍👦", false) == "尚未发送😀", "restore draft");
        Check(h.Move("尚未发送😀", false) == "尚未发送😀", "newest boundary");
        h.Move("draft", true);
        Check(h.Move("edited recall", true) == "第二条👨‍👩‍👧‍👦", "editing recalled entry starts new navigation");
        Check(h.Move("第二条👨‍👩‍👧‍👦", false) == "edited recall", "restore edited draft");
        h.Remember("  "); h.Reset();
        Check(h.Move("fresh", false) == "fresh", "new activation resets navigation");
        for (int i = 0; i < 120; i++) h.Remember("entry" + i);
        string value = "draft";
        for (int i = 0; i < 110; i++) value = h.Move(value, true);
        Check(value == "entry20", "history capacity is 100");
    }

    private static void Components()
    {
        RichChatMessage m = Parse("{\"text\":\"中文😀\",\"color\":\"gold\",\"bold\":true,\"hoverEvent\":{\"action\":\"show_text\",\"contents\":{\"text\":\"说明\",\"extra\":[{\"text\":\"\\n第二行\"}]}},\"extra\":[{\"text\":\"链接\",\"bold\":false,\"clickEvent\":{\"action\":\"open_url\",\"value\":\"https://example.com/a?q=1\"}}]}");
        Check(m.PlainText == "中文😀链接", "plain text flattens components");
        Check(m.Text.Contains("<b>中文😀</b>") && !m.Text.Contains("<b>链接"), "style inheritance and explicit false");
        RichChatSpan link = m.Spans.Single(s => s.Action == "open_url");
        Check(m.Text.Substring(link.Start, link.End - link.Start) == "链接", "component source range");
        Check(link.Hover == "说明\n第二行", "nested hover contents inherited");
        int oldStart = link.Start; m.Prefix("<b>名字</b> ", "player");
        Check(link.Start == oldStart + 10 && m.Text.Substring(link.Start, link.End - link.Start) == "链接", "prefix shifts source ranges");
        Check(m.Spans.Single(s => s.Action == "player").Start == 0, "name range");
        m = Parse("[{\"text\":\"A\",\"color\":\"#aabbcc\"},\"中文😀\"]", true);
        Check(m.Text == "A中文😀", "color blocking preserves text");
        m = Parse("{\"text\":\"<b>literal</b>\"}");
        Check(m.PlainText == "<b>literal</b>" && !m.Text.Contains("<b>"), "JSON literal cannot inject Unity tags");
        m = RichChatMessage.FromText("看 https://example.com/a?q=1。 http://example.org/test)");
        Check(m.Spans.Count == 2 && m.Spans.All(s => !s.Value.EndsWith("。") && !s.Value.EndsWith(")")), "auto URLs trim sentence punctuation");
        Check(RichChatMessage.TryUrl("https://example.com/路径", out string url) && url.Contains("example.com"), "unicode HTTP URL");
        foreach (string bad in new[] { "javascript:alert(1)", "file:///C:/Windows", "steam://run/1", "https://name:pass@example.com", "https://example.com/\nnext", "http://", "https://exam ple.com" })
            Check(!RichChatMessage.TryUrl(bad, out url), "reject unsafe/non-HTTP URL: " + bad);
        Reject("{\"text\":\"A\",\"text\":\"B\"}"); Reject("{\"text\":4}"); Reject("{\"text\":\"A\",\"bold\":\"true\"}");
        Reject("{\"text\":\"A\",\"color\":\"#xxx\"}"); Reject("{\"text\":\"A\",\"extra\":{}}"); Reject("{}"); Reject("[null]");
        Reject("{\"text\":\"A\",\"clickEvent\":{\"action\":\"run_command\",\"value\":\"/tp 1 2\"}}");
        Reject("{\"text\":\"A\",\"clickEvent\":{\"action\":\"open_url\",\"value\":\"file:///tmp\"}}");
        Reject("{\"text\":\"A\",\"hoverEvent\":{\"action\":\"show_item\",\"value\":\"x\"}}");
        Reject("{\"text\":" + RichChatMessage.Quote(new string('a', 2049)) + "}");
        Reject(new string('[', 20) + "\"x\"" + new string(']', 20));
        string token = Guid.NewGuid().ToString("N");
        Check(RichChatMessage.IsAllowedAction("run_command", "/tpaccept " + token), "allow invitation click");
        Check(!RichChatMessage.IsAllowedAction("run_command", "/tpaccept " + token + "\n/help"), "reject multiple click commands");
        Check(!RichChatMessage.IsAllowedAction("run_command", "/tpaccept"), "click acceptance must identify its invitation");
        Check(RichChatMessage.IsAllowedAction("suggest_command", "/warp test") && RichChatMessage.IsAllowedAction("copy_to_clipboard", "中文😀"), "suggest and copy actions");
        string quoted = "\"\\\n\t中文😀";
        Check(Parse(RichChatMessage.Quote(quoted)).PlainText == quoted, "JSON string quoting round trip");
    }

    private static void Layout()
    {
        RichChatMessage message = Parse("{\"text\":\"前文 \",\"hoverEvent\":{\"action\":\"show_text\",\"value\":\"父级说明\"},\"extra\":[{\"text\":\"中文👨‍👩‍👧‍👦跨行链接\",\"color\":\"aqua\",\"clickEvent\":{\"action\":\"open_url\",\"value\":\"https://example.com\"}},{\"text\":\" 后文\"}]}");
        message.Prefix("<color=#ABCDEF>名字</color> ", "name");
        var initial = new YxModDll.Mod.Emoji.EmojiStyle { Size = 16, Color = 0xFFFFFFFF };
        var layout = YxModDll.Mod.Emoji.EmojiLayout.Build(message.Text, initial, 64, true, true, (text, style) => 16);
        RichChatSpan link = message.Spans.Single(s => s.Action == "open_url");
        var linkUnits = layout.Units.Where(u => u.Start >= link.Start && u.Start < link.End).ToArray();
        Check(linkUnits.Select(u => u.Line).Distinct().Count() > 1, "interactive label wraps across lines");
        Check(linkUnits.Any(u => u.Text == "👨‍👩‍👧‍👦"), "family emoji remains one layout unit");
        foreach (var unit in linkUnits)
        {
            Check(message.SpanAt(unit.Start) == link, "wrapped glyph and emoji hit the same link span");
            layout.Caret(unit.Start, out float x, out float y, out float height);
            Check(x == unit.X && y == unit.Y && height == unit.Height, "glyph hit rectangle matches rendered line");
        }
        Check(message.SpanAt(link.End)?.Action != "open_url", "exclusive link end does not capture following text");
        Check(message.SpanAt(0)?.Action == "player", "formatted name has separate action");
        message = Parse("{\"text\":\"查看 https://example.com\",\"hoverEvent\":{\"action\":\"show_text\",\"value\":\"说明\"}}");
        int at = message.Text.IndexOf("https", StringComparison.Ordinal);
        Check(message.SpanAt(at)?.Action == "open_url", "automatic URL takes priority over inherited hover");
    }

    private static NetHost AddHost(uint id, string name)
    {
        var host = new NetHost { hostId = id, name = name, isReady = true };
        var player = new NetPlayer { host = host, skinUserId = id.ToString() };
        player.human = new Human { player = player }; host.players.Add(player);
        NetGame.instance.readyclients.Add(host); return host;
    }
    private static NetHost Room()
    {
        NetGame.isNetStarted = true; NetGame.isServer = true; NetGame.isClient = NetGame.isLocal = false;
        NetGame.instance = new NetGame();
        NetHost host = AddHost(1, "房主"); NetGame.instance.readyclients.Remove(host);
        NetGame.instance.local = NetGame.instance.server = host;
        Game.currentLevel = new object(); UnityEngine.Time.unscaledTime += 100;
        RichChatService.TickSession(); Clear(); return host;
    }
    private static void Clear() { Chat.Wires.Clear(); Chat.Notices.Clear(); NetGame.Legacy.Clear(); YxMod.Teleports.Clear(); YxModDll.Mod.Emoji.HookNetChat.Lines.Clear(); Chat.Denied.Clear(); }
    private static void Cap(NetHost host) { RichChatService.ReceiveServer(host, Chat.YxModMsgStr("richchatcaps"), "1"); }
    private static void Routing()
    {
        NetHost host = Room(), modern = AddHost(2, "新版"), old = AddHost(3, "旧版");
        Cap(modern);
        RichChatService.TrySendCommand("/json {\"text\":\"正文\",\"hoverEvent\":{\"action\":\"show_text\",\"value\":\"说明\"}}");
        Check(Chat.Wires.Count(w => w.Target == modern && w.Nick == Chat.YxModMsgStr("richchatline")) == 1, "rich payload to capable peer");
        Check(Chat.Wires.All(w => w.Target != old), "no rich protocol to old peer");
        Check(NetGame.Legacy.Count == 1 && NetGame.Legacy[0].Target == old && NetGame.Legacy[0].Strings.Last() == "正文", "readable old-peer fallback");
        Check(YxModDll.Mod.Emoji.HookNetChat.Lines.Count == 1, "one local echo");
        Clear();
        RichChatService.ReceiveServer(old, Chat.YxModMsgStr("richchatrequest"), "{\"text\":\"forged\"}");
        Check(YxModDll.Mod.Emoji.HookNetChat.Lines.Count == 0, "unnegotiated peer request ignored");
        RichChatService.ReceiveServer(modern, Chat.YxModMsgStr("richchatrequest"), "{\"text\":\"client\",\"sender\":1}");
        Check(YxModDll.Mod.Emoji.HookNetChat.Lines.Single().Sender == modern.hostId, "sender comes from connection");
        UnityEngine.Time.unscaledTime += 1;
        Clear(); Chat.Allow = false;
        RichChatService.ReceiveServer(modern, Chat.YxModMsgStr("richchatrequest"), "{\"text\":\"blocked\"}");
        Check(YxModDll.Mod.Emoji.HookNetChat.Lines.Count == 0 && NetGame.Legacy.Count == 0, "host-side visible-text filtering");
        Chat.Allow = true;
        Room(); NetHost remote = NetGame.instance.local; NetHost me = AddHost(5, "客机");
        NetGame.instance.readyclients.Clear(); NetGame.instance.local = me; NetGame.instance.server = remote;
        NetGame.isServer = false; NetGame.isClient = true; RichChatService.TickSession(); Clear();
        RichChatService.ReceiveClient(Chat.YxModMsgStr("richchatline"), "1\n{\"text\":\"before caps\"}");
        Check(YxModDll.Mod.Emoji.HookNetChat.Lines.Count == 0, "ignore rich lines before capability handshake");
        RichChatService.TrySendCommand("/json {\"text\":\"plain fallback\"}");
        Check(Chat.Plain == "plain fallback", "old-host fallback");
        RichChatService.ReceiveClient(Chat.YxModMsgStr("richchatcaps"), "1");
        Check(RichChatService.ServerSupported && Chat.Wires.Any(w => w.Nick == Chat.YxModMsgStr("richchatcaps")), "capability reply");
        Clear(); RichChatService.TrySendCommand("/json {\"text\":\"send rich\"}");
        Check(Chat.Wires.Single().Nick == Chat.YxModMsgStr("richchatrequest"), "new client submits dedicated request");
        RichChatService.ReceiveClient(Chat.YxModMsgStr("richchatline"), "1\n{\"text\":\"received\"}");
        Check(YxModDll.Mod.Emoji.HookNetChat.Lines.Single().Text == "received", "client renders server delivery");
        Room(); Check(!RichChatService.ServerSupported, "new room clears old server capability");
    }

    private static string Invite(string command)
    {
        Chat.Wires.Clear(); RichChatService.TrySendCommand(command);
        string wire = Chat.Wires.Last(w => w.Nick == Chat.YxModMsgStr("richchatnotice")).Payload;
        Match match = Regex.Match(wire, @"/tpaccept ([a-f0-9]{32})");
        Check(match.Success, "issued ticket has random token");
        string json = wire.Substring(wire.IndexOf('\n') + 1);
        Check(RichChatMessage.TryParse(json, false, out RichChatMessage message, out string error) && message.Spans.Count(s => s.Action == "run_command") == 2, "server invitation is valid clickable JSON");
        return match.Groups[1].Value;
    }
    private static void Respond(NetHost host, string token, string verb = "tpaccept")
    { UnityEngine.Time.unscaledTime += 1; RichChatService.ReceiveServer(host, Chat.YxModMsgStr("richchatcommand"), verb + " " + token); }
    private static void Invitations()
    {
        NetHost a = Room(), b = AddHost(2, "乙"), c = AddHost(3, "丙"); Cap(b); Cap(c);
        string id = Invite("/tpa 2");
        Respond(c, id); Check(YxMod.Teleports.Count == 0, "third party cannot accept someone else's invite");
        Respond(b, id); Check(YxMod.Teleports.Count == 1 && YxMod.Teleports[0].Item1 == a.players[0].human && YxMod.Teleports[0].Item2 == b.players[0].human, "tpa moves requester after recipient consent");
        Respond(b, id); Check(YxMod.Teleports.Count == 1, "consumed ticket cannot replay");
        YxMod.Teleports.Clear(); id = Invite("/tpahere 2"); Respond(b, id);
        Check(YxMod.Teleports.Single().Item1 == b.players[0].human && YxMod.Teleports.Single().Item2 == a.players[0].human, "tpahere moves accepting recipient");
        YxMod.Teleports.Clear();
        NetGame.instance.readyclients.Reverse();
        id = Invite("/tpa @2#0"); Respond(b, id);
        Check(YxMod.Teleports.Single().Item2 == b.players[0].human, "name-menu identity survives player-list reordering");
        NetGame.instance.readyclients.Reverse();
        YxMod.Teleports.Clear(); id = Invite("/tpa 2"); Respond(b, id, "tpdeny"); Respond(b, id);
        Check(YxMod.Teleports.Count == 0, "declined invitation cannot later execute");
        id = Invite("/tpa 2"); UnityEngine.Time.unscaledTime += 61; Respond(b, id);
        Check(YxMod.Teleports.Count == 0, "expired invitation rejected");
        id = Invite("/tpa 2"); Game.currentLevel = new object(); Respond(b, id);
        Check(YxMod.Teleports.Count == 0, "changing level invalidates invitations");
        id = Invite("/tpa 2"); NetGame.currentLevelInstanceID++; Respond(b, id);
        Check(YxMod.Teleports.Count == 0, "restarting same level invalidates invitations");
        id = Invite("/tpa 2"); Chat.Denied.Add(a); Respond(b, id);
        Check(YxMod.Teleports.Count == 0, "sender permission rechecked on acceptance"); Chat.Denied.Clear();
        id = Invite("/tpahere 2"); Chat.Denied.Add(b); Respond(b, id);
        Check(YxMod.Teleports.Count == 0, "moving recipient permission rechecked"); Chat.Denied.Clear();
        id = Invite("/tpa 2"); NetPlayer previous = b.players[0]; b.players.Clear();
        var replacement = new NetPlayer { host = b }; replacement.human = new Human { player = replacement }; b.players.Add(replacement);
        Respond(b, id); Check(YxMod.Teleports.Count == 0, "player replacement invalidates ticket");
        id = Invite("/tpa 2"); b.isReady = false; Respond(b, id);
        Check(YxMod.Teleports.Count == 0, "disconnected recipient rejected"); b.isReady = true;
        Cap(b); id = Invite("/tpa 2"); string newer = Invite("/tpa 2"); Respond(b, id);
        Check(YxMod.Teleports.Count == 0 && id != newer, "replacement invite invalidates old token"); Respond(b, newer);
        Check(YxMod.Teleports.Count == 1, "replacement ticket can execute");
        YxMod.Teleports.Clear(); Invite("/tpa 2"); Invite("/tpa 3");
        // Same recipient, multiple senders: require an explicit selection.
        UnityEngine.Time.unscaledTime += 1;
        RichChatService.ReceiveServer(c, Chat.YxModMsgStr("richchatcommand"), "tpa 2");
        UnityEngine.Time.unscaledTime += 1;
        RichChatService.ReceiveServer(b, Chat.YxModMsgStr("richchatcommand"), "tpaccept");
        Check(YxMod.Teleports.Count == 0 && Chat.Notices.Last().Contains("多个邀请"), "ambiguous acceptance requires ticket");
    }
}

namespace UnityEngine
{
    internal static class Time { internal static float unscaledTime; }
    internal static class Debug { internal static void LogWarning(string text) { } }
}
internal static class Game { internal static object currentLevel; }
internal sealed class Human { internal NetPlayer player; }
namespace Multiplayer
{
    internal enum NetMsgId { Chat }
    internal sealed class NetHost { internal uint hostId; internal string name; internal bool isReady; internal List<NetPlayer> players = new List<NetPlayer>(); }
    internal sealed class NetPlayer { internal NetHost host; internal Human human; internal string skinUserId; }
    internal sealed class NetStream
    {
        internal NetHost Target; internal uint Sender; internal List<string> Strings = new List<string>();
        internal void WriteNetId(uint id) { Sender = id; }
        internal void Write(string text) { Strings.Add(text); }
        internal NetStream Release() { return this; }
    }
    internal sealed class NetGame
    {
        internal static bool isNetStarted, isServer, isClient, isLocal;
        internal static byte currentLevelInstanceID;
        internal static NetGame instance;
        internal NetHost local, server;
        internal List<NetHost> readyclients = new List<NetHost>();
        internal static List<NetStream> Legacy = new List<NetStream>();
        internal NetHost FindAnyHost(uint id) { return local != null && local.hostId == id ? local : server != null && server.hostId == id ? server : readyclients.FirstOrDefault(p => p.hostId == id); }
        internal static NetStream BeginMessage(NetMsgId id) { return new NetStream(); }
        internal void SendReliable(NetHost host, NetStream stream) { stream.Target = host; Legacy.Add(stream); }
    }
}
namespace YxModDll.Mod
{
    internal enum TiShiMsgId { Null }
    internal static class UI_SheZhi { internal static bool pingbiyansedaima = false; }
    internal static class UI
    {
        internal static Human GetHumanByListIndex(int index, bool all)
        {
            List<NetHost> hosts = new[] { NetGame.instance.local }.Concat(NetGame.instance.readyclients).ToList();
            return index > 0 && index <= hosts.Count ? hosts[index - 1].players.FirstOrDefault()?.human : null;
        }
    }
    internal static class Chat
    {
        internal sealed class Wire { internal NetHost Target; internal string Nick, Payload; }
        internal static readonly List<Wire> Wires = new List<Wire>();
        internal static readonly List<string> Notices = new List<string>();
        internal static readonly HashSet<NetHost> Denied = new HashSet<NetHost>();
        internal static bool Allow = true;
        internal static string Plain;
        internal static string YxModMsgStr(string text) { return "yx:" + text; }
        internal static string GetHumanTargetToken(Human human) { return human.player.skinUserId + "#0"; }
        internal static Human ResolveRepresentativeHumanByTargetToken(string token)
        { return new[] { NetGame.instance.local }.Concat(NetGame.instance.readyclients).SelectMany(h => h.players).Where(p => p.human != null && GetHumanTargetToken(p.human) == token).Select(p => p.human).FirstOrDefault(); }
        internal static void SendYxModMsgServer(NetHost host, string nick, string text) { Wires.Add(new Wire { Target = host, Nick = nick, Payload = text }); }
        internal static void SendYxModMsgClient(string nick, string text) { SendYxModMsgServer(NetGame.instance.server, nick, text); }
        internal static void TiShi(NetHost host, string text, TiShiMsgId kind) { Notices.Add(text); }
        internal static void SendPlainChatMessage(string text) { Plain = text; }
        internal static bool AllowRichPlayerChat(NetHost host, string text) { return Allow; }
        internal static bool CanUsePointTeleport(NetHost host, Human human, out string reason) { reason = "permission denied"; return !Denied.Contains(host); }
    }
    internal static class YxMod
    {
        internal static readonly List<Tuple<Human, Human>> Teleports = new List<Tuple<Human, Human>>();
        internal static void ChuanSong(Human source, Human target) { Teleports.Add(Tuple.Create(source, target)); }
    }
}
namespace YxModDll.Mod.Emoji
{
    internal static class HookNetChat
    {
        internal sealed class Line { internal uint Sender; internal string Text; }
        internal static readonly List<Line> Lines = new List<Line>();
        internal static void ReceiveRich(uint sender, string name, RichChatMessage message, bool notice)
        {
            Lines.Add(new Line { Sender = sender, Text = message.PlainText });
            // The UI attaches a sender prefix; forwarding must keep the body.
            if (!notice) message.PlainText = name + " " + message.PlainText;
        }
    }
}
