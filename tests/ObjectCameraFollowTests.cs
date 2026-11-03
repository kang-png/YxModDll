using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using HumanAPI;
using Multiplayer;
using UnityEngine;
using YxModDll.Mod;
using YxModDll.Mod.Features;
using YxModDll.Patches;

// Run the production controller and both camera Harmony patches against engine doubles.
// Unity rendering, collision resolution and live network replication remain game checks.
public static class ObjectCameraFollowTests
{
    private static int checks;
    private static Human player;
    private static CameraController3 view;
    private static void Check(bool ok, string message)
    {
        if (!ok) throw new Exception(message);
        checks++;
    }
    private static bool Near(Vector3 a, Vector3 b) => (a - b).magnitude < .0001f;
    private static void InstallPatches()
    {
        Harmony.CreateAndPatchAll(typeof(Patcher_CameraController3), "yxmod.camera-follow.tests");
        Harmony.CreateAndPatchAll(typeof(ObjectCameraFollowPatches), "yxmod.camera-follow.tests");
    }
    private static void Reset(bool cameraChild = true)
    {
        ObjectCameraFollow.StopFollow();
        NetGame.isServer = true; NetGame.isLocal = false;
        Game.currentLevel = new Level();
        NetChat.typing = Shell.visible = UI_Main.ShowShuBiao = Cursor.visible = false;
        MiniMap.IsWorldMapOpen = HotKeyEditor.BlockGameplayInput = ReplayMenu.BlockGameplayInput = false;
        FreeRoamCam.allowFreeRoam = UI_CaiDan.hasSelectedObject = HotKey.pressed = false;
        UI_CaiDan.closeCount = 0; Input.control = false; Time.fixedDeltaTime = .02f;
        ViewModeController.front = false; Physics.hits = new RaycastHit[0];
        MenuSystem.instance = new MenuSystem { state = MenuSystemState.Inactive };
        player = new GameObject("Local").AddComponent<Human>();
        Human.Localplayer = player;
        player.controls = player.gameObject.AddComponent<HumanControls>();
        player.ragdoll = new Ragdoll();
        view = new GameObject("CameraRig").AddComponent<CameraController3>();
        view.human = player;
        view.gameCam = (cameraChild ? new GameObject("Camera") : view.gameObject).AddComponent<Camera>();
        if (cameraChild) view.gameCam.transform.parent = view.transform;
        view.gameCam.transform.localPosition = new Vector3(.2f, .3f, .4f);
        view.gameCam.transform.localRotation = Quaternion.Euler(0, 12, 0);
        player.player = new NetPlayer { cameraController = view, host = new NetHost() };
    }
    private static Rigidbody Body(string name = "Crate")
    {
        var result = new GameObject(name).AddComponent<Rigidbody>();
        result.position = new Vector3(10, 2, 15);
        result.useGravity = true; result.detectCollisions = false;
        return result;
    }
    private static Collider ChildCollider(Rigidbody target)
    {
        var child = new GameObject("Child"); child.transform.parent = target.transform;
        return child.AddComponent<Collider>();
    }
    private static void InputFrame(HumanControls controls, float forward = 1, float right = 0,
        float pitch = 13, float yaw = 0, bool jump = false)
    {
        controls.HandleInput(forward, right, pitch, yaw, 1, 1, jump, true, true, true);
    }
    private static void TargetTests()
    {
        Reset(); var target = Body();
        var self = player.gameObject.AddComponent<Collider>();
        Physics.hits = new[] {
            new RaycastHit { collider = ChildCollider(target), distance = 10 },
            new RaycastHit { collider = self, distance = 1 }
        };
        Check(ObjectCameraFollow.FindTarget(player) == target, "Ray must skip self and resolve child collider rigidbody");
        Check(Near(view.gameCam.viewport, new Vector3(.5f, .5f, 0)), "Optional shortcut must target the screen center");
        Check(Physics.query == QueryTriggerInteraction.Ignore && Physics.range == 100, "Targeting ignores triggers and caps range");
        var wall = new GameObject("Wall").AddComponent<Collider>();
        Physics.hits = Physics.hits.Concat(new[] { new RaycastHit { collider = wall, distance = 2 } }).ToArray();
        Check(ObjectCameraFollow.FindTarget(player) == null, "A wall must block a farther body");
        var grabbed = Body("Grabbed");
        player.ragdoll.partLeftHand = new HumanSegment { sensor = new CollisionSensor { grabObject = ChildCollider(grabbed).gameObject } };
        Check(ObjectCameraFollow.FindTarget(player) == grabbed, "A grabbed body takes priority over ray targets");
        grabbed.isKinematic = true;
        player.ragdoll.partRightHand = new HumanSegment { sensor = new CollisionSensor { grabObject = target.gameObject } };
        Check(ObjectCameraFollow.FindTarget(player) == target, "An eligible right-hand body can follow an ineligible left-hand body");
        Check(!ObjectCameraFollow.TryStartFollow(player, grabbed), "Kinematic mechanisms cannot be taken over");
        var other = new GameObject("OtherPlayer"); other.AddComponent<Human>();
        Check(!ObjectCameraFollow.TryStartFollow(player, other.AddComponent<Rigidbody>()), "Player rigidbodies cannot be taken over");
        UI_CaiDan.hasSelectedObject = true;
        ObjectCameraFollow.ToggleFromUI(target);
        Check(!ObjectCameraFollow.IsActive && UI_CaiDan.hasSelectedObject && !target.isKinematic,
            "Starting camera control must not clear or overwrite an existing ray selection");
        UI_CaiDan.hasSelectedObject = false; NetGame.isServer = false;
        ObjectCameraFollow.ToggleFromUI(target);
        Check(!ObjectCameraFollow.IsActive && !target.isKinematic, "Client UI cannot modify object physics");
        NetGame.isLocal = true;
        Check(ObjectCameraFollow.TryStartFollow(player, target), "Single-player supports independent camera control");
        ObjectCameraFollow.StopFollow();
    }
    private static void UiAndMovementTests()
    {
        Reset(); var target = Body(); var start = target.position;
        UI_Main.ShowShuBiao = Cursor.visible = true;
        ObjectCameraFollow.ToggleFromUI(target);
        Check(ObjectCameraFollow.IsActive && UI_CaiDan.closeCount == 1 && !UI_Main.ShowShuBiao,
            "One object-list click must take over the selected body and close the menu");
        Check(target.isKinematic && !target.useGravity && target.detectCollisions && player.releaseCount == 1,
            "Takeover releases grabs and saves/replaces physics state");
        Check(ObjectCameraFollow.IsControlling(target) && ObjectCameraFollow.TargetName == "Crate", "UI can identify the active target");
        InputFrame(player.controls, yaw: 90);
        Check(Near(target.position, start + new Vector3(.15f, 0, 0)), "Movement must follow camera yaw at 7.5 units/s");
        Check(player.controls.forward == 0 && player.controls.right == 0 && !player.controls.jump
            && player.controls.left == 0 && player.controls.rightHand == 0 && !player.controls.dead
            && !player.controls.holding && !player.controls.shooting, "Only the controlled owner's body input is neutralized");
        Check(player.controls.cameraPitchAngle == 13 && player.controls.cameraYawAngle == 90, "Look input remains native");
        start = target.position; InputFrame(player.controls, forward: 1, right: 1);
        Check(Math.Abs((target.position - start).magnitude - .15f) < .0001f, "Diagonal movement is normalized");
        start = target.position; InputFrame(player.controls, forward: 0, jump: true);
        Check(Near(target.position, start + new Vector3(0, .05f, 0)), "Jump input raises the object");
        Input.control = true; start = target.position; InputFrame(player.controls, forward: 0);
        Check(Near(target.position, start - new Vector3(0, .05f, 0)), "Control key lowers the object");
        start = target.position; InputFrame(player.controls, forward: 0, jump: true);
        Check(Near(target.position, start), "Opposing vertical controls cancel");
        Input.control = false;
        var remote = new GameObject("OtherControls").AddComponent<HumanControls>();
        start = target.position; InputFrame(remote, jump: true);
        Check(remote.forward == 1 && remote.left == 1 && remote.jump && Near(target.position, start), "Other players' controls are unchanged");

        Action[] menus = {
            () => UI_Main.ShowShuBiao = true, () => Cursor.visible = true, () => NetChat.typing = true,
            () => Shell.visible = true, () => HotKeyEditor.BlockGameplayInput = true,
            () => ReplayMenu.BlockGameplayInput = true, () => MenuSystem.instance.state = MenuSystemState.PauseMenu
        };
        foreach (var open in menus)
        {
            Reset(); target = Body(); Check(ObjectCameraFollow.TryStartFollow(player, target), "Pause setup");
            start = target.position; open(); ObjectCameraFollow.Tick(); InputFrame(player.controls, jump: true);
            Check(ObjectCameraFollow.IsActive && Near(target.position, start) && player.controls.forward == 0,
                "Menus/chat pause movement while retaining the target for UI exit");
        }
        Reset(); target = Body(); ObjectCameraFollow.ToggleFromUI(target);
        var second = Body("Second"); UI_Main.ShowShuBiao = Cursor.visible = true;
        ObjectCameraFollow.ToggleFromUI(second);
        Check(!target.isKinematic && target.useGravity && !target.detectCollisions && ObjectCameraFollow.IsControlling(second),
            "Switching targets restores the old body's original physics first");
        var fixedBody = Body("Fixed"); fixedBody.isKinematic = true;
        ObjectCameraFollow.ToggleFromUI(fixedBody);
        Check(ObjectCameraFollow.IsControlling(second), "An invalid UI target must leave the current target intact");
        UI_Main.ShowShuBiao = true; int closes = UI_CaiDan.closeCount;
        ObjectCameraFollow.ToggleFromUI(second);
        Check(!ObjectCameraFollow.IsActive && !second.isKinematic && UI_Main.ShowShuBiao && UI_CaiDan.closeCount == closes,
            "The active target's exit button releases it without closing the object list");
    }
    private static void CameraTests()
    {
        foreach (bool child in new[] { false, true })
        {
            Reset(child); var target = Body();
            Vector3 originalPosition = view.gameCam.transform.localPosition;
            Quaternion originalRotation = view.gameCam.transform.localRotation;
            ObjectCameraFollow.TryStartFollow(player, target);
            InputFrame(player.controls, forward: 0, pitch: 24, yaw: 63);
            ViewModeController.front = true;
            view.LateUpdate();
            Check(Near(view.gameCam.transform.position, target.position + new Vector3(0, 1.3f, 0)),
                "Object view must win over the existing front-view camera patch (child=" + child + ")");
            Check(Near(view.gameCam.transform.forward, Quaternion.Euler(24, 63, 0) * Vector3.forward), "Camera look follows the owner's native look angles");
            view.LateUpdate();
            Check(Near(view.seenCameraLocalPosition, originalPosition), "Before native camera calculation the child offset must be restored");
            target.position += new Vector3(2, 3, 4); view.LateUpdate();
            Check(Near(view.gameCam.transform.position, target.position + new Vector3(0, 1.3f, 0)), "Camera follows new target positions without accumulating offsets");
            var otherView = new GameObject("OtherCamera").AddComponent<CameraController3>();
            otherView.gameCam = otherView.gameObject.AddComponent<Camera>(); otherView.human = player;
            ObjectCameraFollow.FollowCamera(otherView);
            Check(Near(otherView.transform.position, Vector3.zero), "Only the attached owner's camera is changed");
            ObjectCameraFollow.StopFollow();
            Check(Near(view.gameCam.transform.localPosition, originalPosition)
                && Near(view.gameCam.transform.localRotation * Vector3.forward, originalRotation * Vector3.forward), "Exit restores both camera local position and rotation");
            Check(!target.isKinematic && target.useGravity && !target.detectCollisions && target.wakeCount == 1, "Exit restores physics and wakes the target");
            ObjectCameraFollow.StopFollow(); Check(target.wakeCount == 1, "Repeated exit is harmless");
        }
    }
    private static void LifecycleTests()
    {
        Action<Rigidbody>[] invalid = {
            b => NetGame.isServer = false, b => Game.currentLevel = null, b => Game.currentLevel = new Level(),
            b => FreeRoamCam.allowFreeRoam = true, b => MiniMap.IsWorldMapOpen = true,
            b => b.gameObject.activeInHierarchy = false, b => UnityEngine.Object.Destroy(b),
            b => Human.Localplayer = new GameObject("ReplacementPlayer").AddComponent<Human>(),
            b => player.disableInput = true, b => player.spawning = true, b => player.controls = null,
            b => player.player.cameraController.gameCam = null, b => player.player = null,
            b => UI_CaiDan.hasSelectedObject = true
        };
        foreach (var invalidate in invalid)
        {
            Reset(); var target = Body(); ObjectCameraFollow.TryStartFollow(player, target);
            invalidate(target); ObjectCameraFollow.Tick();
            Check(!ObjectCameraFollow.IsActive, "Invalid scene/player/target state releases control");
            if (target != null) Check(!target.isKinematic && target.useGravity && !target.detectCollisions, "Automatic release restores original physics");
        }
        foreach (string callback in new[] { "OnDisable", "OnDestroy", "OnApplicationFocus" })
        {
            Reset(); var target = Body(); ObjectCameraFollow.TryStartFollow(player, target);
            var component = new GameObject("Controller").AddComponent<ObjectCameraFollow>();
            typeof(ObjectCameraFollow).GetMethod(callback, BindingFlags.NonPublic | BindingFlags.Instance)
                .Invoke(component, callback == "OnApplicationFocus" ? new object[] { false } : null);
            Check(!ObjectCameraFollow.IsActive && !target.isKinematic, callback + " must release object physics");
        }
        Reset(); var item = Body(); item.useGravity = false; item.detectCollisions = true;
        ObjectCameraFollow.TryStartFollow(player, item); ObjectCameraFollow.StopFollow();
        Check(!item.useGravity && item.detectCollisions, "Non-default original physics flags survive takeover");
        Reset(); item = Body(); ObjectCameraFollow.TryStartFollow(player, item);
        HotKey.pressed = true; ObjectCameraFollow.Tick();
        Check(!ObjectCameraFollow.IsActive, "A user-configured optional shortcut can exit");
    }
    public static int Main(string[] args)
    {
        string libs = Path.Combine(Path.GetFullPath(args[0]), "YxModDll", "bin", "Release");
        AppDomain.CurrentDomain.AssemblyResolve += (sender, e) => {
            string path = Path.Combine(libs, new AssemblyName(e.Name).Name + ".dll");
            return File.Exists(path) ? Assembly.LoadFrom(path) : null;
        };
        try
        {
            InstallPatches(); TargetTests(); UiAndMovementTests(); CameraTests(); LifecycleTests();
            Console.WriteLine("PASS: " + checks + " independent object-camera checks (engine doubles; real Harmony)");
            return 0;
        }
        catch (Exception e) { Console.WriteLine(e); return 1; }
        finally { ObjectCameraFollow.StopFollow(); }
    }
}

namespace UnityEngine
{
    public class Object
    {
        public bool destroyed;
        public static void Destroy(Object value) { if (!ReferenceEquals(value, null)) value.destroyed = true; }
        public static bool operator ==(Object a, Object b)
        {
            bool an = ReferenceEquals(a, null) || a.destroyed, bn = ReferenceEquals(b, null) || b.destroyed;
            return an || bn ? an == bn : ReferenceEquals(a, b);
        }
        public static bool operator !=(Object a, Object b) => !(a == b);
        public override bool Equals(object other) => ReferenceEquals(this, other);
        public override int GetHashCode() => base.GetHashCode();
    }
    public class Component : Object
    {
        public GameObject gameObject;
        public Transform transform => gameObject.transform;
        public string name => gameObject.name;
        public T GetComponentInParent<T>() where T : Component => gameObject.GetComponentInParent<T>();
    }
    public class MonoBehaviour : Component { }
    public class GameObject : Object
    {
        public string name; public bool activeInHierarchy = true; public Transform transform;
        private readonly List<Component> components = new List<Component>();
        public GameObject(string name) { this.name = name; transform = new Transform { gameObject = this }; }
        public T AddComponent<T>() where T : Component
        {
            var result = (T)Activator.CreateInstance(typeof(T), true); result.gameObject = this; components.Add(result); return result;
        }
        public T GetComponentInParent<T>() where T : Component => components.OfType<T>().FirstOrDefault()
            ?? (transform.parent == null ? null : transform.parent.gameObject.GetComponentInParent<T>());
    }
    public class Transform
    {
        public GameObject gameObject; public Transform parent; public Vector3 localPosition;
        public Quaternion localRotation = Quaternion.identity;
        public Vector3 position { get => parent == null ? localPosition : parent.position + parent.rotation * localPosition;
            set => localPosition = parent == null ? value : Quaternion.Inverse(parent.rotation) * (value - parent.position); }
        public Quaternion rotation { get => parent == null ? localRotation : parent.rotation * localRotation;
            set => localRotation = parent == null ? value : Quaternion.Inverse(parent.rotation) * value; }
        public Vector3 forward => rotation * Vector3.forward;
    }
    public struct Vector3
    {
        public float x,y,z;
        public Vector3(float x,float y,float z) { this.x=x; this.y=y; this.z=z; }
        public static Vector3 zero => new Vector3(); public static Vector3 up => new Vector3(0,1,0); public static Vector3 forward => new Vector3(0,0,1);
        public float sqrMagnitude => x*x+y*y+z*z; public float magnitude => (float)Math.Sqrt(sqrMagnitude);
        public Vector3 normalized => magnitude == 0 ? zero : this * (1/magnitude);
        public static Vector3 ClampMagnitude(Vector3 value,float max) => value.magnitude > max ? value.normalized*max : value;
        public static Vector3 operator +(Vector3 a,Vector3 b) => new Vector3(a.x+b.x,a.y+b.y,a.z+b.z);
        public static Vector3 operator -(Vector3 a,Vector3 b) => new Vector3(a.x-b.x,a.y-b.y,a.z-b.z);
        public static Vector3 operator *(Vector3 a,float b) => new Vector3(a.x*b,a.y*b,a.z*b);
    }
    public struct Quaternion
    {
        public float x,y,z,w;
        public static Quaternion identity => new Quaternion { w=1 };
        public static Quaternion Inverse(Quaternion q) => new Quaternion { x=-q.x,y=-q.y,z=-q.z,w=q.w };
        public static Quaternion Euler(float x,float y,float z)
        {
            double k=Math.PI/360;
            var qx=new Quaternion { x=(float)Math.Sin(x*k),w=(float)Math.Cos(x*k) };
            var qy=new Quaternion { y=(float)Math.Sin(y*k),w=(float)Math.Cos(y*k) };
            var qz=new Quaternion { z=(float)Math.Sin(z*k),w=(float)Math.Cos(z*k) };
            return qy*qx*qz;
        }
        public static Quaternion LookRotation(Vector3 forward,Vector3 up) => Euler(-(float)(Math.Asin(forward.normalized.y)*180/Math.PI),
            (float)(Math.Atan2(forward.x,forward.z)*180/Math.PI),0);
        public static Quaternion operator *(Quaternion a,Quaternion b) => new Quaternion {
            x=a.w*b.x+a.x*b.w+a.y*b.z-a.z*b.y, y=a.w*b.y-a.x*b.z+a.y*b.w+a.z*b.x,
            z=a.w*b.z+a.x*b.y-a.y*b.x+a.z*b.w, w=a.w*b.w-a.x*b.x-a.y*b.y-a.z*b.z };
        public static Vector3 operator *(Quaternion q,Vector3 v)
        {
            var p=q*new Quaternion { x=v.x,y=v.y,z=v.z }*Inverse(q); return new Vector3(p.x,p.y,p.z);
        }
    }
    public static class Mathf { public static float Max(float a,float b) => Math.Max(a,b); }
    public struct Ray { }
    public class Camera : Component { public Vector3 viewport; public Ray ViewportPointToRay(Vector3 v) { viewport=v; return new Ray(); } }
    public class Collider : Component { public Rigidbody attachedRigidbody => GetComponentInParent<Rigidbody>(); }
    public struct RaycastHit { public Collider collider; public float distance; public Rigidbody rigidbody => collider.attachedRigidbody; }
    public enum QueryTriggerInteraction { Ignore }
    public static class Physics
    {
        public static RaycastHit[] hits; public static float range; public static QueryTriggerInteraction query;
        public static RaycastHit[] RaycastAll(Ray ray,float distance,int mask,QueryTriggerInteraction mode) { range=distance; query=mode; return hits; }
    }
    public class Rigidbody : Component
    {
        public bool isKinematic,useGravity,detectCollisions; public Vector3 velocity,angularVelocity; public int wakeCount;
        public Vector3 position { get => transform.position; set => transform.position=value; }
        public void MovePosition(Vector3 value) { position=value; } public void WakeUp() { wakeCount++; }
    }
    public enum KeyCode { LeftControl,RightControl }
    public static class Input { public static bool control; public static bool GetKey(KeyCode key) => control; }
    public static class Cursor { public static bool visible; }
    public static class Time { public static float fixedDeltaTime; }
}
namespace Multiplayer
{
    public class NetHost { }
    public class NetPlayer { public CameraController3 cameraController; public NetHost host; }
    public class NetGame { public static bool isServer,isLocal; }
}
namespace HumanAPI { public class Level { } }
public class Game { public static Level currentLevel; }
public class Human : MonoBehaviour
{
    public static Human Localplayer; public bool disableInput,spawning; public Ragdoll ragdoll; public HumanControls controls; public NetPlayer player;
    public int releaseCount;
    public void ReleaseGrab(float delay)
    {
        releaseCount++;
        if (ragdoll.partLeftHand != null) ragdoll.partLeftHand.sensor.grabObject=null;
        if (ragdoll.partRightHand != null) ragdoll.partRightHand.sensor.grabObject=null;
    }
}
public class Ragdoll { public HumanSegment partLeftHand,partRightHand; }
public class HumanSegment { public CollisionSensor sensor; }
public class CollisionSensor { public GameObject grabObject; }
public class HumanControls : MonoBehaviour
{
    public float forward,right,left,rightHand,cameraPitchAngle,cameraYawAngle; public bool jump,dead,holding,shooting;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void HandleInput(float walkForward,float walkRight,float cameraPitch,float cameraYaw,float leftExtend,float rightExtend,
        bool jump,bool playDead,bool holding,bool shooting)
    {
        forward=walkForward; right=walkRight; left=leftExtend; rightHand=rightExtend;
        cameraPitchAngle=cameraPitch; cameraYawAngle=cameraYaw; this.jump=jump; dead=playDead; this.holding=holding; this.shooting=shooting;
    }
}
public class CameraController3 : MonoBehaviour
{
    public Camera gameCam; public Human human; public float offset=4; public Vector3 seenCameraLocalPosition;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void LateUpdate()
    {
        seenCameraLocalPosition=gameCam.transform.localPosition;
        transform.position=human.transform.position+new Vector3(0,1,-4);
        transform.rotation=Quaternion.Euler(human.controls.cameraPitchAngle,human.controls.cameraYawAngle,0);
    }
}
public static class NetChat { public static bool typing; }
public static class Shell { public static bool visible; }
public static class FreeRoamCam { public static bool allowFreeRoam; }
public enum MenuSystemState { Inactive,PauseMenu }
public class MenuSystem { public static MenuSystem instance; public MenuSystemState state; }
namespace YxModDll.Mod
{
    internal static class HotKey { public static object WuTiJingTouGenSui=new object(); public static bool pressed; public static void EnsureLoaded() { } public static bool Is(object key) => pressed; }
    internal static class HotKeyEditor { public static bool BlockGameplayInput; }
    internal static class UI_Main { public static bool ShowShuBiao; }
    internal static class MiniMap { public static bool IsWorldMapOpen; }
    internal static class Chat { public static void TiShi(params object[] args) { } }
    internal static class UI_CaiDan { public static bool hasSelectedObject; public static int closeCount; public static void JiXu() { closeCount++; UI_Main.ShowShuBiao=Cursor.visible=false; } }
    public static class ViewModeController { public static bool front; public static bool IsFrontView(CameraController3 controller) => front; }
}
namespace YxModDll.Mod.Features { internal static class ReplayMenu { public static bool BlockGameplayInput; } }
