#include <windows.h>
#include "startup_gate.h"

/* Only this WinHTTP export is imported by the supported Unity player.
 * The x86 guard does not initialize Unity, Mono or the managed mod. */
BOOL WINAPI guard_proxy(void *configuration) {
    WCHAR system_path[MAX_PATH];
    UINT length = GetSystemDirectoryW(system_path, MAX_PATH);
    if (!length || length + 13 >= MAX_PATH) return FALSE;
    lstrcatW(system_path, L"\\winhttp.dll");
    HMODULE system = LoadLibraryW(system_path);
    if (!system) return FALSE;
    typedef BOOL (WINAPI *ProxyFn)(void *);
    ProxyFn real = (ProxyFn)GetProcAddress(system, "WinHttpGetIEProxyConfigForCurrentUser");
    return real ? real(configuration) : FALSE;
}

BOOL WINAPI DllEntry(HINSTANCE instance, DWORD reason, LPVOID reserved) {
    if (reason == DLL_PROCESS_ATTACH) return yx_install_startup_gate();
    return TRUE;
}
