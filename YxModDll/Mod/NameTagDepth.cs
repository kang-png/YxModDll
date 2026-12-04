using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace YxModDll.Mod
{
    [Obfuscation(Exclude = true, Feature = "renaming,hidemethods", ApplyToMembers = true)]
    internal static class NameTagDepth
    {
        private static bool installed;
        internal static void Install()
        {
            if (installed) return;
            new Harmony("YxMod.NameTagDepth").Patch(AccessTools.Method(typeof(NameTag), "Start"),
                postfix: new HarmonyMethod(typeof(NameTagDepth), nameof(Apply)));
            installed = true;
            foreach (var tag in UnityEngine.Object.FindObjectsOfType<NameTag>()) Apply(tag);
        }

        internal static void Apply(NameTag __instance)
        {
            if (__instance == null || __instance.textMesh == null || __instance.textBG == null) return;
            if (__instance.GetComponent<StyledNameTag>() == null)
                __instance.gameObject.AddComponent<StyledNameTag>();
            Transform background = __instance.textBG.transform;
            if (background == __instance.textMesh.transform) return;
            Vector3 textPosition = __instance.textMesh.transform.position;
            if (background.parent != null) textPosition = background.parent.InverseTransformPoint(textPosition);
            Vector3 position = background.localPosition;
            // The billboard faces along the camera's forward axis: positive Z
            // puts the plate behind its text. Keep the original depth-writing
            // material so late transparent sky/water cannot erase the plate.
            float behindText = textPosition.z + .01f;
            if (position.z < behindText)
            {
                position.z = behindText;
                background.localPosition = position;
            }
        }
    }
}
