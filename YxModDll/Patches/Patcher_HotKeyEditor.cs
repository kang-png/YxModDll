using HarmonyLib;
using YxModDll.Mod;
using YxModDll.Mod.Features;

namespace YxModDll.Patches
{
    [HarmonyPatch(typeof(Game), "ShowPause")]
    internal static class HotKeyEditorPausePatch
    {
        [HarmonyPrefix]
        private static bool Prefix() => !HotKeyEditor.BlockGameplayInput && !ReplayMenu.BlockGameplayInput;
    }

    [HarmonyPatch(typeof(HumanControls), "ReadInput")]
    internal static class HotKeyEditorCharacterPatch
    {
        [HarmonyPostfix, HarmonyPriority(Priority.Last)]
        private static void Postfix(ref float walkForward, ref float walkRight, ref float cameraPitch, ref float cameraYaw,
            ref float leftExtend, ref float rightExtend, ref bool jump, ref bool playDead, ref bool shooting)
        {
            if (!HotKeyEditor.BlockGameplayInput) return;
            walkForward = walkRight = cameraPitch = cameraYaw = leftExtend = rightExtend = 0;
            jump = playDead = shooting = false;
        }
    }

    [HarmonyPatch(typeof(HumanControls), "ReadInput")]
    internal static class ReplayMenuCharacterPatch
    {
        [HarmonyPostfix, HarmonyPriority(Priority.Last)]
        private static void Postfix(HumanControls __instance, ref float walkForward, ref float walkRight,
            ref float cameraPitch, ref float cameraYaw, ref float leftExtend, ref float rightExtend,
            ref bool jump, ref bool playDead, ref bool shooting)
        {
            if (!ReplayMenu.BlockGameplayInput) return;
            walkForward = walkRight = 0;
            cameraPitch = __instance.cameraPitchAngle;
            cameraYaw = __instance.cameraYawAngle;
            leftExtend = __instance.leftExtend;
            rightExtend = __instance.rightExtend;
            jump = playDead = shooting = false;
        }
    }
}
