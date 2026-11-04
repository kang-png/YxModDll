using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using HarmonyLib;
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
                new GameObject("PlayerNetworkInfoProbe").AddComponent<PlayerNetworkInfoProbe>();
            };
        }
    }
}

public sealed class PlayerNetworkInfoProbe : MonoBehaviour
{
    const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
    const ulong LocalId = 76561198000000001, HostId = 76561198000000002, GuestId = 76561198000000003;
    static readonly Dictionary<string, string> symbols = new Dictionary<string, string>();
    static P2PSessionState_t session;
    static bool hasSession = true, developer = true;
    static ulong queriedId;
    static int sessionQueries;
    static string language = "Chinese";
    static bool Session(CSteamID __0, ref P2PSessionState_t __1, ref bool __result)
    { queriedId = __0.m_SteamID; sessionQueries++; __1 = session; __result = hasSession; return false; }
    static bool Developer(ref bool __result) { __result = developer; return false; }
    static bool Language(ref string __result) { __result = language; return false; }
    static IEnumerator Location(Action<string> result) { result("Shanghai"); yield break; }
    static bool RemoteLocation(Action<string> __1, ref IEnumerator __result) { __result = Location(__1); return false; }
    static PlayerNetworkInfoProbe current;
    sealed class Paint { internal string Text; internal Rect Rect; internal float Required; }
    readonly List<Paint> paints = new List<Paint>();
    Type ui, panel, ip, bridge, channel;
    NetGame game;
    Human local, host, guest;
    Human selected;
    bool draw;
    int checks, repaints;
    float panelWidth = 380;
    Exception guiError;
    Font font;
    bool nativeFits;
    string Symbol(string key) { string value; return symbols.TryGetValue(key, out value) ? value : key; }
    Type T(string name) => Doorstop.Entrypoint.Product.GetType(Symbol(name), true);
    string Member(Type type, string kind, string name)
    {
        string value;
        return symbols.TryGetValue(type.FullName + "|" + kind + "|" + name, out value) ? value : name;
    }
    MethodInfo Method(Type type, string name)
    {
        MethodInfo method = type.GetMethod(Member(type, "m", name), All);
        if (method == null) throw new MissingMethodException(type.FullName, name);
        return method;
    }
    object Call(Type type, string name, params object[] args) => Method(type, name).Invoke(null, args);
    void Set(Type type, string name, object value) => type.GetField(Member(type, "f", name), All).SetValue(null, value);
    object Get(Type type, string name) => type.GetField(Member(type, "f", name), All).GetValue(null);
    static void Log(string text) => File.AppendAllText(Path.Combine(Doorstop.Entrypoint.Output, "results.txt"), text + "\n");
    void Check(bool ok, string text) { if (!ok) throw new Exception(text); checks++; Log("PASS " + text); }
    static string Plain(string value) => Regex.Replace(value ?? "", "<[^>]*>", "");
    static void PaintLabel(Rect __0, GUIContent __1, GUIStyle __2)
    {
        if (current == null || !current.draw || Event.current.type != EventType.Repaint || string.IsNullOrEmpty(__1.text)) return;
        if (__1.text == "Native reference")
        {
            current.nativeFits = Math.Abs(__0.height - __2.CalcHeight(__1, __0.width)) < 1;
            return;
        }
        Type renderer = Doorstop.Entrypoint.Product.GetType("YxModDll.Mod.Emoji.EmojiModGui", true);
        object layout = renderer.GetMethod("Layout", All).Invoke(null, new object[] {
            __1.text, __2, __0.width - __2.padding.horizontal, __2.wordWrap, __2.richText, false, __0 });
        float height = (float)layout.GetType().GetField("Height", All).GetValue(layout) + __2.padding.vertical;
        current.paints.Add(new Paint { Text = Plain(__1.text), Rect = __0, Required = height });
    }
    Human Player(ulong id, uint hostId, bool own, bool connection)
    {
        var root = new GameObject("Player fixture"); root.SetActive(false);
        var player = root.AddComponent<NetPlayer>();
        var human = root.AddComponent<Human>();
        var netHost = new NetHost(connection ? (object)new CSteamID(id) : null, "Fixture") { hostId = hostId, isLocal = own };
        player.host = netHost; player.skinUserId = id.ToString(); player.isLocalPlayer = own; player.human = human; human.player = player;
        netHost.players.Add(player); game.players.Add(player);
        return human;
    }
    void Seed(Human player)
    {
        selected = player;
        Set(panel, "networkInfoSteamId", player.player.skinUserId);
        Set(panel, "networkInfoIpAddress", "203.0.113.42");
        Set(panel, "networkInfoType", "直连");
        Set(panel, "networkInfoLocation", "Shanghai");
        Set(panel, "networkInfoLocationResolved", true);
        Set(panel, "networkInfoLocationQueryRunning", false);
        Set(panel, "nextNetworkInfoRefreshTime", float.PositiveInfinity);
        Call(panel, "InvalidateNetworkInfoDisplay");
    }
    bool ReadSession(NetHost target, out string address)
    {
        object[] args = { target, null, null };
        bool result = (bool)Call(ip, "TryGetPlayerP2PSessionState", args);
        address = (string)args[2]; return result;
    }
    void Refresh() { Call(panel, "RefreshSelectedPlayerNetworkInfo", guest.player.skinUserId, guest.player.host); }
    void ClearQuality() { ((IDictionary)Get(bridge, "quality")).Clear(); }
    IEnumerator Frames()
    {
        int start = repaints;
        while (repaints < start + 3) { if (guiError != null) throw new Exception("GUI failed", guiError); yield return null; }
        yield return new WaitForEndOfFrame();
        if (guiError != null) throw new Exception("GUI failed", guiError);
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
        if (!failed) Log("DONE " + checks + " checks; Unity=" + Application.unityVersion);
        Application.Quit();
    }
    IEnumerator Run()
    {
        current = this;
        string map = Path.Combine(Path.GetDirectoryName(Doorstop.Entrypoint.Product.Location), "network-symbols.tsv");
        if (File.Exists(map)) foreach (string row in File.ReadAllLines(map)) { string[] pair = row.Split('\t'); symbols[pair[0]] = pair[1]; }
        foreach (MonoBehaviour other in FindObjectsOfType<MonoBehaviour>()) if (other != this) other.enabled = false;
        foreach (Camera other in FindObjectsOfType<Camera>()) other.enabled = false;
        var camera = new GameObject("Clear fixture", typeof(Camera)).GetComponent<Camera>();
        camera.cullingMask = 0; camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.12f, .12f, .12f);
        ui = T("YxModDll.Mod.UI"); panel = T("YxModDll.Mod.UI_WanJia"); ip = T("YxModDll.Mod.IPUtils");
        bridge = T("YxModDll.Mod.ModNetwork"); channel = T("HffMod.Interop.ModChannel");
        var harmony = new Harmony("yxmod.player-network-fixture");
        Log("PATCH Steam session");
        harmony.Patch(typeof(SteamNetworking).GetMethod("GetP2PSessionState", All), prefix: new HarmonyMethod(typeof(PlayerNetworkInfoProbe), nameof(Session)));
        Log("PATCH developer visibility");
        harmony.Patch(Method(T("YxModDll.Mod.Chat"), "IsLocalDeveloper"), prefix: new HarmonyMethod(typeof(PlayerNetworkInfoProbe), nameof(Developer)));
        Log("PATCH location query");
        harmony.Patch(Method(ip, "GetRemoteLocationAsync"), prefix: new HarmonyMethod(typeof(PlayerNetworkInfoProbe), nameof(RemoteLocation)));
        Log("PATCH language");
        harmony.Patch(typeof(I2.Loc.LocalizationManager).GetProperty("CurrentLanguage").GetGetMethod(), prefix: new HarmonyMethod(typeof(PlayerNetworkInfoProbe), nameof(Language)));
        Log("PATCH label capture");
        harmony.Patch(typeof(GUI).GetMethod("Label", All, null, new[] { typeof(Rect), typeof(GUIContent), typeof(GUIStyle) }, null),
            prefix: new HarmonyMethod(typeof(PlayerNetworkInfoProbe), nameof(PaintLabel)) { priority = Priority.First });
        var fixture = new GameObject("Network fixture"); fixture.SetActive(false);
        game = fixture.AddComponent<NetGame>(); fixture.SetActive(true); game.enabled = false; NetGame.instance = game;
        local = Player(LocalId, 1, true, false); host = Player(HostId, 0, false, true); guest = Player(GuestId, 2, false, false);
        game.local = local.player.host; game.server = host.player.host;
        NetGame.isLocal = false; NetGame.isClient = true; NetGame.isServer = false;
        session = new P2PSessionState_t { m_bConnectionActive = 1, m_nRemoteIP = 0xCB00712A };
        string address;
        Check(ReadSession(host.player.host, out address) && queriedId == HostId && address == "203.0.113.42", "host uses its actual Steam connection");
        Check(ReadSession(guest.player.host, out address) && queriedId == GuestId && address == "203.0.113.42", "guest mesh resolves account without a game connection");
        int before = sessionQueries;
        Check(!ReadSession(local.player.host, out address) && sessionQueries == before, "local host is skipped without querying Steam");
        guest.player.skinUserId = "invalid";
        Check(!ReadSession(guest.player.host, out address) && sessionQueries == before, "invalid account is skipped without querying Steam");
        guest.player.skinUserId = GuestId.ToString();
        guest.player.host.connection = "unsupported";
        Check(!ReadSession(guest.player.host, out address) && sessionQueries == before, "non-Steam game connection is skipped");
        guest.player.host.connection = null;
        Seed(guest); Refresh();
        Check((string)Get(panel, "networkInfoType") == "直连" && (string)Get(panel, "networkInfoIpAddress") == "203.0.113.42", "active direct guest exposes the remote address");
        session.m_bUsingRelay = 1; Refresh();
        Check((string)Get(panel, "networkInfoType") == "中转" && Get(panel, "networkInfoIpAddress") == null && Get(panel, "networkInfoLocation") == null, "relay clears cached direct address and location");
        session.m_bConnectionActive = 0; session.m_bConnecting = 1; Refresh();
        Check((string)Get(panel, "networkInfoType") == "连接中" && Get(panel, "networkInfoIpAddress") == null, "connecting relay does not claim an active route");
        session.m_bConnecting = 0; Refresh();
        Check((string)Get(panel, "networkInfoType") == "未连接" && Get(panel, "networkInfoIpAddress") == null, "inactive session hides stale IP");
        hasSession = false; Refresh();
        Check((string)Get(panel, "networkInfoType") == "未知" && Get(panel, "networkInfoIpAddress") == null, "missing session hides stale IP");
        hasSession = true; session.m_bUsingRelay = 0; session.m_bConnectionActive = 1; session.m_nRemoteIP = 0; Refresh();
        Check((string)Get(panel, "networkInfoType") == "直连" && Get(panel, "networkInfoIpAddress") == null, "direct session with no remote IP stays address-free");
        session.m_nRemoteIP = 0xCB00712A;
        Type peerType = T("HffMod.Interop.ModPeer");
        object peer = Activator.CreateInstance(peerType, All, null, new object[] { GuestId }, null);
        foreach (var item in new Dictionary<string, object> { {"Mod", "HumanMod"}, {"Version", "2026.11.4.3+p2p1"}, {"Negotiated", true},
            {"Rtt", 177f}, {"Jitter", 42f}, {"ProbeTimeouts", 6}, {"ReceivedBytes", 2579L}, {"SentBytes", 2846L} }) peerType.GetField(item.Key, All).SetValue(peer, item.Value);
        ((IDictionary)Get(channel, "peers"))[GuestId] = peer;
        font = Font.CreateDynamicFontFromOSFont(new[] { "Microsoft YaHei", "Arial" }, 20);
        Seed(guest); draw = true;
        foreach (float width in new[] { 260f, 380f }) foreach (float scale in new[] { .5f, 1f, 1.5f, 2f })
        {
            panelWidth = width; Call(ui, "ApplyCustomGuiScale", scale);
            var frames = Frames(); while (frames.MoveNext()) yield return frames.Current;
            if (paints.Count < 6 || paints.Any(p => p.Required > p.Rect.height + 1))
                foreach (Paint paint in paints) Log("LAYOUT " + paint.Text.Replace('\n', '|') + " rect=" + paint.Rect + " required=" + paint.Required);
            Check(paints.Count >= 6 && paints.All(p => p.Required <= p.Rect.height + 1), "all diagnostic/location text fits: width=" + width + " scale=" + scale);
            Paint info = paints.Single(p => p.Text.StartsWith("P2P:"));
            Check(info.Text.Contains("\nIP: 203.0.113.42") && info.Text.Contains("\n归属地: Shanghai"), "IP and location use separate rows at width=" + width + " scale=" + scale);
        }
        panelWidth = 380; Call(ui, "ApplyCustomGuiScale", 2f);
        var preview = Frames(); while (preview.MoveNext()) yield return preview.Current;
        if (File.Exists(Path.Combine(Doorstop.Entrypoint.Output, "capture.flag")))
        {
            var image = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, Screen.width, Screen.height), 0, 0); image.Apply();
            File.WriteAllBytes(Path.Combine(Doorstop.Entrypoint.Output, "player-network-info.png"), image.EncodeToPNG()); Destroy(image);
        }
        developer = false; Call(panel, "InvalidateNetworkInfoDisplay");
        var ordinary = Frames(); while (ordinary.MoveNext()) yield return ordinary.Current;
        Check(paints.Single(p => p.Text.StartsWith("P2P:")).Text.Contains("Shanghai") && !paints.Any(p => p.Text.Contains("IP:")), "ordinary user retains location without raw IP");
        developer = true;
        session.m_bConnectionActive = 0; session.m_bConnecting = 1; ClearQuality();
        var connecting = Frames(); while (connecting.MoveNext()) yield return connecting.Current;
        Check(paints.Any(p => p.Text.Contains("P2P 连接中")) && !paints.Any(p => p.Text.Contains("P2P 直连")), "diagnostics distinguish connecting from active direct");
        Seed(local);
        var own = Frames(); while (own.MoveNext()) yield return own.Current;
        Check(!paints.Any(p => p.Text.StartsWith("P2P:")), "selected local player has no remote address section");
        NetGame.isClient = false; NetGame.isServer = true; Seed(guest);
        var server = Frames(); while (server.MoveNext()) yield return server.Current;
        Check(paints.Any(p => p.Text.StartsWith("P2P:")), "host still sees selected remote player info");
        language = "English"; Seed(guest);
        var english = Frames(); while (english.MoveNext()) yield return english.Current;
        Check(paints.Any(p => p.Text.Contains("\nLocation: Shanghai")) && paints.All(p => p.Required <= p.Rect.height + 1), "translated location also fits");
        Check(sessionQueries < 40, "GUI refresh does not repeatedly query sessions between refresh intervals");
        Check(nativeFits, "game labels outside the Mod scope retain native text metrics");
    }
    void OnGUI()
    {
        if (!draw || guiError != null) return;
        try
        {
            GUI.skin.font = font;
            using ((IDisposable)Call(ui, "BeginGuiScale"))
            {
                Call(ui, "EnsureStyles");
                if (Event.current.type == EventType.Repaint) paints.Clear();
                GUILayout.BeginArea(new Rect(20, 20, panelWidth, 1100));
                GUILayout.BeginScrollView(Vector2.zero, GUILayout.ExpandWidth(true));
                Call(bridge, "DrawPlayer", guest.player);
                Call(panel, "DrawSelectedPlayerNetworkInfo", selected);
                GUILayout.EndScrollView();
                GUILayout.EndArea();
                if (Event.current.type == EventType.Repaint) repaints++;
            }
            GUILayout.BeginArea(new Rect(900, 20, 300, 100));
            GUILayout.Label("Native reference", GUI.skin.label);
            GUILayout.EndArea();
        }
        catch (Exception error) { guiError = error; Log("GUI FAIL " + error); }
    }
}
