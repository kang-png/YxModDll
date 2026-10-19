using System;
using System.Collections.Generic;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using UnityEngine;

// 用游戏自带的 Mono 和 UnityEngine.CoreModule.dll 运行。
// 复现 Reactor 隐藏实例方法调用生成的 dynamic method + tail.call，不能用 CLR 测试代替。
public static class ChatRectTailcallTests
{
    private enum Tab { History, All, Guide }

    private sealed class Receiver
    {
        public Rect Received;
        public Tab ReceivedTab;
        public string ReceivedLabel;
        public List<string> ReceivedItems;
        public bool ReceivedDelete;

        [MethodImpl(MethodImplOptions.NoInlining)]
        public void ByValue(Rect rect) { Received = rect; }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public void ByReference(ref Rect rect) { Received = rect; }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public void TabByValue(Rect rect, Tab tab, string label)
        { Received = rect; ReceivedTab = tab; ReceivedLabel = label; }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public void TabByReference(ref Rect rect, Tab tab, string label)
        { Received = rect; ReceivedTab = tab; ReceivedLabel = label; }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public void GridByValue(Rect rect, List<string> items, bool showDelete)
        { Received = rect; ReceivedItems = items; ReceivedDelete = showDelete; }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public void GridByReference(ref Rect rect, List<string> items, bool showDelete)
        { Received = rect; ReceivedItems = items; ReceivedDelete = showDelete; }
    }

    private delegate void ValueCall(object target, Rect rect);
    private delegate void ReferenceCall(object target, ref Rect rect);
    private delegate void TabValueCall(object target, Rect rect, Tab tab, string label);
    private delegate void TabReferenceCall(object target, ref Rect rect, Tab tab, string label);
    private delegate void GridValueCall(object target, Rect rect, List<string> items, bool showDelete);
    private delegate void GridReferenceCall(object target, ref Rect rect, List<string> items, bool showDelete);

    private static Delegate CreateMixedCall(string name, Type delegateType)
    {
        var parameters = delegateType.GetMethod("Invoke").GetParameters();
        var types = new Type[parameters.Length];
        for (int i = 0; i < types.Length; i++) types[i] = parameters[i].ParameterType;
        var method = new DynamicMethod("HiddenMixedCall", typeof(void), types, typeof(ChatRectTailcallTests), true);
        var il = method.GetILGenerator();
        for (int i = 0; i < types.Length; i++) il.Emit(OpCodes.Ldarg, (short)i);
        il.Emit(OpCodes.Tailcall);
        il.Emit(OpCodes.Call, typeof(Receiver).GetMethod(name));
        il.Emit(OpCodes.Ret);
        return method.CreateDelegate(delegateType);
    }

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
        var tabValue = (TabValueCall)CreateMixedCall("TabByValue", typeof(TabValueCall));
        var tabReference = (TabReferenceCall)CreateMixedCall("TabByReference", typeof(TabReferenceCall));
        var gridValue = (GridValueCall)CreateMixedCall("GridByValue", typeof(GridValueCall));
        var gridReference = (GridReferenceCall)CreateMixedCall("GridByReference", typeof(GridReferenceCall));
        var items = new List<string> { "history", "all" };
        Rect[] inputs = {
            new Rect(256f, 1382f, 1280f, 40f),
            new Rect(192f, 1036f, 960f, 30f),
            new Rect(128f, 690f, 640f, 20f),
            new Rect(0f, 0f, 3440f, 1440f)
        };

        int corruptValueCalls = 0;
        int corruptTabCalls = 0;
        int corruptGridCalls = 0;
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

            Tab tab = (Tab)(i % 3);
            string label = tab.ToString();
            tabValue(receiver, expected, tab, label);
            if (!receiver.Received.Equals(expected)) corruptTabCalls++;
            tabReference(receiver, ref expected, tab, label);
            if (!receiver.Received.Equals(expected) || receiver.ReceivedTab != tab || receiver.ReceivedLabel != label)
                throw new Exception("Emoji tab ref Rect tailcall corrupted arguments");

            bool showDelete = i % 2 == 0;
            gridValue(receiver, expected, items, showDelete);
            if (!receiver.Received.Equals(expected)) corruptGridCalls++;
            gridReference(receiver, ref expected, items, showDelete);
            if (!receiver.Received.Equals(expected) || receiver.ReceivedItems != items || receiver.ReceivedDelete != showDelete
                || !expected.Equals(inputs[i % inputs.Length]))
                throw new Exception("Emoji grid ref Rect tailcall corrupted arguments");
        }

        Console.WriteLine("pointerBytes=" + IntPtr.Size + "; by-value tailcall mismatches=" + corruptValueCalls);
        Console.WriteLine("PASS: 1000 control calls and 1000 ref Rect tailcalls; caller rectangle unchanged");
        Console.WriteLine("emoji by-value mismatches: tabs=" + corruptTabCalls + "; grid=" + corruptGridCalls);
        Console.WriteLine("PASS: 1000 emoji tab and 1000 emoji grid ref Rect tailcalls, including trailing arguments");
        return 0;
    }
}
