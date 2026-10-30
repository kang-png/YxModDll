using HarmonyLib;
using Mono.Cecil;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using Multiplayer;
using YxModDll.Mod;
using YxModDll.Patches;

// Run the production policy and transform the real game's LevelLoadedClient IL.
// The doubles below avoid calling Unity's native runtime from the test process.
public static class WorkshopLevelVersionTests
{
    private static int checks;
    private static void Check(bool value, string message)
    {
        if (!value) throw new Exception(message);
        checks++;
    }

    private static bool Match(uint client = 100, uint server = 200)
    {
        return Patcher_WorkshopLevelVersion.LevelHashesMatch(client, server);
    }

    private static void CheckGameMethod(string path)
    {
        using (var module = ModuleDefinition.ReadModule(path))
        {
            var method = module.GetType("Multiplayer.App").Methods.Single(m => m.Name == "LevelLoadedClient");
            var opcodes = typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static)
                .Where(f => f.FieldType == typeof(OpCode)).Select(f => (OpCode)f.GetValue(null))
                .ToDictionary(op => op.Value);
            var code = method.Body.Instructions.Select(i =>
            {
                object operand = i.Operand;
                var field = operand as FieldReference;
                if (field != null && field.DeclaringType.FullName == "Multiplayer.App")
                    operand = AccessTools.Field(typeof(App), field.Name) ?? operand;
                return new CodeInstruction(opcodes[i.OpCode.Value], operand);
            }).ToList();
            int branchIndex = code.FindIndex(i => (i.opcode == OpCodes.Bne_Un || i.opcode == OpCodes.Bne_Un_S)
                && code.IndexOf(i) >= 3 && code[code.IndexOf(i) - 1].LoadsField(AccessTools.Field(typeof(App), "serverLoadedHash")));
            Check(branchIndex >= 0, "real game contains the hash rejection branch: " + path);
            object failureTarget = code[branchIndex].operand;
            var generator = new DynamicMethod("labels", typeof(void), Type.EmptyTypes).GetILGenerator();
            var label = generator.DefineLabel();
            code[branchIndex].labels.Add(label);
            var rewritten = Patcher_WorkshopLevelVersion.Transpiler(code).ToList();
            Check(rewritten.Count == code.Count + 1, "only the comparison call is inserted");
            Check(rewritten[branchIndex].opcode == OpCodes.Call
                && ((MethodInfo)rewritten[branchIndex].operand).Name == "LevelHashesMatch", "production policy is called");
            Check(rewritten[branchIndex + 1].opcode == OpCodes.Brfalse
                && ReferenceEquals(rewritten[branchIndex + 1].operand, failureTarget), "rejected maps retain the original failure target");
            Check(rewritten[branchIndex].labels.Contains(label) && rewritten[branchIndex + 1].labels.Count == 0,
                "branch labels reach the comparison before consuming its result");
            Check(code.Take(branchIndex).SequenceEqual(rewritten.Take(branchIndex))
                && code.Skip(branchIndex + 1).SequenceEqual(rewritten.Skip(branchIndex + 2)),
                "level-ID check, success/failure paths and lock instructions remain intact");
            Check(method.Body.ExceptionHandlers.Count > 0, "original synchronization has a finally handler");
        }
    }

    private static void CheckSettings(string path)
    {
        using (var module = ModuleDefinition.ReadModule(path))
        {
            var settings = module.GetType("YxModDll.Mod.UI_SheZhi");
            var init = settings.Methods.Single(m => m.Name == "ChuShiHua").Body.Instructions;
            var key = init.Single(i => i.Operand as string == "yxmodAllowWorkshopVersionMismatch");
            Check(key.Next.OpCode == Mono.Cecil.Cil.OpCodes.Ldc_I4_0
                && ((MethodReference)key.Next.Next.Operand).Name == "GetInt", "saved setting defaults to off");
            var setter = settings.Methods.Single(m => m.Name == "SetAllowWorkshopVersionMismatch").Body.Instructions;
            Check(setter.Any(i => i.Operand as string == "yxmodAllowWorkshopVersionMismatch")
                && setter.Any(i => i.Operand is MethodReference && ((MethodReference)i.Operand).Name == "SetInt"),
                "toggle persists under the same preference key");
            var awake = module.GetType("YxModDll.Patches.Patcher_App").Methods.Single(m => m.Name == "Awake").Body.Instructions;
            Check(awake.Any(i => i.Operand is TypeReference
                && ((TypeReference)i.Operand).Name == "Patcher_WorkshopLevelVersion")
                && awake.Any(i => i.Operand is MethodReference && ((MethodReference)i.Operand).Name == "CreateAndPatchAll"),
                "game initialization registers the patch");
            Check(settings.Methods.Where(m => m.HasBody).SelectMany(m => m.Body.Instructions)
                .Any(i => i.Operand as string == "允许工坊地图版本不一致"), "toggle appears in settings UI");
        }
    }

    private static void CheckPatchInstallation(string modPath, string gamePath)
    {
        string libraries = Path.GetDirectoryName(gamePath);
        ResolveEventHandler resolve = (sender, e) =>
        {
            string path = Path.Combine(libraries, new AssemblyName(e.Name).Name + ".dll");
            return File.Exists(path) ? Assembly.LoadFrom(path) : null;
        };
        AppDomain.CurrentDomain.AssemblyResolve += resolve;
        var harmony = new Harmony("yxmod.workshop-version-regression");
        try
        {
            var mod = Assembly.Load(File.ReadAllBytes(modPath));
            var patch = mod.GetType("YxModDll.Patches.Patcher_WorkshopLevelVersion", true);
            harmony.PatchAll(patch);
            var app = Assembly.LoadFrom(gamePath).GetType("Multiplayer.App", true);
            var original = AccessTools.Method(app, "LevelLoadedClient");
            Check(Harmony.GetPatchInfo(original).Transpilers.Any(p => p.PatchMethod.DeclaringType == patch),
                "built production patch installs against the game assembly");
            object instance = System.Runtime.Serialization.FormatterServices.GetUninitializedObject(app);
            AccessTools.Field(app, "loadedLevel").SetValue(instance, 1000UL);
            AccessTools.Field(app, "serverLoadedLevel").SetValue(instance, 2000UL);
            Check(!(bool)original.Invoke(instance, null), "patched game still waits for matching loaded level IDs");
        }
        finally
        {
            harmony.UnpatchSelf();
            AppDomain.CurrentDomain.AssemblyResolve -= resolve;
        }
    }

    public static int Main(string[] args)
    {
        try
        {
            NetGame.instance = new NetGame { currentLevelType = WorkshopItemSource.Subscription };
            NetGame.isClient = true;
            Check(!UI_SheZhi.allowWorkshopVersionMismatch && !Match(), "disabled by default rejects a different version");
            Check(Match(100, 100), "matching versions retain normal entry while disabled");
            UI_SheZhi.allowWorkshopVersionMismatch = true;
            Check(Match(), "enabled client accepts updated subscribed map");
            Check(UnityEngine.Debug.Warnings == 1, "bypass records a warning");
            NetGame.instance.currentLevelType = WorkshopItemSource.LocalWorkshop;
            Check(Match(), "local workshop map is supported");
            foreach (var source in new[] { WorkshopItemSource.BuiltIn, WorkshopItemSource.EditorPick,
                WorkshopItemSource.BuiltInLobbies, WorkshopItemSource.SubscriptionLobbies, WorkshopItemSource.NotSpecified })
            {
                NetGame.instance.currentLevelType = source;
                Check(!Match(), "different versions remain blocked for " + source);
                Check(Match(100, 100), "matching versions remain allowed for " + source);
            }
            NetGame.instance.currentLevelType = WorkshopItemSource.Subscription;
            foreach (uint missing in new uint[] { 0, 57005 })
            {
                Check(!Match(missing, 200), "unfinished client map remains blocked: " + missing);
                Check(!Match(100, missing), "unfinished server map remains blocked: " + missing);
            }
            NetGame.isClient = false;
            Check(!Match(), "host/single-player cannot bypass");
            NetGame.isClient = true;
            NetGame.instance = null;
            Check(!Match(), "missing session cannot bypass");
            NetGame.instance = new NetGame { currentLevelType = WorkshopItemSource.Subscription };
            UI_SheZhi.allowWorkshopVersionMismatch = false;
            Check(!Match(), "turning the toggle off restores version rejection immediately");
            CheckGameMethod(args[0]);
            CheckGameMethod(args[1]);
            CheckSettings(args[2]);
            CheckPatchInstallation(args[2], args[1]);
            bool rejected = false;
            try { Patcher_WorkshopLevelVersion.Transpiler(new[] { new CodeInstruction(OpCodes.Ret) }).ToList(); }
            catch (InvalidOperationException) { rejected = true; }
            Check(rejected, "unexpected game IL reports an explicit patch failure");
            Console.WriteLine("PASS: " + checks + " workshop version checks");
            return 0;
        }
        catch (Exception error) { Console.WriteLine(error); return 1; }
    }
}

public enum WorkshopItemSource : byte
{
    BuiltIn, EditorPick, Subscription, LocalWorkshop, BuiltInLobbies, SubscriptionLobbies, NotSpecified = 99
}
namespace Multiplayer
{
    public class App { public uint loadedHash, serverLoadedHash; public ulong loadedLevel, serverLoadedLevel; }
    public class NetGame
    {
        public static bool isClient;
        public static NetGame instance;
        public WorkshopItemSource currentLevelType;
    }
}
namespace YxModDll.Mod { public static class UI_SheZhi { public static bool allowWorkshopVersionMismatch; } }
namespace UnityEngine { public static class Debug { public static int Warnings; public static void LogWarning(object message) { Warnings++; } } }
