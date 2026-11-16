using HarmonyLib;
using I2.Loc;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using UnityEngine;

namespace YxModDll.Patches
{
    [HarmonyPatch(typeof(LocalizationManager), "EOL")]
    [Obfuscation(Exclude = true, Feature = "renaming,hidemethods", ApplyToMembers = true)]
    internal static class Patcher_Localization
    {
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Install()
        {
            Harmony.CreateAndPatchAll(typeof(Patcher_Localization), "com.yxmod.localization");
        }

        [HarmonyPrefix]
        internal static bool Prefix(LocalizationManager.LocalisationFile localisationFile, StringBuilder builder)
        {
            var columns = localisationFile.mColumns;
            columns.Add(builder.ToString());
            string key = columns[0];

            // The shipped CSV has a trailing empty column, including in its header.
            // Use that header rather than the vanilla hard-coded count of 22.
            if (localisationFile.mRows.TryGetValue("Key", out var header) && columns.Count != header.Count)
            {
                Debug.Log("Incorrect number of columns for key: " + key
                    + " (expected " + header.Count + ", actual " + columns.Count + ")");
            }

            if (!localisationFile.mRows.ContainsKey(key))
                localisationFile.mRows.Add(key, new List<string>(columns));
            else
                Debug.Log("String table already contains: " + key);

            builder.Length = 0;
            columns.Clear();
            return false;
        }
    }
}
