using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using YxModDll.Mod.Features;
using YxModDll.Patches;

namespace YxModDll.Mod
{
    [Obfuscation(Exclude = true, Feature = "renaming,hidemethods", ApplyToMembers = true)]
    internal static class HumanCollision
    {
        private static readonly Dictionary<long, int> temporaryPairs = new Dictionary<long, int>();

        internal static bool ShouldIgnore(Human first, Human second)
        {
            if (first == null || second == null || first == second) return false;
            var a = first.GetExt(); var b = second.GetExt();
            return FeatureManager.ignoreCollision ||
                (UI_GongNeng.wupengzhuang_KaiGuan && (a.wupengzhuang || b.wupengzhuang)) ||
                Time.time < a.gatherNoCollisionUntil || Time.time < b.gatherNoCollisionUntil;
        }

        internal static void Apply(Human first, Human second)
        {
            Set(first, second, ShouldIgnore(first, second));
        }

        internal static void Set(Human first, Human second, bool ignore)
        {
            if (first == null || second == null || first == second) return;
            var left = OwnColliders(first);
            var right = OwnColliders(second);
            foreach (var a in left) foreach (var b in right)
                Physics.IgnoreCollision(a, b, ignore || temporaryPairs.ContainsKey(PairKey(a, b)));
        }

        internal static bool CanEnableColliders(Human human)
        {
            var ext = human.GetExt();
            bool afk = UI_SheZhi.guajitixing && ext.YiGuaJi &&
                (UI_SheZhi.guajidongzuoID == 0 || (UI_SheZhi.guajidongzuoID == 4 &&
                ext.guajiNtpHuman != null && ext.bei_human == null && !ext.ntp));
            return !ext.ntp && ext.wutiCarrier == null && !afk && !ShadowFollowManager.IsFollowing(human) &&
                !(UI_GongNeng.feitianxitong_KaiGuan && ((ext.feitian && ext.rush) || (ext.chaoren && ext.enshan)));
        }

        internal static void EnableCollider(Human human, Collider collider)
        {
            if (collider != null) collider.enabled = CanEnableColliders(human);
        }

        internal static void RestoreBodyDetection(Human human)
        {
            var ext = human.GetExt();
            foreach (var rb in human.rigidbodies)
                if (rb != null) rb.detectCollisions = ext.bei_human == null &&
                    (!ext.dishu || (human.ragdoll != null && rb == human.ragdoll.partHead.rigidbody));
        }

        internal static void EnforceModes(Human human)
        {
            if (!CanEnableColliders(human)) YxMod.enThrowing(human, false);
            var ext = human.GetExt();
            if (ext.bei_human != null || ext.dishu) RestoreBodyDetection(human);
            if (ext.ntp || ext.wutiCarrier != null || ext.bei_human != null || ShadowFollowManager.IsFollowing(human))
                foreach (var rb in human.rigidbodies) if (rb != null) rb.isKinematic = true;
        }

        internal static List<Collider> OwnColliders(Human human)
        {
            var result = new List<Collider>();
            foreach (var collider in human.GetComponentsInChildren<Collider>())
                // A carried Human is nested inside the carrier's hierarchy.
                // Its limbs must never enter the carrier's collider group.
                if (collider.GetComponentInParent<Human>() == human) result.Add(collider);
            return result;
        }

        internal static Collider[] ObjectColliders(Rigidbody item)
        {
            var result = new List<Collider>();
            Human owner = item.GetComponentInParent<Human>();
            foreach (var collider in item.GetComponentsInChildren<Collider>())
                if (collider.GetComponentInParent<Human>() == owner) result.Add(collider);
            return result.ToArray();
        }

        private static bool SameHuman(Collider a, Collider b)
        {
            var owner = a.GetComponentInParent<Human>();
            return owner != null && owner == b.GetComponentInParent<Human>();
        }

        internal static void RestorePair(Collider a, Collider b)
        {
            if (a == null || b == null || a == b || SameHuman(a, b)) return;
            bool ignore = temporaryPairs.ContainsKey(PairKey(a, b)) ||
                ShouldIgnore(a.GetComponentInParent<Human>(), b.GetComponentInParent<Human>());
            foreach (var human in Human.all)
            {
                foreach (var attachment in human.GetExt().wutiGuajian)
                {
                    var item = attachment.body;
                    if (item == null) continue;
                    var ownerA = a.GetComponentInParent<Human>(); var ownerB = b.GetComponentInParent<Human>();
                    ignore |= (a.transform.IsChildOf(item.transform) && (ownerB == null || ownerB == human)) ||
                        (b.transform.IsChildOf(item.transform) && (ownerA == null || ownerA == human));
                }
            }
            Physics.IgnoreCollision(a, b, ignore);
        }

        [Obfuscation(Exclude = true, Feature = "renaming,hidemethods", ApplyToMembers = true)]
        private sealed class TemporaryPair : IDisposable
        {
            private readonly Collider a, b;
            private readonly long key;
            private bool disposed;
            internal TemporaryPair(Collider a, Collider b, long key) { this.a = a; this.b = b; this.key = key; }
            public void Dispose()
            {
                if (disposed) return;
                disposed = true;
                EndTemporaryIgnore(key, a, b);
            }
        }

        internal static IDisposable BeginTemporaryIgnore(Collider a, Collider b)
        {
            if (a == null || b == null || a == b || SameHuman(a, b)) return null;
            long key = PairKey(a, b);
            int count; temporaryPairs.TryGetValue(key, out count); temporaryPairs[key] = count + 1;
            Physics.IgnoreCollision(a, b, true);
            return new TemporaryPair(a, b, key);
        }

        private static void EndTemporaryIgnore(long key, Collider a, Collider b)
        {
            // Unity 2017 returns ID 0 after a Collider is destroyed. Keep the
            // original key in the lease so interrupted teleports still clean up.
            int count;
            if (!temporaryPairs.TryGetValue(key, out count)) return;
            if (count > 1) temporaryPairs[key] = count - 1; else temporaryPairs.Remove(key);
            RestorePair(a, b);
        }

        private static long PairKey(Collider a, Collider b)
        {
            int x = a.GetInstanceID(), y = b.GetInstanceID();
            return x < y ? ((long)(uint)x << 32) | (uint)y : ((long)(uint)y << 32) | (uint)x;
        }
    }
}
