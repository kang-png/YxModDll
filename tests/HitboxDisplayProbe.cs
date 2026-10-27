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
    int leftPixels, rightPixels, diagonalPixels;
    static void Log(string s) => File.AppendAllText(Path.Combine(Doorstop.Entrypoint.Output, "results.txt"), s + "\n");
    void Check(bool value, string message) { if (!value) throw new Exception(message); checks++; Log("PASS " + message); }
    object Call(string name, params object[] args) => feature.GetMethods(All).Single(method => method.Name == name && method.GetParameters().Length == args.Length).Invoke(manager, args);
    void Set(string name, object value) => feature.GetField(name, All).SetValue(manager, value);
    IList Entries(string name) => (IList)feature.GetField(name, All).GetValue(manager);
    int FillCount() => Entries("airWallVisuals").Count + Entries("checkpointVisuals").Count + Entries("loadingZoneVisuals").Count + Entries("deathZoneVisuals").Count;
    void Mode(int mode) => Set("hitboxDisplayMode", Enum.ToObject(feature.GetNestedType("HitboxDisplayMode"), mode));
    IEnumerator Start()
    {
        Application.runInBackground = true;
        yield return null;
        try { Run(); Log("DONE " + checks + " checks"); }
        catch (Exception error) { Log("FAIL " + error); }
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
        var box = Fixture<BoxCollider>("Box", new Vector3(-3f, 0f, 8f)); box.center = new Vector3(0.25f, 0.2f, 0f); box.size = Vector3.one * 2f;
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

        int[] pixels = new int[3];
        for (int mode = 0; mode < 3; mode++)
        {
            Mode(mode); Call("RenderAirWalls"); Call("RenderZoneVisuals");
            Check(Entries("airWallEntries").Count == 4, "mode " + mode + " local range and trigger exclusions");
            Check(Entries("zoneEntries").Count == 3, "mode " + mode + " nearby checkpoint/exit/death and checkpoint zero excluded");
            Check(FillCount() == (mode == 1 ? 0 : 7), "mode " + mode + " creates only requested fill objects");
            Check(Resources.FindObjectsOfTypeAll<Collider>().All(collider => collider.gameObject.name != "Visual" || !collider.enabled), "visuals cannot affect physics");
            pixels[mode] = Capture(mode);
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
        TestOcclusion();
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
        Call("DisposeHitboxDisplay");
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
        var root = new GameObject(name); root.transform.position = position; return root.AddComponent<T>();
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
