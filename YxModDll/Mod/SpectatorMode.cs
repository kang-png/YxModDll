using Multiplayer;
using System.Collections.Generic;
using UnityEngine;
using YxModDll.Mod.Features;

namespace YxModDll.Mod
{
    /// <summary>
    /// 观察者自由相机：平滑切换观察目标，切换完成后保持相对位置软跟随。
    /// </summary>
    public sealed class SpectatorMode : MonoBehaviour
    {
        private const float MinSwitchDuration = 0.2f;
        private const float MaxSwitchDuration = 0.5f;
        private const float MaxSwitchDistance = 80f;
        private const float SoftFollowMaxDistance = 20f;
        private const float NormalMoveSpeed = 12f;
        private const float FastMoveSpeed = 60f;
        private const float MoveDamping = 3f;
        private const float AltSlowMultiplier = 0.33f;
        private const float AltSlowTransitionSpeed = 10f;
        private const float MouseSensitivity = 0.2f;
        private const float DefaultFov = 60f;

        private FreeRoamCam freeRoamCam;
        private Camera spectatorCamera;
        private Human focusedPlayer;
        private Human followTarget;

        private bool ownsCameraOverride;
        private bool switchTransitionActive;
        private bool followActive;
        private Vector3 switchStartPosition;
        private Vector3 switchTargetPosition;
        private Quaternion switchStartRotation;
        private Quaternion switchTargetRotation;
        private float switchElapsed;
        private float switchDuration;
        private Vector3 followTargetPositionSnapshot;
        private Vector3 moveVelocity;
        private float altSlowMultiplier = 1f;
        private float defaultFov = DefaultFov;
        private float targetFov = DefaultFov;

        public static bool IsActive { get; private set; }

        private void Update()
        {
            if (CanUseHotkeys() && HotKey.Is(HotKey.GuanZhanMoShi))
            {
                SetActive(!IsActive);
            }

            if (!IsActive)
                return;

            if (freeRoamCam == null || !FreeRoamCam.allowFreeRoam)
            {
                Deactivate(cleanupCamera: false);
                return;
            }

            if (Input.GetKeyDown(KeyCode.Escape))
            {
                SetActive(false);
                return;
            }

            if (CanUseHotkeys())
            {
                if (HotKey.Is(HotKey.GuanZhanShangYiWanJia))
                {
                    CycleFocusedPlayer(-1);
                }
                else if (HotKey.Is(HotKey.GuanZhanXiaYiWanJia))
                {
                    CycleFocusedPlayer(1);
                }
            }

            UpdateCoreCameraInput();
        }

        private void LateUpdate()
        {
            if (!IsActive)
                return;

            UpdateSwitchTransition();
            UpdateSoftFollow();
        }

        private void OnDestroy()
        {
            if (IsActive)
            {
                Deactivate(cleanupCamera: true);
            }
        }

        public void SetActive(bool active)
        {
            if (active == IsActive)
                return;

            if (active)
            {
                Activate();
            }
            else
            {
                Deactivate(cleanupCamera: true);
            }
        }

        private void Activate()
        {
            freeRoamCam = FindObjectOfType<FreeRoamCam>();
            if (freeRoamCam == null || MenuCameraEffects.instance == null)
                return;

            ownsCameraOverride = !FreeRoamCam.allowFreeRoam;
            if (ownsCameraOverride)
            {
                Camera sourceCamera = GetLocalPlayerCamera();
                if (sourceCamera == null)
                    return;

                freeRoamCam.transform.position = sourceCamera.transform.position;
                freeRoamCam.transform.rotation = sourceCamera.transform.rotation;
                FreeRoamCam.allowFreeRoam = true;
                spectatorCamera = MenuCameraEffects.instance.OverrideCamera(freeRoamCam.transform, applyEffects: true);
                Utils.cam.Invoke(freeRoamCam) = spectatorCamera;

                spectatorCamera.fieldOfView = sourceCamera.fieldOfView;
                spectatorCamera.nearClipPlane = sourceCamera.nearClipPlane;
            }
            else
            {
                spectatorCamera = GetExistingFreeRoamCamera();
                if (spectatorCamera == null)
                    return;
            }

            defaultFov = Mathf.Clamp(spectatorCamera.fieldOfView, 5f, 120f);
            targetFov = defaultFov;
            moveVelocity = Vector3.zero;
            altSlowMultiplier = 1f;
            focusedPlayer = null;
            followTarget = null;
            switchTransitionActive = false;
            followActive = false;
            IsActive = true;
        }

        private void Deactivate(bool cleanupCamera)
        {
            bool shouldCleanupCamera = cleanupCamera && ownsCameraOverride && FreeRoamCam.allowFreeRoam;

            IsActive = false;
            focusedPlayer = null;
            followTarget = null;
            switchTransitionActive = false;
            followActive = false;
            moveVelocity = Vector3.zero;
            altSlowMultiplier = 1f;
            spectatorCamera = null;
            ownsCameraOverride = false;

            if (shouldCleanupCamera && MenuCameraEffects.instance != null)
            {
                FreeRoamCam.CleanUp();
            }
        }

        private void UpdateCoreCameraInput()
        {
            if (spectatorCamera == null)
            {
                spectatorCamera = GetExistingFreeRoamCamera();
                if (spectatorCamera == null)
                    return;
            }

            float deltaTime = Time.unscaledDeltaTime;
            if (deltaTime <= 0f)
                return;

            if (!CanControlCamera())
            {
                moveVelocity = Vector3.Lerp(moveVelocity, Vector3.zero, 1f - Mathf.Exp(-MoveDamping * deltaTime));
                return;
            }

            Transform cameraTransform = freeRoamCam.transform;
            Vector3 moveInput = Vector3.zero;
            if (Game.GetKey(KeyCode.W)) moveInput += cameraTransform.forward;
            if (Game.GetKey(KeyCode.S)) moveInput -= cameraTransform.forward;
            if (Game.GetKey(KeyCode.A)) moveInput -= cameraTransform.right;
            if (Game.GetKey(KeyCode.D)) moveInput += cameraTransform.right;
            if (Game.GetKey(KeyCode.Q) || Game.GetKey(KeyCode.Space)) moveInput += cameraTransform.up;
            if (Game.GetKey(KeyCode.Z) || Game.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl)) moveInput -= cameraTransform.up;

            float speed = (Game.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift))
                ? FastMoveSpeed
                : NormalMoveSpeed;
            float wantedAltMultiplier = (Game.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt))
                ? AltSlowMultiplier
                : 1f;
            altSlowMultiplier = Mathf.Lerp(altSlowMultiplier, wantedAltMultiplier, Mathf.Clamp01(deltaTime * AltSlowTransitionSpeed));

            Vector3 desiredVelocity = moveInput.sqrMagnitude > 0f
                ? moveInput.normalized * speed * altSlowMultiplier
                : Vector3.zero;
            float movementBlend = 1f - Mathf.Exp(-MoveDamping * deltaTime);
            moveVelocity = Vector3.Lerp(moveVelocity, desiredVelocity, movementBlend);
            if (moveVelocity.sqrMagnitude < 0.0001f && desiredVelocity == Vector3.zero)
            {
                moveVelocity = Vector3.zero;
            }

            if (!switchTransitionActive)
            {
                cameraTransform.position += moveVelocity * deltaTime;
                UpdateLook(cameraTransform);
            }

            UpdateFov(deltaTime);
        }

        private static void UpdateLook(Transform cameraTransform)
        {
            float mouseX = Input.GetAxis("mouse x");
            float mouseY = Input.GetAxis("mouse y");
            if (mouseX == 0f && mouseY == 0f)
                return;

            Vector3 euler = cameraTransform.rotation.eulerAngles;
            if (euler.x > 180f)
            {
                euler.x -= 360f;
            }

            euler.x = Mathf.Clamp(euler.x - mouseY * MouseSensitivity, -89f, 89f);
            euler.y += mouseX * MouseSensitivity;
            euler.z = 0f;
            cameraTransform.rotation = Quaternion.Euler(euler);
        }

        private void UpdateFov(float deltaTime)
        {
            float scroll = Input.mouseScrollDelta.y;
            if (scroll != 0f)
            {
                targetFov *= Mathf.Pow(1.1f, -scroll);
                targetFov = Mathf.Clamp(targetFov, 5f, 120f);
            }

            if (Input.GetMouseButtonDown(2))
            {
                targetFov = defaultFov;
            }

            spectatorCamera.fieldOfView = Mathf.Lerp(spectatorCamera.fieldOfView, targetFov, Mathf.Clamp01(deltaTime * 8f));
            spectatorCamera.nearClipPlane = 0.05f * Mathf.Pow(1.1f, -Mathf.Log(spectatorCamera.fieldOfView / 60f, 1.1f));
        }

        private void CycleFocusedPlayer(int direction)
        {
            List<Human> targets = GetCycleTargets();
            if (targets.Count == 0)
            {
                focusedPlayer = null;
                StopSoftFollow();
                return;
            }

            int currentIndex = targets.IndexOf(focusedPlayer);
            int nextIndex = currentIndex >= 0
                ? (currentIndex + direction + targets.Count) % targets.Count
                : (direction < 0 ? targets.Count - 1 : 0);

            focusedPlayer = targets[nextIndex];
            StartCameraSwitchTransition(focusedPlayer);
        }

        private void StartCameraSwitchTransition(Human target)
        {
            if (!IsValidTarget(target) || freeRoamCam == null)
                return;

            Transform cameraTransform = freeRoamCam.transform;
            if (!TryGetTargetCameraPose(target, cameraTransform, out Vector3 position, out Quaternion rotation))
                return;

            StopSoftFollow();
            moveVelocity = Vector3.zero;
            switchStartPosition = cameraTransform.position;
            switchStartRotation = cameraTransform.rotation;
            switchTargetPosition = position;
            switchTargetRotation = rotation;
            switchElapsed = 0f;
            switchDuration = CalculateSwitchDuration(Vector3.Distance(switchStartPosition, switchTargetPosition));
            switchTransitionActive = true;
        }

        private void UpdateSwitchTransition()
        {
            if (!switchTransitionActive || freeRoamCam == null)
                return;

            if (!IsValidTarget(focusedPlayer))
            {
                switchTransitionActive = false;
                focusedPlayer = null;
                return;
            }

            switchElapsed += Time.unscaledDeltaTime;
            float phase = Mathf.Clamp01(switchElapsed / Mathf.Max(0.01f, switchDuration));
            float easedPhase = TripleEase(phase);
            Transform cameraTransform = freeRoamCam.transform;

            if (TryGetTargetCameraPose(focusedPlayer, cameraTransform, out Vector3 position, out Quaternion rotation))
            {
                switchTargetPosition = position;
                switchTargetRotation = rotation;
            }

            cameraTransform.position = Vector3.LerpUnclamped(switchStartPosition, switchTargetPosition, easedPhase);
            cameraTransform.rotation = Quaternion.Slerp(switchStartRotation, switchTargetRotation, easedPhase);

            if (phase >= 1f)
            {
                switchTransitionActive = false;
                StartSoftFollow(focusedPlayer);
            }
        }

        private void StartSoftFollow(Human target)
        {
            if (!IsValidTarget(target))
            {
                StopSoftFollow();
                return;
            }

            followTarget = target;
            followTargetPositionSnapshot = GetTargetCenter(target);
            followActive = true;
        }

        private void UpdateSoftFollow()
        {
            if (!followActive || switchTransitionActive || freeRoamCam == null)
                return;

            if (!IsValidTarget(followTarget))
            {
                StopSoftFollow();
                return;
            }

            Transform cameraTransform = freeRoamCam.transform;
            Vector3 targetPosition = GetTargetCenter(followTarget);
            if (Vector3.Distance(cameraTransform.position, targetPosition) > SoftFollowMaxDistance)
            {
                StopSoftFollow();
                return;
            }

            Vector3 targetMovement = targetPosition - followTargetPositionSnapshot;
            if (targetMovement.sqrMagnitude > 0f)
            {
                cameraTransform.position += targetMovement;
            }

            followTargetPositionSnapshot = targetPosition;
        }

        private void StopSoftFollow()
        {
            followActive = false;
            followTarget = null;
        }

        private static List<Human> GetCycleTargets()
        {
            List<Human> targets = new List<Human>();
            HashSet<Human> seen = new HashSet<Human>();

            if (NetGame.instance != null && NetGame.instance.players != null)
            {
                for (int i = 0; i < NetGame.instance.players.Count; i++)
                {
                    Human human = NetGame.instance.players[i]?.human;
                    if (IsValidTarget(human) && seen.Add(human))
                    {
                        targets.Add(human);
                    }
                }
            }

            if (targets.Count == 0 && Human.all != null)
            {
                for (int i = 0; i < Human.all.Count; i++)
                {
                    Human human = Human.all[i];
                    if (IsValidTarget(human) && seen.Add(human))
                    {
                        targets.Add(human);
                    }
                }
            }

            return targets;
        }

        private static bool IsValidTarget(Human human)
        {
            return human != null && human.gameObject != null && human.gameObject.activeInHierarchy;
        }

        private static bool TryGetTargetCameraPose(Human target, Transform cameraTransform, out Vector3 position, out Quaternion rotation)
        {
            position = Vector3.zero;
            rotation = Quaternion.identity;
            if (!IsValidTarget(target))
                return false;

            Vector3 focusPoint = GetTargetFocusPoint(target);
            Vector3 backDirection = target.targetDirection;
            if (backDirection.sqrMagnitude <= 0.001f)
            {
                backDirection = target.transform.forward;
            }
            if (backDirection.sqrMagnitude <= 0.001f && cameraTransform != null)
            {
                backDirection = cameraTransform.forward;
            }
            if (backDirection.sqrMagnitude <= 0.001f)
            {
                backDirection = Vector3.forward;
            }

            position = focusPoint - backDirection.normalized * 4f + Vector3.up * 1.4f;
            Vector3 lookDirection = focusPoint - position;
            rotation = lookDirection.sqrMagnitude > 0.001f
                ? Quaternion.LookRotation(lookDirection.normalized, Vector3.up)
                : (cameraTransform != null ? cameraTransform.rotation : Quaternion.identity);
            return true;
        }

        private static Vector3 GetTargetFocusPoint(Human target)
        {
            if (target.ragdoll != null && target.ragdoll.partHead != null)
            {
                return target.ragdoll.partHead.transform.position;
            }

            return target.transform.position + Vector3.up * 1.2f;
        }

        private static Vector3 GetTargetCenter(Human target)
        {
            return target != null ? target.transform.position : Vector3.zero;
        }

        private Camera GetExistingFreeRoamCamera()
        {
            Camera camera = null;
            try
            {
                camera = Utils.cam.Invoke(freeRoamCam);
            }
            catch
            {
            }

            return camera != null ? camera : freeRoamCam.GetComponentInChildren<Camera>();
        }

        private static Camera GetLocalPlayerCamera()
        {
            Human localPlayer = Human.Localplayer;
            if (localPlayer != null && localPlayer.player != null && localPlayer.player.cameraController != null)
            {
                return localPlayer.player.cameraController.gameCam;
            }

            if (NetGame.instance != null && NetGame.instance.local != null && NetGame.instance.local.players != null && NetGame.instance.local.players.Count > 0)
            {
                NetPlayer player = NetGame.instance.local.players[0];
                if (player != null && player.cameraController != null)
                {
                    return player.cameraController.gameCam;
                }
            }

            return null;
        }

        private static float CalculateSwitchDuration(float distance)
        {
            float phase = Mathf.InverseLerp(0f, MaxSwitchDistance, Mathf.Max(0f, distance));
            return Mathf.Lerp(MinSwitchDuration, MaxSwitchDuration, phase);
        }

        private static float TripleEase(float time)
        {
            float t = Mathf.Clamp01(time);
            const float edgeRatio = 0.25f;
            float scale = 1f / (1f - edgeRatio);
            if (t <= edgeRatio)
            {
                return scale * t * t / (2f * edgeRatio);
            }
            if (t < 1f - edgeRatio)
            {
                return scale * edgeRatio / 2f + scale * (t - edgeRatio);
            }

            float firstEdge = scale * edgeRatio / 2f;
            float middle = scale * (1f - 2f * edgeRatio);
            float edgeTime = t - (1f - edgeRatio);
            float lastEdge = scale * edgeTime - scale * edgeTime * edgeTime / (2f * edgeRatio);
            return firstEdge + middle + lastEdge;
        }

        private static bool CanUseHotkeys()
        {
            return !NetChat.typing && !Shell.visible;
        }

        private static bool CanControlCamera()
        {
            return CanUseHotkeys() && !UI_Main.ShowShuBiao;
        }
    }
}
