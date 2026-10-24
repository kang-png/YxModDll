using System;
using System.Collections.Generic;
using Multiplayer;
using HumanAPI;
using UnityEngine;

namespace YxModDll.Mod
{
    // Runs on the authority's main thread, independently of the optional SafeForces patches.
    public sealed class CollisionRecovery : MonoBehaviour
    {
        public static CollisionRecovery Instance { get; private set; }
        private void Awake() { Instance = this; }
        private void OnDestroy() { if (Instance == this) Instance = null; }
        public static bool Enabled = false; // 暂停自动检测，不沿用之前保存的开启状态。
        private readonly Dictionary<Human, Pose> poses = new Dictionary<Human, Pose>();
        private readonly List<Human> stale = new List<Human>();
        private readonly CollisionRecoveryGate gate = new CollisionRecoveryGate();
        private Level level;
        private float nextCheck;

        private sealed class Pose
        {
            public Rigidbody[] bodies;
            public Vector3 lastHead;
            public bool wasAway;
            public float jumpedAt = -10f;
        }

        private void Update()
        {
            bool active = Enabled && !NetGame.isClient && (NetGame.isServer || NetGame.isLocal) &&
                (App.state == AppSate.PlayLevel || App.state == AppSate.ServerPlayLevel) &&
                Game.instance != null && Game.currentLevel != null && !ReplayRecorder.isPlaying;
            if (!active || level != Game.currentLevel)
            {
                poses.Clear();
                gate.Reset();
                level = active ? Game.currentLevel : null;
                nextCheck = Time.unscaledTime + 3f; // Ignore level entry and initial spawning.
                return;
            }
            float now = Time.unscaledTime;
            if (now < nextCheck) return;
            nextCheck = now + 0.25f;

            stale.Clear();
            foreach (var pair in poses)
                if (pair.Key == null || !Human.all.Contains(pair.Key)) stale.Add(pair.Key);
            foreach (Human human in stale) poses.Remove(human);

            int eligible = 0, collapsed = 0;
            bool invalid = false;
            Vector3 firstCollapsedHead = Vector3.zero;
            foreach (Human human in Human.all)
            {
                if (human == null || human.player == null || human.ragdoll == null ||
                    human.rigidbodies == null || human.state == HumanState.Dead || human.state == HumanState.Spawning) continue;
                eligible++;
                bool bad = Bad(human.transform.position) || Bad(human.transform.rotation);
                foreach (Rigidbody body in human.rigidbodies)
                    if (body != null && (Bad(body.position) || Bad(body.rotation) || Bad(body.velocity) || Bad(body.angularVelocity))) bad = true;
                invalid |= bad;
                if (bad) continue;

                Vector3 head = human.ragdoll.partHead.rigidbody.position;
                Pose pose;
                if (!poses.TryGetValue(human, out pose) || !ReferenceEquals(pose.bodies, human.rigidbodies))
                {
                    pose = Capture(human);
                    poses[human] = pose;
                }
                // A sudden return from outside the origin area, then an almost motionless overlapping pose.
                bool atOrigin = head.sqrMagnitude < 4f;
                if (pose.wasAway && atOrigin && (head - pose.lastHead).sqrMagnitude > 25f) pose.jumpedAt = now;
                if (atOrigin && now - pose.jumpedAt <= 2f && (head - pose.lastHead).sqrMagnitude < 0.0001f)
                {
                    if (collapsed == 0) firstCollapsedHead = head;
                    if ((head - firstCollapsedHead).sqrMagnitude < 0.0225f) collapsed++;
                }
                pose.wasAway = !atOrigin;
                pose.lastHead = head;
            }
            if (gate.Observe(now, eligible, collapsed, invalid))
                Recover(invalid ? "角色刚体出现 NaN/Infinity" : "多数玩家突然堆到原点并持续静止");
        }

        private static Pose Capture(Human human)
        {
            var pose = new Pose { bodies = human.rigidbodies };
            pose.lastHead = human.ragdoll.partHead.rigidbody.position;
            pose.wasAway = pose.lastHead.sqrMagnitude >= 4f;
            return pose;
        }

        private static bool CanRebuild => NetGame.instance != null && Game.instance != null && !ReplayRecorder.isPlaying;

        public void RespawnAll()
        {
            if (CanRebuild && !NetGame.isClient && (NetGame.isServer || NetGame.isLocal)) Recover("手动全员重生");
        }

        public void Respawn(Human target)
        {
            if (target != null && target.player != null && CanRebuild &&
                (!NetGame.isClient || target.player.isLocalPlayer)) Recover("手动个人重生", target);
        }

        private void Recover(string reason, Human target = null)
        {
            var targets = new List<NetPlayer>();
            foreach (Human human in target == null ? Human.all.ToArray() : new[] { target })
                if (human != null && human.player != null) targets.Add(human.player);
            int rebuilt = PlayerBodyRebuilder.Rebuild(targets.ToArray());
            if (target == null) poses.Clear(); else poses.Remove(target);
            Debug.LogWarning("[YxMod] 玩家身体重建: " + reason + "; 已处理 " + rebuilt + " 名玩家");
        }

        private static bool Bad(float value) { return float.IsNaN(value) || float.IsInfinity(value); }
        private static bool Bad(Vector3 value) { return Bad(value.x) || Bad(value.y) || Bad(value.z); }
        private static bool Bad(Quaternion value) { return Bad(value.x) || Bad(value.y) || Bad(value.z) || Bad(value.w); }
    }

    internal sealed class CollisionRecoveryGate
    {
        private float suspectSince = -1f;
        private float cooldownUntil;
        public void Reset() { suspectSince = -1f; cooldownUntil = 0f; }
        public bool Observe(float now, int eligible, int collapsed, bool invalid)
        {
            if (now < cooldownUntil) { suspectSince = -1f; return false; }
            bool pileup = eligible >= 2 && collapsed >= 2 && collapsed * 2 > eligible;
            if (!invalid && !pileup) { suspectSince = -1f; return false; }
            if (suspectSince < 0f) suspectSince = now;
            if (!invalid && now - suspectSince < 1f) return false;
            suspectSince = -1f;
            cooldownUntil = now + 15f;
            return true;
        }
    }
}
