using System;
using System.Collections;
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
            Product = Assembly.LoadFrom(Path.Combine(runtime, "ObjectListTarget.dll"));
            bool started = false;
            SceneManager.sceneLoaded += (a, b) => {
                if (started) return;
                started = true;
                new GameObject("ObjectListProbe").AddComponent<ObjectListProbe>();
            };
        }
    }
}

public sealed class ObjectListProbe : MonoBehaviour
{
    const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
    Type target, main, ui;
    Human player;
    Level level;
    bool draw;
    int checks;
    int guiCalls, repaints;
    Exception guiError;
    object Call(string name, params object[] args) => target.GetMethod(name, All).Invoke(null, args);
    object Get(string name) => target.GetField(name, All).GetValue(null);
    void Set(string name, object value) => target.GetField(name, All).SetValue(null, value);
    IList Entries => (IList)Get("movableObjects");
    IList Visible => (IList)Get("visibleThumbnails");
    object Field(object entry, string name) => entry.GetType().GetField(name).GetValue(entry);
    void Put(object entry, string name, object value) => entry.GetType().GetField(name).SetValue(entry, value);
    object Entry(Rigidbody body) => Entries.Cast<object>().Single(entry => (Rigidbody)Field(entry, "rb") == body);
    static void Log(string text) => File.AppendAllText(Path.Combine(Doorstop.Entrypoint.Output, "results.txt"), text + "\n");
    void Check(bool value, string message) { if (!value) throw new Exception(message); checks++; Log("PASS " + message); }
    void Open(bool value) => main.GetField("ShowWuTiUI", All).SetValue(null, value);
    Rigidbody Body(string name, Vector3 offset, bool rendered = false)
    {
        var obj = rendered ? GameObject.CreatePrimitive(PrimitiveType.Cube) : new GameObject();
        obj.name = name;
        obj.transform.position = player.transform.position + offset;
        var rb = obj.AddComponent<Rigidbody>(); rb.useGravity = false;
        level.chains.Add(new[] { rb });
        return rb;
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
        if (target != null) Call("OnLevelChanged");
        yield return null;
        if (!failed) Log("DONE " + checks + " checks; Unity=" + Application.unityVersion);
        Application.Quit();
    }

    IEnumerator Run()
    {
        foreach (MonoBehaviour other in FindObjectsOfType<MonoBehaviour>()) if (other != this) other.enabled = false;
        foreach (Camera old in FindObjectsOfType<Camera>()) old.enabled = false;
        foreach (Renderer old in FindObjectsOfType<Renderer>()) old.enabled = false;
        target = Doorstop.Entrypoint.Product.GetType("YxModDll.Mod.UI_WuTi", true);
        main = Doorstop.Entrypoint.Product.GetType("YxModDll.Mod.UI_Main", true);
        ui = Doorstop.Entrypoint.Product.GetType("YxModDll.Mod.UI", true);
        typeof(I2.Loc.LocalizationManager).GetField("_CurrentLanguage", All).SetValue(null, "Chinese");
        var humanObj = new GameObject("LocalFixture"); humanObj.SetActive(false);
        player = humanObj.AddComponent<Human>();
        player.player = humanObj.AddComponent<NetPlayer>(); player.player.isLocalPlayer = true;
        typeof(Human).GetField("localPlayer", All).SetValue(null, player);
        player.transform.position = new Vector3(1000f, 100f, -500f);
        var levelObj = new GameObject("LevelFixture"); levelObj.SetActive(false);
        level = levelObj.AddComponent<Level>(); level.chains = new System.Collections.Generic.List<Rigidbody[]>();
        Game.currentLevel = level;
        Call("OnLevelChanged");
        var near = Body("Near", new Vector3(10f, 0f, 0f), true);
        var edge = Body("Boundary", new Vector3(300f, 0f, 0f));
        var far = Body("Outside", new Vector3(300.1f, 0f, 0f));
        Body("Above", new Vector3(0f, 301f, 0f));
        var kinematic = Body("Kinematic", Vector3.zero); kinematic.isKinematic = true;
        Body("Head", Vector3.zero);
        level.chains.Add(new[] { near }); level.chains.Add(null); level.chains.Add(new Rigidbody[0]);
        Call("RefreshMovableObjects");
        Log("RANGE count=" + Entries.Count + "; player=" + Human.Localplayer.transform.position + "; items=" + string.Join(",", Entries.Cast<object>().Select(x => Field(x, "name") + ":" + Field(x, "distanceToPlayer")).ToArray()));
        Check(Entries.Count == 2, "300m boundary included; outside/vertical/kinematic/body parts/duplicates excluded");
        Check((Rigidbody)Field(Entries[0], "rb") == near && (Rigidbody)Field(Entries[1], "rb") == edge, "nearest first around actual player position");
        Check(Get("thumbnailCamera") == null && Entries.Cast<object>().All(x => Field(x, "thumbnail") == null), "refresh performs no thumbnail rendering");
        object nearInfo = Entry(near);
        var cached = new Texture2D(2, 2); Put(nearInfo, "thumbnail", cached); Put(nearInfo, "thumbnailAttempted", true);
        Call("RefreshMovableObjects");
        Check(ReferenceEquals(Entry(near), nearInfo) && (Texture2D)Field(nearInfo, "thumbnail") == cached, "refresh reuses object metadata and existing thumbnail");
        Vector3 initial = (Vector3)Field(nearInfo, "initialPosition");
        near.transform.position += Vector3.right * 500f;
        far.transform.position = player.transform.position + Vector3.right * 20f;
        Call("RefreshMovableObjects");
        Check(Entries.Count == 2 && (Rigidbody)Field(Entries[0], "rb") == far, "moving objects leave and enter the nearby list");
        Check(Field(nearInfo, "thumbnail") == null, "leaving range releases thumbnail reference");
        yield return null;
        Check(cached == null, "leaving range destroys cached texture");
        near.transform.position = initial + Vector3.right;
        Call("RefreshMovableObjects");
        Check(ReferenceEquals(Entry(near), nearInfo) && (Vector3)Field(nearInfo, "initialPosition") == initial, "returning object retains original restore position");
        Call("RestoreObjectToOriginal", nearInfo);
        Check(near.transform.position == initial, "restore action still works after leaving and returning");
        UnityEngine.Object.DestroyImmediate(edge.gameObject);
        Call("RefreshMovableObjects");
        Check(Entries.Count == 2 && ((IDictionary)Get("objectsByBody")).Count == 2, "destroyed objects are removed from list and lookup");

        Open(true); Set("wasOpen", true); Set("nextRefreshTime", float.PositiveInfinity);
        Visible.Add(nearInfo); Visible.Add(Entry(far));
        Call("Update");
        Check((Texture2D)Field(nearInfo, "thumbnail") != null && !(bool)Field(Entry(far), "thumbnailAttempted"), "one Update renders at most one queued thumbnail in real Unity");
        Call("Update");
        Check((bool)Field(Entry(far), "thumbnailAttempted") && Field(Entry(far), "thumbnail") == null, "rendererless objects are attempted once");
        var firstTexture = (Texture2D)Field(nearInfo, "thumbnail");
        Call("Update");
        Check((Texture2D)Field(nearInfo, "thumbnail") == firstTexture, "completed previews are cached across frames");
        near.transform.position += Vector3.right * 500f;
        Call("Update"); Check(Entries.Count == 2, "range scans are throttled between refreshes");
        Set("nextRefreshTime", 0f); Call("Update");
        Check(Entries.Count == 1, "open list refresh removes newly distant object");
        Open(false); Call("Update");
        near.transform.position = initial;
        Call("Update"); Check(Entries.Count == 1 && Visible.Count == 0, "closed list skips scanning and thumbnail work");
        Open(true); Call("Update"); Check(Entries.Count == 2, "reopening refreshes the current player range immediately");

        Call("OnLevelChanged"); level.chains.Clear();
        for (int i = 0; i < 45; i++) Body("PageItem" + i, new Vector3(i * 3f, 0f, 10f), true);
        Call("RefreshMovableObjects"); Set("wasOpen", true); Set("nextRefreshTime", float.PositiveInfinity);
        draw = true;
        for (int i = 0; i < 8; i++) yield return null;
        Check(guiError == null, "production IMGUI list lays out and repaints without exceptions");
        Log("GUI calls=" + guiCalls + "; repaints=" + repaints + "; visible=" + Visible.Count + "; viewport=" + Get("listViewportHeight") + "; scroll=" + Get("wuti_scrollPosition"));
        Check(Visible.Count > 0 && Visible.Count < 20, "only rows inside the scroll viewport request thumbnails");
        Check(Visible.Cast<object>().All(x => Entries.IndexOf(x) < 20), "first page requests only its own objects");
        Set("objectPage", 1); Set("wuti_scrollPosition", Vector2.zero); Visible.Clear();
        for (int i = 0; i < 4; i++) yield return null;
        Check(Visible.Count > 0 && Visible.Cast<object>().All(x => Entries.IndexOf(x) >= 20 && Entries.IndexOf(x) < 40), "second page contains only its 20 objects");
        Set("wuti_scrollPosition", new Vector2(0f, 500f)); Visible.Clear();
        for (int i = 0; i < 3; i++) yield return null;
        Check(Visible.Count > 0 && Visible.Cast<object>().All(x => Entries.IndexOf(x) > 20), "scrolling requests new visible rows instead of offscreen first row");
        Set("objectPage", 2); Set("wuti_scrollPosition", Vector2.zero); Visible.Clear();
        for (int i = 0; i < 3; i++) yield return null;
        Check(guiError == null && Visible.Count > 0 && Visible.Cast<object>().All(x => Entries.IndexOf(x) >= 40), "partial last page lays out correctly");
        draw = false;
        Camera thumbnailCamera = (Camera)Get("thumbnailCamera");
        Call("OnLevelChanged");
        yield return null;
        Check(Entries.Count == 0 && ((IDictionary)Get("objectsByBody")).Count == 0 && thumbnailCamera == null, "level change releases entries, cache and preview camera");
        Game.currentLevel = level;
        typeof(Human).GetField("localPlayer", All).SetValue(null, null); Human.all.Clear();
        Call("RefreshMovableObjects");
        Check(Entries.Count == 0 && (bool)Get("needsManualRefresh"), "missing player waits instead of scanning around world origin");
    }

    void Update()
    {
        if (draw && guiError == null)
            try { Call("Update"); } catch (Exception error) { guiError = error; }
    }
    void OnGUI()
    {
        if (!draw || guiError != null) return;
        try
        {
            guiCalls++;
            if (Event.current.type == EventType.Repaint) repaints++;
            ui.GetMethod("EnsureStyles", All).Invoke(null, null);
            GUILayout.BeginArea(new Rect(0f, 0f, 700f, 450f));
            Call("DisplayObjectsList");
            GUILayout.EndArea();
        }
        catch (Exception error) { guiError = error; Log("GUI FAIL " + error); }
    }
}
