using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using HumanAPI;
using Multiplayer;
using UnityEngine;
using YxModDll.Mod;
using YxModDll.Patches;

// Compile the production ray controller and checkpoint patches against small engine doubles.
// This exercises input/state transitions and real Harmony patches, not Unity physics/rendering.
public static class ObjectControlTests
{
    private static int checks;
    private static readonly MethodInfo Tick = typeof(UI_CaiDan).GetMethod("UpdateWuPinKongZhi", BindingFlags.NonPublic | BindingFlags.Static);
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
        checks++;
    }
    private static void Frame() { Tick.Invoke(null, null); Input.scroll = 0f; }
    private static void Reset()
    {
        UI_CaiDan.ReleaseControlledItem();
        UI_CaiDan.WuPinKongZhi = true;
        NetGame.isServer = true; NetGame.isLocal = false;
        Game.currentLevel = new Level();
        Human.Localplayer = new GameObject("Player").AddComponent<Human>();
        Camera.main = new GameObject("Camera").AddComponent<Camera>();
        UI_Main.ShowShuBiao = NetChat.typing = MiniMap.IsWorldMapOpen = FreeRoamCam.allowFreeRoam = Cursor.visible = false;
        Input.right = Input.j = true; Input.scroll = 0;
        Physics.hits = new RaycastHit[0];
    }
    private static Rigidbody Item(float z)
    {
        var body = new GameObject("Crate").AddComponent<Rigidbody>();
        body.position = new Vector3(2, 0, z);
        var child = new GameObject("ColliderChild"); child.parent = body.gameObject;
        var collider = child.AddComponent<Collider>();
        Physics.hits = new[] { new RaycastHit { collider = collider, distance = z, point = new Vector3(0, 0, z) } };
        return body;
    }
    private static void RayTests()
    {
        Reset();
        Rigidbody body = Item(10);
        var self = Human.Localplayer.gameObject.AddComponent<Collider>();
        Physics.hits = Physics.hits.Concat(new[] { new RaycastHit { collider = self, distance = 1 } }).ToArray();
        Frame();
        Check(UI_CaiDan.selectedObject == body.gameObject, "Child collider must select its attached parent rigidbody and skip self");
        Check(body.position.x == 2 && body.position.z == 10, "Initial pickup must preserve hit-to-pivot offset");
        Check(Camera.main.viewport.x == .5f && Camera.main.viewport.y == .5f, "Aim must use screen center");
        Input.scroll = 1; Frame();
        Check(body.position.z == 15, "Positive wheel must push selected body farther");
        Input.scroll = -2; Frame();
        Check(body.position.z == 5, "Negative wheel must pull selected body closer");
        Input.j = false; Input.scroll = 1; Frame();
        Check(body.position.z == 5 && UI_CaiDan.controlDistance == 10, "Releasing J must pause motion while retaining selection");
        Input.j = true; Frame();
        Check(body.position.z == 10 && body.wakeCount > 0, "J must resume motion and wake a sleeping body");
        Check(!body.isKinematic, "Controlling a body must not change its kinematic state");
        var line = UI_CaiDan.controlLineObject;
        var material = line.GetComponent<LineRenderer>().sharedMaterial;
        Input.right = false; Frame();
        Check(UI_CaiDan.selectedObject == null && !UI_CaiDan.hasSelectedObject, "Releasing right mouse must clear selection");
        Check(line.destroyed && material.destroyed, "Release must destroy line and material");

        Reset(); body = Item(12);
        var wall = new GameObject("Wall").AddComponent<Collider>();
        Physics.hits = Physics.hits.Concat(new[] { new RaycastHit { collider = wall, distance = 3 } }).ToArray();
        Frame();
        Check(UI_CaiDan.selectedObject == null, "A closer wall must block picking through it");
        Check(Physics.lastQuery == QueryTriggerInteraction.Ignore, "Trigger volumes must not block item targeting");
        Reset(); body = Item(8); body.isKinematic = true; Frame();
        Check(UI_CaiDan.selectedObject == null, "Map-controlled kinematic bodies must not be moved");

        Action[] invalidStates = {
            () => UI_CaiDan.WuPinKongZhi = false, () => NetGame.isServer = false,
            () => Game.currentLevel = null, () => Human.Localplayer = null, () => Camera.main = null,
            () => NetChat.typing = true, () => UI_Main.ShowShuBiao = true, () => Cursor.visible = true,
            () => MiniMap.IsWorldMapOpen = true, () => FreeRoamCam.allowFreeRoam = true
        };
        foreach (var invalidate in invalidStates)
        {
            Reset(); body = Item(7); Frame();
            Check(UI_CaiDan.selectedObject != null, "Setup must acquire an item");
            invalidate(); Frame();
            Check(UI_CaiDan.selectedObject == null && UI_CaiDan.controlLineObject == null, "Invalid input/scene state must release control");
        }
        Reset(); Item(25); Frame(); Input.right = false; Frame();
        Input.right = true; Item(6); Frame();
        Check(UI_CaiDan.controlDistance == 6, "A new selection must reset distance to the new hit");
        Check(UI_CaiDan.AdjustItemControlDistance(1, -1000) == 1, "Near clamp");
        Check(UI_CaiDan.AdjustItemControlDistance(200, 1000) == 200, "Far clamp");
        Check(UI_CaiDan.AdjustItemControlDistance(1, 1) > 1 && UI_CaiDan.AdjustItemControlDistance(200, -1) < 200, "Both distance limits must remain reversible");
        Reset(); NetGame.isServer = false; NetGame.isLocal = true; body = Item(9); Frame();
        Check(UI_CaiDan.selectedObject == body.gameObject, "Local single-player must support ray control");
        UI_CaiDan.ReleaseControlledItem();
    }
    private static void CheckpointTests()
    {
        Harmony.CreateAndPatchAll(typeof(Patcher_Checkpoint), "yxmod.object-control.tests");
        Harmony.CreateAndPatchAll(typeof(Patcher_CheckpointSave), "yxmod.object-control.tests");
        var checkpoint = new GameObject("Checkpoint").AddComponent<Checkpoint>(); checkpoint.number = 2;
        var player = Human.Localplayer.gameObject.AddComponent<Collider>(); player.gameObject.tag = "Player";
        var game = new Game(); Dependencies.game = game;
        UI_GongNeng.cundangdian_KaiGuan = false;
        checkpoint.OnTriggerEnter(player);
        Check(game.saves == 0, "Disabled collider checkpoint must not save");
        game.EnterCheckpoint(3, 0);
        Check(game.saves == 0, "Disabled signal/delivery path must also be blocked at Game.EnterCheckpoint");
        UI_GongNeng.cundangdian_KaiGuan = true;
        game.EnterCheckpoint(3, 0);
        Check(game.saves == 1, "Re-enabling must restore the central save path");
        checkpoint.OnTriggerEnter(player);
        Check(game.saves == 2, "Enabled collider checkpoint must save exactly once");
        checkpoint.active = false; checkpoint.OnTriggerEnter(player);
        Check(game.saves == 2, "Inactive checkpoint must not save");
    }
    public static int Main(string[] args)
    {
        string libraries = Path.Combine(Path.GetFullPath(args[0]), "YxModDll", "bin", "Release");
        AppDomain.CurrentDomain.AssemblyResolve += (sender, e) => {
            string path = Path.Combine(libraries, new AssemblyName(e.Name).Name + ".dll");
            return File.Exists(path) ? Assembly.LoadFrom(path) : null;
        };
        try
        {
            RayTests(); CheckpointTests();
            Console.WriteLine("PASS: " + checks + " object-control/checkpoint checks (engine doubles; real Harmony)");
            return 0;
        }
        catch (Exception e) { Console.WriteLine(e); return 1; }
    }
}

namespace UnityEngine
{
    public class Object { public bool destroyed; public static void Destroy(Object obj) { if (obj != null) obj.destroyed = true; } }
    public class Component : Object
    {
        public GameObject gameObject; public Transform transform { get { return gameObject.transform; } }
        public string name { get { return gameObject.name; } }
        public string tag { get { return gameObject.tag; } }
        public T GetComponentInParent<T>() where T : Component { return gameObject.GetComponentInParent<T>(); }
    }
    public class MonoBehaviour : Component { public bool enabled = true; }
    public class Transform { public Vector3 position; }
    public class GameObject : Object
    {
        public string name, tag; public bool activeInHierarchy = true; public GameObject parent;
        public Transform transform = new Transform(); private System.Collections.Generic.List<Component> components = new System.Collections.Generic.List<Component>();
        public GameObject(string name) { this.name = name; }
        public T AddComponent<T>() where T : Component, new() { var value = new T { gameObject = this }; components.Add(value); return value; }
        public T GetComponent<T>() where T : Component { return components.OfType<T>().FirstOrDefault(); }
        public T GetComponentInParent<T>() where T : Component { return GetComponent<T>() ?? (parent == null ? null : parent.GetComponentInParent<T>()); }
    }
    public struct Vector3
    {
        public float x,y,z; public Vector3(float x,float y,float z) { this.x=x; this.y=y; this.z=z; }
        public static Vector3 zero { get { return new Vector3(); } }
        public static Vector3 operator +(Vector3 a,Vector3 b) { return new Vector3(a.x+b.x,a.y+b.y,a.z+b.z); }
        public static Vector3 operator -(Vector3 a,Vector3 b) { return new Vector3(a.x-b.x,a.y-b.y,a.z-b.z); }
        public static Vector3 operator *(Vector3 a,float b) { return new Vector3(a.x*b,a.y*b,a.z*b); }
    }
    public struct Ray { private Vector3 origin,direction; public Ray(Vector3 a,Vector3 b) { origin=a; direction=b; } public Vector3 GetPoint(float distance) { return origin+direction*distance; } }
    public class Camera : Component { public static Camera main; public Vector3 viewport; public Ray ViewportPointToRay(Vector3 value) { viewport=value; return new Ray(Vector3.zero,new Vector3(0,0,1)); } }
    public class Collider : Component { public Rigidbody attachedRigidbody { get { return GetComponentInParent<Rigidbody>(); } } }
    public struct RaycastHit { public Collider collider; public float distance; public Vector3 point; public Rigidbody rigidbody { get { return collider.attachedRigidbody; } } }
    public enum QueryTriggerInteraction { Ignore }
    public static class Physics { public static RaycastHit[] hits; public static QueryTriggerInteraction lastQuery; public static RaycastHit[] RaycastAll(Ray ray,float distance,int mask,QueryTriggerInteraction query) { lastQuery=query; return hits; } }
    public class Rigidbody : Component { public bool isKinematic; public Vector3 velocity,angularVelocity; public int wakeCount; public Vector3 position { get { return transform.position; } set { transform.position=value; } } public void WakeUp() { wakeCount++; } }
    public class Shader : Object { public static Shader Find(string name) { return new Shader(); } }
    public class Material : Object { public Color color; public Material(Shader shader) {} }
    public struct Color { public static Color yellow { get { return new Color(); } } }
    public class LineRenderer : Component { public Material sharedMaterial; public Color startColor,endColor; public float startWidth,endWidth; public int positionCount; public bool useWorldSpace,loop; public void SetPosition(int index,Vector3 point) {} }
    public enum KeyCode { J }
    public static class Input { public static bool right,j; public static float scroll; public static bool GetMouseButton(int button) { return right; } public static bool GetKey(KeyCode key) { return j; } public static float GetAxis(string axis) { return scroll; } }
    public static class Cursor { public static bool visible; }
    public static class Debug { public static void LogWarning(object value) {} }
}
namespace Multiplayer { public class NetGame { public static bool isServer,isLocal; public static NetGame instance; public object local; } }
namespace HumanAPI
{
    public class Level {}
    public class LevelObject : MonoBehaviour { public bool active { get; set; } = true; }
    public interface IGame { void EnterCheckpoint(int number,int subObjective); }
    public class Checkpoint : LevelObject
    {
        public int number,subObjective;
        [MethodImpl(MethodImplOptions.NoInlining)] public void OnTriggerEnter(Collider other) { Dependencies.game.EnterCheckpoint(number,subObjective); }
    }
}
public class Human : UnityEngine.Component { public static Human Localplayer; public Ragdoll ragdoll; public Rigidbody[] rigidbodies = new Rigidbody[0]; public Player player; }
public class Ragdoll { public UnityEngine.Component partRightHand; }
public class Player { public Host host; }
public class Host { public string name; }
public class Game : IGame { public static Level currentLevel; public static Game instance = new Game(); public int currentCheckpointNumber,saves; [MethodImpl(MethodImplOptions.NoInlining)] public void EnterCheckpoint(int number,int subObjective) { saves++; } }
public static class Dependencies { public static IGame game; public static T Get<T>() where T : class { return game as T; } }
public static class NetChat { public static bool typing; }
public static class FreeRoamCam { public static bool allowFreeRoam; }
namespace YxModDll.Mod
{
    public static class UI_GongNeng { public static bool cundangdian_KaiGuan,guoguantishi_KaiGuan; }
    public static class UI_Main { public static bool ShowShuBiao; }
    public static class MiniMap { public static bool IsWorldMapOpen; }
    public static class SessionMapPoints { public static bool IsTeleporting(Human human) { return false; } }
    public static class Chat { public static void TiShi(params object[] values) {} }
    public static class UI_HuanTu { public static void OnCheckpointTriggeredForAutoMapChange(Checkpoint cp,Human human) {} }
    public static class UI { public enum Tip { ItemControl } public static void CreatAnNiu_AnXia(string text,ref bool value,bool center,Action callback,Tip tip) {} }
}
