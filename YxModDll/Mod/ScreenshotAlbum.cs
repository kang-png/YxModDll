using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Multiplayer;
using Steamworks;
using UnityEngine;
using UnityEngine.UI;
using YxModDll.Patches;
using Object = UnityEngine.Object;

namespace YxModDll.Mod
{
    [Obfuscation(Exclude = true, Feature = "renaming,hidemethods", ApplyToMembers = true)]
    internal sealed class ScreenshotAlbum : MenuTransition
    {
        private static bool installed;
        private static Sprite icon;
        private MenuTransition source;
        private readonly List<FileInfo> files = new List<FileInfo>();
        private readonly List<ScreenshotOutline> outlines = new List<ScreenshotOutline>();
        private readonly List<SteamAvatarSlot> avatars = new List<SteamAvatarSlot>();
        private readonly List<string> displayNames = new List<string>();
        private float nextNameRefresh;
        private Vector2 scroll, pan;
        private Texture2D photo;
        private ScreenshotPose pose;
        private string selected, status;
        private float zoom, namesUntil;
        private int maskWidth, maskHeight, pinned = -1;
        private bool showInfo;
        private int contextPlayer = -1;
        private Vector2 contextAnchor;
        private Rect photoRect;
        private GUIStyle labelStyle, titleStyle, actionStyle, fileStyle, captionStyle, mapStyle;
        private Rect cachedFooter;
        private Vector2 footerScreen;
        private string mapText, positionText, timeText;
        private float uiScale;
        private bool subscribed;
        private CallResult<RemoteStorageSubscribePublishedFileResult_t> subscription;
        private const float WorkshopRowHeight = 40;
        private bool HasWorkshopItem => pose != null && pose.HasMapInfo && pose.WorkshopId != 0
            && pose.WorkshopId != ulong.MaxValue && SteamManager.Initialized;

        internal static void Install()
        {
            if (installed) return;
            new Harmony("YxMod.ScreenshotAlbum").Patch(AccessTools.Method(typeof(MenuTransition), "OnGotFocus"),
                postfix: new HarmonyMethod(typeof(ScreenshotAlbum), nameof(AddLauncher)));
            installed = true;
        }

        private static void AddLauncher(MenuTransition __instance)
        {
            if (!(__instance is PauseMenu) && !(__instance is MultiplayerPauseMenu)) return;
            var buttons = __instance.GetComponentsInChildren<Button>(true);
            if (buttons.Any(b => b.name == "YxModAlbumButton")) return;
            var basis = buttons.FirstOrDefault(b => Enumerable.Range(0, b.onClick.GetPersistentEventCount())
                .Any(i => b.onClick.GetPersistentMethodName(i) == "ResumeClick"));
            if (basis == null) return;

            var album = __instance.transform.parent.GetComponentInChildren<ScreenshotAlbum>(true);
            if (album == null)
            {
                var page = new GameObject("ScreenshotAlbum", typeof(RectTransform), typeof(CanvasGroup));
                page.SetActive(false);
                page.transform.SetParent(__instance.transform.parent, false);
                album = page.AddComponent<ScreenshotAlbum>();
            }
            var button = Object.Instantiate(basis, basis.transform.parent, false);
            button.name = "YxModAlbumButton";
            button.onClick = new Button.ButtonClickedEvent(); // Drop the prefab's persistent ResumeClick.
            button.onClick.AddListener(() =>
            {
                if (!MenuSystem.CanInvoke) return;
                album.source = __instance;
                __instance.TransitionForward<ScreenshotAlbum>(0f, 0.12f);
            });
            foreach (Transform child in button.transform) child.gameObject.SetActive(false);
            var rect = (RectTransform)button.transform;
            var row = new GameObject("AlbumRow", typeof(RectTransform), typeof(LayoutElement));
            row.transform.SetParent(basis.transform.parent, false);
            row.transform.SetSiblingIndex(basis.transform.GetSiblingIndex());
            var layout = row.GetComponent<LayoutElement>();
            layout.minHeight = layout.preferredHeight = 60;
            rect.SetParent(row.transform, false);
            rect.anchorMin = rect.anchorMax = Vector2.up;
            rect.pivot = Vector2.up;
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = new Vector2(66, 56);
            var glyph = new GameObject("AlbumIcon", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            glyph.transform.SetParent(rect, false);
            glyph.rectTransform.sizeDelta = new Vector2(40, 40);
            glyph.sprite = GetIcon();
            glyph.raycastTarget = false;
            button.gameObject.SetActive(true);
            if (basis.navigation.mode == Navigation.Mode.Explicit)
            {
                var n = button.navigation;
                n.selectOnDown = basis;
                button.navigation = n;
                n = basis.navigation;
                n.selectOnUp = button;
                basis.navigation = n;
            }
        }

        private static Sprite GetIcon()
        {
            if (icon != null) return icon;
            // Two stacked photo frames, a sun and a mountain. Transparent outside the frames.
            const int size = 32;
            var pixels = new Color32[size * size];
            var ink = new Color32(43, 43, 43, 255);
            var paper = new Color32(255, 255, 255, 255);
            for (int y = 3; y < 29; y++)
                for (int x = 1; x < 31; x++)
                {
                    bool back = x <= 25 && y >= 8;
                    bool front = x >= 6 && y <= 24;
                    if (!back && !front) continue;
                    bool dark = front ? x < 8 || x > 28 || y < 5 || y > 22
                        || (x-23)*(x-23) + (y-18)*(y-18) <= 5
                        || y < Mathf.Max(17 - Mathf.Abs(x-14), 13 - Mathf.Abs(x-24)) : x < 3 || y > 26 || x >= 24;
                    pixels[y * size + x] = dark ? ink : paper;
                }
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            icon = Sprite.Create(tex, new Rect(0, 0, size, size), Vector2.one * 0.5f);
            return icon;
        }

        public override void OnGotFocus()
        {
            base.OnGotFocus();
            RefreshFiles();
        }

        public override void ApplyMenuEffects()
        {
            if (source != null) source.ApplyMenuEffects();
            else MenuCameraEffects.FadeInPauseMenu();
        }

        public override void OnBack()
        {
            if (contextPlayer >= 0) { contextPlayer = -1; return; }
            if (selected != null) { ClosePhoto(); return; }
            if (source is MultiplayerPauseMenu) TransitionBack<MultiplayerPauseMenu>();
            else TransitionBack<PauseMenu>();
        }

        private void OnDisable() => ClosePhoto();

        private void ClosePhoto()
        {
            subscription?.Cancel();
            subscription = null;
            subscribed = false;
            if (photo != null) Destroy(photo);
            foreach (var o in outlines) Destroy(o.Border);
            foreach (var slot in avatars) slot.Release();
            outlines.Clear(); avatars.Clear(); displayNames.Clear(); nextNameRefresh = 0;
            contextPlayer = -1; photoRect = Rect.zero; photo = null; pose = null; selected = null; status = null;
            footerScreen = Vector2.zero;
            showInfo = false; pan = Vector2.zero; zoom = 1; namesUntil = -1; pinned = -1;
        }

        private void RefreshFiles()
        {
            files.Clear();
            status = null;
            try
            {
                var folder = new DirectoryInfo(SteamOverlayFallbackScreenshot.ResolveSteamScreenshotFolder());
                if (!folder.Exists) return;
                // JPGs need a full decode. Only list those verified during this session.
                foreach (var file in folder.EnumerateFiles("*.png").OrderByDescending(f => f.LastWriteTimeUtc))
                {
                    try
                    {
                        using var stream = file.Open(FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                        if (ScreenshotPose.ReadPng(stream) != null) files.Add(file);
                    }
                    catch (Exception ex) when (ex is IOException || ex is InvalidDataException || ex is FormatException || ex is UnauthorizedAccessException)
                    { /* A broken or still-being-written file has no readable entry. */ }
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { status = ex.Message; }
        }

        private void Open(FileInfo file)
        {
            ClosePhoto();
            try
            {
                byte[] bytes = File.ReadAllBytes(file.FullName);
                pose = ScreenshotPose.ReadPng(bytes);
                bool jpeg = bytes.Length >= 2 && bytes[0] == 0xff && bytes[1] == 0xd8;
                if (pose == null && !jpeg) throw new InvalidDataException("这张图片没有 YxMod 截图信息");
                photo = new Texture2D(2, 2, TextureFormat.RGBA32, false, false);
                if (!ImageConversion.LoadImage(photo, bytes, !jpeg)) throw new InvalidDataException("图片解码失败");
                if (jpeg)
                {
                    byte[] data = ScreenshotWatermark.Read(photo.GetRawTextureData(), photo.width, photo.height);
                    if (data == null) throw new InvalidDataException("未读到完整姿势，请使用新版 YxMod 截取的 Steam 原图");
                    pose = ScreenshotPose.Decode(data);
                    photo.Apply(false, true);
                    if (!files.Any(f => string.Equals(Path.ChangeExtension(f.FullName, null),
                        Path.ChangeExtension(file.FullName, null), StringComparison.OrdinalIgnoreCase)))
                        files.Insert(0, file);
                }
                selected = file.Name;
                if (HasWorkshopItem) subscribed = UI_HuanTu.IsWorkshopSubscribed(new PublishedFileId_t(pose.WorkshopId));
                // The lobby can replace its map repository while the album is open.
                try { mapText = pose.ResolveMapTitle(); }
                catch (Exception ex)
                {
                    Debug.LogWarning("[YxMod] 相册地图名：" + ex.GetBaseException().Message);
                    mapText = null;
                }
                if (string.IsNullOrWhiteSpace(mapText))
                    mapText = pose.WorkshopId != 0 ? $"工坊地图 {pose.WorkshopId}" :
                        pose.LevelNumber >= 0 ? $"关卡 {pose.LevelNumber}" : "地图名称未记录";
                positionText = pose.HasMapInfo ? $"拍摄坐标  {pose.CameraPosition:F2}" : "拍摄坐标未记录";
                timeText = PhotoTime(file, pose.CaptureUnixSeconds);
                float scale = Mathf.Min(1, 1024f / Mathf.Max(photo.width, photo.height));
                maskWidth = Mathf.Max(1, Mathf.RoundToInt(photo.width * scale));
                maskHeight = Mathf.Max(1, Mathf.RoundToInt(photo.height * scale));
                if (pose.Players.Count != 0) ScreenshotOutline.Build(pose, maskWidth, maskHeight, outlines);
                else status = "这张照片没有记录人物姿势";
            }
            catch (Exception ex)
            {
                if (selected == null) ClosePhoto();
                status = ex.GetBaseException().Message;
                Debug.LogWarning("[YxMod] 相册：" + status);
            }
            finally
            {
                foreach (var outline in outlines)
                {
                    avatars.Add(new SteamAvatarSlot());
                    displayNames.Add(outline.LegacyName ?? "未知玩家");
                }
            }
        }

        private static string PhotoTime(FileInfo file, long seconds)
        {
            const string format = "yyyy-MM-dd HH:mm:ss";
            if (seconds > 0) return "拍摄时间  " + DateTimeOffset.FromUnixTimeSeconds(seconds).ToLocalTime().ToString(format);
            string prefix = Path.GetFileNameWithoutExtension(file.Name).Split('_')[0];
            if (DateTime.TryParseExact(prefix, "yyyyMMddHHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
                return "拍摄时间  " + date.ToString(format);
            return "文件修改时间  " + file.LastWriteTime.ToString(format);
        }

        protected override void Update()
        {
            base.Update();
            if (photo != null && contextPlayer < 0 && MenuSystem.instance.activeMenu == this && Input.GetMouseButtonDown(1))
                OpenPersonMenu(ScreenPointer);
            if (photo != null && Time.unscaledTime >= nextNameRefresh)
            {
                nextNameRefresh = Time.unscaledTime + 1f;
                if (HasWorkshopItem && subscription == null)
                    subscribed = UI_HuanTu.IsWorkshopSubscribed(new PublishedFileId_t(pose.WorkshopId));
                for (int i = 0; i < outlines.Count; i++)
                    if (outlines[i].SteamId != 0) displayNames[i] = PausePlayerList.AlbumPlayerName(outlines[i].SteamId);
            }
            if (photo != null && Patcher_NameTag.ViewNamesPressed && Time.unscaledTime >= namesUntil)
                namesUntil = Time.unscaledTime + Patcher_NameTag.NameDisplaySeconds;
        }

        private void OnGUI()
        {
            if (MenuSystem.instance == null || MenuSystem.instance.activeMenu != this) return;
            Rect screen = new Rect(0, 0, Screen.width, Screen.height);
            var matrix = GUI.matrix;
            var color = GUI.color;
            int depth = GUI.depth;
            try
            {
                GUI.matrix = Matrix4x4.identity;
                GUI.depth = -1000;
                GUI.color = Color.white;
                uiScale = Mathf.Clamp(Mathf.Min(screen.width / 1200f, screen.height / 720f), 0.70f, 2f);
                PrepareStyles();
                if (photo == null)
                {
                    ScaleChrome();
                    DrawFiles(new Rect(0, 0, screen.width / uiScale, screen.height / uiScale));
                }
                else DrawPhoto(screen);
            }
            finally { GUI.matrix = matrix; GUI.color = color; GUI.depth = depth; }
        }

        private void ScaleChrome() => GUI.matrix = Matrix4x4.Scale(new Vector3(uiScale, uiScale, 1));

        private void PrepareStyles()
        {
            if (labelStyle != null) return;
            var native = source != null ? PausePlayerList.FindLevelText(source.transform) : null;
            labelStyle = new GUIStyle(GUI.skin.label)
            {
                font = native != null ? native.font : GUI.skin.font, fontSize = 21,
                alignment = TextAnchor.MiddleLeft, padding = new RectOffset(), richText = false,
                wordWrap = false, clipping = TextClipping.Clip
            };
            labelStyle.normal.textColor = Color.black;
            titleStyle = new GUIStyle(labelStyle) { fontSize = 52 };
            titleStyle.normal.textColor = Color.white;
            actionStyle = new GUIStyle(labelStyle) { fontSize = 22, alignment = TextAnchor.MiddleCenter };
            fileStyle = new GUIStyle(labelStyle) { fontSize = 24, padding = new RectOffset(16, 12, 0, 0) };
            captionStyle = new GUIStyle(labelStyle) { fontSize = 19, alignment = TextAnchor.MiddleRight };
            mapStyle = new GUIStyle(captionStyle) { fontStyle = FontStyle.Bold, wordWrap = true };
        }

        private static void Fill(Rect r, Color color)
        {
            if (Event.current.type != EventType.Repaint) return;
            var old = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = old;
        }

        private static bool MenuAction(Rect r, string text, GUIStyle style)
        {
            bool hovered = r.Contains(Event.current.mousePosition);
            bool clicked = GUI.Button(r, GUIContent.none, GUIStyle.none);
            Fill(r, hovered ? Color.white : new Color(1, 1, 1, 0.70f));
            style.normal.textColor = Color.black;
            GUI.Label(r, text, style);
            return clicked;
        }

        private void DrawFiles(Rect screen)
        {
            float margin = Mathf.Clamp(screen.width * 0.10f, 24, 150);
            float width = screen.width - margin * 2;
            float left = Mathf.Clamp(width * 0.28f, 140, 290);
            float x = margin + left + 28;
            float top = Mathf.Max(28, screen.height * 0.17f);
            float rightWidth = Mathf.Max(90, screen.width - margin - x);
            GUI.Label(new Rect(margin, top, left, 58), "截图相册", titleStyle);
            float y = top + 76;
            if (MenuAction(new Rect(margin, y, left, 50), "打开 PNG / JPG", fileStyle))
            {
                string path = Emoji.EmojiManager.PickImagePath("查看截图", "截图 (PNG/JPG)\0*.png;*.jpg;*.jpeg\0");
                if (!string.IsNullOrEmpty(path)) Open(new FileInfo(path));
                return;
            }
            if (MenuAction(new Rect(margin, y + 58, left, 50), "打开截图文件夹", fileStyle))
            {
                try
                {
                    var folder = Directory.CreateDirectory(SteamOverlayFallbackScreenshot.ResolveSteamScreenshotFolder());
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(folder.FullName) { UseShellExecute = true })?.Dispose();
                }
                catch (Exception ex) { status = "打开截图文件夹失败：" + ex.GetBaseException().Message; }
            }
            if (MenuAction(new Rect(margin, y + 116, left, 50), "刷新列表", fileStyle)) RefreshFiles();
            if (MenuAction(new Rect(margin, y + 174, left, 50), "返回", fileStyle)) { OnBack(); return; }

            var heading = new Rect(x, top, rightWidth, 50);
            Fill(heading, new Color(1, 1, 1, 0.78f));
            GUI.Label(new Rect(x + 15, top, rightWidth - 30, 50), $"截图文件（{files.Count}）", labelStyle);
            var view = new Rect(x, heading.yMax + 5, rightWidth, Mathf.Max(44, screen.height - top - 116));
            if (status != null || files.Count == 0)
            {
                var note = new Rect(view.x, view.y, view.width, 46);
                Fill(note, new Color(1, 1, 1, 0.80f));
                GUI.Label(new Rect(note.x + 14, note.y, note.width - 28, note.height), status ?? "可打开本地 PNG 或从 Steam 下载的 JPG 原图", labelStyle);
                view.yMin += 51;
            }
            const int rowHeight = 48;
            float listHeight = files.Count * (float)rowHeight;
            var rows = new Rect(0, 0, view.width - (listHeight > view.height ? 20 : 0), listHeight);
            scroll = GUI.BeginScrollView(view, scroll, rows);
            int first = Mathf.Max(0, (int)(scroll.y / rowHeight));
            int last = Mathf.Min(files.Count, first + Mathf.CeilToInt(view.height / rowHeight) + 1);
            FileInfo chosen = null;
            for (int i = first; i < last; i++)
                if (MenuAction(new Rect(0, i * rowHeight, rows.width, rowHeight - 4), files[i].Name, fileStyle)) chosen = files[i];
            GUI.EndScrollView();
            if (chosen != null) Open(chosen);
        }

        private static Vector2 ScreenPointer
        {
            get { var mouse = Input.mousePosition; return new Vector2(mouse.x, Screen.height - mouse.y); }
        }

        private int HitPlayer(Vector2 pointer, int start = 0)
        {
            if (!photoRect.Contains(pointer) || pointer.y <= 52 * uiScale ||
                (HasWorkshopItem && cachedFooter.Contains(pointer / uiScale))) return -1;
            int x = Mathf.FloorToInt((pointer.x - photoRect.x) * maskWidth / photoRect.width);
            int y = maskHeight - 1 - Mathf.FloorToInt((pointer.y - photoRect.y) * maskHeight / photoRect.height);
            for (int i = start; i < outlines.Count; i++)
                if (outlines[i].Contains(x, y)) return i;
            return -1;
        }

        private bool OpenPersonMenu(Vector2 pointer)
        {
            int hit = pinned >= 0 && HitPlayer(pointer, pinned) == pinned ? pinned : HitPlayer(pointer);
            if (hit < 0) return false;
            contextPlayer = hit;
            contextAnchor = pointer / uiScale;
            return true;
        }

        private void DrawPhoto(Rect screen)
        {
            var e = Event.current;
            var size = new Vector2(photo.width, photo.height);
            float width = screen.width / uiScale, height = screen.height / uiScale;
            var footer = FooterRect(width, height);
            bool overMap = HasWorkshopItem && footer.Contains(e.mousePosition / uiScale);
            if (!overMap && contextPlayer < 0 && e.mousePosition.y > 52 * uiScale)
            {
                if (e.type == EventType.ScrollWheel)
                {
                    float next = Mathf.Clamp(zoom * Mathf.Pow(1.15f, -e.delta.y), 0.05f, 8f);
                    var anchor = e.mousePosition - screen.center;
                    pan = anchor + (pan - anchor) * (next / zoom);
                    zoom = next;
                    e.Use();
                }
                else if (e.type == EventType.MouseDrag && e.button == 0) { pan += e.delta; e.Use(); }
            }
            size *= zoom;
            var limit = Vector2.Max(Vector2.zero, (size - screen.size) * 0.5f);
            pan.x = Mathf.Clamp(pan.x, -limit.x, limit.x);
            pan.y = Mathf.Clamp(pan.y, -limit.y, limit.y);
            var origin = screen.center + pan - size * 0.5f;
            var rect = new Rect(Mathf.Round(origin.x), Mathf.Round(origin.y), size.x, size.y);
            UI.DrawImage(ref rect, photo, ScaleMode.StretchToFill, false);
            bool labels = namesUntil > Time.unscaledTime;
            photoRect = rect;
            int hit = HitPlayer(ScreenPointer);
            if (e.type == EventType.MouseDown && e.button == 1 && OpenPersonMenu(e.mousePosition)) e.Use();
            if (!overMap && contextPlayer < 0 && e.type == EventType.MouseDown && e.button == 0 &&
                rect.Contains(e.mousePosition) && e.mousePosition.y > 52 * uiScale)
            {
                pinned = HitPlayer(e.mousePosition, pinned + 1);
                e.Use();
            }
            if (contextPlayer >= 0) hit = contextPlayer;
            else if (pinned >= 0) hit = pinned;
            for (int i = outlines.Count - 1; i >= 0; i--)
            {
                if (!labels && hit != i) continue;
                var o = outlines[i];
                var b = o.Bounds;
                var box = new Rect(rect.x + rect.width * b.x / maskWidth, rect.y + rect.height * (maskHeight - b.yMax) / maskHeight,
                    rect.width * b.width / maskWidth, rect.height * b.height / maskHeight);
                if (!screen.Overlaps(box)) continue;
                UI.DrawImage(ref box, o.Border, ScaleMode.StretchToFill);
                DrawIdentity(i, box);
            }
            ScaleChrome();
            var menu = new Rect(Mathf.Clamp(contextAnchor.x, 0, width - 156), Mathf.Clamp(contextAnchor.y, 0, height - 84), 156, 84);
            if (contextPlayer >= 0 && e.type == EventType.MouseDown && !menu.Contains(e.mousePosition))
            {
                contextPlayer = -1;
                e.Use();
            }
            bool enabled = GUI.enabled;
            if (contextPlayer >= 0) GUI.enabled = false;
            if (MenuAction(new Rect(14, 12, 110, 38), "返回列表", actionStyle)) { ClosePhoto(); return; }
            if (MenuAction(new Rect(130, 12, 82, 38), "100%", actionStyle)) { zoom = 1; pan = Vector2.zero; }
            if (MenuAction(new Rect(218, 12, 110, 38), "适应窗口", actionStyle))
            { zoom = Mathf.Min(screen.width / photo.width, screen.height / photo.height); pan = Vector2.zero; }
            if (MenuAction(new Rect(334, 12, 90, 38), "详情", actionStyle)) showInfo = !showInfo;

            GUI.enabled = enabled;
            string details = showInfo ? selected + $"   {photo.width} × {photo.height}   {zoom:P0}" : null;
            if (showInfo && pose.HasMapInfo)
                details += $"\n朝向  {pose.CameraRotation.eulerAngles:F1}°" + (pose.WorkshopId == 0 ? "" : $"   工坊 ID  {pose.WorkshopId}");
            if (!string.IsNullOrEmpty(status)) details = string.IsNullOrEmpty(details) ? status : details + "\n" + status;
            if (!string.IsNullOrEmpty(details))
            {
                var panel = new Rect(14, 56, Mathf.Min(525, width - 28), 76);
                Fill(panel, new Color(1, 1, 1, 0.92f));
                GUI.Label(new Rect(panel.x + 12, panel.y, panel.width - 24, panel.height), details, labelStyle);
            }

            Fill(footer, new Color(1, 1, 1, 0.89f));
            var line = new Rect(footer.x + 12, footer.y + 4, footer.width - 24, footer.height - 55 - (HasWorkshopItem ? WorkshopRowHeight : 0));
            GUI.Label(line, mapText, mapStyle);
            line.y = line.yMax;
            line.height = 24;
            GUI.Label(line, positionText, captionStyle);
            line.y += 24;
            GUI.Label(line, timeText, captionStyle);
            if (HasWorkshopItem)
            {
                var subscribe = new Rect(line.x, line.yMax + 2, (line.width - 6) * 0.43f, 34);
                var view = new Rect(subscribe.xMax + 6, subscribe.y, line.xMax - subscribe.xMax - 6, subscribe.height);
                GUI.enabled = enabled && contextPlayer < 0 && !subscribed && subscription == null;
                if (MenuAction(subscribe, subscription != null ? "订阅中…" : subscribed ? "已订阅" : "订阅地图", actionStyle))
                    SubscribeMap();
                GUI.enabled = enabled && contextPlayer < 0;
                if (MenuAction(view, "在工坊中查看", actionStyle))
                {
                    if (UI_WanJia.IsSteamOverlayAvailable()) WorkshopUpload.ShowWorkshopItem(pose.WorkshopId);
                    else Application.OpenURL("https://steamcommunity.com/sharedfiles/filedetails/?id=" + pose.WorkshopId);
                }
                GUI.enabled = enabled;
            }
            if (contextPlayer < 0) return;
            var person = outlines[contextPlayer];
            Fill(menu, Color.white);
            GUI.enabled = enabled && person.SteamId != 0;
            bool profile = MenuAction(new Rect(menu.x, menu.y, menu.width, 40), "查看资料", actionStyle);
            GUI.enabled = enabled;
            if (profile)
            {
                contextPlayer = -1;
                UI_WanJia.OpenSteamProfile(person.SteamId);
            }
            else if (MenuAction(new Rect(menu.x, menu.y + 43, menu.width, 40), "收藏姿势", actionStyle))
            {
                contextPlayer = -1;
                status = HumanAnimator.FavoritePose.Save(pose, person.Player);
            }
        }

        private Rect FooterRect(float width, float height)
        {
            if (footerScreen == new Vector2(width, height)) return cachedFooter;
            var map = new GUIContent(mapText);
            float textWidth = Mathf.Max(mapStyle.CalcSize(map).x,
                Mathf.Max(captionStyle.CalcSize(new GUIContent(positionText)).x, captionStyle.CalcSize(new GUIContent(timeText)).x));
            float panelWidth = Mathf.Min(Mathf.Max(Mathf.Ceil(textWidth) + 26, HasWorkshopItem ? 278 : 0), Mathf.Min(510, width - 28));
            float panelHeight = 55 + Mathf.Clamp(mapStyle.CalcHeight(map, panelWidth - 24), 25, height * 0.25f);
            if (HasWorkshopItem) panelHeight += WorkshopRowHeight;
            footerScreen = new Vector2(width, height);
            cachedFooter = new Rect(width - 14 - panelWidth, height - Mathf.Max(14, height * 0.05f + 8) - panelHeight, panelWidth, panelHeight);
            return cachedFooter;
        }

        private void SubscribeMap()
        {
            try
            {
                if (!SteamAPI.IsSteamRunning()) { status = "Steam 未运行，无法订阅地图"; return; }
                var call = SteamUGC.SubscribeItem(new PublishedFileId_t(pose.WorkshopId));
                if (call == SteamAPICall_t.Invalid) { status = "订阅请求发送失败，请重试"; return; }
                subscription = CallResult<RemoteStorageSubscribePublishedFileResult_t>.Create(OnMapSubscribed);
                subscription.Set(call);
                status = null;
            }
            catch (Exception ex)
            {
                subscription?.Cancel();
                subscription = null;
                status = "订阅失败：" + ex.GetBaseException().Message;
            }
        }

        private void OnMapSubscribed(RemoteStorageSubscribePublishedFileResult_t result, bool ioFailure)
        {
            subscription = null;
            if (!HasWorkshopItem) return;
            subscribed = !ioFailure && result.m_eResult == EResult.k_EResultOK && result.m_nPublishedFileId.m_PublishedFileId == pose.WorkshopId;
            if (!subscribed) status = ioFailure ? "Steam 连接失败，请重试" : "订阅失败：" + result.m_eResult;
        }

        private void DrawIdentity(int i, Rect player)
        {
            var o = outlines[i];
            string name = displayNames[i];
            Texture avatar = null;
            if (o.SteamId != 0)
            {
                avatar = avatars[i].Get(o.SteamId.ToString());
            }
            ScaleChrome();
            float screenWidth = Screen.width / uiScale, screenHeight = Screen.height / uiScale;
            float width = Mathf.Clamp(labelStyle.CalcSize(new GUIContent(name)).x + (avatar != null ? 43 : 18), 74, screenWidth);
            var tag = new Rect(Mathf.Clamp(player.center.x / uiScale - width / 2, 0, screenWidth - width),
                player.yMax / uiScale + 5, width, 32);
            var footer = FooterRect(screenWidth, screenHeight);
            if (tag.Overlaps(footer)) tag.x = Mathf.Max(0, footer.x - tag.width - 5);
            Fill(tag, new Color(1, 1, 1, 0.92f));
            if (avatar != null)
            {
                var thumb = new Rect(tag.x + 3, tag.y + 3, 26, 26);
                UI.DrawImage(ref thumb, avatar, ScaleMode.ScaleToFit);
                tag.xMin += 28;
            }
            GUI.Label(new Rect(tag.x + 7, tag.y, tag.width - 12, tag.height), name, labelStyle);
            GUI.matrix = Matrix4x4.identity;
        }
    }
}
