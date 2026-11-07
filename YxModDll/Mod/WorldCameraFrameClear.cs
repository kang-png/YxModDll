using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;

namespace YxModDll.Mod
{
    // Skybox clear mode only clears depth. Initialize color before scene geometry
    // so incomplete/transparent backgrounds cannot retain an earlier frame.
    [DisallowMultipleComponent]
    internal sealed class WorldCameraFrameClear : MonoBehaviour
    {
        private Camera viewCamera;
        private CommandBuffer clear;
        private CameraEvent renderEvent;
        private Color background;

        internal static void Prepare(GameCamera gameCamera)
        {
            var component = gameCamera.GetComponent<WorldCameraFrameClear>();
            if (component == null) component = gameCamera.gameObject.AddComponent<WorldCameraFrameClear>();
            component.Refresh();
        }

        private void Refresh()
        {
            if (viewCamera == null) viewCamera = GetComponent<Camera>();
            // A target clear covers the whole buffer; partial viewports must
            // retain the game's split-screen/compositing behavior.
            if (viewCamera.rect != new Rect(0f, 0f, 1f, 1f))
            {
                ReleaseClear();
                return;
            }
            CameraEvent stage = viewCamera.actualRenderingPath == RenderingPath.DeferredShading
                ? CameraEvent.BeforeGBuffer : CameraEvent.BeforeForwardOpaque;
            Color color = viewCamera.backgroundColor;
            color.a = 1f;
            if (clear != null && renderEvent == stage && background == color) return;

            if (clear == null) clear = new CommandBuffer { name = "YxMod world frame color clear" };
            else viewCamera.RemoveCommandBuffer(renderEvent, clear);
            clear.Clear();
            clear.SetRenderTarget(BuiltinRenderTextureType.CameraTarget);
            clear.ClearRenderTarget(false, true, color);
            renderEvent = stage;
            background = color;
            viewCamera.AddCommandBuffer(renderEvent, clear);
        }

        private void OnDisable() => ReleaseClear();

        private void ReleaseClear()
        {
            if (clear == null) return;
            if (viewCamera != null) viewCamera.RemoveCommandBuffer(renderEvent, clear);
            clear.Release();
            clear = null;
        }
    }

    [HarmonyPatch(typeof(GameCamera), "OnPreCull")]
    internal static class WorldCameraFrameClearPatches
    {
        [HarmonyPostfix]
        private static void Prepare(GameCamera __instance) => WorldCameraFrameClear.Prepare(__instance);
    }
}
