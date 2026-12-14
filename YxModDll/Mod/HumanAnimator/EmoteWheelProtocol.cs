using HffMod.Interop;
using Multiplayer;
using YxModDll.Patches;

namespace YxModDll.Mod.HumanAnimator
{
    internal static class EmoteWheelProtocol
    {
        internal const byte SetYMode = 255;
        internal static bool IsHostRoom => NetGame.isServer &&
            (App.state == AppSate.ServerLobby || App.state == AppSate.ServerPlayLevel);

        private static ModPeer Server => NetGame.isClient ? ModChannel.Get(ModChannel.ServerId) : null;
        private static bool Supported(ModPeer peer) => peer != null && peer.Mod == "YxMod" && peer.Supports(ModCaps.EmoteWheel);
        internal static bool Available => IsHostRoom || ((App.state == AppSate.ClientLobby || App.state == AppSate.ClientPlayLevel) && Supported(Server));

        internal static void Select(Human actor, int number, bool layered)
        {
            if (!Available || actor == null || actor.player == null || actor.player.host != NetGame.instance.local) return;
            if (IsHostRoom)
            {
                PlayAnimator.RequestWheel(actor, number, layered);
                return;
            }
            byte[] payload = ModWire.Join(ModWire.UInt(actor.player.netId), new byte[] { (byte)number, layered ? (byte)1 : (byte)0 });
            if (!ModChannel.Send(Server, ModWire.PlayEmote, payload))
                RichChatService.Notice(NetGame.instance.local, "表情请求发送失败。");
            else if (number == SetYMode)
                actor.GetExt().layeredY = layered;
            else PoseScalePlayback.End(actor);
        }

        internal static void SelectPose(Human actor, FavoritePose pose, bool layered)
        {
            if (!Available || actor == null || actor.player == null || actor.player.host != NetGame.instance.local) return;
            if (IsHostRoom)
                PlayAnimator.RequestWheel(actor, 0, layered, FavoritePose.Decode(pose.Data), pose.Scales);
            else if (!Server.Supports(ModCaps.FavoritePose))
                RichChatService.Notice(NetGame.instance.local, "当前房主的版本不支持收藏姿势。");
            else if (!ModChannel.Send(Server, ModWire.PlayEmote, ModWire.Join(ModWire.UInt(actor.player.netId),
                new byte[] { PoseNumber, layered ? (byte)1 : (byte)0 }, pose.Data)))
                RichChatService.Notice(NetGame.instance.local, "姿势请求发送失败。");
            else
            {
                PoseScalePlayback.End(actor);
                PoseScalePlayback.Begin(actor, pose.Scales, layered);
            }
        }

        private const byte PoseNumber = 254;
        internal static void Receive(ModPeer peer, byte command, byte[] payload)
        {
            if (command != ModWire.PlayEmote || !IsHostRoom || !Supported(peer) || payload == null || payload.Length < 6 || payload[5] > 1) return;
            int number = payload[4];
            if (number == PoseNumber)
            {
                if (!peer.Supports(ModCaps.FavoritePose) || payload.Length != 6 + FavoritePose.FrameBytes) return;
            }
            else if (payload.Length != 6 || (number != 0 && number != SetYMode && !EmoteCatalog.TryGet(number, out _))) return;
            NetHost sender = ModChannel.FindHost(peer.Id);
            if (sender == null || !sender.isReady) return;
            uint playerId = ModWire.ReadUInt(payload, 0);
            foreach (NetPlayer player in sender.players)
            {
                if (player == null || player.host != sender || player.netId != playerId || player.human == null) continue;
                if (number == PoseNumber)
                {
                    var frame = FavoritePose.Decode(payload, 6);
                    if (frame != null) PlayAnimator.RequestWheel(player.human, number, payload[5] == 1, frame);
                }
                else PlayAnimator.RequestWheel(player.human, number, payload[5] == 1);
                return;
            }
        }
    }
}
