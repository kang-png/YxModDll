// Runs in the actual Unity Player. No interactive game window is opened.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Threading;
using HarmonyLib;
using Multiplayer;
using Steamworks;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Doorstop
{
    public static class Entrypoint
    {
        internal static Assembly Product;
        internal static string Output;
        public static void Start()
        {
            string game = Path.GetDirectoryName(Process.GetCurrentProcess().MainModule.FileName);
            Output = File.ReadAllText(Path.Combine(game, "YxModNetworkProbePath.txt")).Trim();
            File.WriteAllText(Path.Combine(Output, "host-network-game.txt"), "ENTRY\n");
            Product = Assembly.LoadFrom(Path.Combine(Output, "HostNetworkCandidate.dll"));
            Product.GetType("Doorstop.Entrypoint").GetMethod("Start").Invoke(null, null);
            bool installed = false;
            SceneManager.sceneLoaded += (a,b) =>
            {
                if (installed) return; installed = true;
                var host = new GameObject("HostNetworkGameProbe"); UnityEngine.Object.DontDestroyOnLoad(host);
                host.AddComponent<HostNetworkGameProbe>();
            };
        }
    }
}

public sealed partial class HostNetworkGameProbe : MonoBehaviour
{
    private static readonly List<string> runtimeErrors=new List<string>();
    private static WireCaptureTransport syntheticCapture;
    private const BindingFlags Flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    private static Type Scheduling { get { return Doorstop.Entrypoint.Product.GetType("YxModDll.Mod.HostNetworkScheduling", true); } }
    private static Type Receiver { get { return Doorstop.Entrypoint.Product.GetType("YxModDll.Mod.NetworkReceiveWorker", true); } }
    private static Type OriginalReceiver { get { return Doorstop.Entrypoint.Product.GetType("YxModDll.Patches.OriginalSteamReceive", true); } }
    private static Type SteamPatch { get { foreach(var type in Doorstop.Entrypoint.Product.GetTypes()) if(type.GetMethod("ProcessPacket",Flags)!=null)return type; throw new MissingMethodException("ProcessPacket"); } }
    private static void Log(string text) { File.AppendAllText(Path.Combine(Doorstop.Entrypoint.Output, "host-network-game.txt"), text + "\n"); }
    private static void Check(bool value, string message) { if (!value) throw new InvalidOperationException(message); Log("PASS " + message); }
    private static object Call(Type type, string name, params object[] args) { return type.GetMethod(name, Flags).Invoke(null, args); }
    private static FieldInfo Field(Type type, string name) { return type.GetField(name, Flags); }
    private void LateUpdate() { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }
    private IEnumerator Start()
    {
        Application.runInBackground = true;
        Application.logMessageReceived+=(message,stack,kind)=>{if(kind==LogType.Exception || message.StartsWith("[YxMod] 主机状态编码失败") || message.StartsWith("[YxMod] 后台收包失败") || message.StartsWith("[YxMod] 后台收包队列"))runtimeErrors.Add(message+" "+stack);};
        var work = Run();
        while (true)
        {
            bool more;
            try { more = work.MoveNext(); }
            catch (Exception error) { Log("FAIL " + error); Application.Quit(); yield break; }
            if (!more) break; yield return work.Current;
        }
        if(runtimeErrors.Count!=0){Log("FAIL runtime errors: "+string.Join("\n",runtimeErrors.ToArray()));Application.Quit();yield break;}
        Check(true,"no managed runtime exceptions or network worker errors");
        Log("DONE"); yield return null; Application.Quit();
    }
    private IEnumerator Run()
    {
        bool measureLoad = File.Exists(Path.Combine(Doorstop.Entrypoint.Output, "measure-load.flag"));
        bool testSwitch = File.Exists(Path.Combine(Doorstop.Entrypoint.Output, "receive-switch.flag"));
        Check(Array.IndexOf(Environment.GetCommandLineArgs(), "-batchmode") >= 0, "no-window batch mode");
        float deadline = Time.realtimeSinceStartup + 70;
        bool skipped = false;
        while (App.instance == null || App.state != AppSate.Menu)
        {
            if (Time.realtimeSinceStartup > deadline) throw new TimeoutException("Main menu");
            if (!skipped && App.state == AppSate.Startup && Game.instance != null && StartupExperienceController.instance != null && UnityEngine.Object.FindObjectOfType<Human>() != null)
            { skipped = true; StartupExperienceController.instance.SkipStartupExperience(null); }
            yield return null;
        }
        Log("RUNTIME Unity=" + Application.unityVersion + "; pointerBytes=" + IntPtr.Size + "; serverThreads=" + NetGame.instance.serverThreads + "; clientThreads=" + NetGame.instance.clientThreads);
        Check(SteamManager.Initialized, "Steam initialized");
        if (File.Exists(Path.Combine(Doorstop.Entrypoint.Output, "thread-tuning.flag")))
        {
            var tuning = TuneNetworkThreads();
            while (tuning.MoveNext()) yield return tuning.Current;
            yield break;
        }
        if (testSwitch) TestReceiveModeRouting();
        if (!measureLoad && !testSwitch)
        {
            bool hadCustom=PlayerPrefs.HasKey("yxmodUseCustomSteamReceive");int oldCustom=PlayerPrefs.GetInt("yxmodUseCustomSteamReceive",0);
            PlayerPrefs.SetInt("yxmodUseCustomSteamReceive",1);
            try
            {
            TestScopeIndex();
            TestWireAndWorkers();
            TestReceiveAndFragments();
            TestMainThreadReceive();
            TestReceiveBackpressure();
            TestReceiveDisconnectDuringPump();
            TestCancelledStart();
            }
            finally { if(hadCustom)PlayerPrefs.SetInt("yxmodUseCustomSteamReceive",oldCustom);else PlayerPrefs.DeleteKey("yxmodUseCustomSteamReceive"); }
        }
        // Exercise genuine Steam host startup/shutdown twice, without other users.
        int max = Options.lobbyMaxPlayers;
        FieldInfo friendly = typeof(NetGame).GetField("friendly", Flags);
        bool oldFriendly = (bool)friendly.GetValue(null);
        bool hadServerThreads = PlayerPrefs.HasKey("serverThreads");
        int threads = NetGame.instance.serverThreads;
        bool hadLastLobby=PlayerPrefs.HasKey("LastLobby");string lastLobby=PlayerPrefs.GetString("LastLobby","");
        bool hadReceiveMode=PlayerPrefs.HasKey("yxmodUseCustomSteamReceive");int priorReceiveMode=PlayerPrefs.GetInt("yxmodUseCustomSteamReceive",0);
        try
        {
            if(!testSwitch)PlayerPrefs.SetInt("yxmodUseCustomSteamReceive",1);
            new Harmony("yxmod.private-network-test").Patch(AccessTools.DeclaredMethod(typeof(NetTransportSteam), "CalculateLobbyType"), prefix: new HarmonyMethod(typeof(HostNetworkGameProbe).GetMethod("PrivateLobby")));
            friendly.SetValue(null, true); Options.lobbyMaxPlayers = 2;
            NetGame.instance.serverThreads = 2;
            for (int cycle = 0; cycle < 2; cycle++)
            {
                bool originalMode=testSwitch && cycle==1;
                if(testSwitch)PlayerPrefs.SetInt("yxmodUseCustomSteamReceive",originalMode?0:1);
                Game.multiplayerLobbyLevel = Options.multiplayerLobbyLevelStore;
                WorkshopRepository.instance.SetLobbyTitle(Game.multiplayerLobbyLevel);
                NetGame.instance.transport.SetLobbyStatus(false);
                RatingMenu.instance.LoadInit(); Dialogs.HideProgress();
                App.instance.HostGame();
                deadline = Time.realtimeSinceStartup + 90;
                while (App.state != AppSate.ServerLobby)
                {
                    if (Time.realtimeSinceStartup > deadline) throw new TimeoutException("Private host startup; state=" + App.state);
                    yield return null;
                }
                var steam = (NetTransportSteam)NetGame.instance.transport;
                SteamMatchmaking.SetLobbyType(steam.lobbyID, ELobbyType.k_ELobbyTypePrivate);
                SteamMatchmaking.SetLobbyJoinable(steam.lobbyID, false);
                var active = (IDictionary)Field(Receiver, "Active").GetValue(null);
                Check(NetGame.instance.multithreading && (originalMode ? (bool)Call(OriginalReceiver,"IsActive",steam) && !active.Contains(steam) : active.Contains(steam)), "host receive worker starts cycle=" + cycle);
                object receive = originalMode ? typeof(NetTransportSteam).GetField("thread",Flags).GetValue(steam) : active[steam];
                yield return new WaitForSecondsRealtime(.5f);
                Check(originalMode ? ((Thread)receive).IsAlive : (bool)receive.GetType().GetProperty("IsAlive", Flags).GetValue(receive, null), "host receive worker remains alive");
                if(testSwitch)
                {
                    PlayerPrefs.SetInt("yxmodUseCustomSteamReceive",originalMode?1:0);
                    steam.OnUpdate();
                    Check((bool)Call(OriginalReceiver,"IsActive",steam)==originalMode,"changing preference does not switch active host cycle="+cycle);
                }
                var queues = (IDictionary)Field(Scheduling, "queues").GetValue(null);
                Check(queues.Count == 2, "host uses the original two delta worker assignments");
                var held = new List<object>(); foreach (DictionaryEntry entry in queues) held.Add(entry.Value);
                foreach (var state in held) Check((bool)state.GetType().GetProperty("IsAlive", Flags).GetValue(state, null), "host delta worker alive");
                if(cycle==0 || testSwitch)
                {
                    App.instance.StartGameServer(1880991247,WorkshopItemSource.Subscription);
                    deadline=Time.realtimeSinceStartup+120;
                    while(App.state!=AppSate.ServerPlayLevel){if(Time.realtimeSinceStartup>deadline)throw new TimeoutException("Host map loading; state="+App.state);yield return null;}
                    foreach (int count in testSwitch ? new int[0] : measureLoad ? new[] { 8, 16, 20, 24 } : new[] { 0 })
                    {
                        var exercise=ExerciseHostMap(count, measureLoad);while(exercise.MoveNext())yield return exercise.Current;
                        yield return null; yield return null;
                    }
                    App.instance.PauseLeave(true);
                }
                else App.instance.StopServer();
                deadline = Time.realtimeSinceStartup + 30;
                while (App.state != AppSate.Menu) { if (Time.realtimeSinceStartup > deadline) throw new TimeoutException("Leave host"); yield return null; }
                // EnterMenu changes state before its asynchronous Empty scene load.
                while(SceneManager.GetActiveScene().name!="Empty"){if(Time.realtimeSinceStartup>deadline)throw new TimeoutException("Menu scene unload");yield return null;}
                yield return null;yield return null;
                Check(active.Count == 0 && queues.Count == 0 && (!testSwitch || !(bool)Call(OriginalReceiver,"IsActive",steam)), "host shutdown removes all receive and delta queues");
                Check(originalMode ? !((Thread)receive).IsAlive : !(bool)receive.GetType().GetProperty("IsAlive", Flags).GetValue(receive, null), "receive worker stopped cycle="+cycle);
                foreach (var state in held) Check(!(bool)state.GetType().GetProperty("IsAlive", Flags).GetValue(state, null), "delta worker joined without abort");
            }
        }
        finally
        {
            friendly.SetValue(null, oldFriendly); Options.lobbyMaxPlayers = max;
            if (hadServerThreads) NetGame.instance.serverThreads = threads; else PlayerPrefs.DeleteKey("serverThreads");
            if(hadLastLobby)PlayerPrefs.SetString("LastLobby",lastLobby);else PlayerPrefs.DeleteKey("LastLobby");
            if(hadReceiveMode)PlayerPrefs.SetInt("yxmodUseCustomSteamReceive",priorReceiveMode);else PlayerPrefs.DeleteKey("yxmodUseCustomSteamReceive");
        }
    }

    [ThreadStatic] private static bool injectedRead, packetPending;
    [ThreadStatic] private static int injectedChannel;
    private static bool routeTesting;
    private static int dataThread, flushThread, routeMainThread;
    public static bool FakeAvailable(ref uint __0, int __1, ref bool __result)
    {
        if(!injectedRead)return true;
        __0=1;__result=packetPending && __1==injectedChannel;return false;
    }
    public static bool FakeRead(byte[] __0,uint __1,ref uint __2,ref CSteamID __3,int __4,ref bool __result)
    {
        if(!injectedRead)return true;
        __0[0]=0x10;__2=1;__3=new CSteamID(123456);packetPending=false;__result=true;return false;
    }
    public static bool RecordRoutingData()
    {
        if(!routeTesting)return true;
        dataThread=Thread.CurrentThread.ManagedThreadId;return false;
    }
    public static void RecordRoutingFlush()
    {
        if(routeTesting && (injectedRead || Thread.CurrentThread.ManagedThreadId==routeMainThread))flushThread=Thread.CurrentThread.ManagedThreadId;
    }
    private static void InjectOne(NetTransportSteam steam,int channel,bool threaded)
    {
        injectedRead=packetPending=true;injectedChannel=channel;
        if(threaded)Field(Receiver,"Current").SetValue(null,((IDictionary)Field(Receiver,"Active").GetValue(null))[steam]);
        try{typeof(NetTransportSteam).GetMethod("ReadPackets",Flags).Invoke(steam,new object[]{threaded});}
        finally{injectedRead=false;if(threaded)Field(Receiver,"Current").SetValue(null,null);}
    }
    private static void TestReceiveModeRouting()
    {
        const string key="yxmodUseCustomSteamReceive";
        bool had=PlayerPrefs.HasKey(key),oldStarting=NetGame.isNetStarting,oldThreaded=NetGame.instance.multithreading;
        int old=PlayerPrefs.GetInt(key,0);var steam=(NetTransportSteam)NetGame.instance.transport;
        var active=(IDictionary)Field(Receiver,"Active").GetValue(null);
        var hooks=new Harmony("yxmod.receive-switch-routing-test");
        hooks.Patch(AccessTools.Method(typeof(SteamNetworking),"IsP2PPacketAvailable"),prefix:new HarmonyMethod(typeof(HostNetworkGameProbe).GetMethod("FakeAvailable")));
        hooks.Patch(AccessTools.Method(typeof(SteamNetworking),"ReadP2PPacket"),prefix:new HarmonyMethod(typeof(HostNetworkGameProbe).GetMethod("FakeRead")));
        hooks.Patch(AccessTools.Method(typeof(NetGame),"OnData"),prefix:new HarmonyMethod(typeof(HostNetworkGameProbe).GetMethod("RecordRoutingData")));
        hooks.Patch(AccessTools.Method(typeof(NetGame),"Flush"),prefix:new HarmonyMethod(typeof(HostNetworkGameProbe).GetMethod("RecordRoutingFlush")));
        routeMainThread=Thread.CurrentThread.ManagedThreadId;routeTesting=true;
        try
        {
            PlayerPrefs.DeleteKey(key);NetGame.isNetStarting=true;NetGame.instance.multithreading=true;steam.StartThread();
            Check(!active.Contains(steam) && (bool)Call(OriginalReceiver,"IsActive",steam),"missing preference defaults to original receive");
            steam.StopThread();
            foreach(bool original in new[]{false,true})foreach(bool threaded in new[]{true,false})foreach(int channel in new[]{0,1})
            {
                PlayerPrefs.SetInt(key,original?0:1);NetGame.instance.multithreading=threaded;steam.StartThread();
                Check((bool)Call(OriginalReceiver,"IsActive",steam)==original,"selected receive mode original="+original+" threaded="+threaded+" channel="+channel);
                var nativeThread=typeof(NetTransportSteam).GetField("thread",Flags).GetValue(steam) as Thread;
                object custom=active.Contains(steam)?active[steam]:null;
                Check(original ? custom==null && (!threaded || nativeThread!=null && nativeThread.IsAlive) : (custom!=null)==threaded,"exactly the selected receive worker starts");
                dataThread=flushThread=0;int producerId=routeMainThread;
                if(threaded)
                {
                    Exception failure=null;var producer=new Thread(()=>{producerId=Thread.CurrentThread.ManagedThreadId;try{InjectOne(steam,channel,true);}catch(Exception error){failure=error;}});
                    producer.Start();Check(producer.Join(5000),"injected packet read completes");if(failure!=null)throw failure;
                }
                else InjectOne(steam,channel,false);
                steam.OnUpdate();
                Check(dataThread==(original && threaded && channel==1?producerId:routeMainThread),"message dispatched on expected thread original="+original+" threaded="+threaded+" channel="+channel);
                Check(flushThread==(original && threaded?producerId:routeMainThread),"Flush dispatched on expected thread original="+original+" threaded="+threaded);
                PlayerPrefs.SetInt(key,original?1:0);
                Check((bool)Call(OriginalReceiver,"IsActive",steam)==original,"preference change is deferred until next session");
                steam.StopThread();
                Check(!active.Contains(steam) && !(bool)Call(OriginalReceiver,"IsActive",steam) && (nativeThread==null || !nativeThread.IsAlive),"both receive modes clean up on stop");
            }
        }
        finally
        {
            steam.StopThread();routeTesting=false;hooks.UnpatchSelf();NetGame.isNetStarting=oldStarting;NetGame.instance.multithreading=oldThreaded;
            if(had)PlayerPrefs.SetInt(key,old);else PlayerPrefs.DeleteKey(key);
        }
    }
    public static bool PrivateLobby(ref ELobbyType __result) { __result=ELobbyType.k_ELobbyTypePrivate;return false; }
    public static bool CaptureSyntheticPacket(NetHost __0,byte[] __1,int __2)
    {
        if(syntheticCapture==null)return true;
        syntheticCapture.SendUnreliable(__0,__1,__2);return false;
    }
    private static long collectTicks, collectCalls, humanTicks, humanCalls;
    public static void BeginMeasure(out long __state) { __state=Stopwatch.GetTimestamp(); }
    public static void EndCollect(long __state) { collectTicks+=Stopwatch.GetTimestamp()-__state;collectCalls++; }
    public static void EndHuman(long __state) { humanTicks+=Stopwatch.GetTimestamp()-__state;humanCalls++; }
    private static int drivePhase=-1;
    private static void DrivePeers(List<NetPlayer> players)
    {
        int phase=(int)(Time.fixedTime*2);
        if(phase==drivePhase)return;drivePhase=phase;
        for(int i=0;i<players.Count;i++)
        {
            var player=players[i];
            Field(typeof(NetPlayer),"walkForward").SetValue(player,.65f);
            Field(typeof(NetPlayer),"cameraYaw").SetValue(player,(float)((phase*30+i*15)%360));
            Field(typeof(NetPlayer),"leftExtend").SetValue(player,(phase%8<4)?1f:0f);
            Field(typeof(NetPlayer),"rightExtend").SetValue(player,(phase%8<4)?1f:0f);
        }
    }
    private static IEnumerator ExerciseHostMap(int peerCount = 0, bool measureLoad = false)
    {
        if (peerCount == 0) peerCount=int.Parse(File.ReadAllText(Path.Combine(Doorstop.Entrypoint.Output,"host-network-peer-count.txt")));
        Field(Scheduling,"DiagnosticsEnabled").SetValue(null,true);
        var game=NetGame.instance;var original=game.transport;
        var holder=new GameObject("HostMapCapture");var capture=holder.AddComponent<WireCaptureTransport>();capture.CountOnly=true;
        var spawned=new List<NetPlayer>();
        var peers=new List<NetHost>();var owners=new List<NetNotificationQueue>();
        var states=(IDictionary)Field(Scheduling,"queues").GetValue(null);
        var measureHook=new Harmony("yxmod.host-measure");
        var measurePrefix=new HarmonyMethod(typeof(HostNetworkGameProbe).GetMethod("BeginMeasure"));
        measureHook.Patch(AccessTools.Method(typeof(NetScope),"Collect"),prefix:measurePrefix,postfix:new HarmonyMethod(typeof(HostNetworkGameProbe).GetMethod("EndCollect")));
        measureHook.Patch(AccessTools.Method(typeof(Human),"FixedUpdate"),prefix:measurePrefix,postfix:new HarmonyMethod(typeof(HostNetworkGameProbe).GetMethod("EndHuman")));
        var camera=Camera.main;if(camera==null)camera=UnityEngine.Object.FindObjectOfType<Camera>();
        Check(camera!=null,"host render camera exists");
        var priorTarget=camera.targetTexture;var target=new RenderTexture(1280,720,24);target.Create();camera.targetTexture=target;
        long renderTicks=0, rendered=0;collectTicks=humanTicks=collectCalls=humanCalls=0;
        var captureHook=new Harmony("yxmod.synthetic-packet-capture");
        var prefix=new HarmonyMethod(typeof(HostNetworkGameProbe).GetMethod("CaptureSyntheticPacket"));
        var sendReliable=AccessTools.DeclaredMethod(typeof(NetTransportSteam),"SendReliable");
        var sendUnreliable=AccessTools.DeclaredMethod(typeof(NetTransportSteam),"SendUnreliable");
        captureHook.Patch(sendReliable,prefix:prefix);captureHook.Patch(sendUnreliable,prefix:prefix);
        HostNetworkLoadMeasure load = measureLoad ? new HostNetworkLoadMeasure(Receiver, Doorstop.Entrypoint.Output) : null;
        foreach(DictionaryEntry item in states)owners.Add((NetNotificationQueue)item.Key);
        long before=0;foreach(DictionaryEntry item in states)before+=(long)Field(item.Value.GetType(),"Completed").GetValue(item.Value);
        try
        {
            syntheticCapture=capture;
            for(uint i=0;i<peerCount;i++)
            {
                var peer=new NetHost(new CSteamID(i+1000),"synthetic"){hostId=i+1000,isReady=true};
                var owner=owners[(int)i%owners.Count];peer.notificationQueue=owner;owner.clients.Add(peer);game.allclients.Add(peer);peers.Add(peer);
            }
            foreach(var peer in peers)
            {
                var player=NetPlayer.SpawnPlayer(peer.hostId+1000,peer,false,"0",0,new byte[0]);
                spawned.Add(player);game.players.Add(player);player.StartNetwork();Game.instance.Respawn(player.human,Vector3.zero);
            }
            Log("HOST_WARMUP players="+spawned.Count);
            float warmUntil=Time.realtimeSinceStartup+30;
            while(Time.realtimeSinceStartup<warmUntil){if(load!=null)load.Feed(peers,spawned);else DrivePeers(spawned);camera.Render();yield return null;}
            Call(Scheduling,"WaitIdle");
            foreach(var peer in peers)peer.FlushBuffer(capture);
            Interlocked.Exchange(ref capture.PacketCount,0);Interlocked.Exchange(ref capture.ByteCount,0);
            collectTicks=humanTicks=collectCalls=humanCalls=0;
            before=0;
            foreach(DictionaryEntry item in states)
            {
                before+=(long)Field(item.Value.GetType(),"Completed").GetValue(item.Value);
                foreach(var metric in new[]{"EncodeTicks","EnqueueTicks","WaitTicks","CompletionWakeups"})Field(item.Value.GetType(),metric).SetValue(item.Value,0L);
                Field(item.Value.GetType(),"PeakPending").SetValue(item.Value,0);
            }
            Log("HOST_ENTITIES players="+spawned.Count+"; rigidbodies="+UnityEngine.Object.FindObjectsOfType<Rigidbody>().Length);
            if(load!=null)load.Begin(peerCount);
            float until=Time.realtimeSinceStartup+(measureLoad ? 12 : 8);
            while(Time.realtimeSinceStartup<until)
            {
                if(load!=null) { load.EndFrame(); load.Feed(peers,spawned); }
                else
                {
                DrivePeers(spawned);
                int frame=Math.Max(1,NetGame.serverFrameId-2);
                var ack=NetStream.AllocStream();ack.WriteFrameId(frame,frame);
                foreach(var scope in NetScope.all)foreach(var peer in peers){ack.Seek(0);scope.OnReceiveAck(peer,ack,frame);}
                ack.Release();
                }
                var renderStart=Stopwatch.GetTimestamp();camera.Render();renderTicks+=Stopwatch.GetTimestamp()-renderStart;rendered++;yield return null;
            }
            if(load!=null)load.Finish();
            Log("HOST_TIMING rendered="+rendered+"; renderMs="+(renderTicks*1000.0/Stopwatch.Frequency)+"; collectMs="+(collectTicks*1000.0/Stopwatch.Frequency)+"; collectCalls="+collectCalls+"; humanFixedMs="+(humanTicks*1000.0/Stopwatch.Frequency)+"; humanCalls="+humanCalls);
            Call(Scheduling,"WaitIdle");foreach(var peer in peers)peer.FlushBuffer(capture);
            long after=0;foreach(DictionaryEntry item in states)
            {
                after+=(long)Field(item.Value.GetType(),"Completed").GetValue(item.Value);
                foreach(var metric in new[]{"EncodeTicks","EnqueueTicks","WaitTicks","PeakPending","Discarded","CompletionWakeups"}) Log("HOST_METRIC "+metric+"="+Field(item.Value.GetType(),metric).GetValue(item.Value)+"; frequency="+Stopwatch.Frequency);
                Check(Field(item.Value.GetType(),"Failure").GetValue(item.Value)==null,"real map delta encoding has no worker failure");
            }
            Log("HOST_MAP id=1880991247; syntheticPeers="+peerCount+"; scopes="+NetScope.all.Count+"; deltaTasks="+(after-before)+"; packets="+capture.PacketCount+"; bytes="+capture.ByteCount);
            Check(after>before && capture.PacketCount>0,"real host map snapshots encode and send for configured synthetic peers");
        }
        finally
        {
            if(load!=null)load.Dispose();
            Call(Scheduling,"WaitIdle");
            foreach(var player in spawned){game.players.Remove(player);player.DespawnPlayer();}
            camera.targetTexture=priorTarget;target.Release();UnityEngine.Object.DestroyImmediate(target);
            measureHook.UnpatchSelf();
            foreach(var peer in peers){peer.notificationQueue.clients.Remove(peer);game.allclients.Remove(peer);peer.unreliableStream.Release();}
            Field(Scheduling,"DiagnosticsEnabled").SetValue(null,false);
            syntheticCapture=null;
            captureHook.Unpatch(sendReliable,HarmonyPatchType.Prefix,"yxmod.synthetic-packet-capture");
            captureHook.Unpatch(sendUnreliable,HarmonyPatchType.Prefix,"yxmod.synthetic-packet-capture");
            game.transport=original;UnityEngine.Object.DestroyImmediate(holder);
        }
    }

    private static void TestScopeIndex()
    {
        var objects = new List<GameObject>(); var scopes = new List<NetScope>();
        try
        {
            for (uint i = 0; i < 512; i++)
            {
                var obj = new GameObject("IndexProbe"); obj.SetActive(false); objects.Add(obj);
                var scope = obj.AddComponent<NetScope>(); scope.netId = 3000 + i; obj.SetActive(true); scopes.Add(scope);
            }
            for (int i = 0; i < scopes.Count; i++) CheckReference(NetScope.Find(scopes[i].netId), scopes[i]);
            int builds = (int)Field(Scheduling, "ScopeIndexBuilds").GetValue(null);
            var watch = Stopwatch.StartNew(); NetScope found = null;
            for (int n = 0; n < 200000; n++) found = NetScope.Find(3511);
            watch.Stop(); double indexed = watch.Elapsed.TotalMilliseconds;
            watch.Restart();
            for (int n = 0; n < 200000; n++)
                for (int i = 0; i < NetScope.all.Count; i++) if (NetScope.all[i].netId == 3511) { found = NetScope.all[i]; break; }
            watch.Stop();
            Log("INDEX_LOOKUP count=200000; scopes=" + NetScope.all.Count + "; indexedMs=" + indexed.ToString("F3") + "; originalScanMs=" + watch.Elapsed.TotalMilliseconds.ToString("F3"));
            Check(builds == (int)Field(Scheduling, "ScopeIndexBuilds").GetValue(null), "stable scope lookups reuse the index");
            objects[0].SetActive(false); Check(NetScope.Find(3000) == null, "disabled scope leaves index");
            objects[0].SetActive(true); CheckReference(NetScope.Find(3000), scopes[0]);
            uint dynamicId=NetStream.GetDynamicScopeId();
            scopes[0].AssignNetId(dynamicId); Check(NetScope.Find(3000) == null && NetScope.Find(dynamicId) == scopes[0], "dynamic ID reassignment invalidates index");
        }
        finally { foreach (var obj in objects) UnityEngine.Object.DestroyImmediate(obj); }
        Check(NetScope.Find(3511) == null, "destroyed scope leaves index");
    }
    private static void CheckReference(object a, object b) { if (!ReferenceEquals(a,b)) throw new InvalidOperationException("Scope lookup differs"); }

    private static void TestWireAndWorkers()
    {
        var original = NetGame.instance.transport;
        var holder = new GameObject("WireCapture"); var capture = holder.AddComponent<WireCaptureTransport>();
        NetGame.instance.transport = capture;
        try
        {
            var serial = EncodeScenario(capture, false);
            var parallel = EncodeScenario(capture, true);
            Check(serial.Count == parallel.Count && serial.Count > 0, "serial and parallel produce equal packet counts");
            foreach (var item in serial)
            {
                if(!parallel.ContainsKey(item.Key))throw new InvalidOperationException("Missing peer packet sequence "+item.Key);
                if (!Equal(item.Value, parallel[item.Key]))
                {
                    var other=parallel[item.Key]; int first=0;
                    while(first<item.Value.Length && first<other.Length && item.Value[first]==other[first]) first++;
                    Log("WIRE_DIFFER key="+item.Key+"; lengths="+item.Value.Length+","+other.Length+"; offset="+first+"; serial="+BitConverter.ToString(item.Value)+"; parallel="+BitConverter.ToString(other));
                    throw new InvalidOperationException("Wire bytes differ: " + item.Key);
                }
            }
            Check(true, "all meaningful wire bits match the original synchronous encoder; unused padding excluded");
        }
        finally { NetGame.instance.transport = original; UnityEngine.Object.DestroyImmediate(holder); }
    }
    private static Dictionary<string, byte[]> EncodeScenario(WireCaptureTransport capture, bool parallel)
    {
        capture.Reset();
        var holder = new GameObject("WireScope"); holder.SetActive(false);
        var scope = holder.AddComponent<NetScope>(); scope.netId = 30;
        holder.AddComponent<NetIdentity>().sceneId = 1;
        var behavior = holder.AddComponent<WireProbeBehavior>();
        holder.SetActive(true); scope.StartNetwork();
        var queues = new[] { new NetNotificationQueue(), new NetNotificationQueue() };
        var clients = new List<NetHost>();
        bool had = PlayerPrefs.HasKey("serverThreads"); int previous = NetGame.instance.serverThreads;
        var states = new List<object>();
        NetStream baseline = null, next = null;
        try
        {
            NetGame.instance.serverThreads = parallel ? 2 : 0;
            foreach (var queue in queues)
            {
                queue.StartNotifyThread();
                var all = (IDictionary)Field(Scheduling, "queues").GetValue(null); states.Add(all[queue]);
            }
            for (uint i = 1; i <= 8; i++)
            {
                var client = new NetHost(i, "test") { hostId = i, isReady = true };
                queues[i % 2].clients.Add(client); clients.Add(client);
            }
            baseline = NetStream.AllocStream(); behavior.Offset = .25f; behavior.CollectState(baseline);
            var frames = typeof(NetScope).GetField("frames", Flags).GetValue(scope);
            frames.GetType().GetMethod("PushState").Invoke(frames, new object[] { 100, baseline.AddRef() });
            foreach (var queue in queues) queue.NotifyClients(scope, 100, 100, baseline);
            Call(Scheduling, "WaitIdle");
            foreach (var client in clients) client.FlushBuffer(capture);
            foreach (var client in clients)
            {
                var ack = NetStream.AllocStream(); ack.WriteFrameId(100, 100); ack.Seek(0);
                scope.OnReceiveAck(client, ack, 100); ack.Release();
            }
            next = NetStream.AllocStream(); behavior.Offset = 1.25f; behavior.CollectState(next);
            var watch = Stopwatch.StartNew();
            for (int frame = 101; frame < 121; frame++) foreach (var queue in queues) queue.NotifyClients(scope, frame, frame, next);
            double submit = watch.Elapsed.TotalMilliseconds;
            Call(Scheduling, "WaitIdle"); watch.Stop();
            foreach (var client in clients) client.FlushBuffer(capture);
            Log("ENCODE parallel=" + parallel + "; peers=8; states=160; mainSubmitMs=" + submit.ToString("F3") + "; completeMs=" + watch.Elapsed.TotalMilliseconds.ToString("F3"));
            if (parallel)
            {
                var threadIds = new HashSet<int>();
                foreach (var state in states)
                {
                    int id = (int)Field(state.GetType(), "WorkerThreadId").GetValue(state); threadIds.Add(id);
                    Check(id != Thread.CurrentThread.ManagedThreadId, "delta encoding worker differs from main thread");
                    Check(Field(state.GetType(), "Failure").GetValue(state) == null, "delta worker has no failure");
                }
                Check(threadIds.Count == 2, "both host delta workers execute independently");
            }
            var result=capture.Snapshot();
            if(parallel)
            {
                Exception waitError=null;
                var waiter=new Thread(()=>{try{for(int n=0;n<500;n++)Call(Scheduling,"WaitIdle");}catch(Exception error){waitError=error;}}){IsBackground=true};
                waiter.Start();
                for(int n=0;n<500;n++)foreach(var queue in queues)queue.NotifyClients(scope,121+n,121+n,next);
                Check(waiter.Join(10000),"concurrent WaitIdle and repeated enqueue finish without lost wakeup");
                Call(Scheduling,"WaitIdle");Check(waitError==null,"concurrent WaitIdle has no exception");
            }
            return result;
        }
        finally
        {
            foreach (var queue in queues) queue.StopNotifyThreadPhase1();
            foreach (var state in states) Check(!(bool)state.GetType().GetProperty("IsAlive", Flags).GetValue(state, null), "test delta worker stops cooperatively");
            foreach (var client in clients) client.unreliableStream.Release();
            var frames=typeof(NetScope).GetField("frames",Flags).GetValue(scope);
            frames.GetType().GetMethod("DropOldStates").Invoke(frames,new object[]{int.MaxValue});
            frames.GetType().GetMethod("DropOldEvents").Invoke(frames,new object[]{int.MaxValue});
            if (baseline != null) baseline.Release(); if (next != null) next.Release();
            if (had) NetGame.instance.serverThreads = previous; else PlayerPrefs.DeleteKey("serverThreads");
            UnityEngine.Object.DestroyImmediate(holder);
        }
    }
    private static bool Equal(byte[] a, byte[] b) { if (a.Length != b.Length) return false; for (int i=0;i<a.Length;i++) if(a[i]!=b[i])return false; return true; }

    private static void TestReceiveAndFragments()
    {
        var transport = (NetTransportSteam)NetGame.instance.transport;
        bool old = NetGame.instance.multithreading;
        object worker = null;
        try
        {
            NetGame.instance.multithreading = true; transport.StartThread();
            var active = (IDictionary)Field(Receiver, "Active").GetValue(null); worker = active[transport];
            Check(NetGame.instance.multithreading && worker != null, "transport no longer forces multithreading off");
            Exception failed = null;
            var injector = new Thread(() =>
            {
                try
                {
                    Field(Receiver, "Current").SetValue(null, worker);
                    for (int channel=0;channel<2;channel++)
                    {
                        // Interleaved senders must never share multipart state.
                        byte[][] expected = { new byte[1801], new byte[2401] };
                        for (int sender=0;sender<2;sender++) for(int i=0;i<expected[sender].Length;i++) expected[sender][i]=(byte)(1+(i+sender)%254);
                        int chunk = NetStream.CalculateSizeForTier(0)-4;
                        for(int part=0;part<3;part++) for(int sender=0;sender<2;sender++)
                        {
                            int total=(expected[sender].Length+chunk-1)/chunk; if(part>=total)continue;
                            int length=Math.Min(chunk,expected[sender].Length-part*chunk);
                            byte[] packet=NetStream.AllocateBuffer(0); int remain=total-part-1;
                            packet[0]=0;packet[1]=(byte)(remain>>16);packet[2]=(byte)(remain>>8);packet[3]=(byte)remain;
                            Array.Copy(expected[sender],part*chunk,packet,4,length);
                            SteamPatch.GetMethod("ProcessPacket",Flags).Invoke(null,new object[]{transport,new CSteamID((ulong)(100+sender)),packet,0,length+4,channel,true});
                        }
                    }
                }
                catch(Exception error) { failed=error; }
            });
            injector.Start(); injector.Join(); if(failed!=null)throw failed;
            var packets=(IEnumerable)Field(Receiver,"packets").GetValue(worker);
            int count=0;
            foreach(var packet in packets)
            {
                var type=packet.GetType(); int bytes=(int)Field(type,"Bytes").GetValue(packet);
                byte[] data=(byte[])Field(type,"Buffer").GetValue(packet);
                ulong sender=((CSteamID)Field(type,"Remote").GetValue(packet)).m_SteamID-100;
                Check(bytes==(sender==0?1801:2401),"multipart preserves sender length");
                for(int i=0;i<bytes;i++)if(data[i]!=(byte)(1+(i+(int)sender)%254))throw new InvalidOperationException("Fragment payload differs");
                count++;
            }
            Check(count==4,"background assembly isolates both senders and both channels");
            Check((long)Field(Receiver,"Delivered").GetValue(worker)==0,"receive worker does not invoke game callbacks");
            // Deliberately leave queued payloads; StopThread must release all of them.
            transport.StopThread();
            Check((int)Receiver.GetProperty("Pending",Flags).GetValue(worker,null)==0,"shutdown releases queued receive buffers");
            Check(!(bool)Receiver.GetProperty("IsAlive",Flags).GetValue(worker,null),"background receiver joins on stop");
        }
        finally { transport.StopThread(); NetGame.instance.multithreading=old; }
    }
    private static void TestMainThreadReceive()
    {
        var game=NetGame.instance;var steam=(NetTransportSteam)game.transport;
        bool wasServer=NetGame.isServer,wasThreaded=game.multithreading;
        var holder=new GameObject("ReceiveAckScope");var scope=holder.AddComponent<NetScope>();scope.netId=45;Call(Scheduling,"InvalidateScopes");
        var capture=holder.AddComponent<WireCaptureTransport>();
        var peer=new NetHost(new CSteamID(123456),"probe"){hostId=123,isReady=true};
        object worker=null;
        try
        {
            game.multithreading=true;steam.StartThread();worker=((IDictionary)Field(Receiver,"Active").GetValue(null))[steam];
            var input=NetGame.BeginMessage(NetMsgId.Delta);input.WriteNetId(scope.netId);input.WriteFrameId(123,0);
            int length=input.UseBuffedSize();var payload=NetStream.AllocateBuffer(0);Array.Copy(input.GetOriginalBuffer(),payload,length);input.Release();
            Exception failure=null;var producer=new Thread(()=>{try{Field(Receiver,"Current").SetValue(null,worker);SteamPatch.GetMethod("ProcessPacket",Flags).Invoke(null,new object[]{steam,new CSteamID(123456),payload,0,length,1,true});}catch(Exception error){failure=error;}});
            producer.Start();producer.Join();if(failure!=null)throw failure;
            var remoteStates=(IDictionary)typeof(NetScope).GetField("remoteStates",Flags).GetValue(scope);
            Check(remoteStates.Count==0,"background reception does not apply ACK state");
            game.transport=capture;game.allclients.Add(peer);NetGame.isServer=true;
            Receiver.GetMethod("Pump",Flags).Invoke(worker,null);
            Check(remoteStates.Contains((uint)123),"main-thread pump routes original Delta ACK message");
            var state=remoteStates[(uint)123];Check((int)Field(state.GetType(),"acknowledgedFrame").GetValue(state)==123,"stock ACK decoder preserves frame ID");
            Check((long)Field(Receiver,"Delivered").GetValue(worker)==1,"queued game callback delivered exactly once");
        }
        finally
        {
            steam.StopThread();game.allclients.Remove(peer);peer.unreliableStream.Release();
            NetGame.isServer=wasServer;game.multithreading=wasThreaded;game.transport=steam;UnityEngine.Object.DestroyImmediate(holder);
        }
    }
    private static void TestReceiveBackpressure()
    {
        var steam=(NetTransportSteam)NetGame.instance.transport;bool old=NetGame.instance.multithreading;
        object worker=null;Thread producer=null;Exception failure=null;
        var blocked=new ManualResetEvent(false);
        try
        {
            NetGame.instance.multithreading=true;steam.StartThread();worker=((IDictionary)Field(Receiver,"Active").GetValue(null))[steam];
            var enqueue=Receiver.GetMethod("Enqueue",Flags);
            producer=new Thread(()=>
            {
                try
                {
                    for(int i=0;i<4097;i++)
                    {
                        if(i==4096)blocked.Set();
                        enqueue.Invoke(worker,new object[]{new CSteamID(123),NetStream.AllocateBuffer(0),0,1,1,false});
                    }
                }
                catch(Exception error){failure=error;}
            });
            producer.Start();Check(blocked.WaitOne(10000),"receive overload reaches bounded queue");
            Check((int)Receiver.GetProperty("Pending",Flags).GetValue(worker,null)==4096,"receive queue remains bounded under overload");
            steam.StopThread();Check(producer.Join(5000),"shutdown wakes a producer blocked by backpressure");
            if(failure!=null)throw failure;
            Check((int)Receiver.GetProperty("Pending",Flags).GetValue(worker,null)==0,"overload shutdown releases every queued buffer");
        }
        finally{steam.StopThread();if(producer!=null)producer.Join();blocked.Dispose();NetGame.instance.multithreading=old;}
    }
    private static NetTransportSteam stopDuringCallback;
    private static void TestCancelledStart()
    {
        var steam=(NetTransportSteam)NetGame.instance.transport;bool old=NetGame.instance.multithreading;
        try
        {
            NetGame.instance.multithreading=true;NetGame.isNetStarting=true;steam.StartThread();
            var active=(IDictionary)Field(Receiver,"Active").GetValue(null);var worker=active[steam];
            NetGame.isNetStarting=false;steam.OnUpdate();
            Check(active.Count==0 && !(bool)Receiver.GetProperty("IsAlive",Flags).GetValue(worker,null),"cancelled or failed host startup releases the receiver");
        }
        finally{NetGame.isNetStarting=false;steam.StopThread();NetGame.instance.multithreading=old;}
    }
    public static bool StopReceiverFromCallback()
    {
        if(stopDuringCallback==null)return true;
        stopDuringCallback.StopThread();return false;
    }
    private static void TestReceiveDisconnectDuringPump()
    {
        var steam=(NetTransportSteam)NetGame.instance.transport;bool old=NetGame.instance.multithreading;
        var harmony=new Harmony("yxmod.disconnect-receive-test");
        var onData=AccessTools.DeclaredMethod(typeof(NetGame),"OnData");
        harmony.Patch(onData,prefix:new HarmonyMethod(typeof(HostNetworkGameProbe).GetMethod("StopReceiverFromCallback")));
        try
        {
            NetGame.instance.multithreading=true;steam.StartThread();var worker=((IDictionary)Field(Receiver,"Active").GetValue(null))[steam];
            for(int i=0;i<2;i++)Receiver.GetMethod("Enqueue",Flags).Invoke(worker,new object[]{new CSteamID(123),NetStream.AllocateBuffer(0),0,1,1,false});
            stopDuringCallback=steam;Receiver.GetMethod("Pump",Flags).Invoke(worker,null);
            Check(!(bool)Receiver.GetProperty("IsAlive",Flags).GetValue(worker,null) && (int)Receiver.GetProperty("Pending",Flags).GetValue(worker,null)==0,"disconnect inside a queued callback safely stops the remaining batch");
        }
        finally{stopDuringCallback=null;steam.StopThread();NetGame.instance.multithreading=old;harmony.Unpatch(onData,HarmonyPatchType.Prefix,"yxmod.disconnect-receive-test");}
    }
}

public sealed class WireProbeBehavior : MonoBehaviour, INetBehavior
{
    internal float Offset;
    private readonly NetFloat encoder = new NetFloat(1000,24,3,10);
    public void StartNetwork(NetIdentity identity) { }
    public void CollectState(NetStream stream) { for(int i=0;i<64;i++)encoder.CollectState(stream,Offset+i*.125f); }
    public void CalculateDelta(NetStream a,NetStream b,NetStream result) { for(int i=0;i<64;i++)encoder.CalculateDelta(a,b,result); }
    public void AddDelta(NetStream a,NetStream delta,NetStream result) { for(int i=0;i<64;i++)encoder.AddDelta(a,delta,result); }
    public int CalculateMaxDeltaSizeInBits() { return 64*26; }
    public void ApplyState(NetStream state) { for(int i=0;i<64;i++)encoder.ApplyState(state); }
    public void ApplyLerpedState(NetStream a,NetStream b,float mix) { }
    public void SetMaster(bool master) { }
    public void ResetState(int checkpoint,int sub) { }
}

public sealed class WireCaptureTransport : NetTransport
{
    internal bool CountOnly;
    internal long PacketCount,ByteCount;
    private readonly object gate=new object();
    private readonly Dictionary<string,byte[]> packets=new Dictionary<string,byte[]>();
    private readonly Dictionary<uint,int> counts=new Dictionary<uint,int>();
    internal void Reset() { lock(gate){packets.Clear();counts.Clear();} }
    internal Dictionary<string,byte[]> Snapshot(){lock(gate)return new Dictionary<string,byte[]>(packets);}
    public override void SendUnreliable(NetHost host,byte[] data,int len)
    {
        Interlocked.Increment(ref PacketCount);Interlocked.Add(ref ByteCount,len);if(CountOnly)return;
        lock(gate){int count;counts.TryGetValue(host.hostId,out count);counts[host.hostId]=count+1;var copy=new byte[len];Array.Copy(data,copy,len);packets.Add(host.hostId+":"+count,Canonicalize(copy));}
    }
    private static byte[] Canonicalize(byte[] data)
    {
        // The original pooled stream leaves alignment/trailing padding unspecified.
        // Decode with stock NetStream, then compare every meaningful encoded bit.
        var input=NetStream.AllocStream(data);
        var output=new MemoryStream();var writer=new BinaryWriter(output);
        try
        {
            var kind=input.ReadMsgId();if(kind!=NetMsgId.Container)throw new InvalidOperationException("Expected Container");
            writer.Write((int)kind);writer.Write(input.ReadUInt32(4));int container=(int)input.ReadUInt32(22);writer.Write(container);
            while(true)
            {
                var message=input.ReadStream(true);if(message==null)break;
                try
                {
                    var id=message.ReadMsgId();if(id!=NetMsgId.Delta)throw new InvalidOperationException("Expected Delta");
                    uint scope=message.ReadNetId();int baseFrame=message.ReadFrameId(container);int frame=message.ReadFrameId(container);
                    var baseline=NetStream.AllocStream();var reconstructed=NetStream.AllocStream();var expected=NetStream.AllocStream();
                    try
                    {
                        var encoder=new NetFloat(1000,24,3,10);
                        for(int i=0;i<64;i++){encoder.CollectState(baseline,.25f+i*.125f);encoder.CollectState(expected,(frame==100?.25f:1.25f)+i*.125f);}
                        baseline.Seek(0);
                        for(int i=0;i<64;i++)encoder.AddDelta(baseFrame==0?null:baseline,message,reconstructed);
                        for(int i=0;i<expected.UseBuffedSize();i++)if(expected.GetOriginalBuffer()[i]!=reconstructed.GetOriginalBuffer()[i])throw new InvalidOperationException("Stock delta decoder reconstructs a different state");
                        int bits=message.position;var bytes=new byte[(bits+7)/8];Array.Copy(message.GetOriginalBuffer(),bytes,bytes.Length);
                        if((bits&7)!=0)bytes[bytes.Length-1]&=(byte)(255<<(8-(bits&7)));
                        writer.Write(bits);writer.Write(bytes);
                    }
                    finally{baseline.Release();reconstructed.Release();expected.Release();}
                }
                finally{message.Release();}
            }
            return output.ToArray();
        }
        finally{input.Release();writer.Dispose();output.Dispose();}
    }
    public override void SendReliable(NetHost host,byte[] data,int len){SendUnreliable(host,data,len);}
    public override void Init(){} public override void StartServer(OnStartHostDelegate callback,object args=null){}
    public override void StopServer(){} public override void JoinGame(object address,OnJoinGameDelegate callback){}
    public override void StartThread(){} public override void StopThread(){} public override void LeaveGame(){}
    public override void OnUpdate(){} public override bool ConnectionEquals(object connection,NetHost host){return Equals(connection,host.connection);}
    public override string GetMyName(){return "test";}
}
