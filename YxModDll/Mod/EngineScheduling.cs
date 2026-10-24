using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

namespace YxModDll.Mod
{
    [System.Reflection.Obfuscation(Exclude = true, Feature = "renaming,hidemethods", ApplyToMembers = true)]
    internal static class EngineScheduling
    {
        private static readonly string Config = Path.Combine(
            Path.GetDirectoryName(Process.GetCurrentProcess().MainModule.FileName), "YxModEngine.ini");
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern uint GetPrivateProfileInt(string section, string key, int fallback, string path);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool WritePrivateProfileString(string section, string key, string value, string path);

        internal static bool Enabled = GetPrivateProfileInt("Performance", "OptimizeJobQueue", 1, Config) != 0;
        internal static void ApplySetting()
        {
            if (!WritePrivateProfileString("Performance", "OptimizeJobQueue", Enabled ? "1" : "0", Config))
            {
                Enabled = GetPrivateProfileInt("Performance", "OptimizeJobQueue", 1, Config) != 0;
                UnityEngine.Debug.LogError("[YxMod] 无法保存渲染调度设置，错误：" + Marshal.GetLastWin32Error());
            }
        }
    }
}
