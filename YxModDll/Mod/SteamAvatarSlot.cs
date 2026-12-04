using System.Collections.Generic;
using Steamworks;
using UnityEngine;

namespace YxModDll.Mod
{
    // A visible list row and a world nameplate can hold the same Steam texture.
    internal sealed class SteamAvatarSlot
    {
        private sealed class Avatar
        {
            internal int users, handle;
            internal Texture2D texture;
            internal float nextCheck;
        }

        private static readonly Dictionary<string, Avatar> avatars = new Dictionary<string, Avatar>();
        private static Callback<PersonaStateChange_t> personaChanged;
        private static Callback<AvatarImageLoaded_t> avatarLoaded;
        private string userId;

        internal Texture2D Get(string requestedId)
        {
            if (requestedId != userId) Release();
            if (string.IsNullOrEmpty(requestedId) || !SteamManager.Initialized) return null;
            var steamId = new CSteamID();
            if (!ulong.TryParse(requestedId, out steamId.m_SteamID) || !steamId.IsValid()) return null;
            if (!avatars.TryGetValue(requestedId, out Avatar entry))
            {
                entry = new Avatar();
                avatars.Add(requestedId, entry);
                if (personaChanged == null)
                {
                    personaChanged = Callback<PersonaStateChange_t>.Create(change => Invalidate(change.m_ulSteamID));
                    avatarLoaded = Callback<AvatarImageLoaded_t>.Create(change => Invalidate(change.m_steamID.m_SteamID));
                }
                SteamFriends.RequestUserInformation(steamId, false);
            }
            if (userId == null)
            {
                userId = requestedId;
                entry.users++;
            }
            if (Time.unscaledTime < entry.nextCheck) return entry.texture;
            entry.nextCheck = Time.unscaledTime + 1f;
            // 中/小头像可能返回有效句柄的默认问号图；仍须请求大头像触发真实图片下载。
            // 大头像就绪后优先使用，下载期间继续显示已有的中/小头像。
            int handle = SteamFriends.GetLargeFriendAvatar(steamId);
            if (handle <= 0) handle = SteamFriends.GetMediumFriendAvatar(steamId);
            if (handle <= 0) handle = SteamFriends.GetSmallFriendAvatar(steamId);
            if (handle <= 0 || (handle == entry.handle && entry.texture != null)) return entry.texture;
            if (!SteamUtils.GetImageSize(handle, out uint width, out uint height) || width == 0 || height == 0 || width > 256 || height > 256) return entry.texture;
            byte[] rgba = new byte[width * height * 4];
            if (!SteamUtils.GetImageRGBA(handle, rgba, rgba.Length)) return entry.texture;
            // Steam 首行为图像顶部，Unity 原始纹理首行为底部。
            PausePlayerList.FlipAvatarRows(rgba, (int)width, (int)height);
            Texture2D texture = new Texture2D((int)width, (int)height, TextureFormat.RGBA32, false);
            texture.name = "YxModAvatar-" + userId;
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.LoadRawTextureData(rgba);
            texture.Apply(false, true);
            if (entry.texture != null) UnityEngine.Object.Destroy(entry.texture);
            entry.texture = texture;
            entry.handle = handle;
            return texture;
        }

        private static void Invalidate(ulong id)
        {
            if (avatars.TryGetValue(id.ToString(), out Avatar entry)) entry.nextCheck = 0f;
        }

        internal void Release()
        {
            if (userId == null) return;
            Avatar entry = avatars[userId];
            if (--entry.users == 0)
            {
                if (entry.texture != null) UnityEngine.Object.Destroy(entry.texture);
                avatars.Remove(userId);
                if (avatars.Count == 0)
                {
                    personaChanged.Dispose();
                    avatarLoaded.Dispose();
                    personaChanged = null;
                    avatarLoaded = null;
                }
            }
            userId = null;
        }
    }
}
