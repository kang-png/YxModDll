using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using HumanAPI;
using Multiplayer;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Doorstop
{
    public static class Entrypoint
    {
        public static string Output;
        public static Assembly Product;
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
                new GameObject("HitboxDisplayProbe").AddComponent<HitboxDisplayProbe>();
            };
        }
    }
}

public sealed class HitboxDisplayProbe : MonoBehaviour
{
    const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
    Type feature;
    Component manager;
    Human local;
    Camera camera;
    int checks;
    readonly List<GameObject> fixtures = new List<GameObject>();
    int leftPixels, rightPixels, diagonalPixels;
    Action decryptGuiDraw;
    bool decryptGuiRendered;
    Exception decryptGuiError;
    void OnGUI()
    {
        if (decryptGuiDraw == null) return;
        Matrix4x4 saved = GUI.matrix;
        Matrix4x4 smallMenu = Matrix4x4.Scale(new Vector3(0.2f, 0.2f, 1f));
        GUI.matrix = smallMenu;
        try
        {
            decryptGuiDraw();
            if (GUI.matrix != smallMenu) throw new Exception("Decrypt labels did not restore the caller's GUI matrix");
            if (Event.current.type == EventType.Repaint) decryptGuiRendered = true;
        }
        catch (Exception error) { decryptGuiError = error; }
        finally { GUI.matrix = saved; }
    }
    static void Log(string s) => File.AppendAllText(Path.Combine(Doorstop.Entrypoint.Output, "results.txt"), s + "\n");
    void Check(bool value, string message) { if (!value) throw new Exception(message); checks++; Log("PASS " + message); }
    object Call(string name, params object[] args) => feature.GetMethods(All).Single(method => method.Name == name && method.GetParameters().Length == args.Length).Invoke(manager, args);
    void Set(string name, object value) => feature.GetField(name, All).SetValue(manager, value);
    IList Entries(string name) => (IList)feature.GetField(name, All).GetValue(manager);
    int FillCount() => Entries("airWallVisuals").Count + Entries("checkpointVisuals").Count + Entries("loadingZoneVisuals").Count + Entries("deathZoneVisuals").Count;
    void Mode(int mode) => Set("hitboxDisplayMode", Enum.ToObject(feature.GetField("hitboxDisplayMode", All).FieldType, mode));
    IEnumerator Start()
    {
        Application.runInBackground = true;
        yield return null;
        string[] keys = { "AirWall", "Trigger", "Inactive", "Wind", "Special", "Checkpoint", "Exit", "Death" };
        var saved = keys.ToDictionary(key => key, key => PlayerPrefs.HasKey("yxmodHitboxColor" + key) ? PlayerPrefs.GetString("yxmodHitboxColor" + key) : null);
        int? opacity = PlayerPrefs.HasKey("yxmodHitboxOpacity") ? (int?)PlayerPrefs.GetInt("yxmodHitboxOpacity") : null;
        foreach (string key in keys) PlayerPrefs.DeleteKey("yxmodHitboxColor" + key);
        PlayerPrefs.DeleteKey("yxmodHitboxOpacity");
        bool failed = false;
        try { Run(); }
        catch (Exception error) { Log("FAIL " + error); failed = true; }
        if (!failed)
        {
            var workItems = Environment.GetCommandLineArgs().Contains("-batchmode") ? new[] { TestWorkshop() } : new[] { TestDecryptLabels(), TestWorkshop() };
            foreach (IEnumerator work in workItems)
            {
                while (true)
                {
                    bool more;
                    try { more = work.MoveNext(); }
                    catch (Exception error) { Log("FAIL " + error); failed = true; break; }
                    if (!more) break;
                    yield return work.Current;
                }
                if (failed) break;
            }
        }
        foreach (string key in keys)
            if (saved[key] == null) PlayerPrefs.DeleteKey("yxmodHitboxColor" + key);
            else PlayerPrefs.SetString("yxmodHitboxColor" + key, saved[key]);
        if (opacity.HasValue) PlayerPrefs.SetInt("yxmodHitboxOpacity", opacity.Value);
        else PlayerPrefs.DeleteKey("yxmodHitboxOpacity");
        PlayerPrefs.Save();
        if (manager != null) Call("DisposeHitboxDisplay");
        if (!failed) Log("DONE " + checks + " checks");
        Application.Quit();
    }
    void Run()
    {
        foreach (MonoBehaviour behaviour in FindObjectsOfType<MonoBehaviour>()) if (behaviour != this) behaviour.enabled = false;
        foreach (Camera old in FindObjectsOfType<Camera>()) old.enabled = false;
        foreach (Renderer old in FindObjectsOfType<Renderer>()) old.enabled = false;
        foreach (Collider old in FindObjectsOfType<Collider>()) DestroyImmediate(old);
        feature = Doorstop.Entrypoint.Product.GetType("YxModDll.Mod.Features.FeatureManager", true);
        manager = new GameObject("FeatureUnderTest").AddComponent(feature);
        ((Behaviour)manager).enabled = false; // 只运行显示功能，不初始化其他功能和网络补丁。
        Set("instance", manager);
        foreach (string list in new[] { "airWallVisuals", "checkpointVisuals", "loadingZoneVisuals", "deathZoneVisuals" }) Set(list, new List<GameObject>());
        Call("InitializeHitboxDisplay");
        var playerObject = new GameObject("LocalPlayerFixture"); playerObject.SetActive(false);
        local = playerObject.AddComponent<Human>();
        local.player = playerObject.AddComponent<NetPlayer>(); local.player.isLocalPlayer = true;
        local.player.cameraController = playerObject.AddComponent<CameraController3>();
        typeof(Human).GetField("localPlayer", All).SetValue(null, local);
        Human.all.Clear();
        var remoteObject = new GameObject("RemotePlayerFixture"); remoteObject.SetActive(false);
        Human remote = remoteObject.AddComponent<Human>(); remote.transform.position = new Vector3(500f, 0f, 0f);
        Human.all.Add(remote); Human.all.Add(local);
        camera = new GameObject("ProbeCamera").AddComponent<Camera>();
        local.player.cameraController.gameCam = camera;
        camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = Color.black;
        camera.transform.position = new Vector3(0f, 2f, -4f); camera.transform.LookAt(new Vector3(0f, 0f, 9f));
        camera.farClipPlane = 400f;
        var box = Fixture<BoxCollider>("Box", new Vector3(-3f, 0f, 8f)); box.isTrigger = true; box.center = new Vector3(0.25f, 0.2f, 0f); box.size = Vector3.one * 2f;
        box.transform.rotation = Quaternion.Euler(15f, 30f, 10f); box.transform.localScale = new Vector3(1f, 1.4f, 0.8f);
        var sphere = Fixture<SphereCollider>("Sphere", new Vector3(0f, 0f, 8f)); sphere.radius = 0.7f; sphere.transform.localScale = new Vector3(1f, 1.5f, 1f);
        var capsule = Fixture<CapsuleCollider>("Capsule", new Vector3(3f, 0f, 8f)); capsule.height = 3f; capsule.radius = 0.6f; capsule.direction = 0;
        var mesh = Fixture<MeshCollider>("Mesh", new Vector3(0f, 3f, 8f));
        var template = GameObject.CreatePrimitive(PrimitiveType.Cube); mesh.sharedMesh = template.GetComponent<MeshFilter>().sharedMesh; DestroyImmediate(template);
        Fixture<BoxCollider>("FarTrigger", new Vector3(150f, 0f, 0f));
        var nearCheckpoint = Fixture<BoxCollider>("NearCheckpoint", new Vector3(-2f, -3f, 10f)); nearCheckpoint.gameObject.AddComponent<Checkpoint>().number = 1;
        var farCheckpoint = Fixture<BoxCollider>("FarCheckpoint", new Vector3(150f, -3f, 10f)); farCheckpoint.gameObject.AddComponent<Checkpoint>().number = 2;
        var startCheckpoint = Fixture<BoxCollider>("StartCheckpoint", new Vector3(2f, -3f, 10f)); startCheckpoint.gameObject.AddComponent<Checkpoint>().number = 0;
        var pass = Fixture<BoxCollider>("Exit", new Vector3(0f, -3f, 10f)); pass.gameObject.AddComponent<LevelPassTrigger>();
        var death = Fixture<BoxCollider>("Death", new Vector3(2f, -3f, 10f)); death.gameObject.AddComponent<FallTrigger>();
        Set("showAirWall", true); Set("showZoneVisuals", true);
        TestColors();

        int[] pixels = new int[3];
        for (int mode = 0; mode < 3; mode++)
        {
            Mode(mode); Call("RenderAirWalls"); Call("RenderZoneVisuals");
            Check(Entries("airWallEntries").Count == 4, "mode " + mode + " local range and trigger exclusions");
            Check(Entries("zoneEntries").Count == 3, "mode " + mode + " nearby checkpoint/exit/death and checkpoint zero excluded");
            Check(FillCount() == (mode == 1 ? 0 : 7), "mode " + mode + " creates only requested fill objects");
            Check(Resources.FindObjectsOfTypeAll<Collider>().All(collider => collider.gameObject.name != "Visual" || !collider.enabled), "visuals cannot affect physics");
            if (mode != 1) Check(FillColorsMatchEntries(), "mode " + mode + " all fill materials preserve RGBA and opacity");
            pixels[mode] = Capture(mode);
            if (pixels[mode] == 0 && mode != 1) DiagnoseFills();
            Check(pixels[mode] > 80, "mode " + mode + " produces visible pixels: " + pixels[mode]);
            var oldEntry = Entries("airWallEntries")[0];
            GameObject oldFill = (GameObject)oldEntry.GetType().GetField("fill").GetValue(oldEntry);
            local.transform.position = new Vector3(150f, 0f, 0f); Call("UpdateHitboxVisibility");
            Check(oldFill == null || !oldFill.activeSelf, "mode " + mode + " hides old fill immediately outside range");
            Check(Capture(-1) == 0, "mode " + mode + " no outlines or fill outside range before refresh");
            Call("RenderAirWalls"); Call("RenderZoneVisuals");
            Check(Entries("airWallEntries").Count == 1 && Entries("zoneEntries").Count == 1, "mode " + mode + " refresh discovers new nearby objects");
            local.transform.position = Vector3.zero;
        }
        Check(pixels[2] > pixels[1], "Both retains fill and outline");
        var special = new GameObject("SpecialSphere"); fixtures.Add(special); special.transform.position = new Vector3(0f, 1f, 8f);
        Call("AddHitboxSphere", special.transform, 0.5f);
        Check(FillColorsMatchEntries(), "special sphere fill preserves RGBA and opacity");
        TestOcclusion();
        TestLighting();
        TestCheckpointInterior();
        Mode(0);
        var disabled = Fixture<BoxCollider>("DisabledOffset", new Vector3(0f, 0f, 10f)); disabled.enabled = false; disabled.center = new Vector3(4f, 2f, 1f);
        var fill = (GameObject)feature.GetMethod("GenerateHitboxVisual", new[] { typeof(Collider), typeof(Color) }).Invoke(manager, new object[] { disabled, Color.red });
        Check(fill.transform.localPosition == disabled.center, "disabled collider center remains correct"); DestroyImmediate(fill);
        var shortCapsule = Fixture<CapsuleCollider>("ShortCapsule", Vector3.zero); shortCapsule.height = 1f; shortCapsule.radius = 0.5f;
        fill = (GameObject)feature.GetMethod("GenerateHitboxVisual", new[] { typeof(Collider), typeof(Color) }).Invoke(manager, new object[] { shortCapsule, Color.red });
        foreach (Transform child in fill.GetComponentsInChildren<Transform>()) Check(!float.IsNaN(child.localScale.y) && !float.IsInfinity(child.localScale.y), "short capsule scale is finite");
        DestroyImmediate(fill);
        Set("showAirWall", false); Set("showZoneVisuals", false); Call("RenderAirWalls"); Call("RenderZoneVisuals");
        Check(Entries("airWallEntries").Count == 0 && Entries("zoneEntries").Count == 0 && FillCount() == 0, "disable clears all visuals");
        Check(feature.GetField("autoRefreshCoroutine", All).GetValue(manager) == null && feature.GetField("zoneRefreshCoroutine", All).GetValue(manager) == null, "disable stops refresh routines");
        TestDecryptDisplay();
    }

    void TestDecryptDisplay()
    {
        Type decrypt = Doorstop.Entrypoint.Product.GetType("YxModDll.Mod.JieMi_ZhaoBuTong", true);
        var root = new GameObject("DecryptFixture"); root.SetActive(false);
        var component = (MonoBehaviour)root.AddComponent(decrypt); component.enabled = false;
        var level = new GameObject("DecryptLevelFixture");
        var netObject = new GameObject("DecryptNetworkFixture"); netObject.SetActive(false);
        var net = netObject.AddComponent<NetGame>(); NetGame.instance = net;
        net.local = new NetHost(new Steamworks.CSteamID(0), "DecryptProbe");
        local.player.human = local; net.local.players.Add(local.player);
        Action<string, object> set = (name, value) => decrypt.GetField(name, All).SetValue(component, value);
        Func<string, object[], object> call = (name, args) => decrypt.GetMethod(name, All).Invoke(component, args);
        set("level", level); set("IsDecrypt", true); set("FindDifferent", false);
        NetGame.isServer = true; NetGame.isClient = false;
        camera.tag = "MainCamera"; camera.orthographic = true; camera.orthographicSize = 5f;
        camera.transform.position = new Vector3(0f, 0f, -10f); camera.transform.rotation = Quaternion.identity;
        local.transform.position = Vector3.zero;
        var box = Fixture<BoxCollider>("DecryptBox", new Vector3(-2f, 0f, 3f)); box.size = Vector3.one * 1.5f;
        box.transform.rotation = Quaternion.Euler(15f, 30f, 10f);
        var sphere = Fixture<SphereCollider>("DecryptSphere", new Vector3(-0.7f, 0f, 3f)); sphere.radius = 0.6f;
        var capsule = Fixture<CapsuleCollider>("DecryptCapsule", new Vector3(0.7f, 0f, 3f)); capsule.height = 2f; capsule.radius = 0.4f;
        var mesh = Fixture<MeshCollider>("DecryptMesh", new Vector3(2f, 0f, 3f));
        var template = GameObject.CreatePrimitive(PrimitiveType.Cube); mesh.sharedMesh = template.GetComponent<MeshFilter>().sharedMesh; DestroyImmediate(template);
        Collider[] shapes = { box, sphere, capsule, mesh };
        var triggers = new List<TriggerVolume>();
        foreach (Collider shape in shapes)
        {
            shape.transform.SetParent(level.transform);
            var trigger = shape.gameObject.AddComponent<TriggerVolume>(); trigger.enabled = false;
            trigger.output.value = 0f; triggers.Add(trigger);
        }
        var distant = Fixture<BoxCollider>("Decrypt25m", new Vector3(0f, 0f, 25f)); distant.transform.SetParent(level.transform);
        distant.gameObject.AddComponent<TriggerVolume>().enabled = false;
        var outside = Fixture<BoxCollider>("Decrypt34m", new Vector3(0f, 0f, 34f)); outside.transform.SetParent(level.transform);
        outside.gameObject.AddComponent<TriggerVolume>().enabled = false;
        var item = Fixture<BoxCollider>("DecryptRequiredItem", new Vector3(0f, 0f, 8f));
        foreach (TriggerVolume trigger in triggers) trigger.additionalColliders = new[] { item.gameObject };
        distant.GetComponent<TriggerVolume>().additionalColliders = new[] { item.gameObject };
        outside.GetComponent<TriggerVolume>().additionalColliders = new[] { item.gameObject };
        var playerSphere = Fixture<SphereCollider>("Sphere", new Vector3(0f, 2f, 5f)); playerSphere.transform.SetParent(level.transform);
        var playerTrigger = playerSphere.gameObject.AddComponent<TriggerVolume>(); playerTrigger.enabled = false;
        playerTrigger.additionalColliders = new GameObject[0];
        var playerArea = Fixture<BoxCollider>("PlayerArea", new Vector3(0f, -2f, 5f)); playerArea.transform.SetParent(level.transform);
        playerArea.gameObject.AddComponent<TriggerVolume>().enabled = false;
        triggers[0].colliderToCheckFor = item;
        triggers[0].isPlayerCheckOnActivateAndDeactivate = true;
        var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
        wall.name = "DecryptOccludingWall"; wall.transform.position = new Vector3(0f, 0f, 1f); wall.transform.localScale = new Vector3(20f, 20f, 0.5f);
        var wallMaterial = new Material(Shader.Find("Hidden/Internal-Colored")) { color = Color.black };
        wallMaterial.SetInt("_SrcBlend", 1); wallMaterial.SetInt("_DstBlend", 0);
        wallMaterial.SetInt("_ZWrite", 1); wallMaterial.SetInt("_ZTest", 4); wallMaterial.SetInt("_Cull", 0);
        wall.GetComponent<Renderer>().sharedMaterial = wallMaterial;
        try
        {
            call("OnEnable", new object[0]);
            Check(Camera.onPostRender.GetInvocationList().Any(handler => handler.Method == decrypt.GetMethod("DrawDecryptOutlines", All)), "decrypt registers its camera render callback");
            call("UpdateObj2", new object[0]);
            var nearby = (IList)decrypt.GetField("nearbyTriggers", All).GetValue(component);
            var captured = (IList)decrypt.GetField("capturedTriggers", All).GetValue(component);
            var outlines = (IDictionary)decrypt.GetField("outlineColliders", All).GetValue(component);
            object[] entries = nearby.Cast<object>().ToArray();
            Check(entries.Length == 5, "decrypt scan includes a trigger at 25m and excludes one beyond the 30m range plus 3m scan margin");
            Check(entries.All(entry => (TriggerVolume)entry.GetType().GetField("trigger").GetValue(entry) != playerTrigger &&
                (TriggerVolume)entry.GetType().GetField("trigger").GetValue(entry) != playerArea.GetComponent<TriggerVolume>()),
                "decrypt scan excludes player-only triggers with empty or absent additional target arrays");
            Check(entries.Any(entry => (TriggerVolume)entry.GetType().GetField("trigger").GetValue(entry) == triggers[0]),
                "configured item triggers are retained when only activation/deactivation actions have player checks");
            call("CollectOutlines", new object[] { local });
            Check(outlines.Count == 6 && outlines.Contains(item), "decrypt outlines both nearby triggers and their required item without capturing first");
            Check(!outlines.Contains(playerSphere) && !outlines.Contains(playerArea), "decrypt does not outline player-only sphere and area detectors");
            sphere.gameObject.name = "Sphere";
            Check(outlines.Contains(sphere), "item-configured Sphere remains visible despite sharing the player detector's name");
            Check(playerSphere.enabled && playerArea.enabled && playerTrigger.additionalColliders.Length == 0,
                "decrypt filtering leaves the real trigger components and collider state unchanged");
            Mode(1); Set("showAirWall", true);
            Call("AddHitboxEntry", Entries("airWallEntries"), Entries("airWallVisuals"), playerSphere, Color.magenta);
            Check(Entries("airWallEntries").Cast<object>().Any(entry => (Collider)entry.GetType().GetField("collider").GetValue(entry) == playerSphere),
                "normal trigger display still retains player-only detectors");
            Set("showAirWall", false); Call("RenderAirWalls");
            triggers[1].additionalColliders = new GameObject[0];
            call("CollectOutlines", new object[] { local });
            Check(!outlines.Contains(sphere), "cached trigger changing to player-only hides before the next scan");
            triggers[1].additionalColliders = new[] { item.gameObject };
            triggers[1].colliderToCheckFor = item; triggers[1].output.value = 1f;
            call("CollectOutlines", new object[] { local });
            Check(outlines.Count == 6 && (bool)outlines[item], "shared required item is deduplicated and any active trigger makes it green");
            triggers[1].colliderToCheckFor = null; triggers[1].output.value = 0f;
            triggers[0].colliderToCheckFor = null;
            foreach (object entry in entries)
            {
                nearby.Clear(); nearby.Add(entry);
                call("CollectOutlines", new object[] { local });
                Check(outlines.Count == 1, "isolated decrypt trigger has one collider before rendering");
                int pixels = Capture(-1);
                Check(pixels > 20, "decrypt collider shape remains visible through an opaque wall: " + entry.GetType().GetField("trigger").GetValue(entry));
                Check(!GL.wireframe, "decrypt restores GL wireframe after each shape");
            }
            var material = (Material)decrypt.GetField("outlineMaterial", All).GetValue(component);
            Check(material.GetInt("_ZTest") == 8 && material.GetInt("_ZWrite") == 0, "decrypt uses always-pass depth without changing existing hitbox materials");
            nearby.Clear(); nearby.Add(entries[0]); triggers[0].colliderToCheckFor = item;
            triggers[0].output.value = 1f;
            GL.Color(Color.red);
            Check(Capture(-1) > 20, "active green outlines remain visible after another GL renderer sets a red vertex color");
            triggers[0].output.value = 0f;
            item.transform.position = new Vector3(0f, 0f, 150f);
            call("CollectOutlines", new object[] { local });
            Check(outlines.Count == 1 && !outlines.Contains(item), "required item at 150m is excluded independently of the nearby trigger");
            item.transform.position = new Vector3(0f, 0f, 149.9f);
            call("CollectOutlines", new object[] { local });
            Check(outlines.Contains(item), "required item just inside 150m is included");
            box.transform.position = new Vector3(0f, 0f, 30f);
            call("CollectOutlines", new object[] { local });
            Check(outlines.Count == 0, "trigger and uncaptured required item hide immediately at the 30m boundary before rescanning");
            box.transform.position = new Vector3(0f, 0f, 29.99f);
            call("CollectOutlines", new object[] { local });
            Check(outlines.Count == 2, "trigger just inside 30m remains visible");
            captured.Add(entries[0]); box.transform.position = new Vector3(0f, 0f, 70f); item.transform.position = new Vector3(0f, 0f, 8f);
            foreach (Collider shape in shapes.Skip(1)) shape.transform.position += Vector3.right * 1000f;
            distant.transform.position += Vector3.right * 1000f;
            set("nextScanTime", 0f); call("UpdateObj2", new object[0]);
            call("CollectOutlines", new object[] { local });
            Check(outlines.Count == 1 && outlines.Contains(item) && captured.Count == 1, "captured item persists after leaving the trigger and refreshing nearby objects");
            local.transform.position = new Vector3(200f, 0f, 0f);
            Check(Capture(-1) == 0, "captured item hides immediately when the player moves beyond 150m");
            local.transform.position = Vector3.zero;
            NetGame.isServer = false; NetGame.isClient = true;
            Check(Capture(-1) > 20, "decrypt also renders for clients");
            set("IsDecrypt", false);
            Check(Capture(-1) == 0, "turning decrypt off immediately removes all outlines");
            call("UpdateObj2", new object[0]);
            Check(nearby.Count == 0 && captured.Count == 0, "turning decrypt off clears cached targets");
            set("IsDecrypt", true); set("nextScanTime", 0f); call("UpdateObj2", new object[0]);
            DestroyImmediate(item.gameObject);
            call("CollectOutlines", new object[] { local });
            Check(!outlines.Contains(item), "destroyed required items are ignored safely");
            NetGame.isClient = false; call("FixedUpdate", new object[0]);
            Check(!(bool)decrypt.GetField("IsDecrypt", All).GetValue(null) && nearby.Count == 0 && captured.Count == 0,
                "leaving a session resets decrypt state and caches");
            call("OnDisable", new object[0]);
            Check(decrypt.GetField("outlineMaterial", All).GetValue(component) == null, "disabling the component releases its material");
            Check(Capture(-1) == 0, "disabling the component unregisters its camera callback");
        }
        finally
        {
            call("OnDisable", new object[0]); set("IsDecrypt", false);
            NetGame.isServer = NetGame.isClient = false; NetGame.instance = null;
            DestroyImmediate(root); DestroyImmediate(level); DestroyImmediate(netObject); DestroyImmediate(wall); DestroyImmediate(wallMaterial);
            if (item != null) DestroyImmediate(item.gameObject);
        }
    }
    IEnumerator TestDecryptLabels()
    {
        Type decrypt = Doorstop.Entrypoint.Product.GetType("YxModDll.Mod.JieMi_ZhaoBuTong", true);
        var root = new GameObject("DecryptLabelFixture"); root.SetActive(false);
        var component = (MonoBehaviour)root.AddComponent(decrypt); component.enabled = false;
        var level = new GameObject("DecryptLabelLevel");
        var trigger = new GameObject("长物品名称提示 DecryptLabel").AddComponent<TriggerVolume>(); trigger.enabled = false;
        trigger.transform.SetParent(level.transform); trigger.transform.position = new Vector3(0f, 0f, 3f);
        trigger.additionalColliders = new[] { level };
        var netObject = new GameObject("DecryptLabelNetwork"); netObject.SetActive(false);
        var net = netObject.AddComponent<NetGame>(); NetGame.instance = net;
        net.local = new NetHost(new Steamworks.CSteamID(0), "DecryptLabelProbe");
        local.player.human = local; net.local.players.Add(local.player); local.transform.position = Vector3.zero;
        Action<string, object> set = (name, value) => decrypt.GetField(name, All).SetValue(component, value);
        set("level", level); set("IsDecrypt", true); set("FindDifferent", false);
        NetGame.isServer = true; NetGame.isClient = false;
        Type entryType = decrypt.GetNestedTypes(All).Single();
        object entry = Activator.CreateInstance(entryType, true);
        entryType.GetField("trigger", All).SetValue(entry, trigger);
        entryType.GetField("colliders", All).SetValue(entry, new Collider[0]);
        ((IList)decrypt.GetField("nearbyTriggers", All).GetValue(component)).Add(entry);
        MethodInfo draw = decrypt.GetMethod("OnGUI", All);
        decryptGuiDraw = () => draw.Invoke(component, null);
        try
        {
            for (int frame = 0; frame < 8 && !decryptGuiRendered && decryptGuiError == null; frame++) yield return null;
            if (decryptGuiError != null) throw decryptGuiError;
            Check(decryptGuiRendered, "decrypt labels render during a real IMGUI repaint and restore a 0.2x caller matrix");
            var style = (GUIStyle)decrypt.GetField("labelStyle", All).GetValue(component);
            Check(style != null && style.fontSize == 20 && style.fontStyle == FontStyle.Bold,
                "near decrypt label uses size 20 at " + Screen.width + "x" + Screen.height + " (font=" + (style == null ? 0 : style.fontSize) + ")");
            Check(!style.wordWrap && style.fixedWidth == 0f, "long decrypt names size to content instead of clipping in a fixed-width label");
            trigger.transform.position = new Vector3(0f, 0f, 29f);
            decryptGuiRendered = false;
            for (int frame = 0; frame < 8 && !decryptGuiRendered && decryptGuiError == null; frame++) yield return null;
            if (decryptGuiError != null) throw decryptGuiError;
            Check(decryptGuiRendered && style.fontSize >= 12 && style.fontSize < 20,
                "distant decrypt label gradually shrinks while remaining readable (29m font=" + style.fontSize + ")");
            trigger.additionalColliders = new GameObject[0]; style.fontSize = 37;
            decryptGuiRendered = false;
            for (int frame = 0; frame < 8 && !decryptGuiRendered && decryptGuiError == null; frame++) yield return null;
            if (decryptGuiError != null) throw decryptGuiError;
            Check(decryptGuiRendered && style.fontSize == 37, "cached player-only detector does not draw a decrypt label");
        }
        finally
        {
            decryptGuiDraw = null; set("IsDecrypt", false);
            NetGame.isServer = NetGame.isClient = false; NetGame.instance = null;
            DestroyImmediate(root); DestroyImmediate(level); DestroyImmediate(netObject);
        }
    }
    void TestColors()
    {
        Check((int)feature.GetField("hitboxOpacity", All).GetValue(null) == 40, "default fill opacity is 40 percent");
        var colors = (Color[])feature.GetField("hitboxColors", All).GetValue(null);
        Check(colors[0] == Color.blue && colors[1] == Color.magenta && colors[6] == Color.green && colors[7] == Color.red,
            "default colors retain original category palette");
        var parse = feature.GetMethod("TryParseHitboxColor", All);
        object[] valid = { " 12aBef ", null };
        Check((bool)parse.Invoke(null, valid) && ColorUtility.ToHtmlStringRGB((Color)valid[1]) == "12ABEF", "color parser accepts six hex digits without hash and trims spaces");
        foreach (string invalid in new[] { "", "#FFF", "#00000000", "#GG0000", "red" })
            Check(!(bool)parse.Invoke(null, new object[] { invalid, null }), "reject invalid color: " + invalid);
        colors[1] = new Color(0.1f, 0.8f, 0.2f); colors[5] = Color.cyan; Set("hitboxOpacity", 65);
        Call("SaveHitboxColors");
        Check(Entries("airWallEntries").Cast<object>().Any(entry => (Color)entry.GetType().GetField("color").GetValue(entry) == new Color(0.1f, 0.8f, 0.2f, 0.65f)) &&
            Entries("airWallEntries").Cast<object>().All(entry => Mathf.Abs(((Color)entry.GetType().GetField("color").GetValue(entry)).a - 0.65f) < 0.001f),
            "custom trigger color and opacity immediately update existing visuals");
        Check(((Color)Entries("zoneEntries")[0].GetType().GetField("color").GetValue(Entries("zoneEntries")[0])) == new Color(0f, 1f, 1f, 0.65f),
            "checkpoint color changes independently");
        colors[1] = Color.white; Set("hitboxOpacity", 1); Call("LoadHitboxColors");
        Check(ColorUtility.ToHtmlStringRGB(colors[1]) == "1ACC33" && (int)feature.GetField("hitboxOpacity", All).GetValue(null) == 65,
            "custom colors and opacity survive preference reload");
        Call("ResetHitboxColors");
        Check(colors[1] == Color.magenta && (int)feature.GetField("hitboxOpacity", All).GetValue(null) == 40,
            "reset restores default palette and opacity");
    }

    void DiagnoseFills()
    {
        foreach (object entry in Entries("airWallEntries").Cast<object>().Concat(Entries("zoneEntries").Cast<object>()))
        {
            GameObject fill = (GameObject)entry.GetType().GetField("fill").GetValue(entry);
            if (fill == null) continue;
            foreach (var renderer in fill.GetComponentsInChildren<Renderer>(true))
            {
                var material = renderer.sharedMaterial;
                Log("FILL active=" + fill.activeInHierarchy + "; enabled=" + renderer.enabled + "; layer=" + fill.layer + "; bounds=" + renderer.bounds +
                    "; shader=" + material.shader.name + "; color=" + material.color + "; blend=" + material.GetInt("_SrcBlend") + "/" + material.GetInt("_DstBlend") +
                    "; cull=" + material.GetInt("_Cull") + "; depth=" + material.GetInt("_ZTest") + "; queue=" + material.renderQueue + "; passes=" + material.passCount);
            }
        }
    }

    bool FillColorsMatchEntries()
    {
        foreach (object entry in Entries("airWallEntries").Cast<object>().Concat(Entries("zoneEntries").Cast<object>()))
        {
            GameObject fill = (GameObject)entry.GetType().GetField("fill").GetValue(entry);
            Color expected = (Color)entry.GetType().GetField("color").GetValue(entry);
            if (fill != null && fill.GetComponentsInChildren<Renderer>(true).Any(renderer => renderer.sharedMaterial.color != expected))
            {
                DiagnoseFills();
                return false;
            }
        }
        return true;
    }

    void TestLighting()
    {
        camera.backgroundColor = new Color(1f, 0.5f, 0.7f);
        var target = Fixture<BoxCollider>("LightingTarget", new Vector3(0f, 0f, 12f)); target.size = Vector3.one * 4f;
        var fill = (GameObject)feature.GetMethod("GenerateHitboxVisual", new[] { typeof(Collider), typeof(Color) }).Invoke(manager,
            new object[] { target, new Color(0f, 0f, 1f, 0.4f) });
        var material = fill.GetComponent<Renderer>().sharedMaterial;
        Check(material.shader.name == "Hidden/Internal-Colored" && material.GetInt("_ZWrite") == 0 && material.GetInt("_ZTest") == 4,
            "fill uses unlit alpha blending with depth occlusion");
        Check(material.GetInt("_Cull") == 2, "fill retains back-face culling so large enclosing zones cannot tint the whole screen");
        Color baseline = CenterPixel();
        bool fog = RenderSettings.fog; float density = RenderSettings.fogDensity; Color fogColor = RenderSettings.fogColor;
        var light = new GameObject("StrongRedLight").AddComponent<Light>(); light.type = LightType.Directional; light.color = Color.red; light.intensity = 8f;
        RenderSettings.fog = true; RenderSettings.fogDensity = 1f; RenderSettings.fogColor = Color.white;
        Color lit = CenterPixel();
        Log("LIGHTING baseline=" + baseline + "; strongLightAndFog=" + lit);
        Check(Mathf.Abs(baseline.r - lit.r) + Mathf.Abs(baseline.g - lit.g) + Mathf.Abs(baseline.b - lit.b) < 0.02f,
            "fill color remains stable under strong light and dense white fog");
        Check(baseline.r < camera.backgroundColor.r - 0.15f && baseline.b > camera.backgroundColor.b + 0.05f,
            "default blue fill stays distinct against pink background in linear and gamma color spaces");
        RenderSettings.fog = fog; RenderSettings.fogDensity = density; RenderSettings.fogColor = fogColor;
        DestroyImmediate(light.gameObject); DestroyImmediate(fill); DestroyImmediate(material); DestroyImmediate(target.gameObject);
        camera.backgroundColor = Color.black;
    }

    Color CenterPixel()
    {
        var rt = new RenderTexture(128, 128, 24); camera.targetTexture = rt; camera.Render(); RenderTexture.active = rt;
        var texture = new Texture2D(128, 128, TextureFormat.RGB24, false); texture.ReadPixels(new Rect(0, 0, 128, 128), 0, 0); texture.Apply();
        Color pixel = texture.GetPixel(64, 64);
        RenderTexture.active = null; camera.targetTexture = null; DestroyImmediate(texture); DestroyImmediate(rt);
        return pixel;
    }

    void TestCheckpointInterior()
    {
        // 相机进入存档区域后仍应看见填充；只在区域外取样会漏掉背面剔除问题。
        var target = Fixture<BoxCollider>("EnclosingCheckpoint", Vector3.zero);
        target.size = Vector3.one * 10f;
        target.gameObject.AddComponent<Checkpoint>().number = 8;
        foreach (int mode in new[] { 0, 2 })
        {
            Mode(mode); Set("showZoneVisuals", true);
            Call("AddHitboxEntry", Entries("zoneEntries"), Entries("checkpointVisuals"), target, new Color(1f, 0.66f, 0f, 0.4f));
            camera.transform.position = Vector3.zero; camera.transform.rotation = Quaternion.identity;
            Color inside = CenterPixel();
            Log("CHECKPOINT mode=" + mode + "; inside=" + inside);
            Check(inside.r > 0.2f && inside.g > 0.1f, "mode " + mode + " checkpoint fill remains visible from inside");
            camera.transform.position = new Vector3(0f, 0f, -12f);
            Color outside = CenterPixel();
            Check(outside.r > 0.2f && outside.g > 0.1f, "mode " + mode + " checkpoint fill remains visible from outside");
            Set("showZoneVisuals", false); Call("RenderZoneVisuals");
        }
        DestroyImmediate(target.gameObject);
        camera.transform.position = Vector3.zero;
    }

    IEnumerator TestWorkshop()
    {
        string marker = Path.Combine(Path.GetDirectoryName(System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName), "WorkshopData.txt");
        if (!File.Exists(marker)) yield break;
        foreach (GameObject fixture in fixtures) if (fixture != null) DestroyImmediate(fixture);
        fixtures.Clear();
        var bundle = AssetBundle.LoadFromFile(File.ReadAllText(marker).Trim());
        Check(bundle != null, "loads requested workshop bundle read-only");
        string[] paths = bundle.GetAllScenePaths();
        Check(paths.Length == 1, "workshop has one playable scene");
        Time.timeScale = 0f;
        yield return SceneManager.LoadSceneAsync(paths[0], LoadSceneMode.Additive);
        foreach (MonoBehaviour behaviour in FindObjectsOfType<MonoBehaviour>()) if (behaviour != this) behaviour.enabled = false;
        foreach (Camera old in FindObjectsOfType<Camera>()) if (old != camera) old.enabled = false;
        var checkpoints = Resources.FindObjectsOfTypeAll<Checkpoint>().Where(cp => cp.gameObject.scene.path == paths[0]).OrderBy(cp => cp.number).ToArray();
        Log("MAP checkpoints=" + string.Join(",", checkpoints.Select(cp => cp.number.ToString()).ToArray()));
        Check(checkpoints.Length > 0, "requested map contains checkpoints");
        camera.orthographic = false; camera.fieldOfView = 60f; camera.farClipPlane = 300f;
        camera.clearFlags = CameraClearFlags.Skybox; camera.backgroundColor = new Color(0.8f, 0.45f, 0.6f);
        foreach (int number in new[] { 1, Math.Min(16, checkpoints.Length), checkpoints.Length }.Distinct())
        {
            var checkpoint = checkpoints.First(cp => cp.number == number - 1);
            Vector3 center = checkpoint.transform.position;
            Collider collider = checkpoint.GetComponent<Collider>();
            if (collider != null) center = collider.bounds.center;
            Log("MAP checkpoint=" + number + "; center=" + center);
            Log("MAP active=" + checkpoint.gameObject.activeInHierarchy + "; collider=" + collider + "; scale=" + checkpoint.transform.lossyScale);
            local.transform.position = center;
            var next = checkpoints.FirstOrDefault(cp => cp.number == number);
            Vector3 forward = next == null ? Vector3.forward : next.transform.position - center;
            forward.y = 0f; forward.Normalize();
            camera.transform.position = center - forward * 18f + new Vector3(8f, 14f, 0f);
            camera.transform.LookAt(center + forward * 10f);
            Set("showAirWall", true); Set("showZoneVisuals", true);
            for (int mode = 0; mode < 3; mode++)
            {
                Mode(mode); Call("RenderAirWalls"); Call("RenderZoneVisuals");
                Check(Entries("airWallEntries").Count > 0 && Entries("zoneEntries").Count > 0, "map checkpoint " + number + " mode " + mode + " discovers nearby regions");
                SaveCameraImage("map-checkpoint-" + number + "-mode-" + mode + ".png");
            }
        }
        Set("showAirWall", false); Set("showZoneVisuals", false); Call("RenderAirWalls"); Call("RenderZoneVisuals");
        bundle.Unload(false);
    }

    void SaveCameraImage(string name)
    {
        var rt = new RenderTexture(960, 640, 24); camera.targetTexture = rt; camera.Render(); RenderTexture.active = rt;
        var texture = new Texture2D(960, 640, TextureFormat.RGB24, false); texture.ReadPixels(new Rect(0, 0, 960, 640), 0, 0); texture.Apply();
        File.WriteAllBytes(Path.Combine(Doorstop.Entrypoint.Output, name), texture.EncodeToPNG());
        RenderTexture.active = null; camera.targetTexture = null; DestroyImmediate(texture); DestroyImmediate(rt);
    }
    void TestOcclusion()
    {
        Set("showAirWall", false); Set("showZoneVisuals", false); Call("RenderAirWalls"); Call("RenderZoneVisuals");
        camera.orthographic = true; camera.orthographicSize = 3f;
        camera.transform.position = Vector3.zero; camera.transform.rotation = Quaternion.identity;
        var target = Fixture<BoxCollider>("OcclusionTarget", new Vector3(0f, 0f, 12f)); target.size = new Vector3(4f, 4f, 2f);
        var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
        wall.name = "OpaqueOccluder"; wall.transform.position = new Vector3(0f, 0f, 6f); wall.transform.localScale = new Vector3(10f, 10f, 1f);
        var wallMaterial = new Material(Shader.Find("Hidden/Internal-Colored")); wallMaterial.color = Color.black;
        wallMaterial.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.One);
        wallMaterial.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.Zero);
        wallMaterial.SetInt("_ZWrite", 1);
        wallMaterial.SetInt("_ZTest", (int)UnityEngine.Rendering.CompareFunction.LessEqual);
        wallMaterial.renderQueue = 2000;
        wall.GetComponent<Renderer>().sharedMaterial = wallMaterial;
        for (int mode = 0; mode < 3; mode++)
        {
            Set("showAirWall", false); Call("RenderAirWalls"); Mode(mode); Set("showAirWall", true);
            Call("AddHitboxEntry", Entries("airWallEntries"), Entries("airWallVisuals"), target, new Color(1f, 0f, 1f, 0.33f));
            wall.SetActive(false);
            int visible = Capture(-1);
            Check(leftPixels > 100 && rightPixels > 100, "mode " + mode + " unobstructed target visible on both halves");
            if (mode != 0) Check(diagonalPixels > 0, "mode " + mode + " box face diagonal is rendered");
            wall.SetActive(true); wall.transform.position = new Vector3(-2.5f, 0f, 6f); wall.transform.localScale = new Vector3(5f, 10f, 1f);
            int partial = Capture(mode == 1 ? 3 : -1);
            Check(leftPixels == 0 && rightPixels > 100 && partial > 0 && partial < visible * 0.7f,
                "mode " + mode + " wall hides only covered pixels; exposed half remains visible");
            wall.transform.position = new Vector3(0f, 0f, 6f); wall.transform.localScale = new Vector3(10f, 10f, 1f);
            Check(Capture(-1) == 0, "mode " + mode + " fully occluded target is invisible");
            Check(!GL.wireframe, "mode " + mode + " wireframe state restored after rendering");
        }
        Set("showAirWall", false); Call("RenderAirWalls");
        DestroyImmediate(wall); DestroyImmediate(wallMaterial); DestroyImmediate(target.gameObject);
    }
    T Fixture<T>(string name, Vector3 position) where T : Collider
    {
        var root = new GameObject(name); fixtures.Add(root); root.transform.position = position; return root.AddComponent<T>();
    }
    int Capture(int mode)
    {
        var rt = new RenderTexture(960, 640, 24); camera.targetTexture = rt; camera.Render(); RenderTexture.active = rt;
        var texture = new Texture2D(960, 640, TextureFormat.RGB24, false); texture.ReadPixels(new Rect(0, 0, 960, 640), 0, 0); texture.Apply();
        int count = 0;
        leftPixels = rightPixels = diagonalPixels = 0;
        Color32[] image = texture.GetPixels32();
        for (int i = 0; i < image.Length; i++)
        {
            Color32 pixel = image[i];
            if (pixel.r <= 10 && pixel.g <= 10 && pixel.b <= 10) continue;
            count++;
            if (i % 960 < 478) leftPixels++;
            if (i % 960 > 481) rightPixels++;
        }
        Vector3 diagonal = camera.WorldToScreenPoint(new Vector3(-1f, -1f, 11f));
        int dx = Mathf.RoundToInt(diagonal.x), dy = Mathf.RoundToInt(diagonal.y);
        if (dx > 1 && dx < 958 && dy > 1 && dy < 638)
            for (int y = dy - 1; y <= dy + 1; y++)
                for (int x = dx - 1; x <= dx + 1; x++)
                {
                    Color32 pixel = image[y * 960 + x];
                    if (pixel.r > 10 || pixel.g > 10 || pixel.b > 10) diagonalPixels++;
                }
        if (mode >= 0) File.WriteAllBytes(Path.Combine(Doorstop.Entrypoint.Output, "mode-" + mode + ".png"), texture.EncodeToPNG());
        RenderTexture.active = null; camera.targetTexture = null; DestroyImmediate(texture); DestroyImmediate(rt);
        return count;
    }
}
