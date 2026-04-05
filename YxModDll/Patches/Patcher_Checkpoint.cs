using HarmonyLib;
using HumanAPI;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using YxModDll.Mod;

namespace YxModDll.Patches
{
    [HarmonyPatch(typeof(Checkpoint), nameof(Checkpoint.OnTriggerEnter))]
    public class Patcher_Checkpoint : MonoBehaviour
    {
        [HarmonyPrefix]
        [HarmonyPriority(Priority.High)]
        public static bool Prefix(Collider other, Checkpoint __instance)
        {
            if (UI_GongNeng.cundangdian_KaiGuan)
            {
                bool active = Traverse.Create(__instance).Field("active").GetValue<bool>();
                //Debug.Log($"Checkpoint triggered by {other.name}, active: {active}");
                if (!active && !(other.tag != "Player"))
                {
                    Human componentInParent = other.GetComponentInParent<Human>();
                    if (UI_GongNeng.guoguantishi_KaiGuan && Game.instance.currentCheckpointNumber < __instance.number && componentInParent != null)
                    {
                        Chat.TiShi($"玩家 {componentInParent.player.host.name} 已保存第 {__instance.number + 1} 关。");
                    }
                    Dependencies.Get<IGame>().EnterCheckpoint(__instance.number, __instance.subObjective);
                    UI_HuanTu.OnCheckpointTriggeredForAutoMapChange(__instance, componentInParent);
                }
                return false;
            }
            return false;
        }
    }
}
