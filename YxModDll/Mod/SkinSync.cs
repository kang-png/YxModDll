using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using HumanAPI;
using Multiplayer;
using UnityEngine;

namespace YxModDll.Mod
{
    [Obfuscation(Exclude = true, ApplyToMembers = true)]
    internal static class SkinSync
    {
        internal const string CapabilityNick = "[YxMod][skincaps]";
        internal enum HostMod { Unknown, YxMod, HumanMod }
        private enum Phase { Starting, Removing, Adding }
        private sealed class Change
        {
            internal NetGame game;
            internal NetHost owner;
            internal NetPlayer old;
            internal RagdollPresetMetadata preset;
            internal uint index;
            internal Phase phase;
            internal float deadline;
            internal bool clone;
        }

        // 按实际分屏槽保存，不能只临时修改 skinPaths：生成角色和 RequestSkin 都是异步回包。
        private static readonly Dictionary<uint, RagdollPresetMetadata> localSkins = new Dictionary<uint, RagdollPresetMetadata>();
        private static Change pending;
        internal static HostMod ServerMod { get; private set; }
        internal static bool ServerSupportsRelay { get; private set; }
        internal static bool Busy => pending != null;

        internal static void Reset()
        {
            pending = null;
            localSkins.Clear();
            ServerMod = HostMod.Unknown;
            ServerSupportsRelay = false;
        }

        internal static void ObserveServerChat(uint sender, string nick, string message)
        {
            NetGame game = NetGame.instance;
            if (!NetGame.isClient || game == null || game.server == null) return;
            if (nick == "[YxMod]" && string.IsNullOrEmpty(message)) ServerMod = HostMod.YxMod;
            if (nick == CapabilityNick && message == "1"
                && (sender == game.server.hostId || (game.local != null && sender == game.local.hostId)))
            {
                ServerMod = HostMod.YxMod;
                ServerSupportsRelay = true;
            }
        }

        internal static void SetModCapability(bool yx, bool relay)
        {
            ServerMod = yx ? HostMod.YxMod : HostMod.HumanMod;
            // 已握手的兼容房主内置原版 SendSkin 转发，但未声明 SkinRelay 能力位。
            ServerSupportsRelay = relay || !yx;
        }

        internal static RagdollPresetMetadata GetLocalSkin(uint index)
        {
            return localSkins.TryGetValue(index, out RagdollPresetMetadata preset) ? preset : NetPlayer.GetLocalSkin(index);
        }

        internal static void RememberReceivedSkin(NetPlayer player)
        {
            if (player.skin == null) return;
            player.skinCRC = player.skin.GetCRC();
            if (player.isLocalPlayer) localSkins[player.localCoopIndex] = player.skin;
        }

        internal static void ChangeLocal(NetPlayer player, RagdollPresetMetadata preset)
        {
            if (Busy) { Tip("正在换肤，请等待完成"); return; }
            NetGame game = NetGame.instance;
            if (player == null || !player.isLocalPlayer || preset == null || game == null || game.local == null) return;
            if (NetGame.isClient && (game.server == null || !game.server.isReady))
            { Tip("房间连接尚未就绪"); return; }
            if (!NetGame.isClient || ServerSupportsRelay)
            {
                ApplyAndSend(player, preset);
                Tip("已换肤: " + Name(preset));
                return;
            }
            // 只使用进房后已记录的能力；换肤不再发送聊天握手或等待额外探测。
            pending = new Change { game = game, owner = game.local, old = player, preset = preset,
                index = player.localCoopIndex, phase = Phase.Starting };
            Tick();
        }

        internal static void CreateClone(RagdollPresetMetadata preset)
        {
            if (Busy) { Tip("正在创建或更换角色，请等待完成"); return; }
            NetGame game = NetGame.instance;
            if (game == null || game.local == null || preset == null) return;
            uint index = 0;
            while (FindLocal(game, index) != null) index++;
            pending = new Change { game = game, owner = game.local, preset = preset, index = index, clone = true };
            try { AddReplacement(pending); }
            catch { pending = null; throw; }
            Tick();
        }

        internal static void Tick()
        {
            Change change = pending;
            if (change == null) return;
            if (change.game != NetGame.instance || change.owner != change.game.local)
            { pending = null; return; }
            try
            {
                if (change.phase == Phase.Starting)
                {
                    change.phase = Phase.Removing;
                    change.deadline = Time.realtimeSinceStartup + 10f;
                    change.game.RemoveLocalPlayer(change.old);
                }
                if (change.phase == Phase.Removing && !change.owner.players.Contains(change.old)) AddReplacement(change);
                if (change.phase == Phase.Adding && FindLocal(change.game, change.index) != null)
                {
                    NetPlayer added = FindLocal(change.game, change.index);
                    if (change.owner.players.Count == 1 && added.cameraController?.gameCam != null)
                        added.cameraController.gameCam.gameObject.SetActive(true);
                    pending = null;
                    Tip(change.clone ? "已创建分身: " + Name(change.preset) : "已换肤: " + Name(change.preset));
                    return;
                }
                if (Time.realtimeSinceStartup >= change.deadline)
                {
                    pending = null;
                    Tip(change.phase == Phase.Removing ? "换肤失败：房主未确认移除角色" : "创建角色未获房主确认，请检查房间人数和连接");
                }
            }
            catch (Exception error)
            {
                pending = null;
                Debug.LogError("[YxMod SkinSync] 换肤失败: " + error);
                Tip("换肤失败: " + error.Message);
            }
        }

        private static void AddReplacement(Change change)
        {
            localSkins[change.index] = change.preset;
            change.phase = Phase.Adding;
            change.deadline = Time.realtimeSinceStartup + 10f;
            // 指定原槽，不能在移除回包之前让 AddLocalPlayer() 猜分屏编号。
            change.game.AddLocalPlayer(change.index);
        }

        private static NetPlayer FindLocal(NetGame game, uint index)
        {
            foreach (NetPlayer player in game.local.players)
                if (player != null && player.localCoopIndex == index) return player;
            return null;
        }

        internal static void ApplyAndSend(NetPlayer player, RagdollPresetMetadata preset)
        {
            byte[] bytes = preset.GetSerialized();
            player.skin = preset;
            RememberReceivedSkin(player);
            player.ApplyPreset(preset, true, false);
            if (NetGame.isServer) Broadcast(player, bytes, null, true);
            else if (NetGame.isClient) SendSkin(null, player, bytes);
        }

        // 从真实网络入口取得 client，客机只能提交自己所属角色的皮肤。
        internal static void ReceiveFromClient(NetHost client, NetStream stream)
        {
            uint index = stream.ReadNetId();
            string user = stream.ReadString();
            NetPlayer target = null;
            foreach (NetPlayer player in NetGame.instance.players)
                if (player != null && player.host == client && player.localCoopIndex == index && player.skinUserId == user)
                { target = player; break; }
            if (target == null) return;
            byte[] bytes = stream.ReadArray(32);
            byte[] crc;
            using (var md5 = System.Security.Cryptography.MD5.Create()) crc = md5.ComputeHash(bytes);
            bool changed = !SameCrc(target.skinCRC, crc);
            if (changed || target.skin == null)
            {
                target.ApplySkin(bytes);
                target.skinCRC = crc;
                if (Options.parental == 1) target.skin.ClearCustomisation();
                target.ApplyPreset(target.skin, true, false);
            }
            Broadcast(target, bytes, client, changed);
        }

        private static void Broadcast(NetPlayer player, byte[] bytes, NetHost sender, bool changed)
        {
            var recipients = new HashSet<NetHost>();
            if (changed)
                foreach (NetHost peer in NetGame.instance.readyclients) recipients.Add(peer);
            while (player.skinQueue.Count > 0) recipients.Add(player.skinQueue.Dequeue());
            recipients.Remove(null);
            recipients.Remove(sender);
            recipients.Remove(NetGame.instance.local);
            if (recipients.Count == 0) return;
            NetStream stream = NetGame.BeginMessage(NetMsgId.SendSkin);
            try
            {
                WriteSkin(stream, player, bytes);
                foreach (NetHost peer in recipients)
                    if (peer.isReady) NetGame.instance.SendReliable(peer, stream);
            }
            finally { stream.Release(); }
        }

        private static void SendSkin(NetHost target, NetPlayer player, byte[] bytes)
        {
            NetStream stream = NetGame.BeginMessage(NetMsgId.SendSkin);
            try
            {
                WriteSkin(stream, player, bytes);
                if (target == null) NetGame.instance.SendReliableToServer(stream);
                else NetGame.instance.SendReliable(target, stream);
            }
            finally { stream.Release(); }
        }

        private static void WriteSkin(NetStream stream, NetPlayer player, byte[] bytes)
        {
            stream.WriteNetId(player.localCoopIndex);
            stream.Write(player.skinUserId);
            stream.WriteArray(bytes, 32);
        }

        private static bool SameCrc(byte[] left, byte[] right)
        {
            if (left == null || right == null || left.Length != right.Length) return false;
            for (int i = 0; i < left.Length; i++) if (left[i] != right[i]) return false;
            return true;
        }

        private static string Name(RagdollPresetMetadata preset) => string.IsNullOrEmpty(preset.title) ? "所选皮肤" : preset.title;
        private static void Tip(string text) => Chat.TiShi(NetGame.instance.local, text);
    }

    [HarmonyPatch, Obfuscation(Exclude = true, ApplyToMembers = true)]
    internal static class SkinSyncPatches
    {
        // 替换实际调用点，避免 Mono 内联 GetLocalSkin 后漏掉生成或皮肤应答。
        private static IEnumerable<CodeInstruction> LocalSkinCalls(IEnumerable<CodeInstruction> instructions)
        {
            MethodInfo original = AccessTools.Method(typeof(NetPlayer), nameof(NetPlayer.GetLocalSkin));
            // 用方法引用，Reactor 重命名服务后也不会留下失效的方法名字串。
            MethodInfo replacement = ((Func<uint, RagdollPresetMetadata>)SkinSync.GetLocalSkin).Method;
            bool found = false;
            foreach (CodeInstruction instruction in instructions)
            {
                if (instruction.Calls(original)) { instruction.opcode = OpCodes.Call; instruction.operand = replacement; found = true; }
                yield return instruction;
            }
            if (!found) throw new InvalidOperationException("未找到角色生成/发送中的本地皮肤读取调用。");
        }

        [HarmonyTranspiler, HarmonyPatch(typeof(NetGame), "AddLocalPlayer", new[] { typeof(uint) })]
        private static IEnumerable<CodeInstruction> Add(IEnumerable<CodeInstruction> instructions) => LocalSkinCalls(instructions);
        [HarmonyTranspiler, HarmonyPatch(typeof(NetPlayer), "SpawnPlayer")]
        private static IEnumerable<CodeInstruction> Spawn(IEnumerable<CodeInstruction> instructions) => LocalSkinCalls(instructions);
        [HarmonyTranspiler, HarmonyPatch(typeof(NetGame), "OnRequestSkinClient")]
        private static IEnumerable<CodeInstruction> Request(IEnumerable<CodeInstruction> instructions) => LocalSkinCalls(instructions);

        [HarmonyPostfix, HarmonyPatch(typeof(NetPlayer), "ApplySkin")]
        private static void Applied(NetPlayer __instance) => SkinSync.RememberReceivedSkin(__instance);

        [HarmonyPrefix, HarmonyPatch(typeof(NetGame), "DestroyEverything")]
        private static void Destroy() => SkinSync.Reset();

        [HarmonyPrefix, HarmonyPatch(typeof(NetGame), "OnServerReceive")]
        private static bool Receive(NetHost client, NetStream stream)
        {
            if (!NetGame.isServer || client == null || stream == null) return true;
            int position = stream.position;
            if (stream.ReadMsgId() != NetMsgId.SendSkin) { stream.Seek(position); return true; }
            try { SkinSync.ReceiveFromClient(client, stream); }
            catch (Exception error) { Debug.LogError("[YxMod SkinSync] 接收皮肤失败: " + error); }
            // 已消费消息，失败也不能交给原版从中间重新读取。
            return false;
        }
    }
}
