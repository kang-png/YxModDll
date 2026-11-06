using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Multiplayer;
using UnityEngine;
using YxModDll.Mod;

// 测试脚本直接编译生产代码中的缩放方法、Mod Hello 分支和入房握手入口。
static class BodyScaleSyncTests
{
    static int checks;
    static void Check(bool condition, string message)
    {
        checks++;
        if (!condition) throw new Exception(message);
    }

    static Human AddPlayer(uint id, bool mod)
    {
        var host = new NetHost { hostId = id, name = "player" + id };
        var human = new Human();
        var player = new NetPlayer { host = host, human = human };
        human.player = player;
        human.ext.isClient = mod;
        host.players.Add(player);
        NetGame.instance.players.Add(player);
        NetGame.instance.readyclients.Add(host);
        return human;
    }

    static string Payload(uint id, params float[] parts)
        => id + ";" + string.Join("|", parts.Select(v => v.ToString(CultureInfo.CurrentCulture)));

    static void CheckSnapshot(NetHost receiver, params string[] expected)
    {
        Chat.sent.Clear();
        UI_WanJia.SyncCurrentScaleStatesToClient(receiver);
        Check(Chat.sent.All(m => m.host == receiver && m.nick == Chat.YxModMsgStr("scale")), "Snapshot went to another client");
        Check(Chat.sent.Select(m => m.payload).SequenceEqual(expected), "Snapshot did not match current scales");
    }

    static int Main()
    {
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            NetGame.instance = new NetGame();
            NetGame.isServer = true;
            var owner = AddPlayer(1, true);
            var guest = AddPlayer(2, true);
            var vanilla = AddPlayer(3, false);
            var late = AddPlayer(4, false);

            // 全员预设走 ScaleSync，必须先记住参数，再广播真正应用的值。
            UI_WanJia.ChangeScale(owner, 1.7f, 1, 1.2f, 1.2f, 1.2f, 1.2f, 1.2f);
            string bigHead = Payload(1, 1.7f, 1, 1.2f, 1.2f, 1.2f, 1.2f, 1.2f);
            Check(owner.ext.scaleHead == 1.7f && owner.ext.scaleBall == 1.2f, "Preset was not saved");
            Check(Chat.sent.Count == 2 && Chat.sent.All(m => m.payload == bigHead), "Live preset broadcast has stale parameters or vanilla recipients");
            Check(owner.ragdoll.partHead.transform.localScale.x == 1.7f && owner.ragdoll.partLeftHand.transform.localScale.x == 1.2f, "Preset was not applied");

            UI_WanJia.SetHumanScaleByPart(guest, 0.7f, 1.1f, 1.4f, 1.5f, 0.8f, 0.9f, 1.3f);
            string guestScale = Payload(2, 0.7f, 1.1f, 1.4f, 1.5f, 0.8f, 0.9f, 1.3f);
            Check(guest.ragdoll.partWaist.transform.localScale.x == 1.1f && guest.ragdoll.partRightFoot.transform.localScale.x == 0.9f, "Body parts were not applied");
            CheckSnapshot(late.player.host);
            CheckSnapshot(vanilla.player.host);
            CheckSnapshot(null);

            // 真正的 Hello 分支确认 Mod 后，应补发房主与其他客机的变形。
            Chat.sent.Clear();
            Chat.ReceiveHello(late.player.host, "[YxMod]", "");
            Check(late.ext.isClient, "Hello did not identify Mod client");
            Check(Chat.sent.Where(m => m.nick == Chat.YxModMsgStr("scale")).Select(m => m.payload).SequenceEqual(new[] { bigHead, guestScale }), "Hello missed existing deformation");
            Check(Chat.sent.All(m => m.host == late.player.host), "Hello replay broadcast to existing clients");

            UI_WanJia.SetHumanScaleByPart(owner, rightArm: 2.1f);
            bigHead = Payload(1, 1.7f, 1, 1.2f, 2.1f, 1.2f, 1.2f, 1.2f);
            CheckSnapshot(late.player.host, bigHead, guestScale);
            Check(owner.ext.scaleHead == 1.7f && owner.ext.scaleRightArm == 2.1f, "Partial update reset other parts");

            UI_WanJia.ChangeScale(owner, 1, 1, 1, 1, 1, 1, 1);
            CheckSnapshot(late.player.host, guestScale);
            // 已离开的玩家不能残留在补发里；空 Human 尚未生成时跳过。
            NetGame.instance.players.Remove(guest.player);
            NetGame.instance.players.Add(new NetPlayer());
            CheckSnapshot(late.player.host);

            // 非房主不发送补同步；正常客机修改仍发送原来的七参数协议。
            NetGame.isServer = false;
            CheckSnapshot(late.player.host);
            NetGame.isClient = true;
            YxMod.YxModServer = true;
            UI_WanJia.ChangeScale(owner, head: 0.4f);
            Check(Chat.clientPayload == Payload(1, 0.4f, 1, 1, 1, 1, 1, 1), "Client request format changed");

            // 关闭进出提示也必须照常识别 Mod；分身添加不重复握手。
            Chat.JinRuLiKai_XiaoXi = false;
            Chat.hellos = Chat.welcomes = 0;
            JoinEntry.PlayerJoined(late.player.host);
            Check(Chat.hellos == 1 && Chat.welcomes == 0, "Join toggle blocked Mod handshake");
            Chat.JinRuLiKai_XiaoXi = true;
            JoinEntry.PlayerJoined(late.player.host);
            Check(Chat.hellos == 2 && Chat.welcomes == 1, "Enabled join tips changed handshake count");
            JoinEntry.PlayerJoined(new NetHost { name = "RequestAddPlayer" });
            Check(Chat.hellos == 2 && Chat.welcomes == 1, "Coop add triggered join handshake");

            Console.WriteLine("PASS: " + checks + " body scale checks (Hello replay, preset state, partial changes, reset, recipients and join toggle)");
            return 0;
        }
        catch (Exception error) { Console.Error.WriteLine(error); return 1; }
    }
}

class Human
{
    public NetPlayer player;
    public readonly HumanExt ext = new HumanExt();
    public readonly Ragdoll ragdoll = new Ragdoll();
}
class HumanExt
{
    public bool isClient, kejiquanxian;
    public float scaleHead = 1, scaleTorso = 1, scaleLeftArm = 1, scaleRightArm = 1,
        scaleLeftLeg = 1, scaleRightLeg = 1, scaleBall = 1;
}
class Part { public readonly Transform transform = new Transform(); }
class Ragdoll
{
    public readonly Part partHead = new Part(), partChest = new Part(), partWaist = new Part(), partHips = new Part(),
        partLeftArm = new Part(), partLeftForearm = new Part(), partLeftHand = new Part(),
        partRightArm = new Part(), partRightForearm = new Part(), partRightHand = new Part(),
        partLeftThigh = new Part(), partLeftLeg = new Part(), partLeftFoot = new Part(),
        partRightThigh = new Part(), partRightLeg = new Part(), partRightFoot = new Part(), partBall = new Part();
}
namespace UnityEngine
{
    struct Vector3
    {
        public float x;
        public static Vector3 one => new Vector3 { x = 1 };
        public static Vector3 operator *(Vector3 value, float scale) => new Vector3 { x = value.x * scale };
    }
    class Transform { public Vector3 localScale = Vector3.one; }
}
namespace Multiplayer
{
    class NetPlayer { public NetHost host; public Human human; }
    class NetHost { public uint hostId; public string name; public readonly List<NetPlayer> players = new List<NetPlayer>(); }
    class NetGame
    {
        public static NetGame instance;
        public static bool isServer, isClient;
        public readonly List<NetPlayer> players = new List<NetPlayer>();
        public readonly List<NetHost> readyclients = new List<NetHost>();
    }
}
namespace YxModDll.Patches
{
    static class Extensions { public static HumanExt GetExt(this Human human) => human.ext; }
}
namespace YxModDll.Mod
{
    static class BodyScaleVisual { internal static void Sync(Human human) { } }
    static partial class UI_WanJia
    {
        static bool KeJiZiJi() => true;
        static bool IsDeveloperClient() => false;
        public static void ChangeScale(Human human, float? head = null, float? torso = null, float? leftArm = null,
            float? rightArm = null, float? leftLeg = null, float? rightLeg = null, float? ball = null)
            => ScaleSync(human, head, torso, leftArm, rightArm, leftLeg, rightLeg, ball);
    }
    class Sent { public NetHost host; public string nick, payload; }
    static partial class Chat
    {
        public static readonly List<Sent> sent = new List<Sent>();
        public static string clientPayload;
        public static bool JinRuLiKai_XiaoXi;
        public static int hellos, welcomes;
        public static string YxModMsgStr(string key) => "[YxMod:" + key + "]";
        public static void SendYxModMsgServer(NetHost host, string nick, string payload) => sent.Add(new Sent { host = host, nick = nick, payload = payload });
        public static void SendYxModMsgClient(string nick, string payload) { clientPayload = payload; }
        public static void YxModHelloServer(NetHost client) { hellos++; }
        public static void TiShi(string message, TiShiMsgId kind) { }
        public static void SendTiShiStr(NetHost client) { welcomes++; }
    }
    enum TiShiMsgId { Join }
    static class YxMod
    {
        public static bool YxModServer, KeJiQuanXian;
        public static void SyncCurrentHeatVisionVisualStatesToClient(NetHost client) { }
        public static void SyncCurrentWebsVisualStatesToClient(NetHost client) { }
    }
    static class KeJiQuanXianJiYi { public static void ApplyRememberedPermission(Human human) { } }
    static class SessionMapPoints { public static void SendSnapshot(NetHost client) { } }
    static class HideAndSeek { public static bool hideAndSeekMod; }
    static class HideAndSeekChange { public static bool hideAndSeekMod; }
}
