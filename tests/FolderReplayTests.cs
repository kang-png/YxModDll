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
                    Check(Parse(line, out frame), "User recording must remain readable, including recorded Y presses");
                    count++;
                }
                Console.WriteLine("PASS: user recording " + Path.GetFileName(path) + " (" + count + " frames)");
            }

            Directory.CreateDirectory(FolderReplay.GetFolderPath());
            string originalPath = Path.Combine(FolderReplay.GetFolderPath(), "8.txt");
            File.WriteAllText(originalPath, legacy);
            FolderReplay.ToggleRecordSlot(8);
            foreach (bool held in new[] { false, true, true, false })
                FolderReplay.RecordFrame(1, 0, true, 1, 0, -30, -1463, held);
            FolderReplay.ToggleRecordSlot(8);
            string newRecording = FolderReplay.Library.GetBinding(8);
            Check(newRecording != "8.txt" && File.ReadAllText(originalPath) == legacy, "Recording creates a new file and preserves original slot file");
            string[] saved = File.ReadAllLines(Path.Combine(FolderReplay.GetFolderPath(), newRecording));
            Check(new ReplayLibrary(FolderReplay.GetFolderPath()).GetBinding(8) == newRecording, "Recorded slot binding survives restart");
            Check(saved.Length == 4 && saved[0].Split(' ').Length == 8, "Save eight columns without losing frames");
            Check(Parse(saved[1], out frame) && frame.unconscious && frame.cameraYaw == -1463, "Round trip preserves faint and existing angles");

            var human = new Human();
            Multiplayer.NetGame.isClient = true;
            FolderReplay.ToggleSlot(8);
            Check(!Apply(human), "First released Y frame");
            Check(Apply(human), "Recorded Y press");
            Check(Apply(human), "Held Y frame");
            Check(!Apply(human) && !FolderReplay.IsPlaying, "Y release and finish playback");
            Check(Chat.messages.Count == 0, "Replay requires no custom host protocol");

            FolderReplay.ToggleSlot(8);
            Apply(human);
            Apply(human);
            FolderReplay.Stop();
            Check(!Apply(human), "Manual stop no longer applies recorded Y");

            FolderReplay.ToggleRecordSlot(9);
            FolderReplay.RecordFrame(0, 0, false, 0, 0, 0, 0, true);
            FolderReplay.ToggleRecordSlot(9);
            FolderReplay.ToggleSlot(9);
            Check(Apply(human) && !FolderReplay.IsPlaying, "Single final Y frame survives playback completion");
            Check(!Apply(human), "Next frame has no recorded Y input");
            float f = 0, right = 0, pitch = 0, yaw = 0, left = 0, hand = 0;
            bool jump = false, liveY = true;
            FolderReplay.ApplyCurrentFrame(ref f, ref right, ref pitch, ref yaw, ref left, ref hand, ref jump, ref liveY);
            Check(liveY, "Stopped replay preserves live Y input");
            FolderReplayInputTests.Run(args);
            ReplayLibraryTests.Run(root);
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

public class Human
{
    public HumanStateExt ext = new HumanStateExt();
    public bool disableInput, hasGrabbed;
    public T GetComponent<T>() where T : class { return null; }
}
public static class Math2d
{
    public static float NormalizeAngleDeg(float angle) { return UnityEngine.Mathf.DeltaAngle(0, angle); }
}
public enum MenuSystemState { Inactive, PauseMenu }
public enum KeyboardState { None }
public class MenuSystem
{
    public static KeyboardState keyboardState;
    public static MenuSystem instance = new MenuSystem();
    public MenuSystemState state;
}
namespace YxModDll.Patches
{
    public class HumanStateExt { public int numY; }
    public static class HumanExtensions { public static HumanStateExt GetExt(this Human human) { return human.ext; } }
}
namespace YxModDll.Mod
{
    public static class HotKeyEditor { public static bool BlockGameplayInput; }
    public static class Chat
    {
        public static List<string> messages = new List<string>();
        public static void TiShi(object host, string text) { }
        public static string YxModMsgStr(string key) { return "[YxMod][" + key + "]"; }
        public static void SendYxModMsgClient(string nick, string text)
        {
            throw new Exception("Replay must use native input, without custom host messages");
        }
    }
}
namespace YxModDll.Mod.Features
{
    public static class ReplayMenu { public static bool BlockGameplayInput; }
    public partial class FeatureManager { public static FeatureManager instance; public void StartCoroutine(IEnumerator value) { } }
}
namespace Multiplayer
{
    public class NetGame { public static NetGame instance; public object local; public static bool isClient, isServer; }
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
