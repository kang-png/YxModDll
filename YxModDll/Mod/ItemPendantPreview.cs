using Steamworks;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace YxModDll.Mod
{
    internal static class ItemPendantPreview
    {
        private sealed class Avatar
        {
            internal int handle;
            internal float nextCheck;
            internal Texture2D texture;
        }
        private static readonly Dictionary<int, Texture2D> models = new Dictionary<int, Texture2D>();
        private static readonly HashSet<int> attempted = new HashSet<int>();
        private static readonly Dictionary<string, Avatar> avatars = new Dictionary<string, Avatar>();
        private static Camera camera;

        internal static Texture2D Get(ItemPendantMenu.Row row)
        {
            Texture2D avatar = AvatarFor(row.avatar);
            if (avatar != null) return avatar;
            Texture2D model; return models.TryGetValue(row.id, out model) ? model : null;
        }

        internal static bool Prepare(ItemPendantMenu.Row row)
        {
            if (attempted.Contains(row.id)) return false;
            Rigidbody body = ItemPendantMenu.Resolve(row);
            if (body == null) return false; // The remote network object may arrive after its list entry.
            attempted.Add(row.id);
            if (!row.player) models[row.id] = Render(body.gameObject);
            return true;
        }

        private static Texture2D AvatarFor(string userId)
        {
            if (!SteamManager.Initialized || !ulong.TryParse(userId, out ulong id)) return null;
            var steam = new CSteamID(id);
            if (!steam.IsValid()) return null;
            if (!avatars.TryGetValue(userId, out Avatar entry))
            {
                entry = new Avatar(); avatars.Add(userId, entry); SteamFriends.RequestUserInformation(steam, false);
            }
            if (Time.unscaledTime < entry.nextCheck) return entry.texture;
            entry.nextCheck = Time.unscaledTime + 1;
            int handle = SteamFriends.GetLargeFriendAvatar(steam);
            if (handle <= 0) handle = SteamFriends.GetMediumFriendAvatar(steam);
            if (handle <= 0) handle = SteamFriends.GetSmallFriendAvatar(steam);
            if (handle <= 0 || (entry.handle == handle && entry.texture != null)) return entry.texture;
            if (!SteamUtils.GetImageSize(handle, out uint width, out uint height) || width == 0 || height == 0 || width > 256 || height > 256) return entry.texture;
            byte[] rgba = new byte[width * height * 4];
            if (!SteamUtils.GetImageRGBA(handle, rgba, rgba.Length)) return entry.texture;
            PausePlayerList.FlipAvatarRows(rgba, (int)width, (int)height);
            var texture = new Texture2D((int)width, (int)height, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp };
            texture.LoadRawTextureData(rgba); texture.Apply(false, true);
            if (entry.texture != null) UnityEngine.Object.Destroy(entry.texture);
            entry.texture = texture; entry.handle = handle;
            return texture;
        }

        // Draw only this object's renderers into a transparent texture. No scene layers,
        // active states, materials, colliders or scripts on the real object are changed.
        internal static Texture2D Render(GameObject source)
        {
            var renderers = source.GetComponentsInChildren<Renderer>();
            var visible = new List<Renderer>();
            foreach (var renderer in renderers)
                if (renderer.enabled && renderer.gameObject.activeInHierarchy && renderer.GetComponentInParent<Rigidbody>() == source.GetComponent<Rigidbody>()
                    && (renderer is MeshRenderer || renderer is SkinnedMeshRenderer)) visible.Add(renderer);
            if (visible.Count == 0) return null;
            Bounds bounds = visible[0].bounds;
            foreach (var renderer in visible) bounds.Encapsulate(renderer.bounds);
            if (bounds.size.sqrMagnitude < 0.0001f) return null;
            if (camera == null)
            {
                var root = new GameObject("PendantThumbnailCamera") { hideFlags = HideFlags.HideAndDontSave };
                camera = root.AddComponent<Camera>(); camera.enabled = false;
                camera.cullingMask = 0; camera.orthographic = true;
                camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = Color.clear;
                camera.allowHDR = false; camera.allowMSAA = false;
            }
            float size = bounds.size.magnitude;
            camera.orthographicSize = size * 0.6f;
            camera.nearClipPlane = 0.01f; camera.farClipPlane = size * 6 + 10;
            camera.transform.position = bounds.center + new Vector3(1, 0.6f, 1).normalized * (size * 2 + 1);
            camera.transform.LookAt(bounds.center);
            RenderTexture previous = RenderTexture.active;
            var rt = RenderTexture.GetTemporary(128, 128, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var commands = new CommandBuffer { name = "Pendant thumbnail" };
            try
            {
                foreach (var renderer in visible)
                {
                    Material[] materials = renderer.sharedMaterials;
                    for (int submesh = 0; submesh < materials.Length; submesh++)
                        if (materials[submesh] != null) commands.DrawRenderer(renderer, materials[submesh], submesh, 0);
                }
                camera.targetTexture = rt;
                camera.AddCommandBuffer(CameraEvent.BeforeForwardOpaque, commands);
                camera.Render();
                RenderTexture.active = rt;
                var texture = new Texture2D(128, 128, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp };
                texture.ReadPixels(new Rect(0, 0, 128, 128), 0, 0); texture.Apply(false, true);
                return texture;
            }
            catch (Exception error)
            {
                Debug.LogWarning("[YxMod] 挂件预览生成失败: " + error.Message);
                return null;
            }
            finally
            {
                camera.RemoveCommandBuffer(CameraEvent.BeforeForwardOpaque, commands);
                camera.targetTexture = null; RenderTexture.active = previous;
                commands.Release(); RenderTexture.ReleaseTemporary(rt);
            }
        }

        internal static void Retain(ItemPendantMenu.Row[] rows)
        {
            var ids = new HashSet<int>(rows.Select(row => row.id));
            foreach (int id in models.Keys.Where(id => !ids.Contains(id)).ToArray())
            {
                if (models[id] != null) UnityEngine.Object.Destroy(models[id]);
                models.Remove(id);
            }
            attempted.RemoveWhere(id => !ids.Contains(id));
            var users = new HashSet<string>(rows.Where(row => !string.IsNullOrEmpty(row.avatar)).Select(row => row.avatar));
            foreach (string user in avatars.Keys.Where(user => !users.Contains(user)).ToArray())
            {
                if (avatars[user].texture != null) UnityEngine.Object.Destroy(avatars[user].texture);
                avatars.Remove(user);
            }
        }

        internal static void Clear()
        {
            foreach (var model in models.Values) if (model != null) UnityEngine.Object.Destroy(model);
            foreach (var avatar in avatars.Values) if (avatar.texture != null) UnityEngine.Object.Destroy(avatar.texture);
            models.Clear(); attempted.Clear(); avatars.Clear();
            if (camera != null) UnityEngine.Object.Destroy(camera.gameObject);
            camera = null;
        }
    }
}
