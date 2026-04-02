using HarmonyLib;
using Multiplayer;

namespace YxModDll.Mod
{
    /// <summary>
    /// 玩家生成后，按 SteamID 恢复记忆的客机权限。
    /// </summary>
    [HarmonyPatch(typeof(NetPlayer), nameof(NetPlayer.SpawnPlayer))]
    public static class KeJiQuanXianJoinPatch
    {
        [HarmonyPostfix]
        [HarmonyPriority(Priority.High)]
        public static void Postfix(ref NetPlayer __result, bool isLocal)
        {
            if (!NetGame.isServer || isLocal || __result == null || __result.human == null)
            {
                return;
            }

            if (KeJiQuanXianJiYi.ApplyRememberedPermission(__result.human))
            {
                string playerName = __result.human.player?.host != null ? __result.human.player.host.name : "玩家";
                string steamId = __result.human.player != null ? __result.human.player.skinUserId : string.Empty;
                UnityEngine.Debug.Log($"[客机权限记忆] 已自动恢复: {playerName} ({steamId})");
            }
        }
    }
}
