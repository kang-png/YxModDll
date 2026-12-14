using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.Threading;
using HarmonyLib;
using Multiplayer;
using YxModDll.Patches;

namespace YxModDll.Mod
{
    // Keep the game's delta encoder, frame IDs, ACKs and client assignment.
    // Only queue ownership, wakeups and cooperative shutdown change.
    [Obfuscation(Exclude = true, Feature = "renaming,hidemethods", ApplyToMembers = true)]
    internal static class HostNetworkScheduling
    {
        private struct Work
        {
            internal NetScope Scope;
            internal NetHost Client;
            internal NetStream Full;
            internal int Frame, Time;
        }

        internal sealed class QueueState : IDisposable
        {
            private readonly object gate = new object();
            private readonly Queue<Work> queue = new Queue<Work>();
            private readonly Thread thread;
            private bool stopping, busy;
            internal long Completed, Discarded, EncodeTicks, EnqueueTicks, WaitTicks, CompletionWakeups;
            internal int PeakPending;
            internal int WorkerThreadId;
            internal Exception Failure;
            internal bool IsAlive { get { return thread != null && thread.IsAlive; } }
            internal int Pending { get { lock (gate) return queue.Count + (busy ? 1 : 0); } }
            internal QueueState(bool threaded)
            {
                if (!threaded) return;
                thread = new Thread(Run) { IsBackground = true, Name = "YxHostDelta" };
                thread.Start();
            }
            internal void Enqueue(NetNotificationQueue owner, NetScope scope, int frame, int time, NetStream full)
            {
                long started = DiagnosticsEnabled ? Stopwatch.GetTimestamp() : 0;
                lock (gate)
                {
                    if (stopping) return;
                    // Same overload policy as the original queue; release every retained stream.
                    int capacity = owner.clients.Count * NetScope.all.Count;
                    if (queue.Count > capacity * 10)
                        while (queue.Count > capacity * 6) { queue.Dequeue().Full.Release(); Discarded++; }
                    for (int i = 0; i < owner.clients.Count; i++)
                        if (owner.clients[i].isReady)
                            queue.Enqueue(new Work { Scope = scope, Client = owner.clients[i], Full = full.AddRef(), Frame = frame, Time = time });
                    if (DiagnosticsEnabled) PeakPending = Math.Max(PeakPending, queue.Count);
                    Monitor.PulseAll(gate);
                }
                if (started != 0) Interlocked.Add(ref EnqueueTicks, Stopwatch.GetTimestamp() - started);
                if (thread == null) Drain();
            }
            private void Execute(Work work)
            {
                long started = DiagnosticsEnabled ? Stopwatch.GetTimestamp() : 0;
                try { work.Scope.NotifyClients(work.Frame, work.Time, work.Full, work.Client); Interlocked.Increment(ref Completed); }
                catch (Exception error) { Interlocked.CompareExchange(ref Failure, error, null); }
                finally { work.Full.Release(); if (started != 0) Interlocked.Add(ref EncodeTicks, Stopwatch.GetTimestamp() - started); }
            }
            private void Drain()
            {
                while (true)
                {
                    Work work;
                    lock (gate) { if (stopping || queue.Count == 0) return; work = queue.Dequeue(); }
                    Execute(work);
                }
            }
            private void Run()
            {
                WorkerThreadId = Thread.CurrentThread.ManagedThreadId;
                while (true)
                {
                    Work work;
                    lock (gate)
                    {
                        while (!stopping && queue.Count == 0) Monitor.Wait(gate);
                        if (stopping) return;
                        work = queue.Dequeue(); busy = true;
                    }
                    try { Execute(work); }
                    finally { lock (gate) { busy = false; if (queue.Count == 0) { Monitor.PulseAll(gate); if (DiagnosticsEnabled) CompletionWakeups++; } } }
                }
            }
            internal void WaitIdle()
            {
                long started = DiagnosticsEnabled ? Stopwatch.GetTimestamp() : 0;
                lock (gate) while (queue.Count != 0 || busy) Monitor.Wait(gate);
                if (started != 0) Interlocked.Add(ref WaitTicks, Stopwatch.GetTimestamp() - started);
            }
            public void Dispose()
            {
                lock (gate) { stopping = true; Monitor.PulseAll(gate); }
                if (thread != null) thread.Join();
                lock (gate) while (queue.Count != 0) { queue.Dequeue().Full.Release(); Discarded++; }
            }
        }

        private static readonly Dictionary<NetNotificationQueue, QueueState> queues = new Dictionary<NetNotificationQueue, QueueState>();
        private static readonly Dictionary<uint, NetScope> scopes = new Dictionary<uint, NetScope>();
        internal static bool DiagnosticsEnabled;
        private static bool scopeIndexValid;
        private static int mainThreadId;
        internal static int ScopeIndexBuilds;

        internal static void Install()
        {
            mainThreadId = Thread.CurrentThread.ManagedThreadId;
            Patcher2.MethodPatch(typeof(NetNotificationQueue), "StartNotifyThread", null, typeof(HostNetworkScheduling), "StartQueue", null);
            Patcher2.MethodPatch(typeof(NetNotificationQueue), "NotifyClients", new[] { typeof(NetScope), typeof(int), typeof(int), typeof(NetStream) }, typeof(HostNetworkScheduling), "Notify", null);
            Patcher2.MethodPatch(typeof(NetNotificationQueue), "StopNotifyThreadPhase1", null, typeof(HostNetworkScheduling), "StopQueue", null);
            Patcher2.MethodPatch(typeof(NetScope), "Find", new[] { typeof(uint) }, typeof(HostNetworkScheduling), "FindScope", null);
            var harmony = new Harmony("yxmod.host-network-scheduling");
            CheckpointResetSync.Install(harmony);
            var invalidate = new HarmonyMethod(typeof(HostNetworkScheduling).GetMethod("InvalidateScopes"));
            var beginEdit = new HarmonyMethod(typeof(HostNetworkScheduling).GetMethod(nameof(BeginScopeEdit)));
            var endEdit = new HarmonyMethod(typeof(HostNetworkScheduling).GetMethod(nameof(EndScopeEdit)));
            foreach (string name in new[] { "OnEnable", "OnDisable", "AssignNetId" })
                harmony.Patch(AccessTools.DeclaredMethod(typeof(NetScope), name), prefix: beginEdit, finalizer: endEdit);
            // SpawnPlayer writes netId directly after Instantiate/OnEnable.
            harmony.Patch(AccessTools.DeclaredMethod(typeof(NetPlayer), "SpawnPlayer"), postfix: invalidate);
            var fence = new HarmonyMethod(typeof(HostNetworkScheduling).GetMethod("BeforeScopeMutation"));
            foreach (string name in new[] { "Populate", "AddIdentity", "RemoveIdentity", "StartNetwork" })
                harmony.Patch(AccessTools.DeclaredMethod(typeof(NetScope), name), prefix: fence);
            fence.priority = Priority.First;
            harmony.Patch(AccessTools.DeclaredMethod(typeof(NetScope), "OnDisable"), prefix: fence);
            // In-level PauseLeave calls NetGame.LeaveGame rather than StopServer.
            // DestroyEverything then discards pools: no worker may retain them.
            harmony.Patch(AccessTools.DeclaredMethod(typeof(NetGame), "DestroyEverything"), prefix: new HarmonyMethod(typeof(HostNetworkScheduling).GetMethod("BeforeDestroyNetwork")));
        }
        public static void BeforeScopeMutation()
        {
            // Finish readers before the main thread changes encoder membership
            // or destroys scene objects. No Unity object is read by this fence.
            if (Thread.CurrentThread.ManagedThreadId == mainThreadId) WaitIdle();
        }
        // An original receiver may look up an ID while Unity edits NetScope.all.
        public static void BeginScopeEdit(out bool __state) { __state = false; Monitor.Enter(scopes, ref __state); }
        public static void EndScopeEdit(bool __state)
        {
            if (!__state) return;
            scopeIndexValid = false;
            scopes.Clear();
            Monitor.Exit(scopes);
        }
        public static void InvalidateScopes() { lock (scopes) { scopeIndexValid = false; scopes.Clear(); } }
        public static NetScope FindScope(uint id)
        {
            lock (scopes)
            {
                if (!scopeIndexValid)
                {
                    scopes.Clear();
                    for (int i = 0; i < NetScope.all.Count; i++)
                        if (!scopes.ContainsKey(NetScope.all[i].netId)) scopes.Add(NetScope.all[i].netId, NetScope.all[i]);
                    scopeIndexValid = true; ScopeIndexBuilds++;
                }
                NetScope scope;
                return scopes.TryGetValue(id, out scope) ? scope : null;
            }
        }
        public static void StartQueue(NetNotificationQueue owner)
        {
            StopQueue(owner);
            queues.Add(owner, new QueueState(NetGame.instance.serverThreads != 0));
        }
        public static void Notify(NetNotificationQueue owner, NetScope scope, int frameId, int timeId, NetStream full)
        { queues[owner].Enqueue(owner, scope, frameId, timeId, full); }
        public static void StopQueue(NetNotificationQueue owner)
        {
            QueueState state;
            if (!queues.TryGetValue(owner, out state)) return;
            state.Dispose(); queues.Remove(owner);
        }
        internal static void StopAll()
        {
            foreach (var state in queues.Values) state.Dispose();
            queues.Clear();
        }
        public static void BeforeDestroyNetwork()
        {
            var steam = NetGame.instance.transport as NetTransportSteam;
            if (steam != null) Patcher_NetTransportSteam.StopThread(steam);
            else StopAll();
            InvalidateScopes();
        }
        internal static void WaitIdle() { foreach (var queue in queues.Values) queue.WaitIdle(); }
        internal static void ReportFailures()
        {
            foreach (var queue in queues.Values)
            {
                var error = Interlocked.Exchange(ref queue.Failure, null);
                if (error != null) UnityEngine.Debug.LogError("[YxMod] 主机状态编码失败：" + error);
            }
        }
    }
}
