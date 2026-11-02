using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

// Exercise real Font.textureRebuilt callbacks while uGUI owns its shared mesh buffer.
internal static class EmojiRebuildChecks
{
    const BindingFlags All = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    static int meshDepth, nestedMeshes, meshBuilds;
    static void BeginMesh() { if (++meshDepth > 1) nestedMeshes++; meshBuilds++; }
    static Exception EndMesh(Exception __exception) { meshDepth--; return __exception; }

    internal static IEnumerator Run(Assembly product, Action<bool, string> check, Action<string> log)
    {
        Type emojiType = product.GetType("YxModDll.Mod.Emoji.EmojiText", true);
        Type fontType = product.GetType("YxModDll.Mod.Emoji.EmojiFont", true);
        Type legacyType = product.GetType("YxModDll.Mod.Emoji.EmojiLegacyLabel", true);
        MethodInfo setName = product.GetType("YxModDll.Mod.Emoji.EmojiNameTags", true).GetMethod("SetLegacyName", All);
        QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1;
        var scanner = new GameObject("RebuildScanner").AddComponent(product.GetType("YxModDll.Mod.Emoji.EmojiGameUi", true));
        ((Behaviour)scanner).enabled = false;
        var errors = new List<string>();
        Application.LogCallback capture = (message, stack, kind) => {
            if (kind == LogType.Exception || kind == LogType.Error || kind == LogType.Assert) errors.Add(message + "\n" + stack);
        };
        Application.logMessageReceived += capture;
        var harmony = new Harmony("EmojiRebuildChecks.mesh-depth");
        harmony.Patch(typeof(Graphic).GetMethod("DoMeshGeneration", All),
            new HarmonyMethod(typeof(EmojiRebuildChecks).GetMethod("BeginMesh", All)),
            finalizer: new HarmonyMethod(typeof(EmojiRebuildChecks).GetMethod("EndMesh", All)));
        var root = new GameObject("FontRebuildFixture", typeof(RectTransform), typeof(Canvas), typeof(VerticalLayoutGroup));
        root.SetActive(false);
        var cameraObject = new GameObject("RebuildCamera", typeof(Camera));
        var camera = cameraObject.GetComponent<Camera>(); camera.enabled = false;
        camera.transform.position = new Vector3(0, 0, -10); camera.orthographic = true;
        camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = Color.black;
        var target = new RenderTexture(800, 600, 16); target.Create(); camera.targetTexture = target;
        Canvas canvas = root.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceCamera;
        canvas.worldCamera = camera; canvas.planeDistance = 1;
        var texts = new List<Text>();
        var worldRoot = new GameObject("WorldTextRebuildFixture");
        var names = new List<NameTag>();
        var legacy = new List<Component>();
        var sources = new List<Font>();
        Font source = Font.CreateDynamicFontFromOSFont("Arial", 16);
        sources.Add(source);
        Font font = (Font)fontType.GetMethod("Rendering", All).Invoke(null, new object[] { source });
        int rebuilds = 0;
        Action<Font> rebuilt = changed => { if (changed == font) rebuilds++; };
        Font.textureRebuilt += rebuilt;
        try
        {
            for (int i = 0; i < 18; i++)
            {
                var go = new GameObject("WorldName-" + i); go.transform.SetParent(worldRoot.transform, false);
                go.transform.position = new Vector3(-4 + (i % 3) * 2.8f, 4 - (i / 3) * 1.2f, 0);
                var mesh = go.AddComponent<TextMesh>(); mesh.font = Resources.GetBuiltinResource<Font>("Arial.ttf");
                mesh.fontSize = 24; mesh.characterSize = .03f; mesh.richText = true; mesh.text = "玩家😀";
                mesh.GetComponent<Renderer>().sharedMaterial = mesh.font.material;
                if (i % 2 == 0)
                {
                    var tag = go.AddComponent<NameTag>(); tag.enabled = false; tag.textMesh = mesh; tag.textShader = mesh.font.material.shader;
                    names.Add(tag); setName.Invoke(null, new object[] { tag, mesh.text });
                }
                else
                {
                    var label = go.AddComponent(legacyType); ((Behaviour)label).enabled = false; legacy.Add(label);
                    legacyType.GetMethod("LateUpdate", All).Invoke(label, null);
                }
            }
            for (int i = 0; i < 24; i++)
            {
                var go = new GameObject("SharedFont-" + i, typeof(RectTransform)); go.transform.SetParent(root.transform, false);
                var text = (Text)go.AddComponent(emojiType); text.font = font; text.fontSize = 13 + i;
                text.rectTransform.sizeDelta = new Vector2(760, 22); text.supportRichText = true;
                text.horizontalOverflow = HorizontalWrapMode.Overflow; text.verticalOverflow = VerticalWrapMode.Overflow;
                text.text = "<size=" + (13 + i) + ">共享字体测量 ABC " + i + "</size>";
                texts.Add(text);
            }
            root.SetActive(true);
            Canvas.ForceUpdateCanvases(); camera.Render();
            yield return null;
            log("INITIAL rebuilds=" + rebuilds + "; meshes=" + meshBuilds + "; nested=" + nestedMeshes + "; errors=" + errors.Count);
            foreach (string error in errors) log("ENGINE_ERROR " + error);
            for (int frame = 0; frame < 1800; frame++)
            {
                if (frame > 0 && frame % 60 == 0)
                {
                    source = Font.CreateDynamicFontFromOSFont("Arial", 16); sources.Add(source);
                    font = (Font)fontType.GetMethod("Rendering", All).Invoke(null, new object[] { source });
                    foreach (var text in texts) text.font = font;
                }
                canvas.scaleFactor = new[] { 1f, 1.25f, 2f, .75f }[frame % 4];
                for (int i = frame % 4; i < texts.Count; i += 4)
                {
                    var text = texts[i]; text.fontSize = 12 + (frame + i) % 32;
                    text.text = "<size=" + (12 + (frame + i * 3) % 44) + "><b>" + (char)(0x4e00 + (frame * 17 + i) % 96)
                        + "</b></size><i>渲染 ABC " + frame + "</i> 😀";
                }
                if (frame % 12 == 0)
                {
                    string symbol = new[] { "😀", "❤️", "☪", "🎶", "👨‍👩‍👧‍👦", "" }[(frame / 12) % 6];
                    foreach (var name in names) setName.Invoke(null, new object[] { name, "<size=" + (16 + frame % 16) + ">玩家" + symbol + frame + "</size>" });
                    foreach (var label in legacy)
                    {
                        label.GetComponent<TextMesh>().text = "<b>地图" + symbol + frame + "</b>";
                        legacyType.GetMethod("LateUpdate", All).Invoke(label, null);
                    }
                }
                scanner.GetType().GetMethod("LateUpdate", All).Invoke(scanner, null);
                Canvas.ForceUpdateCanvases(); camera.Render();
                worldRoot.SetActive(frame % 80 != 0); camera.Render();
                if (frame % 300 == 0) log("STRESS frame=" + frame + "; rebuilds=" + rebuilds + "; meshes=" + meshBuilds + "; nested=" + nestedMeshes);
                yield return null;
            }
            foreach (string error in errors) log("ENGINE_ERROR " + error);
            check(errors.Count == 0, "共用动态字体持续布局重建没有引擎异常");
            check(rebuilds > 20 && meshBuilds > 1000, "压力测试实际触发字体重建和相机 UI 网格生成");
            check(nestedMeshes == 0 && meshDepth == 0, "1800 帧重建没有共享网格缓冲区重入");
            var readback = new Texture2D(800, 600, TextureFormat.RGB24, false);
            RenderTexture.active = target; readback.ReadPixels(new Rect(0, 0, 800, 600), 0, 0); readback.Apply(); RenderTexture.active = null;
            int visible = 0; foreach (Color32 pixel in readback.GetPixels32()) if (pixel.r > 40 || pixel.g > 40 || pixel.b > 40) visible++;
            check(visible > 100, "无窗口相机实际绘制了文字，未用空帧代替渲染验证");
            UnityEngine.Object.Destroy(readback);
            log("SUMMARY rebuilds=" + rebuilds + "; meshes=" + meshBuilds + "; nested=" + nestedMeshes + "; visible=" + visible);
        }
        finally
        {
            Font.textureRebuilt -= rebuilt; Application.logMessageReceived -= capture; harmony.UnpatchSelf();
            UnityEngine.Object.Destroy(root); UnityEngine.Object.Destroy(scanner.gameObject);
            UnityEngine.Object.Destroy(worldRoot);
            camera.targetTexture = null; target.Release(); UnityEngine.Object.Destroy(target);
            UnityEngine.Object.Destroy(cameraObject);
            foreach (var value in sources) UnityEngine.Object.Destroy(value);
        }
    }
}
