// Opt-in Unity probe: synthetic roster only, without joining a room or executing player actions.
using System;
using HarmonyLib;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Multiplayer;
using Steamworks;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Doorstop
{
    public static class Entrypoint
    {
        internal static Assembly Product;
        internal static string Output;
        private static bool started;
        public static void Start()
        {
            string game = Path.GetDirectoryName(System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName);
            Output = File.ReadAllText(Path.Combine(game, "YxModPlayerListSmokePath.txt")).Trim();
            File.WriteAllText(Path.Combine(Output, "player-list-game-smoke.txt"), "ENTRY\n");
            AppDomain.CurrentDomain.AssemblyResolve += (sender, args) =>
            {
                string path = Path.GetFullPath(Path.Combine(Output, "../../YxModDll/bin/Release", new AssemblyName(args.Name).Name + ".dll"));
                return File.Exists(path) ? Assembly.LoadFrom(path) : null;
            };
            Product = Assembly.LoadFrom(Path.Combine(Output, "PlayerListSmokeCore.dll"));
            Product.GetType("Doorstop.Entrypoint", true).GetMethod("Start").Invoke(null, null);
            SceneManager.activeSceneChanged += (a, b) =>
            {
                if (started) return;
                started = true;
                Application.runInBackground = true;
                Canvas.willRenderCanvases += Ready;
            };
        }
        private static void Ready()
        {
            if (App.state.ToString() != "Menu") return;
            Canvas.willRenderCanvases -= Ready;
            var root = new GameObject("PlayerListSmoke");
            UnityEngine.Object.DontDestroyOnLoad(root);
            root.AddComponent<PausePlayerListGameSmoke>();
        }
    }
}

public sealed class PausePlayerListGameSmoke : MonoBehaviour
{
    private const BindingFlags All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    private int failures;
    private GameObject canvasRoot, actors;
    private Component list, lobbyList;
    private Type listType;
    private Harmony probes;
    private static ulong profileOpened, friendOpened;
    private static NetHost kicked;
    private ulong nonFriendId;
    private readonly List<ulong> nonFriendIds = new List<ulong>();
    private List<Human> oldHumans;
    private object oldUsers, oldLocalHuman;
    private NetHost oldLocal, oldServer;
    private List<NetHost> oldClients;
    private bool oldIsServer, oldIsClient, oldIsLocal;
    private readonly List<ChatUser> users = new List<ChatUser>();
    private readonly List<Human> humans = new List<Human>();
    private Text template;
    private ScrollRect scroll;
    private FieldInfo userField, localHumanField;
    private bool prepared;

    private static void Log(string message)
    { File.AppendAllText(Path.Combine(Doorstop.Entrypoint.Output, "player-list-game-smoke.txt"), message + "\n"); }
    private void Check(bool ok, string message) { Log((ok ? "PASS " : "FAIL ") + message); if (!ok) failures++; }
    private static object Field(object owner, string name) => owner.GetType().GetField(name, All).GetValue(owner);
    private static object Call(object owner, string name, params object[] args) => owner.GetType().GetMethod(name, All).Invoke(owner, args);

    private IEnumerator Start()
    {
        try { Prepare(); } catch (Exception ex) { Fail(ex); }
        yield return new WaitForSecondsRealtime(2f);
        float avatarDeadline = Time.unscaledTime + 15f;
        while (Time.unscaledTime < avatarDeadline)
        {
            int visible = 0;
            for (int i = 0; i < nonFriendIds.Count; i++)
            {
                RawImage photo = scroll.content.GetChild(i + 1).Find("Avatar/SteamAvatar").GetComponent<RawImage>();
                if (photo.enabled && photo.texture != null && photo.texture.width > 64) visible++;
            }
            if (visible == nonFriendIds.Count) break;
            yield return null;
        }
        try { VerifyList(); } catch (Exception ex) { Fail(ex); }
        yield return null;
        try { VerifyScroll(); VerifyActions(); } catch (Exception ex) { Fail(ex); }
        listType.GetField("noticeUntil", All).SetValue(list, 0f);
        yield return new WaitForSecondsRealtime(0.5f);
        ScreenCapture.CaptureScreenshot(Path.Combine(Doorstop.Entrypoint.Output, "player-list-game-smoke.png"));
        yield return new WaitForSecondsRealtime(0.3f);
        try { users.Clear(); Call(list, "Refresh"); } catch (Exception ex) { Fail(ex); }
        yield return null;
        yield return new WaitForEndOfFrame();
        try { VerifyCleanup(); } catch (Exception ex) { Fail(ex); }
        Restore();
        Log("DONE failures=" + failures + "; pointerBytes=" + IntPtr.Size + "; Unity=" + Application.unityVersion);
        Application.Quit();
    }

    private void Prepare()
    {
        Application.logMessageReceived += (message, stack, kind) =>
        {
            if ((kind == LogType.Exception || kind == LogType.Error) &&
                (stack.Contains("PausePlayerList") || stack.Contains("PausePlayerRow")))
            { failures++; Log("FAIL Unity error: " + message + "\n" + stack); }
        };
        listType = Doorstop.Entrypoint.Product.GetType("YxModDll.Mod.PausePlayerList", true);
        Check(listType.GetField("menu", All) == null &&
            !typeof(IPointerClickHandler).IsAssignableFrom(Doorstop.Entrypoint.Product.GetType("YxModDll.Mod.PausePlayerRow", true)),
            "ESC cards have no context menu or right-click action");
        probes = new Harmony("YxMod.PlayerListSmoke.Actions");
        probes.Patch(typeof(SteamFriends).GetMethod("ActivateGameOverlayToUser", All),
            new HarmonyMethod(typeof(PausePlayerListGameSmoke), nameof(CaptureOverlay)));
        probes.Patch(typeof(SteamUtils).GetMethod("IsOverlayEnabled", All),
            new HarmonyMethod(typeof(PausePlayerListGameSmoke), nameof(OverlayAvailable)));
        probes.Patch(typeof(NetGame).GetMethod("Kick", All), new HarmonyMethod(typeof(PausePlayerListGameSmoke), nameof(CaptureKick)));
        // 2026-10-27 复现：这三个账号的中/小头像缓存是问号图，大头像能正常下载。
        var candidates = new List<ulong> { 76561198806439658, 76561198377353243, 76561199494124315 };
        int recentCount = SteamFriends.GetCoplayFriendCount();
        for (int i = 0; i < recentCount; i++) candidates.Add(SteamFriends.GetCoplayFriend(i).m_SteamID);
        foreach (ulong id in candidates)
        {
            CSteamID candidate = new CSteamID(id);
            if (candidate != SteamUser.GetSteamID() && SteamFriends.GetFriendRelationship(candidate) == EFriendRelationship.k_EFriendRelationshipNone)
            { if (!nonFriendIds.Contains(id)) nonFriendIds.Add(id); if (nonFriendIds.Count == 3) break; }
        }
        nonFriendId = nonFriendIds.Count > 0 ? nonFriendIds[0] : 0;
        Check(nonFriendIds.Count == 3, "select three distinct non-friends, preferring avatar regression accounts");
        Log("AVATAR SAMPLE recentPlayers=" + recentCount + "; testing=deployed protected DLL");
        Check(nonFriendId != 0, "select a real non-friend account for asynchronous avatar loading");
        oldHumans = Human.all;
        localHumanField = typeof(Human).GetField("localPlayer", All);
        oldLocalHuman = localHumanField.GetValue(null);
        userField = typeof(ChatManager).GetField("m_chatUsers", All);
        oldUsers = userField.GetValue(ChatManager.Instance);
        oldLocal = NetGame.instance.local; oldServer = NetGame.instance.server; oldClients = NetGame.instance.readyclients;
        oldIsServer = NetGame.isServer; oldIsClient = NetGame.isClient; oldIsLocal = NetGame.isLocal;
        prepared = true;
        actors = new GameObject("PlayerListSmokeInactiveActors"); actors.SetActive(false);
        Human.all = humans;
        NetGame.instance.readyclients = new List<NetHost>();
        NetGame.isServer = true; NetGame.isClient = false; NetGame.isLocal = false;
        for (int i = 0; i < 24; i++)
        {
            var actor = new GameObject("InactivePlayer" + i); actor.transform.SetParent(actors.transform, false);
            var human = actor.AddComponent<Human>();
            var player = actor.AddComponent<NetPlayer>();
            player.skinUserId = i == 0 && SteamManager.Initialized ? SteamUser.GetSteamID().m_SteamID.ToString() : (i > 0 && i <= nonFriendIds.Count ? nonFriendIds[i - 1].ToString() : "fixture-" + i);
            string name = i == 0 ? "本机头像测试" : (i == 1 ? "非好友头像测试" : i == 2 ? "同名玩家" : "玩家" + (i + 1) + " · 很长的中文昵称测试");
            var host = new NetHost(null, name) { isLocal = i == 0 };
            player.human = human; player.host = host; player.isLocalPlayer = i == 0; human.player = player; host.players.Add(player);
            humans.Add(human);
            if (i == 0) { NetGame.instance.local = host; NetGame.instance.server = host; }
            else NetGame.instance.readyclients.Add(host);
            var user = new ChatUser(player.skinUserId); user.UpdateGamerTag(name); users.Add(user);
        }
        localHumanField.SetValue(null, humans[0]);
        userField.SetValue(ChatManager.Instance, users);

        foreach (PopulatePlayer native in Resources.FindObjectsOfTypeAll<PopulatePlayer>())
        {
            string path = native.name;
            for (Transform parent = native.transform.parent; parent != null; parent = parent.parent) path = parent.name + "/" + path;
            var area = native.transform as RectTransform;
            Log("NATIVE " + path + "; grid=" + (native.GetComponent<GridCellScaler>() != null) +
                "; lobby=" + (native.GetComponentInParent<MultiplayerLobbyMenu>() != null) + "; rect=" + (area != null ? area.rect.ToString() : "none"));
        }
        foreach (LevelInformationBox box in Resources.FindObjectsOfTypeAll<LevelInformationBox>())
        {
            if (box.LevelText == null || !box.gameObject.scene.IsValid()) continue;
            Canvas nativeCanvas = box.GetComponentInParent<Canvas>();
            CanvasScaler nativeScaler = box.GetComponentInParent<CanvasScaler>();
            Log("NATIVE FONT LevelText=" + box.LevelText.fontSize + "; bestFit=" + box.LevelText.resizeTextForBestFit +
                "; range=" + box.LevelText.resizeTextMinSize + "-" + box.LevelText.resizeTextMaxSize +
                "; canvasScale=" + (nativeCanvas != null ? nativeCanvas.scaleFactor.ToString() : "none") +
                "; scaler=" + (nativeScaler != null ? nativeScaler.uiScaleMode + "/" + nativeScaler.referenceResolution : "none"));
            break;
        }
        Font font = null;
        foreach (UpdatePlayerStatus slot in Resources.FindObjectsOfTypeAll<UpdatePlayerStatus>())
            if (slot.PlayerSlotText != null && slot.PlayerSlotText.font != null) { font = slot.PlayerSlotText.font; break; }
        if (font == null) throw new Exception("Original player-slot font unavailable");
        canvasRoot = new GameObject("PlayerListSmokeCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        var canvas = canvasRoot.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 30000;
        var scaler = canvasRoot.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        Text levelReference = (Text)listType.GetMethod("FindLevelText", All).Invoke(null, new object[] { canvasRoot.transform });
        var officialScaler = levelReference.GetComponentInParent<CanvasScaler>();
        scaler.referenceResolution = officialScaler.referenceResolution;
        scaler.screenMatchMode = officialScaler.screenMatchMode;
        scaler.matchWidthOrHeight = officialScaler.matchWidthOrHeight;
        Check(officialScaler.uiScaleMode == CanvasScaler.ScaleMode.ScaleWithScreenSize,
            "official menu uses CanvasScaler resolution scaling");
        list = CreateFixture(font, false, 20f, 620f);
        lobbyList = CreateFixture(font, true, 660f, 960f);
        scroll = list.GetComponentInChildren<ScrollRect>();
        Check(scroll != null && scroll.viewport.GetComponent<RectMask2D>() != null, "native ScrollRect and clipping viewport created");
        Check(scroll.verticalScrollbar != null && !scroll.horizontal, "visible vertical scrollbar and no horizontal drift");
    }

    private Component CreateFixture(Font font, bool lobby, float left, float width)
    {
        var panel = new GameObject(lobby ? "LobbyPlayerRegion" : "LevelPlayerRegion", typeof(RectTransform));
        panel.transform.SetParent(canvasRoot.transform, false);
        var rect = (RectTransform)panel.transform; rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f); rect.anchoredPosition = new Vector2(left, -80f); rect.sizeDelta = new Vector2(width, 520f);
        if (lobby) panel.AddComponent<GridCellScaler>();
        var original = new GameObject("OriginalSlot", typeof(RectTransform), typeof(UpdatePlayerStatus)); original.transform.SetParent(panel.transform, false);
        var label = new GameObject("OriginalText", typeof(RectTransform), typeof(Text)); label.transform.SetParent(original.transform, false);
        template = label.GetComponent<Text>(); template.font = font;
        var originalSlot = original.GetComponent<UpdatePlayerStatus>(); originalSlot.PlayerSlotText = template;
        original.SetActive(false);
        var fixture = panel.AddComponent(listType);
        Call(fixture, "Bind", new object[] { new[] { originalSlot } });
        return fixture;
    }

    private void VerifyList()
    {
        Canvas.ForceUpdateCanvases();
        Check(scroll.content.childCount == 24, "roster supports more than original eight players");
        Check(scroll.content.rect.height > scroll.viewport.rect.height, "24-player content overflows viewport rather than text panel");
        Check(scroll.verticalScrollbar.gameObject.activeInHierarchy && scroll.verticalScrollbar.size < 1f, "scrollbar appears with a proportional handle");
        RectTransform firstCard = (RectTransform)scroll.content.GetChild(0);
        RectTransform secondCard = (RectTransform)scroll.content.GetChild(1);
        RectTransform thirdCard = (RectTransform)scroll.content.GetChild(2);
        Check(firstCard.offsetMax.y == secondCard.offsetMax.y && secondCard.anchorMin.x == 0.5f && thirdCard.offsetMax.y < firstCard.offsetMax.y,
            "level pause list places exactly two players on each row");
        Check(scroll.content.GetChild(0).Find("Name").GetComponent<Text>().color == Color.black,
            "native white cards use black player names");
        Check(((Image)((Selectable)((IList)Field(list, "rows"))[0]).targetGraphic).color.r > 0.9f,
            "player cards use a neutral white background");
        var lobbyScroll = lobbyList.GetComponentInChildren<ScrollRect>();
        Check((bool)Field(lobbyList, "lobbyLayout"), "original GridCellScaler selects lobby layout automatically");
        int lobbyColumns = (int)Call(lobbyList, "ColumnCount", lobbyScroll.content.rect.width, true);
        Check(lobbyColumns > 2 && ((RectTransform)lobbyScroll.content.GetChild(lobbyColumns - 1)).offsetMax.y == 0f &&
            ((RectTransform)lobbyScroll.content.GetChild(lobbyColumns)).offsetMax.y < 0f, "wide lobby uses multiple columns at the native font size");
        Text official = (Text)listType.GetMethod("FindLevelText", All).Invoke(null, new object[] { list.transform });
        int nativeSize = official.fontSize;
        Text name = scroll.content.GetChild(0).Find("Name").GetComponent<Text>();
        Text identity = scroll.content.GetChild(0).Find("Identity").GetComponent<Text>();
        Log("RESOLVED FONT official=" + nativeSize + "; name=" + name.fontSize + "; identity=" + identity.fontSize);
        Check(name.fontSize == nativeSize && name.font == official.font, "first line matches upper official information text font and configured size (not best-fit maximum)");
        Check(identity.fontSize == (int)Math.Round(nativeSize * 0.85f) && identity.fontSize < name.fontSize,
            "second line is slightly smaller than the native first line");
        users.Add(new ChatUser("fixture-joining")); Call(list, "Refresh");
        Check(((RectTransform)scroll.content.GetChild(24)).offsetMax.y < ((RectTransform)scroll.content.GetChild(23)).offsetMax.y,
            "odd player count reserves a complete final grid row");
        users.RemoveAt(users.Count - 1); Call(list, "Refresh");
        var first = scroll.content.GetChild(0);
        Check(first.Find("Name").GetComponent<Text>().text.StartsWith("1."), "display number matches shared player numbering");
        Text strangerName = scroll.content.GetChild(1).Find("Name").GetComponent<Text>();
        Check(strangerName.cachedTextGeneratorForLayout.GetPreferredWidth(strangerName.text, strangerName.GetGenerationSettings(Vector2.zero)) <=
            strangerName.rectTransform.rect.width * strangerName.pixelsPerUnit + 0.5f,
            "nickname fits the full first line above the action icons");
        var strangerPhoto = scroll.content.GetChild(1).Find("Avatar/SteamAvatar").GetComponent<RawImage>();
        Check(nonFriendId != 0 && strangerPhoto.enabled && strangerPhoto.texture != null,
            "real Steam downloads and displays a non-friend avatar asynchronously");
        for (int i = 0; i < nonFriendIds.Count; i++)
        {
            RawImage sample = scroll.content.GetChild(i + 1).Find("Avatar/SteamAvatar").GetComponent<RawImage>();
            Check(sample.enabled && sample.texture != null && sample.texture.width > 64,
                "protected delivery DLL upgrades cached small/medium placeholder to large avatar sample " + (i + 1));
        }
        Check(Field(list, "personaChanged") != null && Field(list, "avatarLoaded") != null,
            "persona and avatar completion callbacks are registered");
        var photo = first.Find("Avatar/SteamAvatar").GetComponent<RawImage>();
        if (SteamManager.Initialized) Check(photo.enabled && photo.texture != null, "local Steam avatar decoded into visible RGBA texture");
        var longName = scroll.content.GetChild(3).Find("Name").GetComponent<Text>();
        Check(longName.verticalOverflow == VerticalWrapMode.Truncate, "long nickname stays in its own player row");
        byte[] bytes = new byte[2 * 3 * 4]; for (int i = 0; i < bytes.Length; i++) bytes[i] = (byte)i;
        listType.GetMethod("FlipAvatarRows", All).Invoke(null, new object[] { bytes, 2, 3 });
        Check(bytes[0] == 16 && bytes[8] == 8 && bytes[16] == 0, "Steam top-down pixels flip exactly once, preserving odd middle row");
        Check(name.GetComponentInParent<CanvasScaler>() == canvasRoot.GetComponent<CanvasScaler>() &&
            list.GetComponentsInChildren<CanvasScaler>(true).Length == 0,
            "player text inherits the existing resolution scaler without another scale layer");
    }

    private void VerifyScroll()
    {
        scroll.verticalNormalizedPosition = 1f;
        var pointer = new PointerEventData(EventSystem.current) { scrollDelta = new Vector2(0f, -3f) };
        scroll.OnScroll(pointer); Canvas.ForceUpdateCanvases();
        Check(scroll.content.anchoredPosition.y > 0f, "native mouse-wheel event moves the player list");
        scroll.verticalScrollbar.value = 0f; Canvas.ForceUpdateCanvases();
        Check(scroll.verticalNormalizedPosition < 0.01f, "scrollbar reaches the last player");
        scroll.verticalNormalizedPosition = 1f;
    }

    public static bool OverlayAvailable(ref bool __result) { __result = true; return false; }
    public static bool CaptureOverlay(string __0, CSteamID __1)
    {
        if (__0 == "steamid") profileOpened = __1.m_SteamID;
        if (__0 == "friendadd") friendOpened = __1.m_SteamID;
        return false;
    }
    public static bool CaptureKick(NetHost __0) { kicked = __0; return false; }

    private void VerifyActions()
    {
        var rows = (IList)Field(list, "rows");
        object stranger = rows[1];
        Button profile = (Button)Field(stranger, "profile"), add = (Button)Field(stranger, "addFriend");
        Check(profile.gameObject.activeSelf && add.gameObject.activeSelf && ((Button)Field(stranger, "kick")).gameObject.activeSelf,
            "host sees add friend, profile and kick buttons in each remote card");
        RectTransform profileRect = (RectTransform)profile.transform;
        Check(profileRect.anchorMax == new Vector2(1f, 0f) && profileRect.anchoredPosition.x < 0f,
            "compact icons sit at the right of the second line");
        Check(profile.GetComponent<Image>().sprite != null && profile.GetComponentsInChildren<Text>().Length == 0 &&
            ((Text)Field(stranger, "detail")).text == "玩家", "second line keeps the player label and three icon actions");
        Text identity = (Text)Field(stranger, "detail");
        Check(Mathf.Abs(identity.rectTransform.TransformPoint(identity.rectTransform.rect.center).y -
            profileRect.TransformPoint(profileRect.rect.center).y) < 0.5f,
            "player identity and action icons share exactly the same second-line center");
        profile.onClick.Invoke(); add.onClick.Invoke();
        Check(profileOpened == nonFriendId && friendOpened == nonFriendId,
            "profile and friend buttons resolve the real Steam account (external effects intercepted)");
        ChatUser local = users[0]; users.RemoveAt(0); Call(list, "Refresh");
        profileOpened = 0; ((Button)Field(rows[0], "profile")).onClick.Invoke();
        Check(profileOpened == nonFriendId, "reused card callbacks follow the updated player ID after roster reordering");
        users.Insert(0, local); Call(list, "Refresh");
        Check(!((Button)Field(rows[0], "kick")).gameObject.activeSelf, "host cannot kick self");
        Button kick = (Button)Field(rows[2], "kick");
        kick.onClick.Invoke();
        Check(ReferenceEquals(kicked, humans[2].player.host), "host kick resolves current target host (network call intercepted)");
        kicked = null;
        NetGame.isServer = false; NetGame.isClient = true; Call(list, "Refresh");
        Check(!kick.gameObject.activeSelf, "client does not see the kick button");
        kick.onClick.Invoke();
        Check(kicked == null, "stale kick click rechecks host authority before invoking NetGame");
        NetGame.isServer = true; NetGame.isClient = false; Call(list, "Refresh");
        Human departed = humans[2]; humans.RemoveAt(2); kick.onClick.Invoke();
        Check(kicked == null, "departed target is rejected on click");
        humans.Insert(2, departed); Call(list, "Refresh");
        Check((string)listType.GetMethod("ResolveSteamId", All).Invoke(null, new object[] { humans[0], "invalid" }) == SteamUser.GetSteamID().m_SteamID.ToString(),
            "local avatar uses actual Steam account instead of untrusted skin ID");
    }

    private void VerifyCleanup()
    {
        users.Clear(); Call(list, "Refresh"); Canvas.ForceUpdateCanvases();
        Check(((IDictionary)Field(list, "avatars")).Count == 0, "avatars released when players leave");
        Check(!scroll.verticalScrollbar.gameObject.activeSelf, "scrollbar hides for an empty roster");
        list.gameObject.SetActive(false);
        Check(listType.GetField("blocker", All) == null, "no modal shield is added to the pause menu");
    }

    private void Restore()
    {
        probes?.UnpatchSelf();
        if (!prepared) return;
        Human.all = oldHumans; localHumanField.SetValue(null, oldLocalHuman);
        userField.SetValue(ChatManager.Instance, oldUsers);
        NetGame.instance.local = oldLocal; NetGame.instance.server = oldServer; NetGame.instance.readyclients = oldClients;
        NetGame.isServer = oldIsServer; NetGame.isClient = oldIsClient; NetGame.isLocal = oldIsLocal;
        if (lobbyList != null) lobbyList.gameObject.SetActive(false);
        if (canvasRoot != null) Destroy(canvasRoot);
        if (actors != null) Destroy(actors);
    }

    private void Fail(Exception ex)
    {
        failures++;
        for (; ex != null; ex = ex.InnerException) Log(ex.GetType().FullName + ": " + ex.Message + "\n" + ex.StackTrace);
    }
}
