using System;
using System.IO;
using YxModDll.Mod.Features;

internal static class ReplayLibraryTests
{
    private static int checks;
    private static void Check(bool ok, string message)
    {
        if (!ok) throw new Exception(message);
        checks++;
    }
    internal static void Run(string root)
    {
        string folder = Path.Combine(root, "library");
        var library = new ReplayLibrary(folder);
        for (int slot = 1; slot <= 9; slot++) Check(library.GetBinding(slot) == slot + ".txt", "Legacy defaults remain available");
        Directory.CreateDirectory(folder);
        string original = Path.Combine(folder, "7.txt");
        File.WriteAllText(original, "original");
        library.Bind(7, "翻墙练习.txt");
        library.Bind(3, "翻墙练习.txt");
        library.Bind(1, "");
        var restored = new ReplayLibrary(folder);
        Check(restored.GetBinding(7) == "翻墙练习.txt" && restored.GetBinding(3) == "翻墙练习.txt", "Unicode and shared file assignments survive restart");
        Check(restored.GetBinding(1) == "" && restored.GetBinding(2) == "2.txt", "Unbinding affects only the selected number");
        Check(File.ReadAllText(original) == "original", "Editing slots never changes recorded file content");
        foreach (string name in new[] { "../other.txt", "..\\other.txt", original, "x.ini", "", "x\ny.txt" })
            Check(!ReplayLibrary.IsFileName(name), "Reject invalid filename " + name);
        bool rejected = false;
        try { library.Bind(2, "../other.txt"); } catch (ArgumentException) { rejected = true; }
        Check(rejected && new ReplayLibrary(folder).GetBinding(2) == "2.txt", "Rejected assignment preserves saved binding");
        string first, second;
        using (var stream = library.CreateRecording(7, out first)) stream.WriteByte(123);
        using (var stream = library.CreateRecording(7, out second)) stream.WriteByte(124);
        Check(first != second && File.ReadAllBytes(Path.Combine(folder, first))[0] == 123, "Successive recordings never overwrite previous recordings");
        Check(File.ReadAllText(original) == "original", "Numbered original remains untouched after new recordings");
        Check(library.Files().Length == 3, "File picker includes original and new recordings but excludes slot configuration");
        Check(!File.Exists(Path.Combine(folder, "动作绑定.ini.tmp")), "No temporary binding file remains");

        var gesture = new ReplayWheelGesture();
        gesture.Update(true, false, true, true, false, 1);
        gesture.Update(false, false, true, true, false, 1.29f);
        Check(!gesture.Visible, "Short U press does not open wheel");
        gesture.Update(false, false, true, true, false, 1.31f);
        Check(gesture.Visible, "Long U press opens wheel");
        gesture.Update(false, true, false, true, false, 1.32f);
        Check(!gesture.Visible, "U release closes wheel");
        gesture.Update(true, false, true, true, true, 2);
        gesture.Update(false, false, true, true, false, 3);
        Check(!gesture.Visible, "U+number shortcut suppresses wheel for the entire hold");
        gesture.Update(false, true, false, true, false, 3.1f);
        gesture.Update(true, false, true, true, false, 4);
        gesture.Update(false, false, true, true, false, 4.4f);
        Check(gesture.Visible, "A new press can open after shortcut");
        gesture.Cancel();
        gesture.Update(false, false, true, true, false, 5);
        Check(!gesture.Visible, "Cancel does not reopen while U remains held");
        gesture.Update(true, false, true, true, false, 6);
        gesture.Update(false, false, true, false, false, 7);
        gesture.Update(false, false, true, true, false, 8);
        Check(!gesture.Visible, "Losing focus or opening chat cancels hold without replaying it");
        Check(ReplayWheelGesture.SlotAt(0, 0) == 0 && ReplayWheelGesture.SlotAt(300, 0) == 0, "Center deadzone and outside cancel selection");
        Check(ReplayWheelGesture.SlotAt(0, -105) == 0 && ReplayWheelGesture.SlotAt(0, -245) == 0,
            "Hit region matches the larger center and new outer edge");
        Check(ReplayWheelGesture.SlotAt(0, -107) == 1 && ReplayWheelGesture.SlotAt(0, -243) == 1,
            "The full visible sector remains selectable");
        for (int slot = 1; slot <= 9; slot++)
        {
            double angle = (slot - 1) * 40 * Math.PI / 180;
            Check(ReplayWheelGesture.SlotAt((float)Math.Sin(angle) * 170, -(float)Math.Cos(angle) * 170) == slot, "Wheel selects clockwise slot " + slot);
        }
        gesture.Cancel();
        gesture.Update(true, false, true, true, false, 10);
        gesture.Update(false, true, false, true, false, 10.1f);
        Check(gesture.Tapped && !gesture.Visible, "M short release emits exactly one tap");
        gesture.Update(false, false, false, true, false, 10.2f);
        Check(!gesture.Tapped, "tap does not repeat on following frame");
        gesture.Update(true, false, true, true, false, 11);
        gesture.Update(false, false, true, true, false, 11.31f);
        gesture.Update(false, true, false, true, false, 11.4f);
        Check(!gesture.Tapped, "wheel release never also removes the last attachment");
        gesture.Update(true, false, true, true, false, 12);
        gesture.Cancel(); gesture.Update(false, true, false, true, false, 12.1f);
        Check(!gesture.Tapped && !gesture.Visible, "cancelled M press cannot drop anything on release");
        gesture.Update(true, false, true, true, false, 13);
        gesture.Update(false, true, false, true, false, 14);
        Check(!gesture.Tapped, "long press across a missed update is never interpreted as a tap");
        Console.WriteLine("PASS: " + checks + " replay library / wheel gesture checks");
    }
}
