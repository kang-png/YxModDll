using HarmonyLib;
using Multiplayer;
using YxModDll.Mod;

namespace YxModDll.Patches
{
    [HarmonyPatch(typeof(NetChat), nameof(NetChat.OnReceive), new[] { typeof(uint), typeof(string), typeof(string) })]
    public static class Patcher_NetChatHistory_OnReceive
    {
        [HarmonyPostfix]
        public static void Postfix(uint clientId, string nick, string msg)
        {
            ChatRecordManager.RecordChatLine(clientId, nick, msg);
        }
    }

    [HarmonyPatch(typeof(NetChat), nameof(NetChat.Print), new[] { typeof(string) })]
    public static class Patcher_NetChatHistory_Print
    {
        [HarmonyPostfix]
        public static void Postfix(string __0)
        {
            ChatRecordManager.RecordPrintedLine(__0);
        }
    }
}
