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
        public static void Postfix()
        {
            UI_WuTi.isInitialized = false; // 标记UI未初始化，等待第一次刷新时获取物体列表
            UI_WuTi.RefreshMovableObjects();
        }
    }
}
