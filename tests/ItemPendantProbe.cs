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
            bool started = false;
            SceneManager.sceneLoaded += (a, b) => {
                if (started) return; started = true;
                new GameObject("ItemPendantProbe").AddComponent<ItemPendantProbe>();
            };
        }
    }
}

// Real Unity/PhysX, production controller, real game ragdoll prefab and real E checkpoint code.
// Steam and network startup are disabled in the isolated runtime by the test runner.
public sealed class ItemPendantProbe : MonoBehaviour
{
    const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
    Type controller, extHelper;
    Component manager;
    Ragdoll prefab;
    Human carrier, passenger;
    int checks;
    readonly List<string> errors = new List<string>();
    Type menuType;
    bool drawWheel;
    Exception guiError;
    static string sentNick, sentPayload;
    static int sentCount;
    static byte controlCommand;
    static byte[] controlArgs;
    static int controlCount;
    static bool CommonHost(ref ulong __result) { __result = 76561198000000002UL; return false; }
    static bool CaptureControl(byte __1, byte[] __2, ref bool __result)
    { controlCommand = __1; controlArgs = __2; controlCount++; __result = true; return false; }
    static bool SkipResume() => false;
    static bool CaptureSend(string __0, string __1)
    {
        sentNick = __0; sentPayload = __1; sentCount++; return false;
    }
    void OnGUI()
    {
        if (!drawWheel) return;
        try { menuType.GetMethod("Draw", All).Invoke(null, null); }
        catch (Exception ex) { guiError = ex; drawWheel = false; }
    }
    static void Log(string text) => File.AppendAllText(Path.Combine(Doorstop.Entrypoint.Output, "results.txt"), text + "\n");
    void Check(bool value, string message) { if (!value) throw new Exception(message); checks++; Log("PASS " + message); }
    object Call(string name, params object[] args) => controller.GetMethods(All).Single(m => m.Name == name && m.GetParameters().Length == args.Length).Invoke(null, args);
    object Ext(Human h) => extHelper.GetMethod("GetExt", All).Invoke(null, new object[] { h });
    object Field(object value, string name) => value.GetType().GetField(name, All).GetValue(value);
    void Set(object value, string name, object data) => value.GetType().GetField(name, All).SetValue(value, data);
    IList Items(Human h) => (IList)Field(Ext(h), "wutiGuajian");
    void Add(Human h, GameObject target)
    {
        h.ragdoll.partLeftHand.sensor.grabObject = target;
        Call("SetWuTiGuaJian", h);
        h.ragdoll.partLeftHand.sensor.grabObject = null;
    }
    void Clear(Human h) => Call("QuXiaoWuTiGuaJian", h);
    bool Near(Vector3 a, Vector3 b) => (a - b).sqrMagnitude < 0.00001f;
    void Compact(Human h, string message)
    {
        Check(h.rigidbodies.All(rb => (rb.position - h.transform.position).magnitude < 3f), message);
    }
    IEnumerator Start()
    {
        Application.runInBackground = true;
        yield return null;
        Application.logMessageReceived += (text, stack, kind) => { if (kind == LogType.Exception) errors.Add(text + " " + stack); };
        var run = Run();
        while (true)
        {
            bool more;
            try { more = run.MoveNext(); }
            catch (Exception ex) { Log("FAIL " + ex); Application.Quit(); yield break; }
            if (!more) break;
            yield return run.Current;
        }
        Log("DONE " + checks + " checks");
        Application.Quit();
    }
    Human Player(string name, Vector3 position)
    {
        var root = new GameObject(name);
        root.transform.position = position;
        root.AddComponent<Rigidbody>().useGravity = false;
        root.AddComponent<SphereCollider>().radius = 0.2f;
        root.AddComponent<SpringJoint>();
        var ragdoll = Instantiate(prefab.gameObject, root.transform).GetComponent<Ragdoll>();
        ragdoll.BindBall(root.transform);
        foreach (var b in root.GetComponentsInChildren<MonoBehaviour>()) b.enabled = false;
        root.SetActive(false);
        Human h = root.AddComponent<Human>(); h.enabled = false;
        h.ragdoll = ragdoll;
        h.rigidbodies = root.GetComponentsInChildren<Rigidbody>(true);
        foreach (var rb in h.rigidbodies) { rb.useGravity = false; rb.isKinematic = false; }
        var playerObject = new GameObject(name + "NetworkSlot"); playerObject.SetActive(false);
        h.player = playerObject.AddComponent<NetPlayer>(); h.player.enabled = false;
        h.player.host = new NetHost(new CSteamID(0), name);
        h.player.human = h;
        Human.all.Add(h);
        root.SetActive(true);
        Ext(h);
        return h;
    }
    object Save(Human h)
    {
        object point = Field(Ext(h), "dingdian");
        Set(point, "geshu", 2);
        point.GetType().GetMethod("ChuShiHuaUpdata").Invoke(point, null);
        point.GetType().GetMethod("CunDian").Invoke(point, new object[] { h, true, 0 });
        return point;
    }
    void Recall(object point, Human h, bool rewind)
    {
        Set(point, "huisu", rewind);
        point.GetType().GetMethod("CunDian").Invoke(point, new object[] { h, false, 0 });
    }
    IEnumerator Run()
    {
        foreach (var b in FindObjectsOfType<MonoBehaviour>()) if (b != this) b.enabled = false;
        foreach (var c in FindObjectsOfType<Collider>()) c.enabled = false;
        prefab = Resources.FindObjectsOfTypeAll<Game>().First(g => g.ragdollPrefab != null).ragdollPrefab;
        NetGame.isLocal = true; NetGame.isServer = NetGame.isClient = false;
        Human.all.Clear();
        controller = Doorstop.Entrypoint.Product.GetType("YxModDll.Mod.WuTiGuaJian", true);
        extHelper = Doorstop.Entrypoint.Product.GetType("YxModDll.Patches.HumanStateExtHelper", true);
        // Suppress chat delivery in this intentionally network-free fixture.
        Doorstop.Entrypoint.Product.GetType("YxModDll.Mod.Chat", true).GetField("GeRenTiShi_XiaoXi", All).SetValue(null, false);
        carrier = Player("Carrier", new Vector3(0, 80, 0));
        passenger = Player("Passenger", new Vector3(5, 80, 0));
        var third = Player("Third", new Vector3(-5, 80, 0));
        manager = new GameObject("PendantController").AddComponent(controller);
        ((Behaviour)manager).enabled = false;
        var methods = Harmony.GetPatchInfo(typeof(Human).GetMethod("SetPosition"));
        Check(methods != null && methods.Prefixes.Any(p => p.owner == "com.yxmod.itempendant") && methods.Postfixes.Any(p => p.owner == "com.yxmod.itempendant"), "real Human.SetPosition prefix/postfix registered");
        object passengerPoint = Save(passenger);
        Add(carrier, passenger.ragdoll.partLeftHand.transform.gameObject);
        Check(Items(carrier).Count == 1 && (Human)Field(Ext(passenger), "wutiCarrier") == carrier, "grabbed player limb resolves whole player");
        var snapshotMenu = Doorstop.Entrypoint.Product.GetType("YxModDll.Mod.ItemPendantMenu", true);
        var playerRows = (Array)Field(snapshotMenu.GetMethod("Snapshot", All).Invoke(null, new object[] { carrier }), "rows");
        Check((bool)Field(playerRows.GetValue(0), "player"), "offline player without a network ID still uses the player label");
        Check(passenger.rigidbodies.All(rb => rb.isKinematic), "all seventeen real ragdoll bodies pinned");
        Check(Near(passenger.GetComponent<Rigidbody>().position, carrier.transform.position + Vector3.up * 2), "first pendant stays at center: actor=" + passenger.GetComponent<Rigidbody>().position + " transform=" + passenger.transform.position + " carrier=" + carrier.transform.position);
        Compact(passenger, "initial placement preserves full ragdoll shape");
        Add(carrier, passenger.gameObject);
        Check(Items(carrier).Count == 1, "same player cannot be added twice");
        Add(carrier, third.gameObject);
        var boxes = new List<Rigidbody>();
        for (int i = 0; i < 7; i++)
        {
            var box = new GameObject("Box" + i); box.transform.position = new Vector3(10 + i, 80, 0);
            var rb = box.AddComponent<Rigidbody>(); rb.useGravity = false; box.AddComponent<BoxCollider>();
            rb.isKinematic = i == 0; boxes.Add(rb); Add(carrier, box);
        }
        Check(Items(carrier).Count == 9, "players and seven objects coexist");
        Vector3 center = carrier.transform.position + Vector3.up * 2;
        var positions = Items(carrier).Cast<object>().Select(e => ((Rigidbody)Field(e, "body")).position).ToArray();
        Check(Near(positions[0], center), "adding outer entries preserves center");
        float radius = (positions[1] - center).magnitude;
        Check(positions.Skip(1).All(p => Mathf.Abs((p - center).magnitude - radius) < 0.001f && Mathf.Abs(p.y - center.y) < 0.001f), "all outer entries share a horizontal ring");
        Check(Enumerable.Range(1, 8).All(i => Mathf.Abs(Vector3.Distance(positions[i], positions[i == 8 ? 1 : i + 1]) - 2 * radius * Mathf.Sin(Mathf.PI / 8)) < 0.001f), "ring slots have uniform angular spacing");
        object carrierPoint = Save(carrier);
        for (int mode = 0; mode < 2; mode++)
        {
            carrier.transform.position += new Vector3(100 + mode * 100, 30, -90);
            Call("SyncAttachments", carrier);
            Recall(carrierPoint, carrier, mode == 1);
            Check(Near(passenger.transform.position, carrier.transform.position + Vector3.up * 2), "carrier E recall follows immediately; rewind=" + (mode == 1));
            Compact(passenger, "carrier E keeps limbs compact; rewind=" + (mode == 1));
            Compact(third, "outer player E keeps limbs compact; rewind=" + (mode == 1));
        }
        carrier.SetPosition(new Vector3(130, 100, 30));
        Check(Near(passenger.transform.position, carrier.transform.position + Vector3.up * 2), "game SetPosition also moves attached group immediately");
        // Simulate another action and a stale physics interpolation target fighting one limb.
        passenger.ragdoll.partHead.rigidbody.isKinematic = false;
        passenger.ragdoll.partHead.rigidbody.position += Vector3.up * 50;
        manager.GetType().GetMethod("FixedUpdate", All).Invoke(manager, null);
        Compact(passenger, "next fixed tick restores saved body pose after a displaced limb");
        Check(passenger.rigidbodies.All(rb => rb.isKinematic), "fixed tick reasserts kinematic state on every limb");
        yield return new WaitForFixedUpdate();
        Compact(passenger, "PhysX step cannot stretch pinned ragdoll");
        Recall(passengerPoint, passenger, false);
        Check(Field(Ext(passenger), "wutiCarrier") == null && Items(carrier).Count == 8, "upper player's E detaches only that player");
        Check(passenger.rigidbodies.All(rb => !rb.isKinematic), "upper player's E releases every limb");
        Compact(passenger, "upper player's E teleports a whole unstretched body");
        Check(Near(third.transform.position, carrier.transform.position + Vector3.up * 2), "remaining first pendant moves into center");
        Add(carrier, passenger.gameObject);
        Recall(passengerPoint, passenger, true);
        Check(Field(Ext(passenger), "wutiCarrier") == null, "upper player's rewind E also detaches safely");
        Compact(passenger, "upper player's rewind E restores compact saved pose");
        Add(carrier, passenger.gameObject);
        passenger.SetPosition(new Vector3(500, 100, 0));
        Check(Field(Ext(passenger), "wutiCarrier") == null, "upper player's ordinary game teleport detaches safely");
        Compact(passenger, "ordinary game teleport preserves full body");
        int before = Items(carrier).Count;
        Add(third, carrier.gameObject);
        Check(Items(third).Count == 0 && Items(carrier).Count == before, "cyclic player attachments are rejected without altering existing group");
        Add(passenger, boxes[2].gameObject);
        Check(Items(passenger).Count == 1 && Items(carrier).Count == before - 1, "object transfer has exactly one carrier");
        Clear(passenger);
        Check(!boxes[2].isKinematic, "transferred object restores original dynamic state");
        UnityEngine.Object.DestroyImmediate(boxes[3].gameObject);
        Call("SyncAttachments", carrier);
        Check(Items(carrier).Count == before - 2, "destroyed object pruned without dropping siblings");
        Clear(carrier);
        Check(Items(carrier).Count == 0 && !(bool)Field(Ext(carrier), "wutiguajian") && Field(Ext(carrier), "ntp_wuti") == null, "clear resets list and existing menu fields");
        Check(boxes[0].isKinematic && boxes.Where(b => b != null && b != boxes[0]).All(b => !b.isKinematic), "clear restores original kinematic state per object");
        Check(third.rigidbodies.All(rb => !rb.isKinematic) && third.ragdoll.partHead.collider.enabled, "clear restores player physics and collisions");
        Add(passenger, third.gameObject);
        Add(carrier, passenger.gameObject);
        carrier.SetPosition(new Vector3(-200, 100, 20));
        Check(Near(passenger.transform.position, carrier.transform.position + Vector3.up * 2) && Near(third.transform.position, passenger.transform.position + Vector3.up * 2), "nested player group follows carrier in the same frame");
        Compact(third, "nested group preserves entire descendant ragdoll");
        typeof(Human).GetMethod("OnDisable", All).Invoke(third, null);
        Check(Items(passenger).Count == 0 && Items(carrier).Count == 1, "upper player leave detaches only that player");
        Clear(carrier);
        Add(carrier, boxes[1].gameObject);
        Add(carrier, boxes[2].gameObject);
        Add(carrier, boxes[4].gameObject);
        Call("SetWuTiGuaJian", carrier);
        Check(Items(carrier).Count == 2 && !boxes[4].isKinematic && boxes[1].isKinematic && boxes[2].isKinematic, "empty-handed M removes only the last-added attachment");
        int centerId = (int)Field(Items(carrier)[0], "id");
        int remainingId = (int)Field(Items(carrier)[1], "id");
        Check((bool)Call("Drop", carrier, centerId) && Items(carrier).Count == 1 && (int)Field(Items(carrier)[0], "id") == remainingId, "selected stable ID removes only its attachment");
        Check(!(bool)Call("Drop", carrier, centerId) && Items(carrier).Count == 1, "stale wheel selection cannot remove a replacement sibling");
        Check(Near(boxes[2].position, carrier.transform.position + Vector3.up * 2), "selective removal rearranges remaining formation immediately");
        Clear(carrier);
        NetGame.isLocal = false; NetGame.isClient = true;
        Add(carrier, passenger.gameObject);
        Check(Items(carrier).Count == 0 && passenger.rigidbodies.All(rb => !rb.isKinematic), "client cannot create local-only physics attachments");
        NetGame.isClient = false; NetGame.isServer = true;
        Add(carrier, passenger.gameObject);
        Check(Items(carrier).Count == 1 && passenger.rigidbodies.All(rb => rb.isKinematic), "authoritative server path pins the whole player");
        typeof(Human).GetMethod("OnDisable", All).Invoke(carrier, null);
        Check(Items(carrier).Count == 0 && Field(Ext(passenger), "wutiCarrier") == null && passenger.rigidbodies.All(rb => !rb.isKinematic), "carrier leave releases all player bodies");
        NetGame.isServer = false; NetGame.isLocal = true;
        var uninitialized = new GameObject("UninitializedHuman"); uninitialized.SetActive(false);
        var raw = uninitialized.AddComponent<Human>();
        typeof(Human).GetMethod("OnDisable", All).Invoke(raw, null);
        object[] lookup = { raw, null };
        Check(!(bool)extHelper.GetMethod("TryGetExt", All).Invoke(null, lookup), "lifecycle patch does not initialize incomplete or departing humans");
        var wheel = WheelChecks();
        while (wheel.MoveNext()) yield return wheel.Current;
        CompatibilityChecks();
        Check(errors.Count == 0, "no managed exceptions: " + string.Join("; ", errors.ToArray()));
    }

    IEnumerator WheelChecks()
    {
        menuType = Doorstop.Entrypoint.Product.GetType("YxModDll.Mod.ItemPendantMenu", true);
        Type preview = Doorstop.Entrypoint.Product.GetType("YxModDll.Mod.ItemPendantPreview", true);
        var local = Player("轮盘测试", new Vector3(0, 150, 0));
        local.player.isLocalPlayer = true; local.player.netId = 700;
        typeof(Human).GetField("localPlayer", All).SetValue(null, local);
        var names = new[] { "红色木箱(Clone)", "蓝色圆球", "黄色圆柱", "绿色方块", "同名木箱", "同名木箱", "红色圆球", "白色木箱", "黑色圆柱", "第二页挂件", "第三个同名木箱" };
        var sources = new List<Rigidbody>();
        var colors = new[] { Color.red, Color.blue, Color.yellow, Color.green, new Color(0.6f, 0.3f, 0.1f), new Color(0.85f, 0.6f, 0.25f), Color.red, Color.white, new Color(0.2f, 0.2f, 0.2f), Color.cyan, Color.gray };
        Shader thumbnailShader = Shader.Find("Sprites/Default") ?? Shader.Find("Standard");
        Check(thumbnailShader != null, "game provides a shader for thumbnail fixtures");
        for (int i = 0; i < names.Length; i++)
        {
            var go = GameObject.CreatePrimitive(names[i].Contains("圆球") ? PrimitiveType.Sphere : names[i].Contains("圆柱") ? PrimitiveType.Cylinder : PrimitiveType.Cube);
            go.name = names[i]; go.transform.position = local.transform.position + Vector3.right * (i + 5);
            var rb = go.AddComponent<Rigidbody>(); rb.useGravity = false; sources.Add(rb);
            go.GetComponent<Renderer>().sharedMaterial = new Material(thumbnailShader) { color = colors[i] };
            Add(local, go);
        }
        object data = menuType.GetMethod("Snapshot", All).Invoke(null, new object[] { local });
        var entries = (Array)Field(data, "rows");
        Check(entries.Length == 11 && (string)Field(entries.GetValue(0), "name") == "红色木箱", "wheel lists every attachment and removes Clone suffix");
        Check((int)Field(entries.GetValue(4), "id") != (int)Field(entries.GetValue(5), "id"), "same-name objects retain distinct selection IDs");
        var indexAt = menuType.GetMethod("IndexAt", All);
        Check((int)indexAt.Invoke(null, new object[] { new Vector2(0, -177), 1, 11 }) == 9, "second wheel page selects the tenth attachment");
        Check((int)indexAt.Invoke(null, new object[] { new Vector2(0, 0), 0, 11 }) == -1, "wheel center cancels removal");
        Check((int)indexAt.Invoke(null, new object[] { new Vector2(177, 0), 1, 11 }) == -1, "empty sector on final page cannot remove another entry");
        string payload = (string)menuType.GetMethod("Encode", All).Invoke(null, new object[] { data });
        object decoded = menuType.GetMethod("Decode", All).Invoke(null, new object[] { payload });
        var decodedRows = (Array)Field(decoded, "rows");
        Check(decodedRows.Length == 11 && (string)Field(decodedRows.GetValue(0), "name") == "红色木箱" && Field(decodedRows.GetValue(0), "source") == null, "network list preserves Unicode names and IDs without serializing engine objects");
        Check(menuType.GetMethod("Decode", All).Invoke(null, new object[] { "invalid" }) == null && menuType.GetMethod("Decode", All).Invoke(null, new object[] { Convert.ToBase64String(new byte[4]) }) == null, "malformed or truncated list does not replace a valid wheel");
        NetGame.isLocal = false; NetGame.isClient = true;
        menuType.GetMethod("ReceiveSnapshot", All).Invoke(null, new object[] { payload });
        Check(((Array)menuType.GetField("remoteRows", All).GetValue(null)).Length == 11, "client receives the authoritative wheel list");
        object another = Activator.CreateInstance(data.GetType()); Set(another, "owner", 701u);
        string wrongOwner = (string)menuType.GetMethod("Encode", All).Invoke(null, new object[] { another });
        menuType.GetMethod("ReceiveSnapshot", All).Invoke(null, new object[] { wrongOwner });
        Check(((Array)menuType.GetField("remoteRows", All).GetValue(null)).Length == 11, "list for another local slot is rejected");
        NetGame.isClient = false; NetGame.isLocal = true;
        // These lightweight player fixtures deliberately omit locomotion managers.
        // Prevent their disabled collision scripts receiving messages during GUI frames.
        foreach (var collider in FindObjectsOfType<Collider>()) collider.enabled = false;
        var source = GameObject.CreatePrimitive(PrimitiveType.Cube); source.name = "PreviewOnly";
        source.transform.position = new Vector3(4000, 100, 0); source.AddComponent<Rigidbody>().isKinematic = true;
        source.GetComponent<Renderer>().sharedMaterial = new Material(thumbnailShader) { color = Color.red };
        var obstruction = GameObject.CreatePrimitive(PrimitiveType.Cube);
        obstruction.transform.position = source.transform.position + new Vector3(2, 1, 2);
        obstruction.transform.localScale = Vector3.one * 4;
        obstruction.GetComponent<Renderer>().sharedMaterial = new Material(thumbnailShader) { color = Color.green };
        var render = preview.GetMethod("Render", All);
        var texture = (Texture2D)render.Invoke(null, new object[] { source });
        var imageRt = RenderTexture.GetTemporary(128, 128, 0); Graphics.Blit(texture, imageRt);
        RenderTexture old = RenderTexture.active; RenderTexture.active = imageRt;
        var readable = new Texture2D(128, 128, TextureFormat.RGBA32, false); readable.ReadPixels(new Rect(0, 0, 128, 128), 0, 0); readable.Apply();
        var pixels = readable.GetPixels32();
        Check(pixels.Count(c => c.r > 180 && c.g < 50 && c.a > 150) > 100, "model thumbnail renders the requested red mesh");
        Check(pixels.All(c => !(c.g > 180 && c.r < 50 && c.a > 150)) && pixels.Any(c => c.a < 10), "thumbnail excludes nearby green object and preserves transparent background");
        Check(source.activeSelf && source.GetComponent<Collider>().enabled && source.layer == 0, "thumbnail leaves source visibility, layer and collision untouched");
        File.WriteAllBytes(Path.Combine(Doorstop.Entrypoint.Output, "model-preview.png"), readable.EncodeToPNG());
        RenderTexture.active = old; RenderTexture.ReleaseTemporary(imageRt); Destroy(readable); Destroy(texture);
        menuType.GetField("owner", All).SetValue(null, local);
        typeof(InControl.InputManager).GetMethod("SetupInternal", All).Invoke(null, null);
        object gesture = menuType.GetField("gesture", All).GetValue(null);
        var update = gesture.GetType().GetMethod("Update", All);
        update.Invoke(gesture, new object[] { true, false, true, true, false, Time.unscaledTime - 0.4f });
        update.Invoke(gesture, new object[] { false, false, true, true, false, Time.unscaledTime });
        menuType.GetMethod("Enter", All).Invoke(null, null);
        Check((bool)menuType.GetProperty("IsOpen", All).GetValue(null, null), "long-hold gesture opens production attachment wheel");
        var prepare = menuType.GetMethod("PreparePreview", All);
        drawWheel = true;
        for (int i = 0; i < 12; i++) { prepare.Invoke(null, null); yield return null; }
        yield return new WaitForEndOfFrame();
        var screenshot = new Texture2D(600, 700, TextureFormat.RGB24, false);
        screenshot.ReadPixels(new Rect(Screen.width / 2 - 300, Screen.height / 2 - 365, 600, 700), 0, 0); screenshot.Apply();
        File.WriteAllBytes(Path.Combine(Doorstop.Entrypoint.Output, "pendant-wheel.png"), screenshot.EncodeToPNG()); Destroy(screenshot);
        Check(guiError == null, "wheel renders model icons, names and pagination through real IMGUI: " + guiError);
        menuType.GetMethod("ChangePage", All).Invoke(null, new object[] { 1 });
        Check((int)menuType.GetField("page", All).GetValue(null) == 1, "wheel page changes without selecting or dropping anything");
        Check(Items(local).Count == 11, "opening and browsing wheel does not release any attachment");
        menuType.GetMethod("Close", All).Invoke(null, null); drawWheel = false;
        Check(!(bool)menuType.GetProperty("IsOpen", All).GetValue(null, null) && Items(local).Count == 11, "closing wheel cancels selection without dropping items");
        Clear(local); preview.GetMethod("Clear", All).Invoke(null, null);
    }

    void CompatibilityChecks()
    {
        Type chat = Doorstop.Entrypoint.Product.GetType("YxModDll.Mod.Chat", true);
        Type mod = Doorstop.Entrypoint.Product.GetType("YxModDll.Mod.YxMod", true);
        MethodInfo send = chat.GetMethods(All).Single(m => m.Name == "SendYxModMsgClient" && m.GetParameters().Length == 2);
        var spy = new Harmony("yxmod.pendant.compatibility.probe");
        spy.Patch(send, new HarmonyMethod(typeof(ItemPendantProbe), "CaptureSend"));
        NetGame original = NetGame.instance;
        var root = new GameObject("ProtocolOnlyGame"); root.SetActive(false);
        var game = root.AddComponent<NetGame>(); NetGame.instance = game;
        game.server = new NetHost(new CSteamID(123), "LegacyHost");
        bool hadServer = (bool)mod.GetField("YxModServer", All).GetValue(null);
        bool hadPermission = (bool)mod.GetField("keJiQuanXian", All).GetValue(null);
        try
        {
            NetGame.isLocal = false; NetGame.isServer = false; NetGame.isClient = true;
            mod.GetField("YxModServer", All).SetValue(null, true); mod.GetField("keJiQuanXian", All).SetValue(null, true);
            var capability = menuType.GetMethod("SetServerCapability", All);
            var supports = menuType.GetProperty("ServerSupportsMenu", All);
            capability.Invoke(null, new object[] { false });
            string legacy = (string)chat.GetMethod("YxModMsgStr", All).Invoke(null, new object[] { "wutiguajian" });
            string modern = (string)chat.GetMethod("YxModMsgStr", All).Invoke(null, new object[] { "itempendant" });
            sentCount = 0;
            carrier.ragdoll.partLeftHand.sensor.grabObject = passenger.gameObject;
            Call("SetWuTiGuaJian", carrier);
            Check(sentCount == 1 && sentNick == legacy && sentPayload == "", "new client hanging an item on old host sends the exact original single-item request");
            carrier.ragdoll.partLeftHand.sensor.grabObject = null;
            Call("SetWuTiGuaJian", carrier);
            Check(sentCount == 2 && sentNick == legacy && sentPayload == "", "new client putting down an item on old host sends the same original M request");
            Check(!(bool)supports.GetValue(null, null), "unadvertised old host never enables multi-attachment wheel");
            capability.Invoke(null, new object[] { true });
            Call("SetWuTiGuaJian", carrier);
            Check(sentCount == 3 && sentNick == modern && sentPayload == carrier.player.netId + "|tap", "advertised modern host receives exactly one new protocol request");
            Check((bool)supports.GetValue(null, null), "modern host capability enables attachment wheel");
            game.server = new NetHost(new CSteamID(456), "AnotherLegacyHost");
            Call("SetWuTiGuaJian", carrier);
            Check(sentCount == 4 && sentNick == legacy && !(bool)supports.GetValue(null, null), "entering a different old room cannot reuse previous modern-room capability");
            capability.Invoke(null, new object[] { true });
            capability.Invoke(null, new object[] { false });
            Call("SetWuTiGuaJian", carrier);
            Check(sentCount == 5 && sentNick == legacy, "new room hello resets negotiation to legacy until capability is received");
            spy.Unpatch(send, HarmonyPatchType.All, spy.Id);
            CommonHostChecks(spy, mod, game);
        }
        finally
        {
            menuType.GetMethod("SetServerCapability", All).Invoke(null, new object[] { false });
            mod.GetField("YxModServer", All).SetValue(null, hadServer); mod.GetField("keJiQuanXian", All).SetValue(null, hadPermission);
            spy.UnpatchSelf(); NetGame.instance = original;
            NetGame.isClient = NetGame.isServer = false; NetGame.isLocal = true;
            Destroy(root);
        }
    }

    void CommonHostChecks(Harmony spy, Type mod, NetGame game)
    {
        Assembly product = Doorstop.Entrypoint.Product;
        Type channel = product.GetType("HffMod.Interop.ModChannel", true), peerType = product.GetType("HffMod.Interop.ModPeer", true);
        const ulong hostId = 76561198000000002UL;
        var peer = Activator.CreateInstance(peerType, All, null, new object[] { hostId }, null);
        Set(peer, "Mod", "HumanMod"); Set(peer, "Negotiated", true);
        Set(peer, "Caps", Enum.ToObject(peerType.GetField("Caps", All).FieldType, 8));
        var peers = (IDictionary)channel.GetField("peers", All).GetValue(null);
        object previous = peers[hostId]; peers[hostId] = peer;
        spy.Patch(channel.GetProperty("ServerId", All).GetGetMethod(), new HarmonyMethod(typeof(ItemPendantProbe), "CommonHost"));
        spy.Patch(channel.GetMethod("Send", All), new HarmonyMethod(typeof(ItemPendantProbe), "CaptureControl"));
        spy.Patch(product.GetType("YxModDll.Mod.UI_CaiDan", true).GetMethod("JiXu", All), new HarmonyMethod(typeof(ItemPendantProbe), "SkipResume"));
        mod.GetField("YxModServer", All).SetValue(null, false); mod.GetField("keJiQuanXian", All).SetValue(null, false);
        game.local = carrier.player.host;
        string oldSource = carrier.player.skinUserId, oldTarget = passenger.player.skinUserId;
        bool addSource = !Human.all.Contains(carrier), addTarget = !Human.all.Contains(passenger);
        carrier.player.skinUserId = "76561198000000001"; passenger.player.skinUserId = hostId.ToString();
        game.players.Add(carrier.player); game.players.Add(passenger.player);
        if (addSource) Human.all.Add(carrier); if (addTarget) Human.all.Add(passenger);
        try
        {
            controlCount = 0;
            Call("SetWuTiGuaJian", carrier);
            Check(controlCount == 1 && controlCommand == 0x12 && controlArgs.Length == 0, "M handler in negotiated HumanMod room sends exactly one common mount request without Yx host or permission flags");
            Call("SetWuTiGuaJian", carrier);
            Check(controlCount == 2 && controlCommand == 0x12, "second M press uses the same host-owned toggle without local mount state");
            foreach (string name in new[] { "UI_ChuanSong", "UI_XuanFu" })
            {
                Type ui = product.GetType("YxModDll.Mod." + name, true);
                MethodInfo request = ui.GetMethods(All).Single(m => m.GetParameters().Length == 4);
                request.Invoke(null, new object[] { "76561198000000001#0", hostId + "#0", 0, 0 });
                Check(controlCount == (name == "UI_ChuanSong" ? 3 : 4) && controlCommand == (name == "UI_ChuanSong" ? 0x10 : 0x11), "existing " + name + " UI reaches the common HumanMod control without Yx host flag");
            }
            Set(peer, "Caps", Enum.ToObject(peerType.GetField("Caps", All).FieldType, 0));
            Call("SetWuTiGuaJian", carrier);
            Check(controlCount == 4, "M requires the HumanMod host to advertise Controls");
            Set(peer, "Caps", Enum.ToObject(peerType.GetField("Caps", All).FieldType, 8)); Set(peer, "Negotiated", false);
            Call("SetWuTiGuaJian", carrier);
            Check(controlCount == 4, "unnegotiated HumanMod cannot activate M control traffic");
        }
        finally
        {
            if (previous == null) peers.Remove(hostId); else peers[hostId] = previous;
            carrier.player.skinUserId = oldSource; passenger.player.skinUserId = oldTarget;
            if (addSource) Human.all.Remove(carrier); if (addTarget) Human.all.Remove(passenger);
        }
    }
}
