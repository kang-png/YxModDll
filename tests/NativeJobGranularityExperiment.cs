// Keep Unity's actual worker count and thread-local storage unchanged. Change
// only the upper partition count of its existing range-splitting helper.
using System;
using System.Runtime.InteropServices;

internal sealed class NativeJobGranularityExperiment : IDisposable
{
    private readonly IntPtr limit;
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int ThreadCount();
    private readonly ThreadCount threadCount;
    internal readonly int EngineWorkers;
    internal static int ReadWorkerCount()
    {
        var engine = NativeTreeCopyExperiment.ValidateEngine();
        var count = (ThreadCount)Marshal.GetDelegateForFunctionPointer(new IntPtr(engine.BaseAddress.ToInt64() + 0x4a4030), typeof(ThreadCount));
        return count();
    }
    private bool disposed;
    internal NativeJobGranularityExperiment()
    {
        var engine = NativeTreeCopyExperiment.ValidateEngine();
        threadCount = (ThreadCount)Marshal.GetDelegateForFunctionPointer(new IntPtr(engine.BaseAddress.ToInt64() + 0x4a4030), typeof(ThreadCount));
        EngineWorkers = threadCount();
        var instruction = new IntPtr(engine.BaseAddress.ToInt64() + 0x4a323a);
        byte[] expected = { 0xb9, 0x10, 0, 0, 0 };
        for (int i = 0; i < expected.Length; i++)
            if (Marshal.ReadByte(instruction, i) != expected[i]) throw new InvalidOperationException("Job partition instruction differs.");
        limit = new IntPtr(instruction.ToInt64() + 1);
    }
    internal void SetMaximumJobs(int count)
    {
        if (disposed || count < 1 || count > 16) throw new ArgumentOutOfRangeException("count");
        NativeTreeCopyExperiment.WriteCode(limit, new byte[] { (byte)count });
        if (Marshal.ReadByte(limit) != count) throw new InvalidOperationException("Job partition limit did not apply.");
        if (threadCount() != EngineWorkers) throw new InvalidOperationException("The actual engine worker count changed.");
    }
    public void Dispose()
    {
        if (disposed) return;
        NativeTreeCopyExperiment.WriteCode(limit, new byte[] { 16 }); disposed = true;
        if (Marshal.ReadByte(limit) != 16) throw new InvalidOperationException("Job partition limit did not restore.");
    }
}
