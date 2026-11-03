using System;
using HarmonyLib;
using HumanAPI;
using Multiplayer;
using UnityEngine;
using YxModDll.Mod.Features;

namespace YxModDll.Mod
{
    // 独立的物体接管模式，不复用物品射线控制或 F8 自由相机的状态。
    internal sealed class ObjectCameraFollow : MonoBehaviour
    {
        internal static bool IsActive { get; private set; }
        internal static string TargetName => body != null ? body.name : "";

        private const float MoveSpeed = 7.5f;
        private const float VerticalSpeed = 2.5f;
        private const float CameraHeight = 1.3f;
        private static Human owner;
        private static Level level;
        private static Rigidbody body;
        private static CameraController3 controller;
        private static Camera camera;
        private static bool wasKinematic, wasUseGravity, wasDetectCollisions;
        private static Vector3 cameraLocalPosition;
        private static Quaternion cameraLocalRotation;

        internal const string Usage = "WASD 移动物体，空格上升，Ctrl 下降，鼠标转向；打开物体列表可退出或切换物体。";

        internal static bool IsControlling(Rigidbody target) => IsActive && body == target;

        internal static void ToggleFromUI(Rigidbody target)
        {
            if (IsControlling(target))
            {
                StopFollow();
                return;
            }
            Human local = Human.Localplayer;
            if (!CanUseWorld() || !CanControl(target) || local == null || local.player == null)
            {
                Chat.TiShi("仅房主/单人可镜头控制可移动物体，无法接管玩家或固定机关。");
                return;
            }
            if (UI_CaiDan.hasSelectedObject)
            {
                Chat.TiShi(local.player.host, "请先松开右键，结束物品控制，再接管物体镜头。");
                return;
            }
            StopFollow();
            if (TryStartFollow(local, target))
            {
                UI_CaiDan.JiXu();
                Chat.TiShi(local.player.host, "正在镜头控制：" + target.name + "。" + Usage);
            }
        }

        private void Start() => HotKey.EnsureLoaded();
        private void Update() => Tick();
        private void OnDisable() => StopFollow();
        private void OnDestroy() => StopFollow();
        private void OnApplicationFocus(bool focused) { if (!focused) StopFollow(); }

        private static bool CanUseWorld()
        {
            return (NetGame.isServer || NetGame.isLocal) && Game.currentLevel != null
                && !FreeRoamCam.allowFreeRoam && !MiniMap.IsWorldMapOpen;
        }

        private static bool InputBlocked()
        {
            return NetChat.typing || Shell.visible || UI_Main.ShowShuBiao || Cursor.visible
                || HotKeyEditor.BlockGameplayInput || ReplayMenu.BlockGameplayInput
                || (MenuSystem.instance != null && MenuSystem.instance.state != MenuSystemState.Inactive);
        }

        private static bool ValidSession()
        {
            return body != null && body.gameObject.activeInHierarchy && owner != null
                && owner == Human.Localplayer && owner.gameObject.activeInHierarchy && !owner.disableInput
                && !owner.spawning && Game.currentLevel == level && owner.controls != null
                && owner.player != null && owner.player.cameraController == controller
                && controller != null && camera != null && controller.gameCam == camera
                && !UI_CaiDan.hasSelectedObject;
        }

        internal static void Tick()
        {
            if (!CanUseWorld() || (IsActive && !ValidSession()))
            {
                StopFollow();
                return;
            }
            if (InputBlocked() || !HotKey.Is(HotKey.WuTiJingTouGenSui)) return;
            if (IsActive)
            {
                StopFollow();
                return;
            }

            Human local = Human.Localplayer;
            if (local == null || local.player == null) return;
            if (UI_CaiDan.hasSelectedObject)
            {
                Chat.TiShi(local.player.host, "请先松开右键，结束物品控制，再接管物体镜头。");
                return;
            }
            if (!TryStartFollow(local, FindTarget(local)))
                Chat.TiShi(local.player.host, "请抓住可移动物体，或用准星瞄准未被遮挡的可移动物体。");
        }

        private static bool CanControl(Rigidbody target)
        {
            return target != null && target.gameObject.activeInHierarchy && !target.isKinematic
                && target.GetComponentInParent<Human>() == null;
        }

        internal static Rigidbody FindTarget(Human local)
        {
            GameObject grabbed = local.ragdoll?.partLeftHand?.sensor?.grabObject;
            Rigidbody target = grabbed != null ? grabbed.GetComponentInParent<Rigidbody>() : null;
            if (CanControl(target)) return target;
            grabbed = local.ragdoll?.partRightHand?.sensor?.grabObject;
            target = grabbed != null ? grabbed.GetComponentInParent<Rigidbody>() : null;
            if (CanControl(target)) return target;

            Camera view = local.player?.cameraController?.gameCam;
            if (view == null) return null;
            Ray ray = view.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            RaycastHit[] hits = Physics.RaycastAll(ray, 100f, ~0, QueryTriggerInteraction.Ignore);
            Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            foreach (RaycastHit hit in hits)
            {
                if (hit.collider.GetComponentInParent<Human>() == local) continue;
                return CanControl(hit.rigidbody) ? hit.rigidbody : null;
            }
            return null;
        }

        internal static bool TryStartFollow(Human local, Rigidbody target)
        {
            if (IsActive || !CanUseWorld() || !CanControl(target) || local == null || local != Human.Localplayer
                || local.controls == null || local.disableInput || local.spawning || UI_CaiDan.hasSelectedObject
                || local.player == null || local.player.cameraController == null
                || local.player.cameraController.gameCam == null)
                return false;

            owner = local;
            level = Game.currentLevel;
            body = target;
            controller = local.player.cameraController;
            camera = controller.gameCam;
            cameraLocalPosition = camera.transform.localPosition;
            cameraLocalRotation = camera.transform.localRotation;
            wasKinematic = body.isKinematic;
            wasUseGravity = body.useGravity;
            wasDetectCollisions = body.detectCollisions;
            local.ReleaseGrab(0.1f);
            body.isKinematic = true;
            body.useGravity = false;
            body.detectCollisions = true;
            body.velocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            IsActive = true;
            return true;
        }

        // 在原生 HandleInput 前接管移动输入，保留原生鼠标/手柄视角输入。
        internal static void RedirectInput(HumanControls controls, float cameraYaw,
            ref float walkForward, ref float walkRight, ref float leftExtend, ref float rightExtend,
            ref bool jump, ref bool playDead, ref bool holding, ref bool shooting)
        {
            if (!IsActive || owner == null || controls != owner.controls) return;
            if (!CanUseWorld() || !ValidSession())
            {
                StopFollow();
                return;
            }

            if (!InputBlocked())
            {
                Vector3 planar = Quaternion.Euler(0f, cameraYaw, 0f)
                    * Vector3.ClampMagnitude(new Vector3(walkRight, 0f, walkForward), 1f);
                float vertical = (jump ? 1f : 0f)
                    - (Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl) ? 1f : 0f);
                body.MovePosition(body.position + (planar * MoveSpeed + Vector3.up * (vertical * VerticalSpeed))
                    * Time.fixedDeltaTime);
            }

            walkForward = walkRight = leftExtend = rightExtend = 0f;
            jump = playDead = holding = shooting = false;
        }

        // gameCam 可能是相机控制器的子节点，先还原局部姿态，避免偏移累积到原生相机计算。
        internal static void RestoreCameraOffset(CameraController3 updatedController)
        {
            if (IsActive && updatedController == controller && camera != null)
            {
                camera.transform.localPosition = cameraLocalPosition;
                camera.transform.localRotation = cameraLocalRotation;
            }
        }

        internal static void FollowCamera(CameraController3 updatedController)
        {
            if (!IsActive || updatedController != controller) return;
            if (!CanUseWorld() || !ValidSession())
            {
                StopFollow();
                return;
            }
            camera.transform.position = body.position + Vector3.up * CameraHeight;
            camera.transform.rotation = Quaternion.Euler(owner.controls.cameraPitchAngle, owner.controls.cameraYawAngle, 0f);
        }

        internal static void StopFollow()
        {
            if (!IsActive) return;
            IsActive = false;
            if (body != null)
            {
                body.isKinematic = wasKinematic;
                body.useGravity = wasUseGravity;
                body.detectCollisions = wasDetectCollisions;
                if (!wasKinematic)
                {
                    body.velocity = Vector3.zero;
                    body.angularVelocity = Vector3.zero;
                    body.WakeUp();
                }
            }
            if (camera != null)
            {
                camera.transform.localPosition = cameraLocalPosition;
                camera.transform.localRotation = cameraLocalRotation;
            }
            owner = null;
            level = null;
            body = null;
            controller = null;
            camera = null;
        }
    }

    [HarmonyPatch]
    internal static class ObjectCameraFollowPatches
    {
        [HarmonyPatch(typeof(HumanControls), "HandleInput")]
        [HarmonyPrefix]
        private static void RedirectInput(HumanControls __instance, float cameraYaw,
            ref float walkForward, ref float walkRight, ref float leftExtend, ref float rightExtend,
            ref bool jump, ref bool playDead, ref bool holding, ref bool shooting)
        {
            ObjectCameraFollow.RedirectInput(__instance, cameraYaw, ref walkForward, ref walkRight,
                ref leftExtend, ref rightExtend, ref jump, ref playDead, ref holding, ref shooting);
        }

        [HarmonyPatch(typeof(CameraController3), "LateUpdate")]
        [HarmonyPrefix]
        private static void RestoreCameraOffset(CameraController3 __instance) => ObjectCameraFollow.RestoreCameraOffset(__instance);

        [HarmonyPatch(typeof(CameraController3), "LateUpdate")]
        [HarmonyPostfix]
        [HarmonyPriority(Priority.Last)]
        private static void FollowCamera(CameraController3 __instance) => ObjectCameraFollow.FollowCamera(__instance);
    }
}
