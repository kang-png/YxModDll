using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using HumanAPI;
using Multiplayer;
using Steamworks;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Doorstop
{
    public static class Entrypoint
    {
        internal static Assembly Product;
        internal static string Output;
        public static void Start()
        {
            string runtime = Path.GetDirectoryName(System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName);
            Output = Path.GetFullPath(Path.Combine(runtime, ".."));
            File.WriteAllText(Path.Combine(Output, "results.txt"), "ENTRY\n");
            Product = Assembly.LoadFrom(Path.Combine(runtime, "Product.dll"));
            bool started = false;
            SceneManager.sceneLoaded += (a, b) => {
                if (started) return;
                started = true;
                new GameObject("MapPointsProbe").AddComponent<MapPointsProbe>();
            };
        }
    }
}

public sealed class MapPointsProbe : MonoBehaviour
{
    const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
    Type points, kind, chat, mapType, ui, switches, menuColors;
    Component map;
    Human player, guest;
    Level level;
    Game game;
    int checks, repaints;
    bool draw, verifyHits;
    Exception guiError;
    static string pressButton;
    static bool captureTheme;
    static readonly Dictionary<string, string> themeText = new Dictionary<string, string>();
    static readonly HashSet<string> plainStyles = new HashSet<string>();
    static readonly List<KeyValuePair<NetHost, string>> personalTips = new List<KeyValuePair<NetHost, string>>();
    static bool RecordPersonalTip(NetHost __0, string __1)
    {
        personalTips.Add(new KeyValuePair<NetHost, string>(__0, __1));
        return false;
    }
    static string Plain(string text) => System.Text.RegularExpressions.Regex.Replace(text ?? "", "<[^>]*>", "");
    static void RecordTheme(string category, GUIContent content, GUIStyle style)
    {
        if (!captureTheme || Event.current.type != EventType.Repaint) return;
        string key = category + Plain(content.text);
        themeText[key] = content.text;
        if (!style.richText) plainStyles.Add(key);
    }
    static void RecordLabel(GUIContent __1, GUIStyle __2) => RecordTheme("label:", __1, __2);
    static bool PressCreationButton(GUIContent __1, GUIStyle __2, ref bool __result)
    {
        RecordTheme("button:", __1, __2);
        if (pressButton == null || Plain(__1.text) != pressButton || Event.current.type != EventType.Repaint) return true;
        pressButton = null; __result = true; return false;
    }
    static void Log(string value) => File.AppendAllText(Path.Combine(Doorstop.Entrypoint.Output, "results.txt"), value + "\n");
    void Check(bool value, string message) { if (!value) throw new Exception(message); checks++; Log("PASS " + message); }
    object Call(Type type, string name, params object[] args) => type.GetMethods(All).Single(m => m.Name == name && m.GetParameters().Length == args.Length).Invoke(null, args);
    object CallMap(string name, params object[] args) => mapType.GetMethod(name, All).Invoke(map, args);
    object Get(object item, string name) => item.GetType().GetField(name, All).GetValue(item);
    void Set(object item, string name, object value) => item.GetType().GetField(name, All).SetValue(item, value);
    IList Rows => (IList)points.GetField("Points", All).GetValue(null);
    int Active => (int)Call(points, "get_ActiveId");
    object Add(string type, string name, Vector3 position)
    {
        object[] args = { Enum.ToObject(kind, type == "Warp" ? 1 : 2), name, position, 45f, null };
        Check((bool)Call(points, "Add", args), "create " + type + " " + name + ": " + args[4]);
        return Rows[Rows.Count - 1];
    }
    bool Command(string command, NetHost host, Human actor, out string result)
    {
        object[] args = { command, host, actor, null };
        bool ok = (bool)Call(chat, "ExecuteMapPointCommand", args); result = (string)args[3]; return ok;
    }
    object Ext(Human human) => Doorstop.Entrypoint.Product.GetType("YxModDll.Patches.HumanStateExtHelper", true).GetMethod("GetExt", All).Invoke(null, new object[] { human });
    void Theme(bool enabled, string color = "#FF0000")
    {
        var seedField = menuColors.GetField("WordSeed", All);
        object seed = Activator.CreateInstance(seedField.FieldType);
        foreach (FieldInfo field in seedField.FieldType.GetFields(All).Where(f => f.FieldType == typeof(string[])))
            field.SetValue(seed, new[] { color, color, color, color });
        seedField.SetValue(null, seed);
        menuColors.GetField("Gradual_Change", All).SetValue(null, enabled);
        menuColors.GetField("Words_Bold", All).SetValue(null, enabled);
        menuColors.GetField("Words_Italic", All).SetValue(null, enabled);
        foreach (string name in new[] { "nameCache", "heightCache", "contentCache" })
            ((IDictionary)ui.GetField(name, All).GetValue(null)).Clear();
        themeText.Clear(); plainStyles.Clear();
    }
    bool Themed(string key, string color) => themeText.ContainsKey(key) && themeText[key].Contains("<color=" + color + ">") && themeText[key].Contains("<b>") && themeText[key].Contains("<i>");
    Human Player(string name, Ragdoll prefab, Vector3 position)
    {
        var root = new GameObject(name); root.transform.position = position;
        root.AddComponent<Rigidbody>().useGravity = false;
        root.AddComponent<SphereCollider>().radius = 0.2f;
        root.AddComponent<SpringJoint>();
        var ragdoll = Instantiate(prefab.gameObject, root.transform).GetComponent<Ragdoll>(); ragdoll.BindBall(root.transform);
        foreach (var component in root.GetComponentsInChildren<MonoBehaviour>()) component.enabled = false;
        root.SetActive(false);
        Human human = root.AddComponent<Human>(); human.enabled = false; human.ragdoll = ragdoll;
        human.rigidbodies = root.GetComponentsInChildren<Rigidbody>(true);
        human.mass = human.rigidbodies.Sum(body => body.mass);
        foreach (Collider collider in ragdoll.GetComponentsInChildren<Collider>()) collider.enabled = false;
        human.controls = root.GetComponent<HumanControls>() ?? root.AddComponent<HumanControls>();
        human.controls.enabled = false;
        typeof(Human).GetField("groundManager", All).SetValue(human, root.GetComponent<GroundManager>() ?? root.AddComponent<GroundManager>());
        typeof(Human).GetField("grabManager", All).SetValue(human, root.GetComponent<GrabManager>() ?? root.AddComponent<GrabManager>());
        var head = ragdoll.partHead.transform.GetComponent<HumanHead>() ?? ragdoll.partHead.transform.gameObject.AddComponent<HumanHead>();
        head.enabled = false;
        typeof(Human).GetField("humanHead", All).SetValue(human, head);
        foreach (Rigidbody body in human.rigidbodies) { body.useGravity = false; body.isKinematic = false; }
        var slot = new GameObject(name + "Slot"); slot.SetActive(false);
        human.player = slot.AddComponent<NetPlayer>(); human.player.enabled = false;
        human.player.host = new NetHost(new CSteamID(0), name); human.player.human = human;
        Human.all.Add(human); root.SetActive(true); Ext(human);
        return human;
    }

    IEnumerator Start()
    {
        Application.runInBackground = true;
        yield return null;
        bool failed = false;
        var work = Run();
        while (true)
        {
            bool more;
            try { more = work.MoveNext(); }
            catch (Exception error) { Log("FAIL " + error); failed = true; break; }
            if (!more) break;
            yield return work.Current;
        }
        draw = false;
        if (points != null) Call(points, "Clear");
        if (!failed) Log("DONE " + checks + " checks; Unity=" + Application.unityVersion);
        Application.Quit();
    }

    IEnumerator Run()
    {
        foreach (MonoBehaviour other in FindObjectsOfType<MonoBehaviour>()) if (other != this) other.enabled = false;
        foreach (Camera old in FindObjectsOfType<Camera>()) old.enabled = false;
        foreach (Collider old in FindObjectsOfType<Collider>()) old.enabled = false;
        foreach (Renderer old in FindObjectsOfType<Renderer>()) old.enabled = false;
        var product = Doorstop.Entrypoint.Product;
        points = product.GetType("YxModDll.Mod.SessionMapPoints", true); kind = product.GetType("YxModDll.Mod.MapPoint", true).GetField("kind", All).FieldType;
        chat = product.GetType("YxModDll.Mod.Chat", true); mapType = product.GetType("YxModDll.Mod.MiniMap", true);
        ui = product.GetType("YxModDll.Mod.UI", true); switches = product.GetType("YxModDll.Mod.UI_GongNeng", true);
        menuColors = product.GetType("YxModDll.Mod.ColorfulSpeek", true);
        typeof(I2.Loc.LocalizationManager).GetField("_CurrentLanguage", All).SetValue(null, "Chinese");
        chat.GetField("GongNengBianGeng_XiaoXi", All).SetValue(null, false);
        chat.GetField("GeRenTiShi_XiaoXi", All).SetValue(null, false);
        game = Resources.FindObjectsOfTypeAll<Game>().First(g => g.ragdollPrefab != null);
        Game.instance = game; game.state = GameState.PlayingLevel;
        var netObject = new GameObject("NetworkFixture"); netObject.SetActive(false);
        var net = netObject.AddComponent<NetGame>(); NetGame.instance = net;
        NetGame.isLocal = true; NetGame.isServer = NetGame.isClient = false;
        Human.all.Clear();
        player = Player("Host", game.ragdollPrefab, new Vector3(0, 80, 0));
        guest = Player("Guest", game.ragdollPrefab, new Vector3(60, 80, 0));
        Set(Ext(guest), "liaotiankuangquanxian", false);
        Set(Ext(guest), "kejiquanxian", false);
        net.local = net.server = player.player.host;
        net.local.players.Add(player.player); guest.player.host.players.Add(guest.player);
        net.players.Clear(); net.players.Add(player.player); net.players.Add(guest.player);
        net.readyclients.Clear();
        player.player.isLocalPlayer = true;
        typeof(Human).GetField("localPlayer", All).SetValue(null, player);
        var levelObject = new GameObject("LevelFixture"); levelObject.SetActive(false);
        level = levelObject.AddComponent<Level>(); level.chains = new List<Rigidbody[]>();
        level.checkpoints = new[] { new GameObject("Spawn0").transform, new GameObject("Spawn1").transform };
        foreach (Transform checkpoint in level.checkpoints) checkpoint.SetParent(levelObject.transform);
        level.checkpoints[0].position = new Vector3(0, 80, -20); level.checkpoints[1].position = new Vector3(20, 80, 20);
        typeof(Level).GetField("checkpointsList", All).SetValue(level, level.checkpoints.Select((t, i) => { var cp = t.gameObject.AddComponent<Checkpoint>(); cp.number = i; return cp; }).ToList());
        Game.currentLevel = level; game.currentCheckpointNumber = game.currentCheckpointSubObjectives = 0;
        Call(points, "Tick");
        switches.GetField("cundangdian_KaiGuan", All).SetValue(null, false);
        switches.GetField("chuansongxitong_KaiGuan", All).SetValue(null, true);
        switches.GetField("liaotiankuangquanxian_KaiGuan", All).SetValue(null, true);
        switches.GetField("kejiquanxian_KaiGuan", All).SetValue(null, false);

        Type harmony = Assembly.Load("0Harmony").GetType("HarmonyLib.Harmony", true);
        new Harmony("map-points-button-probe").Patch(typeof(GUI).GetMethod("Button", All, null,
            new[] { typeof(Rect), typeof(GUIContent), typeof(GUIStyle) }, null),
            prefix: new HarmonyMethod(typeof(MapPointsProbe).GetMethod("PressCreationButton", All)));
        new Harmony("map-points-label-probe").Patch(typeof(GUI).GetMethod("Label", All, null,
            new[] { typeof(Rect), typeof(GUIContent), typeof(GUIStyle) }, null),
            prefix: new HarmonyMethod(typeof(MapPointsProbe).GetMethod("RecordLabel", All)));
        new Harmony("map-points-tip-probe").Patch(chat.GetMethod("SendChatMessageToClient", All),
            prefix: new HarmonyMethod(typeof(MapPointsProbe).GetMethod("RecordPersonalTip", All)));
        chat.GetField("GeRenTiShi_XiaoXi", All).SetValue(null, true);
        chat.GetField("GeRenTiShi_XiaoXi_YanSe", All).SetValue(null, "#FFFFFF");
        chat.GetField("GeRenTiShi_XiaoXi_DaXiao", All).SetValue(null, "16");
        Call(chat, "Send", "pos", true);
        Check(personalTips.Count == 1 && personalTips[0].Key == net.local
            && personalTips[0].Value.Contains("<color=#FFFFFF>") && personalTips[0].Value.Contains("坐标 X Y Z"),
            "local point command follows white personal-tip category and targets only the operator");
        personalTips.Clear();
        Call(chat, "TryHandleMapPointCommand", "tppos 0 80 0", guest.player.host, guest);
        Check(personalTips.Count == 1 && personalTips[0].Key == guest.player.host
            && personalTips[0].Value.Contains("<color=#FFFFFF>") && personalTips[0].Value.Contains("聊天框权限"),
            "guest point command errors follow personal-tip category and target only the requester");
        personalTips.Clear();
        chat.GetField("GeRenTiShi_XiaoXi_YanSe", All).SetValue(null, "#123456");
        chat.GetField("GeRenTiShi_XiaoXi_DaXiao", All).SetValue(null, "22");
        chat.GetField("GeRenTiShi_XiaoXi_CuTi", All).SetValue(null, true);
        chat.GetField("GeRenTiShi_XiaoXi_XieTi", All).SetValue(null, true);
        Call(chat, "TryHandleMapPointCommand", "warps", guest.player.host, guest);
        Check(personalTips.Count == 1 && personalTips[0].Value.Contains("<color=#123456>")
            && personalTips[0].Value.Contains("<size=22>") && personalTips[0].Value.Contains("<b>") && personalTips[0].Value.Contains("<i>"),
            "point replies follow configured personal-tip color, size, bold and italic");
        personalTips.Clear();
        Call(chat, "Send", "pos", true);
        Check(personalTips.Count == 1 && personalTips[0].Value.Contains("<color=#123456>") && personalTips[0].Value.Contains("<size=22>"),
            "local point replies follow changed personal-tip settings");
        personalTips.Clear();
        chat.GetField("GeRenTiShi_XiaoXi", All).SetValue(null, false);
        Call(chat, "Send", "pos", true);
        Call(chat, "TryHandleMapPointCommand", "warps", guest.player.host, guest);
        Check(personalTips.Count == 0, "disabling personal tips suppresses both local and guest point replies");
        foreach (string patch in new[] { "YxModDll.Mod.SessionMapPointPatches", "YxModDll.Patches.Patcher_CheckpointSave" })
            harmony.GetMethod("CreateAndPatchAll", All, null, new[] { typeof(Type), typeof(string) }, null).Invoke(null, new object[] { product.GetType(patch, true), "map-points-probe" });
        Check(level.GetCheckpointTransform(0) == level.checkpoints[0], "original respawn unchanged without a custom save");
        object warp = Add("Warp", "桥头 甲", new Vector3(10, 80, 0));
        Check(Active == 0, "creating warp never changes save");
        object cp1 = Add("Checkpoint", "练习一", new Vector3(20, 80, 0));
        object cp2 = Add("Checkpoint", "练习二", new Vector3(30, 80, 0));
        Check(Active == 0, "placing checkpoint does not immediately save remotely");
        foreach (Rigidbody body in guest.rigidbodies) body.position += new Vector3(-40, 0, 0);
        yield return new WaitForFixedUpdate(); yield return new WaitForFixedUpdate();
        Check(Active == (int)Get(cp1, "id"), "real player collider activates custom checkpoint while original saving is off");
        game.Respawn(guest, Vector3.zero);
        Vector3 respawned = guest.transform.position, expected = (Vector3)Get(cp1, "position");
        Check(Math.Abs(respawned.x - expected.x) < 0.1f && Math.Abs(respawned.z - expected.z) < 0.1f, "actual Game.Respawn uses shared custom checkpoint");
        Check(level.GetCheckpointTransform(1) == level.checkpoints[1], "other original stages keep original respawn");
        game.EnterCheckpoint(1, 0);
        Check(game.currentCheckpointNumber == 0 && Active == (int)Get(cp1, "id"), "original save switch still blocks original progress and preserves custom save");
        Call(points, "Touch", (int)Get(cp2, "id"), player);
        Call(points, "Touch", (int)Get(cp1, "id"), player);
        Check(Active == (int)Get(cp2, "id"), "walking into older custom checkpoint cannot move progress backward");
        object[] activate = { cp1, null }; Call(points, "Activate", activate);
        Check(Active == (int)Get(cp1, "id"), "host can manually activate an older custom checkpoint");

        string result;
        Check(Command("pos", net.local, player, out result) && result.Contains("X Y Z"), "pos exposes coordinates");
        Check(Command("warps", guest.player.host, guest, out result) && result.Contains("桥头 甲"), "guests can list shared warp names including spaces");
        int count = Rows.Count;
        Check(!Command("setwarp forbidden", guest.player.host, guest, out result) && Rows.Count == count, "guest cannot create shared warp");
        Check(!Command("delwarp 桥头 甲", guest.player.host, guest, out result) && Rows.Count == count, "guest cannot delete shared warp");
        Check(!Command("tppos 0 80 0", guest.player.host, guest, out result), "guest teleport requires chat permission");
        Set(Ext(guest), "liaotiankuangquanxian", true);
        switches.GetField("chuansongxitong_KaiGuan", All).SetValue(null, false);
        Check(!Command("warp 桥头 甲", guest.player.host, guest, out result), "teleport master switch blocks warp");
        switches.GetField("chuansongxitong_KaiGuan", All).SetValue(null, true);
        foreach (string bad in new[] { "tppos", "tppos 1 2", "tppos NaN 0 0", "tppos Infinity 0 0", "tppos 1e999 0 0", "tppos ~NaN 0 0", "tppos 1e38 0 0" })
            Check(!Command(bad, net.local, player, out result), "reject malformed coordinate: " + bad);
        Check(!Command("tppos 1 0 80 0", guest.player.host, guest, out result), "guest cannot move another player's slot without permission");
        chat.GetField("GeRenTiShi_XiaoXi", All).SetValue(null, true);
        personalTips.Clear();
        Call(chat, "Send", "warp 桥头 甲", true);
        Check(personalTips.Count == 1 && personalTips[0].Key == net.local
            && personalTips[0].Value.Contains("已传送到") && personalTips[0].Value.Contains("<color=#123456>"),
            "successful warp uses personal-tip settings and targets only the operator");
        chat.GetField("GeRenTiShi_XiaoXi", All).SetValue(null, false);
        yield return new WaitForSeconds(0.5f);
        Check(Vector3.Distance(player.transform.position, (Vector3)Get(warp, "position")) < 0.2f, "warp finishes at saved world coordinates");
        Check(Active == (int)Get(cp1, "id"), "warp preserves current checkpoint");
        Vector3 before = player.transform.position;
        Check(Command("/tppos ~ ~5 ~-2", net.local, player, out result), "slash command and relative coordinates accepted");
        yield return new WaitForSeconds(0.5f);
        Check(Vector3.Distance(player.transform.position, before + new Vector3(0, 5, -2)) < 0.2f, "relative coordinate teleport uses actor's position");

        object[] encode = { (int)NetGame.currentLevelInstanceID, Active, Rows };
        string wire = (string)Call(points, "Encode", encode);
        object[] decode = { wire, (int)NetGame.currentLevelInstanceID, 0, null };
        Check((bool)Call(points, "TryDecode", decode) && ((IList)decode[3]).Count == 3 && (int)decode[2] == Active, "snapshot round-trips names, point kinds and active save");
        decode[1] = (int)NetGame.currentLevelInstanceID + 1;
        Check(!(bool)Call(points, "TryDecode", decode), "snapshot from another level instance is rejected");
        foreach (string bad in new[] { "", "!", Convert.ToBase64String(new byte[] { 1, 2, 3 }), wire.Substring(0, wire.Length - 4) })
            Check(!(bool)Call(points, "TryDecode", new object[] { bad, (int)NetGame.currentLevelInstanceID, 0, null }), "corrupt or truncated snapshot rejected");
        NetGame.isLocal = false; NetGame.isClient = true;
        Call(points, "SetServerCapability", true); Call(points, "ReceiveSnapshot", wire);
        Check(Rows.Count == 3 && Active != 0, "client receives shared points and active checkpoint");
        Call(points, "SetServerCapability", true);
        Check(!(bool)points.GetField("requestPending", All).GetValue(null), "repeated capability messages do not create a snapshot request loop");
        Game.currentLevel = null; Call(points, "Tick");
        Check((bool)Call(points, "get_ServerSupported"), "client retains server capability during level loading");
        Game.currentLevel = level; Call(points, "Tick"); Call(points, "ReceiveSnapshot", wire);
        Check(Rows.Count == 3, "late-loading client can receive shared points after its level is ready");
        Check(!(bool)Call(points, "Add", new object[] { Enum.ToObject(kind, 1), "fake", Vector3.zero, 0f, null }), "client cannot mutate authoritative point list");
        NetGame.isClient = false; NetGame.isLocal = true;
        game.currentCheckpointNumber = 1;
        Call(points, "OnOriginalSaveChanged");
        Check(Active == 0, "advancing original progress releases custom save override");

        map = new GameObject("MapUnderTest").AddComponent(mapType); ((Behaviour)map).enabled = false;
        Check(!(bool)Get(map, "pointPanelOpen"), "F10 path point panel is collapsed by default");
        Set(map, "pointPanelOpen", true);
        Set(map, "levelObject", levelObject);
        CallMap("set_IsWorldMapOpen", true);
        var camera = new GameObject("MapCamera").AddComponent<Camera>(); camera.enabled = false;
        camera.orthographic = true; camera.orthographicSize = 50f; camera.transform.position = new Vector3(15, 160, 0); camera.transform.rotation = Quaternion.Euler(90, 0, 0);
        Set(map, "mapCamera", camera);
        var texture = new RenderTexture(1280, 720, 24); texture.Create(); Set(map, "mapTexture", texture);
        var clearCamera = new GameObject("ScreenClear").AddComponent<Camera>(); clearCamera.clearFlags = CameraClearFlags.SolidColor; clearCamera.backgroundColor = Color.black; clearCamera.cullingMask = 0;
        var floor = GameObject.CreatePrimitive(PrimitiveType.Cube); floor.transform.position = new Vector3(15, 78, 0); floor.transform.localScale = new Vector3(100, 2, 100);
        CallMap("CapturePointMarkers");
        Check(((IList)Get(map, "mapPoints")).Count == 5, "F10 combines original, custom and warp markers");
        draw = verifyHits = true;
        for (int i = 0; i < 6; i++) yield return null;
        Check(guiError == null && repaints > 0 && !verifyHits && Get(map, "labelStyle") != null, "F10 panel, markers and coordinate controls repaint in real Unity");
        CallMap("OpenPointContext", Rows[0], new Vector2(300, 120));
        for (int i = 0; i < 3; i++) yield return null;
        Check(guiError == null && (bool)Get(map, "contextOpen"), "point right-click menu repaints in real Unity");
        CallMap("OpenPointContext", null, new Vector2(300, 120)); Set(map, "hasGround", true); Set(map, "groundPosition", new Vector3(5, 80, 5));
        for (int i = 0; i < 3; i++) yield return null;
        Check(guiError == null, "ground right-click creation menu repaints in real Unity");
        captureTheme = true;
        Theme(true);
        CallMap("PointNotice", "主题提示测试");
        CallMap("CapturePlayerMarkers");
        for (int i = 0; i < 4; i++) yield return null;
        Check(guiError == null && Themed("label:大地图", "#FF0000") && Themed("button:显示全图", "#FF0000"), "F10 title and toolbar follow menu color, bold and italic settings");
        Check(Themed("label:本局路径点 · ★当前存档", "#FF0000") && Themed("button:刷新路径点", "#FF0000"), "path point panel uses shared menu text formatting");
        Check(Themed("label:◆ 桥头 甲", "#FF0000") && Themed("button:◆ 桥头 甲", "#FF0000"), "warp map label and list row follow menu colors instead of point tint");
        Check(themeText.Any(p => p.Key.StartsWith("label:X Y Z：") && p.Value.Contains("<color=#FF0000>")), "live coordinate label follows menu colors");
        Check(themeText.Any(p => p.Key.StartsWith("label:") && p.Key.Contains("自己") && p.Value.Contains("<color=#FF0000>")), "player marker text follows menu colors");
        Check(Themed("label:主题提示测试", "#FF0000") && Themed("label:选中的地面", "#FF0000") && Themed("button:在此创建 warp", "#FF0000"), "notices and right-click menus follow menu colors");
        Check(plainStyles.Count == 0, "all captured F10 labels and buttons enable rich-text formatting");
        Theme(true, "#00FF00");
        for (int i = 0; i < 3; i++) yield return null;
        Check(Themed("label:大地图", "#00FF00") && Themed("button:显示全图", "#00FF00"), "changing menu palette updates already-open F10 controls");
        Theme(false);
        for (int i = 0; i < 3; i++) yield return null;
        Check(themeText.ContainsKey("label:大地图") && !themeText["label:大地图"].Contains("<color=")
            && !themeText["button:显示全图"].Contains("<color="), "disabling menu colors restores plain F10 text without restarting");
        captureTheme = false;
        Set(map, "contextOpen", false);
        yield return null;
        ScreenCapture.CaptureScreenshot(Path.Combine(Doorstop.Entrypoint.Output, "f10.png"));
        for (int i = 0; i < 3; i++) yield return null;
        draw = false;
        CallMap("ResetMapInteraction");
        Check(!(bool)Get(map, "pointPanelOpen"), "closing and reopening F10 starts with path points collapsed");
        Set(map, "pointPanelOpen", true);
        Call(points, "Clear");
        int beforeUiCreate = Rows.Count;
        Set(map, "pointName", "界面创建测试");
        CallMap("CreatePoint", Enum.ToObject(kind, 1), new Vector3(15, 80, 15));
        Check(Rows.Count == beforeUiCreate + 1, "production F10 creation path accepts a typed name: " + Get(map, "mapNotice"));
        Set(map, "pointName", "");
        CallMap("CreatePoint", Enum.ToObject(kind, 1), new Vector3(16, 80, 16));
        Check(Rows.Count == beforeUiCreate + 2, "production F10 creation path auto-names an empty name: " + Get(map, "mapNotice"));
        draw = true;
        Set(map, "pointName", "实际按钮创建");
        pressButton = "在我这里创建 warp";
        for (int i = 0; i < 3; i++) yield return null;
        Check(guiError == null && pressButton == null && Rows.Count == beforeUiCreate + 3,
            "actual F10 create button creates a named point: " + Get(map, "mapNotice"));
        Check(Vector3.Distance((Vector3)Get(Rows[Rows.Count - 1], "position"), player.transform.position) < 0.25f,
            "actual create button preserves the player's world coordinates through protected calls");
        Set(map, "pointName", "");
        pressButton = "在我这里创建 warp";
        for (int i = 0; i < 3; i++) yield return null;
        Check(guiError == null && pressButton == null && Rows.Count == beforeUiCreate + 4,
            "actual F10 create button creates an unnamed point: " + Get(map, "mapNotice"));
        Check((string)Get(Rows[Rows.Count - 1], "name") == "warp2" && (string)Get(map, "pointName") == "", "unnamed creation assigns warp2 and clears the name field");
        Add("Warp", "WARP3", new Vector3(17, 80, 17));
        pressButton = "在我这里创建 warp";
        for (int i = 0; i < 3; i++) yield return null;
        Check(guiError == null && pressButton == null && (string)Get(Rows[Rows.Count - 1], "name") == "warp4", "auto name skips manually reserved names regardless of case");
        pressButton = "在我这里创建存档点";
        for (int i = 0; i < 3; i++) yield return null;
        Check(guiError == null && pressButton == null && (string)Get(Rows[Rows.Count - 1], "name") == "存档点1", "checkpoint button auto-names an empty name independently from warp");
        pressButton = "在我这里创建存档点";
        for (int i = 0; i < 3; i++) yield return null;
        Check(guiError == null && pressButton == null && (string)Get(Rows[Rows.Count - 1], "name") == "存档点2", "repeated empty checkpoint creation advances its automatic number");
        Check(Command("setwarp", net.local, player, out result) && (string)Get(Rows[Rows.Count - 1], "name") == "warp5", "setwarp without arguments also allocates an unused name");
        CallMap("OpenPointContext", null, new Vector2(300, 120));
        Set(map, "hasGround", true); Set(map, "groundPosition", new Vector3(55, 80, 20));
        pressButton = "在此创建 warp";
        for (int i = 0; i < 3; i++) yield return null;
        Check(guiError == null && pressButton == null && (string)Get(Rows[Rows.Count - 1], "name") == "warp6"
            && (Vector3)Get(Rows[Rows.Count - 1], "position") == new Vector3(55, 80, 20), "ground context button creates auto-named warp at selected coordinates");
        pressButton = "在此创建存档点";
        for (int i = 0; i < 3; i++) yield return null;
        Check(guiError == null && pressButton == null && (string)Get(Rows[Rows.Count - 1], "name") == "存档点3"
            && (Vector3)Get(Rows[Rows.Count - 1], "position") == new Vector3(55, 80, 20), "ground context button creates auto-named checkpoint at selected coordinates");
        draw = false;
        Call(points, "Clear");
        Check(Rows.Count == 0 && Active == 0 && ((IDictionary)points.GetField("triggers", All).GetValue(null)).Count == 0, "new round cleanup removes points, active save and all trigger objects");
        Add("Warp", "换图清理", Vector3.zero);
        Game.currentLevel = null; Call(points, "Tick");
        Check(Rows.Count == 0, "leaving level clears all session points");
    }

    void OnGUI()
    {
        if (!draw || guiError != null) return;
        try
        {
            ui.GetMethod("EnsureStyles", All).Invoke(null, null);
            CallMap("OnGUI");
            if (Event.current.type == EventType.Repaint)
            {
                repaints++;
                if (verifyHits)
                {
                    verifyHits = false;
                    float width = (float)Call(ui, "get_GuiScreenWidth");
                    float height = (float)Call(ui, "get_GuiScreenHeight");
                    Rect image = new Rect(12, 56, width - 312, height - 152);
                    object[] rectangles = { Rows[0], image, new Rect(), new Rect() };
                    Check((bool)CallMap("PointRects", rectangles), "visible point has clickable marker bounds");
                    Event previous = Event.current;
                    try
                    {
                        Event.current = new Event { type = EventType.MouseDown, button = 1, mousePosition = ((Rect)rectangles[2]).center };
                        Check((bool)CallMap("OpenPointContextAt", new object[] { image }), "right-click on actual projected point opens its menu");
                        Event.current = new Event { type = EventType.MouseDown, button = 1, mousePosition = image.center };
                        CallMap("OpenGroundContext", new object[] { image });
                        Check((bool)Get(map, "hasGround") && Math.Abs(((Vector3)Get(map, "groundPosition")).y - 80f) < 0.1f, "map ray selects actual floor and computes one-meter spawn clearance");
                    }
                    finally { Event.current = previous; }
                }
            }
        }
        catch (Exception error) { guiError = error; Log("GUI FAIL " + error); }
    }
}
