using System;
using System.Collections.Generic;
using System.Reflection;
using Multiplayer;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace YxModDll.Mod
{
    // Keep network identities alive: deleting them changes the original game's
    // state layout. An unrecoverable assembly is instead parked and disabled.
    [Obfuscation(Exclude = true, Feature = "renaming,hidemethods", ApplyToMembers = true)]
    internal static class ConnectedBodyRescue
    {
        private const int IncidentLimit = 3;
        private const float IncidentWindow = 2f;
        private const float RetryWindow = 15f;
        private const int RecoveryLimit = 2;
        private const float CheckInterval = 0.25f;
        private const float VerificationTime = 2f;
        private const float SpeedLimitSquared = 90000f;
        private const float SpinLimitSquared = 10000f;
        private static readonly Dictionary<Rigidbody, AssemblyState> owners = new Dictionary<Rigidbody, AssemblyState>();
        private static readonly Dictionary<Rigidbody, BodyState> bodies = new Dictionary<Rigidbody, BodyState>();
        private static List<AssemblyState> assemblies = new List<AssemblyState>();
        private static Joint[] joints = new Joint[0];
        private static readonly FieldInfo angularLimitJoint = typeof(HumanAPI.AngularJoint).GetField("limitJoint", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo controlledJoint = typeof(HumanAPI.JointImplementation).GetField("joint", BindingFlags.Instance | BindingFlags.NonPublic);
        private static HumanAPI.Level capturedLevel;
        private static float nextDiscovery, nextCheck;
        private static bool wasEnabled, subscribed;

        private sealed class BodyState
        {
            internal Rigidbody Body;
            internal NetBody Net;
            internal Vector3 HomePosition, TargetPosition;
            internal Quaternion HomeRotation, TargetRotation;
            internal bool Kinematic, Collisions, NetworkEnabled, HasHome, ActiveSelf;
        }

        private sealed class Link
        {
            internal Joint Joint;
            internal Rigidbody Owner, Other;
            internal Type Type;
            internal Vector3 Anchor, ConnectedAnchor;
            internal bool HasOther, AutoConfigure;
            internal float DistanceLimit;
        }

        private sealed class AssemblyState
        {
            internal readonly List<BodyState> Bodies = new List<BodyState>();
            internal readonly List<Link> Links = new List<Link>();
            internal float IncidentStart, LastRecovery = -100f, LastFaultRecovery = -100f, VerifyUntil;
            internal Vector3 RespawnOffset;
            internal int Incidents, Recoveries, HoldFrames;
            internal bool HasInternalJoint;
            internal bool Pending, PendingRespawn, Recovering, Verifying, Removed;
            internal string Reason;
        }

        private static bool Authority => !NetGame.isClient && (NetGame.isServer || NetGame.isLocal) &&
            (ReplayRecorder.instance == null || !ReplayRecorder.isPlaying);
        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        private static bool Finite(Vector3 value) => Finite(value.x) && Finite(value.y) && Finite(value.z);
        private static bool Finite(Quaternion value) => Finite(value.x) && Finite(value.y) && Finite(value.z) && Finite(value.w) &&
            value.x * value.x + value.y * value.y + value.z * value.z + value.w * value.w > 0.01f;
        private static bool HumanBody(Rigidbody body) => body != null && body.GetComponentInParent<Human>() != null;

        internal static bool BlocksForce(Rigidbody body)
        {
            AssemblyState assembly;
            return body != null && owners.TryGetValue(body, out assembly) && assembly.Removed && Authority;
        }

        internal static bool AllowRespawn(NetBody body, Vector3 offset, bool enabled)
        {
            if (body == null) return true;
            Rigidbody rigid = body.RigidBody != null ? body.RigidBody : body.GetComponent<Rigidbody>();
            // Level/checkpoint resets must keep their original synchronous order.
            // Only the automatic void path below schedules a connected respawn.
            return !BlocksForce(rigid);
        }

        internal static bool AllowAutomaticRespawn(NetBody body, bool enabled)
        {
            if (!enabled || !Authority || body == null || !body.respawn ||
                !(body.transform.position.y < body.despawnHeight)) return true;
            Rigidbody rigid = body.RigidBody != null ? body.RigidBody : body.GetComponent<Rigidbody>();
            if (BlocksForce(rigid)) return false;
            if (rigid == null || HumanBody(rigid)) return true;
            AssemblyState assembly;
            if (!owners.TryGetValue(rigid, out assembly))
            {
                Discover();
                if (!owners.TryGetValue(rigid, out assembly)) return true;
            }
            if (!assembly.HasInternalJoint || assembly.Recovering) return true;
            Vector3 offset = Vector3.up * body.respawnHeight;
            if (!Finite(offset)) { Incident(assembly, "无效复活偏移"); return false; }
            if (!assembly.Pending)
            {
                assembly.Pending = assembly.PendingRespawn = true;
                assembly.RespawnOffset = offset;
                assembly.Reason = "连接组同步复活";
            }
            // Individual parts can already be hidden when the chassis reaches
            // its despawn height. Reset the complete cached assembly next tick.
            return false;
        }

        internal static void Report(Rigidbody body, string reason, bool enabled)
        {
            if (!enabled || !Authority || body == null || HumanBody(body)) return;
            AssemblyState assembly;
            if (!owners.TryGetValue(body, out assembly))
            {
                if (body.isKinematic) return;
                Discover();
                if (!owners.TryGetValue(body, out assembly)) return;
            }
            Incident(assembly, reason);
        }

        private static void Incident(AssemblyState assembly, string reason)
        {
            if (!assembly.HasInternalJoint || assembly.Removed || assembly.Recovering || assembly.Pending) return;
            float now = Time.unscaledTime;
            if (now - assembly.IncidentStart > IncidentWindow)
            {
                assembly.IncidentStart = now;
                assembly.Incidents = 0;
            }
            if (++assembly.Incidents < IncidentLimit) return;
            assembly.Reason = reason;
            assembly.Pending = true;
        }

        internal static void Tick(bool enabled)
        {
            if (!subscribed)
            {
                SceneManager.sceneUnloaded += SceneUnloaded;
                subscribed = true;
            }
            bool authority = Authority;
            HumanAPI.Level level = Game.currentLevel;
            bool firstTickInLevel = authority && level != null && level != capturedLevel;
            if (firstTickInLevel) capturedLevel = level;
            enabled = enabled && authority;
            if (!enabled)
            {
                if (wasEnabled)
                    foreach (AssemblyState assembly in assemblies)
                    {
                        if (assembly.Recovering) Release(assembly, false);
                        assembly.Verifying = false;
                        assembly.Pending = false;
                        assembly.PendingRespawn = false;
                        assembly.Incidents = 0;
                    }
                // Some joint-driven parts have no NetBody spawn pose. Record them
                // at level entry even when the player plans to enable rescue later.
                if (firstTickInLevel) Discover();
                wasEnabled = false;
                return;
            }
            if (!wasEnabled) nextDiscovery = nextCheck = 0f;
            wasEnabled = true;
            if (firstTickInLevel || Time.unscaledTime >= nextDiscovery || assemblies.Exists(assembly => assembly.Pending)) Discover();

            // Run from the main FixedUpdate, not inside an OnJointBreak or
            // force callback while PhysX may still be processing its islands.
            foreach (AssemblyState assembly in assemblies)
            {
                if (assembly.Removed) { MaintainRemoval(assembly); continue; }
                if (assembly.Pending)
                {
                    assembly.Pending = false;
                    bool respawn = assembly.PendingRespawn;
                    Vector3 offset = respawn ? assembly.RespawnOffset : Vector3.zero;
                    assembly.PendingRespawn = false;
                    if (!respawn)
                    {
                        if (Time.unscaledTime - assembly.LastFaultRecovery > RetryWindow) assembly.Recoveries = 0;
                        if (++assembly.Recoveries > RecoveryLimit)
                        {
                            Remove(assembly, "恢复后仍反复异常");
                            continue;
                        }
                        assembly.LastFaultRecovery = Time.unscaledTime;
                    }
                    assembly.LastRecovery = Time.unscaledTime;
                    try { Recover(assembly, offset); }
                    catch (Exception error) { Remove(assembly, "恢复失败: " + error.Message); }
                }
                else if (assembly.Recovering)
                {
                    if (--assembly.HoldFrames <= 0) Release(assembly);
                    else Place(assembly);
                }
                else if (assembly.Verifying)
                {
                    string problem = FindProblem(assembly, true);
                    if (problem != null)
                    {
                        assembly.Verifying = false;
                        assembly.Pending = true;
                        assembly.Reason = "恢复观察失败: " + problem;
                    }
                    else if (Time.unscaledTime >= assembly.VerifyUntil)
                    {
                        assembly.Verifying = false;
                        Debug.LogWarning("[YxMod] 物品拉丝救援完成: " + Label(assembly) + "，刚体=" + assembly.Bodies.Count + "，连接与速度观察通过");
                        Notify(assembly, false);
                    }
                }
            }
            if (Time.unscaledTime < nextCheck) return;
            nextCheck = Time.unscaledTime + CheckInterval;
            foreach (AssemblyState assembly in assemblies)
            {
                if (!assembly.HasInternalJoint || assembly.Removed || assembly.Recovering || assembly.Verifying || assembly.Pending) continue;
                string reason = FindProblem(assembly, Time.unscaledTime - assembly.LastRecovery <= RetryWindow);
                if (reason != null) Incident(assembly, reason);
            }
        }

        private static void SceneUnloaded(Scene scene)
        {
            // All state is scene-local. Never carry a removed vehicle or its
            // incident budget into another level with newly spawned objects.
            if (capturedLevel == null || capturedLevel.gameObject.scene == scene) capturedLevel = null;
            var keep = new List<AssemblyState>();
            owners.Clear();
            var dead = new List<Rigidbody>();
            foreach (var pair in bodies)
                if (pair.Key == null || pair.Key.gameObject.scene == scene) dead.Add(pair.Key);
            foreach (Rigidbody body in dead) bodies.Remove(body);
            foreach (AssemblyState assembly in assemblies)
            {
                bool alive = false;
                foreach (BodyState body in assembly.Bodies)
                    if (body.Body != null && body.Body.gameObject.scene != scene) { alive = true; owners[body.Body] = assembly; }
                if (alive) keep.Add(assembly);
            }
            assemblies = keep;
            nextDiscovery = 0f;
        }

        private static void Discover()
        {
            nextDiscovery = Time.unscaledTime + 2f;
            Rigidbody[] active = UnityEngine.Object.FindObjectsOfType<Rigidbody>();
            var found = new List<Rigidbody>(active);
            var selected = new HashSet<Rigidbody>(active);
            // NetBody.manageActive hides parts below the despawn height. They
            // still belong to their mechanism and must not vanish from this cache.
            foreach (BodyState state in bodies.Values)
                if (state.Body != null && state.Body.gameObject.scene.isLoaded && selected.Add(state.Body)) found.Add(state.Body);
            foreach (Rigidbody root in active)
            {
                if (root.isKinematic || HumanBody(root)) continue;
                Rigidbody parent = MechanicalParent(root);
                if (parent != null && !parent.isKinematic && !HumanBody(parent)) continue;
                foreach (Rigidbody child in root.GetComponentsInChildren<Rigidbody>(true))
                {
                    if (!child.gameObject.activeInHierarchy && !bodies.ContainsKey(child))
                    {
                        NetBody net = child.GetComponent<NetBody>();
                        if (net == null || !net.manageActive || !Finite(net.startRot)) continue;
                    }
                    if (selected.Add(child)) found.Add(child);
                }
            }
            var previousLinks = new Dictionary<Joint, Link>();
            var knownLinks = new List<Link>();
            foreach (AssemblyState assembly in assemblies)
                foreach (Link link in assembly.Links)
                {
                    knownLinks.Add(link);
                    if (link.Joint != null) previousLinks[link.Joint] = link;
                }
            var adjacent = new Dictionary<Rigidbody, List<Rigidbody>>();
            var roots = new Dictionary<RespawnRoot, List<Rigidbody>>();
            foreach (Rigidbody body in found)
            {
                AssemblyState old;
                if (HumanBody(body)) continue;
                if (owners.TryGetValue(body, out old) && (old.Removed || old.Recovering)) continue;
                NetBody net = body.GetComponent<NetBody>();
                BodyState previous;
                bool knownDynamic = bodies.TryGetValue(body, out previous) && !previous.Kinematic;
                Rigidbody parent = MechanicalParent(body);
                bool nested = parent != null && !parent.isKinematic && !HumanBody(parent);
                bool hidden = !body.gameObject.activeInHierarchy && net != null && net.manageActive && Finite(net.startRot);
                if (body.isKinematic && !(net != null && net.HandlingReset && !net.IsKinematic) && !knownDynamic && !nested && !hidden) continue;
                adjacent[body] = new List<Rigidbody>();
                if (!bodies.ContainsKey(body)) bodies.Add(body, Capture(body));
                RespawnRoot root = body.GetComponentInParent<RespawnRoot>();
                if (root != null)
                {
                    List<Rigidbody> list;
                    if (!roots.TryGetValue(root, out list)) roots.Add(root, list = new List<Rigidbody>());
                    list.Add(body);
                }
            }
            var allJoints = new List<Joint>(UnityEngine.Object.FindObjectsOfType<Joint>());
            var jointSet = new HashSet<Joint>(allJoints);
            foreach (Rigidbody body in adjacent.Keys)
            {
                foreach (Joint joint in body.GetComponents<Joint>())
                    if (jointSet.Add(joint)) allJoints.Add(joint);
                Rigidbody parent = MechanicalParent(body);
                if (parent != null && adjacent.ContainsKey(parent))
                {
                    adjacent[body].Add(parent);
                    adjacent[parent].Add(body);
                }
            }
            // AngularJoint creates/removes an auxiliary limit joint as it moves.
            // Its lifetime is not evidence that the mechanism lost a connection.
            var temporaryLimits = TemporaryLimits();
            allJoints.RemoveAll(joint => temporaryLimits.Contains(joint));
            joints = allJoints.ToArray();
            // Hierarchy and RespawnRoot preserve reset membership. Rescue also
            // requires a physical joint between two bodies in the group.
            var jointOwners = new HashSet<Rigidbody>();
            foreach (Joint joint in joints)
            {
                if (joint == null || joint.connectedBody == null) continue;
                Rigidbody first = joint.GetComponent<Rigidbody>(), second = joint.connectedBody;
                if (first == null || first == second || !adjacent.ContainsKey(first) || !adjacent.ContainsKey(second)) continue;
                adjacent[first].Add(second);
                adjacent[second].Add(first);
                jointOwners.Add(first);
            }
            // A broken joint must not turn one faulty mechanism into several
            // new objects with fresh retry budgets. Retain its original members.
            foreach (Link link in knownLinks)
            {
                if (link.Owner == null || link.Other == null || link.Owner == link.Other || !adjacent.ContainsKey(link.Owner) || !adjacent.ContainsKey(link.Other)) continue;
                if (link.Joint != null && link.Joint.connectedBody != null && link.Joint.connectedBody != link.Other) continue;
                adjacent[link.Owner].Add(link.Other);
                adjacent[link.Other].Add(link.Owner);
                jointOwners.Add(link.Owner);
            }
            // RespawnRoot is the game's own reset boundary, not an arbitrary
            // transform ancestor that could contain an entire workshop map.
            foreach (List<Rigidbody> list in roots.Values)
                for (int i = 1; i < list.Count; i++)
                {
                    adjacent[list[0]].Add(list[i]);
                    adjacent[list[i]].Add(list[0]);
                }
            var oldOwners = new Dictionary<Rigidbody, AssemblyState>(owners);
            var next = new List<AssemblyState>();
            owners.Clear();
            foreach (AssemblyState old in assemblies)
                if (old.Removed || old.Recovering)
                {
                    bool alive = false;
                    foreach (BodyState body in old.Bodies)
                        if (body.Body != null) { owners[body.Body] = old; alive = true; }
                    if (alive) next.Add(old);
                }
            var visited = new HashSet<Rigidbody>();
            foreach (Rigidbody seed in adjacent.Keys)
            {
                if (!visited.Add(seed)) continue;
                var members = new List<Rigidbody>();
                bool hasInternalJoint = false;
                var queue = new Queue<Rigidbody>(); queue.Enqueue(seed);
                while (queue.Count > 0)
                {
                    Rigidbody body = queue.Dequeue(); members.Add(body);
                    if (!hasInternalJoint) hasInternalJoint = jointOwners.Contains(body);
                    foreach (Rigidbody neighbor in adjacent[body])
                        if (visited.Add(neighbor)) queue.Enqueue(neighbor);
                }
                AssemblyState old;
                oldOwners.TryGetValue(seed, out old);
                bool same = old != null && old.HasInternalJoint == hasInternalJoint && old.Bodies.Count == members.Count;
                if (same)
                    foreach (Rigidbody body in members)
                    {
                        AssemblyState other;
                        if (!oldOwners.TryGetValue(body, out other) || other != old) { same = false; break; }
                    }
                AssemblyState assembly = same ? old : new AssemblyState { HasInternalJoint = hasInternalJoint };
                if (!same)
                {
                    foreach (Rigidbody body in members)
                    {
                        assembly.Bodies.Add(bodies[body]);
                        AssemblyState previous;
                        if (hasInternalJoint && oldOwners.TryGetValue(body, out previous) && previous.HasInternalJoint)
                        {
                            assembly.Incidents = Math.Max(assembly.Incidents, previous.Incidents);
                            assembly.IncidentStart = Math.Max(assembly.IncidentStart, previous.IncidentStart);
                            assembly.Recoveries = Math.Max(assembly.Recoveries, previous.Recoveries);
                            assembly.LastRecovery = Math.Max(assembly.LastRecovery, previous.LastRecovery);
                            assembly.LastFaultRecovery = Math.Max(assembly.LastFaultRecovery, previous.LastFaultRecovery);
                            assembly.Pending |= previous.Pending;
                            if (previous.PendingRespawn) { assembly.PendingRespawn = true; assembly.RespawnOffset = previous.RespawnOffset; }
                            assembly.Verifying |= previous.Verifying;
                            assembly.VerifyUntil = Math.Max(assembly.VerifyUntil, previous.VerifyUntil);
                            assembly.Reason = previous.Reason;
                        }
                    }
                    assembly.Bodies.Sort((a, b) => Depth(a.Body.transform).CompareTo(Depth(b.Body.transform)));
                }
                foreach (Rigidbody body in members) owners[body] = assembly;
                next.Add(assembly);
            }
            assemblies = next;
            foreach (AssemblyState assembly in assemblies)
                if (!assembly.Removed && !assembly.Recovering) assembly.Links.Clear();
            // One pass over current joints also picks up joints recreated by
            // RestartableRigid, without expanding an existing stretch limit.
            foreach (Joint joint in joints)
            {
                if (joint == null || HumanBody(joint.connectedBody)) continue;
                Rigidbody body = joint.GetComponent<Rigidbody>();
                AssemblyState first, second;
                if (body == null || !owners.TryGetValue(body, out first) || first.Removed || first.Recovering) continue;
                if (joint.connectedBody != null && owners.TryGetValue(joint.connectedBody, out second) && first != second) continue;
                Link link;
                if (!previousLinks.TryGetValue(joint, out link) || joint.connectedBody != null && link.Other != joint.connectedBody)
                {
                    ConfigurableJoint configurable = joint as ConfigurableJoint;
                    SpringJoint spring = joint as SpringJoint;
                    float allowance = 12f;
                    Vector3 a = joint.transform.TransformPoint(joint.anchor);
                    Vector3 b = joint.connectedBody != null ? joint.connectedBody.transform.TransformPoint(joint.connectedAnchor) : joint.connectedAnchor;
                    if (Finite(a) && Finite(b)) allowance = Mathf.Max(allowance, Vector3.Distance(a, b) * 4f);
                    if (configurable != null) allowance = Mathf.Max(allowance, configurable.linearLimit.limit * 4f);
                    if (spring != null) allowance = Mathf.Max(allowance, spring.maxDistance * 4f);
                    if (configurable != null && configurable.xMotion == ConfigurableJointMotion.Free &&
                        configurable.yMotion == ConfigurableJointMotion.Free && configurable.zMotion == ConfigurableJointMotion.Free) allowance = float.PositiveInfinity;
                    link = new Link { Joint = joint, Owner = body, Other = joint.connectedBody, HasOther = joint.connectedBody != null,
                        Type = joint.GetType(), Anchor = joint.anchor, ConnectedAnchor = joint.connectedAnchor,
                        AutoConfigure = joint.autoConfigureConnectedAnchor, DistanceLimit = allowance };
                }
                first.Links.Add(link);
            }
            foreach (Link link in knownLinks)
            {
                if (link.Joint != null) continue;
                AssemblyState assembly;
                if (!(link.Owner != null && owners.TryGetValue(link.Owner, out assembly)) &&
                    !(link.Other != null && owners.TryGetValue(link.Other, out assembly))) continue;
                if (!assembly.Removed && !assembly.Recovering) assembly.Links.Add(link);
            }
            var stale = new List<Rigidbody>();
            foreach (Rigidbody body in bodies.Keys) if (body == null || !owners.ContainsKey(body)) stale.Add(body);
            foreach (Rigidbody body in stale) bodies.Remove(body);
        }

        private static int Depth(Transform transform)
        {
            int depth = 0;
            while (transform.parent != null) { transform = transform.parent; depth++; }
            return depth;
        }

        private static HashSet<Joint> TemporaryLimits()
        {
            var result = new HashSet<Joint>();
            var controls = new HashSet<HumanAPI.AngularJoint>(UnityEngine.Object.FindObjectsOfType<HumanAPI.AngularJoint>());
            foreach (BodyState state in bodies.Values)
                if (state.Body != null && !state.Body.gameObject.activeInHierarchy)
                    foreach (HumanAPI.AngularJoint control in state.Body.GetComponentsInChildren<HumanAPI.AngularJoint>(true)) controls.Add(control);
            foreach (HumanAPI.AngularJoint control in controls)
            {
                Joint limit = angularLimitJoint != null ? angularLimitJoint.GetValue(control) as Joint : null;
                if (limit != null) result.Add(limit);
                Joint main = controlledJoint != null ? controlledJoint.GetValue(control) as Joint : null;
                if (main == null) continue;
                // Destroy is deferred: a retired limit can still be returned by
                // GetComponents after its controller has cleared/replaced the
                // field. Recognize that native auxiliary layout as well.
                foreach (ConfigurableJoint candidate in main.GetComponents<ConfigurableJoint>())
                    if (candidate != main && candidate.connectedBody == main.connectedBody &&
                        (candidate.anchor - main.anchor).sqrMagnitude < 0.0001f &&
                        (candidate.connectedAnchor - main.connectedAnchor).sqrMagnitude < 0.0001f &&
                        candidate.xMotion == ConfigurableJointMotion.Free && candidate.yMotion == ConfigurableJointMotion.Free &&
                        candidate.zMotion == ConfigurableJointMotion.Free && candidate.angularXMotion == ConfigurableJointMotion.Limited &&
                        candidate.angularYMotion == ConfigurableJointMotion.Free && candidate.angularZMotion == ConfigurableJointMotion.Free)
                        result.Add(candidate);
            }
            return result;
        }

        private static Rigidbody MechanicalParent(Rigidbody body)
        {
            Transform parent = body.transform.parent;
            while (parent != null)
            {
                Rigidbody found = parent.GetComponent<Rigidbody>();
                if (found != null) return found;
                parent = parent.parent;
            }
            return null;
        }

        private static BodyState Capture(Rigidbody body)
        {
            NetBody net = body.GetComponent<NetBody>();
            bool netHome = net != null && Finite(net.startPos) && Finite(net.startRot);
            Vector3 position = netHome ? net.startPos : body.position;
            Quaternion rotation = netHome ? net.startRot : body.rotation;
            return new BodyState {
                Body = body, Net = net, HomePosition = position, HomeRotation = rotation,
                HasHome = Finite(position) && Finite(rotation),
                Kinematic = net != null && (net.HandlingReset || !body.gameObject.activeInHierarchy) ? net.IsKinematic : body.isKinematic,
                Collisions = net != null && net.HandlingReset || body.detectCollisions,
                NetworkEnabled = net != null && net.enabled,
                ActiveSelf = body.gameObject.activeSelf || netHome && net.manageActive
            };
        }

        private static string FindProblem(AssemblyState assembly, bool checkConnections = false)
        {
            bool active = false;
            foreach (BodyState state in assembly.Bodies)
                if (state.Body != null && state.Body.gameObject.activeInHierarchy) { active = true; break; }
            if (!active) return null;
            if (checkConnections)
                foreach (Link link in assembly.Links)
                    if (link.Owner == null || link.HasOther && link.Other == null || link.Joint == null || link.Joint.connectedBody != link.Other)
                        return "连接件丢失";
            foreach (BodyState state in assembly.Bodies)
            {
                Rigidbody body = state.Body;
                if (body == null) continue;
                if (state.ActiveSelf && !body.gameObject.activeSelf && state.Net != null && state.Net.manageActive) return "连接部件被虚空隐藏";
                if (state.Net != null && state.Net.HandlingReset) return null;
                if (!Finite(body.position) || !Finite(body.rotation) || !Finite(body.velocity) || !Finite(body.angularVelocity)) return "非有限刚体状态";
                if (body.velocity.sqrMagnitude > SpeedLimitSquared || body.angularVelocity.sqrMagnitude > SpinLimitSquared) return "异常刚体速度";
                state.Kinematic = body.isKinematic;
                state.Collisions = body.detectCollisions;
                state.NetworkEnabled = state.Net != null && state.Net.enabled;
            }
            foreach (Link link in assembly.Links)
            {
                if (link.Joint == null || link.HasOther && link.Other == null || link.Joint.connectedBody != link.Other) continue;
                Vector3 a = link.Joint.transform.TransformPoint(link.Joint.anchor);
                Vector3 b = link.Other != null ? link.Other.transform.TransformPoint(link.Joint.connectedAnchor) : link.Joint.connectedAnchor;
                if (!Finite(a) || !Finite(b) || (a - b).sqrMagnitude > link.DistanceLimit * link.DistanceLimit) return "连接件拉伸";
            }
            return null;
        }

        private static void Recover(AssemblyState assembly, Vector3 offset)
        {
            foreach (BodyState body in assembly.Bodies)
                if (body.Body != null && !body.HasHome) { Remove(assembly, "没有有效复位位置"); return; }
            assembly.Recovering = true;
            assembly.Verifying = false;
            assembly.HoldFrames = 6;
            assembly.Incidents = 0;
            var reactivated = new HashSet<Rigidbody>();
            foreach (BodyState state in assembly.Bodies)
            {
                Rigidbody body = state.Body;
                if (body == null) continue;
                if (!body.gameObject.activeInHierarchy) reactivated.Add(body);
                GrabManager.Release(body.gameObject);
                if (body.gameObject.activeInHierarchy) body.velocity = body.angularVelocity = Vector3.zero;
                body.isKinematic = true;
                body.detectCollisions = false;
                if (state.Net != null) state.Net.enabled = false;
                state.TargetPosition = state.HomePosition + offset;
                state.TargetRotation = state.HomeRotation;
            }
            Place(assembly);
            foreach (BodyState state in assembly.Bodies)
                if (state.Body != null && state.ActiveSelf && !state.Body.gameObject.activeSelf) state.Body.gameObject.SetActive(true);
            // Only release joints crossing into a player. Keep the vehicle's
            // hinges, suspension and other internal mechanical joints intact.
            foreach (Joint joint in joints)
            {
                if (joint == null || joint.connectedBody == null) continue;
                Rigidbody first = joint.GetComponent<Rigidbody>(), other = joint.connectedBody;
                AssemblyState owner;
                if (HumanBody(first) && owners.TryGetValue(other, out owner) && owner == assembly ||
                    first != null && owners.TryGetValue(first, out owner) && owner == assembly && HumanBody(other))
                    UnityEngine.Object.Destroy(joint);
            }
            var resetters = new HashSet<RestartableRigid>();
            foreach (BodyState state in assembly.Bodies)
            {
                if (state.Body == null) continue;
                RestartableRigid resetter = state.Body.GetComponentInParent<RestartableRigid>();
                if (resetter == null || !resetter.isActiveAndEnabled || !resetters.Add(resetter)) continue;
                bool ownsAll = true;
                foreach (Rigidbody member in resetter.GetComponentsInChildren<Rigidbody>(true))
                {
                    AssemblyState owner;
                    if (!owners.TryGetValue(member, out owner) || owner != assembly) { ownsAll = false; break; }
                }
                if (ownsAll) resetter.Reset(offset);
            }
            foreach (BodyState state in assembly.Bodies)
            {
                if (state.Body == null || state.Net == null) continue;
                state.Net.Respawn(offset);
                state.Net.SetVisible(true);
                state.TargetPosition = state.Net.transform.position;
                state.TargetRotation = state.Net.transform.rotation;
                if (!Finite(state.TargetPosition) || !Finite(state.TargetRotation)) throw new InvalidOperationException("无效复位状态");
            }
            Place(assembly);
            if (!RestoreLinkReferences(assembly, reactivated)) { Remove(assembly, "原版重建后仍缺失连接件，无法完整恢复"); return; }
            // NetBody.Respawn moves the lever. The gearbox's own respawn callback
            // also clears its latched gear before its next physics update.
            foreach (HumanAPI.Gearbox gearbox in UnityEngine.Object.FindObjectsOfType<HumanAPI.Gearbox>())
            {
                if (gearbox.joint == null) continue;
                Rigidbody lever = gearbox.joint.GetComponent<Rigidbody>();
                AssemblyState owner;
                if (lever != null && owners.TryGetValue(lever, out owner) && owner == assembly)
                    gearbox.Respawn(offset);
            }
            Debug.LogWarning("[YxMod] 物品拉丝救援开始: " + Label(assembly) + "，刚体=" + assembly.Bodies.Count + "，原因=" + assembly.Reason);
        }

        private static bool RestoreLinkReferences(AssemblyState assembly, HashSet<Rigidbody> reactivated = null)
        {
            HashSet<Joint> temporaryLimits = null;
            var controls = new Dictionary<Joint, HumanAPI.JointImplementation>();
            if (reactivated != null && reactivated.Count != 0 && controlledJoint != null)
                foreach (HumanAPI.JointImplementation control in UnityEngine.Object.FindObjectsOfType<HumanAPI.JointImplementation>())
                {
                    Joint main = controlledJoint.GetValue(control) as Joint;
                    if (main != null) controls[main] = control;
                }
            // RestartableRigid may recreate a joint. Bind to that original
            // implementation's replacement; do not synthesize an incomplete joint.
            foreach (Link link in assembly.Links)
            {
                if (link.Owner == null || link.HasOther && link.Other == null) return false;
                bool rebuiltActor = reactivated != null && (reactivated.Contains(link.Owner) || link.Other != null && reactivated.Contains(link.Other));
                if (link.Joint != null && rebuiltActor)
                {
                    // Hidden actors recreate their native constraints on activation.
                    // Rebuild those at the restored poses; controlled joints must
                    // use their own factory to retain non-zero angular centres.
                    HumanAPI.JointImplementation control;
                    if (controls.TryGetValue(link.Joint, out control))
                    {
                        bool kinematic = link.Owner.isKinematic;
                        try
                        {
                            // Native SetValue updates the creation pose only for
                            // a dynamic body. Collisions remain off throughout.
                            link.Owner.isKinematic = false;
                            control.DestroyMainJoint();
                            control.ResetState(Game.instance != null ? Game.instance.currentCheckpointNumber : 0, 0);
                            link.Joint = controlledJoint.GetValue(control) as Joint;
                        }
                        finally { link.Owner.isKinematic = kinematic; }
                    }
                    else if (link.HasOther)
                    {
                        link.Joint.autoConfigureConnectedAnchor = false;
                        link.Joint.connectedBody = null;
                        link.Joint.connectedBody = link.Other;
                        link.Joint.anchor = link.Anchor;
                        link.Joint.connectedAnchor = link.ConnectedAnchor;
                        link.Joint.autoConfigureConnectedAnchor = link.AutoConfigure;
                    }
                }
                // Reconnecting an intact ConfigurableJoint changes its implicit
                // angular reference frame. Keep it, including native drive/limit
                // coordinates; otherwise a bucket can be driven below its stop.
                if (link.Joint != null && link.HasOther && link.Joint.connectedBody == null)
                {
                    link.Joint.autoConfigureConnectedAnchor = false;
                    link.Joint.connectedBody = link.Other;
                    link.Joint.anchor = link.Anchor;
                    link.Joint.connectedAnchor = link.ConnectedAnchor;
                    link.Joint.autoConfigureConnectedAnchor = link.AutoConfigure;
                }
                // Reactivating a hidden rigidbody can auto-configure its anchor
                // while its neighbours are still in transit. Restore the saved
                // positions without resetting the joint's angular reference.
                if (link.Joint != null && link.Joint.connectedBody == link.Other &&
                    (link.Joint.anchor != link.Anchor || link.Joint.connectedAnchor != link.ConnectedAnchor))
                {
                    link.Joint.autoConfigureConnectedAnchor = false;
                    link.Joint.anchor = link.Anchor;
                    link.Joint.connectedAnchor = link.ConnectedAnchor;
                    link.Joint.autoConfigureConnectedAnchor = link.AutoConfigure;
                }
                if (link.Joint != null && link.Joint.connectedBody == link.Other) continue;
                Joint replacement = null;
                if (temporaryLimits == null) temporaryLimits = TemporaryLimits();
                foreach (Joint candidate in link.Owner.GetComponents<Joint>())
                    if (!temporaryLimits.Contains(candidate) && candidate.GetType() == link.Type && candidate.connectedBody == link.Other &&
                        (candidate.anchor - link.Anchor).sqrMagnitude < 0.0001f)
                    {
                        if (replacement != null) return false;
                        replacement = candidate;
                    }
                if (replacement == null) return false;
                link.Joint = replacement;
            }
            return true;
        }

        private static void Place(AssemblyState assembly)
        {
            foreach (BodyState state in assembly.Bodies)
            {
                if (state.Body == null) continue;
                state.Body.transform.position = state.TargetPosition;
                state.Body.transform.rotation = state.TargetRotation;
                if (!state.Body.gameObject.activeInHierarchy) continue;
                state.Body.position = state.TargetPosition;
                state.Body.rotation = state.TargetRotation;
                state.Body.velocity = state.Body.angularVelocity = Vector3.zero;
            }
            // The original Level keeps positions for sleeping nested rigidbodies.
            // Without refreshing them, LateUpdate can move restored wheels back.
            if (Game.currentLevel != null)
                foreach (BodyState state in assembly.Bodies)
                    if (state.Body != null && state.Body.gameObject.activeInHierarchy && state.Body.gameObject.scene == Game.currentLevel.gameObject.scene)
                        Game.currentLevel.ForceRecacheRigid(state.Body);
        }

        private static void Release(AssemblyState assembly, bool verify = true)
        {
            if (verify && !RestoreLinkReferences(assembly)) { Remove(assembly, "复位期间连接件丢失"); return; }
            assembly.Recovering = false;
            foreach (BodyState state in assembly.Bodies)
            {
                if (state.Body == null) continue;
                state.Body.velocity = state.Body.angularVelocity = Vector3.zero;
                state.Body.isKinematic = NetGame.isClient || state.Kinematic;
                state.Body.detectCollisions = state.Collisions;
                if (state.Net != null) state.Net.enabled = state.NetworkEnabled;
                if (!state.Kinematic) state.Body.WakeUp();
            }
            assembly.Verifying = verify;
            assembly.VerifyUntil = Time.unscaledTime + VerificationTime;
        }

        private static void Remove(AssemblyState assembly, string reason)
        {
            assembly.Removed = true;
            assembly.Recovering = assembly.Verifying = assembly.Pending = false;
            float bottom = -1000f;
            foreach (BodyState state in assembly.Bodies)
                if (state.Net != null && Finite(state.Net.despawnHeight)) bottom = Mathf.Min(bottom, state.Net.despawnHeight - 100f);
            foreach (BodyState state in assembly.Bodies)
            {
                if (state.Body == null) continue;
                GrabManager.Release(state.Body.gameObject);
                state.Body.velocity = state.Body.angularVelocity = Vector3.zero;
                state.Body.isKinematic = true;
                state.Body.detectCollisions = false;
                state.TargetPosition = new Vector3(state.HasHome ? state.HomePosition.x : 0f, bottom, state.HasHome ? state.HomePosition.z : 0f);
                state.TargetRotation = state.HasHome ? state.HomeRotation : Quaternion.identity;
                if (state.Net != null) { state.Net.respawn = false; state.Net.enabled = false; }
            }
            Place(assembly);
            MaintainRemoval(assembly);
            Debug.LogWarning("[YxMod] 物品拉丝救援已临时移除故障连接组: " + Label(assembly) + "，刚体=" + assembly.Bodies.Count + "，原因=" + reason + "；重载地图后恢复");
            Notify(assembly, true);
        }

        private static void MaintainRemoval(AssemblyState assembly)
        {
            Place(assembly);
            foreach (BodyState state in assembly.Bodies)
            {
                if (state.Body == null) continue;
                state.Body.isKinematic = true;
                state.Body.detectCollisions = false;
                if (state.Net != null) { state.Net.respawn = false; state.Net.enabled = false; }
                if (state.Net != null) state.Net.SetVisible(false);
                foreach (Renderer renderer in state.Body.GetComponentsInChildren<Renderer>()) renderer.enabled = false;
            }
        }

        private static string Label(AssemblyState assembly)
        {
            foreach (BodyState body in assembly.Bodies) if (body.Body != null) return body.Body.name;
            return "已离开场景的物品";
        }

        private static void Notify(AssemblyState assembly, bool removed)
        {
            if (NetGame.instance == null || NetGame.instance.local == null) return;
            string name = Label(assembly).Replace("<", "＜").Replace(">", "＞");
            Chat.TiShi(NetGame.instance.local, (removed ? "物品救援失败，已整组隔离：" : "物品救援完成：") +
                name + "（" + assembly.Bodies.Count + " 部件）" + (removed ? "，重载地图恢复" : ""));
        }
    }
}
