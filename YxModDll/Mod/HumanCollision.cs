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
        private static bool lastGlobalIgnore;
        private static bool lastSystemEnabled;

        private static bool IgnoreRequested(Human human)
        {
            var ext = human.GetExt();
            return FeatureManager.ignoreCollision ||
                (UI_GongNeng.wupengzhuang_KaiGuan && ext.wupengzhuang) ||
                Time.time < ext.gatherNoCollisionUntil;
        }

        private static void RememberState(Human human)
        {
            var ext = human.GetExt();
            if (!UI_GongNeng.wupengzhuang_KaiGuan) ext.wupengzhuang = false;
            ext.collisionIgnoreRequested = IgnoreRequested(human);
            ext.collisionStateInitialized = true;
            ext.collisionRefreshPending = false;
            ext.collisionRagdoll = human.ragdoll;
        }

        internal static void RefreshAll()
        {
            lastGlobalIgnore = FeatureManager.ignoreCollision;
            lastSystemEnabled = UI_GongNeng.wupengzhuang_KaiGuan;
            for (int i = 0; i < Human.all.Count; i++)
            {
                if (Human.all[i] == null) continue;
                RememberState(Human.all[i]);
                for (int j = i + 1; j < Human.all.Count; j++)
                    Apply(Human.all[i], Human.all[j]);
            }
        }

        internal static void RefreshRoster()
        {
            foreach (Human human in Human.all) RefreshHuman(human, true);
        }

        internal static void Update(Human human)
        {
            RefreshHuman(human, false);
        }

        private static void RefreshHuman(Human human, bool refreshingRoster)
        {
            if (human == null) return;
            if (lastGlobalIgnore != FeatureManager.ignoreCollision ||
                lastSystemEnabled != UI_GongNeng.wupengzhuang_KaiGuan)
            {
                RefreshAll();
                return;
            }
            var ext = human.GetExt();
            if (!UI_GongNeng.wupengzhuang_KaiGuan) ext.wupengzhuang = false;
            bool requested = IgnoreRequested(human);
            if (ext.collisionStateInitialized && requested == ext.collisionIgnoreRequested &&
                !ext.collisionRefreshPending && ext.collisionRagdoll == human.ragdoll) return;

            RememberState(human);
            var own = OwnColliders(human);
            foreach (var other in Human.all)
            {
                if (other == null || other == human) continue;
                // When several players arrive together, the later player handles their shared pair.
                if (refreshingRoster && (!HumanStateExtHelper.TryGetExt(other, out var otherState) ||
                    !otherState.collisionStateInitialized || otherState.collisionRefreshPending)) continue;
                SetPairs(own, OwnColliders(other), ShouldIgnore(human, other));
            }
        }

        internal static void Invalidate(Human human)
        {
            HumanStateExt ext;
            if (HumanStateExtHelper.TryGetExt(human, out ext)) ext.collisionRefreshPending = true;
        }

        internal static void SetColliderEnabled(Human human, Collider collider, bool enabled)
        {
            if (collider == null || collider.enabled == enabled) return;
            collider.enabled = enabled;
            Invalidate(human);
        }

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
            SetPairs(OwnColliders(first), OwnColliders(second), ignore);
        }

        private static void SetPairs(List<Collider> left, List<Collider> right, bool ignore)
        {
            foreach (var a in left) foreach (var b in right)
                Physics.IgnoreCollision(a, b, ignore || temporaryPairs.ContainsKey(PairKey(a, b)));
        }

        internal static bool CanEnableColliders(Human human)
        {
            var ext = human.GetExt();
            return CanEnableColliders(ext, ShadowFollowManager.IsFollowing(human));
        }

        private static bool CanEnableColliders(HumanStateExt ext, bool following)
        {
            bool afk = UI_SheZhi.guajitixing && ext.YiGuaJi &&
                (UI_SheZhi.guajidongzuoID == 0 || (UI_SheZhi.guajidongzuoID == 4 &&
                ext.guajiNtpHuman != null && ext.bei_human == null && !ext.ntp));
            return !ext.ntp && ext.wutiCarrier == null && !afk && !following &&
                !(UI_GongNeng.feitianxitong_KaiGuan && ((ext.feitian && ext.rush) || (ext.chaoren && ext.enshan)));
        }

        internal static void EnableCollider(Human human, Collider collider)
        {
            SetColliderEnabled(human, collider, CanEnableColliders(human));
        }

        internal static void RestoreBodyDetection(Human human)
        {
            var ext = human.GetExt();
            foreach (var rb in human.rigidbodies)
            {
                if (rb == null) continue;
                bool enabled = ext.bei_human == null &&
                    (ext.animator == null || !ext.animator.MovingPose || rb == human.ragdoll.partBall.rigidbody) &&
                    (!ext.dishu || (human.ragdoll != null && rb == human.ragdoll.partHead.rigidbody));
                if (rb.detectCollisions == enabled) continue;
                rb.detectCollisions = enabled;
                Invalidate(human);
            }
        }

        internal static void EnforceModes(Human human)
        {
            var ext = human.GetExt();
            bool following = ShadowFollowManager.IsFollowing(human);
            if (!CanEnableColliders(ext, following)) YxMod.enThrowing(human, false);
            if (ext.bei_human != null || ext.dishu) RestoreBodyDetection(human);
            if (HumanPhysicsState.AllKinematicRequired(ext, following))
            {
                foreach (var rb in human.rigidbodies)
                    if (rb != null) rb.isKinematic = true;
            }
            else
            {
                if (ext.fanchibangY8 || ext.touzhuan180) human.ragdoll.partHead.rigidbody.isKinematic = true;
                if (ext.diaosigui) human.ragdoll.partRightLeg.rigidbody.isKinematic = true;
            }
            HumanPhysicsState.ApplyGravityOverrides(human);
            HumanPhysicsState.ApplyDragOverrides(human);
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
