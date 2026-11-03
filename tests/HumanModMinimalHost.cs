using Multiplayer;
using UnityEngine;

namespace UnityEngine
{
    public class Rigidbody { }
    public class GameObject { public T GetComponentInParent<T>() where T : class => null; }
}
public class Human { public Ragdoll ragdoll = new Ragdoll(); }
public class Ragdoll { public Part partLeftHand = new Part(); }
public class Part { public Sensor sensor = new Sensor(); }
public class Sensor { public GameObject grabObject; }
public static class NetChat { public static int Printed; public static void Print(string text) { Printed++; } }
namespace Public
{
    public static class UI { public static bool yxRoomMode; }
    public static class RemotePetManager
    {
        public static int Publications;
        public static string LocalOwnerId() => NetGame.instance.local.players[0].skinUserId;
        public static void BroadcastCurrent() { Publications++; }
    }
    public static class Host_Func { public static Human GetCommanderHuman(NetHost host) => new Human(); }
    public static class LevitateState
    {
        public static bool HasMount(uint host) => false;
        public static void DeactivateMount(uint host) { }
        public static void ActivateMount(Rigidbody body, Human human) { }
    }
    public static class TipStyler { public static string Private(string text) => text; }
    public static partial class ModBridge
    {
        public static bool hostIsYx, yxMountActive;
        public static string yxHostKind;
        public static int LegacySends;
        const string YX_MOUNT_ON = "wutiguajian", YX_MOUNT_OFF = "quxiaowutiguajian";
        static bool ShouldUseYx() => UI.yxRoomMode;
        static string GetMyYxToken() => RemotePetManager.LocalOwnerId() + "#0";
        static void SendYx(string command, string payload) { LegacySends++; }
    }
}
