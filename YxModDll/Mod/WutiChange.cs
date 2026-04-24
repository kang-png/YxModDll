using Multiplayer;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using YxModDll.Mod.Features;

namespace YxModDll.Mod
{
    public class WutiChange : MonoBehaviour
    {
        public static FreeRoamCam freeRoamCam;
        public static bool isBecome = false;
        public static Vector3 positions;
        public static Vector3 size;

        // 轨道相机状态
        private static Vector3 targetCenter;
        private static float distance;
        private static float pitch;   // 俯仰角（上下）
        private static float yaw;     // 偏航角（左右）

        // 灵敏度
        private const float MOUSE_SENSITIVITY = 0.5f;

        private void Start()
        {
            freeRoamCam = FindObjectOfType<FreeRoamCam>();
        }

        public static void SetFreeRoamCam()
        {
            if (FreeRoamCam.allowFreeRoam) return;

            Camera gameCam = NetGame.instance.local.players[0].cameraController.gameCam;
            freeRoamCam.transform.rotation = gameCam.transform.rotation;

            // 目标中心点
            targetCenter = positions + size * 0.5f;

            // 计算物体最大尺寸
            float maxSize = Mathf.Max(size.x, size.y, size.z);

            // 获取 freeRoamCam 的相机视野（如果没有 Camera 组件，请添加）
            Camera camComp = gameCam;
            if (camComp == null) camComp = Camera.main; // 兜底
            float fov = camComp.fieldOfView;

            // 标准距离公式：物体高度（或宽度）恰好填满视野的距离
            // 这里用高度作为参考，保证物体在垂直方向完整可见
            float distanceToFitHeight = maxSize / (2f * Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad));

            // 你也可以考虑屏幕宽高比，但简单情况用高度就够了，再乘以一个系数（例如 1.2 增加边距）
            float extraMargin = 1.2f;
            distance = distanceToFitHeight * extraMargin;

            // 可选：如果你觉得还是远，减小 extraMargin 或直接改用 size 的某个轴
            // 例如：distance = maxSize * 1.2f;  // 简单粗暴

            // 从当前相机的方向反推初始 pitch 和 yaw（注意：不要用这个距离覆盖上面的 distance）
            Vector3 direction = freeRoamCam.transform.position - targetCenter;
            float actualDist = direction.magnitude;
            if (actualDist > 0.01f)
            {
                pitch = Mathf.Asin(direction.y / actualDist) * Mathf.Rad2Deg;
                yaw = Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;
                pitch = Mathf.Clamp(pitch, -80f, 80f);
            }
            else
            {
                pitch = 0f;
                yaw = 0f;
            }

            // 根据我们计算好的 distance（不是 actualDist）和角度设置相机位置
            Vector3 offset = Quaternion.Euler(pitch, yaw, 0) * new Vector3(0, 0, -distance);
            freeRoamCam.transform.position = targetCenter + offset;
            freeRoamCam.transform.LookAt(targetCenter);

            FreeRoamCam.allowFreeRoam = true;
            Utils.cam.Invoke(freeRoamCam) = MenuCameraEffects.instance.OverrideCamera(freeRoamCam.transform, true);
        }

        public static void CleanUp()
        {
            FreeRoamCam.allowFreeRoam = false;
            isBecome = false;
            MenuCameraEffects.instance.RemoveOverride();
        }

        private void Update()
        {
            if (!isBecome || !FreeRoamCam.allowFreeRoam) return;

            float mouseX = Input.GetAxis("Mouse X");
            float mouseY = Input.GetAxis("Mouse Y");

            if (mouseX != 0f || mouseY != 0f)
            {
                // 更新角度
                yaw += mouseX * MOUSE_SENSITIVITY;
                pitch -= mouseY * MOUSE_SENSITIVITY;   // 注意符号：向上移动鼠标，俯仰角减小

                // 限制俯仰角，避免翻转
                pitch = Mathf.Clamp(pitch, -80f, 80f);

                // 根据新的角度和固定距离计算相机位置
                Vector3 offset = Quaternion.Euler(pitch, yaw, 0) * new Vector3(0, 0, -distance);
                freeRoamCam.transform.position = targetCenter + offset;
                freeRoamCam.transform.LookAt(targetCenter);
            }
        }
    }
}
