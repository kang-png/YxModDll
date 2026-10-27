// Synthetic load in the actual game runtime. Steam sends are intercepted by
// HostNetworkGameProbe; timings cannot establish real Steam/network latency.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Threading;
using HarmonyLib;
using Multiplayer;
using Steamworks;
using UnityEngine;

public sealed class HostNetworkLoadMeasure : IDisposable
{
    private sealed class Metric
    {
        internal long Ticks, Calls, FrameTicks;
        internal readonly List<double> Frames = new List<double>();
        internal void Add(long start)
        {
            long elapsed = Stopwatch.GetTimestamp() - start;
            Ticks += elapsed; FrameTicks += elapsed; Calls++;
        }
        internal void Frame() { Frames.Add(Ms(FrameTicks)); FrameTicks = 0; }
        internal void Reset() { Ticks = Calls = FrameTicks = 0; Frames.Clear(); }
    }
    private static readonly Metric flush = new Metric(), onData = new Metric(), pump = new Metric();
    private static HostNetworkLoadMeasure active;
    private static int mainThread;
    private readonly Type receiver;
    private readonly string output;
    private readonly Harmony hooks = new Harmony("yxmod.host-network-load");
    private readonly List<double> frameTimes = new List<double>();
    private readonly List<string> rows = new List<string>();
    private bool measuring;
    private long started, previousFrame, feedTicks, injected, deliveredBefore;
    private double nextFeed;
    private int peers;
    private object worker;
    private MethodInfo enqueue;

    public HostNetworkLoadMeasure(Type receiver, string output)
    {
        this.receiver = receiver; this.output = output;
        mainThread = Thread.CurrentThread.ManagedThreadId; active = this;
        var begin = new HarmonyMethod(typeof(HostNetworkLoadMeasure).GetMethod("BeginCall"));
        hooks.Patch(AccessTools.DeclaredMethod(typeof(NetGame), "Flush"), prefix: begin,
            postfix: new HarmonyMethod(typeof(HostNetworkLoadMeasure).GetMethod("EndFlush")));
        hooks.Patch(AccessTools.DeclaredMethod(typeof(NetGame), "OnData"), prefix: begin,
            postfix: new HarmonyMethod(typeof(HostNetworkLoadMeasure).GetMethod("EndData")));
        hooks.Patch(receiver.GetMethod("Pump", BindingFlags.Instance | BindingFlags.NonPublic), prefix: begin,
            postfix: new HarmonyMethod(typeof(HostNetworkLoadMeasure).GetMethod("EndPump")));
        worker = ((System.Collections.IDictionary)receiver.GetField("Active", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null))[NetGame.instance.transport];
        if (worker == null) throw new InvalidOperationException("Active network receiver required");
        enqueue = receiver.GetMethod("Enqueue", BindingFlags.NonPublic | BindingFlags.Instance);
    }
    public static void BeginCall(out long __state)
    {
        __state = active != null && active.measuring && Thread.CurrentThread.ManagedThreadId == mainThread ? Stopwatch.GetTimestamp() : 0;
    }
    public static void EndFlush(long __state) { if (__state != 0) flush.Add(__state); }
    public static void EndData(long __state) { if (__state != 0) onData.Add(__state); }
    public static void EndPump(long __state) { if (__state != 0) pump.Add(__state); }
    private static double Ms(long ticks) { return ticks * 1000.0 / Stopwatch.Frequency; }
    private static string F(double value) { return value.ToString("F6", CultureInfo.InvariantCulture); }
    private static double Percentile(List<double> values, double percentile)
    {
        if (values.Count == 0) return 0;
        var copy = values.ToArray(); Array.Sort(copy);
        return copy[(int)Math.Ceiling((copy.Length - 1) * percentile)];
    }
    public void Begin(int peerCount)
    {
        peers = peerCount; flush.Reset(); onData.Reset(); pump.Reset(); frameTimes.Clear(); rows.Clear();
        rows.Add("frame_ms,flush_ms,ondata_ms,pump_ms");
        feedTicks = injected = 0;
        deliveredBefore = (long)receiver.GetField("Delivered", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(worker);
        previousFrame = 0; started = Stopwatch.GetTimestamp(); measuring = true;
    }
    public void EndFrame()
    {
        long now = Stopwatch.GetTimestamp();
        if (previousFrame != 0)
        {
            double elapsed = Ms(now - previousFrame); frameTimes.Add(elapsed);
            rows.Add(F(elapsed) + "," + F(Ms(flush.FrameTicks)) + "," + F(Ms(onData.FrameTicks)) + "," + F(Ms(pump.FrameTicks)));
            flush.Frame(); onData.Frame(); pump.Frame();
        }
        else { flush.FrameTicks = onData.FrameTicks = pump.FrameTicks = 0; }
        previousFrame = now;
    }
    public void Feed(List<NetHost> hosts, List<NetPlayer> players)
    {
        double now = Time.realtimeSinceStartup;
        if (now < nextFeed) return;
        nextFeed = now + 1.0 / 60; // At most 60 received containers/sec/peer; no artificial catch-up burst.
        long begin = Stopwatch.GetTimestamp();
        int frame = Math.Max(1, NetGame.serverFrameId - 2);
        for (int i = 0; i < hosts.Count; i++)
        {
            var container = NetGame.BeginMessage(NetMsgId.Container);
            try
            {
                container.Write(NetGame.nextLevelInstanceID, 4); container.Write((uint)frame, 22);
                foreach (var scope in NetScope.all)
                {
                    var ack = NetGame.BeginMessage(NetMsgId.Delta);
                    try { ack.WriteNetId(scope.netId); ack.WriteFrameId(frame, frame); container.WriteStream(ack); }
                    finally { ack.Release(); }
                }
                var move = NetGame.BeginMessage(NetMsgId.Move);
                try
                {
                    int phase = (int)(Time.fixedTime * 2);
                    move.WriteNetId(players[i].netId);
                    move.Write(NetFloat.Quantize(.65f, 1f, 8), 8); move.Write(0, 8); move.Write(0, 9);
                    move.Write(NetFloat.Quantize(Math2d.NormalizeAngleDeg((phase * 30 + i * 15) % 360), 180f, 9), 9);
                    move.Write(NetFloat.Quantize(phase % 8 < 4 ? 1f : 0f, 1f, 5), 5);
                    move.Write(NetFloat.Quantize(phase % 8 < 4 ? 1f : 0f, 1f, 5), 5);
                    move.Write(false); move.Write(false); move.Write(false); container.WriteStream(move);
                }
                finally { move.Release(); }
                container.WriteStream(null);
                int length = container.UseBuffedSize(), tier = NetStream.CalculateTierForSize(length);
                byte[] buffer = NetStream.AllocateBuffer(tier); Array.Copy(container.GetOriginalBuffer(), buffer, length);
                // Enqueue owns the allocated buffer. Real main-thread Pump/OnData decode it next frame.
                enqueue.Invoke(worker, new object[] { (CSteamID)hosts[i].connection, buffer, tier, length, 1, false });
                if (measuring) injected++;
            }
            finally { container.Release(); }
        }
        if (measuring) feedTicks += Stopwatch.GetTimestamp() - begin;
    }
    public void Finish()
    {
        EndFrame(); measuring = false;
        long delivered = (long)receiver.GetField("Delivered", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(worker) - deliveredBefore;
        if (onData.Calls == 0 || flush.Calls == 0 || pump.Calls == 0 || injected == 0 || delivered < injected - peers)
            throw new InvalidOperationException("Missing network timing or receive callbacks: injected=" + injected + " delivered=" + delivered);
        double duration = Ms(Stopwatch.GetTimestamp() - started);
        File.WriteAllLines(Path.Combine(output, "load-" + peers + "-frames.csv"), rows.ToArray());
        string summary = "LOAD peers=" + peers + "; totalPlayers=" + (peers + 1) + "; durationMs=" + F(duration) +
            "; frames=" + frameTimes.Count + "; frameP50Ms=" + F(Percentile(frameTimes, .5)) + "; frameP95Ms=" + F(Percentile(frameTimes, .95)) +
            "; frameMaxMs=" + F(Percentile(frameTimes, 1)) + "; feedMs=" + F(Ms(feedTicks)) + "; injected=" + injected + "; delivered=" + delivered;
        foreach (var item in new[] { new KeyValuePair<string, Metric>("flush", flush), new KeyValuePair<string, Metric>("ondata", onData), new KeyValuePair<string, Metric>("pump", pump) })
            summary += "; " + item.Key + "TotalMs=" + F(Ms(item.Value.Ticks)) + "; " + item.Key + "Calls=" + item.Value.Calls +
                "; " + item.Key + "P95FrameMs=" + F(Percentile(item.Value.Frames, .95)) + "; " + item.Key + "MaxFrameMs=" + F(Percentile(item.Value.Frames, 1));
        File.AppendAllText(Path.Combine(output, "host-network-game.txt"), summary + "\n");
    }
    public void Dispose() { measuring = false; hooks.UnpatchSelf(); active = null; }
}
