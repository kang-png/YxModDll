using HarmonyLib;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using YxModDll.Mod;

namespace YxModDll.Patches
{
    [HarmonyPatch(typeof(FreeRoamCam), "Update")]
    public class Patcher_FreeRoamCam : MonoBehaviour
    {
        [HarmonyPrefix]
        [HarmonyPriority(Priority.High)]
        public static bool Prefix()
        {
            if (YxMod.IsHideAndSeek || SpectatorMode.IsActive)
            {
                return false;
            }
            return true;
        }
    }
}
