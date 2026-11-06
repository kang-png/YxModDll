using HarmonyLib;
using Multiplayer;
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using YxModDll.Mod.Features;
using YxModDll.Patches;

namespace YxModDll.Mod
{
    // Run after Human actions so they cannot unpin one limb before the physics step.
    [DefaultExecutionOrder(1000)]
    public class WuTiGuaJian : MonoBehaviour
    {
        internal sealed class Attachment
        {
            internal int id;
            internal Rigidbody body;
            internal Human human;
            internal Rigidbody[] bodies;
            internal Vector3[] positions;
            internal Quaternion[] rotations;
            internal bool[] kinematic;
            internal Collider[] colliders;
            internal Quaternion rotation;
        }
        private static int nextId;
        private static readonly List<Human> activeCarriers = new List<Human>();
        private static readonly List<Human> updatingCarriers = new List<Human>();

        private void Awake()
        {
            useGUILayout = false;
            Harmony.CreateAndPatchAll(typeof(HumanLifecyclePatch), "com.yxmod.itempendant");
        }

        private void Update()
        {
            ItemPendantMenu.Update();
        }

        private void OnGUI() => ItemPendantMenu.Draw();

        public void FixedUpdate()
        {
            if (!(NetGame.isServer || NetGame.isLocal)) return;
            if (activeCarriers.Count == 0) return;
            updatingCarriers.Clear();
            updatingCarriers.AddRange(activeCarriers);
            foreach (Human human in updatingCarriers)
            {
                if (human == null) { activeCarriers.Remove(human); continue; }
                // A nested group is updated recursively after its carrier has moved.
                if (human.GetExt().wutiCarrier == null) UpdateAttachments(human, true);
            }
            updatingCarriers.Clear();
        }

        private void OnDestroy()
        {
            ItemPendantMenu.Release();
            foreach (Human human in Human.all) QuXiaoWuTiGuaJian(human, false);
        }

        public static void SetWuTiGuaJian(Human human)
        {
            if (human == null) return;
            if (NetGame.isClient)
            {
                if (ModNetwork.HumanHostControls)
                    Chat.SendYxModMsgClient(Chat.YxModMsgStr("wutiguajian"));
                else if (YxMod.YxModServer && YxMod.KeJiQuanXian)
                {
                    if (ItemPendantMenu.ServerSupportsMenu) RequestAction(human, "tap");
                    else Chat.SendYxModMsgClient(Chat.YxModMsgStr("wutiguajian"));
                }
                return;
            }
            if (!(NetGame.isServer || NetGame.isLocal)) return;
            GameObject grabbed = human.ragdoll.partLeftHand.sensor.grabObject;
            if (grabbed == null)
            {
                if (human.GetExt().wutiGuajian.Count > 0) DropLast(human);
                else Chat.TiShi(human.player.host, "左手没有抓住物体");
                return;
            }
            Human target = grabbed.GetComponentInParent<Human>();
            Rigidbody body = target != null ? target.GetComponent<Rigidbody>() : grabbed.GetComponentInParent<Rigidbody>();
            if (body == null)
            {
                Chat.TiShi(human.player.host, "物体无法设置为挂件，请更换物体");
                return;
            }
            if (target != null)
            {
                // A carrier may itself carry a group, but an attachment must never close a cycle.
                for (Human parent = human; parent != null; parent = parent.GetExt().wutiCarrier)
                    if (parent == target)
                    {
                        Chat.TiShi(human.player.host, "不能把自己或承载自己的玩家设为挂件");
                        return;
                    }
            }
            var list = human.GetExt().wutiGuajian;
            foreach (var item in list)
                if (item.body == body) { human.ReleaseGrab(grabbed); return; }

            // Transfer ownership before capturing the original physics state.
            foreach (Human owner in Human.all)
            {
                var previous = owner.GetExt().wutiGuajian;
                bool changed = false;
                for (int i = previous.Count - 1; i >= 0; i--)
                    if (previous[i].body == body) { Remove(owner, i); changed = true; }
                if (changed) { SyncAttachments(owner); NotifyChanged(owner); }
            }
            if (target != null)
            {
                YxMod.QuXiaoGuaJian(target);
                if (target.GetExt().bei_human != null) c_BeiRen.QuXiaoBeiRen(target);
                ShadowFollowManager.StopFollow(target);
                target.ReleaseGrab(0.2f);
            }
            var bodies = new List<Rigidbody> { body };
            if (target != null)
                foreach (var rb in target.rigidbodies)
                    if (rb != null && rb != body && rb.GetComponentInParent<Human>() == target) bodies.Add(rb);
            var entry = new Attachment {
                id = ++nextId,
                body = body, human = target, bodies = bodies.ToArray(), rotation = body.rotation,
                positions = new Vector3[bodies.Count], rotations = new Quaternion[bodies.Count],
                kinematic = new bool[bodies.Count], colliders = HumanCollision.ObjectColliders(body)
            };
            Quaternion inverse = Quaternion.Inverse(body.rotation);
            for (int i = 0; i < bodies.Count; i++)
            {
                var rb = bodies[i];
                entry.positions[i] = inverse * (rb.position - body.position);
                entry.rotations[i] = inverse * rb.rotation;
                entry.kinematic[i] = rb.isKinematic;
            }
            human.ReleaseGrab(grabbed, 0.2f);
            list.Add(entry);
            if (target != null) target.GetExt().wutiCarrier = human;
            UpdateState(human);
            SyncAttachments(human);
            if (target != null) YxMod.enThrowing(target, false);
            RestoreCollisions(entry);
            NotifyChanged(human);
        }

        // Keep the old first-item field for existing player-menu integrations.
        private static void UpdateState(Human human)
        {
            var ext = human.GetExt();
            ext.wutiguajian = ext.wutiGuajian.Count > 0;
            ext.ntp_wuti = ext.wutiguajian ? ext.wutiGuajian[0].body : null;
            if (ext.wutiguajian)
            {
                if (!activeCarriers.Contains(human)) activeCarriers.Add(human);
            }
            else activeCarriers.Remove(human);
        }

        internal static Vector3 FormationOffset(int index, int count)
        {
            if (index == 0) return Vector3.zero;
            int outer = count - 1;
            float radius = outer > 1 ? Mathf.Max(2f, 1.5f / (2f * Mathf.Sin(Mathf.PI / outer))) : 2f;
            float angle = 2f * Mathf.PI * (index - 1) / outer;
            return new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius);
        }

        internal static void SyncAttachments(Human human)
        {
            HumanStateExt ext;
            if ((NetGame.isServer || NetGame.isLocal) && HumanStateExtHelper.TryGetExt(human, out ext) && ext.wutiGuajian.Count > 0)
                UpdateAttachments(human, false);
        }

        private static void UpdateAttachments(Human human, bool spin)
        {
            var list = human.GetExt().wutiGuajian;
            bool changed = false;
            for (int i = list.Count - 1; i >= 0; i--)
                if (list[i].body == null) { Remove(human, i); changed = true; }
            if (changed) NotifyChanged(human);
            if (list.Count == 0) return;
            Vector3 anchor = human.transform.position + Vector3.up * 2f;
            float speed = human.rigidbodies[0].velocity.magnitude;
            Quaternion turn = Quaternion.Euler(0f, spin ? Mathf.Clamp(speed * 100f, 30f, 2000f) * Time.fixedDeltaTime : 0f, 0f);
            for (int i = 0; i < list.Count; i++)
            {
                Attachment item = list[i];
                item.rotation = turn * item.rotation;
                Vector3 position = anchor + FormationOffset(i, list.Count);
                // Set every world pose explicitly. Moving only the root of a ragdoll stretches its joints.
                for (int j = 0; j < item.bodies.Length; j++)
                {
                    Rigidbody rb = item.bodies[j];
                    if (rb == null) continue;
                    rb.isKinematic = true;
                    rb.velocity = Vector3.zero;
                    rb.angularVelocity = Vector3.zero;
                    Quaternion rotation = item.rotation * item.rotations[j];
                    Vector3 bodyPosition = position + item.rotation * item.positions[j];
                    // Unity 2017 defers Rigidbody -> Transform updates until simulation.
                    // Update both so a nested carrier and same-frame E recall see the new pose.
                    rb.transform.SetPositionAndRotation(bodyPosition, rotation);
                    rb.rotation = rotation;
                    rb.position = bodyPosition;
                }
                if (item.human != null) UpdateAttachments(item.human, spin);
            }
        }

        public static void QuXiaoWuTiGuaJian(Human human) => QuXiaoWuTiGuaJian(human, true);

        private static void QuXiaoWuTiGuaJian(Human human, bool notify)
        {
            HumanStateExt ext;
            if (!HumanStateExtHelper.TryGetExt(human, out ext)) return;
            var list = ext.wutiGuajian;
            bool hadItems = list.Count > 0;
            while (list.Count > 0) Remove(human, list.Count - 1);
            UpdateState(human);
            if (notify && hadItems) Chat.TiShi(human.player.host, "已取消全部物体挂件");
            if (notify && hadItems) NotifyChanged(human);
        }

        internal static void DropLast(Human human)
        {
            var list = human.GetExt().wutiGuajian;
            if (list.Count > 0) Drop(human, list[list.Count - 1].id);
        }

        internal static bool Drop(Human human, int id)
        {
            if (!(NetGame.isServer || NetGame.isLocal) || human == null) return false;
            var list = human.GetExt().wutiGuajian;
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].id != id) continue;
                Remove(human, i);
                SyncAttachments(human);
                NotifyChanged(human);
                return true;
            }
            NotifyChanged(human);
            return false;
        }

        internal static void RequestAction(Human human, string action)
        {
            if (human != null && human.player != null && NetGame.isClient)
                Chat.SendYxModMsgClient(Chat.YxModMsgStr("itempendant"), human.player.netId + "|" + action);
        }

        internal static void NotifyChanged(Human human)
        {
            if (NetGame.isServer && NetGame.instance != null && human.player != null && human.player.host != null && !human.player.host.isLocal)
                Chat.SendYxModMsgServer(human.player.host, Chat.YxModMsgStr("itempendantlist"), ItemPendantMenu.Encode(ItemPendantMenu.Snapshot(human)));
        }

        internal static void DetachHuman(Human human)
        {
            HumanStateExt ext;
            if (!HumanStateExtHelper.TryGetExt(human, out ext)) return;
            Human carrier = ext.wutiCarrier;
            if (carrier == null) return;
            var list = carrier.GetExt().wutiGuajian;
            for (int i = list.Count - 1; i >= 0; i--)
                if (list[i].human == human) Remove(carrier, i);
            SyncAttachments(carrier);
            NotifyChanged(carrier);
        }

        private static void Remove(Human carrier, int index)
        {
            var list = carrier.GetExt().wutiGuajian;
            Attachment item = list[index];
            list.RemoveAt(index);
            UpdateState(carrier);
            if (item.human != null) item.human.GetExt().wutiCarrier = null;
            for (int i = 0; i < item.bodies.Length; i++)
            {
                Rigidbody rb = item.bodies[i];
                if (rb == null) continue;
                rb.isKinematic = item.kinematic[i];
                rb.velocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
                rb.WakeUp();
            }
            if (item.human != null) YxMod.enThrowing(item.human, true);
            RestoreCollisions(item);
        }

        private static void RestoreCollisions(Attachment item)
        {
            var targets = UnityEngine.Object.FindObjectsOfType<Collider>();
            foreach (var a in item.colliders)
                foreach (var b in targets) HumanCollision.RestorePair(a, b);
        }

        [Obfuscation(Exclude = true, Feature = "renaming,hidemethods", ApplyToMembers = true)]
        [HarmonyPatch(typeof(Human))]
        internal static class HumanLifecyclePatch
        {
            [HarmonyPrefix, HarmonyPatch(nameof(Human.SetPosition))]
            private static void BeforeTeleport(Human __instance)
            {
                if (NetGame.isServer || NetGame.isLocal) DetachHuman(__instance);
            }

            [HarmonyPostfix, HarmonyPatch(nameof(Human.SetPosition))]
            private static void AfterTeleport(Human __instance)
            {
                HumanCollision.Invalidate(__instance);
                SyncAttachments(__instance);
            }

            [HarmonyPrefix, HarmonyPatch("OnDisable")]
            private static void BeforeLeave(Human __instance)
            {
                HumanCollision.Invalidate(__instance);
                DetachHuman(__instance);
                QuXiaoWuTiGuaJian(__instance, false);
            }
        }
    }
}
