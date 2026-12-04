using Multiplayer;
using System;
using HarmonyLib;
using UnityEngine;
using YxModDll.Mod;
using YxModDll.Mod.Features;
using YxModDll.Mod.Emoji;
using YxModDll.Patches;
using static NameTag;

namespace YxModDll.Patches
{
    public class Patcher_NameTag : MonoBehaviour
    {
        private static readonly AccessTools.FieldRef<NameTag, bool> forceShowRef = AccessTools.FieldRefAccess<NameTag, bool>("forceShow");
        private static readonly AccessTools.FieldRef<NameTag, float> waitTimeRef = AccessTools.FieldRefAccess<NameTag, float>("currentWaitTime");
        private static readonly AccessTools.FieldRef<NameTag, NetPlayer> playerRef = AccessTools.FieldRefAccess<NameTag, NetPlayer>("player");
        private static readonly AccessTools.FieldRef<bool> previousRenderStateRef = AccessTools.StaticFieldRefAccess<bool>(AccessTools.Field(typeof(NameTag), "previousRenderState"));
        private static readonly AccessTools.FieldRef<NameTagActivatedCallBack> nameTagCallbackRef = AccessTools.StaticFieldRefAccess<NameTagActivatedCallBack>(AccessTools.Field(typeof(NameTag), "nameTagCallback"));
        private static readonly AccessTools.FieldRef<NameTag, Renderer> rendererBGRef = AccessTools.FieldRefAccess<NameTag, Renderer>("rendererBG");
        private static readonly AccessTools.FieldRef<NameTag, Renderer> rendererTextRef = AccessTools.FieldRefAccess<NameTag, Renderer>("rendererText");




        private void Awake()
        {
            EmojiNameTags.Install();
            NameTagDepth.Install();


            Patcher2.MethodPatch(typeof(NameTag), "Update", null, typeof(Patcher_NameTag), "NameTag_Update", new Type[] { typeof(NameTag) });

        }


        private void OnApplicationQuit() { EmojiNameTags.Release(); }

        internal static bool ViewNamesPressed => (Options.controllerBindings?.ViewPlayerNames.IsPressed ?? false)
            || (Options.keyboardBindings?.ViewPlayerNames.IsPressed ?? false);
        internal const float NameDisplaySeconds = 5f;

        public static void NameTag_Update(NameTag instance)
        {
            ref bool forceShow = ref forceShowRef(instance);
            ref float currentWaitTime = ref waitTimeRef(instance);
            var player = playerRef(instance);
            if (YxMod.IsHideAndSeek)
            {
                EnableRenderers(instance, enable: false);
                return;
            }
            if (UI_SheZhi.xianshimingzi)/////修改
            {
                try
                {
                    if (!player.isLocalPlayer && MenuSystem.instance.activeMenu == null)
                    {
                        forceShow = true;
                        currentWaitTime = 5f;

                        EnableRenderers(instance, enable: true);
                    }
                }
                catch { }
                //return;
            }
            if (currentWaitTime > 0f)
            {
                currentWaitTime -= Time.deltaTime;
                if (player.isLocalPlayer)
                {
                    instance.transform.forward = FeatureManager.MainCamera.transform.forward;
                    //instance.textMesh.transform.localScale = Vector3.one * 1.2f;
                    Transform humanTransform = player?.human?.ragdoll?.transform;
                    Camera camera = FeatureManager.MainCamera;
                    if (humanTransform != null && camera != null)
                    {
                        float distance = Vector3.Distance(humanTransform.position, camera.transform.position);
                        float fovRadians = camera.fieldOfView * 0.5f * Mathf.Deg2Rad;
                        float scaleBase = Mathf.Tan(fovRadians);
                        float scale = distance * scaleBase * Mathf.Lerp(instance.maxScale, instance.minScale, distance / instance.maxScaleDistance);
                        instance.transform.localScale = Vector3.one * scale;
                    }

                }
                if (currentWaitTime < 0f)
                {
                    EnableRenderers(instance, enable: false);
                }
            }
            else if (ShouldDisplay(instance) && ViewNamesPressed)
            {
                forceShow = true;
                currentWaitTime = NameDisplaySeconds;
                EnableRenderers(instance, enable: true);
            }
            else
            {
                forceShow = false;
            }
        }

        private static bool ShouldDisplay(NameTag instance)
        {
            //return !player.isLocalPlayer && MenuSystem.instance.activeMenu == null;
            return MenuSystem.instance.activeMenu == null;
        }
        private static void EnableRenderers(NameTag instance, bool enable)
        {
            var previousRenderState = previousRenderStateRef();
            var nameTagCallback = nameTagCallbackRef();
            var rendererBG = rendererBGRef(instance);
            var rendererText = rendererTextRef(instance);


            if (previousRenderState != enable)
            {
                //nameTagCallback(enable);
                nameTagCallback?.Invoke(enable);
                previousRenderState = enable;
                previousRenderStateRef() = previousRenderState;
            }
            rendererBG.enabled = enable;
            rendererText.enabled = enable;
        }
    }
}

