using Multiplayer;
using UnityEngine;
using YxModDll.Patches;

namespace YxModDll.Mod.HumanAnimator
{
    // The sender owns this temporary override. Existing hosts already apply and relay the seven scale values.
    internal sealed class PoseScalePlayback : MonoBehaviour
    {
        private Human actor;
        private NetHost room;
        private float[] original;
        private bool client, layered;
        private int grabButtons;

        private static bool CanAddress(Human human)
        {
            var host = human.player?.host;
            // Both ends of the old scale protocol address the last player on a connection.
            return host != null && host == NetGame.instance.local && host.players.Count > 0 &&
                host.players[host.players.Count - 1] == human.player;
        }

        internal static void Begin(Human human, float[] scales, bool layered)
        {
            if (scales == null) return;
            if (!CanAddress(human) || (NetGame.isClient && !YxMod.YxModServer))
            {
                RichChatService.Notice(NetGame.instance.local, "已播放姿势，当前连接无法单独同步此角色的缩放。");
                return;
            }
            var state = human.GetComponent<PoseScalePlayback>() ?? human.gameObject.AddComponent<PoseScalePlayback>();
            var ext = human.GetExt();
            state.actor = human;
            state.client = NetGame.isClient;
            state.room = state.client ? NetGame.instance.server : NetGame.instance.local;
            state.layered = layered;
            state.grabButtons = Buttons(human);
            state.original = new[] { ext.scaleHead, ext.scaleTorso, ext.scaleLeftArm, ext.scaleRightArm,
                ext.scaleLeftLeg, ext.scaleRightLeg, ext.scaleBall };
            state.enabled = true;
            UI_WanJia.ScaleSync(human, scales[0], scales[1], scales[2], scales[3], scales[4], scales[5],
                scales[6] == 0 ? ext.scaleBall : scales[6]);
        }

        internal static void End(Human human)
        {
            var state = human.GetComponent<PoseScalePlayback>();
            if (state != null && state.original != null) state.enabled = false;
        }

        private static int Buttons(Human human) =>
            (human.controls.leftGrab ? 1 : 0) | (human.controls.rightGrab ? 2 : 0);

        private bool SameRoom => NetGame.instance != null && (client
            ? NetGame.isClient && room == NetGame.instance.server
            : NetGame.isServer && room == NetGame.instance.local);

        private void Update()
        {
            if (!SameRoom || actor == null || actor.controls == null || actor.ragdoll == null ||
                actor.state == HumanState.Dead || actor.state == HumanState.Spawning)
            {
                enabled = false;
                return;
            }
            if (!client) return; // StopWheel restores a locally hosted pose at its actual end.
            int buttons = Buttons(actor);
            bool grab = (buttons & ~grabButtons) != 0;
            grabButtons = buttons;
            if (App.state != AppSate.ClientLobby && App.state != AppSate.ClientPlayLevel ||
                actor.controls.unconscious || (layered ? grab : actor.controls.jump || actor.controls.walkSpeed >= 0.1f))
                enabled = false;
        }

        private void OnDisable()
        {
            var values = original;
            original = null;
            if (values == null || actor == null || actor.ragdoll == null) return;
            if (SameRoom && CanAddress(actor))
                UI_WanJia.ScaleSync(actor, values[0], values[1], values[2], values[3], values[4], values[5], values[6]);
            else
                UI_WanJia.SetHumanScaleByPart(actor, values[0], values[1], values[2], values[3], values[4], values[5], values[6]);
        }
    }
}
