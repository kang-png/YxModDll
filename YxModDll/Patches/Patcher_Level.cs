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
        [HarmonyPostfix]
        [HarmonyPriority(Priority.High)]
        public static void Postfix(Level __instance)
        {
            UI_WuTi.OnLevelChanged();
        }
    }
}
