using System.Reflection;
using HarmonyLib;
using Multiplayer;

namespace YxModDll.Mod
{
    [Obfuscation(Exclude = true, Feature = "renaming,hidemethods", ApplyToMembers = true)]
    internal static class CheckpointResetSync
    {
        public struct CheckpointState
        {
            public int Number, SubObjectives;
        }

        internal static void Install(Harmony harmony)
        {
            harmony.Patch(AccessTools.DeclaredMethod(typeof(NetSceneManager), "OnResetLevel"),
                prefix: new HarmonyMethod(typeof(CheckpointResetSync), nameof(ReadResetCheckpoint)),
                postfix: new HarmonyMethod(typeof(CheckpointResetSync), nameof(RestoreResetCheckpoint)));
        }

        public static void ReadResetCheckpoint(NetStream stream, out CheckpointState __state)
        {
            int position = stream.position;
            __state = new CheckpointState
            {
                Number = (int)stream.ReadUInt32(6),
                SubObjectives = (int)stream.ReadUInt32(6)
            };
            stream.Seek(position);
        }

        public static void RestoreResetCheckpoint(CheckpointState __state)
        {
            // The original handler resets the level using these values, then clears both
            // Game fields. Keep the authoritative checkpoint, including backwards jumps.
            if (!NetGame.isClient || Game.instance == null) return;
            Game.instance.currentCheckpointNumber = __state.Number;
            Game.instance.currentCheckpointSubObjectives = __state.SubObjectives;
        }
    }
}
