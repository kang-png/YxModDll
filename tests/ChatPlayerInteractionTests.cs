using System;
using Multiplayer;
using YxModDll.Mod;

// 与实际聊天处理器一起编译；替身仅记录权限提示和最终执行对象。
static class ChatPlayerInteractionTests
{
    static int checks;
    static NetHost host, guest, other;
    static Human actor, target, hostHuman;

    static void Check(bool value, string message)
    {
        checks++;
        if (!value) throw new Exception(message);
    }

    static void Reset()
    {
        host = new NetHost(); guest = new NetHost(); other = new NetHost();
        NetGame.instance = new NetGame { local = host };
        hostHuman = new Human { player = new Player { host = host } };
        actor = new Human { player = new Player { host = guest, skinUserId = "guest" } };
        target = new Human { player = new Player { host = other } };
        actor.ext.liaotiankuangquanxian = hostHuman.ext.liaotiankuangquanxian = true;
        UI.players = new[] { hostHuman, actor, target };
        UI_GongNeng.liaotiankuangquanxian_KaiGuan = true;
        UI_GongNeng.guajianxitong_KaiGuan = UI_GongNeng.chuansongxitong_KaiGuan = true;
        UI_GongNeng.kejiquanxian_KaiGuan = false;
        Chat.notice = null; Chat.allowControl = true; Chat.controlChecks = 0;
        YxMod.executions = 0; YxMod.source = YxMod.target = null; YxMod.head = false;
    }

    static void Rejected(string command, string expectedNotice)
    {
        Check(Chat.TryHandlePlayerInteractionCommand(command, guest, actor), "Command not consumed: " + command);
        Check(YxMod.executions == 0, "Rejected command executed: " + command);
        Check(Chat.notice != null && Chat.notice.Contains(expectedNotice), "Wrong rejection: " + Chat.notice);
    }

    static void Executed(string command, NetHost sender, Human senderHuman, Human expectedSource, Human expectedTarget, bool head)
    {
        Check(Chat.TryHandlePlayerInteractionCommand(command, sender, senderHuman), "Command not recognized");
        Check(YxMod.executions == 1 && YxMod.source == expectedSource && YxMod.target == expectedTarget && YxMod.head == head,
            "Incorrect execution direction: " + command);
    }

    static int Main()
    {
        try
        {
            foreach (string command in new[] { "ntp 2 3", "  NTP\t2   3  ", "tp 2 3", "TP 2 3" })
            {
                Reset(); Executed(command, guest, actor, actor, target, command.Trim().StartsWith("ntp", StringComparison.OrdinalIgnoreCase));
            }
            foreach (string text in new[] { null, "", "hello", "ntplayer 2 3", "tps 2 3", "传送 3" })
            {
                Reset(); Check(!Chat.TryHandlePlayerInteractionCommand(text, guest, actor), "Unrelated chat intercepted: " + text);
                Check(YxMod.executions == 0, "Unrelated chat executed");
            }
            foreach (string text in new[] { "ntp", "tp 2", "tp 2 3 4", "ntp x 3", "tp 2 x", "tp 0 3", "ntp 2 -1", "tp 2 2", "tp 2147483648 3" })
            {
                Reset(); Rejected(text, "格式");
            }
            Reset(); Rejected("ntp 2 99", "不存在");
            Reset(); UI_GongNeng.liaotiankuangquanxian_KaiGuan = false; Rejected("tp 2 3", "聊天框权限系统已关闭");
            Reset(); actor.ext.liaotiankuangquanxian = false; Rejected("ntp 2 3", "没有聊天框权限");
            Reset(); UI_GongNeng.guajianxitong_KaiGuan = false; Rejected("ntp 2 3", "挂件系统已关闭");
            Reset(); UI_GongNeng.chuansongxitong_KaiGuan = false; Rejected("tp 2 3", "传送系统已关闭");
            Reset(); Rejected("tp 3 2", "客机权限");
            Reset(); actor.ext.kejiquanxian = true; Rejected("ntp 3 2", "客机权限");
            Reset(); UI_GongNeng.kejiquanxian_KaiGuan = true; Rejected("tp 3 2", "客机权限");
            Reset(); UI_GongNeng.kejiquanxian_KaiGuan = actor.ext.kejiquanxian = true;
            Executed("ntp 3 2", guest, actor, target, actor, true);
            Check(Chat.controlChecks == 1, "Other-player protection was skipped");
            Reset(); UI_GongNeng.kejiquanxian_KaiGuan = actor.ext.kejiquanxian = true;
            Chat.allowControl = false; Rejected("tp 3 2", "禁止控制");
            Reset(); Executed("tp 3 2", host, hostHuman, target, actor, false);
            Reset(); actor.player.skinUserId = "developer"; Executed("tp 3 2", guest, actor, target, actor, false);
            Reset(); target.player.host = guest; Executed("ntp 3 1", guest, actor, target, hostHuman, true);
            Reset(); UI.players = new[] { hostHuman, target, actor };
            Executed("tp 3 2", guest, actor, actor, target, false);
            Console.WriteLine("PASS: " + checks + " chat interaction checks (direction, live indices, syntax, permissions and system switches)");
            return 0;
        }
        catch (Exception error) { Console.Error.WriteLine(error); return 1; }
    }
}

class Player { public NetHost host; public string skinUserId; }
class Human { public Player player; public readonly HumanExt ext = new HumanExt(); }
class HumanExt { public bool liaotiankuangquanxian, kejiquanxian; }
namespace Multiplayer
{
    class NetHost { }
    class NetGame { public static NetGame instance; public NetHost local; }
}
namespace YxModDll.Patches
{
    static class Extensions { public static HumanExt GetExt(this Human human) { return human.ext; } }
}
namespace YxModDll.Mod
{
    static class UI
    {
        public static Human[] players;
        public static Human GetHumanByListIndex(int index, bool all) { return index > 0 && index <= players.Length ? players[index - 1] : null; }
    }
    static class UI_GongNeng
    {
        public static bool liaotiankuangquanxian_KaiGuan, guajianxitong_KaiGuan, chuansongxitong_KaiGuan, kejiquanxian_KaiGuan;
    }
    public partial class Chat
    {
        internal static string notice;
        internal static bool allowControl;
        internal static int controlChecks;
        static void TiShi(NetHost host, string text) { notice = text; }
        static bool IsDeveloper(string id) { return id == "developer"; }
        static bool CanControlTarget(NetHost host, Human actor, Human target, bool developer)
        {
            controlChecks++;
            if (!allowControl) notice = "禁止控制";
            return allowControl;
        }
    }
    static class YxMod
    {
        public static int executions;
        public static Human source, target;
        public static bool head;
        public static void SetGuaJian(Human leader, Human follower) { executions++; source = follower; target = leader; head = true; }
        public static void ChuanSong(Human from, Human to) { executions++; source = from; target = to; head = false; }
    }
}
