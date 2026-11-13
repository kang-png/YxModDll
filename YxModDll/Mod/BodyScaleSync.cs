using System.Collections.Generic;
using System.Globalization;
using HffMod.Interop;
using Multiplayer;
using UnityEngine;
using YxModDll.Patches;

namespace YxModDll.Mod
{
    // 无 Mod 房主下只交换发送者自己的外观；有 Mod 房主时沿用原来的权威同步。
    internal static class BodyScaleSync
    {
        internal const string Nick = "[YxMod][scale]";
        private const string DefaultScale = "1|1|1|1|1|1|1";
        private static readonly Dictionary<uint, string> last = new Dictionary<uint, string>();
        private static float nextPublish;
        private static bool Enabled => NetGame.isNetStarted && NetGame.isClient &&
            !YxMod.YxModServer && !ModNetwork.HumanHostControls;

        internal static void Reset() { last.Clear(); nextPublish = 0; }

        internal static void Tick()
        {
            if (!Enabled) { Reset(); return; }
            if (Time.realtimeSinceStartup < nextPublish) return;
            nextPublish = Time.realtimeSinceStartup + 2f;
            var local = NetGame.instance.local;
            if (local == null) return;
            foreach (NetPlayer player in local.players)
            {
                if (player == null || player.human == null) continue;
                string state = Serialize(player.human);
                // 非默认状态定期补发，覆盖握手早于角色创建、重生和后来入房的情况。
                if (state != DefaultScale || !last.TryGetValue(player.localCoopIndex, out string previous) || previous != state)
                    Publish(player.human);
            }
        }

        internal static void Publish(Human human)
        {
            if (!Enabled || human == null || human.player == null || human.player.host != NetGame.instance.local) return;
            string state = Serialize(human);
            // 沿用 scale 的 hostId;七项缩放负载。直连时 from 区分分身，所有者来自 Steam 发送者。
            string payload = human.player.host.hostId.ToString(CultureInfo.InvariantCulture) + ";" + state;
            byte[] message = ModWire.Message(human.player.localCoopIndex, Nick, payload);
            foreach (ModPeer peer in ModChannel.Peers)
                if (peer.Negotiated && peer.Mod == "YxMod") ModChannel.Send(peer, ModWire.YxMessage, message);
            last[human.player.localCoopIndex] = state;
        }

        private static string Serialize(Human human)
        {
            var ext = human.GetExt();
            float[] values = { ext.scaleHead, ext.scaleTorso, ext.scaleLeftArm, ext.scaleRightArm,
                ext.scaleLeftLeg, ext.scaleRightLeg, ext.scaleBall };
            return string.Join("|", System.Array.ConvertAll(values, value => value.ToString("R", CultureInfo.InvariantCulture)));
        }

        internal static void Receive(ModPeer peer, uint coopIndex, string text)
        {
            if (!Enabled || peer.Mod != "YxMod" || !peer.Negotiated || text.Length > 192) return;
            string[] split = text.Split(';');
            if (split.Length != 2 || !uint.TryParse(split[0], NumberStyles.None, CultureInfo.InvariantCulture, out uint targetId)) return;
            NetHost host = ModChannel.FindHost(peer.Id);
            if (host == null || host == NetGame.instance.local || host.hostId != targetId) return;
            string[] parts = split[1].Split('|');
            if (parts.Length != 7) return;
            float[] values = new float[7];
            for (int i = 0; i < values.Length; i++)
                if (!float.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out values[i]) ||
                    float.IsNaN(values[i]) || float.IsInfinity(values[i]) || values[i] < 0.1f || values[i] > 5f) return;
            foreach (NetPlayer player in host.players)
            {
                if (player == null || player.localCoopIndex != coopIndex || player.human == null || player.human.ragdoll == null) continue;
                UI_WanJia.SetHumanScaleByPart(player.human, values[0], values[1], values[2], values[3], values[4], values[5], values[6]);
                return;
            }
        }
    }
}
