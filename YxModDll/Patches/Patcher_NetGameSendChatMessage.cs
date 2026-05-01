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
            Chat.SendPlainChatMessage(msg, ChatRecordEntryKind.PlayerChat);
            return false;
        }
    }
}
