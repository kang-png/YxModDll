using System;
using System.Collections.Generic;
using System.Reflection;
using Multiplayer;
using HumanAPI;
using UnityEngine;
using YxModDll.Mod.Features;
using YxModDll.Patches;

namespace YxModDll.Mod
{
    // Uses the same remove/add lifecycle as skin cloning. Never reuse damaged physics objects.
    internal static class PlayerBodyRebuilder
    {
        private static readonly MethodInfo Remove = typeof(NetGame).GetMethod("RemoveServerPlayer", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly MethodInfo Add = typeof(NetGame).GetMethod("AddServerPlayer", BindingFlags.Instance | BindingFlags.NonPublic);

        private sealed class Player
        {
            public NetPlayer old;
            public NetHost owner;
            public bool local;
            public string user;
            public uint index;
            public byte[] crc;
            public RagdollPresetMetadata skin;
        }

        internal static int Rebuild(NetPlayer[] targets)
        {
            NetGame game = NetGame.instance;
            if (game == null || ReplayRecorder.isPlaying) return 0;
            var players = new List<Player>();
            var seen = new HashSet<NetPlayer>();
            foreach (NetPlayer old in targets)
            {
                if (old == null || !seen.Add(old) || !game.players.Contains(old) || old.host == null || !old.host.isReady) continue;
                if (NetGame.isClient && !old.isLocalPlayer) continue;
                players.Add(new Player { old = old, owner = old.host, local = old.isLocalPlayer,
                    user = old.skinUserId, index = old.localCoopIndex, crc = old.skinCRC, skin = old.skin });
            }
            if (!(NetGame.isClient || NetGame.isServer || NetGame.isLocal)) return 0;
            if (NetGame.isClient)
            {
                foreach (Player player in players)
                {
                    // Reliable remove/add requests preserve this exact co-op slot; do not remove other clones.
                    game.RemoveLocalPlayer(player.old);
                    WithSkin(player, () => game.AddLocalPlayer(player.index));
                }
                return players.Count;
            }
            if (Remove == null || Add == null) throw new MissingMethodException("NetGame player remove/add lifecycle");

            // Carried players can be parented under the old chest. Detach them before destroying it.
            foreach (Player player in players)
            {
                Human human = player.old.human;
                foreach (Human child in human.GetComponentsInChildren<Human>(true))
                    if (child != human && child.player != null) c_BeiRen.QuXiaoBeiRen(child);
                if (human.GetExt().bei_human != null) c_BeiRen.QuXiaoBeiRen(human);
            }
            // Remove all selected bodies before adding replacements, including in a full room.
            foreach (Player player in players) Remove.Invoke(game, new object[] { player.old });
            int rebuilt = 0;
            foreach (Player player in players)
            {
                try
                {
                    NetPlayer replacement = null;
                    WithSkin(player, () => replacement = (NetPlayer)Add.Invoke(game,
                        new object[] { player.owner, player.local, player.user, player.index, player.crc }));
                    if (replacement == null) throw new InvalidOperationException("The game rejected replacement for co-op slot " + player.index);
                    if (player.skin != null) RestoreSkin(replacement, player.skin);
                    rebuilt++;
                }
                catch (Exception ex)
                {
                    Debug.LogError("[YxMod] 重建玩家身体失败 slot=" + player.index + ": " + ex);
                }
            }
            return rebuilt;
        }

        private static void WithSkin(Player player, Action spawn)
        {
            string[] previous = null;
            try
            {
                if (player.local && player.skin != null && !string.IsNullOrEmpty(player.skin.folder))
                    previous = SkinModule.SetTemporarySkinPaths(player.skin.folder);
                spawn();
            }
            finally { SkinModule.RestoreSkinPaths(previous); }
        }

        private static void RestoreSkin(NetPlayer player, RagdollPresetMetadata skin)
        {
            player.skin = skin;
            player.ApplyPreset(skin, bake: false);
            byte[] bytes = skin.GetSerialized();
            FeatureManager.SaveNetSkinMultiCache(player, bytes);
            if (!NetGame.isServer) return;
            // Send the preserved skin after AddPlayer, including to its owner (host skin overrides).
            NetStream stream = NetGame.BeginMessage(NetMsgId.SendSkin);
            try
            {
                stream.WriteNetId(player.localCoopIndex);
                stream.Write(player.skinUserId);
                stream.WriteArray(bytes, 32);
                foreach (NetHost client in NetGame.instance.readyclients)
                    if (client != null && client != NetGame.instance.local && client.connection != null)
                        NetGame.instance.SendReliable(client, stream);
            }
            finally { stream.Release(); }
        }
    }
}
