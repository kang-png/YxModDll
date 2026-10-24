using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using YxModDll.Mod;

static class CollisionRecoveryTests
{
    static int checks;
    static void Check(bool value, string name) { if (!value) throw new Exception(name); checks++; }
    static CollisionRecovery recovery;
    static readonly MethodInfo Update = typeof(CollisionRecovery).GetMethod("Update", BindingFlags.Instance | BindingFlags.NonPublic);
    static void Tick(float time) { Time.unscaledTime = time; Update.Invoke(recovery, null); }
    static Human Add(float x)
    {
        var h = new Human(); h.transform.position = new Vector3(x, 0, 0);
        h.rigidbodies = new[] { new Rigidbody { position = new Vector3(x, 1, 0) } };
        h.ragdoll.partHead.rigidbody = h.rigidbodies[0]; Human.all.Add(h); return h;
    }
    static void Begin()
    {
        Human.all.Clear(); Multiplayer.NetGame.instance = new Multiplayer.NetGame(); Game.instance = new Game(); Game.currentLevel = new HumanAPI.Level();
        Multiplayer.NetGame.isServer = true; Multiplayer.NetGame.isLocal = false; Multiplayer.NetGame.isClient = false;
        App.state = AppSate.ServerPlayLevel; CollisionRecovery.Enabled = true; ReplayRecorder.isPlaying = false;
        recovery = new CollisionRecovery(); Add(20); Add(30); Add(40); Tick(0); Tick(3);
    }
    public static void Main()
    {
        var gate = new CollisionRecoveryGate();
        Check(!gate.Observe(1, 1, 1, false), "single player is not a room pileup");
        Check(!gate.Observe(2, 4, 2, false), "half the room is not a majority");
        Check(!gate.Observe(3, 3, 2, false), "requires persistence");
        Check(!gate.Observe(3.5f, 3, 0, false), "transient collapse resets timer");
        Check(!gate.Observe(4, 3, 2, false), "timer restarts");
        Check(gate.Observe(5, 3, 2, false), "persistent majority triggers");
        Check(!gate.Observe(6, 3, 3, true), "invalid data also respects cooldown");
        Check(gate.Observe(20, 3, 0, true), "invalid data triggers at cooldown end");
        gate.Reset(); Check(gate.Observe(1, 1, 0, true), "new level resets timing");

        Begin(); Tick(4); Check(Game.instance.respawns == 0, "normal players unaffected");
        foreach (var h in Human.all) h.rigidbodies[0].position = new Vector3(0, 1, 0);
        Tick(4.25f); Tick(4.5f); Tick(5.25f);
        Check(Game.instance.respawns == 0, "origin collapse waits a full second");
        Tick(5.5f); Check(Game.instance.respawns == 3, "persistent majority requests all-body rebuild");
        Human.all[0].rigidbodies[0].velocity = new Vector3(float.NaN, 0, 0); Tick(6);
        Check(Game.instance.respawns == 3, "automatic rebuild respects cooldown");
        Begin(); Human.all[0].rigidbodies[0].velocity = new Vector3(float.PositiveInfinity, 0, 0); Tick(3.25f);
        Check(Game.instance.respawns == 3, "invalid physics requests full rebuild");
        Begin(); Multiplayer.NetGame.isClient = true; Tick(4);
        Check(Game.instance.respawns == 0, "client cannot automatically rebuild room");
        Begin(); App.state = AppSate.ServerLoadLevel; Human.all[0].rigidbodies[0].velocity = new Vector3(float.NaN, 0, 0); Tick(4);
        Check(Game.instance.respawns == 0, "loading ignored");
        Begin(); CollisionRecovery.Enabled = false; Human.all[0].rigidbodies[0].velocity = new Vector3(float.NaN, 0, 0); Tick(4);
        Check(Game.instance.respawns == 0, "automatic toggle honored");
        Begin(); ReplayRecorder.isPlaying = true; Human.all[0].rigidbodies[0].velocity = new Vector3(float.NaN, 0, 0); Tick(4);
        Check(Game.instance.respawns == 0, "replay ignored");
        Begin(); recovery.Respawn(Human.all[1]);
        Check(Game.instance.respawns == 1 && PlayerBodyRebuilder.Targets[0] == Human.all[1].player, "individual rebuild routed to selected player");
        Begin(); CollisionRecovery.Enabled = false; recovery.RespawnAll();
        Check(Game.instance.respawns == 3, "manual rebuild independent of auto toggle");
        Begin(); recovery.Respawn(null); Check(Game.instance.respawns == 0, "null target cannot rebuild all");
        Begin(); Multiplayer.NetGame.isClient = true; recovery.RespawnAll(); Check(Game.instance.respawns == 0, "client all-body action denied");
        recovery.Respawn(Human.all[0]); Check(Game.instance.respawns == 1, "client can request own physical rebuild");
        Human.all[1].player.isLocalPlayer = false; recovery.Respawn(Human.all[1]);
        Check(Game.instance.respawns == 1, "client cannot rebuild remote player");
        Console.WriteLine("PASS: " + checks + " detection and request-routing checks (simulated API; physical destruction tested in game)");
    }
}

namespace UnityEngine
{
    public class MonoBehaviour { }
    public struct Vector3
    {
        public float x,y,z;
        public Vector3(float x,float y,float z) { this.x=x;this.y=y;this.z=z; }
        public float sqrMagnitude { get { return x*x+y*y+z*z; } }
        public static Vector3 zero { get { return new Vector3(); } }
        public static Vector3 left { get { return new Vector3(-1,0,0); } }
        public static Vector3 back { get { return new Vector3(0,0,-1); } }
        public static Vector3 operator +(Vector3 a,Vector3 b) { return new Vector3(a.x+b.x,a.y+b.y,a.z+b.z); }
        public static Vector3 operator -(Vector3 a,Vector3 b) { return new Vector3(a.x-b.x,a.y-b.y,a.z-b.z); }
        public static Vector3 operator *(Vector3 a,float b) { return new Vector3(a.x*b,a.y*b,a.z*b); }
    }
    public struct Quaternion
    {
        public float x,y,z,w;
        public static Quaternion identity { get { return new Quaternion { w=1 }; } }
        public static Quaternion Inverse(Quaternion a) { return a; }
        public static Quaternion operator *(Quaternion a,Quaternion b) { return a; }
    }
    public class Transform
    {
        public Vector3 position; public Quaternion rotation = Quaternion.identity;
        public Vector3 TransformPoint(Vector3 p) { return position+p; }
        public Vector3 InverseTransformPoint(Vector3 p) { return p-position; }
    }
    public class Rigidbody { public Vector3 position,velocity,angularVelocity; public Quaternion rotation = Quaternion.identity; public bool isKinematic; }
    public static class PlayerPrefs { public static int GetInt(string key,int fallback) { return fallback; } }
    public static class Time { public static float unscaledTime; }
    public static class Debug { public static void LogError(string text) { throw new Exception(text); } public static void LogWarning(string text) { } }
}
namespace HumanAPI { public class Level { } }
namespace Multiplayer { public class NetGame { public static NetGame instance; public static bool isClient,isServer,isLocal; } public class NetPlayer { public bool isLocalPlayer = true; } }
public enum HumanState { Idle,Dead,Spawning }
public enum AppSate { PlayLevel,ServerPlayLevel,ServerLoadLevel }
public static class App { public static AppSate state; }
public static class ReplayRecorder { public static bool isPlaying; }
public class Part { public Rigidbody rigidbody; }
public class Ragdoll { public Part partHead = new Part(); }
public class Controls { public bool leftGrab,rightGrab; }
public class Human
{
    public static List<Human> all = new List<Human>();
    public Multiplayer.NetPlayer player = new Multiplayer.NetPlayer(); public object gameObject = new object(); public Transform transform = new Transform();
    public Ragdoll ragdoll = new Ragdoll(); public Rigidbody[] rigidbodies; public HumanState state;
    public Controls controls = new Controls(); public float unconsciousTime,wakeUpTime; public int releases;
    private Vector3[] velocities = new Vector3[1];
    public void ReleaseGrab(float time) { releases++; }
}
public static class GrabManager { public static void Release(object o) { } }
public class Game
{
    public static Game instance; public static HumanAPI.Level currentLevel; public int respawns;
    public List<Vector3> offsets = new List<Vector3>();
    public void Respawn(Human human,Vector3 offset) { respawns++; offsets.Add(offset); }
}

namespace YxModDll.Mod { internal static class PlayerBodyRebuilder {
    internal static Multiplayer.NetPlayer[] Targets;
    internal static int Rebuild(Multiplayer.NetPlayer[] targets) { Targets = targets; Game.instance.respawns += targets.Length; return targets.Length; }
} }
