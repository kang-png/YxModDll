using Multiplayer;
using HarmonyLib;
using Steamworks;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using UnityEngine;
using YxModDll.Mod;
using YxModDll.Patches;
using static Multiplayer.NetTransport;
using static Multiplayer.NetTransportSteam;



namespace YxModDll.Patches
{
    // Capture the game's IL before Patcher2 installs native entry-point jumps.
    // Session selection stays fixed until StopThread, including reads by Worker.
    [Obfuscation(Exclude = true, Feature = "renaming,hidemethods", ApplyToMembers = true)]
    internal static class OriginalSteamReceive
    {
        private static readonly HashSet<NetTransportSteam> sessions = new HashSet<NetTransportSteam>();

        internal static void Install()
        {
            var harmony = new Harmony("yxmod.original-steam-receive");
            // JoinGame starts the transport before the handshake sets NetGame.isClient.
            harmony.Patch(AccessTools.DeclaredMethod(typeof(NetGame), "JoinGame"),
                transpiler: new HarmonyMethod(typeof(OriginalSteamReceive), nameof(RouteClientStart)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(NetTransportSteam), "HandleReliableQueue"),
                transpiler: new HarmonyMethod(typeof(OriginalSteamReceive), nameof(RestoreReliableOwnership)));
            foreach (string name in new[] { "StartThread", "StopThread", "OnUpdate", "ReadPackets" })
                harmony.CreateReversePatcher(AccessTools.DeclaredMethod(typeof(NetTransportSteam), name),
                    new HarmonyMethod(typeof(OriginalSteamReceive).GetMethod("Original" + name, BindingFlags.Static | BindingFlags.NonPublic)))
                    .Patch(HarmonyReversePatchType.Original);
        }

        private static IEnumerable<CodeInstruction> RouteClientStart(IEnumerable<CodeInstruction> instructions)
        {
            return Transpilers.MethodReplacer(instructions, AccessTools.Method(typeof(NetTransport), "StartThread"),
                AccessTools.Method(typeof(OriginalSteamReceive), nameof(StartClientTransport)));
        }

        private static void StartClientTransport(NetTransport transport)
        {
            var steam = transport as NetTransportSteam;
            if (steam == null) { transport.StartThread(); return; }
            Patcher_NetTransportSteam.StopThread(steam);
            Start(steam);
        }

        private static IEnumerable<CodeInstruction> RestoreReliableOwnership(IEnumerable<CodeInstruction> instructions)
        {
            return Transpilers.MethodReplacer(instructions, AccessTools.Method(typeof(NetGame), "OnData"),
                AccessTools.Method(typeof(OriginalSteamReceive), nameof(DeliverReliable)));
        }

        private static void DeliverReliable(NetGame game, object connection, byte[] buffer, int tier, int bytes)
        {
            NetworkReceiveWorker.RestoreQueuedBuffer(buffer);
            game.OnData(connection, buffer, tier, bytes);
        }

        internal static bool IsActive(NetTransportSteam instance)
        {
            lock (sessions) return sessions.Contains(instance);
        }

        internal static void StopAll()
        {
            // StopThread joins the original Worker. Never hold its session lock while joining.
            NetTransportSteam[] active;
            lock (sessions)
            {
                active = new NetTransportSteam[sessions.Count];
                sessions.CopyTo(active);
            }
            foreach (var transport in active) Stop(transport);
        }

        internal static void Start(NetTransportSteam instance)
        {
            if (Patcher_NetTransportSteam.Quitting) return;
            lock (sessions) sessions.Add(instance);
            OriginalStartThread(instance);
        }

        internal static void Stop(NetTransportSteam instance)
        {
            if (!IsActive(instance)) return;
            // Worker may still call ReadPackets while StopThread is joining it.
            OriginalStopThread(instance);
            lock (sessions) sessions.Remove(instance);
        }

        internal static void Update(NetTransportSteam instance) { OriginalOnUpdate(instance); }
        internal static void Read(NetTransportSteam instance, bool threaded) { OriginalReadPackets(instance, threaded); }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void OriginalStartThread(NetTransportSteam instance) { throw new NotSupportedException("Original StartThread is not installed"); }
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void OriginalStopThread(NetTransportSteam instance) { throw new NotSupportedException("Original StopThread is not installed"); }
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void OriginalOnUpdate(NetTransportSteam instance) { throw new NotSupportedException("Original OnUpdate is not installed"); }
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void OriginalReadPackets(NetTransportSteam instance, bool threaded) { throw new NotSupportedException("Original ReadPackets is not installed"); }
    }

    public class Patcher_NetTransportSteam : MonoBehaviour
    {

        private static FieldInfo _lobbyID;
        private static FieldInfo _lobbyStatus;
        private static FieldInfo _startHostCallback;
        private static FieldInfo _onListLobbies;
        private static FieldInfo _mLobbyList;
        private static FieldInfo _remoteUsers;

        private static FieldInfo __name;
        private static FieldInfo __lobbyId;

        private struct MultipartKey : IEquatable<MultipartKey>
        {
            public ulong steamId;
            public int channel;

            public bool Equals(MultipartKey other)
            {
                return steamId == other.steamId && channel == other.channel;
            }

            public override bool Equals(object obj)
            {
                return obj is MultipartKey other && Equals(other);
            }

            public override int GetHashCode()
            {
                unchecked
                {
                    return ((int)steamId * 397) ^ (int)(steamId >> 32) ^ channel;
                }
            }
        }

        private sealed class MultipartState
        {
            public byte[] buffer;
            public int bufferTier;
            public uint offset;
            public int lastRemaining;
        }

        private static readonly Dictionary<NetTransportSteam, Dictionary<MultipartKey, MultipartState>> multipartStates =
            new Dictionary<NetTransportSteam, Dictionary<MultipartKey, MultipartState>>();

        private sealed class LobbySearchState
        {
            public int attempt;
            public readonly Dictionary<ulong, FriendInfo> lobbies = new Dictionary<ulong, FriendInfo>();
        }

        private const int LobbySearchStrategyCount = 17;
        private static readonly Dictionary<NetTransportSteam, LobbySearchState> lobbySearchStates =
            new Dictionary<NetTransportSteam, LobbySearchState>();

        private sealed class BigPacketState
        {
            public float windowStart;
            public int count;
        }

        private const float BigPacketWindowSeconds = 10f;
        private const int BigPacketKickLimit = 20;
        private static readonly Dictionary<ulong, BigPacketState> bigPacketStates =
            new Dictionary<ulong, BigPacketState>();


        //public static string fangjianmingzi = SteamFriends.GetPersonaName();
        //public static int xujiarenshu = 0;
        //public static bool dangqianrenshupaixu;
        //public static bool simifangjian;
        //public static bool danyexianshi;
        //public static bool haoyoufangjian;
        private void Awake()
        {
            //ShowMethod = typeof(NetChat).GetMethod("Show", BindingFlags.NonPublic | BindingFlags.Instance);
            _lobbyID = typeof(NetTransportSteam).GetField("lobbyID", BindingFlags.Public | BindingFlags.Instance);
            _lobbyStatus = typeof(NetTransportSteam).GetField("lobbyStatus", BindingFlags.NonPublic | BindingFlags.Instance);
            _startHostCallback = typeof(NetTransportSteam).GetField("startHostCallback", BindingFlags.NonPublic | BindingFlags.Instance);
            _onListLobbies = typeof(NetTransportSteam).GetField("onListLobbies", BindingFlags.NonPublic | BindingFlags.Instance);
            _mLobbyList = typeof(NetTransportSteam).GetField("m_LobbyList", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            _remoteUsers = typeof(NetTransportSteam).GetField("remoteUsers", BindingFlags.NonPublic | BindingFlags.Instance);

            __name = typeof(NetTransportSteam.FriendInfo).GetField("_name", BindingFlags.NonPublic | BindingFlags.Instance);
            __lobbyId = typeof(NetTransportSteam.FriendInfo).GetField("_lobbyId", BindingFlags.NonPublic | BindingFlags.Instance);


            Patcher2.MethodPatch(typeof(NetTransportSteam), "UpdateUsersLobbyData", new[] { typeof(int) }, typeof(Patcher_NetTransportSteam), "UpdateUsersLobbyData", new[] { typeof(NetTransportSteam), typeof(int) });
            Patcher2.MethodPatch(typeof(NetTransportSteam), "UpdateOptionsLobbyData", null, typeof(Patcher_NetTransportSteam), "UpdateOptionsLobbyData", new[] { typeof(NetTransportSteam) });
            Patcher2.MethodPatch(typeof(NetTransportSteam), "OnLobbyCreated", new[] { typeof(LobbyCreated_t) }, typeof(Patcher_NetTransportSteam), "OnLobbyCreated", new[] { typeof(NetTransportSteam), typeof(LobbyCreated_t) });
            Patcher2.MethodPatch(typeof(NetTransportSteam), "ListLobbies", new[] { typeof(Action<List<ILobbyEntry>>) }, typeof(Patcher_NetTransportSteam), "ListLobbies", new[] { typeof(NetTransportSteam), typeof(Action<List<ILobbyEntry>>) });
            Patcher2.MethodPatch(typeof(NetTransportSteam), "OnLobbyList", new[] { typeof(LobbyMatchList_t), typeof(bool) }, typeof(Patcher_NetTransportSteam), "OnLobbyList", new[] { typeof(NetTransportSteam), typeof(LobbyMatchList_t), typeof(bool) });
            HostNetworkScheduling.Install();
            OriginalSteamReceive.Install();
            Patcher2.MethodPatch(typeof(NetTransportSteam), "StartThread", null, typeof(Patcher_NetTransportSteam), "StartThread", new[] { typeof(NetTransportSteam) });
            Patcher2.MethodPatch(typeof(NetTransportSteam), "StopThread", null, typeof(Patcher_NetTransportSteam), "StopThread", null);
            Patcher2.MethodPatch(typeof(NetTransportSteam), "OnUpdate", null, typeof(Patcher_NetTransportSteam), "OnUpdate", null);
            Patcher2.MethodPatch(typeof(NetTransportSteam), "ReadPackets", new[] { typeof(bool) }, typeof(Patcher_NetTransportSteam), "ReadPackets", new[] { typeof(NetTransportSteam), typeof(bool) });
            Patcher2.MethodPatch(typeof(NetTransportSteam), "OnSessionConnectFail", new[] { typeof(P2PSessionConnectFail_t) }, typeof(Patcher_NetTransportSteam), "OnSessionConnectFail", new[] { typeof(NetTransportSteam), typeof(P2PSessionConnectFail_t) });
        }



        internal static volatile bool Quitting;

        [Obfuscation(Exclude = true)]
        private void OnApplicationQuit()
        {
            // A direct game exit can skip NetGame.DestroyEverything. Stop before
            // SteamManager.OnDestroy tears down the native Steam interfaces.
            Quitting = true;
            OriginalSteamReceive.StopAll();
            foreach (var transport in new List<NetTransportSteam>(NetworkReceiveWorker.Active.Keys))
                StopThread(transport);
            HostNetworkScheduling.StopAll();
        }

        public static void StartThread(NetTransportSteam instance)
        {
            if (Quitting) return;
            StopThread(instance);
            if (PlayerPrefs.GetInt("yxmodUseCustomSteamReceive", 1) == 0)
            {
                OriginalSteamReceive.Start(instance);
                return;
            }
            // HostGame/JoinGame already select the user's original thread setting.
            // Do not force it off. All Unity callbacks still run in OnUpdate.
            if (NetGame.instance.multithreading)
                NetworkReceiveWorker.Active.Add(instance, new NetworkReceiveWorker(instance));
        }

        public static void StopThread(NetTransportSteam instance)
        {
            HostNetworkScheduling.StopAll();
            OriginalSteamReceive.Stop(instance);
            NetworkReceiveWorker worker;
            if (NetworkReceiveWorker.Active.TryGetValue(instance, out worker))
            {
                worker.Dispose();
                NetworkReceiveWorker.Active.Remove(instance);
            }
            lock (multipartStates)
            {
                Dictionary<MultipartKey, MultipartState> states;
                if (multipartStates.TryGetValue(instance, out states))
                {
                    foreach (var state in states.Values) ReleaseMultipartState(state);
                    multipartStates.Remove(instance);
                }
            }
        }

        public static void OnUpdate(NetTransportSteam instance)
        {
            if (Quitting) return;
            if (OriginalSteamReceive.IsActive(instance))
            {
                if (!NetGame.isNetStarting && !NetGame.isNetStarted)
                { StopThread(instance); return; }
                OriginalSteamReceive.Update(instance);
                HostNetworkScheduling.ReportFailures();
                NetworkSyncDiagnostics.Tick(instance);
                return;
            }
            NetworkReceiveWorker worker;
            if (NetworkReceiveWorker.Active.TryGetValue(instance, out worker))
            {
                if (!NetGame.isNetStarting && !NetGame.isNetStarted)
                { StopThread(instance); return; }
                worker.Pump();
                // A packet can leave the room while Pump is dispatching it.
                if (!NetGame.isNetStarting && !NetGame.isNetStarted)
                { StopThread(instance); return; }
                if (worker.Failure != null || !worker.IsAlive)
                {
                    if (worker.Failure != null) Debug.LogError("[YxMod] 后台收包失败，恢复主线程收包：" + worker.Failure);
                    else Debug.LogWarning("[YxMod] 后台收包线程已结束，恢复主线程收包");
                    StopThread(instance);
                    NetGame.instance.multithreading = false;
                    ReadPackets(instance, false);
                }
                else NetGame.instance.Flush();
            }
            else ReadPackets(instance, false);
            HostNetworkScheduling.ReportFailures();
            NetworkSyncDiagnostics.Tick(instance);
        }

        public static void ListLobbies(NetTransportSteam instance, Action<List<ILobbyEntry>> onListLobbies)
        {
            if (instance == null)
            {
                onListLobbies?.Invoke(new List<ILobbyEntry>());
                return;
            }

            _onListLobbies.SetValue(instance, onListLobbies);
            if (!UI_SheZhi.duolunsousuofangjian)
            {
                lobbySearchStates.Remove(instance);
                SteamAPICall_t apiCall = SteamMatchmaking.RequestLobbyList();
                if (apiCall == SteamAPICall_t.Invalid)
                {
                    onListLobbies?.Invoke(new List<ILobbyEntry>());
                    _onListLobbies.SetValue(instance, null);
                    return;
                }

                SetLobbyListCallResult(instance, apiCall);
                return;
            }

            lobbySearchStates[instance] = new LobbySearchState();
            RequestLobbyListWithCurrentStrategy(instance);
        }

        private static void RequestLobbyListWithCurrentStrategy(NetTransportSteam instance)
        {
            if (instance == null)
            {
                return;
            }

            if (!lobbySearchStates.TryGetValue(instance, out LobbySearchState state))
            {
                state = new LobbySearchState();
                lobbySearchStates[instance] = state;
            }

            ApplyLobbySearchStrategy(state.attempt);
            SteamAPICall_t apiCall = SteamMatchmaking.RequestLobbyList();
            if (apiCall == SteamAPICall_t.Invalid)
            {
                Debug.LogWarning("[YxMod] 大厅搜索请求失败，尝试下一轮策略: " + GetLobbySearchStrategyName(state.attempt));
                if (TryAdvanceLobbySearch(instance, state))
                {
                    return;
                }

                FinishLobbySearch(instance, state);
                return;
            }

            SetLobbyListCallResult(instance, apiCall);
        }

        private static void ApplyLobbySearchStrategy(int attempt)
        {
            AddBaseLobbySearchFilters();
            switch (attempt)
            {
                case 0:
                    break;
                case 1:
                    SteamMatchmaking.AddRequestLobbyListStringFilter("io", "0", ELobbyComparison.k_ELobbyComparisonEqual);
                    break;
                case 2:
                    SteamMatchmaking.AddRequestLobbyListStringFilter("io", "1", ELobbyComparison.k_ELobbyComparisonEqual);
                    break;
                case 3:
                    SteamMatchmaking.AddRequestLobbyListNumericalFilter("cp", 0, ELobbyComparison.k_ELobbyComparisonEqual);
                    break;
                case 4:
                    SteamMatchmaking.AddRequestLobbyListNumericalFilter("cp", 2, ELobbyComparison.k_ELobbyComparisonEqual);
                    break;
                case 5:
                    SteamMatchmaking.AddRequestLobbyListNumericalFilter("cp", 3, ELobbyComparison.k_ELobbyComparisonEqual);
                    break;
                case 6:
                    SteamMatchmaking.AddRequestLobbyListNumericalFilter("cp", 3, ELobbyComparison.k_ELobbyComparisonGreaterThan);
                    break;
                case 7:
                    SteamMatchmaking.AddRequestLobbyListNumericalFilter("mp", 3, ELobbyComparison.k_ELobbyComparisonEqual);
                    break;
                case 8:
                    SteamMatchmaking.AddRequestLobbyListNumericalFilter("mp", 4, ELobbyComparison.k_ELobbyComparisonEqual);
                    break;
                case 9:
                    SteamMatchmaking.AddRequestLobbyListNumericalFilter("mp", 5, ELobbyComparison.k_ELobbyComparisonEqual);
                    break;
                case 10:
                    SteamMatchmaking.AddRequestLobbyListNumericalFilter("fl", 4, ELobbyComparison.k_ELobbyComparisonEqual);
                    break;
                case 11:
                    SteamMatchmaking.AddRequestLobbyListNumericalFilter("fl", 1, ELobbyComparison.k_ELobbyComparisonEqual);
                    break;
                case 12:
                    SteamMatchmaking.AddRequestLobbyListNumericalFilter("fl", 13, ELobbyComparison.k_ELobbyComparisonEqual);
                    break;
                case 13:
                    SteamMatchmaking.AddRequestLobbyListNumericalFilter("fl", 5, ELobbyComparison.k_ELobbyComparisonEqual);
                    break;
                case 14:
                    SteamMatchmaking.AddRequestLobbyListNumericalFilter("fl", 9, ELobbyComparison.k_ELobbyComparisonEqual);
                    break;
                case 15:
                    SteamMatchmaking.AddRequestLobbyListNumericalFilter("lt", 1, ELobbyComparison.k_ELobbyComparisonEqual);
                    break;
                case 16:
                    SteamMatchmaking.AddRequestLobbyListNumericalFilter("lt", 2, ELobbyComparison.k_ELobbyComparisonEqual);
                    break;
                default:
                    break;
            }
            SteamMatchmaking.AddRequestLobbyListResultCountFilter(50);
        }

        private static void AddBaseLobbySearchFilters()
        {
            SteamMatchmaking.AddRequestLobbyListDistanceFilter(ELobbyDistanceFilter.k_ELobbyDistanceFilterWorldwide);
            AddNetcodeLobbyFilter();
        }

        private static string GetLobbySearchStrategyName(int attempt)
        {
            switch (attempt)
            {
                case 0:
                    return "全部";
                case 1:
                    return "公开房(io=0)";
                case 2:
                    return "私密房(io=1)";
                case 3:
                    return "当前人数cp=0";
                case 4:
                    return "当前人数cp=2";
                case 5:
                    return "当前人数cp=3";
                case 6:
                    return "当前人数cp>3";
                case 7:
                    return "最大人数mp=3";
                case 8:
                    return "最大人数mp=4";
                case 9:
                    return "最大人数mp=5";
                case 10:
                    return "房间选项fl=4";
                case 11:
                    return "房间选项fl=1";
                case 12:
                    return "房间选项fl=13";
                case 13:
                    return "房间选项fl=5";
                case 14:
                    return "房间选项fl=9";
                case 15:
                    return "地图来源lt=1";
                case 16:
                    return "地图来源lt=2";
                default:
                    return "未知";
            }
        }

        private static void AddNetcodeLobbyFilter()
        {
            SteamMatchmaking.AddRequestLobbyListStringFilter("net", VersionDisplay.netCode.ToString(), ELobbyComparison.k_ELobbyComparisonEqual);
        }

        private static void SetLobbyListCallResult(NetTransportSteam instance, SteamAPICall_t apiCall)
        {
            object callResult = _mLobbyList?.GetValue(instance);
            if (callResult == null)
            {
                Debug.LogWarning("[YxMod] 多轮大厅搜索无法绑定 m_LobbyList 回调，结束本轮搜索");
                FinishLobbySearch(instance, lobbySearchStates.TryGetValue(instance, out LobbySearchState state) ? state : new LobbySearchState());
                return;
            }

            try
            {
                ((CallResult<LobbyMatchList_t>)callResult).Set(apiCall, delegate (LobbyMatchList_t param, bool bIOFailure)
                {
                    OnLobbyList(instance, param, bIOFailure);
                });
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[YxMod] 多轮大厅搜索绑定回调失败: " + ex.Message);
                FinishLobbySearch(instance, lobbySearchStates.TryGetValue(instance, out LobbySearchState state) ? state : new LobbySearchState());
            }
        }

        private static bool TryAdvanceLobbySearch(NetTransportSteam instance, LobbySearchState state)
        {
            state.attempt++;
            if (state.attempt >= LobbySearchStrategyCount)
            {
                return false;
            }

            RequestLobbyListWithCurrentStrategy(instance);
            return true;
        }

        public static void ReadPackets(NetTransportSteam instance, bool multithreaded)
        {
            // The original worker sleeps before reading and checks its kill flag afterwards.
            if (Quitting || (multithreaded && !NetGame.isNetStarting && !NetGame.isNetStarted)) return;
            if (OriginalSteamReceive.IsActive(instance))
            {
                OriginalSteamReceive.Read(instance, multithreaded);
                return;
            }
            for (int channel = 0; channel < 2; channel++)
            {
                uint packetSize;
                while (!Quitting && (NetGame.isNetStarting || NetGame.isNetStarted)
                    && SteamNetworking.IsP2PPacketAvailable(out packetSize, channel))
                {
                    int tier = NetStream.CalculateTierForSize((int)packetSize);
                    byte[] buffer = NetStream.AllocateBuffer(tier);
                    uint bytes;
                    CSteamID remote;
                    bool received;
                    try { received = SteamNetworking.ReadP2PPacket(buffer, packetSize, out bytes, out remote, channel); }
                    catch { NetStream.ReleaseBuffer(tier, buffer); throw; }
                    if (!received)
                    { NetStream.ReleaseBuffer(tier, buffer); continue; }
                    try { ProcessPacket(instance, remote, buffer, tier, (int)bytes, channel, multithreaded); }
                    catch (Exception error)
                    {
                        if (multithreaded) throw;
                        Debug.LogError("[YxMod] NetTransportSteam.ReadPackets 已隔离坏包: " + error);
                    }
                }
            }
            if (!multithreaded) NetGame.instance.Flush();
        }

        [Obfuscation(Exclude = true, Feature = "renaming,hidemethods")]
        internal static void ProcessPacket(NetTransportSteam instance, CSteamID remote, byte[] buffer, int tier, int bytes, int channel, bool background)
        {
            byte[] payload = buffer;
            int payloadTier = tier, payloadBytes = bytes;
            try
            {
                if (bytes == 0) return;
                bool oversized = channel == 1 && bytes > NetStream.CalculateSizeForTier(0);
                if (oversized && background)
                {
                    // Rate limits, chat and kicks access game objects, so defer the raw packet.
                    NetworkReceiveWorker.Current.Enqueue(remote, buffer, tier, bytes, channel, true);
                    buffer = payload = null; return;
                }
                if (oversized && HandleIncomingBigPacket(remote, (uint)bytes)) return;
                if (buffer[0] == 0)
                {
                    lock (multipartStates)
                        if (!TryReadMultipart(instance, remote, channel, buffer, tier, (uint)bytes, out payload, out payloadTier, out payloadBytes)) return;
                }
                if (background)
                {
                    NetworkReceiveWorker.Current.Enqueue(remote, payload, payloadTier, payloadBytes, channel, false);
                    if (payload == buffer) buffer = null;
                    payload = null;
                }
                else NetGame.instance.OnData(remote, payload, payloadTier, payloadBytes);
            }
            finally
            {
                if (payload != null && payload != buffer) NetStream.ReleaseBuffer(payloadTier, payload);
                if (buffer != null) NetStream.ReleaseBuffer(tier, buffer);
            }
        }

        private static bool HandleIncomingBigPacket(CSteamID steamIDRemote, uint bytesRead)
        {
            if (!UI_SheZhi.bigPacketGuardEnabled || !NetGame.isServer || NetGame.instance == null)
            {
                return false;
            }

            ulong steamId = steamIDRemote.m_SteamID;
            NetHost sender = FindClientBySteamId(steamIDRemote);
            string playerName = sender != null && !string.IsNullOrEmpty(sender.name)
                ? sender.name
                : steamId.ToString();

            float now = Time.unscaledTime;
            if (!bigPacketStates.TryGetValue(steamId, out BigPacketState state) || now - state.windowStart > BigPacketWindowSeconds)
            {
                state = new BigPacketState
                {
                    windowStart = now,
                    count = 0
                };
                bigPacketStates[steamId] = state;
            }

            state.count++;
            Debug.LogWarning($"[YxMod] 拦截超大不可靠包: {playerName} ({steamId}), {bytesRead} bytes, {state.count}/{BigPacketKickLimit}");
            Chat.TiShi($"检测到 {playerName} 发送超大包（{bytesRead} 字节） {state.count}/{BigPacketKickLimit}", TiShiMsgId.XiTongTiShi);

            if (state.count >= BigPacketKickLimit && sender != null && !sender.isLocal)
            {
                Chat.TiShi($"玩家 {playerName} 连续发送超大包，已自动踢出", TiShiMsgId.XiTongTiShi);
                ForceKickAndAllowRejoin(sender, steamIDRemote);
                bigPacketStates.Remove(steamId);
            }

            return true;
        }

        private static void ForceKickAndAllowRejoin(NetHost sender, CSteamID steamID)
        {
            Human targetHuman = null;
            for (int i = 0; i < sender.players.Count; i++)
            {
                NetPlayer player = sender.players[i];
                if (player != null && player.human != null)
                {
                    targetHuman = player.human;
                    break;
                }
            }

            if (targetHuman != null)
            {
                UI_WanJia.TiChuFangJian(targetHuman, false);
            }
            else
            {
                NetGame.instance.Kick(sender);
                if (sender.connection != null)
                {
                    NetGame.instance.OnDisconnect(sender.connection, false);
                }
            }

            if (NetGame.kickedUsers == null)
            {
                return;
            }

            for (int i = NetGame.kickedUsers.Count - 1; i >= 0; i--)
            {
                object kickedUser = NetGame.kickedUsers[i];
                if ((kickedUser is CSteamID kickedSteamID && kickedSteamID == steamID) ||
                    (kickedUser != null && kickedUser.ToString() == steamID.m_SteamID.ToString()))
                {
                    NetGame.kickedUsers.RemoveAt(i);
                }
            }
        }

        private static NetHost FindClientBySteamId(CSteamID steamID)
        {
            if (NetGame.instance == null || NetGame.instance.allclients == null)
            {
                return null;
            }

            for (int i = 0; i < NetGame.instance.allclients.Count; i++)
            {
                NetHost client = NetGame.instance.allclients[i];
                if (client != null && client.connection is CSteamID clientSteamId && clientSteamId == steamID)
                {
                    return client;
                }
            }

            return null;
        }

        private static bool TryReadMultipart(
            NetTransportSteam instance,
            CSteamID steamIDRemote,
            int channel,
            byte[] packet,
            int packetTier,
            uint bytesRead,
            out byte[] payload,
            out int payloadTier,
            out int payloadBytes)
        {
            payload = null;
            payloadTier = 0;
            payloadBytes = 0;

            if (bytesRead < 4)
            {
                DropMultipart(instance, steamIDRemote, channel);
                return false;
            }

            int remaining = packet[1] * 256 * 256 + packet[2] * 256 + packet[3];
            MultipartKey key = new MultipartKey { steamId = steamIDRemote.m_SteamID, channel = channel };
            Dictionary<MultipartKey, MultipartState> states = GetMultipartStates(instance);

            MultipartState state;
            if (!states.TryGetValue(key, out state) || remaining >= state.lastRemaining)
            {
                if (state != null)
                {
                    ReleaseMultipartState(state);
                }

                int chunkSize = NetStream.CalculateSizeForTier(0) - 4;
                int expectedSize = (remaining + 1) * chunkSize;
                int stateTier = NetStream.CalculateTierForSize(expectedSize);
                state = new MultipartState
                {
                    buffer = NetStream.AllocateBuffer(stateTier),
                    bufferTier = stateTier,
                    offset = 0,
                    lastRemaining = remaining + 1
                };
                states[key] = state;
            }

            uint chunkBytes = bytesRead - 4;
            if (state.offset + chunkBytes > state.buffer.Length)
            {
                DropMultipart(instance, steamIDRemote, channel);
                Debug.LogWarning("[YxMod] 丢弃异常 Steam 大包分片，来源=" + steamIDRemote + " channel=" + channel);
                return false;
            }

            Array.Copy(packet, 4L, state.buffer, state.offset, chunkBytes);
            state.offset += chunkBytes;
            state.lastRemaining = remaining;

            if (remaining != 0)
            {
                return false;
            }

            payload = state.buffer;
            payloadTier = state.bufferTier;
            payloadBytes = (int)state.offset;
            states.Remove(key);
            return true;
        }

        private static Dictionary<MultipartKey, MultipartState> GetMultipartStates(NetTransportSteam instance)
        {
            Dictionary<MultipartKey, MultipartState> states;
            if (!multipartStates.TryGetValue(instance, out states))
            {
                states = new Dictionary<MultipartKey, MultipartState>();
                multipartStates[instance] = states;
            }
            return states;
        }

        private static void DropMultipart(NetTransportSteam instance, CSteamID steamIDRemote, int channel)
        {
            Dictionary<MultipartKey, MultipartState> states;
            if (!multipartStates.TryGetValue(instance, out states))
            {
                return;
            }

            MultipartKey key = new MultipartKey { steamId = steamIDRemote.m_SteamID, channel = channel };
            MultipartState state;
            if (states.TryGetValue(key, out state))
            {
                ReleaseMultipartState(state);
                states.Remove(key);
            }
        }

        private static void ReleaseMultipartState(MultipartState state)
        {
            if (state?.buffer != null)
            {
                NetStream.ReleaseBuffer(state.bufferTier, state.buffer);
                state.buffer = null;
            }
        }

        private static bool IsNonHostClientSession(NetTransportSteam instance, CSteamID remote)
        {
            if (!NetGame.isClient || NetGame.isServer) return false;
            // 大厅所有者可能已转移；游戏实际连接的房主优先，避免吞掉真正的房主断线。
            if (NetGame.instance?.server?.connection is CSteamID connectedHost && connectedHost.IsValid())
                return connectedHost.m_SteamID != remote.m_SteamID;
            CSteamID host = SteamMatchmaking.GetLobbyOwner(instance.lobbyID);
            return host.IsValid() && host.m_SteamID != remote.m_SteamID;
        }

        public static void OnSessionConnectFail(NetTransportSteam instance, P2PSessionConnectFail_t param)
        {
            if (IsNonHostClientSession(instance, param.m_steamIDRemote)) return;
            Debug.LogError("OnSessionConnectFail ( " + param.m_steamIDRemote + " ) " + (EP2PSessionError)param.m_eP2PSessionError);
            if (SteamNetworking.GetP2PSessionState(param.m_steamIDRemote, out var pConnectionState))
            {
                Debug.LogError("OnSessionConnectFail details : ");
                Debug.LogError(" *     m_bConnectionActive : " + pConnectionState.m_bConnectionActive);
                Debug.LogError(" *           m_bConnecting : " + pConnectionState.m_bConnecting);
                Debug.LogError(" *           m_bUsingRelay : " + pConnectionState.m_bUsingRelay);
                Debug.LogError(" *   m_nBytesQueuedForSend : " + pConnectionState.m_nBytesQueuedForSend);
                Debug.LogError(" * m_nPacketsQueuedForSend : " + pConnectionState.m_nPacketsQueuedForSend);
                Debug.LogError(" *             m_nRemoteIP : " + pConnectionState.m_nRemoteIP);
                Debug.LogError(" *           m_nRemotePort : " + pConnectionState.m_nRemotePort);
            }
            else
            {
                Debug.LogError("OnSessionConnectFail details : FAILED TO GET CONNECTION STATE ");
            }

            if (NetGame.isClient)
            {
                App.instance.OnLostConnection();
                return;
            }

            if (NetGame.isServer)
            {
                DropMultipart(instance, param.m_steamIDRemote, 0);
                DropMultipart(instance, param.m_steamIDRemote, 1);
            }
        }

        public static void OnLobbyList(NetTransportSteam instance, LobbyMatchList_t param, bool bIOFailure)
        {
            //Debug.Log("123");

            //NetTransportSteam instance = FindObjectOfType<NetTransportSteam>();
            var onListLobbies = (Action<List<ILobbyEntry>>)_onListLobbies.GetValue(instance);


            if (onListLobbies == null)
            {
                return;
            }

            if (lobbySearchStates.TryGetValue(instance, out LobbySearchState searchState))
            {
                int beforeCount = searchState.lobbies.Count;
                CollectLobbySearchResult(searchState, param);
                int addedCount = searchState.lobbies.Count - beforeCount;
                Debug.Log($"[YxMod] 大厅搜索第 {searchState.attempt + 1}/{LobbySearchStrategyCount} 轮({GetLobbySearchStrategyName(searchState.attempt)}) 返回 {param.m_nLobbiesMatching} 个，新增 {addedCount} 个，累计 {searchState.lobbies.Count} 个可用大厅");
                if (TryAdvanceLobbySearch(instance, searchState))
                {
                    return;
                }

                FinishLobbySearch(instance, searchState);
                return;
            }

            //好友房
            List<ILobbyEntry> haoyoulist = new List<ILobbyEntry>();
            if (UI_SheZhi.danyexianshi)
            {
                //this.onListLobbies = null;
                CGameID cGameID = new CGameID(SteamUtils.GetAppID());

                int friendCount = SteamFriends.GetFriendCount(EFriendFlags.k_EFriendFlagAll);
                for (int i = 0; i < friendCount; i++)
                {
                    CSteamID friendByIndex = SteamFriends.GetFriendByIndex(i, EFriendFlags.k_EFriendFlagAll);
                    if (SteamFriends.GetFriendGamePlayed(friendByIndex, out var pFriendGameInfo) && !(pFriendGameInfo.m_gameID != cGameID) && pFriendGameInfo.m_steamIDLobby.IsValid())
                    {
                        NetTransportSteam.FriendInfo friendInfo = new FriendInfo();
                        friendInfo.steamId = friendByIndex;

                        var _lobbyId = (CSteamID)__lobbyId.GetValue(friendInfo);
                        _lobbyId = pFriendGameInfo.m_steamIDLobby;
                        __lobbyId.SetValue(friendInfo, _lobbyId);
                        //friendInfo._lobbyId = pFriendGameInfo.m_steamIDLobby;


                        var _name = (string)__name.GetValue(friendInfo);
                        _name = (UI_SheZhi.haoyoufangjian ? "@" : "") + SteamFriends.GetFriendPersonaName(friendByIndex);
                        __name.SetValue(friendInfo, _name);
                        //friendInfo._name = (haoyoufangjian ? "@" : "") + SteamFriends.GetFriendPersonaName(friendByIndex);
                        FriendInfo friend = friendInfo;
                        SteamMatchmaking.RequestLobbyData(pFriendGameInfo.m_steamIDLobby);
                        GetNewLobbyData(pFriendGameInfo.m_steamIDLobby, ref friend);
                        //if (!friend.inviteOnly)
                        //{
                        haoyoulist.Add(friend);
                        //}
                    }
                }
                if (UI_SheZhi.dangqianrenshupaixu)
                {
                    // 对yxmodlist进行排序
                    //haoyoulist.Sort((x, y) => ((FriendInfo)y).playersCurrent.CompareTo(((FriendInfo)x).playersCurrent));
                    // 手动实现降序排序
                    for (int i = 0; i < haoyoulist.Count - 1; i++)
                    {
                        for (int j = 0; j < haoyoulist.Count - i - 1; j++)
                        {
                            FriendInfo current = (FriendInfo)haoyoulist[j];
                            FriendInfo next = (FriendInfo)haoyoulist[j + 1];

                            if (current.playersCurrent < next.playersCurrent)
                            {
                                // 交换元素
                                var temp = haoyoulist[j];
                                haoyoulist[j] = haoyoulist[j + 1];
                                haoyoulist[j + 1] = temp;
                            }
                        }
                    }
                }


                //onListLobbies(list);
                //好友房
            }

            List<ILobbyEntry> list = new List<ILobbyEntry>();
            List<ILobbyEntry> similist = new List<ILobbyEntry>();///增加私密房间列表
            List<ILobbyEntry> yxmodlist = new List<ILobbyEntry>();///
            for (int i = 0; i < param.m_nLobbiesMatching; i++)
            {
                CSteamID lobbyByIndex = SteamMatchmaking.GetLobbyByIndex(i);
                uint result = 0u;
                uint.TryParse(SteamMatchmaking.GetLobbyData(lobbyByIndex, "net"), out result);
                uint result2 = 0u;
                uint.TryParse(SteamMatchmaking.GetLobbyData(lobbyByIndex, "io"), out result2);
                if (result == VersionDisplay.netCode)
                {
                    CSteamID lobbyOwner = SteamMatchmaking.GetLobbyOwner(lobbyByIndex);
                    string lobbyData = SteamMatchmaking.GetLobbyData(lobbyByIndex, "name");
                    string lobbyData2 = SteamMatchmaking.GetLobbyData(lobbyByIndex, "version");
                    string lobbyData3 = SteamMatchmaking.GetLobbyData(lobbyByIndex, "cp");
                    FriendInfo friendInfo = new FriendInfo();
                    friendInfo.steamId = lobbyOwner;

                    //friendInfo._lobbyId = lobbyByIndex;
                    //friendInfo._name = (UI_SheZhi.simifangjian ? (result2 == 1 ? "*" : "") : "") + lobbyData; ////修改
                    //friendInfo._name = lobbyData;
                    var _lobbyId = (CSteamID)__lobbyId.GetValue(friendInfo);
                    _lobbyId = lobbyByIndex;
                    __lobbyId.SetValue(friendInfo, _lobbyId);

                    var _name = (string)__name.GetValue(friendInfo);
                    _name = (UI_SheZhi.simifangjian ? (result2 == 1 ? "*" : "") : "") + lobbyData; ////修改
                    __name.SetValue(friendInfo, _name);

                    friendInfo.inviteOnly = result2 == 1;
                    friendInfo.version = lobbyData2;
                    friendInfo.netcode = result;
                    FriendInfo friend = friendInfo;
                    GetNewLobbyData(lobbyByIndex, ref friend);


                    //var _lobbyId = (CSteamID)__lobbyId.GetValue(friend);
                    var name = (string)__name.GetValue(friend);

                    if (name.StartsWith("★") || name.StartsWith("*★"))
                    {
                        yxmodlist.Add(friend);
                    }

                    else if (!friend.inviteOnly) ////正常房间
                    {
                        list.Add(friend);
                    }
                    else if (friend.inviteOnly)////仅限邀请房间
                    {
                        similist.Add(friend);
                    }
                }
            }
            if (UI_SheZhi.dangqianrenshupaixu)
            {
                // 对yxmodlist进行排序
                //yxmodlist.Sort((x, y) => ((FriendInfo)y).playersCurrent.CompareTo(((FriendInfo)x).playersCurrent));
                for (int i = 0; i < yxmodlist.Count - 1; i++)
                {
                    for (int j = 0; j < yxmodlist.Count - i - 1; j++)
                    {
                        FriendInfo current = (FriendInfo)yxmodlist[j];
                        FriendInfo next = (FriendInfo)yxmodlist[j + 1];

                        if (current.playersCurrent < next.playersCurrent)
                        {
                            // 交换元素
                            var temp = yxmodlist[j];
                            yxmodlist[j] = yxmodlist[j + 1];
                            yxmodlist[j + 1] = temp;
                        }
                    }
                }
                // 对list进行排序
                //list.Sort((x, y) => ((FriendInfo)y).playersCurrent.CompareTo(((FriendInfo)x).playersCurrent));
                for (int i = 0; i < list.Count - 1; i++)
                {
                    for (int j = 0; j < list.Count - i - 1; j++)
                    {
                        FriendInfo current = (FriendInfo)list[j];
                        FriendInfo next = (FriendInfo)list[j + 1];

                        if (current.playersCurrent < next.playersCurrent)
                        {
                            // 交换元素
                            var temp = list[j];
                            list[j] = list[j + 1];
                            list[j + 1] = temp;
                        }
                    }
                }
                // 对similist进行排序
                //similist.Sort((x, y) => ((FriendInfo)y).playersCurrent.CompareTo(((FriendInfo)x).playersCurrent));
                for (int i = 0; i < similist.Count - 1; i++)
                {
                    for (int j = 0; j < similist.Count - i - 1; j++)
                    {
                        FriendInfo current = (FriendInfo)similist[j];
                        FriendInfo next = (FriendInfo)similist[j + 1];

                        if (current.playersCurrent < next.playersCurrent)
                        {
                            // 交换元素
                            var temp = similist[j];
                            similist[j] = similist[j + 1];
                            similist[j + 1] = temp;
                        }
                    }
                }
            }

            List<ILobbyEntry> combinedList = new List<ILobbyEntry>();
            //yxmodlist = yxmodlist.OrderByDescending(friend => friend.playersCurrent).ToList();
            combinedList.AddRange(yxmodlist); // 添加yxmodlist中的所有元素到combinedList
            if (UI_SheZhi.danyexianshi)
            {
                combinedList.AddRange(haoyoulist); // 添加yxmodlist中的所有元素到combinedList
            }

            combinedList.AddRange(list);      // 添加list中的所有元素到combinedList
            if (UI_SheZhi.simifangjian)
            {
                combinedList.AddRange(similist); // 添加similist中的所有元素到combinedList
            }


            onListLobbies(combinedList);
            onListLobbies = null;
        }

        private static void CollectLobbySearchResult(LobbySearchState state, LobbyMatchList_t param)
        {
            if (state == null)
            {
                return;
            }

            for (int i = 0; i < param.m_nLobbiesMatching; i++)
            {
                CSteamID lobbyByIndex = SteamMatchmaking.GetLobbyByIndex(i);
                if (!TryCreateLobbyEntry(lobbyByIndex, out FriendInfo friend))
                {
                    continue;
                }

                ulong lobbyId = lobbyByIndex.m_SteamID;
                if (!state.lobbies.ContainsKey(lobbyId))
                {
                    state.lobbies.Add(lobbyId, friend);
                }
            }
        }

        private static bool TryCreateLobbyEntry(CSteamID lobbyByIndex, out FriendInfo friend)
        {
            friend = null;
            uint netcode = 0u;
            uint.TryParse(SteamMatchmaking.GetLobbyData(lobbyByIndex, "net"), out netcode);
            if (netcode != VersionDisplay.netCode)
            {
                return false;
            }

            uint inviteOnly = 0u;
            uint.TryParse(SteamMatchmaking.GetLobbyData(lobbyByIndex, "io"), out inviteOnly);
            CSteamID lobbyOwner = SteamMatchmaking.GetLobbyOwner(lobbyByIndex);
            string lobbyName = SteamMatchmaking.GetLobbyData(lobbyByIndex, "name");
            string version = SteamMatchmaking.GetLobbyData(lobbyByIndex, "version");

            FriendInfo friendInfo = new FriendInfo();
            friendInfo.steamId = lobbyOwner;
            __lobbyId.SetValue(friendInfo, lobbyByIndex);
            __name.SetValue(friendInfo, (UI_SheZhi.simifangjian ? (inviteOnly == 1 ? "*" : "") : "") + lobbyName);
            friendInfo.inviteOnly = inviteOnly == 1;
            friendInfo.version = version;
            friendInfo.netcode = netcode;
            friend = friendInfo;
            GetNewLobbyData(lobbyByIndex, ref friend);
            return true;
        }

        private static void FinishLobbySearch(NetTransportSteam instance, LobbySearchState state)
        {
            var onListLobbies = (Action<List<ILobbyEntry>>)_onListLobbies.GetValue(instance);
            if (onListLobbies == null)
            {
                lobbySearchStates.Remove(instance);
                return;
            }

            List<FriendInfo> yxmodlist = new List<FriendInfo>();
            List<FriendInfo> list = new List<FriendInfo>();
            List<FriendInfo> similist = new List<FriendInfo>();
            foreach (FriendInfo friend in state.lobbies.Values)
            {
                string name = (string)__name.GetValue(friend);
                if (name.StartsWith("★") || name.StartsWith("*★"))
                {
                    yxmodlist.Add(friend);
                }
                else if (!friend.inviteOnly)
                {
                    list.Add(friend);
                }
                else
                {
                    similist.Add(friend);
                }
            }

            List<FriendInfo> haoyoulist = GetFriendLobbyEntries();
            if (UI_SheZhi.dangqianrenshupaixu)
            {
                SortByCurrentPlayersDesc(yxmodlist);
                SortByCurrentPlayersDesc(list);
                SortByCurrentPlayersDesc(similist);
                SortByCurrentPlayersDesc(haoyoulist);
            }

            List<ILobbyEntry> combinedList = new List<ILobbyEntry>();
            combinedList.AddRange(yxmodlist);
            if (UI_SheZhi.danyexianshi)
            {
                combinedList.AddRange(haoyoulist);
            }
            combinedList.AddRange(list);
            if (UI_SheZhi.simifangjian)
            {
                combinedList.AddRange(similist);
            }

            Debug.Log($"[YxMod] 多轮大厅搜索完成，累计 {state.lobbies.Count} 个，最终显示 {combinedList.Count} 个");
            onListLobbies(combinedList);
            _onListLobbies.SetValue(instance, null);
            lobbySearchStates.Remove(instance);
        }

        private static List<FriendInfo> GetFriendLobbyEntries()
        {
            List<FriendInfo> haoyoulist = new List<FriendInfo>();
            if (!UI_SheZhi.danyexianshi)
            {
                return haoyoulist;
            }

            CGameID cGameID = new CGameID(SteamUtils.GetAppID());
            int friendCount = SteamFriends.GetFriendCount(EFriendFlags.k_EFriendFlagAll);
            for (int i = 0; i < friendCount; i++)
            {
                CSteamID friendByIndex = SteamFriends.GetFriendByIndex(i, EFriendFlags.k_EFriendFlagAll);
                if (SteamFriends.GetFriendGamePlayed(friendByIndex, out var pFriendGameInfo) && !(pFriendGameInfo.m_gameID != cGameID) && pFriendGameInfo.m_steamIDLobby.IsValid())
                {
                    FriendInfo friendInfo = new FriendInfo();
                    friendInfo.steamId = friendByIndex;
                    __lobbyId.SetValue(friendInfo, pFriendGameInfo.m_steamIDLobby);
                    __name.SetValue(friendInfo, (UI_SheZhi.haoyoufangjian ? "@" : "") + SteamFriends.GetFriendPersonaName(friendByIndex));
                    FriendInfo friend = friendInfo;
                    SteamMatchmaking.RequestLobbyData(pFriendGameInfo.m_steamIDLobby);
                    GetNewLobbyData(pFriendGameInfo.m_steamIDLobby, ref friend);
                    haoyoulist.Add(friend);
                }
            }

            return haoyoulist;
        }

        private static void SortByCurrentPlayersDesc(List<FriendInfo> lobbies)
        {
            for (int i = 0; i < lobbies.Count - 1; i++)
            {
                for (int j = 0; j < lobbies.Count - i - 1; j++)
                {
                    if (lobbies[j].playersCurrent < lobbies[j + 1].playersCurrent)
                    {
                        FriendInfo temp = lobbies[j];
                        lobbies[j] = lobbies[j + 1];
                        lobbies[j + 1] = temp;
                    }
                }
            }
        }

        private static void GetNewLobbyData(CSteamID lobbyID, ref FriendInfo friend)
        {
            uint result = 0u;
            uint.TryParse(SteamMatchmaking.GetLobbyData(lobbyID, "mp"), out result);
            uint result2 = 0u;
            uint.TryParse(SteamMatchmaking.GetLobbyData(lobbyID, "cp"), out result2);
            ulong result3 = 0uL;
            ulong.TryParse(SteamMatchmaking.GetLobbyData(lobbyID, "li"), out result3);
            uint result4 = 0u;
            uint.TryParse(SteamMatchmaking.GetLobbyData(lobbyID, "io"), out result4);
            WorkshopItemSource workshopItemSource = WorkshopItemSource.BuiltIn;
            uint result5 = 0u;
            uint.TryParse(SteamMatchmaking.GetLobbyData(lobbyID, "lt"), out result5);
            workshopItemSource = (WorkshopItemSource)result5;
            uint result6 = 0u;
            uint.TryParse(SteamMatchmaking.GetLobbyData(lobbyID, "fl"), out result6);
            friend.playersMax = result;
            friend.playersCurrent = result2;
            friend.levelID = result3;
            friend.inviteOnly = result4 == 1;
            friend.levelType = workshopItemSource;
            friend.lobbyTitle = SteamMatchmaking.GetLobbyData(lobbyID, "ll");
            friend.flags = result6;
        }
        public static void OnLobbyCreated(NetTransportSteam instance, LobbyCreated_t param)
        {
            //NetTransportSteam instance = FindObjectOfType<NetTransportSteam>();
            var lobbyID = (CSteamID)_lobbyID.GetValue(instance);
            var startHostCallback = (OnStartHostDelegate)_startHostCallback.GetValue(instance);



            if (startHostCallback != null)
            {
                if (param.m_eResult == EResult.k_EResultOK)
                {
                    SavePreviousLobby(param.m_ulSteamIDLobby);
                    lobbyID = new CSteamID(param.m_ulSteamIDLobby);
                    _lobbyID.SetValue(instance, lobbyID);
                    //SteamMatchmaking.SetLobbyData(lobbyID, "name", SteamFriends.GetPersonaName());
                    SteamMatchmaking.SetLobbyData(lobbyID, "name", $"★{UI_SheZhi.fangming}");////修改房名
                    SteamMatchmaking.SetLobbyData(lobbyID, "ll", $"{UI_SheZhi.datingming}");
                    SteamMatchmaking.SetLobbyData(lobbyID, "version", VersionDisplay.fullVersion);
                    SteamMatchmaking.SetLobbyData(lobbyID, "net", VersionDisplay.netCode.ToString());
                    UpdateOptionsLobbyData(instance);
                    //SteamMatchmaking.SetLobbyData(lobbyID, "cp", "0");
                    SteamMatchmaking.SetLobbyData(lobbyID, "cp", $"{UI_SheZhi.xujiarishu}"); //UI_SheZhi.xujiarishu
                    SteamMatchmaking.SetLobbyData(lobbyID, "li", NetGame.instance.currentLevel.ToString());
                    CSteamID steamIDLobby = lobbyID;
                    uint currentLevelType = (uint)NetGame.instance.currentLevelType;
                    SteamMatchmaking.SetLobbyData(steamIDLobby, "lt", currentLevelType.ToString());
                    // SteamMatchmaking.SetLobbyData(lobbyID, "ll", NetGame.instance.lobbyTitle);
                    startHostCallback(null);
                    //_startHostCallback.Invoke(instance, null);
                    //_startHostCallback(instance,null);
                }
                else
                {
                    startHostCallback(param.m_eResult.ToString());

                }
                startHostCallback = null;
                _startHostCallback.SetValue(instance, null);
            }
        }

        private static void SavePreviousLobby(ulong lobbyID)
        {
            PlayerPrefs.SetString("LastLobby", lobbyID.ToString());
        }
        public static void UpdateUsersLobbyData(NetTransportSteam instance, int userCount)
        {
            //NetTransportSteam instance = (NetTransportSteam)NetGame.instance.transport;//FindObjectOfType<NetTransportSteam>();
            //NetTransportSteam instance = FindObjectOfType<NetTransportSteam>();
            var lobbyID = (CSteamID)_lobbyID.GetValue(instance);

            SteamMatchmaking.SetLobbyData(lobbyID, "cp", (UI_SheZhi.xujiarishu + userCount).ToString());//userCount.ToString()  ///虚假房间人数
            SteamMatchmaking.SetLobbyData(lobbyID, "name", $"★{UI_SheZhi.fangming}");///修改房名
            SteamMatchmaking.SetLobbyData(lobbyID, "ll", $"{UI_SheZhi.datingming}");
            SteamMatchmaking.SetLobbyData(lobbyID, "mp", (UI_SheZhi.xujiarishu + Options.lobbyMaxPlayers).ToString());///虚假最大人数
        }

        public static void UpdateOptionsLobbyData(NetTransportSteam instance)
        {
            //NetTransportSteam instance = FindObjectOfType<NetTransportSteam>();
            var lobbyID = (CSteamID)_lobbyID.GetValue(instance);

            int num = BuildLobbyFlagsFromOptions();
            if ((object)lobbyID != null && lobbyID.IsValid())
            {
                //SteamMatchmaking.SetLobbyData(lobbyID, "mp", Options.lobbyMaxPlayers.ToString());
                SteamMatchmaking.SetLobbyData(lobbyID, "mp", (UI_SheZhi.xujiarishu + Options.lobbyMaxPlayers).ToString());
                SteamMatchmaking.SetLobbyData(lobbyID, "fl", num.ToString());
                SteamMatchmaking.SetLobbyData(lobbyID, "io", Options.lobbyInviteOnly.ToString());
            }
        }
        private static int BuildLobbyFlagsFromOptions()
        {
            var lobbyStatus = (bool)_lobbyStatus.GetValue(NetGame.instance.transport);
            int num = 0;
            if (Options.lobbyLockLevel > 0)
            {
                num |= 2;
            }
            if (Options.lobbyJoinInProgress > 0)
            {
                num |= 1;
            }
            if (Options.lobbyInviteOnly > 0)
            {
                num |= 4;
            }
            if (lobbyStatus)
            {
                num |= 8;
            }
            return num;
        }
    }
}

