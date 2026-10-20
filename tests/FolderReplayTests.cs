using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using YxModDll.Mod;
using YxModDll.Mod.Features;
using YxModDll.Patches;

// Compile with the real FolderReplay.cs. Engine doubles avoid launching Unity.
public static class FolderReplayTests
{
    private static int checks;
    private static void Check(bool value, string message)
    {
        if (!value) throw new Exception(message);
        checks++;
    }

    private static bool Parse(string text, out ReplayFrame frame)
    {
        object[] args = { text, null, null };
        bool ok = (bool)typeof(FolderReplay).GetMethod("TryParseLine", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, args);
        frame = (ReplayFrame)args[1];
        return ok;
    }

    private static bool Apply(Human human)
    {
        float forward = 99, right = 99, pitch = 99, yaw = 30, left = 99, handRight = 99;
        bool jump = false, unconscious = false;
        FolderReplay.ApplyCurrentFrame(ref forward, ref right, ref pitch, ref yaw, ref left, ref handRight, ref jump, ref unconscious);
        FolderReplay.SetRecordedUnconscious(human, unconscious);
        return unconscious;
    }

    public static int Main(string[] args)
    {
        string root = Path.Combine(Path.GetTempPath(), "YxMod-FolderReplay-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        UnityEngine.Application.dataPath = Path.Combine(root, "Human_Data");
        try
        {
            ReplayFrame frame;
            string legacy = "1 0 True 1 0 -80 -1463.041";
            Check(Parse(legacy, out frame) && !frame.unconscious && frame.jump, "Legacy seven-column files remain readable");
            Check(Parse(legacy + " True", out frame) && frame.unconscious, "Read recorded unconscious action");
            Check(Parse(legacy + " 0", out frame) && !frame.unconscious, "Read numeric release flag");
            Check(!Parse(legacy + " invalid", out frame), "Reject invalid unconscious column");
            Check(!Parse("1 0 False", out frame), "Reject truncated input");
            foreach (string path in args)
            {
                int count = 0;
                foreach (string line in File.ReadAllLines(path))
                {
                    if (string.IsNullOrWhiteSpace(line)) continue;
                    Check(Parse(line, out frame) && !frame.unconscious, "User's old recording must remain readable");
                    count++;
                }
                Console.WriteLine("PASS: legacy recording " + Path.GetFileName(path) + " (" + count + " frames)");
            }

            FolderReplay.ToggleRecordSlot(8);
            foreach (bool held in new[] { false, true, true, false })
                FolderReplay.RecordFrame(1, 0, true, 1, 0, -30, -1463, held);
            FolderReplay.ToggleRecordSlot(8);
            string[] saved = File.ReadAllLines(Path.Combine(FolderReplay.GetFolderPath(), "8.txt"));
            Check(saved.Length == 4 && saved[0].Split(' ').Length == 8, "Save eight columns without losing frames");
            Check(Parse(saved[1], out frame) && frame.unconscious && frame.cameraYaw == -1463, "Round trip preserves faint and existing angles");

            var human = new Human();
            human.ext.numY = 4; // User's live Y key is bound to kick.
            Multiplayer.NetGame.isClient = true;
            FolderReplay.ToggleSlot(8);
            Check(!Apply(human) && !human.ext.folderReplayUnconscious, "First released frame");
            Check(Apply(human) && human.ext.folderReplayUnconscious, "Recorded faint is independent of kick binding");
            Check(Apply(human) && Chat.messages.Count == 1, "Held action does not flood network messages");
            Check(!Apply(human) && !FolderReplay.IsPlaying && !human.ext.folderReplayUnconscious, "Release and finish playback");
            Check(Chat.messages.Count == 2 && Chat.messages[0] == "1" && Chat.messages[1] == "0", "Synchronize action edges to host");
            Check(human.ext.numY == 4, "Replay must preserve custom Y binding");

            FolderReplay.ToggleSlot(8);
            Apply(human);
            Apply(human);
            FolderReplay.Stop();
            Check(!human.ext.folderReplayUnconscious, "Manual stop releases held faint");

            FolderReplay.ToggleRecordSlot(9);
            FolderReplay.RecordFrame(0, 0, false, 0, 0, 0, 0, true);
            FolderReplay.RecordFrame(0, 0, false, 0, 0, 0, 0, true);
            FolderReplay.ToggleRecordSlot(9);
            FolderReplay.ToggleSlot(9);
            int before = Chat.messages.Count;
            Apply(human);
            Apply(human);
            Check(!FolderReplay.IsPlaying && human.ext.folderReplayUnconscious, "Final held frame survives playback completion");
            Check(Chat.messages.Count == before + 1, "Final frame must not emit a false release/press pair");
            FolderReplay.SetRecordedUnconscious(human, false); // Next physics tick, pause or disabled input.
            Check(!human.ext.folderReplayUnconscious && human.ext.numY == 4, "Next input update releases final frame without changing Y binding");
            Console.WriteLine("PASS: " + checks + " folder replay checks");
            return 0;
        }
        catch (Exception error) { Console.Error.WriteLine(error); return 1; }
        finally
        {
            FolderReplay.Stop();
            Directory.Delete(root, true);
        }
    }
}

public class Human { public HumanStateExt ext = new HumanStateExt(); }
public static class Math2d
{
    public static float NormalizeAngleDeg(float angle) { return UnityEngine.Mathf.DeltaAngle(0, angle); }
}
public enum MenuSystemState { Inactive }
public enum KeyboardState { None }
public static class MenuSystem { public static KeyboardState keyboardState; }
namespace YxModDll.Patches
{
    public class HumanStateExt { public bool folderReplayUnconscious; public int numY; }
    public static class HumanExtensions { public static HumanStateExt GetExt(this Human human) { return human.ext; } }
}
namespace YxModDll.Mod
{
    public static class Chat
    {
        public static List<string> messages = new List<string>();
        public static void TiShi(object host, string text) { }
        public static string YxModMsgStr(string key) { return "[YxMod][" + key + "]"; }
        public static void SendYxModMsgClient(string nick, string text)
        {
            if (nick != YxModMsgStr("replayunconscious")) throw new Exception("Unexpected protocol message");
            messages.Add(text);
        }
    }
}
namespace YxModDll.Mod.Features
{
    public class FeatureManager { public static FeatureManager instance; public void StartCoroutine(IEnumerator value) { } }
}
namespace Multiplayer
{
    public class NetGame { public static NetGame instance; public object local; public static bool isClient; }
    public static class NetChat { public static bool typing; }
}
namespace UnityEngine
{
    public enum KeyCode { None, U, J, Alpha1, Alpha2, Alpha3, Alpha4, Alpha5, Alpha6, Alpha7, Alpha8, Alpha9,
        Keypad1, Keypad2, Keypad3, Keypad4, Keypad5, Keypad6, Keypad7, Keypad8, Keypad9 }
    public static class Input { public static bool GetKey(KeyCode key) { return false; } public static bool GetKeyDown(KeyCode key) { return false; } }
    public static class Application { public static string dataPath; }
    public static class Debug { public static void Log(string text) { } public static void LogWarning(string text) { } public static void LogError(string text) { } }
    public static class Mathf
    {
        public static float DeltaAngle(float a, float b) { float d = (b - a) % 360; return d > 180 ? d - 360 : d < -180 ? d + 360 : d; }
    }
}
namespace UnityEngine.Networking
{
    public class DownloadHandler { public byte[] data; }
    public class UnityWebRequest : IDisposable
    {
        public bool isNetworkError, isHttpError;
        public string error;
        public DownloadHandler downloadHandler;
        public static UnityWebRequest Get(string url) { throw new Exception("Tests must not download files"); }
        public object SendWebRequest() { return null; }
        public void Dispose() { }
    }
}
