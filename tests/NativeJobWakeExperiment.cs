// Leave all queued work, dependency tracking, worker storage and shutdown intact.
// Only avoid waking every idle worker when a normal batch is submitted.
using System;
using System.Runtime.InteropServices;

internal sealed class NativeJobWakeExperiment : IDisposable
{
    private readonly IntPtr[] sites = new IntPtr[2];
    private readonly byte[][] saved = { new byte[] {0xe8,0x29,0x03,0,0}, new byte[] {0xe9,0x4d,0x0b,0,0} };
    private IntPtr thunk;
    private int patched;
    internal NativeJobWakeExperiment()
    {
        var engine = NativeTreeCopyExperiment.ValidateEngine();
        long image = engine.BaseAddress.ToInt64();
        int[] offsets = { 0x4a5482, 0x4a4c5e };
        for (int i = 0; i < sites.Length; i++)
        {
            sites[i] = new IntPtr(image + offsets[i]);
            for (int j = 0; j < 5; j++) if (Marshal.ReadByte(sites[i], j) != saved[i][j]) throw new InvalidOperationException("Normal job wake call site differs.");
        }
        // cmp edx,limit; mov eax,limit; cmovg edx,eax; jmp [rip+0]; Signal
        // RCX and all nonvolatile registers stay intact; RAX is call-clobbered.
        byte[] relay = { 0x83,0xfa,32, 0xb8,32,0,0,0, 0x0f,0x4f,0xd0, 0xff,0x25,0,0,0,0, 0,0,0,0,0,0,0,0 };
        Array.Copy(BitConverter.GetBytes(image + 0x4a57b0), 0, relay, 17, 8);
        try
        {
            thunk = NativeTreeCopyExperiment.AllocateNearCode(image, relay);
            for (int i = 0; i < sites.Length; i++)
            {
                byte[] branch = new byte[5]; branch[0] = saved[i][0];
                Array.Copy(BitConverter.GetBytes(checked((int)(thunk.ToInt64() - sites[i].ToInt64() - 5))), 0, branch, 1, 4);
                NativeTreeCopyExperiment.WriteCode(sites[i], branch); patched++;
            }
        }
        catch { Dispose(); throw; }
    }
    internal void SetWakeLimit(int count)
    {
        if (thunk == IntPtr.Zero || count < 1 || count > 127) throw new ArgumentOutOfRangeException("count");
        NativeTreeCopyExperiment.WriteCode(new IntPtr(thunk.ToInt64() + 2), new byte[] { (byte)count });
        NativeTreeCopyExperiment.WriteCode(new IntPtr(thunk.ToInt64() + 4), new byte[] { (byte)count });
    }
    public void Dispose()
    {
        while (patched > 0) { patched--; NativeTreeCopyExperiment.WriteCode(sites[patched], saved[patched]); }
        if (thunk != IntPtr.Zero) { NativeTreeCopyExperiment.FreeCode(thunk); thunk = IntPtr.Zero; }
    }
}
