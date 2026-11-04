using Multiplayer;
using System.Collections.Generic;
using UnityEngine;

namespace YxModDll.Mod
{
    /// <summary>
    /// 为原版 F8 FreeCam 增加玩家切换、平滑过渡和软跟随。
    /// </summary>
    public sealed class FreeRoamSpectator : MonoBehaviour
    {
        private const float MinSwitchDuration = 0.2f;
        private const float MaxSwitchDuration = 0.5f;
        private const float MaxSwitchDistance = 80f;
        private const float SoftFollowMaxDistance = 20f;
        private const float UsageTipChance = 0.1f;

        private FreeRoamCam freeRoamCam;
        private Human focusedPlayer;
        private Human followTarget;
        private bool wasFreeRoamActive;
        private bool switchTransitionActive;
        private bool followActive;
        private Vector3 switchStartPosition;
        private Vector3 switchTargetPosition;
        private Quaternion switchStartRotation;
        private Quaternion switchTargetRotation;
        private float switchElapsed;
        private float switchDuration;
        private Vector3 followTargetPositionSnapshot;

        private void Update()
        {
            if (MiniMap.IsWorldMapOpen) return;
            if (!FreeRoamCam.allowFreeRoam)
            {
                if (wasFreeRoamActive)
                {
                    ResetSpectatorState();
                }
                return;
            }

            if (!wasFreeRoamActive || freeRoamCam == null)
            {
                freeRoamCam = FindObjectOfType<FreeRoamCam>();
                if (!wasFreeRoamActive)
                {
                    ShowUsageTip();
                }
                wasFreeRoamActive = true;
            }

            if (freeRoamCam == null || !CanUseHotkeys())
                return;

            if (HotKey.Is(HotKey.GuanZhanShangYiWanJia))
            {
                CycleFocusedPlayer(-1);
            }
            else if (HotKey.Is(HotKey.GuanZhanXiaYiWanJia))
            {
                CycleFocusedPlayer(1);
            }
        }

        private void LateUpdate()
        {
            if (MiniMap.IsWorldMapOpen) return;
            if (!FreeRoamCam.allowFreeRoam || freeRoamCam == null)
            {
                if (wasFreeRoamActive)
                {
                    ResetSpectatorState();
                }
                return;
            }

            UpdateSwitchTransition();
            UpdateSoftFollow();
        }

        private void OnDestroy()
        {
            ResetSpectatorState();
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
            if (!switchTransitionActive)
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
            if (!followActive || switchTransitionActive)
                return;

            if (!IsValidTarget(followTarget))
            {
                StopSoftFollow();
                return;
            }

            Transform cameraTransform = freeRoamCam.transform;
            Vector3 targetPosition = GetTargetCenter(followTarget);
            Vector3 targetMovement = targetPosition - followTargetPositionSnapshot;
            if (targetMovement.sqrMagnitude > 0f)
            {
                // 先同步目标的本帧位移，使读点或传送不会被误判为相机主动离开。
                cameraTransform.position += targetMovement;
            }

            followTargetPositionSnapshot = targetPosition;

            // 同步目标位移后仍超过阈值，才说明是观战者主动移走。
            if (Vector3.Distance(cameraTransform.position, targetPosition) > SoftFollowMaxDistance)
            {
                StopSoftFollow();
            }
        }

        private void StopSoftFollow()
        {
            followActive = false;
            followTarget = null;
        }

        internal void ResetSpectatorState()
        {
            wasFreeRoamActive = false;
            focusedPlayer = null;
            followTarget = null;
            switchTransitionActive = false;
            followActive = false;
            freeRoamCam = null;
        }

        private static void ShowUsageTip()
        {
            if (NetGame.instance == null || NetGame.instance.local == null)
                return;

            if (Random.value >= UsageTipChance)
                return;

            string previousPlayerKey = HotKey.GetKeyName(HotKey.GuanZhanShangYiWanJia);
            string nextPlayerKey = HotKey.GetKeyName(HotKey.GuanZhanXiaYiWanJia);
            string message =
                $"F8自由视角已开启：W/A/S/D移动，Q或空格上升，Z或Ctrl下降；Shift加速，Alt平滑减速；鼠标旋转，滚轮调视野，中键恢复视野；按 {previousPlayerKey} / {nextPlayerKey} 切换玩家。再次按F8关闭。";

            Chat.TiShi(NetGame.instance.local, message);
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
    }
}
