using System;
using System.Reflection;
using HffMod.Interop;
using Multiplayer;
using UnityEngine;

namespace YxModDll.Mod.Pets
{
    // 与 HumanMod 使用同一组状态/表情命令，不建立游戏 NetScope 或额外的连续帧协议。
    [Obfuscation(Exclude = true, ApplyToMembers = true)]
    internal static class PetChannel
    {
        private static bool installed, dirty = true, lastShown;
        private static ulong lastOwner;
        private static string lastPet, lastAction, lastName;
        internal static ulong Owner(NetPlayer player)
        {
            ulong id;
            return player != null && ulong.TryParse(Chat.NormalizeSteamId(player.skinUserId), out id) ? id : 0;
        }
        internal static ulong LocalOwner => NetGame.instance != null && NetGame.instance.local != null && NetGame.instance.local.players.Count > 0
            ? Owner(NetGame.instance.local.players[0]) : 0;
        private static bool Shown => PetHostUI.petDisplayMode == 2 && PetGrowth.CurrentStage == PetGrowth.StageMature && PetGrowth.BondLevel >= PetGrowth.PetSyncLevel;
        internal static void Install()
        {
            if (installed) return; installed = true;
            ModChannel.Message += Receive;
            ModChannel.Connected += peer => { if (peer.Supports(ModCaps.Pets)) Publish(); };
            ModChannel.Disconnected += RemotePetManager.Remove;
        }
        internal static void Publish() { dirty = true; }
        internal static void Reset()
        {
            dirty = true; lastOwner = 0; lastPet = lastAction = lastName = null;
            RemotePetManager.ResetState();
        }
        internal static void Tick()
        {
            ulong owner = LocalOwner;
            if (owner == 0) { if (lastOwner != 0) Reset(); return; }
            if (lastOwner != owner) { Reset(); lastOwner = owner; }
            bool shown = Shown;
            string pet = shown ? PetGrowth.Def.PetId : "", action = shown ? PetGrowth.CurrentSkin.action : "off", name = shown ? PetGrowth.DisplayName : "";
            if (!dirty && shown == lastShown && pet == lastPet && action == lastAction && name == lastName) return;
            RemotePetManager.Apply(owner, pet, action, name);
            if (NetGame.isNetStarted)
            {
                // Old HumanMod ignores unknown catalog entries. Clear the previous
                // appearance first so a newly configured pet cannot leave it stuck.
                if (shown && (pet != lastPet || action != lastAction))
                    ModChannel.Broadcast(ModWire.PetState, ModWire.Join(ModWire.Text(""),ModWire.Text("off"),ModWire.Text("")),ModCaps.Pets);
                ModChannel.Broadcast(ModWire.PetState, ModWire.Join(ModWire.Text(pet), ModWire.Text(action), ModWire.Text(name)), ModCaps.Pets);
            }
            lastShown = shown; lastPet = pet; lastAction = action; lastName = name; dirty = false;
        }
        internal static void Emote(string name, float duration)
        {
            if (!Shown || LocalOwner == 0 || string.IsNullOrEmpty(name)) return;
            RemotePetManager.Emote(LocalOwner, name, duration);
            int ticks = Mathf.Clamp(Mathf.RoundToInt(duration * 10), 1, 600);
            if (NetGame.isNetStarted)
                ModChannel.Broadcast(ModWire.PetEmote, ModWire.Join(ModWire.Text(name), new[] { (byte)ticks, (byte)(ticks >> 8) }), ModCaps.Pets);
        }
        private static void Receive(ModPeer peer, byte command, byte[] args)
        {
            if (!peer.Supports(ModCaps.Pets)) return;
            int p = 0; string name;
            if (command == ModWire.PetState)
            {
                string pet, action;
                if (!ModWire.ReadText(args, ref p, args.Length, 32, out pet) || !ModWire.ReadText(args, ref p, args.Length, 32, out action)
                    || !ModWire.ReadText(args, ref p, args.Length, 64, out name) || p != args.Length) return;
                RemotePetManager.Apply(peer.Id, pet, action, name);
            }
            else if (command == ModWire.PetEmote && ModWire.ReadText(args, ref p, args.Length, 32, out name) && p + 2 == args.Length)
            {
                int ticks = args[p] | args[p + 1] << 8;
                if (ticks >= 1 && ticks <= 600) RemotePetManager.Emote(peer.Id, name, ticks * 0.1f);
            }
        }
    }
}
