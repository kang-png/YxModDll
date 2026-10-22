using System;
using System.IO;
using Multiplayer;
using YxModDll.Mod.Features;

// The test script compiles the actual PreFixedUpdateReplace method from FeatureManager.cs.
// These doubles capture the native SendMove payload and HandleInput calls independently.
public static class FolderReplayInputTests
{
    private static int checks;
    private static void Check(bool ok, string message)
    {
        if (!ok) throw new Exception(message);
        checks++;
    }

    private static void Tick(NetPlayer player)
    {
        Check(!FeatureManager.PreFixedUpdateReplace(player, ref player.moveLock,
            ref player.forward, ref player.right, ref player.pitch, ref player.yaw,
            ref player.leftHand, ref player.rightHand, ref player.jump,
            ref player.playDead, ref player.holding, ref player.shooting, ref player.moveFrames),
            "Replay input must execute the patched physics update");
    }

    public static void Run(string[] recordings)
    {
        bool[] recordedY = { false, true, true, false, true };
        FolderReplay.ToggleRecordSlot(5);
        for (int i = 0; i < recordedY.Length; i++)
            FolderReplay.RecordFrame(1, 0, false, 0, 0, -80 + i, 20, recordedY[i]);
        FolderReplay.ToggleRecordSlot(5);

        NetGame.isClient = true;
        FeatureManager.autoReach = FeatureManager.reach = true;
        var player = new NetPlayer();
        FolderReplay.ToggleSlot(5);
        for (int i = 0; i < recordedY.Length; i++)
        {
            player.controls.liveY = !recordedY[i];
            Tick(player);
            Check(player.sentY == recordedY[i], "Native SendMove must carry recorded Y on client frame " + i);
            Check(player.controls.appliedY == recordedY[i], "Local HandleInput must match native Y on frame " + i);
            Check(player.sentLeft == 0 && player.sentRight == 0, "Auto reach must not override recorded hand release, including final frame");
        }
        Check(player.sentMoves == recordedY.Length && !FolderReplay.IsPlaying, "One native move per replay physics tick");
        player.controls.liveY = false;
        Tick(player);
        Check(!player.sentY && !player.controls.appliedY, "Final held Y releases through native input on the next tick");

        FolderReplay.ToggleSlot(5);
        Tick(player);
        Tick(player);
        Check(player.sentY, "Y is held before manual stop");
        FolderReplay.Stop();
        Tick(player);
        Check(!player.sentY, "Manual stop releases Y through native SendMove");

        NetGame.isClient = false;
        player = new NetPlayer();
        player.human.hasGrabbed = true;
        FolderReplay.ToggleSlot(5);
        for (int i = 0; i < recordedY.Length; i++)
        {
            player.controls.liveY = !recordedY[i];
            Tick(player);
            Check(player.controls.appliedY == recordedY[i], "Host must apply the same recorded Y sequence");
        }
        Check(player.sentMoves == 0 && player.holding, "Host keeps local input handling without sending client moves");

        foreach (string path in recordings)
        {
            File.Copy(path, Path.Combine(FolderReplay.GetFolderPath(), "6.txt"), true);
            NetGame.isClient = true;
            player = new NetPlayer();
            FolderReplay.ToggleSlot(6);
            int frame = 0, heldFrames = 0;
            foreach (string line in File.ReadAllLines(path))
            {
                string trimmed = line.Trim();
                if (trimmed.Length == 0 || trimmed.StartsWith("#") || trimmed.StartsWith("//")) continue;
                string[] fields = trimmed.Split(new[] { ' ', '\t', ',' }, StringSplitOptions.RemoveEmptyEntries);
                bool expectedY = fields.Length >= 8 && (fields[7].Equals("True", StringComparison.OrdinalIgnoreCase) || fields[7] == "1");
                player.controls.liveY = !expectedY;
                Tick(player);
                Check(player.sentY == expectedY && player.controls.appliedY == expectedY,
                    "User recording must send native Y exactly on frame " + frame);
                if (expectedY) heldFrames++;
                frame++;
            }
            Check(player.sentMoves == frame && !FolderReplay.IsPlaying, "Complete user recording without skipped or extra frames");
            Console.WriteLine("PASS: native client payload for " + Path.GetFileName(path) + ": " + frame + " frames, Y held " + heldFrames + " frames");
        }
        FeatureManager.autoReach = FeatureManager.reach = false;
        Console.WriteLine("PASS: " + checks + " native host/client replay input checks (no host mod protocol)");
    }
}

public enum AppSate { ServerLobby, ClientLobby, Playing }
public static class App { public static AppSate state = AppSate.Playing; }
public class HumanControls
{
    public bool liveY, appliedY;
    public void ReadInput(out float walkForward, out float walkRight, out float cameraPitch,
        out float cameraYaw, out float leftExtend, out float rightExtend,
        out bool jump, out bool playDead, out bool shooting)
    {
        walkForward = walkRight = cameraPitch = cameraYaw = leftExtend = rightExtend = 0;
        jump = shooting = false;
        playDead = liveY;
    }
    public void HandleInput(float walkForward, float walkRight, float cameraPitch, float cameraYaw,
        float leftExtend, float rightExtend, bool jump, bool playDead, bool holding, bool shooting)
    {
        appliedY = playDead;
    }
}
namespace Multiplayer
{
    public class NetPlayer
    {
        public bool isLocalPlayer = true;
        public Human human = new Human();
        public HumanControls controls = new HumanControls();
        public object moveLock = new object();
        public float forward, right, pitch, yaw, leftHand, rightHand;
        public bool jump, playDead, holding, shooting, sentY;
        public int moveFrames, sentMoves;
        public float sentLeft, sentRight;
        public void SendMove(float walkForward, float walkRight, float cameraPitch, float cameraYaw,
            float leftExtend, float rightExtend, bool jump, bool playDead, bool shooting)
        {
            sentMoves++;
            sentY = playDead;
            sentLeft = leftExtend;
            sentRight = rightExtend;
        }
    }
}
namespace YxModDll.Mod.Features
{
    public partial class FeatureManager
    {
        public static bool autoReach, reach, modifyHand, modifySpeed, autoClimb, aiMode, enableHotkeys;
        public static int loadCheckpointState, climbState, pointState = 2;
        public static string curHand, curExtendedHand, curSpeed;
    }
    public static class MiniMap { public static bool MapInputActive; }
    public static class UI_Main { public static bool ShowShuBiao; }
    public static class UI_SheZhi { public static bool noKong_xianshishubiao; }
    public static class FreeRoamCam { public static bool allowFreeRoam; }
    public class AI { public float walkForward, walkRight, cameraPitch; public bool jump, reach; }
}
