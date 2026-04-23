using HarmonyLib;
using Multiplayer;
using Steamworks;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using YxModDll.Mod;

namespace YxModDll.Patches
{
    [HarmonyPatch(typeof(NetGame), nameof(NetGame.SendChatMessage))]
    public class Patcher_NetGameSendChatMessage : MonoBehaviour
    {
        [HarmonyPrefix]
        [HarmonyPriority(Priority.High)]
        public static bool Prefix(string msg)
        {
            if (Options.parental != 0)
            {
                return false;
            }
            string friendPersonaName = SteamFriends.GetFriendPersonaName(SteamUser.GetSteamID());
            string friendPersonaName1 = friendPersonaName;
            if (YxMod.YxModServer)
            {
                string stage = ChatLevel.GetCurrentStageByTime(YxMod.startTime);
                friendPersonaName1 = $"{(msg != null ? stage : "")}{friendPersonaName1}";
            }
            NetChat.OnReceive(NetGame.instance.local.hostId, friendPersonaName1, msg);
            NetStream netStream = NetGame.BeginMessage(NetMsgId.Chat);
            try
            {
                netStream.WriteNetId(NetGame.instance.local.hostId);
                netStream.Write(friendPersonaName);
                netStream.Write(msg);
                if (NetGame.isServer || NetGame.isServer)
                {
                    for (int i = 0; i < NetGame.instance.readyclients.Count; i++)
                    {
                        NetGame.instance.SendReliable(NetGame.instance.readyclients[i], netStream);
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
            return false;
        }
    }
}
