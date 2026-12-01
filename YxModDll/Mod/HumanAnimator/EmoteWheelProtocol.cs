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
        }

        internal static void Receive(ModPeer peer, byte command, byte[] payload)
        {
            if (command != ModWire.PlayEmote || !IsHostRoom || !Supported(peer) || payload.Length != 6 || payload[5] > 1) return;
            int number = payload[4];
            if (number != 0 && number != SetYMode && !EmoteCatalog.TryGet(number, out _)) return;
            NetHost sender = ModChannel.FindHost(peer.Id);
            if (sender == null || !sender.isReady) return;
            uint playerId = ModWire.ReadUInt(payload, 0);
            foreach (NetPlayer player in sender.players)
            {
                if (player == null || player.host != sender || player.netId != playerId || player.human == null) continue;
                PlayAnimator.RequestWheel(player.human, number, payload[5] == 1);
                return;
            }
        }
    }
}
