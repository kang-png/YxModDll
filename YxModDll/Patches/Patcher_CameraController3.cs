using HarmonyLib;
using UnityEngine;
using YxModDll.Mod;

namespace YxModDll.Patches
{
    [HarmonyPatch(typeof(CameraController3), "LateUpdate")]
    public static class Patcher_CameraController3
    {
        [HarmonyPostfix]
        private static void Postfix(CameraController3 __instance)
        {
            if (!ViewModeController.IsFrontView(__instance) || __instance.transform == null)
            {
                return;
            }

            Transform cameraTransform = __instance.transform;
            float distance = Mathf.Max(0.1f, __instance.offset);
            Vector3 target = cameraTransform.position + cameraTransform.forward * distance;
            Vector3 frontPosition = target + cameraTransform.forward * distance;
            Vector3 lookDirection = target - frontPosition;

            cameraTransform.position = frontPosition;
            if (lookDirection.sqrMagnitude > 0.0001f)
            {
                cameraTransform.rotation = Quaternion.LookRotation(lookDirection.normalized, Vector3.up);
            }
        }
    }
}
