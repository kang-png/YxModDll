using HarmonyLib;
using UnityEngine;
using YxModDll.Mod;

namespace YxModDll.Patches
{
    [HarmonyPatch(typeof(FreeRoamCam), "Update")]
    public static class Patcher_FreeRoamCam
    {
        private const float NormalMoveSpeed = 10f;
        private const float FastMoveSpeed = 60f;
        private const float AltSlowMultiplier = 0.33f;
        private const float AltSlowTransitionSpeed = 10f;

        private static float currentAltSlowMultiplier = 1f;

        private struct FreeRoamUpdateState
        {
            public bool wasActive;
            public Quaternion rotation;
            public float zoomTarget;
        }

        [HarmonyPrefix]
        [HarmonyPriority(Priority.High)]
        private static bool Prefix(FreeRoamCam __instance, ref FreeRoamUpdateState __state)
        {
            if (MiniMap.IsWorldMapOpen || HotKeyEditor.BlockGameplayInput) return false;
            __state.wasActive = FreeRoamCam.allowFreeRoam;
            if (__state.wasActive)
            {
                __state.rotation = __instance.transform.rotation;
                if (MenuCameraEffects.instance != null && MenuCameraEffects.instance.zoom != null)
                {
                    __state.zoomTarget = MenuCameraEffects.instance.zoom.to;
                }
            }

            return !YxMod.IsHideAndSeek;
        }

        [HarmonyPostfix]
        private static void Postfix(FreeRoamCam __instance, FreeRoamUpdateState __state)
        {
            if (MiniMap.IsWorldMapOpen || YxMod.IsHideAndSeek || !__state.wasActive || !FreeRoamCam.allowFreeRoam)
            {
                currentAltSlowMultiplier = 1f;
                return;
            }

            RestoreBracketZoom(__state.zoomTarget);
            ReplaceFreeRoamMovement(__instance, __state.rotation);
        }

        private static void RestoreBracketZoom(float zoomTarget)
        {
            if (MenuCameraEffects.instance == null || MenuCameraEffects.instance.zoom == null)
                return;

            if (Game.GetKey(KeyCode.LeftBracket) || Game.GetKey(KeyCode.RightBracket))
            {
                MenuCameraEffects.instance.zoom.to = zoomTarget;
            }
        }

        private static void ReplaceFreeRoamMovement(FreeRoamCam freeRoamCam, Quaternion originalRotation)
        {
            float deltaTime = Time.unscaledDeltaTime;
            if (deltaTime <= 0f)
                return;

            bool shiftHeld = Game.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            float originalSpeed = shiftHeld ? 1f : 10f;
            Vector3 originalInput = GetOriginalMovementInput(originalRotation);

            // 先抵消原版 Update 已经应用的位移，再按增强后的键位和速度重算。
            freeRoamCam.transform.position -= originalInput * originalSpeed * deltaTime;

            float wantedAltMultiplier = (Game.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt))
                ? AltSlowMultiplier
                : 1f;
            currentAltSlowMultiplier = Mathf.Lerp(
                currentAltSlowMultiplier,
                wantedAltMultiplier,
                Mathf.Clamp01(deltaTime * AltSlowTransitionSpeed));

            float moveSpeed = (shiftHeld ? FastMoveSpeed : NormalMoveSpeed) * currentAltSlowMultiplier;
            Vector3 enhancedInput = GetEnhancedMovementInput(originalRotation);
            freeRoamCam.transform.position += enhancedInput * moveSpeed * deltaTime;
        }

        private static Vector3 GetOriginalMovementInput(Quaternion rotation)
        {
            Vector3 forward = rotation * Vector3.forward;
            Vector3 right = rotation * Vector3.right;
            Vector3 up = rotation * Vector3.up;
            Vector3 input = Vector3.zero;

            if (Game.GetKey(KeyCode.W)) input += forward;
            if (Game.GetKey(KeyCode.S)) input -= forward;
            if (Game.GetKey(KeyCode.A)) input -= right;
            if (Game.GetKey(KeyCode.D)) input += right;
            if (Game.GetKey(KeyCode.Q)) input += up;
            if (Game.GetKey(KeyCode.Z)) input -= up;
            return input;
        }

        private static Vector3 GetEnhancedMovementInput(Quaternion rotation)
        {
            Vector3 forward = rotation * Vector3.forward;
            Vector3 right = rotation * Vector3.right;
            Vector3 up = rotation * Vector3.up;
            Vector3 input = Vector3.zero;

            if (Game.GetKey(KeyCode.W)) input += forward;
            if (Game.GetKey(KeyCode.S)) input -= forward;
            if (Game.GetKey(KeyCode.A)) input -= right;
            if (Game.GetKey(KeyCode.D)) input += right;
            if (Game.GetKey(KeyCode.Q) || Game.GetKey(KeyCode.Space)) input += up;
            if (Game.GetKey(KeyCode.Z) || Game.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl)) input -= up;
            return input;
        }
    }
}
