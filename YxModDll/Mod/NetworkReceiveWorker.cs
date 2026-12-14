using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using Multiplayer;
using Steamworks;
using YxModDll.Patches;

namespace YxModDll.Mod
{
    // This worker owns only byte buffers. OnData (including Unity callbacks)
    // and Flush execute on the main thread for both Steam channels.
    [Obfuscation(Exclude = true, Feature = "renaming,hidemethods", ApplyToMembers = true)]
    internal sealed class NetworkReceiveWorker : IDisposable
    {
        private struct Packet
        {
            internal CSteamID Remote;
            internal byte[] Buffer;
            internal int Tier, Bytes, Channel;
            internal bool Raw;
        }
        private readonly object gate = new object();
        private static readonly object bufferPoolGate = typeof(NetStream).GetField("poolLock", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
        private static readonly Dictionary<byte[], int> bufferReferences = (Dictionary<byte[], int>)typeof(NetStream).GetField("bufferRefCount", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
        private readonly Queue<Packet> packets = new Queue<Packet>();
        private readonly NetTransportSteam transport;
        private readonly Thread thread;
        private bool stopping;
        private int queuedBytes;
        internal Exception Failure;
        internal int WorkerThreadId;
        internal long Received, Delivered;
        internal long ReceivedReliable, ReceivedUnreliable;
        internal bool IsAlive { get { return thread.IsAlive; } }
        internal int Pending { get { lock (gate) return packets.Count; } }
        internal static readonly Dictionary<NetTransportSteam, NetworkReceiveWorker> Active = new Dictionary<NetTransportSteam, NetworkReceiveWorker>();
        [ThreadStatic] internal static NetworkReceiveWorker Current;
        internal NetworkReceiveWorker(NetTransportSteam transport)
        {
            this.transport = transport;
            thread = new Thread(Run) { IsBackground = true, Name = "YxSteamReceive" };
            thread.Start();
        }
        internal void Enqueue(CSteamID remote, byte[] buffer, int tier, int bytes, int channel, bool raw)
        {
            lock (gate)
            {
                while (!stopping && (packets.Count >= 4096 || queuedBytes >= 16 * 1024 * 1024)) Monitor.Wait(gate);
                if (stopping) { NetStream.ReleaseBuffer(tier, buffer); return; }
                packets.Enqueue(new Packet { Remote = remote, Buffer = buffer, Tier = tier, Bytes = bytes, Channel = channel, Raw = raw });
                queuedBytes += bytes; Received++;
                if (channel == 0) ReceivedReliable++; else ReceivedUnreliable++;
            }
        }
        private void Run()
        {
            Current = this;
            WorkerThreadId = Thread.CurrentThread.ManagedThreadId;
            try
            {
                while (true)
                {
                    lock (gate) { if (stopping) return; }
                    if (!NetGame.isNetStarting && !NetGame.isNetStarted) return;
                    Patcher_NetTransportSteam.ReadPackets(transport, true);
                    lock (gate) { if (stopping) return; Monitor.Wait(gate, 2); }
                }
            }
            catch (Exception error) { Failure = error; }
        }
        internal void Pump()
        {
            int count;
            lock (gate) count = packets.Count;
            // Process the batch present at frame start, rather than chasing arrivals.
            while (count-- > 0)
            {
                Packet packet;
                lock (gate)
                {
                    // A disconnect callback from the preceding packet may have
                    // stopped this session and released the remaining batch.
                    if (stopping || packets.Count == 0) break;
                    packet = packets.Dequeue(); queuedBytes -= packet.Bytes; Monitor.Pulse(gate);
                }
                try
                {
                    // App clears NetStream's registry during a map load. This queue
                    // still owns its packet; restore that ownership before OnData
                    // borrows it. Never increment an existing reference a second time.
                    RestoreQueuedBuffer(packet.Buffer);
                    if (packet.Raw)
                        Patcher_NetTransportSteam.ProcessPacket(transport, packet.Remote, packet.Buffer, packet.Tier, packet.Bytes, packet.Channel, false);
                    else
                    {
                        try { NetGame.instance.OnData(packet.Remote, packet.Buffer, packet.Tier, packet.Bytes); }
                        finally { NetStream.ReleaseBuffer(packet.Tier, packet.Buffer); }
                    }
                }
                catch (Exception error) { UnityEngine.Debug.LogError("[YxMod] 后台收包队列已隔离坏包：" + error); }
                Delivered++;
            }
        }
        internal static void RestoreQueuedBuffer(byte[] buffer)
        {
            lock (bufferPoolGate)
                if (!bufferReferences.ContainsKey(buffer)) NetStream.ReuseBuffer(buffer);
        }
        public void Dispose()
        {
            lock (gate) { stopping = true; Monitor.PulseAll(gate); }
            thread.Join();
            lock (gate)
            {
                while (packets.Count != 0) { var packet = packets.Dequeue(); NetStream.ReleaseBuffer(packet.Tier, packet.Buffer); }
                queuedBytes = 0;
            }
        }
    }
}
