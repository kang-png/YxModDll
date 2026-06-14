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
    [HarmonyPatch(typeof(Level), "Awake")]
    public class Patcher_Level : MonoBehaviour
    {
        [HarmonyPrefix]
        [HarmonyPriority(Priority.First)]
        public static void Prefix(Level __instance)
        {
            WorkshopAudioRiskScanner.DisableMapVideoPlayersInLoadedLevel(__instance);
        }

        [HarmonyPostfix]
        [HarmonyPriority(Priority.High)]
        public static void Postfix(Level __instance)
        {
            WorkshopAudioRiskScanner.DisableBackgroundAudioInLoadedLevel(__instance);
            UI_WuTi.OnLevelChanged();
        }
    }
}
