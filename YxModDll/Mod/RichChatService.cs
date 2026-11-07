using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Multiplayer;
using UnityEngine;
using YxModDll.Mod.Emoji;

namespace YxModDll.Mod
{
    // Rich payloads only go to peers that explicitly advertise this capability.
    // Vanilla/older peers receive the readable plain-text version instead.
    internal static class RichChatService
    {
        private static readonly HashSet<NetHost> peers = new HashSet<NetHost>();
        private static readonly Dictionary<NetHost, float> lastMessage = new Dictionary<NetHost, float>();
        private static readonly Dictionary<string, Invitation> invitations = new Dictionary<string, Invitation>();
        private static NetHost local, server;
        private static object level;
        private static uint levelInstance;
        private static float nextPrune;
        internal static bool ServerSupported { get; private set; }

        private sealed class Invitation
        {
            internal NetHost Sender, Recipient;
            internal NetPlayer Source, Target;
            internal bool Here;
            internal float Expires;
        }

        internal static void TickSession()
        {
            NetHost currentLocal = NetGame.isNetStarted && NetGame.instance != null ? NetGame.instance.local : null;
            NetHost currentServer = NetGame.isNetStarted && NetGame.instance != null ? NetGame.instance.server : null;
            if (!ReferenceEquals(local, currentLocal) || !ReferenceEquals(server, currentServer))
            {
                local = currentLocal; server = currentServer;
                peers.Clear(); lastMessage.Clear(); invitations.Clear(); ServerSupported = false; nextPrune = 0;
            }
            if (!ReferenceEquals(level, Game.currentLevel) || levelInstance != NetGame.currentLevelInstanceID)
            {
                level = Game.currentLevel; levelInstance = NetGame.currentLevelInstanceID;
                invitations.Clear();
            }
            if (Time.unscaledTime < nextPrune) return;
            nextPrune = Time.unscaledTime + 1f;
            peers.RemoveWhere(p => p == null || (p != local && !p.isReady));
            foreach (NetHost host in lastMessage.Keys.Where(p => p != local && !p.isReady).ToArray()) lastMessage.Remove(host);
            foreach (string id in invitations.Where(p => p.Value.Expires <= Time.unscaledTime || !Connected(p.Value.Sender) || !Connected(p.Value.Recipient)).Select(p => p.Key).ToArray()) invitations.Remove(id);
        }

        private static bool Connected(NetHost host)
        {
            return host != null && NetGame.instance != null && (host == local || (host.isReady && ReferenceEquals(NetGame.instance.FindAnyHost(host.hostId), host)));
        }

        internal static void Advertise(NetHost host)
        {
            TickSession();
            Chat.SendYxModMsgServer(host, Chat.YxModMsgStr("richchatcaps"), "1");
        }

        internal static bool ReceiveClient(string nick, string payload)
        {
            if (nick == Chat.YxModMsgStr("richchatcaps"))
            {
                TickSession();
                bool reply = !ServerSupported && payload == "1";
                ServerSupported = payload == "1";
                if (reply) Chat.SendYxModMsgClient(Chat.YxModMsgStr("richchatcaps"), "1");
                return true;
            }
            if (nick != Chat.YxModMsgStr("richchatline") && nick != Chat.YxModMsgStr("richchatnotice")) return false;
            TickSession();
            if (!ServerSupported || payload == null || payload.Length > RichChatMessage.MaxJsonLength + 16) return true;
            int separator = payload.IndexOf('\n');
            if (separator < 0 || !uint.TryParse(payload.Substring(0, separator), NumberStyles.None, CultureInfo.InvariantCulture, out uint senderId)) return true;
            if (!RichChatMessage.TryParse(payload.Substring(separator + 1), UI_SheZhi.pingbiyansedaima, out RichChatMessage message, out string error))
            { Debug.LogWarning("[Chat] " + error); return true; }
            bool notice = nick == Chat.YxModMsgStr("richchatnotice");
            NetHost senderHost = NetGame.instance.FindAnyHost(senderId);
            HookNetChat.ReceiveRich(senderId, senderHost != null ? senderHost.name : "玩家 #" + senderId, message, notice);
            return true;
        }

        internal static bool ReceiveServer(NetHost host, string nick, string payload)
        {
            if (nick == Chat.YxModMsgStr("richchatcaps"))
            { TickSession(); if (payload == "1" && host != null) peers.Add(host); return true; }
            if (nick != Chat.YxModMsgStr("richchatrequest") && nick != Chat.YxModMsgStr("richchatcommand")) return false;
            TickSession();
            if (host == null || !Connected(host) || !peers.Contains(host) || payload == null || payload.Length > RichChatMessage.MaxJsonLength) return true;
            if (!AllowRequest(host)) return true;
            if (nick == Chat.YxModMsgStr("richchatrequest")) Publish(host, payload);
            else ExecuteCommand(host, payload);
            return true;
        }

        private static bool AllowRequest(NetHost host)
        {
            if (lastMessage.TryGetValue(host, out float last) && Time.unscaledTime - last < .5f)
            { Notice(host, "操作太快，请稍后重试。"); return false; }
            lastMessage[host] = Time.unscaledTime; return true;
        }

        internal static bool IsCommand(string text)
        {
            string verb = (text ?? "").TrimStart().TrimStart('/').Split((char[])null, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
            switch ((verb ?? "").ToLowerInvariant())
            {
                case "json": case "tellraw": case "chathelp": case "tpa": case "tpahere": case "tpaccept": case "tpdeny": return true;
                default: return false;
            }
        }

        internal static bool TrySendCommand(string text)
        {
            if (!IsCommand(text)) return false;
            TickSession();
            string command = text.Trim().TrimStart('/');
            int end = command.IndexOfAny(new[] { ' ', '\t', '\r', '\n' });
            string verb = (end < 0 ? command : command.Substring(0, end)).ToLowerInvariant();
            string value = end < 0 ? "" : command.Substring(end + 1).Trim();
            if (verb == "chathelp") { ShowHelp(); return true; }
            if (verb == "json" || verb == "tellraw")
            {
                if (!RichChatMessage.TryParse(value, UI_SheZhi.pingbiyansedaima, out RichChatMessage message, out string error))
                { Notice(local, error); return true; }
                if (NetGame.isServer || NetGame.isLocal) Publish(local, value);
                else if (ServerSupported) Chat.SendYxModMsgClient(Chat.YxModMsgStr("richchatrequest"), value);
                else
                {
                    Notice(local, "房主未支持交互聊天，已发送纯文字。");
                    Chat.SendPlainChatMessage(message.PlainText);
                }
                return true;
            }
            if (NetGame.isServer || NetGame.isLocal) ExecuteCommand(local, command);
            else if (ServerSupported) Chat.SendYxModMsgClient(Chat.YxModMsgStr("richchatcommand"), command);
            else Notice(local, "传送邀请需要房主更新 YxMod。");
            return true;
        }

        internal static bool TryServerCommand(NetHost host, string command)
        {
            if (!IsCommand(command)) return false;
            TickSession();
            if (AllowRequest(host)) ExecuteCommand(host, command);
            return true;
        }

        private static void Publish(NetHost host, string json)
        {
            if (host == null) return;
            if (!RichChatMessage.TryParse(json, false, out RichChatMessage message, out string error)) { Notice(host, error); return; }
            // Apply the same host-side chat filter to visible text, not JSON markup.
            if (!Chat.AllowRichPlayerChat(host, message.PlainText)) return;
            if (UI_SheZhi.pingbiyansedaima) RichChatMessage.TryParse(json, true, out message, out error);
            string plainText = message.PlainText;
            HookNetChat.ReceiveRich(host.hostId, host.name, message, false);
            foreach (NetHost target in NetGame.instance.readyclients)
            {
                if (peers.Contains(target)) SendRich(target, host.hostId, json, false);
                else SendLegacy(target, host.hostId, host.name, plainText);
            }
        }

        private static void SendRich(NetHost target, uint senderId, string json, bool notice)
        {
            Chat.SendYxModMsgServer(target, Chat.YxModMsgStr(notice ? "richchatnotice" : "richchatline"), senderId.ToString(CultureInfo.InvariantCulture) + "\n" + json);
        }

        private static void SendLegacy(NetHost target, uint senderId, string name, string text)
        {
            NetStream stream = NetGame.BeginMessage(NetMsgId.Chat);
            try
            {
                stream.WriteNetId(senderId); stream.Write(name ?? "");
                stream.Write(text.Replace("<", "＜"));
                NetGame.instance.SendReliable(target, stream);
            }
            finally { stream.Release(); }
        }

        internal static void Notice(NetHost host, string text)
        {
            if (host != null) Chat.TiShi(host, text, TiShiMsgId.Null);
        }

        private static NetPlayer Player(NetHost host)
        {
            return host == null ? null : host.players.FirstOrDefault(p => p != null && p.human != null);
        }

        private static void ExecuteCommand(NetHost host, string command)
        {
            string[] parts = (command ?? "").Trim().TrimStart('/').Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            if (host == null || parts.Length == 0) return;
            string verb = parts[0].ToLowerInvariant();
            if (verb == "chathelp") { Notice(host, "tpa 序号：请求传送到他；tpahere 序号：邀请他过来；tpaccept/tpdeny [邀请编号]：接受/拒绝。邀请 60 秒有效。"); return; }
            if (verb == "json" || verb == "tellraw") { Notice(host, "JSON 消息请通过新版 YxMod 输入框发送。"); return; }
            if (verb == "tpa" || verb == "tpahere")
            {
                if (parts.Length != 2)
                { Notice(host, "格式：" + verb + " 玩家序号（见玩家列表）。"); return; }
                NetPlayer actor = Player(host);
                Human target = null;
                if (parts[1].StartsWith("@", StringComparison.Ordinal))
                {
                    string identity = parts[1].Substring(1);
                    target = Chat.ResolveRepresentativeHumanByTargetToken(identity);
                    if (target != null && Chat.GetHumanTargetToken(target) != identity) target = null;
                }
                else if (int.TryParse(parts[1], out int index) && index > 0) target = UI.GetHumanByListIndex(index, true);
                if (actor == null || target == null || target.player == null || target.player.host == host)
                { Notice(host, "请选择房间中的其他玩家。"); return; }
                if (Game.currentLevel == null) { Notice(host, "关卡尚未加载完成。"); return; }
                if (!Chat.CanUsePointTeleport(host, actor.human, out string reason)) { Notice(host, reason); return; }
                if (!Connected(target.player.host)) { Notice(host, "目标玩家已离开。"); return; }
                // One pending request per sender/recipient pair, bound to actual
                // connection and player objects rather than a reusable list index.
                foreach (string key in invitations.Where(p => p.Value.Sender == host && p.Value.Recipient == target.player.host).Select(p => p.Key).ToArray()) invitations.Remove(key);
                if (invitations.Count >= 64) { Notice(host, "当前待处理邀请较多，请稍后再试。"); return; }
                string id = Guid.NewGuid().ToString("N");
                invitations[id] = new Invitation { Sender = host, Recipient = target.player.host, Source = actor, Target = target.player, Here = verb == "tpahere", Expires = Time.unscaledTime + 60f };
                string description = host.name + (verb == "tpahere" ? " 邀请你传送到他身边。" : " 请求传送到你身边。");
                string accept = "/tpaccept " + id, deny = "/tpdeny " + id;
                string json = "{\"text\":" + RichChatMessage.Quote(description + " ") + ",\"extra\":[{\"text\":\"[接受]\",\"color\":\"green\",\"hoverEvent\":{\"action\":\"show_text\",\"value\":\"接受本次传送邀请，60 秒内有效\"},\"clickEvent\":{\"action\":\"run_command\",\"value\":" + RichChatMessage.Quote(accept) + "}},{\"text\":\"  [拒绝]\",\"color\":\"red\",\"clickEvent\":{\"action\":\"run_command\",\"value\":" + RichChatMessage.Quote(deny) + "}}]}";
                NetHost recipient = target.player.host;
                if (recipient == local)
                {
                    RichChatMessage.TryParse(json, UI_SheZhi.pingbiyansedaima, out RichChatMessage message, out string ignored);
                    HookNetChat.ReceiveRich(host.hostId, host.name, message, true);
                }
                else if (peers.Contains(recipient)) SendRich(recipient, host.hostId, json, true);
                else Notice(recipient, description + " 输入 tpaccept " + id + " 接受，tpdeny " + id + " 拒绝（60 秒内有效）。");
                Notice(host, "已向 " + recipient.name + " 发送邀请，等待对方接受。");
                return;
            }
            if (verb != "tpaccept" && verb != "tpdeny") return;
            if (parts.Length > 2) { Notice(host, "格式：" + verb + " [邀请编号]。"); return; }
            var pending = invitations.Where(p => p.Value.Recipient == host).OrderByDescending(p => p.Value.Expires).ToArray();
            string token = parts.Length == 2 ? parts[1] : pending.Length == 1 ? pending[0].Key : null;
            if (token == null)
            { Notice(host, pending.Length > 1 ? "有多个邀请，请点击对应消息，或在命令后填写邀请编号。" : "没有待处理的邀请。"); return; }
            if (!invitations.TryGetValue(token, out Invitation invitation) || invitation.Recipient != host || invitation.Expires <= Time.unscaledTime)
            { Notice(host, "邀请已失效、已处理或不属于你。"); return; }
            invitations.Remove(token);
            if (verb == "tpdeny") { Notice(invitation.Sender, host.name + " 拒绝了传送邀请。"); Notice(host, "已拒绝邀请。"); return; }
            if (!Connected(invitation.Sender) || !Connected(host) || invitation.Source == null || invitation.Target == null
                || !invitation.Sender.players.Contains(invitation.Source) || !host.players.Contains(invitation.Target)
                || invitation.Source.human == null || invitation.Target.human == null || Game.currentLevel == null)
            { Notice(host, "玩家或关卡已变化，邀请失效。"); return; }
            NetPlayer mover = invitation.Here ? invitation.Target : invitation.Source;
            NetPlayer destination = invitation.Here ? invitation.Source : invitation.Target;
            if (!Chat.CanUsePointTeleport(invitation.Sender, invitation.Source.human, out string senderReason)
                || !Chat.CanUsePointTeleport(mover.host, mover.human, out senderReason))
            { Notice(host, senderReason); Notice(invitation.Sender, "传送权限已变化，邀请未执行。"); return; }
            YxMod.ChuanSong(mover.human, destination.human);
            Notice(host, "已接受邀请并传送。"); Notice(invitation.Sender, host.name + " 已接受邀请，传送完成。");
        }

        private static void ShowHelp()
        {
            Notice(local, "↑/↓：切换最近 100 条输入，↓ 回到未发送草稿。滚轮、PgUp/PgDn：翻聊天；Ctrl+End：最新消息。右键消息：复制。");
            Notice(local, "点击名字可请求传送、邀请玩家过来或复制名字。tpa 序号 / tpahere 序号；tpaccept / tpdeny [邀请编号]。");
            Notice(local, "/json 或 /tellraw 后填写组件 JSON。支持 text、extra、color、bold、italic、hoverEvent、clickEvent。普通网址也能点击。");
        }
    }
}
