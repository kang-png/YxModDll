using System;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using UnityEngine;

// 用游戏自带的 Mono 和 UnityEngine.CoreModule.dll 运行。
// 复现 Reactor 隐藏实例方法调用生成的 dynamic method + tail.call，不能用 CLR 测试代替。
public static class ChatRectTailcallTests
{
    private sealed class Receiver
    {
        public Rect Received;

        [MethodImpl(MethodImplOptions.NoInlining)]
        public void ByValue(Rect rect) { Received = rect; }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public void ByReference(ref Rect rect) { Received = rect; }
    }

    private delegate void ValueCall(object target, Rect rect);
    private delegate void ReferenceCall(object target, ref Rect rect);

    private static Delegate CreateCall(bool byReference, bool tailCall)
    {
        Type parameter = byReference ? typeof(Rect).MakeByRefType() : typeof(Rect);
        var method = new DynamicMethod("HiddenCall", typeof(void),
            new[] { typeof(object), parameter }, typeof(ChatRectTailcallTests), true);
        ILGenerator il = method.GetILGenerator();
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Ldarg_1);
        if (tailCall) il.Emit(OpCodes.Tailcall);
        il.Emit(OpCodes.Call, typeof(Receiver).GetMethod(byReference ? "ByReference" : "ByValue"));
        il.Emit(OpCodes.Ret);
        return method.CreateDelegate(byReference ? typeof(ReferenceCall) : typeof(ValueCall));
    }

    public static int Main()
    {
        var receiver = new Receiver();
        var directValue = (ValueCall)CreateCall(false, false);
        var tailValue = (ValueCall)CreateCall(false, true);
        var tailReference = (ReferenceCall)CreateCall(true, true);
        Rect[] inputs = {
            new Rect(256f, 1382f, 1280f, 40f),
            new Rect(192f, 1036f, 960f, 30f),
            new Rect(128f, 690f, 640f, 20f),
            new Rect(0f, 0f, 3440f, 1440f)
        };

        int corruptValueCalls = 0;
        for (int i = 0; i < 1000; i++)
        {
            Rect expected = inputs[i % inputs.Length];
            directValue(receiver, expected);
            if (!receiver.Received.Equals(expected))
                throw new Exception("Non-tailcall control failed");

            tailValue(receiver, expected);
            if (!receiver.Received.Equals(expected)) corruptValueCalls++;

            tailReference(receiver, ref expected);
            if (!receiver.Received.Equals(expected) || !expected.Equals(inputs[i % inputs.Length]))
                throw new Exception("ref Rect tailcall corrupted the input rectangle");
        }

        Console.WriteLine("pointerBytes=" + IntPtr.Size + "; by-value tailcall mismatches=" + corruptValueCalls);
        Console.WriteLine("PASS: 1000 control calls and 1000 ref Rect tailcalls; caller rectangle unchanged");
        return 0;
    }
}
