using HarmonyLib;
using Multiplayer;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using YxModDll.Patches;

namespace YxModDll.Mod
{
    [HarmonyPatch(typeof(NetPlayer), nameof(NetPlayer.SpawnPlayer))]
    public class WhitelistJoinPatch
    {
        [HarmonyPostfix]
        [HarmonyPriority(Priority.High)]
        public static void Postfix(ref NetPlayer __result)
        {
            try
            {
                if (!NetGame.isServer) return;

                string playerName = __result.human.player.host != null ? __result.human.player.host.name : "玩家";
                string connectionId = __result.human.player.host?.connection?.ToString() ?? string.Empty;

                // 检查是否在白名单中
                if (BaiMingDan.ShouldBlockPlayerJoin(__result.human.player.skinUserId, playerName))
                {
                    if (__result.human.player.host != null)
                    {
                        BaiMingDan.AddAllQuanXian(__result.human);
                        __result.human.GetExt().isBaiMingDan = true;

                        if (Chat.IsDeveloper(__result.skinUserId))
                        {
                            Chat.TiShi($"欢迎开发者 {playerName}，已获得管理员权限", TiShiMsgId.XiTongTiShi);
                        }
                        else
                        {
                            Chat.TiShi($"欢迎白名单玩家 {playerName}，已获得房主级权限", TiShiMsgId.XiTongTiShi);
                        }
                        Chat.SendYxModMsgServer(__result.human.player.host, Chat.YxModMsgStr("baimingdan"), "1");
                    }
                }
            }
            catch (Exception ex)
            {
                // 记录异常，但不影响正常流程
                UnityEngine.Debug.LogError($"[白名单] 拦截异常: {ex.Message}\n{ex.StackTrace}");
            }

        }
    }
}
