using HarmonyLib;
using Multiplayer;
using YxModDll.Mod.Emoji;

namespace YxModDll.Patches
{
    [HarmonyPatch(typeof(NetChat), nameof(NetChat.OnReceive), new[] { typeof(uint), typeof(string), typeof(string) })]
    public static class Patcher_NetChatEmoji_OnReceive
    {
        [HarmonyPrefix]
        public static bool Prefix(uint clientId, string nick, string msg)
        {
            if (HookNetChat.instance == null)
            {
                return true;
            }

            HookNetChat.OnReceive(clientId, nick, msg);
            return false;
        }
    }

    [HarmonyPatch(typeof(NetChat), nameof(NetChat.Print), new[] { typeof(string) })]
    public static class Patcher_NetChatEmoji_Print
    {
        [HarmonyPostfix]
        public static void Postfix(string __0)
        {
            if (HookNetChat.instance != null)
            {
                HookNetChat.Print(__0);
            }
        }
    }
}
