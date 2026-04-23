using HarmonyLib;
using Multiplayer;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using YxModDll.Mod;

namespace YxModDll.Patches
{
    [HarmonyPatch(typeof(NetGame), nameof(NetGame.OnHelo))]
    public class Patcher_NetGameOnHelo : MonoBehaviour
    {
        [HarmonyPostfix]
        [HarmonyPriority(Priority.High)]
        public static void Postfix()
        {
            YxMod.startTime = DateTime.Now;
        }
    }
}
