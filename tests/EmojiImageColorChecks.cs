using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

internal static class EmojiImageColorChecks
{
    const BindingFlags All = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    internal static bool Active;
    static MethodInfo drawImage;
    static Texture2D[] textures;
    static bool painted;
    static Exception error;
    internal static void OnGUI()
    {
        if (!Active) return;
        try
        {
            for (int i = 0; i < textures.Length; i++)
                drawImage.Invoke(null, new object[] { new Rect(20 + i * 80, 20, 64, 64), textures[i], ScaleMode.StretchToFill, true });
            if (Event.current.type == EventType.Repaint) painted = true;
        }
        catch (Exception e) { error = e; }
    }
    internal static IEnumerator Run(Assembly product, Action<bool, string> check, Action<string> log)
    {
        Type image = product.GetType("YxModDll.Mod.Emoji.UrlImage", true);
        Type manager = product.GetType("YxModDll.Mod.Emoji.EmojiManager", true);
        drawImage = PatchProcessor.GetCurrentInstructions(manager.GetMethod("DrawEmojiTile", All))
            .Select(instruction => instruction.operand).OfType<MethodInfo>().Single(method => {
                var p = method.GetParameters(); return method.ReturnType == typeof(void) && p.Length == 4
                    && p[0].ParameterType == typeof(Rect).MakeByRefType() && p[1].ParameterType == typeof(Texture)
                    && p[2].ParameterType == typeof(ScaleMode) && p[3].ParameterType == typeof(bool);
            });
        var source = new Texture2D(512, 256, TextureFormat.RGBA32, false);
        Color32 expected = new Color32(210, 95, 55, 255);
        source.SetPixels32(Enumerable.Repeat(expected, source.width * source.height).ToArray()); source.Apply();
        byte[][] bytes = { source.EncodeToPNG(),
            Convert.FromBase64String("UklGRh4AAABXRUJQVlA4TBEAAAAvD8ADAAfQr0r3pv+BiOh/AAA="),
            Convert.FromBase64String("R0lGODdhEAAQAIEAANJfNwAAAAAAAAAAACwAAAAAEAAQAEAIHQABCBxIsKDBgwgTKlzIsKHDhxAjSpxIsaLFgQEBADs=") };
        UnityEngine.Object.Destroy(source);
        textures = new Texture2D[4];
        string cache = Path.Combine(Path.GetDirectoryName(Application.dataPath), "YxMod/Pic"); Directory.CreateDirectory(cache);
        MethodInfo load = image.GetMethod("LoadPic", All);
        for (int i = 0; i < bytes.Length; i++)
        {
            string url = "https://fixture.example/image-color-" + i + ".png";
            string path = Path.Combine(cache, (string)image.GetMethod("GetSafePicFileName", All).Invoke(null, new object[] { url }));
            File.WriteAllBytes(path, bytes[i]); int index = i;
            Action<Texture2D> result = texture => textures[index] = texture;
            Delegate callback = Delegate.CreateDelegate(load.GetParameters()[1].ParameterType, result.Target, result.Method);
            yield return (IEnumerator)load.Invoke(null, new object[] { url, callback });
            check(textures[i] != null, "颜色夹具通过实际 PNG/WebP/GIF 缓存读取 " + i);
        }
        textures[3] = (Texture2D)image.GetMethod("ResizeToMaxSize", All).Invoke(null, new object[] { textures[0], 128 });
        var canvasObject = new GameObject("ImageColorCanvas", typeof(RectTransform), typeof(Canvas));
        canvasObject.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
        var rawObject = new GameObject("NativeImageReference", typeof(RectTransform), typeof(RawImage));
        rawObject.transform.SetParent(canvasObject.transform, false);
        var raw = rawObject.GetComponent<RawImage>(); raw.texture = textures[0]; raw.color = Color.white;
        RectTransform rect = raw.rectTransform; rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1);
        rect.anchoredPosition = new Vector2(20, -140); rect.sizeDelta = new Vector2(64, 64);
        var clear = new GameObject("ImageColorClear", typeof(Camera)); var camera = clear.GetComponent<Camera>();
        camera.cullingMask = 0; camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = Color.black; camera.depth = 10000;
        Active = true; painted = false; error = null;
        try
        {
            while (!painted && error == null) yield return null;
            if (error != null) throw error;
            yield return new WaitForEndOfFrame();
            var sample = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false);
            try
            {
                sample.ReadPixels(new Rect(0, 0, Screen.width, Screen.height), 0, 0); sample.Apply();
                Color32 native = sample.GetPixel(52, Screen.height - 172);
                log("IMAGE_COLOR native=" + native.r + "," + native.g + "," + native.b + " space=" + QualitySettings.activeColorSpace);
                check(Math.Abs(native.r - expected.r) < 4 && Math.Abs(native.g - expected.g) < 4 && Math.Abs(native.b - expected.b) < 4,
                    "原版 uGUI 图片保留参考 RGB 值");
                for (int i = 0; i < textures.Length; i++)
                {
                    Color32 actual = sample.GetPixel(52 + i * 80, Screen.height - 52);
                    log("IMAGE_COLOR gui=" + i + " " + actual.r + "," + actual.g + "," + actual.b);
                    check(Math.Abs(actual.r - native.r) < 4 && Math.Abs(actual.g - native.g) < 4 && Math.Abs(actual.b - native.b) < 4,
                        "界面图片与聊天原生图片颜色一致（PNG/WebP/GIF/缩略图） " + i);
                }
            }
            finally { UnityEngine.Object.Destroy(sample); }
        }
        finally
        {
            Active = false; UnityEngine.Object.Destroy(canvasObject); UnityEngine.Object.Destroy(clear);
            foreach (var texture in textures) UnityEngine.Object.Destroy(texture);
        }
    }
}
