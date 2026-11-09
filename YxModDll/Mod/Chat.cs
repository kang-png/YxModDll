using HumanAPI;
using Multiplayer;
using Steamworks;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Interop;
using UnityEngine;
using YxModDll.Mod.Features;
using YxModDll.Patches;

namespace YxModDll.Mod
{
    public partial class Chat
    {
        public static readonly System.Random _random = new System.Random();//全局随机种子，只创建一个

        public static bool JinRuLiKai_XiaoXi = true;
        public static bool JinRuLiKai_XiaoXi_CuTi;
        public static bool JinRuLiKai_XiaoXi_XieTi;
        public static string JinRuLiKai_XiaoXi_DaXiao = "16";
        public static string JinRuLiKai_XiaoXi_YanSe = "#FF9600";

        public static bool GongNengBianGeng_XiaoXi = true;
        public static bool GongNengBianGeng_XiaoXi_CuTi;
        public static bool GongNengBianGeng_XiaoXi_XieTi;
        public static string GongNengBianGeng_XiaoXi_DaXiao = "16";
        public static string GongNengBianGeng_XiaoXi_YanSe = "#FFFF8F";

        public static bool GeRenTiShi_XiaoXi = true;
        public static bool GeRenTiShi_XiaoXi_CuTi;
        public static bool GeRenTiShi_XiaoXi_XieTi;
        public static string GeRenTiShi_XiaoXi_DaXiao = "16";
        public static string GeRenTiShi_XiaoXi_YanSe = "#FFFFFF";

        public static bool XiTongTiShi_XiaoXi = true;
        public static bool XiTongTiShi_XiaoXi_CuTi;
        public static bool XiTongTiShi_XiaoXi_XieTi;
        public static string XiTongTiShi_XiaoXi_DaXiao = "16";
        public static string XiTongTiShi_XiaoXi_YanSe = "#00FF00";

        public static string JinPai_YanSe = "#FFD700";
        public static string YinPai_YanSe = "#C0C0C0";
        public static string TongPai_YanSe = "#CD7F32";

        //public static bool GeRenLiaoTian_MingZi = false;
        //public static bool GeRenLiaoTian_MingZi_CuTi = true;
        //public static bool GeRenLiaoTian_MingZi_XieTi;
        //public static string GeRenLiaoTian_MingZi_Str;
        //public static int GeRenLiaoTian_MingZi_YanSe_FangShi = 1;
        //public static string GeRenLiaoTian_MingZi_DaXiao = "16";
        //public static string GeRenLiaoTian_MingZi_DanSe = "#FF00FF";
        //public static string GeRenLiaoTian_MingZi_JianBianSe1 = "#FF00FF";
        //public static string GeRenLiaoTian_MingZi_JianBianSe2 = "#9F2EFF";
        //public static string GeRenLiaoTian_MingZi_LiangDu = "50";

        //public static bool GeRenLiaoTian_XiaoXi = false;
        //public static bool GeRenLiaoTian_XiaoXi_CuTi;
        //public static bool GeRenLiaoTian_XiaoXi_XieTi;
        //public static int GeRenLiaoTian_XiaoXi_YanSe_FangShi = 2;
        //public static string GeRenLiaoTian_XiaoXi_DaXiao = "16";
        //public static string GeRenLiaoTian_XiaoXi_DanSe = "#FF00FF";
        //public static string GeRenLiaoTian_XiaoXi_JianBianSe1 = "#FF00FF";
        //public static string GeRenLiaoTian_XiaoXi_JianBianSe2 = "#9F2EFF";
        //public static string GeRenLiaoTian_XiaoXi_LiangDu = "50";
        public static void SendYxModMsgClient(string YxModMsg)//客机向服务器发送功能
        {
            string humanID = "";
            SendYxModMsgClient(YxModMsg, humanID);
        }
        public static void SendYxModMsgClient(string YxModMsg, string humanID)//客机向服务器发送功能
        {
            string name = YxModMsg;
            string msg = humanID;
            if (!NetGame.isClient)
            {
                return;
            }

            if (ModNetwork.TrySendToServer(name, msg)) return;

            if (IsGListDebugNick(name))
            {
                IPUtils.LogTrace($"客机发送协议消息: nick={name}, msg={PreviewForGListLog(msg)}, localHostId={(NetGame.instance != null && NetGame.instance.local != null ? NetGame.instance.local.hostId.ToString() : "<null>")}");
            }

            NetStream netStream = NetGame.BeginMessage(NetMsgId.Chat);
            try
            {
                netStream.WriteNetId(NetGame.instance.local.hostId);
                netStream.Write(name);
                netStream.Write(msg);
                if (NetGame.instance.server != null && NetGame.instance.server.isReady)
                {
                    NetGame.instance.SendReliableToServer(netStream);
                }
            }
            finally
            {
                if (netStream != null)
                {
                    netStream = netStream.Release();
                }
            }
        }
        public static void SendYxModMsgServer(NetHost netHost, string YxModMsg)//服务端 向 netHost 发送消息
        {
            string msg = "";
            SendYxModMsgServer(netHost, YxModMsg, msg);
        }
        public static void SendYxModMsgServer(NetHost netHost, string YxModMsg, string msg)//服务端 向 netHost 发送消息
        {
            if (netHost == null)
            {
                //Debug.Log("SendChatMessageToClient：netHost为空");
                return;
            }

            if (ModNetwork.TrySendToClient(netHost, YxModMsg, msg)) return;

            if (IsGListDebugNick(YxModMsg))
            {
                IPUtils.LogTrace($"主机发送协议消息: nick={YxModMsg}, msg={PreviewForGListLog(msg)}, targetHostId={netHost.hostId}, targetName={PreviewForGListLog(netHost.name)}");
            }
            NetStream netStream = NetGame.BeginMessage(NetMsgId.Chat);
            try
            {
                //string msg = "";
                netStream.WriteNetId(netHost.hostId);
                netStream.Write(YxModMsg);
                netStream.Write(msg);
                if (NetGame.isServer)
                {
                    NetGame.instance.SendReliable(netHost, netStream);
                }
            }
            finally
            {
                if (netStream != null)
                {
                    netStream = netStream.Release();
                }
            }
        }
        public static void OnReceiveChatClient(NetStream stream)//客户端接收消息   修改
        {
            uint clientId = stream.ReadNetId();
            string nick = stream.ReadString();
            string msg = stream.ReadString();

            if (IsHumanModProtocolNick(nick)) return;
            ModNetwork.ObserveLegacy(null, nick, msg);
            SkinSync.ObserveServerChat(clientId, nick, msg);
            if (nick == SkinSync.CapabilityNick) return;
            if (RichChatService.ReceiveClient(nick, msg)) return;

            if (nick == YxModMsgStr("mappointcaps"))
            {
                SessionMapPoints.SetServerCapability(msg == "1");
                return;
            }
            if (nick == YxModMsgStr("mappointlist"))
            {
                SessionMapPoints.ReceiveSnapshot(msg);
                return;
            }

            if (!IsYxModProtocolNick(nick) && !(nick == "[EnHengMod]" || nick == "[YxMod]"))
            {
                HandleNormalClientChat(clientId, nick, msg);
                return;
            }

            if (nick == YxModMsgStr("itempendantcaps"))
            {
                ItemPendantMenu.SetServerCapability(msg == "1");
                return;
            }
            if (nick == YxModMsgStr("itempendantlist"))
            {
                ItemPendantMenu.ReceiveSnapshot(msg);
                return;
            }
            if (nick == "[YxMod]" && msg.Length == 0)//YxModHello
            {
                SessionMapPoints.SetServerCapability(false);
                ItemPendantMenu.SetServerCapability(false);
                YxMod.YxModServer = true;
                YxMod.ClearHeatVisionVisualCache();
                YxMod.ClearWebsVisualCache();
                YxModHelloClient();//say holle
                return;
            }
            if (nick == "[EnHengMod]" && msg.Length == 0)//YxModHello
            {
                SessionMapPoints.SetServerCapability(false);
                ItemPendantMenu.SetServerCapability(false);
                YxMod.YxModServer = true;
                YxMod.ClearHeatVisionVisualCache();
                YxMod.ClearWebsVisualCache();
                YxModHelloClient();//say holle
                return;
            }
            if (nick == YxModMsgStr("kejiquanxian") && msg.Length != 0)
            {
                int result;
                if (int.TryParse(msg, out result))
                {
                    YxMod.KeJiQuanXian = result == 1;
                }
                return;
            }
            if (nick == YxModMsgStr("glistlocreq"))
            {
                IPUtils.LogTrace($"客机收到主机归属地探测请求: clientId={clientId}, nick={nick}");
                if (NetGame.instance != null)
                {
                    NetGame.instance.StartCoroutine(SendLocalLocationResponseCoroutine());
                }
                return;
            }
            if (nick == YxModMsgStr("wjlb") && msg.Length != 0)
            {
                IPUtils.LogTrace($"客机收到 /glist 结果: clientId={clientId}, msg={PreviewForGListLog(msg)}");
                YxMod.HandleRemoteGListResponse(msg);
                return;
            }
            if (nick == YxModMsgStr("heatVisionVisual") && msg.Length != 0)
            {
                //Debug.Log($"[Chat Debug] Received heatVisionVisual msg: {msg}");
                string[] split = msg.Split(';');
                if (split.Length == 2)
                {
                    int activeInt;
                    if (int.TryParse(split[1], out activeInt))
                    {
                        YxMod.SetHeatVisionVisualStateByToken(split[0], activeInt == 1);
                    }
                }
                return;
            }
            if (nick == YxModMsgStr("websVisual") && msg.Length != 0)
            {
                YxMod.ApplyWebsVisualStatePayload(msg);
                return;
            }
            if (nick == YxModMsgStr("scale") && msg.Length != 0)
            {
                string[] split = msg.Split(';');
                if (split.Length == 2)
                {
                    int targetId = int.Parse(split[0]);
                    string[] parts = split[1].Split('|');
                    if (parts.Length == 7)
                    {
                        float head = float.Parse(parts[0]);
                        float torso = float.Parse(parts[1]);
                        float leftArm = float.Parse(parts[2]);
                        float rightArm = float.Parse(parts[3]);
                        float leftLeg = float.Parse(parts[4]);
                        float rightLeg = float.Parse(parts[5]);
                        float ball = float.Parse(parts[6]);

                        NetHost targetHost = NetGame.instance.FindReadyHost((uint)targetId);
                        if (targetHost != null && targetHost.players.Count > 0)
                        {
                            Human target = targetHost.players[targetHost.players.Count - 1].human;

                            var ext = target.GetExt();
                            ext.scaleHead = head;
                            ext.scaleTorso = torso;
                            ext.scaleLeftArm = leftArm;
                            ext.scaleRightArm = rightArm;
                            ext.scaleLeftLeg = leftLeg;
                            ext.scaleRightLeg = rightLeg;
                            ext.scaleBall = ball;
                            UI_WanJia.SetHumanScaleByPart(target,
                                head: head, torso: torso,
                                leftArm: leftArm, rightArm: rightArm,
                                leftLeg: leftLeg, rightLeg: rightLeg,
                                ball: ball);
                        }
                    }
                }
                return;
            }
            if (nick == YxModMsgStr("bufasudu") && msg.Length != 0)
            {
                float result;
                if (float.TryParse(msg, out result))
                {
                    UI_WanJia.bufasudu = result;
                }
                return;
            }
            if (nick == YxModMsgStr("shiting") && msg.Length != 0)
            {
                Human target = ResolveRepresentativeHumanByTargetToken(msg);
                if (target != null)
                {
                    target.GetExt().shiting = !(target.GetExt().shiting);
                    YxMod.ShiTing(target, target.GetExt().shiting);
                }
                return;
            }
            if (nick == YxModMsgStr("shitingguanxing") && msg.Length != 0)
            {
                Human target = ResolveRepresentativeHumanByTargetToken(msg);
                if (target != null)
                {
                    target.GetExt().shiting_guanxing = !(target.GetExt().shiting_guanxing);
                }
                return;
            }
            if (nick == YxModMsgStr("hideandseek") && msg.Length != 0)
            {
                int result;
                if (int.TryParse(msg, out result))
                {
                    YxMod.IsHideAndSeek = (result == 1);
                    if (YxMod.IsHideAndSeek && UI_CaiDan.ZhenJiaTiChu)
                    {
                        UI_CaiDan.ZhenJiaTiChu_Mod();
                    }
                    SendYxModMsgClient(YxModMsgStr("hideandseekClient"), YxMod.IsHideAndSeek ? "1" : "0");
                }
                return;
            }

            if (nick == YxModMsgStr("hideandseekChange") && msg.Length != 0)
            {
                string[] split = msg.Split('|');
                if (split.Length == 2)
                {
                    string[] positions = split[0].Split(',');
                    string[] sizes = split[1].Split(',');
                    float positionsX = float.Parse(positions[0]);
                    float positionsY = float.Parse(positions[1]);
                    float positionsZ = float.Parse(positions[2]);
                    float sizeX = float.Parse(sizes[0]);
                    float sizeY = float.Parse(sizes[1]);
                    float sizeZ = float.Parse(sizes[2]);
                    WutiChange.positions = new Vector3(positionsX, positionsY, positionsZ);
                    WutiChange.size = new Vector3(sizeX, sizeY, sizeZ);
                    WutiChange.isBecome = true;
                    WutiChange.SetFreeRoamCam();
                }
                return;
            }
            if (nick == YxModMsgStr("hideandseekChangeFalse") && msg.Length != 0)
            {
                WutiChange.CleanUp();
                return;
            }
            if (nick == YxModMsgStr("touzhuan180") && msg.Length != 0)
            {
                string[] parts = msg.Split('|');
                if (parts.Length == 2)
                {
                    string token = parts[0];
                    bool enabled = parts[1] == "1";
                    List<Human> targets = ResolveHumansByTargetToken(token);
                    foreach (Human target in targets)
                    {
                        target.GetExt().touzhuan180 = enabled;
                    }
                }
                return;
            }

            return;
        }

        private static readonly HashSet<string> DevSteamIds =
            new HashSet<string>
            {
                "76561198243558272", // feiyuyu
                "76561198416472650", // 愤怒的小小鸟
                "76561198966195020", // 飒
                "76561198217183185", // 噔噔Dunn                
                "76561198970275369",  // ุ
                "76561198871290026", // 嗯哼
                "76561198334410332", // plcc
                "76561198718778529", // 小号
            };
        private static bool? localDeveloperCache;

        public static bool IsDeveloper(string steamId)
        {
            return DevSteamIds.Contains(steamId);
        }

        public static bool IsLocalDeveloper()
        {
            if (localDeveloperCache.HasValue)
            {
                return localDeveloperCache.Value;
            }

            try
            {
                CSteamID steamId = SteamUser.GetSteamID();
                if (!steamId.IsValid())
                {
                    return false;
                }

                localDeveloperCache = IsDeveloper(steamId.m_SteamID.ToString());
                return localDeveloperCache.Value;
            }
            catch
            {
                return false;
            }
        }

        private static readonly HashSet<string> blacklistSteamIds =
            new HashSet<string>
            {
                    "76561199842842920", // 红颜
            };
        public static bool Isblacklist(string steamId)
        {
            return blacklistSteamIds.Contains(steamId);
        }

        public const string AllTargetsToken = "*";
        private const char ExactTargetSeparator = '#';

        public static string NormalizeSteamId(string steamId)
        {
            return string.IsNullOrWhiteSpace(steamId) ? string.Empty : steamId.Trim();
        }

        public static string GetHumanTargetToken(Human target)
        {
            if (target == null || target.player == null)
            {
                return string.Empty;
            }

            string steamId = NormalizeSteamId(target.player.skinUserId);
            if (string.IsNullOrEmpty(steamId))
            {
                return string.Empty;
            }

            return $"{steamId}{ExactTargetSeparator}{target.player.localCoopIndex}";
        }

        private static bool TryParseTargetToken(string token, out string steamId, out uint? localCoopIndex)
        {
            steamId = string.Empty;
            localCoopIndex = null;

            token = (token ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(token))
            {
                return false;
            }

            if (token == AllTargetsToken)
            {
                steamId = AllTargetsToken;
                return true;
            }

            int sepIndex = token.IndexOf(ExactTargetSeparator);
            if (sepIndex < 0)
            {
                steamId = NormalizeSteamId(token);
                return !string.IsNullOrEmpty(steamId);
            }

            steamId = NormalizeSteamId(token.Substring(0, sepIndex));
            if (string.IsNullOrEmpty(steamId))
            {
                return false;
            }

            string coopText = token.Substring(sepIndex + 1).Trim();
            if (string.IsNullOrEmpty(coopText))
            {
                return false;
            }

            if (coopText == "*")
            {
                return true;
            }

            uint parsedIndex;
            if (!uint.TryParse(coopText, out parsedIndex))
            {
                return false;
            }

            localCoopIndex = parsedIndex;
            return true;
        }

        private static List<Human> ResolveHumansByTargetToken(string token)
        {
            List<Human> targets = new List<Human>();
            if (!TryParseTargetToken(token, out string steamId, out uint? localCoopIndex))
            {
                return targets;
            }

            if (steamId == AllTargetsToken)
            {
                foreach (Human onlineHuman in Human.all)
                {
                    if (onlineHuman != null && onlineHuman.player != null)
                    {
                        targets.Add(onlineHuman);
                    }
                }
                return targets;
            }

            foreach (Human onlineHuman in Human.all)
            {
                if (onlineHuman == null || onlineHuman.player == null)
                {
                    continue;
                }

                if (NormalizeSteamId(onlineHuman.player.skinUserId) != steamId)
                {
                    continue;
                }

                if (localCoopIndex.HasValue && onlineHuman.player.localCoopIndex != localCoopIndex.Value)
                {
                    continue;
                }

                targets.Add(onlineHuman);
            }
            return targets;
        }

        public static Human ResolveRepresentativeHumanByTargetToken(string token)
        {
            List<Human> targets = ResolveHumansByTargetToken(token);
            return targets.Count > 0 ? targets[0] : null;
        }

        private static List<NetHost> ResolveHostsByTargetToken(string token)
        {
            List<NetHost> hosts = new List<NetHost>();
            HashSet<uint> seen = new HashSet<uint>();
            foreach (Human target in ResolveHumansByTargetToken(token))
            {
                NetHost host = target.player != null ? target.player.host : null;
                if (host != null && seen.Add(host.hostId))
                {
                    hosts.Add(host);
                }
            }
            return hosts;
        }

        private static bool IsHostHuman(Human target)
        {
            return target != null
                && target.player != null
                && target.player.host != null
                && NetGame.instance != null
                && NetGame.instance.local != null
                && target.player.host.hostId == NetGame.instance.local.hostId;
        }

        private static bool CanControlTarget(NetHost netHost, Human actor, Human target, bool isDev)
        {
            if (target == null)
            {
                return false;
            }
            if (!isDev && UI_SheZhi.fangzhububeikong && IsHostHuman(target))
            {
                Chat.TiShi(netHost, $"房主不让你控制他");
                return false;
            }
            if (actor != null && actor.GetExt().jinzhibeikong && actor != target)
            {
                Chat.TiShi(netHost, $"你禁止其他客机控制你,所以你也无法控制他人");
                return false;
            }
            if (!isDev && target.GetExt().jinzhibeikong && !IsHostHuman(actor))
            {
                Chat.TiShi(netHost, $"玩家 {target.name} 禁止其他客机控制他");
                return false;
            }
            return true;
        }

        private static List<Human> ResolveCommandTargets(string token, NetHost netHost, Human actor, bool isDev)
        {
            List<Human> allowedTargets = new List<Human>();
            foreach (Human target in ResolveHumansByTargetToken(token))
            {
                if (CanControlTarget(netHost, actor, target, isDev))
                {
                    allowedTargets.Add(target);
                }
            }
            return allowedTargets;
        }

        private static bool TryResolveTargetPair(string msg, out Human sourceHuman, out Human targetHuman)
        {
            sourceHuman = null;
            targetHuman = null;
            if (string.IsNullOrEmpty(msg))
            {
                return false;
            }

            string[] parts = msg.Split('|');
            if (parts.Length != 2)
            {
                return false;
            }

            sourceHuman = ResolveRepresentativeHumanByTargetToken(parts[0]);
            targetHuman = ResolveRepresentativeHumanByTargetToken(parts[1]);
            return sourceHuman != null && targetHuman != null;
        }

        private static string GetTargetDisplayName(string targetToken, IList<Human> targets)
        {
            if (string.Equals((targetToken ?? string.Empty).Trim(), AllTargetsToken, StringComparison.Ordinal))
            {
                return "所有玩家";
            }

            if (targets == null || targets.Count == 0)
            {
                return "目标玩家";
            }

            Human target = targets[0];
            string baseName = target.name;
            if (target.player != null && target.player.host != null && !string.IsNullOrEmpty(target.player.host.name))
            {
                baseName = target.player.host.name;
            }

            bool hasMultiplePlayers = target.player != null && target.player.host != null && target.player.host.players != null && target.player.host.players.Count > 1;
            if (targets.Count == 1 && target.player != null && target.player.localCoopIndex != 0 && hasMultiplePlayers)
            {
                return $"{baseName}分身{target.player.localCoopIndex}";
            }

            return targets.Count > 1 ? $"{baseName}及其分身" : baseName;
        }

        private static void SendTipToUniqueHosts(IEnumerable<Human> targets, string message)
        {
            HashSet<uint> seen = new HashSet<uint>();
            foreach (Human target in targets)
            {
                if (target == null || target.player == null || target.player.host == null)
                {
                    continue;
                }
                if (seen.Add(target.player.host.hostId))
                {
                    Chat.TiShi(target.player.host, message);
                }
            }
        }


        public static void OnReceiveChatServer(NetHost client, NetStream stream)//服务端处理消息
        {
            //if (Options.parental == 0)
            //{
            uint clientId = stream.ReadNetId();
            string nick = stream.ReadString();
            string msg = stream.ReadString();

            // 已退役的好人聊天协议只丢弃：不识别、不应答，也不向其他玩家转发。
            if (IsHumanModProtocolNick(nick)) return;
            ModNetwork.ObserveLegacy(client, nick, msg);

            // 服务端网络层发送者
            NetPlayer player = NetGame.instance.players
                .Find(p => p.host == client);

            if (player == null)
            {
                Debug.LogError("[Chat] 找不到对应的 Player（p.host != client）");
                return;
            }

            NetHost netHost = client;
            Human human = player.human;
            bool isDev = IsDeveloper(player.skinUserId);

            if (RichChatService.ReceiveServer(client, nick, msg)) return;

            if (!IsYxModProtocolNick(nick) && nick != "[YxMod]")
            {
                HandleNormalServerChat(clientId, nick, msg, client, netHost, human, isDev, stream);
                return;
            }

            //Debug.Log($"[Chat Debug] streamId={clientId}, client.hostId={client.hostId}");

            //NetHost netHost = NetGame.instance.FindReadyHost(clientId);
            //Human human = netHost.players[netHost.players.Count - 1].human;
            //bool isDev = IsDeveloper(netHost.players[netHost.players.Count - 1].skinUserId);

            if (nick == "[YxMod]" && msg.Length == 0)//客机有Mod
            {
                //Debug.Log("服务端收到Hello2");
                human.GetExt().isClient = true;
                KeJiQuanXianJiYi.ApplyRememberedPermission(human);
                string value = human.GetExt().kejiquanxian ? "1" : "0";
                SendYxModMsgServer(client, YxModMsgStr("kejiquanxian"), value);
                SendYxModMsgServer(client, YxModMsgStr("itempendantcaps"), "1");
                RichChatService.Advertise(client);
                SessionMapPoints.SendSnapshot(client);
                UI_WanJia.SyncCurrentScaleStatesToClient(client);
                YxMod.SyncCurrentHeatVisionVisualStatesToClient(client);
                YxMod.SyncCurrentWebsVisualStatesToClient(client);
                if (HideAndSeek.hideAndSeekMod || HideAndSeekChange.hideAndSeekMod)
                {
                    SendYxModMsgServer(client, YxModMsgStr("hideandseek"), "1");
                }
                return;
            }
            else if (nick == YxModMsgStr("mappointlist"))
            {
                SessionMapPoints.SendSnapshot(client);
                return;
            }
            else if (nick == YxModMsgStr("mappointcmd"))
            {
                TryHandleMapPointCommand(msg, netHost, human);
                return;
            }
            else if (nick == YxModMsgStr("glistlocrsp") && msg.Length != 0)
            {
                IPUtils.LogTrace($"主机收到客机归属地响应: hostId={client.hostId}, name={PreviewForGListLog(client.name)}, msg={PreviewForGListLog(msg)}");
                IPUtils.SetClientReportedLocation(client.hostId, msg);
                return;
            }
            else if (nick == YxModMsgStr("devgongneng") && msg.Length != 0)
            {
                if (!isDev)
                {
                    TiShi(netHost, $"你不是开发者，不能修改主机功能开关");
                    return;
                }

                if (!UI_GongNeng.TryApplyDeveloperSwitchMessage(msg, netHost.name))
                {
                    TiShi(netHost, $"开发者功能开关请求格式无效");
                }
                return;
            }
            else if (nick == YxModMsgStr("devwanjia") && msg.Length != 0)
            {
                if (!isDev)
                {
                    TiShi(netHost, "你不是开发者，不能使用房主玩家控制");
                    return;
                }

                string[] parts = msg.Split('|');
                if (parts.Length < 2)
                {
                    TiShi(netHost, "开发者玩家控制请求格式无效");
                    return;
                }

                string action = parts[0];
                if (action == "photo")
                {
                    List<Human> photoTargets = ResolveCommandTargets(parts[1], netHost, human, true);
                    if (!UI_WanJia.TryApplyDeveloperPhotoMessage(parts, photoTargets.FirstOrDefault()))
                    {
                        TiShi(netHost, "开发者拍照站位请求格式无效");
                    }
                    return;
                }
                if (action == "photocancel")
                {
                    UI_WanJia.CancelDeveloperPhotoFormation();
                    return;
                }

                List<Human> targets = ResolveCommandTargets(parts[1], netHost, human, true);
                if ((action == "bufasudu" || action == "gravity" || action == "speed") &&
                    parts.Length >= 3 && UI_WanJia.TryApplyDeveloperPlayerValue(action, targets, parts[2]))
                {
                    return;
                }
                bool enabled = parts.Length >= 3 && parts[2] == "1";
                if (!UI_WanJia.TryApplyDeveloperPlayerControl(action, targets, enabled))
                {
                    TiShi(netHost, "开发者玩家控制请求格式无效");
                }
                return;
            }
            else if (nick == YxModMsgStr("huantu") && msg.Length != 0)
            {
                if (!isDev && !UI_GongNeng.kejiquanxian_KaiGuan)
                {
                    TiShi(netHost, $"客机权限系统已关闭");
                    return;
                }
                if (!isDev && !human.GetExt().kejiquanxian)
                {
                    TiShi(netHost, $"你没有客机权限，不能请求换图");
                    return;
                }
                if (!isDev && !UI_HuanTu.AllowClientMapChange)
                {
                    TiShi(netHost, $"房主已关闭客机换图");
                    return;
                }
                if (!ulong.TryParse(msg, out ulong workshopId))
                {
                    TiShi(netHost, $"换图请求格式无效");
                    return;
                }
                UI_HuanTu.TryRequestOrStartMapById(workshopId, netHost);
                return;
            }
            else if (nick == YxModMsgStr("huantushunxu") && msg.Length != 0)
            {
                if (!isDev && !UI_GongNeng.kejiquanxian_KaiGuan)
                {
                    TiShi(netHost, $"客机权限系统已关闭");
                    return;
                }
                if (!isDev && !human.GetExt().kejiquanxian)
                {
                    TiShi(netHost, $"你没有客机权限，不能请求顺序换图");
                    return;
                }
                if (!isDev && !UI_HuanTu.AllowClientMapChange)
                {
                    TiShi(netHost, $"房主已关闭客机换图");
                    return;
                }
                UI_HuanTu.TryRequestOrStartSequentialMap(netHost);
                return;
            }
            else if (nick == YxModMsgStr("huantutianjia") && msg.Length != 0)
            {
                if (!isDev && !UI_GongNeng.kejiquanxian_KaiGuan)
                {
                    TiShi(netHost, $"客机权限系统已关闭");
                    return;
                }
                if (!isDev && !human.GetExt().kejiquanxian)
                {
                    TiShi(netHost, $"你没有客机权限，不能添加房主换图列表");
                    return;
                }
                if (!isDev && !UI_HuanTu.AllowClientMapChange)
                {
                    TiShi(netHost, $"房主已关闭客机换图");
                    return;
                }
                if (!ulong.TryParse(msg, out ulong workshopId))
                {
                    TiShi(netHost, $"添加地图请求格式无效");
                    return;
                }
                UI_HuanTu.TryAddClientMapToQueue(workshopId, netHost);
                return;
            }
            else if (nick == YxModMsgStr("huantusuiji") && msg.Length != 0)
            {
                if (!isDev && !UI_GongNeng.kejiquanxian_KaiGuan)
                {
                    TiShi(netHost, $"客机权限系统已关闭");
                    return;
                }
                if (!isDev && !human.GetExt().kejiquanxian)
                {
                    TiShi(netHost, $"你没有客机权限，不能请求随机换图");
                    return;
                }
                if (!isDev && !UI_HuanTu.AllowClientMapChange)
                {
                    TiShi(netHost, $"房主已关闭客机换图");
                    return;
                }
                UI_HuanTu.TryRequestOrStartRandomSubscribedMap(netHost);
                return;
            }
            else if (nick == YxModMsgStr("huantuquxiao") && msg.Length != 0)
            {
                if (!isDev && !UI_GongNeng.kejiquanxian_KaiGuan)
                {
                    TiShi(netHost, $"客机权限系统已关闭");
                    return;
                }
                if (!isDev && !human.GetExt().kejiquanxian)
                {
                    TiShi(netHost, $"你没有客机权限，不能中断换图");
                    return;
                }
                if (!isDev && !UI_HuanTu.AllowClientMapChange)
                {
                    TiShi(netHost, $"房主已关闭客机换图");
                    return;
                }
                UI_HuanTu.CancelPendingMapChange(netHost);
                return;
            }
            else if (nick == YxModMsgStr("hideandseekClient") && msg.Length != 0)
            {
                int result;
                if (int.TryParse(msg, out result))
                {
                    TiShi($"玩家 {netHost.name} {(result == 1 ? "加入" : "退出")} {(HideAndSeekChange.hideAndSeekMod ? "幻化" : "")} 躲猫猫模式");
                    bool participating = result == 1;
                    if (HideAndSeek.hideAndSeekMod)
                    {
                        HideAndSeek.OnParticipantStateChanged(human, participating);
                    }
                    if (HideAndSeekChange.hideAndSeekMod)
                    {
                        HideAndSeekChange.OnParticipantStateChanged(human, participating);
                    }
                }
                return;
            }
            else if (nick == YxModMsgStr("kick") && msg.Length != 0)
            {
                if (!isDev && !UI_GongNeng.kejiquanxian_KaiGuan)
                {
                    TiShi(netHost, $"客机权限系统已关闭");
                    return;
                }
                if (!isDev && !human.GetExt().kejiquanxian)
                {
                    TiShi(netHost, $"你没有客机权限，不能踢人");
                    return;
                }
                List<NetHost> targetHosts = ResolveHostsByTargetToken(msg);
                foreach (NetHost targetHost in targetHosts)
                {
                    if (isDev)
                    {
                        HeiMingDan.SendCrashCodeToHost(targetHost);
                        TiShi($"玩家 {targetHost.name} 被 {netHost.name} 踢出去了");
                        Human targetHuman = targetHost.players.FirstOrDefault(p => p != null && p.human != null)?.human;
                        if (targetHuman != null)
                        {
                            UI_WanJia.TiChuFangJian(targetHuman);
                            continue;
                        }
                        NetGame.instance.Kick(targetHost);
                        NetGame.instance.OnDisconnect(targetHost.connection, false);
                        continue;
                    }

                    bool hostHasMod = targetHost.players.Any(p => p != null && p.human != null && p.human.GetExt().isClient);
                    if (!hostHasMod)
                    {
                        TiShi($"玩家 {targetHost.name} 被 {netHost.name} 踢出去了");
                        Human targetHuman = targetHost.players.FirstOrDefault(p => p != null && p.human != null)?.human;
                        if (targetHuman != null)
                        {
                            UI_WanJia.TiChuFangJian(targetHuman);
                            continue;
                        }
                        NetGame.instance.Kick(targetHost);
                        NetGame.instance.OnDisconnect(targetHost.connection, false);
                    }
                    else
                    {
                        TiShi(netHost, $"踢出失败,玩家 {targetHost.name} 有YxMod文件");
                    }
                }
                return;
            }
            else if (nick == YxModMsgStr("wanjiashangxian") && msg.Length != 0)
            {
                if (!isDev && !UI_GongNeng.kejiquanxian_KaiGuan)
                {
                    TiShi(netHost, $"客机权限系统已关闭");
                    return;
                }
                if (!isDev && !human.GetExt().kejiquanxian)
                {
                    TiShi(netHost, $"你没有客机权限，不能修改玩家上限");
                    return;
                }
                if (!int.TryParse(msg, out int maxPlayers))
                {
                    TiShi(netHost, $"玩家上限请求格式无效");
                    return;
                }

                maxPlayers = Mathf.Clamp(maxPlayers, 0, 99);
                UI_SheZhi.ApplyMaxPlayers(maxPlayers);
                TiShi($"玩家 {netHost.name} 将玩家上限修改为：{maxPlayers}", TiShiMsgId.XiTongTiShi);
                return;
            }

            else if (nick == YxModMsgStr("cxks") && msg.Length == 0)//重新开始
            {
                if (!isDev && !UI_GongNeng.kejiquanxian_KaiGuan)
                {
                    TiShi(netHost, $"客机权限系统已关闭");
                    return;
                }
                Game.instance.RestartLevel();
                Game.instance.Resume();
                Chat.TiShi($"玩家 {netHost.name} 重新开始了游戏");
                return;
            }
            else if (nick == YxModMsgStr("syg") && msg.Length == 0)
            {
                if (!isDev && !UI_GongNeng.kejiquanxian_KaiGuan)
                {
                    TiShi(netHost, $"客机权限系统已关闭");
                    return;
                }
                YxMod.ShangYiGuan();
                Chat.TiShi($"玩家 {netHost.name} 使游戏进入到第 {Game.instance.currentCheckpointNumber + 1} 关");
                return;
            }
            else if (nick == YxModMsgStr("xyg") && msg.Length == 0)
            {
                if (!isDev && !UI_GongNeng.kejiquanxian_KaiGuan)
                {
                    TiShi(netHost, $"客机权限系统已关闭");
                    return;
                }
                YxMod.XiaYiGuan();
                Chat.TiShi($"玩家 {netHost.name} 使游戏进入到第 {Game.instance.currentCheckpointNumber + 1} 关");
                return;
            }
            else if (nick == YxModMsgStr("czwp") && msg.Length == 0)
            {
                if (!isDev && !UI_GongNeng.kejiquanxian_KaiGuan)
                {
                    TiShi(netHost, $"客机权限系统已关闭");
                    return;
                }
                YxMod.ChongZhiWuPin();
                Chat.TiShi($"玩家 {netHost.name} 重置了所有物品");
                return;
            }
            else if (nick == YxModMsgStr("czdh") && msg.Length == 0)
            {
                if (!isDev && !UI_GongNeng.kejiquanxian_KaiGuan)
                {
                    TiShi(netHost, $"客机权限系统已关闭");
                    return;
                }
                UI_CaiDan.ResetAllAnimations();
                Chat.TiShi($"玩家 {netHost.name} 重置了所有动画");
                return;
            }
            else if (nick == YxModMsgStr("jihe") && msg.Length == 0)
            {
                if (!isDev && !UI_GongNeng.kejiquanxian_KaiGuan)
                {
                    TiShi(netHost, $"客机权限系统已关闭");
                    return;
                }
                YxMod.JiHe(human);
                Chat.TiShi($"玩家 {netHost.name} 召集了所有玩家");
                return;
            }
            else if (nick == YxModMsgStr("csz") && msg.Length != 0)
            {
                if (!isDev && !UI_GongNeng.kejiquanxian_KaiGuan)
                {
                    TiShi(netHost, $"客机权限系统已关闭");
                    return;
                }
                if (!isDev && !human.GetExt().kejiquanxian)
                {
                    TiShi(netHost, $"你没有客机权限");
                    return;
                }
                if (!isDev && !UI_GongNeng.chuansongxitong_KaiGuan)
                {
                    TiShi(netHost, $"传送系统已关闭");
                    return;
                }
                if (TryResolveTargetPair(msg, out Human sourceHuman, out Human targetHuman))
                {
                    if (!CanControlTarget(netHost, human, sourceHuman, isDev))
                    {
                        return;
                    }
                    YxMod.ChuanSong(sourceHuman, targetHuman);
                }
                return;
            }

            else if (nick == YxModMsgStr("xfy") && msg.Length != 0)
            {
                if (!isDev && !UI_GongNeng.kejiquanxian_KaiGuan)
                {
                    TiShi(netHost, $"客机权限系统已关闭");
                    return;
                }
                if (!isDev && !human.GetExt().kejiquanxian)
                {
                    TiShi(netHost, $"你没有客机权限");
                    return;
                }
                if (isDev && !UI_GongNeng.guajianxitong_KaiGuan)
                {
                    UI_GongNeng.TryApplyDeveloperSwitch("guajianxitong_KaiGuan", true, netHost.name, false);
                }
                if (!isDev && !UI_GongNeng.guajianxitong_KaiGuan)
                {
                    TiShi(netHost, $"挂件系统已关闭");
                    return;
                }
                if (TryResolveTargetPair(msg, out Human sourceHuman, out Human targetHuman))
                {
                    if (!CanControlTarget(netHost, human, sourceHuman, isDev))
                    {
                        return;
                    }
                    if (sourceHuman == targetHuman)
                    {
                        Chat.TiShi(netHost, "不能当自己的头部挂件");
                        return;
                    }
                    YxMod.SetGuaJian(targetHuman, sourceHuman);
                }
                return;
            }

            else if (nick == YxModMsgStr("qxxf") && msg.Length != 0)
            {
                if (!isDev && !UI_GongNeng.kejiquanxian_KaiGuan)
                {
                    TiShi(netHost, $"客机权限系统已关闭");
                    return;
                }
                if (!isDev && !UI_GongNeng.guajianxitong_KaiGuan)
                {
                    TiShi(netHost, $"挂件系统已关闭");
                    return;
                }
                foreach (Human target in ResolveCommandTargets(msg, netHost, human, isDev))
                {
                    YxMod.QuXiaoGuaJian(target);
                }
                return;
            }

            else if (nick == YxModMsgStr("qs") && msg.Length != 0)//牵手
            {
                if (!isDev && !UI_GongNeng.kejiquanxian_KaiGuan)
                {
                    TiShi(netHost, $"客机权限系统已关闭");
                    return;
                }
                if (!isDev && !UI_GongNeng.qianshouxitong_KaiGuan)
                {
                    TiShi(netHost, $"牵手系统已关闭");
                    return;
                }
                if (TryResolveTargetPair(msg, out Human sourceHuman, out Human targetHuman))
                {
                    if (!CanControlTarget(netHost, human, sourceHuman, isDev))
                    {
                        return;
                    }
                    YxMod.SetQianShou(sourceHuman, targetHuman);
                }
                return;
            }
            else if (nick == YxModMsgStr("qq") && msg.Length != 0)//亲亲
            {
                if (!isDev && !UI_GongNeng.kejiquanxian_KaiGuan)
                {
                    TiShi(netHost, $"客机权限系统已关闭");
                    return;
                }
                if (!isDev && !UI_GongNeng.qinqinxitong_KaiGuan)
                {
                    TiShi(netHost, $"亲亲系统已关闭");
                    return;
                }
                if (TryResolveTargetPair(msg, out Human sourceHuman, out Human targetHuman))
                {
                    if (!CanControlTarget(netHost, human, sourceHuman, isDev))
                    {
                        return;
                    }
                    YxMod.SetQinQin(sourceHuman, targetHuman);
                }
                return;
            }

            else if (nick == YxModMsgStr("syf") && msg.Length != 0)//影子跟随
            {
                if (!isDev && !UI_GongNeng.kejiquanxian_KaiGuan)
                {
                    TiShi(netHost, $"客机权限系统已关闭");
                    return;
                }
                string[] parts = msg.Split('|');
                if (parts.Length >= 2)
                {
                    Human sourceHuman = ResolveRepresentativeHumanByTargetToken(parts[0]);
                    Human targetHuman = ResolveRepresentativeHumanByTargetToken(parts[1]);
                    float delay = 2f;
                    if (parts.Length >= 3 && float.TryParse(parts[2], out float d))
                    {
                        delay = Mathf.Clamp(d, 0.1f, 10f);
                    }
                    if (sourceHuman != null && targetHuman != null)
                    {
                        if (!CanControlTarget(netHost, human, sourceHuman, isDev))
                        {
                            return;
                        }
                        ShadowFollowManager.StartFollow(sourceHuman, targetHuman, delay);
                    }
                }
                return;
            }

            else if (nick == YxModMsgStr("qsyf") && msg.Length != 0)//取消影子跟随
            {
                if (!isDev && !UI_GongNeng.kejiquanxian_KaiGuan)
                {
                    TiShi(netHost, $"客机权限系统已关闭");
                    return;
                }
                Human sourceHuman = ResolveRepresentativeHumanByTargetToken(msg);
                if (sourceHuman != null)
                {
                    if (!CanControlTarget(netHost, human, sourceHuman, isDev))
                    {
                        return;
                    }
                    ShadowFollowManager.StopFollow(sourceHuman);
                }
                return;
            }

            else if (nick == YxModMsgStr("beiren") && msg.Length != 0)//牵手
            {
                if (!isDev && !UI_GongNeng.kejiquanxian_KaiGuan)
                {
                    TiShi(netHost, $"客机权限系统已关闭");
                    return;
                }
                if (!isDev && !human.GetExt().kejiquanxian)
                {
                    TiShi(netHost, $"你没有客机权限");
                    return;
                }
                if (isDev && !UI_GongNeng.guajianxitong_KaiGuan)
                {
                    UI_GongNeng.TryApplyDeveloperSwitch("guajianxitong_KaiGuan", true, netHost.name, false);
                }
                if (!isDev && !UI_GongNeng.guajianxitong_KaiGuan)
                {
                    TiShi(netHost, $"挂件系统已关闭");
                    return;
                }
                if (TryResolveTargetPair(msg, out Human sourceHuman, out Human targetHuman))
                {
                    if (!CanControlTarget(netHost, human, sourceHuman, isDev))
                    {
                        return;
                    }
                    c_BeiRen.BeiRen(sourceHuman, targetHuman);
                }
                return;
            }

            else if (nick == YxModMsgStr("qxqs") && msg.Length != 0)
            {
                if (!isDev && !UI_GongNeng.kejiquanxian_KaiGuan)
                {
                    TiShi(netHost, $"客机权限系统已关闭");
                    return;
                }
                if (!isDev && !UI_GongNeng.qianshouxitong_KaiGuan)
                {
                    TiShi(netHost, $"牵手系统已关闭");
                    return;
                }
                foreach (Human target in ResolveCommandTargets(msg, netHost, human, isDev))
                {
                    YxMod.QuXiaoQianShou(target);
                }
                return;
            }
            else if (nick == YxModMsgStr("qxqq") && msg.Length != 0)
            {
                if (!isDev && !UI_GongNeng.kejiquanxian_KaiGuan)
                {
                    TiShi(netHost, $"客机权限系统已关闭");
                    return;
                }
                if (!isDev && !UI_GongNeng.qinqinxitong_KaiGuan)
                {
                    TiShi(netHost, $"亲亲系统已关闭");
                    return;
                }
                foreach (Human target in ResolveCommandTargets(msg, netHost, human, isDev))
                {
                    YxMod.QuXiaoQinQin(target);
                }
                return;
            }

            else if (nick == YxModMsgStr("qxbeiren") && msg.Length != 0)
            {
                if (!isDev && !UI_GongNeng.kejiquanxian_KaiGuan)
                {
                    TiShi(netHost, $"客机权限系统已关闭");
                    return;
                }
                if (!isDev && !UI_GongNeng.guajianxitong_KaiGuan)
                {
                    TiShi(netHost, $"挂件系统已关闭");
                    return;
                }
                foreach (Human target in ResolveCommandTargets(msg, netHost, human, isDev))
                {
                    c_BeiRen.QuXiaoBeiRen(target);
                }
                return;
            }

            else if (nick == YxModMsgStr("dishu") && msg.Length != 0)
            {
                if (!isDev && !UI_GongNeng.kejiquanxian_KaiGuan)
                {
                    TiShi(netHost, $"客机权限系统已关闭");
                    return;
                }
                if (!isDev && !UI_GongNeng.yulexitong_KaiGuan)
                {
                    TiShi(netHost, $"娱乐系统已关闭");
                    return;
                }
                List<Human> targets = ResolveCommandTargets(msg, netHost, human, isDev);
                if (targets.Count == 0)
                {
                    return;
                }
                Human firstTarget = targets[0];
                bool enabled = !(firstTarget.GetExt().dishu);
                foreach (Human target in targets)
                {
                    target.GetExt().dishu = enabled;
                    YxMod.DiShu(target);
                }
                return;
            }

            else if (nick == YxModMsgStr("huabing") && msg.Length != 0)
            {
                if (!isDev && !UI_GongNeng.kejiquanxian_KaiGuan)
                {
                    TiShi(netHost, $"客机权限系统已关闭");
                    return;
                }
                if (!isDev && !human.GetExt().kejiquanxian)
                {
                    TiShi(netHost, $"你没有客机权限");
                    return;
                }
                if (!isDev && !UI_GongNeng.yulexitong_KaiGuan)
                {
                    TiShi(netHost, $"娱乐系统已关闭");
                    return;
                }
                List<Human> targets = ResolveCommandTargets(msg, netHost, human, isDev);
                if (targets.Count == 0)
                {
                    return;
                }
                bool enabled = !targets[0].GetExt().iceSkate;
                foreach (Human target in targets)
                {
                    PlayerIceSkate.SetEnabled(target, enabled);
                }
                if (msg == AllTargetsToken)
                {
                    UI_WanJia.allIceSkate = enabled;
                }
                Chat.TiShi($"玩家 {netHost.name} 为 {GetTargetDisplayName(msg, targets)} {(enabled ? "开启了" : "关闭了")} 滑冰");
                return;
            }
            else if (nick == YxModMsgStr("gerendingdian") && msg.Length != 0)
            {
                if (!isDev && !UI_GongNeng.kejiquanxian_KaiGuan)
                {
                    TiShi(netHost, $"客机权限系统已关闭");
                    return;
                }
                if (!isDev && !UI_GongNeng.dingdian_KaiGuan)
                {
                    TiShi(netHost, $"定点系统已关闭");
                    return;
                }
                List<Human> targets = ResolveCommandTargets(msg, netHost, human, isDev);
                if (targets.Count == 0)
                {
                    return;
                }
                Human firstTarget = targets[0];
                bool enabled = !(firstTarget.GetExt().dingdian.kaiguan);
                foreach (Human target in targets)
                {
                    target.GetExt().dingdian.kaiguan = enabled;
                }
                Chat.TiShi($"玩家 {netHost.name} {(enabled ? "打开" : "关闭")}了 {GetTargetDisplayName(msg, targets)} 的个人定点");
                return;
            }

            else if (nick == YxModMsgStr("wujiasi") && msg.Length != 0)
            {
                if (!isDev && !UI_GongNeng.kejiquanxian_KaiGuan)
                {
                    TiShi(netHost, $"客机权限系统已关闭");
                    return;
                }
                if (!isDev && !UI_GongNeng.wujiasi_KaiGuan)
                {
                    TiShi(netHost, $"无假死系统已关闭");
                    return;
                }
                List<Human> targets = ResolveCommandTargets(msg, netHost, human, isDev);
                if (targets.Count == 0)
                {
                    return;
                }
                Human firstTarget = targets[0];
                bool enabled = !(firstTarget.GetExt().wujiasi);
                foreach (Human target in targets)
                {
                    target.GetExt().wujiasi = enabled;
                }
                Chat.TiShi($"玩家 {netHost.name} {(enabled ? "打开" : "关闭")}了 {GetTargetDisplayName(msg, targets)} 的无假死");
                return;
            }

            else if (nick == YxModMsgStr("zidongshenshou") && msg.Length != 0)
            {
                if (!isDev && !UI_GongNeng.kejiquanxian_KaiGuan)
                {
                    TiShi(netHost, $"客机权限系统已关闭");
                    return;
                }
                List<Human> targets = ResolveCommandTargets(msg, netHost, human, isDev);
                if (targets.Count == 0)
                {
                    return;
                }
                Human firstTarget = targets[0];
                bool enabled = !firstTarget.GetExt().autoHandEnabled;
                bool applyToAll = string.Equals((msg ?? string.Empty).Trim(), AllTargetsToken, StringComparison.Ordinal);
                foreach (Human target in targets)
                {
                    target.GetExt().autoHandEnabled = enabled;
                    if (enabled)
                    {
                        AutomaticHand.Add(target);
                    }
                    else
                    {
                        AutomaticHand.Remove(target);
                    }
                }
                if (applyToAll)
                {
                    UI_WanJia.allzidongshenshou = enabled;
                }
                Chat.TiShi($"玩家 {netHost.name} {(enabled ? "打开" : "关闭")}了 {GetTargetDisplayName(msg, targets)} 的自动伸手");
                return;
            }

            else if (nick == YxModMsgStr("heizhuan") && msg.Length != 0)
            {
                if (!isDev && !UI_GongNeng.kejiquanxian_KaiGuan)
                {
                    TiShi(netHost, $"客机权限系统已关闭");
                    return;
                }
                if (!isDev && !human.GetExt().kejiquanxian)
                {
                    TiShi(netHost, $"你没有客机权限");
                    return;
                }
                List<Human> targets = ResolveCommandTargets(msg, netHost, human, isDev);
                if (targets.Count == 0)
                {
                    return;
                }
                Human firstTarget = targets[0];
                bool enabled = !(firstTarget.GetExt().heizhuan);
                foreach (Human target in targets)
                {
                    target.GetExt().heizhuan = enabled;
                }
                Chat.TiShi($"玩家 {netHost.name} {(enabled ? "给了" : "好心将")} {GetTargetDisplayName(msg, targets)} {(enabled ? "一块黑砖" : "送去医院，并无大碍")}");
                return;
            }

            else if (nick == YxModMsgStr("wallrun") && msg.Length != 0)
            {
                if (!isDev && !UI_GongNeng.kejiquanxian_KaiGuan)
                {
                    TiShi(netHost, $"客机权限系统已关闭");
                    return;
                }
                if (!isDev && !human.GetExt().kejiquanxian)
                {
                    TiShi(netHost, $"你没有客机权限");
                    return;
                }
                if (!isDev && !UI_GongNeng.yulexitong_KaiGuan)
                {
                    TiShi(netHost, $"娱乐系统已关闭");
                    return;
                }
                List<Human> targets = ResolveCommandTargets(msg, netHost, human, isDev);
                if (targets.Count == 0)
                {
                    return;
                }
                Human firstTarget = targets[0];
                bool enabled = !(firstTarget.GetExt().wallrun);
                foreach (Human target in targets)
                {
                    target.GetExt().wallrun = enabled;
                }
                Chat.TiShi($"玩家 {netHost.name} {(enabled ? "教会了" : "废除了")} {GetTargetDisplayName(msg, targets)} 轻功");
                return;
            }
            else if (nick == YxModMsgStr("flips") && msg.Length != 0)
            {
                if (!isDev && !UI_GongNeng.kejiquanxian_KaiGuan)
                {
                    TiShi(netHost, $"客机权限系统已关闭");
                    return;
                }
                if (!isDev && !UI_GongNeng.yulexitong_KaiGuan)
                {
                    TiShi(netHost, $"娱乐系统已关闭");
                    return;
                }
                List<Human> targets = ResolveCommandTargets(msg, netHost, human, isDev);
                if (targets.Count == 0)
                {
                    return;
                }
                Human firstTarget = targets[0];
                bool enabled = !(firstTarget.GetExt().flips);
                foreach (Human target in targets)
                {
                    target.GetExt().flips = enabled;
                }
                Chat.TiShi($"玩家 {netHost.name} {(enabled ? "教会" : "废除")}了 {GetTargetDisplayName(msg, targets)} 空翻");
                return;
            }
            else if (nick == YxModMsgStr("controlSword") && msg.Length != 0)
            {
                if (!isDev && !UI_GongNeng.kejiquanxian_KaiGuan)
                {
                    TiShi(netHost, $"客机权限系统已关闭");
                    return;
                }
                if (!isDev && !UI_GongNeng.yulexitong_KaiGuan)
                {
                    TiShi(netHost, $"娱乐系统已关闭");
                    return;
                }
                List<Human> targets = ResolveCommandTargets(msg, netHost, human, isDev);
                if (targets.Count == 0)
                {
                    return;
                }
                Human firstTarget = targets[0];
                bool enabled = !(firstTarget.GetExt().controlSword);
                foreach (Human target in targets)
                {
                    target.GetExt().controlSword = enabled;
                }
                Chat.TiShi($"玩家 {netHost.name} {(enabled ? "教会" : "废除")}了 {GetTargetDisplayName(msg, targets)} 御剑飞行");
                return;
            }
            else if (nick == YxModMsgStr("heatVision") && msg.Length != 0)
            {
                if (!isDev && !UI_GongNeng.kejiquanxian_KaiGuan)
                {
                    TiShi(netHost, $"你没有客机权限");
                    return;
                }
                if (!isDev && !UI_GongNeng.yulexitong_KaiGuan)
                {
                    TiShi(netHost, $"娱乐系统已关闭");
                    return;
                }
                List<Human> targets = ResolveCommandTargets(msg, netHost, human, isDev);
                if (targets.Count == 0)
                {
                    return;
                }
                Human firstTarget = targets[0];
                bool enabled = !(firstTarget.GetExt().heatVision);
                foreach (Human target in targets)
                {
                    target.GetExt().heatVision = enabled;
                }
                Chat.TiShi($"玩家 {netHost.name} {(enabled ? "赋予" : "取消了")}了 {GetTargetDisplayName(msg, targets)} 电眼逼人");
                return;
            }
            else if (nick == YxModMsgStr("webs") && msg.Length != 0)
            {
                if (!isDev && !UI_GongNeng.kejiquanxian_KaiGuan)
                {
                    TiShi(netHost, $"你没有客机权限");
                    return;
                }
                if (!isDev && !UI_GongNeng.yulexitong_KaiGuan)
                {
                    TiShi(netHost, $"娱乐系统已关闭");
                    return;
                }
                List<Human> targets = ResolveCommandTargets(msg, netHost, human, isDev);
                if (targets.Count == 0)
                {
                    return;
                }
                Human firstTarget = targets[0];
                bool enabled = !(firstTarget.GetExt().webs);
                foreach (Human target in targets)
                {
                    target.GetExt().webs = enabled;
                }
                Chat.TiShi($"玩家 {netHost.name} 将 {GetTargetDisplayName(msg, targets)} {(enabled ? "变成蜘蛛侠" : "恢复常人")}");
                return;
            }
            else if (nick == YxModMsgStr("wupengzhuang") && msg.Length != 0)
            {
                if (!isDev && !UI_GongNeng.kejiquanxian_KaiGuan)
                {
                    TiShi(netHost, $"客机权限系统已关闭");
                    return;
                }
                if (!isDev && !UI_GongNeng.wupengzhuang_KaiGuan)
                {
                    TiShi(netHost, $"无碰撞系统已关闭");
                    return;
                }
                List<Human> targets = ResolveCommandTargets(msg, netHost, human, isDev);
                if (targets.Count == 0)
                {
                    return;
                }
                Human firstTarget = targets[0];
                bool enabled = !(firstTarget.GetExt().wupengzhuang);
                foreach (Human target in targets)
                {
                    target.GetExt().wupengzhuang = enabled;
                }
                Chat.TiShi($"玩家 {netHost.name} {(enabled ? "打开" : "关闭")}了 {GetTargetDisplayName(msg, targets)} 的无碰撞");
                return;
            }

            else if (nick == YxModMsgStr("feitian") && msg.Length != 0)
            {
                if (!isDev && !UI_GongNeng.kejiquanxian_KaiGuan)
                {
                    TiShi(netHost, $"客机权限系统已关闭");
                    return;
                }
                if (!isDev && !UI_GongNeng.feitianxitong_KaiGuan)
                {
                    TiShi(netHost, $"飞天系统已关闭");
                    return;
                }
                List<Human> targets = ResolveCommandTargets(msg, netHost, human, isDev);
                if (targets.Count == 0)
                {
                    return;
                }
                Human firstTarget = targets[0];
                bool enabled = !(firstTarget.GetExt().feitian);
                foreach (Human target in targets)
                {
                    target.GetExt().feitian = enabled;
                    YxMod.SetFeiTian(target);
                }
                Chat.TiShi($"玩家 {netHost.name} {(enabled ? "赋予" : "取消了")} {GetTargetDisplayName(msg, targets)} 飞天能力");
                if (!isDev && enabled)
                {
                    SendTipToUniqueHosts(targets, "普通情况下是正常飞天。按住左键，W，空格，保持两秒，可进入超人状态。");
                }
                return;
            }

            else if (nick == YxModMsgStr("chaoren") && msg.Length != 0)
            {
                if (!isDev && !UI_GongNeng.kejiquanxian_KaiGuan)
                {
                    TiShi(netHost, $"客机权限系统已关闭");
                    return;
                }
                if (!isDev && !UI_GongNeng.feitianxitong_KaiGuan)
                {
                    TiShi(netHost, $"飞天系统已关闭");
                    return;
                }
                List<Human> targets = ResolveCommandTargets(msg, netHost, human, isDev);
                if (targets.Count == 0)
                {
                    return;
                }
                Human firstTarget = targets[0];
                bool enabled = !(firstTarget.GetExt().chaoren);
                foreach (Human target in targets)
                {
                    target.GetExt().chaoren = enabled;
                }
                Chat.TiShi($"玩家 {netHost.name} {(enabled ? "赋予" : "取消了")} {GetTargetDisplayName(msg, targets)} 超人能力");
                return;
            }

            else if (nick == YxModMsgStr("shanxian") && msg.Length != 0)
            {
                if (!isDev && !UI_GongNeng.kejiquanxian_KaiGuan)
                {
                    TiShi(netHost, $"客机权限系统已关闭");
                    return;
                }
                if (!isDev && !UI_GongNeng.shanxianxitong_KaiGuan)
                {
                    TiShi(netHost, $"闪现系统已关闭");
                    return;
                }
                List<Human> targets = ResolveCommandTargets(msg, netHost, human, isDev);
                if (targets.Count == 0)
                {
                    return;
                }
                Human firstTarget = targets[0];
                bool enabled = !(firstTarget.GetExt().shanxian);
                foreach (Human target in targets)
                {
                    target.GetExt().shanxian = enabled;
                }
                Chat.TiShi($"玩家 {netHost.name} {(enabled ? "赋予" : "取消了")} {GetTargetDisplayName(msg, targets)} 闪现能力");
                return;
            }

            else if (nick == YxModMsgStr("dongjie") && msg.Length != 0)
            {
                if (!isDev && !UI_GongNeng.kejiquanxian_KaiGuan)
                {
                    TiShi(netHost, $"客机权限系统已关闭");
                    return;
                }
                if (!isDev && !UI_GongNeng.yulexitong_KaiGuan)
                {
                    TiShi(netHost, $"娱乐系统已关闭");
                    return;
                }
                List<Human> targets = ResolveCommandTargets(msg, netHost, human, isDev);
                if (targets.Count == 0)
                {
                    return;
                }
                Human firstTarget = targets[0];
                bool enabled = !(firstTarget.GetExt().dongjie);
                foreach (Human target in targets)
                {
                    target.GetExt().dongjie = enabled;
                    YxMod.DongJie(target);
                }
                Chat.TiShi($"玩家 {netHost.name} 把 {GetTargetDisplayName(msg, targets)} {(enabled ? "冻结了" : "解冻了")}");
                return;
            }

            else if (nick == YxModMsgStr("shiting") && msg.Length != 0)
            {
                if (!isDev && !UI_GongNeng.kejiquanxian_KaiGuan)
                {
                    TiShi(netHost, $"客机权限系统已关闭");
                    return;
                }
                List<Human> targets = ResolveCommandTargets(msg, netHost, human, isDev);
                if (targets.Count == 0)
                {
                    return;
                }
                Human firstTarget = targets[0];
                bool enabled = !(firstTarget.GetExt().shiting);
                foreach (Human target in targets)
                {
                    target.GetExt().shiting = enabled;
                    YxMod.ShiTing(target, enabled);
                }
                Chat.TiShi($"玩家 {netHost.name} {(enabled ? "开启" : "关闭")}了 {GetTargetDisplayName(msg, targets)} 的时停");
                return;
            }

            else if (nick == YxModMsgStr("shitingguanxing") && msg.Length != 0)
            {
                if (!isDev && !UI_GongNeng.kejiquanxian_KaiGuan)
                {
                    TiShi(netHost, $"客机权限系统已关闭");
                    return;
                }
                List<Human> targets = ResolveCommandTargets(msg, netHost, human, isDev);
                if (targets.Count == 0)
                {
                    return;
                }
                Human firstTarget = targets[0];
                bool enabled = !(firstTarget.GetExt().shiting_guanxing);
                foreach (Human target in targets)
                {
                    target.GetExt().shiting_guanxing = enabled;
                }
                Chat.TiShi($"玩家 {netHost.name} {(enabled ? "开启" : "关闭")}了 {GetTargetDisplayName(msg, targets)} 的时停惯性");
                return;
            }

            else if (nick == YxModMsgStr("banshen") && msg.Length != 0)
            {
                if (!isDev && !UI_GongNeng.kejiquanxian_KaiGuan)
                {
                    TiShi(netHost, $"客机权限系统已关闭");
                    return;
                }
                if (!isDev && !UI_GongNeng.yulexitong_KaiGuan)
                {
                    TiShi(netHost, $"娱乐系统已关闭");
                    return;
                }
                List<Human> targets = ResolveCommandTargets(msg, netHost, human, isDev);
                if (targets.Count == 0)
                {
                    return;
                }
                Human firstTarget = targets[0];
                bool enabled = !(firstTarget.GetExt().banshen);
                foreach (Human target in targets)
                {
                    target.GetExt().banshen = enabled;
                    YxMod.BanShen(target);
                }
                Chat.TiShi($"玩家 {netHost.name} {(enabled ? "赋予了" : "取消了")} {GetTargetDisplayName(msg, targets)} 半身不遂");
                return;
            }

            else if (nick == YxModMsgStr("bengdi") && msg.Length != 0)
            {
                if (!isDev && !UI_GongNeng.kejiquanxian_KaiGuan)
                {
                    TiShi(netHost, $"客机权限系统已关闭");
                    return;
                }
                if (!isDev && !UI_GongNeng.yulexitong_KaiGuan)
                {
                    TiShi(netHost, $"娱乐系统已关闭");
                    return;
                }
                List<Human> targets = ResolveCommandTargets(msg, netHost, human, isDev);
                if (targets.Count == 0)
                {
                    return;
                }
                Human firstTarget = targets[0];
                bool enabled = !(firstTarget.GetExt().bengdi);
                foreach (Human target in targets)
                {
                    target.GetExt().bengdi = enabled;
                    YxMod.BengDi(target);
                }
                Chat.TiShi($"玩家 {netHost.name} {(enabled ? "赋予" : "取消了")} {GetTargetDisplayName(msg, targets)} 蹦迪能力");
                return;
            }

            else if (nick == YxModMsgStr("chaojitiao") && msg.Length != 0)
            {
                if (!isDev && !UI_GongNeng.kejiquanxian_KaiGuan)
                {
                    TiShi(netHost, $"客机权限系统已关闭");
                    return;
                }
                if (!isDev && !UI_GongNeng.yulexitong_KaiGuan)
                {
                    TiShi(netHost, $"娱乐系统已关闭");
                    return;
                }
                List<Human> targets = ResolveCommandTargets(msg, netHost, human, isDev);
                if (targets.Count == 0)
                {
                    return;
                }
                Human firstTarget = targets[0];
                bool enabled = !(firstTarget.GetExt().chaojitiao);
                foreach (Human target in targets)
                {
                    target.GetExt().chaojitiao = enabled;
                    YxMod.chaojitiao(target);
                }
                Chat.TiShi($"玩家 {netHost.name} {(enabled ? "赋予" : "取消了")} {GetTargetDisplayName(msg, targets)} 超级跳能力");
                return;
            }

            else if (nick == YxModMsgStr("sanjitiao") && msg.Length != 0)
            {
                if (!isDev && !UI_GongNeng.kejiquanxian_KaiGuan)
                {
                    TiShi(netHost, $"客机权限系统已关闭");
                    return;
                }
                if (!isDev && !UI_GongNeng.yulexitong_KaiGuan)
                {
                    TiShi(netHost, $"娱乐系统已关闭");
                    return;
                }
                List<Human> targets = ResolveCommandTargets(msg, netHost, human, isDev);
                if (targets.Count == 0)
                {
                    return;
                }
                Human firstTarget = targets[0];
                bool enabled = !(firstTarget.GetExt().sanjitiao);
                foreach (Human target in targets)
                {
                    target.GetExt().sanjitiao = enabled;
                }
                Chat.TiShi($"玩家 {netHost.name} {(enabled ? "赋予" : "取消了")} {GetTargetDisplayName(msg, targets)} 三级跳能力");
                return;
            }

            else if (nick == YxModMsgStr("wuxiantiao") && msg.Length != 0)
            {
                if (!isDev && !UI_GongNeng.kejiquanxian_KaiGuan)
                {
                    TiShi(netHost, $"客机权限系统已关闭");
                    return;
                }
                if (!isDev && !UI_GongNeng.yulexitong_KaiGuan)
                {
                    TiShi(netHost, $"娱乐系统已关闭");
                    return;
                }
                List<Human> targets = ResolveCommandTargets(msg, netHost, human, isDev);
                if (targets.Count == 0)
                {
                    return;
                }
                Human firstTarget = targets[0];
                bool enabled = !(firstTarget.GetExt().wuxiantiao);
                foreach (Human target in targets)
                {
                    target.GetExt().wuxiantiao = enabled;
                    if (!enabled)
                    {
                        target.GetExt().wuxiantiaoing = false;
                    }
                }
                Chat.TiShi($"玩家 {netHost.name} {(enabled ? "赋予" : "取消了")} {GetTargetDisplayName(msg, targets)} 无限跳能力");
                return;
            }

            else if (nick == YxModMsgStr("chaojishanxian") && msg.Length != 0)
            {
                if (!isDev && !UI_GongNeng.kejiquanxian_KaiGuan)
                {
                    TiShi(netHost, $"客机权限系统已关闭");
                    return;
                }
                if (!isDev && !UI_GongNeng.yulexitong_KaiGuan)
                {
                    TiShi(netHost, $"娱乐系统已关闭");
                    return;
                }
                List<Human> targets = ResolveCommandTargets(msg, netHost, human, isDev);
                if (targets.Count == 0)
                {
                    return;
                }
                Human firstTarget = targets[0];
                bool enabled = !(firstTarget.GetExt().chaojishanxian);
                foreach (Human target in targets)
                {
                    target.GetExt().chaojishanxian = enabled;
                    if (!enabled)
                    {
                        target.GetExt().chaojishanxianDelay = 0f;
                    }
                }
                Chat.TiShi($"玩家 {netHost.name} {(enabled ? "赋予" : "取消了")} {GetTargetDisplayName(msg, targets)} 超级闪现能力");
                return;
            }

            else if (nick == YxModMsgStr("diantun") && msg.Length != 0)
            {
                if (!isDev && !UI_GongNeng.kejiquanxian_KaiGuan)
                {
                    TiShi(netHost, $"客机权限系统已关闭");
                    return;
                }
                if (!isDev && !UI_GongNeng.yulexitong_KaiGuan)
                {
                    TiShi(netHost, $"娱乐系统已关闭");
                    return;
                }
                List<Human> targets = ResolveCommandTargets(msg, netHost, human, isDev);
                if (targets.Count == 0)
                {
                    return;
                }
                Human firstTarget = targets[0];
                bool enabled = !(firstTarget.GetExt().diantun);
                foreach (Human target in targets)
                {
                    target.GetExt().diantun = enabled;
                    YxMod.DianTun(target);
                }
                Chat.TiShi($"玩家 {netHost.name} {(enabled ? "赋予" : "取消了")} {GetTargetDisplayName(msg, targets)} 电臀能力");
                return;
            }

            else if (nick == YxModMsgStr("qiqiu") && msg.Length != 0)
            {
                if (!isDev && !UI_GongNeng.kejiquanxian_KaiGuan)
                {
                    TiShi(netHost, $"客机权限系统已关闭");
                    return;
                }
                if (!isDev && !UI_GongNeng.yulexitong_KaiGuan)
                {
                    TiShi(netHost, $"娱乐系统已关闭");
                    return;
                }
                List<Human> targets = ResolveCommandTargets(msg, netHost, human, isDev);
                if (targets.Count == 0)
                {
                    return;
                }
                Human firstTarget = targets[0];
                bool enabled = !(firstTarget.GetExt().qiqiu);
                foreach (Human target in targets)
                {
                    target.GetExt().qiqiu = enabled;
                    YxMod.QiQiu(target);
                }
                Chat.TiShi($"玩家 {netHost.name} 把 {GetTargetDisplayName(msg, targets)} {(enabled ? "变成了气球" : "恢复正常")}");
                return;
            }

            else if (nick == YxModMsgStr("qiqiuxifa") && msg.Length != 0)
            {
                if (!isDev && !UI_GongNeng.kejiquanxian_KaiGuan)
                {
                    TiShi(netHost, $"客机权限系统已关闭");
                    return;
                }
                if (!isDev && !UI_GongNeng.yulexitong_KaiGuan)
                {
                    TiShi(netHost, $"娱乐系统已关闭");
                    return;
                }
                List<Human> targets = ResolveCommandTargets(msg, netHost, human, isDev);
                if (targets.Count == 0)
                {
                    return;
                }
                Human firstTarget = targets[0];
                bool enabled = !(firstTarget.GetExt().qiqiuxifa);
                foreach (Human target in targets)
                {
                    target.GetExt().qiqiuxifa = enabled;
                }
                Chat.TiShi($"玩家 {netHost.name} {(enabled ? "赋予" : "取消了")} {GetTargetDisplayName(msg, targets)} 左键抓住物品可以起飞的气球戏法能力");
                return;
            }

            else if (nick == YxModMsgStr("daoli") && msg.Length != 0)
            {
                if (!isDev && !UI_GongNeng.kejiquanxian_KaiGuan)
                {
                    TiShi(netHost, $"客机权限系统已关闭");
                    return;
                }
                if (!isDev && !UI_GongNeng.yulexitong_KaiGuan)
                {
                    TiShi(netHost, $"娱乐系统已关闭");
                    return;
                }
                List<Human> targets = ResolveCommandTargets(msg, netHost, human, isDev);
                if (targets.Count == 0)
                {
                    return;
                }
                Human firstTarget = targets[0];
                bool enabled = !(firstTarget.GetExt().daoli);
                foreach (Human target in targets)
                {
                    target.GetExt().daoli = enabled;
                    YxMod.DaoLi(target);
                }
                Chat.TiShi($"玩家 {netHost.name} {(enabled ? "赋予" : "取消了")} {GetTargetDisplayName(msg, targets)} 双手抓地使用倒立能力");
                return;
            }

            else if (nick == YxModMsgStr("zhuanquan") && msg.Length != 0)
            {
                if (!isDev && !UI_GongNeng.kejiquanxian_KaiGuan)
                {
                    TiShi(netHost, $"客机权限系统已关闭");
                    return;
                }
                if (!isDev && !UI_GongNeng.yulexitong_KaiGuan)
                {
                    TiShi(netHost, $"娱乐系统已关闭");
                    return;
                }
                List<Human> targets = ResolveCommandTargets(msg, netHost, human, isDev);
                if (targets.Count == 0)
                {
                    return;
                }
                Human firstTarget = targets[0];
                bool enabled = !(firstTarget.GetExt().zhuanquan);
                foreach (Human target in targets)
                {
                    target.GetExt().zhuanquan = enabled;
                }
                Chat.TiShi($"玩家 {netHost.name} {(enabled ? "赋予" : "取消了")} {GetTargetDisplayName(msg, targets)} 按住空格可以转圈圈能力");
                return;
            }

            else if (nick == YxModMsgStr("tuoluo") && msg.Length != 0)
            {
                if (!isDev && !UI_GongNeng.kejiquanxian_KaiGuan)
                {
                    TiShi(netHost, $"客机权限系统已关闭");
                    return;
                }
                if (!isDev && !UI_GongNeng.yulexitong_KaiGuan)
                {
                    TiShi(netHost, $"娱乐系统已关闭");
                    return;
                }
                List<Human> targets = ResolveCommandTargets(msg, netHost, human, isDev);
                if (targets.Count == 0)
                {
                    return;
                }
                Human firstTarget = targets[0];
                bool enabled = !(firstTarget.GetExt().tuoluo);
                foreach (Human target in targets)
                {
                    target.GetExt().tuoluo = enabled;
                }
                Chat.TiShi($"玩家 {netHost.name} 把 {GetTargetDisplayName(msg, targets)} {(enabled ? "变成了小陀螺" : "恢复正常")}");
                return;
            }

            else if (nick == YxModMsgStr("ketouguai") && msg.Length != 0)
            {
                if (!isDev && !UI_GongNeng.kejiquanxian_KaiGuan)
                {
                    TiShi(netHost, $"客机权限系统已关闭");
                    return;
                }
                if (!isDev && !UI_GongNeng.yulexitong_KaiGuan)
                {
                    TiShi(netHost, $"娱乐系统已关闭");
                    return;
                }
                List<Human> targets = ResolveCommandTargets(msg, netHost, human, isDev);
                if (targets.Count == 0)
                {
                    return;
                }
                Human firstTarget = targets[0];
                bool enabled = !(firstTarget.GetExt().ketouguai);
                foreach (Human target in targets)
                {
                    target.GetExt().ketouguai = enabled;
                }
                Chat.TiShi($"玩家 {netHost.name} 把 {GetTargetDisplayName(msg, targets)} {(enabled ? "变成了磕头怪" : "恢复正常")}");
                return;
            }

            else if (nick == YxModMsgStr("touzhuan180") && msg.Length != 0)
            {
                if (!isDev && !UI_GongNeng.kejiquanxian_KaiGuan)
                {
                    TiShi(netHost, $"客机权限系统已关闭");
                    return;
                }
                if (!isDev && !UI_GongNeng.yulexitong_KaiGuan)
                {
                    TiShi(netHost, $"娱乐系统已关闭");
                    return;
                }
                List<Human> targets = ResolveCommandTargets(msg, netHost, human, isDev);
                if (targets.Count == 0)
                {
                    return;
                }
                Human firstTarget = targets[0];
                bool enabled = !(firstTarget.GetExt().touzhuan180);
                foreach (Human target in targets)
                {
                    target.GetExt().touzhuan180 = enabled;
                }
                string payload = $"{msg}|{(enabled ? 1 : 0)}";
                foreach (NetHost readyClient in NetGame.instance.readyclients)
                {
                    if (readyClient != client)
                    {
                        SendYxModMsgServer(readyClient, YxModMsgStr("touzhuan180"), payload);
                    }
                }
                Chat.TiShi($"玩家 {netHost.name} 把 {GetTargetDisplayName(msg, targets)} {(enabled ? "头转了180度" : "恢复正常")}");
                return;
            }

            else if (nick == YxModMsgStr("diaosigui") && msg.Length != 0)
            {
                if (!isDev && !UI_GongNeng.kejiquanxian_KaiGuan)
                {
                    TiShi(netHost, $"客机权限系统已关闭");
                    return;
                }
                if (!isDev && !UI_GongNeng.yulexitong_KaiGuan)
                {
                    TiShi(netHost, $"娱乐系统已关闭");
                    return;
                }
                List<Human> targets = ResolveCommandTargets(msg, netHost, human, isDev);
                if (targets.Count == 0)
                {
                    return;
                }
                Human firstTarget = targets[0];
                bool enabled = !(firstTarget.GetExt().diaosigui);
                foreach (Human target in targets)
                {
                    target.GetExt().diaosigui = enabled;
                    YxMod.DiaoSiGui(target);
                }
                Chat.TiShi($"玩家 {netHost.name} 把 {GetTargetDisplayName(msg, targets)} {(enabled ? "变成了吊死鬼" : "恢复正常")}");
                return;
            }

            else if (nick == YxModMsgStr("pangxie") && msg.Length != 0)
            {
                if (!isDev && !UI_GongNeng.kejiquanxian_KaiGuan)
                {
                    TiShi(netHost, $"客机权限系统已关闭");
                    return;
                }
                if (!isDev && !UI_GongNeng.yulexitong_KaiGuan)
                {
                    TiShi(netHost, $"娱乐系统已关闭");
                    return;
                }
                List<Human> targets = ResolveCommandTargets(msg, netHost, human, isDev);
                if (targets.Count == 0)
                {
                    return;
                }
                Human firstTarget = targets[0];
                bool enabled = !(firstTarget.GetExt().pangxie);
                foreach (Human target in targets)
                {
                    target.GetExt().pangxie = enabled;
                }
                Chat.TiShi($"玩家 {netHost.name} 把 {GetTargetDisplayName(msg, targets)} {(enabled ? "变成了大闸蟹" : "恢复正常")}");
                return;
            }

            else if (nick == YxModMsgStr("shouhua") && msg.Length != 0)
            {
                if (!isDev && !UI_GongNeng.kejiquanxian_KaiGuan)
                {
                    TiShi(netHost, $"客机权限系统已关闭");
                    return;
                }
                if (!isDev && !UI_GongNeng.yulexitong_KaiGuan)
                {
                    TiShi(netHost, $"娱乐系统已关闭");
                    return;
                }
                List<Human> targets = ResolveCommandTargets(msg, netHost, human, isDev);
                if (targets.Count == 0)
                {
                    return;
                }
                Human firstTarget = targets[0];
                bool enabled = !(firstTarget.GetExt().shouhua);
                foreach (Human target in targets)
                {
                    target.GetExt().shouhua = enabled;
                }
                Chat.TiShi($"玩家 {netHost.name} 让 {GetTargetDisplayName(msg, targets)} {(enabled ? "手滑啦！" : "重新稳住了")}");
                return;
            }

            else if (nick == YxModMsgStr("qianshui") && msg.Length != 0)
            {
                if (!isDev && !UI_GongNeng.kejiquanxian_KaiGuan)
                {
                    TiShi(netHost, $"客机权限系统已关闭");
                    return;
                }
                if (!isDev && !UI_GongNeng.yulexitong_KaiGuan)
                {
                    TiShi(netHost, $"娱乐系统已关闭");
                    return;
                }
                List<Human> targets = ResolveCommandTargets(msg, netHost, human, isDev);
                if (targets.Count == 0)
                {
                    return;
                }
                Human firstTarget = targets[0];
                bool enabled = !(firstTarget.GetExt().qianshui);
                foreach (Human target in targets)
                {
                    target.GetExt().qianshui = enabled;
                }
                Chat.TiShi($"玩家 {netHost.name} {(enabled ? "赋予" : "取消了")} {GetTargetDisplayName(msg, targets)} 潜水能力");
                return;
            }

            else if (nick == YxModMsgStr("tuique") && msg.Length != 0)
            {
                if (!isDev && !UI_GongNeng.kejiquanxian_KaiGuan)
                {
                    TiShi(netHost, $"客机权限系统已关闭");
                    return;
                }
                if (!isDev && !UI_GongNeng.yulexitong_KaiGuan)
                {
                    TiShi(netHost, $"娱乐系统已关闭");
                    return;
                }
                List<Human> targets = ResolveCommandTargets(msg, netHost, human, isDev);
                if (targets.Count == 0)
                {
                    return;
                }
                Human firstTarget = targets[0];
                bool enabled = !(firstTarget.GetExt().tuique);
                foreach (Human target in targets)
                {
                    target.GetExt().tuique = enabled;
                    YxMod.TuiQue(target);
                }
                Chat.TiShi($"玩家 {netHost.name} {(enabled ? "打瘸了" : "治好了")} {GetTargetDisplayName(msg, targets)} 一条腿");
                return;
            }

            else if (nick == YxModMsgStr("tuiguai") && msg.Length != 0)
            {
                if (!isDev && !UI_GongNeng.kejiquanxian_KaiGuan)
                {
                    TiShi(netHost, $"客机权限系统已关闭");
                    return;
                }
                if (!isDev && !UI_GongNeng.yulexitong_KaiGuan)
                {
                    TiShi(netHost, $"娱乐系统已关闭");
                    return;
                }
                List<Human> targets = ResolveCommandTargets(msg, netHost, human, isDev);
                if (targets.Count == 0)
                {
                    return;
                }
                Human firstTarget = targets[0];
                bool enabled = !(firstTarget.GetExt().tuiguai);
                foreach (Human target in targets)
                {
                    target.GetExt().tuiguai = enabled;
                    YxMod.TuiGuai(target);
                }
                Chat.TiShi($"玩家 {netHost.name} {(enabled ? "送给" : "收回了")} {GetTargetDisplayName(msg, targets)} 一支拐杖");
                return;
            }

            else if (nick == YxModMsgStr("chaichu") && msg.Length != 0)
            {
                if (!isDev && !UI_GongNeng.kejiquanxian_KaiGuan)
                {
                    TiShi(netHost, $"客机权限系统已关闭");
                    return;
                }
                if (!isDev && !UI_GongNeng.yulexitong_KaiGuan)
                {
                    TiShi(netHost, $"娱乐系统已关闭");
                    return;
                }
                List<Human> targets = ResolveCommandTargets(msg, netHost, human, isDev);
                if (targets.Count == 0)
                {
                    return;
                }
                Human firstTarget = targets[0];
                bool enabled = !(firstTarget.GetExt().chaichu);
                foreach (Human target in targets)
                {
                    target.GetExt().chaichu = enabled;
                }
                Chat.TiShi($"玩家 {netHost.name} {(enabled ? "赋予" : "取消了")} {GetTargetDisplayName(msg, targets)} 拆除能力");
                if (!isDev && enabled)
                {
                    SendTipToUniqueHosts(targets, "开启拆除,左手抓住目标，即可拆卸。");
                }
                return;
            }

            else if (nick == YxModMsgStr("bufasudu") && msg.Length != 0)
            {
                float result;
                if (float.TryParse(msg, out result))
                {
                    human.GetExt().bufasudu = result;
                }
                return;
            }
            else if (nick == YxModMsgStr("serverattr") && msg.Length != 0)
            {
                if (!isDev && !UI_GongNeng.kejiquanxian_KaiGuan)
                {
                    TiShi(netHost, $"客机权限系统已关闭");
                    return;
                }

                string[] parts = msg.Split('|');
                if (parts.Length < 3)
                {
                    TiShi(netHost, "服务端属性请求格式无效");
                    return;
                }

                string key = parts[0];
                string action = parts[1];
                string token = parts[2];
                string rawValue = parts.Length >= 4 ? parts[3] : string.Empty;

                List<Human> targets = ResolveCommandTargets(token, netHost, human, isDev);
                if (targets.Count == 0)
                {
                    return;
                }

                string label = UI_WanJia.GetServerAttributeLabel(key);
                if (string.Equals(action, "set", StringComparison.OrdinalIgnoreCase))
                {
                    string displayValue = null;
                    foreach (Human target in targets)
                    {
                        if (!UI_WanJia.TryApplyServerAttributeValue(target, key, rawValue, out displayValue, out string error))
                        {
                            TiShi(netHost, error);
                            return;
                        }
                    }

                    Chat.TiShi($"玩家 {netHost.name} 将 {GetTargetDisplayName(token, targets)} 的{label}变更为 {displayValue}");
                    return;
                }

                if (string.Equals(action, "reset", StringComparison.OrdinalIgnoreCase))
                {
                    string displayValue = null;
                    foreach (Human target in targets)
                    {
                        displayValue = UI_WanJia.ResetServerAttributeValue(target, key);
                    }

                    Chat.TiShi($"玩家 {netHost.name} 将 {GetTargetDisplayName(token, targets)} 的{label}重置为 {displayValue}");
                    return;
                }

                TiShi(netHost, "服务端属性请求格式无效");
                return;
            }
            else if (nick == YxModMsgStr("kongqipao") && msg.Length != 0)
            {
                if (!isDev && !UI_GongNeng.kejiquanxian_KaiGuan)
                {
                    TiShi(netHost, $"客机权限系统已关闭");
                    return;
                }
                if (!isDev && !UI_GongNeng.yulexitong_KaiGuan)
                {
                    TiShi(netHost, $"娱乐系统已关闭");
                    return;
                }
                List<Human> targets = ResolveCommandTargets(msg, netHost, human, isDev);
                if (targets.Count == 0)
                {
                    return;
                }
                Human firstTarget = targets[0];
                bool enabled = !(firstTarget.GetExt().kongqipao);
                foreach (Human target in targets)
                {
                    target.GetExt().kongqipao = enabled;
                }
                Chat.TiShi($"玩家 {netHost.name} {(enabled ? "赋予" : "取消了")} {GetTargetDisplayName(msg, targets)} 空气炮能力");
                if (!isDev && enabled)
                {
                    SendTipToUniqueHosts(targets, "长按 鼠标左键 向前方打出空气炮，被击中的物体会被击飞。");
                }
                return;
            }

            else if (nick == YxModMsgStr("itempendant"))
            {
                if (!isDev && !UI_GongNeng.kejiquanxian_KaiGuan) { TiShi(netHost, "客机权限系统已关闭"); return; }
                string[] parts = msg.Split('|');
                if (parts.Length < 2 || parts.Length > 3 || !uint.TryParse(parts[0], out uint pendantOwnerId)) return;
                NetPlayer pendantPlayer = NetGame.instance.players.Find(p => p.netId == pendantOwnerId && p.host == client);
                if (pendantPlayer == null || pendantPlayer.human == null) return;
                Human pendantOwner = pendantPlayer.human;
                if (parts[1] == "list" && parts.Length == 2) WuTiGuaJian.NotifyChanged(pendantOwner);
                else if (parts[1] == "tap" && parts.Length == 2)
                {
                    if (!isDev && !UI_GongNeng.wutiguajian_KaiGuan) { TiShi(netHost, "物体挂件系统已关闭"); return; }
                    WuTiGuaJian.SetWuTiGuaJian(pendantOwner);
                }
                else if (parts[1] == "drop" && parts.Length == 3 && int.TryParse(parts[2], out int pendantId)) WuTiGuaJian.Drop(pendantOwner, pendantId);
                else if (parts[1] == "all" && parts.Length == 2) WuTiGuaJian.QuXiaoWuTiGuaJian(pendantOwner);
                return;
            }
            else if (nick == YxModMsgStr("wutiguajian") && msg.Length == 0)
            {
                if (!isDev && !UI_GongNeng.kejiquanxian_KaiGuan)
                {
                    TiShi(netHost, $"客机权限系统已关闭");
                    return;
                }
                if (!isDev && !UI_GongNeng.wutiguajian_KaiGuan)
                {
                    TiShi(netHost, $"物体挂件系统已关闭");
                    return;
                }
                WuTiGuaJian.SetWuTiGuaJian(human);
                return;
            }
            else if (nick == YxModMsgStr("quxiaowutiguajian") && msg.Length != 0)
            {
                if (!isDev && !UI_GongNeng.kejiquanxian_KaiGuan)
                {
                    TiShi(netHost, $"客机权限系统已关闭");
                    return;
                }
                List<Human> targets = ResolveCommandTargets(msg, netHost, human, isDev);
                if (targets.Count == 0)
                {
                    return;
                }
                foreach (Human target in targets)
                {
                    WuTiGuaJian.QuXiaoWuTiGuaJian(target);
                }
                return;
            }

            else if (nick == YxModMsgStr("huisudingdian") && msg.Length != 0)
            {
                int result;
                if (int.TryParse(msg, out result))
                {
                    human.GetExt().dingdian.huisu = result == 1;
                }
                return;
            }
            else if (nick == YxModMsgStr("guanxingdingdian") && msg.Length != 0)
            {
                int result;
                if (int.TryParse(msg, out result))
                {
                    human.GetExt().dingdian.guanxing = result == 1;
                }
                return;
            }
            else if (nick == YxModMsgStr("baosudingdian") && msg.Length != 0)
            {
                int result;
                if (int.TryParse(msg, out result))
                {
                    human.GetExt().dingdian.baoLiuDangQianSuDu = result == 1;
                }
                return;
            }
            else if (nick == YxModMsgStr("qdingdian") && msg.Length != 0)
            {
                int result;
                if (int.TryParse(msg, out result))
                {
                    human.GetExt().dingdian.q = result == 1;
                }
                return;
            }
            else if (nick == YxModMsgStr("sedingdian") && msg.Length != 0)
            {
                int result;
                if (int.TryParse(msg, out result))
                {
                    human.GetExt().dingdian.se = result == 1;
                }
                return;
            }
            else if (nick == YxModMsgStr("dingdiangaodu") && msg.Length != 0)
            {
                float result;
                if (float.TryParse(msg, out result))
                {
                    human.GetExt().dingdian.gaodu = result;
                }
                return;
            }

            else if (nick == YxModMsgStr("dingdiangeshu") && msg.Length != 0)
            {
                int result;
                if (int.TryParse(msg, out result))
                {
                    human.GetExt().dingdian.geshu = result;
                }
                return;
            }

            else if (nick == YxModMsgStr("dingdiantishi"))//&& msg.Length != 0    //有时候会有空值
            {
                human.GetExt().dingdian.tishiStr = msg;
                return;
            }

            else if (nick == YxModMsgStr("q") && msg.Length == 0)
            {

                if (!isDev && !UI_GongNeng.dingdian_KaiGuan)
                {
                    Chat.TiShi(netHost, $"定点系统已关闭");
                    return;
                }
                if (!human.GetExt().dingdian.kaiguan)
                {
                    Chat.TiShi(netHost, $"你的个人定点已关闭");
                    return;
                }

                //if (human.dingdian.GetExt().DingDianFangShi == 0 || human.dingdian.GetExt().DingDianFangShi == 2)//q定点
                if (human.GetExt().dingdian.q)
                {
                    human.GetExt().dingdian.CunDian(human, true);
                }

                return;
            }

            else if (nick == YxModMsgStr("jinzhibeikong") && msg.Length != 0)
            {
                int result;
                if (int.TryParse(msg, out result))
                {
                    human.GetExt().jinzhibeikong = result == 1;
                }
                return;
            }
            else if (nick == YxModMsgStr("up") && msg.Length == 0)
            {
                YxMod.Up(human);
                return;
            }
            else if (nick == YxModMsgStr("ifg") && msg.Length == 0)
            {
                YxMod.Ifg(human);
                return;
            }
            else if (nick == YxModMsgStr("wjlb") && msg.Length == 0)
            {
                IPUtils.LogTrace($"主机收到 /glist 请求: fromHostId={client.hostId}, name={PreviewForGListLog(client.name)}, isDev={isDev}");
                if (NetGame.instance != null)
                {
                    NetGame.instance.StartCoroutine(SendRemotePlayerListCoroutine(netHost, isDev));
                }
                return;
            }
            else if (nick == YxModMsgStr("scale") && msg.Length != 0)
            {
                string[] split = msg.Split(';');
                if (split.Length != 2) return;

                if (!int.TryParse(split[0], out int targetId)) return;

                string[] parts = split[1].Split('|');
                if (parts.Length != 7) return;

                if (!float.TryParse(parts[0], out float head)) return;
                if (!float.TryParse(parts[1], out float torso)) return;
                if (!float.TryParse(parts[2], out float leftArm)) return;
                if (!float.TryParse(parts[3], out float rightArm)) return;
                if (!float.TryParse(parts[4], out float leftLeg)) return;
                if (!float.TryParse(parts[5], out float rightLeg)) return;
                if (!float.TryParse(parts[6], out float ball)) return;

                NetHost targetHost = NetGame.instance.FindReadyHost((uint)targetId);
                Human target = targetHost?.players.LastOrDefault()?.human;
                if (target == null) return;
                if (!isDev && targetHost.hostId != client.hostId) return;

                var ext = target.GetExt();
                ext.scaleHead = head;
                ext.scaleTorso = torso;
                ext.scaleLeftArm = leftArm;
                ext.scaleRightArm = rightArm;
                ext.scaleLeftLeg = leftLeg;
                ext.scaleRightLeg = rightLeg;
                ext.scaleBall = ball;

                UI_WanJia.SetHumanScaleByPart(target, head, torso, leftArm, rightArm, leftLeg, rightLeg, ball);

                // 转发给其他装 Mod 的客机
                foreach (var host in NetGame.instance.readyclients)
                {
                    if (host.players.Count > 0)
                    {
                        Human h = host.players[0].human;
                        if (h != null && h.GetExt().isClient)
                        {
                            Chat.SendYxModMsgServer(host, YxModMsgStr("scale"),
                                $"{targetId};{head}|{torso}|{leftArm}|{rightArm}|{leftLeg}|{rightLeg}|{ball}");
                        }
                    }
                }
                return;
            }



            return;
        }

        private static System.Collections.IEnumerator SendRemotePlayerListCoroutine(NetHost netHost, bool includeIp)
        {
            IPUtils.LogTrace($"主机开始生成远程 /glist 响应: targetHostId={(netHost != null ? netHost.hostId.ToString() : "<null>")}, targetName={(netHost != null ? PreviewForGListLog(netHost.name) : "<null>")}, includeIp={includeIp}");
            string result = null;
            yield return IPUtils.GetPlayerListStringAsync(text => result = text, includeIp);
            IPUtils.LogTrace($"主机准备发送 /glist 响应: targetHostId={(netHost != null ? netHost.hostId.ToString() : "<null>")}, result={PreviewForGListLog(result)}");
            SendYxModMsgServer(netHost, YxModMsgStr("wjlb"), string.IsNullOrWhiteSpace(result) ? "玩家列表查询失败" : result);
        }

        private static System.Collections.IEnumerator SendLocalLocationResponseCoroutine()
        {
            IPUtils.LogTrace("客机开始查询本机归属地并准备回传给主机");
            string result = null;
            yield return IPUtils.GetLocalLocationAsync(text => result = text);
            IPUtils.LogTrace($"客机归属地查询完成，准备回传: result={PreviewForGListLog(result)}");
            SendYxModMsgClient(YxModMsgStr("glistlocrsp"), string.IsNullOrWhiteSpace(result) ? "未知" : result);
        }

        public static string YxModMsgStr(string strKey)
        {
            return $"[YxMod][{strKey}]";
        }

        private const string YxModProtocolPrefix = "[YxMod][";

        private static bool IsYxModProtocolNick(string nick)
        {
            return !string.IsNullOrEmpty(nick) && (nick.StartsWith(YxModProtocolPrefix, StringComparison.Ordinal) || nick.StartsWith("[EnHengMod]", StringComparison.Ordinal));
        }

        private static bool IsHumanModProtocolNick(string nick)
        {
            return nick != null && nick.StartsWith("<size=1>hm_", StringComparison.Ordinal);
        }

        private static bool IsGListDebugNick(string nick)
        {
            return nick == YxModMsgStr("wjlb")
                || nick == YxModMsgStr("glistlocreq")
                || nick == YxModMsgStr("glistlocrsp");
        }

        private static string PreviewForGListLog(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return "<empty>";
            }

            string trimmed = value.Replace("\r", "\\r").Replace("\n", "\\n");
            if (trimmed.Length > 120)
            {
                return trimmed.Substring(0, 120) + "...";
            }

            return trimmed;
        }
        private static string GetDebugRealName(uint clientId, string nick)
        {
            NetHost host = null;

            if (NetGame.instance != null)
            {
                host = NetGame.instance.FindReadyHost(clientId);
                if (host == null)
                {
                    host = NetGame.instance.FindAnyHost(clientId);
                }
            }

            string realName = host != null ? host.name : null;

            return realName;
        }

        private static void HandleNormalClientChat(uint clientId, string nick, string msg)
        {
            if (IsSilentActionChat(nick, msg, string.Empty))
            {
                return;
            }
            string displayNick = nick;
            string displayMsg = msg;
            StripPlayerChatRichTextForDisplay(ref displayNick, ref displayMsg, ChatRecordEntryKind.PlayerChat);

            ChatRecordContext.MarkNextChatLine(ChatRecordEntryKind.PlayerChat);
            NetChat.OnReceive(clientId, displayNick, displayMsg);
            ChatTranslationService.QueueIncomingTranslation(displayNick, displayMsg);
        }

        private static void HandleNormalServerChat(uint clientId, string nick, string msg, NetHost client, NetHost netHost, Human human, bool isDev, NetStream stream)
        {
            // 消息包中的编号由客机填写，不能用来认定发送者；本地显示和转发都绑定实际连接。
            clientId = client.hostId;
            string commandText = GetServerChatCommandText(nick, msg, netHost.name);
            if (RichChatService.TryServerCommand(netHost, commandText)) return;
            bool isZhaFang = false;
            if (!isDev && UI_SheZhi.pingbizhafang)
            {
                string filterText = !string.IsNullOrEmpty(msg) ? QuDiaoDaiMa(msg, string.Empty) : commandText;
                if (!string.IsNullOrEmpty(filterText))
                {
                    isZhaFang = PanDuanZhaFang(filterText, human);
                }
            }
            if (isZhaFang)
            {
                Chat.TiShi(NetGame.instance.local, $"玩家 {netHost.name} 炸房,已强制他掉线");
                NetGame.instance.OnDisconnect(netHost.connection, false);
                return;
            }

            if (!IsSilentActionCommand(commandText))
            {
                NetStream streamNew = NetGame.BeginMessage(NetMsgId.Chat);
                streamNew.WriteNetId(clientId);
                Human currentHuman = Human.all.Find(human => human.player.host == netHost);
                string sendNick = nick;
                string sendMsg = msg;
                if (currentHuman != null)
                {
                    string stage = ChatLevel.GetCurrentStage(currentHuman);
                    if (!string.IsNullOrEmpty(stage))
                    {
                        sendNick = $"{stage}{sendNick}";
                    }
                }

                sendNick = StripChatNameMarkers(sendNick);

                string displayNick = sendNick;
                string displayMsg = sendMsg;
                StripPlayerChatRichTextForDisplay(ref displayNick, ref displayMsg, ChatRecordEntryKind.PlayerChat);

                ChatRecordContext.MarkNextChatLine(ChatRecordEntryKind.PlayerChat);
                NetChat.OnReceive(clientId, displayNick, displayMsg);
                ChatTranslationService.QueueIncomingTranslation(displayNick, displayMsg);

                streamNew.Write(sendNick);
                streamNew.Write(sendMsg);

                for (int i = 0; i < NetGame.instance.readyclients.Count; i++)
                {
                    if (NetGame.instance.readyclients[i] != client)
                    {
                        NetGame.instance.SendReliable(NetGame.instance.readyclients[i], streamNew);
                    }
                }
            }

            MsgSetGongNeng(commandText, netHost, human);
        }

        private static void SendStr(string str, NetHost netHost = null)
        {
            if (netHost != null)
            {
                TiShi(netHost, str, TiShiMsgId.Null);
            }
            else
            {
                TiShi(str, TiShiMsgId.Null);
            }
        }
        public static void YxModHelloServer(NetHost netHost)
        {
            SendYxModMsgServer(netHost, "[YxMod]");
            SendYxModMsgServer(netHost, SkinSync.CapabilityNick, "1");
        }
        public static void YxModHelloClient() ///客户机向主机打招呼
        {
            SendYxModMsgClient("[YxMod]");
        }
        public static void SendTiShiStr(NetHost netHost)
        {
            //if (!YxMod.YanZheng_OK)
            //{ return; }
            SendStr("房间提示:", netHost);
            if (UI_GongNeng.dingdian_KaiGuan)
            {
                SendStr("发送q/Q/S+E 存点，E键取点，E+A键取上一个点，E+D键取下一个点。", netHost);
            }

            SendStr("发送 “Y+数字(0-28)” 更改 Y 键动作，如 “y1” 更改 Y 键为坐下。", netHost);
            SendStr($"发送 “帮助” 查看更多功能。当前版本：YxMod{YxMod.BanBenHao:0.0}。", netHost);
            SendStr("文件下载地址: yxmod.cc，交流群: 385272989", netHost);
            SendStr("=== 作者：一心、飞鱼鱼    贡献者：plcc 噔噔Dunn 嗯哼 聪慧的好人 ===", netHost);
            SendStr("游戏愉快！", netHost);
        }
        private static bool PanDuanZhaFang(string text, Human human)
        {
            string lowerText = text.Trim().ToLower();

            //白名单词提前放行，直接退出函数
            if (lowerText == "q" || lowerText == "up" || lowerText == "ifg")
            {
                return false;
            }

            string[] pingbicis = UI_SheZhi.pingbici.Split('|');
            foreach (string ci in pingbicis)
            {
                if (text.Contains(ci))
                {
                    Debug.Log($"玩家 {human.player.host.name} 发送屏蔽词:{ci}");
                    return true;
                }
            }

            if (text.Length > UI_SheZhi.pingbizishu && UI_SheZhi.pingbizishu != 0)
            {
                Debug.Log($"玩家 {human.player.host.name} 发言字数:{text.Length},限制字数:{UI_SheZhi.pingbizishu}");
                return true;
            }
            //Debug.Log($"{human.player.host.name} 发言内容:{text} 上一次发言内容:{human.GetExt().lastFaYanStr}");
            if (text != human.GetExt().lastFaYanStr)
            {
                human.GetExt().lastFaYanCount = 1;
                human.GetExt().lastFaYanStr = text;
            }
            else
            {
                human.GetExt().lastFaYanCount++;
                if (human.GetExt().lastFaYanCount > UI_SheZhi.pingbicishu && UI_SheZhi.pingbicishu != 0)
                {
                    Debug.Log($"玩家 {human.player.host.name} 重复发言次数:{human.GetExt().lastFaYanCount},限制次数:{UI_SheZhi.pingbicishu}");
                    return true;
                }
            }

            float jiange = Time.time - human.GetExt().lastFaYanTimer;

            if (human.GetExt().lastFaYanTimer != 0 &&
                jiange < UI_SheZhi.fayanjiange &&
                UI_SheZhi.fayanjiange != 0)
            {
                Debug.Log($"玩家 {human.player.host.name} 发言间隔时间太短:{jiange}");
                return true;
            }

            human.GetExt().lastFaYanTimer = Time.time;
            return false;
        }

        internal static bool AllowRichPlayerChat(NetHost host, string text)
        {
            if (host == NetGame.instance.local) return true;
            NetPlayer player = host.players.FirstOrDefault(p => p != null && p.human != null);
            if (player == null) return false;
            if (!IsDeveloper(player.skinUserId) && UI_SheZhi.pingbizhafang && PanDuanZhaFang(text, player.human))
            {
                TiShi(NetGame.instance.local, "玩家 " + host.name + " 发言触发房间过滤，已断开连接。");
                NetGame.instance.OnDisconnect(host.connection, false);
                return false;
            }
            return true;
        }


        // 预编译并复用正则，减少每次调用时的正则分配与编译开销
        private static readonly Regex _regexItalic = new Regex(@"</?i>", RegexOptions.Compiled | RegexOptions.CultureInvariant);
        private static readonly Regex _regexBold = new Regex(@"</?b>", RegexOptions.Compiled | RegexOptions.CultureInvariant);
        private static readonly Regex _regexSize = new Regex(@"<size\s*=\s*[^>]+>|</size>", RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
        private static readonly Regex _regexColorTag = new Regex(@"<color\s*=\s*[^>]+>|</color>", RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
        private const string ChatNameMarkerStart = "<b></b><i></i>";
        private const string ChatNameMarkerEnd = "<i></i><b></b>";

        private static string MarkChatNameBoundary(string name)
        {
            return ChatNameMarkerStart + (name ?? string.Empty) + ChatNameMarkerEnd;
        }

        private static bool TryExtractMarkedChatText(string text, out string chatText)
        {
            chatText = string.Empty;
            if (string.IsNullOrEmpty(text))
            {
                return false;
            }

            int startIndex = text.IndexOf(ChatNameMarkerStart, StringComparison.Ordinal);
            if (startIndex < 0)
            {
                return false;
            }

            int contentStart = startIndex + ChatNameMarkerStart.Length;
            int endIndex = text.IndexOf(ChatNameMarkerEnd, contentStart, StringComparison.Ordinal);
            if (endIndex < 0)
            {
                return false;
            }

            chatText = text.Substring(endIndex + ChatNameMarkerEnd.Length);
            return true;
        }

        private static string StripChatNameMarkers(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return text;
            }

            if (text.IndexOf(ChatNameMarkerStart, StringComparison.Ordinal) < 0
                && text.IndexOf(ChatNameMarkerEnd, StringComparison.Ordinal) < 0)
            {
                return text;
            }

            return text.Replace(ChatNameMarkerStart, string.Empty).Replace(ChatNameMarkerEnd, string.Empty);
        }

        private static string GetServerChatCommandText(string nick, string msg, string name)
        {
            if (!string.IsNullOrEmpty(msg))
            {
                return QuDiaoDaiMa(msg, name);
            }

            if (TryExtractMarkedChatText(nick, out string markedChatText))
            {
                return QuDiaoDaiMa(markedChatText, string.Empty);
            }

            return QuDiaoDaiMa(nick, name);
        }

        private static bool IsSilentActionChat(string nick, string msg, string name)
        {
            return IsSilentActionCommand(GetServerChatCommandText(nick, msg, name));
        }

        private static bool IsSilentActionCommand(string text)
        {
            string command = (text ?? string.Empty).Trim();
            return command == "q"
                || command == "Q"
                || command == "up"
                || command == "ifg"
                || command == "拳击"
                || command == "enquanji"
                || command.StartsWith("enquanji ", StringComparison.Ordinal)
                || command == "踢腿"
                || command == "entitui"
                || command.StartsWith("entitui ", StringComparison.Ordinal)
                || command == "拳击大赛"
                || command.StartsWith("拳击大赛 ", StringComparison.Ordinal)
                || command == "踢腿大赛"
                || command.StartsWith("踢腿大赛 ", StringComparison.Ordinal);
        }

        private static void StripPlayerChatRichTextForDisplay(ref string nick, ref string msg, ChatRecordEntryKind recordKind)
        {
            if (recordKind != ChatRecordEntryKind.PlayerChat || !UI_SheZhi.pingbiyansedaima)
            {
                return;
            }

            nick = QuDiaoDaiMa(nick, string.Empty);
            msg = QuDiaoDaiMa(msg, string.Empty);
        }

        internal static string QuDiaoDaiMa(string daimaStr, string name)
        {
            if (string.IsNullOrEmpty(daimaStr))
            {
                return string.Empty;
            }

            // 先做简单替换（无正则开销）
            string text = daimaStr;

            // 把 "<#" 快速替换为 "<color=#"（原代码使用 Regex.Replace，这里改用简单替换以提高性能）
            if (text.IndexOf("<#", StringComparison.Ordinal) >= 0)
            {
                text = text.Replace("<#", "<color=#");
            }

            // 使用预编译的 Regex 来移除富文本标签，避免每次调用分配和编译正则
            text = _regexItalic.Replace(text, string.Empty);
            text = _regexBold.Replace(text, string.Empty);
            text = _regexSize.Replace(text, string.Empty);

            // 移除 color 开/闭标签
            text = _regexColorTag.Replace(text, string.Empty);

            // 移除名字（如果提供）并 trim
            if (!string.IsNullOrEmpty(name))
            {
                // 直接使用 Replace (不使用插值) 减少临时分配
                int idx = text.IndexOf(name, StringComparison.Ordinal);
                if (idx >= 0)
                {
                    text = text.Remove(idx, name.Length).Trim();
                }
                else
                {
                    // 仍然 Trim 保持语义一致
                    text = text.Trim();
                }
            }
            else
            {
                text = text.Trim();
            }

            return text;
        }

        public static void Help()
        {
            TiShi("所有命令：", TiShiMsgId.Null);
            TiShi("定点设置/定点/回溯/惯性/q定点/se定点/all定点/定点高度1/定点个数/定点提示 已存点", TiShiMsgId.Null);
            TiShi("up/ifg/顺序请求/随机请求/无假死/无碰撞/自动伸手/飞天/闪现/超人/挂件/传送/牵手/亲亲/三级跳/空气炮/拆除/潜水/超级跳", TiShiMsgId.Null);
            TiShi("ntp 来源序号 目标序号：挂头；tp 来源序号 目标序号：传送（序号见玩家列表）", TiShiMsgId.Null);
            TiShi("交互聊天：/chathelp；tpa 序号 / tpahere 序号 发送传送邀请，tpaccept / tpdeny 接受或拒绝；/json {...} 发送富文本。", TiShiMsgId.Null);
            TiShi("冻结/转圈圈/陀螺/蹦迪/电臀/气球/气球戏法/倒立/磕头怪/头转180/吊死鬼/螃蟹/腿瘸/腿拐", TiShiMsgId.Null);
        }
        private static void MsgSetGongNeng(string msg, NetHost netHost, Human human)
        {
            //if (!YxMod.YanZheng_OK)
            //{ return; }

            if (TryHandleMapPointCommand(msg, netHost, human)) return;

            if (TryHandlePlayerInteractionCommand(msg, netHost, human))
            {
                return;
            }

            if (BoxingGame.TryHandleCommand(msg, netHost, human))
            {
                return;
            }

            if (msg == "顺序请求" || msg == "随机请求")
            {
                bool isDev = false;
                if (human != null && human.player != null)
                {
                    isDev = IsDeveloper(human.player.skinUserId);
                }
                bool isHost = NetGame.instance != null && netHost == NetGame.instance.local;
                if (!isHost)
                {
                    if (!isDev && !UI_GongNeng.kejiquanxian_KaiGuan)
                    {
                        TiShi(netHost, $"客机权限系统已关闭");
                        return;
                    }
                    if (!isDev && (human == null || !human.GetExt().kejiquanxian))
                    {
                        TiShi(netHost, $"你没有客机权限，不能使用{msg}");
                        return;
                    }
                    if (!isDev && !UI_HuanTu.AllowClientMapChange)
                    {
                        TiShi(netHost, $"房主已关闭客机换图");
                        return;
                    }
                }

                bool requestStarted = msg == "顺序请求"
                    ? UI_HuanTu.TryRequestOrStartSequentialMap(isHost ? null : netHost)
                    : UI_HuanTu.TryRequestOrStartRandomSubscribedMap(isHost ? null : netHost);
                if (!requestStarted && isHost)
                {
                    string failureMessage = msg == "顺序请求"
                        ? "换图列表里没有可用地图，请检查右侧列表并刷新订阅"
                        : $"没有找到已订阅的可用地图";
                    TiShi(netHost, failureMessage);
                }
            }
            else if (msg.StartsWith("定点提示 "))
            {
                if (!UI_GongNeng.dingdian_KaiGuan)
                {
                    TiShi(netHost, "定点系统已关闭");
                    return;
                }
                human.GetExt().dingdian.tishiStr = msg.Substring(5);
                TiShi($"玩家 {netHost.name} 的个人定点提示修改为“{human.GetExt().dingdian.tishiStr}”");
            }
            else if (msg.StartsWith("挂件") && msg.Length > 2)
            {
                if (!UI_GongNeng.liaotiankuangquanxian_KaiGuan)
                {
                    TiShi(netHost, $"聊天框权限系统已关闭");
                    return;
                }
                if (!human.GetExt().liaotiankuangquanxian)
                {
                    TiShi(netHost, $"你没有聊天框权限");
                    return;
                }
                if (!UI_GongNeng.guajianxitong_KaiGuan)
                {
                    TiShi(netHost, "挂件系统已关闭");
                    return;
                }

                string strnum = msg.Substring(2);
                if (string.IsNullOrEmpty(strnum))
                {
                    return;
                }
                if (!int.TryParse(strnum, out int num))
                {
                    return;
                }

                if (num == 0)
                {
                    YxMod.QuXiaoGuaJian(human);//放弃成为挂件
                    return;
                }

                Human human2 = YxMod.ChaHumanId(strnum, human);
                YxMod.SetGuaJian(human2, human);//成为挂件
            }
            else if (msg.StartsWith("传送") && msg.Length > 2)
            {
                if (!UI_GongNeng.liaotiankuangquanxian_KaiGuan)
                {
                    TiShi(netHost, $"聊天框权限系统已关闭");
                    return;
                }
                if (!human.GetExt().liaotiankuangquanxian)
                {
                    TiShi(netHost, $"你没有聊天框权限");
                    return;
                }

                if (!UI_GongNeng.chuansongxitong_KaiGuan)
                {
                    TiShi(netHost, $"传送系统已关闭");
                    return;
                }

                string strnum = msg.Substring(2);
                if (string.IsNullOrEmpty(strnum))
                {
                    return;
                }
                if (!int.TryParse(strnum, out int num))
                {
                    return;
                }

                if (num == 0)
                {
                    YxMod.ChuanSong(human, human);//传送自己到自己
                    return;
                }

                Human human2 = YxMod.ChaHumanId(strnum, human);
                YxMod.ChuanSong(human, human2);
            }
            else if (msg.StartsWith("牵手") && msg.Length > 2)
            {
                if (!UI_GongNeng.liaotiankuangquanxian_KaiGuan)
                {
                    TiShi(netHost, $"聊天框权限系统已关闭");
                    return;
                }
                if (!human.GetExt().liaotiankuangquanxian)
                {
                    TiShi(netHost, $"你没有聊天框权限");
                    return;
                }

                if (!UI_GongNeng.qianshouxitong_KaiGuan)
                {
                    TiShi(netHost, $"牵手系统已关闭");
                    return;
                }

                string strnum = msg.Substring(2);
                if (string.IsNullOrEmpty(strnum))
                {
                    return;
                }
                if (!int.TryParse(strnum, out int num))
                {
                    return;
                }

                if (num == 0)
                {
                    //human.qianshou = false;
                    human.GetExt().qianshou_zuo = human.GetExt().qianshou_you = false;
                    human.GetExt().qianshou_zuo_human = human.GetExt().qianshou_you_human = null;
                    human.GetExt().qianshou_zuo_humanHand = human.GetExt().qianshou_you_humanHand = null;
                    return;
                }

                Human human2 = YxMod.ChaHumanId(strnum, human);

                //human.qianshou = true;
                YxMod.SetQianShou(human, human2);
            }
            else if (msg.StartsWith("亲亲") && msg.Length > 2)
            {
                if (!UI_GongNeng.liaotiankuangquanxian_KaiGuan)
                {
                    TiShi(netHost, $"聊天框权限系统已关闭");
                    return;
                }
                if (!human.GetExt().liaotiankuangquanxian)
                {
                    TiShi(netHost, $"你没有聊天框权限");
                    return;
                }

                if (!UI_GongNeng.qinqinxitong_KaiGuan)
                {
                    TiShi(netHost, $"亲亲系统已关闭");
                    return;
                }

                string strnum = msg.Substring(2);
                if (string.IsNullOrEmpty(strnum))
                {
                    return;
                }
                if (!int.TryParse(strnum, out int num))
                {
                    return;
                }

                if (num == 0)
                {
                    YxMod.QuXiaoQinQin(human);
                    return;
                }

                Human human2 = YxMod.ChaHumanId(strnum, human);

                //human.qianshou = true;
                YxMod.SetQinQin(human, human2);
            }
            else if (msg.StartsWith("背") && msg.Length > 1)
            {
                if (!UI_GongNeng.liaotiankuangquanxian_KaiGuan)
                {
                    TiShi(netHost, $"聊天框权限系统已关闭");
                    return;
                }
                if (!human.GetExt().liaotiankuangquanxian)
                {
                    TiShi(netHost, $"你没有聊天框权限");
                    return;
                }

                if (!UI_GongNeng.guajianxitong_KaiGuan)
                {
                    TiShi(netHost, $"挂件系统已关闭");
                    return;
                }

                string strnum = msg.Substring(1);
                if (string.IsNullOrEmpty(strnum))
                {
                    return;
                }
                if (!int.TryParse(strnum, out int num))
                {
                    return;
                }

                if (num == 0)
                {
                    //human.qianshou = false;
                    c_BeiRen.QuXiaoBeiRen(human);
                    return;
                }

                Human human2 = YxMod.ChaHumanId(strnum, human);

                //human.qianshou = true;
                c_BeiRen.BeiRen(human, human2);
            }
            else if (msg.StartsWith("定点高度") && msg.Length > 4)
            {
                if (!UI_GongNeng.dingdian_KaiGuan)
                {
                    TiShi(netHost, $"定点系统已关闭");
                    return;
                }

                string strnum = msg.Substring(4);
                if (string.IsNullOrEmpty(strnum))
                {
                    return;
                }
                if (!int.TryParse(strnum, out int num))
                {
                    return;
                }

                human.GetExt().dingdian.gaodu = num;
                TiShi($"玩家 {netHost.name} 的个人普通定点高度修改为 {human.GetExt().dingdian.gaodu}");
            }
            else if (msg.StartsWith("定点个数") && msg.Length > 4)
            {
                if (!UI_GongNeng.dingdian_KaiGuan)
                {
                    TiShi(netHost, $"定点系统已关闭");
                    return;
                }

                string strnum = msg.Substring(4);
                if (string.IsNullOrEmpty(strnum))
                {
                    return;
                }
                if (!int.TryParse(strnum, out int num))
                {
                    return;
                }

                human.GetExt().dingdian.geshu = num;
                TiShi($"玩家 {netHost.name} 的个人定点个数修改为 {human.GetExt().dingdian.geshu}");
            }
            else if (TryHandleGoosHuisuCommand(msg, netHost, human))
            {
                return;
            }
            else if ((msg.StartsWith("Y") || msg.StartsWith("y")) && msg.Length > 1)
            {
                string strnum = msg.Substring(1);
                if (string.IsNullOrEmpty(strnum))
                {
                    return;
                }
                if (!int.TryParse(strnum, out int num))
                {
                    return;
                }
                if (!UI_GongNeng.Y_KaiGuan)
                {
                    string str = $"Y键自定义系统已关闭";
                    Chat.TiShi(netHost, str);
                    return;
                }

                if (!human.GetExt().ZiDingYiY)
                {
                    human.GetExt().numY = 0;
                    Chat.TiShi(netHost, $"你没有自定义Y权限");
                    return;
                }

                if (num == 0)
                {
                    human.GetExt().numY = num;
                    Chat.TiShi(human.player.host, "Y键动作已更改为 晕倒");
                }
                else if (num == 1)
                {
                    human.GetExt().numY = num;
                    Chat.TiShi(human.player.host, "Y键动作已更改为 坐下");
                }
                else if (num == 2)
                {
                    human.GetExt().numY = num;
                    Chat.TiShi(human.player.host, "Y键动作已更改为 跪下");
                }
                else if (num == 3)
                {
                    human.GetExt().numY = num;
                    Chat.TiShi(human.player.host, "Y键动作已更改为 一字马");
                }
                else if (num == 4)
                {
                    human.GetExt().numY = num;
                    Chat.TiShi(human.player.host, "Y键动作已更改为 大力金刚脚");
                    if (!UI_GongNeng.jifeixitong_KaiGuan)
                    {
                        Chat.TiShi(human.player.host, "Y键击飞系统已关闭");
                    }
                }
                else if (num == 5)
                {
                    human.GetExt().numY = num;
                    Chat.TiShi(human.player.host, "Y键动作已更改为 拳王");
                    if (!UI_GongNeng.jifeixitong_KaiGuan)
                    {
                        Chat.TiShi(human.player.host, "Y键击飞系统已关闭");
                    }
                }
                else if (num == 6)
                {
                    human.GetExt().numY = num;
                    Chat.TiShi(human.player.host, "Y键动作已更改为 扇翅膀");
                }
                else if (num == 7)
                {
                    human.GetExt().numY = num;
                    Chat.TiShi(human.player.host, "Y键动作已更改为 忍者跑");
                }
                else if (num == 8)
                {
                    human.GetExt().numY = num;
                    Chat.TiShi(human.player.host, "Y键动作已更改为 我不活啦");
                }
                else if (num == 9)
                {
                    human.GetExt().numY = num;
                    Chat.TiShi(human.player.host, "Y键动作已更改为 挠死你");
                }
                else if (num == 10)
                {
                    human.GetExt().numY = num;
                    Chat.TiShi(human.player.host, "Y键动作已更改为 托马斯");
                }
                else if (num == 11)
                {
                    human.GetExt().numY = num;
                    Chat.TiShi(human.player.host, "Y键动作已更改为 霹雳舞冻结");
                }
                else if (num == 12)
                {
                    human.GetExt().numY = num;
                    Chat.TiShi(human.player.host, "Y键动作已更改为 交叉跳跃");
                }
                else if (num == 13)
                {
                    human.GetExt().numY = num;
                    Chat.TiShi(human.player.host, "Y键动作已更改为 仰卧起坐");
                }
                else if (num == 14)
                {
                    human.GetExt().numY = num;
                    Chat.TiShi(human.player.host, "Y键动作已更改为 俯卧撑");
                }
                else if (num == 15)
                {
                    human.GetExt().numY = num;
                    Chat.TiShi(human.player.host, "Y键动作已更改为 嘻哈舞");
                }
                else if (num == 16)
                {
                    human.GetExt().numY = num;
                    Chat.TiShi(human.player.host, "Y键动作已更改为 嘻哈舞2");
                }
                else if (num == 17)
                {
                    human.GetExt().numY = num;
                    Chat.TiShi(human.player.host, "Y键动作已更改为 嘻哈舞3");
                }
                else if (num == 18)
                {
                    human.GetExt().numY = num;
                    Chat.TiShi(human.player.host, "Y键动作已更改为 头旋");
                }
                else if (num == 19)
                {
                    human.GetExt().numY = num;
                    Chat.TiShi(human.player.host, "Y键动作已更改为 姆玛踢");
                }
                else if (num == 20)
                {
                    human.GetExt().numY = num;
                    Chat.TiShi(human.player.host, "Y键动作已更改为 开合跳");
                }
                else if (num == 21)
                {
                    human.GetExt().numY = num;
                    Chat.TiShi(human.player.host, "Y键动作已更改为 摇摆舞");
                }
                else if (num == 22)
                {
                    human.GetExt().numY = num;
                    Chat.TiShi(human.player.host, "Y键动作已更改为 桑巴舞");
                }
                else if (num == 23)
                {
                    human.GetExt().numY = num;
                    Chat.TiShi(human.player.host, "Y键动作已更改为 桑巴舞2");
                }
                else if (num == 24)
                {
                    human.GetExt().numY = num;
                    Chat.TiShi(human.player.host, "Y键动作已更改为 电臀舞");
                }
                else if (num == 25)
                {
                    human.GetExt().numY = num;
                    Chat.TiShi(human.player.host, "Y键动作已更改为 拳击");
                }
                else if (num == 26)
                {
                    human.GetExt().numY = num;
                    Chat.TiShi(human.player.host, "Y键动作已更改为 骑马舞");
                }
                else if (num == 27)
                {
                    human.GetExt().numY = num;
                    Chat.TiShi(human.player.host, "Y键动作已更改为 黑鹰舞步");
                }
                else if (num == 28)
                {
                    human.GetExt().numY = num;
                    Chat.TiShi(human.player.host, "Y键动作已更改为 慢跑");
                }
                else if (num == 29)
                {
                    human.GetExt().numY = num;
                    Chat.TiShi(human.player.host, "Y键动作已更改为 潜行");
                }
            }
            else if (msg.StartsWith("图灵") && msg.Length > 2)
            {
                if (UI_GongNeng.aiBot_KaiGuan)
                {
                    string msg1 = msg.Substring(2);
                    YxMod.EnsureAiBot()?.SendRequest(msg1);
                }
            }
            else if (msg.StartsWith("青云客") && msg.Length > 3)
            {
                if (UI_GongNeng.aiBot_KaiGuan)
                {
                    string msg1 = msg.Substring(3);
                    YxMod.EnsureAiBot()?.SendRequest(msg1);
                }
            }

            else
            {
                switch (msg)
                {
                    case "q":
                    case "Q":

                        if (!UI_GongNeng.dingdian_KaiGuan)
                        {
                            TiShi(netHost, $"定点系统已关闭");
                            break;
                        }
                        if (!human.GetExt().dingdian.kaiguan)
                        {
                            TiShi(netHost, $"你的个人定点已关闭");
                            break;
                        }
                        if (human.GetExt().dingdian.kaiguan)
                        {
                            if (human.GetExt().dingdian.q)//q定点
                            {
                                human.GetExt().dingdian.CunDian(human, true);
                                return;
                            }
                        }
                        break;
                    case "帮助":
                        if (!UI_GongNeng.liaotiankuangquanxian_KaiGuan)
                        {
                            TiShi(netHost, $"聊天框权限系统已关闭");
                            break;
                        }
                        if (!human.GetExt().liaotiankuangquanxian)
                        {
                            TiShi(netHost, $"你没有聊天框权限");
                            break;
                        }
                        Help();
                        break;
                    case "up":
                        YxMod.Up(human);
                        break;
                    case "ifg":
                        YxMod.Ifg(human);
                        break;
                    case "挂件":
                        if (!UI_GongNeng.liaotiankuangquanxian_KaiGuan)
                        {
                            TiShi(netHost, $"聊天框权限系统已关闭");
                            break;
                        }
                        if (!human.GetExt().liaotiankuangquanxian)
                        {
                            TiShi(netHost, $"你没有聊天框权限");
                            break;
                        }
                        if (!UI_GongNeng.guajianxitong_KaiGuan)
                        {
                            TiShi(netHost, $"挂件系统已关闭");
                            break;
                        }
                        //YxMod.SetHumanKaiGuan(human, NengLi.挂件);
                        if (!human.GetExt().ntp)
                        {
                            YxMod.SetGuaJian(NetGame.instance.server.players[0].human, human);
                        }
                        else
                        {
                            YxMod.QuXiaoGuaJian(human);
                        }
                        break;
                    case "传送":
                        if (!UI_GongNeng.liaotiankuangquanxian_KaiGuan)
                        {
                            TiShi(netHost, $"聊天框权限系统已关闭");
                            break;
                        }
                        if (!human.GetExt().liaotiankuangquanxian)
                        {
                            TiShi(netHost, $"你没有聊天框权限");
                            break;
                        }
                        if (!UI_GongNeng.chuansongxitong_KaiGuan)
                        {
                            TiShi(netHost, $"传送系统已关闭");
                            break;
                        }
                        YxMod.ChuanSong(human, NetGame.instance.local.players[0].human);
                        break;
                    case "牵手":
                    case "松手":
                    case "取消牵手":
                        if (!UI_GongNeng.liaotiankuangquanxian_KaiGuan)
                        {
                            TiShi(netHost, $"聊天框权限系统已关闭");
                            break;
                        }
                        if (!human.GetExt().liaotiankuangquanxian)
                        {
                            TiShi(netHost, $"你没有聊天框权限");
                            break;
                        }
                        if (!UI_GongNeng.qianshouxitong_KaiGuan)
                        {
                            TiShi(netHost, $"牵手系统已关闭");
                            break;
                        }

                        YxMod.QuXiaoQianShou(human);

                        break;
                    case "亲亲":
                    case "取消亲亲":
                        if (!UI_GongNeng.liaotiankuangquanxian_KaiGuan)
                        {
                            TiShi(netHost, $"聊天框权限系统已关闭");
                            break;
                        }
                        if (!human.GetExt().liaotiankuangquanxian)
                        {
                            TiShi(netHost, $"你没有聊天框权限");
                            break;
                        }
                        if (!UI_GongNeng.qinqinxitong_KaiGuan)
                        {
                            TiShi(netHost, $"亲亲系统已关闭");
                            break;
                        }
                        YxMod.QuXiaoQinQin(human);

                        break;
                    case "背":
                        if (!UI_GongNeng.liaotiankuangquanxian_KaiGuan)
                        {
                            TiShi(netHost, $"聊天框权限系统已关闭");
                            break;
                        }
                        if (!human.GetExt().liaotiankuangquanxian)
                        {
                            TiShi(netHost, $"你没有聊天框权限");
                            break;
                        }
                        if (!UI_GongNeng.guajianxitong_KaiGuan)
                        {
                            TiShi(netHost, $"挂件系统已关闭");
                            break;
                        }
                        c_BeiRen.BeiRen(human, NetGame.instance.server.players[0].human);
                        break;
                    case "取消背":
                        if (!UI_GongNeng.liaotiankuangquanxian_KaiGuan)
                        {
                            TiShi(netHost, $"聊天框权限系统已关闭");
                            break;
                        }
                        if (!human.GetExt().liaotiankuangquanxian)
                        {
                            TiShi(netHost, $"你没有聊天框权限");
                            break;
                        }
                        if (!UI_GongNeng.guajianxitong_KaiGuan)
                        {
                            TiShi(netHost, $"挂件系统已关闭");
                            break;
                        }

                        c_BeiRen.QuXiaoBeiRen(human);

                        break;
                    case "定点设置":
                        if (!UI_GongNeng.dingdian_KaiGuan)
                        {
                            TiShi(netHost, $"定点系统已关闭");
                            break;
                        }

                        TiShi($"你的个人定点已{(human.GetExt().dingdian.kaiguan ? "打开" : "关闭")}。发送以下命令进行设置。", TiShiMsgId.Null);
                        TiShi($"“定点”           \t---\t打开/关闭 个人定点。", TiShiMsgId.Null);
                        TiShi($"“回溯”           \t---\t定点模式改为回溯模式。", TiShiMsgId.Null);
                        TiShi($"“惯性”           \t---\t带惯性定点已打开", TiShiMsgId.Null);
                        TiShi($"“Q定点”          \t---\t定点方式改为Q方式，没有文件只能发送q。", TiShiMsgId.Null);
                        TiShi($"“SE定点”         \t---\t定点方式改为SE方式。", TiShiMsgId.Null);
                        TiShi($"“ALL定点”        \t---\t定点方式改为Q方式/SE方式。", TiShiMsgId.Null);

                        break;
                    case "定点":
                    case "个人定点":
                        if (!UI_GongNeng.dingdian_KaiGuan)
                        {
                            TiShi(netHost, $"定点系统已关闭");
                            break;
                        }
                        //YxMod.SetHumanKaiGuan(human, NengLi.定点);
                        human.GetExt().dingdian.kaiguan = !human.GetExt().dingdian.kaiguan;
                        Chat.TiShi($"玩家 {human.player.host.name} {(human.GetExt().dingdian.kaiguan ? "打开了" : "关闭了")} 个人定点");
                        break;
                    case "打开定点":
                    case "打开个人定点":
                    case "定点打开":
                    case "定点开启":
                    case "开启定点":
                        if (!UI_GongNeng.dingdian_KaiGuan)
                        {
                            TiShi(netHost, $"定点系统已关闭");
                            break;
                        }
                        //YxMod.SetHumanKaiGuan(human, NengLi.定点);
                        human.GetExt().dingdian.kaiguan = true;
                        Chat.TiShi($"玩家 {human.player.host.name} {(human.GetExt().dingdian.kaiguan ? "打开了" : "关闭了")} 个人定点");
                        break;
                    case "关闭定点":
                    case "关闭个人定点":
                    case "定点关闭":
                    case "个人定点关闭":
                        if (!UI_GongNeng.dingdian_KaiGuan)
                        {
                            TiShi(netHost, $"定点系统已关闭");
                            break;
                        }
                        //YxMod.SetHumanKaiGuan(human, NengLi.定点);
                        human.GetExt().dingdian.kaiguan = false;
                        Chat.TiShi($"玩家 {human.player.host.name} {(human.GetExt().dingdian.kaiguan ? "打开了" : "关闭了")} 个人定点");
                        break;
                    case "关闭回溯":
                    case "回溯关闭":
                    case "取消回溯":
                    case "回溯取消":
                    case "普通定点":
                    case "常规定点":
                        if (!UI_GongNeng.dingdian_KaiGuan)
                        {
                            TiShi(netHost, $"定点系统已关闭");
                            break;
                        }
                        human.GetExt().dingdian.huisu = false;
                        TiShi($"玩家 {netHost.name} 的个人定点模式修改为 普通模式");
                        break;
                    case "huisu":
                    case "回溯":
                    case "回溯定点":
                        if (!UI_GongNeng.dingdian_KaiGuan)
                        {
                            TiShi(netHost, $"定点系统已关闭");
                            break;
                        }
                        human.GetExt().dingdian.huisu = !human.GetExt().dingdian.huisu;
                        TiShi($"玩家 {netHost.name} 的个人定点模式修改为 回溯模式");
                        break;
                    case "打开回溯定点":
                    case "打开回溯":
                    case "开启回溯":
                    case "开启回溯定点":
                        if (!UI_GongNeng.dingdian_KaiGuan)
                        {
                            TiShi(netHost, $"定点系统已关闭");
                            break;
                        }
                        human.GetExt().dingdian.huisu = true;
                        TiShi($"玩家 {netHost.name} 的个人定点模式修改为 回溯模式");
                        break;
                    case "惯性":
                    case "惯性定点":
                        if (!UI_GongNeng.dingdian_KaiGuan)
                        {
                            TiShi(netHost, $"定点系统已关闭");
                            break;
                        }
                        human.GetExt().dingdian.guanxing = !human.GetExt().dingdian.guanxing;
                        TiShi($"玩家 {netHost.name} 的带惯性定点已 {(human.GetExt().dingdian.guanxing ? "打开" : "关闭")}");
                        break;
                    case "打开惯性定点":
                    case "打开惯性":
                    case "开启惯性定点":
                    case "开启惯性":
                        if (!UI_GongNeng.dingdian_KaiGuan)
                        {
                            TiShi(netHost, $"定点系统已关闭");
                            break;
                        }
                        human.GetExt().dingdian.guanxing = true;
                        TiShi($"玩家 {netHost.name} 的带惯性定点已 打开");
                        break;
                    case "关闭惯性定点":
                    case "关闭惯性":
                    case "取消惯性定点":
                    case "取消惯性":
                        if (!UI_GongNeng.dingdian_KaiGuan)
                        {
                            TiShi(netHost, $"定点系统已关闭");
                            break;
                        }
                        human.GetExt().dingdian.guanxing = false;
                        TiShi($"玩家 {netHost.name} 的带惯性定点已 关闭");
                        break;
                    case "Q定点":
                    case "q定点":
                    case "Q存点":
                    case "q存点":
                    case "发送q定点":
                    case "发送Q定点":
                    case "q键定点":
                    case "Q键定点":
                    case "发送q存点":
                    case "发送Q存点":
                    case "q键存点":
                    case "Q键存点":
                    case "存点q":
                    case "定点q":
                    case "存点Q":
                    case "定点Q":
                        if (!UI_GongNeng.dingdian_KaiGuan)
                        {
                            TiShi(netHost, $"定点系统已关闭");
                            break;
                        }
                        human.GetExt().dingdian.q = true;
                        TiShi($"玩家 {netHost.name} 的个人定点方式修改为 Q模式");
                        break;
                    case "SE定点":
                    case "se定点":
                    case "Se定点":
                    case "sE定点":
                    case "SE存点":
                    case "se存点":
                    case "Se存点":
                    case "sE存点":
                    case "定点SE":
                    case "定点se":
                    case "定点Se":
                    case "定点sE":
                    case "存点SE":
                    case "存点se":
                    case "存点Se":
                    case "存点sE":

                        if (!UI_GongNeng.dingdian_KaiGuan)
                        {
                            TiShi(netHost, $"定点系统已关闭");
                            break;
                        }
                        human.GetExt().dingdian.se = true;
                        TiShi($"玩家 {netHost.name} 的个人定点方式修改为 SE模式");
                        break;
                    case "ALL定点":
                    case "all定点":
                    case "所有方式定点":
                    case "所有定点方式":
                    case "q se定点":
                    case "qse定点":
                    case "q+se定点":
                    case "q和se定点":
                    case "两种定点":
                    case "ALL存点":
                    case "all存点":
                    case "所有方式存点":
                    case "所有存点方式":
                    case "q se存点":
                    case "qse存点":
                    case "q+se存点":
                    case "q和se存点":
                    case "两种存点":

                        if (!UI_GongNeng.dingdian_KaiGuan)
                        {
                            TiShi(netHost, $"定点系统已关闭");
                            break;
                        }
                        human.GetExt().dingdian.q = human.GetExt().dingdian.se = true;
                        TiShi($"玩家 {netHost.name} 的个人定点方式修改为 Q模式/SE模式");
                        break;

                    case "无假死":
                        if (!UI_GongNeng.liaotiankuangquanxian_KaiGuan)
                        {
                            TiShi(netHost, $"聊天框权限系统已关闭");
                            break;
                        }
                        if (!human.GetExt().liaotiankuangquanxian)
                        {
                            TiShi(netHost, $"你没有聊天框权限");
                            break;
                        }
                        if (!UI_GongNeng.wujiasi_KaiGuan)
                        {
                            TiShi(netHost, $"无假死系统已关闭");
                            break;
                        }
                        //YxMod.SetHumanKaiGuan(human, NengLi.无假死);
                        human.GetExt().wujiasi = !human.GetExt().wujiasi;
                        Chat.TiShi($"玩家 {human.player.host.name} {(human.GetExt().wujiasi ? "打开了" : "关闭了")} 无假死");
                        break;
                    case "自动伸手":
                        if (!UI_GongNeng.liaotiankuangquanxian_KaiGuan)
                        {
                            TiShi(netHost, $"聊天框权限系统已关闭");
                            break;
                        }
                        if (!human.GetExt().liaotiankuangquanxian)
                        {
                            TiShi(netHost, $"你没有聊天框权限");
                            break;
                        }
                        human.GetExt().autoHandEnabled = !human.GetExt().autoHandEnabled;
                        if (human.GetExt().autoHandEnabled)
                        {
                            AutomaticHand.Add(human);
                        }
                        else
                        {
                            AutomaticHand.Remove(human);
                        }
                        Chat.TiShi($"玩家 {human.player.host.name} {(human.GetExt().autoHandEnabled ? "打开了" : "关闭了")} 自动伸手");
                        break;
                    case "无碰撞":
                        if (!UI_GongNeng.liaotiankuangquanxian_KaiGuan)
                        {
                            TiShi(netHost, $"聊天框权限系统已关闭");
                            break;
                        }
                        if (!human.GetExt().liaotiankuangquanxian)
                        {
                            TiShi(netHost, $"你没有聊天框权限");
                            break;
                        }
                        if (!UI_GongNeng.wupengzhuang_KaiGuan)
                        {
                            TiShi(netHost, $"无碰撞系统已关闭");
                            break;
                        }
                        //YxMod.SetHumanKaiGuan(human, NengLi.无碰撞);
                        human.GetExt().wupengzhuang = !human.GetExt().wupengzhuang;
                        Chat.TiShi($"玩家 {human.player.host.name} {(human.GetExt().wupengzhuang ? "打开了" : "关闭了")} 无碰撞");
                        break;
                    case "飞行":
                    case "飞天":
                        if (!UI_GongNeng.liaotiankuangquanxian_KaiGuan)
                        {
                            TiShi(netHost, $"聊天框权限系统已关闭");
                            break;
                        }
                        if (!human.GetExt().liaotiankuangquanxian)
                        {
                            TiShi(netHost, $"你没有聊天框权限");
                            break;
                        }
                        if (!UI_GongNeng.feitianxitong_KaiGuan)
                        {
                            TiShi(netHost, $"飞天系统已关闭");
                            break;
                        }
                        human.GetExt().feitian = !human.GetExt().feitian;
                        YxMod.SetFeiTian(human);
                        Chat.TiShi($"玩家 {human.player.host.name} {(human.GetExt().feitian ? "学会了" : "忘记了")} 个人飞天");
                        if (human.GetExt().feitian)
                        {
                            Chat.TiShi(human.player.host, "普通情况下是正常飞天。按住左键，W，空格，保持两秒，可进入超人状态。");
                        }
                        break;
                    case "超人":
                        if (!UI_GongNeng.liaotiankuangquanxian_KaiGuan)
                        {
                            TiShi(netHost, $"聊天框权限系统已关闭");
                            break;
                        }
                        if (!human.GetExt().liaotiankuangquanxian)
                        {
                            TiShi(netHost, $"你没有聊天框权限");
                            break;
                        }
                        if (!UI_GongNeng.feitianxitong_KaiGuan)
                        {
                            TiShi(netHost, $"飞天系统已关闭");
                            break;
                        }
                        //YxMod.SetHumanKaiGuan(human, NengLi.超人);
                        human.GetExt().chaoren = !human.GetExt().chaoren;
                        Chat.TiShi($"玩家 {human.player.host.name} {(human.GetExt().chaoren ? "学会了" : "忘记了")} 超人");
                        break;

                    case "闪现":
                        if (!UI_GongNeng.liaotiankuangquanxian_KaiGuan)
                        {
                            TiShi(netHost, $"聊天框权限系统已关闭");
                            break;
                        }
                        if (!human.GetExt().liaotiankuangquanxian)
                        {
                            TiShi(netHost, $"你没有聊天框权限");
                            break;
                        }
                        if (!UI_GongNeng.shanxianxitong_KaiGuan)
                        {
                            TiShi(netHost, $"闪现系统已关闭");
                            break;
                        }
                        //YxMod.SetHumanKaiGuan(human, NengLi.闪现);
                        human.GetExt().shanxian = !human.GetExt().shanxian;
                        Chat.TiShi($"玩家 {human.player.host.name} {(human.GetExt().shanxian ? "学会了" : "忘记了")} 闪现");
                        break;
                    case "转圈":
                    case "转圈圈":
                        if (!UI_GongNeng.liaotiankuangquanxian_KaiGuan)
                        {
                            TiShi(netHost, $"聊天框权限系统已关闭");
                            break;
                        }
                        if (!human.GetExt().liaotiankuangquanxian)
                        {
                            TiShi(netHost, $"你没有聊天框权限");
                            break;
                        }
                        if (!UI_GongNeng.yulexitong_KaiGuan)
                        {
                            TiShi(netHost, $"娱乐系统已关闭");
                            break;
                        }
                        //YxMod.SetHumanKaiGuan(human, NengLi.转圈圈);
                        human.GetExt().zhuanquan = !human.GetExt().zhuanquan;
                        Chat.TiShi($"玩家 {human.player.host.name} {(human.GetExt().zhuanquan ? "学会了" : "忘记了")} 转圈圈{(human.GetExt().zhuanquan ? "，按住空格可以转圈圈" : "")}");
                        break;
                    case "陀螺":
                    case "小陀螺":
                        if (!UI_GongNeng.liaotiankuangquanxian_KaiGuan)
                        {
                            TiShi(netHost, $"聊天框权限系统已关闭");
                            break;
                        }
                        if (!human.GetExt().liaotiankuangquanxian)
                        {
                            TiShi(netHost, $"你没有聊天框权限");
                            break;
                        }
                        if (!UI_GongNeng.yulexitong_KaiGuan)
                        {
                            TiShi(netHost, $"娱乐系统已关闭");
                            break;
                        }
                        //YxMod.SetHumanKaiGuan(human, NengLi.陀螺);
                        human.GetExt().tuoluo = !human.GetExt().tuoluo;
                        Chat.TiShi($"玩家 {human.player.host.name} {(human.GetExt().tuoluo ? "变成了" : "忘记了")} 小陀螺");
                        break;
                    case "跳舞":
                    case "蹦迪":
                        if (!UI_GongNeng.liaotiankuangquanxian_KaiGuan)
                        {
                            TiShi(netHost, $"聊天框权限系统已关闭");
                            break;
                        }
                        if (!human.GetExt().liaotiankuangquanxian)
                        {
                            TiShi(netHost, $"你没有聊天框权限");
                            break;
                        }
                        if (!UI_GongNeng.yulexitong_KaiGuan)
                        {
                            TiShi(netHost, $"娱乐系统已关闭");
                            break;
                        }
                        human.GetExt().bengdi = !human.GetExt().bengdi;
                        YxMod.BengDi(human);
                        Chat.TiShi($"玩家 {human.player.host.name} {(human.GetExt().bengdi ? "学会了" : "忘记了")} 蹦迪");
                        break;
                    case "冻结":
                    case "冻住":
                        if (!UI_GongNeng.liaotiankuangquanxian_KaiGuan)
                        {
                            TiShi(netHost, $"聊天框权限系统已关闭");
                            break;
                        }
                        if (!human.GetExt().liaotiankuangquanxian)
                        {
                            TiShi(netHost, $"你没有聊天框权限");
                            break;
                        }
                        if (!UI_GongNeng.yulexitong_KaiGuan)
                        {
                            TiShi(netHost, $"娱乐系统已关闭");
                            break;
                        }
                        human.GetExt().dongjie = !human.GetExt().dongjie;
                        YxMod.DongJie(human);
                        Chat.TiShi($"玩家 {human.player.host.name} 被 {(human.GetExt().dongjie ? "冻结了" : "解冻了")}");
                        break;
                    case "时停":
                    case "时间停止":
                        if (!UI_GongNeng.liaotiankuangquanxian_KaiGuan)
                        {
                            TiShi(netHost, $"聊天框权限系统已关闭");
                            break;
                        }
                        if (!human.GetExt().liaotiankuangquanxian)
                        {
                            TiShi(netHost, $"你没有聊天框权限");
                            break;
                        }
                        if (!UI_GongNeng.yulexitong_KaiGuan)
                        {
                            TiShi(netHost, $"娱乐系统已关闭");
                            break;
                        }
                        human.GetExt().shiting = !human.GetExt().shiting;
                        YxMod.ShiTing(human, human.GetExt().shiting);
                        Chat.TiShi($"玩家 {human.player.host.name} {(human.GetExt().shiting ? "开启了" : "关闭了")} 时停");
                        break;
                    case "时停惯性":
                    case "时停物理":
                        if (!UI_GongNeng.liaotiankuangquanxian_KaiGuan)
                        {
                            TiShi(netHost, $"聊天框权限系统已关闭");
                            break;
                        }
                        if (!human.GetExt().liaotiankuangquanxian)
                        {
                            TiShi(netHost, $"你没有聊天框权限");
                            break;
                        }
                        human.GetExt().shiting_guanxing = !human.GetExt().shiting_guanxing;
                        Chat.TiShi($"玩家 {human.player.host.name} {(human.GetExt().shiting_guanxing ? "开启了" : "关闭了")} 时停物理惯性");
                        break;
                    case "半身":
                    case "半身不遂":
                        if (!UI_GongNeng.liaotiankuangquanxian_KaiGuan)
                        {
                            TiShi(netHost, $"聊天框权限系统已关闭");
                            break;
                        }
                        if (!human.GetExt().liaotiankuangquanxian)
                        {
                            TiShi(netHost, $"你没有聊天框权限");
                            break;
                        }
                        if (!UI_GongNeng.yulexitong_KaiGuan)
                        {
                            TiShi(netHost, $"娱乐系统已关闭");
                            break;
                        }
                        human.GetExt().banshen = true;
                        YxMod.BanShen(human);
                        Chat.TiShi($"玩家 {human.player.host.name} {(human.GetExt().banshen ? "学会了" : "取消了")} 半身不遂");
                        break;
                    case "三段跳":
                    case "三级跳":
                        if (!UI_GongNeng.liaotiankuangquanxian_KaiGuan)
                        {
                            TiShi(netHost, $"聊天框权限系统已关闭");
                            break;
                        }
                        if (!human.GetExt().liaotiankuangquanxian)
                        {
                            TiShi(netHost, $"你没有聊天框权限");
                            break;
                        }
                        if (!UI_GongNeng.yulexitong_KaiGuan)
                        {
                            TiShi(netHost, $"娱乐系统已关闭");
                            break;
                        }
                        //YxMod.SetHumanKaiGuan(human, NengLi.三级跳);
                        human.GetExt().sanjitiao = !human.GetExt().sanjitiao;
                        Chat.TiShi($"玩家 {human.player.host.name} {(human.GetExt().sanjitiao ? "学会了" : "忘记了")} 三级跳");
                        break;
                    case "无限跳":
                        if (!UI_GongNeng.liaotiankuangquanxian_KaiGuan)
                        {
                            TiShi(netHost, $"聊天框权限系统已关闭");
                            break;
                        }
                        if (!human.GetExt().liaotiankuangquanxian)
                        {
                            TiShi(netHost, $"你没有聊天框权限");
                            break;
                        }
                        if (!UI_GongNeng.yulexitong_KaiGuan)
                        {
                            TiShi(netHost, $"娱乐系统已关闭");
                            break;
                        }
                        human.GetExt().wuxiantiao = !human.GetExt().wuxiantiao;
                        if (!human.GetExt().wuxiantiao)
                        {
                            human.GetExt().wuxiantiaoing = false;
                        }
                        Chat.TiShi($"玩家 {human.player.host.name} {(human.GetExt().wuxiantiao ? "学会了" : "忘记了")} 无限跳");
                        break;
                    case "超级闪现":
                        if (!UI_GongNeng.liaotiankuangquanxian_KaiGuan)
                        {
                            TiShi(netHost, $"聊天框权限系统已关闭");
                            break;
                        }
                        if (!human.GetExt().liaotiankuangquanxian)
                        {
                            TiShi(netHost, $"你没有聊天框权限");
                            break;
                        }
                        if (!UI_GongNeng.yulexitong_KaiGuan)
                        {
                            TiShi(netHost, $"娱乐系统已关闭");
                            break;
                        }
                        human.GetExt().chaojishanxian = !human.GetExt().chaojishanxian;
                        if (!human.GetExt().chaojishanxian)
                        {
                            human.GetExt().chaojishanxianDelay = 0f;
                        }
                        Chat.TiShi($"玩家 {human.player.host.name} {(human.GetExt().chaojishanxian ? "学会了" : "忘记了")} 超级闪现");
                        break;
                    case "电臀":
                        if (!UI_GongNeng.liaotiankuangquanxian_KaiGuan)
                        {
                            TiShi(netHost, $"聊天框权限系统已关闭");
                            break;
                        }
                        if (!human.GetExt().liaotiankuangquanxian)
                        {
                            TiShi(netHost, $"你没有聊天框权限");
                            break;
                        }
                        if (!UI_GongNeng.yulexitong_KaiGuan)
                        {
                            TiShi(netHost, $"娱乐系统已关闭");
                            break;
                        }
                        human.GetExt().diantun = !human.GetExt().diantun;
                        YxMod.DianTun(human);
                        Chat.TiShi($"玩家 {human.player.host.name} {(human.GetExt().diantun ? "学会了" : "忘记了")} 电臀");
                        break;
                    case "地鼠":
                        if (!UI_GongNeng.liaotiankuangquanxian_KaiGuan)
                        {
                            TiShi(netHost, $"聊天框权限系统已关闭");
                            break;
                        }
                        if (!human.GetExt().liaotiankuangquanxian)
                        {
                            TiShi(netHost, $"你没有聊天框权限");
                            break;
                        }
                        if (!UI_GongNeng.yulexitong_KaiGuan)
                        {
                            TiShi(netHost, $"娱乐系统已关闭");
                            break;
                        }
                        human.GetExt().dishu = !human.GetExt().dishu;
                        YxMod.DiShu(human);
                        //Chat.TiShi($"玩家 {human.player.host.name} {(human.GetExt().diantun ? "学会了" : "忘记了")} 电臀");
                        break;
                    case "气球":
                        if (!UI_GongNeng.liaotiankuangquanxian_KaiGuan)
                        {
                            TiShi(netHost, $"聊天框权限系统已关闭");
                            break;
                        }
                        if (!human.GetExt().liaotiankuangquanxian)
                        {
                            TiShi(netHost, $"你没有聊天框权限");
                            break;
                        }
                        if (!UI_GongNeng.yulexitong_KaiGuan)
                        {
                            TiShi(netHost, $"娱乐系统已关闭");
                            break;
                        }
                        human.GetExt().qiqiu = !human.GetExt().qiqiu;
                        YxMod.QiQiu(human);
                        Chat.TiShi($"玩家 {human.player.host.name} {(human.GetExt().qiqiu ? "变成了" : "忘记了")} 气球");
                        break;
                    case "气球戏法":
                        if (!UI_GongNeng.liaotiankuangquanxian_KaiGuan)
                        {
                            TiShi(netHost, $"聊天框权限系统已关闭");
                            break;
                        }
                        if (!human.GetExt().liaotiankuangquanxian)
                        {
                            TiShi(netHost, $"你没有聊天框权限");
                            break;
                        }
                        if (!UI_GongNeng.yulexitong_KaiGuan)
                        {
                            TiShi(netHost, $"娱乐系统已关闭");
                            break;
                        }
                        //YxMod.SetHumanKaiGuan(human, NengLi.气球戏法);
                        human.GetExt().qiqiuxifa = !human.GetExt().qiqiuxifa;
                        Chat.TiShi($"玩家 {human.player.host.name} {(human.GetExt().qiqiuxifa ? "学会了" : "忘记了")} 左键抓住物品可以起飞的气球戏法");
                        break;
                    case "倒立":
                        if (!UI_GongNeng.liaotiankuangquanxian_KaiGuan)
                        {
                            TiShi(netHost, $"聊天框权限系统已关闭");
                            break;
                        }
                        if (!human.GetExt().liaotiankuangquanxian)
                        {
                            TiShi(netHost, $"你没有聊天框权限");
                            break;
                        }
                        if (!UI_GongNeng.yulexitong_KaiGuan)
                        {
                            TiShi(netHost, $"娱乐系统已关闭");
                            break;
                        }
                        human.GetExt().daoli = !human.GetExt().daoli;
                        YxMod.DaoLi(human);
                        Chat.TiShi($"玩家 {human.player.host.name} {(human.GetExt().daoli ? "学会了" : "忘记了")} 双手抓地使用倒立");
                        break;
                    case "磕头怪":
                        if (!UI_GongNeng.liaotiankuangquanxian_KaiGuan)
                        {
                            TiShi(netHost, $"聊天框权限系统已关闭");
                            break;
                        }
                        if (!human.GetExt().liaotiankuangquanxian)
                        {
                            TiShi(netHost, $"你没有聊天框权限");
                            break;
                        }
                        if (!UI_GongNeng.yulexitong_KaiGuan)
                        {
                            TiShi(netHost, $"娱乐系统已关闭");
                            break;
                        }
                        //YxMod.SetHumanKaiGuan(human, NengLi.磕头怪);
                        human.GetExt().ketouguai = !human.GetExt().ketouguai;
                        Chat.TiShi($"玩家 {human.player.host.name} {(human.GetExt().ketouguai ? "变成了" : "忘记了")} 磕头怪");

                        break;
                    case "头转180":
                        if (!UI_GongNeng.liaotiankuangquanxian_KaiGuan)
                        {
                            TiShi(netHost, $"聊天框权限系统已关闭");
                            break;
                        }
                        if (!human.GetExt().liaotiankuangquanxian)
                        {
                            TiShi(netHost, $"你没有聊天框权限");
                            break;
                        }
                        if (!UI_GongNeng.yulexitong_KaiGuan)
                        {
                            TiShi(netHost, $"娱乐系统已关闭");
                            break;
                        }
                        human.GetExt().touzhuan180 = !human.GetExt().touzhuan180;
                        Chat.TiShi($"玩家 {human.player.host.name} {(human.GetExt().touzhuan180 ? "头转了180度" : "头恢复正常")}");

                        break;
                    case "吊死鬼":
                        if (!UI_GongNeng.liaotiankuangquanxian_KaiGuan)
                        {
                            TiShi(netHost, $"聊天框权限系统已关闭");
                            break;
                        }
                        if (!human.GetExt().liaotiankuangquanxian)
                        {
                            TiShi(netHost, $"你没有聊天框权限");
                            break;
                        }
                        if (!UI_GongNeng.yulexitong_KaiGuan)
                        {
                            TiShi(netHost, $"娱乐系统已关闭");
                            break;
                        }
                        human.GetExt().diaosigui = !human.GetExt().diaosigui;
                        YxMod.DiaoSiGui(human);
                        Chat.TiShi($"玩家 {human.player.host.name} {(human.GetExt().diaosigui ? "变成了" : "忘记了")} 吊死鬼");
                        break;
                    case "螃蟹":
                        if (!UI_GongNeng.liaotiankuangquanxian_KaiGuan)
                        {
                            TiShi(netHost, $"聊天框权限系统已关闭");
                            break;
                        }
                        if (!human.GetExt().liaotiankuangquanxian)
                        {
                            TiShi(netHost, $"你没有聊天框权限");
                            break;
                        }
                        if (!UI_GongNeng.yulexitong_KaiGuan)
                        {
                            TiShi(netHost, $"娱乐系统已关闭");
                            break;
                        }
                        //YxMod.SetHumanKaiGuan(human, NengLi.螃蟹);
                        human.GetExt().pangxie = !human.GetExt().pangxie;
                        Chat.TiShi($"玩家 {human.player.host.name} {(human.GetExt().pangxie ? "变成了" : "忘记了")} 一只大螃蟹");
                        break;
                    case "腿瘸":
                        if (!UI_GongNeng.liaotiankuangquanxian_KaiGuan)
                        {
                            TiShi(netHost, $"聊天框权限系统已关闭");
                            break;
                        }
                        if (!human.GetExt().liaotiankuangquanxian)
                        {
                            TiShi(netHost, $"你没有聊天框权限");
                            break;
                        }
                        if (!UI_GongNeng.yulexitong_KaiGuan)
                        {
                            TiShi(netHost, $"娱乐系统已关闭");
                            break;
                        }
                        human.GetExt().tuique = !human.GetExt().tuique;
                        YxMod.TuiQue(human);
                        Chat.TiShi($"玩家 {human.player.host.name} {(human.GetExt().tuique ? "变成了" : "治好了")} 瘸腿");
                        break;
                    case "腿拐":
                        if (!UI_GongNeng.liaotiankuangquanxian_KaiGuan)
                        {
                            TiShi(netHost, $"聊天框权限系统已关闭");
                            break;
                        }
                        if (!human.GetExt().liaotiankuangquanxian)
                        {
                            TiShi(netHost, $"你没有聊天框权限");
                            break;
                        }
                        if (!UI_GongNeng.yulexitong_KaiGuan)
                        {
                            TiShi(netHost, $"娱乐系统已关闭");
                            break;
                        }
                        human.GetExt().tuiguai = !human.GetExt().tuiguai;
                        YxMod.TuiGuai(human);
                        Chat.TiShi($"玩家 {human.player.host.name} {(human.GetExt().tuiguai ? "变成了" : "治好了")} 拐腿");
                        break;
                    case "潜水":
                        if (!UI_GongNeng.liaotiankuangquanxian_KaiGuan)
                        {
                            TiShi(netHost, $"聊天框权限系统已关闭");
                            break;
                        }
                        if (!human.GetExt().liaotiankuangquanxian)
                        {
                            TiShi(netHost, $"你没有聊天框权限");
                            break;
                        }
                        if (!UI_GongNeng.yulexitong_KaiGuan)
                        {
                            TiShi(netHost, $"娱乐系统已关闭");
                            break;
                        }
                        //YxMod.SetHumanKaiGuan(human, NengLi.潜水);
                        human.GetExt().qianshui = !human.GetExt().qianshui;
                        Chat.TiShi($"玩家 {human.player.host.name} {(human.GetExt().qianshui ? "学会了" : "忘记了")} 潜水");
                        break;
                    case "拆除":
                        if (!UI_GongNeng.liaotiankuangquanxian_KaiGuan)
                        {
                            TiShi(netHost, $"聊天框权限系统已关闭");
                            break;
                        }
                        if (!human.GetExt().liaotiankuangquanxian)
                        {
                            TiShi(netHost, $"你没有聊天框权限");
                            break;
                        }
                        if (!UI_GongNeng.yulexitong_KaiGuan)
                        {
                            TiShi(netHost, $"娱乐系统已关闭");
                            break;
                        }
                        //YxMod.SetHumanKaiGuan(human, NengLi.拆除);
                        human.GetExt().chaichu = !human.GetExt().chaichu;
                        Chat.TiShi($"玩家 {human.player.host.name} {(human.GetExt().chaichu ? "学会了" : "忘记了")} 拆除");
                        if (human.GetExt().chaichu)
                        {
                            Chat.TiShi(human.player.host, "开启拆除,左手抓住目标，即可拆卸。");
                        }
                        break;
                    case "空气炮":
                        if (!UI_GongNeng.liaotiankuangquanxian_KaiGuan)
                        {
                            TiShi(netHost, $"聊天框权限系统已关闭");
                            break;
                        }
                        if (!human.GetExt().liaotiankuangquanxian)
                        {
                            TiShi(netHost, $"你没有聊天框权限");
                            break;
                        }
                        if (!UI_GongNeng.yulexitong_KaiGuan)
                        {
                            TiShi(netHost, $"娱乐系统已关闭");
                            break;
                        }
                        //YxMod.SetHumanKaiGuan(human, NengLi.空气炮);
                        human.GetExt().kongqipao = !human.GetExt().kongqipao;
                        Chat.TiShi($"玩家 {human.player.host.name} {(human.GetExt().kongqipao ? "获取了" : "丢掉了")} 空气炮");
                        if (human.GetExt().kongqipao)
                        {
                            Chat.TiShi(human.player.host, "长按 鼠标左键 向前方打出空气炮，被击中的物体会被击飞。");
                        }
                        break;
                    case "超级跳":
                        if (!UI_GongNeng.liaotiankuangquanxian_KaiGuan)
                        {
                            TiShi(netHost, $"聊天框权限系统已关闭");
                            break;
                        }
                        if (!human.GetExt().liaotiankuangquanxian)
                        {
                            TiShi(netHost, $"你没有聊天框权限");
                            break;
                        }
                        if (!UI_GongNeng.yulexitong_KaiGuan)
                        {
                            TiShi(netHost, $"娱乐系统已关闭");
                            break;
                        }
                        //YxMod.SetHumanKaiGuan(human, NengLi.超级跳);
                        human.GetExt().chaojitiao = !human.GetExt().chaojitiao;
                        Chat.TiShi($"玩家 {human.player.host.name} {(human.GetExt().chaojitiao ? "学会了" : "忘记了")} 超级跳");
                        break;
                    case "黑砖":
                        if (!UI_GongNeng.liaotiankuangquanxian_KaiGuan)
                        {
                            TiShi(netHost, $"聊天框权限系统已关闭");
                            break;
                        }
                        if (!human.GetExt().liaotiankuangquanxian)
                        {
                            TiShi(netHost, $"你没有聊天框权限");
                            break;
                        }
                        if (!UI_GongNeng.yulexitong_KaiGuan)
                        {
                            TiShi(netHost, $"娱乐系统已关闭");
                            break;
                        }
                        human.GetExt().heizhuan = !human.GetExt().heizhuan;
                        Chat.TiShi($"玩家 {human.player.host.name} {(human.GetExt().heizhuan ? "给了自己" : "忍痛")}  {(human.GetExt().heizhuan ? "一块黑砖" : "去医院，并无大碍")}");
                        break;
                    case "轻功":
                        if (!UI_GongNeng.liaotiankuangquanxian_KaiGuan)
                        {
                            TiShi(netHost, $"聊天框权限系统已关闭");
                            break;
                        }
                        if (!human.GetExt().liaotiankuangquanxian)
                        {
                            TiShi(netHost, $"你没有聊天框权限");
                            break;
                        }
                        if (!UI_GongNeng.yulexitong_KaiGuan)
                        {
                            TiShi(netHost, $"娱乐系统已关闭");
                            break;
                        }
                        human.GetExt().wallrun = !human.GetExt().wallrun;
                        Chat.TiShi($"玩家 {human.player.host.name} {(human.GetExt().wallrun ? "学会了" : "忘记了")} 轻功");
                        break;
                    case "电眼逼人":
                        if (!UI_GongNeng.liaotiankuangquanxian_KaiGuan)
                        {
                            TiShi(netHost, $"聊天框权限系统已关闭");
                            break;
                        }
                        if (!human.GetExt().liaotiankuangquanxian)
                        {
                            TiShi(netHost, $"你没有聊天框权限");
                            break;
                        }
                        if (!UI_GongNeng.yulexitong_KaiGuan)
                        {
                            TiShi(netHost, $"娱乐系统已关闭");
                            break;
                        }
                        human.GetExt().heatVision = !human.GetExt().heatVision;
                        Chat.TiShi($"玩家 {human.player.host.name} {(human.GetExt().heatVision ? "学会了" : "忘记了")} 电眼逼人");
                        break;
                    case "蜘蛛侠":
                        if (!UI_GongNeng.liaotiankuangquanxian_KaiGuan)
                        {
                            TiShi(netHost, $"聊天框权限系统已关闭");
                            break;
                        }
                        if (!human.GetExt().liaotiankuangquanxian)
                        {
                            TiShi(netHost, $"你没有聊天框权限");
                            break;
                        }
                        if (!UI_GongNeng.yulexitong_KaiGuan)
                        {
                            TiShi(netHost, $"娱乐系统已关闭");
                            break;
                        }
                        human.GetExt().webs = !human.GetExt().webs;
                        Chat.TiShi($"玩家 {human.player.host.name} {(human.GetExt().webs ? "变成蜘蛛侠" : "恢复常人")}");
                        break;
                    case "空翻":
                        if (!UI_GongNeng.liaotiankuangquanxian_KaiGuan)
                        {
                            TiShi(netHost, $"聊天框权限系统已关闭");
                            break;
                        }
                        if (!human.GetExt().liaotiankuangquanxian)
                        {
                            TiShi(netHost, $"你没有聊天框权限");
                            break;
                        }
                        if (!UI_GongNeng.yulexitong_KaiGuan)
                        {
                            TiShi(netHost, $"娱乐系统已关闭");
                            break;
                        }
                        human.GetExt().flips = !human.GetExt().flips;
                        Chat.TiShi($"玩家 {human.player.host.name} {(human.GetExt().flips ? "学会了" : "忘记了")} 空翻");
                        break;
                    case "御剑飞行":
                        if (!UI_GongNeng.liaotiankuangquanxian_KaiGuan)
                        {
                            TiShi(netHost, $"聊天框权限系统已关闭");
                            break;
                        }
                        if (!human.GetExt().liaotiankuangquanxian)
                        {
                            TiShi(netHost, $"你没有聊天框权限");
                            break;
                        }
                        if (!UI_GongNeng.yulexitong_KaiGuan)
                        {
                            TiShi(netHost, $"娱乐系统已关闭");
                            break;
                        }
                        human.GetExt().controlSword = !human.GetExt().controlSword;
                        Chat.TiShi($"玩家 {human.player.host.name} {(human.GetExt().controlSword ? "学会了" : "忘记了")} 御剑飞行");
                        break;
                    case "爱情公寓语录":
                    case "爱情公寓":
                        if (!UI_GongNeng.aiBot_KaiGuan)
                        {
                            TiShi(netHost, $"AI聊天系统已关闭");
                            break;
                        }
                        AiBot aiBot = YxMod.EnsureAiBot();
                        if (aiBot != null && aiBot.GetCurrentBotName() == "爱情公寓语录")
                        {
                            aiBot.SendRequest();
                        }
                        break;

                    case "毒鸡汤":
                    case "鸡汤":
                        if (!UI_GongNeng.aiBot_KaiGuan)
                        {
                            TiShi(netHost, $"AI聊天系统已关闭");
                            break;
                        }
                        aiBot = YxMod.EnsureAiBot();
                        if (aiBot != null && aiBot.GetCurrentBotName() == "毒鸡汤")
                        {
                            aiBot.SendRequest();
                        }
                        break;

                    case "舔狗日记":
                    case "舔狗":
                        if (!UI_GongNeng.aiBot_KaiGuan)
                        {
                            TiShi(netHost, $"AI聊天系统已关闭");
                            break;
                        }
                        aiBot = YxMod.EnsureAiBot();
                        if (aiBot != null && aiBot.GetCurrentBotName() == "舔狗日记")
                        {
                            aiBot.SendRequest();
                        }
                        break;

                    case "随机一言古诗词":
                    case "古诗词":
                        if (!UI_GongNeng.aiBot_KaiGuan)
                        {
                            TiShi(netHost, $"AI聊天系统已关闭");
                            break;
                        }
                        aiBot = YxMod.EnsureAiBot();
                        if (aiBot != null && aiBot.GetCurrentBotName() == "随机一言古诗词")
                        {
                            aiBot.SendRequest();
                        }
                        break;

                }
            }
        }

        private static bool TryHandleGoosHuisuCommand(string msg, NetHost netHost, Human human)
        {
            if (string.IsNullOrEmpty(msg) || !msg.StartsWith("huisu ", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            if (!UI_GongNeng.dingdian_KaiGuan)
            {
                TiShi(netHost, $"定点系统已关闭");
                return true;
            }

            string strnum = msg.Substring(6).Trim();
            int mode;
            if (!int.TryParse(strnum, out mode) || mode < 0 || mode > 3)
            {
                TiShi(netHost, "格式错误：huisu 0/1/2/3");
                TiShi(netHost, "huisu 0：恢复房间默认读点");
                TiShi(netHost, "huisu 1：普通无惯性读点");
                TiShi(netHost, "huisu 2：回溯式读点");
                TiShi(netHost, "huisu 3：有惯性读点");
                return true;
            }

            DingDian dingdian = human.GetExt().dingdian;
            switch (mode)
            {
                case 0:
                    dingdian.huisu = UI_SheZhi.huisu;
                    dingdian.guanxing = UI_SheZhi.guanxing;
                    dingdian.baoLiuDangQianSuDu = UI_SheZhi.baoLiuDangQianSuDu;
                    TiShi(netHost, "已将自己的读点方式设置为 房间默认读点");
                    break;
                case 1:
                    dingdian.huisu = false;
                    dingdian.guanxing = false;
                    dingdian.baoLiuDangQianSuDu = false;
                    TiShi(netHost, "已将自己的读点方式设置为 普通无惯性读点");
                    break;
                case 2:
                    dingdian.huisu = true;
                    dingdian.guanxing = true;
                    dingdian.baoLiuDangQianSuDu = false;
                    TiShi(netHost, "已将自己的读点方式设置为 回溯式读点");
                    break;
                case 3:
                    dingdian.huisu = false;
                    dingdian.guanxing = false;
                    dingdian.baoLiuDangQianSuDu = true;
                    TiShi(netHost, "已将自己的读点方式设置为 有惯性读点");
                    break;
            }

            return true;
        }

        public static void OnAiBotResponse(string data)
        {
            AiBot aiBot = YxMod.EnsureAiBot();
            string botName = aiBot != null ? aiBot.GetCurrentBotName() : "AiBot";
            string res = $"{botName}: {data}";
            Chat.TiShi(res, TiShiMsgId.AiTiShi);
        }

        public static void Send(string msg, bool formatMsg = true)
        {
            if (RichChatService.TrySendCommand(msg)) return;
            if (IsMapPointCommand(msg))
            {
                RequestMapPointCommand(msg, out string notice);
                if (NetGame.instance != null && NetGame.instance.local != null) TiShi(NetGame.instance.local, notice);
                return;
            }
            if (NetGame.isNetStarted)
            {
                bool shouldAutoTranslate = UI_SheZhi.ChatAutoTranslateOutgoingEnabled && ChatTranslationService.ShouldTranslateText(msg);
                bool shouldSendOriginal = !shouldAutoTranslate || UI_SheZhi.ChatTranslateSendMode != 1;
                bool shouldSendTranslation = shouldAutoTranslate && UI_SheZhi.ChatTranslateSendMode != 2;

                if (shouldSendOriginal)
                {
                    SendSingleLine(msg, formatMsg, ChatRecordEntryKind.PlayerChat, true);
                }

                if (shouldSendTranslation)
                {
                    ChatTranslationService.QueueOutgoingTranslation(msg, formatMsg);
                }
            }
        }

        internal static void SendSingleLine(string msg, bool formatMsg, ChatRecordEntryKind recordKind, bool runServerCommandCheck)
        {
            if (!UI_SheZhi.MingZiSheZhi && !UI_SheZhi.FaYanSheZhi)
            {
                SendPlainChatMessage(msg, recordKind);
            }
            else
            {
                FaYan(msg, formatMsg, recordKind);
            }

            if (runServerCommandCheck && NetGame.isServer)
            {
                MsgSetGongNeng(msg, NetGame.instance.server, NetGame.instance.server.players[0].human);
            }
        }

        internal static void SendPlainChatMessage(string msg, ChatRecordEntryKind recordKind = ChatRecordEntryKind.PlayerChat)
        {
            string friendPersonaName = SteamFriends.GetFriendPersonaName(SteamUser.GetSteamID());
            string displayName = friendPersonaName;
            if (YxMod.YxModServer)
            {
                string stage = ChatLevel.GetCurrentStageByTime(YxMod.startTime);
                displayName = $"{(msg != null ? stage : "")}{displayName}";
            }

            bool silentAction = recordKind == ChatRecordEntryKind.PlayerChat && IsSilentActionCommand(msg);
            if (!silentAction)
            {
                string localDisplayName = displayName;
                string displayMsg = msg;
                StripPlayerChatRichTextForDisplay(ref localDisplayName, ref displayMsg, recordKind);
                ChatRecordContext.MarkNextChatLine(recordKind);
                NetChat.OnReceive(NetGame.instance.local.hostId, localDisplayName, displayMsg);
            }

            NetStream netStream = NetGame.BeginMessage(NetMsgId.Chat);
            try
            {
                netStream.WriteNetId(NetGame.instance.local.hostId);
                netStream.Write(friendPersonaName);
                netStream.Write(msg);
                if (NetGame.isServer)
                {
                    if (!silentAction)
                    {
                        for (int i = 0; i < NetGame.instance.readyclients.Count; i++)
                        {
                            NetGame.instance.SendReliable(NetGame.instance.readyclients[i], netStream);
                        }
                    }
                }
                else if (NetGame.instance.server != null && NetGame.instance.server.isReady)
                {
                    NetGame.instance.SendReliableToServer(netStream);
                }
            }
            finally
            {
                if (netStream != null)
                {
                    netStream = netStream.Release();
                }
            }
        }

        private static void FaYan(string msg, bool formatMsg, ChatRecordEntryKind recordKind)
        {
            string name = "";
            if (UI_SheZhi.MingZiSheZhi)
            {
                if (UI_SheZhi.MingZiZiDingYi)
                {
                    name = UI_SheZhi.MingZiDaiMa;
                }
                else
                {
                    name = UI_SheZhi.MingZiStr;
                    name = SetDaXiaoYanSe(name, UI_SheZhi.MingZiDaXiaoID, UI_SheZhi.MingZiYanSeID, mingzi: true);
                }


                if (UI_SheZhi.MingZiCuTi)
                {
                    name = SetTxtCuTi(name);
                }
                if (UI_SheZhi.MingZiXieTi)
                {
                    name = SetTxtXieTi(name);
                }
            }
            else if (!UI_SheZhi.MingZiSheZhi)
            {
                name = SteamFriends.GetFriendPersonaName(SteamUser.GetSteamID());
            }

            if (UI_SheZhi.FaYanSheZhi && formatMsg)
            {
                msg = SetDaXiaoYanSe(msg, UI_SheZhi.FaYanDaXiaoID, UI_SheZhi.FaYanYanSeID, mingzi: false);
                if (UI_SheZhi.FaYanCuTi)
                {
                    msg = SetTxtCuTi(msg);
                }
                if (UI_SheZhi.FaYanXieTi)
                {
                    msg = SetTxtXieTi(msg);
                }
                // 原版和其他 Mod 会转义 msg 的尖括号；沿用旧协议，把富文本正文一起放进 nick。
                SendChatMessage(MarkChatNameBoundary(name) + " " + msg, "", true, recordKind);

            }
            else
            {
                SendChatMessage(name, msg, false, recordKind);
            }

        }
        public static void TiShi(NetHost netHost, string neirong, TiShiMsgId chatMsgId = TiShiMsgId.GeRenTiShi)//服务端发送单人通知消息
        {
            if (neirong.Length == 0)
            {
                //Debug.Log("TiShi:neirong不能为空");
                return;
            }

            switch (chatMsgId)
            {
                case TiShiMsgId.GeRenTiShi:
                    if (GeRenTiShi_XiaoXi)
                    {
                        neirong = SetTxtYanSe(neirong, GeRenTiShi_XiaoXi_YanSe);
                        neirong = SetTxtSize(neirong, Convert.ToInt32(GeRenTiShi_XiaoXi_DaXiao));
                        if (GeRenTiShi_XiaoXi_CuTi)
                        {
                            neirong = SetTxtCuTi(neirong);
                        }
                        if (GeRenTiShi_XiaoXi_XieTi)
                        {
                            neirong = SetTxtXieTi(neirong);
                        }
                        SendChatMessageToClient(netHost, $"{neirong}", ChatRecordEntryKind.Tip);
                    }
                    break;
                case TiShiMsgId.Null:
                    neirong = SetTxtSize(neirong, 16);
                    SendChatMessageToClient(netHost, $"{neirong}", ChatRecordEntryKind.Tip);
                    break;
            }
        }
        public static void TiShi(string neirong, TiShiMsgId chatMsgId = TiShiMsgId.GongNengBianGeng)//全局提示消息
        {
            if (neirong.Length == 0)
            {
                //Debug.Log("TiShi:neirong不能为空");
                return;
            }

            switch (chatMsgId)
            {
                case TiShiMsgId.Join://进场消息
                    if (JinRuLiKai_XiaoXi)
                    {
                        neirong = SetTxtYanSe(neirong, JinRuLiKai_XiaoXi_YanSe);
                        neirong = SetTxtSize(neirong, Convert.ToInt32(JinRuLiKai_XiaoXi_DaXiao));
                        if (JinRuLiKai_XiaoXi_CuTi)
                        {
                            neirong = SetTxtCuTi(neirong);
                        }
                        if (JinRuLiKai_XiaoXi_XieTi)
                        {
                            neirong = SetTxtXieTi(neirong);
                        }
                        SendChatMessage(neirong, "", false, ChatRecordEntryKind.Tip);
                    }
                    break;
                case TiShiMsgId.GongNengBianGeng:
                    if (GongNengBianGeng_XiaoXi)
                    {
                        neirong = SetTxtYanSe(neirong, GongNengBianGeng_XiaoXi_YanSe);
                        neirong = SetTxtSize(neirong, Convert.ToInt32(GongNengBianGeng_XiaoXi_DaXiao));
                        if (GongNengBianGeng_XiaoXi_CuTi)
                        {
                            neirong = SetTxtCuTi(neirong);
                        }
                        if (GongNengBianGeng_XiaoXi_XieTi)
                        {
                            neirong = SetTxtXieTi(neirong);
                        }
                        SendChatMessage(neirong, "", false, ChatRecordEntryKind.Tip);
                    }
                    break;
                case TiShiMsgId.XiTongTiShi:
                    if (XiTongTiShi_XiaoXi)
                    {
                        neirong = SetTxtYanSe(neirong, XiTongTiShi_XiaoXi_YanSe);
                        neirong = SetTxtSize(neirong, Convert.ToInt32(XiTongTiShi_XiaoXi_DaXiao));
                        if (XiTongTiShi_XiaoXi_CuTi)
                        {
                            neirong = SetTxtCuTi(neirong);
                        }
                        if (XiTongTiShi_XiaoXi_XieTi)
                        {
                            neirong = SetTxtXieTi(neirong);
                        }
                        SendChatMessage(neirong, "", false, ChatRecordEntryKind.Tip);
                    }
                    break;
                case TiShiMsgId.Null:
                    neirong = SetTxtSize(neirong, 16);
                    SendChatMessage(neirong, "", false, ChatRecordEntryKind.Tip);
                    break;
                case TiShiMsgId.JinPaiTiShi:
                    neirong = SetTxtYanSe(neirong, JinPai_YanSe);
                    neirong = SetTxtSize(neirong, 16);
                    SendChatMessage(neirong, "", false, ChatRecordEntryKind.Tip);
                    break;
                case TiShiMsgId.YinPaiTiShi:
                    neirong = SetTxtYanSe(neirong, YinPai_YanSe);
                    neirong = SetTxtSize(neirong, 16);
                    SendChatMessage(neirong, "", false, ChatRecordEntryKind.Tip);
                    break;
                case TiShiMsgId.TongPaiTiShi:
                    neirong = SetTxtYanSe(neirong, TongPai_YanSe);
                    neirong = SetTxtSize(neirong, 16);
                    SendChatMessage(neirong, "", false, ChatRecordEntryKind.Tip);
                    break;
                case TiShiMsgId.AiTiShi:
                    neirong = SetTxtYanSe(neirong, "#4757E8");
                    neirong = SetTxtSize(neirong, 14);
                    SendChatMessage(neirong, "", false, ChatRecordEntryKind.Tip);
                    break;

            }
        }


        private static void SendChatMessage(string name, string msg, bool isFaYan = false, ChatRecordEntryKind recordKind = ChatRecordEntryKind.PlayerChat)
        {
            //string friendPersonaName = SteamFriends.GetFriendPersonaName(SteamUser.GetSteamID());
            string friendPersonaName = SteamFriends.GetFriendPersonaName(SteamUser.GetSteamID());
            string nameNew = name;
            if (YxMod.YxModServer || NetGame.isServer)
            {
                string stage = ChatLevel.GetCurrentStageByTime(YxMod.startTime);
                nameNew = $"{((msg != null && isFaYan) ? stage : "")}{name}";
            }
            string displayName = StripChatNameMarkers(nameNew);
            bool silentAction = recordKind == ChatRecordEntryKind.PlayerChat && IsSilentActionChat(nameNew, msg, friendPersonaName);
            if (!silentAction)
            {
                string localDisplayName = displayName;
                string displayMsg = msg;
                StripPlayerChatRichTextForDisplay(ref localDisplayName, ref displayMsg, recordKind);
                ChatRecordContext.MarkNextChatLine(recordKind);
                NetChat.OnReceive(NetGame.instance.local.hostId, localDisplayName, displayMsg);
            }
            NetStream netStream = NetGame.BeginMessage(NetMsgId.Chat);
            try
            {
                netStream.WriteNetId(NetGame.instance.local.hostId);
                if (NetGame.isServer)
                {
                    netStream.Write(displayName);
                    netStream.Write(msg);
                    if (!silentAction)
                    {
                        for (int i = 0; i < NetGame.instance.readyclients.Count; i++)
                        {
                            NetGame.instance.SendReliable(NetGame.instance.readyclients[i], netStream);
                        }
                    }
                }
                else if (NetGame.instance.server != null && NetGame.instance.server.isReady)
                {
                    netStream.Write(name);
                    netStream.Write(msg);
                    NetGame.instance.SendReliableToServer(netStream);
                }
            }
            finally
            {
                if (netStream != null)
                {
                    netStream = netStream.Release();
                }
            }
        }

        private static void SendChatMessageToClient(NetHost netHost, string name, ChatRecordEntryKind recordKind = ChatRecordEntryKind.Tip)//服务端 向 netHost 发送消息
        {
            if (netHost == null)
            {
                //Debug.Log("SendChatMessageToClient：netHost为空");
                return;
            }


            if (netHost == NetGame.instance.local)//包括服务端和客户端
            {
                ChatRecordContext.MarkNextPrintedLine(recordKind);
                NetChat.Print(name);
                return;
            }
            NetStream netStream = NetGame.BeginMessage(NetMsgId.Chat);
            try
            {
                string msg = "";
                netStream.WriteNetId(netHost.hostId);
                netStream.Write(name);
                netStream.Write(msg);
                if (NetGame.isServer)
                {
                    NetGame.instance.SendReliable(netHost, netStream);
                }
            }
            finally
            {
                if (netStream != null)
                {
                    netStream = netStream.Release();
                }
            }
        }

        private static string SuiJiLiangSe(int liangdu = 50)
        {
            // 生成随机红、绿、蓝三原色分量
            int red;
            int green;
            int blue;
            double brightnessThreshold = Convert.ToDouble(liangdu) / 100;
            double brightness;
            do
            {
                red = _random.Next(0, 256);
                green = _random.Next(0, 256);
                blue = _random.Next(0, 256);

                // 计算亮度
                brightness = (red * 0.3 + green * 0.59 + blue * 0.11) / 255;
            } while (brightness <= brightnessThreshold);

            return "#" + red.ToString("X2") + green.ToString("X2") + blue.ToString("X2");
        }
        private static int GetColorStep(int textLength)
        {
            // 这里仅做演示，实际应根据颜色转换算法和文本长度计算合理的步长
            return textLength - 1;
        }

        public static Color32 Hex_Color32(string hex)
        {
            try
            {
                hex = hex.Replace("#", "");

                byte r = byte.Parse(hex.Substring(0, 2), System.Globalization.NumberStyles.HexNumber);
                byte g = byte.Parse(hex.Substring(2, 2), System.Globalization.NumberStyles.HexNumber);
                byte b = byte.Parse(hex.Substring(4, 2), System.Globalization.NumberStyles.HexNumber);
                byte a = 255; // 默认全透明
                              //if (hex.Length == 8) a = byte.Parse(hex.Substring(6, 2), System.Globalization.NumberStyles.HexNumber);
                return new Color32(r, g, b, a);
            }
            catch
            {
                return new Color32(0xFF, 0xFF, 0xFF, 0xFF);
            }

        }

        // 将Color32对象转换为十六进制颜色字符串
        private static string Color32_Hex(Color32 color)
        {
            return "#" + color.r.ToString("X2") + color.g.ToString("X2") + color.b.ToString("X2") + color.a.ToString("X2");
        }
        private static string InterpolateColor(string startColorHex, string endColorHex, int position, int colorStep)
        {
            Color32 startColor = Hex_Color32(startColorHex);
            Color32 endColor = Hex_Color32(endColorHex);

            // 计算位置比例
            float ratio = (float)position / colorStep;

            // RGB空间的颜色插值
            byte r = (byte)Mathf.Lerp(startColor.r, endColor.r, ratio);
            byte g = (byte)Mathf.Lerp(startColor.g, endColor.g, ratio);
            byte b = (byte)Mathf.Lerp(startColor.b, endColor.b, ratio);

            // Alpha通道通常也可以进行插值，这里假设Alpha不变
            byte a = startColor.a; // 或者使用endColor.a

            // 创建并返回新的Color32对象
            return Color32_Hex(new Color32(r, g, b, a));
        }
        private static int InterpolateSize(int startSize, int endSize, int position, int colorStep)
        {
            // 计算位置比例
            float ratio = (float)position / colorStep;
            int ret = (int)Mathf.Lerp(startSize, endSize, ratio);
            // 创建并返回新的Color32对象
            return ret;
        }
        private static string SetTxtYanSe(string text, string Color)
        {
            // 新增检查：如果text是null或空字符串，直接返回空字符串
            if (string.IsNullOrEmpty(text))
            {
                return string.Empty;
            }
            StringBuilder sb = new StringBuilder();
            sb.Append($"<color={Color}>{text}</color>");
            return sb.ToString();
        }

        private static string SetTxtSize(string text, int size)
        {
            // 新增检查：如果text是null或空字符串，直接返回空字符串
            if (string.IsNullOrEmpty(text))
            {
                return string.Empty;
            }
            StringBuilder sb = new StringBuilder();
            sb.Append($"<size={size}>{text}</size>");
            return sb.ToString();
        }

        internal static string SetDaXiaoYanSe(string str, int daxiaoID, int yanseID, bool mingzi = true)
        {
            //int size0 =-1 ;
            int size1 = -1;
            int size2 = -1;
            //string yanse0="#FFFFFF";
            string yanse1 = "#FFFFFF";
            string yanse2 = "#FFFFFF";
            int liangdu = 50;

            string retStr = "";

            // 新增检查：如果text是null或空字符串，直接返回空字符串
            if (string.IsNullOrEmpty(str))
            {
                return string.Empty;
            }
            switch (daxiaoID)
            {
                case 0://大小固定
                    size1 = mingzi ? UI_SheZhi.MingZiDaXiao : UI_SheZhi.FaYanDaXiao;
                    switch (yanseID)
                    {
                        case 0:
                            yanse1 = mingzi ? UI_SheZhi.MingZiYanSe : UI_SheZhi.FaYanYanSe;
                            break;
                        case 1:
                            yanse1 = mingzi ? UI_SheZhi.MingZiJianBianYanSe1 : UI_SheZhi.FaYanJianBianYanSe1;
                            yanse2 = mingzi ? UI_SheZhi.MingZiJianBianYanSe2 : UI_SheZhi.FaYanJianBianYanSe2;
                            break;
                        case 2:
                            yanse1 = mingzi ? UI_SheZhi.MingZiTiaoYueYanSe1 : UI_SheZhi.FaYanTiaoYueYanSe1;
                            yanse2 = mingzi ? UI_SheZhi.MingZiTiaoYueYanSe2 : UI_SheZhi.FaYanTiaoYueYanSe2;
                            break;
                        case 3:
                            liangdu = mingzi ? UI_SheZhi.MingZiSuiJiYanSeLiangDu : UI_SheZhi.FaYanSuiJiYanSeLiangDu;
                            break;
                    }
                    break;
                case 1://大小渐变
                    size1 = mingzi ? UI_SheZhi.MingZiJianBianDaXiao1 : UI_SheZhi.FaYanJianBianDaXiao1;
                    size2 = mingzi ? UI_SheZhi.MingZiJianBianDaXiao2 : UI_SheZhi.FaYanJianBianDaXiao2;
                    switch (yanseID)
                    {
                        case 0:
                            yanse1 = mingzi ? UI_SheZhi.MingZiYanSe : UI_SheZhi.FaYanYanSe;
                            break;
                        case 1:
                            yanse1 = mingzi ? UI_SheZhi.MingZiJianBianYanSe1 : UI_SheZhi.FaYanJianBianYanSe1;
                            yanse2 = mingzi ? UI_SheZhi.MingZiJianBianYanSe2 : UI_SheZhi.FaYanJianBianYanSe2;
                            break;
                        case 2:
                            yanse1 = mingzi ? UI_SheZhi.MingZiTiaoYueYanSe1 : UI_SheZhi.FaYanTiaoYueYanSe1;
                            yanse2 = mingzi ? UI_SheZhi.MingZiTiaoYueYanSe2 : UI_SheZhi.FaYanTiaoYueYanSe2;
                            break;
                        case 3:
                            liangdu = mingzi ? UI_SheZhi.MingZiSuiJiYanSeLiangDu : UI_SheZhi.FaYanSuiJiYanSeLiangDu;
                            break;
                    }
                    break;
                case 2://大小跳跃
                    size1 = mingzi ? UI_SheZhi.MingZiTiaoYueDaXiao1 : UI_SheZhi.FaYanTiaoYueDaXiao1;
                    size2 = mingzi ? UI_SheZhi.MingZiTiaoYueDaXiao2 : UI_SheZhi.FaYanTiaoYueDaXiao2;
                    switch (yanseID)
                    {
                        case 0:
                            yanse1 = mingzi ? UI_SheZhi.MingZiYanSe : UI_SheZhi.FaYanYanSe;
                            break;
                        case 1:
                            yanse1 = mingzi ? UI_SheZhi.MingZiJianBianYanSe1 : UI_SheZhi.FaYanJianBianYanSe1;
                            yanse2 = mingzi ? UI_SheZhi.MingZiJianBianYanSe2 : UI_SheZhi.FaYanJianBianYanSe2;
                            break;
                        case 2:
                            yanse1 = mingzi ? UI_SheZhi.MingZiTiaoYueYanSe1 : UI_SheZhi.FaYanTiaoYueYanSe1;
                            yanse2 = mingzi ? UI_SheZhi.MingZiTiaoYueYanSe2 : UI_SheZhi.FaYanTiaoYueYanSe2;
                            break;
                        case 3:
                            liangdu = mingzi ? UI_SheZhi.MingZiSuiJiYanSeLiangDu : UI_SheZhi.FaYanSuiJiYanSeLiangDu;
                            break;
                    }
                    break;
                case 3://大小随机
                    size1 = mingzi ? UI_SheZhi.MingZiSuiJiDaXiao1 : UI_SheZhi.FaYanSuiJiDaXiao1;
                    size2 = mingzi ? UI_SheZhi.MingZiSuiJiDaXiao2 : UI_SheZhi.FaYanSuiJiDaXiao2;
                    switch (yanseID)
                    {
                        case 0:
                            yanse1 = mingzi ? UI_SheZhi.MingZiYanSe : UI_SheZhi.FaYanYanSe;
                            break;
                        case 1:
                            yanse1 = mingzi ? UI_SheZhi.MingZiJianBianYanSe1 : UI_SheZhi.FaYanJianBianYanSe1;
                            yanse2 = mingzi ? UI_SheZhi.MingZiJianBianYanSe2 : UI_SheZhi.FaYanJianBianYanSe2;
                            break;
                        case 2:
                            yanse1 = mingzi ? UI_SheZhi.MingZiTiaoYueYanSe1 : UI_SheZhi.FaYanTiaoYueYanSe1;
                            yanse2 = mingzi ? UI_SheZhi.MingZiTiaoYueYanSe2 : UI_SheZhi.FaYanTiaoYueYanSe2;
                            break;
                        case 3:
                            liangdu = mingzi ? UI_SheZhi.MingZiSuiJiYanSeLiangDu : UI_SheZhi.FaYanSuiJiYanSeLiangDu;
                            break;
                    }
                    break;
            }

            var elements = Emoji.EmojiUnicode.TextElements(str);
            if (elements.Count <= 1)
            {
                // 单字符：颜色/大小渐变应取中值而不是使用起始色
                int daxiao;
                if (daxiaoID == 3)
                {
                    daxiao = _random.Next(size1, size2 + 1);
                }
                else if (daxiaoID == 1)
                {
                    // 大小渐变：取中间值
                    daxiao = (size1 + size2) / 2;
                }
                else
                {
                    daxiao = size1;
                }

                string yanse;
                if (yanseID == 1)
                {
                    // 颜色渐变：取中间颜色（t=0.5）
                    var gradient = mingzi ? UI_SheZhi.MingZiSeed.gradient : UI_SheZhi.FaYanSeed.gradient;
                    Color color = gradient.Evaluate(0.5f);
                    yanse = $"#{ColorUtility.ToHtmlStringRGB(color)}";
                }
                else if (yanseID == 2)
                {
                    // 跳跃颜色，单字符用第一色
                    yanse = yanse1;
                }
                else if (yanseID == 3)
                {
                    // 随机颜色
                    yanse = SuiJiLiangSe(liangdu);
                }
                else
                {
                    // 固定颜色
                    yanse = yanse1;
                }

                retStr = $"<size={daxiao}><color={yanse}>{str}</color></size>";
            }
            else
            {
                if (daxiaoID == 0)
                {
                    if (yanseID == 0)
                    {
                        retStr = $"<color={yanse1}>{str}</color>";
                    }
                    else
                    {
                        int Length = elements.Count;
                        int colorStep = GetColorStep(Length);
                        for (int i = 0; i < Length; i++)
                        {
                            string currentColor = "#FFFFFF";
                            if (yanseID == 1)
                            {
                                float t = Length == 1 ? 0.5f : i / (float)(Length - 1); // 单字符时使用中间颜色，避免除零
                                Color color = Color.white;
                                if (mingzi)
                                {
                                    color = UI_SheZhi.MingZiSeed.gradient.Evaluate(t);
                                }
                                else
                                {
                                    color = UI_SheZhi.FaYanSeed.gradient.Evaluate(t);
                                }
                                currentColor = $"#{ColorUtility.ToHtmlStringRGB(color)}";
                            }
                            else if (yanseID == 2)
                            {
                                currentColor = i % 2 == 0 ? yanse1 : yanse2;
                            }
                            else if (yanseID == 3)
                            {
                                currentColor = SuiJiLiangSe(liangdu);
                            }
                            retStr = retStr + $"<color={currentColor}>{elements[i]}</color>";
                            //Debug.Log(retStr);
                        }
                    }
                    retStr = $"<size={size1}>{retStr}</size>";
                    //Debug.Log ("最终" + retStr);
                }
                else
                {
                    if (yanseID == 0)
                    {
                        int Length = elements.Count;
                        int colorStep = GetColorStep(Length);
                        for (int i = 0; i < Length; i++)
                        {
                            int currentSize = 0;
                            if (daxiaoID == 1)
                            {
                                currentSize = InterpolateSize(size1, size2, i, colorStep);
                            }
                            else if (daxiaoID == 2)
                            {
                                currentSize = i % 2 == 0 ? size1 : size2;
                            }
                            else if (daxiaoID == 3)
                            {
                                currentSize = _random.Next(size1, size2 + 1);
                            }
                            retStr = retStr + $"<size={currentSize}>{elements[i]}</size>";
                        }
                        retStr = $"<color={yanse1}>{retStr}</color>";
                    }
                    else
                    {
                        int Length = elements.Count;
                        int colorStep = GetColorStep(Length);
                        for (int i = 0; i < Length; i++)
                        {
                            int currentSize = 0;

                            if (daxiaoID == 1)
                            {
                                currentSize = InterpolateSize(size1, size2, i, colorStep);
                            }
                            else if (daxiaoID == 2)
                            {
                                currentSize = i % 2 == 0 ? size1 : size2;
                            }
                            else if (daxiaoID == 3)
                            {
                                currentSize = _random.Next(size1, size2 + 1);
                            }
                            string currentColor = "#FFFFFF";
                            if (yanseID == 1)
                            {
                                float t = Length == 1 ? 0.5f : i / (float)(Length - 1); // 单字符时使用中间颜色，避免除零
                                Color color = Color.white;
                                if (mingzi)
                                {
                                    color = UI_SheZhi.MingZiSeed.gradient.Evaluate(t);
                                }
                                else
                                {
                                    color = UI_SheZhi.FaYanSeed.gradient.Evaluate(t);
                                }
                                currentColor = $"#{ColorUtility.ToHtmlStringRGB(color)}";
                            }
                            else if (yanseID == 2)
                            {
                                currentColor = i % 2 == 0 ? yanse1 : yanse2;
                            }
                            else if (yanseID == 3)
                            {
                                currentColor = SuiJiLiangSe(liangdu);
                            }
                            retStr = retStr + $"<size={currentSize}><color={currentColor}>{elements[i]}</color></size>";
                        }
                    }
                }
            }
            return retStr;

        }

        private static string SetTxtCuTi(string text)
        {
            // 新增检查：如果text是null或空字符串，直接返回空字符串
            if (string.IsNullOrEmpty(text))
            {
                return string.Empty;
            }
            StringBuilder sb = new StringBuilder();
            sb.Append($"<b>{text}</b>");
            return sb.ToString();
        }
        private static string SetTxtXieTi(string text)
        {
            // 新增检查：如果text是null或空字符串，直接返回空字符串
            if (string.IsNullOrEmpty(text))
            {
                return string.Empty;
            }
            StringBuilder sb = new StringBuilder();
            sb.Append($"<i>{text}</i>");
            return sb.ToString();
        }

    }

}
