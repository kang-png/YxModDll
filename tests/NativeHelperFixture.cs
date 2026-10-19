using System;
using System.Diagnostics;
using System.IO;
using System.Text;
internal static class NativeHelperFixture
{
    public static int Main(string[] args)
    {
        if (args[0] == "--repair")
        {
            try { using (var process = Process.GetProcessById(Int32.Parse(args[2]))) if (!process.WaitForExit(5000)) return 2; }
            catch (ArgumentException) { }
            using (File.Open(Path.Combine(args[1], "Human.exe"), FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { }
        }
        File.WriteAllText(Path.Combine(args[1], "helper-result.txt"), String.Join("|", args), Encoding.UTF8);
        return 0;
    }
}
