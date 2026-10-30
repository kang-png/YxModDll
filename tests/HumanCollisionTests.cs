// Compile with the production HumanCollision.cs. These small engine doubles
// exercise policy transitions; EmojiGameSmoke separately checks real PhysX.
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using YxModDll.Mod;
using YxModDll.Mod.Features;

static class HumanCollisionTests
{
    static int checks;
    static void Check(bool value, string message) { checks++; if (!value) throw new Exception(message); }
    static int Main()
    {
        try { Run(); return 0; }
        catch (Exception error) { Console.Error.WriteLine("FAIL after " + checks + " checks: " + error.Message); return 1; }
    }
    static void Run()
    {
        var a = new Human(); var b = new Human(); var c = new Human();
        Human.all.AddRange(new[] { a, b, c }); Time.time = 10;
        var ca = a.Body(); var cb = b.Body(); var cc = c.Body();
        for (int mask = 0; mask < 128; mask++)
        {
            FeatureManager.ignoreCollision = (mask & 1) != 0;
            UI_GongNeng.wupengzhuang_KaiGuan = (mask & 2) != 0;
            a.ext.wupengzhuang = (mask & 4) != 0; b.ext.wupengzhuang = (mask & 8) != 0;
            a.ext.gatherNoCollisionUntil = (mask & 16) != 0 ? 11 : 9;
            b.ext.gatherNoCollisionUntil = (mask & 32) != 0 ? 11 : 9;
            if ((mask & 64) != 0) a.ext.gatherNoCollisionUntil = b.ext.gatherNoCollisionUntil = 10;
            bool expected = (mask & 1) != 0 || ((mask & 2) != 0 && (mask & 12) != 0) ||
                ((mask & 64) == 0 && (mask & 48) != 0);
            HumanCollision.Apply(a, b);
            Check(Physics.Ignored(ca, cb) == expected, "Y menu / personal / gather combination " + mask);
            HumanCollision.Apply(b, a);
            Check(Physics.Ignored(ca, cb) == expected, "reverse update overrides policy " + mask);
            Check(!Physics.Ignored(ca, cc), "unselected player affected " + mask);
        }
        FeatureManager.ignoreCollision = false; UI_GongNeng.wupengzhuang_KaiGuan = true;
        a.ext.wupengzhuang = true; b.ext.wupengzhuang = false;
        a.ext.gatherNoCollisionUntil = b.ext.gatherNoCollisionUntil = 0;
        HumanCollision.Apply(a, b); FeatureManager.ignoreCollision = true; HumanCollision.Apply(a, b);
        FeatureManager.ignoreCollision = false; HumanCollision.Apply(a, b);
        Check(Physics.Ignored(ca, cb), "closing Y-menu no-collision must retain personal setting");
        a.ext.wupengzhuang = false; HumanCollision.Apply(a, b);
        Check(!Physics.Ignored(ca, cb), "last no-collision reason ends");

        a.ext.ntp = true;
        foreach (int afkMode in Enumerable.Range(0, 5))
        {
            UI_SheZhi.guajidongzuoID = afkMode; UI_SheZhi.guajitixing = true;
            a.ext.YiGuaJi = true; a.ext.guajiNtpHuman = b;
            HumanCollision.EnableCollider(a, ca); Check(!ca.enabled, "AFK mode must not enable head-attachment collider");
            a.ext.YiGuaJi = false;
            HumanCollision.EnableCollider(a, ca); Check(!ca.enabled, "AFK wake must not enable head-attachment collider");
            UI_SheZhi.guajitixing = false;
            HumanCollision.EnableCollider(a, ca); Check(!ca.enabled, "turning AFK off must not enable head attachment");
        }
        ca.enabled = true; HumanCollision.EnforceModes(a);
        Check(!ca.enabled, "end-of-tick enforcement removes collider reopened by Y actions");
        Check(a.rigidbodies.All(rb => rb.isKinematic), "Y head reset cannot make attachment bodies dynamic");
        a.ext.ntp = false; ShadowFollowManager.following.Add(a);
        HumanCollision.EnableCollider(a, ca); Check(!ca.enabled, "shadow follow retains disabled colliders");
        a.ext.ntp = true; ShadowFollowManager.following.Remove(a);
        HumanCollision.EnableCollider(a, ca); Check(!ca.enabled, "ending shadow follow retains head attachment");
        a.ext.ntp = false; HumanCollision.EnableCollider(a, ca); Check(ca.enabled, "normal collider restored after last restriction");
        UI_SheZhi.guajitixing = true; a.ext.YiGuaJi = true;
        UI_SheZhi.guajidongzuoID = 4; a.ext.guajiNtpHuman = b;
        Check(!HumanCollision.CanEnableColliders(a), "AFK attachment disables colliders");
        a.ext.guajiNtpHuman = null;
        Check(HumanCollision.CanEnableColliders(a), "AFK attachment with no target restores colliders");
        UI_SheZhi.guajidongzuoID = 0;
        Check(!HumanCollision.CanEnableColliders(a), "AFK fall disables colliders without needing a target");
        foreach (int mode in new[] { 1, 2, 3 }) { UI_SheZhi.guajidongzuoID = mode; Check(HumanCollision.CanEnableColliders(a), "AFK physical pose remains collidable"); }
        a.ext.YiGuaJi = false; UI_GongNeng.feitianxitong_KaiGuan = true;
        a.ext.feitian = a.ext.rush = true;
        Check(!HumanCollision.CanEnableColliders(a), "flight rush retains its collider restriction");
        a.ext.ntp = true; a.ext.rush = false;
        Check(!HumanCollision.CanEnableColliders(a), "ending flight rush retains attachment restriction");
        a.ext.ntp = a.ext.feitian = false; a.ext.chaoren = a.ext.enshan = true;
        Check(!HumanCollision.CanEnableColliders(a), "superhero no-collision restriction");
        UI_GongNeng.feitianxitong_KaiGuan = false;
        Check(HumanCollision.CanEnableColliders(a), "disabled flight system cannot leave a collider restriction");

        a.ext.dishu = true; a.ext.bei_human = b;
        HumanCollision.RestoreBodyDetection(a);
        Check(a.rigidbodies.All(rb => !rb.detectCollisions), "carrying takes priority over ground mode's head collision");
        a.ext.bei_human = null; HumanCollision.RestoreBodyDetection(a);
        Check(a.rigidbodies[0].detectCollisions && !a.rigidbodies[1].detectCollisions, "dismount preserves ground mode");
        a.ext.dishu = false; HumanCollision.RestoreBodyDetection(a);
        Check(a.rigidbodies.All(rb => rb.detectCollisions), "normal body detection restored");

        var lease1 = HumanCollision.BeginTemporaryIgnore(ca, cb); var lease2 = HumanCollision.BeginTemporaryIgnore(cb, ca);
        HumanCollision.Apply(a, b); Check(Physics.Ignored(ca, cb), "regular update retains in-progress teleport");
        lease1.Dispose(); Check(Physics.Ignored(ca, cb), "first overlapping teleport cannot restore second");
        a.ext.wupengzhuang = true;
        lease2.Dispose(); Check(Physics.Ignored(ca, cb), "teleport cleanup retains personal no-collision");
        a.ext.wupengzhuang = false; HumanCollision.Apply(a, b); Check(!Physics.Ignored(ca, cb), "all temporary and permanent reasons ended");
        Check(HumanCollision.BeginTemporaryIgnore(ca, a.colliders[1]) == null, "teleport cannot change ragdoll self pairs");

        var item = new Rigidbody(); var itemCollider = item.Collider(); var world = new Rigidbody().Collider();
        var pendant = new WuTiGuaJian.Attachment { body = item };
        a.ext.wutiGuajian.Add(pendant); HumanCollision.RestorePair(itemCollider, world);
        Check(Physics.Ignored(itemCollider, world), "object pendant ignores world");
        HumanCollision.RestorePair(itemCollider, ca); Check(Physics.Ignored(itemCollider, ca), "object pendant ignores owner");
        HumanCollision.RestorePair(itemCollider, cb); Check(!Physics.Ignored(itemCollider, cb), "object pendant preserves other players' collision");
        var worldLease = HumanCollision.BeginTemporaryIgnore(itemCollider, world); a.ext.wutiGuajian.Clear();
        HumanCollision.RestorePair(itemCollider, world); Check(Physics.Ignored(itemCollider, world), "pendant cleanup retains teleport lease");
        worldLease.Dispose(); Check(!Physics.Ignored(itemCollider, world), "object pair restored after final lease");
        a.ext.wutiGuajian.Add(pendant); worldLease = HumanCollision.BeginTemporaryIgnore(itemCollider, world);
        worldLease.Dispose(); Check(Physics.Ignored(itemCollider, world), "teleport cleanup retains object pendant");
        a.ext.wutiGuajian.Clear(); HumanCollision.RestorePair(itemCollider, world);
        Check(!Physics.Ignored(itemCollider, world), "object collision restored after pendant ends");
        var second = new Rigidbody(); var secondCollider = second.Collider();
        a.ext.wutiGuajian.Add(pendant);
        a.ext.wutiGuajian.Add(new WuTiGuaJian.Attachment { body = second });
        HumanCollision.RestorePair(secondCollider, world);
        Check(Physics.Ignored(secondCollider, world), "outer-ring pendant also ignores world");
        a.ext.wutiGuajian.Remove(pendant);
        HumanCollision.RestorePair(itemCollider, world); HumanCollision.RestorePair(secondCollider, world);
        Check(!Physics.Ignored(itemCollider, world) && Physics.Ignored(secondCollider, world), "removing center preserves remaining pendant policy");
        a.ext.wutiGuajian.Clear();
        b.ext.wutiCarrier = a;
        HumanCollision.EnableCollider(b, cb); HumanCollision.EnforceModes(b);
        Check(!cb.enabled && b.rigidbodies.All(rb => rb.isKinematic), "M player pendant freezes every body and cannot re-enable collider");
        b.ext.wutiCarrier = null; HumanCollision.EnableCollider(b, cb);
        Check(cb.enabled, "M player pendant restores collision when detached");
        Console.WriteLine("PASS: " + checks + " collision policy and transition checks");
    }
}

namespace UnityEngine
{
    public class Transform
    {
        public Transform parent;
        public bool IsChildOf(Transform ancestor) { for (var t = this; t != null; t = t.parent) if (t == ancestor) return true; return false; }
    }
    public class Component
    {
        public Human owner; public Transform transform = new Transform();
        public T GetComponentInParent<T>() where T : class { return owner as T; }
    }
    public class Collider : Component
    {
        static int next; int id = ++next; public bool enabled = true;
        public int GetInstanceID() { return id; }
    }
    public class Rigidbody : Component
    {
        public bool detectCollisions = true, isKinematic; public Collider collider;
        public Collider Collider() { return collider ?? (collider = new Collider { owner = owner, transform = transform }); }
        public T[] GetComponentsInChildren<T>() where T : class { return new[] { Collider() as T }; }
    }
    public static class Time { public static float time; }
    public static class Physics
    {
        static readonly HashSet<string> ignored = new HashSet<string>();
        static string Key(Collider a, Collider b) { int x = a.GetInstanceID(), y = b.GetInstanceID(); return Math.Min(x, y) + ":" + Math.Max(x, y); }
        public static void IgnoreCollision(Collider a, Collider b, bool value) { if (value) ignored.Add(Key(a, b)); else ignored.Remove(Key(a, b)); }
        public static bool Ignored(Collider a, Collider b) { return ignored.Contains(Key(a, b)); }
    }
}
public class Human : Component
{
    public static readonly List<Human> all = new List<Human>();
    public YxModDll.Patches.HumanStateExt ext = new YxModDll.Patches.HumanStateExt();
    public Collider[] colliders; public Rigidbody[] rigidbodies; public Ragdoll ragdoll;
    public Collider Body()
    {
        rigidbodies = new[] { new Rigidbody { owner = this }, new Rigidbody { owner = this } };
        colliders = rigidbodies.Select(rb => rb.Collider()).ToArray();
        ragdoll = new Ragdoll { partHead = new Segment { rigidbody = rigidbodies[0] } }; return colliders[0];
    }
    public T[] GetComponentsInChildren<T>() where T : class { return colliders.Cast<T>().ToArray(); }
}
public class Segment { public Rigidbody rigidbody; }
public class Ragdoll { public Segment partHead; }
namespace YxModDll.Patches
{
    public class HumanStateExt
    {
        public bool wupengzhuang, YiGuaJi, ntp, feitian, rush, chaoren, enshan, dishu;
        public float gatherNoCollisionUntil; public Human guajiNtpHuman, bei_human; public Rigidbody ntp_wuti;
        public Human wutiCarrier;
        public readonly List<WuTiGuaJian.Attachment> wutiGuajian = new List<WuTiGuaJian.Attachment>();
    }
    public static class HumanStateExtHelper { public static HumanStateExt GetExt(this Human h) { return h.ext; } }
}
namespace YxModDll.Mod
{
    public static class WuTiGuaJian { public sealed class Attachment { public Rigidbody body; } }
    public static class UI_GongNeng { public static bool wupengzhuang_KaiGuan, feitianxitong_KaiGuan; }
    public static class UI_SheZhi { public static bool guajitixing; public static int guajidongzuoID; }
    public static class ShadowFollowManager { public static HashSet<Human> following = new HashSet<Human>(); public static bool IsFollowing(Human h) { return following.Contains(h); } }
    public static class YxMod { public static void enThrowing(Human h, bool value) { foreach (var c in h.colliders) c.enabled = value && HumanCollision.CanEnableColliders(h); } }
}
namespace YxModDll.Mod.Features { public static class FeatureManager { public static bool ignoreCollision; } }
