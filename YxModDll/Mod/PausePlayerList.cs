using System;
using System.Collections.Generic;
using System.Globalization;
using Multiplayer;
using Steamworks;
using UnityEngine;
using UnityEngine.UI;

namespace YxModDll.Mod
{
    [System.Reflection.Obfuscation(Exclude = true, Feature = "renaming,hidemethods", ApplyToMembers = true)]
    internal sealed class PausePlayerList : MonoBehaviour
    {
        private float rowHeight;
        private int nameFontSize, detailFontSize;
        private float nameHeight, detailHeight;
        private Font listFont;
        private const float CardGap = 8f;
        private readonly List<PausePlayerRow> rows = new List<PausePlayerRow>();
        private readonly Dictionary<string, Avatar> avatars = new Dictionary<string, Avatar>();
        private UpdatePlayerStatus[] slots = Array.Empty<UpdatePlayerStatus>();
        private RectTransform content;
        private ScrollRect scroll;
        private Text template, heading, emptyLabel, recentPlayersLabel;
        private List<SteamRecentlyPlayedWith.RecentPlayer> recentPlayers;
        private float nextRefresh;
        private string notice;
        private float noticeUntil;
        private bool lobbyLayout;
        private float lastLayoutWidth = -1f;
        private int playerCount;
        private readonly Sprite[] actionIcons = new Sprite[3];
        private Callback<PersonaStateChange_t> personaChanged;
        private Callback<AvatarImageLoaded_t> avatarLoaded;

        private sealed class Avatar
        {
            public int handle;
            public Texture2D texture;
            public float nextCheck;
        }

        public void Bind(UpdatePlayerStatus[] playerSlots)
        {
            slots = playerSlots;
            HideOriginalSlots();
            if (content == null) Build();
            Refresh();
        }

        private void HideOriginalSlots()
        {
            foreach (UpdatePlayerStatus slot in slots)
                if (slot != null && slot.gameObject.activeSelf) slot.gameObject.SetActive(false);
        }

        private void LateUpdate()
        {
            HideOriginalSlots();
            if (Time.unscaledTime >= nextRefresh) Refresh();
            if (content != null && Mathf.Abs(content.rect.width - lastLayoutWidth) > 0.5f) LayoutRows();
        }

        private void Build()
        {
            foreach (UpdatePlayerStatus slot in slots)
                if (slot != null && slot.PlayerSlotText != null) { template = slot.PlayerSlotText; break; }
            if (template == null)
            {
                Debug.LogWarning("[YxMod] 未找到 ESC 玩家列表字体");
                return;
            }
            Text levelText = FindLevelText(transform) ?? template;
            listFont = levelText.font;
            nameFontSize = NativeFontSize(levelText);
            detailFontSize = Mathf.Max(1, Mathf.RoundToInt(nameFontSize * 0.85f));
            nameHeight = Mathf.Ceil(nameFontSize * 1.4f);
            detailHeight = Mathf.Ceil(detailFontSize * 1.4f);
            rowHeight = nameHeight + detailHeight + 14f;
            GridCellScaler scaler = GetComponent<GridCellScaler>();
            // 大厅原版使用横向网格，关卡内暂停菜单使用较窄的名单区域。
            lobbyLayout = scaler != null || GetComponentInParent<MultiplayerLobbyMenu>() != null;
            foreach (LayoutGroup layout in GetComponents<LayoutGroup>()) layout.enabled = false;
            if (scaler != null) scaler.enabled = false;

            RectTransform panel = CreateRect("YxModPlayerList", transform);
            Stretch(panel, 0f, 0f, 0f, 0f);
            AddImage(panel, new Color(1f, 1f, 1f, 0.16f));
            const float recentPlayersWidth = 104f;
            const float recentPlayersRight = 16f;
            heading = CreateText("Heading", panel, 20, Color.black);
            Top(heading.rectTransform, 12f, 8f, recentPlayersRight + recentPlayersWidth + 8f, 28f);

            RectTransform recentPlayersRect = CreateRect("RecentPlayers", panel);
            recentPlayersRect.anchorMin = recentPlayersRect.anchorMax = Vector2.one;
            recentPlayersRect.pivot = Vector2.one;
            recentPlayersRect.anchoredPosition = new Vector2(-recentPlayersRight, -6f);
            recentPlayersRect.sizeDelta = new Vector2(recentPlayersWidth, 30f);
            Image recentPlayersBackground = AddImage(recentPlayersRect, new Color(1f, 1f, 1f, 0.62f));
            Button recentPlayersButton = recentPlayersRect.gameObject.AddComponent<Button>();
            recentPlayersButton.targetGraphic = recentPlayersBackground;
            recentPlayersButton.navigation = new Navigation { mode = Navigation.Mode.None };
            recentPlayersButton.onClick.AddListener(ToggleRecentPlayers);
            recentPlayersLabel = CreateText("Label", recentPlayersRect, 15, Color.black);
            recentPlayersLabel.alignment = TextAnchor.MiddleCenter;
            recentPlayersLabel.text = "最近一起玩过";
            Stretch(recentPlayersLabel.rectTransform, 4f, 0f, 4f, 0f);

            RectTransform scrollRoot = CreateRect("Scroll", panel);
            Stretch(scrollRoot, 8f, 44f, 8f, 28f);
            // 空白区域也能接收滚轮；实际裁切只由 Viewport 负责。
            AddImage(scrollRoot, Color.clear);
            scroll = scrollRoot.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = rowHeight;
            scroll.inertia = true;

            RectTransform viewport = CreateRect("Viewport", scrollRoot);
            Stretch(viewport, 0f, 0f, 20f, 0f);
            viewport.gameObject.AddComponent<RectMask2D>();
            content = CreateRect("Content", viewport);
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = Vector2.one;
            content.pivot = new Vector2(0.5f, 1f);
            content.sizeDelta = Vector2.zero;
            scroll.viewport = viewport;
            scroll.content = content;

            RectTransform track = CreateRect("Scrollbar", scrollRoot);
            track.anchorMin = new Vector2(1f, 0f);
            track.anchorMax = Vector2.one;
            track.pivot = new Vector2(1f, 0.5f);
            track.sizeDelta = new Vector2(14f, 0f);
            AddImage(track, new Color(1f, 1f, 1f, 0.32f));
            Scrollbar bar = track.gameObject.AddComponent<Scrollbar>();
            RectTransform sliding = CreateRect("SlidingArea", track);
            Stretch(sliding, 2f, 2f, 2f, 2f);
            RectTransform handle = CreateRect("Handle", sliding);
            Stretch(handle, 0f, 0f, 0f, 0f);
            bar.targetGraphic = AddImage(handle, new Color(1f, 1f, 1f, 0.92f));
            bar.handleRect = handle;
            bar.direction = Scrollbar.Direction.BottomToTop;
            bar.navigation = new Navigation { mode = Navigation.Mode.None };
            scroll.verticalScrollbar = bar;
            scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;

            emptyLabel = CreateText("Empty", viewport, detailFontSize, Color.black);
            Stretch(emptyLabel.rectTransform, 12f, 8f, 12f, 8f);
            emptyLabel.alignment = TextAnchor.UpperLeft;
            Text hint = CreateText("Hint", panel, 13, new Color(0f, 0f, 0f, 0.72f));
            hint.text = "滚轮浏览玩家列表";
            hint.rectTransform.anchorMin = Vector2.zero;
            hint.rectTransform.anchorMax = new Vector2(1f, 0f);
            hint.rectTransform.pivot = new Vector2(0.5f, 0f);
            hint.rectTransform.offsetMin = new Vector2(12f, 2f);
            hint.rectTransform.offsetMax = new Vector2(-12f, 26f);
        }

        internal static Text FindLevelText(Transform origin)
        {
            for (Transform parent = origin; parent != null; parent = parent.parent)
                foreach (LevelInformationBox box in parent.GetComponentsInChildren<LevelInformationBox>(true))
                    if (box.MaxPlayersText != null || box.LevelText != null) return box.MaxPlayersText != null ? box.MaxPlayersText : box.LevelText;
            foreach (LevelInformationBox box in Resources.FindObjectsOfTypeAll<LevelInformationBox>())
                if (box.gameObject.scene.IsValid() && (box.MaxPlayersText != null || box.LevelText != null))
                    return box.MaxPlayersText != null ? box.MaxPlayersText : box.LevelText;
            return null;
        }

        internal static int NativeFontSize(Text text)
            => text.fontSize;

        private PausePlayerRow CreateRow()
        {
            RectTransform root = CreateRect("Player", content);
            Image background = AddImage(root, Color.white);
            PausePlayerRow row = root.gameObject.AddComponent<PausePlayerRow>();
            row.targetGraphic = background;
            ColorBlock colors = row.colors;
            colors.normalColor = new Color(1f, 1f, 1f, 0.50f);
            colors.highlightedColor = new Color(1f, 1f, 1f, 0.92f);
            colors.pressedColor = new Color(0.85f, 0.85f, 0.85f, 0.92f);
            row.colors = colors;
            // 姓名保留第一行，身份文字和右侧图标共用第二行。
            row.navigation = new Navigation { mode = Navigation.Mode.None };
            RectTransform avatar = CreateRect("Avatar", root);
            avatar.anchorMin = avatar.anchorMax = new Vector2(0f, 1f);
            avatar.pivot = new Vector2(0f, 1f);
            avatar.anchoredPosition = new Vector2(6f, -8f);
            avatar.sizeDelta = new Vector2(40f, 40f);
            AddImage(avatar, new Color(1f, 1f, 1f, 0.66f));
            row.initial = CreateText("Initial", avatar, 21, Color.black);
            Stretch(row.initial.rectTransform, 0f, 0f, 0f, 0f);
            row.initial.alignment = TextAnchor.MiddleCenter;
            RectTransform photo = CreateRect("SteamAvatar", avatar);
            Stretch(photo, 0f, 0f, 0f, 0f);
            row.avatar = photo.gameObject.AddComponent<RawImage>();
            row.avatar.raycastTarget = false;
            row.avatar.enabled = false;
            row.title = CreateText("Name", root, nameFontSize, Color.black);
            row.title.horizontalOverflow = HorizontalWrapMode.Overflow;
            row.title.alignment = TextAnchor.MiddleLeft;
            row.detail = CreateText("Identity", root, detailFontSize, new Color(0f, 0f, 0f, 0.66f));
            row.addFriend = CreateActionButton("AddFriend", 0, row, false);
            row.profile = CreateActionButton("Profile", 1, row, false);
            row.kick = CreateActionButton("Kick", 2, row, true);
            row.addFriend.onClick.AddListener(() => OpenProfile(row, true));
            row.profile.onClick.AddListener(() => OpenProfile(row, false));
            row.kick.onClick.AddListener(() => KickPlayer(row.userId));
            return row;
        }

        private void Refresh()
        {
            bool showRecent = recentPlayers != null;
            nextRefresh = Time.unscaledTime + (showRecent ? 1f : 0.25f);
            if (content == null || (!showRecent && ChatManager.Instance == null)) return;
            var users = showRecent ? null : ChatManager.Instance.GetChatUserList();
            int count = showRecent ? recentPlayers.Count : users.Count;
            bool steamReady = SteamManager.Initialized;
            long now = showRecent ? DateTimeOffset.UtcNow.ToUnixTimeSeconds() : 0;
            var activeAvatars = new HashSet<string>();
            while (rows.Count < count) rows.Add(CreateRow());
            for (int i = 0; i < rows.Count; i++)
            {
                PausePlayerRow row = rows[i];
                row.gameObject.SetActive(i < count);
                if (i >= count) continue;

                string name;
                int number = i + 1;
                bool local = false;
                bool canKick = false;
                if (showRecent)
                {
                    var player = recentPlayers[i];
                    row.userId = null;
                    row.avatarId = player.steamId.m_SteamID.ToString();
                    name = steamReady ? SteamFriends.GetFriendPersonaName(player.steamId) : null;
                    if (string.IsNullOrEmpty(name) || name == "[unknown]") name = row.avatarId;
                    row.detail.text = FormatLastPlayed(player.lastPlayedAt, now);
                }
                else
                {
                    ChatUser user = users[i];
                    row.userId = user.XboxUserId;
                    Human human = FindHuman(row.userId);
                    name = string.IsNullOrEmpty(user.GamerTag) ? "加入中" : user.GamerTag;
                    if (human != null) number = UI.GetHumanListIndex(human, true);
                    local = human != null && human.player != null && human.player.host != null && human.player.host.isLocal;
                    bool host = human != null && human.player != null && NetGame.instance != null &&
                        human.player.host == (NetGame.isServer ? NetGame.instance.local : NetGame.instance.server);
                    row.detail.text = host ? "房主" : "玩家";
                    row.avatarId = ResolveSteamId(human, row.userId);
                    canKick = CanKick(human);
                }

                row.fullName = number + ". " + name;
                row.initial.text = StringInfo.GetNextTextElement(name);
                if (row.avatarId.Length > 0) activeAvatars.Add(row.avatarId);
                row.avatar.texture = GetAvatar(row.avatarId);
                bool hasProfile = steamReady && row.avatarId.Length > 0;
                row.profile.interactable = hasProfile;
                row.addFriend.interactable = hasProfile && !local && SteamFriends.GetFriendRelationship(new CSteamID(ulong.Parse(row.avatarId))) != EFriendRelationship.k_EFriendRelationshipFriend;
                row.kick.gameObject.SetActive(canKick);
                row.avatar.enabled = row.avatar.texture != null;
                row.initial.enabled = !row.avatar.enabled;
            }
            playerCount = count;
            LayoutRows();
            heading.text = (showRecent ? "最近一起玩过" : "玩家") + "  ·  " + count;
            emptyLabel.text = showRecent ? "暂无本游戏的同玩记录" : "等待玩家加入…";
            emptyLabel.gameObject.SetActive(count == 0);
            // 释放当前名单中已移除的头像。
            var removed = new List<string>();
            foreach (var pair in avatars)
            {
                if (!activeAvatars.Contains(pair.Key))
                { if (pair.Value.texture != null) Destroy(pair.Value.texture); removed.Add(pair.Key); }
            }
            foreach (string id in removed) avatars.Remove(id);
        }

        internal int ColumnCount(float width, bool lobby)
            => lobby ? Mathf.Max(2, Mathf.FloorToInt((width + CardGap) / (Mathf.Max(160f, 144f + detailFontSize * 2f) + CardGap))) : 2;

        private void LayoutRows()
        {
            lastLayoutWidth = content.rect.width;
            int columns = ColumnCount(lastLayoutWidth, lobbyLayout);
            for (int i = 0; i < playerCount; i++)
            {
                RectTransform card = (RectTransform)rows[i].transform;
                int column = i % columns;
                float top = (i / columns) * rowHeight;
                card.anchorMin = new Vector2((float)column / columns, 1f);
                card.anchorMax = new Vector2((float)(column + 1) / columns, 1f);
                card.pivot = new Vector2(0.5f, 1f);
                card.offsetMin = new Vector2(column == 0 ? 0f : CardGap / 2f, -top - rowHeight + 4f);
                card.offsetMax = new Vector2(column == columns - 1 ? 0f : -CardGap / 2f, -top);
            }
            content.sizeDelta = new Vector2(0f, ((playerCount + columns - 1) / columns) * rowHeight);
            for (int i = 0; i < playerCount; i++) LayoutActions(rows[i]);
        }

        internal static Human FindHuman(string userId)
        {
            foreach (Human human in Human.all)
                if (human != null && human.player != null && human.player.skinUserId == userId) return human;
            return null;
        }

        private Texture2D GetAvatar(string userId)
        {
            if (!SteamManager.Initialized || !ulong.TryParse(userId, out ulong id)) return null;
            EnsureAvatarCallbacks();
            CSteamID steamId = new CSteamID(id);
            if (!steamId.IsValid()) return null;
            if (!avatars.TryGetValue(userId, out Avatar entry))
            {
                entry = new Avatar();
                avatars.Add(userId, entry);
                SteamFriends.RequestUserInformation(steamId, false);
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
            FlipAvatarRows(rgba, (int)width, (int)height);
            Texture2D texture = new Texture2D((int)width, (int)height, TextureFormat.RGBA32, false);
            texture.name = "YxModAvatar-" + userId;
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.LoadRawTextureData(rgba);
            texture.Apply(false, true);
            if (entry.texture != null) Destroy(entry.texture);
            entry.texture = texture;
            entry.handle = handle;
            return texture;
        }

        internal static void FlipAvatarRows(byte[] rgba, int width, int height)
        {
            int stride = width * 4;
            for (int y = 0; y < height / 2; y++)
                for (int x = 0; x < stride; x++)
                {
                    int a = y * stride + x, b = (height - y - 1) * stride + x;
                    byte value = rgba[a]; rgba[a] = rgba[b]; rgba[b] = value;
                }
        }

        internal static string ResolveSteamId(Human human, string fallback)
        {
            NetHost host = human != null && human.player != null ? human.player.host : null;
            if (host != null && host.isLocal && SteamManager.Initialized) return SteamUser.GetSteamID().m_SteamID.ToString();
            if (host != null && host.connection is CSteamID remote && remote.IsValid()) return remote.m_SteamID.ToString();
            return ulong.TryParse(fallback, out ulong id) && new CSteamID(id).IsValid() ? id.ToString() : string.Empty;
        }

        internal static bool CanKick(Human human)
        {
            if (!NetGame.isServer || NetGame.instance == null || human == null || !Human.all.Contains(human) || human.player == null) return false;
            NetHost host = human.player.host;
            return host != null && !host.isLocal && host != NetGame.instance.local && host != NetGame.instance.server;
        }

        private void ToggleRecentPlayers()
        {
            if (recentPlayers != null)
                recentPlayers = null;
            else
            {
                if (!SteamManager.Initialized)
                {
                    ShowNotice("Steam 尚未就绪。");
                    return;
                }
                recentPlayers = SteamRecentlyPlayedWith.GetRecentPlayers();
            }

            recentPlayersLabel.text = recentPlayers != null ? "返回玩家列表" : "最近一起玩过";
            Refresh();
            scroll.StopMovement();
            scroll.verticalNormalizedPosition = 1f;
        }

        private static string FormatLastPlayed(int lastPlayedAt, long now)
        {
            if (lastPlayedAt <= 0) return "时间未知";
            long seconds = now - lastPlayedAt;
            if (seconds < 60) return "刚刚";
            if (seconds < 3600) return seconds / 60 + " 分钟前";
            if (seconds < 86400) return seconds / 3600 + " 小时前";
            return seconds / 86400 + " 天前";
        }

        private void OpenProfile(PausePlayerRow row, bool addFriend)
        {
            string id = row.avatarId;
            if (recentPlayers == null)
            {
                Human human = FindHuman(row.userId);
                if (human == null) { ShowNotice("玩家已离开，请重新选择。"); return; }
                id = ResolveSteamId(human, row.userId);
            }
            if (!SteamManager.Initialized || !ulong.TryParse(id, out ulong steamId)) { ShowNotice("Steam 资料暂未就绪。"); return; }
            if (addFriend)
            {
                if (steamId == SteamUser.GetSteamID().m_SteamID) return;
                UI_WanJia.OpenSteamFriendAdd(steamId);
            }
            else UI_WanJia.OpenSteamProfile(steamId);
        }

        private void KickPlayer(string userId)
        {
            Human human = FindHuman(userId);
            if (!CanKick(human)) { ShowNotice("只有房主可以踢出仍在房间内的其他玩家。"); return; }
            NetGame.instance.Kick(human.player.host);
        }

        private Button CreateActionButton(string name, int icon, PausePlayerRow row, bool destructive)
        {
            RectTransform rect = CreateRect(name, row.transform);
            Image image = AddImage(rect, Color.white);
            image.sprite = ActionIcon(icon);
            image.color = destructive ? new Color(0.65f, 0.12f, 0.12f) : new Color(0.18f, 0.18f, 0.18f);
            image.preserveAspect = true;
            Button button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            return button;
        }

        private void LayoutActions(PausePlayerRow row)
        {
            float right = 6f;
            if (row.kick.gameObject.activeSelf) { PlaceAction(row.kick, right); right += 24f; }
            PlaceAction(row.profile, right); right += 24f;
            PlaceAction(row.addFriend, right); right += 24f;
            Top(row.title.rectTransform, 54f, 5f, 6f, nameHeight);
            Top(row.detail.rectTransform, 54f, 5f + nameHeight, right + 2f, detailHeight);
            row.title.text = FitPlayerName(row.title, row.fullName);
        }

        private static string FitPlayerName(Text label, string text)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            var settings = label.GetGenerationSettings(Vector2.zero);
            float width = Mathf.Max(0f, label.rectTransform.rect.width) * label.pixelsPerUnit;
            if (label.cachedTextGeneratorForLayout.GetPreferredWidth(text, settings) <= width) return text;
            int[] starts = StringInfo.ParseCombiningCharacters(text);
            for (int i = starts.Length - 1; i > 0; i--)
            {
                string shortened = text.Substring(0, starts[i]) + "…";
                if (label.cachedTextGeneratorForLayout.GetPreferredWidth(shortened, settings) <= width) return shortened;
            }
            return "…";
        }

        private void PlaceAction(Button button, float right)
        {
            RectTransform rect = (RectTransform)button.transform;
            rect.anchorMin = rect.anchorMax = new Vector2(1f, 0f);
            rect.pivot = new Vector2(1f, 0.5f);
            rect.anchoredPosition = new Vector2(-right, 5f + detailHeight / 2f);
            rect.sizeDelta = new Vector2(22f, 22f);
        }

        // 小型矢量线稿转成 Sprite，不依赖字体是否包含图标字符。
        private Sprite ActionIcon(int kind)
        {
            if (actionIcons[kind] != null) return actionIcons[kind];
            const int size = 40;
            var pixels = new Color32[size * size];
            if (kind == 0)
            {
                for (int y = 0; y < size; y++) for (int x = 0; x < size; x++)
                    if (Mathf.Abs(Mathf.Sqrt((x - 13f) * (x - 13f) + (y - 11f) * (y - 11f)) - 5f) <= 1.3f)
                        pixels[(size - 1 - y) * size + x] = new Color32(255, 255, 255, 255);
                IconLine(pixels, 5, 31, 5, 25); IconLine(pixels, 5, 25, 10, 21);
                IconLine(pixels, 10, 21, 17, 21); IconLine(pixels, 17, 21, 21, 25);
                IconLine(pixels, 5, 31, 20, 31); IconLine(pixels, 28, 18, 28, 31); IconLine(pixels, 22, 24, 34, 24);
            }
            else if (kind == 1)
            {
                IconLine(pixels, 6, 10, 6, 32); IconLine(pixels, 6, 32, 28, 32);
                IconLine(pixels, 6, 10, 18, 10); IconLine(pixels, 28, 32, 28, 22);
                IconLine(pixels, 17, 23, 33, 7); IconLine(pixels, 24, 7, 33, 7); IconLine(pixels, 33, 7, 33, 16);
            }
            else
            {
                IconLine(pixels, 6, 7, 6, 33); IconLine(pixels, 6, 7, 20, 7);
                IconLine(pixels, 6, 33, 20, 33); IconLine(pixels, 20, 7, 20, 12); IconLine(pixels, 20, 28, 20, 33);
                IconLine(pixels, 15, 20, 35, 20); IconLine(pixels, 28, 13, 35, 20); IconLine(pixels, 28, 27, 35, 20);
            }
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            texture.name = "YxModPlayerAction-" + kind;
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.SetPixels32(pixels); texture.Apply(false, true);
            actionIcons[kind] = Sprite.Create(texture, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f));
            return actionIcons[kind];
        }

        private static void IconLine(Color32[] pixels, float ax, float ay, float bx, float by)
        {
            float dx = bx - ax, dy = by - ay;
            for (int y = 0; y < 40; y++) for (int x = 0; x < 40; x++)
            {
                float t = Mathf.Clamp01(((x - ax) * dx + (y - ay) * dy) / (dx * dx + dy * dy));
                float distance = Mathf.Sqrt(Mathf.Pow(x - ax - t * dx, 2f) + Mathf.Pow(y - ay - t * dy, 2f));
                if (distance <= 1.6f) pixels[(39 - y) * 40 + x] = new Color32(255, 255, 255, (byte)(255f * Mathf.Clamp01(2f - distance)));
            }
        }

        private void EnsureAvatarCallbacks()
        {
            if (personaChanged == null) personaChanged = Callback<PersonaStateChange_t>.Create(OnPersonaChanged);
            if (avatarLoaded == null) avatarLoaded = Callback<AvatarImageLoaded_t>.Create(OnAvatarLoaded);
        }

        private void OnPersonaChanged(PersonaStateChange_t change) => InvalidateAvatar(change.m_ulSteamID.ToString());
        private void OnAvatarLoaded(AvatarImageLoaded_t change) => InvalidateAvatar(change.m_steamID.m_SteamID.ToString());
        private void InvalidateAvatar(string id)
        {
            if (avatars.TryGetValue(id, out Avatar entry)) { entry.nextCheck = 0f; nextRefresh = 0f; }
        }

        private void ShowNotice(string text) { notice = text; noticeUntil = Time.unscaledTime + 5f; }
        private void OnGUI()
        {
            if (Time.unscaledTime >= noticeUntil) return;
            int previousDepth = GUI.depth;
            using (UI.BeginGuiScale())
            {
                GUI.depth = -200;
                UI.EnsureStyles();
                UI.LabelAt(16f, UI.GuiScreenHeight - 70f, UI.GuiScreenWidth - 32f, 54f, notice, UI.SetLabelStyle_JuZhong());
            }
            GUI.depth = previousDepth;
        }

        private void OnDestroy()
        {
            personaChanged?.Dispose();
            avatarLoaded?.Dispose();
            foreach (Avatar avatar in avatars.Values) if (avatar.texture != null) Destroy(avatar.texture);
            avatars.Clear();
            foreach (Sprite icon in actionIcons)
                if (icon != null) { Destroy(icon.texture); Destroy(icon); }
        }

        private static RectTransform CreateRect(string name, Transform parent)
        {
            RectTransform rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            return rect;
        }

        private static void Stretch(RectTransform rect, float left, float top, float right, float bottom)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(left, bottom);
            rect.offsetMax = new Vector2(-right, -top);
        }

        private static void Top(RectTransform rect, float left, float top, float right, float height)
        {
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(0.5f, 1f);
            rect.offsetMin = new Vector2(left, -top - height);
            rect.offsetMax = new Vector2(-right, -top);
        }

        private static Image AddImage(RectTransform rect, Color color)
        {
            Image image = rect.gameObject.AddComponent<Image>();
            image.color = color;
            return image;
        }

        private Text CreateText(string name, Transform parent, int size, Color color)
        {
            Text text = CreateRect(name, parent).gameObject.AddComponent<Text>();
            text.font = listFont;
            text.fontStyle = FontStyle.Normal;
            text.fontSize = size;
            text.color = color;
            text.alignment = TextAnchor.MiddleLeft;
            text.supportRichText = false;
            text.raycastTarget = false;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Truncate;
            return text;
        }
    }

    [System.Reflection.Obfuscation(Exclude = true, Feature = "renaming,hidemethods", ApplyToMembers = true)]
    internal sealed class PausePlayerRow : Selectable
    {
        internal string userId, avatarId, fullName;
        internal Text title, detail, initial;
        internal RawImage avatar;
        internal Button addFriend, profile, kick;
    }
}
