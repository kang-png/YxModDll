using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HumanAPI;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace YxModDll.Mod
{
    internal sealed class ScreenshotOutline
    {
        internal ScreenshotPose.Player Player;
        internal ulong SteamId;
        internal string LegacyName;
        internal bool MissingModel;
        internal RectInt Bounds;
        internal Texture2D Border;
        private BitArray inside;

        internal bool Contains(int x, int y) => Bounds.Contains(new Vector2Int(x, y))
            && inside[(y - Bounds.y) * Bounds.width + x - Bounds.x];

        private delegate void ApplySkin(RagdollCustomization target, RagdollPresetMetadata skin, bool rebuild, bool baseTexture);
        private static readonly ApplySkin Apply = (ApplySkin)Delegate.CreateDelegate(typeof(ApplySkin),
            typeof(RagdollCustomization).GetMethod("ApplyPreset", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance,
                null, new[] { typeof(RagdollPresetMetadata), typeof(bool), typeof(bool) }, null));

        internal static void Build(ScreenshotPose shot, int width, int height, List<ScreenshotOutline> result)
        {
            if (Game.instance == null || Game.instance.ragdollPrefab == null || WorkshopRepository.instance == null) return;
            var stage = new GameObject("YxMod Screenshot Preview");
            var previous = RenderTexture.active;
            RenderTexture target = null;
            Material material = null;
            Texture2D readback = null;
            try
            {
                var camera = stage.AddComponent<Camera>();
                camera.enabled = false;
                camera.cullingMask = 0;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Color.black;
                camera.allowHDR = false;
                camera.allowMSAA = false;
                target = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32);
                camera.targetTexture = target;
                camera.projectionMatrix = shot.Projection;
                material = new Material(Shader.Find("Unlit/Texture") ?? Shader.Find("Sprites/Default"))
                    { mainTexture = Texture2D.whiteTexture };
                readback = new Texture2D(width, height, TextureFormat.RGB24, false);
                foreach (var p in shot.Players)
                {
                    var doll = Object.Instantiate(Game.instance.ragdollPrefab.gameObject).GetComponent<Ragdoll>();
                    var commands = new CommandBuffer();
                    var baked = new List<Mesh>();
                    try
                    {
                        doll.gameObject.SetActive(true);
                        doll.Lock();
                        var outfit = doll.gameObject.AddComponent<RagdollCustomization>();
                        var preset = PresetRepository.CreateDefaultSkin();
                        preset.main = Part(p.Models[0].Length == 0 ? ScreenshotPose.DefaultBody : p.Models[0]);
                        preset.head = Part(p.Models[1]);
                        preset.upperBody = Part(p.Models[2]);
                        preset.lowerBody = Part(p.Models[3]);
                        Apply(outfit, preset, true, true);
                        bool missing = outfit.main == null || (preset.head != null && outfit.allowHead && outfit.head == null)
                            || (preset.upperBody != null && outfit.allowUpper && outfit.upper == null)
                            || (preset.lowerBody != null && outfit.allowLower && outfit.lower == null);
                        if (outfit.main == null)
                        {
                            preset.main = Part(ScreenshotPose.DefaultBody);
                            Apply(outfit, preset, true, true);
                        }
                        PoseDoll(doll, p);
                        foreach (var renderer in doll.GetComponentsInChildren<Renderer>())
                        {
                            if (!renderer.enabled) continue;
                            Mesh mesh = null;
                            if (renderer is SkinnedMeshRenderer skin)
                            {
                                skin.updateWhenOffscreen = true;
                                if (skin.sharedMesh == null) continue;
                                mesh = new Mesh();
                                baked.Add(mesh);
                                skin.BakeMesh(mesh);
                            }
                            else if (renderer is MeshRenderer) mesh = renderer.GetComponent<MeshFilter>()?.sharedMesh;
                            if (mesh == null) continue;
                            for (int sub = 0; sub < mesh.subMeshCount; sub++)
                                commands.DrawMesh(mesh, renderer.localToWorldMatrix, material, sub, 0);
                        }
                        camera.AddCommandBuffer(CameraEvent.AfterEverything, commands);
                        camera.Render();
                        RenderTexture.active = target;
                        readback.ReadPixels(new Rect(0, 0, width, height), 0, 0, false);
                        var outline = FromPixels(readback.GetPixels32(), width, height);
                        if (outline != null)
                        {
                            outline.MissingModel = missing;
                            outline.Player = p;
                            outline.SteamId = p.SteamId;
                            outline.LegacyName = p.LegacyName;
                            result.Add(outline);
                        }
                    }
                    catch (Exception ex) { Debug.LogWarning("[YxMod] 相册人物模型：" + ex.GetBaseException().Message); }
                    finally
                    {
                        camera.RemoveCommandBuffer(CameraEvent.AfterEverything, commands);
                        commands.Release();
                        foreach (var mesh in baked) Object.Destroy(mesh);
                        // The preview exists only during this synchronous render, before the next physics step.
                        doll.gameObject.SetActive(false);
                        Object.Destroy(doll.gameObject);
                    }
                }
                camera.targetTexture = null;
            }
            finally
            {
                // Pick the nearest player first when silhouettes overlap.
                result.Sort((a, b) => a.Player.Positions[0].z.CompareTo(b.Player.Positions[0].z));
                RenderTexture.active = previous;
                stage.SetActive(false);
                Object.Destroy(stage);
                if (readback != null) Object.Destroy(readback);
                if (material != null) Object.Destroy(material);
                if (target != null) RenderTexture.ReleaseTemporary(target);
            }
        }

        private static RagdollPresetPartMetadata Part(string path) => string.IsNullOrEmpty(path)
            ? null : new RagdollPresetPartMetadata { modelPath = path };

        private static void PoseDoll(Ragdoll doll, ScreenshotPose.Player player)
        {
            var bones = ScreenshotPose.Bones(doll);
            // World-space writes must follow the actual prefab hierarchy.
            var order = new List<int>();
            for (int i = 0; i < bones.Length; i++) order.Add(i);
            order.Sort((a, b) => Depth(bones[a]).CompareTo(Depth(bones[b])));
            foreach (int i in order)
            {
                Transform t = bones[i];
                t.SetPositionAndRotation(player.Positions[i], player.Rotations[i]);
                var scale = t.lossyScale;
                var desired = player.Scales[i];
                if ((scale - desired).sqrMagnitude > 0.000001f)
                    t.localScale = Vector3.Scale(t.localScale, new Vector3(desired.x / scale.x, desired.y / scale.y, desired.z / scale.z));
            }
        }

        private static int Depth(Transform t)
        {
            int depth = 0;
            while (t.parent != null) { t = t.parent; depth++; }
            return depth;
        }

        private static ScreenshotOutline FromPixels(Color32[] pixels, int width, int height)
        {
            int left = width, bottom = height, right = -1, top = -1;
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                    if (pixels[y * width + x].r > 127)
                    {
                        left = Math.Min(x, left); right = Math.Max(x, right);
                        bottom = Math.Min(y, bottom); top = Math.Max(y, top);
                    }
            if (right < left) return null;
            left = Math.Max(0, left - 1); right = Math.Min(width - 1, right + 1);
            bottom = Math.Max(0, bottom - 1); top = Math.Min(height - 1, top + 1);
            int w = right - left + 1, h = top - bottom + 1;
            var mask = new BitArray(w * h);
            var edges = new byte[w * h];
            var colors = new Color32[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    mask[y * w + x] = pixels[(bottom + y) * width + left + x].r > 127;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int i = y * w + x;
                    if (!mask[i]) continue;
                    bool edge = x < 2 || x >= w - 2 || y < 2 || y >= h - 2 ||
                        !mask[i - 1] || !mask[i + 1] || !mask[i - w] || !mask[i + w] ||
                        !mask[i - 2] || !mask[i + 2] || !mask[i - 2 * w] || !mask[i + 2 * w];
                    if (edge) edges[i] = 1;
                }
            // A small tent filter softens diagonal steps without enlarging the clickable mask.
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int weight = 0;
                    for (int dy = -1; dy <= 1; dy++)
                        for (int dx = -1; dx <= 1; dx++)
                            if (x + dx >= 0 && x + dx < w && y + dy >= 0 && y + dy < h)
                                weight += edges[(y + dy) * w + x + dx] * (dx == 0 ? 2 : 1) * (dy == 0 ? 2 : 1);
                    colors[y * w + x] = new Color32(64, 255, 224, (byte)((weight * 255 + 8) / 16));
                }
            var texture = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            texture.SetPixels32(colors);
            texture.Apply(false, true);
            return new ScreenshotOutline { inside = mask, Bounds = new RectInt(left, bottom, w, h), Border = texture };
        }
    }
}
