using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

internal static class SymbolQuery
{
    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate bool Callback(IntPtr symbol, uint size, IntPtr context);
    [DllImport("dbghelp.dll", SetLastError = true, CharSet = CharSet.Ansi)]
    private static extern bool SymInitialize(IntPtr process, string? search, bool invade);
    [DllImport("dbghelp.dll", SetLastError = true, CharSet = CharSet.Ansi)]
    private static extern ulong SymLoadModuleEx(IntPtr process, IntPtr file, string image, string? module, ulong imageBase, uint size, IntPtr data, uint flags);
    [DllImport("dbghelp.dll", SetLastError = true, CharSet = CharSet.Ansi)]
    private static extern bool SymEnumSymbols(IntPtr process, ulong imageBase, string mask, Callback callback, IntPtr context);
    [DllImport("dbghelp.dll", CharSet = CharSet.Ansi)]
    private static extern uint UnDecorateSymbolName(string name, StringBuilder result, uint length, uint flags);
    [DllImport("dbghelp.dll")] private static extern bool SymCleanup(IntPtr process);

    internal static void Run(string pdb, string mask)
    {
        var handle = Process.GetCurrentProcess().Handle;
        if (!SymInitialize(handle, null, false)) throw new Win32Exception();
        try
        {
            const ulong imageBase = 0x10000000;
            ulong loaded = SymLoadModuleEx(handle, IntPtr.Zero, Path.GetFullPath(pdb), null, imageBase, 0x4000000, IntPtr.Zero, 0);
            if (loaded == 0) throw new Win32Exception();
            bool byAddress = mask.StartsWith("@0x", StringComparison.Ordinal);
            ulong target = byAddress ? Convert.ToUInt64(mask.Substring(3), 16) + loaded : 0;
            ulong nearest = 0; string nearestName = "";
            Callback callback = (p, size, context) => {
                ulong address = (ulong)Marshal.ReadInt64(p, 56);
                uint length = (uint)Marshal.ReadInt32(p, 76);
                string name = Marshal.PtrToStringAnsi(p + 84, (int)length)!;
                if (byAddress)
                { if (address <= target && address > nearest) { nearest = address; nearestName = name; } return true; }
                var decoded = new StringBuilder(4096);
                UnDecorateSymbolName(name, decoded, 4096, 0);
                Console.WriteLine($"0x{address - loaded:x8} {decoded} [{name}]");
                return true;
            };
            if (!SymEnumSymbols(handle, loaded, byAddress ? "*" : mask, callback, IntPtr.Zero)) throw new Win32Exception();
            if (byAddress) Console.WriteLine($"{mask}: {nearestName}+0x{target-nearest:x}; function RVA=0x{nearest-loaded:x}");
            GC.KeepAlive(callback);
        }
        finally { SymCleanup(handle); }
    }
}
