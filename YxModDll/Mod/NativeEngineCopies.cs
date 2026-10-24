// Parallel copies of native rendering data. Unity retains ownership and
// workers finish before the original engine consumes either destination.
using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading;

namespace YxModDll.Mod
{
[System.Reflection.Obfuscation(Exclude = true, Feature = "renaming,hidemethods", ApplyToMembers = true)]
internal class NativeEngineCopies : IDisposable
{
    private const string EngineHash = "149e42435f9ee37d8bdc0e40a12a8d30c6818468e2d6925c736ed87ebeda6a97";
    private const long Threshold = 1024 * 1024;
    private static readonly object ValidationLock = new object();
    private static ProcessModule validatedEngine;
    internal static int ValidationThreadId;
    internal static int ValidationPasses;
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate IntPtr CopyFunction(IntPtr destination, IntPtr source, UIntPtr bytes);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr VirtualAlloc(IntPtr address, UIntPtr size, uint type, uint protection);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool VirtualFree(IntPtr address, UIntPtr size, uint type);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool VirtualProtect(IntPtr address, UIntPtr size, uint protection, out uint old);
    [DllImport("kernel32.dll")] private static extern bool FlushInstructionCache(IntPtr process, IntPtr address, UIntPtr size);
    [DllImport("kernel32.dll")] private static extern IntPtr GetCurrentProcess();
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();

    private sealed class Worker : IDisposable
    {
        private readonly CopyFunction copy;
        private readonly AutoResetEvent request = new AutoResetEvent(false);
        internal readonly ManualResetEvent Done = new ManualResetEvent(false);
        private readonly Thread thread;
        private volatile bool stop;
        private IntPtr destination, source;
        private UIntPtr size;
        internal Exception Failure;
        internal bool IsAlive { get { return thread.IsAlive; } }
        internal Worker(CopyFunction copy, int index)
        {
            this.copy = copy;
            thread = new Thread(Run) { IsBackground = true, Name = "YxNativeCopy" + index };
            thread.Start();
        }
        internal void Request(IntPtr destination, IntPtr source, long bytes)
        {
            this.destination = destination; this.source = source; size = (UIntPtr)(ulong)bytes;
            Failure = null; Done.Reset(); request.Set();
        }
        private void Run()
        {
            while (true)
            {
                request.WaitOne();
                if (stop) return;
                try { copy(destination, source, size); }
                catch (Exception error) { Failure = error; }
                finally { Done.Set(); }
            }
        }
        public void Dispose() { stop = true; request.Set(); thread.Join(); request.Dispose(); Done.Dispose(); }
    }

    private readonly CopyFunction original, replacement;
    private Worker[] workers = new Worker[0];
    private readonly int targetWorkerCount;
    private readonly uint mainThread;
    private readonly IntPtr[] sites = new IntPtr[2];
    private readonly byte[][] saved = new byte[2][];
    private IntPtr thunk;
    private int patched;
    private bool disposed;
    internal bool ParallelEnabled;
    internal long Calls, Bytes, ParallelCalls, MaximumBytes;
    internal Exception Failure;
    internal int WorkerCount { get { return workers.Length; } }
    internal bool HasLargeCopies { get { return MaximumBytes >= Threshold; } }
    internal int ActiveWorkerCount { get { int count = 0; foreach (var worker in workers) if (worker != null && worker.IsAlive) count++; return count; } }
    internal bool CodeRestored { get { for (int i = 0; i < sites.Length; i++) for (int j = 0; j < 5; j++) if (Marshal.ReadByte(sites[i], j) != saved[i][j]) return false; return true; } }

    internal NativeEngineCopies(int processors, bool deferWorkers = false)
    {
        var engine = ValidateEngine();
        long image = engine.BaseAddress.ToInt64();
        int[] offsets = { 0x9e6c1d, 0x9e6c40 };
        byte[][] expected = { new byte[] {0xe8,0x1e,0xfe,0x6d,0x00}, new byte[] {0xe8,0xfb,0xfd,0x6d,0x00} };
        for (int i = 0; i < sites.Length; i++)
        {
            sites[i] = new IntPtr(image + offsets[i]); saved[i] = new byte[5]; Marshal.Copy(sites[i], saved[i], 0, 5);
            for (int j = 0; j < 5; j++) if (saved[i][j] != expected[i][j]) throw new InvalidOperationException("Native copy call site differs.");
        }
        original = (CopyFunction)Marshal.GetDelegateForFunctionPointer(new IntPtr(image + 0x10c6a40), typeof(CopyFunction));
        replacement = Intercept;
        mainThread = GetCurrentThreadId();
        targetWorkerCount = Math.Min(3, Math.Max(0, processors - 2));
        try
        {
            if (!deferWorkers) StartWorkers();
            // A small nearby relay keeps the existing five-byte CALL encoding.
            var relay = new byte[14]; relay[0] = 0xff; relay[1] = 0x25;
            Array.Copy(BitConverter.GetBytes(Marshal.GetFunctionPointerForDelegate(replacement).ToInt64()), 0, relay, 6, 8);
            thunk = AllocateNearCode(image, relay);
            for (int i = 0; i < sites.Length; i++)
            {
                var call = new byte[5]; call[0] = 0xe8;
                Array.Copy(BitConverter.GetBytes(checked((int)(thunk.ToInt64() - sites[i].ToInt64() - 5))), 0, call, 1, 4);
                WriteCode(sites[i], call); patched++;
            }
        }
        catch { Dispose(); throw; }
    }

    internal void StartWorkers()
    {
        if (disposed) throw new ObjectDisposedException("NativeEngineCopies");
        if (workers.Length != 0) return;
        workers = new Worker[targetWorkerCount];
        for (int i = 0; i < workers.Length; i++) workers[i] = new Worker(original, i);
    }

    internal static ProcessModule ValidateEngine()
    {
        lock (ValidationLock)
        {
        if (validatedEngine != null) return validatedEngine;
        ValidationThreadId = Thread.CurrentThread.ManagedThreadId;
        ValidationPasses++;
        if (IntPtr.Size != 8) throw new NotSupportedException("The native prototype requires x64.");
        ProcessModule engine = null;
        foreach (ProcessModule module in Process.GetCurrentProcess().Modules)
            if (module.ModuleName.Equals("UnityPlayer.dll", StringComparison.OrdinalIgnoreCase)) engine = module;
        if (engine == null) throw new InvalidOperationException("UnityPlayer.dll is not loaded.");
        using (var hash = SHA256.Create())
        using (var file = File.OpenRead(engine.FileName))
            if (BitConverter.ToString(hash.ComputeHash(file)).Replace("-", "").ToLowerInvariant() != EngineHash)
                throw new NotSupportedException("The Unity engine hash differs from the validated native prototype.");
        validatedEngine = engine;
        return engine;
        }
    }

    internal static void WriteCode(IntPtr address, byte[] bytes)
    {
        uint protection;
        if (!VirtualProtect(address, (UIntPtr)bytes.Length, 0x40, out protection)) throw new System.ComponentModel.Win32Exception();
        try { Marshal.Copy(bytes, 0, address, bytes.Length); }
        finally { uint ignored; VirtualProtect(address, (UIntPtr)bytes.Length, protection, out ignored); }
        FlushInstructionCache(GetCurrentProcess(), address, (UIntPtr)bytes.Length);
    }

    internal static IntPtr AllocateNearCode(long image, byte[] code)
    {
        IntPtr allocation = IntPtr.Zero;
        long aligned = image & ~65535L;
        for (long delta = 0x2000000; delta < 0x70000000 && allocation == IntPtr.Zero; delta += 0x1000000)
            for (int sign = 1; sign >= -1 && allocation == IntPtr.Zero; sign -= 2)
                allocation = VirtualAlloc(new IntPtr(aligned + sign * delta), (UIntPtr)4096, 0x3000, 0x40);
        if (allocation == IntPtr.Zero) throw new System.ComponentModel.Win32Exception();
        try
        {
            Marshal.Copy(code, 0, allocation, code.Length);
            uint ignored;
            if (!VirtualProtect(allocation, (UIntPtr)4096, 0x20, out ignored)) throw new System.ComponentModel.Win32Exception();
            FlushInstructionCache(GetCurrentProcess(), allocation, (UIntPtr)code.Length);
            return allocation;
        }
        catch { FreeCode(allocation); throw; }
    }

    internal static void FreeCode(IntPtr address) { VirtualFree(address, UIntPtr.Zero, 0x8000); }

    protected IntPtr Intercept(IntPtr destination, IntPtr source, UIntPtr count)
    {
        // Foreign callers use the original copy; this experiment distributes
        // only copies made by the main thread and synchronizes before returning.
        if (GetCurrentThreadId() != mainThread) return original(destination, source, count);
        long bytes = checked((long)count.ToUInt64());
        Calls++; Bytes += bytes; if (bytes > MaximumBytes) MaximumBytes = bytes;
        long dst = destination.ToInt64(), src = source.ToInt64();
        if (!ParallelEnabled || workers.Length == 0 || bytes < Threshold ||
            (dst < src + bytes && src < dst + bytes)) return original(destination, source, count);
        long chunk = bytes / (workers.Length + 1) & ~63L;
        for (int i = 0; i < workers.Length; i++) workers[i].Request(new IntPtr(dst + chunk * i), new IntPtr(src + chunk * i), chunk);
        long tail = chunk * workers.Length;
        original(new IntPtr(dst + tail), new IntPtr(src + tail), (UIntPtr)(ulong)(bytes - tail));
        foreach (var worker in workers) worker.Done.WaitOne();
        foreach (var worker in workers) if (worker.Failure != null) Failure = worker.Failure;
        if (Failure != null) return original(destination, source, count);
        ParallelCalls++;
        return destination;
    }

    public void Dispose()
    {
        if (disposed) return;
        while (patched > 0) { int index = patched - 1; WriteCode(sites[index], saved[index]); patched--; }
        if (workers != null) foreach (var worker in workers) if (worker != null) worker.Dispose();
        disposed = true;
        if (thunk != IntPtr.Zero) { VirtualFree(thunk, UIntPtr.Zero, 0x8000); thunk = IntPtr.Zero; }
        GC.KeepAlive(replacement);
    }
}

}
