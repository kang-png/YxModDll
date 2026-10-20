using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.Video;

namespace YxModDll.Mod
{
    // 只改显示属性，地图的播放器、动画、触发器和 GameObject 继续运行。
    internal static class FullscreenMediaBlocker
    {
        public static bool Enabled;
        private static Graphic[] graphics = new Graphic[0];
        private static VideoPlayer[] videos = new VideoPlayer[0];
        private static readonly HashSet<Graphic> hiddenGraphics = new HashSet<Graphic>();
        private static readonly Dictionary<VideoPlayer, float> hiddenVideos = new Dictionary<VideoPlayer, float>();
        private static readonly List<VideoPlayer> restoredVideos = new List<VideoPlayer>();
        private static readonly Vector3[] corners = new Vector3[4];
        private static float nextScan;

        public static void ApplyToggle()
        {
            Canvas.willRenderCanvases -= Suppress;
            SceneManager.sceneLoaded -= OnSceneLoaded;
            if (Enabled)
            {
                Refresh();
                // 在动画、地图脚本和布局更新之后再压住显示，避免被重新启用。
                Canvas.willRenderCanvases += Suppress;
                SceneManager.sceneLoaded += OnSceneLoaded;
                Suppress();
            }
            else
            {
                foreach (Graphic graphic in hiddenGraphics)
                    if (graphic != null) graphic.enabled = true;
                foreach (var entry in hiddenVideos)
                    if (entry.Key != null) entry.Key.targetCameraAlpha = entry.Value;
                hiddenGraphics.Clear();
                hiddenVideos.Clear();
                graphics = new Graphic[0];
                videos = new VideoPlayer[0];
            }
        }

        public static void Update()
        {
            if (!Enabled) return;
            if (Time.unscaledTime >= nextScan) Refresh();
            Suppress();
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            Refresh();
            Suppress();
        }

        private static void Refresh()
        {
            // 包括尚未触发的对象；后续激活时同样会被检查。
            graphics = Resources.FindObjectsOfTypeAll<Graphic>();
            videos = Resources.FindObjectsOfTypeAll<VideoPlayer>();
            hiddenGraphics.RemoveWhere(graphic => graphic == null);
            restoredVideos.Clear();
            foreach (var entry in hiddenVideos)
                if (entry.Key == null) restoredVideos.Add(entry.Key);
            foreach (VideoPlayer video in restoredVideos) hiddenVideos.Remove(video);
            nextScan = Time.unscaledTime + 0.25f;
        }

        private static bool IsMapObject(Component component)
        {
            Scene scene = component.gameObject.scene;
            return scene.IsValid() && scene.isLoaded && scene.name != "DontDestroyOnLoad"
                && scene.name != "HideAndDontSave";
        }

        private static bool IsFullscreenGraphic(Graphic graphic)
        {
            Canvas canvas = graphic.canvas;
            if (canvas == null || !IsMapObject(graphic)) return false;
            Canvas root = canvas.rootCanvas;
            if (root.renderMode == RenderMode.WorldSpace) return false;
            Camera camera = root.renderMode == RenderMode.ScreenSpaceOverlay ? null : root.worldCamera;
            if (camera != null && camera.targetTexture != null) return false;
            graphic.rectTransform.GetWorldCorners(corners);
            float minX = float.PositiveInfinity, minY = float.PositiveInfinity;
            float maxX = float.NegativeInfinity, maxY = float.NegativeInfinity;
            for (int i = 0; i < corners.Length; i++)
            {
                Vector2 point = RectTransformUtility.WorldToScreenPoint(camera, corners[i]);
                minX = Mathf.Min(minX, point.x);
                minY = Mathf.Min(minY, point.y);
                maxX = Mathf.Max(maxX, point.x);
                maxY = Mathf.Max(maxY, point.y);
            }
            return CoversScreen(minX, minY, maxX, maxY, Screen.width, Screen.height);
        }

        internal static bool CoversScreen(float minX, float minY, float maxX, float maxY, float width, float height)
        {
            // 允许边缘 5% 的留白；排除大但偏在一侧的面板。
            return width > 0f && height > 0f && minX <= width * 0.05f && minY <= height * 0.05f
                && maxX >= width * 0.95f && maxY >= height * 0.95f;
        }

        private static void Suppress()
        {
            if (!Enabled) return;
            foreach (Graphic graphic in graphics)
            {
                if (graphic == null || !graphic.gameObject.activeInHierarchy) continue;
                if (IsFullscreenGraphic(graphic))
                {
                    // 只恢复确实由本功能关闭的组件，原本关闭的内容保持原状。
                    if (graphic.enabled)
                    {
                        hiddenGraphics.Add(graphic);
                        graphic.enabled = false;
                    }
                }
                else if (hiddenGraphics.Remove(graphic)) graphic.enabled = true;
            }

            foreach (VideoPlayer video in videos)
            {
                if (video == null) continue;
                bool cameraOutput = video.renderMode == VideoRenderMode.CameraNearPlane
                    || video.renderMode == VideoRenderMode.CameraFarPlane;
                Camera camera = video.targetCamera != null ? video.targetCamera : Camera.main;
                bool fullscreenCamera = camera != null && camera.targetTexture == null
                    && CoversScreen(camera.rect.xMin, camera.rect.yMin, camera.rect.xMax, camera.rect.yMax, 1f, 1f);
                if (IsMapObject(video) && cameraOutput && fullscreenCamera)
                {
                    if (!video.isActiveAndEnabled) continue;
                    if (!hiddenVideos.ContainsKey(video)) hiddenVideos.Add(video, video.targetCameraAlpha);
                    video.targetCameraAlpha = 0f;
                }
                else if (hiddenVideos.TryGetValue(video, out float alpha))
                {
                    video.targetCameraAlpha = alpha;
                    hiddenVideos.Remove(video);
                }
            }
        }
    }
}
