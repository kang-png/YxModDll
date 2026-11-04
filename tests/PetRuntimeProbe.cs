using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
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
            File.AppendAllText(Path.Combine(Output, "results.txt"), "PRODUCT_LOADED\n");
            bool started = false;
            SceneManager.sceneLoaded += (a, b) => {
                if (started) return; started = true;
                new GameObject("PetRuntimeProbe").AddComponent<PetRuntimeProbe>();
            };
        }
    }
}

public sealed partial class PetRuntimeProbe : MonoBehaviour
{
    const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
    sealed class Packet { internal NetHost Host; internal byte[] Bytes; internal int Frame; }
    static readonly List<Packet> packets = new List<Packet>();
    static readonly Dictionary<string, string> symbols = new Dictionary<string, string>();
    static bool Reliable(NetHost __0, NetStream __1) { Record(__0, __1, 0); return false; }
    static bool Unreliable(NetHost __0, NetStream __1, int __2) { Record(__0, __1, __2); return false; }
    static bool Language(ref string __result) { __result = "Chinese Simplified"; return false; }
    static bool LobbyOwnerId(ref ulong __result) { __result = 76561198000000001UL; return false; }
    static int steamCalls;
    static bool steamUnavailable;
    static bool AccountSteam(ref CSteamID __result)
    {
        steamCalls++;
        if (steamUnavailable) throw new InvalidOperationException("Steam API has shut down");
        __result = new CSteamID(76561198000000001UL); return false;
    }
    static void Record(NetHost host, NetStream stream, int frame)
    {
        byte[] bytes = new byte[stream.UseBuffedSize()]; Array.Copy(stream.GetOriginalBuffer(), bytes, bytes.Length);
        packets.Add(new Packet { Host = host, Bytes = bytes, Frame = frame });
    }
    Type hostUI;
    Component system;
    NetGame game;
    NetHost local, guest, vanilla;
    int checks, repaints;
    bool draw;
    Exception guiError;
    static bool watchUi;
    static int petPaints;
    static float petMatrixScale;
    static string headerText;
    static Font headerFont;
    static bool headerRich;
    static readonly HashSet<string> clippedLabels = new HashSet<string>();
    static void PetPaint()
    {
        if (!watchUi || Event.current.type != EventType.Repaint) return;
        petPaints++;
        petMatrixScale = GUI.matrix.MultiplyVector(Vector3.up).magnitude;
    }
    static void LabelPaint(Rect __0, GUIContent __1, GUIStyle __2)
    {
        if (!watchUi || Event.current.type != EventType.Repaint || __1.text == null) return;
        if (__1.text.StartsWith("<size=24><b>", StringComparison.Ordinal))
        { headerText = __1.text; headerFont = __2.font; headerRich = __2.richText; }
        if (__2.font == null || !__2.font.name.Contains("YaHei")) return;
        Type gui = Doorstop.Entrypoint.Product.GetType("YxModDll.Mod.Emoji.EmojiModGui", true);
        object layout = gui.GetMethod("Layout", All).Invoke(null, new object[] {
            __1.text, __2, __0.width - __2.padding.horizontal, __2.wordWrap, __2.richText, false, __0 });
        float required = (float)layout.GetType().GetField("Height", All).GetValue(layout) + __2.padding.vertical;
        if (required > __0.height + 1f) clippedLabels.Add(__1.text + ": " + required + " > " + __0.height);
    }
    static string click;
    static bool Click(GUIContent __1, GUIStyle __2, ref bool __result)
    {
        if (click == null || Event.current.type != EventType.Repaint) return true;
        string plain = System.Text.RegularExpressions.Regex.Replace(__1.text ?? "", "<[^>]*>", "");
        if (plain != click) return true;
        click = null; __result = true; return false;
    }
    static void Log(string message) => File.AppendAllText(Path.Combine(Doorstop.Entrypoint.Output, "results.txt"), message + "\n");
    void Check(bool ok, string label) { if (!ok) throw new Exception(label); checks++; Log("PASS " + label); }
    string Symbol(string key) => symbols.TryGetValue(key, out string value) ? value : key;
    Type T(string name) => Doorstop.Entrypoint.Product.GetType(Symbol("YxModDll.Mod.Pets." + name), true);
    string Member(Type type, string kind, string name) => symbols.TryGetValue(type.FullName + "|" + kind + "|" + name, out string value) ? value : name;
    object Get(object target, string name) => target.GetType().GetField(Member(target.GetType(), "f", name), All).GetValue(target);
    void Set(object target, string name, object value) => target.GetType().GetField(Member(target.GetType(), "f", name), All).SetValue(target, value);
    object Call(Type type, string name, params object[] args) => type.GetMethods(All).Single(m => m.Name == Member(type, "m", name) && m.GetParameters().Length == args.Length).Invoke(null, args);
    object Invoke(object target, string name, params object[] args) => target.GetType().GetMethods(All).Single(m => m.Name == Member(target.GetType(), "m", name) && m.GetParameters().Length == args.Length).Invoke(target, args);
    NetHost Host(string id, uint coop = 0)
    {
        var go = new GameObject("Player " + id); go.SetActive(false);
        NetPlayer player = go.AddComponent<NetPlayer>(); player.enabled = false;
        var host = new NetHost(new CSteamID(0), "Fixture"); host.hostId = 2; host.isReady = true;
        player.host = host; player.skinUserId = id; player.localCoopIndex = coop; player.netId = (uint)(100 + game.players.Count);
        host.players.Add(player); game.players.Add(player); return host;
    }
    void RenderableHuman(NetPlayer player)
    {
        Game template = Resources.FindObjectsOfTypeAll<Game>().First(g => g.ragdollPrefab != null);
        var root = new GameObject("BodyFixture");
        root.AddComponent<Rigidbody>(); root.AddComponent<SphereCollider>(); root.AddComponent<SpringJoint>();
        var ragdoll = Instantiate(template.ragdollPrefab.gameObject, root.transform).GetComponent<Ragdoll>(); ragdoll.BindBall(root.transform);
        foreach (var component in root.GetComponentsInChildren<MonoBehaviour>()) component.enabled = false;
        root.SetActive(false);
        Human human = root.AddComponent<Human>(); human.enabled = false; human.ragdoll = ragdoll; human.player = player; player.human = human;
        Human.all.Add(human);
        foreach (Camera old in FindObjectsOfType<Camera>()) { old.tag = "Untagged"; old.enabled = false; }
        Camera camera = new GameObject("PetFixtureCamera").AddComponent<Camera>(); camera.tag = "MainCamera";
        camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(0.12f, 0.14f, 0.16f);
        camera.transform.position = ragdoll.partHips.transform.position + new Vector3(0, 0, -4); camera.transform.rotation = Quaternion.identity;
    }
    byte[] PetArgs(string pet, string action, string name)
    {
        Type wire = Doorstop.Entrypoint.Product.GetType("HffMod.Interop.ModWire", true);
        return (byte[])Call(wire, "Join", new object[] { new byte[][] { (byte[])Call(wire, "Text", pet), (byte[])Call(wire, "Text", action), (byte[])Call(wire, "Text", name) } });
    }
    byte[] EmoteArgs(string name, ushort ticks)
    {
        Type wire = Doorstop.Entrypoint.Product.GetType("HffMod.Interop.ModWire", true);
        return (byte[])Call(wire, "Join", new object[] { new byte[][] { (byte[])Call(wire, "Text", name), new byte[] { (byte)ticks, (byte)(ticks >> 8) } } });
    }
    IEnumerator VerifyPetChannel()
    {
        Assembly product = Doorstop.Entrypoint.Product;
        Type peerType = product.GetType("HffMod.Interop.ModPeer", true), channel = product.GetType("HffMod.Interop.ModChannel", true);
        Type petChannel = T("PetChannel"), remote = T("RemotePetManager");
        object peer = Activator.CreateInstance(peerType, All, null, new object[] { 76561198000000002UL }, null);
        Set(peer, "Negotiated", true); Set(peer, "Caps", Enum.ToObject(peerType.GetField("Caps", All).FieldType, 1));
        IDictionary peers = (IDictionary)channel.GetField("peers", All).GetValue(null); peers.Add(76561198000000002UL, peer);
        IDictionary pets = (IDictionary)remote.GetField(Member(remote, "f", "pets"), All).GetValue(null);
        byte[] state = PetArgs("cat", "mature", "跨Mod 猫");
        Call(petChannel, "Receive", peer, (byte)2, state);
        Check(pets.Contains(76561198000000002UL) && (string)Get(pets[76561198000000002UL], "name") == "跨Mod 猫", "HumanMod 0x02 state applies the exact skinUserId, stable catalog and Unicode name");
        Call(petChannel, "Receive", peer, (byte)1, EmoteArgs("喜欢", 20));
        Check((int)Get(pets[76561198000000002UL], "emoteFrame") == 4, "HumanMod 0x01 emote maps to the common expression frame");
        Call(petChannel, "Receive", peer, (byte)2, PetArgs("../outside", "mature", "bad"));
        Call(petChannel, "Receive", peer, (byte)2, PetArgs("cat", "../outside", "bad"));
        Check((string)Get(pets[76561198000000002UL], "name") == "跨Mod 猫", "unknown pets and appearances cannot become resource paths");
        Call(petChannel, "Receive", peer, (byte)2, state.Take(state.Length - 1).ToArray());
        Check((string)Get(pets[76561198000000002UL], "name") == "跨Mod 猫", "truncated state cannot replace a valid pet");
        Call(petChannel, "Receive", peer, (byte)2, PetArgs("cat", "mature", "<大猫>\n"));
        Check((string)Get(pets[76561198000000002UL], "name") == "大猫 ", "received names are cleaned for Yx UI rendering");
        Call(petChannel, "Receive", peer, (byte)2, PetArgs("", "off", ""));
        Check(!pets.Contains(76561198000000002UL), "HumanMod off state removes the billboard entry");
        Set(peer, "Negotiated", false); Call(petChannel, "Receive", peer, (byte)2, state);
        Check(!pets.Contains(76561198000000002UL), "unnegotiated old HumanMod packets cannot enable pet state");
        Set(peer, "Negotiated", true);
        Check(product.GetType("YxModDll.Mod.Pets.PetNetScope", false) == null && product.GetType("YxModDll.Mod.Pets.PetNetState", false) == null
            && !product.GetTypes().Any(type => type.IsSubclassOf(typeof(NetScope))), "production product has no pet native NetScope component or state codec");
        peers.Clear();
        // Exercise the real command adapter, including source authority and the bit-stream boundary.
        Type bridge = product.GetType("YxModDll.Mod.ModNetwork", true), skin = product.GetType("YxModDll.Mod.SkinSync", true), wire = product.GetType("HffMod.Interop.ModWire", true);
        var fixtureHarmony = new Harmony("yxmod.p2p-authority-fixture");
        MethodInfo lobbyOwnerMethod = channel.GetProperty("ServerId", All).GetGetMethod();
        fixtureHarmony.Patch(lobbyOwnerMethod, prefix: new HarmonyMethod(typeof(PetRuntimeProbe), nameof(LobbyOwnerId)));
        try
        {
            Call(skin, "Reset");
            byte[] message = (byte[])Call(wire, "Message", local.hostId, "[YxMod][skincaps]", "1");
            Call(bridge, "Receive", peer, (byte)0x90, message);
            Check(!(bool)skin.GetProperty("ServerSupportsRelay", All).GetValue(null, null), "another client cannot impersonate the host capability reply");
            object serverPeer = Activator.CreateInstance(peerType, All, null, new object[] { 76561198000000001UL }, null);
            Call(bridge, "Receive", serverPeer, (byte)0x90, message);
            Check((bool)skin.GetProperty("ServerSupportsRelay", All).GetValue(null, null), "dedicated message enters the real Yx handler at the correct four-bit boundary");
            Set(serverPeer, "Mod", "HumanMod"); Set(serverPeer, "Negotiated", true);
            Set(serverPeer, "Caps", Enum.ToObject(peerType.GetField("Caps", All).FieldType, 24));
            peers.Add(76561198000000001UL, serverPeer);
            Check((bool)bridge.GetProperty("HumanHostControls", All).GetValue(null, null), "negotiated HumanMod Controls enable the existing common feature entrances");
            Check((bool)Call(bridge, "TrySendToServer", "[YxMod][csz]", "76561198000000004#0|76561198000000002#0"), "recognized current HumanMod host uses its common teleport request");
            Check((bool)Call(bridge, "TrySendToServer", "[YxMod][feitian]", "1"), "unsupported Yx feature is consumed without old chat fallback in HumanMod rooms");
            Set(serverPeer, "Caps", Enum.ToObject(peerType.GetField("Caps", All).FieldType, 0));
            Check(!(bool)bridge.GetProperty("HumanHostControls", All).GetValue(null, null), "missing HumanMod Controls keep common entrances disabled");
            Check((bool)Call(bridge, "TrySendToServer", "[YxMod][csz]", "76561198000000004#0|76561198000000002#0"), "unadvertised HumanMod control does not escape to the legacy route");
            Set(serverPeer, "Negotiated", false);
            Check(!(bool)bridge.GetProperty("HumanHostControls", All).GetValue(null, null), "unnegotiated HumanMod cannot enable common feature entrances");
            Check(!(bool)Call(bridge, "TrySendToServer", "[YxMod][csz]", "76561198000000004#0|76561198000000002#0"), "unnegotiated HumanMod cannot activate a common request route");
            Set(serverPeer, "Mod", "YxMod"); Set(serverPeer, "Negotiated", false);
            Check(!(bool)Call(bridge, "TrySendToServer", "[YxMod][csz]", "76561198000000004#0|76561198000000002#0"), "old Yx host retains the original message transport");
            peers.Clear(); Call(skin, "Reset");
        }
        finally { fixtureHarmony.Unpatch(lobbyOwnerMethod, HarmonyPatchType.All, fixtureHarmony.Id); }

        string humanPath = Path.Combine(Path.GetDirectoryName(product.Location), "HumanPeer.dll");
        if (File.Exists(humanPath)) VerifyHumanPeer(humanPath);
        Call(remote, "ResetState");
        yield return null;
    }
    void VerifyHumanPeer(string path)
    {
        Assembly human = Assembly.LoadFrom(path);
        Type manager = human.GetType("Public.RemotePetManager", true);
        Call(manager, "OnP2PPetState", new CSteamID(76561198000000002UL), "76561198000000002", PetArgs("cat", "mature", "跨Mod 猫"), 0);
        IDictionary pets = (IDictionary)manager.GetField("pets", All).GetValue(null);
        Check(pets.Contains("76561198000000002") && (string)Get(pets["76561198000000002"], "name") == "跨Mod 猫", "compiled upstream HumanMod consumes the same actual Yx pet state bytes in Unity Mono");
        Type spriteType = manager.GetNestedType("PetSprite", All);
        object sprite = Activator.CreateInstance(spriteType, true); Set(sprite, "frames", 8);
        ((IDictionary)manager.GetField("sprites", All).GetValue(null))["cat\u0001mature"] = sprite;
        Call(manager, "OnP2PEmote", new CSteamID(76561198000000002UL), "76561198000000002", EmoteArgs("喜欢", 20), 0);
        Check((int)Get(pets["76561198000000002"], "emoteFrame") == 4, "compiled HumanMod resolves the same emote and duration payload");
        Call(manager, "OnP2PPetState", new CSteamID(76561198000000002UL), "76561198000000002", PetArgs("", "off", ""), 0);
        Check(pets.Count == 0, "compiled HumanMod off state clears the same pet");
        Check((string)Call(manager, "LocalOwnerId") == game.local.players[0].skinUserId, "both adapters take owner identity from the actual game player");
        VerifyAllPetStates(human);
        Call(manager, "ResetState");
    }
    IEnumerator Start()
    {
        Application.runInBackground = true; yield return null;
        var work = Run(); bool failed = false;
        while (true)
        {
            bool more;
            try { more = work.MoveNext(); }
            catch (Exception error) { Log("FAIL " + error); failed = true; break; }
            if (!more) break; yield return work.Current;
        }
        draw = false;
        if (hostUI != null) Call(T("PetChannel"), "Reset");
        if (!failed) Log("DONE checks=" + checks);
        Application.Quit();
    }
    IEnumerator Run()
    {
        string map = Path.Combine(Path.GetDirectoryName(Doorstop.Entrypoint.Product.Location), "pet-symbols.tsv");
        if (File.Exists(map)) foreach (string row in File.ReadAllLines(map)) { string[] pair = row.Split('\t'); symbols[pair[0]] = pair[1]; }
        hostUI = T("PetHostUI");
        var root = new GameObject("NetworkFixture"); root.SetActive(false); game = root.AddComponent<NetGame>(); NetGame.instance = game;
        local = Host("76561198000000001"); guest = Host("76561198000000002"); vanilla = Host("76561198000000003");
        game.local = game.server = local; game.readyclients.Add(guest); game.readyclients.Add(vanilla);
        var harmony = new Harmony("yxmod.pet-fixture");
        harmony.Patch(typeof(I2.Loc.LocalizationManager).GetProperty("CurrentLanguage").GetGetMethod(), prefix: new HarmonyMethod(typeof(PetRuntimeProbe), nameof(Language)));
        harmony.Patch(typeof(NetGame).GetMethod("SendReliable", All), prefix: new HarmonyMethod(typeof(PetRuntimeProbe), nameof(Reliable)));
        harmony.Patch(typeof(NetGame).GetMethod("SendUnreliable", All), prefix: new HarmonyMethod(typeof(PetRuntimeProbe), nameof(Unreliable)));
        NetGame.isServer = NetGame.isClient = false; NetGame.isLocal = true; NetGame.isNetStarted = false;
        string saveRoot = Path.Combine(Path.GetDirectoryName(Doorstop.Entrypoint.Product.Location), "save-fixture"); T("PetPaths").GetField("TestRoot", All).SetValue(null, saveRoot);
        Type systemType = T("PetSystem"); system = new GameObject("PetSystemFixture").AddComponent(systemType); ((Behaviour)system).enabled = false;
        Invoke(system, "Start");
        Check(Directory.GetFiles(Path.Combine(saveRoot, "pets"), "*.png", SearchOption.AllDirectories).Length == 40, "all 40 bundled sprites extract without upstream network access");
        RenderableHuman(guest.players[0]);
        NetGame.isClient = true; NetGame.isLocal = false; NetGame.isNetStarted = true;
        var channelChecks = VerifyPetChannel(); while (channelChecks.MoveNext()) yield return channelChecks.Current;
        Type remote = T("RemotePetManager");
        Call(remote, "Apply", 76561198000000002UL, "cat", "mature", "跨Mod 猫");
        Call(remote, "Emote", 76561198000000002UL, "喜欢", 3f);
        yield return null; yield return null;
        MeshRenderer visual = FindObjectsOfType<MeshRenderer>().FirstOrDefault(r => r.gameObject.name.StartsWith("RemotePet_"));
        Check(visual != null && visual.sharedMaterial.mainTexture != null, "P2P pet creates a world-space textured billboard beside the correct skinUserId");
        Check(Vector3.Distance(visual.transform.position, guest.players[0].human.ragdoll.partHips.transform.position) < 3f, "foot position follows the player's existing body state");
        Check((float)visual.GetComponent<MeshFilter>().sharedMesh.uv[0].x > 0, "local expression animation updates the billboard UV without continuous network frames");
        Call(remote, "Apply", 76561198000000002UL, "cat", "mature", "新的名字"); yield return null;
        Check(visual != null && visual.sharedMaterial.mainTexture != null, "name updates preserve the active billboard");
        Invoke(system, "OnPetAssetsDownloaded"); yield return null; yield return null;
        Check(visual.sharedMaterial.mainTexture != null, "resource refresh rebinds active pet textures after invalidating sprite caches");
        guest.players[0].skinUserId = "76561198000000005";
        float cleanupDeadline = Time.realtimeSinceStartup + 1f;
        while (FindObjectsOfType<MeshRenderer>().Any(r => r.gameObject.name.StartsWith("RemotePet_")) && Time.realtimeSinceStartup < cleanupDeadline) yield return null;
        Check(!FindObjectsOfType<MeshRenderer>().Any(r => r.gameObject.name.StartsWith("RemotePet_")), "a reused player slot with a different skinUserId cannot inherit the billboard");
        Call(T("PetChannel"), "Reset"); NetGame.isClient = false; NetGame.isLocal = true; NetGame.isNetStarted = false;
        {
            Type growth = T("PetGrowth"), economy = T("PetEconomy");
            Call(growth, "FeedBond", 1000f);
            Check((bool)Call(growth, "get_HatchReady"), "egg reaches manual hatch readiness");
            object wallet = economy.GetField(Member(economy, "f", "data"), All).GetValue(null);
            if (wallet == null) { Call(economy, "get_Coins"); wallet = economy.GetField(Member(economy, "f", "data"), All).GetValue(null); }
            Set(wallet, "coins", 10000);
            Check((bool)Call(economy, "TryBuy", "incubator"), "incubator purchase saves inventory");
            Call(growth, "TriggerHatch");
            object pet = systemType.GetProperty("Pet", All).GetValue(system, null);
            float hatchDeadline = Time.realtimeSinceStartup + 5f;
            while ((int)Call(growth, "get_CurrentStage") == 0 && Time.realtimeSinceStartup < hatchDeadline)
            {
                Invoke(pet, "Tick", 336, 246);
                yield return null;
            }
            Check((int)Call(growth, "get_CurrentStage") == 1, "hatch animation transitions to baby exactly once");
            Call(growth, "FeedBond", 2000f); Call(growth, "FeedBond", 5000f);
            Check((bool)Call(growth, "get_BondMaxed"), "baby growth and mature friendship reach real max level");
            Check((bool)Call(growth, "EquipSkin", "baby"), "friendship unlocks baby appearance");
            Check((bool)Call(economy, "TryBuy", "pet_jellyfish"), "additional pet purchase");
            Check(!(bool)Call(economy, "TryBuy", "pet_jellyfish"), "duplicate permanent purchase does not charge twice");
            Check((bool)Call(economy, "TryBuy", "pet_cat"), "latest upstream cat purchase uses the shared wallet");
            Call(growth, "Save");
            Check(Directory.GetFiles(saveRoot, "*.dat", SearchOption.AllDirectories).Length >= 2, "growth and wallet stored separately in isolated account directory");
        }
        Check(!(bool)hostUI.GetField("petWindowOn", All).GetValue(null)
            && (int)hostUI.GetField("petDisplayMode", All).GetValue(null) == 1, "default view is the roaming pet with management closed");
        hostUI.GetField("petWindowOn", All).SetValue(null, true);
        harmony.Patch(typeof(GUI).GetMethod("Button", All, null, new[] { typeof(Rect), typeof(GUIContent), typeof(GUIStyle) }, null), prefix: new HarmonyMethod(typeof(PetRuntimeProbe), nameof(Click)));
        harmony.Patch(T("Pet2D").GetMethod(Member(T("Pet2D"), "m", "DrawAndInteract"), All), prefix: new HarmonyMethod(typeof(PetRuntimeProbe), nameof(PetPaint)));
        harmony.Patch(typeof(GUI).GetMethod("Label", All, null, new[] { typeof(Rect), typeof(GUIContent), typeof(GUIStyle) }, null), prefix: new HarmonyMethod(typeof(PetRuntimeProbe), nameof(LabelPaint)) { priority = Priority.First });
        draw = true;
        foreach (string page in new[] { "伙伴", "商城", "互动", "设置" })
        {
            click = page; int target = repaints + 3; while (repaints < target) yield return null;
            Check(click == null && guiError == null, "YxMod themed pet UI renders and switches " + page);
        }
        IEnumerator uiChecks = VerifyUi(); while (uiChecks.MoveNext()) yield return uiChecks.Current;
        IEnumerator expanded = VerifyManifestAndInput(); while (expanded.MoveNext()) yield return expanded.Current;
        draw = false; Destroy(system.gameObject); yield return null;
        Check(guiError == null, "pet UI restores GUI state after drawing");
        Type paths = T("PetPaths");
        harmony.Patch(typeof(SteamUser).GetMethod("GetSteamID"), prefix: new HarmonyMethod(typeof(PetRuntimeProbe), nameof(AccountSteam)));
        paths.GetField("TestRoot", All).SetValue(null, null);
        paths.GetField("account", All).SetValue(null, null); // model a fresh process for this lifecycle check
        steamCalls = 0;
        steamUnavailable = true;
        try
        {
            game.local = null;
            Check(!(bool)Call(paths, "TryBindLocalAccount") && steamCalls == 0, "missing local player waits for skinUserId instead of inventing or querying an account");
            game.local = local;
            string accountDir = (string)paths.GetProperty("PetSaveDir", All).GetValue(null, null);
            Check(accountDir.EndsWith(local.players[0].skinUserId) && steamCalls == 0, "save account uses command NetPlayer.skinUserId without reading Steam API");
            game.local = null;
            Call(T("PetGrowth"), "Save"); Call(T("PetEconomy"), "Save");
            Check(steamCalls == 0 && Directory.GetFiles(accountDir, "*.dat").Length >= 2, "shutdown save retains skinUserId after local player teardown without querying Steam");
            Type service = T("PetAuthorService"), cloud = T("PetCloudSync"), economy = T("PetEconomy");
            string originalApi = (string)service.GetField("ApiBase", All).GetValue(null), originalRaw = (string)service.GetField("RawBase", All).GetValue(null);
            byte[] png = File.ReadAllBytes(Path.Combine(saveRoot, "pets", "_shared", "stage1_8.png"));
            using (var http = new PetCloudServer(png))
            {
                service.GetField("ApiBase", All).SetValue(null, http.Base + "api/");
                service.GetField("RawBase", All).SetValue(null, http.Base + "raw/");
                try
                {
                    int savedCoins = (int)Call(economy, "get_Coins");
                    yield return (IEnumerator)Call(cloud, "UploadCoroutine");
                    Check(http.Posts == 1 && http.LastCloudPath.EndsWith(local.players[0].skinUserId + "_pet.txt"), "cloud creates the author's per-skinUserId backup via POST");
                    Check(http.Payload.Contains("[file] 玩家档案.dat") && http.Payload.Contains("[file] cupcake.dat"), "cloud backup retains the author-compatible wallet and pet file keys");
                    Check(!(bool)cloud.GetProperty("CanOperate", All).GetValue(null, null), "cloud UI cooldown prevents repeated button clicks");
                    http.Payload += "[file] A_配置参数.txt\n" + Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes("author-settings-retained")) + "\n";
                    yield return (IEnumerator)Call(cloud, "UploadCoroutine");
                    Check(http.Puts == 1 && http.Payload.Contains("[file] A_配置参数.txt"), "updating shared author cloud preserves unrelated author settings");
                    object wallet = economy.GetField(Member(economy, "f", "data"), All).GetValue(null);
                    Set(wallet, "coins", 17); Call(economy, "Save");
                    http.Payload += "[file] ../outside.dat\n" + Convert.ToBase64String(new byte[] { 1, 2, 3 }) + "\n";
                    yield return (IEnumerator)Call(cloud, "DownloadCoroutine");
                    Check((int)Call(economy, "get_Coins") == savedCoins, "cloud restore reloads the real in-memory wallet instead of overwriting it with stale state");
                    Check(File.Exists(Path.Combine(accountDir, "player.dat.bak")) && !File.Exists(Path.Combine(accountDir, "..", "outside.dat")), "cloud restore keeps a local backup and rejects foreign file paths");
                    byte[] savedBeforeInvalid = File.ReadAllBytes(Path.Combine(accountDir, "player.dat"));
                    http.Payload = "# HumanMod PetBackup v1\n[file] 玩家档案.dat\nnot-base64!\n";
                    yield return (IEnumerator)Call(cloud, "DownloadCoroutine");
                    Check(savedBeforeInvalid.SequenceEqual(File.ReadAllBytes(Path.Combine(accountDir, "player.dat"))) && !(bool)cloud.GetProperty("Busy", All).GetValue(null, null), "malformed cloud payload leaves local saves intact and releases busy state");
                    string assetDir = Path.Combine((string)paths.GetProperty("BepInExRoot", All).GetValue(null, null), "pets", "_shared");
                    Directory.CreateDirectory(assetDir); File.WriteAllBytes(Path.Combine(assetDir, "stage1_8.png"), png);
                    var parsedFiles = (Array)Call(service, "ReadDirectory", "[{\"name\":\"test.png\",\"type\":\"file\"}]");
                    Check(parsedFiles != null && parsedFiles.Length == 1, "author directory JSON parses in the game's legacy Mono runtime");
                    yield return (IEnumerator)Call(T("PetResources"), "DownloadMissing");
                    Check(File.Exists(Path.Combine(assetDir, "未来_1.png")) && http.ResourceDownloads == 2, "author resource listing decodes Unicode and fetches only missing assets");
                    Check(!File.Exists(Path.Combine(assetDir, "bad_1.png")) && !File.Exists(Path.Combine(assetDir, "..", "outside.png")) && png.SequenceEqual(File.ReadAllBytes(Path.Combine(assetDir, "stage1_8.png"))), "resource fill preserves existing PNGs and rejects invalid images and paths");
                    Check(http.Error == null && steamCalls == 0, "cloud and resource requests complete without any independent Steam ID reads");
                    string humanPath = Path.Combine(Path.GetDirectoryName(Doorstop.Entrypoint.Product.Location), "HumanPeer.dll");
                    if (File.Exists(humanPath))
                    {
                        IEnumerator crossCloud = VerifyCrossModCloud(Assembly.LoadFrom(humanPath), http);
                        while (crossCloud.MoveNext()) yield return crossCloud.Current;
                        Check(steamCalls == 0, "cross-Mod cloud conversion also preserves the bound skinUserId without Steam API reads");
                    }
                }
                finally { service.GetField("ApiBase", All).SetValue(null, originalApi); service.GetField("RawBase", All).SetValue(null, originalRaw); }
            }
        }
        finally { game.local = local; paths.GetField("TestRoot", All).SetValue(null, saveRoot); }
        if (File.Exists(Path.Combine(Path.GetDirectoryName(Doorstop.Entrypoint.Product.Location), "live-author-readonly.flag")))
        {
            IEnumerator live = VerifyLiveAuthorResources();
            while (live.MoveNext()) yield return live.Current;
        }
    }
    IEnumerator Frames()
    {
        int target = repaints + 3;
        while (repaints < target) yield return null;
        yield return new WaitForEndOfFrame();
        if (guiError != null) throw new Exception("pet GUI failed", guiError);
    }
    void SaveFrame(string name, Rect? capture = null)
    {
        Rect rect = capture ?? new Rect(0, 0, Screen.width, Screen.height);
        var shot = new Texture2D(Mathf.RoundToInt(rect.width), Mathf.RoundToInt(rect.height), TextureFormat.RGB24, false);
        try
        {
            shot.ReadPixels(rect, 0, 0); shot.Apply();
            File.WriteAllBytes(Path.Combine(Doorstop.Entrypoint.Output, name), shot.EncodeToPNG());
        }
        finally { Destroy(shot); }
    }
    IEnumerator VerifyUi()
    {
        Type ui = Doorstop.Entrypoint.Product.GetType(Symbol("YxModDll.Mod.UI"), true);
        Type colors = Doorstop.Entrypoint.Product.GetType(Symbol("YxModDll.Mod.ColorfulSpeek"), true);
        FieldInfo gradual = colors.GetField(Member(colors, "f", "Gradual_Change"), All);
        FieldInfo seedField = colors.GetField(Member(colors, "f", "WordSeed"), All);
        object oldSeed = seedField.GetValue(null), oldGradual = gradual.GetValue(null);
        object seed = Activator.CreateInstance(seedField.FieldType);
        seedField.FieldType.GetField(Member(seedField.FieldType, "f", "list"), All).SetValue(seed, new[] { "#FFFFFF", "#66CCFF", "#99DDCC" });
        try
        {
            seedField.SetValue(null, seed); gradual.SetValue(null, true);
            foreach (string text in new[] { "<i>仅房主或YxMod的房间有效</i>", "<b><i>菜单说明 😀</i></b>", "<size=24><b>宠物标题</b></size>" })
            {
                string colored = (string)Call(colors, "colorshows", text);
                Check(System.Text.RegularExpressions.Regex.Replace(colored, "<[^>]*>", "")
                    == System.Text.RegularExpressions.Regex.Replace(text, "<[^>]*>", ""), "menu gradient preserves rich-text tags: " + text);
                Check(colored.Contains(text.Substring(0, text.IndexOf('>') + 1)), "menu rich-text opening tag stays intact");
            }
        }
        finally { seedField.SetValue(null, oldSeed); gradual.SetValue(null, oldGradual); }
        GUIStyle centered = (GUIStyle)Call(ui, "SetLabelStyle_JuZhong");
        GUIStyle button = (GUIStyle)Call(ui, "styleButton");
        Check(centered.fontSize == button.fontSize && centered.fontSize == 20, "centered menu hints use the same font size as other controls");
        GUIStyle homeStyle = (GUIStyle)ui.GetField(Member(ui, "f", "_styleHomeButton"), All).GetValue(null);
        Check(homeStyle.normal.background.name.EndsWith("EA847BFF", StringComparison.Ordinal)
            && homeStyle.hover.background == homeStyle.normal.background, "Home restores the original soft coral color and unchanged hover background");
        Type panelType = T("PetPanelUI"); object panel = Get(system, "panel");
        FieldInfo page = panelType.GetField(Member(panelType, "f", "currentPage"), All);
        Check(panelType.GetField("PetScale", All) == null, "pet window has no second scale setting");
        RenderableHuman(local.players[0]);
        Camera camera = Camera.main; camera.cullingMask = 0;
        camera.backgroundColor = new Color(0.18f, 0.32f, 0.42f);
        Color background = camera.backgroundColor;
        watchUi = true;
        hostUI.GetField("petDisplayMode", All).SetValue(null, 2);
        hostUI.GetField("petWindowOn", All).SetValue(null, false);
        IEnumerator foot = Frames(); while (foot.MoveNext()) yield return foot.Current;
        MeshRenderer localPet = FindObjectsOfType<MeshRenderer>().SingleOrDefault(r => r.gameObject.name == "RemotePet_76561198000000001");
        Check(localPet != null && localPet.enabled && petPaints == 0, "linked mode shows one local foot pet without a second screen pet");
        hostUI.GetField("petWindowOn", All).SetValue(null, true);
        page.SetValue(panel, Enum.ToObject(page.FieldType, 0));
        IEnumerator hosted = Frames(); while (hosted.MoveNext()) yield return hosted.Current;
        Check(localPet != null && !localPet.enabled && petPaints == 1, "management home hides the local foot copy while displaying the actual pet");
        page.SetValue(panel, Enum.ToObject(page.FieldType, 3));
        IEnumerator released = Frames(); while (released.MoveNext()) yield return released.Current;
        Check(localPet != null && localPet.enabled && petPaints == 0, "leaving management home restores only the local foot pet");
        hostUI.GetField("petDisplayMode", All).SetValue(null, 1);
        foreach (float custom in new[] { 0.5f, 1f, 1.5f, 2f })
        {
            Call(ui, "ApplyCustomGuiScale", custom);
            foreach (bool managed in new[] { false, true })
            {
                hostUI.GetField("petWindowOn", All).SetValue(null, managed);
                page.SetValue(panel, Enum.ToObject(page.FieldType, 0));
                IEnumerator frames = Frames(); while (frames.MoveNext()) yield return frames.Current;
                Check(petPaints == 1, "scale " + custom + (managed ? " managed" : " overlay") + " paints one actual pet");
                float expected = (float)Call(ui, "get_GuiScale");
                Check(Mathf.Abs(petMatrixScale - expected) < 0.001f, "scale " + custom + " composes with the global UI scale");
                if (managed)
                {
                    Check(headerRich && headerFont != null && headerFont.name.Contains("YaHei") && headerText.Contains("</b></size>"), "management header preserves rich tags and uses the Chinese font");
                    Rect window = (Rect)Get(system, "window");
                    var sample = new Texture2D(1, 1, TextureFormat.RGB24, false);
                    sample.ReadPixels(new Rect(Mathf.Round((window.x + 6) * expected), Screen.height - Mathf.Round((window.y + 40) * expected), 1, 1), 0, 0); sample.Apply();
                    Color actual = sample.GetPixel(0, 0); Destroy(sample);
                    Check(Mathf.Abs(actual.r - background.r) + Mathf.Abs(actual.g - background.g) + Mathf.Abs(actual.b - background.b) > .1f,
                        "scale " + custom + " gives management an opaque background independent of the game scene");
                }
                else Check(headerText == null, "overlay keeps management controls hidden");
            }
        }
        Call(ui, "ApplyCustomGuiScale", 2f);
        IEnumerator fitted = Frames(); while (fitted.MoveNext()) yield return fitted.Current;
        Rect fit = (Rect)Get(system, "window");
        Check(fit.xMax * petMatrixScale <= Screen.width + 1 && fit.yMax * petMatrixScale <= Screen.height + 1, "global scale keeps management inside the screen");
        Call(ui, "ApplyCustomGuiScale", 1f);
        page.SetValue(panel, Enum.ToObject(page.FieldType, 3));
        Screen.SetResolution(1920, 1080, false);
        IEnumerator resized = Frames(); while (resized.MoveNext()) yield return resized.Current;
        SaveFrame("pet-ui.png");
        page.SetValue(panel, Enum.ToObject(page.FieldType, 0));
        IEnumerator home = Frames(); while (home.MoveNext()) yield return home.Current;
        Check(petPaints == 1, "1080p management home shows one pet after resizing");
        SaveFrame("pet-home.png");
        Rect previewWindow = (Rect)Get(system, "window");
        float previewScale = (float)Call(ui, "get_GuiScale");
        SaveFrame("pet-panel-preview.png", Rect.MinMaxRect(Mathf.Round(previewWindow.xMin * previewScale),
            Screen.height - Mathf.Round(previewWindow.yMax * previewScale), Mathf.Round(previewWindow.xMax * previewScale),
            Screen.height - Mathf.Round(previewWindow.yMin * previewScale)));
        clippedLabels.Clear();
        foreach (int index in new[] { 0, 1, 2, 3 })
        {
            page.SetValue(panel, Enum.ToObject(page.FieldType, index));
            IEnumerator rendered = Frames(); while (rendered.MoveNext()) yield return rendered.Current;
            Check(clippedLabels.Count == 0, "larger typography fits pet page " + index + ": " + string.Join("; ", clippedLabels.ToArray()));
            if (index == 1) SaveFrame("pet-owned.png");
            if (index == 2) SaveFrame("pet-shop.png");
        }
        hostUI.GetField("petWindowOn", All).SetValue(null, false);
        IEnumerator overlay = Frames(); while (overlay.MoveNext()) yield return overlay.Current;
        Check(petPaints == 1 && headerText == null, "1080p default overlay shows only the pet");
        SaveFrame("pet-overlay.png");
        watchUi = false;
    }
    void Update()
    {
        if (!draw || system == null) return;
        try { Invoke(system, "Update"); } catch (Exception error) { guiError = error; }
    }
    void OnGUI()
    {
        if (!draw || system == null) return;
        if (watchUi && Event.current.type == EventType.Repaint) { petPaints = 0; headerText = null; }
        try { humanGuiChecks?.Invoke(); PumpPetGui(); if (Event.current.type == EventType.Repaint) repaints++; }
        catch (Exception error) { guiError = error; }
    }
}
