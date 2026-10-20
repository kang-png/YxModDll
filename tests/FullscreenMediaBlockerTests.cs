using System;
using System.Linq;
using YxModDll.Mod;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;
using UnityEngine.SceneManagement;

// Compile together with the production blocker and these minimal engine doubles.
// These checks cover state transitions, not Unity's actual renderer or video decoder.
public static class FullscreenMediaBlockerTests
{
    private static int checks;
    private static void Check(bool value, string message)
    {
        if (!value) throw new Exception(message);
        checks++;
    }

    public static int Main()
    {
        try
        {
            var fullscreen = new RawImage();
            var disabled = new Image { enabled = false };
            var delayed = new RawImage();
            delayed.gameObject.activeInHierarchy = false;
            var small = new Image();
            small.rectTransform.maxX = 500;
            var shifted = new Image();
            shifted.rectTransform.minX = 300;
            shifted.rectTransform.maxX = 2220;
            var world = new RawImage();
            world.canvas.renderMode = RenderMode.WorldSpace;
            var menu = new Image();
            menu.gameObject.scene = new Scene("DontDestroyOnLoad");
            var asset = new Image();
            asset.gameObject.scene = new Scene(null);
            var video = new VideoPlayer { renderMode = VideoRenderMode.CameraNearPlane, targetCameraAlpha = 0.7f };
            var farVideo = new VideoPlayer { renderMode = VideoRenderMode.CameraFarPlane };
            var television = new VideoPlayer { renderMode = VideoRenderMode.MaterialOverride };
            var textureVideo = new VideoPlayer { renderMode = VideoRenderMode.RenderTexture };
            var insetVideo = new VideoPlayer { targetCamera = new Camera { rect = new Rect { xMax = 0.5f } } };
            var offscreenVideo = new VideoPlayer { targetCamera = new Camera { targetTexture = new object() } };
            Resources.objects = new object[] { fullscreen, disabled, delayed, small, shifted, world, menu, asset,
                video, farVideo, television, textureVideo, insetVideo, offscreenVideo };

            FullscreenMediaBlocker.Enabled = true;
            FullscreenMediaBlocker.ApplyToggle();
            Check(!fullscreen.enabled, "Fullscreen RawImage video output must be hidden");
            Check(!disabled.enabled, "Initially disabled images must stay disabled");
            Check(small.enabled && shifted.enabled, "Small or offset panels must remain visible");
            Check(world.enabled && menu.enabled && asset.enabled, "World UI, game UI and unloaded assets must remain intact");
            Check(video.targetCameraAlpha == 0 && farVideo.targetCameraAlpha == 0, "Both camera video modes must be hidden");
            Check(television.targetCameraAlpha == 1 && textureVideo.targetCameraAlpha == 1,
                "World material and RenderTexture playback must continue unchanged");
            Check(insetVideo.targetCameraAlpha == 1 && offscreenVideo.targetCameraAlpha == 1,
                "Inset and offscreen video cameras must remain intact");

            fullscreen.enabled = true; // A map animation enables the image again.
            delayed.gameObject.activeInHierarchy = true;
            Canvas.Render();
            Check(!fullscreen.enabled && !delayed.enabled, "Render callback must suppress re-enabling and delayed triggers");
            disabled.enabled = true;
            Canvas.Render();
            Check(!disabled.enabled, "Initially disabled content must also be hidden when a trigger enables it");
            fullscreen.rectTransform.maxX = 500;
            Canvas.Render();
            Check(fullscreen.enabled, "Content animated out of fullscreen must be released");
            video.renderMode = VideoRenderMode.MaterialOverride;
            Canvas.Render();
            Check(video.targetCameraAlpha == 0.7f, "Changing video output must restore its prior camera alpha");

            var created = new RawImage();
            Resources.objects = Resources.objects.Concat(new object[] { created }).ToArray();
            Time.unscaledTime = 1;
            FullscreenMediaBlocker.Update();
            Check(!created.enabled, "New runtime content must be discovered");
            var nextMap = new Image();
            Resources.objects = new object[] { nextMap };
            SceneManager.Load();
            Check(!nextMap.enabled, "The toggle must remain effective after changing maps");
            FullscreenMediaBlocker.Enabled = false;
            FullscreenMediaBlocker.ApplyToggle();
            Check(disabled.enabled && delayed.enabled && created.enabled && nextMap.enabled,
                "Toggle off must restore all graphics actually suppressed, across scenes");
            Check(farVideo.targetCameraAlpha == 1, "Toggle off must restore camera video opacity");
            Check(Canvas.Subscribers == 0 && SceneManager.Subscribers == 0, "Toggle off must release event subscriptions");

            Resources.objects = new object[] { new Image { enabled = false } };
            var untouched = (Image)Resources.objects[0];
            for (int i = 0; i < 3; i++)
            {
                FullscreenMediaBlocker.Enabled = true;
                FullscreenMediaBlocker.ApplyToggle();
                FullscreenMediaBlocker.Enabled = false;
                FullscreenMediaBlocker.ApplyToggle();
            }
            Check(!untouched.enabled, "Repeated toggles must not enable originally disabled content");
            Check(FullscreenMediaBlocker.CoversScreen(0, 0, 2560, 1440, 2560, 1440), "Different resolutions must be supported");
            Check(!FullscreenMediaBlocker.CoversScreen(0, 0, 1920, 1080, 0, 0), "Zero-size viewports must not qualify");
            Check(!FullscreenMediaBlocker.CoversScreen(float.NaN, 0, 1920, 1080, 1920, 1080), "Invalid bounds must not qualify");
            Console.WriteLine("PASS: " + checks + " fullscreen media state checks");
            return 0;
        }
        catch (Exception error) { Console.WriteLine(error); return 1; }
    }
}

namespace UnityEngine
{
    public class Component { public GameObject gameObject = new GameObject(); }
    public class GameObject { public Scene scene = new Scene("WorkshopMap"); public bool activeInHierarchy = true; }
    public struct Vector3 { public float x, y; }
    public struct Vector2 { public float x, y; }
    public struct Rect { public float xMin, yMin, xMax, yMax; }
    public class Camera { public static Camera main = new Camera(); public object targetTexture;
        public Rect rect = new Rect { xMax = 1, yMax = 1 }; }
    public enum RenderMode { ScreenSpaceOverlay, ScreenSpaceCamera, WorldSpace }
    public class Canvas
    {
        public RenderMode renderMode;
        public Camera worldCamera;
        public Canvas rootCanvas { get { return this; } }
        public static event Action willRenderCanvases;
        public static int Subscribers { get { return willRenderCanvases == null ? 0 : willRenderCanvases.GetInvocationList().Length; } }
        public static void Render() { if (willRenderCanvases != null) willRenderCanvases(); }
    }
    public class RectTransform
    {
        public float minX, minY, maxX = 1920, maxY = 1080;
        public void GetWorldCorners(Vector3[] corners)
        {
            corners[0] = new Vector3 { x = minX, y = minY };
            corners[1] = new Vector3 { x = minX, y = maxY };
            corners[2] = new Vector3 { x = maxX, y = maxY };
            corners[3] = new Vector3 { x = maxX, y = minY };
        }
    }
    public static class RectTransformUtility
    { public static Vector2 WorldToScreenPoint(Camera camera, Vector3 point) { return new Vector2 { x = point.x, y = point.y }; } }
    public static class Mathf { public static float Min(float a, float b) { return Math.Min(a, b); }
        public static float Max(float a, float b) { return Math.Max(a, b); } }
    public static class Screen { public static int width = 1920, height = 1080; }
    public static class Time { public static float unscaledTime; }
    public static class Resources { public static object[] objects;
        public static T[] FindObjectsOfTypeAll<T>() { return objects.OfType<T>().ToArray(); } }
}
namespace UnityEngine.UI
{
    public class Graphic : Component { public bool enabled = true; public Canvas canvas = new Canvas(); public RectTransform rectTransform = new RectTransform(); }
    public class Image : Graphic { }
    public class RawImage : Graphic { }
}
namespace UnityEngine.Video
{
    public enum VideoRenderMode { CameraNearPlane, CameraFarPlane, MaterialOverride, RenderTexture }
    public class VideoPlayer : Component { public VideoRenderMode renderMode; public Camera targetCamera;
        public float targetCameraAlpha = 1; public bool isActiveAndEnabled = true; }
}
namespace UnityEngine.SceneManagement
{
    public struct Scene { public string name; public bool isLoaded;
        public Scene(string value) { name = value; isLoaded = value != null; }
        public bool IsValid() { return name != null; } }
    public enum LoadSceneMode { Single }
    public static class SceneManager
    {
        public static event Action<Scene, LoadSceneMode> sceneLoaded;
        public static int Subscribers { get { return sceneLoaded == null ? 0 : sceneLoaded.GetInvocationList().Length; } }
        public static void Load() { if (sceneLoaded != null) sceneLoaded(new Scene("NextMap"), LoadSceneMode.Single); }
    }
}
