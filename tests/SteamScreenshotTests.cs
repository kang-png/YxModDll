using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using Steamworks;
using UnityEngine;
using YxModDll.Mod;

// Run the production screenshot component with engine/Steam doubles; no Steam
// client, real screenshot library or game process is changed by these tests.
public static class SteamScreenshotTests
{
    private static int checks;
    private static void Check(bool value, string name) { if (!value) throw new Exception(name); checks++; }
    private static void Call(object target, string name) => target.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(target, null);
    private static bool Busy(object target) => (bool)target.GetType().GetField("capturing", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(target);

    public static int Main()
    {
        string root = Path.Combine(Path.GetTempPath(), "YxScreenshotTests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        Application.dataPath = Path.Combine(root, "Human_Data");
        var component = new SteamOverlayFallbackScreenshot();
        try
        {
            SteamManager.Initialized = false;
            Call(component, "Awake");
            Check(SteamScreenshots.HookCalls == 0, "wait for Steam API initialization");
            SteamManager.Initialized = true;
            Call(component, "Update");
            Check(SteamScreenshots.Hooked && Callback<ScreenshotRequested_t>.Live != null, "hook before first screenshot key");
            Call(component, "Update");
            Check(SteamScreenshots.HookCalls == 1, "register hook only once");

            Input.Pressed = true;
            Call(component, "Update");
            Check(Camera.Renders == 0, "overlay F12 does not capture twice");
            Input.Pressed = false;
            // Steam's callback works with a remapped hotkey, including when chat
            // has focus. Only the local fallback key honors gameplay input gates.
            NetChat.typing = true;
            HotKeyEditor.BlockGameplayInput = true;
            Camera.OnRender = () =>
            {
                Check(Busy(component), "busy state is held throughout synchronous rendering");
                component.CaptureNow();
            };
            Callback<ScreenshotRequested_t>.Live.Fire(new ScreenshotRequested_t());
            Camera.OnRender = null;
            Check(!Busy(component) && Camera.Renders == 1, "Steam request completes synchronously without polling F12 or reentering capture");
            Check(Texture2D.Reads == 1 && ImageConversion.Encodes == 1, "one full-frame readback and native PNG encode per screenshot");
            Check(Camera.main.targetTexture == null && RenderTexture.active == null, "camera target and active texture restored");
            Check(SteamScreenshots.AddCalls == 1 && File.Exists(SteamScreenshots.LastPath), "complete PNG already saved and registered when callback returns");
            Check(SteamScreenshots.Width == 2 && SteamScreenshots.Height == 10, "Steam receives original image dimensions");
            using (var image = new Bitmap(SteamScreenshots.LastPath))
            {
                Check(image.Width == 2 && image.Height == 10, "full-frame PNG decodes");
                Check(image.GetPixel(0, 0).R == 9 && image.GetPixel(1, 9).R == 0, "PNG top and bottom rows are upright");
            }

            NetChat.typing = false;
            HotKeyEditor.BlockGameplayInput = false;
            SteamUtils.Overlay = false;
            Input.Pressed = true;
            Call(component, "Update");
            Check(Camera.Renders == 2 && !Busy(component) && SteamScreenshots.AddCalls == 2, "F12 without overlay also saves synchronously");
            Input.Pressed = false;

            Camera.main = null;
            component.CaptureNow();
            Check(!Busy(component), "missing camera releases busy state");
            Camera.main = new Camera();
            var originalTarget = new RenderTexture();
            var originalActive = new RenderTexture();
            Camera.main.targetTexture = originalTarget;
            RenderTexture.active = originalActive;
            Camera.OnRender = () => { throw new Exception("test render failure"); };
            component.CaptureNow();
            Check(!Busy(component) && Camera.main.targetTexture == originalTarget && RenderTexture.active == originalActive, "render failure restores state and releases busy flag");
            Camera.OnRender = null;
            ImageConversion.FailEncode = true;
            component.CaptureNow();
            Check(!Busy(component) && Camera.main.targetTexture == originalTarget && RenderTexture.active == originalActive, "encoding failure restores render state");
            Check(Directory.GetFiles(Path.Combine(root, "YxMod截图"), "*.png").Length == 2, "failed captures leave no partial PNG files");
            Check(Texture2D.Created == Texture2D.Destroyed && RenderTexture.Created == RenderTexture.Released, "success and failure both release temporary textures");
            ImageConversion.FailEncode = false;
            component.CaptureNow();
            Check(!Busy(component) && SteamScreenshots.AddCalls == 3, "capture succeeds after failure");
            Call(component, "OnDestroy");
            Check(!SteamScreenshots.Hooked && Callback<ScreenshotRequested_t>.Live == null, "unload restores Steam handling and disposes callback");

            var failed = new SteamOverlayFallbackScreenshot();
            SteamScreenshots.FailHook = true;
            Call(failed, "Awake");
            Check(!SteamScreenshots.Hooked && Callback<ScreenshotRequested_t>.Live == null, "failed hook leaves no callback registered");
            Call(failed, "Update");
            Check(SteamScreenshots.HookCalls == 3, "failed hook is not retried every frame");
            Call(failed, "OnDestroy");
            Console.WriteLine("PASS: " + checks + " Steam screenshot checks");
            return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
        finally
        {
            Directory.Delete(root, true);
        }
    }
}

public static class SteamManager { public static bool Initialized; }
public static class NetChat { public static bool typing; }
public static class Shell { public static bool visible; }
namespace Multiplayer
{
    public class NetGame { public static NetGame instance; public object local; }
}
namespace YxModDll.Mod
{
    public static class HotKeyEditor { public static bool BlockGameplayInput; }
    public enum TiShiMsgId { XiTongTiShi }
    public static class Chat
    {
        public static void TiShi(object player, string message) { }
        public static void TiShi(string message, TiShiMsgId id) { }
    }
}
namespace YxModDll.Mod.Features
{
    public static class FeatureManager { public static Camera MainCamera => Camera.main; }
}
namespace Steamworks
{
    public struct ScreenshotRequested_t { }
    public sealed class Callback<T> : IDisposable
    {
        public static Callback<T> Live;
        private Action<T> action;
        public static Callback<T> Create(Action<T> action) => Live = new Callback<T> { action = action };
        public void Fire(T value) => action(value);
        public void Dispose() { if (Live == this) Live = null; }
    }
    public static class SteamAPI { public static bool IsSteamRunning() => true; }
    public static class SteamUtils { public static bool Overlay = true; public static bool IsOverlayEnabled() => Overlay; public static uint GetAppID() => 477160; }
    public struct CSteamID { public bool IsValid() => false; public AccountID GetAccountID() => new AccountID(); }
    public struct AccountID { public uint m_AccountID; }
    public static class SteamUser { public static CSteamID GetSteamID() => new CSteamID(); }
    public struct ScreenshotHandle { public uint m_ScreenshotHandle; public static ScreenshotHandle Invalid => new ScreenshotHandle(); }
    public static class SteamScreenshots
    {
        public static bool Hooked, FailHook;
        public static int HookCalls, AddCalls, Width, Height;
        public static string LastPath;
        public static void HookScreenshots(bool enabled) { HookCalls++; if (FailHook) throw new Exception("test hook failure"); Hooked = enabled; }
        public static ScreenshotHandle AddScreenshotToLibrary(string path, string thumbnail, int width, int height)
        {
            AddCalls++; LastPath = path; Width = width; Height = height;
            return new ScreenshotHandle { m_ScreenshotHandle = 1 };
        }
    }
}
namespace UnityEngine
{
    public class Object
    {
        public static void Destroy(Object value) { if (value is Texture2D) Texture2D.Destroyed++; }
        public static T[] FindObjectsOfType<T>() => new T[0];
    }
    public class GameObject { public bool activeInHierarchy = true; public T AddComponent<T>() where T : new() => new T(); }
    public class MonoBehaviour : Object
    {
        public GameObject gameObject = new GameObject();
    }
    public class Camera : Object
    {
        public static Camera main = new Camera();
        public static int Renders;
        public static Action OnRender;
        public GameObject gameObject = new GameObject();
        public bool enabled = true;
        public RenderTexture targetTexture;
        public void Render() { Renders++; OnRender?.Invoke(); }
    }
    public enum RenderTextureFormat { ARGB32 }
    public class RenderTexture : Object
    {
        public static RenderTexture active;
        public static int Created, Released;
        public static RenderTexture GetTemporary(int w, int h, int depth, RenderTextureFormat format) { Created++; return new RenderTexture(); }
        public static void ReleaseTemporary(RenderTexture value) { Released++; }
    }
    public enum TextureFormat { RGB24 }
    public class Texture2D : Object
    {
        public static int Reads, Created, Destroyed;
        public readonly int width, height;
        public Texture2D(int width, int height, TextureFormat format, bool mipmap) { this.width = width; this.height = height; Created++; }
        public void ReadPixels(Rect rect, int x, int y)
        {
            if (rect.x != 0 || rect.y != 0 || rect.width != width || rect.height != height) throw new Exception("expected full-frame readback");
            Reads++;
        }
    }
    public static class ImageConversion
    {
        public static int Encodes;
        public static bool FailEncode;
        public static byte[] EncodeToPNG(Texture2D texture)
        {
            Encodes++;
            if (FailEncode) return null;
            // Stand in for Unity's native PNG encoder: CPU texture rows are
            // bottom-up, PNG image rows are top-down.
            using (var bitmap = new Bitmap(texture.width, texture.height))
            using (var output = new MemoryStream())
            {
                for (int y = 0; y < texture.height; y++) for (int x = 0; x < texture.width; x++)
                    bitmap.SetPixel(x, y, Color.FromArgb(texture.height - 1 - y, 50, 100));
                bitmap.Save(output, System.Drawing.Imaging.ImageFormat.Png);
                return output.ToArray();
            }
        }
    }
    public struct Rect { public float x, y, width, height; public Rect(float x, float y, float w, float h) { this.x = x; this.y = y; width = w; height = h; } }
    public static class Mathf { public static int Max(int a, int b) => Math.Max(a, b); }
    public static class Screen { public static int width = 2, height = 10; }
    public enum KeyCode { F12 }
    public static class Input { public static bool Pressed; public static bool GetKeyDown(KeyCode key) => Pressed; }
    public static class Application { public static string dataPath; }
    public static class Debug { public static void Log(object text) { } public static void LogWarning(object text) { } }
}
