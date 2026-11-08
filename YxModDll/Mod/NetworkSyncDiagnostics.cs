using System.Collections.Generic;
using System.Reflection;
using Multiplayer;
using UnityEngine;

namespace YxModDll.Mod
{
    // Sample on the main thread once a second; log one stall/recovery pair per episode.
    // This observes state only. A missing delta baseline must never be applied as a full state.
    [Obfuscation(Exclude = true, Feature = "renaming,hidemethods", ApplyToMembers = true)]
    internal static class NetworkSyncDiagnostics
    {
        private const BindingFlags Fields = BindingFlags.Instance | BindingFlags.NonPublic;
        private static readonly FieldInfo Frames = typeof(NetScope).GetField("frames", Fields);
        private static readonly FieldInfo Started = typeof(NetScope).GetField("isStarted", Fields);
        private static readonly FieldInfo BaseFrame = typeof(NetScope).GetField("lastBaseFrame", Fields);
        private static NetGame observed;
        private static byte level;
        private static float nextSample, lastProgress;
        private static long lastFrames, reliableAtProgress, unreliableAtProgress;
        private static int lastScopes;
        private static bool sampled, reported;

        internal static void Tick(NetTransportSteam transport)
        {
            NetGame game = NetGame.instance;
            if (!NetGame.isClient || !NetGame.isNetStarted || game == null || App.state != AppSate.ClientPlayLevel)
            { observed = null; sampled = reported = false; nextSample = 0; return; }
            float now = Time.realtimeSinceStartup;
            if (observed != game || level != NetGame.currentLevelInstanceID)
            {
                observed = game; level = NetGame.currentLevelInstanceID;
                sampled = reported = false; nextSample = 0;
            }
            if (now < nextSample) return;
            nextSample = now + 1;
            long frameSum = 0;
            int scopes = 0, withStates = 0, missingBase = 0, waiting = 0;
            foreach (NetScope scope in NetScope.all)
            {
                if (scope == null || scope.exitingLevel) continue;
                scopes++;
                if (!(bool)Started.GetValue(scope)) { waiting++; continue; }
                var frames = (NetFrames)Frames.GetValue(scope);
                int basis = (int)BaseFrame.GetValue(scope);
                lock (frames.framesLock)
                {
                    if (frames.frameQueue.Count != 0)
                    {
                        withStates++;
                        frameSum += frames.frameQueue[frames.frameQueue.Count - 1].frameId;
                    }
                    if (basis > 0 && frames.TestForState(basis) < 0) missingBase++;
                }
            }
            NetworkReceiveWorker worker;
            NetworkReceiveWorker.Active.TryGetValue(transport, out worker);
            long reliable = worker != null ? System.Threading.Interlocked.Read(ref worker.ReceivedReliable) : -1;
            long unreliable = worker != null ? System.Threading.Interlocked.Read(ref worker.ReceivedUnreliable) : -1;
            if (!sampled || frameSum != lastFrames || scopes != lastScopes)
            {
                if (reported) Debug.Log("[YxMod NetSync] 快照恢复前进，level=" + level);
                sampled = true; reported = false; lastProgress = now;
                lastFrames = frameSum; lastScopes = scopes;
                reliableAtProgress = reliable; unreliableAtProgress = unreliable;
                return;
            }
            if (reported || now - lastProgress < 5) return;
            reported = true;
            string reader = worker != null ? "worker" : Patches.OriginalSteamReceive.IsActive(transport) ? "original" : "main";
            Debug.LogWarning("[YxMod NetSync] 快照连续5秒未前进：level=" + level
                + " ignore=" + game.ignoreDeltasMask + " scopes=" + scopes + " states=" + withStates
                + " waiting=" + waiting + " missingBase=" + missingBase + " reader=" + reader
                + " rx0=" + (worker != null ? reliable - reliableAtProgress : -1)
                + " rx1=" + (worker != null ? unreliable - unreliableAtProgress : -1)
                + " pending=" + (worker != null ? worker.Pending : 0));
        }
    }
}
