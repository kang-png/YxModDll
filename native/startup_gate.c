#include "startup_gate.h"
#ifdef _WIN64
#include "native_update.h"
#endif

typedef int (WINAPI *UnityMainFn)(HINSTANCE, HINSTANCE, LPWSTR, int);
static UnityMainFn original_unity_main;

static void startup_error(const WCHAR *message) {
    const WCHAR *command = GetCommandLineW();
    const WCHAR marker[] = L"-batchmode";
    for (DWORD i = 0; command[i]; ++i) {
        DWORD j = 0;
        while (marker[j] && command[i + j] == marker[j]) ++j;
        if (!marker[j]) { OutputDebugStringW(message); return; }
    }
    MessageBoxW(NULL, message, L"YxMod x64", MB_OK | MB_ICONERROR);
}

/* The hook runs after the loader releases its lock, before Unity initializes.
 * DllMain only installs the hook; it never starts a process or waits. */
static int WINAPI startup_gate(HINSTANCE instance, HINSTANCE previous,
                              LPWSTR arguments, int show) {
    static WCHAR directory[32768], helper[32768], command[32768];
    STARTUPINFOW startup;
    for (DWORD index = 0; index < sizeof(startup); ++index)
        ((volatile BYTE *)&startup)[index] = 0;
    startup.cb = sizeof(startup);
    PROCESS_INFORMATION child;
    DWORD length = GetModuleFileNameW(NULL, directory, 32768);
    if (!length || length >= 32000) return original_unity_main(instance, previous, arguments, show);
    while (length && directory[length - 1] != L'\\') --length;
    if (!length) return original_unity_main(instance, previous, arguments, show);
    directory[length - 1] = 0;
    wsprintfW(helper, L"%s\\YxMod-x64.exe", directory);
#ifdef _WIN64
    // The managed bridge must not launch a third updater later in this session.
    SetEnvironmentVariableW(L"YXMOD_STARTUP_UPDATER", L"exe");
    wsprintfW(command, L"\"%s\" --update \"%s\"", helper, directory);
#else
    wsprintfW(command, L"\"%s\" --repair \"%s\" %lu", helper, directory,
              GetCurrentProcessId());
#endif
    if (!CreateProcessW(helper, command, NULL, NULL, FALSE, CREATE_NO_WINDOW,
                        NULL, directory, &startup, &child)) {
#ifdef _WIN64
        yx_update_log(directory, L"EXE 缺失或无法启动，改用 DLL 备用更新。", GetLastError());
        goto native_fallback;
#else
        startup_error(L"YxMod 64位修复程序无法启动，本次继续启动现有游戏。请退出后手动安装64位完整包。");
        return original_unity_main(instance, previous, arguments, show);
#endif
    }
    CloseHandle(child.hThread);
#ifdef _WIN64
    // The updater displays progress and supports skipping. Network requests
    // have inactivity timeouts; a healthy slow transfer may exceed 90 seconds.
    BOOL self_updated = FALSE;
    DWORD code = 1;
wait_for_updater:;
    DWORD status = WaitForSingleObject(child.hProcess, INFINITE);
    if (status == WAIT_OBJECT_0) GetExitCodeProcess(child.hProcess, &code);
    else {
        // Stop the updater before Unity can load a DLL it might still replace.
        TerminateProcess(child.hProcess, 124);
        if (WaitForSingleObject(child.hProcess, 5000) != WAIT_OBJECT_0) {
            // Cannot load game DLLs while another process may still replace them.
            CloseHandle(child.hProcess);
            startup_error(L"无法确认更新进程已停止，请关闭更新程序后重新启动游戏。");
            return 1;
        }
    }
    CloseHandle(child.hProcess);
    if (code == 11) {
        if (self_updated) goto native_fallback;
        self_updated = TRUE;
        wsprintfW(helper, L"%s\\.yxmod-x64\\pending\\updater\\YxMod-x64-Setup.exe", directory);
        wsprintfW(command, L"\"%s\" --self-update \"%s\"", helper, directory);
        if (!CreateProcessW(helper, command, NULL, NULL, FALSE, CREATE_NO_WINDOW,
                            NULL, directory, &startup, &child)) {
            yx_update_log(directory, L"新版 EXE 无法启动，改用 DLL 备用更新。", GetLastError());
            goto native_fallback;
        }
        CloseHandle(child.hThread);
        goto wait_for_updater;
    }
    if (code == 10) {
        // The verified installer runs independently after this process exits.
        wsprintfW(helper, L"%s\\.yxmod-x64\\pending\\YxMod-x64-Setup.exe", directory);
        wsprintfW(command, L"\"%s\" --upgrade \"%s\" %lu", helper, directory, GetCurrentProcessId());
        if (!CreateProcessW(helper, command, NULL, NULL, FALSE, CREATE_NO_WINDOW,
                            NULL, directory, &startup, &child)) {
            yx_update_log(directory, L"组件 EXE 无法启动，保留现有组件并改用 DLL 备用更新。", GetLastError());
            goto native_fallback;
        }
        CloseHandle(child.hThread); CloseHandle(child.hProcess);
        return 0;
    }
    if (code != 0) {
        yx_update_log(directory, L"EXE 更新异常退出，改用 DLL 备用更新。", code);
        goto native_fallback;
    }
    goto start_game;
native_fallback:
    SetEnvironmentVariableW(L"YXMOD_STARTUP_UPDATER", L"native");
    yx_native_update(directory);
start_game:
    yx_configure_engine_workers(directory);
    return original_unity_main(instance, previous, arguments, show);
#else
    // Returning from UnityMain lets the game exit. The helper waits for this
    // exact PID to release the executable/runtime before replacing files.
    CloseHandle(child.hProcess);
    return 0;
#endif
}

BOOL yx_install_startup_gate(void) {
    BYTE *base = (BYTE *)GetModuleHandleW(NULL);
    IMAGE_DOS_HEADER *dos = (IMAGE_DOS_HEADER *)base;
    if (dos->e_magic != IMAGE_DOS_SIGNATURE) return FALSE;
    IMAGE_NT_HEADERS *nt = (IMAGE_NT_HEADERS *)(base + dos->e_lfanew);
    DWORD rva = nt->OptionalHeader.DataDirectory[IMAGE_DIRECTORY_ENTRY_IMPORT].VirtualAddress;
    if (!rva) return FALSE;
    IMAGE_IMPORT_DESCRIPTOR *imports = (IMAGE_IMPORT_DESCRIPTOR *)(base + rva);
    for (; imports->Name; ++imports) {
        if (lstrcmpiA((char *)(base + imports->Name), "UnityPlayer.dll")) continue;
        if (!imports->OriginalFirstThunk) return FALSE;
        IMAGE_THUNK_DATA *names = (IMAGE_THUNK_DATA *)(base + imports->OriginalFirstThunk);
        IMAGE_THUNK_DATA *slots = (IMAGE_THUNK_DATA *)(base + imports->FirstThunk);
        for (; names->u1.AddressOfData; ++names, ++slots) {
            if (IMAGE_SNAP_BY_ORDINAL(names->u1.Ordinal)) continue;
            IMAGE_IMPORT_BY_NAME *name = (IMAGE_IMPORT_BY_NAME *)(base + names->u1.AddressOfData);
            if (lstrcmpA((char *)name->Name, "UnityMain")) continue;
            DWORD old;
            if (!VirtualProtect(&slots->u1.Function, sizeof(void *), PAGE_READWRITE, &old)) return FALSE;
            original_unity_main = (UnityMainFn)slots->u1.Function;
            slots->u1.Function = (ULONG_PTR)startup_gate;
            VirtualProtect(&slots->u1.Function, sizeof(void *), old, &old);
            return TRUE;
        }
    }
    return FALSE;
}
