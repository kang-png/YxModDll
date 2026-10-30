using HarmonyLib;
using HumanAPI;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using YxModDll.Mod;

namespace YxModDll.Patches
{
    [HarmonyPatch(typeof(Checkpoint), nameof(Checkpoint.OnTriggerEnter))]
    public class Patcher_Checkpoint : MonoBehaviour
    {
        private static readonly MethodInfo LevelObjectActiveGetter = AccessTools.PropertyGetter(typeof(LevelObject), "active");

        [HarmonyPrefix]
        [HarmonyPriority(Priority.High)]
        public static bool Prefix(Collider other, Checkpoint __instance)
        {
            if (!UI_GongNeng.cundangdian_KaiGuan)
            {
                return false;
            }

            if (__instance == null || other == null || !IsCheckpointActive(__instance) || other.tag != "Player")
            {
                return false;
            }

            Human componentInParent = other.GetComponentInParent<Human>();
            if (SessionMapPoints.IsTeleporting(componentInParent)) return false;
            if (UI_GongNeng.guoguantishi_KaiGuan && Game.instance.currentCheckpointNumber < __instance.number && componentInParent != null)
            {
                string playerName = componentInParent.player?.host?.name ?? componentInParent.name ?? "玩家";
                Chat.TiShi($"玩家 {playerName} 已保存第 {__instance.number + 1} 关。");
            }

            IGame game = Dependencies.Get<IGame>();
            if (game != null)
            {
                game.EnterCheckpoint(__instance.number, __instance.subObjective);
            }

            UI_HuanTu.OnCheckpointTriggeredForAutoMapChange(__instance, componentInParent);
            return false;
        }

        private static bool IsCheckpointActive(Checkpoint checkpoint)
        {
            try
            {
                if (LevelObjectActiveGetter != null)
                {
                    return (bool)LevelObjectActiveGetter.Invoke(checkpoint, null);
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[YxMod] Checkpoint active check failed: " + ex.Message);
            }

            return checkpoint.enabled && checkpoint.gameObject != null && checkpoint.gameObject.activeInHierarchy;
        }
    }

    // 所有自动保存入口（包括信号和物品交付检查点）最终汇入这里。
    [HarmonyPatch(typeof(Game), nameof(Game.EnterCheckpoint))]
    public static class Patcher_CheckpointSave
    {
        [HarmonyPrefix]
        public static bool Prefix()
        {
            return UI_GongNeng.cundangdian_KaiGuan;
        }
    }
}
