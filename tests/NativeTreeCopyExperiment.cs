// Correctness checks for the same native copy implementation shipped by the mod.
using System;
using System.Runtime.InteropServices;
using System.Reflection;
using YxModDll.Mod;

internal sealed class NativeTreeCopyExperiment : NativeEngineCopies
{
    private const long Threshold = 1024 * 1024;
    internal NativeTreeCopyExperiment(int processors) : base(processors) { }
    internal void CheckCopyBoundaries()
    {
        ParallelEnabled = true;
        try { ValidateCopies(Intercept); }
        finally { ParallelEnabled = false; }
        Calls = Bytes = ParallelCalls = MaximumBytes = 0;
        if (Failure != null) throw Failure;
    }
    internal static void CheckProtectedInstance(object owner)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        Type type = owner.GetType();
        var enabled = type.GetField("ParallelEnabled", flags);
        var intercept = type.GetMethod("Intercept", flags);
        bool previous = (bool)enabled.GetValue(owner);
        enabled.SetValue(owner, true);
        try { ValidateCopies((destination, source, size) => (IntPtr)intercept.Invoke(owner, new object[] { destination, source, size })); }
        finally { enabled.SetValue(owner, previous); }
        if (type.GetField("Failure", flags).GetValue(owner) != null) throw new InvalidOperationException("Protected native copy worker failed.");
        foreach (string field in new[] { "Calls", "Bytes", "ParallelCalls", "MaximumBytes" }) type.GetField(field, flags).SetValue(owner, 0L);
    }
    private static void ValidateCopies(Func<IntPtr, IntPtr, UIntPtr, IntPtr> copy)
    {
        int[] sizes = { 0, 1, 31, 4095, (int)Threshold - 1, (int)Threshold, (int)Threshold + 31, 6 * 1024 * 1024 + 17 };
        var random = new Random(17413);
        foreach (int size in sizes)
        {
            byte[] input = new byte[size + 64]; random.NextBytes(input);
            IntPtr source = Marshal.AllocHGlobal(input.Length), destination = Marshal.AllocHGlobal(input.Length);
            try
            {
                Marshal.Copy(input, 0, source, input.Length);
                byte[] expected = new byte[input.Length]; for (int i = 0; i < expected.Length; i++) expected[i] = 0xa5;
                Marshal.Copy(expected, 0, destination, expected.Length);
                Array.Copy(input, 13, expected, 17, size);
                if (copy(new IntPtr(destination.ToInt64() + 17), new IntPtr(source.ToInt64() + 13), (UIntPtr)(uint)size) != new IntPtr(destination.ToInt64() + 17))
                    throw new InvalidOperationException("Native copy return pointer differs.");
                byte[] actual = new byte[expected.Length]; Marshal.Copy(destination, actual, 0, actual.Length);
                for (int i = 0; i < actual.Length; i++) if (actual[i] != expected[i]) throw new InvalidOperationException("Native copy bytes or guard differ at " + size + "/" + i);
                Marshal.Copy(source, actual, 0, actual.Length);
                for (int i = 0; i < actual.Length; i++) if (actual[i] != input[i]) throw new InvalidOperationException("Native copy changed the source.");
            }
            finally { Marshal.FreeHGlobal(source); Marshal.FreeHGlobal(destination); }
        }
    }

}
