using Multiplayer;
using System.Collections.Generic;
using UnityEngine;

namespace YxModDll.Mod
{
    /// <summary>
    /// F10 循环：第三人称背后 -> 第一人称 -> 第三人称正面 -> 第三人称背后。
    /// </summary>
    public sealed class ViewModeController : MonoBehaviour
    {
        private enum ViewMode
        {
            ThirdPersonBack,
            FirstPerson,
            ThirdPersonFront
        }

        private static readonly HashSet<CameraController3> frontViewControllers = new HashSet<CameraController3>();
        private static readonly List<CameraController3> staleControllers = new List<CameraController3>();

        private void Update()
        {
            CleanupFrontViewControllers();

            if (FreeRoamCam.allowFreeRoam || NetChat.typing || Shell.visible)
            {
                return;
            }

            if (!HotKey.Is(HotKey.QieHuanShiJiao))
            {
                return;
            }

            List<NetPlayer> localPlayers = GetLocalPlayers();
            if (localPlayers.Count == 0)
            {
                return;
            }

            ViewMode nextMode = GetNextMode(GetCurrentMode(localPlayers[0].cameraController));
            ApplyMode(localPlayers, nextMode);
        }

        public static bool IsFrontView(CameraController3 cameraController)
        {
            return cameraController != null &&
                   cameraController.mode != CameraMode.FirstPerson &&
                   frontViewControllers.Contains(cameraController);
        }

        private static ViewMode GetCurrentMode(CameraController3 cameraController)
        {
            if (cameraController == null)
            {
                return ViewMode.ThirdPersonBack;
            }

            if (cameraController.mode == CameraMode.FirstPerson)
            {
                return ViewMode.FirstPerson;
            }

            return frontViewControllers.Contains(cameraController)
                ? ViewMode.ThirdPersonFront
                : ViewMode.ThirdPersonBack;
        }

        private static ViewMode GetNextMode(ViewMode currentMode)
        {
            switch (currentMode)
            {
                case ViewMode.ThirdPersonBack:
                    return ViewMode.FirstPerson;
                case ViewMode.FirstPerson:
                    return ViewMode.ThirdPersonFront;
                default:
                    return ViewMode.ThirdPersonBack;
            }
        }

        private static void ApplyMode(List<NetPlayer> localPlayers, ViewMode mode)
        {
            for (int i = 0; i < localPlayers.Count; i++)
            {
                CameraController3 cameraController = localPlayers[i].cameraController;
                if (cameraController == null)
                {
                    continue;
                }

                if (mode == ViewMode.FirstPerson)
                {
                    frontViewControllers.Remove(cameraController);
                    cameraController.mode = CameraMode.FirstPerson;
                    continue;
                }

                cameraController.mode = CameraMode.Far;
                if (mode == ViewMode.ThirdPersonFront)
                {
                    frontViewControllers.Add(cameraController);
                }
                else
                {
                    frontViewControllers.Remove(cameraController);
                }
            }
        }

        private static List<NetPlayer> GetLocalPlayers()
        {
            var players = new List<NetPlayer>();
            if (NetGame.instance == null || NetGame.instance.local == null)
            {
                return players;
            }

            List<NetPlayer> localPlayers = NetGame.instance.local.players;
            if (localPlayers == null)
            {
                return players;
            }

            for (int i = 0; i < localPlayers.Count; i++)
            {
                NetPlayer player = localPlayers[i];
                if (player != null && player.cameraController != null)
                {
                    players.Add(player);
                }
            }

            return players;
        }

        private static void CleanupFrontViewControllers()
        {
            staleControllers.Clear();
            foreach (CameraController3 cameraController in frontViewControllers)
            {
                if (cameraController == null || cameraController.mode == CameraMode.FirstPerson)
                {
                    staleControllers.Add(cameraController);
                }
            }

            for (int i = 0; i < staleControllers.Count; i++)
            {
                frontViewControllers.Remove(staleControllers[i]);
            }
        }
    }
}
