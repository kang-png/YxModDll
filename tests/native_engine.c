#include <windows.h>
__declspec(dllimport) BOOL WINAPI WinHttpGetIEProxyConfigForCurrentUser(void *configuration);
int WINAPI UnityMain(HINSTANCE instance, HINSTANCE previous, LPWSTR arguments, int show) {
    // These imports also exercise Doorstop's real IAT hook installation.
    GetCommandLineW(); GetCommandLineA(); GetProcAddress(GetModuleHandleW(NULL), "unused");
    HANDLE marker = CreateFileW(L"engine-entered.txt", GENERIC_WRITE, 0, NULL, CREATE_ALWAYS, 0, NULL);
    if (marker != INVALID_HANDLE_VALUE) CloseHandle(marker);
    return 37;
}
BOOL WINAPI DllMain(HINSTANCE instance, DWORD reason, LPVOID reserved) {
    if (reason == DLL_PROCESS_ATTACH) {
        // Reference the proxy so the linker retains the static DLL dependency.
        struct { BOOL detect; LPWSTR url, proxy, bypass; } configuration = {0};
        WinHttpGetIEProxyConfigForCurrentUser(&configuration);
        if (configuration.url) GlobalFree(configuration.url);
        if (configuration.proxy) GlobalFree(configuration.proxy);
        if (configuration.bypass) GlobalFree(configuration.bypass);
    }
    return TRUE;
}
