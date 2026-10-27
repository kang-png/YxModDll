using System;
using System.IO;
using System.Reflection;

// Run against obj/Release without invoking Unity native APIs.
public static class MiniMapTests
{
    private static Type math;
    private static int checks;
    private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;

    private static float Call(string name, params object[] args)
    {
        return (float)math.GetMethod(name, All).Invoke(null, args);
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
        checks++;
    }

    public static int Main(string[] args)
    {
        try
        {
            string libraries = Path.GetFullPath(args[1]);
            AppDomain.CurrentDomain.AssemblyResolve += (sender, e) =>
            {
                string path = Path.Combine(libraries, new AssemblyName(e.Name).Name + ".dll");
                return File.Exists(path) ? Assembly.LoadFrom(path) : null;
            };
            Assembly assembly = Assembly.LoadFrom(Path.GetFullPath(args[0]));
            math = assembly.GetType("YxModDll.Mod.MapViewMath", true);
            TestZoom();
            TestFit();
            TestInteractions(assembly);
            Type map = assembly.GetType("YxModDll.Mod.MiniMap", true);
            int rectangleHelpers = 0;
            foreach (MethodInfo method in map.GetMethods(All | BindingFlags.DeclaredOnly))
            {
                foreach (ParameterInfo parameter in method.GetParameters())
                {
                    Check(parameter.ParameterType.FullName != "UnityEngine.Rect", "Unity Rect must not cross a map helper by value: " + method.Name);
                    if (parameter.ParameterType.FullName == "UnityEngine.Rect&") rectangleHelpers++;
                }
            }
            Check(rectangleHelpers >= 2, "Map image and input helpers must use ref Rect");
            Console.WriteLine("PASS: " + checks + " map checks (zoom recovery, projected bounds and x64 Rect ABI)");
            return 0;
        }
        catch (Exception error)
        {
            for (int i = 0; error != null && i < 5; i++, error = error.InnerException)
                Console.WriteLine(error.GetType().FullName + ": " + error.Message);
            return 1;
        }
    }

    private static void TestZoom()
    {
        foreach (float min in new[] { 2f, 6f })
        {
            float max = min == 2f ? 20000f : 300f;
            float value = 30f;
            for (int i = 0; i < 1000; i++) value = Call("Zoom", value, -1f, min, max);
            Check(value == min, "Zoom-in must stop at minimum");
            value = Call("Zoom", value, 1f, min, max);
            Check(value > min, "Minimum zoom must remain reversible (old minimap got stuck here)");
            for (int i = 0; i < 1000; i++) value = Call("Zoom", value, 1f, min, max);
            Check(value == max, "Zoom-out must stop at maximum");
            value = Call("Zoom", value, -1f, min, max);
            Check(value < max, "Maximum zoom must remain reversible");
            Check(Call("Zoom", 30f, 0f, min, max) == 30f, "Zero wheel movement must preserve zoom");
            Check(Math.Abs(Call("Zoom", Call("Zoom", 30f, -3f, min, max), 3f, min, max) - 30f) < 0.0001f, "Wheel zoom must be symmetric away from limits");
            foreach (float bad in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity, -1f })
                Check(Call("ClampZoom", bad, min, max) == min, "Invalid saved range must normalize");
        }
    }

    private static void TestInteractions(Assembly assembly)
    {
        MethodInfo hit = math.GetMethod("MarkerHit", All);
        Check((bool)hit.Invoke(null, new object[] { 100f, 200f, 100f, 200f, 24f }), "Player marker center must be selectable");
        Check((bool)hit.Invoke(null, new object[] { 100f, 200f, 124f, 200f, 24f }), "Marker hit boundary is inclusive");
        Check(!(bool)hit.Invoke(null, new object[] { 100f, 200f, 124.1f, 200f, 24f }), "Distant player must not be accidentally selected");
        Check(!(bool)hit.Invoke(null, new object[] { 100f, 200f, 120f, 220f, 24f }), "Marker hit must be circular, not a square");
        MethodInfo rectHit = math.GetMethod("RectHit", All);
        Check((bool)rectHit.Invoke(null, new object[] { 110f, 185f, 220f, 28f, 320f, 200f, 4f }), "Far end of a long player name must be clickable");
        Check((bool)rectHit.Invoke(null, new object[] { 80f, 100f, 50f, 160f, 100f, 105f, 6f }), "Player head far from the root marker must be clickable");
        Check((bool)rectHit.Invoke(null, new object[] { 80f, 100f, 50f, 160f, 135f, 240f, 6f }), "Body selection must allow a small margin at the limbs");
        Check(!(bool)rectHit.Invoke(null, new object[] { 80f, 100f, 50f, 160f, 140f, 240f, 6f }), "Empty space beyond the body margin must not select a player");
        Check(!(bool)rectHit.Invoke(null, new object[] { 0f, 0f, 0f, 0f, 0f, 0f, 6f }), "Missing body bounds must not create a clickable origin");
        float fine = 1f;
        float coarse = 1f;
        for (int i = 0; i < 60; i++) fine *= 1f - Call("FollowBlend", 1f / 60f);
        for (int i = 0; i < 10; i++) coarse *= 1f - Call("FollowBlend", 0.1f);
        Check(Math.Abs(fine - coarse) < 0.00001f, "Soft follow response must not depend on frame rate");
        Check(Call("FollowBlend", 0f) == 0f && Call("FollowBlend", -1f) == 0f, "No time elapsed must not move the map");
        Check(Call("FollowBlend", 100f) <= 1f, "Soft follow must not overshoot after a long frame");

        Type actions = assembly.GetType("YxModDll.Mod.WorldMapActions", true);
        Type actionType = assembly.GetType("YxModDll.Mod.WorldMapAction", true);
        MethodInfo payload = actions.GetMethod("BuildPayload", All);
        string[] names = { "Teleport", "Head", "Carry", "Follow", "StopFollow", "StopHead", "StopCarry" };
        string[] commands = { "csz", "xfy", "beiren", "syf", "qsyf", "qxxf", "qxbeiren" };
        for (int i = 0; i < names.Length; i++)
        {
            object action = Enum.Parse(actionType, names[i]);
            Check((string)actions.GetMethod("CommandName", All).Invoke(null, new[] { action }) == commands[i], "Map must reuse server protocol: " + names[i]);
            string actual = (string)payload.Invoke(null, new object[] { action, "source-token", "target-token" });
            string expected = i < 4 ? "source-token|target-token" + (i == 3 ? "|2" : "") : "source-token";
            Check(actual == expected, "Source/target direction or cancellation payload is wrong: " + names[i]);
            if (i < 4)
            {
                bool rejected = false;
                try { payload.Invoke(null, new object[] { action, "same", "same" }); }
                catch (TargetInvocationException error) { rejected = error.InnerException is ArgumentException; }
                Check(rejected, "Self-target interaction must be rejected: " + names[i]);
            }
        }
        object carry = Enum.Parse(actionType, "Carry");
        Check((string)payload.Invoke(null, new object[] { carry, "other", "me" }) == "other|me", "I carry them means they are the passenger");
        Check((string)payload.Invoke(null, new object[] { carry, "me", "other" }) == "me|other", "I ride them means I am the passenger");
        MethodInfo chatCommand = actions.GetMethod("BuildChatCommand", All);
        foreach (string name in new[] { "Teleport", "Head" })
        {
            object action = Enum.Parse(actionType, name);
            string command = name == "Teleport" ? "tp" : "ntp";
            Check((string)chatCommand.Invoke(null, new object[] { action, 3, 7 }) == command + " 3 7", "Chat command must preserve source/target order: " + name);
            Check((string)chatCommand.Invoke(null, new object[] { action, 7, 3 }) == command + " 7 3", "Reverse action must swap chat player numbers: " + name);
            foreach (int[] pair in new[] { new[] { 0, 7 }, new[] { 3, -1 }, new[] { 3, 3 } })
            {
                bool rejected = false;
                try { chatCommand.Invoke(null, new object[] { action, pair[0], pair[1] }); }
                catch (TargetInvocationException error) { rejected = error.InnerException is ArgumentException; }
                Check(rejected, "Invalid chat player numbers must not be sent: " + name);
            }
        }
        foreach (string name in new[] { "Carry", "Follow", "StopFollow", "StopHead", "StopCarry" })
        {
            bool rejected = false;
            try { chatCommand.Invoke(null, new object[] { Enum.Parse(actionType, name), 3, 7 }); }
            catch (TargetInvocationException error) { rejected = error.InnerException is ArgumentException; }
            Check(rejected, "Do not invent unsupported chat commands: " + name);
        }
        Type netGame = Assembly.Load("Assembly-CSharp").GetType("Multiplayer.NetGame", true);
        Type mod = assembly.GetType("YxModDll.Mod.YxMod", true);
        FieldInfo serverFlag = netGame.GetField("isServer", All);
        FieldInfo localFlag = netGame.GetField("isLocal", All);
        FieldInfo clientFlag = netGame.GetField("isClient", All);
        FieldInfo modFlag = mod.GetField("YxModServer", All);
        for (int flags = 0; flags < 16; flags++)
        {
            bool server = (flags & 1) != 0, local = (flags & 2) != 0;
            bool client = (flags & 4) != 0, modHost = (flags & 8) != 0;
            serverFlag.SetValue(null, server);
            localFlag.SetValue(null, local);
            clientFlag.SetValue(null, client);
            modFlag.SetValue(null, modHost);
            bool expected = client && !server && !local && !modHost;
            Check((bool)actions.GetProperty("UseChatCommands", All).GetValue(null, null) == expected,
                "Only guests of non-YxMod hosts should use chat commands: " + flags);
            if (expected || server || local)
                Check((bool)actions.GetMethod("CanRequest", All).Invoke(null, new object[] { null }), "Host/local/chat actions must remain available");
        }
        serverFlag.SetValue(null, false);
        localFlag.SetValue(null, false);
        clientFlag.SetValue(null, false);
        modFlag.SetValue(null, false);
        Type features = assembly.GetType("YxModDll.Mod.Features.FeatureManager", true);
        MethodInfo inputPatch = features.GetMethod("ReadWorldMapInput", All);
        Type controls = inputPatch.GetParameters()[0].ParameterType;
        MethodInfo originalInput = controls.GetMethod("ReadInput", All);
        foreach (ParameterInfo parameter in inputPatch.GetParameters())
        {
            if (parameter.Name == "__instance") continue;
            ParameterInfo originalParameter = Array.Find(originalInput.GetParameters(), item => item.Name == parameter.Name);
            Check(originalParameter != null && originalParameter.ParameterType == parameter.ParameterType,
                "World-map input patch must bind the actual game's parameter: " + parameter.Name);
        }
        Console.WriteLine("PASS: map hit testing, frame-independent soft follow, directional player actions and existing server commands");
    }

    private static void TestFit()
    {
        Random random = new Random(20317);
        // Independently project every AABB corner into a camera basis, rather than copying FitRange's extent formula.
        foreach (float pitch in new[] { 35.26439f, 90f })
        foreach (float aspect in new[] { 0.6f, 1f, 1.7777778f, 2.4f, 4f })
        for (int sample = 0; sample < 50; sample++)
        {
            float x = 1f + (float)random.NextDouble() * 1000f;
            float y = 1f + (float)random.NextDouble() * 500f;
            float z = 1f + (float)random.NextDouble() * 1000f;
            float yaw = (float)random.NextDouble() * 360f;
            float range = Call("FitRange", x, y, z, pitch, yaw, aspect);
            double a = yaw * Math.PI / 180.0;
            double p = pitch * Math.PI / 180.0;
            double largest = 0;
            foreach (int sx in new[] { -1, 1 })
            foreach (int sy in new[] { -1, 1 })
            foreach (int sz in new[] { -1, 1 })
            {
                double cx = sx * x * Math.Cos(a) - sz * z * Math.Sin(a);
                double rotatedZ = sx * x * Math.Sin(a) + sz * z * Math.Cos(a);
                double cy = sy * y * Math.Cos(p) + rotatedZ * Math.Sin(p);
                double needed = Math.Max(Math.Abs(cx) / aspect, Math.Abs(cy));
                largest = Math.Max(largest, needed);
                Check(needed <= range / 1.0999, "Full-map fit clips an AABB corner");
            }
            Check(range <= largest * 1.1001 + 0.001, "Full-map fit must not waste most of the viewport");
        }
        Check(Call("FitRange", 0f, 0f, 0f, 90f, 0f, 1f) == 2f, "Empty bounds retain a usable minimum view");
        Check(Call("FitRange", 1e9f, 1e9f, 1e9f, 35f, 45f, 1f) == 20000f, "Huge maps retain a bounded view range");
    }
}
