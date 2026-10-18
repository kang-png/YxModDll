using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Reflection;
using System.Runtime.InteropServices;
using MonoMod.RuntimeDetour;
using UnityEngine;

namespace YxModDll.Patches
{
    public class Patcher2
    {
        // Bound-instance hooks must keep both the detour and its target alive.
        private static readonly List<Hook> instanceHooks = new List<Hook>();
        private static readonly object patchLock = new object();

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool VirtualProtect(IntPtr address, UIntPtr size, uint protect, out uint oldProtect);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool FlushInstructionCache(IntPtr process, IntPtr address, UIntPtr size);

        [DllImport("kernel32.dll")]
        private static extern IntPtr GetCurrentProcess();

        private struct ProtectedRange
        {
            public IntPtr Address;
            public UIntPtr Size;
            public uint Protection;
        }

        public static void MethodPatch(Type oldcls, string oldMethodName, Type[] oldtypes,
                                       Type newcls, string newMethodName, Type[] newtypes)
        {
            MethodInfo original = oldtypes == null || oldtypes.Length == 0
                ? oldcls.GetMethod(oldMethodName, BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
                : oldcls.GetMethod(oldMethodName, BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly, null, oldtypes, null);
            MethodInfo replacement = newcls.GetMethod(newMethodName);
            if (original == null || replacement == null)
            {
                Debug.LogError($"未找到补丁方法：{oldcls.Name}.{oldMethodName} -> {newcls.Name}.{newMethodName}");
                return;
            }
            try
            {
                Patch(original, replacement);
                Debug.Log($"成功补丁 {oldcls.Name}.{oldMethodName} -> {newcls.Name}.{newMethodName}");
            }
            catch (Exception error)
            {
                Debug.LogError($"补丁失败 {oldcls.Name}.{oldMethodName}: {error}");
            }
        }

        public static void Patch(MethodBase original, MethodInfo replacement)
        {
            if (original == null) throw new ArgumentNullException(nameof(original));
            if (replacement == null) throw new ArgumentNullException(nameof(replacement));
            lock (patchLock)
                WriteJump(original.MethodHandle.GetFunctionPointer(), replacement.MethodHandle.GetFunctionPointer());
        }

        internal static void WriteJump(IntPtr source, IntPtr destination)
        {
            byte[] jump;
            if (IntPtr.Size == 8)
            {
                jump = new byte[] { 0x48, 0xB8, 0, 0, 0, 0, 0, 0, 0, 0, 0xFF, 0xE0 };
                Buffer.BlockCopy(BitConverter.GetBytes(destination.ToInt64()), 0, jump, 2, 8);
            }
            else
            {
                jump = new byte[] { 0xE9, 0, 0, 0, 0 };
                int relative = unchecked(destination.ToInt32() - source.ToInt32() - jump.Length);
                Buffer.BlockCopy(BitConverter.GetBytes(relative), 0, jump, 1, 4);
            }

            // Adjacent pages can have different protections. Restore each page
            // separately, including when a later protection change fails.
            var ranges = new List<ProtectedRange>();
            try
            {
                int offset = 0;
                uint pageSize = (uint)Environment.SystemPageSize;
                while (offset < jump.Length)
                {
                    IntPtr address = IntPtr.Add(source, offset);
                    ulong numeric = IntPtr.Size == 8 ? unchecked((ulong)address.ToInt64()) : unchecked((uint)address.ToInt32());
                    uint length = Math.Min((uint)(jump.Length - offset), pageSize - (uint)(numeric % pageSize));
                    var size = new UIntPtr(length);
                    uint oldProtect;
                    if (!VirtualProtect(address, size, 0x40, out oldProtect))
                        throw new Win32Exception(Marshal.GetLastWin32Error(), "无法修改补丁内存权限。");
                    ranges.Add(new ProtectedRange { Address = address, Size = size, Protection = oldProtect });
                    offset += (int)length;
                }
                Marshal.Copy(jump, 0, source, jump.Length);
                if (!FlushInstructionCache(GetCurrentProcess(), source, new UIntPtr((uint)jump.Length)))
                    throw new Win32Exception(Marshal.GetLastWin32Error(), "无法刷新补丁指令缓存。");
            }
            finally
            {
                int restoreError = 0;
                for (int i = ranges.Count - 1; i >= 0; i--)
                {
                    uint ignored;
                    if (!VirtualProtect(ranges[i].Address, ranges[i].Size, ranges[i].Protection, out ignored))
                        restoreError = Marshal.GetLastWin32Error();
                }
                if (restoreError != 0)
                    throw new Win32Exception(restoreError, "无法恢复补丁内存权限。");
            }
        }

        public static void MethodPatch(Type oldcls, string oldMethodName, Type[] oldtypes,
                                       object handlerInstance, string newMethodName, Type[] newtypes)
        {
            MethodInfo original = oldtypes == null || oldtypes.Length == 0
                ? oldcls.GetMethod(oldMethodName, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                : oldcls.GetMethod(oldMethodName, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, oldtypes, null);
            MethodInfo replacement = handlerInstance.GetType().GetMethod(newMethodName, newtypes);
            if (original == null || replacement == null)
            {
                Debug.LogError($"未找到实例补丁方法：{oldcls.Name}.{oldMethodName} -> {newMethodName}");
                return;
            }
            try
            {
                Patch(original, replacement, handlerInstance);
                Debug.Log($"成功补丁 {oldcls.Name}.{oldMethodName} -> {newMethodName}");
            }
            catch (Exception error)
            {
                Debug.LogError($"实例补丁失败 {oldcls.Name}.{oldMethodName}: {error}");
            }
        }

        public static void Patch(MethodBase original, MethodInfo replacement, object handlerInstance)
        {
            if (replacement == null) throw new ArgumentNullException(nameof(replacement));
            if (replacement.IsStatic)
            {
                Patch(original, replacement);
                return;
            }
            if (handlerInstance == null) throw new ArgumentNullException(nameof(handlerInstance));
            // Use the existing cross-platform detour library for bound objects;
            // it owns the target lifetime and places arguments for x86/x64.
            lock (patchLock)
                instanceHooks.Add(new Hook(original, replacement, handlerInstance));
        }
    }
}
