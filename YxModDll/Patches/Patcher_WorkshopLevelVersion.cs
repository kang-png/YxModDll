using HarmonyLib;
using Multiplayer;
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using UnityEngine;
using YxModDll.Mod;

namespace YxModDll.Patches
{
    [HarmonyPatch(typeof(App), "LevelLoadedClient")]
    [Obfuscation(Exclude = true, Feature = "renaming,hidemethods", ApplyToMembers = true)]
    internal static class Patcher_WorkshopLevelVersion
    {
        [HarmonyTranspiler]
        internal static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = new List<CodeInstruction>(instructions);
            var loadedHash = AccessTools.Field(typeof(App), "loadedHash");
            var serverHash = AccessTools.Field(typeof(App), "serverLoadedHash");
            for (int i = 3; i < code.Count; i++)
            {
                var branch = code[i];
                if ((branch.opcode != OpCodes.Bne_Un && branch.opcode != OpCodes.Bne_Un_S)
                    || !code[i - 1].LoadsField(serverHash) || !code[i - 3].LoadsField(loadedHash))
                    continue;

                // Keep the original lock, level-ID check, success path and failure handling.
                var compare = new CodeInstruction(OpCodes.Call,
                    AccessTools.Method(typeof(Patcher_WorkshopLevelVersion), nameof(LevelHashesMatch)));
                compare.MoveLabelsFrom(branch).MoveBlocksFrom(branch);
                branch.opcode = OpCodes.Brfalse;
                code.Insert(i, compare);
                return code;
            }
            throw new InvalidOperationException("未找到 App.LevelLoadedClient 的地图版本校验。");
        }

        internal static bool LevelHashesMatch(uint loadedHash, uint serverHash)
        {
            if (loadedHash == serverHash) return true;
            if (!UI_SheZhi.allowWorkshopVersionMismatch || !NetGame.isClient || NetGame.instance == null
                || loadedHash == 0 || serverHash == 0 || loadedHash == 57005 || serverHash == 57005)
                return false;

            var source = NetGame.instance.currentLevelType;
            if (source != WorkshopItemSource.Subscription && source != WorkshopItemSource.LocalWorkshop)
                return false;

            Debug.LogWarning("[YxMod] 已允许工坊地图版本不一致时尝试进入。Server hash: "
                + serverHash + ". Client hash: " + loadedHash + "。地图机关、物体或检查点可能不同步。");
            return true;
        }
    }
}
