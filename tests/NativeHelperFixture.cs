using System;
using System.Diagnostics;
using System.IO;
using System.Text;
internal static class NativeHelperFixture
{
    public static int Main(string[] args)
    {
        if (args[0] == "--repair" || args[0] == "--upgrade")
        {
            try { using (var process = Process.GetProcessById(Int32.Parse(args[2]))) if (!process.WaitForExit(5000)) return 2; }
            catch (ArgumentException) { }
            using (File.Open(Path.Combine(args[1], "Human.exe"), FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { }
        }
        if (args[0] == "--self-update")
            using (File.Open(Path.Combine(args[1], "YxMod-x64.exe"), FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { }
        string result = args[0] == "--upgrade" ? "upgrade-result.txt" : args[0] == "--self-update" ? "self-result.txt" : "helper-result.txt";
        File.WriteAllText(Path.Combine(args[1], result), String.Join("|", args), Encoding.UTF8);
        // A completion marker can precede process exit; keep detached helpers
        // alive briefly so the runner must join them before deleting their EXE.
        if (args[0] == "--repair" || args[0] == "--upgrade") System.Threading.Thread.Sleep(250);
        if (args[0] == "--update" && File.Exists(Path.Combine(args[1], "component-update.flag"))) return 10;
        if (args[0] == "--update" && File.Exists(Path.Combine(args[1], "self-update.flag"))) return 11;
        return 0;
    }
}
