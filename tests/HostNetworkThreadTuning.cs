// Opt-in tclient/tserver measurements inside the real Player and protected Mod.
// Synthetic peers are local objects. Their Steam sends are intercepted.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using HarmonyLib;
using Multiplayer;
using Steamworks;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed partial class HostNetworkGameProbe
{
    [DllImport("kernel32.dll")] private static extern IntPtr GetCurrentThread();
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetThreadTimes(IntPtr thread, out long created, out long exited, out long kernel, out long user);
    private static double TuningMainCpuMs()
    {
        long created, exited, kernel, user;
        if (!GetThreadTimes(GetCurrentThread(), out created, out exited, out kernel, out user))
            throw new System.ComponentModel.Win32Exception();
        return (kernel + user) / 10000.0;
    }
    private static string TuningNumber(double value) { return value.ToString("F6", CultureInfo.InvariantCulture); }
    public static bool SkipTuningClientJoin() { return false; }

    private static IEnumerator CheckClientThreadCounts()
    {
        var game = NetGame.instance;
        var steam = (NetTransportSteam)game.transport;
        bool had = PlayerPrefs.HasKey("clientThreads"), priorMultithreading = game.multithreading;
        int previous = game.clientThreads;
        var hooks = new Harmony("yxmod.thread-tuning-client");
        // Exercise the real JoinGame selector and StartThread, without contacting a host.
        hooks.Patch(AccessTools.DeclaredMethod(typeof(NetTransportSteam), "JoinGame"),
            prefix: new HarmonyMethod(typeof(HostNetworkGameProbe).GetMethod("SkipTuningClientJoin")));
        try
        {
            foreach (int count in new[] { 0, 1, 2, 4, 8 })
            {
                game.clientThreads = count;
                game.JoinGame(new CSteamID(1));
                yield return new WaitForSecondsRealtime(.1f);
                var thread = (Thread)Field(typeof(NetTransportSteam), "thread").GetValue(steam);
                int actual = thread != null && thread.IsAlive ? 1 : 0;
                Check(game.multithreading == (count > 0) && actual == (count > 0 ? 1 : 0),
                    "client selector and actual receive thread count agree for " + count);
                Log("CLIENT_THREADS requested=" + count + "; actualReceiveThreads=" + actual + "; networkJoinIntercepted=true");
                NetGame.isNetStarting = false;
                steam.StopThread();
                Check(!(bool)Call(OriginalReceiver, "IsActive", steam), "client receive route stops after count=" + count);
            }
        }
        finally
        {
            NetGame.isNetStarting = false;
            steam.StopThread(); game.multithreading = priorMultithreading;
            if (had) game.clientThreads = previous; else PlayerPrefs.DeleteKey("clientThreads");
            hooks.UnpatchSelf();
        }
    }

    private static IEnumerator TuneNetworkThreads()
    {
        var game = NetGame.instance;
        Log("TUNING_CURRENT company=" + Application.companyName + "; product=" + Application.productName +
            "; clientThreads=" + game.clientThreads + "; clientSaved=" + PlayerPrefs.HasKey("clientThreads") +
            "; serverThreads=" + game.serverThreads + "; serverSaved=" + PlayerPrefs.HasKey("serverThreads") +
            "; customReceive=" + PlayerPrefs.GetInt("yxmodUseCustomSteamReceive", 0));
        bool hadServer = PlayerPrefs.HasKey("serverThreads"), hadClient = PlayerPrefs.HasKey("clientThreads");
        int oldServer = game.serverThreads, oldClient = game.clientThreads;
        bool hadReceive = PlayerPrefs.HasKey("yxmodUseCustomSteamReceive");
        int oldReceive = PlayerPrefs.GetInt("yxmodUseCustomSteamReceive", 0);
        bool hadLobby = PlayerPrefs.HasKey("LastLobby"); string oldLobby = PlayerPrefs.GetString("LastLobby", "");
        int max = Options.lobbyMaxPlayers, oldVsync = QualitySettings.vSyncCount, oldTarget = Application.targetFrameRate;
        bool oldFriendly = (bool)Field(typeof(NetGame), "friendly").GetValue(null);
        var hooks = new Harmony("yxmod.thread-tuning-private-host");
        try
        {
            PlayerPrefs.SetInt("yxmodUseCustomSteamReceive", 0);
            var clientTest = CheckClientThreadCounts();
            while (clientTest.MoveNext()) yield return clientTest.Current;
            hooks.Patch(AccessTools.DeclaredMethod(typeof(NetTransportSteam), "CalculateLobbyType"),
                prefix: new HarmonyMethod(typeof(HostNetworkGameProbe).GetMethod("PrivateLobby")));
            Field(typeof(NetGame), "friendly").SetValue(null, true); Options.lobbyMaxPlayers = 2;
            game.serverThreads = 2;
            QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1;
            Game.multiplayerLobbyLevel = Options.multiplayerLobbyLevelStore;
            WorkshopRepository.instance.SetLobbyTitle(Game.multiplayerLobbyLevel);
            game.transport.SetLobbyStatus(false); RatingMenu.instance.LoadInit(); Dialogs.HideProgress();
            App.instance.HostGame();
            float until = Time.realtimeSinceStartup + 90;
            while (App.state != AppSate.ServerLobby)
            { if (Time.realtimeSinceStartup > until) throw new TimeoutException("Tuning private host"); yield return null; }
            var steam = (NetTransportSteam)game.transport;
            SteamMatchmaking.SetLobbyType(steam.lobbyID, ELobbyType.k_ELobbyTypePrivate);
            SteamMatchmaking.SetLobbyJoinable(steam.lobbyID, false);
            App.instance.StartGameServer(1880991247, WorkshopItemSource.Subscription);
            until = Time.realtimeSinceStartup + 120;
            while (App.state != AppSate.ServerPlayLevel)
            { if (Time.realtimeSinceStartup > until) throw new TimeoutException("Tuning host map"); yield return null; }
            foreach (int peers in new[] { 8, 24 })
            {
                var measurement = TuneHostMap(peers);
                while (measurement.MoveNext()) yield return measurement.Current;
            }
            App.instance.PauseLeave(true);
            until = Time.realtimeSinceStartup + 30;
            while (App.state != AppSate.Menu || SceneManager.GetActiveScene().name != "Empty")
            { if (Time.realtimeSinceStartup > until) throw new TimeoutException("Tuning host shutdown"); yield return null; }
            Check(((IDictionary)Field(Scheduling, "queues").GetValue(null)).Count == 0 &&
                !(bool)Call(OriginalReceiver, "IsActive", steam), "thread tuning releases all host workers");
        }
        finally
        {
            Field(typeof(NetGame), "friendly").SetValue(null, oldFriendly); Options.lobbyMaxPlayers = max;
            QualitySettings.vSyncCount = oldVsync; Application.targetFrameRate = oldTarget;
            if (hadServer) game.serverThreads = oldServer; else PlayerPrefs.DeleteKey("serverThreads");
            if (hadClient) game.clientThreads = oldClient; else PlayerPrefs.DeleteKey("clientThreads");
            if (hadReceive) PlayerPrefs.SetInt("yxmodUseCustomSteamReceive", oldReceive); else PlayerPrefs.DeleteKey("yxmodUseCustomSteamReceive");
            if (hadLobby) PlayerPrefs.SetString("LastLobby", oldLobby); else PlayerPrefs.DeleteKey("LastLobby");
            PlayerPrefs.Save(); hooks.UnpatchSelf();
            Log("TUNING_RESTORED clientThreads=" + game.clientThreads + "; serverThreads=" + game.serverThreads);
        }
    }

    private static void SetTuningQueues(int count, List<NetHost> peers)
    {
        var game = NetGame.instance;
        Call(Scheduling, "WaitIdle");
        foreach (var peer in peers)
            if (peer.notificationQueue != null) { peer.notificationQueue.clients.Remove(peer); peer.notificationQueue = null; }
        game.transport.StopThread();
        game.serverThreads = count; game.multithreading = count > 0;
        game.transport.StartThread();
        var owners = new NetNotificationQueue[Math.Max(1, count)];
        Field(typeof(NetGame), "notifyQueues").SetValue(game, owners);
        for (int i = 0; i < owners.Length; i++) { owners[i] = new NetNotificationQueue(); owners[i].StartNotifyThread(); }
        for (int i = 0; i < peers.Count; i++)
        { var owner = owners[i % owners.Length]; peers[i].notificationQueue = owner; owner.clients.Add(peers[i]); }
        var states = (IDictionary)Field(Scheduling, "queues").GetValue(null);
        int alive = 0;
        foreach (DictionaryEntry state in states) if ((bool)state.Value.GetType().GetProperty("IsAlive", Flags).GetValue(state.Value, null)) alive++;
        var thread = (Thread)Field(typeof(NetTransportSteam), "thread").GetValue(game.transport);
        int receivers = thread != null && thread.IsAlive ? 1 : 0;
        Check(states.Count == owners.Length && alive == count && receivers == (count > 0 ? 1 : 0),
            "host has requested delta and receive worker counts=" + count);
    }

    private static void TuningStep(List<NetHost> peers, List<NetPlayer> players, Camera camera, Vector3 position, Quaternion rotation)
    {
        DrivePeers(players);
        int frame = Math.Max(1, NetGame.serverFrameId - 2);
        var ack = NetStream.AllocStream(); ack.WriteFrameId(frame, frame);
        try { foreach (var scope in NetScope.all) foreach (var peer in peers) { ack.Seek(0); scope.OnReceiveAck(peer, ack, frame); } }
        finally { ack.Release(); }
        camera.transform.position = position; camera.transform.rotation = rotation; camera.Render();
    }

    private static IEnumerator TuneHostMap(int peerCount)
    {
        var game = NetGame.instance;
        var peers = new List<NetHost>(); var players = new List<NetPlayer>();
        int previous = game.serverThreads;
        var holder = new GameObject("ThreadTuningCapture"); var capture = holder.AddComponent<WireCaptureTransport>(); capture.CountOnly = true;
        var hooks = new Harmony("yxmod.thread-tuning-send-capture");
        var prefix = new HarmonyMethod(typeof(HostNetworkGameProbe).GetMethod("CaptureSyntheticPacket"));
        hooks.Patch(AccessTools.DeclaredMethod(typeof(NetTransportSteam), "SendReliable"), prefix: prefix);
        hooks.Patch(AccessTools.DeclaredMethod(typeof(NetTransportSteam), "SendUnreliable"), prefix: prefix);
        var camera = Camera.main; Check(camera != null, "thread tuning camera exists");
        var priorTarget = camera.targetTexture; var target = new RenderTexture(1280, 720, 24); target.Create(); camera.targetTexture = target;
        Vector3 position = camera.transform.position; Quaternion rotation = camera.transform.rotation;
        // Keep synthetic actors apart. A pile at one spawn point measures
        // inter-player collision stress rather than network thread scheduling.
        var floor = new GameObject("ThreadTuningSupportFloor");
        floor.transform.position = Game.currentLevel.GetCheckpointTransform(Game.instance.currentCheckpointNumber).position + new Vector3(0, 39.5f, 0);
        floor.AddComponent<BoxCollider>().size = new Vector3(160, 1, 160);
        var process = Process.GetCurrentProcess();
        try
        {
            syntheticCapture = capture;
            for (uint i = 0; i < peerCount; i++)
            {
                var peer = new NetHost(new CSteamID(i + 1000), "synthetic") { hostId = i + 1000, isReady = true };
                peers.Add(peer); game.allclients.Add(peer);
            }
            SetTuningQueues(2, peers);
            for (int i = 0; i < peers.Count; i++)
            {
                var peer = peers[i];
                var player = NetPlayer.SpawnPlayer(peer.hostId + 1000, peer, false, "0", 0, new byte[0]);
                players.Add(player); game.players.Add(player); player.StartNetwork();
                Game.instance.Respawn(player.human, new Vector3((i % 6 - 2.5f) * 12, 40, (i / 6 - 1.5f) * 12));
            }
            Log("TUNING_WARMUP peers=" + peerCount + "; scopes=" + NetScope.all.Count + "; actorGridSpacing=12; supportFloor=true; supportFloorHasRenderer=false");
            float until = Time.realtimeSinceStartup + 30;
            while (Time.realtimeSinceStartup < until) { TuningStep(peers, players, camera, position, rotation); yield return null; }
            int[][] orders = { new[] { 2, 0, 4, 1, 8 }, new[] { 8, 1, 4, 0, 2 } };
            Field(Scheduling, "DiagnosticsEnabled").SetValue(null, true);
            for (int round = 0; round < orders.Length; round++) foreach (int count in orders[round])
            {
                SetTuningQueues(count, peers);
                until = Time.realtimeSinceStartup + 2;
                while (Time.realtimeSinceStartup < until) { TuningStep(peers, players, camera, position, rotation); yield return null; }
                Call(Scheduling, "WaitIdle"); foreach (var peer in peers) peer.FlushBuffer(capture);
                var states = (IDictionary)Field(Scheduling, "queues").GetValue(null);
                long completed = 0;
                foreach (DictionaryEntry state in states)
                {
                    completed += (long)Field(state.Value.GetType(), "Completed").GetValue(state.Value);
                    foreach (string metric in new[] { "EncodeTicks", "EnqueueTicks", "WaitTicks", "Discarded" }) Field(state.Value.GetType(), metric).SetValue(state.Value, 0L);
                    Field(state.Value.GetType(), "PeakPending").SetValue(state.Value, 0);
                }
                Interlocked.Exchange(ref capture.PacketCount, 0); Interlocked.Exchange(ref capture.ByteCount, 0);
                var frames = new List<double>(); double mainStart = TuningMainCpuMs(); double cpuStart = process.TotalProcessorTime.TotalMilliseconds;
                float start = Time.realtimeSinceStartup; until = start + 5;
                while (Time.realtimeSinceStartup < until)
                { TuningStep(peers, players, camera, position, rotation); yield return null; frames.Add(Time.unscaledDeltaTime * 1000.0); }
                double wallMs = (Time.realtimeSinceStartup - start) * 1000.0;
                double mainMs = TuningMainCpuMs() - mainStart, processMs = process.TotalProcessorTime.TotalMilliseconds - cpuStart;
                var drain = Stopwatch.StartNew(); Call(Scheduling, "WaitIdle"); drain.Stop();
                foreach (var peer in peers) peer.FlushBuffer(capture);
                long after = 0, encode = 0, enqueue = 0, wait = 0, discarded = 0; int peak = 0;
                foreach (DictionaryEntry state in states)
                {
                    Type type = state.Value.GetType();
                    after += (long)Field(type, "Completed").GetValue(state.Value);
                    encode += (long)Field(type, "EncodeTicks").GetValue(state.Value); enqueue += (long)Field(type, "EnqueueTicks").GetValue(state.Value);
                    wait += (long)Field(type, "WaitTicks").GetValue(state.Value); discarded += (long)Field(type, "Discarded").GetValue(state.Value);
                    peak = Math.Max(peak, (int)Field(type, "PeakPending").GetValue(state.Value));
                    Check(Field(type, "Failure").GetValue(state.Value) == null, "tuning delta worker has no failure");
                }
                Check(frames.Count > 0 && after > completed && capture.PacketCount > 0 && discarded == 0, "tuning sample renders and encodes without discarded work");
                double sum = 0; foreach (double frameMs in frames) sum += frameMs; frames.Sort();
                Log("THREAD_TUNING peers=" + peerCount + "; round=" + round + "; serverThreads=" + count + "; frames=" + frames.Count +
                    "; wallMs=" + TuningNumber(wallMs) + "; meanMs=" + TuningNumber(sum / frames.Count) + "; medianMs=" + TuningNumber(frames[frames.Count / 2]) +
                    "; p95Ms=" + TuningNumber(frames[(int)(frames.Count * .95)]) + "; mainCpuMs=" + TuningNumber(mainMs) +
                    "; processCpuMs=" + TuningNumber(processMs) + "; encodeMs=" + TuningNumber(encode * 1000.0 / Stopwatch.Frequency) +
                    "; enqueueMs=" + TuningNumber(enqueue * 1000.0 / Stopwatch.Frequency) + "; waitMs=" + TuningNumber(wait * 1000.0 / Stopwatch.Frequency) +
                    "; drainMs=" + TuningNumber(drain.Elapsed.TotalMilliseconds) + "; tasks=" + (after - completed) + "; discarded=" + discarded +
                    "; peakPending=" + peak + "; packets=" + capture.PacketCount + "; bytes=" + capture.ByteCount);
            }
        }
        finally
        {
            Call(Scheduling, "WaitIdle"); Field(Scheduling, "DiagnosticsEnabled").SetValue(null, false);
            foreach (var player in players) { game.players.Remove(player); player.DespawnPlayer(); }
            foreach (var peer in peers)
            {
                if (peer.notificationQueue != null) peer.notificationQueue.clients.Remove(peer);
                game.allclients.Remove(peer); if (peer.unreliableStream != null) peer.unreliableStream.Release();
            }
            SetTuningQueues(previous, new List<NetHost>());
            camera.targetTexture = priorTarget; target.Release(); UnityEngine.Object.DestroyImmediate(target);
            UnityEngine.Object.DestroyImmediate(floor);
            syntheticCapture = null; hooks.UnpatchSelf(); UnityEngine.Object.DestroyImmediate(holder); process.Dispose();
        }
    }
}
